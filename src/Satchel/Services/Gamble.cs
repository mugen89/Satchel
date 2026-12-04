using System.Globalization;
using System.Text.Json;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>Your own rules for the Gamble tab (kept encrypted in the database).</summary>
public sealed class GambleSettings
{
    /// <summary>The most you're willing to lose in a month (all three kinds together). Null = no limit.</summary>
    public decimal? MonthlyLossLimit { get; set; }
    /// <summary>A reminder every so many minutes while a session runs (0 = off).</summary>
    public int RealityCheckMinutes { get; set; } = 60;
    /// <summary>A break you chose: the tab stays closed until then.</summary>
    public DateTime? BreakUntil { get; set; }
    public DateTime? BreakSince { get; set; }
    /// <summary>A unit for sports stakes (optional): stakes are also shown in units.</summary>
    public decimal? SportsUnit { get; set; }

    // ----- Spin & Go (1.4.5) -----
    /// <summary>Each site's fee and how it shares the big prize pools ("from 10×: 80 / 20 / 0").</summary>
    public List<SpinPayTable> SpinPayTables { get; set; } = [];
    /// <summary>Games you aim to play a day / a week (null = no goal).</summary>
    public int? SpinGamesPerDay { get; set; }
    public int? SpinGamesPerWeek { get; set; }
    /// <summary>A session down this much gets a "time to stop?" (null = none).</summary>
    public decimal? SpinStopLoss { get; set; }
    /// <summary>A short-break reminder every so many games in a session (null = none).</summary>
    public int? SpinBreakEvery { get; set; }

    // ----- Spin & Go files (1.4.7) -----
    /// <summary>Your screen names (found in the files you bring in): left out of the opponents.</summary>
    public List<string> SpinHeroNames { get; set; } = [];
    /// <summary>Games read from files further apart than this (minutes) start a new session. 0 = 30.</summary>
    public int SpinSessionGap { get; set; }

    // ----- Spin & Go folders (1.4.8) -----
    /// <summary>Where the site saves tournament summaries ("" = not set). Subfolders count.</summary>
    public string SpinSummaryFolder { get; set; } = "";
    /// <summary>Where the site saves hand histories ("" = not set). Subfolders count.</summary>
    public string SpinHandFolder { get; set; } = "";
    /// <summary>Pull in new files each time Spin &amp; Go opens.</summary>
    public bool SpinPullOnOpen { get; set; }
    public DateTime? SpinLastPull { get; set; }

    // ----- bankrolls (1.4.9): the folders above moved into the first bankroll -----
    /// <summary>The first bankrolls were made from the sessions there were (once; later sessions without one join the first bankroll).</summary>
    public bool BankrollsMade { get; set; }
    /// <summary>The hand bucket list (1.4.9): goals of your own, and built-in items taken off the list.</summary>
    public List<Poker.SpinBucketGoal> SpinBucketGoals { get; set; } = [];
    public List<string> SpinBucketHidden { get; set; } = [];

    /// <summary>The folders set for Pull (that exist).</summary>
    public List<string> SpinFolders() => new[] { SpinSummaryFolder, SpinHandFolder }
        .Where(f => f.Trim().Length > 0 && System.IO.Directory.Exists(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The pay table for a site (by name, any case), or the one without a site name, or none.</summary>
    public SpinPayTable? PayTableFor(string? site)
    {
        var name = (site ?? "").Trim();
        return SpinPayTables.FirstOrDefault(t => name.Length > 0 && string.Equals(t.Site.Trim(), name, StringComparison.CurrentCultureIgnoreCase))
               ?? SpinPayTables.FirstOrDefault(t => t.Site.Trim().Length == 0);
    }
}

/// <summary>A site's Spin &amp; Go fee and its shared prize pools.</summary>
public sealed class SpinPayTable
{
    /// <summary>The site (as typed on sessions); empty = every site without its own table.</summary>
    public string Site { get; set; } = "";
    /// <summary>The site's fee in percent of the buy-in (PokerStars' usual is 7). 0 = not set.</summary>
    public double FeePercent { get; set; }
    /// <summary>From which pool up the prize is shared, and how (each row its own pool size up).</summary>
    public List<SpinSplit> Splits { get; set; } = [];

    /// <summary>The split for a prize pool: the row with the biggest "from" at or under it (none = the winner takes it all).</summary>
    public SpinSplit? SplitFor(double multiplier) => Splits.Where(s => s.FromMultiplier > 0 && multiplier >= s.FromMultiplier).OrderByDescending(s => s.FromMultiplier).FirstOrDefault();

    /// <summary>
    /// The share of games you'd have to win to break even with this fee, if the winner always took the pool: 3 buy-ins less
    /// the fee go back to the players on average, so 1 ÷ (3 × (1 − fee)) — 35.8% at 7%.
    /// </summary>
    public double? BreakEven => FeePercent is > 0 and < 50 ? 1 / (3 * (1 - FeePercent / 100)) : null;
}

/// <summary>From this prize pool up, the pool is shared: 1st, 2nd and 3rd get these percentages.</summary>
public sealed class SpinSplit
{
    public double FromMultiplier { get; set; } = 10;
    public double First { get; set; } = 80;
    public double Second { get; set; } = 20;
    public double Third { get; set; }

    public double ShareOf(int position) => position switch { 1 => First, 2 => Second, 3 => Third, _ => 0 } / 100;
    public string Text => $"from {Spins.Multiplier(FromMultiplier)}: {First:0.#} / {Second:0.#} / {Third:0.#}";
}

/// <summary>A point on a profit chart.</summary>
public sealed record ProfitPoint(DateTime Date, double Value, double? Expected, string Label);

/// <summary>One tournament's hands as Gamble loads them: where, when, how many, and what was worked out from them.</summary>
public sealed record HandSetInfo(int Id, string Site, string TournamentId, string Hero, int Hands, DateTime FirstAt, DateTime LastAt, Poker.HandSetSummary Summary)
{
    /// <summary>A game of this tournament is stored (maybe hidden): the hands aren't waiting for their summary.</summary>
    public bool HasGame { get; init; }
}

/// <summary>A row in a breakdown (by game, market, bookmaker…).</summary>
public sealed record GambleGroup(string Name, int Count, decimal Staked, decimal Net, string NetText, string Detail, double Share)
{
    public bool IsUp => Net > 0;
    public bool IsDown => Net < 0;
}

/// <summary>The numbers of one kind (or all) over a period.</summary>
public sealed class GambleStats
{
    public int Count { get; init; }
    public int Settled { get; init; }
    public int Open { get; init; }
    public int Wins { get; init; }
    public int Losses { get; init; }
    public decimal Staked { get; init; }
    public decimal Returned { get; init; }
    public decimal Net { get; init; }
    public decimal OpenStake { get; init; }
    public TimeSpan Time { get; init; }
    /// <summary>Net ÷ money put in.</summary>
    public double? Roi { get; init; }
    public double? WinRate => Settled - Voids > 0 ? (double)Wins / (Settled - Voids) : null;
    public int Voids { get; init; }
    public decimal? Hourly => Time.TotalHours >= 0.25 ? Net / (decimal)Time.TotalHours : null;
    /// <summary>Sports: the average odds taken.</summary>
    public double? AverageOdds { get; init; }
    /// <summary>Sports: how much better your odds were than the closing odds, on average.</summary>
    public double? Clv { get; init; }
    public int ClvCount { get; init; }
    /// <summary>Sports: what your own odds said the bets were worth.</summary>
    public decimal? Expected { get; init; }
    public int ExpectedCount { get; init; }
    /// <summary>Slots: the share of the wagered money that came back.</summary>
    public double? Rtp { get; init; }
    /// <summary>Poker tournaments: in the money.</summary>
    public int Cashes { get; init; }
    public int Tournaments { get; init; }
    public decimal? BbPer100 { get; init; }
    public decimal BiggestWin { get; init; }
    public decimal BiggestLoss { get; init; }
}

/// <summary>Everything in the Gamble tab, loaded once and summed in memory (amounts are encrypted).</summary>
public sealed class GambleData
{
    private readonly ILookup<int, PokerGame> _gamesBySession;
    private readonly Dictionary<int, GambleEntry> _byId;

    public GambleData(List<GambleEntry> all, GambleSettings settings, string currency, List<PokerGame>? games = null,
        Func<string, string, DateTime, decimal?>? rate = null, List<HandSetInfo>? handSets = null)
    {
        All = all.OrderByDescending(e => e.Date).ToList();
        Settings = settings;
        Currency = currency;
        _rate = rate;
        _byId = All.ToDictionary(e => e.Id);
        Games = (games ?? []).Where(g => _byId.ContainsKey(g.SessionId)).OrderBy(g => g.PlayedAt).ThenBy(g => g.Id).ToList();
        _gamesBySession = Games.ToLookup(g => g.SessionId);
        HandSets = handSets ?? [];
        // Spin & Go amounts are shown in the games' own currency (the site's), when they have one.
        SpinCurrency = Games.Where(g => Spins.IsSpin(g.Format) && g.Currency.Length > 0).GroupBy(g => g.Currency.ToUpperInvariant())
            .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? currency;
    }

    private readonly Func<string, string, DateTime, decimal?>? _rate;

    /// <summary>The hands read from hand histories, one entry per tournament (what was worked out from them).</summary>
    public IReadOnlyList<HandSetInfo> HandSets { get; }

    /// <summary>The currency Spin &amp; Go amounts are shown in: the games' own (dollars at PokerStars), else the app's.</summary>
    public string SpinCurrency { get; }

    /// <summary>A game's own currency ("" means the app's).</summary>
    public string CurrencyOf(PokerGame g) => g.Currency.Length > 0 ? g.Currency.ToUpperInvariant() : Currency;

    /// <summary>An amount of a game in <see cref="SpinCurrency"/> (converted with the day's rate when the game is in another one).</summary>
    public decimal InSpin(PokerGame g, decimal amount) => InCurrency(g, amount, SpinCurrency);

    /// <summary>An amount of a game in another currency (with the day's rate; 1:1 while no rate is known).</summary>
    public decimal InCurrency(PokerGame g, decimal amount, string currency) => Convert(amount, CurrencyOf(g), currency, g.PlayedAt);

    public decimal Convert(decimal amount, string from, string to, DateTime day)
    {
        if (amount == 0 || from.Equals(to, StringComparison.OrdinalIgnoreCase)) return amount;
        return _rate?.Invoke(from.ToUpperInvariant(), to.ToUpperInvariant(), day) is { } r ? Math.Round(amount * r, 2) : amount;
    }

    // ----- bankrolls (1.4.9) -----

    /// <summary>The Spin &amp; Go bankrolls, in their order (closed ones too).</summary>
    public IReadOnlyList<SpinBankroll> Bankrolls { get; init; } = [];

    /// <summary>Every deposit, withdrawal, bonus and correction, oldest first.</summary>
    public IReadOnlyList<SpinBankrollMove> Moves { get; init; } = [];

    public SpinBankroll? BankrollById(int id) => id == 0 ? null : Bankrolls.FirstOrDefault(b => b.Id == id);

    /// <summary>The bankroll a game was played from (its session's), 0 = none.</summary>
    public int BankrollOf(PokerGame g) => SessionOf(g)?.BankrollId ?? 0;

    /// <summary>A bankroll's currency: its own, else the app's (as for games without one).</summary>
    public string BankrollCurrency(SpinBankroll b) => b.Currency.Trim().Length > 0 ? b.Currency.Trim().ToUpperInvariant() : Currency;

    public IEnumerable<SpinBankrollMove> MovesOf(int bankrollId) => Moves.Where(m => m.BankrollId == bankrollId);

    /// <summary>The bankrolls still in use (not closed).</summary>
    public IEnumerable<SpinBankroll> OpenBankrolls => Bankrolls.Where(b => !b.IsClosed);

    public decimal SpinBuyIn(PokerGame g) => InSpin(g, g.BuyIn);
    public decimal SpinPrize(PokerGame g) => InSpin(g, g.Prize);
    public decimal SpinProfit(PokerGame g) => SpinPrize(g) - SpinBuyIn(g);

    public string SpinMoney(decimal v) => Amounts.Format(v, SpinCurrency);
    public string SpinExact(decimal v) => Amounts.Exact(v, SpinCurrency);
    public string SpinSigned(decimal v) => v == 0 ? Amounts.Exact(0, SpinCurrency) : Amounts.Signed(v, SpinCurrency);

    public IReadOnlyList<GambleEntry> All { get; }

    /// <summary>Every game played inside a session (Spin &amp; Go), oldest first.</summary>
    public IReadOnlyList<PokerGame> Games { get; }

    public IReadOnlyList<PokerGame> GamesOf(int sessionId) => _gamesBySession[sessionId].ToList();
    public int GameCount(int sessionId) => _gamesBySession[sessionId].Count();
    public GambleEntry? SessionOf(PokerGame game) => _byId.GetValueOrDefault(game.SessionId);

    /// <summary>A Spin &amp; Go session (by its format, or because its games are spins).</summary>
    public bool IsSpinSession(GambleEntry e) => e.Kind == GambleKind.Poker && (Spins.IsSpin(e.Details.Format) || _gamesBySession[e.Id].Any(g => Spins.IsSpin(g.Format)));

    /// <summary>Spin &amp; Go games played in a stretch of time.</summary>
    public IEnumerable<PokerGame> SpinGames(DateTime? from, DateTime? to) =>
        Games.Where(g => Spins.IsSpin(g.Format) && (from == null || g.PlayedAt >= from) && (to == null || g.PlayedAt < to));
    public GambleSettings Settings { get; }
    public string Currency { get; }

    public string Money(decimal v) => Amounts.Format(v, Currency);
    public string Exact(decimal v) => Amounts.Exact(v, Currency);
    public string Signed(decimal v) => v == 0 ? Amounts.Exact(0, Currency) : Amounts.Signed(v, Currency);

    /// <summary>When it counts: the day it was settled, else the day it was placed or played.</summary>
    public static DateTime When(GambleEntry e) => e.SettledAt ?? e.Date;

    public IEnumerable<GambleEntry> Of(GambleKind? kind) => kind == null ? All : All.Where(e => e.Kind == kind);

    public IEnumerable<GambleEntry> Open(GambleKind? kind = null) => Of(kind).Where(e => e.IsOpen);

    public IEnumerable<GambleEntry> SettledIn(GambleKind? kind, DateTime? from, DateTime? to) =>
        Of(kind).Where(e => e.IsSettled && (from == null || When(e) >= from) && (to == null || When(e) < to));

    public static DateTime MonthStart(DateTime d) => new(d.Year, d.Month, 1);

    public decimal NetThisMonth => SettledIn(null, MonthStart(DateTime.Today), null).Sum(e => e.Profit);

    /// <summary>How much of the monthly loss limit is used (0–1+), or null without a limit.</summary>
    public double? LimitUse => Settings.MonthlyLossLimit is > 0 and { } limit ? (double)(Math.Max(0, -NetThisMonth) / limit) : null;

    public TimeSpan TimeIn(DateTime from, DateTime? to) =>
        TimeSpan.FromMinutes(All.Where(e => e.Kind != GambleKind.Sports && e.Date >= from && (to == null || e.Date < to)).Sum(e => e.Status == GambleStatus.Running ? (DateTime.Now - e.Date).TotalMinutes : e.Minutes));

    public GambleStats Stats(GambleKind? kind, DateTime? from = null, DateTime? to = null)
    {
        var settled = SettledIn(kind, from, to).ToList();
        var open = Open(kind).ToList();
        decimal staked = settled.Sum(e => e.Cost);
        decimal net = settled.Sum(e => e.Profit);
        int voids = settled.Count(e => e.Status == GambleStatus.Void);
        var bets = settled.Where(e => e.Kind == GambleKind.Sports).ToList();
        var withOdds = bets.Where(e => e.Details.Odds is > 1).ToList();
        var withClosing = bets.Where(e => e.Details.Odds is > 1 && e.Details.ClosingOdds is > 1).ToList();
        var withFair = bets.Where(e => e.Details.Odds is > 1 && e.Details.FairChance != null && e.Status is not GambleStatus.Void).ToList();
        var slots = settled.Where(e => e.Kind == GambleKind.Slots && e.Details.Wagered is > 0).ToList();
        var tournaments = settled.Where(e => e.Kind == GambleKind.Poker && e.Details.Format is "Tournament" or "Sit & Go" or "Spin & Go").ToList();
        var bbSessions = settled.Where(e => e.Kind == GambleKind.Poker && e.Details.Hands is > 0 && e.Details.BigBlind is > 0).ToList();
        return new GambleStats
        {
            Count = settled.Count + open.Count,
            Settled = settled.Count,
            Open = open.Count,
            Wins = settled.Count(e => e.Profit > 0),
            Losses = settled.Count(e => e.Profit < 0),
            Voids = voids,
            Staked = staked,
            Returned = settled.Sum(e => e.Return ?? 0),
            Net = net,
            OpenStake = open.Sum(e => e.Cost),
            Time = TimeSpan.FromMinutes(settled.Where(e => e.Kind != GambleKind.Sports).Sum(e => e.Minutes)),
            Roi = staked > 0 ? (double)(net / staked) : null,
            AverageOdds = withOdds.Count > 0 ? withOdds.Average(e => (double)e.Details.Odds!.Value) : null,
            Clv = withClosing.Count > 0 ? withClosing.Average(e => (double)(e.Details.Odds!.Value / e.Details.ClosingOdds!.Value) - 1) : null,
            ClvCount = withClosing.Count,
            Expected = withFair.Count > 0 ? withFair.Sum(Expected) : null,
            ExpectedCount = withFair.Count,
            Rtp = slots.Count > 0 ? (double)((slots.Sum(e => e.Details.Wagered!.Value) + slots.Sum(e => e.Profit)) / slots.Sum(e => e.Details.Wagered!.Value)) : null,
            Tournaments = tournaments.Count,
            Cashes = tournaments.Count(e => (e.Return ?? 0) > 0),
            BbPer100 = bbSessions.Count > 0 ? bbSessions.Sum(e => e.Profit / e.Details.BigBlind!.Value) / bbSessions.Sum(e => e.Details.Hands!.Value) * 100 : null,
            BiggestWin = settled.Count > 0 ? Math.Max(0, settled.Max(e => e.Profit)) : 0,
            BiggestLoss = settled.Count > 0 ? Math.Min(0, settled.Min(e => e.Profit)) : 0
        };
    }

    /// <summary>What a bet was worth by your own odds: stake × (your chance × odds − 1).</summary>
    public static decimal Expected(GambleEntry e)
    {
        if (e.Details.FairChance is not { } p || e.Details.Odds is not > 1 || e.Details.Odds is not { } odds) return 0;
        var stake = e.Stake;
        // A free bet's stake isn't yours: its value is the chance of winning the winnings only.
        return e.Details.FreeBet ? Math.Round(stake * (decimal)p * (odds - 1), 2) : Math.Round(stake * ((decimal)p * odds - 1), 2);
    }

    /// <summary>The running total over time (one point per settled bet or session), with the expected line for bets.</summary>
    public List<ProfitPoint> Curve(GambleKind? kind, DateTime? from, DateTime? to)
    {
        var settled = SettledIn(kind, from, to).OrderBy(When).ThenBy(e => e.Id).ToList();
        var points = new List<ProfitPoint>();
        if (settled.Count == 0) return points;
        double total = 0, expected = 0;
        // Sports only: the "luck-free" line counts a bet you gave your own odds at its expected value, any other at its result.
        bool hasExpected = kind == GambleKind.Sports && settled.Any(e => e.Details.FairChance != null);
        points.Add(new ProfitPoint(When(settled[0]).Date, 0, hasExpected ? 0 : null, "Start"));
        foreach (var e in settled)
        {
            total += (double)e.Profit;
            expected += e.Details.FairChance != null && e.Status != GambleStatus.Void ? (double)Expected(e) : (double)e.Profit;
            points.Add(new ProfitPoint(When(e), total, hasExpected ? expected : null, $"{Format.Date(When(e))} · {Describe(e)}"));
        }
        return points;
    }

    /// <summary>Net per month for the last <paramref name="months"/> months (oldest first).</summary>
    public List<(DateTime Month, decimal Net)> Months(GambleKind? kind, int months)
    {
        var start = MonthStart(DateTime.Today).AddMonths(-(months - 1));
        var list = new List<(DateTime, decimal)>();
        for (int i = 0; i < months; i++)
        {
            var m = start.AddMonths(i);
            list.Add((m, SettledIn(kind, m, m.AddMonths(1)).Sum(e => e.Profit)));
        }
        return list;
    }

    /// <summary>A breakdown: net, count and money in per name (most money in first).</summary>
    public List<GambleGroup> By(GambleKind kind, Func<GambleEntry, string> key, DateTime? from = null, DateTime? to = null, int max = 8)
    {
        var groups = SettledIn(kind, from, to).GroupBy(e => key(e) is { Length: > 0 } k ? k.Trim() : "—", StringComparer.CurrentCultureIgnoreCase)
            .Select(g => (Name: g.First() is var f && key(f) is { Length: > 0 } n ? n.Trim() : "Not set", Items: g.ToList()))
            .Select(g =>
            {
                decimal staked = g.Items.Sum(e => e.Cost), net = g.Items.Sum(e => e.Profit);
                var roi = staked > 0 ? $" · {Pct((double)(net / staked))} return" : "";
                return new GambleGroup(g.Name, g.Items.Count, staked, net, Signed(net), $"{g.Items.Count} · {Money(staked)} in{roi}", 0);
            })
            .OrderByDescending(g => g.Staked).ThenBy(g => g.Name).Take(max).ToList();
        var top = groups.Count == 0 ? 0 : groups.Max(g => Math.Abs(g.Net));
        return groups.Select(g => g with { Share = top > 0 ? (double)(Math.Abs(g.Net) / top) : 0 }).ToList();
    }

    /// <summary>Odds bands for sports bets.</summary>
    public static string OddsBand(GambleEntry e) => e.Details.Odds switch
    {
        null => "",
        < 1.5m => "Under 1.50",
        < 2m => "1.50 – 1.99",
        < 3m => "2.00 – 2.99",
        < 5m => "3.00 – 4.99",
        _ => "5.00 and up"
    };

    /// <summary>Things typed before, most used first (for suggestions in the dialogs).</summary>
    public IReadOnlyList<string> Used(GambleKind kind, Func<GambleEntry, string> pick, IEnumerable<string>? starters = null)
    {
        var used = Of(kind).Select(pick).Where(s => !string.IsNullOrWhiteSpace(s)).GroupBy(s => s.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
        if (starters != null) used.AddRange(starters.Where(s => !used.Contains(s, StringComparer.CurrentCultureIgnoreCase)));
        return used;
    }

    public static string Pct(double v) => (v >= 0 ? "+" : "−") + Math.Abs(v * 100).ToString(Math.Abs(v) < 0.1 ? "0.0" : "0", CultureInfo.CurrentCulture) + "%";

    public static string Hours(TimeSpan t) => t.TotalMinutes < 60 ? $"{(int)t.TotalMinutes} min" : t.TotalHours < 100 ? $"{t.TotalHours.ToString("0.#", CultureInfo.CurrentCulture)} h" : $"{(int)t.TotalHours} h";

    /// <summary>A one-line description of an entry.</summary>
    public static string Describe(GambleEntry e)
    {
        var d = e.Details;
        return e.Kind switch
        {
            GambleKind.Sports => d.IsMultiple && d.Legs.Count > 0 ? $"{(e.Title.Length > 0 ? e.Title : d.BetType)} ({d.Legs.Count} legs)"
                : string.Join(" · ", new[] { e.Title, d.Selection }.Where(s => s.Length > 0)),
            GambleKind.Poker => string.Join(" · ", new[] { d.Format, d.Game, d.Stakes }.Where(s => s.Length > 0)) is { Length: > 0 } p ? p : "Poker",
            _ => e.Title.Length > 0 ? e.Title : "Slots"
        };
    }
}

/// <summary>
/// The Gamble tab's storage and rules: poker sessions, sports bets and slots sessions; the monthly loss limit, breaks and the
/// reminder while a session runs.
/// </summary>
public sealed class GambleService
{
    private const string SettingsKey = "gamble.settings";
    private readonly DataStore _store;
    private readonly ToastService _toasts;
    private readonly SettingsService _appSettings;
    private readonly DispatcherTimer _check;
    private List<GambleEntry> _running = [];
    private readonly Dictionary<int, int> _reminded = [];

    private readonly Poker.GambleFx _fx;

    public GambleService(DataStore store, ToastService toasts, SettingsService appSettings, SessionService session, Poker.GambleFx fx)
    {
        _store = store;
        _toasts = toasts;
        _appSettings = appSettings;
        _fx = fx;
        _check = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _check.Tick += (_, _) => RealityCheck();
        session.Locked += () => _check.Stop();
        session.Unlocked += () => { if (_running.Count > 0) _check.Start(); };
    }

    public event Action? Changed;

    /// <summary>Something outside this service changed Gamble's data (the file import): pages and Money follow.</summary>
    public void NotifyChanged() => Changed?.Invoke();

    public Poker.GambleFx Fx => _fx;

    public GambleSettings Settings { get; private set; } = new();
    public string Currency => _appSettings.Current.Currency;
    public bool IsOnBreak => Settings.BreakUntil is { } until && until > DateTime.Now;

    /// <summary>One load at a time (1.5.1: the dashboard's Spin &amp; Go widget loads too) — the first one may make bankrolls.</summary>
    private readonly SemaphoreSlim _loading = new(1, 1);

    public async Task<GambleData> LoadAsync()
    {
        await _loading.WaitAsync();
        try { return await LoadCoreAsync(); }
        finally { _loading.Release(); }
    }

    private async Task<GambleData> LoadCoreAsync()
    {
        var json = await _store.GetSecureAsync(SettingsKey);
        try { Settings = string.IsNullOrWhiteSpace(json) ? new GambleSettings() : JsonSerializer.Deserialize<GambleSettings>(json) ?? new GambleSettings(); }
        catch (JsonException) { Settings = new GambleSettings(); }
        await EnsureBankrollsAsync();
        await AdoptLegacyFoldersAsync();
        var all = await _store.RunAsync(db => db.GambleEntries.ToList());
        var games = await _store.RunAsync(db => db.PokerGames.ToList());
        var (bankrolls, moves) = await _store.RunAsync(db => (db.SpinBankrolls.OrderBy(b => b.SortOrder).ThenBy(b => b.Id).ToList(),
            db.SpinBankrollMoves.OrderBy(m => m.Date).ThenBy(m => m.Id).ToList()));
        // What was worked out from the hands is read again only for tournaments that are new or changed since the last load.
        var sets = await _store.RunAsync(db => db.PokerHandSets.Select(h => new { h.Id, h.Site, h.TournamentId, h.Hero, h.Hands, h.FirstAt, h.LastAt, h.UpdatedAt }).ToList());
        var stale = sets.Where(h => !_summaries.TryGetValue(h.Id, out var c) || c.At != h.UpdatedAt).Select(h => h.Id).ToList();
        if (stale.Count > 0)
        {
            var fresh = await _store.RunAsync(db => db.PokerHandSets.Where(h => stale.Contains(h.Id)).Select(h => new { h.Id, h.UpdatedAt, h.SummaryJson }).ToList());
            var parsed = await Task.Run(() => fresh.Select(h => (h.Id, h.UpdatedAt, Summary: ReadSummary(h.SummaryJson))).ToList());
            foreach (var (id, at, summary) in parsed) _summaries[id] = (at, summary);
        }
        var keep = sets.Select(h => h.Id).ToHashSet();
        foreach (var id in _summaries.Keys.Where(id => !keep.Contains(id)).ToList()) _summaries.Remove(id);
        // Every game's tournament, hidden ones too: hands of a private game mustn't count as hands still waiting for a game.
        var allGames = sets.Count == 0 ? [] : await _store.RunAsync(db => db.PokerGames.IgnoreQueryFilters().Select(g => new { g.Site, g.TournamentId }).ToList());
        var withGame = allGames.Where(g => g.TournamentId.Length > 0).Select(g => Poker.SpinImportService.Key(g.Site, g.TournamentId)).ToHashSet();
        await _fx.LoadAsync();
        _running = all.Where(e => e.Status == GambleStatus.Running).ToList();
        if (_running.Count > 0 && !_check.IsEnabled) _check.Start();
        var handSets = sets.Where(h => _summaries.ContainsKey(h.Id)).Select(h => new HandSetInfo(h.Id, h.Site, h.TournamentId, h.Hero, h.Hands, h.FirstAt, h.LastAt, _summaries[h.Id].Summary)
        {
            HasGame = withGame.Contains(Poker.SpinImportService.Key(h.Site, h.TournamentId))
        }).ToList();
        return new GambleData(all, Settings, Currency, games, _fx.Rate, handSets) { Bankrolls = bankrolls, Moves = moves };
    }

    // ----- bankrolls (1.4.9) -----

    /// <summary>
    /// Every Spin &amp; Go session belongs to a bankroll. The first time (sessions from before bankrolls existed), one bankroll is
    /// made per site the sessions were played on — with the Pull folders and screen names set so far, a start of 0 from the
    /// first game's day. Later, a session without a bankroll (or whose bankroll is gone) joins the first open one. Private
    /// sessions count too (they're looked at without the privacy filter).
    /// </summary>
    public async Task EnsureBankrollsAsync()
    {
        var made = await _store.RunAsync(db =>
        {
            // Plain columns only first (nothing to decrypt): poker sessions without a bankroll that still exists.
            var candidates = db.GambleEntries.IgnoreQueryFilters().Where(e => e.Kind == GambleKind.Poker
                && (e.BankrollId == 0 || !db.SpinBankrolls.IgnoreQueryFilters().Any(b => b.Id == e.BankrollId))).Select(e => e.Id).ToList();
            if (candidates.Count == 0) return 0;
            var bankrolls = db.SpinBankrolls.IgnoreQueryFilters().ToList();
            var poker = db.GambleEntries.IgnoreQueryFilters().AsTracking().Where(e => candidates.Contains(e.Id)).ToList();
            var ids = poker.Select(e => e.Id).ToList();
            var games = db.PokerGames.IgnoreQueryFilters().Where(g => ids.Contains(g.SessionId)).Select(g => new { g.SessionId, g.Format, g.Site, g.Currency, g.Source }).ToList();
            var bySession = games.ToLookup(g => g.SessionId);
            var orphans = poker.Where(e => Spins.IsSpin(e.Details.Format) || bySession[e.Id].Any(g => Spins.IsSpin(g.Format))).ToList();
            if (orphans.Count == 0) return 0;
            int created = 0;
            var open = bankrolls.Where(b => !b.IsClosed).OrderBy(b => b.SortOrder).ThenBy(b => b.Id).ToList();
            if (bankrolls.Count == 0 || open.Count == 0)
            {
                // One bankroll per site (sessions without a site join the busiest one).
                string SiteOf(GambleEntry e) => (e.Venue.Trim().Length > 0 ? e.Venue : bySession[e.Id].Select(g => g.Site).FirstOrDefault(s => s.Trim().Length > 0) ?? "").Trim();
                var sites = orphans.GroupBy(e => SiteOf(e), StringComparer.CurrentCultureIgnoreCase).Where(g => g.Key.Length > 0)
                    .OrderByDescending(g => g.Count()).Select(g => g.First() is var f ? SiteOf(f) : g.Key).ToList();
                if (sites.Count == 0) sites.Add("");
                // The folders and names set so far belong to the site the files came from.
                var importedSite = orphans.Where(e => bySession[e.Id].Any(g => g.Source == Spins.ImportSource)).GroupBy(e => SiteOf(e), StringComparer.CurrentCultureIgnoreCase)
                    .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? sites[0];
                var now = DateTime.Now;
                var fresh = new Dictionary<string, SpinBankroll>(StringComparer.CurrentCultureIgnoreCase);
                double order = bankrolls.Count == 0 ? 0 : bankrolls.Max(b => b.SortOrder) + 1;
                foreach (var site in sites)
                {
                    var mine = orphans.Where(e => string.Equals(SiteOf(e), site, StringComparison.CurrentCultureIgnoreCase) || (site == sites[0] && SiteOf(e).Length == 0)).ToList();
                    var currency = mine.SelectMany(e => bySession[e.Id]).Where(g => g.Currency.Length > 0).GroupBy(g => g.Currency.ToUpperInvariant())
                        .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "";
                    bool files = string.Equals(site, importedSite, StringComparison.CurrentCultureIgnoreCase) && !Settings.BankrollsMade;
                    var b = new SpinBankroll
                    {
                        Name = site.Length > 0 ? site : "My bankroll",
                        Site = site,
                        Currency = currency,
                        StartedAt = mine.Count > 0 ? mine.Min(e => e.Date).Date : DateTime.Today,
                        Color = Palettes.Tags[(int)order % Palettes.Tags.Count].Key,
                        SortOrder = order++,
                        SummaryFolder = files ? Settings.SpinSummaryFolder.Trim() : "",
                        HandFolder = files ? Settings.SpinHandFolder.Trim() : "",
                        PullOnOpen = files && Settings.SpinPullOnOpen,
                        LastPull = files ? Settings.SpinLastPull : null,
                        HeroNames = files ? string.Join(", ", Settings.SpinHeroNames) : "",
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    db.SpinBankrolls.Add(b);
                    fresh[site] = b;
                    created++;
                }
                db.SaveChanges();
                foreach (var e in orphans)
                {
                    var site = SiteOf(e);
                    e.BankrollId = (fresh.TryGetValue(site, out var b) ? b : fresh[sites[0]]).Id;
                }
            }
            else
                foreach (var e in orphans)
                {
                    // the open bankroll of the session's site, else the first open one
                    var site = e.Venue.Trim();
                    e.BankrollId = (open.FirstOrDefault(b => site.Length > 0 && string.Equals(b.Site.Trim(), site, StringComparison.CurrentCultureIgnoreCase)) ?? open[0]).Id;
                }
            db.SaveChanges();
            return created;
        });
        if (made > 0 && !Settings.BankrollsMade)
        {
            Settings.BankrollsMade = true;
            await _store.SetSecureAsync(SettingsKey, JsonSerializer.Serialize(Settings));
        }
    }

    /// <summary>
    /// Pull folders set before bankrolls (1.4.8 kept them in Gamble's own settings) move into a bankroll: the first open one
    /// without folders, else a new one (named after PokerStars when the folders are its). Then Gamble's own are cleared.
    /// </summary>
    public async Task<bool> AdoptLegacyFoldersAsync()
    {
        var summary = Settings.SpinSummaryFolder.Trim();
        var hands = Settings.SpinHandFolder.Trim();
        if (summary.Length + hands.Length == 0) return false;
        var s = Settings;
        await _store.RunAsync(db =>
        {
            var all = db.SpinBankrolls.IgnoreQueryFilters().AsTracking().ToList();
            bool Has(string f) => f.Length > 0 && all.Any(b => string.Equals(b.SummaryFolder.Trim(), f, StringComparison.OrdinalIgnoreCase)
                                                               || string.Equals(b.HandFolder.Trim(), f, StringComparison.OrdinalIgnoreCase));
            if (Has(summary) || Has(hands)) return;
            var now = DateTime.Now;
            var target = all.Where(b => !b.IsClosed && !b.HasFolders).OrderBy(b => b.SortOrder).ThenBy(b => b.Id).FirstOrDefault();
            if (target == null)
            {
                bool stars = (summary + hands).Contains("PokerStars", StringComparison.OrdinalIgnoreCase);
                target = new SpinBankroll
                {
                    Name = stars ? "PokerStars" : "My bankroll", Site = stars ? "PokerStars" : "", StartedAt = DateTime.Today,
                    SortOrder = all.Count == 0 ? 0 : all.Max(b => b.SortOrder) + 1, Color = Palettes.Tags[all.Count % Palettes.Tags.Count].Key, CreatedAt = now
                };
                db.SpinBankrolls.Add(target);
            }
            target.SummaryFolder = summary;
            target.HandFolder = hands;
            target.PullOnOpen = s.SpinPullOnOpen;
            target.LastPull ??= s.SpinLastPull;
            target.AddHeroes(s.SpinHeroNames);
            target.UpdatedAt = now;
            db.SaveChanges();
        });
        s.SpinSummaryFolder = "";
        s.SpinHandFolder = "";
        s.SpinPullOnOpen = false;
        await _store.SetSecureAsync(SettingsKey, JsonSerializer.Serialize(s));
        return true;
    }

    public async Task AddBankrollAsync(SpinBankroll b)
    {
        b.CreatedAt = b.UpdatedAt = DateTime.Now;
        await _store.AddAsync(b);
        Changed?.Invoke();
    }

    public async Task UpdateBankrollAsync(SpinBankroll b)
    {
        b.Touch();
        await _store.UpdateAsync(b);
        Changed?.Invoke();
    }

    /// <summary>
    /// When a bankroll's folders were last pulled — that column only, saved before the import: the import may learn screen
    /// names on the same bankroll meanwhile, and a reload during it should already see the time.
    /// </summary>
    public async Task SetLastPullAsync(int bankrollId, DateTime when) =>
        await _store.RunAsync(db => db.SpinBankrolls.IgnoreQueryFilters().Where(b => b.Id == bankrollId).ExecuteUpdate(s => s.SetProperty(b => b.LastPull, when)));

    /// <summary>The order of the bankrolls in the strip.</summary>
    public async Task SaveBankrollOrderAsync(IReadOnlyList<SpinBankroll> order)
    {
        for (int i = 0; i < order.Count; i++) order[i].SortOrder = i;
        await _store.SaveOrderAsync(order, b => b.SortOrder);
        Changed?.Invoke();
    }

    /// <summary>Deletes a bankroll with its sessions, games, hands and moves; gives back a way to undo it.</summary>
    public async Task<Func<Task>> DeleteBankrollAsync(SpinBankroll b)
    {
        var id = b.Id;
        var sessions = await _store.RunAsync(db => db.GambleEntries.IgnoreQueryFilters().Where(e => e.BankrollId == id).ToList());
        var moves = await _store.RunAsync(db => db.SpinBankrollMoves.IgnoreQueryFilters().Where(m => m.BankrollId == id).ToList());
        var (games, hands) = sessions.Count > 0 ? await SessionPartsAsync(sessions) : (new List<PokerGame>(), new List<PokerHandSet>());
        // one entry in Recently deleted: the bankroll with its sessions (their games and hands) and its moves
        await _store.BinAsync(b, db =>
        {
            RemoveSessions(db, sessions, hands);
            db.RemoveRange(moves);
            db.Remove(b);
            db.SaveChanges();
        });
        var undoSessions = sessions.Count > 0 ? UndoSessions(sessions, games, hands) : null;
        Changed?.Invoke();
        return async () =>
        {
            b.Id = 0;
            await _store.AddAsync(b);
            foreach (var m in moves) { m.Id = 0; m.BankrollId = b.Id; }
            if (moves.Count > 0) await _store.AddRangeAsync(moves);
            foreach (var s in sessions) s.BankrollId = b.Id;
            if (undoSessions != null) await undoSessions();
            Changed?.Invoke();
        };
    }

    /// <summary>Every session (and so every game) of one bankroll moves to another.</summary>
    public async Task<int> MoveSessionsAsync(int fromBankroll, int toBankroll, IReadOnlyCollection<int>? onlySessions = null)
    {
        var moved = await _store.RunAsync(db =>
        {
            var q = db.GambleEntries.IgnoreQueryFilters().Where(e => e.BankrollId == fromBankroll);
            if (onlySessions != null) q = q.Where(e => onlySessions.Contains(e.Id));
            return q.ExecuteUpdate(s => s.SetProperty(e => e.BankrollId, toBankroll));
        });
        Changed?.Invoke();
        return moved;
    }

    public async Task AddMoveAsync(SpinBankrollMove m)
    {
        m.CreatedAt = m.UpdatedAt = DateTime.Now;
        await _store.AddAsync(m);
        Changed?.Invoke();
    }

    public async Task UpdateMoveAsync(SpinBankrollMove m)
    {
        m.Touch();
        await _store.UpdateAsync(m);
        Changed?.Invoke();
    }

    public async Task<Func<Task>> DeleteMoveAsync(SpinBankrollMove m)
    {
        await _store.DeleteAsync(m);
        Changed?.Invoke();
        return async () =>
        {
            m.Id = 0;
            await _store.AddAsync(m);
            Changed?.Invoke();
        };
    }

    /// <summary>Hand summaries already read, by hand set (with the time they were saved).</summary>
    private readonly Dictionary<int, (DateTime At, Poker.HandSetSummary Summary)> _summaries = [];

    private static Poker.HandSetSummary ReadSummary(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Poker.HandSetSummary();
        try { return JsonSerializer.Deserialize<Poker.HandSetSummary>(json) ?? new Poker.HandSetSummary(); }
        catch (JsonException) { return new Poker.HandSetSummary(); }
    }

    /// <summary>
    /// A session's amounts from its games, in the app's currency (games in another currency, like a site's dollars, are
    /// converted with their day's rate; without a rate yet they count 1:1 and <see cref="GambleDetails.FxRate"/> stays empty).
    /// A session the import made also takes its time, length and tables from its games.
    /// </summary>
    public static void Recompute(GambleEntry session, IReadOnlyList<PokerGame> games, Func<string, DateTime, decimal?> rate, string appCurrency)
    {
        if (games.Count == 0) return;
        decimal stake = 0, back = 0, ownStake = 0, ownBack = 0;
        bool missing = false;
        string other = "";
        foreach (var g in games)
        {
            var from = g.Currency.Length > 0 ? g.Currency.ToUpperInvariant() : appCurrency;
            decimal r = 1;
            if (!from.Equals(appCurrency, StringComparison.OrdinalIgnoreCase))
            {
                other = from;
                if (rate(from, g.PlayedAt) is { } known) r = known;
                else missing = true;
                ownStake += g.BuyIn;
                ownBack += g.Prize;
            }
            stake += Math.Round(g.BuyIn * r, 2);
            back += Math.Round(g.Prize * r, 2);
        }
        session.Stake = stake;
        if (session.Status != GambleStatus.Running) session.Return = back;
        var d = session.Details.Clone();
        if (games.Sum(g => g.Hands) is > 0 and var hands) d.Hands = hands;
        if (d.Format.Length == 0) d.Format = games[0].Format;
        d.GamesCurrency = other;
        d.GamesStake = other.Length > 0 ? ownStake : null;
        d.GamesReturn = other.Length > 0 ? ownBack : null;
        d.FxRate = other.Length > 0 && !missing && ownStake > 0 ? Math.Round(stake / ownStake, 6) : null;
        if (d.Imported)
        {
            var start = games.Min(g => g.PlayedAt);
            var end = games.Max(Poker.SpinImportService.End);
            session.Date = start;
            session.SettledAt = end;
            session.Minutes = Math.Max(1, (int)Math.Round((end - start).TotalMinutes));
            session.Status = GambleStatus.Finished;
            d.Tables = MostAtOnce(games);
            d.Online = true;
            if (games.Select(g => g.Site).FirstOrDefault(x => x.Length > 0) is { } site && session.Venue.Length == 0) session.Venue = site;
        }
        session.SetDetails(d);
    }

    /// <summary>The most games running at the same moment (tables at once).</summary>
    public static int MostAtOnce(IEnumerable<PokerGame> games)
    {
        var edges = new List<(DateTime At, int Step)>();
        foreach (var g in games)
        {
            edges.Add((g.PlayedAt, 1));
            edges.Add((Poker.SpinImportService.End(g), -1));
        }
        int now = 0, most = 0;
        foreach (var e in edges.OrderBy(e => e.At).ThenBy(e => e.Step))
        {
            now += e.Step;
            most = Math.Max(most, now);
        }
        return Math.Max(1, most);
    }

    public async Task SaveSettingsAsync()
    {
        await _store.SetSecureAsync(SettingsKey, JsonSerializer.Serialize(Settings));
        Changed?.Invoke();
    }

    // ----- writing -----

    public async Task AddAsync(GambleEntry entry)
    {
        entry.CreatedAt = entry.UpdatedAt = DateTime.Now;
        await _store.AddAsync(entry);
        Changed?.Invoke();
    }

    public async Task UpdateAsync(GambleEntry entry)
    {
        entry.Touch();
        await _store.UpdateAsync(entry);
        Changed?.Invoke();
    }

    /// <summary>Deletes (a session's games go with it), and gives back a way to undo it — games included.</summary>
    public async Task<Func<Task>> DeleteAsync(IReadOnlyList<GambleEntry> entries)
    {
        var (games, hands) = await SessionPartsAsync(entries);
        // one entry in Recently deleted: the sessions with their games (the database takes those) and their hands
        await _store.BinAsync(entries, db =>
        {
            RemoveSessions(db, entries, hands);
            db.SaveChanges();
        });
        Changed?.Invoke();
        return UndoSessions(entries, games, hands);
    }

    /// <summary>The games of these sessions, and their stored hands.</summary>
    private async Task<(List<PokerGame> Games, List<PokerHandSet> Hands)> SessionPartsAsync(IReadOnlyList<GambleEntry> entries)
    {
        var ids = entries.Select(e => e.Id).ToHashSet();
        var games = await _store.RunAsync(db => db.PokerGames.Where(g => ids.Contains(g.SessionId)).ToList());
        return (games, await HandSetsOfAsync(games));
    }

    private static void RemoveSessions(AppDbContext db, IReadOnlyList<GambleEntry> entries, List<PokerHandSet> hands)
    {
        db.RemoveRange(entries);
        db.RemoveRange(hands);
    }

    /// <summary>Puts deleted sessions back (as new ones), with their games and hands.</summary>
    private Func<Task> UndoSessions(IReadOnlyList<GambleEntry> entries, List<PokerGame> games, List<PokerHandSet> hands) =>
        async () =>
        {
            var oldIds = entries.Select(e => e.Id).ToList();
            foreach (var e in entries) e.Id = 0;
            await _store.AddRangeAsync(entries);
            var newIds = new Dictionary<int, int>();
            for (int i = 0; i < entries.Count; i++) newIds[oldIds[i]] = entries[i].Id;
            foreach (var g in games)
            {
                g.Id = 0;
                g.SessionId = newIds.GetValueOrDefault(g.SessionId);
            }
            if (games.Count > 0) await _store.AddRangeAsync(games.Where(g => g.SessionId != 0).ToList());
            foreach (var h in hands) h.Id = 0;
            if (hands.Count > 0) await _store.AddRangeAsync(hands);
            Changed?.Invoke();
        };

    /// <summary>The stored hands of these games (by site and tournament number), with their text.</summary>
    private async Task<List<PokerHandSet>> HandSetsOfAsync(IEnumerable<PokerGame> games)
    {
        var keys = games.Where(g => g.TournamentId.Length > 0).Select(g => Poker.SpinImportService.Key(g.Site, g.TournamentId)).ToHashSet();
        if (keys.Count == 0) return [];
        return await _store.RunAsync(db =>
        {
            var ids = db.PokerHandSets.IgnoreQueryFilters().Select(h => new { h.Id, h.Site, h.TournamentId }).ToList()
                .Where(h => keys.Contains(Poker.SpinImportService.Key(h.Site, h.TournamentId))).Select(h => h.Id).ToList();
            return ids.Count == 0 ? [] : db.PokerHandSets.IgnoreQueryFilters().Where(h => ids.Contains(h.Id)).ToList();
        });
    }

    // ----- games inside a session (Spin & Go) -----

    /// <summary>A game that just ended, added to its session (which then adds its games up again).</summary>
    public async Task AddGameAsync(GambleEntry session, PokerGame game)
    {
        game.SessionId = session.Id;
        game.IsPrivate = session.IsPrivate;
        game.CreatedAt = game.UpdatedAt = DateTime.Now;
        await _store.AddAsync(game);
        await SyncSessionAsync(session);
    }

    public async Task UpdateGameAsync(GambleEntry session, PokerGame game)
    {
        game.Touch();
        await _store.UpdateAsync(game);
        await SyncSessionAsync(session);
    }

    /// <summary>Removes games from a session; gives back a way to undo it.</summary>
    public async Task<Func<Task>> DeleteGamesAsync(GambleEntry session, IReadOnlyList<PokerGame> games)
    {
        var hands = await HandSetsOfAsync(games);
        var gone = games.Select(g => g.Id).ToHashSet();
        var rest = await _store.RunAsync(db => db.PokerGames.IgnoreQueryFilters().Where(g => g.SessionId == session.Id && !gone.Contains(g.Id)).ToList());
        await RecountAsync(session, rest);
        session.Touch();
        // one entry in Recently deleted: the games with their hands, and what the session counted (putting them back counts them again)
        await _store.BinAsync(games, db =>
        {
            db.RemoveRange(games);
            db.RemoveRange(hands);
            db.Update(session);
            db.SaveChanges();
        });
        Changed?.Invoke();
        return async () =>
        {
            foreach (var g in games) g.Id = 0;
            await _store.AddRangeAsync(games);
            foreach (var h in hands) h.Id = 0;
            if (hands.Count > 0) await _store.AddRangeAsync(hands);
            await SyncSessionAsync(session);
        };
    }

    /// <summary>A session's games so far and its net, plus the games played today and this week (for the Spin &amp; Go goals).</summary>
    public Task<(int Count, decimal Net, int Today, int Week)> SpinCountsAsync(int sessionId)
    {
        var today = DateTime.Today;
        var week = Core.Format.StartOfWeek(today);
        return _store.RunAsync(db =>
        {
            var games = db.PokerGames.Where(g => g.SessionId == sessionId).Select(g => new { g.BuyInText, g.PrizeText }).ToList();
            return (games.Count, games.Sum(g => Amounts.Read(g.PrizeText) - Amounts.Read(g.BuyInText)),
                db.PokerGames.Count(g => g.PlayedAt >= today), db.PokerGames.Count(g => g.PlayedAt >= week));
        });
    }

    /// <summary>A session's games become exactly these (the session dialog saves this way).</summary>
    public async Task SetGamesAsync(GambleEntry session, IReadOnlyList<PokerGame> games)
    {
        foreach (var g in games)
        {
            g.Id = 0;
            g.SessionId = session.Id;
            g.IsPrivate = session.IsPrivate;
            if (g.CreatedAt == default) g.CreatedAt = DateTime.Now;
            g.UpdatedAt = DateTime.Now;
        }
        await _store.RunAsync(db =>
        {
            using var tx = db.Database.BeginTransaction();
            db.PokerGames.IgnoreQueryFilters().Where(g => g.SessionId == session.Id).ExecuteDelete();
            db.PokerGames.AddRange(games);
            db.SaveChanges();
            tx.Commit();
        });
        await SyncSessionAsync(session);
    }

    /// <summary>
    /// A session with games adds them up: the buy-ins are what went in, the prizes what came out (once it's over).
    /// A session without games keeps the amounts typed in.
    /// </summary>
    public async Task SyncSessionAsync(GambleEntry session)
    {
        var games = await _store.RunAsync(db => db.PokerGames.IgnoreQueryFilters().Where(g => g.SessionId == session.Id).ToList());
        await RecountAsync(session, games);
        await UpdateAsync(session);
    }

    /// <summary>What a session counts, from its games (with none, it keeps what it has).</summary>
    private async Task RecountAsync(GambleEntry session, List<PokerGame> games)
    {
        if (games.Count == 0) return;
        await _fx.LoadAsync();
        var app = Currency;
        Recompute(session, games, (c, day) => _fx.Rate(c, app, day), app);
    }

    /// <summary>
    /// Sessions whose games are in another currency and had no rate when they were saved: now that rates may be there
    /// (online again), their amounts are worked out again. Quietly does nothing offline.
    /// </summary>
    public async Task FixMissingRatesAsync()
    {
        var app = Currency;
        var waiting = await _store.RunAsync(db => db.GambleEntries.IgnoreQueryFilters().Where(e => e.Kind == GambleKind.Poker).ToList());
        waiting = waiting.Where(e => e.Details.GamesCurrency.Length > 0 && e.Details.FxRate == null).ToList();
        if (waiting.Count == 0) return;
        foreach (var currency in waiting.Select(e => e.Details.GamesCurrency).Distinct(StringComparer.OrdinalIgnoreCase))
            if (!await _fx.EnsureAsync(currency, app, waiting.Min(e => e.Date))) return;
        foreach (var e in waiting) await SyncSessionAsync(e);
    }

    /// <summary>Ends a session that has games: what came out is what the games paid.</summary>
    public async Task EndWithGamesAsync(GambleEntry session)
    {
        var prizes = await _store.RunAsync(db => db.PokerGames.Where(g => g.SessionId == session.Id).Select(g => g.PrizeText).ToList());
        await EndAsync(session, prizes.Sum(Amounts.Read));
        await SyncSessionAsync(session);
    }

    /// <summary>Settles a bet: what it pays follows from the result (a cash-out is the amount given).</summary>
    public async Task SettleAsync(GambleEntry bet, GambleStatus status, decimal? cashOut = null)
    {
        bet.Status = status;
        bet.SettledAt ??= DateTime.Now;
        if (status == GambleStatus.Pending) { bet.SettledAt = null; bet.ReturnText = ""; }
        else if (status == GambleStatus.CashedOut) bet.Return = cashOut ?? 0;
        else bet.Return = GambleEntry.Payout(status, bet.Stake, bet.Details.Odds, bet.Details.FreeBet);
        await UpdateAsync(bet);
    }

    /// <summary>Starts a live session: the clock runs until you end it.</summary>
    public async Task<GambleEntry> StartAsync(GambleEntry session)
    {
        session.Status = GambleStatus.Running;
        session.Date = DateTime.Now;
        session.SettledAt = null;
        session.ReturnText = "";
        await AddAsync(session);
        _reminded[session.Id] = 0;
        return session;
    }

    /// <summary>More money into a running session (a rebuy, a top-up).</summary>
    public async Task TopUpAsync(GambleEntry session, decimal amount)
    {
        var d = session.Details.Clone();
        d.TopUps.Add(new TopUp { At = DateTime.Now, Amount = amount });
        session.SetDetails(d);
        session.Stake += amount;
        await UpdateAsync(session);
    }

    /// <summary>Ends a live session with what you left with.</summary>
    public async Task EndAsync(GambleEntry session, decimal cashOut)
    {
        session.Status = GambleStatus.Finished;
        session.SettledAt = DateTime.Now;
        session.Minutes = Math.Max(1, (int)Math.Round((DateTime.Now - session.Date).TotalMinutes));
        session.Return = cashOut;
        await UpdateAsync(session);
        _reminded.Remove(session.Id);
    }

    // ----- breaks and reminders -----

    public async Task TakeBreakAsync(DateTime until)
    {
        Settings.BreakSince = DateTime.Now;
        Settings.BreakUntil = until;
        await SaveSettingsAsync();
    }

    public async Task EndBreakAsync()
    {
        Settings.BreakUntil = null;
        Settings.BreakSince = null;
        await SaveSettingsAsync();
    }

    /// <summary>Once a minute while a session runs: a gentle reminder each time another interval has passed.</summary>
    private void RealityCheck()
    {
        if (_running.Count == 0) { _check.Stop(); return; }
        int every = Settings.RealityCheckMinutes;
        if (every <= 0) return;
        foreach (var s in _running.ToList())
        {
            if (s.Status != GambleStatus.Running) continue;
            int minutes = (int)(DateTime.Now - s.Date).TotalMinutes;
            int due = minutes / every;
            if (due <= _reminded.GetValueOrDefault(s.Id)) continue;
            _reminded[s.Id] = due;
            var length = GambleData.Hours(TimeSpan.FromMinutes(minutes));
            _toasts.Show($"You've been playing {GambleEntry.KindName(s.Kind).ToLowerInvariant()} for {length} — {Amounts.Format(s.Stake, Currency)} in so far.",
                ToastKind.Info, durationMs: 9000, title: "Time check");
        }
    }

    /// <summary>Every game inside sessions (Spin &amp; Go), one row each.</summary>
    public static string GamesCsv(GambleData data)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Played,Session,Site,Format,Buy-in,Currency,Multiplier,Players,Finished,Prize,Profit,Minutes,Hands,Tournament,Opponents,Note");
        static string Q(string s) => s.Contains(',') || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        foreach (var g in data.Games)
        {
            var session = data.SessionOf(g);
            var opponents = string.Join("; ", g.Details.Opponents.Select(p => p.Name + (p.Country.Length > 0 ? $" ({p.Country})" : "") + (p.Place > 0 ? $" {Spins.Place(p.Place)}" : "")));
            sb.AppendLine(string.Join(",",
                g.PlayedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), session?.Date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "",
                Q(g.Site.Length > 0 ? g.Site : session?.Venue ?? ""), Q(g.Format), g.BuyIn.ToString(CultureInfo.InvariantCulture), data.CurrencyOf(g),
                g.Multiplier.ToString(CultureInfo.InvariantCulture), g.Players, g.Position, g.Prize.ToString(CultureInfo.InvariantCulture),
                g.Profit.ToString(CultureInfo.InvariantCulture), g.Minutes.ToString("0.##", CultureInfo.InvariantCulture), g.Hands, Q(g.TournamentId), Q(opponents), Q(g.Note)));
        }
        return sb.ToString();
    }

    /// <summary>Suggests a CSV of everything (for a spreadsheet).</summary>
    public static string ToCsv(GambleData data)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Kind,Date,Settled,Status,Venue,Title,Stake,Return,Profit,Minutes,Odds,Market,Selection,Game,Format,Stakes,Note,Tags");
        static string Q(string s) => s.Contains(',') || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        foreach (var e in data.All.OrderBy(e => e.Date))
        {
            var d = e.Details;
            sb.AppendLine(string.Join(",",
                GambleEntry.KindName(e.Kind), e.Date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), e.SettledAt?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "",
                GambleEntry.StatusName(e.Status), Q(e.Venue), Q(e.Title), e.Stake.ToString(CultureInfo.InvariantCulture), e.Return?.ToString(CultureInfo.InvariantCulture) ?? "",
                e.Profit.ToString(CultureInfo.InvariantCulture), e.Minutes, d.Odds?.ToString(CultureInfo.InvariantCulture) ?? "", Q(d.Market), Q(d.Selection), Q(d.Game),
                Q(d.Format), Q(d.Stakes), Q(e.Note), Q(e.Tags)));
        }
        return sb.ToString();
    }
}
