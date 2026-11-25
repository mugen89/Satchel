using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>
/// A tab's own side panel (1.5.9): its filters, folders or list, at the left of the tab's content. It folds to a slim rail
/// — click the rail, the panel button at the left of the top bar, or press Ctrl+Q — and each tab remembers whether its
/// panel is folded. Used where a page had <c>&lt;Border Style="{StaticResource SidePanel}"&gt;</c>, as
/// <c>&lt;c:SidePane Key="Videos"&gt;</c> (the tab's key: the shell folds the open tab's panel). The look is the implicit
/// style in Themes/Panels.xaml.
/// </summary>
[TemplatePart(Name = "PART_Pane", Type = typeof(FrameworkElement))]
[TemplatePart(Name = "PART_Content", Type = typeof(FrameworkElement))]
[TemplatePart(Name = "PART_Unfold", Type = typeof(ButtonBase))]
public class SidePane : ContentControl
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.Register(nameof(Key), typeof(string), typeof(SidePane),
        new PropertyMetadata("", (d, _) => ((SidePane)d).OnKeyChanged()));
    /// <summary>The tab's key ("Videos", "Notes"…) — whose choice this panel follows.</summary>
    public string Key { get => (string)GetValue(KeyProperty); set => SetValue(KeyProperty, value); }

    public static readonly DependencyProperty PaneWidthProperty = DependencyProperty.Register(nameof(PaneWidth), typeof(double), typeof(SidePane),
        new PropertyMetadata(236.0));
    /// <summary>The width while unfolded (the style binds the usual side-panel width; a page can set its own).</summary>
    public double PaneWidth { get => (double)GetValue(PaneWidthProperty); set => SetValue(PaneWidthProperty, value); }

    private static readonly DependencyPropertyKey IsFoldedPropertyKey = DependencyProperty.RegisterReadOnly(nameof(IsFolded), typeof(bool), typeof(SidePane),
        new PropertyMetadata(false, (d, e) => ((SidePane)d).OnFoldedChanged((bool)e.NewValue)));
    public static readonly DependencyProperty IsFoldedProperty = IsFoldedPropertyKey.DependencyProperty;
    /// <summary>Folded to the rail (the tab's choice, kept in settings).</summary>
    public bool IsFolded => (bool)GetValue(IsFoldedProperty);

    private SidePaneService? _service;
    private FrameworkElement? _content;
    private ButtonBase? _unfold;
    /// <summary>Counted as on screen (for the tab in <see cref="_reportedKey"/>).</summary>
    private bool _reported;
    private string _reportedKey = "";

    public SidePane()
    {
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        IsVisibleChanged += (_, _) => Report();
    }

    private static SidePaneService? Service => App.Services?.GetService<SidePaneService>();

    public override void OnApplyTemplate()
    {
        if (_unfold != null) _unfold.Click -= OnUnfoldClick;
        base.OnApplyTemplate();
        _content = GetTemplateChild("PART_Content") as FrameworkElement;
        _unfold = GetTemplateChild("PART_Unfold") as ButtonBase;
        if (_unfold != null)
        {
            _unfold.Click += OnUnfoldClick;
            _unfold.ToolTipOpening += (_, _) => _unfold.ToolTip = Tip("Show the side panel");
            _unfold.ToolTip = Tip("Show the side panel");
        }
    }

    /// <summary>"Show the side panel (Ctrl+Q)" — with the keys you gave it.</summary>
    public static string Tip(string what) =>
        App.Services?.GetService<KeyBindingService>()?.Text(KeyBindingService.SidePaneAction) is { } keys ? $"{what} ({keys})" : what;

    private void OnUnfoldClick(object sender, RoutedEventArgs e) => (_service ?? Service)?.SetFolded(Key, false);

    /// <summary>Fold or unfold this panel (tests; the shell folds the open tab's own through the service).</summary>
    public void SetFolded(bool folded) => (_service ?? Service)?.SetFolded(Key, folded);

    private void Attach()
    {
        if (_service == null && Service is { } service)
        {
            _service = service;
            _service.Changed += Sync;
        }
        Sync();
        Report();
    }

    private void Detach()
    {
        if (_service != null) _service.Changed -= Sync;
        Report();
        _service = null;
    }

    private void OnKeyChanged()
    {
        Sync();
        Report();
    }

    /// <summary>Reads the tab's choice (before the first layout too, so a folded panel never flashes open).</summary>
    private void Sync() => SetValue(IsFoldedPropertyKey, (_service ?? Service)?.IsFolded(Key) == true);

    /// <summary>Tells the service whether this tab has a panel on screen (the top bar's button and Ctrl+Q need one).</summary>
    private void Report()
    {
        bool shown = IsLoaded && IsVisible && Key.Length > 0;
        if (shown == _reported && (!shown || _reportedKey == Key)) return;
        var service = _service ?? Service;
        if (_reported) service?.Report(_reportedKey, false);
        _reported = shown;
        _reportedKey = shown ? Key : "";
        if (shown) service?.Report(Key, true);
    }

    private void OnFoldedChanged(bool folded)
    {
        // the keyboard focus doesn't stay in a panel that just folded away
        if (folded && IsKeyboardFocusWithin && _unfold != null) Dispatcher.BeginInvoke(() => _unfold.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        if (!IsLoaded || !Anim.Enabled) return;
        // unfolding: the panel's content slides in from the left; folding: the rail fades in
        if (!folded && _content != null)
        {
            var tt = Anim.EnsureTranslate(_content);
            _content.BeginAnimation(OpacityProperty, Anim.To(1, 200, Anim.EaseOut, 0));
            tt.BeginAnimation(TranslateTransform.XProperty, Anim.To(0, 260, Anim.EaseOutQuint, -16));
        }
        else if (folded && _unfold != null) _unfold.BeginAnimation(OpacityProperty, Anim.To(1, 220, Anim.EaseOut, 0));
    }
}
