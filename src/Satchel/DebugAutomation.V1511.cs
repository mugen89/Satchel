#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.5.11 checks (<c>--debug-v1511-test &lt;dir&gt;</c>, <c>--debug-v1511-only part,part</c>): Software's icons and
/// pictures (from an image, from a program, Satchel's icons on a colour, dropped on the icon, back to the usual), the tiles
/// view and its sizes, licence tags and download links (the browser is caught), lists of what a task needs (made, ticked,
/// grouped by what's missing here, installing what's missing — the window is caught —, checked, notes, copied, renamed,
/// deleted with Undo, search, Markdown, privacy), "Change" for this computer's place, and the dashboard's Scripts widget
/// (chosen in order, tiles and rows, a run from it shown in Software and the other way round, Stop, asking first, a missing
/// file). Made-up names only (the repo is public).
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V1511TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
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
        var links = new List<string>();
        UiCommands.LinkCatcher = url => links.Add(url);
        var windows = new List<string>();
        SoftwareService.WindowCatcher = (command, folder, admin) => windows.Add((admin ? "[admin] " : "") + command);
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Setting up", () => Setup1511Async(vm, dir, log)),
                         ("Icons and pictures", () => Icons1511Async(window, vm, dir, log)),
                         ("Tiles", () => Tiles1511Async(window, vm, dir, log)),
                         ("Licences and download links", () => Licence1511Async(window, vm, dir, log, links)),
                         ("Lists", () => Lists1511Async(window, vm, dir, log, windows)),
                         ("This computer's place", () => Place1511Async(window, vm, log)),
                         ("The Scripts widget", () => Widget1511Async(window, vm, dir, log, windows)),
                     })
            {
                // the entries are made first, whatever runs
                if (name != "Setting up" && Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v1511-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                File.WriteAllText(Path.Combine(dir, "v1511.txt"), log.ToString());
            }
        }
        finally
        {
            UiCommands.LinkCatcher = null;
            SoftwareService.WindowCatcher = null;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1511.txt"), log.ToString());
    }

    /// <summary>
    /// <c>--debug-v1511-upgrade &lt;dir&gt;</c>: run on a copy of a data folder made by 1.5.10 — its Software opens in 1.5.11 with
    /// the new columns empty and the lists' table there; an old entry takes a licence, a link and an icon; Check everything
    /// here gives 1.5.10's 32 px program icons a sharper one; the Scripts widget reads the old scripts.
    /// </summary>
    private static async Task V1511UpgradeAsync(MainWindow window, MainWindowViewModel vm, string dir)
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
            var page = await Software1510Async(vm);
            var store = Svc<DataStore>();
            int n = page.All.Count;
            Check(log, n >= 7 && page.All.All(s => s.Glyph == "" && s.Color == "" && s.License == "" && s.DownloadUrl == "" && s.Picture == null && !s.HasOwnLook),
                $"1.5.10's entries open in 1.5.11 ({n}), with none of the new things set");
            Check(log, page.Lists.Count == 0 && store.Run(db => db.SoftwareLists.Count()) == 0 && page.ThisPlace != null, "the lists' table is there, empty; this computer's place is kept");
            var s = page.All.First(x => x.IsScript);
            s.License = "free";
            s.DownloadUrl = "example.org/upgrade";
            s.Glyph = Glyphs.Terminal;
            s.Color = "sky";
            await page.FlushAsync();
            var saved = store.Run(db => db.SoftwareItems.First(x => x.Id == s.Id));
            Check(log, saved.License == "free" && saved.DownloadUrl == "example.org/upgrade" && saved.Glyph == Glyphs.Terminal && saved.Color == "sky",
                "an old entry takes a licence, a download link and an icon (saved)");
            var list = new SoftwareList { Name = "Upgrade check" };
            list.SetItems(page.All.Take(3).Select(x => x.Id));
            await store.AddAsync(list);
            Check(log, store.Run(db => db.SoftwareLists.First(l => l.Id == list.Id)).ItemIds.Count == 3, "a list of old entries is kept");

            var icons = page.All.Where(x => x.HasIcon && x.DetectBy == SoftwareDetect.WindowsList).ToList();
            var before = icons.ToDictionary(x => x.Id, x => SoftwareService.IconPixels(x.Icon));
            await page.CheckAllCommand.ExecuteAsync(null);
            await page.FlushAsync();
            var after = icons.ToDictionary(x => x.Id, x => SoftwareService.IconPixels(x.Icon));
            log.AppendLine($"  (program icons before → after Check everything here: {string.Join(", ", icons.Select(x => $"{before[x.Id]}→{after[x.Id]}"))})");
            Check(log, icons.All(x => after[x.Id] >= before[x.Id]) && icons.Any(x => before[x.Id] < 64 && after[x.Id] >= 64 && x.HereState == SoftwareState.Installed) || icons.All(x => before[x.Id] >= 64),
                "Check everything here gives 1.5.10's 32 px program icons a sharper one (64 px)");

            var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 1200);
            await dash.RefreshAsync();
            if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == "scripts") is { } hidden) dash.ShowWidgetCommand.Execute(hidden);
            var widget = dash.Widgets.OfType<ScriptsWidget>().First();
            settings.Current.DashboardScripts = "," + string.Join(",", page.All.Where(x => x.IsScript).Select(x => x.Id)) + ",";
            await dash.RefreshWidgetAsync(widget);
            Check(log, widget.Items.Count == page.All.Count(x => x.IsScript && x.IsFor(page.ThisPlace!.Id)), $"the Scripts widget reads the old scripts ({widget.Items.Count})");
        }
        catch (Exception ex) { Check(log, false, $"the upgrade check threw: {ex}"); }
        finally
        {
            UiCommands.LinkCatcher = null;
            SoftwareService.WindowCatcher = null;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1511-upgrade.txt"), log.ToString());
    }

    /// <summary>A plain picture (a coloured rectangle with a lighter square in it).</summary>
    private static byte[] Png1511(int width, int height, Color color)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, width, height));
            dc.DrawRectangle(Brushes.White, null, new Rect(width / 4.0, height / 4.0, width / 2.0, height / 2.0));
        }
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private static async Task<SoftwareItem> Entry1511(SoftwareViewModel page, SoftwareKind kind, string name, Action<SoftwareItem> set)
    {
        await page.New(kind);
        var s = page.Selected!;
        s.Name = name;
        set(s);
        await page.FlushAsync();
        return s;
    }

    // ===== the entries everything below uses =====

    private static async Task Setup1511Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var home = page.Places.First(p => p.Name == "Home");
        var work = page.Places.First(p => p.Name == "Work");
        if (page.ThisPlace != home) await page.SetThisPlaceCommand.ExecuteAsync(home);
        var folder = Path.Combine(dir, "scripts");
        Directory.CreateDirectory(folder);
        string File1511(string name, string text)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllText(path, text);
            return path;
        }
        var hello = File1511("hello.cmd", "@echo off\r\necho Hello from the lighthouse\r\necho Second line %1\r\nexit /b 3\r\n");
        var tide = File1511("tide.ps1", "Write-Output 'Tide report'\nexit 0\n");
        var slow = File1511("slow.cmd", "@echo off\r\necho started\r\nping -n 40 127.0.0.1 >nul\r\necho never shown\r\n");
        var night = File1511("night.cmd", "@echo off\r\necho The night watch\r\n");
        var bell = File1511("bell.cmd", "@echo off\r\necho The work bell\r\n");

        await Entry1511(page, SoftwareKind.Program, "Moonbeam Editor", s =>
        {
            s.Purpose = "A made-up editor that isn't installed";
            s.Category = "Utilities";
            s.WingetId = "Moonbeam.Editor";
            s.DetectBy = SoftwareDetect.WindowsList;
            s.SetAt(home.Id, a => a.Installed = false);
        });
        await Entry1511(page, SoftwareKind.Program, "Harbour Charts", s =>
        {
            s.Purpose = "Draws the harbour's charts";
            s.Category = "Utilities";
            s.DetectBy = SoftwareDetect.Hand;
            s.SetAt(home.Id, a => a.Installed = true);
        });
        await Entry1511(page, SoftwareKind.Library, "tidepool", s =>
        {
            s.Flavor = "pip";
            s.DetectBy = SoftwareDetect.Hand;
            s.SetAt(home.Id, a => a.Installed = true);
        });
        await Entry1511(page, SoftwareKind.Library, "gullwing", s =>
        {
            s.Flavor = "pip";
            s.DetectBy = SoftwareDetect.Hand;
            s.SetAt(home.Id, a => a.Installed = false);
        });
        void Inside(SoftwareItem s, string path, string flavor)
        {
            s.Path = path;
            s.Flavor = flavor;
            s.RunInWindow = false;
            s.AskBeforeRun = false;
        }
        await Entry1511(page, SoftwareKind.Script, "Lighthouse greeting", s => { Inside(s, hello, "batch"); s.Purpose = "Says hello and ends with code 3"; s.Arguments = "tonight"; s.Category = "Maintenance"; });
        await Entry1511(page, SoftwareKind.Script, "Tide report", s => Inside(s, tide, "powershell"));
        await Entry1511(page, SoftwareKind.Script, "Slow tide", s => Inside(s, slow, "batch"));
        await Entry1511(page, SoftwareKind.Script, "Night watch", s => { s.Path = night; s.Flavor = "batch"; s.RunInWindow = true; s.AskBeforeRun = true; });
        await Entry1511(page, SoftwareKind.Script, "Work bell", s => { Inside(s, bell, "batch"); s.SetOnlyAt([work.Id]); });
        await Entry1511(page, SoftwareKind.Script, "Lost lantern", s => Inside(s, Path.Combine(folder, "gone-away.cmd"), "batch"));
        page.Selected = null;
        await Until(() => page.All.First(x => x.Name == "Lighthouse greeting").HereState == SoftwareState.Installed, 30);
        Check(log, page.All.Count == 10 && page.ThisPlace == home, $"ten made-up entries at Home ({page.All.Count})");
    }

    // ===== icons and pictures =====

    private static async Task Icons1511Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var pngPath = Path.Combine(dir, "lantern.png");
        File.WriteAllBytes(pngPath, Png1511(320, 200, Color.FromRgb(0x0F, 0x94, 0x88)));
        var picture = SoftwareService.PictureFromFile(pngPath);
        var size = ImageService.PixelSize(picture);
        Check(log, picture != null && size is { Width: 256, Height: 160 }, $"a picture from an image, made at most 256 px ({size})");
        var exe = Environment.ProcessPath!;
        var fromExe = SoftwareService.PictureFromFile(exe);
        Check(log, fromExe != null && SoftwareService.IconPixels(fromExe) == 96, $"from a program: the icon inside it, at 96 px ({SoftwareService.IconPixels(fromExe)})");
        Check(log, SoftwareService.IconPixels(SoftwareService.IconPng(exe)) == 64, "programs' own icons are read at 64 px now (32 in 1.5.10) — sharp on the tiles");
        var txt = Path.Combine(dir, "notes.txt");
        File.WriteAllText(txt, "nothing to see");
        Check(log, SoftwareService.PictureFromFile(txt) == null && SoftwareService.PictureFromFile(Path.Combine(dir, "nowhere.png")) == null,
            "a text file, or no file: no picture");

        var s = Item1510(page, "Harbour Charts");
        page.Selected = s;
        Check(log, s.IconMode == "kind" && !s.HasOwnLook, $"before: its kind's icon ({s.IconMode})");
        _ = page.ChangeIconCommand.ExecuteAsync(s);
        var dialog = await Dialog1411<SoftwareIconDialogViewModel>();
        if (dialog == null) { Check(log, false, "the icon dialog opened"); return; }
        bool used = dialog.UseFile(pngPath);
        Check(log, used && dialog.HasPicture && dialog.Preview.IconMode == "picture" && dialog.Problem.Length == 0, "the dialog: a picture chosen shows at once");
        bool bad = dialog.UseFile(txt);
        Check(log, !bad && dialog.HasPicture && dialog.Problem.Length > 0, $"a file without a picture says so and keeps the picture: “{dialog.Problem}”");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "icon-dialog.png"));
        dialog.SetGlyphCommand.Execute(Glyphs.Lightning);
        dialog.SelectedColor = "rose";
        Check(log, !dialog.HasPicture && dialog.Preview.IconMode == "glyph" && dialog.Preview.TileGlyph == Glyphs.Lightning && dialog.SelectedGlyph == Glyphs.Lightning,
            "one of Satchel's icons takes the picture's place, on the colour picked");
        dialog.SaveCommand.Execute(null);
        await Until(() => s.HasGlyph, 30);
        Check(log, s.Glyph == Glyphs.Lightning && s.Color == "rose" && !s.HasPicture && s.IconMode == "glyph", "saved on the entry: the icon and its colour");
        await page.FlushAsync();
        var store = Svc<DataStore>();
        var saved = store.Run(db => db.SoftwareItems.First(x => x.Id == s.Id));
        Check(log, saved.Glyph == Glyphs.Lightning && saved.Color == "rose", "and in the database");

        // dropped on the icon in the panel
        Check(log, page.SetPictureFromFile(s, pngPath) && s.IconMode == "picture" && ImageService.PixelSize(s.Picture) is { Width: 256 }, "a picture dropped on its icon: that's its icon now");
        Check(log, !page.SetPictureFromFile(s, txt) && s.HasPicture, "a file without one changes nothing");
        await page.FlushAsync();
        Check(log, store.Run(db => db.SoftwareItems.First(x => x.Id == s.Id)).Picture is { Length: > 100 }, "the picture is kept (encrypted, with the entry)");

        // back to the usual
        _ = page.ChangeIconCommand.ExecuteAsync(s);
        dialog = await Dialog1411<SoftwareIconDialogViewModel>();
        dialog?.UsualCommand.Execute(null);
        dialog?.SaveCommand.Execute(null);
        await Until(() => !s.HasOwnLook, 30);
        Check(log, !s.HasPicture && !s.HasGlyph && !s.HasColor && s.IconMode == "kind", "“Its usual icon”: no picture, icon or colour of your own");

        // a few with a look of their own for the pictures below
        Item1510(page, "Lighthouse greeting").Picture = picture;
        var moon = Item1510(page, "Moonbeam Editor");
        moon.Glyph = Glyphs.Pen;
        moon.Color = "amber";
        Item1510(page, "Tide report").Glyph = Glyphs.Drop;
        Item1510(page, "Tide report").Color = "sky";
        Item1510(page, "Night watch").Color = "slate";
        Item1510(page, "Harbour Charts").Picture = Png1511(96, 96, Color.FromRgb(0xC2, 0x6A, 0x04));
        await page.FlushAsync();
        page.Selected = Item1510(page, "Lighthouse greeting");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "icons.png"));
    }

    // ===== tiles =====

    private static async Task Tiles1511Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var settings = Svc<SettingsService>();
        page.SelectFilterCommand.Execute(page.AllFilter);
        page.Selected = null;
        page.SetLayoutCommand.Execute("icons");
        await Task.Delay(500);
        List<Button> Tiles() => FindVisuals<Button>(window).Where(b => b.IsVisible && b.Name == "tile" && b.DataContext is SoftwareItem).ToList();
        var tiles = Tiles();
        Check(log, page.IsIconView && settings.Current.SoftwareLayout == "icons" && tiles.Count == page.VisibleCount,
            $"tiles: one for each entry ({tiles.Count} of {page.VisibleCount}), remembered");
        Check(log, tiles.All(t => Math.Abs(t.ActualWidth - 112) < 1), $"medium tiles are 112 px wide ({string.Join(", ", tiles.Select(t => t.ActualWidth).Distinct())})");
        int runs = FindVisuals<Button>(window).Count(b => b.IsVisible && b.Name == "run" && b.DataContext is SoftwareItem { IsScript: true });
        Check(log, runs == page.All.Count(x => x.IsScript), $"a script's tile has its Run button ({runs})");
        page.SetTileSizeCommand.Execute("large");
        await Task.Delay(400);
        Check(log, settings.Current.SoftwareTileSize == "large" && Tiles().All(t => Math.Abs(t.ActualWidth - 140) < 1) && page.TileIconSize == 64, "large: 140 px, 64 px icons");
        page.SetTileSizeCommand.Execute("small");
        await Task.Delay(400);
        Check(log, Tiles().All(t => Math.Abs(t.ActualWidth - 88) < 1) && page.IsSmallTiles, "small: 88 px");
        page.SetTileSizeCommand.Execute("medium");
        page.Selected = Item1510(page, "Lighthouse greeting");
        await Task.Delay(500);
        var accent = ((SolidColorBrush)Application.Current.FindResource("AccentSubtleBrush")).Color;
        bool Marked(Button t) => t.Background is SolidColorBrush b && b.Color == accent;
        var marked = Tiles().Where(Marked).Select(t => ((SoftwareItem)t.DataContext).Name).ToList();
        Check(log, marked.SequenceEqual(["Lighthouse greeting"]), $"only the open entry's tile is marked ({string.Join(", ", marked)})");
        Capture(window, Path.Combine(dir, "tiles.png"));
        page.SetLayoutCommand.Execute("list");
        await Task.Delay(400);
        int rows = FindVisuals<Button>(window).Count(b => b.IsVisible && b.Name == "row" && b.DataContext is SoftwareItem);
        Check(log, !page.IsIconView && Tiles().Count == 0 && rows == page.VisibleCount, $"back to rows ({rows})");
    }

    // ===== licences and download links =====

    private static async Task Licence1511Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log, List<string> links)
    {
        var page = await Software1510Async(vm);
        page.SelectFilterCommand.Execute(page.AllFilter);
        var harbour = Item1510(page, "Harbour Charts");
        var moon = Item1510(page, "Moonbeam Editor");
        var tidepool = Item1510(page, "tidepool");
        harbour.License = "opensource";
        tidepool.License = "opensource";
        moon.License = "subscription";
        await page.FlushAsync();
        await Task.Delay(200);
        Check(log, harbour.LicenseName == "Open source" && harbour.LicenseColor == "teal" && moon.LicenseName == "Subscription" && Item1510(page, "gullwing").LicenseName == "",
            "a licence tag: Open source, Subscription… (none said: no tag)");
        var filters = page.LicenseFilters.Select(f => $"{f.Title} {f.Count}").ToList();
        Check(log, filters.SequenceEqual(["Open source 2", "Subscription 1"]), $"the side panel lists the licences in use: {string.Join(" · ", filters)}");
        page.SelectFilterCommand.Execute(page.LicenseFilters.First(f => f.Key == "lic:opensource"));
        var shown = page.Groups.SelectMany(g => g.Items).ToList();
        Check(log, shown.Count == 2 && shown.All(x => x.License == "opensource") && page.ListTitle == "Open source", "Open source shows just those");
        page.SelectFilterCommand.Execute(page.AllFilter);
        page.Search = "subscription";
        Check(log, page.VisibleCount == 1 && page.Groups[0].Items[0] == moon, "search finds the licence too");
        page.Search = "";
        await Task.Delay(400); // the rows made again are laid out
        int tags = FindVisuals<ContentControl>(window).Count(c => c.IsVisible && c.Name == "license" && c.DataContext is SoftwareItem { HasLicense: true });
        Check(log, tags == 3, $"the rows show the tag ({tags})");

        // a download link: Install opens it when there's no command
        page.Selected = harbour;
        await Task.Delay(200);
        Check(log, !page.CanInstall && page.InstallButtonText == "Install", "no install command, no link: Install is off");
        harbour.DownloadUrl = "example.org/harbour-charts/download";
        await Until(() => page.CanInstall, 20);
        Check(log, page.CanInstall && page.InstallButtonText == "Download" && page.InstallTip.Contains("download link", StringComparison.Ordinal), $"with a download link: “{page.InstallButtonText}”");
        links.Clear();
        await page.InstallCommand.ExecuteAsync(harbour);
        Check(log, links.SingleOrDefault() == "https://example.org/harbour-charts/download", $"it opens the link in the browser (caught here): {links.FirstOrDefault()}");
        links.Clear();
        page.OpenDownloadCommand.Execute(null);
        Check(log, links.Count == 1, "and the Download button beside the link");
        moon.DownloadUrl = "https://example.org/moonbeam";
        page.Selected = moon;
        await Task.Delay(200);
        Check(log, page.InstallButtonText == "Install" && page.InstallTip.StartsWith("winget install", StringComparison.Ordinal), "with an install command too: Install installs");
        await page.FlushAsync();
        var md = page.ListMarkdown(new SoftwareList { Name = "Check", ItemsJson = $"[{harbour.Id}]" });
        Check(log, md.Contains("**Harbour Charts** — Draws the harbour's charts *(Utilities · Open source)*", StringComparison.Ordinal)
                   && md.Contains("  - Download: example.org/harbour-charts/download", StringComparison.Ordinal),
            "the Markdown has the licence and the download link");
        page.Selected = null;
    }

    // ===== lists =====

    private static async Task Lists1511Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log, List<string> windows)
    {
        var page = await Software1510Async(vm);
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        page.SelectFilterCommand.Execute(page.AllFilter);
        page.Selected = null;
        int entries = page.All.Count;
        _ = page.NewListCommand.ExecuteAsync(null);
        var named = await Dialog1411<CategoryDialogViewModel>();
        if (named == null) { Check(log, false, "New list asks for a name"); return; }
        named.Name = "Night shift at the lighthouse";
        named.Icon = Glyphs.Flag;
        named.SaveCommand.Execute(null);
        var pick = await Dialog1411<SoftwarePickDialogViewModel>();
        if (pick == null) { Check(log, false, "then the ticks"); return; }
        Check(log, pick.AllRows.Count == entries && pick.CheckedCount == 0 && !pick.CanOrder && !pick.ShowLayout, "then: tick what's on it (everything in Software is offered)");
        foreach (var n in new[] { "Moonbeam Editor", "Harbour Charts", "gullwing", "Lighthouse greeting" }) pick.AllRows.First(r => r.Name == n).IsChecked = true;
        pick.Query = "gull";
        int found = pick.Rows.Count;
        pick.Query = "";
        Check(log, pick.CountText == "4 ticked" && found == 1, $"{pick.CountText}; the search narrows the rows ({found})");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "list-pick.png"));
        pick.SaveCommand.Execute(null);
        await Until(() => page.SelectedList is { Name: "Night shift at the lighthouse" } l && l.ItemIds.Count == 4, 40);
        var list = page.SelectedList!;
        Check(log, page.IsListOpen && page.ListTitle == list.Name && page.VisibleCount == 4 && list.Icon == Glyphs.Flag, "the new list is open, with its 4 entries");
        var titles = page.Groups.Select(g => $"{g.Title} ({string.Join(", ", g.Items.Select(i => i.Name))})").ToList();
        Check(log, page.Groups[0].Title == "Missing at Home" && page.Groups[0].Items.Select(i => i.Name).SequenceEqual(["Moonbeam Editor", "gullwing"])
                   && page.Groups.Any(g => g.Title == "Ready at Home" && g.Items.Count == 2),
            $"what's missing at Home first: {string.Join(" · ", titles)}");
        Check(log, page.ListCaption == "4 entries · 2 missing at Home · 2 ready", page.ListCaption);

        // installing what's missing — on a list, whatever is on it (not only the must-haves)
        Check(log, page.MissingHereCount == 2 && page.InstallMissingText == "Install what's missing (2)", page.InstallMissingText);
        windows.Clear();
        _ = page.InstallMissingCommand.ExecuteAsync(null);
        var ask = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, ask?.Title == "Install 2 missing at Home for “Night shift at the lighthouse”?", $"it asks first: {ask?.Title}");
        ask?.ConfirmCommand.Execute(null);
        await Until(() => windows.Count == 1, 30);
        Check(log, windows.FirstOrDefault() == "winget install --id Moonbeam.Editor -e & pip install gullwing", $"one window, one after the other (caught — nothing is installed): {windows.FirstOrDefault()}");
        await Task.Delay(1500);

        // its notes
        list.Notes = "Light the lamp, then open the charts.";
        await page.FlushAsync();
        Check(log, store.Run(db => db.SoftwareLists.First(l => l.Id == list.Id)).Notes == "Light the lamp, then open the charts.", "the list's notes are kept");

        // the lists an entry is on, in its panel
        page.Selected = Item1510(page, "gullwing");
        await Task.Delay(200);
        Check(log, page.SelectedLists.Count == 1 && page.SelectedLists[0] == list && page.HasSelectedLists, "an entry's panel shows the lists it's on");
        var tide = Item1510(page, "Tide report");
        _ = page.AddToListCommand.ExecuteAsync(tide);
        var where = await Dialog1411<PickDialogViewModel>();
        Check(log, where != null && where.Options.Any(o => o.Value == list) && where.Options.Last().Value is "new", "Put on a list…: the lists, and A new list…");
        if (where?.Options.FirstOrDefault(o => o.Value == list) is { } option) where.PickCommand.Execute(option);
        await Until(() => list.Contains(tide.Id), 30);
        Check(log, list.Contains(tide.Id) && page.VisibleCount == 5, "Tide report is on it");
        await page.RemoveFromListCommand.ExecuteAsync(tide);
        Check(log, !list.Contains(tide.Id) && page.VisibleCount == 4, "Take off this list");
        toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo")?.ActCommand.Execute(null);
        await Until(() => list.Contains(tide.Id), 30);
        Check(log, list.Contains(tide.Id), "Undo: back on it");

        // made while the list is open: on it; deleted: off it — Undo puts it back on it
        await page.New(SoftwareKind.Library);
        var horn = page.Selected!;
        horn.Name = "Fog horn";
        horn.DetectBy = SoftwareDetect.Hand;
        await page.FlushAsync();
        Check(log, list.Contains(horn.Id) && page.VisibleCount == 6, "a new entry made while the list is open is on the list");
        await page.DeleteCommand.ExecuteAsync(horn);
        Check(log, !list.Contains(horn.Id) && store.Run(db => db.SoftwareLists.First(l => l.Id == list.Id)).ItemIds.All(i => i != horn.Id), "deleted: off the list (saved)");
        toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && t.Message.Contains("Fog horn", StringComparison.Ordinal))?.ActCommand.Execute(null);
        await Until(() => page.All.FirstOrDefault(x => x.Name == "Fog horn") is { } back && list.Contains(back.Id), 40);
        Check(log, page.All.FirstOrDefault(x => x.Name == "Fog horn") is { } again && list.Contains(again.Id), "Undo: back in Software, and on the list");

        // checking what's on it
        await page.CheckListCommand.ExecuteAsync(null);
        var checkedToast = toasts.Toasts.LastOrDefault(t => t.Message.StartsWith("Checked", StringComparison.Ordinal));
        Check(log, checkedToast?.Message.Contains("on “Night shift at the lighthouse” at Home", StringComparison.Ordinal) == true, $"Check what's on this list: {checkedToast?.Message}");

        // as Markdown
        var md = page.ListMarkdown(list).Replace("\r", "");
        Check(log, md.StartsWith("# Night shift at the lighthouse\n\nLight the lamp, then open the charts.\n\n", StringComparison.Ordinal)
                   && md.Contains("- [x] **Harbour Charts**", StringComparison.Ordinal) && md.Contains("- [ ] **gullwing**", StringComparison.Ordinal)
                   && md.Contains("- [x] **Lighthouse greeting**", StringComparison.Ordinal),
            "as Markdown: its notes, then a checklist — ticked what's here");

        // search finds it and opens it
        var hits = SearchService.Filter(await Svc<SearchService>().BuildIndexAsync(), "night shift");
        var hit = hits.FirstOrDefault(h => h.Kind == "Software list");
        Check(log, hit is { Page: "Software", Parameter: string p } && p == "list:" + list.Id, $"search (Ctrl+K) finds the list: {hit?.Title}");
        page.SelectFilterCommand.Execute(page.AllFilter);
        vm.Shell!.NavigateTo("Software", hit?.Parameter);
        await Until(() => page.SelectedList == list, 40);
        Check(log, page.SelectedList == list, "and opens it");

        // a copy for another task; renamed; deleted (Undo)
        await page.DuplicateListCommand.ExecuteAsync(list);
        var copy = page.SelectedList!;
        Check(log, copy != list && copy.Name == "Night shift at the lighthouse (copy)" && copy.ItemIds.SequenceEqual(list.ItemIds) && copy.Notes == list.Notes,
            "Make a copy: the same entries and notes, to change for another task");
        _ = page.EditListCommand.ExecuteAsync(copy);
        var edit = await Dialog1411<CategoryDialogViewModel>();
        if (edit != null)
        {
            edit.Name = "Day shift at the lighthouse";
            edit.SaveCommand.Execute(null);
        }
        await Until(() => copy.Name == "Day shift at the lighthouse", 30);
        Check(log, page.ListFilters.Any(f => f.Title == "Day shift at the lighthouse") && page.ListTitle == "Day shift at the lighthouse", "renamed, in the side panel too");
        int lists = store.Run(db => db.SoftwareLists.Count());
        await page.DeleteListCommand.ExecuteAsync(copy);
        Check(log, !page.Lists.Contains(copy) && store.Run(db => db.SoftwareLists.Count()) == lists - 1 && page.All.Count == entries + 1 && page.SelectedFilter == page.AllFilter,
            "deleted: the list goes, its entries stay");
        toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && t.Message.Contains("Day shift", StringComparison.Ordinal))?.ActCommand.Execute(null);
        await Until(() => page.Lists.Any(l => l.Name == "Day shift at the lighthouse"), 30);
        Check(log, page.Lists.Any(l => l.Name == "Day shift at the lighthouse") && store.Run(db => db.SoftwareLists.Count()) == lists, "Undo: it's back");

        // a list of what's shown
        page.SelectFilterCommand.Execute(page.ScriptsFilter);
        int scripts = page.VisibleCount;
        _ = page.NewListFromShownCommand.ExecuteAsync(null);
        var fromShown = await Dialog1411<CategoryDialogViewModel>();
        if (fromShown != null)
        {
            fromShown.Name = "Every script";
            fromShown.SaveCommand.Execute(null);
        }
        await Until(() => page.SelectedList?.Name == "Every script", 30);
        Check(log, page.SelectedList?.ItemIds.Count == scripts && page.VisibleCount == scripts, $"A list of what's shown: the {scripts} scripts");

        // private: left out while private items are hidden
        var every = page.Lists.First(l => l.Name == "Every script");
        every.IsPrivate = true;
        await store.UpdateAsync(every);
        int shown = store.Run(db => db.SoftwareLists.Count()), all = store.Run(db => db.SoftwareLists.IgnoreQueryFilters().Count());
        Check(log, !Svc<PrivacyService>().ShowPrivate && shown == all - 1, $"a private list is left out while private items are hidden ({shown} of {all})");
        every.IsPrivate = false;
        await store.UpdateAsync(every);

        page.SelectFilterCommand.Execute(page.ListFilters.First(f => f.Payload == list));
        page.Selected = null;
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "list.png"));
        page.SetLayoutCommand.Execute("icons");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "list-tiles.png"));
        page.SetLayoutCommand.Execute("list");
        page.SelectFilterCommand.Execute(page.AllFilter);
    }

    // ===== this computer's place =====

    private static async Task Place1511Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var home = page.Places.First(p => p.Name == "Home");
        var work = page.Places.First(p => p.Name == "Work");
        var me = SoftwareService.ThisComputer;
        if (page.ThisPlace != home) await page.SetThisPlaceCommand.ExecuteAsync(home);
        _ = page.ChangePlaceCommand.ExecuteAsync(null);
        var pick = await Dialog1411<PickDialogViewModel>();
        if (pick == null) { Check(log, false, "Change asks which place"); return; }
        Check(log, pick.Options.Count == page.Places.Count + 1 && pick.Options.First(o => o.Value == home).Subtitle == "This computer is here now" && pick.Options.Last().Value is "new",
            "Change: the places (this one marked) and A new place…");
        pick.PickCommand.Execute(pick.Options.First(o => o.Value == work));
        await Until(() => page.ThisPlace == work, 30);
        Check(log, page.ThisPlace == work && work.Has(me) && !home.Has(me) && Item1510(page, "Lighthouse greeting").HereState == SoftwareState.Installed,
            "→ Work: this computer moves there (Home doesn't have it any more)");
        _ = page.ChangePlaceCommand.ExecuteAsync(null);
        pick = await Dialog1411<PickDialogViewModel>();
        if (pick?.Options.LastOrDefault() is { } last) pick.PickCommand.Execute(last);
        var named = await Dialog1411<CategoryDialogViewModel>();
        if (named != null)
        {
            named.Name = "Harbour office";
            named.SaveCommand.Execute(null);
        }
        await Until(() => page.ThisPlace?.Name == "Harbour office", 30);
        Check(log, page.ThisPlace?.Name == "Harbour office" && !work.Has(me), "→ A new place…: made, and this computer is there");
        await page.SetThisPlaceCommand.ExecuteAsync(home);
        var office = page.Places.First(p => p.Name == "Harbour office");
        _ = page.EditPlaceCommand.ExecuteAsync(office);
        var edit = await Dialog1411<CategoryDialogViewModel>();
        edit?.DeleteCommand.Execute(null);
        var sure = await Dialog1411<ConfirmDialogViewModel>();
        sure?.ConfirmCommand.Execute(null);
        await Until(() => page.Places.All(p => p.Name != "Harbour office"), 30);
        Check(log, page.ThisPlace == home && page.Places.Count == 2 && home.Has(me), "back at Home (the new place deleted)");
    }

    // ===== the dashboard's Scripts widget =====

    private static async Task Widget1511Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log, List<string> windows)
    {
        var page = await Software1510Async(vm);
        var store = Svc<DataStore>();
        var settings = Svc<SettingsService>();
        var runner = Svc<ScriptRunner>();
        var home = page.ThisPlace!;
        var hello = Item1510(page, "Lighthouse greeting");
        var tide = Item1510(page, "Tide report");
        var slow = Item1510(page, "Slow tide");
        var night = Item1510(page, "Night watch");
        var workOnly = Item1510(page, "Work bell");
        var lost = Item1510(page, "Lost lantern");

        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 1200);
        await dash.RefreshAsync();
        var hidden = dash.HiddenWidgets.FirstOrDefault(w => w.Key == "scripts");
        Check(log, hidden != null && dash.Widgets.All(w => w.Key != "scripts") && hidden.Tab == "Software", "Scripts waits in Add widgets (and steps aside with a hidden Software)");
        if (hidden == null) return;
        dash.ShowWidgetCommand.Execute(hidden);
        var widget = dash.Widgets.OfType<ScriptsWidget>().First();
        await Until(() => widget.IsEmpty && widget.HasScripts, 40);
        Check(log, widget.IsEmpty && widget.HasScripts && widget.ActionText == "Choose", "on the dashboard: empty, with Choose");

        widget.ActionCommand.Execute(null);
        var pick = await Dialog1411<SoftwarePickDialogViewModel>();
        if (pick == null) { Check(log, false, "Choose opens the ticks"); return; }
        Check(log, pick.AllRows.Count == page.All.Count(x => x.IsScript) && pick.AllRows.All(r => r.Item.IsScript) && pick.CanOrder && pick.ShowLayout && pick.IsTiles,
            "Choose: the scripts only, in an order of your own, as tiles or rows");
        foreach (var s in new[] { tide, hello, night, workOnly, lost, slow }) pick.AllRows.First(r => r.Item.Id == s.Id).IsChecked = true;
        for (int i = 0; i < 4; i++) pick.MoveUpCommand.Execute(pick.AllRows.First(r => r.Item.Id == tide.Id));
        var order = pick.AllRows.Where(r => r.IsChecked).Select(r => r.Item.Id).ToList();
        Check(log, order.Count == 6 && order[0] == tide.Id && order[1] == hello.Id && pick.AllRows.Where(r => r.IsChecked).All(r => r.CanMove),
            "↑ moves Tide report to the front");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "widget-choose.png"));
        pick.SaveCommand.Execute(null);
        await Until(() => widget.Items.Count > 0, 40);
        Check(log, ScriptsWidget.Ids(settings.Current.DashboardScripts).SequenceEqual(order) && widget.IsTiles && !widget.IsEmpty, "kept, in that order, as tiles");
        Check(log, widget.Items.Select(t => t.Id).SequenceEqual(order.Where(id => id != workOnly.Id)) && widget.Caption == "1 more isn't meant for Home",
            $"the one meant for Work only stays out of sight at Home: “{widget.Caption}”");
        var lostTile = widget.Items.First(t => t.Id == lost.Id);
        Check(log, !lostTile.FileHere && lostTile.IsWarning && lostTile.Status == "Not found at Home", $"a script whose file isn't here: “{lostTile.Status}”");

        // run one from the dashboard (inside Satchel)
        var helloTile = widget.Items.First(t => t.Id == hello.Id);
        await widget.RunCommand.ExecuteAsync(helloTile);
        var last = runner.LastOf(hello.Id);
        Check(log, last?.Output.Contains("Hello from the lighthouse", StringComparison.Ordinal) == true && last.Output.Contains("Second line tonight", StringComparison.Ordinal) && last.ExitCode == 3,
            $"run from the dashboard: {last?.Status}");
        Check(log, helloTile.Status == "Ran just now · code 3" && helloTile.IsWarning, $"the tile says how it went: “{helloTile.Status}”");
        await Task.Delay(500);
        var saved = store.Run(db => db.SoftwareItems.First(x => x.Id == hello.Id)).At(home.Id);
        Check(log, saved is { ExitCode: 3, RanAt: not null } && hello.At(home.Id)?.ExitCode == 3, "kept for Home — in the database, and on the Software tab's copy");
        page = await Software1510Async(vm, hello.Id);
        await Until(() => page.Selected?.Id == hello.Id && page.RunOutput.Length > 0, 30);
        Check(log, page.RunOutput.Contains("Hello from the lighthouse", StringComparison.Ordinal) && page.RunStatus.Contains("code 3", StringComparison.Ordinal),
            "Software shows that run: its output and how it ended");

        // started in Software: running on the dashboard too; Stop there
        var running = page.RunCommand.ExecuteAsync(slow);
        await Until(() => runner.IsRunning(slow.Id), 40);
        dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 800);
        widget = dash.Widgets.OfType<ScriptsWidget>().First();
        await Until(() => widget.Items.FirstOrDefault(t => t.Id == slow.Id)?.IsRunning == true, 40);
        var slowTile = widget.Items.FirstOrDefault(t => t.Id == slow.Id);
        Check(log, slowTile is { IsRunning: true, Status: "Running…" }, "a script started in Software shows running on the dashboard");
        FindVisuals<FrameworkElement>(window).FirstOrDefault(f => f.IsVisible && f.DataContext == widget && f is ContentPresenter)?.BringIntoView();
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "widget-tiles.png"));
        if (slowTile != null) widget.StopCommand.Execute(slowTile);
        await running;
        await Until(() => slowTile?.IsRunning == false, 30);
        Check(log, runner.LastOf(slow.Id) is { WasStopped: true } && slowTile is { IsRunning: false, Status: "Stopped just now" },
            $"Stop on the dashboard ends it: {runner.LastOf(slow.Id)?.Status} — the tile says “{slowTile?.Status}”");

        // one that asks first, then opens its window (caught)
        windows.Clear();
        var before1511 = store.Run(db => db.SoftwareItems.First(x => x.Id == night.Id)); // as a refresh under way read it, before it ran
        _ = widget.RunCommand.ExecuteAsync(widget.Items.First(t => t.Id == night.Id));
        var ask = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, ask?.Title == "Run Night watch?" && ask.Message.Contains("night.cmd", StringComparison.Ordinal), $"Night watch asks first: {ask?.Title}");
        ask?.ConfirmCommand.Execute(null);
        await Until(() => windows.Count == 1, 30);
        Check(log, windows.FirstOrDefault()?.Contains("night.cmd", StringComparison.Ordinal) == true, "then it opens its window (caught)");
        await Until(() => widget.Items.First(t => t.Id == night.Id).Status.StartsWith("Ran", StringComparison.Ordinal), 30);
        Check(log, widget.Items.First(t => t.Id == night.Id).Status == "Ran just now", $"and says it ran: “{widget.Items.First(t => t.Id == night.Id).Status}”");
        var stale = new ScriptTile(before1511, home, fileHere: true);
        stale.Refresh(runner);
        Check(log, before1511.At(home.Id)?.RanAt == null && stale.Status == "Ran just now",
            $"a tile made from a copy read before the run (a refresh under way) still says it ran: “{stale.Status}”");

        // the missing one: the runner says what's wrong, nothing runs
        int before = windows.Count;
        await widget.RunCommand.ExecuteAsync(lostTile);
        Check(log, windows.Count == before && runner.LastOf(lost.Id) == null
                   && Svc<ToastService>().Toasts.Any(t => t.Message == "Lost lantern's file (gone-away.cmd) isn't there at Home — pick where it is now in Software (each place can have its own)"),
            "a missing file: it says so (briefly), nothing runs");

        // rows
        widget.ChooseCommand.Execute(null);
        pick = await Dialog1411<SoftwarePickDialogViewModel>();
        Check(log, pick != null && pick.AllRows.Where(r => r.IsChecked).Select(r => r.Item.Id).SequenceEqual(order), "Choose again: the ticked ones first, in their order");
        pick?.SetLayoutCommand.Execute("list");
        pick?.SaveCommand.Execute(null);
        await Until(() => !widget.IsTiles, 30);
        await Task.Delay(500);
        Check(log, !widget.IsTiles && settings.Current.DashboardScriptsLayout == "list" && widget.Items.Count == 5, "as rows");
        FindVisuals<FrameworkElement>(window).FirstOrDefault(f => f.IsVisible && f.DataContext == widget && f is ContentPresenter)?.BringIntoView();
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "widget-rows.png"));
    }
}
#endif
