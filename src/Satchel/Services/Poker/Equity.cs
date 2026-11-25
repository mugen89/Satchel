using System.Numerics;

namespace Satchel.Services.Poker;

/// <summary>
/// The strength of a poker hand: a number for the best five of five to seven cards (bigger wins), made of the category
/// (pair, flush…) and the ranks that break ties.
/// </summary>
public static class HandRank
{
    public static int Evaluate(ReadOnlySpan<int> cards)
    {
        Span<int> counts = stackalloc int[13];
        Span<int> suits = stackalloc int[4];
        int ranks = 0;
        foreach (var c in cards)
        {
            int r = c >> 2;
            counts[r]++;
            suits[c & 3] |= 1 << r;
            ranks |= 1 << r;
        }
        // With seven cards a flush and a full house (or four of a kind) can't both be there, so the flush comes first.
        for (int s = 0; s < 4; s++)
        {
            if (BitOperations.PopCount((uint)suits[s]) < 5) continue;
            int sf = StraightHigh(suits[s]);
            return sf >= 0 ? (8 << 20) | (sf << 16) : (5 << 20) | Kickers(suits[s], 5, 16);
        }
        int quad = -1, trip1 = -1, trip2 = -1, pair1 = -1, pair2 = -1;
        for (int r = 12; r >= 0; r--)
        {
            switch (counts[r])
            {
                case 4: quad = r; break;
                case 3: if (trip1 < 0) trip1 = r; else if (trip2 < 0) trip2 = r; break;
                case 2: if (pair1 < 0) pair1 = r; else if (pair2 < 0) pair2 = r; break;
            }
        }
        if (quad >= 0) return (7 << 20) | (quad << 16) | (Highest(ranks & ~(1 << quad)) << 12);
        if (trip1 >= 0 && (trip2 >= 0 || pair1 >= 0)) return (6 << 20) | (trip1 << 16) | (Math.Max(trip2, pair1) << 12);
        int straight = StraightHigh(ranks);
        if (straight >= 0) return (4 << 20) | (straight << 16);
        if (trip1 >= 0) return (3 << 20) | (trip1 << 16) | Kickers(ranks & ~(1 << trip1), 2, 12);
        if (pair2 >= 0) return (2 << 20) | (pair1 << 16) | (pair2 << 12) | (Highest(ranks & ~(1 << pair1) & ~(1 << pair2)) << 8);
        if (pair1 >= 0) return (1 << 20) | (pair1 << 16) | Kickers(ranks & ~(1 << pair1), 3, 12);
        return Kickers(ranks, 5, 16);
    }

    /// <summary>The top card of a straight in these ranks (3 = five-high, the wheel), or −1.</summary>
    private static int StraightHigh(int mask)
    {
        for (int hi = 12; hi >= 4; hi--)
            if (((mask >> (hi - 4)) & 0x1F) == 0x1F) return hi;
        return (mask & 0x100F) == 0x100F ? 3 : -1;
    }

    private static int Highest(int mask) => mask == 0 ? 0 : 31 - BitOperations.LeadingZeroCount((uint)mask);

    /// <summary>The top <paramref name="n"/> ranks of a mask, packed four bits each from <paramref name="shift"/> down.</summary>
    private static int Kickers(int mask, int n, int shift)
    {
        int result = 0;
        for (int i = 0; i < n && mask != 0; i++)
        {
            int r = Highest(mask);
            result |= r << shift;
            shift -= 4;
            mask &= ~(1 << r);
        }
        return result;
    }

    public static int Category(int score) => score >> 20;

    public static string CategoryName(int score) => Category(score) switch
    {
        8 => "Straight flush",
        7 => "Four of a kind",
        6 => "Full house",
        5 => "Flush",
        4 => "Straight",
        3 => "Three of a kind",
        2 => "Two pair",
        1 => "One pair",
        _ => "High card"
    };
}

/// <summary>A pot (main or side) and the players who can win it (indexes into the hole cards).</summary>
public sealed record EquityPot(long Amount, int[] Eligible);

/// <summary>
/// All-in equity: with every player's hole cards known and the board so far, what each one gets from the pots on average
/// over the cards still to come. Up to two cards to come are counted exactly; more are sampled (12,000 boards by default,
/// within about a percent), with a fixed seed so the same hand always gives the same answer.
/// </summary>
public static class Equity
{
    public static double[] Expected(IReadOnlyList<int[]> holes, IReadOnlyList<int> board, IReadOnlyList<EquityPot> pots, int seed, int samples = 12000)
    {
        int players = holes.Count;
        var result = new double[players];
        if (players == 0 || pots.Count == 0) return result;
        var used = new bool[52];
        foreach (var h in holes) foreach (var c in h) if (c is >= 0 and < 52) used[c] = true;
        foreach (var c in board) if (c is >= 0 and < 52) used[c] = true;
        var deck = Enumerable.Range(0, 52).Where(c => !used[c]).ToArray();
        int need = Math.Max(0, 5 - board.Count);
        var cards = new int[7];
        var scores = new int[players];
        var runout = new int[5];
        for (int i = 0; i < board.Count && i < 5; i++) runout[i] = board[i];
        long runs = 0;

        void Score()
        {
            for (int p = 0; p < players; p++)
            {
                cards[0] = holes[p][0];
                cards[1] = holes[p][1];
                for (int i = 0; i < 5; i++) cards[2 + i] = runout[i];
                scores[p] = HandRank.Evaluate(cards);
            }
            foreach (var pot in pots)
            {
                int best = int.MinValue, winners = 0;
                foreach (var p in pot.Eligible)
                {
                    if (scores[p] > best) { best = scores[p]; winners = 1; }
                    else if (scores[p] == best) winners++;
                }
                if (winners == 0) continue;
                double share = (double)pot.Amount / winners;
                foreach (var p in pot.Eligible) if (scores[p] == best) result[p] += share;
            }
            runs++;
        }

        int start = board.Count;
        if (need == 0) Score();
        else if (need == 1)
        {
            foreach (var a in deck) { runout[start] = a; Score(); }
        }
        else if (need == 2)
        {
            for (int i = 0; i < deck.Length; i++)
                for (int j = i + 1; j < deck.Length; j++)
                {
                    runout[start] = deck[i];
                    runout[start + 1] = deck[j];
                    Score();
                }
        }
        else
        {
            var rng = new Random(seed);
            var pool = (int[])deck.Clone();
            for (int s = 0; s < samples; s++)
            {
                // a partial shuffle: the first `need` cards of the pool are the runout
                for (int k = 0; k < need; k++)
                {
                    int pick = k + rng.Next(pool.Length - k);
                    (pool[k], pool[pick]) = (pool[pick], pool[k]);
                    runout[start + k] = pool[k];
                }
                Score();
            }
        }
        if (runs > 0)
            for (int p = 0; p < players; p++) result[p] /= runs;
        return result;
    }

    /// <summary>Each player's share of a single pot they all play for (ties split): 0–1.</summary>
    public static double[] Shares(IReadOnlyList<int[]> holes, IReadOnlyList<int> board, int seed, int samples = 20000)
    {
        var all = Enumerable.Range(0, holes.Count).ToArray();
        return Expected(holes, board, [new EquityPot(1_000_000, all)], seed, samples).Select(v => v / 1_000_000).ToArray();
    }

    /// <summary>A stable seed from a hand number (so the same all-in always gets the same sampled equity).</summary>
    public static int Seed(string text)
    {
        unchecked
        {
            int h = 17;
            foreach (var c in text) h = h * 31 + c;
            return h;
        }
    }
}
