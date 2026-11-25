using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>Stocks at a glance: the portfolio shown in Stocks — what it's worth and today's move — and what moves most today.</summary>
public sealed partial class StocksWidget : WidgetViewModel
{
    public StocksWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "stocks";
    public override string Title => "Stocks";
    public override string Glyph => Glyphs.Market;
    public override string ActionText => "Open";
    public override string ActionPage => "Stocks";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 4;

    public ObservableCollection<StockRow> Items { get; } = [];
    [ObservableProperty] private string _portfolioName = "";
    [ObservableProperty] private string _valueText = "";
    [ObservableProperty] private string _dayText = "";
    [ObservableProperty] private bool _dayUp;
    [ObservableProperty] private bool _dayDown;
    [ObservableProperty] private bool _hasPortfolio;
    [ObservableProperty] private string _updatedText = "";

    public override void Update(DashboardData data)
    {
        Items.Clear();
        if (data.Stocks is not { } s)
        {
            IsEmpty = true;
            return;
        }
        var p = s.Active;
        HasPortfolio = p != null;
        if (p != null)
        {
            var (value, _) = s.Value(p);
            var day = StockMath.DayChange(s.State(p), s.Book);
            PortfolioName = p.DisplayName + (p.IsPractice ? " · practice" : "");
            ValueText = s.Exact(value);
            DayText = day == 0 ? "no change today" : $"{s.Signed(day)} today" + (value - day > 0 ? $" ({StockFormat.Pct(day / (value - day))})" : "");
            DayUp = day > 0;
            DayDown = day < 0;
        }
        foreach (var stock in s.Stocks.Where(x => (x.IsWatched || s.IsHeld(x.Id)) && x.Quote is { PreviousClose: > 0 })
                     .OrderByDescending(x => Math.Abs(x.Quote!.ChangeShare)).Take(Capacity))
            Items.Add(new StockRow(stock, s));
        UpdatedText = s.UpdatedAt is { } at ? "prices " + Format.Relative(at) : "";
        IsEmpty = p == null && Items.Count == 0;
    }

    [RelayCommand]
    private void Open(StockRow? row)
    {
        if (row != null) Owner.Navigator.NavigateTo("Stocks", new StockTarget("", row.Stock.Id));
    }

    [RelayCommand] private void Start() => Owner.Navigator.NavigateTo("Stocks", "Overview");
}
