using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.ViewModels;

namespace Satchel.Services;

public sealed record CategoryTotal(int? CategoryId, string Name, string Color, string Glyph, decimal Amount, int Count, double Share, string AmountText);

public sealed record FlowBucket(string Label, DateTime Start, DateTime End, decimal Out, decimal In)
{
    public decimal Net => In - Out;
}

/// <summary>A budget for one month: what the category cost (net), its cap with anything carried over, and how that compares.</summary>
public sealed record BudgetLine(MoneyBudget Budget, string Name, string Color, string Glyph, decimal Cap, decimal Carried, decimal Spent, int DaysLeft, string Currency)
{
    public decimal Limit => Cap + Carried;
    public decimal Left => Limit - Spent;
    public bool IsOver => Spent > Limit;
    public bool IsCredit => Spent < 0;
    public double Fill => Limit <= 0 ? (Spent > 0 ? 1 : 0) : (double)Math.Clamp(Spent / Limit, 0m, 1m);
    public bool IsOverall => Budget.CategoryId == null;
    public string SpentText => Amounts.Exact(Spent, Currency) + " of " + Amounts.Format(Limit, Currency);
    public string StateText => IsCredit ? $"{Amounts.Format(-Spent, Currency)} ahead"
        : IsOver ? $"{Amounts.Format(Spent - Limit, Currency)} over"
        : DaysLeft > 0 ? $"{Amounts.Format(Left, Currency)} left · {Amounts.Format(Math.Round(Left / DaysLeft, 2), Currency)} a day"
        : $"{Amounts.Format(Left, Currency)} left";
    public string CarriedText => Carried > 0 ? $"+{Amounts.Format(Carried, Currency)} carried over" : "";
    /// <summary>0 fine, 1 most of it used (85 %), 2 over.</summary>
    public int Level => IsOver ? 2 : Fill >= 0.85 ? 1 : 0;
}

/// <summary>A bill, subscription or loan instalment coming due.</summary>
public sealed record DueItem(DateTime Date, string Name, decimal Amount, string Currency, string Glyph, string Color, string Page, object? Target, bool IsOverdue)
{
    public string DayText => IsOverdue ? $"Overdue · {Format.FriendlyDay(Date)}" : Format.FriendlyDay(Date);
    public string AmountText => Amounts.Format(Amount, Currency);
}

public sealed record AmortizationRow(int Number, DateTime Date, decimal Payment, decimal Interest, decimal Principal, decimal Balance);

/// <summary>Where a loan stands: what's still owed and paid so far.</summary>
public sealed record LoanState(MoneyLoan Loan, decimal Instalment, decimal PrincipalPaid, decimal InterestPaid, decimal Remaining, double Progress, DateTime? NextDue, int PaymentsMade);

/// <summary>
/// Everything the Money pages show, loaded in one go. Amounts and names are encrypted, so sums, balances and suggestions are
/// worked out here in memory — a personal ledger of tens of thousands of rows is still instant.
/// </summary>
public sealed class LedgerData
{
    public LedgerData(List<MoneyAccount> accounts, List<MoneyCategory> categories, List<MoneyPayee> payees, List<MoneyItem> items, List<MoneyEntry> entries,
        List<MoneyBudget> budgets, List<MoneyRule> rules, List<MoneyGoal> goals, List<MoneyLoan> loans, List<LoanPayment> loanPayments,
        List<Subscription> subscriptions, string currency, int monthStartDay, List<StockPortfolio>? portfolios = null)
    {
        Portfolios = portfolios ?? [];
        Accounts = accounts;
        Categories = categories;
        Payees = payees;
        Items = items;
        Entries = entries;
        Budgets = budgets;
        Rules = rules;
        Goals = goals;
        Loans = loans;
        LoanPayments = loanPayments;
        Subscriptions = subscriptions;
        Currency = currency;
        MonthStartDay = Math.Clamp(monthStartDay, 1, 28);
        AccountById = accounts.ToDictionary(a => a.Id);
        CategoryById = categories.ToDictionary(c => c.Id);
        PayeeById = payees.ToDictionary(p => p.Id);
        ItemById = items.ToDictionary(i => i.Id);
    }

    /// <summary>2.0.0: the projects an entry can be for.</summary>
    public List<ProjectChoice> Projects { get; init; } = [];
    public List<MoneyAccount> Accounts { get; }
    public List<MoneyCategory> Categories { get; }
    public List<MoneyPayee> Payees { get; }
    public List<MoneyItem> Items { get; }
    /// <summary>Newest first.</summary>
    public List<MoneyEntry> Entries { get; }
    public List<MoneyBudget> Budgets { get; }
    public List<MoneyRule> Rules { get; }
    public List<MoneyGoal> Goals { get; }
    public List<MoneyLoan> Loans { get; }
    public List<LoanPayment> LoanPayments { get; }
    public List<Subscription> Subscriptions { get; }
    /// <summary>Stocks' portfolios (1.4.6), for their value at today's prices.</summary>
    public List<StockPortfolio> Portfolios { get; }
    public string Currency { get; }
    public int MonthStartDay { get; }

    public Dictionary<int, MoneyAccount> AccountById { get; }
    public Dictionary<int, MoneyCategory> CategoryById { get; }
    public Dictionary<int, MoneyPayee> PayeeById { get; }
    public Dictionary<int, MoneyItem> ItemById { get; }

    public IEnumerable<MoneyAccount> OpenAccounts => Accounts.Where(a => !a.IsArchived).OrderBy(a => a.SortOrder).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase);
    public IEnumerable<MoneyCategory> OpenCategories => Categories.Where(c => !c.IsArchived).OrderBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase);
    public IEnumerable<MoneyCategory> CategoriesFor(EntryDirection direction) => OpenCategories.Where(c => c.Fits(direction));

    public MoneyAccount? DefaultAccount => OpenAccounts.FirstOrDefault(a => a.IsDefault) ?? OpenAccounts.FirstOrDefault();

    public string Money(decimal amount) => Amounts.Format(amount, Currency);
    public string Exact(decimal amount) => Amounts.Exact(amount, Currency);

    // ----- financial months -----

    /// <summary>Start of the financial month containing <paramref name="day"/> (the month can start on payday).</summary>
    public DateTime MonthStart(DateTime day)
    {
        day = day.Date;
        if (MonthStartDay <= 1) return new DateTime(day.Year, day.Month, 1);
        var start = new DateTime(day.Year, day.Month, MonthStartDay);
        return day >= start ? start : start.AddMonths(-1);
    }

    public DateTime MonthEnd(DateTime day) => MonthStart(day).AddMonths(1).AddDays(-1);

    public string MonthTitle(DateTime start) => MonthStartDay <= 1
        ? start.ToString("MMMM yyyy", CultureInfo.CurrentCulture)
        : $"{start:d MMM} – {start.AddMonths(1).AddDays(-1):d MMM yyyy}";

    /// <summary>The month a financial month is named after (the one most of its days fall in).</summary>
    public string MonthShort(DateTime start) => (MonthStartDay > 15 ? start.AddMonths(1) : start).ToString("MMM", CultureInfo.CurrentCulture);

    // ----- names for display -----

    public string CategoryName(int? id) => id is int i && CategoryById.TryGetValue(i, out var c) ? c.Name : "Uncategorised";
    public string AccountName(int? id) => id is int i && AccountById.TryGetValue(i, out var a) ? a.Name : "";
    public string PayeeName(int? id) => id is int i && PayeeById.TryGetValue(i, out var p) ? p.Name : "";

    // ----- balances and net worth -----

    /// <summary>Balance of an account: its opening figure plus every entry on or after the opening date (up to <paramref name="asOf"/>).</summary>
    public decimal Balance(MoneyAccount account, DateTime? asOf = null)
    {
        var balance = account.Opening;
        foreach (var e in Entries)
        {
            if (asOf is { } until && e.Date.Date > until.Date) continue;
            if (e.AccountId == account.Id) balance += e.Signed;
            if (e.TransferAccountId == account.Id && e.Kind == EntryKind.Transfer) balance += e.Amount;
        }
        return balance;
    }

    public Dictionary<int, decimal> Balances()
    {
        var result = Accounts.ToDictionary(a => a.Id, a => a.Opening);
        foreach (var e in Entries)
        {
            if (e.AccountId is int from && result.ContainsKey(from)) result[from] += e.Signed;
            if (e.Kind == EntryKind.Transfer && e.TransferAccountId is int to && result.ContainsKey(to)) result[to] += e.Amount;
        }
        return result;
    }

    public decimal Assets(Dictionary<int, decimal>? balances = null)
    {
        balances ??= Balances();
        return Accounts.Where(a => !a.ExcludeFromTotals).Sum(a => balances.GetValueOrDefault(a.Id));
    }

    /// <summary>What you owe on active loans, and what you're owed on money lent out.</summary>
    public (decimal Debt, decimal Lent) LoanPosition()
    {
        decimal debt = 0, lent = 0;
        foreach (var loan in Loans.Where(l => l.Status == LoanStatus.Active))
        {
            var remaining = LoanStateOf(loan).Remaining;
            if (loan.IsLentOut) lent += remaining;
            else debt += remaining;
        }
        return (debt, lent);
    }

    /// <summary>Accounts, minus what you owe, plus what you're owed, with shares at today's prices.</summary>
    public decimal NetWorth(Dictionary<int, decimal>? balances = null)
    {
        var (debt, lent) = LoanPosition();
        return Assets(balances) - debt + lent + Unrealized();
    }

    /// <summary>Portfolios whose results go to this account (real money, not practice).</summary>
    public IEnumerable<StockPortfolio> PortfoliosOf(int accountId) => Portfolios.Where(p => p.IsLinked && p.MoneyAccountId == accountId);

    /// <summary>
    /// What the shares in Stocks are worth above (or below) what they cost: a broker account's balance here is its cash plus
    /// what the shares cost, so this is what's added for their value today. Only accounts that count toward net worth.
    /// </summary>
    public decimal Unrealized() => Portfolios
        .Where(p => p.IsLinked && p.MoneyAccountId is int a && AccountById.TryGetValue(a, out var acc) && !acc.ExcludeFromTotals)
        .Sum(p => p.Unrealized);

    /// <summary>The account's balance with its shares at today's prices (null when no portfolio goes to it).</summary>
    public decimal? MarketValue(MoneyAccount account, decimal balance)
    {
        var linked = PortfoliosOf(account.Id).ToList();
        return linked.Count == 0 ? null : balance + linked.Sum(p => p.Unrealized);
    }

    // ----- money in and out -----

    public IEnumerable<MoneyEntry> Between(DateTime from, DateTime to) => Entries.Where(e => e.Date.Date >= from.Date && e.Date.Date <= to.Date);

    /// <summary>Entries that count as spending or income (transfers and loan payouts don't).</summary>
    public IEnumerable<MoneyEntry> Counted(DateTime from, DateTime to) => Between(from, to).Where(e => !e.ExcludeFromTotals);

    public (decimal Out, decimal In) Flow(DateTime from, DateTime to)
    {
        decimal o = 0, i = 0;
        foreach (var e in Counted(from, to))
        {
            if (e.Direction == EntryDirection.Income) i += e.Amount;
            else o += e.Amount;
        }
        return (o, i);
    }

    /// <summary>Money out (or in) per category, largest first; the shares add up to 1.</summary>
    public List<CategoryTotal> ByCategory(DateTime from, DateTime to, EntryDirection direction)
    {
        var groups = Counted(from, to).Where(e => e.Direction == direction).GroupBy(e => e.CategoryId)
            .Select(g => (Id: g.Key, Amount: g.Sum(e => e.Amount), Count: g.Count())).Where(g => g.Amount > 0).OrderByDescending(g => g.Amount).ToList();
        var total = groups.Sum(g => g.Amount);
        return groups.Select(g =>
        {
            var c = g.Id is int id && CategoryById.TryGetValue(id, out var cat) ? cat : null;
            return new CategoryTotal(g.Id, c?.Name ?? "Uncategorised", c?.Color ?? "slate", c?.Glyph ?? Glyphs.Tag, g.Amount, g.Count, total <= 0 ? 0 : (double)(g.Amount / total), Exact(g.Amount));
        }).ToList();
    }

    /// <summary>What a category cost in a window: money out minus money that came back into it.</summary>
    public decimal Cost(int? categoryId, DateTime from, DateTime to) =>
        Counted(from, to).Where(e => e.CategoryId == categoryId).Sum(e => -e.Signed);

    /// <summary>Buckets of money in and out: days for a month or less, weeks up to four months, months beyond.</summary>
    public List<FlowBucket> Trend(DateTime from, DateTime to)
    {
        int days = (to.Date - from.Date).Days + 1;
        var buckets = new List<FlowBucket>();
        if (days <= 31)
        {
            for (var d = from.Date; d <= to.Date; d = d.AddDays(1)) buckets.Add(Bucket(d.ToString("d MMM", CultureInfo.CurrentCulture), d, d));
        }
        else if (days <= 124)
        {
            var start = from.Date.AddDays(-(((int)from.DayOfWeek + 6) % 7));
            for (var d = start; d <= to.Date; d = d.AddDays(7))
            {
                var s = d < from.Date ? from.Date : d;
                var e = d.AddDays(6) > to.Date ? to.Date : d.AddDays(6);
                buckets.Add(Bucket(s.ToString("d MMM", CultureInfo.CurrentCulture), s, e));
            }
        }
        else
        {
            for (var m = MonthStart(from); m <= to.Date; m = m.AddMonths(1))
            {
                var s = m < from.Date ? from.Date : m;
                var e = m.AddMonths(1).AddDays(-1) > to.Date ? to.Date : m.AddMonths(1).AddDays(-1);
                buckets.Add(Bucket(MonthShort(m), s, e));
            }
        }
        return buckets;
    }

    /// <summary>The last <paramref name="months"/> financial months, ending with the one starting at <paramref name="lastStart"/>.</summary>
    public List<FlowBucket> MonthTrend(DateTime lastStart, int months)
    {
        var list = new List<FlowBucket>();
        for (int i = months - 1; i >= 0; i--)
        {
            var s = lastStart.AddMonths(-i);
            list.Add(Bucket(MonthShort(s), s, s.AddMonths(1).AddDays(-1)));
        }
        return list;
    }

    private FlowBucket Bucket(string label, DateTime from, DateTime to)
    {
        var (o, i) = Flow(from, to);
        return new FlowBucket(label, from, to, o, i);
    }

    // ----- budgets -----

    /// <summary>
    /// Every active budget for the financial month starting at <paramref name="monthStart"/>. A category's spending is net (a
    /// refund or a win in it counts back); the overall cap counts all spending, less income only in categories that have a budget.
    /// </summary>
    public List<BudgetLine> BudgetLines(DateTime monthStart)
    {
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        bool current = DateTime.Today >= monthStart && DateTime.Today <= monthEnd;
        int daysLeft = current ? (monthEnd - DateTime.Today).Days + 1 : 0;
        var lines = new List<BudgetLine>();
        foreach (var b in Budgets.Where(b => b.IsActive))
        {
            var spent = Spent(b, monthStart, monthEnd);
            var carried = b.RollsOver ? CarriedInto(b, monthStart) : 0;
            var c = b.CategoryId is int id && CategoryById.TryGetValue(id, out var cat) ? cat : null;
            if (b.CategoryId != null && c == null) continue;
            lines.Add(new BudgetLine(b, c?.Name ?? "All spending", c?.Color ?? "slate", c?.Glyph ?? Glyphs.PieChart, b.Amount, carried, spent, daysLeft, Currency));
        }
        return lines.OrderByDescending(l => l.IsOverall).ThenByDescending(l => l.Fill).ThenBy(l => l.Name).ToList();
    }

    private decimal Spent(MoneyBudget b, DateTime from, DateTime to)
    {
        if (b.CategoryId != null) return Cost(b.CategoryId, from, to);
        var budgeted = Budgets.Where(x => x.IsActive && x.CategoryId != null).Select(x => x.CategoryId!.Value).ToHashSet();
        return Counted(from, to).Sum(e => e.Direction == EntryDirection.Expense ? e.Amount
            : e.CategoryId is int c && budgeted.Contains(c) ? -e.Amount : 0);
    }

    /// <summary>What a rolling budget brings into a month: what the months before left unused (overspending eats it, never below zero).</summary>
    private decimal CarriedInto(MoneyBudget b, DateTime monthStart)
    {
        var first = MonthStart(b.CreatedAt);
        if (first < monthStart.AddMonths(-24)) first = monthStart.AddMonths(-24);
        decimal carried = 0;
        for (var m = first; m < monthStart; m = m.AddMonths(1))
            carried = Math.Max(0, b.Amount + carried - Spent(b, m, m.AddMonths(1).AddDays(-1)));
        return carried;
    }

    /// <summary>Whether each of the last months stayed within the cap (oldest first).</summary>
    public List<bool> BudgetHistory(MoneyBudget b, DateTime currentStart, int months)
    {
        var list = new List<bool>();
        for (int i = months; i >= 1; i--)
        {
            var s = currentStart.AddMonths(-i);
            if (s.AddMonths(1) <= MonthStart(b.CreatedAt)) continue;
            list.Add(Spent(b, s, s.AddMonths(1).AddDays(-1)) <= b.Amount + (b.RollsOver ? CarriedInto(b, s) : 0));
        }
        return list;
    }

    // ----- bills, subscriptions and loans coming due -----

    public List<DueItem> Due(int days)
    {
        var list = new List<DueItem>();
        var active = Subscriptions.Where(s => s.IsActive).ToList();
        foreach (var o in MoneyBillsViewModel.Occurrences(active, DateTime.Today.AddDays(-60), DateTime.Today.AddDays(days)))
        {
            if (o.Date < DateTime.Today && !o.Item.IsOverdue) continue;
            list.Add(new DueItem(o.Date, o.Item.Name, o.Item.Amount, o.Item.Currency, o.Item.Kind == MoneyKind.Bill ? Glyphs.Lightning : Glyphs.Repeat, o.Item.Color, "Bills", o.Item, o.Date < DateTime.Today));
        }
        foreach (var loan in Loans.Where(l => l.Status == LoanStatus.Active))
        {
            var state = LoanStateOf(loan);
            if (state.NextDue is { } due && due <= DateTime.Today.AddDays(days) && state.Remaining > 0)
                list.Add(new DueItem(due, loan.Name, Math.Min(state.Instalment, state.Remaining + Math.Round(state.Remaining * loan.Rate / 1200m, 2)), Currency,
                    Glyphs.Bank, loan.Color, "Loans", loan, due < DateTime.Today));
        }
        return list.OrderBy(d => d.Date).ToList();
    }

    // ----- loans -----

    /// <summary>Standard annuity instalment P·r / (1 − (1+r)^−n); a 0 % loan is split evenly.</summary>
    public static decimal Instalment(decimal principal, decimal yearlyRatePct, int months)
    {
        if (months <= 0 || principal <= 0) return 0;
        if (yearlyRatePct <= 0) return Math.Round(principal / months, 2);
        double r = (double)(yearlyRatePct / 1200m);
        double payment = (double)principal * r / (1 - Math.Pow(1 + r, -months));
        return Math.Round((decimal)payment, 2);
    }

    public static decimal InstalmentOf(MoneyLoan loan) => loan.Payment is > 0 ? loan.Payment.Value : Instalment(loan.Principal, loan.Rate, loan.TermMonths);

    /// <summary>The plan from the loan's own terms (not what was actually paid).</summary>
    public static List<AmortizationRow> Schedule(MoneyLoan loan)
    {
        var rows = new List<AmortizationRow>();
        var payment = InstalmentOf(loan);
        if (payment <= 0 || loan.TermMonths <= 0) return rows;
        var rate = loan.Rate / 1200m;
        var balance = loan.Principal;
        var date = FirstDue(loan);
        for (int i = 1; i <= Math.Min(loan.TermMonths, 600) && balance > 0.005m; i++, date = NextMonthDay(date, loan.PaymentDay))
        {
            var interest = Math.Round(balance * rate, 2);
            var principal = payment - interest;
            var pay = payment;
            if (principal > balance || i == loan.TermMonths) { principal = balance; pay = principal + interest; }
            if (principal <= 0) break; // the instalment doesn't even cover the interest
            balance = Math.Round(balance - principal, 2);
            rows.Add(new AmortizationRow(i, date, Math.Round(pay, 2), interest, Math.Round(principal, 2), balance));
        }
        return rows;
    }

    private static DateTime FirstDue(MoneyLoan loan)
    {
        var next = loan.StartDate.Date.AddMonths(1);
        return new DateTime(next.Year, next.Month, Math.Min(Math.Max(1, loan.PaymentDay), DateTime.DaysInMonth(next.Year, next.Month)));
    }

    private static DateTime NextMonthDay(DateTime date, int day)
    {
        var next = date.AddMonths(1);
        return new DateTime(next.Year, next.Month, Math.Min(Math.Max(1, day), DateTime.DaysInMonth(next.Year, next.Month)));
    }

    public LoanState LoanStateOf(MoneyLoan loan)
    {
        var payments = LoanPayments.Where(p => p.LoanId == loan.Id).ToList();
        var principalPaid = payments.Sum(p => p.Principal);
        var interestPaid = payments.Sum(p => p.Interest);
        var remaining = Math.Max(0, loan.Principal - loan.RepaidBefore - principalPaid);
        double progress = loan.Principal <= 0 ? 0 : (double)Math.Clamp((loan.RepaidBefore + principalPaid) / loan.Principal, 0m, 1m);
        DateTime? next = null;
        if (loan.Status == LoanStatus.Active && remaining > 0)
        {
            // The first instalment date after the last one paid — the one a regular payment was for (2.0.0), else its date —
            // or the first one of the loan.
            var last = payments.Where(p => !p.IsExtra).Select(p => (DateTime?)(p.ForDate ?? p.Date)).Max();
            var due = FirstDue(loan);
            if (last is { } l) while (due <= l.Date) due = NextMonthDay(due, loan.PaymentDay);
            next = due;
        }
        return new LoanState(loan, InstalmentOf(loan), principalPaid, interestPaid, remaining, progress, next, payments.Count);
    }

    // ----- suggestions (all learned from what you've entered) -----

    /// <summary>Payees for the payee box: those used in the chosen category first, then name matches, then the most used.</summary>
    public List<MoneyPayee> SuggestPayees(string? fragment, int? categoryId, int take = 8)
    {
        var f = (fragment ?? "").Trim();
        var inCategory = categoryId == null ? [] : Entries.Where(e => e.CategoryId == categoryId && e.PayeeId != null).GroupBy(e => e.PayeeId!.Value).ToDictionary(g => g.Key, g => g.Count());
        return Payees.Where(p => !p.IsArchived && (f.Length == 0 || p.Name.Contains(f, StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(p => inCategory.GetValueOrDefault(p.Id) > 0 || (categoryId != null && p.DefaultCategoryId == categoryId))
            .ThenByDescending(p => f.Length > 0 && p.Name.StartsWith(f, StringComparison.CurrentCultureIgnoreCase))
            .ThenByDescending(p => inCategory.GetValueOrDefault(p.Id))
            .ThenByDescending(p => p.UseCount).ThenByDescending(p => p.LastUsedAt)
            .Take(take).ToList();
    }

    /// <summary>Amounts paid before to this payee (or in this category): the most frequent first — a repeat coffee is one click.</summary>
    public List<decimal> SuggestAmounts(int? payeeId, int? categoryId, EntryDirection direction, int take = 5)
    {
        IEnumerable<MoneyEntry> source = Entries.Where(e => e.Direction == direction && e.Kind is EntryKind.Regular or EntryKind.Recurring);
        if (payeeId != null) source = source.Where(e => e.PayeeId == payeeId);
        else if (categoryId != null) source = source.Where(e => e.CategoryId == categoryId);
        else return [];
        return source.Take(400).GroupBy(e => e.Amount).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Max(e => e.Date)).Take(take).Select(g => g.Key).ToList();
    }

    /// <summary>Items for the item box: the chosen group's first, then name matches, then the most bought.</summary>
    public List<MoneyItem> SuggestItems(string? fragment, int? categoryId, int take = 8)
    {
        var f = (fragment ?? "").Trim();
        return Items.Where(i => !i.IsArchived && (f.Length == 0 || i.Name.Contains(f, StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(i => categoryId != null && i.CategoryId == categoryId)
            .ThenByDescending(i => f.Length > 0 && i.Name.StartsWith(f, StringComparison.CurrentCultureIgnoreCase))
            .ThenByDescending(i => i.UseCount).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(take).ToList();
    }

    /// <summary>What you buy most in a group, for one-click entry.</summary>
    public List<MoneyItem> TopItems(int? categoryId, int take = 12) =>
        categoryId == null ? [] : Items.Where(i => !i.IsArchived && i.CategoryId == categoryId).OrderByDescending(i => i.UseCount).ThenByDescending(i => i.LastUsedAt).Take(take).ToList();

    public MoneyPayee? FindPayee(string? name) => string.IsNullOrWhiteSpace(name) ? null : Payees.FirstOrDefault(p => string.Equals(p.Name.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase));
    public MoneyItem? FindItem(string? name) => string.IsNullOrWhiteSpace(name) ? null : Items.FirstOrDefault(i => string.Equals(i.Name.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase));
    public MoneyCategory? FindCategory(string? name) => string.IsNullOrWhiteSpace(name) ? null
        : Categories.FirstOrDefault(c => string.Equals(c.Name.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase))
          ?? Categories.FirstOrDefault(c => !c.IsArchived && c.Name.StartsWith(name.Trim(), StringComparison.CurrentCultureIgnoreCase));

    /// <summary>Best guess at a category for some text: a known payee's usual category, then the keyword rules.</summary>
    public int? GuessCategory(string? text, EntryDirection direction) => Ledger.GuessCategory(text, direction, Payees, Rules, Categories);
}

/// <summary>What a new (or edited) entry says; the service resolves names into payees and items and learns from it.</summary>
public sealed class EntryDraft
{
    public DateTime Date { get; set; } = DateTime.Today;
    public decimal Amount { get; set; }
    public EntryDirection Direction { get; set; }
    public EntryKind Kind { get; set; }
    public int? CategoryId { get; set; }
    /// <summary>A category by name when there's no id ("#snacks" typed in a basket): found, or created.</summary>
    public string? CategoryName { get; set; }
    public int? AccountId { get; set; }
    public int? TransferAccountId { get; set; }
    public string? PayeeName { get; set; }
    public string? ItemName { get; set; }
    public double? Quantity { get; set; }
    public string? Note { get; set; }
    public string? Tags { get; set; }
    public bool ExcludeFromTotals { get; set; }
    public int? SubscriptionId { get; set; }
    public int? PaymentId { get; set; }
    public int? LoanId { get; set; }
    public int? GoalId { get; set; }
    public string BatchId { get; set; } = "";
    public bool IsPrivate { get; set; }
    /// <summary>A document in the File vault (1.5.0).</summary>
    public int? VaultFileId { get; set; }
    /// <summary>2.0.0: the project it's for — 0 takes it off one; null leaves it as it was (what doesn't ask).</summary>
    public int? ProjectId { get; set; }
}

/// <summary>2.0.0: a project an entry can be for (one that's done only when the entry is for it already).</summary>
public sealed record ProjectChoice(int Id, string Name, bool IsOpen);

public sealed record ImportReport(int Imported, int Skipped, List<string> Problems);

/// <summary>A Money entry as the File vault shows it next to a document (1.5.0): "−€45.20 · Electricity Co" and its day, category, account.</summary>
public sealed record LinkedMoneyEntry(int EntryId, string Title, string Detail, bool HasDocument, DateTime Date = default);

/// <summary>
/// The Money ledger's reads and writes. Every write learns from what it saves — a payee's usual category, account and amount,
/// an item's group and price — which is what makes the next entry quicker.
/// </summary>
public sealed class Ledger
{
    private readonly DataStore _store;
    private readonly SettingsService _settings;

    public Ledger(DataStore store, SettingsService settings)
    {
        _store = store;
        _settings = settings;
    }

    /// <summary>Raised after any write (on the calling thread), so open pages can reload.</summary>
    public event Action? Changed;

    public void NotifyChanged() => Changed?.Invoke();

    public Task<LedgerData> LoadAsync()
    {
        var currency = _settings.Current.Currency;
        var startDay = _settings.Current.MoneyMonthStart;
        return _store.RunAsync(db => new LedgerData(
            db.MoneyAccounts.ToList(), db.MoneyCategories.ToList(), db.MoneyPayees.ToList(), db.MoneyItems.ToList(),
            db.MoneyEntries.OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToList(),
            db.MoneyBudgets.ToList(), db.MoneyRules.ToList(), db.MoneyGoals.ToList(), db.MoneyLoans.ToList(), db.LoanPayments.ToList(),
            db.Subscriptions.ToList(), currency, startDay, db.StockPortfolios.Where(p => !p.IsPractice && p.MoneyAccountId != null).ToList())
        {
            // 2.0.0: the projects an entry can be for (names are read here: they may be encrypted in the file)
            Projects = db.Projects.ToList().Select(p => new ProjectChoice(p.Id, p.Name, p.Status != ProjectStatus.Done))
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
        });
    }

    // ----- 2.0.0: a project's money -----

    /// <summary>The entries set to a project (newest first; no transfers) and what they come to: out, less what came back in.</summary>
    public async Task<(decimal Spent, List<LinkedMoneyEntry> Entries)> ForProjectAsync(int projectId)
    {
        var entries = await DescribeAsync(db => db.MoneyEntries.Where(e => e.ProjectId == projectId && e.Kind != EntryKind.Transfer)
            .OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToList());
        var spent = await _store.RunAsync(db => db.MoneyEntries.Where(e => e.ProjectId == projectId && e.Kind != EntryKind.Transfer).ToList().Sum(e => -e.Signed));
        return (spent, entries);
    }

    public Task<MoneyEntry?> EntryAsync(int id) => _store.RunAsync(db => db.MoneyEntries.FirstOrDefault(e => e.Id == id));

    // ----- first run -----

    private sealed record Seed(string Name, string Color, string Icon, LedgerCategoryKind Kind, string[] Keywords);

    private static readonly Seed[] DefaultCategories =
    [
        new("Groceries", "green", Glyphs.Cart, LedgerCategoryKind.Expense, ["supermarket", "grocery", "market", "lidl", "kaufland", "billa", "fantastico", "aldi", "tesco"]),
        new("Eating out", "orange", Glyphs.Coffee, LedgerCategoryKind.Expense, ["restaurant", "cafe", "coffee", "pizza", "burger", "bar", "pub", "bistro", "takeaway"]),
        new("Transport", "sky", Glyphs.Bus, LedgerCategoryKind.Expense, ["fuel", "petrol", "taxi", "uber", "bolt", "metro", "bus", "tram", "train", "parking"]),
        new("Home", "brown", Glyphs.Home, LedgerCategoryKind.Expense, ["rent", "mortgage", "repair", "furniture", "ikea"]),
        new("Utilities", "amber", Glyphs.Lightning, LedgerCategoryKind.Expense, ["electric", "water", "heating", "gas bill", "utility"]),
        new("Phone & internet", "cyan", Glyphs.Wifi, LedgerCategoryKind.Expense, ["internet", "mobile", "phone", "vivacom", "a1", "yettel", "telecom"]),
        new("Health", "red", Glyphs.Health, LedgerCategoryKind.Expense, ["pharmacy", "doctor", "dentist", "clinic", "hospital", "medicine"]),
        new("Personal care", "rose", Glyphs.Heart, LedgerCategoryKind.Expense, ["barber", "hairdresser", "cosmetics", "salon"]),
        new("Shopping", "terracotta", Glyphs.Shop, LedgerCategoryKind.Expense, ["clothes", "shoes", "amazon", "emag", "store", "mall"]),
        new("Entertainment", "blue", Glyphs.Game, LedgerCategoryKind.Expense, ["cinema", "concert", "game", "steam", "theatre", "ticket"]),
        new("Subscriptions", "teal", Glyphs.Repeat, LedgerCategoryKind.Expense, ["netflix", "spotify", "youtube", "subscription", "icloud", "dropbox"]),
        new("Education", "frost", Glyphs.Education, LedgerCategoryKind.Expense, ["course", "book", "tuition", "training"]),
        new("Travel", "emerald", Glyphs.Airplane, LedgerCategoryKind.Expense, ["hotel", "airbnb", "flight", "airline", "booking"]),
        new("Insurance", "slate", Glyphs.Shield, LedgerCategoryKind.Expense, ["insurance", "policy"]),
        new("Taxes & fees", "slate", Glyphs.Calculator, LedgerCategoryKind.Expense, ["tax", "fee", "fine", "bank fee"]),
        new("Gifts & charity", "rose", Glyphs.Charity, LedgerCategoryKind.Expense, ["gift", "donation", "charity"]),
        new("Loan payments", "slate", Glyphs.Bank, LedgerCategoryKind.Expense, ["loan", "instalment", "installment"]),
        new("Other", "slate", Glyphs.Tag, LedgerCategoryKind.Expense, []),
        new("Salary", "green", Glyphs.Work, LedgerCategoryKind.Income, ["salary", "payroll", "wage"]),
        new("Freelance", "teal", Glyphs.Laptop, LedgerCategoryKind.Income, ["freelance", "invoice", "consulting"]),
        new("Investments", "blue", Glyphs.Market, LedgerCategoryKind.Income, ["dividend", "interest"]),
        new("Refunds", "cyan", Glyphs.Undo, LedgerCategoryKind.Income, ["refund", "reimbursement", "cashback"]),
        new("Other income", "lime", Glyphs.Add, LedgerCategoryKind.Income, []),
    ];

    /// <summary>
    /// Puts a starting set of categories, keyword rules and three accounts in place the first time the ledger is opened, so
    /// the entry screens aren't empty. Only once: anything deleted later stays deleted.
    /// </summary>
    public async Task<bool> SeedAsync()
    {
        if (_settings.Current.MoneyLedgerSeeded) return false;
        await _store.RunAsync(db =>
        {
            // Data that came in another way (an import, an older copy) means the ledger has been started already.
            if (db.MoneyCategories.IgnoreQueryFilters().Any() || db.MoneyAccounts.IgnoreQueryFilters().Any()) return;
            int order = 0;
            var created = new List<(MoneyCategory Category, string[] Keywords)>();
            foreach (var s in DefaultCategories)
            {
                var c = new MoneyCategory { Name = s.Name, Color = s.Color, Icon = s.Icon, Kind = s.Kind, SortOrder = order++ };
                db.MoneyCategories.Add(c);
                created.Add((c, s.Keywords));
            }
            db.MoneyAccounts.AddRange(
                new MoneyAccount { Name = "Cash", Type = MoneyAccountType.Cash, Color = "green", IsDefault = true, SortOrder = 0 },
                new MoneyAccount { Name = "Bank card", Type = MoneyAccountType.Checking, Color = "sky", SortOrder = 1 },
                new MoneyAccount { Name = "Savings", Type = MoneyAccountType.Savings, Color = "amber", SortOrder = 2 });
            db.SaveChanges();
            foreach (var (c, keywords) in created)
                foreach (var k in keywords)
                    db.MoneyRules.Add(new MoneyRule { Keyword = k, CategoryId = c.Id, Weight = 10 });
            db.SaveChanges();
        });
        _settings.Current.MoneyLedgerSeeded = true;
        Changed?.Invoke();
        return true;
    }

    // ----- entries -----

    /// <summary>Saves new entries together (a basket lands completely or not at all) and learns from them.</summary>
    public async Task<List<MoneyEntry>> AddAsync(IReadOnlyList<EntryDraft> drafts)
    {
        var saved = await _store.RunAsync(db =>
        {
            var ctx = new LearnContext(db);
            var list = new List<MoneyEntry>();
            foreach (var d in drafts.Where(d => d.Amount != 0 || d.Kind == EntryKind.Adjustment))
            {
                var entry = new MoneyEntry();
                ctx.Apply(entry, d, learn: true);
                db.MoneyEntries.Add(entry);
                list.Add(entry);
            }
            db.SaveChanges();
            return list;
        });
        Changed?.Invoke();
        return saved;
    }

    public async Task<MoneyEntry> AddAsync(EntryDraft draft) => (await AddAsync([draft])).First();

    // ----- documents from the File vault (1.5.0) -----

    /// <summary>The entries that point at a vault file (its invoice or receipt), newest first.</summary>
    public Task<List<LinkedMoneyEntry>> EntriesForDocumentAsync(int fileId) => DescribeAsync(db => db.MoneyEntries.Where(e => e.VaultFileId == fileId)
        .OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToList());

    /// <summary>Entries to link a document to: the closest by amount (when there is one) and by day first.</summary>
    public async Task<List<LinkedMoneyEntry>> EntriesNearAsync(decimal? amount, DateTime day, int count = 60)
    {
        var all = await DescribeAsync(db =>
        {
            var list = db.MoneyEntries.Where(e => e.Kind != EntryKind.Transfer).OrderByDescending(e => e.Date).Take(4000).ToList();
            return list.OrderBy(e => (amount is { } a && a != 0 ? (double)Math.Min(1m, Math.Abs(e.Amount - Math.Abs(a)) / Math.Max(1m, Math.Abs(a))) * 60 : 0)
                                     + Math.Min(60, Math.Abs((e.Date - day.Date).TotalDays)))
                .ThenByDescending(e => e.Date).Take(count).ToList();
        });
        return all;
    }

    /// <summary>Points an entry at a vault file (null: none). Only that column is written.</summary>
    public async Task SetDocumentAsync(int entryId, int? fileId)
    {
        await _store.RunAsync(db => db.MoneyEntries.IgnoreQueryFilters().Where(e => e.Id == entryId).ExecuteUpdate(s => s.SetProperty(e => e.VaultFileId, fileId)));
        Changed?.Invoke();
    }

    private Task<List<LinkedMoneyEntry>> DescribeAsync(Func<AppDbContext, List<MoneyEntry>> pick)
    {
        var currency = _settings.Current.Currency;
        return _store.RunAsync(db =>
        {
            var entries = pick(db);
            var payees = db.MoneyPayees.ToDictionary(p => p.Id, p => p.Name);
            var categories = db.MoneyCategories.ToDictionary(c => c.Id, c => c.Name);
            var accounts = db.MoneyAccounts.ToDictionary(a => a.Id, a => a.Name);
            return entries.Select(e =>
            {
                var who = e.PayeeId is int p && payees.TryGetValue(p, out var pn) ? pn : e.ItemName.Length > 0 ? e.ItemName : e.Note;
                var title = Amounts.Signed(e.Signed, currency) + (who.Length > 0 ? " · " + who : "");
                var detail = string.Join(" · ", new[]
                {
                    Format.Date(e.Date), e.CategoryId is int c && categories.TryGetValue(c, out var cn) ? cn : "", e.AccountId is int a && accounts.TryGetValue(a, out var an) ? an : ""
                }.Where(x => x.Length > 0));
                return new LinkedMoneyEntry(e.Id, title, detail, e.VaultFileId != null, e.Date);
            }).ToList();
        });
    }

    /// <summary>Saves changes to an entry. Editing teaches payees and items too, without counting as another purchase.</summary>
    public async Task UpdateAsync(MoneyEntry entry, EntryDraft draft)
    {
        await _store.RunAsync(db =>
        {
            var tracked = db.MoneyEntries.IgnoreQueryFilters().AsTracking().FirstOrDefault(e => e.Id == entry.Id);
            if (tracked == null) return;
            new LearnContext(db).Apply(tracked, draft, learn: false);
            tracked.UpdatedAt = DateTime.Now;
            db.SaveChanges();
        });
        Changed?.Invoke();
    }

    /// <summary>
    /// Deletes entries. A loan repayment takes its payment record with it; a loan payout is unlinked; a bill's payment stays in
    /// its history (it was paid) but no longer points at the entry. Returns what's needed to undo it.
    /// </summary>
    public async Task<Func<Task>> DeleteAsync(IReadOnlyList<MoneyEntry> entries, bool bin = true)
    {
        var ids = entries.Select(e => e.Id).ToHashSet();
        var removedPayments = new List<LoanPayment>();
        var unlinkedBills = new List<(int Payment, int Entry)>();
        var unlinkedPayouts = new List<(int Loan, int Entry, int? Account)>();
        Action<AppDbContext> work = db =>
        {
            foreach (var p in db.Payments.IgnoreQueryFilters().AsTracking().Where(p => p.EntryId != null && ids.Contains(p.EntryId.Value)).ToList())
            {
                unlinkedBills.Add((p.Id, p.EntryId!.Value));
                p.EntryId = null;
            }
            var loanPayments = db.LoanPayments.IgnoreQueryFilters().Where(p => p.EntryId != null && ids.Contains(p.EntryId.Value)).ToList();
            removedPayments.AddRange(loanPayments);
            db.LoanPayments.RemoveRange(loanPayments);
            foreach (var loan in db.MoneyLoans.IgnoreQueryFilters().AsTracking().ToList())
            {
                if (loan.PayoutEntryId is int pid && ids.Contains(pid))
                {
                    unlinkedPayouts.Add((loan.Id, pid, loan.PayoutAccountId));
                    loan.PayoutEntryId = null;
                    loan.PayoutAccountId = null;
                }
                if (loan.Status == LoanStatus.PaidOff && loanPayments.Any(p => p.LoanId == loan.Id)) loan.Status = LoanStatus.Active;
            }
            db.MoneyEntries.RemoveRange(db.MoneyEntries.IgnoreQueryFilters().Where(e => ids.Contains(e.Id)).ToList());
            db.SaveChanges();
        };
        // 2.0.0: into Recently deleted, as one entry — not when it takes back what was just added (a basket)
        if (bin) await _store.BinAsync(entries, work);
        else await _store.RunAsync(work);
        Changed?.Invoke();
        var copies = entries.ToList();
        return async () =>
        {
            await _store.RunAsync(db =>
            {
                foreach (var e in copies) db.Entry(e).State = EntityState.Added;
                foreach (var p in removedPayments) db.Entry(p).State = EntityState.Added;
                db.SaveChanges();
                foreach (var (payment, entry) in unlinkedBills)
                    db.Payments.IgnoreQueryFilters().Where(p => p.Id == payment).ExecuteUpdate(s => s.SetProperty(p => p.EntryId, entry));
                foreach (var (loan, entry, account) in unlinkedPayouts)
                    db.MoneyLoans.IgnoreQueryFilters().Where(l => l.Id == loan).ExecuteUpdate(s => s.SetProperty(l => l.PayoutEntryId, entry).SetProperty(l => l.PayoutAccountId, account));
            });
            Changed?.Invoke();
        };
    }

    /// <summary>Money moved between two of your accounts: one row, minus on one side and plus on the other.</summary>
    public async Task<MoneyEntry> TransferAsync(DateTime date, decimal amount, int fromId, int toId, string? note, bool countAsSpending, MoneyEntry? existing = null)
    {
        var draft = new EntryDraft
        {
            Date = date, Amount = amount, Direction = EntryDirection.Expense, Kind = EntryKind.Transfer, AccountId = fromId, TransferAccountId = toId,
            Note = note, ExcludeFromTotals = !countAsSpending, IsPrivate = existing?.IsPrivate ?? false
        };
        if (existing == null) return await AddAsync(draft);
        await UpdateAsync(existing, draft);
        return existing;
    }

    // ----- everything else: accounts, categories, budgets, rules, goals, loans, payees, items -----

    public async Task SaveAsync<T>(T entity) where T : Entity
    {
        entity.UpdatedAt = DateTime.Now;
        if (entity.Id == 0) await _store.AddAsync(entity);
        else await _store.UpdateAsync(entity);
        Changed?.Invoke();
    }

    public async Task SaveAllAsync<T>(IReadOnlyList<T> entities) where T : Entity
    {
        foreach (var e in entities) e.UpdatedAt = DateTime.Now;
        await _store.UpdateRangeAsync(entities);
        Changed?.Invoke();
    }

    public async Task DeleteAsync<T>(T entity) where T : Entity
    {
        await _store.DeleteAsync(entity);
        Changed?.Invoke();
    }

    public Task<int> EntryCountAsync(Func<MoneyEntry, bool> match) => _store.RunAsync(db => db.MoneyEntries.IgnoreQueryFilters().AsEnumerable().Count(match));

    /// <summary>Folds one payee into another: its entries move over, then it's deleted.</summary>
    public async Task MergePayeesAsync(MoneyPayee from, MoneyPayee into)
    {
        await _store.RunAsync(db =>
        {
            db.MoneyEntries.IgnoreQueryFilters().Where(e => e.PayeeId == from.Id).ExecuteUpdate(s => s.SetProperty(e => e.PayeeId, into.Id));
            var target = db.MoneyPayees.IgnoreQueryFilters().AsTracking().FirstOrDefault(p => p.Id == into.Id);
            if (target != null) target.UseCount += from.UseCount;
            db.MoneyPayees.IgnoreQueryFilters().Where(p => p.Id == from.Id).ExecuteDelete();
            db.SaveChanges();
        });
        Changed?.Invoke();
    }

    // ----- loans -----

    /// <summary>
    /// Keeps a loan's payout in the ledger in step with the loan. Borrowing isn't income: the cash comes in and an equal debt
    /// appears, so it's recorded as a transfer-like entry left out of the totals — net worth doesn't move.
    /// </summary>
    public async Task SaveLoanAsync(MoneyLoan loan)
    {
        loan.UpdatedAt = DateTime.Now;
        await _store.RunAsync(db =>
        {
            if (loan.Id == 0) { db.MoneyLoans.Add(loan); db.SaveChanges(); }
            var existing = loan.PayoutEntryId is int id ? db.MoneyEntries.IgnoreQueryFilters().AsTracking().FirstOrDefault(e => e.Id == id) : null;
            if (loan.PayoutAccountId == null)
            {
                if (existing != null) db.MoneyEntries.Remove(existing);
                loan.PayoutEntryId = null;
            }
            else
            {
                var entry = existing ?? new MoneyEntry();
                entry.Date = loan.StartDate.Date;
                entry.Amount = loan.Principal;
                entry.Direction = loan.IsLentOut ? EntryDirection.Expense : EntryDirection.Income;
                entry.Kind = EntryKind.Loan;
                entry.ExcludeFromTotals = true;
                entry.AccountId = loan.PayoutAccountId;
                entry.LoanId = loan.Id;
                entry.Note = loan.IsLentOut ? $"Lent out — {loan.Name}" : $"Loan received — {loan.Name}";
                entry.IsPrivate = loan.IsPrivate;
                if (existing == null) { db.MoneyEntries.Add(entry); db.SaveChanges(); }
                loan.PayoutEntryId = entry.Id;
            }
            db.MoneyLoans.Update(loan);
            db.SaveChanges();
        });
        Changed?.Invoke();
    }

    /// <summary>
    /// A repayment: interest on what's still owed (none on an extra payment), the rest off the principal, and an entry in the
    /// ledger. A regular one pays the instalment due next (2.0.0: kept with it, so one paid early isn't asked for again).
    /// </summary>
    public async Task<LoanPayment> PayLoanAsync(MoneyLoan loan, LedgerData data, decimal amount, DateTime date, bool extra, string? note)
    {
        var state = data.LoanStateOf(loan);
        var interest = extra ? 0m : Math.Min(amount, Math.Round(state.Remaining * loan.Rate / 1200m, 2));
        var principal = Math.Min(amount - interest, state.Remaining);
        var payment = new LoanPayment
        {
            LoanId = loan.Id, Date = date.Date, Amount = amount, Interest = interest, Principal = principal, IsExtra = extra, Note = note ?? "",
            ForDate = extra ? null : state.NextDue?.Date
        };
        await _store.RunAsync(db =>
        {
            var ctx = new LearnContext(db);
            var entry = new MoneyEntry();
            ctx.Apply(entry, new EntryDraft
            {
                Date = date, Amount = amount, Kind = EntryKind.Loan, LoanId = loan.Id, CategoryId = loan.CategoryId, AccountId = loan.AccountId,
                Direction = loan.IsLentOut ? EntryDirection.Income : EntryDirection.Expense,
                Note = string.IsNullOrWhiteSpace(note) ? $"{(loan.IsLentOut ? "Repaid to me" : "Loan payment")} — {loan.Name}" : note, IsPrivate = loan.IsPrivate
            }, learn: false);
            db.MoneyEntries.Add(entry);
            db.SaveChanges();
            payment.EntryId = entry.Id;
            db.LoanPayments.Add(payment);
            if (state.Remaining - principal <= 0.005m)
            {
                var tracked = db.MoneyLoans.IgnoreQueryFilters().AsTracking().FirstOrDefault(l => l.Id == loan.Id);
                if (tracked != null) tracked.Status = LoanStatus.PaidOff;
            }
            db.SaveChanges();
        });
        Changed?.Invoke();
        return payment;
    }

    /// <summary>A payment and its entry go (to the bin — or, <paramref name="bin"/> false, for good: an Undo right after).</summary>
    public async Task DeleteLoanPaymentAsync(LoanPayment payment, bool bin = true)
    {
        void Delete(AppDbContext db)
        {
            if (payment.EntryId is int id) db.MoneyEntries.IgnoreQueryFilters().Where(e => e.Id == id).ExecuteDelete();
            db.LoanPayments.IgnoreQueryFilters().Where(p => p.Id == payment.Id).ExecuteDelete();
            var loan = db.MoneyLoans.IgnoreQueryFilters().AsTracking().FirstOrDefault(l => l.Id == payment.LoanId);
            if (loan is { Status: LoanStatus.PaidOff }) loan.Status = LoanStatus.Active;
            db.SaveChanges();
        }
        if (bin) await _store.BinAsync(payment, Delete);
        else await _store.RunAsync(Delete);
        Changed?.Invoke();
    }

    /// <summary>Deletes a loan and every entry it produced (the payout and the repayments).</summary>
    public async Task DeleteLoanAsync(MoneyLoan loan)
    {
        await _store.BinAsync(loan, db =>
        {
            db.MoneyEntries.IgnoreQueryFilters().Where(e => e.LoanId == loan.Id).ExecuteDelete();
            db.MoneyLoans.IgnoreQueryFilters().Where(l => l.Id == loan.Id).ExecuteDelete();
        });
        Changed?.Invoke();
    }

    // ----- bills and subscriptions -----

    /// <summary>Writes the ledger entry for a payment of a bill or subscription (when it has an account to pay from).</summary>
    public async Task<MoneyEntry?> PostPaymentAsync(Subscription s, Payment payment, decimal amount)
    {
        if (s.AccountId == null) return null;
        var entry = await AddAsync(new EntryDraft
        {
            Date = payment.Date, Amount = amount, Direction = EntryDirection.Expense, Kind = EntryKind.Recurring, AccountId = s.AccountId,
            CategoryId = s.LedgerCategoryId, PayeeName = s.Name, SubscriptionId = s.Id, PaymentId = payment.Id, IsPrivate = s.IsPrivate,
            Note = s.Currency != _settings.Current.Currency ? $"{Subscription.FormatMoney(payment.Amount, payment.Currency)}" : null
        });
        payment.EntryId = entry.Id;
        await _store.UpdateAsync(payment);
        return entry;
    }

    /// <summary>Removes a payment and the ledger entry it wrote.</summary>
    public async Task DeletePaymentAsync(Payment payment)
    {
        await _store.BinAsync(payment, db =>
        {
            if (payment.EntryId is int id) db.MoneyEntries.IgnoreQueryFilters().Where(e => e.Id == id).ExecuteDelete();
            db.Payments.IgnoreQueryFilters().Where(p => p.Id == payment.Id).ExecuteDelete();
        });
        Changed?.Invoke();
    }

    // ----- CSV -----

    private static readonly string[] CsvHeader = ["Date", "Direction", "Amount", "Category", "Account", "Payee", "Item", "Quantity", "Note", "Tags", "Kind", "TransferTo"];

    /// <summary>The same columns as the Finance Tracker export (plus where a transfer went), so either can read the other's file.</summary>
    public static string ExportCsv(LedgerData data, IEnumerable<MoneyEntry> entries)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', CsvHeader));
        foreach (var e in entries.OrderBy(e => e.Date).ThenBy(e => e.Id))
        {
            sb.AppendLine(string.Join(',',
                e.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), e.Direction.ToString(), e.Amount.ToString("F2", CultureInfo.InvariantCulture),
                Csv(e.CategoryId == null ? "" : data.CategoryName(e.CategoryId)), Csv(data.AccountName(e.AccountId)), Csv(data.PayeeName(e.PayeeId)), Csv(e.ItemName),
                e.Quantity?.ToString("0.##", CultureInfo.InvariantCulture) ?? "", Csv(e.Note), Csv(e.Tags.Replace(',', ';')), e.Kind.ToString(), Csv(data.AccountName(e.TransferAccountId))));
        }
        return sb.ToString();
    }

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    /// <summary>
    /// Reads a ledger CSV: Date and Amount are required; Direction, Category, Account, Payee, Item, Quantity, Note, Tags, Kind and
    /// TransferTo are used when present. A negative amount without a direction is money out. Unknown categories and accounts are created.
    /// </summary>
    public async Task<ImportReport> ImportCsvAsync(string text)
    {
        var rows = CsvService.ReadRows(text);
        var problems = new List<string>();
        if (rows.Count < 2) return new ImportReport(0, 0, ["The file has no rows to import."]);
        var header = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Col(params string[] names) => names.Select(n => header.IndexOf(n)).FirstOrDefault(i => i >= 0, -1);
        int iDate = Col("date"), iAmount = Col("amount", "sum", "value");
        if (iDate < 0 || iAmount < 0) return new ImportReport(0, 0, ["The file needs at least a Date and an Amount column."]);
        int iDir = Col("direction", "type"), iCat = Col("category", "group"), iAcc = Col("account"), iPayee = Col("payee", "merchant", "store", "shop"),
            iItem = Col("item"), iQty = Col("quantity", "count", "qty"), iNote = Col("note", "notes", "description", "memo"), iTags = Col("tags"), iKind = Col("kind"),
            iTo = Col("transferto", "to account");
        int skipped = 0;
        var drafts = new List<(EntryDraft Draft, string Category, string Account, string To)>();
        var newCategories = new Dictionary<string, LedgerCategoryKind>(StringComparer.CurrentCultureIgnoreCase);
        var newAccounts = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var batch = "import-" + DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        for (int r = 1; r < rows.Count; r++)
        {
            var row = rows[r];
            string Cell(int i) => i >= 0 && i < row.Length ? row[i].Trim() : "";
            if (row.All(string.IsNullOrWhiteSpace)) continue;
            if (!TryDate(Cell(iDate), out var date)) { problems.Add($"Row {r + 1}: can't read the date “{Cell(iDate)}”."); skipped++; continue; }
            if (Amounts.Parse(Cell(iAmount)) is not { } amount || amount == 0) { problems.Add($"Row {r + 1}: can't read the amount “{Cell(iAmount)}”."); skipped++; continue; }
            var dirText = Cell(iDir);
            var direction = dirText.Length > 0
                ? dirText.StartsWith("in", StringComparison.OrdinalIgnoreCase) || dirText.StartsWith("cred", StringComparison.OrdinalIgnoreCase) ? EntryDirection.Income : EntryDirection.Expense
                : amount > 0 ? EntryDirection.Income : EntryDirection.Expense;
            var kind = Enum.TryParse<EntryKind>(Cell(iKind), true, out var k) ? k : EntryKind.Regular;
            if (kind is EntryKind.Recurring or EntryKind.Loan or EntryKind.Goal or EntryKind.Gamble or EntryKind.Stocks) kind = EntryKind.Regular; // the links don't travel
            var category = Cell(iCat);
            if (category.Length > 0) newCategories.TryAdd(category, direction == EntryDirection.Income ? LedgerCategoryKind.Income : LedgerCategoryKind.Expense);
            var account = Cell(iAcc);
            if (account.Length > 0) newAccounts.Add(account);
            var to = Cell(iTo);
            if (to.Length > 0) newAccounts.Add(to);
            // Category and account names are turned into ids once they exist.
            drafts.Add((new EntryDraft
            {
                Date = date, Amount = Math.Abs(amount), Direction = kind == EntryKind.Transfer ? EntryDirection.Expense : direction, Kind = kind,
                PayeeName = Cell(iPayee), ItemName = Cell(iItem), Note = Cell(iNote), Tags = Cell(iTags).Replace(';', ',').Replace('|', ','), BatchId = batch,
                Quantity = Amounts.Parse(Cell(iQty)) is { } q && q > 0 ? (double)q : null, ExcludeFromTotals = kind == EntryKind.Transfer
            }, category, account, to));
        }
        if (drafts.Count == 0) return new ImportReport(0, skipped, problems);

        await _store.RunAsync(db =>
        {
            var categories = db.MoneyCategories.IgnoreQueryFilters().AsTracking().ToList();
            var accounts = db.MoneyAccounts.IgnoreQueryFilters().AsTracking().ToList();
            double order = categories.Count == 0 ? 0 : categories.Max(c => c.SortOrder) + 1;
            foreach (var (name, kind) in newCategories)
                if (!categories.Any(c => string.Equals(c.Name, name, StringComparison.CurrentCultureIgnoreCase)))
                {
                    var c = new MoneyCategory { Name = name, Kind = kind, Color = Palettes.Tags[categories.Count % Palettes.Tags.Count].Key, SortOrder = order++ };
                    db.MoneyCategories.Add(c);
                    categories.Add(c);
                }
            double aOrder = accounts.Count == 0 ? 0 : accounts.Max(a => a.SortOrder) + 1;
            foreach (var name in newAccounts)
                if (!accounts.Any(a => string.Equals(a.Name, name, StringComparison.CurrentCultureIgnoreCase)))
                {
                    var a = new MoneyAccount { Name = name, Type = GuessAccountType(name), Color = Palettes.Tags[(accounts.Count + 3) % Palettes.Tags.Count].Key, SortOrder = aOrder++, IsDefault = accounts.Count == 0 };
                    db.MoneyAccounts.Add(a);
                    accounts.Add(a);
                }
            db.SaveChanges();
            int? Cat(string name) => name.Length == 0 ? null : categories.First(c => string.Equals(c.Name, name, StringComparison.CurrentCultureIgnoreCase)).Id;
            int? Acc(string name) => name.Length == 0 ? null : accounts.First(a => string.Equals(a.Name, name, StringComparison.CurrentCultureIgnoreCase)).Id;
            var ctx = new LearnContext(db);
            foreach (var (d, category, account, to) in drafts)
            {
                d.CategoryId = Cat(category);
                d.AccountId = Acc(account);
                d.TransferAccountId = d.Kind == EntryKind.Transfer ? Acc(to) : null;
                if (d.Kind == EntryKind.Transfer && d.TransferAccountId == null) d.Kind = EntryKind.Regular; // where it went is unknown: keep it out of the totals only
                var entry = new MoneyEntry();
                ctx.Apply(entry, d, learn: true);
                db.MoneyEntries.Add(entry);
            }
            db.SaveChanges();
        });
        Changed?.Invoke();
        return new ImportReport(drafts.Count, skipped, problems);
    }

    private static bool TryDate(string text, out DateTime date)
    {
        string[] formats = ["yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "d/M/yyyy", "yyyy/MM/dd", "MM/dd/yyyy"];
        return DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
               || DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out date)
               || DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static MoneyAccountType GuessAccountType(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("cash") || n.Contains("wallet")) return MoneyAccountType.Cash;
        if (n.Contains("saving")) return MoneyAccountType.Savings;
        if (n.Contains("credit")) return MoneyAccountType.CreditCard;
        if (n.Contains("invest") || n.Contains("broker")) return MoneyAccountType.Investment;
        return MoneyAccountType.Checking;
    }

    /// <summary>Best guess at a category for some text: a known payee's usual category, then the keyword rules (the heaviest, longest match).</summary>
    public static int? GuessCategory(string? text, EntryDirection direction, IEnumerable<MoneyPayee> payees, IEnumerable<MoneyRule> rules, IEnumerable<MoneyCategory> categories)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim().ToLowerInvariant();
        var payee = payees.Where(p => p.DefaultCategoryId != null && p.Name.Length > 1 && t.Contains(p.Name.Trim().ToLowerInvariant()))
            .OrderByDescending(p => p.Name.Length).ThenByDescending(p => p.UseCount).FirstOrDefault();
        if (payee != null) return payee.DefaultCategoryId;
        var fits = categories.Where(c => c.Fits(direction) && !c.IsArchived).Select(c => c.Id).ToHashSet();
        return rules.Where(r => fits.Contains(r.CategoryId) && r.Keyword.Length > 0 && ContainsWord(t, r.Keyword.Trim().ToLowerInvariant()))
            .OrderByDescending(r => r.Weight).ThenByDescending(r => r.Keyword.Length).Select(r => (int?)r.CategoryId).FirstOrDefault();
    }

    /// <summary>"bar" matches "the bar" and "bar-b-q" but not "barber".</summary>
    private static bool ContainsWord(string text, string keyword)
    {
        int i = 0;
        while ((i = text.IndexOf(keyword, i, StringComparison.Ordinal)) >= 0)
        {
            bool startOk = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
            int end = i + keyword.Length;
            bool endOk = end >= text.Length || !char.IsLetterOrDigit(text[end]) || keyword.Length >= 5;
            if (startOk && endOk) return true;
            i++;
        }
        return false;
    }

    /// <summary>Resolves names into payees and items within one database context (so a basket shares them) and learns from entries.</summary>
    private sealed class LearnContext(AppDbContext db)
    {
        private List<MoneyPayee>? _payees;
        private List<MoneyItem>? _items;
        private List<MoneyAccount>? _accounts;
        private List<MoneyCategory>? _categories;
        private List<MoneyRule>? _rules;

        private List<MoneyPayee> Payees => _payees ??= db.MoneyPayees.IgnoreQueryFilters().AsTracking().ToList();
        private List<MoneyItem> Items => _items ??= db.MoneyItems.IgnoreQueryFilters().AsTracking().ToList();
        private List<MoneyAccount> Accounts => _accounts ??= db.MoneyAccounts.ToList();
        private List<MoneyCategory> Categories => _categories ??= db.MoneyCategories.ToList();
        private List<MoneyRule> Rules => _rules ??= db.MoneyRules.ToList();

        public void Apply(MoneyEntry entry, EntryDraft d, bool learn)
        {
            var payee = Resolve(Payees, d.PayeeName, n => { var p = new MoneyPayee { Name = n }; db.MoneyPayees.Add(p); return p; });
            var item = Resolve(Items, d.ItemName, n => { var i = new MoneyItem { Name = n }; db.MoneyItems.Add(i); return i; });
            // Saves new payees and items so their ids exist for the entry.
            if (payee is { Id: 0 } || item is { Id: 0 }) db.SaveChanges();

            var categoryId = d.CategoryId;
            if (categoryId == null && !string.IsNullOrWhiteSpace(d.CategoryName))
            {
                var name = d.CategoryName.Trim();
                var found = Categories.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.CurrentCultureIgnoreCase));
                if (found == null)
                {
                    found = new MoneyCategory
                    {
                        Name = char.ToUpper(name[0]) + name[1..], Kind = d.Direction == EntryDirection.Income ? LedgerCategoryKind.Income : LedgerCategoryKind.Expense,
                        Color = Palettes.Tags[Categories.Count % Palettes.Tags.Count].Key, SortOrder = Categories.Count == 0 ? 0 : Categories.Max(c => c.SortOrder) + 1
                    };
                    db.MoneyCategories.Add(found);
                    db.SaveChanges();
                    Categories.Add(found);
                }
                categoryId = found.Id;
            }
            if (categoryId == null && d.Kind is EntryKind.Regular or EntryKind.Recurring)
                categoryId = item?.CategoryId ?? payee?.DefaultCategoryId
                             ?? GuessCategory($"{d.PayeeName} {d.ItemName} {d.Note}", d.Direction, Payees, Rules, Categories);
            var accountId = d.AccountId ?? (d.Kind == EntryKind.Transfer ? null : payee?.DefaultAccountId)
                            ?? Accounts.Where(a => !a.IsArchived).OrderByDescending(a => a.IsDefault).ThenBy(a => a.SortOrder).Select(a => (int?)a.Id).FirstOrDefault();

            entry.Date = d.Date.Date;
            entry.Amount = d.Amount;
            entry.Direction = d.Direction;
            entry.Kind = d.Kind;
            entry.CategoryId = categoryId;
            entry.AccountId = accountId;
            entry.TransferAccountId = d.Kind == EntryKind.Transfer ? d.TransferAccountId : null;
            entry.PayeeId = payee?.Id;
            entry.ItemId = item?.Id;
            entry.ItemName = item?.Name ?? (d.ItemName ?? "").Trim();
            entry.Quantity = d.Quantity is > 0 and not 1 ? d.Quantity : null;
            entry.Note = (d.Note ?? "").Trim();
            entry.Tags = string.Join(", ", (d.Tags ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.CurrentCultureIgnoreCase));
            entry.ExcludeFromTotals = d.ExcludeFromTotals;
            entry.SubscriptionId = d.SubscriptionId ?? entry.SubscriptionId;
            entry.PaymentId = d.PaymentId ?? entry.PaymentId;
            entry.LoanId = d.LoanId ?? entry.LoanId;
            entry.GoalId = d.GoalId ?? entry.GoalId;
            if (d.BatchId.Length > 0) entry.BatchId = d.BatchId;
            entry.IsPrivate = d.IsPrivate;
            entry.VaultFileId = d.VaultFileId;
            if (d.ProjectId is { } project) entry.ProjectId = project == 0 ? null : project;

            if (payee != null)
            {
                if (learn)
                {
                    payee.UseCount++;
                    payee.Average = payee.Average is { } avg ? Math.Round((avg * (payee.UseCount - 1) + d.Amount) / payee.UseCount, 2) : d.Amount;
                }
                else if (payee.UseCount == 0) { payee.UseCount = 1; payee.Average = d.Amount; }
                payee.LastAmount = d.Amount;
                payee.LastUsedAt = DateTime.Now;
                payee.DefaultCategoryId ??= categoryId;
                if (d.Kind != EntryKind.Transfer) payee.DefaultAccountId ??= accountId;
            }
            if (item != null)
            {
                var count = d.Quantity is > 0 ? (decimal)d.Quantity.Value : 1m;
                var unit = Math.Round(d.Amount / count, 2);
                if (learn)
                {
                    item.UseCount++;
                    item.AveragePrice = item.AveragePrice is { } avg ? Math.Round((avg * (item.UseCount - 1) + unit) / item.UseCount, 2) : unit;
                }
                else if (item.UseCount == 0) { item.UseCount = 1; item.AveragePrice = unit; }
                item.LastPrice = unit;
                item.LastQuantity = (double)count;
                item.LastUsedAt = DateTime.Now;
                // An item follows the group it was last filed under.
                if (categoryId != null) item.CategoryId = categoryId;
            }
        }

        private static T? Resolve<T>(List<T> list, string? name, Func<string, T> create) where T : Entity
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var n = name.Trim();
            var found = list.FirstOrDefault(x => string.Equals(NameOf(x).Trim(), n, StringComparison.CurrentCultureIgnoreCase));
            if (found != null) return found;
            var created = create(n);
            list.Add(created);
            return created;
        }

        private static string NameOf(Entity e) => e switch { MoneyPayee p => p.Name, MoneyItem i => i.Name, _ => "" };
    }
}
