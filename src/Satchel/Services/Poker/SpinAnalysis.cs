using System.Globalization;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services.Poker;

/// <summary>
/// Which Spin &amp; Go games the statistics cover: a stretch of time, one buy-in, one site, one bankroll (1.4.9). The amounts are in
/// <see cref="Currency"/> when it's given (a bankroll's own), else in the one Spin &amp; Go shows.
/// </summary>
public sealed record SpinFilter(DateTime? From = null, DateTime? To = null, decimal? Level = null, string? Site = null, int? Bankroll = null, string? Currency = null);

/// <summary>
/// One Spin &amp; Go game, ready for the statistics: its amounts in the Spin &amp; Go currency, the buy-in as people say it,
/// when it started and ended on your clock, how many tables were running then, where it sat in its session, the results
/// just before it, the opponents and its hands.
/// </summary>
public sealed class SpinRow
{
    public required PokerGame Game { get; init; }
    public decimal BuyIn { get; init; }
    public decimal Prize { get; init; }
    public decimal Profit => Prize - BuyIn;
    /// <summary>The buy-in as people say it: 1 for "$0.92/$0.08".</summary>
    public decimal Level { get; init; }
    public double Multiplier { get; init; }
    public int Place { get; init; }
    public int Players { get; init; }
    public DateTime Start { get; init; }
    public DateTime End { get; init; }
    public double Minutes { get; init; }
    /// <summary>The length is known (from the summary or the hands), not guessed.</summary>
    public bool MinutesKnown { get; init; }
    public string Site { get; init; } = "";
    /// <summary>The prize pool a game draws on average, as a multiple of the buy-in (3 × $0.92 ÷ $1 = 2.76).</summary>
    public double ExpectedMultiplier { get; init; }
    /// <summary>The share of the prize money each place gets over all pools (index 0 = 1st): [1, 0, 0] when only winners are paid.</summary>
    public double[] PlaceShares { get; init; } = [1];
    public IReadOnlyList<PokerGamePlayer> Opponents { get; init; } = [];
    public HandSetInfo? Hands { get; set; }

    // worked out from the other games
    /// <summary>Games running when this one started, this one included (tables at once).</summary>
    public int TablesAtStart { get; set; } = 1;
    public int SessionId { get; init; }
    /// <summary>The bankroll it was played from (its session's; 0 = none).</summary>
    public int BankrollId { get; init; }
    /// <summary>1 = the session's first game.</summary>
    public int Index { get; set; }
    public double MinutesIntoSession { get; set; }
    /// <summary>Minutes between the end of the previous game and this one's start (0 when another table was still running; null for a session's first game).</summary>
    public double? BreakBefore { get; set; }
    /// <summary>The results just before this game started: wins in a row (above 0) or games without a win (below 0); 0 = nothing before.</summary>
    public int RunBefore { get; set; }
    /// <summary>The last game that ended before this one started (null = none within the hour).</summary>
    public SpinRow? Previous { get; set; }

    public bool IsWin => Place == 1;
    public bool InMoney => Prize > 0;
    /// <summary>
    /// What the game paid with the multiplier luck taken out: the average pool, shared out the way the site's pools are
    /// (a win gets it all when only winners are paid; a paid 2nd place in a big pool is mostly luck).
    /// </summary>
    public decimal LuckFreePrize => Place >= 1 && Place <= PlaceShares.Length ? Math.Round(BuyIn * (decimal)(ExpectedMultiplier * PlaceShares[Place - 1]), 4) : 0;
    public decimal LuckFreeProfit => LuckFreePrize - BuyIn;
    public int Hour => Start.Hour;
    /// <summary>Monday = 0 … Sunday = 6.</summary>
    public int Weekday => ((int)Start.DayOfWeek + 6) % 7;
}

/// <summary>A group of games (a buy-in, an hour, a country…) and how they went.</summary>
public sealed class SpinGroup
{
    public string Name { get; init; } = "";
    /// <summary>Where the group goes in its list.</summary>
    public double Order { get; init; }
    public IReadOnlyList<SpinRow> Rows { get; init; } = [];
    public int Games => Rows.Count;
    public int Wins { get; private init; }
    public int Seconds { get; private init; }
    public int Thirds { get; private init; }
    public int Cashes { get; private init; }
    public decimal BuyIns { get; private init; }
    public decimal Prizes { get; private init; }
    public decimal Net => Prizes - BuyIns;
    public decimal LuckFreeNet { get; private init; }
    public double? Roi => BuyIns > 0 ? (double)(Net / BuyIns) : null;
    public double? LuckFreeRoi => BuyIns > 0 ? (double)(LuckFreeNet / BuyIns) : null;
    public double? WinRate => Games > 0 ? (double)Wins / Games : null;
    /// <summary>How often you reached heads-up (finished 1st or 2nd of three).</summary>
    public double? HeadsUpReached => Games > 0 ? (double)(Wins + Seconds) / Games : null;
    /// <summary>How often you won once it was heads-up.</summary>
    public double? HeadsUpWon => Wins + Seconds > 0 ? (double)Wins / (Wins + Seconds) : null;
    public double? AverageMultiplier { get; private init; }
    /// <summary>The average pool of the games won.</summary>
    public double? AverageWonMultiplier { get; private init; }
    public double? ExpectedMultiplier { get; private init; }
    /// <summary>
    /// The share of games to win to break even at the site's average pool (1 ÷ 2.76 = 36.2% at $1) — a little less when
    /// big pools also pay 2nd and 3rd.
    /// </summary>
    public double? BreakEven { get; private init; }
    /// <summary>Prizes for places after the first (shared big pools).</summary>
    public decimal SharedPrizes { get; private init; }
    /// <summary>A 95% range for your true win rate (Wilson): the fewer games, the wider.</summary>
    public (double Low, double High)? WinRange { get; private init; }
    public double? AveragePlace { get; private init; }
    public double KnownMinutes { get; private init; }
    public double? AverageMinutes { get; private init; }
    public double? AverageWinMinutes { get; private init; }
    public double? AverageLossMinutes { get; private init; }
    public decimal? AverageBuyIn => Games > 0 ? BuyIns / Games : null;
    /// <summary>Net in buy-ins (net ÷ the average buy-in).</summary>
    public double? NetBuyIns => AverageBuyIn is > 0 and { } b ? (double)(Net / b) : null;
    public double BiggestMultiplier { get; private init; }
    public decimal BiggestPrize { get; private init; }
    /// <summary>The spread of a game's result (standard deviation), in the Spin &amp; Go currency.</summary>
    public double StdDev { get; private init; }
    public int Hands { get; private init; }
    public double? AverageTables { get; private init; }
    public DateTime? First => Rows.Count > 0 ? Rows[0].Start : null;
    public DateTime? Last => Rows.Count > 0 ? Rows[^1].Start : null;

    /// <summary>How far your win rate is above (or below) break-even, in standard errors (z): 2 or more is clear.</summary>
    public double? Edge => WinRate is { } p && BreakEven is { } be && Games > 0 ? (p - be) / Math.Sqrt(be * (1 - be) / Games) : null;

    public static SpinGroup Of(string name, IEnumerable<SpinRow> rows, double order = 0)
    {
        var list = rows.OrderBy(r => r.Start).ThenBy(r => r.Game.Id).ToList();
        int n = list.Count, wins = list.Count(r => r.IsWin);
        var withPool = list.Where(r => r.Multiplier > 0).ToList();
        var known = list.Where(r => r.MinutesKnown).ToList();
        double mean = n > 0 ? (double)list.Average(r => r.Profit) : 0;
        double variance = n > 1 ? list.Sum(r => Math.Pow((double)r.Profit - mean, 2)) / (n - 1) : 0;
        double? expected = list.Where(r => r.ExpectedMultiplier > 0).Select(r => r.ExpectedMultiplier).DefaultIfEmpty().Average() is > 0 and var em ? em : null;
        // win often enough that wins (and what shared pools pay your other places) bring the buy-ins back
        double? breakEven = null;
        var shares = list.Count > 0 ? list[0].PlaceShares : [1];
        if (expected is { } m && shares.Length > 0 && shares[0] > 0)
        {
            double others = 0;
            for (int k = 2; k <= shares.Length; k++) others += shares[k - 1] * (n > 0 ? (double)list.Count(r => r.Place == k) / n : 0);
            breakEven = Math.Clamp((1 - m * others) / (m * shares[0]), 0, 1);
        }
        return new SpinGroup
        {
            Name = name,
            Order = order,
            Rows = list,
            Wins = wins,
            Seconds = list.Count(r => r.Place == 2),
            Thirds = list.Count(r => r.Place == 3),
            Cashes = list.Count(r => r.InMoney),
            BuyIns = list.Sum(r => r.BuyIn),
            Prizes = list.Sum(r => r.Prize),
            LuckFreeNet = Math.Round(list.Sum(r => r.LuckFreeProfit), 2),
            AverageMultiplier = withPool.Count > 0 ? withPool.Average(r => r.Multiplier) : null,
            AverageWonMultiplier = withPool.Any(r => r.IsWin) ? withPool.Where(r => r.IsWin).Average(r => r.Multiplier) : null,
            ExpectedMultiplier = expected,
            BreakEven = breakEven,
            SharedPrizes = list.Where(r => r.Place > 1).Sum(r => r.Prize),
            WinRange = n > 0 ? Wilson(wins, n) : null,
            AveragePlace = list.Any(r => r.Place > 0) ? list.Where(r => r.Place > 0).Average(r => r.Place) : null,
            KnownMinutes = known.Sum(r => r.Minutes),
            AverageMinutes = known.Count > 0 ? known.Average(r => r.Minutes) : null,
            AverageWinMinutes = known.Any(r => r.IsWin) ? known.Where(r => r.IsWin).Average(r => r.Minutes) : null,
            AverageLossMinutes = known.Any(r => !r.IsWin) ? known.Where(r => !r.IsWin).Average(r => r.Minutes) : null,
            BiggestMultiplier = n > 0 ? list.Max(r => r.Multiplier) : 0,
            BiggestPrize = n > 0 ? list.Max(r => r.Prize) : 0,
            StdDev = Math.Sqrt(variance),
            Hands = list.Sum(r => r.Game.Hands),
            AverageTables = n > 0 ? list.Average(r => r.TablesAtStart) : null
        };
    }

    /// <summary>The 95% Wilson interval for <paramref name="k"/> successes in <paramref name="n"/> tries.</summary>
    public static (double Low, double High) Wilson(int k, int n)
    {
        if (n <= 0) return (0, 1);
        const double z = 1.96;
        double p = (double)k / n, z2 = z * z;
        double centre = (p + z2 / (2 * n)) / (1 + z2 / n);
        double half = z * Math.Sqrt(p * (1 - p) / n + z2 / (4.0 * n * n)) / (1 + z2 / n);
        return (Math.Max(0, centre - half), Math.Min(1, centre + half));
    }
}

/// <summary>Something the numbers say about when or how you do better or worse, with how sure it is.</summary>
public sealed record SpinInsight(string Area, string Title, string Text, int Tone, double Z, int Games)
{
    /// <summary>"strong", "clear" or "a hint" (|z| 2.58 / 1.96 / 1.64).</summary>
    public string Strength => Math.Abs(Z) >= 2.58 ? "strong" : Math.Abs(Z) >= 1.96 ? "clear" : "a hint";
}

/// <summary>A cell of the day × hour grid.</summary>
public sealed record SpinHeatCell(int Row, int Column, int Games, int Wins, decimal Net, double? Value, string Tip);

/// <summary>
/// Spin &amp; Go statistics from the games themselves: the totals, every buy-in, the prize pools and places; when you play
/// best (hour, day, part of the day, time into a session, game number, tables at once, after wins and losses, breaks);
/// the days, weeks and months; and plain-language findings with how sure they are.
/// </summary>
public sealed class SpinAnalysis
{
    public const double DefaultFee = 0.07;

    private SpinAnalysis() { }

    public string Currency { get; private init; } = "USD";
    /// <summary>The games in the filter, oldest first.</summary>
    public IReadOnlyList<SpinRow> Rows { get; private init; } = [];
    /// <summary>Every Spin &amp; Go game (the filter left out), for "your buy-ins" and "your sites".</summary>
    public IReadOnlyList<SpinRow> Everything { get; private init; } = [];
    /// <summary>The share of the prize money each place gets over all pools (index 0 = 1st).</summary>
    public double[] PlaceShares { get; init; } = [1];
    public SpinGroup All { get; private init; } = SpinGroup.Of("All", []);
    public IReadOnlyList<string> HeroNames { get; private init; } = [];

    public static string LevelText(decimal level, string currency)
    {
        var symbol = Amounts.Symbol(currency);
        var number = level.ToString(level == Math.Round(level) ? "0" : "0.00", CultureInfo.CurrentCulture);
        return currency.ToUpperInvariant() is "USD" or "GBP" or "CAD" ? symbol + number : number + " " + symbol;
    }

    public string Level(decimal level) => LevelText(level, Currency);

    /// <summary>The same analysis for some of its games (one buy-in, one opponent's games).</summary>
    public static SpinAnalysis Narrow(SpinAnalysis a, IReadOnlyList<SpinRow> rows) => new()
    {
        Currency = a.Currency,
        Rows = rows.OrderBy(r => r.Start).ToList(),
        Everything = a.Everything,
        PlaceShares = a.PlaceShares,
        All = SpinGroup.Of("All games", rows),
        HeroNames = a.HeroNames
    };

    // ----- building -----

    public static SpinAnalysis Build(GambleData data, SpinFilter filter)
    {
        var spins = data.SpinGames(null, null).ToList();
        var currency = filter.Currency is { Length: > 0 } fc ? fc.ToUpperInvariant() : data.SpinCurrency;
        var hands = data.HandSets.GroupBy(h => SpinImportService.Key(h.Site, h.TournamentId)).ToDictionary(g => g.Key, g => g.First());
        var heroes = data.Settings.SpinHeroNames.ToHashSet(StringComparer.Ordinal);
        var rows = new List<SpinRow>(spins.Count);
        var shares = SpinPayouts.Shares(spins);
        foreach (var g in spins)
        {
            var session = data.SessionOf(g);
            var site = g.Site.Length > 0 ? g.Site : session?.Venue.Trim() ?? "";
            var d = g.Details;
            var buyIn = data.InCurrency(g, g.BuyIn, currency);
            double expected = d.Contribution > 0 && g.BuyIn > 0
                ? (double)(Math.Max(2, g.Players) * d.Contribution / g.BuyIn)
                : Math.Max(2, g.Players) * (1 - (data.Settings.PayTableFor(site)?.FeePercent is > 0 and < 50 and var fee ? fee / 100 : DefaultFee));
            bool known = g.Minutes > 0 && (g.IsImported || d.Finished != null);
            var start = g.PlayedAt;
            // Games typed in by hand are logged when they end: the start is about a game's length earlier.
            if (!g.IsImported && g.Minutes <= 0) start = g.PlayedAt.AddMinutes(-4);
            var end = g.IsImported ? SpinImportService.End(g) : (g.Minutes > 0 ? start.AddMinutes(g.Minutes) : g.PlayedAt);
            var row = new SpinRow
            {
                Game = g,
                BuyIn = buyIn,
                Prize = data.InCurrency(g, g.Prize, currency),
                Level = Spins.RoundBuyIn(buyIn),
                Multiplier = g.Multiplier,
                Place = g.Position,
                Players = g.Players,
                Start = start,
                End = end < start ? start : end,
                Minutes = known ? g.Minutes : Math.Max(0, (end - start).TotalMinutes),
                MinutesKnown = known,
                Site = site,
                ExpectedMultiplier = expected,
                PlaceShares = shares,
                SessionId = g.SessionId,
                BankrollId = session?.BankrollId ?? 0,
                Opponents = d.Players.Where(p => !p.IsHero && !heroes.Contains(p.Name)).ToList(),
                Hands = g.TournamentId.Length > 0 && hands.TryGetValue(SpinImportService.Key(site, g.TournamentId), out var hs) ? hs : null
            };
            rows.Add(row);
        }
        rows = rows.OrderBy(r => r.Start).ThenBy(r => r.Game.Id).ToList();
        Link(rows);
        var picked = rows.Where(r => (filter.From == null || r.Start >= filter.From) && (filter.To == null || r.Start < filter.To)
                                     && (filter.Level == null || r.Level == filter.Level)
                                     && (string.IsNullOrEmpty(filter.Site) || string.Equals(r.Site, filter.Site, StringComparison.OrdinalIgnoreCase))
                                     && (filter.Bankroll is not int bk || r.BankrollId == bk)).ToList();
        // "Everything" (for the buy-ins and sites there are) stays inside the bankroll looked at.
        var everything = filter.Bankroll is int only ? rows.Where(r => r.BankrollId == only).ToList() : rows;
        return new SpinAnalysis
        {
            Currency = currency,
            Rows = picked,
            Everything = everything,
            PlaceShares = shares,
            All = SpinGroup.Of("All games", picked),
            HeroNames = heroes.Concat(data.HandSets.Select(h => h.Hero)).Where(h => h.Length > 0).Distinct().ToList()
        };
    }

    /// <summary>Tables at once, each game's place in its session, the breaks, and the results just before each game.</summary>
    private static void Link(List<SpinRow> rows)
    {
        // tables at once: games still running when this one started
        var running = new PriorityQueue<DateTime, DateTime>();
        foreach (var r in rows)
        {
            while (running.Count > 0 && running.Peek() <= r.Start) running.Dequeue();
            r.TablesAtStart = running.Count + 1;
            running.Enqueue(r.End, r.End);
        }
        // the session: number, minutes in, the break before
        foreach (var session in rows.GroupBy(r => r.SessionId))
        {
            var list = session.OrderBy(r => r.Start).ToList();
            var first = list[0].Start;
            DateTime? lastEnd = null;
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                r.Index = i + 1;
                r.MinutesIntoSession = (r.Start - first).TotalMinutes;
                r.BreakBefore = lastEnd is { } le ? Math.Max(0, (r.Start - le).TotalMinutes) : null;
                if (lastEnd == null || r.End > lastEnd) lastEnd = r.End;
            }
        }
        // results that ended before each start (across tables), reset after an hour without games
        var ended = rows.OrderBy(r => r.End).ToList();
        int k = 0, run = 0;
        SpinRow? last = null;
        foreach (var r in rows)
        {
            while (k < ended.Count && ended[k].End <= r.Start)
            {
                var e = ended[k++];
                if (last != null && (e.Start - last.End).TotalMinutes > 60) run = 0;
                run = e.IsWin ? (run > 0 ? run + 1 : 1) : (run < 0 ? run - 1 : -1);
                last = e;
            }
            if (last != null && (r.Start - last.End).TotalMinutes <= 60)
            {
                r.RunBefore = run;
                r.Previous = last;
            }
        }
    }

    // ----- breakdowns -----

    public IReadOnlyList<SpinGroup> Group(Func<SpinRow, string?> key, Func<SpinGroup, double>? order = null)
    {
        var groups = Rows.Select(r => (Key: key(r), Row: r)).Where(x => x.Key != null).GroupBy(x => x.Key!)
            .Select(g => SpinGroup.Of(g.Key, g.Select(x => x.Row))).ToList();
        return order == null ? groups.OrderByDescending(g => g.Games).ThenBy(g => g.Name).ToList() : groups.OrderBy(order).ToList();
    }

    public IReadOnlyList<SpinGroup> Group(Func<SpinRow, (string Name, double Order)?> key)
    {
        return Rows.Select(r => (Key: key(r), Row: r)).Where(x => x.Key != null).GroupBy(x => x.Key!.Value.Name)
            .Select(g => SpinGroup.Of(g.Key, g.Select(x => x.Row), g.First().Key!.Value.Order)).OrderBy(g => g.Order).ToList();
    }

    public IReadOnlyList<SpinGroup> ByLevel() => Group(r => ((string Name, double Order)?)(Level(r.Level), (double)r.Level));

    public IReadOnlyList<SpinGroup> ByMultiplier() => Group(r => ((string, double)?)(r.Multiplier > 0 ? Spins.Multiplier(r.Multiplier) : "Not set", r.Multiplier > 0 ? r.Multiplier : 1e9));

    public IReadOnlyList<SpinGroup> ByPlace() => Group(r => ((string, double)?)(r.Place > 0 ? Spins.Place(r.Place) : "Not known", r.Place > 0 ? r.Place : 99));

    public IReadOnlyList<SpinGroup> BySite() => Group(r => ((string, double)?)(r.Site.Length > 0 ? r.Site : "Not set", 0));

    public IReadOnlyList<SpinGroup> ByHour() => Group(r => ((string, double)?)($"{r.Hour:00}:00", r.Hour));

    /// <summary>Three-hour windows (enough games in each to compare).</summary>
    public IReadOnlyList<SpinGroup> ByHourWindow() => Group(r => ((string, double)?)(HourWindow(r.Hour), r.Hour / 3));

    public static string HourWindow(int hour)
    {
        int from = hour / 3 * 3;
        return $"{from:00}–{from + 3:00} h";
    }

    public IReadOnlyList<SpinGroup> ByWeekday() => Group(r => ((string, double)?)(WeekdayName(r.Weekday), r.Weekday));

    public static string WeekdayName(int mondayFirst) => CultureInfo.CurrentCulture.DateTimeFormat.GetDayName((DayOfWeek)((mondayFirst + 1) % 7));

    public static string WeekdayShort(int mondayFirst) => CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)((mondayFirst + 1) % 7));

    public IReadOnlyList<SpinGroup> ByPartOfDay() => Group(r => ((string, double)?)PartOfDay(r.Hour));

    public static (string, double) PartOfDay(int hour) => hour switch
    {
        < 6 => ("Night (0–6 h)", 0),
        < 12 => ("Morning (6–12 h)", 1),
        < 18 => ("Afternoon (12–18 h)", 2),
        _ => ("Evening (18–24 h)", 3)
    };

    public IReadOnlyList<SpinGroup> ByWeekend() => Group(r => ((string, double)?)(r.Weekday >= 5 ? ("Weekend", 1) : ("Monday to Friday", 0)));

    public IReadOnlyList<SpinGroup> ByDay() => Group(r => ((string, double)?)(r.Start.Date.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture), r.Start.Date.Ticks)).Reverse().ToList();

    public IReadOnlyList<SpinGroup> ByWeek() => Group(r =>
    {
        var monday = Format.StartOfWeek(r.Start.Date);
        return ((string, double)?)($"Week of {monday.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}", monday.Ticks);
    }).Reverse().ToList();

    public IReadOnlyList<SpinGroup> ByMonth() => Group(r => ((string, double)?)(new DateTime(r.Start.Year, r.Start.Month, 1).ToString("MMMM yyyy", CultureInfo.CurrentCulture), r.Start.Year * 12 + r.Start.Month)).Reverse().ToList();

    public IReadOnlyList<SpinGroup> BySessionTime() => Group(r => ((string, double)?)(r.MinutesIntoSession switch
    {
        < 30 => ("First 30 minutes", 0),
        < 60 => ("30–60 minutes in", 1),
        < 120 => ("1–2 hours in", 2),
        < 180 => ("2–3 hours in", 3),
        _ => ("After 3 hours", 4)
    }));

    public IReadOnlyList<SpinGroup> ByGameNumber() => Group(r => ((string, double)?)(r.Index switch
    {
        <= 5 => ("Games 1–5", 0),
        <= 10 => ("Games 6–10", 1),
        <= 20 => ("Games 11–20", 2),
        <= 40 => ("Games 21–40", 3),
        <= 80 => ("Games 41–80", 4),
        _ => ("Game 81 on", 5)
    }));

    public IReadOnlyList<SpinGroup> ByTables() => Group(r => ((string, double)?)(r.TablesAtStart switch
    {
        1 => ("1 table", 1),
        2 => ("2 tables", 2),
        3 => ("3 tables", 3),
        4 => ("4 tables", 4),
        <= 6 => ("5–6 tables", 5),
        <= 9 => ("7–9 tables", 7),
        _ => ("10 or more", 10)
    }));

    /// <summary>The game after a win, after one loss, two, three or more (does a bad run change how you play?).</summary>
    public IReadOnlyList<SpinGroup> ByRunBefore() => Group(r => ((string, double)?)(r.RunBefore switch
    {
        0 => ("First game (nothing just before)", 0),
        >= 3 => ("After 3+ wins in a row", 1),
        2 => ("After 2 wins in a row", 2),
        1 => ("After a win", 3),
        -1 => ("After a game without a win", 4),
        -2 => ("After 2 without a win", 5),
        -3 or -4 => ("After 3–4 without a win", 6),
        _ => ("After 5+ without a win", 7)
    }));

    /// <summary>The game after a big pool: won (a big result) or lost (a missed chance).</summary>
    public IReadOnlyList<SpinGroup> ByPreviousPool() => Group(r => r.Previous is not { } p ? null : ((string, double)?)(p.Multiplier >= 5
        ? (p.IsWin ? ("After winning a 5×+ pool", 0) : ("After losing a 5×+ pool", 1))
        : (p.IsWin ? ("After winning a small pool", 2) : ("After losing a small pool", 3))));

    public IReadOnlyList<SpinGroup> ByBreak() => Group(r => ((string, double)?)(r.BreakBefore switch
    {
        null => ("A session's first game", 0),
        0 => ("Another table still running", 1),
        < 1 => ("Straight after (under a minute)", 2),
        < 5 => ("1–5 minutes after", 3),
        < 15 => ("5–15 minutes after", 4),
        _ => ("15+ minutes after", 5)
    }));

    public IReadOnlyList<SpinGroup> ByLength() => Group(r => !r.MinutesKnown ? null : ((string, double)?)(r.Minutes switch
    {
        < 2 => ("Under 2 minutes", 0),
        < 4 => ("2–4 minutes", 1),
        < 6 => ("4–6 minutes", 2),
        < 10 => ("6–10 minutes", 3),
        _ => ("10 minutes or more", 4)
    }));

    /// <summary>Sessions by length and by the number of games in them: are long sessions worth it?</summary>
    public IReadOnlyList<SpinGroup> BySessionLength()
    {
        var lengths = Everything.GroupBy(r => r.SessionId).ToDictionary(g => g.Key, g => (g.Max(x => x.End) - g.Min(x => x.Start)).TotalMinutes);
        return Group(r => ((string, double)?)(lengths.GetValueOrDefault(r.SessionId) switch
        {
            < 30 => ("Sessions under 30 minutes", 0),
            < 60 => ("30–60 minutes", 1),
            < 120 => ("1–2 hours", 2),
            < 240 => ("2–4 hours", 3),
            _ => ("4 hours or more", 4)
        }));
    }

    /// <summary>Games grouped by how many you played that day: does a long day cost you?</summary>
    public IReadOnlyList<SpinGroup> ByDayVolume()
    {
        var perDay = Everything.GroupBy(r => r.Start.Date).ToDictionary(g => g.Key, g => g.Count());
        return Group(r => ((string, double)?)(perDay.GetValueOrDefault(r.Start.Date) switch
        {
            <= 10 => ("Days of 1–10 games", 0),
            <= 25 => ("Days of 11–25 games", 1),
            <= 50 => ("Days of 26–50 games", 2),
            <= 100 => ("Days of 51–100 games", 3),
            _ => ("Days of over 100 games", 4)
        }));
    }

    /// <summary>The game's number in its day, across sessions (the first games of a day against the later ones).</summary>
    public IReadOnlyList<SpinGroup> ByGameOfDay()
    {
        var index = new Dictionary<SpinRow, int>(ReferenceEqualityComparer.Instance);
        foreach (var day in Everything.GroupBy(r => r.Start.Date))
        {
            int i = 0;
            foreach (var r in day.OrderBy(r => r.Start)) index[r] = ++i;
        }
        return Group(r => ((string, double)?)(index.GetValueOrDefault(r) switch
        {
            <= 10 => ("The day's games 1–10", 0),
            <= 25 => ("The day's games 11–25", 1),
            <= 50 => ("The day's games 26–50", 2),
            _ => ("The day's game 51 on", 3)
        }));
    }

    /// <summary>Weekday (rows, Monday first) × hour (columns): games, how often you won, and the net.</summary>
    public SpinHeatCell[,] Heat()
    {
        var cells = new SpinHeatCell[7, 24];
        var be = All.BreakEven ?? 1 / 2.76;
        var games = new int[7, 24];
        var won = new int[7, 24];
        var nets = new decimal[7, 24];
        foreach (var r in Rows)
        {
            games[r.Weekday, r.Hour]++;
            if (r.IsWin) won[r.Weekday, r.Hour]++;
            nets[r.Weekday, r.Hour] += r.Profit;
        }
        for (int d = 0; d < 7; d++)
            for (int h = 0; h < 24; h++)
            {
                int n = games[d, h], wins = won[d, h];
                double? value = n > 0 ? (double)wins / n - be : null;
                var tip = n == 0 ? $"{WeekdayName(d)} {h:00}:00 — no games"
                    : $"{WeekdayName(d)} {h:00}:00 — {n} game{(n == 1 ? "" : "s")}, won {wins} ({(double)wins / n:P0}) · {Signed(nets[d, h])}";
                cells[d, h] = new SpinHeatCell(d, h, n, wins, nets[d, h], value, tip);
            }
        return cells;
    }

    public string Signed(decimal v) => v == 0 ? Amounts.Exact(0, Currency) : Amounts.Signed(v, Currency);
    public string Money(decimal v) => Amounts.Exact(v, Currency);

    // ----- findings -----

    /// <summary>
    /// Plain-language findings about when and how you do better or worse: each group of games against all the others,
    /// with a two-proportion test on how often you won (the pool you draw is luck; how often you win is mostly you).
    /// Only groups with enough games on both sides, strongest first.
    /// </summary>
    public IReadOnlyList<SpinInsight> Insights(int minGames = 20)
    {
        var list = new List<SpinInsight>();
        void From(string area, IReadOnlyList<SpinGroup> groups, Func<SpinGroup, string> describe)
        {
            foreach (var g in groups)
            {
                int n1 = g.Games, w1 = g.Wins, n2 = All.Games - n1, w2 = All.Wins - w1;
                if (n1 < minGames || n2 < minGames) continue;
                double p1 = (double)w1 / n1, p2 = (double)w2 / n2, p = (double)(w1 + w2) / (n1 + n2);
                double se = Math.Sqrt(p * (1 - p) * (1.0 / n1 + 1.0 / n2));
                if (se <= 0) continue;
                double z = (p1 - p2) / se;
                if (Math.Abs(z) < 1.64) continue;
                var em = All.ExpectedMultiplier ?? 2.76;
                var roiGap = (p1 - p2) * em; // the return gap that follows from the win-rate gap at the average pool
                var text = $"{describe(g)}: you won {p1:P0} of {n1} games, against {p2:P0} the rest of the time — worth about "
                           + $"{(roiGap >= 0 ? "+" : "−")}{Math.Abs(roiGap):P0} ROI at the average pool.";
                list.Add(new SpinInsight(area, g.Name, text, Math.Sign(z), z, n1));
            }
        }
        From("Time of day", ByHourWindow(), g => g.Name);
        From("Time of day", ByPartOfDay(), g => g.Name);
        From("Day of the week", ByWeekday(), g => g.Name + "s");
        From("Day of the week", ByWeekend(), g => g.Name);
        From("In a session", BySessionTime(), g => g.Name);
        From("In a session", ByGameNumber(), g => g.Name + " of a session");
        From("Tables at once", ByTables(), g => "With " + g.Name.ToLowerInvariant() + " running");
        From("After results", ByRunBefore(), g => g.Name);
        From("After results", ByPreviousPool(), g => g.Name);
        From("Breaks", ByBreak(), g => g.Name);
        From("Session length", BySessionLength(), g => g.Name);
        From("The day", ByDayVolume(), g => g.Name);
        From("The day", ByGameOfDay(), g => g.Name);
        return list.GroupBy(i => i.Title).Select(g => g.OrderByDescending(i => Math.Abs(i.Z)).First())
            .OrderByDescending(i => Math.Abs(i.Z)).Take(14).ToList();
    }

    /// <summary>How many games you'd need for your win rate to be known within ± <paramref name="margin"/> (95%).</summary>
    public static int GamesFor(double winRate, double margin) => winRate is <= 0 or >= 1 || margin <= 0 ? 0 : (int)Math.Ceiling(1.96 * 1.96 * winRate * (1 - winRate) / (margin * margin));

    // ----- streaks and swings -----

    public (int BestRun, int WorstRun, int Current, decimal Peak, decimal Drawdown, int DrawdownGames, decimal Upswing) Swings()
    {
        int best = 0, worst = 0, run = 0;
        decimal total = 0, peak = 0, trough = 0, maxDown = 0, maxUp = 0;
        int downStart = 0, downGames = 0, i = 0, peakAt = 0;
        foreach (var r in Rows.OrderBy(r => r.End))
        {
            i++;
            run = r.IsWin ? (run > 0 ? run + 1 : 1) : (run < 0 ? run - 1 : -1);
            best = Math.Max(best, run);
            worst = Math.Max(worst, -run);
            total += r.Profit;
            if (total > peak) { peak = total; peakAt = i; }
            if (peak - total > maxDown) { maxDown = peak - total; downStart = peakAt; downGames = i - peakAt; }
            if (total < trough) trough = total;
            if (total - trough > maxUp) maxUp = total - trough;
        }
        _ = downStart;
        return (best, worst, run, peak, maxDown, downGames, maxUp);
    }
}
