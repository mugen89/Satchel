using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>A figure about a stock ("Year range", "52.10 – 88.40 $").</summary>
public sealed record StockFact(string Label, string Value);

/// <summary>
/// One stock, opened over the section: its chart (a day to five years, with your buys and sales on it and your target),
/// the numbers, what you hold, your notes, your trades and its headlines.
/// </summary>
public sealed partial class StockDetailViewModel : ObservableObject, IDisposable
{
    private readonly DispatcherTimer _noteSave;
    private CancellationTokenSource? _chartCts;
    private bool _quiet, _disposed;

    public StockDetailViewModel(StocksViewModel owner, Stock stock)
    {
        Owner = owner;
        Stock = stock;
        _noteSave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _noteSave.Tick += async (_, _) => { _noteSave.Stop(); await SaveNoteAsync(); };
    }

    public StocksViewModel Owner { get; }
    [ObservableProperty] private Stock _stock = null!;

    public IReadOnlyList<Choice<string>> Ranges { get; } =
        [new("1d", "1D"), new("5d", "5D"), new("1m", "1M"), new("6m", "6M"), new("1y", "1Y"), new("5y", "5Y")];

    [ObservableProperty] private string _range = "1y";
    [ObservableProperty] private IReadOnlyList<PricePoint> _points = [];
    [ObservableProperty] private IReadOnlyList<ChartMarker> _markers = [];
    [ObservableProperty] private double _targetValue = double.NaN;
    [ObservableProperty] private bool _isIntraday;
    [ObservableProperty] private bool _isChartLoading;
    [ObservableProperty] private string _rangeChangeText = "";
    [ObservableProperty] private bool _rangeUp;
    [ObservableProperty] private bool _rangeDown;
    [ObservableProperty] private string _chartNote = "";

    [ObservableProperty] private string _priceText = "";
    [ObservableProperty] private string _changeText = "";
    [ObservableProperty] private bool _isUp;
    [ObservableProperty] private bool _isDown;
    [ObservableProperty] private string _quoteText = "";
    [ObservableProperty] private string _detailText = "";
    [ObservableProperty] private IReadOnlyList<StockFact> _facts = [];
    [ObservableProperty] private double? _inRange;
    [ObservableProperty] private string _yearLowText = "";
    [ObservableProperty] private string _yearHighText = "";
    [ObservableProperty] private string _dividendText = "";

    [ObservableProperty] private bool _hasPosition;
    [ObservableProperty] private string _positionTitle = "";
    [ObservableProperty] private string _sharesText = "";
    [ObservableProperty] private string _averageText = "";
    [ObservableProperty] private string _valueText = "";
    [ObservableProperty] private string _gainText = "";
    [ObservableProperty] private bool _gainUp;
    [ObservableProperty] private bool _gainDown;
    [ObservableProperty] private string _positionExtra = "";
    [ObservableProperty] private string _elsewhereText = "";

    [ObservableProperty] private string _note = "";
    [ObservableProperty] private string _alertText = "";
    [ObservableProperty] private string _eventText = "";

    public ObservableCollection<TradeRow> Trades { get; } = [];
    public ObservableCollection<NewsRow> News { get; } = [];

    public string Symbol => Stock.Symbol;
    public string Name => Stock.DisplayName;
    public string Initials => StockRow.Badge(Stock.Symbol);
    public string Color => Stock.Color;
    public bool IsWatched => Stock.IsWatched;
    public string WatchText => Stock.IsWatched ? "On the watchlist" : "Watch";
    public bool HasTrades => Trades.Count > 0;
    public bool HasNews => News.Count > 0;
    public bool HasAlert => AlertText.Length > 0;
    public bool HasEvent => EventText.Length > 0;
    public bool HasDividend => DividendText.Length > 0;
    public bool HasElsewhere => ElsewhereText.Length > 0;
    public bool CanSell => Owner.Data?.Active is { } p && Owner.Data.State(p).SharesOf(Stock.Id) > 0;
    public string Currency => Stock.Currency;

    partial void OnRangeChanged(string value) => _ = LoadChartAsync();

    partial void OnNoteChanged(string value)
    {
        if (_quiet) return;
        _noteSave.Stop();
        _noteSave.Start();
    }

    [RelayCommand] private void SetRange(string? r) => Range = r ?? "1y";

    /// <summary>The data changed (a reload): everything is worked out again from the fresh copy of the stock.</summary>
    public void Refresh(StockData data)
    {
        if (_disposed) return;
        if (data.StockById.GetValueOrDefault(Stock.Id) is { } fresh) Stock = fresh;
        else { Owner.CloseDetailCommand.Execute(null); return; }
        var s = Stock;
        var q = s.Quote;
        PriceText = q != null ? StockFormat.Price(q.Price, s.Currency) : "No price yet";
        if (q is { PreviousClose: > 0 })
        {
            ChangeText = $"{(q.Change >= 0 ? "+" : "")}{StockFormat.Price(q.Change, s.Currency)} ({StockFormat.Pct(q.ChangeShare)}) today";
            IsUp = q.Change > 0;
            IsDown = q.Change < 0;
        }
        else ChangeText = s.QuoteError.Length > 0 ? s.QuoteError : "";
        QuoteText = q == null ? (Owner.Service.IsOnline ? "Prices come with the next update" : "Offline — prices come when you're online")
            : $"As of {Format.DateAndTime(q.At)} · {(q.IsMarketOpen(DateTimeOffset.UtcNow) ? "market open" : "market closed")} · delayed, for information";
        DetailText = string.Join(" · ", new[] { s.TypeText, s.Exchange, s.Currency }.Where(x => x.Length > 0).Distinct());
        var facts = new List<StockFact>();
        if (q != null)
        {
            if (q.PreviousClose > 0) facts.Add(new StockFact("Previous close", StockFormat.Price(q.PreviousClose, s.Currency)));
            if (q.DayLow is { } dl && q.DayHigh is { } dh) facts.Add(new StockFact("Today's range", $"{StockFormat.Price(dl, s.Currency)} – {StockFormat.Price(dh, s.Currency)}"));
            if (q.Volume is > 0 and { } v) facts.Add(new StockFact("Shares traded today", v.ToString("#,0", CultureInfo.CurrentCulture)));
        }
        var hist = s.History;
        if (!hist.IsEmpty && q != null)
        {
            var yearAgo = hist.CloseOn(DateTime.Today.AddYears(-1)) ?? hist.Closes.FirstOrDefault();
            if (yearAgo > 0) facts.Add(new StockFact("Over the year", StockFormat.Pct(q.Price / yearAgo - 1)));
        }
        if (s.Target is { } target) facts.Add(new StockFact("Your target", StockFormat.Price(target, s.Currency) + (s.Price is { } p && p > 0 ? $" ({StockFormat.Pct((double)(target / p - 1))} away)" : "")));
        Facts = facts;
        InRange = q?.InYearRange;
        YearLowText = q?.YearLow is { } lo ? StockFormat.Price(lo, s.Currency) : "";
        YearHighText = q?.YearHigh is { } hi ? StockFormat.Price(hi, s.Currency) : "";
        // Dividends in the last year (from the history), as a share of today's price.
        var lastYear = hist.Dividends.Where(d => d.Date >= DateTime.Today.AddYears(-1)).ToList();
        DividendText = lastYear.Count == 0 ? (s.IsFund ? "No payouts in the last year (an accumulating fund reinvests them)" : "")
            : $"Paid {lastYear.Count} dividend{(lastYear.Count == 1 ? "" : "s")} in the last year: {StockFormat.Price(lastYear.Sum(d => d.Value), s.Currency)} a share" +
              (q is { Price: > 0 } ? $" — {StockFormat.Pct(lastYear.Sum(d => d.Value) / q.Price, sign: false)} of today's price" : "");

        // What you hold, in the portfolio being shown (and elsewhere).
        var active = data.Active;
        HasPosition = false;
        if (active != null && data.State(active).Positions.GetValueOrDefault(s.Id) is { } pos && (pos.IsOpen || pos.TradeCount > 0))
        {
            var state = data.State(active);
            var (holdings, _) = StockMath.HoldingsValue(state, data.Book);
            var row = new HoldingRow(pos, data, state.Cash + holdings);
            HasPosition = true;
            PositionTitle = pos.IsOpen ? $"In {active.DisplayName}" : $"Sold out of {active.DisplayName}";
            SharesText = pos.IsOpen ? row.SharesText : "No shares now";
            AverageText = pos.IsOpen ? $"Bought at {StockFormat.Price(pos.AveragePrice, s.Currency)} on average · cost {data.Exact(pos.Cost)}" : row.ClosedText;
            ValueText = pos.IsOpen ? row.ValueText : "";
            GainText = pos.IsOpen ? row.GainText : $"made {row.RealizedText} with dividends";
            GainUp = pos.IsOpen ? row.IsUp : row.RealizedUp;
            GainDown = pos.IsOpen ? row.IsDown : row.RealizedDown;
            PositionExtra = string.Join(" · ", new[] { pos.IsOpen && row.WeightText.Length > 0 ? $"{row.WeightText} of the portfolio" : "", pos.IsOpen ? row.ExtraText : "" }.Where(x => x.Length > 0));
        }
        var elsewhere = data.OpenPortfolios.Where(p => p.Id != active?.Id && data.State(p).SharesOf(s.Id) > 0)
            .Select(p => $"{StockFormat.Shares(data.State(p).SharesOf(s.Id))} in {p.DisplayName}").ToList();
        ElsewhereText = elsewhere.Count == 0 ? "" : "Also " + string.Join(", ", elsewhere);

        _quiet = true;
        if (!_noteSave.IsEnabled) Note = s.Note;
        _quiet = false;
        var alerts = new List<string>();
        if (s.AlertAbove is { } above) alerts.Add($"above {StockFormat.Price(above, s.Currency)}");
        if (s.AlertBelow is { } below) alerts.Add($"below {StockFormat.Price(below, s.Currency)}");
        AlertText = alerts.Count > 0 ? "Tells you once when it goes " + string.Join(" or ", alerts) : "";
        EventText = s.EventDate is { } ev ? $"{(s.EventLabel.Length > 0 ? s.EventLabel : "Date to watch")}: {Format.FriendlyDay(ev)}{(ev.Date == DateTime.Today ? "" : " · " + Format.Date(ev))}" : "";

        Trades.Clear();
        foreach (var t in data.Trades.Where(t => t.StockId == s.Id))
            Trades.Add(new TradeRow(t, data, data.PortfolioById.GetValueOrDefault(t.PortfolioId) is { } tp ? data.State(tp) : null));
        News.Clear();
        foreach (var n in data.News.Where(n => n.StockId == s.Id).Take(12)) News.Add(new NewsRow(n, s));
        OnPropertyChanged(nameof(Symbol));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Initials));
        OnPropertyChanged(nameof(Color));
        OnPropertyChanged(nameof(IsWatched));
        OnPropertyChanged(nameof(WatchText));
        OnPropertyChanged(nameof(HasTrades));
        OnPropertyChanged(nameof(HasNews));
        OnPropertyChanged(nameof(HasAlert));
        OnPropertyChanged(nameof(HasEvent));
        OnPropertyChanged(nameof(HasDividend));
        OnPropertyChanged(nameof(HasElsewhere));
        OnPropertyChanged(nameof(CanSell));
        OnPropertyChanged(nameof(Currency));
        _ = LoadChartAsync();
    }

    /// <summary>
    /// The chart: a month to a year from the saved daily history (offline too); a day, five days and five years are fetched
    /// when asked for (the year's history stands in when offline).
    /// </summary>
    private async Task LoadChartAsync()
    {
        _chartCts?.Cancel();
        var cts = _chartCts = new CancellationTokenSource();
        var s = Stock;
        var q = s.Quote;
        List<PricePoint> points;
        bool intraday = Range is "1d" or "5d";
        if (Range is "1m" or "6m" or "1y" || !Owner.Service.IsOnline)
        {
            var from = Range switch { "1m" => DateTime.Today.AddMonths(-1), "6m" => DateTime.Today.AddMonths(-6), "1d" or "5d" => DateTime.Today.AddDays(-14), _ => DateTime.Today.AddYears(-1) };
            points = s.History.Since(from).Select(c => new PricePoint(c.Date, c.Close)).ToList();
            if (q != null && (points.Count == 0 || points[^1].At.Date < q.At.Date)) points.Add(new PricePoint(q.At.Date, q.Price));
            else if (q != null && points.Count > 0) points[^1] = new PricePoint(points[^1].At, q.Price);
            intraday = false;
            ChartNote = !Owner.Service.IsOnline && Range is "1d" or "5d" or "5y" ? "Offline: the saved daily prices instead" : "";
        }
        else
        {
            IsChartLoading = true;
            var (range, interval) = Range switch { "1d" => ("1d", "5m"), "5d" => ("5d", "30m"), _ => ("5y", "1wk") };
            try { points = await Owner.Service.Market.SeriesAsync(s.Symbol, range, interval, cts.Token); }
            catch (OperationCanceledException) { return; }
            finally { if (!cts.IsCancellationRequested) IsChartLoading = false; }
            if (cts.IsCancellationRequested || _disposed) return;
            ChartNote = points.Count == 0 ? "Couldn't load this range — try again later" : "";
        }
        if (cts.IsCancellationRequested || _disposed) return;
        IsIntraday = intraday;
        Points = points;
        TargetValue = s.Target is { } t ? (double)t : double.NaN;
        // Your buys and sales on the line (in the range shown).
        if (points.Count >= 2 && Owner.Data is { } data)
        {
            var start = points[0].At;
            Markers = data.Trades.Where(t => t.StockId == s.Id && t.Kind is StockTradeKind.Buy or StockTradeKind.Sell && t.Date >= start.Date && t.Price > 0)
                .Select(t => new ChartMarker(intraday ? t.Date : t.Date.Date, (double)t.Price, t.Kind == StockTradeKind.Buy,
                    $"{(t.Kind == StockTradeKind.Buy ? "Bought" : "Sold")} {StockFormat.Shares(t.Quantity)} at {StockFormat.Price(t.Price, s.Currency)}"))
                .ToList();
            var first = points[0].Close;
            var last = points[^1].Close;
            var change = first > 0 ? last / first - 1 : 0;
            RangeChangeText = first > 0 ? $"{StockFormat.Pct(change)} over {RangeName(Range)}" : "";
            RangeUp = change > 0;
            RangeDown = change < 0;
        }
        else
        {
            Markers = [];
            RangeChangeText = "";
            RangeUp = RangeDown = false;
        }
    }

    private static string RangeName(string range) => range switch
    {
        "1d" => "the day",
        "5d" => "five days",
        "1m" => "a month",
        "6m" => "six months",
        "5y" => "five years",
        _ => "a year"
    };

    private async Task SaveNoteAsync()
    {
        if (Note == Stock.Note) return;
        Stock.Note = Note;
        await Owner.Service.SaveFieldsAsync(Stock, nameof(Models.Stock.Note));
    }

    [RelayCommand] private void Back() => Owner.CloseDetailCommand.Execute(null);
    [RelayCommand] private Task Buy() => Owner.BuyAsync(Stock);
    [RelayCommand] private Task Sell() => Owner.SellAsync(Stock);
    [RelayCommand] private Task Dividend() => Owner.TradeAsync(StockTradeKind.Dividend, Stock);
    [RelayCommand] private Task Edit() => Owner.EditStock(Stock);
    [RelayCommand] private Task ToggleWatch() => Owner.ToggleWatchCommand.ExecuteAsync(Stock);
    [RelayCommand] private Task OpenTrade(TradeRow? row) => row == null ? Task.CompletedTask : Owner.EditTradeAsync(row.Trade);
    [RelayCommand] private void OpenNews(NewsRow? row) => Owner.News.OpenCommand.Execute(row);
    [RelayCommand] private void OpenWeb() => UiCommands.OpenUrl.Execute($"https://finance.yahoo.com/quote/{Uri.EscapeDataString(Stock.Symbol)}");

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _chartCts?.Cancel();
        if (_noteSave.IsEnabled)
        {
            _noteSave.Stop();
            _ = SaveNoteAsync();
        }
    }
}
