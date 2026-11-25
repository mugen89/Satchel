#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.5.12 checks (<c>--debug-v1512-test &lt;dir&gt;</c>, <c>--debug-v1512-only part,part</c>): Software's categories
/// of your own (a name typed on an entry makes one, written the same way after; + makes one with its icon and colour; New in
/// an open one; renamed with its entries; deleted with Undo; made again from the names in use; a category kept by its name
/// in 1.5.11 is found), the places entries are for (tags on rows and tiles, a script for another place isn't missing here,
/// one place's entries only — with counts —, new entries for the place shown, in groups by place, the panel's place chips,
/// one place at least), and the dashboard's Scripts widget switch (this computer's place first, another place's scripts run
/// with their files there, All, kept for each computer). Made-up names only (the repo is public).
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V1512TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1900;
        window.Height = 1150;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.HiddenTabs = "";
        settings.Current.AutoLockMinutes = 0;
        settings.Current.LockOnSessionLock = false;
        await Task.Delay(300);
        UiCommands.LinkCatcher = _ => { };
        var windows = new List<string>();
        SoftwareService.WindowCatcher = (command, folder, admin) => windows.Add(command);
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Setting up", () => Setup1512Async(vm, dir, log)),
                         ("Rules", () => { Logic1512(log); return Task.CompletedTask; }),
                         ("Categories", () => Categories1512Async(window, vm, dir, log)),
                         ("Places", () => Places1512Async(window, vm, dir, log)),
                         ("The Scripts widget's places", () => Widget1512Async(window, vm, dir, log)),
                     })
            {
                if (name != "Setting up" && Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v1512-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                File.WriteAllText(Path.Combine(dir, "v1512.txt"), log.ToString());
            }
        }
        finally
        {
            UiCommands.LinkCatcher = null;
            SoftwareService.WindowCatcher = null;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1512.txt"), log.ToString());
    }

    /// <summary>
    /// <c>--debug-v1512-upgrade &lt;dir&gt;</c>: run on a copy of a data folder made by 1.5.11 — the categories' table is added,
    /// the names in use become categories (with their icons), entries keep theirs, the Scripts widget shows the place this
    /// computer is at, and nothing else changes.
    /// </summary>
    private static async Task V1512UpgradeAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.AutoLockMinutes = 0;
        settings.Current.LockOnSessionLock = false;
        UiCommands.LinkCatcher = _ => { };
        SoftwareService.WindowCatcher = (_, _, _) => { };
        try
        {
            var applied = DatabaseInitializer.AppliedChanges;
            Check(log, applied.Any(s => s.Contains("\"SoftwareCategories\"", StringComparison.Ordinal)) && applied.All(s => s.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase)),
                $"the database gets the categories' table — and only new things ({applied.Count} change(s))");
            var store = Svc<DataStore>();
            var before = store.Run(db => db.SoftwareItems.ToList().Select(s => (s.Id, s.Category, s.OnlyAt)).OrderBy(x => x.Id).ToList());
            var page = await Software1510Async(vm);
            var used = page.All.Select(s => s.Category.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(c => c).ToList();
            var made = page.Categories.Select(c => c.Name).OrderBy(c => c).ToList();
            Check(log, used.Count > 0 && made.SequenceEqual(used, StringComparer.CurrentCultureIgnoreCase) && store.Run(db => db.SoftwareCategories.Count()) == used.Count,
                $"the names in use became categories: {string.Join(", ", made)}");
            var utilities = page.CategoryNamed("Utilities");
            Check(log, utilities == null || utilities.Icon == Glyphs.Tools, "with the usual icon for the usual ones");
            await page.FlushAsync();
            var after = store.Run(db => db.SoftwareItems.ToList().Select(s => (s.Id, s.Category, s.OnlyAt)).OrderBy(x => x.Id).ToList());
            Check(log, before.SequenceEqual(after), "every entry keeps its category and its places");
            Check(log, page.PlaceView == null && page.CategoryNames.SequenceEqual(made) && !page.IsGroupedByPlace, "every place shown, grouped by category, the box offers the categories made");

            var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 1200);
            await dash.RefreshAsync();
            if (dash.Widgets.OfType<ScriptsWidget>().FirstOrDefault() is { } widget)
            {
                await dash.RefreshWidgetAsync(widget);
                Check(log, widget.IsEmpty || widget.ShownPlace?.Id == page.ThisPlace?.Id, "the Scripts widget shows the place this computer is at");
            }
            else log.AppendLine("  (no Scripts widget on that dashboard)");
        }
        catch (Exception ex) { Check(log, false, $"the upgrade check threw: {ex}"); }
        finally
        {
            UiCommands.LinkCatcher = null;
            SoftwareService.WindowCatcher = null;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1512-upgrade.txt"), log.ToString());
    }

    private static string Folder1512(string dir) => Path.Combine(dir, "scripts");

    // ===== the entries everything below uses =====

    private static async Task Setup1512Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var home = page.Places.First(p => p.Name == "Home");
        var work = page.Places.First(p => p.Name == "Work");
        if (page.ThisPlace != home) await page.SetThisPlaceCommand.ExecuteAsync(home);
        Check(log, page.Categories.Count == 0 && page.CategoryNames.Count == 0 && page.CategoryFilters.Count == 0,
            "a new Software: no categories yet — the built-in suggestions are gone");

        // a third place: the drift drive
        _ = page.AddPlaceCommand.ExecuteAsync(null);
        var named = await Dialog1411<CategoryDialogViewModel>();
        if (named != null)
        {
            named.Name = "Drift drive";
            named.SetIconCommand.Execute(Glyphs.Lightning);
            named.SetColorCommand.Execute("orange");
            named.SaveCommand.Execute(null);
        }
        // the chips above the list follow once the page has looked again (1.5.14: it can take a moment longer)
        await Until(() => page.Places.Any(p => p.Name == "Drift drive") && page.PlaceChips.Count == 4, 30);
        var drift = page.Places.First(p => p.Name == "Drift drive");
        Check(log, page.Places.Count == 3 && page.ThisPlace == home && page.ShowPlaceChips && page.PlaceChips.Count == 4,
            "three places — Home (this computer), Work, Drift drive — and the places above the list: Every place + each");

        var folder = Folder1512(dir);
        Directory.CreateDirectory(folder);
        string File1512(string name, string text)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllText(path, text);
            return path;
        }
        var hello = File1512("hello.cmd", "@echo off\r\necho Hello from the lighthouse\r\n");
        var tidy = File1512("tidy.cmd", "@echo off\r\necho Tidying the cottage\r\n");
        var bell = File1512("bell.cmd", "@echo off\r\necho The work bell rings\r\nexit /b 0\r\n");
        var driftFile = File1512("drift.cmd", "@echo off\r\necho Drift backup\r\n");
        var shores = File1512("shores.cmd", "@echo off\r\necho Two shores\r\n");

        void Inside(SoftwareItem s, string path)
        {
            s.Path = path;
            s.Flavor = "batch";
            s.RunInWindow = false;
            s.AskBeforeRun = false;
        }
        await Entry1511(page, SoftwareKind.Program, "Moonbeam Editor", s => { s.DetectBy = SoftwareDetect.Hand; s.SetAt(home.Id, a => a.Installed = true); });
        await Entry1511(page, SoftwareKind.Program, "Harbour Charts", s => { s.DetectBy = SoftwareDetect.Hand; s.SetOnlyAt([work.Id]); });
        await Entry1511(page, SoftwareKind.Library, "tidepool", s => { s.Flavor = "pip"; s.DetectBy = SoftwareDetect.Hand; });
        await Entry1511(page, SoftwareKind.Script, "Lighthouse greeting", s => Inside(s, hello));
        await Entry1511(page, SoftwareKind.Script, "Cottage tidy", s => { Inside(s, tidy); s.SetOnlyAt([home.Id]); });
        // Work's own file only (no usual one)
        await Entry1511(page, SoftwareKind.Script, "Work bell", s => { Inside(s, ""); s.SetOnlyAt([work.Id]); s.SetAt(work.Id, a => a.Path = bell); });
        await Entry1511(page, SoftwareKind.Script, "Drift backup", s => { Inside(s, driftFile); s.SetOnlyAt([drift.Id]); });
        // for Home and Work — Work's file isn't on this computer
        await Entry1511(page, SoftwareKind.Script, "Two shores", s =>
        {
            Inside(s, shores);
            s.SetOnlyAt([home.Id, work.Id]);
            s.SetAt(work.Id, a => a.Path = Path.Combine(folder, "at-work", "shores.cmd"));
        });
        // for every place, its file gone
        await Entry1511(page, SoftwareKind.Script, "Lost lantern", s => Inside(s, Path.Combine(folder, "gone-away.cmd")));
        page.Selected = null;
        await Until(() => Item1510(page, "Lighthouse greeting").HereState == SoftwareState.Installed, 30);
        Check(log, page.All.Count == 9, $"nine made-up entries ({page.All.Count})");
    }

    // ===== the rules =====

    private static void Logic1512(StringBuilder log)
    {
        var a = new SoftwarePlace { Id = 101, Name = "Cove", Color = "teal" };
        var b = new SoftwarePlace { Id = 102, Name = "Quay", Color = "sky" };
        var c = new SoftwarePlace { Id = 103, Name = "Reef", Color = "amber" };
        var three = new List<SoftwarePlace> { a, b, c };
        var s = new SoftwareItem { Name = "Probe" };
        Check(log, SoftwareService.PlaceTagsOf(s, three).Count == 0, "for every place: no tags");
        s.SetOnlyAt([102]);
        Check(log, SoftwareService.PlaceTagsOf(s, three) is [{ Name: "Quay", Color: "sky" }], "for one place: its tag, in its colour");
        s.SetOnlyAt([101, 103]);
        Check(log, string.Join(",", SoftwareService.PlaceTagsOf(s, three).Select(t => t.Name)) == "Cove,Reef", "for two: both, in the places' order");
        s.SetOnlyAt([101, 102, 103]);
        Check(log, SoftwareService.PlaceTagsOf(s, three).Count == 0, "every place named one by one is every place: no tags");
        s.SetOnlyAt([101]);
        Check(log, SoftwareService.PlaceTagsOf(s, [a]).Count == 0, "only one place to be at: nothing to tell apart");

        var setting = ScriptsWidget.WithPicked("", "LIGHTHOUSE-PC", "102");
        setting = ScriptsWidget.WithPicked(setting, "QUAY-LAPTOP", "all");
        Check(log, setting == "LIGHTHOUSE-PC=102;QUAY-LAPTOP=all" && ScriptsWidget.PickedFor(setting, "lighthouse-pc") == "102"
                   && ScriptsWidget.PickedFor(setting, "QUAY-LAPTOP") == "all" && ScriptsWidget.PickedFor(setting, "REEF-PC") == null,
            $"the widget's place is kept for each computer: {setting}");
        setting = ScriptsWidget.WithPicked(setting, "LIGHTHOUSE-PC", "103");
        Check(log, setting == "QUAY-LAPTOP=all;LIGHTHOUSE-PC=103", "picked again: the computer's pick changes, the others stay");
        setting = ScriptsWidget.WithPicked(setting, "LIGHTHOUSE-PC", null);
        Check(log, setting == "QUAY-LAPTOP=all", "its own place again: nothing kept for it");
        Check(log, ScriptsWidget.ShownFor("X=102", "X", three, a) == b && ScriptsWidget.ShownFor("X=all", "X", three, a) == null
                   && ScriptsWidget.ShownFor("", "X", three, a) == a && ScriptsWidget.ShownFor("X=999", "X", three, a) == a && ScriptsWidget.ShownFor("X=102", "X", [a], a) == a,
            "shown: the place picked, all, else the place the computer is at (a deleted place, or only one place: that too)");
        Check(log, SoftwareCategory.Same(" Utilities ", "utilities") && !SoftwareCategory.Same("Utilities", "Utility"), "a category name: any case, spaces round it ignored");
        Check(log, SoftwareViewModel.CategoryLook("Backups", 0) == (Glyphs.Save, "teal") && SoftwareViewModel.CategoryLook("Fishing nets", 2).Icon == Glyphs.Tag,
            "the usual categories start with their own icon; others with a tag in the next colour");
    }

    // ===== categories =====

    private static async Task Categories1512Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        page.SelectFilterCommand.Execute(page.AllFilter);
        page.SetPlaceView(null);

        // a name typed on an entry makes a category
        var moon = Item1510(page, "Moonbeam Editor");
        moon.Category = "Utilities";
        await Until(() => page.CategoryNamed("Utilities") != null && page.CategoryFilters.Count == 1, 30);
        var utilities = page.CategoryNamed("Utilities");
        Check(log, utilities is { Icon: var icon, Color: "amber" } && icon == Glyphs.Tools && page.CategoryFilters.Single().Count == 1
                   && page.CategoryFilters.Single().Key == "cat:" + utilities.Id && store.Run(db => db.SoftwareCategories.Count()) == 1,
            "a category typed on an entry is one of yours (saved, with the usual icon and colour for it)");
        var charts = Item1510(page, "Harbour Charts");
        charts.Category = "  utilities";
        await Until(() => charts.Category == "Utilities", 20);
        Check(log, charts.Category == "Utilities" && page.Categories.Count == 1 && page.CategoryFilters.Single().Count == 2,
            $"written another way (“  utilities”): it takes your category's name — still one category, two entries ({charts.Category})");
        Item1510(page, "Lighthouse greeting").Category = "Maintenance";
        await Until(() => page.Categories.Count == 2, 30);
        await page.FlushAsync();
        Check(log, page.CategoryNames.SequenceEqual(["Maintenance", "Utilities"]), $"the category box offers yours only: {string.Join(", ", page.CategoryNames)}");

        // + : a new one, with an icon and colour of your own
        _ = page.NewCategoryCommand.ExecuteAsync(null);
        var dialog = await Dialog1411<CategoryDialogViewModel>();
        if (dialog == null) { Check(log, false, "+ asks for the category's name"); return; }
        dialog.Name = "maintenance";
        dialog.SaveCommand.Execute(null);
        await Task.Delay(200);
        Check(log, dialog.Error == "There's a category with that name already" && !dialog.IsClosing, $"a name you have already (any case) is refused: {dialog.Error}");
        dialog.Name = "Night tools";
        dialog.SetIconCommand.Execute(Glyphs.Terminal);
        dialog.SetColorCommand.Execute("sky");
        dialog.SaveCommand.Execute(null);
        await Until(() => page.CategoryNamed("Night tools") != null, 30);
        var night = page.CategoryNamed("Night tools");
        var nightFilter = page.CategoryFilters.FirstOrDefault(f => ReferenceEquals(f.Payload, night));
        Check(log, night is { Icon: var nIcon, Color: "sky" } && nIcon == Glyphs.Terminal && nightFilter is { Count: 0, Badge: null, ColorKey: "sky" }
                   && page.CategoryNames.Contains("Night tools"),
            "+ makes one: in the side panel straight away (empty, no count), with its icon and colour, and in the category box");
        Check(log, string.Join(",", page.CategoryFilters.Select(f => f.Title)) == "Maintenance,Night tools,Utilities", "the side panel's categories, by name");

        // open it: New makes an entry in it
        page.SelectFilterCommand.Execute(nightFilter);
        Check(log, page.IsCategoryOpen && page.IsEmpty && page.EmptyViewText.StartsWith("Nothing in this category yet", StringComparison.Ordinal), $"open and empty: “{page.EmptyViewText}”");
        await page.New(SoftwareKind.Script);
        var nightScript = page.Selected!;
        nightScript.Name = "Night owl";
        await page.FlushAsync();
        // (the side panel's filters are made again when anything changes: its count is on the new one)
        Check(log, nightScript.Category == "Night tools" && page.CategoryFilters.First(f => f.Payload == night).Count == 1 && page.VisibleCount == 1
                   && page.SelectedFilter.Payload == night,
            "New in an open category: the entry is in it (and it stays open)");
        page.Selected = null;
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "categories.png"));

        // renamed: its entries follow, it stays open
        _ = page.EditCategoryCommand.ExecuteAsync(night);
        var edit = await Dialog1411<CategoryDialogViewModel>();
        if (edit == null) { Check(log, false, "the category opens to change"); return; }
        Check(log, edit.Name == "Night tools" && edit.Icon == Glyphs.Terminal && edit.Color == "sky" && edit.CanDelete, "Name, icon and colour…: as it is, with Delete");
        edit.Name = "Night shift";
        edit.SetColorCommand.Execute("teal");
        edit.SaveCommand.Execute(null);
        await Until(() => night!.Name == "Night shift" && nightScript.Category == "Night shift", 30);
        await page.FlushAsync();
        var savedScript = store.Run(db => db.SoftwareItems.First(x => x.Id == nightScript.Id));
        Check(log, nightScript.Category == "Night shift" && savedScript.Category == "Night shift" && page.SelectedFilter.Payload == night && page.ListTitle == "Night shift"
                   && page.SelectedFilter.ColorKey == "teal" && store.Run(db => db.SoftwareCategories.First(x => x.Id == night!.Id)).Name == "Night shift",
            $"renamed: its entry follows (saved), it stays open with its new name and colour ({page.ListTitle})");

        // deleted (it has an entry: asked first), then Undo
        _ = page.DeleteCategoryCommand.ExecuteAsync(night);
        var sure = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, sure != null && sure.Message.Contains("entry stays", StringComparison.Ordinal), $"deleting one with an entry asks first: {sure?.Message}");
        sure?.ConfirmCommand.Execute(null);
        // done when it says so (its Undo is on the toast)
        await Until(() => toasts.Toasts.Any(t => t.ActionText == "Undo" && t.Message.Contains("Night shift", StringComparison.Ordinal)), 50);
        await page.FlushAsync();
        Check(log, nightScript.Category == "" && store.Run(db => db.SoftwareItems.First(x => x.Id == nightScript.Id)).Category == "" && page.SelectedFilter == page.AllFilter
                   && !page.CategoryNames.Contains("Night shift") && store.Run(db => db.SoftwareCategories.Count()) == 2 && page.All.Contains(nightScript),
            "deleted: its entry stays, without a category; the view goes back to Everything; gone from the box");
        toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && t.Message.Contains("Night shift", StringComparison.Ordinal))?.ActCommand.Execute(null);
        await Until(() => page.CategoryNamed("Night shift") != null && nightScript.Category == "Night shift", 30);
        await page.FlushAsync();
        await Until(() => store.Run(db => db.SoftwareCategories.Count()) == 3, 30);
        Check(log, page.CategoryNamed("Night shift") is { Color: "teal" } && nightScript.Category == "Night shift" && store.Run(db => db.SoftwareCategories.Count()) == 3,
            "Undo: the category is back, on its entry too");

        // the groups in the list have the category's icon and colour
        page.SelectFilterCommand.Execute(page.AllFilter);
        await Task.Delay(300);
        var group = page.Groups.FirstOrDefault(g => g.Title == "Utilities");
        Check(log, group is { HasGlyph: true, Color: "amber" } && group.Glyph == Glyphs.Tools && group.Items.Count == 2 && page.Groups.Last().Title == "No category",
            "the list's groups show their category's icon in its colour (No category last)");

        // made again from the names in use (a backup from before 1.5.12 has none); a view kept by its name (1.5.11) is found
        page.Selected = null;
        await store.DeleteRangeAsync(store.Run(db => db.SoftwareCategories.ToList()));
        Svc<SettingsService>().Current.SoftwareFilter = "cat:Utilities";
        await page.LoadAsync();
        await Until(() => !page.IsLoading, 50);
        var names = string.Join(",", page.Categories.Select(c => c.Name).OrderBy(n => n));
        Check(log, names == "Maintenance,Night shift,Utilities" && store.Run(db => db.SoftwareCategories.Count()) == 3
                   && page.CategoryNamed("Utilities")?.Icon == Glyphs.Tools && page.CategoryNamed("Maintenance")?.Icon == Glyphs.Refresh,
            $"no categories saved: they're made again from the names in use, with their icons ({names})");
        Check(log, page.SelectedFilter.Payload is SoftwareCategory { Name: "Utilities" } && Svc<SettingsService>().Current.SoftwareFilter == page.SelectedFilter.Key,
            $"a view kept by its name (cat:Utilities, as 1.5.11 kept it) opens again — kept by its id now ({Svc<SettingsService>().Current.SoftwareFilter})");
        page.SelectFilterCommand.Execute(page.AllFilter);
    }

    // ===== places =====

    private static async Task Places1512Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var settings = Svc<SettingsService>();
        var toasts = Svc<ToastService>();
        var home = page.Places.First(p => p.Name == "Home");
        var work = page.Places.First(p => p.Name == "Work");
        var drift = page.Places.First(p => p.Name == "Drift drive");
        page.SelectFilterCommand.Execute(page.AllFilter);
        page.SetPlaceView(null);
        page.SetLayoutCommand.Execute("list");
        var greeting = Item1510(page, "Lighthouse greeting");
        var tidy = Item1510(page, "Cottage tidy");
        var bell = Item1510(page, "Work bell");
        var shores = Item1510(page, "Two shores");
        var lost = Item1510(page, "Lost lantern");
        var charts = Item1510(page, "Harbour Charts");

        Check(log, greeting.PlaceTags.Count == 0 && tidy.PlaceTags is [{ Name: "Home" }] && bell.PlaceTags is [{ Name: "Work" }] && shores.PlacesText == "Home · Work"
                   && Item1510(page, "Drift backup").PlaceTags is [{ Name: "Drift drive", Color: "orange" }],
            $"tags say which places each is for (none: every place) — Two shores: {shores.PlacesText}");
        Check(log, bell.HereState == SoftwareState.NotHere && bell.HereText == "Not for Home" && !bell.IsPathMissing && Item1510(page, "Drift backup").HereText == "Not for Home",
            $"a script for other places isn't missing at Home: “{bell.HereText}”");
        Check(log, lost.IsPathMissing && page.MissingFilter.Count == 1, $"Missing here counts the one for every place whose file is gone, not the others ({page.MissingFilter.Count})");
        Check(log, tidy.HereText == "Ready" && shores.HereText == "Ready", "Home's own scripts are ready here");
        await Task.Delay(300);
        int rowTags = FindVisuals<ItemsControl>(window).Count(c => c.IsVisible && c.Name == "places" && c.DataContext is SoftwareItem { HasPlaceTags: true });
        Check(log, rowTags == page.All.Count(s => s.HasPlaceTags), $"the rows show the tags ({rowTags})");
        Capture(window, Path.Combine(dir, "places-rows.png"));

        // only one place's
        page.SelectFilterCommand.Execute(page.ScriptsFilter);
        await Task.Delay(200);
        var chips = page.PlaceChips;
        // the categories part made one more script, for every place
        int extra = page.All.Any(s => s.Name == "Night owl") ? 1 : 0;
        string Counts() => string.Join(" ", chips.Select(c => $"{c.Title}={c.Count}"));
        Check(log, chips[0].IsAll && chips[0].IsSelected && chips[0].Count == 6 + extra && chips.First(c => c.Place == home).Count == 4 + extra
                   && chips.First(c => c.Place == work).Count == 4 + extra && chips.First(c => c.Place == drift).Count == 3 + extra && chips.First(c => c.Place == home).IsHere,
            $"the places above the list count the view's entries for each (scripts here): {Counts()}");
        page.SelectPlaceViewCommand.Execute(chips.First(c => c.Place == work));
        await Task.Delay(300);
        var shown = page.Groups.SelectMany(g => g.Items).ToList();
        Check(log, page.PlaceView == work && shown.Count == 4 + extra && shown.All(s => s.IsFor(work.Id)) && shown.Contains(bell) && !shown.Contains(tidy)
                   && page.ListCaption == $"{4 + extra} entries for Work" && settings.Current.SoftwarePlaceView == work.Id.ToString() && chips.First(c => c.Place == work).IsSelected,
            $"Work's only: {string.Join(", ", shown.Select(s => s.Name))} — “{page.ListCaption}” (kept)");
        Capture(window, Path.Combine(dir, "places-work.png"));
        await page.New(SoftwareKind.Script);
        var made = page.Selected!;
        made.Name = "Quay lamp";
        await page.FlushAsync();
        Check(log, made.OnlyAt == $",{work.Id}," && made.PlaceTags is [{ Name: "Work" }] && page.VisibleCount == 5 + extra, "New while Work is shown: it's for Work");

        // the panel's place chips
        page.Selected = tidy;
        await Task.Delay(200);
        SoftwarePlaceRow Row(SoftwarePlace p) => page.PlaceRows.First(r => r.Place == p);
        Check(log, Row(home).IsFor && !Row(work).IsFor && !Row(drift).IsFor && page.PlacesSummary == "Only Home", $"its places in the panel: {page.PlacesSummary}");
        Row(work).IsFor = true;
        await Task.Delay(100);
        Check(log, tidy.OnlyAt == $",{home.Id},{work.Id}," && page.PlacesSummary == "Home and Work" && tidy.PlacesText == "Home · Work" && page.Groups.SelectMany(g => g.Items).Contains(tidy),
            "Work on: for Home and Work (its tags follow; Work's view shows it now)");
        Row(home).IsFor = false;
        Row(work).IsFor = false;
        await Task.Delay(300);
        Check(log, tidy.OnlyAt == $",{work.Id}," && Row(work).IsFor && toasts.Toasts.Any(t => t.Message.Contains("is for Work only", StringComparison.Ordinal)),
            "the last place can't be switched off (it'd be for every place): it stays, and says why");
        Row(home).IsFor = true;
        Row(drift).IsFor = true;
        await Task.Delay(100);
        Check(log, tidy.OnlyAt == "" && page.PlacesSummary == "Every place" && tidy.PlaceTags.Count == 0, "all three on: for every place (no tags)");
        Row(work).IsFor = false;
        Row(drift).IsFor = false;
        await page.FlushAsync();
        Check(log, tidy.OnlyAt == $",{home.Id}," && Svc<DataStore>().Run(db => db.SoftwareItems.First(x => x.Id == tidy.Id)).OnlyAt == $",{home.Id},", "back to Home only (saved)");
        page.Selected = null;

        // an entry the view hides, opened from elsewhere (a link, the dashboard): every place shown again
        await Software1510Async(vm, tidy.Id);
        await Until(() => page.Selected == tidy, 30);
        Check(log, page.Selected == tidy && page.PlaceView == null && page.Groups.SelectMany(g => g.Items).Contains(tidy),
            "opening an entry that isn't for the place shown shows every place again");
        page.Selected = null;

        // in groups by place
        page.SelectFilterCommand.Execute(page.AllFilter);
        page.ToggleGroupByPlaceCommand.Execute(null);
        await Task.Delay(300);
        var titles = string.Join(" | ", page.Groups.Select(g => g.Title));
        Check(log, page.IsGroupedByPlace && titles == "Home | Work | Drift drive | Home · Work | Every place" && settings.Current.SoftwareGroupBy == "place"
                   && page.Groups.First(g => g.Title == "Work").Items.Contains(charts) && page.Groups[0].Glyph == home.Icon,
            $"in groups by place: {titles}");
        page.SetLayoutCommand.Execute("icons");
        await Task.Delay(500);
        int tileTags = FindVisuals<ItemsControl>(window).Count(c => c.IsVisible && c.Name == "places" && c.DataContext is SoftwareItem { HasPlaceTags: true });
        Check(log, tileTags == page.All.Count(s => s.HasPlaceTags), $"the tiles show the tags too ({tileTags})");
        Capture(window, Path.Combine(dir, "places-groups-tiles.png"));
        page.SetLayoutCommand.Execute("list");
        page.ToggleGroupByPlaceCommand.Execute(null);
        Check(log, !page.IsGroupedByPlace && settings.Current.SoftwareGroupBy == "category", "and back to groups by category");

        // kept: the place shown opens again; a deleted place shows every place
        page.SetPlaceView(drift);
        page.Selected = null;
        await page.LoadAsync();
        await Until(() => !page.IsLoading, 50);
        Check(log, page.PlaceView?.Id == drift.Id && page.PlaceChips.First(c => c.Place?.Id == drift.Id).IsSelected, "the place shown opens again next time");
        page.SetPlaceView(null);
        page.Selected = Item1510(page, "Drift backup");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "places-panel.png"));
        page.Selected = null;
    }

    // ===== the Scripts widget's places =====

    private static async Task Widget1512Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var settings = Svc<SettingsService>();
        var store = Svc<DataStore>();
        var runner = Svc<ScriptRunner>();
        var home = page.Places.First(p => p.Name == "Home");
        var work = page.Places.First(p => p.Name == "Work");
        var me = SoftwareService.ThisComputer;
        var order = new[] { "Lighthouse greeting", "Cottage tidy", "Work bell", "Drift backup", "Two shores", "Quay lamp" }.Select(n => Item1510(page, n).Id).ToList();
        settings.Current.DashboardScripts = "," + string.Join(",", order) + ",";
        settings.Current.DashboardScriptsPlace = "QUAY-LAPTOP=all";
        settings.Current.DashboardScriptsLayout = "tiles";

        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 1200);
        await dash.RefreshAsync();
        if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == "scripts") is { } hidden) dash.ShowWidgetCommand.Execute(hidden);
        var widget = dash.Widgets.OfType<ScriptsWidget>().First();
        await dash.RefreshWidgetAsync(widget);
        await Until(() => widget.Items.Count > 0, 40);
        string Names() => string.Join(", ", widget.Items.Select(t => t.Name));
        Check(log, widget.ShowPlaces && widget.PlaceChips.Count == 4 && widget.ShownPlace?.Id == home.Id && widget.PlaceChips.First(c => c.Place?.Id == home.Id) is { IsSelected: true, IsHere: true },
            "the switch: All and each place — the place this computer is at, picked");
        Check(log, Names() == "Lighthouse greeting, Cottage tidy, Two shores" && widget.Caption == "3 more aren't meant for Home" && widget.Items.All(t => !t.IsAway),
            $"Home's: {Names()} — “{widget.Caption}”");
        await Task.Delay(400);
        FindVisuals<FrameworkElement>(window).FirstOrDefault(f => f.IsVisible && f.DataContext == widget && f is ContentPresenter)?.BringIntoView();
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "widget-home.png"));

        // Work's, with their files at Work
        await widget.SetPlaceCommand.ExecuteAsync(widget.PlaceChips.First(c => c.Place?.Id == work.Id));
        await Until(() => widget.ShownPlace?.Id == work.Id && widget.Items.Count > 0, 40);
        Check(log, Names() == "Lighthouse greeting, Work bell, Two shores, Quay lamp" && widget.Caption == "2 more aren't meant for Work · this computer is at Home"
                   && widget.Items.All(t => t.IsAway && t.Place?.Id == work.Id),
            $"Work's: {Names()} — “{widget.Caption}”");
        Check(log, ScriptsWidget.PickedFor(settings.Current.DashboardScriptsPlace, me) == work.Id.ToString()
                   && ScriptsWidget.PickedFor(settings.Current.DashboardScriptsPlace, "QUAY-LAPTOP") == "all",
            "kept for this computer (another computer's pick stays as it was)");
        var bellTile = widget.Items.First(t => t.Name == "Work bell");
        var shoresTile = widget.Items.First(t => t.Name == "Two shores");
        Check(log, bellTile.FileHere && !bellTile.IsWarning && !shoresTile.FileHere && shoresTile.Status == "Not on this computer" && shoresTile.IsWarning,
            $"files at Work: Work bell's is reachable from here; Two shores' Work file isn't — “{shoresTile.Status}”");
        await widget.RunCommand.ExecuteAsync(bellTile);
        var bellId = bellTile.Id;
        await Until(() => runner.LastOf(bellId) != null, 40);
        var last = runner.LastOf(bellId);
        await Task.Delay(400);
        var saved = store.Run(db => db.SoftwareItems.First(x => x.Id == bellId));
        Check(log, last?.Output.Contains("The work bell rings", StringComparison.Ordinal) == true && last.ExitCode == 0 && saved.At(work.Id)?.RanAt != null && saved.At(home.Id)?.RanAt == null,
            $"run from Work's: with its file at Work, kept for Work ({last?.Status})");
        Capture(window, Path.Combine(dir, "widget-work.png"));

        // All, then this computer's place again (nothing kept for it then)
        await widget.SetPlaceCommand.ExecuteAsync(widget.PlaceChips.First(c => c.Place == null));
        await Until(() => widget.ShownPlace == null && widget.Items.Count == 6, 40);
        Check(log, widget.Items.Count == 6 && widget.Caption == "" && ScriptsWidget.PickedFor(settings.Current.DashboardScriptsPlace, me) == "all" && widget.Items.All(t => t.Place?.Id == home.Id),
            "All: every script picked (they run with this computer's place's files)");
        await widget.SetPlaceCommand.ExecuteAsync(widget.PlaceChips.First(c => c.Place?.Id == home.Id));
        await Until(() => widget.ShownPlace?.Id == home.Id, 40);
        Check(log, widget.ShownPlace?.Id == home.Id && ScriptsWidget.PickedFor(settings.Current.DashboardScriptsPlace, me) == null && settings.Current.DashboardScriptsPlace == "QUAY-LAPTOP=all",
            "Home again: nothing kept for this computer — it shows the place it's at");

        // a place with none of the picked scripts
        var drift = page.Places.First(p => p.Name == "Drift drive");
        settings.Current.DashboardScripts = $",{order[1]},{order[2]},";
        await widget.SetPlaceCommand.ExecuteAsync(widget.PlaceChips.First(c => c.Place?.Id == drift.Id));
        await Until(() => widget.ShownPlace?.Id == drift.Id, 40);
        Check(log, widget.Items.Count == 0 && !widget.IsEmpty && widget.ShowPlaces && widget.Caption.StartsWith("None of the scripts picked are for Drift drive", StringComparison.Ordinal),
            $"a place none of them is for: the switch stays — “{widget.Caption}”");
        settings.Current.DashboardScripts = "," + string.Join(",", order) + ",";
        await widget.SetPlaceCommand.ExecuteAsync(widget.PlaceChips.First(c => c.Place?.Id == home.Id));

        // Choose: which places each is for, beside its name
        widget.ActionCommand.Execute(null);
        var pick = await Dialog1411<SoftwarePickDialogViewModel>();
        Check(log, pick?.AllRows.First(r => r.Name == "Two shores").Line.Contains("For Home, Work", StringComparison.Ordinal) == true
                   && pick.AllRows.First(r => r.Name == "Lighthouse greeting").Line.Contains("For ", StringComparison.Ordinal) == false,
            $"Choose shows the places each is for: {pick?.AllRows.First(r => r.Name == "Two shores").Line}");
        pick?.CancelCommand.Execute(null);
        await Task.Delay(300);
    }
}
#endif
