using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>2.0.0 Habits: a day of a habit's year — how much was done, against what was meant.</summary>
/// <param name="Level">0 (nothing) to 4 (all of it), for the colour.</param>
public sealed record HabitDay(DateTime Day, int Count, int Level, bool IsDue, bool IsFuture, bool IsBefore)
{
    /// <summary>"Tue 3 Dec — done", "Tue 3 Dec — 3 of 8", "Sat 7 Dec — not one of its days".</summary>
    public string Tip(Habit h) => Format.Date(Day) + " — " + (IsFuture ? "still to come" : IsBefore ? "before it started"
        : Count > 0 && (h.IsWeekly || !h.IsCounted) ? "done" : Count > 0 ? $"{Count} of {h.Target}" : !IsDue ? "not one of its days" : "not done");
}

/// <summary>2.0.0 Habits: a day of the last week on a habit's card.</summary>
/// <param name="IsPart">Done some times, not all (a counted habit).</param>
public sealed record HabitDot(DateTime Day, string Letter, bool IsDone, bool IsPart, bool IsDue, bool IsToday)
{
    public string Tip => Format.Date(Day) + (IsDone ? " — done" : IsPart ? " — some of it" : !IsDue ? " — not one of its days" : IsToday ? " — not yet" : " — not done");
}

/// <summary>
/// 2.0.0 Habits: when a habit is due, what counts as done, its streak and its best, the share done lately, and its year
/// (53 weeks, Monday first). A daily habit's streak counts its due days done in a row; today doesn't break it until it's
/// over. A weekly one counts weeks with enough done; this week doesn't break it until it's over.
/// </summary>
public static class HabitMath
{
    /// <summary>Monday = 1 … Sunday = 7.</summary>
    public static int DayNumber(DateTime d) => d.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)d.DayOfWeek;

    /// <summary>The Monday of a day's week.</summary>
    public static DateTime WeekStart(DateTime d) => d.Date.AddDays(1 - DayNumber(d));

    /// <summary>A daily habit's days ("1,3,5"); every day when none are said.</summary>
    public static HashSet<int> DaysOf(string? days)
    {
        var set = (days ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var n) ? n : 0).Where(n => n is >= 1 and <= 7).ToHashSet();
        return set.Count == 0 ? [1, 2, 3, 4, 5, 6, 7] : set;
    }

    /// <summary>The days written back ("1,3,5"; "" for every day).</summary>
    public static string DaysText(IEnumerable<int> days)
    {
        var set = days.Where(n => n is >= 1 and <= 7).Distinct().Order().ToList();
        return set.Count is 0 or 7 ? "" : string.Join(",", set);
    }

    /// <summary>A day it's meant to be done on (a weekly one: any day from its start).</summary>
    public static bool IsDue(Habit h, DateTime day) => DueTest(h)(day);

    /// <summary><see cref="IsDue"/> with its days read once, for the loops over many days.</summary>
    private static Func<DateTime, bool> DueTest(Habit h)
    {
        var first = h.StartedOn.Date;
        if (h.IsWeekly) return day => day.Date >= first;
        var days = DaysOf(h.Days);
        return day => day.Date >= first && days.Contains(DayNumber(day));
    }

    public static int CountOn(IReadOnlyDictionary<DateTime, int> counts, DateTime day) => counts.TryGetValue(day.Date, out var n) ? n : 0;

    public static int CountInWeek(IReadOnlyDictionary<DateTime, int> counts, DateTime day)
    {
        var start = WeekStart(day);
        int sum = 0;
        for (int i = 0; i < 7; i++) sum += CountOn(counts, start.AddDays(i));
        return sum;
    }

    /// <summary>Done today, or this week (weekly).</summary>
    public static int CountNow(Habit h, IReadOnlyDictionary<DateTime, int> counts, DateTime today) =>
        h.IsWeekly ? CountInWeek(counts, today) : CountOn(counts, today);

    private static bool DayDone(Habit h, IReadOnlyDictionary<DateTime, int> counts, DateTime day) => CountOn(counts, day) >= Math.Max(1, h.Target);
    private static bool WeekDone(Habit h, IReadOnlyDictionary<DateTime, int> counts, DateTime day) => CountInWeek(counts, day) >= Math.Max(1, h.Target);

    /// <summary>The streak now: due days (or weeks) done in a row, up to today — today (this week) counts once it's done.</summary>
    public static int Streak(Habit h, IReadOnlyDictionary<DateTime, int> counts, DateTime today)
    {
        today = today.Date;
        var first = h.StartedOn.Date;
        int streak = 0;
        if (h.IsWeekly)
        {
            var week = WeekStart(today);
            if (!WeekDone(h, counts, week)) week = week.AddDays(-7);
            for (; week.AddDays(6) >= first; week = week.AddDays(-7))
            {
                if (!WeekDone(h, counts, week)) break;
                streak++;
            }
            return streak;
        }
        var due = DueTest(h);
        var day = today;
        if (due(day) && !DayDone(h, counts, day)) day = day.AddDays(-1);
        for (; day >= first; day = day.AddDays(-1))
        {
            if (!due(day)) continue;
            if (!DayDone(h, counts, day)) break;
            streak++;
        }
        return streak;
    }

    /// <summary>The longest run there's been since its first day (today's or this week's included once done).</summary>
    public static int Best(Habit h, IReadOnlyDictionary<DateTime, int> counts, DateTime today)
    {
        today = today.Date;
        var first = h.StartedOn.Date;
        int best = 0, run = 0;
        if (h.IsWeekly)
        {
            for (var week = WeekStart(first); week <= today; week = week.AddDays(7))
            {
                if (WeekDone(h, counts, week)) best = Math.Max(best, ++run);
                else if (week != WeekStart(today)) run = 0;
            }
            return best;
        }
        var due = DueTest(h);
        for (var day = first; day <= today; day = day.AddDays(1))
        {
            if (!due(day)) continue;
            if (DayDone(h, counts, day)) best = Math.Max(best, ++run);
            else if (day != today) run = 0;
        }
        return best;
    }

    /// <summary>Of its due days (weekly: its weeks) in the last 30 days (4 weeks) before today, how many were done — today counted once done.</summary>
    public static (int Done, int Due) Rate(Habit h, IReadOnlyDictionary<DateTime, int> counts, DateTime today, int days = 30)
    {
        today = today.Date;
        int done = 0, due = 0;
        var isDue = DueTest(h);
        if (h.IsWeekly)
        {
            var thisWeek = WeekStart(today);
            for (int i = 0; i < 5; i++)
            {
                var week = thisWeek.AddDays(-7 * i);
                if (week.AddDays(6) < h.StartedOn.Date) break;
                bool ok = WeekDone(h, counts, week);
                if (i == 0 && !ok) continue; // this week isn't over
                if (i == 4 && due >= 4) break;
                due++;
                if (ok) done++;
            }
            return (done, due);
        }
        for (int i = 0; i < days; i++)
        {
            var day = today.AddDays(-i);
            if (!isDue(day)) continue;
            bool ok = DayDone(h, counts, day);
            if (i == 0 && !ok) continue; // today isn't over
            due++;
            if (ok) done++;
        }
        return (done, due);
    }

    /// <summary>"26 of the last 30 days", "3 of the last 4 weeks", "" when there's nothing yet.</summary>
    public static string RateText(Habit h, (int Done, int Due) rate) =>
        rate.Due == 0 ? "" : h.IsWeekly ? $"{rate.Done} of the last {rate.Due} week{(rate.Due == 1 ? "" : "s")}" : $"{rate.Done} of the last {rate.Due} day{(rate.Due == 1 ? "" : "s")} it was due";

    /// <summary>Its year: the 53 weeks up to this one, Monday first, a week a column.</summary>
    public static List<HabitDay> Year(Habit h, IReadOnlyDictionary<DateTime, int> counts, DateTime today)
    {
        today = today.Date;
        var start = WeekStart(today).AddDays(-7 * 52);
        var list = new List<HabitDay>(371);
        int target = Math.Max(1, h.IsWeekly ? 1 : h.Target);
        var due = DueTest(h);
        for (int i = 0; i < 53 * 7; i++)
        {
            var day = start.AddDays(i);
            int count = CountOn(counts, day);
            int level = count <= 0 ? 0 : count >= target ? 4 : Math.Clamp((int)Math.Ceiling(4.0 * count / target), 1, 3);
            list.Add(new HabitDay(day, count, level, due(day), day > today, day < h.StartedOn.Date && count == 0));
        }
        return list;
    }

    /// <summary>The last seven days, today last — for a weekly habit each day it was done.</summary>
    public static List<HabitDot> Week(Habit h, IReadOnlyDictionary<DateTime, int> counts, DateTime today)
    {
        today = today.Date;
        int target = h.IsWeekly ? 1 : Math.Max(1, h.Target);
        var due = DueTest(h);
        return Enumerable.Range(0, 7).Select(i => today.AddDays(i - 6)).Select(day =>
        {
            int count = CountOn(counts, day);
            return new HabitDot(day, DayName(DayNumber(day))[..1], count >= target, count > 0 && count < target, due(day), day == today);
        }).ToList();
    }

    /// <summary>"Every day", "Weekdays", "Mon, Wed, Fri", "8 times a day", "3 times a week", "Once a week".</summary>
    public static string ScheduleText(Habit h)
    {
        if (h.IsWeekly) return h.Target <= 1 ? "Once a week" : $"{h.Target} times a week";
        var days = DaysOf(h.Days);
        var which = days.Count == 7 ? "Every day" : days.SetEquals([1, 2, 3, 4, 5]) ? "Weekdays" : days.SetEquals([6, 7]) ? "Weekends"
            : string.Join(", ", days.Order().Select(DayName));
        return h.Target > 1 ? $"{which} · {h.Target} times a day" : which;
    }

    /// <summary>Mon … Sun.</summary>
    public static string DayName(int day) => day switch { 1 => "Mon", 2 => "Tue", 3 => "Wed", 4 => "Thu", 5 => "Fri", 6 => "Sat", _ => "Sun" };

    /// <summary>"12 days", "1 day", "4 weeks"; "" for none.</summary>
    public static string StreakText(Habit h, int streak) =>
        streak <= 0 ? "" : h.IsWeekly ? (streak == 1 ? "1 week" : $"{streak} weeks") : (streak == 1 ? "1 day" : $"{streak} days");
}
