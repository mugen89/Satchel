using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Satchel.Behaviors;
using Satchel.Core;

namespace Satchel.Controls;

/// <summary>A time that was clicked in a <see cref="LinkedText"/>: what the text belongs to (a video) and the seconds.</summary>
public sealed record LinkedTime(object? Target, double Seconds);

/// <summary>
/// Text with clickable links and times, such as a video's description (added after 1.6.2). A link opens in the browser. A time
/// runs <see cref="TimeCommand"/> with a <see cref="LinkedTime"/>. <see cref="Flatten"/> joins the lines into one running
/// text for a preview, and <see cref="MaxChars"/> shortens it.
/// </summary>
public sealed partial class LinkedText : TextBlock
{
    public static readonly DependencyProperty SourceProperty = Register(nameof(Source), typeof(string), null);
    public static readonly DependencyProperty FlattenProperty = Register(nameof(Flatten), typeof(bool), false);
    public static readonly DependencyProperty MaxCharsProperty = Register(nameof(MaxChars), typeof(int), 0);
    /// <summary>Times past this aren't links (the video's length; 0 = any time).</summary>
    public static readonly DependencyProperty MaxSecondsProperty = Register(nameof(MaxSeconds), typeof(double), 0.0);
    public static readonly DependencyProperty TimeCommandProperty =
        DependencyProperty.Register(nameof(TimeCommand), typeof(ICommand), typeof(LinkedText));
    public static readonly DependencyProperty TimeTargetProperty =
        DependencyProperty.Register(nameof(TimeTarget), typeof(object), typeof(LinkedText));

    public string? Source { get => (string?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public bool Flatten { get => (bool)GetValue(FlattenProperty); set => SetValue(FlattenProperty, value); }
    public int MaxChars { get => (int)GetValue(MaxCharsProperty); set => SetValue(MaxCharsProperty, value); }
    public double MaxSeconds { get => (double)GetValue(MaxSecondsProperty); set => SetValue(MaxSecondsProperty, value); }
    public ICommand? TimeCommand { get => (ICommand?)GetValue(TimeCommandProperty); set => SetValue(TimeCommandProperty, value); }
    public object? TimeTarget { get => GetValue(TimeTargetProperty); set => SetValue(TimeTargetProperty, value); }

    /// <summary>For tests: the links and the times shown (the address, or the time as written).</summary>
    internal IEnumerable<(TextLinks.Kind Kind, string Value, Hyperlink Link)> Shown =>
        Inlines.OfType<Hyperlink>().Where(h => h.Tag is TextLinks.Part).Select(h => (((TextLinks.Part)h.Tag).Kind, ((TextLinks.Part)h.Tag).Value, h));

    private static DependencyProperty Register(string name, Type type, object? value) =>
        DependencyProperty.Register(name, type, typeof(LinkedText), new PropertyMetadata(value, (d, _) => ((LinkedText)d).Build()));

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    private void Build()
    {
        Inlines.Clear();
        var text = Source;
        if (string.IsNullOrEmpty(text)) return;
        if (Flatten) text = Spaces().Replace(text, " ").Trim();
        int budget = MaxChars > 0 ? MaxChars : int.MaxValue;
        foreach (var part in TextLinks.Split(text))
        {
            if (budget <= 0) { Inlines.Add(new Run("…")); return; }
            switch (part.Kind)
            {
                case TextLinks.Kind.Link:
                    Inlines.Add(Link(part, part.Value));
                    break;
                case TextLinks.Kind.Time when MaxSeconds <= 0 || part.Seconds <= MaxSeconds + 1:
                    Inlines.Add(Link(part, $"Play from {part.Text}"));
                    break;
                default:
                    if (part.Text.Length > budget) { Inlines.Add(new Run(part.Text[..budget].TrimEnd() + "…")); return; }
                    Inlines.Add(new Run(part.Text));
                    break;
            }
            budget -= part.Text.Length;
        }
    }

    private Hyperlink Link(TextLinks.Part part, string tip)
    {
        var link = new Hyperlink(new Run(part.Text)) { Tag = part, ToolTip = tip, TextDecorations = null, Cursor = Cursors.Hand };
        link.SetResourceReference(TextElement.ForegroundProperty, "AccentTextBrush");
        link.MouseEnter += (_, _) => link.TextDecorations = System.Windows.TextDecorations.Underline;
        link.MouseLeave += (_, _) => link.TextDecorations = null;
        link.Click += (_, e) =>
        {
            e.Handled = true;
            if (part.Kind == TextLinks.Kind.Link) UiCommands.OpenLink(part.Value);
            else if (TimeCommand is { } command && new LinkedTime(TimeTarget, part.Seconds) is var time && command.CanExecute(time)) command.Execute(time);
        };
        return link;
    }
}
