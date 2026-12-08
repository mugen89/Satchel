using System.ComponentModel;
using System.Windows.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>Travel (2.0.0): the trips on the side; the one open with its days, bookings, packing list and budget.</summary>
public partial class TravelView : UserControl
{
    private TravelViewModel? _vm;

    public TravelView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as TravelViewModel);
        Loaded += (_, _) => Attach(DataContext as TravelViewModel);
        Unloaded += (_, _) => Attach(null);
    }

    private void Attach(TravelViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = vm;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
    }

    /// <summary>Another trip opened, or another part of it: it starts at the top.</summary>
    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TravelViewModel.Selected) or nameof(TravelViewModel.Tab)) Scroller.ScrollToTop();
    }
}
