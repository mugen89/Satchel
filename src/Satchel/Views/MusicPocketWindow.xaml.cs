using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel.Views;

/// <summary>
/// The detached music player as a pocket player (1.5.16): a screen with menus and a click wheel. Turning the wheel is the
/// volume while the song shows, and moves through the menus otherwise; its colour and size are yours.
/// </summary>
public partial class MusicPocketWindow : MusicFloatingWindow
{
    private readonly MusicPocketViewModel _pocket;

    public MusicPocketWindow(MusicWindowService service)
    {
        InitializeComponent();
        _pocket = new MusicPocketViewModel(service);
        Start(service, MusicWindowService.PocketLook);
        Screen.DataContext = _pocket;
        ApplyColor();
        Wheel.Turned += _pocket.Turn;
        Wheel.Held += way => Service.Player.Skip(way * 5);
        Wheel.Pressed += OnPressed;
        Body.MouseEnter += (_, _) => ShowCorners(true);
        Body.MouseLeave += (_, _) => ShowCorners(false);
        Closed += (_, _) => _pocket.Dispose();
    }

    /// <summary>The screen (tests).</summary>
    public MusicPocketViewModel Pocket => _pocket;

    protected override Thickness ShadowRoom => Body.Margin;

    protected override double Zoom => Service.Settings.Current.MusicPocketSize switch { "S" => 0.84, "L" => 1.22, _ => 1 };

    private void OnPressed(ClickWheel.Part part)
    {
        switch (part)
        {
            case ClickWheel.Part.Menu: _pocket.Menu(); break;
            case ClickWheel.Part.Middle: _pocket.Select(); break;
            case ClickWheel.Part.Play: Service.Player.PlayPause(); break;
            case ClickWheel.Part.Next: Service.Player.Next(); break;
            case ClickWheel.Part.Previous: Service.Player.Previous(); break;
        }
    }

    /// <summary>A click on a line of a menu.</summary>
    private void OnLine(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PocketItem item }) _pocket.Run(item);
        e.Handled = true;
    }

    protected override void OnWheelTurned(int way)
    {
        if (_pocket.IsMenu) _pocket.MoveBy(-way);
        else base.OnWheelTurned(way);
    }

    protected override bool OnKey(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None && Keyboard.FocusedElement is not (MenuItem or System.Windows.Controls.ContextMenu))
        {
            switch (e.Key)
            {
                case Key.Up when _pocket.IsMenu: _pocket.MoveBy(-1); return true;
                case Key.Down when _pocket.IsMenu: _pocket.MoveBy(1); return true;
                case Key.PageUp when _pocket.IsMenu: _pocket.MoveBy(-MusicPocketViewModel.Lines); return true;
                case Key.PageDown when _pocket.IsMenu: _pocket.MoveBy(MusicPocketViewModel.Lines); return true;
                case Key.Enter: _pocket.Select(); return true;
                case Key.Escape or Key.Back: _pocket.Menu(); return true;
            }
        }
        return base.OnKey(e);
    }

    // ----- its looks -----

    protected override void OnSettingChanged(string name)
    {
        base.OnSettingChanged(name);
        if (name == nameof(AppSettings.MusicPocketColor)) ApplyColor();
        // (once the theme has been put on)
        if (name is nameof(AppSettings.Theme) or nameof(AppSettings.Accent)) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, ApplyColor);
        if (name == nameof(AppSettings.MusicPocketSize)) ApplyScale();
    }

    private void ApplyColor()
    {
        var c = PocketColor.Of(Service.Settings.Current.MusicPocketColor);
        if (c.BodyTop.Length == 0)
        {
            Body.SetResourceReference(Border.BackgroundProperty, "ElevatedBrush");
            Body.SetResourceReference(Border.BorderBrushProperty, "StrokeStrongBrush");
            // what stands out from the body: darker in light themes, lighter in dark ones
            Wheel.SetResourceReference(ClickWheel.RingProperty, ThemeState.Instance.IsDark ? "SegmentBrush" : "SurfaceHoverBrush");
            Wheel.SetResourceReference(ClickWheel.RingEdgeProperty, "StrokeBrush");
            Wheel.SetResourceReference(ClickWheel.LabelProperty, "TextMutedBrush");
            Wheel.SetResourceReference(ClickWheel.MiddleProperty, "ElevatedBrush");
            Wheel.SetResourceReference(ClickWheel.MiddleEdgeProperty, "StrokeBrush");
            Wheel.SetResourceReference(ClickWheel.GlowProperty, "PressedOverlayBrush");
            foreach (var b in new[] { MenuButton, AttachButton }) b.ClearValue(ForegroundProperty);
            return;
        }
        static Brush Paint(string hex) => ColorUtil.Brush(hex);
        var body = new LinearGradientBrush(((SolidColorBrush)Paint(c.BodyTop)).Color, ((SolidColorBrush)Paint(c.BodyBottom)).Color, 90);
        body.Freeze();
        Body.Background = body;
        Body.BorderBrush = Paint(c.Edge);
        Wheel.Ring = Paint(c.Ring);
        Wheel.RingEdge = Paint(c.RingEdge);
        Wheel.Label = Paint(c.Label);
        Wheel.Middle = Paint(c.Middle);
        Wheel.MiddleEdge = Paint(c.MiddleEdge);
        Wheel.Glow = Paint("#22000000");
        // the corner buttons are on the body: what's read on it
        var ink = ColorUtil.OnColor(((SolidColorBrush)Paint(c.BodyBottom)).Color);
        foreach (var b in new[] { MenuButton, AttachButton }) b.Foreground = new SolidColorBrush(ink);
    }

    private void ShowCorners(bool on)
    {
        foreach (var b in new[] { MenuButton, AttachButton })
            b.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 0.85 : 0, Anim.Ms(140)));
    }

    private void OnMenu(object sender, RoutedEventArgs e) => OpenMenu(MenuButton, PlacementMode.Bottom);
    private void OnAttach(object sender, RoutedEventArgs e) => Service.Attach();

    protected override void AddItems(ContextMenu menu)
    {
        var s = Service.Settings.Current;
        var colors = new MenuItem { Header = "Colour", Icon = "\uE790" };
        foreach (var c in PocketColor.All) colors.Items.Add(Item(c.Name, "", () => s.MusicPocketColor = c.Key, c.Key == PocketColor.Of(s.MusicPocketColor).Key));
        var sizes = new MenuItem { Header = "Size", Icon = "\uE740" };
        foreach (var (key, name) in new[] { ("S", "Small"), ("M", "Medium"), ("L", "Large") }) sizes.Items.Add(Item(name, "", () => s.MusicPocketSize = key, key == s.MusicPocketSize));
        menu.Items.Add(colors);
        menu.Items.Add(sizes);
        menu.Items.Add(new Separator());
    }
}
