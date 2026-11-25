namespace Satchel.Services.Poker;

/// <summary>
/// A group of starting hands (1.4.10, Spin &amp; Go → Cards): how many you were dealt, how many the odds give in as many hands,
/// how they did (big blinds, pots won). <see cref="Good"/> = more of them is good luck (the weakest hands: bad luck).
/// </summary>
public sealed record SpinCardCount(string Name, string Note, int Combos, bool Good, int Dealt, int Hands, double NetBb, int Won)
{
    /// <summary>The share of all 1,326 starting hands: the odds of being dealt one.</summary>
    public double Odds => Combos / 1326.0;
    public double Expected => Hands * Odds;
    public double? Share => Hands > 0 ? (double)Dealt / Hands : null;
    /// <summary>How unusual the difference is, in standard deviations (above 2 or below −2: rare by chance).</summary>
    public double Z => Hands > 0 && Odds is > 0 and < 1 ? (Dealt - Expected) / Math.Sqrt(Hands * Odds * (1 - Odds)) : 0;
    public double? BbPerHand => Dealt > 0 ? NetBb / Dealt : null;
}

/// <summary>Waiting for a kind of hand: hands since the last one, the longest wait, how often it came, the odds.</summary>
public sealed record SpinWait(string Title, double Odds, int Now, int Longest, int Times, int Hands, bool Seen)
{
    /// <summary>One in this many hands, by the odds.</summary>
    public double OneIn => Odds > 0 ? 1 / Odds : 0;
    /// <summary>The longest wait the odds make normal in this many hands.</summary>
    public double NormalLongest => SpinStreaks.ExpectedLongest(Hands, 1 - Odds);
}

/// <summary>
/// The cards you were dealt and the flops you saw, against the odds (1.4.10): pocket pairs, premiums, aces, suited hands and
/// the weakest hands as often as the odds say? Did your pairs flop sets, your suited cards flushes? How long were the waits?
/// Plus how strong your hands were on average (each one's chance against a random hand, the whole board to come) and the
/// starting hands that won and lost you the most. From the hand-by-hand cards (summaries worked out by 1.4.10 or later); the
/// best and worst hands from every summary.
/// </summary>
public sealed class SpinCards
{
    public int Hands { get; private init; }
    public int Tournaments { get; private init; }
    public IReadOnlyList<SpinCardCount> Groups { get; private init; } = [];
    public FlopCounts Flops { get; private init; } = new();
    public IReadOnlyList<SpinWait> Waits { get; private init; } = [];
    /// <summary>Your hands' average chance against a random hand; the average over every starting hand; one hand's spread.</summary>
    public double? AverageEquity { get; private init; }
    public static double ExpectedEquity => Strength.Value.Mean;
    public static double EquitySpread => Strength.Value.Sd;
    /// <summary>The range your average lands in 95% of the time by chance, for this many hands.</summary>
    public double NormalRange => Hands > 0 ? 1.96 * EquitySpread / Math.Sqrt(Hands) : 0;
    /// <summary>Every starting hand ("AKo") with your results, from every summary.</summary>
    public IReadOnlyDictionary<string, CardCounts> ByHand { get; private init; } = new Dictionary<string, CardCounts>();
    /// <summary>Hands still waiting to be worked out again (summaries from before 1.4.10).</summary>
    public int Waiting { get; private init; }

    private static readonly Lazy<(Dictionary<string, double> ByHand, double Mean, double Sd)> Strength = new(() =>
    {
        var map = PlayerStyle.Order.ToDictionary(x => x.Hand, x => x.Equity, StringComparer.Ordinal);
        double total = PlayerStyle.Order.Sum(x => x.Combos);
        double mean = PlayerStyle.Order.Sum(x => x.Equity * x.Combos) / total;
        double variance = PlayerStyle.Order.Sum(x => x.Combos * (x.Equity - mean) * (x.Equity - mean)) / total;
        return (map, mean, Math.Sqrt(variance));
    });

    /// <summary>One starting hand's chance against a random hand (0.5 when it isn't known).</summary>
    public static double EquityOf(string hand) => Strength.Value.ByHand.GetValueOrDefault(hand, 0.5);

    private sealed record Group(string Name, string Note, bool Good, Func<int, int, bool, bool> Has);

    /// <summary>The groups, by the two ranks (0 = deuce … 12 = ace, the higher first) and whether they're suited.</summary>
    private static readonly Lazy<(List<Group> List, Dictionary<string, int> Combos)> Defs = new(() =>
    {
        var top = PlayerStyle.TopRange(0.10);
        var weak = WeakestRange(0.25);
        var list = new List<Group>
        {
            new("Pocket pairs", "22 to AA", true, (a, b, _) => a == b),
            new("Pocket aces", "AA", true, (a, b, _) => a == 12 && b == 12),
            new("Pocket kings", "KK", true, (a, b, _) => a == 11 && b == 11),
            new("Pocket queens", "QQ", true, (a, b, _) => a == 10 && b == 10),
            new("Premiums", "QQ, KK, AA or ace-king", true, (a, b, _) => (a == b && a >= 10) || (a == 12 && b == 11)),
            new("Ace-king", "suited or not", true, (a, b, _) => a == 12 && b == 11),
            new("At least one ace", "", true, (a, _, _) => a == 12),
            new("Two Broadway cards", "ten to ace, not a pair", true, (a, b, _) => a != b && a >= 8 && b >= 8),
            new("Suited", "both cards one suit", true, (_, _, s) => s),
            new("Suited connectors", "32s to KQs", true, (a, b, s) => s && a - b == 1 && a <= 11),
            new("The best tenth", "the strongest 10% of starting hands", true, (a, b, s) => top.Contains(Name(a, b, s))),
            new("The weakest quarter", "the weakest 25% of starting hands", false, (a, b, s) => weak.Contains(Name(a, b, s))),
        };
        // how many of the 1,326 each group holds
        var combos = list.ToDictionary(g => g.Name, _ => 0, StringComparer.Ordinal);
        for (int x = 0; x < 52; x++)
            for (int y = 0; y < x; y++)
            {
                int a = PokerText.RankOf(x), b = PokerText.RankOf(y);
                bool suited = PokerText.SuitOf(x) == PokerText.SuitOf(y);
                if (a < b) (a, b) = (b, a);
                foreach (var g in list) if (g.Has(a, b, suited)) combos[g.Name]++;
            }
        return (list, combos);
    });

    private static string Name(int a, int b, bool suited) => PokerText.HandClass(a * 4 + (suited ? 0 : 1), b * 4);

    /// <summary>The weakest starting hands that make up about <paramref name="fraction"/> of the 1,326.</summary>
    private static HashSet<string> WeakestRange(double fraction)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        double want = fraction * 1326, have = 0;
        foreach (var (hand, combos, _) in PlayerStyle.Order.Reverse())
        {
            if (have >= want - combos / 2.0) break;
            set.Add(hand);
            have += combos;
        }
        return set;
    }

    public static SpinCards Of(IReadOnlyList<SpinRow> rows)
    {
        var defs = Defs.Value;
        var dealt = defs.List.ToDictionary(g => g.Name, _ => (Dealt: 0, Net: 0.0, Won: 0), StringComparer.Ordinal);
        var flops = new FlopCounts();
        var byHand = new Dictionary<string, CardCounts>(StringComparer.Ordinal);
        var waits = new (string Title, double Odds, Func<int, int, bool, bool> Has)[]
        {
            ("A pocket pair", 78 / 1326.0, (a, b, _) => a == b),
            ("At least one ace", 198 / 1326.0, (a, _, _) => a == 12),
            ("A premium (QQ+ or ace-king)", 34 / 1326.0, (a, b, _) => (a == b && a >= 10) || (a == 12 && b == 11)),
            ("Ace-king", 16 / 1326.0, (a, b, _) => a == 12 && b == 11),
            ("Pocket aces", 6 / 1326.0, (a, b, _) => a == 12 && b == 12),
        };
        var now = new int[waits.Length];
        var longest = new int[waits.Length];
        var times = new int[waits.Length];
        int hands = 0, tournaments = 0, waiting = 0;
        double equity = 0;
        foreach (var r in rows.OrderBy(r => r.Start))
        {
            if (r.Hands?.Summary is not { } s) continue;
            foreach (var (k, v) in s.HeroByCards)
            {
                if (!byHand.TryGetValue(k, out var c)) byHand[k] = c = new CardCounts();
                c.Add(v);
            }
            if (!s.HasHoles)
            {
                if (s.Version < 5 && s.Hands > 0) waiting++;
                continue;
            }
            tournaments++;
            flops.Add(s.Flops);
            for (int i = 0; i < s.HeroHoles.Count; i++)
            {
                var cards = PokerText.ComboCards(s.HeroHoles[i]);
                if (cards.Length != 2) continue;
                hands++;
                int a = PokerText.RankOf(cards[0]), b = PokerText.RankOf(cards[1]);
                bool suited = PokerText.SuitOf(cards[0]) == PokerText.SuitOf(cards[1]);
                equity += EquityOf(PokerText.HandClass(cards[0], cards[1]));
                double net = s.NetBbAt(i);
                bool won = s.TookPotAt(i);
                foreach (var g in defs.List)
                {
                    if (!g.Has(a, b, suited)) continue;
                    var had = dealt[g.Name];
                    dealt[g.Name] = (had.Dealt + 1, had.Net + net, had.Won + (won ? 1 : 0));
                }
                for (int w = 0; w < waits.Length; w++)
                {
                    if (waits[w].Has(a, b, suited)) { times[w]++; now[w] = 0; }
                    else longest[w] = Math.Max(longest[w], ++now[w]);
                }
            }
        }
        return new SpinCards
        {
            Hands = hands,
            Tournaments = tournaments,
            Waiting = waiting,
            Flops = flops,
            ByHand = byHand,
            AverageEquity = hands > 0 ? equity / hands : null,
            Groups = defs.List.Select(g => new SpinCardCount(g.Name, g.Note, defs.Combos[g.Name], g.Good, dealt[g.Name].Dealt, hands, Math.Round(dealt[g.Name].Net, 2), dealt[g.Name].Won)).ToList(),
            Waits = waits.Select((w, i) => new SpinWait(w.Title, w.Odds, now[i], longest[i], times[i], hands, times[i] > 0)).ToList()
        };
    }
}
