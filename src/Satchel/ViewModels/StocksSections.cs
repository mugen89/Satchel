using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>A slice of the allocation donut with its legend line.</summary>
public sealed record AllocationRow(string Label, string ValueText, string ShareText, Brush Brush);

/// <summary>Allocation slices: the biggest positions, the rest as "Other", and the cash.</summary>
internal static class StockCharts
{
    public static (List<ChartSlice> Slices, List<AllocationRow> Legend) Allocation(PortfolioState state, StockData data)
    {
        var parts = state.Open.Select(p => (Label: p.Stock.Symbol, Value: StockMath.ValueOf(p, data.Book) ?? p.Cost)).Where(x => x.Value > 0).OrderByDescending(x => x.Value).ToList();
        var slices = new List<ChartSlice>();
        int slot = 0;
        foreach (var (label, value) in parts.Take(5)) slices.Add(new ChartSlice(label, (double)value, slot++, data.Money(value)));
        var other = parts.Skip(5).Sum(x => x.Value);
        if (other > 0) slices.Add(new ChartSlice($"{parts.Count - 5} more", (double)other, 5, data.Money(other)));
        if (state.Cash > 0.5m) slices.Add(new ChartSlice("Cash", (double)state.Cash, -1, data.Money(state.Cash)));
        var total = slices.Sum(s => s.Value);
        var legend = slices.Select(s => new AllocationRow(s.Label, s.ValueText, total > 0 ? StockFormat.Pct(s.Value / total, sign: false) : "", s.Brush)).ToList();
        return (slices, legend);
    }
}

/// <summary>Stocks → Overview: the active portfolio at a glance — what it's worth, today, what it made, its mix, what moves.</summary>
public sealed partial class StocksOverviewViewModel(StocksViewModel owner) : StocksSection(owner)
{
    public override string Key => "Overview";
    public override string Title => "Overview";
    public override string Glyph => Glyphs.Home;

    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private IReadOnlyList<ValuePoint> _curve = [];
    [ObservableProperty] private string _range = "1y";
    [ObservableProperty] private IReadOnlyList<ChartSlice> _slices = [];
    [ObservableProperty] private IReadOnlyList<AllocationRow> _legend = [];
    [ObservableProperty] private string _allocationCenter = "";
    [ObservableProperty] private IReadOnlyList<HoldingRow> _top = [];
    [ObservableProperty] private IReadOnlyList<StockRow> _movers = [];
    [ObservableProperty] private IReadOnlyList<NewsRow> _news = [];
    [ObservableProperty] private IReadOnlyList<string> _warnings = [];
    [ObservableProperty] private bool _hasPortfolio;
    [ObservableProperty] private bool _hasHoldings;
    [ObservableProperty] private bool _showStart;
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _chartNote = "";

    public IReadOnlyList<Choice<string>> Ranges { get; } = [new("3m", "3 months"), new("1y", "1 year"), new("all", "All")];
    public bool HasMovers => Movers.Count > 0;
    public bool HasNews => News.Count > 0;
    public bool HasWarnings => Warnings.Count > 0;
    public bool HasCurve => Curve.Count >= 2;

    partial void OnRangeChanged(string value)
    {
        if (Owner.Data != null) Refresh(Owner.Data);
    }

    [RelayCommand] private void SetRange(string? r) => Range = r ?? "1y";

    public override void Refresh(StockData data)
    {
        var p = data.Active;
        HasPortfolio = p != null;
        ShowStart = !data.Settings.GettingStartedDone && (p == null || !data.TradesOf(p).Any());
        var related = data.Stocks.Where(s => s.IsWatched || data.IsHeld(s.Id)).ToList();
        Movers = [.. related.Where(s => s.Quote is { PreviousClose: > 0 }).OrderByDescending(s => Math.Abs(s.Quote!.ChangeShare)).Take(5).Select(s => new StockRow(s, data))];
        var mine = related.Select(s => s.Id).ToHashSet();
        News = [.. data.News.Where(n => n.StockId is int id && mine.Contains(id)).Take(6).Select(n => new NewsRow(n, data.StockById.GetValueOrDefault(n.StockId!.Value)))];
        var warnings = new List<string>();
        if (p == null)
        {
            Tiles = [];
            Curve = [];
            Slices = [];
            Legend = [];
            Top = [];
            HasHoldings = false;
            Subtitle = "No portfolio yet";
        }
        else
        {
            var s = data.State(p);
            var (holdings, complete) = StockMath.HoldingsValue(s, data.Book);
            var value = Math.Round(s.Cash + holdings, 2);
            var day = StockMath.DayChange(s, data.Book);
            var made = value - s.Invested;
            var open = s.Open.ToList();
            HasHoldings = open.Count > 0;
            Subtitle = p.IsPractice ? "Practice money — nothing real is at stake" : p.IsLinked ? $"Real money · results go to {data.AccountNames.GetValueOrDefault(p.MoneyAccountId!.Value, "Money")} in Money" : "Real money · not in Money";
            var dayBase = value - day;
            Tiles =
            [
                new MoneyStat("Worth now", data.Exact(value), $"{open.Count} holding{(open.Count == 1 ? "" : "s")} · {data.Money(s.Cash)} cash" + (complete ? "" : " · some without a price")),
                new MoneyStat("Today", data.Signed(day), day == 0 ? (open.Count == 0 ? "Nothing held" : "No change yet") : dayBase > 0 ? StockFormat.Pct(day / dayBase) : "", Math.Sign(day)),
                new MoneyStat("Made so far", data.Signed(Math.Round(made, 2)), s.Invested > 0 ? $"{StockFormat.Pct(made / s.Invested)} on {data.Money(s.Invested)} put in" : "Nothing put in yet", Math.Sign(made)),
                new MoneyStat(p.IsPractice ? "Play money left" : "Cash at the broker", data.Exact(s.Cash),
                    s.Dividends + s.Interest > 0 ? $"{data.Money(s.Dividends + s.Interest)} dividends and interest" : s.Fees > 0 ? $"{data.Money(s.Fees)} paid in fees" : "Ready to invest"),
            ];
            var from = Range switch { "3m" => DateTime.Today.AddMonths(-3), "all" => DateTime.MinValue, _ => DateTime.Today.AddYears(-1) };
            Curve = StockMath.Curve(p, data.TradesOf(p), data.StockById, data.Book, from);
            ChartNote = Curve.Count >= 2 ? "The dashed line is the money you put in; the space between the lines is what it made (or lost)." : "";
            var (slices, legend) = StockCharts.Allocation(s, data);
            Slices = slices;
            Legend = legend;
            AllocationCenter = data.Money(value);
            Top = [.. open.Select(x => new HoldingRow(x, data, value)).OrderByDescending(r => r.Value).Take(5)];
            var limit = data.Settings.MaxPositionPercent;
            foreach (var h in Top.Where(h => h.IsOverLimit))
                warnings.Add($"{h.Symbol} is {h.WeightText} of this portfolio — your limit is {limit:0}% for one stock. One company having a bad year shouldn't sink the rest.");
            foreach (var cur in open.Select(x => x.Stock.Currency).Distinct().Where(c => data.Book.Fx(c) == null))
                warnings.Add($"No exchange rate for {cur} yet: those holdings count at what they cost until prices update.");
        }
        if (data.UpdatedAt is { } at && DateTime.Now - at > TimeSpan.FromDays(2) && data.Stocks.Count > 0)
            warnings.Add($"Prices are from {Format.DateAndTime(at)}{(Owner.Service.IsOnline ? "" : " — you're offline")}.");
        Warnings = warnings;
        OnPropertyChanged(nameof(HasMovers));
        OnPropertyChanged(nameof(HasNews));
        OnPropertyChanged(nameof(HasWarnings));
        OnPropertyChanged(nameof(HasCurve));
    }

    [RelayCommand]
    private async Task DismissStart()
    {
        Owner.Service.Settings.GettingStartedDone = true;
        await Owner.Service.SaveSettingsAsync();
    }

    [RelayCommand] private Task StartPractice() => Owner.NewPortfolioAsync(practice: true);
    [RelayCommand] private Task StartReal() => Owner.NewPortfolioAsync(practice: false);
    [RelayCommand] private void OpenBasics() => Owner.Plan.OpenBasicsCommand.Execute(null);
    [RelayCommand] private void OpenNews(NewsRow? row) => Owner.News.OpenCommand.Execute(row);
}

/// <summary>Stocks → Watchlist: what you follow, with today's move, a month's line and the year's range.</summary>
public sealed partial class StocksWatchlistViewModel(StocksViewModel owner) : StocksSection(owner)
{
    public override string Key => "Watchlist";
    public override string Title => "Watchlist";
    public override string Glyph => Glyphs.View;
    public override string? Badge => Owner.Data?.Stocks.Count(s => s.IsWatched) is > 0 and var n ? n.ToString(CultureInfo.CurrentCulture) : null;

    /// <summary>"custom" (your order), "change", "name".</summary>
    [ObservableProperty] private string _sort = "custom";
    [ObservableProperty] private string _query = "";

    public ObservableCollection<StockRow> Rows { get; } = [];
    public bool IsEmpty => Owner.Data?.Stocks.Any(s => s.IsWatched) != true;
    public bool CanReorder => Sort == "custom" && Query.Trim().Length == 0;
    public IReadOnlyList<Choice<string>> Sorts { get; } = [new("custom", "Your order"), new("change", "Today's move"), new("name", "Name")];

    partial void OnSortChanged(string value) { if (Owner.Data != null) Refresh(Owner.Data); OnPropertyChanged(nameof(CanReorder)); }
    partial void OnQueryChanged(string value) { if (Owner.Data != null) Refresh(Owner.Data); OnPropertyChanged(nameof(CanReorder)); }

    [RelayCommand] private void SetSort(string? s) => Sort = s ?? "custom";

    public override void Refresh(StockData data)
    {
        var q = Query.Trim();
        IEnumerable<Stock> list = data.Watchlist;
        if (q.Length > 0) list = list.Where(s => s.Symbol.Contains(q, StringComparison.OrdinalIgnoreCase) || s.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                                 || s.Note.Contains(q, StringComparison.CurrentCultureIgnoreCase) || s.Tags.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        var rows = list.Select(s => new StockRow(s, data)).ToList();
        rows = Sort switch
        {
            "change" => rows.OrderByDescending(r => r.Change).ToList(),
            "name" => rows.OrderBy(r => r.Symbol, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => rows
        };
        Rows.Clear();
        foreach (var r in rows) Rows.Add(r);
        OnPropertyChanged(nameof(IsEmpty));
    }

    public override void OnNew() => _ = Owner.AddToWatchlistAsync();

    [RelayCommand] private Task Add() => Owner.AddToWatchlistAsync();
    [RelayCommand] private void Open(StockRow? row) => Owner.OpenStock(row?.Stock);
    [RelayCommand] private Task Buy(StockRow? row) => Owner.BuyAsync(row?.Stock);
    [RelayCommand] private Task Edit(StockRow? row) => Owner.EditStock(row?.Stock);
    [RelayCommand] private Task Remove(StockRow? row) => row == null ? Task.CompletedTask : Owner.RemoveStockAsync(row.Stock);

    /// <summary>Rows dragged into a new order (your order).</summary>
    [RelayCommand]
    private async Task Reorder(ReorderEventArgs? args)
    {
        if (!CanReorder) return;
        await Owner.Service.SaveOrderAsync(Rows.Select(r => r.Stock).ToList());
    }
}

/// <summary>Stocks → Holdings: what the active portfolio holds, what each is worth and made, and what was sold.</summary>
public sealed partial class StocksHoldingsViewModel(StocksViewModel owner) : StocksSection(owner)
{
    public override string Key => "Holdings";
    public override string Title => "Holdings";
    public override string Glyph => Glyphs.PieChart;

    public ObservableCollection<HoldingRow> Rows { get; } = [];
    public ObservableCollection<HoldingRow> Closed { get; } = [];
    [ObservableProperty] private IReadOnlyList<ChartSlice> _slices = [];
    [ObservableProperty] private IReadOnlyList<AllocationRow> _legend = [];
    [ObservableProperty] private string _centerText = "";
    [ObservableProperty] private string _valueText = "";
    [ObservableProperty] private string _costText = "";
    [ObservableProperty] private string _gainText = "";
    [ObservableProperty] private bool _isUp;
    [ObservableProperty] private bool _isDown;
    [ObservableProperty] private string _incomeText = "";
    [ObservableProperty] private string _limitText = "";
    [ObservableProperty] private string _portfolioName = "";

    public bool HasRows => Rows.Count > 0;
    public bool HasClosed => Closed.Count > 0;
    public bool HasPortfolio => Owner.Data?.Active != null;

    public override void Refresh(StockData data)
    {
        Rows.Clear();
        Closed.Clear();
        var p = data.Active;
        PortfolioName = p?.DisplayName ?? "";
        if (p != null)
        {
            var s = data.State(p);
            var (holdings, _) = StockMath.HoldingsValue(s, data.Book);
            var value = s.Cash + holdings;
            foreach (var r in s.Open.Select(x => new HoldingRow(x, data, value)).OrderByDescending(r => r.Value)) Rows.Add(r);
            foreach (var r in s.Closed.Select(x => new HoldingRow(x, data, value)).OrderByDescending(r => r.Position.LastTrade)) Closed.Add(r);
            var cost = s.Cost;
            var gain = holdings - cost;
            ValueText = data.Exact(holdings);
            CostText = $"cost {data.Exact(cost)}";
            GainText = data.Signed(Math.Round(gain, 2)) + (cost > 0 ? $" · {StockFormat.Pct(gain / cost)}" : "");
            IsUp = gain > 0;
            IsDown = gain < 0;
            IncomeText = string.Join(" · ", new[]
            {
                s.Realized != 0 ? $"sales {data.Signed(Math.Round(s.Realized, 2))}" : "",
                s.Dividends > 0 ? $"dividends {data.Money(s.Dividends)}" : "",
                s.Fees > 0 ? $"fees {data.Money(s.Fees)}" : ""
            }.Where(x => x.Length > 0));
            var (slices, legend) = StockCharts.Allocation(s, data);
            Slices = slices;
            Legend = legend;
            CenterText = data.Money(value);
        }
        var limit = data.Settings.MaxPositionPercent;
        LimitText = limit > 0 ? $"Your limit: {limit:0}% of the portfolio in one stock (Plan)" : "";
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(HasClosed));
        OnPropertyChanged(nameof(HasPortfolio));
    }

    [RelayCommand] private void Open(HoldingRow? row) => Owner.OpenStock(row?.Stock);
    [RelayCommand] private Task Buy(HoldingRow? row) => Owner.BuyAsync(row?.Stock);
    [RelayCommand] private Task Sell(HoldingRow? row) => Owner.SellAsync(row?.Stock);
}

/// <summary>Stocks → Trades: everything that happened in the active portfolio, by month, with the year's sums (for taxes).</summary>
public sealed partial class StocksTradesViewModel(StocksViewModel owner) : StocksSection(owner)
{
    public override string Key => "Trades";
    public override string Title => "Trades";
    public override string Glyph => Glyphs.List;

    /// <summary>"all", "buys", "sells", "income", "cash".</summary>
    [ObservableProperty] private string _kind = "all";
    [ObservableProperty] private int _stockId;
    [ObservableProperty] private int _year;
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private IReadOnlyList<MoneyStat> _tiles = [];
    [ObservableProperty] private string _portfolioName = "";
    [ObservableProperty] private string _countText = "";
    private bool _quiet;

    public ObservableCollection<TradeMonth> Months { get; } = [];
    public ObservableCollection<Choice<int>> StockChoices { get; } = [];
    public ObservableCollection<Choice<int>> YearChoices { get; } = [];
    public IReadOnlyList<Choice<string>> Kinds { get; } = [new("all", "Everything"), new("buys", "Buys"), new("sells", "Sales"), new("income", "Dividends"), new("cash", "Money in and out")];
    public bool IsEmpty => Months.Count == 0;
    public bool IsFiltered => Kind != "all" || StockId != 0 || Year != 0 || Query.Trim().Length > 0;

    partial void OnKindChanged(string value) => Apply();
    partial void OnStockIdChanged(int value) => Apply();
    partial void OnYearChanged(int value) => Apply();
    partial void OnQueryChanged(string value) => Apply();

    [RelayCommand] private void SetKind(string? k) => Kind = k ?? "all";

    [RelayCommand]
    private void ClearFilters()
    {
        _quiet = true;
        Kind = "all";
        StockId = 0;
        Year = 0;
        Query = "";
        _quiet = false;
        Apply();
    }

    public override void Refresh(StockData data)
    {
        _quiet = true;
        var p = data.Active;
        PortfolioName = p?.DisplayName ?? "";
        var trades = p == null ? [] : data.TradesOf(p).ToList();
        StockChoices.Clear();
        StockChoices.Add(new Choice<int>(0, "Every stock"));
        foreach (var s in trades.Where(t => t.StockId != null).Select(t => t.StockId!.Value).Distinct().Select(id => data.StockById.GetValueOrDefault(id)).Where(s => s != null)
                     .OrderBy(s => s!.Symbol, StringComparer.OrdinalIgnoreCase))
            StockChoices.Add(new Choice<int>(s!.Id, $"{s.Symbol} · {s.DisplayName}"));
        YearChoices.Clear();
        YearChoices.Add(new Choice<int>(0, "Every year"));
        foreach (var y in trades.Select(t => t.Date.Year).Distinct().OrderByDescending(y => y)) YearChoices.Add(new Choice<int>(y, y.ToString(CultureInfo.CurrentCulture)));
        OnPropertyChanged(nameof(StockId));
        OnPropertyChanged(nameof(Year));
        _quiet = false;
        Apply();
    }

    private void Apply()
    {
        if (_quiet || Owner.Data is not { } data) return;
        Months.Clear();
        var p = data.Active;
        if (p == null) { Tiles = []; CountText = ""; OnPropertyChanged(nameof(IsEmpty)); return; }
        var state = data.State(p);
        IEnumerable<StockTrade> list = data.TradesOf(p);
        list = Kind switch
        {
            "buys" => list.Where(t => t.Kind == StockTradeKind.Buy),
            "sells" => list.Where(t => t.Kind == StockTradeKind.Sell),
            "income" => list.Where(t => t.Kind is StockTradeKind.Dividend or StockTradeKind.Interest),
            "cash" => list.Where(t => t.Kind is StockTradeKind.Deposit or StockTradeKind.Withdrawal or StockTradeKind.Fee),
            _ => list
        };
        if (StockId != 0) list = list.Where(t => t.StockId == StockId);
        if (Year != 0) list = list.Where(t => t.Date.Year == Year);
        var q = Query.Trim();
        if (q.Length > 0)
            list = list.Where(t => t.Note.Contains(q, StringComparison.CurrentCultureIgnoreCase) || t.Tags.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                   || (t.StockId is int id && data.StockById.GetValueOrDefault(id) is { } s
                                       && (s.Symbol.Contains(q, StringComparison.OrdinalIgnoreCase) || s.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase))));
        var matched = list.ToList();
        foreach (var month in matched.GroupBy(t => new DateTime(t.Date.Year, t.Date.Month, 1)).OrderByDescending(g => g.Key))
        {
            var rows = month.Select(t => new TradeRow(t, data, state)).ToList();
            var bought = month.Where(t => t.Kind == StockTradeKind.Buy).Sum(t => t.Total);
            var sold = month.Where(t => t.Kind == StockTradeKind.Sell).Sum(t => t.Total);
            var text = string.Join(" · ", new[] { bought > 0 ? $"bought {data.Money(bought)}" : "", sold > 0 ? $"sold {data.Money(sold)}" : "" }.Where(x => x.Length > 0));
            Months.Add(new TradeMonth(month.Key.ToString("MMMM yyyy", CultureInfo.CurrentCulture), rows, text));
        }
        CountText = matched.Count == 1 ? "1 trade" : $"{matched.Count} trades";
        // The sums of the year chosen (or of everything): what you'd need for a tax return.
        var scope = data.TradesOf(p).Where(t => Year == 0 || t.Date.Year == Year).ToList();
        decimal realized = scope.Where(t => t.Kind == StockTradeKind.Sell).Sum(t => state.RealizedByTrade.GetValueOrDefault(t.Id));
        decimal income = scope.Where(t => t.Kind is StockTradeKind.Dividend or StockTradeKind.Interest).Sum(t => t.Total);
        decimal fees = scope.Where(t => t.Kind == StockTradeKind.Fee).Sum(t => t.Total) + scope.Where(t => t.Kind is StockTradeKind.Buy or StockTradeKind.Sell).Sum(t => t.Fee);
        decimal moneyIn = scope.Where(t => t.Kind == StockTradeKind.Deposit).Sum(t => t.Total), moneyOut = scope.Where(t => t.Kind == StockTradeKind.Withdrawal).Sum(t => t.Total);
        var when = Year == 0 ? "so far" : $"in {Year}";
        int sales = scope.Count(t => t.Kind == StockTradeKind.Sell), payments = scope.Count(t => t.Kind is StockTradeKind.Dividend or StockTradeKind.Interest);
        Tiles =
        [
            new MoneyStat("Made on sales", data.Signed(Math.Round(realized, 2)), $"{sales} sale{(sales == 1 ? "" : "s")} {when}", Math.Sign(realized)),
            new MoneyStat("Dividends and interest", data.Exact(income), $"{payments} payment{(payments == 1 ? "" : "s")} {when}", income > 0 ? 1 : 0),
            new MoneyStat("Fees", data.Exact(fees), "commissions and account fees"),
            new MoneyStat("Money in, less out", data.Signed(moneyIn - moneyOut), $"{data.Money(moneyIn)} in · {data.Money(moneyOut)} out"),
        ];
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsFiltered));
    }

    public override void OnNew() => _ = Owner.BuyAsync(null);

    [RelayCommand] private Task Open(TradeRow? row) => row == null ? Task.CompletedTask : Owner.EditTradeAsync(row.Trade);
    [RelayCommand] private Task Delete(TradeRow? row) => row == null ? Task.CompletedTask : Owner.DeleteTradeAsync(row.Trade);

    [RelayCommand]
    private async Task Export()
    {
        if (Owner.Data is not { } data || data.Active is not { } p) return;
        var dialog = new SaveFileDialog { Filter = "CSV file|*.csv", FileName = $"{p.DisplayName} trades {DateTime.Today:yyyy-MM-dd}.csv" };
        if (dialog.ShowDialog() != true) return;
        var state = data.State(p);
        var sb = new StringBuilder();
        sb.AppendLine("Date,Kind,Symbol,Name,Shares,Price,StockCurrency,Rate,Fee,Total,Currency,Realized,Note");
        static string Q(string s) => s.IndexOfAny([',', '"', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        string N(decimal v) => v.ToString(CultureInfo.InvariantCulture);
        foreach (var t in data.TradesOf(p).OrderBy(t => t.Date).ThenBy(t => t.Id))
        {
            var s = t.StockId is int id ? data.StockById.GetValueOrDefault(id) : null;
            sb.AppendLine(string.Join(",", t.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StockTrade.KindName(t.Kind), Q(s?.Symbol ?? ""), Q(s?.Name ?? ""),
                t.Quantity == 0 ? "" : N(t.Quantity), t.Price == 0 ? "" : N(t.Price), s?.Currency ?? "", N(t.Fx), N(t.Fee), N(t.Total), data.Currency,
                state.RealizedByTrade.TryGetValue(t.Id, out var r) ? N(Math.Round(r, 2)) : "", Q(t.Note)));
        }
        await File.WriteAllTextAsync(dialog.FileName, sb.ToString(), new UTF8Encoding(true));
        Owner.Toasts.Success("Exported");
    }
}

/// <summary>A market news feed with its switch.</summary>
public sealed partial class MarketFeedRow : ObservableObject
{
    private readonly StocksNewsViewModel _owner;
    private bool _quiet = true;

    public MarketFeedRow(StocksNewsViewModel owner, MarketFeed feed)
    {
        _owner = owner;
        Feed = feed;
        IsOn = feed.On;
        _quiet = false;
    }

    public MarketFeed Feed { get; }
    public string Title => Feed.Title;
    public string Host => Uri.TryCreate(Feed.Url, UriKind.Absolute, out var u) ? u.Host : Feed.Url;
    [ObservableProperty] private bool _isOn;

    partial void OnIsOnChanged(bool value)
    {
        if (_quiet) return;
        Feed.On = value;
        _ = _owner.SaveFeedsAsync();
    }
}

/// <summary>Stocks → News: headlines about what you follow and own, and from the market feeds you pick.</summary>
public sealed partial class StocksNewsViewModel(StocksViewModel owner) : StocksSection(owner)
{
    public override string Key => "News";
    public override string Title => "News";
    public override string Glyph => Glyphs.Feed;
    public override string? Badge => Owner.Data?.UnreadNews is > 0 and var n ? (n > 99 ? "99+" : n.ToString(CultureInfo.CurrentCulture)) : null;

    /// <summary>"all", "mine" (your stocks), "market", "starred".</summary>
    [ObservableProperty] private string _filter = "all";
    [ObservableProperty] private int _stockId;
    [ObservableProperty] private bool _unreadOnly;
    [ObservableProperty] private bool _isRefreshing;
    [ObservableProperty] private bool _showSources;

    public ObservableCollection<NewsRow> Rows { get; } = [];
    public ObservableCollection<Choice<int>> StockChoices { get; } = [];
    public ObservableCollection<MarketFeedRow> Feeds { get; } = [];
    public ObservableCollection<MarketFeed> Suggestions { get; } = [];
    public IReadOnlyList<Choice<string>> Filters { get; } = [new("all", "Everything"), new("mine", "My stocks"), new("market", "Market"), new("starred", "Starred")];
    public bool IsEmpty => Rows.Count == 0;
    public bool HasSuggestions => Suggestions.Count > 0;
    public bool NewsPerStock
    {
        get => Owner.Service.Settings.NewsPerStock;
        set
        {
            if (Owner.Service.Settings.NewsPerStock == value) return;
            Owner.Service.Settings.NewsPerStock = value;
            OnPropertyChanged();
            _ = Owner.Service.SaveSettingsAsync();
        }
    }

    private bool _quiet;
    partial void OnFilterChanged(string value) => Apply();
    partial void OnStockIdChanged(int value) => Apply();
    partial void OnUnreadOnlyChanged(bool value) => Apply();

    [RelayCommand] private void SetFilter(string? f) => Filter = f ?? "all";
    [RelayCommand] private void ToggleSources() => ShowSources = !ShowSources;

    public override void Refresh(StockData data)
    {
        _quiet = true;
        StockChoices.Clear();
        StockChoices.Add(new Choice<int>(0, "Every stock"));
        foreach (var s in data.Stocks.Where(s => data.News.Any(n => n.StockId == s.Id)).OrderBy(s => s.Symbol, StringComparer.OrdinalIgnoreCase))
            StockChoices.Add(new Choice<int>(s.Id, $"{s.Symbol} · {s.DisplayName}"));
        OnPropertyChanged(nameof(StockId));
        Feeds.Clear();
        foreach (var f in data.Settings.MarketFeeds) Feeds.Add(new MarketFeedRow(this, f));
        Suggestions.Clear();
        foreach (var f in StockSettings.SuggestedFeeds.Where(f => data.Settings.MarketFeeds.All(m => !string.Equals(m.Url, f.Url, StringComparison.OrdinalIgnoreCase)))) Suggestions.Add(f);
        OnPropertyChanged(nameof(HasSuggestions));
        OnPropertyChanged(nameof(NewsPerStock));
        _quiet = false;
        Apply();
    }

    private void Apply()
    {
        if (_quiet || Owner.Data is not { } data) return;
        IEnumerable<StockNewsItem> list = data.News;
        list = Filter switch
        {
            "mine" => list.Where(n => n.StockId != null),
            "market" => list.Where(n => n.StockId == null),
            "starred" => list.Where(n => n.IsStarred),
            _ => list
        };
        if (StockId != 0) list = list.Where(n => n.StockId == StockId);
        if (UnreadOnly) list = list.Where(n => !n.IsRead);
        Rows.Clear();
        // One row per headline (the same story from two feeds once).
        foreach (var n in list.GroupBy(n => n.Link.Length > 0 ? n.Link : n.Title).Select(g => g.First()).Take(300))
            Rows.Add(new NewsRow(n, n.StockId is int id ? data.StockById.GetValueOrDefault(id) : null));
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private async Task Open(NewsRow? row)
    {
        if (row == null) return;
        if (row.Item.Link.Length > 0) UiCommands.OpenUrl.Execute(row.Item.Link);
        await Owner.Service.MarkReadAsync([row.Item]);
    }

    [RelayCommand]
    private async Task Star(NewsRow? row)
    {
        if (row != null) await Owner.Service.StarAsync(row.Item, !row.Item.IsStarred);
    }

    [RelayCommand]
    private async Task MarkAllRead()
    {
        var unread = Rows.Where(r => r.IsUnread).Select(r => r.Item).ToList();
        if (unread.Count == 0) return;
        await Owner.Service.MarkReadAsync(unread);
        Owner.Toasts.Show($"{unread.Count} marked read", ToastKind.Info, "Undo", async () => await Owner.Service.MarkReadAsync(unread, read: false), durationMs: 5000);
    }

    [RelayCommand]
    private async Task Refresh()
    {
        if (!Owner.Service.IsOnline) { Owner.Toasts.Info(Owner.Service.StatusText()); return; }
        IsRefreshing = true;
        try
        {
            var added = await Owner.Service.RefreshNewsAsync(force: true);
            Owner.Toasts.Info(added == 0 ? "Nothing new" : $"{added} new headline{(added == 1 ? "" : "s")}");
        }
        finally { IsRefreshing = false; }
    }

    public Task SaveFeedsAsync() => Owner.Service.SaveSettingsAsync();

    [RelayCommand]
    private async Task AddFeed()
    {
        var url = await Owner.Dialogs.PromptAsync("Add a news feed", "The address of an RSS or Atom feed (or a site that has one).", "", "https://…", "Add");
        if (string.IsNullOrWhiteSpace(url)) return;
        var u = url.Trim();
        if (!u.Contains("://")) u = "https://" + u;
        var parsed = await Owner.Service.Market.FeedAsync(u);
        if (parsed == null) { Owner.Toasts.Warning("No feed found at that address"); return; }
        Owner.Service.Settings.MarketFeeds.Add(new MarketFeed { Title = parsed.Title.Length > 0 ? parsed.Title : new Uri(u).Host, Url = u });
        await Owner.Service.SaveSettingsAsync();
        await Owner.Service.RefreshNewsAsync(force: true);
    }

    [RelayCommand]
    private async Task AddSuggested(MarketFeed? feed)
    {
        if (feed == null) return;
        Owner.Service.Settings.MarketFeeds.Add(new MarketFeed { Title = feed.Title, Url = feed.Url });
        await Owner.Service.SaveSettingsAsync();
        await Owner.Service.RefreshNewsAsync(force: true);
    }

    [RelayCommand]
    private async Task RemoveFeed(MarketFeedRow? row)
    {
        if (row == null) return;
        Owner.Service.Settings.MarketFeeds.Remove(row.Feed);
        await Owner.Service.SaveSettingsAsync();
    }
}

/// <summary>One of your rules (editable in place).</summary>
public sealed partial class RuleItem(string text) : ObservableObject
{
    [ObservableProperty] private string _text = text;
}

/// <summary>A check from Money for a healthy start (an emergency fund, no expensive debt…).</summary>
public sealed record HealthCheck(string Title, string Detail, int State)
{
    public bool IsGood => State > 0;
    public bool IsBad => State < 0;
    public string Glyph => State > 0 ? Glyphs.CheckFilled : State < 0 ? Glyphs.Warning : Glyphs.Info;
}

/// <summary>A place to learn more.</summary>
public sealed record LearnLink(string Title, string Detail, string Url);

/// <summary>A portfolio in Plan, with where its money goes.</summary>
public sealed record PortfolioRow(StockPortfolio Portfolio, string Detail)
{
    public string Name => Portfolio.DisplayName + (Portfolio.IsArchived ? " (archived)" : "");
    public string Glyph => Portfolio.Glyph;
    public string Color => Portfolio.Color;
}

/// <summary>
/// Stocks → Plan: your rules (shown as a checklist before a real buy), the limit for one stock, how often prices update,
/// your portfolios, a few checks from Money before investing, and where to learn the basics.
/// </summary>
public sealed partial class StocksPlanViewModel(StocksViewModel owner) : StocksSection(owner)
{
    public override string Key => "Plan";
    public override string Title => "Plan and rules";
    public override string Glyph => Glyphs.Checklist;

    public ObservableCollection<RuleItem> Rules { get; } = [];
    public ObservableCollection<PortfolioRow> Portfolios { get; } = [];
    public ObservableCollection<HealthCheck> Checks { get; } = [];
    private bool _quiet;

    [ObservableProperty] private bool _checklistBeforeBuy;
    [ObservableProperty] private string _maxPositionText = "";
    [ObservableProperty] private int _quoteMinutes;

    public IReadOnlyList<Choice<int>> QuoteChoices { get; } = [new(5, "Every 5 minutes"), new(15, "Every 15 minutes"), new(30, "Every 30 minutes"), new(60, "Every hour"), new(240, "Every 4 hours")];

    public IReadOnlyList<LearnLink> Links { get; } =
    [
        new("Introduction to investing", "Investor.gov (the US regulator): stocks, funds, risk, fees, fraud warnings", "https://www.investor.gov/introduction-investing"),
        new("Getting started", "Bogleheads wiki: a plain plan — save first, low-cost index funds, stay the course", "https://www.bogleheads.org/wiki/Getting_started"),
        new("Investing for beginners", "Investopedia: terms and how-tos, explained one at a time", "https://www.investopedia.com/investing-4427685"),
    ];

    public bool HasChecks => Checks.Count > 0;

    public override void Refresh(StockData data)
    {
        _quiet = true;
        var s = data.Settings;
        Rules.Clear();
        foreach (var r in s.Rules) Rules.Add(new RuleItem(r));
        ChecklistBeforeBuy = s.ChecklistBeforeBuy;
        MaxPositionText = s.MaxPositionPercent > 0 ? s.MaxPositionPercent.ToString("0.#", CultureInfo.CurrentCulture) : "";
        QuoteMinutes = s.QuoteMinutes;
        Portfolios.Clear();
        foreach (var p in data.Portfolios)
        {
            var (value, _) = data.Value(p);
            var detail = p.IsPractice ? $"Practice · started with {data.Money(p.StartingCash)} · worth {data.Money(value)}"
                : p.IsLinked ? $"Real money · in Money as {data.AccountNames.GetValueOrDefault(p.MoneyAccountId!.Value, "an account")} · worth {data.Money(value)}"
                : $"Real money · not in Money · worth {data.Money(value)}";
            Portfolios.Add(new PortfolioRow(p, detail));
        }
        _quiet = false;
        _ = LoadChecksAsync();
    }

    partial void OnChecklistBeforeBuyChanged(bool value) => Save();
    partial void OnQuoteMinutesChanged(int value) => Save();

    partial void OnMaxPositionTextChanged(string value)
    {
        if (_quiet) return;
        if (value.Trim().Length == 0 || (Amounts.Parse(value) is { } v && v >= 0 && v <= 100)) Save();
    }

    private void Save()
    {
        if (_quiet) return;
        var s = Owner.Service.Settings;
        s.ChecklistBeforeBuy = ChecklistBeforeBuy;
        s.MaxPositionPercent = Amounts.Parse(MaxPositionText) is { } v && v > 0 && v <= 100 ? (double)v : 0;
        s.QuoteMinutes = QuoteMinutes is >= 5 and <= 240 ? QuoteMinutes : 15;
        s.Rules = Rules.Select(r => r.Text.Trim()).Where(t => t.Length > 0).ToList();
        _ = Owner.Service.SaveSettingsAsync();
    }

    [RelayCommand] private void SaveRules() => Save();

    [RelayCommand]
    private void AddRule()
    {
        Rules.Add(new RuleItem(""));
    }

    [RelayCommand]
    private void RemoveRule(RuleItem? rule)
    {
        if (rule == null) return;
        Rules.Remove(rule);
        Save();
    }

    [RelayCommand]
    private void ResetRules()
    {
        Rules.Clear();
        foreach (var r in StockSettings.StarterRules) Rules.Add(new RuleItem(r));
        Save();
    }

    [RelayCommand] private Task NewPortfolio() => Owner.NewPortfolioAsync(practice: false);
    [RelayCommand] private Task NewPractice() => Owner.NewPortfolioAsync(practice: true);
    [RelayCommand] private Task EditPortfolio(PortfolioRow? row) => Owner.EditPortfolio(row?.Portfolio);
    [RelayCommand] private void OpenLink(LearnLink? link) { if (link != null) UiCommands.OpenUrl.Execute(link.Url); }
    [RelayCommand] private void OpenMoney() => Owner.Navigator.NavigateTo("Money", new MoneyTarget("Setup", "links"));

    /// <summary>The "Stock market basics" sheet in Cheat sheets (made from the template the first time).</summary>
    [RelayCommand] private void OpenBasics() => Owner.Navigator.NavigateTo("Cheats", "template:stocks");

    /// <summary>
    /// Checks from Money that most guides put before investing: an emergency fund, no expensive debt, no card balance, spending
    /// less than you earn. Nothing is decided for you — they're there to look at.
    /// </summary>
    private async Task LoadChecksAsync()
    {
        LedgerData data;
        try { data = await Owner.Ledger.LoadAsync(); }
        catch { return; }
        Checks.Clear();
        if (data.Accounts.Count == 0 || data.Entries.Count == 0)
        {
            Checks.Add(new HealthCheck("Your money first", "With your accounts and spending in Money, this shows whether you have an emergency fund and expensive debt to deal with before investing.", 0));
            OnPropertyChanged(nameof(HasChecks));
            return;
        }
        var balances = data.Balances();
        var start = data.MonthStart(DateTime.Today);
        decimal spent = 0, earned = 0;
        int months = 0;
        for (int i = 1; i <= 3; i++)
        {
            var m = start.AddMonths(-i);
            if (m.AddMonths(1) <= data.Entries.Min(e => e.Date)) break;
            var (o, inc) = data.Flow(m, m.AddMonths(1).AddDays(-1));
            spent += o;
            earned += inc;
            months++;
        }
        var monthly = months > 0 ? spent / months : 0;
        var ready = data.OpenAccounts.Where(a => !a.ExcludeFromTotals && a.Type is MoneyAccountType.Cash or MoneyAccountType.Checking or MoneyAccountType.Savings)
            .Sum(a => balances.GetValueOrDefault(a.Id));
        if (monthly > 0)
        {
            var cover = ready / monthly;
            Checks.Add(cover >= 3
                ? new HealthCheck("An emergency fund", $"Cash and savings of {data.Money(ready)} cover about {cover:0.#} months of spending ({data.Money(monthly)} a month).", 1)
                : new HealthCheck("An emergency fund", $"Cash and savings of {data.Money(ready)} cover about {cover:0.#} months of spending. Most guides suggest three to six months put aside before investing.", -1));
        }
        var expensive = data.Loans.Where(l => l.Status == LoanStatus.Active && !l.IsLentOut && l.Rate >= 7).ToList();
        Checks.Add(expensive.Count == 0
            ? new HealthCheck("No expensive debt", "No loan above 7% a year. Paying off a dear loan is a sure return that investing rarely beats.", 1)
            : new HealthCheck("Expensive debt", $"{string.Join(", ", expensive.Select(l => $"{l.Name} at {l.Rate.ToString("0.#", CultureInfo.CurrentCulture)}%"))}: paying it off first is a sure return.", -1));
        var cards = data.OpenAccounts.Where(a => a.Type == MoneyAccountType.CreditCard && balances.GetValueOrDefault(a.Id) < -1).ToList();
        if (cards.Count > 0)
            Checks.Add(new HealthCheck("A card balance", $"{string.Join(", ", cards.Select(a => $"{a.Name} {data.Money(-balances.GetValueOrDefault(a.Id))}"))} — card interest usually costs far more than shares earn.", -1));
        if (months > 0 && (spent > 0 || earned > 0))
        {
            var span = months == 1 ? "month" : $"{months} months";
            Checks.Add(Math.Round(earned - spent, 2) switch
            {
                > 0 => new HealthCheck("Spending less than you earn", $"The last {span}: {data.Money(earned - spent)} more came in than went out.", 1),
                < 0 => new HealthCheck("Spending more than you earn", $"The last {span}: {data.Money(spent - earned)} more went out than came in. Investing works with money left over.", -1),
                _ => new HealthCheck("Nothing left over", $"The last {span}: as much went out as came in. Investing works with money left over.", 0),
            });
        }
        OnPropertyChanged(nameof(HasChecks));
    }
}
