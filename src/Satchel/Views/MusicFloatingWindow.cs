using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.Views;

/// <summary>
/// The detached music player's small looks (1.5.16): a window without a title bar, as large as what's in it. Dragged by
/// anywhere that isn't a button; the mouse wheel is the volume; a right click has the other looks and the rest.
/// </summary>
public abstract class MusicFloatingWindow : Window, IMusicWindow
{
    private string _look = "";
    private bool _placed;

    protected MusicWindowService Service { get; private set; } = null!;

    /// <summary>How large it is besides the interface size.</summary>
    protected virtual double Zoom => 1;

    /// <summary>The room round it for its shadow: that may hang over the screen's edge.</summary>
    protected virtual Thickness ShadowRoom => default;

    private Thickness Outside
    {
        get
        {
            double s = Service.UiScale * Zoom;
            var r = ShadowRoom;
            return new Thickness(r.Left * s, r.Top * s, r.Right * s, r.Bottom * s);
        }
    }

    private void KeepOnScreen() => WindowFit.EnsureOnScreen(this, overTaskbar: true, outside: Outside);

    /// <summary>To be called once its content is there.</summary>
    protected void Start(MusicWindowService service, string look)
    {
        Service = service;
        _look = look;
        DataContext = service;
        ApplyOnTop(service.OnTop);
        ApplyScale();
        service.Settings.Changed += OnSettingChanged;
        Closed += (_, _) => service.Settings.Changed -= OnSettingChanged;
        Closing += (_, _) => SavePlacement();
        SourceInitialized += OnSourceInitialized;
        PreviewKeyDown += (_, e) => { if (OnKey(e)) e.Handled = true; };
        MouseLeftButtonDown += OnPressed;
        MouseWheel += (_, e) =>
        {
            OnWheelTurned(e.Delta > 0 ? 1 : -1);
            e.Handled = true;
        };
        MouseRightButtonUp += (_, e) =>
        {
            OpenMenu(this, PlacementMode.MousePoint);
            e.Handled = true;
        };
    }

    public void ApplyOnTop(bool onTop)
    {
        Topmost = onTop;
        // Not on top, it can end up behind other windows: then it gets a taskbar button to find it again.
        ShowInTaskbar = !onTop;
    }

    protected virtual void OnSettingChanged(string name)
    {
        if (name == nameof(AppSettings.UiScale)) ApplyScale();
    }

    /// <summary>The window follows Satchel's interface size.</summary>
    protected void ApplyScale()
    {
        double scale = Service.UiScale * Zoom;
        if (Content is FrameworkElement root) root.LayoutTransform = new ScaleTransform(scale, scale);
        if (_placed) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, KeepOnScreen);
    }

    // ----- its place -----

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (Service.PlacementOf(_look) is { } at && Service.OpensOver == null)
        {
            Left = at.Left;
            Top = at.Top;
        }
        // its size is only known once it's laid out
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            UpdateLayout();
            if (Service.OpensOver is { } old) WindowFit.PlaceOver(this, old, Outside);
            else if (Service.PlacementOf(_look) is { } p)
            {
                Left = p.Left;
                Top = p.Top;
                KeepOnScreen();
            }
            else
            {
                // First time: the bottom-right corner of the screen Satchel is on.
                var main = MusicWindowService.MainWindow;
                WindowFit.PlaceInCorner(this, main == null ? IntPtr.Zero : new WindowInteropHelper(main).Handle);
            }
            _placed = true;
        });
    }

    public void SavePlacement()
    {
        if (_placed && IsLoaded) Service.SavePlacement(_look, new WindowPlacement { Left = Left, Top = Top, Width = ActualWidth, Height = ActualHeight });
    }

    // ----- the mouse -----

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);

    /// <summary>The left button is really down (its side swapped or not): Windows' own moving waits for it to come up.</summary>
    private static bool IsLeftDown() => GetAsyncKeyState(GetSystemMetrics(23) != 0 ? 0x02 : 0x01) < 0;

    private void OnPressed(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            if (OnDoubleClicked()) e.Handled = true;
            return;
        }
        if (!IsLeftDown()) return;
        try { DragMove(); }
        catch (InvalidOperationException) { return; } // let go meanwhile
        if (IsLoaded) KeepOnScreen();
        SavePlacement();
    }

    /// <summary>A double click on it.</summary>
    protected virtual bool OnDoubleClicked() => false;

    /// <summary>The mouse wheel over it: up (1) or down (-1).</summary>
    protected virtual void OnWheelTurned(int way) => Service.Player.ChangeVolume(way * 5);

    /// <summary>A key; true when it was used.</summary>
    protected virtual bool OnKey(KeyEventArgs e) => MusicKeys.Handle(Service, e);

    // ----- its menu -----

    /// <summary>Looks, switches and the way back; a window adds its own in the middle.</summary>
    protected ContextMenu OpenMenu(UIElement at, PlacementMode placement)
    {
        var menu = new ContextMenu { PlacementTarget = at, Placement = placement };
        foreach (var look in MusicWindowService.Looks)
            menu.Items.Add(new MenuItem { Header = look.Label, Icon = MusicWindowService.LookGlyph(look.Value), IsChecked = look.Value == Service.Look, Command = Service.SetLookCommand, CommandParameter = look.Value });
        menu.Items.Add(new Separator());
        AddItems(menu);
        menu.Items.Add(Item("Pictures", "\uEB9F", () => Service.Player.ShowPictures = !Service.Player.ShowPictures, Service.Player.ShowPictures));
        menu.Items.Add(Item("Stay on top", Glyphs.Pin, () => Service.OnTop = !Service.OnTop, Service.OnTop));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Open Music in Satchel", Glyphs.Music, () => Service.OpenMusicCommand.Execute(null)));
        menu.Items.Add(Item("Back into Satchel's top bar", "\uEE47", () => Service.Attach()));
        menu.Items.Add(Item("Stop the music", "\uE71A", () => Service.Player.StopCommand.Execute(null)));
        menu.IsOpen = true;
        return menu;
    }

    protected virtual void AddItems(ContextMenu menu) { }

    protected static MenuItem Item(string header, string glyph, Action run, bool isChecked = false)
    {
        var item = new MenuItem { Header = header, Icon = glyph, IsChecked = isChecked };
        item.Click += (_, _) => run();
        return item;
    }
}
