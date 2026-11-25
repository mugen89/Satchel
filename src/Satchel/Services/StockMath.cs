using Satchel.Models;

namespace Satchel.Services;

/// <summary>A stock held in one portfolio, after its trades are replayed. Amounts are in the app's currency unless "native".</summary>
public sealed class Position
{
    public Position(Stock stock) => Stock = stock;

    public Stock Stock { get; }
    public decimal Shares { get; set; }
    /// <summary>What the shares still held cost, fees included (average cost: a sale takes its share of the cost out).</summary>
    public decimal Cost { get; set; }
    /// <summary>The same in the stock's own currency, without fees: for the average price you paid.</summary>
    public decimal CostNative { get; set; }
    /// <summary>Gains and losses on sales so far.</summary>
    public decimal Realized { get; set; }
    public decimal Dividends { get; set; }
    /// <summary>Commissions paid on its buys and sales.</summary>
    public decimal Fees { get; set; }
    /// <summary>When the shares held now started (the first buy after it was last sold out).</summary>
    public DateTime? Since { get; set; }
    public DateTime? LastTrade { get; set; }
    public int TradeCount { get; set; }

    public bool IsOpen => Shares > 0.0000005m;
    public decimal AverageCost => IsOpen ? Cost / Shares : 0;
    public decimal AveragePrice => IsOpen ? CostNative / Shares : 0;
}

/// <summary>A portfolio after replaying its trades: what it holds, its cash, and what came in, went out and was made.</summary>
public sealed class PortfolioState
{
    public PortfolioState(StockPortfolio portfolio) => Portfolio = portfolio;

    public StockPortfolio Portfolio { get; }
    /// <summary>Every stock ever traded in it (sold-out ones too), by stock id.</summary>
    public Dictionary<int, Position> Positions { get; } = [];
    public decimal Cash { get; set; }
    /// <summary>Money put in, less money taken out (practice: the play money): what "your money" is measured against.</summary>
    public decimal Invested { get; set; }
    public decimal MoneyIn { get; set; }
    public decimal MoneyOut { get; set; }
    /// <summary>Buys paid for with more than the cash recorded: treated as money that came from outside.</summary>
    public decimal Shortfall { get; set; }
    public decimal Realized { get; set; }
    public decimal Dividends { get; set; }
    public decimal Interest { get; set; }
    /// <summary>Fees on their own (account fees) plus every trade's commission.</summary>
    public decimal Fees { get; set; }
    /// <summary>A sale's gain or loss, by trade id.</summary>
    public Dictionary<int, decimal> RealizedByTrade { get; } = [];
    public DateTime? FirstTrade { get; set; }

    public IEnumerable<Position> Open => Positions.Values.Where(p => p.IsOpen);
    public IEnumerable<Position> Closed => Positions.Values.Where(p => !p.IsOpen && p.TradeCount > 0);
    /// <summary>What the shares held cost (their book value).</summary>
    public decimal Cost => Open.Sum(p => p.Cost);
    public decimal SharesOf(int stockId) => Positions.TryGetValue(stockId, out var p) ? p.Shares : 0;
}

/// <summary>Prices and exchange rates for valuing positions (the last quotes, the daily history, cached exchange rates).</summary>
public interface IPriceBook
{
    /// <summary>The app's currency.</summary>
    string Currency { get; }
    /// <summary>The last price, in the stock's currency.</summary>
    decimal? Price(Stock stock);
    decimal? PreviousClose(Stock stock);
    /// <summary>The close on a day (or the one before).</summary>
    decimal? Close(Stock stock, DateTime day);
    /// <summary>One unit of a currency in the app's currency, now (1 for the app's own).</summary>
    decimal? Fx(string currency);
    decimal? FxOn(string currency, DateTime day);
}

/// <summary>A day on the portfolio chart: what it was worth and the money put in so far.</summary>
public sealed record ValuePoint(DateTime Date, decimal Value, decimal Invested);

/// <summary>
/// The arithmetic of a portfolio, kept out of the pages so it can be tested: trades are replayed in order with the average
/// cost method (a sale takes out its share of the cost; what's left keeps the same average), splits change the number of
/// shares but not the cost, and a buy paid with more cash than was recorded counts the difference as money from outside.
/// </summary>
public static class StockMath
{
    /// <summary>Replays trades one at a time (for a whole state, or day by day for a chart).</summary>
    public sealed class Replayer
    {
        private readonly IReadOnlyDictionary<int, Stock> _stocks;

        public Replayer(StockPortfolio portfolio, IReadOnlyDictionary<int, Stock> stocks)
        {
            _stocks = stocks;
            State = new PortfolioState(portfolio);
            if (portfolio.IsPractice)
            {
                State.Cash = portfolio.StartingCash;
                State.Invested = portfolio.StartingCash;
            }
        }

        public PortfolioState State { get; }

        private Position? PositionOf(StockTrade t)
        {
            if (t.StockId is not int id) return null;
            if (State.Positions.TryGetValue(id, out var p)) return p;
            if (!_stocks.TryGetValue(id, out var stock)) return null;
            p = new Position(stock);
            State.Positions[id] = p;
            return p;
        }

        public void Apply(StockTrade t)
        {
            var s = State;
            s.FirstTrade ??= t.Date;
            var total = t.Total;
            var pos = t.HasStock ? PositionOf(t) : null;
            if (pos != null) { pos.TradeCount++; pos.LastTrade = t.Date; }
            switch (t.Kind)
            {
                case StockTradeKind.Buy:
                    if (pos == null) { Spend(total); break; }
                    if (!pos.IsOpen) { pos.Shares = 0; pos.Cost = 0; pos.CostNative = 0; pos.Since = t.Date; }
                    pos.Shares += t.Quantity;
                    pos.Cost += total;
                    pos.CostNative += t.Quantity * t.Price;
                    pos.Fees += t.Fee;
                    s.Fees += t.Fee;
                    Spend(total);
                    break;
                case StockTradeKind.Sell:
                {
                    if (pos == null) { s.Cash += total; break; }
                    var held = pos.Shares;
                    var sold = Math.Min(t.Quantity, Math.Max(0, held));
                    decimal costOut = 0, nativeOut = 0;
                    if (held > 0 && sold > 0)
                    {
                        costOut = sold >= held ? pos.Cost : Math.Round(pos.Cost * sold / held, 6);
                        nativeOut = sold >= held ? pos.CostNative : pos.CostNative * sold / held;
                    }
                    var realized = total - costOut;
                    pos.Shares = Math.Max(0, held - t.Quantity);
                    pos.Cost -= costOut;
                    pos.CostNative -= nativeOut;
                    if (!pos.IsOpen) { pos.Shares = 0; pos.Cost = 0; pos.CostNative = 0; }
                    pos.Realized += realized;
                    pos.Fees += t.Fee;
                    s.Fees += t.Fee;
                    s.Realized += realized;
                    s.RealizedByTrade[t.Id] = realized;
                    s.Cash += total;
                    break;
                }
                case StockTradeKind.Dividend:
                    if (pos != null) pos.Dividends += total;
                    s.Dividends += total;
                    s.Cash += total;
                    break;
                case StockTradeKind.Interest:
                    s.Interest += total;
                    s.Cash += total;
                    break;
                case StockTradeKind.Fee:
                    s.Fees += total;
                    Spend(total);
                    break;
                case StockTradeKind.Deposit:
                    s.MoneyIn += total;
                    s.Invested += total;
                    s.Cash += total;
                    break;
                case StockTradeKind.Withdrawal:
                    s.MoneyOut += total;
                    s.Invested -= total;
                    s.Cash -= total;
                    break;
                case StockTradeKind.Split:
                    if (pos is { IsOpen: true } && t.Quantity > 0) pos.Shares = Math.Round(pos.Shares * t.Quantity, 6);
                    break;
            }
        }

        /// <summary>Money leaving the cash; anything beyond the cash recorded is counted as having come from outside.</summary>
        private void Spend(decimal amount)
        {
            State.Cash -= amount;
            if (State.Cash < 0)
            {
                State.Shortfall += -State.Cash;
                State.Invested += -State.Cash;
                State.Cash = 0;
            }
        }
    }

    public static IEnumerable<StockTrade> InOrder(IEnumerable<StockTrade> trades) => trades.OrderBy(t => t.Date).ThenBy(t => t.Id);

    /// <summary>The whole portfolio after its trades (up to and including <paramref name="until"/>, when given).</summary>
    public static PortfolioState Replay(StockPortfolio portfolio, IEnumerable<StockTrade> trades, IReadOnlyDictionary<int, Stock> stocks, DateTime? until = null)
    {
        var r = new Replayer(portfolio, stocks);
        foreach (var t in InOrder(trades))
        {
            if (until is { } u && t.Date > u) break;
            r.Apply(t);
        }
        return r.State;
    }

    /// <summary>A position's value now in the app's currency (null without a price or an exchange rate).</summary>
    public static decimal? ValueOf(Position p, IPriceBook book) =>
        p.IsOpen && book.Price(p.Stock) is { } price && book.Fx(p.Stock.Currency) is { } fx ? Math.Round(p.Shares * price * fx, 2) : null;

    /// <summary>What the shares are worth now (a position without a price counts at what it cost), and whether every price was known.</summary>
    public static (decimal Value, bool Complete) HoldingsValue(PortfolioState s, IPriceBook book)
    {
        decimal v = 0;
        bool complete = true;
        foreach (var p in s.Open)
        {
            if (ValueOf(p, book) is { } value) v += value;
            else { v += p.Cost; complete = false; }
        }
        return (v, complete);
    }

    /// <summary>How much the shares held moved since the previous close (the app's currency).</summary>
    public static decimal DayChange(PortfolioState s, IPriceBook book)
    {
        decimal change = 0;
        foreach (var p in s.Open)
            if (book.Price(p.Stock) is { } price && book.PreviousClose(p.Stock) is { } prev && prev > 0 && book.Fx(p.Stock.Currency) is { } fx)
                change += p.Shares * (price - prev) * fx;
        return Math.Round(change, 2);
    }

    /// <summary>
    /// The portfolio's value each day from <paramref name="from"/> (or its first trade, if later) to today, with the money put
    /// in so far — the gap between the two lines is what it made. Closes and exchange rates come from the daily history;
    /// today uses the last prices.
    /// </summary>
    public static List<ValuePoint> Curve(StockPortfolio portfolio, IEnumerable<StockTrade> trades, IReadOnlyDictionary<int, Stock> stocks, IPriceBook book, DateTime from)
    {
        var ordered = InOrder(trades).ToList();
        var points = new List<ValuePoint>();
        if (ordered.Count == 0 && !portfolio.IsPractice) return points;
        var today = DateTime.Today;
        var start = from.Date;
        if (ordered.Count > 0 && ordered[0].Date.Date > start) start = ordered[0].Date.Date;
        if (start > today) start = today;
        var r = new Replayer(portfolio, stocks);
        int next = 0;
        while (next < ordered.Count && ordered[next].Date.Date < start) r.Apply(ordered[next++]);
        // Long ranges are drawn a week at a time (the last day is always there).
        int step = (today - start).TotalDays > 400 ? 7 : 1;
        for (var day = start; day <= today; day = day.AddDays(1))
        {
            while (next < ordered.Count && ordered[next].Date.Date <= day) r.Apply(ordered[next++]);
            bool last = day == today;
            if (!last && ((today - day).Days % step != 0)) continue;
            decimal value = r.State.Cash;
            foreach (var p in r.State.Open)
            {
                decimal? price = last ? book.Price(p.Stock) ?? book.Close(p.Stock, day) : book.Close(p.Stock, day);
                decimal? fx = last ? book.Fx(p.Stock.Currency) : book.FxOn(p.Stock.Currency, day) ?? book.Fx(p.Stock.Currency);
                value += price is { } pr && fx is { } f ? p.Shares * pr * f : p.Cost;
            }
            points.Add(new ValuePoint(day, Math.Round(value, 2), Math.Round(r.State.Invested, 2)));
        }
        return points;
    }

    /// <summary>The total of a buy or a sale in the app's currency: shares × price × rate, plus the fee on a buy, less it on a sale.</summary>
    public static decimal TradeTotal(StockTradeKind kind, decimal shares, decimal price, decimal fx, decimal fee)
    {
        var gross = Math.Round(shares * price * fx, 2);
        return kind == StockTradeKind.Sell ? Math.Max(0, gross - fee) : gross + fee;
    }
}
