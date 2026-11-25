#if DEBUG
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.Views;

namespace Satchel;

internal static partial class DebugAutomation
{
    /// <summary>A see-through window on a plain ground, twice as large (it has no background of its own).</summary>
    private static void Capture1516(Window w, string path, Color? ground = null)
    {
        w.UpdateLayout();
        var root = (FrameworkElement)w.Content;
        double width = w.ActualWidth, height = w.ActualHeight;
        const double zoom = 2;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(zoom, zoom));
            dc.DrawRectangle(new SolidColorBrush(ground ?? Color.FromRgb(0x9A, 0xA7, 0xB0)), null, new Rect(0, 0, width, height));
            var all = new Rect(0, 0, width, height);
            dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = all, ViewportUnits = BrushMappingMode.Absolute, Viewport = all }, null, all);
            dc.Pop();
        }
        var bmp = new RenderTargetBitmap((int)(width * zoom), (int)(height * zoom), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        png.Save(fs);
    }

    private static async Task V1516LookAsync(MainWindow window, MainWindowViewModel vm, string dir)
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
        var m = Svc<MusicService>();
        var popout = Svc<MusicWindowService>();
        var lib = await Seed1515Async();
        var page = await Music1515Async(vm, "all");
        page.PlayRowCommand.Execute(page.Songs.ElementAt(4));
        Invoke1515(m, "OnState", 1, 70.0, 252.0);
        page.Pictures = false;
        await Task.Delay(600);
        await Shot1515(window, dir, "1-rows-plain");
        page.SetTileSizeCommand.Execute("M");
        await Shot1515(window, dir, "2-tiles-plain");
        page.SetTileSizeCommand.Execute("S");
        await Shot1515(window, dir, "3-tiles-plain-small");
        page.SetLayoutCommand.Execute("list");
        page.ToggleSelectCommand.Execute(page.Songs.ElementAt(1));
        page.ToggleSelectCommand.Execute(page.Songs.ElementAt(2));
        page.ToggleCardCommand.Execute(null);
        await Shot1515(window, dir, "4-rows-plain-selected");
        page.ClearSelectionCommand.Execute(null);
        page.ToggleCardCommand.Execute(null);
        page.Pictures = true;
        page.SetLayoutCommand.Execute("list");

        // the panel: the queue with the songs before
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(700);
        var shell = FindVisuals<ShellView>(window).First();
        var more = FindVisuals<ToggleButton>(shell).First(b => b.Name == "MusicMore");
        var panel = FindVisuals<Popup>(shell).First(p => p.Name == "MusicPanel");
        more.IsChecked = true;
        await Task.Delay(800);
        CaptureWithPopup155(window, panel, Path.Combine(dir, "5-panel.png"));
        m.ShowPictures = false;
        await Task.Delay(500);
        CaptureWithPopup155(window, panel, Path.Combine(dir, "6-panel-plain.png"));
        panel.IsOpen = false;
        await Task.Delay(300);
        await Shot1515(window, dir, "7-dashboard-plain");
        m.ShowPictures = true;

        // the window
        settings.MusicWindow = settings.MusicBarWindow = settings.MusicPocketWindow = null;
        popout.ShowQueue = true;
        popout.ShowOptions = false;
        popout.DetachAsCommand.Execute("player");
        await Task.Delay(900);
        Capture(popout.Window!, Path.Combine(dir, "8-player.png"));
        m.ShowPictures = false;
        await Task.Delay(400);
        Capture(popout.Window!, Path.Combine(dir, "9-player-plain.png"));
        m.ShowPictures = true;

        // the slim bar
        popout.SetLookCommand.Execute("bar");
        await Task.Delay(900);
        Capture1516(popout.Window!, Path.Combine(dir, "10-bar.png"));
        m.ShowPictures = false;
        await Task.Delay(300);
        Capture1516(popout.Window!, Path.Combine(dir, "11-bar-plain.png"));
        m.ShowPictures = true;

        // the pocket player
        popout.SetLookCommand.Execute("pocket");
        await Task.Delay(900);
        var w = (MusicPocketWindow)popout.Window!;
        Capture1516(w, Path.Combine(dir, "12-pocket.png"));
        m.ShowPictures = false;
        await Task.Delay(300);
        Capture1516(w, Path.Combine(dir, "13-pocket-plain.png"));
        m.ShowPictures = true;
        w.Pocket.Menu();
        await Task.Delay(200);
        Capture1516(w, Path.Combine(dir, "14-pocket-menu.png"));
        w.Pocket.Run(w.Pocket.Page.Items.First(i => i.Text == "All songs"));
        await Until(() => w.Pocket.Page.Items.Count > 5, 30);
        w.Pocket.MoveBy(4);
        await Task.Delay(300);
        Capture1516(w, Path.Combine(dir, "15-pocket-songs.png"));
        w.Pocket.Menu();
        w.Pocket.Run(w.Pocket.Page.Items.First(i => i.Text == "Queue"));
        await Task.Delay(300);
        Capture1516(w, Path.Combine(dir, "16-pocket-queue.png"));
        w.Pocket.Menu();
        w.Pocket.Run(w.Pocket.Page.Items.First(i => i.Text == "Settings"));
        await Task.Delay(300);
        foreach (var c in PocketColor.All)
        {
            settings.MusicPocketColor = c.Key;
            await Task.Delay(150);
            Capture1516(w, Path.Combine(dir, $"17-pocket-{c.Key}.png"));
        }
        settings.MusicPocketColor = "theme";
        settings.MusicPocketSize = "S";
        await Task.Delay(300);
        Capture1516(w, Path.Combine(dir, "18-pocket-small.png"));
        settings.MusicPocketSize = "M";
        popout.AttachCommand.Execute(null);
        File.WriteAllText(Path.Combine(dir, "look.txt"), $"done; {lib.Drive.Name}");
    }
}
#endif
