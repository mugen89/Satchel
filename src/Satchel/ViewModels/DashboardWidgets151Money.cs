using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

// ===== 1.5.1: Money on the dashboard — subscriptions, net worth, savings goals, budgets =====

/// <summary>A subscription on the dashboard: when it renews next and what it costs.</summary>
public sealed record SubscriptionRow(Subscription Item, byte[]? Logo, string? LogoGlyph)
{
    public string Name => Item.Name;
    public string Color => Item.Color;
    public string PriceText => Item.AmountDisplay + Per(Item);
    public bool IsOverdue => Item.IsOverdue;
    public bool IsDueSoon => Item.IsDueSoon && !Item.IsOverdue;
    public bool AutoPay => Item.AutoPay;

    public string WhenText => Item.DaysUntilDue switch
    {
        < -1 => $"{-Item.DaysUntilDue} days overdue",
        -1 => "1 day overdue",
        0 => "Renews today",
        1 => "Renews tomorrow",
        _ => "Renews " + Format.FriendlyDay(Item.NextDue)
    };

    /// <summary>" / mo", " / yr"… after the price.</summary>
    public static string Per(Subscription s) => s.Cycle switch
    {
        BillingCycle.Weekly => " / wk",
        BillingCycle.Monthly => " / mo",
        BillingCycle.Quarterly => " / 3 mo",
        BillingCycle.HalfYearly => " / 6 mo",
        BillingCycle.Yearly => " / yr",
        BillingCycle.EveryNDays => $" / {s.CycleDays} d",
        _ => ""
    };
}

/// <summary>
/// Subscriptions (Money → Bills &amp; subscriptions, the ones that cost the same every time): what they cost a month and a year,
/// what kind of thing the money goes to, and which renew next.
/// </summary>
public sealed partial class SubscriptionsWidget : WidgetViewModel
{
    public SubscriptionsWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "subscriptions";
    public override string Title => "Subscriptions";
    public override string Glyph => Glyphs.Repeat;
    public override string ActionText => "All";
    public override string ActionPage => "Money";
    public override object ActionParameter => "Bills";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 5;

    public ObservableCollection<SubscriptionRow> Items { get; } = [];
    /// <summary>Monthly cost per kind (Streaming, Software…), main currency.</summary>
    public ObservableCollection<ChartSlice> Slices { get; } = [];

    [ObservableProperty] private string _monthlyText = "";
    [ObservableProperty] private string _yearlyText = "";
    [ObservableProperty] private string _countText = "";
    [ObservableProperty] private string _otherText = "";
    [ObservableProperty] private string _soonText = "";

    public bool HasOther => OtherText.Length > 0;
    public bool HasSlices => Slices.Count > 1;

    public override object? Load(AppDbContext db, DashboardData data) =>
        db.Subscriptions.Where(s => s.IsActive && s.Kind == MoneyKind.Subscription).ToList();

    public override void Update(DashboardData data)
    {
        Items.Clear();
        Slices.Clear();
        var list = data.Get<List<Subscription>>(Key) ?? [];
        if (list.Count == 0)
        {
            OtherText = SoonText = "";
            Raise();
            IsEmpty = true;
            return;
        }
        var main = Owner.Settings.Current.Currency;
        // Totals per currency, yours first (no conversion — the same as Money → Bills).
        var totals = list.Where(s => s.Cycle != BillingCycle.Once).GroupBy(s => s.Currency)
            .OrderByDescending(g => string.Equals(g.Key, main, StringComparison.OrdinalIgnoreCase)).ThenByDescending(g => g.Sum(s => s.MonthlyCost)).ToList();
        var first = totals.FirstOrDefault();
        var currency = first?.Key ?? main;
        MonthlyText = Subscription.FormatMoney(Math.Round(first?.Sum(s => s.MonthlyCost) ?? 0, 2), currency);
        YearlyText = Subscription.FormatMoney(Math.Round(first?.Sum(s => s.YearlyCost) ?? 0, 0), currency) + " a year";
        OtherText = string.Join(" · ", totals.Skip(1).Select(g => "+ " + Subscription.FormatMoney(Math.Round(g.Sum(s => s.MonthlyCost), 2), g.Key) + " a month"));
        CountText = list.Count == 1 ? "1 subscription" : $"{list.Count} subscriptions";
        int week = list.Count(s => s.DaysUntilDue is >= 0 and < 7);
        int overdue = list.Count(s => s.IsOverdue);
        SoonText = overdue > 0 ? $"{overdue} overdue" : week == 0 ? "" : week == 1 ? "1 renews this week" : $"{week} renew this week";

        // What kind of thing the money goes to: five slots, the rest folds into "Other".
        var byKind = list.Where(s => s.Cycle != BillingCycle.Once && string.Equals(s.Currency, currency, StringComparison.OrdinalIgnoreCase))
            .GroupBy(s => string.IsNullOrWhiteSpace(s.Category) ? "Other" : s.Category.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .Select(g => (Name: g.Key, Monthly: g.Sum(s => s.MonthlyCost))).Where(x => x.Monthly > 0).OrderByDescending(x => x.Monthly).ToList();
        int slot = 0;
        foreach (var (name, monthly) in byKind.Where(x => x.Name != "Other").Take(5))
            Slices.Add(new ChartSlice(name, (double)monthly, slot++, Subscription.FormatMoney(Math.Round(monthly, 2), currency) + " a month"));
        var rest = byKind.Sum(x => x.Monthly) - Slices.Sum(s => (decimal)s.Value);
        if (rest > 0.004m) Slices.Add(new ChartSlice("Other", (double)rest, -1, Subscription.FormatMoney(Math.Round(rest, 2), currency) + " a month"));

        // The vault login's picture as the logo, when one is linked.
        var profiles = data.Profiles.ToDictionary(p => p.Id);
        foreach (var s in list.OrderBy(s => s.NextDue).ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).Take(Capacity))
        {
            var p = s.VaultProfileId is int id && profiles.TryGetValue(id, out var profile) ? profile : null;
            Items.Add(new SubscriptionRow(s, p?.Image, p?.Icon is { Length: > 0 } icon ? icon : null));
        }
        Raise();
        IsEmpty = false;
    }

    private void Raise()
    {
        OnPropertyChanged(nameof(HasOther));
        OnPropertyChanged(nameof(HasSlices));
    }

    [RelayCommand]
    private void Open(SubscriptionRow? row)
    {
        if (row != null) Owner.Navigator.NavigateTo("Money", row.Item.Id);
    }

    [RelayCommand] private void Add() => Owner.Navigator.NavigateTo("Money", "new");
}

/// <summary>Net worth: everything in the accounts, minus what you owe, plus what you're owed — with how it went over six months.</summary>
public sealed partial class NetWorthWidget : WidgetViewModel
{
    public NetWorthWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "networth";
    public override string Title => "Net worth";
    public override string Glyph => Glyphs.Bank;
    public override string ActionText => "Accounts";
    public override string ActionPage => "Money";
    public override object ActionParameter => "Accounts";
    public override bool NeedsLedger => true;
    protected override int DefaultCapacity => 5;

    public ObservableCollection<AccountTile> Items { get; } = [];
    [ObservableProperty] private string _netWorthText = "";
    [ObservableProperty] private string _changeText = "";
    [ObservableProperty] private bool _changeUp;
    [ObservableProperty] private bool _changeDown;
    [ObservableProperty] private string _detailText = "";
    [ObservableProperty] private IReadOnlyList<double> _trend = [];

    public override void Update(DashboardData data)
    {
        Items.Clear();
        if (data.Money is not { } d || !d.OpenAccounts.Any())
        {
            IsEmpty = true;
            return;
        }
        var balances = d.Balances();
        NetWorthText = d.Exact(d.NetWorth(balances));
        var assets = d.Assets(balances);
        var (debt, lent) = d.LoanPosition();
        var parts = new List<string> { $"{d.Money(assets)} in the accounts" };
        if (debt > 0) parts.Add($"{d.Money(debt)} owed");
        if (lent > 0) parts.Add($"{d.Money(lent)} lent out");
        DetailText = string.Join(" · ", parts);
        // The accounts' total at the end of each of the last six (financial) months, then today.
        var start = d.MonthStart(DateTime.Today);
        var points = new List<double>();
        for (int i = 5; i >= 0; i--) points.Add((double)AssetsAt(d, start.AddMonths(-i).AddDays(-1)));
        points.Add((double)assets);
        Trend = points;
        var change = assets - AssetsAt(d, start.AddDays(-1));
        ChangeText = change == 0 ? $"no change since {Format.Date(start)}" : $"{Amounts.Signed(change, d.Currency)} since {Format.Date(start)}";
        ChangeUp = change > 0;
        ChangeDown = change < 0;
        foreach (var a in d.OpenAccounts.Take(Capacity)) Items.Add(MoneyViewModel.Tile(a, balances.GetValueOrDefault(a.Id), d));
        IsEmpty = false;
    }

    /// <summary>What the counted accounts held at the end of a day (an account counts from the day it was opened).</summary>
    public static decimal AssetsAt(LedgerData d, DateTime day)
    {
        var counted = d.Accounts.Where(a => !a.ExcludeFromTotals && a.OpeningDate.Date <= day.Date).Select(a => a.Id).ToHashSet();
        decimal total = d.Accounts.Where(a => counted.Contains(a.Id)).Sum(a => a.Opening);
        foreach (var e in d.Entries)
        {
            if (e.Date.Date > day.Date) continue;
            if (e.AccountId is int from && counted.Contains(from)) total += e.Signed;
            if (e.Kind == EntryKind.Transfer && e.TransferAccountId is int to && counted.Contains(to)) total += e.Amount;
        }
        return total;
    }

    [RelayCommand]
    private void Open(AccountTile? tile) => Owner.Navigator.NavigateTo("Money", "Accounts");
}

/// <summary>Savings goals: how far along, what to put aside a month, and a button to put some aside now.</summary>
public sealed partial class GoalsWidget : WidgetViewModel
{
    public GoalsWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "goals";
    public override string Title => "Savings goals";
    public override string Glyph => Glyphs.Flag;
    public override string ActionText => "Goals";
    public override string ActionPage => "Money";
    public override object ActionParameter => "Goals";
    public override bool NeedsLedger => true;
    protected override int DefaultCapacity => 4;

    public ObservableCollection<GoalCard> Items { get; } = [];
    [ObservableProperty] private string _summaryText = "";

    private LedgerData? _ledger;

    public override void Update(DashboardData data)
    {
        Items.Clear();
        _ledger = data.Money;
        var active = data.Money?.Goals.Where(g => g.Status == GoalStatus.Active).OrderBy(g => g.SortOrder).ThenBy(g => g.TargetDate ?? DateTime.MaxValue).ToList() ?? [];
        if (data.Money is not { } d || active.Count == 0)
        {
            SummaryText = "";
            IsEmpty = true;
            return;
        }
        foreach (var g in active.Take(Capacity)) Items.Add(Card(d, g));
        SummaryText = $"{d.Money(active.Sum(g => g.Saved))} saved of {d.Money(active.Sum(g => g.Target))}";
        IsEmpty = false;
    }

    /// <summary>The same card Money → Goals shows.</summary>
    private static GoalCard Card(LedgerData d, MoneyGoal g) =>
        new(g, d.Exact(g.Saved), d.Money(g.Target), g.Remaining > 0 ? $"{d.Money(g.Remaining)} to go" : "Saved up",
            g.MonthlyNeeded is { } m ? $"{d.Money(m)} a month to make it" : null, g.TargetDate is { } date ? $"By {Format.Date(date)}" : null, false);

    /// <summary>Puts money aside for a goal (a minus takes some back) — the same as Money → Goals' "Add".</summary>
    [RelayCommand]
    private async Task AddMoney(GoalCard? card)
    {
        if (card == null || _ledger is not { } d) return;
        var text = await Owner.Dialogs.PromptAsync($"Put money aside for {card.Name}", $"{card.SavedText} saved so far, {card.RemainingText.ToLowerInvariant()}. A minus takes money back out.", "",
            "Amount, e.g. 50", "Add");
        if (Amounts.Parse(text) is not { } amount || amount == 0) return;
        var g = card.Goal;
        g.Saved = Math.Max(0, g.Saved + amount);
        await Owner.Ledger.SaveAsync(g);
        if (g.Saved >= g.Target && g.Target > 0) Owner.Toasts.Success($"{g.Name}: saved up! 🎉");
        else Owner.Toasts.Success($"{d.Exact(g.Saved)} saved for {g.Name}");
        // The goal is the one in the data the widget shows: drawn again, the total line too.
        Redraw();
    }

    [RelayCommand]
    private void Open(GoalCard? card) => Owner.Navigator.NavigateTo("Money", "Goals");
}

/// <summary>Every monthly budget at once: how much of each cap is gone, with the days left in the month.</summary>
public sealed partial class BudgetsWidget : WidgetViewModel
{
    public BudgetsWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "budgets";
    public override string Title => "Budgets";
    public override string Glyph => Glyphs.PieChart;
    public override string ActionText => "Budgets";
    public override string ActionPage => "Money";
    public override object ActionParameter => "Budgets";
    public override bool NeedsLedger => true;
    protected override int DefaultCapacity => 5;

    public ObservableCollection<BudgetLine> Items { get; } = [];
    [ObservableProperty] private string _monthText = "";

    public override void Update(DashboardData data)
    {
        Items.Clear();
        if (data.Money is not { } d)
        {
            IsEmpty = true;
            return;
        }
        var start = d.MonthStart(DateTime.Today);
        var lines = d.BudgetLines(start);
        foreach (var line in lines.Take(Capacity)) Items.Add(line);
        int left = (start.AddMonths(1) - DateTime.Today).Days;
        int over = lines.Count(l => l.Spent > l.Cap + l.Carried && l.Cap > 0);
        MonthText = $"{d.MonthTitle(start)} · {(left == 1 ? "last day" : $"{left} days left")}" + (over > 0 ? $" · {over} over" : "");
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand] private void Setup() => Owner.Navigator.NavigateTo("Money", "Budgets");
}
