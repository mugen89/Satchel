#if DEBUG
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.4.5 checks: the calendar with every tab's dates (layers, filters, Today, the dashboard), the new reminders
/// (loans, goals, expiring files and cards, new episodes, medicine, visits), the quick wins (vault rename, recipe plurals,
/// the study goal, Spin &amp; Go pay tables and goals, Games columns, Sheets find and replace, folding checklists, board
/// align and space, dragging sidebar tabs and group looks), Health, and Skills with Learning.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V145TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        await Task.Delay(600);
        // No internet in these checks (episode lists aren't fetched; nothing leaves the PC).
        Svc<SettingsService>().Current.OnlineFeatures = false;
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("Logic", () => { Logic145(log); return Task.CompletedTask; }),
                     ("Calendar layers", () => Calendar145Async(window, vm, dir, log)),
                     ("Reminders", () => Reminders145Async(window, vm, dir, log)),
                     ("Health", () => Health145Async(window, vm, dir, log)),
                     ("Skills and Learning", () => Skills145Async(window, vm, dir, log)),
                     ("File vault rename", () => Vault145Async(window, vm, dir, log)),
                     ("Study goal", () => StudyGoal145Async(window, vm, dir, log)),
                     ("Spin & Go", () => Spins145Async(window, vm, dir, log)),
                     ("Games columns", () => Games145Async(window, vm, dir, log)),
                     ("Sheets find", () => Sheets145Async(window, vm, dir, log)),
                     ("Checklists", () => Checklists145Async(window, vm, dir, log)),
                     ("Board align", () => Board145Async(window, vm, dir, log)),
                     ("Sidebar drag", () => Sidebar145Async(window, vm, dir, log)),
                     ("Watching", () => Watching145Async(window, vm, dir, log)),
                     ("Search, dashboard, Insights", () => Integration145Async(window, vm, dir, log)),
                 })
        {
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            File.WriteAllText(Path.Combine(dir, "v145.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v145.txt"), log.ToString());
    }

    // ===== pure logic =====

    private static void Logic145(StringBuilder log)
    {
        // Recipe amounts: plurals, words, vague amounts.
        foreach (var (line, factor, units, want) in new (string, double, string, string)[]
                 {
                     ("1 cucumber", 2, "", "2 cucumbers"),
                     ("2 cups flour", 0.5, "", "1 cup flour"),
                     ("a pinch of salt", 2, "", "a pinch of salt"),
                     ("A good pinch of pepper", 3, "", "A good pinch of pepper"),
                     ("an onion, chopped", 2, "", "2 onions, chopped"),
                     ("half a lemon", 2, "", "1 lemon"),
                     ("1 large egg, beaten", 3, "", "3 large eggs, beaten"),
                     ("2 tomatoes", 0.5, "", "1 tomato"),
                     ("1 bay leaf", 2, "", "2 bay leaves"),
                     ("1 cherry", 2, "", "2 cherries"),
                     ("1 400 g can of tomatoes", 2, "", "2 × 400 g cans of tomatoes"),
                     ("1 tsp salt", 2, "", "2 tsp salt"),
                     ("1 clove garlic", 3, "", "3 cloves garlic"),
                     ("2 eggs", 1, "", "2 eggs"),
                     ("a dozen eggs", 0.5, "", "6 eggs"),
                     ("salt to taste", 2, "", "salt to taste"),
                 })
        {
            var got = RecipeMath.Scale(line, factor, units);
            Check(log, got == want, $"recipe: “{line}” × {factor} → “{got}”{(got == want ? "" : $" (wanted “{want}”)")}");
        }

        // Study goal: a day's goal and its streak, a week's goal.
        var today = DateTime.Today;
        var sessions = new List<(DateTime, int)> { (today.AddDays(-2).AddHours(10), 40), (today.AddDays(-1).AddHours(19), 30), (today.AddHours(8), 10) };
        var day = StudyGoal.Of(sessions, "day", 30, today.AddHours(21));
        Check(log, day.Streak == 2 && !day.Met && day.Message != null && day.Message.Contains("20 min") && day.Message.Contains("2-day streak"),
            $"study goal (30 min a day): streak {day.Streak}, “{day.Text}”, reminder “{day.Message}”");
        var none = StudyGoal.Of(sessions.Take(2), "", 0, today.AddHours(21));
        Check(log, none.Streak == 2 && none.Message?.Contains("2-day streak") == true, $"no goal: a streak of any study ({none.Streak}) and a nudge “{none.Message}”");
        var week = StudyGoal.Of(sessions, "week", 600, Format.StartOfWeek(today).AddDays(6).AddHours(21));
        Check(log, week.Kind == "week" && week.Fraction < 1, $"a week's goal: {week.Text} · {week.Message}");

        // Skill levels.
        Check(log, SkillLevels.Level(0) == 1 && SkillLevels.Level(180) == 2 && SkillLevels.Level(600) == 3 && SkillLevels.Level(60 * 1000) == 10,
            "skill levels: 0 h → 1, 3 h → 2, 10 h → 3, 1000 h → 10");
        Check(log, Math.Abs(SkillLevels.Progress(390) - 0.5) < 0.01 && SkillLevels.ToNext(390) == 210, $"half way from 3 h to 10 h at 6.5 h, 3.5 h to go ({SkillLevels.Progress(390):0.00}, {SkillLevels.ToNext(390)} min)");

        // Spin & Go pay tables.
        var table = new SpinPayTable { Site = "PokerStars", FeePercent = 7, Splits = [new SpinSplit { FromMultiplier = 100, First = 80, Second = 12, Third = 8 }] };
        Check(log, Spins.Prize(5, 100, 1, table) == 400 && Spins.Prize(5, 100, 2, table) == 60 && Spins.Prize(5, 100, 3, table) == 40 && Spins.Prize(5, 10, 2, table) == 0 && Spins.Prize(5, 10, 1, table) == 50,
            "pay table: from 100× the pool is shared 80 / 12 / 8; under it the winner takes it all");
        Check(log, table.BreakEven is { } be && Math.Abs(be - 0.3584) < 0.001, $"the break-even at a 7% fee: {table.BreakEven:P2}");
        var settings = new GambleSettings { SpinPayTables = [table, new SpinPayTable { Site = "", FeePercent = 8 }] };
        Check(log, settings.PayTableFor("pokerstars")?.Site == "PokerStars" && settings.PayTableFor("GGPoker")?.FeePercent == 8, "a site's own table, or the one for every other site");

        // Checklists: folding, and a parent dragged with what's under it.
        var items = ChecklistTree.Parse("- A\n  - a1\n  - a2\n    - a2x\n- B\n- C\n  - c1");
        items[0].IsCollapsed = true;
        ChecklistTree.UpdateFolding(items);
        Check(log, items[0].HasChildren && items[1].IsFolded && items[3].IsFolded && !items[4].IsFolded && !items[0].IsFolded, "folding A hides everything under it, not B");
        items[4].IsCollapsed = true; // B has no sub-items: it can't stay folded
        ChecklistTree.UpdateFolding(items);
        Check(log, !items[4].IsCollapsed, "an item without sub-items can't be folded");
        var list = items.ToList();
        var a = list[0];
        list.RemoveAt(0);
        list.Insert(4, a); // A dragged below B (after the move it sits between B and C)
        var order = ChecklistTree.MoveWithChildren(list, a, 0);
        var shape = string.Join(",", order.Select(i => new string('.', i.Indent) + i.Text));
        Check(log, shape == "B,A,.a1,.a2,..a2x,C,.c1", $"A dragged below B takes its sub-items along: {shape}");
        var list2 = items.ToList();
        var b = list2[4];
        list2.RemoveAt(4);
        list2.Insert(6, b); // B dropped between C and c1: it goes after C's sub-items
        var order2 = ChecklistTree.MoveWithChildren(list2, b, 4);
        var shape2 = string.Join(",", order2.Select(i => new string('.', i.Indent) + i.Text));
        Check(log, shape2 == "A,.a1,.a2,..a2x,C,.c1,B", $"dropped inside C's sub-items, B goes after them: {shape2}");

        // Calendar layer choices.
        var on = CalendarFeed.Enabled("-bills,+journal");
        Check(log, !on.Contains("bills") && on.Contains("journal") && on.Contains("loans") && !on.Contains("workouts"), "layer choices: bills off, journal on, the rest as they come");
        Check(log, CalendarFeed.Choices(on) == "-bills,+journal", $"…and written back the same: {CalendarFeed.Choices(on)}");

        // A loan's instalments.
        var loan = new MoneyLoan { Id = 1, Name = "Car", Principal = 1200, Rate = 0, TermMonths = 12, StartDate = today.AddMonths(-1), PaymentDay = Math.Min(28, today.Day), Status = LoanStatus.Active };
        var data = new LedgerData([], [], [], [], [], [], [], [], [loan], [new LoanPayment { LoanId = 1, Date = today.AddDays(-1), Amount = 100, Principal = 100 }], [], "EUR", 1);
        var plan = CalendarFeed.Instalments(data, loan, today.AddYears(2)).ToList();
        Check(log, plan.Count == 11 && plan.All(p => p.Amount == 100), $"a 0% loan of 1200 over 12 months, one paid: {plan.Count} instalments of 100 to come");

        // Medicine plans.
        var med = new Medication { Id = 7, Name = "Vitamin D", Times = "20:00,08:00", Days = 127 };
        Check(log, string.Join(",", med.TimeList.Select(t => t.ToString(@"hh\:mm"))) == "08:00,20:00", "times are read and sorted");
        var planToday = HealthService.Plan([med], [new MedicationDose { MedicationId = 7, ScheduledAt = today.AddHours(8), TakenAt = today.AddHours(8.2) }], today);
        Check(log, planToday.Count == 2 && planToday[0].IsTaken && planToday[1].IsOpen, "today's plan: 08:00 taken, 20:00 still to take");
        var weekdays = new Medication { Times = "09:00", Days = 1 << (int)DayOfWeek.Monday };
        Check(log, weekdays.IsDueOn(Format.StartOfWeek(today).AddDays(Format.WeekStartsMonday ? 0 : 1)) && !weekdays.IsDueOn(Format.StartOfWeek(today).AddDays(Format.WeekStartsMonday ? 1 : 2)),
            "a Mondays-only medicine is due on Monday and not on Tuesday");
        Check(log, HealthEntryDialogViewModel.ParseHours("7:30") == 7.5 && HealthEntryDialogViewModel.ParseHours("7h45") == 7.75 && HealthEntryDialogViewModel.ParseHours("6.5") == 6.5,
            "sleep typed as 7:30, 7h45 or 6.5");

        // Episodes: a fresh list keeps what was watched.
        var old = new List<Episode> { new() { Season = 1, Number = 1, Watched = true, WatchedAt = today }, new() { Season = 1, Number = 2 } };
        var fresh = new List<Episode> { new() { Season = 1, Number = 1, Title = "Pilot" }, new() { Season = 1, Number = 2 }, new() { Season = 1, Number = 3, Airdate = today.ToString("yyyy-MM-dd") } };
        var merged = EpisodeService.Merge(old, fresh);
        Check(log, merged.Count == 3 && merged[0].Watched && merged[0].WatchedAt == today && !merged[2].Watched, "a refreshed episode list keeps what you'd watched");

        // Sheets: find and replace (as one undo).
        var book = Services.Sheets.Workbook.New();
        var doc = new SheetDocument(book);
        doc.Commit(0, 0, "apple");
        doc.Commit(1, 0, "Pineapple");
        doc.Commit(2, 0, "pear");
        doc.Commit(3, 0, "=A1&\"s\"");
        book.Sheets.Add(new Services.Sheets.Sheet("Two"));
        book.SetRaw(book.Sheets[1], 0, 0, "apple pie");
        book.Recalculate();
        var hits = doc.FindAll("apple", matchCase: false, wholeCell: false, allSheets: false);
        Check(log, hits.Count == 3, $"find “apple” on this sheet: {hits.Count} (apple, Pineapple, and the formula showing “apples”)");
        Check(log, doc.FindAll("apple", false, false, allSheets: true).Count == 4, "…and 4 in the whole workbook");
        Check(log, doc.FindAll("apple", matchCase: true, wholeCell: true, allSheets: false).Count == 1, "match case + whole cell: only “apple”");
        int replaced = doc.Replace(hits, "apple", "plum", false, false);
        Check(log, replaced == 2 && doc.RawAt(0, 0) == "plum" && doc.RawAt(1, 0) == "Pineplum" && doc.Sheet.Get(3, 0)?.Display == "plums",
            $"replace all: {replaced} cells changed (the formula follows A1 by itself): {doc.RawAt(0, 0)}, {doc.RawAt(1, 0)}, {doc.Sheet.Get(3, 0)?.Display}");
        doc.Undo();
        Check(log, doc.RawAt(0, 0) == "apple" && doc.RawAt(1, 0) == "Pineapple", "one undo takes it all back");
    }

    // ===== the calendar with every tab's dates =====

    private sealed record Seeded145(Subscription Bill, MoneyLoan Loan, MoneyGoal Goal, VaultFile? File, VaultAccount Card, WatchItem Show, BucketItem Bucket, Countdown Countdown,
        Course Course, HealthVisit Visit, Medication Med, Skill Skill, SkillMilestone Milestone);

    private static Seeded145? _seed145;

    private static async Task<Seeded145> Seed145Async(string dir)
    {
        if (_seed145 != null) return _seed145;
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        var bill = new Subscription { Name = "Power bill", Amount = 61.5m, Kind = MoneyKind.Bill, Cycle = BillingCycle.Monthly, NextDue = today, RemindDays = 3, Currency = "EUR" };
        await store.AddAsync(bill);
        var target = today.AddDays(2);
        while (target.Day > 28) target = target.AddDays(1);
        var loan = new MoneyLoan { Name = "Car loan", Lender = "Bank", Principal = 6000, Rate = 6, TermMonths = 24, StartDate = target.AddMonths(-1), PaymentDay = target.Day };
        await store.AddAsync(loan);
        var goal = new MoneyGoal { Name = "New bike", Target = 500, Saved = 100, TargetDate = today.AddDays(5) };
        await store.AddAsync(goal);
        // A file that expires in five days (the reminder's "a week before" step).
        var path = Path.Combine(dir, "Passport scan.txt");
        File.WriteAllText(path, "passport");
        var vault = Svc<FileVault>();
        var import = await vault.AddFilesAsync([path], "IDs");
        var file = import.Added.FirstOrDefault() ?? import.Duplicates.FirstOrDefault();
        if (file != null)
        {
            file.ExpiresAt = today.AddDays(5);
            await vault.SaveAsync([file]);
        }
        var profile = new VaultProfile { Name = "City Bank" };
        await store.AddAsync(profile);
        var card = new VaultAccount { ProfileId = profile.Id, Kind = AccountKind.Card, Label = "Debit card", ExpiresAt = today.AddDays(20) };
        await store.AddAsync(card);
        var episodes = new List<Episode>
        {
            new() { Season = 1, Number = 1, Title = "Pilot", Airdate = today.AddDays(-7).ToString("yyyy-MM-dd"), Watched = true, WatchedAt = today.AddDays(-6) },
            new() { Season = 1, Number = 2, Title = "The Second", Airdate = today.ToString("yyyy-MM-dd") },
            new() { Season = 1, Number = 3, Title = "The Third", Airdate = today.AddDays(7).ToString("yyyy-MM-dd") },
        };
        var show = new WatchItem { Title = "Harbour Lights", Kind = WatchKind.Show, Status = WatchStatus.Watching, EpisodesJson = JsonSerializer.Serialize(episodes), ExternalId = "tvmaze:0" };
        await store.AddAsync(show);
        var bucket = new BucketItem { Title = "See the northern lights", Emoji = "🌌", TargetDate = today.AddDays(10) };
        await store.AddAsync(bucket);
        var countdown = new Countdown { Title = "Concert", Emoji = "🎸", Date = today.AddDays(12) };
        await store.AddAsync(countdown);
        var course = new Course { Title = "Guitar basics", Status = CourseStatus.Active, TargetDate = today.AddDays(15), HoursEstimate = 6 };
        await store.AddAsync(course);
        await store.AddAsync(new StudySession { CourseId = course.Id, Date = DateTime.Now.AddDays(-1), Minutes = 120 });
        var visit = new HealthVisit { Kind = VisitKind.Checkup, Title = "Yearly check-up", Date = DateTime.Now.AddHours(2), HasTime = true, Minutes = 30, Doctor = "Dr. Smith", Place = "City Clinic", RemindMinutes = 180 };
        await store.AddAsync(visit);
        var at = DateTime.Now.AddMinutes(-10);
        var med = new Medication { Name = "Vitamin D", Dose = "1 tablet", Times = $"{at.Hour:00}:{at.Minute:00}", Days = 127, Remind = true, Stock = 5, RefillAt = 7, Color = "amber" };
        await store.AddAsync(med);
        var skill = new Skill { Name = "Guitar", Emoji = "🎸", Color = "orange", StartingMinutes = 60 };
        await store.AddAsync(skill);
        var milestone = new SkillMilestone { SkillId = skill.Id, Title = "Play a whole song", TargetDate = today.AddDays(20) };
        await store.AddAsync(milestone);
        return _seed145 = new Seeded145(bill, loan, goal, file, card, show, bucket, countdown, course, visit, med, skill, milestone);
    }

    private static async Task Calendar145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var seed = await Seed145Async(dir);
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        var all = CalendarFeed.Layers.Select(l => l.Key).ToHashSet();
        var items = await store.RunAsync(db => CalendarFeed.Collect(db, today.AddDays(-1), today.AddDays(40), all, "EUR"));
        string Layers(string title) => string.Join(",", items.Where(i => i.Title.Contains(title)).Select(i => i.Layer).Distinct());
        foreach (var (layer, title) in new[]
                 {
                     ("bills", "Power bill"), ("loans", "Car loan"), ("goals", "New bike"), ("expiry", "Passport scan"), ("expiry", "Debit card"), ("episodes", "Harbour Lights"),
                     ("bucket", "northern lights"), ("countdowns", "Concert"), ("courses", "Guitar basics"), ("health", "Yearly check-up"), ("skills", "Play a whole song")
                 })
            Check(log, Layers(title).Contains(layer), $"the calendar feed has “{title}” on the {layer} layer");
        var episode = items.FirstOrDefault(i => i.Layer == "episodes" && i.Start == today);
        Check(log, episode != null && episode.Detail.Contains("S01E02") && !episode.IsDone, $"today's episode: {episode?.Detail}");
        Check(log, items.Count(i => i.Layer == "loans" && !i.IsDone) >= 1 && items.First(i => i.Layer == "loans").Detail.Contains("Instalment"), "loan instalments are on it");
        var visit = items.FirstOrDefault(i => i.Layer == "health");
        Check(log, visit is { IsAllDay: false } && visit.End > visit.Start, "a visit with a time is a timed block");

        // The Calendar page.
        var cal = await PageAsync<CalendarViewModel>(vm, "Calendar", null, 1400);
        cal.ViewMode = "Agenda";
        cal.Anchor = today;
        await Until(() => cal.Agenda.SelectMany(g => g.Items).Any(o => o.Title.Contains("Car loan")));
        string AgendaText() => string.Join(" | ", cal.Agenda.SelectMany(g => g.Items).Select(o => o.Title));
        Check(log, cal.Layers.Any(l => l.Key == "tasks") && cal.Layers.Any(l => l.Key == "bills") && cal.HistoryLayers.Any(l => l.Key == "journal"),
            $"the side panel lists {cal.Layers.Count} layers from the tabs and {cal.HistoryLayers.Count} of history");
        Check(log, AgendaText().Contains("Power bill") && AgendaText().Contains("Harbour Lights") && AgendaText().Contains("Concert"), "the agenda shows the bill, the episode and the countdown");
        var bills = cal.Layers.First(l => l.Key == "bills");
        bills.IsVisible = false;
        await cal.ToggleLayerCommand.ExecuteAsync(bills);
        await Until(() => !AgendaText().Contains("Power bill"));
        Check(log, !AgendaText().Contains("Power bill") && AgendaText().Contains("Car loan"), "Bills off: the bill leaves, the loan stays");
        Check(log, Svc<SettingsService>().Current.CalendarLayers.Contains("-bills"), $"…and it's remembered ({Svc<SettingsService>().Current.CalendarLayers})");
        await cal.SoloLayerCommand.ExecuteAsync(cal.Layers.First(l => l.Key == "episodes"));
        await Until(() => !AgendaText().Contains("Car loan"));
        Check(log, AgendaText().Contains("Harbour Lights") && !AgendaText().Contains("Car loan") && !AgendaText().Contains("Concert"), "Show only this: just the episodes");
        await cal.ShowAllLayersCommand.ExecuteAsync(null);
        await Until(() => AgendaText().Contains("Power bill"));
        Check(log, AgendaText().Contains("Power bill") && AgendaText().Contains("Car loan"), "All: everything back");
        var chip = cal.Agenda.SelectMany(g => g.Items).First(o => o.Title.Contains("Car loan"));
        // 1.5.19: an instalment can be dragged — it moves the day the loan is paid each month (before, it couldn't)
        Check(log, chip.Kind == OccurrenceKind.Item && chip.IsDraggable && chip.Item?.Move is { Kind: "loan" } && chip.Glyph == Glyphs.Bank,
            "a loan instalment can be dragged (its payment day, since 1.5.19) and has the loan's icon");
        // On screen too, not only in the list: the agenda's days are laid out with their rows.
        System.Windows.Controls.ItemsControl? agendaList = null;
        await Until(() =>
        {
            window.UpdateLayout();
            agendaList = FindVisuals<System.Windows.Controls.ItemsControl>(window).FirstOrDefault(i => ReferenceEquals(i.ItemsSource, cal.Agenda) && i.IsVisible);
            return agendaList?.ItemContainerGenerator.ContainerFromIndex(0) is FrameworkElement { ActualHeight: > 20 };
        }, 40);
        var firstDay = agendaList?.ItemContainerGenerator.ContainerFromIndex(0) as FrameworkElement;
        Check(log, agendaList != null && agendaList.Items.Count == cal.Agenda.Count && firstDay is { ActualHeight: > 20 },
            $"the agenda is on screen: {agendaList?.Items.Count} days, the first {firstDay?.ActualHeight:0} px high");
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "calendar-agenda.png"));
        cal.ViewMode = "Month";
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "calendar-month.png"));
        cal.ViewMode = "Week";
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "calendar-week.png"));
        cal.ViewMode = "Month";
        // Opening an item goes to its tab.
        await cal.OpenCommand.ExecuteAsync(chip);
        await Until(() => vm.Shell!.CurrentPage is MoneyViewModel { Current.Key: "Loans" }, 80);
        Check(log, vm.Shell!.CurrentPage is MoneyViewModel m && m.Current?.Key == "Loans", "clicking the instalment opens Money → Loans");
        await Task.Delay(800);

        // History layers.
        var cal2 = await PageAsync<CalendarViewModel>(vm, "Calendar", null, 1200);
        var study = cal2.HistoryLayers.First(l => l.Key == "study");
        study.IsVisible = true;
        await cal2.ToggleLayerCommand.ExecuteAsync(study);
        cal2.ViewMode = "Agenda";
        cal2.Anchor = today.AddDays(-1);
        await Until(() => cal2.Agenda.SelectMany(g => g.Items).Any(o => o.Title.StartsWith("Studied")));
        var studied = cal2.Agenda.SelectMany(g => g.Items).FirstOrDefault(o => o.Title.StartsWith("Studied"));
        Check(log, studied is { IsHistory: true, IsStruck: false }, $"What you did → Studying: “{studied?.Title}” yesterday (history, not crossed out)");
        study.IsVisible = false;
        await cal2.ToggleLayerCommand.ExecuteAsync(study);
        cal2.Anchor = today;

        // Today and the dashboard.
        var day = await PageAsync<TodayViewModel>(vm, "Today", null, 1200);
        await Until(() => day.Agenda.Any(r => r.Title.Contains("Power bill")));
        Check(log, day.Agenda.Any(r => r.Title.Contains("Power bill") && r.Page == "Money") && day.Agenda.Any(r => r.Title.Contains("Harbour Lights")),
            $"Today's agenda: {string.Join(", ", day.Agenda.Select(r => r.Title))}");
        Capture(window, Path.Combine(dir, "today.png"));
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", null, 1500);
        var upNext = dash.Widgets.OfType<AgendaWidget>().FirstOrDefault();
        await Until(() => upNext?.Rows.Any(r => r.Title.Contains("Car loan")) == true, 60);
        Check(log, upNext != null && upNext.Rows.Any(r => r.Title.Contains("Car loan")), $"Up next on the dashboard: {string.Join(", ", upNext?.Rows.Select(r => r.Title) ?? [])}");
    }

    // ===== reminders =====

    private static async Task Reminders145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var seed = await Seed145Async(dir);
        var reminders = Svc<ReminderService>();
        var toasts = Svc<ToastService>();
        var settings = Svc<SettingsService>().Current;
        settings.RemindedKeys = [];
        settings.RemindedPayments = [];
        settings.EpisodesCheckedAt = DateTime.Now; // no refresh from TVmaze here
        settings.StudyReminder = false;
        reminders.Stop();
        toasts.Toasts.Clear();
        var seen = new List<ToastViewModel>();
        void Record(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null) seen.AddRange(e.NewItems.OfType<ToastViewModel>());
        }
        toasts.Toasts.CollectionChanged += Record;
        var check = typeof(ReminderService).GetMethod("CheckAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var slow = typeof(ReminderService).GetField("_slowCheckAt", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var checking = typeof(ReminderService).GetField("_checking", BindingFlags.NonPublic | BindingFlags.Instance)!;
        // A check the timer started just before Stop() may still be running — the call would then return at once and its
        // reminders arrive after the checks below. Wait for it, then check with the slow part due.
        async Task RunCheck()
        {
            await Until(() => !(bool)checking.GetValue(reminders)!, 100);
            slow.SetValue(reminders, DateTime.MinValue);
            await (Task)check.Invoke(reminders, null)!;
        }
        await RunCheck();
        await Task.Delay(300);
        string Titles() => string.Join(" | ", seen.Select(t => $"{t.Title}: {t.Message}"));
        log.AppendLine("  toasts: " + Titles());
        bool Has(string title, string text) => seen.Any(t => (t.Title ?? "").Contains(title) && t.Message.Contains(text));
        Check(log, Has("Power bill", "Bill of"), "the bill due today (as before)");
        Check(log, Has("Car loan", "Loan instalment"), "a loan instalment in two days");
        Check(log, Has("New bike", "still to put aside"), "a saving goal five days away with money still to save");
        Check(log, seed.File == null || Has("Passport scan", "Expires in 5 days"), "a file in the File vault that expires in five days");
        Check(log, Has("Debit card", "Expires in 20 days") && Has("Debit card", "City Bank"), "a vault card that expires within the month");
        Check(log, Has("Harbour Lights", "S01E02") && Has("Harbour Lights", "out today"), "a new episode of a show you're watching, out today");
        Check(log, Has("Vitamin D", "1 tablet"), "the medicine at its time");
        Check(log, Has("Vitamin D", "left — time to get more"), "and that it's running low (5 left, refill at 7)");
        // the visit is two hours away: after 10 pm, that's tomorrow
        Check(log, (Has("Yearly check-up", "Check-up today at") || Has("Yearly check-up", "Check-up tomorrow at")) && Has("Yearly check-up", "Dr. Smith"), "a visit, the chosen time before");
        var med = seen.FirstOrDefault(t => t.Title?.Contains("Vitamin D") == true && t.ActionText == "Taken");
        Check(log, med != null, "the medicine reminder has “Taken” on it");
        int before = seen.Count;
        // The same check again says nothing new.
        await RunCheck();
        Check(log, seen.Count == before, $"checking again repeats nothing ({before} → {seen.Count})");
        if (med != null)
        {
            med.ActCommand.Execute(null);
            var store = Svc<DataStore>();
            await Until(() => store.Run(db => db.MedicationDoses.Any(d => d.MedicationId == seed.Med.Id && d.TakenAt != null)));
            var (doses, stock) = store.Run(db => (db.MedicationDoses.Count(d => d.MedicationId == seed.Med.Id && d.TakenAt != null), db.Medications.First(m => m.Id == seed.Med.Id).Stock));
            Check(log, doses == 1 && stock == 4, $"“Taken” on the reminder logs the dose and counts the stock down ({doses} dose, {stock} left)");
        }
        // The study nudge: yesterday studied, nothing today, a 30-minute goal.
        settings.StudyReminder = true;
        settings.StudyGoalKind = "day";
        settings.StudyGoalMinutes = 30;
        settings.StudyReminderTime = DateTime.Now.AddMinutes(-5).ToString("HH:mm");
        await RunCheck();
        await Until(() => seen.Any(t => t.Title?.Contains("Learning") == true));
        Check(log, seen.Any(t => t.Title?.Contains("Learning") == true && t.Message.Contains("streak")), $"the evening study nudge: {seen.FirstOrDefault(t => t.Title?.Contains("Learning") == true)?.Message}");
        toasts.Toasts.CollectionChanged -= Record;
        settings.StudyReminder = false;
        settings.StudyGoalKind = "";
        Capture(window, Path.Combine(dir, "reminders.png"));
        toasts.Toasts.Clear();
        reminders.Start();
    }

    // ===== Health =====

    private static async Task Health145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var seed = await Seed145Async(dir);
        var dialogs = Svc<DialogService>();
        var store = Svc<DataStore>();
        var health = await PageAsync<HealthViewModel>(vm, "Health", null, 1200);
        Check(log, health.TodayDoses.Any(d => d.Title == "Vitamin D" && d.IsTaken), "the overview: today's Vitamin D shows as taken (from the reminder)");

        async Task Log(Func<Task> start, Action<HealthEntryDialogViewModel> fill)
        {
            int before = store.Run(db => db.HealthEntries.Count());
            _ = start();
            var d = await WaitDialog<HealthEntryDialogViewModel>(dialogs);
            if (d == null) { Check(log, false, "the log dialog opened"); return; }
            fill(d);
            d.SaveCommand.Execute(null);
            await Until(() => store.Run(db => db.HealthEntries.Count()) == before + 1);
        }
        await Log(() => health.LogWeightCommand.ExecuteAsync(null), d => { d.Value = "82.4"; d.Date = DateTime.Today.AddDays(-30); });
        await Log(() => health.LogWeightCommand.ExecuteAsync(null), d => { d.Value = "80.9"; });
        await Log(() => health.LogSleepCommand.ExecuteAsync(null), d => { d.Value = "7:30"; d.Quality = 4; });
        await Log(() => health.LogWorkoutCommand.ExecuteAsync(null), d => { d.Label = "Run"; d.Value = "45"; d.Value2 = "7.5"; d.Value3 = "420"; d.Effort = 3; });
        await Log(() => health.LogPressureCommand.ExecuteAsync(null), d => { d.Value = "124"; d.Value2 = "81"; d.Value3 = "64"; });
        await Until(() => health.WorkoutEntries.Count == 1);
        Check(log, health.WeightEntries.Count == 2 && health.WeightEntries[0].Summary.StartsWith("80.9"), $"two weights, the newest first ({health.WeightEntries.FirstOrDefault()?.Summary})");
        Check(log, health.SleepEntries.FirstOrDefault()?.Summary == "7 h 30 · good", $"sleep: {health.SleepEntries.FirstOrDefault()?.Summary}");
        Check(log, health.WorkoutEntries.FirstOrDefault()?.Summary == "45 min · 7.5 km · 420 kcal", $"workout: {health.WorkoutEntries.FirstOrDefault()?.Summary}");
        Check(log, health.VitalEntries.FirstOrDefault()?.Summary == "124 / 81 · 64 bpm", $"blood pressure: {health.VitalEntries.FirstOrDefault()?.Summary}");
        Check(log, health.Tiles[0].Value == "80.9 kg" && health.Tiles[0].Caption.Contains("1.5 kg in a month"), $"the weight tile: {health.Tiles[0].Value} · {health.Tiles[0].Caption}");
        Check(log, health.WeightPoints.Count == 90 && health.WeightPoints.Count(p => p.Value > 0) == 2, "the weight chart: 90 days, two readings");
        // Encrypted at rest: the numbers aren't in the database as plain text.
        var raw = store.Run(db =>
        {
            var conn = db.Database.GetDbConnection();
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT ValueText FROM HealthEntries LIMIT 1";
            return cmd.ExecuteScalar()?.ToString() ?? "";
        });
        Check(log, raw.Length > 0 && !raw.Contains("82.4") && !raw.Contains("80.9"), "the readings are encrypted in the database");

        // A medicine through its dialog.
        _ = health.NewMedicationCommand.ExecuteAsync(null);
        var md = await WaitDialog<MedicationDialogViewModel>(dialogs);
        if (md != null)
        {
            md.Name = "Ibuprofen";
            md.Dose = "200 mg";
            md.AsNeeded = true;
            md.StockText = "20";
            md.SaveCommand.Execute(null);
            await Until(() => health.AsNeeded.Any(m => m.Name == "Ibuprofen"));
        }
        var ibu = health.AsNeeded.FirstOrDefault(m => m.Name == "Ibuprofen");
        Check(log, ibu != null && ibu.ScheduleText == "When needed", "a medicine taken when needed");
        if (ibu != null)
        {
            await health.TakeAsNeededCommand.ExecuteAsync(ibu);
            int? Stock(int id) => store.Run(db => db.Medications.First(m => m.Id == id).Stock);
            await Until(() => Stock(ibu.Id) == 19);
            Check(log, Stock(ibu.Id) == 19, "“Took Ibuprofen” logs it and counts down to 19");
        }
        var vit = health.TodayDoses.FirstOrDefault(d => d.Title == "Vitamin D");
        if (vit != null)
        {
            await health.UndoDoseCommand.ExecuteAsync(vit);
            await Until(() => health.TodayDoses.FirstOrDefault(d => d.Title == "Vitamin D")?.IsOpen == true);
            Check(log, health.TodayDoses.First(d => d.Title == "Vitamin D").IsOpen && store.Run(db => db.Medications.First(m => m.Id == seed.Med.Id).Stock) == 5,
                "Undo: the dose is open again and the stock back to 5");
            await health.TakeDoseCommand.ExecuteAsync(health.TodayDoses.First(d => d.Title == "Vitamin D"));
            await Until(() => health.TodayDoses.FirstOrDefault(d => d.Title == "Vitamin D")?.IsTaken == true);
            Check(log, health.TodayDoses.First(d => d.Title == "Vitamin D").IsTaken, "Taken on the page");
        }
        health.Section = "Medication";
        await Task.Delay(300);
        Check(log, health.Medications.Any(r => r.Title == "Vitamin D" && r.Adherence.Contains("of") && r.IsLow), $"the medicine card: {health.Medications.FirstOrDefault(r => r.Title == "Vitamin D")?.Adherence}, low stock");
        Capture(window, Path.Combine(dir, "health-medicine.png"));

        // A visit through its dialog, then done with results.
        health.Section = "Visits";
        _ = health.NewVisitCommand.ExecuteAsync(null);
        var vd = await WaitDialog<VisitDialogViewModel>(dialogs);
        if (vd != null)
        {
            vd.Kind = VisitKind.Test;
            vd.Title = "Blood test";
            vd.Date = DateTime.Today.AddDays(3);
            vd.Time = TimeSpan.FromHours(8.5);
            vd.Doctor = "Dr. Smith";
            vd.SaveCommand.Execute(null);
            await Until(() => health.UpcomingVisits.Any(v => v.Title == "Blood test"));
        }
        var blood = health.UpcomingVisits.FirstOrDefault(v => v.Title == "Blood test");
        Check(log, blood != null && blood.HasTime && blood.Date.Hour == 8 && blood.Date.Minute == 30 && blood.RemindMinutes == 1440, "a test booked in three days at 8:30, reminded a day before");
        var checkup = health.UpcomingVisits.FirstOrDefault(v => v.Title == "Yearly check-up");
        if (checkup != null)
        {
            await health.MarkVisitDoneCommand.ExecuteAsync(checkup);
            await Until(() => health.PastVisits.Any(v => v.Title == "Yearly check-up"));
            Check(log, health.PastVisits.Any(v => v.Title == "Yearly check-up" && v.IsDone), "marked done, it moves to Earlier");
        }
        Capture(window, Path.Combine(dir, "health-visits.png"));
        foreach (var section in new[] { "Weight", "Sleep", "Workouts", "Vitals" })
        {
            health.Section = section;
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, $"health-{section.ToLowerInvariant()}.png"));
        }
        // Pounds.
        Svc<SettingsService>().Current.HealthImperial = true;
        health = await PageAsync<HealthViewModel>(vm, "Health", new HealthTarget("Overview"), 1000);
        Check(log, health.Tiles[0].Value.EndsWith("lb") && health.Tiles[0].Value.StartsWith("178.4"), $"in pounds: {health.Tiles[0].Value}");
        Svc<SettingsService>().Current.HealthImperial = false;
        health = await PageAsync<HealthViewModel>(vm, "Health", new HealthTarget("Overview"), 1000);
        Capture(window, Path.Combine(dir, "health-overview.png"));
        // A visit from the calendar opens in Health.
        await PageAsync<HealthViewModel>(vm, "Health", new HealthTarget("Visits", blood?.Id ?? 0), 600);
        var opened = await WaitDialog<VisitDialogViewModel>(dialogs);
        Check(log, opened?.Title == "Blood test", "opening a visit from the calendar shows it");
        opened?.Cancel();
    }

    // ===== Skills and Learning =====

    private static async Task Skills145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var seed = await Seed145Async(dir);
        var dialogs = Svc<DialogService>();
        var toasts = Svc<ToastService>();
        var store = Svc<DataStore>();
        var skills = await PageAsync<SkillsViewModel>(vm, "Skills", null, 1200);
        var guitar = skills.Tree.FirstOrDefault(n => n.Name == "Guitar");
        Check(log, guitar != null && guitar.TotalMinutes == 60 && guitar.Level == 1, $"Guitar starts with the hour you had before: {guitar?.HoursText}, level {guitar?.Level}");

        // A sub-skill through the dialog.
        skills.SelectCommand.Execute(guitar);
        _ = skills.NewSubSkillCommand.ExecuteAsync(guitar);
        var sd = await WaitDialog<SkillDialogViewModel>(dialogs);
        if (sd != null)
        {
            Check(log, sd.Parent == guitar!.Id && sd.Heading == "New sub-skill", "a sub-skill starts under the open skill");
            sd.Name = "Fingerstyle";
            sd.SaveCommand.Execute(null);
            await Until(() => skills.Tree.Any(n => n.Name == "Fingerstyle"));
        }
        var finger = skills.Tree.FirstOrDefault(n => n.Name == "Fingerstyle");
        Check(log, finger != null && finger.Depth == 1 && skills.Selected == finger, "Fingerstyle sits under Guitar and opens");

        // Practice: 90 minutes on the sub-skill lifts the parent to level 2 (60 + 90 + the course).
        toasts.Toasts.Clear();
        _ = skills.LogPracticeCommand.ExecuteAsync(null);
        var pd = await WaitDialog<SkillPracticeDialogViewModel>(dialogs);
        if (pd != null)
        {
            pd.Minutes = 90;
            pd.Note = "Travis picking";
            pd.SaveCommand.Execute(null);
            await Until(() => skills.Practice.Count == 1);
        }
        guitar = skills.Tree.First(n => n.Name == "Guitar");
        Check(log, skills.Practice.Count == 1 && skills.Selected?.TotalMinutes == 90, $"the practice is in Fingerstyle's log ({skills.Selected?.HoursText})");
        Check(log, guitar.TotalMinutes == 150 && guitar.Level == 1, $"Guitar adds up its sub-skill: {guitar.HoursText}");
        Check(log, toasts.Toasts.Any(t => t.Message.Contains("Logged 1 h 30")), "a toast says it was logged");

        // The course from Learning counts towards the skill.
        skills.SelectCommand.Execute(guitar);
        _ = skills.LinkCourseCommand.ExecuteAsync(null);
        var pick = await WaitDialog<PickDialogViewModel>(dialogs);
        var option = pick?.Options.FirstOrDefault(o => o.Title == "Guitar basics");
        Check(log, option != null, "Link a course lists Learning's courses");
        toasts.Toasts.Clear();
        if (option != null) pick!.Close(option);
        await Until(() => skills.Courses.Count == 1);
        guitar = skills.Tree.First(n => n.Name == "Guitar");
        Check(log, skills.Courses.Count == 1 && guitar.TotalMinutes == 270 && guitar.Level == 2, $"the course's 2 h count: Guitar {guitar.HoursText}, level {guitar.Level} ({guitar.LevelName})");
        Check(log, store.Run(db => db.Courses.First(c => c.Id == seed.Course.Id).SkillId) == guitar.Id, "the course remembers the skill");
        // Finished, the course counts at least its 6 hours.
        await store.RunAsync(db => db.Courses.Where(c => c.Id == seed.Course.Id).ExecuteUpdate(u => u.SetProperty(c => c.Status, CourseStatus.Done)));
        skills = await PageAsync<SkillsViewModel>(vm, "Skills", guitar.Id, 900);
        guitar = skills.Tree.First(n => n.Name == "Guitar");
        Check(log, guitar.TotalMinutes == 60 + 90 + 360 && guitar.Level == 2, $"once it's finished, the course counts its 6 hours: {guitar.HoursText}");

        // Milestones.
        skills.NewMilestone = "Learn three chords";
        skills.NewMilestoneDate = DateTime.Today.AddDays(9);
        await skills.AddMilestoneCommand.ExecuteAsync(null);
        Check(log, skills.Milestones.Count == 2 && skills.Milestones.Any(m => m.Title == "Learn three chords" && m.HasWhen), "a milestone with a date");
        var m1 = skills.Milestones.First(m => m.Title == "Learn three chords");
        m1.IsDone = true;
        await skills.ToggleMilestoneCommand.ExecuteAsync(m1);
        Check(log, store.Run(db => db.SkillMilestones.First(m => m.Id == m1.Id).DoneAt) != null, "ticked, it's reached (saved)");

        // The next step, typed on the page.
        skills.Selected!.Skill.NextStep = "Barre chords";
        await Task.Delay(1100);
        Check(log, store.Run(db => db.Skills.First(s => s.Id == guitar.Id).NextStep) == "Barre chords", "the next step is saved as you type");
        Check(log, skills.Practice.Count == 1 && skills.Practice[0].From == "Fingerstyle" && skills.Practice[0].Caption.EndsWith("· Fingerstyle"),
            $"Guitar lists its sub-skill's practice, marked with its name ({skills.Practice.FirstOrDefault()?.Caption})");

        // The practice timer.
        skills.StartTimerCommand.Execute(null);
        Check(log, skills.IsTimerRunning && skills.IsTimingSelected && Svc<SettingsService>().Current.SkillTimerSkill == guitar.Id, "Start practising: the timer runs (kept in settings)");
        await Task.Delay(1500);
        Capture(window, Path.Combine(dir, "skills-detail.png"));
        await skills.StopTimerCommand.ExecuteAsync(null);
        Check(log, !skills.IsTimerRunning && toasts.Toasts.Any(t => t.Message.Contains("Less than a minute")), "stopped under a minute: not logged");

        // Learning shows the skill; its course dialog offers the skills.
        var learning = await PageAsync<LearningViewModel>(vm, "Learning", seed.Course.Id, 1200);
        await Until(() => learning.SelectedSkillText.Length > 0);
        Check(log, learning.SelectedSkillText.Contains("Guitar"), $"the course says: {learning.SelectedSkillText}");
        _ = learning.EditCourseCommand.ExecuteAsync(null);
        var cd = await WaitDialog<CourseDialogViewModel>(dialogs);
        Check(log, cd != null && cd.HasSkills && cd.SkillChoice == guitar.Id && cd.SkillChoices.Any(c => c.Label.Trim() == "Fingerstyle"), "the course dialog: Counts towards a skill (Guitar, with Fingerstyle under it)");
        cd?.Cancel();

        // All skills.
        skills = await PageAsync<SkillsViewModel>(vm, "Skills", null, 900);
        skills.CloseCommand.Execute(null);
        await Task.Delay(400);
        Check(log, skills.Roots.Count == 1 && skills.Roots[0].Children.Count == 1, "the overview: one skill with one sub-skill");
        Capture(window, Path.Combine(dir, "skills-overview.png"));
        // Folding the tree.
        skills.ToggleExpandCommand.Execute(skills.Tree.First(n => n.Name == "Guitar"));
        Check(log, !skills.Tree.First(n => n.Name == "Fingerstyle").IsShown, "folding Guitar hides Fingerstyle in the tree");
        skills.ToggleExpandCommand.Execute(skills.Tree.First(n => n.Name == "Guitar"));
        // Deleting the parent moves the sub-skill up.
        var parent = skills.Tree.First(n => n.Name == "Guitar");
        _ = skills.DeleteSkillCommand.ExecuteAsync(parent);
        var confirm = await WaitDialog<ConfirmDialogViewModel>(dialogs);
        confirm?.Close(true);
        await Until(() => skills.Tree.All(n => n.Name != "Guitar"));
        Check(log, skills.Tree.Any(n => n.Name == "Fingerstyle" && n.Depth == 0) && store.Run(db => db.Courses.First(c => c.Id == seed.Course.Id).SkillId) == null,
            "deleting Guitar: Fingerstyle moves up a level, the course is unlinked");
    }

    // ===== the File vault: renaming on the card =====

    private static async Task Vault145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var seed = await Seed145Async(dir);
        if (seed.File == null) { Check(log, false, "the seeded file is there"); return; }
        var files = await PageAsync<FilesViewModel>(vm, "Files", seed.File.Id, 1200);
        if (!files.IsGrid) files.IsGrid = true;
        var file = files.Selected!;
        Check(log, file.IsSelectedCard, "the selected card knows it's selected");
        files.BeginRename(file);
        Check(log, file.IsRenaming && files.RenameText == "Passport scan.txt", $"click the name: a box with “{files.RenameText}”");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "vault-rename.png"));
        files.RenameText = "Passport";
        files.CommitRename();
        await files.FlushAsync();
        var store = Svc<DataStore>();
        Check(log, !file.IsRenaming && store.Run(db => db.VaultFiles.First(f => f.Id == file.Id).Name) == "Passport", "Enter keeps “Passport” as its own name (saved)");
        files.BeginRename(file);
        files.RenameText = "Something else";
        files.CancelRename();
        Check(log, file.Name == "Passport", "Esc leaves it as it was");
        files.BeginRename(file);
        files.RenameText = "Passport scan.txt";
        files.CommitRename();
        await files.FlushAsync();
        Check(log, store.Run(db => db.VaultFiles.First(f => f.Id == file.Id).Name) == "", "typing the file name itself clears the own name");
    }

    // ===== the study goal =====

    private static async Task StudyGoal145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var dialogs = Svc<DialogService>();
        var settings = Svc<SettingsService>().Current;
        var learning = await PageAsync<LearningViewModel>(vm, "Learning", null, 1000);
        learning.CloseCommand.Execute(null);
        Check(log, !learning.HasGoal && learning.GoalButtonText == "Set a goal", "no goal at first");
        _ = learning.EditGoalCommand.ExecuteAsync(null);
        var g = await WaitDialog<StudyGoalDialogViewModel>(dialogs);
        if (g != null)
        {
            g.IsDay = true;
            g.MinutesText = "30";
            g.IsWeek = true; // switching keeps the amount sensible: 30 min a day → 3.5 h a week
            Check(log, g.MinutesText == "3.5" || g.MinutesText == "3,5", $"switching to a week's goal turns 30 min a day into {g.MinutesText} h");
            g.MinutesText = "3";
            g.SaveCommand.Execute(null);
        }
        await Until(() => learning.HasGoal);
        Check(log, settings.StudyGoalKind == "week" && settings.StudyGoalMinutes == 180 && learning.HasGoal && learning.Goal.Text.Contains("of 3 h"), $"a 3-hour weekly goal: {learning.Goal.Text}");
        Capture(window, Path.Combine(dir, "learning-goal.png"));
        settings.StudyGoalKind = "";
    }

    // ===== Spin & Go: pay tables and goals =====

    private static async Task Spins145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>();
        var toasts = Svc<ToastService>();
        var dialogs = Svc<DialogService>();
        settings.Current.HiddenTabs = ""; // Gamble is off by default
        await Task.Delay(300);
        vm.Shell!.NavigateTo("Gamble", "Spins");
        await Task.Delay(1500);
        var page = vm.Shell.GetPage<GambleViewModel>("Gamble")!;
        page.Show("Spins");
        var spins = page.SpinAndGo;
        _ = spins.EditSettingsCommand.ExecuteAsync(null);
        var sd = await WaitDialog<SpinSettingsDialogViewModel>(dialogs);
        if (sd == null) { Check(log, false, "Goals & pay tables opens"); return; }
        sd.PerDay = "3";
        sd.StopLoss = "12";
        sd.BreakEvery = "2";
        var t = sd.Tables[0];
        t.Site = "PokerStars";
        t.Fee = "7";
        // a new row starts as PokerStars' 10× split (80 / 20); this test types a 100× one in
        Check(log, t.Splits[0].From == 10 && t.Splits[0].Second == "20", $"a new pay table starts from 10×: 80 / 20 ({t.Splits[0].FromText}: {t.Splits[0].First} / {t.Splits[0].Second} / {t.Splits[0].Third})");
        t.Splits[0].FromText = "100";
        t.Splits[0].Second = "12";
        t.Splits[0].Third = "8";
        Check(log, t.BreakEvenText.Contains("35.8") || t.BreakEvenText.Contains("35,8"), $"the dialog works the break-even out: {t.BreakEvenText}");
        t.Splits[0].First = "70";
        sd.SaveCommand.Execute(null);
        Check(log, sd.Error.Contains("90"), $"shares that don't add up are refused: {sd.Error}");
        t.Splits[0].First = "80";
        sd.SaveCommand.Execute(null);
        await Until(() => spins.Goals.Count > 0);
        var s = page.Service.Settings;
        Check(log, s.SpinGamesPerDay == 3 && s.SpinStopLoss == 12 && s.SpinBreakEvery == 2 && s.SpinPayTables.Count == 1 && s.SpinPayTables[0].Splits[0].Second == 12,
            "saved: 3 games a day, a 12 stop-loss, a break every 2 games, PokerStars 7% with 80 / 12 / 8 from 100×");
        Check(log, spins.Goals.Any(gl => gl.Label.StartsWith("Today 0 of 3")) && spins.RulesText.Contains("stop-loss"), $"the goals strip: {string.Join(", ", spins.Goals.Select(gl => gl.Label))} · {spins.RulesText}");

        await page.StartSpinsAsync();
        await Until(() => spins.Live != null);
        if (spins.Live == null) { Check(log, false, "a session starts"); return; }
        spins.Live.Venue = "PokerStars";
        var logger = spins.Logger!;
        logger.PickBuyInCommand.Execute(logger.BuyIns.First(c => c.Value == 5));
        logger.PickMultiplierCommand.Execute(logger.Multipliers.First(c => (double)c.Value == 100));
        await Task.Delay(300);
        Check(log, logger.PrizeHint.Contains("80 / 12 / 8") && logger.PrizeHint.Contains("2nd"), $"a 100× pool at PokerStars: {logger.PrizeHint}");
        Check(log, logger.Make(2)?.Prize == 60, $"2nd place fills its prize in: {logger.Make(2)?.Prize}");
        Capture(window, Path.Combine(dir, "spins-goals.png"));
        toasts.Toasts.Clear();
        async Task Play(int place)
        {
            int before = page.Data!.Games.Count;
            await logger.LogCommand.ExecuteAsync(logger.Places[place - 1]);
            await Until(() => page.Data!.Games.Count == before + 1);
        }
        logger.PickMultiplierCommand.Execute(logger.Multipliers.First(c => (double)c.Value == 2));
        await Play(3);
        await Play(2);
        await Until(() => toasts.Toasts.Any(x => x.Title?.Contains("break") == true));
        Check(log, toasts.Toasts.Any(x => x.Title?.Contains("break") == true), "after 2 games: time for a short break?");
        await Play(3);
        await Until(() => toasts.Toasts.Any(x => x.Title == "Stop-loss reached"));
        Check(log, toasts.Toasts.Any(x => x.Title == "Stop-loss reached" && x.ActionText == "End the session"), "3 losses of 5 (−15 against a 12 stop-loss): time to stop?, with End the session");
        await Until(() => spins.Goals.Any(gl => gl.IsReached));
        Check(log, spins.Goals.Any(gl => gl.IsReached && gl.Label.StartsWith("Today 3 of 3")), "the day's goal is reached on the strip");
        await page.EndSpinSessionAsync(spins.Live!.Current);
        settings.Current.HiddenTabs = "Gamble";
        toasts.Toasts.Clear();
    }

    // ===== Games: renaming and hiding the built-in columns =====

    private static async Task Games145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var dialogs = Svc<DialogService>();
        var store = Svc<DataStore>();
        await store.AddAsync(new Game { Title = "Old Quest", Status = GameStatus.Dropped });
        await store.AddAsync(new Game { Title = "Done Game", Status = GameStatus.Completed });
        var games = await PageAsync<GamesViewModel>(vm, "Games", null, 1200);
        games.IsBoardView = true;
        var completed = games.Columns.First(c => c.Status == GameStatus.Completed);
        _ = games.RenameColumnCommand.ExecuteAsync(completed);
        if (await WaitDialog<PromptDialogViewModel>(dialogs) is { } prompt) { prompt.Value = "Finished"; prompt.ConfirmCommand.Execute(null); }
        await Until(() => games.Columns.Any(c => c.Title == "Finished"));
        var finished = games.Columns.FirstOrDefault(c => c.Status == GameStatus.Completed);
        Check(log, finished?.Title == "Finished" && finished.IsRenamed && finished.Items.Any(g => g.Title == "Done Game"), "Completed renamed to Finished, its games still in it");
        Check(log, games.ColumnChoices.Any(c => c.Label == "Finished") && games.Games.First(g => g.Title == "Done Game").ColumnTitle == "Finished", "the new name shows in the details too");
        var dropped = games.Columns.First(c => c.Status == GameStatus.Dropped);
        games.HideColumnCommand.Execute(dropped);
        Check(log, games.Columns.All(c => c.Status != GameStatus.Dropped) && games.HasHiddenColumns && games.HiddenColumnsText == "1 hidden column", "Dropped is off the board (1 hidden column)");
        games.IsBoardView = false;
        games.LibraryFilter = "Dropped";
        await Task.Delay(200);
        Check(log, games.LibraryItems.Any(g => g.Title == "Old Quest"), "its games are still in the library under Dropped");
        games.LibraryFilter = "All";
        games.IsBoardView = true;
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "games-columns.png"));
        games.ShowColumnCommand.Execute("Dropped");
        games.ResetColumnNameCommand.Execute(games.Columns.First(c => c.Status == GameStatus.Completed));
        Check(log, games.Columns.Any(c => c.Status == GameStatus.Dropped) && games.Columns.First(c => c.Status == GameStatus.Completed).Title == "Completed",
            "shown again, and back to “Completed”");
        Check(log, Svc<SettingsService>().Current.GamesHiddenColumns == "" && Svc<SettingsService>().Current.GameColumnNames.Count == 0, "the settings are clean again");
    }

    // ===== Sheets: the find bar =====

    private static async Task Sheets145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var sheets = await PageAsync<SheetsViewModel>(vm, "Sheets", "new", 1400);
        var doc = sheets.Document;
        if (doc == null) { Check(log, false, "a new workbook opens"); return; }
        string[] rows = ["Fruit", "apple", "Pineapple", "pear", "Apple pie"];
        for (int i = 0; i < rows.Length; i++) doc.Commit(i, 0, rows[i]);
        doc.Select(0, 0);
        sheets.OnSearchShortcut();
        sheets.FindText = "apple";
        await Until(() => sheets.FindStatus.Contains("of"));
        Check(log, sheets.IsFindOpen && sheets.FindStatus == "1 of 3" && doc.ActiveRow == 1, $"Ctrl+F, “apple”: {sheets.FindStatus}, on row {doc.ActiveRow + 1}");
        sheets.FindNextCommand.Execute(null);
        Check(log, sheets.FindStatus == "2 of 3" && doc.ActiveRow == 2, "next: Pineapple");
        sheets.FindMatchCase = true;
        Check(log, sheets.FindStatus == "2 of 2" && doc.ActiveRow == 2, $"Aa (match case): two left (Apple pie isn't one), still on Pineapple: {sheets.FindStatus}");
        sheets.FindMatchCase = false;
        sheets.OpenFind(replace: true);
        sheets.ReplaceText = "plum";
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "sheets-find.png"));
        sheets.ReplaceAllCommand.Execute(null);
        Check(log, doc.RawAt(1, 0) == "plum" && doc.RawAt(2, 0) == "Pineplum" && doc.RawAt(4, 0) == "plum pie" && sheets.FindStatus == "No matches", "Replace all: plum, Pineplum, plum pie");
        doc.Undo();
        Check(log, doc.RawAt(1, 0) == "apple" && doc.RawAt(4, 0) == "Apple pie", "one undo brings them back");
        sheets.CloseFind();
        Check(log, !sheets.IsFindOpen, "Esc closes the find bar");
    }

    // ===== checklists: folding, dragging a group =====

    private static async Task Checklists145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var items = ChecklistTree.Parse("- Trip\n  - Tickets\n  - Hotel\n- Groceries\n  - Milk\n- Call mum");
        var note = new Note { Type = NoteType.Checklist, Title = "Fold test", Content = Note.SerializeItems(items), PlainText = "Trip" };
        await store.AddAsync(note);
        var notes = await PageAsync<NotesViewModel>(vm, "Notes", note.Id, 1400);
        var editor = notes.Editor;
        if (editor == null) { Check(log, false, "the checklist opens"); return; }
        var trip = editor.Items[0];
        Check(log, trip.HasChildren && editor.HasFoldable, "Trip has sub-items, so it can fold");
        editor.ToggleFoldCommand.Execute(trip);
        Check(log, trip.IsCollapsed && editor.Items[1].IsFolded && editor.Items[2].IsFolded && !editor.Items[3].IsFolded, "folded: Tickets and Hotel are out of sight");
        await Task.Delay(400);
        // The folded rows take no room: the next item moves up under Trip.
        var itemsList = FindVisuals<System.Windows.Controls.ItemsControl>(window).FirstOrDefault(i => i.Name == "ItemsList" && i.IsVisible);
        if (itemsList != null)
        {
            List<string> heights = [];
            List<double> tops = [];
            bool Settled()
            {
                // The rows glide to their new places (an animation), so read them until they've arrived.
                var rows = editor.Items.Select(i => itemsList.ItemContainerGenerator.ContainerFromItem(i) as FrameworkElement).ToList();
                heights = rows.Select(c => c == null ? "-" : $"{c.ActualHeight:0}").ToList();
                tops = rows.Select(c => c == null ? -1 : c.TranslatePoint(new Point(0, 0), itemsList).Y).ToList();
                return heights[1] == "0" && heights[2] == "0" && Math.Abs(tops[3] - (tops[0] + double.Parse(heights[0]))) < 2;
            }
            await Until(Settled, 60);
            log.AppendLine($"  row heights: {string.Join(",", heights)}");
            Check(log, Settled(), $"the folded rows take no room (Groceries right under Trip: {tops[0]:0} + {heights[0]} → {tops[3]:0})");
        }
        await Task.Delay(1200);
        Capture(window, Path.Combine(dir, "checklist-folded.png"));
        await editor.SaveAsync();
        var saved = store.Run(db => db.Notes.First(n => n.Id == note.Id).Content);
        Check(log, saved.Contains("\"IsCollapsed\":true"), "the fold is saved with the note");
        // Drag the folded Trip below Groceries: its sub-items follow.
        editor.Items.Move(0, 4); // as the list control does it: Trip lands after Milk
        editor.ReorderItemsCommand.Execute(new ReorderEventArgs { Item = trip, SourceList = editor.Items, TargetList = editor.Items, OldIndex = 0, NewIndex = 4 });
        var shape = string.Join(",", editor.Items.Select(i => new string('.', i.Indent) + i.Text));
        Check(log, shape == "Groceries,.Milk,Trip,.Tickets,.Hotel,Call mum", $"dragged, Trip takes its sub-items along: {shape}");
        editor.FoldAllCommand.Execute("unfold");
        Check(log, editor.Items.All(i => !i.IsCollapsed && !i.IsFolded), "Unfold all");
        // On a board: the card folds too, and saves into the note.
        editor.FoldAllCommand.Execute("fold");
        await editor.SaveAsync();
        var board = new Board { Name = "Fold board" };
        await store.AddAsync(board);
        await store.AddAsync(new StickyNote { BoardId = board.Id, Kind = StickyKind.Live, LiveKind = "note", LiveRef = $"note:{note.Id}", X = 80, Y = 80, Width = 280, Height = 260, Color = "white" });
        var bvm = await OpenBoardAsync(vm, board.Id);
        await Until(() => bvm.Stickies.Any(s => s.Live is LiveNoteData { Items.Count: > 0 }));
        var live = bvm.Stickies.Select(s => s.Live).OfType<LiveNoteData>().FirstOrDefault();
        log.AppendLine($"  board {bvm.SelectedBoard?.Id}/{board.Id}: {bvm.Stickies.Count} cards, live {string.Join(",", bvm.Stickies.Select(s => s.LiveKind + ":" + (s.Live?.GetType().Name ?? "-")))}; " +
                       $"items {string.Join(",", live?.Items.Select(i => $"{i.Text}{(i.IsCollapsed ? "+" : "")}{(i.IsFolded ? "~" : "")}") ?? [])}");
        Check(log, live != null && live.Items.Any(i => i.IsFolded) && live.Items.First(i => i.Text == "Groceries").IsCollapsed, "the board's card shows the note folded");
        if (live != null)
        {
            var g = live.Items.First(i => i.Text == "Groceries");
            await bvm.ToggleLiveFoldCommand.ExecuteAsync(g);
            Check(log, !g.IsCollapsed && !live.Items.First(i => i.Text == "Milk").IsFolded, "unfolding on the card shows Milk");
            Check(log, store.Run(db => db.Notes.First(n => n.Id == note.Id).Content).Contains("\"Text\":\"Groceries\""), "…and it's saved into the note");
            await Task.Delay(400);
            Capture(window, Path.Combine(dir, "board-checklist-fold.png"));
        }
    }

    /// <summary>Opens a board made by the test (the page may have loaded its list of boards before).</summary>
    private static async Task<BoardViewModel> OpenBoardAsync(MainWindowViewModel vm, int boardId)
    {
        var bvm = await PageAsync<BoardViewModel>(vm, "Board", boardId, 1200);
        if (bvm.SelectedBoard?.Id != boardId)
        {
            await (Task)typeof(BoardViewModel).GetMethod("LoadAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(bvm, null)!;
            if (bvm.Boards.FirstOrDefault(b => b.Id == boardId) is { } b) bvm.SelectedBoard = b;
            await Task.Delay(1200);
        }
        return bvm;
    }

    // ===== the board: line up, space evenly =====

    private static async Task Board145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var board = new Board { Name = "Align board" };
        await store.AddAsync(board);
        var notes = new[] { (60.0, 90.0, 200.0, 150.0), (340.0, 60.0, 180.0, 120.0), (720.0, 140.0, 220.0, 160.0), (520.0, 300.0, 160.0, 120.0) }
            .Select((p, i) => new StickyNote { BoardId = board.Id, X = p.Item1, Y = p.Item2, Width = p.Item3, Height = p.Item4, Color = "yellow" }).ToList();
        await store.AddRangeAsync(notes);
        var bvm = await OpenBoardAsync(vm, board.Id);
        await Until(() => bvm.Stickies.Count == 4);
        bvm.SelectAll();
        Check(log, bvm.CanAlign && bvm.CanDistribute, "4 selected: line up and space evenly are on");
        bvm.AlignSelectedCommand.Execute("top");
        await Task.Delay(500);
        Check(log, bvm.Stickies.All(s => s.Y == 60), $"Tops: all at y 60 ({string.Join(",", bvm.Stickies.Select(s => s.Y))})");
        bvm.DistributeSelectedCommand.Execute("h");
        await Task.Delay(500);
        var ordered = bvm.Stickies.OrderBy(s => s.X).ToList();
        var gaps = ordered.Zip(ordered.Skip(1)).Select(p => Math.Round(p.Second.X - (p.First.X + p.First.Width))).Distinct().ToList();
        Check(log, gaps.Count == 1 && ordered[0].X == 60 && Math.Abs(ordered[^1].X + ordered[^1].Width - 940) < 1, $"spaced evenly side by side: one gap ({string.Join(",", gaps)}), the outer two stay");
        bvm.AlignSelectedCommand.Execute("left");
        await Task.Delay(500);
        Check(log, bvm.Stickies.All(s => s.X == 60), "Left edges: all at x 60");
        bvm.DistributeSelectedCommand.Execute("v");
        await Task.Delay(500);
        var down = bvm.Stickies.OrderBy(s => s.Y).ToList();
        var vgaps = down.Zip(down.Skip(1)).Select(p => Math.Round(p.Second.Y - (p.First.Y + p.First.Height))).Distinct().ToList();
        Check(log, vgaps.Count == 1 && vgaps[0] >= 16, $"one under another, with even gaps ({string.Join(",", vgaps)} px — overlapping notes get 16)");
        await bvm.FlushAsync();
        Check(log, store.Run(db => db.Stickies.Where(s => s.BoardId == board.Id).All(s => s.X == 60)), "the new places are saved");
        await Task.Delay(700); // the notes glide to their places
        Capture(window, Path.Combine(dir, "board-align.png"));
        var undo = Svc<ToastService>().Toasts.LastOrDefault(t => t.ActionText == "Undo");
        undo?.ActCommand.Execute(null);
        Check(log, undo != null && bvm.Stickies.Select(s => s.Y).Distinct().Count() == 1, "Undo puts them back where they were before the last step");
    }

    // ===== the sidebar: dragging tabs, a group's icon and colour =====

    private static async Task Sidebar145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        var dialogs = Svc<DialogService>();
        var settings = Svc<SettingsService>().Current;
        settings.SidebarGroups = "";
        settings.TabOrder = "";
        await Task.Delay(300);
        var mail = shell.FindNav("Mail")!;
        var notes = shell.FindNav("Notes")!;
        // A tab dropped on the upper half of another tab: that group, just above it.
        shell.DropOnTabCommand.Execute(new DropEventArgs { Data = shell.FindNav("Health")!, Target = notes, Position = new Point(20, 6) });
        var order = shell.NavItems.Select(n => n.Key).ToList();
        Check(log, shell.FindNav("Health")!.Section == "Organize" && order.IndexOf("Health") == order.IndexOf("Notes") - 1, "Health dropped on Notes: in Organize, just above Notes");
        // On a group's name: the end of that group.
        var keep = shell.NavRows.OfType<NavSection>().First(h => h.Title == "Keep");
        shell.DropOnGroupCommand.Execute(new DropEventArgs { Data = mail, Target = keep, Position = new Point(10, 10) });
        var keepTabs = shell.NavItems.Where(n => n.Section == "Keep").Select(n => n.Key).ToList();
        Check(log, keepTabs.LastOrDefault() == "Mail", $"Mail dropped on Keep: at its end ({string.Join(",", keepTabs)})");
        // A real drag with the mouse (in Satchel's own input, not the screen's): Skills onto the Create header.
        var list = FindVisuals<System.Windows.Controls.ItemsControl>(window).First(i => i.Name == "NavList");
        FrameworkElement? Row(object item) => list.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement;
        var skillsRow = Row(shell.FindNav("Skills")!);
        var create = shell.NavRows.OfType<NavSection>().First(h => h.Title == "Create");
        var createRow = Row(create);
        if (skillsRow != null && createRow != null)
        {
            skillsRow.BringIntoView();
            await Task.Delay(200);
            Point Center(FrameworkElement e) => e.TranslatePoint(new Point(e.ActualWidth / 2, e.ActualHeight / 2), window);
            log.AppendLine("  " + SimMouse.Prepare(window));
            var trace = new StringBuilder();
            DnD.Trace = t => { if (!t.StartsWith("move")) trace.AppendLine("    dnd: " + t); };
            log.AppendLine($"  drag from {Center(skillsRow)} to {Center(createRow)}");
            await SimMouse.DragAsync(window, () => Center(skillsRow), () => Center(Row(create) ?? createRow));
            DnD.Trace = null;
            var lines = trace.ToString().Split('\n');
            log.AppendLine(string.Join("\n", lines.Take(4).Concat(lines.TakeLast(5))));
            await Until(() => shell.FindNav("Skills")!.Section == "Create");
            Check(log, shell.FindNav("Skills")!.Section == "Create", "a mouse drag of Skills onto “Create” moves it there");
        }
        else Check(log, false, "the sidebar rows are on screen");
        // A group's icon and colour.
        _ = shell.EditGroupLookCommand.ExecuteAsync(shell.NavRows.OfType<NavSection>().First(h => h.Title == "Keep"));
        var look = await WaitDialog<CategoryDialogViewModel>(dialogs);
        if (look != null)
        {
            look.Icon = Glyphs.Shield;
            look.Color = "teal";
            look.Name = "Safe";
            look.SaveCommand.Execute(null);
        }
        await Until(() => shell.NavRows.OfType<NavSection>().Any(h => h.Title == "Safe"));
        var safe = shell.NavRows.OfType<NavSection>().FirstOrDefault(h => h.Title == "Safe");
        Check(log, safe is { HasIcon: true, Color: "teal" } && shell.FindNav("Vault")!.Section == "Safe" && shell.FindNav("Mail")!.Section == "Safe",
            "Keep renamed to Safe with a shield and teal; its tabs went along");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "sidebar-looks.png"));
        shell.ResetGroups();
        settings.TabOrder = "";
    }

    // ===== Watching: new episode lists =====

    private static async Task Watching145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var seed = await Seed145Async(dir);
        var store = Svc<DataStore>();
        var watching = await PageAsync<WatchingViewModel>(vm, "Watching", seed.Show.Id, 1200);
        var show = watching.All.First(w => w.Id == seed.Show.Id);
        Check(log, watching.EpisodeAlerts, "new-episode alerts are on by default");
        // The daily refresh wrote a longer list (as TVmaze would): the page takes it, keeping what was watched.
        var fresh = WatchItem.ParseEpisodes(show.EpisodesJson);
        fresh.Add(new Episode { Season = 1, Number = 4, Title = "The Fourth", Airdate = DateTime.Today.AddDays(14).ToString("yyyy-MM-dd") });
        var json = JsonSerializer.Serialize(fresh);
        await store.RunAsync(db => db.WatchItems.Where(w => w.Id == seed.Show.Id).ExecuteUpdate(u => u.SetProperty(w => w.EpisodesJson, json)));
        Check(log, store.Run(db => WatchItem.ParseEpisodes(db.WatchItems.First(w => w.Id == seed.Show.Id).EpisodesJson).Count) == 4, "the episodes column (encrypted) is written on its own");
        var episodes = Svc<EpisodeService>();
        var field = typeof(EpisodeService).GetField("ShowsUpdated", BindingFlags.NonPublic | BindingFlags.Instance);
        (field?.GetValue(episodes) as Action<IReadOnlyList<int>>)?.Invoke([seed.Show.Id]);
        await Until(() => watching.All.First(w => w.Id == seed.Show.Id).EpisodeCount == 4);
        show = watching.All.First(w => w.Id == seed.Show.Id);
        Check(log, show.EpisodeCount == 4 && show.Episodes[0].Watched, "the page takes the new list; the first episode is still watched");
        watching.EpisodeAlerts = false;
        Check(log, !Svc<SettingsService>().Current.EpisodeAlerts, "the switch in the show's menu turns alerts off");
        watching.EpisodeAlerts = true;
    }

    // ===== search, the dashboard, Insights, the diary =====

    private static async Task Integration145Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var index = await Svc<SearchService>().BuildIndexAsync();
        var results = SearchService.Filter(index, "vitamin");
        Check(log, results.Any(r => r.Kind == "Medicine" && r.Parameter is HealthTarget { Section: "Medication" }), "search finds the medicine");
        results = SearchService.Filter(index, "blood test");
        Check(log, results.Any(r => r.Kind == "Doctor visit"), "…a doctor visit");
        results = SearchService.Filter(index, "fingerstyle");
        Check(log, results.Any(r => r.Kind == "Skill" && r.Page == "Skills"), "…and a skill");

        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", null, 1500);
        foreach (var key in new[] { "expiring", "health", "skills" })
            if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == key) is { } w) dash.ShowWidgetCommand.Execute(w);
        await dash.RefreshAsync();
        var expiring = dash.Widgets.OfType<ExpiringWidget>().FirstOrDefault();
        var healthW = dash.Widgets.OfType<HealthWidget>().FirstOrDefault();
        var skillsW = dash.Widgets.OfType<SkillsWidget>().FirstOrDefault();
        Check(log, expiring != null && expiring.Items.Any(i => i.Title.Contains("Debit card")), $"the Expiring widget: {string.Join(", ", expiring?.Items.Select(i => $"{i.Title} {i.WhenText}") ?? [])}");
        Check(log, healthW != null && healthW.WeightText == "80.9 kg" && healthW.SleepText.StartsWith("7 h 30"), $"the Health widget: {healthW?.WeightText} · {healthW?.SleepText} · {healthW?.ExerciseText}");
        Check(log, skillsW != null && skillsW.Items.Count > 0 && skillsW.WeekText.Contains("practised this week"), $"the Skills widget: {string.Join(", ", skillsW?.Items.Select(i => $"{i.Name} Lv {i.Level}") ?? [])} · {skillsW?.WeekText}");
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "dashboard-widgets.png"));

        var insights = await PageAsync<InsightsViewModel>(vm, "Insights", null, 1500);
        Check(log, insights.HasWeight && insights.HasSleep && insights.HasExercise && insights.HasPractice, "Insights has weight, sleep, exercise and practice charts");
        Check(log, insights.WeightText.Contains("80.9"), $"weight: {insights.WeightText}");
        Capture(window, Path.Combine(dir, "insights.png"));

        var diary = Svc<DataStore>().Run(db => Diary.Build(db, DateTime.Today));
        Check(log, diary.Any(e => e.Text.StartsWith("Run:")) && diary.Any(e => e.Text.StartsWith("Weighed")), $"the auto-diary has the run and the weigh-in ({diary.Count} lines)");
        var palette = Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, vm.Shell!, vm);
        palette.Query = "medicine";
        await Task.Delay(500);
        Check(log, palette.Results.Any(r => r.Title == "New medicine"), "the command palette knows New medicine");
    }
}
#endif
