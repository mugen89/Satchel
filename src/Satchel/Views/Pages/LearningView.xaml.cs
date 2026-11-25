using System.Windows.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class LearningView : UserControl
{
    private LearningViewModel? _vm;

    public LearningView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (_vm != null) _vm.SearchFocusRequested -= OnSearchFocus;
            _vm = e.NewValue as LearningViewModel;
            if (_vm != null) _vm.SearchFocusRequested += OnSearchFocus;
        };
    }

    private void OnSearchFocus()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }
}
