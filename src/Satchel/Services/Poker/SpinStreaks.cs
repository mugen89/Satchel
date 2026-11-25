using Satchel.Models;

namespace Satchel.Services.Poker;

/// <summary>A run of games in a row: all won, or all without a win.</summary>
public sealed record SpinRun(bool Wins, IReadOnlyList<SpinRow> Games, decimal Net)
{
    public int Length => Games.Count;
    public DateTime Start => Games[0].Start;
    public DateTime End => Games[^1].End;
    /// <summary>The run goes on to the last game (it's the one going now).</summary>
    public bool IsCurrent { get; init; }
}

/// <summary>A stretch of games for the money: the best run up, the worst run down, the longest wait for a new high.</summary>
public sealed record SpinStretch(int From, int To, decimal Net, DateTime Start, DateTime End)
{
    public int Games => To - From + 1;
}

/// <summary>A run of days in a row with a result (won money / lost money).</summary>
public sealed record SpinDayRun(bool Up, DateTime From, DateTime To, int Days, decimal Net, int Games, bool IsCurrent);

/// <summary>How often runs of a length happen: yours against what your win rate would give by chance.</summary>
public sealed record SpinRunCount(int Length, int Yours, double Expected);

/// <summary>Games since something last happened (a win, a big pool), and the longest wait for it.</summary>
public sealed record SpinDrought(string Title, int Since, DateTime? LastAt, int Longest, int Times, double? Expected);

/// <summary>
/// Streaks and swings (1.4.9): wins in a row and games without a win, what's normal at your win rate (how long the longest
/// run gets by chance, how often a run of each length turns up), the best and worst stretches for the money, the longest
/// wait for a new high, winning and losing days in a row, and the waits for a win or a big pool.
/// </summary>
public sealed class SpinStreaks
{
    private SpinStreaks() { }

    public IReadOnlyList<SpinRow> Games { get; private init; } = [];
    public IReadOnlyList<SpinRun> Runs { get; private init; } = [];
    public SpinRun? Current { get; private init; }
    public double WinRate { get; private init; }
    /// <summary>The longest run you'd expect by chance with your win rate over these games.</summary>
    public double ExpectedLongestWins { get; private init; }
    public double ExpectedLongestLosses { get; private init; }
    public SpinStretch? BestStretch { get; private init; }
    public SpinStretch? WorstStretch { get; private init; }
    /// <summary>The biggest drop from a high (games from the high to the low).</summary>
    public SpinStretch? Drawdown { get; private init; }
    /// <summary>The longest wait for a new high (games from a high until it was passed, or until now).</summary>
    public SpinStretch? LongestFlat { get; private init; }
    /// <summary>How far below the best total you are now, and since how many games.</summary>
    public decimal BelowHigh { get; private init; }
    public int GamesSinceHigh { get; private init; }
    public IReadOnlyList<SpinDayRun> DayRuns { get; private init; } = [];
    public IReadOnlyList<SpinDrought> Droughts { get; private init; } = [];

    public IEnumerable<SpinRun> WinRuns => Runs.Where(r => r.Wins);
    public IEnumerable<SpinRun> LossRuns => Runs.Where(r => !r.Wins);
    public int LongestWins => WinRuns.Select(r => r.Length).DefaultIfEmpty(0).Max();
    public int LongestLosses => LossRuns.Select(r => r.Length).DefaultIfEmpty(0).Max();

    public static SpinStreaks Of(IReadOnlyList<SpinRow> rows)
    {
        var games = rows.OrderBy(r => r.End).ThenBy(r => r.Game.Id).ToList();
        int n = games.Count;
        var runs = new List<SpinRun>();
        int i = 0;
        while (i < n)
        {
            bool win = games[i].IsWin;
            int j = i;
            while (j + 1 < n && games[j + 1].IsWin == win) j++;
            var list = games.GetRange(i, j - i + 1);
            runs.Add(new SpinRun(win, list, list.Sum(r => r.Profit)) { IsCurrent = j == n - 1 });
            i = j + 1;
        }
        double p = n > 0 ? (double)games.Count(r => r.IsWin) / n : 0;
        // the money: best and worst stretches (most made / lost in a row of games), the drop from a high, the wait for a new one
        SpinStretch? best = null, worst = null, down = null, flat = null;
        if (n > 0)
        {
            decimal run = 0, runLow = 0;
            int runFrom = 0, lowFrom = 0;
            decimal bestNet = decimal.MinValue, worstNet = decimal.MaxValue;
            for (int k = 0; k < n; k++)
            {
                var v = games[k].Profit;
                if (run <= 0) { run = v; runFrom = k; } else run += v;
                if (run > bestNet) { bestNet = run; best = new SpinStretch(runFrom, k, run, games[runFrom].Start, games[k].End); }
                if (runLow >= 0) { runLow = v; lowFrom = k; } else runLow += v;
                if (runLow < worstNet) { worstNet = runLow; worst = new SpinStretch(lowFrom, k, runLow, games[lowFrom].Start, games[k].End); }
            }
            decimal total = 0, peak = 0;
            int peakAt = -1;
            decimal maxDown = 0;
            int longestFlat = 0;
            for (int k = 0; k < n; k++)
            {
                total += games[k].Profit;
                if (total > peak)
                {
                    int wait = k - (peakAt + 1);
                    if (wait > longestFlat && peakAt >= 0) { longestFlat = wait; flat = new SpinStretch(peakAt + 1, k - 1, 0, games[peakAt + 1].Start, games[Math.Max(peakAt + 1, k - 1)].End); }
                    peak = total;
                    peakAt = k;
                }
                if (peak - total > maxDown)
                {
                    maxDown = peak - total;
                    int from = Math.Max(0, peakAt + 1);
                    down = new SpinStretch(from, k, -(peak - total), games[from].Start, games[k].End);
                }
            }
            // still waiting for a new high at the end
            int tail = n - 1 - peakAt;
            if (tail > longestFlat && tail > 0) flat = new SpinStretch(peakAt + 1, n - 1, 0, games[peakAt + 1].Start, games[n - 1].End);
            var result = new SpinStreaks
            {
                Games = games, Runs = runs, Current = runs.LastOrDefault(), WinRate = p,
                ExpectedLongestWins = ExpectedLongest(n, p), ExpectedLongestLosses = ExpectedLongest(n, 1 - p),
                BestStretch = best, WorstStretch = worst, Drawdown = down, LongestFlat = flat,
                BelowHigh = peak - total, GamesSinceHigh = tail,
                DayRuns = DaysInARow(games), Droughts = WaitsFor(games, p)
            };
            return result;
        }
        return new SpinStreaks { Games = games, Runs = runs, WinRate = p };
    }

    /// <summary>
    /// The longest run you'd expect by chance in <paramref name="n"/> tries that each come off with chance <paramref name="q"/>:
    /// about log(n·(1−q)) ÷ log(1/q) (the classic longest-run result).
    /// </summary>
    public static double ExpectedLongest(int n, double q)
    {
        if (n <= 0 || q <= 0) return 0;
        if (q >= 1) return n;
        double x = n * (1 - q);
        return x <= 1 ? 1 : Math.Log(x) / Math.Log(1 / q);
    }

    /// <summary>
    /// How many runs of each length you had, and how many your win rate would give by chance: about n·(1−q)²·q^k runs of
    /// exactly k (runs at the very start or end are counted once too).
    /// </summary>
    public IReadOnlyList<SpinRunCount> Counts(bool wins)
    {
        int n = Games.Count;
        double q = wins ? WinRate : 1 - WinRate;
        var mine = Runs.Where(r => r.Wins == wins).GroupBy(r => r.Length).ToDictionary(g => g.Key, g => g.Count());
        int longest = Math.Max(mine.Keys.DefaultIfEmpty(0).Max(), (int)Math.Ceiling(wins ? ExpectedLongestWins : ExpectedLongestLosses));
        var list = new List<SpinRunCount>();
        for (int k = 1; k <= Math.Max(1, longest); k++)
        {
            double expected = n <= 0 || q <= 0 ? 0 : n * Math.Pow(1 - q, 2) * Math.Pow(q, k);
            list.Add(new SpinRunCount(k, mine.GetValueOrDefault(k), expected));
        }
        return list;
    }

    /// <summary>The chance of a run at least <paramref name="k"/> long somewhere in <paramref name="n"/> games (by chance).</summary>
    public static double ChanceOfRun(int n, double q, int k)
    {
        if (k <= 0) return 1;
        if (n < k || q <= 0) return 0;
        if (q >= 1) return 1;
        // the chance that no run of k happens, by a small recurrence over the games (exact)
        var noRun = new double[k];
        noRun[0] = 1; // ends with a run of 0
        for (int i = 0; i < n; i++)
        {
            var next = new double[k];
            double sum = 0;
            for (int j = 0; j < k; j++) sum += noRun[j];
            next[0] = sum * (1 - q);
            for (int j = 1; j < k; j++) next[j] = noRun[j - 1] * q;
            noRun = next;
        }
        return Math.Clamp(1 - noRun.Sum(), 0, 1);
    }

    private static List<SpinDayRun> DaysInARow(List<SpinRow> games)
    {
        var days = games.GroupBy(r => r.Start.Date).OrderBy(g => g.Key).Select(g => (Day: g.Key, Net: g.Sum(r => r.Profit), Games: g.Count())).ToList();
        var list = new List<SpinDayRun>();
        int i = 0;
        while (i < days.Count)
        {
            int sign = Math.Sign(days[i].Net);
            int j = i;
            while (j + 1 < days.Count && Math.Sign(days[j + 1].Net) == sign) j++;
            // An even day (net exactly 0) is neither, as in Days: it ends a run of winning or losing days.
            if (sign != 0)
            {
                var part = days.GetRange(i, j - i + 1);
                list.Add(new SpinDayRun(sign > 0, part[0].Day, part[^1].Day, part.Count, part.Sum(d => d.Net), part.Sum(d => d.Games), j == days.Count - 1));
            }
            i = j + 1;
        }
        return list;
    }

    private static List<SpinDrought> WaitsFor(List<SpinRow> games, double winRate)
    {
        var list = new List<SpinDrought>();
        void Add(string title, Func<SpinRow, bool> hit)
        {
            int since = 0, longest = 0, gap = 0, times = 0;
            DateTime? last = null;
            foreach (var r in games)
            {
                if (hit(r)) { times++; longest = Math.Max(longest, gap); gap = 0; last = r.End; }
                else gap++;
            }
            since = gap;
            longest = Math.Max(longest, gap);
            double share = games.Count > 0 ? (double)times / games.Count : 0;
            list.Add(new SpinDrought(title, since, last, longest, times, share > 0 ? 1 / share : null));
        }
        Add("A win", r => r.IsWin);
        Add("A pool of 5× or more", r => r.Multiplier >= 5);
        Add("A pool of 10× or more", r => r.Multiplier >= 10);
        Add("Winning a 5×+ pool", r => r.IsWin && r.Multiplier >= 5);
        Add("Winning a 10×+ pool", r => r.IsWin && r.Multiplier >= 10);
        Add("A pool of 25× or more", r => r.Multiplier >= 25);
        return list;
    }
}
