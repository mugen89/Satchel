#if DEBUG
using System.IO;
using System.Text;
using System.Windows.Media;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 (40): widgets for the tabs that had none — Habits, Meters, Travel, Licences &amp; keys, Home &amp; car, Meals, Highlights,
/// Recently changed and Audiobooks. Made-up names; the audiobook is silent and the player muted.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly string[] Widgets200 = ["habits", "meters", "travel", "licenses", "home", "meals", "highlights", "recent", "audiobooks"];

    /// <summary>The dashboard with the widget on it (from Add widgets), filled in.</summary>
    private static async Task<T> Widget200Async<T>(MainWindowViewModel vm, string key) where T : WidgetViewModel
    {
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 900);
        if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == key) is { } hidden) dash.ShowWidgetCommand.Execute(hidden);
        var widget = dash.Widgets.OfType<T>().First();
        await dash.RefreshWidgetAsync(widget);
        return widget;
    }

    /// <summary>The nine back in Add widgets: the dashboard as it was.</summary>
    private static void WidgetsHide200(DashboardViewModel dash)
    {
        foreach (var w in dash.Widgets.Where(w => Widgets200.Contains(w.Key)).ToList()) dash.HideWidgetCommand.Execute(w);
    }

    private static string? LastToastText200() => Svc<ToastService>().Toasts.LastOrDefault()?.Message;

    private static void UndoLast200() => Svc<ToastService>().Toasts.LastOrDefault(t => t.ActionText == "Undo")?.Action?.Invoke();

    // ===== Habits, Meters, Licences & keys =====

    private static async Task WidgetTrack200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var shell = vm.Shell!;
        var today = DateTime.Today;
        await SplitReset200(vm);
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 900);
        WidgetsHide200(dash);
        await dash.RefreshAsync();
        var waiting = Widgets200.Select(k => dash.HiddenWidgets.FirstOrDefault(w => w.Key == k)).ToList();
        var tabs = string.Join(",", waiting.Select(w => w?.Tab ?? "-"));
        Check(log, waiting.All(w => w != null) && dash.Widgets.All(w => !Widgets200.Contains(w.Key)) && tabs == "Habits,Meters,Travel,Licenses,HomeCar,Meals,Highlights,-,Music",
            $"the nine wait in Add widgets, each stepping aside with its tab ({tabs})");

        // ----- Habits today -----
        await store.RunAsync(db => db.HabitChecks.IgnoreQueryFilters().ExecuteDelete() + db.Habits.IgnoreQueryFilters().ExecuteDelete());
        var habitsEmpty = await Widget200Async<HabitsWidget>(vm, "habits");
        Check(log, habitsEmpty.IsEmpty && !habitsEmpty.IsFreeDay && habitsEmpty.Items.Count == 0, "Habits today with no habits: what it's for, and New habit");
        var stretch = new Habit { Name = "Morning stretch (made-up)", SortOrder = 0 };
        var water = new Habit { Name = "Glasses of water (made-up)", Target = 3, SortOrder = 1, Color = "sky" };
        var paused = new Habit { Name = "Paused one (made-up)", IsPaused = true, SortOrder = 2 };
        foreach (var h in new[] { stretch, water, paused }) await store.AddAsync(h);
        var habits = await Widget200Async<HabitsWidget>(vm, "habits");
        Check(log, habits.Items.Count == 2 && habits.Items[0].Name == stretch.Name && habits.Caption == "0 of 2 done" && !habits.IsEmpty,
            $"Habits today: the two due (not the paused one) — “{habits.Caption}”");
        var row = habits.Items[0];
        await habits.TapCommand.ExecuteAsync(row);
        Check(log, row.IsDone && habits.Caption == "1 of 2 done" && LastToastText200() == "Morning stretch (made-up) — done"
                   && store.Run(db => db.HabitChecks.Count(c => c.HabitId == stretch.Id && c.Day == today)) == 1,
            $"ticked on the dashboard: kept — “{LastToastText200()}”");
        var counted = habits.Items[1];
        await habits.TapCommand.ExecuteAsync(counted);
        Check(log, counted.Count == 1 && !counted.IsDone && counted.Caption == "1 of 3" && counted.CanLess, $"a counted one: once more ({counted.Caption})");
        await habits.LessCommand.ExecuteAsync(counted);
        Check(log, counted.Count == 0 && !counted.CanLess, "− : once fewer");
        await Svc<HabitService>().TapAsync(water, today, 0);
        await Until(() => counted.Count == 1, 30);
        Check(log, counted.Count == 1, "ticked in Habits (or from a reminder): the widget follows");
        await habits.TapCommand.ExecuteAsync(row);
        Check(log, !row.IsDone && habits.Caption == "0 of 2 done", "ticked again: not done after all");
        habits.OpenCommand.Execute(row);
        await Until(() => shell.CurrentPage is HabitsViewModel p && p.Selected?.Id == stretch.Id, 40);
        Check(log, shell.CurrentPage is HabitsViewModel hp && hp.Selected?.Id == stretch.Id, "a click: the habit, in Habits");

        // ----- Meters -----
        await store.RunAsync(db => db.MeterReadings.IgnoreQueryFilters().ExecuteDelete() + db.UtilityMeters.IgnoreQueryFilters().ExecuteDelete());
        var power = new UtilityMeter { Name = "Kitchen power (made-up)", Kind = MeterKind.Electricity, Unit = "kWh", PriceText = "0.25", Currency = "EUR", RemindDay = 1, Color = "amber" };
        var garden = new UtilityMeter { Name = "Garden water (made-up)", Kind = MeterKind.Water, Unit = "m³", Color = "sky", SortOrder = 1 };
        await store.AddAsync(power);
        await store.AddAsync(garden);
        var monthStart = new DateTime(today.Year, today.Month, 1);
        await store.AddAsync(new MeterReading { MeterId = power.Id, Date = monthStart.AddDays(-40), Value = 1000 });
        await store.AddAsync(new MeterReading { MeterId = power.Id, Date = monthStart.AddDays(-10), Value = 1300 });
        await store.AddAsync(new MeterReading { MeterId = garden.Id, Date = today.AddDays(-1), Value = 52.5 });
        var meters = await Widget200Async<MetersWidget>(vm, "meters");
        var first = meters.Items.FirstOrDefault();
        Check(log, meters.Items.Count == 2 && first?.Meter.Id == power.Id && first.IsDue && first.LastText.StartsWith("read ", StringComparison.Ordinal)
                   && first.MonthText.Contains("kWh this month", StringComparison.Ordinal) && !meters.Items[1].IsDue && meters.Items[1].LastText.StartsWith("read yesterday", StringComparison.Ordinal)
                   && meters.Caption == "1 to read",
            $"Meters: the one to read first — “{first?.LastText}”, “{first?.MonthText}”; “{meters.Caption}”");
        meters.ReadCommand.Execute(meters.Items[1]);
        var reading = await Dialog1411<MeterReadingDialogViewModel>();
        Check(log, reading != null && shell.CurrentPage is MetersViewModel mp && mp.Selected?.Id == garden.Id, "Read (due or not): the meter, and its reading to write down");
        reading?.Cancel();

        // ----- Licences & keys -----
        await store.RunAsync(db => db.LicenseKeys.IgnoreQueryFilters().ExecuteDelete());
        var photo = new LicenseKey { Name = "Photo editor (made-up)", Renews = true, RenewMonths = 12, EndsOn = today.AddDays(10), RemindDays = 14, Color = "sky" };
        var antivirus = new LicenseKey { Name = "Old antivirus (made-up)", EndsOn = today.AddDays(-5) };
        var office = new LicenseKey { Name = "Office suite (made-up)", EndsOn = today.AddDays(200) };
        var given = new LicenseKey { Name = "Given away (made-up)", State = LicenseState.GivenAway, EndsOn = today.AddDays(3) };
        var forever = new LicenseKey { Name = "Forever key (made-up)" };
        var longGone = new LicenseKey { Name = "Long gone (made-up)", EndsOn = today.AddDays(-90) };
        foreach (var k in new[] { photo, antivirus, office, given, forever, longGone }) await store.AddAsync(k);
        var keys = await Widget200Async<LicensesWidget>(vm, "licenses");
        var names = string.Join(", ", keys.Items.Select(i => i.Name));
        Check(log, names == "Old antivirus (made-up), Photo editor (made-up), Office suite (made-up)" && keys.Items[0].IsPast && keys.Items[1].IsSoon && !keys.Items[2].IsSoon
                   && keys.Items[1].EndText.EndsWith("in 10 days", StringComparison.Ordinal) && keys.Caption == "5 keys · 2 soon",
            $"Licences & keys: the nearest first — {names}; “{keys.Caption}”");
        keys.OpenCommand.Execute(keys.Items[1]);
        await Until(() => shell.CurrentPage is LicensesViewModel p && p.Selected?.Id == photo.Id, 40);
        Check(log, shell.CurrentPage is LicensesViewModel lp && lp.Selected?.Id == photo.Id, "a click: the key, in Licences & keys");
        dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 600);
        WidgetsHide200(dash);
    }

    // ===== Travel, Home & car, Meals =====

    private static async Task WidgetHome200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var shell = vm.Shell!;
        var today = DateTime.Today;
        await SplitReset200(vm);

        // ----- Next trip -----
        await store.RunAsync(db => db.TripPacks.IgnoreQueryFilters().ExecuteDelete() + db.TripItems.IgnoreQueryFilters().ExecuteDelete() + db.Trips.IgnoreQueryFilters().ExecuteDelete());
        var noTrip = await Widget200Async<TravelWidget>(vm, "travel");
        Check(log, noTrip.IsEmpty && !noTrip.HasNext, "Next trip with none coming: New trip");
        var coast = new Trip
        {
            Name = "Coast walk (made-up)", Place = "Vell", StartsOn = today.AddDays(5), EndsOn = today.AddDays(8), Color = "teal",
            Picture = GalleryImage200(300, 200, Color.FromRgb(20, 110, 130), Color.FromRgb(240, 200, 120), "Coast"),
        };
        var mountain = new Trip { Name = "Mountain week (made-up)", StartsOn = today.AddDays(40), EndsOn = today.AddDays(46), Color = "green" };
        var someday = new Trip { Name = "Someday islands (made-up)" };
        var spring = new Trip { Name = "Last spring (made-up)", StartsOn = today.AddDays(-200), EndsOn = today.AddDays(-195) };
        foreach (var t in new[] { coast, mountain, someday, spring }) await store.AddAsync(t);
        await store.AddAsync(new TripPack { TripId = coast.Id, Text = "Passport", Group = "Documents", IsPacked = true });
        await store.AddAsync(new TripPack { TripId = coast.Id, Text = "Boots", Group = "Clothes" });
        await store.AddAsync(new TripPack { TripId = coast.Id, Text = "Rain jacket", Group = "Clothes" });
        var travel = await Widget200Async<TravelWidget>(vm, "travel");
        Check(log, travel.Next?.Trip.Id == coast.Id && travel.Next.StateText == "In 5 days" && travel.Next.PackText == "1 of 3 packed" && travel.Next.HasPicture
                   && travel.Later.Count == 1 && travel.Later[0].Trip.Id == mountain.Id,
            $"Next trip: “{travel.Next?.Name}” — {travel.Next?.StateText}, {travel.Next?.WhenText}, {travel.Next?.PackText}, its picture; then {travel.Later.FirstOrDefault()?.Name} (no ideas, nothing past)");
        var city = new Trip { Name = "City break (made-up)", StartsOn = today.AddDays(-1), EndsOn = today.AddDays(1), Color = "amber" };
        await store.AddAsync(city);
        await travel.Owner.RefreshWidgetAsync(travel);
        Check(log, travel.Next?.Trip.Id == city.Id && travel.Next.IsNow && travel.Next.StateText == "Day 2 of 3" && !travel.Next.HasPack && travel.Later.Count == 2,
            $"a trip under way comes first: “{travel.Next?.StateText}”, the next two after it");
        travel.OpenCommand.Execute(null);
        await Until(() => shell.CurrentPage is TravelViewModel p && p.Selected?.Id == city.Id, 40);
        Check(log, shell.CurrentPage is TravelViewModel tp && tp.Selected?.Id == city.Id, "a click: the trip, in Travel");

        // ----- Home & car -----
        await store.RunAsync(db => db.HomeLogs.IgnoreQueryFilters().ExecuteDelete() + db.HomeJobs.IgnoreQueryFilters().ExecuteDelete() + db.HomeItems.IgnoreQueryFilters().ExecuteDelete());
        var boiler = new HomeItem { Kind = HomeItemKind.Thing, Name = "Boiler (made-up)" };
        await store.AddAsync(boiler);
        var service = new HomeJob { ItemId = boiler.Id, Kind = HomeJobKind.Service, Title = "Boiler service", EveryMonths = 12, DueOn = today.AddDays(-3) };
        var filter = new HomeJob { ItemId = boiler.Id, Kind = HomeJobKind.Filter, Title = "Filter change", EveryMonths = 6, DueOn = today.AddDays(5) };
        var gutters = new HomeJob { Kind = HomeJobKind.Clean, Title = "Gutters", EveryMonths = 12, DueOn = today.AddDays(120) };
        foreach (var j in new[] { service, filter, gutters }) await store.AddAsync(j);
        var home = await Widget200Async<HomeWidget>(vm, "home");
        Check(log, string.Join(", ", home.Items.Select(r => r.Title)) == "Boiler service, Filter change" && home.Items[0].Due == HomeDue.Late && home.Items[1].Due == HomeDue.Soon
                   && home.Items[0].ForText == "Boiler (made-up)" && home.Caption == "1 late · 1 soon" && !home.HasNextText,
            $"Home & car: the late and the soon ones — “{home.Items.FirstOrDefault()?.DueText}”; “{home.Caption}” (not the gutters, months away)");
        var doing = home.DoneCommand.ExecuteAsync(home.Items[0]);
        var done = await Dialog1411<HomeDoneDialogViewModel>();
        done?.SaveCommand.Execute(null);
        await doing;
        var saved = store.Run(db => db.HomeJobs.First(j => j.Id == service.Id));
        Check(log, done != null && saved.LastDoneOn?.Date == today && saved.DueOn?.Date == today.AddMonths(12) && home.Items.Count == 1 && home.Caption == "1 soon"
                   && LastToastText200()?.StartsWith("Boiler service done — next in a year", StringComparison.Ordinal) == true,
            $"Done (when, the cost): the next date a year on — “{LastToastText200()}”");
        UndoLast200();
        await Until(() => home.Items.Count == 2, 40);
        Check(log, home.Items.Count == 2 && store.Run(db => db.HomeJobs.First(j => j.Id == service.Id)).DueOn?.Date == today.AddDays(-3), "Undo: due as it was");
        foreach (var j in new[] { service, filter })
        {
            j.DueOn = today.AddDays(90 + j.EveryMonths);
            await store.UpdateAsync(j);
        }
        await home.Owner.RefreshWidgetAsync(home);
        Check(log, home.Items.Count == 0 && home.NextText == "Filter change · in 3 months · " + Format.FriendlyDay(today.AddDays(96)) && !home.IsEmpty,
            $"nothing due soon: the next one, said — “{home.NextText}”");

        // ----- Meals -----
        await store.RunAsync(db => db.MealEntries.IgnoreQueryFilters().ExecuteDelete());
        var bake = new MealEntry { Date = today, Slot = MealSlot.Dinner, Title = "Pasta bake (made-up)" };
        var soup = new MealEntry { Date = today, Slot = MealSlot.Lunch, Title = "Lentil soup (made-up)" };
        var pancakes = new MealEntry { Date = today.AddDays(1), Slot = MealSlot.Breakfast, Title = "Pancakes (made-up)" };
        var stew = new MealEntry { Date = today.AddDays(3), Slot = MealSlot.Dinner, Title = "Stew (made-up)" };
        foreach (var m in new[] { bake, soup, pancakes, stew }) await store.AddAsync(m);
        var meals = await Widget200Async<MealsWidget>(vm, "meals");
        Check(log, string.Join(", ", meals.Today.Select(l => l.Title)) == "Lentil soup (made-up), Pasta bake (made-up)" && meals.Tomorrow.Count == 1
                   && meals.Tomorrow[0].Title == "Pancakes (made-up)" && meals.TomorrowTitle == "Tomorrow",
            "Meals: today's in the order of the day, then tomorrow's (not the days after)");
        var pasta = meals.Today[1];
        await meals.ToggleCookedCommand.ExecuteAsync(pasta);
        Check(log, pasta.IsCooked && store.Run(db => db.MealEntries.First(m => m.Id == bake.Id)).IsCooked && LastToastText200() == "Cooked: Pasta bake (made-up)",
            $"ticked: cooked — “{LastToastText200()}”");
        UndoLast200();
        await Until(() => !pasta.IsCooked, 30);
        Check(log, !pasta.IsCooked && !store.Run(db => db.MealEntries.First(m => m.Id == bake.Id)).IsCooked, "Undo: not cooked");
        meals.OpenCommand.Execute(meals.Today[0]);
        var meal = await Dialog1411<MealDialogViewModel>();
        Check(log, meal != null && shell.CurrentPage is MealsViewModel, "a click: the meal, in Meals");
        meal?.Cancel();
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 600);
        WidgetsHide200(dash);
    }

    // ===== Highlights, Recently changed, Audiobooks =====

    private static async Task WidgetMore200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var shell = vm.Shell!;
        var toasts = Svc<ToastService>();
        await SplitReset200(vm);

        // ----- A highlight -----
        await HighlightClean200Async();
        await HighlightSeed200Async();
        var hl = await Widget200Async<HighlightsWidget>(vm, "highlights");
        var seen = new List<string>();
        for (int i = 0; i < 3 && hl.Current != null; i++)
        {
            seen.Add(hl.Current.Key);
            hl.NextCommand.Execute(null);
        }
        var todays = (await Svc<HighlightService>().TodayAsync(DateTime.Today)).Select(r => r.Key).ToList();
        Check(log, hl.CountText == "1 of 3" && seen.Distinct().Count() == 3 && seen.OrderBy(k => k).SequenceEqual(todays.OrderBy(k => k)),
            $"A highlight: one of the day's three — the same as on Today ({hl.CountText}, Next goes round)");
        var current = hl.Current!;
        bool starred = current.IsStarred;
        await hl.StarCommand.ExecuteAsync(null);
        Check(log, current.IsStarred != starred && LastToastText200() == (starred ? "Not starred any more" : "Starred — it comes back sooner"),
            $"the star: “{LastToastText200()}” (it was {(starred ? "" : "not ")}starred)");
        await hl.StarCommand.ExecuteAsync(null);
        Check(log, current.IsStarred == starred, "and back");
        await hl.RestCommand.ExecuteAsync(null);
        Check(log, current.IsResting && hl.CountText == "1 of 2" && hl.Current != current, $"Not again: it's put to rest, the next one shows ({hl.CountText})");
        UndoLast200();
        await Until(() => hl.CountText.EndsWith("of 3", StringComparison.Ordinal), 30);
        Check(log, hl.Current == current && !current.IsResting && hl.CountText.EndsWith("of 3", StringComparison.Ordinal), "Undo: back");
        hl.OpenCommand.Execute(null);
        await Until(() => shell.CurrentPage is not DashboardViewModel, 40);
        Check(log, shell.SelectedItem?.Key == HighlightMath.PageOf(current.Kind), $"a click on its source: where it's kept ({shell.SelectedItem?.Key})");

        // ----- Recently changed -----
        await store.ClearRecentAsync();
        var task = new TaskItem { Title = "Fix the gate latch (made-up)" };
        await store.AddAsync(task);
        await Task.Delay(20);
        var note = new Note { Title = "Paint colours (made-up)" };
        await store.AddAsync(note);
        // as quick capture tells the pages (Tasks may be loaded already, from an earlier test: it catches up as it opens)
        shell.OutsideChange("Tasks", "Notes");
        var recent = await Widget200Async<RecentWidget>(vm, "recent");
        Check(log, recent.Items.Count == 2 && recent.Items[0].Title == "Paint colours (made-up)" && recent.Items[1].Title == "Fix the gate latch (made-up)"
                   && recent.Items[1].Detail == "task · Tasks · new" && recent.Items[0].When == Format.Time(recent.Items[0].Row.ChangedAt),
            $"Recently changed: the newest first — “{recent.Items.FirstOrDefault()?.Title}”, “{recent.Items.ElementAtOrDefault(1)?.Detail}”");
        recent.OpenCommand.Execute(recent.Items[1]);
        await Until(() => shell.SelectedItem?.Key == "Tasks" && shell.GetPage<TasksViewModel>("Tasks")?.Detail?.Task.Id == task.Id, 100);
        var tasksPage = shell.GetPage<TasksViewModel>("Tasks");
        Check(log, tasksPage?.Detail?.Task.Id == task.Id,
            "a click: the task, in Tasks" + (tasksPage?.Detail?.Task.Id == task.Id ? "" : $" [{shell.SelectedItem?.Key}; open: {tasksPage?.Detail?.Task.Title ?? "nothing"}]"));

        // ----- Continue listening (silent files; the player muted) -----
        var m = Svc<MusicService>();
        var books = Svc<AudiobookService>();
        try
        {
            await BooksClean200Async();
            m.Stop();
            var core = await Muted1515Async();
            Check(log, core?.IsMuted == true, "the player's browser is muted (and the books' files are silent)");
            if (core?.IsMuted != true) return;
            var salt = await books.AddAsync(BkFolder200(dir, Path.Combine("widget", "Mira Lane - The Salt Road"), ("01 Arrival.wav", 30), ("02 The Harbour.wav", 30)));
            var leaves = await books.AddAsync(BkFolder200(dir, Path.Combine("widget", "Ada Brook - New Leaves"), ("01 One.wav", 5)));
            var ended = await books.AddAsync(BkFolder200(dir, Path.Combine("widget", "Tom Reed - All Done"), ("01 End.wav", 5)));
            if (salt == null || leaves == null || ended == null) { Check(log, false, "the books weren't added"); return; }
            salt.Part = 1;
            salt.Position = 12;
            salt.LastPlayedAt = DateTime.Now.AddHours(-2);
            await store.UpdateAsync(salt);
            ended.FinishedAt = DateTime.Now.AddDays(-1);
            ended.LastPlayedAt = DateTime.Now.AddDays(-1);
            await store.UpdateAsync(ended);
            var far = new Audiobook
            {
                Title = "Far Shore (made-up)", Location = Path.Combine(dir, "books200", "nowhere", "Far Shore"), ContentsJson = salt.ContentsJson,
                LastPlayedAt = DateTime.Now.AddDays(-3), Position = 5,
            };
            await store.AddAsync(far);
            var listen = await Widget200Async<AudiobooksWidget>(vm, "audiobooks");
            var card = listen.Items.FirstOrDefault();
            Check(log, string.Join(", ", listen.Items.Select(c => c.Title)) == "The Salt Road, Far Shore (made-up)" && card != null && card.Progress > 0.6 && card.Progress < 0.8
                       && card.ProgressText.EndsWith(" left", StringComparison.Ordinal),
                $"Continue listening: the books on the go, the latest first (not one not started, nor one finished) — “{card?.ProgressText}”");
            if (card == null) return;
            listen.PlayCommand.Execute(card);
            await Until(() => m.IsPlaying && m.PlayingBook?.Id == salt.Id && m.Position > 12.2, 120);
            listen.OnClock(DateTime.Now);
            var pageState = MainWindow.MusicHost is { } ph ? await ph.EvalAsync("decoded() + ' ' + v.src") : "no host";
            Check(log, m.PlayingBook?.Id == salt.Id && m.Current?.BookPart == 1 && m.Position >= 12 && card.IsPlaying,
                $"▶: it goes on where it stopped (its second file, {m.Position:0.0} s)" + (m.IsPlaying ? "" : $" [playing {m.IsPlaying}, book {m.PlayingBook?.Id}/{salt.Id}, file {m.Current?.BookPart}; page {pageState}]"));
            listen.PlayCommand.Execute(card);
            Check(log, !m.IsPlaying && !card.IsPlaying, "again: paused");
            m.Stop();
            var farCard = listen.Items.First(c => c.Book.Id == far.Id);
            toasts.Toasts.Clear();
            listen.PlayCommand.Execute(farCard);
            Check(log, !farCard.IsHere && LastToastText200() == "“Far Shore (made-up)” isn't on this computer — is the drive plugged in?" && !m.IsPlaying,
                $"one whose files aren't here: “{LastToastText200()}”");
            listen.OpenCommand.Execute(card);
            await Until(() => shell.CurrentPage is MusicViewModel mu && mu.Books.Open?.Book.Id == salt.Id, 50);
            Check(log, shell.CurrentPage is MusicViewModel music && music.Books.Open?.Book.Id == salt.Id, "a click: the book, in Audiobooks");
        }
        finally
        {
            m.Stop();
            var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 600);
            WidgetsHide200(dash);
        }
    }

    // ===== how they look =====

    private static async Task WidgetLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 900);
        // only the nine, for the picture (the others come back after)
        var others = dash.Widgets.Where(w => !Widgets200.Contains(w.Key)).ToList();
        try
        {
            await SplitReset200(vm);
            foreach (var w in others) dash.HideWidgetCommand.Execute(w);
            foreach (var key in Widgets200)
                if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == key) is { } hidden) dash.ShowWidgetCommand.Execute(hidden);
            await dash.RefreshAsync();
            Svc<ToastService>().Toasts.Clear();
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "widgets-new.png"));
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "widgets-new-dark.png"));
            Check(log, Widgets200.All(k => dash.Widgets.Any(w => w.Key == k)), "pictures: widgets-new, widgets-new-dark");
        }
        finally
        {
            settings.Theme = theme;
            WidgetsHide200(dash);
            foreach (var w in others)
                if (dash.HiddenWidgets.Contains(w)) dash.ShowWidgetCommand.Execute(w);
        }
    }
}
#endif
