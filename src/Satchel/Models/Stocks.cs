using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

// Stocks (1.4.6): portfolios (a broker account with real money, or practice money), the stocks you follow or own with their
// last prices, every trade, and news. Names, amounts and symbols are encrypted like everything else, so the sums are worked
// out in memory (Services/StockMath.cs).

public enum StockTradeKind
{
    Buy = 0,
    Sell = 1,
    /// <summary>A dividend paid into the account (after any tax withheld).</summary>
    Dividend = 2,
    /// <summary>Money put into the broker account.</summary>
    Deposit = 3,
    /// <summary>Money taken out of the broker account.</summary>
    Withdrawal = 4,
    /// <summary>A fee on its own (an account fee, an inactivity fee) — a trade's commission goes on the trade.</summary>
    Fee = 5,
    /// <summary>Interest the broker paid on the cash.</summary>
    Interest = 6,
    /// <summary>A stock split: each share became <see cref="StockTrade.Quantity"/> shares (0.1 for a 1-for-10 reverse split).</summary>
    Split = 7
}

/// <summary>
/// A broker account — real money, whose results go to a Money account — or a practice portfolio with play money, to learn
/// with real prices before risking anything.
/// </summary>
public partial class StockPortfolio : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty] private bool _isPractice;
    /// <summary>The Money account a real portfolio's results, deposits and withdrawals go to (null = left out of Money).</summary>
    [ObservableProperty] private int? _moneyAccountId;
    /// <summary>Practice: the play money it starts with, in the app's currency.</summary>
    [ObservableProperty][property: Encrypted] private string _startingCashText = "";
    [ObservableProperty][property: Encrypted] private string _note = "";
    [ObservableProperty] private string _color = "teal";
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private bool _isArchived;
    /// <summary>What its shares were worth at the last prices and what they cost (app currency): Money's net worth adds the difference.</summary>
    [ObservableProperty][property: Encrypted] private string _marketValueText = "";
    [ObservableProperty][property: Encrypted] private string _costValueText = "";
    [ObservableProperty] private DateTime? _valuedAt;

    [NotMapped] public decimal StartingCash { get => Amounts.Read(StartingCashText); set => StartingCashText = Amounts.Write(value); }
    [NotMapped] public decimal? MarketValue { get => Amounts.ReadOptional(MarketValueText); set => MarketValueText = Amounts.Write(value); }
    [NotMapped] public decimal? CostValue { get => Amounts.ReadOptional(CostValueText); set => CostValueText = Amounts.Write(value); }
    /// <summary>Real money that shows up in Money.</summary>
    [NotMapped] public bool IsLinked => !IsPractice && MoneyAccountId != null;
    /// <summary>Gains (or losses) on the shares still held, at the last prices.</summary>
    [NotMapped] public decimal Unrealized => MarketValue is { } v && CostValue is { } c ? v - c : 0;
    [NotMapped] public string Glyph => IsPractice ? Glyphs.Education : Glyphs.Work;
    [NotMapped] public string DisplayName => Name.Length > 0 ? Name : IsPractice ? "Practice" : "Portfolio";
}

/// <summary>A stock, fund or anything else with a ticker: on the watchlist, owned, or both. Keeps its last prices for offline use.</summary>
public partial class Stock : Entity
{
    /// <summary>The ticker as Yahoo Finance writes it: "AAPL", "VWCE.DE", "ASML.AS", "BTC-USD".</summary>
    [ObservableProperty][property: Encrypted] private string _symbol = "";
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty][property: Encrypted] private string _exchange = "";
    /// <summary>The currency its price is in ("USD", "EUR"; pence are turned into pounds).</summary>
    [ObservableProperty] private string _currency = "USD";
    /// <summary>"EQUITY", "ETF", "MUTUALFUND", "INDEX", "CRYPTOCURRENCY", "CURRENCY", "FUTURE".</summary>
    [ObservableProperty] private string _quoteType = "EQUITY";
    /// <summary>On the watchlist (a stock you own is in Holdings either way).</summary>
    [ObservableProperty] private bool _isWatched = true;
    [ObservableProperty] private double _sortOrder;
    /// <summary>Your notes: why you follow it, what you expect, what would change your mind.</summary>
    [ObservableProperty][property: Encrypted] private string _note = "";
    [ObservableProperty][property: Encrypted] private string _tags = "";
    [ObservableProperty] private string _color = "blue";
    /// <summary>The last quote (<see cref="StockQuote"/> as JSON).</summary>
    [ObservableProperty][property: Encrypted] private string _quoteJson = "";
    [ObservableProperty] private DateTime? _quotedAt;
    /// <summary>A year of daily closes, dividends and splits (<see cref="StockHistory"/> as JSON).</summary>
    [ObservableProperty][property: Encrypted] private string _historyJson = "";
    [ObservableProperty] private DateTime? _historyAt;
    /// <summary>Why the last update failed ("" = it worked).</summary>
    [ObservableProperty] private string _quoteError = "";
    /// <summary>Tell me once when the price goes above / below this (in the stock's currency). Empty = no alert.</summary>
    [ObservableProperty][property: Encrypted] private string _alertAboveText = "";
    [ObservableProperty][property: Encrypted] private string _alertBelowText = "";
    /// <summary>Your own price target (a dashed line on the chart).</summary>
    [ObservableProperty][property: Encrypted] private string _targetText = "";
    /// <summary>A date to keep an eye on (results day, a meeting) — it's on the calendar.</summary>
    [ObservableProperty] private DateTime? _eventDate;
    [ObservableProperty][property: Encrypted] private string _eventLabel = "";
    /// <summary>No headlines for this one in News.</summary>
    [ObservableProperty] private bool _newsOff;

    private StockQuote? _quote;
    private StockHistory? _history;

    [NotMapped] public StockQuote? Quote => _quote ??= StockQuote.Parse(QuoteJson);
    [NotMapped] public StockHistory History => _history ??= StockHistory.Parse(HistoryJson);
    partial void OnQuoteJsonChanged(string value) => _quote = null;
    partial void OnHistoryJsonChanged(string value) => _history = null;

    [NotMapped] public decimal? AlertAbove { get => Amounts.ReadOptional(AlertAboveText); set => AlertAboveText = Amounts.Write(value); }
    [NotMapped] public decimal? AlertBelow { get => Amounts.ReadOptional(AlertBelowText); set => AlertBelowText = Amounts.Write(value); }
    [NotMapped] public decimal? Target { get => Amounts.ReadOptional(TargetText); set => TargetText = Amounts.Write(value); }

    /// <summary>The last price (null before the first update).</summary>
    [NotMapped] public decimal? Price => Quote is { Price: > 0 } q ? (decimal)q.Price : null;
    [NotMapped] public string DisplayName => Name.Length > 0 ? Name : Symbol;
    [NotMapped] public bool IsFund => QuoteType is "ETF" or "MUTUALFUND";
    [NotMapped] public string TypeText => QuoteType switch
    {
        "ETF" => "ETF",
        "MUTUALFUND" => "Fund",
        "INDEX" => "Index",
        "CRYPTOCURRENCY" => "Crypto",
        "CURRENCY" => "Currency",
        "FUTURE" => "Future",
        _ => "Stock"
    };
}

/// <summary>One thing that happened in a portfolio: a buy, a sale, a dividend, money in or out, a fee, a split.</summary>
public partial class StockTrade : Entity
{
    [ObservableProperty] private int _portfolioId;
    /// <summary>The stock (none for money in or out, fees and interest).</summary>
    [ObservableProperty] private int? _stockId;
    [ObservableProperty] private StockTradeKind _kind;
    [ObservableProperty] private DateTime _date = DateTime.Now;
    /// <summary>Shares (fractions allowed); for a split, the new shares for each old one.</summary>
    [ObservableProperty][property: Encrypted] private string _quantityText = "";
    /// <summary>The price of one share, in the stock's currency.</summary>
    [ObservableProperty][property: Encrypted] private string _priceText = "";
    /// <summary>The broker's commission on this trade, in the app's currency (it's inside <see cref="Total"/>).</summary>
    [ObservableProperty][property: Encrypted] private string _feeText = "";
    /// <summary>What one unit of the stock's currency was worth in the app's currency (1 when they're the same).</summary>
    [ObservableProperty][property: Encrypted] private string _fxText = "";
    /// <summary>
    /// What it moved in the account, in the app's currency: a buy's whole cost (fee included), a sale's proceeds after the fee,
    /// the dividend or interest received, the money put in or taken out, the fee.
    /// </summary>
    [ObservableProperty][property: Encrypted] private string _totalText = "0";
    /// <summary>Money in from / out to this Money account (a transfer); null = from or to outside Satchel.</summary>
    [ObservableProperty] private int? _transferAccountId;
    /// <summary>Why — the reason for buying, what you learned from selling. The best habit there is.</summary>
    [ObservableProperty][property: Encrypted] private string _note = "";
    [ObservableProperty][property: Encrypted] private string _tags = "";

    [NotMapped] public decimal Quantity { get => Amounts.Read(QuantityText); set => QuantityText = Amounts.Write(value); }
    [NotMapped] public decimal Price { get => Amounts.Read(PriceText); set => PriceText = Amounts.Write(value); }
    [NotMapped] public decimal Fee { get => Amounts.Read(FeeText); set => FeeText = Amounts.Write(value); }
    [NotMapped] public decimal Fx { get => Amounts.ReadOptional(FxText) is > 0 and { } fx ? fx : 1m; set => FxText = Amounts.Write(value); }
    [NotMapped] public decimal Total { get => Amounts.Read(TotalText); set => TotalText = Amounts.Write(Math.Abs(value)); }
    [NotMapped] public bool HasStock => Kind is StockTradeKind.Buy or StockTradeKind.Sell or StockTradeKind.Dividend or StockTradeKind.Split;

    public static string KindName(StockTradeKind kind) => kind switch
    {
        StockTradeKind.Buy => "Buy",
        StockTradeKind.Sell => "Sell",
        StockTradeKind.Dividend => "Dividend",
        StockTradeKind.Deposit => "Money in",
        StockTradeKind.Withdrawal => "Money out",
        StockTradeKind.Fee => "Fee",
        StockTradeKind.Interest => "Interest",
        _ => "Split"
    };

    public static string KindGlyph(StockTradeKind kind) => kind switch
    {
        StockTradeKind.Buy => Glyphs.Add,
        StockTradeKind.Sell => Glyphs.Remove,
        StockTradeKind.Dividend => Glyphs.Cash,
        StockTradeKind.Deposit => Glyphs.Import,
        StockTradeKind.Withdrawal => Glyphs.Export,
        StockTradeKind.Fee => Glyphs.Calculator,
        StockTradeKind.Interest => Glyphs.Bank,
        _ => Glyphs.Copy
    };

    public static string KindColor(StockTradeKind kind) => kind switch
    {
        StockTradeKind.Buy => "blue",
        StockTradeKind.Sell => "orange",
        StockTradeKind.Dividend or StockTradeKind.Interest => "green",
        StockTradeKind.Deposit => "teal",
        StockTradeKind.Withdrawal => "amber",
        StockTradeKind.Fee => "red",
        _ => "slate"
    };
}

/// <summary>A headline from a stock's news feed or a market news feed.</summary>
public partial class StockNewsItem : Entity
{
    /// <summary>The stock it's about (null = market news).</summary>
    [ObservableProperty] private int? _stockId;
    /// <summary>The feed it came from (a stock's own feed, or one of the market feeds).</summary>
    [ObservableProperty][property: Encrypted] private string _feedUrl = "";
    /// <summary>Who wrote it ("Reuters", "MarketWatch").</summary>
    [ObservableProperty][property: Encrypted] private string _source = "";
    [ObservableProperty][property: Encrypted] private string _guid = "";
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _link = "";
    [ObservableProperty][property: Encrypted] private string _summary = "";
    [ObservableProperty] private DateTime _publishedAt = DateTime.Now;
    [ObservableProperty] private bool _isRead;
    [ObservableProperty] private bool _isStarred;
}

/// <summary>A stock's last quote, as Yahoo Finance gave it (kept as JSON on the stock).</summary>
public sealed class StockQuote
{
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public double Price { get; set; }
    /// <summary>The previous trading day's close (what "today" is measured against).</summary>
    public double PreviousClose { get; set; }
    public double? DayHigh { get; set; }
    public double? DayLow { get; set; }
    public double? YearHigh { get; set; }
    public double? YearLow { get; set; }
    public long? Volume { get; set; }
    /// <summary>When the price was set (Unix seconds).</summary>
    public long Time { get; set; }
    public string Currency { get; set; } = "";
    public string Exchange { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    /// <summary>Today's regular session (Unix seconds), to tell whether the market is open.</summary>
    public long? OpensAt { get; set; }
    public long? ClosesAt { get; set; }

    public double Change => PreviousClose > 0 ? Price - PreviousClose : 0;
    public double ChangeShare => PreviousClose > 0 ? Price / PreviousClose - 1 : 0;
    public DateTime At => Time > 0 ? DateTimeOffset.FromUnixTimeSeconds(Time).LocalDateTime : DateTime.MinValue;
    public bool IsMarketOpen(DateTimeOffset now) => OpensAt is { } o && ClosesAt is { } c && now.ToUnixTimeSeconds() >= o && now.ToUnixTimeSeconds() < c;

    /// <summary>Where the price sits in the year's range (0 = the low, 1 = the high), or null.</summary>
    public double? InYearRange => YearHigh is { } hi && YearLow is { } lo && hi > lo ? Math.Clamp((Price - lo) / (hi - lo), 0, 1) : null;

    public static StockQuote? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<StockQuote>(json, Json); }
        catch (JsonException) { return null; }
    }

    public string Serialize() => JsonSerializer.Serialize(this, Json);
}

/// <summary>A dividend or a split on a day (from the price history).</summary>
public sealed class StockEvent
{
    /// <summary>The day (<see cref="DateOnly.DayNumber"/>).</summary>
    public int Day { get; set; }
    /// <summary>A dividend's amount per share; a split's new shares per old one.</summary>
    public double Value { get; set; }
    public DateTime Date => DateOnly.FromDayNumber(Day).ToDateTime(TimeOnly.MinValue);
}

/// <summary>Daily closes (oldest first), with the dividends and splits in that time. Kept as JSON on the stock.</summary>
public sealed class StockHistory
{
    /// <summary>Trading days as <see cref="DateOnly.DayNumber"/>, oldest first.</summary>
    public List<int> Days { get; set; } = [];
    public List<double> Closes { get; set; } = [];
    public List<StockEvent> Dividends { get; set; } = [];
    public List<StockEvent> Splits { get; set; } = [];

    public bool IsEmpty => Days.Count == 0;

    /// <summary>The close on a day, or the last one before it (null before the history starts).</summary>
    public double? CloseOn(DateTime day)
    {
        if (Days.Count == 0) return null;
        int key = DateOnly.FromDateTime(day).DayNumber;
        int i = Days.BinarySearch(key);
        if (i < 0) i = ~i - 1;
        return i >= 0 && i < Closes.Count ? Closes[i] : null;
    }

    /// <summary>The closes from a day on (for a chart or a sparkline).</summary>
    public IEnumerable<(DateTime Date, double Close)> Since(DateTime from)
    {
        int key = DateOnly.FromDateTime(from).DayNumber;
        for (int i = 0; i < Days.Count && i < Closes.Count; i++)
            if (Days[i] >= key) yield return (DateOnly.FromDayNumber(Days[i]).ToDateTime(TimeOnly.MinValue), Closes[i]);
    }

    public static StockHistory Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new StockHistory();
        try { return JsonSerializer.Deserialize<StockHistory>(json) ?? new StockHistory(); }
        catch (JsonException) { return new StockHistory(); }
    }

    public string Serialize() => JsonSerializer.Serialize(this);
}

/// <summary>Showing prices, shares and changes.</summary>
public static class StockFormat
{
    /// <summary>"354.88 $" / "$354.88", with more decimals for prices under 1.</summary>
    public static string Price(decimal price, string currency)
    {
        var symbol = Amounts.Symbol(currency);
        var a = Math.Abs(price);
        var number = a.ToString(a < 1 ? "#,0.00##" : a < 10000 ? "#,0.00" : "#,0", CultureInfo.CurrentCulture);
        var sign = price < 0 ? "−" : "";
        return currency.ToUpperInvariant() is "USD" or "GBP" or "JPY" ? $"{sign}{symbol}{number}" : $"{sign}{number} {symbol}";
    }

    public static string Price(double price, string currency) => Price((decimal)Math.Round(price, 6), currency);

    /// <summary>"12", "0.5", "1.2345" — shares without trailing zeros.</summary>
    public static string Shares(decimal shares) => shares.ToString(shares == Math.Round(shares) ? "#,0" : "#,0.######", CultureInfo.CurrentCulture);

    /// <summary>"+1.23%" / "−0.4%" (a share like 0.0123).</summary>
    public static string Pct(double share, bool sign = true)
    {
        var v = share * 100;
        var text = Math.Abs(v).ToString(Math.Abs(v) < 10 ? "0.00" : Math.Abs(v) < 100 ? "0.0" : "#,0", CultureInfo.CurrentCulture) + "%";
        if (!sign) return (v < 0 ? "−" : "") + text;
        return (v > 0.0049 ? "+" : v < -0.0049 ? "−" : "") + text;
    }

    public static string Pct(decimal share, bool sign = true) => Pct((double)share, sign);

    /// <summary>"1:4" style text for a split ratio (4 → "4-for-1", 0.1 → "1-for-10").</summary>
    public static string Split(decimal ratio) => ratio >= 1
        ? $"{Shares(ratio)}-for-1 split"
        : ratio > 0 ? $"1-for-{Shares(Math.Round(1 / ratio, 4))} reverse split" : "split";
}
