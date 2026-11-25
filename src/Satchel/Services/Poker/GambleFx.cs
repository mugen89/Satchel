using System.Text.Json;
using Satchel.Data;

namespace Satchel.Services.Poker;

/// <summary>
/// Exchange rates for Gamble: poker sites play in dollars, while Gamble's totals, the monthly limit and Money are in the
/// app's currency. Daily closes come from Yahoo (like Stocks) and are kept encrypted in the database, so they work offline;
/// a day without its own close takes the nearest one before it.
/// </summary>
public sealed class GambleFx(DataStore store, MarketData market)
{
    private const string Key = "gamble.fx";
    private FxBook _book = new();
    private bool _loaded;

    public async Task LoadAsync()
    {
        if (_loaded) return;
        var json = await store.GetSecureAsync(Key);
        try { _book = string.IsNullOrWhiteSpace(json) ? new FxBook() : JsonSerializer.Deserialize<FxBook>(json) ?? new FxBook(); }
        catch (JsonException) { _book = new FxBook(); }
        _loaded = true;
    }

    private Task SaveAsync() => store.SetSecureAsync(Key, JsonSerializer.Serialize(_book));

    private static bool Same(string from, string to) => from.Length == 0 || string.Equals(from, to, StringComparison.OrdinalIgnoreCase);

    /// <summary>One <paramref name="from"/> in <paramref name="to"/> on a day (null: no rate known).</summary>
    public decimal? Rate(string from, string to, DateTime day)
    {
        from = from.ToUpperInvariant();
        to = to.ToUpperInvariant();
        if (Same(from, to)) return 1;
        if (from == "EUR" && to == "BGN") return MarketData.BgnPerEur;
        if (from == "BGN" && to == "EUR") return Math.Round(1 / MarketData.BgnPerEur, 6);
        var s = _book.Of(from, to);
        if (s == null) return null;
        if (s.History.CloseOn(day) is > 0 and { } close) return Math.Round((decimal)close, 6);
        // before the history starts: its first close
        if (s.History.Closes.Count > 0 && s.History.Closes[0] > 0) return Math.Round((decimal)s.History.Closes[0], 6);
        return s.Rate > 0 ? s.Rate : null;
    }

    /// <summary>Makes sure there are daily rates from <paramref name="oldest"/> on (fetched when online). False: no rate at all.</summary>
    public async Task<bool> EnsureAsync(string from, string to, DateTime oldest)
    {
        await LoadAsync();
        from = from.ToUpperInvariant();
        to = to.ToUpperInvariant();
        if (Same(from, to) || (from == "EUR" && to == "BGN") || (from == "BGN" && to == "EUR")) return true;
        var s = _book.Of(from, to);
        bool covers = s is { History.Days.Count: > 0 } && DateOnly.FromDayNumber(s.History.Days[0]).ToDateTime(TimeOnly.MinValue) <= oldest.Date.AddDays(3);
        bool fresh = s?.HistoryAt is { } at && DateTime.Now - at < TimeSpan.FromHours(12);
        if (covers && fresh) return true;
        if (!market.IsAvailable) return Rate(from, to, DateTime.Today) != null;
        var days = (DateTime.Today - oldest.Date).TotalDays;
        var range = days < 360 ? "1y" : days < 1800 ? "5y" : "max";
        var pair = to == "BGN" ? MarketData.FxSymbol(from, "EUR") : MarketData.FxSymbol(from, to);
        try
        {
            var (quote, history) = await market.ChartAsync(pair, range, "1d", false);
            if (history is { IsEmpty: false })
            {
                if (to == "BGN") history.Closes = history.Closes.Select(c => c * (double)MarketData.BgnPerEur).ToList();
                var series = _book.Ensure(from, to);
                series.History = history;
                series.HistoryAt = DateTime.Now;
                series.Rate = quote?.Price is > 0 and var p ? Math.Round((decimal)p * (to == "BGN" ? MarketData.BgnPerEur : 1), 6) : Math.Round((decimal)history.Closes[^1], 6);
                series.At = DateTime.Now;
                await SaveAsync();
                return true;
            }
        }
        catch (Exception ex)
        {
            App.Log("Gamble exchange rates", ex);
        }
        return Rate(from, to, DateTime.Today) != null;
    }

    /// <summary>A rate typed in by hand (offline, or a currency Yahoo doesn't have): used until a real one arrives.</summary>
    public async Task SetManualAsync(string from, string to, decimal rate)
    {
        await LoadAsync();
        var s = _book.Ensure(from, to);
        s.Rate = rate;
        s.At = DateTime.Now;
        await SaveAsync();
    }
}
