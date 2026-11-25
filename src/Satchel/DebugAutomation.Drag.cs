#if DEBUG
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// Mouse input fed straight into WPF's input manager, inside this process: a real press, moves and a release go through
/// hit testing, capture and routing exactly like the hardware's, but the system cursor and other windows are never touched.
/// </summary>
internal static class SimMouse
{
    private static readonly Assembly Core = typeof(InputManager).Assembly;
    private static readonly Type ReportType = Core.GetType("System.Windows.Input.RawMouseInputReport", true)!;
    private static readonly Type ActionsType = Core.GetType("System.Windows.Input.RawMouseActions", true)!;
    private static readonly Type ArgsType = Core.GetType("System.Windows.Input.InputReportEventArgs", true)!;
    private static readonly RoutedEvent PreviewInputReport =
        (RoutedEvent)typeof(InputManager).GetField("PreviewInputReportEvent", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    // RawMouseActions, by name (the enum is internal)
    private static int Flag(string name) => Convert.ToInt32(Enum.Parse(ActionsType, name));
    private static readonly int Activate = Flag("Activate"), AbsoluteMove = Flag("AbsoluteMove"), Button1Press = Flag("Button1Press"),
        Button1Release = Flag("Button1Release"), Button2Press = Flag("Button2Press"), Button2Release = Flag("Button2Release"), Button3Press = Flag("Button3Press"), Button3Release = Flag("Button3Release"), CancelCapture = Flag("CancelCapture");

    [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);

    /// <summary>WPF asks the thread's key state whether the left button is down; this thread's table only.</summary>
    private static void LeftButton(bool down) => Key(0x01, down);

    /// <summary>A key (or mouse button) held down in this thread's key table only — Ctrl is 0x11 (with 0xA2 for the left one).</summary>
    public static void Key(int vk, bool down)
    {
        var keys = new byte[256];
        GetKeyboardState(keys);
        keys[vk] = (byte)(down ? 0x80 : 0);
        SetKeyboardState(keys);
    }

    /// <summary>Ctrl held (or let go) for the clicks that follow.</summary>
    public static void Ctrl(bool down)
    {
        Key(0x11, down);
        Key(0xA2, down);
    }

    private static void Report(Window window, Point dip, int actions)
    {
        var source = PresentationSource.FromVisual(window) ?? throw new InvalidOperationException("no presentation source");
        var px = source.CompositionTarget!.TransformToDevice.Transform(dip);
        var report = Activator.CreateInstance(ReportType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
            [InputMode.Foreground, Environment.TickCount, source, Enum.ToObject(ActionsType, actions), (int)Math.Round(px.X), (int)Math.Round(px.Y), 0, IntPtr.Zero], null)!;
        var args = (InputEventArgs)Activator.CreateInstance(ArgsType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, [null, report], null)!;
        args.RoutedEvent = PreviewInputReport;
        InputManager.Current.ProcessInput(args);
    }

    public static void MoveTo(Window window, Point dip) => Report(window, dip, Activate | AbsoluteMove);

    /// <summary>
    /// Windows refuses SetCapture on a desktop that doesn't have the input, so WPF's mouse provider is told to skip it
    /// (as it does in the DWM process); WPF still routes everything to the capturing element.
    /// </summary>
    public static string Prepare(Window window)
    {
        try
        {
            var source = PresentationSource.FromVisual(window)!;
            var provider = typeof(PresentationSource).GetMethod("GetInputProvider", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(source, [typeof(MouseDevice)]);
            var field = provider?.GetType().GetField("_isDwmProcess", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return $"no _isDwmProcess on {provider?.GetType().Name ?? "null"}";
            field.SetValue(provider, true);
            return "capture: WPF only";
        }
        catch (Exception ex)
        {
            return "prepare failed: " + ex.Message;
        }
    }

    /// <summary>Press at one point, glide to another (it may move while the drag runs), release.</summary>
    public static async Task DragAsync(Window window, Func<Point> from, Func<Point> to, int steps = 26, int stepMs = 22, int holdMs = 250, Func<Task>? beforeRelease = null,
        bool middle = false)
    {
        int press = middle ? Button3Press : Button1Press, release = middle ? Button3Release : Button1Release, vk = middle ? 0x04 : 0x01;
        var a = from();
        Report(window, a, Activate | AbsoluteMove);
        await Task.Delay(60);
        Key(vk, true);
        Report(window, a, press);
        await Task.Delay(80);
        for (int i = 1; i <= steps; i++)
        {
            var b = to();
            double t = (double)i / steps;
            Report(window, new Point(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t), AbsoluteMove);
            await Task.Delay(stepMs);
        }
        // Rest on the target: lists settle, then a last move where it is now.
        await Task.Delay(holdMs);
        Report(window, to(), AbsoluteMove);
        await Task.Delay(60);
        if (beforeRelease != null) await beforeRelease();
        Report(window, to(), release);
        Key(vk, false);
        await Task.Delay(60);
        // Windows would answer the app's ReleaseCapture with WM_CAPTURECHANGED; WPF only lets go of the element then.
        if (Mouse.Captured != null) Report(window, to(), CancelCapture);
        await Task.Delay(80);
    }

    /// <summary>A click (left, or right) at a point of the window (1.5.15).</summary>
    public static async Task ClickAsync(Window window, Point at, bool right = false)
    {
        int vk = right ? 0x02 : 0x01;
        Report(window, at, Activate | AbsoluteMove);
        await Task.Delay(40);
        Key(vk, true);
        Report(window, at, right ? Button2Press : Button1Press);
        await Task.Delay(50);
        // (the menu opens only when the button is up as the release is read, as with a real one)
        if (right) Key(vk, false);
        Report(window, at, right ? Button2Release : Button1Release);
        Key(vk, false);
        await Task.Delay(40);
        if (Mouse.Captured != null && !right) Report(window, at, CancelCapture);
        await Task.Delay(60);
    }

    /// <summary>Press at the first point, along the rest, and let go at the last (1.5.16); it may rest before it moves, and before it lets go.</summary>
    public static async Task PathAsync(Window window, IReadOnlyList<Point> path, int stepMs = 18, int holdMs = 0, Action? beforeRelease = null)
    {
        Report(window, path[0], Activate | AbsoluteMove);
        await Task.Delay(40);
        Key(0x01, true);
        Report(window, path[0], Button1Press);
        await Task.Delay(50 + holdMs);
        foreach (var p in path.Skip(1))
        {
            Report(window, p, AbsoluteMove);
            await Task.Delay(stepMs);
        }
        beforeRelease?.Invoke();
        Report(window, path[^1], Button1Release);
        Key(0x01, false);
        await Task.Delay(40);
        if (Mouse.Captured != null) Report(window, path[^1], CancelCapture);
        await Task.Delay(60);
    }

    public static Point Center(Window window, FrameworkElement e) => e.TranslatePoint(new Point(e.ActualWidth / 2, e.ActualHeight / 2), window);
    public static Point At(Window window, FrameworkElement e, double x, double y) => e.TranslatePoint(new Point(x, y), window);
}

internal static partial class DebugAutomation
{
    // ----- dragging channels between groups in the Videos side panel, with real (simulated) mouse input -----

    private static async Task ChannelDragTestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new System.Text.StringBuilder();
        var store = App.Services.GetRequiredService<Data.DataStore>();
        var settings = App.Services.GetRequiredService<SettingsService>();
        settings.Current.OnlineFeatures = false;
        var shell = vm.Shell!;
        var trace = new System.Text.StringBuilder();
        Behaviors.DnD.Trace = m => { if (!m.StartsWith("move")) trace.AppendLine("    dnd: " + m); };

        // --- seed: four groups (two empty) and five channels ---
        var learning = new VideoGroup { Name = "Learning", Color = "teal", SortOrder = 0 };
        var music = new VideoGroup { Name = "Music", Color = "rose", SortOrder = 1 };
        var empty1 = new VideoGroup { Name = "Empty one", Color = "amber", SortOrder = 2 };
        var empty2 = new VideoGroup { Name = "Empty two", Color = "sky", SortOrder = 3 };
        await store.AddRangeAsync(new[] { learning, music, empty1, empty2 });
        var channels = new[]
        {
            new VideoChannel { YoutubeId = "UCdrag00000000000000000001", Title = "Study Lab", Color = "teal", GroupId = learning.Id, SortOrder = 0 },
            new VideoChannel { YoutubeId = "UCdrag00000000000000000002", Title = "Math Hub", Color = "green", GroupId = learning.Id, SortOrder = 1 },
            new VideoChannel { YoutubeId = "UCdrag00000000000000000003", Title = "Physics Den", Color = "sky", GroupId = learning.Id, SortOrder = 2 },
            new VideoChannel { YoutubeId = "UCdrag00000000000000000004", Title = "Music Room", Color = "rose", GroupId = music.Id, SortOrder = 3 },
            new VideoChannel { YoutubeId = "UCdrag00000000000000000005", Title = "Random Vlog", Color = "orange", SortOrder = 4 },
        };
        await store.AddRangeAsync(channels);

        window.WindowState = WindowState.Normal;
        window.Width = 1400;
        window.Height = 900;
        shell.NavigateTo("Videos");
        await Task.Delay(1800);
        var videos = shell.GetPage<VideosViewModel>("Videos")!;
        await shell.ReloadPagesAsync(all: false);
        await Task.Delay(1500);
        videos = shell.GetPage<VideosViewModel>("Videos")!;
        log.AppendLine("side panel: " + string.Join(" | ", videos.ChannelGroups.Select(g => $"{g.Title}: {string.Join(", ", g.Channels.Select(c => c.Title))}")));
        log.AppendLine("mouse: " + SimMouse.Prepare(window));

        FrameworkElement? RowOf(string channel) => FindVisuals<ContentPresenter>(window)
            .FirstOrDefault(cp => cp.IsVisible && cp.Content is VideoChannel c && c.Title == channel && ItemsControl.ItemsControlFromItemContainer(cp) != null);
        FrameworkElement? HeaderOf(string group) => FindVisuals<Grid>(window)
            .FirstOrDefault(g => g.Name == "header" && g.IsVisible && g.DataContext is ChannelGroupView v && v.Title == group);
        FrameworkElement? HintOf(string group) => FindVisuals<TextBlock>(window)
            .FirstOrDefault(t => t.Name == "hint" && t.IsVisible && t.DataContext is ChannelGroupView v && v.Title == group);
        ItemsControl? ListOf(string group) => FindVisuals<ItemsControl>(window)
            .FirstOrDefault(ic => ic.IsVisible && Behaviors.DnD.GetIsReorderable(ic) && Behaviors.DnD.GetListTag(ic) is ChannelGroupView g && g.Title == group);

        async Task<int?> SavedGroup(string channel) => (await store.ListAsync<VideoChannel>()).First(c => c.Title == channel).GroupId;
        string Panel() => string.Join(" | ", shell.GetPage<VideosViewModel>("Videos")!.ChannelGroups.Select(g => $"{g.Title}: {string.Join(", ", g.Channels.Select(c => c.Title))}"));

        async Task Drag(string what, string channel, Func<FrameworkElement?> target, Func<FrameworkElement, Point> where, int? expectGroup, string shot, string? landsIn = null)
        {
            trace.Clear();
            var row = RowOf(channel);
            var t = target();
            if (row == null || t == null) { Check(log, false, $"{what}: row {(row == null ? "missing" : "ok")}, target {(t == null ? "missing" : "ok")}"); return; }
            await SimMouse.DragAsync(window, () => SimMouse.At(window, row, 60, row.ActualHeight / 2), () => where(target() ?? t), beforeRelease: async () =>
            {
                if (landsIn == null) return;
                // Mid-drag: the group it will land in is lit.
                var list = ListOf(landsIn);
                Check(log, list != null && Behaviors.DnD.GetIsDragOver(list), $"{what}: while held, “{landsIn}” is marked as where it lands");
                await Task.Delay(1);
                Capture(window, Path.Combine(dir, "held-" + shot));
            });
            await Task.Delay(600);
            var saved = await SavedGroup(channel);
            Check(log, saved == expectGroup, $"{what}: saved group {saved?.ToString() ?? "none"} (expected {expectGroup?.ToString() ?? "none"}) — {Panel()}");
            log.Append(trace);
            Capture(window, Path.Combine(dir, shot));
        }

        log.AppendLine($"== groups: Learning={learning.Id}, Music={music.Id}, Empty one={empty1.Id}, Empty two={empty2.Id} ==");

        // 1) Onto a channel row of another group.
        await Drag("Math Hub → onto Music Room's row", "Math Hub", () => RowOf("Music Room"), e => SimMouse.At(window, e, 80, e.ActualHeight * 0.75), music.Id, "drag-1-row.png", landsIn: "Music");
        // 2) Onto another group's header.
        await Drag("Study Lab → onto the Empty one header", "Study Lab", () => HeaderOf("Empty one"), e => SimMouse.Center(window, e), empty1.Id, "drag-2-header.png");
        // 3) Onto the "Drag channels here" line of an empty group.
        await Drag("Random Vlog → onto Empty two's “Drag channels here”", "Random Vlog", () => HintOf("Empty two") ?? RowOf("Random Vlog"), e => SimMouse.Center(window, e), empty2.Id, "drag-3-hint.png", landsIn: "Empty two");
        Check(log, HintOf("Other channels") != null, "“Other channels” is empty now and says “Drop here for no group”");
        // 4) Onto the empty "Other channels" list's line (out of every group).
        await Drag("Music Room → onto “Drop here for no group”", "Music Room", () => HintOf("Other channels") ?? RowOf("Random Vlog"), e => SimMouse.Center(window, e), null, "drag-4-others.png", landsIn: "Other channels");
        // 4b) Onto the "Other channels" header.
        await Drag("Random Vlog → onto the Other channels header", "Random Vlog", () => HeaderOf("Other channels"), e => SimMouse.Center(window, e), null, "drag-4b-others-header.png");
        // 5) Below the last channel of a group (the empty space under the list).
        await Drag("Physics Den → just under Math Hub (bottom edge of Music)", "Physics Den", () => RowOf("Math Hub"), e => SimMouse.At(window, e, 80, e.ActualHeight + 3), music.Id, "drag-5-below.png");
        // 6) Within a group: reorder.
        var before = string.Join(",", shell.GetPage<VideosViewModel>("Videos")!.ChannelGroups.First(g => g.Group?.Id == music.Id).Channels.Select(c => c.Title));
        await Drag("Physics Den ↑ above Math Hub (same group)", "Physics Den", () => RowOf("Math Hub"), e => SimMouse.At(window, e, 80, 3), music.Id, "drag-6-reorder.png");
        var after = string.Join(",", shell.GetPage<VideosViewModel>("Videos")!.ChannelGroups.First(g => g.Group?.Id == music.Id).Channels.Select(c => c.Title));
        Check(log, after != before && after.StartsWith("Physics Den"), $"order in Music: {before} → {after}");
        // 7) Onto a folded group's header.
        var vmNow = shell.GetPage<VideosViewModel>("Videos")!;
        vmNow.ToggleGroupCollapsedCommand.Execute(vmNow.ChannelGroups.First(g => g.Group?.Id == learning.Id));
        await Task.Delay(500);
        await Drag("Music Room → onto the folded Learning header", "Music Room", () => HeaderOf("Learning"), e => SimMouse.Center(window, e), learning.Id, "drag-7-folded.png");

        log.AppendLine($"== {(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED")} ==");
        Behaviors.DnD.Trace = null;
        File.WriteAllText(Path.Combine(dir, "channel-drag.txt"), log.ToString());
    }
}
#endif
