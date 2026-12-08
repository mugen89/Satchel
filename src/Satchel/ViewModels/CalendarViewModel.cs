using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

public sealed partial class CalendarViewModel : PageViewModel, IDisposable
{
    public const double HourHeight = 52;

    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly HolidayService _holidays;
    private readonly CalendarMoves _moves;
    private readonly DispatcherTimer _clock;
    private List<CalendarEvent> _events = [];
    private List<TaskItem> _tasks = [];
    private List<Contact> _contacts = [];
    private bool _loaded;
    // Dates from the other tabs (bills, loans, episodes…), loaded for a window around the month shown.
    private List<DatedItem> _feed = [];
    private DateTime _feedFrom = DateTime.MaxValue, _feedTo = DateTime.MinValue;
    private int _feedVersion;

    /// <summary>Tasks and birthdays, listed with the other tabs' layers (they keep their own settings).</summary>
    private static readonly CalendarLayer TasksLayer = new("tasks", "Tasks", Glyphs.Checkbox, "slate", "Tasks", false, "Tasks with a due date (drag them to another day)");
    private static readonly CalendarLayer BirthdaysLayer = new("birthdays", "Birthdays", Glyphs.Heart, "rose", "Contacts", false, "Birthdays and name days from Contacts");

    public CalendarViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, HolidayService holidays,
        CalendarMoves moves)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _holidays = holidays;
        _moves = moves;
        _viewMode = settings.Current.CalendarView is "Week" or "Agenda" ? settings.Current.CalendarView : "Month";
        _clock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _clock.Tick += (_, _) => OnPropertyChanged(nameof(NowTop));
        _clock.Start();
        WeekdayNames = Headers();
        Hours = Enumerable.Range(0, 24).Select(h => Format.Time(DateTime.Today.AddHours(h))).ToList();
        _holidays.Changed += OnHolidaysChanged;
    }

    /// <summary>The days' names above the month, the weekend's marked (1.5.19).</summary>
    private static List<WeekdayHeader> Headers() => Format.WeekdayShortNames()
        .Select((name, i) => new WeekdayHeader(name, (DayOfWeek)(((int)Format.FirstDayOfWeek + i) % 7) is DayOfWeek.Saturday or DayOfWeek.Sunday))
        .ToList();

    /// <summary>Holidays added, changed or switched off: the views and the side panel again.</summary>
    private void OnHolidaysChanged() => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        Rebuild();
        RaiseHolidays();
    });

    public override string Title => "Calendar";

    public ObservableCollection<MonthDay> Days { get; } = [];
    public ObservableCollection<WeekColumn> WeekColumns { get; } = [];
    public ObservableCollection<AgendaGroup> Agenda { get; } = [];
    public ObservableCollection<CalendarFilter> Calendars { get; } = [];
    /// <summary>Dates from the other tabs, each shown or hidden.</summary>
    public ObservableCollection<LayerFilter> Layers { get; } = [];
    /// <summary>What you did (journal, workouts…): off until turned on.</summary>
    public ObservableCollection<LayerFilter> HistoryLayers { get; } = [];
    public ObservableCollection<Occurrence> Upcoming { get; } = [];
    public ObservableCollection<DateTime> MarkedDates { get; } = [];
    public List<WeekdayHeader> WeekdayNames { get; private set; }
    public List<string> Hours { get; }
    public List<CalendarCategory> CategoryChoices { get; private set; } = [];

    [ObservableProperty] private string _viewMode;
    [ObservableProperty] private DateTime _anchor = DateTime.Today;
    [ObservableProperty] private DateTime? _miniSelected = DateTime.Today;

    public bool IsMonth => ViewMode == "Month";
    public bool IsWeek => ViewMode == "Week";
    public bool IsAgenda => ViewMode == "Agenda";
    public double GridHeight => HourHeight * 24;
    public double NowTop => DateTime.Now.TimeOfDay.TotalMinutes / 60 * HourHeight;
    public bool HasUpcoming => Upcoming.Count > 0;

    public string PeriodTitle
    {
        get
        {
            var culture = CultureInfo.CurrentCulture;
            if (IsMonth) return Anchor.ToString("MMMM yyyy", culture);
            if (IsWeek)
            {
                var start = Format.StartOfWeek(Anchor);
                var end = start.AddDays(6);
                return start.Month == end.Month
                    ? $"{start.Day} – {end.Day} {end.ToString("MMMM yyyy", culture)}"
                    : $"{start.ToString("d MMM", culture)} – {end.ToString("d MMM yyyy", culture)}";
            }
            return $"From {Anchor.ToString("d MMMM", culture)}";
        }
    }

    partial void OnViewModeChanged(string value)
    {
        _settings.Current.CalendarView = value;
        OnPropertyChanged(nameof(IsMonth));
        OnPropertyChanged(nameof(IsWeek));
        OnPropertyChanged(nameof(IsAgenda));
        Rebuild();
    }

    partial void OnAnchorChanged(DateTime value)
    {
        if (MiniSelected?.Date != value.Date) MiniSelected = value.Date;
        Rebuild();
        // Moved past the dates loaded from the other tabs: load the new window, then draw again.
        var (from, to) = NeededRange();
        if (_loaded && (from < _feedFrom || to > _feedTo)) _ = LoadFeedAsync();
    }

    /// <summary>The days the views can show around the anchor (month grid, 60-day agenda, the week after today).</summary>
    private (DateTime From, DateTime To) NeededRange()
    {
        var first = new DateTime(Anchor.Year, Anchor.Month, 1);
        var from = Format.StartOfWeek(first).AddDays(-7);
        var to = new[] { from.AddDays(57), Anchor.Date.AddDays(61), Format.StartOfWeek(Anchor).AddDays(8) }.Max();
        if (DateTime.Today < from) from = DateTime.Today;
        if (DateTime.Today.AddDays(9) > to) to = DateTime.Today.AddDays(9);
        return (from, to);
    }

    private HashSet<string> EnabledLayers() => CalendarFeed.Enabled(_settings.Current.CalendarLayers);

    /// <summary>Loads the other tabs' dates for a window around what's shown (a few months, so paging is instant).</summary>
    private async Task LoadFeedAsync()
    {
        int version = ++_feedVersion;
        var (need, needTo) = NeededRange();
        var from = need.AddDays(-35);
        var to = needTo.AddDays(70);
        var available = CalendarFeed.Available(_settings.Current.HiddenTabs).Select(l => l.Key).ToHashSet();
        var layers = EnabledLayers().Where(available.Contains).ToHashSet();
        var currency = _settings.Current.Currency;
        List<DatedItem> items;
        try { items = layers.Count == 0 ? [] : await _store.RunAsync(db => CalendarFeed.Collect(db, from, to, layers, currency)); }
        catch (Exception ex) { App.Log("Calendar layers", ex); items = []; }
        if (version != _feedVersion) return;
        _feed = items;
        _feedFrom = from;
        _feedTo = to;
        Rebuild();
    }

    partial void OnMiniSelectedChanged(DateTime? value)
    {
        if (value.HasValue && value.Value.Date != Anchor.Date) Anchor = value.Value.Date;
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        WeekdayNames = Headers();
        OnPropertyChanged(nameof(WeekdayNames));
        await LoadAsync();
        if (parameter is DateTime date) Anchor = date.Date;
        else if (parameter is "Month" or "Week" or "Agenda") ViewMode = (string)parameter;
        else if (parameter is "new") await NewEvent(null);
        else if (parameter is "import") await ImportIcs();
        else if (parameter is "export") await ExportIcs();
        else if (parameter is "holidays") await ManageHolidays(null);
    }

    /// <summary>2.0.0: changed in another window — the days you're looking at are read again (the month or week stays).</summary>
    public override async Task<bool> RefreshInPlaceAsync()
    {
        await LoadAsync();
        return true;
    }

    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            if (!_holidays.IsLoaded) await _holidays.LoadAsync();
            RaiseHolidays();
            var categories = await _store.ListAsync<CalendarCategory>(q => q.OrderBy(c => c.SortOrder));
            _events = await _store.ListAsync<CalendarEvent>();
            _tasks = _settings.Current.ShowTasksInCalendar ? await _store.ListAsync<TaskItem>(q => q.Where(t => t.DueDate != null)) : [];
            _contacts = _settings.Current.ShowBirthdaysInCalendar ? await _store.ListAsync<Contact>(q => q.Where(c => c.Birthday != null || c.NameDay > 0)) : [];
            CategoryChoices = [new CalendarCategory { Id = 0, Name = "No calendar", Color = "slate" }, .. categories];
            OnPropertyChanged(nameof(CategoryChoices));

            Calendars.Clear();
            foreach (var c in categories) Calendars.Add(new CalendarFilter(c, c.Name, c.Color, c.IsVisible));
            BuildLayerFilters();
            _loaded = true;
            Rebuild();
            await LoadFeedAsync();
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void BuildLayerFilters()
    {
        var enabled = EnabledLayers();
        var available = CalendarFeed.Available(_settings.Current.HiddenTabs).ToList();
        var hidden = PrivacyState.ParseTabs(_settings.Current.HiddenTabs);
        Layers.Clear();
        HistoryLayers.Clear();
        if (!hidden.Contains("Tasks") && !PrivacyState.IsTabHidden("Tasks")) Layers.Add(new LayerFilter(TasksLayer, _settings.Current.ShowTasksInCalendar));
        if (!hidden.Contains("Contacts") && !PrivacyState.IsTabHidden("Contacts")) Layers.Add(new LayerFilter(BirthdaysLayer, _settings.Current.ShowBirthdaysInCalendar));
        foreach (var l in available) (l.IsHistory ? HistoryLayers : Layers).Add(new LayerFilter(l, enabled.Contains(l.Key)));
    }

    /// <summary>A layer switched on or off in the side panel.</summary>
    [RelayCommand]
    private async Task ToggleLayer(LayerFilter? filter)
    {
        if (filter == null) return;
        await ApplyLayersAsync();
    }

    /// <summary>Only this layer from the other tabs (the calendars of your own events stay as they are).</summary>
    [RelayCommand]
    private async Task SoloLayer(LayerFilter? filter)
    {
        if (filter == null) return;
        foreach (var l in Layers.Concat(HistoryLayers)) l.IsVisible = ReferenceEquals(l, filter);
        await ApplyLayersAsync();
    }

    [RelayCommand]
    private async Task ShowAllLayers()
    {
        foreach (var l in Layers) l.IsVisible = true;
        await ApplyLayersAsync();
    }

    [RelayCommand]
    private async Task HideAllLayers()
    {
        foreach (var l in Layers.Concat(HistoryLayers)) l.IsVisible = false;
        await ApplyLayersAsync();
    }

    /// <summary>Saves the layer switches and loads what they show.</summary>
    private async Task ApplyLayersAsync()
    {
        var s = _settings.Current;
        bool tasksBefore = s.ShowTasksInCalendar, birthdaysBefore = s.ShowBirthdaysInCalendar;
        var all = Layers.Concat(HistoryLayers).ToList();
        if (all.FirstOrDefault(l => l.Key == "tasks") is { } t) s.ShowTasksInCalendar = t.IsVisible;
        if (all.FirstOrDefault(l => l.Key == "birthdays") is { } b) s.ShowBirthdaysInCalendar = b.IsVisible;
        // Layers not listed (their tab is hidden) keep their setting.
        var enabled = EnabledLayers();
        foreach (var l in all.Where(l => l.Key is not ("tasks" or "birthdays")))
            if (l.IsVisible) enabled.Add(l.Key); else enabled.Remove(l.Key);
        s.CalendarLayers = CalendarFeed.Choices(enabled);
        _settings.ScheduleSave();
        if (s.ShowTasksInCalendar != tasksBefore) _tasks = s.ShowTasksInCalendar ? await _store.ListAsync<TaskItem>(q => q.Where(x => x.DueDate != null)) : [];
        if (s.ShowBirthdaysInCalendar != birthdaysBefore) _contacts = s.ShowBirthdaysInCalendar ? await _store.ListAsync<Contact>(q => q.Where(c => c.Birthday != null || c.NameDay > 0)) : [];
        Rebuild();
        await LoadFeedAsync();
    }

    private Dictionary<int, CalendarCategory> CategoryMap() =>
        Calendars.Where(c => c.Category != null).ToDictionary(c => c.Category!.Id, c => c.Category!);

    /// <summary>All visible occurrences in a date range.</summary>
    private List<Occurrence> Collect(DateTime from, DateTime to)
    {
        var map = CategoryMap();
        var hidden = Calendars.Where(c => !c.IsVisible && c.Category != null).Select(c => c.Category!.Id).ToHashSet();
        var list = new List<Occurrence>();

        foreach (var e in _events)
        {
            if (e.CategoryId is int cid && hidden.Contains(cid)) continue;
            var color = e.Color ?? (e.CategoryId is int id && map.TryGetValue(id, out var cat) ? cat.Color : "slate");
            foreach (var (start, end) in Recurrence.Occurrences(e, from, to))
                list.Add(new Occurrence { Kind = OccurrenceKind.Event, Event = e, Start = start, End = end, IsAllDay = e.IsAllDay, Title = string.IsNullOrWhiteSpace(e.Title) ? "(no title)" : e.Title, ColorKey = color, Location = e.Location });
        }

        foreach (var t in _tasks)
        {
            if (t.DueDate is not { } due || due.Date < from.Date || due.Date >= to) continue;
            list.Add(new Occurrence { Kind = OccurrenceKind.Task, Task = t, Start = due, End = t.DueHasTime ? due.AddMinutes(30) : due, IsAllDay = !t.DueHasTime, Title = t.Title, ColorKey = "slate" });
        }

        foreach (var c in _contacts)
        {
            for (int year = from.Year; year <= to.Year; year++)
            {
                if (c.Birthday is { } b)
                {
                    var d = new DateTime(year, b.Month, Math.Min(b.Day, DateTime.DaysInMonth(year, b.Month)));
                    var age = b.Year > 1900 ? $" ({year - b.Year})" : "";
                    if (d >= from.Date && d < to)
                        list.Add(new Occurrence { Kind = OccurrenceKind.Birthday, Contact = c, Start = d, End = d, IsAllDay = true, Title = $"{c.FullName}'s birthday{age}", ColorKey = "rose" });
                }
                // 2.0.0: the name day, in the same layer
                if (c.HasNameDay)
                {
                    var d = new DateTime(year, c.NameDayMonth, Math.Min(c.NameDayOfMonth, DateTime.DaysInMonth(year, c.NameDayMonth)));
                    if (d >= from.Date && d < to)
                        list.Add(new Occurrence { Kind = OccurrenceKind.Birthday, Contact = c, Start = d, End = d, IsAllDay = true, Title = $"{c.FullName}'s name day", ColorKey = "rose" });
                }
            }
        }

        // The other tabs' dates (their layers were chosen when they were loaded).
        foreach (var item in _feed)
        {
            if (item.IsAllDay ? item.Start.Date < from.Date || item.Start.Date >= to : item.End <= from || item.Start >= to) continue;
            list.Add(new Occurrence { Kind = OccurrenceKind.Item, Item = item, Start = item.Start, End = item.End, IsAllDay = item.IsAllDay, Title = item.Title, ColorKey = item.Color });
        }

        // Your own events first, then things to do, then what happened.
        return list.OrderBy(o => o.IsAllDay ? 0 : 1).ThenBy(o => o.Start.Date).ThenBy(o => o.IsHistory ? 1 : 0).ThenBy(o => o.Start).ThenBy(o => o.Title).ToList();
    }

    public void Rebuild()
    {
        if (!_loaded) return;
        OnPropertyChanged(nameof(PeriodTitle));
        if (IsMonth) BuildMonth();
        else if (IsWeek) BuildWeek();
        else BuildAgenda();
        BuildUpcoming();
        BuildMarks();
    }

    private void BuildMonth()
    {
        var first = new DateTime(Anchor.Year, Anchor.Month, 1);
        var start = Format.StartOfWeek(first);
        var occurrences = Collect(start, start.AddDays(42));
        var holidays = _holidays.Marks(start, start.AddDays(42));
        Days.Clear();
        for (int i = 0; i < 42; i++)
        {
            var date = start.AddDays(i);
            var day = new MonthDay
            {
                Date = date,
                IsCurrentMonth = date.Month == first.Month,
                IsToday = date == DateTime.Today,
                IsWeekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday,
                Holiday = holidays.GetValueOrDefault(date)
            };
            var items = occurrences.Where(o => CoversDay(o, date)).ToList();
            foreach (var o in items.Take(3)) day.Items.Add(o);
            day.More = Math.Max(0, items.Count - 3);
            Days.Add(day);
        }
    }

    private static bool CoversDay(Occurrence o, DateTime date) =>
        o.IsAllDay ? o.Start.Date <= date && o.End.Date >= date
                   : o.Start.Date == date || (o.Start.Date < date && o.End > date);

    private void BuildWeek()
    {
        var start = Format.StartOfWeek(Anchor);
        var occurrences = Collect(start, start.AddDays(7));
        var holidays = _holidays.Marks(start, start.AddDays(7));
        WeekColumns.Clear();
        for (int i = 0; i < 7; i++)
        {
            var date = start.AddDays(i);
            var col = new WeekColumn
            {
                Date = date, IsToday = date == DateTime.Today, IsWeekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday,
                Holiday = holidays.GetValueOrDefault(date)
            };
            foreach (var o in occurrences.Where(o => CoversDay(o, date)))
            {
                if (o.IsAllDay) col.AllDay.Add(o);
                else if (o.Start.Date == date) col.Timed.Add(o);
            }
            LayoutDay(col.Timed);
            WeekColumns.Add(col);
        }
    }

    /// <summary>Positions overlapping timed events side by side.</summary>
    private static void LayoutDay(List<Occurrence> items)
    {
        var sorted = items.OrderBy(o => o.Start).ThenByDescending(o => o.End - o.Start).ToList();
        var cluster = new List<Occurrence>();
        var columnsEnd = new List<DateTime>();
        DateTime clusterEnd = DateTime.MinValue;

        void Flush()
        {
            int count = Math.Max(1, columnsEnd.Count);
            foreach (var o in cluster) o.Width = 1.0 / count;
            cluster.Clear();
            columnsEnd.Clear();
        }

        foreach (var o in sorted)
        {
            if (cluster.Count > 0 && o.Start >= clusterEnd) Flush();
            int col = columnsEnd.FindIndex(end => end <= o.Start);
            if (col < 0) { col = columnsEnd.Count; columnsEnd.Add(o.End); }
            else columnsEnd[col] = o.End;
            o.Left = col;
            cluster.Add(o);
            if (o.End > clusterEnd) clusterEnd = o.End;

            var minutes = o.Start.TimeOfDay.TotalMinutes;
            var dayEnd = o.Start.Date.AddDays(1);
            var visibleEnd = o.End < dayEnd ? o.End : dayEnd;
            var duration = Math.Max(20, (visibleEnd - o.Start).TotalMinutes);
            o.Top = minutes / 60 * HourHeight;
            o.Height = Math.Max(22, duration / 60 * HourHeight - 2);
        }
        Flush();
        // Convert column index into a fraction once widths are known.
        foreach (var o in sorted) o.Left *= o.Width;
    }

    /// <summary>The holidays of [from, to) as rows for the agenda and "Coming up" (1.5.19).</summary>
    private List<Occurrence> HolidayRows(DateTime from, DateTime to) => HolidayCalendar.Between(_holidays.Active, from, to)
        .Select(h => new Occurrence
        {
            Kind = OccurrenceKind.Holiday, Holiday = h, Start = h.Date, End = h.Date, IsAllDay = true, Title = h.Label,
            ColorKey = h.IsDayOff ? h.Color : "slate"
        }).ToList();

    private void BuildAgenda()
    {
        var from = Anchor.Date;
        var occurrences = HolidayRows(from, from.AddDays(60)).Concat(Collect(from, from.AddDays(60)));
        var holidays = _holidays.Marks(from, from.AddDays(60));
        Agenda.Clear();
        foreach (var g in occurrences.GroupBy(o => o.Start.Date < from ? from : o.Start.Date).OrderBy(g => g.Key))
        {
            var group = new AgendaGroup { Date = g.Key, Holiday = holidays.GetValueOrDefault(g.Key) };
            group.Items.AddRange(g);
            Agenda.Add(group);
        }
    }

    private void BuildUpcoming()
    {
        Upcoming.Clear();
        var today = DateTime.Today;
        foreach (var o in HolidayRows(today, today.AddDays(8)).Concat(Collect(today, today.AddDays(8)).Where(o => !o.IsDone)
                         .Where(o => o.IsAllDay || o.End >= DateTime.Now))
                     .OrderBy(o => o.Start.Date).ThenBy(o => o.Kind == OccurrenceKind.Holiday ? 0 : 1).ThenBy(o => o.IsAllDay ? 0 : 1).ThenBy(o => o.Start).Take(8))
            Upcoming.Add(o);
        OnPropertyChanged(nameof(HasUpcoming));
    }

    private void BuildMarks()
    {
        var first = new DateTime(Anchor.Year, Anchor.Month, 1).AddDays(-7);
        var dates = Collect(first, first.AddDays(50)).SelectMany(o =>
            o.IsAllDay && o.End.Date > o.Start.Date
                ? Enumerable.Range(0, (o.End.Date - o.Start.Date).Days + 1).Select(i => o.Start.Date.AddDays(i))
                : new[] { o.Start.Date }).Distinct().ToList();
        MarkedDates.Clear();
        foreach (var d in dates) MarkedDates.Add(d);
    }

    // ----- navigation -----

    [RelayCommand]
    private void Previous() => Anchor = IsMonth ? new DateTime(Anchor.Year, Anchor.Month, 1).AddMonths(-1) : Anchor.AddDays(IsWeek ? -7 : -30);

    [RelayCommand]
    private void Next() => Anchor = IsMonth ? new DateTime(Anchor.Year, Anchor.Month, 1).AddMonths(1) : Anchor.AddDays(IsWeek ? 7 : 30);

    [RelayCommand]
    private void Today() => Anchor = DateTime.Today;

    [RelayCommand]
    private void SetView(string? mode)
    {
        if (!string.IsNullOrEmpty(mode)) ViewMode = mode;
    }

    [RelayCommand]
    private void ShowDay(DateTime date)
    {
        Anchor = date;
        ViewMode = "Week";
    }

    // ----- events -----

    public override void OnNewShortcut() => _ = NewEvent(null);

    [RelayCommand]
    private async Task NewEvent(object? at)
    {
        DateTime start;
        bool allDay = false;
        if (at is DateTime dt)
        {
            if (dt.TimeOfDay == TimeSpan.Zero && !IsWeek) { start = dt.Date.AddHours(9); }
            else start = dt;
        }
        else if (at is MonthDay md) start = md.Date.AddHours(9);
        else
        {
            var now = DateTime.Now;
            start = (Anchor.Date == DateTime.Today ? now.Date.AddHours(now.Hour + 1) : Anchor.Date.AddHours(9));
        }
        var e = new CalendarEvent
        {
            Start = start,
            End = start.AddHours(1),
            IsAllDay = allDay,
            CategoryId = Calendars.FirstOrDefault(c => c.IsVisible)?.Category?.Id
        };
        await EditAsync(e, null);
    }

    [RelayCommand]
    private async Task Open(Occurrence? o)
    {
        if (o == null) return;
        switch (o.Kind)
        {
            case OccurrenceKind.Task when o.Task != null:
                _nav.NavigateTo("Tasks", o.Task.Id);
                break;
            case OccurrenceKind.Birthday when o.Contact != null:
                _nav.NavigateTo("Contacts", o.Contact.Id);
                break;
            case OccurrenceKind.Event when o.Event != null:
                await EditAsync(o.Event, o);
                break;
            case OccurrenceKind.Item when o.Item != null:
                _nav.NavigateTo(o.Item.Page, o.Item.Parameter);
                break;
            case OccurrenceKind.Holiday:
                await ManageHolidays(o.Holiday?.Holiday);
                break;
        }
    }

    private async Task EditAsync(CalendarEvent e, Occurrence? occurrence)
    {
        var vm = new EventEditorViewModel(e, CategoryChoices, occurrence?.Start);
        var result = await _dialogs.ShowAsync(vm);
        switch (result as string)
        {
            case "save":
                vm.ApplyTo(e);
                if (e.IsNew)
                {
                    await _store.AddAsync(e);
                    _events.Add(e);
                    _toasts.Success("Event added");
                }
                else
                {
                    e.UpdatedAt = DateTime.Now;
                    await _store.UpdateAsync(e);
                }
                if (!IsVisibleInPeriod(e.Start)) Anchor = e.Start.Date;
                Rebuild();
                break;
            case "delete":
                if (!e.IsNew)
                {
                    await _store.DeleteAsync(e);
                    _events.Remove(e);
                    Rebuild();
                    _toasts.Show("Event deleted", ToastKind.Info, "Undo", async () =>
                    {
                        e.Id = 0;
                        await _store.AddAsync(e);
                        _events.Add(e);
                        Rebuild();
                    });
                }
                break;
            case "delete-one":
                if (occurrence != null)
                {
                    e.AddException(occurrence.Start);
                    await _store.UpdateAsync(e);
                    Rebuild();
                    _toasts.Success("Occurrence removed");
                }
                break;
        }
    }

    private bool IsVisibleInPeriod(DateTime date)
    {
        if (IsMonth) return date.Year == Anchor.Year && date.Month == Anchor.Month;
        if (IsWeek) { var s = Format.StartOfWeek(Anchor); return date >= s && date < s.AddDays(7); }
        return date >= Anchor.Date;
    }

    /// <summary>Drop in month view / all-day row: move to another day keeping the time.</summary>
    [RelayCommand]
    private async Task MoveToDay(DropEventArgs? args)
    {
        if (args?.Data is not Occurrence o) return;
        DateTime? target = args.Target switch
        {
            MonthDay md => md.Date,
            WeekColumn wc => wc.Date,
            _ => null
        };
        if (target == null || target.Value == o.Start.Date) return;
        await MoveAsync(o, target.Value + o.Start.TimeOfDay);
    }

    /// <summary>Drop in the week time grid: new day and time from the pointer position.</summary>
    [RelayCommand]
    private async Task MoveInWeek(DropEventArgs? args)
    {
        if (args?.Data is not Occurrence o || args.Target is not WeekColumn col) return;
        var minutes = (args.Position.Y - args.GrabOffset.Y) / HourHeight * 60;
        minutes = Math.Clamp(Math.Round(minutes / 15) * 15, 0, 24 * 60 - 15);
        var newStart = col.Date.AddMinutes(minutes);
        if (newStart == o.Start) return;
        await MoveAsync(o, newStart, keepAllDay: false);
    }

    public async Task ResizeAsync(Occurrence o, double newHeightPx)
    {
        if (o.Event == null) return;
        var minutes = Math.Max(15, Math.Round(newHeightPx / HourHeight * 60 / 15) * 15);
        var e = o.Event;
        if (e.IsRecurring)
        {
            e.End = e.Start.AddMinutes(minutes);
        }
        else
        {
            e.End = e.Start.AddMinutes(minutes);
        }
        await _store.UpdateAsync(e);
        Rebuild();
    }

    /// <summary>A drop: your task or event moves (1.5.19: with Undo) — a date from another tab changes there.</summary>
    private async Task MoveAsync(Occurrence o, DateTime newStart, bool keepAllDay = true)
    {
        switch (o.Kind)
        {
            case OccurrenceKind.Task when o.Task != null:
            {
                var task = o.Task;
                var old = task.DueDate;
                // the Tasks page, open in the background, reads it again
                await _nav.ForgetPageAsync("Tasks");
                task.DueDate = task.DueHasTime ? newStart : newStart.Date;
                await _store.UpdateAsync(task);
                Rebuild();
                _toasts.Show($"Task moved to {Format.FriendlyDay(newStart)}", ToastKind.Info, "Undo", async () =>
                {
                    try
                    {
                        await _nav.ForgetPageAsync("Tasks");
                        task.DueDate = old;
                        await _store.UpdateAsync(task);
                        Rebuild();
                    }
                    catch (Exception ex) { App.Log("Calendar: undo moving a task", ex); }
                });
                return;
            }
            case OccurrenceKind.Event when o.Event != null:
            {
                var e = o.Event;
                var duration = o.End - o.Start;
                if (e.IsRecurring)
                {
                    // Detach just this occurrence: skip it in the series and create a standalone copy.
                    var skipped = e.RecurrenceExceptions;
                    e.AddException(o.Start);
                    await _store.UpdateAsync(e);
                    var copy = e.CloneDetached();
                    copy.Start = newStart;
                    copy.End = newStart + duration;
                    if (!keepAllDay) copy.IsAllDay = false;
                    await _store.AddAsync(copy);
                    _events.Add(copy);
                    Rebuild();
                    _toasts.Show("Moved this occurrence only", ToastKind.Info, "Undo", async () =>
                    {
                        try
                        {
                            await _store.DeleteForGoodAsync(copy); // taking back what was just added: not for Recently deleted
                            _events.Remove(copy);
                            e.RecurrenceExceptions = skipped;
                            await _store.UpdateAsync(e);
                            Rebuild();
                        }
                        catch (Exception ex) { App.Log("Calendar: undo moving an occurrence", ex); }
                    });
                }
                else
                {
                    var (oldStart, oldEnd, oldAllDay) = (e.Start, e.End, e.IsAllDay);
                    e.Start = newStart;
                    e.End = newStart + duration;
                    if (!keepAllDay && e.IsAllDay)
                    {
                        e.IsAllDay = false;
                        e.End = newStart.AddHours(1);
                    }
                    e.UpdatedAt = DateTime.Now;
                    await _store.UpdateAsync(e);
                    Rebuild();
                    _toasts.Show($"Moved to {Format.FriendlyDay(newStart)}{(e.IsAllDay ? "" : ", " + Format.Time(newStart))}", ToastKind.Info, "Undo", async () =>
                    {
                        try
                        {
                            (e.Start, e.End, e.IsAllDay) = (oldStart, oldEnd, oldAllDay);
                            e.UpdatedAt = DateTime.Now;
                            await _store.UpdateAsync(e);
                            Rebuild();
                        }
                        catch (Exception ex) { App.Log("Calendar: undo moving an event", ex); }
                    });
                }
                return;
            }
            case OccurrenceKind.Item when o.Item?.Move is { } move:
                await MoveItemAsync(o, move, newStart, withTime: !keepAllDay);
                return;
        }
    }

    /// <summary>A bill, a deadline, an expiry date… dropped on another day: it changes in its own tab (1.5.19).</summary>
    private async Task MoveItemAsync(Occurrence o, CalendarMove move, DateTime to, bool withTime)
    {
        CalendarMoveResult? result;
        try { result = await _moves.MoveAsync(_nav, move, o.Title, to, withTime); }
        catch (Exception ex)
        {
            App.Log("Calendar: moving a date from another tab", ex);
            _toasts.Warning("Couldn't move it");
            return;
        }
        if (result == null) return;
        if (result.Undo is not { } undo)
        {
            _toasts.Info(result.Text);
            return;
        }
        await LoadFeedAsync();
        _toasts.Show(result.Text, ToastKind.Info, "Undo", async () =>
        {
            try { await undo(); }
            catch (Exception ex) { App.Log("Calendar: undo a move", ex); }
            await LoadFeedAsync();
        });
    }

    // ----- holidays (1.5.19) -----

    /// <summary>The side panel's switch: holidays on the calendars (and the Today page, the date pickers).</summary>
    public bool ShowHolidays
    {
        get => _settings.Current.ShowHolidays;
        set
        {
            if (_settings.Current.ShowHolidays == value) return;
            _settings.Current.ShowHolidays = value;
            OnPropertyChanged();
        }
    }

    public bool HasHolidays => _holidays.All.Count > 0;

    /// <summary>The next holiday, or what the section is for while there are none.</summary>
    public string HolidaysText
    {
        get
        {
            var all = _holidays.All;
            if (all.Count == 0) return "Days off and days to remember, every year: add your country's, or your own.";
            if (!ShowHolidays) return all.Count == 1 ? "1 holiday kept, not shown" : $"{all.Count} holidays kept, not shown";
            var next = HolidayCalendar.Between(_holidays.Active, DateTime.Today, DateTime.Today.AddYears(1)).FirstOrDefault(h => !h.IsMoved);
            if (next == null) return "None in the coming year";
            var days = (next.Date - DateTime.Today).Days;
            var when = days switch { 0 => "today", 1 => "tomorrow", _ => $"in {days} days" };
            return $"Next: {next.Name}, {HolidayCalendar.DayText(next.Date)} ({when})";
        }
    }

    private void RaiseHolidays()
    {
        OnPropertyChanged(nameof(ShowHolidays));
        OnPropertyChanged(nameof(HasHolidays));
        OnPropertyChanged(nameof(HolidaysText));
    }

    /// <summary>The holidays: a country's or your own, changed, switched off, deleted — Save writes them, Undo puts them back.</summary>
    [RelayCommand]
    private async Task ManageHolidays(CalendarHoliday? select)
    {
        if (!_holidays.IsLoaded) await _holidays.LoadAsync();
        var before = _holidays.All.ToList();
        if (await _dialogs.ShowAsync(new HolidaysDialogViewModel(before, select)) is not List<CalendarHoliday> edited) return;
        try
        {
            var saved = await _holidays.SaveAsync(edited, before);
            if (saved.Added + saved.Changed + saved.Deleted == 0) return;
            var parts = new List<string>();
            if (saved.Added > 0) parts.Add($"{saved.Added} added");
            if (saved.Changed > 0) parts.Add($"{saved.Changed} changed");
            if (saved.Deleted > 0) parts.Add($"{saved.Deleted} deleted");
            var message = "Holidays: " + string.Join(", ", parts);
            // marked private while private items are hidden: gone from the calendar and the list, so say why
            bool hidden = saved.MadePrivate > 0 && !_settings.Current.ShowPrivate;
            if (hidden) message += saved.MadePrivate == 1 ? " — the private one is hidden now" : $" — the {saved.MadePrivate} private ones are hidden now";
            if (!ShowHolidays && saved.Added > 0) ShowHolidays = true;
            _toasts.Show(message, ToastKind.Success, "Undo", async () =>
            {
                try { await _holidays.RestoreAsync(before, saved.AddedIds); }
                catch (Exception ex) { App.Log("Holidays: undo", ex); }
            }, durationMs: hidden ? 6000 : 3600);
        }
        catch (Exception ex)
        {
            App.Log("Holidays: saving", ex);
            _toasts.Error("Couldn't save the holidays");
        }
    }

    // ----- calendars -----

    [RelayCommand]
    private async Task ToggleCalendar(CalendarFilter? filter)
    {
        if (filter?.Category == null) return;
        filter.Category.IsVisible = filter.IsVisible;
        await _store.UpdateAsync(filter.Category);
        Rebuild();
    }

    [RelayCommand]
    private async Task NewCalendar()
    {
        var name = await _dialogs.PromptAsync("New calendar", "Calendars group events and can be shown or hidden.", "", "e.g. Sport, Travel, School", "Create");
        if (string.IsNullOrWhiteSpace(name)) return;
        var colors = Palettes.Tags.Select(t => t.Key).ToList();
        var cat = new CalendarCategory { Name = name, Color = colors[(Calendars.Count + 4) % colors.Count], SortOrder = Calendars.Count };
        await _store.AddAsync(cat);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task RenameCalendar(CalendarFilter? filter)
    {
        if (filter?.Category == null) return;
        var name = await _dialogs.PromptAsync("Rename calendar", null, filter.Category.Name, "Calendar name", "Rename");
        if (string.IsNullOrWhiteSpace(name)) return;
        filter.Category.Name = name;
        filter.Title = name;
        await _store.UpdateAsync(filter.Category);
        await LoadAsync();
    }

    public async Task SetCalendarColorAsync(CalendarFilter filter, string color)
    {
        if (filter.Category == null) return;
        filter.Category.Color = color;
        filter.ColorKey = color;
        await _store.UpdateAsync(filter.Category);
        Rebuild();
    }

    [RelayCommand]
    private async Task DeleteCalendar(CalendarFilter? filter)
    {
        if (filter?.Category == null) return;
        int count = _events.Count(e => e.CategoryId == filter.Category.Id);
        if (!await _dialogs.ConfirmAsync("Delete calendar", count == 0
                ? $"Delete “{filter.Category.Name}”?"
                : $"Delete “{filter.Category.Name}” and its {count} event(s)?", "Delete", danger: true)) return;
        var toDelete = _events.Where(e => e.CategoryId == filter.Category.Id).ToList();
        var category = filter.Category;
        // one entry in Recently deleted: the calendar with its events
        await _store.BinAsync(category, db =>
        {
            db.RemoveRange(toDelete);
            db.Remove(category);
            db.SaveChanges();
        });
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ImportIcs()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Import calendar", Filter = "iCalendar (*.ics)|*.ics" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var imported = IcsService.Parse(await System.IO.File.ReadAllTextAsync(dialog.FileName));
            int? cat = Calendars.FirstOrDefault()?.Category?.Id;
            foreach (var e in imported) e.CategoryId = cat;
            await _store.AddRangeAsync(imported);
            await LoadAsync();
            _toasts.Success($"Imported {imported.Count} event(s)");
        }
        catch (Exception ex)
        {
            _toasts.Error("Couldn't read that file: " + ex.Message);
        }
    }

    [RelayCommand]
    private async Task ExportIcs()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Export calendar", FileName = "Satchel calendar.ics", Filter = "iCalendar (*.ics)|*.ics" };
        if (dialog.ShowDialog() != true) return;
        await System.IO.File.WriteAllTextAsync(dialog.FileName, IcsService.Build(_events));
        _toasts.Success($"Exported {_events.Count} event(s) (unencrypted)");
    }

    public void Dispose()
    {
        _clock.Stop();
        _holidays.Changed -= OnHolidaysChanged;
    }
}
