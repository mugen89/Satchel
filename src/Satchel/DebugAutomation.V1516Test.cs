#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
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
/// Version 1.5.16 checks (<c>--debug-v1516-test &lt;dir&gt;</c>, <c>--debug-v1516-only part,part</c>): Music without pictures,
/// the songs before in the player's list, the slim bar and the pocket player. Made-up songs, no real player.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V1516TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1500;
        window.Height = 980;
        await Task.Delay(600);
        var settings = Svc<SettingsService>().Current;
        Check(log, settings is { MusicPictures: true, MusicPlayerPictures: true, MusicShowPlayed: true, MusicLook: "player", MusicBarSong: true, MusicPocketColor: "theme", MusicPocketSize: "M" }, "the new settings start as they should");
        settings.OnlineFeatures = false;
        settings.HiddenTabs = "";
        settings.AutoLockMinutes = 0;
        settings.LockOnSessionLock = false;
        settings.LockOnMinimize = false;
        settings.MusicShuffle = false;
        settings.MusicRepeat = "all";
        await Task.Delay(300);
        await Svc<DataStore>().WaitIdleAsync();
        UiCommands.LinkCatcher = _ => { };
        SimMouse.Prepare(window);
        using var fake = FakePlayer1515();
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Pictures", () => Pictures1516Async(window, vm, dir, log)),
                         ("Earlier songs", () => Earlier1516Async(window, vm, dir, log)),
                         ("Slim bar", () => Bar1516Async(window, vm, dir, log)),
                         ("Wheel", () => Wheel1516Async(window, vm, dir, log)),
                         ("Pocket player", () => Pocket1516Async(window, vm, dir, log)),
                         ("Looks", () => Looks1516Async(window, vm, dir, log)),
                         ("Locked and private", () => Locked1516Async(window, vm, dir, log)),
                     })
            {
                if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v1516-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
                Svc<MusicWindowService>().AttachCommand.Execute(null);
                Svc<MusicService>().Stop();
                settings.MusicLook = "player";
                await Task.Delay(400);
                File.WriteAllText(Path.Combine(dir, "v1516.txt"), log.ToString());
            }
        }
        finally
        {
            UiCommands.LinkCatcher = null;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1516.txt"), log.ToString());
    }

    // ===== without pictures =====

    private static async Task Pictures1516Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var m = Svc<MusicService>();
        var (lib, page) = await Fresh1515Async(vm, "all");
        page.PlayRowCommand.Execute(Row1515(page, "Copper Kettle"));
        await Task.Delay(700);
        var view = FindVisuals<MusicView>(window).First();
        TilePanel Panel() => FindVisuals<TilePanel>(FindVisuals<ItemsControl>(view).First(i => i.Name == "SongList")).First();
        int Covers() => FindVisuals<MusicCover>(Panel()).Count(c => c.IsVisible);
        var button = FindVisuals<ToggleButton>(view).First(b => b.Name == "PicturesButton");
        var slot = FindVisuals<Grid>(view).First(g => g.Name == "VideoSlot");
        Check(log, button is { IsVisible: true, IsChecked: true } && Covers() >= 8 && slot.IsVisible && Panel().TileHeight == 56, $"to begin with: {Covers()} pictures in the list, one in the card");
        double cardWith = FindVisuals<Border>(view).First(b => b.Name == "Card").ActualHeight;
        Click152(button);
        await Task.Delay(600);
        Check(log, !settings.MusicPictures && Covers() == 0 && !slot.IsVisible && Panel().TileHeight == 46, $"off: no pictures in the list or the card, rows of {Panel().TileHeight:0} px (were 56)");
        Check(log, FindVisuals<Border>(view).First(b => b.Name == "Card").ActualHeight <= cardWith, $"the card isn't taller without its picture ({cardWith:0} → {FindVisuals<Border>(view).First(b => b.Name == "Card").ActualHeight:0})");
        // everything works on the plain rows
        await SimMouse.ClickAsync(window, Spot1515(window, Row1515(page, "Ferry Lights")));
        Check(log, m.Title == "Ferry Lights" && Row1515(page, "Ferry Lights").IsCurrent, "a click plays a song");
        SimMouse.Ctrl(true);
        try { await SimMouse.ClickAsync(window, Spot1515(window, Row1515(page, "Small Hours"))); }
        finally { SimMouse.Ctrl(false); }
        Check(log, page.SelectedCount == 1, "Ctrl+click selects");
        SimMouse.MoveTo(window, Spot1515(window, Row1515(page, "Moss Garden")));
        await Task.Delay(150);
        var tick = FindVisuals<ToggleButton>(Element1515(window, Row1515(page, "Moss Garden"))).First(t => t.Name == "tick");
        await SimMouse.ClickAsync(window, SimMouse.Center(window, tick));
        Check(log, tick.IsVisible && page.SelectedCount == 2, "its tick too");
        page.ClearSelectionCommand.Execute(null);
        page.OpenPlaylistCommand.Execute(page.Playlists.First(p => p.Id == lib.Drive.Id));
        await Task.Delay(400);
        await SimMouse.DragAsync(window, () => Spot1515(window, Row1515(page, "Slow Lanterns")), () => SimMouse.Center(window, Side1515(window, "Rainy café")));
        await Until(() => Of1515(lib.Rain.Id) == "5,2,4,11,0", 30);
        Check(log, Of1515(lib.Drive.Id) == "1,7,6,9" && Of1515(lib.Rain.Id) == "5,2,4,11,0", "dragged onto a playlist: moved");
        await Undo1515(page);
        await SimMouse.DragAsync(window, () => Spot1515(window, Row1515(page, "Slow Lanterns")), () => { var e = Element1515(window, page.Songs.ElementAt(2)); return SimMouse.At(window, e, 260, e.ActualHeight * 0.9); });
        await Task.Delay(600);
        Check(log, Of1515(lib.Drive.Id) == "1,7,0,6,9", $"and into another order: {Of1515(lib.Drive.Id)}");
        // tiles
        page.OpenAllCommand.Execute(null);
        page.SetTileSizeCommand.Execute("M");
        await Task.Delay(600);
        Check(log, Covers() == 0 && Panel() is { Columns: >= 3, TileHeight: 106 } && FindVisuals<TextBlock>(Panel()).Any(t => t.IsVisible && t.Text == "Ferry Lights"), $"tiles: {Panel().Columns} columns of {Panel().TileWidth:0}×{Panel().TileHeight:0}, words only");
        await SimMouse.ClickAsync(window, Spot1515(window, Row1515(page, "Undertow")));
        Check(log, m.Title == "Undertow", "a click on one plays it");
        page.SetTileSizeCommand.Execute("S");
        await Task.Delay(400);
        Check(log, Panel().TileHeight == 76, "small ones are lower");
        // the video still has its place when it's asked for
        page.ShowVideo = true;
        await Task.Delay(400);
        Check(log, slot.IsVisible && page.ShowCardPicture, "the video shows in the card, pictures off or not");
        page.ShowVideo = false;
        page.ToggleCardCommand.Execute(null);
        await Task.Delay(400);
        var slim = FindVisuals<Border>(view).First(b => b.Name == "SlimCard");
        Check(log, slim.IsVisible && !FindVisuals<MusicCover>(slim).Any(c => c.IsVisible), "the card on one line: no picture either");
        page.ToggleCardCommand.Execute(null);
        // a song's window
        var edit = page.EditCommand.ExecuteAsync(Row1515(page, "Undertow"));
        var dialog = (await Dialog1411<MusicTrackDialogViewModel>())!;
        await Task.Delay(400);
        Check(log, !dialog.ShowPicture && !FindVisuals<MusicCover>(window).Any(c => c.IsVisible && c.Width == 96), "nor in a song's name window");
        dialog.CancelCommand.Execute(null);
        await edit;
        // Settings changes it too
        settings.MusicPictures = true;
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(400);
        page = await Music1515Async(vm, "all");
        await Task.Delay(500);
        view = FindVisuals<MusicView>(window).First();
        Check(log, page.Pictures && Covers() >= 4, "on again (from Settings): the pictures are back");
        page.SetLayoutCommand.Execute("list");

        // the player's own switch
        vm.Shell.NavigateTo("Dashboard");
        await Task.Delay(700);
        var shell = FindVisuals<ShellView>(window).First();
        var pill = FindVisuals<Border>(shell).First(b => b.Name == "MusicPill");
        Check(log, FindVisuals<MusicCover>(pill).Any(c => c.IsVisible), "the top bar's player has its picture");
        double before = pill.ActualWidth;
        m.ShowPictures = false;
        await Task.Delay(400);
        Check(log, !FindVisuals<MusicCover>(pill).Any(c => c.IsVisible) && pill.ActualWidth < before && FindVisuals<TextBlock>(pill).Any(t => t.IsVisible && t.Text == Glyphs.Music) && FindVisuals<VolumeBar>(pill).First().Level.ActualWidth > 50,
            $"off: a note instead, the volume as before ({before:0} → {pill.ActualWidth:0} px)");
        // the note still opens Music
        Click152(FindVisuals<Button>(pill).First(b => b.Name == "OpenPart"));
        await Task.Delay(700);
        Check(log, vm.Shell.CurrentPage is MusicViewModel, "the note opens Music");
        Check(log, FindVisuals<MusicCover>(FindVisuals<MusicView>(window).First()).Any(c => c.IsVisible), "the Music page keeps its own pictures");
        vm.Shell.NavigateTo("Dashboard");
        await Task.Delay(600);
        var more = FindVisuals<ToggleButton>(shell).First(b => b.Name == "MusicMore");
        var panel = FindVisuals<Popup>(shell).First(p => p.Name == "MusicPanel");
        more.IsChecked = true;
        await Task.Delay(700);
        var content = (FrameworkElement)panel.Child;
        var pictures = FindVisuals<CheckBox>(content).First(c => c.Name == "PicturesSwitch");
        Check(log, !FindVisuals<MusicCover>(content).Any(c => c.IsVisible) && pictures is { IsVisible: true, IsChecked: false } && FindVisuals<MusicUpNext>(content).First().Panel is { TileHeight: 38 }, "its panel: none, in the list neither; the switch is there");
        pictures.IsChecked = true;
        await Task.Delay(400);
        Check(log, m.ShowPictures && FindVisuals<MusicCover>(content).Count(c => c.IsVisible) >= 3 && FindVisuals<MusicUpNext>(content).First().Panel is { TileHeight: 40 }, "switched on there: they're back");
        panel.IsOpen = false;
        m.ShowPictures = false;
        Svc<MusicWindowService>().ShowQueue = true;
        Svc<MusicWindowService>().DetachAsCommand.Execute("player");
        await Task.Delay(900);
        var w = Svc<MusicWindowService>().Window!;
        Check(log, !FindVisuals<MusicCover>(w).Any(c => c.IsVisible) && FindVisuals<TextBlock>(w).Any(t => t.IsVisible && t.Text == m.Title), "the player's window: none");
        m.ShowPictures = true;
        await Task.Delay(400);
        Check(log, FindVisuals<MusicCover>(w).Count(c => c.IsVisible) >= 3, "and on again");
        vm.Shell.NavigateTo("Settings", "Online");
        await Task.Delay(1200);
        var titles = FindVisuals<TextBlock>(window).Where(t => t.IsVisible).Select(t => t.Text).ToList();
        Check(log, new[] { "Music: pictures on the Music page", "Music: pictures in the player", "Music: keep the songs before in the player's list", "Music: the detached player's look" }.All(titles.Contains), "all four are in Settings → Sidebar & online");
    }

    // ===== the songs before the one playing =====

    private static async Task Earlier1516Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var popout = Svc<MusicWindowService>();
        var (_, page) = await Fresh1515Async(vm, "all");
        m.ShowPlayed = true;
        page.PlayAllCommand.Execute(null);
        popout.ShowQueue = true;
        popout.ShowOptions = false;
        popout.DetachAsCommand.Execute("player");
        await Task.Delay(900);
        var w = popout.Window!;
        SimMouse.Prepare(w);
        var list = FindVisuals<MusicUpNext>(w).First();
        Check(log, m.PlayerList.Count == 12 && m.ListTitle == "Queue" && m.ListText.StartsWith("1 of 12", StringComparison.Ordinal) && list.PlayedToggle.IsChecked == true, $"the list is the whole queue ({m.ListText})");
        var same = m.PlayerList;
        // three songs on, by themselves
        for (int i = 0; i < 3; i++) Invoke1515(m, "OnState", 0, 100.0, 100.0);
        await Task.Delay(600);
        Check(log, ReferenceEquals(same, m.PlayerList) && m.Queue.Take(3).All(t => t.IsPast) && m.Queue.Skip(3).All(t => !t.IsPast) && m.Queue[3].IsCurrent && m.ListText.StartsWith("4 of 12", StringComparison.Ordinal),
            $"three songs later the same list: three before, one playing ({m.ListText})");
        ContentPresenter Line(int i) => (ContentPresenter)list.SongsPart.ItemContainerGenerator.ContainerFromItem(m.Queue[i]);
        double Top(int i) => Line(i).TranslatePoint(new Point(), list.Panel!).Y;
        Check(log, Top(3) >= 0 && Top(3) <= 90 && Top(2) >= 0 && FindVisuals<DockPanel>(Line(2)).First(x => x.Name == "what").Opacity < 0.7 && FindVisuals<Border>(Line(3)).First(b => b.Name == "current").Opacity == 1,
            $"it follows the song: the one before is in sight (dimmed) above it, at {Top(2):0} and {Top(3):0}");
        Capture(w, Path.Combine(dir, "earlier.png"));
        // back to one of them
        Click152(FindVisuals<Button>(Line(1)).First(b => b.CommandParameter is MusicTrack));
        await Task.Delay(400);
        Check(log, ReferenceEquals(m.Current, m.Queue[1]) && m.Queue.Count(t => t.IsPast) == 1 && m.UpNext.Count == 10, $"a click on an earlier song plays it ({m.Title}); the rest comes after it again");
        // looking through the list: it isn't pulled away
        list.Panel!.SetVerticalOffset(160);
        await Task.Delay(150);
        double at = list.Panel.VerticalOffset;
        SimMouse.MoveTo(w, SimMouse.Center(w, list));
        await Task.Delay(100);
        bool over = list.IsMouseOver;
        m.Next();
        await Task.Delay(400);
        Check(log, over && Math.Abs(list.Panel.VerticalOffset - at) < 1, $"with the mouse over it, the list stays where you scrolled it ({at:0})");
        SimMouse.MoveTo(w, new Point(60, 60));
        await Task.Delay(100);
        m.Next();
        await Task.Delay(500);
        Check(log, Math.Abs(Top(3)) < 90 && list.Panel.VerticalOffset < at, "with the mouse elsewhere it follows again");
        // only what's up next
        Click152(list.PlayedToggle);
        await Task.Delay(400);
        Check(log, !m.ShowPlayed && m.PlayerList.Count == 8 && m.ListTitle == "Up next" && m.PlayerList[0] == m.Queue[4] && list.Panel.VerticalOffset == 0 && m.ListText == m.UpNextText, $"the clock: only what's up next ({m.ListText})");
        Press(w, Key.H);
        await Task.Delay(400);
        Check(log, m.ShowPlayed && m.PlayerList.Count == 12, "H: the songs before again");
        // taken out, cleared, shuffled
        m.RemoveFromQueueCommand.Execute(m.Queue[0]);
        await Task.Delay(200);
        Check(log, m.PlayerList.Count == 11 && m.ListText.StartsWith("3 of 11", StringComparison.Ordinal), $"one before it taken out: {m.ListText}");
        m.ClearUpNextCommand.Execute(null);
        await Task.Delay(200);
        Check(log, m.PlayerList.Count == 3 && m.ListText == "3 of 3", "cleared: only what's after it goes; the ones before stay");
        m.Stop();
        page.PlayAllCommand.Execute(null);
        m.Next();
        m.Shuffle = true;
        Check(log, m.Queue[0].IsCurrent && m.Queue.All(t => !t.IsPast) && m.PlayerList.Count == 12, "shuffled: the song playing is first again");
        m.Shuffle = false;
        Check(log, m.Queue[1].IsCurrent && m.Queue[0].IsPast, "and back in order: the one before it is before it");
        // the panel in the top bar is the same
        popout.AttachCommand.Execute(null);
        await Task.Delay(400);
        var shell = FindVisuals<ShellView>(window).First();
        var more = FindVisuals<ToggleButton>(shell).First(b => b.Name == "MusicMore");
        var panel = FindVisuals<Popup>(shell).First(p => p.Name == "MusicPanel");
        for (int i = 0; i < 6; i++) m.Next();
        more.IsChecked = true;
        await Task.Delay(900);
        var inPanel = FindVisuals<MusicUpNext>((FrameworkElement)panel.Child).First();
        var current = (ContentPresenter?)inPanel.SongsPart.ItemContainerGenerator.ContainerFromItem(m.Current);
        Check(log, inPanel.ActualHeight <= 251 && current != null && current.TranslatePoint(new Point(), inPanel.Panel!).Y is >= 0 and < 100, $"in the top bar's panel too: opened at the song playing ({m.ListText})");
        panel.IsOpen = false;
        await Task.Delay(200);
        m.Stop();
        page = await Music1515Async(vm, "all");
        // a short queue takes no more room than it needs
        page.PlayRowCommand.Execute(Row1515(page, "Undertow"));
        m.ClearUpNextCommand.Execute(null);
        m.RemoveFromQueue(m.Queue.Where(t => t.IsPast).ToList());
        more.IsChecked = true;
        await Task.Delay(700);
        Check(log, m.PlayerList.Count == 1 && inPanel.ActualHeight < 100, $"one song: the list is as tall as it needs ({inPanel.ActualHeight:0} px)");
        panel.IsOpen = false;

        // thousands
        await Clear1515Async();
        var big = Enumerable.Range(0, 3000).Select(i => new MusicTrack { YoutubeId = $"v16{i:00000000}", Title = $"Made-up song {i}", Artist = "Someone", Duration = 200 }).ToList();
        m.PlayList(big, big[2000], "Made-up");
        popout.DetachAsCommand.Execute("player");
        await Task.Delay(900);
        w = popout.Window!;
        list = FindVisuals<MusicUpNext>(w).First();
        int made = VisualTreeHelper.GetChildrenCount(list.Panel!);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        m.Next();
        w.UpdateLayout();
        double ms = clock.Elapsed.TotalMilliseconds;
        Check(log, made < 60 && m.PlayerList.Count == 3000 && list.Panel!.VerticalOffset > 2000 * 38 && ms < 400, $"3,000 songs: {made} lines made, opened at the song playing, the next song in {ms:0} ms");
        m.Stop();
    }

    // ===== the slim bar =====

    private static async Task Bar1516Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var popout = Svc<MusicWindowService>();
        var settings = Svc<SettingsService>().Current;
        settings.MusicBarWindow = null;
        var (_, page) = await Fresh1515Async(vm, "all");
        page.PlayAllCommand.Execute(null);
        Invoke1515(m, "OnState", 1, 60.0, 252.0);
        m.Volume = 60;
        popout.DetachAsCommand.Execute("bar");
        await Until(() => popout.Window is { IsLoaded: true }, 30);
        await Task.Delay(700);
        var w = (MusicBarWindow)popout.Window!;
        SimMouse.Prepare(w);
        var strip = w.Strip;
        var volume = FindVisuals<VolumeBar>(w).First();
        Check(log, popout.IsOpen && w is { WindowStyle: WindowStyle.None, AllowsTransparency: true, Topmost: true, ShowInTaskbar: false } && m.IsPlaying, "the slim bar: a window without a title bar, on top, the music goes on");
        Check(log, w.Bar.ActualHeight == 36 && w.Bar.ActualWidth is > 400 and < 520 && volume.IsVisible && volume.Level.ActualWidth > 60 && strip.PlayPart.IsVisible && strip.NextPart.IsVisible && strip.PreviousPart.IsVisible,
            $"one line of {w.Bar.ActualWidth:0}×{w.Bar.ActualHeight:0}: the song, previous / play / next, the volume ({volume.Level.ActualWidth:0} px)");
        Check(log, FindVisuals<MusicStrip>(FindVisuals<ShellView>(window).First()).Any(), "the very control that's in the top bar");
        Capture1516(w, Path.Combine(dir, "bar.png"));
        // its buttons, for real
        await SimMouse.ClickAsync(w, SimMouse.Center(w, strip.PlayPart));
        Check(log, !m.IsPlaying, "pause");
        await SimMouse.ClickAsync(w, SimMouse.Center(w, strip.PlayPart));
        string first = m.Title;
        await SimMouse.ClickAsync(w, SimMouse.Center(w, strip.NextPart));
        Check(log, m.IsPlaying && m.Title != first, $"next: {m.Title}");
        await SimMouse.ClickAsync(w, SimMouse.Center(w, strip.PreviousPart));
        Check(log, m.Title == first, "previous");
        await SimMouse.ClickAsync(w, SimMouse.At(w, volume.Level, volume.Level.ActualWidth * 0.3, volume.Level.ActualHeight / 2));
        Check(log, m.Volume is >= 24 and <= 33, $"the volume: {m.Volume}");
        w.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120) { RoutedEvent = UIElement.MouseWheelEvent });
        double up = m.Volume;
        Check(log, up is >= 29 and <= 38, $"the wheel: {up}");
        // the buttons stay where they are from song to song
        double x = strip.PlayPart.TranslatePoint(new Point(), w).X;
        page.PlayRowCommand.Execute(Row1515(page, "Three Hours"));
        await Task.Delay(300);
        Check(log, Math.Abs(strip.PlayPart.TranslatePoint(new Point(), w).X - x) < 0.6, "a longer name doesn't move the buttons");
        Press(w, Key.M);
        Check(log, m.IsMuted, "keys: M");
        Press(w, Key.M);
        Press(w, Key.Space);
        Check(log, !m.IsPlaying, "Space");
        Press(w, Key.Space);
        // without pictures, without the song
        m.ShowPictures = false;
        await Task.Delay(300);
        Check(log, !FindVisuals<MusicCover>(w).Any(c => c.IsVisible) && FindVisuals<TextBlock>(w).Any(t => t.IsVisible && t.Text == m.Title), "pictures off: a note and the name");
        m.ShowPictures = true;
        double wide = w.Bar.ActualWidth;
        popout.BarSong = false;
        await Task.Delay(400);
        Check(log, w.Bar.ActualWidth < wide - 180 && !FindVisuals<TextBlock>(w).Any(t => t.IsVisible && t.Text == m.Title) && !FindVisuals<MusicCover>(w).Any(c => c.IsVisible) && w.Grip.IsVisible && volume.IsVisible && strip.PlayPart.IsVisible,
            $"Song name off: only the buttons and the volume ({w.Bar.ActualWidth:0} px), and something to take it by");
        Capture1516(w, Path.Combine(dir, "bar-buttons.png"));
        popout.BarSong = true;
        await Task.Delay(300);
        // its menu
        await SimMouse.ClickAsync(w, SimMouse.Center(w, strip), right: true);
        await Task.Delay(300);
        var menu = typeof(MusicFloatingWindow).GetMethod("OpenMenu", Hidden1515)!;
        var opened = (ContextMenu)menu.Invoke(w, [w, PlacementMode.MousePoint])!;
        var items = opened.Items.OfType<MenuItem>().ToList();
        Check(log, items.Select(i => i.Header as string).SequenceEqual(["Player", "Slim bar", "Pocket player", "Song name", "Pictures", "Stay on top", "Open Music in Satchel", "Back into Satchel's top bar", "Stop the music"])
                   && items[1].IsChecked && !items[0].IsChecked && items[3].IsChecked && items[4].IsChecked, $"its menu: {string.Join(" · ", items.Select(i => i.Header))}");
        opened.IsOpen = false;
        popout.OnTop = false;
        Check(log, w is { Topmost: false, ShowInTaskbar: true }, "not on top: it gets a taskbar button");
        popout.OnTop = true;
        // its place is kept
        w.Left = 300;
        w.Top = 220;
        await Task.Delay(150);
        popout.AttachCommand.Execute(null);
        await Task.Delay(400);
        Check(log, !popout.IsOpen && settings.MusicBarWindow is { Left: 300, Top: 220 } && settings.MusicWindow == null | settings.MusicWindow?.Left != 300, "back in the top bar; the bar's place is kept");
        popout.DetachCommand.Execute(null);
        await Task.Delay(700);
        Check(log, popout.Window is MusicBarWindow { Left: > 298 and < 302, Top: > 218 and < 222 }, "detached again: the bar, where it was");
        // a double click: the whole player
        w = (MusicBarWindow)popout.Window!;
        SimMouse.Prepare(w);
        var on = SimMouse.Center(w, w.Strip.SongPart);
        await SimMouse.ClickAsync(w, on);
        try { await SimMouse.ClickAsync(w, on); }
        catch (InvalidOperationException) { /* it changed while the button was down */ }
        await Task.Delay(600);
        Check(log, popout.Window is MusicPlayerWindow && settings.MusicLook == "player" && popout.IsOpen, "a double click on the song: the whole player");
    }

    // ===== the click wheel =====

    private static async Task Wheel1516Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var popout = Svc<MusicWindowService>();
        Svc<SettingsService>().Current.MusicPocketWindow = null;
        var (_, page) = await Fresh1515Async(vm, "all");
        page.PlayAllCommand.Execute(null);
        Invoke1515(m, "OnState", 1, 100.0, 252.0);
        m.Volume = 50;
        popout.DetachAsCommand.Execute("pocket");
        await Until(() => popout.Window is { IsLoaded: true }, 30);
        await Task.Delay(800);
        var w = (MusicPocketWindow)popout.Window!;
        SimMouse.Prepare(w);
        var wheel = w.Wheel;
        var pocket = w.Pocket;
        Point On(double angle) => wheel.TranslatePoint(wheel.PointAt(angle), w);
        Point Middle() => SimMouse.Center(w, wheel);
        Check(log, wheel.PartAt(wheel.PointAt(270)) == ClickWheel.Part.Menu && wheel.PartAt(wheel.PointAt(0)) == ClickWheel.Part.Next && wheel.PartAt(wheel.PointAt(90)) == ClickWheel.Part.Play
                   && wheel.PartAt(wheel.PointAt(180)) == ClickWheel.Part.Previous && wheel.PartAt(new Point(86, 86)) == ClickWheel.Part.Middle && wheel.PartAt(new Point(3, 3)) == ClickWheel.Part.None, "its parts: menu on top, next, play, previous, the middle; its corners are the body's");
        Check(log, pocket is { IsNowPlaying: true, IsMenu: false, Title: "Now playing" }, "it opens at the song playing");
        wheel.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120) { RoutedEvent = UIElement.MouseWheelEvent });
        Check(log, m.Volume == 55, $"the mouse wheel over it: up is louder ({m.Volume})");
        m.Volume = 50;
        // pressed
        await SimMouse.ClickAsync(w, On(90));
        Check(log, !m.IsPlaying, "the bottom: pause");
        await SimMouse.ClickAsync(w, On(90));
        Check(log, m.IsPlaying, "and play");
        string first = m.Title;
        await SimMouse.ClickAsync(w, On(0));
        Check(log, m.Title != first, $"the right: next ({m.Title})");
        await SimMouse.ClickAsync(w, On(180));
        Check(log, m.Title == first, "the left: previous");
        // turned: the volume while the song shows
        List<Point> Arc(double from, double degrees) => Enumerable.Range(0, (int)Math.Abs(degrees / 3) + 1).Select(i => On(from + Math.Sign(degrees) * i * 3)).ToList();
        await SimMouse.PathAsync(w, Arc(-60, 120), 8);
        Check(log, m.Volume is >= 62 and <= 68 && m.Title == first && m.IsPlaying, $"a third of the way round, clockwise: louder ({m.Volume}), nothing pressed");
        await SimMouse.PathAsync(w, Arc(60, -180), 8);
        Check(log, m.Volume is >= 36 and <= 44, $"half the way back: quieter ({m.Volume})");
        double before = m.Volume;
        await SimMouse.PathAsync(w, Arc(300, 120), 8);
        Check(log, m.Volume > before + 10, "past the top and the right (over 360°) too");
        // held: forward
        Invoke1515(m, "OnState", 1, 100.0, 252.0);
        await SimMouse.PathAsync(w, [On(0), On(1)], 18, holdMs: 1000);
        Check(log, m.Title == first && m.Position is >= 110 and <= 125, $"the right held down: forward ({m.Position:0} s), not the next song");
        double now = m.Position;
        await SimMouse.PathAsync(w, [On(180), On(181)], 18, holdMs: 1000);
        Check(log, m.Position < now - 5, $"the left held down: back ({m.Position:0} s)");
        // the menu
        await SimMouse.ClickAsync(w, On(270));
        Check(log, pocket is { IsMenu: true, Title: "Music" } && pocket.Rows.Count == 6 && pocket.Rows[0] is { Text: "Now playing", IsSelected: true }, $"MENU: {string.Join(" · ", pocket.Page.Items.Select(i => i.Text))}");
        await SimMouse.PathAsync(w, Arc(-90, 60), 8);
        Check(log, pocket.Page.Selected is 3 or 4 && m.Volume > before, $"turned: down the list (line {pocket.Page.Selected + 1}), the volume stays");
        await SimMouse.PathAsync(w, Arc(0, -200), 6);
        Check(log, pocket.Page.Selected == 0, "back up, as far as it goes");
        wheel.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = UIElement.MouseWheelEvent });
        Check(log, pocket.Page.Selected == 1, "the mouse wheel over it: a line");
        await SimMouse.ClickAsync(w, Middle());
        Check(log, pocket.Title == "Queue", "the middle: what's selected");
        await SimMouse.ClickAsync(w, On(270));
        Check(log, pocket.Title == "Music" && pocket.Page.Selected == 1, "MENU: back, where you were");
        // a line clicked
        var line = FindVisuals<Border>(w).First(b => b.Name == "line" && b.DataContext is PocketItem { Text: "Artists" });
        await SimMouse.ClickAsync(w, SimMouse.Center(w, line));
        await Until(() => pocket.Page.Items.Count > 3, 30);
        Check(log, pocket.Title == "Artists" && pocket.Page.Items.Count == 7, $"a click on a line: {string.Join(", ", pocket.Page.Items.Select(i => i.Text))}");
        Capture1516(w, Path.Combine(dir, "wheel.png"));
        // keys
        Press(w, Key.Down);
        Check(log, pocket.Page.Selected == 1, "↓");
        Press(w, Key.Escape);
        Check(log, pocket.Title == "Music", "Esc: back");
        Press(w, Key.Up);
        Press(w, Key.PageDown);
        Check(log, pocket.Page.Selected == 7, "Page down");
        Press(w, Key.Enter);
        Check(log, pocket.Title == "Settings", "Enter");
        Press(w, Key.Back);
        Press(w, Key.Back);
        Check(log, pocket.Title == "Music", "Backspace; at the first menu it stays");
        Press(w, Key.Space);
        Check(log, !m.IsPlaying, "Space");
        Press(w, Key.Space);
    }

    // ===== the pocket player's menus =====

    private static async Task Pocket1516Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var popout = Svc<MusicWindowService>();
        var settings = Svc<SettingsService>().Current;
        var (lib, page) = await Fresh1515Async(vm, "all");
        page.PlayAllCommand.Execute(null);
        popout.DetachAsCommand.Execute("pocket");
        await Task.Delay(900);
        var w = (MusicPocketWindow)popout.Window!;
        var pocket = w.Pocket;
        async Task Go(params string[] names)
        {
            while (pocket.IsNowPlaying || pocket.Title != "Music") pocket.Menu();
            foreach (var n in names)
            {
                await Until(() => pocket.Page.Items.Any(i => i.Text == n), 30);
                pocket.Run(pocket.Page.Items.First(i => i.Text == n));
                await Task.Delay(60);
            }
        }
        string Items() => string.Join(" · ", pocket.Page.Items.Select(i => i.Text));

        Check(log, FindVisuals<VolumeBar>(w).First().IsVisible && FindVisuals<SeekBar>(w).Any(s => s is { IsLevel: false, IsVisible: true }) && w.VolumeNumber.IsVisible && FindVisuals<MusicCover>(w).Any(c => c.IsVisible)
                   && FindVisuals<TextBlock>(w).Any(t => t.IsVisible && t.Text == m.Title) && pocket.QueueText == "1 of 12", $"the screen: picture, {m.Title}, {pocket.QueueText}, where it is, the volume (and its number)");
        Check(log, Math.Abs(w.Body.ActualWidth - 238) < 1 && Math.Abs(w.Body.ActualHeight - 402) < 1, "as large as it should be");
        m.SeekToCommand.Execute(0.5);
        // playlists
        await Go("Playlists");
        await Until(() => pocket.Page.Items.Count == 3, 30);
        Check(log, Items() == "Night drive · Focus · Rainy café" && pocket.Page.Items[0] is { Detail: "5", Opens: true }, $"Playlists: {Items()}");
        await Go("Playlists", "Focus");
        await Until(() => pocket.Page.Items.Count == 5, 30);
        Check(log, pocket.Title == "Focus" && Items() == "Shuffle · Copper Kettle · Moss Garden (Ambient Mix) · Small Hours · Harbour Fog | Smoky Late Night Jazz 🎷 | 4K", $"Focus: {Items()}");
        pocket.Run(pocket.Page.Items[2]);
        await Task.Delay(200);
        Check(log, m.Title == "Moss Garden (Ambient Mix)" && m.SourceName == "Focus" && m.Queue.Count == 4 && pocket.IsNowPlaying && pocket.QueueText == "2 of 4", $"a song plays, with the playlist after it ({pocket.QueueText})");
        pocket.Menu();
        Check(log, pocket.Title == "Focus" && pocket.Page.Items[2].IsCurrent, "MENU: back to its list, the song marked");
        pocket.Menu();
        Check(log, pocket.Title == "Playlists", "and back again");
        // the queue, at the song playing
        await Go("Queue");
        Check(log, pocket.Page.Items.Count == 4 && pocket.Page.Selected == 1 && pocket.Page.Items[1].IsCurrent && Items().StartsWith("Copper Kettle", StringComparison.Ordinal), "Queue: at the song playing, the one before it above");
        pocket.Run(pocket.Page.Items[0]);
        Check(log, m.Title == "Copper Kettle" && pocket.IsNowPlaying, "an earlier one plays");
        await Go("Queue");
        m.AddToQueue([lib.Tracks[0]]);
        Check(log, pocket.Page.Items.Count == 5, "it follows what's added meanwhile");
        // all songs, artists, tags
        await Go("All songs");
        await Until(() => pocket.Page.Items.Count == 13, 30);
        Check(log, pocket.Page.Items.Count == 13 && pocket.Page.Items[1].Text == "Copper Kettle" && pocket.HasScroll && pocket.ScrollHeight > 9, "All songs: by name, each once, with a scroll bar");
        pocket.MoveBy(100);
        Check(log, pocket.Page.Selected == 12 && pocket.Rows.Count == 6 && pocket.Rows[^1].IsSelected, "to the end");
        pocket.Run(pocket.Page.Items[0]);
        Check(log, m.Shuffle && m.Queue.Count == 12 && pocket.IsNowPlaying && m.SourceName == "All tracks", "Shuffle: all of them, mixed");
        m.Shuffle = false;
        await Go("Artists", "Saltmarsh");
        await Until(() => pocket.Page.Items.Count == 3, 30);
        Check(log, Items() == "Shuffle · Small Hours · Undertow", $"an artist: {Items()}");
        await Go("Tags");
        await Until(() => pocket.Page.Items.Count == 6, 30);
        Check(log, Items() == "#ambient · #calm · #jazz · #night · #rain · #vocal", $"Tags: {Items()}");
        await Go("Tags", "#rain");
        await Until(() => pocket.Page.Items.Count == 3, 30);
        pocket.Run(pocket.Page.Items[1]);
        Check(log, m.SourceName == "#rain" && m.Queue.Count == 2, "a tag's songs");
        await Go("Shuffle all songs");
        await Until(() => m.Queue.Count == 12, 30);
        Check(log, m.Queue.Count == 12 && m.Shuffle && pocket.IsNowPlaying, "Shuffle all songs");
        // settings
        await Go("Settings");
        Check(log, Items() == "Shuffle · Repeat · Speed · Sleep timer · Pictures · Stay on top · Colour · Size · Look · Back into Satchel" && pocket.Page.Items[0].Detail == "On", $"Settings: {Items()}");
        PocketItem At(string text) => pocket.Page.Items.First(i => i.Text == text);
        pocket.Run(At("Shuffle"));
        pocket.Run(At("Repeat"));
        pocket.Run(At("Speed"));
        pocket.Run(At("Pictures"));
        pocket.Run(At("Stay on top"));
        Check(log, !m.Shuffle && m.RepeatMode == "one" && m.Speed == 1.25 && !m.ShowPictures && !popout.OnTop && At("Shuffle").Detail == "Off" && At("Repeat").Detail == "One" && At("Speed").Detail == "1.25×" && At("Pictures").Detail == "Off"
                   && !w.Topmost && pocket.Title == "Settings", "each changes at once, and says what it is now");
        m.RepeatMode = "all";
        m.Speed = 1;
        m.ShowPictures = true;
        popout.OnTop = true;
        await Go("Settings", "Sleep timer", "In 30 minutes");
        Check(log, m.SleepMode == "30" && At("In 30 minutes").IsCurrent && pocket.Title == "Sleep timer", "the sleep timer");
        m.SleepMode = "";
        await Go("Settings", "Colour", "Graphite");
        Check(log, settings.MusicPocketColor == "graphite" && w.Body.Background is LinearGradientBrush && At("Graphite").IsCurrent, "its colour");
        settings.MusicPocketColor = "theme";
        await Task.Delay(100);
        Check(log, w.Body.Background is SolidColorBrush, "and the theme's again");
        double wide = w.ActualWidth;
        await Go("Settings", "Size");
        await Task.Delay(400);
        Check(log, settings.MusicPocketSize == "L" && w.ActualWidth > wide * 1.15, $"its size: {wide:0} → {w.ActualWidth:0} px");
        settings.MusicPocketSize = "M";
        await Task.Delay(300);
        // the library changes meanwhile
        await Go("Playlists", "Focus");
        await Until(() => pocket.Page.Items.Count == 5, 30);
        await m.EditSongsAsync([new SongEdit(Id1515(3), "A kettle of copper", null, null)]);
        await Task.Delay(200);
        Check(log, pocket.Title == "Music", "songs renamed: lists made before go (back at the first menu)");
        await Go("Playlists", "Focus");
        await Until(() => pocket.Page.Items.Count == 5, 30);
        Check(log, pocket.Page.Items[1].Text == "A kettle of copper", "opened again: the new name");
        // hidden while the library is being read: what was read isn't used
        var asked = typeof(MusicPocketViewModel).GetMethod("ReadLibraryAsync", Hidden1515)!;
        typeof(MusicPocketViewModel).GetMethod("Forget", Hidden1515)!.Invoke(pocket, null);
        var reading = (Task<bool>)asked.Invoke(pocket, null)!;
        typeof(MusicPocketViewModel).GetMethod("Forget", Hidden1515)!.Invoke(pocket, null);
        Check(log, await reading && (int)typeof(MusicPocketViewModel).GetField("_reads", Hidden1515)!.GetValue(pocket)! >= 2, "something hidden while the library is read: it's read once more");
        // a long list is gone through quickly
        await Svc<DataStore>().AddRangeAsync(Enumerable.Range(0, 1200).Select(i => new MusicTrack { YoutubeId = $"pk6{i:00000000}", Title = $"{(char)('A' + i / 50)} song {i:0000}", PlaylistId = lib.Focus.Id, SortOrder = 10 + i, Duration = 100 }));
        typeof(MusicPocketViewModel).GetMethod("Forget", Hidden1515)!.Invoke(pocket, null);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Go("All songs");
        await Until(() => pocket.Page.Items.Count > 1000, 50);
        Check(log, pocket.Page.Items.Count == 1213, $"1,200 more songs: listed in {clock.Elapsed.TotalMilliseconds:0} ms");
        for (int i = 0; i < 60; i++) pocket.Turn(1);
        Check(log, pocket.Page.Selected > 150 && pocket.Letter.Length == 1, $"turned without a stop: faster and faster (line {pocket.Page.Selected + 1:#,0}), with the letter it's at ({pocket.Letter})");
        Capture1516(w, Path.Combine(dir, "pocket-letter.png"));
        await Until(() => pocket.Letter.Length == 0, 20);
        int slow = pocket.Page.Selected;
        pocket.Turn(1);
        Check(log, pocket.Page.Selected == slow + 1, "a single notch after a pause: one line");
        // back into Satchel
        await Go("Settings", "Back into Satchel");
        await Task.Delay(400);
        Check(log, !popout.IsOpen && m.HasTrack && FindVisuals<Border>(FindVisuals<ShellView>(window).First()).First(b => b.Name == "MusicPill").IsVisible, "Back into Satchel: the top bar's player");
    }

    // ===== changing from one to another =====

    private static async Task Looks1516Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var popout = Svc<MusicWindowService>();
        var settings = Svc<SettingsService>().Current;
        settings.MusicWindow = settings.MusicBarWindow = settings.MusicPocketWindow = null;
        popout.ShowQueue = popout.ShowOptions = false;
        var (_, page) = await Fresh1515Async(vm, "all");
        page.PlayAllCommand.Execute(null);
        Invoke1515(m, "OnState", 1, 60.0, 252.0);
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(600);
        // from the panel, in each look
        var shell = FindVisuals<ShellView>(window).First();
        var more = FindVisuals<ToggleButton>(shell).First(b => b.Name == "MusicMore");
        var panel = FindVisuals<Popup>(shell).First(p => p.Name == "MusicPanel");
        more.IsChecked = true;
        await Task.Delay(600);
        var buttons = FindVisuals<Button>((FrameworkElement)panel.Child).Where(b => b.CommandParameter is "player" or "bar" or "pocket").ToList();
        Check(log, buttons.Select(b => (string)b.CommandParameter).SequenceEqual(["player", "bar", "pocket"]) && buttons.All(b => b.IsVisible), "the panel offers all three");
        Click152(buttons[1]);
        await Task.Delay(800);
        Check(log, popout.Window is MusicBarWindow && !panel.IsOpen, "the slim bar, from there");
        // V: one after the other; the pill doesn't come back in between
        var pill = FindVisuals<Border>(shell).First(b => b.Name == "MusicPill");
        int shown = 0;
        DependencyPropertyChangedEventHandler seen = (_, e) => { if (e.NewValue is true) shown++; };
        pill.IsVisibleChanged += seen;
        Press(popout.Window!, Key.V);
        await Task.Delay(700);
        Check(log, popout.Window is MusicPocketWindow, "V: the pocket player");
        Press(popout.Window!, Key.V);
        await Task.Delay(700);
        Check(log, popout.Window is MusicPlayerWindow, "V: the player");
        Press(popout.Window!, Key.V);
        await Task.Delay(700);
        pill.IsVisibleChanged -= seen;
        Check(log, popout.Window is MusicBarWindow && shown == 0 && m is { IsPlaying: true, HasTrack: true } && popout.IsOpen, "V: the bar again — the same music all along, and the top bar's player stayed out of it");
        // it changes where it is
        var work = WindowFit.MonitorOf(new System.Windows.Interop.WindowInteropHelper(popout.Window!).Handle)!.Value.Monitor;
        double scale = WindowFit.Scale(popout.Window!);
        popout.Window!.Left = (work.Right / scale) - popout.Window.ActualWidth - 6;
        popout.Window.Top = (work.Bottom / scale) - popout.Window.ActualHeight - 6;
        await Task.Delay(200);
        var bar = WindowFit.Bounds(popout.Window)!.Value;
        popout.SetLookCommand.Execute("pocket");
        await Task.Delay(700);
        var pocket = WindowFit.Bounds(popout.Window)!.Value;
        popout.SetLookCommand.Execute("bar");
        await Task.Delay(700);
        var again = WindowFit.Bounds(popout.Window)!.Value;
        // flush with the screen's edge: only its shadow hangs over
        popout.Window!.Left = (work.Right / scale) - popout.Window.ActualWidth + 60;
        popout.Window.Top = (work.Bottom / scale) - popout.Window.ActualHeight + 24;
        typeof(MusicFloatingWindow).GetMethod("KeepOnScreen", Hidden1515)!.Invoke(popout.Window, null);
        await Task.Delay(200);
        var flush = WindowFit.Bounds(popout.Window)!.Value;
        Check(log, Math.Abs(flush.Right - (work.Right + 12 * scale)) < 3 && Math.Abs(flush.Bottom - (work.Bottom + 14 * scale)) < 3, $"it can be put flush against the screen's edge, over the taskbar too ({flush.Right},{flush.Bottom} of {work.Right},{work.Bottom}: its shadow's room is past it)");
        Check(log, Math.Abs(pocket.Right - bar.Right) < 3 && Math.Abs(pocket.Bottom - bar.Bottom) < 3 && Math.Abs(again.Left - bar.Left) < 3 && Math.Abs(again.Top - bar.Top) < 3,
            $"at the bottom right it grows up and to the left, and comes back to where it was ({bar.Right},{bar.Bottom} · {pocket.Right},{pocket.Bottom} · {again.Right},{again.Bottom})");
        popout.Window!.Left = 60;
        popout.Window.Top = 40;
        await Task.Delay(200);
        bar = WindowFit.Bounds(popout.Window)!.Value;
        popout.SetLookCommand.Execute("player");
        await Task.Delay(700);
        var player = WindowFit.Bounds(popout.Window!)!.Value;
        Check(log, Math.Abs(player.Left - bar.Left) < 3 && Math.Abs(player.Top - bar.Top) < 3 && player.Height > 150, "at the top left it grows down and to the right");
        // the player's own buttons for it
        var w = popout.Window!;
        Click152((Button)w.FindName("PocketLookButton"));
        await Task.Delay(600);
        Check(log, popout.Window is MusicPocketWindow && settings.MusicLook == "pocket", "the player's title bar: pocket player");
        popout.SetLookCommand.Execute("player");
        await Task.Delay(600);
        Click152((Button)popout.Window!.FindName("BarLookButton"));
        await Task.Delay(600);
        Check(log, popout.Window is MusicBarWindow, "and slim bar");
        // Settings
        settings.MusicLook = "pocket";
        await Task.Delay(600);
        Check(log, popout.Window is MusicPocketWindow && popout.IsPocketLook, "Settings: the window changes at once");
        settings.MusicLook = "something else";
        await Task.Delay(400);
        Check(log, popout.Look == "player" && popout.Window is MusicPlayerWindow, "a look it doesn't know: the player");
        // stopped and started: in the last look
        settings.MusicLook = "bar";
        await Task.Delay(400);
        m.Stop();
        await Task.Delay(300);
        Check(log, !popout.IsOpen && settings is { MusicDetached: true, MusicLook: "bar" }, "stopped: the window goes");
        page = await Music1515Async(vm, "all");
        page.PlayAllCommand.Execute(null);
        await Task.Delay(700);
        Check(log, popout.Window is MusicBarWindow, "something plays: the bar again");
        popout.Window!.Close();
        await Task.Delay(400);
        Check(log, !popout.IsOpen && !settings.MusicDetached && m.HasTrack, "closed (Alt+F4): back in the top bar");
        // the palette
        vm.OpenPalette();
        await Task.Delay(400);
        var palette = vm.Palette!;
        palette.Query = "pocket player";
        await Task.Delay(300);
        Check(log, palette.Results.Any(r => r.Title == "Music as a pocket player"), "the palette has the looks");
        palette.Query = "ipod";
        await Task.Delay(300);
        Check(log, palette.Results.Any(r => r.Title == "Music as a pocket player"), "found by what people call it, too");
        vm.Palette = null;
        Check(log, Svc<MusicWindowService>().NextLookCommand.CanExecute(null) && Shortcuts.All.Any(g => g.Items.Any(i => i.Keys == "V")), "V is in the shortcuts");
    }

    // ===== locked, hidden =====

    private static async Task Locked1516Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var popout = Svc<MusicWindowService>();
        var privacy = Svc<PrivacyService>();
        var settings = Svc<SettingsService>().Current;
        settings.HidePrivateOnUnlock = false;
        settings.PrivateNeedsPassword = false;
        async Task Unlock()
        {
            var lockVm = (LockViewModel)vm.CurrentView!;
            lockVm.Password = Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-password").Skip(1).First();
            await lockVm.UnlockCommand.ExecuteAsync(null);
            await Until(() => vm.Shell != null, 50);
            await Task.Delay(900);
        }
        var (lib, page) = await Fresh1515Async(vm, "all");
        page.PlayRowCommand.Execute(Row1515(page, "Ferry Lights"));
        popout.DetachAsCommand.Execute("bar");
        await Task.Delay(800);
        Check(log, FindVisuals<TextBlock>(popout.Window!).Any(t => t.IsVisible && t.Text == "Ferry Lights"), "the bar says Ferry Lights");
        await vm.LockAsync();
        await Task.Delay(700);
        var w = popout.Window!;
        var texts = FindVisuals<TextBlock>(w).Where(t => t.IsVisible).Select(t => t.Text).ToList();
        Check(log, popout.IsOpen && w.Title == "Music" && !texts.Any(t => t.Contains("Ferry", StringComparison.Ordinal)) && texts.Contains("Satchel is locked") && !FindVisuals<MusicCover>(w).Any(c => c.IsVisible)
                   && FindVisuals<VolumeBar>(w).First().IsVisible && ((MusicBarWindow)w).Strip.PlayPart.IsVisible, "locked: the bar has its buttons and the volume, nothing of the song");
        Capture1516(w, Path.Combine(dir, "locked-bar.png"));
        Press(w, Key.N);
        Check(log, m.HasTrack, "and its keys work");
        popout.SetLookCommand.Execute("pocket");
        await Task.Delay(700);
        var pw = (MusicPocketWindow)popout.Window!;
        texts = FindVisuals<TextBlock>(pw).Where(t => t.IsVisible).Select(t => t.Text).ToList();
        pw.Pocket.Menu();
        pw.Pocket.Select();
        double at = m.Volume;
        pw.Pocket.Turn(3);
        Check(log, pw.Pocket is { IsLocked: true, IsMenu: false, IsNowPlaying: false, Title: "Locked" } && pw.LockedPart.IsVisible && !texts.Any(t => t == m.Title || t == m.Artist) && pw.Pocket.Rows.Count == 0 && m.Volume == at + 6,
            "changed to the pocket player while locked: no song, no menus; the wheel is the volume");
        Capture1516(pw, Path.Combine(dir, "locked-pocket.png"));
        await Unlock();
        Check(log, pw.Pocket is { IsLocked: false, IsNowPlaying: true } && FindVisuals<TextBlock>(pw).Any(t => t.IsVisible && t.Text == m.Title), $"unlocked: the song again ({m.Title})");
        // in a menu when it locks: not there afterwards
        pw.Pocket.Menu();
        pw.Pocket.Run(pw.Pocket.Page.Items.First(i => i.Text == "All songs"));
        await Until(() => pw.Pocket.Page.Items.Count > 5, 30);
        await vm.LockAsync();
        await Task.Delay(600);
        Check(log, pw.Pocket.Rows.Count == 0 && !FindVisuals<TextBlock>(pw).Any(t => t.IsVisible && t.Text.Contains("Kettle", StringComparison.Ordinal)), "locked with a list open: none of it shows");
        await Unlock();
        Check(log, pw.Pocket.IsNowPlaying, "unlocked: at the song playing");
        // private songs hidden: they aren't in its lists
        await privacy.SetVisibleAsync(true);
        await Task.Delay(400);
        var music = await Music1515Async(vm, "all");
        // (pages are made anew when private things show)
        await Until(() => (music = vm.Shell!.GetPage<MusicViewModel>("Music")!).Playlists.Any(p => p.Id == lib.Rain.Id), 60);
        await privacy.SetAsync(music.Playlists.First(p => p.Id == lib.Rain.Id), true, quiet: true);
        await privacy.SetVisibleAsync(false);
        await Task.Delay(600);
        pw = (MusicPocketWindow)popout.Window!;
        while (pw.Pocket.IsNowPlaying || pw.Pocket.Title != "Music") pw.Pocket.Menu();
        pw.Pocket.Run(pw.Pocket.Page.Items.First(i => i.Text == "Playlists"));
        await Until(() => pw.Pocket.Page.Items.Count == 2, 30);
        Check(log, pw.Pocket.Page.Items.Select(i => i.Text).SequenceEqual(["Night drive", "Focus"]), "a hidden private playlist isn't in its lists");
        await privacy.SetVisibleAsync(true);
        await Task.Delay(500);
        Check(log, pw.Pocket.Title == "Music", "shown again: its lists are read anew");
        await privacy.SetVisibleAsync(false);
        privacy.SetTabPrivate("Music", true, quiet: true);
        await Task.Delay(500);
        Check(log, !popout.IsOpen, "Music a hidden private tab: the window is gone");
        privacy.SetTabPrivate("Music", false, quiet: true);
        await Task.Delay(400);
    }
}
#endif
