using System.Windows;
using System.Windows.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class LinksView : UserControl
{
    private LinksViewModel? _vm;
    private bool _fitted;

    public LinksView()
    {
        InitializeComponent();
        Graph.NodeActivated += item => _vm?.OpenCommand.Execute(item);
        DataContextChanged += (_, e) =>
        {
            if (_vm != null) { _vm.FitRequested -= Fit; _vm.PropertyChanged -= OnVmChanged; }
            _vm = e.NewValue as LinksViewModel;
            if (_vm != null) { _vm.FitRequested += Fit; _vm.PropertyChanged += OnVmChanged; }
        };
    }

    private void Fit() => Graph.FitAll();

    /// <summary>The first graph is fitted to the window once it has settled a little.</summary>
    private async void OnVmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LinksViewModel.Graph) || _fitted) return;
        _fitted = true;
        await Task.Delay(700);
        Graph.FitAll();
    }

    private void OnCloseSelected(object sender, RoutedEventArgs e)
    {
        if (_vm != null) _vm.SelectedKey = null;
    }
}
