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

/// <summary>A player in the head-to-head list.</summary>
public sealed partial class RivalItem : ObservableObject
{
    public string Name { get; init; } = "";
    public string Code { get; init; } = "";
    public int Games { get; init; }
    public string GamesText => Games.ToString("#,0", CultureInfo.CurrentCulture);
    public string Detail { get; init; } = "";
    /// <summary>Above 0: you win more often against them than overall; below 0: less often.</summary>
    public int Tone { get; init; }
    public bool IsGood => Tone > 0;
    public bool IsBad => Tone < 0;
    /// <summary>0–1: games, against the player you met most.</summary>
    public double Share { get; init; }
    public string Tip { get; init; } = "";
    [ObservableProperty] private bool _isSelected;
}

/// <summary>One opponent head to head: everything between the two of you.</summary>
public sealed class RivalDetail
{
    public string Name { get; init; } = "";
    public string Country { get; init; } = "";
    public string Code { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string Currency { get; init; } = "USD";
    public IReadOnlyList<MoneyStat> Tiles { get; init; } = [];
    public IReadOnlyList<MoneyStat> HandTiles { get; init; } = [];
    public bool HasHands => HandTiles.Count > 0;
    public string NoHands { get; init; } = "";
    public IReadOnlyList<ProfitPoint> RunPoints { get; init; } = [];
    public IReadOnlyList<ProfitPoint> ChipPoints { get; init; } = [];
    public bool HasChips => ChipPoints.Count > 1;
    public IReadOnlyList<BarPoint> Hours { get; init; } = [];
    public StatTable Answers { get; init; } = new();
    public StatTable Styles { get; init; } = new();
    public IReadOnlyList<HeatCell> ShownGrid { get; init; } = [];
    public string ShownNote { get; init; } = "";
    public bool HasShown => ShownGrid.Any(c => c.Value is > 0);
    public StatTable Pots { get; init; } = new();
    public bool HasPots => Pots.Rows.Count > 0;
    public StatTable Games { get; init; } = new();

    // ----- their style, in detail (1.4.9) -----
    public string StyleLabel { get; init; } = "";
    public string StyleSummary { get; init; } = "";
    public IReadOnlyList<string> StyleChips { get; init; } = [];
    public bool HasStyleChips => StyleChips.Count > 0;
    public IReadOnlyList<StylePoint> StylePoints { get; init; } = [];
    public StatTable Traits { get; init; } = new();
    public IReadOnlyList<string> Tips { get; init; } = [];
    public bool HasTips => Tips.Count > 0;
    public StatTable Streets { get; init; } = new();
    public StatTable Trend { get; init; } = new();
    public bool HasTrend => Trend.Rows.Count > 1;
    public RivalRanges? Ranges { get; init; }
    /// <summary>They have hands (the style card shows).</summary>
    public bool HasStyle { get; init; }
}

/// <summary>
/// Their ranges estimated from how often they do something (Head to head → Their style): shoving 30% of the time first in is
/// about the strongest 30% of hands. The hands they really showed are ringed.
/// </summary>
public sealed partial class RivalRanges : ObservableObject
{
    private readonly PlayerCounts _them;
    private readonly HashSet<string> _shown, _shoved;

    public RivalRanges(PlayerCounts them, IEnumerable<string> shown, IEnumerable<string> shoved)
    {
        _them = them;
        _shown = shown.ToHashSet(StringComparer.Ordinal);
        _shoved = shoved.ToHashSet(StringComparer.Ordinal);
        Kinds = new List<Choice<string>>
        {
            new("shove", "Shoves first in"), new("call", "Calls an all-in"), new("open", "Opens first in"), new("vpip", "Plays (VPIP)")
        }.Where(k => Rate(k.Value).Chances > 0).ToList();
        _kind = Kinds.FirstOrDefault()?.Value ?? "vpip";
        Fill();
    }

    public IReadOnlyList<Choice<string>> Kinds { get; }
    [ObservableProperty] private string _kind;
    [ObservableProperty] private IReadOnlyList<HeatCell> _cells = [];
    [ObservableProperty] private string _note = "";

    partial void OnKindChanged(string value) => Fill();
    [RelayCommand] private void SetKind(string? k) => Kind = k ?? "shove";

    private (double? Rate, int Chances) Rate(string kind) => kind switch
    {
        "shove" => (_them.OpenShoveRate, _them.OpenOpp),
        "call" => (_them.CallShoveRate, _them.FacedShove),
        "open" => (_them.OpenRate, _them.OpenOpp),
        _ => (_them.VpipRate, _them.Hands)
    };

    private void Fill()
    {
        var (rate, chances) = Rate(Kind);
        var range = PlayerStyle.TopRange(rate ?? 0);
        var seen = Kind is "shove" ? _shoved : _shown;
        const string ranks = "AKQJT98765432";
        var cells = new List<HeatCell>(169);
        for (int r = 0; r < 13; r++)
            for (int c = 0; c < 13; c++)
            {
                string label = r == c ? $"{ranks[r]}{ranks[c]}" : r < c ? $"{ranks[r]}{ranks[c]}s" : $"{ranks[c]}{ranks[r]}o";
                bool inRange = range.Contains(label), showed = seen.Contains(label);
                var tip = $"{label} · {(inRange ? "in the estimated range" : "outside it")}" + (showed ? Kind == "shove" ? " · they showed it after shoving" : " · they showed it" : "");
                cells.Add(new HeatCell(r, c, inRange ? 0.75 : null, 1, label, tip) { Marked = showed });
            }
        Cells = cells;
        var verb = Kind switch { "shove" => "shove first in", "call" => "call an all-in", "open" => "open first in", _ => "play" };
        Note = rate is not { } x ? "Not enough hands yet."
            : $"They {verb} {x:P0} of the time ({chances:#,0} chances): about these hands — the strongest {x:P0} against a random hand. Ringed: hands they showed"
              + (Kind == "shove" ? " after shoving." : ".") + (chances < 20 ? " Few chances so far, so it's a rough guess." : "");
    }
}

/// <summary>
/// Spin &amp; Go → Head to head: the players you meet most; pick one for everything between the two of you — how the games
/// went, who finishes higher, heads-up at the end, and from the hands the chips between you, pots, showdowns, all-ins,
/// how each of you answers the other's raises, how they play next to how you play, what they showed, the biggest pots.
/// </summary>
public sealed partial class SpinRivalsPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    private const int ListLimit = 60;
    private List<OpponentStat> _all = [];
    private SpinAnalysis? _analysis;
    /// <summary>Every opponent's counts added up: the average opponent at your tables.</summary>
    private PlayerCounts _pool = new();

    public override string Key => "rivals";
    public override string Title => "Head to head";
    public override string Glyph => Glyphs.Contact;

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private int _minGames = 3;
    [ObservableProperty] private IReadOnlyList<RivalItem> _players = [];
    [ObservableProperty] private string _listNote = "";
    [ObservableProperty] private RivalDetail? _selected;

    public IReadOnlyList<Choice<int>> MinChoices { get; } = [new(1, "All"), new(3, "3+"), new(5, "5+"), new(10, "10+"), new(25, "25+")];
    public IReadOnlyList<string> GridRows { get; } = "AKQJT98765432".Select(c => c.ToString()).ToList();
    public IReadOnlyList<string> GridColumns { get; } = "AKQJT98765432".Select(c => c.ToString()).ToList();
    public bool HasSelected => Selected != null;

    partial void OnSelectedChanged(RivalDetail? value)
    {
        OnPropertyChanged(nameof(HasSelected));
        foreach (var p in Players) p.IsSelected = p.Name == value?.Name;
    }

    partial void OnSearchChanged(string value) => Fill();
    partial void OnMinGamesChanged(int value) => Fill();

    [RelayCommand] private void SetMin(int n) => MinGames = n;

    [RelayCommand]
    private void Pick(RivalItem? item)
    {
        if (item != null) OpenName(item.Name);
    }

    [RelayCommand]
    private void Open(object? tag)
    {
        if (tag is SpinRow row) Owner.ShowGame(row);
    }

    [RelayCommand]
    private void ShowInOpponents()
    {
        if (Selected != null) Owner.ShowOpponent(Selected.Name);
    }

    /// <summary>Opens a player (false when they aren't in the games of this view).</summary>
    public bool OpenName(string name)
    {
        if (_analysis is not { } a || _all.FirstOrDefault(o => o.Name == name) is not { } o) return false;
        Selected = Detail(o, a, _pool, _all);
        return true;
    }

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        _analysis = a;
        _all = SpinPeople.Opponents(a);
        _pool = new PlayerCounts();
        foreach (var o in _all)
            if (o.Hands != null) _pool.Add(o.Hands);
        IsEmpty = _all.Count == 0;
        var keep = Selected?.Name;
        Fill();
        if (keep == null || !OpenName(keep))
        {
            // the player you met most
            if (_all.Count > 0) OpenName(_all[0].Name);
            else Selected = null;
        }
    }

    private void Fill()
    {
        if (_analysis is not { } a) return;
        var q = Search.Trim();
        // a search finds anyone; otherwise the players met often enough
        var list = _all.Where(o => q.Length > 0
            ? o.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || o.Country.Contains(q, StringComparison.OrdinalIgnoreCase)
            : o.Count >= MinGames).ToList();
        int most = list.Count == 0 ? 1 : Math.Max(1, list.Max(o => o.Count));
        double overall = a.All.WinRate ?? 0;
        Players = list.Take(ListLimit).Select(o => new RivalItem
        {
            Name = o.Name,
            Code = o.Country.Length > 0 ? Countries.Code(o.Country) : "—",
            Games = o.Count,
            Share = (double)o.Count / most,
            Detail = $"you won {Pct(o.YourWinRate)} · {a.Signed(o.YourNet)}",
            Tone = o.Count >= 5 && o.YourWinRate is { } w ? Math.Sign(Math.Round(w - overall, 3)) : 0,
            Tip = $"{o.Name}{(o.Country.Length > 0 ? " · " + o.Country : "")}\n{Plural(o.Count, "game", "games")} together · last {Day(o.Last)}",
            IsSelected = o.Name == Selected?.Name
        }).ToList();
        ListNote = list.Count == 0
            ? (q.Length > 0 ? "Nobody by that name." : $"Nobody met {MinGames} times or more in these games yet.")
            : list.Count > ListLimit ? $"The {ListLimit} you met most, of {list.Count} — search for the others." : $"{Plural(list.Count, "player", "players")}, most games first.";
    }

    private static string Bb(double? v) => v is not { } x ? "—"
        : (x > 0.05 ? "+" : x < -0.05 ? "−" : "") + Math.Abs(x).ToString(Math.Abs(x) < 10 ? "0.#" : "#,0", CultureInfo.CurrentCulture) + " bb";

    private static string Of(int part, int whole) => whole > 0 ? Pct((double)part / whole) : "—";

    public static RivalDetail Detail(OpponentStat o, SpinAnalysis a, PlayerCounts? pool = null, IReadOnlyList<OpponentStat>? opponents = null)
    {
        pool ??= new PlayerCounts();
        var r = SpinPeople.Rival(o);
        var v = r.Versus;
        var narrow = SpinAnalysis.Narrow(a, o.Games);
        var g = narrow.All;
        double share = a.Rows.Count > 0 ? (double)o.Count / a.Rows.Count : 0;
        double overall = a.All.WinRate ?? 0;
        int youTone = o.Count >= 5 && o.YourWinRate is { } yw ? Math.Sign(Math.Round(yw - overall, 3)) : 0;
        int theyTone = o.KnownWinner >= 5 && o.TheirWinRate is { } tw ? (tw > 0.4 ? -1 : tw < 0.27 ? 1 : 0) : 0;
        var tiles = new List<MoneyStat>
        {
            new("Games together", o.Count.ToString("#,0", CultureInfo.CurrentCulture), $"{Pct(share)} of your games · first {Day(o.First)} · last {Day(o.Last)}"),
            new("You won", Pct(o.YourWinRate), $"{o.YourWins} of {o.Count} with them · {Pct(a.All.WinRate)} in all your games", youTone),
            new("They won", Pct(o.TheirWinRate), $"of {Plural(o.KnownWinner, "game", "games")} with a known winner · 33% is average", theyTone),
            new("Your net with them", a.Signed(o.YourNet), $"{SignedPct(o.YourRoi)} return · {a.Signed(o.YourLuckFreeNet)} without the multiplier luck", Tone(o.YourNet)),
            new("Who finished higher", $"{o.YouAbove}–{o.YouBelow}", "games you finished above them – below them", Math.Sign(o.YouAbove - o.YouBelow)),
            new("Heads-up at the end", $"{o.HeadsUpWon}–{o.HeadsUpLost}", $"the last two were you and them · you win {Pct(a.All.HeadsUpWon)} of all your heads-ups", Math.Sign(o.HeadsUpWon - o.HeadsUpLost)),
            new("First out", $"{r.TheyOutFirst}–{r.YouOutFirst}", "games they went out first – you did", Math.Sign(r.TheyOutFirst - r.YouOutFirst)),
            new("Pools together", Mult(g.AverageMultiplier), $"biggest {Mult(g.BiggestMultiplier)} · they won {a.Money(o.TheirPrizes)} in prizes"),
        };

        var hands = new List<MoneyStat>();
        if (v.Hands > 0)
        {
            hands.Add(new MoneyStat("Hands together", v.Hands.ToString("#,0", CultureInfo.CurrentCulture),
                $"in {Plural(r.Tournaments, "game", "games")} with hand histories · {v.HeadsUpHands.ToString("#,0", CultureInfo.CurrentCulture)} heads-up"));
            hands.Add(new MoneyStat("Chips between you", Bb(v.NetBb), v.BbPer100 is { } per ? $"{Bb(per)} per 100 hands — what went from them to you, less the other way" : "", Tone(v.NetBb)));
            hands.Add(new MoneyStat("Pots you both played", $"{v.PotsWon}–{v.PotsLost}", $"of {Plural(v.Pots, "pot", "pots")} you both put chips in: won – lost", Math.Sign(v.PotsWon - v.PotsLost)));
            hands.Add(new MoneyStat("Showdowns", $"{v.ShowdownsWon}–{v.ShowdownsLost}", $"of {Plural(v.Showdowns, "showdown", "showdowns")} between you", Math.Sign(v.ShowdownsWon - v.ShowdownsLost)));
            hands.Add(new MoneyStat("All-ins between you", v.AllIns > 0 ? $"{v.AllInsWon} of {v.AllIns}" : "—",
                v.AllIns > 0 ? $"won · your average equity {Pct(v.AllInEquityAverage)} · luck {Bb(v.AllInLuckBb)}" : "no all-in with cards to come yet", v.AllIns > 0 ? Tone(v.AllInLuckBb) : 0));
            hands.Add(new MoneyStat("Heads-up hands", v.HeadsUpHands > 0 ? Bb(v.HeadsUpNetBb) : "—",
                v.HeadsUpHands > 0 ? $"in {Plural(v.HeadsUpHands, "hand", "hands")} with only the two of you left" : "not heads-up with them in the hands yet", Tone(v.HeadsUpNetBb)));
            hands.Add(new MoneyStat("Their style", r.Them.Style ?? "—", $"VPIP {Pct(r.Them.VpipRate)} / PFR {Pct(r.Them.PfrRate)} · yours with them {Pct(r.You.VpipRate)} / {Pct(r.You.PfrRate)} · more below"));
            hands.Add(new MoneyStat("Your raises", Of(v.TheyFolded, v.YourRaiseFaced),
                v.YourRaiseFaced > 0 ? $"they fold · call {Of(v.TheyCalled, v.YourRaiseFaced)} · re-raise {Of(v.TheyReraised, v.YourRaiseFaced)} · {Plural(v.YourRaiseFaced, "time", "times")}" : "no raise of yours they answered yet"));
        }

        // your net with them, game by game (dashed: without the multiplier luck)
        var run = new List<ProfitPoint>();
        var games = o.Games.OrderBy(x => x.Start).ThenBy(x => x.Game.Id).ToList();
        if (games.Count > 0)
        {
            double total = 0, luckFree = 0;
            run.Add(new ProfitPoint(games[0].Start, 0, 0, "Start"));
            int n = 0;
            foreach (var row in games)
            {
                n++;
                total += (double)row.Profit;
                luckFree += (double)row.LuckFreeProfit;
                var them = row.Game.Details.Players.FirstOrDefault(p => p.Name == o.Name);
                run.Add(new ProfitPoint(row.Start, total, luckFree,
                    $"Game {n} · {DayTime(row.Start)} · {Spins.Multiplier(row.Multiplier)} · you {Spins.Place(row.Place)}, they {(them is { Place: > 0 } t ? Spins.Place(t.Place) : "still in")} · {a.Signed(row.Profit)}"));
            }
        }

        // the chips between you, hand by hand
        var chips = new List<ProfitPoint>();
        if (r.Chips.Count > 0)
        {
            double total = 0;
            chips.Add(new ProfitPoint(r.Chips[0].At, 0, null, "Start"));
            int i = 0;
            foreach (var (at, bb) in r.Chips)
            {
                i++;
                total += bb;
                chips.Add(new ProfitPoint(at, Math.Round(total, 1), null, $"Hand {i:#,0} · {Day(at)} · {Bb(bb)}"));
            }
        }

        StatRow Answer(string spot, int times, int fold, int? call, int? raise, string tip) => new(
        [
            new StatCell(spot), new StatCell(times.ToString("#,0", CultureInfo.CurrentCulture), Sort: times),
            new StatCell(Of(fold, times), Sort: times > 0 ? (double)fold / times : -1),
            new StatCell(call is { } c ? Of(c, times) : "—", 2, Sort: call is { } c2 && times > 0 ? (double)c2 / times : -1),
            new StatCell(raise is { } rr ? Of(rr, times) : "—", 2, Sort: raise is { } r2 && times > 0 ? (double)r2 / times : -1)
        ], null, tip, Faint: times < 5);
        var answers = new StatTable
        {
            Title = "How you answer each other",
            Note = "A raise here is the only raise so far and not all-in; an all-in is a shove before the flop; a c-bet is the raiser betting the flop. Faded: fewer than 5 times.",
            Columns = [new StatColumn("When"), new StatColumn("Times"), new StatColumn("Fold"), new StatColumn("Call"), new StatColumn("Raise")],
            Rows = v.Hands == 0 ? [] :
            [
                Answer("You raise — they…", v.YourRaiseFaced, v.TheyFolded, v.TheyCalled, v.TheyReraised, "Your raise before the flop, and what they did"),
                Answer("They raise — you…", v.TheirRaiseFaced, v.YouFolded, v.YouCalled, v.YouReraised, "Their raise before the flop, and what you did"),
                Answer("You shove — they…", v.YourShoveFaced, v.YourShoveFaced - v.TheyCalledShove, v.TheyCalledShove, null, "Your all-in before the flop: they folded or called"),
                Answer("They shove — you…", v.TheirShoveFaced, v.TheirShoveFaced - v.YouCalledShove, v.YouCalledShove, null, "Their all-in before the flop: you folded or called"),
                Answer("You c-bet — they…", v.YourCbetFaced, v.TheyFoldedToCbet, null, null, "Your bet on the flop after raising before it: how often they folded"),
                Answer("They c-bet — you…", v.TheirCbetFaced, v.YouFoldedToCbet, null, null, "Their bet on the flop after raising before it: how often you folded"),
            ]
        };

        // how they play next to how you play — with them, and in all your games
        var everyone = new PlayerCounts();
        foreach (var row in a.Rows)
            if (row.Hands?.Summary is { } s && s.Hero.Length > 0 && s.Players.TryGetValue(s.Hero, out var mine)) everyone.Add(mine);
        (string Name, Func<PlayerCounts, string> Text, string Tip)[] lines =
        [
            ("Hands", c => c.Hands.ToString("#,0", CultureInfo.CurrentCulture), "Hands dealt"),
            ("VPIP", c => Pct(c.VpipRate), "Put chips in on purpose before the flop"),
            ("PFR", c => Pct(c.PfrRate), "Raised before the flop"),
            ("3-bet", c => Pct(c.ThreeBetRate), "Re-raised a raise"),
            ("Shoves first in", c => Pct(c.OpenShoveRate), "Opened all-in when first in"),
            ("Limps first in", c => Pct(c.LimpRate), "Called the big blind when first in"),
            ("Calls an all-in", c => Pct(c.CallShoveRate), "Called an all-in before the flop"),
            ("Steals", c => Pct(c.StealRate), "Opened from the button or small blind"),
            ("Folds to a steal", c => Pct(c.FoldToStealRate), "In the big blind, folded to a steal"),
            ("Folds to a 3-bet", c => Pct(c.FoldTo3BetRate), "After raising, folded to a re-raise"),
            ("Big blind defends", c => c.BbDefendOpp > 0 ? Pct((double)(c.BbCall + c.Bb3Bet) / c.BbDefendOpp) : "—", "In the big blind facing one raise: called or re-raised"),
            ("C-bet", c => Pct(c.CbetRate), "Bet the flop after raising before it"),
            ("Folds to a c-bet", c => Pct(c.FoldToCbetRate), "Folded to the raiser's bet on the flop"),
            ("Aggression", c => c.AggressionFactor is { } af ? af.ToString("0.0", CultureInfo.CurrentCulture) : "—", "Bets and raises for each call after the flop"),
            ("Went to showdown", c => Pct(c.Wtsd), "Of the flops seen"),
            ("Won at showdown", c => Pct(c.Wsd), "Of the showdowns"),
            ("Won when they saw the flop", c => Pct(c.Wwsf), "Won chips after seeing the flop"),
            ("bb per 100 hands", c => c.BbPer100 is { } b ? Bb(b).Replace(" bb", "") : "—", "Big blinds won per 100 hands, against everyone at the table"),
        ];
        var styles = new StatTable
        {
            Title = "How they play — and you",
            Note = "Them and you in the games you shared (from the hand histories); the last column is you in all the games of this view.",
            Columns = [new StatColumn("", Left: true), new StatColumn("Them"), new StatColumn("You with them"), new StatColumn("You overall")],
            Rows = r.Them.Hands == 0 ? [] : lines.Select(l => new StatRow(
            [
                new StatCell(l.Name), new StatCell(l.Text(r.Them)), new StatCell(l.Text(r.You)), new StatCell(l.Text(everyone), 2)
            ], null, l.Tip)).ToList()
        };

        // the hands they showed at your tables
        var shownCounts = o.Shown.GroupBy(x => x).ToDictionary(x => x.Key, x => x.Count(), StringComparer.Ordinal);
        var shovedCounts = v.Shoved.GroupBy(x => x).ToDictionary(x => x.Key, x => x.Count(), StringComparer.Ordinal);
        int mostShown = shownCounts.Count == 0 ? 1 : shownCounts.Values.Max();
        const string ranks = "AKQJT98765432";
        var grid = new List<HeatCell>(169);
        for (int row = 0; row < 13; row++)
            for (int col = 0; col < 13; col++)
            {
                string label = row == col ? $"{ranks[row]}{ranks[col]}" : row < col ? $"{ranks[row]}{ranks[col]}s" : $"{ranks[col]}{ranks[row]}o";
                int n = shownCounts.GetValueOrDefault(label), sh = shovedCounts.GetValueOrDefault(label);
                grid.Add(new HeatCell(row, col, n > 0 ? (double)n / mostShown : null, n > 0 ? 1 : 0, label,
                    n > 0 ? $"{label} · shown {n}×{(sh > 0 ? $" · {sh}× after shoving" : "")}" : $"{label} · not shown yet"));
            }
        var shovedText = string.Join(", ", shovedCounts.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Value > 1 ? $"{x.Key} ×{x.Value}" : x.Key));
        var shownNote = o.Shown.Count == 0 ? ""
            : $"Every hand they showed at your tables ({o.Shown.Count}); stronger colour = more often."
              + (shovedText.Length > 0 ? $" Shoved before the flop with: {shovedText}." : "");

        var pots = new StatTable
        {
            Title = "Biggest pots between you",
            Note = "In big blinds; the result is what went between the two of you.",
            Columns = [new StatColumn("When"), new StatColumn("Pot"), new StatColumn("You"), new StatColumn("Them"), new StatColumn("Board", Left: true), new StatColumn("Result")],
            Rows = v.BigPots.OrderByDescending(p => p.PotBb).ThenBy(p => p.At).Select(p => new StatRow(
            [
                new StatCell(DayTime(p.At), Sort: p.At.Ticks), new StatCell($"{p.PotBb.ToString("0.#", CultureInfo.CurrentCulture)} bb", Sort: p.PotBb),
                new StatCell(p.Cards.Length > 0 ? p.Cards : "—"), new StatCell(p.TheirCards.Length > 0 ? p.TheirCards : "—", 2),
                new StatCell(p.Board.Length > 0 ? p.Board : "—", 2), new StatCell(Bb(p.NetBb), Math.Sign(p.NetBb), Sort: p.NetBb)
            ], null, $"Hand #{p.HandId}{(p.Showdown ? " · went to a showdown" : "")}")).ToList()
        };

        var table = new StatTable
        {
            Title = "Games together",
            Limit = 25,
            Columns = [new StatColumn("Played"), new StatColumn("Buy-in"), new StatColumn("Pool"), new StatColumn("You"), new StatColumn("They"), new StatColumn("Your net")],
            Rows = games.AsEnumerable().Reverse().Select(row =>
            {
                var them = row.Game.Details.Players.FirstOrDefault(p => p.Name == o.Name);
                return new StatRow(
                [
                    new StatCell(DayTime(row.Start), Sort: row.Start.Ticks), new StatCell(a.Level(row.Level), Sort: (double)row.Level),
                    new StatCell(Spins.Multiplier(row.Multiplier), Sort: row.Multiplier), new StatCell(Spins.Place(row.Place), row.IsWin ? 1 : 0, Sort: row.Place),
                    new StatCell(them is { Place: > 0 } t ? Spins.Place(t.Place) : "still in", them?.Place == 1 ? -1 : 0, Sort: them?.Place ?? 0),
                    new StatCell(a.Signed(row.Profit), Tone(row.Profit), Sort: (double)row.Profit)
                ], row, $"Tournament #{row.Game.TournamentId} · click for the game");
            }).ToList()
        };

        // ----- their style, in detail -----
        var profile = PlayerStyle.Profile(r.Them, pool);
        var points = new List<StylePoint>();
        if (opponents != null)
            foreach (var other in opponents.Where(x => x.Name != o.Name && x.Hands is { Hands: >= 40 } && x.Hands.VpipRate is > 0).OrderByDescending(x => x.Hands!.Hands).Take(80))
                points.Add(new StylePoint(other.Hands!.VpipRate ?? 0, PlayerStyle.RaiseShare(other.Hands) ?? 0, other.Name, StylePoint.Other,
                    $"{other.Hands.Hands:#,0} hands · VPIP {Pct(other.Hands.VpipRate)} · raises {Pct(PlayerStyle.RaiseShare(other.Hands))} of them"));
        if (pool.Hands > 0)
            points.Add(new StylePoint(pool.VpipRate ?? 0, PlayerStyle.RaiseShare(pool) ?? 0, "Average opponent", StylePoint.Pool,
                $"everyone at your tables · VPIP {Pct(pool.VpipRate)} · raises {Pct(PlayerStyle.RaiseShare(pool))} of it"));
        if (r.You.Hands > 0)
            points.Add(new StylePoint(r.You.VpipRate ?? 0, PlayerStyle.RaiseShare(r.You) ?? 0, "You (with them)", StylePoint.You,
                $"VPIP {Pct(r.You.VpipRate)} · raises {Pct(PlayerStyle.RaiseShare(r.You))} of it · {Plural(r.You.Hands, "hand", "hands")}"));
        if (r.Them.Hands > 0)
            points.Add(new StylePoint(r.Them.VpipRate ?? 0, PlayerStyle.RaiseShare(r.Them) ?? 0, o.Name, StylePoint.Them,
                $"{profile.Label} · VPIP {Pct(r.Them.VpipRate)} · raises {Pct(PlayerStyle.RaiseShare(r.Them))} of it · {Plural(r.Them.Hands, "hand", "hands")}"));
        var traits = new StatTable
        {
            Title = "What stands out",
            Note = "Them against the average opponent at your tables. Coloured: a gap that big would turn up by chance less than 1 time in 10 at their number of chances (faded: fewer than 8).",
            Columns = [new StatColumn("", Left: true), new StatColumn("Them"), new StatColumn("Average opponent"), new StatColumn("Gap"), new StatColumn("Chances"), new StatColumn("What it is", Left: true)],
            Rows = profile.Traits.Where(t => t.Them != null).Select(t =>
            {
                double gap = (t.Them ?? 0) - (t.Pool ?? 0);
                return new StatRow(
                [
                    new StatCell(t.Name), new StatCell(Pct(t.Them), Sort: t.Them ?? -1), new StatCell(Pct(t.Pool), 2, Sort: t.Pool ?? -1),
                    new StatCell(Points(gap), 0, Bar: Math.Min(1, Math.Abs(gap) * 2.5), Sort: gap, BarTone: 2),
                    new StatCell(t.Chances.ToString("#,0", CultureInfo.CurrentCulture), Sort: t.Chances), new StatCell(t.Meaning, 2)
                ], null, t.Notable ? $"Clearly {(gap > 0 ? "more" : "less")} than the average opponent (z = {t.Z:0.0})" : "Close to the average opponent, or too few chances to tell", Faint: t.Chances < 8, Bold: t.Notable);
            }).ToList()
        };
        var streetRows = new List<StatRow>();
        foreach (var (street, name) in new[] { (Street.Flop, "Flop"), (Street.Turn, "Turn"), (Street.River, "River") })
        {
            var t = r.Them.OnStreet(street);
            var pl = pool.OnStreet(street);
            var y = r.You.OnStreet(street);
            streetRows.Add(new StatRow(
            [
                new StatCell(name), new StatCell(t.Seen.ToString("#,0", CultureInfo.CurrentCulture), Sort: t.Seen),
                new StatCell(Pct(t.Aggression), Sort: t.Aggression ?? -1), new StatCell(Pct(pl.Aggression), 2, Sort: pl.Aggression ?? -1),
                new StatCell(Pct(t.FoldToBet), Sort: t.FoldToBet ?? -1), new StatCell(Pct(pl.FoldToBet), 2, Sort: pl.FoldToBet ?? -1),
                new StatCell(Pct(y.Aggression), 2, Sort: y.Aggression ?? -1)
            ], null, $"{name}: they acted {t.Seen:#,0} times · faced a bet {t.Faced:#,0}", Faint: t.Seen < 10));
        }
        var streets = new StatTable
        {
            Title = "Street by street",
            Note = "Aggression = bets and raises of all their actions on the street; fold = the first bet they faced there. Next to each, the average opponent's.",
            Columns = [new StatColumn("Street"), new StatColumn("Played"), new StatColumn("Aggression"), new StatColumn("Average"), new StatColumn("Fold to a bet"), new StatColumn("Average"), new StatColumn("You with them")],
            Rows = r.Them.Hands == 0 ? [] : streetRows
        };
        // how their play changed: month by month (hands from the games you shared)
        var byMonth = new SortedDictionary<DateTime, PlayerCounts>();
        foreach (var row in games)
            if (row.Hands?.Summary is { } sum && sum.Players.TryGetValue(o.Name, out var pc))
            {
                var m = new DateTime(row.Start.Year, row.Start.Month, 1);
                if (!byMonth.TryGetValue(m, out var acc)) byMonth[m] = acc = new PlayerCounts();
                acc.Add(pc);
            }
        var trend = new StatTable
        {
            Title = "How their play changed",
            Note = "Month by month, in the hands of the games you shared. Faded: under 30 hands that month.",
            Columns = [new StatColumn("Month"), new StatColumn("Hands"), new StatColumn("VPIP"), new StatColumn("PFR"), new StatColumn("Shoves first in"), new StatColumn("Calls an all-in"), new StatColumn("Aggression")],
            Rows = byMonth.Reverse().Select(kv => new StatRow(
            [
                new StatCell(kv.Key.ToString("MMMM yyyy", CultureInfo.CurrentCulture), Sort: kv.Key.Ticks), new StatCell(kv.Value.Hands.ToString("#,0", CultureInfo.CurrentCulture), Sort: kv.Value.Hands),
                new StatCell(Pct(kv.Value.VpipRate), Sort: kv.Value.VpipRate ?? -1), new StatCell(Pct(kv.Value.PfrRate), Sort: kv.Value.PfrRate ?? -1),
                new StatCell(Pct(kv.Value.OpenShoveRate), Sort: kv.Value.OpenShoveRate ?? -1), new StatCell(Pct(kv.Value.CallShoveRate), Sort: kv.Value.CallShoveRate ?? -1),
                new StatCell(kv.Value.AggressionFactor is { } af ? af.ToString("0.0", CultureInfo.CurrentCulture) : "—", Sort: kv.Value.AggressionFactor ?? -1)
            ], null, "", Faint: kv.Value.Hands < 30)).ToList()
        };

        return new RivalDetail
        {
            StyleLabel = profile.Label,
            StyleSummary = profile.Summary,
            StyleChips = profile.Chips,
            StylePoints = points,
            Traits = traits,
            Tips = profile.Tips,
            Streets = streets,
            Trend = trend,
            Ranges = r.Them.Hands > 0 ? new RivalRanges(r.Them, o.Shown, v.Shoved) : null,
            HasStyle = r.Them.Hands > 0,
            Name = o.Name,
            Country = o.Country,
            Code = o.Country.Length > 0 ? Countries.Code(o.Country) : "?",
            Subtitle = (o.Country.Length > 0 ? o.Country + " · " : "") + $"{Plural(o.Count, "game", "games")} together · last met {Day(o.Last)}"
                       + (r.Them.Style is { } style ? " · " + style.ToLowerInvariant() : ""),
            Currency = a.Currency,
            Tiles = tiles,
            HandTiles = hands,
            NoHands = v.Hands > 0 ? "" : "Bring in the hand histories (HH… files) of your games with them for the chips between you, pots, showdowns, all-ins and how you answer each other.",
            RunPoints = run,
            ChipPoints = chips,
            Hours = EdgeBars(narrow.ByHourWindow(), x => x.Name, a.All.BreakEven),
            Answers = answers,
            Styles = styles,
            ShownGrid = grid,
            ShownNote = shownNote,
            Pots = pots,
            Games = table
        };
    }
}
