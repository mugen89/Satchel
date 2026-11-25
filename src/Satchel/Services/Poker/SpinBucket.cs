using System.Globalization;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services.Poker;

/// <summary>A goal of your own on the hand bucket list (kept in Gamble's encrypted settings).</summary>
public sealed class SpinBucketGoal
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Title { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? DoneAt { get; set; }
}

/// <summary>
/// One line of the hand bucket list: what it is, whether it's done (and when first, how often), how far along a collection
/// is ("9 of 13 pocket pairs"), and the game it first happened in.
/// </summary>
public sealed record SpinBucketItem(string Key, string Category, string Title, string Detail, string Glyph)
{
    public bool Done { get; init; }
    public int Count { get; init; }
    /// <summary>For a collection: how many of <see cref="Goal"/> (0 = not a collection).</summary>
    public int Progress { get; init; }
    public int Goal { get; init; }
    public DateTime? FirstAt { get; init; }
    public string HandId { get; init; } = "";
    public string Cards { get; init; } = "";
    public SpinRow? Game { get; init; }
    public SpinBucketGoal? Own { get; init; }
    public double Fraction => Goal > 0 ? Math.Clamp((double)Progress / Goal, 0, 1) : Done ? 1 : 0;
    public bool IsCollection => Goal > 0;
    public bool HasGame => Game != null;
    public bool IsOwn => Own != null;
    public bool HasDetail => Detail.Length > 0;
    public bool HasCards => Cards.Length > 0;
    /// <summary>"first 12 Nov 2026 · ×3", "9 of 13", "not yet".</summary>
    public string WhenText => Done
        ? (FirstAt is { } at ? "first " + at.ToString("d MMM yyyy", CultureInfo.CurrentCulture) : "done") + (Count > 1 && !IsCollection ? $" · ×{Count:#,0}" : "")
        : IsCollection ? $"{Progress:#,0} of {Goal:#,0}" : "not yet";
}

/// <summary>A starting hand on the bucket list's grid: won with it or not, how often, first when.</summary>
public sealed record SpinBucketHand(string Hand, int Row, int Column, int Dealt, int Won, DateTime? FirstWon, SpinRow? Game);

/// <summary>
/// One exact starting hand, suits and all (1.4.10, the bucket list's big grid): its two cards (the higher first), how often you
/// were dealt it, how often it won you a pot, the big blinds it made, and the first win.
/// </summary>
public sealed record SpinCombo(string Combo, int High, int Low, int Dealt, int Won, double NetBb, DateTime? FirstWon, SpinRow? Game)
{
    /// <summary>"A♠ K♥".</summary>
    public string Text => PokerText.Pretty(High) + " " + PokerText.Pretty(Low);
    public string HighCard => PokerText.Pretty(High);
    public string LowCard => PokerText.Pretty(Low);
    /// <summary>Hearts and diamonds are drawn red.</summary>
    public bool HighIsRed => PokerText.SuitOf(High) is 1 or 2;
    public bool LowIsRed => PokerText.SuitOf(Low) is 1 or 2;
    /// <summary>Where it sits in its hand's square of suits: the row is the higher card's suit, the column the lower card's (spades first).</summary>
    public int SuitRow => 3 - PokerText.SuitOf(High);
    public int SuitColumn => 3 - PokerText.SuitOf(Low);
    public bool IsWon => Won > 0;
    public bool IsDealt => Dealt > 0;
    public bool HasGame => Game != null;
    /// <summary>"dealt 4 · won 2 · +3.5 bb".</summary>
    public string CountsText => Dealt == 0 ? "not dealt yet"
        : $"dealt {Dealt:#,0} · won {Won:#,0}" + (Math.Abs(NetBb) >= 0.05 ? $" · {(NetBb > 0 ? "+" : "−")}{Math.Abs(NetBb).ToString("0.#", CultureInfo.CurrentCulture)} bb" : "");
    public string FirstText => FirstWon is { } at ? "first won " + SpinBucket.When(at) : Dealt > 0 ? "not won yet" : "";
}

/// <summary>A starting hand ("AKo") with its exact hands: six for a pair, four suited, twelve offsuit.</summary>
public sealed record SpinComboHand(string Hand, int Row, int Column, IReadOnlyList<SpinCombo> Combos)
{
    public int Dealt => Combos.Sum(c => c.Dealt);
    public int Won => Combos.Sum(c => c.Won);
    public int WonCombos => Combos.Count(c => c.Won > 0);
    public int DealtCombos => Combos.Count(c => c.Dealt > 0);
    public bool Complete => Combos.Count > 0 && WonCombos == Combos.Count;
    public bool IsPair => Row == Column;
    public bool IsSuited => Row < Column;
    /// <summary>"AKo · 7 of 12 won".</summary>
    public string Summary => $"{Hand} · {WonCombos} of {Combos.Count} won";
}

/// <summary>
/// The hand bucket list (1.4.9): hands and moments worth having once — a royal flush, quads, flopping a set, winning with 7-2,
/// every pocket pair, an all-in won at 20%, a double knockout, a 100× pool, ten wins in a row — worked out from the games and
/// their hand histories, with the first time each happened. Plus goals of your own, ticked by hand.
/// </summary>
public static class SpinBucket
{
    public const string Ranks = "AKQJT98765432";

    public static string HandAt(int row, int col) =>
        row == col ? $"{Ranks[row]}{Ranks[col]}" : row < col ? $"{Ranks[row]}{Ranks[col]}s" : $"{Ranks[col]}{Ranks[row]}o";

    /// <summary>The 169 starting hands: dealt, won with, first won (by the tournament's first hand), the game.</summary>
    public static List<SpinBucketHand> Hands(IReadOnlyList<SpinRow> rows)
    {
        var dealt = new Dictionary<string, int>(StringComparer.Ordinal);
        var won = new Dictionary<string, int>(StringComparer.Ordinal);
        var first = new Dictionary<string, (DateTime At, SpinRow Row)>(StringComparer.Ordinal);
        foreach (var r in rows.OrderBy(r => r.Start))
        {
            if (r.Hands?.Summary is not { } s) continue;
            foreach (var (hand, c) in s.HeroByCards)
            {
                dealt[hand] = dealt.GetValueOrDefault(hand) + c.Dealt;
                if (c.Won <= 0) continue;
                won[hand] = won.GetValueOrDefault(hand) + c.Won;
                var at = s.First == default ? r.Start : s.First;
                if (!first.TryGetValue(hand, out var f) || at < f.At) first[hand] = (at, r);
            }
        }
        var list = new List<SpinBucketHand>(169);
        for (int row = 0; row < 13; row++)
            for (int col = 0; col < 13; col++)
            {
                var h = HandAt(row, col);
                first.TryGetValue(h, out var f);
                list.Add(new SpinBucketHand(h, row, col, dealt.GetValueOrDefault(h), won.GetValueOrDefault(h), won.ContainsKey(h) ? f.At : null, won.ContainsKey(h) ? f.Row : null));
            }
        return list;
    }

    /// <summary>
    /// The 1,326 exact starting hands as the 169 in grid order (1.4.10), each with its suits: dealt, won a pot with, big blinds,
    /// the first win. From the hand-by-hand cards (summaries worked out by 1.4.10 or later).
    /// </summary>
    public static List<SpinComboHand> Combos(IReadOnlyList<SpinRow> rows)
    {
        var counts = new Dictionary<string, (int Dealt, int Won, double Net)>(StringComparer.Ordinal);
        var first = new Dictionary<string, (DateTime At, SpinRow Row)>(StringComparer.Ordinal);
        foreach (var r in rows)
        {
            if (r.Hands?.Summary is not { HasHoles: true } s) continue;
            var at = s.First == default ? r.Start : s.First;
            for (int i = 0; i < s.HeroHoles.Count; i++)
            {
                var combo = s.HeroHoles[i];
                if (combo.Length != 4) continue;
                bool won = s.TookPotAt(i);
                var had = counts.GetValueOrDefault(combo);
                counts[combo] = (had.Dealt + 1, had.Won + (won ? 1 : 0), had.Net + s.NetBbAt(i));
                if (won && (!first.TryGetValue(combo, out var f) || at < f.At)) first[combo] = (at, r);
            }
        }
        var list = new List<SpinComboHand>(169);
        for (int row = 0; row < 13; row++)
            for (int col = 0; col < 13; col++)
            {
                var combos = new List<SpinCombo>(12);
                foreach (var (high, low) in CombosOf(row, col))
                {
                    var key = PokerText.ComboText(high, low);
                    var c = counts.GetValueOrDefault(key);
                    bool hasFirst = first.TryGetValue(key, out var f);
                    combos.Add(new SpinCombo(key, high, low, c.Dealt, c.Won, Math.Round(c.Net, 2), hasFirst ? f.At : null, hasFirst ? f.Row : null));
                }
                list.Add(new SpinComboHand(HandAt(row, col), row, col, combos));
            }
        return list;
    }

    /// <summary>
    /// The exact hands of the grid's cell (row, column) as card pairs, the higher card first, spades first: a pair's six, a suited
    /// hand's four (above the diagonal), an offsuit hand's twelve (below it).
    /// </summary>
    public static IEnumerable<(int High, int Low)> CombosOf(int row, int col)
    {
        if (row == col)
        {
            int r = 12 - row;
            for (int s1 = 3; s1 >= 0; s1--)
                for (int s2 = s1 - 1; s2 >= 0; s2--)
                    yield return (r * 4 + s1, r * 4 + s2);
        }
        else if (row < col)
        {
            int hi = 12 - row, lo = 12 - col;
            for (int s = 3; s >= 0; s--) yield return (hi * 4 + s, lo * 4 + s);
        }
        else
        {
            int hi = 12 - col, lo = 12 - row;
            for (int s1 = 3; s1 >= 0; s1--)
                for (int s2 = 3; s2 >= 0; s2--)
                    if (s1 != s2) yield return (hi * 4 + s1, lo * 4 + s2);
        }
    }

    /// <summary>Every item, in its category order; <paramref name="hidden"/> = keys of items taken off the list.</summary>
    public static List<SpinBucketItem> Build(IReadOnlyList<SpinRow> rows, IReadOnlyList<SpinBucketGoal> own, IReadOnlyCollection<string>? hidden = null)
    {
        var list = new List<SpinBucketItem>();
        var games = rows.OrderBy(r => r.End).ThenBy(r => r.Game.Id).ToList();
        var withHands = games.Where(r => r.Hands?.Summary != null).ToList();
        // feats from the hands, added up with the first time and its game
        var feats = new Dictionary<string, (FeatRecord Feat, SpinRow Row)>(StringComparer.Ordinal);
        foreach (var r in withHands)
            foreach (var (key, f) in r.Hands!.Summary.Feats)
            {
                if (!feats.TryGetValue(key, out var had)) { feats[key] = (Copy(f), r); continue; }
                bool earlier = f.Count > 0 && f.At < had.Feat.At;
                had.Feat.Add(f);
                if (earlier) feats[key] = (had.Feat, r);
            }
        static FeatRecord Copy(FeatRecord f) { var c = new FeatRecord(); c.Add(f); return c; }

        SpinBucketItem Feat(string key, string category, string title, string detail, string glyph, bool needWin)
        {
            if (!feats.TryGetValue(key, out var x)) return new SpinBucketItem(key, category, title, detail, glyph);
            int count = needWin ? x.Feat.Won : x.Feat.Count;
            var extra = needWin && x.Feat.Count > x.Feat.Won ? $" · made {x.Feat.Count}, won {x.Feat.Won}" : "";
            return new SpinBucketItem(key, category, title, detail + extra, glyph)
            {
                Done = count > 0, Count = count, FirstAt = x.Feat.At, HandId = x.Feat.HandId, Cards = Cards(x.Feat), Game = x.Row
            };
        }

        // ----- made by the river (and the pot was yours) -----
        const string made = "Made hands";
        list.Add(Feat("made:Royal flush", made, "A royal flush", "Ace-high straight flush — the best hand there is", Glyphs.Sparkle, false));
        list.Add(Feat("made:Straight flush", made, "Win with a straight flush", "Five in a row, all one suit", Glyphs.StarFilled, true));
        list.Add(Feat("made:Four of a kind", made, "Win with four of a kind", "Quads", Glyphs.Grid, true));
        list.Add(Feat("made:Full house", made, "Win with a full house", "Three of a kind and a pair", Glyphs.Home, true));
        list.Add(Feat("made:Flush", made, "Win with a flush", "Five of one suit", Glyphs.Drop, true));
        list.Add(Feat("made:Straight", made, "Win with a straight", "Five in a row", Glyphs.Sort, true));
        list.Add(Feat("made:Set", made, "Win with a set", "A pocket pair that hit three of a kind", Glyphs.Diamond, true));

        // ----- flopped -----
        const string flop = "Flopped";
        list.Add(Feat("flop:Set", flop, "Flop a set", "Your pocket pair hit on the flop", Glyphs.Diamond, false));
        list.Add(Feat("flop:Straight", flop, "Flop a straight", "", Glyphs.Sort, false));
        list.Add(Feat("flop:Flush", flop, "Flop a flush", "", Glyphs.Drop, false));
        list.Add(Feat("flop:Full house", flop, "Flop a full house", "", Glyphs.Home, false));
        list.Add(Feat("flop:Four of a kind", flop, "Flop four of a kind", "", Glyphs.Grid, false));
        var sf = Feat("flop:Straight flush", flop, "Flop a straight flush", "", Glyphs.StarFilled, false);
        if (!sf.Done && feats.ContainsKey("flop:Royal flush")) sf = Feat("flop:Royal flush", flop, "Flop a straight flush", "A royal one, even", Glyphs.Sparkle, false) with { Key = "flop:Straight flush" };
        list.Add(sf);

        // ----- starting hands -----
        const string start = "Starting hands";
        var hands = Hands(games).ToDictionary(h => h.Hand, StringComparer.Ordinal);
        SpinBucketItem One(string hand, string title, string detail)
        {
            var h = hands[hand];
            return new SpinBucketItem("hand:" + hand, start, title, detail, Glyphs.Card) { Done = h.Won > 0, Count = h.Won, FirstAt = h.FirstWon, Cards = hand, Game = h.Game };
        }
        SpinBucketItem Set(string key, string title, string detail, IReadOnlyList<string> set)
        {
            var got = set.Where(x => hands[x].Won > 0).ToList();
            var last = got.Select(x => hands[x]).Where(x => x.FirstWon != null).OrderBy(x => x.FirstWon).LastOrDefault();
            var missing = set.Where(x => hands[x].Won == 0).ToList();
            var more = missing.Count is > 0 and <= 6 ? " · still to win: " + string.Join(", ", missing) : "";
            return new SpinBucketItem(key, start, title, detail + more, Glyphs.Checklist)
            {
                Done = got.Count == set.Count, Progress = got.Count, Goal = set.Count, Count = got.Count, FirstAt = got.Count == set.Count ? last?.FirstWon : null, Game = got.Count == set.Count ? last?.Game : null
            };
        }
        list.Add(One("AA", "Win with pocket aces", "The best start"));
        list.Add(One("72o", "Win with 7-2 offsuit", "The worst starting hand there is"));
        list.Add(One("32o", "Win with 3-2 offsuit", "Almost as bad"));
        list.Add(Set("set:pairs", "Win with every pocket pair", "22 to AA", "AA KK QQ JJ TT 99 88 77 66 55 44 33 22".Split(' ')));
        list.Add(Set("set:suitedaces", "Win with every suited ace", "A2s to AKs", "AKs AQs AJs ATs A9s A8s A7s A6s A5s A4s A3s A2s".Split(' ')));
        list.Add(Set("set:connectors", "Win with every suited connector", "32s to KQs", "KQs QJs JTs T9s 98s 87s 76s 65s 54s 43s 32s".Split(' ')));
        list.Add(Set("set:broadway", "Win with every two Broadway cards", "Ace to ten, suited and offsuit",
            new[] { "AKs", "AQs", "AJs", "ATs", "KQs", "KJs", "KTs", "QJs", "QTs", "JTs", "AKo", "AQo", "AJo", "ATo", "KQo", "KJo", "KTo", "QJo", "QTo", "JTo" }));
        list.Add(Set("set:all", "Win with all 169 starting hands", "Every pair, every suited and offsuit pair of cards", hands.Keys.ToList()));

        // ----- every exact hand, suits and all (1.4.10) -----
        var combos = Combos(games);
        var every = combos.SelectMany(h => h.Combos).ToList();
        int wonCombos = every.Count(c => c.IsWon);
        bool known = withHands.Any(r => r.Hands!.Summary.HasHoles);
        var lastCombo = wonCombos == every.Count ? every.Where(c => c.FirstWon != null).MaxBy(c => c.FirstWon) : null;
        list.Add(new SpinBucketItem("set:combos", start, "Win with all 1,326 starting hands", "Suits and all — A♠K♥ and A♥K♠ are two" + (known || withHands.Count == 0 ? "" : " · counted once your hands are worked out again"), Glyphs.Checklist)
        {
            Done = wonCombos == every.Count, Progress = wonCombos, Goal = every.Count, Count = wonCombos, FirstAt = lastCombo?.FirstWon, Game = lastCombo?.Game
        });
        var complete = combos.Where(h => h.Complete).Select(h => (Hand: h, Last: h.Combos.MaxBy(c => c.FirstWon)!)).OrderBy(x => x.Last.FirstWon).ToList();
        var closest = combos.Where(h => !h.Complete && h.WonCombos > 0).OrderBy(h => h.Combos.Count - h.WonCombos).ThenByDescending(h => (double)h.WonCombos / h.Combos.Count).FirstOrDefault();
        list.Add(new SpinBucketItem("combo:complete", start, "Win with every suit of one starting hand", complete.Count > 0
            ? "done: " + string.Join(", ", complete.Take(8).Select(x => x.Hand.Hand)) + (complete.Count > 8 ? $" and {complete.Count - 8} more" : "")
            : closest != null ? $"closest: {closest.Hand}, {closest.WonCombos} of {closest.Combos.Count}" : "All four of a suited hand, all six of a pair or all twelve offsuit", Glyphs.Checklist)
        {
            Done = complete.Count > 0, Count = complete.Count, FirstAt = complete.Count > 0 ? complete[0].Last.FirstWon : null, Game = complete.Count > 0 ? complete[0].Last.Game : null
        });
        var aces = combos.First(h => h.Hand == "AA");
        var acesLast = aces.Complete ? aces.Combos.MaxBy(c => c.FirstWon) : null;
        list.Add(new SpinBucketItem("combo:aces", start, "Win with all six pocket aces", string.Join(" ", aces.Combos.Select(c => c.Text.Replace(" ", ""))), Glyphs.Checklist)
        {
            Done = aces.Complete, Progress = aces.WonCombos, Goal = aces.Combos.Count, Count = aces.WonCombos, FirstAt = acesLast?.FirstWon, Game = acesLast?.Game
        });

        // ----- all-ins -----
        const string allIn = "All-ins";
        var allIns = withHands.SelectMany(r => r.Hands!.Summary.AllIns.Select(x => (Rec: x, Row: r))).OrderBy(x => x.Rec.At).ToList();
        SpinBucketItem AllIn(string key, string title, string detail, Func<AllInRecord, bool> hit)
        {
            var hits = allIns.Where(x => hit(x.Rec)).ToList();
            var f = hits.FirstOrDefault();
            return new SpinBucketItem(key, allIn, title, detail, Glyphs.Lightning)
            {
                Done = hits.Count > 0, Count = hits.Count, FirstAt = f.Rec?.At, HandId = f.Rec?.HandId ?? "", Cards = f.Rec is { } a ? $"{a.Cards} against {a.Against}" : "", Game = f.Row
            };
        }
        list.Add(AllIn("allin:underdog", "Win an all-in as the underdog", "Behind when the chips went in, and won", x => x.Won && x.Equity < 0.5));
        list.Add(AllIn("allin:20", "Win an all-in at 20% or less", "A real suckout", x => x.Won && x.Equity <= 0.2));
        list.Add(AllIn("allin:5", "Win an all-in at 5% or less", "A miracle", x => x.Won && x.Equity <= 0.05));
        list.Add(AllIn("allin:3way", "Win an all-in against two players", "Everyone in, and you took it", x => x.Won && x.Opponents >= 2));
        // all-ins won in a row
        int bestRow = 0, rowNow = 0;
        (AllInRecord? Rec, SpinRow? Row) fiveAt = (null, null);
        foreach (var (rec, row) in allIns)
        {
            if (rec.Net == 0) continue; // a split doesn't break or extend it
            rowNow = rec.Won ? rowNow + 1 : 0;
            if (rowNow > bestRow) bestRow = rowNow;
            if (rowNow == 5 && fiveAt.Rec == null) fiveAt = (rec, row);
        }
        list.Add(new SpinBucketItem("allin:five", allIn, "Win 5 all-ins in a row", bestRow > 0 ? $"best so far: {bestRow} in a row" : "", Glyphs.Lightning)
        {
            Done = bestRow >= 5, Progress = Math.Min(5, bestRow), Goal = 5, Count = bestRow >= 5 ? 1 : 0, FirstAt = fiveAt.Rec?.At, HandId = fiveAt.Rec?.HandId ?? "", Game = fiveAt.Row
        });
        list.Add(Feat("ko:double", allIn, "Knock out both players in one hand", "A double knockout", Glyphs.People, false));
        // doubled up from under 3 big blinds; the comeback from under 2 to win the game
        (DateTime At, SpinRow Row)? doubled = null, comeback = null;
        int doubles = 0, comebacks = 0;
        foreach (var r in withHands)
        {
            var s = r.Hands!.Summary;
            int n = Math.Min(s.HeroStacks.Count, Math.Min(s.BigBlinds.Count, s.HeroNets.Count));
            double low = double.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (s.BigBlinds[i] <= 0) continue;
                double bb = (double)s.HeroStacks[i] / s.BigBlinds[i];
                low = Math.Min(low, bb);
                if (bb < 3 && s.HeroStacks[i] > 0 && s.HeroNets[i] >= s.HeroStacks[i])
                {
                    doubles++;
                    doubled ??= (s.First, r);
                }
            }
            if (r.IsWin && low <= 2)
            {
                comebacks++;
                comeback ??= (s.First, r);
            }
        }
        list.Add(new SpinBucketItem("short:double", allIn, "Double up from under 3 big blinds", "All in short, and survived", Glyphs.Lightning)
        { Done = doubles > 0, Count = doubles, FirstAt = doubled?.At, Game = doubled?.Row });

        // ----- games -----
        const string gamesCat = "Games";
        SpinBucketItem Game(string key, string title, string detail, Func<SpinRow, bool> hit, string glyph)
        {
            var hits = games.Where(hit).ToList();
            return new SpinBucketItem(key, gamesCat, title, detail, glyph) { Done = hits.Count > 0, Count = hits.Count, FirstAt = hits.FirstOrDefault()?.End, Game = hits.FirstOrDefault() };
        }
        list.Add(Game("pool:10", "Win a 10× pool", "", r => r.IsWin && r.Multiplier >= 10, Glyphs.Cash));
        list.Add(Game("pool:25", "Win a 25× pool", "", r => r.IsWin && r.Multiplier >= 25, Glyphs.Cash));
        list.Add(Game("pool:100", "Win a 100× pool", "", r => r.IsWin && r.Multiplier >= 100, Glyphs.Cash));
        list.Add(Game("pool:1000", "Win the jackpot", "A 1,000× pool (or bigger)", r => r.IsWin && r.Multiplier >= 1000, Glyphs.Sparkle));
        list.Add(Game("fast", "Win a game in 10 hands or fewer", "Over almost before it started", r => r.IsWin && r.Game.Hands is > 0 and <= 10, Glyphs.Stopwatch));
        list.Add(new SpinBucketItem("comeback", gamesCat, "Win after falling under 2 big blinds", "From almost out to the winner", Glyphs.Flag)
        { Done = comebacks > 0, Count = comebacks, FirstAt = comeback?.At, Game = comeback?.Row });
        var streaks = SpinStreaks.Of(games);
        SpinBucketItem Run(string key, string title, int length)
        {
            var hit = streaks.WinRuns.Where(r => r.Length >= length).OrderBy(r => r.End).FirstOrDefault();
            return new SpinBucketItem(key, gamesCat, title, streaks.LongestWins > 0 ? $"best so far: {streaks.LongestWins} in a row" : "", Glyphs.Flame)
            {
                Done = hit != null, Progress = Math.Min(length, streaks.LongestWins), Goal = length, Count = streaks.WinRuns.Count(r => r.Length >= length),
                FirstAt = hit?.Games[length - 1].End, Game = hit?.Games[length - 1]
            };
        }
        list.Add(Run("run:5", "Win 5 games in a row", 5));
        list.Add(Run("run:10", "Win 10 games in a row", 10));
        var days = games.GroupBy(r => r.Start.Date).Select(g => (Day: g.Key, Games: g.Count(), Wins: g.Count(x => x.IsWin), Last: g.OrderBy(x => x.End).Last())).ToList();
        var big = days.Where(d => d.Games >= 100).OrderBy(d => d.Day).FirstOrDefault();
        list.Add(new SpinBucketItem("day:100", gamesCat, "Play 100 games in a day", days.Count > 0 ? $"most in a day: {days.Max(d => d.Games):#,0}" : "", Glyphs.CalendarDay)
        { Done = big.Games > 0, Count = days.Count(d => d.Games >= 100), FirstAt = big.Games > 0 ? big.Last.End : null, Game = big.Games > 0 ? big.Last : null });
        var wins = days.Where(d => d.Wins >= 25).OrderBy(d => d.Day).FirstOrDefault();
        list.Add(new SpinBucketItem("day:25wins", gamesCat, "Win 25 games in a day", days.Count > 0 ? $"most in a day: {days.Max(d => d.Wins):#,0}" : "", Glyphs.CalendarDay)
        { Done = wins.Games > 0, Count = days.Count(d => d.Wins >= 25), FirstAt = wins.Games > 0 ? wins.Last.End : null, Game = wins.Games > 0 ? wins.Last : null });
        foreach (var (n, key) in new[] { (1000, "games:1000"), (10000, "games:10000") })
        {
            var at = games.Count >= n ? games[n - 1] : null;
            list.Add(new SpinBucketItem(key, gamesCat, $"Play {n:#,0} games", $"{games.Count:#,0} so far", Glyphs.Game)
            { Done = at != null, Progress = Math.Min(n, games.Count), Goal = n, Count = at != null ? 1 : 0, FirstAt = at?.End, Game = at });
        }

        // ----- your own -----
        foreach (var g in own.OrderBy(g => g.CreatedAt))
            list.Add(new SpinBucketItem("own:" + g.Id, "Your own", g.Title, g.Note, Glyphs.FlagFilled) { Done = g.DoneAt != null, Count = g.DoneAt != null ? 1 : 0, FirstAt = g.DoneAt, Own = g });

        if (hidden is { Count: > 0 }) list = list.Where(i => i.Own != null || !hidden.Contains(i.Key)).ToList();
        return list;
    }

    private static string Cards(FeatRecord f) => f.Cards.Length == 0 ? "" : f.Board.Length > 0 ? $"{f.Cards} on {f.Board}" : f.Cards;

    public static string When(DateTime? at) => at is { } d ? d.ToString("d MMM yyyy", CultureInfo.CurrentCulture) : "";
}
