#if DEBUG
using System.Collections.Specialized;
using System.IO;
using System.Reflection;
using System.Text;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Habits" (<c>--debug-v200-only Habit</c>): the streak (today doesn't break it; days that aren't due are
/// skipped; counted and weekly ones; its first day), the best run, the share done lately, the year and the last week, how
/// often in words; the tab — ticked, unticked, once more and once fewer, a day of the year put right, paused and back,
/// changed, a new one, deleted and back with its days, Esc; Today's card — the day's habits, ticked there or in the tab
/// (each catches up), another day, the days to come; the reminder — at its time, not done, Done ticks it, said once, a weekly
/// one only when the days left are just enough; the look, light and dark, Today's card and the dialog. Made-up habits.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly string[] HabitNames200 =
        ["Read 20 pages", "Water", "The gym", "Stretch", "Journal", "Walk the dog", "Practise the cello", "Floss", "Cold shower", "Call home"];

    private static Dictionary<DateTime, int> HabitCounts200(params (DateTime Day, int Count)[] days) =>
        days.GroupBy(d => d.Day.Date).ToDictionary(g => g.Key, g => g.Sum(d => d.Count));

    private static async Task HabitClean200Async()
    {
        var store = Svc<DataStore>();
        foreach (var old in store.Run(db => db.Habits.AsEnumerable().Where(h => HabitNames200.Contains(h.Name)).ToList())) await store.DeleteForGoodAsync(old);
    }

    private static async Task<Habit> HabitAdd200Async(Habit h, params (int DaysAgo, int Count)[] checks)
    {
        var store = Svc<DataStore>();
        await store.AddAsync(h);
        foreach (var (ago, count) in checks) await store.AddAsync(new HabitCheck { HabitId = h.Id, Day = DateTime.Today.AddDays(-ago), Count = count });
        return h;
    }

    // ===== the maths =====

    private static Task HabitMath200Async(StringBuilder log)
    {
        var w = new DateTime(2026, 12, 9); // a Wednesday
        Check(log, HabitMath.DayNumber(w) == 3 && HabitMath.WeekStart(w) == new DateTime(2026, 12, 7) && HabitMath.WeekStart(new DateTime(2026, 12, 13)) == new DateTime(2026, 12, 7),
            "Monday first: a Wednesday's week starts on the 7th, and a Sunday is its last day");

        // every day
        var daily = new Habit { Name = "Read 20 pages", StartedOn = w.AddDays(-20) };
        var five = HabitCounts200(Enumerable.Range(1, 5).Select(i => (w.AddDays(-i), 1)).ToArray());
        Check(log, HabitMath.Streak(daily, five, w) == 5 && HabitMath.Best(daily, five, w) == 5, $"five days done, today not yet: a streak of {HabitMath.Streak(daily, five, w)} (today doesn't break it)");
        five[w] = 1;
        Check(log, HabitMath.Streak(daily, five, w) == 6 && HabitMath.Best(daily, five, w) == 6, "today done: 6, and the best is 6");
        var gap = HabitCounts200((w, 1), (w.AddDays(-2), 1), (w.AddDays(-3), 1), (w.AddDays(-4), 1));
        Check(log, HabitMath.Streak(daily, gap, w) == 1 && HabitMath.Best(daily, gap, w) == 3, $"yesterday missed: today's 1, the best the 3 before ({HabitMath.Best(daily, gap, w)})");
        gap.Remove(w);
        Check(log, HabitMath.Streak(daily, gap, w) == 0, "yesterday missed and today not yet: none");

        // some days of the week
        var mwf = new Habit { Name = "The gym", Days = "1,3,5", StartedOn = w.AddDays(-60) };
        var gym = HabitCounts200((new DateTime(2026, 12, 7), 1), (new DateTime(2026, 12, 4), 1), (new DateTime(2026, 12, 2), 1),
            (new DateTime(2026, 11, 27), 1), (new DateTime(2026, 11, 25), 1), (new DateTime(2026, 11, 23), 1), (new DateTime(2026, 11, 20), 1), (new DateTime(2026, 11, 18), 1),
            (new DateTime(2026, 11, 16), 1));
        Check(log, HabitMath.Streak(mwf, gym, w) == 3 && HabitMath.Best(mwf, gym, w) == 6,
            $"Mon, Wed, Fri: 3 in a row (Tuesdays and Thursdays skipped, a Monday missed before them), the best 6 ({HabitMath.Streak(mwf, gym, w)}, {HabitMath.Best(mwf, gym, w)})");
        gym[new DateTime(2026, 12, 8)] = 1;
        Check(log, HabitMath.Streak(mwf, gym, w) == 3 && HabitMath.IsDue(mwf, w) && !HabitMath.IsDue(mwf, w.AddDays(-1)), "a Tuesday ticked: no different (not one of its days)");

        // counted
        var water = new Habit { Name = "Water", Target = 8, StartedOn = w.AddDays(-10) };
        var glasses = HabitCounts200((w, 3), (w.AddDays(-1), 8), (w.AddDays(-2), 9), (w.AddDays(-3), 4));
        var year = HabitMath.Year(water, glasses, w);
        int Level(DateTime d) => year.First(x => x.Day == d).Level;
        Check(log, HabitMath.Streak(water, glasses, w) == 2 && HabitMath.CountNow(water, glasses, w) == 3 && Level(w) == 2 && Level(w.AddDays(-2)) == 4 && Level(w.AddDays(-3)) == 2
                   && Level(w.AddDays(-4)) == 0,
            "8 glasses a day: 8 and 9 done, 4 not; today's 3 of 8 is a lighter square");

        // weekly
        var weekly = new Habit { Name = "The gym", Period = HabitPeriod.Weekly, Target = 3, StartedOn = w.AddDays(-60) };
        var weeks = HabitCounts200((new DateTime(2026, 12, 7), 1),
            (new DateTime(2026, 11, 30), 1), (new DateTime(2026, 12, 2), 1), (new DateTime(2026, 12, 5), 1),
            (new DateTime(2026, 11, 24), 1), (new DateTime(2026, 11, 26), 1),
            (new DateTime(2026, 11, 9), 1), (new DateTime(2026, 11, 11), 1), (new DateTime(2026, 11, 13), 1),
            (new DateTime(2026, 11, 16), 1), (new DateTime(2026, 11, 17), 1), (new DateTime(2026, 11, 19), 1));
        Check(log, HabitMath.Streak(weekly, weeks, w) == 1 && HabitMath.Best(weekly, weeks, w) == 2 && HabitMath.CountNow(weekly, weeks, w) == 1,
            $"3 times a week: last week done, this one not over (1 of 3) — a streak of 1 week, the best 2 ({HabitMath.Streak(weekly, weeks, w)}, {HabitMath.Best(weekly, weeks, w)})");
        weeks[w] = 2;
        Check(log, HabitMath.Streak(weekly, weeks, w) == 2 && HabitMath.StreakText(weekly, 2) == "2 weeks", "this week done too: 2 weeks");

        // lately
        var often = new Habit { Name = "Floss", StartedOn = w.AddDays(-100) };
        var flossed = HabitCounts200(Enumerable.Range(1, 40).Where(i => i is not (3 or 7 or 10)).Select(i => (w.AddDays(-i), 1)).ToArray());
        var rate = HabitMath.Rate(often, flossed, w);
        Check(log, rate == (26, 29) && HabitMath.RateText(often, rate) == "26 of the last 29 days it was due", $"lately: {HabitMath.RateText(often, rate)} (today isn't over)");
        var weeklyRate = HabitMath.Rate(weekly, weeks, w);
        Check(log, weeklyRate == (3, 4) && HabitMath.RateText(weekly, weeklyRate) == "3 of the last 4 weeks", $"weekly: {HabitMath.RateText(weekly, weeklyRate)} (this week done counts)");

        // its first day
        var late = new Habit { Name = "Stretch", StartedOn = w.AddDays(-2) };
        var before = HabitCounts200((w, 1), (w.AddDays(-1), 1), (w.AddDays(-2), 1), (w.AddDays(-3), 1));
        Check(log, HabitMath.Streak(late, before, w) == 3 && HabitMath.Best(late, before, w) == 3, "a day before its first day doesn't count");

        // the year and the week
        var y = HabitMath.Year(late, before, w);
        Check(log, y.Count == 371 && y[0].Day == new DateTime(2025, 12, 8) && y[0].Day.DayOfWeek == DayOfWeek.Monday && y[^1].Day == new DateTime(2026, 12, 13)
                   && y.Count(d => d.IsFuture) == 4 && y.First(d => d.Day == w.AddDays(-4)).IsBefore && !y.First(d => d.Day == w.AddDays(-3)).IsBefore,
            "the year: 53 weeks from a Monday to this Sunday; the 4 days to come; before its first day (none done)");
        var week = HabitMath.Week(mwf, gym, w);
        Check(log, string.Concat(week.Select(d => d.Letter)) == "TFSSMTW" && week[^1].IsToday && week.Count(d => d.IsDone) == 3 && week.Count(d => !d.IsDue) == 4,
            $"the last week: {string.Concat(week.Select(d => d.Letter))}, 3 done (the Tuesday's tick is one too: {week.Count(d => d.IsDone)})");

        // in words
        string S(Habit h) => HabitMath.ScheduleText(h);
        Check(log, S(new Habit()) == "Every day" && S(new Habit { Days = "1,2,3,4,5" }) == "Weekdays" && S(new Habit { Days = "6,7" }) == "Weekends"
                   && S(new Habit { Days = "5,1,3" }) == "Mon, Wed, Fri" && S(new Habit { Target = 8 }) == "Every day · 8 times a day"
                   && S(new Habit { Period = HabitPeriod.Weekly, Target = 3 }) == "3 times a week" && S(new Habit { Period = HabitPeriod.Weekly }) == "Once a week",
            "how often, in words");
        Check(log, HabitMath.DaysText([3, 1, 5, 3]) == "1,3,5" && HabitMath.DaysText([1, 2, 3, 4, 5, 6, 7]) == "" && HabitMath.DaysOf("").Count == 7
                   && HabitMath.DaysOf("1, 9, x").SetEquals([1]),
            "the days kept as numbers; all seven (or none) is every day");
        Check(log, HabitMath.StreakText(daily, 1) == "1 day" && HabitMath.StreakText(daily, 12) == "12 days" && HabitMath.StreakText(daily, 0) == "", "1 day, 12 days");
        return Task.CompletedTask;
    }

    // ===== the tab =====

    private static async Task HabitTab200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var dialogs = Svc<DialogService>();
        var today = DateTime.Today;
        await HabitClean200Async();
        var read = await HabitAdd200Async(new Habit { Name = "Read 20 pages", StartedOn = today.AddDays(-10), Color = "teal", SortOrder = 1 }, (1, 1), (2, 1), (3, 1), (4, 1));
        var water = await HabitAdd200Async(new Habit { Name = "Water", Target = 8, StartedOn = today.AddDays(-10), Color = "blue", SortOrder = 2 }, (0, 3));
        var gymSaved = await HabitAdd200Async(new Habit { Name = "The gym", Period = HabitPeriod.Weekly, Target = 3, StartedOn = today.AddDays(-30), Color = "orange", SortOrder = 3 });
        string Said() => string.Join(" | ", toasts.Toasts.Select(t => t.Message));
        try
        {
            var page = await PageAsync<HabitsViewModel>(vm, "Habits", read.Id);
            await Until(() => page.Selected?.Id == read.Id && page.YearCells.Count > 0, 100);
            var r = page.Selected!;
            Check(log, r.Streak == 4 && !r.IsDoneNow && r.CountToday == 0 && r.NowText == "Not done yet today" && r.TapText == "Done today",
                $"opened from its id: a streak of {r.Streak}, “{r.NowText}”");
            Check(log, page.YearCells.Count == 371 && page.Months.Count >= 11 && page.YearCaption == "4 days ticked in the last year" && page.StreakCaption == "days in a row",
                $"its year: {page.YearCells.Count} squares, {page.Months.Count} months over them — {page.YearCaption}");
            Check(log, page.RateFigure == "40%" && page.RateCaption == "4 of the last 10 days it was due" && page.SelectedSince.StartsWith("Every day · since ", StringComparison.Ordinal),
                $"lately {page.RateFigure} ({page.RateCaption}: started 10 days ago); {page.SelectedSince}");

            // ----- ticked, unticked -----
            toasts.Toasts.Clear();
            await page.TapCommand.ExecuteAsync(r);
            Check(log, r.IsDoneNow && r.Streak == 5 && r.TapText == "Undo today" && r.NowText == "Done today ✓" && Said().Contains("Read 20 pages — 5 days in a row", StringComparison.Ordinal),
                $"ticked: a streak of {r.Streak} — said: {Said()}");
            Check(log, store.Run(db => db.HabitChecks.Count(c => c.HabitId == read.Id && c.Day == today)) == 1 && page.YearCaption == "5 days ticked in the last year",
                "kept, and today's square filled");
            await page.TapCommand.ExecuteAsync(r);
            Check(log, !r.IsDoneNow && r.Streak == 4 && store.Run(db => db.HabitChecks.Count(c => c.HabitId == read.Id && c.Day == today)) == 0, "tapped again: unticked");

            // ----- a day of the year put right -----
            var yesterday = page.YearCells.First(c => c.Day.Day == today.AddDays(-1));
            Check(log, yesterday is { CanTap: true, Level: 4 } && yesterday.Tip.EndsWith("— done", StringComparison.Ordinal), $"yesterday's square: {yesterday.Tip}");
            await page.TapCellCommand.ExecuteAsync(yesterday);
            Check(log, r.Streak == 0 && page.StreakCaption == "a day done starts one", "yesterday unticked: no streak");
            await page.TapCellCommand.ExecuteAsync(page.YearCells.First(c => c.Day.Day == today.AddDays(-1)));
            Check(log, r.Streak == 4, "ticked again: 4");
            var beforeStart = page.YearCells.First(c => c.Day.Day == read.StartedOn.AddDays(-1));
            await page.TapCellCommand.ExecuteAsync(beforeStart);
            Check(log, !beforeStart.CanTap && store.Run(db => db.HabitChecks.Count(c => c.HabitId == read.Id)) == 4, "a day before its first day: not tickable");

            // ----- once more, once fewer -----
            var w = page.Active.First(h => h.Id == water.Id);
            page.OpenCommand.Execute(w);
            Check(log, page.Selected == w && w.CountText == "3 of 8 today" && w.TapText == "Once more" && w.CanLessToday, $"Water: {w.CountText}");
            await page.TapCommand.ExecuteAsync(w);
            await page.LessCommand.ExecuteAsync(w);
            await page.LessCommand.ExecuteAsync(w);
            Check(log, w.CountToday == 2 && w.NowText == "2 of 8 today", $"once more, twice fewer: {w.NowText}");
            toasts.Toasts.Clear();
            for (int i = 0; i < 6; i++) await page.TapCommand.ExecuteAsync(w);
            Check(log, w.IsDoneNow && w.NowText == "8 of 8 today — done ✓" && Said().Contains("Water — done", StringComparison.Ordinal) && page.YearCells.Single(c => c.IsToday).Level == 4,
                $"at 8: done — said: {Said()}");

            // ----- weekly -----
            var g = page.Active.First(h => h.Id == gymSaved.Id);
            page.OpenCommand.Execute(g);
            await page.TapCommand.ExecuteAsync(g);
            int daysLeft = 8 - HabitMath.DayNumber(today);
            Check(log, g.CountNow >= 1 && g.CountToday == 1 && g.TapText == "Undo today"
                       && g.NowText == $"{g.CountNow} of 3 this week" + (g.IsDoneNow ? " — done ✓" : daysLeft == 1 ? " — today's the last day" : $" — {daysLeft} days left"),
                $"the gym, 3 times a week: {g.NowText}");
            await page.TapCommand.ExecuteAsync(g);
            Check(log, g.CountToday == 0, "today's undone");

            // ----- paused and back -----
            toasts.Toasts.Clear();
            await page.TogglePauseCommand.ExecuteAsync(g);
            Check(log, g.IsPaused && page.Paused.Contains(g) && !page.Active.Contains(g) && page.HasPaused && page.Caption.Contains("1 paused", StringComparison.Ordinal)
                       && store.Run(db => db.Habits.First(h => h.Id == gymSaved.Id).IsPaused),
                $"paused: under Paused — {page.Caption}");
            toasts.Toasts.LastOrDefault(t => t.Message.Contains("paused", StringComparison.Ordinal))?.ActCommand.Execute(null);
            await Until(() => !g.IsPaused && page.Active.Contains(g), 30);
            Check(log, !g.IsPaused && page.Active.Contains(g) && !page.HasPaused, "Undo: back with the others");

            // ----- changed -----
            var editing = page.EditCommand.ExecuteAsync(g);
            await Until(() => dialogs.Dialogs.OfType<HabitDialogViewModel>().Any(d => !d.IsClosing), 30);
            var edit = dialogs.Dialogs.OfType<HabitDialogViewModel>().LastOrDefault(d => !d.IsClosing);
            Check(log, edit is { IsEdit: true, IsWeekly: true, Target: 3, Summary: "3 times a week", Heading: "Habit" }, $"Change: {edit?.Summary}");
            edit?.FewerCommand.Execute(null);
            Check(log, edit is { Target: 2, Summary: "2 times a week", TargetLabel: "times a week" }, "one fewer: 2 times a week");
            edit?.SaveCommand.Execute(null);
            await editing;
            Check(log, g.Target == 2 && g.ScheduleText == "2 times a week" && store.Run(db => db.Habits.First(h => h.Id == gymSaved.Id).Target) == 2, "saved: 2 times a week");

            // ----- a new one -----
            var adding = page.New();
            await Until(() => dialogs.Dialogs.OfType<HabitDialogViewModel>().Any(d => !d.IsClosing && d.IsNew), 30);
            var add = dialogs.Dialogs.OfType<HabitDialogViewModel>().Last(d => !d.IsClosing && d.IsNew);
            add.SaveCommand.Execute(null);
            Check(log, add.Error?.StartsWith("What's the habit?", StringComparison.Ordinal) == true && dialogs.Dialogs.Contains(add), "no name: asked for one, still open");
            add.Name = "Stretch";
            foreach (var d in add.DayChoices) add.ToggleDayCommand.Execute(d);
            add.SaveCommand.Execute(null);
            Check(log, add.Error == "Pick at least one day" && add.Error != null, "no days: asked for one");
            add.SetDaysCommand.Execute("weekdays");
            Check(log, add.Summary == "Weekdays" && add.DayChoices.Count(d => d.IsOn) == 5 && add.Error == null, $"Weekdays: {add.Summary}");
            add.Remind = true;
            add.RemindTime = new TimeSpan(7, 30, 0);
            add.SetColorCommand.Execute("green");
            add.SaveCommand.Execute(null);
            await adding;
            var stretch = page.Selected;
            Check(log, stretch is { Name: "Stretch", Days: "1,2,3,4,5", RemindAt: 450, Color: "green", Period: HabitPeriod.Daily, Target: 1 } && stretch.Id > 0
                       && page.SelectedSince.EndsWith("a reminder at " + Format.Time(today.AddMinutes(450)), StringComparison.Ordinal) && page.Active.Contains(stretch),
                $"a new one, open: {page.SelectedSince}");

            // ----- deleted, and back with its days -----
            r = page.Active.First(h => h.Id == read.Id);
            toasts.Toasts.Clear();
            await page.DeleteCommand.ExecuteAsync(r);
            Check(log, !page.Active.Any(h => h.Id == read.Id) && store.Run(db => db.Habits.Count(h => h.Id == read.Id) + db.HabitChecks.Count(c => c.HabitId == read.Id)) == 0,
                $"deleted, with its days — said: {Said()}");
            toasts.Toasts.LastOrDefault(t => t.Message.StartsWith("Read 20 pages deleted", StringComparison.Ordinal))?.ActCommand.Execute(null);
            await Until(() => page.Active.Any(h => h.Id == read.Id), 50);
            var back = page.Active.FirstOrDefault(h => h.Id == read.Id);
            Check(log, back is { Streak: 4 } && page.Selected == back && store.Run(db => db.HabitChecks.Count(c => c.HabitId == read.Id)) == 4, "Undo: back, with its 4 days");

            // ----- search -----
            var hits = SearchService.Filter(await Svc<SearchService>().BuildIndexAsync(), "stretch");
            Check(log, hits.Any(x => x is { Kind: "Habit", Title: "Stretch", Subtitle: "Weekdays", Page: "Habits" } && x.Parameter is int sid && sid == stretch?.Id),
                "search finds a habit (how often under it) and opens it");

            // ----- Esc -----
            Check(log, page.OnEscape() && page.Selected == null && page.ShowPickHint && !page.OnEscape(), "Esc: closed (a word to pick one); again: nothing to close");
            page.OpenCommand.Execute(back);
        }
        finally
        {
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
        }
    }

    // ===== Today =====

    private static async Task HabitToday200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var today = DateTime.Today;
        await HabitClean200Async();
        var read = await HabitAdd200Async(new Habit { Name = "Read 20 pages", StartedOn = today.AddDays(-10), Color = "teal", SortOrder = 1 }, (1, 1), (2, 1), (3, 1), (4, 1));
        var water = await HabitAdd200Async(new Habit { Name = "Water", Target = 8, StartedOn = today.AddDays(-10), Color = "blue", SortOrder = 2 }, (0, 8));
        var gym = await HabitAdd200Async(new Habit { Name = "The gym", Period = HabitPeriod.Weekly, Target = 3, StartedOn = today.AddDays(-30), Color = "orange", SortOrder = 3 });
        var tomorrowOnly = await HabitAdd200Async(new Habit { Name = "Call home", Days = HabitMath.DayNumber(today.AddDays(1)).ToString(), StartedOn = today.AddDays(-30), SortOrder = 4 });
        var paused = await HabitAdd200Async(new Habit { Name = "Journal", IsPaused = true, StartedOn = today.AddDays(-30), SortOrder = 5 });

        var habits = await PageAsync<HabitsViewModel>(vm, "Habits", read.Id);
        await Until(() => habits.Selected?.Id == read.Id, 100);
        var day = await PageAsync<TodayViewModel>(vm, "Today");
        if (day.Date != today) day.GoTodayCommand.Execute(null);
        await Until(() => day.Habits.Any(h => h.Habit.Id == read.Id), 100);
        var ids = day.Habits.Select(h => h.Habit.Id).ToList();
        Check(log, ids.SequenceEqual([read.Id, water.Id, gym.Id]) && !ids.Contains(paused.Id) && !ids.Contains(tomorrowOnly.Id) && day.HabitsCaption == "1 of 3 done",
            $"Today: the day's habits — {string.Join(", ", day.Habits.Select(h => h.Name))} ({day.HabitsCaption}); not the paused one, nor one due another day");
        var row = day.Habits.First(h => h.Habit.Id == read.Id);
        var waterRow = day.Habits.First(h => h.Habit.Id == water.Id);
        var gymRow = day.Habits.First(h => h.Habit.Id == gym.Id);
        Check(log, row is { IsDone: false, Streak: 4, HasStreak: true, Caption: "" } && waterRow is { IsDone: true, Caption: "8 of 8", CanLess: true }
                   && gymRow.Caption == $"{gymRow.Count} of 3 this week",
            $"each with its streak or its count: {row.StreakTip}, {waterRow.Caption}, {gymRow.Caption}");

        // ticked on Today: the tab catches up; ticked in the tab: Today does
        await day.TapHabitCommand.ExecuteAsync(row);
        Check(log, row is { IsDone: true, Streak: 5 } && day.HabitsCaption == "2 of 3 done", $"ticked on Today: {row.StreakTip}");
        var inTab = habits.Active.First(h => h.Id == read.Id);
        await Until(() => inTab.IsDoneNow, 30);
        Check(log, inTab is { IsDoneNow: true, Streak: 5 }, "the Habits tab caught up");
        await habits.TapCommand.ExecuteAsync(inTab);
        await Until(() => !row.IsDone, 30);
        Check(log, row is { IsDone: false, Streak: 4 } && day.HabitsCaption == "1 of 3 done", "unticked in the tab: Today caught up");
        await day.LessHabitCommand.ExecuteAsync(waterRow);
        Check(log, waterRow is { IsDone: false, Count: 7, Caption: "7 of 8" } && day.HabitsCaption == "0 of 3 done", "once fewer on Today: 7 of 8");

        // another day; the days to come
        day.PreviousDayCommand.Execute(null);
        await Until(() => day.Habits.Count > 0 && day.Habits[0].Day == today.AddDays(-1), 100);
        var past = day.Habits.FirstOrDefault(h => h.Habit.Id == read.Id);
        Check(log, past is { IsDone: true, Streak: 4 } && past.Day == today.AddDays(-1), "yesterday: ticked then, its streak as it was");
        await day.TapHabitCommand.ExecuteAsync(past);
        Check(log, past is { IsDone: false } && Svc<DataStore>().Run(db => db.HabitChecks.Count(c => c.HabitId == read.Id && c.Day == today.AddDays(-1))) == 0,
            "unticked on that day: that day's tick goes");
        await day.TapHabitCommand.ExecuteAsync(past);
        day.NextDayCommand.Execute(null);
        day.NextDayCommand.Execute(null);
        await Until(() => day.Date == today.AddDays(1) && !day.HasHabits, 100);
        Check(log, !day.HasHabits && day.Habits.Count == 0, "tomorrow: nothing to tick yet");
        day.GoTodayCommand.Execute(null);
        await Until(() => day.Habits.Count == 3, 100);

        // open it in the tab
        day.OpenHabitCommand.Execute(day.Habits.First(h => h.Habit.Id == gym.Id));
        await Until(() => vm.Shell!.CurrentPage is HabitsViewModel { Selected: not null } p && p.Selected.Id == gym.Id, 100);
        Check(log, vm.Shell!.CurrentPage is HabitsViewModel { Selected: { } s } && s.Id == gym.Id, "a row opens the habit in Habits");
    }

    // ===== the reminder =====

    private static async Task HabitRemind200Async(StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var toasts = Svc<ToastService>();
        var (sound, quiet, keys) = (settings.ReminderSound, settings.QuietHours, settings.RemindedKeys);
        settings.ReminderSound = false;
        settings.QuietHours = false;
        settings.RemindedKeys = [];
        var seen = new List<ToastViewModel>();
        void Record(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null) seen.AddRange(e.NewItems.OfType<ToastViewModel>());
        }
        toasts.Toasts.CollectionChanged += Record;
        try
        {
            var now = DateTime.Now;
            int minutes = (int)now.TimeOfDay.TotalMinutes;
            if (minutes < 10)
            {
                log.AppendLine("  (just after midnight: the reminder checks wait for a later run)");
                return;
            }
            var today = now.Date;
            await HabitClean200Async();
            int earlier = minutes - 5;
            var read = await HabitAdd200Async(new Habit { Name = "Read 20 pages", RemindAt = earlier, StartedOn = today.AddDays(-5), Notes = "after the morning coffee\nand before mail" });
            var water = await HabitAdd200Async(new Habit { Name = "Water", Target = 8, RemindAt = earlier, StartedOn = today.AddDays(-5) }, (0, 3));
            var done = await HabitAdd200Async(new Habit { Name = "Floss", RemindAt = earlier, StartedOn = today.AddDays(-5) }, (0, 1));
            var pausedOne = await HabitAdd200Async(new Habit { Name = "Journal", RemindAt = earlier, IsPaused = true, StartedOn = today.AddDays(-5) });
            var notToday = await HabitAdd200Async(new Habit { Name = "Call home", Days = HabitMath.DayNumber(today.AddDays(1)).ToString(), RemindAt = earlier, StartedOn = today.AddDays(-5) });
            var hoursAgo = minutes >= 200 ? await HabitAdd200Async(new Habit { Name = "Cold shower", RemindAt = minutes - 190, StartedOn = today.AddDays(-5) }) : null;
            var later = minutes <= 1400 ? await HabitAdd200Async(new Habit { Name = "Stretch", RemindAt = minutes + 30, StartedOn = today.AddDays(-5) }) : null;
            int daysLeft = 8 - HabitMath.DayNumber(today);
            var tight = await HabitAdd200Async(new Habit { Name = "The gym", Period = HabitPeriod.Weekly, Target = daysLeft, RemindAt = earlier, StartedOn = today.AddDays(-30) });
            var roomy = daysLeft >= 2
                ? await HabitAdd200Async(new Habit { Name = "Practise the cello", Period = HabitPeriod.Weekly, Target = 1, RemindAt = earlier, StartedOn = today.AddDays(-30) })
                : null;

            var check = typeof(ReminderService).GetMethod("CheckHabitsAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            await (Task)check.Invoke(Svc<ReminderService>(), [now])!;
            await Task.Delay(400);
            log.AppendLine("  reminders: " + string.Join(" | ", seen.Select(t => $"{t.Title}: {t.Message} [{t.ActionText}]")));
            ToastViewModel? Find(string name) => seen.LastOrDefault(t => (t.Title ?? "").EndsWith(name, StringComparison.Ordinal));
            Check(log, Find("Read 20 pages") is { Message: "Not done yet today · after the morning coffee", ActionText: "Done" }, "at its time, not done: said, with why");
            Check(log, Find("Water") is { Message: "3 of 8 today", ActionText: "One more" }, "a counted one: how many, and One more");
            Check(log, Find("Floss") == null && Find("Journal") == null && Find("Call home") == null, "done, paused, not one of its days: nothing");
            Check(log, hoursAgo == null || Find("Cold shower") == null, "more than three hours late: not said");
            Check(log, later == null || Find("Stretch") == null, "its time not yet: not yet");
            var tightText = (daysLeft == 1 ? "Once more this week" : $"{daysLeft} more times this week") + (daysLeft == 1 ? " — today's the last day" : $" — {daysLeft} days left");
            Check(log, Find("The gym")?.Message == tightText && (roomy == null || Find("Practise the cello") == null),
                $"weekly: only when the days left are just enough — “{Find("The gym")?.Message}”");

            int count = seen.Count;
            await (Task)check.Invoke(Svc<ReminderService>(), [now])!;
            await Task.Delay(300);
            Check(log, seen.Count == count, "each said once");

            var habits = Svc<HabitService>();
            Find("Read 20 pages")?.ActCommand.Execute(null);
            Find("Water")?.ActCommand.Execute(null);
            await Until(() => seen.Any(t => t.Message == "Read 20 pages — done") && seen.Any(t => t.Message == "Water — 4 of 8 today"), 40);
            var counts = await habits.CountsAsync([read.Id, water.Id]);
            Check(log, counts[read.Id][today] == 1 && counts[water.Id][today] == 4 && seen.Any(t => t.Message == "Read 20 pages — done"),
                "Done ticks it; One more adds one (4 of 8)");
            int again = await habits.DoneAsync(read, today);
            Check(log, again == 1, "Done again (ticked meanwhile): left as it is");
            var bell = Svc<NotificationService>().Items.FirstOrDefault(e => e.Title?.EndsWith("Read 20 pages", StringComparison.Ordinal) == true);
            Check(log, bell is { Page: "Habits" } && bell.Parameter is int id && id == read.Id, "kept in the bell: Open goes to the habit");
            _ = done;
            _ = pausedOne;
            _ = notToday;
        }
        finally
        {
            toasts.Toasts.CollectionChanged -= Record;
            (settings.ReminderSound, settings.QuietHours, settings.RemindedKeys) = (sound, quiet, keys);
        }
    }

    // ===== the look =====

    private static async Task HabitLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        var dialogs = Svc<DialogService>();
        var today = DateTime.Today;
        try
        {
            await SplitReset200(vm);
            await HabitClean200Async();
            Svc<ToastService>().Toasts.Clear();
            // a year of made-up days, the same every run
            var rnd = new Random(31);
            List<(int, int)> Days(int from, Func<int, int> count) => Enumerable.Range(1, from).Select(i => (i, count(i))).Where(d => d.Item2 > 0).ToList();
            var read = await HabitAdd200Async(new Habit { Name = "Read 20 pages", StartedOn = today.AddDays(-330), Color = "teal", SortOrder = 1, RemindAt = 21 * 60,
                Notes = "Before bed, instead of the phone" }, [.. Days(330, i => i <= 12 ? 1 : rnd.NextDouble() < 0.82 ? 1 : 0)]);
            await HabitAdd200Async(new Habit { Name = "Water", Target = 8, StartedOn = today.AddDays(-200), Color = "sky", SortOrder = 2 },
                [(0, 5), .. Days(200, i => rnd.NextDouble() < 0.9 ? rnd.Next(4, 10) : 0)]);
            await HabitAdd200Async(new Habit { Name = "The gym", Period = HabitPeriod.Weekly, Target = 3, StartedOn = today.AddDays(-250), Color = "orange", SortOrder = 3 },
                [.. Days(250, i => today.AddDays(-i).DayOfWeek is DayOfWeek.Monday or DayOfWeek.Wednesday or DayOfWeek.Friday && rnd.NextDouble() < 0.85 ? 1 : 0)]);
            await HabitAdd200Async(new Habit { Name = "Practise the cello", Days = "1,3,5", StartedOn = today.AddDays(-90), Color = "rose", SortOrder = 4 },
                [.. Days(90, i => rnd.NextDouble() < 0.7 ? 1 : 0)]);
            await HabitAdd200Async(new Habit { Name = "Walk the dog", IsPaused = true, StartedOn = today.AddDays(-120), Color = "green", SortOrder = 5 },
                [.. Days(120, i => i > 20 && rnd.NextDouble() < 0.9 ? 1 : 0)]);

            var page = await PageAsync<HabitsViewModel>(vm, "Habits", read.Id);
            await Until(() => page.Selected?.Id == read.Id && page.YearCells.Count == 371, 100);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "habits.png"));
            Check(log, page.Active.Count == 4 && page.Paused.Count == 1 && page.Selected!.Streak >= 12, $"the look: {page.Caption}; {page.Selected?.StreakText} in a row, {page.RateCaption}");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "habits-dark.png"));
            settings.Theme = theme;

            var adding = page.New();
            await Until(() => dialogs.Dialogs.OfType<HabitDialogViewModel>().Any(d => !d.IsClosing), 30);
            var add = dialogs.Dialogs.OfType<HabitDialogViewModel>().Last(d => !d.IsClosing);
            add.Name = "Floss";
            add.SetDaysCommand.Execute("all");
            add.Remind = true;
            add.RemindTime = new TimeSpan(22, 15, 0);
            add.SetColorCommand.Execute("cyan");
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "habit-dialog.png"));
            add.Cancel();
            await adding;
            Check(log, !page.Active.Any(h => h.Name == "Floss"), "the dialog, cancelled: nothing added");

            var day = await PageAsync<TodayViewModel>(vm, "Today");
            if (day.Date != today) day.GoTodayCommand.Execute(null);
            await Until(() => day.Habits.Count > 0, 100);
            await Task.Delay(700);
            FindVisuals<System.Windows.Controls.TextBlock>(window).LastOrDefault(t => t.IsVisible && t.Text == "All habits")?.BringIntoView();
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "today-habits.png"));
            Check(log, day.Habits.Count >= 3, $"Today's card: {day.HabitsCaption}");
        }
        finally
        {
            settings.Theme = theme;
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
        }
    }
}
#endif
