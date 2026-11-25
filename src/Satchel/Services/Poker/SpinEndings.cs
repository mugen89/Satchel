namespace Satchel.Services.Poker;

/// <summary>
/// How you went out of a game (1.4.10): your place, your two cards, your stack in big blinds when the hand began, how many were
/// still in, who took the chips, and the all-in (when every card was shown with cards still to come).
/// </summary>
public sealed record SpinExit(SpinRow Row, string Combo, double StackBb, int Seated, string By, AllInRecord? AllIn)
{
    public bool HeadsUp => Seated == 2;
    /// <summary>The starting hand ("A7o"), "" when the cards aren't known.</summary>
    public string Hand => PokerText.ComboCards(Combo) is { Length: 2 } c ? PokerText.HandClass(c[0], c[1]) : "";
    /// <summary>"A♠ 7♥".</summary>
    public string Cards => PokerText.ComboCards(Combo) is { Length: 2 } c ? PokerText.Pretty(c[0]) + " " + PokerText.Pretty(c[1]) : "";
    /// <summary>When the chips went in: "ahead" (55%+), "flip", "behind" (45% or less); "" without such an all-in.</summary>
    public string Spot => AllIn is not { } a ? "" : a.Equity >= 0.55 ? "ahead" : a.Equity > 0.45 ? "flip" : "behind";
}

/// <summary>A game with a record in it: the game, the figure, what it means.</summary>
public sealed record SpinRecord(string Title, string Value, string Detail, SpinRow? Game);

/// <summary>
/// How your games end (1.4.10, Spin &amp; Go → Heads-up): getting to heads-up and winning it — against what your chips said when
/// it began (a stack's chance to win heads-up is about its share of the chips) — the first knockout and what follows it, the
/// players you knock out and the ones who knock you out, how you go out, how long the games last, and the records.
/// Places come from every game; the chips, knockouts and exits from hand histories worked out by 1.4.10 or later.
/// </summary>
public sealed class SpinEndings
{
    /// <summary>Games of three or more players whose place is known.</summary>
    public IReadOnlyList<SpinRow> Games { get; private init; } = [];
    public int HeadsUps { get; private init; }
    public int HeadsUpWins { get; private init; }
    /// <summary>Went out first (the last place).</summary>
    public int FirstOuts { get; private init; }
    /// <summary>Heads-ups whose start is in the hands: the game and your share of the chips then.</summary>
    public IReadOnlyList<(SpinRow Row, double Share)> Shares { get; private init; } = [];
    /// <summary>Games whose hands say how they ended (1.4.10 summaries).</summary>
    public IReadOnlyList<SpinRow> WithHands { get; private init; } = [];
    public int Knockouts { get; private init; }
    /// <summary>The first knockout: games where it was yours, someone else's while you were still in, or you went out first.</summary>
    public IReadOnlyList<SpinRow> FirstYours { get; private init; } = [];
    public IReadOnlyList<SpinRow> FirstTheirs { get; private init; } = [];
    public IReadOnlyList<SpinRow> FirstYou { get; private init; } = [];
    public IReadOnlyList<SpinExit> Exits { get; private init; } = [];
    /// <summary>Who knocked you out, most often first.</summary>
    public IReadOnlyList<(string Name, int Times)> KnockedOutBy { get; private init; } = [];
    /// <summary>Who you knocked out, most often first.</summary>
    public IReadOnlyList<(string Name, int Times)> YouKnockedOut { get; private init; } = [];
    public IReadOnlyList<SpinRecord> Records { get; private init; } = [];

    public double? HeadsUpReached => Games.Count > 0 ? (double)HeadsUps / Games.Count : null;
    public double? HeadsUpWon => HeadsUps > 0 ? (double)HeadsUpWins / HeadsUps : null;
    public double? FirstOutRate => Games.Count > 0 ? (double)FirstOuts / Games.Count : null;
    public double? AverageShare => Shares.Count > 0 ? Shares.Average(x => x.Share) : null;
    /// <summary>Heads-ups won among those whose chips are known, and the wins the chips gave (their shares added up).</summary>
    public int SharesWon => Shares.Count(x => x.Row.IsWin);
    public double ExpectedFromShares => Shares.Sum(x => x.Share);
    /// <summary>Your heads-up win rate minus your average share of the chips: above 0 = you win more heads-ups than your chips do.</summary>
    public double? HeadsUpEdge => Shares.Count > 0 ? (double)SharesWon / Shares.Count - ExpectedFromShares / Shares.Count : null;
    public double? ChipLeader => Shares.Count > 0 ? (double)Shares.Count(x => x.Share > 0.5) / Shares.Count : null;
    public double? KnockoutsPerGame => WithHands.Count > 0 ? (double)Knockouts / WithHands.Count : null;
    /// <summary>The first knockout was yours, of the games where someone else went out first.</summary>
    public double? FirstKnockoutYours => FirstYours.Count + FirstTheirs.Count > 0 ? (double)FirstYours.Count / (FirstYours.Count + FirstTheirs.Count) : null;

    /// <summary>The hands you played in a game (from its hand histories).</summary>
    public static int HandsIn(SpinRow r) => r.Hands?.Summary.Hands ?? 0;
    /// <summary>Heads-up hands in a game (1.4.10 summaries).</summary>
    public static int HeadsUpHandsIn(SpinRow r) => r.Hands?.Summary.Seated.Count(c => c == '2') ?? 0;

    public static SpinEndings Of(IReadOnlyList<SpinRow> rows)
    {
        var games = rows.Where(r => r.Place > 0 && r.Players >= 3).OrderBy(r => r.Start).ToList();
        var shares = new List<(SpinRow, double)>();
        var withHands = new List<SpinRow>();
        var yours = new List<SpinRow>();
        var theirs = new List<SpinRow>();
        var you = new List<SpinRow>();
        var exits = new List<SpinExit>();
        var outBy = new Dictionary<string, int>(StringComparer.Ordinal);
        var outedBy = new Dictionary<string, int>(StringComparer.Ordinal);
        int knockouts = 0;
        foreach (var r in games)
        {
            if (r.Hands?.Summary is not { Version: >= 5 } s || s.Hero.Length == 0 || s.Hands == 0) continue;
            withHands.Add(r);
            knockouts += s.HeroKnockouts;
            if (s.HeadsUpShare >= 0 && r.Place <= 2) shares.Add((r, s.HeadsUpShare));
            if (s.FirstOut.Length > 0)
            {
                if (s.FirstOut == s.Hero) you.Add(r);
                else if (s.FirstOutBy == s.Hero) yours.Add(r);
                else theirs.Add(r);
            }
            foreach (var name in s.HeroKnocked) outedBy[name] = outedBy.GetValueOrDefault(name) + 1;
            if (s.HeroOutAt >= 0 && s.HeroOutAt < s.HeroStacks.Count && r.Place > 1)
            {
                int i = s.HeroOutAt;
                double bb = i < s.BigBlinds.Count && s.BigBlinds[i] > 0 ? (double)s.HeroStacks[i] / s.BigBlinds[i] : 0;
                var allIn = s.HeroOutHand.Length > 0 ? s.AllIns.FirstOrDefault(x => x.HandId == s.HeroOutHand) : null;
                exits.Add(new SpinExit(r, i < s.HeroHoles.Count ? s.HeroHoles[i] : "", Math.Round(bb, 1), s.SeatedAt(i), s.HeroOutBy, allIn));
                if (s.HeroOutBy.Length > 0) outBy[s.HeroOutBy] = outBy.GetValueOrDefault(s.HeroOutBy) + 1;
            }
        }
        return new SpinEndings
        {
            Games = games,
            HeadsUps = games.Count(r => r.Place <= 2),
            HeadsUpWins = games.Count(r => r.IsWin),
            FirstOuts = games.Count(r => r.Place == r.Players),
            Shares = shares,
            WithHands = withHands,
            Knockouts = knockouts,
            FirstYours = yours,
            FirstTheirs = theirs,
            FirstYou = you,
            Exits = exits,
            KnockedOutBy = outBy.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.CurrentCulture).Select(kv => (kv.Key, kv.Value)).ToList(),
            YouKnockedOut = outedBy.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.CurrentCulture).Select(kv => (kv.Key, kv.Value)).ToList(),
            Records = RecordsOf(games, withHands, shares)
        };
    }

    private static List<SpinRecord> RecordsOf(List<SpinRow> games, List<SpinRow> withHands, List<(SpinRow Row, double Share)> shares)
    {
        var list = new List<SpinRecord>();
        string Hands(int n) => $"{n:#,0} hand{(n == 1 ? "" : "s")}";
        var counted = games.Where(r => HandsIn(r) > 0).ToList();
        if (counted.Where(r => r.IsWin).MinBy(HandsIn) is { } fast) list.Add(new SpinRecord("Fastest win", Hands(HandsIn(fast)), SpinBucket.When(fast.End), fast));
        if (counted.MaxBy(HandsIn) is { } longest) list.Add(new SpinRecord("Longest game", Hands(HandsIn(longest)), $"{(longest.IsWin ? "won" : longest.Place == 2 ? "2nd" : "3rd")} · {SpinBucket.When(longest.End)}", longest));
        if (withHands.Where(r => HeadsUpHandsIn(r) > 0).MaxBy(HeadsUpHandsIn) is { } hu) list.Add(new SpinRecord("Longest heads-up", Hands(HeadsUpHandsIn(hu)), $"{(hu.IsWin ? "won" : "lost")} · {SpinBucket.When(hu.End)}", hu));
        if (shares.Where(x => x.Row.IsWin).OrderBy(x => x.Share).FirstOrDefault() is { Row: not null } comeback)
            list.Add(new SpinRecord("Biggest comeback", $"from {comeback.Share:P0} of the chips", "won heads-up · " + SpinBucket.When(comeback.Row.End), comeback.Row));
        if (shares.Where(x => !x.Row.IsWin).OrderByDescending(x => x.Share).FirstOrDefault() is { Row: not null } lost)
            list.Add(new SpinRecord("Hardest heads-up loss", $"with {lost.Share:P0} of the chips", "lost heads-up · " + SpinBucket.When(lost.Row.End), lost.Row));
        var days = withHands.GroupBy(r => r.Start.Date).Select(g => (Day: g.Key, Kos: g.Sum(r => r.Hands!.Summary.HeroKnockouts), Last: g.MaxBy(r => r.End)!)).Where(d => d.Kos > 0).ToList();
        if (days.MaxBy(d => d.Kos) is { Kos: > 0 } best) list.Add(new SpinRecord("Most knockouts in a day", $"{best.Kos:#,0}", SpinBucket.When(best.Day), best.Last));
        // heads-ups won in a row
        int run = 0, bestRun = 0;
        SpinRow? runEnd = null;
        foreach (var r in games.Where(r => r.Place <= 2))
        {
            run = r.IsWin ? run + 1 : 0;
            if (run > bestRun) { bestRun = run; runEnd = r; }
        }
        if (bestRun >= 2) list.Add(new SpinRecord("Heads-ups won in a row", $"{bestRun:#,0}", "up to " + SpinBucket.When(runEnd!.End), runEnd));
        return list;
    }
}
