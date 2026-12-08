#if DEBUG
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Meters" (<c>--debug-v200-only Meter</c>): the use between readings (a day's second reading is the one
/// kept; a new meter starts again, the old one's last figure kept), two rates, the cost and the monthly fee, months shared out
/// by days, the use over any days, this year against last, this month at the pace of late, a jump (against the usual, and a
/// year before — heating in winter isn't one), when it's time to read, numbers as they're typed; the tab — a reading added
/// (lower than the last: asked; a day to come: not taken), changed, deleted and back, a new meter the same day, a new meter
/// (the unit follows its kind; a price that isn't a number), its bill in Money beside it, deleted and back with its
/// readings, search, Ctrl+N, Esc; the reminder on its day, once; the look, light and dark, and the dialogs. Made-up meters.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly string[] MeterNames200 = ["The flat's electricity", "Garden water", "Cottage gas", "Cottage water", "District heat"];
    private const string MeterBill200 = "Power for the flat";

    private static async Task MeterClean200Async()
    {
        var store = Svc<DataStore>();
        foreach (var old in store.Run(db => db.UtilityMeters.AsEnumerable().Where(m => MeterNames200.Contains(m.Name)).ToList())) await store.DeleteForGoodAsync(old);
        foreach (var old in store.Run(db => db.Subscriptions.AsEnumerable().Where(s => s.Name == MeterBill200).ToList())) await store.DeleteForGoodAsync(old);
    }

    private static MeterReading MeterRead200(int daysAgo, double value, double? night = null, bool isNew = false) =>
        new() { Date = DateTime.Today.AddDays(-daysAgo), Value = value, NightValue = night, IsNewMeter = isNew };

    private static async Task<UtilityMeter> MeterAdd200Async(UtilityMeter m, params MeterReading[] readings)
    {
        var store = Svc<DataStore>();
        await store.AddAsync(m);
        foreach (var r in readings) r.MeterId = m.Id;
        if (readings.Length > 0)
            await store.RunAsync(db =>
            {
                db.MeterReadings.AddRange(readings);
                db.SaveChanges();
            });
        return m;
    }

    // ===== the maths =====

    private static Task MeterMath200Async(StringBuilder log)
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            static MeterReading At(int y, int mo, int d, double value, double? night = null, bool isNew = false, int minute = 0) =>
                new() { Date = new DateTime(y, mo, d), Value = value, NightValue = night, IsNewMeter = isNew, CreatedAt = new DateTime(y, mo, d, 8, minute, 0) };

            // between readings; the day's second one is the one kept
            var e = new UtilityMeter { Name = "The flat's electricity", PriceText = "0.25", FeeText = "5" };
            List<MeterReading> readings = [At(2026, 1, 1, 1000), At(2026, 1, 31, 1290), At(2026, 1, 31, 1300, minute: 5), At(2026, 3, 2, 1900)];
            var periods = MeterMath.Periods(e, readings);
            Check(log, periods.Count == 2 && periods[0] is { Days: 30, Use: 300.0, PerDay: 10.0, Cost: 75m } && periods[1] is { Days: 30, Use: 600.0, PerDay: 20.0, Cost: 150m },
                "between readings: 300 kWh in 30 days (10 a day, 75.00 at 0.25), then 600 (20 a day); a day's second reading is the one kept");

            // months, shared out by days, the fee in each
            var months = MeterMath.Months(e, periods);
            Check(log, months.Count == 3 && months[0] is { Month: 1, Use: 320.0, Cost: 85m, Days: 31 } && months[1] is { Month: 2, Use: 560.0, Cost: 145m, Days: 28 }
                       && months[2] is { Month: 3, Use: 20.0, Cost: 5.16m, Days: 1 },
                "months: January 320 (its 30 days and a day of the next reading's; 85.00 with the 5.00 a month), February 560, March 20 (a day of it read: "
                + "a day's share of the 5.00) — "
                + string.Join(", ", months.Select(m => $"{m.Month}: {m.Use} for {m.Cost}")));
            Check(log, MeterMath.UseBetween(periods, new DateTime(2026, 1, 1), new DateTime(2026, 3, 1)) == 880 && MeterMath.UseBetween(periods, new DateTime(2026, 1, 1), new DateTime(2026, 4, 1)) == null,
                "the use over any days: 880 to the 1st of March; to the 1st of April, too little read to say");

            // a new meter the day it was swapped
            List<MeterReading> swapped = [.. readings, At(2026, 3, 2, 5, isNew: true, minute: 10), At(2026, 3, 12, 105)];
            var afterSwap = MeterMath.Periods(e, swapped);
            Check(log, afterSwap.Count == 3 && afterSwap[1].Use == 600 && afterSwap[2] is { Use: 100.0, Days: 10 } && afterSwap[2].From == new DateTime(2026, 3, 2)
                       && MeterMath.Ordered(swapped).Count == 5,
                "a new meter the day it was swapped: the old one's last figure kept, nothing worked out across them, the new one goes on from its own");

            // two rates
            var two = new UtilityMeter { HasNight = true, PriceText = "0.30", NightPriceText = "0.10" };
            List<MeterReading> dayNight = [At(2026, 1, 1, 100, 50), At(2026, 1, 11, 200, 100)];
            var p2 = MeterMath.Periods(two, dayNight);
            Check(log, p2.Count == 1 && p2[0] is { DayUse: 100.0, NightUse: 50.0, Use: 150.0, PerDay: 15.0, Cost: 35m },
                "two rates: 100 by day at 0.30 and 50 by night at 0.10 — 35.00");
            two.NightPriceText = "";
            Check(log, MeterMath.Periods(two, dayNight)[0].Cost == 45m && MeterMath.Periods(new UtilityMeter(), dayNight)[0].Cost == null,
                "no night price: the night at the day one (45.00); no price at all: no cost");

            // this year against last, up to the same day
            var water = new UtilityMeter { Kind = MeterKind.Water, Unit = "m³" };
            var years = MeterMath.Periods(water, [At(2025, 1, 1, 0), At(2026, 1, 1, 182.5), At(2026, 3, 2, 218.5)]);
            var against = MeterMath.YearAgainstLast(years);
            Check(log, against is { } a && a.This == 36 && a.Last == 30, $"this year against last, to the 2nd of March: {against?.This} against {against?.Last} (+20%)");
            Check(log, MeterMath.YearAgainstLast(MeterMath.Periods(water, [At(2025, 1, 1, 0), At(2026, 1, 3, 183)])) == null, "two days into the year: nothing to say yet");

            // this month at the pace of late
            var march = MeterMath.ThisMonth(e, periods, new DateTime(2026, 3, 15));
            var february = MeterMath.ThisMonth(e, periods, new DateTime(2026, 2, 15));
            Check(log, march is { } mm && mm.Use == 620 && mm.Cost == 160m && !mm.Whole && february is { } fm && fm.Use == 560 && fm.Cost == 145m && fm.Whole,
                $"this month: March read for a day, the rest at 20 a day — ≈ {march?.Use} ({march?.Cost}); February read to its end — {february?.Use}");

            // a jump
            List<MeterReading> Every10(params double[] values) => [.. values.Select((v, i) => Moved(At(2026, 6, 1, v), i * 10))];
            static MeterReading Moved(MeterReading r, int days)
            {
                r.Date = r.Date.AddDays(days);
                r.CreatedAt = r.Date.AddHours(8);
                return r;
            }
            var jump = MeterMath.Jump(MeterMath.Periods(water, Every10(0, 10, 22, 30, 40, 51, 60, 70, 96)));
            Check(log, jump is { } j && Math.Abs(j.Times - 2.6) < 0.001 && Math.Abs(j.Usual - 1) < 0.001 && j.Period.From == new DateTime(2026, 8, 10),
                $"a jump: 2.6 a day against the usual 1 (the middle of the six before) — {jump?.Times:0.##} times");
            Check(log, MeterMath.Jump(MeterMath.Periods(water, Every10(0, 10, 22, 30, 40, 51, 60, 70, 84))) == null, "1.4 times the usual: not a jump");
            Check(log, MeterMath.Jump(MeterMath.Periods(water, [At(2025, 1, 1, 0), At(2025, 1, 11, 30), At(2025, 12, 22, 375), At(2026, 1, 1, 385), At(2026, 1, 11, 413)])) == null
                       && MeterMath.Jump(MeterMath.Periods(water, [At(2025, 1, 1, 0), At(2025, 1, 11, 10), At(2025, 12, 22, 355), At(2026, 1, 1, 365), At(2026, 1, 11, 393)])) is { Times: > 2.7 },
                "2.8 a day in January after 1 a day: not a jump when the same days a year before were 3 a day; a jump when they were 1");
            Check(log, MeterMath.Jump(MeterMath.Periods(water, Every10(0, 0, 0, 0, 0.5))) is { Usual: 0.0, Times: 0.0 }, "none usually, some now: a jump too");
            Check(log, MeterMath.Jump(MeterMath.Periods(water, Every10(0, 10, 40))) == null, "two periods: too few to know the usual");

            // time to read it
            var on31 = new UtilityMeter { RemindDay = 31 };
            var feb28 = new DateTime(2026, 2, 28);
            Check(log, MeterMath.IsDueToRead(on31, new DateTime(2026, 2, 20), feb28) && !MeterMath.IsDueToRead(on31, new DateTime(2026, 2, 24), feb28)
                       && !MeterMath.IsDueToRead(on31, new DateTime(2026, 2, 20), feb28.AddDays(-1)) && MeterMath.IsDueToRead(on31, null, feb28)
                       && !MeterMath.IsDueToRead(new UtilityMeter(), null, feb28),
                "the 31st in February is its last day; read up to five days before counts; no day of its own: never");

            // in words, and numbers as they're typed
            var today = DateTime.Today;
            Check(log, MeterMath.Amount(1234.5, "kWh") == "1,234.5 kWh" && MeterMath.Amount(12.3456, "m³") == "12.346 m³" && MeterMath.Amount(7, "") == "7" && MeterMath.Figure(45764.71, "kWh") == "45,764.71 kWh"
                       && MeterMath.PerDay(7.456, "kWh") == "7.46 kWh a day" && MeterMath.PerDay(14.26, "kWh") == "14.3 kWh a day",
                "1,234.5 kWh; 12.346 m³; 7.46 kWh a day; a reading as it was written (45,764.71 kWh)");
            Check(log, MeterMath.ReadAgo(null, today) == "not read yet" && MeterMath.ReadAgo(today, today) == "read today" && MeterMath.ReadAgo(today.AddDays(-1), today) == "read yesterday"
                       && MeterMath.ReadAgo(today.AddDays(-12), today) == "read 12 days ago" && MeterMath.ReadAgo(today.AddDays(-90), today) == "read on " + Format.Date(today.AddDays(-90)),
                "read today, yesterday, 12 days ago, on a date");
            static double? P(string s) => MeterReadingDialogViewModel.Parse(s);
            Check(log, P("12 345,6") == 12345.6 && P("12,345.6") == 12345.6 && P("1.234,5") == 1234.5 && P("1,5") == 1.5 && P("12345.6") == 12345.6 && P("abc") == null && P("-3") == null && P("") == null,
                "12 345,6 and 12,345.6 and 1.234,5 — a lone comma is a decimal one; not a number, or below zero: asked");
            Check(log, UtilityMeter.ParseMoney("0,2589") == 0.2589m && UtilityMeter.ParseMoney(" 1.85 ") == 1.85m && UtilityMeter.ParseMoney("") == null && UtilityMeter.ParseMoney("x") == null,
                "prices: 0,2589 and 1.85");
            Check(log, Subscription.FormatPrice(0.2589m, "EUR") == "0.2589 €" && Subscription.FormatPrice(1.85m, "EUR") == "1.85 €" && Subscription.FormatPrice(2m, "USD") == "$2.00"
                       && Subscription.FormatMoney(2m, "USD") == "$2",
                "a unit's price with its decimals (0.2589 €), money as before");
            Check(log, string.Join(" ", new[] { 1, 2, 3, 4, 11, 12, 13, 21, 22, 23, 28 }.Select(MetersViewModel.Ordinal)) == "1st 2nd 3rd 4th 11th 12th 13th 21st 22nd 23rd 28th",
                "read on the 1st, the 22nd, the 28th");
            Check(log, UtilityMeter.UnitOf(MeterKind.Water) == "m³" && UtilityMeter.UnitOf(MeterKind.Gas) == "m³" && UtilityMeter.UnitOf(MeterKind.Heat) == "kWh"
                       && new UtilityMeter { Kind = MeterKind.Gas }.DisplayName == "Gas",
                "the unit by kind; no name: its kind");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
        return Task.CompletedTask;
    }

    // ===== the tab =====

    private static async Task MeterTab200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var dialogs = Svc<DialogService>();
        var today = DateTime.Today;
        await MeterClean200Async();
        var flat = await MeterAdd200Async(new UtilityMeter { Name = "The flat's electricity", PriceText = "0.25", FeeText = "5", Color = "amber", SortOrder = 1 },
            MeterRead200(70, 1000), MeterRead200(40, 1300), MeterRead200(10, 1600));
        var garden = await MeterAdd200Async(new UtilityMeter { Name = "Garden water", Kind = MeterKind.Water, Unit = "m³", Color = "sky", SortOrder = 2 },
            MeterRead200(60, 100), MeterRead200(50, 101), MeterRead200(40, 102), MeterRead200(30, 103), MeterRead200(20, 104), MeterRead200(10, 108));
        string Said() => string.Join(" | ", toasts.Toasts.Select(t => t.Message));
        string Kwh(double v) => MeterMath.Figure(v, "kWh");
        try
        {
            var page = await PageAsync<MetersViewModel>(vm, "Meters", flat.Id);
            await Until(() => page.Selected?.Id == flat.Id && page.Rows.Count == 3, 100);
            Check(log, page.Rows.Count == 3 && page.Rows[0] is { UseText: "+300 kWh", PerDayText: "10 kWh a day · 30 days", IsJump: false } && page.Rows[0].CostText == Subscription.FormatMoney(75, "EUR")
                       && page.Rows[2].UseText == "the first reading",
                $"opened from its id, newest first: {page.Rows[0].ValueText}, {page.Rows[0].UseText}, {page.Rows[0].PerDayText}, {page.Rows[0].CostText}");
            Check(log, page.PerDayFigure == "10 kWh" && page.PerDayCaption == $"a day, from {Format.Date(today.AddDays(-40))} to {Format.Date(today.AddDays(-10))}"
                       && page.MonthFigure.StartsWith("≈ ", StringComparison.Ordinal) && page.MonthCaption.EndsWith("this month, at this pace", StringComparison.Ordinal)
                       && page.YearFigure == "—" && page.YearCaption == "a year of readings compares it" && !page.HasJump,
                $"lately {page.PerDayFigure} {page.PerDayCaption}; this month {page.MonthFigure} ({page.MonthCaption}); against last year {page.YearFigure}");
            var gardenRow = page.Meters.First(m => m.Id == garden.Id);
            Check(log, page.Caption == "2 meters" && page.Selected!.LastText == $"read 10 days ago · {Kwh(1600)}" && gardenRow.HasJump && !page.Selected.HasJump
                       && page.YearMonths.Count == 12 && page.ChartYear == today.AddDays(-10).Year,
                $"the side: {page.Caption} — {page.Selected?.LastText}; the garden's jump flagged");

            // ----- a reading -----
            toasts.Toasts.Clear();
            var adding = page.AddReadingCommand.ExecuteAsync(null);
            await Until(() => dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Any(d => !d.IsClosing), 30);
            var add = dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Last(d => !d.IsClosing);
            Check(log, add is { IsEdit: false, Heading: "Read The flat's electricity", Unit: "kWh", HasNight: false } && add.Date == today
                       && add.BeforeText == $"The one before: {Kwh(1600)} on {Format.Date(today.AddDays(-10))}",
                $"Add a reading: {add.Heading} — {add.BeforeText}");
            add.ValueText = "1500";
            add.SaveCommand.Execute(null);
            Check(log, add.Error?.StartsWith("Lower than the one before", StringComparison.Ordinal) == true && dialogs.Dialogs.Contains(add), $"lower than the last: asked — {add.Error}");
            add.ValueText = "1720";
            Check(log, add.Error == null && add.UseText == $"+120 kWh since {Format.Date(today.AddDays(-10))} · 12 kWh a day", $"as it's typed: {add.UseText}");
            add.Date = today.AddDays(1);
            add.SaveCommand.Execute(null);
            Check(log, add.Error == "That day hasn't come yet", "a day to come: not taken");
            add.Date = today;
            add.SaveCommand.Execute(null);
            await adding;
            Check(log, page.Rows.Count == 4 && page.Rows[0] is { UseText: "+120 kWh", PerDayText: "12 kWh a day · 10 days" } && page.PerDayFigure == "12 kWh"
                       && Said().Contains($"The flat's electricity: +120 kWh since {Format.Date(today.AddDays(-10))} · 12 kWh a day", StringComparison.Ordinal)
                       && store.Run(db => db.MeterReadings.Count(r => r.MeterId == flat.Id)) == 4,
                $"saved: {page.Rows[0].UseText}, {page.Rows[0].PerDayText} — said: {Said()}");

            // ----- changed -----
            var editing = page.EditReadingCommand.ExecuteAsync(page.Rows[0]);
            await Until(() => dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Any(d => !d.IsClosing && d.IsEdit), 30);
            var edit = dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Last(d => !d.IsClosing && d.IsEdit);
            Check(log, edit.Heading == "Reading" && MeterReadingDialogViewModel.Parse(edit.ValueText) == 1720, $"Change: {edit.ValueText}");
            edit.ValueText = "1700";
            edit.Note = "the photo was blurry";
            edit.SaveCommand.Execute(null);
            await editing;
            Check(log, page.Rows[0] is { UseText: "+100 kWh", HasNote: true, Note: "the photo was blurry" } && page.PerDayFigure == "10 kWh", "changed: +100 kWh, with its note");

            // ----- a new meter, the same day -----
            toasts.Toasts.Clear();
            adding = page.AddReadingCommand.ExecuteAsync(null);
            await Until(() => dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Any(d => !d.IsClosing && !d.IsEdit), 30);
            add = dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Last(d => !d.IsClosing && !d.IsEdit);
            add.ValueText = "3";
            add.SaveCommand.Execute(null);
            Check(log, add.Error?.Contains("a new meter?", StringComparison.Ordinal) == true, "3 after 1 600: asked if it's a new meter");
            add.IsNewMeter = true;
            Check(log, add.Error == null && add.UseText == "", "ticked: nothing worked out from the one before");
            add.SaveCommand.Execute(null);
            await adding;
            Check(log, page.Rows.Count == 5 && page.Rows[0] is { UseText: "a new meter", IsNewMeter: true, CostText: "" } && page.Rows[1].UseText == "+100 kWh" && page.PerDayFigure == "10 kWh"
                       && Said().Contains($"The flat's electricity: a new meter, from {Kwh(3)}", StringComparison.Ordinal),
                $"a new meter the same day: the old one's last figure kept — said: {Said()}");

            // ----- deleted, and back -----
            toasts.Toasts.Clear();
            await page.DeleteReadingCommand.ExecuteAsync(page.Rows[0]);
            Check(log, page.Rows.Count == 4 && !page.Rows[0].IsNewMeter && store.Run(db => db.MeterReadings.Count(r => r.MeterId == flat.Id)) == 4, $"a reading deleted — said: {Said()}");
            toasts.Toasts.LastOrDefault(t => t.Message.StartsWith("The reading of", StringComparison.Ordinal))?.ActCommand.Execute(null);
            await Until(() => page.Rows.Count == 5, 50);
            Check(log, page.Rows.Count == 5 && page.Rows[0].IsNewMeter, "Undo: back");

            // ----- a new meter -----
            toasts.Toasts.Clear();
            var making = page.New();
            await Until(() => dialogs.Dialogs.OfType<MeterDialogViewModel>().Any(d => !d.IsClosing), 30);
            var make = dialogs.Dialogs.OfType<MeterDialogViewModel>().Last(d => !d.IsClosing);
            Check(log, make is { IsNew: true, Heading: "A new meter", Kind: MeterKind.Electricity, Unit: "kWh", CanHaveNight: true, RemindDay: 1 } && make.Kinds.Count == 5,
                "A new meter: electricity, kWh, two rates possible");
            make.SetKindCommand.Execute(make.Kinds.First(k => k.Kind == MeterKind.Water));
            Check(log, make is { Kind: MeterKind.Water, Unit: "m³", CanHaveNight: false } && make.Kinds.Single(k => k.IsOn).Kind == MeterKind.Water, "water: m³, one rate");
            make.HasNight = true;
            Check(log, !make.ShowNight && make.PriceLabel == "Price of a m³", "two rates are for electricity only");
            make.HasNight = false;
            make.Name = "Cottage water";
            make.PriceText = "abc";
            make.SaveCommand.Execute(null);
            Check(log, make.Error == "A price is a number, such as 0.2589" && dialogs.Dialogs.Contains(make), "a price that isn't a number: asked");
            make.PriceText = "1,85";
            make.Remind = true;
            make.EarlierDayCommand.Execute(null);
            make.SetColorCommand.Execute("teal");
            make.SaveCommand.Execute(null);
            await making;
            var cottage = page.Selected;
            Check(log, cottage is { Name: "Cottage water", Kind: MeterKind.Water, Unit: "m³", PriceText: "1.85", RemindDay: 28, Color: "teal", HasNight: false } && cottage.Id > 0
                       && page.Meters.Contains(cottage) && page.Rows.Count == 0 && page.PerDayCaption == "no readings yet"
                       && page.Subtitle == $"Water · {Subscription.FormatPrice(1.85m, cottage.Currency)} a m³ · read on the 28th"
                       && Said().Contains("Cottage water — now its first reading", StringComparison.Ordinal),
                $"a new one, open: {page.Subtitle}");

            // ----- its bill in Money -----
            var bill = new Subscription { Name = MeterBill200, Kind = MoneyKind.Bill, Amount = 80, Currency = "EUR" };
            await store.AddAsync(bill);
            await store.AddAsync(new Payment { SubscriptionId = bill.Id, Date = today, Amount = 80, Currency = "EUR" });
            await store.AddAsync(new Payment { SubscriptionId = bill.Id, Date = today.AddMonths(-1), Amount = 76.5m, Currency = "EUR" });
            page.OpenCommand.Execute(page.Meters.First(m => m.Id == flat.Id));
            var changing = page.EditCommand.ExecuteAsync(null);
            await Until(() => dialogs.Dialogs.OfType<MeterDialogViewModel>().Any(d => !d.IsClosing && d.IsEdit), 30);
            var change = dialogs.Dialogs.OfType<MeterDialogViewModel>().Last(d => !d.IsClosing && d.IsEdit);
            Check(log, change is { Heading: "Meter", Kind: MeterKind.Electricity, PriceText: "0.25", FeeText: "5", Remind: false, HasBills: true } && change.Bill.Id == null
                       && change.Bills.Any(b => b.Name == MeterBill200),
                "Change: as it was; Money's bills to pick from");
            change.Bill = change.Bills.First(b => b.Name == MeterBill200);
            change.SaveCommand.Execute(null);
            await changing;
            await Until(() => page.HasBillRows, 50);
            Check(log, page.Selected?.SubscriptionId == bill.Id && page.HasBill && page.BillTitle == MeterBill200 && page.BillRows.Count >= 2
                       && page.BillRows[0].Paid == Subscription.FormatMoney(80, "EUR") && page.BillRows.Any(r => r.Paid == Subscription.FormatMoney(76.5m, "EUR"))
                       && page.BillRows[0].FromReadings.EndsWith(" so far", StringComparison.Ordinal) && !page.BillRows[1].FromReadings.EndsWith(" so far", StringComparison.Ordinal),
                "its bill: " + string.Join("; ", page.BillRows.Select(r => $"{r.Month} paid {r.Paid}, the readings {r.FromReadings}")));
            page.OpenBillCommand.Execute(null);
            await Until(() => vm.Shell!.CurrentPage is MoneyViewModel, 100);
            Check(log, vm.Shell!.CurrentPage is MoneyViewModel, "Open in Money: the bill");
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
            page = await PageAsync<MetersViewModel>(vm, "Meters", garden.Id);
            await Until(() => page.Selected?.Id == garden.Id, 100);

            // ----- the jump -----
            Check(log, page.HasJump && page.Rows[0].IsJump && page.JumpText.StartsWith("4 times the usual a day since ", StringComparison.Ordinal)
                       && page.JumpText.EndsWith("— a leak, a dripping tap or a running toilet?", StringComparison.Ordinal),
                $"the garden's jump: {page.JumpText}");

            // ----- deleted, and back with its readings -----
            toasts.Toasts.Clear();
            await page.DeleteCommand.ExecuteAsync(page.Selected);
            Check(log, !page.Meters.Any(m => m.Id == garden.Id) && store.Run(db => db.UtilityMeters.Count(m => m.Id == garden.Id) + db.MeterReadings.Count(r => r.MeterId == garden.Id)) == 0,
                $"a meter deleted, with its readings — said: {Said()}");
            toasts.Toasts.LastOrDefault(t => t.Message.StartsWith("Garden water deleted", StringComparison.Ordinal))?.ActCommand.Execute(null);
            await Until(() => page.Meters.Any(m => m.Id == garden.Id) && page.Selected?.Id == garden.Id, 50);
            Check(log, page.Selected?.Id == garden.Id && page.Rows.Count == 6 && page.HasJump && store.Run(db => db.MeterReadings.Count(r => r.MeterId == garden.Id)) == 6,
                "Undo: back, with its 6 readings");

            // ----- search, Ctrl+K, Ctrl+N, Esc -----
            var hits = SearchService.Filter(await Svc<SearchService>().BuildIndexAsync(), "garden water");
            Check(log, hits.Any(x => x is { Kind: "Meter", Title: "Garden water", Page: "Meters" } && x.Parameter is int gid && gid == garden.Id), "search finds a meter and opens it");
            page.OnNewShortcut();
            await Until(() => dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Any(d => !d.IsClosing), 30);
            Check(log, dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().LastOrDefault(d => !d.IsClosing)?.Heading == "Read Garden water", "Ctrl+N: a reading for the meter that's open");
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
            await Task.Delay(200);
            vm.Shell!.NavigateTo("Meters", "read");
            await Until(() => dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Any(d => !d.IsClosing), 60);
            Check(log, dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Any(d => !d.IsClosing), "Ctrl+K “Read a meter”: a reading to write down");
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
            await Task.Delay(200);
            Check(log, page.OnEscape() && page.Selected == null && page.ShowPickHint && !page.OnEscape(), "Esc: closed (a word to pick one); again: nothing to close");
            page.OpenCommand.Execute(page.Meters.FirstOrDefault());
        }
        finally
        {
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
        }
    }

    // ===== the reminder =====

    private static async Task MeterRemind200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var toasts = Svc<ToastService>();
        var dialogs = Svc<DialogService>();
        var (sound, quiet, keys) = (settings.ReminderSound, settings.QuietHours, settings.RemindedKeys);
        settings.ReminderSound = false;
        settings.QuietHours = false;
        settings.RemindedKeys = [];
        var seen = new List<ToastViewModel>();
        void Record(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null) seen.AddRange(e.NewItems.OfType<ToastViewModel>());
        }
        toasts.Toasts.CollectionChanged += Record;
        try
        {
            // (a time of its own: the reminder waits for eight in the morning)
            var today = DateTime.Today;
            var now = today.AddHours(9);
            await MeterClean200Async();
            int day = Math.Min(today.Day, 28);
            var due = await MeterAdd200Async(new UtilityMeter { Name = "Garden water", Kind = MeterKind.Water, Unit = "m³", RemindDay = day }, MeterRead200(50, 98), MeterRead200(20, 100));
            var never = await MeterAdd200Async(new UtilityMeter { Name = "The flat's electricity", RemindDay = day });
            await MeterAdd200Async(new UtilityMeter { Name = "Cottage gas", Kind = MeterKind.Gas, Unit = "m³", RemindDay = day }, MeterRead200(2, 500));
            await MeterAdd200Async(new UtilityMeter { Name = "District heat", Kind = MeterKind.Heat }, MeterRead200(40, 3000));
            var later = today.Day < 28
                ? await MeterAdd200Async(new UtilityMeter { Name = "Cottage water", Kind = MeterKind.Water, Unit = "m³", RemindDay = today.Day + 1 }, MeterRead200(40, 10))
                : null;

            var check = typeof(ReminderService).GetMethod("CheckMetersAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            await (Task)check.Invoke(Svc<ReminderService>(), [today.AddHours(7)])!;
            await Task.Delay(300);
            Check(log, seen.Count == 0, "at seven in the morning: not yet");
            await (Task)check.Invoke(Svc<ReminderService>(), [now])!;
            await Task.Delay(400);
            log.AppendLine("  reminders: " + string.Join(" | ", seen.Select(t => $"{t.Title}: {t.Message}")));
            ToastViewModel? Find(string name) => seen.LastOrDefault(t => (t.Title ?? "").EndsWith(name, StringComparison.Ordinal));
            Check(log, Find("Garden water")?.Message == "Time to read it · read 20 days ago", "its day has come, read 20 days ago: said");
            Check(log, Find("The flat's electricity")?.Message == "Time to read it · not read yet", "never read: said");
            Check(log, Find("Cottage gas") == null && Find("District heat") == null && (later == null || Find("Cottage water") == null),
                "read two days ago, no day of its own, its day not come yet: nothing");
            int count = seen.Count;
            await (Task)check.Invoke(Svc<ReminderService>(), [now])!;
            await Task.Delay(300);
            Check(log, seen.Count == count, "each said once (a month)");
            var bell = Svc<NotificationService>().Items.FirstOrDefault(e => e.Title?.EndsWith("Garden water", StringComparison.Ordinal) == true);
            Check(log, bell is { Page: "Meters" } && bell.Parameter is string p && p == "read:" + due.Id, "kept in the bell: Open goes to the meter, to read it");

            // Open: the meter, with its reading to write down
            vm.Shell!.NavigateTo("Meters", "read:" + due.Id);
            await Until(() => dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Any(d => !d.IsClosing), 60);
            var read = dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().LastOrDefault(d => !d.IsClosing);
            var page = vm.Shell.GetPage<MetersViewModel>("Meters");
            Check(log, read?.Heading == "Read Garden water" && page?.Selected?.Id == due.Id && page.Selected.IsDueToRead, "Open: the meter, and its reading to write down");
            if (read != null)
            {
                read.ValueText = "104.5";
                read.SaveCommand.Execute(null);
            }
            await Until(() => page?.Selected is { IsDueToRead: false }, 50);
            Check(log, page?.Selected is { IsDueToRead: false } s && s.LastText == $"read today · {MeterMath.Figure(104.5, "m³")}", $"read: {page?.Selected?.LastText}");
            vm.Shell.NavigateTo("Meters", "read:" + due.Id);
            await Task.Delay(900);
            Check(log, !dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Any(d => !d.IsClosing) && page?.Selected?.Id == due.Id, "the bell, read since: Open just opens the meter");
            _ = never;
        }
        finally
        {
            toasts.Toasts.CollectionChanged -= Record;
            (settings.ReminderSound, settings.QuietHours, settings.RemindedKeys) = (sound, quiet, keys);
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
        }
    }

    // ===== the look =====

    private static async Task MeterLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        var dialogs = Svc<DialogService>();
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        try
        {
            await SplitReset200(vm);
            await MeterClean200Async();
            Svc<ToastService>().Toasts.Clear();
            // two years of made-up readings, the same every run: about the 1st of each month
            var rnd = new Random(32);
            var first = new DateTime(today.Year, today.Month, 1).AddMonths(-24);
            static double Winter(DateTime d) => Math.Cos((d.Month - 0.5) / 12.0 * 2 * Math.PI); // 1 in January, -1 in July
            // (the use after the i-th reading, to the next)
            List<MeterReading> Monthly(double start, Func<int, DateTime, double> use, Func<DateTime, double>? night = null, double nightStart = 0)
            {
                var list = new List<MeterReading>();
                double v = start, n = nightStart;
                for (int i = 0; i <= 24; i++)
                {
                    var date = first.AddMonths(i).AddDays(i == 24 ? 0 : rnd.Next(0, 3));
                    if (date > today) break;
                    list.Add(new MeterReading { Date = date, Value = Math.Round(v, 2), NightValue = night != null ? Math.Round(n, 1) : null });
                    v += use(i, date);
                    if (night != null) n += night(date);
                }
                return list;
            }
            double ThisYear(DateTime d) => d.Year == today.Year ? 0.92 : 1; // a little less this year
            var flatReadings = Monthly(41250, (_, d) => (195 + 70 * Winter(d) + rnd.Next(-15, 16)) * ThisYear(d), d => (96 + 30 * Winter(d) + rnd.Next(-8, 9)) * ThisYear(d), 18320);
            var flat = await MeterAdd200Async(new UtilityMeter
            {
                Name = "The flat's electricity", HasNight = true, PriceText = "0.2589", NightPriceText = "0.1512", FeeText = "4.5", RemindDay = 1, Number = "EL-40417",
                Color = "amber", SortOrder = 1, Notes = "In the hall cupboard, the left one"
            }, [.. flatReadings]);
            // a leak last month
            var gardenReadings = Monthly(812.4, (i, d) => i == 23 ? 9.4 : 3.1 + rnd.NextDouble() * 0.8 + (d.Month is >= 5 and <= 8 ? 1.6 : 0));
            var garden = await MeterAdd200Async(new UtilityMeter { Name = "Garden water", Kind = MeterKind.Water, Unit = "m³", PriceText = "2.43", FeeText = "3", RemindDay = 1, Color = "sky", SortOrder = 2 },
                [.. gardenReadings]);
            await MeterAdd200Async(new UtilityMeter { Name = "Cottage gas", Kind = MeterKind.Gas, Unit = "m³", PriceText = "1.12", Color = "orange", SortOrder = 3 },
                [.. Monthly(3120, (_, d) => Math.Max(4, 60 + 55 * Winter(d) + rnd.Next(-6, 7)))]);

            // the bill: paid each month, about what the readings come to
            var bill = new Subscription { Name = MeterBill200, Kind = MoneyKind.Bill, Amount = 60, Currency = "EUR", Color = "amber" };
            await store.AddAsync(bill);
            flat.SubscriptionId = bill.Id;
            await store.UpdateAsync(flat);
            foreach (var month in MeterMath.Months(flat, MeterMath.Periods(flat, flatReadings)).Where(m => m.Start >= first.AddMonths(12) && m.Start.AddDays(24) <= today && m.Cost != null))
                await store.AddAsync(new Payment { SubscriptionId = bill.Id, Date = month.Start.AddDays(24), Amount = Math.Round(month.Cost!.Value * (decimal)(0.97 + rnd.NextDouble() * 0.06), 2), Currency = "EUR" });

            var page = await PageAsync<MetersViewModel>(vm, "Meters", flat.Id);
            await Until(() => page.Selected?.Id == flat.Id && page.Rows.Count > 20 && page.HasBillRows, 100);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "meters.png"));
            Check(log, page.Meters.Count == 3 && page.YearFigure.StartsWith("−", StringComparison.Ordinal) && page.YearMonths.Count(m => m.This != null) >= 10 && page.BillRows.Count >= 10,
                $"the look: {page.Caption}; against last year {page.YearFigure} ({page.YearCaption}); {page.ChartCaption}");

            page.OpenCommand.Execute(page.Meters.First(m => m.Id == garden.Id));
            await Until(() => page.Selected?.Id == garden.Id, 50);
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "meters-dark.png"));
            Check(log, page.HasJump, $"the garden in the dark: {page.JumpText}");
            settings.Theme = theme;

            page.OpenCommand.Execute(page.Meters.First(m => m.Id == flat.Id));
            var reading = page.AddReadingCommand.ExecuteAsync(null);
            await Until(() => dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Any(d => !d.IsClosing), 30);
            var r = dialogs.Dialogs.OfType<MeterReadingDialogViewModel>().Last(d => !d.IsClosing);
            var last = flatReadings[^1];
            r.ValueText = (last.Value + 51.3).ToString("0.#", CultureInfo.CurrentCulture);
            r.NightValueText = (last.NightValue!.Value + 24.8).ToString("0.#", CultureInfo.CurrentCulture);
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "meter-reading.png"));
            r.Cancel();
            await reading;

            var making = page.New();
            await Until(() => dialogs.Dialogs.OfType<MeterDialogViewModel>().Any(d => !d.IsClosing), 30);
            var make = dialogs.Dialogs.OfType<MeterDialogViewModel>().Last(d => !d.IsClosing);
            make.Name = "The workshop";
            make.HasNight = true;
            make.PriceText = "0.2589";
            make.NightPriceText = "0.1512";
            make.FeeText = "4.50";
            make.Remind = true;
            make.SetColorCommand.Execute("green");
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "meter-dialog.png"));
            make.Cancel();
            await making;
            Check(log, page.Meters.Count == 3, "the dialogs, cancelled: nothing added");
        }
        finally
        {
            settings.Theme = theme;
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
        }
    }
}
#endif
