using System.Globalization;
using Satchel.Core;
using Satchel.Models;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>A holiday on a day. <paramref name="MovedFrom"/>: it fell on a weekend and this is the day off instead.</summary>
public sealed record HolidayDay(DateTime Date, CalendarHoliday Holiday, DateTime? MovedFrom = null)
{
    public string Name => HolidayCalendar.NameOf(Holiday);
    public bool IsDayOff => Holiday.IsDayOff;
    public string Color => Holiday.Color;
    public bool IsMoved => MovedFrom != null;
    public string Label => IsMoved ? $"{Name} (day off)" : Name;

    public string Tip => MovedFrom is { } from
        ? $"{Name} is on {HolidayCalendar.DayText(from)}: this is the day off instead"
        : IsDayOff ? $"{Name} · a day off" : Name;
}

/// <summary>The holidays of one day, put together (two can share a day: Easter Monday and St George's Day).</summary>
public sealed record HolidayMark(DateTime Date, string Name, string Tip, bool IsDayOff, string Color);

/// <summary>
/// Holidays that come back every year (1.5.19): their dates in any year — a fixed date, the last Monday of May, Western or
/// Orthodox Easter and the days around it — and the day off that a holiday on a weekend moves to. Plus a few countries'
/// public holidays to start from (offline: nothing is looked up).
/// </summary>
public static class HolidayCalendar
{
    public static string NameOf(CalendarHoliday h) => string.IsNullOrWhiteSpace(h.Name) ? "Holiday" : h.Name.Trim();

    public static string DayText(DateTime d) => d.ToString("ddd d MMM", CultureInfo.CurrentCulture);

    /// <summary>Western (Gregorian) Easter Sunday — the Meeus/Jones/Butcher method.</summary>
    public static DateTime WesternEaster(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
        int h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
        int n = h + l - 7 * m + 114;
        return new DateTime(year, n / 31, n % 31 + 1);
    }

    /// <summary>Orthodox Easter Sunday — Meeus' Julian method, moved to the Gregorian calendar (13 days in 1900–2099).</summary>
    public static DateTime OrthodoxEaster(int year)
    {
        int a = year % 4, b = year % 7, c = year % 19, d = (19 * c + 15) % 30, e = (2 * a + 4 * b - d + 34) % 7;
        int n = d + e + 114;
        return new DateTime(year, n / 31, n % 31 + 1).AddDays(year / 100 - year / 400 - 2);
    }

    /// <summary>The <paramref name="nth"/> (1–4, or −1 for the last) <paramref name="weekday"/> of a month.</summary>
    public static DateTime? NthWeekday(int year, int month, DayOfWeek weekday, int nth)
    {
        if (month is < 1 or > 12) return null;
        if (nth < 0)
        {
            var last = new DateTime(year, month, DateTime.DaysInMonth(year, month));
            return last.AddDays(-(((int)last.DayOfWeek - (int)weekday + 7) % 7));
        }
        var first = new DateTime(year, month, 1);
        var date = first.AddDays(((int)weekday - (int)first.DayOfWeek + 7) % 7 + 7 * (Math.Clamp(nth, 1, 5) - 1));
        return date.Month == month ? date : null;
    }

    /// <summary>The (first) day of a holiday in a year, before any weekend move; null when it has none that year.</summary>
    public static DateTime? DateIn(CalendarHoliday h, int year)
    {
        if (year is < 1600 or > 9000) return null;
        try
        {
            return h.Rule switch
            {
                HolidayRule.Fixed => Clamped(year, h.Month, h.Day),
                HolidayRule.Weekday => NthWeekday(year, h.Month, h.Weekday, h.Nth)?.AddDays(h.Offset),
                HolidayRule.Easter => WesternEaster(year).AddDays(h.Offset),
                HolidayRule.OrthodoxEaster => OrthodoxEaster(year).AddDays(h.Offset),
                HolidayRule.Once => h.Year == year ? Clamped(year, h.Month, h.Day) : null,
                _ => null
            };
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static DateTime? Clamped(int year, int month, int day) =>
        month is < 1 or > 12 ? null : new DateTime(year, month, Math.Clamp(day, 1, DateTime.DaysInMonth(year, month)));

    private static bool IsWeekend(DateTime d) => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>
    /// Every day in [from, to) of the holidays turned on: each day of each one, and — for a day off on a weekend with a
    /// rule for it — the day off it moves to. Days off moved to "the next working day" skip weekends, other holidays and
    /// days already taken by another move (Christmas and Boxing Day on a weekend: Monday and Tuesday).
    /// </summary>
    public static List<HolidayDay> Between(IEnumerable<CalendarHoliday> holidays, DateTime from, DateTime to)
    {
        from = from.Date;
        to = to.Date;
        var list = holidays.Where(h => h.IsEnabled).OrderBy(h => h.SortOrder).ToList();
        if (list.Count == 0 || to <= from) return [];
        // a year either side: New Year's Day on a Saturday is taken on the Friday before; a December one moves into January
        var raw = new List<HolidayDay>();
        for (int year = from.Year - 1; year <= to.AddDays(-1).Year + 1; year++)
            foreach (var h in list)
                if (DateIn(h, year) is { } first)
                    for (int i = 0; i < Math.Clamp(h.Days, 1, 31); i++)
                        raw.Add(new HolidayDay(first.AddDays(i), h));
        raw = raw.DistinctBy(r => (r.Date, r.Holiday)).OrderBy(r => r.Date).ThenBy(r => r.Holiday.SortOrder).ToList();

        var daysOff = raw.Where(r => r.IsDayOff).Select(r => r.Date).ToHashSet();
        var taken = new HashSet<DateTime>();
        var result = new List<HolidayDay>();
        foreach (var r in raw)
        {
            result.Add(r);
            if (!r.IsDayOff || !IsWeekend(r.Date)) continue;
            DateTime? moved = r.Holiday.Shift switch
            {
                HolidayShift.Nearest => r.Date.DayOfWeek == DayOfWeek.Saturday ? r.Date.AddDays(-1) : r.Date.AddDays(1),
                HolidayShift.NextWorkday => NextWorkday(r.Date, daysOff, taken),
                _ => null
            };
            if (moved is not { } day) continue;
            taken.Add(day);
            result.Add(new HolidayDay(day, r.Holiday, r.Date));
        }
        return result.Where(r => r.Date >= from && r.Date < to).OrderBy(r => r.Date).ThenBy(r => r.IsMoved ? 1 : 0).ThenBy(r => r.Holiday.SortOrder).ToList();
    }

    private static DateTime NextWorkday(DateTime date, HashSet<DateTime> daysOff, HashSet<DateTime> taken)
    {
        var d = date.AddDays(1);
        for (int i = 0; i < 30 && (IsWeekend(d) || daysOff.Contains(d) || taken.Contains(d)); i++) d = d.AddDays(1);
        return d;
    }

    /// <summary>The holidays of [from, to) by day, each day's put together.</summary>
    public static Dictionary<DateTime, HolidayMark> ByDay(IEnumerable<CalendarHoliday> holidays, DateTime from, DateTime to) =>
        Marks(Between(holidays, from, to));

    public static Dictionary<DateTime, HolidayMark> Marks(IEnumerable<HolidayDay> days) =>
        days.GroupBy(d => d.Date).ToDictionary(g => g.Key, g =>
        {
            var all = g.ToList();
            var off = all.Where(d => d.IsDayOff).ToList();
            var main = off.FirstOrDefault(d => !d.IsMoved) ?? off.FirstOrDefault() ?? all[0];
            return new HolidayMark(g.Key, string.Join(" · ", all.Select(d => d.Label).Distinct()), string.Join("\n", all.Select(d => d.Tip).Distinct()),
                off.Count > 0, main.Color);
        });

    /// <summary>The first day of a holiday's next time (or this one, while it lasts); null when it won't come again.</summary>
    public static DateTime? NextDate(CalendarHoliday h, DateTime from)
    {
        from = from.Date;
        for (int year = from.Year - 1; year <= from.Year + 2; year++)
            if (DateIn(h, year) is { } first && first.AddDays(Math.Clamp(h.Days, 1, 31) - 1) >= from) return first;
        return null;
    }

    /// <summary>
    /// The next times a holiday falls, a year each: "Fri 25 Dec 2026 · Sat 25 Dec 2027 (day off Mon 27 Dec)". The other
    /// holidays count, as a day off moved to "the next working day" steps over them.
    /// </summary>
    public static string NextText(CalendarHoliday h, DateTime from, int count, IEnumerable<CalendarHoliday> others)
    {
        var copy = h.Copy();
        copy.IsEnabled = true;
        var rest = others.Where(o => o.IsEnabled && !ReferenceEquals(o, h)).ToList();
        var days = Between([copy, .. rest], from.Date, from.Date.AddYears(count + 1)).Where(d => ReferenceEquals(d.Holiday, copy)).ToList();
        var parts = new List<string>();
        foreach (var year in days.Select(d => (d.MovedFrom ?? d.Date).Year).Distinct().Take(count))
        {
            var own = days.Where(d => !d.IsMoved && d.Date.Year == year).ToList();
            var moved = days.Where(d => d.MovedFrom is { } m && m.Year == year).ToList();
            var text = own.Count switch
            {
                0 => "",
                1 => DayYear(own[0].Date),
                _ => $"{DayText(own[0].Date)} – {DayYear(own[^1].Date)}"
            };
            if (moved.Count > 0) text += (text.Length > 0 ? " " : "") + $"(day off {string.Join(", ", moved.Select(m => DayText(m.Date)))})";
            parts.Add(text);
        }
        return parts.Count == 0 ? "Not again" : string.Join(" · ", parts);
    }

    public static string DayYear(DateTime d) => d.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture);

    // ----- describing one -----

    private static readonly string[] NthNames = ["", "first", "second", "third", "fourth", "fifth"];

    public static string MonthName(int month) => month is >= 1 and <= 12 ? CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(month) : "?";

    public static string WeekdayName(DayOfWeek d) => CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(d);

    public static string Days(int n) => n == 1 ? "1 day" : $"{n} days";

    public static string EasterText(int offset, bool orthodox)
    {
        var easter = orthodox ? "Orthodox Easter" : "Easter";
        if (EasterDays.FirstOrDefault(e => e.Value == offset) is { } known)
            return orthodox ? $"{known.Label} (Orthodox)" : known.Label;
        return offset switch
        {
            0 => easter + " Sunday",
            > 0 => $"{Days(offset)} after {easter}",
            _ => $"{Days(-offset)} before {easter}"
        };
    }

    /// <summary>"3 March", "The last Monday of May", "Good Friday (Orthodox)", "27 December 2024 only".</summary>
    public static string RuleText(CalendarHoliday h)
    {
        var text = h.Rule switch
        {
            HolidayRule.Fixed => $"{h.Day} {MonthName(h.Month)}",
            HolidayRule.Weekday => $"The {(h.Nth < 0 ? "last" : NthNames[Math.Clamp(h.Nth, 1, 5)])} {WeekdayName(h.Weekday)} of {MonthName(h.Month)}"
                                   + (h.Offset == 0 ? "" : h.Offset > 0 ? $", {Days(h.Offset)} after" : $", {Days(-h.Offset)} before"),
            HolidayRule.Easter => EasterText(h.Offset, false),
            HolidayRule.OrthodoxEaster => EasterText(h.Offset, true),
            HolidayRule.Once => $"{h.Day} {MonthName(h.Month)} {h.Year} only",
            _ => ""
        };
        if (h.Days > 1) text += $" · {Days(h.Days)}";
        return text;
    }

    /// <summary>What happens on a weekend, in a few words ("" when nothing does).</summary>
    public static string ShiftText(CalendarHoliday h) => !h.IsDayOff ? "not a day off" : h.Shift switch
    {
        HolidayShift.NextWorkday => "on a weekend, the next working day is off",
        HolidayShift.Nearest => "on a Saturday Friday is off, on a Sunday Monday",
        _ => ""
    };

    /// <summary>Days around Easter with a name, for the editor's list.</summary>
    public static IReadOnlyList<Choice<int>> EasterDays { get; } =
    [
        new(-48, "Clean Monday"), new(-47, "Shrove Tuesday"), new(-46, "Ash Wednesday"), new(-7, "Palm Sunday"), new(-3, "Maundy Thursday"),
        new(-2, "Good Friday"), new(-1, "Holy Saturday"), new(0, "Easter Sunday"), new(1, "Easter Monday"), new(39, "Ascension Day"),
        new(49, "Whit Sunday"), new(50, "Whit Monday"), new(60, "Corpus Christi")
    ];

    // ----- countries -----

    public sealed record Country(string Code, string Name, string Note, Func<List<CalendarHoliday>> Make)
    {
        public List<CalendarHoliday> Holidays()
        {
            var list = Make();
            for (int i = 0; i < list.Count; i++)
            {
                list[i].Country = Code;
                list[i].SortOrder = i;
            }
            return list;
        }
    }

    private static CalendarHoliday On(int month, int day, string name, HolidayShift shift = HolidayShift.None, bool dayOff = true) =>
        new() { Name = name, Rule = HolidayRule.Fixed, Month = month, Day = day, Shift = shift, IsDayOff = dayOff, Color = dayOff ? "red" : "amber" };

    private static CalendarHoliday Weekday(int nth, DayOfWeek weekday, int month, string name) =>
        new() { Name = name, Rule = HolidayRule.Weekday, Nth = nth, Weekday = weekday, Month = month };

    private static CalendarHoliday Easter(int offset, string name, bool orthodox = false) =>
        new() { Name = name, Rule = orthodox ? HolidayRule.OrthodoxEaster : HolidayRule.Easter, Offset = offset };

    /// <summary>Public holidays, nationwide; regional ones and one-off days (a coronation, a bridge day) are left for you to add.</summary>
    public static IReadOnlyList<Country> Countries { get; } =
    [
        new("BG", "Bulgaria", "A day off on a weekend moves to the next working day (not Easter's).", () =>
        [
            On(1, 1, "New Year's Day", HolidayShift.NextWorkday),
            On(3, 3, "Liberation Day", HolidayShift.NextWorkday),
            Easter(-2, "Good Friday", orthodox: true),
            Easter(-1, "Holy Saturday", orthodox: true),
            Easter(0, "Easter Sunday", orthodox: true),
            Easter(1, "Easter Monday", orthodox: true),
            On(5, 1, "Labour Day", HolidayShift.NextWorkday),
            On(5, 6, "St George's Day", HolidayShift.NextWorkday),
            On(5, 24, "Culture and Literacy Day", HolidayShift.NextWorkday),
            On(9, 6, "Unification Day", HolidayShift.NextWorkday),
            On(9, 22, "Independence Day", HolidayShift.NextWorkday),
            On(11, 1, "National Awakening Day", dayOff: false),
            On(12, 24, "Christmas Eve", HolidayShift.NextWorkday),
            On(12, 25, "Christmas Day", HolidayShift.NextWorkday),
            On(12, 26, "Second Day of Christmas", HolidayShift.NextWorkday)
        ]),
        new("DE", "Germany", "Nationwide holidays; your state may have more.", () =>
        [
            On(1, 1, "New Year's Day"),
            Easter(-2, "Good Friday"),
            Easter(1, "Easter Monday"),
            On(5, 1, "Labour Day"),
            Easter(39, "Ascension Day"),
            Easter(50, "Whit Monday"),
            On(10, 3, "German Unity Day"),
            On(12, 25, "Christmas Day"),
            On(12, 26, "Second Day of Christmas")
        ]),
        new("GB", "United Kingdom", "England and Wales' bank holidays; a day off on a weekend moves to the next working day.", () =>
        [
            On(1, 1, "New Year's Day", HolidayShift.NextWorkday),
            Easter(-2, "Good Friday"),
            Easter(1, "Easter Monday"),
            Weekday(1, DayOfWeek.Monday, 5, "Early May bank holiday"),
            Weekday(-1, DayOfWeek.Monday, 5, "Spring bank holiday"),
            Weekday(-1, DayOfWeek.Monday, 8, "Summer bank holiday"),
            On(12, 25, "Christmas Day", HolidayShift.NextWorkday),
            On(12, 26, "Boxing Day", HolidayShift.NextWorkday)
        ]),
        new("US", "United States", "Federal holidays; one on a Saturday is taken on Friday, on a Sunday on Monday.", () =>
        [
            On(1, 1, "New Year's Day", HolidayShift.Nearest),
            Weekday(3, DayOfWeek.Monday, 1, "Martin Luther King Jr. Day"),
            Weekday(3, DayOfWeek.Monday, 2, "Washington's Birthday"),
            Weekday(-1, DayOfWeek.Monday, 5, "Memorial Day"),
            On(6, 19, "Juneteenth", HolidayShift.Nearest),
            On(7, 4, "Independence Day", HolidayShift.Nearest),
            Weekday(1, DayOfWeek.Monday, 9, "Labor Day"),
            Weekday(2, DayOfWeek.Monday, 10, "Columbus Day"),
            On(11, 11, "Veterans Day", HolidayShift.Nearest),
            Weekday(4, DayOfWeek.Thursday, 11, "Thanksgiving Day"),
            On(12, 25, "Christmas Day", HolidayShift.Nearest)
        ]),
        new("FR", "France", "Public holidays in mainland France.", () =>
        [
            On(1, 1, "New Year's Day"),
            Easter(1, "Easter Monday"),
            On(5, 1, "Labour Day"),
            On(5, 8, "Victory in Europe Day"),
            Easter(39, "Ascension Day"),
            Easter(50, "Whit Monday"),
            On(7, 14, "Bastille Day"),
            On(8, 15, "Assumption Day"),
            On(11, 1, "All Saints' Day"),
            On(11, 11, "Armistice Day"),
            On(12, 25, "Christmas Day")
        ]),
        new("IT", "Italy", "National holidays; your town's patron saint's day is yours to add.", () =>
        [
            On(1, 1, "New Year's Day"),
            On(1, 6, "Epiphany"),
            Easter(0, "Easter Sunday"),
            Easter(1, "Easter Monday"),
            On(4, 25, "Liberation Day"),
            On(5, 1, "Labour Day"),
            On(6, 2, "Republic Day"),
            On(8, 15, "Ferragosto"),
            On(11, 1, "All Saints' Day"),
            On(12, 8, "Immaculate Conception"),
            On(12, 25, "Christmas Day"),
            On(12, 26, "St Stephen's Day")
        ])
    ];

    public static Country? CountryOf(string? code) => Countries.FirstOrDefault(c => c.Code == code);
}
