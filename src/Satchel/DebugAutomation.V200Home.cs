#if DEBUG
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 Home &amp; car, parts of <c>--debug-v200-test</c> (<c>--debug-v200-only Home</c>): the sums (the next date after a job
/// is done, due by date and distance, fuel use), saving and reading (encrypted on the drive, done and undo, a deleted job
/// back, receipts in the File vault, deleting with everything of it), private things and the private tab, the reminders,
/// the calendar (and moving there), search, then the tab itself through its windows — and the pictures, light, dark and
/// narrow. Made-up names only; nothing goes online.
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>Home &amp; car empty again (each part starts from nothing).</summary>
    private static async Task WipeHome200()
    {
        await Svc<DataStore>().RunAsync(db =>
        {
            db.HomeLogs.IgnoreQueryFilters().ExecuteDelete();
            db.HomeJobs.IgnoreQueryFilters().ExecuteDelete();
            db.HomeItems.IgnoreQueryFilters().ExecuteDelete();
        });
        Svc<HomeService>().RaiseChanged();
        await Task.Delay(200);
    }

    /// <summary>
    /// A small picture of a made-up receipt, as a PNG file — as wide as its text, so two receipts are never the same file (while
    /// Windows is locked, pictures drawn in code come out blank: the size still tells them apart).
    /// </summary>
    private static string ReceiptPng200(string dir, string name, string text)
    {
        int width = Math.Max(260, 24 + text.Length * 8);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new Rect(0, 0, width, 120));
            dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, new Typeface("Segoe UI"), 13,
                System.Windows.Media.Brushes.Black, 1.0), new System.Windows.Point(12, 12));
        }
        var bitmap = new RenderTargetBitmap(width, 120, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var path = Path.Combine(dir, name);
        using (var fs = File.Create(path)) encoder.Save(fs);
        return path;
    }

    private static string HomeCurrency200()
    {
        var c = Svc<SettingsService>().Current.Currency;
        return string.IsNullOrWhiteSpace(c) ? "EUR" : c;
    }

    // ===== the sums =====

    private static void HomeSums200(StringBuilder log)
    {
        static HomeJob Job(int months = 0, int km = 0, bool keeps = false, DateTime? due = null, int remind = 14, int dueKm = 0) =>
            new() { EveryMonths = months, EveryKm = km, KeepsDate = keeps, DueOn = due, RemindDays = remind, DueKm = dueKm };

        // ----- the next date and distance -----
        var d = new DateTime(2026, 3, 10);
        var (n1, k1) = HomeMath.NextAfter(Job(12), d, 0);
        Check(log, n1 == new DateTime(2027, 3, 10) && k1 == 0, $"every year, done on 10 Mar 2026: next on 10 Mar 2027 ({n1:yyyy-MM-dd})");
        var insurance = Job(12, keeps: true, due: new DateTime(2026, 5, 1));
        Check(log, HomeMath.NextAfter(insurance, new DateTime(2026, 4, 20), 0).DueOn == new DateTime(2027, 5, 1), "a renewal done early keeps its day: 1 May 2027");
        Check(log, HomeMath.NextAfter(insurance, new DateTime(2026, 5, 20), 0).DueOn == new DateTime(2027, 5, 1), "… done late, too");
        Check(log, HomeMath.NextAfter(insurance, new DateTime(2027, 6, 1), 0).DueOn == new DateTime(2028, 5, 1), "more than a year late: the first 1 May after it");
        var (n2, k2) = HomeMath.NextAfter(Job(12, 15000, due: d, dueKm: 100000), new DateTime(2026, 2, 1), 98500);
        Check(log, n2 == new DateTime(2027, 2, 1) && k2 == 113500, $"a service every year or 15,000 km, done at 98,500 km: 1 Feb 2027 or 113,500 km ({n2:yyyy-MM-dd}, {k2})");
        var (n3, k3) = HomeMath.NextAfter(Job(0, 10000), d, 50000);
        Check(log, n3 == null && k3 == 60000, "by distance only: at 60,000 km, no date");
        Check(log, HomeMath.NextAfter(Job(6, 15000), d, 0).DueKm == 0, "no reading given: no next distance");
        Check(log, HomeMath.NextAfter(Job(0, due: d.AddDays(10)), d, 0).DueOn == d.AddDays(10), "a one-off done early keeps its date");
        var (n4, k4) = HomeMath.NextAfter(Job(0, due: d.AddDays(-2)), d, 0);
        Check(log, n4 == null && k4 == 0, "a one-off done: no next date");

        // ----- due -----
        var today = new DateTime(2026, 6, 15);
        Check(log, HomeMath.DueBy(Job(due: today.AddDays(-1)), today, 0) == HomeDue.Late, "yesterday: late");
        Check(log, HomeMath.DueBy(Job(due: today), today, 0) == HomeDue.Today, "today: today");
        Check(log, HomeMath.DueBy(Job(due: today.AddDays(13)), today, 0) == HomeDue.Soon, "in 13 days with two weeks' reminder: soon");
        Check(log, HomeMath.DueBy(Job(due: today.AddDays(20)), today, 0) == HomeDue.Later, "in 20 days: later");
        Check(log, HomeMath.DueBy(Job(due: today.AddDays(6), remind: 3), today, 0) == HomeDue.Soon, "a reminder of 3 days: still soon within a week");
        Check(log, HomeMath.DueBy(Job(due: today.AddDays(9), remind: 3), today, 0) == HomeDue.Later, "… later past it");
        Check(log, HomeMath.DueBy(Job(), today, 0) == HomeDue.None, "no date, no distance: nothing");
        var byKm = Job(12, 15000, due: today.AddDays(200), dueKm: 120000);
        Check(log, HomeMath.DueBy(byKm, today, 119600) == HomeDue.Soon, "400 km to go (soon within 1,500): soon, though the date is far");
        Check(log, HomeMath.DueBy(byKm, today, 118000) == HomeDue.Later, "2,000 km to go: later");
        Check(log, HomeMath.DueBy(byKm, today, 120300) == HomeDue.Late, "past the distance: late");
        Check(log, HomeMath.DueBy(byKm, today, 0) == HomeDue.Later, "no reading yet: by the date alone");
        Check(log, HomeMath.KmSoon(Job(km: 60000)) == 6000 && HomeMath.KmSoon(Job(km: 2000)) == 500, "soon by distance: a tenth of it, at least 500 km");

        Same200(log, HomeMath.DueText(Job(due: today), today, 0), "today", "due today");
        Same200(log, HomeMath.DueText(Job(due: today.AddDays(1)), today, 0), "tomorrow", "due tomorrow");
        Same200(log, HomeMath.DueText(Job(due: today.AddDays(-1)), today, 0), "a day late", "due yesterday");
        Same200(log, HomeMath.DueText(Job(due: today.AddDays(-3)), today, 0), "3 days late · " + Format.FriendlyDay(today.AddDays(-3)), "three days late");
        Same200(log, HomeMath.DueText(Job(due: today.AddDays(12)), today, 0), "in 12 days · " + Format.FriendlyDay(today.AddDays(12)), "in 12 days");
        Same200(log, HomeMath.DueText(Job(due: today.AddDays(60)), today, 0), "in 60 days · " + Format.FriendlyDay(today.AddDays(60)), "two months ahead: still in days");
        Same200(log, HomeMath.DueText(Job(due: today.AddDays(150)), today, 0), "in 5 months · " + Format.FriendlyDay(today.AddDays(150)), "further: in months");
        Same200(log, HomeMath.DueText(Job(due: today.AddDays(365)), today, 0), "in a year · " + Format.FriendlyDay(today.AddDays(365)), "a year ahead");
        Same200(log, HomeMath.DueText(Job(due: today.AddDays(-100)), today, 0), "3 months late · " + Format.FriendlyDay(today.AddDays(-100)), "long late: in months");
        Same200(log, HomeMath.DueText(Job(dueKm: 120000), today, 119600), $"at {HomeMath.Km(120000)} · {HomeMath.Km(400)} to go", "by distance");
        Same200(log, HomeMath.DueText(Job(dueKm: 120000), today, 120450), $"{HomeMath.Km(450)} late", "past the distance");
        Same200(log, HomeMath.DueText(Job(dueKm: 120000), today, 0), $"at {HomeMath.Km(120000)}", "a distance, no reading yet");
        Same200(log, HomeMath.DueText(Job(due: today.AddDays(1), dueKm: 120000), today, 119600), $"tomorrow · at {HomeMath.Km(120000)} · {HomeMath.Km(400)} to go", "a date and a distance");
        Same200(log, HomeMath.DueText(Job(), today, 0), "No date yet", "nothing to go by");

        Same200(log, HomeMath.EveryText(Job(12, 15000)), "Every year or every " + HomeMath.Km(15000), "how often: a year or a distance");
        Same200(log, HomeMath.EveryText(Job(6)), "Every 6 months", "how often: 6 months");
        Same200(log, HomeMath.EveryText(Job(1)), "Every month", "how often: a month");
        Same200(log, HomeMath.EveryText(Job(24)), "Every 2 years", "how often: 2 years");
        Same200(log, HomeMath.EveryText(Job(0, 10000)), "Every " + HomeMath.Km(10000), "how often: a distance");
        Same200(log, HomeMath.EveryText(Job()), "Once", "how often: once");

        // ----- fuel use, from one full tank to the next -----
        HomeLog Fill(int km, double litres, bool full) => new() { Kind = HomeLogKind.Fuel, ItemId = 7, Odometer = km, Litres = litres, FullTank = full, Date = today };
        var fills = new List<HomeLog> { Fill(9800, 20, false), Fill(10000, 40, true), Fill(10300, 10, false), Fill(10600, 30, true) };
        Check(log, HomeMath.Consumption(fills) is { } c1 && Math.Abs(c1 - 40.0 / 600 * 100) < 0.001,
            $"full at 10,000, 10 l more at 10,300, full at 10,600 with 30 l: 40 l over 600 km = 6.67 l/100 km ({HomeMath.Consumption(fills):0.###}); what came before the first full tank doesn't count");
        fills.Add(Fill(11100, 35, true));
        Check(log, HomeMath.Consumption(fills) is { } c2 && Math.Abs(c2 - 75.0 / 1100 * 100) < 0.001 && HomeMath.Consumption(fills, lastOnly: true) is { } c3 && Math.Abs(c3 - 7.0) < 0.001,
            "another full tank: 75 l over 1,100 km on average; 7.0 since the last one");
        Check(log, HomeMath.Consumption([Fill(10000, 40, true)]) == null, "one full tank: not known yet");
        Check(log, HomeMath.Consumption([Fill(10000, 40, true), new HomeLog { Kind = HomeLogKind.Fuel, Litres = 30, FullTank = true }]) == null, "a fill without a reading doesn't count");
        Check(log, HomeMath.Odometer(7, fills, [new HomeJob { ItemId = 7, LastDoneKm = 11400 }, new HomeJob { ItemId = 8, LastDoneKm = 99999 }]) == 11400,
            "the reading: the highest known, from the log and its jobs done");
        var costs = new[] { new HomeLog { Date = new DateTime(2026, 1, 5), Amount = 10m }, new HomeLog { Date = new DateTime(2026, 12, 31), Amount = 5.5m }, new HomeLog { Date = new DateTime(2027, 1, 1), Amount = 100m } };
        Check(log, HomeMath.CostIn(costs, new DateTime(2026, 1, 1), new DateTime(2027, 1, 1)) == 15.5m, "what a year cost");

        // ----- each kind's rhythm, numbers typed -----
        Check(log, HomeMath.Defaults(HomeJobKind.Insurance, true) == (12, 0, true, 30), "insurance: every year, keeps its date, a month's reminder");
        Check(log, HomeMath.Defaults(HomeJobKind.Service, true) == (12, 15000, false, 14) && HomeMath.Defaults(HomeJobKind.Service, false).Km == 0, "a service: a year or 15,000 km for a vehicle; no distance for a thing");
        Check(log, HomeMath.Defaults(HomeJobKind.Filter, false).Months == 6 && HomeMath.Defaults(HomeJobKind.Clean, false).Months == 3, "a filter every 6 months, cleaning every 3");
        Check(log, HomeNumbers.Read("15 000") == 15000 && HomeNumbers.Read("15.000 km") == 15000 && HomeNumbers.Read("15,000") == 15000 && HomeNumbers.Read("") == 0 && HomeNumbers.Read("twelve") == 0,
            "kilometres typed any way: 15 000, 15.000 km, 15,000");
        var done = new HomeDoneDialogViewModel(Job(12, 15000), "Harbour runabout", true, 118900, "EUR") { KmText = "119 000", DoneOn = d };
        Same200(log, done.NextText, $"Next: {Format.Date(d.AddMonths(12))} or at {HomeMath.Km(134000)}", "the Done window shows where it goes next");
        var once = new HomeDoneDialogViewModel(Job(), "Home", false, 0, "EUR");
        Same200(log, once.NextText, "It has no next date: it was a one-off.", "… or that it was a one-off");
    }

    // ===== saving and reading =====

    private static async Task HomeStore200Async(string dir, StringBuilder log)
    {
        await WipeHome200();
        var home = Svc<HomeService>();
        var store = Svc<DataStore>();
        var today = DateTime.Today;

        var washer = new HomeItem
        {
            Kind = HomeItemKind.Thing, Name = "Brightwash 7 washing machine", Place = "Bathroom", Brand = "Lumen", Model = "WX-7", Serial = "LMN-55-0192",
            BoughtOn = today.AddDays(-400), BoughtAt = "Harbour Electrics", Price = 499.90m, WarrantyUntil = today.AddDays(330)
        };
        await home.SaveAsync(washer);
        Check(log, washer.Id > 0 && washer.SortOrder > 0, "a thing saved: an id, and its place in the order");
        var data = await home.LoadAsync();
        var back = data.Item(washer.Id);
        Check(log, back is { Name: "Brightwash 7 washing machine", Serial: "LMN-55-0192", Place: "Bathroom", BoughtAt: "Harbour Electrics" } && back.Price == 499.90m && back.WarrantyUntil == washer.WarrantyUntil,
            "read back the same: the serial number, the price, the warranty");
        string Raw(string column) => store.Run(db => (column switch
        {
            "Serial" => db.Database.SqlQueryRaw<string>("SELECT Serial AS Value FROM HomeItems WHERE Id = {0}", washer.Id),
            "Name" => db.Database.SqlQueryRaw<string>("SELECT Name AS Value FROM HomeItems WHERE Id = {0}", washer.Id),
            _ => db.Database.SqlQueryRaw<string>("SELECT PriceText AS Value FROM HomeItems WHERE Id = {0}", washer.Id),
        }).ToList().FirstOrDefault()) ?? "";
        Check(log, Raw("Serial") is { Length: > 0 } s && !s.Contains("LMN-55") && Raw("Name") is { Length: > 0 } n && !n.Contains("Brightwash") && !Raw("PriceText").Contains("499"),
            "the name, the serial number and the price are encrypted on the drive");

        // ----- a vehicle, a job, the log -----
        var car = new HomeItem { Kind = HomeItemKind.Vehicle, Name = "Harbour runabout", Plate = "CA 4821 MX", Year = 2019, Brand = "Nordvik", Model = "Estate" };
        await home.SaveAsync(car);
        var service = new HomeJob { ItemId = car.Id, Kind = HomeJobKind.Service, EveryMonths = 12, EveryKm = 15000, DueOn = today.AddDays(40), DueKm = 120000 };
        await home.SaveAsync(service);
        await home.SaveAsync(new HomeLog { ItemId = car.Id, Kind = HomeLogKind.Fuel, Litres = 45, Odometer = 118900, Amount = 72.40m, Date = today.AddDays(-3) });
        data = await home.LoadAsync();
        Check(log, data.OdometerOf(car.Id) == 118900 && data.OdometerOf(washer.Id) == 0, "a vehicle's reading comes from its log; a thing has none");
        Same200(log, data.WhatFor(service), "Harbour runabout", "what a job is for");
        Same200(log, data.WhatFor(new HomeJob()), "Home", "… or the home");
        Same200(log, car.Subtitle, "CA 4821 MX · Nordvik Estate · 2019", "a vehicle's line under its name");
        Same200(log, washer.Subtitle, "Lumen WX-7 · Bathroom", "a thing's");

        // ----- done, and undone -----
        var done = await home.MarkDoneAsync(service, today.AddDays(-1), 119200, 189.00m, "  Oil and filters  ");
        var after = (await home.LoadAsync()).Jobs.First(j => j.Id == service.Id);
        Check(log, after.LastDoneOn == today.AddDays(-1) && after.LastDoneKm == 119200 && after.DueOn == today.AddDays(-1).AddMonths(12) && after.DueKm == 134200,
            "done yesterday at 119,200 km: next a year on, or at 134,200 km");
        Check(log, done.Log is { Id: > 0, Kind: HomeLogKind.Service, Odometer: 119200, Note: "Oil and filters" } && done.Log.Amount == 189m && done.Log.JobId == service.Id && done.Log.Date == today.AddDays(-1),
            "a line in the log: a service, its cost, the reading and the note");
        await done.Undo();
        data = await home.LoadAsync();
        var undone = data.Jobs.First(j => j.Id == service.Id);
        Check(log, undone.DueOn == today.AddDays(40) && undone.DueKm == 120000 && undone.LastDoneOn == null && undone.LastDoneKm == 0 && data.Logs.All(l => l.JobId != service.Id),
            "Undo: the dates as they were, the line gone");
        var quiet = await home.MarkDoneAsync(service, today, 0, null, " ");
        Check(log, quiet.Log == null, "done without a cost, a reading or a note: nothing in the log");
        await quiet.Undo();

        // ----- a job deleted and back: its done lines point to it again -----
        var withLine = await home.MarkDoneAsync(service, today, 119300, 50m, "Wipers");
        int oldId = service.Id;
        await home.DeleteAsync(service);
        Check(log, !store.Run(db => db.HomeJobs.Any(j => j.Id == oldId)), "a job deleted");
        await home.RestoreAsync(service);
        int lineJob = store.Run(db => db.HomeLogs.IgnoreQueryFilters().Where(l => l.Id == withLine.Log!.Id).Select(l => l.JobId).FirstOrDefault());
        Check(log, service.Id > 0 && service.Id != oldId && lineJob == service.Id, "… and back (Undo): the line of its log points to it again, for the calendar's “done”");

        // ----- a receipt, in the File vault -----
        var png = ReceiptPng200(dir, "receipt-brightwash.png", "Harbour Electrics · Brightwash 7 · 499.90");
        var (file, problem) = await home.AddReceiptAsync(png);
        Check(log, file is { Id: > 0 } && problem == null && string.Equals(file.Folder, HomeService.ReceiptsFolder, StringComparison.Ordinal),
            $"a receipt goes into the File vault, in Receipts{(problem != null ? " — " + problem : "")}");
        var (again, _) = await home.AddReceiptAsync(png);
        Check(log, file != null && again?.Id == file.Id, "the same file again: the one already there");
        if (file != null)
        {
            var receipts = await home.ReceiptsAsync([file.Id, 0, file.Id]);
            Check(log, receipts.Count == 1 && receipts.ContainsKey(file.Id), "the receipts of a list of things");
            var files = await home.VaultFilesAsync();
            Check(log, files.Count > 0 && files[0].Folder == HomeService.ReceiptsFolder, $"to pick from: Receipts first ({files.Count} files in the File vault)");
        }

        // ----- a vehicle deleted: its jobs and log go with it, a private job too -----
        await home.SaveAsync(new HomeJob { ItemId = car.Id, Kind = HomeJobKind.Insurance, DueOn = today.AddDays(90), IsPrivate = true });
        await home.DeleteAsync(car);
        int left = store.Run(db => db.HomeJobs.IgnoreQueryFilters().Count(j => j.ItemId == car.Id) + db.HomeLogs.IgnoreQueryFilters().Count(l => l.ItemId == car.Id));
        Check(log, left == 0 && !store.Run(db => db.HomeItems.IgnoreQueryFilters().Any(i => i.Id == car.Id)), "deleting a vehicle takes its jobs and its log along (a private job too)");
        Check(log, store.Run(db => db.HomeItems.Any(i => i.Id == washer.Id)), "the other things stay");
    }

    // ===== private =====

    private static async Task HomePrivacy200Async(StringBuilder log)
    {
        await WipeHome200();
        var settings = Svc<SettingsService>().Current;
        var home = Svc<HomeService>();
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        bool showBefore = settings.ShowPrivate;
        var tabsBefore = settings.PrivateTabs;
        try
        {
            settings.ShowPrivate = true;
            await Task.Delay(300);
            var shed = new HomeItem { Kind = HomeItemKind.Thing, Name = "Garden shed lock" };
            var scooter = new HomeItem { Kind = HomeItemKind.Vehicle, Name = "Moonlight scooter", IsPrivate = true };
            await home.SaveAsync(shed);
            await home.SaveAsync(scooter);
            await home.SaveAsync(new HomeJob { ItemId = shed.Id, Kind = HomeJobKind.Check, Title = "Oil the shed lock", DueOn = today.AddDays(3) });
            await home.SaveAsync(new HomeJob { ItemId = scooter.Id, Kind = HomeJobKind.Insurance, DueOn = today.AddDays(3) });
            await home.SaveAsync(new HomeLog { ItemId = scooter.Id, Kind = HomeLogKind.Fuel, Litres = 6, Amount = 11m });
            await home.SaveAsync(new HomeJob { ItemId = 0, Kind = HomeJobKind.Clean, Title = "Clean the gutters", DueOn = today.AddDays(2) });
            var all = await home.LoadAsync();
            Check(log, all.Items.Count == 2 && all.Jobs.Count == 3 && all.Logs.Count == 1, "private items shown: everything");

            settings.ShowPrivate = false;
            await Task.Delay(300);
            var some = await home.LoadAsync();
            Check(log, some.Items.Count == 1 && some.Jobs.Count == 2 && some.Logs.Count == 0,
                $"hidden: the private scooter, its insurance and its fuel are out; the shed's job and the home's stay ({some.Items.Count}, {some.Jobs.Count}, {some.Logs.Count})");
            var layers = new HashSet<string> { "home" };
            var cal = store.Run(db => CalendarFeed.Collect(db, today.AddDays(-5), today.AddDays(30), layers, "EUR"));
            Check(log, cal.Count == 2 && cal.All(c => !c.Title.Contains("scooter", StringComparison.OrdinalIgnoreCase)), "the calendar leaves the scooter's insurance out");
            var index = await Svc<SearchService>().BuildIndexAsync();
            Check(log, !index.Any(r => r.Title.Contains("Moonlight", StringComparison.Ordinal)) && index.Any(r => r.Title == "Garden shed lock"), "search too");

            settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(tabsBefore).Append("HomeCar"));
            await Task.Delay(500);
            var none = await home.LoadAsync();
            Check(log, none.Items.Count == 0 && none.Jobs.Count == 0 && none.Logs.Count == 0 && (PrivacyState.HiddenTabs & TabBits.Home) != 0,
                "Home & car as a private tab: none of it while private items are hidden");
            Check(log, store.Run(db => CalendarFeed.Collect(db, today.AddDays(-5), today.AddDays(30), layers, "EUR")).Count == 0, "… not on the calendar");
            index = await Svc<SearchService>().BuildIndexAsync();
            Check(log, !index.Any(r => r.Page == "HomeCar" && r.Kind is "Thing" or "Vehicle" or "Job"), "… nor in search");
            settings.ShowPrivate = true;
            await Task.Delay(300);
            Check(log, (await home.LoadAsync()).Items.Count == 2, "shown again: all of it");
        }
        finally
        {
            settings.PrivateTabs = tabsBefore;
            settings.ShowPrivate = showBefore;
            await Task.Delay(500);
        }
    }

    // ===== the reminders =====

    private static async Task HomeReminders200Async(StringBuilder log)
    {
        await WipeHome200();
        var settings = Svc<SettingsService>().Current;
        var home = Svc<HomeService>();
        var toasts = Svc<ToastService>();
        var today = DateTime.Today;
        bool sound = settings.ReminderSound, quiet = settings.QuietHours, show = settings.ShowPrivate;
        int expiry = settings.ExpiryRemindDays;
        settings.ReminderSound = false;
        settings.QuietHours = false;
        settings.ShowPrivate = false;
        settings.ExpiryRemindDays = 30;
        settings.RemindedKeys = [];
        var seen = new List<ToastViewModel>();
        void Record(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null) seen.AddRange(e.NewItems.OfType<ToastViewModel>());
        }
        toasts.Toasts.CollectionChanged += Record;
        try
        {
            var car = new HomeItem { Kind = HomeItemKind.Vehicle, Name = "Driftwood hatchback" };
            var kettle = new HomeItem { Kind = HomeItemKind.Thing, Name = "Copperline kettle", WarrantyUntil = today.AddDays(20) };
            var boiler = new HomeItem { Kind = HomeItemKind.Thing, Name = "Old boiler", IsGone = true, WarrantyUntil = today.AddDays(5) };
            var secret = new HomeItem { Kind = HomeItemKind.Thing, Name = "Hidden safe", IsPrivate = true };
            foreach (var i in new[] { car, kettle, boiler, secret }) await home.SaveAsync(i);
            await home.SaveAsync(new HomeLog { ItemId = car.Id, Kind = HomeLogKind.Fuel, Litres = 40, Odometer = 119600 });
            async Task Job(string title, int itemId, int? days, int remind = 14, int dueKm = 0, int everyKm = 0) =>
                await home.SaveAsync(new HomeJob
                {
                    ItemId = itemId, Kind = HomeJobKind.Other, Title = title, DueOn = days is int n ? today.AddDays(n) : null, RemindDays = remind, DueKm = dueKm, EveryKm = everyKm
                });
            await Job("Descale the kettle", kettle.Id, 0);
            await Job("Sweep the chimney", 0, 10);
            await Job("Bleed the radiators", 0, 10, remind: 7);
            await Job("Check the smoke alarm", 0, -2);
            await Job("Paint the fence", 0, -5);
            await Job("Top up the softener salt", 0, 0, remind: -1);
            await Job("Service the old boiler", boiler.Id, 0);
            await Job("Change the safe's code", secret.Id, 0);
            await Job("Timing belt", car.Id, null, dueKm: 120000, everyKm: 60000);
            await Job("Rotate the tyres", car.Id, 3, remind: 0);

            var check = typeof(ReminderService).GetMethod("CheckHomeAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            await (Task)check.Invoke(Svc<ReminderService>(), null)!;
            await Task.Delay(400);
            log.AppendLine("  reminders: " + string.Join(" | ", seen.Select(t => $"{t.Title}: {t.Message}")));
            bool Has(string title, string message = "") => seen.Any(t => (t.Title ?? "").Contains(title, StringComparison.Ordinal) && t.Message.StartsWith(message, StringComparison.Ordinal));
            Check(log, Has("Descale the kettle · Copperline kettle", "Due today"), "on the day: “Due today”, and what it's for");
            Check(log, Has("Sweep the chimney · Home", "Due in 10 days — " + Format.Date(today.AddDays(10))), "within its two weeks: the day it's due");
            Check(log, !Has("Bleed the radiators"), "a week's reminder, 10 days ahead: not yet");
            Check(log, Has("Check the smoke alarm", "Was due 2 days ago"), "two days late: still said");
            Check(log, !Has("Paint the fence") && !Has("Top up the softener salt") && !Has("Rotate the tyres"), "five days late, no reminder wanted, or on the day only: nothing");
            Check(log, !Has("Old boiler") && !Has("Service the old boiler"), "nothing for what's gone (its job or its warranty)");
            Check(log, !Has("safe", ""), "nothing private while private items are hidden");
            Check(log, Has("Timing belt · Driftwood hatchback", $"Due at {HomeMath.Km(120000)} — {HomeMath.Km(400)} to go"), "by distance: 400 km to go");
            Check(log, Has("Copperline kettle", "The warranty ends in 20 days"), "a warranty ending in 20 days (a month before, like other things that expire)");
            Check(log, seen.Count > 0 && seen.All(t => t.Title?.StartsWith("🔔 ", StringComparison.Ordinal) == true), "each with the bell");
            int before = seen.Count;
            await (Task)check.Invoke(Svc<ReminderService>(), null)!;
            await Task.Delay(300);
            Check(log, seen.Count == before, "each said once");
            var entry = Svc<NotificationService>().Items.FirstOrDefault(e => e.Title?.Contains("Sweep the chimney", StringComparison.Ordinal) == true);
            Check(log, entry is { Page: "HomeCar", Parameter: HomeTarget { Section: "Job" } }, "kept in the bell: Open goes to the job");
            Check(log, settings.RemindedKeys.Any(k => k.StartsWith("hk", StringComparison.Ordinal) && k.EndsWith(":" + today.ToString("yyyy-MM-dd"), StringComparison.Ordinal)),
                "the distance reminder is remembered with today's date (it comes again in two months if still not done)");
        }
        finally
        {
            toasts.Toasts.CollectionChanged -= Record;
            settings.ReminderSound = sound;
            settings.QuietHours = quiet;
            settings.ShowPrivate = show;
            settings.ExpiryRemindDays = expiry;
        }
    }

    // ===== the calendar =====

    private static async Task HomeCalendar200Async(MainWindowViewModel vm, StringBuilder log)
    {
        await WipeHome200();
        var home = Svc<HomeService>();
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        var van = new HomeItem { Kind = HomeItemKind.Vehicle, Name = "Saltmarsh van" };
        var drill = new HomeItem { Kind = HomeItemKind.Thing, Name = "Cordless drill", WarrantyUntil = today.AddDays(12) };
        var fridge = new HomeItem { Kind = HomeItemKind.Thing, Name = "Sold fridge", IsGone = true, WarrantyUntil = today.AddDays(4) };
        foreach (var i in new[] { van, drill, fridge }) await home.SaveAsync(i);
        var insurance = new HomeJob { ItemId = van.Id, Kind = HomeJobKind.Insurance, EveryMonths = 12, KeepsDate = true, DueOn = today.AddDays(6) };
        var gutters = new HomeJob { ItemId = 0, Kind = HomeJobKind.Clean, Title = "Clean the gutters", DueOn = today.AddDays(-2) };
        var fridgeJob = new HomeJob { ItemId = fridge.Id, Kind = HomeJobKind.Check, DueOn = today.AddDays(3) };
        var oil = new HomeJob { ItemId = van.Id, Kind = HomeJobKind.Service, EveryMonths = 12, DueOn = today.AddDays(30) };
        foreach (var j in new[] { insurance, gutters, fridgeJob, oil }) await home.SaveAsync(j);
        await home.MarkDoneAsync(oil, today.AddDays(-1), 0, 95m, "Oil change");

        var items = store.Run(db => CalendarFeed.Collect(db, today.AddDays(-7), today.AddDays(60), new HashSet<string> { "home" }, "EUR"));
        log.AppendLine("  calendar: " + string.Join(" | ", items.Select(i => $"{i.Start:MM-dd} {i.Title} ({i.Detail}{(i.IsDone ? ", done" : "")})")));
        var ins = items.FirstOrDefault(i => i.Title == "Insurance · Saltmarsh van");
        Check(log, ins is { Layer: "home", Page: "HomeCar", IsDone: false, Move.Kind: "homejob", Parameter: HomeTarget { Section: "Job" } } && ins.Start.Date == today.AddDays(6),
            "the van's insurance on its day: to open, or to move");
        var late = items.FirstOrDefault(i => i.Title == "Clean the gutters · Home");
        Check(log, late is { Color: "red", Detail: "Due · late" }, "a late job in red");
        Check(log, items.Any(i => i.Title == "Service · Saltmarsh van" && i.IsDone && i.Start.Date == today.AddDays(-1)), "the service done yesterday, as done");
        var warranty = items.FirstOrDefault(i => i.Title == "Cordless drill: warranty ends");
        Check(log, warranty is { Move.Kind: "warranty" } && warranty.Start.Date == today.AddDays(12), "a warranty's last day");
        Check(log, !items.Any(i => i.Title.Contains("Sold fridge", StringComparison.Ordinal) || i.Title.Contains("Check-up", StringComparison.Ordinal)), "nothing for what's gone");
        Check(log, CalendarFeed.Layers.Any(l => l is { Key: "home", Tab: "HomeCar", Color: "brown", IsHistory: false }), "its own layer: Home & car, in brown");
        Check(log, CalendarFeed.Layers.All(l => Palettes.Tags.Any(c => c.Key == l.Color)), "every layer's colour is one the calendar has (an unknown one shows as teal)");
        if (ins?.Move == null || warranty?.Move == null) return;

        var moves = Svc<CalendarMoves>();
        var moved = await moves.MoveAsync(vm.Shell!, ins.Move, ins.Title, today.AddDays(9), withTime: false);
        HomeJob Insurance() => store.Run(db => db.HomeJobs.IgnoreQueryFilters().First(j => j.Id == insurance.Id));
        Check(log, moved?.Undo != null && Insurance().DueOn == today.AddDays(9), $"dragged to another day: due then ({moved?.Text})");
        if (moved?.Undo != null) await moved.Undo();
        Check(log, Insurance().DueOn == today.AddDays(6), "Undo puts it back");
        var w = await moves.MoveAsync(vm.Shell!, warranty.Move, warranty.Title, today.AddDays(40), withTime: false);
        Same200(log, w?.Text ?? "", $"The warranty on Cordless drill ends on {CalendarMoves.Day(today.AddDays(40))} now", "a warranty moved");
        Check(log, store.Run(db => db.HomeItems.First(i => i.Id == drill.Id)).WarrantyUntil == today.AddDays(40), "… and saved");
        if (w?.Undo != null) await w.Undo();
        Check(log, store.Run(db => db.HomeItems.First(i => i.Id == drill.Id)).WarrantyUntil == today.AddDays(12), "… and back");
        Check(log, CalendarMoves.PagesOf("homejob").SequenceEqual(["HomeCar"]) && CalendarMoves.PagesOf("warranty").SequenceEqual(["HomeCar"]), "a move lets the tab reload");
    }

    // ===== search =====

    private static async Task HomeSearch200Async(MainWindowViewModel vm, StringBuilder log)
    {
        await WipeHome200();
        var home = Svc<HomeService>();
        var heater = new HomeItem { Kind = HomeItemKind.Thing, Name = "Tidewater water heater", Place = "Basement", Brand = "Aquila", Serial = "AQ-77-31904" };
        var car = new HomeItem { Kind = HomeItemKind.Vehicle, Name = "Gullwing estate", Plate = "B 7711 KP", Vin = "WVWZZZ1KZ9W000123" };
        await home.SaveAsync(heater);
        await home.SaveAsync(car);
        var belt = new HomeJob { ItemId = car.Id, Kind = HomeJobKind.Other, Title = "Cambelt and water pump", DueOn = DateTime.Today.AddDays(50) };
        await home.SaveAsync(belt);
        var index = await Svc<SearchService>().BuildIndexAsync();
        var bySerial = SearchService.Filter(index, "AQ-77-31904").FirstOrDefault();
        Check(log, bySerial is { Kind: "Thing", Page: "HomeCar", Title: "Tidewater water heater", Subtitle: "Basement · Aquila", Parameter: HomeTarget { Section: "Item" } t } && t.Id == heater.Id,
            $"a serial number finds its thing ({bySerial?.Title} · {bySerial?.Subtitle})");
        Check(log, SearchService.Filter(index, "7711").FirstOrDefault(r => r.Kind == "Vehicle")?.Title == "Gullwing estate", "a plate finds the vehicle");
        Check(log, SearchService.Filter(index, "WVWZZZ1KZ9W000123").FirstOrDefault(r => r.Kind == "Vehicle")?.Title == "Gullwing estate", "… and so does its VIN");
        var job = SearchService.Filter(index, "cambelt").FirstOrDefault(r => r.Kind == "Job");
        Check(log, job is { Page: "HomeCar", Parameter: HomeTarget { Section: "Job" } } && job.Subtitle.StartsWith("Gullwing estate · due ", StringComparison.Ordinal), $"a job, with what it's for and its date ({job?.Subtitle})");

        // what search opens
        vm.Shell!.NavigateTo("Today");
        await Task.Delay(600);
        await vm.Shell.ForgetPageAsync("HomeCar");
        var page = await PageAsync<HomeCarViewModel>(vm, "HomeCar", new HomeTarget("Item", heater.Id));
        await Until(() => page.Current != null);
        Check(log, page.IsItem && page.IsCurrentThing && page.Current?.Item.Id == heater.Id, "a thing found opens on its page");
        vm.Shell.NavigateTo("HomeCar", new HomeTarget("Job", belt.Id));
        await Until(() => page.Current?.Item.Id == car.Id);
        Check(log, page.IsCurrentVehicle && page.CurrentJobs.Any(j => j.Job.Id == belt.Id), "a job found opens its vehicle, with the job on it");
        vm.Shell.NavigateTo("HomeCar", new HomeTarget("Costs"));
        await Until(() => page.IsCosts);
        Check(log, page.IsCosts && page.Current == null, "and a part by name (Costs)");
    }

    // ===== the tab =====

    private static async Task HomePage200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        bool confirmBefore = settings.ConfirmDeletes;
        settings.ConfirmDeletes = true;
        settings.ShowPrivate = false;
        try
        {
            await HomePageFlow200Async(window, vm, dir, log);
        }
        finally
        {
            settings.ConfirmDeletes = confirmBefore;
        }
    }

    private static async Task HomePageFlow200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        await WipeHome200();
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var today = DateTime.Today;
        var currency = HomeCurrency200();
        vm.Shell!.NavigateTo("Today");
        await Task.Delay(600);
        await vm.Shell.ForgetPageAsync("HomeCar");
        foreach (var earlier in toasts.Toasts.ToList()) earlier.Dismiss();
        var page = await PageAsync<HomeCarViewModel>(vm, "HomeCar");
        Check(log, page.IsOverview && !page.HasAnything && page.SideItems.Select(s => s.Key).SequenceEqual(["Overview", "Things", "Jobs", "Costs"]),
            "the first visit: what it's for; the side panel without vehicles");
        Check(log, vm.Shell.FindNav("HomeCar") is { Title: "Home & car" }, "in the sidebar: Home & car");
        Capture(window, Path.Combine(dir, "home-first.png"));
        string LastToast() => toasts.Toasts.LastOrDefault()?.Message ?? "";

        // ----- a thing -----
        _ = page.NewThingCommand.ExecuteAsync(null);
        var t = await Dialog1411<HomeItemDialogViewModel>();
        Check(log, t is { IsThing: true, IsNew: true, IsNewVehicle: false, Heading: "New thing" }, "New thing opens its window");
        if (t == null) return;
        Check(log, !t.SaveCommand.CanExecute(null), "no name, no Save");
        t.Name = "Brightwash 7 washing machine";
        t.Place = "Bathroom";
        t.Brand = "Lumen";
        t.Model = "WX-7";
        t.Serial = "LMN-55-0192";
        t.BoughtOn = today.AddDays(-400);
        t.BoughtAt = "Harbour Electrics";
        t.PriceText = "about five hundred";
        Check(log, t.PriceHint.Length > 0, "a price that isn't a number gets a word");
        t.PriceText = "499.90";
        Check(log, t.PriceHint.Length == 0, "… a number doesn't");
        t.WarrantyYearsCommand.Execute("2");
        Check(log, t.WarrantyUntil == today.AddDays(-400).AddYears(2), "“2 years” counts from the day it was bought");
        t.Notes = "Takes the small 40 mm lint filter.";
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "home-thing-dialog.png"));
        t.SaveCommand.Execute(null);
        await Until(() => page.Current?.Name == "Brightwash 7 washing machine");
        var washer = page.Current?.Item;
        Check(log, page.IsItem && page.IsCurrentThing && washer is { Id: > 0, Place: "Bathroom", Serial: "LMN-55-0192" } && washer.Price == 499.90m, "saved, and its page opens");
        if (washer == null) return;
        Check(log, page.CurrentFacts.Any(f => f is { Label: "Serial number", Value: "LMN-55-0192" }) && page.CurrentFacts.Any(f => f.Label == "Warranty" && f.Value.StartsWith("Under warranty until", StringComparison.Ordinal))
                   && page.CurrentFacts.Any(f => f.Label == "Bought" && f.Value.Contains("Harbour Electrics", StringComparison.Ordinal)),
            "about it: the serial number, where it was bought, the warranty");
        Check(log, page.HasCurrentNotes && page.CurrentTiles.Count == 0, "its notes; no reading or fuel tiles for a thing");
        Check(log, page.SideItems.FirstOrDefault(s => s.Key == "Things")?.IsSelected == true, "a thing open: Things lit in the side panel");
        Check(log, page.ReloadParameter is HomeTarget { Section: "Item" } rp && rp.Id == washer.Id, "a tab window reopens it where it was");
        Check(log, LastToast().StartsWith("Brightwash 7 washing machine added — a reminder comes before the warranty ends", StringComparison.Ordinal), $"a toast: {LastToast()}");

        // ----- its receipt -----
        var png = ReceiptPng200(dir, "receipt-brightwash-page.png", "Harbour Electrics · Brightwash 7 · 499.90 · paid by card");
        await page.AttachReceiptAsync(washer, png);
        await Until(() => page.Current?.HasReceipt == true);
        int receiptId = washer.ReceiptFileId;
        Check(log, page.Current is { HasReceipt: true } r1 && r1.ReceiptName.Contains("receipt-brightwash-page", StringComparison.Ordinal) && receiptId > 0,
            $"Add a receipt: into the File vault, linked ({page.Current?.ReceiptName})");
        Check(log, store.Run(db => db.VaultFiles.FirstOrDefault(f => f.Id == receiptId))?.Folder == HomeService.ReceiptsFolder, "… in the folder Receipts");
        await page.RemoveReceiptCommand.ExecuteAsync(null);
        Check(log, page.Current is { HasReceipt: false, IsReceiptMissing: false } && store.Run(db => db.VaultFiles.Any(f => f.Id == receiptId)), "Remove the link: the file stays in the File vault");
        _ = page.PickReceiptCommand.ExecuteAsync(null);
        var pick = await Dialog1411<PickDialogViewModel>();
        var option = pick?.Options.FirstOrDefault(o => o.Value is VaultFile f && f.Id == receiptId);
        Check(log, pick != null && option != null && pick.Options[0].Value is VaultFile { Folder: HomeService.ReceiptsFolder }, $"From the File vault: Receipts first ({pick?.Options.Count} files)");
        if (option != null) pick!.PickCommand.Execute(option);
        await Until(() => page.Current?.HasReceipt == true);
        Check(log, page.Current?.HasReceipt == true && washer.ReceiptFileId == receiptId, "picked: linked again");

        // ----- a job for it -----
        _ = page.NewJobCommand.ExecuteAsync(null);
        var j = await Dialog1411<HomeJobDialogViewModel>();
        Check(log, j is { IsNew: true, IsVehicleSelected: false, EveryMonths: 12, RemindDays: 14 } && j.Item.Value == washer.Id, "New job on a thing's page: for that thing, a yearly service to start");
        if (j == null) return;
        j.Kind = HomeJobKind.Filter;
        Check(log, j is { EveryMonths: 6, RemindDays: 7, EveryKmText: "" }, "a filter: every 6 months, a week's reminder");
        j.EveryMonths = 3;
        j.Kind = HomeJobKind.Check;
        Check(log, j.EveryMonths == 3 && j.RepeatHint.StartsWith("Done, the next date counts from the day it was done", StringComparison.Ordinal), "changed by hand: another kind leaves it be");
        j.Kind = HomeJobKind.Filter;
        j.Title = "Clean the lint filter";
        j.DueOn = today.AddDays(5);
        j.SaveCommand.Execute(null);
        await Until(() => page.CurrentJobs.Any(r => r.Title == "Clean the lint filter"));
        var lint = page.CurrentJobs.FirstOrDefault(r => r.Title == "Clean the lint filter");
        Check(log, lint is { Due: HomeDue.Soon, IsSoon: true } && lint.Job.EveryMonths == 3 && lint.ForText == "Brightwash 7 washing machine", $"saved: {lint?.DueText} · {lint?.EveryText}");
        Check(log, lint?.Line == "Every 3 months", $"on its thing's page, the line doesn't repeat what it's for ({lint?.Line})");
        Check(log, LastToast().StartsWith("Clean the lint filter · in 5 days", StringComparison.Ordinal) && LastToast().EndsWith("— with a reminder", StringComparison.Ordinal), $"a toast: {LastToast()}");

        // ----- done, and undone -----
        _ = page.MarkDoneCommand.ExecuteAsync(lint);
        var dn = await Dialog1411<HomeDoneDialogViewModel>();
        Check(log, dn is { IsVehicle: false, Heading: "Clean the lint filter done" } && dn.DoneDate == today, "Done: today, no reading for a thing");
        if (dn == null) return;
        dn.CostText = "12.50";
        dn.Note = "New filter";
        Same200(log, dn.NextText, "Next: " + Format.Date(today.AddMonths(3)), "it shows the next date before it's saved");
        dn.SaveCommand.Execute(null);
        await Until(() => page.CurrentLogs.Count == 1);
        var lintNow = page.CurrentJobs.FirstOrDefault(r => r.Title == "Clean the lint filter");
        Check(log, lintNow?.Job.DueOn == today.AddMonths(3) && lintNow.HasLast && page.CurrentLogs.FirstOrDefault() is { Title: "New filter", HasAmount: true } l1 && l1.Log.Kind == HomeLogKind.Parts,
            $"done: three months on; the cost in its log as parts ({lintNow?.LastText})");
        Check(log, lintNow?.Line == "Every 3 months · last done " + Format.Date(today), $"… and when it was last done ({lintNow?.Line})");
        Check(log, page.CurrentLogs.FirstOrDefault()?.Detail == "Parts", $"its log doesn't repeat its name either ({page.CurrentLogs.FirstOrDefault()?.Detail})");
        Check(log, LastToast().StartsWith("Clean the lint filter done — next in ", StringComparison.Ordinal), $"a toast with Undo: {LastToast()}");
        await Until(() => Undo200() != null, 20);
        Undo200()?.ActCommand.Execute(null);
        await Until(() => page.CurrentLogs.Count == 0);
        lintNow = page.CurrentJobs.FirstOrDefault(r => r.Title == "Clean the lint filter");
        Check(log, lintNow?.Job.DueOn == today.AddDays(5) && !lintNow.HasLast && page.CurrentLogs.Count == 0, "Undo: due in 5 days again, the line gone");

        // ----- a vehicle, with its renewals -----
        _ = page.NewVehicleCommand.ExecuteAsync(null);
        var v = await Dialog1411<HomeItemDialogViewModel>();
        Check(log, v is { IsVehicle: true, IsNewVehicle: true, Heading: "New vehicle" }, "New vehicle: the plate, the year, the VIN — and its renewals");
        if (v == null) return;
        v.Name = "Harbour runabout";
        v.Plate = "ca 4821 mx";
        v.YearText = "2019";
        v.Vin = "tmbjj7ne0k0123456";
        v.Brand = "Nordvik";
        v.Model = "Estate 1.5";
        v.InsuranceUntil = today.AddDays(20);
        v.RegistrationUntil = today.AddDays(100);
        v.ServiceOn = today.AddDays(150);
        v.ServiceKmText = "120 000";
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "home-vehicle-dialog.png"));
        v.SaveCommand.Execute(null);
        await Until(() => page.Current?.Name == "Harbour runabout" && page.CurrentJobs.Count == 3);
        var car = page.Current?.Item;
        Check(log, page.IsCurrentVehicle && car is { Plate: "CA 4821 MX", Vin: "TMBJJ7NE0K0123456", Year: 2019 }, "saved (the plate and the VIN in capitals); its page opens");
        if (car == null) return;
        var carJobs = page.CurrentJobs.Select(r => r.Job).ToList();
        var insurance = carJobs.FirstOrDefault(x => x.Kind == HomeJobKind.Insurance);
        var registration = carJobs.FirstOrDefault(x => x.Kind == HomeJobKind.Registration);
        var service = carJobs.FirstOrDefault(x => x.Kind == HomeJobKind.Service);
        Check(log, carJobs.Count == 3 && insurance is { KeepsDate: true, EveryMonths: 12, RemindDays: 30 } && insurance.DueOn == today.AddDays(20) && registration is { KeepsDate: true } && registration.DueOn == today.AddDays(100)
                   && service is { EveryMonths: 12, EveryKm: 15000, DueKm: 120000, KeepsDate: false } && service.DueOn == today.AddDays(150),
            "three jobs from the dates given: the insurance and the registration keep their dates; the service every year or 15,000 km");
        Check(log, LastToast() == "Harbour runabout added, with 3 jobs to remind you of", $"a toast: {LastToast()}");
        Check(log, page.SideItems.Any(s => s.Key == "v" + car.Id && s.IsSelected && s.Title == "Harbour runabout"), "the vehicle has its own entry in the side panel, lit");
        if (insurance == null || service == null) return;

        // ----- fuel -----
        _ = page.AddFuelCommand.ExecuteAsync(null);
        var f1 = await Dialog1411<HomeLogDialogViewModel>();
        Check(log, f1 is { IsFuel: true, IsVehicleSelected: true, Heading: "Fuel", FullTank: true } && f1.Item.Value == car.Id, "Fuel: for the vehicle open, a full tank to start");
        if (f1 == null) return;
        f1.Date = today.AddDays(-30);
        f1.AmountText = "80";
        f1.LitresText = "50";
        Check(log, f1.PerLitre == Amounts.Exact(1.6m, currency) + " a litre", $"the price a litre, from the two ({f1.PerLitre})");
        f1.OdometerText = "118000";
        f1.SaveCommand.Execute(null);
        await Until(() => page.CurrentLogs.Count == 1);
        _ = page.AddFuelCommand.ExecuteAsync(null);
        var f2 = await Dialog1411<HomeLogDialogViewModel>();
        if (f2 == null) return;
        Check(log, f2.OdometerHint == "Last reading: " + HomeMath.Km(118000), $"the last reading as a hint ({f2.OdometerHint})");
        f2.OdometerText = "117000";
        Check(log, f2.OdometerHint.Contains("a typo?", StringComparison.Ordinal), "a lower reading gets a word");
        f2.Date = today.AddDays(-20);
        f2.AmountText = "40";
        f2.LitresText = "25";
        f2.FullTank = false;
        f2.OdometerText = "118 400";
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "home-fuel-dialog.png"));
        f2.SaveCommand.Execute(null);
        await Until(() => page.CurrentLogs.Count == 2);
        _ = page.AddFuelCommand.ExecuteAsync(null);
        var f3 = await Dialog1411<HomeLogDialogViewModel>();
        if (f3 == null) return;
        f3.Date = today.AddDays(-10);
        f3.AmountText = "64";
        f3.LitresText = "40";
        f3.OdometerText = "118900";
        f3.Note = "Quayside station";
        f3.SaveCommand.Execute(null);
        await Until(() => page.CurrentLogs.Count == 3);
        string use = (65.0 / 900 * 100).ToString("0.0", CultureInfo.CurrentCulture);
        Check(log, LastToast().Contains($"{use} l/100 km since the last full tank", StringComparison.Ordinal), $"a full tank: how much it used since the last one ({LastToast()})");
        Check(log, page.Current?.OdometerText == HomeMath.Km(118900) && page.Current?.ConsumptionText == use + " l/100 km", $"the reading and the fuel use ({page.Current?.OdometerText}, {page.Current?.ConsumptionText})");
        Check(log, page.CurrentTiles.Count == 3 && page.CurrentTiles[0].Value == HomeMath.Km(118900) && page.CurrentTiles[1].Value == use, "… on its tiles");
        var fuelRow = page.CurrentLogs.First();
        Check(log, fuelRow is { Title: "Fuel" } && fuelRow.Detail.Contains("40 l · full", StringComparison.Ordinal) && fuelRow.Detail.EndsWith("Quayside station", StringComparison.Ordinal),
            $"a fill in the log: litres, full, the reading, the note ({fuelRow.Detail})");

        var serviceRow = page.CurrentJobs.First(x => x.Job.Kind == HomeJobKind.Service);
        Check(log, serviceRow.Due == HomeDue.Soon && serviceRow.DueText.Contains(HomeMath.Km(1100) + " to go", StringComparison.Ordinal), $"the service comes near by distance: {serviceRow.DueText}");

        // ----- the service done, at a reading -----
        _ = page.MarkDoneCommand.ExecuteAsync(serviceRow);
        var sd = await Dialog1411<HomeDoneDialogViewModel>();
        Check(log, sd is { IsVehicle: true, KmText: "118900" }, "Done on a vehicle: the last reading to start");
        if (sd == null) return;
        sd.KmText = "119 050";
        sd.CostText = "189";
        sd.Note = "Oil, filters, wipers";
        Same200(log, sd.NextText, $"Next: {Format.Date(today.AddMonths(12))} or at {HomeMath.Km(134050)}", "next: a year on, or 15,000 km on");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "home-done-dialog.png"));
        sd.SaveCommand.Execute(null);
        await Until(() => page.CurrentJobs.FirstOrDefault(x => x.Job.Kind == HomeJobKind.Service)?.Job.DueKm == 134050);
        var serviceNow = page.CurrentJobs.First(x => x.Job.Kind == HomeJobKind.Service).Job;
        var serviceLine = page.CurrentLogs.FirstOrDefault(x => x.Log.JobId == serviceNow.Id);
        Check(log, serviceNow.DueOn == today.AddMonths(12) && serviceNow.LastDoneKm == 119050 && serviceLine is { Title: "Oil, filters, wipers" } && serviceLine.Log.Amount == 189m && serviceLine.Log.Kind == HomeLogKind.Service,
            $"done: the next date and distance, the cost in the log as a service ({serviceNow.DueOn:yyyy-MM-dd}, {serviceNow.DueKm})");
        Check(log, page.Current?.Odometer == 119050 && page.CurrentTiles[0].Caption == "as of today", $"the reading given counts as the vehicle's reading ({page.CurrentTiles[0].Caption})");

        // ----- a cost -----
        _ = page.AddCostCommand.ExecuteAsync(null);
        var c = await Dialog1411<HomeLogDialogViewModel>();
        Check(log, c is { IsFuel: false, Heading: "New cost", Kind: HomeLogKind.Repair } && c.Item.Value == car.Id, "Cost: for the vehicle open, a repair to start");
        if (c == null) return;
        Check(log, !c.SaveCommand.CanExecute(null), "nothing given: no Save");
        c.AmountText = "230";
        c.Note = "New brake pads";
        c.OdometerText = "119100";
        c.SaveCommand.Execute(null);
        await Until(() => page.CurrentLogs.Any(x => x.Title == "New brake pads"));
        var brake = page.CurrentLogs.FirstOrDefault(x => x.Title == "New brake pads");
        Check(log, brake is { HasAmount: true } && brake.Detail.Contains("Repair", StringComparison.Ordinal), $"in its log: {brake?.Title} · {brake?.Detail} · {brake?.AmountText}");
        if (brake == null) return;
        _ = page.EditLogCommand.ExecuteAsync(brake);
        var ce = await Dialog1411<HomeLogDialogViewModel>();
        Check(log, ce is { IsNew: false, AmountText: "230", Note: "New brake pads" }, "click a line: its window, filled in");
        if (ce == null) return;
        ce.AmountText = "250";
        ce.SaveCommand.Execute(null);
        await Until(() => page.CurrentLogs.FirstOrDefault(x => x.Title == "New brake pads")?.Log.Amount == 250m);
        Check(log, page.CurrentLogs.First(x => x.Title == "New brake pads").Log.Amount == 250m, "changed");
        await page.DeleteLogCommand.ExecuteAsync(page.CurrentLogs.First(x => x.Title == "New brake pads"));
        Check(log, !page.CurrentLogs.Any(x => x.Title == "New brake pads"), "a line deleted");
        await Until(() => Undo200() != null, 20);
        Undo200()?.ActCommand.Execute(null);
        await Until(() => page.CurrentLogs.Any(x => x.Title == "New brake pads"));
        Check(log, page.CurrentLogs.Any(x => x.Title == "New brake pads" && x.Log.Amount == 250m), "… and back (Undo)");

        // ----- the home's own job, from Jobs -----
        page.SetSectionCommand.Execute("Jobs");
        Check(log, page.IsJobs && page.Current == null && page.SideItems.First(s => s.Key == "Jobs").IsSelected, "Jobs");
        _ = page.NewJobCommand.ExecuteAsync(null);
        var hj = await Dialog1411<HomeJobDialogViewModel>();
        Check(log, hj != null && hj.Item.Value == 0 && hj.Items[0].Label == "The home" && hj.Items.Any(i => i.Value == car.Id), "New job from Jobs: for the home, or any thing or vehicle");
        if (hj == null) return;
        hj.Kind = HomeJobKind.Check;
        hj.Title = "Boiler check";
        hj.DueOn = today.AddDays(-3);
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "home-job-dialog.png"));
        hj.SaveCommand.Execute(null);
        await Until(() => page.JobGroups.Any(g => g.Title == "Home"));
        Check(log, page.JobGroups.Count == 3 && page.JobGroups[0].Title == "Home" && page.JobGroups[1].Title == "Harbour runabout" && page.JobGroups[2].Title == "Brightwash 7 washing machine",
            $"grouped: the home, the vehicles, the things ({string.Join(", ", page.JobGroups.Select(g => g.Title))})");
        var boilerRow = page.JobGroups[0].Items.FirstOrDefault(x => x.Title == "Boiler check");
        Check(log, boilerRow is { IsLate: true } && boilerRow.DueText.StartsWith("3 days late", StringComparison.Ordinal), $"late in red: {boilerRow?.DueText}");
        if (boilerRow == null) return;
        _ = page.EditJobCommand.ExecuteAsync(boilerRow);
        var je = await Dialog1411<HomeJobDialogViewModel>();
        Check(log, je is { IsNew: false, Title: "Boiler check", Kind: HomeJobKind.Check }, "click a job: its window");
        if (je == null) return;
        je.Title = "Boiler service";
        je.SaveCommand.Execute(null);
        await Until(() => page.JobGroups.SelectMany(g => g.Items).Any(x => x.Title == "Boiler service"));
        Check(log, page.JobGroups.SelectMany(g => g.Items).Any(x => x.Title == "Boiler service"), "renamed");
        await page.DeleteJobCommand.ExecuteAsync(page.JobGroups.SelectMany(g => g.Items).First(x => x.Title == "Boiler service"));
        Check(log, !page.JobGroups.SelectMany(g => g.Items).Any(x => x.Title == "Boiler service"), "a job deleted");
        await Until(() => Undo200() != null, 20);
        Undo200()?.ActCommand.Execute(null);
        await Until(() => page.JobGroups.SelectMany(g => g.Items).Any(x => x.Title == "Boiler service"));
        Check(log, page.JobGroups.SelectMany(g => g.Items).Any(x => x.Title == "Boiler service"), "… and back (Undo)");

        // ----- a second thing, from Things with a place chosen -----
        page.SetSectionCommand.Execute("Things");
        page.SetPlaceCommand.Execute("Bathroom");
        _ = page.NewThingCommand.ExecuteAsync(null);
        var g2 = await Dialog1411<HomeItemDialogViewModel>();
        Check(log, g2 is { Place: "Bathroom" } && g2.Places.Contains("Kitchen"), "New thing from a place: there already; the usual rooms to pick from");
        if (g2 == null) return;
        g2.Name = "Copperline coffee grinder";
        g2.Place = "Kitchen";
        g2.WarrantyUntil = today.AddDays(25);
        g2.SaveCommand.Execute(null);
        await Until(() => page.Current?.Name == "Copperline coffee grinder");
        var grinder = page.Current?.Item;
        if (grinder == null) { Check(log, false, "the grinder wasn't saved"); return; }
        Check(log, page.Current is { IsWarrantyEnding: true } && page.Current.WarrantyText == "Warranty ends in 25 days", $"its warranty ends soon ({page.Current?.WarrantyText})");

        // ----- Coming up -----
        page.SetSectionCommand.Execute("Overview");
        Check(log, page.IsOverview && page.Current == null && page.HasAnything, "Coming up");
        var coming = page.ComingUp.Select(x => x.Title).ToList();
        Check(log, coming.Count == 3 && coming[0] == "Boiler service" && coming.Contains("Insurance") && coming.Contains("Clean the lint filter"),
            $"what's due: late first, then soon — not the registration in 100 days, nor the service just done ({string.Join(", ", coming)})");
        Check(log, page.ComingUp.FirstOrDefault(x => x.Title == "Insurance")?.Line == "Harbour runabout · Every year", "in Coming up, each says what it's for");
        Check(log, page.Warranties.Count == 1 && page.Warranties[0].Item.Id == grinder.Id, "a warranty ending within three months");
        int due = page.ComingUp.Count(x => x.Due >= HomeDue.Soon);
        Check(log, page.Tiles.Count >= 4 && page.Tiles[0] is { Label: "Due soon", IsBad: true } && page.Tiles[0].Value == due.ToString(CultureInfo.CurrentCulture) && page.Tiles[0].Caption == "1 late",
            $"the tiles: {due} due, 1 late");
        Check(log, page.Tiles[2] is { Label: "Under warranty", Value: "2" } && page.Tiles[3].Label == "Harbour runabout" && page.Tiles[3].Value == HomeMath.Km(119100), "under warranty: 2; the car's reading");
        Check(log, page.SideItems.First(s => s.Key == "Overview").Count == due, "the side panel counts them too");
        Check(log, page.Recent.Count > 0 && page.Recent[0].Log.Date >= page.Recent[^1].Log.Date, "the newest of the log");
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "home-overview-1.png"));

        // ----- Things: places, search, gone -----
        page.SetSectionCommand.Execute("Things");
        page.SetPlaceCommand.Execute("");
        Check(log, page.Places.SequenceEqual(["", "Bathroom", "Kitchen"]) && page.HasPlaces && page.ThingGroups.Select(g => g.Title).SequenceEqual(["Bathroom", "Kitchen"]),
            "grouped by place, with a chip for each");
        page.SetPlaceCommand.Execute("Kitchen");
        Check(log, page.ThingGroups.Count == 1 && page.ThingGroups[0].Items.Single().Item.Id == grinder.Id, "one place");
        page.SetPlaceCommand.Execute("");
        page.Search = "LMN-55";
        Check(log, page.ThingGroups.SelectMany(g => g.Items).Select(x => x.Item.Id).SequenceEqual([washer.Id]), "search: a serial number");
        page.Search = "nothing like this";
        Check(log, !page.HasThings && page.ThingsEmptyText == "Nothing matches.", "nothing found: says so");
        page.Search = "";
        page.OpenRowCommand.Execute(page.ThingGroups.SelectMany(g => g.Items).First(x => x.Item.Id == grinder.Id));
        await page.ToggleGoneCommand.ExecuteAsync(null);
        Check(log, page.Current is { IsGone: true, HasNext: false } && page.Warranties.Count == 0 && page.HasGone, "Gone: out of Coming up, the warranty too");
        Check(log, LastToast().StartsWith("Copperline coffee grinder is gone", StringComparison.Ordinal), $"a toast with Undo: {LastToast()}");
        page.BackCommand.Execute(null);
        Check(log, page.IsThings && !page.ThingGroups.SelectMany(g => g.Items).Any(x => x.Item.Id == grinder.Id), "Back: Things, without it");
        page.ShowGone = true;
        Check(log, page.ThingGroups.SelectMany(g => g.Items).Any(x => x.Item.Id == grinder.Id && x.IsGone), "“What's gone too” shows it");
        page.ShowGone = false;
        await Until(() => Undo200() != null, 20);
        Undo200()?.ActCommand.Execute(null);
        await Until(() => page.ThingGroups.SelectMany(g => g.Items).Any(x => x.Item.Id == grinder.Id));
        Check(log, page.ThingGroups.SelectMany(g => g.Items).Any(x => x.Item.Id == grinder.Id && !x.IsGone) && !page.HasGone, "… Undo: back");

        // ----- Costs -----
        page.SetSectionCommand.Execute("Costs");
        var logs = store.Run(db => db.HomeLogs.ToList());
        decimal thisYear = logs.Where(x => x.Date.Year == today.Year).Sum(x => x.Amount ?? 0), all = logs.Sum(x => x.Amount ?? 0);
        decimal fuelThisYear = logs.Where(x => x.Date.Year == today.Year && x.IsFuel).Sum(x => x.Amount ?? 0);
        Check(log, page.IsCosts && page.CostYear == "this" && page.CostTiles[0].Value == Amounts.Format(thisYear, currency) && page.CostTiles[1].Value == Amounts.Format(fuelThisYear, currency),
            $"Costs this year: {page.CostTiles[0].Value}, fuel {page.CostTiles[1].Value}");
        Check(log, page.CostTiles[2].Caption == "most on repairs: " + Amounts.Format(250m, currency), $"what most of the rest went on ({page.CostTiles[2].Caption})");
        page.SetCostYearCommand.Execute("all");
        Check(log, page.CostTiles[0].Value == Amounts.Format(all, currency) && page.CostRows.Count == logs.Count, "all of it");
        Check(log, page.CostItems.Select(x => x.Value).SequenceEqual([0, car.Id]), "to narrow down: everything, or what has costs");
        page.CostItem = page.CostItems.First(x => x.Value == car.Id);
        Check(log, page.CostRows.All(x => x.Log.ItemId == car.Id) && page.CostRows.Count == logs.Count(x => x.ItemId == car.Id), "one vehicle's");
        Check(log, page.CostMonths.Count == 12 && page.HasCostChart, "month by month");
        page.CostItem = page.CostItems[0];
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "home-costs-1.png"));

        // ----- shortcuts, the palette's ways in, Esc -----
        page.OnNewShortcut();
        var sc = await Dialog1411<HomeLogDialogViewModel>();
        Check(log, sc is { IsFuel: false, IsNew: true }, "Ctrl+N on Costs: a new cost");
        sc?.Cancel();
        await Task.Delay(300);
        page.SetSectionCommand.Execute("v" + car.Id);
        Check(log, page.IsCurrentVehicle && page.Current?.Item.Id == car.Id, "the vehicle from the side panel");
        page.OnNewShortcut();
        var sf = await Dialog1411<HomeLogDialogViewModel>();
        Check(log, sf is { IsFuel: true } && sf.Item.Value == car.Id, "Ctrl+N on a vehicle: fuel");
        sf?.Cancel();
        await Task.Delay(300);
        Check(log, page.OnEscape() && page.IsOverview, "Esc on a vehicle: back to Coming up");
        Check(log, !page.OnEscape(), "Esc on Coming up: not for the page");
        page.OnSearchShortcut();
        bool SearchFocused() => FindVisuals<System.Windows.Controls.TextBox>(window).Any(t => t.Name == "ThingSearch" && t.IsVisible && t.IsKeyboardFocusWithin);
        await Until(SearchFocused);
        Check(log, page.IsThings && SearchFocused(), "Ctrl+F: Things, in its search box");
        page.SetSectionCommand.Execute("Overview");
        vm.Shell.NavigateTo("HomeCar", "new-thing");
        var nt = await Dialog1411<HomeItemDialogViewModel>();
        Check(log, nt is { IsThing: true, IsNew: true }, "the command palette's “New thing you own”");
        nt?.Cancel();
        await Task.Delay(300);
        vm.Shell.NavigateTo("HomeCar", "fuel");
        var nf = await Dialog1411<HomeLogDialogViewModel>();
        Check(log, nf is { IsFuel: true } && nf.Item.Value == car.Id, "… “Log fuel”: for the car");
        nf?.Cancel();
        await Task.Delay(300);
        Check(log, store.Run(db => db.HomeItems.Count()) == 3 && store.Run(db => db.HomeLogs.Count()) == logs.Count, "cancelled: nothing added");

        // ----- the calendar moves a date: the page follows -----
        var moved = await Svc<CalendarMoves>().MoveAsync(vm.Shell, new CalendarMove("homejob", insurance.Id, today.AddDays(20)), "Insurance · Harbour runabout", today.AddDays(23), withTime: false);
        await Until(() => page.ComingUp.FirstOrDefault(x => x.Job.Id == insurance.Id)?.Job.DueOn == today.AddDays(23));
        Check(log, page.ComingUp.FirstOrDefault(x => x.Job.Id == insurance.Id)?.Job.DueOn == today.AddDays(23), "moved on the calendar: the tab shows the new day");
        if (moved?.Undo != null) await moved.Undo();
        await Until(() => page.ComingUp.FirstOrDefault(x => x.Job.Id == insurance.Id)?.Job.DueOn == today.AddDays(20));

        // ----- deleting a thing: asked first -----
        page.SetSectionCommand.Execute("Things");
        page.OpenRowCommand.Execute(page.ThingGroups.SelectMany(g => g.Items).First(x => x.Item.Id == grinder.Id));
        _ = page.DeleteItemCommand.ExecuteAsync(null);
        var confirm = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, confirm is { Title: "Delete Copperline coffee grinder?" } && confirm.Message.Contains("“Gone” keeps it out of the way instead", StringComparison.Ordinal), $"asked first: {confirm?.Message}");
        confirm?.ConfirmCommand.Execute(null);
        await Until(() => !page.IsItem);
        Check(log, page.IsThings && !store.Run(db => db.HomeItems.Any(i => i.Id == grinder.Id)), "deleted; back to Things");
        Check(log, LastToast() == "Copperline coffee grinder deleted", $"a toast: {LastToast()}");
    }

    // ===== the pictures =====

    private static async Task HomeLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var page = await PageAsync<HomeCarViewModel>(vm, "HomeCar");
        if (!page.HasVehicles || !page.HasAnyThing) { Check(log, false, "the things from the part before are needed"); return; }
        var car = page.Vehicles[0];
        var washer = page.ThingGroups.SelectMany(g => g.Items).First();
        async Task Shot(string name, int wait = 700)
        {
            await Task.Delay(wait);
            Capture(window, Path.Combine(dir, name + ".png"));
        }
        async Task Open(Action go, string name)
        {
            go();
            await Shot(name);
        }
        void Cancel()
        {
            foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
        }

        await Open(() => page.SetSectionCommand.Execute("Overview"), "home-overview");
        await Open(() => page.SetSectionCommand.Execute("Things"), "home-things");
        await Open(() => page.SetSectionCommand.Execute("v" + car.Item.Id), "home-vehicle");
        var header = FindVisuals<Controls.HeaderBar>(window).FirstOrDefault(h => h.Name == "Header" && h.IsVisible);
        Check(log, header != null && header.ActualHeight < 70, $"the vehicle's header on one line at 1600 px ({header?.ActualHeight:0})");
        await Open(() => page.OpenRowCommand.Execute(washer), "home-thing");
        await Open(() => page.SetSectionCommand.Execute("Jobs"), "home-jobs");
        page.SetSectionCommand.Execute("Costs");
        await Open(() => page.SetCostYearCommand.Execute("all"), "home-costs");
        page.SetSectionCommand.Execute("v" + car.Item.Id);
        await Task.Delay(300);
        _ = page.EditItemCommand.ExecuteAsync(null);
        await Dialog1411<HomeItemDialogViewModel>();
        await Shot("home-vehicle-edit");
        Cancel();

        var theme = settings.Theme;
        settings.Theme = "graphite";
        await Task.Delay(1500);
        try
        {
            await Open(() => page.SetSectionCommand.Execute("Overview"), "home-overview-dark");
            await Open(() => page.SetSectionCommand.Execute("v" + car.Item.Id), "home-vehicle-dark");
            await Open(() => page.SetSectionCommand.Execute("Things"), "home-things-dark");
            await Open(() => page.SetSectionCommand.Execute("Costs"), "home-costs-dark");
            page.SetSectionCommand.Execute("Jobs");
            await Task.Delay(400);
            _ = page.MarkDoneCommand.ExecuteAsync(page.JobGroups.SelectMany(g => g.Items).First(x => x.Item?.IsVehicle == true));
            await Dialog1411<HomeDoneDialogViewModel>();
            await Shot("home-done-dark");
            Cancel();
            page.OpenRowCommand.Execute(washer);
            await Task.Delay(300);
            _ = page.EditItemCommand.ExecuteAsync(null);
            await Dialog1411<HomeItemDialogViewModel>();
            await Shot("home-thing-edit-dark");
            Cancel();
        }
        finally
        {
            settings.Theme = theme;
            await Task.Delay(1000);
        }

        // a narrow window: the header's buttons go under the title
        window.Width = 1180;
        try
        {
            await Open(() => page.SetSectionCommand.Execute("v" + car.Item.Id), "home-vehicle-narrow");
            await Open(() => page.SetSectionCommand.Execute("Overview"), "home-overview-narrow");
        }
        finally
        {
            window.Width = 1600;
            await Task.Delay(800);
        }
        var shots = new[] { "home-first", "home-thing-dialog", "home-vehicle-dialog", "home-fuel-dialog", "home-done-dialog", "home-job-dialog", "home-overview", "home-things", "home-vehicle",
            "home-thing", "home-jobs", "home-costs", "home-vehicle-edit", "home-overview-dark", "home-vehicle-dark", "home-things-dark", "home-costs-dark", "home-done-dark", "home-thing-edit-dark",
            "home-vehicle-narrow", "home-overview-narrow" };
        var missing = shots.Where(n => !File.Exists(Path.Combine(dir, n + ".png"))).ToList();
        Check(log, missing.Count == 0, $"pictures taken{(missing.Count > 0 ? "; missing: " + string.Join(", ", missing) : "")}");
    }
}
#endif
