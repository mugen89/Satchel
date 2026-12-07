using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel.Behaviors;

/// <summary>2.0.0: a tag offered while typing in a tag box.</summary>
public sealed record TagSuggestion(string Name, int Count, string Tabs)
{
    public string Title => "#" + Name;
    /// <summary>"3 · Notes and Tasks".</summary>
    public string Caption => Tabs.Length == 0 ? Count.ToString() : $"{Count} · {Tabs}";
}

/// <summary>
/// 2.0.0 (Tags across tabs): a tag box offers the tags already in use, in every tab, as you type: ↑ ↓ choose, Enter or Tab
/// takes one, Esc leaves the text as it is; ↓ where nothing is typed yet shows the most used. So a tag is spelled the same
/// everywhere, and the same tag brings things together. <c>b:TagSuggest.IsEnabled="True"</c> on the box.
/// </summary>
public static class TagSuggest
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(TagSuggest), new PropertyMetadata(false, OnIsEnabledChanged));
    public static bool GetIsEnabled(DependencyObject o) => (bool)o.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject o, bool v) => o.SetValue(IsEnabledProperty, v);

    /// <summary>The most offered at once.</summary>
    internal const int Most = 8;

    private static readonly ConditionalWeakTable<TextBox, Picker> Pickers = new();

    /// <summary>The box whose suggestions are showing (one at a time).</summary>
    private static Picker? _open;

    /// <summary>The tags last read for a box, and when: used for a while as they are, so typing doesn't read every tab each time.</summary>
    private static TagIndex? _known;
    private static DateTime _knownAt;

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box) return;
        if (e.NewValue is true)
        {
            if (!Pickers.TryGetValue(box, out _)) Pickers.Add(box, new Picker(box));
        }
        else if (Pickers.TryGetValue(box, out var picker))
        {
            picker.Detach();
            Pickers.Remove(box);
        }
    }

    /// <summary>Esc in a window: suggestions showing go first (before a dialog closes). True when some did.</summary>
    public static bool CloseOpen()
    {
        if (_open is not { IsOpen: true } picker) return false;
        picker.Close();
        return true;
    }

    /// <summary>Enter in this box takes a suggestion (so Enter's own command waits).</summary>
    public static bool WillPick(DependencyObject? box) => _open is { IsOpen: true, Selected: not null } picker && ReferenceEquals(picker.Box, box);

    internal static Picker? PickerOf(TextBox box) => Pickers.TryGetValue(box, out var picker) ? picker : null;

    /// <summary>The tags as they're known: the index while it's current, else the last one read for 15 s, else read afresh.</summary>
    private static async Task<TagIndex?> IndexAsync()
    {
        if (App.Services?.GetService<TagService>() is not { } tags) return null;
        if (tags.Last is { } last) return _known = last;
        if (_known is { } known && DateTime.Now - _knownAt < TimeSpan.FromSeconds(15) && known.Privacy == (Core.PrivacyState.ShowPrivate, Core.PrivacyState.HiddenTabs))
            return known;
        var index = await tags.GetAsync();
        _known = index;
        _knownAt = DateTime.Now;
        return index;
    }

    /// <summary>What's offered for what's typed: the tags it starts, then the ones it's in; the most used first.</summary>
    internal static List<TagSuggestion> Offer(TagIndex index, string typed, IReadOnlySet<string> already)
    {
        var key = TagService.KeyOf(typed);
        var clean = TagService.Clean(typed);
        return index.Tags
            .Where(t => !already.Contains(t.Key) && (key.Length == 0 || t.Key.Contains(key, StringComparison.Ordinal)) && t.Name != clean)
            .OrderBy(t => key.Length > 0 && t.Key.StartsWith(key, StringComparison.Ordinal) ? 0 : 1)
            .ThenByDescending(t => t.Count)
            .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(Most)
            .Select(t => new TagSuggestion(t.Name, t.Count, TagListItem.TabsOf(t.Tabs)))
            .ToList();
    }

    /// <summary>One box's suggestions.</summary>
    internal sealed class Picker
    {
        public TextBox Box { get; }
        private readonly Popup _popup;
        private readonly ListBox _list;
        private Window? _window;
        private bool _typed;
        /// <summary>A look at what's typed is on its way; something was typed since the last look.</summary>
        private bool _queued, _wanted;
        private int _request;

        public Picker(TextBox box)
        {
            Box = box;
            _list = new ListBox
            {
                Focusable = false,
                BorderThickness = new Thickness(0),
                Background = System.Windows.Media.Brushes.Transparent,
                MaxHeight = 330
            };
            _list.SetResourceReference(ItemsControl.ItemTemplateProperty, "TagSuggestItem");
            ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
            _list.PreviewMouseLeftButtonDown += OnListMouseDown;
            var hint = new TextBlock { Text = "Tags in use · ↑ ↓ choose · Enter takes it · Esc leaves the text", Margin = new Thickness(8, 2, 6, 6) };
            hint.SetResourceReference(FrameworkElement.StyleProperty, "Caption");
            var panel = new StackPanel();
            panel.Children.Add(hint);
            panel.Children.Add(_list);
            var border = new Border
            {
                Margin = new Thickness(6, 4, 10, 14),
                MinWidth = 260,
                MaxWidth = 420,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6),
                Child = panel
            };
            border.SetResourceReference(Border.BackgroundProperty, "ElevatedBrush");
            border.SetResourceReference(Border.BorderBrushProperty, "StrokeBrush");
            border.SetResourceReference(Border.CornerRadiusProperty, "RadiusSmall");
            border.SetResourceReference(UIElement.EffectProperty, "PopupShadow");
            _popup = new Popup
            {
                Child = border,
                AllowsTransparency = true,
                StaysOpen = true,
                Focusable = false,
                PlacementTarget = box,
                Placement = PlacementMode.Relative
            };
            _popup.Closed += (_, _) => Unhook();
            box.PreviewTextInput += OnTextInput;
            box.PreviewKeyDown += OnKeyDown;
            box.TextChanged += OnTextChanged;
            box.LostKeyboardFocus += OnLostFocus;
            box.Unloaded += OnUnloaded;
            box.IsVisibleChanged += OnVisibleChanged;
        }

        public bool IsOpen => _popup.IsOpen;
        public TagSuggestion? Selected => _list.SelectedItem as TagSuggestion;
        public IReadOnlyList<TagSuggestion> Items => _list.ItemsSource as IReadOnlyList<TagSuggestion> ?? [];
        internal Popup Popup => _popup;

        public void Detach()
        {
            Close();
            Box.PreviewTextInput -= OnTextInput;
            Box.PreviewKeyDown -= OnKeyDown;
            Box.TextChanged -= OnTextChanged;
            Box.LostKeyboardFocus -= OnLostFocus;
            Box.Unloaded -= OnUnloaded;
            Box.IsVisibleChanged -= OnVisibleChanged;
        }

        public void Close()
        {
            _request++;
            _wanted = false;
            _popup.IsOpen = false;
            if (ReferenceEquals(_open, this)) _open = null;
        }

        private void OnTextInput(object sender, TextCompositionEventArgs e) => _typed = true;
        private void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e) => Close();
        private void OnUnloaded(object sender, RoutedEventArgs e) => Close();
        private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is false) Close();
        }

        private void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            // only what you type (or delete): not a box filled in as something else is shown
            if (!_typed) { Close(); return; }
            _typed = false;
            // once what was typed has landed (the caret after it); keys typed meanwhile are one look
            _wanted = true;
            if (_queued) return;
            _queued = true;
            Box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
            {
                _queued = false;
                if (_wanted) _ = ShowAsync(all: false);
            });
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            var mods = Keyboard.Modifiers;
            if (!IsOpen)
            {
                if (e.Key is Key.Back or Key.Delete) _typed = true;
                // ↓ where nothing (or something) is typed: what's in use
                else if (e.Key == Key.Down && mods == ModifierKeys.None && Box.AcceptsReturn == false)
                {
                    _ = ShowAsync(all: true);
                    e.Handled = true;
                }
                return;
            }
            int count = _list.Items.Count;
            switch (e.Key)
            {
                case Key.Down when mods == ModifierKeys.None:
                    if (count > 0) _list.SelectedIndex = (_list.SelectedIndex + 1) % count;
                    _list.ScrollIntoView(_list.SelectedItem);
                    e.Handled = true;
                    break;
                case Key.Up when mods == ModifierKeys.None:
                    if (count > 0) _list.SelectedIndex = _list.SelectedIndex <= 0 ? count - 1 : _list.SelectedIndex - 1;
                    _list.ScrollIntoView(_list.SelectedItem);
                    e.Handled = true;
                    break;
                case Key.Enter or Key.Tab when mods == ModifierKeys.None && Selected is { } pick:
                    Pick(pick);
                    e.Handled = true;
                    break;
                case Key.Enter or Key.Tab:
                    // nothing chosen: the key does what it always does
                    Close();
                    break;
                case Key.Escape:
                    Close();
                    e.Handled = true;
                    break;
                case Key.Back or Key.Delete:
                    _typed = true;
                    break;
            }
        }

        private void OnListMouseDown(object sender, MouseButtonEventArgs e)
        {
            // taken at once, so the box keeps the keyboard
            if (ItemsControl.ContainerFromElement(_list, e.OriginalSource as DependencyObject) is ListBoxItem { DataContext: TagSuggestion pick })
            {
                Pick(pick);
                e.Handled = true;
            }
        }

        /// <summary>The tag being typed: from after the comma before the caret to the next comma (what's typed: up to the caret).</summary>
        private (int Start, int End, string Typed) Token()
        {
            var text = Box.Text ?? "";
            int caret = Math.Clamp(Box.CaretIndex, 0, text.Length);
            int start = caret == 0 ? 0 : text.LastIndexOf(',', caret - 1) + 1;
            int comma = text.IndexOf(',', caret);
            int end = comma < 0 ? text.Length : comma;
            return (start, end, text[start..caret]);
        }

        /// <summary>The tags in the box besides the one being typed (not offered again).</summary>
        private HashSet<string> Others(int start, int end)
        {
            var text = Box.Text ?? "";
            var rest = text[..start] + "," + text[end..];
            return TagService.Split(rest).Select(TagService.KeyOf).ToHashSet(StringComparer.Ordinal);
        }

        internal async Task ShowAsync(bool all)
        {
            _wanted = false;
            if (!Box.IsKeyboardFocusWithin || Box.IsReadOnly || !Box.IsEnabled) { Close(); return; }
            var (start, end, typed) = Token();
            if (!all && TagService.KeyOf(typed).Length == 0) { Close(); return; }
            int request = ++_request;
            TagIndex? index;
            try { index = await IndexAsync(); }
            catch (Exception ex)
            {
                App.Log("Tags to suggest", ex);
                return;
            }
            if (request != _request || index == null || !Box.IsKeyboardFocusWithin) return;
            (start, end, typed) = Token();
            var offer = Offer(index, typed, Others(start, end));
            if (offer.Count == 0) { Close(); return; }
            _list.ItemsSource = offer;
            // a tag spelled out in full isn't swapped for a longer one by Enter
            bool exact = index.Find(typed) != null;
            _list.SelectedIndex = exact && !all ? -1 : 0;
            var at = Box.GetRectFromCharacterIndex(start);
            double x = double.IsInfinity(at.Left) || double.IsNaN(at.Left) ? 0 : at.Left;
            _popup.HorizontalOffset = Math.Clamp(x - 14, -6, Math.Max(-6, Box.ActualWidth - 120));
            _popup.VerticalOffset = Box.ActualHeight - 2;
            if (_open is { } other && !ReferenceEquals(other, this)) other.Close();
            _open = this;
            Hook();
            _popup.IsOpen = true;
        }

        private void Pick(TagSuggestion pick)
        {
            var (start, end, _) = Token();
            var text = Box.Text ?? "";
            var put = (start > 0 ? " " : "") + pick.Name;
            Close();
            Box.Select(start, end - start);
            Box.SelectedText = put;
            Box.Select(start + put.Length, 0);
            // a box that saves as it loses the keyboard keeps it: the tag is there when it does
            _typed = false;
        }

        // ----- a window that moves or goes to the back takes the suggestions with it -----

        private void Hook()
        {
            var window = Window.GetWindow(Box);
            if (ReferenceEquals(window, _window)) return;
            Unhook();
            _window = window;
            if (window == null) return;
            window.LocationChanged += OnWindowMoved;
            window.Deactivated += OnWindowMoved;
            window.SizeChanged += OnWindowMoved;
        }

        private void Unhook()
        {
            if (_window is not { } window) return;
            window.LocationChanged -= OnWindowMoved;
            window.Deactivated -= OnWindowMoved;
            window.SizeChanged -= OnWindowMoved;
            _window = null;
        }

        private void OnWindowMoved(object? sender, EventArgs e) => Close();
    }
}
