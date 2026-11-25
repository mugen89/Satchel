#if DEBUG
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// Version 1.5.15 checks (<c>--debug-v1515-test &lt;dir&gt;</c>, <c>--debug-v1515-only part,part</c>): Music. Made-up songs only
/// (their pictures are drawn here), and the player isn't a real one: nothing is loaded and nothing is heard.
/// <c>--debug-v1515-online &lt;dir&gt;</c> plays two real videos with the sound off at the browser.
/// </summary>
internal static partial class DebugAutomation
{
    private const BindingFlags Hidden1515 = BindingFlags.Instance | BindingFlags.NonPublic;

    private static void Invoke1515(object target, string method, params object?[] args) => target.GetType().GetMethod(method, Hidden1515)!.Invoke(target, args);

    /// <summary>The music player's browser, with its sound off (checks never play anything out loud).</summary>
    private static async Task<Microsoft.Web.WebView2.Core.CoreWebView2?> Muted1515Async()
    {
        if (MainWindow.MusicHost is not { } host || !await host.EnsureAsync()) return null;
        var core = host.Children.OfType<Microsoft.Web.WebView2.Wpf.WebView2>().FirstOrDefault()?.CoreWebView2;
        if (core != null) core.IsMuted = true;
        return core;
    }

    // ----- made-up songs -----

    private static byte[] Cover1515(int seed)
    {
        var rnd = new Random(seed);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            Color C() => Color.FromRgb((byte)rnd.Next(20, 190), (byte)rnd.Next(40, 200), (byte)rnd.Next(30, 170));
            dc.DrawRectangle(new LinearGradientBrush(C(), C(), rnd.Next(360)), null, new Rect(0, 0, 320, 180));
            for (int i = 0; i < 4; i++)
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, (byte)rnd.Next(256), (byte)rnd.Next(256), (byte)rnd.Next(160))), null, new Point(rnd.Next(320), rnd.Next(180)), rnd.Next(20, 90), rnd.Next(20, 90));
        }
        var bmp = new RenderTargetBitmap(320, 180, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new JpegBitmapEncoder { QualityLevel = 85 };
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    private static string Id1515(int n) => $"mus1515{n:0000}"; // 11 characters, like a real one

    private static readonly (string Title, string Artist, int Seconds)[] Songs1515 =
    [
        ("Nightjar - Slow Lanterns (Official Video)", "Nightjar", 252), ("Harbour Fog | Smoky Late Night Jazz 🎷 | 4K", "Quiet Harbour Radio", 4210), ("The Paper Boats - Tin Roof Rain [Lyrics]", "The Paper Boats", 198),
        ("Copper Kettle", "Morning Table - Topic", 176), ("Low Tide Trio — Salt & Amber (Live)", "Low Tide Trio", 388), ("Three Hours of Rain on a Café Window", "Rainroom", 10860),
        ("Undertow", "Saltmarsh", 231), ("Nightjar - Fireflies, Later", "Nightjar", 305), ("Moss Garden (Ambient Mix)", "Rainroom", 2755), ("Ferry Lights", "Low Tide Trio", 341),
        ("Small Hours", "Saltmarsh", 264), ("The Paper Boats - Kite Weather (Official Audio)", "The Paper Boats", 187)
    ];

    private sealed record Library1515(MusicPlaylist Drive, MusicPlaylist Focus, MusicPlaylist Rain, List<MusicTrack> Tracks);

    private static async Task<Library1515> Seed1515Async()
    {
        var store = Svc<DataStore>();
        var drive = new MusicPlaylist { Name = "Night drive", Color = "amber", SortOrder = 0 };
        var focus = new MusicPlaylist { Name = "Focus", Color = "teal", SortOrder = 1, SourceUrl = "https://www.youtube.com/playlist?list=PLmadeup1515focus00" };
        var rain = new MusicPlaylist { Name = "Rainy café", Color = "sky", SortOrder = 2 };
        await store.AddRangeAsync(new[] { drive, focus, rain });
        var tracks = new List<MusicTrack>();
        MusicTrack T(int song, MusicPlaylist list, int order, string tags = "", int plays = 0, int daysAgo = 0)
        {
            var s = Songs1515[song];
            var t = new MusicTrack
            {
                YoutubeId = Id1515(song), Title = s.Title, Artist = MusicService.CleanArtist(s.Artist), Duration = s.Seconds, PlaylistId = list.Id, SortOrder = order, Tags = tags, PlayCount = plays,
                LastPlayedAt = plays > 0 ? DateTime.Now.AddDays(-daysAgo) : null, Thumbnail = Cover1515(song), CreatedAt = DateTime.Now.AddDays(-40 + song * 3)
            };
            tracks.Add(t);
            return t;
        }
        T(0, drive, 0, "night, vocal", 7, 2); T(1, drive, 1, "night, jazz", 3, 120); T(7, drive, 2, "night", 1, 20); T(6, drive, 3); T(9, drive, 4, "jazz", 2, 3);
        T(3, focus, 0, "calm", 12, 1); T(8, focus, 1, "calm, ambient", 5, 9); T(10, focus, 2); T(1, focus, 3, "night, jazz", 1, 200);
        T(5, rain, 0, "ambient, rain", 4, 6); T(2, rain, 1, "rain, vocal"); T(4, rain, 2, "jazz", 1, 15); T(11, rain, 3, "vocal");
        tracks[3].CannotEmbed = true;
        await store.AddRangeAsync(tracks);
        return new Library1515(drive, focus, rain, tracks);
    }

    /// <summary>A player that never loads anything stands in for the real one; what it would report is called by hand.</summary>
    private static IDisposable FakePlayer1515()
    {
        var music = Svc<MusicService>();
        var field = typeof(MusicService).GetField("_player", Hidden1515)!;
        var real = field.GetValue(music);
        field.SetValue(music, new YouTubePlayer());
        return new Back1515(() => field.SetValue(music, real));
    }

    private sealed class Back1515(Action back) : IDisposable
    {
        public void Dispose() => back();
    }

    private static MusicRow Row1515(MusicViewModel page, string title) => page.Songs.First(r => r.Track.DisplayTitle.Contains(title, StringComparison.OrdinalIgnoreCase));

    private static async Task<MusicViewModel> Music1515Async(MainWindowViewModel vm, object? parameter = null)
    {
        var page = await PageAsync<MusicViewModel>(vm, "Music", parameter, 500);
        await Until(() => page.HasPlaylists, 60);
        await Task.Delay(250);
        return page;
    }

    private static async Task Shot1515(Window window, string dir, string name)
    {
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, name + ".png"));
    }

    private static async Task V1515LookAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        Directory.CreateDirectory(dir);
        var settings = Svc<SettingsService>().Current;
        settings.OnlineFeatures = false;
        settings.HiddenTabs = "";
        settings.AutoLockMinutes = 0;
        settings.LockOnSessionLock = false;
        if (!Environment.GetCommandLineArgs().Contains("--debug-window"))
        {
            window.Width = 1500;
            window.Height = 950;
        }
        await Task.Delay(500);
        using var fake = FakePlayer1515();
        var music = Svc<MusicService>();
        await Seed1515Async();
        var page = await Music1515Async(vm);
        await Shot1515(window, dir, "1-playlist");
        foreach (var box in FindVisuals<ComboBox>(window).Where(b => b.IsVisible))
            File.AppendAllText(Path.Combine(dir, "combos.txt"), $"{box.ToolTip}: items={box.Items.Count} index={box.SelectedIndex} value={box.SelectedValue} text={box.SelectionBoxItem} bound={box.GetBindingExpression(Selector.SelectedValueProperty)?.Status} source={page.SortBy}" + Environment.NewLine);
        page.PlayRowCommand.Execute(page.Songs.First());
        Invoke1515(music, "OnState", 1, 40.0, 252.0);
        await Shot1515(window, dir, "2-playing");
        page.OpenAllCommand.Execute(null);
        page.ShowFilters = true;
        await Shot1515(window, dir, "3-all");
        page.SetTileSizeCommand.Execute("M");
        await Shot1515(window, dir, "4-tiles");
        page.SetTileSizeCommand.Execute("S");
        page.GroupBy = "playlist";
        await Shot1515(window, dir, "5-tiles-small-groups");
        page.GroupBy = "none";
        page.SetTileSizeCommand.Execute("L");
        page.ToggleTagCommand.Execute(page.Tags.First(t => t.Name == "jazz"));
        await Shot1515(window, dir, "6-tiles-large-tag");
        page.ClearAllFiltersCommand.Execute(null);
        page.SetLayoutCommand.Execute("list");
        foreach (var r in page.Songs.Take(3).ToList()) page.ToggleSelectCommand.Execute(r);
        page.IsCardFolded = true;
        await Shot1515(window, dir, "7-selected-slim");
        page.ClearSelectionCommand.Execute(null);
        page.IsCardFolded = false;
        page.OpenQueueCommand.Execute(null);
        await Shot1515(window, dir, "8-queue");
        // the pill's panel
        var pop = FindVisuals<Popup>(window).FirstOrDefault(p => p.Name == "MusicPanel");
        if (pop != null)
        {
            pop.IsOpen = true;
            await Task.Delay(900);
            CaptureWithPopup155(window, pop, Path.Combine(dir, "9-panel.png"));
            pop.IsOpen = false;
        }
        // the dialogs
        var edit = page.EditCommand.ExecuteAsync(Row1515(page, "Slow Lanterns"));
        await Shot1515(window, dir, "10-edit");
        (await Dialog1411<MusicTrackDialogViewModel>())?.CancelCommand.Execute(null);
        await edit;
        page.OpenAllCommand.Execute(null);
        foreach (var r in page.Songs.Take(4).ToList()) page.ToggleSelectCommand.Execute(r);
        var tags = page.EditTagsCommand.ExecuteAsync(null);
        await Shot1515(window, dir, "11-tags");
        (await Dialog1411<MusicTagsDialogViewModel>())?.CancelCommand.Execute(null);
        await tags;
        page.ClearSelectionCommand.Execute(null);
        var add = page.OpenAddCommand.ExecuteAsync(null);
        await Shot1515(window, dir, "12-add");
        (await Dialog1411<MusicAddDialogViewModel>())?.DoneCommand.Execute(null);
        await add;
        // the detached window
        var popout = Svc<MusicWindowService>();
        popout.DetachCommand.Execute(null);
        await Task.Delay(1200);
        if (popout.Window is { } w)
        {
            Capture(w, Path.Combine(dir, "13-detached.png"));
            popout.ShowOptions = true;
            await Task.Delay(700);
            Capture(w, Path.Combine(dir, "14-detached-options.png"));
            popout.ShowQueue = true;
            await Task.Delay(700);
            Capture(w, Path.Combine(dir, "15-detached-all.png"));
            popout.ShowOptions = false;
            await Task.Delay(500);
            Capture(w, Path.Combine(dir, "16-detached-queue.png"));
            popout.ShowQueue = false;
            await Task.Delay(500);
            Capture(w, Path.Combine(dir, "17-detached-again.png"));
        }
        await Shot1515(window, dir, "18-docked-button");
        vm.Shell?.NavigateTo("Dashboard");
        await Shot1515(window, dir, "19-dashboard");
        popout.AttachCommand.Execute(null);
        await Shot1515(window, dir, "20-dashboard-pill");
        var log = new StringBuilder();
        log.AppendLine($"covers in memory: {Svc<MusicCovers>().InMemory}");
        File.WriteAllText(Path.Combine(dir, "look.txt"), log.ToString());
        music.Stop();
    }
}
#endif
