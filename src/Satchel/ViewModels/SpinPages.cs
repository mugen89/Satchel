using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Poker;
using static Satchel.ViewModels.SpinTables;

namespace Satchel.ViewModels;

/// <summary>One of the Spin &amp; Go statistics views (Buy-ins, Time, Opponents…), filled from the page's analysis.</summary>
public abstract partial class SpinPage(GambleSpinsViewModel owner) : ObservableObject
{
    public GambleSpinsViewModel Owner { get; } = owner;
    public abstract string Key { get; }
    public abstract string Title { get; }
    public abstract string Glyph { get; }
    [ObservableProperty] private bool _isEmpty = true;
    public abstract void Refresh(SpinAnalysis a, GambleData data);
}

// ===================== Buy-ins =====================

/// <summary>One buy-in ($1, $5…) with everything about it.</summary>
public sealed class SpinLevelCard
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string Currency { get; init; } = "";
    public IReadOnlyList<MoneyStat> Tiles { get; init; } = [];
    public IReadOnlyList<ProfitPoint> Points { get; init; } = [];
    public StatTable Pools { get; init; } = new();
    public StatTable Places { get; init; } = new();
    public StatTable Months { get; init; } = new();
    public StatTable Parts { get; init; } = new();
}

/// <summary>Spin &amp; Go → Buy-ins: every buy-in side by side, then each one in depth.</summary>
public sealed partial class SpinBuyInsPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    public override string Key => "buyins";
    public override string Title => "Buy-ins";
    public override string Glyph => Glyphs.Cash;

    [ObservableProperty] private StatTable _compare = new();
    [ObservableProperty] private IReadOnlyList<SpinLevelCard> _levels = [];
    /// <summary>Pools the files showed shared with 2nd (and 3rd): how, and where you finished in them.</summary>
    [ObservableProperty] private StatTable _sharedPools = new();

    public bool HasSharedPools => SharedPools.Rows.Count > 0;
    partial void OnSharedPoolsChanged(StatTable value) => OnPropertyChanged(nameof(HasSharedPools));

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        IsEmpty = a.Rows.Count == 0;
        var levels = a.ByLevel();
        Compare = Groups("Every buy-in", "Buy-in", levels, a, "Rows fade with fewer than 10 games. Click a column to sort.", total: true);
        Levels = levels.OrderByDescending(g => g.Games).Select(g => Card(g, a)).ToList();
        SharedPools = Shared(a);
    }

    /// <summary>The pool sizes the files showed shared with more than the winner (PokerStars pays 80% / 20% at 10×).</summary>
    public static StatTable Shared(SpinAnalysis a)
    {
        var seen = SpinPayouts.Seen(a.Everything.Select(r => r.Game));
        return new StatTable
        {
            Title = "Shared prize pools",
            Note = "Big pools also pay 2nd (and sometimes 3rd). These are the splits the site's files showed; logging a game by hand uses them unless you set your own pay table (Goals & pay tables). "
                   + "Without the multiplier luck, each place gets its usual share of the average pool.",
            Columns =
            [
                new StatColumn("Pool"), new StatColumn("Site", Left: true), new StatColumn("Games"), new StatColumn("1st"), new StatColumn("2nd"), new StatColumn("3rd"),
                new StatColumn("You", "Where you finished in these games"), new StatColumn("Your net")
            ],
            Rows = seen.Select(s =>
            {
                var mine = a.Everything.Where(r => string.Equals(r.Site, s.Site, StringComparison.OrdinalIgnoreCase) && Math.Round(r.Multiplier, 1) == s.Multiplier).ToList();
                var places = string.Join(" · ", mine.GroupBy(r => r.Place).OrderBy(g => g.Key).Select(g => g.Count() > 1 ? $"{Spins.Place(g.Key)} ×{g.Count()}" : Spins.Place(g.Key)));
                decimal net = mine.Sum(r => r.Profit);
                return new StatRow(
                [
                    new StatCell(Spins.Multiplier(s.Multiplier), Sort: s.Multiplier), new StatCell(s.Site.Length > 0 ? s.Site : "—", 2),
                    new StatCell(s.Games.ToString("#,0", CultureInfo.CurrentCulture), Sort: s.Games),
                    new StatCell(Pct(s.First), Sort: s.First), new StatCell(Pct(s.Second), Sort: s.Second), new StatCell(Pct(s.Third), Sort: s.Third),
                    new StatCell(places.Length > 0 ? places : "—", 2), new StatCell(mine.Count > 0 ? a.Signed(net) : "—", Tone(net), Sort: (double)net)
                ], null, $"{Spins.Multiplier(s.Multiplier)} at {(s.Site.Length > 0 ? s.Site : "this site")}: {Plural(s.Games, "game", "games")} shared {s.First:P0} / {s.Second:P0} / {s.Third:P0}");
            }).ToList()
        };
    }

    private static SpinLevelCard Card(SpinGroup g, SpinAnalysis all)
    {
        var a = all;
        var rows = g.Rows;
        decimal fees = rows.Sum(r => r.Game.Details.Fee > 0 ? r.Game.Details.Fee : 0);
        decimal fullBuyIns = rows.Where(r => r.Game.Details.Fee > 0).Sum(r => r.BuyIn);
        double hours = rows.Sum(r => r.Minutes) / 60;
        var swings = Swings(rows);
        var be = g.BreakEven;
        int needed = g.WinRate is { } wr ? SpinAnalysis.GamesFor(wr, 0.02) : 0;
        var tiles = new List<MoneyStat>
        {
            new("Net", a.Signed(g.Net), $"{Plural(g.Games, "game", "games")} · {SignedPct(g.Roi)} return · {Num(g.NetBuyIns ?? 0, "0.#")} buy-ins", Tone(g.Net)),
            new("Games won", Pct(g.WinRate), be is { } b ? $"{g.Wins} of {g.Games} · you need {Pct(b)} at the average pool ({Mult(g.ExpectedMultiplier)})" : $"{g.Wins} of {g.Games}", WinTone(g)),
            new("Without the multiplier luck", a.Signed(g.LuckFreeNet), $"{SignedPct(g.LuckFreeRoi)} return if every {(SpinPayouts.AnyShared(a.PlaceShares) ? "game paid its place's share of" : "win paid")} the average pool", Tone(g.LuckFreeNet)),
            new("Multiplier luck", a.Signed(g.Net - g.LuckFreeNet), $"your wins drew {Mult(g.AverageWonMultiplier)} on average, against {Mult(g.ExpectedMultiplier)} for an average pool"
                + (g.SharedPrizes > 0 ? $" · shared big pools paid your 2nd places {a.Money(g.SharedPrizes)}" : ""), Tone(g.Net - g.LuckFreeNet)),
            new("Places", g.AveragePlace is { } ap ? ap.ToString("0.00", CultureInfo.CurrentCulture) : "—",
                $"1st {Pct((double)g.Wins / Math.Max(1, g.Games))} · 2nd {Pct((double)g.Seconds / Math.Max(1, g.Games))} · 3rd {Pct((double)g.Thirds / Math.Max(1, g.Games))}"),
            new("Heads-up", Pct(g.HeadsUpWon), $"won of the heads-ups you reached · you reached one in {Pct(g.HeadsUpReached)} of games (2 of 3 players do on average)"),
            new("How sure", g.WinRange is { } r ? $"{r.Low:P0}–{r.High:P0}" : "—",
                g.Edge is { } z ? $"your true win rate, 95% · {(Math.Abs(z) >= 1.96 ? (z > 0 ? "clearly above" : "clearly below") : "not yet clearly above or below")} break-even" + (needed > g.Games ? $" · ±2% needs about {needed:#,0} games" : "") : ""),
            new("Pace", hours >= 0.25 ? $"{Num(g.Games / hours, "0")} an hour" : "—",
                $"{Hours(rows.Sum(r => r.Minutes))} at the tables · a game {Minutes(g.AverageMinutes)} (wins {Minutes(g.AverageWinMinutes)}, losses {Minutes(g.AverageLossMinutes)})"),
            new("Swings", a.Signed(-swings.Drawdown), $"biggest drop over {Plural(swings.DrawdownGames, "game", "games")} · best run {swings.Best} won · worst {swings.Worst} without a win", swings.Drawdown > 0 ? -1 : 0),
            new("Fees paid", fees > 0 ? a.Money(fees) : "—", fees > 0 && fullBuyIns > 0 ? $"{Pct((double)(fees / fullBuyIns))} of the buy-ins went to the site" : "from the summaries' buy-ins"),
            new("Biggest pool", Mult(g.BiggestMultiplier), $"biggest prize {a.Money(g.BiggestPrize)} · {rows.Count(r => r.Multiplier >= 5)} games at 5× or more"),
        };
        if (g.Hands > 0) tiles.Add(new MoneyStat("Hands", g.Hands.ToString("#,0", CultureInfo.CurrentCulture), $"{Num((double)g.Hands / Math.Max(1, rows.Count(r => r.Game.Hands > 0)), "0.#")} a game (games with hand histories)"));
        var pools = rows.GroupBy(r => r.Multiplier).OrderBy(x => x.Key).Select(x => SpinGroup.Of(x.Key > 0 ? Spins.Multiplier(x.Key) : "Not set", x, x.Key)).ToList();
        int n = Math.Max(1, g.Games);
        var poolTable = new StatTable
        {
            Title = "Prize pools",
            Note = "How often each pool came up, and how you did in it.",
            Columns = [new StatColumn("Pool"), new StatColumn("Games"), new StatColumn("Share"), new StatColumn("Won"), new StatColumn("Win %"), new StatColumn("Prizes"), new StatColumn("Net")],
            Rows = pools.Select(p => new StatRow(
            [
                new StatCell(p.Name, Bar: (double)p.Games / n, BarTone: 2),
                new StatCell(p.Games.ToString("#,0", CultureInfo.CurrentCulture), Sort: p.Games),
                new StatCell(Pct((double)p.Games / n), Sort: p.Games),
                new StatCell(p.Wins.ToString("#,0", CultureInfo.CurrentCulture), Sort: p.Wins),
                new StatCell(Pct(p.WinRate), Sort: p.WinRate ?? -1),
                new StatCell(a.Money(p.Prizes), Sort: (double)p.Prizes),
                new StatCell(a.Signed(p.Net), Tone(p.Net), Sort: (double)p.Net)
            ], null, $"{p.Name} pools\n{Plural(p.Games, "game", "games")} · won {p.Wins} · prizes {a.Money(p.Prizes)}", Faint: p.Games < 3)).ToList()
        };
        var places = new[] { 1, 2, 3 }.Select(pl => (Place: pl, Count: rows.Count(r => r.Place == pl), Prize: rows.Where(r => r.Place == pl).Sum(r => r.Prize))).ToList();
        var placeTable = new StatTable
        {
            Title = "Where you finished",
            Columns = [new StatColumn("Place"), new StatColumn("Games"), new StatColumn("Share"), new StatColumn("Prizes")],
            Rows = places.Select(p => new StatRow(
            [
                new StatCell(Spins.Place(p.Place), Bar: (double)p.Count / n, BarTone: p.Place == 1 ? 1 : 2),
                new StatCell(p.Count.ToString("#,0", CultureInfo.CurrentCulture), Sort: p.Count),
                new StatCell(Pct((double)p.Count / n), Sort: p.Count),
                new StatCell(a.Money(p.Prize), Sort: (double)p.Prize)
            ])).ToList()
        };
        var sub = SubAnalysis(all, rows);
        return new SpinLevelCard
        {
            Title = $"{all.Level(g.Rows[0].Level)} Spin & Go",
            Subtitle = $"{Plural(g.Games, "game", "games")} · {Day(g.First!.Value)} – {Day(g.Last!.Value)}" + (g.AverageTables is { } t ? $" · {Tables(t)} at once on average" : ""),
            Currency = a.Currency,
            Tiles = tiles,
            Points = Curve(rows, a),
            Pools = poolTable,
            Places = placeTable,
            Months = Groups("Month by month", "Month", sub.ByMonth(), sub),
            Parts = Groups("Time of day", "Part of the day", sub.ByPartOfDay(), sub)
        };
    }

    /// <summary>The same analysis, narrowed to some rows (one buy-in).</summary>
    public static SpinAnalysis SubAnalysis(SpinAnalysis all, IReadOnlyList<SpinRow> rows) => SpinAnalysis.Narrow(all, rows);

    public static List<ProfitPoint> Curve(IReadOnlyList<SpinRow> rows, SpinAnalysis a)
    {
        var points = new List<ProfitPoint>();
        if (rows.Count == 0) return points;
        double total = 0, luckFree = 0;
        points.Add(new ProfitPoint(rows[0].Start, 0, 0, "Start"));
        int i = 0;
        foreach (var r in rows.OrderBy(r => r.End))
        {
            i++;
            total += (double)r.Profit;
            luckFree += (double)r.LuckFreeProfit;
            points.Add(new ProfitPoint(r.End, total, luckFree, $"Game {i} · {DayTime(r.Start)} · {Spins.Multiplier(r.Multiplier)} · {Spins.Place(r.Place)} · {a.Signed(r.Profit)}"));
        }
        return points;
    }

    public static (int Best, int Worst, decimal Drawdown, int DrawdownGames) Swings(IEnumerable<SpinRow> rows)
    {
        int best = 0, worst = 0, run = 0, i = 0, peakAt = 0, downGames = 0;
        decimal total = 0, peak = 0, down = 0;
        foreach (var r in rows.OrderBy(r => r.End))
        {
            i++;
            run = r.IsWin ? (run > 0 ? run + 1 : 1) : (run < 0 ? run - 1 : -1);
            best = Math.Max(best, run);
            worst = Math.Max(worst, -run);
            total += r.Profit;
            if (total > peak) { peak = total; peakAt = i; }
            if (peak - total > down) { down = peak - total; downGames = i - peakAt; }
        }
        return (best, worst, down, downGames);
    }
}

// ===================== Time =====================

/// <summary>Spin &amp; Go → Time: when you play best — findings first, then every way of slicing the clock.</summary>
public sealed partial class SpinTimePage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    public override string Key => "time";
    public override string Title => "Time";
    public override string Glyph => Glyphs.Clock;

    [ObservableProperty] private IReadOnlyList<SpinInsight> _insights = [];
    [ObservableProperty] private string _insightNote = "";
    [ObservableProperty] private IReadOnlyList<BarPoint> _hourBars = [];
    [ObservableProperty] private IReadOnlyList<BarPoint> _weekdayBars = [];
    [ObservableProperty] private IReadOnlyList<HeatCell> _heat = [];
    [ObservableProperty] private IReadOnlyList<string> _heatRows = [];
    [ObservableProperty] private IReadOnlyList<string> _heatColumns = [];
    [ObservableProperty] private IReadOnlyList<BarPoint> _dayBars = [];
    [ObservableProperty] private string _breakEvenText = "";
    [ObservableProperty] private IReadOnlyList<StatTable> _clockTables = [];
    [ObservableProperty] private IReadOnlyList<StatTable> _sessionTables = [];
    [ObservableProperty] private IReadOnlyList<StatTable> _moodTables = [];
    [ObservableProperty] private IReadOnlyList<StatTable> _calendarTables = [];

    public bool HasInsights => Insights.Count > 0;
    partial void OnInsightsChanged(IReadOnlyList<SpinInsight> value) => OnPropertyChanged(nameof(HasInsights));

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        IsEmpty = a.Rows.Count == 0;
        var be = a.All.BreakEven;
        BreakEvenText = be is { } b ? $"Bars show how often you won against the {Pct(b)} you need to break even at the average pool ({Mult(a.All.ExpectedMultiplier)}). Faded bars have few games." : "";
        Insights = a.Insights();
        InsightNote = Insights.Count > 0
            ? "Each finding compares those games with all the others. How often you win is what's compared: the pool you draw is luck, how often you win is mostly you. \"Clear\" means a difference that big would turn up by chance less than 1 time in 20."
            : a.Rows.Count < 60
                ? $"Findings need more games: about 20 in a group and 20 outside it before a difference can be told from luck. You have {Plural(a.Rows.Count, "game", "games")} in this view."
                : "No clear differences yet: your results look about the same at every time and in every situation so far.";
        var byHour = a.ByHour();
        var day = Enumerable.Range(0, 24).Select(h => byHour.FirstOrDefault(x => (int)x.Order == h) ?? SpinGroup.Of($"{h:00}:00", [], h)).ToList();
        HourBars = EdgeBars(day, g => g.Name[..2], be);
        var byDay = a.ByWeekday();
        var week = Enumerable.Range(0, 7).Select(d => byDay.FirstOrDefault(x => (int)x.Order == d) ?? SpinGroup.Of(SpinAnalysis.WeekdayName(d), [], d)).ToList();
        WeekdayBars = EdgeBars(week, g => g.Name.Length > 3 ? g.Name[..3] : g.Name, be);
        var cells = a.Heat();
        int most = 1;
        foreach (var c in cells) most = Math.Max(most, c.Games);
        var heat = new List<HeatCell>();
        foreach (var c in cells)
            heat.Add(new HeatCell(c.Row, c.Column, c.Value is { } v ? Math.Clamp(v / 0.3, -1, 1) : null, Math.Sqrt((double)c.Games / most), "", c.Tip));
        Heat = heat;
        HeatRows = Enumerable.Range(0, 7).Select(SpinAnalysis.WeekdayShort).ToList();
        HeatColumns = Enumerable.Range(0, 24).Select(h => h.ToString("00", CultureInfo.InvariantCulture)).ToList();
        // the last 60 days that had games: net per day
        var days = a.ByDay().Take(60).Reverse().ToList();
        DayBars = days.Select(d => new BarPoint(d.Rows[0].Start.ToString("d/M", CultureInfo.CurrentCulture), (double)d.Net, Math.Min(1, d.Games / 20.0),
            $"{d.Name} · {Plural(d.Games, "game", "games")} · won {Pct(d.WinRate)}", a.Signed(d.Net))).ToList();

        ClockTables =
        [
            Groups("By hour", "Hour", byHour, a),
            Groups("Three-hour windows", "Hours", a.ByHourWindow(), a),
            Groups("Part of the day", "Part", a.ByPartOfDay(), a),
            Groups("By weekday", "Day", week.Where(g => g.Games > 0).ToList(), a),
            Groups("Weekdays and weekends", "Days", a.ByWeekend(), a),
        ];
        SessionTables =
        [
            Groups("Time into the session", "When", a.BySessionTime(), a, "Do you get worse as a session goes on?"),
            Groups("Game number in the session", "Games", a.ByGameNumber(), a),
            Groups("Tables at once", "Tables", a.ByTables(), a, "Games running when the game started (this one included)."),
            Groups("Sessions by length", "Session", a.BySessionLength(), a, "Every game of sessions of that length."),
            Groups("Long days", "Games that day", a.ByDayVolume(), a, "Every game of days with that many games: does a long day cost you?"),
            Groups("Game number in the day", "Games", a.ByGameOfDay(), a, "Across every session of the day."),
            Groups("The break before a game", "Break", a.ByBreak(), a, "Minutes between the previous game's end and this one's start."),
            Groups("Length of the game", "Length", a.ByLength(), a, "Wins last longer than losses, so long games naturally show more wins."),
        ];
        MoodTables =
        [
            Groups("After wins and losses", "Before the game", a.ByRunBefore(), a, "Does a run of losses (or wins) change how you play the next game? (Results within the hour before.)"),
            Groups("After a big pool", "The game before", a.ByPreviousPool(), a),
        ];
        CalendarTables =
        [
            Groups("Days", "Day", a.ByDay(), a, limit: 14),
            Groups("Weeks", "Week", a.ByWeek(), a, limit: 12),
            Groups("Months", "Month", a.ByMonth(), a, limit: 12),
        ];
    }
}

// ===================== Opponents =====================

/// <summary>An opponent opened: everything about them.</summary>
public sealed class OpponentDetail
{
    public string Name { get; init; } = "";
    public string Country { get; init; } = "";
    public string Code { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public IReadOnlyList<MoneyStat> Tiles { get; init; } = [];
    public IReadOnlyList<MoneyStat> HandTiles { get; init; } = [];
    public string Shown { get; init; } = "";
    public bool HasHands => HandTiles.Count > 0;
    public bool HasShown => Shown.Length > 0;
    public StatTable Games { get; init; } = new();
}

/// <summary>Spin &amp; Go → Opponents: everyone you met, sortable and searchable; open one for the games you shared and how they play.</summary>
public sealed partial class SpinOpponentsPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    private List<OpponentStat> _all = [];
    private SpinAnalysis? _analysis;

    public override string Key => "opponents";
    public override string Title => "Opponents";
    public override string Glyph => Glyphs.People;

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private int _minGames = 1;
    [ObservableProperty] private StatTable _table = new();
    [ObservableProperty] private StatTable _toughest = new();
    [ObservableProperty] private StatTable _easiest = new();
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private OpponentDetail? _selected;

    public IReadOnlyList<Choice<int>> MinChoices { get; } = [new(1, "Everyone"), new(2, "Met 2+ times"), new(3, "3+"), new(5, "5+"), new(10, "10+")];
    public bool HasSelected => Selected != null;
    partial void OnSelectedChanged(OpponentDetail? value) => OnPropertyChanged(nameof(HasSelected));
    partial void OnSearchChanged(string value) => Fill();
    partial void OnMinGamesChanged(int value) => Fill();

    [RelayCommand] private void SetMin(int n) => MinGames = n;
    [RelayCommand] private void CloseDetail() => Selected = null;

    /// <summary>The opponent opened, head to head.</summary>
    [RelayCommand]
    private void HeadToHead()
    {
        if (Selected != null) Owner.ShowRival(Selected.Name);
    }

    [RelayCommand]
    private void Open(object? tag)
    {
        if (tag is OpponentStat o && _analysis != null) Selected = Detail(o, _analysis);
        else if (tag is SpinRow row) Owner.ShowGame(row);
    }

    public void OpenName(string name)
    {
        if (_all.FirstOrDefault(o => o.Name == name) is { } o && _analysis != null) Selected = Detail(o, _analysis);
    }

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        _analysis = a;
        _all = SpinPeople.Opponents(a);
        IsEmpty = _all.Count == 0;
        int withKnown = a.Rows.Count(r => r.Opponents.Count > 0);
        var regulars = _all.Where(o => o.Count >= 5).Select(o => o.Name).ToHashSet(StringComparer.Ordinal);
        var vsRegulars = a.Rows.Where(r => r.Opponents.Any(p => regulars.Contains(p.Name))).ToList();
        var vsNew = a.Rows.Where(r => r.Opponents.Count > 0 && !r.Opponents.Any(p => regulars.Contains(p.Name))).ToList();
        var gReg = SpinGroup.Of("With a regular", vsRegulars);
        var gNew = SpinGroup.Of("Without", vsNew);
        Tiles =
        [
            new MoneyStat("Players met", _all.Count.ToString("#,0", CultureInfo.CurrentCulture), $"in {Plural(withKnown, "game", "games")} with known players"),
            new MoneyStat("Met again", _all.Count(o => o.Count > 1).ToString("#,0", CultureInfo.CurrentCulture), $"{_all.Count(o => o.Count >= 5)} met 5 times or more (regulars)"),
            new MoneyStat("Against regulars", Pct(gReg.WinRate), $"won in {Plural(gReg.Games, "game", "games")} with a regular · {a.Signed(gReg.Net)}", WinTone(gReg)),
            new MoneyStat("Without regulars", Pct(gNew.WinRate), $"won in {Plural(gNew.Games, "game", "games")} · {a.Signed(gNew.Net)}", WinTone(gNew)),
        ];
        var overall = a.All.WinRate ?? 0;
        Toughest = Small("Hardest for you", _all.Where(o => o.Count >= 3 && o.YourWinRate < overall).OrderBy(o => o.YourWinRate).ThenByDescending(o => o.Count).Take(8), a,
            "Met 3 times or more; you win less often against them than overall.");
        Easiest = Small("Easiest for you", _all.Where(o => o.Count >= 3 && o.YourWinRate >= overall).OrderByDescending(o => o.YourWinRate).ThenByDescending(o => o.Count).Take(8), a,
            "Met 3 times or more; you win at least as often as overall.");
        Fill();
        if (Selected != null && _all.FirstOrDefault(o => o.Name == Selected.Name) is { } again) Selected = Detail(again, a);
        else Selected = null;
    }

    private void Fill()
    {
        if (_analysis is not { } a) return;
        var q = Search.Trim();
        var list = _all.Where(o => o.Count >= MinGames && (q.Length == 0 || o.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || o.Country.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
        int most = list.Count == 0 ? 0 : list.Max(o => o.Count);
        Table = new StatTable
        {
            Title = "Everyone you played",
            Note = "Their places are in the games you shared (a player still in when you went out finished above you). Click a player for the details.",
            Limit = 60,
            Empty = q.Length > 0 ? "Nobody by that name" : "No opponents yet — bring in tournament summaries",
            Columns =
            [
                new StatColumn("Player"), new StatColumn("Country", Left: true), new StatColumn("Games"), new StatColumn("Their wins"),
                new StatColumn("Their win %", "How often they won the games you shared (33% is average at three players)"),
                new StatColumn("You won"), new StatColumn("Your win %"), new StatColumn("You vs them", "Games where you finished above them – below them"),
                new StatColumn("Your net"), new StatColumn("VPIP", "From hand histories"), new StatColumn("Last met")
            ],
            Rows = list.Select(o => OpponentRow(o, a, most)).ToList()
        };
    }

    private static StatRow OpponentRow(OpponentStat o, SpinAnalysis a, int most)
    {
        var tip = $"{o.Name}{(o.Country.Length > 0 ? " · " + o.Country : "")}\n{Plural(o.Count, "game", "games")} together · they won {o.TheirWins} · you won {o.YourWins} · heads-up {o.HeadsUpWon}–{o.HeadsUpLost}";
        return new StatRow(
        [
            new StatCell(o.Name, Bar: most > 0 ? (double)o.Count / most : null, BarTone: 2),
            new StatCell(o.Country.Length > 0 ? $"{Countries.Code(o.Country)}  {o.Country}" : "—", 2),
            new StatCell(o.Count.ToString("#,0", CultureInfo.CurrentCulture), Sort: o.Count),
            new StatCell(o.TheirWins.ToString("#,0", CultureInfo.CurrentCulture), Sort: o.TheirWins),
            new StatCell(Pct(o.TheirWinRate), o.KnownWinner >= 5 && o.TheirWinRate is { } tw ? (tw > 0.4 ? -1 : tw < 0.27 ? 1 : 0) : 0, Sort: o.TheirWinRate ?? -1),
            new StatCell(o.YourWins.ToString("#,0", CultureInfo.CurrentCulture), Sort: o.YourWins),
            new StatCell(Pct(o.YourWinRate), Sort: o.YourWinRate ?? -1),
            new StatCell($"{o.YouAbove}–{o.YouBelow}", Math.Sign(o.YouAbove - o.YouBelow), Sort: o.YouAbove - o.YouBelow),
            new StatCell(a.Signed(o.YourNet), Tone(o.YourNet), Sort: (double)o.YourNet),
            new StatCell(o.Hands is { Hands: > 0 } h ? Pct(h.VpipRate) : "—", 2, Sort: o.Hands?.VpipRate ?? -1),
            new StatCell(o.Last.ToString("d MMM", CultureInfo.CurrentCulture), 2, Sort: o.Last.Ticks)
        ], o, tip, Faint: o.Count < 2);
    }

    private static StatTable Small(string title, IEnumerable<OpponentStat> list, SpinAnalysis a, string note)
    {
        var rows = list.ToList();
        return new StatTable
        {
            Title = title,
            Note = note,
            Empty = "Not enough games against the same players yet",
            Columns = [new StatColumn("Player"), new StatColumn("Games"), new StatColumn("Your win %"), new StatColumn("Your net")],
            Rows = rows.Select(o => new StatRow(
            [
                new StatCell(o.Name), new StatCell(o.Count.ToString(CultureInfo.CurrentCulture), Sort: o.Count),
                new StatCell(Pct(o.YourWinRate), Sort: o.YourWinRate ?? -1), new StatCell(a.Signed(o.YourNet), Tone(o.YourNet), Sort: (double)o.YourNet)
            ], o, $"{o.Name}\n{Plural(o.Count, "game", "games")} · you won {o.YourWins}")).ToList()
        };
    }

    private static OpponentDetail Detail(OpponentStat o, SpinAnalysis a)
    {
        var tiles = new List<MoneyStat>
        {
            new("Games together", o.Count.ToString("#,0", CultureInfo.CurrentCulture), $"first {Day(o.First)} · last {Day(o.Last)}"),
            new("Their places", $"{o.TheirWins} · {o.TheirSeconds} · {o.TheirThirds}", $"1st · 2nd · 3rd" + (o.TheirUnknown > 0 ? $" · {o.TheirUnknown} still in when you went out" : "")),
            new("They won", Pct(o.TheirWinRate), $"of {Plural(o.KnownWinner, "game", "games")} with a known winner · prizes {a.Money(o.TheirPrizes)}",
                o.TheirWinRate is { } tw && o.KnownWinner >= 5 ? (tw > 0.4 ? -1 : tw < 0.27 ? 1 : 0) : 0),
            new("You won", Pct(o.YourWinRate), $"{o.YourWins} of {o.Count} · net {a.Signed(o.YourNet)} · luck-free {a.Signed(o.YourLuckFreeNet)}", Tone(o.YourNet)),
            new("Head to head", $"{o.YouAbove}–{o.YouBelow}", "games you finished above them – below them", Math.Sign(o.YouAbove - o.YouBelow)),
            new("Heads-up at the end", $"{o.HeadsUpWon}–{o.HeadsUpLost}", "when the last two were you and them", Math.Sign(o.HeadsUpWon - o.HeadsUpLost)),
        };
        var hands = new List<MoneyStat>();
        if (o.Hands is { Hands: > 0 } h)
        {
            hands.Add(new MoneyStat("Hands seen", h.Hands.ToString("#,0", CultureInfo.CurrentCulture), h.Style ?? "a style shows after 20 hands"));
            hands.Add(new MoneyStat("VPIP / PFR", $"{Pct(h.VpipRate)} / {Pct(h.PfrRate)}", "plays a hand / raises before the flop"));
            hands.Add(new MoneyStat("Open shove", Pct(h.OpenShoveRate), $"first in all-in · limps {Pct(h.LimpRate)}"));
            hands.Add(new MoneyStat("Calls a shove", Pct(h.CallShoveRate), $"of {Plural(h.FacedShove, "all-in", "all-ins")} faced"));
            hands.Add(new MoneyStat("3-bet", Pct(h.ThreeBetRate), $"steals {Pct(h.StealRate)} · folds to a steal {Pct(h.FoldToStealRate)}"));
            hands.Add(new MoneyStat("After the flop", h.AggressionFactor is { } af ? af.ToString("0.0", CultureInfo.CurrentCulture) : "—",
                $"aggression (bets+raises per call) · c-bet {Pct(h.CbetRate)} · folds to a c-bet {Pct(h.FoldToCbetRate)}"));
            hands.Add(new MoneyStat("Showdowns", Pct(h.Wtsd), $"of flops seen · won {Pct(h.Wsd)} of them"));
        }
        var shown = o.Shown.GroupBy(x => x).OrderByDescending(x => x.Count()).ThenBy(x => x.Key).Select(x => x.Count() > 1 ? $"{x.Key} ×{x.Count()}" : x.Key);
        var games = o.Games.OrderByDescending(r => r.Start).ToList();
        return new OpponentDetail
        {
            Name = o.Name,
            Country = o.Country,
            Code = Countries.Code(o.Country),
            Subtitle = (o.Country.Length > 0 ? o.Country + " · " : "") + Plural(o.Count, "game", "games") + " together",
            Tiles = tiles,
            HandTiles = hands,
            Shown = string.Join(", ", shown),
            Games = new StatTable
            {
                Title = "Games together",
                Limit = 20,
                Columns = [new StatColumn("Played"), new StatColumn("Buy-in"), new StatColumn("Pool"), new StatColumn("You"), new StatColumn("They"), new StatColumn("Your net")],
                Rows = games.Select(r =>
                {
                    var them = r.Game.Details.Players.FirstOrDefault(p => p.Name == o.Name);
                    return new StatRow(
                    [
                        new StatCell(DayTime(r.Start), Sort: r.Start.Ticks), new StatCell(a.Level(r.Level), Sort: (double)r.Level),
                        new StatCell(Spins.Multiplier(r.Multiplier), Sort: r.Multiplier), new StatCell(Spins.Place(r.Place), r.IsWin ? 1 : 0, Sort: r.Place),
                        new StatCell(them is { Place: > 0 } t ? Spins.Place(t.Place) : "still in", them?.Place == 1 ? -1 : 0, Sort: them?.Place ?? 0),
                        new StatCell(a.Signed(r.Profit), Tone(r.Profit), Sort: (double)r.Profit)
                    ], r, $"Tournament #{r.Game.TournamentId}\n{string.Join(" · ", r.Game.Details.Players.OrderBy(p => p.Place == 0 ? 9 : p.Place).Select(p => $"{(p.Place > 0 ? Spins.Place(p.Place) : "in")} {p.Name}"))}");
                }).ToList()
            }
        };
    }
}

// ===================== Countries =====================

/// <summary>Spin &amp; Go → Countries: where your opponents are from, how you do against them, how they finish and play.</summary>
public sealed partial class SpinCountriesPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    public override string Key => "countries";
    public override string Title => "Countries";
    public override string Glyph => Glyphs.Globe;

    [ObservableProperty] private StatTable _countries = new();
    [ObservableProperty] private StatTable _regions = new();
    [ObservableProperty] private StatTable _styles = new();
    [ObservableProperty] private IReadOnlyList<ChartSlice> _slices = [];
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private string _centerText = "";

    public bool HasStyles => Styles.Rows.Count > 0;
    partial void OnStylesChanged(StatTable value) => OnPropertyChanged(nameof(HasStyles));

    /// <summary>A country's row: its players in Opponents.</summary>
    [RelayCommand]
    private void Open(object? tag)
    {
        if (tag is string country && country.Length > 0) Owner.ShowOpponents(country);
    }

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        var list = SpinPeople.CountriesOf(a);
        IsEmpty = list.Count == 0;
        int seats = list.Sum(c => c.Seats);
        Countries = Table("By country", "Country", list, a, true, "A game counts for a country when at least one opponent was from it. Their win % is per player: 33% is average at three players.");
        Regions = Table("By region", "Region", SpinPeople.Regions(a), a, false, "");
        var withHands = list.Where(c => c.HandCounts.Hands >= 20).OrderByDescending(c => c.HandCounts.Hands).ToList();
        Styles = SpinTables.HandGroups("How they play (from hand histories)", "Country", withHands.Select(c => (c.Country, c.HandCounts)),
            "Countries with 20 hands or more.");
        var top = list.Take(6).ToList();
        var slices = top.Select((c, i) => new ChartSlice(c.Country, c.Seats, i, Plural(c.Seats, "seat", "seats"))).ToList();
        if (list.Count > 6) slices.Add(new ChartSlice("Other", list.Skip(6).Sum(c => c.Seats), -1, Plural(list.Skip(6).Sum(c => c.Seats), "seat", "seats")));
        Slices = slices;
        CenterText = list.Count.ToString(CultureInfo.CurrentCulture);
        var best = list.Where(c => c.Count >= 10).OrderByDescending(c => c.YourWinRate).FirstOrDefault();
        var worst = list.Where(c => c.Count >= 10).OrderBy(c => c.YourWinRate).FirstOrDefault();
        var strongest = list.Where(c => c.TheirKnownGames >= 10).OrderByDescending(c => c.TheirWinRate).FirstOrDefault();
        Tiles =
        [
            new MoneyStat("Countries", list.Count.ToString(CultureInfo.CurrentCulture), $"{Plural(seats, "opponent seat", "opponent seats")} · {list.FirstOrDefault()?.Country ?? "—"} most often"),
            new MoneyStat("Your best", best?.Country ?? "—", best != null ? $"you won {Pct(best.YourWinRate)} of {Plural(best.Count, "game", "games")}" : "10 games against a country first", best != null ? 1 : 0),
            new MoneyStat("Your hardest", worst?.Country ?? "—", worst != null ? $"you won {Pct(worst.YourWinRate)} of {Plural(worst.Count, "game", "games")}" : "10 games against a country first", worst != null ? -1 : 0),
            new MoneyStat("They win most", strongest?.Country ?? "—", strongest != null ? $"a player from there won {Pct(strongest.TheirWinRate)} (33% is average)" : ""),
        ];
    }

    private static StatTable Table(string title, string first, List<CountryStat> list, SpinAnalysis a, bool code, string note)
    {
        int most = list.Count == 0 ? 0 : list.Max(c => c.Count);
        return new StatTable
        {
            Title = title,
            Note = note,
            Limit = code ? 25 : 0,
            Columns =
            [
                new StatColumn(first), new StatColumn("Players"), new StatColumn("Games"), new StatColumn("Your win %"), new StatColumn("Your net"),
                new StatColumn("Your return"), new StatColumn("Their win %", "How often one of them won (per player)"), new StatColumn("You vs them", "You finished above – below them")
            ],
            Rows = list.Select(c => new StatRow(
            [
                new StatCell(code && c.Code.Length > 0 ? $"{c.Code}  {c.Country}" : c.Country, Bar: most > 0 ? (double)c.Count / most : null, BarTone: 2),
                new StatCell(c.Players.Count.ToString("#,0", CultureInfo.CurrentCulture), Sort: c.Players.Count),
                new StatCell(c.Count.ToString("#,0", CultureInfo.CurrentCulture), Sort: c.Count),
                new StatCell(Pct(c.YourWinRate), Sort: c.YourWinRate ?? -1),
                new StatCell(a.Signed(c.YourNet), Tone(c.YourNet), Sort: (double)c.YourNet),
                new StatCell(SignedPct(c.YourRoi), Tone(c.YourRoi), Sort: c.YourRoi ?? -9),
                new StatCell(Pct(c.TheirWinRate), c.TheirKnownGames >= 10 && c.TheirWinRate is { } t ? (t > 0.4 ? -1 : t < 0.27 ? 1 : 0) : 0, Sort: c.TheirWinRate ?? -1),
                new StatCell($"{c.YouAbove}–{c.YouBelow}", Math.Sign(c.YouAbove - c.YouBelow), Sort: c.YouAbove - c.YouBelow)
            ], code ? c.Country : null, $"{c.Country} · {c.Region}\n{Plural(c.Players.Count, "player", "players")} · {Plural(c.Count, "game", "games")} · their prizes {a.Money(c.TheirPrizes)}", Faint: c.Count < 5)).ToList()
        };
    }
}

// ===================== Hands =====================

/// <summary>Spin &amp; Go → Hands: what the hand histories say about your play — and your luck in all-ins.</summary>
public sealed partial class SpinHandsPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    public override string Key => "hands";
    public override string Title => "Hands";
    public override string Glyph => Glyphs.Diamond;

    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<MoneyStat> _luckTiles = [];
    [ObservableProperty] private StatTable _positions = new();
    [ObservableProperty] private StatTable _depths = new();
    [ObservableProperty] private StatTable _allIns = new();
    [ObservableProperty] private StatTable _pots = new();
    [ObservableProperty] private StatTable _styles = new();
    [ObservableProperty] private IReadOnlyList<HeatCell> _grid = [];
    [ObservableProperty] private string _gridNote = "";
    [ObservableProperty] private string _summary = "";
    // 1.4.8: more of your hands
    [ObservableProperty] private IReadOnlyList<MoneyStat> _moreTiles = [];
    [ObservableProperty] private StatTable _streets = new();
    [ObservableProperty] private StatTable _tableSizes = new();
    [ObservableProperty] private StatTable _levels = new();
    [ObservableProperty] private StatTable _equityBuckets = new();
    [ObservableProperty] private StatTable _showdowns = new();
    [ObservableProperty] private IReadOnlyList<ProfitPoint> _chipPoints = [];
    [ObservableProperty] private string _chipNote = "";
    [ObservableProperty] private IReadOnlyList<HeatCell> _rangeGrid = [];
    [ObservableProperty] private string _rangeNote = "";
    /// <summary>The range shown: "shove" (first in all-in), "open" (first in with any raise), "call" (calling an all-in).</summary>
    [ObservableProperty] private string _rangeKind = "shove";
    /// <summary>The stack depth of the range ("" = every depth).</summary>
    [ObservableProperty] private string _rangeDepth = "";
    private HeroHandStats? _hero;

    public IReadOnlyList<Choice<string>> RangeKinds { get; } = [new("shove", "Shoves first in"), new("open", "Raises first in"), new("call", "Calls of an all-in")];
    public IReadOnlyList<Choice<string>> RangeDepths { get; } =
        [new("", "Every depth"), new("<6", "Under 6 bb"), new("6-10", "6–10"), new("10-15", "10–15"), new("15-20", "15–20"), new("20+", "20+")];

    partial void OnRangeKindChanged(string value) => FillRange();
    partial void OnRangeDepthChanged(string value) => FillRange();
    [RelayCommand] private void SetRangeKind(string? k) => RangeKind = k ?? "shove";
    [RelayCommand] private void SetRangeDepth(string? d) => RangeDepth = d ?? "";

    /// <summary>A player's row (how your opponents play): their page in Opponents.</summary>
    [RelayCommand]
    private void Open(object? tag)
    {
        if (tag is string name) Owner.ShowOpponent(name);
    }

    public IReadOnlyList<string> GridRows { get; } = "AKQJT98765432".Select(c => c.ToString()).ToList();
    public IReadOnlyList<string> GridColumns { get; } = "AKQJT98765432".Select(c => c.ToString()).ToList();

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        // hands whose summary isn't in yet count too when no filter narrows the games down
        // hands whose tournament has no game at all yet (a hidden game's hands stay out)
        var orphans = Owner.Filtered ? [] : data.HandSets.Where(h => !h.HasGame).ToList();
        var s = SpinPeople.Hero(a, orphans);
        IsEmpty = s.Hands == 0;
        var t = s.Total;
        Summary = s.Hands == 0 ? "" : $"{Plural(s.Hands, "hand", "hands")} from {Plural(s.Tournaments, "tournament", "tournaments")}" +
                  (orphans.Count > 0 ? $" ({orphans.Count} still without their tournament summary)" : "") + $" · {Num(s.Hands / (double)Math.Max(1, s.Tournaments), "0.#")} a game · start {Num(s.AverageStartStack, "0")} chips";
        Tiles =
        [
            new MoneyStat("VPIP", Pct(t.VpipRate), "hands you play (call or raise before the flop)"),
            new MoneyStat("PFR", Pct(t.PfrRate), $"hands you raise · limp {Pct(t.LimpRate)} when first in"),
            new MoneyStat("Open shove", Pct(t.OpenShoveRate), $"first in all-in · opens {Pct(t.OpenRate)}"),
            new MoneyStat("Call a shove", Pct(t.CallShoveRate), $"of {Plural(t.FacedShove, "all-in", "all-ins")} you faced before the flop"),
            new MoneyStat("3-bet", Pct(t.ThreeBetRate), $"steal {Pct(t.StealRate)} · fold to a steal {Pct(t.FoldToStealRate)}"),
            new MoneyStat("After the flop", t.AggressionFactor is { } af ? af.ToString("0.0", CultureInfo.CurrentCulture) : "—", $"aggression · c-bet {Pct(t.CbetRate)} · fold to c-bet {Pct(t.FoldToCbetRate)}"),
            new MoneyStat("Showdowns", Pct(t.Wtsd), $"of flops you saw · you won {Pct(t.Wsd)} of them"),
            new MoneyStat("bb/100", t.BbPer100 is { } bb ? (bb > 0 ? "+" : "") + bb.ToString("0", CultureInfo.CurrentCulture) : "—", $"{(t.NetChips > 0 ? "+" : "")}{t.NetChips:#,0} chips over {Plural(t.Hands, "hand", "hands")}", Tone(t.BbPer100)),
        ];
        int allIns = s.AllIns.Count, won = s.AllIns.Count(x => x.Won);
        double expectedWins = s.AllIns.Sum(x => x.Equity);
        double luck = s.AllIns.Sum(x => x.Luck);
        LuckTiles =
        [
            new MoneyStat("All-ins", allIns.ToString("#,0", CultureInfo.CurrentCulture), allIns > 0 ? $"won {won} · the cards said {Num(expectedWins, "0.#")} ({Pct(s.AllIns.Average(x => x.Equity))} average equity)" : "with cards to come and every hand shown"),
            new MoneyStat("All-in luck", allIns > 0 ? (luck > 0 ? "+" : "") + luck.ToString("#,0", CultureInfo.CurrentCulture) + " chips" : "—",
                allIns > 0 ? $"{(s.AllInLuckBb > 0 ? "+" : "")}{s.AllInLuckBb:0.#} big blinds above what the cards were worth" : "", Math.Sign(luck)),
            new MoneyStat("Win rate from your chips", Pct(s.ChipEvWinRate), s.ChipEvWinRate != null ? $"what your chips say without the all-in luck · real: {Pct(s.WithResult > 0 ? (double)s.WonWithResult / s.WithResult : null)}" : "needs games with hands and results",
                s.ChipEvWinRate is { } cw && a.All.BreakEven is { } be ? Math.Sign(cw - be) : 0),
        ];
        Positions = SpinTables.HandGroups("By position", "Position", PositionOrder.Where(s.ByPosition.ContainsKey).Select(k => (PositionName(k), s.ByPosition[k]))
            .Concat(s.ByPosition.Where(kv => !PositionOrder.Contains(kv.Key)).Select(kv => (PositionName(kv.Key), kv.Value))));
        Depths = SpinTables.HandGroups("By stack depth", "Effective stack", HandStats.DepthOrder.Where(s.ByDepth.ContainsKey).Select(k => (DepthName(k), s.ByDepth[k])),
            "The smaller of your stack and the biggest other stack, in big blinds.");
        AllIns = new StatTable
        {
            Title = "Your all-ins",
            Note = "Equity is your share of the chips played for when the last chips went in.",
            Limit = 15,
            Empty = "No all-ins with every hand shown yet",
            Columns = [new StatColumn("Hand"), new StatColumn("When"), new StatColumn("You"), new StatColumn("Against", Left: true), new StatColumn("Equity"), new StatColumn("Result"), new StatColumn("Luck")],
            Rows = s.AllIns.OrderByDescending(x => x.At).Select(x => new StatRow(
            [
                new StatCell($"#{x.HandId}", 2), new StatCell(DayTime(x.At), Sort: x.At.Ticks), new StatCell(x.Cards),
                new StatCell(x.Against, 2), new StatCell(Pct(x.Equity), Sort: x.Equity),
                new StatCell(x.Won ? "won" : x.Net == 0 ? "split" : "lost", x.Won ? 1 : x.Net < 0 ? -1 : 0, Sort: x.Net),
                new StatCell((x.Luck > 0 ? "+" : "") + x.Luck.ToString("#,0", CultureInfo.CurrentCulture), Math.Sign(x.Luck), Sort: x.Luck)
            ], null, $"{(x.Street == 0 ? "Before the flop" : x.Street == 1 ? "On the flop" : "On the turn")} · pot {x.Pot:#,0} · board {x.Board}\nexpected {x.ExpectedNet:+#,0;−#,0;0} · got {x.Net:+#,0;−#,0;0} chips")).ToList()
        };
        Pots = new StatTable
        {
            Title = "Biggest pots",
            Limit = 10,
            Columns = [new StatColumn("Hand"), new StatColumn("When"), new StatColumn("Cards"), new StatColumn("Board", Left: true), new StatColumn("Pot"), new StatColumn("You")],
            Rows = s.Pots.Take(40).Select(p => new StatRow(
            [
                new StatCell($"#{p.HandId}", 2), new StatCell(DayTime(p.At), Sort: p.At.Ticks), new StatCell(p.Cards), new StatCell(p.Board, 2),
                new StatCell(p.Pot.ToString("#,0", CultureInfo.CurrentCulture), Sort: p.Pot),
                new StatCell((p.Net > 0 ? "+" : "") + p.Net.ToString("#,0", CultureInfo.CurrentCulture), Math.Sign(p.Net), Sort: p.Net)
            ], null, $"{PositionName(p.Position)}\n{(p.NetBb > 0 ? "+" : "")}{p.NetBb:0.#} big blinds")).ToList()
        };
        // opponents' styles from their hands
        var opponents = SpinPeople.Opponents(a).Where(o => o.Hands is { Hands: >= 15 }).OrderByDescending(o => o.Hands!.Hands).Take(30).ToList();
        Styles = new StatTable
        {
            Title = "How your opponents play",
            Note = "Players with 15 hands or more against you.",
            Limit = 15,
            Empty = "Bring in more hand histories to see your opponents' styles",
            Columns = [new StatColumn("Player"), new StatColumn("Hands"), new StatColumn("VPIP"), new StatColumn("PFR"), new StatColumn("Open shove"), new StatColumn("Calls a shove"), new StatColumn("Aggression"), new StatColumn("Style", Left: true)],
            Rows = opponents.Select(o =>
            {
                var h = o.Hands!;
                return new StatRow(
                [
                    new StatCell(o.Name), new StatCell(h.Hands.ToString("#,0", CultureInfo.CurrentCulture), Sort: h.Hands),
                    new StatCell(Pct(h.VpipRate), Sort: h.VpipRate ?? -1), new StatCell(Pct(h.PfrRate), Sort: h.PfrRate ?? -1),
                    new StatCell(Pct(h.OpenShoveRate), Sort: h.OpenShoveRate ?? -1), new StatCell(Pct(h.CallShoveRate), Sort: h.CallShoveRate ?? -1),
                    new StatCell(h.AggressionFactor is { } af2 ? af2.ToString("0.0", CultureInfo.CurrentCulture) : "—", Sort: h.AggressionFactor ?? -1),
                    new StatCell(h.Style ?? "—", 2)
                ], o.Name, $"{o.Name}\nshown: {(o.Shown.Count > 0 ? string.Join(", ", o.Shown.Distinct().Take(12)) : "nothing yet")}");
            }).ToList()
        };
        // the 169 starting hands: pairs on the diagonal, suited above it, offsuit below
        var grid = new List<HeatCell>();
        double maxBb = s.ByCards.Values.Where(c => c.Dealt > 0).Select(c => Math.Abs(c.NetBb / c.Dealt)).DefaultIfEmpty(1).Max();
        int maxDealt = s.ByCards.Values.Select(c => c.Dealt).DefaultIfEmpty(1).Max();
        const string ranks = "AKQJT98765432";
        for (int r = 0; r < 13; r++)
            for (int c = 0; c < 13; c++)
            {
                string label = r == c ? $"{ranks[r]}{ranks[c]}" : r < c ? $"{ranks[r]}{ranks[c]}s" : $"{ranks[c]}{ranks[r]}o";
                s.ByCards.TryGetValue(label, out var cc);
                double? value = cc is { Dealt: > 0 } ? Math.Clamp(cc.NetBb / cc.Dealt / Math.Max(1, maxBb), -1, 1) : null;
                var tip = cc is { Dealt: > 0 }
                    ? $"{label} · dealt {cc.Dealt}, played {cc.Played} ({Pct((double)cc.Played / cc.Dealt)})\nwon {cc.Won} · {(cc.NetBb > 0 ? "+" : "")}{cc.NetBb:0.#} bb ({(cc.NetBb / cc.Dealt > 0 ? "+" : "")}{cc.NetBb / cc.Dealt:0.##} a hand)"
                    : $"{label} · not dealt yet";
                grid.Add(new HeatCell(r, c, value, cc is { Dealt: > 0 } ? Math.Sqrt((double)cc.Dealt / Math.Max(1, maxDealt)) : 0, label, tip));
            }
        Grid = grid;
        GridNote = "Each starting hand coloured by the big blinds it won or lost per hand dealt (green won, red lost; stronger colour = more hands). Pairs on the diagonal, suited hands above it, offsuit below.";
        _hero = s;
        FillMore(s, a);
        FillRange();
    }

    private void FillMore(HeroHandStats s, SpinAnalysis a)
    {
        var t = s.Total;
        MoreTiles =
        [
            new MoneyStat("Fold to a 3-bet", Pct(t.FoldTo3BetRate), $"after raising, facing a re-raise ({t.FoldTo3BetOpp}) · 4-bet {Pct(t.FourBetRate)}"),
            new MoneyStat("Isolate limps", Pct(t.IsoRate), $"raised when only limps were in ({t.IsoOpp})"),
            new MoneyStat("Big blind defence", t.BbDefendOpp > 0 ? $"{Pct(t.BbCallRate)} / {Pct(t.Bb3BetRate)}" : "—",
                $"call / re-raise against one raise ({t.BbDefendOpp}) · fold {Pct(t.BbFoldRate)}"),
            new MoneyStat("After you limp", t.LimpReactOpp > 0 ? $"{Pct(t.LimpFoldRate)} fold" : "—",
                $"facing a raise ({t.LimpReactOpp}): call {Pct(t.LimpCallRate)} · raise {Pct(t.LimpRaiseRate)}"),
            new MoneyStat("Won when you saw the flop", Pct(t.Wwsf), $"of {Plural(t.SawFlop, "flop", "flops")} · {Pct(t.WonNoShowdownRate)} of your wins without a showdown"),
            new MoneyStat("Check-raise", Pct(t.CheckRaiseRate), $"on the flop, checked and then faced a bet ({t.CheckRaiseOpp})"),
            new MoneyStat("Donk bet", Pct(t.DonkRate), $"on the flop, bet into the one who raised before it ({t.DonkOpp})"),
            new MoneyStat("Bad beats · suckouts", $"{s.AllIns.Count(x => !x.Won && x.Net < 0 && x.Equity >= 0.7)} · {s.AllIns.Count(x => x.Won && x.Equity <= 0.3)}",
                "all-ins lost at 70%+ equity · won at 30% or less"),
        ];
        Streets = new StatTable
        {
            Title = "Street by street",
            Note = "Aggression = your bets and raises of all your actions on the street. Fold to a bet = the first bet you faced there.",
            Columns = [new StatColumn("Street"), new StatColumn("Played"), new StatColumn("Aggression"), new StatColumn("Faced a bet"), new StatColumn("Folded to it")],
            Rows = new[] { (Street.Flop, "Flop"), (Street.Turn, "Turn"), (Street.River, "River") }.Select(x =>
            {
                var st = t.OnStreet(x.Item1);
                return new StatRow([new StatCell(x.Item2), new StatCell(st.Seen.ToString("#,0", CultureInfo.CurrentCulture), Sort: st.Seen),
                    new StatCell(Pct(st.Aggression), Sort: st.Aggression ?? -1), new StatCell(st.Faced.ToString("#,0", CultureInfo.CurrentCulture), Sort: st.Faced),
                    new StatCell(Pct(st.FoldToBet), Sort: st.FoldToBet ?? -1)], null, "", Faint: st.Seen < 10);
            }).ToList()
        };
        PlayerCounts Sum(string prefix)
        {
            var total = new PlayerCounts();
            foreach (var (k, v) in s.ByPosition) if (k.StartsWith(prefix, StringComparison.Ordinal)) total.Add(v);
            return total;
        }
        TableSizes = SpinTables.HandGroups("Three-handed and heads-up", "Players", [("Three players", Sum("3-")), ("Heads-up", Sum("2-"))],
            "Spin & Go starts three-handed; once a player is out it's heads-up — two different games.");
        Levels = SpinTables.HandGroups("By blind level", "Level", s.ByLevel.OrderBy(kv => int.TryParse(kv.Key, out var n) ? n : 99)
            .Select(kv => ($"Level {Roman(int.TryParse(kv.Key, out var n) ? n : 0)}", kv.Value)), "Blinds go up every few minutes in a Spin & Go.");
        var buckets = new (string Name, double From, double To)[]
        {
            ("Way behind (under 30%)", 0, 0.3), ("Behind (30–45%)", 0.3, 0.45), ("A coin flip (45–55%)", 0.45, 0.55), ("Ahead (55–70%)", 0.55, 0.7), ("Way ahead (70%+)", 0.7, 1.01)
        };
        var rows = buckets.Select(b => (b.Name, List: s.AllIns.Where(x => x.Equity >= b.From && x.Equity < b.To).ToList())).ToList();
        rows.Add(("You shoved", s.AllIns.Where(x => x.HeroShoved).ToList()));
        rows.Add(("You called", s.AllIns.Where(x => !x.HeroShoved).ToList()));
        rows.Add(("Before the flop", s.AllIns.Where(x => x.Street == 0).ToList()));
        rows.Add(("After the flop", s.AllIns.Where(x => x.Street > 0).ToList()));
        EquityBuckets = new StatTable
        {
            Title = "All-ins by how far ahead you were",
            Note = "Expected = the wins the cards gave you (your equity added up). Luck = chips won above what the cards were worth.",
            Empty = "No all-ins with every hand shown yet",
            Columns = [new StatColumn("All-ins"), new StatColumn("Count"), new StatColumn("Won"), new StatColumn("Expected"), new StatColumn("Average equity"), new StatColumn("Luck")],
            Rows = rows.Where(r => r.List.Count > 0).Select(r =>
            {
                double luck = r.List.Sum(x => x.Luck), expected = r.List.Sum(x => x.Equity);
                return new StatRow([new StatCell(r.Name), new StatCell(r.List.Count.ToString(CultureInfo.CurrentCulture), Sort: r.List.Count),
                    new StatCell(r.List.Count(x => x.Won).ToString(CultureInfo.CurrentCulture), Sort: r.List.Count(x => x.Won)),
                    new StatCell(expected.ToString("0.#", CultureInfo.CurrentCulture), Sort: expected),
                    new StatCell(Pct(r.List.Average(x => x.Equity)), Sort: r.List.Average(x => x.Equity)),
                    new StatCell((luck > 0 ? "+" : "") + luck.ToString("#,0", CultureInfo.CurrentCulture), Math.Sign(luck), Sort: luck)]);
            }).ToList()
        };
        var order = new[] { "Straight flush", "Four of a kind", "Full house", "Flush", "Straight", "Three of a kind", "Two pair", "One pair", "High card" };
        Showdowns = new StatTable
        {
            Title = "Showdowns by the hand you made",
            Empty = "No showdowns yet",
            Columns = [new StatColumn("Hand"), new StatColumn("Showdowns"), new StatColumn("Won"), new StatColumn("Win %"), new StatColumn("Chips")],
            Rows = order.Where(s.Showdowns.ContainsKey).Select(k =>
            {
                var sd = s.Showdowns[k];
                return new StatRow([new StatCell(k), new StatCell(sd.Count.ToString(CultureInfo.CurrentCulture), Sort: sd.Count),
                    new StatCell(sd.Won.ToString(CultureInfo.CurrentCulture), Sort: sd.Won), new StatCell(Pct((double)sd.Won / Math.Max(1, sd.Count)), Sort: (double)sd.Won / Math.Max(1, sd.Count)),
                    new StatCell((sd.NetChips > 0 ? "+" : "") + sd.NetChips.ToString("#,0", CultureInfo.CurrentCulture), Math.Sign(sd.NetChips), Sort: sd.NetChips)]);
            }).ToList()
        };
        // chips hand by hand: what you won, and the same without the all-in luck
        var points = new List<ProfitPoint>();
        if (s.Chips.Count > 0)
        {
            double total = 0, adjusted = 0;
            points.Add(new ProfitPoint(s.Chips[0].At, 0, 0, "Start"));
            int i = 0;
            foreach (var (at, net, luck) in s.Chips)
            {
                i++;
                total += net;
                adjusted += net - luck;
                points.Add(new ProfitPoint(at, total, adjusted, $"Hand {i:#,0} · {DayTime(at)}"));
            }
        }
        ChipPoints = points;
        ChipNote = s.Chips.Count > 0 ? "Chips won or lost hand by hand; the dashed line takes the all-in luck out (all-ins counted at what the cards were worth)." : "";
    }

    private static string Roman(int n)
    {
        if (n <= 0) return "?";
        var map = new (int, string)[] { (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") };
        var sb = new System.Text.StringBuilder();
        foreach (var (v, r) in map) while (n >= v) { sb.Append(r); n -= v; }
        return sb.ToString();
    }

    /// <summary>Your range as a 13×13 grid: how often you shoved / raised first in / called an all-in with each hand.</summary>
    private void FillRange()
    {
        if (_hero is not { } s) { RangeGrid = []; return; }
        const string ranks = "AKQJT98765432";
        var cells = new List<HeatCell>();
        int most = 1;
        var counts = new Dictionary<string, (int Opp, int Did)>(StringComparer.Ordinal);
        if (RangeKind == "call")
        {
            foreach (var (k, v) in s.Calls)
            {
                var parts = k.Split('|');
                if (parts.Length != 2 || (RangeDepth.Length > 0 && parts[0] != RangeDepth)) continue;
                var had = counts.GetValueOrDefault(parts[1]);
                counts[parts[1]] = (had.Opp + v.Faced, had.Did + v.Called);
            }
        }
        else
        {
            foreach (var (k, v) in s.Opens)
            {
                var parts = k.Split('|');
                if (parts.Length != 2 || (RangeDepth.Length > 0 && parts[0] != RangeDepth)) continue;
                var had = counts.GetValueOrDefault(parts[1]);
                counts[parts[1]] = (had.Opp + v.Opp, had.Did + (RangeKind == "shove" ? v.Shove : v.Shove + v.Raise));
            }
        }
        foreach (var v in counts.Values) most = Math.Max(most, v.Opp);
        int opp = counts.Values.Sum(v => v.Opp), did = counts.Values.Sum(v => v.Did);
        for (int r = 0; r < 13; r++)
            for (int c = 0; c < 13; c++)
            {
                string label = r == c ? $"{ranks[r]}{ranks[c]}" : r < c ? $"{ranks[r]}{ranks[c]}s" : $"{ranks[c]}{ranks[r]}o";
                counts.TryGetValue(label, out var n);
                double? value = n.Opp > 0 ? (double)n.Did / n.Opp : null;
                var verb = RangeKind switch { "call" => "called", "open" => "raised", _ => "shoved" };
                var tip = n.Opp > 0 ? $"{label} · {verb} {n.Did} of {n.Opp} ({(double)n.Did / n.Opp:P0})" : $"{label} · {(RangeKind == "call" ? "no all-in faced" : "not first in")} with it yet";
                cells.Add(new HeatCell(r, c, value, n.Opp > 0 ? Math.Sqrt((double)n.Opp / most) : 0, label, tip));
            }
        RangeGrid = cells;
        var what = RangeKind switch { "call" => "called an all-in", "open" => "raised first in (all-in or not)", _ => "shoved first in" };
        RangeNote = opp == 0 ? "Not enough hands here yet."
            : $"How often you {what} with each hand{(RangeDepth.Length > 0 ? $" at {SpinTables.DepthName(RangeDepth).ToLowerInvariant()}" : "")}: {did} of {opp} times ({(double)did / opp:P0}). Stronger colour = more often; faded = few hands.";
    }
}

// ===================== Games =====================

/// <summary>A game opened: its players, places, countries, prizes and hands.</summary>
public sealed class SpinGameDetail
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public IReadOnlyList<MoneyStat> Tiles { get; init; } = [];
    public StatTable Players { get; init; } = new();
    public StatTable AllIns { get; init; } = new();
    public bool HasAllIns => AllIns.Rows.Count > 0;
    public int SessionId { get; init; }
}

/// <summary>Spin &amp; Go → Games: every game, searchable (a player, a country, a tournament number), filtered by place and pool.</summary>
public sealed partial class SpinGamesPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    private SpinAnalysis? _analysis;

    public override string Key => "games";
    public override string Title => "Games";
    public override string Glyph => Glyphs.List;

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private int _place;
    [ObservableProperty] private string _pool = "all";
    [ObservableProperty] private StatTable _table = new();
    [ObservableProperty] private SpinGameDetail? _selected;
    [ObservableProperty] private string _countText = "";

    public IReadOnlyList<Choice<int>> Places { get; } = [new(0, "Any place"), new(1, "Won"), new(2, "2nd"), new(3, "3rd")];
    public IReadOnlyList<Choice<string>> Pools { get; } = [new("all", "Any pool"), new("2", "2×"), new("3", "3×"), new("small", "Under 5×"), new("big", "5× or more")];
    public bool HasSelected => Selected != null;
    partial void OnSelectedChanged(SpinGameDetail? value) => OnPropertyChanged(nameof(HasSelected));
    partial void OnSearchChanged(string value) => Fill();
    partial void OnPlaceChanged(int value) => Fill();
    partial void OnPoolChanged(string value) => Fill();

    [RelayCommand] private void SetPlace(int p) => Place = p;
    [RelayCommand] private void SetPool(string? p) => Pool = p ?? "all";
    [RelayCommand] private void CloseDetail() => Selected = null;

    [RelayCommand]
    private void Open(object? tag)
    {
        if (tag is SpinRow r && _analysis != null) Selected = Detail(r, _analysis);
        else if (tag is string name) Owner.ShowOpponent(name);
    }

    public void OpenRow(SpinRow row)
    {
        if (_analysis != null) Selected = Detail(row, _analysis);
    }

    [RelayCommand]
    private Task OpenSession()
    {
        if (Selected is not { } d || Owner.Owner.Data?.All.FirstOrDefault(e => e.Id == d.SessionId) is not { } session) return Task.CompletedTask;
        return Owner.Owner.OpenSpinSessionAsync(session, force: true);
    }

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        _analysis = a;
        IsEmpty = a.Rows.Count == 0;
        Fill();
        if (Selected != null) Selected = null;
    }

    private void Fill()
    {
        if (_analysis is not { } a) return;
        var q = Search.Trim();
        var list = a.Rows.Where(r =>
                (Place == 0 || r.Place == Place)
                && Pool switch { "2" => r.Multiplier == 2, "3" => r.Multiplier == 3, "small" => r.Multiplier < 5, "big" => r.Multiplier >= 5, _ => true }
                && (q.Length == 0 || r.Game.TournamentId.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || r.Opponents.Any(p => p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Country.Contains(q, StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(r => r.Start).ToList();
        var g = SpinGroup.Of("", list);
        CountText = list.Count == 0 ? "" : $"{Plural(list.Count, "game", "games")} · won {g.Wins} ({Pct(g.WinRate)}) · {a.Signed(g.Net)} · luck-free {a.Signed(g.LuckFreeNet)}";
        Table = new StatTable
        {
            Title = "Games",
            Limit = 100,
            Empty = q.Length > 0 ? "No game with that player, country or number" : "No games here",
            Columns =
            [
                new StatColumn("Played"), new StatColumn("Buy-in"), new StatColumn("Pool"), new StatColumn("Place"), new StatColumn("Prize"),
                new StatColumn("Net"), new StatColumn("Length"), new StatColumn("Hands"), new StatColumn("Tables", "Games running when it started"),
                new StatColumn("Opponents", Left: true)
            ],
            Rows = list.Select(r => new StatRow(
            [
                new StatCell(DayTime(r.Start), Sort: r.Start.Ticks),
                new StatCell(a.Level(r.Level), Sort: (double)r.Level),
                new StatCell(Spins.Multiplier(r.Multiplier), r.Multiplier >= 5 ? 1 : 0, Sort: r.Multiplier),
                new StatCell(Spins.Place(r.Place), r.IsWin ? 1 : 0, Sort: r.Place),
                new StatCell(a.Money(r.Prize), Sort: (double)r.Prize),
                new StatCell(a.Signed(r.Profit), Tone(r.Profit), Sort: (double)r.Profit),
                new StatCell(r.MinutesKnown ? Minutes(r.Minutes) : "—", 2, Sort: r.Minutes),
                new StatCell(r.Game.Hands > 0 ? r.Game.Hands.ToString(CultureInfo.CurrentCulture) : "—", 2, Sort: r.Game.Hands),
                new StatCell(r.TablesAtStart.ToString(CultureInfo.CurrentCulture), 2, Sort: r.TablesAtStart),
                new StatCell(string.Join(", ", r.Opponents.Select(p => p.Country.Length > 0 ? $"{p.Name} ({Countries.Code(p.Country)})" : p.Name)), 2)
            ], r, r.Game.TournamentId.Length > 0 ? $"Tournament #{r.Game.TournamentId}\nclick for the players and the hands" : "Logged by hand")).ToList()
        };
    }

    private static SpinGameDetail Detail(SpinRow r, SpinAnalysis a)
    {
        var d = r.Game.Details;
        var players = d.Players.OrderBy(p => p.Place == 0 ? 9 : p.Place).ToList();
        var hands = r.Hands?.Summary;
        var tiles = new List<MoneyStat>
        {
            new("Result", Spins.Place(r.Place), $"{a.Signed(r.Profit)} · prize {a.Money(r.Prize)}", r.IsWin ? 1 : 0),
            new("Prize pool", Spins.Multiplier(r.Multiplier), $"{a.Money(d.PrizePool > 0 ? d.PrizePool : r.BuyIn * (decimal)r.Multiplier)} · buy-in {a.Level(r.Level)}" + (d.Fee > 0 ? $" ({a.Money(d.Contribution)} + {a.Money(d.Fee)} fee)" : "")),
            new("Played", r.Start.ToString("HH:mm", CultureInfo.CurrentCulture), $"{Day(r.Start)} · {(r.MinutesKnown ? Minutes(r.Minutes) : "length not known")} · {Plural(r.TablesAtStart, "table", "tables")} running"),
        };
        if (hands != null && hands.Players.TryGetValue(hands.Hero, out var me))
            tiles.Add(new MoneyStat("Hands", hands.Hands.ToString(CultureInfo.CurrentCulture), $"VPIP {Pct(me.VpipRate)} · PFR {Pct(me.PfrRate)} · level {hands.MaxLevel} reached · {Plural(hands.AllIns.Count, "all-in", "all-ins")}"));
        return new SpinGameDetail
        {
            Title = $"Tournament #{r.Game.TournamentId}",
            Subtitle = $"{(r.Site.Length > 0 ? r.Site + " · " : "")}{d.Game}{(d.Complete ? "" : " · saved before the end: the others' places aren't all known")}",
            Tiles = tiles,
            SessionId = r.SessionId,
            Players = new StatTable
            {
                Title = "Players",
                Columns = [new StatColumn("Player"), new StatColumn("Country", Left: true), new StatColumn("Place"), new StatColumn("Prize"), new StatColumn("VPIP"), new StatColumn("Hands")],
                Rows = players.Select(p =>
                {
                    PlayerCounts? c = null;
                    hands?.Players.TryGetValue(p.Name, out c);
                    return new StatRow(
                    [
                        new StatCell(p.IsHero ? $"{p.Name} (you)" : p.Name), new StatCell(p.Country.Length > 0 ? $"{Countries.Code(p.Country)}  {p.Country}" : "—", 2),
                        new StatCell(p.Place > 0 ? Spins.Place(p.Place) : "still playing", p.Place == 1 ? 1 : 0, Sort: p.Place == 0 ? 9 : p.Place),
                        new StatCell(p.Prize > 0 ? a.Money(p.Prize) : "—", Sort: (double)p.Prize),
                        new StatCell(c is { Hands: > 0 } ? Pct(c.VpipRate) : "—", 2), new StatCell(c?.Hands.ToString(CultureInfo.CurrentCulture) ?? "—", 2)
                    ], p.IsHero ? null : p.Name);
                }).ToList()
            },
            AllIns = new StatTable
            {
                Title = "All-ins in this game",
                Columns = [new StatColumn("Hand"), new StatColumn("You"), new StatColumn("Against", Left: true), new StatColumn("Equity"), new StatColumn("Result"), new StatColumn("Luck")],
                Rows = (hands?.AllIns ?? []).Select(x => new StatRow(
                [
                    new StatCell($"#{x.HandId}", 2), new StatCell(x.Cards), new StatCell(x.Against, 2), new StatCell(Pct(x.Equity)),
                    new StatCell(x.Won ? "won" : x.Net == 0 ? "split" : "lost", x.Won ? 1 : -1),
                    new StatCell((x.Luck > 0 ? "+" : "") + x.Luck.ToString("#,0", CultureInfo.CurrentCulture), Math.Sign(x.Luck))
                ])).ToList()
            }
        };
    }
}
