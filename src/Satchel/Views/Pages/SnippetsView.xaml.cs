using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class SnippetsView : UserControl
{
    private SnippetsViewModel? _vm;

    public SnippetsView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (_vm != null)
            {
                _vm.PropertyChanged -= OnVmChanged;
                _vm.SearchFocusRequested -= OnSearchFocus;
            }
            _vm = e.NewValue as SnippetsViewModel;
            if (_vm == null) return;
            _vm.PropertyChanged += OnVmChanged;
            _vm.SearchFocusRequested += OnSearchFocus;
        };
    }

    private void OnSearchFocus()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        // A new snippet: straight into its name; editing: into the text.
        if (e.PropertyName == nameof(SnippetsViewModel.IsEditing) && _vm?.IsEditing == true)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                if (_vm?.Selected is { } s && s.Title.Length == 0) TitleBox.Focus();
                else BodyBox.Focus();
            });
    }

    /// <summary>Double-click the highlighted code to edit it.</summary>
    private void OnCodeClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && _vm != null)
        {
            _vm.IsEditing = true;
            e.Handled = true;
        }
    }

    /// <summary>Tab indents with four spaces (Shift+Tab is left for leaving the box).</summary>
    private void OnBodyKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && sender is TextBox box && box.SelectionLength == 0)
        {
            int at = box.CaretIndex;
            box.Text = box.Text.Insert(at, "    ");
            box.CaretIndex = at + 4;
            e.Handled = true;
        }
    }
}
