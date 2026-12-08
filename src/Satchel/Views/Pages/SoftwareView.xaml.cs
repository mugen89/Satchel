using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>Software (1.5.10): focus for a new entry's name and the search box, and the run output kept at its end.</summary>
public partial class SoftwareView : UserControl
{
    private SoftwareViewModel? _vm;

    public SoftwareView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (_vm != null)
            {
                _vm.NameFocusRequested -= FocusName;
                _vm.SearchFocusRequested -= FocusSearch;
                _vm.PropertyChanged -= OnVmChanged;
            }
            _vm = e.NewValue as SoftwareViewModel;
            if (_vm == null) return;
            _vm.NameFocusRequested += FocusName;
            _vm.SearchFocusRequested += FocusSearch;
            _vm.PropertyChanged += OnVmChanged;
        };
    }

    private void FocusName() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        NameBox.Focus();
        NameBox.SelectAll();
    });

    private void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        // a script's output follows what it writes last
        if (e.PropertyName == nameof(SoftwareViewModel.RunOutput)) Dispatcher.BeginInvoke(DispatcherPriority.Background, () => OutputBox.ScrollToEnd());
    }

    // ----- 1.5.11: a picture (or a program, for the icon inside it) dropped on the open entry's icon -----

    private static string? DroppedFile(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files ? files[0] : null;

    private void OnIconDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedFile(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnIconDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (_vm?.Selected is { } s && DroppedFile(e) is { } file) _vm.SetPictureFromFile(s, file);
    }

    // ----- 2.0.0: an installer dropped on "On the drive" is kept there -----

    private void OnInstallerDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedFile(e) != null && _vm is { IsKeeping: false } ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnInstallerDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (_vm?.Selected is { IsProgram: true } s && DroppedFile(e) is { } file) await _vm.KeepInstallerFromAsync(file, s);
    }

    /// <summary>An installer's ⋯: its menu, under the button.</summary>
    private void OnInstallerMore(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Models.SoftwareInstaller installer } button || Resources["InstallerMenu"] is not ContextMenu menu) return;
        // the button's Tag is the page (the menu's commands), its DataContext the installer (their parameter)
        menu.DataContext = installer;
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
