#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Mail;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.4.6 checks: Gamble's results in Money (one locked entry per settled bet or session, accounts per site), the
/// Stocks tab (portfolio arithmetic, trades, Money entries for sales, dividends, fees and money in or out, net worth at
/// today's prices, the pages and dialogs), and Gmail's pacing. <c>--debug-v146-online</c> checks the real price, search,
/// exchange-rate and news sources (only public tickers are sent).
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V146TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        await Task.Delay(600);
        // No internet here: prices are set by hand so every number is known.
        Svc<SettingsService>().Current.OnlineFeatures = false;
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("Logic", () => Logic146Async(log)),
                     ("Gamble → Money", () => GambleMoney146Async(window, vm, dir, log)),
                     ("Stocks → Money", () => StocksMoney146Async(window, vm, dir, log)),
                     ("Stocks pages", () => StocksPages146Async(window, vm, dir, log)),
                 })
        {
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            File.WriteAllText(Path.Combine(dir, "v146.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v146.txt"), log.ToString());
    }

    // ===== pure logic =====

    private static StockTrade T(StockTradeKind kind, int days, decimal total, int? stock = null, decimal qty = 0, decimal price = 0, decimal fee = 0, int? account = null, int id = 0) =>
        new() { Id = id, Kind = kind, Date = DateTime.Today.AddDays(-days).AddHours(12), Total = total, StockId = stock, Quantity = qty, Price = price, Fee = fee, TransferAccountId = account };

    private static async Task Logic146Async(StringBuilder log)
    {
        var sap = new Stock { Id = 1, Symbol = "SAP.DE", Currency = "EUR" };
        var stocks = new Dictionary<int, Stock> { [1] = sap };
        var real = new StockPortfolio { Id = 1, Name = "Broker" };
        var trades = new List<StockTrade>
        {
            T(StockTradeKind.Deposit, 20, 1500, id: 1),
            T(StockTradeKind.Buy, 19, 501, 1, 10, 50, 1, id: 2),
            T(StockTradeKind.Buy, 10, 601, 1, 10, 60, 1, id: 3),
            T(StockTradeKind.Sell, 5, 349, 1, 5, 70, 1, id: 4),
            T(StockTradeKind.Dividend, 3, 10, 1, id: 5),
            T(StockTradeKind.Fee, 2, 3, id: 6),
            T(StockTradeKind.Withdrawal, 1, 100, id: 7),
        };
        var s = StockMath.Replay(real, trades, stocks);
        var pos = s.Positions[1];
        Check(log, pos.Shares == 15 && pos.Cost == 826.5m && pos.AverageCost == 55.1m, $"average cost: 15 shares cost 826.50, 55.10 each ({pos.Shares}, {pos.Cost}, {pos.AverageCost})");
        Check(log, s.RealizedByTrade[4] == 73.5m && s.Realized == 73.5m, $"selling 5 for 349 after the fee makes 349 − 5 × 55.10 = 73.50 ({s.RealizedByTrade.GetValueOrDefault(4)})");
        Check(log, s.Cash == 654m && s.Invested == 1400m && s.Shortfall == 0, $"cash 1500 − 501 − 601 + 349 + 10 − 3 − 100 = 654, put in 1400 ({s.Cash}, {s.Invested})");
        Check(log, s.Fees == 6m && s.Dividends == 10m, $"fees: 3 on its own + three commissions of 1 = 6; dividends 10 ({s.Fees}, {s.Dividends})");
        Check(log, s.Cash + s.Cost == 1480.5m, "cash plus what the shares cost = 1,480.50 — what the Money account holds");
        var split = StockMath.Replay(real, trades.Append(T(StockTradeKind.Split, 0, 0, 1, 2, id: 8)), stocks);
        Check(log, split.Positions[1].Shares == 30 && split.Positions[1].Cost == 826.5m && split.Positions[1].AverageCost == 27.55m, "a 2-for-1 split: 30 shares, the same cost, half the average");
        var bare = StockMath.Replay(real, [T(StockTradeKind.Buy, 5, 501, 1, 10, 50, 1, id: 9)], stocks);
        Check(log, bare.Cash == 0 && bare.Shortfall == 501 && bare.Invested == 501, "a buy without money recorded: the 501 counts as money from outside");
        var practice = new StockPortfolio { Id = 2, Name = "Practice", IsPractice = true };
        practice.StartingCash = 10000;
        var p = StockMath.Replay(practice, [T(StockTradeKind.Buy, 5, 501, 1, 10, 50, 1, id: 10)], stocks);
        Check(log, p.Cash == 9499 && p.Invested == 10000, "practice money: 10,000 to start, 9,499 left after a buy");
        Check(log, StockMath.TradeTotal(StockTradeKind.Buy, 10, 50, 1, 1) == 501 && StockMath.TradeTotal(StockTradeKind.Sell, 5, 70, 1, 1) == 349
                   && StockMath.TradeTotal(StockTradeKind.Buy, 2, 200, 0.9m, 0) == 360, "totals: shares × price × rate, plus the fee on a buy, less it on a sale");

        // The value curve with a fixed price: the last day is cash plus the shares at today's price.
        sap.QuoteJson = new StockQuote { Price = 60, PreviousClose = 58, Currency = "EUR", Time = DateTimeOffset.Now.ToUnixTimeSeconds() }.Serialize();
        var book = new PriceBook("EUR", new FxBook());
        var curve = StockMath.Curve(real, trades, stocks, book, DateTime.Today.AddYears(-1));
        Check(log, curve.Count == 21 && curve[^1].Value == 654 + 15 * 60 && curve[^1].Invested == 1400, $"the curve: 21 days from the first trade, ending at {curve.LastOrDefault()?.Value} (1,554) with 1,400 put in");
        Check(log, StockMath.DayChange(s, book) == 30, "today: 15 shares × (60 − 58) = 30");

        // Yahoo's chart answer: pence become pounds, timestamps the exchange's own days, dividends and splits read.
        var json = """{"chart":{"result":[{"meta":{"currency":"GBp","symbol":"VOD.L","regularMarketPrice":7250.0,"chartPreviousClose":7100.0,"fiftyTwoWeekHigh":8000,"fiftyTwoWeekLow":6000,"longName":"Vodafone","instrumentType":"EQUITY","gmtoffset":0,"regularMarketTime":1794517201},"timestamp":[1794234600,1794321000],"indicators":{"quote":[{"close":[7100.0,null]}]},"events":{"dividends":{"1":{"amount":2.25,"date":1794234600}}}}]}}""";
        var (q, h) = MarketData.ParseChart(json);
        Check(log, q != null && Math.Abs(q.Price - 72.5) < 1e-9 && q.Currency == "GBP" && Math.Abs(q.PreviousClose - 71) < 1e-9 && h != null && h.Closes.Count == 1
                   && Math.Abs(h.Closes[0] - 71) < 1e-9 && h.Dividends.Count == 1 && Math.Abs(h.Dividends[0].Value - 0.0225) < 1e-9,
            $"a London price in pence: 72.50 GBP, one close (the empty one skipped), a dividend of 0.0225 ({q?.Price}, {q?.Currency}, {h?.Closes.Count})");
        var fx = new Dictionary<string, StockQuote>(StringComparer.OrdinalIgnoreCase) { ["USDEUR=X"] = new StockQuote { Price = 0.9 } };
        Check(log, MarketData.FxFrom(fx, "USD", "EUR") == 0.9m && MarketData.FxFrom(fx, "USD", "BGN") == Math.Round(0.9m * 1.95583m, 6) && MarketData.FxFrom(fx, "EUR", "BGN") == 1.95583m
                   && MarketData.FxFrom(fx, "EUR", "EUR") == 1 && MarketData.FxFrom(fx, "GBP", "EUR") == null,
            "exchange rates: USD→EUR from the quote, the lev through the euro (1.95583), none for an unknown pair");
        Check(log, MarketData.FxSymbols(["USD", "EUR", "GBP"], "BGN").SequenceEqual(["USDEUR=X", "GBPEUR=X"]), "the lev asks for the pairs to the euro");

        // Showing numbers (the app's culture is en-GB here).
        Check(log, StockFormat.Price(354.88m, "USD") == "$354.88" && StockFormat.Price(171.16m, "EUR") == "171.16 €" && StockFormat.Price(0.1234m, "USD") == "$0.1234",
            $"prices: {StockFormat.Price(354.88m, "USD")}, {StockFormat.Price(171.16m, "EUR")}, {StockFormat.Price(0.1234m, "USD")}");
        Check(log, StockFormat.Pct(0.0123) == "+1.23%" && StockFormat.Pct(-0.004) == "−0.40%" && StockFormat.Pct(0.2, sign: false) == "20.0%" && StockFormat.Shares(1.5m) == "1.5",
            $"changes: {StockFormat.Pct(0.0123)}, {StockFormat.Pct(-0.004)}, {StockFormat.Pct(0.2, sign: false)}, shares {StockFormat.Shares(1.5m)}");
        Check(log, StockFormat.Split(4) == "4-for-1 split" && StockFormat.Split(0.1m) == "1-for-10 reverse split", "split names");
        Check(log, StockRow.Badge("VWCE.DE") == "VW" && StockRow.Badge("BTC-USD") == "BT" && StockRow.Badge("A") == "A", "ticker badges");

        // Gmail: what counts as "slow down", and the pacing (50 units a second after a burst of 100).
        Check(log, GmailApi.IsRateLimit((HttpStatusCode)429, "") && GmailApi.IsRateLimit(HttpStatusCode.Forbidden, "{\"error\":{\"errors\":[{\"reason\":\"rateLimitExceeded\"}]}}")
                   && GmailApi.IsRateLimit(HttpStatusCode.Forbidden, "Quota exceeded for quota metric 'Total Query Cost'") && !GmailApi.IsRateLimit(HttpStatusCode.Forbidden, "insufficient permissions"),
            "Gmail's rate-limit answers are recognised (429, and 403 with a rate or quota reason)");
        var pacer = new GmailPacer();
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) await pacer.WaitAsync(5, CancellationToken.None);
        var burst = watch.Elapsed;
        for (int i = 0; i < 10; i++) await pacer.WaitAsync(5, CancellationToken.None);
        var paced = watch.Elapsed;
        Check(log, burst < TimeSpan.FromMilliseconds(150) && paced > TimeSpan.FromMilliseconds(850) && paced < TimeSpan.FromSeconds(2.5),
            $"20 header fetches go at once, the next 10 take about a second ({burst.TotalMilliseconds:0} ms, {paced.TotalMilliseconds:0} ms)");
        pacer.Pause(TimeSpan.FromMilliseconds(500));
        watch.Restart();
        await pacer.WaitAsync(1, CancellationToken.None);
        Check(log, watch.Elapsed > TimeSpan.FromMilliseconds(450), $"after Google says \"slow down\" every call waits ({watch.Elapsed.TotalMilliseconds:0} ms)");
    }

    // ===== Gamble → Money =====

    private static async Task WaitLinks()
    {
        var links = Svc<LedgerLinks>();
        await Task.Delay(350);
        await Until(() => !links.IsBusy, 80);
    }

    private static async Task GambleMoney146Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var gamble = Svc<GambleService>();
        var links = Svc<LedgerLinks>();
        var ledger = Svc<Ledger>();
        var store = Svc<DataStore>();
        var dialogs = Svc<DialogService>();
        await ledger.SeedAsync();
        await gamble.LoadAsync();
        var accounts = store.Run(db => db.MoneyAccounts.ToList());
        var cash = accounts.First(a => a.Name == "Cash");
        var bank = accounts.First(a => a.Name == "Bank card");
        var savings = accounts.First(a => a.Name == "Savings");

        var session = new GambleEntry { Kind = GambleKind.Poker, Status = GambleStatus.Finished, Venue = "PokerStars", Date = DateTime.Today.AddHours(20), SettledAt = DateTime.Today.AddHours(22), Minutes = 120 };
        session.Stake = 50;
        session.Return = 80;
        session.SetDetails(new GambleDetails { Format = "Cash game", Game = "No-limit Hold'em", Stakes = "0.05/0.10", Online = true });
        await gamble.AddAsync(session);
        var bet = new GambleEntry { Kind = GambleKind.Sports, Status = GambleStatus.Lost, Venue = "Bet365", Title = "Arsenal v Chelsea", Date = DateTime.Today.AddDays(-1).AddHours(18), SettledAt = DateTime.Today.AddDays(-1).AddHours(21) };
        bet.Stake = 10;
        bet.Return = 0;
        bet.SetDetails(new GambleDetails { Odds = 1.85m, Market = "Over / under goals", Selection = "Over 2.5" });
        await gamble.AddAsync(bet);
        var open = new GambleEntry { Kind = GambleKind.Sports, Status = GambleStatus.Pending, Venue = "Bet365", Title = "Milan v Inter", Date = DateTime.Now };
        open.Stake = 5;
        open.SetDetails(new GambleDetails { Odds = 2.1m, Selection = "Milan" });
        await gamble.AddAsync(open);
        var running = new GambleEntry { Kind = GambleKind.Slots, Venue = "Casino", Title = "Book of Dead" };
        running.Stake = 20;
        await gamble.StartAsync(running);
        var voided = new GambleEntry { Kind = GambleKind.Sports, Status = GambleStatus.Void, Venue = "Bet365", Title = "Rained off", Date = DateTime.Now, SettledAt = DateTime.Now };
        voided.Stake = 5;
        voided.Return = 5;
        await gamble.AddAsync(voided);
        await WaitLinks();

        List<MoneyEntry> Linked() => store.Run(db => db.MoneyEntries.IgnoreQueryFilters().Where(e => e.GambleEntryId != null).ToList());
        var linked = Linked();
        Check(log, linked.Count == 2, $"two settled results with a win or a loss are in Money — not the open bet, the running session or the void bet ({linked.Count})");
        var win = linked.FirstOrDefault(e => e.GambleEntryId == session.Id);
        var loss = linked.FirstOrDefault(e => e.GambleEntryId == bet.Id);
        var category = store.Run(db => db.MoneyCategories.ToList()).FirstOrDefault(c => c.Name == "Gambling");
        var payees = store.Run(db => db.MoneyPayees.ToList());
        Check(log, win != null && win.Amount == 30 && win.Direction == EntryDirection.Income && win.Kind == EntryKind.Gamble && win.Date == DateTime.Today
                   && win.Note.StartsWith("Poker", StringComparison.Ordinal) && payees.FirstOrDefault(p => p.Id == win.PayeeId)?.Name == "PokerStars",
            $"the poker session: +30 (80 out − 50 in), money in, from PokerStars, \"{win?.Note}\"");
        Check(log, loss != null && loss.Amount == 10 && loss.Direction == EntryDirection.Expense && loss.Date == DateTime.Today.AddDays(-1) && loss.Note.Contains("@ 1.85"),
            $"the lost bet: −10, yesterday, \"{loss?.Note}\"");
        Check(log, category != null && category.Kind == LedgerCategoryKind.Both && win?.CategoryId == category.Id && loss?.CategoryId == category.Id,
            "a \"Gambling\" category (in and out) is made, and both are filed under it");
        Check(log, win?.AccountId == cash.Id && loss?.AccountId == cash.Id, "with no account chosen they go to Money's default account (Cash)");

        await gamble.SettleAsync(open, GambleStatus.Won);
        await WaitLinks();
        var won = Linked().FirstOrDefault(e => e.GambleEntryId == open.Id);
        Check(log, won != null && won.Amount == 5.5m && won.Direction == EntryDirection.Income, $"settling the open bet as won adds +5.50 (5 at 2.10) ({won?.Amount})");

        session.Return = 100;
        await gamble.UpdateAsync(session);
        await WaitLinks();
        Check(log, Linked().First(e => e.GambleEntryId == session.Id).Amount == 50, "changing the session in Gamble changes Money's entry (+50)");

        var undo = await gamble.DeleteAsync([bet]);
        await WaitLinks();
        Check(log, Linked().All(e => e.GambleEntryId != bet.Id) && Linked().Count == 2, "deleting the bet in Gamble removes its entry");
        await undo();
        await WaitLinks();
        Check(log, Linked().Count == 3 && Linked().Any(e => e.Amount == 10 && e.Direction == EntryDirection.Expense), "undo brings the bet and its entry back");

        await links.SetGambleSiteAccountAsync("PokerStars", bank.Id);
        await WaitLinks();
        var after = Linked();
        Check(log, after.Where(e => e.PayeeId == payees.First(p => p.Name == "PokerStars").Id).All(e => e.AccountId == bank.Id)
                   && after.Where(e => e.PayeeId != payees.First(p => p.Name == "PokerStars").Id).All(e => e.AccountId == cash.Id),
            "PokerStars gets its own account (Bank card): its results move there, Bet365's stay in Cash");
        var next = new GambleEntry { Kind = GambleKind.Poker, Status = GambleStatus.Finished, Venue = "pokerstars", Date = DateTime.Today.AddHours(9), SettledAt = DateTime.Today.AddHours(10), Minutes = 60 };
        next.Stake = 20;
        next.Return = 5;
        await gamble.AddAsync(next);
        await WaitLinks();
        Check(log, Linked().FirstOrDefault(e => e.GambleEntryId == next.Id)?.AccountId == bank.Id, "a new PokerStars result (any spelling) goes straight to Bank card");
        await links.SetGambleDefaultAccountAsync(savings.Id);
        await WaitLinks();
        Check(log, Linked().Where(e => e.Note.StartsWith("Bet", StringComparison.Ordinal)).All(e => e.AccountId == savings.Id), "a new default account moves the other sites' results (Bet365 → Savings)");

        await Svc<PrivacyService>().SetAsync(session, true, quiet: true);
        await WaitLinks();
        Check(log, Linked().First(e => e.GambleEntryId == session.Id).IsPrivate, "a private session makes a private entry");
        await Svc<PrivacyService>().SetAsync(session, false, quiet: true);
        await WaitLinks();

        // Money: the rows are locked; opening one shows the account and category, not the amount.
        var money = await PageAsync<MoneyViewModel>(vm, "Money", new MoneyTarget("Entries"), 1500);
        await money.ReloadAsync();
        money.Entries.SetPeriodCommand.Execute("all");
        await Task.Delay(500);
        var rows = money.Entries.Days.SelectMany(d => d.Rows).ToList();
        var locked = rows.Where(r => r.IsLocked).ToList();
        Check(log, locked.Count == 4 && locked.All(r => r.KindGlyph == Glyphs.Dice) && locked.Any(r => r.Title == "PokerStars" && r.AmountText.StartsWith("+")),
            $"Money → Entries: four locked rows with the dice mark ({locked.Count})");
        Capture(window, Path.Combine(dir, "money-entries.png"));
        var target = money.Data!.Entries.First(e => e.GambleEntryId == next.Id);
        int before = Linked().Count;
        await money.DeleteEntriesAsync([target]);
        await Task.Delay(300);
        Check(log, Linked().Count == before, "deleting it in Money is refused (it's deleted in Gamble)");
        _ = money.EditEntryAsync(target);
        var dialog = await WaitDialog<LinkedEntryDialogViewModel>(dialogs);
        Check(log, dialog != null && dialog.IsGamble && dialog.CanPickAccount && dialog.Account?.Id == bank.Id && dialog.AmountText.StartsWith("−"),
            $"the entry opens locked: {dialog?.AmountText} from {dialog?.Where}, account {dialog?.Account?.Name}");
        if (dialog != null)
        {
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "money-linked-dialog.png"));
            dialog.Account = dialog.Accounts.First(a => a.Id == cash.Id);
            dialog.Tags = "poker";
            dialog.SaveCommand.Execute(null);
            await WaitLinks();
            await Until(() => Linked().Where(e => e.Note.StartsWith("Poker", StringComparison.Ordinal)).All(e => e.AccountId == cash.Id));
        }
        var settings = await links.GetSettingsAsync();
        Check(log, Linked().Where(e => e.Note.StartsWith("Poker", StringComparison.Ordinal)).All(e => e.AccountId == cash.Id) && settings.GambleSites.GetValueOrDefault("pokerstars") == cash.Id
                   && store.Run(db => db.MoneyEntries.First(e => e.Id == target.Id).Tags) == "poker",
            "picking Cash in that dialog moves every PokerStars result there (the tag stays on that entry)");
        var csv = "Date,Direction,Amount,Category,Account,Kind\n2026-11-01,Expense,5,Gambling,Cash,Gamble\n";
        var report = await ledger.ImportCsvAsync(csv);
        Check(log, report.Imported == 1 && store.Run(db => db.MoneyEntries.Count(e => e.Kind == EntryKind.Gamble && e.GambleEntryId == null)) == 0,
            "an imported row marked Gamble is an ordinary entry (links don't travel)");
        money.Show("Setup");
        money.Setup.SetTabCommand.Execute("links");
        await Task.Delay(1200);
        Check(log, money.Setup.GambleSites.Count == 2 && money.Setup.GambleSites.Any(s => s.Site == "PokerStars" && s.AccountId == cash.Id),
            $"Money → Setup → From other tabs lists the sites ({string.Join(", ", money.Setup.GambleSites.Select(s => s.Site + "=" + s.AccountId))})");
        Capture(window, Path.Combine(dir, "money-setup-links.png"));
        var limits = await PageAsync<GambleViewModel>(vm, "Gamble", new GambleTarget("Limits"), 1500);
        await Task.Delay(500);
        Check(log, limits.Limits.MoneyText.Contains("are in Money"), $"Gamble → Limits says where the results are: \"{limits.Limits.MoneyText}\"");
        Capture(window, Path.Combine(dir, "gamble-limits.png"));
    }

    // ===== Stocks → Money =====

    private static int _real146, _practice146, _sap146, _aapl146, _broker146;

    private static async Task StocksMoney146Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var stocks = Svc<StockService>();
        var links = Svc<LedgerLinks>();
        var ledger = Svc<Ledger>();
        var store = Svc<DataStore>();
        await stocks.LoadAsync();
        // Names are encrypted: they're compared in memory, never in SQL.
        var all = store.Run(db => db.MoneyAccounts.ToList());
        var bank = all.First(a => a.Name == "Bank card");
        var savings = all.First(a => a.Name == "Savings");
        var broker = await stocks.CreateMoneyAccountAsync("Trading 212");
        _broker146 = broker.Id;
        Check(log, broker.Type == MoneyAccountType.Investment && !broker.IsDefault, "a broker portfolio gets an Investments account in Money");
        var real = new StockPortfolio { Name = "Trading 212", MoneyAccountId = broker.Id, Color = "blue" };
        await stocks.SavePortfolioAsync(real);
        var practice = new StockPortfolio { Name = "Practice", IsPractice = true, Color = "green" };
        practice.StartingCash = 10000;
        await stocks.SavePortfolioAsync(practice);
        _real146 = real.Id;
        _practice146 = practice.Id;
        stocks.Settings.ActivePortfolioId = real.Id;
        await stocks.SaveSettingsAsync();

        // Two stocks with prices set by hand (no internet in this test): SAP in euros, Apple in dollars at 0.90 €.
        var sap = await stocks.AddStockAsync("SAP.DE", "SAP SE", "XETRA", "EQUITY");
        var aapl = await stocks.AddStockAsync("AAPL", "Apple Inc.", "NasdaqGS", "EQUITY");
        var vwce = await stocks.AddStockAsync("VWCE.DE", "Vanguard FTSE All-World UCITS ETF", "XETRA", "ETF");
        _sap146 = sap.Id;
        _aapl146 = aapl.Id;
        void Prices(Stock s, string currency, double price, double prev, double low, double high, double start)
        {
            s.Currency = currency;
            s.QuoteJson = new StockQuote { Price = price, PreviousClose = prev, Currency = currency, YearLow = low, YearHigh = high, DayLow = prev, DayHigh = price, Volume = 1234567,
                Time = DateTimeOffset.Now.ToUnixTimeSeconds(), Name = s.Name, Type = s.QuoteType }.Serialize();
            s.QuotedAt = DateTime.Now;
            var h = new StockHistory();
            for (int i = 260; i >= 1; i--)
            {
                var day = DateTime.Today.AddDays(-i);
                if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
                h.Days.Add(DateOnly.FromDateTime(day).DayNumber);
                h.Closes.Add(Math.Round(start + (prev - start) * (260 - i) / 259.0 + Math.Sin(i / 6.0) * (high - low) * 0.04, 2));
            }
            h.Dividends.Add(new StockEvent { Day = DateOnly.FromDateTime(DateTime.Today.AddDays(-40)).DayNumber, Value = price * 0.004 });
            s.HistoryJson = h.Serialize();
            s.HistoryAt = DateTime.Now;
        }
        Prices(sap, "EUR", 60, 58, 40, 70, 45);
        Prices(aapl, "USD", 200, 204, 160, 230, 170);
        Prices(vwce, "EUR", 171.2, 170.4, 140, 175, 150);
        foreach (var s in new[] { sap, aapl, vwce })
            await stocks.SaveFieldsAsync(s, nameof(Stock.Currency), nameof(Stock.QuoteJson), nameof(Stock.QuotedAt), nameof(Stock.HistoryJson), nameof(Stock.HistoryAt));
        var usd = stocks.Fx.Ensure("USD", "EUR");
        usd.Rate = 0.9m;
        usd.At = DateTime.Now;

        await stocks.AddTradesAsync(
        [
            new StockTrade { PortfolioId = real.Id, Kind = StockTradeKind.Deposit, Date = DateTime.Today.AddDays(-20).AddHours(9), Total = 1500, TransferAccountId = bank.Id },
            new StockTrade { PortfolioId = real.Id, Kind = StockTradeKind.Buy, StockId = sap.Id, Date = DateTime.Today.AddDays(-19).AddHours(10), Quantity = 10, Price = 50, Fee = 1, Total = 501, Note = "Europe's biggest software company; I use its tools at work." },
            new StockTrade { PortfolioId = real.Id, Kind = StockTradeKind.Buy, StockId = sap.Id, Date = DateTime.Today.AddDays(-10).AddHours(10), Quantity = 10, Price = 60, Fee = 1, Total = 601 },
            new StockTrade { PortfolioId = real.Id, Kind = StockTradeKind.Sell, StockId = sap.Id, Date = DateTime.Today.AddDays(-5).AddHours(10), Quantity = 5, Price = 70, Fee = 1, Total = 349, Note = "Took some off after a strong run." },
            new StockTrade { PortfolioId = real.Id, Kind = StockTradeKind.Dividend, StockId = sap.Id, Date = DateTime.Today.AddDays(-3).AddHours(10), Total = 10 },
            new StockTrade { PortfolioId = real.Id, Kind = StockTradeKind.Fee, Date = DateTime.Today.AddDays(-2).AddHours(10), Total = 3, Note = "inactivity" },
            new StockTrade { PortfolioId = real.Id, Kind = StockTradeKind.Withdrawal, Date = DateTime.Today.AddDays(-1).AddHours(10), Total = 100, TransferAccountId = bank.Id },
        ]);
        await stocks.AddTradesAsync(
        [
            new StockTrade { PortfolioId = practice.Id, Kind = StockTradeKind.Buy, StockId = vwce.Id, Date = DateTime.Today.AddDays(-30).AddHours(10), Quantity = 20, Price = 160, Total = 3200 },
            new StockTrade { PortfolioId = practice.Id, Kind = StockTradeKind.Buy, StockId = aapl.Id, Date = DateTime.Today.AddDays(-8).AddHours(16), Quantity = 2, Price = 200, Fx = 0.9m, Total = 360 },
        ]);
        await WaitLinks();
        List<MoneyEntry> Linked() => store.Run(db => db.MoneyEntries.IgnoreQueryFilters().Where(e => e.StockTradeId != null).ToList());
        var linked = Linked();
        Check(log, linked.Count == 5, $"five entries in Money: money in, the sale's gain, the dividend, the fee, money out — no buys, nothing from practice ({linked.Count})");
        Check(log, linked.Count(e => e.IsTransfer && e.AccountId == bank.Id && e.TransferAccountId == broker.Id && e.Amount == 1500) == 1
                   && linked.Count(e => e.IsTransfer && e.AccountId == broker.Id && e.TransferAccountId == bank.Id && e.Amount == 100) == 1,
            "money in and out are transfers between Bank card and Trading 212");
        var gain = linked.FirstOrDefault(e => e.Kind == EntryKind.Stocks && e.Note.StartsWith("Sold", StringComparison.Ordinal));
        Check(log, gain != null && gain.Amount == 73.5m && gain.Direction == EntryDirection.Income && gain.AccountId == broker.Id && gain.Note == "Sold 5 SAP.DE · gain",
            $"the sale: +73.50 in Trading 212, \"{gain?.Note}\"");
        var investments = store.Run(db => db.MoneyCategories.ToList()).First(c => c.Name == "Investments");
        Check(log, linked.Where(e => e.Kind == EntryKind.Stocks).All(e => e.CategoryId == investments.Id) && linked.Any(e => e.Note == "Dividend · SAP.DE" && e.Amount == 10)
                   && linked.Any(e => e.Note == "Broker fee · inactivity" && e.Amount == 3 && e.Direction == EntryDirection.Expense),
            "the dividend and the fee are there too, filed under Investments");
        var money = await ledger.LoadAsync();
        var balance = money.Balance(money.AccountById[broker.Id]);
        Check(log, balance == 1480.5m, $"Trading 212's balance in Money = its cash plus what the shares cost = 1,480.50 ({balance})");
        await stocks.UpdateValuationAsync();
        money = await ledger.LoadAsync();
        var p = money.Portfolios.FirstOrDefault(x => x.Id == real.Id);
        Check(log, p?.MarketValue == 900 && p.CostValue == 826.5m && money.Unrealized() == 73.5m, $"the shares are worth 900 (15 × 60), cost 826.50: net worth adds {money.Unrealized()}");
        var tile = MoneyViewModel.Tile(money.AccountById[broker.Id], balance, money);
        Check(log, tile.MarketText == "worth 1,554.00 € today", $"the account card: \"{tile.MarketText}\"");
        var assets = money.Assets();
        Check(log, money.NetWorth() == assets + 73.5m, "net worth = the accounts + the shares' gain today");

        // A deleted sale takes its gain out of Money; the portfolio moved to another account takes everything along.
        var sell = store.Run(db => db.StockTrades.First(t => t.Kind == StockTradeKind.Sell && t.PortfolioId == real.Id));
        var undo = await stocks.DeleteTradesAsync([sell]);
        await WaitLinks();
        Check(log, Linked().Count == 4 && Linked().All(e => !e.Note.StartsWith("Sold", StringComparison.Ordinal)), "deleting the sale in Stocks removes its gain from Money");
        await undo();
        await WaitLinks();
        Check(log, Linked().Count == 5, "undo brings it back");
        await links.SetPortfolioAccountAsync(real.Id, savings.Id);
        await WaitLinks();
        var moved = Linked();
        Check(log, moved.Where(e => !e.IsTransfer).All(e => e.AccountId == savings.Id) && moved.Count(e => e.IsTransfer && (e.AccountId == savings.Id || e.TransferAccountId == savings.Id)) == 2,
            "pointing the portfolio at Savings moves all its entries");
        await links.SetPortfolioAccountAsync(real.Id, broker.Id);
        await WaitLinks();

        // A private Stocks tab hides its entries in Money while private items are hidden.
        var privacy = Svc<PrivacyService>();
        privacy.SetTabPrivate("Stocks", true, quiet: true);
        await Task.Delay(300);
        int hidden = store.Run(db => db.MoneyEntries.Count(e => e.StockTradeId != null));
        int portfoliosHidden = (await ledger.LoadAsync()).Portfolios.Count;
        privacy.SetTabPrivate("Stocks", false, quiet: true);
        await Task.Delay(300);
        Check(log, hidden == 0 && portfoliosHidden == 0 && store.Run(db => db.MoneyEntries.Count(e => e.StockTradeId != null)) == 5,
            "with Stocks a private tab (and private items hidden), its entries and share values are out of Money");
    }

    // ===== the Stocks pages =====

    private static async Task StocksPages146Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var stocks = Svc<StockService>();
        var store = Svc<DataStore>();
        var dialogs = Svc<DialogService>();
        // A few headlines to show (normally fetched once an hour).
        await store.AddRangeAsync(new List<StockNewsItem>
        {
            new() { StockId = _sap146, FeedUrl = "test", Source = "Yahoo Finance", Guid = "n1", Title = "SAP raises its cloud outlook for the year", Link = "https://example.com/1", Summary = "The software maker expects cloud revenue to grow faster than planned.", PublishedAt = DateTime.Now.AddHours(-3) },
            new() { StockId = _aapl146, FeedUrl = "test", Source = "Yahoo Finance", Guid = "n2", Title = "Apple shares slip ahead of results", Link = "https://example.com/2", PublishedAt = DateTime.Now.AddHours(-7), IsRead = true },
            new() { StockId = null, FeedUrl = "test", Source = "MarketWatch", Guid = "n3", Title = "Stocks end the week higher as rate worries ease", Link = "https://example.com/3", Summary = "The S&P 500 gained 1.2% over the week.", PublishedAt = DateTime.Now.AddHours(-1) },
        });
        var page = await PageAsync<StocksViewModel>(vm, "Stocks", "Overview", 1500);
        await page.ReloadAsync();
        await Task.Delay(700);
        Check(log, page.Active?.Id == _real146 && page.PortfolioTiles.Count == 2 && page.ActiveValueText == "1,554 €",
            $"the side panel: two portfolios, Trading 212 shown, worth {page.ActiveValueText}");
        var tiles = page.Overview.Tiles;
        Check(log, tiles.Count == 4 && tiles[0].Value == "1,554.00 €" && tiles[1].Value == "+30.00 €" && tiles[2].Value == "+154.00 €",
            $"the overview: worth {tiles.ElementAtOrDefault(0)?.Value}, today {tiles.ElementAtOrDefault(1)?.Value}, made {tiles.ElementAtOrDefault(2)?.Value} on 1,400 put in");
        Check(log, page.Overview.Curve.Count >= 20 && page.Overview.Slices.Count == 2, $"a value line ({page.Overview.Curve.Count} days) and the mix: SAP and cash");
        Capture(window, Path.Combine(dir, "stocks-overview.png"));
        page.Show("Watchlist");
        await Task.Delay(700);
        Check(log, page.Watchlist.Rows.Count == 3 && page.Watchlist.Rows.First(r => r.Symbol == "SAP.DE") is { IsUp: true, ChangeText: "+3.45%" } sapRow && sapRow.OwnedText.StartsWith("15 shares"),
            $"the watchlist: three stocks, SAP +3.45% today, 15 shares owned ({string.Join(" · ", page.Watchlist.Rows.Select(r => r.Symbol + " " + r.ChangeText))})");
        Capture(window, Path.Combine(dir, "stocks-watchlist.png"));
        page.Show("Holdings");
        await Task.Delay(700);
        var h = page.Holdings.Rows.FirstOrDefault();
        Check(log, page.Holdings.Rows.Count == 1 && h != null && h.ValueText == "900.00 €" && h.GainText == "+73.50 € · +8.89%" && page.Holdings.Closed.Count == 0,
            $"holdings: SAP worth {h?.ValueText}, {h?.GainText}");
        Check(log, h?.IsOverLimit == true, "SAP is over the 10 % limit for one stock (it's most of the portfolio)");
        Capture(window, Path.Combine(dir, "stocks-holdings.png"));
        page.Show("Trades");
        await Task.Delay(700);
        var tradeRows = page.Trades.Months.SelectMany(m => m.Rows).ToList();
        Check(log, tradeRows.Count == 7 && tradeRows.Any(r => r.Title == "Sold 5 SAP.DE" && r.ResultText == "made 73.50 €" && r.InMoney) && tradeRows.Any(r => r.Title == "Bought 10 SAP.DE" && !r.InMoney),
            $"trades: seven, the sale made 73.50 and is in Money, buys aren't ({tradeRows.Count})");
        Check(log, page.Trades.Tiles.FirstOrDefault()?.Value == "+73.50 €", $"the sums: made on sales {page.Trades.Tiles.FirstOrDefault()?.Value}");
        Capture(window, Path.Combine(dir, "stocks-trades.png"));
        page.Show("News");
        await Task.Delay(700);
        Check(log, page.News.Rows.Count == 3 && page.News.Badge == "2", $"news: three headlines, two unread ({page.News.Badge})");
        page.News.ToggleSourcesCommand.Execute(null);
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "stocks-news.png"));
        page.Show("Plan");
        await Task.Delay(1500);
        Check(log, page.Plan.Rules.Count == StockSettings.StarterRules.Length && page.Plan.Portfolios.Count == 2 && page.Plan.Checks.Count > 0,
            $"plan: {page.Plan.Rules.Count} starting rules, two portfolios, {page.Plan.Checks.Count} checks from Money");
        Capture(window, Path.Combine(dir, "stocks-plan.png"));

        // A stock's own page.
        page.Show("Watchlist");
        page.OpenStock(page.Data!.StockById[_sap146]);
        await Task.Delay(1200);
        var d = page.Detail;
        Check(log, d != null && d.HasPosition && d.SharesText == "15 shares" && d.Points.Count > 150 && d.Markers.Count == 3 && d.HasNews && d.HasTrades,
            $"SAP's page: 15 shares, a year's line ({d?.Points.Count} points), three trades on it ({d?.Markers.Count}), news and trades");
        Capture(window, Path.Combine(dir, "stocks-detail.png"));

        // Buying through the dialog: the checklist must be ticked, a short cash balance adds money in.
        _ = page.BuyAsync(page.Data.StockById[_sap146]);
        var buy = await WaitDialog<TradeDialogViewModel>(dialogs);
        if (buy == null) { Check(log, false, "the buy dialog opened"); return; }
        buy.SharesText = "20";
        await Task.Delay(300);
        var bankId = store.Run(db => db.MoneyAccounts.ToList()).First(a => a.Name == "Bank card").Id;
        Check(log, buy.PriceText == "60" && buy.TotalText == "1200" && buy.NeedsTopUp && buy.ShowChecklist && buy.IsOverLimit && buy.TopUpAccountId == bankId
                   && buy.Accounts.All(a => a.Value != _broker146),
            $"20 SAP at the last price 60 = 1,200: more than the 654 cash (money in from Bank card, where it came from last time), over the limit, rules to tick ({buy.PriceText}, {buy.TotalText})");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "stocks-buy-dialog.png"));
        buy.SaveCommand.Execute(null);
        Check(log, buy.Error?.Contains("rules") == true, "saving with the rules unticked is refused");
        foreach (var r in buy.Rules) r.IsChecked = true;
        buy.TopUpAccountId = store.Run(db => db.MoneyAccounts.ToList()).First(a => a.Name == "Bank card").Id;
        buy.Note = "Testing the top-up";
        buy.SaveCommand.Execute(null);
        await Until(() => store.Run(db => db.StockTrades.Count(t => t.PortfolioId == _real146)) == 9);
        var added = store.Run(db => db.StockTrades.Where(t => t.PortfolioId == _real146).OrderByDescending(t => t.Id).Take(2).ToList());
        Check(log, added.Count == 2 && added.Any(t => t.Kind == StockTradeKind.Buy && t.Total == 1200 && t.Quantity == 20) && added.Any(t => t.Kind == StockTradeKind.Deposit && t.Total == 546),
            "saved: the buy, and 546 of money in from Bank card to cover it");
        await WaitLinks();
        Check(log, store.Run(db => db.MoneyEntries.Where(e => e.StockTradeId != null && e.Kind == EntryKind.Transfer).ToList()).Count(e => e.Amount == 546) == 1, "that money in is a transfer in Money too");

        // Selling: the shares held are filled in, and the dialog says what the sale would make.
        await Task.Delay(400);
        _ = page.SellAsync(page.Data!.StockById[_sap146]);
        var sell = await WaitDialog<TradeDialogViewModel>(dialogs);
        if (sell != null)
        {
            await Task.Delay(300);
            Check(log, sell.SharesText == "35" && sell.HeldText.StartsWith("35 SAP.DE", StringComparison.Ordinal), $"the sell dialog offers all 35 shares ({sell.SharesText}; {sell.HeldText})");
            sell.SharesText = "5";
            sell.PriceText = "70";
            await Task.Delay(200);
            Check(log, sell.TotalText == "350" && sell.ResultUp && sell.ResultText.StartsWith("Makes ", StringComparison.Ordinal), $"selling 5 at 70: {sell.TotalText} → \"{sell.ResultText}\"");
            Capture(window, Path.Combine(dir, "stocks-sell-dialog.png"));
            sell.CancelCommand.Execute(null);
            await Task.Delay(300);
        }
        else Check(log, false, "the sell dialog opened");
        // A stock's notes, alerts and date.
        _ = page.EditStock(page.Data!.StockById[_sap146]);
        var edit = await WaitDialog<StockEditDialogViewModel>(dialogs);
        if (edit != null)
        {
            edit.AlertAboveText = "65";
            edit.TargetText = "80";
            await Task.Delay(300);
            Capture(window, Path.Combine(dir, "stocks-edit-dialog.png"));
            edit.SaveCommand.Execute(null);
            await Until(() => store.Run(db => db.Stocks.Where(s => s.Id == _sap146).ToList()).FirstOrDefault()?.AlertAbove == 65);
        }
        else Check(log, false, "the stock's dialog opened");
        var saved = store.Run(db => db.Stocks.Where(s => s.Id == _sap146).ToList()).FirstOrDefault();
        Check(log, saved?.AlertAbove == 65 && saved.Target == 80 && saved.QuoteJson.Length > 0, "an alert above 65 and a target of 80 are saved (the prices stay)");

        // Practice: the same page, play money.
        page.CloseDetailCommand.Execute(null);
        await page.SelectPortfolioCommand.ExecuteAsync(page.PortfolioTiles.First(t => t.Portfolio.Id == _practice146));
        await Until(() => page.Active?.Id == _practice146);
        page.Show("Overview");
        await Task.Delay(900);
        Check(log, page.ActiveIsPractice && page.Overview.Tiles.FirstOrDefault()?.Value is { } v && v.Length > 0, $"the practice portfolio: worth {page.Overview.Tiles.FirstOrDefault()?.Value}");
        Capture(window, Path.Combine(dir, "stocks-practice.png"));

        // The dialogs: a new portfolio, finding a stock (offline: use the ticker as typed).
        _ = page.NewPortfolioAsync(practice: false);
        var pd = await WaitDialog<PortfolioDialogViewModel>(dialogs);
        Check(log, pd != null && pd.AccountChoice == -1 && pd.IsReal, "a new broker portfolio offers a new Money account by default");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "stocks-portfolio-dialog.png"));
        pd?.CancelCommand.Execute(null);
        await Task.Delay(300);
        _ = page.AddToWatchlistAsync();
        var sd = await WaitDialog<StockSearchDialogViewModel>(dialogs);
        Check(log, sd != null && sd.ShowExamples && sd.Examples.Count == 4 && sd.Examples.Any(e => e.Symbol == "VWCE.DE" && e.Have), "finding a stock: examples while the box is empty (VWCE.DE is already followed)");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "stocks-search-dialog.png"));
        if (sd != null)
        {
            sd.Query = "asml.as";
            await Task.Delay(500);
            Check(log, sd.CanUseTyped && sd.UseTypedText == "Use “ASML.AS” as it is", "offline, a ticker can be used as typed");
            sd.UseTypedCommand.Execute(null);
            await Until(() => store.Run(db => db.Stocks.Count()) == 4);
            Check(log, store.Run(db => db.Stocks.ToList()).Any(s => s.Symbol == "ASML.AS" && s.IsWatched), "ASML.AS is on the watchlist (its price comes when online)");
        }

        // The calendar, search and the dashboard widget.
        var sap = page.Data!.StockById[_sap146];
        sap.EventDate = DateTime.Today.AddDays(3);
        sap.EventLabel = "Results";
        await stocks.SaveStockAsync(sap);
        var dated = store.Run(db => CalendarFeed.Collect(db, DateTime.Today, DateTime.Today.AddDays(7), new HashSet<string> { "stockdates", "trades" }, "EUR"));
        Check(log, dated.Any(x => x.Layer == "stockdates" && x.Title == "SAP.DE: Results") && dated.Any(x => x.Layer == "trades" && x.Title.StartsWith("Bought 20", StringComparison.Ordinal)),
            "the calendar: SAP's results day, and today's buy on the trades layer");
        var index = await Svc<SearchService>().BuildIndexAsync();
        var found = SearchService.Filter(index, "software");
        Check(log, found.Any(r => r.Page == "Stocks" && r.Kind == "Trade"), "search finds a trade by its reason (\"software\")");
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", null, 1200);
        var widget = dash.HiddenWidgets.OfType<StocksWidget>().FirstOrDefault();
        if (widget != null) dash.ShowWidgetCommand.Execute(widget);
        await dash.RefreshAsync();
        await Task.Delay(800);
        var w = dash.Widgets.OfType<StocksWidget>().FirstOrDefault();
        Check(log, w != null && w.HasPortfolio && w.Items.Count == 3, $"the dashboard's Stocks widget: {w?.PortfolioName} {w?.ValueText}, three movers");
        Capture(window, Path.Combine(dir, "dashboard-stocks.png"));
        var accounts = await PageAsync<MoneyViewModel>(vm, "Money", new MoneyTarget("Accounts"), 1500);
        await accounts.ReloadAsync();
        await Task.Delay(500);
        Check(log, accounts.Accounts.HasStocks, $"Money → Accounts shows the shares at today's prices ({accounts.Accounts.StocksText})");
        Capture(window, Path.Combine(dir, "money-accounts.png"));
    }

    // ===== the real sources (internet) =====

    private static async Task V146OnlineAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        Svc<SettingsService>().Current.OnlineFeatures = true;
        var market = Svc<MarketData>();
        try
        {
            var found = await market.SearchAsync("apple");
            Check(log, found.Any(f => f.Symbol == "AAPL"), $"search \"apple\": {string.Join(", ", found.Take(4).Select(f => f.Symbol))}");
            var quotes = await market.QuotesAsync(["AAPL", "VWCE.DE", "NOPE-NOT-REAL", "USDEUR=X"]);
            Check(log, quotes.TryGetValue("AAPL", out var a) && a.Price > 0 && a.PreviousClose > 0 && a.Currency == "USD" && quotes.ContainsKey("VWCE.DE") && !quotes.ContainsKey("NOPE-NOT-REAL"),
                $"quotes in one request: AAPL {a?.Price} (prev {a?.PreviousClose}), VWCE.DE {quotes.GetValueOrDefault("VWCE.DE")?.Price}, the made-up one left out");
            Check(log, MarketData.FxFrom(quotes, "USD", "EUR") is { } r && r > 0.5m && r < 1.5m, $"USD → EUR now: {MarketData.FxFrom(quotes, "USD", "EUR")}");
            var (q, h) = await market.ChartAsync("AAPL", "1y", "1d", events: true);
            Check(log, q != null && h != null && h.Days.Count > 200 && h.Dividends.Count >= 2, $"a year of AAPL: {h?.Days.Count} days, {h?.Dividends.Count} dividends");
            var series = await market.SeriesAsync("AAPL", "5d", "30m");
            Check(log, series.Count > 20, $"five days in 30 minutes: {series.Count} points");
            var past = await market.FxOnAsync("USD", "EUR", DateTime.Today.AddDays(-30));
            Check(log, past is > 0.5m and < 1.5m, $"USD → EUR a month ago: {past}");
            var news = await market.FeedAsync(MarketData.NewsUrl("AAPL"));
            Check(log, news != null && news.Items.Count > 3, $"Yahoo's AAPL headlines: {news?.Items.Count}");
            var stocks = Svc<StockService>();
            var sap = await stocks.AddStockAsync("SAP.DE");
            Check(log, sap.Price is > 0 && sap.Currency == "EUR" && sap.Name.Contains("SAP") && !sap.History.IsEmpty, $"adding SAP.DE online: {sap.Price} {sap.Currency}, \"{sap.Name}\"");
            var ok = await stocks.RefreshAsync(force: true);
            Check(log, ok, $"a full price update: {stocks.StatusText()}");
            int added = await stocks.RefreshNewsAsync(force: true);
            Check(log, added > 0, $"headlines fetched: {added}");
        }
        catch (Exception ex) { Check(log, false, "threw: " + ex); }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v146-online.txt"), log.ToString());
    }
}
#endif
