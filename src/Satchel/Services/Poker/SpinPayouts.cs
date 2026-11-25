using Satchel.Models;

namespace Satchel.Services.Poker;

/// <summary>A prize pool size the site's files showed shared with more than the winner, and how it was split (shares of the pool).</summary>
public sealed record SeenSplit(string Site, double Multiplier, int Games, double First, double Second, double Third);

/// <summary>
/// How prize pools are paid, as the site's own files show it. Most Spin &amp; Go pools go to the winner alone; bigger ones
/// are shared (a $1 PokerStars game paid 80% / 20% at 10×). Read from imported games whose every place is known.
/// </summary>
public static class SpinPayouts
{
    /// <summary>Places a share is kept for (Spin &amp; Go Max has up to eight players).</summary>
    public const int MaxPlaces = 8;

    /// <summary>
    /// The shares start from 100 games whose pools went to the winner alone (100 × 2.76 buy-ins of prize money), so one
    /// big shared pool among a few games doesn't swing them; with hundreds of games, what the files show takes over.
    /// </summary>
    public const double PriorPool = 276;

    /// <summary>Imported games whose every player has a place (the summary was saved after the end).</summary>
    private static IEnumerable<PokerGame> Complete(IEnumerable<PokerGame> games) =>
        games.Where(g => g.IsImported && g.BuyIn > 0 && g.Multiplier > 0 && g.Details.Players.Count >= 2 && g.Details.Players.All(p => p.Place > 0));

    /// <summary>
    /// The share of all the prize money that went to each place (index 0 = 1st), over games with every place known (and
    /// <see cref="PriorPool"/>) — so the average pool can be shared out the way the site shares its pools. [1, 0, 0…]
    /// when no pool was shared.
    /// </summary>
    public static double[] Shares(IEnumerable<PokerGame> games)
    {
        var sums = new double[MaxPlaces];
        sums[0] = PriorPool;
        double total = PriorPool;
        foreach (var g in Complete(games))
            foreach (var p in g.Details.Players)
            {
                if (p.Place is < 1 or > MaxPlaces || p.Prize <= 0) continue;
                double part = (double)(p.Prize / g.BuyIn);
                sums[p.Place - 1] += part;
                total += part;
            }
        return [.. sums.Select(x => x / total)];
    }

    /// <summary>Whether any pool was shared (a place after the first was paid).</summary>
    public static bool AnyShared(double[] shares) => shares.Skip(1).Any(s => s > 0);

    /// <summary>Pool sizes that paid more than the winner, per site, with the split.</summary>
    public static List<SeenSplit> Seen(IEnumerable<PokerGame> games)
    {
        var list = new List<SeenSplit>();
        foreach (var group in Complete(games).GroupBy(g => (g.Site, Multiplier: Math.Round(g.Multiplier, 1))))
        {
            var shared = group.Where(g => g.Details.Players.Count(p => p.Prize > 0) > 1).ToList();
            if (shared.Count == 0) continue;
            double Share(int place) => shared.Average(g =>
            {
                var pool = g.Details.Players.Sum(p => p.Prize);
                return pool > 0 ? (double)(g.Details.Players.Where(p => p.Place == place).Sum(p => p.Prize) / pool) : 0;
            });
            list.Add(new SeenSplit(group.Key.Site, group.Key.Multiplier, shared.Count, Share(1), Share(2), Share(3)));
        }
        return [.. list.OrderBy(s => s.Site, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Multiplier)];
    }

    /// <summary>
    /// The pay table to log a game with: your own when it has shared pools; otherwise one made from the shared pools the
    /// site's files showed (each pool size seen shared, from there up — the site's first, then any site's).
    /// </summary>
    public static SpinPayTable? TableFor(GambleData data, string? site)
    {
        var own = data.Settings.PayTableFor(site);
        if (own is { Splits.Count: > 0 }) return own;
        var seen = Seen(data.SpinGames(null, null));
        var name = site?.Trim() ?? "";
        var mine = seen.Where(s => name.Length > 0 && string.Equals(s.Site, name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (mine.Count == 0) mine = seen;
        if (mine.Count == 0) return own;
        var splits = mine.GroupBy(s => s.Multiplier).Select(g => g.OrderByDescending(s => s.Games).First())
            .Select(s => new SpinSplit
            {
                FromMultiplier = s.Multiplier,
                First = Math.Round(s.First * 100, 1),
                Second = Math.Round(s.Second * 100, 1),
                Third = Math.Round(s.Third * 100, 1)
            }).ToList();
        return new SpinPayTable { Site = own?.Site ?? name, FeePercent = own?.FeePercent ?? 0, Splits = splits };
    }
}
