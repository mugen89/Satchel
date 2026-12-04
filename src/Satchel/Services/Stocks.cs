using System.Globalization;
using System.Text.Json;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A news feed for the whole market (MarketWatch, CNBC…), in Stocks → News.</summary>
public sealed class MarketFeed
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public bool On { get; set; } = true;
}

/// <summary>Your own rules and choices for the Stocks tab (kept encrypted in the database).</summary>
public sealed class StockSettings
{
    /// <summary>Starting rules — the habits most beginners' guides agree on. They're yours to change.</summary>
    public static readonly string[] StarterRules =
    [
        "It's money I won't need for at least five years.",
        "I have an emergency fund first (about three months of spending).",
        "I know what it is and wrote down why I'm buying it.",
        "I've decided what would make me sell.",
        "It's not a tip or a headline I'm acting on the same day.",
        "I know the costs: commission, currency exchange, a fund's yearly fee."
    ];

    public static List<MarketFeed> DefaultFeeds() =>
    [
        new() { Title = "MarketWatch — top stories", Url = "https://feeds.content.dowjones.io/public/rss/mw_topstories" },
        new() { Title = "CNBC — top news", Url = "https://search.cnbc.com/rs/search/combinedcms/view.xml?partnerId=wrss01&id=100003114" },
    ];

    /// <summary>More feeds to add with one click (off until picked).</summary>
    public static IReadOnlyList<MarketFeed> SuggestedFeeds { get; } =
    [
        new() { Title = "MarketWatch — top stories", Url = "https://feeds.content.dowjones.io/public/rss/mw_topstories" },
        new() { Title = "CNBC — top news", Url = "https://search.cnbc.com/rs/search/combinedcms/view.xml?partnerId=wrss01&id=100003114" },
        new() { Title = "Seeking Alpha — market news", Url = "https://seekingalpha.com/market_currents.xml" },
        new() { Title = "Investing.com — all news", Url = "https://www.investing.com/rss/news.rss" },
    ];

    public List<string> Rules { get; set; } = [.. StarterRules];
    /// <summary>Show the rules as a checklist before a real buy (each has to be ticked).</summary>
    public bool ChecklistBeforeBuy { get; set; } = true;
    /// <summary>Warn when one stock is more than this share of a portfolio, in percent (0 = never).</summary>
    public double MaxPositionPercent { get; set; } = 10;
    /// <summary>Update prices every so many minutes while Satchel is open (5–240).</summary>
    public int QuoteMinutes { get; set; } = 15;
    /// <summary>Headlines for each stock you follow or own.</summary>
    public bool NewsPerStock { get; set; } = true;
    public List<MarketFeed> MarketFeeds { get; set; } = DefaultFeeds();
    /// <summary>The portfolio the sections show.</summary>
    public int ActivePortfolioId { get; set; }
    /// <summary>The "getting started" card was put away.</summary>
    public bool GettingStartedDone { get; set; }
}

/// <summary>An exchange rate to the app's currency: the last one and a year of daily closes.</summary>
public sealed class FxSeries
{
    public string To { get; set; } = "";
    public decimal Rate { get; set; }
    public DateTime? At { get; set; }
    public StockHistory History { get; set; } = new();
    public DateTime? HistoryAt { get; set; }
}

/// <summary>Cached exchange rates (kept encrypted in the database so values work offline).</summary>
public sealed class FxBook
{
    public Dictionary<string, FxSeries> Rates { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public FxSeries? Of(string currency, string to) =>
        Rates.TryGetValue(currency.ToUpperInvariant(), out var s) && string.Equals(s.To, to, StringComparison.OrdinalIgnoreCase) ? s : null;

    public FxSeries Ensure(string currency, string to)
    {
        var key = currency.ToUpperInvariant();
        if (!Rates.TryGetValue(key, out var s) || !string.Equals(s.To, to, StringComparison.OrdinalIgnoreCase))
            Rates[key] = s = new FxSeries { To = to.ToUpperInvariant() };
        return s;
    }

    public FxBook Copy() => JsonSerializer.Deserialize<FxBook>(JsonSerializer.Serialize(this)) ?? new FxBook();
}

/// <summary>Prices from the stocks' last quotes and histories, and the cached exchange rates.</summary>
public sealed class PriceBook(string currency, FxBook fx) : IPriceBook
{
    public string Currency { get; } = currency;
    public decimal? Price(Stock stock) => stock.Price;
    public decimal? PreviousClose(Stock stock) => stock.Quote is { PreviousClose: > 0 } q ? (decimal)q.PreviousClose : null;
    public decimal? Close(Stock stock, DateTime day) => stock.History.CloseOn(day) is { } c ? (decimal)c : null;

    public decimal? Fx(string currency)
    {
        if (string.Equals(currency, Currency, StringComparison.OrdinalIgnoreCase)) return 1;
        if (Currency.Equals("BGN", StringComparison.OrdinalIgnoreCase) && currency.Equals("EUR", StringComparison.OrdinalIgnoreCase)) return MarketData.BgnPerEur;
        return fx.Of(currency, Currency) is { Rate: > 0 } s ? s.Rate : null;
    }

    public decimal? FxOn(string currency, DateTime day)
    {
        if (string.Equals(currency, Currency, StringComparison.OrdinalIgnoreCase)) return 1;
        if (Currency.Equals("BGN", StringComparison.OrdinalIgnoreCase) && currency.Equals("EUR", StringComparison.OrdinalIgnoreCase)) return MarketData.BgnPerEur;
        return fx.Of(currency, Currency)?.History.CloseOn(day) is { } r and > 0 ? Math.Round((decimal)r, 6) : null;
    }
}

/// <summary>Everything the Stocks pages show, loaded in one go and worked out in memory (amounts and names are encrypted).</summary>
public sealed class StockData
{
    private readonly Dictionary<int, PortfolioState> _states = [];

    public StockData(List<StockPortfolio> portfolios, List<Stock> stocks, List<StockTrade> trades, List<StockNewsItem> news, StockSettings settings, FxBook fx,
        string currency, DateTime? updatedAt, Dictionary<int, string>? accountNames = null)
    {
        AccountNames = accountNames ?? [];
        Portfolios = portfolios.OrderBy(p => p.IsArchived).ThenBy(p => p.IsPractice).ThenBy(p => p.SortOrder).ThenBy(p => p.Id).ToList();
        Stocks = stocks;
        Trades = trades.OrderByDescending(t => t.Date).ThenByDescending(t => t.Id).ToList();
        News = news.OrderByDescending(n => n.PublishedAt).ToList();
        Settings = settings;
        Currency = currency;
        Book = new PriceBook(currency, fx);
        UpdatedAt = updatedAt;
        StockById = stocks.ToDictionary(s => s.Id);
        PortfolioById = Portfolios.ToDictionary(p => p.Id);
    }

    public List<StockPortfolio> Portfolios { get; }
    public List<Stock> Stocks { get; }
    /// <summary>Newest first.</summary>
    public List<StockTrade> Trades { get; }
    public List<StockNewsItem> News { get; }
    public StockSettings Settings { get; }
    public string Currency { get; }
    public PriceBook Book { get; }
    public DateTime? UpdatedAt { get; }
    public Dictionary<int, Stock> StockById { get; }
    public Dictionary<int, StockPortfolio> PortfolioById { get; }
    /// <summary>Money's accounts by id (for "from Bank card", "→ Trading 212 in Money").</summary>
    public Dictionary<int, string> AccountNames { get; }

    public IEnumerable<StockPortfolio> OpenPortfolios => Portfolios.Where(p => !p.IsArchived);

    /// <summary>The one the sections show: your pick, else the first real one, else the first.</summary>
    public StockPortfolio? Active => OpenPortfolios.FirstOrDefault(p => p.Id == Settings.ActivePortfolioId) ?? OpenPortfolios.FirstOrDefault();

    public IEnumerable<StockTrade> TradesOf(StockPortfolio p) => Trades.Where(t => t.PortfolioId == p.Id);

    public PortfolioState State(StockPortfolio p)
    {
        if (!_states.TryGetValue(p.Id, out var s)) _states[p.Id] = s = StockMath.Replay(p, TradesOf(p), StockById);
        return s;
    }

    /// <summary>Shares of a stock across every open portfolio (real and practice).</summary>
    public decimal SharesEverywhere(int stockId) => OpenPortfolios.Sum(p => State(p).SharesOf(stockId));

    public bool IsHeld(int stockId) => OpenPortfolios.Any(p => State(p).SharesOf(stockId) > 0);
    public bool HasTrades(int stockId) => Trades.Any(t => t.StockId == stockId);

    public IEnumerable<Stock> Watchlist => Stocks.Where(s => s.IsWatched).OrderBy(s => s.SortOrder).ThenBy(s => s.Symbol, StringComparer.OrdinalIgnoreCase);

    /// <summary>The value of a portfolio now (cash plus shares) and whether every price was known.</summary>
    public (decimal Value, bool Complete) Value(StockPortfolio p)
    {
        var s = State(p);
        var (holdings, complete) = StockMath.HoldingsValue(s, Book);
        return (Math.Round(s.Cash + holdings, 2), complete);
    }

    public int UnreadNews => News.Count(n => !n.IsRead);

    public string Money(decimal v) => Amounts.Format(v, Currency);
    public string Exact(decimal v) => Amounts.Exact(v, Currency);
    public string Signed(decimal v) => v == 0 ? Amounts.Exact(0, Currency) : Amounts.Signed(v, Currency);
}

/// <summary>
/// The Stocks tab's storage and its link to the internet: prices every few minutes while Satchel is open (Yahoo Finance,
/// delayed), a year of daily history once or twice a day, exchange rates to the app's currency, headlines once an hour,
/// price alerts, and the value of each portfolio for Money's net worth.
/// </summary>
public sealed class StockService
{
    private const string SettingsKey = "stocks.settings";
    private const string FxKey = "stocks.fx";

    private readonly DataStore _store;
    private readonly MarketData _market;
    private readonly SettingsService _app;
    private readonly ToastService _toasts;
    private readonly NotificationService _notifications;
    private readonly Ledger _ledger;
    private DispatcherTimer? _quoteTimer, _newsTimer;
    private bool _refreshing, _newsBusy, _settingsLoaded;
    private DateTime? _newsAt;

    public StockService(DataStore store, MarketData market, SettingsService app, ToastService toasts, NotificationService notifications, Ledger ledger)
    {
        _store = store;
        _market = market;
        _app = app;
        _toasts = toasts;
        _notifications = notifications;
        _ledger = ledger;
    }

    /// <summary>Anything changed (a write, new prices, new headlines): open pages reload.</summary>
    public event Action? Changed;
    /// <summary>Trades or portfolios changed: Money's entries follow (LedgerLinks).</summary>
    public event Action? TradesChanged;
    /// <summary>A price update started or finished.</summary>
    public event Action? RefreshingChanged;

    public StockSettings Settings { get; private set; } = new();
    public FxBook Fx { get; private set; } = new();
    public MarketData Market => _market;
    public string Currency => _app.Current.Currency;
    public bool IsRefreshing => _refreshing;
    public DateTime? LastRefresh { get; private set; }
    public string LastError { get; private set; } = "";
    public bool IsOnline => _market.IsAvailable;

    private void RaiseTrades()
    {
        TradesChanged?.Invoke();
        Changed?.Invoke();
    }

    // ----- loading -----

    public async Task LoadSettingsAsync()
    {
        var json = await _store.GetSecureAsync(SettingsKey);
        try { Settings = string.IsNullOrWhiteSpace(json) ? new StockSettings() : JsonSerializer.Deserialize<StockSettings>(json) ?? new StockSettings(); }
        catch (JsonException) { Settings = new StockSettings(); }
        Settings.QuoteMinutes = Math.Clamp(Settings.QuoteMinutes, 5, 240);
        var fx = await _store.GetSecureAsync(FxKey);
        try { Fx = string.IsNullOrWhiteSpace(fx) ? new FxBook() : JsonSerializer.Deserialize<FxBook>(fx) ?? new FxBook(); }
        catch (JsonException) { Fx = new FxBook(); }
        Fx.Rates = new Dictionary<string, FxSeries>(Fx.Rates ?? [], StringComparer.OrdinalIgnoreCase);
        _settingsLoaded = true;
    }

    public async Task<StockData> LoadAsync()
    {
        if (!_settingsLoaded) await LoadSettingsAsync();
        var (portfolios, stocks, trades, news, accounts) = await _store.RunAsync(db => (db.StockPortfolios.ToList(), db.Stocks.ToList(), db.StockTrades.ToList(),
            db.StockNews.OrderByDescending(n => n.PublishedAt).Take(1500).ToList(), db.MoneyAccounts.IgnoreQueryFilters().ToList().ToDictionary(a => a.Id, a => a.Name)));
        LastRefresh ??= stocks.Where(s => s.QuotedAt != null).Select(s => s.QuotedAt).Max();
        return new StockData(portfolios, stocks, trades, news, Settings, Fx.Copy(), Currency, LastRefresh, accounts);
    }

    public async Task SaveSettingsAsync()
    {
        Settings.QuoteMinutes = Math.Clamp(Settings.QuoteMinutes, 5, 240);
        await _store.SetSecureAsync(SettingsKey, JsonSerializer.Serialize(Settings));
        if (_quoteTimer != null) _quoteTimer.Interval = TimeSpan.FromMinutes(Settings.QuoteMinutes);
        Changed?.Invoke();
    }

    private Task SaveFxAsync() => _store.SetSecureAsync(FxKey, JsonSerializer.Serialize(Fx));

    // ----- stocks -----

    /// <summary>Adds a stock to the watchlist (or returns the one you already have), with its first prices when online.</summary>
    public async Task<Stock> AddStockAsync(string symbol, string name = "", string exchange = "", string type = "", bool watch = true)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        var existing = await _store.RunAsync(db => db.Stocks.IgnoreQueryFilters().ToList().FirstOrDefault(s => string.Equals(s.Symbol, symbol, StringComparison.OrdinalIgnoreCase)));
        if (existing != null)
        {
            if (watch && !existing.IsWatched)
            {
                existing.IsWatched = true;
                await SaveFieldsAsync(existing, nameof(Stock.IsWatched));
            }
            return existing;
        }
        var order = await _store.RunAsync(db => db.Stocks.IgnoreQueryFilters().Select(s => (double?)s.SortOrder).Max() ?? 0);
        var stock = new Stock
        {
            Symbol = symbol, Name = name.Trim(), Exchange = exchange.Trim(), QuoteType = type.Length > 0 ? type : "EQUITY", IsWatched = watch,
            SortOrder = order + 1, Color = Palettes.Tags[(int)(order + 1) % Palettes.Tags.Count].Key
        };
        if (_market.IsAvailable)
        {
            var (quote, history) = await _market.ChartAsync(symbol, "1y", "1d", events: true);
            if (quote != null)
            {
                stock.QuoteJson = quote.Serialize();
                stock.QuotedAt = DateTime.Now;
                stock.Currency = quote.Currency;
                if (stock.Name.Length == 0) stock.Name = quote.Name;
                if (stock.Exchange.Length == 0) stock.Exchange = quote.Exchange;
                if (type.Length == 0 && quote.Type.Length > 0) stock.QuoteType = quote.Type;
            }
            else stock.QuoteError = "Not found";
            if (history is { IsEmpty: false }) { stock.HistoryJson = history.Serialize(); stock.HistoryAt = DateTime.Now; }
            if (quote != null) await EnsureFxAsync(stock.Currency);
        }
        await _store.AddAsync(stock);
        Changed?.Invoke();
        return stock;
    }

    /// <summary>Saves only these columns (prices written in the background are left alone).</summary>
    public async Task SaveFieldsAsync(Stock stock, params string[] properties)
    {
        stock.Touch();
        await _store.RunAsync(db =>
        {
            db.Attach(stock);
            foreach (var p in properties.Append(nameof(Entity.UpdatedAt))) db.Entry(stock).Property(p).IsModified = true;
            db.SaveChanges();
            db.Entry(stock).State = EntityState.Detached;
        });
        Changed?.Invoke();
    }

    /// <summary>Saves a stock's own details (note, alerts, target, date, colour, the watchlist flag).</summary>
    public Task SaveStockAsync(Stock stock) => SaveFieldsAsync(stock, nameof(Stock.Note), nameof(Stock.Tags), nameof(Stock.Color), nameof(Stock.IsWatched),
        nameof(Stock.AlertAboveText), nameof(Stock.AlertBelowText), nameof(Stock.TargetText), nameof(Stock.EventDate), nameof(Stock.EventLabel), nameof(Stock.NewsOff),
        nameof(Stock.Name), nameof(Stock.SortOrder));

    public async Task SaveOrderAsync(IReadOnlyList<Stock> ordered)
    {
        await _store.RunAsync(db =>
        {
            for (int i = 0; i < ordered.Count; i++)
            {
                var s = ordered[i];
                s.SortOrder = i;
                db.Attach(s);
                db.Entry(s).Property(nameof(Stock.SortOrder)).IsModified = true;
            }
            db.SaveChanges();
            foreach (var s in ordered) db.Entry(s).State = EntityState.Detached;
        });
        Changed?.Invoke();
    }

    /// <summary>Deletes a stock that has no trades (its headlines go with it); gives back a way to undo it.</summary>
    public async Task<Func<Task>?> DeleteStockAsync(Stock stock)
    {
        if (await _store.RunAsync(db => db.StockTrades.IgnoreQueryFilters().Any(t => t.StockId == stock.Id))) return null;
        await _store.DeleteAsync(stock);
        Changed?.Invoke();
        return async () =>
        {
            stock.Id = 0;
            await _store.AddAsync(stock);
            Changed?.Invoke();
        };
    }

    // ----- portfolios -----

    public async Task SavePortfolioAsync(StockPortfolio p)
    {
        p.Touch();
        if (p.Id == 0) await _store.AddAsync(p);
        else await _store.UpdateAsync(p);
        await UpdateValuationAsync();
        RaiseTrades();
    }

    /// <summary>Deletes a portfolio with its trades (Money's entries from it go too).</summary>
    public async Task DeletePortfolioAsync(StockPortfolio p)
    {
        await _store.BinAsync(p, db =>
        {
            db.StockTrades.IgnoreQueryFilters().Where(t => t.PortfolioId == p.Id).ExecuteDelete();
            db.StockPortfolios.IgnoreQueryFilters().Where(x => x.Id == p.Id).ExecuteDelete();
        });
        if (Settings.ActivePortfolioId == p.Id) { Settings.ActivePortfolioId = 0; await SaveSettingsAsync(); }
        RaiseTrades();
    }

    /// <summary>
    /// Makes the Money account a real portfolio goes to: an "Investments" account named after it (the first account ever is
    /// the default one, so the ledger isn't left without one).
    /// </summary>
    public async Task<MoneyAccount> CreateMoneyAccountAsync(string name)
    {
        await _ledger.SeedAsync();
        var account = await _store.RunAsync(db =>
        {
            var all = db.MoneyAccounts.IgnoreQueryFilters().ToList();
            var a = new MoneyAccount
            {
                Name = name.Trim().Length > 0 ? name.Trim() : "Broker", Type = MoneyAccountType.Investment, Color = "blue", OpeningDate = DateTime.Today,
                SortOrder = all.Count == 0 ? 0 : all.Max(x => x.SortOrder) + 1, IsDefault = all.All(x => x.IsArchived)
            };
            db.MoneyAccounts.Add(a);
            db.SaveChanges();
            return a;
        });
        _ledger.NotifyChanged();
        return account;
    }

    public Task<List<MoneyAccount>> MoneyAccountsAsync() => _store.RunAsync(db => db.MoneyAccounts.Where(a => !a.IsArchived).OrderBy(a => a.SortOrder).ToList());

    // ----- trades -----

    public async Task AddTradesAsync(IReadOnlyList<StockTrade> trades)
    {
        foreach (var t in trades) t.CreatedAt = t.UpdatedAt = DateTime.Now;
        await _store.AddRangeAsync(trades);
        await UpdateValuationAsync();
        RaiseTrades();
    }

    public async Task UpdateTradeAsync(StockTrade trade)
    {
        trade.Touch();
        await _store.UpdateAsync(trade);
        await UpdateValuationAsync();
        RaiseTrades();
    }

    public async Task<Func<Task>> DeleteTradesAsync(IReadOnlyList<StockTrade> trades)
    {
        await _store.DeleteRangeAsync(trades);
        await UpdateValuationAsync();
        RaiseTrades();
        return async () =>
        {
            foreach (var t in trades) t.Id = 0;
            await _store.AddRangeAsync(trades);
            await UpdateValuationAsync();
            RaiseTrades();
        };
    }

    // ----- news -----

    public async Task MarkReadAsync(IReadOnlyList<StockNewsItem> items, bool read = true)
    {
        var ids = items.Where(i => i.IsRead != read).Select(i => i.Id).ToList();
        if (ids.Count == 0) return;
        foreach (var i in items) i.IsRead = read;
        await _store.RunAsync(db => db.StockNews.IgnoreQueryFilters().Where(n => ids.Contains(n.Id)).ExecuteUpdate(s => s.SetProperty(n => n.IsRead, read)));
        Changed?.Invoke();
    }

    public async Task StarAsync(StockNewsItem item, bool star)
    {
        item.IsStarred = star;
        await _store.RunAsync(db => db.StockNews.IgnoreQueryFilters().Where(n => n.Id == item.Id).ExecuteUpdate(s => s.SetProperty(n => n.IsStarred, star)));
        Changed?.Invoke();
    }

    /// <summary>
    /// New headlines for every stock (Yahoo Finance; Google News by name when Yahoo has none) and the market feeds. Old ones
    /// are pruned (45 days, starred kept). At most every half hour unless <paramref name="force"/>.
    /// </summary>
    public async Task<int> RefreshNewsAsync(bool force = false)
    {
        // 2.0.0: not in Recently changed — prices and news aren't anybody's edit
        using var upkeep = DataChanges.Upkeep();
        if (_newsBusy || !_market.IsAvailable || !Security.Crypto.IsUnlocked) return 0;
        if (!force && _newsAt is { } at && DateTime.Now - at < TimeSpan.FromMinutes(30)) return 0;
        if (!_settingsLoaded) await LoadSettingsAsync();
        _newsBusy = true;
        int added = 0;
        try
        {
            var settings = Settings;
            var stocks = await _store.RunAsync(db => db.Stocks.Where(s => !s.NewsOff).ToList());
            var known = (await _store.RunAsync(db => db.StockNews.IgnoreQueryFilters().Select(n => new { n.StockId, n.Guid }).ToList()))
                .Select(n => $"{n.StockId}|{n.Guid}").ToHashSet();
            var fresh = new List<StockNewsItem>();
            var since = DateTime.Now.AddDays(-30);

            void Take(ParsedFeed parsed, string url, int? stockId, string source, int max)
            {
                bool google = url.Contains("news.google.com", StringComparison.OrdinalIgnoreCase);
                foreach (var item in parsed.Items.Where(i => (i.Published ?? DateTime.Now) >= since).OrderByDescending(i => i.Published).Take(max))
                {
                    var guid = item.Guid.Length > 0 ? item.Guid : item.Link;
                    if (guid.Length == 0 || !known.Add($"{stockId}|{guid}")) continue;
                    var title = item.Title;
                    var from = source;
                    // Google News puts the publisher after the headline: "Headline - Reuters".
                    if (google && title.LastIndexOf(" - ", StringComparison.Ordinal) is > 10 and var cut) { from = title[(cut + 3)..].Trim(); title = title[..cut].Trim(); }
                    fresh.Add(new StockNewsItem
                    {
                        StockId = stockId, FeedUrl = url, Source = from, Guid = guid, Title = title, Link = item.Link, Summary = item.Summary.Length > 400 ? item.Summary[..400] + "…" : item.Summary,
                        PublishedAt = item.Published ?? DateTime.Now
                    });
                }
            }

            if (settings.NewsPerStock)
                foreach (var s in stocks.Where(s => s.Symbol.Length > 0 && s.QuoteType is not ("CURRENCY" or "INDEX")))
                {
                    var url = MarketData.NewsUrl(s.Symbol);
                    var parsed = await _market.FeedAsync(url);
                    if ((parsed == null || parsed.Items.Count == 0) && s.Name.Length > 3)
                    {
                        url = MarketData.SearchNewsUrl(s.Name);
                        parsed = await _market.FeedAsync(url);
                    }
                    if (parsed != null) Take(parsed, url, s.Id, url.Contains("google", StringComparison.OrdinalIgnoreCase) ? "Google News" : "Yahoo Finance", 15);
                }
            foreach (var feed in settings.MarketFeeds.Where(f => f.On && f.Url.Length > 0))
                if (await _market.FeedAsync(feed.Url) is { } parsed)
                    Take(parsed, feed.Url, null, feed.Title.Split(" — ")[0], 25);

            if (fresh.Count > 0) await _store.AddRangeAsync(fresh);
            added = fresh.Count;
            await PruneNewsAsync();
            _newsAt = DateTime.Now;
        }
        catch (Exception ex)
        {
            App.Log("Stocks news", ex);
        }
        finally
        {
            _newsBusy = false;
        }
        if (added > 0) Changed?.Invoke();
        return added;
    }

    private Task PruneNewsAsync() => _store.RunAsync(db =>
    {
        var cutoff = DateTime.Now.AddDays(-45);
        db.StockNews.IgnoreQueryFilters().Where(n => !n.IsStarred && n.PublishedAt < cutoff).ExecuteDelete();
        // At most 80 a stock and 300 market headlines (the newest stay).
        var all = db.StockNews.IgnoreQueryFilters().Where(n => !n.IsStarred).Select(n => new { n.Id, n.StockId, n.PublishedAt }).ToList();
        var drop = all.GroupBy(n => n.StockId).SelectMany(g => g.OrderByDescending(n => n.PublishedAt).Skip(g.Key == null ? 300 : 80)).Select(n => n.Id).ToList();
        if (drop.Count > 0) db.StockNews.IgnoreQueryFilters().Where(n => drop.Contains(n.Id)).ExecuteDelete();
    });

    // ----- prices -----

    public void Start()
    {
        Stop();
        _ = LoadSettingsAsync();
        _quoteTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(Math.Clamp(Settings.QuoteMinutes, 5, 240)) };
        _quoteTimer.Tick += async (_, _) => await RefreshAsync();
        _quoteTimer.Start();
        _newsTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(60) };
        _newsTimer.Tick += async (_, _) => await RefreshNewsAsync();
        _newsTimer.Start();
        var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(9) };
        first.Tick += async (_, _) =>
        {
            first.Stop();
            if (_quoteTimer == null) return;
            if (LastRefresh is not { } last || DateTime.Now - last > TimeSpan.FromMinutes(Settings.QuoteMinutes)) await RefreshAsync();
            await RefreshNewsAsync();
        };
        first.Start();
    }

    public void Stop()
    {
        _quoteTimer?.Stop();
        _quoteTimer = null;
        _newsTimer?.Stop();
        _newsTimer = null;
    }

    /// <summary>Makes sure there's a rate for this currency (a stock just added in a new currency).</summary>
    public async Task EnsureFxAsync(string currency)
    {
        var to = Currency;
        if (string.Equals(currency, to, StringComparison.OrdinalIgnoreCase) || (to == "BGN" && currency == "EUR")) return;
        if (Fx.Of(currency, to) is { Rate: > 0 } s && s.At is { } at && DateTime.Now - at < TimeSpan.FromHours(6)) return;
        var quotes = await _market.QuotesAsync(MarketData.FxSymbols([currency], to).ToList());
        if (MarketData.FxFrom(quotes, currency, to) is { } rate)
        {
            var series = Fx.Ensure(currency, to);
            series.Rate = rate;
            series.At = DateTime.Now;
            await SaveFxAsync();
        }
    }

    /// <summary>
    /// New prices for every stock (one request per 20), a fresh year of history for those older than 12 hours (a few each
    /// time), exchange rates, then the price alerts and the portfolios' values for Money.
    /// </summary>
    public async Task<bool> RefreshAsync(bool force = false)
    {
        // 2.0.0: not in Recently changed — prices and news aren't anybody's edit
        using var upkeep = DataChanges.Upkeep();
        if (_refreshing) return false;
        if (!_market.IsAvailable || !Security.Crypto.IsUnlocked)
        {
            LastError = _market.IsEnabled ? "You're offline" : "Online features are off (Settings → Sidebar & online)";
            return false;
        }
        if (!_settingsLoaded) await LoadSettingsAsync();
        _refreshing = true;
        RefreshingChanged?.Invoke();
        try
        {
            var to = Currency;
            var now = DateTime.Now;
            var stocks = await _store.RunAsync(db => db.Stocks.IgnoreQueryFilters().ToList());
            if (stocks.Count == 0) { LastError = ""; LastRefresh = now; return true; }
            var currencies = stocks.Select(s => s.Currency).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var symbols = stocks.Select(s => s.Symbol).Concat(MarketData.FxSymbols(currencies, to)).ToList();
            var quotes = await _market.QuotesAsync(symbols);
            if (quotes.Count == 0)
            {
                LastError = "Couldn't reach Yahoo Finance — the last prices are kept";
                return false;
            }
            foreach (var c in currencies)
                if (MarketData.FxFrom(quotes, c, to) is { } rate && !string.Equals(c, to, StringComparison.OrdinalIgnoreCase))
                {
                    var series = Fx.Ensure(c, to);
                    series.Rate = rate;
                    series.At = now;
                }
            // A year of daily closes: for new stocks, and once the history is half a day old (a few at a time).
            var histories = new Dictionary<int, StockHistory>();
            foreach (var s in stocks.Where(s => force || s.HistoryAt is not { } h || now - h > TimeSpan.FromHours(12)).OrderBy(s => s.HistoryAt ?? DateTime.MinValue).Take(force ? 40 : 12))
                if ((await _market.ChartAsync(s.Symbol, "1y", "1d", events: true)).History is { IsEmpty: false } history)
                    histories[s.Id] = history;
            foreach (var c in currencies.Where(c => !string.Equals(c, to, StringComparison.OrdinalIgnoreCase) && !(to == "BGN" && c == "EUR")))
            {
                var series = Fx.Ensure(c, to);
                if (!force && series.HistoryAt is { } h && now - h < TimeSpan.FromHours(20)) continue;
                var pair = to == "BGN" ? MarketData.FxSymbol(c, "EUR") : MarketData.FxSymbol(c, to);
                if ((await _market.ChartAsync(pair, "1y", "1d", events: false)).History is { IsEmpty: false } fxHistory)
                {
                    if (to == "BGN") fxHistory.Closes = fxHistory.Closes.Select(x => x * (double)MarketData.BgnPerEur).ToList();
                    series.History = fxHistory;
                    series.HistoryAt = now;
                }
            }
            await _store.RunAsync(db =>
            {
                foreach (var s in db.Stocks.IgnoreQueryFilters().AsTracking().ToList())
                {
                    if (quotes.TryGetValue(s.Symbol, out var q))
                    {
                        s.QuoteJson = q.Serialize();
                        s.QuotedAt = now;
                        s.QuoteError = "";
                        if (q.Currency.Length > 0 && !string.Equals(q.Currency, s.Currency, StringComparison.OrdinalIgnoreCase)) s.Currency = q.Currency;
                        if (s.Name.Length == 0 && q.Name.Length > 0) s.Name = q.Name;
                        if (s.Exchange.Length == 0 && q.Exchange.Length > 0) s.Exchange = q.Exchange;
                    }
                    else s.QuoteError = "No price from Yahoo Finance";
                    if (histories.TryGetValue(s.Id, out var h))
                    {
                        s.HistoryJson = h.Serialize();
                        s.HistoryAt = now;
                    }
                }
                db.SaveChanges();
            });
            await SaveFxAsync();
            LastRefresh = now;
            LastError = quotes.Count < stocks.Count ? $"{stocks.Count - stocks.Count(s => quotes.ContainsKey(s.Symbol))} without a price" : "";
            await CheckAlertsAsync();
            await UpdateValuationAsync();
            return true;
        }
        catch (Exception ex)
        {
            App.Log("Stock prices", ex);
            LastError = "Couldn't update the prices";
            return false;
        }
        finally
        {
            _refreshing = false;
            RefreshingChanged?.Invoke();
            Changed?.Invoke();
        }
    }

    /// <summary>A price alert says so once, then switches itself off.</summary>
    private async Task CheckAlertsAsync()
    {
        var said = await _store.RunAsync(db =>
        {
            var list = new List<(string Text, int Id)>();
            foreach (var s in db.Stocks.AsTracking().ToList())
            {
                if (s.Price is not { } price) continue;
                var cur = s.Currency;
                if (s.AlertAbove is { } above && price >= above)
                {
                    list.Add(($"{s.Symbol} is above {StockFormat.Price(above, cur)} — {StockFormat.Price(price, cur)} now", s.Id));
                    s.AlertAboveText = "";
                }
                if (s.AlertBelow is { } below && price <= below)
                {
                    list.Add(($"{s.Symbol} is below {StockFormat.Price(below, cur)} — {StockFormat.Price(price, cur)} now", s.Id));
                    s.AlertBelowText = "";
                }
            }
            if (list.Count > 0) db.SaveChanges();
            return list;
        });
        foreach (var (text, id) in said)
            _notifications.Notify(NotificationSort.News, text, "Price alert", page: "Stocks", parameter: new ViewModels.StockTarget("", id), durationMs: 12000);
    }

    /// <summary>
    /// Each portfolio's shares at the last prices and what they cost, kept on the portfolio for Money (its net worth counts
    /// shares at today's value). Worked out from everything, private items included, so hiding them doesn't change it.
    /// </summary>
    public async Task UpdateValuationAsync()
    {
        var currency = Currency;
        var fx = Fx.Copy();
        var changed = await _store.RunAsync(db =>
        {
            var portfolios = db.StockPortfolios.IgnoreQueryFilters().AsTracking().ToList();
            if (portfolios.Count == 0) return false;
            var stocks = db.Stocks.IgnoreQueryFilters().ToList().ToDictionary(s => s.Id);
            var trades = db.StockTrades.IgnoreQueryFilters().ToList();
            var book = new PriceBook(currency, fx);
            bool any = false;
            foreach (var p in portfolios)
            {
                var state = StockMath.Replay(p, trades.Where(t => t.PortfolioId == p.Id), stocks);
                var (value, _) = StockMath.HoldingsValue(state, book);
                var cost = Math.Round(state.Cost, 2);
                if (p.MarketValue == value && p.CostValue == cost) continue;
                p.MarketValue = value;
                p.CostValue = cost;
                p.ValuedAt = DateTime.Now;
                any = true;
            }
            if (any) db.SaveChanges();
            return any;
        });
        if (changed) _ledger.NotifyChanged();
    }

    /// <summary>The rate on the day of a trade entered afterwards (null offline or for an unknown pair).</summary>
    public Task<decimal?> FxOnAsync(string currency, DateTime day) => _market.FxOnAsync(currency, Currency, day);

    /// <summary>A rate for now: the cached one, else a fresh one.</summary>
    public async Task<decimal?> FxNowAsync(string currency)
    {
        var book = new PriceBook(Currency, Fx);
        if (book.Fx(currency) is { } cached && Fx.Of(currency, Currency)?.At is { } at && DateTime.Now - at < TimeSpan.FromHours(6)) return cached;
        await EnsureFxAsync(currency);
        return new PriceBook(Currency, Fx).Fx(currency);
    }

    /// <summary>A short "updated …" line for the side panel.</summary>
    public string StatusText()
    {
        if (_refreshing) return "Updating prices…";
        var when = LastRefresh is { } at ? (DateTime.Now - at).TotalMinutes < 1 ? "just now" : Format.Relative(at) : "not yet";
        var text = $"Prices updated {when}";
        if (!_market.IsEnabled) return "Online features are off — prices don't update";
        if (!_market.IsAvailable) return text + " · offline";
        return LastError.Length > 0 ? $"{text} · {LastError}" : text;
    }

    public static string Invariant(decimal v) => v.ToString(CultureInfo.InvariantCulture);
}
