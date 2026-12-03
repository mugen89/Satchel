using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>
/// The Mail page: shows conversations in a script-free web view, keyboard shortcuts for the open conversation, address
/// suggestions while writing, files dropped onto a message, and one pane at a time on narrow windows.
/// </summary>
public partial class MailView : UserControl
{
    private MailViewModel? _vm;

    private LayoutState _layout = LayoutState.Current;

    public MailView()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += (_, _) =>
        {
            // (the layout of the window it's in: the main one, or its own)
            _layout.PropertyChanged -= OnLayoutChanged;
            _layout = LayoutState.GetOf(this);
            _layout.PropertyChanged += OnLayoutChanged;
            UpdateColumns();
        };
        Unloaded += (_, _) => _layout.PropertyChanged -= OnLayoutChanged;
        DataContextChanged += (_, e) =>
        {
            if (_vm != null)
            {
                _vm.RenderRequested -= OnRender;
                _vm.ReaderCleared -= OnReaderCleared;
                _vm.SearchFocusRequestedMail -= OnSearchFocus;
                _vm.PropertyChanged -= OnVmChanged;
            }
            _vm = e.NewValue as MailViewModel;
            if (_vm == null) return;
            _vm.RenderRequested += OnRender;
            _vm.ReaderCleared += OnReaderCleared;
            _vm.SearchFocusRequestedMail += OnSearchFocus;
            _vm.PropertyChanged += OnVmChanged;
            Reader.LinkClicked = _vm.HandleLink;
            UpdateColumns();
        };
    }

    private void OnRender(string html, Dictionary<string, (byte[] Data, string Mime)> assets, bool blockRemote)
    {
        Reader.BlockRemoteContent = blockRemote;
        Reader.ShowHtml(html, assets);
    }

    private void OnReaderCleared() => Reader.Clear();

    private void OnSearchFocus()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MailViewModel.Selected) or nameof(MailViewModel.Compose):
                UpdateColumns();
                if (e.PropertyName == nameof(MailViewModel.Compose) && _vm?.Compose is { } c) FocusCompose(c);
                if (_vm?.Selected is { } m && !ReferenceEquals(List.SelectedItem, m)) List.SelectedItem = m;
                if (_vm?.Selected == null) List.SelectedItem = null;
                break;
        }
    }

    private void FocusCompose(MailComposeViewModel c)
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (string.IsNullOrWhiteSpace(c.To)) { ToBox.Focus(); return; }
            BodyBox.Focus();
            BodyBox.CaretIndex = c.CaretAtStart ? 0 : BodyBox.Text.Length;
            BodyBox.ScrollToHome();
        });
    }

    private void OnLayoutChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LayoutState.Width)) UpdateColumns();
    }

    /// <summary>Side by side on wide windows; on narrow ones the list or the conversation (with a back button).</summary>
    private void UpdateColumns()
    {
        if (_vm == null) return;
        double width = _layout.Width;
        bool narrow = width < 1150;
        bool open = _vm.HasSelection || _vm.IsComposing;
        if (!narrow)
        {
            ListColumn.Width = new GridLength(width >= 1900 ? 460 : width >= 1400 ? 400 : 340);
            ReaderColumn.Width = new GridLength(1, GridUnitType.Star);
            // (The list's visibility is bound to IsSetUp in the XAML. 1.5.9: setting it here replaced that binding — on the
            // first open the accounts weren't read yet, so the list stayed hidden until you left the tab and came back.)
        }
        else if (open)
        {
            ListColumn.Width = new GridLength(0);
            ReaderColumn.Width = new GridLength(1, GridUnitType.Star);
        }
        else
        {
            ListColumn.Width = new GridLength(1, GridUnitType.Star);
            ReaderColumn.Width = new GridLength(0);
        }
        BackButton.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_vm == null || List.SelectedItem is not MailMessage m || ReferenceEquals(_vm.Selected, m)) return;
        _vm.OpenCommand.Execute(m);
    }

    /// <summary>
    /// Keys while reading (not while typing): R reply, A reply all, F forward, E archive, Delete trash, S star, U unread,
    /// J / ↓ next, K / ↑ previous. Ctrl+Enter sends while writing.
    /// </summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm == null || e.Handled) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (_vm.Compose is { } c && key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            c.SendCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (Keyboard.FocusedElement is TextBoxBase || Keyboard.Modifiers != ModifierKeys.None || _vm.IsComposing) return;
        switch (key)
        {
            case Key.J or Key.Down: _vm.Step(+1); break;
            case Key.K or Key.Up: _vm.Step(-1); break;
            case Key.R when _vm.HasSelection: _vm.ReplyCommand.Execute(null); break;
            case Key.A when _vm.HasSelection: _vm.ReplyAllCommand.Execute(null); break;
            case Key.F when _vm.HasSelection: _vm.ForwardCommand.Execute(null); break;
            case Key.E when _vm.HasSelection: _vm.ArchiveCommand.Execute(null); break;
            case Key.Delete when _vm.HasSelection: _vm.DeleteCommand.Execute(null); break;
            case Key.S when _vm.HasSelection: _vm.ToggleStarCommand.Execute(null); break;
            case Key.U when _vm.HasSelection: _vm.ToggleUnreadCommand.Execute(null); break;
            default: return;
        }
        e.Handled = true;
    }

    // ----- writing: address suggestions and dropped files -----

    private async void OnAddressChanged(object sender, TextChangedEventArgs e)
    {
        if (_vm?.Compose is not { } c || sender is not TextBox box || !box.IsKeyboardFocusWithin) return;
        await c.SuggestAsync(box.Tag as string ?? "To", box.Text);
    }

    private void OnAddressLostFocus(object sender, KeyboardFocusChangedEventArgs e) => _vm?.Compose?.ClearSuggestions();

    private void OnAddressKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm?.Compose is not { } c || !c.HasSuggestions || sender is not TextBox box) return;
        if (e.Key is Key.Enter or Key.Tab)
        {
            c.PickSuggestionCommand.Execute(c.Suggestions[0]);
            box.CaretIndex = box.Text.Length;
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            c.ClearSuggestions();
            e.Handled = true;
        }
    }

    private void OnComposeDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnComposeDrop(object sender, DragEventArgs e)
    {
        if (_vm?.Compose is not { } c || e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        c.AddPaths(files);
        e.Handled = true;
    }
}
