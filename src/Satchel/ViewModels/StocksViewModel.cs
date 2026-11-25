using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>Opens Stocks at a section, a stock or a trade (search, Money, the palette, a price alert).</summary>
public sealed record StockTarget(string Section, int? StockId = null, int? TradeId = null);

/// <summary>One part of the Stocks tab, shown in the page's content area.</summary>
public abstract partial class StocksSection : ObservableObject
{
    protected StocksSection(StocksViewModel owner) => Owner = owner;

    public StocksViewModel Owner { get; }
    public abstract string Key { get; }
    public abstract string Title { get; }
    public abstract string Glyph { get; }
    public virtual string? Badge => null;

    [ObservableProperty] private bool _isSelected;

    public virtual void Refresh(StockData data) { }

    /// <summary>Ctrl+N while this section is open.</summary>
    public virtual void OnNew() => _ = Owner.BuyAsync(null);

    public void RaiseBadge() => OnPropertyChanged(nameof(Badge));
}

/// <summary>A stock as a row: its price, today's move, a month's sparkline, where it sits in its year's range, what you hold.</summary>
public sealed class StockRow
{
    public StockRow(Stock s, StockData data)
    {
        Stock = s;
        var q = s.Quote;
        Symbol = s.Symbol;
        Name = s.DisplayName == s.Symbol ? s.TypeText : s.DisplayName;
        Initials = Badge(s.Symbol);
        PriceText = q != null ? StockFormat.Price(q.Price, s.Currency) : "—";
        if (q is { PreviousClose: > 0 })
        {
            ChangeText = StockFormat.Pct(q.ChangeShare);
            ChangeAmountText = (q.Change >= 0 ? "+" : "") + StockFormat.Price(q.Change, s.Currency);
            IsUp = q.Change > 0.000001;
            IsDown = q.Change < -0.000001;
            Change = q.ChangeShare;
        }
        else ChangeText = s.QuoteError.Length > 0 ? "no price" : "";
        // A month of closes, with today's price at the end.
        var closes = s.History.Since(DateTime.Today.AddDays(-31)).Select(c => c.Close).ToList();
        if (q != null && (closes.Count == 0 || s.History.Days.LastOrDefault() < DateOnly.FromDateTime(q.At).DayNumber)) closes.Add(q.Price);
        Spark = closes;
        MonthUp = closes.Count >= 2 && closes[^1] >= closes[0];
        InRange = q?.InYearRange;
        RangeText = q is { YearLow: { } lo, YearHigh: { } hi } ? $"Year: {StockFormat.Price(lo, s.Currency)} – {StockFormat.Price(hi, s.Currency)}" : "";
        var shares = data.SharesEverywhere(s.Id);
        if (shares > 0)
        {
            var value = s.Price is { } p && data.Book.Fx(s.Currency) is { } fx ? data.Money(shares * p * fx) : "";
            OwnedText = $"{StockFormat.Shares(shares)} share{(shares == 1 ? "" : "s")}" + (value.Length > 0 ? " · " + value : "");
        }
        else OwnedText = "";
        var alerts = new List<string>();
        if (s.AlertAbove is { } above) alerts.Add($"above {StockFormat.Price(above, s.Currency)}");
        if (s.AlertBelow is { } below) alerts.Add($"below {StockFormat.Price(below, s.Currency)}");
        AlertText = alerts.Count > 0 ? "Alert " + string.Join(" or ", alerts) : "";
        Detail = string.Join(" · ", new[] { s.TypeText, s.Exchange, s.Currency }.Where(x => x.Length > 0).Distinct());
        Color = s.Color;
        IsStale = s.QuotedAt is not { } at || DateTime.Now - at > TimeSpan.FromDays(4);
        EventText = s.EventDate is { } d && d.Date >= DateTime.Today ? $"{(s.EventLabel.Length > 0 ? s.EventLabel : "Date")} {Format.FriendlyDay(d)}" : "";
    }

    public Stock Stock { get; }
    public string Symbol { get; }
    public string Name { get; }
    public string Initials { get; }
    public string Detail { get; }
    public string PriceText { get; }
    public string ChangeText { get; } = "";
    public string ChangeAmountText { get; } = "";
    public double Change { get; }
    public bool IsUp { get; }
    public bool IsDown { get; }
    public IReadOnlyList<double> Spark { get; }
    public bool MonthUp { get; }
    public double? InRange { get; }
    public bool HasRange => InRange != null;
    public string RangeText { get; }
    public string OwnedText { get; }
    public bool IsOwned => OwnedText.Length > 0;
    public string AlertText { get; }
    public bool HasAlert => AlertText.Length > 0;
    public string EventText { get; }
    public bool HasEvent => EventText.Length > 0;
    public string Color { get; }
    public bool IsStale { get; }

    /// <summary>"AAPL" → "AA", "VWCE.DE" → "VW", "BTC-USD" → "BT".</summary>
    public static string Badge(string symbol)
    {
        var letters = new string(symbol.TakeWhile(c => char.IsLetterOrDigit(c)).ToArray());
        if (letters.Length == 0) letters = symbol;
        return letters.Length <= 2 ? letters : letters[..2];
    }
}

/// <summary>A position in the active portfolio as a row.</summary>
public sealed class HoldingRow
{
    public HoldingRow(Position p, StockData data, decimal portfolioValue)
    {
        Position = p;
        var s = p.Stock;
        Stock = s;
        Symbol = s.Symbol;
        Name = s.DisplayName;
        Initials = StockRow.Badge(s.Symbol);
        Color = s.Color;
        SharesText = StockFormat.Shares(p.Shares) + (p.Shares == 1 ? " share" : " shares");
        AverageText = p.IsOpen ? $"avg {StockFormat.Price(p.AveragePrice, s.Currency)}" : "";
        PriceText = s.Price is { } price ? StockFormat.Price(price, s.Currency) : "—";
        var value = StockMath.ValueOf(p, data.Book);
        Value = value ?? p.Cost;
        ValueText = value is { } v ? data.Exact(v) : data.Exact(p.Cost) + " (cost)";
        CostText = $"cost {data.Exact(p.Cost)}";
        var gain = value is { } vv ? vv - p.Cost : 0;
        Gain = gain;
        GainText = value == null ? "no price" : data.Signed(Math.Round(gain, 2)) + (p.Cost > 0 ? $" · {StockFormat.Pct(gain / p.Cost)}" : "");
        IsUp = value != null && gain > 0.004m;
        IsDown = value != null && gain < -0.004m;
        Weight = portfolioValue > 0 && p.IsOpen ? (double)(Value / portfolioValue) : 0;
        WeightText = p.IsOpen ? StockFormat.Pct(Weight, sign: false) : "";
        var limit = data.Settings.MaxPositionPercent;
        // A fund already holds many companies: the limit is for single stocks.
        IsOverLimit = p.IsOpen && limit > 0 && Weight * 100 > limit && !s.IsFund;
        if (s.Quote is { PreviousClose: > 0 } q)
        {
            DayText = StockFormat.Pct(q.ChangeShare);
            DayUp = q.Change > 0;
            DayDown = q.Change < 0;
        }
        else DayText = "";
        var extra = new List<string>();
        if (p.Dividends > 0) extra.Add($"dividends {data.Money(p.Dividends)}");
        if (p.Realized != 0) extra.Add($"sales {data.Signed(Math.Round(p.Realized, 2))}");
        if (p.Since is { } since && p.IsOpen) extra.Add($"since {Format.Date(since)}");
        ExtraText = string.Join(" · ", extra);
        RealizedText = data.Signed(Math.Round(p.Realized + p.Dividends, 2));
        RealizedUp = p.Realized + p.Dividends > 0;
        RealizedDown = p.Realized + p.Dividends < 0;
        ClosedText = p.LastTrade is { } last ? $"sold out {Format.Date(last)} · {p.TradeCount} trades" : "";
    }

    public Position Position { get; }
    public Stock Stock { get; }
    public string Symbol { get; }
    public string Name { get; }
    public string Initials { get; }
    public string Color { get; }
    public string SharesText { get; }
    public string AverageText { get; }
    public string PriceText { get; }
    public decimal Value { get; }
    public string ValueText { get; }
    public string CostText { get; }
    public decimal Gain { get; }
    public string GainText { get; }
    public bool IsUp { get; }
    public bool IsDown { get; }
    public double Weight { get; }
    public string WeightText { get; }
    public bool IsOverLimit { get; }
    public string DayText { get; }
    public bool DayUp { get; }
    public bool DayDown { get; }
    public string ExtraText { get; }
    public bool HasExtra => ExtraText.Length > 0;
    public string RealizedText { get; }
    public bool RealizedUp { get; }
    public bool RealizedDown { get; }
    public string ClosedText { get; }
}

/// <summary>A portfolio in the side panel: its value now and today's move.</summary>
public sealed class PortfolioTile
{
    public PortfolioTile(StockPortfolio p, StockData data, bool active)
    {
        Portfolio = p;
        var (value, _) = data.Value(p);
        var state = data.State(p);
        ValueText = data.Money(value);
        var day = StockMath.DayChange(state, data.Book);
        var basis = value - day;
        DayText = day == 0 ? "" : StockFormat.Pct(basis > 0 ? day / basis : 0);
        IsUp = day > 0;
        IsDown = day < 0;
        IsActive = active;
    }

    public StockPortfolio Portfolio { get; }
    public string Name => Portfolio.DisplayName;
    public string Glyph => Portfolio.Glyph;
    public string Color => Portfolio.Color;
    public bool IsPractice => Portfolio.IsPractice;
    public string ValueText { get; }
    public string DayText { get; }
    public bool IsUp { get; }
    public bool IsDown { get; }
    public bool IsActive { get; }
}

/// <summary>A trade as a row.</summary>
public sealed class TradeRow
{
    public TradeRow(StockTrade t, StockData data, PortfolioState? state)
    {
        Trade = t;
        var stock = t.StockId is int id ? data.StockById.GetValueOrDefault(id) : null;
        var symbol = stock?.Symbol ?? "";
        var cur = stock?.Currency ?? data.Currency;
        Glyph = StockTrade.KindGlyph(t.Kind);
        Color = StockTrade.KindColor(t.Kind);
        KindText = StockTrade.KindName(t.Kind);
        var portfolio = data.PortfolioById.GetValueOrDefault(t.PortfolioId);
        PortfolioName = portfolio?.DisplayName ?? "";
        Title = t.Kind switch
        {
            StockTradeKind.Buy => $"Bought {StockFormat.Shares(t.Quantity)} {symbol}",
            StockTradeKind.Sell => $"Sold {StockFormat.Shares(t.Quantity)} {symbol}",
            StockTradeKind.Dividend => $"Dividend · {symbol}",
            StockTradeKind.Deposit => "Money in",
            StockTradeKind.Withdrawal => "Money out",
            StockTradeKind.Fee => "Fee",
            StockTradeKind.Interest => "Interest",
            _ => $"{symbol} · {StockFormat.Split(t.Quantity)}"
        };
        var parts = new List<string>();
        if (t.Kind is StockTradeKind.Buy or StockTradeKind.Sell)
        {
            parts.Add($"{StockFormat.Shares(t.Quantity)} × {StockFormat.Price(t.Price, cur)}");
            if (t.Fee > 0) parts.Add($"fee {data.Money(t.Fee)}");
            if (!string.Equals(cur, data.Currency, StringComparison.OrdinalIgnoreCase) && t.Fx != 1) parts.Add($"1 {cur} = {t.Fx.ToString("0.####", CultureInfo.CurrentCulture)} {data.Currency}");
        }
        if (t.Kind is StockTradeKind.Deposit or StockTradeKind.Withdrawal)
            parts.Add(t.TransferAccountId is int acc ? (t.Kind == StockTradeKind.Deposit ? "from " : "to ") + (data.AccountNames.GetValueOrDefault(acc) ?? "an account")
                                                     : "outside Satchel");
        if (stock != null && stock.Name.Length > 0 && t.Kind != StockTradeKind.Split) parts.Add(stock.Name);
        Detail = string.Join(" · ", parts);
        Note = t.Note;
        decimal effect = t.Kind switch
        {
            StockTradeKind.Buy or StockTradeKind.Fee or StockTradeKind.Withdrawal => -t.Total,
            StockTradeKind.Split => 0,
            _ => t.Total
        };
        AmountText = t.Kind == StockTradeKind.Split ? "" : data.Signed(effect);
        AmountIn = effect > 0;
        if (t.Kind == StockTradeKind.Sell && state?.RealizedByTrade.TryGetValue(t.Id, out var realized) == true)
        {
            ResultText = (realized >= 0 ? "made " : "lost ") + data.Money(Math.Abs(Math.Round(realized, 2)));
            IsUp = realized > 0;
            IsDown = realized < 0;
        }
        else ResultText = t.Kind switch
        {
            StockTradeKind.Buy => "cash → shares",
            StockTradeKind.Dividend or StockTradeKind.Interest => "income",
            _ => ""
        };
        DayText = Format.FriendlyDay(t.Date);
        InMoney = portfolio is { IsLinked: true } && t.Kind is not (StockTradeKind.Buy or StockTradeKind.Split);
    }

    public StockTrade Trade { get; }
    public string Glyph { get; }
    public string Color { get; }
    public string KindText { get; }
    public string Title { get; }
    public string Detail { get; }
    public bool HasDetail => Detail.Length > 0;
    public string Note { get; }
    public bool HasNote => Note.Length > 0;
    public string AmountText { get; }
    public bool AmountIn { get; }
    public string ResultText { get; }
    public bool IsUp { get; }
    public bool IsDown { get; }
    public string DayText { get; }
    public string PortfolioName { get; }
    /// <summary>It made an entry in Money (a sale's result, a dividend, a fee, money in or out of a linked portfolio).</summary>
    public bool InMoney { get; }
}

/// <summary>A month of trades.</summary>
public sealed record TradeMonth(string Title, IReadOnlyList<TradeRow> Rows, string Summary);

/// <summary>A headline as a row.</summary>
public sealed class NewsRow
{
    public NewsRow(StockNewsItem item, Stock? stock)
    {
        Item = item;
        Symbol = stock?.Symbol ?? "Market";
        Color = stock?.Color ?? "slate";
        Title = item.Title;
        Summary = item.Summary;
        Source = item.Source;
        WhenText = Format.Relative(item.PublishedAt);
    }

    public StockNewsItem Item { get; }
    public string Symbol { get; }
    public string Color { get; }
    public string Title { get; }
    public string Summary { get; }
    public bool HasSummary => Summary.Length > 0 && !Summary.StartsWith(Title, StringComparison.Ordinal);
    public string Source { get; }
    public string WhenText { get; }
    public bool IsUnread => !Item.IsRead;
    public bool IsStarred => Item.IsStarred;
}

/// <summary>
/// Stocks: a watchlist with prices, portfolios (a broker's real money, linked to a Money account, or practice money), trades
/// with the reason for each, news for what you follow, and your own rules. The side panel switches sections and portfolios;
/// a stock opens over the section.
/// </summary>
public sealed partial class StocksViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DispatcherTimer _reload;
    private bool _loaded, _disposed;

    public StocksViewModel(INavigator nav, StockService stocks, LedgerLinks links, Ledger ledger, DialogService dialogs, ToastService toasts, SettingsService settings)
    {
        _nav = nav;
        Service = stocks;
        Links = links;
        Ledger = ledger;
        Dialogs = dialogs;
        Toasts = toasts;
        Settings = settings;
        Overview = new StocksOverviewViewModel(this);
        Watchlist = new StocksWatchlistViewModel(this);
        Holdings = new StocksHoldingsViewModel(this);
        Trades = new StocksTradesViewModel(this);
        News = new StocksNewsViewModel(this);
        Plan = new StocksPlanViewModel(this);
        Sections = [Overview, Watchlist, Holdings, Trades, News, Plan];
        _reload = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        _reload.Tick += async (_, _) => { _reload.Stop(); await ReloadAsync(); };
        Service.Changed += OnChanged;
        Service.RefreshingChanged += OnRefreshing;
        Links.PortfolioChanged += OnChanged;
    }

    public override string Title => "Stocks";
    public INavigator Navigator => _nav;
    public StockService Service { get; }
    public LedgerLinks Links { get; }
    public Ledger Ledger { get; }
    public DialogService Dialogs { get; }
    public ToastService Toasts { get; }
    public SettingsService Settings { get; }

    public StocksOverviewViewModel Overview { get; }
    public StocksWatchlistViewModel Watchlist { get; }
    public StocksHoldingsViewModel Holdings { get; }
    public StocksTradesViewModel Trades { get; }
    public StocksNewsViewModel News { get; }
    public StocksPlanViewModel Plan { get; }
    public IReadOnlyList<StocksSection> Sections { get; }

    public ObservableCollection<PortfolioTile> PortfolioTiles { get; } = [];

    [ObservableProperty] private StocksSection? _current;
    [ObservableProperty] private StockData? _data;
    /// <summary>A stock opened over the section (null = the section).</summary>
    [ObservableProperty] private StockDetailViewModel? _detail;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _isRefreshing;
    [ObservableProperty] private string _activeName = "";
    [ObservableProperty] private bool _activeIsPractice;
    [ObservableProperty] private string _activeValueText = "";
    [ObservableProperty] private string _activeDayText = "";
    [ObservableProperty] private bool _activeUp;
    [ObservableProperty] private bool _activeDown;

    public string Currency => Settings.Current.Currency;
    public StockPortfolio? Active => Data?.Active;
    public bool HasPortfolios => PortfolioTiles.Count > 0;
    public bool HasDetail => Detail != null;
    public bool IsOnline => Service.IsOnline;

    partial void OnCurrentChanged(StocksSection? oldValue, StocksSection? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue == null) return;
        newValue.IsSelected = true;
        Settings.Current.StocksSection = newValue.Key;
        Detail = null;
        if (Data != null) newValue.Refresh(Data);
    }

    partial void OnDetailChanged(StockDetailViewModel? oldValue, StockDetailViewModel? newValue)
    {
        oldValue?.Dispose();
        OnPropertyChanged(nameof(HasDetail));
    }

    public override object? ReloadParameter => Detail != null ? new StockTarget(Current?.Key ?? "Overview", Detail.Stock.Id) : Current == null ? null : new StockTarget(Current.Key);

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded)
        {
            await ReloadAsync();
            _loaded = true;
            // Prices that are older than the update interval: fetch them now (the page shows the last ones meanwhile).
            if (Service.LastRefresh is not { } last || DateTime.Now - last > TimeSpan.FromMinutes(Service.Settings.QuoteMinutes)) _ = Service.RefreshAsync();
        }
        switch (parameter)
        {
            case StockTarget t:
                Show(t.Section.Length > 0 ? t.Section : Current?.Key ?? "Overview");
                if (t.StockId is int sid && Data?.StockById.GetValueOrDefault(sid) is { } stock) OpenStock(stock);
                if (t.TradeId is int tid && Data?.Trades.FirstOrDefault(x => x.Id == tid) is { } trade) await EditTradeAsync(trade);
                break;
            case "buy": await BuyAsync(null); break;
            case "watch": Show("Watchlist"); await AddToWatchlistAsync(); break;
            case "practice": Show("Overview"); await NewPortfolioAsync(practice: true); break;
            case string key when Sections.Any(s => s.Key == key): Show(key); break;
            default:
                if (Current == null) Show(Settings.Current.StocksSection);
                break;
        }
    }

    public override void OnNewShortcut()
    {
        if (Detail != null) { _ = BuyAsync(Detail.Stock); return; }
        (Current ?? Overview).OnNew();
    }

    public override bool OnEscape()
    {
        if (Detail == null) return false;
        Detail = null;
        return true;
    }

    public void Show(string key) => Current = Sections.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)) ?? Overview;

    [RelayCommand] private void SelectSection(string? key) => Show(key ?? "Overview");

    private void OnChanged()
    {
        if (_disposed) return;
        _reload.Stop();
        _reload.Start();
    }

    private void OnRefreshing()
    {
        IsRefreshing = Service.IsRefreshing;
        StatusText = Service.StatusText();
    }

    public async Task ReloadAsync()
    {
        var data = await Service.LoadAsync();
        if (_disposed) return;
        Data = data;
        StatusText = Service.StatusText();
        IsRefreshing = Service.IsRefreshing;
        var active = data.Active;
        PortfolioTiles.Clear();
        foreach (var p in data.OpenPortfolios) PortfolioTiles.Add(new PortfolioTile(p, data, p.Id == active?.Id));
        OnPropertyChanged(nameof(HasPortfolios));
        OnPropertyChanged(nameof(Active));
        OnPropertyChanged(nameof(IsOnline));
        if (active != null)
        {
            var tile = PortfolioTiles.First(t => t.Portfolio.Id == active.Id);
            ActiveName = active.DisplayName;
            ActiveIsPractice = active.IsPractice;
            ActiveValueText = tile.ValueText;
            ActiveDayText = tile.DayText.Length > 0 ? tile.DayText + " today" : "";
            ActiveUp = tile.IsUp;
            ActiveDown = tile.IsDown;
        }
        else
        {
            ActiveName = "";
            ActiveValueText = "";
            ActiveDayText = "";
            ActiveUp = ActiveDown = false;
        }
        if (Current == null) Show(Settings.Current.StocksSection);
        else Current.Refresh(data);
        Detail?.Refresh(data);
        foreach (var s in Sections) s.RaiseBadge();
    }

    // ----- portfolios -----

    [RelayCommand]
    private async Task SelectPortfolio(PortfolioTile? tile)
    {
        if (tile == null) return;
        Service.Settings.ActivePortfolioId = tile.Portfolio.Id;
        await Service.SaveSettingsAsync();
    }

    [RelayCommand] private Task NewPortfolio() => NewPortfolioAsync(practice: false);
    [RelayCommand] private Task NewPractice() => NewPortfolioAsync(practice: true);

    public async Task NewPortfolioAsync(bool practice)
    {
        var accounts = await Service.MoneyAccountsAsync();
        var dialog = new PortfolioDialogViewModel(null, accounts, Currency, practice, Data?.Portfolios.Count(p => p.IsPractice) ?? 0);
        if (await Dialogs.ShowAsync(dialog) is not true) return;
        var p = new StockPortfolio { SortOrder = (Data?.Portfolios.Count ?? 0) + 1 };
        await ApplyPortfolioAsync(dialog, p);
        Service.Settings.ActivePortfolioId = p.Id;
        await Service.SaveSettingsAsync();
        Toasts.Success(p.IsPractice
            ? $"{p.DisplayName}: {Amounts.Format(p.StartingCash, Currency)} of play money — buy at today's prices and see how it goes"
            : p.MoneyAccountId != null ? $"{p.DisplayName} is ready — its results go to Money" : $"{p.DisplayName} is ready");
    }

    [RelayCommand]
    public async Task EditPortfolio(StockPortfolio? portfolio)
    {
        portfolio ??= Active;
        if (portfolio == null) return;
        var accounts = await Service.MoneyAccountsAsync();
        var dialog = new PortfolioDialogViewModel(portfolio, accounts, Currency, portfolio.IsPractice, 0);
        var result = await Dialogs.ShowAsync(dialog);
        if (result is "delete")
        {
            int trades = Data?.TradesOf(portfolio).Count() ?? 0;
            if (!await Dialogs.ConfirmAsync($"Delete {portfolio.DisplayName}?",
                    trades == 0 ? "It has no trades." : $"Its {trades} trades go with it{(portfolio.IsLinked ? ", and so do the entries they made in Money" : "")}. Archiving keeps them.", "Delete", danger: true))
                return;
            await Service.DeletePortfolioAsync(portfolio);
            Toasts.Info($"{portfolio.DisplayName} deleted");
            return;
        }
        if (result is "archive")
        {
            portfolio.IsArchived = !portfolio.IsArchived;
            await Service.SavePortfolioAsync(portfolio);
            return;
        }
        if (result is not true) return;
        await ApplyPortfolioAsync(dialog, portfolio);
    }

    private async Task ApplyPortfolioAsync(PortfolioDialogViewModel dialog, StockPortfolio p)
    {
        dialog.ApplyTo(p);
        if (dialog.CreateAccount)
        {
            var account = await Service.CreateMoneyAccountAsync(dialog.AccountName);
            p.MoneyAccountId = account.Id;
        }
        await Service.SavePortfolioAsync(p);
    }

    // ----- trades -----

    /// <summary>A portfolio to trade in: the active one, else a new one (practice or real) first.</summary>
    private async Task<StockPortfolio?> PortfolioForTradeAsync()
    {
        if (Data is not { } data) return null;
        if (data.Active is { } active) return active;
        var choice = await Dialogs.ShowAsync(new PickDialogViewModel("Where does it go?", "A trade belongs to a portfolio. Start one first:",
        [
            new PickOption("Practice money", "Try it with play money and real prices — nothing real is at stake", Glyphs.Education, "practice", "green"),
            new PickOption("My broker account", "Real money: its results go to an account in Money", Glyphs.Work, "real", "blue")
        ], null));
        if (choice is not PickOption { Value: string kind }) return null;
        await NewPortfolioAsync(kind == "practice");
        await ReloadAsync();
        return Data?.Active;
    }

    public async Task BuyAsync(Stock? stock) => await TradeAsync(StockTradeKind.Buy, stock);
    public async Task SellAsync(Stock? stock) => await TradeAsync(StockTradeKind.Sell, stock);

    [RelayCommand] private Task Buy(Stock? stock) => BuyAsync(stock);
    [RelayCommand] private Task Sell(Stock? stock) => SellAsync(stock);
    [RelayCommand] private Task Dividend(Stock? stock) => TradeAsync(StockTradeKind.Dividend, stock);
    [RelayCommand] private Task Deposit() => TradeAsync(StockTradeKind.Deposit, null);
    [RelayCommand] private Task Withdraw() => TradeAsync(StockTradeKind.Withdrawal, null);
    [RelayCommand] private Task Fee() => TradeAsync(StockTradeKind.Fee, null);
    [RelayCommand] private Task Interest() => TradeAsync(StockTradeKind.Interest, null);
    [RelayCommand] private Task Split(Stock? stock) => TradeAsync(StockTradeKind.Split, stock);

    public async Task TradeAsync(StockTradeKind kind, Stock? stock)
    {
        if (await PortfolioForTradeAsync() is not { } portfolio || Data is not { } data) return;
        if (kind == StockTradeKind.Sell && stock != null && data.State(portfolio).SharesOf(stock.Id) <= 0)
        {
            Toasts.Info($"There are no {stock.Symbol} shares in {portfolio.DisplayName} to sell");
            return;
        }
        var accounts = await Service.MoneyAccountsAsync();
        var dialog = new TradeDialogViewModel(Service, data, portfolio, kind, stock, null, accounts);
        if (await Dialogs.ShowAsync(dialog) is not true) return;
        var trades = dialog.BuildTrades();
        await Service.AddTradesAsync(trades);
        Toasts.Show(dialog.SummaryText(), ToastKind.Success, "Undo", async () => await Service.DeleteTradesAsync(trades), durationMs: 6000);
        if (dialog.WarnText is { Length: > 0 } warn) Toasts.Show(warn, ToastKind.Warning, durationMs: 9000, title: "Your limit");
    }

    public async Task EditTradeAsync(StockTrade trade)
    {
        if (Data is not { } data || data.PortfolioById.GetValueOrDefault(trade.PortfolioId) is not { } portfolio) return;
        var stock = trade.StockId is int id ? data.StockById.GetValueOrDefault(id) : null;
        var accounts = await Service.MoneyAccountsAsync();
        var dialog = new TradeDialogViewModel(Service, data, portfolio, trade.Kind, stock, trade, accounts);
        var result = await Dialogs.ShowAsync(dialog);
        if (result is "delete") { await DeleteTradeAsync(trade); return; }
        if (result is not true) return;
        dialog.ApplyTo(trade);
        await Service.UpdateTradeAsync(trade);
        Toasts.Success("Saved");
    }

    [RelayCommand] private Task OpenTrade(TradeRow? row) => row == null ? Task.CompletedTask : EditTradeAsync(row.Trade);
    [RelayCommand] private Task DeleteTrade(TradeRow? row) => row == null ? Task.CompletedTask : DeleteTradeAsync(row.Trade);

    public async Task DeleteTradeAsync(StockTrade trade)
    {
        var undo = await Service.DeleteTradesAsync([trade]);
        Toasts.Show($"{StockTrade.KindName(trade.Kind)} deleted", ToastKind.Info, "Undo", async () => await undo(), durationMs: 6000);
    }

    // ----- stocks -----

    [RelayCommand] private Task AddToWatchlist() => AddToWatchlistAsync();

    public async Task AddToWatchlistAsync()
    {
        var dialog = new StockSearchDialogViewModel(Service.Market, Data, "Add to the watchlist");
        if (await Dialogs.ShowAsync(dialog) is not SymbolMatch pick) return;
        var stock = await Service.AddStockAsync(pick.Symbol, pick.Name, pick.Exchange, pick.Type);
        Toasts.Success(stock.Price is { } p ? $"{stock.Symbol} added · {StockFormat.Price(p, stock.Currency)}" : $"{stock.Symbol} added — its price comes with the next update");
    }

    [RelayCommand]
    public void OpenStock(Stock? stock)
    {
        if (stock == null || Data == null) return;
        Detail = new StockDetailViewModel(this, stock);
        Detail.Refresh(Data);
    }

    [RelayCommand] private void OpenRow(StockRow? row) => OpenStock(row?.Stock);
    [RelayCommand] private void OpenHolding(HoldingRow? row) => OpenStock(row?.Stock);
    [RelayCommand] private void CloseDetail() => Detail = null;

    [RelayCommand]
    public async Task EditStock(Stock? stock)
    {
        if (stock == null) return;
        var dialog = new StockEditDialogViewModel(stock);
        var result = await Dialogs.ShowAsync(dialog);
        if (result is "delete") { await RemoveStockAsync(stock); return; }
        if (result is not true) return;
        dialog.ApplyTo(stock);
        await Service.SaveStockAsync(stock);
    }

    /// <summary>Off the watchlist; a stock without trades is deleted (with undo), one with trades stays in Holdings and Trades.</summary>
    public async Task RemoveStockAsync(Stock stock)
    {
        if (Data?.HasTrades(stock.Id) == true)
        {
            if (!stock.IsWatched) { Toasts.Info($"{stock.Symbol} has trades — delete them first to remove it"); return; }
            stock.IsWatched = false;
            await Service.SaveFieldsAsync(stock, nameof(Stock.IsWatched));
            Toasts.Info($"{stock.Symbol} is off the watchlist (its trades keep it in Holdings and Trades)");
            return;
        }
        if (Detail?.Stock.Id == stock.Id) Detail = null;
        var undo = await Service.DeleteStockAsync(stock);
        if (undo != null) Toasts.Show($"{stock.Symbol} removed", ToastKind.Info, "Undo", async () => await undo(), durationMs: 6000);
    }

    [RelayCommand]
    private async Task ToggleWatch(Stock? stock)
    {
        if (stock == null) return;
        if (stock.IsWatched) { await RemoveStockAsync(stock); return; }
        stock.IsWatched = true;
        await Service.SaveFieldsAsync(stock, nameof(Stock.IsWatched));
        Toasts.Success($"{stock.Symbol} is on the watchlist");
    }

    [RelayCommand]
    private async Task RefreshPrices()
    {
        if (!Service.IsOnline) { Toasts.Info(Service.StatusText()); return; }
        var ok = await Service.RefreshAsync(force: true);
        await Service.RefreshNewsAsync(force: true);
        if (!ok) Toasts.Warning(Service.LastError.Length > 0 ? Service.LastError : "Couldn't update the prices");
    }

    public void Dispose()
    {
        _disposed = true;
        _reload.Stop();
        Detail = null;
        Service.Changed -= OnChanged;
        Service.RefreshingChanged -= OnRefreshing;
        Links.PortfolioChanged -= OnChanged;
    }
}
