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

/// <summary>A group of Spin &amp; Go views in the switcher ("Results": Overview, Bankroll, Days…).</summary>
public sealed record SpinViewGroup(string Title, IReadOnlyList<Choice<string>> Views);

// ===================== the bankroll strip (1.4.9) =====================

/// <summary>A card in the bankroll strip at the top of Spin &amp; Go: every bankroll, or one — its balance and today.</summary>
public sealed class SpinBankrollCard
{
    public int Id { get; init; }
    public SpinBankroll? Bankroll { get; init; }
    public string Name { get; init; } = "";
    public string Site { get; init; } = "";
    public string Color { get; init; } = "orange";
    public string BalanceText { get; init; } = "";
    public string Caption { get; init; } = "";
    public int Tone { get; init; }
    public bool IsSelected { get; init; }
    public bool IsAll => Id == 0;
    public bool IsClosed { get; init; }
    public bool IsPrivate => Bankroll?.IsPrivate ?? false;
    public double Goal { get; init; } = -1;
    public bool HasGoal => Goal >= 0;
    public string Glyph => IsAll ? Glyphs.Grid9 : Glyphs.Bank;
    public bool IsUp => Tone > 0;
    public bool IsDown => Tone < 0;
}

/// <summary>A small helper for the time at the tables: the length of the union of the games' times (several tables count once).</summary>
public static class SpinTime
{
    public static double TableMinutes(IEnumerable<SpinRow> rows)
    {
        double total = 0;
        DateTime? from = null, to = null;
        foreach (var r in rows.OrderBy(r => r.Start))
        {
            if (from == null) { from = r.Start; to = r.End; continue; }
            if (r.Start <= to) { if (r.End > to) to = r.End; }
            else { total += (to!.Value - from.Value).TotalMinutes; from = r.Start; to = r.End; }
        }
        if (from != null) total += (to!.Value - from.Value).TotalMinutes;
        return total;
    }
}

// ===================== Bankroll =====================

/// <summary>
/// Spin &amp; Go → Bankroll (1.4.9): the bankroll's balance and what made it — the start, deposits, withdrawals (and those on
/// their way), bonuses, corrections and the games; the balance over time; month by month; how many buy-ins it holds at each
/// level against your rule; and what your own results say about the next thousand games. With every bankroll shown: all of
/// them side by side.
/// </summary>
public sealed partial class SpinBankrollPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    public override string Key => "bankroll";
    public override string Title => "Bankroll";
    public override string Glyph => Glyphs.Bank;

    [ObservableProperty] private bool _isAll = true;
    [ObservableProperty] private SpinBankroll? _bankroll;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _color = "orange";
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<ProfitPoint> _points = [];
    [ObservableProperty] private string _currency = "USD";
    [ObservableProperty] private string _chartNote = "";
    [ObservableProperty] private StatTable _moves = new();
    [ObservableProperty] private StatTable _months = new();
    [ObservableProperty] private StatTable _ladder = new();
    [ObservableProperty] private StatTable _bankrolls = new();
    [ObservableProperty] private IReadOnlyList<MoneyStat> _outlookTiles = [];
    [ObservableProperty] private string _outlookNote = "";
    [ObservableProperty] private bool _hasBankrolls;

    public bool HasOutlook => OutlookTiles.Count > 0;
    public bool HasChart => Points.Count > 1;
    public bool IsOne => !IsAll;
    partial void OnOutlookTilesChanged(IReadOnlyList<MoneyStat> value) => OnPropertyChanged(nameof(HasOutlook));
    partial void OnPointsChanged(IReadOnlyList<ProfitPoint> value) => OnPropertyChanged(nameof(HasChart));
    partial void OnIsAllChanged(bool value) => OnPropertyChanged(nameof(IsOne));

    [RelayCommand] private Task Deposit() => Owner.Owner.AddMoveAsync(Bankroll, BankrollMoveKind.Deposit);
    [RelayCommand] private Task Withdraw() => Owner.Owner.AddMoveAsync(Bankroll, BankrollMoveKind.Withdrawal);
    [RelayCommand] private Task Bonus() => Owner.Owner.AddMoveAsync(Bankroll, BankrollMoveKind.Bonus);
    [RelayCommand] private Task SetBalance() => Owner.Owner.SetBalanceAsync(Bankroll);
    [RelayCommand] private Task Edit() => Bankroll == null ? Task.CompletedTask : Owner.Owner.EditBankrollAsync(Bankroll);
    [RelayCommand] private Task NewBankroll() => Owner.Owner.NewBankrollAsync();

    /// <summary>A row: a move opens to change it; a bankroll (every-bankroll table) is shown.</summary>
    [RelayCommand]
    private async Task Open(object? tag)
    {
        switch (tag)
        {
            case SpinBankrollMove m: await Owner.Owner.EditMoveAsync(m); break;
            case SpinBankroll b: Owner.Bankroll = b.Id; break;
            case SpinRow r: Owner.ShowGame(r); break;
        }
    }

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        var states = Owner.States;
        HasBankrolls = data.Bankrolls.Count > 0;
        IsEmpty = !HasBankrolls;
        var b = data.BankrollById(Owner.Bankroll);
        Bankroll = b;
        IsAll = b == null;
        if (b != null && states.TryGetValue(b.Id, out var s)) One(s, data);
        else Everything(states, data);
    }

    private void One(BankrollState s, GambleData data)
    {
        var b = s.Bankroll;
        var c = s.Currency;
        string M(decimal v) => Amounts.Exact(v, c);
        string S(decimal v) => v == 0 ? Amounts.Exact(0, c) : Amounts.Signed(v, c);
        Name = b.DisplayName;
        Color = b.Color;
        Currency = c;
        var parts = new List<string>();
        if (b.Site.Length > 0 && b.Site != b.DisplayName) parts.Add(b.Site);
        parts.Add($"since {Day(b.StartedAt)}");
        if (s.LastGame is { } lg) parts.Add($"last game {Format.FriendlyDay(lg).ToLowerInvariant()}");
        if (b.IsClosed) parts.Add("closed");
        if (b.HasFolders) parts.Add(b.LastPull is { } lp ? $"pulled {Format.FriendlyDay(lp).ToLowerInvariant()} {lp:HH:mm}" : "folders set");
        Subtitle = string.Join(" · ", parts);
        int deposits = s.Moves.Count(m => m.Kind == BankrollMoveKind.Deposit), withdrawals = s.Moves.Count(m => m.Kind == BankrollMoveKind.Withdrawal);
        var g = SpinGroup.Of("", s.Rows);
        var tiles = new List<MoneyStat>
        {
            new("Balance", M(s.Balance), $"started with {M(s.Start)} on {Day(b.StartedAt)}", Math.Sign(s.Balance - s.Start - s.Deposits + s.Withdrawals)),
            new("Games", S(s.Results), s.Games == 0 ? "no games yet" : $"{Plural(s.Games, "game", "games")} · {SignedPct(g.Roi)} return · won {Pct(g.WinRate)}", Tone(s.Results)),
            new("Deposited", M(s.Deposits), deposits == 0 ? "nothing yet" : $"{Plural(deposits, "deposit", "deposits")}" + (s.DepositFees > 0 ? $" · fees {M(s.DepositFees)}" : "")),
            new("Withdrawn", M(s.Withdrawals), withdrawals == 0 ? "nothing yet" : $"{Plural(withdrawals, "withdrawal", "withdrawals")}" + (s.Pending > 0 ? $" · {M(s.Pending)} on its way" : "") + (s.WithdrawalFees > 0 ? $" · fees {M(s.WithdrawalFees)}" : "")),
            new("Taken out beyond what you put in", S(s.CashedProfit), s.CashedProfit >= 0 ? "out − in − the start: the bankroll has paid you this" : "out − in − the start: still to come back", Tone(s.CashedProfit)),
            new("Bonuses and corrections", S(s.Bonuses + s.Adjustments), $"bonuses {M(s.Bonuses)} · corrections {S(s.Adjustments)}", Tone(s.Bonuses + s.Adjustments)),
            new("Today", S(s.TodayResult), s.TodayGames == 0 ? "no games today" : Plural(s.TodayGames, "game", "games") + " today", Tone(s.TodayResult)),
        };
        if (s.Level > 0)
            tiles.Add(new MoneyStat($"Buy-ins at {SpinAnalysis.LevelText(s.Level, c)}", SpinBankrolls.BuyInsText(s.BuyIns).Replace(" buy-ins", ""),
                $"your rule: {b.Rule} to play it · step down under {b.Rule / 2}", s.BuyIns is { } bi ? (bi >= b.Rule ? 1 : bi < b.Rule / 2.0 ? -1 : 0) : 0));
        if (b.Goal is { } goal)
            tiles.Add(new MoneyStat("Goal", Pct(s.GoalProgress), s.Balance >= goal ? $"{M(goal)} reached" : $"{M(s.Balance)} of {M(goal)} · {M(goal - s.Balance)} to go", s.Balance >= goal ? 1 : 0));
        Tiles = tiles;
        Points = s.Timeline.Select(p => new ProfitPoint(p.At, (double)p.Balance, s.Withdrawals > 0 ? (double)p.WithoutWithdrawals : null, p.Label)).ToList();
        ChartNote = s.Timeline.Count <= 1 ? "" : "Every game and every deposit and withdrawal moves the line." + (s.Withdrawals > 0 ? " Dashed: the balance if nothing had been taken out." : "");
        Moves = MovesTable(s.Moves, c, false, data);
        Months = new StatTable
        {
            Title = "Month by month",
            Empty = "Nothing yet",
            Columns = [new StatColumn("Month"), new StatColumn("In"), new StatColumn("Out"), new StatColumn("Bonuses, corrections"), new StatColumn("Games"), new StatColumn("Their result"), new StatColumn("Balance at the end")],
            Rows = SpinBankrolls.Months(s).Select(m => new StatRow(
            [
                new StatCell(m.Month.ToString("MMMM yyyy", CultureInfo.CurrentCulture), Sort: m.Month.Ticks), new StatCell(m.In > 0 ? M(m.In) : "—", Sort: (double)m.In),
                new StatCell(m.Out > 0 ? M(m.Out) : "—", Sort: (double)m.Out), new StatCell(m.Bonuses != 0 ? S(m.Bonuses) : "—", Tone(m.Bonuses), Sort: (double)m.Bonuses),
                new StatCell(m.Games.ToString("#,0", CultureInfo.CurrentCulture), Sort: m.Games), new StatCell(S(m.Results), Tone(m.Results), Sort: (double)m.Results),
                new StatCell(M(m.EndBalance), Sort: (double)m.EndBalance)
            ])).ToList()
        };
        Ladder = new StatTable
        {
            Title = "What the balance lets you play",
            Note = $"Your rule: {b.Rule} buy-ins to play a level comfortably; under half of that it's a risk. (Spin & Go swings are big: many players keep 100 or more.)",
            Columns = [new StatColumn("Buy-in"), new StatColumn("Buy-ins in the balance"), new StatColumn("", Left: true), new StatColumn("To play it comfortably")],
            Rows = SpinBankrolls.Ladder(s).Select(l => new StatRow(
            [
                new StatCell(SpinAnalysis.LevelText(l.BuyIn, c) + (l.BuyIn == s.Level ? "  (yours)" : ""), Sort: (double)l.BuyIn),
                new StatCell(l.BuyIns.ToString(l.BuyIns >= 100 ? "#,0" : "0.#", CultureInfo.CurrentCulture), l.Tone, Bar: Math.Min(1, l.BuyIns / b.Rule), Sort: l.BuyIns, BarTone: l.Tone == 0 ? 2 : l.Tone),
                new StatCell(l.Status, l.Tone), new StatCell(l.Needed > 0 ? M(l.Needed) + " more" : "—", 2, Sort: (double)l.Needed)
            ], null, "", Bold: l.BuyIn == s.Level)).ToList()
        };
        if (SpinBankrolls.Outlook(s) is { } o)
        {
            OutlookTiles =
            [
                new MoneyStat($"Up after {o.Games:#,0} more games", Pct(o.ChanceUp), "of 2,000 runs drawn from your own games at your level", o.ChanceUp >= 0.5 ? 1 : -1),
                new MoneyStat("Losing the whole balance", Pct(o.ChanceBroke), $"within those games · long run: {Pct(o.RiskOfRuin)}", o.ChanceBroke > 0.1 ? -1 : 0),
                new MoneyStat("Where it ends", M(o.MedianEnd), $"half the runs above, half below · 90% between {M(o.LowEnd)} and {M(o.HighEnd)}"),
                new MoneyStat("Downswings to expect", M(o.TypicalDownswing), $"the biggest drop in a typical run · 1 run in 20: {M(o.BadDownswing)}"),
            ];
            OutlookNote = o.Note;
        }
        else
        {
            OutlookTiles = [];
            OutlookNote = "The variance check needs 50 games in this bankroll.";
        }
        Bankrolls = new StatTable();
    }

    private void Everything(Dictionary<int, BankrollState> states, GambleData data)
    {
        Name = "Every bankroll";
        Color = "orange";
        var open = data.Bankrolls.Where(b => !b.IsClosed).ToList();
        var currencies = open.Select(b => data.BankrollCurrency(b)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var c = currencies.Count == 1 ? currencies[0] : data.SpinCurrency;
        Currency = c;
        // amounts of bankrolls in another currency are converted with today's rate (1:1 without one)
        decimal In(BankrollState s, decimal v) => data.Convert(v, s.Currency, c, DateTime.Today);
        var openStates = open.Where(b => states.ContainsKey(b.Id)).Select(b => states[b.Id]).ToList();
        string M(decimal v) => Amounts.Exact(v, c);
        string S(decimal v) => v == 0 ? Amounts.Exact(0, c) : Amounts.Signed(v, c);
        decimal balance = openStates.Sum(s => In(s, s.Balance)), results = openStates.Sum(s => In(s, s.Results)), deposits = openStates.Sum(s => In(s, s.Deposits)),
            withdrawals = openStates.Sum(s => In(s, s.Withdrawals)), cashed = openStates.Sum(s => In(s, s.CashedProfit)), today = openStates.Sum(s => In(s, s.TodayResult));
        Subtitle = data.Bankrolls.Count == 0 ? "No bankroll yet: make one — it starts with an amount."
            : $"{Plural(open.Count, "bankroll", "bankrolls")} open" + (data.Bankrolls.Count > open.Count ? $" · {data.Bankrolls.Count - open.Count} closed" : "") + (currencies.Count > 1 ? $" · amounts in {c} at today's rates" : "");
        Tiles = data.Bankrolls.Count == 0 ? [] :
        [
            new MoneyStat("Balance", M(balance), "the open bankrolls together"),
            new MoneyStat("Games", S(results), $"{Plural(openStates.Sum(s => s.Games), "game", "games")}", Tone(results)),
            new MoneyStat("Deposited", M(deposits), ""),
            new MoneyStat("Withdrawn", M(withdrawals), openStates.Sum(s => s.PendingCount) is > 0 and var p ? $"{p} on the way" : ""),
            new MoneyStat("Taken out beyond what you put in", S(cashed), "out − in − the starts", Tone(cashed)),
            new MoneyStat("Today", S(today), $"{Plural(openStates.Sum(s => s.TodayGames), "game", "games")} today", Tone(today)),
        ];
        // one line for all the open bankrolls in the same currency
        var events = new List<(DateTime At, decimal Change, decimal Taken, string Label)>();
        decimal start = 0;
        foreach (var s in openStates.Where(s => s.Currency.Equals(c, StringComparison.OrdinalIgnoreCase)))
        {
            start += s.Start;
            foreach (var r in s.Rows) events.Add((r.End, r.Profit, 0, $"{s.Bankroll.DisplayName} · {Spins.Multiplier(r.Multiplier)} · {Spins.Place(r.Place)} · {Amounts.Signed(r.Profit, c)}"));
            foreach (var m in s.Moves) events.Add((m.Date, m.Change, m.Kind == BankrollMoveKind.Withdrawal ? -m.Change : 0, $"{s.Bankroll.DisplayName} · {SpinBankrollMove.KindName(m.Kind)} {Amounts.Signed(m.Change, c)}"));
        }
        var points = new List<ProfitPoint>();
        if (events.Count > 0)
        {
            var first = openStates.Select(s => s.Bankroll.StartedAt).DefaultIfEmpty(DateTime.Today).Min();
            decimal bal = start, taken = 0;
            points.Add(new ProfitPoint(events.Min(e => e.At) < first ? events.Min(e => e.At) : first, (double)bal, (double)bal, "Start"));
            foreach (var e in events.OrderBy(e => e.At))
            {
                bal += e.Change;
                taken += e.Taken;
                points.Add(new ProfitPoint(e.At, (double)bal, withdrawals > 0 ? (double)(bal + taken) : null, $"{Format.Date(e.At)} {e.At:HH:mm} · {e.Label}"));
            }
        }
        Points = points;
        ChartNote = points.Count > 1 ? "The open bankrolls together." + (withdrawals > 0 ? " Dashed: if nothing had been taken out." : "") : "";
        Bankrolls = new StatTable
        {
            Title = "Your bankrolls",
            Note = "Click one to look at it alone.",
            Empty = "No bankroll yet",
            Columns =
            [
                new StatColumn("Bankroll"), new StatColumn("Site", Left: true), new StatColumn("Started with"), new StatColumn("In"), new StatColumn("Out"),
                new StatColumn("Games"), new StatColumn("Their result"), new StatColumn("Balance"), new StatColumn("Last game")
            ],
            Rows = data.Bankrolls.Where(b => states.ContainsKey(b.Id)).Select(b =>
            {
                var s = states[b.Id];
                string m(decimal v) => Amounts.Exact(v, s.Currency);
                return new StatRow(
                [
                    new StatCell(b.DisplayName + (b.IsClosed ? " (closed)" : "")), new StatCell(b.Site.Length > 0 ? b.Site : "—", 2), new StatCell(m(s.Start), Sort: (double)s.Start),
                    new StatCell(m(s.Deposits), Sort: (double)s.Deposits), new StatCell(m(s.Withdrawals), Sort: (double)s.Withdrawals),
                    new StatCell(s.Games.ToString("#,0", CultureInfo.CurrentCulture), Sort: s.Games), new StatCell(Amounts.Signed(s.Results, s.Currency), Tone(s.Results), Sort: (double)s.Results),
                    new StatCell(m(s.Balance), Sort: (double)s.Balance), new StatCell(s.LastGame is { } lg ? Day(lg) : "—", 2, Sort: s.LastGame?.Ticks ?? 0)
                ], b, $"{b.DisplayName}\nclick to look at it alone", Faint: b.IsClosed);
            }).ToList()
        };
        var allMoves = states.Values.SelectMany(s => s.Moves).ToList();
        Moves = MovesTable(allMoves, c, true, data);
        Months = new StatTable();
        Ladder = new StatTable();
        OutlookTiles = [];
        OutlookNote = "";
    }

    private static StatTable MovesTable(IReadOnlyList<SpinBankrollMove> moves, string currency, bool withBankroll, GambleData data)
    {
        var columns = new List<StatColumn> { new("Day"), new("What", Left: true) };
        if (withBankroll) columns.Add(new StatColumn("Bankroll", Left: true));
        columns.AddRange([new StatColumn("Amount"), new StatColumn("Fee"), new StatColumn("How", Left: true), new StatColumn("Note", Left: true)]);
        return new StatTable
        {
            Title = "Deposits, withdrawals, bonuses",
            Note = "Click one to change or delete it.",
            Empty = "Nothing yet — Deposit, Withdraw or Bonus above",
            Limit = 25,
            Columns = columns,
            Rows = moves.OrderByDescending(m => m.Date).Select(m =>
            {
                var b = data.BankrollById(m.BankrollId);
                var cur = b != null ? data.BankrollCurrency(b) : currency;
                var cells = new List<StatCell>
                {
                    new(Day(m.Date), Sort: m.Date.Ticks),
                    new(SpinBankrollMove.KindName(m.Kind) + (m.IsPending ? " · on its way" : ""), m.IsPending ? 2 : 0)
                };
                if (withBankroll) cells.Add(new StatCell(b?.DisplayName ?? "—", 2));
                cells.AddRange(
                [
                    new StatCell(Amounts.Signed(m.Change, cur), Tone(m.Change), Sort: (double)m.Change),
                    new StatCell(m.Fee > 0 ? Amounts.Exact(m.Fee, cur) : "—", 2, Sort: (double)m.Fee),
                    new StatCell(m.Method.Length > 0 ? m.Method : "—", 2), new StatCell(m.Note, 2)
                ]);
                return new StatRow(cells, m, m.MoneyAccountId != null ? "Also in Money" : "");
            }).ToList()
        };
    }
}

// ===================== Days =====================

/// <summary>A day opened in Days: its numbers, its games.</summary>
public sealed class SpinDayDetail
{
    public DateTime Day { get; init; }
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public IReadOnlyList<MoneyStat> Tiles { get; init; } = [];
    public StatTable Games { get; init; } = new();
}

/// <summary>
/// Spin &amp; Go → Days (1.4.9): day by day — games, wins, how often you won against break-even, the net, time at the tables and
/// pace — as a calendar, charts and a table; the best and worst days, winning days, your average day; open a day for its games.
/// </summary>
public sealed partial class SpinDaysPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    private SpinAnalysis? _analysis;

    public override string Key => "days";
    public override string Title => "Days";
    public override string Glyph => Glyphs.CalendarDay;

    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<HeatCell> _calendar = [];
    [ObservableProperty] private IReadOnlyList<string> _calendarRows = [];
    [ObservableProperty] private IReadOnlyList<string> _calendarColumns = [];
    [ObservableProperty] private string _calendarNote = "";
    [ObservableProperty] private IReadOnlyList<BarPoint> _netBars = [];
    [ObservableProperty] private IReadOnlyList<BarPoint> _winBars = [];
    [ObservableProperty] private IReadOnlyList<BarPoint> _gameBars = [];
    [ObservableProperty] private StatTable _table = new();
    [ObservableProperty] private StatTable _weekdays = new();
    [ObservableProperty] private SpinDayDetail? _selected;

    public bool HasSelected => Selected != null;
    partial void OnSelectedChanged(SpinDayDetail? value) => OnPropertyChanged(nameof(HasSelected));

    [RelayCommand] private void CloseDay() => Selected = null;

    [RelayCommand]
    private void OpenDay(object? tag)
    {
        if (tag is DateTime day && _analysis != null) Selected = Detail(day, _analysis);
    }

    [RelayCommand]
    private void Open(object? tag)
    {
        if (tag is DateTime day) OpenDay(day);
        else if (tag is SpinRow r) Owner.ShowGame(r);
    }

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        _analysis = a;
        IsEmpty = a.Rows.Count == 0;
        var days = a.Rows.GroupBy(r => r.Start.Date).OrderBy(g => g.Key).Select(g => (Day: g.Key, Group: SpinGroup.Of(g.Key.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture), g))).ToList();
        var be = a.All.BreakEven;
        int n = days.Count;
        if (n == 0)
        {
            Tiles = []; Calendar = []; NetBars = []; WinBars = []; GameBars = []; Table = new StatTable(); Weekdays = new StatTable(); Selected = null;
            return;
        }
        int up = days.Count(d => d.Group.Net > 0), down = days.Count(d => d.Group.Net < 0);
        var best = days.MaxBy(d => d.Group.Net);
        var worst = days.MinBy(d => d.Group.Net);
        var busiest = days.MaxBy(d => d.Group.Games);
        var streaks = SpinStreaks.Of(a.Rows);
        var dayRuns = streaks.DayRuns;
        var bestUp = dayRuns.Where(r => r.Up).MaxBy(r => r.Days);
        var current = dayRuns.LastOrDefault();
        double minutes = days.Sum(d => SpinTime.TableMinutes(d.Group.Rows));
        var today = days.LastOrDefault(d => d.Day == DateTime.Today);
        Tiles =
        [
            new MoneyStat("Days played", n.ToString("#,0", CultureInfo.CurrentCulture), $"{Day(days[0].Day)} – {Day(days[^1].Day)}"),
            new MoneyStat("Winning days", Pct((double)up / n), $"{up} up · {down} down · {n - up - down} even", Math.Sign(up - down)),
            new MoneyStat("An average day", a.Signed(days.Sum(d => d.Group.Net) / n), $"{Num((double)a.Rows.Count / n, "0.#")} games · won {Pct(a.All.WinRate)} · {Hours(minutes / n)} at the tables", Tone(days.Sum(d => d.Group.Net))),
            new MoneyStat("Best day", a.Signed(best.Group.Net), $"{Day(best.Day)} · {Plural(best.Group.Games, "game", "games")} · won {Pct(best.Group.WinRate)}", 1),
            new MoneyStat("Worst day", a.Signed(worst.Group.Net), $"{Day(worst.Day)} · {Plural(worst.Group.Games, "game", "games")} · won {Pct(worst.Group.WinRate)}", -1),
            new MoneyStat("Most games in a day", busiest.Group.Games.ToString("#,0", CultureInfo.CurrentCulture), $"{Day(busiest.Day)} · {a.Signed(busiest.Group.Net)}"),
            new MoneyStat("Days in a row", current is null ? "—" : $"{current.Days} {(current.Up ? "up" : "down")}",
                bestUp != null ? $"now · best run of winning days: {bestUp.Days} ({Day(bestUp.From)} – {Day(bestUp.To)})" : "now", current is null ? 0 : current.Up ? 1 : -1),
            new MoneyStat("Today", today.Group is { } t ? a.Signed(t.Net) : "—", today.Group is { } t2 ? $"{Plural(t2.Games, "game", "games")} · won {Pct(t2.WinRate)} ({Pct(be)} to break even)" : "no games today", today.Group is { } t3 ? Tone(t3.Net) : 0),
        ];
        // the calendar: weeks as columns (the last 53 that had games), weekdays as rows
        var lastDay = days[^1].Day;
        var firstWeek = Format.StartOfWeek(lastDay).AddDays(-7 * 52);
        if (Format.StartOfWeek(days[0].Day) > firstWeek) firstWeek = Format.StartOfWeek(days[0].Day);
        var byDay = days.ToDictionary(d => d.Day, d => d.Group);
        decimal top = days.Where(d => d.Day >= firstWeek).Select(d => Math.Abs(d.Group.Net)).DefaultIfEmpty(1).Max();
        int most = days.Where(d => d.Day >= firstWeek).Select(d => d.Group.Games).DefaultIfEmpty(1).Max();
        int weeks = (int)((Format.StartOfWeek(lastDay) - firstWeek).TotalDays / 7) + 1;
        var cells = new List<HeatCell>(weeks * 7);
        var columns = new List<string>(weeks);
        int lastMonth = -1;
        for (int w = 0; w < weeks; w++)
        {
            var monday = firstWeek.AddDays(7 * w);
            columns.Add(monday.Month != lastMonth ? monday.ToString("MMM", CultureInfo.CurrentCulture) : "");
            lastMonth = monday.Month;
            for (int d = 0; d < 7; d++)
            {
                var day = monday.AddDays(d);
                if (day > lastDay && day > DateTime.Today) continue;
                if (byDay.TryGetValue(day, out var g))
                    cells.Add(new HeatCell(d, w, top > 0 ? (double)(g.Net / top) : 0, Math.Sqrt((double)g.Games / Math.Max(1, most)), "",
                        $"{day.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture)}\n{Plural(g.Games, "game", "games")} · won {g.Wins} ({Pct(g.WinRate)}) · {a.Signed(g.Net)}") { Tag = day, Marked = day == DateTime.Today });
                else
                    cells.Add(new HeatCell(d, w, null, 0, "", $"{day.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture)}\nno games") { Marked = day == DateTime.Today });
            }
        }
        Calendar = cells;
        CalendarRows = Enumerable.Range(0, 7).Select(SpinAnalysis.WeekdayShort).ToList();
        CalendarColumns = columns;
        CalendarNote = $"Each square is a day: green up, red down, stronger with more games. Click a day for its games.{(days[0].Day < firstWeek ? " The last 12 months; the table has every day." : "")}";
        var recent = days.Skip(Math.Max(0, n - 60)).ToList();
        NetBars = recent.Select(d => new BarPoint(d.Day.ToString("d/M", CultureInfo.CurrentCulture), (double)d.Group.Net, Math.Min(1, d.Group.Games / 20.0),
            $"{d.Group.Name} · {Plural(d.Group.Games, "game", "games")} · won {Pct(d.Group.WinRate)}", a.Signed(d.Group.Net))).ToList();
        WinBars = EdgeBars(recent.Select(d => d.Group).ToList(), g => g.Rows[0].Start.ToString("d/M", CultureInfo.CurrentCulture), be);
        GameBars = recent.Select(d => new BarPoint(d.Day.ToString("d/M", CultureInfo.CurrentCulture), d.Group.Games, 1,
            $"{d.Group.Name} · {Hours(SpinTime.TableMinutes(d.Group.Rows))} at the tables", Plural(d.Group.Games, "game", "games"))).ToList();
        int mostGames = days.Max(d => d.Group.Games);
        Table = new StatTable
        {
            Title = "Every day",
            Note = "Hours = time at the tables (several tables at once count once); pace = games an hour of that. Click a day for its games.",
            Limit = 60,
            Columns =
            [
                new StatColumn("Day"), new StatColumn("Games"), new StatColumn("Won"), new StatColumn("Win %"), new StatColumn("vs break-even"), new StatColumn("Net"),
                new StatColumn("Return"), new StatColumn("Luck-free"), new StatColumn("Avg pool"), new StatColumn("Best pool"), new StatColumn("Hours"), new StatColumn("Pace"),
                new StatColumn("Tables", "The most games at once"), new StatColumn("Played", Left: true)
            ],
            Rows = days.AsEnumerable().Reverse().Select(d =>
            {
                var g = d.Group;
                var edge = g.WinRate is { } p && g.BreakEven is { } b ? p - b : (double?)null;
                int tone = WinTone(g);
                double mins = SpinTime.TableMinutes(g.Rows);
                return new StatRow(
                [
                    new StatCell(g.Name, Bar: (double)g.Games / mostGames, Sort: d.Day.Ticks, BarTone: 2),
                    new StatCell(g.Games.ToString("#,0", CultureInfo.CurrentCulture), Sort: g.Games),
                    new StatCell(g.Wins.ToString("#,0", CultureInfo.CurrentCulture), Sort: g.Wins),
                    new StatCell(Pct(g.WinRate), tone, Sort: g.WinRate ?? -1),
                    new StatCell(Points(edge), tone, Sort: edge ?? -9),
                    new StatCell(a.Signed(g.Net), Tone(g.Net), Sort: (double)g.Net),
                    new StatCell(SignedPct(g.Roi), Tone(g.Roi), Sort: g.Roi ?? -9),
                    new StatCell(SignedPct(g.LuckFreeRoi), Tone(g.LuckFreeRoi), Sort: g.LuckFreeRoi ?? -9),
                    new StatCell(Mult(g.AverageMultiplier), Sort: g.AverageMultiplier ?? 0),
                    new StatCell(Mult(g.BiggestMultiplier), g.Rows.Any(r => r.IsWin && r.Multiplier >= 10) ? 1 : 0, Sort: g.BiggestMultiplier),
                    new StatCell(Hours(mins), 2, Sort: mins),
                    new StatCell(mins >= 15 ? Num(g.Games / (mins / 60), "0") + "/h" : "—", 2, Sort: mins > 0 ? g.Games / mins : 0),
                    new StatCell(g.Rows.Max(r => r.TablesAtStart).ToString(CultureInfo.CurrentCulture), 2, Sort: g.Rows.Max(r => r.TablesAtStart)),
                    new StatCell($"{g.Rows.Min(r => r.Start):HH:mm}–{g.Rows.Max(r => r.End):HH:mm}", 2)
                ], d.Day, $"{g.Name}\nclick for its games", Faint: g.Games < 5);
            }).ToList()
        };
        // weekday averages (per day played)
        Weekdays = new StatTable
        {
            Title = "An average day by weekday",
            Note = "Per day you played on that weekday.",
            Columns = [new StatColumn("Weekday"), new StatColumn("Days"), new StatColumn("Games a day"), new StatColumn("Win %"), new StatColumn("Net a day"), new StatColumn("Winning days")],
            Rows = days.GroupBy(d => ((int)d.Day.DayOfWeek + 6) % 7).OrderBy(g => g.Key).Select(g =>
            {
                var all = SpinGroup.Of("", g.SelectMany(x => x.Group.Rows));
                int count = g.Count(), wins = g.Count(x => x.Group.Net > 0);
                return new StatRow(
                [
                    new StatCell(SpinAnalysis.WeekdayName(g.Key), Sort: g.Key), new StatCell(count.ToString(CultureInfo.CurrentCulture), Sort: count),
                    new StatCell(Num((double)all.Games / count, "0.#"), Sort: (double)all.Games / count), new StatCell(Pct(all.WinRate), WinTone(all), Sort: all.WinRate ?? -1),
                    new StatCell(a.Signed(all.Net / count), Tone(all.Net), Sort: (double)(all.Net / count)), new StatCell(Pct((double)wins / count), Sort: (double)wins / count)
                ], null, "", Faint: count < 3);
            }).ToList()
        };
        if (Selected is { } sel) Selected = byDay.ContainsKey(sel.Day) ? Detail(sel.Day, a) : null;
    }

    private static SpinDayDetail Detail(DateTime day, SpinAnalysis a)
    {
        var rows = a.Rows.Where(r => r.Start.Date == day).OrderBy(r => r.Start).ToList();
        var g = SpinGroup.Of("", rows);
        double mins = SpinTime.TableMinutes(rows);
        var biggest = rows.Count > 0 ? rows.MaxBy(r => r.Profit) : null;
        return new SpinDayDetail
        {
            Day = day,
            Title = day.ToString("dddd d MMMM yyyy", CultureInfo.CurrentCulture),
            Subtitle = rows.Count == 0 ? "No games" : $"{Plural(rows.Count, "game", "games")} · {rows[0].Start:HH:mm}–{rows[^1].End:HH:mm} · {rows.Select(r => r.SessionId).Distinct().Count()} session(s)",
            Tiles =
            [
                new MoneyStat("Net", a.Signed(g.Net), $"{SignedPct(g.Roi)} return · luck-free {a.Signed(g.LuckFreeNet)}", Tone(g.Net)),
                new MoneyStat("Won", Pct(g.WinRate), $"{g.Wins} of {g.Games} · break-even {Pct(g.BreakEven)}", WinTone(g)),
                new MoneyStat("At the tables", Hours(mins), mins >= 15 ? $"{Num(g.Games / (mins / 60), "0")} games an hour · up to {rows.Max(r => r.TablesAtStart)} at once" : ""),
                new MoneyStat("Pools", Mult(g.AverageMultiplier), $"biggest {Mult(g.BiggestMultiplier)} · best game {(biggest != null ? a.Signed(biggest.Profit) : "—")}"),
            ],
            Games = new StatTable
            {
                Title = "Games that day",
                Limit = 200,
                Columns = [new StatColumn("Time"), new StatColumn("Buy-in"), new StatColumn("Pool"), new StatColumn("Place"), new StatColumn("Net"), new StatColumn("Running")],
                Rows = rows.Select((r, i) => new StatRow(
                [
                    new StatCell(r.Start.ToString("HH:mm", CultureInfo.CurrentCulture), Sort: r.Start.Ticks), new StatCell(a.Level(r.Level), Sort: (double)r.Level),
                    new StatCell(Spins.Multiplier(r.Multiplier), r.Multiplier >= 5 ? 1 : 0, Sort: r.Multiplier), new StatCell(Spins.Place(r.Place), r.IsWin ? 1 : 0, Sort: r.Place),
                    new StatCell(a.Signed(r.Profit), Tone(r.Profit), Sort: (double)r.Profit),
                    new StatCell(a.Signed(rows.Take(i + 1).Sum(x => x.Profit)), Tone(rows.Take(i + 1).Sum(x => x.Profit)), Sort: i)
                ], r, "click for the game")).ToList()
            }
        };
    }
}

// ===================== Streaks =====================

/// <summary>
/// Spin &amp; Go → Streaks (1.4.9): your best and worst runs — wins in a row, games without a win — next to what your win rate
/// makes normal, the best and worst stretches for the money, the longest wait for a new high, winning and losing days in a
/// row, and how long it's been since a win or a big pool.
/// </summary>
public sealed partial class SpinStreaksPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    public override string Key => "streaks";
    public override string Title => "Streaks";
    public override string Glyph => Glyphs.Flame;

    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<HeatCell> _strip = [];
    [ObservableProperty] private string _stripNote = "";
    [ObservableProperty] private string _normalNote = "";
    [ObservableProperty] private StatTable _winRuns = new();
    [ObservableProperty] private StatTable _lossRuns = new();
    [ObservableProperty] private StatTable _winCounts = new();
    [ObservableProperty] private StatTable _lossCounts = new();
    [ObservableProperty] private StatTable _stretches = new();
    [ObservableProperty] private StatTable _dayRuns = new();
    [ObservableProperty] private StatTable _droughts = new();

    [RelayCommand]
    private void Open(object? tag)
    {
        switch (tag)
        {
            case SpinRow r: Owner.ShowGame(r); break;
            case SpinRun run: Owner.ShowGame(run.Games[0]); break;
        }
    }

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        IsEmpty = a.Rows.Count == 0;
        var s = SpinStreaks.Of(a.Rows);
        int n = s.Games.Count;
        if (n == 0) { Tiles = []; Strip = []; return; }
        var cur = s.Current;
        double p = s.WinRate;
        int longestLoss = s.LongestLosses, longestWin = s.LongestWins;
        double chanceLoss = SpinStreaks.ChanceOfRun(n, 1 - p, longestLoss), chanceWin = SpinStreaks.ChanceOfRun(n, p, longestWin);
        var bestDays = s.DayRuns.Where(r => r.Up).MaxBy(r => r.Days);
        var worstDays = s.DayRuns.Where(r => !r.Up).MaxBy(r => r.Days);
        Tiles =
        [
            new MoneyStat("Now", cur == null ? "—" : cur.Wins ? $"{cur.Length} won" : $"{cur.Length} without a win",
                cur == null ? "" : $"since {DayTime(cur.Start)} · {a.Signed(cur.Net)}", cur == null ? 0 : cur.Wins ? 1 : -1),
            new MoneyStat("Most wins in a row", longestWin.ToString(CultureInfo.CurrentCulture), $"about {Num(s.ExpectedLongestWins, "0.#")} is normal at your {Pct(p)} win rate over {Plural(n, "game", "games")}", longestWin >= s.ExpectedLongestWins ? 1 : 0),
            new MoneyStat("Most games without a win", longestLoss.ToString(CultureInfo.CurrentCulture), $"about {Num(s.ExpectedLongestLosses, "0.#")} is normal · a run this long turns up by chance {Pct(chanceLoss)} of the time", longestLoss > s.ExpectedLongestLosses * 1.4 ? -1 : 0),
            new MoneyStat("Best stretch", s.BestStretch is { } bs ? a.Signed(bs.Net) : "—", s.BestStretch is { } b2 ? $"games {b2.From + 1:#,0}–{b2.To + 1:#,0} ({b2.Games}) · {Day(b2.Start)} – {Day(b2.End)}" : "", 1),
            new MoneyStat("Worst stretch", s.WorstStretch is { } ws ? a.Signed(ws.Net) : "—", s.WorstStretch is { } w2 ? $"games {w2.From + 1:#,0}–{w2.To + 1:#,0} ({w2.Games}) · {Day(w2.Start)} – {Day(w2.End)}" : "", -1),
            new MoneyStat("Biggest drop from a high", s.Drawdown is { } dd ? a.Signed(dd.Net) : "—", s.Drawdown is { } d2 ? $"over {Plural(d2.Games, "game", "games")} · {Day(d2.Start)} – {Day(d2.End)}" : "", s.Drawdown != null ? -1 : 0),
            new MoneyStat("Longest wait for a new high", s.LongestFlat is { } lf ? Plural(lf.Games, "game", "games") : "—", s.LongestFlat is { } l2 ? $"{Day(l2.Start)} – {Day(l2.End)}" : ""),
            new MoneyStat("Below your best now", s.BelowHigh > 0 ? a.Signed(-s.BelowHigh) : "at the high", s.BelowHigh > 0 ? $"for {Plural(s.GamesSinceHigh, "game", "games")}" : "your total is at its best", s.BelowHigh > 0 ? -1 : 1),
            new MoneyStat("Winning days in a row", bestDays?.Days.ToString(CultureInfo.CurrentCulture) ?? "—", bestDays != null ? $"{Day(bestDays.From)} – {Day(bestDays.To)} · {a.Signed(bestDays.Net)}" : "", bestDays != null ? 1 : 0),
            new MoneyStat("Losing days in a row", worstDays?.Days.ToString(CultureInfo.CurrentCulture) ?? "—", worstDays != null ? $"{Day(worstDays.From)} – {Day(worstDays.To)} · {a.Signed(worstDays.Net)}" : "", worstDays != null ? -1 : 0),
        ];
        _ = chanceWin;
        NormalNote = $"With a {Pct(p)} win rate, a run of {Plural((int)Math.Round(s.ExpectedLongestLosses), "game", "games")} without a win comes along by chance in about {Plural(n, "game", "games")} — streaks are mostly variance, not form."
                     + $" A run of 10 without a win: {Pct(SpinStreaks.ChanceOfRun(1000, 1 - p, 10))} chance in any 1,000 games; 15: {Pct(SpinStreaks.ChanceOfRun(1000, 1 - p, 15))}.";
        // the last 200 games as a strip of squares, 50 a row
        var last = s.Games.Skip(Math.Max(0, n - 200)).ToList();
        var strip = new List<HeatCell>(last.Count);
        for (int i = 0; i < last.Count; i++)
        {
            var r = last[i];
            double value = r.IsWin ? 1 : r.Place == 2 ? -0.35 : -0.8;
            strip.Add(new HeatCell(i / 50, i % 50, value, r.IsWin ? Math.Min(1, 0.5 + r.Multiplier / 20) : 1, "",
                $"Game {n - last.Count + i + 1:#,0} · {DayTime(r.Start)}\n{Spins.Multiplier(r.Multiplier)} · {Spins.Place(r.Place)} · {a.Signed(r.Profit)}") { Tag = r, Marked = r.IsWin && r.Multiplier >= 10 });
        }
        Strip = strip;
        StripNote = $"Your last {last.Count} games, oldest first, 50 a row: green won, pale red 2nd, red 3rd. Ringed: a win of 10× or more. Click one for the game.";
        StatTable Runs(string title, IEnumerable<SpinRun> runs, bool wins) => new()
        {
            Title = title,
            Limit = 10,
            Empty = "None yet",
            Columns = [new StatColumn("Games"), new StatColumn("From"), new StatColumn("To"), new StatColumn("Net"), new StatColumn("Pools", "The average pool in the run")],
            Rows = runs.OrderByDescending(r => r.Length).ThenByDescending(r => r.End).Take(10).Select(r => new StatRow(
            [
                new StatCell(r.Length.ToString(CultureInfo.CurrentCulture) + (r.IsCurrent ? "  (now)" : ""), wins ? 1 : -1, Bar: (double)r.Length / Math.Max(1, wins ? longestWin : longestLoss), Sort: r.Length, BarTone: wins ? 1 : -1),
                new StatCell(DayTime(r.Start), Sort: r.Start.Ticks), new StatCell(DayTime(r.End), Sort: r.End.Ticks),
                new StatCell(a.Signed(r.Net), Tone(r.Net), Sort: (double)r.Net), new StatCell(Mult(r.Games.Average(x => x.Multiplier)), Sort: r.Games.Average(x => x.Multiplier))
            ], r, "click for its first game", Bold: r.IsCurrent)).ToList()
        };
        WinRuns = Runs("Most wins in a row", s.WinRuns, true);
        LossRuns = Runs("Longest runs without a win", s.LossRuns, false);
        StatTable Counts(string title, IReadOnlyList<SpinRunCount> counts, bool wins) => new()
        {
            Title = title,
            Note = "How many runs of each length you had, and how many your win rate gives by chance. Many more than expected would mean form; about the same means variance.",
            Columns = [new StatColumn("In a row"), new StatColumn("You"), new StatColumn("By chance"), new StatColumn("")],
            Rows = counts.Where(c => c.Yours > 0 || c.Expected >= 0.5).Select(c => new StatRow(
            [
                new StatCell(c.Length.ToString(CultureInfo.CurrentCulture), Sort: c.Length),
                new StatCell(c.Yours.ToString("#,0", CultureInfo.CurrentCulture), Sort: c.Yours),
                new StatCell(c.Expected.ToString(c.Expected >= 10 ? "#,0" : "0.#", CultureInfo.CurrentCulture), 2, Sort: c.Expected),
                new StatCell(c.Expected < 1 && c.Yours == 0 ? "" : c.Yours > c.Expected * 1.5 + 2 ? "more than chance" : c.Yours < c.Expected * 0.6 - 2 ? "fewer than chance" : "about as expected",
                    c.Yours > c.Expected * 1.5 + 2 ? (wins ? 1 : -1) : c.Yours < c.Expected * 0.6 - 2 ? (wins ? -1 : 1) : 2)
            ])).ToList()
        };
        WinCounts = Counts("Win runs: you and chance", s.Counts(true), true);
        LossCounts = Counts("Runs without a win: you and chance", s.Counts(false), false);
        var stretches = new List<StatRow>();
        void Stretch(string name, SpinStretch? x, string tip)
        {
            if (x == null) return;
            stretches.Add(new StatRow(
            [
                new StatCell(name), new StatCell(x.Games.ToString("#,0", CultureInfo.CurrentCulture), Sort: x.Games),
                new StatCell($"{x.From + 1:#,0}–{x.To + 1:#,0}", 2), new StatCell(Day(x.Start), Sort: x.Start.Ticks), new StatCell(Day(x.End), Sort: x.End.Ticks),
                new StatCell(x.Net == 0 ? "—" : a.Signed(x.Net), Tone(x.Net), Sort: (double)x.Net)
            ], s.Games[x.From], tip));
        }
        Stretch("Best stretch", s.BestStretch, "The games in a row that made the most");
        Stretch("Worst stretch", s.WorstStretch, "The games in a row that lost the most");
        Stretch("Biggest drop from a high", s.Drawdown, "From the highest total to the lowest after it");
        Stretch("Longest wait for a new high", s.LongestFlat, "Games between one high and the next (or until now)");
        Stretches = new StatTable
        {
            Title = "For the money",
            Columns = [new StatColumn("", Left: true), new StatColumn("Games"), new StatColumn("Game numbers"), new StatColumn("From"), new StatColumn("To"), new StatColumn("Net")],
            Rows = stretches
        };
        DayRuns = new StatTable
        {
            Title = "Days in a row",
            Note = "Days with games, up (or even) and down in a row.",
            Limit = 10,
            Columns = [new StatColumn("Days"), new StatColumn("", Left: true), new StatColumn("From"), new StatColumn("To"), new StatColumn("Games"), new StatColumn("Net")],
            Rows = s.DayRuns.Where(r => r.Days >= 2).OrderByDescending(r => r.Days).ThenByDescending(r => r.To).Take(12).Select(r => new StatRow(
            [
                new StatCell(r.Days.ToString(CultureInfo.CurrentCulture) + (r.IsCurrent ? "  (now)" : ""), r.Up ? 1 : -1, Sort: r.Days), new StatCell(r.Up ? "up" : "down", r.Up ? 1 : -1),
                new StatCell(Day(r.From), Sort: r.From.Ticks), new StatCell(Day(r.To), Sort: r.To.Ticks), new StatCell(r.Games.ToString("#,0", CultureInfo.CurrentCulture), Sort: r.Games),
                new StatCell(a.Signed(r.Net), Tone(r.Net), Sort: (double)r.Net)
            ], null, "", Bold: r.IsCurrent)).ToList()
        };
        Droughts = new StatTable
        {
            Title = "Waiting for…",
            Note = "Games since it last happened, the longest wait for it, and how often it comes on average.",
            Columns = [new StatColumn("", Left: true), new StatColumn("Games since"), new StatColumn("Last"), new StatColumn("Longest wait"), new StatColumn("Times"), new StatColumn("One in")],
            Rows = s.Droughts.Select(d => new StatRow(
            [
                new StatCell(d.Title), new StatCell(d.Times == 0 ? "never yet" : d.Since.ToString("#,0", CultureInfo.CurrentCulture), d.Expected is { } e && d.Since > e * 3 ? -1 : 0, Sort: d.Since),
                new StatCell(d.LastAt is { } at ? DayTime(at) : "—", 2, Sort: d.LastAt?.Ticks ?? 0), new StatCell(d.Longest.ToString("#,0", CultureInfo.CurrentCulture), Sort: d.Longest),
                new StatCell(d.Times.ToString("#,0", CultureInfo.CurrentCulture), Sort: d.Times), new StatCell(d.Expected is { } ex ? Num(ex, ex >= 10 ? "#,0" : "0.#") + " games" : "—", 2, Sort: d.Expected ?? 0)
            ])).ToList()
        };
    }
}

// ===================== Sessions =====================

/// <summary>Spin &amp; Go → Sessions (1.4.9): the play sessions (games close together), newest first — moved off the overview.</summary>
public sealed partial class SpinSessionsPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    private const int PageSize = 40;
    private bool _showAll;

    public override string Key => "sessions";
    public override string Title => "Sessions";
    public override string Glyph => Glyphs.History;

    [ObservableProperty] private IReadOnlyList<SpinSessionRow> _rows = [];
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private bool _hasMore;

    [RelayCommand] private Task OpenSession(SpinSessionRow? row) => row == null ? Task.CompletedTask : Owner.Owner.OpenSpinSessionAsync(row.Entry, force: true);
    [RelayCommand] private Task DeleteSession(SpinSessionRow? row) => row == null || row.IsRunning ? Task.CompletedTask : Owner.Owner.DeleteAsync(row.Entry);
    [RelayCommand] private Task Start() => Owner.Owner.StartSpinsAsync();
    [RelayCommand] private Task LogPast() => Owner.Owner.OpenSpinSessionAsync(null);

    [RelayCommand]
    private void ShowAll()
    {
        _showAll = true;
        if (Owner.Owner.Data is { } d && Owner.Analysis is { } a) Refresh(a, d);
    }

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        var ids = a.Rows.Select(r => r.SessionId).ToHashSet();
        var (from, to) = GambleSpinsViewModel.Range(Owner.Period);
        // sessions with games in the view, and empty ones (logged by hand, playing now) of the bankroll in the period
        var sessions = data.All.Where(data.IsSpinSession).Where(e => ids.Contains(e.Id)
            || (data.GameCount(e.Id) == 0 && (Owner.Bankroll == 0 || e.BankrollId == Owner.Bankroll) && (from == null || e.Date >= from) && (to == null || e.Date < to)))
            .OrderByDescending(e => e.Date).ToList();
        IsEmpty = sessions.Count == 0;
        HasMore = !_showAll && sessions.Count > PageSize;
        Rows = [.. sessions.Take(_showAll ? int.MaxValue : PageSize).Select(e => new SpinSessionRow(e, data))];
        var groups = a.Rows.GroupBy(r => r.SessionId).Select(g => (Rows: g.ToList(), Net: g.Sum(r => r.Profit), Minutes: (g.Max(r => r.End) - g.Min(r => r.Start)).TotalMinutes)).ToList();
        if (groups.Count == 0) { Tiles = []; return; }
        var best = groups.MaxBy(g => g.Net);
        var worst = groups.MinBy(g => g.Net);
        int up = groups.Count(g => g.Net > 0);
        Tiles =
        [
            new MoneyStat("Sessions", groups.Count.ToString("#,0", CultureInfo.CurrentCulture), $"games {Settings(data)} apart start a new one"),
            new MoneyStat("Winning sessions", Pct((double)up / groups.Count), $"{up} of {groups.Count}", Math.Sign(up * 2 - groups.Count)),
            new MoneyStat("An average session", a.Signed(groups.Sum(g => g.Net) / groups.Count), $"{Num(groups.Average(g => g.Rows.Count), "0.#")} games · {Minutes(groups.Average(g => g.Minutes))}", Tone(groups.Sum(g => g.Net))),
            new MoneyStat("Best session", a.Signed(best.Net), $"{DayTime(best.Rows.Min(r => r.Start))} · {Plural(best.Rows.Count, "game", "games")}", 1),
            new MoneyStat("Worst session", a.Signed(worst.Net), $"{DayTime(worst.Rows.Min(r => r.Start))} · {Plural(worst.Rows.Count, "game", "games")}", -1),
        ];
    }

    private static string Settings(GambleData data) => $"{(data.Settings.SpinSessionGap > 0 ? data.Settings.SpinSessionGap : 30)} minutes";
}

// ===================== the hand bucket list =====================

/// <summary>A category of the hand bucket list with its items and how many are done.</summary>
public sealed record SpinBucketGroup(string Title, string DoneText, double Fraction, IReadOnlyList<SpinBucketItem> Items);

/// <summary>
/// Spin &amp; Go → Bucket list (1.4.9): hands and moments worth having once, ticked by themselves from your games and hand
/// histories with the first time each happened (click for the game) — plus goals of your own. The grid of every starting hand
/// with its suits (1.4.10) is a PDF made when you ask for it since 1.5.0, from every session: on the page it slowed the app down.
/// </summary>
public sealed partial class SpinBucketPage(GambleSpinsViewModel owner) : SpinPage(owner)
{
    public override string Key => "bucket";
    public override string Title => "Bucket list";
    public override string Glyph => Glyphs.FlagFilled;

    [ObservableProperty] private IReadOnlyList<SpinBucketGroup> _groups = [];
    [ObservableProperty] private string _doneText = "";
    [ObservableProperty] private double _fraction;
    [ObservableProperty] private string _newGoal = "";
    [ObservableProperty] private string _hiddenText = "";
    [ObservableProperty] private string _latestText = "";
    /// <summary>The PDF of every starting hand is being made.</summary>
    [ObservableProperty] private bool _isMakingReport;

    public bool HasHidden => HiddenText.Length > 0;
    partial void OnHiddenTextChanged(string value) => OnPropertyChanged(nameof(HasHidden));

    /// <summary>
    /// Every starting hand with its suits, as a PDF (1.5.0): from every session — no period, buy-in, site or bankroll left
    /// out — made only when you ask for it.
    /// </summary>
    [RelayCommand]
    private async Task HandReport()
    {
        if (IsMakingReport || Owner.Owner.Data is not { } data) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Every starting hand — PDF report", FileName = $"Spin & Go starting hands {DateTime.Today:yyyy-MM-dd}.pdf", Filter = "PDF|*.pdf", DefaultExt = ".pdf"
        };
        if (dialog.ShowDialog() != true) return;
        IsMakingReport = true;
        bool ok = false;
        try
        {
            var (hands, info) = await Task.Run(() => ReportData(data));
            ok = await HtmlPdf.SaveAsync(SpinHandReport.Html(hands, info, DateTime.Now), dialog.FileName, "A4", landscape: true);
        }
        catch (Exception ex) { App.Log("Spin & Go: the starting hands report", ex); }
        finally { IsMakingReport = false; }
        if (!ok) { Owner.Owner.Toasts.Warning("The report couldn't be made"); return; }
        var file = dialog.FileName;
        Owner.Owner.Toasts.Show("Every starting hand, saved as a PDF", ToastKind.Success, "Open", () => Behaviors.UiCommands.OpenFile(file), 6000);
    }

    /// <summary>The 169 hands with their suits from every game, and what the report covers.</summary>
    public static (List<SpinComboHand> Hands, SpinHandReportInfo Info) ReportData(GambleData data)
    {
        var all = SpinAnalysis.Build(data, new SpinFilter());
        var rows = all.Rows;
        var hands = SpinBucket.Combos(rows);
        var withHands = rows.Where(r => r.Hands?.Summary is { Hands: > 0 }).ToList();
        int waiting = withHands.Count(r => !r.Hands!.Summary.HasHoles);
        var info = new SpinHandReportInfo(rows.Count, withHands.Count, withHands.Sum(r => r.Hands!.Summary.HeroHoles.Count),
            rows.Count > 0 ? rows.Min(r => r.Start) : null, rows.Count > 0 ? rows.Max(r => r.End) : null, waiting);
        return (hands, info);
    }

    [RelayCommand]
    private void OpenItem(SpinBucketItem? item)
    {
        if (item?.Game is { } r) Owner.ShowGame(r);
    }

    private GambleService Service => Owner.Owner.Service;

    [RelayCommand]
    private async Task AddGoal()
    {
        var title = NewGoal.Trim();
        if (title.Length == 0) return;
        Service.Settings.SpinBucketGoals.Add(new SpinBucketGoal { Title = title.Length > 120 ? title[..120] : title });
        NewGoal = "";
        await Service.SaveSettingsAsync();
    }

    [RelayCommand]
    private async Task ToggleGoal(SpinBucketItem? item)
    {
        if (item?.Own is not { } g) return;
        g.DoneAt = g.DoneAt == null ? DateTime.Now : null;
        await Service.SaveSettingsAsync();
        if (g.DoneAt != null) Owner.Owner.Toasts.Success($"Ticked off: {g.Title}");
    }

    [RelayCommand]
    private async Task RemoveItem(SpinBucketItem? item)
    {
        if (item == null) return;
        if (item.Own is { } g) Service.Settings.SpinBucketGoals.RemoveAll(x => x.Id == g.Id);
        else if (!Service.Settings.SpinBucketHidden.Contains(item.Key)) Service.Settings.SpinBucketHidden.Add(item.Key);
        await Service.SaveSettingsAsync();
        Owner.Owner.Toasts.Show($"Taken off the list: {item.Title}", ToastKind.Info, "Undo", async () =>
        {
            if (item.Own is { } back) Service.Settings.SpinBucketGoals.Add(back);
            else Service.Settings.SpinBucketHidden.Remove(item.Key);
            await Service.SaveSettingsAsync();
        }, durationMs: 6000);
    }

    [RelayCommand]
    private async Task ShowHidden()
    {
        Service.Settings.SpinBucketHidden.Clear();
        await Service.SaveSettingsAsync();
    }

    public override void Refresh(SpinAnalysis a, GambleData data)
    {
        var s = data.Settings;
        var items = SpinBucket.Build(a.Rows, s.SpinBucketGoals, s.SpinBucketHidden);
        IsEmpty = a.Rows.Count == 0 && s.SpinBucketGoals.Count == 0;
        int done = items.Count(i => i.Done);
        DoneText = $"{done} of {items.Count} done";
        Fraction = items.Count == 0 ? 0 : (double)done / items.Count;
        var latest = items.Where(i => i.Done && i.FirstAt != null).OrderByDescending(i => i.FirstAt).FirstOrDefault();
        LatestText = latest != null ? $"Latest: {latest.Title} — {SpinBucket.When(latest.FirstAt)}" : "";
        Groups = items.GroupBy(i => i.Category).Select(g =>
        {
            var list = g.ToList();
            int d = list.Count(i => i.Done);
            return new SpinBucketGroup(g.Key, $"{d} of {list.Count}", list.Count == 0 ? 0 : (double)d / list.Count, list);
        }).ToList();
        HiddenText = s.SpinBucketHidden.Count > 0 ? $"{s.SpinBucketHidden.Count} taken off the list" : "";
    }
}
