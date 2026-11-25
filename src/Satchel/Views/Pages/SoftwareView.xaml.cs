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
}
