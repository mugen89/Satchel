#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Videos, quality of life (after 1.6.2): VideoPerf — thousands of made-up videos, their pictures and descriptions the size
/// of real ones: how quickly the tab opens, switches, searches, scrolls and reloads after a check, and how much it holds.
/// VideoSave — a Save button on every card. VideoPick — picking several and doing one thing to all. VideoViews — the list and the
/// details views. VideoTidy — the tidy-up: by rules, by hand or on its own.
/// Made-up names; nothing goes online and no link opens.
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>How many made-up videos the speed check adds (<c>--debug-video-count</c>; 5,000 by default).</summary>
    private static int VideoCount200 => int.TryParse(Arg1517("--debug-video-count"), out var n) && n > 0 ? n : 5000;

    /// <summary>Made-up pictures the size YouTube's feed gives (320 × 180 JPEG, about as heavy): 24 of them.</summary>
    private static List<byte[]> Thumbs200V()
    {
        var list = new List<byte[]>();
        var random = new Random(7);
        const int w = 320, h = 180;
        for (int k = 0; k < 24; k++)
        {
            var px = new byte[w * h * 4];
            var a = new[] { random.Next(30, 220), random.Next(30, 220), random.Next(30, 220) };
            var b = new[] { random.Next(30, 220), random.Next(30, 220), random.Next(30, 220) };
            // soft blobs and grain: about what a photo weighs once it's a JPEG
            var spots = Enumerable.Range(0, 7).Select(_ => (X: random.Next(w), Y: random.Next(h), R: random.Next(20, 70), C: random.Next(256))).ToList();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double t = (x + y) / (double)(w + h);
                    int i = (y * w + x) * 4;
                    int lift = 0;
                    foreach (var s in spots)
                        if ((x - s.X) * (x - s.X) + (y - s.Y) * (y - s.Y) < s.R * s.R) lift += s.C / 4 - 32;
                    for (int ch = 0; ch < 3; ch++)
                        px[i + ch] = (byte)Math.Clamp(a[ch] + (b[ch] - a[ch]) * t + lift + random.Next(-14, 15), 0, 255);
                    px[i + 3] = 255;
                }
            var bitmap = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            var encoder = new JpegBitmapEncoder { QualityLevel = 86 };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            list.Add(ms.ToArray());
        }
        return list;
    }

    private static readonly string[] Words200V = ["Lantern", "Harbour", "Moss", "Copper", "Ferry", "Kite", "Salt", "Rain", "Night", "Small", "Garden", "Engine", "River", "Paper", "Stone"];

    /// <summary>A description as long as a real one, with chapters and links in it.</summary>
    private static string Description200V(int i) =>
        $"""
        In this made-up video we take a long look at {Words200V[i % 15].ToLowerInvariant()} and {Words200V[(i / 15) % 15].ToLowerInvariant()}, step by step.

        Chapters
        0:00 Hello
        1:25 Getting started
        4:10 The tricky part
        9:45 What's next

        Notes and tools from the video: https://example.org/notes/{i}
        The kit we used: https://shop.example.com/kit?id={i % 40}
        Our other channel: https://www.youtube.com/@madeup{i % 60}

        Thanks for watching! We read every comment, and we answer the questions in the next video. This description is long on
        purpose, as real ones are: links to the music, the gear, the sponsor of the week, a few words about the people who made
        it and a list of what's coming. None of it is real; it's here so the list holds as much as it would with real videos.
        """;

    /// <summary>Adds made-up channels and videos (pictures and descriptions included); gives the channels' ids.</summary>
    private static async Task<List<int>> SeedVideos200Async(int count, int channels, string prefix)
    {
        var store = Svc<DataStore>();
        var thumbs = Thumbs200V();
        var made = Enumerable.Range(0, channels).Select(c => new VideoChannel
        {
            YoutubeId = $"UC{prefix}{c:000000}".PadRight(24, 'x'), Title = $"Made-up channel {c + 1}", SortOrder = 1000 + c, Notify = c % 4 != 0
        }).ToList();
        await store.AddRangeAsync(made);
        var now = DateTime.Now;
        for (int start = 0; start < count; start += 1000)
        {
            var batch = Enumerable.Range(start, Math.Min(1000, count - start)).Select(i =>
            {
                var ch = made[i % channels];
                var state = (i % 10) switch { < 3 => VideoState.New, < 8 => VideoState.Seen, _ => VideoState.Watched };
                double duration = 120 + i % 3000;
                return new Video
                {
                    YoutubeId = $"{prefix}{i:000000000}"[..11], Title = $"{Words200V[i % 15]} {Words200V[(i / 15) % 15]} {Words200V[(i / 7) % 15]} — part {i % 40 + 1}",
                    Author = ch.Title, ChannelId = ch.Id, PublishedAt = now.AddHours(-i * 1.7), State = state, WatchedAt = state == VideoState.Watched ? now.AddHours(-i) : null,
                    IsSaved = i % 97 == 0, IsWatchLater = i % 89 == 0, IsShort = i % 17 == 0, Duration = duration, Position = i % 13 == 0 && state != VideoState.Watched ? duration * 0.4 : 0,
                    Views = 1000 + i * 37, Thumbnail = thumbs[i % thumbs.Count], Description = Description200V(i), CreatedAt = now.AddHours(-i * 1.7)
                };
            }).ToList();
            await store.AddRangeAsync(batch);
        }
        return made.Select(c => c.Id).ToList();
    }

    /// <summary>Takes the made-up channels away again, with their videos (for good: not into Recently deleted).</summary>
    private static Task UnseedVideos200Async(List<int> channels) => Svc<DataStore>().RunAsync(db =>
    {
        var ids = db.Videos.IgnoreQueryFilters().Where(v => v.ChannelId != null && channels.Contains(v.ChannelId.Value)).Select(v => v.Id).ToList();
        db.VideoNotes.IgnoreQueryFilters().Where(n => ids.Contains(n.VideoId)).ExecuteDelete();
        db.VideoPlaylistItems.IgnoreQueryFilters().Where(p => ids.Contains(p.VideoId)).ExecuteDelete();
        db.Videos.IgnoreQueryFilters().Where(v => ids.Contains(v.Id)).ExecuteDelete();
        db.VideoChannels.IgnoreQueryFilters().Where(c => channels.Contains(c.Id)).ExecuteDelete();
    });

    /// <summary>Runs it and waits until the window has laid out and drawn what it changed.</summary>
    private static async Task<double> Timed200V(Window window, Func<Task> act)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await act();
        window.UpdateLayout();
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        return clock.Elapsed.TotalMilliseconds;
    }

    private static Task<double> Timed200V(Window window, Action act) => Timed200V(window, () => { act(); return Task.CompletedTask; });

    // ===== the speed check =====

    private static async Task VideoPerf200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        int count = VideoCount200;
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(300);
        await vm.Shell.ForgetPageAsync("Videos");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var channels = await SeedVideos200Async(count, 60, "pf");
        await store.WaitIdleAsync();
        long dbBytes = new FileInfo(Satchel.Core.AppPaths.DatabasePath).Length;
        log.AppendLine($"  info: {count:N0} made-up videos in 60 channels added in {clock.ElapsedMilliseconds:N0} ms; the database is {dbBytes / 1048576.0:0.0} MB");
        var settings = Svc<SettingsService>().Current;
        bool ask = settings.VideoConfirmDeletes, online = settings.OnlineFeatures;
        var (groupBy, sort, size, shorts, view) = (settings.VideoGroupBy, settings.VideoSort, settings.VideoCardSize, settings.VideoHideShorts, settings.VideoView);
        // (deleting goes ahead without a window: there's Undo)
        settings.VideoConfirmDeletes = false;
        settings.VideoView = "grid";
        settings.VideoGroupBy = "none";
        settings.VideoSort = "newest";
        settings.VideoCardSize = "M";
        settings.VideoHideShorts = false;
        // nothing is fetched (a picture that isn't stored stays a dark box)
        settings.OnlineFeatures = false;
        var thumbs = Svc<VideoThumbs>();
        int newOnes = count * 3 / 10;
        try
        {
            // reading them: everything, and without the pictures and descriptions
            clock.Restart();
            var all = await store.RunAsync(db => db.Videos.ToList());
            double full = clock.Elapsed.TotalMilliseconds;
            long pictures = all.Sum(v => (long)(v.Thumbnail?.Length ?? 0)), descriptions = all.Sum(v => (long)v.Description.Length * 2);
            all = [];
            clock.Restart();
            var light = await store.RunAsync(db => db.Videos.Select(v => new { v.Id, v.YoutubeId, v.Title, v.Author, v.ChannelId, v.PublishedAt, v.State, v.IsSaved, v.IsWatchLater, v.Position, v.Duration }).ToList());
            double lean = clock.Elapsed.TotalMilliseconds;
            log.AppendLine($"  info: reading every video: {full:N0} ms with pictures ({pictures / 1048576.0:0.0} MB) and descriptions ({descriptions / 1048576.0:0.0} MB); {lean:N0} ms without ({light.Count:N0} rows)");
            light = null;

            GC.Collect();
            GC.WaitForPendingFinalizers();
            long before = GC.GetTotalMemory(true);
            int readsBefore = thumbs.Reads;
            VideosViewModel? page = null;
            double opened = await Timed200V(window, async () =>
            {
                vm.Shell.NavigateTo("Videos", "New");
                await Until(() => (page = vm.Shell.GetPage<VideosViewModel>("Videos"))?.Visible.Count > 0, 300);
            });
            if (page == null) { Check(log, false, "the Videos tab didn't open"); return; }
            page.AskBeforeDeleting = false;
            var grid = FindVisuals<ScrollViewer>(window).First(s => s.Name == "GridScroll");
            int elements = FindVisuals<FrameworkElement>(grid).Count();
            log.AppendLine($"  info: opened on New in {opened:N0} ms: {page.Visible.Count:N0} videos listed, {elements:N0} elements in the grid");
            // only the cards in sight are made, and only their pictures read (off the window's thread)
            await Until(() => FindVisuals<Controls.VideoThumb>(grid).Count(t => t.IsVisible && t.HasPicture) >= 4, 50);
            var made = FindVisuals<Controls.VideoThumb>(grid).ToList();
            int withPicture = made.Count(t => t.HasPicture), reads = thumbs.Reads - readsBefore;
            Check(log, page.Visible.Count >= newOnes && page.Rows.Count == page.Visible.Count,
                $"every new video is listed ({page.Visible.Count:N0} of {newOnes:N0} made-up ones; it was the first 300)");
            Check(log, made.Count is > 0 and <= 80 && reads <= 160 && withPicture >= 4,
                $"only the cards in sight are made ({made.Count}, {withPicture} with their pictures; {reads} pictures read)");
            Check(log, opened < 3000, $"{count:N0} videos: the tab opens quickly ({opened:N0} ms; 6,624 before)");

            var timings = new List<(string Section, double Ms)>();
            foreach (var section in new[] { "All", "Saved", "History", "Later", "Continue", "New", "All" })
                timings.Add((section, await Timed200V(window, () => page.Section = section)));
            log.AppendLine($"  info: switching (ms): {string.Join(", ", timings.Select(t => $"{t.Section} {t.Ms:N0}"))}");
            Check(log, timings.Max(t => t.Ms) < 1500, $"switching lists is quick (the slowest {timings.Max(t => t.Ms):N0} ms; about 3,500 before)");
            double search = await Timed200V(window, () => page.Query = "harbour kite");
            int found = page.Visible.Count;
            double clear = await Timed200V(window, () => page.Query = "");
            double byChannel = await Timed200V(window, () => page.GroupBy = "channel");
            // (only the made-up channels: other parts of the run may leave a video or two)
            int headers = page.Rows.OfType<VideoSection>().Count(h => h.Title.StartsWith("Made-up channel", StringComparison.Ordinal));
            double noGroups = await Timed200V(window, () => page.GroupBy = "none");
            double small = await Timed200V(window, () => page.CardSize = "S");
            double medium = await Timed200V(window, () => page.CardSize = "M");
            log.AppendLine($"  info: search {search:N0} ms ({found} found), cleared {clear:N0}, by channel {byChannel:N0} ({headers} headers), no groups {noGroups:N0}, small cards {small:N0}, medium {medium:N0}");
            Check(log, new[] { search, clear, byChannel, noGroups }.Max() < 1500 && headers == 60, "searching and grouping are quick; by channel: a header for each of the 60");

            // the mouse wheel (what scrolling is, mostly): 60 notches down
            var wheel = new List<double>();
            for (int i = 0; i < 60; i++)
            {
                wheel.Add(await Timed200V(window, () => grid.ScrollToVerticalOffset(grid.VerticalOffset + 48)));
                await Task.Delay(16);
            }
            // pages down, then jumps of a twentieth of the list (dragging the scroll bar)
            var pages = new List<double>();
            for (int i = 0; i < 10; i++)
            {
                pages.Add(await Timed200V(window, () => grid.PageDown()));
                await Task.Delay(30);
            }
            var jumps = new List<double>();
            for (int i = 1; i <= 20; i++)
            {
                jumps.Add(await Timed200V(window, () => grid.ScrollToVerticalOffset(grid.ScrollableHeight * i / 20)));
                await Task.Delay(30);
            }
            log.AppendLine($"  info: scrolling All — the wheel: {wheel.Average():0.0} ms a notch, the slowest {wheel.Max():N0}; a page: {pages.Average():N0} ms, the slowest {pages.Max():N0}; "
                           + $"a twentieth of the list: {jumps.Average():N0} ms, the slowest {jumps.Max():N0} (the first {jumps[0]:N0})");
            await Until(() => FindVisuals<Controls.VideoThumb>(grid).Count(t => t.IsVisible && t.HasPicture) >= 4, 50);
            var last = page.Visible[^1];
            bool lastShown = FindVisuals<Controls.VideoThumb>(grid).Any(t => t.IsVisible && ReferenceEquals(t.Video, last));
            Check(log, lastShown, "scrolled to the end: the last video's card is there");
            Check(log, wheel.Average() < 25 && pages.Max() < 400, $"scrolling stays smooth (the wheel {wheel.Average():0.0} ms a notch; a page {pages.Max():N0} ms at most)");
            Capture(window, Path.Combine(dir, "videos-many-end.png"));
            grid.ScrollToVerticalOffset(0);
            window.UpdateLayout();
            var top = page.Visible.Where(v => v.YoutubeId.StartsWith("pf", StringComparison.Ordinal)).Take(8).Select(v => v.Id).ToHashSet();
            int TopShown() => FindVisuals<Controls.VideoThumb>(grid).Count(t => t.Video != null && top.Contains(t.Video.Id) && t.IsVisible && t.HasPicture);
            await Until(() => TopShown() >= 8, 50);

            double reload = await Timed200V(window, () => Reload1411(page));
            log.AppendLine($"  info: reloaded as after a check that found something: {reload:N0} ms");
            // every card is made again for the new list: the pictures in memory show at once (no dark boxes in between)
            int keptPictures = TopShown();
            Check(log, keptPictures >= 8, $"after a reload the cards keep their pictures at once ({keptPictures} of the first 8)");
            GC.Collect();
            GC.WaitForPendingFinalizers();
            long after = GC.GetTotalMemory(true);
            double held = (after - before) / 1048576.0;
            log.AppendLine($"  info: the tab holds about {held:0} MB; {thumbs.InMemory.Count} pictures in memory ({thumbs.InMemory.Bytes / 1048576.0:0.0} MB)");
            Check(log, held < 90 && reload < 2500, $"it holds less (about {held:0} MB; 176 before) and reloads quickly ({reload:N0} ms; 4,022 before)");
            Capture(window, Path.Combine(dir, "videos-many.png"));

            page.Section = "New";
            await Task.Delay(200);
            int recentBefore = store.Run(db => db.RecentChanges.Count());
            double seen = await Timed200V(window, () => page.MarkAllSeenCommand.ExecuteAsync(null));
            int newLeft = store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => v.State == VideoState.New && v.ChannelId != null && channels.Contains(v.ChannelId.Value)));
            int recentAdded = store.Run(db => db.RecentChanges.Count()) - recentBefore;
            Check(log, newLeft == 0 && page.NewCount == 0 && seen < 1500 && recentAdded <= 1,
                $"Mark all seen: {newOnes:N0} videos in one go ({seen:N0} ms; 5,035 before), {newLeft} new left, {recentAdded} lines in Recently changed");
            page.Section = "All";
            await Task.Delay(200);
            var one = page.Visible[5];
            double later = await Timed200V(window, () => page.ToggleWatchLaterCommand.ExecuteAsync(one));
            double unlater = await Timed200V(window, () => page.ToggleWatchLaterCommand.ExecuteAsync(one));
            int oneId = one.Id;
            bool kept = store.Run(db => db.Videos.IgnoreQueryFilters().Any(v => v.Id == oneId && v.Thumbnail != null && !v.IsWatchLater));
            Check(log, kept && one.LacksThumbnail && one.Thumbnail == null, "a video saved from the list (read without its picture) keeps its stored picture");
            var victim = page.Visible[7];
            int victimId = victim.Id;
            var toasts = Svc<ToastService>();
            double delete = await Timed200V(window, () => page.DeleteVideoCommand.ExecuteAsync(victim));
            log.AppendLine($"  info: mark all seen {seen:N0} ms, watch later {later:N0} / {unlater:N0} ms, delete one {delete:N0} ms");
            Check(log, !Exists1411(victimId) && page.Visible.All(v => v.Id != victimId) && delete < 1500, $"deleting one is quick ({delete:N0} ms; 3,736 before)");
            var undo = toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && !t.IsClosing);
            undo?.ActCommand.Execute(null);
            await Until(() => Exists1411(victimId) && Card1411(page, victimId) != null, 80);
            var back = store.Run(db => db.Videos.IgnoreQueryFilters().Where(v => v.Id == victimId).Select(v => new { v.Thumbnail, v.Description }).FirstOrDefault());
            bool unmarked = !(await Svc<VideoFeedService>().DeletedIdsAsync()).Contains(victim.YoutubeId);
            Check(log, undo != null && back is { Thumbnail.Length: > 1000, Description.Length: > 100 } && unmarked,
                $"Undo brings it back from Recently deleted with its picture and description ({back?.Thumbnail?.Length ?? 0} bytes), not marked deleted");

            // after 1.6.2: a thousand at once — a run of them picked (a click, then Shift+click), deleted in one go into one entry
            // of Recently deleted, and back with one Undo
            var run = page.Visible.Skip(10).Take(1000).ToList();
            var runIds = run.Select(v => v.Id).ToList();
            page.TogglePick(run[0]);
            double picking = await Timed200V(window, () => { page.PickRangeTo(run[^1]); return Task.CompletedTask; });
            int binBefore = store.Run(db => db.BinEntries.Count());
            double bulk = await Timed200V(window, () => page.DeletePickedCommand.ExecuteAsync(null));
            int left = store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => runIds.Contains(v.Id)));
            var binEntry = store.Run(db => db.BinEntries.OrderByDescending(b => b.Id).Select(b => new { b.Count, b.ItemType }).First());
            Check(log, page.PickedCount == 0 && left == 0 && page.Visible.All(v => !runIds.Contains(v.Id)) && store.Run(db => db.BinEntries.Count()) == binBefore + 1
                       && binEntry is { Count: 1000, ItemType: "Video" } && picking < 500 && bulk < 5000,
                $"1,000 picked ({picking:N0} ms) and deleted at once ({bulk:N0} ms): one entry in Recently deleted ({binEntry.Count:N0} videos)");
            var bulkUndo = toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && !t.IsClosing);
            clock.Restart();
            bulkUndo?.ActCommand.Execute(null);
            await Until(() => page.Visible.Count(v => runIds.Contains(v.Id)) == 1000, 300);
            double restored = clock.Elapsed.TotalMilliseconds;
            int marksLeft = (await Svc<VideoFeedService>().DeletedIdsAsync()).Count(id => id.StartsWith("pf", StringComparison.Ordinal));
            Check(log, bulkUndo != null && page.Visible.Count(v => runIds.Contains(v.Id)) == 1000 && marksLeft == 0,
                $"one Undo brings the 1,000 back ({restored:N0} ms), none left marked deleted");

            clock.Restart();
            var index = await Svc<SearchService>().BuildIndexAsync();
            double palette = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            var known = await Svc<VideoFeedService>().KnownIdsAsync();
            double ids = clock.Elapsed.TotalMilliseconds;
            log.AppendLine($"  info: the search box's index {palette:N0} ms ({index.Count:N0} entries); the feed's known ids {ids:N0} ms ({known.Count:N0})");
            Check(log, palette < 600, $"the search box's index skips the pictures ({palette:N0} ms; 793 before)");

            // after 1.6.2: a tidy-up of thousands (seen, never watched, for half a year), and its Undo
            var rules = new VideoTidy.Rules(true, 180, false, 365, false, 60, false, 30, false, 200);
            clock.Restart();
            var tidyRows = await store.RunAsync(db => VideoTidy.Read(db, VideoTidy.Busy()));
            var tidyPlan = VideoTidy.Make(tidyRows, rules, DateTime.Now);
            double counted = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            var tidied = await VideoTidy.RunAsync(store, rules, VideoTidy.Busy(), DateTime.Now);
            double tidyMs = clock.Elapsed.TotalMilliseconds;
            int tidyLeft = tidied == null ? -1 : store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => tidyPlan.Ids.Contains(v.Id)));
            clock.Restart();
            var tidyBack = tidied == null ? null : (await store.RestoreFromBinAsync(tidied.Entry)).Problem;
            double tidyUndo = clock.Elapsed.TotalMilliseconds;
            int tidyAgain = store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => tidyPlan.Ids.Contains(v.Id)));
            log.AppendLine($"  info: tidy-up of {tidied?.Count ?? 0:N0} videos (pictures {Core.Format.Bytes(tidied?.Bytes ?? 0)}): counted in {counted:N0} ms, deleted in {tidyMs:N0} ms, Undo {tidyUndo:N0} ms");
            Check(log, tidied != null && tidied.Count == tidyPlan.Ids.Count && tidied.Count > 1000 && tidyLeft == 0 && tidyBack == null && tidyAgain == tidyPlan.Ids.Count
                       && counted < 1500 && tidyMs < 20000 && tidyUndo < 20000,
                $"a tidy-up of {tidied?.Count ?? 0:N0} videos: counted in {counted:N0} ms, deleted in {tidyMs:N0} ms, all back with Undo in {tidyUndo:N0} ms");
        }
        finally
        {
            settings.VideoConfirmDeletes = ask;
            settings.OnlineFeatures = online;
            (settings.VideoGroupBy, settings.VideoSort, settings.VideoCardSize, settings.VideoHideShorts, settings.VideoView) = (groupBy, sort, size, shorts, view);
            vm.Shell.NavigateTo("Dashboard");
            await Task.Delay(300);
            await vm.Shell.ForgetPageAsync("Videos");
            await UnseedVideos200Async(channels);
        }
    }

    // ===== helpers for the cards =====

    /// <summary>A video's card in the grid (while it's made: in sight, or near).</summary>
    private static FrameworkElement? Card200V(Views.Pages.VideosView view, Video video) =>
        view.VideoList.ItemContainerGenerator.ContainerFromItem(video) as FrameworkElement;

    /// <summary>A point of an element (fractions of its size), in the window.</summary>
    private static Point At200V(Window window, FrameworkElement element, double fx = 0.5, double fy = 0.5) =>
        element.TranslatePoint(new Point(element.ActualWidth * fx, element.ActualHeight * fy), window);

    /// <summary>The page's video menu.</summary>
    private static ContextMenu Menu200V(Views.Pages.VideosView view) => (ContextMenu)view.FindResource("VideoMenu");

    /// <summary>Opens the Videos tab on a list, with some made-up videos (nothing goes online).</summary>
    private static async Task<(VideosViewModel Page, Views.Pages.VideosView View)?> OpenVideos200Async(MainWindow window, MainWindowViewModel vm, string section)
    {
        VideosViewModel? page = null;
        vm.Shell!.NavigateTo("Videos", section);
        await Until(() => (page = vm.Shell.GetPage<VideosViewModel>("Videos"))?.Visible.Count > 0, 100);
        await Task.Delay(300);
        window.UpdateLayout();
        if (page == null || FindVisuals<Views.Pages.VideosView>(window).FirstOrDefault(v => v.IsVisible) is not { } view) return null;
        return (page, view);
    }

    // ===== Save on every card =====

    /// <summary>
    /// A card's Save button (after 1.6.2): into Saved without opening the video, still new, not in Watch later; lit while saved
    /// and a mark on the card; the menu's Save / Remove from Saved; the menu key; small cards keep room for it.
    /// </summary>
    private static async Task VideoSave200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(300);
        await vm.Shell.ForgetPageAsync("Videos");
        var channels = await SeedVideos200Async(40, 4, "sv");
        var settings = Svc<SettingsService>().Current;
        var (size, online, groupBy, sort, view0) = (settings.VideoCardSize, settings.OnlineFeatures, settings.VideoGroupBy, settings.VideoSort, settings.VideoView);
        settings.OnlineFeatures = false;
        settings.VideoView = "grid";
        settings.VideoCardSize = "M";
        settings.VideoGroupBy = "none";
        settings.VideoSort = "newest";
        log.AppendLine("  info: " + SimMouse.Prepare(window));
        var away = new Point(5, window.ActualHeight - 5);
        try
        {
            if (await OpenVideos200Async(window, vm, "New") is not { } opened) { Check(log, false, "the Videos tab didn't open"); return; }
            var (page, view) = opened;
            var video = page.Visible.First(v => !v.IsSaved && v.YoutubeId.StartsWith("sv", StringComparison.Ordinal));
            int id = video.Id, savedBefore = page.SavedCount;
            var card = Card200V(view, video)!;
            // as when the window is in use: a click on a card's button mustn't leave the focus there (the buttons would stay up)
            window.Activate();
            await Task.Delay(100);
            // the mouse over the card: its buttons come (made only then), Save first
            SimMouse.MoveTo(window, At200V(window, card, 0.5, 0.3));
            await Task.Delay(200);
            var save = FindVisuals<Button>(card).FirstOrDefault(b => b.Name == "save" && b.IsVisible);
            var badge = FindVisuals<Border>(card).First(b => b.Name == "newBadge");
            Check(log, save != null && save.ToolTip as string == "Save — keep it in Saved" && !badge.IsVisible,
                $"under the mouse the card shows Save ({save?.ToolTip}), over the NEW badge (hidden meanwhile)");
            Capture(window, Path.Combine(dir, "video-save-hover.png"));
            if (save == null) return;
            await SimMouse.ClickAsync(window, At200V(window, save));
            await Until(() => store.Run(db => db.Videos.Any(v => v.Id == id && v.IsSaved)), 30);
            await Task.Delay(100);
            var row = store.Run(db => db.Videos.Where(v => v.Id == id).Select(v => new { v.IsSaved, v.State, v.IsWatchLater }).First());
            Check(log, row.IsSaved && row.State == VideoState.New && !row.IsWatchLater && page.SavedCount == savedBefore + 1 && page.Playing == null && !page.IsPlaying,
                $"a click on Save: in Saved, still new, not in Watch later, not opened (Saved {savedBefore} → {page.SavedCount})");
            Check(log, save.ToolTip as string == "Saved — click to take it out of Saved" && ReferenceEquals(save.Background, window.FindResource("AccentBrush")),
                "the button stays lit while it's saved");
            // the mouse away: a mark on the card says so
            SimMouse.MoveTo(window, away);
            await Task.Delay(200);
            var mark = FindVisuals<Border>(card).FirstOrDefault(b => b.Name == "savedMark");
            Check(log, mark?.IsVisible == true && FindVisuals<ContentControl>(card).First(c => c.Name == "actions").Visibility != Visibility.Visible && badge.IsVisible
                       && !card.IsKeyboardFocusWithin,
                $"away from the mouse: the buttons go, a bookmark mark stays on the card, NEW is back (the focus: {Keyboard.FocusedElement?.GetType().Name ?? "none"})");
            Capture(window, Path.Combine(dir, "video-save-mark.png"));

            // in Saved; the right-click menu says Remove from Saved, and does it
            page.Section = "Saved";
            await Task.Delay(300);
            window.UpdateLayout();
            Check(log, page.Visible.Any(v => v.Id == id), "it's on the Saved list");
            card = Card200V(view, page.Visible.First(v => v.Id == id))!;
            await SimMouse.ClickAsync(window, At200V(window, card, 0.5, 0.3), right: true);
            await Task.Delay(400);
            var menu = Menu200V(view);
            var items = menu.Items.OfType<MenuItem>().ToList();
            Check(log, menu.IsOpen && menu.DataContext is Video { Id: var menuId } && menuId == id && items[0].Header as string == "Remove from Saved"
                       && items[1].Header as string == "Watch later",
                $"a right click: {string.Join(" · ", items.Where(i => i.Visibility == Visibility.Visible).Select(i => i.Header))}");
            Check(log, items.Where(i => i.Command != null && i.Visibility == Visibility.Visible).All(i => ReferenceEquals(i.CommandParameter, menu.DataContext)), "its commands are about that video");
            Capture(window, Path.Combine(dir, "video-save-menu.png"));
            var (command, parameter) = (items[0].Command, items[0].CommandParameter);
            menu.IsOpen = false;
            if (command is CommunityToolkit.Mvvm.Input.IAsyncRelayCommand run) await run.ExecuteAsync(parameter);
            await Until(() => store.Run(db => db.Videos.Any(v => v.Id == id && !v.IsSaved)), 30);
            await Task.Delay(300);
            Check(log, page.Visible.All(v => v.Id != id) && page.SavedCount == savedBefore, $"Remove from Saved: it leaves the list (Saved: {page.SavedCount})");

            // the menu key on a card opens its menu
            page.Section = "New";
            await Task.Delay(300);
            window.UpdateLayout();
            var second = page.Visible[1];
            var own = FindVisuals<Button>(Card200V(view, second)!).First();
            Press(own, Key.Apps);
            await Task.Delay(300);
            Check(log, menu.IsOpen && ReferenceEquals(menu.DataContext, second), "the menu key on a card opens its menu");
            menu.IsOpen = false;

            // small cards: the buttons still fit (the mini player leaves for the menu)
            page.CardSize = "S";
            await Task.Delay(300);
            window.UpdateLayout();
            card = Card200V(view, page.Visible[2])!;
            SimMouse.MoveTo(window, At200V(window, card, 0.5, 0.3));
            await Task.Delay(200);
            var bar = FindVisuals<ContentControl>(card).First(c => c.Name == "actions");
            var shown = FindVisuals<Button>(bar).Where(b => b.IsVisible).ToList();
            double left = bar.TranslatePoint(new Point(0, 0), card).X;
            Check(log, shown.Any(b => b.Name == "save") && shown.All(b => b.Name != "mini") && left >= 0,
                $"small cards: the buttons fit ({shown.Count} of them, from {left:0} px in a {card.ActualWidth:0} px card)");
            Capture(window, Path.Combine(dir, "video-save-small.png"));
            SimMouse.MoveTo(window, away);
        }
        finally
        {
            (settings.VideoCardSize, settings.OnlineFeatures, settings.VideoGroupBy, settings.VideoSort, settings.VideoView) = (size, online, groupBy, sort, view0);
            vm.Shell.NavigateTo("Dashboard");
            await Task.Delay(300);
            await vm.Shell.ForgetPageAsync("Videos");
            await UnseedVideos200Async(channels);
        }
    }

    // ===== Picking several =====

    /// <summary>
    /// Picking several videos (after 1.6.2): a card's tick, a click once picking, Ctrl+click, Shift+click for a run, Ctrl+A, Esc;
    /// the bar: Save, Watch later, Watched, Mark seen (each with Undo), Delete (one entry in Recently deleted, one Undo); the pick
    /// follows a search and goes with another list; a line's tick in the list view.
    /// </summary>
    private static async Task VideoPick200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(300);
        await vm.Shell.ForgetPageAsync("Videos");
        var channels = await SeedVideos200Async(40, 4, "vp");
        var settings = Svc<SettingsService>().Current;
        var (mode, online, groupBy, sort, size, ask) = (settings.VideoView, settings.OnlineFeatures, settings.VideoGroupBy, settings.VideoSort, settings.VideoCardSize, settings.VideoConfirmDeletes);
        settings.OnlineFeatures = false;
        settings.VideoView = "grid";
        settings.VideoGroupBy = "none";
        settings.VideoSort = "newest";
        settings.VideoCardSize = "M";
        // (deleting goes ahead without a window: there's Undo)
        settings.VideoConfirmDeletes = false;
        log.AppendLine("  info: " + SimMouse.Prepare(window));
        var away = new Point(5, window.ActualHeight - 5);
        void Undo() => toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && !t.IsClosing)?.ActCommand.Execute(null);
        List<int> Ids(IEnumerable<Video> videos) => videos.Select(v => v.Id).ToList();
        try
        {
            if (await OpenVideos200Async(window, vm, "All") is not { } opened) { Check(log, false, "the Videos tab didn't open"); return; }
            var (page, view) = opened;
            // (it opens on New while there's something new)
            page.Section = "All";
            await Task.Delay(300);
            window.UpdateLayout();
            var mine = page.Visible.Where(v => v.YoutubeId.StartsWith("vp", StringComparison.Ordinal)).ToList();
            Check(log, mine.Count == 40, $"all 40 made-up videos listed ({mine.Count})");
            FrameworkElement Tick(Video v) => FindVisuals<ContentControl>(Card200V(view, v)!).First(c => c.Name == "tick");

            // the tick under the mouse; a click on it picks (the video doesn't start)
            var first = mine[0];
            var card = Card200V(view, first)!;
            SimMouse.MoveTo(window, At200V(window, card, 0.5, 0.3));
            await Task.Delay(200);
            var tick = Tick(first);
            Check(log, tick.IsVisible && !FindVisuals<Border>(card).First(b => b.Name == "newBadge").IsVisible, "under the mouse a card shows its tick, where NEW was");
            await SimMouse.ClickAsync(window, At200V(window, tick));
            await Task.Delay(200);
            Check(log, first.IsPicked && page.PickedCount == 1 && page.Playing == null && view.PickBar.IsVisible && view.PickedLabel.Text == "1 video picked",
                $"a click on the tick picks it, the video doesn't start; the bar comes: \"{view.PickedLabel.Text}\"");
            // once picking: every card has its tick, a click picks
            SimMouse.MoveTo(window, away);
            await Task.Delay(150);
            Check(log, Tick(mine[3]).IsVisible, "while picking every card shows its tick");
            await SimMouse.ClickAsync(window, At200V(window, Card200V(view, mine[2])!, 0.5, 0.3));
            await Task.Delay(150);
            Check(log, mine[2].IsPicked && page.PickedCount == 2 && page.Playing == null, "while picking, a click on a card picks it");
            // Shift+click: the run from the last one clicked
            SimMouse.Key(0x10, true);
            SimMouse.Key(0xA0, true);
            await SimMouse.ClickAsync(window, At200V(window, Card200V(view, mine[6])!, 0.5, 0.3));
            SimMouse.Key(0x10, false);
            SimMouse.Key(0xA0, false);
            await Task.Delay(150);
            int run = page.Visible.IndexOf(mine[6]) - page.Visible.IndexOf(mine[2]) + 1;
            Check(log, mine.Take(7).Skip(2).All(v => v.IsPicked) && !mine[1].IsPicked && page.PickedCount == 1 + run && Keyboard.FocusedElement is Button { Name: "open" },
                $"Shift+click picks the run from the last one ({page.PickedCount} picked); the keys go to the video clicked");
            // the tick again: let go
            await SimMouse.ClickAsync(window, At200V(window, Tick(mine[4])));
            await Task.Delay(150);
            Check(log, !mine[4].IsPicked && page.PickedCount == run, "a picked one's tick lets it go");
            var edge = FindVisuals<Border>(Card200V(view, mine[2])!).First(b => b.Name == "pickedEdge");
            Check(log, edge.IsVisible && !FindVisuals<Border>(Card200V(view, mine[1])!).First(b => b.Name == "pickedEdge").IsVisible, "a picked card has an edge round its picture");
            Capture(window, Path.Combine(dir, "video-pick.png"));
            // Space on the video clicked last (the keys go to it): picked or let go, each time
            var focused = Keyboard.FocusedElement as Button;
            var focusedVideo = focused?.DataContext as Video;
            bool wasPicked = focusedVideo?.IsPicked ?? false;
            if (focused != null) Press(focused, Key.Space);
            bool flipped = focusedVideo != null && focusedVideo.IsPicked != wasPicked;
            if (focused != null) Press(focused, Key.Space);
            Check(log, flipped && focusedVideo!.IsPicked == wasPicked && page.Playing == null, "Space on a video, while picking, picks it or lets it go (it doesn't start)");
            var gridScroll = FindVisuals<ScrollViewer>(view.VideoList).First();
            Check(log, gridScroll.Padding.Bottom >= 60, "while picking the list ends above the bar");
            // Esc: none picked
            Press(view, Key.Escape);
            await Task.Delay(150);
            Check(log, page.PickedCount == 0 && mine.All(v => !v.IsPicked) && !view.PickBar.IsVisible && gridScroll.Padding.Bottom == 0, "Esc lets them all go; the bar goes");
            // Ctrl+click without picking first
            SimMouse.Ctrl(true);
            await SimMouse.ClickAsync(window, At200V(window, Card200V(view, mine[1])!, 0.5, 0.3));
            SimMouse.Ctrl(false);
            await Task.Delay(150);
            Check(log, mine[1].IsPicked && page.PickedCount == 1 && page.Playing == null, "Ctrl+click picks one, the video doesn't start");
            // Ctrl+A: the whole list
            SimMouse.Ctrl(true);
            Press(view, Key.A);
            SimMouse.Ctrl(false);
            await Task.Delay(150);
            Check(log, page.PickedCount == page.Visible.Count && view.PickedLabel.Text == $"{page.Visible.Count} videos picked", $"Ctrl+A picks the whole list ({page.PickedCount})");
            Press(view, Key.Escape);

            // Save, for several; Undo puts back what each was
            var some = mine.Skip(10).Take(6).ToList();
            var wasSaved = some.Where(v => v.IsSaved).Select(v => v.Id).ToHashSet();
            foreach (var v in some) page.TogglePick(v);
            var saveButton = FindVisuals<Button>(view.PickBar).First(b => AutomationProperties.GetName(b) == "Save");
            await SimMouse.ClickAsync(window, At200V(window, saveButton));
            var ids = Ids(some);
            await Until(() => store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => ids.Contains(v.Id) && v.IsSaved)) == 6, 40);
            Check(log, some.All(v => v.IsSaved) && page.PickedCount == 0, "Save on the bar: all six saved, the pick done with");
            Undo();
            await Until(() => store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => ids.Contains(v.Id) && v.IsSaved)) == wasSaved.Count, 40);
            await Task.Delay(200);
            Check(log, some.All(v => v.IsSaved == wasSaved.Contains(v.Id)), $"Undo: each is as it was ({wasSaved.Count} of them were saved before)");
            // Watch later and Watched, the same way
            foreach (var v in some) page.TogglePick(v);
            await page.PickedWatchLaterCommand.ExecuteAsync(null);
            bool later = store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => ids.Contains(v.Id) && v.IsWatchLater)) == 6;
            foreach (var v in some) page.TogglePick(v);
            await page.MarkPickedWatchedCommand.ExecuteAsync(null);
            bool watched = store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => ids.Contains(v.Id) && v.State == VideoState.Watched && v.WatchedAt != null)) == 6;
            Undo();
            // (the list's copies are put back after the database)
            await Until(() => some.Count(v => v.State == VideoState.Watched) == 0, 40);
            int stillWatched = store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => ids.Contains(v.Id) && v.State == VideoState.Watched));
            Check(log, later && watched && stillWatched == 0 && some.All(v => v.State != VideoState.Watched && v.IsWatchLater),
                $"Watch later and Watched for several (in Watch later: {later}, watched: {watched}); Watched undone, Watch later kept ({stillWatched} still watched)");

            // the pick follows a search, and goes with another list
            foreach (var v in mine.Take(8)) page.TogglePick(v);
            var keep = mine.Take(8).Where(v => v.Title.Contains("Copper", StringComparison.Ordinal)).ToList();
            page.Query = "Copper";
            await Task.Delay(300);
            Check(log, keep.Count > 0 && keep.Count < 8 && page.PickedCount == keep.Count && keep.All(v => v.IsPicked) && mine.Take(8).Except(keep).All(v => !v.IsPicked),
                $"a search keeps picked only what it still lists ({page.PickedCount} of 8): nothing unseen is deleted");
            page.Query = "";
            await Task.Delay(300);
            Check(log, page.PickedCount == keep.Count && mine.Take(8).Count(v => v.IsPicked) == keep.Count, "the search cleared, the others come back without their ticks");
            page.Section = "Saved";
            await Task.Delay(300);
            Check(log, page.PickedCount == 0 && !view.PickBar.IsVisible, "another list: none picked");

            // Mark seen, from New: they leave it; Undo, back
            page.Section = "New";
            await Task.Delay(300);
            window.UpdateLayout();
            var fresh = page.Visible.Where(v => v.YoutubeId.StartsWith("vp", StringComparison.Ordinal)).Take(3).ToList();
            foreach (var v in fresh) page.TogglePick(v);
            await Task.Delay(150);
            Check(log, view.PickBar.IsVisible && FindVisuals<Button>(view.PickBar).Any(b => AutomationProperties.GetName(b) == "Mark seen" && b.IsVisible), "in New the bar has Mark seen");
            int newBefore = page.NewCount;
            await page.MarkPickedSeenCommand.ExecuteAsync(null);
            await Task.Delay(200);
            bool left = fresh.All(v => !page.Visible.Contains(v)) && page.NewCount == newBefore - 3;
            Undo();
            await Until(() => fresh.All(v => page.Visible.Any(x => x.Id == v.Id)), 40);
            Check(log, left && page.NewCount == newBefore, $"Mark seen: the three leave New; Undo brings them back ({page.NewCount} new)");

            // Delete: one entry in Recently deleted for them all, one Undo
            page.Section = "All";
            await Task.Delay(300);
            window.UpdateLayout();
            var doomed = page.Visible.Where(v => v.YoutubeId.StartsWith("vp", StringComparison.Ordinal)).Skip(20).Take(5).ToList();
            var doomedIds = Ids(doomed);
            foreach (var v in doomed) page.TogglePick(v);
            int binBefore = store.Run(db => db.BinEntries.Count());
            Press(view, Key.Delete);
            await Until(() => store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => doomedIds.Contains(v.Id))) == 0, 40);
            await Task.Delay(200);
            var entry = store.Run(db => db.BinEntries.OrderByDescending(b => b.Id).Select(b => new { b.Count, b.Title, b.ItemType }).First());
            var marks = await Svc<VideoFeedService>().DeletedIdsAsync();
            Check(log, store.Run(db => db.BinEntries.Count()) == binBefore + 1 && entry is { Count: 5, ItemType: "Video" } && entry.Title.EndsWith("and 3 more", StringComparison.Ordinal)
                       && doomed.All(v => marks.Contains(v.YoutubeId)) && page.Visible.All(v => !doomedIds.Contains(v.Id)) && page.PickedCount == 0,
                $"Del: the five go as one entry in Recently deleted (\"{entry.Title}\"), marked deleted so their channels won't bring them back");
            Undo();
            await Until(() => page.Visible.Count(v => doomedIds.Contains(v.Id)) == 5, 60);
            marks = await Svc<VideoFeedService>().DeletedIdsAsync();
            Check(log, page.Visible.Count(v => doomedIds.Contains(v.Id)) == 5 && doomed.All(v => !marks.Contains(v.YoutubeId)), "one Undo brings the five back");

            // the list view: a line's tick, and its tint
            page.ViewMode = "list";
            await Task.Delay(400);
            window.UpdateLayout();
            var lineVideo = page.Visible.First(v => v.YoutubeId.StartsWith("vp", StringComparison.Ordinal));
            var line = Card200V(view, lineVideo)!;
            SimMouse.MoveTo(window, At200V(window, line, 0.5, 0.5));
            await Task.Delay(200);
            await SimMouse.ClickAsync(window, At200V(window, Tick(lineVideo)));
            await Task.Delay(200);
            var open = FindVisuals<Button>(line).First(b => b.Name == "open");
            Check(log, lineVideo.IsPicked && page.Playing == null && ReferenceEquals(open.Background, window.FindResource("AccentSubtleBrush")),
                "the list view: a line's tick picks it, and the line is tinted");
            SimMouse.MoveTo(window, away);
            foreach (var v in page.Visible.Where(v => v.YoutubeId.StartsWith("vp", StringComparison.Ordinal)).Skip(2).Take(2)) page.TogglePick(v);
            await Task.Delay(200);
            Capture(window, Path.Combine(dir, "video-pick-list.png"));
            page.ClearPick();
        }
        finally
        {
            SimMouse.Ctrl(false);
            SimMouse.MoveTo(window, away);
            (settings.VideoView, settings.OnlineFeatures, settings.VideoGroupBy, settings.VideoSort, settings.VideoCardSize, settings.VideoConfirmDeletes) = (mode, online, groupBy, sort, size, ask);
            vm.Shell.NavigateTo("Dashboard");
            await Task.Delay(300);
            await vm.Shell.ForgetPageAsync("Videos");
            await UnseedVideos200Async(channels);
        }
    }

    // ===== Tidy up =====

    /// <summary>
    /// The tidy-up (after 1.6.2): each rule finds what it should (seen, watched, never opened, Shorts, per channel) and never a
    /// video you keep (saved, Watch later, downloaded, in a playlist, with notes, half-watched, playing); the window counts as the
    /// rules change; Delete: one entry in Recently deleted, marked deleted, one Undo; on its own once a day, a note in the bell.
    /// </summary>
    private static async Task VideoTidy200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var feed = Svc<VideoFeedService>();
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(300);
        await vm.Shell.ForgetPageAsync("Videos");
        var channels = await SeedVideos200Async(200, 4, "vt");
        var now = DateTime.Now;
        var settings = Svc<SettingsService>().Current;
        var before = (settings.VideoTidySeen, settings.VideoTidySeenDays, settings.VideoTidyWatched, settings.VideoTidyWatchedDays, settings.VideoTidyNew,
            settings.VideoTidyNewDays, settings.VideoTidyShorts, settings.VideoTidyShortsDays, settings.VideoTidyPerChannel, settings.VideoTidyPerChannelKeep);
        var (auto, lastAuto, online, groupBy) = (settings.VideoTidyAuto, settings.VideoTidyLastAuto, settings.OnlineFeatures, settings.VideoGroupBy);
        settings.OnlineFeatures = false;
        settings.VideoGroupBy = "none";
        int? playlistId = null;
        try
        {
            // the made-up videos: i = 0…199, 1.7 hours apart (the oldest two weeks old); by i % 10 new, seen or watched (watched i hours ago)
            var ids = store.Run(db => db.Videos.AsNoTracking().Where(v => v.ChannelId != null && channels.Contains(v.ChannelId.Value))
                .Select(v => new { v.Id, v.YoutubeId }).ToList()).ToDictionary(v => int.Parse(v.YoutubeId[2..], System.Globalization.CultureInfo.InvariantCulture), v => v.Id);
            var mine = ids.Values.ToHashSet();
            // kept for their own reasons: a note (103), in a playlist (105), downloaded (106), playing (107)
            await store.RunAsync(db =>
            {
                db.VideoNotes.Add(new VideoNote { VideoId = ids[103], Seconds = 12, Text = "A made-up note" });
                var list = new VideoPlaylist { Name = "Tidy test (made up)" };
                db.VideoPlaylists.Add(list);
                db.SaveChanges();
                db.VideoPlaylistItems.Add(new VideoPlaylistItem { PlaylistId = list.Id, VideoId = ids[105], SortOrder = 1 });
                db.SaveChanges();
                playlistId = list.Id;
                var downloaded = db.Videos.AsTracking().First(v => v.Id == ids[106]);
                downloaded.DownloadFile = "Made-up video [vt000000106].mp4";
                db.SaveChanges();
            });
            VideoTidy.Playing.Add(ids[107]);
            int[] special = [103, 105, 106, 107];
            VideoState StateOf(int i) => (i % 10) switch { < 3 => VideoState.New, < 8 => VideoState.Seen, _ => VideoState.Watched };
            bool Kept(int i) => i % 97 == 0 || i % 89 == 0 || i % 13 == 0 && StateOf(i) != VideoState.Watched || special.Contains(i);
            HashSet<int> Expect(Func<int, bool> rule) => Enumerable.Range(0, 200).Where(i => rule(i) && !Kept(i)).Select(i => ids[i]).ToHashSet();
            List<int> Mine(VideoTidy.Plan p) => p.Ids.Where(mine.Contains).ToList();
            var rows = await store.RunAsync(db => VideoTidy.Read(db, VideoTidy.Busy()));
            VideoTidy.Rules Only(string rule) => new(rule == "seen", 7, rule == "watched", 7, rule == "new", 7, rule == "shorts", 3, rule == "channel", 25);
            foreach (var (rule, expect) in new (string, HashSet<int>)[]
                     {
                         ("seen", Expect(i => StateOf(i) == VideoState.Seen && i * 1.7 > 168)),
                         ("watched", Expect(i => StateOf(i) == VideoState.Watched && i >= 168)),
                         ("new", Expect(i => StateOf(i) == VideoState.New && i * 1.7 > 168)),
                         ("shorts", Expect(i => i % 17 == 0 && i * 1.7 > 72)),
                         ("channel", Expect(i => i >= 100)),
                     })
            {
                var found = Mine(VideoTidy.Make(rows, Only(rule), now));
                Check(log, found.Count == expect.Count && found.All(expect.Contains), $"{rule}: {found.Count} found ({expect.Count} meant)");
            }
            var seenPlan = VideoTidy.Make(rows, Only("seen"), now);
            Check(log, special.All(i => !seenPlan.Ids.Contains(ids[i])) && seenPlan.Kept >= special.Length,
                $"never a video with notes, in a playlist, downloaded or playing ({seenPlan.Kept} kept), nor saved, in Watch later or half-watched");

            // the window: from the tab's button
            if (await OpenVideos200Async(window, vm, "All") is not { } opened) { Check(log, false, "the Videos tab didn't open"); return; }
            var (page, view) = opened;
            // (it opens on New while there's something new)
            page.Section = "All";
            await Until(() => page.Visible.Count(v => mine.Contains(v.Id)) == 200, 30);
            log.AppendLine("  info: " + SimMouse.Prepare(window));
            await SimMouse.ClickAsync(window, At200V(window, view.TidyButton));
            var dialog = await WaitDialog<VideoTidyDialogViewModel>(Svc<DialogService>());
            if (dialog == null) { Check(log, false, "the Tidy up button opens the window"); return; }
            await Until(() => !dialog.IsLoading, 50);
            (dialog.Watched, dialog.NeverOpened, dialog.Shorts, dialog.PerChannel, dialog.Auto) = (false, false, false, false, false);
            dialog.Seen = true;
            dialog.SeenAge = dialog.Ages.First(a => a.Value == 7);
            await Task.Delay(300);
            var plan = dialog.Plan!;
            var going = plan.Ids.ToList();
            var expectSeen = Expect(i => StateOf(i) == VideoState.Seen && i * 1.7 > 168);
            Check(log, dialog.ConfirmText == $"Delete {going.Count:#,0} videos" && dialog.SeenFound == plan.Seen.ToString("#,0") && Mine(plan).Count == expectSeen.Count
                       && dialog.KeptText.Contains("stay for that", StringComparison.Ordinal) && dialog.OverviewText.Contains("videos in Satchel", StringComparison.Ordinal),
                $"the window counts as the rules change: \"{dialog.ConfirmText}\", seen finds {dialog.SeenFound}; {dialog.OverviewText}");
            dialog.WatchedAge = dialog.Ages.First(a => a.Value == 7);
            dialog.Watched = true;
            await Task.Delay(100);
            bool more = dialog.Plan!.Ids.Count > going.Count;
            dialog.Watched = false;
            await Task.Delay(100);
            Check(log, more && dialog.Plan!.Ids.Count == going.Count, "another rule on: more; off again: as it was");
            Capture(window, Path.Combine(dir, "video-tidy.png"));

            // Delete: one entry in Recently deleted, marked deleted, the tab reloaded
            int binBefore = store.Run(db => db.BinEntries.Count());
            await dialog.ConfirmCommand.ExecuteAsync(null);
            await Until(() => page.Visible.All(v => !expectSeen.Contains(v.Id)) && toasts.Toasts.Any(t => t.ActionText == "Undo" && !t.IsClosing), 50);
            var entry = store.Run(db => db.BinEntries.OrderByDescending(b => b.Id).Select(b => new { b.Id, b.Count, b.Title, b.ItemType }).First());
            int left = store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => expectSeen.Contains(v.Id)));
            int keptLeft = store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => special.Select(i => ids[i]).Contains(v.Id)));
            var marks = await feed.DeletedIdsAsync();
            Check(log, left == 0 && keptLeft == special.Length && store.Run(db => db.BinEntries.Count()) == binBefore + 1 && entry.Count == going.Count
                       && entry.Title == $"Tidy-up: {going.Count:#,0} videos" && entry.ItemType == "Video" && marks.Contains($"vt{113:000000000}"[..11]),
                $"Delete: {going.Count} gone as one entry in Recently deleted (\"{entry.Title}\"), marked deleted; the kept ones stay");
            Check(log, settings.VideoTidySeen && settings.VideoTidySeenDays == 7 && !settings.VideoTidyWatched, "the rules are kept for next time");
            var undo = toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && !t.IsClosing);
            undo?.ActCommand.Execute(null);
            await Until(() => store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => expectSeen.Contains(v.Id))) == expectSeen.Count
                              && page.Visible.Count(v => expectSeen.Contains(v.Id)) == expectSeen.Count, 80);
            marks = await feed.DeletedIdsAsync();
            int back = store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => expectSeen.Contains(v.Id)));
            Check(log, undo != null && page.Visible.Count(v => expectSeen.Contains(v.Id)) == expectSeen.Count && !marks.Contains($"vt{113:000000000}"[..11]),
                $"one Undo brings them all back, not marked deleted (Undo: {undo?.Message ?? "none"}; {back} of {expectSeen.Count} back, {page.Visible.Count(v => expectSeen.Contains(v.Id))} listed;"
                + $" toasts: {string.Join(" | ", toasts.Toasts.Select(t => t.Message))})");

            // on its own, once a day: Shorts older than 3 days
            (settings.VideoTidySeen, settings.VideoTidyShorts, settings.VideoTidyShortsDays) = (false, true, 3);
            settings.VideoTidyAuto = true;
            settings.VideoTidyLastAuto = null;
            var shorts = Expect(i => i % 17 == 0 && i * 1.7 > 72);
            var done = await feed.TidyIfDueAsync();
            await Until(() => page.Visible.All(v => !shorts.Contains(v.Id)), 50);
            var bell = Svc<NotificationService>().Items.FirstOrDefault(e => e.Title == "Videos tidied up");
            int shortsLeft = store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => shorts.Contains(v.Id)));
            var again = await feed.TidyIfDueAsync();
            Check(log, done != null && shortsLeft == 0 && bell is { ActionText: "Undo", Page: "Bin" } && again == null && page.Visible.All(v => !shorts.Contains(v.Id)),
                $"on its own: {done?.Count} Shorts tidied away, a note in the bell (\"{bell?.Message}\"); not again the same day");
            bell?.Action?.Invoke();
            await Until(() => store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => shorts.Contains(v.Id))) == shorts.Count
                              && page.Visible.Count(v => shorts.Contains(v.Id)) == shorts.Count, 80);
            Check(log, page.Visible.Count(v => shorts.Contains(v.Id)) == shorts.Count,
                $"the bell's Undo brings them back ({store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => shorts.Contains(v.Id)))} of {shorts.Count};"
                + $" toasts: {string.Join(" | ", toasts.Toasts.Select(t => t.Message))})");
            settings.VideoTidyAuto = false;
            Check(log, await feed.TidyIfDueAsync(now.AddDays(2)) == null, "turned off: nothing on its own");
        }
        finally
        {
            VideoTidy.Playing.Clear();
            (settings.VideoTidySeen, settings.VideoTidySeenDays, settings.VideoTidyWatched, settings.VideoTidyWatchedDays, settings.VideoTidyNew,
                settings.VideoTidyNewDays, settings.VideoTidyShorts, settings.VideoTidyShortsDays, settings.VideoTidyPerChannel, settings.VideoTidyPerChannelKeep) = before;
            (settings.VideoTidyAuto, settings.VideoTidyLastAuto, settings.OnlineFeatures, settings.VideoGroupBy) = (auto, lastAuto, online, groupBy);
            vm.Shell.NavigateTo("Dashboard");
            await Task.Delay(300);
            await vm.Shell.ForgetPageAsync("Videos");
            if (playlistId is int pl) await store.RunAsync(db => db.VideoPlaylists.IgnoreQueryFilters().Where(p => p.Id == pl).ExecuteDelete());
            await UnseedVideos200Async(channels);
        }
    }

    // ===== List and details =====

    /// <summary>
    /// The list and the details views (after 1.6.2): the switch (kept in settings; the sizes only for cards); a line for each
    /// video, its buttons under the mouse; details with the description, its links and times clickable and its links as chips;
    /// the whole description; the player's description clickable too; the place kept when switching; links and times in a text.
    /// </summary>
    private static async Task VideoViews200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        // the links and the times in a text: the punctuation around them isn't theirs, nothing of the text is lost
        const string sample = "See (https://example.org/a_(b)/c) and https://example.org/x. Also www.example.com/y, at 10:30am, 16:9, 1:02:03 Part 3 · 4:10.";
        var parts = Core.TextLinks.Split(sample);
        var found = parts.Where(p => p.Kind == Core.TextLinks.Kind.Link).Select(p => p.Value).ToList();
        var times = parts.Where(p => p.Kind == Core.TextLinks.Kind.Time).Select(p => p.Seconds).ToList();
        Check(log, found.SequenceEqual(["https://example.org/a_(b)/c", "https://example.org/x", "https://www.example.com/y"]) && times.SequenceEqual([3723.0, 250.0])
                   && string.Concat(parts.Select(p => p.Text)) == sample && Core.TextLinks.Label("https://www.example.com/some/path/") == "example.com/some/path",
            $"links and times in a text: {string.Join(" | ", found)}; {string.Join(", ", times)} s");

        var store = Svc<DataStore>();
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(300);
        await vm.Shell.ForgetPageAsync("Videos");
        var channels = await SeedVideos200Async(40, 4, "vw");
        // one without a description, as one saved by its link before descriptions were kept
        // (the ids are encrypted: matched once read)
        int bare = store.Run(db => db.Videos.Where(v => v.ChannelId != null && channels.Contains(v.ChannelId.Value)).Select(v => new { v.Id, v.YoutubeId }).AsEnumerable()
            .First(v => v.YoutubeId == "vw000000001").Id);
        await store.RunAsync(db => db.Videos.Where(v => v.Id == bare).ExecuteUpdate(u => u.SetProperty(v => v.Description, "")));
        var settings = Svc<SettingsService>().Current;
        var (mode, online, groupBy, sort, inApp) = (settings.VideoView, settings.OnlineFeatures, settings.VideoGroupBy, settings.VideoSort, settings.VideoPlayInApp);
        settings.OnlineFeatures = false;
        settings.VideoView = "grid";
        settings.VideoGroupBy = "none";
        settings.VideoSort = "newest";
        // a time plays the video in the browser here: caught, as every link of this part
        settings.VideoPlayInApp = false;
        var caught = new List<string>();
        var catcher = Behaviors.UiCommands.LinkCatcher;
        Behaviors.UiCommands.LinkCatcher = caught.Add;
        log.AppendLine("  info: " + SimMouse.Prepare(window));
        var away = new Point(5, window.ActualHeight - 5);
        try
        {
            if (await OpenVideos200Async(window, vm, "New") is not { } opened) { Check(log, false, "the Videos tab didn't open"); return; }
            var (page, view) = opened;
            var panel = view.Panel()!;
            RadioButton Switch(string name) => FindVisuals<RadioButton>(view).First(r => AutomationProperties.GetName(r) == name);

            // List
            await SimMouse.ClickAsync(window, At200V(window, Switch("List")));
            await Until(() => page.ViewMode == "list", 30);
            await Task.Delay(300);
            window.UpdateLayout();
            var first = page.Visible.First(v => v.YoutubeId.StartsWith("vw", StringComparison.Ordinal) && !v.IsSaved);
            var line = Card200V(view, first)!;
            var thumb = FindVisuals<Controls.VideoThumb>(line).First();
            bool sizesShown = FindVisuals<RadioButton>(view).Any(r => r.GroupName == "videoSize" && r.IsVisible);
            Check(log, settings.VideoView == "list" && panel.Columns == 1 && Math.Abs(line.ActualHeight - 64) < 1 && Math.Abs(thumb.ActualWidth - 96) < 1 && !sizesShown,
                $"List: a line for each video ({panel.Columns} column, {line.ActualHeight:0} px, a {thumb.ActualWidth:0} px picture), kept in settings; the card sizes step aside");
            SimMouse.MoveTo(window, At200V(window, line, 0.4, 0.5));
            await Task.Delay(200);
            var save = FindVisuals<Button>(line).FirstOrDefault(b => b.Name == "save" && b.IsVisible);
            var marks = FindVisuals<ContentControl>(line).First(c => c.Name == "marks");
            Check(log, save != null && !marks.IsVisible && FindVisuals<Button>(line).Any(b => b.Name == "mini" && b.IsVisible),
                "a line under the mouse: its buttons on the right (the mini player too), in place of its marks");
            Capture(window, Path.Combine(dir, "video-list.png"));
            if (save != null)
            {
                await SimMouse.ClickAsync(window, At200V(window, save));
                await Until(() => store.Run(db => db.Videos.Any(v => v.Id == first.Id && v.IsSaved)), 30);
                Check(log, first.IsSaved && page.Playing == null, "Save on a line: saved, not opened");
            }
            SimMouse.MoveTo(window, away);
            await Task.Delay(200);
            Check(log, marks.IsVisible && FindVisuals<Border>(line).Any(b => b.Name == "savedMark" && b.IsVisible), "away from the mouse: its marks again, Saved among them");

            // Details
            await SimMouse.ClickAsync(window, At200V(window, Switch("Details")));
            await Until(() => page.ViewMode == "details", 30);
            await Task.Delay(300);
            window.UpdateLayout();
            var video = page.Visible.First(v => v.YoutubeId.StartsWith("vw", StringComparison.Ordinal) && v.Description.Length > 0);
            var links = Core.TextLinks.Links(video.Description);
            var row = Card200V(view, video)!;
            var text = FindVisuals<Controls.LinkedText>(row).First(t => t.Name == "description");
            var shown = text.Shown.ToList();
            var chips = FindVisuals<Button>(row).Where(b => ReferenceEquals(b.Style, view.FindResource("LinkChip"))).ToList();
            var full = FindVisuals<Button>(row).First(b => b.Name == "fullDescription");
            Check(log, Math.Abs(row.ActualHeight - 160) < 1 && shown.Count(s => s.Kind == Core.TextLinks.Kind.Link) == 3 && shown.Any(s => s.Kind == Core.TextLinks.Kind.Time)
                       && chips.Count == 3 && chips.All(c => c.IsVisible) && full.Content as string == "Full description · 3 links",
                $"Details: the description, its links and times clickable ({string.Join(", ", shown.Select(s => s.Value))}); its links as chips "
                + $"({string.Join(", ", chips.Select(c => c.Content))}); \"{full.Content}\"");
            // only times within the video are links ("9:45" in a two-minute video isn't)
            Check(log, shown.Where(s => s.Kind == Core.TextLinks.Kind.Time).All(s => Core.YouTube.ParseTime(s.Value) <= video.Duration + 1),
                $"times past the end aren't links (a {video.Duration:0} s video: {string.Join(", ", shown.Where(s => s.Kind == Core.TextLinks.Kind.Time).Select(s => s.Value))})");
            var bareRow = page.Visible.FirstOrDefault(v => v.Id == bare) is { } b0 ? Card200V(view, b0) : null;
            Check(log, bareRow != null && FindVisuals<TextBlock>(bareRow).Any(t => t.Name == "noDescription" && t.IsVisible)
                       && !FindVisuals<Button>(bareRow).Any(b => b.Name == "fullDescription" && b.IsVisible),
                "a video without a description says so (offline, nothing is fetched)");
            SimMouse.MoveTo(window, At200V(window, row, 0.15, 0.5));
            await Task.Delay(200);
            Capture(window, Path.Combine(dir, "video-details.png"));

            // a chip opens its link; the video doesn't start
            caught.Clear();
            await SimMouse.ClickAsync(window, At200V(window, chips[0]));
            await Task.Delay(200);
            Check(log, caught.SequenceEqual([links[0]]) && page.Playing == null, $"a chip opens its link in the browser ({string.Join(", ", caught)}); the video doesn't start");
            // a link in the text, the same
            caught.Clear();
            var inText = shown.First(s => s.Kind == Core.TextLinks.Kind.Link).Link;
            await SimMouse.ClickAsync(window, At200V(window, text, inText));
            await Task.Delay(200);
            Check(log, caught.Count == 1 && caught[0] == links[0] && page.Playing == null, $"a link in the text too ({string.Join(", ", caught)})");

            // the whole description: all of it, its links listed
            await SimMouse.ClickAsync(window, At200V(window, full));
            await Until(() => view.DescriptionPopup.IsOpen, 30);
            await Task.Delay(300);
            var popupText = view.FullDescription;
            var listed = FindVisuals<Button>(view.DescriptionLinks).Where(c => c.IsVisible).Select(c => c.ToolTip as string).ToList();
            Check(log, view.DescriptionPopup.IsOpen && popupText.Source == video.Description && popupText.Inlines.OfType<Run>().Any(r => r.Text.Contains('\n'))
                       && listed.SequenceEqual(links) && page.Playing == null,
                $"Full description: all of it as written, its {listed.Count} links listed; the video doesn't start");
            if (PresentationSource.FromVisual(popupText)?.RootVisual is FrameworkElement popupRoot) CaptureElement200V(popupRoot, Path.Combine(dir, "video-description.png"));
            // a time in it: the video plays from there, the description goes
            caught.Clear();
            var popupTime = popupText.Shown.First(s => s.Kind == Core.TextLinks.Kind.Time && s.Value == "1:25").Link;
            popupTime.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent, popupTime));
            await Until(() => page.Playing != null, 30);
            await Task.Delay(200);
            Check(log, ReferenceEquals(page.Playing, video) && Math.Abs(page.CurrentTime - 85) < 1 && !view.DescriptionPopup.IsOpen && caught.Count == 1 && caught[0].EndsWith("&t=85s"),
                $"a time in it plays the video from 1:25 (in the browser here: {string.Join(", ", caught)}); the description goes");

            // the player's description: its links and times work there too (the time goes there in the video playing)
            if (!page.ShowDescription) page.ToggleDescriptionCommand.Execute(null);
            await Task.Delay(300);
            window.UpdateLayout();
            var playerText = view.PlayerDescription;
            var playerShown = playerText.Shown.ToList();
            caught.Clear();
            var at = playerShown.FirstOrDefault(s => s.Kind == Core.TextLinks.Kind.Time && s.Value == "0:00").Link;
            if (playerText.IsVisible && at != null) await SimMouse.ClickAsync(window, At200V(window, playerText, at));
            await Task.Delay(200);
            Check(log, playerText.IsVisible && playerShown.Count(s => s.Kind == Core.TextLinks.Kind.Link) == 3 && caught.Count == 1 && caught[0].EndsWith("watch?v=" + video.YoutubeId)
                       && ReferenceEquals(page.Playing, video) && page.CurrentTime < 1,
                $"the player's description: links and times clickable; a time goes there ({string.Join(", ", caught)})");
            Capture(window, Path.Combine(dir, "video-player-description.png"));
            await page.ClosePlayerCommand.ExecuteAsync(null);
            await Task.Delay(300);
            window.UpdateLayout();

            // the place is kept: what was at the top stays in sight from details to cards and back (in All: 40 of them)
            page.Section = "All";
            await Task.Delay(400);
            window.UpdateLayout();
            var target = page.Visible.Where(v => v.YoutubeId.StartsWith("vw", StringComparison.Ordinal)).ElementAt(20);
            panel.ScrollNear(page.Rows.IndexOf(target), 0);
            await Task.Delay(300);
            window.UpdateLayout();
            bool InSight(Video v) => Card200V(view, v) is { } c && c.TranslatePoint(new Point(0, c.ActualHeight / 2), panel).Y is var y && y >= 0 && y <= panel.ActualHeight;
            page.ViewMode = "grid";
            await Task.Delay(400);
            window.UpdateLayout();
            bool keptInGrid = InSight(target);
            page.ViewMode = "list";
            await Task.Delay(400);
            window.UpdateLayout();
            bool keptInList = InSight(target);
            Check(log, keptInGrid && keptInList && panel.VerticalOffset > 0, $"switching keeps the place: the 21st video stays in sight (cards {keptInGrid}, list {keptInList})");

            // the popup closes when the list moves (the line it hangs from may show another video then)
            page.ViewMode = "details";
            await Task.Delay(400);
            window.UpdateLayout();
            var someRow = page.Visible.Select(v => Card200V(view, v)).First(c => c != null && c.IsVisible && FindVisuals<Button>(c).Any(b => b.Name == "fullDescription" && b.IsVisible))!;
            view.OpenDescription((Video)someRow.DataContext, FindVisuals<Button>(someRow).First(b => b.Name == "fullDescription"));
            await Task.Delay(200);
            bool wasOpen = view.DescriptionPopup.IsOpen;
            panel.SetVerticalOffset(panel.VerticalOffset + 300);
            await Task.Delay(300);
            Check(log, wasOpen && !view.DescriptionPopup.IsOpen, "the description closes when the list moves");
        }
        finally
        {
            Behaviors.UiCommands.LinkCatcher = catcher;
            SimMouse.MoveTo(window, away);
            (settings.VideoView, settings.OnlineFeatures, settings.VideoGroupBy, settings.VideoSort, settings.VideoPlayInApp) = (mode, online, groupBy, sort, inApp);
            vm.Shell.NavigateTo("Dashboard");
            await Task.Delay(300);
            await vm.Shell.ForgetPageAsync("Videos");
            await UnseedVideos200Async(channels);
        }
    }

    /// <summary>Where a link in a text is, in the window (the middle of its first letters).</summary>
    private static Point At200V(Window window, FrameworkElement text, Hyperlink link)
    {
        var rect = link.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        return text.TranslatePoint(new Point(rect.X + 4, rect.Y + rect.Height / 2), window);
    }

    /// <summary>A picture of one element: a popup's (the window's picture leaves popups out, they're windows of their own).</summary>
    private static void CaptureElement200V(FrameworkElement element, string path)
    {
        element.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(element);
        double w = element.ActualWidth, h = element.ActualHeight;
        if (w < 1 || h < 1) return;
        var rtb = new RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var ctx = dv.RenderOpen())
            ctx.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h));
        rtb.Render(dv);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }
}
#endif
