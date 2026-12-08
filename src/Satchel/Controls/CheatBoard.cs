using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.TextFormatting;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel.Controls;

/// <summary>2.0.0 Highlights: a row of the board with its card (its sheet) — what its menu acts on.</summary>
public sealed record CheatRowAt(CheatSectionView Section, CheatRow Row);

/// <summary>
/// A cheat sheet drawn by itself (1.5.17): cards in columns, their rows with keycaps, code and words. A row used to be some sixty
/// elements, so a sheet of 180 rows took over a second to show; here a card is two, only the cards in sight exist, and a row's
/// texts are laid out once and kept as drawings. Put it in a ScrollViewer. Hover marks a row, a click (or Enter) copies its left
/// side, the arrow keys walk through the rows, the words searched for are marked.
/// </summary>
public sealed class CheatBoard : FrameworkElement
{
    private const double PadX = 12, PadTop = 10, PadBottom = 8, RowPadX = 6, RowPadY = 4, Gap = 12, TitleGap = 6;

    // ----- what it shows -----

    public static readonly DependencyProperty SectionsProperty = DependencyProperty.Register(nameof(Sections), typeof(IReadOnlyList<CheatSectionView>), typeof(CheatBoard),
        new FrameworkPropertyMetadata(null, (d, _) => ((CheatBoard)d).OnSections()));

    /// <summary>The words searched for (marked in the rows).</summary>
    public static readonly DependencyProperty TermsProperty = DependencyProperty.Register(nameof(Terms), typeof(IReadOnlyList<string>), typeof(CheatBoard),
        new FrameworkPropertyMetadata(null, (d, _) => ((CheatBoard)d).OnTerms()));

    public static readonly DependencyProperty MinColumnWidthProperty = DependencyProperty.Register(nameof(MinColumnWidth), typeof(double), typeof(CheatBoard),
        new FrameworkPropertyMetadata(330.0, (d, _) => ((CheatBoard)d).Relayout()));

    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(nameof(Spacing), typeof(double), typeof(CheatBoard),
        new FrameworkPropertyMetadata(14.0, (d, _) => ((CheatBoard)d).Relayout()));

    /// <summary>Copies a row (it gets the <see cref="CheatRow"/>); null = the rows are only for reading.</summary>
    public static readonly DependencyProperty CopyCommandProperty = DependencyProperty.Register(nameof(CopyCommand), typeof(ICommand), typeof(CheatBoard));

    /// <summary>A card's name was clicked (searching every sheet: opens its sheet).</summary>
    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(nameof(OpenCommand), typeof(ICommand), typeof(CheatBoard));

    /// <summary>2.0.0 Highlights: the rows marked for Highlights ("sheet id \u0001 line"): a mark at their left. Null: rows can't be marked.</summary>
    public static readonly DependencyProperty MarksProperty = DependencyProperty.Register(nameof(Marks), typeof(IReadOnlySet<string>), typeof(CheatBoard),
        new FrameworkPropertyMetadata(null, (d, _) => ((CheatBoard)d).OnMarks()));

    private static readonly DependencyPropertyKey MenuRowKey = DependencyProperty.RegisterReadOnly(nameof(MenuRow), typeof(CheatRow), typeof(CheatBoard), new PropertyMetadata(null));
    /// <summary>The row its menu was opened on.</summary>
    public static readonly DependencyProperty MenuRowProperty = MenuRowKey.DependencyProperty;

    private static readonly DependencyPropertyKey MenuAtKey = DependencyProperty.RegisterReadOnly(nameof(MenuAt), typeof(CheatRowAt), typeof(CheatBoard), new PropertyMetadata(null));
    /// <summary>2.0.0: the row its menu was opened on, with its card (its sheet).</summary>
    public static readonly DependencyProperty MenuAtProperty = MenuAtKey.DependencyProperty;

    private static readonly DependencyPropertyKey MenuMarkKey = DependencyProperty.RegisterReadOnly(nameof(MenuMark), typeof(string), typeof(CheatBoard), new PropertyMetadata(""));
    /// <summary>2.0.0: "mark" or "unmark" for the row its menu was opened on; "" when it can't be (Satchel's own sheet, a ready-made one, Highlights hidden).</summary>
    public static readonly DependencyProperty MenuMarkProperty = MenuMarkKey.DependencyProperty;

    public IReadOnlyList<CheatSectionView>? Sections { get => (IReadOnlyList<CheatSectionView>?)GetValue(SectionsProperty); set => SetValue(SectionsProperty, value); }
    public IReadOnlyList<string>? Terms { get => (IReadOnlyList<string>?)GetValue(TermsProperty); set => SetValue(TermsProperty, value); }
    public double MinColumnWidth { get => (double)GetValue(MinColumnWidthProperty); set => SetValue(MinColumnWidthProperty, value); }
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    public ICommand? CopyCommand { get => (ICommand?)GetValue(CopyCommandProperty); set => SetValue(CopyCommandProperty, value); }
    public ICommand? OpenCommand { get => (ICommand?)GetValue(OpenCommandProperty); set => SetValue(OpenCommandProperty, value); }
    public IReadOnlySet<string>? Marks { get => (IReadOnlySet<string>?)GetValue(MarksProperty); set => SetValue(MarksProperty, value); }
    public CheatRowAt? MenuAt => (CheatRowAt?)GetValue(MenuAtProperty);
    public string MenuMark => (string)GetValue(MenuMarkProperty);
    public CheatRow? MenuRow => (CheatRow?)GetValue(MenuRowProperty);

    /// <summary>The arrow keys went up from the first row (the page puts the cursor back in its search box).</summary>
    public event Action? LeftAtTop;

    // ----- the cards -----

    /// <summary>Where a row goes in its card (from the card's inner top left).</summary>
    private sealed class RowPlace
    {
        public required CheatRow Row;
        public required RowText Text;
        public double Y, Height;
        public double LeftY, LeftRoom, RightX, RightY, RightRoom;
    }

    private sealed class Card
    {
        public required CheatSectionView Section;
        public List<RowPlace> Rows = [];
        public Block? Title;
        public string TitleText = "";
        public int TitleVersion = -1;
        public double Height, Inner = -1, ContentTop;
        public int Version = -1, Column;
        public Rect Bounds;
        public Point? Placed;
        public CardView? View;
        public bool IsNew = true, IsDirty = true;
#if DEBUG
        /// <summary>Tests: its rows drawn with their Highlights mark, the last time it was drawn.</summary>
        public int MarkedDrawn;
#endif
        /// <summary>The part of it that's drawn: all of it, or of a card much taller than what's in sight the rows near that.</summary>
        public double DrawnFrom, DrawnTo;
    }

    /// <summary>A card on screen; used again for another card when its own goes out of sight.</summary>
    private sealed class CardView : Border
    {
        public CardView(CheatBoard board)
        {
            Body = new Body(board);
            Child = Body;
            IsHitTestVisible = false;
            Padding = new Thickness(PadX, PadTop, PadX, PadBottom);
            SetResourceReference(StyleProperty, "Card");
        }

        public Body Body { get; }
    }

    /// <summary>A card's inside: draws its name and rows.</summary>
    private sealed class Body(CheatBoard board) : FrameworkElement
    {
        public Card? Card;

        protected override void OnRender(DrawingContext dc)
        {
            if (Card == null) return;
#if DEBUG
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
            board.Draw(dc, Card);
#if DEBUG
            Cost.Draw += Since(t0);
            Cost.Cards++;
#endif
        }
    }

    /// <summary>Over the cards: the row under the mouse, the row the keyboard is on.</summary>
    private sealed class Overlay(CheatBoard board) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => board.DrawOverlay(dc);
    }

    private readonly List<Card> _cards = [];
    private readonly List<Visual> _visuals = [];
    private readonly Stack<CardView> _pool = new();
    private readonly Overlay _overlay;
    private readonly Border _flash;
    private int _version, _placedColumns;
    private bool _stale = true, _glide, _enter;
    /// <summary>What's being laid out will be seen: its drawing is made along with its size.</summary>
    private bool _near = true;
    private double _laidWidth = -1, _height;
    private double _realFrom, _realTo = -1;
    private ScrollViewer? _scroll;

    /// <summary>The last layout (tests): columns, a card's width, the cards and how many of them exist as elements.</summary>
    public int Columns { get; private set; } = 1;
    public double ColumnWidth { get; private set; }
    public int CardCount => _cards.Count;
    public int RealizedCount => _cards.Count(c => c.View != null);

#if DEBUG
    /// <summary>What laying out texts takes, by step (the timing probe).</summary>
    internal string Micro(IReadOnlyList<string> texts)
    {
        var formatter = TextFormatter.Create(TextOptions.GetTextFormattingMode(this));
        var usual = StyleOf(Look.Words, false, false, false);
        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        string Run(string what, Action<string> act)
        {
            foreach (var x in texts.Take(20)) act(x);
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            foreach (var x in texts) act(x);
            return $"{what} {Since(t0) / texts.Count * 1000:0} µs; ";
        }
        var typeface = usual.Typeface;
        return Run("format", x => formatter.FormatLine(new Source(x, [(x.Length, usual, null)], ppd), 0, 0, new Paragraph(usual, TextWrapping.NoWrap), null).Dispose())
               + Run("FormattedText size", x => _ = new FormattedText(x, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 14, Brushes.Black, ppd).Width)
               + Run("FormattedText drawn", x => Paint(dc => dc.DrawText(new FormattedText(x, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 14, Brushes.Black, ppd), new Point(0, 0))))
               + Run("wrapped format + draw", x => Lay(x, Look.Words, [], 120, false, [], true))
               + Run("wrapped format", x => Lay(x, Look.Words, [], 120, false, [], false))
               + Run("Lay", x => Lay(x, Look.Words, [], 0, false, [], true));
    }

    /// <summary>What the board's own work took (the timing probe).</summary>
    internal static (double Layout, double Realize, double Draw, int Cards, int Texts) Cost;
    /// <summary>Tests: rows drawn with their Highlights mark.</summary>
    private static double Since(long from) => System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds;
#endif

    public CheatBoard()
    {
        Focusable = true;
        FocusVisualStyle = null;
        _overlay = new Overlay(this) { IsHitTestVisible = false };
        _flash = new Border { IsHitTestVisible = false, Opacity = 0 };
        _flash.SetResourceReference(Border.BackgroundProperty, "AccentSubtleStrongBrush");
        _flash.SetResourceReference(Border.CornerRadiusProperty, "RadiusSmall");
        _visuals.Add(_flash);
        _visuals.Add(_overlay);
        AddVisualChild(_flash);
        AddVisualChild(_overlay);
        // out of sight (another tab, the other half of editing) it waits: laid out when it's seen again
        IsVisibleChanged += (_, _) => { if (IsVisible) InvalidateMeasure(); };
        Loaded += (_, _) =>
        {
            ThemeState.Instance.PropertyChanged -= OnTheme;
            ThemeState.Instance.PropertyChanged += OnTheme;
            FindScroll();
        };
        Unloaded += (_, _) =>
        {
            ThemeState.Instance.PropertyChanged -= OnTheme;
            if (_scroll != null) _scroll.ScrollChanged -= OnScrolled;
            _scroll = null;
        };
    }

    protected override int VisualChildrenCount => _visuals.Count;
    protected override Visual GetVisualChild(int index) => _visuals[index];
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(CheatBoard board) : FrameworkElementAutomationPeer(board)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Document;
        protected override string GetClassNameCore() => nameof(CheatBoard);
        protected override string GetNameCore() => board._current is { } at ? at.Place.Row.Line : $"Cheat sheet, {board._cards.Sum(c => c.Rows.Count)} lines";
    }

    /// <summary>A card's element: one that isn't used, or a new one (the overlay and the flash stay on top).</summary>
    private CardView TakeView(Card card)
    {
        CardView view;
        if (_pool.Count > 0)
        {
            view = _pool.Pop();
            view.BeginAnimation(OpacityProperty, null);
            view.Opacity = 1;
            view.RenderTransform = Transform.Identity;
            view.Visibility = Visibility.Visible;
        }
        else
        {
            view = new CardView(this);
            _visuals.Insert(_visuals.IndexOf(_flash), view);
            AddVisualChild(view);
        }
        view.Body.Card = card;
        card.IsDirty = true;
        return view;
    }

    private void Release(Card card)
    {
        if (card.View is not { } view) return;
        card.View = null;
        view.Body.Card = null;
        if (_pool.Count < 60)
        {
            view.Visibility = Visibility.Collapsed;
            _pool.Push(view);
            return;
        }
        _visuals.Remove(view);
        RemoveVisualChild(view);
    }

    private void OnTheme(object? sender, PropertyChangedEventArgs e) => Reset();

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Reset();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_texts != null && (e.Property == TextElement.FontFamilyProperty || e.Property == TextElement.FontSizeProperty)) Reset();
    }

    /// <summary>Other colours, letters or scaling: every text is made again.</summary>
    private void Reset()
    {
        _texts.Clear();
        _caps.Clear();
        _styles.Clear();
        _chipTexts.Clear();
        _mark = null;
        _formatter = null;
        _mono = null;
        _size = 0;
        _version++;
        Relayout();
        _overlay?.InvalidateVisual();
    }

    private void Relayout()
    {
        _stale = true;
        InvalidateMeasure();
    }

    private void OnTerms()
    {
        // (a single letter is everywhere: marks start with two)
        _terms = Terms?.Where(q => q.Length > 1).ToArray() ?? [];
        _termsKey = string.Join('\u0001', _terms);
        foreach (var c in _cards) c.IsDirty = true;
        InvalidateMeasure();
    }

    private IReadOnlySet<string>? _marks;

    /// <summary>2.0.0 Highlights: rows marked or not any more — the cards in sight drawn again.</summary>
    private void OnMarks()
    {
        _marks = Marks;
        foreach (var c in _cards) c.IsDirty = true;
        InvalidateMeasure();
    }

#if DEBUG
    /// <summary>Tests: the rows drawn with their Highlights mark, as the cards in sight were drawn last.</summary>
    internal int MarkedShown => _cards.Where(c => c.View != null).Sum(c => c.MarkedDrawn);
#endif

    /// <summary>A row of a sheet of yours marked for Highlights.</summary>
    private bool IsMarked(CheatSectionView section, CheatRow row) =>
        _marks != null && section.Owner is { Id: > 0 } sheet && _marks.Contains(HighlightMath.RowKey(sheet.Id, row.Line));

    private void OnSections()
    {
        var wanted = Sections ?? [];
        var old = new Dictionary<string, Card>(_cards.Count);
        var gone = new List<Card>();
        foreach (var c in _cards)
            if (!old.TryAdd(c.Section.Key, c)) gone.Add(c);
        var cards = new List<Card>(wanted.Count);
        bool kept = false;
        foreach (var section in wanted)
        {
            if (old.Remove(section.Key, out var card))
            {
                kept = true;
                if (!ReferenceEquals(card.Section, section))
                {
                    var was = card.Section;
                    if ((!ReferenceEquals(was.Rows, section.Rows) && !was.Rows.SequenceEqual(section.Rows)) || (!ReferenceEquals(was.All, section.All) && !was.All.SequenceEqual(section.All)) || was.Heading != section.Heading) card.Version = -1;
                    card.Section = section;
                }
                card.IsNew = false;
            }
            else card = new Card { Section = section };
            cards.Add(card);
        }
        foreach (var c in gone.Concat(old.Values)) Release(c);
        _cards.Clear();
        _cards.AddRange(cards);
        if (_texts.Count > 8000) _texts.Clear();
        _hover = _pressed = null;
        _hoverTitle = null;
        if (_current is { } at && !_cards.Contains(at.Card)) _current = null;
        // another sheet comes in; a search rearranges what there is
        _enter = !kept && Terms is not { Count: > 0 };
        _glide = kept;
        Relayout();
        _overlay.InvalidateVisual();
        if (UIElementAutomationPeer.FromElement(this) is { } peer) peer.InvalidatePeer();
    }

    // ----- layout -----

    private void Layout(double width)
    {
        if (!_stale && Math.Abs(width - _laidWidth) < 0.5) return;
        _stale = false;
        _laidWidth = width;
        Columns = Math.Max(1, (int)((width + Spacing) / (MinColumnWidth + Spacing)));
        ColumnWidth = Math.Max(60, Math.Floor((width - Spacing * (Columns - 1)) / Columns));
        double inner = Math.Max(40, ColumnWidth - 2 * PadX - 2);
        var tops = new double[Columns];
        var (from, to) = InSight();
        double ahead = (to - from) * 0.5;
        foreach (var card in _cards)
        {
            double place = tops.Min();
            _near = place <= to + ahead && place >= from - 600;
            LayoutCard(card, inner);
            int best = 0;
            for (int c = 1; c < Columns; c++)
                if (tops[c] < tops[best] - 0.5) best = c;
            card.Column = best;
            card.Bounds = new Rect(best * (ColumnWidth + Spacing), tops[best], ColumnWidth, card.Height);
            tops[best] += card.Height + Spacing;
        }
        _height = _cards.Count == 0 ? 0 : tops.Max() - Spacing;
    }

    private void LayoutCard(Card card, double inner)
    {
        if (card.Version == _version && Math.Abs(card.Inner - inner) < 0.01) return;
        card.Version = _version;
        card.Inner = inner;
        card.IsDirty = true;
        var section = card.Section;
        double y = 0;
        if (section.HasTitle)
        {
            if (card.Title == null || card.TitleText != section.Heading || card.TitleVersion != _version) (card.Title, card.TitleText, card.TitleVersion) = (new Block(this, section.Heading, Look.Title, []), section.Heading, _version);
            y = Math.Ceiling(card.Title.In(Math.Max(20, inner - 2 * RowPadX), oneLine: true).Height) + TitleGap;
        }
        else card.Title = null;
        card.ContentTop = y;
        double room = inner - 2 * RowPadX;
        // the left column is as wide as the widest left side that leaves half of the card to the words; a longer one gets its
        // words below it. Rows that don't match a search count too, so the columns don't jump while typing.
        double half = Math.Floor(room * 0.5), left = 0;
        foreach (var r in section.All)
        {
            if (r.IsNote || r.Right.Length == 0) continue;
            double w = TextOf(r).LeftWidth;
            if (w <= half) left = Math.Max(left, w);
        }
        card.Rows = new List<RowPlace>(section.Rows.Count);
        foreach (var row in section.Rows)
        {
            var text = TextOf(row);
            var place = new RowPlace { Row = row, Text = text, Y = y };
            if (row.IsNote)
            {
                place.RightX = RowPadX;
                place.RightY = 2;
                place.RightRoom = room;
                place.Height = Math.Ceiling(text.Right?.In(room).Height ?? 0) + 6;
            }
            else if (text.Right == null)
            {
                place.LeftY = RowPadY;
                place.LeftRoom = room;
                place.Height = Math.Ceiling(text.LeftHeightIn(room)) + 2 * RowPadY;
            }
            else if (text.LeftWidth <= half)
            {
                place.LeftRoom = left;
                place.RightX = RowPadX + left + Gap;
                place.RightRoom = Math.Max(20, room - left - Gap);
                var right = text.Right.In(place.RightRoom);
                double line = Math.Max(text.LeftBaseline, right.Baseline);
                place.LeftY = RowPadY + line - text.LeftBaseline;
                place.RightY = RowPadY + line - right.Baseline;
                place.Height = Math.Ceiling(Math.Max(place.LeftY + text.LeftHeight, place.RightY + right.Height)) + RowPadY;
            }
            else
            {
                double indent = row.IsCommand ? 6 : 0;
                place.LeftRoom = room;
                place.LeftY = RowPadY;
                place.RightX = RowPadX + indent;
                place.RightRoom = Math.Max(20, room - indent);
                place.RightY = RowPadY + Math.Ceiling(text.LeftHeightIn(room)) + 2;
                place.Height = Math.Ceiling(place.RightY + text.Right.In(place.RightRoom).Height) + RowPadY;
            }
            y += place.Height;
            card.Rows.Add(place);
        }
        card.Height = Math.Ceiling(y) + PadTop + PadBottom + 2;
    }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 900 : Math.Max(0, available.Width);
        if (!IsVisible && _laidWidth >= 0) return new Size(width, _height);
#if DEBUG
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        Layout(width);
#if DEBUG
        Cost.Layout += Since(t0);
        t0 = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        Realize();
#if DEBUG
        Cost.Realize += Since(t0);
#endif
        _overlay.Measure(new Size(width, _height));
        return new Size(width, _height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        // out of sight and changed since: laid out when it's seen
        if (_stale) return final;
        bool enter = Anim.Enabled && _enter, glide = Anim.Enabled && (_glide || (_placedColumns != Columns && _placedColumns > 0));
        _enter = _glide = false;
        _placedColumns = Columns;
        int entering = 0;
        foreach (var card in _cards)
        {
            if (card.View is { } view)
            {
                view.Arrange(card.Bounds);
                if (enter && card.IsNew)
                {
                    // the cards of another sheet fade in, one after another
                    double delay = Math.Min(entering++ * 16, 160);
                    view.Opacity = 0;
                    view.BeginAnimation(OpacityProperty, Anim.To(1, 170, Anim.EaseOut, 0, delay));
                    Shift(view).BeginAnimation(TranslateTransform.YProperty, Anim.To(0, 260, Anim.EaseOutQuint, 10, delay));
                }
                else if (card.Placed is { } was && was != card.Bounds.TopLeft)
                {
                    bool seen = was.Y + card.Height >= _realFrom && was.Y <= _realTo;
                    if (glide && seen)
                    {
                        var shift = Shift(view);
                        shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(was.X + shift.X - card.Bounds.X, 0, Anim.Ms(240)) { EasingFunction = Anim.EaseOutQuint });
                        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(was.Y + shift.Y - card.Bounds.Y, 0, Anim.Ms(240)) { EasingFunction = Anim.EaseOutQuint });
                    }
                    else if (view.RenderTransform is TranslateTransform { IsFrozen: false, HasAnimatedProperties: true } still)
                    {
                        // moved along with the window: a glide still running from its old place ends
                        still.BeginAnimation(TranslateTransform.XProperty, null);
                        still.BeginAnimation(TranslateTransform.YProperty, null);
                    }
                }
            }
            card.Placed = card.Bounds.TopLeft;
            card.IsNew = false;
        }
        _overlay.Arrange(new Rect(0, 0, final.Width, Math.Max(final.Height, _height)));
        _flash.Arrange(_flashAt);
        return final;
    }

    private static TranslateTransform Shift(UIElement element)
    {
        if (element.RenderTransform is TranslateTransform { IsFrozen: false } t) return t;
        var shift = new TranslateTransform();
        element.RenderTransform = shift;
        return shift;
    }

    // ----- only what's in sight exists -----

    private void FindScroll()
    {
        ScrollViewer? found = null;
        for (DependencyObject? p = VisualTreeHelper.GetParent(this); p != null && found == null; p = VisualTreeHelper.GetParent(p)) found = p as ScrollViewer;
        if (ReferenceEquals(found, _scroll)) return;
        if (_scroll != null) _scroll.ScrollChanged -= OnScrolled;
        _scroll = found;
        if (_scroll != null) _scroll.ScrollChanged += OnScrolled;
        InvalidateMeasure();
    }

    /// <summary>The part of the board that's in sight.</summary>
    private (double From, double To) InSight()
    {
        if (_scroll is not { ViewportHeight: > 0 } scroll || !scroll.IsAncestorOf(this)) return (0, 1600);
        try
        {
            double top = scroll.TranslatePoint(new Point(0, 0), this).Y;
            return (top, top + scroll.ViewportHeight);
        }
        catch (InvalidOperationException) { return (0, 1600); }
    }

    private void OnScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange == 0 && e.ViewportHeightChange == 0 && e.ExtentHeightChange == 0) return;
        var (from, to) = InSight();
        if (from < _realFrom || to > _realTo) InvalidateMeasure();
    }

    private void Realize()
    {
        if (_scroll == null && IsLoaded) FindScroll();
        var (from, to) = InSight();
        double margin = Math.Max(160, (to - from) * 0.25);
        // a board that got shorter than where it's scrolled to: then its end is what's seen
        double top = Math.Max(0, Math.Min(from, _height - (to - from)));
        (_realFrom, _realTo) = (Math.Min(from, top) - margin, Math.Max(to, top + (to - from)) + margin);
        // what's out of sight gives its element to what comes into sight
        foreach (var card in _cards)
            if (card.View != null && (card.Bounds.Bottom < _realFrom || card.Bounds.Top > _realTo)) Release(card);
        foreach (var card in _cards)
        {
            if (card.Bounds.Bottom < _realFrom || card.Bounds.Top > _realTo) continue;
            card.View ??= TakeView(card);
            card.View.Measure(card.Bounds.Size);
            bool tall = card.Height > (to - from) * 2;
            double drawFrom = tall ? Math.Max(0, _realFrom - card.Bounds.Y) : 0, drawTo = tall ? Math.Min(card.Height, _realTo - card.Bounds.Y) : card.Height;
            if (!card.IsDirty && drawFrom >= card.DrawnFrom - 0.5 && drawTo <= card.DrawnTo + 0.5) continue;
            card.IsDirty = false;
            // (a little more than needed, so the next scroll doesn't draw it again)
            (card.DrawnFrom, card.DrawnTo) = tall ? (drawFrom - margin, drawTo + margin) : (0, card.Height);
            card.View.Body.InvalidateVisual();
        }
    }

    // ----- texts -----

    /// <summary>How a text looks.</summary>
    private enum Look { Term, Command, Words, Note, Title, Key, Between, WordCode, NoteCode }

    private sealed class RunStyle(Typeface typeface, double size, Brush brush, Brush? back, CultureInfo culture) : TextRunProperties
    {
        public override Typeface Typeface => typeface;
        public override double FontRenderingEmSize => size;
        public override double FontHintingEmSize => size;
        public override TextDecorationCollection? TextDecorations => null;
        public override Brush ForegroundBrush => brush;
        public override Brush? BackgroundBrush => back;
        public override CultureInfo CultureInfo => culture;
        public override TextEffectCollection? TextEffects => null;
    }

    private sealed class Paragraph(TextRunProperties style, TextWrapping wrapping) : TextParagraphProperties
    {
        public override FlowDirection FlowDirection => FlowDirection.LeftToRight;
        public override TextAlignment TextAlignment => TextAlignment.Left;
        public override double LineHeight => 0;
        public override bool FirstLineInParagraph => false;
        public override TextRunProperties DefaultTextRunProperties => style;
        public override TextWrapping TextWrapping => wrapping;
        public override TextMarkerProperties? TextMarkerProperties => null;
        public override double Indent => 0;
    }

    /// <summary>Code among words: a chip in one piece (a line doesn't break inside "--no-chrome" or "/doctor").</summary>
    private sealed class Chip(Laid inner, string text, int start, int length, RunStyle style, Brush back, LineBreakCondition before, LineBreakCondition after) : TextEmbeddedObject
    {
        public const double Pad = 3;
        private double Width => inner.Width + 2 * Pad;

        public override CharacterBufferReference CharacterBufferReference => new(text, start);
        public override int Length => length;
        public override TextRunProperties Properties => style;
        public override LineBreakCondition BreakBefore => before;
        public override LineBreakCondition BreakAfter => after;
        public override bool HasFixedSize => true;
        public override TextEmbeddedObjectMetrics Format(double remainingParagraphWidth) => new(Width, inner.Height, inner.Baseline);
        public override Rect ComputeBoundingBox(bool rightToLeft, bool sideways) => new(0, -inner.Baseline, Width, inner.Height);

        public override void Draw(DrawingContext dc, Point origin, bool rightToLeft, bool sideways)
        {
            double top = origin.Y - inner.Baseline;
            dc.DrawRoundedRectangle(back, null, new Rect(origin.X, top - 0.5, Width, inner.Height + 1), 4, 4);
            Put(dc, inner.Drawing!, origin.X + Pad, top);
        }
    }

    /// <summary>A text in runs: its own look, code and bold in it, the words searched for marked.</summary>
    private sealed class Source : TextSource
    {
        private readonly string _text;
        private readonly List<(int End, TextRunProperties Style, Chip? Chip)> _runs;

        public Source(string text, List<(int End, TextRunProperties Style, Chip? Chip)> runs, double pixelsPerDip)
        {
            _text = text;
            _runs = runs;
            PixelsPerDip = pixelsPerDip;
        }

        public override TextRun GetTextRun(int index)
        {
            if (index >= _text.Length) return new TextEndOfParagraph(1);
            foreach (var (end, style, chip) in _runs)
                if (index < end) return chip ?? (TextRun)new TextCharacters(_text, index, end - index, style);
            return new TextEndOfParagraph(1);
        }

        public override TextSpan<CultureSpecificCharacterBufferRange> GetPrecedingText(int limit) =>
            new(limit, new CultureSpecificCharacterBufferRange(CultureInfo.CurrentUICulture, new CharacterBufferRange(_text, 0, limit)));

        public override int GetTextEffectCharacterIndexFromTextSourceCharacterIndex(int index) => index;
    }

    /// <summary>A text laid out in a room: its size, and its drawing from its top left (only made for what comes into sight).</summary>
    private sealed record Laid(Drawing? Drawing, double Width, double Height, double Baseline);

    /// <summary>
    /// A text of a row, laid out once: one that fits on a line is the same at every width, a longer one is laid out again only when
    /// its room changes, and with marks when the words searched for are in it.
    /// </summary>
    private sealed class Block(CheatBoard board, string text, Look look, IReadOnlyList<CheatSpan> spans)
    {
        private Laid? _line, _wrapped, _marked;
        private double _wrappedFor = -1, _markedFor = -1;
        private string _markedKey = "";

        private Laid Line => _line ??= board.Lay(text, look, spans, 0, false, [], board._near);

        /// <summary>On one line.</summary>
        public double Width => Line.Width;
        public double Height => Line.Height;
        public double Baseline => _line?.Baseline ?? _wrapped?.Baseline ?? Line.Baseline;

        private bool FitsOn(double room) => _line != null ? _line.Width <= room + 0.5
            // (so many letters that it can't be on one line: that line needn't be tried)
            : text.Length * board.SizeOf(look) * 0.36 <= room && Line.Width <= room + 0.5;

        private static double Step(double room, bool oneLine) => oneLine ? room : Math.Max(20, Math.Floor(room / 4) * 4);

        private Laid Wrapped(double room, bool oneLine, bool draw)
        {
            // widths in steps of four: a window being resized by a few pixels doesn't lay every text out again
            room = Step(room, oneLine);
            if (_wrapped == null || Math.Abs(room - _wrappedFor) > 0.01 || (draw && _wrapped.Drawing == null))
            {
                _wrapped = board.Lay(text, look, spans, room, oneLine, [], draw);
                _wrappedFor = room;
            }
            return _wrapped;
        }

        /// <summary>Its size in a room.</summary>
        public Laid In(double room, bool oneLine = false) => FitsOn(room) ? Line : Wrapped(room, oneLine, board._near);

        /// <summary>Its drawing in a room, with the words searched for marked (the same size).</summary>
        public (Drawing Drawing, double Height) Drawn(double room, bool oneLine = false)
        {
            bool fits = FitsOn(room);
            if (board._terms.Length > 0 && board._terms.Any(q => text.Contains(q, StringComparison.OrdinalIgnoreCase)))
            {
                double width = fits ? 0 : Step(room, oneLine);
                if (_marked == null || Math.Abs(width - _markedFor) > 0.01 || _markedKey != board._termsKey)
                {
                    _marked = board.Lay(text, look, spans, width, oneLine, board._terms, true);
                    (_markedFor, _markedKey) = (width, board._termsKey);
                }
                return (_marked.Drawing!, _marked.Height);
            }
            if (fits)
            {
                if (_line!.Drawing == null) _line = board.Lay(text, look, spans, 0, false, [], true);
                return (_line.Drawing!, _line.Height);
            }
            var laid = Wrapped(room, oneLine, true);
            return (laid.Drawing!, laid.Height);
        }
    }

    /// <summary>A keycap (or the word between two), drawn from its top left.</summary>
    private sealed record Cap(string Label, bool IsSeparator, double Width, double Height, double Baseline, Drawing Drawing);

    /// <summary>A row's texts (the same words in any card share them).</summary>
    private sealed class RowText
    {
        public Cap[] Caps = [];
        public Block? Left, Right;
        /// <summary>The left side on one line (a chip's padding included), its height and where its words' baseline is.</summary>
        public double LeftWidth, LeftHeight, LeftBaseline;
        /// <summary>The chip behind a command, and its padding on both sides together.</summary>
        public Brush? Chip;
        public double PadW, PadH;

        public double LeftHeightIn(double room) =>
            LeftWidth <= room ? LeftHeight : Left == null ? PlaceCaps(Caps, room, null).Height : Left.In(Math.Max(20, room - PadW)).Height + PadH;
    }

    private readonly Dictionary<(CheatRowKind, string, string), RowText> _texts = [];
    private readonly Dictionary<(string, bool, bool), Cap> _caps = [];
    private readonly Dictionary<(Look, bool, bool, bool), RunStyle> _styles = [];
    private TextFormatter? _formatter;
    private string[] _terms = [];
    private string _termsKey = "";
    private FontFamily? _mono;

    private Brush Find(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    private Brush? _mark;

    /// <summary>Behind the words searched for.</summary>
    private Brush MarkBrush => _mark ??= Find("SurfaceBrush") is SolidColorBrush s && Find("WarningBrush") is SolidColorBrush w
        ? ColorUtil.Brush(ColorUtil.Blend(s.Color, w.Color, ThemeState.Instance.IsDark ? 0.38 : 0.30)) : Find("WarningSubtleBrush");

    private FontFamily Mono => _mono ??= TryFindResource("MonoFont") as FontFamily ?? new FontFamily("Consolas");

    private double SizeOf(Look look) => look switch { Look.Command or Look.Note or Look.WordCode => 12, Look.NoteCode => 11, Look.Title => 14.5, Look.Key => 11.5, Look.Between => 11, _ => _size > 0 ? _size : _size = TextElement.GetFontSize(this) };
    private double _size;

    private RunStyle StyleOf(Look look, bool code, bool bold, bool marked)
    {
        var key = (look, code, bold, marked);
        if (_styles.TryGetValue(key, out var style)) return style;
        var family = TextElement.GetFontFamily(this);
        double size = TextElement.GetFontSize(this);
        var weight = bold ? FontWeights.SemiBold : FontWeights.Normal;
        var slant = FontStyles.Normal;
        Brush brush = Find("TextBrush");
        switch (look)
        {
            case Look.Term: weight = FontWeights.SemiBold; break;
            case Look.Command: (family, size) = (Mono, 12); break;
            case Look.Words: brush = Find("TextMutedBrush"); break;
            case Look.Note: (brush, size, slant) = (Find("TextMutedBrush"), 12, FontStyles.Italic); break;
            case Look.Title: (size, weight) = (14.5, FontWeights.SemiBold); break;
            case Look.Key: (size, weight) = (11.5, FontWeights.SemiBold); break;
            case Look.Between: (brush, size) = (Find("TextFaintBrush"), 11); break;
            case Look.WordCode: (family, size, brush) = (Mono, size - 2, Find("TextMutedBrush")); break;
            case Look.NoteCode: (family, size, brush) = (Mono, 11, Find("TextMutedBrush")); break;
        }
        if (code) (family, size, slant) = (Mono, look == Look.Note ? 11 : size - 2, FontStyles.Normal);
        var back = marked ? MarkBrush : code ? Find("InputBrush") : null;
        if (marked && look is Look.Words or Look.Note or Look.WordCode or Look.NoteCode) brush = Find("TextBrush");
        return _styles[key] = new RunStyle(new Typeface(family, slant, weight, FontStretches.Normal), size, brush, back, CultureInfo.CurrentCulture);
    }

    /// <summary>A text in a width (0 = on one line): its size, and its drawing when that's wanted.</summary>
    private Laid Lay(string text, Look look, IReadOnlyList<CheatSpan> spans, double width, bool oneLine, string[] terms, bool draw)
    {
        var formatter = _formatter ??= TextFormatter.Create(TextOptions.GetTextFormattingMode(this));
        var usual = StyleOf(look, false, false, false);
        List<(int, TextRunProperties, Chip?)> runs;
        if (spans.Count == 0 && terms.Length == 0) runs = [(text.Length, usual, null)];
        else
        {
            // code that fits on a line is a chip of its own
            var chips = new Dictionary<int, (int Length, Chip Chip)>();
            foreach (var s in spans)
            {
                if (!s.IsCode || s.Length <= 0 || s.Start < 0 || s.Start + s.Length > text.Length || chips.ContainsKey(s.Start)) continue;
                var inner = ChipText(text.Substring(s.Start, s.Length), look, terms);
                if (width > 0 && inner.Width + 2 * Chip.Pad > width) continue;
                int stop = s.Start + s.Length;
                bool spaceBefore = s.Start == 0 || char.IsWhiteSpace(text[s.Start - 1]), spaceAfter = stop == text.Length || char.IsWhiteSpace(text[stop]);
                chips[s.Start] = (s.Length, new Chip(inner, text, s.Start, s.Length, usual, Find("InputBrush"),
                    spaceBefore ? LineBreakCondition.BreakDesired : LineBreakCondition.BreakRestrained, spaceAfter ? LineBreakCondition.BreakDesired : LineBreakCondition.BreakRestrained));
            }
            // where the look changes: code, bold, marks
            var kinds = new byte[text.Length];
            foreach (var s in spans)
                for (int i = Math.Max(0, s.Start); i < Math.Min(text.Length, s.Start + s.Length); i++) kinds[i] |= (byte)(s.IsCode ? 1 : 2);
            foreach (var q in terms)
                for (int i = text.IndexOf(q, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(q, i + q.Length, StringComparison.OrdinalIgnoreCase))
                    for (int k = i; k < i + q.Length; k++) kinds[k] |= 4;
            runs = [];
            for (int i = 0; i < kinds.Length;)
            {
                if (chips.TryGetValue(i, out var chip))
                {
                    i += chip.Length;
                    runs.Add((i, usual, chip.Chip));
                    continue;
                }
                int end = i + 1;
                while (end < kinds.Length && kinds[end] == kinds[i] && !chips.ContainsKey(end)) end++;
                runs.Add((end, StyleOf(look, (kinds[i] & 1) != 0, (kinds[i] & 2) != 0, (kinds[i] & 4) != 0), null));
                i = end;
            }
        }
        var source = new Source(text, runs, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var paragraph = new Paragraph(usual, width > 0 && !oneLine ? TextWrapping.Wrap : TextWrapping.NoWrap);
        double y = 0, widest = 0, baseline = 0;
        var group = draw ? new DrawingGroup() : null;
        var dc = group?.Open();
        TextLineBreak? before = null;
        for (int at = 0; at < text.Length;)
        {
            var line = formatter.FormatLine(source, at, width, paragraph, before);
            if (oneLine && width > 0 && line.HasOverflowed) line = line.Collapse(new TextTrailingCharacterEllipsis(width, usual));
            if (at == 0) baseline = line.Baseline;
            if (dc != null) line.Draw(dc, new Point(0, y), InvertAxes.None);
            widest = Math.Max(widest, line.WidthIncludingTrailingWhitespace);
            y += line.Height;
            before = line.GetTextLineBreak();
            int length = line.Length;
            line.Dispose();
            if (length <= 0 || oneLine) break;
            at += length;
        }
        dc?.Close();
        if (group is { CanFreeze: true }) group.Freeze();
        return new Laid(group, widest, y, baseline);
    }

    private readonly Dictionary<(string, Look, string), Laid> _chipTexts = [];

    /// <summary>The letters of a chip (the same chip comes again and again).</summary>
    private Laid ChipText(string code, Look look, string[] terms)
    {
        bool marks = terms.Any(q => code.Contains(q, StringComparison.OrdinalIgnoreCase));
        var key = (code, look == Look.Note ? Look.NoteCode : Look.WordCode, marks ? _termsKey : "");
        if (_chipTexts.TryGetValue(key, out var laid)) return laid;
        if (_chipTexts.Count > 4000) _chipTexts.Clear();
        return _chipTexts[key] = Lay(code, key.Item2, [], 0, false, marks ? terms : [], true);
    }

    private static Drawing Paint(Action<DrawingContext> draw)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open()) draw(dc);
        if (group.CanFreeze) group.Freeze();
        return group;
    }

    private RowText TextOf(CheatRow row)
    {
        var key = (row.Kind, row.Left, row.Right);
        if (_texts.TryGetValue(key, out var text)) return text;
        text = new RowText();
#if DEBUG
        Cost.Texts++;
#endif
        switch (row.Kind)
        {
            case CheatRowKind.Keys:
                text.Caps = row.Keys.Select(k => CapOf(k.Text, k.IsSeparator)).ToArray();
                (text.LeftWidth, text.LeftHeight) = PlaceCaps(text.Caps, double.PositiveInfinity, null);
                text.LeftBaseline = text.Caps.Where(c => !c.IsSeparator).Select(c => c.Baseline).DefaultIfEmpty(0).Max();
                break;
            case CheatRowKind.Command:
                text.Left = new Block(this, row.Left, Look.Command, []);
                (text.PadW, text.PadH, text.Chip) = (12, 4, Find("InputBrush"));
                break;
            case CheatRowKind.Term:
                text.Left = new Block(this, row.Left, Look.Term, []);
                break;
        }
        if (text.Left is { } left)
        {
            text.LeftWidth = Math.Ceiling(left.Width) + text.PadW;
            text.LeftHeight = left.Height + text.PadH;
            text.LeftBaseline = left.Baseline + text.PadH / 2;
        }
        if (row.RightText.Length > 0) text.Right = new Block(this, row.RightText, row.IsNote ? Look.Note : Look.Words, row.RightSpans);
        return _texts[key] = text;
    }

    private Cap CapOf(string label, bool separator, bool marked = false)
    {
        var id = (label, separator, marked);
        if (_caps.TryGetValue(id, out var cap)) return cap;
        var text = Lay(label, separator ? Look.Between : Look.Key, [], 0, false, [], true);
        double w = Math.Ceiling(text.Width);
        if (separator) return _caps[id] = new Cap(label, true, w, Math.Ceiling(text.Height), text.Baseline, text.Drawing!);
        // a little room above and below, the cap with its thicker lower edge, the letters
        double h = Math.Ceiling(text.Height) + 7;
        Brush stroke = Find("StrokeStrongBrush"), face = marked ? MarkBrush : Find("SurfaceBrush");
        return _caps[id] = new Cap(label, false, w + 14, h, text.Baseline + 3, Paint(dc =>
        {
            dc.DrawRoundedRectangle(stroke, null, new Rect(0, 1, w + 14, h - 2), 5, 5);
            dc.DrawRoundedRectangle(face, null, new Rect(1, 2, w + 12, h - 5), 4, 4);
            Put(dc, text.Drawing!, 7, 3);
        }));
    }

    /// <summary>Keycaps in lines of a width; returns the size they take.</summary>
    private static (double Width, double Height) PlaceCaps(Cap[] caps, double room, Action<Cap, double, double, double>? draw)
    {
        double line = 0;
        foreach (var c in caps) if (!c.IsSeparator) line = Math.Max(line, c.Height);
        if (line == 0) line = 20;
        double x = 0, y = 0, width = 0;
        foreach (var c in caps)
        {
            if (x > 0 && x + c.Width > room + 0.5) { x = 0; y += line; }
            draw?.Invoke(c, x, y, line);
            x += c.Width + 3;
            width = Math.Max(width, x - 3);
        }
        return (width, y + line);
    }

    // ----- drawing -----

    private Rect RowRect(Card card, RowPlace row) => new(card.Bounds.X + 1 + PadX, card.Bounds.Y + 1 + PadTop + row.Y, card.Inner, row.Height);

    private double Radius => TryFindResource("RadiusSmall") is CornerRadius r ? r.TopLeft : 6;

    protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

    private void Draw(DrawingContext dc, Card card)
    {
#if DEBUG
        card.MarkedDrawn = 0;
#endif
        if (card.Title is { } title) Put(dc, title.Drawn(Math.Max(20, card.Inner - 2 * RowPadX), oneLine: true).Drawing, RowPadX, 0);
        foreach (var place in card.Rows)
        {
            if (place.Y + place.Height + PadTop < card.DrawnFrom || place.Y > card.DrawnTo) continue;
            var row = place.Row;
            var text = place.Text;
            // 2.0.0 Highlights: a row marked for Highlights — a mark at its left, in the card's edge
            if (_marks is { Count: > 0 } && IsMarked(card.Section, row))
            {
                dc.DrawRoundedRectangle(Find("AccentBrush"), null, new Rect(-PadX + 3, place.Y + 3, 3, Math.Max(6, place.Height - 6)), 1.5, 1.5);
#if DEBUG
                card.MarkedDrawn++;
#endif
            }
            if (row.IsKeys)
            {
                PlaceCaps(text.Caps, place.LeftRoom + 0.5, (c, x, dy, line) =>
                {
                    double top = place.Y + place.LeftY + dy;
                    var cap = c;
                    if (!c.IsSeparator)
                        foreach (var q in _terms)
                            if (c.Label.Contains(q, StringComparison.OrdinalIgnoreCase)) cap = CapOf(c.Label, false, marked: true);
                    Put(dc, cap.Drawing, Math.Round(RowPadX + x), c.IsSeparator ? Math.Round(top + (line - c.Height) / 2 - 0.5) : Math.Round(top));
                });
            }
            else if (text.Left is { } left)
            {
                var laid = left.Drawn(Math.Max(20, place.LeftRoom - text.PadW));
                double y = place.Y + place.LeftY;
                if (text.Chip != null)
                {
                    bool wraps = left.Width > Math.Max(20, place.LeftRoom - text.PadW) + 0.5;
                    dc.DrawRoundedRectangle(text.Chip, null, new Rect(RowPadX, y, wraps ? place.LeftRoom : text.LeftWidth, laid.Height + text.PadH), 5, 5);
                }
                Put(dc, laid.Drawing, RowPadX + text.PadW / 2, y + text.PadH / 2);
            }
            if (text.Right is { } right) Put(dc, right.Drawn(place.RightRoom).Drawing, place.RightX, place.Y + place.RightY);
        }
    }

    private static void Put(DrawingContext dc, Drawing drawing, double x, double y)
    {
        var shift = new TranslateTransform(x, y);
        shift.Freeze();
        dc.PushTransform(shift);
        dc.DrawDrawing(drawing);
        dc.Pop();
    }

    private void DrawOverlay(DrawingContext dc)
    {
        double r = Radius;
        if (_hover is { } h && CopyCommand != null)
            dc.DrawRoundedRectangle(Find(_pressed is { } p && ReferenceEquals(p.Place, h.Place) ? "PressedOverlayBrush" : "HoverOverlayBrush"), null, RowRect(h.Card, h.Place), r, r);
        if (_hoverTitle is { Title: { } title } over)
        {
            var line = new Rect(over.Bounds.X + 1 + PadX + RowPadX, over.Bounds.Y + 1 + PadTop + title.Baseline + 2, Math.Min(title.Width, over.Inner - 2 * RowPadX), 1);
            dc.DrawRectangle(Find("AccentBrush"), null, line);
        }
        if (_current is { } at && _ring && IsKeyboardFocused)
        {
            var rect = RowRect(at.Card, at.Place);
            rect.Inflate(-1, -1);
            dc.DrawRoundedRectangle(null, new Pen(Find("AccentBrush"), 2), rect, r, r);
        }
    }

    // ----- the mouse -----

    private readonly record struct At(Card Card, RowPlace Place);

    private At? _hover, _pressed, _current;
    private bool _ring;
    private Card? _hoverTitle;

    private Card? CardAt(Point p)
    {
        foreach (var card in _cards)
            if (card.Bounds.Contains(p)) return card;
        return null;
    }

    private At? RowAt(Point p)
    {
        if (CardAt(p) is not { } card) return null;
        double x = p.X - card.Bounds.X - 1 - PadX, y = p.Y - card.Bounds.Y - 1 - PadTop;
        if (x < 0 || x > card.Inner) return null;
        foreach (var row in card.Rows)
            if (y >= row.Y && y < row.Y + row.Height) return row.Row.IsNote ? null : new At(card, row);
        return null;
    }

    private bool CanOpen(Card? card) => card is { Section.SheetRef: not null, Title: not null } && OpenCommand != null;

    private Card? TitleAt(Point p) => CardAt(p) is { } card && CanOpen(card) && p.Y - card.Bounds.Y - 1 - PadTop is var y and >= 0 && y < card.ContentTop ? card : null;

    /// <summary>The row at a point of the board, and the middle of a row (tests).</summary>
    public CheatRow? RowUnder(Point p) => RowAt(p)?.Place.Row;

    public Point? MiddleOf(CheatRow row)
    {
        foreach (var card in _cards)
            foreach (var place in card.Rows)
                if (ReferenceEquals(place.Row, row))
                {
                    var rect = RowRect(card, place);
                    return new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
                }
        return null;
    }

    /// <summary>The row under the mouse and the row the keyboard is on (tests).</summary>
    public CheatRow? HoverRow => _hover?.Place.Row;
    public CheatRow? CurrentRow => _current?.Place.Row;
    /// <summary>Where a card is, by its name (tests).</summary>
    public Rect? CardRect(string heading) => _cards.FirstOrDefault(c => c.Section.Heading == heading)?.Bounds;

    private void SetHover(Point? p)
    {
        var row = p is { } q && CopyCommand != null ? RowAt(q) : null;
        var title = p is { } t && row == null ? TitleAt(t) : null;
        if (ReferenceEquals(row?.Place, _hover?.Place) && ReferenceEquals(title, _hoverTitle)) return;
        _hover = row;
        _hoverTitle = title;
        Cursor = row != null || title != null ? Cursors.Hand : null;
        ToolTip = row != null ? "Click to copy" : title != null ? "Open this sheet" : null;
        _overlay.InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SetHover(e.GetPosition(this));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _pressed = null;
        SetHover(null);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var p = e.GetPosition(this);
        SetHover(p);
        _pressed = CopyCommand != null ? RowAt(p) : null;
        if (_pressed is { } at) _current = at;
        if (_pressed != null) Focus();
        _ring = false;
        _overlay.InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        var p = e.GetPosition(this);
        var pressed = _pressed;
        _pressed = null;
        _overlay.InvalidateVisual();
        if (pressed is { } at && ReferenceEquals(RowAt(p)?.Place, at.Place))
        {
            e.Handled = true;
            Copy(at);
        }
        else if (pressed == null && TitleAt(p) is { } card)
        {
            e.Handled = true;
            OpenCommand?.Execute(card.Section.SheetRef);
        }
    }

    protected override void OnContextMenuOpening(ContextMenuEventArgs e)
    {
        // the menu is the row's: none beside the rows; by the keyboard it's the row the keyboard is on
        var row = e.CursorLeft < 0 && e.CursorTop < 0 ? _current : RowAt(new Point(e.CursorLeft, e.CursorTop));
        if (row is not { } at || CopyCommand == null)
        {
            e.Handled = true;
            return;
        }
        _current = at;
        SetValue(MenuRowKey, at.Place.Row);
        // 2.0.0 Highlights: the row with its card (its sheet), and whether it's marked
        SetValue(MenuAtKey, new CheatRowAt(at.Card.Section, at.Place.Row));
        SetValue(MenuMarkKey, _marks == null || at.Card.Section.Owner is not { Id: > 0 } ? "" : IsMarked(at.Card.Section, at.Place.Row) ? "unmark" : "mark");
        _overlay.InvalidateVisual();
        base.OnContextMenuOpening(e);
    }

    private Rect _flashAt;

    private void Copy(At at)
    {
        if (CopyCommand is not { } copy || !copy.CanExecute(at.Place.Row)) return;
        copy.Execute(at.Place.Row);
        // the row lights up for a moment
        _flashAt = RowRect(at.Card, at.Place);
        _flash.Measure(_flashAt.Size);
        InvalidateArrange();
        if (Anim.Enabled) _flash.BeginAnimation(OpacityProperty, Anim.To(0, 520, Anim.EaseOut, 0.55));
    }

    // ----- the keyboard -----

    private IEnumerable<At> Rows => _cards.SelectMany(c => c.Rows.Where(r => !r.Row.IsNote).Select(r => new At(c, r)));

    private At? FirstRow => Rows.Cast<At?>().FirstOrDefault();

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        _ring = InputManager.Current.MostRecentInputDevice is KeyboardDevice;
        if (_current == null)
        {
            var (from, _) = InSight();
            foreach (var at in Rows)
                if (RowRect(at.Card, at.Place).Top >= from - 1) { _current = at; break; }
            _current ??= FirstRow;
        }
        _overlay.InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        _overlay.InvalidateVisual();
    }

    /// <summary>The keyboard goes to the first row (↓ in the search box).</summary>
    public bool FocusFirst()
    {
        if (CopyCommand == null || FirstRow is not { } first) return false;
        _current = first;
        Focus();
        _ring = true;
        Show(first);
        _overlay.InvalidateVisual();
        return true;
    }

    /// <summary>Copies the first row (Enter in the search box).</summary>
    public bool CopyFirst()
    {
        if (FirstRow is not { } first) return false;
        _current = first;
        Show(first);
        Copy(first);
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || CopyCommand == null) return;
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        if (Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Control)) return;
        switch (e.Key)
        {
            case Key.Enter or Key.Space when !ctrl:
            case Key.C when ctrl:
                if (_current is { } at) Copy(at);
                break;
            case Key.Down when !ctrl: Walk(0, 1); break;
            case Key.Up when !ctrl: Walk(0, -1); break;
            case Key.Right when !ctrl: Walk(1, 0); break;
            case Key.Left when !ctrl: Walk(-1, 0); break;
            case Key.Home: GoTo(FirstRow); break;
            case Key.End: GoTo(Rows.Cast<At?>().LastOrDefault()); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Walk(int dx, int dy)
    {
        if (_current is not { } at) { GoTo(FirstRow); return; }
        var here = RowRect(at.Card, at.Place);
        At? best = null;
        double score = double.MaxValue;
        foreach (var other in Rows)
        {
            if (ReferenceEquals(other.Place, at.Place)) continue;
            var rect = RowRect(other.Card, other.Place);
            double s;
            if (dy != 0)
            {
                if (other.Card.Column != at.Card.Column) continue;
                s = (rect.Top - here.Top) * dy;
                if (s <= 0) continue;
            }
            else
            {
                if (other.Card.Column != at.Card.Column + dx) continue;
                s = Math.Abs(rect.Top + rect.Height / 2 - here.Top - here.Height / 2);
            }
            if (s < score) (best, score) = (other, s);
        }
        if (best == null && dy < 0) { LeftAtTop?.Invoke(); return; }
        GoTo(best);
    }

    private void GoTo(At? at)
    {
        if (at is not { } row) return;
        _current = row;
        _ring = true;
        Show(row);
        _overlay.InvalidateVisual();
        if (UIElementAutomationPeer.FromElement(this) is { } peer) peer.RaiseAutomationEvent(AutomationEvents.AutomationFocusChanged);
    }

    private void Show(At at)
    {
        var rect = RowRect(at.Card, at.Place);
        rect.Inflate(0, 10);
        BringIntoView(rect);
    }
}
