using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>
/// Repeating tasks. When a repeating task is completed, the next one is created with the following due date
/// (same list, priority, tags, subtasks and reminder offset); the completed one stays in the history.
/// 2.0.0: the next one carries the streak — the times in a row it was done on time.
/// </summary>
public static class TaskRepeat
{
    public static IReadOnlyList<Choice<string>> Choices { get; } =
    [
        new("", "Doesn't repeat", Core.Glyphs.Close),
        new("daily", "Every day", Core.Glyphs.Repeat),
        new("weekdays", "Every weekday (Mon–Fri)", Core.Glyphs.Repeat),
        new("weekly", "Every week", Core.Glyphs.Repeat),
        new("biweekly", "Every 2 weeks", Core.Glyphs.Repeat),
        new("monthly", "Every month", Core.Glyphs.Repeat),
        new("months:3", "Every 3 months", Core.Glyphs.Repeat),
        new("yearly", "Every year", Core.Glyphs.Repeat),
    ];

    public static string Describe(string? rule)
    {
        if (string.IsNullOrWhiteSpace(rule)) return "";
        if (Choices.FirstOrDefault(c => c.Value == rule) is { } known) return known.Label;
        var (unit, n) = Split(rule);
        return unit switch
        {
            "days" => n == 1 ? "Every day" : $"Every {n} days",
            "weeks" => n == 1 ? "Every week" : $"Every {n} weeks",
            "months" => n == 1 ? "Every month" : $"Every {n} months",
            "years" => n == 1 ? "Every year" : $"Every {n} years",
            _ => "Repeats"
        };
    }

    private static (string Unit, int N) Split(string rule)
    {
        var parts = rule.Split(':');
        int n = parts.Length > 1 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? Math.Max(1, v) : 1;
        return (parts[0], n);
    }

    /// <summary>The occurrence after <paramref name="from"/>.</summary>
    public static DateTime Next(string rule, DateTime from)
    {
        switch (rule)
        {
            case "daily": return from.AddDays(1);
            case "weekly": return from.AddDays(7);
            case "biweekly": return from.AddDays(14);
            case "monthly": return from.AddMonths(1);
            case "yearly": return from.AddYears(1);
            case "weekdays":
                var d = from.AddDays(1);
                while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) d = d.AddDays(1);
                return d;
        }
        var (unit, n) = Split(rule);
        return unit switch
        {
            "days" => from.AddDays(n),
            "weeks" => from.AddDays(7 * n),
            "months" => from.AddMonths(n),
            "years" => from.AddYears(n),
            _ => from.AddDays(1)
        };
    }

    /// <summary>Parses quick-add words ("every day", "daily", "every monday", "every 2 weeks"…). Returns the rule and the text without it.</summary>
    public static (string Rule, string Text, DateTime? FirstDue) ParseQuickAdd(string text)
    {
        var lowered = " " + text.ToLowerInvariant() + " ";
        (string Phrase, string Rule)[] phrases =
        [
            (" every weekday ", "weekdays"), (" weekdays ", "weekdays"), (" every day ", "daily"), (" daily ", "daily"), (" every week ", "weekly"),
            (" weekly ", "weekly"), (" every other week ", "biweekly"), (" every 2 weeks ", "biweekly"), (" every month ", "monthly"), (" monthly ", "monthly"),
            (" every year ", "yearly"), (" yearly ", "yearly"), (" annually ", "yearly")
        ];
        foreach (var (phrase, rule) in phrases)
        {
            int i = lowered.IndexOf(phrase, StringComparison.Ordinal);
            if (i < 0) continue;
            var rest = (lowered[..i] + " " + lowered[(i + phrase.Length)..]).Trim();
            return (rule, Restore(text, rest), null);
        }
        // "every monday" → weekly, first due on the next Monday.
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            var phrase = $" every {day.ToString().ToLowerInvariant()} ";
            int i = lowered.IndexOf(phrase, StringComparison.Ordinal);
            if (i < 0) continue;
            var first = DateTime.Today;
            while (first.DayOfWeek != day) first = first.AddDays(1);
            var rest = (lowered[..i] + " " + lowered[(i + phrase.Length)..]).Trim();
            return ("weekly", Restore(text, rest), first);
        }
        return ("", text, null);
    }

    /// <summary>Keeps the user's capitalisation: removes the phrase from the original text.</summary>
    private static string Restore(string original, string loweredRest)
    {
        var words = original.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var keep = loweredRest.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var result = new List<string>();
        int k = 0;
        foreach (var w in words)
        {
            if (k < keep.Count && w.Equals(keep[k], StringComparison.OrdinalIgnoreCase)) { result.Add(w); k++; }
        }
        return string.Join(' ', result);
    }

    /// <summary>
    /// Call after a task was marked done. For repeating tasks the next occurrence is created and returned (and the finished one
    /// leaves the series, so un-checking it never creates duplicates).
    /// </summary>
    public static async Task<TaskItem?> OnCompletedAsync(DataStore store, TaskItem task)
    {
        if (!task.IsDone || string.IsNullOrEmpty(task.Repeat)) return null;
        var rule = task.Repeat;
        var baseDate = task.DueDate ?? DateTime.Today;
        var next = Next(rule, baseDate);
        // Overdue repeating tasks catch up to the next date from today.
        while (next.Date < DateTime.Today) next = Next(rule, next);
        var copy = new TaskItem
        {
            Title = task.Title,
            Notes = task.Notes,
            ListId = task.ListId,
            Priority = task.Priority,
            Tags = task.Tags,
            Repeat = rule,
            DueDate = task.DueHasTime ? next : next.Date,
            DueHasTime = task.DueHasTime,
            SortOrder = task.SortOrder,
            IsPrivate = task.IsPrivate,
            Subtasks = TaskItem.SerializeSubtasks(task.SubtaskItems.Select(s => new Subtask { Text = s.Text, IsDone = false }))
        };
        // 2.0.0: on time keeps the streak going; late starts it again
        copy.Streak = OnTime(task) ? task.Streak + 1 : 0;
        copy.BestStreak = Math.Max(task.BestStreak, copy.Streak);
        if (task.ReminderAt is { } reminder && task.DueDate is { } due)
        {
            var offset = (task.DueHasTime ? due : due.Date.AddHours(9)) - reminder;
            copy.ReminderAt = (copy.DueHasTime ? copy.DueDate!.Value : copy.DueDate!.Value.Date.AddHours(9)) - offset;
        }
        task.Repeat = "";
        await store.RunAsync(db =>
        {
            db.Update(task);
            db.Add(copy);
            db.SaveChanges();
        });
        return copy;
    }

    // ----- 2.0.0: streaks -----

    /// <summary>Done on time: by the end of its due day (one with no day is on time).</summary>
    public static bool OnTime(TaskItem task) => task.DueDate is not { } due || (task.CompletedAt ?? DateTime.Now).Date <= due.Date;

    /// <summary>"Done on time 12 times in a row — your best: 15" (nothing before it was ever done on time).</summary>
    public static string StreakText(TaskItem task) => task.Streak switch
    {
        >= 2 => $"Done on time {task.Streak:#,0} times in a row" + (task.BestStreak > task.Streak ? $" — your best: {task.BestStreak:#,0}" : " — your best yet"),
        1 => "Done on time the last time" + (task.BestStreak >= 2 ? $" — your best: {task.BestStreak:#,0} in a row" : ""),
        _ => task.BestStreak > 0 ? "Done late the last time" + (task.BestStreak >= 2 ? $" — your best: {task.BestStreak:#,0} in a row" : "") : ""
    };

    /// <summary>For the toast that says it's done: " · 12 times in a row", a best one, or a streak that starts again.</summary>
    public static string StreakNews(TaskItem done, TaskItem next)
    {
        if (next.Streak >= 2) return $" · {next.Streak:#,0} times in a row" + (next.Streak > done.BestStreak && done.BestStreak >= 2 ? ", your best yet" : "");
        if (next.Streak == 0 && done.Streak >= 2) return $" · late, so the streak of {done.Streak:#,0} starts again";
        return "";
    }

    /// <summary>Set once a database's streaks have been counted from what was done before 2.0.0.</summary>
    public const string StreaksCountedKey = "tasks.streaks-counted";

    /// <summary>
    /// Once (2.0.0): the streaks of the repeating tasks there already are, counted from the ones done before them. From each, back
    /// through the one before it: the same title and list, due where the rule puts the one after it (from the day it was done, if
    /// late). A rule changed or a task renamed ends the count there — never more than there was. Returns how many have a streak now.
    /// </summary>
    public static async Task<int> CountStreaksFromHistoryAsync(DataStore store, bool again = false)
    {
        if (!again && store.GetValue(StreaksCountedKey) == "1") return 0;
        int counted = await store.RunAsync(db =>
        {
            var open = db.Tasks.AsTracking().Where(t => t.State != TaskState.Done && t.Repeat != "" && t.DueDate != null && t.Streak == 0 && t.BestStreak == 0).ToList();
            if (open.Count == 0) return 0;
            var lists = open.Select(t => t.ListId).Distinct().ToList();
            // (titles are compared here: they may be encrypted in the file)
            var done = db.Tasks.Where(t => t.State == TaskState.Done && t.CompletedAt != null && t.DueDate != null && lists.Contains(t.ListId)).ToList()
                .ToLookup(t => (t.ListId, t.Title));
            int n = 0;
            foreach (var task in open)
            {
                var (streak, best) = CountBack(task, done[(task.ListId, task.Title)].OrderByDescending(t => t.DueDate).ToList());
                if (streak == 0 && best == 0) continue;
                task.Streak = streak;
                task.BestStreak = best;
                if (streak > 0) n++;
            }
            db.SaveChanges();
            return n;
        });
        await store.SetValueAsync(StreaksCountedKey, "1");
        return counted;
    }

    /// <summary>The streak and the best one, from the ones done before (latest first).</summary>
    internal static (int Streak, int Best) CountBack(TaskItem task, IReadOnlyList<TaskItem> before)
    {
        if (task.DueDate is not { } due || before.Count == 0) return (0, 0);
        var expected = due.Date;
        int streak = 0, run = 0, best = 0;
        bool going = true;
        for (int i = 0; i < before.Count && i < 5000; i++)
        {
            // the one before: done, it made this one (from its own due day, or caught up to the day it was done)
            var prev = before.FirstOrDefault(t => t.DueDate!.Value.Date < expected && NextAfter(task.Repeat, t).Date == expected);
            if (prev == null) break;
            if (OnTime(prev))
            {
                run++;
                best = Math.Max(best, run);
                if (going) streak++;
            }
            else
            {
                run = 0;
                going = false;
            }
            expected = prev.DueDate!.Value.Date;
        }
        return (streak, Math.Max(best, streak));
    }

    /// <summary>The next due day a completed one made (as <see cref="OnCompletedAsync"/> does, on the day it was done).</summary>
    private static DateTime NextAfter(string rule, TaskItem done)
    {
        var next = Next(rule, done.DueDate!.Value);
        var day = (done.CompletedAt ?? done.DueDate!.Value).Date;
        for (int i = 0; next.Date < day && i < 5000; i++) next = Next(rule, next);
        return next;
    }
}
