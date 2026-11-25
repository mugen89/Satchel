using System.Text;
using System.Windows.Documents;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// A rendered document's text with a way back to the places in it (1.5.8): the runs in order, a line break after each
/// paragraph. Highlights are kept as offsets into this text plus their words, and found again here on every render.
/// </summary>
public sealed class HighlightText
{
    private readonly List<(int Start, Run Run)> _runs = [];

    public string Text { get; }

    public HighlightText(FlowDocument doc)
    {
        var sb = new StringBuilder();
        for (var p = doc.ContentStart; p != null && p.CompareTo(doc.ContentEnd) < 0; p = p.GetNextContextPosition(LogicalDirection.Forward))
        {
            var context = p.GetPointerContext(LogicalDirection.Forward);
            if (context == TextPointerContext.Text && p.Parent is Run run && (_runs.Count == 0 || !ReferenceEquals(_runs[^1].Run, run)))
            {
                _runs.Add((sb.Length, run));
                sb.Append(run.Text);
            }
            else if (context == TextPointerContext.ElementEnd && p.Parent is Paragraph) sb.Append('\n');
            else if (context == TextPointerContext.ElementStart && p.GetAdjacentElement(LogicalDirection.Forward) is LineBreak) sb.Append('\n');
        }
        Text = sb.ToString();
    }

    /// <summary>Where a place in the document is in <see cref="Text"/> (-1 if it's not in a run of text).</summary>
    public int OffsetOf(TextPointer pointer)
    {
        foreach (var (start, run) in _runs)
            if (run.ContentStart.CompareTo(pointer) <= 0 && pointer.CompareTo(run.ContentEnd) <= 0)
                return start + run.ContentStart.GetOffsetToPosition(pointer);
        // between runs: the next run's start
        foreach (var (start, run) in _runs)
            if (pointer.CompareTo(run.ContentStart) <= 0) return start;
        return -1;
    }

    public TextPointer? PointerAt(int offset)
    {
        for (int i = _runs.Count - 1; i >= 0; i--)
        {
            var (start, run) = _runs[i];
            if (start <= offset) return run.ContentStart.GetPositionAtOffset(Math.Min(offset - start, run.Text.Length));
        }
        return null;
    }

    /// <summary>A highlight's words where they're preceded by the same words as before — or, failing that, by the same last few
    /// characters (a word just before it was edited); the nearest to where it was. A copy preceded by something else is
    /// another place that happens to say the same: the highlight is lost rather than moved there.</summary>
    public int Find(DocHighlight h)
    {
        if (string.IsNullOrEmpty(h.Quote)) return -1;
        var tail = h.Before.Length > 8 ? h.Before[^8..] : h.Before;
        int best = -1, bestScore = int.MaxValue;
        for (int at = Text.IndexOf(h.Quote, StringComparison.Ordinal); at >= 0; at = Text.IndexOf(h.Quote, at + 1, StringComparison.Ordinal))
        {
            var before = Text.AsSpan(0, at);
            int tier = h.Before.Length == 0 || before.EndsWith(h.Before, StringComparison.Ordinal) ? 0
                : before.EndsWith(tail, StringComparison.Ordinal) ? 1
                : 2;
            if (tier == 2) continue;
            int score = tier * 1_000_000 + Math.Abs(at - h.Offset);
            if (score < bestScore) { bestScore = score; best = at; }
        }
        return best;
    }

    /// <summary>The words between two places, and a few before them (to find the same place again).</summary>
    public (string Quote, string Before, int Offset)? Describe(TextPointer from, TextPointer to)
    {
        int a = OffsetOf(from), b = OffsetOf(to);
        if (a < 0 || b < 0) return null;
        if (b < a) (a, b) = (b, a);
        var quote = Text[a..b];
        // trim spaces (and line ends) off the edges, so the highlight starts and ends on words
        int lead = quote.Length - quote.TrimStart().Length;
        quote = quote.Trim();
        if (quote.Length == 0) return null;
        a += lead;
        var before = Text[Math.Max(0, a - 32)..a];
        return (quote, before, a);
    }
}
