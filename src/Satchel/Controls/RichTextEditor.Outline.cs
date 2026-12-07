using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Controls;

/// <summary>2.0.0: a heading in the outline beside a long note.</summary>
public sealed partial class OutlineEntry : ObservableObject
{
    public OutlineEntry(int level, string text, Paragraph paragraph)
    {
        Level = level;
        Text = text;
        Paragraph = paragraph;
    }

    /// <summary>1 a heading, 2 a subheading, 3 a smaller one (bold, a little bigger than the text).</summary>
    public int Level { get; }
    public string Text { get; }
    public Paragraph Paragraph { get; }
    public Thickness Indent => new((Level - 1) * 14, 0, 0, 0);
    /// <summary>Where you are: the last heading at or above the top of the text shown.</summary>
    [ObservableProperty] private bool _isCurrent;
}

/// <summary>
/// 2.0.0: an outline beside long notes — the headings (H1, H2, and bold ones a little bigger than the text, as pasted from
/// elsewhere), to jump to; the one you're in is marked as you scroll. It's there when <see cref="ShowOutline"/> is on and the
/// text has two headings or more and doesn't fit (it scrolls): beside the text when there's room (<see cref="OutlineMinWidth"/>:
/// in focus mode, on a wide window), otherwise under an "Outline" button by the toolbar.
/// </summary>
public partial class RichTextEditor
{
    public static readonly DependencyProperty ShowOutlineProperty = DependencyProperty.Register(
        nameof(ShowOutline), typeof(bool), typeof(RichTextEditor),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((RichTextEditor)d).QueueOutline(1)));
    /// <summary>The outline may show (two-way: its ✕ turns it off).</summary>
    public bool ShowOutline { get => (bool)GetValue(ShowOutlineProperty); set => SetValue(ShowOutlineProperty, value); }

    /// <summary>The editor is at least this wide for the outline to show beside the text (beside another tab it usually isn't).</summary>
    public const double OutlineMinWidth = 700;
    /// <summary>The most headings the outline lists.</summary>
    public const int OutlineMost = 300;

    /// <summary>The headings, in order (only while <see cref="ShowOutline"/> is on).</summary>
    public ObservableCollection<OutlineEntry> OutlineHeadings { get; } = [];
    /// <summary>The outline is beside the text.</summary>
    public bool IsOutlineShown => OutlinePane.Visibility == Visibility.Visible;
    /// <summary>No room beside the text: the Outline button by the toolbar opens it.</summary>
    public bool IsOutlineButtonShown => OutlineButton.Visibility == Visibility.Visible;
    public bool IsOutlinePopupOpen => OutlinePopup.IsOpen;

    private DispatcherTimer? _outlineTimer;
    private ScrollViewer? _scroller;
    /// <summary>The heading just jumped to stays the one marked while the text stays where the jump left it (near the end it can't reach the top).</summary>
    private OutlineEntry? _jumped;
    private double _jumpedOffset;

    private void InitOutline()
    {
        OutlineList.ItemsSource = OutlineHeadings;
        OutlinePopupList.ItemsSource = OutlineHeadings;
        Rtb.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnOutlineScroll));
        SizeChanged += (_, e) => { if (e.WidthChanged) UpdateOutlineShown(); };
    }

    /// <summary>Reads the headings again a moment after typing stops.</summary>
    private void QueueOutline(int ms = 450)
    {
        if (!ShowOutline)
        {
            _outlineTimer?.Stop();
            if (OutlineHeadings.Count > 0) OutlineHeadings.Clear();
            UpdateOutlineShown();
            return;
        }
        if (_outlineTimer == null)
        {
            _outlineTimer = new DispatcherTimer(DispatcherPriority.Background);
            _outlineTimer.Tick += (_, _) => RebuildOutline();
        }
        _outlineTimer.Stop();
        _outlineTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, ms));
        _outlineTimer.Start();
    }

    /// <summary>Reads the headings now (the list is only touched when they changed).</summary>
    public void RebuildOutline()
    {
        _outlineTimer?.Stop();
        var found = ShowOutline ? FindHeadings(Rtb.Document, Rtb.Document.FontSize) : [];
        bool same = found.Count == OutlineHeadings.Count
                    && found.Zip(OutlineHeadings).All(x => x.First.Level == x.Second.Level && x.First.Text == x.Second.Text && ReferenceEquals(x.First.Paragraph, x.Second.Paragraph));
        if (!same)
        {
            _jumped = null;
            OutlineHeadings.Clear();
            foreach (var h in found) OutlineHeadings.Add(new OutlineEntry(h.Level, h.Text, h.Paragraph));
        }
        UpdateOutlineShown();
        UpdateCurrentHeading();
    }

    /// <summary>
    /// The headings in a document: a paragraph (on its own or in a section — not in a list or a table) of at most 160 characters,
    /// all of it at least 1.45× the text's size (1), 1.2× (2), or bold and 1.08× (3). The toolbar's H1 and H2 are 24 and 19 to the text's 15.
    /// </summary>
    public static List<(int Level, string Text, Paragraph Paragraph)> FindHeadings(FlowDocument doc, double baseSize)
    {
        var list = new List<(int, string, Paragraph)>();
        if (baseSize <= 0 || double.IsNaN(baseSize)) baseSize = 15;
        void Walk(BlockCollection blocks)
        {
            foreach (var block in blocks)
            {
                if (list.Count >= OutlineMost) return;
                if (block is Section s) Walk(s.Blocks);
                else if (block is Paragraph p && HeadingLevel(p, baseSize) is var (level, text) && level > 0) list.Add((level, text, p));
            }
        }
        Walk(doc.Blocks);
        return list;
    }

    private static (int Level, string Text) HeadingLevel(Paragraph p, double baseSize)
    {
        var runs = new List<Run>();
        CollectRuns(p.Inlines, runs);
        runs.RemoveAll(r => string.IsNullOrWhiteSpace(r.Text));
        if (runs.Count == 0) return (0, "");
        double size = runs.Min(r => r.FontSize);
        bool bold = runs.All(r => r.FontWeight >= FontWeights.SemiBold);
        int level = size >= baseSize * 1.45 ? 1 : size >= baseSize * 1.2 ? 2 : size >= baseSize * 1.08 && bold ? 3 : 0;
        if (level == 0) return (0, "");
        var text = string.Join(" ", new TextRange(p.ContentStart, p.ContentEnd).Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length is 0 or > 160 || text[0] is OpenBox or DoneBox) return (0, "");
        return (level, text);
    }

    private static void CollectRuns(InlineCollection inlines, List<Run> runs)
    {
        foreach (var inline in inlines)
        {
            if (inline is Run r) runs.Add(r);
            else if (inline is Span span) CollectRuns(span.Inlines, runs);
        }
    }

    private ScrollViewer? Scroller => _scroller ??= Rtb.Template?.FindName("PART_ContentHost", Rtb) as ScrollViewer;

    private void UpdateOutlineShown()
    {
        var sv = Scroller;
        bool longText = sv != null && sv.ExtentHeight > sv.ViewportHeight + 1;
        bool can = ShowOutline && OutlineHeadings.Count >= 2 && longText, beside = can && ActualWidth >= OutlineMinWidth;
        var pane = beside ? Visibility.Visible : Visibility.Collapsed;
        var button = can && !beside ? Visibility.Visible : Visibility.Collapsed;
        if (button != Visibility.Visible) OutlinePopup.IsOpen = false;
        if (OutlinePane.Visibility == pane && OutlineButton.Visibility == button) return;
        OutlinePane.Visibility = pane;
        OutlineButton.Visibility = button;
        if (can) UpdateCurrentHeading();
    }

    /// <summary>The Outline button: the headings in a popup, its right edge under the button's.</summary>
    private void OnOutlineButton(object sender, RoutedEventArgs e) => OpenOutlinePopup(!OutlinePopup.IsOpen);

    public void OpenOutlinePopup(bool open = true)
    {
        if (open)
        {
            UpdateCurrentHeading();
            OutlinePopup.HorizontalOffset = OutlineButton.ActualWidth - 296;
        }
        OutlinePopup.IsOpen = open && IsOutlineButtonShown;
    }

    private void OnOutlineScroll(object sender, ScrollChangedEventArgs e)
    {
        if (!ShowOutline || e.OriginalSource != Scroller) return;
        if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0 || e.ViewportWidthChange != 0)
        {
            // the text moved under the heading jumped to (typed into, wider or narrower): where you are is read again
            if (e.ExtentHeightChange != 0 || e.ViewportWidthChange != 0) _jumped = null;
            UpdateOutlineShown();
        }
        UpdateCurrentHeading();
    }

    private bool _currentQueued;

    /// <summary>Where you are, a moment later — the text's positions weren't ready.</summary>
    private void QueueCurrentHeading()
    {
        if (_currentQueued) return;
        _currentQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _currentQueued = false;
            UpdateCurrentHeading();
        });
    }

    /// <summary>Marks where you are: the last heading at or above the top of the text shown (none above the first heading).</summary>
    private void UpdateCurrentHeading()
    {
        if (!IsOutlineShown && !IsOutlineButtonShown || OutlineHeadings.Count == 0) return;
        OutlineEntry? current = null;
        var sv = Scroller;
        if (_jumped != null && sv != null && Math.Abs(sv.VerticalOffset - _jumpedOffset) < 1 && OutlineHeadings.Contains(_jumped)) current = _jumped;
        else
        {
            _jumped = null;
            double line = Rtb.Padding.Top + 28;
            foreach (var entry in OutlineHeadings)
            {
                if (!InDocument(entry.Paragraph)) continue;
                var rect = entry.Paragraph.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                if (rect.IsEmpty)
                {
                    // not laid out yet: once it is
                    QueueCurrentHeading();
                    return;
                }
                if (rect.Top > line) break;
                current = entry;
            }
        }
        foreach (var entry in OutlineHeadings) entry.IsCurrent = ReferenceEquals(entry, current);
    }

    private bool InDocument(TextElement element) => element.ContentStart.IsInSameDocument(Rtb.Document.ContentStart);

    /// <summary>Jumps to a heading: it goes to the top of the text shown, with the caret at its start.</summary>
    public void GoToHeading(OutlineEntry entry)
    {
        if (!InDocument(entry.Paragraph)) return;
        Rtb.Focus();
        Rtb.CaretPosition = entry.Paragraph.ContentStart;
        var sv = Scroller;
        if (sv == null) return;
        // (at once, not a moment later: a later scroll would undo one made in the meantime)
        Rtb.UpdateLayout();
        var rect = entry.Paragraph.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        if (rect.IsEmpty)
        {
            entry.Paragraph.BringIntoView();
            return;
        }
        double target = Math.Clamp(sv.VerticalOffset + rect.Top - Rtb.Padding.Top - 6, 0, sv.ScrollableHeight);
        _jumped = entry;
        _jumpedOffset = target;
        sv.ScrollToVerticalOffset(target);
        foreach (var e in OutlineHeadings) e.IsCurrent = ReferenceEquals(e, entry);
    }

    private void OnOutlineClick(object sender, RoutedEventArgs e)
    {
        OutlinePopup.IsOpen = false;
        if ((sender as FrameworkElement)?.Tag is OutlineEntry entry) GoToHeading(entry);
    }

    private void OnHideOutline(object sender, RoutedEventArgs e)
    {
        OutlinePopup.IsOpen = false;
        SetCurrentValue(ShowOutlineProperty, false);
    }
}
