using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Poker;
using static Satchel.ViewModels.SpinTables;

namespace Satchel.ViewModels;

/// <summary>A value picked with one click: a buy-in, a prize pool, a player count.</summary>
public sealed partial class SpinChip(string label, decimal value) : ObservableObject
{
    public string Label { get; } = label;
    public decimal Value { get; } = value;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>A "where you finished" button: 1st, 2nd, 3rd… (a Spin &amp; Go Max can have up to 8 players).</summary>
public sealed record SpinPlace(int Position, string Label)
{
    public bool IsWin => Position == 1;
}

/// <summary>
/// Logging Spin &amp; Go games as they end — made for several tables at once: one or two clicks a game. The buy-in stays; the
/// prize pool goes back to 2× (by far the most common draw) after each game; where you finished logs it. The prize follows
/// (the winner takes the pool) unless you type it in — some big pools are shared with 2nd and 3rd.
/// </summary>
public sealed partial class SpinLogger : ObservableObject
{
    private readonly string _currency;
    private readonly Func<PokerGame, Task> _log;
    private readonly Func<SpinPayTable?>? _table;
    private bool _busy;

    public SpinLogger(string currency, IReadOnlyList<PokerGame> history, Func<PokerGame, Task> log, Func<SpinPayTable?>? table = null)
    {
        _currency = currency;
        _log = log;
        _table = table;
        // The buy-ins you play (most used first), filled up with the usual ones.
        var used = history.Where(g => g.BuyIn > 0).GroupBy(g => g.BuyIn).OrderByDescending(g => g.Count()).Select(g => g.Key).Take(6).ToList();
        foreach (var b in Spins.BuyIns)
            if (used.Count < 7 && !used.Contains(b)) used.Add(b);
        BuyIns = [.. used.OrderBy(b => b).Select(b => new SpinChip(Amounts.Format(b, currency), b))];
        var pools = Spins.Multipliers.Concat(history.Select(g => g.Multiplier).Where(m => m > 0)).Distinct().OrderBy(m => m);
        Multipliers = [.. pools.Select(m => new SpinChip(Spins.Multiplier(m), (decimal)m))];
        PlayerCounts = [.. Enumerable.Range(3, 6).Select(n => new SpinChip(n.ToString(CultureInfo.CurrentCulture), n))];
        SetBuyIn(history.LastOrDefault(g => g.BuyIn > 0)?.BuyIn ?? 5);
        SetMultiplier(2);
        SetPlayers(3);
    }

    public ObservableCollection<SpinChip> BuyIns { get; }
    public ObservableCollection<SpinChip> Multipliers { get; }
    public IReadOnlyList<SpinChip> PlayerCounts { get; }

    [ObservableProperty] private decimal _buyIn;
    [ObservableProperty] private double _multiplier;
    [ObservableProperty] private int _players;
    /// <summary>A buy-in that isn't one of the buttons.</summary>
    [ObservableProperty] private string _otherBuyIn = "";
    /// <summary>A prize pool that isn't one of the buttons ("4", "12×").</summary>
    [ObservableProperty] private string _otherMultiplier = "";
    /// <summary>The prize, when it isn't simply the pool for the winner (shared pools). Empty = worked out.</summary>
    [ObservableProperty] private string _prizeText = "";
    /// <summary>Spin &amp; Go Max: 3–8 players, so more places.</summary>
    [ObservableProperty] private bool _isMax;
    /// <summary>What was logged last (a check that the click counted).</summary>
    [ObservableProperty] private string _lastText = "";
    [ObservableProperty] private IReadOnlyList<SpinPlace> _places = [];

    public string Format => IsMax ? Spins.Max : Spins.Standard;
    public bool IsBigPool => Multiplier >= Spins.SplitFrom;

    public string PrizeHint
    {
        get
        {
            var pool = Spins.AutoPrize(BuyIn, Multiplier, 1);
            if (PrizeText.Trim().Length > 0) return "Typed in: that's the prize, whatever the place";
            // The site's pay table shares this pool: each place's prize fills itself in.
            var table = _table?.Invoke();
            if (table?.SplitFor(Multiplier) is { } split)
                return $"Shared {split.First:0.#} / {split.Second:0.#} / {split.Third:0.#}: 1st {Amounts.Exact(Spins.Prize(BuyIn, Multiplier, 1, table), _currency)} · "
                       + $"2nd {Amounts.Exact(Spins.Prize(BuyIn, Multiplier, 2, table), _currency)} · 3rd {Amounts.Exact(Spins.Prize(BuyIn, Multiplier, 3, table), _currency)}";
            return IsBigPool
                ? $"The winner gets {Amounts.Exact(pool, _currency)} — big pools are often shared with 2nd and 3rd: type what you got"
                : $"The winner gets {Amounts.Exact(pool, _currency)}, the others nothing";
        }
    }

    partial void OnBuyInChanged(decimal value)
    {
        foreach (var c in BuyIns) c.IsSelected = c.Value == value;
        OnPropertyChanged(nameof(PrizeHint));
    }

    partial void OnMultiplierChanged(double value)
    {
        foreach (var c in Multipliers) c.IsSelected = (double)c.Value == value;
        OnPropertyChanged(nameof(IsBigPool));
        OnPropertyChanged(nameof(PrizeHint));
    }

    partial void OnPlayersChanged(int value)
    {
        foreach (var c in PlayerCounts) c.IsSelected = (int)c.Value == value;
        Places = [.. Enumerable.Range(1, Math.Clamp(value, 2, 8)).Select(p => new SpinPlace(p, Spins.Place(p)))];
    }

    partial void OnIsMaxChanged(bool value)
    {
        if (!value) Players = 3;
        OnPropertyChanged(nameof(Format));
    }

    partial void OnPrizeTextChanged(string value) => OnPropertyChanged(nameof(PrizeHint));

    partial void OnOtherBuyInChanged(string value)
    {
        if (Amounts.Parse(value) is { } v && v > 0) BuyIn = v;
    }

    partial void OnOtherMultiplierChanged(string value)
    {
        var text = value.Trim().TrimEnd('x', 'X', '×').Trim().Replace(',', '.');
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var m) && m > 0 && m <= 1_000_000) Multiplier = m;
    }

    public void SetBuyIn(decimal value) => BuyIn = value;
    public void SetMultiplier(double value) => Multiplier = value;
    public void SetPlayers(int value)
    {
        if (Players == value) OnPlayersChanged(value); // fills the places the first time
        else Players = value;
    }

    [RelayCommand]
    private void PickBuyIn(SpinChip? chip)
    {
        if (chip == null) return;
        OtherBuyIn = "";
        BuyIn = chip.Value;
    }

    [RelayCommand]
    private void PickMultiplier(SpinChip? chip)
    {
        if (chip == null) return;
        OtherMultiplier = "";
        Multiplier = (double)chip.Value;
    }

    [RelayCommand]
    private void PickPlayers(SpinChip? chip)
    {
        if (chip != null) Players = (int)chip.Value;
    }

    /// <summary>The game as picked, finished at <paramref name="position"/> (null without a buy-in).</summary>
    public PokerGame? Make(int position)
    {
        if (BuyIn <= 0 || position <= 0) return null;
        decimal prize = PrizeText.Trim().Length > 0 && Amounts.Parse(PrizeText) is { } typed && typed >= 0 ? typed : Spins.Prize(BuyIn, Multiplier, position, _table?.Invoke());
        return new PokerGame
        {
            Format = Format, BuyIn = BuyIn, Multiplier = Multiplier, Position = position, Players = Math.Max(Players, position), Prize = prize, PlayedAt = DateTime.Now
        };
    }

    /// <summary>Where you finished: logs the game, then gets ready for the next one (2×, prize worked out).</summary>
    [RelayCommand]
    private async Task Log(SpinPlace? place)
    {
        if (place == null || _busy || Make(place.Position) is not { } game) return;
        _busy = true;
        try
        {
            await _log(game);
            LastText = $"Logged: {Amounts.Format(game.BuyIn, _currency)} · {game.MultiplierText} · {game.PlaceText} · {Amounts.Signed(game.Profit, _currency)}";
            OtherMultiplier = "";
            PrizeText = "";
            Multiplier = 2;
        }
        finally { _busy = false; }
    }

    /// <summary>The site or its pay table changed: the prize hint follows.</summary>
    public void RefreshHint() => OnPropertyChanged(nameof(PrizeHint));

    /// <summary>Keys 1–8 log a place (the page sends them when you're not typing).</summary>
    public Task LogPlaceAsync(int position) =>
        Places.FirstOrDefault(p => p.Position == position) is { } place ? LogCommand.ExecuteAsync(place) : Task.CompletedTask;
}

/// <summary>A Spin &amp; Go goal and how far along it is ("Today 34 of 50").</summary>
public sealed record SpinGoalBar(string Label, double Fraction, bool IsReached);

/// <summary>The games-a-day and games-a-week goals, and the stop-loss / break reminder as words.</summary>
public static class SpinGoals
{
    public static IReadOnlyList<SpinGoalBar> Of(GambleData data)
    {
        var s = data.Settings;
        var list = new List<SpinGoalBar>();
        if (s.SpinGamesPerDay is > 0 and { } day)
        {
            int n = data.SpinGames(DateTime.Today, null).Count();
            list.Add(new SpinGoalBar($"Today {n} of {day} games", Math.Clamp((double)n / day, 0, 1), n >= day));
        }
        if (s.SpinGamesPerWeek is > 0 and { } week)
        {
            int n = data.SpinGames(Format.StartOfWeek(DateTime.Today), null).Count();
            list.Add(new SpinGoalBar($"This week {n} of {week}", Math.Clamp((double)n / week, 0, 1), n >= week));
        }
        return list;
    }

    public static string Rules(GambleData data)
    {
        var s = data.Settings;
        var parts = new List<string>();
        if (s.SpinStopLoss is > 0 and { } stop) parts.Add($"stop-loss {data.Money(stop)} a session");
        if (s.SpinBreakEvery is > 0 and { } every) parts.Add($"a break every {every} games");
        if (s.SpinPayTables.Count > 0) parts.Add(s.SpinPayTables.Count == 1 ? "1 pay table" : $"{s.SpinPayTables.Count} pay tables");
        return string.Join(" · ", parts);
    }
}

/// <summary>A game as a row (the live session's last games, the session dialog).</summary>
public sealed partial class SpinGameRow : ObservableObject
{
    private readonly string _currency;
    private readonly Action? _changed;

    public SpinGameRow(PokerGame game, string currency, int number, Action? changed = null)
    {
        Game = game;
        _currency = currency;
        _number = number;
        _changed = changed;
        _prizeEdit = Amounts.Edit(game.Prize);
    }

    public PokerGame Game { get; }
    [ObservableProperty] private int _number;
    [ObservableProperty] private string _prizeEdit;

    public string TimeText => Game.PlayedAt == DateTime.MinValue ? "" : Game.PlayedAt.ToString("t", CultureInfo.CurrentCulture);
    public string BuyInText => Amounts.Format(Game.BuyIn, _currency);
    public string MultiplierText => Game.MultiplierText;
    public string PlaceText => Game.PlaceText;
    public bool IsWin => Game.IsWin;
    public bool IsBigPool => Game.Multiplier >= 10;
    public string NetText => Amounts.Signed(Game.Profit, _currency);
    public bool IsUp => Game.Profit > 0;
    public bool IsDown => Game.Profit < 0;
    public string Summary => $"#{Number} · {BuyInText} · {MultiplierText} · {PlaceText} · {NetText}";

    partial void OnNumberChanged(int value) => OnPropertyChanged(nameof(Summary));

    /// <summary>A shared pool: the prize typed in for 2nd or 3rd (or a different amount for 1st).</summary>
    partial void OnPrizeEditChanged(string value)
    {
        if (Amounts.Parse(value) is not { } prize || prize < 0) return;
        Game.Prize = prize;
        OnPropertyChanged(nameof(NetText));
        OnPropertyChanged(nameof(IsUp));
        OnPropertyChanged(nameof(IsDown));
        OnPropertyChanged(nameof(Summary));
        _changed?.Invoke();
    }
}

/// <summary>A Spin &amp; Go session as a row: where, how many games, how it went.</summary>
public sealed class SpinSessionRow
{
    public SpinSessionRow(GambleEntry e, GambleData data)
    {
        Entry = e;
        var games = data.GamesOf(e.Id);
        var s = SpinStats.From(data, games);
        IsRunning = e.Status == GambleStatus.Running;
        Title = (e.Venue.Length > 0 ? e.Venue : "Spin & Go") + (e.Details.Format == Spins.Max ? " · Max" : "");
        var parts = new List<string> { games.Count == 0 ? "no games logged" : $"{games.Count} game{(games.Count == 1 ? "" : "s")}" };
        if (games.Count > 0) parts.Add($"won {s.Wins} ({SpinStats.Percent(s.WinRate)})");
        if (e.Details.Tables is > 0 and { } t) parts.Add(t == 1 ? "1 table" : $"{t} tables");
        double minutes = IsRunning ? (DateTime.Now - e.Date).TotalMinutes : e.Minutes;
        if (minutes > 0) parts.Add(GambleData.Hours(TimeSpan.FromMinutes(minutes)));
        if (s.AverageMultiplier is { } avg) parts.Add($"{Spins.Multiplier(Math.Round(avg, 1))} average");
        Subtitle = string.Join("  ·  ", parts);
        decimal net = games.Count > 0 ? s.Net : e.Profit;
        AmountText = games.Count > 0 ? data.SpinSigned(net) : data.Signed(net);
        IsUp = net > 0;
        IsDown = net < 0;
        StatusText = IsRunning ? "playing now" : $"{(games.Count > 0 ? data.SpinMoney(s.BuyIns) : data.Money(e.Stake))} in" + (s.Roi is { } r ? $" · {GambleData.Pct(r)}" : "");
        DayText = $"{Format.FriendlyDay(e.Date)} {e.Date.ToString("t", CultureInfo.CurrentCulture)}";
    }

    public GambleEntry Entry { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string AmountText { get; }
    public string StatusText { get; }
    public string DayText { get; }
    public bool IsRunning { get; }
    public bool IsUp { get; }
    public bool IsDown { get; }
}

/// <summary>The Spin &amp; Go session that's running: its clock, games so far and how they add up; site, tables and format.</summary>
public sealed partial class SpinLiveSession : ObservableObject
{
    private readonly GambleSpinsViewModel _owner;
    private bool _loading;
    /// <summary>When the site, tables or format were last changed here (a reload already on its way mustn't undo that).</summary>
    private DateTime _editedAt = DateTime.MinValue;

    public SpinLiveSession(GambleSpinsViewModel owner, GambleEntry entry)
    {
        _owner = owner;
        _entry = entry;
    }

    [ObservableProperty] private GambleEntry _entry;
    [ObservableProperty] private string _elapsedText = "";
    [ObservableProperty] private string _gamesText = "";
    [ObservableProperty] private string _detailText = "";
    [ObservableProperty] private string _netText = "";
    [ObservableProperty] private int _tone;
    [ObservableProperty] private IReadOnlyList<SpinGameRow> _recent = [];
    [ObservableProperty] private string _venue = "";
    [ObservableProperty] private int _tables = 1;
    [ObservableProperty] private bool _isMax;

    public int Id => Entry.Id;
    public bool IsUp => Tone > 0;
    public bool IsDown => Tone < 0;
    public bool HasGames => Recent.Count > 0;

    partial void OnToneChanged(int value)
    {
        OnPropertyChanged(nameof(IsUp));
        OnPropertyChanged(nameof(IsDown));
    }

    partial void OnRecentChanged(IReadOnlyList<SpinGameRow> value) => OnPropertyChanged(nameof(HasGames));

    public void Refresh(GambleData data, GambleEntry entry)
    {
        Entry = entry;
        if (DateTime.Now - _editedAt > TimeSpan.FromSeconds(3))
        {
            _loading = true;
            try
            {
                Venue = entry.Venue;
                Tables = entry.Details.Tables is > 0 and { } t ? t : 1;
                IsMax = entry.Details.Format == Spins.Max;
            }
            finally { _loading = false; }
        }
        else ApplyTo(entry);
        var games = data.GamesOf(entry.Id);
        var s = SpinStats.From(data, games);
        GamesText = games.Count == 0 ? "No games yet" : $"{games.Count} game{(games.Count == 1 ? "" : "s")}";
        NetText = data.SpinSigned(s.Net);
        Tone = Math.Sign(s.Net);
        var parts = new List<string>();
        if (games.Count > 0)
        {
            parts.Add($"won {s.Wins} ({SpinStats.Percent(s.WinRate)})");
            if (s.Roi is { } roi) parts.Add($"{GambleData.Pct(roi)} return");
            if (s.AverageMultiplier is { } avg) parts.Add($"{Spins.Multiplier(Math.Round(avg, 2))} average pool");
            var hours = (DateTime.Now - entry.Date).TotalHours;
            if (hours >= 0.25) parts.Add($"{(games.Count / hours).ToString("0", CultureInfo.CurrentCulture)} games an hour");
        }
        DetailText = parts.Count > 0 ? string.Join(" · ", parts) : "Log each game as it ends: its prize pool, then where you finished (keys 1, 2, 3 work too).";
        int n = games.Count;
        Recent = [.. games.AsEnumerable().Reverse().Take(16).Select((g, i) => new SpinGameRow(g, data.CurrencyOf(g), n - i))];
        Tick();
    }

    public void Tick()
    {
        var t = DateTime.Now - Entry.Date;
        ElapsedText = t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00} h" : $"{Math.Max(0, (int)t.TotalMinutes)} min";
    }

    partial void OnVenueChanged(string value)
    {
        Save();
        _owner.Logger?.RefreshHint();
    }
    partial void OnTablesChanged(int value) => Save();
    partial void OnIsMaxChanged(bool value)
    {
        if (_owner.Logger != null) _owner.Logger.IsMax = value;
        Save();
    }

    private void Save()
    {
        if (_loading) return;
        _editedAt = DateTime.Now;
        ApplyTo(Entry);
        _ = _owner.Owner.Service.UpdateAsync(Entry);
    }

    /// <summary>The card's site, tables and format onto the session (before anything saves it).</summary>
    public GambleEntry ApplyTo(GambleEntry entry)
    {
        entry.Venue = Venue.Trim();
        var d = entry.Details.Clone();
        d.Tables = Math.Max(1, Tables);
        d.Format = IsMax ? Spins.Max : Spins.Standard;
        entry.SetDetails(d);
        return entry;
    }

    /// <summary>The session as it stands on the card (what's saved when a game is logged, removed or the session ends).</summary>
    public GambleEntry Current => ApplyTo(Entry);

    [RelayCommand] private void MoreTables() => Tables = Math.Min(24, Tables + 1);
    [RelayCommand] private void FewerTables() => Tables = Math.Max(1, Tables - 1);
    [RelayCommand] private Task End() => _owner.Owner.EndSpinSessionAsync(Current);
    [RelayCommand] private Task DeleteGame(SpinGameRow? row) => row == null ? Task.CompletedTask : _owner.Owner.DeleteSpinGameAsync(Current, row.Game);
    [RelayCommand] private Task OpenDetails() => _owner.Owner.OpenSpinSessionAsync(Current, force: true);
}

/// <summary>
/// Gamble → Spin &amp; Go: short three-player games with a prize pool drawn at the start, many in a session and often several
/// tables at once. A live logger while you play; games brought in from the site's files (tournament summaries and hand
/// histories, a batch at a time); and the statistics in views — Overview, Buy-ins, Time, Opponents, Countries, Hands, Games.
/// </summary>
public sealed partial class GambleSpinsViewModel : GambleSection
{
    private const int PageSize = 30;
    private bool _showAll;

    public GambleSpinsViewModel(GambleViewModel owner) : base(owner)
    {
        BoardPage = new SpinBoardPage(this);
        BuyInsPage = new SpinBuyInsPage(this);
        TimePage = new SpinTimePage(this);
        OpponentsPage = new SpinOpponentsPage(this);
        RivalsPage = new SpinRivalsPage(this);
        CountriesPage = new SpinCountriesPage(this);
        HandsPage = new SpinHandsPage(this);
        GamesPage = new SpinGamesPage(this);
        StudioPage = new SpinStudioPage(this);
        BankrollPage = new SpinBankrollPage(this);
        DaysPage = new SpinDaysPage(this);
        StreaksPage = new SpinStreaksPage(this);
        SessionsPage = new SpinSessionsPage(this);
        BucketPage = new SpinBucketPage(this);
        HeadsUpPage = new SpinHeadsUpPage(this);
        CardsPage = new SpinCardsPage(this);
        Pages = [BankrollPage, DaysPage, StreaksPage, HeadsUpPage, SessionsPage, BuyInsPage, TimePage, OpponentsPage, RivalsPage, CountriesPage, HandsPage, CardsPage, BucketPage, GamesPage, BoardPage, StudioPage];
        Views = [new("overview", "Overview", Glyphs.PieChart), .. Pages.Select(p => new Choice<string>(p.Key, p.Title, p.Glyph))];
        Choice<string> V(string key) => Views.First(v => v.Value == key);
        ViewGroups =
        [
            new SpinViewGroup("Results", [V("overview"), V("bankroll"), V("days"), V("streaks"), V("headsup"), V("sessions"), V("buyins"), V("time")]),
            new SpinViewGroup("Players", [V("opponents"), V("rivals"), V("countries")]),
            new SpinViewGroup("Cards", [V("hands"), V("cards"), V("bucket"), V("games")]),
            new SpinViewGroup("Yours", [V("board"), V("studio")]),
        ];
        _bankroll = owner.Settings.Current.SpinBankroll;
        _showClosed = owner.Settings.Current.SpinShowClosed;
    }

    public SpinBankrollPage BankrollPage { get; }
    public SpinDaysPage DaysPage { get; }
    public SpinStreaksPage StreaksPage { get; }
    public SpinSessionsPage SessionsPage { get; }
    public SpinBucketPage BucketPage { get; }
    public SpinHeadsUpPage HeadsUpPage { get; }
    public SpinCardsPage CardsPage { get; }
    /// <summary>The views in groups (Results, Players, Cards, Yours), as the switcher shows them.</summary>
    public IReadOnlyList<SpinViewGroup> ViewGroups { get; }

    // ----- bankrolls (1.4.9) -----

    /// <summary>The bankroll looked at (0 = every bankroll); every view covers only its games.</summary>
    [ObservableProperty] private int _bankroll;
    [ObservableProperty] private bool _showClosed;
    [ObservableProperty] private IReadOnlyList<SpinBankrollCard> _bankrollCards = [];
    [ObservableProperty] private StatTable _recentDays = new();
    [ObservableProperty] private bool _hasBankrolls;
    [ObservableProperty] private bool _hasClosed;

    /// <summary>Every bankroll worked out (balance, moves, games) — once per refresh.</summary>
    public Dictionary<int, BankrollState> States { get; private set; } = [];

    public SpinBankroll? SelectedBankroll => Owner.Data?.BankrollById(Bankroll);

    partial void OnBankrollChanged(int value)
    {
        Owner.Settings.Current.SpinBankroll = value;
        OnPropertyChanged(nameof(SelectedBankroll));
        Again();
    }

    partial void OnShowClosedChanged(bool value)
    {
        Owner.Settings.Current.SpinShowClosed = value;
        if (Owner.Data != null) Refresh(Owner.Data);
    }

    [RelayCommand] private void SelectBankroll(SpinBankrollCard? card) => Bankroll = card?.Id ?? 0;

    /// <summary>A row of the overview's tables: a day opens in Days.</summary>
    [RelayCommand]
    private void Open(object? tag)
    {
        if (tag is not SpinGroup { Rows.Count: > 0 } g) return;
        View = "days";
        DaysPage.OpenDayCommand.Execute(g.Rows[0].Start.Date);
    }

    [RelayCommand] private Task DepositAny() => Owner.AddMoveAsync(null, BankrollMoveKind.Deposit);
    [RelayCommand] private Task WithdrawAny() => Owner.AddMoveAsync(null, BankrollMoveKind.Withdrawal);
    [RelayCommand] private Task BonusAny() => Owner.AddMoveAsync(null, BankrollMoveKind.Bonus);
    [RelayCommand] private Task SetBalanceAny() => Owner.SetBalanceAsync(null);
    [RelayCommand] private Task NewBankroll() => Owner.NewBankrollAsync();
    [RelayCommand] private Task EditBankroll(SpinBankrollCard? card) => card?.Bankroll is { } b ? Owner.EditBankrollAsync(b) : Owner.NewBankrollAsync();
    [RelayCommand] private Task Deposit(SpinBankrollCard? card) => Owner.AddMoveAsync(card?.Bankroll, BankrollMoveKind.Deposit);
    [RelayCommand] private Task Withdraw(SpinBankrollCard? card) => Owner.AddMoveAsync(card?.Bankroll, BankrollMoveKind.Withdrawal);
    [RelayCommand] private Task Bonus(SpinBankrollCard? card) => Owner.AddMoveAsync(card?.Bankroll, BankrollMoveKind.Bonus);
    [RelayCommand] private Task SetBalance(SpinBankrollCard? card) => Owner.SetBalanceAsync(card?.Bankroll);
    [RelayCommand] private Task PullBankroll(SpinBankrollCard? card) => card?.Bankroll is { } b ? Owner.PullSpinFilesAsync(onlyBankroll: b.Id) : Owner.PullSpinFilesAsync();
    [RelayCommand] private Task ToggleClosed(SpinBankrollCard? card) => card?.Bankroll is { } b ? Owner.ToggleClosedAsync(b) : Task.CompletedTask;
    [RelayCommand] private Task DeleteBankroll(SpinBankrollCard? card) => card?.Bankroll is { } b ? Owner.DeleteBankrollAsync(b) : Task.CompletedTask;
    [RelayCommand] private void ToggleShowClosed() => ShowClosed = !ShowClosed;

    /// <summary>The bankroll strip: every bankroll first, then each one (closed ones while Show closed is on).</summary>
    private void BuildCards(GambleData data)
    {
        HasBankrolls = data.Bankrolls.Count > 0;
        HasClosed = data.Bankrolls.Any(b => b.IsClosed);
        var cards = new List<SpinBankrollCard>();
        if (data.Bankrolls.Count == 0) { BankrollCards = cards; return; }
        var open = data.Bankrolls.Where(b => !b.IsClosed).ToList();
        if (data.Bankrolls.Count > 1)
        {
            var currencies = open.Select(b => data.BankrollCurrency(b)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var c = currencies.Count == 1 ? currencies[0] : data.SpinCurrency;
            decimal total = 0, today = 0;
            int games = 0;
            foreach (var b in open)
                if (States.TryGetValue(b.Id, out var st))
                {
                    total += data.Convert(st.Balance, st.Currency, c, DateTime.Today);
                    today += data.Convert(st.TodayResult, st.Currency, c, DateTime.Today);
                    games += st.TodayGames;
                }
            cards.Add(new SpinBankrollCard
            {
                Id = 0, Name = "Every bankroll", Site = $"{open.Count} open", Color = "slate", BalanceText = Amounts.Exact(total, c),
                Caption = games == 0 ? "no games today" : $"today {Amounts.Signed(today, c)} · {games} game{(games == 1 ? "" : "s")}", Tone = Math.Sign(today), IsSelected = Bankroll == 0
            });
        }
        foreach (var b in data.Bankrolls.Where(b => !b.IsClosed || ShowClosed || b.Id == Bankroll))
        {
            if (!States.TryGetValue(b.Id, out var st)) continue;
            cards.Add(new SpinBankrollCard
            {
                Id = b.Id, Bankroll = b, Name = b.DisplayName, Site = b.IsClosed ? "closed" : b.Site.Length > 0 && b.Site != b.DisplayName ? b.Site : $"{st.Games:#,0} games",
                Color = b.Color, BalanceText = Amounts.Exact(st.Balance, st.Currency), IsClosed = b.IsClosed,
                Caption = st.TodayGames == 0 ? (st.LastGame is { } lg ? $"last played {Format.FriendlyDay(lg).ToLowerInvariant()}" : "no games yet") : $"today {Amounts.Signed(st.TodayResult, st.Currency)} · {st.TodayGames} game{(st.TodayGames == 1 ? "" : "s")}",
                Tone = st.TodayGames == 0 ? 0 : Math.Sign(st.TodayResult), IsSelected = Bankroll == b.Id || (data.Bankrolls.Count == 1),
                Goal = st.GoalProgress ?? -1
            });
        }
        BankrollCards = cards;
    }

    public override string Key => "Spins";
    public override string Title => "Spin & Go";
    public override string Glyph => Glyphs.Lightning;
    public string Color => "orange";

    public override string? Badge => Owner.Data is { } d && d.All.Any(e => e.Status == GambleStatus.Running && d.IsSpinSession(e)) ? "1" : null;

    public string Subtitle =>
        "Short three-player games with a prize pool drawn at the start. Log them as you play, or bring in the site's tournament summaries and hand histories.";

    public SpinBoardPage BoardPage { get; }
    public SpinStudioPage StudioPage { get; }
    public SpinBuyInsPage BuyInsPage { get; }
    public SpinTimePage TimePage { get; }
    public SpinOpponentsPage OpponentsPage { get; }
    public SpinRivalsPage RivalsPage { get; }
    public SpinCountriesPage CountriesPage { get; }
    public SpinHandsPage HandsPage { get; }
    public SpinGamesPage GamesPage { get; }
    public IReadOnlyList<SpinPage> Pages { get; }
    public IReadOnlyList<Choice<string>> Views { get; }

    [ObservableProperty] private string _period = "all";
    [ObservableProperty] private string _view = "overview";
    [ObservableProperty] private SpinPage? _currentPage;
    /// <summary>The buy-in shown ("" = every buy-in), as the level's invariant text ("1").</summary>
    [ObservableProperty] private string _level = "";
    [ObservableProperty] private string _site = "";
    [ObservableProperty] private IReadOnlyList<Choice<string>> _levels = [];
    [ObservableProperty] private IReadOnlyList<Choice<string>> _sites = [];
    [ObservableProperty] private SpinAnalysis? _analysis;
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<ProfitPoint> _points = [];
    [ObservableProperty] private IReadOnlyList<GambleBreakdown> _breakdowns = [];
    [ObservableProperty] private IReadOnlyList<SpinSessionRow> _sessions = [];
    [ObservableProperty] private IReadOnlyList<string> _venues = [];
    [ObservableProperty] private IReadOnlyList<SpinInsight> _highlights = [];
    [ObservableProperty] private SpinLiveSession? _live;
    [ObservableProperty] private SpinLogger? _logger;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private bool _hasGames;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty] private string _chartNote = "";
    [ObservableProperty] private IReadOnlyList<SpinGoalBar> _goals = [];
    [ObservableProperty] private string _rulesText = "";
    [ObservableProperty] private string _importText = "";
    [ObservableProperty] private bool _isImporting;
    [ObservableProperty] private string _filterText = "";

    [RelayCommand] private Task EditSettings() => Owner.EditSpinSettingsAsync();

    public IReadOnlyList<Choice<string>> Periods { get; } =
        [new("today", "Today"), new("week", "This week"), new("month", "This month"), new("30d", "30 days"), new("year", "This year"), new("all", "All time")];

    /// <summary>The currency of the running-total chart (the games', dollars at PokerStars).</summary>
    public string ChartCurrency => Analysis?.Currency ?? Owner.Currency;
    public bool HasLive => Live != null;
    public bool HasSessions => Sessions.Count > 0 || HasGames;
    public bool HasBreakdowns => Breakdowns.Count > 0;
    public bool HasHighlights => Highlights.Count > 0;
    public bool IsOverview => View == "overview";
    public bool HasLevels => Levels.Count > 2;
    public bool HasSites => Sites.Count > 2;
    /// <summary>A period, buy-in or site narrows the games down.</summary>
    public bool Filtered => Period != "all" || Level.Length > 0 || Site.Length > 0;

    partial void OnLiveChanged(SpinLiveSession? value) => OnPropertyChanged(nameof(HasLive));
    partial void OnSessionsChanged(IReadOnlyList<SpinSessionRow> value) => OnPropertyChanged(nameof(HasSessions));
    partial void OnBreakdownsChanged(IReadOnlyList<GambleBreakdown> value) => OnPropertyChanged(nameof(HasBreakdowns));
    partial void OnHighlightsChanged(IReadOnlyList<SpinInsight> value) => OnPropertyChanged(nameof(HasHighlights));
    partial void OnLevelsChanged(IReadOnlyList<Choice<string>> value) => OnPropertyChanged(nameof(HasLevels));
    partial void OnSitesChanged(IReadOnlyList<Choice<string>> value) => OnPropertyChanged(nameof(HasSites));

    partial void OnViewChanged(string value)
    {
        OnPropertyChanged(nameof(IsOverview));
        CurrentPage = Pages.FirstOrDefault(p => p.Key == value);
        Owner.Settings.Current.SpinView = value;
        if (CurrentPage != null && Analysis != null && Owner.Data != null) CurrentPage.Refresh(Analysis, Owner.Data);
    }

    partial void OnPeriodChanged(string value) => Again();
    partial void OnLevelChanged(string value) => Again();
    partial void OnSiteChanged(string value) => Again();

    private void Again()
    {
        _showAll = false;
        OnPropertyChanged(nameof(Filtered));
        if (Owner.Data != null) Refresh(Owner.Data);
    }

    [RelayCommand] private void SetPeriod(string? p) => Period = p ?? "all";
    [RelayCommand] private void SetView(string? v) => View = v is { Length: > 0 } ? v : "overview";
    [RelayCommand] private void SetLevel(string? l) => Level = l ?? "";
    [RelayCommand] private void SetSite(string? s) => Site = s ?? "";
    [RelayCommand] private void ClearFilters() { Level = ""; Site = ""; Period = "all"; }

    [RelayCommand]
    private void ShowAll()
    {
        _showAll = true;
        if (Owner.Data != null) Refresh(Owner.Data);
    }

    [RelayCommand] private Task Start() => Owner.StartSpinsAsync();
    [RelayCommand] private Task LogPast() => Owner.OpenSpinSessionAsync(null);
    [RelayCommand] private Task OpenSession(SpinSessionRow? row) => row == null ? Task.CompletedTask : Owner.OpenSpinSessionAsync(row.Entry, force: true);
    [RelayCommand] private Task DeleteSession(SpinSessionRow? row) => row == null || row.IsRunning ? Task.CompletedTask : Owner.DeleteAsync(row.Entry);

    // ----- bringing in files -----

    [RelayCommand] private Task Pull() => Owner.PullSpinFilesAsync();
    [RelayCommand] private Task EditFolders() => Owner.EditSpinFoldersAsync();

    /// <summary>"Last pulled 10 min ago · 2 folders"; "" without folders.</summary>
    [ObservableProperty] private string _pullText = "";
    [ObservableProperty] private bool _hasFolders;
    private bool _pulledOnOpen;

    /// <summary>
    /// The last pull made from this page (1.4.10): a reload that began before the pull and ends after it brings back the
    /// bankrolls as they were, so the time is kept here too.
    /// </summary>
    public DateTime? PulledAt { get; set; }

    public void RefreshPullText()
    {
        var s = Owner.Service.Settings;
        // each bankroll's own folders (and any still set the 1.4.8 way, until they move into a bankroll)
        var pulling = Owner.Data?.Bankrolls.Where(b => !b.IsClosed && b.Folders().Count > 0).ToList() ?? [];
        HasFolders = pulling.Count > 0 || s.SpinFolders().Count > 0;
        var last = pulling.Select(b => b.LastPull).Append(s.SpinLastPull).Append(HasFolders ? PulledAt : null).Where(x => x != null).Max();
        PullText = !HasFolders ? ""
            : last is { } at ? $"Pulled {Format.FriendlyDay(at).ToLowerInvariant()} at {at:HH:mm}" : "Not pulled yet";
    }

    /// <summary>The first time Spin &amp; Go shows (per start), a quiet pull when that's switched on.</summary>
    public void PullOnOpen()
    {
        if (_pulledOnOpen || Owner.Data is not { } data) return;
        var which = data.Bankrolls.Where(b => !b.IsClosed && b.PullOnOpen && b.Folders().Count > 0).Select(b => b.Id).ToList();
        bool legacy = Owner.Service.Settings.SpinPullOnOpen && Owner.Service.Settings.SpinFolders().Count > 0;
        if (which.Count == 0 && !legacy) return;
        _pulledOnOpen = true;
        _ = PullTheseAsync(which, legacy);
    }

    private async Task PullTheseAsync(List<int> which, bool legacy)
    {
        if (legacy) { await Owner.PullSpinFilesAsync(quiet: true); return; }
        foreach (var id in which) await Owner.PullSpinFilesAsync(quiet: true, onlyBankroll: id);
    }

    [RelayCommand]
    private async Task ImportFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Bring in tournament summaries and hand histories",
            Filter = "Poker files (*.txt)|*.txt|All files|*.*",
            Multiselect = true
        };
        if (dialog.ShowDialog() != true || dialog.FileNames.Length == 0) return;
        await ImportPathsAsync(dialog.FileNames);
    }

    [RelayCommand]
    private async Task ImportFolder()
    {
        var dialog = new OpenFolderDialog { Title = "A folder with tournament summaries or hand histories (subfolders too)" };
        if (dialog.ShowDialog() != true || dialog.FolderName.Length == 0) return;
        await ImportPathsAsync([dialog.FolderName]);
    }

    /// <summary>Files or folders dropped on the page, or picked.</summary>
    public async Task ImportPathsAsync(string[] paths)
    {
        if (IsImporting) return;
        IsImporting = true;
        try { await Owner.ImportSpinFilesAsync(paths); }
        finally { IsImporting = false; }
    }

    /// <summary>Ctrl+N: a past session to log (while one runs, its logger is right here).</summary>
    public override void OnNew()
    {
        if (Live == null) _ = Owner.OpenSpinSessionAsync(null);
    }

    [RelayCommand]
    private async Task ExportGames()
    {
        if (Owner.Data is not { } data || data.Games.Count == 0) return;
        var dialog = new SaveFileDialog { Title = "Export games", FileName = $"Spin & Go games {DateTime.Today:yyyy-MM-dd}.csv", Filter = "CSV|*.csv" };
        if (dialog.ShowDialog() != true) return;
        await File.WriteAllTextAsync(dialog.FileName, GambleService.GamesCsv(data), new System.Text.UTF8Encoding(true));
        Owner.Toasts.Success($"Exported {data.Games.Count} games");
    }

    public void Tick() => Live?.Tick();

    /// <summary>Opens a view on an opponent (from a game's players, a table…).</summary>
    public void ShowOpponent(string name)
    {
        View = "opponents";
        OpponentsPage.OpenName(name);
    }

    /// <summary>Head to head with one opponent.</summary>
    public void ShowRival(string name)
    {
        View = "rivals";
        RivalsPage.OpenName(name);
    }

    /// <summary>Opponents, found by a name or a country.</summary>
    public void ShowOpponents(string search)
    {
        View = "opponents";
        OpponentsPage.Search = search;
    }

    /// <summary>
    /// A starting hand ("AKo", from Cards' best and worst hands): its suits in a short list — dealt, won, big blinds, the first
    /// win — and the game of that first win when you pick one. (Until 1.5.0 it was picked on the bucket list's grid.)
    /// </summary>
    public async Task ShowHandAsync(string hand)
    {
        var h = Services.Poker.SpinBucket.Combos(Analysis?.Rows ?? []).FirstOrDefault(x => x.Hand == hand);
        if (h == null) return;
        var options = h.Combos.Select(c => new ViewModels.Dialogs.PickOption(c.Text,
            c.CountsText + (c.FirstWon is { } at ? " · first won " + Services.Poker.SpinBucket.When(at) : ""),
            c.IsWon ? Glyphs.Completed : Glyphs.Card, c, c.IsWon ? "green" : "slate")).ToList();
        var kind = h.IsPair ? "a pair comes in six suits" : h.IsSuited ? "suited: four ways" : "offsuit: twelve ways";
        if (await Owner.Dialogs.ShowAsync(new ViewModels.Dialogs.PickDialogViewModel($"{h.Hand} — {h.WonCombos} of {h.Combos.Count} won",
                $"Dealt {Plural(h.Dealt, "time", "times")}, {kind}. Pick one to open the game it first won a pot in.", options))
            is ViewModels.Dialogs.PickOption { Value: Services.Poker.SpinCombo { Game: { } row } }) ShowGame(row);
    }

    /// <summary>A game opened in Games.</summary>
    public void ShowGame(SpinRow row)
    {
        View = "games";
        GamesPage.OpenRow(row);
    }

    public static (DateTime? From, DateTime? To) Range(string period)
    {
        var today = DateTime.Today;
        return period switch
        {
            "today" => (today, null),
            "week" => (Format.StartOfWeek(today), null),
            "month" => (GambleData.MonthStart(today), null),
            "30d" => (today.AddDays(-29), null),
            "year" => (new DateTime(today.Year, 1, 1), null),
            _ => (null, null)
        };
    }

    public override void Refresh(GambleData data)
    {
        if (CurrentPage == null && View != "overview") CurrentPage = Pages.FirstOrDefault(p => p.Key == View);
        var (from, to) = Range(Period);
        decimal? level = decimal.TryParse(Level, NumberStyles.Number, CultureInfo.InvariantCulture, out var lv) ? lv : null;
        // a bankroll that's gone (deleted, or hidden as private) falls back to every bankroll
        if (Bankroll != 0 && data.BankrollById(Bankroll) == null)
        {
#pragma warning disable MVVMTK0034 // no refresh loop: this refresh carries on with every bankroll
            _bankroll = 0;
#pragma warning restore MVVMTK0034
            OnPropertyChanged(nameof(Bankroll));
            Owner.Settings.Current.SpinBankroll = 0;
        }
        // With a single bankroll there's no "every bankroll" card to pick: that one is shown (its balance, its own page).
        if (Bankroll == 0 && data.Bankrolls.Count == 1)
        {
#pragma warning disable MVVMTK0034 // set quietly: this refresh carries on with it
            _bankroll = data.Bankrolls[0].Id;
#pragma warning restore MVVMTK0034
            OnPropertyChanged(nameof(Bankroll));
            OnPropertyChanged(nameof(SelectedBankroll));
            Owner.Settings.Current.SpinBankroll = Bankroll;
        }
        States = data.Bankrolls.Count > 0 ? SpinBankrolls.All(data) : [];
        BuildCards(data);
        var bankroll = data.BankrollById(Bankroll);
        var a = SpinAnalysis.Build(data, new SpinFilter(from, to, level, Site.Length > 0 ? Site : null, bankroll?.Id, bankroll != null ? data.BankrollCurrency(bankroll) : null));
        Analysis = a;
        var g = a.All;
        var sessions = data.All.Where(e => data.IsSpinSession(e) && (bankroll == null || e.BankrollId == bankroll.Id)).ToList();
        IsEmpty = sessions.Count == 0 && data.Bankrolls.Count == 0;
        HasGames = g.Games > 0;
        Venues = data.Used(GambleKind.Poker, e => data.IsSpinSession(e) ? e.Venue : "", ["PokerStars", "GGPoker", "888poker", "partypoker", "Winamax", "iPoker"]);
        // the buy-ins and sites there are (with every one of the filter's period)
        var levels = a.Everything.Select(r => r.Level).Distinct().OrderBy(x => x).ToList();
        Levels = [new Choice<string>("", "Every buy-in"), .. levels.Select(x => new Choice<string>(x.ToString(CultureInfo.InvariantCulture), a.Level(x)))];
        var sites = a.Everything.Select(r => r.Site).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToList();
        Sites = [new Choice<string>("", "Every site"), .. sites.Select(s => new Choice<string>(s, s))];
        FilterText = Filtered ? $"{Plural(g.Games, "game", "games")} in this view · {Plural(a.Everything.Count, "game", "games")} in all" : "";
        ImportText = data.Games.Any(x => x.IsImported)
            ? $"{Plural(data.Games.Count(x => x.IsImported), "game", "games")} and {Plural(data.HandSets.Sum(h => h.Hands), "hand", "hands")} brought in from files"
            : "";

        var spinMinutes = a.Rows.GroupBy(r => r.SessionId).Sum(s => (s.Max(r => r.End) - s.Min(r => r.Start)).TotalMinutes);
        var swings = SpinBuyInsPage.Swings(a.Rows);
        var em = g.ExpectedMultiplier;
        decimal underTen = a.Rows.Where(r => r.Multiplier < 10).Sum(r => r.Profit);
        var wonRange = g.WinRange is { } wr ? $" · 95% range {wr.Low:P0}–{wr.High:P0}" : "";
        var tiles = new List<MoneyStat>();
        // the balance: the bankroll's, or every open one's together
        if (bankroll != null && States.TryGetValue(bankroll.Id, out var bs))
            tiles.Add(new MoneyStat("Balance", Amounts.Exact(bs.Balance, bs.Currency), $"{bankroll.DisplayName} · in {Amounts.Exact(bs.Deposits, bs.Currency)} · out {Amounts.Exact(bs.Withdrawals, bs.Currency)}"
                + (bs.BuyIns is { } bi ? $" · {SpinBankrolls.BuyInsText(bi)}" : "")));
        else if (BankrollCards.FirstOrDefault(c => c.IsAll) is { } all)
            tiles.Add(new MoneyStat("Balance", all.BalanceText, $"{data.Bankrolls.Count(b => !b.IsClosed)} bankrolls together"));
        var todayRows = a.Rows.Where(r => r.Start >= DateTime.Today).ToList();
        if (todayRows.Count > 0 || Period is "today")
        {
            var td = SpinGroup.Of("Today", todayRows);
            tiles.Add(new MoneyStat("Today", a.Signed(td.Net), td.Games == 0 ? "no games yet today" : $"{Plural(td.Games, "game", "games")} · won {Pct(td.WinRate)}" + (td.BreakEven is { } tbe ? $" ({Pct(tbe)} to break even)" : ""), Tone(td.Net)));
        }
        Tiles =
        [
            .. tiles,
            new MoneyStat("Net", a.Signed(g.Net), g.Games == 0 ? "No games yet" : $"{Plural(g.Games, "game", "games")} · {SignedPct(g.Roi)} return", Tone(g.Net)),
            new MoneyStat("Games won", Pct(g.WinRate),
                g.BreakEven is { } be ? $"{g.Wins} of {g.Games} · break-even {Pct(be)}{wonRange}" : $"{g.Wins} of {g.Games}", WinTone(g)),
            new MoneyStat("Without the multiplier luck", a.Signed(g.LuckFreeNet), $"{SignedPct(g.LuckFreeRoi)} if {(Services.Poker.SpinPayouts.AnyShared(a.PlaceShares) ? "every game paid its place's share of" : "wins paid")} the average {Mult(em)}", Tone(g.LuckFreeNet)),
            new MoneyStat("Prize pools", Mult(g.AverageMultiplier), g.Games == 0 ? "" : $"wins drew {Mult(g.AverageWonMultiplier)} · biggest {Mult(g.BiggestMultiplier)}"),
            new MoneyStat("Pace", spinMinutes >= 15 && g.Games > 0 ? $"{Num(g.Games / (spinMinutes / 60), "0")} an hour" : "—",
                $"{Hours(spinMinutes)} played" + (g.AverageTables is { } t ? $" · {Tables(t)} at once" : "") + (g.AverageMinutes is { } am ? $" · {Minutes(am)} a game" : "")),
            new MoneyStat("Bought in", a.Money(g.BuyIns), $"{a.Money(g.Prizes)} back" + (g.AverageBuyIn is { } ab ? $" · {a.Money(Math.Round(ab, 2))} a game" : "")),
            new MoneyStat("Streak now", Run(swings.Best == 0 && swings.Worst == 0 ? 0 : CurrentRun(a.Rows)),
                g.Games == 0 ? "" : $"best {swings.Best} won in a row · worst {swings.Worst} without a win", Math.Sign(CurrentRun(a.Rows))),
            new MoneyStat("Pools under 10×", a.Signed(underTen), "the games your play decides most", Tone(underTen)),
        ];
        Points = SpinBuyInsPage.Curve(a.Rows, a);
        OnPropertyChanged(nameof(ChartCurrency));
        ChartNote = g.Games > 0 ? $"Each step is a game. The dashed line takes the multiplier luck out: where you'd be if every win had paid the average pool ({Mult(em)})." : "";
        Highlights = g.Games >= 40 ? a.Insights().Take(3).ToList() : [];
        var cards = new List<GambleBreakdown>();
        if (g.Games > 0)
        {
            cards.Add(new GambleBreakdown("Prize pools", Breakdown(a.ByMultiplier(), a, share: true)));
            cards.Add(new GambleBreakdown("Where you finished", Breakdown(a.ByPlace(), a, share: true)));
            if (a.ByLevel() is { Count: > 1 } byLevel) cards.Add(new GambleBreakdown("By buy-in", Breakdown(byLevel, a)));
            if (a.ByTables() is { Count: > 1 } tables) cards.Add(new GambleBreakdown("Tables at once", Breakdown(tables, a)));
            if (a.BySite() is { Count: > 1 } bySite) cards.Add(new GambleBreakdown("By site", Breakdown(bySite, a)));
        }
        Breakdowns = cards;
        var inPeriod = sessions.Where(e => (from == null || e.Date >= from) && (to == null || e.Date < to)).OrderByDescending(e => e.Date).ToList();
        HasMore = !_showAll && inPeriod.Count > PageSize;
        Sessions = [.. inPeriod.Take(_showAll ? int.MaxValue : PageSize).Select(e => new SpinSessionRow(e, data))];
        // the overview's last days (the Days view has them all)
        var lastDays = a.Rows.GroupBy(r => r.Start.Date).OrderByDescending(x => x.Key).Take(7).Select(x => SpinGroup.Of(x.Key.ToString("ddd d MMM", CultureInfo.CurrentCulture), x)).ToList();
        RecentDays = Groups("Recent days", "Day", lastDays, a, "Every day, the calendar and the best and worst days are in Days.", empty: "No games in this view yet");

        // The logger keeps its picks (buy-in, pool) between reloads.
        Logger ??= new SpinLogger(data.SpinCurrency, data.SpinGames(null, null).ToList(), game => Owner.LogLiveSpinAsync(game),
            () => Services.Poker.SpinPayouts.TableFor(Owner.Data ?? data, Live?.Venue));
        Logger.RefreshHint();
        Goals = SpinGoals.Of(data);
        RulesText = SpinGoals.Rules(data);
        var running = sessions.Where(e => e.Status == GambleStatus.Running).OrderByDescending(e => e.Date).FirstOrDefault();
        if (running == null) Live = null;
        else
        {
            if (Live?.Id != running.Id) Live = new SpinLiveSession(this, running);
            Live.Refresh(data, running);
            Logger.IsMax = Live.IsMax;
        }
        CurrentPage?.Refresh(a, data);
        RefreshPullText();
        if (IsSelected) PullOnOpen();
    }

    /// <summary>Groups as the overview's breakdown rows (count, net, a bar).</summary>
    private static List<GambleGroup> Breakdown(IReadOnlyList<SpinGroup> groups, SpinAnalysis a, bool share = false)
    {
        int total = Math.Max(1, groups.Sum(x => x.Games));
        int most = groups.Count == 0 ? 1 : Math.Max(1, groups.Max(x => x.Games));
        decimal top = groups.Count == 0 ? 0 : groups.Max(x => Math.Abs(x.Net));
        return groups.Select(x => new GambleGroup(x.Name, x.Games, x.BuyIns, x.Net, a.Signed(x.Net),
            $"{Plural(x.Games, "game", "games")} · {Pct((double)x.Games / total)} of games · won {Pct(x.WinRate)}" + (x.Roi is { } r ? $" · {SignedPct(r)} return" : ""),
            share ? (double)x.Games / most : top > 0 ? (double)(Math.Abs(x.Net) / top) : 0)).ToList();
    }

    private static int CurrentRun(IReadOnlyList<SpinRow> rows)
    {
        int run = 0;
        foreach (var r in rows.OrderBy(r => r.End)) run = r.IsWin ? (run > 0 ? run + 1 : 1) : (run < 0 ? run - 1 : -1);
        return run;
    }

    private static string Run(int run) => run switch
    {
        > 0 => run == 1 ? "1 won" : $"{run} won",
        < 0 => -run == 1 ? "1 without a win" : $"{-run} without a win",
        _ => "—"
    };
}
