using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

// ===== 2.0.0 (43): will the money be there? What's due against what's in the account each one is paid from =====

/// <summary>
/// One account's days ahead: what's in it today, what's due from it in the period, what's left after — and the first
/// payment that would take it below where you want it (below zero, below a floor you chose, a card past its limit).
/// </summary>
public sealed record AccountAhead(MoneyAccount Account, decimal Now, decimal Due, int Payments, decimal After, decimal? Floor,
    UpcomingRow? FirstShort, decimal ShortAt, string Currency)
{
    public string Name => Account.Name;
    public string Color => Account.Color;
    public string Glyph => Account.Glyph;
    public bool IsShort => FirstShort != null;
    public string NowText => MoneyAhead.Money(Now, Currency);
    public string AfterText => MoneyAhead.Money(After, Currency);
    /// <summary>"1,240 € → 860 €": now, and after what's due.</summary>
    public string Text => $"{NowText} → {AfterText}";
    /// <summary>"below zero", "below the 200 € you keep there", "past its credit limit".</summary>
    public string Below => MoneyAhead.Below(Account, Floor ?? 0, Currency);

    public string Tip
    {
        get
        {
            var text = $"{Name}: {NowText} now · {MoneyAhead.Money(Due, Currency)} due from it ({(Payments == 1 ? "1 payment" : $"{Payments} payments")}) · {AfterText} after";
            if (FirstShort is { } row)
                text += $"\n{row.Name} ({row.AmountText}) {MoneyAhead.When(row)} takes it to {MoneyAhead.Money(ShortAt, Currency)} — {Below}";
            return text;
        }
    }
}

/// <summary>2.0.0 (43): the days ahead of each account that pays something — for Upcoming bills and the bell.</summary>
public static class MoneyAhead
{
    /// <summary>The bell says it this many days ahead (today and the next six).</summary>
    public const int BellDays = 7;

    /// <summary>The accounts (those that run short first) and, for each payment that leaves its account short, what to say.</summary>
    public sealed record Result(List<AccountAhead> Accounts, Dictionary<UpcomingRow, string> Tips);

    public static int? AccountOf(UpcomingRow row) => row.Bill?.AccountId ?? row.Loan?.AccountId;

    /// <summary>
    /// Walks each account through the period: what's in it today; then, day by day, what's already in the ledger dated ahead
    /// (a salary or a transfer entered in advance — first on its day) and the payments due from it (one overdue counts today).
    /// Payments in another currency aren't counted (what they cost in yours isn't known).
    /// </summary>
    public static Result Work(LedgerData d, IReadOnlyList<UpcomingRow> rows, DateTime today, DateTime to)
    {
        today = today.Date;
        to = to.Date;
        var tips = new Dictionary<UpcomingRow, string>(ReferenceEqualityComparer.Instance);
        var accounts = new List<AccountAhead>();
        var mine = rows.Where(r => string.Equals(r.Currency, d.Currency, StringComparison.OrdinalIgnoreCase) && AccountOf(r) != null)
            .GroupBy(r => AccountOf(r)!.Value);
        foreach (var group in mine)
        {
            if (!d.AccountById.TryGetValue(group.Key, out var account) || account.IsArchived) continue;
            var now = d.Balance(account, today);
            var steps = new List<(DateTime Day, int Order, decimal Change, UpcomingRow? Row)>();
            foreach (var e in d.Entries)
            {
                var day = e.Date.Date;
                if (day <= today || day > to) continue;
                if (e.AccountId == account.Id) steps.Add((day, 0, e.Signed, null));
                if (e.Kind == EntryKind.Transfer && e.TransferAccountId == account.Id) steps.Add((day, 0, e.Amount, null));
            }
            foreach (var r in group) steps.Add((r.Date.Date < today ? today : r.Date.Date, 1, -r.Amount, r));
            steps = [.. steps.OrderBy(s => s.Day).ThenBy(s => s.Order)];

            var floor = account.WarnBelow;
            decimal balance = now, due = 0;
            int payments = 0;
            UpcomingRow? first = null;
            decimal firstAt = 0;
            foreach (var step in steps)
            {
                balance += step.Change;
                if (step.Row is not { } row) continue;
                due += row.Amount;
                payments++;
                if (floor is not { } f || balance >= f) continue;
                tips[row] = $"{account.Name}: {MoneyAhead.Money(balance, d.Currency)} after this — {Below(account, f, d.Currency)}";
                if (first == null) (first, firstAt) = (row, balance);
            }
            accounts.Add(new AccountAhead(account, now, due, payments, balance, floor, first, firstAt, d.Currency));
        }
        accounts = [.. accounts.OrderByDescending(a => a.IsShort).ThenBy(a => a.FirstShort?.Date ?? DateTime.MaxValue).ThenByDescending(a => a.Due)];
        return new Result(accounts, tips);
    }

    /// <summary>"1,240 €", "985.01 €", "−12.40 €" (a real minus).</summary>
    public static string Money(decimal amount, string currency) =>
        amount < 0 ? "−" + Subscription.FormatMoney(-amount, currency) : Subscription.FormatMoney(amount, currency);

    public static string Below(MoneyAccount account, decimal floor, string currency) =>
        account.Floor == null && account.Type == MoneyAccountType.CreditCard ? "past its credit limit"
        : floor > 0 ? $"below the {MoneyAhead.Money(floor, currency)} you keep there"
        : floor < 0 ? $"more than {MoneyAhead.Money(-floor, currency)} below zero"
        : "below zero";

    /// <summary>"today", "tomorrow", "on Wednesday", "on Tue, 29 Dec" — one overdue: today.</summary>
    public static string When(UpcomingRow row) => When(row.Date.Date < DateTime.Today ? DateTime.Today : row.Date);

    public static string When(DateTime day)
    {
        var text = Format.FriendlyDay(day);
        return (day.Date - DateTime.Today).Days is 0 or 1 ? text.ToLowerInvariant() : "on " + text;
    }

    /// <summary>"Bank card runs short on Friday: −12.40 € after StreamBox"; several: "3 accounts run short — Bank card first, on Friday".</summary>
    public static string ShortText(IReadOnlyList<AccountAhead> accounts)
    {
        var shorts = accounts.Where(a => a.IsShort).ToList();
        if (shorts.Count == 0) return "";
        var a = shorts[0];
        var row = a.FirstShort!;
        return shorts.Count == 1
            ? $"{a.Name} runs short {When(row)}: {MoneyAhead.Money(a.ShortAt, a.Currency)} after {row.Name}"
            : $"{shorts.Count} accounts run short — {a.Name} first, {When(row)}";
    }
}
