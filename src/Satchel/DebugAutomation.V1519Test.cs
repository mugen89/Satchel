#if DEBUG
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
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
/// Version 1.5.19 checks: <c>--debug-v1519-test &lt;dir&gt;</c> (<c>--debug-v1519-only Dates,Countries,Manager,Calendar,Moves,Drag,Following,Look</c>):
/// holidays — the dates (Easter, weekdays of a month, days off moved off the weekend), the countries, the manager, the calendars and
/// the Today page; dates from other tabs moved on the calendar (each kind, with Undo); GitHub → Following's groups, tags and notes.
/// Made-up names; nothing goes online and no link opens. <c>--debug-v1519-before &lt;dir&gt;</c> then <c>--debug-v1519-upgrade
/// &lt;dir&gt;</c> (the same folder): a database and a list of followed projects from 1.5.18.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly List<string> _links1519 = [];

    private static async Task V1519TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        Calm1517();
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        await Task.Delay(700);
        await Svc<DataStore>().WaitIdleAsync();
        UiCommands.LinkCatcher = url => _links1519.Add(url);
        // GitHub never answers for real (online features are off as well)
        GitHubService.FakeApi = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        // 2.0.0's "Is it alive?" has its own tests
        GitHubService.HealthReads = false;
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Dates", () => { Dates1519(log); return Task.CompletedTask; }),
                         ("Countries", () => { Countries1519(log); return Task.CompletedTask; }),
                         ("Manager", () => Manager1519Async(vm, log)),
                         ("Calendar", () => Calendar1519Async(window, vm, log)),
                         ("Moves", () => Moves1519Async(vm, log)),
                         ("Drag", () => Drag1519Async(window, vm, log)),
                         ("Following", () => Following1519Async(vm, log)),
                         ("Look", () => Look1519Async(window, vm, dir, log)),
                     })
            {
                if (Arg1517("--debug-v1519-only") is { } only && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
                await Task.Delay(300);
                File.WriteAllText(Path.Combine(dir, "v1519.txt"), log.ToString());
            }
            Check(log, _links1519.Count == 0, $"no link was opened{(_links1519.Count > 0 ? ": " + string.Join(", ", _links1519) : "")}");
        }
        finally
        {
            UiCommands.LinkCatcher = null;
            GitHubService.FakeApi = null;
            GitHubService.HealthReads = true;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1519.txt"), log.ToString());
    }

    private static string D1519(DateTime? d) => d is not { } v ? "none" : v.TimeOfDay == TimeSpan.Zero
        ? v.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        : v.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static List<CalendarHoliday> DbHolidays1519() =>
        Svc<DataStore>().Run(db => db.Holidays.IgnoreQueryFilters().OrderBy(h => h.SortOrder).ThenBy(h => h.Id).ToList());

    private static CalendarHoliday Harbour1519() => new() { Name = "Harbour Day", Rule = HolidayRule.Fixed, Month = 6, Day = 12, IsDayOff = false, Color = "sky" };

    /// <summary>Harbour Day and Bulgaria's holidays, as the manager leaves them (for a part run alone).</summary>
    private static async Task<HolidayService> Holidays1519Async()
    {
        var holidays = Svc<HolidayService>();
        if (!holidays.IsLoaded) await holidays.LoadAsync();
        if (holidays.All.Count(h => h.Country == "BG") == 15 && holidays.All.Any(h => h.Name == "Harbour Day")) return holidays;
        var list = HolidayCalendar.CountryOf("BG")!.Holidays();
        list.Insert(0, Harbour1519());
        await holidays.SaveAsync(list);
        return holidays;
    }

    private static async Task<CalendarViewModel> CalendarPage1519Async(MainWindowViewModel vm, bool fresh = false)
    {
        if (fresh)
        {
            vm.Shell!.NavigateTo("Dashboard");
            await Task.Delay(300);
            await vm.Shell.ForgetPageAsync("Calendar");
        }
        vm.Shell!.NavigateTo("Calendar");
        await Until(() => vm.Shell.GetPage<CalendarViewModel>("Calendar") is { } p && p.Days.Count == 42);
        await Task.Delay(500);
        return vm.Shell.GetPage<CalendarViewModel>("Calendar")!;
    }

    // ===== the dates =====

    private static void Dates1519(StringBuilder log)
    {
        void Is(string what, DateTime? got, string want) => Check(log, D1519(got) == want, $"{what}: {D1519(got)}{(D1519(got) == want ? "" : " — wanted " + want)}");
        Is("Easter 2024", HolidayCalendar.WesternEaster(2024), "2024-03-31");
        Is("Easter 2025", HolidayCalendar.WesternEaster(2025), "2025-04-20");
        Is("Easter 2026", HolidayCalendar.WesternEaster(2026), "2026-04-05");
        Is("Easter 2027", HolidayCalendar.WesternEaster(2027), "2027-03-28");
        Is("Easter 2038 (as late as it gets)", HolidayCalendar.WesternEaster(2038), "2038-04-25");
        Is("Easter 2285 (as early as it gets)", HolidayCalendar.WesternEaster(2285), "2285-03-22");
        Is("Orthodox Easter 2021", HolidayCalendar.OrthodoxEaster(2021), "2021-05-02");
        Is("Orthodox Easter 2022", HolidayCalendar.OrthodoxEaster(2022), "2022-04-24");
        Is("Orthodox Easter 2024", HolidayCalendar.OrthodoxEaster(2024), "2024-05-05");
        Is("Orthodox Easter 2025 (the same Sunday as Easter)", HolidayCalendar.OrthodoxEaster(2025), "2025-04-20");
        Is("Orthodox Easter 2026", HolidayCalendar.OrthodoxEaster(2026), "2026-04-12");
        Is("Orthodox Easter 2027", HolidayCalendar.OrthodoxEaster(2027), "2027-05-02");
        var odd = Enumerable.Range(1900, 200).Where(y =>
        {
            var w = HolidayCalendar.WesternEaster(y);
            var o = HolidayCalendar.OrthodoxEaster(y);
            return w.DayOfWeek != DayOfWeek.Sunday || o.DayOfWeek != DayOfWeek.Sunday || w < new DateTime(y, 3, 22) || w > new DateTime(y, 4, 25)
                   || o < new DateTime(y, 4, 4) || o > new DateTime(y, 5, 8) || o < w;
        }).ToList();
        Check(log, odd.Count == 0, $"1900–2099: both Easters on a Sunday, in their weeks, the Orthodox one never first{(odd.Count > 0 ? " — not in " + string.Join(", ", odd.Take(8)) : "")}");

        Is("the last Monday of May 2026", HolidayCalendar.NthWeekday(2026, 5, DayOfWeek.Monday, -1), "2026-05-25");
        Is("the fourth Thursday of November 2026", HolidayCalendar.NthWeekday(2026, 11, DayOfWeek.Thursday, 4), "2026-11-26");
        Is("the first Monday of September 2026", HolidayCalendar.NthWeekday(2026, 9, DayOfWeek.Monday, 1), "2026-09-07");
        Is("the third Monday of January 2027", HolidayCalendar.NthWeekday(2027, 1, DayOfWeek.Monday, 3), "2027-01-18");
        Is("a fifth Monday in February 2026", HolidayCalendar.NthWeekday(2026, 2, DayOfWeek.Monday, 5), "none");
        Is("29 February, every year — in 2026", HolidayCalendar.DateIn(new CalendarHoliday { Rule = HolidayRule.Fixed, Month = 2, Day = 29 }, 2026), "2026-02-28");
        Is("29 February, every year — in 2028", HolidayCalendar.DateIn(new CalendarHoliday { Rule = HolidayRule.Fixed, Month = 2, Day = 29 }, 2028), "2028-02-29");
        var once = new CalendarHoliday { Rule = HolidayRule.Once, Year = 2027, Month = 3, Day = 15 };
        Is("once, in its year", HolidayCalendar.DateIn(once, 2027), "2027-03-15");
        Is("once, not in another", HolidayCalendar.DateIn(once, 2026), "none");
        Is("a day after a weekday (the Friday after Thanksgiving 2026)",
            HolidayCalendar.DateIn(new CalendarHoliday { Rule = HolidayRule.Weekday, Nth = 4, Weekday = DayOfWeek.Thursday, Month = 11, Offset = 1 }, 2026), "2026-11-27");

        // days off on a weekend: the next working day (Bulgaria, the UK) or the nearest weekday (the US)
        string Moved(string code, DateTime from, DateTime to) => string.Join(", ",
            HolidayCalendar.Between(HolidayCalendar.CountryOf(code)!.Holidays(), from, to).Where(d => d.IsMoved)
                .Select(d => $"{d.Date.ToString("MM-dd", CultureInfo.InvariantCulture)} {d.Name}"));
        void Moves(string what, string code, int year, string want, int months = 12)
        {
            var got = Moved(code, new DateTime(year, 1, 1), new DateTime(year, 1, 1).AddMonths(months));
            Check(log, got == want, $"{what}: {got}{(got == want ? "" : " — wanted " + want)}");
        }
        Moves("Bulgaria 2021 (Labour Day on Holy Saturday; Christmas on a weekend)", "BG", 2021,
            "05-04 Labour Day, 12-27 Christmas Day, 12-28 Second Day of Christmas");
        Moves("Bulgaria 2022", "BG", 2022, "01-03 New Year's Day, 05-02 Labour Day, 12-27 Christmas Eve, 12-28 Christmas Day");
        Moves("Bulgaria 2026", "BG", 2026, "05-25 Culture and Literacy Day, 09-07 Unification Day, 12-28 Second Day of Christmas");
        Moves("the UK 2021", "GB", 2021, "12-27 Christmas Day, 12-28 Boxing Day");
        Moves("the UK 2022 (Boxing Day a Monday: Christmas's day off is Tuesday)", "GB", 2022, "01-03 New Year's Day, 12-27 Christmas Day");
        Moves("the US 2026", "US", 2026, "07-03 Independence Day");
        Moves("the US 2027 (and New Year 2028 on the Friday before)", "US", 2027, "06-18 Juneteenth, 07-05 Independence Day, 12-24 Christmas Day, 12-31 New Year's Day");
        var bg = HolidayCalendar.CountryOf("BG")!.Holidays();
        Check(log, HolidayCalendar.Between(bg, new DateTime(2021, 5, 1), new DateTime(2021, 5, 3)).Count(d => d.IsMoved) == 0
                   && HolidayCalendar.Between(bg, new DateTime(2021, 4, 1), new DateTime(2021, 6, 1)).Count(d => d.IsMoved) == 1,
            "Easter's days don't move (Holy Saturday and Easter Sunday 2021)");

        // two on a day; one that isn't a day off; one turned off
        var marks = HolidayCalendar.ByDay(bg, new DateTime(2024, 5, 1), new DateTime(2024, 5, 8));
        var may6 = marks.GetValueOrDefault(new DateTime(2024, 5, 6));
        // 1 May (Labour Day), 3–6 May (Good Friday to Easter Monday, which is St George's Day too)
        Check(log, may6 is { IsDayOff: true, Color: "red" } && may6.Name == "Easter Monday · St George's Day" && marks.Count == 5,
            $"6 May 2024, two at once: {may6?.Name} ({marks.Count} days with one, 1–7 May)");
        var nov1 = HolidayCalendar.ByDay(bg, new DateTime(2026, 11, 1), new DateTime(2026, 11, 3));
        Check(log, nov1.Count == 1 && nov1.Values.First() is { IsDayOff: false, Color: "amber", Name: "National Awakening Day" },
            "National Awakening Day: named, not a day off, not moved off its Sunday");
        bg.First(h => h.Name == "Christmas Eve").IsEnabled = false;
        var dec = HolidayCalendar.Between(bg, new DateTime(2026, 12, 1), new DateTime(2027, 1, 1));
        Check(log, dec.All(d => d.Name != "Christmas Eve") && dec.Count == 3, $"one turned off isn't there ({string.Join(", ", dec.Select(d => d.Label))})");
        bg.First(h => h.Name == "Christmas Eve").IsEnabled = true;

        // what the manager says about one
        var christmas = bg.First(h => h.Name == "Christmas Day");
        var next = HolidayCalendar.NextText(christmas, new DateTime(2026, 12, 3), 3, bg);
        var want = $"{HolidayCalendar.DayYear(new DateTime(2026, 12, 25))} · {HolidayCalendar.DayYear(new DateTime(2027, 12, 25))} (day off {HolidayCalendar.DayText(new DateTime(2027, 12, 27))}) · {HolidayCalendar.DayYear(new DateTime(2028, 12, 25))}";
        Check(log, next == want, $"Christmas's next three: {next}");
        Check(log, HolidayCalendar.NextDate(christmas, new DateTime(2026, 12, 25)) == new DateTime(2026, 12, 25)
                   && HolidayCalendar.NextDate(christmas, new DateTime(2026, 12, 26)) == new DateTime(2027, 12, 25)
                   && HolidayCalendar.NextDate(once, new DateTime(2027, 3, 16)) == null, "the next time: today counts; once is once");
        var rule = HolidayCalendar.RuleText(new CalendarHoliday { Rule = HolidayRule.Weekday, Nth = -1, Weekday = DayOfWeek.Monday, Month = 5 });
        Check(log, rule == $"The last {HolidayCalendar.WeekdayName(DayOfWeek.Monday)} of {HolidayCalendar.MonthName(5)}", $"in words: {rule}");
        Check(log, HolidayCalendar.RuleText(bg.First(h => h.Name == "Good Friday")) == "Good Friday (Orthodox)"
                   && HolidayCalendar.RuleText(new CalendarHoliday { Rule = HolidayRule.Easter, Offset = 5 }) == "5 days after Easter"
                   && HolidayCalendar.RuleText(new CalendarHoliday { Rule = HolidayRule.Fixed, Month = 8, Day = 1, Days = 3 }) == $"1 {HolidayCalendar.MonthName(8)} · 3 days",
            "Good Friday (Orthodox) · 5 days after Easter · 1 August · 3 days");
        var three = HolidayCalendar.Between([new CalendarHoliday { Name = "Fair", Rule = HolidayRule.Fixed, Month = 8, Day = 1, Days = 3, IsDayOff = false }],
            new DateTime(2026, 7, 30), new DateTime(2026, 8, 6));
        Check(log, string.Join(",", three.Select(d => d.Date.Day)) == "1,2,3", "three days long: 1, 2 and 3 August");
    }

    private static void Countries1519(StringBuilder log)
    {
        var counts = string.Join(", ", HolidayCalendar.Countries.Select(c => $"{c.Code} {c.Holidays().Count}"));
        Check(log, counts == "BG 15, DE 9, GB 8, US 11, FR 11, IT 12", $"six countries: {counts}");
        var odd = new List<string>();
        foreach (var c in HolidayCalendar.Countries)
        {
            var list = c.Holidays();
            if (!list.All(h => h.Country == c.Code && h.Id == 0 && h.IsEnabled && h.Name.Length > 0)) odd.Add(c.Code + ": fields");
            if (!list.Select(h => h.SortOrder).SequenceEqual(Enumerable.Range(0, list.Count).Select(i => (double)i))) odd.Add(c.Code + ": order");
            if (list.Any(h => Enumerable.Range(2026, 10).Any(y => HolidayCalendar.DateIn(h, y) == null))) odd.Add(c.Code + ": a year without one");
            if (list.Select(h => h.Name).Distinct().Count() != list.Count) odd.Add(c.Code + ": a name twice");
        }
        Check(log, odd.Count == 0 && !ReferenceEquals(HolidayCalendar.Countries[0].Holidays()[0], HolidayCalendar.Countries[0].Holidays()[0]),
            $"each list: its country, in order, a date every year, fresh copies{(odd.Count > 0 ? " — " + string.Join("; ", odd) : "")}");
        var bg = HolidayCalendar.CountryOf("BG")!.Holidays();
        Check(log, bg.Where(h => h.Rule == HolidayRule.OrthodoxEaster).Select(h => h.Offset).SequenceEqual([-2, -1, 0, 1])
                   && bg.Where(h => h.Rule == HolidayRule.OrthodoxEaster).All(h => h.Shift == HolidayShift.None)
                   && bg.Where(h => h.Rule == HolidayRule.Fixed && h.IsDayOff).All(h => h.Shift == HolidayShift.NextWorkday),
            "Bulgaria: Orthodox Easter's four days stay put, the fixed days off move");
        string Names(string code, int y, int m) => string.Join(", ", HolidayCalendar.Between(HolidayCalendar.CountryOf(code)!.Holidays(), new DateTime(y, m, 1), new DateTime(y, m, 1).AddMonths(1))
            .Select(d => $"{d.Date.Day} {d.Name}"));
        Check(log, Names("GB", 2026, 5) == "4 Early May bank holiday, 25 Spring bank holiday" && Names("GB", 2026, 8) == "31 Summer bank holiday",
            $"the UK, May and August 2026: {Names("GB", 2026, 5)}; {Names("GB", 2026, 8)}");
        Check(log, Names("DE", 2026, 5) == "1 Labour Day, 14 Ascension Day, 25 Whit Monday", $"Germany, May 2026: {Names("DE", 2026, 5)}");
        Check(log, Names("US", 2026, 11) == "11 Veterans Day, 26 Thanksgiving Day", $"the US, November 2026: {Names("US", 2026, 11)}");
        Check(log, Names("IT", 2026, 4) == "5 Easter Sunday, 6 Easter Monday, 25 Liberation Day", $"Italy, April 2026: {Names("IT", 2026, 4)}");
        Check(log, HolidayCalendar.CountryOf("XX") == null && HolidayCalendar.CountryOf(null) == null, "an unknown country: none");
    }

    // ===== the manager =====

    private static async Task<HolidaysDialogViewModel?> OpenManager1519Async(CalendarViewModel page, CalendarHoliday? select = null)
    {
        _ = page.ManageHolidaysCommand.ExecuteAsync(select);
        return await Dialog1411<HolidaysDialogViewModel>();
    }

    private static async Task Manager1519Async(MainWindowViewModel vm, StringBuilder log)
    {
        var holidays = Svc<HolidayService>();
        var store = Svc<DataStore>();
        await store.RunAsync(db => { db.Holidays.IgnoreQueryFilters().ExecuteDelete(); });
        await holidays.LoadAsync();
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        var page = await CalendarPage1519Async(vm, fresh: true);
        Check(log, !page.HasHolidays && page.HolidaysText.StartsWith("Days off and days to remember", StringComparison.Ordinal), $"none yet: {page.HolidaysText}");

        var run = page.ManageHolidaysCommand.ExecuteAsync(null);
        var d = await Dialog1411<HolidaysDialogViewModel>();
        Check(log, d is { IsEmpty: true, HasSelected: false, CountText: "No holidays yet", CloseOnBackdrop: false }, "the manager opens, empty (a click beside it doesn't close it)");
        if (d == null) return;
        Check(log, d.CountryChoices.Count == 6 && d.CountryChoices.All(c => !c.IsAdded), $"six countries to add: {string.Join(", ", d.CountryChoices.Select(c => c.Name))}");
        d.AddCountryCommand.Execute("BG");
        var group = d.Groups.SingleOrDefault(g => g.Code == "BG");
        Check(log, group?.Rows.Count == 15 && d.Selected == group.Rows[0] && d.Message.StartsWith("Added 15 of Bulgaria's holidays", StringComparison.Ordinal)
                   && d.CountryChoices.First(c => c.Code == "BG").IsAdded && group.Title == "Bulgaria", $"Bulgaria's: {group?.Rows.Count} added — {d.Message}");
        d.AddCountryCommand.Execute("BG");
        Check(log, d.Groups.Single(g => g.Code == "BG").Rows.Count == 15 && d.Message.Contains("all here already", StringComparison.Ordinal), "Bulgaria's again: none twice");
        Check(log, d.Groups.Single(g => g.Code == "BG").Rows.First(r => r.Item.Name == "Christmas Day").NextText == "Next: " + HolidayCalendar.DayYear(new DateTime(DateTime.Today.Year, 12, 25) < DateTime.Today ? new DateTime(DateTime.Today.Year + 1, 12, 25) : new DateTime(DateTime.Today.Year, 12, 25)),
            "each says when it's next");

        // one of my own
        int tick = d.NameFocusTick;
        d.AddHolidayCommand.Execute(null);
        var mine = d.Selected!;
        Check(log, d.Groups[0].Code == "" && d.Groups[0].Title == "Yours" && d.Groups[0].Rows.Contains(mine) && d.NameFocusTick == tick + 1 && mine.IsFixed
                   && mine.Item.Month == DateTime.Today.Month && mine.Item.Day == DateTime.Today.Day && mine.Item.IsDayOff, "Add a holiday: yours, listed first, today's date every year, the cursor in its name");
        mine.Item.Name = "Harbour Day";
        mine.RuleKind = "Weekday";
        mine.Item.Nth = 2;
        mine.Item.Weekday = DayOfWeek.Friday;
        mine.Item.Month = 6;
        Check(log, mine.IsWeekday && !mine.IsFixed && mine.RuleText == $"The second {HolidayCalendar.WeekdayName(DayOfWeek.Friday)} of {HolidayCalendar.MonthName(6)}", $"a weekday of a month: {mine.RuleText}");
        DateTime SecondFriday(int y) => HolidayCalendar.NthWeekday(y, 6, DayOfWeek.Friday, 2)!.Value;
        var firstYear = SecondFriday(DateTime.Today.Year) >= DateTime.Today ? DateTime.Today.Year : DateTime.Today.Year + 1;
        var want = string.Join(" · ", Enumerable.Range(firstYear, 3).Select(y => HolidayCalendar.DayYear(SecondFriday(y))));
        Check(log, d.PreviewText == want && mine.NextText == "Next: " + HolidayCalendar.DayYear(SecondFriday(firstYear)), $"its next three: {d.PreviewText}");

        mine.RuleKind = "Easter";
        Check(log, mine.IsEaster && mine.IsOrthodox && mine.Item.Offset == 0 && d.PrefersOrthodox, "around Easter: the Orthodox one, like the holidays kept");
        mine.EasterDay = -2;
        Check(log, mine.Item.Name == "Harbour Day" && mine.RuleText == "Good Friday (Orthodox)", "a day around Easter picked: a name of your own stays");
        mine.Item.Name = "";
        mine.EasterDay = 50;
        Check(log, mine.Item.Name == "Whit Monday" && mine.Name == "Whit Monday", "no name yet: it takes the day's");
        mine.EasterDay = 49;
        Check(log, mine.Item.Name == "Whit Sunday", "and follows the next pick while it's that day's");
        mine.OffsetText = "−3";
        Check(log, mine.Item.Offset == -3 && mine.EasterDay == -3 && mine.OffsetText == "-3", "days typed: −3");
        mine.OffsetText = "three";
        Check(log, mine.Item.Offset == -3, "a word typed changes nothing");
        mine.IsOrthodox = false;
        Check(log, mine.Item.Rule == HolidayRule.Easter && mine.RuleText == "Maundy Thursday", $"Western: {mine.RuleText}");

        mine.Item.Name = "Bridge day";
        mine.RuleKind = "Once";
        Check(log, mine.IsOnce && mine.OnceDate is { } od && od >= DateTime.Today && od.Month == 6, $"once: a date to come ({D1519(mine.OnceDate)})");
        mine.OnceDate = new DateTime(2026, 12, 31);
        Check(log, mine.RuleText == $"31 {HolidayCalendar.MonthName(12)} 2026 only" && mine.Item.Year == 2026, $"once: {mine.RuleText}");

        mine.RuleKind = "Fixed";
        mine.Item.Month = 4;
        Check(log, mine.Item.Day == 30, $"31 April becomes the 30th ({mine.Item.Day})");
        mine.Item.Month = 2;
        mine.Item.Day = 29;
        Check(log, mine.Item.Day == 29, "29 February stays (leap years have it)");
        mine.Item.Name = "Harbour Day";
        mine.Item.Month = 6;
        mine.Item.Day = 12;
        mine.Item.IsDayOff = false;
        mine.Item.Color = "sky";
        Check(log, mine.Summary == $"12 {HolidayCalendar.MonthName(6)} · not a day off", $"in the list: {mine.Summary}");

        // off the list: one, then a country's; on again; switched off
        var eve = d.Groups.Single(g => g.Code == "BG").Rows.First(r => r.Item.Name == "Christmas Eve");
        d.DeleteCommand.Execute(eve);
        Check(log, d.Groups.Single(g => g.Code == "BG").Rows.Count == 14 && d.Message.Contains("Christmas Eve", StringComparison.Ordinal) && d.Selected != eve, "one off the list");
        d.AddCountryCommand.Execute("BG");
        Check(log, d.Groups.Single(g => g.Code == "BG").Rows.Count == 15 && d.Message.StartsWith("Added 1 of Bulgaria's", StringComparison.Ordinal), "Bulgaria's again: only the one missing");
        d.AddCountryCommand.Execute("GB");
        Check(log, d.Groups.Select(g => g.Code).SequenceEqual(["", "BG", "GB"]), $"the UK's: {string.Join(" / ", d.Groups.Select(g => $"{g.Title} {g.Rows.Count}"))}");
        d.RemoveGroupCommand.Execute(d.Groups.Single(g => g.Code == "GB"));
        Check(log, d.Groups.All(g => g.Code != "GB") && !d.CountryChoices.First(c => c.Code == "GB").IsAdded, "Remove all: the UK's off the list");
        d.Groups.Single(g => g.Code == "BG").Rows.First(r => r.Item.Name == "National Awakening Day").Item.IsEnabled = false;
        Check(log, d.CountText == "16 holidays, 15 shown", $"one switched off: {d.CountText}");

        d.SaveCommand.Execute(null);
        await run;
        var rows = DbHolidays1519();
        Check(log, rows.Count == 16 && rows[0].Name == "Harbour Day" && rows.Skip(1).All(h => h.Country == "BG")
                   && rows.Select(h => h.SortOrder).SequenceEqual(Enumerable.Range(0, 16).Select(i => (double)i)) && rows.Count(h => !h.IsEnabled) == 1,
            $"Save: {rows.Count} written, yours first, in order");
        Check(log, holidays.All.Count == 16 && holidays.Active.Count == 15 && page.HasHolidays, "the calendar has them (15 shown)");
        var toast = Undo1517();
        Check(log, toast?.Message == "Holidays: 16 added", $"a toast: {toast?.Message}");
        var plain = store.Run(db => db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM \"Holidays\" WHERE \"Name\" LIKE '%Christmas%' OR \"Name\" LIKE '%Harbour%'").AsEnumerable().First());
        Check(log, plain == 0, "their names are encrypted in the database");
        toast?.ActCommand.Execute(null);
        await Until(() => DbHolidays1519().Count == 0 && holidays.All.Count == 0);
        Check(log, DbHolidays1519().Count == 0 && holidays.All.Count == 0 && !page.HasHolidays, "Undo: none again");

        // again — kept this time
        run = page.ManageHolidaysCommand.ExecuteAsync(null);
        d = await Dialog1411<HolidaysDialogViewModel>();
        if (d == null) { Check(log, false, "the manager opens again"); return; }
        d.AddCountryCommand.Execute("BG");
        d.AddHolidayCommand.Execute(null);
        var harbour = Harbour1519();
        d.Selected!.Item.Name = harbour.Name;
        d.Selected.Item.Month = harbour.Month;
        d.Selected.Item.Day = harbour.Day;
        d.Selected.Item.IsDayOff = false;
        d.Selected.Item.Color = harbour.Color;
        d.SaveCommand.Execute(null);
        await run;
        var kept = DbHolidays1519();
        Check(log, kept.Count == 16 && kept[0].Name == "Harbour Day" && kept.Skip(1).Select(h => h.Name).SequenceEqual(HolidayCalendar.CountryOf("BG")!.Holidays().Select(h => h.Name)),
            "Harbour Day and Bulgaria's 15, kept");

        // a change and a deletion: one toast; Undo puts back exactly what was
        var before = DbHolidays1519();
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        run = page.ManageHolidaysCommand.ExecuteAsync(before.First(h => h.Name == "Liberation Day"));
        d = await Dialog1411<HolidaysDialogViewModel>();
        if (d == null) { Check(log, false, "the manager opens on Liberation Day"); return; }
        Check(log, d.Selected?.Item.Name == "Liberation Day", $"opened on one: {d.Selected?.Item.Name}");
        d.Selected!.Item.Color = "orange";
        d.DeleteCommand.Execute(d.Groups.Single(g => g.Code == "BG").Rows.First(r => r.Item.Name == "Labour Day"));
        d.SaveCommand.Execute(null);
        await run;
        toast = Undo1517();
        var after = DbHolidays1519();
        Check(log, toast?.Message == "Holidays: 1 changed, 1 deleted" && after.Count == 15 && after.First(h => h.Name == "Liberation Day").Color == "orange" && after.All(h => h.Name != "Labour Day"),
            $"{toast?.Message}");
        toast?.ActCommand.Execute(null);
        await Until(() => DbHolidays1519().Count == 16);
        string Shape(List<CalendarHoliday> l) => string.Join("|", l.Select(h => $"{h.Name}/{h.Color}/{h.Rule}/{h.Month}/{h.Day}/{h.Offset}/{h.IsDayOff}/{h.Shift}/{h.Country}"));
        var back = DbHolidays1519();
        Check(log, Shape(back) == Shape(before) && back.First(h => h.Name == "Liberation Day").Id == before.First(h => h.Name == "Liberation Day").Id,
            "Undo: as they were, in their order (the changed one is the same row)");

        // Cancel: nothing changes, not even the ones in memory
        run = page.ManageHolidaysCommand.ExecuteAsync(null);
        d = await Dialog1411<HolidaysDialogViewModel>();
        if (d == null) { Check(log, false, "the manager opens a third time"); return; }
        d.Groups[0].Rows[0].Item.Name = "Changed";
        d.RemoveGroupCommand.Execute(d.Groups.Single(g => g.Code == "BG"));
        d.CancelCommand.Execute(null);
        await run;
        await Task.Delay(300);
        var nowShape = Shape(DbHolidays1519());
        string Diff(string a, string b) => string.Join("; ", a.Split('|').Except(b.Split('|')).Take(4));
        Check(log, nowShape == Shape(before) && holidays.All.Count == 16 && holidays.All[0].Name == "Harbour Day",
            $"Cancel: nothing changed ({holidays.All.Count} loaded, the first {holidays.All.FirstOrDefault()?.Name}"
            + (nowShape == Shape(before) ? ")" : $"; now: {Diff(nowShape, Shape(before))} — was: {Diff(Shape(before), nowShape)})"));

        // marked private while private items are hidden: gone, and the toast says why; Undo brings back the one row (not a copy)
        var settings = Svc<SettingsService>().Current;
        settings.ShowPrivate = false;
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        run = page.ManageHolidaysCommand.ExecuteAsync(null);
        d = await Dialog1411<HolidaysDialogViewModel>();
        if (d == null) { Check(log, false, "the manager opens a fourth time"); return; }
        var harbourRow = d.Groups[0].Rows.First(r => r.Item.Name == "Harbour Day");
        int harbourId = harbourRow.Item.Id;
        harbourRow.Item.IsPrivate = true;
        d.SaveCommand.Execute(null);
        await run;
        toast = Undo1517();
        Check(log, toast?.Message == "Holidays: 1 changed — the private one is hidden now" && holidays.All.Count == 15 && holidays.All.All(h => h.Name != "Harbour Day")
                   && DbHolidays1519().Single(h => h.Id == harbourId).IsPrivate, $"made private: hidden — {toast?.Message}");
        toast?.ActCommand.Execute(null);
        await Until(() => holidays.All.Any(h => h.Name == "Harbour Day"));
        var rowsNow = DbHolidays1519();
        Check(log, rowsNow.Count == 16 && rowsNow.Count(h => h.Name == "Harbour Day") == 1 && rowsNow.Single(h => h.Name == "Harbour Day") is { IsPrivate: false } hd && hd.Id == harbourId
                   && holidays.All.Count == 16, $"Undo: not private, the same row ({rowsNow.Count} rows)");
        // and one added private: Undo takes it away though it isn't shown
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        run = page.ManageHolidaysCommand.ExecuteAsync(null);
        d = await Dialog1411<HolidaysDialogViewModel>();
        if (d == null) { Check(log, false, "the manager opens a fifth time"); return; }
        d.AddHolidayCommand.Execute(null);
        d.Selected!.Item.Name = "Secret Cove Day";
        d.Selected.Item.IsPrivate = true;
        d.SaveCommand.Execute(null);
        await run;
        toast = Undo1517();
        Check(log, toast?.Message == "Holidays: 1 added — the private one is hidden now" && DbHolidays1519().Count == 17 && holidays.All.Count == 16, $"one added private — {toast?.Message}");
        toast?.ActCommand.Execute(null);
        await Until(() => DbHolidays1519().Count == 16);
        Check(log, DbHolidays1519().All(h => h.Name != "Secret Cove Day"), "Undo: the hidden one is gone too");
    }

    // ===== on the calendars =====

    private static async Task Calendar1519Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var holidays = await Holidays1519Async();
        var settings = Svc<SettingsService>().Current;
        settings.ShowHolidays = true;
        // one of your own two days from now, for "Coming up"
        var soon = DateTime.Today.AddDays(2);
        var list = holidays.All.Select(h => h.Copy()).Where(h => h.Name != "Lantern Night").ToList();
        list.Add(new CalendarHoliday { Name = "Lantern Night", Rule = HolidayRule.Once, Year = soon.Year, Month = soon.Month, Day = soon.Day, IsDayOff = false, Color = "amber" });
        await holidays.SaveAsync(list);
        var page = await CalendarPage1519Async(vm, fresh: true);

        page.ViewMode = "Month";
        page.Anchor = new DateTime(2026, 12, 1);
        await Until(() => page.Days.Any(x => x.Date == new DateTime(2026, 12, 25) && x.IsHoliday));
        MonthDay Day(int m, int dd) => page.Days.First(x => x.Date == new DateTime(2026, m, dd));
        Check(log, Day(12, 24) is { IsHoliday: true, HolidayName: "Christmas Eve", HolidayColor: "red", IsWeekend: false }, "Thu 24 Dec: Christmas Eve, a day off");
        Check(log, Day(12, 26) is { IsHoliday: true, IsWeekend: true, HolidayName: "Second Day of Christmas" }, "Sat 26 Dec: a day off on the weekend");
        Check(log, Day(12, 28) is { IsHoliday: true, IsWeekend: false } m28 && m28.HolidayName == "Second Day of Christmas (day off)" && m28.DayTip!.Contains("this is the day off instead", StringComparison.Ordinal),
            $"Mon 28 Dec: the day off instead ({Day(12, 28).HolidayName})");
        // a weekend without Lantern Night (two days from today)
        var sat = new[] { 5, 12, 19 }.First(dd => soon.Date != new DateTime(2026, 12, dd) && soon.Date != new DateTime(2026, 12, dd + 1));
        Check(log, Day(12, sat).IsWeekend && Day(12, sat + 1).IsWeekend && !Day(12, sat + 2).IsWeekend && !Day(12, sat).HasHoliday && !Day(12, sat + 1).HasHoliday,
            $"weekends marked ({sat}–{sat + 1} Dec)");
        var todayIn = page.Days.Any(x => x.Date == DateTime.Today);
        Check(log, page.Days.Count(x => x.IsToday) == (todayIn ? 1 : 0) && page.Days.Where(x => x.IsToday).All(x => x.Date == DateTime.Today), "today marked once");
        Check(log, page.Days.Where(x => x.Date.Month != 12).All(x => !x.IsCurrentMonth) && page.Days.Count(x => x.IsCurrentMonth) == 31, "the other months' days faded");

        page.ViewMode = "Week";
        page.Anchor = new DateTime(2026, 12, 24);
        await Until(() => page.WeekColumns.Any(c => c.Date == new DateTime(2026, 12, 24)));
        var week = page.WeekColumns.ToList();
        Check(log, week.Count == 7 && week.Single(c => c.Date == new DateTime(2026, 12, 25)) is { IsHoliday: true, HolidayName: "Christmas Day" } && week.Count(c => c.IsWeekend) == 2,
            $"the week: {string.Join(", ", week.Where(c => c.HasHoliday).Select(c => $"{c.Date.Day} {c.HolidayName}"))}");

        page.ViewMode = "Agenda";
        page.Anchor = new DateTime(2026, 12, 20);
        await Until(() => page.Agenda.Any(g => g.IsHoliday));
        var rows = page.Agenda.SelectMany(g => g.Items).Where(o => o.Kind == OccurrenceKind.Holiday && o.Start.Month == 12 && o.Start.Year == 2026).ToList();
        Check(log, string.Join(", ", rows.Select(o => $"{o.Start.Day} {o.Title}")) == "24 Christmas Eve, 25 Christmas Day, 26 Second Day of Christmas, 28 Second Day of Christmas (day off)",
            $"the agenda: {string.Join(", ", rows.Select(o => $"{o.Start.Day} {o.Title}"))}");
        Check(log, rows.All(o => !o.IsDraggable && o.DragPayload == null && o.Glyph == Glyphs.Star && o.Tooltip.Length > 0), "holidays can't be dragged; they have a star and a tooltip");
        var christmasGroup = page.Agenda.First(g => g.Date == new DateTime(2026, 12, 25));
        Check(log, christmasGroup is { IsHoliday: true, HolidayColor: "red" }, "its day is coloured in the agenda");
        var nextYear = page.Agenda.FirstOrDefault(g => g.Date.Year == 2027);
        Check(log, nextYear != null && !nextYear.Title.Contains("2027") && nextYear.Subtitle.Contains("2027"),
            $"next year's first day in the agenda is named like this year's: {nextYear?.Title} / {nextYear?.Subtitle}");

        Check(log, page.Upcoming.FirstOrDefault(o => o.Kind == OccurrenceKind.Holiday)?.Title == "Lantern Night", $"Coming up: {string.Join(", ", page.Upcoming.Select(o => o.Title))}");
        var bgSoon = HolidayCalendar.Between(HolidayCalendar.CountryOf("BG")!.Holidays(), DateTime.Today, soon).Any();
        if (!bgSoon)
            Check(log, page.HolidaysText == $"Next: Lantern Night, {HolidayCalendar.DayText(soon)} (in 2 days)", $"the side panel: {page.HolidaysText}");

        // the little calendar beside it
        var mini = FindVisuals<MiniCalendar>(window).FirstOrDefault(m => m.IsVisible);
        if (mini == null) Check(log, false, "the little calendar is shown");
        else
        {
            mini.DisplayMonth = new DateTime(2026, 12, 1);
            await Task.Delay(200);
            var days = (mini.DaysGrid.ItemsSource as IEnumerable<MiniDay>)?.ToList() ?? [];
            MiniDay? M(int dd) => days.FirstOrDefault(x => x.Date == new DateTime(2026, 12, dd));
            Check(log, M(25) is { IsHoliday: true, Tip: "Christmas Day · a day off" } && M(28)?.IsHoliday == true && M(26)?.IsWeekend == true && M(7)?.HasHoliday == false,
                $"the little calendar: 24–26 and 28 Dec ({days.Count(x => x.HasHoliday)} holidays in its six weeks)");
            var heads = (mini.WeekdayHeader.ItemsSource as IEnumerable<MiniWeekday>)?.ToList() ?? [];
            Check(log, heads.Count == 7 && heads.Count(h => h.IsWeekend) == 2, "its weekday initials: two of them the weekend");
        }

        // the Today page
        var today = await PageAsync<TodayViewModel>(vm, "Today");
        async Task<string> On(DateTime date)
        {
            today.Date = date;
            await Until(() => today.Date == date && today.Celebrations.Count > 0, 30);
            await Task.Delay(300);
            return string.Join(" | ", today.Celebrations);
        }
        var on25 = await On(new DateTime(2026, 12, 25));
        Check(log, on25 == "🎉 Christmas Day · a day off", $"Today, 25 Dec: {on25}");
        var on28 = await On(new DateTime(2026, 12, 28));
        Check(log, on28 == "🎉 Second Day of Christmas (day off)", $"Today, 28 Dec: {on28}");
        var nov = await On(new DateTime(2026, 11, 1));
        Check(log, nov == "📅 National Awakening Day", $"Today, 1 Nov: {nov}");

        // the switch
        page = await CalendarPage1519Async(vm);
        page.ShowHolidays = false;
        page.ViewMode = "Month";
        page.Anchor = new DateTime(2026, 12, 1);
        await Until(() => page.Days.All(x => !x.HasHoliday));
        Check(log, page.Days.All(x => !x.HasHoliday) && !settings.ShowHolidays && holidays.Active.Count == 0 && page.HolidaysText == "17 holidays kept, not shown",
            $"Show holidays off: none on the calendar — {page.HolidaysText}");
        var off25 = await On(new DateTime(2026, 12, 25));
        Check(log, !off25.Contains("Christmas", StringComparison.Ordinal), $"…nor on the Today page ({(off25.Length == 0 ? "nothing" : off25)})");
        page = await CalendarPage1519Async(vm);
        page.ShowHolidays = true;
        await Until(() => page.Days.Any(x => x.HasHoliday));
        Check(log, page.Days.Any(x => x.IsHoliday) && holidays.Active.Count == 17, "on again");

        // private: left out while private items are hidden
        var harbour = holidays.All.First(h => h.Name == "Harbour Day");
        await Svc<PrivacyService>().SetAsync(harbour, true);
        settings.ShowPrivate = false;
        await Until(() => holidays.All.All(h => h.Name != "Harbour Day"));
        Check(log, holidays.All.All(h => h.Name != "Harbour Day") && holidays.All.Count == 16, "a private one: gone while private items are hidden");
        settings.ShowPrivate = true;
        await Until(() => holidays.All.Any(h => h.Name == "Harbour Day"));
        var shown = holidays.All.FirstOrDefault(h => h.Name == "Harbour Day");
        Check(log, shown is { IsPrivate: true }, "back when they're shown");
        if (shown != null) await Svc<PrivacyService>().SetAsync(shown, false);

        // a holiday clicked: the manager opens on it; Calendar → "holidays" opens it too
        page.ViewMode = "Agenda";
        page.Anchor = new DateTime(2026, 12, 20);
        await Until(() => page.Agenda.Any(g => g.IsHoliday));
        var xmas = page.Agenda.SelectMany(g => g.Items).First(o => o.Kind == OccurrenceKind.Holiday && o.Title == "Christmas Day");
        _ = page.OpenCommand.ExecuteAsync(xmas);
        var d = await Dialog1411<HolidaysDialogViewModel>();
        Check(log, d?.Selected?.Item.Name == "Christmas Day" && d.Selected.Item.Id == xmas.Holiday!.Holiday.Id, $"Christmas Day clicked: the manager on it ({d?.Selected?.Item.Name})");
        d?.CancelCommand.Execute(null);
        await Task.Delay(300);
        vm.Shell!.NavigateTo("Calendar", "holidays");
        d = await Dialog1411<HolidaysDialogViewModel>();
        Check(log, d != null, "Calendar with “holidays” opens the manager");
        d?.CancelCommand.Execute(null);
        page.ViewMode = "Month";
        page.Anchor = DateTime.Today;
    }

    // ===== dates from other tabs, moved =====

    private sealed record Made1519(Subscription Bill, MoneyLoan Loan, MoneyGoal Goal, Project Project, Milestone Milestone, Countdown Countdown, Countdown Yearly,
        BucketItem Bucket, VaultFile File, VaultFile Invoice, VaultAccount Account, Course Course, HealthVisit Visit, SkillMilestone Step, Stock Stock);

    private static Made1519? _made1519;
    private static DateTime Day1519 => DateTime.Today.AddDays(9);

    /// <summary>One of each kind, nine days from now (made once a run).</summary>
    private static async Task<Made1519> Make1519Async()
    {
        if (_made1519 != null) return _made1519;
        var store = Svc<DataStore>();
        var day = Day1519;
        var bill = new Subscription { Name = "Tide Water", AmountText = "24.50", Currency = "EUR", NextDue = day, Color = "sky", Category = "Utilities" };
        await store.AddAsync(bill);
        var loan = new MoneyLoan { Name = "Boat loan", Lender = "Harbour Bank", Principal = 3000, Rate = 5, TermMonths = 12, StartDate = day.AddMonths(-1), PaymentDay = day.Day };
        await store.AddAsync(loan);
        var goal = new MoneyGoal { Name = "New sails", Target = 900, Saved = 100, TargetDate = day, Color = "teal" };
        await store.AddAsync(goal);
        var project = new Project { Name = "Lighthouse app", Color = "teal", DueDate = day.AddHours(15) };
        await store.AddAsync(project);
        var milestone = new Milestone { ProjectId = project.Id, Title = "First beam", DueDate = day };
        await store.AddAsync(milestone);
        var countdown = new Countdown { Title = "Regatta", Emoji = "⛵", Date = day.AddHours(10) };
        await store.AddAsync(countdown);
        var yearly = new Countdown { Title = "Harbour birthday", Date = new DateTime(2019, day.Month, day.Day), Yearly = true };
        await store.AddAsync(yearly);
        var bucket = new BucketItem { Title = "Sail to the island", TargetDate = day };
        await store.AddAsync(bucket);
        var vault = Svc<FileVault>();
        var (file, _) = await vault.AddBytesAsync(Encoding.UTF8.GetBytes("A made-up mooring permit."), "mooring-permit.txt");
        file.ExpiresAt = day;
        await store.SaveColumnsAsync(file, [nameof(VaultFile.ExpiresAt)]);
        await store.AddAsync(new VaultSection { Name = "Harbour bills", IsInvoices = true, Color = "amber" });
        var (invoice, _) = await vault.AddBytesAsync(Encoding.UTF8.GetBytes("A made-up invoice for a mooring."), "mooring-invoice.txt", "Harbour bills");
        invoice.InvoiceJson = new VaultInvoice { Issuer = "Harbour Office", Number = "H-17", AmountText = "80", DueOn = day }.ToJson();
        await store.SaveColumnsAsync(invoice, [nameof(VaultFile.InvoiceJson)]);
        var profile = new VaultProfile { Name = "Harbour Bank" };
        await store.AddAsync(profile);
        var account = new VaultAccount { ProfileId = profile.Id, Kind = AccountKind.Card, Label = "Sea card", ExpiresAt = day };
        await store.AddAsync(account);
        var course = new Course { Title = "Knots", Status = CourseStatus.Active, TargetDate = day, HoursEstimate = 3 };
        await store.AddAsync(course);
        var visit = new HealthVisit { Kind = VisitKind.Checkup, Title = "Dock check-up", Date = day.AddHours(9).AddMinutes(30), HasTime = true, Minutes = 30 };
        await store.AddAsync(visit);
        var skill = new Skill { Name = "Sailing", Color = "sky" };
        await store.AddAsync(skill);
        var step = new SkillMilestone { SkillId = skill.Id, Title = "Tack alone", TargetDate = day };
        await store.AddAsync(step);
        var stock = new Stock { Symbol = "GULL", Name = "Gull Shipping", Currency = "EUR", EventDate = day, EventLabel = "Earnings" };
        await store.AddAsync(stock);
        return _made1519 = new Made1519(bill, loan, goal, project, milestone, countdown, yearly, bucket, file, invoice, account, course, visit, step, stock);
    }

    private static async Task Moves1519Async(MainWindowViewModel vm, StringBuilder log)
    {
        var made = await Make1519Async();
        var store = Svc<DataStore>();
        var moves = Svc<CalendarMoves>();
        var nav = vm.Shell!;
        var day = Day1519;
        var to = day.AddDays(4);
        var all = CalendarFeed.Layers.Select(l => l.Key).ToHashSet();
        var items = await store.RunAsync(db => CalendarFeed.Collect(db, day.AddDays(-1), day.AddDays(2), all, "EUR"));
        CalendarMove? MoveOf(string kind, int id) => items.FirstOrDefault(i => i.Move?.Kind == kind && i.Move.Id == id)?.Move;
        var tagged = new (string Kind, int Id)[]
        {
            ("bill", made.Bill.Id), ("loan", made.Loan.Id), ("goal", made.Goal.Id), ("project", made.Project.Id), ("milestone", made.Milestone.Id),
            ("countdown", made.Countdown.Id), ("countdown", made.Yearly.Id), ("bucket", made.Bucket.Id), ("file", made.File.Id), ("invoice", made.Invoice.Id),
            ("account", made.Account.Id), ("course", made.Course.Id), ("visit", made.Visit.Id), ("skill", made.Step.Id), ("stock", made.Stock.Id)
        };
        var missing = tagged.Where(t => MoveOf(t.Kind, t.Id) == null).Select(t => t.Kind).ToList();
        Check(log, missing.Count == 0, $"the calendar knows what each is, to move it: {tagged.Length - missing.Count} of {tagged.Length}{(missing.Count > 0 ? " — not " + string.Join(", ", missing) : "")}");
        Check(log, items.Where(i => i.Move != null).All(i => i.Move!.Date.Date == day), "each where it is now");

        async Task Try<T>(string kind, int id, string title, Func<T> read, T want, DateTime? target = null, bool withTime = false, Func<string, bool>? text = null)
        {
            var move = MoveOf(kind, id);
            if (move == null) { Check(log, false, $"{kind}: movable"); return; }
            var was = read();
            var result = await moves.MoveAsync(nav, move, title, target ?? to, withTime);
            var now = read();
            Check(log, result?.Undo != null && Equals(now, want) && (text == null || text(result.Text)), $"{kind}: {Show(was)} → {Show(now)} — {result?.Text}");
            if (result?.Undo == null) return;
            await result.Undo();
            var back = read();
            Check(log, Equals(back, was), $"{kind}, Undo: {Show(back)}");
        }
        static string Show(object? v) => v switch { DateTime dt => D1519(dt), null => "none", _ => v.ToString() ?? "" };

        T Row<T>(int id) where T : Entity => store.Run(db => db.Set<T>().IgnoreQueryFilters().First(x => x.Id == id));
        await Try("bill", made.Bill.Id, "Tide Water", () => Row<Subscription>(made.Bill.Id).NextDue, to,
            text: t => t == $"Tide Water: every payment moves 4 days later — next due {CalendarMoves.Day(to)}");
        await Try("loan", made.Loan.Id, "Boat loan", () => Row<MoneyLoan>(made.Loan.Id).PaymentDay, to.Day,
            text: t => t == $"Boat loan is paid on the {CalendarMoves.Ordinal(to.Day)} of each month now");
        var same = await moves.MoveAsync(nav, MoveOf("loan", made.Loan.Id)!, "Boat loan", day.AddMonths(1), false);
        Check(log, same is { Undo: null } && same.Text.Contains("already", StringComparison.Ordinal) && Row<MoneyLoan>(made.Loan.Id).PaymentDay == day.Day,
            $"a loan dropped on its own day of another month: {same?.Text}");
        await Try("goal", made.Goal.Id, "New sails", () => Row<MoneyGoal>(made.Goal.Id).TargetDate, (DateTime?)to);
        await Try("project", made.Project.Id, "Lighthouse app", () => Row<Project>(made.Project.Id).DueDate, (DateTime?)to.AddHours(15));
        await Try("milestone", made.Milestone.Id, "First beam", () => Row<Milestone>(made.Milestone.Id).DueDate, (DateTime?)to);
        await Try("countdown", made.Countdown.Id, "Regatta", () => Row<Countdown>(made.Countdown.Id).Date, to.AddHours(10));
        await Try("countdown", made.Yearly.Id, "Harbour birthday", () => Row<Countdown>(made.Yearly.Id).Date, new DateTime(2019, to.Month, to.Day),
            text: t => t.StartsWith("Harbour birthday: every year on", StringComparison.Ordinal));
        await Try("bucket", made.Bucket.Id, "Sail to the island", () => Row<BucketItem>(made.Bucket.Id).TargetDate, (DateTime?)to);
        await Try("file", made.File.Id, "mooring-permit.txt expires", () => Row<VaultFile>(made.File.Id).ExpiresAt, (DateTime?)to);
        await Try("invoice", made.Invoice.Id, "Harbour Office due", () => VaultInvoice.Parse(Row<VaultFile>(made.Invoice.Id).InvoiceJson).DueOn, (DateTime?)to);
        var invoiceRow = Row<VaultFile>(made.Invoice.Id);
        var invoicePlain = store.Run(db => db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM \"VaultFiles\" WHERE \"InvoiceJson\" LIKE '%Harbour Office%'").AsEnumerable().First());
        Check(log, invoicePlain == 0 && VaultInvoice.Parse(invoiceRow.InvoiceJson) is { Issuer: "Harbour Office", Number: "H-17", AmountText: "80" },
            "the invoice: the rest of it as it was, still encrypted");
        await Try("account", made.Account.Id, "Sea card expires", () => Row<VaultAccount>(made.Account.Id).ExpiresAt, (DateTime?)to);
        await Try("course", made.Course.Id, "Knots", () => Row<Course>(made.Course.Id).TargetDate, (DateTime?)to);
        await Try("visit", made.Visit.Id, "Dock check-up", () => Row<HealthVisit>(made.Visit.Id).Date, to.AddHours(9).AddMinutes(30));
        await Try("visit", made.Visit.Id, "Dock check-up", () => Row<HealthVisit>(made.Visit.Id).Date, to.AddHours(14), target: to.AddHours(14), withTime: true,
            text: t => t == $"Moved “Dock check-up” to {CalendarMoves.Day(to)}, {Format.Time(to.AddHours(14))}");
        await Try("skill", made.Step.Id, "Tack alone", () => Row<SkillMilestone>(made.Step.Id).TargetDate, (DateTime?)to);
        await Try("stock", made.Stock.Id, "GULL: Earnings", () => Row<Stock>(made.Stock.Id).EventDate, (DateTime?)to);

        // the tab's page, kept in the background, lets go (and reads the change when it opens again)
        await PageAsync<PageViewModel>(vm, "Projects");
        vm.Shell!.NavigateTo("Calendar");
        await Task.Delay(400);
        bool keptBefore = vm.Shell.GetPage<PageViewModel>("Projects") != null;
        var r = await moves.MoveAsync(nav, MoveOf("project", made.Project.Id)!, "Lighthouse app", to, false);
        Check(log, keptBefore && vm.Shell.GetPage<PageViewModel>("Projects") == null, $"Projects, open in the background, let go of its copy (kept before: {keptBefore})");
        if (r?.Undo != null) await r.Undo();
        Check(log, Row<Project>(made.Project.Id).DueDate == day.AddHours(15), "and the date back");
        // something that isn't there any more
        Check(log, await moves.MoveAsync(nav, new CalendarMove("goal", 999_999, day), "Gone", to, false) == null
                   && await moves.MoveAsync(nav, new CalendarMove("unknown", made.Goal.Id, day), "Odd", to, false) == null, "one that's gone, or of no kind: nothing happens");
    }

    // ===== dragged on the calendar =====

    private static async Task Drag1519Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var made = await Make1519Async();
        var store = Svc<DataStore>();
        var settings = Svc<SettingsService>().Current;
        var day = Day1519;
        settings.CalendarLayers = CalendarFeed.Choices(CalendarFeed.Layers.Where(l => !l.IsHistory).Select(l => l.Key).ToHashSet());
        T Row<T>(int id) where T : Entity => store.Run(db => db.Set<T>().IgnoreQueryFilters().First(x => x.Id == id));

        // 1. the month: a task on a day of its own (a day shows three), dropped on another free day
        var page = await CalendarPage1519Async(vm, fresh: true);
        page.ViewMode = "Month";
        page.Anchor = day;
        await Until(() => page.Days.Any(x => x.Date == day.Date && x.Items.Count > 0));
        var free = page.Days.Where(x => x.IsCurrentMonth && x.Date > DateTime.Today && x.Items.Count == 0 && x.More == 0 && !x.HasHoliday).Select(x => x.Date).ToList();
        if (free.Count < 3) { Check(log, false, $"three free days in the month ({free.Count})"); return; }
        var task = new TaskItem { Title = "Paint the hull", DueDate = free[0] };
        await store.AddAsync(task);
        page = await CalendarPage1519Async(vm, fresh: true);
        page.ViewMode = "Month";
        page.Anchor = free[0];
        MonthDay? Cell(DateTime d) => page.Days.FirstOrDefault(x => x.Date == d.Date);
        bool On(DateTime d) => Cell(d)?.Items.Any(o => o.Title == "Paint the hull") == true;
        await Until(() => On(free[0]));
        var o1 = Cell(free[0])?.Items.FirstOrDefault(o => o.Title == "Paint the hull");
        if (o1 == null) { Check(log, false, "the task on its day"); return; }
        Check(log, o1.IsDraggable && ReferenceEquals(o1.DragPayload, o1), "a task in the month: it can be dragged");
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        await page.MoveToDayCommand.ExecuteAsync(new DropEventArgs { Data = o1, Target = Cell(free[1])! });
        await Until(() => Row<TaskItem>(task.Id).DueDate == free[1] && On(free[1]), 30);
        var toast = Undo1517();
        Check(log, Row<TaskItem>(task.Id).DueDate == free[1] && On(free[1]) && !On(free[0]) && toast != null,
            $"dropped on {CalendarMoves.Day(free[1])}: its date changed — {toast?.Message}");
        toast?.ActCommand.Execute(null);
        await Until(() => Row<TaskItem>(task.Id).DueDate == free[0] && On(free[0]), 30);
        Check(log, Row<TaskItem>(task.Id).DueDate == free[0] && On(free[0]) && !On(free[1]), "Undo: back on its day");

        // 2. by mouse — made-up input to this window only, never the real cursor: a saving goal's chip onto another free day
        log.AppendLine("  (mouse: " + SimMouse.Prepare(window) + ")");
        var goal = new MoneyGoal { Name = "Mooring fund", Target = 300, Saved = 20, TargetDate = free[1], Color = "sky" };
        await store.AddAsync(goal);
        page = await CalendarPage1519Async(vm, fresh: true);
        page.ViewMode = "Month";
        page.Anchor = free[1];
        await Until(() => Cell(free[1])?.Items.Any(o => o.Title == "Mooring fund") == true);
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        await Task.Delay(700);
        var chipEl = FindVisuals<System.Windows.Controls.Border>(window).FirstOrDefault(x => x.Name == "chip" && x.DataContext is Occurrence { Title: "Mooring fund" } && x.IsVisible);
        var cellEl = FindVisuals<System.Windows.Controls.Border>(window).FirstOrDefault(x => x.Name == "cell" && x.DataContext is MonthDay { } md && md.Date == free[2] && x.IsVisible);
        if (chipEl == null || cellEl == null) Check(log, false, $"the goal's chip and the free day on screen (chip {chipEl != null}, day {cellEl != null})");
        else
        {
            await SimMouse.DragAsync(window, () => SimMouse.Center(window, chipEl), () => SimMouse.Center(window, cellEl));
            await Until(() => Row<MoneyGoal>(goal.Id).TargetDate == free[2] && Undo1517() != null, 40);
            var dragged = Undo1517();
            Check(log, Row<MoneyGoal>(goal.Id).TargetDate == free[2] && dragged != null,
                $"dragged with the mouse onto {CalendarMoves.Day(free[2])}: the goal's date changed in Money — {dragged?.Message}");
            dragged?.ActCommand.Execute(null);
            await Until(() => Row<MoneyGoal>(goal.Id).TargetDate == free[1], 30);
            Check(log, Row<MoneyGoal>(goal.Id).TargetDate == free[1], "Undo: back");
        }

        // 3. the week has every one of a day: one of each kind, from the day that has them all
        var meeting = new CalendarEvent { Title = "Harbour meeting", Start = day.AddHours(11), End = day.AddHours(12) };
        await store.AddAsync(meeting);
        page = await CalendarPage1519Async(vm, fresh: true);
        page.ViewMode = "Week";
        page.Anchor = day;
        Occurrence? Find(string title, DateTime on) => page.WeekColumns.Where(c => c.Date == on.Date).SelectMany(c => c.AllDay.Concat(c.Timed)).FirstOrDefault(o => o.Title == title);
        await Until(() => Find("Tide Water", day) != null && Find("Harbour meeting", day) != null);
        var to = page.WeekColumns.Select(c => c.Date).FirstOrDefault(x => x != day.Date);

        async Task Drop(string title, Func<bool> moved, Func<bool> back, string what)
        {
            var o = Find(title, day);
            if (o == null) { Check(log, false, $"{what}: on the calendar"); return; }
            Check(log, o.IsDraggable && ReferenceEquals(o.DragPayload, o) && (o.Kind != OccurrenceKind.Item || o.Tooltip.Contains("Drag it to another day", StringComparison.Ordinal)),
                $"{what}: it can be dragged");
            foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
            await page.MoveToDayCommand.ExecuteAsync(new DropEventArgs { Data = o, Target = page.WeekColumns.First(c => c.Date == to) });
            await Until(() => moved() && Find(title, to) != null, 30);
            var dropped = Undo1517();
            Check(log, moved() && Find(title, to) != null && Find(title, day) == null && dropped != null, $"{what}: dropped on {CalendarMoves.Day(to)} — {dropped?.Message}");
            dropped?.ActCommand.Execute(null);
            await Until(() => back() && Find(title, day) != null, 30);
            Check(log, back() && Find(title, day) != null && Find(title, to) == null, $"{what}: Undo");
        }
        await Drop("Tide Water", () => Row<Subscription>(made.Bill.Id).NextDue == to, () => Row<Subscription>(made.Bill.Id).NextDue == day, "a bill");
        await Drop("Harbour meeting", () => Row<CalendarEvent>(meeting.Id).Start == to.AddHours(11), () => Row<CalendarEvent>(meeting.Id).Start == day.AddHours(11), "an event (its time kept)");
        await Drop("Sail to the island", () => Row<BucketItem>(made.Bucket.Id).TargetDate == to, () => Row<BucketItem>(made.Bucket.Id).TargetDate == day, "a bucket-list date");
        await Drop("Knots", () => Row<Course>(made.Course.Id).TargetDate == to, () => Row<Course>(made.Course.Id).TargetDate == day, "a course's target");

        // a visit dropped on the week's hours: that day at 14:00
        await Until(() => page.WeekColumns.SelectMany(c => c.Timed).Any(o => o.Title == "Dock check-up"));
        var visit = page.WeekColumns.SelectMany(c => c.Timed).FirstOrDefault(o => o.Title == "Dock check-up");
        var column = page.WeekColumns.FirstOrDefault(c => c.Date != day.Date);
        if (visit == null || column == null) { Check(log, false, "the visit in the week"); return; }
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        await page.MoveInWeekCommand.ExecuteAsync(new DropEventArgs { Data = visit, Target = column, Position = new Point(20, 14 * CalendarViewModel.HourHeight) });
        await Until(() => Row<HealthVisit>(made.Visit.Id).Date == column.Date.AddHours(14), 30);
        var vt = Undo1517();
        Check(log, Row<HealthVisit>(made.Visit.Id) is { HasTime: true } v && v.Date == column.Date.AddHours(14) && vt != null, $"a visit on the week's hours: {D1519(Row<HealthVisit>(made.Visit.Id).Date)} — {vt?.Message}");
        vt?.ActCommand.Execute(null);
        await Until(() => Row<HealthVisit>(made.Visit.Id).Date == day.AddHours(9).AddMinutes(30), 30);
        Check(log, Row<HealthVisit>(made.Visit.Id).Date == day.AddHours(9).AddMinutes(30), "Undo: back at 9:30");
        page.ViewMode = "Month";
        page.Anchor = DateTime.Today;
    }

    // ===== GitHub → Following: groups, tags, notes =====

    private static GitHubFollow Follow1519(string fullName, string description, string language, int stars) => new()
    {
        FullName = fullName, Primed = true, CheckedAt = DateTime.Now.AddMinutes(-20),
        Repo = new GitHubRepo { FullName = fullName, Owner = fullName.Split('/')[0], Name = fullName.Split('/')[1], Description = description, Language = language, Stars = stars }
    };

    private static void SetFollowing1519(GitHubFollowing following)
    {
        var github = Svc<GitHubService>();
        typeof(GitHubService).GetProperty(nameof(GitHubService.Following))!.SetValue(github, following);
        typeof(GitHubService).GetMethod("RaiseFollowing", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(github, null);
    }

    private static async Task<PromptDialogViewModel?> Answer1519Async(Task run, string answer)
    {
        var p = await Dialog1411<PromptDialogViewModel>();
        if (p == null) return null;
        p.Value = answer;
        p.ConfirmCommand.Execute(null);
        await run;
        return p;
    }

    private static async Task Following1519Async(MainWindowViewModel vm, StringBuilder log)
    {
        var github = Svc<GitHubService>();
        SetFollowing1519(new GitHubFollowing
        {
            Notify = false,
            Items =
            [
                Follow1519("lumen-labs/aurora", "A small terminal for night owls", "Rust", 1200),
                Follow1519("north-wind/terminal-x", "Tabs, panes and a lighthouse theme", "C#", 830),
                Follow1519("quiet-harbor/tide", "Tide tables, offline", "Python", 95),
                Follow1519("sea-glass/pebble", "A pebble-sized markdown editor", "TypeScript", 410),
                Follow1519("drift-works/lantern", "Lamps for your scripts", "Go", 57)
            ]
        });
        await github.SaveFollowingAsync();
        var (page, fol) = await Page153Async(vm);
        fol.ShowAllCommand.Execute(null);
        GitHubFollow F(string name) => github.Following.Items.First(f => f.FullName == name);
        GitHubFollowRow RowOf(string name) => fol.Rows.First(r => r.FullName == name);
        Check(log, fol.Sections.Count == 1 && !fol.Sections[0].ShowHeader && fol.Rows.Count == 5 && !fol.HasChips, "no groups yet: one plain list, no chips");

        // groups
        var made = await Answer1519Async(fol.NewGroupCommand.ExecuteAsync(null), "  Tools  ");
        Check(log, made != null && github.Following.Groups.Select(g => g.Name).SequenceEqual(["Tools"]) && fol.Sections.Count == 2 && fol.Sections[0] is { IsGroup: true, IsEmpty: true, Name: "Tools" },
            $"New group: Tools, empty, above the rest ({string.Join(" / ", fol.Sections.Select(s => $"{s.Name} {s.Rows.Count}"))})");
        await fol.DropOnGroupCommand.ExecuteAsync(new DropEventArgs { Data = RowOf("lumen-labs/aurora"), Target = fol.Sections.First(s => s.Name == "Tools") });
        var toast = Undo1517();
        Check(log, F("lumen-labs/aurora").Group == "Tools" && fol.Sections.First(s => s.Name == "Tools").Rows.Count == 1 && toast?.Message == "aurora → Tools",
            $"a project dropped on Tools — {toast?.Message}");
        toast?.ActCommand.Execute(null);
        await Until(() => F("lumen-labs/aurora").Group.Length == 0);
        Check(log, F("lumen-labs/aurora").Group.Length == 0, "Undo: in no group again");
        await fol.MoveToGroupAsync(F("lumen-labs/aurora"), "tools");
        await fol.MoveToGroupAsync(F("north-wind/terminal-x"), "Tools");
        Check(log, F("lumen-labs/aurora").Group == "Tools" && github.Following.Groups.Count == 1, "“tools” is the Tools group (no second one)");
        var plus = RowOf("quiet-harbor/tide").GroupOptions.First(o => o.IsNew);
        plus.Pick.Execute(null);
        await Answer1519Async(Task.Delay(400), "Weather");
        await Until(() => F("quiet-harbor/tide").Group == "Weather");
        Check(log, F("quiet-harbor/tide").Group == "Weather" && github.Following.Groups.Select(g => g.Name).SequenceEqual(["Tools", "Weather"])
                   && github.Following.Groups[0].Color != github.Following.Groups[1].Color, "the menu's New group…: Weather, in its own colour");
        var options = RowOf("sea-glass/pebble").GroupOptions;
        Check(log, string.Join(", ", options.Select(o => o.Label)) == "Tools, Weather, No group, New group…" && options.Single(o => o.IsOn).IsNone, "a project's menu: every group, no group, a new one");
        Check(log, string.Join(" / ", fol.Sections.Select(s => $"{s.Name} {s.Rows.Count}")) == "Tools 2 / Weather 1 / Not in a group 2", $"the list: {string.Join(" / ", fol.Sections.Select(s => $"{s.Name} {s.Rows.Count}"))}");

        // tags
        _ = fol.EditTagsCommand.ExecuteAsync(RowOf("lumen-labs/aurora"));
        var tags = await Dialog1411<FollowTagsDialogViewModel>();
        if (tags == null) { Check(log, false, "the tags dialog opens"); return; }
        tags.NewTags = "cli, #Rust; cli";
        tags.SaveCommand.Execute(null);
        await Until(() => F("lumen-labs/aurora").Labels.Count == 2);
        Check(log, F("lumen-labs/aurora").Labels.SequenceEqual(["cli", "Rust"]), $"tags typed: {string.Join(", ", F("lumen-labs/aurora").Labels)}");
        _ = fol.EditTagsCommand.ExecuteAsync(RowOf("north-wind/terminal-x"));
        tags = await Dialog1411<FollowTagsDialogViewModel>();
        Check(log, tags != null && tags.Picks.Select(p => p.Name).SequenceEqual(["cli", "Rust"]) && tags.Picks.All(p => !p.IsOn), "the next project's dialog offers the tags you use");
        if (tags != null)
        {
            tags.ToggleTagCommand.Execute(tags.Picks.First(p => p.Name == "cli"));
            tags.NewTags = "RUST, windows";
            tags.SaveCommand.Execute(null);
        }
        await Until(() => F("north-wind/terminal-x").Labels.Count == 3);
        Check(log, F("north-wind/terminal-x").Labels.SequenceEqual(["cli", "Rust", "windows"]), $"ticked and typed (a tag keeps its spelling): {string.Join(", ", F("north-wind/terminal-x").Labels)}");
        await fol.SetLabelsAsync(F("drift-works/lantern"), ["cli"]);
        var chips = fol.Chips.Select(c => c.Text).ToList();
        Check(log, string.Join(", ", chips) == "Tools, Weather, No group, #cli, #Rust, #windows", $"the chips: {string.Join(", ", chips)}");
        fol.ToggleChipCommand.Execute(fol.Chips.First(c => c.Text == "#cli"));
        Check(log, fol.Rows.Count == 3 && fol.TagFilter == "cli" && fol.LatelyTitle == "Lately · #cli" && fol.IsChipOn, $"#cli: {fol.Rows.Count} projects ({fol.LatelyTitle})");
        fol.ToggleChipCommand.Execute(fol.Chips.First(c => c.Text == "Tools"));
        Check(log, fol.Rows.Count == 2 && fol.Sections.Count == 1 && fol.Sections[0].Name == "Tools" && fol.LatelyTitle == "Lately · Tools · #cli", $"and Tools: {fol.Rows.Count} ({fol.LatelyTitle})");
        Check(log, fol.OnEscape() && !fol.IsChipOn && fol.Rows.Count == 5, "Esc: every project again");
        fol.ToggleChipCommand.Execute(fol.Chips.First(c => c.Kind == "none"));
        Check(log, fol.Rows.Count == 2 && fol.Rows.All(r => r.Follow.Group.Length == 0), "No group: the two in none");
        fol.ShowAllCommand.Execute(null);
        fol.Filter = "#win";
        Check(log, fol.Rows.Count == 1 && fol.Rows[0].FullName == "north-wind/terminal-x", "“#win” looks at the tags");
        fol.Filter = "";

        // rename a tag; take one off every project (Undo)
        var rename = fol.RenameTagCommand.ExecuteAsync(fol.Chips.First(c => c.Text == "#cli"));
        await Answer1519Async(rename, "terminal");
        Check(log, F("lumen-labs/aurora").Labels.SequenceEqual(["terminal", "Rust"]) && F("drift-works/lantern").Labels.SequenceEqual(["terminal"]) && fol.Chips.All(c => c.Text != "#cli"),
            "#cli renamed #terminal, where it was");
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        await fol.RemoveTagCommand.ExecuteAsync(fol.Chips.First(c => c.Text == "#Rust"));
        toast = Undo1517();
        Check(log, github.Following.Items.All(f => !f.Labels.Contains("Rust")) && toast?.Message == "Took #Rust off 2 projects", $"#Rust taken off — {toast?.Message}");
        toast?.ActCommand.Execute(null);
        await Until(() => F("north-wind/terminal-x").Labels.Contains("Rust"));
        Check(log, F("lumen-labs/aurora").Labels.Contains("Rust") && F("north-wind/terminal-x").Labels.Contains("Rust"), "Undo: on them again");

        // notes
        await fol.OpenAsync("sea-glass/pebble");
        var detail = fol.Selected;
        if (detail == null) { Check(log, false, "a project opens"); return; }
        int focus = detail.NoteFocusTick;
        detail.Note = "Try it for the harbour log.\nSecond line.";
        await detail.FlushNoteAsync();
        await Task.Delay(1000);
        Check(log, F("sea-glass/pebble").Note == "Try it for the harbour log.\nSecond line." && RowOf("sea-glass/pebble").NotePreview == "Try it for the harbour log." && RowOf("sea-glass/pebble").HasNote,
            $"a note: kept; its first line in the list ({RowOf("sea-glass/pebble").NotePreview})");
        fol.Filter = "harbour log";
        Check(log, fol.Rows.Count == 1 && fol.Rows[0].FullName == "sea-glass/pebble", "the search finds a note");
        fol.Filter = "";
        await fol.EditNoteCommand.ExecuteAsync(RowOf("sea-glass/pebble"));
        Check(log, fol.Selected?.FullName == "sea-glass/pebble" && fol.Selected.NoteFocusTick == focus + 1, "Note… puts the cursor in it");
        await fol.EditNoteCommand.ExecuteAsync(RowOf("drift-works/lantern"));
        Check(log, fol.Selected?.FullName == "drift-works/lantern", "Note… on another opens that one");

        // a group: fold, move, rename (into another: the two join), delete (Undo)
        var tools = github.FindGroup("Tools")!;
        fol.Sections.First(s => s.Name == "Tools").Fold!.Execute(null);
        await Until(() => tools.Collapsed);
        Check(log, tools.Collapsed && fol.Sections.First(s => s.Name == "Tools") is { IsCollapsed: true, ShowRows: false }, "Tools folded");
        fol.Sections.First(s => s.Name == "Tools").Fold!.Execute(null);
        await Until(() => !tools.Collapsed);
        fol.Sections.First(s => s.Name == "Weather").MoveUp!.Execute(null);
        // the order changes at once; the list is built again after the save
        await Until(() => github.Following.Groups[0].Name == "Weather" && fol.Sections[0].Name == "Weather");
        Check(log, github.Following.Groups.Select(g => g.Name).SequenceEqual(["Weather", "Tools"]) && fol.Sections[0].Name == "Weather", "Weather moved up");
        fol.Sections.First(s => s.Name == "Weather").Rename!.Execute(null);
        await Answer1519Async(Task.Delay(400), "Sea");
        await Until(() => github.FindGroup("Sea") != null);
        Check(log, F("quiet-harbor/tide").Group == "Sea" && github.FindGroup("Weather") == null, "renamed: Sea, its project with it");
        fol.Sections.First(s => s.Name == "Sea").Rename!.Execute(null);
        await Answer1519Async(Task.Delay(400), "tools");
        await Until(() => github.Following.Groups.Count == 1);
        Check(log, github.Following.Groups.Select(g => g.Name).SequenceEqual(["Tools"]) && F("quiet-harbor/tide").Group == "Tools", "renamed as another: the two are one group");
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        fol.Sections.First(s => s.Name == "Tools").Delete!.Execute(null);
        // the group goes at once; the toast comes after the save
        await Until(() => github.Following.Groups.Count == 0 && Undo1517()?.Message.StartsWith("Deleted the group", StringComparison.Ordinal) == true);
        toast = Undo1517();
        Check(log, github.Following.Items.All(f => f.Group.Length == 0) && toast?.Message == "Deleted the group Tools — its 3 projects are in no group now", $"deleted — {toast?.Message}");
        toast?.ActCommand.Execute(null);
        await Until(() => github.Following.Groups.Count == 1);
        Check(log, github.Following.Items.Count(f => f.Group == "Tools") == 3, "Undo: Tools again, with its three");

        // kept, and read back the way they were (once the Undo's save is written)
        await Task.Delay(400);
        await Svc<DataStore>().WaitIdleAsync();
        var json = await Svc<DataStore>().GetSecureAsync("github.following");
        var kept = json == null ? null : JsonSerializer.Deserialize<GitHubFollowing>(json);
        Check(log, kept != null && kept.Groups.Select(g => g.Name).SequenceEqual(["Tools"]) && kept.Items.First(f => f.FullName == "lumen-labs/aurora").Labels.SequenceEqual(["terminal", "Rust"])
                   && kept.Items.First(f => f.FullName == "sea-glass/pebble").Note.StartsWith("Try it", StringComparison.Ordinal), "kept (encrypted): groups, tags, notes");
        // a copy where a project names a group that isn't listed, a group twice, tags to tidy
        var odd = JsonSerializer.Deserialize<GitHubFollowing>(json!)!;
        odd.Groups.Add(new GitHubFollowGroup { Name = " TOOLS ", Color = "" });
        odd.Items[4].Group = "Side projects";
        odd.Items[4].Labels = ["#go", " go ", "", "a  b"];
        await Svc<DataStore>().SetSecureAsync("github.following", JsonSerializer.Serialize(odd));
        await (Task)typeof(GitHubService).GetMethod("LoadFollowingAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(github, null)!;
        Check(log, github.Following.Groups.Select(g => g.Name).SequenceEqual(["Tools", "Side projects"]) && F("drift-works/lantern").Labels.SequenceEqual(["go", "a b"]),
            $"read back tidied: groups {string.Join(", ", github.Following.Groups.Select(g => g.Name))}; tags {string.Join(", ", F("drift-works/lantern").Labels)}");
    }

    // ===== screenshots =====

    private static async Task Look1519Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        await Holidays1519Async();
        var store = Svc<DataStore>();
        if (!store.Run(db => db.Events.Any(e => e.Title == "Harbour meeting")))
            await store.AddAsync(new CalendarEvent { Title = "Harbour meeting", Start = new DateTime(2026, 12, 22, 11, 0, 0), End = new DateTime(2026, 12, 22, 12, 0, 0) });
        await store.AddAsync(new CalendarEvent { Title = "Lantern market", Start = new DateTime(2026, 12, 19), End = new DateTime(2026, 12, 19), IsAllDay = true });
        await store.AddAsync(new CalendarEvent { Title = "Ferry to the island", Start = new DateTime(2026, 12, 29, 8, 30, 0), End = new DateTime(2026, 12, 29, 10, 0, 0) });
        var page = await CalendarPage1519Async(vm, fresh: true);
        page.ViewMode = "Month";
        page.Anchor = new DateTime(2026, 12, 1);
        await Until(() => page.Days.Any(x => x.IsHoliday));
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "calendar-month.png"));
        page.ViewMode = "Week";
        page.Anchor = new DateTime(2026, 12, 24);
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "calendar-week.png"));
        page.ViewMode = "Agenda";
        page.Anchor = new DateTime(2026, 12, 20);
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "calendar-agenda.png"));
        page.ViewMode = "Month";
        page.Anchor = DateTime.Today;
        await Task.Delay(600);
        var d = await OpenManager1519Async(page, Svc<HolidayService>().All.FirstOrDefault(h => h.Name == "Christmas Day"));
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "holidays-manager.png"));
        if (d?.Groups.FirstOrDefault()?.Rows.FirstOrDefault() is { } first)
        {
            d.SelectCommand.Execute(first);
            first.RuleKind = "Easter";
            first.EasterDay = -48;
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "holidays-easter.png"));
            first.RuleKind = "Weekday";
            first.Item.Nth = -1;
            first.Item.Weekday = DayOfWeek.Monday;
            first.Item.Month = 5;
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "holidays-weekday.png"));
        }
        d?.CancelCommand.Execute(null);
        await Task.Delay(400);
        Check(log, File.Exists(Path.Combine(dir, "calendar-month.png")) && File.Exists(Path.Combine(dir, "holidays-manager.png")), "calendar and manager pictures");

        // GitHub → Following with groups, tags and a note
        var github = Svc<GitHubService>();
        // always the same picture: two groups, tags, a note (whatever the GitHub part left)
        List<GitHubFollow> items =
        [
            Follow1519("lumen-labs/aurora", "A small terminal for night owls", "Rust", 1200),
            Follow1519("north-wind/terminal-x", "Tabs, panes and a lighthouse theme", "C#", 830),
            Follow1519("quiet-harbor/tide", "Tide tables, offline", "Python", 95),
            Follow1519("sea-glass/pebble", "A pebble-sized markdown editor", "TypeScript", 410),
            Follow1519("drift-works/lantern", "Lamps for your scripts", "Go", 57)
        ];
        items[0].Group = items[1].Group = "Tools";
        items[2].Group = "Sea";
        items[0].Labels = ["terminal", "Rust"];
        items[1].Labels = ["terminal", "windows"];
        items[3].Note = "Try it for the harbour log.";
        SetFollowing1519(new GitHubFollowing
        {
            Notify = false,
            Groups = [new GitHubFollowGroup { Name = "Tools", Color = "teal" }, new GitHubFollowGroup { Name = "Sea", Color = "sky" }],
            Items = items
        });
        await github.SaveFollowingAsync();
        var (_, fol) = await Page153Async(vm);
        fol.ShowAllCommand.Execute(null);
        await fol.OpenAsync(github.Following.Items.First(f => f.Note.Length > 0).FullName);
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "github-following.png"));
        _ = fol.EditTagsCommand.ExecuteAsync(fol.Rows.First());
        await Dialog1411<FollowTagsDialogViewModel>();
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "github-tags.png"));
        foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
        Check(log, File.Exists(Path.Combine(dir, "github-following.png")), "GitHub pictures");
    }

    // ===== from 1.5.18 =====

    private static async Task V1519BeforeAsync(MainWindowViewModel vm, string dir)
    {
        Directory.CreateDirectory(dir);
        Calm1517();
        vm.Shell!.NavigateTo("Dashboard");
        var store = Svc<DataStore>();
        // the way 1.5.18 kept the projects followed: no groups, no tags
        await store.SetSecureAsync("github.following",
            "{\"Items\":[{\"FullName\":\"lumen-labs/aurora\",\"Watch\":\"releases\",\"Notify\":true,\"Note\":\"An old note\"},{\"FullName\":\"north-wind/terminal-x\",\"Watch\":\"commits\"}],\"Notify\":true,\"Every\":60}");
        await store.AddAsync(new CalendarEvent { Title = "Harbour meeting", Start = new DateTime(2026, 12, 22, 11, 0, 0), End = new DateTime(2026, 12, 22, 12, 0, 0) });
        await store.WaitIdleAsync();
        await store.RunAsync(db => { db.Database.ExecuteSqlRaw("DROP TABLE \"Holidays\""); });
        File.WriteAllText(Path.Combine(dir, "before.txt"), "made");
        Environment.Exit(0);
    }

    private static async Task V1519UpgradeAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        var applied = DatabaseInitializer.AppliedChanges;
        Check(log, applied.Count > 0 && applied.All(a => a.Contains("\"Holidays\"", StringComparison.Ordinal)) && applied.Any(a => a.StartsWith("CREATE TABLE", StringComparison.OrdinalIgnoreCase)),
            $"the database gets the holidays' table, nothing else ({string.Join(" | ", applied)})");
        Calm1517();
        try
        {
            var holidays = Svc<HolidayService>();
            await holidays.LoadAsync();
            Check(log, holidays.IsLoaded && holidays.All.Count == 0, "no holidays at first");
            var page = await CalendarPage1519Async(vm);
            Check(log, !page.HasHolidays && Svc<SettingsService>().Current.ShowHolidays, "the calendar opens; Show holidays is on");
            var list = HolidayCalendar.CountryOf("BG")!.Holidays();
            await holidays.SaveAsync(list);
            Check(log, DbHolidays1519().Count == 15, "Bulgaria's saved");
            var github = Svc<GitHubService>();
            var f = github.FindFollowed("lumen-labs/aurora");
            Check(log, github.Following.Items.Count == 2 && f is { Note: "An old note", Group: "", Labels.Count: 0 } && github.Following.Groups.Count == 0,
                "the projects followed in 1.5.18: as they were, in no group, no tags");
            var (_, fol) = await Page153Async(vm);
            Check(log, fol.Rows.Count == 2 && fol.Sections.Count == 1 && !fol.HasChips && fol.Rows.First(r => r.FullName == "lumen-labs/aurora").NotePreview == "An old note",
                "GitHub → Following shows them, the note in the list");
            Capture(window, Path.Combine(dir, "upgrade.png"));
        }
        catch (Exception ex) { Check(log, false, "threw: " + ex); }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1519u.txt"), log.ToString());
    }
}
#endif
