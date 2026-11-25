using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>A budget with how the last months went (a dot each: kept or broken).</summary>
public sealed record BudgetRow(BudgetLine Line, IReadOnlyList<bool> History)
{
    public bool HasHistory => History.Count > 0;
    public string HistoryText => History.Count == 0 ? "" : $"Kept {History.Count(h => h)} of the last {History.Count} months";
}

/// <summary>Money → Budgets: monthly caps on what categories cost, for any month.</summary>
public sealed partial class MoneyBudgetsViewModel(MoneyViewModel owner) : MoneySection(owner)
{
    public override string Key => "Budgets";
    public override string Title => "Budgets";
    public override string Glyph => Glyphs.PieChart;
    public override string? Badge => _over > 0 ? _over.ToString() : null;
    private int _over;

    [ObservableProperty] private DateTime _anchor = DateTime.Today;
    [ObservableProperty] private string _monthTitle = "";
    [ObservableProperty] private bool _isCurrent = true;
    [ObservableProperty] private string _summaryText = "";

    public ObservableCollection<BudgetRow> Rows { get; } = [];
    public ObservableCollection<CategoryTotal> Unbudgeted { get; } = [];
    public bool HasRows => Rows.Count > 0;
    public bool HasUnbudgeted => Unbudgeted.Count > 0;

    partial void OnAnchorChanged(DateTime value)
    {
        if (Data != null) Refresh(Data);
    }

    public override void Refresh(LedgerData data)
    {
        var start = data.MonthStart(Anchor);
        IsCurrent = DateTime.Today >= start && DateTime.Today <= start.AddMonths(1).AddDays(-1);
        MonthTitle = data.MonthTitle(start);
        var lines = data.BudgetLines(start);
        Rows.Clear();
        foreach (var l in lines) Rows.Add(new BudgetRow(l, data.BudgetHistory(l.Budget, start, 6)));
        var categoryLines = lines.Where(l => !l.IsOverall).ToList();
        SummaryText = categoryLines.Count == 0 ? ""
            : $"{data.Money(categoryLines.Sum(l => l.Limit))} budgeted · {data.Money(categoryLines.Sum(l => Math.Max(0, l.Spent)))} spent · {categoryLines.Count(l => l.IsOver)} over";
        var budgeted = data.Budgets.Where(b => b.IsActive && b.CategoryId != null).Select(b => b.CategoryId).ToHashSet();
        Unbudgeted.Clear();
        foreach (var c in data.ByCategory(start.AddMonths(-1), start.AddMonths(1).AddDays(-1), EntryDirection.Expense).Where(c => c.CategoryId != null && !budgeted.Contains(c.CategoryId)).Take(6))
            Unbudgeted.Add(c);
        if (IsCurrent) _over = lines.Count(l => l.IsOver);
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(HasUnbudgeted));
        RaiseBadge();
    }

    public override async Task OpenAsync(object? item)
    {
        if (item is MoneyBudget b) await EditAsync(b);
    }

    public override void OnNew() => _ = Add();

    [RelayCommand] private void PrevMonth() => Anchor = (Data?.MonthStart(Anchor) ?? Anchor).AddMonths(-1);
    [RelayCommand] private void NextMonth() => Anchor = (Data?.MonthStart(Anchor) ?? Anchor).AddMonths(1);
    [RelayCommand] private void ThisMonth() => Anchor = DateTime.Today;

    [RelayCommand] private Task Add() => EditAsync(null);

    [RelayCommand] private Task Edit(BudgetRow? row) => row == null ? Task.CompletedTask : EditAsync(row.Line.Budget);

    /// <summary>A category that has spending but no budget: suggest last month's spending, rounded up.</summary>
    [RelayCommand]
    private async Task AddFor(CategoryTotal? c)
    {
        if (c?.CategoryId is not int id || Data is not { } data) return;
        var start = data.MonthStart(Anchor);
        var last = data.Cost(id, start.AddMonths(-1), start.AddDays(-1));
        var suggestion = Math.Ceiling(Math.Max(last, c.Amount) / 10m) * 10m;
        await EditAsync(new MoneyBudget { CategoryId = id, Amount = suggestion });
    }

    private async Task EditAsync(MoneyBudget? budget)
    {
        if (Data is not { } data) return;
        var dialog = new BudgetDialogViewModel(data, budget);
        var result = await Owner.Dialogs.ShowAsync(dialog);
        if (result is "delete" && budget is { Id: > 0 })
        {
            await Owner.Ledger.DeleteAsync(budget);
            return;
        }
        if (result is not true || dialog.Amount is not { } amount) return;
        var b = budget ?? new MoneyBudget();
        if (b.Id == 0 && data.Budgets.FirstOrDefault(x => x.CategoryId == dialog.CategoryId) is { } existing) b = existing;
        b.CategoryId = dialog.CategoryId;
        b.Amount = amount;
        b.RollsOver = dialog.RollsOver;
        b.IsActive = true;
        await Owner.Ledger.SaveAsync(b);
    }
}

/// <summary>Money → Accounts: balances, net worth, moving money between them and checking them against reality.</summary>
public sealed partial class MoneyAccountsViewModel(MoneyViewModel owner) : MoneySection(owner)
{
    public override string Key => "Accounts";
    public override string Title => "Accounts";
    public override string Glyph => Glyphs.Bank;

    [ObservableProperty] private string _netWorthText = "";
    [ObservableProperty] private string _assetsText = "";
    [ObservableProperty] private string _debtText = "";
    [ObservableProperty] private string _lentText = "";
    [ObservableProperty] private string _stocksText = "";
    [ObservableProperty] private string _stocksTip = "";

    public ObservableCollection<AccountTile> Open { get; } = [];
    public ObservableCollection<AccountTile> Archived { get; } = [];
    public ObservableCollection<EntryRow> Transfers { get; } = [];
    public bool HasArchived => Archived.Count > 0;
    public bool HasTransfers => Transfers.Count > 0;
    public bool HasDebt => DebtText.Length > 0;
    public bool HasLent => LentText.Length > 0;
    public bool HasStocks => StocksText.Length > 0;

    public override void Refresh(LedgerData data)
    {
        var balances = data.Balances();
        Open.Clear();
        foreach (var a in data.OpenAccounts) Open.Add(MoneyViewModel.Tile(a, balances.GetValueOrDefault(a.Id), data));
        Archived.Clear();
        foreach (var a in data.Accounts.Where(a => a.IsArchived).OrderBy(a => a.Name)) Archived.Add(MoneyViewModel.Tile(a, balances.GetValueOrDefault(a.Id), data));
        var (debt, lent) = data.LoanPosition();
        AssetsText = data.Exact(data.Assets(balances));
        DebtText = debt > 0 ? data.Exact(debt) : "";
        LentText = lent > 0 ? data.Exact(lent) : "";
        // Shares count at what they cost in the accounts; net worth adds what they're worth above (or below) that today.
        var linked = data.Portfolios.Where(p => p.IsLinked).ToList();
        var unrealized = data.Unrealized();
        StocksText = linked.Count == 0 ? "" : Amounts.Signed(unrealized, data.Currency);
        var valuedAt = linked.Select(p => p.ValuedAt).Max();
        StocksTip = linked.Count == 0 ? "" : "What the shares in Stocks are worth above what they cost — net worth counts it" + (valuedAt is { } at ? $" (prices of {Format.DateAndTime(at)})" : "");
        OnPropertyChanged(nameof(HasStocks));
        NetWorthText = data.Exact(data.NetWorth(balances));
        Transfers.Clear();
        foreach (var e in data.Entries.Where(e => e.IsTransfer).Take(10)) Transfers.Add(new EntryRow(e, data));
        OnPropertyChanged(nameof(HasArchived));
        OnPropertyChanged(nameof(HasTransfers));
        OnPropertyChanged(nameof(HasDebt));
        OnPropertyChanged(nameof(HasLent));
    }

    public override void OnNew() => _ = AddAccount();

    [RelayCommand] private Task AddAccount() => EditAsync(null);

    [RelayCommand] private Task EditAccount(AccountTile? tile) => tile == null ? Task.CompletedTask : EditAsync(tile.Account);

    private async Task EditAsync(MoneyAccount? account)
    {
        var vault = await Owner.Store.ListAsync<VaultProfile>(q => q.OrderBy(p => p.Name));
        var dialog = new AccountDialogViewModel(account, vault, Owner.Data);
        var result = await Owner.Dialogs.ShowAsync(dialog);
        if (account != null && result is "archive" or "delete")
        {
            await RemoveAsync(account, result as string);
            return;
        }
        if (result is not true) return;
        var a = account ?? new MoneyAccount { SortOrder = (Owner.Data?.Accounts.Count ?? 0) + 1 };
        dialog.ApplyTo(a);
        if (a.IsDefault && Owner.Data is { } data)
            foreach (var other in data.Accounts.Where(x => x.IsDefault && x.Id != a.Id)) { other.IsDefault = false; await Owner.Ledger.SaveAsync(other); }
        if (!Owner.Data?.Accounts.Any(x => x.Id != a.Id && !x.IsArchived) ?? true) a.IsDefault = true;
        await Owner.Ledger.SaveAsync(a);
        // The side panel shows it straight away.
        await Owner.ReloadAsync();
    }

    /// <summary>An account with history is archived (its entries keep adding up); an unused one can be deleted.</summary>
    private async Task RemoveAsync(MoneyAccount account, string? how)
    {
        var used = Owner.Data?.Entries.Count(e => e.AccountId == account.Id || e.TransferAccountId == account.Id) ?? 0;
        if (how == "delete" && used > 0)
        {
            if (!await Owner.Dialogs.ConfirmAsync("Archive instead?", $"{account.Name} has {used} entries, and deleting it would leave them without an account. It'll be archived instead: out of the lists, history kept.", "Archive")) return;
            how = "archive";
        }
        if (how == "archive")
        {
            account.IsArchived = true;
            account.IsDefault = false;
            await Owner.Ledger.SaveAsync(account);
            Owner.Toasts.Show($"{account.Name} archived", ToastKind.Info, "Undo", async () => { account.IsArchived = false; await Owner.Ledger.SaveAsync(account); });
        }
        else if (await Owner.Dialogs.ConfirmAsync("Delete the account?", $"{account.Name} has no entries. It'll be deleted.", "Delete", danger: true))
            await Owner.Ledger.DeleteAsync(account);
    }

    [RelayCommand]
    private async Task Restore(AccountTile? tile)
    {
        if (tile == null) return;
        tile.Account.IsArchived = false;
        await Owner.Ledger.SaveAsync(tile.Account);
    }

    [RelayCommand]
    private void ShowEntries(AccountTile? tile)
    {
        if (tile == null) return;
        Owner.Show("Entries");
        Owner.Entries.FilterByAccount(tile.Account.Id);
    }

    [RelayCommand] private Task MoveFrom(AccountTile? tile) => Owner.TransferAsync(null, tile?.Account.Id);

    [RelayCommand]
    private void AllTransfers()
    {
        Owner.Show("Entries");
        Owner.Entries.ShowTransfers();
    }

    [RelayCommand]
    private async Task OpenRow(EntryRow? row)
    {
        if (row != null) await Owner.EditEntryAsync(row.Entry);
    }

    /// <summary>
    /// Compares the books with what an account really holds on a day. A difference is real money (a fee, a forgotten receipt):
    /// the books can be corrected with one entry, filed under a category you pick.
    /// </summary>
    [RelayCommand]
    private async Task CheckBalance(AccountTile? tile)
    {
        if (tile == null || Owner.Data is not { } data) return;
        var dialog = new BalanceCheckDialogViewModel(data, tile.Account);
        if (await Owner.Dialogs.ShowAsync(dialog) is not true || dialog.Difference is not { } diff || diff == 0) return;
        await Owner.Ledger.AddAsync(new EntryDraft
        {
            Date = dialog.Date, Amount = Math.Abs(diff), Direction = diff > 0 ? EntryDirection.Income : EntryDirection.Expense, Kind = EntryKind.Adjustment,
            AccountId = tile.Account.Id, CategoryId = dialog.Category?.Id, IsPrivate = tile.Account.IsPrivate,
            Note = string.IsNullOrWhiteSpace(dialog.Note) ? $"Balance check: {data.Exact(dialog.Stated ?? 0)} on the account" : dialog.Note.Trim()
        });
        Owner.Toasts.Success($"{tile.Account.Name} corrected by {Amounts.Signed(diff, data.Currency)}");
    }

    /// <summary>Accounts dragged into a new order (it's the order of the pickers too).</summary>
    [RelayCommand]
    private async Task Reorder(ReorderEventArgs? args)
    {
        if (args == null) return;
        int i = 0;
        var list = Open.Select(t => t.Account).ToList();
        foreach (var a in list) a.SortOrder = i++;
        await Owner.Ledger.SaveAllAsync(list);
    }
}

/// <summary>A savings goal as a card.</summary>
public sealed record GoalCard(MoneyGoal Goal, string SavedText, string TargetText, string RemainingText, string? MonthlyText, string? DateText, bool IsDone)
{
    public string Name => Goal.Name;
    public string Glyph => Goal.Icon.Length > 0 ? Goal.Icon : Glyphs.Flag;
    public string Color => Goal.Color;
    public double Progress => Goal.Progress;
    public string PercentText => $"{Goal.Progress * 100:0} %";
    public bool HasLink => Goal.Url.Length > 0;
    public bool HasMonthly => MonthlyText != null;
    public bool IsReached => Goal.Status == GoalStatus.Active && Goal.Saved >= Goal.Target && Goal.Target > 0;
}

/// <summary>Money → Goals: things you're saving for — how far along, and what to put aside each month.</summary>
public sealed partial class MoneyGoalsViewModel(MoneyViewModel owner) : MoneySection(owner)
{
    public override string Key => "Goals";
    public override string Title => "Goals";
    public override string Glyph => Glyphs.Flag;

    [ObservableProperty] private string _summaryText = "";

    public ObservableCollection<GoalCard> Active { get; } = [];
    public ObservableCollection<GoalCard> Done { get; } = [];
    public bool HasActive => Active.Count > 0;
    public bool HasDone => Done.Count > 0;

    public override void Refresh(LedgerData data)
    {
        Active.Clear();
        Done.Clear();
        foreach (var g in data.Goals.OrderBy(g => g.Status).ThenBy(g => g.SortOrder).ThenBy(g => g.TargetDate ?? DateTime.MaxValue))
        {
            var card = new GoalCard(g, data.Exact(g.Saved), data.Money(g.Target), g.Remaining > 0 ? $"{data.Money(g.Remaining)} to go" : "Saved up",
                g.Status == GoalStatus.Active && g.MonthlyNeeded is { } m ? $"{data.Money(m)} a month to make it" : null,
                g.TargetDate is { } d ? (g.Status == GoalStatus.Active ? $"By {Format.Date(d)}" : Format.Date(d)) : null, g.Status != GoalStatus.Active);
            (card.IsDone ? Done : Active).Add(card);
        }
        var active = data.Goals.Where(g => g.Status == GoalStatus.Active).ToList();
        SummaryText = active.Count == 0 ? "" : $"{data.Money(active.Sum(g => g.Saved))} saved of {data.Money(active.Sum(g => g.Target))} · {data.Money(active.Sum(g => g.MonthlyNeeded ?? 0))} a month to make every date";
        OnPropertyChanged(nameof(HasActive));
        OnPropertyChanged(nameof(HasDone));
    }

    public override void OnNew() => _ = Add();

    [RelayCommand] private Task Add() => EditAsync(null);
    [RelayCommand] private Task Edit(GoalCard? card) => card == null ? Task.CompletedTask : EditAsync(card.Goal);

    private async Task EditAsync(MoneyGoal? goal)
    {
        if (Owner.Data is not { } data) return;
        var dialog = new GoalDialogViewModel(data, goal);
        var result = await Owner.Dialogs.ShowAsync(dialog);
        if (result is "delete" && goal != null)
        {
            if (await Owner.Dialogs.ConfirmAsync("Delete the goal?", $"“{goal.Name}” will be deleted. Entries already in the ledger stay.", "Delete", danger: true))
                await Owner.Ledger.DeleteAsync(goal);
            return;
        }
        if (result is not true) return;
        var g = goal ?? new MoneyGoal { SortOrder = data.Goals.Count };
        dialog.ApplyTo(g);
        await Owner.Ledger.SaveAsync(g);
    }

    /// <summary>Puts money aside for a goal (a negative amount takes some back).</summary>
    [RelayCommand]
    private async Task AddMoney(GoalCard? card)
    {
        if (card == null || Owner.Data is not { } data) return;
        var text = await Owner.Dialogs.PromptAsync($"Put money aside for {card.Name}", $"{card.SavedText} saved so far, {card.RemainingText.ToLowerInvariant()}. A minus takes money back out.", "",
            "Amount, e.g. 50", "Add");
        if (Amounts.Parse(text) is not { } amount || amount == 0) return;
        var g = card.Goal;
        g.Saved = Math.Max(0, g.Saved + amount);
        await Owner.Ledger.SaveAsync(g);
        if (g.Saved >= g.Target && g.Target > 0) Owner.Toasts.Success($"{g.Name}: saved up! 🎉");
    }

    /// <summary>Bought it: optionally records the purchase in the ledger, and the goal moves to Done.</summary>
    [RelayCommand]
    private async Task Bought(GoalCard? card)
    {
        if (card == null || Owner.Data is not { } data) return;
        var g = card.Goal;
        var dialog = new GoalBoughtDialogViewModel(data, g);
        if (await Owner.Dialogs.ShowAsync(dialog) is not true) return;
        if (dialog.Record && dialog.Amount is { } amount && amount > 0)
            await Owner.Ledger.AddAsync(new EntryDraft
            {
                Date = dialog.Date, Amount = amount, Direction = EntryDirection.Expense, Kind = EntryKind.Goal, GoalId = g.Id, AccountId = dialog.Account?.Id,
                CategoryId = dialog.Category?.Id ?? g.CategoryId, ItemName = g.Name, IsPrivate = g.IsPrivate
            });
        g.Status = GoalStatus.Bought;
        g.TargetDate = dialog.Date;
        await Owner.Ledger.SaveAsync(g);
        Owner.Toasts.Success($"{g.Name} — bought");
    }

    [RelayCommand]
    private async Task Reopen(GoalCard? card)
    {
        if (card == null) return;
        card.Goal.Status = GoalStatus.Active;
        await Owner.Ledger.SaveAsync(card.Goal);
    }

    [RelayCommand]
    private void OpenLink(GoalCard? card)
    {
        if (card is { HasLink: true }) UiCommands.OpenUrl.Execute(card.Goal.Url.Contains("://") ? card.Goal.Url : "https://" + card.Goal.Url);
    }
}

/// <summary>A loan as a card: what's left, how far along, the next instalment.</summary>
public sealed record LoanCard(LoanState State, string RemainingText, string InstalmentText, string? NextText, string PaidText, string Subtitle)
{
    public MoneyLoan Loan => State.Loan;
    public string Name => Loan.Name;
    public string Color => Loan.Color;
    public double Progress => State.Progress;
    public string PercentText => $"{State.Progress * 100:0} % repaid";
    public bool IsActive => Loan.Status == LoanStatus.Active;
    public bool IsLentOut => Loan.IsLentOut;
    public string Glyph => Loan.IsLentOut ? Glyphs.People : Glyphs.Bank;
}

public sealed record LoanPaymentRow(LoanPayment Payment, string DateText, string AmountText, string SplitText);

/// <summary>Money → Loans: what you owe (or are owed), each payment split into interest and principal, the full schedule.</summary>
public sealed partial class MoneyLoansViewModel(MoneyViewModel owner) : MoneySection(owner)
{
    public override string Key => "Loans";
    public override string Title => "Loans";
    public override string Glyph => Glyphs.Bank;

    [ObservableProperty] private string _summaryText = "";
    [ObservableProperty] private LoanCard? _selected;
    [ObservableProperty] private bool _showSchedule;

    public ObservableCollection<LoanCard> Cards { get; } = [];
    public ObservableCollection<LoanPaymentRow> Payments { get; } = [];
    public ObservableCollection<AmortizationRow> Schedule { get; } = [];
    public bool HasCards => Cards.Count > 0;
    public bool HasSelection => Selected != null;
    public string ScheduleTotalText { get; private set; } = "";

    partial void OnSelectedChanged(LoanCard? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        Detail();
    }

    public override void Refresh(LedgerData data)
    {
        var selectedId = Selected?.Loan.Id;
        Cards.Clear();
        foreach (var loan in data.Loans.OrderBy(l => l.Status).ThenBy(l => l.IsLentOut).ThenBy(l => l.Name))
        {
            var s = data.LoanStateOf(loan);
            var subtitle = string.Join(" · ", new[]
            {
                loan.IsLentOut ? (loan.Lender.Length > 0 ? $"Lent to {loan.Lender}" : "Money lent out") : loan.Lender,
                loan.Rate > 0 ? $"{loan.Rate.ToString("0.##", CultureInfo.CurrentCulture)} %" : "no interest",
                $"{loan.TermMonths} months from {Format.Date(loan.StartDate)}"
            }.Where(x => x.Length > 0));
            Cards.Add(new LoanCard(s, data.Exact(s.Remaining), $"{data.Money(s.Instalment)} a month",
                s.NextDue is { } d ? (d < DateTime.Today ? $"Due since {Format.FriendlyDay(d)}" : $"Next: {Format.FriendlyDay(d)}") : loan.Status == LoanStatus.PaidOff ? "Paid off" : null,
                $"{data.Money(loan.RepaidBefore + s.PrincipalPaid)} repaid · {data.Money(s.InterestPaid)} interest so far", subtitle));
        }
        var (debt, lent) = data.LoanPosition();
        var monthly = Cards.Where(c => c.IsActive && !c.IsLentOut).Sum(c => c.State.Instalment);
        SummaryText = Cards.Count == 0 ? "" : string.Join(" · ", new[] { debt > 0 ? $"You owe {data.Money(debt)}" : "", monthly > 0 ? $"{data.Money(monthly)} a month" : "", lent > 0 ? $"owed to you {data.Money(lent)}" : "" }.Where(x => x.Length > 0));
        Selected = selectedId == null ? null : Cards.FirstOrDefault(c => c.Loan.Id == selectedId);
        OnPropertyChanged(nameof(HasCards));
    }

    private void Detail()
    {
        Payments.Clear();
        Schedule.Clear();
        if (Selected == null || Data is not { } data) return;
        foreach (var p in data.LoanPayments.Where(p => p.LoanId == Selected.Loan.Id).OrderByDescending(p => p.Date))
            Payments.Add(new LoanPaymentRow(p, Format.Date(p.Date), data.Exact(p.Amount), p.IsExtra ? "extra · all off the principal" : $"{data.Money(p.Principal)} principal · {data.Money(p.Interest)} interest"));
        var rows = LedgerData.Schedule(Selected.Loan);
        foreach (var r in rows) Schedule.Add(r);
        ScheduleTotalText = rows.Count == 0 ? "" : $"{rows.Count} payments · {data.Money(rows.Sum(r => r.Payment))} in all, {data.Money(rows.Sum(r => r.Interest))} of it interest";
        OnPropertyChanged(nameof(ScheduleTotalText));
    }

    public override Task OpenAsync(object? item)
    {
        var id = item switch { MoneyLoan l => l.Id, int i => i, _ => 0 };
        Selected = Cards.FirstOrDefault(c => c.Loan.Id == id) ?? Selected;
        return Task.CompletedTask;
    }

    public override void OnNew() => _ = Add();

    public override bool OnEscape()
    {
        if (Selected == null) return false;
        Selected = null;
        return true;
    }

    [RelayCommand] private void Select(LoanCard? card) => Selected = card;
    [RelayCommand] private void CloseDetail() => Selected = null;
    [RelayCommand] private Task Add() => EditAsync(null);
    [RelayCommand] private Task Edit(LoanCard? card) => EditAsync((card ?? Selected)?.Loan);

    private async Task EditAsync(MoneyLoan? loan)
    {
        if (Owner.Data is not { } data) return;
        var dialog = new LoanDialogViewModel(data, loan);
        var result = await Owner.Dialogs.ShowAsync(dialog);
        if (result is "delete" && loan != null)
        {
            if (await Owner.Dialogs.ConfirmAsync("Delete the loan?", $"“{loan.Name}”, its payments and every entry it wrote in the ledger (the payout and the repayments) will be deleted.", "Delete", danger: true))
            {
                Selected = null;
                await Owner.Ledger.DeleteLoanAsync(loan);
            }
            return;
        }
        if (result is not true) return;
        var l = loan ?? new MoneyLoan();
        dialog.ApplyTo(l);
        await Owner.Ledger.SaveLoanAsync(l);
    }

    [RelayCommand]
    private async Task Pay(LoanCard? card)
    {
        card ??= Selected;
        if (card == null || Owner.Data is not { } data) return;
        var dialog = new LoanPayDialogViewModel(data, card.State);
        if (await Owner.Dialogs.ShowAsync(dialog) is not true || dialog.Amount is not { } amount) return;
        var p = await Owner.Ledger.PayLoanAsync(card.Loan, data, amount, dialog.Date, dialog.IsExtra, dialog.Note);
        Owner.Toasts.Success(p.IsExtra ? $"Paid {data.Money(amount)} extra off {card.Name}" : $"Paid {data.Money(amount)} — {data.Money(p.Principal)} off the loan, {data.Money(p.Interest)} interest");
    }

    [RelayCommand]
    private async Task DeletePayment(LoanPaymentRow? row)
    {
        if (row == null) return;
        if (!await Owner.Dialogs.ConfirmAsync("Delete the payment?", $"The payment of {row.AmountText} on {row.DateText} and its entry in the ledger will be deleted.", "Delete", danger: true)) return;
        await Owner.Ledger.DeleteLoanPaymentAsync(row.Payment);
    }

    [RelayCommand] private void ToggleSchedule() => ShowSchedule = !ShowSchedule;
}

/// <summary>A category in Setup, with how much it's used.</summary>
public sealed record CategoryRow(MoneyCategory Category, string KindText, string UseText)
{
    public string Name => Category.Name;
    public string Glyph => Category.Glyph;
    public string Color => Category.Color;
}

public sealed record PayeeRow(MoneyPayee Payee, string Detail);
public sealed record ItemRow(MoneyItem Item, string Detail);
public sealed record RuleRow(MoneyRule Rule, string CategoryName, string Color);

/// <summary>A site with results from Gamble (Setup → From other tabs) and the account they go to (0 = Gamble's account).</summary>
public sealed partial class GambleSiteRow : ObservableObject
{
    private readonly MoneySetupViewModel _owner;
    private bool _quiet = true;

    public GambleSiteRow(MoneySetupViewModel owner, GambleSite site, string detail)
    {
        _owner = owner;
        Site = site.Name;
        Detail = detail;
        AccountId = site.AccountId ?? 0;
        _quiet = false;
    }

    public string Site { get; }
    public string Detail { get; }
    [ObservableProperty] private int _accountId;

    partial void OnAccountIdChanged(int value)
    {
        if (!_quiet) _ = _owner.SetSiteAccountAsync(this);
    }
}

/// <summary>A real portfolio in Stocks and the account its results go to (0 = not in Money).</summary>
public sealed partial class PortfolioLinkRow : ObservableObject
{
    private readonly MoneySetupViewModel _owner;
    private bool _quiet = true;

    public PortfolioLinkRow(MoneySetupViewModel owner, StockPortfolio portfolio, string detail)
    {
        _owner = owner;
        PortfolioId = portfolio.Id;
        Name = portfolio.DisplayName;
        Detail = detail;
        AccountId = portfolio.MoneyAccountId ?? 0;
        _quiet = false;
    }

    public int PortfolioId { get; }
    public string Name { get; }
    public string Detail { get; }
    [ObservableProperty] private int _accountId;

    partial void OnAccountIdChanged(int value)
    {
        if (!_quiet) _ = _owner.SetPortfolioAccountAsync(this);
    }
}

/// <summary>Money → Setup: the month and currency, categories (in your order), payees, items, keyword rules, import and export.</summary>
public sealed partial class MoneySetupViewModel(MoneyViewModel owner) : MoneySection(owner)
{
    public override string Key => "Setup";
    public override string Title => "Setup";
    public override string Glyph => Glyphs.Settings;

    [ObservableProperty] private string _tab = "general";
    [ObservableProperty] private string _payeeQuery = "";
    [ObservableProperty] private string _itemQuery = "";
    [ObservableProperty] private string _monthPreview = "";

    public ObservableCollection<CategoryRow> Categories { get; } = [];
    public ObservableCollection<CategoryRow> ArchivedCategories { get; } = [];
    public ObservableCollection<PayeeRow> Payees { get; } = [];
    public ObservableCollection<ItemRow> Items { get; } = [];
    public ObservableCollection<RuleRow> Rules { get; } = [];
    public bool HasArchivedCategories => ArchivedCategories.Count > 0;
    public static IReadOnlyList<Choice<string>> Currencies => SettingsViewModel.Currencies;
    public static IReadOnlyList<int> Days { get; } = Enumerable.Range(1, 28).ToList();

    public string Currency
    {
        get => Owner.Settings.Current.Currency;
        set
        {
            if (value == null || value == Owner.Settings.Current.Currency) return;
            Owner.Settings.Current.Currency = value;
            OnPropertyChanged();
            Owner.Ledger.NotifyChanged();
        }
    }

    public int MonthStart
    {
        get => Owner.Settings.Current.MoneyMonthStart;
        set
        {
            value = Math.Clamp(value, 1, 28);
            if (value == Owner.Settings.Current.MoneyMonthStart) return;
            Owner.Settings.Current.MoneyMonthStart = value;
            OnPropertyChanged();
            Preview();
            Owner.Ledger.NotifyChanged();
        }
    }

    partial void OnPayeeQueryChanged(string value) { if (Data != null) FillPayees(Data); }
    partial void OnItemQueryChanged(string value) { if (Data != null) FillItems(Data); }

    private void Preview()
    {
        int day = MonthStart;
        var today = DateTime.Today;
        var start = day <= 1 ? new DateTime(today.Year, today.Month, 1) : today.Day >= day ? new DateTime(today.Year, today.Month, day) : new DateTime(today.Year, today.Month, day).AddMonths(-1);
        MonthPreview = day <= 1 ? "Months follow the calendar." : $"This month runs {start:d MMM} – {start.AddMonths(1).AddDays(-1):d MMM}; the next one starts on {start.AddMonths(1):d MMM}.";
    }

    // ----- from other tabs: Gamble's results and Stocks' portfolios (1.4.6) -----

    public ObservableCollection<GambleSiteRow> GambleSites { get; } = [];
    public ObservableCollection<PortfolioLinkRow> PortfolioLinks { get; } = [];
    public ObservableCollection<Choice<int>> GambleAccountChoices { get; } = [];
    public ObservableCollection<Choice<int>> SiteAccountChoices { get; } = [];
    public ObservableCollection<Choice<int>> PortfolioAccountChoices { get; } = [];
    public ObservableCollection<Choice<int>> LinkCategoryChoices { get; } = [];
    [ObservableProperty] private int _gambleAccountId;
    [ObservableProperty] private int _gambleCategoryId;
    [ObservableProperty] private int _stocksCategoryId;
    [ObservableProperty] private string _gambleSummary = "";
    [ObservableProperty] private string _stocksSummary = "";
    private bool _linksQuiet;
    public bool HasGambleSites => GambleSites.Count > 0;
    public bool HasPortfolioLinks => PortfolioLinks.Count > 0;

    private async Task LoadLinksAsync(LedgerData data)
    {
        var s = await Owner.Links.GetSettingsAsync();
        var sites = await Owner.Links.GambleSitesAsync();
        _linksQuiet = true;
        var fallback = data.DefaultAccount?.Name ?? "the default account";
        GambleAccountChoices.Clear();
        GambleAccountChoices.Add(new Choice<int>(0, $"Money's default account ({fallback})"));
        SiteAccountChoices.Clear();
        SiteAccountChoices.Add(new Choice<int>(0, "The account above"));
        PortfolioAccountChoices.Clear();
        PortfolioAccountChoices.Add(new Choice<int>(0, "Not in Money"));
        foreach (var a in data.Accounts.Where(a => !a.IsArchived || a.Id == s.GambleAccountId || s.GambleSites.ContainsValue(a.Id) || data.Portfolios.Any(p => p.MoneyAccountId == a.Id))
                     .OrderBy(a => a.IsArchived).ThenBy(a => a.SortOrder))
        {
            var label = a.IsArchived ? a.Name + " (archived)" : a.Name;
            GambleAccountChoices.Add(new Choice<int>(a.Id, label, a.Glyph));
            SiteAccountChoices.Add(new Choice<int>(a.Id, label, a.Glyph));
            PortfolioAccountChoices.Add(new Choice<int>(a.Id, label, a.Glyph));
        }
        LinkCategoryChoices.Clear();
        foreach (var c in data.OpenCategories) LinkCategoryChoices.Add(new Choice<int>(c.Id, c.Name, c.Glyph));
        GambleAccountId = s.GambleAccountId > 0 && data.AccountById.ContainsKey(s.GambleAccountId) ? s.GambleAccountId : 0;
        // Until one is picked, the category each will use (made when the first result arrives).
        GambleCategoryId = s.GambleCategoryId > 0 ? s.GambleCategoryId : data.FindCategory("Gambling")?.Id ?? 0;
        StocksCategoryId = s.StocksCategoryId > 0 ? s.StocksCategoryId : data.FindCategory("Investments")?.Id ?? 0;
        OnPropertyChanged(nameof(GambleAccountId));
        OnPropertyChanged(nameof(GambleCategoryId));
        OnPropertyChanged(nameof(StocksCategoryId));
        GambleSites.Clear();
        foreach (var site in sites.Where(x => x.Name.Length > 0))
            GambleSites.Add(new GambleSiteRow(this, site, $"{(site.Results == 1 ? "1 result" : $"{site.Results} results")} · {Amounts.Signed(site.Net, data.Currency)}"));
        int results = sites.Sum(x => x.Results);
        GambleSummary = results == 0
            ? "Nothing yet: when a bet or a session in Gamble is settled, its result lands here."
            : $"{results} results from Gamble are in the ledger — {Amounts.Signed(sites.Sum(x => x.Net), data.Currency)} together.";
        PortfolioLinks.Clear();
        var portfolios = await Owner.Store.RunAsync(db => db.StockPortfolios.Where(p => !p.IsPractice && !p.IsArchived).ToList());
        foreach (var p in portfolios.OrderBy(p => p.SortOrder))
            PortfolioLinks.Add(new PortfolioLinkRow(this, p, p.MarketValue is { } v ? $"shares worth {data.Money(v)} · cost {data.Money(p.CostValue ?? 0)}" : "no shares yet"));
        StocksSummary = PortfolioLinks.Count == 0
            ? "No broker portfolio yet. Make one in Stocks: its account here is made for you, and sales, dividends and fees land in it."
            : "Sales show what they made or lost, with dividends, interest and fees; money put in or taken out is a transfer. Buying shares isn't spending — they're still yours.";
        _linksQuiet = false;
        OnPropertyChanged(nameof(HasGambleSites));
        OnPropertyChanged(nameof(HasPortfolioLinks));
    }

    partial void OnGambleAccountIdChanged(int value)
    {
        if (!_linksQuiet) _ = Owner.Links.SetGambleDefaultAccountAsync(value == 0 ? null : value);
    }

    partial void OnGambleCategoryIdChanged(int value)
    {
        if (!_linksQuiet && value > 0) _ = Owner.Links.SetGambleCategoryAsync(value);
    }

    partial void OnStocksCategoryIdChanged(int value)
    {
        if (!_linksQuiet && value > 0) _ = Owner.Links.SetStocksCategoryAsync(value);
    }

    public async Task SetSiteAccountAsync(GambleSiteRow row)
    {
        await Owner.Links.SetGambleSiteAccountAsync(row.Site, row.AccountId == 0 ? null : row.AccountId);
        var name = SiteAccountChoices.FirstOrDefault(c => c.Value == row.AccountId)?.Label ?? "";
        Owner.Toasts.Success(row.AccountId == 0 ? $"{row.Site}'s results follow Gamble's account" : $"Every result from {row.Site} goes to {name}");
    }

    public async Task SetPortfolioAccountAsync(PortfolioLinkRow row)
    {
        await Owner.Links.SetPortfolioAccountAsync(row.PortfolioId, row.AccountId == 0 ? null : row.AccountId);
        Owner.Toasts.Success(row.AccountId == 0 ? $"{row.Name} is out of Money now" : $"{row.Name} goes to {PortfolioAccountChoices.FirstOrDefault(c => c.Value == row.AccountId)?.Label}");
    }

    [RelayCommand] private void OpenStocks() => Owner.Navigator.NavigateTo("Stocks");
    [RelayCommand] private void OpenGamble() => Owner.Navigator.NavigateTo("Gamble");

    public override Task OpenAsync(object? item)
    {
        if (item is string tab) Tab = tab;
        return Task.CompletedTask;
    }

    partial void OnTabChanged(string value)
    {
        if (value == "links" && Data is { } data) _ = LoadLinksAsync(data);
    }

    public override void Refresh(LedgerData data)
    {
        if (Tab == "links") _ = LoadLinksAsync(data);
        Preview();
        OnPropertyChanged(nameof(Currency));
        OnPropertyChanged(nameof(MonthStart));
        var uses = data.Entries.Where(e => e.CategoryId != null).GroupBy(e => e.CategoryId!.Value).ToDictionary(g => g.Key, g => g.Count());
        Categories.Clear();
        ArchivedCategories.Clear();
        foreach (var c in data.Categories.OrderBy(c => c.SortOrder).ThenBy(c => c.Name))
        {
            var n = uses.GetValueOrDefault(c.Id);
            var row = new CategoryRow(c, c.Kind switch { LedgerCategoryKind.Income => "Money in", LedgerCategoryKind.Both => "In and out", _ => "Money out" },
                n == 0 ? "not used yet" : n == 1 ? "1 entry" : $"{n} entries");
            (c.IsArchived ? ArchivedCategories : Categories).Add(row);
        }
        FillPayees(data);
        FillItems(data);
        Rules.Clear();
        foreach (var r in data.Rules.OrderBy(r => data.CategoryName(r.CategoryId)).ThenBy(r => r.Keyword))
            if (data.CategoryById.TryGetValue(r.CategoryId, out var c)) Rules.Add(new RuleRow(r, c.Name, c.Color));
        OnPropertyChanged(nameof(HasArchivedCategories));
    }

    private void FillPayees(LedgerData data)
    {
        Payees.Clear();
        var q = PayeeQuery.Trim();
        foreach (var p in data.Payees.Where(p => q.Length == 0 || p.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)).OrderByDescending(p => p.UseCount).ThenBy(p => p.Name).Take(200))
            Payees.Add(new PayeeRow(p, string.Join(" · ", new[] { p.DefaultCategoryId != null ? data.CategoryName(p.DefaultCategoryId) : "", p.UseCount == 1 ? "used once" : $"used {p.UseCount} times",
                p.Average is { } avg ? $"usually {data.Money(avg)}" : "" }.Where(x => x.Length > 0))));
    }

    private void FillItems(LedgerData data)
    {
        Items.Clear();
        var q = ItemQuery.Trim();
        foreach (var i in data.Items.Where(i => q.Length == 0 || i.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)).OrderByDescending(i => i.UseCount).ThenBy(i => i.Name).Take(200))
            Items.Add(new ItemRow(i, string.Join(" · ", new[] { i.CategoryId != null ? data.CategoryName(i.CategoryId) : "no group", i.LastPrice is { } p ? $"{data.Money(p)} each" : "",
                i.UseCount == 1 ? "bought once" : $"bought {i.UseCount} times" }.Where(x => x.Length > 0))));
    }

    [RelayCommand] private void SetTab(string? tab) => Tab = tab ?? "general";

    public override void OnNew()
    {
        if (Tab == "categories") _ = AddCategory();
        else base.OnNew();
    }

    [RelayCommand] private Task AddCategory() => EditCategoryAsync(null);
    [RelayCommand] private Task EditCategory(CategoryRow? row) => row == null ? Task.CompletedTask : EditCategoryAsync(row.Category);

    private async Task EditCategoryAsync(MoneyCategory? category)
    {
        if (Data is not { } data) return;
        var dialog = new LedgerCategoryDialogViewModel(category, name => data.Categories.Any(c => c.Id != category?.Id && string.Equals(c.Name, name, StringComparison.CurrentCultureIgnoreCase)) ? "There's a category with that name already" : null);
        var result = await Owner.Dialogs.ShowAsync(dialog);
        if (category != null && result is "archive" or "delete")
        {
            var used = data.Entries.Count(e => e.CategoryId == category.Id);
            if (result is "delete")
            {
                var budgets = data.Budgets.Count(b => b.CategoryId == category.Id);
                var rules = data.Rules.Count(r => r.CategoryId == category.Id);
                var what = string.Join(", ", new[] { used > 0 ? $"{used} entries become uncategorised" : "", budgets > 0 ? "its budget goes" : "", rules > 0 ? $"{rules} keyword rules go" : "" }.Where(x => x.Length > 0));
                if (!await Owner.Dialogs.ConfirmAsync($"Delete {category.Name}?", what.Length > 0 ? $"{char.ToUpper(what[0])}{what[1..]}. Archiving keeps them as they are." : "Nothing uses it.", "Delete", danger: true)) return;
                await Owner.Ledger.DeleteAsync(category);
            }
            else
            {
                category.IsArchived = true;
                await Owner.Ledger.SaveAsync(category);
            }
            return;
        }
        if (result is not true) return;
        var c = category ?? new MoneyCategory { SortOrder = data.Categories.Count == 0 ? 0 : data.Categories.Max(x => x.SortOrder) + 1 };
        c.Name = dialog.Name.Trim();
        c.Kind = dialog.Kind;
        c.Icon = dialog.Icon;
        c.Color = dialog.Color;
        await Owner.Ledger.SaveAsync(c);
    }

    [RelayCommand]
    private async Task RestoreCategory(CategoryRow? row)
    {
        if (row == null) return;
        row.Category.IsArchived = false;
        await Owner.Ledger.SaveAsync(row.Category);
    }

    /// <summary>Categories dragged into a new order: the chips on the entry screens follow it.</summary>
    [RelayCommand]
    private async Task ReorderCategories(ReorderEventArgs? args)
    {
        int i = 0;
        var list = Categories.Select(r => r.Category).ToList();
        foreach (var c in list) c.SortOrder = i++;
        await Owner.Ledger.SaveAllAsync(list);
    }

    [RelayCommand]
    private async Task MoveCategory(object? parameter)
    {
        if (parameter is not object[] { Length: 2 } args || args[0] is not CategoryRow row || !int.TryParse(args[1]?.ToString(), out var delta)) return;
        var i = Categories.IndexOf(row);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= Categories.Count) return;
        Categories.Move(i, j);
        await ReorderCategories(null);
    }

    [RelayCommand]
    private async Task RenamePayee(PayeeRow? row)
    {
        if (row == null || Data is not { } data) return;
        var name = await Owner.Dialogs.PromptAsync("Rename", "If another payee already has the new name, the two are merged.", row.Payee.Name, "Name", "Save");
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == row.Payee.Name) return;
        if (data.Payees.FirstOrDefault(p => p.Id != row.Payee.Id && string.Equals(p.Name, name.Trim(), StringComparison.CurrentCultureIgnoreCase)) is { } other)
        {
            await Owner.Ledger.MergePayeesAsync(row.Payee, other);
            Owner.Toasts.Success($"Merged into {other.Name}");
            return;
        }
        row.Payee.Name = name.Trim();
        await Owner.Ledger.SaveAsync(row.Payee);
    }

    [RelayCommand]
    private async Task SetPayeeCategory(PayeeRow? row)
    {
        if (row == null || Data is not { } data) return;
        if (await PickCategoryAsync(data, $"Usual category for {row.Payee.Name}", row.Payee.DefaultCategoryId) is not { } id) return;
        row.Payee.DefaultCategoryId = id == 0 ? null : id;
        await Owner.Ledger.SaveAsync(row.Payee);
    }

    [RelayCommand]
    private async Task DeletePayee(PayeeRow? row)
    {
        if (row == null || Data is not { } data) return;
        var used = data.Entries.Count(e => e.PayeeId == row.Payee.Id);
        if (!await Owner.Dialogs.ConfirmAsync($"Delete {row.Payee.Name}?", used > 0 ? $"{used} entries keep their amounts but lose the name." : "It isn't used by any entry.", "Delete", danger: true)) return;
        await Owner.Ledger.DeleteAsync(row.Payee);
    }

    [RelayCommand]
    private async Task SetItemGroup(ItemRow? row)
    {
        if (row == null || Data is not { } data) return;
        if (await PickCategoryAsync(data, $"Group for {row.Item.Name}", row.Item.CategoryId) is not { } id) return;
        row.Item.CategoryId = id == 0 ? null : id;
        await Owner.Ledger.SaveAsync(row.Item);
    }

    [RelayCommand]
    private async Task RenameItem(ItemRow? row)
    {
        if (row == null) return;
        var name = await Owner.Dialogs.PromptAsync("Rename", null, row.Item.Name, "Name", "Save");
        if (string.IsNullOrWhiteSpace(name)) return;
        row.Item.Name = name.Trim();
        await Owner.Ledger.SaveAsync(row.Item);
    }

    [RelayCommand]
    private async Task DeleteItem(ItemRow? row)
    {
        if (row == null) return;
        if (!await Owner.Dialogs.ConfirmAsync($"Forget {row.Item.Name}?", "Entries keep the name; it just won't be suggested any more.", "Forget", danger: true)) return;
        await Owner.Ledger.DeleteAsync(row.Item);
    }

    [RelayCommand]
    private async Task AddRule()
    {
        if (Data is not { } data) return;
        var keyword = await Owner.Dialogs.PromptAsync("New keyword rule", "When an entry has no category and its payee, item or note contains this word, it's filed under the category you pick next.", "", "e.g. lidl, pharmacy, netflix", "Next");
        if (string.IsNullOrWhiteSpace(keyword)) return;
        if (await PickCategoryAsync(data, $"File “{keyword.Trim()}” under", null, allowNone: false) is not int id || id == 0) return;
        await Owner.Ledger.SaveAsync(new MoneyRule { Keyword = keyword.Trim().ToLowerInvariant(), CategoryId = id });
    }

    [RelayCommand]
    private async Task DeleteRule(RuleRow? row)
    {
        if (row != null) await Owner.Ledger.DeleteAsync(row.Rule);
    }

    private async Task<int?> PickCategoryAsync(LedgerData data, string title, int? current, bool allowNone = true)
    {
        var options = data.OpenCategories.Select(c => new PickOption(c.Name, c.Id == current ? "current" : c.Kind == LedgerCategoryKind.Income ? "money in" : "", c.Glyph, c.Id, c.Color)).ToList();
        if (allowNone) options.Add(new PickOption("None", "", Glyphs.Close, 0, "slate"));
        return await Owner.Dialogs.ShowAsync(new PickDialogViewModel(title, null, options, "Search categories")) is PickOption { Value: int id } ? id : null;
    }

    [RelayCommand]
    private async Task Import()
    {
        var dialog = new OpenFileDialog { Filter = "CSV files|*.csv|All files|*.*", Title = "Import entries from a CSV file" };
        if (dialog.ShowDialog() != true) return;
        string text;
        try { text = Services.Import.TextFiles.Decode(await File.ReadAllBytesAsync(dialog.FileName)); }
        catch (Exception ex) { Owner.Toasts.Error("Couldn't read the file: " + ex.Message); return; }
        var report = await Owner.Ledger.ImportCsvAsync(text);
        if (report.Imported == 0)
        {
            Owner.Toasts.Warning(report.Problems.FirstOrDefault() ?? "Nothing to import");
            return;
        }
        var problems = report.Problems.Count == 0 ? "" : $" · {report.Skipped} rows skipped ({report.Problems[0]})";
        Owner.Toasts.Show($"Imported {report.Imported} entries{problems}", report.Skipped > 0 ? ToastKind.Warning : ToastKind.Success, durationMs: 7000);
        Owner.Show("Entries");
        Owner.Entries.SetPeriodCommand.Execute("all");
    }

    [RelayCommand]
    private async Task ExportAll()
    {
        if (Data is not { } data) return;
        var dialog = new SaveFileDialog { Filter = "CSV file|*.csv", FileName = $"Money ledger {DateTime.Today:yyyy-MM-dd}.csv" };
        if (dialog.ShowDialog() != true) return;
        await File.WriteAllTextAsync(dialog.FileName, Ledger.ExportCsv(data, data.Entries), new UTF8Encoding(true));
        Owner.Toasts.Success($"Exported {data.Entries.Count} entries");
    }
}
