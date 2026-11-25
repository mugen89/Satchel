using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class PixelStudioView : UserControl
{
    private PixelStudioViewModel? _vm;

    public PixelStudioView()
    {
        InitializeComponent();
        Canvas.Edited += () => _vm?.OnEdited();
        Canvas.ColorPicked += (color, secondary) => _vm?.OnPicked(color, secondary);
        Canvas.Hovered += at => { if (_vm != null) _vm.HoverText = at is { } p ? $"{p.X}, {p.Y}" : ""; };
        DataContextChanged += (_, e) =>
        {
            if (_vm != null) _vm.ViewRequested -= OnViewRequested;
            _vm = e.NewValue as PixelStudioViewModel;
            if (_vm != null) _vm.ViewRequested += OnViewRequested;
        };
        PreviewKeyDown += OnKey;
    }

    private void OnViewRequested(string what)
    {
        switch (what)
        {
            case "in": Canvas.ZoomBy(1.25); break;
            case "out": Canvas.ZoomBy(0.8); break;
            default: Canvas.FitAll(); break;
        }
    }

    /// <summary>A palette swatch: the first colour; Ctrl+click takes it out of the palette.</summary>
    private void OnSwatchClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm == null || (sender as FrameworkElement)?.DataContext is not string hex) return;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) _vm.RemoveColorCommand.Execute(hex);
        else _vm.PickColorCommand.Execute(hex);
        e.Handled = true;
    }

    private void OnSwatchRightClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm == null || (sender as FrameworkElement)?.DataContext is not string hex) return;
        _vm.PickSecondaryCommand.Execute(hex);
        e.Handled = true;
    }

    /// <summary>Typing a layer's name chooses that layer.</summary>
    private void OnLayerNameFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is PixelLayerRow row) _vm?.SelectLayerCommand.Execute(row);
    }

    /// <summary>The tools' letters, the frames, undo — unless a text box has the keyboard.</summary>
    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_vm is not { IsEditing: true } vm || Keyboard.FocusedElement is TextBox or ComboBox) return;
        var mods = Keyboard.Modifiers;
        if (mods == ModifierKeys.Control)
        {
            if (e.Key == Key.Z) { vm.UndoCommand.Execute(null); e.Handled = true; }
            else if (e.Key == Key.Y) { vm.RedoCommand.Execute(null); e.Handled = true; }
            return;
        }
        if (mods != ModifierKeys.None) return;
        string? tool = e.Key switch
        {
            Key.B => "pencil",
            Key.E => "eraser",
            Key.G => "fill",
            Key.L => "line",
            Key.R => "rect",
            Key.O => "ellipse",
            Key.I => "picker",
            Key.M => "move",
            _ => null
        };
        if (tool != null) { vm.Tool = tool; e.Handled = true; return; }
        switch (e.Key)
        {
            case Key.X: vm.SwapColorsCommand.Execute(null); e.Handled = true; break;
            case Key.H: vm.Mirror = !vm.Mirror; e.Handled = true; break;
            case Key.F: vm.Filled = !vm.Filled; e.Handled = true; break;
            case Key.P: vm.TogglePlayCommand.Execute(null); e.Handled = true; break;
            case Key.OemComma: vm.PreviousFrameCommand.Execute(null); e.Handled = true; break;
            case Key.OemPeriod: vm.NextFrameCommand.Execute(null); e.Handled = true; break;
        }
    }
}
