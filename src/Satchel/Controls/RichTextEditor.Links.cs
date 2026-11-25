using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Behaviors;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>
/// Links between everything (1.5.5): type <c>[[</c> and pick a note, a project, a book, a board or a Library document — it
/// becomes a link (to <c>satchel://kind/id</c>, so renaming the item doesn't break it). Ctrl+click a link to open it (a plain
/// click where the text is read-only); web links open in the browser the same way.
/// </summary>
public partial class RichTextEditor
{
    /// <summary>The item being edited ("note/12") — not offered as a link to itself.</summary>
    public static readonly DependencyProperty LinkSelfProperty = DependencyProperty.Register(
        nameof(LinkSelf), typeof(string), typeof(RichTextEditor), new PropertyMetadata(null));
    public string? LinkSelf { get => (string?)GetValue(LinkSelfProperty); set => SetValue(LinkSelfProperty, value); }

    /// <summary>Where the "[[" being typed starts (null = the picker is closed).</summary>
    private TextPointer? _linkStart;
    private int _linkRequest;

    public bool IsLinkPickerOpen => LinkPopup.IsOpen;

    private void InitLinks()
    {
        Rtb.PreviewKeyDown += OnLinkKeyDown;
        Rtb.PreviewMouseLeftButtonDown += OnLinkMouseDown;
        Rtb.TextChanged += OnLinkTextChanged;
        Rtb.SelectionChanged += (_, _) => { if (_linkStart != null && Rtb.CaretPosition.CompareTo(_linkStart) < 0) CloseLinkPicker(); };
        Rtb.LostKeyboardFocus += (_, e) => { if (e.NewFocus is not DependencyObject d || !LinkList.IsAncestorOf(d)) CloseLinkPicker(); };
        Rtb.PreviewKeyUp += (_, e) => { if (e.Key is Key.LeftCtrl or Key.RightCtrl) Rtb.ClearValue(CursorProperty); };
        LinkList.MouseLeftButtonUp += (_, _) => { if (LinkList.SelectedItem is LinkItem item) InsertLink(item); };
    }

    private static LinkService? Links => App.Services?.GetService<LinkService>();

    // ----- the picker -----

    private void OnLinkTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || Rtb.IsReadOnly) return;
        if (_linkStart == null)
        {
            var before = Rtb.CaretPosition.GetTextInRun(LogicalDirection.Backward);
            if (before.EndsWith("[[", StringComparison.Ordinal) && Rtb.Selection.IsEmpty)
            {
                _linkStart = Rtb.CaretPosition.GetPositionAtOffset(-2, LogicalDirection.Backward);
                if (_linkStart != null) _ = ShowLinksAsync("");
            }
            return;
        }
        var typed = new TextRange(_linkStart, Rtb.CaretPosition).Text;
        if (!typed.StartsWith("[[", StringComparison.Ordinal) || typed.Length > 62 || typed.IndexOfAny([']', '\r', '\n']) >= 0) { CloseLinkPicker(); return; }
        _ = ShowLinksAsync(typed[2..]);
    }

    private async Task ShowLinksAsync(string query)
    {
        if (Links is not { } links) return;
        int request = ++_linkRequest;
        var found = await links.SearchAsync(query, 10, LinkSelf);
        if (request != _linkRequest || _linkStart == null) return;
        LinkList.ItemsSource = found;
        LinkList.SelectedIndex = found.Count > 0 ? 0 : -1;
        LinkEmpty.Visibility = found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LinkEmpty.Text = query.Trim().Length == 0 ? "Nothing to link to yet" : $"Nothing called “{query.Trim()}”";
        var rect = _linkStart.GetCharacterRect(LogicalDirection.Forward);
        LinkPopup.PlacementTarget = Rtb;
        LinkPopup.Placement = PlacementMode.Relative;
        LinkPopup.HorizontalOffset = Math.Max(0, rect.Left - 8);
        LinkPopup.VerticalOffset = rect.Bottom + 4;
        LinkPopup.IsOpen = true;
    }

    private void CloseLinkPicker()
    {
        _linkStart = null;
        _linkRequest++;
        LinkPopup.IsOpen = false;
    }

    private void OnLinkKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.LeftCtrl or Key.RightCtrl && LinkAt(Mouse.GetPosition(Rtb)) != null) Rtb.Cursor = Cursors.Hand;
        if (!LinkPopup.IsOpen) return;
        switch (e.Key)
        {
            case Key.Down:
                if (LinkList.Items.Count > 0) LinkList.SelectedIndex = (LinkList.SelectedIndex + 1) % LinkList.Items.Count;
                LinkList.ScrollIntoView(LinkList.SelectedItem);
                e.Handled = true;
                break;
            case Key.Up:
                if (LinkList.Items.Count > 0) LinkList.SelectedIndex = (LinkList.SelectedIndex - 1 + LinkList.Items.Count) % LinkList.Items.Count;
                LinkList.ScrollIntoView(LinkList.SelectedItem);
                e.Handled = true;
                break;
            case Key.Enter or Key.Tab when LinkList.SelectedItem is LinkItem item:
                InsertLink(item);
                e.Handled = true;
                break;
            case Key.Escape:
                CloseLinkPicker();
                e.Handled = true;
                break;
        }
    }

    /// <summary>The "[[…" typed becomes a link to the item (its title as the text), with a space after it.</summary>
    public void InsertLink(LinkItem item)
    {
        var start = _linkStart;
        var end = Rtb.CaretPosition;
        CloseLinkPicker();
        if (start == null) return;
        Rtb.BeginChange();
        try
        {
            var typed = new TextRange(start, end);
            typed.Text = "";
            var at = typed.Start.GetInsertionPosition(LogicalDirection.Forward);
            var link = new Hyperlink(new Run(item.Title), at) { NavigateUri = new Uri(item.Uri), ToolTip = LinkTip(item.Uri) };
            var after = link.ElementEnd.GetInsertionPosition(LogicalDirection.Forward);
            after.InsertTextInRun(" ");
            Rtb.CaretPosition = link.ElementEnd.GetPositionAtOffset(1, LogicalDirection.Forward) ?? link.ElementEnd;
        }
        finally { Rtb.EndChange(); }
        Rtb.Focus();
    }

    /// <summary>Start a link where the caret is, as if "[[" was typed.</summary>
    public void BeginLink() => TypeText("[[");

    /// <summary>Text typed where the caret is — the caret ends after it, as with the keyboard (tests, and BeginLink).</summary>
    public void TypeText(string text)
    {
        Rtb.Focus();
        var selection = Rtb.Selection;
        selection.Text = text;
        Rtb.CaretPosition = selection.End;
        // the caret moved after the change was announced: look again
        OnLinkTextChanged(Rtb, null!);
    }

    // ----- opening links -----

    private void OnLinkMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount > 1) return;
        if (!Rtb.IsReadOnly && (Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        if (LinkAt(e.GetPosition(Rtb)) is not { NavigateUri: { } uri }) return;
        e.Handled = true;
        OpenLink(uri.OriginalString);
    }

    /// <summary>A link of Satchel's opens its item; a web link opens in the browser.</summary>
    public static void OpenLink(string uri)
    {
        if (uri.StartsWith(LinkService.Scheme, StringComparison.OrdinalIgnoreCase)) Links?.Open(uri);
        else UiCommands.OpenLink(uri);
    }

    private Hyperlink? LinkAt(Point point)
    {
        var pos = Rtb.GetPositionFromPoint(point, false);
        for (DependencyObject? d = pos?.Parent; d != null; d = (d as TextElement)?.Parent)
            if (d is Hyperlink h) return h;
        return null;
    }

    private string LinkTip(string uri) => (LinkService.TryParse(uri, out var kind, out _) ? LinkService.KindName(kind) + " — " : "")
                                          + (Rtb.IsReadOnly ? "click to open" : "Ctrl+click to open");

    /// <summary>Links loaded from storage get their tooltip (it isn't stored with the text).</summary>
    private void DecorateLinks()
    {
        foreach (var h in AllElements(Rtb.Document).OfType<Hyperlink>())
            if (h.NavigateUri != null) h.ToolTip = LinkTip(h.NavigateUri.OriginalString);
    }

    /// <summary>The links in the text (for tests): (text, uri).</summary>
    public List<(string Text, string Uri)> LinksInText() =>
        AllElements(Rtb.Document).OfType<Hyperlink>().Where(h => h.NavigateUri != null)
            .Select(h => (new TextRange(h.ContentStart, h.ContentEnd).Text, h.NavigateUri!.OriginalString)).ToList();
}
