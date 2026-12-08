using System.ComponentModel;
using System.Windows.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>Habits (2.0.0): the habits on the side; the one open with today, its figures, the last week and its year.</summary>
public partial class HabitsView : UserControl
{
    private HabitsViewModel? _vm;

    public HabitsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as HabitsViewModel);
        Loaded += (_, _) => Attach(DataContext as HabitsViewModel);
        Unloaded += (_, _) => Attach(null);
    }

    private void Attach(HabitsViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = vm;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
    }

    /// <summary>Another habit opened: its page starts at the top.</summary>
    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HabitsViewModel.Selected)) Scroller.ScrollToTop();
    }
}
