using Satchel.Controls;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// Turns board notes into an outline (checklist or list items with levels), using the strings between notes:
/// in each group of connected notes the best-connected one comes first and the others hang under the note they are
/// connected to (closest to it first); notes on their own are items of their own. Groups and siblings follow the board's
/// reading order (row by row, or column by column).
/// </summary>
public static class BoardOutline
{
    /// <summary>Notes whose tops are this close count as one row (or left edges as one column).</summary>
    private const double Band = 60;

    public static List<ChecklistItem> Build(IReadOnlyList<StickyNote> stickies, IReadOnlyCollection<BoardLink> links, bool linesAsSubItems, bool byColumns)
    {
        var linesOf = new Dictionary<StickyNote, List<RichTextEditor.OutlineLine>>();
        foreach (var s in stickies)
            if (LinesOf(s) is { Count: > 0 } lines) linesOf[s] = lines;
        var nodes = linesOf.Keys.ToList();
        var order = ReadingOrder(nodes, byColumns);
        var rank = new Dictionary<StickyNote, int>();
        for (int i = 0; i < order.Count; i++) rank[order[i]] = i;

        var byId = nodes.Where(n => n.Id != 0).ToDictionary(n => n.Id);
        var neighbours = nodes.ToDictionary(n => n, _ => new List<StickyNote>());
        foreach (var link in links)
            if (link.FromId != link.ToId && byId.TryGetValue(link.FromId, out var a) && byId.TryGetValue(link.ToId, out var b) && !neighbours[a].Contains(b))
            {
                neighbours[a].Add(b);
                neighbours[b].Add(a);
            }

        // Connected groups; each starts from its best-connected note (ties: the bigger note — hubs tend to be drawn bigger — then
        // the first in reading order).
        var seen = new HashSet<StickyNote>();
        var roots = new List<StickyNote>();
        foreach (var start in order)
        {
            if (!seen.Add(start)) continue;
            var group = new List<StickyNote>();
            var queue = new Queue<StickyNote>([start]);
            while (queue.Count > 0)
            {
                var x = queue.Dequeue();
                group.Add(x);
                foreach (var y in neighbours[x])
                    if (seen.Add(y)) queue.Enqueue(y);
            }
            roots.Add(group.OrderByDescending(n => neighbours[n].Count).ThenByDescending(n => Math.Round(n.Width * n.Height / 400)).ThenBy(n => rank[n]).First());
        }

        var items = new List<ChecklistItem>();
        foreach (var root in roots.OrderBy(r => rank[r]))
        {
            // Breadth first, so every note hangs under the note nearest the hub it is connected to.
            var children = new Dictionary<StickyNote, List<StickyNote>>();
            var placed = new HashSet<StickyNote> { root };
            var queue = new Queue<StickyNote>([root]);
            while (queue.Count > 0)
            {
                var x = queue.Dequeue();
                var next = neighbours[x].Where(y => !placed.Contains(y)).OrderBy(y => rank[y]).ToList();
                foreach (var y in next)
                {
                    placed.Add(y);
                    queue.Enqueue(y);
                }
                children[x] = next;
            }
            Emit(root, 0);

            void Emit(StickyNote node, int depth)
            {
                var lines = linesOf[node];
                int least = lines.Min(l => l.Level);
                bool flat = lines.All(l => l.Level == least);
                var levels = lines.Select((l, i) => depth + (flat ? (linesAsSubItems && i > 0 ? 1 : 0) : l.Level - least)).ToList();
                // The connected notes go under the note's first line (after anything already under it).
                int split = 1;
                while (split < lines.Count && levels[split] > levels[0]) split++;
                for (int i = 0; i < split; i++) Add(lines[i], levels[i]);
                foreach (var child in children[node]) Emit(child, depth + 1);
                for (int i = split; i < lines.Count; i++) Add(lines[i], levels[i]);
            }
        }
        ChecklistTree.Normalize(items);
        return items;

        void Add(RichTextEditor.OutlineLine line, int level) =>
            items.Add(new ChecklistItem { Text = line.Text, IsChecked = line.IsItem && line.Done, Indent = level });
    }

    /// <summary>How many notes have something to turn into items.</summary>
    public static int CountUsable(IEnumerable<StickyNote> stickies) => stickies.Count(s => LinesOf(s).Count > 0);

    /// <summary>A note's lines: text notes line by line (with their checklist boxes and levels), links by title and address, pictures by caption.</summary>
    private static List<RichTextEditor.OutlineLine> LinesOf(StickyNote s) => s.Kind switch
    {
        StickyKind.Text => RichTextEditor.Outline(s.Content, s.Text),
        StickyKind.Link when !string.IsNullOrWhiteSpace(s.Url) =>
            [new RichTextEditor.OutlineLine(string.IsNullOrWhiteSpace(s.Caption) ? s.Url : $"{s.Caption.Trim()} · {s.Url}", false, false, 0)],
        StickyKind.Image when !string.IsNullOrWhiteSpace(s.Caption) => [new RichTextEditor.OutlineLine(s.Caption.Trim(), false, false, 0)],
        _ => []
    };

    /// <summary>Row by row (tops within <see cref="Band"/> are one row, read left to right), or column by column.</summary>
    public static List<StickyNote> ReadingOrder(IEnumerable<StickyNote> notes, bool byColumns)
    {
        var sorted = notes.OrderBy(n => byColumns ? n.X : n.Y).ToList();
        var result = new List<StickyNote>();
        int i = 0;
        while (i < sorted.Count)
        {
            double start = byColumns ? sorted[i].X : sorted[i].Y;
            var band = new List<StickyNote>();
            while (i < sorted.Count && (byColumns ? sorted[i].X : sorted[i].Y) - start <= Band) band.Add(sorted[i++]);
            result.AddRange(band.OrderBy(n => byColumns ? n.Y : n.X));
        }
        return result;
    }
}
