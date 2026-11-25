using Satchel.Models;

namespace Satchel.Services.Poker;

/// <summary>An opponent: the games you shared, how they finished in them, how you did, and how they play (from the hands).</summary>
public sealed class OpponentStat
{
    public string Name { get; init; } = "";
    public string Country { get; set; } = "";
    public List<SpinRow> Games { get; } = [];
    public int TheirWins { get; set; }
    public int TheirSeconds { get; set; }
    public int TheirThirds { get; set; }
    /// <summary>Games where their place isn't known (they were still playing when you went out).</summary>
    public int TheirUnknown { get; set; }
    public decimal TheirPrizes { get; set; }
    /// <summary>Head to head: games where both places are known and you finished above them, or below.</summary>
    public int YouAbove { get; set; }
    public int YouBelow { get; set; }
    /// <summary>Heads-up at the end: the last two were you and them.</summary>
    public int HeadsUpWon { get; set; }
    public int HeadsUpLost { get; set; }
    /// <summary>Their counts from the hand histories (null without hands).</summary>
    public PlayerCounts? Hands { get; set; }
    public List<string> Shown { get; } = [];

    public int Count => Games.Count;
    public int YourWins => Games.Count(g => g.IsWin);
    public decimal YourNet => Games.Sum(g => g.Profit);
    public decimal YourBuyIns => Games.Sum(g => g.BuyIn);
    public decimal YourLuckFreeNet => Games.Sum(g => g.LuckFreeProfit);
    public double? YourWinRate => Count > 0 ? (double)YourWins / Count : null;
    public double? YourRoi => YourBuyIns > 0 ? (double)(YourNet / YourBuyIns) : null;
    public int TheirKnown => Count - TheirUnknown;
    /// <summary>How often they won the games you played together (only games with a known winner).</summary>
    public double? TheirWinRate => KnownWinner > 0 ? (double)TheirWins / KnownWinner : null;
    /// <summary>Games together whose winner is known.</summary>
    public int KnownWinner => Games.Count(g => g.Place == 1 || g.Game.Details.Players.Any(p => p.Place == 1));
    public DateTime First => Games.Count > 0 ? Games.Min(g => g.Start) : DateTime.MinValue;
    public DateTime Last => Games.Count > 0 ? Games.Max(g => g.Start) : DateTime.MinValue;
}

/// <summary>Players from one country: how many you met, how you did against them, how they finished, how they play.</summary>
public sealed class CountryStat
{
    public string Country { get; init; } = "";
    public string Code { get; init; } = "";
    public string Region { get; init; } = "";
    public HashSet<string> Players { get; } = new(StringComparer.Ordinal);
    /// <summary>Games with at least one of them.</summary>
    public List<SpinRow> Games { get; } = [];
    /// <summary>Each of them in each game (a game with two of them counts twice).</summary>
    public int Seats { get; set; }
    public int TheirWins { get; set; }
    public int TheirKnownGames { get; set; }
    public decimal TheirPrizes { get; set; }
    public int YouAbove { get; set; }
    public int YouBelow { get; set; }
    public PlayerCounts HandCounts { get; } = new();

    public int Count => Games.Count;
    public int YourWins => Games.Count(g => g.IsWin);
    public decimal YourNet => Games.Sum(g => g.Profit);
    public decimal YourBuyIns => Games.Sum(g => g.BuyIn);
    public decimal YourLuckFreeNet => Games.Sum(g => g.LuckFreeProfit);
    public double? YourWinRate => Count > 0 ? (double)YourWins / Count : null;
    public double? YourRoi => YourBuyIns > 0 ? (double)(YourNet / YourBuyIns) : null;
    /// <summary>How often one of them won a game (per seat: 1 in 3 is average at a three-player table).</summary>
    public double? TheirWinRate => TheirKnownGames > 0 ? (double)TheirWins / TheirKnownGames : null;
}

/// <summary>Your hands added up (from the hand histories of the games in the filter, or all of them).</summary>
public sealed class HeroHandStats
{
    public PlayerCounts Total { get; } = new();
    public Dictionary<string, PlayerCounts> ByPosition { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, PlayerCounts> ByDepth { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, CardCounts> ByCards { get; } = new(StringComparer.Ordinal);
    public List<AllInRecord> AllIns { get; } = [];
    public List<BigPot> Pots { get; } = [];
    public int Tournaments { get; set; }
    public int Hands => Total.Hands;
    /// <summary>Tournaments whose hands were read and whose result is known: how often you won them.</summary>
    public int WithResult { get; set; }
    public int WonWithResult { get; set; }
    /// <summary>
    /// The win rate your chips say you'd have without the all-in luck: in a winner-takes-all game a stack's chance to win
    /// is about its share of all the chips, so your average share after taking the luck out (≈ the chip-EV win rate).
    /// </summary>
    public double? ChipEvWinRate { get; set; }
    public double AverageStartStack { get; set; }
    public double AverageLevel { get; set; }
    public double AllInLuckBb { get; set; }
    /// <summary>First in / facing an all-in, by "depth|hand"; by blind level; showdowns by the hand made.</summary>
    public Dictionary<string, OpenCounts> Opens { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, CallCounts> Calls { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, PlayerCounts> ByLevel { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ShowdownCounts> Showdowns { get; } = new(StringComparer.Ordinal);
    /// <summary>Hand by hand, oldest first: when the tournament started, your chips won or lost, and the all-in luck in that hand.</summary>
    public List<(DateTime At, long Net, double Luck)> Chips { get; } = [];
}

/// <summary>
/// You and one opponent, head to head: the games you shared (from the summaries) and everything between you in the hands —
/// the chips that went between you, pots, showdowns, all-ins, how each answered the other — with their counts and yours
/// in the same games.
/// </summary>
public sealed class RivalStat
{
    public required OpponentStat Opponent { get; init; }
    public VersusCounts Versus { get; } = new();
    /// <summary>Their counts, and yours, in the tournaments you shared (from the hand histories).</summary>
    public PlayerCounts Them { get; } = new();
    public PlayerCounts You { get; } = new();
    /// <summary>Tournaments together with their hands read.</summary>
    public int Tournaments { get; set; }
    /// <summary>Hand by hand, oldest first: the tournament's start and the big blinds that went your way (above 0) or theirs.</summary>
    public List<(DateTime At, double NetBb)> Chips { get; } = [];
    /// <summary>Games where they went out first, and where you did (both places known).</summary>
    public int TheyOutFirst { get; set; }
    public int YouOutFirst { get; set; }
}

/// <summary>Opponents, countries and your hands, worked out from the games in a <see cref="SpinAnalysis"/>.</summary>
public static class SpinPeople
{
    public static List<OpponentStat> Opponents(SpinAnalysis a)
    {
        var map = new Dictionary<string, OpponentStat>(StringComparer.Ordinal);
        foreach (var r in a.Rows)
        {
            int heroPlace = r.Place;
            foreach (var p in r.Opponents)
            {
                if (!map.TryGetValue(p.Name, out var o)) map[p.Name] = o = new OpponentStat { Name = p.Name };
                if (p.Country.Length > 0) o.Country = p.Country;
                o.Games.Add(r);
                switch (p.Place)
                {
                    case 1: o.TheirWins++; break;
                    case 2: o.TheirSeconds++; break;
                    case 3: o.TheirThirds++; break;
                    default: o.TheirUnknown++; break;
                }
                o.TheirPrizes += p.Prize;
                if (heroPlace > 0)
                {
                    // still playing when you went out = finished above you
                    if (p.Place == 0 || p.Place < heroPlace) o.YouBelow++;
                    else if (p.Place > heroPlace) o.YouAbove++;
                }
                // heads-up at the end: you and they were first and second
                if ((heroPlace == 1 && p.Place == 2) || (heroPlace == 2 && p.Place == 1))
                {
                    if (heroPlace == 1) o.HeadsUpWon++; else o.HeadsUpLost++;
                }
                if (r.Hands?.Summary is { } s && s.Players.TryGetValue(p.Name, out var counts))
                {
                    o.Hands ??= new PlayerCounts();
                    o.Hands.Add(counts);
                    if (s.Shown.TryGetValue(p.Name, out var shown)) o.Shown.AddRange(shown);
                }
            }
        }
        return map.Values.OrderByDescending(o => o.Count).ThenBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>You and one opponent: <paramref name="o"/>'s games and the hands of them.</summary>
    public static RivalStat Rival(OpponentStat o)
    {
        var r = new RivalStat { Opponent = o };
        foreach (var row in o.Games.OrderBy(g => g.Start).ThenBy(g => g.Game.Id))
        {
            var them = row.Game.Details.Players.FirstOrDefault(p => p.Name == o.Name);
            int last = Math.Max(row.Players, row.Game.Details.Players.Count);
            if (last > 1 && row.Place == last && them is { Place: > 0 }) r.YouOutFirst++;
            if (last > 1 && them?.Place == last && row.Place > 0) r.TheyOutFirst++;
            if (row.Hands?.Summary is not { } s) continue;
            r.Tournaments++;
            if (s.Versus.TryGetValue(o.Name, out var v))
            {
                r.Versus.Add(v);
                foreach (var x in v.NetsBb) r.Chips.Add((s.First, x));
            }
            if (s.Players.TryGetValue(o.Name, out var c)) r.Them.Add(c);
            if (s.Hero.Length > 0 && s.Players.TryGetValue(s.Hero, out var mine)) r.You.Add(mine);
        }
        return r;
    }

    public static List<CountryStat> CountriesOf(SpinAnalysis a)
    {
        var map = new Dictionary<string, CountryStat>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in a.Rows)
        {
            foreach (var group in r.Opponents.GroupBy(p => p.Country.Length > 0 ? p.Country : "Not given", StringComparer.OrdinalIgnoreCase))
            {
                if (!map.TryGetValue(group.Key, out var c))
                    map[group.Key] = c = new CountryStat { Country = group.Key, Code = Countries.Code(group.Key == "Not given" ? "" : group.Key), Region = Countries.Region(group.Key == "Not given" ? "" : group.Key) };
                c.Games.Add(r);
                bool winnerKnown = r.Place == 1 || r.Game.Details.Players.Any(p => p.Place == 1);
                foreach (var p in group)
                {
                    c.Players.Add(p.Name);
                    c.Seats++;
                    c.TheirPrizes += p.Prize;
                    if (winnerKnown)
                    {
                        c.TheirKnownGames++;
                        if (p.Place == 1) c.TheirWins++;
                    }
                    if (r.Place > 0)
                    {
                        if (p.Place == 0 || p.Place < r.Place) c.YouBelow++;
                        else if (p.Place > r.Place) c.YouAbove++;
                    }
                    if (r.Hands?.Summary is { } s && s.Players.TryGetValue(p.Name, out var counts)) c.HandCounts.Add(counts);
                }
            }
        }
        return map.Values.OrderByDescending(c => c.Count).ThenBy(c => c.Country).ToList();
    }

    /// <summary>Countries added up by region.</summary>
    public static List<CountryStat> Regions(SpinAnalysis a)
    {
        var map = new Dictionary<string, CountryStat>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in a.Rows)
        {
            foreach (var group in r.Opponents.GroupBy(p => Countries.Region(p.Country)))
            {
                if (!map.TryGetValue(group.Key, out var c)) map[group.Key] = c = new CountryStat { Country = group.Key, Region = group.Key };
                c.Games.Add(r);
                bool winnerKnown = r.Place == 1 || r.Game.Details.Players.Any(p => p.Place == 1);
                foreach (var p in group)
                {
                    c.Players.Add(p.Name);
                    c.Seats++;
                    c.TheirPrizes += p.Prize;
                    if (winnerKnown)
                    {
                        c.TheirKnownGames++;
                        if (p.Place == 1) c.TheirWins++;
                    }
                    if (r.Place > 0)
                    {
                        if (p.Place == 0 || p.Place < r.Place) c.YouBelow++;
                        else if (p.Place > r.Place) c.YouAbove++;
                    }
                    if (r.Hands?.Summary is { } s && s.Players.TryGetValue(p.Name, out var counts)) c.HandCounts.Add(counts);
                }
            }
        }
        return map.Values.OrderByDescending(c => c.Count).ToList();
    }

    /// <summary>
    /// Your hands: from the games in the analysis that have hands, plus (when <paramref name="orphans"/> is given) hands
    /// whose tournament summary isn't in yet.
    /// </summary>
    public static HeroHandStats Hero(SpinAnalysis a, IEnumerable<HandSetInfo>? orphans = null)
    {
        var stats = new HeroHandStats();
        var sets = a.Rows.Where(r => r.Hands != null).Select(r => (Set: r.Hands!, Row: (SpinRow?)r)).ToList();
        if (orphans != null) sets.AddRange(orphans.Select(o => (Set: o, Row: (SpinRow?)null)));
        double evShares = 0;
        int evGames = 0;
        double starts = 0, levels = 0;
        foreach (var (set, row) in sets.OrderBy(x => x.Set.FirstAt))
        {
            var s = set.Summary;
            if (s.Hero.Length == 0 || !s.Players.TryGetValue(s.Hero, out var me)) continue;
            foreach (var (k, v) in s.HeroOpens)
            {
                if (!stats.Opens.TryGetValue(k, out var o)) stats.Opens[k] = o = new OpenCounts();
                o.Add(v);
            }
            foreach (var (k, v) in s.HeroCalls)
            {
                if (!stats.Calls.TryGetValue(k, out var o)) stats.Calls[k] = o = new CallCounts();
                o.Add(v);
            }
            foreach (var (k, v) in s.HeroByLevel) Add(stats.ByLevel, k, v);
            foreach (var (k, v) in s.HeroShowdowns)
            {
                if (!stats.Showdowns.TryGetValue(k, out var o)) stats.Showdowns[k] = o = new ShowdownCounts();
                o.Add(v);
            }
            for (int i = 0; i < s.HeroNets.Count; i++) stats.Chips.Add((set.FirstAt, s.HeroNets[i], i < s.HeroLucks.Count ? s.HeroLucks[i] : 0));
            stats.Tournaments++;
            stats.Total.Add(me);
            foreach (var (k, v) in s.HeroByPosition) Add(stats.ByPosition, k, v);
            foreach (var (k, v) in s.HeroByDepth) Add(stats.ByDepth, k, v);
            foreach (var (k, v) in s.HeroByCards)
            {
                if (!stats.ByCards.TryGetValue(k, out var c)) stats.ByCards[k] = c = new CardCounts();
                c.Add(v);
            }
            stats.AllIns.AddRange(s.AllIns);
            stats.Pots.AddRange(s.BigPots);
            starts += s.StartStack;
            levels += s.MaxLevel;
            stats.AllInLuckBb += s.AllIns.Sum(x => x.BigBlind > 0 ? x.Luck / x.BigBlind : 0);
            int place = row?.Place ?? s.HeroFinish;
            if (place > 0)
            {
                stats.WithResult++;
                if (place == 1) stats.WonWithResult++;
                // chips at the end without the all-in luck, as a share of all the chips in play
                int seats = Math.Max(2, row?.Players ?? s.Players.Count);
                double total = s.StartStack * seats;
                if (total > 0)
                {
                    double end = place == 1 ? total : 0;
                    double luck = s.AllIns.Sum(x => x.Luck);
                    double share = Math.Clamp((end - luck) / total, 0, 1);
                    evShares += share;
                    evGames++;
                }
            }
        }
        stats.ChipEvWinRate = evGames > 0 ? evShares / evGames : null;
        stats.AverageStartStack = stats.Tournaments > 0 ? starts / stats.Tournaments : 0;
        stats.AverageLevel = stats.Tournaments > 0 ? levels / stats.Tournaments : 0;
        stats.Pots.Sort((x, y) => y.Pot.CompareTo(x.Pot));
        return stats;
    }

    private static void Add(Dictionary<string, PlayerCounts> map, string key, PlayerCounts c)
    {
        if (!map.TryGetValue(key, out var total)) map[key] = total = new PlayerCounts();
        total.Add(c);
    }
}
