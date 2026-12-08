#if DEBUG
using System.IO;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 (44): a loan's instalment paid from Upcoming bills — the ✓ on its row, as Money → Loans pays it: the interest on
/// what's still owed, the rest off the loan, an entry in the ledger from its account; paid early (today) the next one due is
/// the one after; overdue, it's dated its due date; the last one pays it off; Undo takes it back for good (not to the bin).
/// Money → Loans paying a few days early moves on too now. Made-up loans; nothing leaves the computer.
/// </summary>
internal static partial class DebugAutomation
{
    private const string Lp200 = " (loan test)";

    private static async Task LoanPayClean200Async()
    {
        var store = Svc<DataStore>();
        var loans = store.Run(db => db.MoneyLoans.IgnoreQueryFilters().AsEnumerable().Where(l => l.Name.EndsWith(Lp200, StringComparison.Ordinal)).Select(l => l.Id).ToList());
        var accounts = store.Run(db => db.MoneyAccounts.IgnoreQueryFilters().AsEnumerable().Where(a => a.Name.EndsWith(Lp200, StringComparison.Ordinal)).Select(a => a.Id).ToList());
        await store.RunAsync(db =>
            db.MoneyEntries.IgnoreQueryFilters().Where(e => e.LoanId != null && loans.Contains(e.LoanId.Value) || e.AccountId != null && accounts.Contains(e.AccountId.Value)).ExecuteDelete()
            + db.LoanPayments.IgnoreQueryFilters().Where(p => loans.Contains(p.LoanId)).ExecuteDelete()
            + db.MoneyLoans.IgnoreQueryFilters().Where(l => loans.Contains(l.Id)).ExecuteDelete()
            + db.MoneyAccounts.IgnoreQueryFilters().Where(a => accounts.Contains(a.Id)).ExecuteDelete());
        Svc<Ledger>().NotifyChanged();
    }

    /// <summary>1,200 at 6 % over a year, its instalment due in <paramref name="dueIn"/> days, paid from <paramref name="account"/>.</summary>
    private static async Task<MoneyLoan> LoanPayLoan200Async(string name, int dueIn, MoneyAccount account, decimal repaidBefore = 0)
    {
        var due = DateTime.Today.AddDays(dueIn);
        var loan = new MoneyLoan
        {
            Name = name + Lp200, Lender = "Made-up Bank", Principal = 1200m, Rate = 6m, TermMonths = 12, StartDate = due.AddMonths(-1), PaymentDay = due.Day,
            AccountId = account.Id, RepaidBefore = repaidBefore, Color = "slate"
        };
        await Svc<Ledger>().SaveLoanAsync(loan);
        return loan;
    }

    private static List<LoanPayment> LoanPays200(MoneyLoan loan) => Svc<DataStore>().Run(db => db.LoanPayments.IgnoreQueryFilters().Where(p => p.LoanId == loan.Id).ToList());

    private static async Task LoanPayWidget200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var (currency, period) = (settings.Currency, settings.DashboardBillsPeriod);
        var ledger = Svc<Ledger>();
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var dash0 = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 600);
        bool shownBefore = dash0.Widgets.Any(w => w.Key == "bills");
        // only Upcoming bills on the dashboard, for the picture (the others come back after)
        var others = dash0.Widgets.Where(w => w.Key != "bills").ToList();
        try
        {
            settings.Currency = "EUR";
            settings.DashboardBillsPeriod = "week";
            await SplitReset200(vm);
            foreach (var w in others) dash0.HideWidgetCommand.Execute(w);
            await LoanPayClean200Async();
            await ledger.SeedAsync();
            var today = DateTime.Today;
            var account = new MoneyAccount { Name = "Loan account" + Lp200, Type = MoneyAccountType.Checking, Opening = 2000, OpeningDate = today.AddDays(-60), SortOrder = 95, Color = "teal" };
            await ledger.SaveAsync(account);
            var car = await LoanPayLoan200Async("Car loan", 3, account);
            var old = await LoanPayLoan200Async("Old loan", -5, account);
            var last = await LoanPayLoan200Async("Last bit", 2, account, repaidBefore: 1150m);
            var instalment = LedgerData.InstalmentOf(car);

            var bills = await Widget200Async<UpcomingBillsWidget>(vm, "bills");
            UpcomingRow? Row(MoneyLoan l) => bills.Items.FirstOrDefault(r => r.Loan?.Id == l.Id);
            var carRow = Row(car);
            Check(log, carRow is { CanPay: true } && carRow.Amount == instalment && carRow.PayTip.Contains("interest", StringComparison.Ordinal) && Row(old) is { CanPay: true, IsOverdue: true },
                $"a loan's row has the ✓ too: “{carRow?.PayTip}”");
            await Task.Delay(400);
            Capture(window, Path.Combine(dir, "loan-pay.png"));

            // paid a few days early: today, for the instalment due in three days — the next one is a month on
            toasts.Toasts.Clear();
            await bills.PayCommand.ExecuteAsync(carRow);
            var d = await ledger.LoadAsync();
            var paid = LoanPays200(car).SingleOrDefault();
            var entry = paid?.EntryId is int eid ? d.Entries.FirstOrDefault(e => e.Id == eid) : null;
            Check(log, paid is { IsExtra: false } && paid.Date == today && paid.ForDate == today.AddDays(3) && paid.Amount == instalment && paid.Interest == 6m && paid.Principal == instalment - 6m
                       && entry is { Direction: EntryDirection.Expense } && entry.AccountId == account.Id && entry.Amount == instalment,
                $"paid early: {paid?.Amount:0.00} today — 6.00 interest (a month on 1,200 at 6 %), {paid?.Principal:0.00} off the loan, an entry from its account");
            var next = d.LoanStateOf(d.Loans.First(l => l.Id == car.Id)).NextDue;
            Check(log, next == today.AddDays(3).AddMonths(1) && Row(car) == null, $"…the next one due is a month on ({next:d MMM}), off this week's list");
            var toast = toasts.Toasts.LastOrDefault();
            Check(log, toast?.Message == $"Paid {d.Money(instalment)} for Car loan{Lp200} — {d.Money(instalment - 6m)} off the loan, {d.Money(6m)} interest" && toast.ActionText == "Undo",
                $"the toast: “{toast?.Message}”, with Undo");

            // overdue: dated its due date
            await bills.PayCommand.ExecuteAsync(Row(old));
            var late = LoanPays200(old).SingleOrDefault();
            d = await ledger.LoadAsync();
            Check(log, late is { } && late.Date == today.AddDays(-5) && late.ForDate == today.AddDays(-5) && d.LoanStateOf(d.Loans.First(l => l.Id == old.Id)).NextDue == today.AddDays(-5).AddMonths(1),
                "overdue: dated its due date (as Money → Loans offers), the next one a month after it");

            // the last of it: 50 left and its interest — paid off
            var lastRow = Row(last);
            await bills.PayCommand.ExecuteAsync(lastRow);
            var final = LoanPays200(last).SingleOrDefault();
            d = await ledger.LoadAsync();
            Check(log, lastRow?.Amount == 50.25m && final is { Principal: 50m, Interest: 0.25m } && d.Loans.First(l => l.Id == last.Id).Status == LoanStatus.PaidOff && Row(last) == null
                       && toasts.Toasts.LastOrDefault()?.Message.EndsWith(" · paid off", StringComparison.Ordinal) == true,
                $"the last instalment (50 left + 0.25 interest): paid off — “{toasts.Toasts.LastOrDefault()?.Message}”");

            // Undo: gone for good (not to the bin), the loan active again, its row back
            int binned = store.Run(db => db.BinEntries.IgnoreQueryFilters().Count());
            UndoLast200();
            await Until(() => LoanPays200(last).Count == 0, 40);
            await Task.Delay(300);
            bills = await Widget200Async<UpcomingBillsWidget>(vm, "bills");
            d = await ledger.LoadAsync();
            Check(log, LoanPays200(last).Count == 0 && d.Loans.First(l => l.Id == last.Id).Status == LoanStatus.Active && Row(last) != null
                       && store.Run(db => db.BinEntries.IgnoreQueryFilters().Count()) == binned && (final?.EntryId is not int fe || d.Entries.All(e => e.Id != fe)),
                "Undo: the payment and its entry go for good (not to the bin), the loan is active again, its row back");
        }
        finally
        {
            await LoanPayClean200Async();
            settings.Currency = currency;
            settings.DashboardBillsPeriod = period;
            toasts.Toasts.Clear();
            var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 600);
            if (!shownBefore && dash.Widgets.OfType<UpcomingBillsWidget>().FirstOrDefault() is { } w) dash.HideWidgetCommand.Execute(w);
            foreach (var o in others)
                if (dash.HiddenWidgets.Contains(o)) dash.ShowWidgetCommand.Execute(o);
        }
    }

    /// <summary>Money → Loans: paid a few days early, the instalment is done (before 2.0.0 it was asked for again).</summary>
    private static async Task LoanPayMoney200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var currency = settings.Currency;
        var ledger = Svc<Ledger>();
        try
        {
            settings.Currency = "EUR";
            await SplitReset200(vm);
            await LoanPayClean200Async();
            await ledger.SeedAsync();
            var today = DateTime.Today;
            var account = new MoneyAccount { Name = "Loan account" + Lp200, Type = MoneyAccountType.Checking, Opening = 2000, OpeningDate = today.AddDays(-60), SortOrder = 95, Color = "teal" };
            await ledger.SaveAsync(account);
            var bike = await LoanPayLoan200Async("Bike loan", 4, account);
            var money = await PageAsync<MoneyViewModel>(vm, "Money", new MoneyTarget("Loans"), 1200);
            await Until(() => money.Loans.Cards.Any(c => c.Loan.Id == bike.Id), 40);
            var card = money.Loans.Cards.First(c => c.Loan.Id == bike.Id);
            var paying = money.Loans.PayCommand.ExecuteAsync(card);
            var dialog = await Dialog1411<LoanPayDialogViewModel>();
            bool today0 = dialog?.Date == today;
            dialog?.SaveCommand.Execute(null);
            await paying;
            var d = await ledger.LoadAsync();
            var p = LoanPays200(bike).SingleOrDefault();
            var next = d.LoanStateOf(d.Loans.First(l => l.Id == bike.Id)).NextDue;
            Check(log, today0 && p is { } && p.Date == today && p.ForDate == today.AddDays(4) && next == today.AddDays(4).AddMonths(1),
                $"Money → Loans, paid four days early (today): that instalment is done — next due {next:d MMM}");
        }
        finally
        {
            await LoanPayClean200Async();
            settings.Currency = currency;
        }
    }
}
#endif
