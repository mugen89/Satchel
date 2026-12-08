using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

// ===== 2.0.0 (40): widgets for the tabs that had none — Habits, Meters, Travel, Licences & keys, Home & car, Meals,
// Highlights, Recently changed and Audiobooks. Each starts in "Add widgets" and steps aside while its tab is private and hidden.

/// <summary>2.0.0: the habits due today — ticked here (a counted one: once more), with their streaks, as on Today.</summary>
public sealed partial class HabitsWidget : WidgetViewModel
{
    private readonly HabitService? _habits;
    private List<HabitTodayRow> _rows = [];
    /// <summary>A tap of the widget's own: the service's Changed is for the others.</summary>
    private bool _tapping;

    public HabitsWidget(DashboardViewModel owner) : base(owner)
    {
        _habits = DashboardViewModel.Service<HabitService>();
        if (_habits != null) _habits.Changed += OnHabitChanged;
    }

    public override string Key => "habits";
    public override string Title => "Habits today";
    public override string Glyph => Glyphs.Habit;
    public override string ActionText => "Habits";
    public override string ActionPage => "Habits";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 8;

    public ObservableCollection<HabitTodayRow> Items { get; } = [];
    /// <summary>"2 of 4 done".</summary>
    [ObservableProperty] private string _caption = "";
    [ObservableProperty] private string _moreText = "";
    /// <summary>There are habits, none of them due today.</summary>
    [ObservableProperty] private bool _isFreeDay;

    public bool HasMore => MoreText.Length > 0;
    partial void OnMoreTextChanged(string value) => OnPropertyChanged(nameof(HasMore));

    private sealed record HabitsToday(int Count, List<HabitTodayRow> Rows);

    public override async Task<object?> LoadAsync(DashboardData data)
    {
        if (_habits == null) return null;
        var today = DateTime.Today;
        var habits = await Owner.Store.ListAsync<Habit>(q => q.Where(h => !h.IsPaused).OrderBy(h => h.SortOrder).ThenBy(h => h.CreatedAt));
        var due = habits.Where(h => HabitMath.IsDue(h, today)).ToList();
        var counts = await _habits.CountsAsync(due.Select(h => h.Id).ToList());
        return new HabitsToday(habits.Count, due.Select(h => Work(new HabitTodayRow(h, today), counts.TryGetValue(h.Id, out var c) ? c : [])).ToList());
    }

    private static HabitTodayRow Work(HabitTodayRow row, IReadOnlyDictionary<DateTime, int> counts)
    {
        row.CountThatDay = HabitMath.CountOn(counts, row.Day);
        row.Count = HabitMath.CountNow(row.Habit, counts, row.Day);
        row.Streak = HabitMath.Streak(row.Habit, counts, row.Day);
        return row;
    }

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var today = data.Get<HabitsToday>(Key);
        _rows = today?.Rows ?? [];
        IsFreeDay = today is { Count: > 0 } && _rows.Count == 0;
        foreach (var r in _rows.Take(Capacity)) Items.Add(r);
        MoreText = _rows.Count > Capacity ? $"+ {_rows.Count - Capacity} more" : "";
        RaiseCaption();
        IsEmpty = today is not { Count: > 0 };
    }

    private void RaiseCaption() => Caption = _rows.Count == 0 ? "" : $"{_rows.Count(r => r.IsDone)} of {_rows.Count} done";

    private async Task RefreshRowAsync(HabitTodayRow row)
    {
        if (_habits == null) return;
        var counts = await _habits.CountsAsync([row.Habit.Id]);
        Work(row, counts.TryGetValue(row.Habit.Id, out var c) ? c : []);
        RaiseCaption();
    }

    /// <summary>Ticked (a counted one: once more); ticked already: unticked. Said once it's done, with the streak.</summary>
    [RelayCommand]
    private async Task Tap(HabitTodayRow? row)
    {
        if (row == null || _habits == null) return;
        bool was = row.IsDone;
        _tapping = true;
        try { await _habits.TapAsync(row.Habit, row.Day, row.CountThatDay); }
        finally { _tapping = false; }
        await RefreshRowAsync(row);
        if (!was && row.IsDone)
            Owner.Toasts.Show(row.Streak > 1 ? $"{row.Name} — {HabitMath.StreakText(row.Habit, row.Streak)} in a row" : $"{row.Name} — done", ToastKind.Success, durationMs: 2600);
    }

    /// <summary>A counted one: once fewer today.</summary>
    [RelayCommand]
    private async Task Less(HabitTodayRow? row)
    {
        if (row == null || _habits == null || row.CountThatDay <= 0) return;
        _tapping = true;
        try { await _habits.AddAsync(row.Habit.Id, row.Day, -1); }
        finally { _tapping = false; }
        await RefreshRowAsync(row);
    }

    [RelayCommand]
    private void Open(HabitTodayRow? row)
    {
        if (row != null) Owner.Navigator.NavigateTo("Habits", row.Habit.Id);
    }

    [RelayCommand] private void New() => Owner.Navigator.NavigateTo("Habits", "new-habit");

    /// <summary>Ticked in the Habits tab, on Today or from a reminder: the row catches up (another habit: read again).</summary>
    private void OnHabitChanged(int id) => System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
    {
        if (_tapping || !Owner.Widgets.Contains(this)) return;
        if (_rows.FirstOrDefault(r => r.Habit.Id == id) is { } row) _ = RefreshRowAsync(row);
        else _ = Owner.RefreshWidgetAsync(this);
    });

    public override void Detach()
    {
        if (_habits != null) _habits.Changed -= OnHabitChanged;
    }
}

/// <summary>2.0.0: a meter on the dashboard — when it was last read, this month's use and cost, and whether it's time to read it.</summary>
public sealed class MeterLine
{
    public required UtilityMeter Meter { get; init; }
    public string Name => Meter.DisplayName;
    public string Glyph => Meter.Glyph;
    public string Color => Meter.Color;
    /// <summary>"read 12 days ago · 45,764.71 kWh".</summary>
    public required string LastText { get; init; }
    /// <summary>"≈ 142 kWh this month · ≈ €31.20" ("": not enough readings yet).</summary>
    public required string MonthText { get; init; }
    public bool HasMonth => MonthText.Length > 0;
    /// <summary>Its day to be read has come.</summary>
    public required bool IsDue { get; init; }
}

/// <summary>2.0.0: the meters — the ones to read first, each with this month's use; Read writes one down in Meters.</summary>
public sealed partial class MetersWidget : WidgetViewModel
{
    public MetersWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "meters";
    public override string Title => "Meters";
    public override string Glyph => Glyphs.Gauge;
    public override string ActionText => "Meters";
    public override string ActionPage => "Meters";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 4;

    public ObservableCollection<MeterLine> Items { get; } = [];
    /// <summary>"1 to read" ("": none).</summary>
    [ObservableProperty] private string _caption = "";

    private sealed record MetersRead(List<UtilityMeter> Meters, List<MeterReading> Readings);

    public override object? Load(AppDbContext db, DashboardData data) =>
        new MetersRead(db.UtilityMeters.OrderBy(m => m.SortOrder).ThenBy(m => m.CreatedAt).ToList(), db.MeterReadings.ToList());

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var read = data.Get<MetersRead>(Key);
        if (read == null || read.Meters.Count == 0)
        {
            Caption = "";
            IsEmpty = true;
            return;
        }
        var today = DateTime.Today;
        var lines = read.Meters.Select(m => Line(m, read.Readings.Where(r => r.MeterId == m.Id), today)).ToList();
        foreach (var line in lines.OrderByDescending(l => l.IsDue).Take(Capacity)) Items.Add(line);
        int due = lines.Count(l => l.IsDue);
        Caption = due == 0 ? "" : due == 1 ? "1 to read" : $"{due} to read";
        IsEmpty = false;
    }

    /// <summary>As the Meters tab puts it: when it was last read and what it showed; this month so far (or at this pace).</summary>
    internal static MeterLine Line(UtilityMeter m, IEnumerable<MeterReading> readings, DateTime today)
    {
        var ordered = MeterMath.Ordered(readings);
        var last = ordered.LastOrDefault();
        var month = "";
        if (MeterMath.ThisMonth(m, MeterMath.Periods(m, ordered), today) is { } t)
        {
            string about = t.Whole ? "" : "≈ ";
            month = about + MeterMath.Amount(Math.Round(t.Use, t.Use >= 100 ? 0 : 1), m.Unit) + " this month"
                    + (t.Cost is { } cost ? " · " + about + Subscription.FormatMoney(cost, m.Currency) : "");
        }
        return new MeterLine
        {
            Meter = m,
            LastText = last == null ? "not read yet" : $"{MeterMath.ReadAgo(last.Date, today)} · {MeterMath.Figure(last.Value, m.Unit)}",
            MonthText = month,
            IsDue = MeterMath.IsDueToRead(m, last?.Date, today),
        };
    }

    [RelayCommand]
    private void Open(MeterLine? line)
    {
        if (line != null) Owner.Navigator.NavigateTo("Meters", line.Meter.Id);
    }

    /// <summary>Its reading to write down (in Meters), due or not.</summary>
    [RelayCommand]
    private void Read(MeterLine? line)
    {
        if (line != null) Owner.Navigator.NavigateTo("Meters", MetersViewModel.ReadNowPrefix + line.Meter.Id);
    }

    [RelayCommand] private void New() => Owner.Navigator.NavigateTo("Meters", "new-meter");
}

/// <summary>2.0.0: a trip on the dashboard: how soon (or which day of it), its dates and how far the packing is.</summary>
public sealed class TripCard
{
    public required Trip Trip { get; init; }
    public string Name => Trip.DisplayName;
    public string Place => Trip.Name.Trim().Length > 0 ? Trip.Place.Trim() : "";
    public bool HasPlace => Place.Length > 0;
    public string Color => Trip.Color;
    public byte[]? Picture => Trip.Picture;
    public bool HasPicture => Trip.HasPicture;
    /// <summary>"In 30 days", "Tomorrow", "Day 2 of 4".</summary>
    public required string StateText { get; init; }
    /// <summary>"7–10 Jan 2027 · 4 days".</summary>
    public required string WhenText { get; init; }
    /// <summary>"5 of 12 packed" ("": no packing list).</summary>
    public required string PackText { get; init; }
    public bool HasPack => PackText.Length > 0;
    public required bool IsNow { get; init; }
    /// <summary>A short line for the trips after the first: "In 3 months · Vell".</summary>
    public string LaterText => HasPlace ? $"{StateText} · {Place}" : StateText;
}

/// <summary>2.0.0: the trip under way, or the next one — its picture, when, the packing — and the ones after it.</summary>
public sealed partial class TravelWidget : WidgetViewModel
{
    public TravelWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "travel";
    public override string Title => "Next trip";
    public override string Glyph => Glyphs.Airplane;
    public override string ActionText => "Travel";
    public override string ActionPage => "Travel";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 3;

    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasNext))] private TripCard? _next;
    public ObservableCollection<TripCard> Later { get; } = [];
    public bool HasNext => Next != null;
    public bool HasLater => Later.Count > 0;

    private sealed record TripsRead(List<Trip> Trips, List<(int TripId, bool IsPacked)> Packs);

    public override object? Load(AppDbContext db, DashboardData data)
    {
        var today = DateTime.Today;
        var trips = db.Trips.Where(t => t.StartsOn != null && t.StartsOn >= today.AddDays(-400)).ToList()
            .Where(t => TravelMath.StateOf(t, today) is TravelMath.State.Now or TravelMath.State.Coming).ToList();
        var ids = trips.Select(t => t.Id).ToList();
        var packs = db.TripPacks.Where(p => ids.Contains(p.TripId)).Select(p => new { p.TripId, p.IsPacked }).ToList().Select(p => (p.TripId, p.IsPacked)).ToList();
        return new TripsRead(trips, packs);
    }

    public override void Update(DashboardData data)
    {
        Later.Clear();
        var read = data.Get<TripsRead>(Key);
        var today = DateTime.Today;
        var cards = (read?.Trips ?? []).OrderByDescending(t => TravelMath.StateOf(t, today) == TravelMath.State.Now).ThenBy(t => t.StartsOn).ThenBy(t => t.Id)
            .Select(t => Card(t, read!.Packs.Count(p => p.TripId == t.Id && p.IsPacked), read.Packs.Count(p => p.TripId == t.Id), today)).ToList();
        Next = cards.FirstOrDefault();
        foreach (var c in cards.Skip(1).Take(Math.Max(0, Capacity - 1))) Later.Add(c);
        OnPropertyChanged(nameof(HasLater));
        IsEmpty = Next == null;
    }

    internal static TripCard Card(Trip t, int packed, int all, DateTime today) => new()
    {
        Trip = t,
        StateText = TravelMath.StateText(t, today),
        WhenText = TravelMath.WhenText(t),
        PackText = all == 0 ? "" : TravelMath.PackedText(packed, all),
        IsNow = TravelMath.StateOf(t, today) == TravelMath.State.Now,
    };

    [RelayCommand]
    private void Open(TripCard? card)
    {
        card ??= Next;
        if (card != null) Owner.Navigator.NavigateTo("Travel", card.Trip.Id);
    }

    [RelayCommand] private void New() => Owner.Navigator.NavigateTo("Travel", "new-trip");
}

/// <summary>2.0.0: a licence or key whose end, renewal or day to redeem by comes up.</summary>
public sealed class LicenseLine
{
    public required LicenseKey Key { get; init; }
    public string Name => Key.DisplayName;
    public string Glyph => Key.Glyph;
    public string Color => Key.Color;
    /// <summary>"Renews on 03/01/2027 — in 12 days", "Ended on 03/01/2026".</summary>
    public required string EndText { get; init; }
    public required bool IsSoon { get; init; }
    public required bool IsPast { get; init; }
}

/// <summary>2.0.0: Licences &amp; keys — what ends, renews or must be redeemed next, the nearest first.</summary>
public sealed partial class LicensesWidget : WidgetViewModel
{
    public LicensesWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "licenses";
    public override string Title => "Licences & keys";
    public override string Glyph => Glyphs.Key;
    public override string ActionText => "All";
    public override string ActionPage => "Licenses";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 5;

    /// <summary>How long after its end an ended one still shows.</summary>
    public const int EndedDays = 30;

    public ObservableCollection<LicenseLine> Items { get; } = [];
    /// <summary>"12 keys · 2 soon".</summary>
    [ObservableProperty] private string _caption = "";
    /// <summary>Keys kept, none with a date coming up.</summary>
    [ObservableProperty] private bool _isQuiet;

    public override object? Load(AppDbContext db, DashboardData data) => db.LicenseKeys.ToList();

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var keys = (data.Get<List<LicenseKey>>(Key) ?? []).Where(k => k.State != LicenseState.GivenAway).ToList();
        var today = DateTime.Today;
        var dated = keys.Select(k => (Key: k, Left: LicenseMath.DaysLeft(k, today))).Where(x => x.Left is int d && d >= -EndedDays)
            .OrderBy(x => x.Left).ThenBy(x => x.Key.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var (k, _) in dated.Take(Capacity))
            Items.Add(new LicenseLine { Key = k, EndText = LicenseMath.EndText(k, today), IsSoon = LicenseMath.IsSoon(k, today), IsPast = LicenseMath.IsPast(k, today) });
        int soon = keys.Count(k => LicenseMath.IsSoon(k, today) || (LicenseMath.IsPast(k, today) && LicenseMath.DaysLeft(k, today) >= -EndedDays));
        Caption = keys.Count == 0 ? "" : (keys.Count == 1 ? "1 key" : $"{keys.Count} keys") + (soon > 0 ? $" · {soon} soon" : "");
        IsQuiet = keys.Count > 0 && Items.Count == 0;
        IsEmpty = keys.Count == 0;
    }

    [RelayCommand]
    private void Open(LicenseLine? line)
    {
        if (line != null) Owner.Navigator.NavigateTo("Licenses", line.Key.Id);
    }

    [RelayCommand] private void New() => Owner.Navigator.NavigateTo("Licenses", "new-key");
}

/// <summary>2.0.0: Home &amp; car — the jobs that are late or due soon (a service, a filter, the car's check), done from here.</summary>
public sealed partial class HomeWidget : WidgetViewModel
{
    private readonly HomeService? _home;
    private HomeData? _data;

    public HomeWidget(DashboardViewModel owner) : base(owner) => _home = DashboardViewModel.Service<HomeService>();

    public override string Key => "home";
    public override string Title => "Home & car";
    public override string Glyph => Glyphs.Repair;
    public override string ActionText => "Home & car";
    public override string ActionPage => "HomeCar";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 4;

    public ObservableCollection<HomeJobRow> Items { get; } = [];
    /// <summary>"2 late · 1 soon".</summary>
    [ObservableProperty] private string _caption = "";
    /// <summary>Nothing due soon: the next one, said ("Boiler service · in 3 months").</summary>
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasNextText))] private string _nextText = "";
    public bool HasNextText => NextText.Length > 0;

    public override async Task<object?> LoadAsync(DashboardData data) => _home == null ? null : await _home.LoadAsync();

    public override void Update(DashboardData data)
    {
        Items.Clear();
        _data = data.Get<HomeData>(Key);
        var today = DateTime.Today;
        var rows = (_data?.Jobs ?? []).Where(j => _data!.Item(j.ItemId) is not { IsGone: true }).Select(j => new HomeJobRow(j, _data!, today)).ToList();
        var due = rows.Where(r => r.Due >= HomeDue.Soon).OrderByDescending(r => r.Due).ThenBy(r => r.Job.DueOn ?? DateTime.MaxValue).ThenBy(r => r.Title).ToList();
        foreach (var r in due.Take(Capacity)) Items.Add(r);
        int late = due.Count(r => r.Due == HomeDue.Late), soon = due.Count - late;
        Caption = string.Join(" · ", new[] { late > 0 ? $"{late} late" : "", soon > 0 ? $"{soon} soon" : "" }.Where(s => s.Length > 0));
        var next = rows.Where(r => r.Due == HomeDue.Later).OrderBy(r => r.Job.DueOn ?? DateTime.MaxValue).FirstOrDefault();
        NextText = due.Count == 0 && next != null ? $"{next.Title} · {next.DueText}" : "";
        IsEmpty = rows.Count == 0;
    }

    [RelayCommand]
    private void Open(HomeJobRow? row)
    {
        if (row != null) Owner.Navigator.NavigateTo("HomeCar", new HomeTarget("Job", row.Job.Id));
    }

    /// <summary>Done (when, the distance, what it cost — as in Home &amp; car): the next date worked out, with Undo.</summary>
    [RelayCommand]
    private async Task Done(HomeJobRow? row)
    {
        if (row?.Job is not { } job || _home == null || _data == null) return;
        var currency = string.IsNullOrWhiteSpace(Owner.Settings.Current.Currency) ? "EUR" : Owner.Settings.Current.Currency;
        bool vehicle = row.Item?.IsVehicle == true;
        var dialog = new HomeDoneDialogViewModel(job, row.ForText, vehicle, _data.OdometerOf(job.ItemId), currency);
        if (await Owner.Dialogs.ShowAsync(dialog) is not true) return;
        var done = await _home.MarkDoneAsync(job, dialog.DoneDate, dialog.Km, dialog.Cost, dialog.Note);
        _home.RaiseChanged();
        await Owner.RefreshWidgetAsync(this);
        int odometer = _data.OdometerOf(job.ItemId);
        var next = job.DueOn != null || job.DueKm > 0 ? "next " + HomeMath.DueText(job, DateTime.Today, odometer) : "no next date";
        Owner.Toasts.Show($"{job.DisplayTitle} done — {next}", ToastKind.Success, "Undo", async () =>
        {
            await done.Undo();
            _home.RaiseChanged();
            await Owner.RefreshWidgetAsync(this);
        }, durationMs: 8000);
    }

    [RelayCommand] private void New() => Owner.Navigator.NavigateTo("HomeCar", "new-job");
}

/// <summary>2.0.0: a planned meal on the dashboard, ticked as cooked here.</summary>
public sealed partial class MealLine(MealEntry meal) : ObservableObject
{
    public MealEntry Meal { get; } = meal;
    public string Title => Meal.DisplayTitle;
    public string SlotTitle => Meal.SlotTitle;
    [ObservableProperty] private bool _isCooked = meal.IsCooked;
}

/// <summary>2.0.0: Meals — what's planned for today and tomorrow, ticked as cooked (into the Recipe book's log too).</summary>
public sealed partial class MealsWidget : WidgetViewModel
{
    private readonly MealService? _meals;

    public MealsWidget(DashboardViewModel owner) : base(owner) => _meals = DashboardViewModel.Service<MealService>();

    public override string Key => "meals";
    public override string Title => "Meals";
    public override string Glyph => Glyphs.Groceries;
    public override string ActionText => "This week";
    public override string ActionPage => "Meals";
    public override object? ActionParameter => new MealTarget("Week", DateTime.Today);
    public override bool HasOwnData => true;

    public ObservableCollection<MealLine> Today { get; } = [];
    public ObservableCollection<MealLine> Tomorrow { get; } = [];
    public bool HasToday => Today.Count > 0;
    public bool HasTomorrow => Tomorrow.Count > 0;
    /// <summary>"Tomorrow" or its day's name… (the day after today, as it's said elsewhere).</summary>
    public string TomorrowTitle => Format.FriendlyDay(DateTime.Today.AddDays(1));

    public override object? Load(AppDbContext db, DashboardData data)
    {
        var today = DateTime.Today;
        var end = today.AddDays(2);
        return db.MealEntries.Where(m => m.Date >= today && m.Date < end).ToList()
            .OrderBy(m => m.Date).ThenBy(m => m.Slot).ThenBy(m => m.SortOrder).ThenBy(m => m.Id).ToList();
    }

    public override void Update(DashboardData data)
    {
        Today.Clear();
        Tomorrow.Clear();
        var meals = data.Get<List<MealEntry>>(Key) ?? [];
        var today = DateTime.Today;
        foreach (var m in meals) (m.Date.Date == today ? Today : Tomorrow).Add(new MealLine(m));
        OnPropertyChanged(nameof(HasToday));
        OnPropertyChanged(nameof(HasTomorrow));
        OnPropertyChanged(nameof(TomorrowTitle));
        IsEmpty = meals.Count == 0;
    }

    /// <summary>Cooked (or not after all) — a recipe's goes into the Recipe book's log, as in Meals; Undo.</summary>
    [RelayCommand]
    private async Task ToggleCooked(MealLine? line)
    {
        if (line == null || _meals == null) return;
        var meal = line.Meal;
        bool cooked = !meal.IsCooked;
        await _meals.SetCookedAsync(meal, cooked);
        line.IsCooked = meal.IsCooked;
        await AfterCookedAsync();
        if (!cooked) return;
        Owner.Toasts.Show(meal.HasRecipe ? $"Cooked: {meal.DisplayTitle} — it's in the Recipe book too" : $"Cooked: {meal.DisplayTitle}", ToastKind.Success, "Undo", async () =>
        {
            await _meals.SetCookedAsync(meal, false);
            line.IsCooked = meal.IsCooked;
            await AfterCookedAsync();
        });
    }

    /// <summary>The Recipe book reads its counts again when it opens next; Meals catches up.</summary>
    private async Task AfterCookedAsync()
    {
        await Owner.Navigator.ForgetPageAsync("Recipes");
        _meals?.RaiseChanged();
    }

    [RelayCommand]
    private void Open(MealLine? line)
    {
        if (line != null) Owner.Navigator.NavigateTo("Meals", new MealTarget("Week", line.Meal.Date, line.Meal.Id));
    }

    [RelayCommand] private void Plan() => Owner.Navigator.NavigateTo("Meals", "new-meal");
}

/// <summary>
/// 2.0.0: Highlights — one of the day's few (the same ones as on Today, picked once a day): starred, put to rest, or the next
/// one; a click opens it where it's kept.
/// </summary>
public sealed partial class HighlightsWidget : WidgetViewModel
{
    private readonly HighlightService? _highlights;
    private List<HighlightRow> _rows = [];
    private int _at;

    public HighlightsWidget(DashboardViewModel owner) : base(owner) => _highlights = DashboardViewModel.Service<HighlightService>();

    public override string Key => "highlights";
    public override string Title => "A highlight";
    public override string Glyph => Glyphs.Highlight;
    public override string ActionText => "Highlights";
    public override string ActionPage => "Highlights";
    public override bool HasOwnData => true;

    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasCurrent))] private HighlightRow? _current;
    public bool HasCurrent => Current != null;
    /// <summary>"1 of 3" (the day's few); "" for one.</summary>
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasOthers))] private string _countText = "";
    public bool HasOthers => CountText.Length > 0;

    public override async Task<object?> LoadAsync(DashboardData data) =>
        _highlights == null ? null : await _highlights.TodayAsync(DateTime.Today);

    public override void Update(DashboardData data)
    {
        _rows = data.Get<List<HighlightRow>>(Key) ?? [];
        if (_at >= _rows.Count) _at = 0;
        Show();
    }

    private void Show()
    {
        Current = _rows.Count == 0 ? null : _rows[Math.Clamp(_at, 0, _rows.Count - 1)];
        CountText = _rows.Count > 1 ? $"{_at + 1} of {_rows.Count}" : "";
        IsEmpty = Current == null;
    }

    /// <summary>The next of the day's few.</summary>
    [RelayCommand]
    private void Next()
    {
        if (_rows.Count < 2) return;
        _at = (_at + 1) % _rows.Count;
        Show();
    }

    [RelayCommand]
    private void Open()
    {
        if (Current is { } row) Owner.Navigator.NavigateTo(HighlightMath.PageOf(row.Kind), HighlightMath.OpenParameter(row));
    }

    [RelayCommand]
    private async Task Star()
    {
        if (Current is not { } row || _highlights == null) return;
        await _highlights.SetStarredAsync(row, !row.IsStarred);
        Owner.Toasts.Show(row.IsStarred ? "Starred — it comes back sooner" : "Not starred any more", ToastKind.Success);
    }

    /// <summary>"Not again": off the dashboard and Today, and it doesn't come back (Undo).</summary>
    [RelayCommand]
    private async Task Rest()
    {
        if (Current is not { } row || _highlights == null) return;
        await _highlights.SetRestingAsync(row, true);
        int at = _rows.IndexOf(row);
        _rows.Remove(row);
        if (_at >= _rows.Count) _at = 0;
        Show();
        Owner.Toasts.Show("It won't come back — it's under Resting in Highlights", ToastKind.Success, "Undo", async () =>
        {
            await _highlights.SetRestingAsync(row, false);
            if (!_rows.Contains(row)) _rows.Insert(Math.Clamp(at, 0, _rows.Count), row);
            _at = _rows.IndexOf(row);
            Show();
        });
    }
}

/// <summary>2.0.0: a row of Recently changed on the dashboard: the time today, the day before that.</summary>
public sealed class RecentLine(RecentRow row)
{
    public RecentRow Row { get; } = row;
    public string Title => Row.Title;
    public string Glyph => Row.Glyph;
    public bool IsNew => Row.IsNew;
    /// <summary>"task · Tasks".</summary>
    public string What => Row.Count > 1 || string.Equals(Row.What, Row.TabTitle, StringComparison.OrdinalIgnoreCase) ? Row.What : $"{Row.What} · {Row.TabTitle}";
    public string When => Row.ChangedAt.Date == DateTime.Today ? Format.Time(Row.ChangedAt) : Format.FriendlyDay(Row.ChangedAt);
    /// <summary>"task · Tasks · new".</summary>
    public string Detail => IsNew ? What + " · new" : What;
}

/// <summary>2.0.0: Recently changed — what you added and changed lately in any tab, newest first, a click from where it is.</summary>
public sealed partial class RecentWidget : WidgetViewModel
{
    public RecentWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "recent";
    public override string Title => "Recently changed";
    public override string Glyph => Glyphs.History;
    public override string ActionText => "All";
    public override string ActionPage => "Recent";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 6;

    /// <summary>How far back it looks.</summary>
    public const int Days = 7;

    public ObservableCollection<RecentLine> Items { get; } = [];

    public override async Task<object?> LoadAsync(DashboardData data)
    {
        var since = DateTime.Today.AddDays(-Days);
        return RecentViewModel.Rows(await Owner.Store.RecentAsync(since), since);
    }

    public override void Update(DashboardData data)
    {
        Items.Clear();
        foreach (var r in (data.Get<List<RecentRow>>(Key) ?? []).Take(Capacity)) Items.Add(new RecentLine(r));
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private void Open(RecentLine? line)
    {
        if (line != null) Owner.Navigator.NavigateTo(line.Row.Tab, line.Row.Open);
    }
}

/// <summary>2.0.0: Audiobooks — the books you're listening to, the latest first: how far, and Continue where you stopped.</summary>
public sealed partial class AudiobooksWidget : WidgetViewModel
{
    public AudiobooksWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "audiobooks";
    public override string Title => "Continue listening";
    public override string Glyph => Glyphs.Book;
    public override string ActionText => "Audiobooks";
    public override string ActionPage => "Music";
    public override object? ActionParameter => "books";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 3;

    public ObservableCollection<BookCard> Items { get; } = [];

    public override object? Load(AppDbContext db, DashboardData data) =>
        db.Audiobooks.Where(b => b.FinishedAt == null && (b.LastPlayedAt != null || b.Part > 0 || b.Position > 0))
            .OrderByDescending(b => b.LastPlayedAt).Take(30).ToList();

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var player = Owner.Music;
        foreach (var b in (data.Get<List<Audiobook>>(Key) ?? []).Take(Capacity))
        {
            // the book in the player: its own copy, so the place shown is the one being kept
            var card = new BookCard(player.PlayingBook is { } playing && playing.Id == b.Id ? playing : b);
            card.Update(player);
            Items.Add(card);
        }
        IsEmpty = Items.Count == 0;
    }

    /// <summary>The book playing moves on: its place and the button follow.</summary>
    public override void OnClock(DateTime now)
    {
        if (Items.Count == 0) return;
        var player = Owner.Music;
        foreach (var card in Items)
            if (card.IsLoaded || player.PlayingBook?.Id == card.Book.Id) card.Update(player);
    }

    /// <summary>Goes on where you stopped (playing: pause); not on this computer: said.</summary>
    [RelayCommand]
    private void Play(BookCard? card)
    {
        if (card == null) return;
        var player = Owner.Music;
        if (player.PlayingBook?.Id == card.Book.Id && player.HasTrack)
        {
            player.PlayPause();
            card.Update(player);
            return;
        }
        if (!AudiobookService.IsHere(card.Book))
        {
            card.IsHere = false;
            Owner.Toasts.Warning($"“{card.Title}” isn't on this computer — is the drive plugged in?");
            return;
        }
        card.IsHere = true;
        if (!player.PlayBook(card.Book, card.Book.Part, card.Book.Position)) Owner.Toasts.Warning($"“{card.Title}” has no files to play");
        foreach (var c in Items) c.Update(player);
    }

    [RelayCommand]
    private void Open(BookCard? card)
    {
        if (card != null) Owner.Navigator.NavigateTo("Music", "book:" + card.Book.Id);
    }
}
