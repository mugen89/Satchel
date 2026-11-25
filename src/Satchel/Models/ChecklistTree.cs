using System.Text.RegularExpressions;

namespace Satchel.Models;

/// <summary>
/// Checklists with sub-levels: an item's children are the items right under it with a deeper indent.
/// Ticking a parent ticks everything under it; a parent is done when everything under it is done.
/// Used by checklist notes and by checklist cards on boards.
/// </summary>
public static partial class ChecklistTree
{
    /// <summary>Deepest level (0 = top).</summary>
    public const int MaxIndent = 5;

    /// <summary>The index just past the last item under <paramref name="index"/>.</summary>
    public static int SubtreeEnd(IList<ChecklistItem> items, int index)
    {
        int i = index + 1;
        while (i < items.Count && items[i].Indent > items[index].Indent) i++;
        return i;
    }

    /// <summary>The item this one sits under, or -1 at the top.</summary>
    public static int ParentIndex(IList<ChecklistItem> items, int index)
    {
        for (int k = index - 1; k >= 0; k--)
            if (items[k].Indent < items[index].Indent) return k;
        return -1;
    }

    public static bool HasChildren(IList<ChecklistItem> items, int index) => index >= 0 && SubtreeEnd(items, index) > index + 1;

    /// <summary>After <paramref name="item"/> was ticked or unticked: everything under it follows, then the items above it.</summary>
    public static void Cascade(IList<ChecklistItem> items, ChecklistItem item)
    {
        int index = items.IndexOf(item);
        if (index < 0) return;
        int end = SubtreeEnd(items, index);
        for (int k = index + 1; k < end; k++) items[k].IsChecked = item.IsChecked;
        UpdateParents(items, index);
    }

    /// <summary>Each item above <paramref name="index"/> is done exactly when everything under it is done.</summary>
    public static void UpdateParents(IList<ChecklistItem> items, int index)
    {
        for (int p = ParentIndex(items, index); p >= 0; p = ParentIndex(items, p))
        {
            int end = SubtreeEnd(items, p);
            bool all = true;
            for (int k = p + 1; k < end && all; k++) all = items[k].IsChecked;
            items[p].IsChecked = all;
        }
    }

    /// <summary>Every item with sub-items is done exactly when they all are (bottom-up, after a move changed who's under whom).</summary>
    public static void UpdateAllParents(IList<ChecklistItem> items)
    {
        for (int i = items.Count - 1; i >= 0; i--)
        {
            int end = SubtreeEnd(items, i);
            if (end == i + 1) continue;
            bool all = true;
            for (int k = i + 1; k < end && all; k++) all = items[k].IsChecked;
            items[i].IsChecked = all;
        }
    }

    /// <summary>Sets "2/3" on every item that has items right under it (how many of those are done).</summary>
    public static void UpdateProgress(IList<ChecklistItem> items)
    {
        var total = new int[items.Count];
        var done = new int[items.Count];
        var stack = new Stack<int>();
        for (int i = 0; i < items.Count; i++)
        {
            while (stack.Count > 0 && items[stack.Peek()].Indent >= items[i].Indent) stack.Pop();
            if (stack.Count > 0)
            {
                int parent = stack.Peek();
                total[parent]++;
                if (items[i].IsChecked) done[parent]++;
            }
            stack.Push(i);
        }
        for (int i = 0; i < items.Count; i++) items[i].SubProgress = total[i] > 0 ? $"{done[i]}/{total[i]}" : "";
    }

    /// <summary>
    /// Folding: which items have sub-items (and can be folded), and which are out of sight under a folded item. An item
    /// without sub-items can't stay folded.
    /// </summary>
    public static void UpdateFolding(IList<ChecklistItem> items)
    {
        int foldedAt = -1; // the indent of the folded item we're under, or -1
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (foldedAt >= 0 && item.Indent <= foldedAt) foldedAt = -1;
            item.IsFolded = foldedAt >= 0;
            item.HasChildren = i + 1 < items.Count && items[i + 1].Indent > item.Indent;
            if (!item.HasChildren && item.IsCollapsed) item.IsCollapsed = false;
            if (foldedAt < 0 && item.IsCollapsed) foldedAt = item.Indent;
        }
    }

    /// <summary>
    /// After an item was dragged to a new place on its own: the items that were under it follow it there, and it isn't
    /// dropped in the middle of another item's sub-items (it goes after them). <paramref name="oldIndex"/> is where it was.
    /// Returns the order the list should have (the same items).
    /// </summary>
    public static List<ChecklistItem> MoveWithChildren(IList<ChecklistItem> items, ChecklistItem moved, int oldIndex)
    {
        var after = items.ToList();
        int newIndex = after.IndexOf(moved);
        if (newIndex < 0) return after;
        // The list as it was before the drag: the block is the item and what was under it.
        var before = after.ToList();
        before.RemoveAt(newIndex);
        before.Insert(Math.Clamp(oldIndex, 0, before.Count), moved);
        int start = before.IndexOf(moved);
        int end = SubtreeEnd(before, start);
        var block = before.Skip(start).Take(end - start).ToList();
        var inBlock = new HashSet<ChecklistItem>(block);
        // Where it landed among the rest.
        var rest = after.Where(i => !inBlock.Contains(i)).ToList();
        int at = after.Take(newIndex).Count(i => !inBlock.Contains(i));
        // Not inside another item's sub-items: they'd become this item's.
        while (at < rest.Count && at > 0 && rest[at].Indent > moved.Indent) at++;
        var result = rest.Take(at).Concat(block).Concat(rest.Skip(at)).ToList();
        // Its level fits the place: at most one under the item above it (its sub-items keep theirs relative to it).
        int prev = result.IndexOf(moved) - 1;
        int max = prev < 0 ? 0 : Math.Min(MaxIndent, result[prev].Indent + 1);
        if (moved.Indent > max)
        {
            int delta = moved.Indent - max;
            foreach (var b in block) b.Indent = Math.Max(0, b.Indent - delta);
        }
        return result;
    }

    /// <summary>Keeps levels sensible: the first item at the top, and nothing more than one level under the item above it.</summary>
    public static void Normalize(IList<ChecklistItem> items, int firstMax = 0)
    {
        int previous = firstMax - 1;
        foreach (var item in items)
        {
            item.Indent = Math.Clamp(item.Indent, 0, Math.Min(previous + 1, MaxIndent));
            previous = item.Indent;
        }
    }

    [GeneratedRegex(@"^(?:[-*+•·]\s+|\d{1,3}[.)]\s+)?(?:\[(?<c>[ xX✓✔]?)\]|(?<b>[☐☑☒✓✔✅]))?\s*(?<t>.*)$")]
    private static partial Regex Marker();

    /// <summary>
    /// Text → items: one per line, indented with tabs or spaces (the smallest indent counts as one level), with
    /// "- [ ]", "[x]", "☐", "☑", bullets or numbers in front recognised and removed.
    /// </summary>
    public static List<ChecklistItem> Parse(string text, int baseIndent = 0)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        int unit = lines.Select(l => l.Length - l.TrimStart(' ').Length).Where(n => n > 0).DefaultIfEmpty(2).Min();
        unit = Math.Clamp(unit, 1, 4);
        var items = new List<ChecklistItem>();
        foreach (var raw in lines)
        {
            int tabs = 0, spaces = 0, i = 0;
            for (; i < raw.Length; i++)
            {
                if (raw[i] == '\t') tabs++;
                else if (raw[i] == ' ') spaces++;
                else break;
            }
            var m = Marker().Match(raw[i..].Trim());
            var body = m.Groups["t"].Value.Trim();
            if (body.Length == 0) continue;
            bool done = m.Groups["c"].Success ? m.Groups["c"].Value.Trim().Length > 0 : m.Groups["b"].Success && m.Groups["b"].Value != "☐";
            items.Add(new ChecklistItem { Text = body, IsChecked = done, Indent = tabs + spaces / unit });
        }
        // Relative levels: the least indented line is the base level.
        int least = items.Count == 0 ? 0 : items.Min(x => x.Indent);
        foreach (var item in items) item.Indent = item.Indent - least + baseIndent;
        Normalize(items, baseIndent);
        return items;
    }

    /// <summary>Indented text: "- [x] item", two spaces per level (copy, and what the parser reads back).</summary>
    public static string ToText(IEnumerable<ChecklistItem> items, bool checkboxes) =>
        string.Join(Environment.NewLine, items.Select(i => $"{new string(' ', i.Indent * 2)}- {(checkboxes ? (i.IsChecked ? "[x] " : "[ ] ") : "")}{i.Text}"));
}
