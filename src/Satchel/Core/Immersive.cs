using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Core;

/// <summary>
/// Full-screen video: the main window covers its whole monitor (taskbar included) and the shell hides the sidebar and the
/// top bar. Set by the Videos page; the window and the shell follow.
/// </summary>
public static class Immersive
{
    public static bool IsOn { get; private set; }

    public static event Action? Changed;

    public static void Set(bool on)
    {
        if (IsOn == on) return;
        IsOn = on;
        Changed?.Invoke();
    }
}

/// <summary>
/// The width of the app's content (after the interface size), for layouts that adapt to the window: side panels get
/// narrower on small windows and a little wider on big monitors. Bind with <c>{Binding X, Source={x:Static core:LayoutState.Current}}</c>.
/// </summary>
public sealed partial class LayoutState : ObservableObject
{
    /// <summary>The main window's.</summary>
    public static LayoutState Current { get; } = new();

    /// <summary>
    /// 2.0.0: each window lays out for its own width. The main window's is <see cref="Current"/> (the default); a tab's own window
    /// sets its own on itself, and everything in it inherits that. Bind with
    /// <c>{Binding (core:LayoutState.Of).X, RelativeSource={RelativeSource Self}}</c>; in code, <see cref="GetOf"/> once it's loaded.
    /// </summary>
    public static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached("Of", typeof(LayoutState), typeof(LayoutState),
        new FrameworkPropertyMetadata(Current, FrameworkPropertyMetadataOptions.Inherits));

    public static LayoutState GetOf(DependencyObject d) => (LayoutState)d.GetValue(OfProperty);

    public static void SetOf(DependencyObject d, LayoutState value) => d.SetValue(OfProperty, value);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCompact), nameof(IsWide), nameof(SidePanelWidth), nameof(DetailPanelWidth), nameof(PageMargin))]
    private double _width = 1320;

    /// <summary>A small window or a laptop at a high scale (under 1100 px of content).</summary>
    public bool IsCompact => Width < 1100;

    /// <summary>A big monitor (1700 px of content or more).</summary>
    public bool IsWide => Width >= 1700;

    /// <summary>Filter panels on the left of a page (notebooks, lists, channels…).</summary>
    public double SidePanelWidth => Width < 1000 ? 200 : Width < 1100 ? 214 : Width >= 1900 ? 260 : 236;

    /// <summary>Editors and details on the right of a page.</summary>
    public double DetailPanelWidth => Width < 1100 ? 320 : Width >= 1900 ? 420 : 380;

    /// <summary>Space between the page content and the window edges.</summary>
    public Thickness PageMargin => IsCompact ? new Thickness(16, 0, 16, 0) : new Thickness(24, 0, 24, 0);

    public void Update(double width)
    {
        if (double.IsNaN(width) || width <= 0) return;
        // Small changes don't matter to any layout; skipping them keeps window resizing cheap.
        if (Math.Abs(width - Width) < 8) return;
        Width = Math.Round(width);
    }
}
