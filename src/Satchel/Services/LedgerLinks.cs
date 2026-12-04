using System.Text.Json;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;

namespace Satchel.Services;

/// <summary>Where the results from Gamble and Stocks go in Money (kept encrypted: the sites' names are in it).</summary>
public sealed class LinkSettings
{
    /// <summary>Results from a site without an account of its own go here (0 = Money's default account).</summary>
    public int GambleAccountId { get; set; }
    /// <summary>A site's own account: the site's name (lower case) → the account.</summary>
    public Dictionary<string, int> GambleSites { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The category for Gamble's results (0 = "Gambling", made when it's first needed).</summary>
    public int GambleCategoryId { get; set; }
    /// <summary>The category for Stocks' gains, losses, dividends and fees (0 = "Investments").</summary>
    public int StocksCategoryId { get; set; }
    /// <summary>The "Gamble results are in Money now" note was shown.</summary>
    public bool GambleNoticeShown { get; set; }
}

/// <summary>A site (a bookmaker, a poker room, a casino) that has results in Money, for Money → Setup.</summary>
public sealed record GambleSite(string Name, int Results, decimal Net, int? AccountId);

/// <summary>
/// Keeps Money in step with Gamble and Stocks. Gamble: every settled bet or session is one entry — its result, a win as money
/// in and a loss as money out (nothing while it's open). Stocks: a sale's gain or loss, dividends, interest and fees are entries
/// in the portfolio's account; money put in or taken out is a transfer from or to the account you picked. Buying shares isn't
/// spending — the money is still yours, as shares — so the account's balance is the cash plus what the shares cost.
/// <para>
/// Amounts and dates belong to the other tab (they're locked in Money); Money picks the account and category for every
/// result of a site or a portfolio at once. Each pass compares everything and fixes what differs, so undo, private items and
/// edits anywhere stay consistent; an entry whose source is gone is removed.
/// </para>
/// </summary>
public sealed class LedgerLinks
{
    private const string Key = "money.links";

    private readonly DataStore _store;
    private readonly Ledger _ledger;
    private readonly ToastService _toasts;
    private readonly SettingsService _app;
    private readonly DispatcherTimer _gambleTimer;
    private readonly DispatcherTimer _stocksTimer;
    private bool _active, _loaded;
    private bool _gambleBusy, _gambleAgain, _stocksBusy, _stocksAgain;

    private readonly GambleService _gamble;

    public LedgerLinks(DataStore store, Ledger ledger, GambleService gamble, StockService stocks, PrivacyService privacy, ToastService toasts, SettingsService app)
    {
        _gamble = gamble;
        _store = store;
        _ledger = ledger;
        _toasts = toasts;
        _app = app;
        _gambleTimer = new DispatcherTimer { Interval = Debounce };
        _gambleTimer.Tick += async (_, _) => { _gambleTimer.Stop(); _gambleTimer.Interval = Debounce; await SyncGambleAsync(); };
        _stocksTimer = new DispatcherTimer { Interval = Debounce };
        _stocksTimer.Tick += async (_, _) => { _stocksTimer.Stop(); _stocksTimer.Interval = Debounce; await SyncStocksAsync(); };
        gamble.Changed += () => Kick(_gambleTimer);
        stocks.TradesChanged += () => Kick(_stocksTimer);
        privacy.ItemChanged += e =>
        {
            if (e is GambleEntry or PokerGame or SpinBankroll or SpinBankrollMove) Kick(_gambleTimer);
            if (e is StockTrade or StockPortfolio or Stock) Kick(_stocksTimer);
        };
    }

    /// <summary>A toast's button wants a page opened: (page, parameter).</summary>
    public event Action<string, object?>? OpenRequested;

    public LinkSettings Settings { get; private set; } = new();

    /// <summary>A pass is running or waiting to run (tests wait for it).</summary>
    public bool IsBusy => _gambleBusy || _stocksBusy || _gambleTimer.IsEnabled || _stocksTimer.IsEnabled;

    private void Kick(DispatcherTimer timer)
    {
        if (!_active) return;
        timer.Stop();
        timer.Start();
    }

    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// On unlock: a first pass a few seconds later, once the first pages have loaded (this also brings in results from
    /// before the link existed). The ticks put the short debounce back. (Changing a running DispatcherTimer's interval
    /// restarts it, so the start delay can't be set and undone right away.)
    /// </summary>
    public void Start()
    {
        _active = true;
        _loaded = false;
        _gambleTimer.Interval = _stocksTimer.Interval = TimeSpan.FromSeconds(2.5);
        Kick(_gambleTimer);
        Kick(_stocksTimer);
    }

    public void Stop()
    {
        _active = false;
        _gambleTimer.Stop();
        _stocksTimer.Stop();
    }

    public async Task<LinkSettings> GetSettingsAsync()
    {
        if (_loaded) return Settings;
        var json = await _store.GetSecureAsync(Key);
        try { Settings = string.IsNullOrWhiteSpace(json) ? new LinkSettings() : JsonSerializer.Deserialize<LinkSettings>(json) ?? new LinkSettings(); }
        catch (JsonException) { Settings = new LinkSettings(); }
        Settings.GambleSites = new Dictionary<string, int>((Settings.GambleSites ?? []).Where(kv => kv.Key.Trim().Length > 0)
            .GroupBy(kv => kv.Key.Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.Last().Value), StringComparer.OrdinalIgnoreCase);
        _loaded = true;
        return Settings;
    }

    private Task SaveSettingsAsync() => _store.SetSecureAsync(Key, JsonSerializer.Serialize(Settings));

    private static string SiteKey(string site) => site.Trim().ToLowerInvariant();

    // ----- choices made in Money -----

    /// <summary>Every result from this site goes to this account (null: back to the account for Gamble's results).</summary>
    public async Task SetGambleSiteAccountAsync(string site, int? accountId)
    {
        var s = await GetSettingsAsync();
        if (SiteKey(site).Length == 0) { await SetGambleDefaultAccountAsync(accountId); return; }
        if (accountId is int id && id > 0) s.GambleSites[SiteKey(site)] = id;
        else s.GambleSites.Remove(SiteKey(site));
        await SaveSettingsAsync();
        await SyncGambleAsync();
    }

    /// <summary>Results from sites without an account of their own go here (null = Money's default account).</summary>
    public async Task SetGambleDefaultAccountAsync(int? accountId)
    {
        var s = await GetSettingsAsync();
        s.GambleAccountId = accountId ?? 0;
        await SaveSettingsAsync();
        await SyncGambleAsync();
    }

    public async Task SetGambleCategoryAsync(int categoryId)
    {
        var s = await GetSettingsAsync();
        s.GambleCategoryId = categoryId;
        await SaveSettingsAsync();
        await SyncGambleAsync();
    }

    public async Task SetStocksCategoryAsync(int categoryId)
    {
        var s = await GetSettingsAsync();
        s.StocksCategoryId = categoryId;
        await SaveSettingsAsync();
        await SyncStocksAsync();
    }

    /// <summary>A portfolio's results go to another account (or none: they leave Money).</summary>
    public async Task SetPortfolioAccountAsync(int portfolioId, int? accountId)
    {
        await _store.RunAsync(db =>
        {
            var p = db.StockPortfolios.IgnoreQueryFilters().AsTracking().FirstOrDefault(x => x.Id == portfolioId);
            if (p == null) return;
            p.MoneyAccountId = accountId;
            p.UpdatedAt = DateTime.Now;
            db.SaveChanges();
        });
        await SyncStocksAsync();
        PortfolioChanged?.Invoke();
    }

    /// <summary>A portfolio's account was changed from Money (the Stocks page reloads).</summary>
    public event Action? PortfolioChanged;

    /// <summary>The sites with results, most results first, and the account each one's results go to.</summary>
    public async Task<List<GambleSite>> GambleSitesAsync()
    {
        var s = await GetSettingsAsync();
        var entries = await _store.RunAsync(db => db.GambleEntries.IgnoreQueryFilters().ToList());
        return entries.Where(e => e.IsSettled && e.Profit != 0)
            .GroupBy(e => e.Venue.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new GambleSite(g.Key, g.Count(), g.Sum(e => e.Profit), s.GambleSites.TryGetValue(SiteKey(g.Key), out var a) ? a : null))
            .OrderByDescending(x => x.Results).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // ----- Gamble -----

    public async Task<int> SyncGambleAsync()
    {
        // 2.0.0: not in Recently changed — what Money keeps in step isn't anybody's edit (the session or trade itself is)
        using var upkeep = DataChanges.Upkeep();
        if (!Crypto.IsUnlocked) return 0;
        if (_gambleBusy) { _gambleAgain = true; return 0; }
        _gambleBusy = true;
        int changed = 0, created = 0;
        try
        {
            // Nothing from Gamble yet: leave Money as it is (it sets itself up the first time it's opened).
            var anything = await _store.RunAsync(db => db.GambleEntries.IgnoreQueryFilters().Any() || db.SpinBankrollMoves.IgnoreQueryFilters().Any()
                                                        || db.MoneyEntries.IgnoreQueryFilters().Any(e => e.GambleEntryId != null || e.SpinMoveId != null));
            var s = await GetSettingsAsync();
            if (anything)
            {
                await _ledger.SeedAsync();
                await _gamble.Fx.LoadAsync();
                bool settingsChanged;
                (changed, created, settingsChanged) = await _store.RunAsync(db => GambleWork(db, s));
                if (settingsChanged) await SaveSettingsAsync();
                if (changed > 0) _ledger.NotifyChanged();
            }
            if (created > 0 && !s.GambleNoticeShown)
            {
                s.GambleNoticeShown = true;
                await SaveSettingsAsync();
                var where = await _store.RunAsync(db => db.MoneyEntries.IgnoreQueryFilters().Where(e => e.GambleEntryId != null).Select(e => e.AccountId).ToList());
                var accounts = await _store.RunAsync(db => db.MoneyAccounts.IgnoreQueryFilters().ToList());
                var names = where.Distinct().Select(id => accounts.FirstOrDefault(a => a.Id == id)?.Name).Where(n => !string.IsNullOrEmpty(n)).ToList();
                _toasts.Show($"Gamble's results are in Money now: {where.Count} {(where.Count == 1 ? "result" : "results")}" +
                             (names.Count == 1 ? $", in {names[0]}" : "") + ". Pick the account each site's results go to.",
                    ToastKind.Info, "Choose", () => OpenRequested?.Invoke("Money", new ViewModels.MoneyTarget("Setup", "links")), durationMs: 14000, title: "Gamble → Money");
            }
        }
        catch (Exception ex)
        {
            App.Log("Gamble → Money", ex);
        }
        finally
        {
            _gambleBusy = false;
        }
        if (_gambleAgain) { _gambleAgain = false; await SyncGambleAsync(); }
        return changed;
    }

    /// <summary>The description of a result in the ledger: "Bet · Arsenal v Chelsea · Over 2.5 @ 1.85", "Poker · Spin &amp; Go · 12 games".</summary>
    public static string Describe(GambleEntry e, int games)
    {
        var d = e.Details;
        var text = e.Kind switch
        {
            GambleKind.Sports => "Bet · " + GambleData.Describe(e) + (d.Odds is { } o ? $" @ {GambleDetails.Odds2(o)}" : ""),
            GambleKind.Poker when games > 0 => $"Poker · {(d.Format.Length > 0 ? d.Format : "games")} · {games} game{(games == 1 ? "" : "s")}",
            GambleKind.Poker => GambleData.Describe(e) is { } p && p != "Poker" ? "Poker · " + p : "Poker session",
            _ => "Slots" + (e.Title.Length > 0 ? " · " + e.Title : "")
        };
        if (d.FreeBet) text += " · free bet";
        return text.Length > 120 ? text[..119] + "…" : text;
    }

    private (int Changed, int Created, bool SettingsChanged) GambleWork(AppDbContext db, LinkSettings s)
    {
        var gambles = db.GambleEntries.IgnoreQueryFilters().ToList();
        var linked = db.MoneyEntries.IgnoreQueryFilters().AsTracking().Where(e => e.GambleEntryId != null).ToList();
        var wanted = gambles.Where(g => g.IsSettled && g.Profit != 0).ToList();
        if (wanted.Count == 0 && linked.Count == 0 && !db.SpinBankrollMoves.IgnoreQueryFilters().Any() && !db.MoneyEntries.IgnoreQueryFilters().Any(e => e.SpinMoveId != null))
            return (0, 0, false);
        var games = db.PokerGames.IgnoreQueryFilters().GroupBy(g => g.SessionId).Select(g => new { g.Key, N = g.Count() }).ToDictionary(x => x.Key, x => x.N);
        var accounts = db.MoneyAccounts.IgnoreQueryFilters().ToList();
        bool settingsChanged = false;
        int? categoryId = null;
        if (wanted.Count > 0)
        {
            var (id, made) = Category(db, s.GambleCategoryId, "Gambling", LedgerCategoryKind.Both, Glyphs.Dice, "red");
            if (id != s.GambleCategoryId) { s.GambleCategoryId = id; settingsChanged = true; }
            if (made) settingsChanged = true;
            categoryId = id;
        }
        var payees = Payees(db, wanted.Select(g => g.Venue), categoryId);

        bool Exists(int id) => accounts.Any(a => a.Id == id);
        bool Open(int id) => accounts.Any(a => a.Id == id && !a.IsArchived);
        int? Fallback() => accounts.Where(a => !a.IsArchived).OrderByDescending(a => a.IsDefault).ThenBy(a => a.SortOrder).ThenBy(a => a.Id).Select(a => (int?)a.Id).FirstOrDefault();
        // An archived account keeps the results it has; new ones go to an open one.
        int? AccountFor(string venue, bool isNew)
        {
            bool Usable(int id) => isNew ? Open(id) : Exists(id);
            if (venue.Length > 0 && s.GambleSites.TryGetValue(SiteKey(venue), out var site) && Usable(site)) return site;
            if (s.GambleAccountId > 0 && Usable(s.GambleAccountId)) return s.GambleAccountId;
            return Fallback();
        }

        var byGamble = linked.GroupBy(e => e.GambleEntryId!.Value).ToDictionary(g => g.Key, g => g.OrderBy(e => e.Id).First());
        var keep = new HashSet<MoneyEntry>(ReferenceEqualityComparer.Instance);
        int changed = 0, created = 0;
        var now = DateTime.Now;
        foreach (var g in wanted)
        {
            var venue = g.Venue.Trim();
            var profit = g.Profit;
            var entry = byGamble.GetValueOrDefault(g.Id);
            bool isNew = entry == null;
            if (entry == null)
            {
                entry = new MoneyEntry { Kind = EntryKind.Gamble, GambleEntryId = g.Id, CreatedAt = now };
                db.MoneyEntries.Add(entry);
                created++;
            }
            keep.Add(entry);
            var want = new Wanted(GambleData.When(g).Date, Math.Abs(profit), profit > 0 ? EntryDirection.Income : EntryDirection.Expense, EntryKind.Gamble,
                AccountFor(venue, isNew), null, categoryId, venue.Length > 0 ? payees[venue].Id : null, Describe(g, games.GetValueOrDefault(g.Id)), g.IsPrivate, false);
            if (Apply(entry, want, now) || isNew) changed++;
        }
        foreach (var e in linked.Where(e => !keep.Contains(e)))
        {
            db.MoneyEntries.Remove(e);
            changed++;
        }
        changed += MovesWork(db, s, accounts, AccountFor, ref categoryId, ref settingsChanged, now);
        if (changed > 0) db.SaveChanges();
        return (changed, created, settingsChanged);
    }

    /// <summary>
    /// Spin &amp; Go bankrolls' money (1.4.9). A bonus is a result like a game's: money in, in the site's account. A deposit or a
    /// withdrawal with a Money account picked is a transfer between that account and the site's own account — only when the
    /// site has an account of its own (Money → Setup → From other tabs); otherwise the results already land in your account
    /// and moving money there and back changes nothing. A fee is money out. A withdrawal still on its way waits; corrections
    /// stay in Spin &amp; Go. Fee entries are linked with the move's id below zero.
    /// </summary>
    private int MovesWork(AppDbContext db, LinkSettings s, List<MoneyAccount> accounts, Func<string, bool, int?> accountFor, ref int? categoryId, ref bool settingsChanged, DateTime now)
    {
        var moves = db.SpinBankrollMoves.IgnoreQueryFilters().ToList();
        var linked = db.MoneyEntries.IgnoreQueryFilters().AsTracking().Where(e => e.SpinMoveId != null).ToList();
        if (moves.Count == 0 && linked.Count == 0) return 0;
        var bankrolls = db.SpinBankrolls.IgnoreQueryFilters().ToList().ToDictionary(b => b.Id);
        var app = _app.Current.Currency;
        bool Exists(int? id) => id is int i && accounts.Any(a => a.Id == i);
        int? cat = categoryId;
        bool settingsDirty = false;
        int Cat()
        {
            if (cat is int c) return c;
            var (id, made) = Category(db, s.GambleCategoryId, "Gambling", LedgerCategoryKind.Both, Glyphs.Dice, "red");
            if (id != s.GambleCategoryId || made) { s.GambleCategoryId = id; settingsDirty = true; }
            cat = id;
            return id;
        }
        var payees = Payees(db, bankrolls.Values.Select(b => b.Site), categoryId);
        var wanted = new List<(int Key, Wanted Want)>();
        foreach (var m in moves)
        {
            if (!bankrolls.TryGetValue(m.BankrollId, out var b)) continue;
            var site = b.Site.Trim();
            bool hidden = m.IsPrivate || b.IsPrivate;
            var currency = b.Currency.Trim().Length > 0 ? b.Currency.Trim().ToUpperInvariant() : app;
            var day = m.Date;
            decimal InApp(decimal v) => currency.Equals(app, StringComparison.OrdinalIgnoreCase) || v == 0 ? v
                : _gamble.Fx.Rate(currency, app, day) is { } r ? Math.Round(v * r, 2) : v;
            int? payee = site.Length > 0 && payees.TryGetValue(site, out var py) ? py.Id : null;
            var siteAccount = accountFor(site, true);
            bool own = site.Length > 0 && s.GambleSites.ContainsKey(SiteKey(site)) && siteAccount is int;
            var date = m.Date.Date;
            var name = b.DisplayName;
            decimal amount = InApp(Math.Abs(m.Amount)), fee = InApp(Math.Abs(m.Fee));
            switch (m.Kind)
            {
                case BankrollMoveKind.Bonus when amount > 0:
                    wanted.Add((m.Id, new Wanted(date, amount, EntryDirection.Income, EntryKind.Gamble, siteAccount, null, Cat(), payee,
                        "Spin & Go · bonus" + (m.Note.Length > 0 ? " · " + m.Note : ""), hidden, false)));
                    break;
                case BankrollMoveKind.Deposit when Exists(m.MoneyAccountId):
                    if (own && siteAccount != m.MoneyAccountId && amount > 0)
                        wanted.Add((m.Id, new Wanted(date, amount, EntryDirection.Expense, EntryKind.Transfer, m.MoneyAccountId, siteAccount, null, null, "Into " + name, hidden, true)));
                    if (fee > 0)
                        wanted.Add((-m.Id, new Wanted(date, fee, EntryDirection.Expense, EntryKind.Gamble, m.MoneyAccountId, null, Cat(), payee, "Deposit fee · " + name, hidden, false)));
                    break;
                case BankrollMoveKind.Withdrawal when Exists(m.MoneyAccountId) && !m.IsPending:
                    if (own && siteAccount != m.MoneyAccountId && amount - fee > 0)
                        wanted.Add((m.Id, new Wanted(date, amount - fee, EntryDirection.Expense, EntryKind.Transfer, siteAccount, m.MoneyAccountId, null, null, "Out of " + name, hidden, true)));
                    if (fee > 0)
                        wanted.Add((-m.Id, new Wanted(date, fee, EntryDirection.Expense, EntryKind.Gamble, own ? siteAccount : m.MoneyAccountId, null, Cat(), payee,
                            "Withdrawal fee · " + name, hidden, false)));
                    break;
            }
        }
        categoryId = cat;
        if (settingsDirty) settingsChanged = true;
        var byMove = linked.GroupBy(e => e.SpinMoveId!.Value).ToDictionary(g => g.Key, g => g.OrderBy(e => e.Id).First());
        var keep = new HashSet<MoneyEntry>(ReferenceEqualityComparer.Instance);
        int changed = 0;
        foreach (var (key, want) in wanted)
        {
            var entry = byMove.GetValueOrDefault(key);
            bool isNew = entry == null;
            if (entry == null)
            {
                entry = new MoneyEntry { SpinMoveId = key, CreatedAt = now };
                db.MoneyEntries.Add(entry);
            }
            keep.Add(entry);
            if (Apply(entry, want, now) || isNew) changed++;
        }
        foreach (var e in linked.Where(e => !keep.Contains(e)))
        {
            db.MoneyEntries.Remove(e);
            changed++;
        }
        return changed;
    }

    // ----- Stocks -----

    public async Task<int> SyncStocksAsync()
    {
        // 2.0.0: not in Recently changed — what Money keeps in step isn't anybody's edit (the session or trade itself is)
        using var upkeep = DataChanges.Upkeep();
        if (!Crypto.IsUnlocked) return 0;
        if (_stocksBusy) { _stocksAgain = true; return 0; }
        _stocksBusy = true;
        int changed = 0;
        try
        {
            var s = await GetSettingsAsync();
            bool settingsChanged;
            (changed, settingsChanged) = await _store.RunAsync(db => StocksWork(db, s));
            if (settingsChanged) await SaveSettingsAsync();
            if (changed > 0) _ledger.NotifyChanged();
        }
        catch (Exception ex)
        {
            App.Log("Stocks → Money", ex);
        }
        finally
        {
            _stocksBusy = false;
        }
        if (_stocksAgain) { _stocksAgain = false; await SyncStocksAsync(); }
        return changed;
    }

    private (int Changed, bool SettingsChanged) StocksWork(AppDbContext db, LinkSettings s)
    {
        var portfolios = db.StockPortfolios.IgnoreQueryFilters().ToList();
        var linked = db.MoneyEntries.IgnoreQueryFilters().AsTracking().Where(e => e.StockTradeId != null).ToList();
        var accounts = db.MoneyAccounts.IgnoreQueryFilters().ToList();
        bool Exists(int? id) => id is int i && accounts.Any(a => a.Id == i);
        var live = portfolios.Where(p => !p.IsPractice && Exists(p.MoneyAccountId)).ToList();
        if (live.Count == 0 && linked.Count == 0) return (0, false);
        var stocks = db.Stocks.IgnoreQueryFilters().ToList().ToDictionary(x => x.Id);
        var trades = db.StockTrades.IgnoreQueryFilters().ToList();
        bool settingsChanged = false;
        int? categoryId = null;
        int Cat()
        {
            if (categoryId is int c) return c;
            var (id, made) = Category(db, s.StocksCategoryId, "Investments", LedgerCategoryKind.Both, Glyphs.Market, "blue");
            if (id != s.StocksCategoryId || made) { s.StocksCategoryId = id; settingsChanged = true; }
            categoryId = id;
            return id;
        }

        var byTrade = linked.GroupBy(e => e.StockTradeId!.Value).ToDictionary(g => g.Key, g => g.OrderBy(e => e.Id).First());
        var keep = new HashSet<MoneyEntry>(ReferenceEqualityComparer.Instance);
        var now = DateTime.Now;
        int changed = 0;
        var payees = live.Count == 0 ? new Dictionary<string, MoneyPayee>() : Payees(db, live.Select(p => p.DisplayName), null);
        foreach (var p in live)
        {
            var mine = trades.Where(t => t.PortfolioId == p.Id).ToList();
            var state = StockMath.Replay(p, mine, stocks);
            int account = p.MoneyAccountId!.Value;
            int? payee = payees.TryGetValue(p.DisplayName, out var py) ? py.Id : null;
            foreach (var t in mine)
            {
                var stock = t.StockId is int sid ? stocks.GetValueOrDefault(sid) : null;
                var symbol = stock?.Symbol ?? "";
                bool hidden = t.IsPrivate || p.IsPrivate || (stock?.IsPrivate ?? false);
                var date = t.Date.Date;
                Wanted? want = null;
                switch (t.Kind)
                {
                    case StockTradeKind.Sell:
                        var realized = Math.Round(state.RealizedByTrade.GetValueOrDefault(t.Id), 2);
                        if (realized != 0)
                            want = new Wanted(date, Math.Abs(realized), realized > 0 ? EntryDirection.Income : EntryDirection.Expense, EntryKind.Stocks, account, null, Cat(), payee,
                                $"Sold {StockFormat.Shares(t.Quantity)} {symbol}" + (realized > 0 ? " · gain" : " · loss"), hidden, false);
                        break;
                    case StockTradeKind.Dividend when t.Total > 0:
                        want = new Wanted(date, t.Total, EntryDirection.Income, EntryKind.Stocks, account, null, Cat(), payee, $"Dividend · {symbol}".TrimEnd(' ', '·'), hidden, false);
                        break;
                    case StockTradeKind.Interest when t.Total > 0:
                        want = new Wanted(date, t.Total, EntryDirection.Income, EntryKind.Stocks, account, null, Cat(), payee, "Interest on cash", hidden, false);
                        break;
                    case StockTradeKind.Fee when t.Total > 0:
                        want = new Wanted(date, t.Total, EntryDirection.Expense, EntryKind.Stocks, account, null, Cat(), payee, "Broker fee" + (t.Note.Length > 0 ? " · " + t.Note : ""), hidden, false);
                        break;
                    case StockTradeKind.Deposit when t.Total > 0:
                        // From one of your accounts: a transfer. From outside (or money already there): the balance moves, it isn't income.
                        want = t.TransferAccountId is int from && from != account && Exists(from)
                            ? new Wanted(date, t.Total, EntryDirection.Expense, EntryKind.Transfer, from, account, null, null, $"Into {p.DisplayName}", hidden, true)
                            : new Wanted(date, t.Total, EntryDirection.Income, EntryKind.Stocks, account, null, null, payee, $"Into {p.DisplayName} from outside Satchel", hidden, true);
                        break;
                    case StockTradeKind.Withdrawal when t.Total > 0:
                        want = t.TransferAccountId is int dest && dest != account && Exists(dest)
                            ? new Wanted(date, t.Total, EntryDirection.Expense, EntryKind.Transfer, account, dest, null, null, $"Out of {p.DisplayName}", hidden, true)
                            : new Wanted(date, t.Total, EntryDirection.Expense, EntryKind.Stocks, account, null, null, payee, $"Out of {p.DisplayName}, outside Satchel", hidden, true);
                        break;
                }
                if (want == null) continue;
                var entry = byTrade.GetValueOrDefault(t.Id);
                bool isNew = entry == null;
                if (entry == null)
                {
                    entry = new MoneyEntry { StockTradeId = t.Id, CreatedAt = now };
                    db.MoneyEntries.Add(entry);
                }
                keep.Add(entry);
                if (Apply(entry, want, now) || isNew) changed++;
            }
        }
        foreach (var e in linked.Where(e => !keep.Contains(e)))
        {
            db.MoneyEntries.Remove(e);
            changed++;
        }
        if (changed > 0) db.SaveChanges();
        return (changed, settingsChanged);
    }

    // ----- shared -----

    /// <summary>What an entry should say; the other tab owns all of it (tags stay yours).</summary>
    private sealed record Wanted(DateTime Date, decimal Amount, EntryDirection Direction, EntryKind Kind, int? AccountId, int? TransferAccountId,
        int? CategoryId, int? PayeeId, string Note, bool IsPrivate, bool ExcludeFromTotals);

    /// <summary>Writes what differs; true when something did.</summary>
    private static bool Apply(MoneyEntry e, Wanted w, DateTime now)
    {
        bool same = e.Date == w.Date && e.Amount == w.Amount && e.Direction == w.Direction && e.Kind == w.Kind && e.AccountId == w.AccountId
                    && e.TransferAccountId == w.TransferAccountId && e.CategoryId == w.CategoryId && e.PayeeId == w.PayeeId && e.Note == w.Note
                    && e.IsPrivate == w.IsPrivate && e.ExcludeFromTotals == w.ExcludeFromTotals && e.ItemId == null && e.ItemName.Length == 0;
        if (same) return false;
        e.Date = w.Date;
        e.Amount = w.Amount;
        e.Direction = w.Direction;
        e.Kind = w.Kind;
        e.AccountId = w.AccountId;
        e.TransferAccountId = w.TransferAccountId;
        e.CategoryId = w.CategoryId;
        e.PayeeId = w.PayeeId;
        e.Note = w.Note;
        e.IsPrivate = w.IsPrivate;
        e.ExcludeFromTotals = w.ExcludeFromTotals;
        e.ItemId = null;
        e.ItemName = "";
        e.Quantity = null;
        e.UpdatedAt = now;
        return true;
    }

    /// <summary>The category to use: the one chosen, else one with this name, else a new one.</summary>
    private static (int Id, bool Made) Category(AppDbContext db, int chosen, string name, LedgerCategoryKind kind, string icon, string color)
    {
        var all = db.MoneyCategories.IgnoreQueryFilters().ToList();
        if (chosen > 0 && all.Any(c => c.Id == chosen)) return (chosen, false);
        var found = all.FirstOrDefault(c => string.Equals(c.Name.Trim(), name, StringComparison.CurrentCultureIgnoreCase));
        if (found != null) return (found.Id, false);
        var made = new MoneyCategory { Name = name, Kind = kind, Icon = icon, Color = color, SortOrder = all.Count == 0 ? 0 : all.Max(c => c.SortOrder) + 1 };
        db.MoneyCategories.Add(made);
        db.SaveChanges();
        return (made.Id, true);
    }

    /// <summary>The payees for these names (sites, brokers), made if they're new.</summary>
    private static Dictionary<string, MoneyPayee> Payees(AppDbContext db, IEnumerable<string> names, int? categoryId)
    {
        var all = db.MoneyPayees.IgnoreQueryFilters().AsTracking().ToList();
        var map = all.GroupBy(p => p.Name.Trim(), StringComparer.CurrentCultureIgnoreCase).ToDictionary(g => g.Key, g => g.OrderBy(p => p.Id).First(), StringComparer.CurrentCultureIgnoreCase);
        bool added = false;
        foreach (var name in names.Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase))
        {
            if (map.ContainsKey(name)) continue;
            var p = new MoneyPayee { Name = name, UseCount = 1, DefaultCategoryId = categoryId, LastUsedAt = DateTime.Now };
            db.MoneyPayees.Add(p);
            map[name] = p;
            added = true;
        }
        if (added) db.SaveChanges();
        return map;
    }
}
