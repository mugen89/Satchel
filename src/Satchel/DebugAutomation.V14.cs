#if DEBUG
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>Version 1.4 checks: layouts at many window sizes, private tabs, channel groups, game categories, the player.</summary>
internal static partial class DebugAutomation
{
    private static int _fails;

    private static string _lastCheck = "";

    private static void Check(System.Text.StringBuilder log, bool ok, string what)
    {
        if (!ok) _fails++;
        _lastCheck = what;
        log.AppendLine((ok ? "  ok   " : "  FAIL ") + what);
    }

    // ----- pure layout: the video stage, the card grid, the board columns -----

    private static async Task LayoutTestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new System.Text.StringBuilder();
        log.AppendLine("== VideoStagePanel (header 40, details 90, up next 150; old = width × 0.5625) ==");
        foreach (var (w, h) in new[] { (2810.0, 1330.0), (3060.0, 1340.0), (1940.0, 1000.0), (1500.0, 780.0), (1000.0, 650.0), (760.0, 520.0), (560.0, 380.0), (1500.0, 420.0), (2400.0, 300.0) })
        {
            var panel = new Controls.VideoStagePanel();
            panel.Children.Add(new Border { Height = 40 });
            panel.Children.Add(new Border());
            panel.Children.Add(new Border { Height = 90 });
            panel.Children.Add(new Border { Height = 150 });
            panel.Measure(new Size(w, h));
            panel.Arrange(new Rect(0, 0, w, h));
            var r = panel.StageRect;
            double oldH = w * 0.5625, oldBottom = 40 + oldH + 90;
            bool fits = r.Bottom <= h + 0.5 || r.Height <= panel.MinStageHeight + 1;
            bool shape = Math.Abs(r.Width / Math.Max(1, r.Height) - 16.0 / 9.0) < 0.02;
            Check(log, fits && shape, $"{w}×{h}: video {r.Width:0}×{r.Height:0} at ({r.X:0},{r.Y:0}), bottom {r.Bottom:0}, up next {(panel.DroppedLast ? "left out" : "shown")}" +
                                     $" — old layout {(oldBottom > h ? $"cut off by {oldBottom - h:0} px" : "fitted")}");
        }
        var full = new Controls.VideoStagePanel { IsFullStage = true };
        full.Children.Add(new Border { Height = 40 });
        full.Children.Add(new Border());
        full.Children.Add(new Border { Height = 90 });
        full.Measure(new Size(3440, 1440));
        full.Arrange(new Rect(0, 0, 3440, 1440));
        Check(log, Math.Abs(full.StageRect.Height - 1440) < 1 && Math.Abs(full.StageRect.Width - 2560) < 1, $"full screen 3440×1440: video {full.StageRect.Width:0}×{full.StageRect.Height:0} at x={full.StageRect.X:0}");

        log.AppendLine("== AdaptiveWrapPanel (min card 256, gap 16) ==");
        foreach (var w in new[] { 600.0, 900.0, 1600.0, 2800.0 })
        {
            var grid = new Controls.AdaptiveWrapPanel { MinItemWidth = 256, Spacing = 16 };
            for (int i = 0; i < 20; i++) grid.Children.Add(new Border { Height = 200 });
            grid.Measure(new Size(w, double.PositiveInfinity));
            grid.Arrange(new Rect(0, 0, w, grid.DesiredSize.Height));
            double used = grid.Columns * grid.ItemWidth + (grid.Columns - 1) * 16;
            Check(log, grid.ItemWidth >= 256 && used <= w + 0.5 && w - used < grid.Columns + 1, $"{w}: {grid.Columns} columns of {grid.ItemWidth:0} px (uses {used:0} of {w})");
        }

        log.AppendLine("== FillColumnsPanel (236–340, gap 12) ==");
        foreach (var (w, n) in new[] { (1200.0, 5), (2800.0, 5), (2800.0, 9), (900.0, 5) })
        {
            var panel = new Controls.FillColumnsPanel { ColumnMinWidth = 236, ColumnMaxWidth = 340, Spacing = 12 };
            for (int i = 0; i < n; i++) panel.Children.Add(new Border());
            panel.Measure(new Size(w, 600));
            Check(log, panel.ColumnWidth is >= 236 and <= 340, $"{w} px, {n} columns: each {panel.ColumnWidth:0} px, total {panel.DesiredSize.Width:0} ({(panel.DesiredSize.Width > w ? "scrolls" : "fits")})");
        }

        log.AppendLine("== chapters ==");
        var chapters = YouTube.ParseChapters("Intro text\n0:00 Intro\n1:15 - Setting up\n(12:30) Q&A\n1:02:03 – Outro\nSee you at 5:00 tomorrow");
        Check(log, chapters.Count == 4 && chapters[3].Seconds == 3723, $"parsed {chapters.Count}: " + string.Join(" | ", chapters.Select(c => $"{YouTube.FormatTime(c.Seconds)} {c.Title}")));
        Check(log, YouTube.ParseChapters("Just one 0:00 mention").Count == 0, "a single time is not a chapter list");
        Check(log, YouTube.DescriptionFromWatchPage("x\"shortDescription\":\"Line one\\nLine \\\"two\\\" \\u0026 more\",\"isCrawlable\"") == "Line one\nLine \"two\" & more", "description read from a watch page");

        log.AppendLine("== maximized window ==");
        window.WindowState = WindowState.Maximized;
        await Task.Delay(900);
        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var rect = WindowFit.Bounds(window);
        var mon = WindowFit.MonitorOf(hwnd);
        // The window may hang over the edges (Windows does that); what counts is that the content is inside the work area.
        var inner = window.RootGrid.Margin;
        double s = WindowFit.Scale(window);
        Check(log, rect is { } r1 && mon is { } m1 && r1.Left + inner.Left * s >= m1.Work.Left - 0.5 && r1.Top + inner.Top * s >= m1.Work.Top - 0.5
                   && r1.Right - inner.Right * s <= m1.Work.Right + 0.5 && r1.Bottom - inner.Bottom * s <= m1.Work.Bottom + 0.5,
            $"maximized content inside the work area: window ({rect?.Left},{rect?.Top})–({rect?.Right},{rect?.Bottom}), content margin {inner}, work ({mon?.Work.Left},{mon?.Work.Top})–({mon?.Work.Right},{mon?.Work.Bottom})");
        window.WindowState = WindowState.Normal;
        await Task.Delay(500);

        log.AppendLine($"== {(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED")} ==");
        File.WriteAllText(Path.Combine(dir, "layout.txt"), log.ToString());
        await Task.CompletedTask;
    }

    // ----- private tabs, channel groups, video views, game categories and favourites, window and dialog fitting -----

    private static async Task V14TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new System.Text.StringBuilder();
        var store = App.Services.GetRequiredService<Data.DataStore>();
        var privacy = App.Services.GetRequiredService<PrivacyService>();
        var settings = App.Services.GetRequiredService<SettingsService>();
        var shell = vm.Shell!;
        settings.Current.ShowPrivate = false;
        settings.Current.ConfirmDeletes = true;
        await Task.Delay(300);

        // --- seed: two channels with videos (no network needed) ---
        if (!(await store.ListAsync<VideoChannel>()).Any(c => c.Title == "Study Lab"))
        {
            var study = new VideoChannel { YoutubeId = "UCstudy000000000000000001", Title = "Study Lab", Color = "teal" };
            var music = new VideoChannel { YoutubeId = "UCmusic000000000000000001", Title = "Music Room", Color = "rose", SortOrder = 1 };
            await store.AddRangeAsync(new[] { study, music });
            var now = DateTime.Now;
            var videos = new List<Video>();
            for (int i = 0; i < 8; i++)
                videos.Add(new Video
                {
                    YoutubeId = $"studyvid{i:000}", ChannelId = study.Id, Author = "Study Lab", Title = $"Lecture {i + 1}: {(i % 2 == 0 ? "Algebra" : "Physics")} basics",
                    PublishedAt = now.AddDays(-i * 4), Duration = 1800, Position = i == 1 ? 600 : 0, State = i < 3 ? VideoState.New : VideoState.Seen,
                    Description = i == 0 ? "Today:\n0:00 Intro\n2:30 Vectors\n10:05 Practice\n25:00 Summary" : ""
                });
            for (int i = 0; i < 5; i++)
                videos.Add(new Video
                {
                    YoutubeId = $"musicvid{i:000}", ChannelId = music.Id, Author = "Music Room", Title = $"{(char)('A' + i)} minor session",
                    PublishedAt = now.AddDays(-i * 9 - 1), Duration = 240, State = VideoState.Seen
                });
            await store.AddRangeAsync(videos);
        }

        // --- the Videos page: groups, grouping, sorting, search, continue watching ---
        log.AppendLine("== Videos ==");
        shell.NavigateTo("Videos");
        await Task.Delay(1500);
        var videosVm = shell.GetPage<VideosViewModel>("Videos")!;
        var studyChannel = videosVm.Channels.First(c => c.Title == "Study Lab");
        var group = new VideoGroup { Name = "Learning", Color = "teal", SortOrder = 0 };
        await store.AddAsync(group);
        await shell.ReloadPagesAsync(all: false);
        await Task.Delay(1200);
        videosVm = shell.GetPage<VideosViewModel>("Videos")!;
        studyChannel = videosVm.Channels.First(c => c.Title == "Study Lab");
        var learning = videosVm.ChannelGroups.First(g => g.Group?.Name == "Learning");
        var others = videosVm.ChannelGroups.First(g => g.IsUngrouped);
        Check(log, videosVm.ChannelGroups.Count == 2 && others.ShowHeader, $"groups in the side panel: {string.Join(", ", videosVm.ChannelGroups.Select(g => $"{g.Title} ({g.Channels.Count})"))}");

        // A drag from "Other channels" onto "Learning" (the DnD engine moves the item, then runs the command).
        others.Channels.Remove(studyChannel);
        learning.Channels.Add(studyChannel);
        await videosVm.ReorderChannelsCommand.ExecuteAsync(new Behaviors.ReorderEventArgs
        {
            Item = studyChannel, SourceList = others.Channels, TargetList = learning.Channels, OldIndex = 0, NewIndex = 0, SourceTag = others, TargetTag = learning
        });
        var saved = (await store.ListAsync<VideoChannel>()).First(c => c.Title == "Study Lab");
        Check(log, saved.GroupId == group.Id, $"dragged into the group and saved (GroupId={saved.GroupId})");

        videosVm.SelectGroupCommand.Execute(videosVm.ChannelGroups.First(g => g.Group?.Id == group.Id));
        await Task.Delay(200);
        Check(log, videosVm.Section == "Group" && videosVm.Visible.Count == 8 && videosVm.SectionTitle == "Learning", $"group selected: '{videosVm.SectionTitle}', {videosVm.Visible.Count} videos");

        videosVm.SelectSectionCommand.Execute("All");
        videosVm.GroupBy = "channel";
        await Task.Delay(150);
        Check(log, videosVm.Sections.Count >= 2 && videosVm.Sections.All(s => s.HasHeader), $"by channel: {string.Join(", ", videosVm.Sections.Select(s => $"{s.Title} {s.Items.Count}"))}");
        videosVm.GroupBy = "group";
        await Task.Delay(150);
        Check(log, videosVm.Sections.Any(s => s.Title == "Learning"), $"by group: {string.Join(", ", videosVm.Sections.Select(s => $"{s.Title} {s.Items.Count}"))}");
        videosVm.GroupBy = "date";
        await Task.Delay(150);
        Check(log, videosVm.Sections.Count >= 2, $"by date: {string.Join(", ", videosVm.Sections.Select(s => $"{s.Title} {s.Items.Count}"))}");
        videosVm.GroupBy = "none";
        videosVm.Sort = "title";
        await Task.Delay(150);
        var titles = videosVm.Visible.Select(v => v.Title).ToList();
        Check(log, titles.SequenceEqual(titles.OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase)), $"sorted by title: {string.Join(" · ", titles.Take(4))}…");
        videosVm.Sort = "newest";
        videosVm.Query = "physics";
        await Task.Delay(400);
        Check(log, videosVm.Visible.Count == 4 && videosVm.Visible.All(v => v.Title.Contains("Physics")), $"search 'physics': {videosVm.Visible.Count} ({videosVm.ResultText})");
        videosVm.Query = "";
        Check(log, videosVm.InProgressCount >= 1, $"continue watching: {videosVm.InProgressCount}");
        videosVm.CardSize = "L";
        Check(log, videosVm.CardMinWidth == 340, "large cards: 340 px");
        videosVm.CardSize = "M";
        videosVm.GroupBy = "group";
        await Task.Delay(1200);
        // (after 1.6.2 the grid only makes the cards in sight: a TilePanel)
        var cardsPanel = FindVisuals<Controls.TilePanel>(window).FirstOrDefault(p => p.IsVisible && p.Name == "VideoPanel");
        Check(log, cardsPanel != null && cardsPanel.Columns >= 2 && cardsPanel.TileWidth >= 256, $"video cards on screen: {cardsPanel?.Columns} columns of {cardsPanel?.TileWidth:0} px");
        Capture(window, Path.Combine(dir, "videos-grid.png"));
        videosVm.GroupBy = "none";

        // A private group hides its channels and their videos (while private items are hidden).
        int before = await store.CountAsync<Video>();
        await privacy.SetAsync(group, true, quiet: true);
        await Task.Delay(1500);
        int hidden = await store.CountAsync<Video>();
        var channelsNow = await store.ListAsync<VideoChannel>();
        Check(log, hidden == before - 8 && channelsNow.All(c => c.Title != "Study Lab"), $"private group: videos {before} → {hidden}, its channel hidden");
        await privacy.SetAsync(group, false, quiet: true);
        await Task.Delay(800);

        // --- private tab: Videos ---
        log.AppendLine("== Private tabs ==");
        shell.NavigateTo("Videos");
        await Task.Delay(800);
        int videoCount = await store.CountAsync<Video>();
        privacy.SetTabPrivate("Videos", true, quiet: true);
        await Task.Delay(1800);
        var sql = await store.RunAsync(db => db.Videos.ToQueryString());
        Check(log, !shell.NavItems.Any(n => n.Key == "Videos") && !shell.CanOpen("Videos"), "Videos left the sidebar and can't be opened");
        Check(log, shell.SelectedItem?.Key != "Videos", $"the page moved off it: now on {shell.SelectedItem?.Key}");
        Check(log, await store.CountAsync<Video>() == 0 && (await store.ListAsync<VideoChannel>()).Count == 0, "its videos and channels are out of every query");
        log.AppendLine("  SQL of db.Videos while hidden:\n    " + sql.Replace("\n", "\n    "));
        shell.NavigateTo("Videos");
        await Task.Delay(600);
        Check(log, shell.SelectedItem?.Key != "Videos", "navigating to it is refused");
        shell.NavigateTo("Dashboard");
        await Task.Delay(1200);
        var dash = shell.GetPage<DashboardViewModel>("Dashboard");
        Check(log, dash != null && dash.Widgets.All(w => w.Key != "videos") && dash.HiddenWidgets.All(w => w.Key != "videos"), "the dashboard's videos widget stepped aside");
        vm.OpenPalette();
        await Task.Delay(600);
        if (vm.Palette is { } palette)
        {
            palette.Query = "video";
            await Task.Delay(300);
            Check(log, palette.Results.All(r => r.Page != "Videos" && !r.Title.Contains("YouTube")), $"palette 'video': {string.Join(" | ", palette.Results.Select(r => r.Title).Take(6))}");
            vm.Palette = null;
        }
        Capture(window, Path.Combine(dir, "private-tab-hidden.png"));
        settings.Current.ShowPrivate = true;
        await Task.Delay(1800);
        var videosNav = shell.FindNav("Videos");
        Check(log, shell.NavItems.Contains(videosNav!) && videosNav!.IsPrivate && await store.CountAsync<Video>() == videoCount, "shown again with private items, marked private, all videos back");
        Capture(window, Path.Combine(dir, "private-tab-shown.png"));
        settings.Current.ShowPrivate = false;
        await Task.Delay(1200);
        privacy.SetTabPrivate("Videos", false, quiet: true);
        await Task.Delay(1500);
        Check(log, shell.NavItems.Any(n => n.Key == "Videos") && !(shell.FindNav("Videos")?.IsPrivate ?? true), "not private any more");

        // --- Games: categories of your own and favourites ---
        log.AppendLine("== Games ==");
        if (await store.CountAsync<Game>() == 0)
            await store.AddRangeAsync(new[]
            {
                new Game { Title = "Hollow Knight", Status = GameStatus.Playing, Color = "slate" },
                new Game { Title = "Celeste", Status = GameStatus.Backlog, Color = "rose" },
                new Game { Title = "Portal 2", Status = GameStatus.Completed, Color = "orange" },
            });
        shell.NavigateTo("Games");
        await Task.Delay(1500);
        var games = shell.GetPage<GamesViewModel>("Games")!;
        Check(log, games.Columns.Count == 5 && games.LibraryFilters.Count == 7, $"columns: {string.Join(", ", games.Columns.Select(c => c.Title))}");
        _ = games.NewCategoryCommand.ExecuteAsync(null);
        var dialogs = App.Services.GetRequiredService<DialogService>();
        for (int i = 0; i < 30 && !dialogs.Dialogs.OfType<ViewModels.Dialogs.CategoryDialogViewModel>().Any(); i++) await Task.Delay(100);
        if (dialogs.Dialogs.OfType<ViewModels.Dialogs.CategoryDialogViewModel>().FirstOrDefault() is { } cat)
        {
            cat.Name = "Playing";
            cat.SaveCommand.Execute(null);
            Check(log, cat.Error != null, $"a category can't take a status's name: “{cat.Error}”");
            cat.Name = "On hold";
            cat.SetIconCommand.Execute(Glyphs.Pause);
            cat.SetColorCommand.Execute("amber");
            Capture(window, Path.Combine(dir, "category-dialog.png"));
            cat.SaveCommand.Execute(null);
        }
        await Task.Delay(800);
        var onHold = games.Columns.FirstOrDefault(c => c.Title == "On hold");
        Check(log, games.Columns.Count == 6 && onHold != null && onHold.IsCustom, $"category added: {string.Join(", ", games.Columns.Select(c => c.Title))}");
        var celeste = games.Games.First(g => g.Title == "Celeste");
        games.Selected = celeste;
        await games.SetColumnCommand.ExecuteAsync(onHold!.Key);
        await Task.Delay(300);
        var celesteSaved = (await store.ListAsync<Game>()).First(g => g.Title == "Celeste");
        Check(log, onHold.Items.Contains(celeste) && !games.Backlog.Contains(celeste) && celesteSaved.CategoryId == onHold.Category!.Id && celesteSaved.Status == GameStatus.Backlog,
            $"Celeste moved to “On hold” (status kept: {celesteSaved.Status}, column title “{celeste.ColumnTitle}”)");
        await games.ToggleFavoriteCommand.ExecuteAsync(games.Games.First(g => g.Title == "Hollow Knight"));
        await Task.Delay(200);
        games.FavoritesOnly = true;
        await Task.Delay(200);
        int boardCount = games.Columns.Sum(c => c.Items.Count);
        Check(log, boardCount == 1 && games.Playing.Count == 1, $"favourites only: {boardCount} game on the board");
        games.FavoritesOnly = false;
        games.SetLibraryFilterCommand.Execute("Favorites");
        Check(log, games.LibraryItems.Count == 1, $"library ‘Favourites’: {games.LibraryItems.Count}");
        games.SetLibraryFilterCommand.Execute(onHold.Key);
        Check(log, games.LibraryItems.Count == 1 && games.LibraryItems[0].Title == "Celeste", "library filter by the category");
        games.SetLibraryFilterCommand.Execute("All");
        games.IsBoardView = true;
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "games-board.png"));
        var deleting = games.DeleteCategoryCommand.ExecuteAsync(onHold);
        await ConfirmNextDialogAsync(log);
        await deleting;
        await Task.Delay(300);
        celesteSaved = (await store.ListAsync<Game>()).First(g => g.Title == "Celeste");
        Check(log, games.Columns.Count == 5 && games.Backlog.Any(g => g.Title == "Celeste") && celesteSaved.CategoryId == null, "category deleted: Celeste is back in Backlog");

        // --- the window on smaller and bigger screens ---
        log.AppendLine("== Window and layout ==");
        window.WindowState = WindowState.Normal;
        window.Width = 5200;
        window.Height = 3200;
        await Task.Delay(400);
        WindowFit.EnsureOnScreen(window);
        await Task.Delay(400);
        var bounds = WindowFit.Bounds(window);
        var monitor = WindowFit.MonitorOf(new System.Windows.Interop.WindowInteropHelper(window).Handle);
        Check(log, bounds is { } b && monitor is { } m && b.Width <= m.Work.Width && b.Height <= m.Work.Height && b.Left >= m.Work.Left && b.Top >= m.Work.Top,
            $"a window bigger than the screen was fitted: {bounds?.Width}×{bounds?.Height} px in a work area of {monitor?.Work.Width}×{monitor?.Work.Height}");

        window.Width = 1000;
        window.Height = 640;
        await Task.Delay(900);
        Check(log, shell.IsSidebarCollapsed && shell.IsTopBarCompact, $"1000 px wide: compact sidebar={shell.IsSidebarCollapsed}, compact top bar={shell.IsTopBarCompact}, side panels {LayoutState.Current.SidePanelWidth} px");
        var header = FindVisuals<Controls.HeaderBar>(window).FirstOrDefault(h => h.IsVisible);
        Check(log, header != null && header.IsWrapped, $"Games header with the details open: buttons {(header?.IsWrapped == true ? "under the title" : "beside it")}");
        Capture(window, Path.Combine(dir, "narrow-1000.png"));
        window.Width = 1600;
        await Task.Delay(900);
        Check(log, !shell.IsSidebarCollapsed && !shell.IsTopBarCompact, $"1600 px wide: compact sidebar={shell.IsSidebarCollapsed}");

        // A tall dialog in a short window is scaled down instead of cut off.
        window.Width = 1100;
        window.Height = 560;
        await Task.Delay(700);
        // The sidebar order dialog lists every tab, but its list scrolls: it keeps its size.
        _ = dialogs.ShowAsync(new ViewModels.Dialogs.TabOrderDialogViewModel(shell.AllNavItems.Select(n => new TabToggle(n.Key, n.Title, n.Glyph, true, n.Section))));
        await Task.Delay(1000);
        var frame = FindVisuals<Controls.DialogFrame>(window).FirstOrDefault();
        Check(log, frame != null && frame.FitScale > 0.999, $"a scrolling dialog in a 560 px window keeps its size (scale {frame?.FitScale:0.00}) and scrolls");
        foreach (var d in dialogs.Dialogs.ToList()) d.Cancel();
        await Task.Delay(500);
        // The large note editor is 600 px tall and can't shrink: it's scaled down to fit.
        _ = dialogs.ShowAsync(new ViewModels.Dialogs.StickyEditorDialogViewModel(new StickyNote { Text = "A note", Color = "yellow" }));
        await Task.Delay(1200);
        frame = FindVisuals<Controls.DialogFrame>(window).FirstOrDefault();
        Check(log, frame != null && frame.FitScale is < 0.99 and > 0.6, $"a fixed-height dialog in a 560 px window is scaled to {frame?.FitScale:0.00}");
        Capture(window, Path.Combine(dir, "dialog-fit-560.png"));
        foreach (var d in dialogs.Dialogs.ToList()) d.Cancel();
        await Task.Delay(400);

        // --- Settings → Privacy → Private tabs ---
        shell.NavigateTo("Settings", "Privacy");
        await Task.Delay(1200);
        var settingsVm = shell.GetPage<SettingsViewModel>("Settings")!;
        Check(log, settingsVm.PrivateTabToggles.Count == shell.AllNavItems.Count - 1, $"Settings lists {settingsVm.PrivateTabToggles.Count} tabs that can be private");
        Capture(window, Path.Combine(dir, "settings-privacy.png"));
        window.Width = 1320;
        window.Height = 840;

        log.AppendLine($"== {(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED")} ==");
        File.WriteAllText(Path.Combine(dir, "v14.txt"), log.ToString());
    }

    // ----- every tab at a small, a laptop and an ultra-wide window size, as contact sheets -----

    private static async Task PagesPassAsync(MainWindow window, MainWindowViewModel vm, string dir, string? only)
    {
        var shell = vm.Shell!;
        var pages = shell.AllNavItems.Select(n => n.Key).Append("Settings").Where(k => only == null || only.Split(',').Contains(k)).ToList();
        foreach (var (name, w, h, max) in new[] { ("1000x640", 1000.0, 640.0, false), ("1366x728", 1366.0, 728.0, false), ("max", 0.0, 0.0, true) })
        {
            window.WindowState = WindowState.Normal;
            if (max) window.WindowState = WindowState.Maximized;
            else { window.Width = w; window.Height = h; }
            await Task.Delay(900);
            var shots = new List<(string Page, BitmapSource Image)>();
            foreach (var page in pages)
            {
                shell.NavigateTo(page);
                await Task.Delay(1400);
                shots.Add((page, Snap(window)));
            }
            // Sheets of 6 (3 × 2), each shot scaled to 900 px wide, with its name.
            for (int sheet = 0; sheet * 6 < shots.Count; sheet++)
            {
                var part = shots.Skip(sheet * 6).Take(6).ToList();
                double cellW = 900, cellH = cellW * shots[0].Image.PixelHeight / shots[0].Image.PixelWidth + 28;
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.DimGray, null, new Rect(0, 0, cellW * 3 + 8, cellH * 2 + 8));
                    for (int i = 0; i < part.Count; i++)
                    {
                        double x = 4 + (i % 3) * cellW, y = 4 + (i / 3) * cellH;
                        dc.DrawImage(part[i].Image, new Rect(x + 2, y + 26, cellW - 4, cellH - 30));
                        dc.DrawText(new FormattedText($"{part[i].Page} @ {name}", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                            new Typeface("Segoe UI"), 16, Brushes.White, 1.0), new Point(x + 6, y + 3));
                    }
                }
                var rtb = new RenderTargetBitmap((int)(cellW * 3 + 8), (int)(cellH * 2 + 8), 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(rtb));
                using var fs = File.Create(Path.Combine(dir, $"pages-{name}-{sheet + 1}.png"));
                encoder.Save(fs);
            }
        }
        window.WindowState = WindowState.Normal;
        window.Width = 1320;
        window.Height = 840;
    }

    private static BitmapSource Snap(Window window)
    {
        var root = (FrameworkElement)window.Content;
        double w = root.ActualWidth, h = root.ActualHeight;
        var rtb = new RenderTargetBitmap((int)Math.Ceiling(w), (int)Math.Ceiling(h), 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var ctx = dv.RenderOpen())
        {
            ctx.DrawRectangle(window.Background, null, new Rect(0, 0, w, h));
            ctx.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h));
        }
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    // ----- the player at real window sizes, theater, full screen and the mini player (needs the internet) -----

    private static async Task PlayerTestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new System.Text.StringBuilder();
        var store = App.Services.GetRequiredService<Data.DataStore>();
        var mini = App.Services.GetRequiredService<MiniPlayerService>();
        var settings = App.Services.GetRequiredService<SettingsService>();
        var shell = vm.Shell!;
        settings.Current.VideoMiniOnLeave = true;
        const string id = "aqz-KE-bpKQ"; // a long, embeddable public video
        if (!(await store.ListAsync<Video>()).Any(v => v.YoutubeId == id))
            await store.AddAsync(new Video { YoutubeId = id, Title = "Big Buck Bunny", Author = "Blender", IsSaved = true, State = VideoState.Seen, Duration = 635 });

        shell.NavigateTo("Videos");
        await Task.Delay(1500);
        var videos = shell.GetPage<VideosViewModel>("Videos")!;
        videos.SelectSectionCommand.Execute("Saved");
        var video = videos.Visible.First(v => v.YoutubeId == id);
        await videos.PlayCommand.ExecuteAsync(video);
        for (int i = 0; i < 40 && !videos.IsPlayerPlaying; i++) await Task.Delay(250);
        await Task.Delay(1500);
        Check(log, videos.IsPlayerPlaying, $"playing in the app: t={videos.CurrentTime:0.0} s (state from the player)");

        async Task Size(string name, double w, double h, bool maximize = false)
        {
            window.WindowState = WindowState.Normal;
            if (maximize) window.WindowState = WindowState.Maximized;
            else { window.Width = w; window.Height = h; }
            await Task.Delay(900);
            var stage = FindVisuals<Controls.VideoStagePanel>(window).FirstOrDefault();
            if (stage == null) { Check(log, false, $"{name}: no player on screen"); return; }
            var r = stage.StageRect;
            bool fits = r.Bottom <= stage.ActualHeight + 0.5 && r.Right <= stage.ActualWidth + 0.5;
            Check(log, fits, $"{name}: window {window.ActualWidth:0}×{window.ActualHeight:0}, video {r.Width:0}×{r.Height:0} in {stage.ActualWidth:0}×{stage.ActualHeight:0}" +
                             $" (up next {(stage.DroppedLast ? "left out" : "shown")})");
            Capture(window, Path.Combine(dir, $"player-{name}.png"));
        }

        await Size("maximized", 0, 0, maximize: true);
        videos.IsTheater = true;
        await Task.Delay(700);
        await Size("maximized-theater", 0, 0, maximize: true);
        videos.IsTheater = false;
        await Size("1920x1040", 1920, 1040);
        await Size("1366x728", 1366, 728);
        await Size("1093x582", 1093, 582);
        await Size("800x520", 800, 520);

        window.WindowState = WindowState.Maximized;
        await Task.Delay(500);
        videos.ToggleFullscreenCommand.Execute(null);
        await Task.Delay(1200);
        var stageFull = FindVisuals<Controls.VideoStagePanel>(window).FirstOrDefault();
        var monitor = WindowFit.MonitorOf(new System.Windows.Interop.WindowInteropHelper(window).Handle);
        var bounds = WindowFit.Bounds(window);
        Check(log, Immersive.IsOn && shell.IsImmersive && bounds is { } b && monitor is { } m && b.Width >= m.Monitor.Width && b.Height >= m.Monitor.Height,
            $"full screen: window {bounds?.Width}×{bounds?.Height} px on a {monitor?.Monitor.Width}×{monitor?.Monitor.Height} monitor, video {stageFull?.StageRect.Width:0}×{stageFull?.StageRect.Height:0}");
        Capture(window, Path.Combine(dir, "player-fullscreen.png"));
        Check(log, videos.OnEscape() && !Immersive.IsOn, "Esc leaves full screen");
        await Task.Delay(800);

        // The mini player: pop out, keep playing, take a note, back to the page at the same moment.
        await videos.PopOutCommand.ExecuteAsync(null);
        for (int i = 0; i < 40 && !mini.IsPlaying; i++) await Task.Delay(250);
        await Task.Delay(2000);
        double miniTime = mini.CurrentTime;
        Check(log, mini.IsOpen && mini.IsPlaying && miniTime > 1, $"mini player open and playing at {miniTime:0.0} s, on top={mini.OnTop}");
        var notesBefore = await store.CountAsync<VideoNote>();
        mini.NewNote = "Mini player note";
        await mini.AddNoteCommand.ExecuteAsync(null);
        Check(log, await store.CountAsync<VideoNote>() == notesBefore + 1, "a note from the mini player was saved");
        await mini.ExpandCommand.ExecuteAsync(null);
        await Task.Delay(2500);
        videos = shell.GetPage<VideosViewModel>("Videos")!;
        Check(log, !mini.IsOpen && videos.Playing?.YoutubeId == id && Math.Abs(videos.CurrentTime - miniTime) < 20, $"back on the page at {videos.CurrentTime:0.0} s");

        // Leaving the tab while it plays: the mini player takes over.
        for (int i = 0; i < 40 && !videos.IsPlayerPlaying; i++) await Task.Delay(250);
        shell.NavigateTo("Dashboard");
        await Task.Delay(2500);
        Check(log, mini.IsOpen, "leaving Videos while playing opened the mini player");
        await mini.CloseAsync();
        Check(log, !mini.IsOpen, "mini player closed");

        window.WindowState = WindowState.Normal;
        window.Width = 1320;
        window.Height = 840;
        log.AppendLine($"== {(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED")} ==");
        File.WriteAllText(Path.Combine(dir, "player.txt"), log.ToString());
    }
}
#endif
