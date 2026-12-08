using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

// ===== 1.5.2: what's due — bills, subscriptions and loan instalments — in the next week or month =====

/// <summary>A payment coming up: a bill, a subscription or a loan's instalment, on one of its due dates.</summary>
public sealed record UpcomingRow(DateTime Date, string Name, decimal Amount, string Currency, string Color, string KindText,
    Subscription? Bill, MoneyLoan? Loan, byte[]? Logo, string? LogoGlyph, bool CanPay)
{
    public int Days => (Date.Date - DateTime.Today).Days;
    public bool IsOverdue => Days < 0;
    /// <summary>Due today or tomorrow.</summary>
    public bool IsSoon => Days is 0 or 1;
    /// <summary>A bill: its amount changes, so this is the estimate.</summary>
    public bool IsEstimate => Bill?.Kind == MoneyKind.Bill;
    public bool AutoPay => Bill?.AutoPay == true;
    public string AmountText => (IsEstimate ? "≈ " : "") + Subscription.FormatMoney(Amount, Currency);

    public string WhenText => Days switch
    {
        < -1 => $"{-Days} days overdue",
        -1 => "1 day overdue",
        _ => Format.FriendlyDay(Date)
    };

    public string DetailText => KindText + (AutoPay ? " · auto-pay" : "");
    /// <summary>2.0.0 (43): this payment leaves the account it's paid from short — what to say.</summary>
    public string? ShortTip { get; init; }
    public bool IsShort => ShortTip != null;
    public string PayTip => Loan != null ? $"Paid ({AmountText}) — the interest and what comes off the loan worked out"
        : IsEstimate ? "Paid — say what it came to" : $"Paid ({AmountText})";
    public string OpenTip => Loan != null ? "Open it in Money → Loans" : "Open it in Money → Bills";
}

/// <summary>
/// Upcoming bills: what's due in the next 7 days or the next month (a switch, remembered) — bills, subscriptions and loan
/// instalments — what it comes to, a bar for each day, and "Paid" right here (the same as Money → Bills).
/// </summary>
public sealed partial class UpcomingBillsWidget : WidgetViewModel
{
    public UpcomingBillsWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "bills";
    public override string Title => "Upcoming bills";
    public override string Glyph => Glyphs.CalendarClock;
    public override string ActionText => "All";
    public override string ActionPage => "Money";
    public override object ActionParameter => "Bills";
    public override bool NeedsLedger => true;
    protected override int DefaultCapacity => 6;

    public ObservableCollection<UpcomingRow> Items { get; } = [];
    /// <summary>Every day of the period, for the strip of bars.</summary>
    public ObservableCollection<DueDay> Days { get; } = [];
    /// <summary>2.0.0 (43): the accounts that pay something in the period — what's in each now, what's left after.</summary>
    public ObservableCollection<AccountAhead> Accounts { get; } = [];

    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private string _rangeText = "";
    [ObservableProperty] private string _otherText = "";
    [ObservableProperty] private string _overdueText = "";
    [ObservableProperty] private string _moreText = "";
    [ObservableProperty] private string _nothingText = "";
    [ObservableProperty] private string _shortText = "";
    [ObservableProperty] private string _paydayTip = "Up to the day your money month starts (Money → Setup) — what still has to go out before the next salary";

    /// <summary>The next month rather than the next 7 days.</summary>
    public bool IsMonth => Owner.Settings.Current.DashboardBillsPeriod == "month";
    /// <summary>2.0.0 (45): up to payday — the day the money month starts — rather than a week or a month.</summary>
    public bool IsPayday => Owner.Settings.Current.DashboardBillsPeriod == "payday";
    public bool IsWeek => !IsMonth && !IsPayday;
    public bool HasOther => OtherText.Length > 0;
    public bool HasOverdue => OverdueText.Length > 0;
    public bool HasMore => MoreText.Length > 0;
    public bool HasNothing => NothingText.Length > 0;
    public bool HasShort => ShortText.Length > 0;
    public bool HasAccounts => Accounts.Count > 0;

    private LedgerData? _ledger;
    private bool _paying;

    /// <summary>The days covered: today and the next six, or up to the day before the same date next month.</summary>
    public static (DateTime From, DateTime To) Period(bool month, DateTime today) => (today.Date, month ? today.Date.AddMonths(1).AddDays(-1) : today.Date.AddDays(6));

    /// <summary>
    /// 2.0.0 (45): until payday — today up to the day before the money month starts again (the day set in Money → Setup; the
    /// 1st: to the end of this month). On payday itself, the whole money month ahead.
    /// </summary>
    public static (DateTime From, DateTime To) PaydayPeriod(LedgerData d, DateTime today) => (today.Date, d.MonthEnd(today));

    /// <summary>
    /// What's due up to <paramref name="to"/>: what's overdue once each (paying it catches it up), then every due date from
    /// <paramref name="from"/> — "Paid" on the first one — and each loan's next instalment. A loan lent out is money coming in,
    /// not a bill.
    /// </summary>
    public static List<UpcomingRow> RowsFor(LedgerData d, DateTime from, DateTime to, IReadOnlyDictionary<int, VaultProfile>? profiles = null)
    {
        var today = DateTime.Today;
        var active = d.Subscriptions.Where(s => s.IsActive).ToList();
        var loans = d.Loans.Where(l => l.Status == LoanStatus.Active && !l.IsLentOut).ToList();
        UpcomingRow Row(Subscription s, DateTime date, bool canPay)
        {
            var p = s.VaultProfileId is int id && profiles?.TryGetValue(id, out var profile) == true ? profile : null;
            return new UpcomingRow(date, s.Name, s.Amount, s.Currency, s.Color, s.Kind == MoneyKind.Bill ? "Bill" : "Subscription", s, null,
                p?.Image, p?.Icon is { Length: > 0 } icon ? icon : null, canPay);
        }

        var rows = new List<UpcomingRow>();
        foreach (var s in active.Where(s => s.NextDue.Date < today)) rows.Add(Row(s, s.NextDue.Date, true));
        foreach (var o in MoneyBillsViewModel.Occurrences(active, from, to)) rows.Add(Row(o.Item, o.Date, o.Date == o.Item.NextDue.Date));
        foreach (var loan in loans)
        {
            var state = d.LoanStateOf(loan);
            if (state.NextDue is not { } instalment || state.Remaining <= 0 || instalment.Date > to) continue;
            var amount = Math.Min(state.Instalment, state.Remaining + Math.Round(state.Remaining * loan.Rate / 1200m, 2));
            // 2.0.0 (44): ✓ pays it, as Money → Loans does
            rows.Add(new UpcomingRow(instalment.Date, loan.Name, amount, d.Currency, loan.Color, "Loan", null, loan, null, Glyphs.Bank, true));
        }
        return rows.OrderBy(r => r.Date).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public override void Update(DashboardData data)
    {
        Items.Clear();
        Days.Clear();
        Accounts.Clear();
        _ledger = data.Money;
        if (data.Money is not { } d || (!d.Subscriptions.Any(s => s.IsActive) && !d.Loans.Any(l => l.Status == LoanStatus.Active && !l.IsLentOut)))
        {
            TotalText = RangeText = OtherText = OverdueText = MoreText = NothingText = ShortText = "";
            Raise();
            IsEmpty = true;
            return;
        }
        var today = DateTime.Today;
        var (from, to) = IsPayday ? PaydayPeriod(d, today) : Period(IsMonth, today);
        var payday = d.MonthEnd(today).AddDays(1);
        PaydayTip = $"Up to payday, {payday.ToString("ddd, d MMM", CultureInfo.CurrentCulture)} — the day your money month starts (Money → Setup): what still has to go out before the next salary";
        var active = d.Subscriptions.Where(s => s.IsActive).ToList();
        var rows = RowsFor(d, from, to, data.Profiles.ToDictionary(p => p.Id));

        // 2.0.0 (43): will the money be there — each account that pays something, now and after; a payment that leaves it short says so.
        var ahead = MoneyAhead.Work(d, rows, today, to);
        rows = [.. rows.Select(r => ahead.Tips.TryGetValue(r, out var tip) ? r with { ShortTip = tip } : r)];
        var shown = ahead.Accounts.Take(Math.Max(3, ahead.Accounts.Count(a => a.IsShort))).ToList();
        foreach (var a in shown) Accounts.Add(a);
        ShortText = MoneyAhead.ShortText(ahead.Accounts);

        // What it comes to, per currency (yours first — no conversion, the same as Money → Bills); what's overdue apart.
        var main = d.Currency;
        var due = rows.Where(r => !r.IsOverdue).ToList();
        var late = rows.Where(r => r.IsOverdue).ToList();
        var sums = due.GroupBy(r => r.Currency, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => string.Equals(g.Key, main, StringComparison.OrdinalIgnoreCase)).ThenByDescending(g => g.Sum(r => r.Amount)).ToList();
        var first = sums.FirstOrDefault();
        var currency = first?.Key ?? main;
        TotalText = (first?.Any(r => r.IsEstimate) == true ? "≈ " : "") + Subscription.FormatMoney(first?.Sum(r => r.Amount) ?? 0, currency);
        OtherText = string.Join(" · ", sums.Skip(1).Select(g => "+ " + Subscription.FormatMoney(g.Sum(r => r.Amount), g.Key)));
        var culture = CultureInfo.CurrentCulture;
        RangeText = (IsPayday ? $"Until payday, {payday.ToString("d MMM", culture)}" : $"{from.ToString("d MMM", culture)} – {to.ToString("d MMM", culture)}")
                    + " · " + due.Count switch { 0 => "nothing due", 1 => "1 payment", var n => $"{n} payments" };
        OverdueText = late.Count == 0 ? "" : $"{late.Count} overdue · " + string.Join(" + ", late.GroupBy(r => r.Currency, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => string.Equals(g.Key, main, StringComparison.OrdinalIgnoreCase)).Select(g => Subscription.FormatMoney(g.Sum(r => r.Amount), g.Key)));

        // A bar for each day: a week (or less, until payday) by weekday, longer labelled once a week.
        bool byWeekday = (to - from).Days < 7;
        DateTime? labelled = null;
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var on = due.Where(r => r.Date == day).ToList();
            string label;
            if (byWeekday) label = culture.DateTimeFormat.AbbreviatedDayNames[(int)day.DayOfWeek] is { Length: > 2 } n ? n[..2] : culture.DateTimeFormat.AbbreviatedDayNames[(int)day.DayOfWeek];
            else if ((day - from).Days % 7 != 0) label = "";
            else
            {
                label = labelled is { } last && last.Month == day.Month ? day.Day.ToString(culture) : day.ToString("d MMM", culture);
                labelled = day;
            }
            var tip = Format.FriendlyDay(day) + (on.Count == 0 ? " · nothing due" : " · " + string.Join(", ", on.Select(r => $"{r.Name} {r.AmountText}")));
            Days.Add(new DueDay(day, on.Where(r => string.Equals(r.Currency, currency, StringComparison.OrdinalIgnoreCase)).Sum(r => r.Amount), on.Count, label, tip));
        }

        foreach (var r in rows.Take(Capacity)) Items.Add(r);
        MoreText = rows.Count > Items.Count ? $"+ {rows.Count - Items.Count} more" : "";
        if (rows.Count > 0) NothingText = "";
        else
        {
            // Nothing in the period: say when the next one is.
            var next = active.Where(s => s.NextDue.Date > to).OrderBy(s => s.NextDue).FirstOrDefault();
            NothingText = (IsPayday ? $"Nothing due before payday ({payday.ToString("ddd, d MMM", culture)})." : IsMonth ? "Nothing due in the next month." : "Nothing due in the next 7 days.")
                          + (next != null ? $" Next: {next.Name} on {Format.FriendlyDay(next.NextDue)} · {next.AmountDisplay}" : "");
        }
        Raise();
        IsEmpty = false;
    }

    private void Raise()
    {
        OnPropertyChanged(nameof(IsMonth));
        OnPropertyChanged(nameof(IsPayday));
        OnPropertyChanged(nameof(IsWeek));
        OnPropertyChanged(nameof(HasOther));
        OnPropertyChanged(nameof(HasOverdue));
        OnPropertyChanged(nameof(HasMore));
        OnPropertyChanged(nameof(HasNothing));
        OnPropertyChanged(nameof(HasShort));
        OnPropertyChanged(nameof(HasAccounts));
    }

    /// <summary>"week", "month" or (2.0.0) "payday" — kept in the settings, so the dashboard opens the way you left it.</summary>
    [RelayCommand]
    private void SetPeriod(string? period)
    {
        var value = period is "month" or "payday" ? period : "week";
        if (Owner.Settings.Current.DashboardBillsPeriod != value) Owner.Settings.Current.DashboardBillsPeriod = value;
        Redraw();
        OnPropertyChanged(nameof(IsMonth));
        OnPropertyChanged(nameof(IsPayday));
        OnPropertyChanged(nameof(IsWeek));
    }

    [RelayCommand]
    private void Open(UpcomingRow? row)
    {
        if (row?.Loan is { } loan) Owner.Navigator.NavigateTo("Money", new MoneyTarget("Loans", loan));
        else if (row?.Bill is { } s) Owner.Navigator.NavigateTo("Money", s.Id);
    }

    [RelayCommand] private void Add() => Owner.Navigator.NavigateTo("Money", "new");

    /// <summary>
    /// "Paid" from the dashboard: the payment is logged (and goes into the ledger, with an account to pay from), the due date
    /// moves on — a bill asks what it came to. A toast has Undo.
    /// </summary>
    [RelayCommand]
    private async Task Pay(UpcomingRow? row)
    {
        if (row is { CanPay: true, Loan: { } loan } && _ledger is { } data && !_paying)
        {
            await PayLoanAsync(row, loan, data);
            return;
        }
        if (row is not { CanPay: true, Bill: { } s } || _ledger is not { } d || _paying) return;
        _paying = true;
        try
        {
            // Money open in the background keeps its own copy of the bills: let it go first, so it reads them fresh.
            await Owner.Navigator.ForgetPageAsync("Money");
            var paid = await BillPay.PayAsync(s, Owner.Store, Owner.Ledger, Owner.Dialogs, Owner.Settings.Current.Currency, d);
            if (paid == null) return;
            s.UpdatedAt = DateTime.Now;
            await Owner.Store.UpdateAsync(s);
            Owner.Ledger.NotifyChanged();
            Redraw();
            Owner.Toasts.Show(paid.Message, ToastKind.Success, "Undo", async () =>
            {
                try { await UndoAsync(paid); }
                catch (Exception ex) { App.Log("Upcoming bills: undo", ex); }
            });
            // The other Money widgets (this month's spending, net worth) count the payment too.
            _ = Owner.RefreshAsync();
        }
        catch (Exception ex)
        {
            App.Log("Upcoming bills: paid", ex);
            Owner.Toasts.Warning("Couldn't save the payment");
        }
        finally
        {
            _paying = false;
        }
    }

    /// <summary>
    /// 2.0.0 (44): a loan's instalment, from here — as Money → Loans pays it: the interest on what's still owed, the rest off the
    /// loan, an entry in the ledger (from its account); dated its due date if that's gone by, else today. A toast has Undo.
    /// </summary>
    private async Task PayLoanAsync(UpcomingRow row, MoneyLoan loan, LedgerData d)
    {
        _paying = true;
        try
        {
            var state = d.LoanStateOf(loan);
            if (state.NextDue is not { } due || state.Remaining <= 0) return;
            var date = due.Date <= DateTime.Today ? due.Date : DateTime.Today;
            var paid = await Owner.Ledger.PayLoanAsync(loan, d, row.Amount, date, false, null);
            bool done = state.Remaining - paid.Principal <= 0.005m;
            // read again before anything else is clicked: the row goes, the next instalment comes
            await Owner.RefreshWidgetAsync(this);
            Owner.Toasts.Show($"Paid {d.Money(paid.Amount)} for {loan.Name} — {d.Money(paid.Principal)} off the loan, {d.Money(paid.Interest)} interest"
                              + (done ? " · paid off" : ""), ToastKind.Success, "Undo", async () =>
            {
                try
                {
                    await Owner.Ledger.DeleteLoanPaymentAsync(paid, bin: false);
                    await Owner.RefreshAsync();
                }
                catch (Exception ex) { App.Log("Upcoming bills: undo a loan payment", ex); }
            });
            _ = Owner.RefreshAsync();
        }
        catch (Exception ex)
        {
            App.Log("Upcoming bills: a loan paid", ex);
            Owner.Toasts.Warning("Couldn't save the payment");
        }
        finally
        {
            _paying = false;
        }
    }

    private async Task UndoAsync(BillPayment paid)
    {
        await Owner.Navigator.ForgetPageAsync("Money");
        // The item as saved now (the dashboard may have read everything again since).
        var item = await Owner.Store.FindAsync<Subscription>(paid.Item.Id) ?? paid.Item;
        await BillPay.UndoAsync(paid, Owner.Ledger, item);
        item.UpdatedAt = DateTime.Now;
        await Owner.Store.UpdateAsync(item);
        Owner.Ledger.NotifyChanged();
        await Owner.RefreshAsync();
    }
}
