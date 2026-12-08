using System.Globalization;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>2.0.0 Meters: what was used between two readings (the night part too, for two rates), and what it cost.</summary>
public sealed record MeterPeriod(DateTime From, DateTime To, double DayUse, double NightUse, decimal? Cost)
{
    public int Days => (To - From).Days;
    public double Use => DayUse + NightUse;
    public double PerDay => Days > 0 ? Use / Days : 0;
}

/// <summary>2.0.0 Meters: a month's use and cost — a share of each period over it, by days.</summary>
public sealed record MeterMonth(int Year, int Month, double Use, decimal? Cost, int Days)
{
    public DateTime Start => new(Year, Month, 1);
}

/// <summary>2.0.0 Meters: the latest period used more a day than usual — <paramref name="Times"/> as much (0: none usually).</summary>
public sealed record MeterJump(MeterPeriod Period, double Usual, double Times);

/// <summary>
/// 2.0.0 Meters: the periods between readings (a new meter starts again), months (a period's use shared out by its days),
/// this month at the pace of late, this year against last up to the same day, a jump, and when it's time to read.
/// </summary>
public static class MeterMath
{
    /// <summary>
    /// The readings by date, one a day (the last one written that day) — and a new meter's first one after the old one's last,
    /// when both were read the day it was swapped.
    /// </summary>
    public static List<MeterReading> Ordered(IEnumerable<MeterReading> readings) =>
        readings.GroupBy(r => (r.Date.Date, r.IsNewMeter)).Select(g => g.OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).Last())
            .OrderBy(r => r.Date.Date).ThenBy(r => r.IsNewMeter).ToList();

    /// <summary>What a unit costs: the day and the night parts each at their price (no night price: the day one).</summary>
    public static decimal? CostOf(UtilityMeter m, double dayUse, double nightUse)
    {
        if (m.Price is not { } day) return null;
        var night = m.NightPrice ?? day;
        return Math.Round((decimal)dayUse * day + (decimal)nightUse * night, 2);
    }

    public static List<MeterPeriod> Periods(UtilityMeter m, IEnumerable<MeterReading> readings)
    {
        var list = Ordered(readings);
        var periods = new List<MeterPeriod>();
        for (int i = 1; i < list.Count; i++)
        {
            var (a, b) = (list[i - 1], list[i]);
            if (b.IsNewMeter) continue;
            double day = Math.Max(0, b.Value - a.Value);
            double night = m.HasNight ? Math.Max(0, (b.NightValue ?? 0) - (a.NightValue ?? 0)) : 0;
            periods.Add(new MeterPeriod(a.Date.Date, b.Date.Date, day, night, CostOf(m, day, night)));
        }
        return periods;
    }

    /// <summary>
    /// Each month a period touches gets its share, by days; the monthly fee too, for the days of it the readings cover (a
    /// whole month: all of it).
    /// </summary>
    public static List<MeterMonth> Months(UtilityMeter m, IReadOnlyList<MeterPeriod> periods)
    {
        var map = new SortedDictionary<DateTime, (double Day, double Night, int Days)>();
        foreach (var p in periods.Where(p => p.Days > 0))
        {
            for (var start = p.From; start < p.To;)
            {
                var month = new DateTime(start.Year, start.Month, 1);
                var end = month.AddMonths(1) < p.To ? month.AddMonths(1) : p.To;
                int days = (end - start).Days;
                map.TryGetValue(month, out var v);
                map[month] = (v.Day + p.DayUse * days / p.Days, v.Night + p.NightUse * days / p.Days, v.Days + days);
                start = end;
            }
        }
        return map.Select(kv =>
        {
            var cost = CostOf(m, kv.Value.Day, kv.Value.Night);
            if (m.Fee is { } fee) cost = (cost ?? 0) + Math.Round(fee * kv.Value.Days / DateTime.DaysInMonth(kv.Key.Year, kv.Key.Month), 2);
            return new MeterMonth(kv.Key.Year, kv.Key.Month, kv.Value.Day + kv.Value.Night, cost, kv.Value.Days);
        }).ToList();
    }

    /// <summary>The use from one day to another (the readings must cover nine tenths of it; a gap is filled at its pace).</summary>
    public static double? UseBetween(IReadOnlyList<MeterPeriod> periods, DateTime from, DateTime to)
    {
        int span = (to.Date - from.Date).Days;
        if (span <= 0) return null;
        double use = 0;
        int covered = 0;
        foreach (var p in periods.Where(p => p.Days > 0))
        {
            var s = p.From > from ? p.From : from.Date;
            var e = p.To < to ? p.To : to.Date;
            if (e <= s) continue;
            int d = (e - s).Days;
            use += p.Use * d / p.Days;
            covered += d;
        }
        return covered >= span * 0.9 ? use * span / covered : null;
    }

    /// <summary>This year up to the last reading against last year up to the same day; null without both.</summary>
    public static (double This, double Last)? YearAgainstLast(IReadOnlyList<MeterPeriod> periods)
    {
        if (periods.Count == 0) return null;
        var to = periods[^1].To;
        var start = new DateTime(to.Year, 1, 1);
        if ((to - start).Days < 7) return null; // a few days into the year: nothing to say yet
        return UseBetween(periods, start, to) is { } now && UseBetween(periods, start.AddYears(-1), to.AddYears(-1)) is { } then ? (now, then) : null;
    }

    /// <summary>This month: what the readings cover, and the rest of it at the pace of the latest period.</summary>
    public static (double Use, decimal? Cost, bool Whole)? ThisMonth(UtilityMeter m, IReadOnlyList<MeterPeriod> periods, DateTime today)
    {
        if (periods.Count == 0) return null;
        var month = new DateTime(today.Year, today.Month, 1);
        var next = month.AddMonths(1);
        var last = periods[^1];
        double day = 0, night = 0;
        foreach (var p in periods.Where(p => p.Days > 0 && p.To > month && p.From < next))
        {
            var s = p.From > month ? p.From : month;
            var e = p.To < next ? p.To : next;
            int d = (e - s).Days;
            day += p.DayUse * d / p.Days;
            night += p.NightUse * d / p.Days;
        }
        var from = last.To > month ? last.To : month;
        int rest = Math.Max(0, (next - from).Days);
        if (last.Days > 0)
        {
            day += last.DayUse / last.Days * rest;
            night += last.NightUse / last.Days * rest;
        }
        var cost = CostOf(m, day, night);
        if (m.Fee is { } fee) cost = (cost ?? 0) + fee;
        return (day + night, cost, rest == 0);
    }

    /// <summary>
    /// The latest period's use a day against the usual: the middle of the six before it — or the same days a year before, if
    /// more (heating in winter isn't a jump). Half as much again or more is a jump; none usually and some now is one too.
    /// </summary>
    public static MeterJump? Jump(IReadOnlyList<MeterPeriod> periods)
    {
        if (periods.Count < 3) return null;
        var last = periods[^1];
        if (last.Days <= 0 || last.PerDay <= 0) return null;
        var before = periods.Take(periods.Count - 1).TakeLast(6).Select(p => p.PerDay).Order().ToList();
        double middle = before.Count % 2 == 1 ? before[before.Count / 2] : (before[before.Count / 2 - 1] + before[before.Count / 2]) / 2;
        double yearAgo = UseBetween(periods, last.From.AddYears(-1), last.To.AddYears(-1)) is { } u ? u / last.Days : 0;
        double usual = Math.Max(middle, yearAgo);
        if (usual <= 0) return new MeterJump(last, 0, 0);
        double times = last.PerDay / usual;
        return times >= 1.5 ? new MeterJump(last, usual, times) : null;
    }

    /// <summary>
    /// Time to read it: its day of the month has come (the month's last, if shorter) and it wasn't read from five days
    /// before that day on.
    /// </summary>
    public static bool IsDueToRead(UtilityMeter m, DateTime? lastRead, DateTime today)
    {
        if (m.RemindDay is not int day || day < 1) return false;
        var on = new DateTime(today.Year, today.Month, Math.Min(day, DateTime.DaysInMonth(today.Year, today.Month)));
        return today.Date >= on && (lastRead == null || lastRead.Value.Date < on.AddDays(-5));
    }

    /// <summary>"1 234.5 kWh", "12.345 m³".</summary>
    public static string Amount(double value, string unit) =>
        value.ToString(Math.Abs(value) >= 100 ? "#,0.#" : "#,0.###", CultureInfo.CurrentCulture) + (string.IsNullOrEmpty(unit) ? "" : " " + unit);

    /// <summary>A figure as the meter shows it, its decimals kept (up to three): "45,764.71 kWh".</summary>
    public static string Figure(double value, string unit) =>
        value.ToString("#,0.###", CultureInfo.CurrentCulture) + (string.IsNullOrEmpty(unit) ? "" : " " + unit);

    /// <summary>"7.4 kWh a day".</summary>
    public static string PerDay(double perDay, string unit) => Amount(Math.Round(perDay, perDay >= 10 ? 1 : 2), unit) + " a day";

    /// <summary>"read today", "read 12 days ago", "not read yet".</summary>
    public static string ReadAgo(DateTime? last, DateTime today)
    {
        if (last is not { } d) return "not read yet";
        int days = (today.Date - d.Date).Days;
        return days <= 0 ? "read today" : days == 1 ? "read yesterday" : days < 60 ? $"read {days} days ago" : "read on " + Format.Date(d);
    }
}
