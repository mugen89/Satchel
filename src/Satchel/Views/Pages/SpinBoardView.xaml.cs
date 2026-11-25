using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Satchel.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>Spin &amp; Go → Board. Sizing a tile by its corner works like the Dashboard's widgets: whole columns, 10 px heights.</summary>
public partial class SpinBoardView : UserControl
{
    private SpinTile? _resizing;
    private MasonryPanel? _panel;
    private Point _start;
    private double _startWidth, _startHeight;
    private bool _heightTouched;

    public SpinBoardView() => InitializeComponent();

    private void OnResizeStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is not FrameworkElement grip || grip.DataContext is not SpinTile tile || DataContext is not SpinBoardPage page) return;
        var frame = Ancestor<Grid>(grip, g => g.Name == "frame");
        var container = Ancestor<ContentPresenter>(grip, c => VisualTreeHelper.GetParent(c) is MasonryPanel);
        _panel = container == null ? null : VisualTreeHelper.GetParent(container) as MasonryPanel;
        if (frame == null || _panel == null) return;
        _resizing = tile;
        _start = Mouse.GetPosition(_panel);
        _startWidth = frame.ActualWidth;
        _startHeight = frame.ActualHeight;
        _heightTouched = tile.IsFixedHeight;
        page.BeginResize(tile);
    }

    private void OnResizeDelta(object sender, DragDeltaEventArgs e)
    {
        if (_resizing is not { } tile || _panel is not { } panel) return;
        var p = Mouse.GetPosition(panel);
        double dx = p.X - _start.X, dy = p.Y - _start.Y;
        double column = Math.Max(1, panel.ColumnWidth), gap = panel.Spacing;
        tile.Span = Math.Clamp((int)Math.Round((_startWidth + dx + gap) / (column + gap)), 1, Math.Max(1, panel.Columns));
        if (Math.Abs(dy) > 6) _heightTouched = true;
        if (_heightTouched) tile.Height = Math.Clamp(Math.Round((_startHeight + dy) / 10) * 10, SpinBoardPage.MinHeight, SpinBoardPage.MaxHeight);
    }

    private void OnResizeCompleted(object sender, DragCompletedEventArgs e)
    {
        if (_resizing is { } tile && DataContext is SpinBoardPage page) page.EndResize(tile);
        _resizing = null;
        _panel = null;
    }

    private void OnResizeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SpinTile tile && DataContext is SpinBoardPage page) page.FitHeightCommand.Execute(tile);
        e.Handled = true;
    }

    private static T? Ancestor<T>(DependencyObject from, Func<T, bool> match) where T : DependencyObject
    {
        for (var d = VisualTreeHelper.GetParent(from); d != null; d = VisualTreeHelper.GetParent(d))
            if (d is T t && match(t)) return t;
        return null;
    }
}
