using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>A search result in the "find a stock" dialog.</summary>
public sealed record SearchHit(SymbolMatch Match, bool Have)
{
    public string Symbol => Match.Symbol;
    public string Name => Match.Name.Length > 0 ? Match.Name : Match.Symbol;
    public string Detail => Match.Detail;
    public string Initials => StockRow.Badge(Match.Symbol);
}

/// <summary>
/// Finds a stock or fund by name or ticker (Yahoo Finance's search). With an empty box it shows a few broad index funds —
/// the usual first step — as examples. Returns the <see cref="SymbolMatch"/> picked.
/// </summary>
public sealed partial class StockSearchDialogViewModel : DialogViewModel
{
    private readonly MarketData _market;
    private readonly HashSet<string> _have;
    private readonly DispatcherTimer _debounce;
    private CancellationTokenSource? _cts;

    public StockSearchDialogViewModel(MarketData market, StockData? data, string heading)
    {
        _market = market;
        Heading = heading;
        _have = data?.Stocks.Where(s => s.IsWatched).Select(s => s.Symbol).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        IsOnline = market.IsAvailable;
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _debounce.Tick += async (_, _) => { _debounce.Stop(); await SearchAsync(); };
        Examples =
        [
            Hit("VWCE.DE", "Vanguard FTSE All-World (accumulating)", "ETF", "about 3,700 companies in 50 countries"),
            Hit("EUNL.DE", "iShares Core MSCI World (accumulating)", "ETF", "about 1,400 companies in 23 developed countries"),
            Hit("SXR8.DE", "iShares Core S&P 500 (accumulating)", "ETF", "the 500 biggest US companies"),
            Hit("VUAA.DE", "Vanguard S&P 500 (accumulating)", "ETF", "the 500 biggest US companies"),
        ];
    }

    private SearchHit Hit(string symbol, string name, string type, string what) =>
        new(new SymbolMatch(symbol, name, "Xetra · EUR", type, what), _have.Contains(symbol));

    public string Heading { get; }
    public override double DialogWidth => 580;
    public bool IsOnline { get; }
    public IReadOnlyList<SearchHit> Examples { get; }
    public ObservableCollection<SearchHit> Results { get; } = [];

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private bool _isSearching;
    [ObservableProperty] private string _message = "";

    public bool ShowExamples => Query.Trim().Length == 0;
    /// <summary>What's typed looks like a ticker: it can be used as it is (for one the search doesn't find).</summary>
    public bool CanUseTyped => Query.Trim() is { Length: > 0 and <= 16 } q && q.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '=' or '^');
    public string UseTypedText => $"Use “{Query.Trim().ToUpperInvariant()}” as it is";

    partial void OnQueryChanged(string value)
    {
        Message = "";
        OnPropertyChanged(nameof(ShowExamples));
        OnPropertyChanged(nameof(CanUseTyped));
        OnPropertyChanged(nameof(UseTypedText));
        _debounce.Stop();
        if (value.Trim().Length == 0) { Results.Clear(); return; }
        _debounce.Start();
    }

    private async Task SearchAsync()
    {
        var q = Query.Trim();
        if (q.Length == 0) return;
        if (!IsOnline) { Message = "Offline: type the ticker exactly (for example AAPL or VWCE.DE) and use it as it is."; return; }
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        IsSearching = true;
        try
        {
            var found = await _market.SearchAsync(q, cts.Token);
            if (cts.IsCancellationRequested) return;
            Results.Clear();
            foreach (var m in found) Results.Add(new SearchHit(m, _have.Contains(m.Symbol)));
            Message = found.Count == 0 ? "Nothing found — check the spelling, or type the exact ticker with its exchange (VWCE.DE is Xetra, .AS Amsterdam, .L London)." : "";
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (!cts.IsCancellationRequested) IsSearching = false;
        }
    }

    [RelayCommand] private void Pick(SearchHit? hit) { if (hit != null) Close(hit.Match); }

    [RelayCommand]
    private void UseTyped()
    {
        if (CanUseTyped) Close(new SymbolMatch(Query.Trim().ToUpperInvariant(), "", "", "", ""));
    }

    /// <summary>Enter: the first result (or the ticker as typed).</summary>
    [RelayCommand]
    private void Accept()
    {
        if (Results.FirstOrDefault() is { } first) Close(first.Match);
        else UseTyped();
    }

    protected override void OnClosing(object? result)
    {
        _debounce.Stop();
        _cts?.Cancel();
    }
}

/// <summary>One of your rules, to tick before a buy.</summary>
public sealed partial class RuleCheck(string text) : ObservableObject
{
    public string Text { get; } = text;
    [ObservableProperty] private bool _isChecked;
}

/// <summary>
/// A buy, a sale, a dividend, money in or out, a fee, interest or a split. It fills in today's price (or that day's) and
/// the exchange rate, shows what you hold and the cash, warns when one stock would pass your limit, asks you to tick your
/// rules before a real buy, and — when a buy costs more than the cash — adds the money it needs as "money in" from the
/// account you pick. Returns true when saved, "delete" from an existing trade.
/// </summary>
public sealed partial class TradeDialogViewModel : DialogViewModel
{
    private readonly StockService _svc;
    private readonly StockData _data;
    private readonly StockTrade? _existing;
    private readonly List<Stock> _created = [];
    private PortfolioState _base;
    private bool _quiet, _totalTouched, _fxTouched, _priceTouched;
    private CancellationTokenSource? _fxCts;

    public TradeDialogViewModel(StockService svc, StockData data, StockPortfolio portfolio, StockTradeKind kind, Stock? stock, StockTrade? existing, List<MoneyAccount> accounts)
    {
        _svc = svc;
        _data = data;
        _existing = existing;
        IsEdit = existing != null;
        Portfolios = data.OpenPortfolios.ToList();
        if (!Portfolios.Contains(portfolio)) Portfolios.Add(portfolio);
        // Money comes from (or goes to) your other accounts — not the broker's own.
        Accounts = [new Choice<int>(0, "Outside Satchel (or already at the broker)"),
            .. accounts.Where(a => a.Id != portfolio.MoneyAccountId).Select(a => new Choice<int>(a.Id, a.Name, a.Glyph))];
        _quiet = true;
        _portfolio = portfolio;
        _kind = kind;
        _base = BaseState(portfolio);
        _date = existing?.Date.Date ?? DateTime.Today;
        _pickedStock = stock;
        if (existing != null)
        {
            _sharesText = existing.Quantity == 0 ? "" : Amounts.Edit(existing.Quantity);
            _priceText = existing.Price == 0 ? "" : existing.Price.ToString("0.######", CultureInfo.InvariantCulture);
            _feeText = existing.Fee == 0 ? "" : Amounts.Edit(existing.Fee);
            _fxText = existing.Fx == 1 ? "" : existing.Fx.ToString("0.######", CultureInfo.InvariantCulture);
            _totalText = Amounts.Edit(existing.Total);
            _accountId = existing.TransferAccountId ?? 0;
            _note = existing.Note;
            _totalTouched = _fxTouched = _priceTouched = true;
        }
        else
        {
            // Money in from where it came last time, else a current account, else Money's default one.
            var last = data.TradesOf(portfolio).Where(t => t.Kind is StockTradeKind.Deposit or StockTradeKind.Withdrawal && t.TransferAccountId != null)
                .OrderByDescending(t => t.Date).Select(t => t.TransferAccountId).FirstOrDefault();
            var usable = accounts.Where(a => a.Id != portfolio.MoneyAccountId).ToList();
            _accountId = last is int lastId && usable.Any(a => a.Id == lastId) ? lastId
                : usable.FirstOrDefault(a => a.Type == MoneyAccountType.Checking)?.Id ?? usable.FirstOrDefault(a => a.IsDefault)?.Id ?? usable.FirstOrDefault()?.Id ?? 0;
            _topUpAccountId = _accountId;
        }
        FillStocks();
        if (stock != null && kind == StockTradeKind.Sell && existing == null) _sharesText = Amounts.Edit(_base.SharesOf(stock.Id));
        foreach (var r in data.Settings.Rules) Rules.Add(new RuleCheck(r));
        _quiet = false;
        if (existing == null && stock != null) DefaultPrice();
        _ = LoadFxAsync();
        Recompute();
    }

    public bool IsEdit { get; }
    public string Heading => IsEdit ? "Edit trade" : Kind switch
    {
        StockTradeKind.Buy => "Buy",
        StockTradeKind.Sell => "Sell",
        StockTradeKind.Dividend => "A dividend",
        StockTradeKind.Deposit => "Money in",
        StockTradeKind.Withdrawal => "Money out",
        StockTradeKind.Fee => "A fee",
        StockTradeKind.Interest => "Interest",
        _ => "A split"
    };
    public override double DialogWidth => 600;
    public string Currency => _data.Currency;
    public string CurrencySymbol => Amounts.Symbol(_data.Currency);
    public List<StockPortfolio> Portfolios { get; }
    public bool HasPortfolioChoice => Portfolios.Count > 1;
    public List<Choice<int>> Accounts { get; }
    public ObservableCollection<Stock> StockChoices { get; } = [];
    public ObservableCollection<RuleCheck> Rules { get; } = [];

    public IReadOnlyList<Choice<StockTradeKind>> Kinds { get; } =
    [
        new(StockTradeKind.Buy, "Buy"), new(StockTradeKind.Sell, "Sell"), new(StockTradeKind.Dividend, "Dividend"), new(StockTradeKind.Deposit, "Money in"),
        new(StockTradeKind.Withdrawal, "Money out"), new(StockTradeKind.Fee, "Fee"), new(StockTradeKind.Interest, "Interest"), new(StockTradeKind.Split, "Split")
    ];

    [ObservableProperty] private StockPortfolio _portfolio;
    [ObservableProperty] private StockTradeKind _kind;
    [ObservableProperty] private Stock? _pickedStock;
    [ObservableProperty] private DateTime _date;
    [ObservableProperty] private string _sharesText = "";
    [ObservableProperty] private string _priceText = "";
    [ObservableProperty] private string _feeText = "";
    [ObservableProperty] private string _fxText = "";
    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private int _accountId;
    [ObservableProperty] private int _topUpAccountId;
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string _heldText = "";
    [ObservableProperty] private string _cashText = "";
    [ObservableProperty] private string _impactText = "";
    [ObservableProperty] private bool _isOverLimit;
    [ObservableProperty] private string _resultText = "";
    [ObservableProperty] private bool _resultUp;
    [ObservableProperty] private bool _resultDown;
    [ObservableProperty] private string _fxHint = "";
    [ObservableProperty] private string _priceHint = "";
    [ObservableProperty] private string _topUpText = "";
    [ObservableProperty] private bool _needsTopUp;
    [ObservableProperty] private string _splitHint = "";
    [ObservableProperty] private string _dividendHint = "";
    [ObservableProperty] private bool _isFinding;

    /// <summary>After saving: the limit passed (for a warning toast).</summary>
    public string WarnText { get; private set; } = "";

    public bool IsPractice => Portfolio.IsPractice;
    public bool HasStock => Kind is StockTradeKind.Buy or StockTradeKind.Sell or StockTradeKind.Dividend or StockTradeKind.Split;
    public bool HasShares => Kind is StockTradeKind.Buy or StockTradeKind.Sell or StockTradeKind.Split;
    public bool HasPrice => Kind is StockTradeKind.Buy or StockTradeKind.Sell;
    public bool IsCashMove => Kind is StockTradeKind.Deposit or StockTradeKind.Withdrawal;
    public bool HasAccountPick => IsCashMove && !IsPractice;
    public bool IsForeign => HasPrice && PickedStock != null && !string.Equals(PickedStock.Currency, _data.Currency, StringComparison.OrdinalIgnoreCase);
    public bool ShowChecklist => Kind == StockTradeKind.Buy && !IsPractice && !IsEdit && _data.Settings.ChecklistBeforeBuy && Rules.Count > 0;
    public string StockCurrency => PickedStock?.Currency ?? _data.Currency;
    public string SharesLabel => Kind == StockTradeKind.Split ? "New shares for each one you had (4 for a 4-for-1 split; 0.1 for 1-for-10)" : "Shares (fractions are fine)";
    public string PriceLabel => $"Price of one share ({PickedStock?.Currency ?? ""})";
    public string TotalLabel => Kind switch
    {
        StockTradeKind.Buy => $"What it cost in all, fee included ({CurrencySymbol})",
        StockTradeKind.Sell => $"What you got, after the fee ({CurrencySymbol})",
        StockTradeKind.Dividend => $"What arrived, after any tax held back ({CurrencySymbol})",
        StockTradeKind.Deposit => $"How much went in ({CurrencySymbol})",
        StockTradeKind.Withdrawal => $"How much came out ({CurrencySymbol})",
        StockTradeKind.Fee => $"The fee ({CurrencySymbol})",
        StockTradeKind.Interest => $"Interest paid ({CurrencySymbol})",
        _ => ""
    };
    public string AccountLabel => Kind == StockTradeKind.Deposit ? "From" : "To";
    public string NotePlaceholder => Kind switch
    {
        StockTradeKind.Buy => "Why are you buying? What would make you sell? (You'll be glad you wrote it.)",
        StockTradeKind.Sell => "Why are you selling — and what did you learn?",
        _ => "A note — optional"
    };
    public bool HasTotal => Kind != StockTradeKind.Split;
    public string MoneyNote => Portfolio.IsLinked
        ? Kind switch
        {
            StockTradeKind.Buy => "Not an expense in Money: the money is still yours, as shares.",
            StockTradeKind.Sell => "Money gets what the sale made or lost.",
            StockTradeKind.Split => "",
            StockTradeKind.Deposit or StockTradeKind.Withdrawal => AccountId == 0 ? "Money: the broker account's balance changes; not counted as income or spending." : "Money: a transfer between the two accounts.",
            _ => "Goes into Money."
        }
        : Portfolio.IsPractice ? "Practice money — nothing goes to Money." : "This portfolio isn't in Money.";

    partial void OnPortfolioChanged(StockPortfolio value)
    {
        _base = BaseState(value);
        FillStocks();
        RaiseKind();
        Recompute();
    }

    partial void OnKindChanged(StockTradeKind value)
    {
        FillStocks();
        RaiseKind();
        if (value == StockTradeKind.Sell && PickedStock != null && SharesText.Length == 0) SharesText = Amounts.Edit(_base.SharesOf(PickedStock.Id));
        if (!_priceTouched) DefaultPrice();
        Recompute();
    }

    private void RaiseKind()
    {
        foreach (var n in new[] { nameof(Heading), nameof(HasStock), nameof(HasShares), nameof(HasPrice), nameof(IsCashMove), nameof(HasAccountPick), nameof(IsForeign), nameof(ShowChecklist),
                     nameof(SharesLabel), nameof(TotalLabel), nameof(AccountLabel), nameof(NotePlaceholder), nameof(HasTotal), nameof(MoneyNote), nameof(IsPractice), nameof(PriceLabel), nameof(StockCurrency) })
            OnPropertyChanged(n);
    }

    partial void OnPickedStockChanged(Stock? value)
    {
        if (_quiet) return;
        _fxTouched = false;
        _priceTouched = false;
        if (Kind == StockTradeKind.Sell && value != null) SharesText = Amounts.Edit(_base.SharesOf(value.Id));
        DefaultPrice();
        RaiseKind();
        _ = LoadFxAsync();
        Recompute();
    }

    partial void OnDateChanged(DateTime value)
    {
        if (_quiet) return;
        if (!_priceTouched) DefaultPrice();
        if (!_fxTouched) _ = LoadFxAsync();
        Recompute();
    }

    partial void OnSharesTextChanged(string value) { if (!_quiet) Recompute(); }
    partial void OnPriceTextChanged(string value) { if (!_quiet) { _priceTouched = true; Recompute(); } }
    partial void OnFeeTextChanged(string value) { if (!_quiet) Recompute(); }
    partial void OnFxTextChanged(string value) { if (!_quiet) { _fxTouched = true; Recompute(); } }
    partial void OnAccountIdChanged(int value) => OnPropertyChanged(nameof(MoneyNote));

    partial void OnTotalTextChanged(string value)
    {
        if (_quiet) return;
        // Typed by hand: it's what the broker charged (the shares × price stops filling it in).
        _totalTouched = value.Trim().Length > 0;
        Recompute();
    }

    /// <summary>The portfolio without the trade being edited (so "you have" and "cash" are what they were before it).</summary>
    private PortfolioState BaseState(StockPortfolio p) =>
        StockMath.Replay(p, _data.TradesOf(p).Where(t => t.Id != _existing?.Id), _data.StockById);

    /// <summary>The stocks to pick: held in this portfolio first, then the watchlist, then the rest. A sale only offers what's held.</summary>
    private void FillStocks()
    {
        var keep = PickedStock;
        var held = _base.Open.Select(p => p.Stock).OrderBy(s => s.Symbol, StringComparer.OrdinalIgnoreCase).ToList();
        IEnumerable<Stock> list = Kind == StockTradeKind.Sell && !IsEdit ? held
            : held.Concat(_data.Watchlist.Where(s => !held.Contains(s))).Concat(_data.Stocks.Where(s => !s.IsWatched && !held.Contains(s)).OrderBy(s => s.Symbol, StringComparer.OrdinalIgnoreCase));
        _quiet = true;
        StockChoices.Clear();
        foreach (var s in list.Concat(_created).Distinct()) StockChoices.Add(s);
        if (keep != null && !StockChoices.Contains(keep)) StockChoices.Add(keep);
        _quiet = false;
#pragma warning disable MVVMTK0034 // the same object again after the list was rebuilt
        _pickedStock = keep;
#pragma warning restore MVVMTK0034
        OnPropertyChanged(nameof(PickedStock));
    }

    /// <summary>Today's price, or the close on the day of an earlier trade.</summary>
    private void DefaultPrice()
    {
        if (PickedStock is not { } s || !HasPrice) { PriceHint = ""; return; }
        double? price = Date.Date >= DateTime.Today.AddDays(-1) && s.Quote != null ? s.Quote.Price : s.History.CloseOn(Date);
        _quiet = true;
        PriceText = price is > 0 ? Math.Round(price.Value, price < 1 ? 4 : 2).ToString(CultureInfo.InvariantCulture) : PriceText;
        _quiet = false;
        PriceHint = price is > 0
            ? (Date.Date >= DateTime.Today.AddDays(-1) ? "The last price — type yours if the broker's differs." : $"The close on {Format.Date(Date)} — type what you really paid.")
            : "Type the price per share from your broker.";
    }

    private async Task LoadFxAsync()
    {
        OnPropertyChanged(nameof(IsForeign));
        if (!IsForeign || _fxTouched || PickedStock is not { } s) { FxHint = ""; return; }
        _fxCts?.Cancel();
        var cts = _fxCts = new CancellationTokenSource();
        var cur = s.Currency;
        decimal? rate = Date.Date >= DateTime.Today ? await _svc.FxNowAsync(cur) : await _svc.FxOnAsync(cur, Date) ?? new PriceBook(_data.Currency, _svc.Fx).FxOn(cur, Date);
        if (cts.IsCancellationRequested) return;
        if (rate is > 0)
        {
            _quiet = true;
            FxText = rate.Value.ToString("0.######", CultureInfo.InvariantCulture);
            _quiet = false;
            FxHint = $"1 {cur} = {rate.Value.ToString("0.####", CultureInfo.CurrentCulture)} {_data.Currency} {(Date.Date >= DateTime.Today ? "now" : "that day")} — your broker's rate (with its fee) can differ; the total is what counts.";
        }
        else FxHint = $"No rate for {cur} offline — type it, or type the total your broker charged.";
        Recompute();
    }

    [RelayCommand] private void SetKind(Choice<StockTradeKind>? choice) { if (choice != null) Kind = choice.Value; }

    [RelayCommand]
    private void UseLastPrice()
    {
        _priceTouched = false;
        DefaultPrice();
        Recompute();
    }

    /// <summary>Finds a stock that isn't in the list yet (it's added — not to the watchlist — when picked).</summary>
    [RelayCommand]
    private async Task Find()
    {
        if (Host == null) return;
        var pick = await Host.ShowAsync(new StockSearchDialogViewModel(_svc.Market, _data, "Find the stock")) as SymbolMatch;
        if (pick == null) return;
        var existing = _data.Stocks.FirstOrDefault(s => string.Equals(s.Symbol, pick.Symbol, StringComparison.OrdinalIgnoreCase));
        IsFinding = true;
        try
        {
            var stock = existing ?? await _svc.AddStockAsync(pick.Symbol, pick.Name, pick.Exchange, pick.Type, watch: false);
            if (existing == null) _created.Add(stock);
            if (!StockChoices.Contains(stock)) StockChoices.Insert(0, stock);
            PickedStock = stock;
        }
        finally { IsFinding = false; }
    }

    private decimal? Shares => Amounts.Parse(SharesText) is > 0 and { } v ? v : null;
    private decimal? Price => Amounts.Parse(PriceText) is > 0 and { } v ? v : null;
    private decimal Fee => Amounts.Parse(FeeText) is >= 0 and { } v ? v : 0;
    private decimal Fx => !IsForeign ? 1 : Amounts.Parse(FxText) is > 0 and { } v ? v : 0;
    private decimal? Total => Amounts.Parse(TotalText) is > 0 and { } v ? v : null;

    /// <summary>Fills in the total and works out what the trade means: shares held, cash, the share of the portfolio, the result of a sale.</summary>
    private void Recompute()
    {
        if (_quiet) return;
        Error = null;
        var s = PickedStock;
        if (HasPrice && !_totalTouched && Shares is { } sh && Price is { } pr && Fx > 0)
        {
            _quiet = true;
            TotalText = Amounts.Edit(StockMath.TradeTotal(Kind, sh, pr, Fx, Fee));
            _quiet = false;
        }
        var total = Total ?? 0;
        var held = s == null ? 0 : _base.SharesOf(s.Id);
        var pos = s == null ? null : _base.Positions.GetValueOrDefault(s.Id);
        HeldText = s == null ? "" : held > 0
            ? $"{StockFormat.Shares(held)} {s.Symbol} in {Portfolio.DisplayName} now, bought at {StockFormat.Price(pos!.AveragePrice, s.Currency)} on average"
            : $"No {s.Symbol} in {Portfolio.DisplayName} yet";
        CashText = $"{(IsPractice ? "Play money left" : "Cash at the broker")}: {_data.Exact(_base.Cash)}";
        ImpactText = "";
        IsOverLimit = false;
        ResultText = "";
        ResultUp = ResultDown = false;
        NeedsTopUp = false;
        TopUpText = "";
        SplitHint = "";
        DividendHint = "";
        switch (Kind)
        {
            case StockTradeKind.Buy when s != null && total > 0:
            {
                var (holdings, _) = StockMath.HoldingsValue(_base, _data.Book);
                var shortBy = Math.Max(0, total - _base.Cash);
                var after = _base.Cash + holdings + shortBy;
                var mine = (pos != null && StockMath.ValueOf(pos, _data.Book) is { } v ? v : pos?.Cost ?? 0) + (total - Fee);
                var share = after > 0 ? (double)(mine / after) : 0;
                var limit = _data.Settings.MaxPositionPercent;
                IsOverLimit = limit > 0 && share * 100 > limit && after > 0 && !s.IsFund;
                ImpactText = after > 0 ? $"{s.Symbol} would be {StockFormat.Pct(share, sign: false)} of the portfolio" + (IsOverLimit ? $" — more than your {limit:0}% for one stock" : "") : "";
                if (shortBy > 0.004m && !IsPractice)
                {
                    NeedsTopUp = true;
                    TopUpText = $"That's {_data.Money(shortBy)} more than the cash. It's added as money in, from:";
                }
                break;
            }
            case StockTradeKind.Sell when s != null && pos != null && held > 0 && Shares is { } sold && total > 0:
            {
                var costOut = pos.Cost * Math.Min(sold, held) / held;
                var made = total - costOut;
                ResultText = (made >= 0 ? "Makes " : "Loses ") + _data.Money(Math.Abs(Math.Round(made, 2))) + (costOut > 0 ? $" ({StockFormat.Pct(made / costOut)}) on these shares" : "");
                ResultUp = made > 0;
                ResultDown = made < 0;
                break;
            }
            case StockTradeKind.Split when s != null && held > 0 && Shares is { } ratio:
                SplitHint = $"{StockFormat.Shares(held)} shares become {StockFormat.Shares(Math.Round(held * ratio, 6))} — what they cost stays the same.";
                break;
            case StockTradeKind.Dividend when s != null:
            {
                var last = s.History.Dividends.LastOrDefault();
                if (last != null && held > 0 && new PriceBook(_data.Currency, _svc.Fx).Fx(s.Currency) is { } fx)
                    DividendHint = $"The last one was {StockFormat.Price(last.Value, s.Currency)} a share on {Format.Date(last.Date)} — about {_data.Money(Math.Round(held * (decimal)last.Value * fx, 2))} for {StockFormat.Shares(held)} shares before tax.";
                break;
            }
        }
        OnPropertyChanged(nameof(MoneyNote));
    }

    [RelayCommand]
    private void Save()
    {
        if (HasStock && PickedStock == null) { Error = "Pick the stock (or find it)."; return; }
        if (HasShares && Shares == null) { Error = Kind == StockTradeKind.Split ? "How many new shares for each one?" : "How many shares?"; return; }
        if (HasPrice && Price == null) { Error = "The price of one share?"; return; }
        if (IsForeign && Fx <= 0 && !_totalTouched) { Error = $"The exchange rate from {StockCurrency} (or type the total)."; return; }
        if (HasTotal && Total == null) { Error = "The amount?"; return; }
        if (Kind == StockTradeKind.Sell && PickedStock is { } s && Shares > _base.SharesOf(s.Id) + 0.0000005m)
        {
            Error = $"There are only {StockFormat.Shares(_base.SharesOf(s.Id))} {s.Symbol} in {Portfolio.DisplayName}.";
            return;
        }
        if (Kind == StockTradeKind.Buy && IsPractice && Total > _base.Cash + 0.004m) { Error = $"Only {_data.Exact(_base.Cash)} of play money left."; return; }
        if (Kind is StockTradeKind.Withdrawal or StockTradeKind.Fee && Total > _base.Cash + 0.004m && IsPractice) { Error = $"Only {_data.Exact(_base.Cash)} left."; return; }
        if (Kind == StockTradeKind.Withdrawal && !IsPractice && Total > _base.Cash + 0.004m) { Error = $"There's only {_data.Exact(_base.Cash)} of cash in {Portfolio.DisplayName}."; return; }
        if (ShowChecklist && Rules.Any(r => !r.IsChecked)) { Error = "Tick your rules first — they're there to slow you down a little (Plan can change them)."; return; }
        WarnText = IsOverLimit && Kind == StockTradeKind.Buy ? $"{PickedStock?.Symbol} is now over {_data.Settings.MaxPositionPercent:0}% of {Portfolio.DisplayName}. Spreading money over more companies (or an index fund) lowers the risk of one bad year." : "";
        Close(true);
    }

    [RelayCommand] private void Delete() => Close("delete");

    /// <summary>The trade's day with a time: now for today, the time it had when edited, else midday.</summary>
    private DateTime When()
    {
        if (_existing != null && _existing.Date.Date == Date.Date) return _existing.Date;
        return Date.Date == DateTime.Today ? DateTime.Now : Date.Date.AddHours(12);
    }

    /// <summary>The trades to save: the trade, after the money it needed from outside the cash (a buy).</summary>
    public List<StockTrade> BuildTrades()
    {
        var list = new List<StockTrade>();
        var trade = new StockTrade();
        ApplyTo(trade);
        if (Kind == StockTradeKind.Buy && NeedsTopUp && !IsPractice && Total is { } total)
            list.Add(new StockTrade
            {
                PortfolioId = Portfolio.Id, Kind = StockTradeKind.Deposit, Date = trade.Date.AddSeconds(-1), Total = Math.Round(total - _base.Cash, 2),
                TransferAccountId = TopUpAccountId == 0 ? null : TopUpAccountId, Note = $"For the buy of {PickedStock?.Symbol}", IsPrivate = Portfolio.IsPrivate
            });
        list.Add(trade);
        return list;
    }

    public void ApplyTo(StockTrade t)
    {
        t.PortfolioId = Portfolio.Id;
        t.Kind = Kind;
        t.Date = When();
        t.StockId = HasStock ? PickedStock?.Id : null;
        t.Quantity = HasShares ? Shares ?? 0 : 0;
        t.Price = HasPrice ? Price ?? 0 : 0;
        t.Fee = HasPrice ? Fee : 0;
        t.Fx = HasPrice ? (IsForeign ? (Fx > 0 ? Fx : 1) : 1) : 1;
        t.Total = HasTotal ? Total ?? 0 : 0;
        t.TransferAccountId = IsCashMove && !IsPractice && AccountId > 0 ? AccountId : null;
        t.Note = Note.Trim();
        if (_existing == null) t.IsPrivate = Portfolio.IsPrivate || (PickedStock?.IsPrivate ?? false);
    }

    /// <summary>The line in the toast: "Bought 5 AAPL for 913.00 € — in Money".</summary>
    public string SummaryText()
    {
        var sym = PickedStock?.Symbol ?? "";
        var total = _data.Exact(Total ?? 0);
        var text = Kind switch
        {
            StockTradeKind.Buy => $"Bought {StockFormat.Shares(Shares ?? 0)} {sym} for {total}",
            StockTradeKind.Sell => $"Sold {StockFormat.Shares(Shares ?? 0)} {sym} for {total}" + (ResultText.Length > 0 ? $" · {ResultText.Split(" (")[0].ToLowerInvariant()}" : ""),
            StockTradeKind.Dividend => $"Dividend from {sym}: {total}",
            StockTradeKind.Deposit => $"{total} into {Portfolio.DisplayName}",
            StockTradeKind.Withdrawal => $"{total} out of {Portfolio.DisplayName}",
            StockTradeKind.Fee => $"Fee of {total}",
            StockTradeKind.Interest => $"Interest of {total}",
            _ => $"{sym}: {StockFormat.Split(Shares ?? 1)}"
        };
        return Portfolio.IsLinked && Kind is not (StockTradeKind.Buy or StockTradeKind.Split) ? text + " — in Money" : text;
    }

    /// <summary>Cancelled: stocks the search added just for this trade go again.</summary>
    protected override void OnClosing(object? result)
    {
        _fxCts?.Cancel();
        // Found for this trade but not used (or the trade wasn't saved): gone again (a stock with trades is never deleted).
        foreach (var s in _created.Where(s => result is not true || s.Id != PickedStock?.Id))
            _ = _svc.DeleteStockAsync(s);
    }
}

/// <summary>
/// A portfolio: a broker account (real money, with a Money account made for it or one you pick) or practice money. Returns
/// true when saved, "delete" or "archive" from an existing one.
/// </summary>
public sealed partial class PortfolioDialogViewModel : DialogViewModel
{
    private readonly StockPortfolio? _existing;

    public PortfolioDialogViewModel(StockPortfolio? existing, List<MoneyAccount> accounts, string currency, bool practice, int practiceCount)
    {
        _existing = existing;
        IsNew = existing == null;
        CurrencySymbol = Amounts.Symbol(currency);
        _isPractice = existing?.IsPractice ?? practice;
        _name = existing?.Name ?? (practice ? (practiceCount == 0 ? "Practice" : $"Practice {practiceCount + 1}") : "");
        _startingCashText = existing != null ? Amounts.Edit(existing.StartingCash) : "10000";
        _note = existing?.Note ?? "";
        _color = existing?.Color ?? (practice ? "green" : "blue");
        AccountChoices = [new Choice<int>(-1, "A new account for it (Investments)"), new Choice<int>(0, "Not in Money"),
            .. accounts.OrderByDescending(a => a.Type == MoneyAccountType.Investment).ThenBy(a => a.SortOrder).Select(a => new Choice<int>(a.Id, a.Name, a.Glyph))];
        _accountChoice = existing != null ? existing.MoneyAccountId ?? 0 : -1;
        if (existing?.MoneyAccountId is int id && AccountChoices.All(c => c.Value != id)) AccountChoices.Add(new Choice<int>(id, "An archived account"));
        IsArchived = existing?.IsArchived ?? false;
    }

    public bool IsNew { get; }
    public bool IsArchived { get; }
    public string Heading => IsNew ? (IsPractice ? "Practice money" : "A broker account") : Name.Length > 0 ? Name : "Portfolio";
    public string ArchiveText => IsArchived ? "Bring it back" : "Archive";
    public string CurrencySymbol { get; }
    public List<Choice<int>> AccountChoices { get; }
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public override double DialogWidth => 540;

    [ObservableProperty] private bool _isPractice;
    [ObservableProperty] private string _name;
    [ObservableProperty] private string _startingCashText;
    [ObservableProperty] private string _note;
    [ObservableProperty] private string _color;
    [ObservableProperty] private int _accountChoice;
    [ObservableProperty] private string? _error;

    public bool IsReal => !IsPractice;
    public bool CreateAccount => !IsPractice && AccountChoice == -1;
    public string AccountName => Name.Trim();
    public string Hint => IsPractice
        ? "Play money to learn with real prices: buy and sell like the real thing and see how your choices do. Nothing goes to Money."
        : "Your real broker account. What sales make or lose, dividends, interest and fees land in Money; money you put in or take out is a transfer. Buying shares isn't spending — the money is still yours, as shares.";

    partial void OnIsPracticeChanged(bool value)
    {
        OnPropertyChanged(nameof(IsReal));
        OnPropertyChanged(nameof(Hint));
        OnPropertyChanged(nameof(Heading));
        if (IsNew && value && Name.Length == 0) Name = "Practice";
    }

    [RelayCommand] private void SetPractice(string? v) { if (IsNew) IsPractice = v == "practice"; }
    [RelayCommand] private void PickColor(string? key) { if (key != null) Color = key; }

    [RelayCommand]
    private void Save()
    {
        if (Name.Trim().Length == 0) { Error = IsPractice ? "Give it a name." : "Your broker's name (or any name)."; return; }
        if (IsPractice && Amounts.Parse(StartingCashText) is not > 0) { Error = "How much play money?"; return; }
        Close(true);
    }

    [RelayCommand] private void Delete() => Close("delete");
    [RelayCommand] private void Archive() => Close("archive");

    public void ApplyTo(StockPortfolio p)
    {
        p.Name = Name.Trim();
        p.IsPractice = IsPractice;
        if (IsPractice) p.StartingCash = Amounts.Parse(StartingCashText) ?? 10000;
        p.MoneyAccountId = IsPractice ? null : AccountChoice > 0 ? AccountChoice : AccountChoice == -1 ? p.MoneyAccountId : null;
        p.Note = Note.Trim();
        p.Color = Color;
    }
}

/// <summary>A stock's own details: your notes, a target, price alerts, a date to watch, its colour. Returns true or "delete".</summary>
public sealed partial class StockEditDialogViewModel : DialogViewModel
{
    public StockEditDialogViewModel(Stock s)
    {
        Symbol = s.Symbol;
        _name = s.Name;
        _note = s.Note;
        _targetText = Amounts.Edit(s.Target);
        _alertAboveText = Amounts.Edit(s.AlertAbove);
        _alertBelowText = Amounts.Edit(s.AlertBelow);
        _eventDate = s.EventDate;
        _eventLabel = s.EventLabel;
        _color = s.Color;
        _isWatched = s.IsWatched;
        _newsOff = s.NewsOff;
        Currency = s.Currency;
        PriceHint = s.Price is { } p ? $"Now {StockFormat.Price(p, s.Currency)}" : "";
    }

    public string Symbol { get; }
    public string Currency { get; }
    public string PriceHint { get; }
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public override double DialogWidth => 520;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _note;
    [ObservableProperty] private string _targetText;
    [ObservableProperty] private string _alertAboveText;
    [ObservableProperty] private string _alertBelowText;
    [ObservableProperty] private DateTime? _eventDate;
    [ObservableProperty] private string _eventLabel;
    [ObservableProperty] private string _color;
    [ObservableProperty] private bool _isWatched;
    [ObservableProperty] private bool _newsOff;

    [RelayCommand] private void PickColor(string? key) { if (key != null) Color = key; }
    [RelayCommand] private void Save() => Close(true);
    [RelayCommand] private void Delete() => Close("delete");

    public void ApplyTo(Stock s)
    {
        s.Name = Name.Trim();
        s.Note = Note.Trim();
        s.Target = Amounts.Parse(TargetText) is > 0 and { } t ? t : null;
        s.AlertAbove = Amounts.Parse(AlertAboveText) is > 0 and { } a ? a : null;
        s.AlertBelow = Amounts.Parse(AlertBelowText) is > 0 and { } b ? b : null;
        s.EventDate = EventDate;
        s.EventLabel = EventDate == null ? "" : EventLabel.Trim();
        s.Color = Color;
        s.IsWatched = IsWatched;
        s.NewsOff = NewsOff;
    }
}
