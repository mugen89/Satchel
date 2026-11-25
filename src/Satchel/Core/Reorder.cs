using System.Collections.ObjectModel;

namespace Satchel.Core;

/// <summary>Puts a list shown on screen into a new order with as few moves as possible (1.5.0).</summary>
public static class Reorder
{
    /// <summary>
    /// Rearranges <paramref name="items"/> into <paramref name="order"/> (the same items): the longest run that's already in
    /// order stays put and only the others move, each once. Moving a few items among many is then a few moves, not one for
    /// every item they pass — each move is redrawn and animated on screen, and lists listen to every one.
    /// </summary>
    public static void Apply<T>(ObservableCollection<T> items, IReadOnlyList<T> order) where T : class
    {
        if (order.Count != items.Count) return;
        var position = new Dictionary<T, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < items.Count; i++) position[items[i]] = i;
        if (!order.All(position.ContainsKey)) return;
        var keep = LongestRun(order.Select(o => position[o]).ToList());
        for (int i = 0; i < order.Count; i++)
        {
            if (keep.Contains(i)) continue;
            // in place right after the item before it in the new order (everything before it is in order by now)
            int from = items.IndexOf(order[i]);
            int to = i == 0 ? 0 : items.IndexOf(order[i - 1]) + 1;
            if (to > from) to--;
            if (from != to) items.Move(from, to);
        }
    }

    /// <summary>The indexes of a longest increasing run in <paramref name="seq"/> (patience sorting, n log n).</summary>
    private static HashSet<int> LongestRun(List<int> seq)
    {
        var tails = new List<int>();          // tails[k] = index in seq of the smallest tail of a run of length k + 1
        var previous = new int[seq.Count];
        for (int i = 0; i < seq.Count; i++)
        {
            int lo = 0, hi = tails.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (seq[tails[mid]] < seq[i]) lo = mid + 1; else hi = mid;
            }
            previous[i] = lo > 0 ? tails[lo - 1] : -1;
            if (lo == tails.Count) tails.Add(i); else tails[lo] = i;
        }
        var run = new HashSet<int>();
        for (int k = tails.Count == 0 ? -1 : tails[^1]; k >= 0; k = previous[k]) run.Add(k);
        return run;
    }
}
