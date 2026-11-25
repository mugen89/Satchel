using System.Windows.Controls;
using System.Windows.Input;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class RecipesView : UserControl
{
    private RecipesViewModel? _vm;

    public RecipesView()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
        DataContextChanged += (_, e) =>
        {
            if (_vm != null) _vm.SearchFocusRequested -= OnSearchFocus;
            _vm = e.NewValue as RecipesViewModel;
            if (_vm != null) _vm.SearchFocusRequested += OnSearchFocus;
        };
    }

    private void OnSearchFocus()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    /// <summary>Cook mode: ← and → (or Space) move between the steps.</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm is not { IsCooking: true } || Keyboard.FocusedElement is TextBox) return;
        switch (e.Key)
        {
            case Key.Right or Key.Space or Key.PageDown: _vm.NextStepCommand.Execute(null); break;
            case Key.Left or Key.PageUp: _vm.PreviousStepCommand.Execute(null); break;
            default: return;
        }
        e.Handled = true;
    }
}
