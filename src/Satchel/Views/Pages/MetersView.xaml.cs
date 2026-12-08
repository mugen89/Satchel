using System.ComponentModel;
using System.Windows.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>Meters (2.0.0): the meters on the side; the one open with its figures, its months, its bill and its readings.</summary>
public partial class MetersView : UserControl
{
    private MetersViewModel? _vm;

    public MetersView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as MetersViewModel);
        Loaded += (_, _) => Attach(DataContext as MetersViewModel);
        Unloaded += (_, _) => Attach(null);
    }

    private void Attach(MetersViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = vm;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
    }

    /// <summary>Another meter opened: its page starts at the top.</summary>
    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MetersViewModel.Selected)) Scroller.ScrollToTop();
    }
}
