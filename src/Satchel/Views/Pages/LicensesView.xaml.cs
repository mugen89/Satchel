using System.ComponentModel;
using System.Windows.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>Licences &amp; keys (2.0.0): the lists and the keys on the side; the one open with its key, its computers, what it cost and what it's for.</summary>
public partial class LicensesView : UserControl
{
    private LicensesViewModel? _vm;

    public LicensesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as LicensesViewModel);
        Loaded += (_, _) => Attach(DataContext as LicensesViewModel);
        Unloaded += (_, _) => Attach(null);
    }

    private void Attach(LicensesViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = vm;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
    }

    /// <summary>Another key opened: its page starts at the top.</summary>
    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LicensesViewModel.Selected)) Scroller.ScrollToTop();
    }
}
