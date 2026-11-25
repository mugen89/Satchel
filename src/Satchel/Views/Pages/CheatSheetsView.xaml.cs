using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Satchel.Controls;
using Satchel.Services.Import;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class CheatSheetsView : UserControl
{
    private CheatSheetsViewModel? _vm;

    public CheatSheetsView()
    {
        InitializeComponent();
        _ = new FileDropTarget(this, DropZone, CheatSheetImport.IsSupported, files => _vm?.ImportFilesAsync(files) ?? Task.CompletedTask);
        Board.LeftAtTop += OnSearchFocus;
        DataContextChanged += (_, e) =>
        {
            if (_vm != null)
            {
                _vm.SearchFocusRequested -= OnSearchFocus;
                _vm.ScrollToTop -= OnScrollToTop;
            }
            _vm = e.NewValue as CheatSheetsViewModel;
            if (_vm != null)
            {
                _vm.SearchFocusRequested += OnSearchFocus;
                _vm.ScrollToTop += OnScrollToTop;
            }
        };
    }

    private void OnSearchFocus()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnScrollToTop() => SheetScroll.ScrollToTop();

    /// <summary>In the search box: Enter copies the first match, ↓ goes to the rows.</summary>
    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        if (_vm == null || _vm.IsEditing || Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key is not (Key.Enter or Key.Down)) return;
        // what's typed counts at once (the box waits a moment while typing)
        SearchBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        UpdateLayout();
        if (e.Key == Key.Enter) e.Handled = _vm.IsSearching && Board.CopyFirst();
        else e.Handled = Board.FocusFirst();
    }
}
