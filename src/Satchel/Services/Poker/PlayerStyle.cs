namespace Satchel.Services.Poker;

/// <summary>Something about how a player plays, against the average opponent at your tables.</summary>
public sealed record StyleTrait(string Key, string Name, double? Them, double? Pool, int Chances, string Meaning)
{
    /// <summary>How unusual it is: the gap in standard errors at their number of chances (0 when there's too little to tell).</summary>
    public double Z => Them is { } t && Pool is { } p && Chances >= 8 && p is > 0 and < 1 ? (t - p) / Math.Sqrt(p * (1 - p) / Chances) : 0;
    public bool Notable => Math.Abs(Z) >= 1.64;
    public int Direction => Notable ? Math.Sign(Z) : 0;
}

/// <summary>A dot on the style map: VPIP across, the share of played hands raised up.</summary>
public sealed record StylePoint(double X, double Y, string Label, int Kind, string Tip)
{
    public const int Them = 0, You = 1, Pool = 2, Other = 3;
}

/// <summary>A player's style worked out from their counts: a type, what stands out, how to play them.</summary>
public sealed class StyleProfile
{
    public string Label { get; init; } = "";
    public string Summary { get; init; } = "";
    public IReadOnlyList<string> Chips { get; init; } = [];
    public IReadOnlyList<StyleTrait> Traits { get; init; } = [];
    public IReadOnlyList<string> Tips { get; init; } = [];
    /// <summary>Enough hands to say anything (20+).</summary>
    public bool Known { get; init; }
}

/// <summary>
/// Styles of play (1.4.9, Head to head → Their style): the classic four types from how many hands someone plays and how many
/// of those they raise, sharpened by everything else the hands count (shoves, calls of an all-in, limps, steals, 3-bets,
/// c-bets and folding to them, aggression street by street, showdowns), each against the average opponent at your tables —
/// with how sure it is — and what to do about it. Ranges are estimated from how often they do something: shoving 30% of
/// hands is about the strongest 30% (by how a hand does against a random one), with the hands they actually showed.
/// </summary>
public static class PlayerStyle
{
    private static readonly Lazy<IReadOnlyList<(string Hand, int Combos, double Equity)>> OrderLazy = new(BuildOrder);

    /// <summary>The 169 starting hands from strongest to weakest against a random hand, with their combinations.</summary>
    public static IReadOnlyList<(string Hand, int Combos, double Equity)> Order => OrderLazy.Value;

    /// <summary>The strongest hands that make up <paramref name="fraction"/> of all 1,326 starting combinations.</summary>
    public static HashSet<string> TopRange(double fraction)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (fraction <= 0) return set;
        double want = Math.Min(1, fraction) * 1326, have = 0;
        foreach (var (hand, combos, _) in Order)
        {
            if (have >= want - combos / 2.0) break;
            set.Add(hand);
            have += combos;
        }
        return set;
    }

    public static int Combos(string hand) => hand.Length == 2 ? 6 : hand.EndsWith('s') ? 4 : 12;

    /// <summary>
    /// Each starting hand against one random hand, the whole board to come (a seeded sample, the same every time): the order
    /// used for estimated ranges. About 80 ms once.
    /// </summary>
    private static IReadOnlyList<(string Hand, int Combos, double Equity)> BuildOrder()
    {
        const string ranks = "23456789TJQKA";
        var list = new List<(string, int, double)>(169);
        var rng = new Random(169_2026);
        const int trials = 1600;
        Span<int> deck = stackalloc int[52];
        Span<int> seven = stackalloc int[7];
        Span<int> other = stackalloc int[7];
        for (int hi = 12; hi >= 0; hi--)
            for (int lo = hi; lo >= 0; lo--)
                foreach (bool suited in hi == lo ? new[] { false } : new[] { true, false })
                {
                    // cards are rank × 4 + suit (the evaluator's encoding)
                    int a = hi * 4, b = lo * 4 + (suited ? 0 : 1);
                    string name = hi == lo ? $"{ranks[hi]}{ranks[lo]}" : $"{ranks[hi]}{ranks[lo]}{(suited ? 's' : 'o')}";
                    int n = 0;
                    for (int c = 0; c < 52; c++) if (c != a && c != b) deck[n++] = c;
                    double score = 0;
                    for (int t = 0; t < trials; t++)
                    {
                        // seven cards from the 50 left: two for the other player, five for the board (a partial shuffle)
                        for (int k = 0; k < 7; k++)
                        {
                            int j = k + rng.Next(n - k);
                            (deck[k], deck[j]) = (deck[j], deck[k]);
                        }
                        seven[0] = a; seven[1] = b;
                        other[0] = deck[0]; other[1] = deck[1];
                        for (int k = 0; k < 5; k++) { seven[2 + k] = deck[2 + k]; other[2 + k] = deck[2 + k]; }
                        int mine = HandRank.Evaluate(seven), theirs = HandRank.Evaluate(other);
                        score += mine > theirs ? 1 : mine == theirs ? 0.5 : 0;
                    }
                    list.Add((name, hi == lo ? 6 : suited ? 4 : 12, score / trials));
                }
        return list.OrderByDescending(x => x.Item3).ToList();
    }

    /// <summary>What the four types are: loose plays half the hands or more; aggressive raises more than half of what it plays.</summary>
    public static string TypeOf(double vpip, double raiseShare) => (vpip >= 0.5, raiseShare >= 0.55) switch
    {
        (true, true) => "Loose-aggressive",
        (true, false) => "Loose-passive",
        (false, true) => "Tight-aggressive",
        _ => "Tight-passive"
    };

    public static double? RaiseShare(PlayerCounts c) => c.Vpip > 0 ? (double)c.Pfr / c.Vpip : null;

    /// <summary>The traits compared (their rate, the average opponent's, how many chances they had, what a gap means).</summary>
    public static List<StyleTrait> Traits(PlayerCounts c, PlayerCounts pool)
    {
        StyleTrait T(string key, string name, int part, int whole, int poolPart, int poolWhole, string meaning) =>
            new(key, name, PlayerCounts.Rate(part, whole), PlayerCounts.Rate(poolPart, poolWhole), whole, meaning);
        var list = new List<StyleTrait>
        {
            T("vpip", "Plays a hand (VPIP)", c.Vpip, c.Hands, pool.Vpip, pool.Hands, "how many hands they put chips in with on purpose"),
            T("pfr", "Raises before the flop", c.Pfr, c.Hands, pool.Pfr, pool.Hands, "how many hands they raise"),
            T("shove", "Shoves first in", c.OpenShove, c.OpenOpp, pool.OpenShove, pool.OpenOpp, "opening all-in when nobody's in yet"),
            T("open", "Opens first in", c.Open, c.OpenOpp, pool.Open, pool.OpenOpp, "raising (all-in or not) when nobody's in yet"),
            T("limp", "Limps first in", c.Limp, c.OpenOpp, pool.Limp, pool.OpenOpp, "just calling the big blind when first in"),
            T("callshove", "Calls an all-in", c.CalledShove, c.FacedShove, pool.CalledShove, pool.FacedShove, "calling a shove before the flop"),
            T("steal", "Steals", c.Steal, c.StealOpp, pool.Steal, pool.StealOpp, "opening from the button or small blind"),
            T("foldsteal", "Folds the big blind to a steal", c.FoldToSteal, c.FoldToStealOpp, pool.FoldToSteal, pool.FoldToStealOpp, "giving up the big blind to a steal"),
            T("bbdefend", "Defends the big blind", c.BbCall + c.Bb3Bet, c.BbDefendOpp, pool.BbCall + pool.Bb3Bet, pool.BbDefendOpp, "calling or re-raising one raise in the big blind"),
            T("3bet", "Re-raises (3-bet)", c.ThreeBet, c.ThreeBetOpp, pool.ThreeBet, pool.ThreeBetOpp, "re-raising a raise"),
            T("fold3bet", "Folds to a re-raise", c.FoldTo3Bet, c.FoldTo3BetOpp, pool.FoldTo3Bet, pool.FoldTo3BetOpp, "giving up after raising and being re-raised"),
            T("iso", "Raises limpers", c.Iso, c.IsoOpp, pool.Iso, pool.IsoOpp, "raising when only limps are in"),
            T("cbet", "C-bets the flop", c.Cbet, c.CbetOpp, pool.Cbet, pool.CbetOpp, "betting the flop after raising before it"),
            T("foldcbet", "Folds to a c-bet", c.FoldToCbet, c.FoldToCbetOpp, pool.FoldToCbet, pool.FoldToCbetOpp, "giving up to the raiser's flop bet"),
            T("flopagg", "Aggressive on the flop", c.FlopAgg, c.FlopActs, pool.FlopAgg, pool.FlopActs, "bets and raises of their flop actions"),
            T("turnagg", "Aggressive on the turn", c.TurnAgg, c.TurnActs, pool.TurnAgg, pool.TurnActs, "bets and raises of their turn actions"),
            T("riveragg", "Aggressive on the river", c.RiverAgg, c.RiverActs, pool.RiverAgg, pool.RiverActs, "bets and raises of their river actions"),
            T("foldflop", "Folds to a flop bet", c.FlopFoldToBet, c.FlopFacedBet, pool.FlopFoldToBet, pool.FlopFacedBet, "giving up to any bet on the flop"),
            T("foldriver", "Folds to a river bet", c.RiverFoldToBet, c.RiverFacedBet, pool.RiverFoldToBet, pool.RiverFacedBet, "giving up to a bet on the river"),
            T("checkraise", "Check-raises the flop", c.CheckRaise, c.CheckRaiseOpp, pool.CheckRaise, pool.CheckRaiseOpp, "checking, then raising a bet"),
            T("donk", "Leads into the raiser", c.Donk, c.DonkOpp, pool.Donk, pool.DonkOpp, "betting the flop into the one who raised before it"),
            T("wtsd", "Goes to showdown", c.Showdowns, c.SawFlop, pool.Showdowns, pool.SawFlop, "of the flops they see"),
            T("wsd", "Wins at showdown", c.WonShowdown, c.Showdowns, pool.WonShowdown, pool.Showdowns, "of their showdowns — high: they show up with the goods"),
            T("wwsf", "Wins when they see the flop", c.WonSawFlop, c.SawFlop, pool.WonSawFlop, pool.SawFlop, "won chips after seeing a flop"),
        };
        return list;
    }

    /// <summary>A profile: the type, the chips (what stands out, in a few words), the traits strongest first, and tips.</summary>
    public static StyleProfile Profile(PlayerCounts c, PlayerCounts pool)
    {
        var traits = Traits(c, pool);
        if (c.Hands < 20 || c.VpipRate is not { } vpip)
            return new StyleProfile { Label = "Not enough hands yet", Summary = $"{c.Hands} hand{(c.Hands == 1 ? "" : "s")} so far — a style shows after 20.", Traits = traits, Known = false };
        var share = RaiseShare(c) ?? 0;
        var type = TypeOf(vpip, share);
        StyleTrait Get(string key) => traits.First(t => t.Key == key);
        int Dir(string key) => Get(key).Direction;
        var chips = new List<string>();
        var tips = new List<string>();
        string Pc(double? v) => v is { } x ? x.ToString(x < 0.1 && x > 0 ? "0.0%" : "0%", System.Globalization.CultureInfo.CurrentCulture) : "—";
        string Vs(string key) { var t = Get(key); return $"{Pc(t.Them)} (average opponent {Pc(t.Pool)})"; }

        if (Dir("shove") > 0) { chips.Add("Shoves a lot"); tips.Add($"They shove first in {Vs("shove")}: call their shoves wider than you would against most players — their range is weaker."); }
        else if (Dir("shove") < 0 && Get("shove").Them is < 0.08) { chips.Add("Rarely shoves"); tips.Add($"They rarely open all-in ({Vs("shove")}): when they do, it's a strong hand — fold the marginal ones."); }
        if (Dir("callshove") > 0) { chips.Add("Calls all-ins wide"); tips.Add($"They call an all-in {Vs("callshove")}: shove for value with more hands, bluff-shove less."); }
        else if (Dir("callshove") < 0) { chips.Add("Tight caller"); tips.Add($"They call an all-in only {Vs("callshove")}: shove wider against them — they fold most hands."); }
        if (Dir("limp") > 0) { chips.Add("Limps"); tips.Add($"They limp first in {Vs("limp")}: raise their limps (isolate) with a wide range."); }
        if (Dir("foldsteal") > 0) { chips.Add("Gives up the big blind"); tips.Add($"In the big blind they fold to a steal {Vs("foldsteal")}: steal from the button and small blind often."); }
        else if (Dir("bbdefend") > 0) { chips.Add("Defends the big blind"); tips.Add($"They defend the big blind {Vs("bbdefend")}: steal less with weak hands, raise good ones bigger."); }
        if (Dir("3bet") > 0) { chips.Add("Re-raises a lot"); tips.Add($"They 3-bet {Vs("3bet")}: open a little tighter, and be ready to shove over them with strong hands."); }
        if (Dir("fold3bet") > 0) { chips.Add("Folds to re-raises"); tips.Add($"After raising they fold to a re-raise {Vs("fold3bet")}: re-raise them as a bluff more often."); }
        if (Dir("foldcbet") > 0) { chips.Add("Folds to c-bets"); tips.Add($"They fold to a c-bet {Vs("foldcbet")}: bet the flop after raising, whatever you hit."); }
        else if (Dir("foldcbet") < 0) { chips.Add("Sticky after the flop"); tips.Add($"They fold to a c-bet only {Vs("foldcbet")}: c-bet for value, give up more often with nothing."); }
        if (Dir("cbet") > 0 && Dir("foldflop") >= 0) chips.Add("C-bets a lot");
        if (Dir("flopagg") > 0 || Dir("turnagg") > 0 || Dir("riveragg") > 0)
        {
            chips.Add("Aggressive after the flop");
            if (Dir("wsd") < 0) tips.Add($"They bet and raise a lot after the flop but win only {Vs("wsd")} of their showdowns: call them down lighter.");
        }
        else if (Dir("flopagg") < 0 && Dir("turnagg") <= 0) { chips.Add("Passive after the flop"); tips.Add("They seldom bet or raise after the flop: when they do, believe it."); }
        if (Dir("wtsd") > 0) { chips.Add("Goes to showdown"); tips.Add($"They go to showdown {Vs("wtsd")} of their flops: value-bet thinner, bluff them less."); }
        if (Dir("foldriver") > 0) tips.Add($"They fold to a river bet {Vs("foldriver")}: a river bet takes it down often.");
        if (Dir("checkraise") > 0) chips.Add("Check-raises");
        if (Dir("donk") > 0) chips.Add("Leads into the raiser");
        if (Dir("steal") > 0) chips.Add("Steals");
        if (vpip >= 0.75 && share >= 0.7) { chips.Insert(0, "Maniac"); }
        else if (vpip >= 0.6 && share < 0.4) { chips.Insert(0, "Calling station"); }
        else if (vpip < 0.25) { chips.Insert(0, "Nit"); tips.Add($"They play only {Pc(vpip)} of hands: steal their blinds, get out of the way when they raise."); }
        if (tips.Count == 0) tips.Add("Nothing clearly unusual yet — they play much like your average opponent. More hands will show more.");
        var notable = traits.Where(t => t.Notable).OrderByDescending(t => Math.Abs(t.Z)).ToList();
        var summary = $"{type}: plays {Pc(vpip)} of hands and raises {Pc(share)} of them"
                      + (Get("shove").Them is { } s && Get("shove").Chances >= 8 ? $", shoves first in {Pc(s)}" : "")
                      + (Get("callshove").Them is { } cs && Get("callshove").Chances >= 5 ? $", calls an all-in {Pc(cs)}" : "") + "."
                      + (notable.Count > 0 ? $" Stands out most: {notable[0].Name.ToLowerInvariant()} ({Pc(notable[0].Them)} against {Pc(notable[0].Pool)})." : "");
        return new StyleProfile
        {
            Label = type,
            Summary = summary,
            Chips = chips.Distinct().Take(8).ToList(),
            Traits = traits.OrderByDescending(t => t.Notable).ThenByDescending(t => Math.Abs(t.Z)).ToList(),
            Tips = tips.Distinct().Take(6).ToList(),
            Known = true
        };
    }
}
