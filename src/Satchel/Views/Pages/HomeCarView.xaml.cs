using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Threading;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>Home &amp; car (2.0.0): coming up, things, a vehicle, jobs and costs. Another part starts at the top.</summary>
public partial class HomeCarView : UserControl
{
    private HomeCarViewModel? _vm;

    public HomeCarView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as HomeCarViewModel);
        Loaded += (_, _) => Attach(DataContext as HomeCarViewModel);
        Unloaded += (_, _) => Attach(null);
    }

    private void Attach(HomeCarViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.SearchFocusRequested -= OnSearchFocus;
        }
        _vm = vm;
        if (_vm == null) return;
        _vm.PropertyChanged += OnVmChanged;
        _vm.SearchFocusRequested += OnSearchFocus;
    }

    /// <summary>The part and the thing shown (a reload of the same one keeps the scroll position).</summary>
    private (string Section, int Id) _shown = ("", 0);

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(HomeCarViewModel.Section) or nameof(HomeCarViewModel.Current)) || sender is not HomeCarViewModel vm) return;
        var now = (vm.Section, vm.IsItem ? vm.Current!.Item.Id : 0);
        if (now == _shown) return;
        _shown = now;
        Scroller.ScrollToTop();
    }

    /// <summary>Ctrl+F: the search box of Things (shown a moment ago, if it wasn't).</summary>
    private void OnSearchFocus() => Dispatcher.BeginInvoke(() =>
    {
        ThingSearch.Focus();
        ThingSearch.SelectAll();
    }, DispatcherPriority.Input);
}
