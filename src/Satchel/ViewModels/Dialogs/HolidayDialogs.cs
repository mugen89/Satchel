using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>One holiday in the manager: an edited copy, and what the list and the editor say about it (1.5.19).</summary>
public sealed partial class HolidayRow : ObservableObject
{
    private readonly HolidaysDialogViewModel _owner;
    private bool _fixing;

    public HolidayRow(CalendarHoliday item, HolidaysDialogViewModel owner)
    {
        Item = item;
        _owner = owner;
        item.PropertyChanged += OnItemChanged;
    }

    public CalendarHoliday Item { get; }
    [ObservableProperty] private bool _isSelected;
    /// <summary>"Next: Fri 25 Dec 2026", for the list.</summary>
    [ObservableProperty] private string _nextText = "";

    public string Name => HolidayCalendar.NameOf(Item);
    public bool HasName => Item.Name.Trim().Length > 0;
    public string RuleText => HolidayCalendar.RuleText(Item);
    public string ShiftText => HolidayCalendar.ShiftText(Item);
    public string Summary => ShiftText.Length > 0 ? $"{RuleText} · {ShiftText}" : RuleText;

    // ----- the editor -----

    /// <summary>"Fixed" (a date every year), "Weekday" (the last Monday of May), "Easter" (Western or Orthodox) or "Once".</summary>
    public string RuleKind
    {
        get => Item.Rule switch
        {
            HolidayRule.Weekday => "Weekday",
            HolidayRule.Easter or HolidayRule.OrthodoxEaster => "Easter",
            HolidayRule.Once => "Once",
            _ => "Fixed"
        };
        set
        {
            if (value == RuleKind) return;
            switch (value)
            {
                case "Weekday":
                    if (Item.Nth == 0) Item.Nth = 1;
                    Item.Offset = 0;
                    Item.Rule = HolidayRule.Weekday;
                    break;
                case "Easter":
                    Item.Offset = 0;
                    Item.Rule = _owner.PrefersOrthodox ? HolidayRule.OrthodoxEaster : HolidayRule.Easter;
                    break;
                case "Once":
                    var today = DateTime.Today;
                    var month = Math.Clamp(Item.Month, 1, 12);
                    var thisYear = new DateTime(today.Year, month, Math.Clamp(Item.Day, 1, DateTime.DaysInMonth(today.Year, month)));
                    Item.Year = thisYear < today ? today.Year + 1 : today.Year;
                    Item.Offset = 0;
                    Item.Rule = HolidayRule.Once;
                    break;
                default:
                    Item.Offset = 0;
                    Item.Rule = HolidayRule.Fixed;
                    break;
            }
        }
    }

    public bool IsFixed => Item.Rule == HolidayRule.Fixed;
    public bool IsWeekday => Item.Rule == HolidayRule.Weekday;
    public bool IsEaster => Item.Rule is HolidayRule.Easter or HolidayRule.OrthodoxEaster;
    public bool IsOnce => Item.Rule == HolidayRule.Once;

    public bool IsOrthodox
    {
        get => Item.Rule == HolidayRule.OrthodoxEaster;
        set
        {
            if (IsEaster) Item.Rule = value ? HolidayRule.OrthodoxEaster : HolidayRule.Easter;
        }
    }

    /// <summary>A day around Easter picked from the list: its name too, while the name is empty or another of those days'.</summary>
    public int EasterDay
    {
        get => Item.Offset;
        set
        {
            if (value == Item.Offset) return;
            var oldName = HolidayCalendar.EasterDays.FirstOrDefault(e => e.Value == Item.Offset)?.Label;
            Item.Offset = value;
            var name = HolidayCalendar.EasterDays.FirstOrDefault(e => e.Value == value)?.Label;
            if (name != null && (Item.Name.Trim().Length == 0 || Item.Name == oldName)) Item.Name = name;
        }
    }

    /// <summary>Days from Easter Sunday, typed (−2 = Good Friday).</summary>
    public string OffsetText
    {
        get => Item.Offset.ToString(CultureInfo.InvariantCulture);
        set
        {
            var text = (value ?? "").Trim().Replace('−', '-');
            if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)) Item.Offset = Math.Clamp(n, -100, 100);
        }
    }

    public DateTime? OnceDate
    {
        get
        {
            if (Item.Year is < 1900 or > 9000) return null;
            var month = Math.Clamp(Item.Month, 1, 12);
            return new DateTime(Item.Year, month, Math.Clamp(Item.Day, 1, DateTime.DaysInMonth(Item.Year, month)));
        }
        set
        {
            if (value is not { } d) return;
            Item.Year = d.Year;
            Item.Month = d.Month;
            Item.Day = d.Day;
        }
    }

    public string NamePlaceholder => IsEaster && HolidayCalendar.EasterDays.FirstOrDefault(e => e.Value == Item.Offset) is { } e
        ? e.Label
        : "Its name — a day off, a name day, a local holiday…";

    private static readonly string[] Computed =
    [
        nameof(Name), nameof(HasName), nameof(RuleText), nameof(ShiftText), nameof(Summary), nameof(RuleKind), nameof(IsFixed), nameof(IsWeekday),
        nameof(IsEaster), nameof(IsOnce), nameof(IsOrthodox), nameof(EasterDay), nameof(OnceDate), nameof(NamePlaceholder)
    ];

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Entity.UpdatedAt) or nameof(Entity.CreatedAt)) return;
        // a 31st in a 30-day month becomes the 30th (the 29th of February stays: leap years have it)
        if (!_fixing && Item.Rule is HolidayRule.Fixed or HolidayRule.Once && Item.Month is >= 1 and <= 12)
        {
            var max = DateTime.DaysInMonth(Item.Rule == HolidayRule.Once && Item.Year is >= 1900 and <= 9000 ? Item.Year : 2000, Item.Month);
            if (Item.Day > max)
            {
                _fixing = true;
                try { Item.Day = max; }
                finally { _fixing = false; }
            }
        }
        foreach (var name in Computed) OnPropertyChanged(name);
        if (e.PropertyName == nameof(CalendarHoliday.Offset)) OnPropertyChanged(nameof(OffsetText));
        _owner.OnRowChanged(this, e.PropertyName);
    }
}

/// <summary>Your own holidays, or a country's, in the manager's list.</summary>
public sealed class HolidayGroup
{
    /// <summary>The country's code; "" = yours.</summary>
    public required string Code { get; init; }
    public required string Title { get; init; }
    public string Note { get; init; } = "";
    public bool IsCountry => Code.Length > 0;
    public ObservableCollection<HolidayRow> Rows { get; } = [];
    public string CountText => Rows.Count == 1 ? "1 holiday" : $"{Rows.Count} holidays";
}

/// <summary>A country in the "Add a country's holidays" menu.</summary>
public sealed record HolidayCountryChoice(string Code, string Name, string Note, bool IsAdded)
{
    public string Label => IsAdded ? $"{Name} (added)" : Name;
}

/// <summary>
/// The holidays (1.5.19): your own and those of a country, each turned on or off; a holiday comes back every year on a date, on
/// a weekday of a month or around Easter — or once. Edits stay in the dialog until Save, which returns the list
/// (a <see cref="List{T}"/> of <see cref="CalendarHoliday"/>, in order; null when cancelled).
/// </summary>
public sealed partial class HolidaysDialogViewModel : DialogViewModel
{
    private readonly List<HolidayRow> _rows = [];

    public HolidaysDialogViewModel(IEnumerable<CalendarHoliday> holidays, CalendarHoliday? select = null)
    {
        foreach (var h in holidays) _rows.Add(new HolidayRow(h.Copy(), this));
        MonthChoices = Enumerable.Range(1, 12).Select(m => new Choice<int>(m, HolidayCalendar.MonthName(m))).ToList();
        WeekdayChoices = Enumerable.Range(0, 7).Select(i => (DayOfWeek)(((int)Format.FirstDayOfWeek + i) % 7))
            .Select(d => new Choice<DayOfWeek>(d, HolidayCalendar.WeekdayName(d))).ToList();
        EasterChoices = HolidayCalendar.EasterDays.Select(e => new Choice<int>(e.Value, e.Value == 0 ? e.Label : $"{e.Label} ({(e.Value > 0 ? "+" : "−")}{Math.Abs(e.Value)})")).ToList();
        Regroup();
        RefreshNext();
        Selected = (select is { Id: > 0 } ? _rows.FirstOrDefault(r => r.Item.Id == select.Id) : null) ?? _rows.FirstOrDefault();
    }

    public override double DialogWidth => 880;
    /// <summary>Edits wait for Save: a stray click beside the dialog doesn't throw them away.</summary>
    public override bool CloseOnBackdrop => false;

    public ObservableCollection<HolidayGroup> Groups { get; } = [];
    [ObservableProperty] private HolidayRow? _selected;
    /// <summary>Goes up to put the cursor in the name (a new holiday).</summary>
    [ObservableProperty] private int _nameFocusTick;
    /// <summary>What just happened ("Added 15 of Bulgaria's holidays").</summary>
    [ObservableProperty] private string _message = "";
    /// <summary>The selected one's next three times.</summary>
    [ObservableProperty] private string _previewText = "";

    public bool HasSelected => Selected != null;
    public bool IsEmpty => _rows.Count == 0;
    public bool HasMessage => Message.Length > 0;
    public string CountText => _rows.Count switch
    {
        0 => "No holidays yet",
        1 => "1 holiday",
        var n => $"{n} holidays, {_rows.Count(r => r.Item.IsEnabled)} shown"
    };

    /// <summary>A new Easter holiday is Orthodox when the ones you keep are.</summary>
    public bool PrefersOrthodox => _rows.Count(r => r.Item.Rule == HolidayRule.OrthodoxEaster) > _rows.Count(r => r.Item.Rule == HolidayRule.Easter);

    public IReadOnlyList<HolidayCountryChoice> CountryChoices =>
        HolidayCalendar.Countries.Select(c => new HolidayCountryChoice(c.Code, c.Name, c.Note, _rows.Any(r => r.Item.Country == c.Code))).ToList();

    public IReadOnlyList<Choice<int>> MonthChoices { get; }
    public IReadOnlyList<int> DayChoices { get; } = Enumerable.Range(1, 31).ToList();
    public IReadOnlyList<Choice<int>> NthChoices { get; } = [new(1, "First"), new(2, "Second"), new(3, "Third"), new(4, "Fourth"), new(-1, "Last")];
    public IReadOnlyList<Choice<DayOfWeek>> WeekdayChoices { get; }
    public IReadOnlyList<Choice<int>> EasterChoices { get; }
    public IReadOnlyList<Choice<bool>> EasterKinds { get; } = [new(false, "Easter (Western)"), new(true, "Orthodox Easter")];
    public IReadOnlyList<Choice<int>> LengthChoices { get; } = Enumerable.Range(1, 14).Select(n => new Choice<int>(n, HolidayCalendar.Days(n))).ToList();
    public IReadOnlyList<Choice<HolidayShift>> ShiftChoices { get; } =
    [
        new(HolidayShift.None, "It stays on the weekend"),
        new(HolidayShift.NextWorkday, "The next working day is off"),
        new(HolidayShift.Nearest, "Saturday's is on Friday, Sunday's on Monday")
    ];

    partial void OnSelectedChanged(HolidayRow? oldValue, HolidayRow? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue != null) newValue.IsSelected = true;
        OnPropertyChanged(nameof(HasSelected));
        Preview();
    }

    partial void OnMessageChanged(string value) => OnPropertyChanged(nameof(HasMessage));

    /// <summary>A holiday changed: the next dates again (a moved day off steps over the others'), the counts.</summary>
    internal void OnRowChanged(HolidayRow row, string? property)
    {
        if (property == nameof(CalendarHoliday.Name)) return;
        RefreshNext();
        if (property == nameof(CalendarHoliday.IsEnabled)) OnPropertyChanged(nameof(CountText));
    }

    private void RefreshNext()
    {
        var today = DateTime.Today;
        foreach (var r in _rows)
            r.NextText = HolidayCalendar.NextDate(r.Item, today) is { } next ? "Next: " + HolidayCalendar.DayYear(next) : "Not again";
        Preview();
    }

    private void Preview() => PreviewText = Selected == null ? "" : HolidayCalendar.NextText(Selected.Item, DateTime.Today, 3, _rows.Select(r => r.Item));

    /// <summary>The list in its groups: yours first, then each country's (in the menu's order).</summary>
    private void Regroup()
    {
        Groups.Clear();
        var order = HolidayCalendar.Countries.Select(c => c.Code).ToList();
        foreach (var code in _rows.Select(r => r.Item.Country).Distinct().OrderBy(c => c.Length == 0 ? -1 : order.IndexOf(c) is var i and >= 0 ? i : 99).ThenBy(c => c))
        {
            var country = HolidayCalendar.CountryOf(code);
            var group = new HolidayGroup { Code = code, Title = code.Length == 0 ? "Yours" : country?.Name ?? code, Note = country?.Note ?? "" };
            foreach (var r in _rows.Where(r => r.Item.Country == code)) group.Rows.Add(r);
            Groups.Add(group);
        }
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(CountryChoices));
    }

    /// <summary>The list in the order the groups show it.</summary>
    private List<HolidayRow> Ordered() => Groups.SelectMany(g => g.Rows).ToList();

    [RelayCommand]
    private void Select(HolidayRow? row)
    {
        if (row != null) Selected = row;
    }

    /// <summary>A holiday of your own: today's date, every year — change it to yours.</summary>
    [RelayCommand]
    private void AddHoliday()
    {
        var today = DateTime.Today;
        var row = new HolidayRow(new CalendarHoliday { Rule = HolidayRule.Fixed, Month = today.Month, Day = today.Day, Color = "red", IsDayOff = true }, this);
        _rows.Insert(_rows.Count(r => r.Item.Country.Length == 0), row);
        Regroup();
        RefreshNext();
        Selected = row;
        NameFocusTick++;
        Message = "";
    }

    /// <summary>A country's public holidays (the ones not here yet).</summary>
    [RelayCommand]
    private void AddCountry(string? code)
    {
        if (HolidayCalendar.CountryOf(code) is not { } country) return;
        var have = _rows.Where(r => r.Item.Country == country.Code).Select(r => r.Item).ToList();
        var added = new List<HolidayRow>();
        foreach (var h in country.Holidays())
        {
            if (have.Any(o => o.Rule == h.Rule && o.Month == h.Month && o.Day == h.Day && o.Weekday == h.Weekday && o.Nth == h.Nth && o.Offset == h.Offset)) continue;
            var row = new HolidayRow(h, this);
            _rows.Add(row);
            added.Add(row);
        }
        Regroup();
        RefreshNext();
        if (added.Count > 0) Selected = added[0];
        Message = added.Count == 0
            ? $"{country.Name}'s holidays are all here already."
            : $"Added {added.Count} of {country.Name}'s holidays. {country.Note} Save keeps them.";
    }

    /// <summary>A country's holidays, all of them (yours: every one of your own).</summary>
    [RelayCommand]
    private void RemoveGroup(HolidayGroup? group)
    {
        if (group == null) return;
        var gone = _rows.RemoveAll(r => r.Item.Country == group.Code);
        if (Selected != null && !_rows.Contains(Selected)) Selected = null;
        Regroup();
        RefreshNext();
        Selected ??= _rows.FirstOrDefault();
        Message = $"Took {(gone == 1 ? "1 holiday" : $"{gone} holidays")} off the list ({group.Title}). Cancel keeps them.";
    }

    [RelayCommand]
    private void Delete(HolidayRow? row)
    {
        row ??= Selected;
        if (row == null) return;
        var ordered = Ordered();
        var at = ordered.IndexOf(row);
        _rows.Remove(row);
        Regroup();
        RefreshNext();
        var rest = Ordered();
        Selected = rest.Count == 0 ? null : rest[Math.Clamp(at, 0, rest.Count - 1)];
        Message = $"Took “{row.Name}” off the list. Cancel keeps it.";
    }

    [RelayCommand]
    private void Save()
    {
        foreach (var r in _rows)
        {
            r.Item.Name = r.Item.Name.Trim();
            if (r.Item.Name.Length == 0) r.Item.Name = r.Name;
            r.Item.Days = Math.Clamp(r.Item.Days, 1, 31);
        }
        Close(Ordered().Select(r => r.Item).ToList());
    }
}
