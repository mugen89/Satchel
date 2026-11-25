using System.Globalization;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// Spin &amp; Go numbers over a stretch of time, from the games themselves (not the sessions): how often you win, against what
/// you'd need to break even at the prize pools you drew; how much the multipliers helped or hurt; pace, tables and streaks.
/// </summary>
public sealed class SpinStats
{
    private readonly GambleData _data;

    private SpinStats(GambleData data, IReadOnlyList<PokerGame> games)
    {
        _data = data;
        Games = games;
    }

    /// <summary>The games, oldest first.</summary>
    public IReadOnlyList<PokerGame> Games { get; }
    public int Count => Games.Count;
    public int Wins { get; private init; }
    public decimal BuyIns { get; private init; }
    public decimal Prizes { get; private init; }
    public decimal Net => Prizes - BuyIns;
    public double? Roi => BuyIns > 0 ? (double)(Net / BuyIns) : null;
    public double? WinRate => Count > 0 ? (double)Wins / Count : null;
    public decimal? AverageBuyIn => Count > 0 ? BuyIns / Count : null;

    /// <summary>The average prize pool drawn (games with a multiplier).</summary>
    public double? AverageMultiplier { get; private init; }

    /// <summary>
    /// The share of games you'd have to win to break even if the winner took the whole pool, at the prize pools you drew
    /// (1 ÷ the average multiplier: about 36% at PokerStars' usual 7% fee).
    /// </summary>
    public double? BreakEven => AverageMultiplier is > 0 and { } m ? 1 / m : null;

    public double BiggestMultiplier { get; private init; }
    /// <summary>Games that drew 10× or more.</summary>
    public int BigPools { get; private init; }
    /// <summary>The result without the games that drew 10× or more (the part where your play decides most).</summary>
    public decimal NetWithoutBigPools { get; private init; }

    /// <summary>
    /// Where you'd be if every win had paid your average prize pool: takes the luck of the multipliers out of the result
    /// and keeps only how often you won.
    /// </summary>
    public decimal LuckFreeNet { get; private init; }

    /// <summary>Time in the sessions these games were played in.</summary>
    public TimeSpan Time { get; private init; }
    public double? GamesPerHour => Time.TotalHours >= 0.25 && Count > 0 ? Count / Time.TotalHours : null;
    /// <summary>Tables at once, on average over the games (from each session's table count).</summary>
    public double? AverageTables { get; private init; }

    /// <summary>Most wins in a row, and most games in a row without a win.</summary>
    public int BestRun { get; private init; }
    public int WorstRun { get; private init; }
    /// <summary>Now: wins in a row (above 0) or games without a win (below 0).</summary>
    public int CurrentRun { get; private init; }

    public static SpinStats From(GambleData data, DateTime? from, DateTime? to) => From(data, data.SpinGames(from, to).ToList());

    public static SpinStats From(GambleData data, IReadOnlyList<PokerGame> games)
    {
        var withPool = games.Where(g => g.Multiplier > 0).ToList();
        double? average = withPool.Count > 0 ? withPool.Average(g => g.Multiplier) : null;
        var shares = Poker.SpinPayouts.Shares(data.SpinGames(null, null));
        int best = 0, worst = 0, run = 0;
        foreach (var g in games)
        {
            run = g.IsWin ? (run > 0 ? run + 1 : 1) : (run < 0 ? run - 1 : -1);
            best = Math.Max(best, run);
            worst = Math.Max(worst, -run);
        }
        var sessions = games.Select(g => g.SessionId).Distinct().Select(id => data.All.FirstOrDefault(e => e.Id == id)).OfType<GambleEntry>().ToList();
        var tables = games.Select(g => data.SessionOf(g)?.Details.Tables).Where(t => t is > 0).Select(t => (double)t!.Value).ToList();
        return new SpinStats(data, games)
        {
            Wins = games.Count(g => g.IsWin),
            BuyIns = games.Sum(data.SpinBuyIn),
            Prizes = games.Sum(data.SpinPrize),
            AverageMultiplier = average,
            BiggestMultiplier = games.Count > 0 ? games.Max(g => g.Multiplier) : 0,
            BigPools = games.Count(g => g.Multiplier >= 10),
            NetWithoutBigPools = games.Where(g => g.Multiplier < 10).Sum(data.SpinProfit),
            LuckFreeNet = games.Sum(g => LuckFreePrize(data, g, average, shares) - data.SpinBuyIn(g)),
            Time = TimeSpan.FromMinutes(sessions.Sum(s => s.Status == GambleStatus.Running ? (DateTime.Now - s.Date).TotalMinutes : s.Minutes)),
            AverageTables = tables.Count > 0 ? tables.Average() : null,
            BestRun = best,
            WorstRun = worst,
            CurrentRun = run
        };
    }

    /// <summary>
    /// The average pool instead of the one drawn, shared out the way the site's pools are (a win gets it all when only
    /// winners are paid); a game without a known pool or place stays as it was.
    /// </summary>
    private static decimal LuckFreePrize(GambleData data, PokerGame g, double? average, double[] shares) =>
        average is > 0 and { } m && g.Multiplier > 0 && g.Position >= 1
            ? Math.Round(data.SpinBuyIn(g) * (decimal)(m * (g.Position <= shares.Length ? shares[g.Position - 1] : 0)), 2)
            : data.SpinPrize(g);

    /// <summary>The running total game by game, with the luck-free line dashed under it.</summary>
    public List<ProfitPoint> Curve(GambleData data)
    {
        var points = new List<ProfitPoint>();
        if (Games.Count == 0) return points;
        double total = 0, luckFree = 0;
        var shares = Poker.SpinPayouts.Shares(data.SpinGames(null, null));
        points.Add(new ProfitPoint(Games[0].PlayedAt, 0, AverageMultiplier != null ? 0 : null, "Start"));
        int n = 0;
        foreach (var g in Games)
        {
            n++;
            total += (double)data.SpinProfit(g);
            luckFree += (double)(LuckFreePrize(data, g, AverageMultiplier, shares) - data.SpinBuyIn(g));
            var label = $"Game {n} · {Format.DateAndTime(g.PlayedAt)} · {data.SpinExact(data.SpinBuyIn(g))} · {g.MultiplierText} · {g.PlaceText} · {data.SpinSigned(data.SpinProfit(g))}";
            points.Add(new ProfitPoint(g.PlayedAt, total, AverageMultiplier != null ? luckFree : null, label));
        }
        return points;
    }

    // ----- breakdowns -----

    /// <summary>Per prize pool: how often it came up, how often you won it, and what it paid.</summary>
    public List<GambleGroup> ByMultiplier(GambleData data)
    {
        var groups = Games.GroupBy(g => g.Multiplier).OrderBy(g => g.Key).ToList();
        int top = groups.Count == 0 ? 0 : groups.Max(g => g.Count());
        return groups.Select(g =>
        {
            int n = g.Count(), won = g.Count(x => x.IsWin);
            decimal net = g.Sum(data.SpinProfit);
            var name = g.Key > 0 ? Spins.Multiplier(g.Key) : "Not set";
            var detail = $"{n} game{(n == 1 ? "" : "s")} · {Share(n, Count)} of games · won {Share(won, n)}";
            return new GambleGroup(name, n, g.Sum(data.SpinBuyIn), net, data.SpinSigned(net), detail, top > 0 ? (double)n / top : 0);
        }).ToList();
    }

    public List<GambleGroup> ByBuyIn(GambleData data) => Group(data, g => data.SpinExact(Spins.RoundBuyIn(data.SpinBuyIn(g))), data.SpinBuyIn);

    public List<GambleGroup> ByFinish(GambleData data)
    {
        var groups = Games.GroupBy(g => g.Position).OrderBy(g => g.Key <= 0 ? int.MaxValue : g.Key).ToList();
        return groups.Select(g =>
        {
            int n = g.Count();
            decimal net = g.Sum(data.SpinProfit);
            return new GambleGroup(g.Key > 0 ? Spins.Place(g.Key) : "Not set", n, g.Sum(data.SpinBuyIn), net, data.SpinSigned(net),
                $"{n} game{(n == 1 ? "" : "s")} · {Share(n, Count)}", Count > 0 ? (double)n / Count : 0);
        }).ToList();
    }

    public List<GambleGroup> BySite(GambleData data) => Group(data, g => data.SessionOf(g)?.Venue is { Length: > 0 } v ? v.Trim() : "Not set", _ => 0);

    /// <summary>Does playing more tables at once cost you? Return per table count.</summary>
    public List<GambleGroup> ByTables(GambleData data) =>
        Group(data, g => data.SessionOf(g)?.Details.Tables is > 0 and { } t ? (t == 1 ? "1 table" : $"{t} tables") : "Not set",
            g => data.SessionOf(g)?.Details.Tables ?? 99);

    private List<GambleGroup> Group(GambleData data, Func<PokerGame, string> key, Func<PokerGame, decimal> order)
    {
        var groups = Games.GroupBy(key).OrderBy(g => g.Min(order)).ThenBy(g => g.Key).ToList();
        var rows = groups.Select(g =>
        {
            int n = g.Count(), won = g.Count(x => x.IsWin);
            decimal staked = g.Sum(data.SpinBuyIn), net = g.Sum(data.SpinProfit);
            var roi = staked > 0 ? $" · {GambleData.Pct((double)(net / staked))} return" : "";
            return new GambleGroup(g.Key, n, staked, net, data.SpinSigned(net), $"{n} game{(n == 1 ? "" : "s")} · won {Share(won, n)}{roi}", 0);
        }).ToList();
        var top = rows.Count == 0 ? 0 : rows.Max(r => Math.Abs(r.Net));
        return rows.Select(r => r with { Share = top > 0 ? (double)(Math.Abs(r.Net) / top) : 0 }).ToList();
    }

    public static string Share(int part, int whole) => whole <= 0 ? "—" : ((double)part / whole * 100).ToString("0", CultureInfo.CurrentCulture) + "%";

    public static string Percent(double? v) => v is { } x ? (x * 100).ToString(x < 0.1 ? "0.0" : "0", CultureInfo.CurrentCulture) + "%" : "—";
}
