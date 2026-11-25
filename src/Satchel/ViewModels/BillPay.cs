using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>What paying a bill or subscription changed — enough to undo it.</summary>
public sealed record BillPayment(Subscription Item, Payment Payment, MoneyEntry? Entry, DateTime PreviousDue, int? PreviousAccountId, bool WasActive)
{
    /// <summary>"Paid 13.99 € — next due Fri, 19 Dec · in the ledger" ("next due tomorrow").</summary>
    public string Message
    {
        get
        {
            var paid = Subscription.FormatMoney(Payment.Amount, Payment.Currency);
            var next = Format.FriendlyDay(Item.NextDue);
            if ((Item.NextDue.Date - DateTime.Today).Days is 0 or 1) next = next.ToLowerInvariant();
            return (Item.IsActive ? $"Paid {paid} — next due {next}" : $"Paid {paid}") + (Entry != null ? " · in the ledger" : "");
        }
    }
}

/// <summary>
/// Paying a bill or subscription: Money → Bills and the dashboard's Upcoming bills (1.5.2) do it the same way. The caller saves
/// the item afterwards (its due date moved on).
/// </summary>
public static class BillPay
{
    /// <summary>
    /// Logs a payment for the current due date and moves the due date on (past any dates already gone by). A bill (its amount
    /// changes) asks what was really paid; with a ledger account the payment is also written into the ledger (in a foreign
    /// currency it asks what it cost in yours). Null when the dialog was cancelled.
    /// </summary>
    public static async Task<BillPayment?> PayAsync(Subscription s, DataStore store, Ledger ledger, DialogService dialogs, string mainCurrency, LedgerData? data)
    {
        bool foreign = s.AccountId != null && !string.Equals(s.Currency, mainCurrency, StringComparison.OrdinalIgnoreCase);
        decimal amount = s.Amount, ledgerAmount = s.Amount;
        var date = DateTime.Today;
        var previousAccount = s.AccountId;
        if (s.Kind == MoneyKind.Bill || foreign)
        {
            var dialog = new PayBillDialogViewModel(s, mainCurrency, data);
            if (await dialogs.ShowAsync(dialog) is not true || dialog.Amount is not { } paid) return null;
            amount = paid;
            ledgerAmount = dialog.LedgerAmount ?? paid;
            date = dialog.Date;
            // Only when "Paid from" was shown: a bill kept out of the ledger stays out (the picker still holds the default account).
            if (dialog.InLedger && dialog.Account?.Id is int acc && acc != s.AccountId) s.AccountId = acc;
        }
        var payment = new Payment { SubscriptionId = s.Id, Date = date, Amount = amount, Currency = s.Currency };
        await store.AddAsync(payment);
        var entry = s.AccountId != null ? await ledger.PostPaymentAsync(s, payment, ledgerAmount) : null;
        var previous = s.NextDue;
        bool wasActive = s.IsActive;
        if (s.Cycle == BillingCycle.Once) s.IsActive = false;
        else
        {
            var next = s.Advance(s.NextDue);
            while (next.Date <= DateTime.Today) next = s.Advance(next);
            s.NextDue = next;
        }
        return new BillPayment(s, payment, entry, previous, previousAccount, wasActive);
    }

    /// <summary>
    /// Takes a payment back: the payment and its ledger entry go, and <paramref name="item"/> (the paid one, or a fresh copy of
    /// it) gets its due date back. The caller saves the item.
    /// </summary>
    public static async Task UndoAsync(BillPayment paid, Ledger ledger, Subscription item)
    {
        await ledger.DeletePaymentAsync(paid.Payment);
        item.NextDue = paid.PreviousDue;
        item.IsActive = paid.WasActive;
        item.AccountId = paid.PreviousAccountId;
    }
}
