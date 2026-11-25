using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Poker;
using static Satchel.ViewModels.SpinTables;

namespace Satchel.ViewModels;

// ===================== Heads-up =====================

/// <summary>
/// Spin &amp; Go → Heads-up (1.4.10): how your games end. Getting to heads-up and winning it against what your chips said when
/// it began, the first knockout and what it means for the game, the players you knock out and those who knock you out, how
/// you go out (three-handed or heads-up, short or deep, ahead or behind), how long games last, and the records.
/// </summary>
public sealed partial class SpinHeadsUpPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    public override string Key => "headsup";
    public override string Title => "Heads-up";
    public override string Glyph => Glyphs.People;

    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private StatTable _byShare = new();
    [ObservableProperty] private StatTable _firstKnockout = new();
    [ObservableProperty] private StatTable _exitWhen = new();
    [ObservableProperty] private StatTable _exitHow = new();
    [ObservableProperty] private StatTable _outBy = new();
    [ObservableProperty] private StatTable _knocked = new();
    [ObservableProperty] private StatTable _lengths = new();
    [ObservableProperty] private StatTable _records = new();
    [ObservableProperty] private StatTable _lastExits = new();
    [ObservableProperty] private string _shareNote = "";
    [ObservableProperty] private string _waitNote = "";

    public bool HasWait => WaitNote.Length > 0;
    partial void OnWaitNoteChanged(string value) => OnPropertyChanged(nameof(HasWait));

    [RelayCommand]
    private void Open(object? tag)
    {
        switch (tag)
        {
            case SpinRow r: Owner.ShowGame(r); break;
            case SpinExit x: Owner.ShowGame(x.Row); break;
            case SpinRecord { Game: { } g }: Owner.ShowGame(g); break;
            case string name when name.Length > 0: Owner.ShowRival(name); break;
        }
    }

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        var e = SpinEndings.Of(a.Rows);
        IsEmpty = e.Games.Count == 0;
        int waiting = a.Rows.Count(r => r.Hands?.Summary is { Version: < 5, Hands: > 0 });
        WaitNote = waiting > 0 ? $"{Plural(waiting, "tournament's hands are", "tournaments' hands are")} still being worked out again for the chips, knockouts and exits — the numbers fill in by themselves." : "";
        if (IsEmpty) { Tiles = []; return; }
        var shares = e.Shares;
        var lengths = e.Games.Where(r => SpinEndings.HandsIn(r) > 0).ToList();
        double? Median(IEnumerable<int> xs)
        {
            var list = xs.OrderBy(x => x).ToList();
            return list.Count == 0 ? null : list.Count % 2 == 1 ? list[list.Count / 2] : (list[list.Count / 2 - 1] + list[list.Count / 2]) / 2.0;
        }
        var wonLength = Median(lengths.Where(r => r.IsWin).Select(SpinEndings.HandsIn));
        var lostLength = Median(lengths.Where(r => !r.IsWin).Select(SpinEndings.HandsIn));
        var huHands = e.WithHands.Where(r => r.Place <= 2).Select(SpinEndings.HeadsUpHandsIn).Where(n => n > 0).ToList();
        Tiles =
        [
            new MoneyStat("Reached heads-up", Pct(e.HeadsUpReached), $"{e.HeadsUps:#,0} of {Plural(e.Games.Count, "game", "games")} · two of three players get there", Tone(e.HeadsUpReached - 2 / 3.0)),
            new MoneyStat("Won heads-up", Pct(e.HeadsUpWon), $"{e.HeadsUpWins:#,0} of {Plural(e.HeadsUps, "heads-up", "heads-ups")}", Tone(e.HeadsUpWon - 0.5)),
            new MoneyStat("Beyond your chips", Points(e.HeadsUpEdge), shares.Count > 0
                ? $"won {e.SharesWon:#,0} of {shares.Count:#,0} · your chips said {Num(e.ExpectedFromShares, "0.#")}" : "needs hand histories worked out by 1.4.10", Tone(e.HeadsUpEdge)),
            new MoneyStat("Your chips at heads-up", Pct(e.AverageShare), e.ChipLeader is { } cl ? $"the chip leader in {Pct(cl)} of heads-ups" : "your share when it gets heads-up"),
            new MoneyStat("Went out first", Pct(e.FirstOutRate), $"{e.FirstOuts:#,0} times · one in three is average", Tone(1 / 3.0 - e.FirstOutRate)),
            new MoneyStat("Knockouts", e.KnockoutsPerGame is { } kpg ? Num(kpg, "0.00") + " a game" : "—",
                e.WithHands.Count > 0 ? $"{e.Knockouts:#,0} in {Plural(e.WithHands.Count, "game", "games")} · the first one yours {Pct(e.FirstKnockoutYours)}" : "from the hand histories"),
            new MoneyStat("Game length", Median(lengths.Select(SpinEndings.HandsIn)) is { } ml ? Num(ml, "0") + " hands" : "—",
                lengths.Count > 0 ? $"the middle game · won {(wonLength is { } w ? Num(w, "0") : "—")} · lost {(lostLength is { } l ? Num(l, "0") : "—")}" : "from the hand histories"),
            new MoneyStat("Heads-up length", huHands.Count > 0 ? Num(huHands.Average(), "0") + " hands" : "—", huHands.Count > 0 ? $"on average · longest {huHands.Max():#,0}" : "from the hand histories"),
        ];
        ByShare = ShareTable(e);
        ShareNote = shares.Count == 0 ? "" : e.HeadsUpEdge is { } edge && shares.Count >= 30
            ? edge > 0.03 ? $"You win {Points(edge)} more heads-ups than your chips give — heads-up is a strength."
              : edge < -0.03 ? $"You win {Points(-edge).TrimStart('+')} fewer heads-ups than your chips give — worth a look at your heads-up play."
              : "You win about as many heads-ups as your chips give."
            : "A few more heads-ups and this says whether you win more of them than your chips give.";
        // the first knockout
        StatRow FirstRow(string name, IReadOnlyList<SpinRow> games, string tip)
        {
            int won = games.Count(r => r.IsWin);
            double? rate = games.Count > 0 ? (double)won / games.Count : null;
            return new StatRow([new StatCell(name), new StatCell(games.Count.ToString("#,0", CultureInfo.CurrentCulture), Sort: games.Count),
                new StatCell(Pct(e.WithHands.Count > 0 ? (double)games.Count / Math.Max(1, e.FirstYours.Count + e.FirstTheirs.Count + e.FirstYou.Count) : null), 2),
                new StatCell(won.ToString("#,0", CultureInfo.CurrentCulture), Sort: won), new StatCell(Pct(rate), Sort: rate ?? -1)], null, tip, Faint: games.Count < FewGames);
        }
        FirstKnockout = new StatTable
        {
            Title = "The first knockout",
            Note = "Who knocked the first player out, and how the game went for you after it.",
            Empty = "From hand histories worked out by 1.4.10",
            Columns = [new StatColumn("", Left: true), new StatColumn("Games"), new StatColumn("Share"), new StatColumn("You won"), new StatColumn("Win %")],
            Rows = e.FirstYours.Count + e.FirstTheirs.Count + e.FirstYou.Count == 0 ? [] :
            [
                FirstRow("You made it", e.FirstYours, "You knocked the first player out — heads-up, usually with more chips"),
                FirstRow("Someone else made it", e.FirstTheirs, "The other player knocked the first one out — heads-up, usually with fewer chips"),
                FirstRow("You went out first", e.FirstYou, "Third")
            ]
        };
        // how you went out
        var exits = e.Exits;
        StatRow ExitRow(string name, List<SpinExit> list, string tip = "")
        {
            int ahead = list.Count(x => x.Spot == "ahead");
            return new StatRow([new StatCell(name, Bar: exits.Count > 0 ? (double)list.Count / exits.Count : null, BarTone: 2), new StatCell(list.Count.ToString("#,0", CultureInfo.CurrentCulture), Sort: list.Count),
                new StatCell(Pct(exits.Count > 0 ? (double)list.Count / exits.Count : null), 2, Sort: list.Count),
                new StatCell(list.Count > 0 ? Num(list.Average(x => x.StackBb), "0.#") + " bb" : "—", Sort: list.Count > 0 ? list.Average(x => x.StackBb) : 0),
                new StatCell(Pct(list.Count(x => x.AllIn != null) is > 0 and var n ? (double)ahead / n : null), Sort: ahead)], null, tip, Faint: list.Count < FewGames);
        }
        var exitColumns = new[] { new StatColumn("", Left: true), new StatColumn("Times"), new StatColumn("Of your exits"), new StatColumn("Your stack", "Your stack in big blinds when the hand began"),
            new StatColumn("Ahead", "Of the exits where every card was shown with cards to come: you were ahead (55%+) when the chips went in") };
        ExitWhen = new StatTable
        {
            Title = "When you went out",
            Note = "Your stack in big blinds when the hand you went out in began.",
            Empty = "From hand histories worked out by 1.4.10",
            Columns = exitColumns,
            Rows = exits.Count == 0 ? [] :
            [
                ExitRow("Three-handed", exits.Where(x => x.Seated >= 3).ToList()),
                ExitRow("Heads-up", exits.Where(x => x.Seated == 2).ToList()),
                ExitRow("Under 5 big blinds", exits.Where(x => x.StackBb < 5).ToList(), "Short: any two cards are often a shove"),
                ExitRow("5–10 big blinds", exits.Where(x => x.StackBb is >= 5 and < 10).ToList()),
                ExitRow("10–15 big blinds", exits.Where(x => x.StackBb is >= 10 and < 15).ToList()),
                ExitRow("15 or more", exits.Where(x => x.StackBb >= 15).ToList(), "Deep: a big hand that didn't hold, or a big call"),
            ]
        };
        ExitHow = new StatTable
        {
            Title = "The hand you went out in",
            Note = "Your chance when the last chips went in (every card shown, cards still to come).",
            Empty = "From hand histories worked out by 1.4.10",
            Columns = exitColumns,
            Rows = exits.Count == 0 ? [] :
            [
                ExitRow("Ahead (55% or more)", exits.Where(x => x.Spot == "ahead").ToList(), "A bad beat"),
                ExitRow("A coin flip", exits.Where(x => x.Spot == "flip").ToList()),
                ExitRow("Behind (45% or less)", exits.Where(x => x.Spot == "behind").ToList()),
                ExitRow("All in with no cards to come", exits.Where(x => x.AllIn == null).ToList(), "On the river, or a hand without an all-in with cards to come"),
                ExitRow("You shoved", exits.Where(x => x.AllIn is { HeroShoved: true }).ToList()),
                ExitRow("You called", exits.Where(x => x.AllIn is { HeroShoved: false }).ToList()),
            ]
        };
        StatTable People(string title, string note, IReadOnlyList<(string Name, int Times)> people) => new()
        {
            Title = title,
            Note = note,
            Limit = 8,
            Empty = "From hand histories worked out by 1.4.10",
            Columns = [new StatColumn("Player"), new StatColumn("Times")],
            Rows = people.Take(40).Select(p => new StatRow([new StatCell(p.Name, Bar: (double)p.Times / Math.Max(1, people[0].Times), BarTone: 2),
                new StatCell(p.Times.ToString("#,0", CultureInfo.CurrentCulture), Sort: p.Times)], p.Name, "click for head to head")).ToList()
        };
        OutBy = People("Who knocked you out", "Click a player for head to head.", e.KnockedOutBy);
        Knocked = People("Who you knocked out", "Click a player for head to head.", e.YouKnockedOut);
        // game length
        var lengthBins = new (string Name, int From, int To)[] { ("Up to 15 hands", 0, 15), ("16–30 hands", 16, 30), ("31–50 hands", 31, 50), ("51–80 hands", 51, 80), ("More than 80", 81, int.MaxValue) };
        int mostLength = Math.Max(1, lengthBins.Select(b => lengths.Count(r => SpinEndings.HandsIn(r) >= b.From && SpinEndings.HandsIn(r) <= b.To)).Max());
        Lengths = new StatTable
        {
            Title = "Games by length",
            Note = "The hands you played in each game. Short games are mostly all-ins; long ones are where play counts.",
            Empty = "From the hand histories",
            Columns = [new StatColumn("Length"), new StatColumn("Games"), new StatColumn("Won"), new StatColumn("Win %"), new StatColumn("Time", "The average game's length in minutes"), new StatColumn("Net")],
            Rows = lengthBins.Select(b =>
            {
                var list = lengths.Where(r => SpinEndings.HandsIn(r) >= b.From && SpinEndings.HandsIn(r) <= b.To).ToList();
                if (list.Count == 0) return null;
                int won = list.Count(r => r.IsWin);
                double rate = (double)won / list.Count;
                var known = list.Where(r => r.MinutesKnown).ToList();
                decimal net = list.Sum(r => r.Profit);
                return new StatRow([new StatCell(b.Name, Bar: (double)list.Count / mostLength, BarTone: 2), new StatCell(list.Count.ToString("#,0", CultureInfo.CurrentCulture), Sort: list.Count),
                    new StatCell(won.ToString("#,0", CultureInfo.CurrentCulture), Sort: won), new StatCell(Pct(rate), Sort: rate),
                    new StatCell(known.Count > 0 ? Minutes(known.Average(r => r.Minutes)) : "—", 2, Sort: known.Count > 0 ? known.Average(r => r.Minutes) : 0),
                    new StatCell(a.Signed(net), Tone(net), Sort: (double)net)], null, "", Faint: list.Count < FewGames);
            }).OfType<StatRow>().ToList()
        };
        Records = new StatTable
        {
            Title = "Records",
            Empty = "From the hand histories",
            Columns = [new StatColumn("", Left: true), new StatColumn("Record", Left: true), new StatColumn("", Left: true)],
            Rows = e.Records.Select(x => new StatRow([new StatCell(x.Title), new StatCell(x.Value), new StatCell(x.Detail, 2)], x, x.Game != null ? "click for the game" : "")).ToList()
        };
        LastExits = new StatTable
        {
            Title = "Your last exits",
            Note = "The hands you went out in, newest first. Click one for the game.",
            Limit = 10,
            Empty = "From hand histories worked out by 1.4.10",
            Columns = [new StatColumn("When"), new StatColumn("Place"), new StatColumn("You"), new StatColumn("Against", Left: true), new StatColumn("Stack"), new StatColumn("Chance", "Your share of the pot when the chips went in"), new StatColumn("By", Left: true)],
            Rows = exits.OrderByDescending(x => x.Row.End).Take(60).Select(x => new StatRow(
            [
                new StatCell(DayTime(x.Row.End), Sort: x.Row.End.Ticks), new StatCell(Spins.Place(x.Row.Place), Sort: x.Row.Place),
                new StatCell(x.Cards.Length > 0 ? x.Cards : "—"), new StatCell(x.AllIn?.Against is { Length: > 0 } ag ? Pretty(ag) : "—", 2),
                new StatCell(Num(x.StackBb, "0.#") + " bb", Sort: x.StackBb),
                new StatCell(x.AllIn is { } ai ? Pct(ai.Equity) : "—", x.Spot == "ahead" ? -1 : 0, Sort: x.AllIn?.Equity ?? -1),
                new StatCell(x.By, 2)
            ], x, x.AllIn is { } info ? $"{(x.HeadsUp ? "Heads-up" : "Three-handed")} · board {Pretty(info.Board)}" : x.HeadsUp ? "Heads-up" : "Three-handed")).ToList()
        };
    }

    /// <summary>Heads-up by your share of the chips when it began: won against what the chips said (also a Board tile).</summary>
    public static StatTable ShareTable(SpinEndings e)
    {
        var shares = e.Shares;
        var bins = new (string Name, double From, double To)[]
        {
            ("Under 25% — way behind", 0, 0.25), ("25–40% — behind", 0.25, 0.4), ("40–60% — about even", 0.4, 0.6), ("60–75% — ahead", 0.6, 0.75), ("75% or more — way ahead", 0.75, 1.01)
        };
        int most = Math.Max(1, bins.Select(b => shares.Count(x => x.Share >= b.From && x.Share < b.To)).Max());
        var shareRows = bins.Select(b =>
        {
            var list = shares.Where(x => x.Share >= b.From && x.Share < b.To).ToList();
            if (list.Count == 0) return null;
            double rate = (double)list.Count(x => x.Row.IsWin) / list.Count, chips = list.Average(x => x.Share);
            return new StatRow(
            [
                new StatCell(b.Name, Bar: (double)list.Count / most, BarTone: 2),
                new StatCell(list.Count.ToString("#,0", CultureInfo.CurrentCulture), Sort: list.Count),
                new StatCell(list.Count(x => x.Row.IsWin).ToString("#,0", CultureInfo.CurrentCulture), Sort: list.Count(x => x.Row.IsWin)),
                new StatCell(Pct(rate), Sort: rate),
                new StatCell(Pct(chips), 2, Sort: chips),
                new StatCell(Points(rate - chips), list.Count < FewGames ? 0 : Tone(rate - chips), Sort: rate - chips)
            ], null, $"{b.Name}\n{Plural(list.Count, "heads-up", "heads-ups")} · won {rate:P0} · your chips said {chips:P0}", Faint: list.Count < FewGames);
        }).OfType<StatRow>().ToList();
        if (shares.Count > 1)
        {
            double all = (double)e.SharesWon / shares.Count;
            shareRows.Add(new StatRow([new StatCell("Every heads-up"), new StatCell(shares.Count.ToString("#,0", CultureInfo.CurrentCulture), Sort: shares.Count),
                new StatCell(e.SharesWon.ToString("#,0", CultureInfo.CurrentCulture), Sort: e.SharesWon), new StatCell(Pct(all), Sort: all),
                new StatCell(Pct(e.AverageShare), 2, Sort: e.AverageShare ?? 0), new StatCell(Points(e.HeadsUpEdge), Tone(e.HeadsUpEdge), Sort: e.HeadsUpEdge ?? 0)], Bold: true));
        }
        return new StatTable
        {
            Title = "Heads-up by your chips when it began",
            Note = "With equal play a stack wins heads-up about as often as its share of the chips. Above that = you outplay them heads-up.",
            Empty = "No heads-up with its first hand in the hand histories yet",
            Columns = [new StatColumn("Your chips"), new StatColumn("Heads-ups"), new StatColumn("Won"), new StatColumn("Win %"), new StatColumn("Your chips said", "Your average share of the chips: the wins equal play gives"),
                new StatColumn("Beyond", "Win % minus your share of the chips")],
            Rows = shareRows
        };
    }

    /// <summary>"Ah Kd 7c" with suit symbols: "A♥ K♦ 7♣".</summary>
    public static string Pretty(string cards) => string.Join(" ", cards.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => PokerText.Card(c) is >= 0 and var n ? PokerText.Pretty(n) : c));
}

// ===================== Cards =====================

/// <summary>
/// Spin &amp; Go → Cards (1.4.10): the cards you were dealt against the odds — pairs, premiums, aces, suited hands, the weakest
/// hands — how strong your hands were on average, how the flops hit them, the longest waits, and the starting hands that won
/// and lost you the most.
/// </summary>
public sealed partial class SpinCardsPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    public override string Key => "cards";
    public override string Title => "Cards";
    public override string Glyph => Glyphs.Card;

    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private StatTable _dealt = new();
    [ObservableProperty] private StatTable _flops = new();
    [ObservableProperty] private StatTable _waits = new();
    [ObservableProperty] private StatTable _best = new();
    [ObservableProperty] private StatTable _worst = new();
    [ObservableProperty] private string _luckNote = "";
    [ObservableProperty] private string _waitNote = "";

    public bool HasWait => WaitNote.Length > 0;
    partial void OnWaitNoteChanged(string value) => OnPropertyChanged(nameof(HasWait));

    /// <summary>A starting hand's row: that hand's suits, each with its counts.</summary>
    [RelayCommand]
    private async Task Open(object? tag)
    {
        if (tag is string hand && hand.Length is 2 or 3) await Owner.ShowHandAsync(hand);
    }

    /// <summary>"above the odds" / "below the odds" / "normal", from how unusual the difference is (2 standard deviations).</summary>
    private static (string Text, int Tone) Verdict(double z, bool good, int n)
    {
        if (n < 30 || Math.Abs(z) < 2) return ("normal", 2);
        bool more = z > 0;
        return (more ? "above the odds" : "below the odds", more == good ? 1 : -1);
    }

    /// <summary>The kinds of hands you were dealt against the odds (also a Board tile).</summary>
    public static StatTable DealtTable(SpinCards c)
    {
        int mostDealt = Math.Max(1, c.Groups.Max(g => g.Dealt));
        return new StatTable
        {
            Title = "What you were dealt",
            Note = "How often you got each kind of hand against the odds, and how it did for you (big blinds won or lost a hand).",
            Empty = "From hand histories worked out by 1.4.10",
            Columns = [new StatColumn("Hands"), new StatColumn("Dealt"), new StatColumn("Yours", "Your share of the hands"), new StatColumn("The odds"), new StatColumn("", Left: true),
                new StatColumn("bb a hand", "Big blinds won or lost a hand with them"), new StatColumn("Pots won")],
            Rows = c.Hands == 0 ? [] : c.Groups.Select(g =>
            {
                var (text, tone) = Verdict(g.Z, g.Good, c.Hands);
                return new StatRow(
                [
                    new StatCell(g.Name, Bar: (double)g.Dealt / mostDealt, BarTone: 2), new StatCell(g.Dealt.ToString("#,0", CultureInfo.CurrentCulture), Sort: g.Dealt),
                    new StatCell(Pct(g.Share), Sort: g.Share ?? 0), new StatCell(Pct(g.Odds), 2, Sort: g.Odds), new StatCell(text, tone),
                    new StatCell(g.BbPerHand is { } b ? (b > 0 ? "+" : b < 0 ? "−" : "") + Math.Abs(b).ToString("0.##", CultureInfo.CurrentCulture) : "—", Tone(g.BbPerHand), Sort: g.BbPerHand ?? 0),
                    new StatCell(g.Dealt > 0 ? Pct((double)g.Won / g.Dealt) : "—", Sort: g.Dealt > 0 ? (double)g.Won / g.Dealt : 0)
                ], null, $"{g.Name}{(g.Note.Length > 0 ? " · " + g.Note : "")}\ndealt {g.Dealt:#,0} · the odds say {g.Expected:0.#} in {c.Hands:#,0} hands");
            }).ToList()
        };
    }

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        var c = SpinCards.Of(a.Rows);
        IsEmpty = c.Hands == 0 && c.ByHand.Count == 0;
        WaitNote = c.Waiting > 0 ? $"{Plural(c.Waiting, "tournament's hands are", "tournaments' hands are")} still being worked out again for the exact cards — the numbers fill in by themselves." : "";
        if (IsEmpty) { Tiles = []; return; }
        SpinCardCount G(string name) => c.Groups.First(g => g.Name == name);
        int Luck(SpinCardCount g) => Verdict(g.Z, g.Good, c.Hands).Tone is var t && t != 2 ? t : 0;
        var pairs = G("Pocket pairs");
        var premiums = G("Premiums");
        var aces = G("Pocket aces");
        var suited = G("Suited");
        var f = c.Flops;
        var pairWait = c.Waits[0];
        double? edge = c.AverageEquity - SpinCards.ExpectedEquity;
        Tiles =
        [
            new MoneyStat("Hands dealt", c.Hands.ToString("#,0", CultureInfo.CurrentCulture), c.Hands > 0 ? $"with your cards known · {Plural(c.Tournaments, "tournament", "tournaments")}" : "from hand histories worked out by 1.4.10"),
            new MoneyStat("Your cards", c.AverageEquity is { } eq ? Pct(eq) : "—", c.AverageEquity != null ? $"against a random hand · an average hand {Pct(SpinCards.ExpectedEquity)} (normal ±{c.NormalRange * 100:0.0} pts)" : "",
                edge is { } d && Math.Abs(d) > c.NormalRange ? Math.Sign(d) : 0),
            new MoneyStat("Pocket pairs", Pct(pairs.Share), $"{pairs.Dealt:#,0} · the odds say {Num(pairs.Expected, "0")} (one in 17)", Luck(pairs)),
            new MoneyStat("Premiums", Pct(premiums.Share), $"QQ+ or ace-king · {premiums.Dealt:#,0}, the odds say {Num(premiums.Expected, "0")}", Luck(premiums)),
            new MoneyStat("Pocket aces", aces.Dealt.ToString("#,0", CultureInfo.CurrentCulture), $"the odds say {Num(aces.Expected, "0.#")} · one in 221 hands", Luck(aces)),
            new MoneyStat("Suited", Pct(suited.Share), $"{suited.Dealt:#,0} · the odds: {Pct(suited.Odds)}"),
            new MoneyStat("Flopped a set", f.PairFlops > 0 ? Pct((double)f.PairSets / f.PairFlops) : "—", f.PairFlops > 0 ? $"{f.PairSets:#,0} of {Plural(f.PairFlops, "flop", "flops")} with a pair · the odds {Pct(FlopCounts.SetChance)}" : "with a pocket pair, on the flops you saw"),
            new MoneyStat("Longest without a pair", c.Hands > 0 ? Plural(pairWait.Longest, "hand", "hands") : "—", c.Hands > 0 ? $"about {Num(pairWait.NormalLongest, "0")} is normal in {c.Hands:#,0} hands" : ""),
        ];
        LuckNote = c.AverageEquity is not { } avg ? ""
            : Math.Abs(avg - SpinCards.ExpectedEquity) <= c.NormalRange
                ? $"Your hands averaged {Pct(avg)} against a random hand — normal luck with the cards (an average hand: {Pct(SpinCards.ExpectedEquity)})."
                : avg > SpinCards.ExpectedEquity
                    ? $"Your hands averaged {Pct(avg)} against a random hand — better cards than the odds usually give over {c.Hands:#,0} hands."
                    : $"Your hands averaged {Pct(avg)} against a random hand — worse cards than the odds usually give over {c.Hands:#,0} hands.";
        Dealt = DealtTable(c);
        StatRow Flop(string name, int seen, int hit, double odds, string tip)
        {
            double? rate = seen > 0 ? (double)hit / seen : null;
            double z = seen > 0 ? (hit - seen * odds) / Math.Sqrt(seen * odds * (1 - odds)) : 0;
            var (text, tone) = Verdict(z, true, seen);
            return new StatRow([new StatCell(name), new StatCell(seen.ToString("#,0", CultureInfo.CurrentCulture), Sort: seen), new StatCell(hit.ToString("#,0", CultureInfo.CurrentCulture), Sort: hit),
                new StatCell(Pct(rate), Sort: rate ?? 0), new StatCell(Pct(odds), 2, Sort: odds), new StatCell(seen > 0 ? text : "", tone)], null, tip, Faint: seen < 30);
        }
        Flops = new StatTable
        {
            Title = "On the flop",
            Note = "The flops you saw and how they hit your two cards, against the odds over every flop.",
            Empty = "From hand histories worked out by 1.4.10",
            Columns = [new StatColumn("With", Left: true), new StatColumn("Flops"), new StatColumn("Hit"), new StatColumn("Yours"), new StatColumn("The odds"), new StatColumn("", Left: true)],
            Rows = c.Hands == 0 ? [] :
            [
                Flop("A pair → a set or better", f.PairFlops, f.PairSets, FlopCounts.SetChance, "A pocket pair: set mining, about one flop in eight and a half"),
                Flop("Suited → a flush", f.SuitedFlops, f.SuitedFlushes, FlopCounts.FlushChance, "Two suited cards: three more of the suit, one flop in 119"),
                Flop("Suited → a flush draw", f.SuitedFlops, f.SuitedDraws, FlopCounts.FlushDrawChance, "Two suited cards: two more of the suit"),
                Flop("Two ranks → a pair or better", f.UnpairedFlops, f.UnpairedPairs, FlopCounts.PairChance, "Two different ranks: one of them pairs (or better), about one flop in three"),
                Flop("Two ranks → two pair or better", f.UnpairedFlops, f.UnpairedTwoPairs, FlopCounts.TwoPairChance, "Two different ranks: both pair, or one makes three of a kind"),
            ]
        };
        Waits = new StatTable
        {
            Title = "Waiting for…",
            Note = "Hands since you last had it, the longest wait, and what the odds make normal for that many hands.",
            Empty = "From hand histories worked out by 1.4.10",
            Columns = [new StatColumn("", Left: true), new StatColumn("Since", "Hands since you last had it"), new StatColumn("Longest", "The longest wait, in hands"),
                new StatColumn("Normal", "The longest wait the odds give in as many hands"), new StatColumn("Times"), new StatColumn("One in", "How often the odds give it")],
            Rows = c.Hands == 0 ? [] : c.Waits.Select(w => new StatRow(
            [
                new StatCell(w.Title), new StatCell(w.Seen ? w.Now.ToString("#,0", CultureInfo.CurrentCulture) : "never yet", w.Now > w.OneIn * 3 ? -1 : 0, Sort: w.Now),
                new StatCell(w.Longest.ToString("#,0", CultureInfo.CurrentCulture), w.Longest > w.NormalLongest * 1.5 ? -1 : 0, Sort: w.Longest),
                new StatCell(Num(w.NormalLongest, "#,0"), 2, Sort: w.NormalLongest),
                new StatCell(w.Times.ToString("#,0", CultureInfo.CurrentCulture), Sort: w.Times), new StatCell(Num(w.OneIn, w.OneIn >= 10 ? "#,0" : "0.#") + " hands", 2, Sort: w.OneIn)
            ])).ToList()
        };
        // the starting hands that won and lost the most (dealt 10 times or more)
        var ranked = c.ByHand.Where(kv => kv.Value.Dealt >= 10).Select(kv => (Hand: kv.Key, C: kv.Value, PerHand: kv.Value.NetBb / kv.Value.Dealt)).ToList();
        StatTable Ranked(string title, IEnumerable<(string Hand, CardCounts C, double PerHand)> list) => new()
        {
            Title = title,
            Note = "Starting hands dealt 10 times or more, by the big blinds they won or lost a hand.",
            Empty = "Not enough hands yet",
            Columns = [new StatColumn("Hand"), new StatColumn("Dealt"), new StatColumn("Played", "How often you put chips in on purpose"), new StatColumn("Pots won"), new StatColumn("bb a hand"), new StatColumn("bb in all")],
            Rows = list.Take(10).Select(x => new StatRow(
            [
                new StatCell(x.Hand), new StatCell(x.C.Dealt.ToString("#,0", CultureInfo.CurrentCulture), Sort: x.C.Dealt),
                new StatCell(Pct((double)x.C.Played / x.C.Dealt), Sort: (double)x.C.Played / x.C.Dealt), new StatCell(Pct((double)x.C.Won / x.C.Dealt), Sort: (double)x.C.Won / x.C.Dealt),
                new StatCell((x.PerHand > 0 ? "+" : x.PerHand < 0 ? "−" : "") + Math.Abs(x.PerHand).ToString("0.##", CultureInfo.CurrentCulture), Tone(x.PerHand), Sort: x.PerHand),
                new StatCell((x.C.NetBb > 0 ? "+" : x.C.NetBb < 0 ? "−" : "") + Math.Abs(x.C.NetBb).ToString("#,0.#", CultureInfo.CurrentCulture), Tone(x.C.NetBb), Sort: x.C.NetBb)
            ], x.Hand, $"{x.Hand} · {SpinCards.EquityOf(x.Hand):P0} against a random hand\nclick for its suits on the bucket list")).ToList()
        };
        Best = Ranked("Your best starting hands", ranked.OrderByDescending(x => x.PerHand));
        Worst = Ranked("Your worst starting hands", ranked.OrderBy(x => x.PerHand));
    }
}
