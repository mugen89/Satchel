using System.Globalization;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// 2.0.0 Licences &amp; keys: the days that matter — the next renewal (one that renews rolls on from its first day), the end,
/// the day to redeem by — near, past, and when to be reminded; the side's line; the same key twice; Money's category.
/// </summary>
public static class LicenseMath
{
    /// <summary>The renewal periods to pick from (months).</summary>
    public static readonly int[] RenewPeriods = [1, 3, 6, 12, 24, 36];

    /// <summary>"a month", "3 months", "a year", "2 years".</summary>
    public static string Every(int months) => months switch
    {
        1 => "a month",
        12 => "a year",
        _ when months % 12 == 0 => $"{months / 12} years",
        _ => $"{months} months"
    };

    /// <summary>"every month", "every 3 months", "every year", "every 2 years" (the list to pick from).</summary>
    public static string EveryLabel(int months) => months switch
    {
        1 => "every month",
        12 => "every year",
        _ => "every " + Every(months)
    };

    /// <summary>
    /// The day it ends, renews or is to be redeemed by — one that renews: the next renewal on or after
    /// <paramref name="today"/>; given away, or none said: null.
    /// </summary>
    public static DateTime? NextEnd(LicenseKey k, DateTime today)
    {
        if (k.State == LicenseState.GivenAway || k.EndsOn is not { } first) return null;
        var end = first.Date;
        if (k.State == LicenseState.InUse && k.Renews && k.RenewMonths > 0)
            for (int i = 1; end < today.Date && i <= 1200; i++) end = first.Date.AddMonths(k.RenewMonths * i);
        return end;
    }

    /// <summary>Days until <see cref="NextEnd"/> (0: today; below 0: past); null: no day.</summary>
    public static int? DaysLeft(LicenseKey k, DateTime today) => NextEnd(k, today) is { } end ? (end - today.Date).Days : null;

    /// <summary>How near is near: its reminder's days, or two weeks with no reminder.</summary>
    public static int SoonDays(LicenseKey k) => k.RemindDays >= 0 ? Math.Max(k.RemindDays, 1) : 14;

    /// <summary>Its day is near (today included).</summary>
    public static bool IsSoon(LicenseKey k, DateTime today) => DaysLeft(k, today) is int d && d >= 0 && d <= SoonDays(k);

    /// <summary>Ended (it doesn't renew), or its day to redeem by has passed.</summary>
    public static bool IsPast(LicenseKey k, DateTime today) => DaysLeft(k, today) is < 0;

    /// <summary>The reminder: from its days before up to the day itself (one that renews: each time).</summary>
    public static bool IsDueToRemind(LicenseKey k, DateTime today) =>
        k.RemindDays >= 0 && DaysLeft(k, today) is int d && d >= 0 && d <= k.RemindDays;

    /// <summary>"today", "tomorrow", "in 12 days".</summary>
    public static string In(int days) => days switch { 0 => "today", 1 => "tomorrow", _ => $"in {days} days" };

    /// <summary>
    /// "Renews on 03/01/2027 — in 12 days", "Ends today", "Ended on 03/01/2026", "Redeem it by 03/01/2027 — tomorrow",
    /// "Its day to redeem by was 03/01/2026", "Given to Mara on 03/01/2026"; nothing to say: "".
    /// </summary>
    public static string EndText(LicenseKey k, DateTime today)
    {
        if (k.State == LicenseState.GivenAway)
            return (k.GivenTo.Trim().Length > 0 ? "Given to " + k.GivenTo.Trim() : "Given away") + (k.GivenOn is { } on ? " on " + Format.Date(on) : "");
        if (NextEnd(k, today) is not { } end) return "";
        int d = (end - today.Date).Days;
        if (k.State == LicenseState.ToRedeem)
            return d < 0 ? $"Its day to redeem by was {Format.Date(end)}" : d == 0 ? "Redeem it today — its last day" : $"Redeem it by {Format.Date(end)} — {In(d)}";
        if (k.Renews) return d == 0 ? "Renews today" : $"Renews on {Format.Date(end)} — {In(d)}";
        return d < 0 ? $"Ended on {Format.Date(end)}" : d == 0 ? "Ends today" : $"Ends on {Format.Date(end)} — {In(d)}";
    }

    /// <summary>The side's line, short: what's near or past first, then the store and the computers (or where it came from, or to whom it went).</summary>
    public static string SideText(LicenseKey k, DateTime today)
    {
        var parts = new List<string>();
        var left = DaysLeft(k, today);
        switch (k.State)
        {
            case LicenseState.GivenAway:
                parts.Add(k.GivenTo.Trim().Length > 0 ? "given to " + k.GivenTo.Trim() : "given away");
                if (k.GivenOn is { } on) parts.Add(Format.Date(on));
                break;
            case LicenseState.ToRedeem:
                if (left is int r) parts.Add(r < 0 ? "its day to redeem by passed" : r <= SoonDays(k) ? "redeem it " + (r == 0 ? "today" : r == 1 ? "by tomorrow" : $"within {r} days") : "by " + Format.Date(NextEnd(k, today)!.Value));
                if (k.From.Trim().Length > 0) parts.Add("from " + k.From.Trim());
                if (parts.Count == 0) parts.Add("to redeem");
                break;
            default:
                if (left is int e && (e < 0 || e <= SoonDays(k)))
                    parts.Add(e < 0 ? "ended " + Format.Date(NextEnd(k, today)!.Value) : (k.Renews ? "renews " : "ends ") + In(e));
                if (k.Store.Trim().Length > 0) parts.Add(k.Store.Trim());
                if (k.SeatsUsed > 0) parts.Add(k.SeatsText);
                if (parts.Count == 0) parts.Add(LicenseKey.KindName(k.Kind) + (k.Version.Trim().Length > 0 ? " " + k.Version.Trim() : ""));
                break;
        }
        return string.Join(" · ", parts);
    }

    /// <summary>A key to compare: no spaces, dashes or case ("abcd-1234 efgh" and "ABCD1234EFGH" are the same).</summary>
    public static string Normalize(string? key) =>
        new string((key ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    /// <summary>Another entry with the same key (keys of fewer than 5 letters and digits aren't compared).</summary>
    public static LicenseKey? SameKey(string? key, IEnumerable<LicenseKey> others)
    {
        var mine = Normalize(key);
        return mine.Length < 5 ? null : others.FirstOrDefault(o => Normalize(o.Key) == mine);
    }

    /// <summary>Money's category for what it cost: a software one if there is, games under entertainment, one that renews under subscriptions.</summary>
    public static int? CategoryFor(LicenseKind kind, bool renews, IEnumerable<MoneyCategory> categories)
    {
        var expense = categories.Where(c => c.Kind != LedgerCategoryKind.Income && !c.IsArchived).ToList();
        MoneyCategory? Named(params string[] words) =>
            expense.FirstOrDefault(c => words.Any(w => c.Name.Contains(w, StringComparison.OrdinalIgnoreCase)));
        return (kind switch
        {
            LicenseKind.Game => Named("game") ?? Named("entertain"),
            _ when renews => Named("subscription") ?? Named("software"),
            LicenseKind.Software => Named("software", "computer", "tech"),
            _ => null
        })?.Id;
    }

    /// <summary>"39.99 €" — whole amounts without decimals, like Money.</summary>
    public static string Cash(decimal amount, string currency) => Subscription.FormatMoney(amount, currency);

    /// <summary>A price as it's written in a box ("39.99"; none: "").</summary>
    public static string Write(decimal? price) => price is { } p ? p.ToString(p == Math.Round(p) ? "0" : "0.00", CultureInfo.CurrentCulture) : "";
}
