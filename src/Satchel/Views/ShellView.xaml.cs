using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.ViewModels;

namespace Satchel.Views;

public partial class ShellView : UserControl
{
    private const double ExpandedWidth = 232;
    private const double CollapsedWidth = 72;
    private ShellViewModel? _vm;

    /// <summary>2.0.0: under this, the page area is too narrow for two tabs side by side (only the side you're working in shows).</summary>
    internal const double TwoSidesMin = 720;

    /// <summary>The tab beside lays out for its own width (the left one's is the main window's, <see cref="LayoutState.Current"/>).</summary>
    private readonly LayoutState _sideLayout = new();

    /// <summary>What had the keyboard last on each side (F6 goes back to it).</summary>
    private readonly Dictionary<FrameworkElement, WeakReference<IInputElement>> _lastFocus = [];

    public ShellView()
    {
        InitializeComponent();
        // 2.0.0: the bell's list opens below the bell, right edges together (the bell is at the window's right)
        BellPanel.CustomPopupPlacementCallback = (popup, target, _) =>
            [new CustomPopupPlacement(new Point(target.Width - popup.Width + 8, target.Height), PopupPrimaryAxis.Horizontal)];
        // the mouse wheel over the music pill is the volume
        MusicPill.PreviewMouseWheel += (_, e) =>
        {
            _vm?.Music.ChangeVolume(e.Delta > 0 ? 5 : -5);
            e.Handled = true;
        };
        DataContextChanged += (_, e) =>
        {
            if (_vm != null)
            {
                _vm.PropertyChanged -= OnVmChanged;
                _vm.SideFocusRequested -= OnSideFocus;
            }
            _vm = e.NewValue as ShellViewModel;
            if (_vm == null) return;
            _vm.PropertyChanged += OnVmChanged;
            _vm.SideFocusRequested += OnSideFocus;
            if (ActualWidth > 0) _vm.SetWidth(ActualWidth);
            ApplySidebar(animate: false);
            UpdateSqueeze();
            ApplyColumns();
        };
        // 2.0.0: two tabs side by side — what you click or type on is the side your keys go to
        LayoutState.SetOf(SidePane, _sideLayout);
        MainPane.PreviewMouseDown += (_, _) => _vm?.SetActiveSide(false);
        SidePane.PreviewMouseDown += (_, _) => _vm?.SetActiveSide(true);
        MainPane.IsKeyboardFocusWithinChanged += (_, e) => { if (e.NewValue is true) _vm?.SetActiveSide(false); };
        SidePane.IsKeyboardFocusWithinChanged += (_, e) => { if (e.NewValue is true) _vm?.SetActiveSide(true); };
        MainPane.GotKeyboardFocus += (_, e) => Remember(MainPane, e.NewFocus);
        SideContent.GotKeyboardFocus += (_, e) => Remember(SideContent, e.NewFocus);
        Panes.SizeChanged += (_, _) => UpdateSqueeze();
        MainPane.SizeChanged += (_, _) => UpdateLayouts();
        SidePane.SizeChanged += (_, _) => UpdateLayouts();
        // the divider: drag it, or double-click for half and half
        Divider.DragCompleted += (_, _) => SaveShare();
        Divider.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount != 2 || _vm == null) return;
            e.Handled = true;
            _vm.SetSideShare(0.5);
        };
        // a sidebar tab dragged over the page: where it can go
        Loaded += (_, _) =>
        {
            DnD.DragChanged -= OnDragChanged;
            DnD.DragChanged += OnDragChanged;
        };
        Unloaded += (_, _) => DnD.DragChanged -= OnDragChanged;
        Loaded += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => MoveIndicator(false));
        NavList.SizeChanged += (_, _) => MoveIndicator(false);
        // The shell's width is the window's width after the interface size: narrow windows get the compact sidebar and top bar.
        SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            UpdateLayouts();
            _vm?.SetWidth(ActualWidth);
        };
    }

    /// <summary>The music panel closes as it opens something else.</summary>
    private void OnMusicPanelAction(object sender, RoutedEventArgs e) => MusicPanel.IsOpen = false;

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ShellViewModel.IsSidebarCollapsed):
                ApplySidebar(animate: IsLoaded);
                break;
            case nameof(ShellViewModel.SelectedItem):
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => MoveIndicator(true));
                break;
            case nameof(ShellViewModel.IsSplit):
            case nameof(ShellViewModel.IsSideSqueezed):
            case nameof(ShellViewModel.IsImmersive):
            case nameof(ShellViewModel.IsSideActive):
            case nameof(ShellViewModel.SideShare):
                ApplyColumns();
                break;
        }
    }

    // ----- 2.0.0: two tabs side by side -----

    /// <summary>
    /// The page area: one tab; two side by side, the divider between them; or only the side you're working in, while the
    /// window is too narrow for two or a video is full screen.
    /// </summary>
    private void ApplyColumns()
    {
        if (_vm == null) return;
        bool split = _vm.IsSplit;
        bool oneSide = split && (_vm.IsSideSqueezed || _vm.IsImmersive);
        bool showMain = !oneSide || !_vm.IsSideActive;
        bool showSide = split && (!oneSide || _vm.IsSideActive);
        bool both = showMain && showSide;
        double share = _vm.SideShare;
        bool sideAppears = showSide && SidePane.Visibility != Visibility.Visible;
        MainColumn.MinWidth = both ? 300 : 0;
        SideColumn.MinWidth = both ? 300 : 0;
        MainColumn.Width = showMain ? new GridLength(both ? 1 - share : 1, GridUnitType.Star) : new GridLength(0);
        SideColumn.Width = showSide ? new GridLength(both ? share : 1, GridUnitType.Star) : new GridLength(0);
        DividerColumn.Width = new GridLength(both ? 7 : 0);
        MainPane.Visibility = showMain ? Visibility.Visible : Visibility.Collapsed;
        SidePane.Visibility = showSide ? Visibility.Visible : Visibility.Collapsed;
        Divider.Visibility = both ? Visibility.Visible : Visibility.Collapsed;
        if (sideAppears && Anim.Enabled) SidePane.BeginAnimation(OpacityProperty, Anim.To(1, 220, Anim.EaseOutQuint, 0));
        UpdateLayouts();
    }

    /// <summary>The window got narrower or wider: room for two tabs side by side, or not.</summary>
    private void UpdateSqueeze()
    {
        if (_vm == null || Panes.ActualWidth <= 0) return;
        _vm.IsSideSqueezed = Panes.ActualWidth < TwoSidesMin;
        UpdateLayouts();
    }

    /// <summary>Each side lays out for its own width — as if the sidebar were beside it, as for the whole window.</summary>
    private void UpdateLayouts()
    {
        if (ActualWidth <= 0) return;
        if (_vm is not { IsSplit: true })
        {
            LayoutState.Current.Update(ActualWidth);
            return;
        }
        double sidebar = Math.Max(0, ActualWidth - Panes.ActualWidth);
        LayoutState.Current.Update(MainPane.Visibility == Visibility.Visible && MainPane.ActualWidth > 0 ? MainPane.ActualWidth + sidebar : ActualWidth);
        _sideLayout.Update(SidePane.Visibility == Visibility.Visible && SidePane.ActualWidth > 0 ? SidePane.ActualWidth + sidebar : ActualWidth);
    }

    /// <summary>The divider was let go: the share of the tab beside is kept.</summary>
    private void SaveShare()
    {
        if (_vm == null) return;
        double main = MainColumn.ActualWidth, side = SideColumn.ActualWidth;
        if (main + side <= 0) return;
        _vm.SetSideShare(side / (main + side));
    }

    /// <summary>The keyboard goes to a side (F6, a tab opened beside, the picker): where you were there, else its first stop.</summary>
    private void OnSideFocus(bool beside) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_vm == null || !IsLoaded) return;
            if (beside && _vm.IsPicking)
            {
                PickerFilter.Focus();
                return;
            }
            FocusPane(beside ? SideContent : MainPane);
        });

    private void FocusPane(FrameworkElement pane)
    {
        if (!pane.IsVisible) return;
        if (_lastFocus.TryGetValue(pane, out var weak) && weak.TryGetTarget(out var last) && last is UIElement { IsVisible: true, IsEnabled: true } el
            && IsIn(el, pane) && el.Focus()) return;
        if (!pane.Focus()) return;
        // the first thing there that takes the keyboard (the side itself, if nothing does)
        if (pane.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)) && Keyboard.FocusedElement is DependencyObject now && IsIn(now, pane)) return;
        pane.Focus();
    }

    private void Remember(FrameworkElement pane, IInputElement? focus)
    {
        if (focus != null && !ReferenceEquals(focus, pane)) _lastFocus[pane] = new WeakReference<IInputElement>(focus);
    }

    private static bool IsIn(DependencyObject? d, DependencyObject pane)
    {
        for (int i = 0; d != null && i < 400; i++)
        {
            if (ReferenceEquals(d, pane)) return true;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return false;
    }

    /// <summary>A sidebar tab is being dragged: the page shows where it can go (here, or beside) until it's let go.</summary>
    private void OnDragChanged() => ShowDropZones(DnD.DraggingGroup == "navtab");

    private void ShowDropZones(bool dragging)
    {
        bool show = dragging && _vm is { IsImmersive: false } && IsVisible;
        if (show)
        {
            // the places line up with the sides (one tab: half and half)
            DropHereColumn.Width = _vm!.IsSplit && MainPane.IsVisible && SidePane.IsVisible
                ? new GridLength(Math.Max(1, MainColumn.ActualWidth + DividerColumn.ActualWidth / 2))
                : new GridLength(1, GridUnitType.Star);
        }
        DropZones.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

#if DEBUG
    /// <summary>Tests: the sides' widths, what shows, and where a dragged tab can go.</summary>
    internal (double Main, double Side, bool MainShown, bool SideShown, bool DividerShown, bool ZonesShown) TestPanes() =>
        (MainPane.ActualWidth, SidePane.ActualWidth, MainPane.IsVisible, SidePane.IsVisible, Divider.IsVisible, DropZones.IsVisible);

    internal LayoutState TestSideLayout => _sideLayout;

    internal FrameworkElement TestDropHere => DropHere;
    internal FrameworkElement TestDropBeside => DropBeside;
    internal FrameworkElement TestSideBar => SideBar;
    internal FrameworkElement TestPicker => Picker;
    internal Controls.PageHost TestSideHost => SideHost;
    internal Controls.PageHost TestMainHost => MainHost;

    /// <summary>Tests: the pinned things under the tabs, and the top bar's pin button.</summary>
    internal FrameworkElement TestPinsPanel => PinsPanel;
    internal FrameworkElement TestPinButton => PinButton;

    /// <summary>Tests: the divider dragged to this share, as you'd let it go.</summary>
    internal void TestDragDivider(double share)
    {
        double total = MainColumn.ActualWidth + SideColumn.ActualWidth;
        MainColumn.Width = new GridLength(total * (1 - share), GridUnitType.Star);
        SideColumn.Width = new GridLength(total * share, GridUnitType.Star);
        UpdateLayout();
        SaveShare();
    }

    /// <summary>Tests: a sidebar tab dragged over the page (or let go: false).</summary>
    internal void TestDragging(bool on) => ShowDropZones(on);
#endif

    private void ApplySidebar(bool animate)
    {
        if (_vm == null) return;
        bool collapsed = _vm.IsSidebarCollapsed;
        double target = collapsed ? CollapsedWidth : ExpandedWidth;
        if (animate && Anim.Enabled)
            Sidebar.BeginAnimation(WidthProperty, new DoubleAnimation(target, Anim.Ms(260)) { EasingFunction = Anim.EaseOutQuint });
        else
        {
            Sidebar.BeginAnimation(WidthProperty, null);
            Sidebar.Width = target;
        }
        var labelOpacity = collapsed ? 0 : 1;
        foreach (var el in new FrameworkElement[] { BrandText, LockLabel, CollapseLabel, DriveBadge })
            el.BeginAnimation(OpacityProperty, Anim.To(labelOpacity, 180));
        DriveBadge.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        CollapseIcon.Text = collapsed ? Glyphs.ChevronRight : Glyphs.ChevronLeft;
        CollapseLabel.Text = collapsed ? "Expand" : "Collapse";
    }

    private void MoveIndicator(bool animate)
    {
        if (_vm?.SelectedItem is not { } item) return;
        if (NavList.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement container || !container.IsLoaded)
        {
            Indicator.BeginAnimation(OpacityProperty, Anim.To(0, 150));
            return;
        }
        var y = container.TranslatePoint(new Point(0, 0), NavHost).Y + (container.ActualHeight - Indicator.Height) / 2;
        Indicator.BeginAnimation(OpacityProperty, Anim.To(1, 150));
        if (animate && Anim.Enabled)
            IndicatorShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, Anim.Ms(320)) { EasingFunction = Anim.Back });
        else
        {
            IndicatorShift.BeginAnimation(TranslateTransform.YProperty, null);
            IndicatorShift.Y = y;
        }
    }
}
