using Satchel.Core;

namespace Satchel.Services;

/// <summary>Where the study goal stands today: minutes today and this week, the streak, and what the evening reminder would say.</summary>
/// <param name="Kind">"day", "week" or "" (no goal: the streak is any study at all).</param>
public sealed record StudyProgress(string Kind, int Goal, int Today, int Week, int Streak, bool Met, double Fraction, string Text, string? Message)
{
    public bool HasGoal => Kind is "day" or "week" && Goal > 0;
}

/// <summary>Learning's study goal: minutes a day or a week, and the streak of days (or weeks) that reached it.</summary>
public static class StudyGoal
{
    public static StudyProgress Of(IEnumerable<(DateTime Date, int Minutes)> sessions, string? kind, int goal, DateTime? now = null)
    {
        var today = (now ?? DateTime.Now).Date;
        var byDay = sessions.GroupBy(s => s.Date.Date).ToDictionary(g => g.Key, g => g.Sum(s => s.Minutes));
        int todayMinutes = byDay.GetValueOrDefault(today);
        var weekStart = Format.StartOfWeek(today);
        int week = byDay.Where(d => d.Key >= weekStart && d.Key <= today).Sum(d => d.Value);
        kind = goal > 0 ? kind ?? "" : "";

        if (kind == "week")
        {
            int WeekSum(DateTime start) => byDay.Where(d => d.Key >= start && d.Key < start.AddDays(7)).Sum(d => d.Value);
            bool met = week >= goal;
            // Weeks in a row that reached the goal: this one counts once it's reached.
            int streak = 0;
            var w = met ? weekStart : weekStart.AddDays(-7);
            while (streak < 520 && WeekSum(w) >= goal) { streak++; w = w.AddDays(-7); }
            int daysLeft = (weekStart.AddDays(7) - today).Days; // today included
            string text = met ? $"{Format.Hours(week)} this week — goal reached" : $"{Format.Hours(week)} of {Format.Hours(goal)} this week";
            string? message = null;
            if (!met && daysLeft <= 2)
                message = $"{Format.Hours(goal - week)} left to reach this week's study goal" + (streak > 0 ? $" and keep your {streak}-week streak" : "")
                          + (daysLeft == 1 ? " — today is the last day" : "");
            return new StudyProgress(kind, goal, todayMinutes, week, streak, met, Math.Clamp((double)week / goal, 0, 1), text, message);
        }

        int need = kind == "day" ? goal : 1;
        bool todayMet = todayMinutes >= need;
        int days = 0;
        var d = todayMet ? today : today.AddDays(-1);
        while (days < 5000 && byDay.GetValueOrDefault(d) >= need) { days++; d = d.AddDays(-1); }

        if (kind == "day")
        {
            string text = todayMet ? $"{Format.Hours(todayMinutes)} today — goal reached" : $"{Format.Hours(todayMinutes)} of {Format.Hours(goal)} today";
            string? message = todayMet ? null : days > 0
                ? $"{Format.Hours(goal - todayMinutes)} more today keeps your {days}-day streak going"
                : $"{Format.Hours(goal - todayMinutes)} to reach today's study goal";
            return new StudyProgress(kind, goal, todayMinutes, week, days, todayMet, Math.Clamp((double)todayMinutes / goal, 0, 1), text, message);
        }

        // No goal: the reminder only guards a streak.
        string? nudge = !todayMet && days > 0 ? $"Study a little today to keep your {days}-day streak" : null;
        return new StudyProgress("", 0, todayMinutes, week, days, todayMet, todayMet ? 1 : 0, days == 0 ? "No streak yet" : days == 1 ? "1 day in a row" : $"{days} days in a row", nudge);
    }
}
