using System.Globalization;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services.Poker;

/// <summary>A moment in a bankroll's life: its balance then, and what changed it.</summary>
public sealed record BankrollPoint(DateTime At, decimal Balance, decimal WithoutWithdrawals, string Label, int Kind)
{
    public const int Start = 0, Game = 1, Move = 2;
}

/// <summary>A month of a bankroll: what went in and out, the games' result, and the balance at its end.</summary>
public sealed record BankrollMonth(DateTime Month, decimal In, decimal Out, decimal Bonuses, decimal Results, int Games, decimal EndBalance);

/// <summary>
/// A bankroll worked out (1.4.9): it starts with an amount; every game (prize − buy-in), deposit, withdrawal, bonus and
/// correction moves it. Amounts are in the bankroll's currency (games in another currency are converted with the day's rate).
/// A withdrawal counts as out as soon as it's asked for (the money has left the site), even while it's on its way.
/// </summary>
public sealed class BankrollState
{
    public required SpinBankroll Bankroll { get; init; }
    public string Currency { get; init; } = "USD";
    public decimal Start { get; init; }
    public decimal Deposits { get; init; }
    public decimal DepositFees { get; init; }
    /// <summary>What left the bankroll (asked for), and what it cost to move.</summary>
    public decimal Withdrawals { get; init; }
    public decimal WithdrawalFees { get; init; }
    public decimal Pending { get; init; }
    public int PendingCount { get; init; }
    public decimal Bonuses { get; init; }
    public decimal Adjustments { get; init; }
    /// <summary>Prizes − buy-ins of every game in the bankroll.</summary>
    public decimal Results { get; init; }
    public int Games { get; init; }
    public decimal Balance => Start + Deposits - Withdrawals + Bonuses + Adjustments + Results;
    /// <summary>What you've had out beyond what you put in (fees off): above 0, the bankroll paid you.</summary>
    public decimal CashedProfit => Withdrawals - WithdrawalFees - Deposits - DepositFees - Start;
    public decimal TodayResult { get; init; }
    public int TodayGames { get; init; }
    public DateTime? FirstGame { get; init; }
    public DateTime? LastGame { get; init; }
    public DateTime? LastMove { get; init; }
    /// <summary>The buy-in most played lately (the last 100 games), as people say it ($1).</summary>
    public decimal Level { get; init; }
    public IReadOnlyList<BankrollPoint> Timeline { get; init; } = [];
    public IReadOnlyList<SpinBankrollMove> Moves { get; init; } = [];
    public IReadOnlyList<SpinRow> Rows { get; init; } = [];

    /// <summary>How many buy-ins of <see cref="Level"/> the balance holds.</summary>
    public double? BuyIns => Level > 0 ? (double)(Balance / Level) : null;

    public double? GoalProgress => Bankroll.Goal is > 0 and { } g ? (double)Math.Clamp(Balance / g, 0, 1) : null;
}

/// <summary>A buy-in level and what the bankroll says about it (the rule: so many buy-ins to play it).</summary>
public sealed record BankrollLevel(decimal BuyIn, double BuyIns, string Status, int Tone, decimal Needed);

/// <summary>What many runs of your own results say could happen next (a bootstrap from your games).</summary>
public sealed record BankrollOutlook(int Games, double ChanceUp, double ChanceBroke, decimal MedianEnd, decimal LowEnd, decimal HighEnd,
    decimal TypicalDownswing, decimal BadDownswing, double? RiskOfRuin, string Note);

public static class SpinBankrolls
{
    public static BankrollState Of(GambleData data, SpinBankroll b, IReadOnlyList<SpinRow>? rows = null)
    {
        var currency = data.BankrollCurrency(b);
        // The bankroll's games, in its currency (the analysis rows, when given, are in it already).
        rows ??= SpinAnalysis.Build(data, new SpinFilter(Bankroll: b.Id, Currency: currency)).Rows;
        var moves = data.MovesOf(b.Id).OrderBy(m => m.Date).ThenBy(m => m.Id).ToList();
        decimal deposits = 0, depositFees = 0, withdrawals = 0, withdrawalFees = 0, bonuses = 0, adjustments = 0, pending = 0;
        int pendingCount = 0;
        foreach (var m in moves)
        {
            switch (m.Kind)
            {
                case BankrollMoveKind.Deposit: deposits += Math.Abs(m.Amount); depositFees += m.Fee; break;
                case BankrollMoveKind.Withdrawal:
                    withdrawals += Math.Abs(m.Amount);
                    withdrawalFees += m.Fee;
                    if (m.IsPending) { pending += Math.Abs(m.Amount); pendingCount++; }
                    break;
                case BankrollMoveKind.Bonus: bonuses += Math.Abs(m.Amount); break;
                default: adjustments += m.Amount; break;
            }
        }
        var today = DateTime.Today;
        var ordered = rows.OrderBy(r => r.End).ThenBy(r => r.Game.Id).ToList();
        var level = LevelOf(ordered);
        // The timeline: the start, then games and moves in time order.
        var events = new List<(DateTime At, decimal Change, bool Withdrawal, string Label, int Kind)>();
        foreach (var r in ordered)
            events.Add((r.End, r.Profit, false, $"{Spins.Multiplier(r.Multiplier)} · {Spins.Place(r.Place)} · {Amounts.Signed(r.Profit, currency)}", BankrollPoint.Game));
        foreach (var m in moves)
            events.Add((m.Date, m.Change, m.Kind == BankrollMoveKind.Withdrawal, $"{SpinBankrollMove.KindName(m.Kind)} {Amounts.Signed(m.Change, currency)}"
                + (m.Method.Length > 0 ? " · " + m.Method : "") + (m.IsPending ? " · on its way" : ""), BankrollPoint.Move));
        events = events.OrderBy(e => e.At).ThenBy(e => e.Kind).ToList();
        var startAt = events.Count > 0 && events[0].At < b.StartedAt ? events[0].At : b.StartedAt;
        var timeline = new List<BankrollPoint> { new(startAt, b.Start, b.Start, $"Start · {Amounts.Exact(b.Start, currency)}", BankrollPoint.Start) };
        decimal balance = b.Start, taken = 0;
        foreach (var e in events)
        {
            balance += e.Change;
            if (e.Withdrawal) taken -= e.Change;
            timeline.Add(new BankrollPoint(e.At, balance, balance + taken, $"{Format.Date(e.At)} {e.At:HH:mm} · {e.Label}", e.Kind));
        }
        return new BankrollState
        {
            Bankroll = b,
            Currency = currency,
            Start = b.Start,
            Deposits = deposits,
            DepositFees = depositFees,
            Withdrawals = withdrawals,
            WithdrawalFees = withdrawalFees,
            Pending = pending,
            PendingCount = pendingCount,
            Bonuses = bonuses,
            Adjustments = adjustments,
            Results = ordered.Sum(r => r.Profit),
            Games = ordered.Count,
            TodayResult = ordered.Where(r => r.End >= today).Sum(r => r.Profit),
            TodayGames = ordered.Count(r => r.End >= today),
            FirstGame = ordered.Count > 0 ? ordered[0].Start : null,
            LastGame = ordered.Count > 0 ? ordered[^1].End : null,
            LastMove = moves.Count > 0 ? moves[^1].Date : null,
            Level = level,
            Timeline = timeline,
            Moves = moves,
            Rows = ordered
        };
    }

    /// <summary>Every bankroll worked out, with one analysis per currency (not one per bankroll).</summary>
    public static Dictionary<int, BankrollState> All(GambleData data)
    {
        var map = new Dictionary<int, BankrollState>();
        foreach (var group in data.Bankrolls.GroupBy(b => data.BankrollCurrency(b), StringComparer.OrdinalIgnoreCase))
        {
            var rows = SpinAnalysis.Build(data, new SpinFilter(Currency: group.Key)).Everything.ToLookup(r => r.BankrollId);
            foreach (var b in group) map[b.Id] = Of(data, b, rows[b.Id].ToList());
        }
        return map;
    }

    /// <summary>The buy-in played most in the last 100 games (0 without games).</summary>
    public static decimal LevelOf(IReadOnlyList<SpinRow> ordered) =>
        ordered.Count == 0 ? 0 : ordered.Skip(Math.Max(0, ordered.Count - 100)).GroupBy(r => r.Level).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).First().Key;

    /// <summary>Month by month, newest first.</summary>
    public static List<BankrollMonth> Months(BankrollState s)
    {
        var months = new SortedDictionary<DateTime, (decimal In, decimal Out, decimal Bonus, decimal Results, int Games)>();
        static DateTime M(DateTime d) => new(d.Year, d.Month, 1);
        foreach (var r in s.Rows)
        {
            var k = M(r.End);
            var v = months.GetValueOrDefault(k);
            months[k] = (v.In, v.Out, v.Bonus, v.Results + r.Profit, v.Games + 1);
        }
        foreach (var m in s.Moves)
        {
            var k = M(m.Date);
            var v = months.GetValueOrDefault(k);
            months[k] = m.Kind switch
            {
                BankrollMoveKind.Deposit => (v.In + Math.Abs(m.Amount), v.Out, v.Bonus, v.Results, v.Games),
                BankrollMoveKind.Withdrawal => (v.In, v.Out + Math.Abs(m.Amount), v.Bonus, v.Results, v.Games),
                BankrollMoveKind.Bonus => (v.In, v.Out, v.Bonus + Math.Abs(m.Amount), v.Results, v.Games),
                _ => (v.In, v.Out, v.Bonus + m.Amount, v.Results, v.Games)
            };
        }
        var list = new List<BankrollMonth>();
        decimal balance = s.Start;
        foreach (var (month, v) in months)
        {
            balance += v.In - v.Out + v.Bonus + v.Results;
            list.Add(new BankrollMonth(month, v.In, v.Out, v.Bonus, v.Results, v.Games, balance));
        }
        list.Reverse();
        return list;
    }

    /// <summary>The usual buy-ins and what the bankroll rule says about each (play / a shot / too risky).</summary>
    public static List<BankrollLevel> Ladder(BankrollState s)
    {
        int rule = s.Bankroll.Rule;
        var levels = Spins.BuyIns.Concat(s.Rows.Select(r => r.Level)).Where(l => l > 0).Distinct().OrderBy(l => l).ToList();
        var list = new List<BankrollLevel>();
        foreach (var l in levels)
        {
            double buyIns = (double)(s.Balance / l);
            var (status, tone) = buyIns >= rule ? ("Comfortable", 1) : buyIns >= rule * 0.5 ? ("A shot at it", 0) : ("Too risky", -1);
            list.Add(new BankrollLevel(l, buyIns, status, tone, Math.Max(0, l * rule - s.Balance)));
        }
        return list;
    }

    /// <summary>
    /// Many runs of the next <paramref name="games"/> games, each game drawn from your own results at your level (so the
    /// prize pools and your win rate are as they've been): the chance to be up, to lose the whole balance, the spread of the
    /// end, and the downswings to expect. Seeded, so the same games give the same answer. Null with fewer than 50 games.
    /// </summary>
    public static BankrollOutlook? Outlook(BankrollState s, int games = 1000, int runs = 2000)
    {
        var level = s.Level;
        var pool = s.Rows.Where(r => level <= 0 || r.Level == level).Select(r => (double)r.Profit).ToArray();
        if (pool.Length < 50) pool = s.Rows.Select(r => (double)r.Profit).ToArray();
        if (pool.Length < 50) return null;
        var rng = new Random(pool.Length * 7919 + games);
        double start = (double)Math.Max(0, s.Balance);
        var ends = new double[runs];
        var downs = new double[runs];
        int up = 0, broke = 0;
        for (int run = 0; run < runs; run++)
        {
            double money = start, peak = start, worst = 0;
            bool out_ = false;
            for (int i = 0; i < games; i++)
            {
                money += pool[rng.Next(pool.Length)];
                if (money > peak) peak = money;
                if (peak - money > worst) worst = peak - money;
                if (money <= 0) { out_ = true; break; }
            }
            if (out_) broke++;
            if (money > start) up++;
            ends[run] = out_ ? 0 : money;
            downs[run] = worst;
        }
        Array.Sort(ends);
        Array.Sort(downs);
        double mean = pool.Average(), sd = Math.Sqrt(pool.Sum(x => (x - mean) * (x - mean)) / (pool.Length - 1));
        // The textbook figure for a long run (a drift with spread): e^(−2 × mean × balance ÷ spread²); 100% with no edge.
        double? ror = sd > 0 ? (mean <= 0 ? 1 : Math.Min(1, Math.Exp(-2 * mean * start / (sd * sd)))) : null;
        var note = mean <= 0
            ? "Your results so far lose a little each game on average, so over a long run the balance drifts down — the runs show how fast."
            : "Drawn from your own games, so it's only as good as how many there are; a few big pools can make it look rosier than it is.";
        return new BankrollOutlook(games, (double)up / runs, (double)broke / runs, (decimal)Math.Round(ends[runs / 2], 2), (decimal)Math.Round(ends[runs / 20], 2),
            (decimal)Math.Round(ends[runs - 1 - runs / 20], 2), (decimal)Math.Round(downs[runs / 2], 2), (decimal)Math.Round(downs[runs - 1 - runs / 20], 2), ror, note);
    }

    public static string Money(decimal v, string currency) => Amounts.Exact(v, currency);

    public static string BuyInsText(double? n) => n is { } v ? v.ToString(v >= 100 ? "#,0" : "0.#", CultureInfo.CurrentCulture) + " buy-ins" : "—";
}
