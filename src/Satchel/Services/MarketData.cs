using System.Globalization;
using System.Text.Json;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A search result: a ticker and what it is.</summary>
public sealed record SymbolMatch(string Symbol, string Name, string Exchange, string Type, string Sector)
{
    public string TypeText => Type switch
    {
        "ETF" => "ETF",
        "MUTUALFUND" => "Fund",
        "INDEX" => "Index",
        "CRYPTOCURRENCY" => "Crypto",
        "CURRENCY" => "Currency",
        _ => "Stock"
    };
    public string Detail => string.Join(" · ", new[] { TypeText, Exchange, Sector }.Where(s => s.Length > 0));
}

/// <summary>A point on an intraday or long-range chart fetched on demand.</summary>
public sealed record PricePoint(DateTime At, double Close);

/// <summary>
/// Prices, history, search and exchange rates from Yahoo Finance's public chart endpoints (no key or sign-in), and headlines
/// from Yahoo Finance's RSS (Google News when a stock has none). Prices are delayed and for information only. Everything
/// goes through <see cref="WebService"/>, so it respects "Online features" and fails quietly offline.
/// </summary>
public sealed class MarketData
{
    private const string Host = "https://query1.finance.yahoo.com";
    /// <summary>The lev's fixed rate to the euro (Bulgaria joined the euro in 2026; Yahoo has no USD/BGN pair any more).</summary>
    public const decimal BgnPerEur = 1.95583m;

    private readonly WebService _web;

    public MarketData(WebService web) => _web = web;

    public bool IsAvailable => _web.IsAvailable;
    public bool IsEnabled => _web.Enabled;

    // ----- search -----

    public async Task<List<SymbolMatch>> SearchAsync(string query, CancellationToken ct = default)
    {
        var q = query.Trim();
        if (q.Length == 0) return [];
        var json = await _web.GetStringAsync($"{Host}/v1/finance/search?q={Uri.EscapeDataString(q)}&quotesCount=12&newsCount=0&listsCount=0", ct).ConfigureAwait(false);
        var list = new List<SymbolMatch>();
        if (json == null) return list;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("quotes", out var quotes)) return list;
            foreach (var item in quotes.EnumerateArray())
            {
                var symbol = Str(item, "symbol");
                var type = Str(item, "quoteType");
                if (symbol.Length == 0 || type is "FUTURE" or "OPTION" or "MONEYMARKET") continue;
                var name = Str(item, "longname") is { Length: > 0 } ln ? ln : Str(item, "shortname");
                list.Add(new SymbolMatch(symbol, name, Str(item, "exchDisp") is { Length: > 0 } ex ? ex : Str(item, "exchange"), type, Str(item, "sectorDisp")));
            }
        }
        catch (JsonException) { }
        return list;
    }

    // ----- quotes -----

    /// <summary>The last quote of each symbol that's known (unknown symbols are just missing), up to 20 a request.</summary>
    public async Task<Dictionary<string, StockQuote>> QuotesAsync(IReadOnlyCollection<string> symbols, CancellationToken ct = default)
    {
        var result = new Dictionary<string, StockQuote>(StringComparer.OrdinalIgnoreCase);
        foreach (var batch in symbols.Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Chunk(20))
        {
            ct.ThrowIfCancellationRequested();
            var url = $"{Host}/v7/finance/spark?symbols={string.Join(",", batch.Select(Uri.EscapeDataString))}&range=1d&interval=1d";
            var json = await _web.GetStringAsync(url, ct).ConfigureAwait(false);
            bool any = false;
            if (json != null)
            {
                try
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("spark", out var spark) && spark.TryGetProperty("result", out var results) && results.ValueKind == JsonValueKind.Array)
                        foreach (var r in results.EnumerateArray())
                        {
                            if (!r.TryGetProperty("response", out var resp) || resp.ValueKind != JsonValueKind.Array || resp.GetArrayLength() == 0) continue;
                            if (!resp[0].TryGetProperty("meta", out var meta)) continue;
                            var quote = QuoteFrom(meta);
                            if (quote == null) continue;
                            result[Str(r, "symbol") is { Length: > 0 } s ? s : Str(meta, "symbol")] = quote;
                            any = true;
                        }
                }
                catch (JsonException) { }
            }
            // The batch endpoint refused: one chart request each.
            if (!any && json == null)
                foreach (var symbol in batch)
                    if ((await ChartAsync(symbol, "1d", "1d", false, ct).ConfigureAwait(false)).Quote is { } q) result[symbol] = q;
        }
        return result;
    }

    /// <summary>A quote and the closes for a range ("1y" daily with dividends and splits for the history).</summary>
    public async Task<(StockQuote? Quote, StockHistory? History)> ChartAsync(string symbol, string range, string interval, bool events, CancellationToken ct = default)
    {
        var url = $"{Host}/v8/finance/chart/{Uri.EscapeDataString(symbol)}?range={range}&interval={interval}" + (events ? "&events=div%2Csplit" : "");
        var json = await _web.GetStringAsync(url, ct).ConfigureAwait(false);
        return json == null ? (null, null) : ParseChart(json);
    }

    /// <summary>Closes for a chart range fetched when it's asked for (one day in 5 minutes, five years in weeks…).</summary>
    public async Task<List<PricePoint>> SeriesAsync(string symbol, string range, string interval, CancellationToken ct = default)
    {
        var json = await _web.GetStringAsync($"{Host}/v8/finance/chart/{Uri.EscapeDataString(symbol)}?range={range}&interval={interval}", ct).ConfigureAwait(false);
        return json == null ? [] : ParseSeries(json);
    }

    public static (StockQuote? Quote, StockHistory? History) ParseChart(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!Result(doc.RootElement, out var result)) return (null, null);
            var meta = result.GetProperty("meta");
            var quote = QuoteFrom(meta);
            double scale = Scale(Str(meta, "currency"));
            int offset = Int(meta, "gmtoffset");
            var history = new StockHistory();
            if (result.TryGetProperty("timestamp", out var ts) && ts.ValueKind == JsonValueKind.Array
                && result.TryGetProperty("indicators", out var ind) && ind.TryGetProperty("quote", out var q) && q.GetArrayLength() > 0
                && q[0].TryGetProperty("close", out var closes))
            {
                int n = Math.Min(ts.GetArrayLength(), closes.GetArrayLength());
                for (int i = 0; i < n; i++)
                {
                    if (closes[i].ValueKind != JsonValueKind.Number) continue;
                    int day = DayOf(ts[i].GetInt64(), offset);
                    double close = closes[i].GetDouble() * scale;
                    if (history.Days.Count > 0 && history.Days[^1] == day) { history.Closes[^1] = close; continue; }
                    history.Days.Add(day);
                    history.Closes.Add(close);
                }
            }
            if (result.TryGetProperty("events", out var ev))
            {
                if (ev.TryGetProperty("dividends", out var divs))
                    foreach (var d in divs.EnumerateObject())
                        if (d.Value.TryGetProperty("amount", out var a) && d.Value.TryGetProperty("date", out var dt))
                            history.Dividends.Add(new StockEvent { Day = DayOf(dt.GetInt64(), offset), Value = a.GetDouble() * scale });
                if (ev.TryGetProperty("splits", out var splits))
                    foreach (var s in splits.EnumerateObject())
                        if (s.Value.TryGetProperty("numerator", out var num) && s.Value.TryGetProperty("denominator", out var den) && s.Value.TryGetProperty("date", out var dt) && den.GetDouble() > 0)
                            history.Splits.Add(new StockEvent { Day = DayOf(dt.GetInt64(), offset), Value = num.GetDouble() / den.GetDouble() });
                history.Dividends.Sort((a, b) => a.Day.CompareTo(b.Day));
                history.Splits.Sort((a, b) => a.Day.CompareTo(b.Day));
            }
            return (quote, history);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return (null, null);
        }
    }

    public static List<PricePoint> ParseSeries(string json)
    {
        var list = new List<PricePoint>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!Result(doc.RootElement, out var result)) return list;
            var meta = result.GetProperty("meta");
            double scale = Scale(Str(meta, "currency"));
            if (!result.TryGetProperty("timestamp", out var ts) || !result.TryGetProperty("indicators", out var ind) || !ind.TryGetProperty("quote", out var q)
                || q.GetArrayLength() == 0 || !q[0].TryGetProperty("close", out var closes)) return list;
            int n = Math.Min(ts.GetArrayLength(), closes.GetArrayLength());
            for (int i = 0; i < n; i++)
                if (closes[i].ValueKind == JsonValueKind.Number)
                    list.Add(new PricePoint(DateTimeOffset.FromUnixTimeSeconds(ts[i].GetInt64()).LocalDateTime, closes[i].GetDouble() * scale));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException) { }
        return list;
    }

    private static bool Result(JsonElement root, out JsonElement result)
    {
        result = default;
        if (!root.TryGetProperty("chart", out var chart) || !chart.TryGetProperty("result", out var results) || results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0)
            return false;
        result = results[0];
        return result.TryGetProperty("meta", out _);
    }

    /// <summary>A quote from a chart's or spark's "meta" block (prices in pence become pounds).</summary>
    private static StockQuote? QuoteFrom(JsonElement meta)
    {
        if (Dbl(meta, "regularMarketPrice") is not { } price || price <= 0) return null;
        var rawCurrency = Str(meta, "currency");
        double scale = Scale(rawCurrency);
        var q = new StockQuote
        {
            Price = price * scale,
            PreviousClose = (Dbl(meta, "chartPreviousClose") ?? Dbl(meta, "previousClose") ?? 0) * scale,
            DayHigh = Dbl(meta, "regularMarketDayHigh") * scale,
            DayLow = Dbl(meta, "regularMarketDayLow") * scale,
            YearHigh = Dbl(meta, "fiftyTwoWeekHigh") * scale,
            YearLow = Dbl(meta, "fiftyTwoWeekLow") * scale,
            Volume = meta.TryGetProperty("regularMarketVolume", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : null,
            Time = meta.TryGetProperty("regularMarketTime", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetInt64() : DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Currency = NormalCurrency(rawCurrency),
            Exchange = Str(meta, "fullExchangeName") is { Length: > 0 } fx ? fx : Str(meta, "exchangeName"),
            Name = Str(meta, "longName") is { Length: > 0 } ln ? ln : Str(meta, "shortName"),
            Type = Str(meta, "instrumentType")
        };
        if (meta.TryGetProperty("currentTradingPeriod", out var period) && period.TryGetProperty("regular", out var regular))
        {
            q.OpensAt = regular.TryGetProperty("start", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt64() : null;
            q.ClosesAt = regular.TryGetProperty("end", out var e) && e.ValueKind == JsonValueKind.Number ? e.GetInt64() : null;
        }
        return q;
    }

    /// <summary>Prices quoted in hundredths (London's pence, Johannesburg's cents, Tel Aviv's agorot) are turned into the main unit.</summary>
    private static double Scale(string currency) => currency is "GBp" or "GBX" or "ZAc" or "ILA" ? 0.01 : 1;

    public static string NormalCurrency(string currency) => currency switch
    {
        "GBp" or "GBX" => "GBP",
        "ZAc" => "ZAR",
        "ILA" => "ILS",
        "" => "USD",
        _ => currency.ToUpperInvariant()
    };

    /// <summary>The exchange's own calendar day of a timestamp.</summary>
    private static int DayOf(long unix, int gmtOffset) => DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(unix + gmtOffset).UtcDateTime).DayNumber;

    // ----- exchange rates -----

    /// <summary>Yahoo's symbol for a pair: one <paramref name="from"/> in <paramref name="to"/> ("USDEUR=X").</summary>
    public static string FxSymbol(string from, string to) => $"{from.ToUpperInvariant()}{to.ToUpperInvariant()}=X";

    /// <summary>The pairs to ask for to turn these currencies into <paramref name="to"/> (the lev goes through the euro).</summary>
    public static IEnumerable<string> FxSymbols(IEnumerable<string> currencies, string to)
    {
        to = to.ToUpperInvariant();
        foreach (var c in currencies.Select(c => c.ToUpperInvariant()).Distinct())
        {
            if (c == to || (to == "BGN" && c == "EUR")) continue;
            yield return FxSymbol(c, to == "BGN" ? "EUR" : to);
        }
    }

    /// <summary>One unit of <paramref name="from"/> in <paramref name="to"/> from the quotes fetched with <see cref="FxSymbols"/>.</summary>
    public static decimal? FxFrom(IReadOnlyDictionary<string, StockQuote> quotes, string from, string to)
    {
        from = from.ToUpperInvariant();
        to = to.ToUpperInvariant();
        if (from == to) return 1;
        if (to == "BGN")
        {
            if (from == "EUR") return BgnPerEur;
            return quotes.TryGetValue(FxSymbol(from, "EUR"), out var viaEur) && viaEur.Price > 0 ? Math.Round((decimal)viaEur.Price * BgnPerEur, 6) : null;
        }
        return quotes.TryGetValue(FxSymbol(from, to), out var q) && q.Price > 0 ? Math.Round((decimal)q.Price, 6) : null;
    }

    /// <summary>The rate on a day (the last close on or before it), for a trade entered later.</summary>
    public async Task<decimal?> FxOnAsync(string from, string to, DateTime day, CancellationToken ct = default)
    {
        from = from.ToUpperInvariant();
        to = to.ToUpperInvariant();
        if (from == to) return 1;
        if (to == "BGN" && from == "EUR") return BgnPerEur;
        var pair = to == "BGN" ? FxSymbol(from, "EUR") : FxSymbol(from, to);
        // The calendar day as UTC midnight (a local DateTime can't be given a zero offset directly).
        static long Unix(DateTime d) => new DateTimeOffset(DateTime.SpecifyKind(d.Date, DateTimeKind.Unspecified), TimeSpan.Zero).ToUnixTimeSeconds();
        var start = Unix(day.AddDays(-7));
        var end = Unix(day.AddDays(1));
        var json = await _web.GetStringAsync($"{Host}/v8/finance/chart/{pair}?period1={start}&period2={end}&interval=1d", ct).ConfigureAwait(false);
        if (json == null) return null;
        var (quote, history) = ParseChart(json);
        var close = history?.CloseOn(day) ?? (day.Date >= DateTime.Today.AddDays(-1) ? quote?.Price : null);
        if (close is not > 0) return null;
        var rate = Math.Round((decimal)close.Value, 6);
        return to == "BGN" ? Math.Round(rate * BgnPerEur, 6) : rate;
    }

    // ----- news -----

    /// <summary>Yahoo Finance's headlines for a ticker (most big companies have some; funds often don't).</summary>
    public static string NewsUrl(string symbol) => $"https://feeds.finance.yahoo.com/rss/2.0/headline?s={Uri.EscapeDataString(symbol)}&region=US&lang=en-US";

    /// <summary>Google News for a name, when Yahoo has nothing for the ticker.</summary>
    public static string SearchNewsUrl(string name) => $"https://news.google.com/rss/search?q={Uri.EscapeDataString("\"" + name + "\"")}&hl=en-US&gl=US&ceid=US:en";

    public async Task<ParsedFeed?> FeedAsync(string url, CancellationToken ct = default)
    {
        var text = await _web.GetStringAsync(url, ct).ConfigureAwait(false);
        return text == null ? null : FeedService.Parse(text);
    }

    // ----- JSON helpers -----

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static double? Dbl(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

    /// <summary>Invariant decimal text, for tests and logs.</summary>
    public static string Text(decimal? v) => v?.ToString(CultureInfo.InvariantCulture) ?? "—";
}
