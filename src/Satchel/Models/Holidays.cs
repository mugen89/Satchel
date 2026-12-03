using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>How a holiday's date is found each year (1.5.19).</summary>
public enum HolidayRule
{
    /// <summary>The same date every year (3 March).</summary>
    Fixed = 0,
    /// <summary>A weekday of a month: the last Monday of May, the fourth Thursday of November.</summary>
    Weekday = 1,
    /// <summary>Days from Western Easter Sunday (Good Friday = −2, Easter Monday = +1).</summary>
    Easter = 2,
    /// <summary>Days from Orthodox Easter Sunday.</summary>
    OrthodoxEaster = 3,
    /// <summary>One year only.</summary>
    Once = 4
}

/// <summary>What happens to a day off that falls on a weekend.</summary>
public enum HolidayShift
{
    /// <summary>Nothing: it stays on the weekend.</summary>
    None = 0,
    /// <summary>The next working day is off instead (Bulgaria, the UK).</summary>
    NextWorkday = 1,
    /// <summary>Saturday's is taken on the Friday before, Sunday's on the Monday after (the US).</summary>
    Nearest = 2
}

/// <summary>A holiday on the calendar, every year (or once): a day off, or a day to mark (1.5.19).</summary>
public partial class CalendarHoliday : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty] private HolidayRule _rule;
    /// <summary>For <see cref="HolidayRule.Fixed"/>, <see cref="HolidayRule.Weekday"/> and <see cref="HolidayRule.Once"/>.</summary>
    [ObservableProperty] private int _month = 1;
    /// <summary>For <see cref="HolidayRule.Fixed"/> and <see cref="HolidayRule.Once"/>.</summary>
    [ObservableProperty] private int _day = 1;
    /// <summary>For <see cref="HolidayRule.Weekday"/>.</summary>
    [ObservableProperty] private DayOfWeek _weekday = DayOfWeek.Monday;
    /// <summary>For <see cref="HolidayRule.Weekday"/>: 1–4 = the first to the fourth, −1 = the last.</summary>
    [ObservableProperty] private int _nth = 1;
    /// <summary>Days after the date the rule finds (Easter: −2 = Good Friday); 0 for most.</summary>
    [ObservableProperty] private int _offset;
    /// <summary>For <see cref="HolidayRule.Once"/>.</summary>
    [ObservableProperty] private int _year;
    /// <summary>How many days in a row (1 = one day).</summary>
    [ObservableProperty] private int _days = 1;
    /// <summary>A day off (its day is coloured on the calendar); otherwise only its name shows.</summary>
    [ObservableProperty] private bool _isDayOff = true;
    [ObservableProperty] private HolidayShift _shift;
    [ObservableProperty] private string _color = "red";
    [ObservableProperty] private bool _isEnabled = true;
    /// <summary>The country it came with ("BG", "DE", "GB", "US", "FR", "IT"); "" = one of your own.</summary>
    [ObservableProperty] private string _country = "";
    [ObservableProperty] private double _sortOrder;

    public CalendarHoliday Copy() => new()
    {
        Id = Id, CreatedAt = CreatedAt, UpdatedAt = UpdatedAt, IsPrivate = IsPrivate,
        Name = Name, Rule = Rule, Month = Month, Day = Day, Weekday = Weekday, Nth = Nth, Offset = Offset, Year = Year, Days = Days,
        IsDayOff = IsDayOff, Shift = Shift, Color = Color, IsEnabled = IsEnabled, Country = Country, SortOrder = SortOrder
    };

    /// <summary>Whether the two say the same thing (the database row and an edited copy).</summary>
    public bool SameAs(CalendarHoliday o, bool withOrder = true) =>
        Name == o.Name && Rule == o.Rule && Month == o.Month && Day == o.Day && Weekday == o.Weekday && Nth == o.Nth && Offset == o.Offset
        && Year == o.Year && Days == o.Days && IsDayOff == o.IsDayOff && Shift == o.Shift && Color == o.Color && IsEnabled == o.IsEnabled
        && Country == o.Country && (!withOrder || SortOrder.Equals(o.SortOrder)) && IsPrivate == o.IsPrivate;
}
