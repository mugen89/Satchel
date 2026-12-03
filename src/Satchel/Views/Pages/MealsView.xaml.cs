using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Threading;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>Meals (2.0.0): the week, the shopping list, the baskets. Another part starts at the top.</summary>
public partial class MealsView : UserControl
{
    private MealsViewModel? _vm;

    public MealsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as MealsViewModel);
        Loaded += (_, _) => Attach(DataContext as MealsViewModel);
        Unloaded += (_, _) => Attach(null);
    }

    private void Attach(MealsViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.AddLineFocusRequested -= OnAddLineFocus;
        }
        _vm = vm;
        if (_vm == null) return;
        _vm.PropertyChanged += OnVmChanged;
        _vm.AddLineFocusRequested += OnAddLineFocus;
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MealsViewModel.Section)) Scroller.ScrollToTop();
    }

    /// <summary>Ctrl+N on the list: the box for a line of your own.</summary>
    private void OnAddLineFocus() => Dispatcher.BeginInvoke(() =>
    {
        AddLineBox.Focus();
        AddLineBox.SelectAll();
    }, DispatcherPriority.Input);
}
