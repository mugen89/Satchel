using System.Globalization;
using Satchel.Core;

namespace Satchel.Models;

/// <summary>How soon a job is due.</summary>
public enum HomeDue { None = 0, Later = 1, Soon = 2, Today = 3, Late = 4 }

/// <summary>
/// 2.0.0, Home &amp; car's sums: a job's next date and distance once done, how soon it's due, a vehicle's odometer, fuel
/// consumption and costs. Plain functions, so the tests can check them without a window.
/// </summary>
public static class HomeMath
{
    // ----- the kinds -----

    public static readonly IReadOnlyList<HomeJobKind> JobKinds =
    [
        HomeJobKind.Service, HomeJobKind.Check, HomeJobKind.Filter, HomeJobKind.Tyres, HomeJobKind.Clean,
        HomeJobKind.Insurance, HomeJobKind.Registration, HomeJobKind.Inspection, HomeJobKind.Vignette, HomeJobKind.Other,
    ];

    public static readonly IReadOnlyList<HomeLogKind> LogKinds =
    [
        HomeLogKind.Fuel, HomeLogKind.Service, HomeLogKind.Repair, HomeLogKind.Parts, HomeLogKind.Insurance, HomeLogKind.Tax,
        HomeLogKind.Parking, HomeLogKind.Wash, HomeLogKind.Other,
    ];

    public static string KindTitle(HomeJobKind kind) => kind switch
    {
        HomeJobKind.Service => "Service",
        HomeJobKind.Check => "Check-up",
        HomeJobKind.Filter => "New filter",
        HomeJobKind.Tyres => "Tyre change",
        HomeJobKind.Clean => "Cleaning",
        HomeJobKind.Insurance => "Insurance",
        HomeJobKind.Registration => "Registration and tax",
        HomeJobKind.Inspection => "Technical inspection",
        HomeJobKind.Vignette => "Vignette",
        _ => "Job",
    };

    public static string KindGlyph(HomeJobKind kind) => kind switch
    {
        HomeJobKind.Service => Glyphs.Repair,
        HomeJobKind.Check => Glyphs.Checklist,
        HomeJobKind.Filter => Glyphs.Filter,
        HomeJobKind.Tyres => Glyphs.Repeat,
        HomeJobKind.Clean => Glyphs.Sparkle,
        HomeJobKind.Insurance => Glyphs.Shield,
        HomeJobKind.Registration => Glyphs.Document,
        HomeJobKind.Inspection => Glyphs.Car,
        HomeJobKind.Vignette => Glyphs.Slip,
        _ => Glyphs.Tools,
    };

    /// <summary>A new job's usual rhythm: every so many months and km, whether it keeps its date, how early to remind.</summary>
    public static (int Months, int Km, bool KeepsDate, int RemindDays) Defaults(HomeJobKind kind, bool vehicle) => kind switch
    {
        HomeJobKind.Service => (12, vehicle ? 15000 : 0, false, 14),
        HomeJobKind.Check => (12, 0, false, 14),
        HomeJobKind.Filter => (6, vehicle ? 15000 : 0, false, 7),
        HomeJobKind.Tyres => (6, 0, false, 14),
        HomeJobKind.Clean => (3, 0, false, 3),
        HomeJobKind.Insurance => (12, 0, true, 30),
        HomeJobKind.Registration => (12, 0, true, 30),
        HomeJobKind.Inspection => (12, 0, false, 30),
        HomeJobKind.Vignette => (12, 0, false, 14),
        _ => (12, 0, false, 14),
    };

    public static string LogTitle(HomeLogKind kind) => kind switch
    {
        HomeLogKind.Fuel => "Fuel",
        HomeLogKind.Service => "Service",
        HomeLogKind.Repair => "Repair",
        HomeLogKind.Parts => "Parts",
        HomeLogKind.Insurance => "Insurance",
        HomeLogKind.Tax => "Tax and fees",
        HomeLogKind.Parking => "Parking and tolls",
        HomeLogKind.Wash => "Wash",
        _ => "Other",
    };

    /// <summary>The kind as "most on …" says it: "repairs", "parts", "tax and fees".</summary>
    public static string LogNoun(HomeLogKind kind) => kind switch
    {
        HomeLogKind.Fuel => "fuel",
        HomeLogKind.Service => "services",
        HomeLogKind.Repair => "repairs",
        HomeLogKind.Parts => "parts",
        HomeLogKind.Insurance => "insurance",
        HomeLogKind.Tax => "tax and fees",
        HomeLogKind.Parking => "parking and tolls",
        HomeLogKind.Wash => "washes",
        _ => "other things",
    };

    public static string LogGlyph(HomeLogKind kind) => kind switch
    {
        HomeLogKind.Fuel => Glyphs.Drop,
        HomeLogKind.Service => Glyphs.Repair,
        HomeLogKind.Repair => Glyphs.Tools,
        HomeLogKind.Parts => Glyphs.Package,
        HomeLogKind.Insurance => Glyphs.Shield,
        HomeLogKind.Tax => Glyphs.Bank,
        HomeLogKind.Parking => Glyphs.MapPin,
        HomeLogKind.Wash => Glyphs.Sparkle,
        _ => Glyphs.Cash,
    };

    /// <summary>The cost a job's work usually is in the log.</summary>
    public static HomeLogKind LogKindOf(HomeJobKind kind) => kind switch
    {
        HomeJobKind.Insurance => HomeLogKind.Insurance,
        HomeJobKind.Registration or HomeJobKind.Vignette or HomeJobKind.Inspection => HomeLogKind.Tax,
        HomeJobKind.Clean => HomeLogKind.Wash,
        HomeJobKind.Filter => HomeLogKind.Parts,
        _ => HomeLogKind.Service,
    };

    // ----- when it's due -----

    /// <summary>
    /// Done on a day (at a reading): the next date and distance. A job that keeps its date (a renewal) moves on by its
    /// months from its own date, past the day it was done; the others count from the day they were done.
    /// </summary>
    public static (DateTime? DueOn, int DueKm) NextAfter(HomeJob job, DateTime doneOn, int doneKm)
    {
        DateTime? due = null;
        if (job.EveryMonths > 0)
        {
            if (job.KeepsDate && job.DueOn is { } was)
            {
                var next = was.Date;
                do next = next.AddMonths(job.EveryMonths);
                while (next <= doneOn.Date);
                due = next;
            }
            else
                due = doneOn.Date.AddMonths(job.EveryMonths);
        }
        else if (job.DueOn is { } once && once.Date > doneOn.Date)
            due = once.Date; // done early, not repeating by time: its date stays
        int km = job.EveryKm > 0 && doneKm > 0 ? doneKm + job.EveryKm : 0;
        return (due, km);
    }

    /// <summary>"Soon" by distance: within a tenth of its distance, and at least 500 km.</summary>
    public static int KmSoon(HomeJob job) => Math.Max(500, job.EveryKm / 10);

    public static HomeDue DueBy(HomeJob job, DateTime today, int odometer)
    {
        var byDate = HomeDue.None;
        if (job.DueOn is { } due)
        {
            int days = (due.Date - today.Date).Days;
            byDate = days < 0 ? HomeDue.Late : days == 0 ? HomeDue.Today : days <= Math.Max(job.RemindDays, 7) ? HomeDue.Soon : HomeDue.Later;
        }
        var byKm = HomeDue.None;
        if (job.DueKm > 0 && odometer > 0)
        {
            int left = job.DueKm - odometer;
            byKm = left <= 0 ? HomeDue.Late : left <= KmSoon(job) ? HomeDue.Soon : HomeDue.Later;
        }
        return (HomeDue)Math.Max((int)byDate, (int)byKm);
    }

    /// <summary>"in 12 days · 3 Mar", "today", "3 days late", "at 120,000 km · 450 km to go", "450 km late".</summary>
    public static string DueText(HomeJob job, DateTime today, int odometer)
    {
        var parts = new List<string>();
        if (job.DueOn is { } due)
        {
            int days = (due.Date - today.Date).Days;
            parts.Add(days switch
            {
                < -60 => $"{Months(-days)} late",
                < -1 => $"{-days} days late",
                -1 => "a day late",
                0 => "today",
                1 => "tomorrow",
                > 60 => "in " + Months(days),
                _ => $"in {days} days",
            } + (days > 1 || days < -1 ? " · " + Format.FriendlyDay(due) : ""));
        }
        if (job.DueKm > 0)
        {
            if (odometer <= 0) parts.Add($"at {Km(job.DueKm)}");
            else
            {
                int left = job.DueKm - odometer;
                parts.Add(left > 0 ? $"at {Km(job.DueKm)} · {Km(left)} to go" : left == 0 ? $"at {Km(job.DueKm)} · now" : $"{Km(-left)} late");
            }
        }
        return parts.Count == 0 ? "No date yet" : string.Join(" · ", parts);
    }

    /// <summary>A far date, roughly: "3 months", "a year", "2 years".</summary>
    private static string Months(int days)
    {
        int months = Math.Max(2, (int)Math.Round(days / 30.44));
        return months % 12 != 0 ? $"{months} months" : months == 12 ? "a year" : $"{months / 12} years";
    }

    public static string Km(int km) => km.ToString("#,0", CultureInfo.CurrentCulture) + " km";

    /// <summary>"Every 12 months or 15,000 km", "Every 6 months", "Every 15,000 km", "Once".</summary>
    public static string EveryText(HomeJob job)
    {
        var months = job.EveryMonths switch { 0 => "", 1 => "every month", 12 => "every year", 24 => "every 2 years", var m => $"every {m} months" };
        var km = job.EveryKm > 0 ? $"every {Km(job.EveryKm)}" : "";
        var text = months.Length > 0 && km.Length > 0 ? $"{months} or {km}" : months + km;
        return text.Length == 0 ? "Once" : char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..];
    }

    // ----- a vehicle's numbers -----

    /// <summary>The highest reading known for the vehicle (from its log and its jobs done); 0 = none yet.</summary>
    public static int Odometer(int itemId, IEnumerable<HomeLog> logs, IEnumerable<HomeJob> jobs) =>
        Math.Max(logs.Where(l => l.ItemId == itemId).Select(l => l.Odometer).DefaultIfEmpty(0).Max(),
                 jobs.Where(j => j.ItemId == itemId).Select(j => j.LastDoneKm).DefaultIfEmpty(0).Max());

    /// <summary>
    /// Litres per 100 km over the fills with a reading, from one full tank to the next (what went in up to and with the
    /// next full tank, over the distance between them). Null until two full tanks are known.
    /// </summary>
    public static double? Consumption(IEnumerable<HomeLog> logs, bool lastOnly = false)
    {
        var fills = logs.Where(f => f.IsFuel && f.Odometer > 0 && f.Litres > 0).OrderBy(f => f.Odometer).ThenBy(f => f.Date).ToList();
        double litres = 0, km = 0, pending = 0;
        double lastLitres = 0, lastKm = 0;
        HomeLog? full = null;
        foreach (var f in fills)
        {
            if (full == null)
            {
                if (f.FullTank) full = f;
                continue;
            }
            pending += f.Litres;
            if (!f.FullTank) continue;
            double driven = f.Odometer - full.Odometer;
            if (driven > 0)
            {
                km += driven;
                litres += pending;
                lastKm = driven;
                lastLitres = pending;
            }
            pending = 0;
            full = f;
        }
        if (lastOnly) return lastKm > 0 ? lastLitres / lastKm * 100 : null;
        return km > 0 ? litres / km * 100 : null;
    }

    /// <summary>What it cost in a period (every line with an amount: fuel and the rest).</summary>
    public static decimal CostIn(IEnumerable<HomeLog> logs, DateTime from, DateTime to) =>
        logs.Where(l => l.Date >= from && l.Date < to).Sum(l => l.Amount ?? 0);
}
