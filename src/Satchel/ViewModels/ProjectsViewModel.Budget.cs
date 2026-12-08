using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// 2.0.0: a project's budget. What's spent on it is Money's entries for it — picked in Money's entry dialog (Item, count, tags,
/// project…) or added here — out, less what came back in; set against the budget typed here (none: only what's spent).
/// </summary>
public sealed partial class ProjectsViewModel
{
    /// <summary>The newest shown on the card; the rest are in Money.</summary>
    public const int BudgetShown = 6;

    private static Ledger Ledger => App.Services.GetRequiredService<Ledger>();

    public ObservableCollection<LinkedMoneyEntry> BudgetEntries { get; } = [];
    [ObservableProperty] private decimal _budgetSpent;
    [ObservableProperty] private int _budgetCount;
    /// <summary>The budget box, as typed ("" = none).</summary>
    [ObservableProperty] private string _budgetInput = "";
    private bool _budgetQuiet;

    private string Currency => _settings.Current.Currency;
    private decimal? BudgetAmount => Selected?.Budget;
    public bool HasBudget => BudgetAmount is > 0;
    public bool HasBudgetEntries => BudgetCount > 0;
    public string BudgetSpentText => Amounts.Exact(BudgetSpent, Currency);
    public string BudgetOfText => BudgetAmount is { } b and > 0 ? "of " + Amounts.Exact(b, Currency) : HasBudgetEntries ? "spent" : "spent so far";
    public double BudgetFraction => BudgetAmount is { } b and > 0 ? (double)Math.Clamp(BudgetSpent / b, 0m, 1m) : 0;
    public string BudgetLeftText => BudgetAmount is not { } b || b <= 0 ? ""
        : BudgetSpent <= b ? $"{Amounts.Exact(b - BudgetSpent, Currency)} left · {Math.Round(BudgetSpent / b * 100):0}% spent"
        : $"{Amounts.Exact(BudgetSpent - b, Currency)} over the budget";
    /// <summary>"none", "ok", "near" (90% or more), "over" — the bar's and the line's colour.</summary>
    public string BudgetState => BudgetAmount is not { } b || b <= 0 ? "none" : BudgetSpent > b ? "over" : BudgetSpent >= b * 0.9m ? "near" : "ok";
    public string BudgetMoreText => BudgetCount > BudgetEntries.Count ? $"And {BudgetCount - BudgetEntries.Count:#,0} more — all of them in Money" : "All of them in Money";

    private async Task LoadBudgetAsync(Project p)
    {
        _budgetQuiet = true;
        BudgetInput = p.Budget is { } b ? Amounts.Edit(b) : "";
        _budgetQuiet = false;
        var (spent, entries) = await Ledger.ForProjectAsync(p.Id);
        if (!ReferenceEquals(Selected, p)) return;
        BudgetSpent = spent;
        BudgetCount = entries.Count;
        BudgetEntries.Clear();
        foreach (var e in entries.Take(BudgetShown)) BudgetEntries.Add(e);
        RaiseBudget();
    }

    private void RaiseBudget()
    {
        foreach (var name in new[]
                 {
                     nameof(HasBudget), nameof(HasBudgetEntries), nameof(BudgetSpentText), nameof(BudgetOfText), nameof(BudgetFraction), nameof(BudgetLeftText),
                     nameof(BudgetState), nameof(BudgetMoreText)
                 })
            OnPropertyChanged(name);
    }

    partial void OnBudgetInputChanged(string value)
    {
        if (_budgetQuiet || Selected is not { } p) return;
        var text = value.Trim();
        var amount = text.Length == 0 ? null : Amounts.Parse(text);
        // (not a number yet: it waits)
        if (text.Length > 0 && amount == null) return;
        // saved with the project (OnProjectChanged)
        p.Budget = amount is > 0 ? amount : null;
        RaiseBudget();
    }

    /// <summary>A new expense in Money, for this project.</summary>
    [RelayCommand]
    private async Task AddProjectExpense()
    {
        if (Selected is not { } p) return;
        await Ledger.SeedAsync();
        var data = await Ledger.LoadAsync();
        if (!data.OpenAccounts.Any())
        {
            _toasts.Info("Add an account in Money first — cash, a bank card, savings");
            return;
        }
        var dialog = new EntryDialogViewModel(data, EntryDirection.Expense, null, async d => await Ledger.AddAsync(d));
        dialog.SelectProject(p.Id);
        await _dialogs.ShowAsync(dialog);
        if (dialog.SavedCount == 0) return;
        _toasts.Success(dialog.SavedCount == 1 ? "Saved in Money" : $"Saved {dialog.SavedCount} entries in Money");
        if (ReferenceEquals(Selected, p)) await LoadBudgetAsync(p);
    }

    /// <summary>One of them, opened as Money opens it (one from Gamble or Stocks, or a transfer: in Money).</summary>
    [RelayCommand]
    private async Task OpenProjectExpense(LinkedMoneyEntry? row)
    {
        if (row == null || Selected is not { } p) return;
        if (await Ledger.EntryAsync(row.EntryId) is not { } entry) return;
        if (entry.IsLinked || entry.IsTransfer)
        {
            _nav.NavigateTo("Money", new MoneyTarget("Entries", entry.Id));
            return;
        }
        var data = await Ledger.LoadAsync();
        var dialog = new EntryDialogViewModel(data, entry.Direction, entry, d => Ledger.UpdateAsync(entry, d));
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete")
        {
            var undo = await Ledger.DeleteAsync([entry]);
            _toasts.Show("Entry deleted", ToastKind.Info, "Undo", async () =>
            {
                await undo();
                if (ReferenceEquals(Selected, p)) await LoadBudgetAsync(p);
            });
        }
        else if (result is "duplicate")
            await _dialogs.ShowAsync(new EntryDialogViewModel(data, entry.Direction, entry, async d => await Ledger.AddAsync(d), asCopy: true));
        if (ReferenceEquals(Selected, p)) await LoadBudgetAsync(p);
    }

    /// <summary>All of them, in Money (its Entries, only this project's).</summary>
    [RelayCommand]
    private void OpenProjectMoney()
    {
        if (Selected is { } p) _nav.NavigateTo("Money", new MoneyTarget("Entries", new MoneyProjectEntries(p.Id, p.Name)));
    }
}
