#if DEBUG
using System.IO;
using System.Text;
using System.Windows.Controls;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Projects: a budget" (<c>--debug-v200-only Budget</c>): a Money entry can be for a project (the entry dialog's
/// picker: the projects not done, and its own; picked for you from the project's page; taken off; kept by what doesn't ask); what's
/// spent is out, less what came back in, without transfers or other projects' entries; the project's Budget card — spent, of the
/// budget, the bar near and over it, left or over, the newest entries and "all of them in Money" (Money's entries, only that
/// project's), Add an expense, one opened and changed; the budget typed and saved. The look, light and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task<Project> BudgetProject200Async(string name, ProjectStatus status = ProjectStatus.Active, decimal? budget = null)
    {
        var store = Svc<DataStore>();
        // names are encrypted in the database: compared once they're read
        foreach (var old in (await store.ListAsync<Project>()).Where(p => p.Name == name).ToList()) await store.DeleteForGoodAsync(old);
        var project = new Project { Name = name, Status = status, Color = "amber" };
        project.Budget = budget;
        await store.AddAsync(project);
        return project;
    }

    private static async Task<MoneyEntry> BudgetEntry200Async(int? projectId, decimal amount, string payee, int daysAgo, EntryDirection direction = EntryDirection.Expense)
    {
        var ledger = Svc<Ledger>();
        var data = await ledger.LoadAsync();
        return await ledger.AddAsync(new EntryDraft
        {
            Date = DateTime.Today.AddDays(-daysAgo), Amount = amount, Direction = direction, AccountId = data.DefaultAccount?.Id ?? data.OpenAccounts.First().Id,
            PayeeName = payee, ProjectId = projectId
        });
    }

    private static string Cash200(decimal v) => Amounts.Exact(v, Svc<SettingsService>().Current.Currency);

    // ===== Money: an entry for a project =====

    private static async Task BudgetMoney200Async(StringBuilder log)
    {
        var store = Svc<DataStore>();
        var ledger = Svc<Ledger>();
        await ledger.SeedAsync();
        var shed = await BudgetProject200Async("Shed roof");
        var fence = await BudgetProject200Async("Old fence", ProjectStatus.Done);
        var data = await ledger.LoadAsync();
        Check(log, data.Projects.Any(p => p.Id == shed.Id && p.Name == "Shed roof" && p.IsOpen) && data.Projects.Any(p => p.Id == fence.Id && !p.IsOpen),
            $"Money knows the projects ({data.Projects.Count})");

        var dialog = new EntryDialogViewModel(data, EntryDirection.Expense, null, async d => await ledger.AddAsync(d));
        var labels = dialog.ProjectChoices.Select(c => c.Label).ToList();
        Check(log, labels[0] == "No project" && labels.Contains("Shed roof") && !labels.Contains("Old fence") && dialog is { HasProjects: true, ProjectId: 0, MoreText: "Item, count, tags, project…" },
            $"the entry dialog: “{dialog.MoreText}” — {string.Join(" · ", labels.Take(4))}… (not the one that's done)");
        dialog.SelectProject(shed.Id);
        dialog.AmountText = "120";
        dialog.Payee = "Harbour Timber";
        Check(log, dialog is { ShowMore: true } && dialog.ProjectId == shed.Id, "picked for it (from its page): shown, picked");
        await dialog.SaveCommand.ExecuteAsync(null);
        var spent = await ledger.ForProjectAsync(shed.Id);
        Check(log, spent.Spent == 120 && spent.Entries.Count == 1 && spent.Entries[0].Title.Contains("Harbour Timber", StringComparison.Ordinal),
            $"saved for it: {Cash200(spent.Spent)} — “{spent.Entries.FirstOrDefault()?.Title}”");

        // what counts: out, less what came back; not a transfer, not another project's
        await BudgetEntry200Async(shed.Id, 20, "Harbour Timber", 0, EntryDirection.Income);
        await BudgetEntry200Async(fence.Id, 75, "Fence & Gate", 3);
        await BudgetEntry200Async(null, 9.5m, "Corner Bakery", 0);
        var accounts = data.OpenAccounts.ToList();
        if (accounts.Count >= 2)
            await ledger.AddAsync(new EntryDraft
            {
                Date = DateTime.Today, Amount = 300, Direction = EntryDirection.Expense, Kind = EntryKind.Transfer, AccountId = accounts[0].Id, TransferAccountId = accounts[1].Id,
                ProjectId = shed.Id
            });
        spent = await ledger.ForProjectAsync(shed.Id);
        Check(log, spent.Spent == 100 && spent.Entries.Count == 2, $"120 out, 20 back: {Cash200(spent.Spent)} spent (a transfer and another project's don't count)");

        // taken off (the dialog says 0); kept by what doesn't ask (null)
        var entry = (await store.ListAsync<MoneyEntry>()).First(e => e.ProjectId == shed.Id && e.Direction == EntryDirection.Expense && e.Kind != EntryKind.Transfer);
        data = await ledger.LoadAsync();
        var edit = new EntryDialogViewModel(data, entry.Direction, entry, d => ledger.UpdateAsync(entry, d));
        Check(log, edit.ProjectId == shed.Id && edit.ShowMore, "opened again: its project picked, shown");
        await ledger.UpdateAsync(entry, new EntryDraft { Date = entry.Date, Amount = 125, Direction = entry.Direction, AccountId = entry.AccountId, PayeeName = "Harbour Timber" });
        Check(log, store.Run(db => db.MoneyEntries.First(e => e.Id == entry.Id).ProjectId) == shed.Id, "changed by what doesn't ask about projects: still for it");
        edit = new EntryDialogViewModel((await ledger.LoadAsync()), entry.Direction, entry, d => ledger.UpdateAsync(entry, d));
        edit.ProjectId = 0;
        await edit.SaveCommand.ExecuteAsync(null);
        Check(log, store.Run(db => db.MoneyEntries.First(e => e.Id == entry.Id).ProjectId) == null && (await ledger.ForProjectAsync(shed.Id)).Spent == -20,
            "“No project”: taken off it (only the 20 back is left)");
        // a project that's done: its own entries still offer it
        var fenceEntry = (await store.ListAsync<MoneyEntry>()).First(e => e.ProjectId == fence.Id);
        var fenceEdit = new EntryDialogViewModel(await ledger.LoadAsync(), fenceEntry.Direction, fenceEntry, d => ledger.UpdateAsync(fenceEntry, d));
        Check(log, fenceEdit.ProjectChoices.Any(c => c.Value == fence.Id) && fenceEdit.ProjectId == fence.Id, "one for a project that's done: that project still offered");
    }

    // ===== the project's Budget card =====

    private static async Task BudgetPage200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        string Last() => toasts.Toasts.LastOrDefault()?.Message ?? "";
        await SplitReset200(vm);
        var project = await BudgetProject200Async("Garden shed", budget: 1200);
        await BudgetEntry200Async(project.Id, 450, "Harbour Timber", 20);
        await BudgetEntry200Async(project.Id, 380, "Corner Hardware", 12);
        await BudgetEntry200Async(project.Id, 300, "Roof & Felt", 5);
        await BudgetEntry200Async(project.Id, 30, "Corner Hardware", 2, EntryDirection.Income);
        var page = await PageAsync<ProjectsViewModel>(vm, "Projects", project.Id, 1200);
        // the card is on the overview (the page keeps the tab it was left on — a check before may have left it on Tasks)
        page.Tab = "Overview";
        await Until(() => page.BudgetCount == 4, 30);
        Check(log, page is { BudgetSpent: 1100, BudgetState: "near", HasBudget: true, BudgetCount: 4 } && page.BudgetOfText == "of " + Cash200(1200)
                   && page.BudgetLeftText == $"{Cash200(100)} left · 92% spent" && Math.Abs(page.BudgetFraction - 1100 / 1200.0) < 0.001,
            $"spent {page.BudgetSpentText} {page.BudgetOfText} — “{page.BudgetLeftText}”, near it (amber)");
        // (waits for the card to be drawn: a fixed wait was too short once, with the whole run going)
        bool CardShown()
        {
            var view = FindVisuals<ProjectsView>(window).FirstOrDefault(v => v.IsVisible);
            var texts = view == null ? [] : FindVisuals<TextBlock>(view).Where(t => t.IsVisible).Select(t => t.Text).ToList();
            return texts.Contains("Budget") && texts.Contains(page.BudgetSpentText) && texts.Any(t => t.Contains("Roof & Felt", StringComparison.Ordinal));
        }
        await Until(CardShown, 40);
        Check(log, CardShown(), "the card on the project's overview: the sum and the entries, newest first");
        Check(log, page.BudgetEntries.FirstOrDefault()?.Title.Contains("Corner Hardware", StringComparison.Ordinal) == true && page.BudgetMoreText == "All of them in Money",
            $"newest first: “{page.BudgetEntries.FirstOrDefault()?.Title}”");

        // the budget typed: over it, none, back
        page.BudgetInput = "1000";
        Check(log, page is { BudgetState: "over" } && page.BudgetLeftText == $"{Cash200(100)} over the budget" && page.BudgetFraction == 1, $"a budget of 1000: “{page.BudgetLeftText}” (red)");
        await page.FlushAsync();
        Check(log, (await store.ListAsync<Project>()).First(p => p.Id == project.Id).Budget == 1000, "saved with the project");
        page.BudgetInput = "";
        Check(log, page is { HasBudget: false, BudgetState: "none", BudgetOfText: "spent" } && page.BudgetLeftText == "", "none: only what's spent");
        page.BudgetInput = "about";
        Check(log, !page.HasBudget, "not a number: nothing changes");
        // (as Money reads amounts: one comma is a decimal point, "1 200" or "1200" is twelve hundred)
        page.BudgetInput = "1 200";
        await page.FlushAsync();
        Check(log, page.HasBudget && page.Selected?.Budget == 1200 && (await store.ListAsync<Project>()).First(p => p.Id == project.Id).Budget == 1200,
            $"“1 200”: {page.Selected?.Budget}, saved");

        // Add an expense: Money's dialog, for this project
        var running = page.AddProjectExpenseCommand.ExecuteAsync(null);
        var dialog = await Dialog1411<EntryDialogViewModel>();
        Check(log, dialog is { ShowMore: true, ProjectText: "For Garden shed" } && dialog.ProjectId == project.Id, $"Add an expense: Money's entry dialog, “{dialog?.ProjectText}” under its title");
        if (dialog != null)
        {
            dialog.AmountText = "45";
            dialog.Payee = "Paint Corner";
            await dialog.SaveCommand.ExecuteAsync(null);
        }
        await running;
        await Until(() => page.BudgetCount == 5, 30);
        Check(log, page.BudgetSpent == 1145 && Last() == "Saved in Money", $"… saved: {page.BudgetSpentText} — “{Last()}”");

        // more than the card shows
        await BudgetEntry200Async(project.Id, 12, "Paint Corner", 30);
        await BudgetEntry200Async(project.Id, 8, "Paint Corner", 31);
        page = await PageAsync<ProjectsViewModel>(vm, "Projects", project.Id, 1200);
        await Until(() => page.BudgetCount == 7, 30);
        Check(log, page.BudgetEntries.Count == ProjectsViewModel.BudgetShown && page.BudgetMoreText == "And 1 more — all of them in Money", $"7 of them: 6 shown — “{page.BudgetMoreText}”");

        // one opened and changed
        var first = page.BudgetEntries.First();
        var opening = page.OpenProjectExpenseCommand.ExecuteAsync(first);
        var edit = await Dialog1411<EntryDialogViewModel>();
        Check(log, edit is { IsEdit: true } && edit.ProjectId == project.Id, $"a click on one: it opens (“{first.Title}”)");
        if (edit != null)
        {
            edit.AmountText = "55";
            await edit.SaveCommand.ExecuteAsync(null);
        }
        await opening;
        await Until(() => page.BudgetSpent == 1175, 30);
        Check(log, page.BudgetSpent == 1175, $"45 → 55: {page.BudgetSpentText}");

        // all of them in Money: its entries, only this project's
        page.OpenProjectMoneyCommand.Execute(null);
        await Task.Delay(1200);
        var money = vm.Shell!.GetPage<MoneyViewModel>("Money");
        await Until(() => money?.Entries.HasProjectFilter == true, 30);
        Check(log, money?.Entries is { HasProjectFilter: true, ProjectFilterText: "For Garden shed", IsFiltered: true, SummaryText: "7 entries" },
            $"“All of them in Money”: Entries, {money?.Entries.ProjectFilterText} — {money?.Entries.SummaryText}");
        money?.Entries.ClearProjectFilterCommand.Execute(null);
        Check(log, money?.Entries is { HasProjectFilter: false } && money.Entries.SummaryText != "7 entries", $"its ✕: all of them again ({money?.Entries.SummaryText})");
    }

    // ===== how it looks =====

    private static async Task BudgetLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var project = await BudgetProject200Async("Kitchen shelves", budget: 400);
            project.Description = "Three oak shelves over the counter, and a rail for the pans.";
            await Svc<DataStore>().UpdateAsync(project);
            await BudgetEntry200Async(project.Id, 168.4m, "Harbour Timber", 9);
            await BudgetEntry200Async(project.Id, 42.9m, "Corner Hardware", 6);
            await BudgetEntry200Async(project.Id, 23.5m, "Paint Corner", 2);
            var page = await PageAsync<ProjectsViewModel>(vm, "Projects", project.Id, 1200);
            await Until(() => page.BudgetCount == 3, 30);
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "projects-budget.png"));
            Check(log, page.BudgetState == "ok", $"{page.BudgetSpentText} {page.BudgetOfText}: “{page.BudgetLeftText}”");
            settings.Theme = "graphite";
            page.BudgetInput = "220";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "projects-budget-over-dark.png"));
            page.BudgetInput = "400";
            await page.FlushAsync();
            settings.Theme = theme;
            var running = page.AddProjectExpenseCommand.ExecuteAsync(null);
            var dialog = await Dialog1411<EntryDialogViewModel>();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "projects-budget-dialog.png"));
            dialog?.CancelCommand.Execute(null);
            await running;
        }
        finally
        {
            settings.Theme = theme;
        }
    }
}
#endif
