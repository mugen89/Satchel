using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>Highlights (2.0.0): the lists on the side; the highlights of the one picked, each opened where it's kept.</summary>
public partial class HighlightsView : UserControl
{
    private HighlightsViewModel? _vm;

    public HighlightsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as HighlightsViewModel);
        Loaded += (_, _) => Attach(DataContext as HighlightsViewModel);
        Unloaded += (_, _) => Attach(null);
    }

    private void Attach(HighlightsViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.SearchFocusRequested -= FocusSearch;
        }
        _vm = vm;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmChanged;
            _vm.SearchFocusRequested += FocusSearch;
        }
    }

    private void FocusSearch()
    {
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
        SearchBox.SelectAll();
    }

    /// <summary>Another list: it shows from its top.</summary>
    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HighlightsViewModel.Show)) (List.Template?.FindName("Scroller", List) as ScrollViewer)?.ScrollToTop();
    }
}
