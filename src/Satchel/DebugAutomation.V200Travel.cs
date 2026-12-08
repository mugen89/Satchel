#if DEBUG
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for Travel (<c>--debug-v200-only Travel</c>): a trip's days and where it stands (coming, under way, past,
/// an idea) and how that's said, times typed (am and pm too) and a plan's time read from what's typed first, a booking's
/// start and end (the next day, its nights), a day's lines (an arrival or a check-out on its own day; costs aren't on a
/// day), the usual packing list, what a cost counts as and the day Money gets it, the reminder's and Today's words, both
/// dialogs' checks; the tab — the three lists, plans typed into a day (a time first), ticked, moved (a day earlier, later,
/// to the ideas, to a day asked for), bookings through the dialog (a flight, a stay of four nights, a night train), the
/// booking code copied (caught here: the clipboard is the user's), a ticket kept in the File vault and taken off again,
/// a trip made shorter (what was on its last days goes to the ideas), a new idea (Undo), a trip deleted with all of it and
/// brought back, search (never by the code), Ctrl+N, Esc, opened at a booking; packing — the usual list (Undo), "Tech:
/// e-reader", a group picked, packed, off the list and back, from another trip, unpack all; the budget — by kind, set,
/// over it, costs added in Money (one, the rest at once, a new one as it's saved) and Money's amount followed, a cost
/// deleted (Money keeps it), opened in Money; Today — a trip under way (its day, ticked there), one starting soon, none
/// when the tab is private, a free day; the reminder the evening before; the look. Made-up trips; no file opens.
/// </summary>
internal static partial class DebugAutomation
{
    private const string TripLisbon200 = "Lisbon in spring";
    private const string TripIdea200 = "A week in the Dolomites";
    private const string TripPast200 = "Weekend in Ghent";
    private const string TripNow200 = "Rainy Bergen";
    private const string TripPorto200 = "Porto by train";
    private const string TripKotor200 = "Kotor Bay";
    private static readonly string[] TravelNames200 =
        [TripLisbon200, TripIdea200, TripPast200, TripNow200, TripPorto200, TripKotor200, "Lisbon", "Dolomites", "Ghent", "Bergen", "Porto"];

    /// <summary>The made-up trips of these checks (their plans, bookings and packing go with them), their Money entries, their tickets.</summary>
    private static async Task TravelClean200Async()
    {
        TravelViewModel.PickFilesForTests = null;
        var store = Svc<DataStore>();
        foreach (var t in store.Run(db => db.Trips.IgnoreQueryFilters().AsEnumerable().Where(t => TravelNames200.Contains(t.Name) || TravelNames200.Contains(t.Place)).ToList()))
            await store.DeleteForGoodAsync(t);
        foreach (var e in store.Run(db => db.MoneyEntries.IgnoreQueryFilters().AsEnumerable()
                     .Where(e => TravelNames200.Any(n => (e.Note ?? "").StartsWith(n + ": ", StringComparison.Ordinal))).ToList()))
            await store.DeleteForGoodAsync(e);
        var tickets = store.Run(db => db.VaultFiles.IgnoreQueryFilters().AsEnumerable()
            .Where(f => f.Folder == "Travel" && f.FileName.StartsWith("ticket-200", StringComparison.Ordinal)).ToList());
        if (tickets.Count > 0) await Svc<FileVault>().DeleteForeverAsync(tickets);
    }

    // ===== the days, the times, the words =====

    private static void TravelMath200(StringBuilder log)
    {
        var c = CultureInfo.CurrentCulture;
        var today = new DateTime(2026, 12, 8);
        string T(int m) => TravelMath.Time(m);

        var lisbon = new Trip { Name = TripLisbon200, Place = "Lisbon", StartsOn = new DateTime(2027, 5, 12), EndsOn = new DateTime(2027, 5, 18) };
        Check(log, lisbon.Days == 7 && lisbon.LastDay == new DateTime(2027, 5, 18) && TravelMath.StateOf(lisbon, today) == TravelMath.State.Coming,
            "12 to 18 May: seven days, coming");
        var spring = TravelMath.WhenText(lisbon);
        var april = TravelMath.WhenText(new Trip { StartsOn = new DateTime(2027, 4, 30), EndsOn = new DateTime(2027, 5, 2) });
        var newYear = TravelMath.WhenText(new Trip { StartsOn = new DateTime(2026, 12, 28), EndsOn = new DateTime(2027, 1, 3) });
        var oneDay = TravelMath.WhenText(new Trip { StartsOn = new DateTime(2027, 5, 12), EndsOn = new DateTime(2027, 5, 12) });
        var idea = new Trip { Name = TripIdea200, DayCount = 5 };
        Check(log, spring == $"12–{new DateTime(2027, 5, 18).ToString("d MMM yyyy", c)} · 7 days"
                   && april == $"{new DateTime(2027, 4, 30).ToString("d MMM", c)} – {new DateTime(2027, 5, 2).ToString("d MMM yyyy", c)} · 3 days"
                   && newYear == $"{new DateTime(2026, 12, 28).ToString("d MMM yyyy", c)} – {new DateTime(2027, 1, 3).ToString("d MMM yyyy", c)} · 7 days"
                   && oneDay == $"{new DateTime(2027, 5, 12).ToString("ddd d MMM yyyy", c)} · 1 day" && TravelMath.WhenText(idea) == "5 days · no dates yet",
            $"when: {spring} · {april} · {newYear} · {oneDay} · {TravelMath.WhenText(idea)}");

        Trip From(int startIn, int days) => new() { StartsOn = today.AddDays(startIn), EndsOn = today.AddDays(startIn + days - 1) };
        var states = new[]
        {
            TravelMath.StateText(lisbon, today), TravelMath.StateText(From(1, 3), today), TravelMath.StateText(From(10, 3), today),
            TravelMath.StateText(From(-2, 7), today), TravelMath.StateText(From(0, 1), today), TravelMath.StateText(From(-3, 3), today),
            TravelMath.StateText(From(-72, 3), today), TravelMath.StateText(idea, today)
        };
        Check(log, states.SequenceEqual(["In 5 months", "Tomorrow", "In 10 days", "Day 3 of 7", "Today", "Ended yesterday", "Ended 2 months ago", "An idea — no dates yet"])
                   && TravelMath.StateOf(From(-2, 7), today) == TravelMath.State.Now && TravelMath.StateOf(From(-3, 3), today) == TravelMath.State.Past
                   && TravelMath.StateOf(idea, today) == TravelMath.State.Idea,
            "where it stands: " + string.Join(" · ", states));
        Check(log, TravelMath.Span(5) == "5 days" && TravelMath.Span(21) == "3 weeks" && TravelMath.Span(70) == "2 months" && TravelMath.Span(400) == "a year"
                   && TravelMath.Span(1100) == "3 years", "spans: 5 days, 3 weeks, 2 months, a year, 3 years");
        Check(log, TravelMath.DayTitle(lisbon, 0) == $"Day 1 · {new DateTime(2027, 5, 12).ToString("ddd d MMM", c)}" && TravelMath.DayTitle(idea, 1) == "Day 2"
                   && TravelMath.DayTitle(lisbon, TravelMath.IdeaDay) == "Ideas — not on a day yet"
                   && TravelMath.DateOf(lisbon, 6) == new DateTime(2027, 5, 18) && TravelMath.DateOf(lisbon, 7) == null && TravelMath.DateOf(idea, 0) == null
                   && TravelMath.DayOn(lisbon, new DateTime(2027, 5, 14)) == 2 && TravelMath.DayOn(lisbon, new DateTime(2027, 5, 19)) == null,
            $"a day's title and date: {TravelMath.DayTitle(lisbon, 0)} · {TravelMath.DayTitle(idea, 1)} · the ideas");
        Check(log, new Trip { DayCount = 0 }.Days == 1 && new Trip { DayCount = 99 }.Days == 60
                   && new Trip { StartsOn = new DateTime(2027, 1, 1), EndsOn = new DateTime(2028, 6, 1) }.Days == 366
                   && new Trip { StartsOn = new DateTime(2027, 1, 1) }.Days == 3 && new Trip().DisplayName == "A trip" && new Trip { Place = "Ghent" }.DisplayName == "Ghent",
            "an idea's days: 1 to 60; a trip up to a year; the name, else the place");

        // ----- times -----
        var times = new (string Text, int? Minutes)[]
        {
            ("7:40", 460), ("07.40", 460), ("740", 460), ("0740", 460), ("7", 420), ("19:05", 1145), ("7:40 pm", 1180), ("7pm", 1140), ("7 p.m.", 1140),
            ("12 am", 0), ("12 pm", 720), ("9:5", null), ("24:00", null), ("7:60", null), ("10.5", null), ("13 pm", null), ("soon", null), ("", null)
        };
        var wrongTimes = times.Where(t => TravelMath.ReadTime(t.Text) != t.Minutes).Select(t => $"{t.Text} → {TravelMath.ReadTime(t.Text)}").ToList();
        Check(log, wrongTimes.Count == 0,
            "times typed: 7:40, 07.40, 740, 7, 19:05, 7:40 pm, 7pm, 7 p.m., 12 am (midnight), 12 pm (noon); 9:5, 24:00, 7:60, 10.5, 13 pm: not times"
            + (wrongTimes.Count > 0 ? " — wrong: " + string.Join(", ", wrongTimes) : ""));
        var plans = new (string Text, int? Minutes, string Words)[]
        {
            ("09:30 Tram 28 to the castle", 570, "Tram 28 to the castle"), ("7:40 pm Fado in Alfama", 1180, "Fado in Alfama"),
            ("9 am Breakfast at the market", 540, "Breakfast at the market"), ("12 pm Lunch", 720, "Lunch"), ("7pm Dinner by the river", 1140, "Dinner by the river"),
            ("3 museums in one day", null, "3 museums in one day"), ("Tram 28", null, "Tram 28"), ("10.5 km along the coast", null, "10.5 km along the coast"),
            ("  The tile museum  ", null, "The tile museum")
        };
        var wrongPlans = plans.Where(p => TravelMath.ReadPlan(p.Text) != (p.Minutes, p.Words)).Select(p => $"{p.Text} → {TravelMath.ReadPlan(p.Text)}").ToList();
        Check(log, wrongPlans.Count == 0, "a plan typed: a time first puts it at that time (“9 am Breakfast”, “7:40 pm Fado”); “3 museums”, “Tram 28”, “10.5 km”: words"
                                         + (wrongPlans.Count > 0 ? " — wrong: " + string.Join(", ", wrongPlans) : ""));

        // ----- bookings -----
        var flight = new TripItem { Kind = TripItemKind.Flight, Day = 0, Minutes = 460, EndMinutes = 615, Title = "Flight 1335 to Lisbon", SortOrder = 1 };
        var stay = new TripItem { Kind = TripItemKind.Stay, Day = 0, EndDay = 4, Minutes = 900, Title = "Casa Azul", Place = "Rua das Flores 12", SortOrder = 2 };
        var night = new TripItem
        {
            Kind = TripItemKind.Train, Day = 5, EndDay = 6, Minutes = 1330, EndMinutes = 390, Title = "The night train to Madrid", Place = "Lisbon Oriente — Madrid", SortOrder = 3
        };
        var ferry = new TripItem { Kind = TripItemKind.Ferry, Day = 2, EndDay = 5, EndMinutes = 480, Title = "To the islands", SortOrder = 4 };
        Check(log, TravelMath.WhenText(flight) == $"{T(460)} → {T(615)}" && TravelMath.WhenText(night) == $"{T(1330)} → {T(390)} the next day"
                   && TravelMath.WhenText(stay) == $"Check-in {T(900)} · 4 nights" && TravelMath.WhenText(ferry) == $"Arrives {T(480)} on day 6"
                   && TravelMath.WhenText(new TripItem { Kind = TripItemKind.Ticket, Day = 1, Minutes = 600 }) == T(600)
                   && TravelMath.WhenText(new TripItem { Kind = TripItemKind.Stay, Day = 1, EndDay = 2 }) == "1 night" && TravelMath.WhenText(new TripItem { Kind = TripItemKind.Bus }) == "",
            $"a booking's times: {TravelMath.WhenText(flight)} · {TravelMath.WhenText(night)} · {TravelMath.WhenText(stay)} · {TravelMath.WhenText(ferry)}");

        var tram = new TripItem { Kind = TripItemKind.Plan, Day = 1, Minutes = 570, Title = "Tram 28 to the castle", SortOrder = 5 };
        var museum = new TripItem { Kind = TripItemKind.Plan, Day = 1, Title = "The tile museum", Place = "Madre de Deus", SortOrder = 6 };
        var fado = new TripItem { Kind = TripItemKind.Plan, Day = 1, Minutes = 1180, Title = "Fado in Alfama", SortOrder = 7 };
        var dinner = new TripItem { Kind = TripItemKind.Cost, Day = 1, Cost = 38.5m, Title = "Dinner by the river", SortOrder = 8 };
        var beach = new TripItem { Kind = TripItemKind.Plan, Day = TravelMath.IdeaDay, Title = "A day at the beach", SortOrder = 9 };
        var all = new[] { flight, stay, night, ferry, tram, museum, fado, dinner, beach };
        var day1 = TravelMath.LinesOn(all, 1);
        var day4 = TravelMath.LinesOn(all, 4);
        var day5 = TravelMath.LinesOn(all, 5);
        var day6 = TravelMath.LinesOn(all, 6);
        var ideas = TravelMath.LinesOn(all, TravelMath.IdeaDay);
        Check(log, day1.Select(l => l.Item).SequenceEqual([tram, fado, museum]) && day1.All(l => !l.IsEnd),
            "day 2: by time, the plan without one last; the cost isn't on the day (it's in the budget)");
        Check(log, day4.Count == 1 && day4[0].IsEnd && day4[0].Item == stay && day5.Count == 2 && day5[0].Item == ferry && day5[0].IsEnd && day5[1].Item == night && !day5[1].IsEnd
                   && day6.Count == 1 && day6[0].Item == night && day6[0].IsEnd && ideas.Count == 1 && ideas[0].Item == beach,
            "a check-out on its day, an arrival on a later day (by the time it arrives), the ideas");
        Check(log, TravelMath.LineCaption(night, false) == $"Train · arrives {T(390)} the next day · Lisbon Oriente — Madrid"
                   && TravelMath.LineCaption(night, true) == $"Train from {T(1330)} on day 6 · Lisbon Oriente — Madrid"
                   && TravelMath.LineCaption(stay, true) == "Stay · 4 nights · Rua das Flores 12" && TravelMath.LineCaption(stay, false) == "Stay · 4 nights · Rua das Flores 12"
                   && TravelMath.LineCaption(museum, false) == "Madre de Deus" && TravelMath.LineCaption(tram, false) == "",
            $"under a line: {TravelMath.LineCaption(night, false)} · {TravelMath.LineCaption(night, true)} · {TravelMath.LineCaption(stay, true)}");
        Check(log, TravelMath.FirstBooking(all) == flight && TravelMath.FirstBooking([stay, night]) == stay && TravelMath.FirstBooking([tram, night]) == null,
            "the first booking of the first day: the earliest");

        // ----- packing -----
        Check(log, TravelMath.UsualList.Count == 30 && TravelMath.UsualList.Select(u => u.Group).Distinct().SequenceEqual(TravelMath.PackGroups)
                   && TravelMath.UsualList.Select(u => u.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 30,
            "the usual list: 30 things, each once, in the six groups");
        Check(log, TravelMath.ReadPack("Tech: e-reader", "Clothes") == ("Tech", "e-reader") && TravelMath.ReadPack("tech:e-reader", "Clothes") == ("Tech", "e-reader")
                   && TravelMath.ReadPack("Note: the gate code", "Other") == ("Other", "Note: the gate code") && TravelMath.ReadPack("Swimsuit", "clothes") == ("Clothes", "Swimsuit")
                   && TravelMath.ReadPack("Swimsuit", "nonsense") == ("Other", "Swimsuit") && TravelMath.ReadPack("Tech:", "Clothes") == ("Clothes", "Tech:"),
            "packing typed: “Tech: e-reader” goes into Tech; a colon that isn't a group stays in the words; else the group picked (or Other)");
        Check(log, TravelMath.PackedText(0, 0) == "Nothing on the list yet" && TravelMath.PackedText(3, 10) == "3 of 10 packed" && TravelMath.PackedText(10, 10) == "All 10 packed"
                   && TravelMath.PackedText(1, 1) == "Packed", "packed: said");

        // ----- money -----
        Check(log, TravelMath.CostGroup(TripItemKind.Train) == "Getting there and around" && TravelMath.CostGroup(TripItemKind.Ferry) == "Getting there and around"
                   && TravelMath.CostGroup(TripItemKind.Stay) == "Stays" && TravelMath.CostGroup(TripItemKind.Ticket) == "Tickets" && TravelMath.CostGroup(TripItemKind.Cost) == "Other",
            "what a cost counts as: getting there and around, stays, tickets, other");
        var under = From(-2, 5);
        Check(log, TravelMath.MoneyDate(under, new TripItem { Kind = TripItemKind.Cost, Day = 1 }, today) == today.AddDays(-1)
                   && TravelMath.MoneyDate(under, new TripItem { Kind = TripItemKind.Cost, Day = 4 }, today) == today
                   && TravelMath.MoneyDate(under, new TripItem { Kind = TripItemKind.Cost, Day = TravelMath.IdeaDay }, today) == today
                   && TravelMath.MoneyDate(under, new TripItem { Kind = TripItemKind.Stay, Day = 1 }, today) == today,
            "Money's day: a cost on a day that has come, that day; one still to come, not on a day, or a booking (paid when booked): today");
        var categories = new List<MoneyCategory>
        {
            new() { Id = 1, Name = "Travel refunds", Kind = LedgerCategoryKind.Income },
            new() { Id = 2, Name = "Travel", IsArchived = true },
            new() { Id = 3, Name = "Groceries" },
            new() { Id = 4, Name = "Holidays & trips" }
        };
        Check(log, TravelMath.CategoryFor(categories) == 4 && TravelMath.CategoryFor(categories.Take(3)) == null,
            "Money's category: an expense one that fits (not income, not archived); none: Travel is made");

        // ----- the reminder, Today -----
        Check(log, TravelMath.RemindText(3, 10, flight) == $"Tomorrow — 7 left to pack · Flight 1335 to Lisbon at {T(460)}" && TravelMath.RemindText(10, 10, null) == "Tomorrow — all packed"
                   && TravelMath.RemindText(0, 0, null) == "It starts tomorrow" && TravelMath.RemindText(0, 0, new TripItem { Kind = TripItemKind.Stay, Title = "Casa Azul" }) == "Tomorrow — Casa Azul",
            "the evening before: " + TravelMath.RemindText(3, 10, flight));
        var soon = new Trip { Name = TripLisbon200, StartsOn = today.AddDays(5), EndsOn = today.AddDays(8) };
        Check(log, TravelMath.SoonText(soon, today, 18, 30) == $"In 5 days: {TripLisbon200} — 12 left to pack"
                   && TravelMath.SoonText(new Trip { Place = "Porto", StartsOn = today.AddDays(1), EndsOn = today.AddDays(2) }, today, 4, 4) == "Tomorrow: Porto — all packed"
                   && TravelMath.SoonText(soon, today, 0, 0) == $"In 5 days: {TripLisbon200}",
            "on Today: " + TravelMath.SoonText(soon, today, 18, 30));

        // ----- the dialogs -----
        var make = new TripDialogViewModel(null, "EUR");
        make.SaveCommand.Execute(null);
        bool noWhere = make.Error == "Where to? A place, or a name for the trip";
        make.Place = TripKotor200;
        make.EndsOn = today.AddDays(40);
        make.SaveCommand.Execute(null);
        bool noStart = make.Error?.StartsWith("On which day does it start?", StringComparison.Ordinal) == true;
        make.StartsOn = today.AddDays(45);
        make.SaveCommand.Execute(null);
        bool endsBefore = make.Error == "It ends before it starts";
        make.EndsOn = today.AddDays(45 + 400);
        make.SaveCommand.Execute(null);
        bool tooLong = make.Error == "A trip of up to a year";
        make.EndsOn = null;
        bool fromStart = make is { IsIdea: false, ShowDayCount: true, DayCountLabel: "For", ShowRemind: true };
        make.BudgetText = "lots";
        make.SaveCommand.Execute(null);
        bool badBudget = make.Error == "The budget is a number, such as 900";
        make.BudgetText = "1 200";
        make.MoreDaysCommand.Execute(null);
        make.SaveCommand.Execute(null);
        var kotor = new Trip();
        make.ApplyTo(kotor);
        Check(log, noWhere && noStart && endsBefore && tooLong && fromStart && badBudget && make.Error == null && make.Completion.IsCompleted
                   && kotor.StartsOn == today.AddDays(45) && kotor.EndsOn == today.AddDays(48) && kotor.Days == 4 && kotor.Budget == 1200m && kotor.DisplayName == TripKotor200,
            $"a trip's dialog: where to, a start for an end, ends before it starts, up to a year, the budget a number; a start and 4 days: it ends on the 4th ({kotor.EndsOn:d})");
        var someday = new TripDialogViewModel(null, "EUR") { Name = TripIdea200 };
        bool asIdea = someday is { IsIdea: true, DayCountLabel: "Days to plan", ShowRemind: false };
        for (int i = 0; i < 5; i++) someday.FewerDaysCommand.Execute(null);
        someday.SaveCommand.Execute(null);
        var dolomites = new Trip();
        someday.ApplyTo(dolomites);
        Check(log, asIdea && someday.DayCount == 1 && someday.DaysText == "day" && dolomites is { StartsOn: null, EndsOn: null, DayCount: 1, HasDates: false },
            "an idea: no dates, its days to plan (at least one)");

        var fd = new TripItemDialogViewModel(null, lisbon, TripItemKind.Flight, 0, "EUR");
        bool shown = fd is { Heading: "A flight", ShowTime: true, ShowEnd: true, ShowReference: true, ShowCost: true, TimeLabel: "Leaves at", EndLabel: "Arrives" }
                     && fd.DayChoices.Count == 8 && fd.EndDayChoices.Count == 8 && fd.DayChoice.Day == 0 && fd.EndDayChoice.Day == TripItemDialogViewModel.SameDay;
        fd.SaveCommand.Execute(null);
        bool noWhat = fd.Error == "What is it? A name, or where";
        fd.Title = "Flight 1335 to Lisbon";
        fd.TimeText = "7.40";
        fd.EndTimeText = "25:00";
        fd.SaveCommand.Execute(null);
        bool badEnd = fd.Error == "The time is like 10:15";
        fd.EndTimeText = "10:15";
        fd.DayChoice = fd.DayChoices[3];
        fd.EndDayChoice = fd.EndDayChoices.First(d => d.Day == 1);
        fd.SaveCommand.Execute(null);
        bool before = fd.Error == "It ends before it starts";
        fd.DayChoice = fd.DayChoices[0];
        fd.EndDayChoice = fd.EndDayChoices[0];
        fd.CostText = "a lot";
        fd.SaveCommand.Execute(null);
        bool badCost = fd.Error == "What it cost is a number, such as 89.90";
        fd.CostText = "";
        fd.AddToMoney = true;
        fd.SaveCommand.Execute(null);
        bool needsAmount = fd.Error == "What did it cost? Money needs an amount";
        fd.CostText = "189.90";
        fd.Reference = " X7KQ2M · seat 14C ";
        fd.SaveCommand.Execute(null);
        var made = new TripItem();
        fd.ApplyTo(made);
        Check(log, shown && noWhat && badEnd && before && badCost && needsAmount && fd.Error == null
                   && made is { Kind: TripItemKind.Flight, Day: 0, Minutes: 460, EndMinutes: 615, EndDay: null, Cost: 189.90m, Reference: "X7KQ2M · seat 14C" },
            "a booking's dialog: what it is, a time like 10:15, ends before it starts, a cost a number, Money needs an amount; saved: 07:40 → 10:15, 189.90, the code");
        var cd = new TripItemDialogViewModel(null, lisbon, TripItemKind.Cost, TravelMath.IdeaDay, "EUR");
        cd.SaveCommand.Execute(null);
        bool costWhat = cd.Error == "What was it? A word or two";
        cd.Title = "Taxi from the airport";
        cd.SaveCommand.Execute(null);
        Check(log, cd is { Heading: "A cost", ShowTime: false, ShowEnd: false, ShowReference: false } && cd.DayChoice.Day == TravelMath.IdeaDay && costWhat && cd.Error == "How much was it?",
            "a cost's dialog: what it was, how much");
        var kd = new TripItemDialogViewModel(null, lisbon, TripItemKind.Plan, 2, "EUR");
        bool asPlan = kd is { Heading: "A plan", ShowEnd: false, ShowReference: false, ShowTime: true };
        kd.SetKindCommand.Execute(kd.Kinds.First(k => k.Kind == TripItemKind.Stay));
        bool asStay = kd is { Heading: "A stay", TimeLabel: "Check-in", EndLabel: "Check-out", ShowEnd: true, ShowReference: true, PlacePlaceholder: "The address" }
                      && kd.Kinds.Count(k => k.IsOn) == 1 && kd.Kinds.First(k => k.IsOn).Kind == TripItemKind.Stay;
        kd.DayChoice = kd.DayChoices.Last();
        Check(log, asPlan && asStay && kd is { ShowTime: false, ShowEnd: false }, "a plan made a stay: its words change; not on a day yet: no time, no end");
        var paid = new TripItemDialogViewModel(made, lisbon, made.Kind, made.Day, "EUR", new MoneyEntry { Amount = 205m, Date = today });
        Check(log, paid is { IsEdit: true, Heading: "Flight", IsPaidInMoney: true, ShowCost: false, CanAddToMoney: false }
                   && paid.PaidText.StartsWith(Amounts.Exact(205m, "EUR"), StringComparison.Ordinal) && paid.PaidText.EndsWith("— in Money", StringComparison.Ordinal),
            $"paid in Money: what it cost comes from there ({paid.PaidText})");
    }

    // ===== the tab =====

    private static async Task TravelTab200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var today = DateTime.Today;
        var copied = new List<string>();
        // what would be copied is caught here: the clipboard is the user's
        SecureClipboard.Catcher = copied.Add;
        string Said() => string.Join(" | ", toasts.Toasts.Select(t => t.Message));
        bool Toast(string text) => toasts.Toasts.Any(t => t.Message == text);
        void Undo(Func<string, bool> which) => toasts.Toasts.LastOrDefault(t => which(t.Message))?.ActCommand.Execute(null);
        try
        {
            await SplitReset200(vm);
            await TravelClean200Async();
            var lisbon = new Trip
            {
                Name = TripLisbon200, Place = "Lisbon", With = "Mara and Teo", StartsOn = today.AddDays(23), EndsOn = today.AddDays(29), Color = "sky",
                Notes = "Ask about the tram pass."
            };
            var dolomites = new Trip { Name = TripIdea200, Place = "Dolomites", DayCount = 5, Color = "green" };
            var ghent = new Trip { Name = TripPast200, Place = "Ghent", StartsOn = today.AddDays(-72), EndsOn = today.AddDays(-70), Color = "amber" };
            foreach (var t in new[] { lisbon, dolomites, ghent }) await store.AddAsync(t);

            var page = await PageAsync<TravelViewModel>(vm, "Travel", lisbon.Id);
            await Until(() => page.Selected?.Id == lisbon.Id && page.Days.Count == 8, 80);
            Check(log, page.Show == "coming" && page.Trips.Count == 1 && page.ComingCount == 1 && page.IdeasCount == 1 && page.PastCount == 1
                       && page.Caption == "3 trips · the next in 23 days",
                $"three lists: coming {page.ComingCount}, ideas {page.IdeasCount}, past {page.PastCount}; “{page.Caption}”");
            Check(log, page.Subtitle == "Lisbon · with Mara and Teo" && page.StateText == "In 23 days" && page.WhenText == TravelMath.WhenText(lisbon) && page.HasNotes
                       && page.Days.Count == 8 && page.Days[0].Title == TravelMath.DayTitle(lisbon, 0) && page.Days[7].IsIdeas && page.Days.All(d => d.IsEmpty),
                $"the trip: {page.Subtitle} — {page.WhenText} — {page.StateText}; seven days and the ideas");

            page.SetShowCommand.Execute("ideas");
            await Until(() => page.Selected?.Id == dolomites.Id && page.Days.Count == 6, 50);
            Check(log, page.Trips.Count == 1 && page.Selected?.Id == dolomites.Id && page.Days.Count == 6 && page.Days[1].Title == "Day 2"
                       && page.StateText == "An idea — no dates yet" && page.WhenText == "5 days · no dates yet",
                $"the ideas: {page.Selected?.DisplayName} — {page.WhenText}, five days to plan without dates");
            page.SetShowCommand.Execute("past");
            await Until(() => page.Selected?.Id == ghent.Id, 50);
            Check(log, page.Trips.Count == 1 && page.Selected?.SideText == "Ended 2 months ago · Ghent", $"the past ones: {page.Selected?.SideText}");
            page.SetShowCommand.Execute("coming");
            await Until(() => page.Selected?.Id == lisbon.Id && page.Days.Count == 8, 50);
            var trip = page.Selected!;

            // ----- plans typed into a day -----
            TripDayView Day(int d) => page.Days.First(x => x.Day == d);
            TripLine? Line(int d, string title) => page.Days.FirstOrDefault(x => x.Day == d)?.Lines.FirstOrDefault(l => !l.IsEnd && l.Item.DisplayTitle == title);
            Day(1).NewPlan = "09:30 Tram 28 to the castle";
            await page.AddPlanCommand.ExecuteAsync(Day(1));
            Day(1).NewPlan = "The tile museum";
            await page.AddPlanCommand.ExecuteAsync(Day(1));
            Day(1).NewPlan = "7:40 pm Fado in Alfama";
            await page.AddPlanCommand.ExecuteAsync(Day(1));
            Day(TravelMath.IdeaDay).NewPlan = "Sintra day trip";
            await page.AddPlanCommand.ExecuteAsync(Day(TravelMath.IdeaDay));
            var titles = Day(1).Lines.Select(l => $"{l.Time} {l.Text}".Trim()).ToList();
            Check(log, titles.SequenceEqual([$"{TravelMath.Time(570)} Tram 28 to the castle", $"{TravelMath.Time(1180)} Fado in Alfama", "The tile museum"])
                       && Day(1).NewPlan == "" && Day(TravelMath.IdeaDay).Lines.Count == 1 && store.Run(db => db.TripItems.Count(i => i.TripId == trip.Id)) == 4,
                "plans typed into day 2 — a time first puts it at that time, the one without one last: " + string.Join(" · ", titles));

            await page.ToggleDoneCommand.ExecuteAsync(Line(1, "Tram 28 to the castle"));
            Check(log, Line(1, "Tram 28 to the castle")?.Item.IsDone == true && Day(1).Caption == "1 of 3 done" && page.DaysCaption == "3 plans · 1 done"
                       && store.Run(db => db.TripItems.AsEnumerable().Any(i => i.TripId == trip.Id && i.Title == "Tram 28 to the castle" && i.IsDone)),
                $"ticked off: {Day(1).Caption}; {page.DaysCaption}");

            await page.LaterCommand.ExecuteAsync(Line(1, "The tile museum"));
            bool later = Line(2, "The tile museum") != null && Line(1, "The tile museum") == null;
            await page.EarlierCommand.ExecuteAsync(Line(2, "The tile museum"));
            bool earlier = Line(1, "The tile museum") != null && Line(2, "The tile museum") == null;
            await page.ToIdeasCommand.ExecuteAsync(Line(1, "Fado in Alfama"));
            var inIdeas = Line(TravelMath.IdeaDay, "Fado in Alfama");
            Check(log, later && earlier && inIdeas is { CanEarlier: false, CanLater: false, CanToIdeas: false } && inIdeas.Item.Minutes == 1180,
                "a day later, a day earlier, to the ideas (its time kept)");
            var moving = page.ToDayCommand.ExecuteAsync(inIdeas);
            var ask = await Dialog1411<PromptDialogViewModel>();
            if (ask != null)
            {
                ask.Value = "9";
                ask.ConfirmCommand.Execute(null);
            }
            await moving;
            bool notADay = Toast("A day from 1 to 7") && Line(TravelMath.IdeaDay, "Fado in Alfama") != null;
            moving = page.ToDayCommand.ExecuteAsync(Line(TravelMath.IdeaDay, "Fado in Alfama"));
            ask = await Dialog1411<PromptDialogViewModel>();
            if (ask != null)
            {
                ask.Value = "3";
                ask.ConfirmCommand.Execute(null);
            }
            await moving;
            Check(log, notADay && Line(2, "Fado in Alfama")?.Item.Day == 2, "to a day asked for: 9 isn't one of its days (said); then day 3");

            // ----- bookings through the dialog -----
            page.SetTabCommand.Execute("bookings");
            var adding = page.NewBookingCommand.ExecuteAsync("Flight");
            var fd = await Dialog1411<TripItemDialogViewModel>();
            if (fd != null)
            {
                fd.Title = "Flight 1335 to Lisbon";
                fd.Place = "Sofia — Lisbon";
                fd.TimeText = "7.40";
                fd.EndTimeText = "10:15";
                fd.Reference = "X7KQ2M · seat 14C";
                fd.CostText = "189.90";
                fd.SaveCommand.Execute(null);
            }
            await adding;
            var flight = store.Run(db => db.TripItems.FirstOrDefault(i => i.TripId == trip.Id && i.Kind == TripItemKind.Flight));
            Check(log, flight is { Day: 0, Minutes: 460, EndMinutes: 615, Cost: 189.90m } && page.Bookings.Count == 1
                       && page.Bookings[0].When == $"{TravelMath.DayTitle(trip, 0)} · {TravelMath.Time(460)} → {TravelMath.Time(615)}"
                       && Line(0, "Flight 1335 to Lisbon")?.Caption == $"Flight · arrives {TravelMath.Time(615)} · Sofia — Lisbon",
                $"a flight on day 1: {page.Bookings.FirstOrDefault()?.When}; on its day: {Line(0, "Flight 1335 to Lisbon")?.Caption}");

            adding = page.NewBookingCommand.ExecuteAsync("Stay");
            var sd = await Dialog1411<TripItemDialogViewModel>();
            bool stayWords = sd is { Heading: "A stay", TimeLabel: "Check-in", EndLabel: "Check-out" };
            if (sd != null)
            {
                sd.Title = "Casa Azul";
                sd.Place = "Rua das Flores 12";
                sd.TimeText = "15:00";
                sd.EndDayChoice = sd.EndDayChoices.First(d => d.Day == 4);
                sd.CostText = "420";
                sd.SaveCommand.Execute(null);
            }
            await adding;
            var checkout = page.Days.First(d => d.Day == 4).Lines.FirstOrDefault(l => l.IsEnd);
            Check(log, stayWords && checkout?.Text == "Check out — Casa Azul" && checkout?.CanMove == false && checkout?.CanTick == false
                       && page.Bookings.Any(b => b.When.EndsWith($"Check-in {TravelMath.Time(900)} · 4 nights", StringComparison.Ordinal)),
                $"a stay of four nights: its check-out on day 5 ({checkout?.Text} — {checkout?.Caption})");

            adding = page.NewBookingCommand.ExecuteAsync("Train");
            var td = await Dialog1411<TripItemDialogViewModel>();
            string? trainError = null;
            if (td != null)
            {
                td.Title = "The night train to Madrid";
                td.Place = "Lisbon Oriente — Madrid";
                td.DayChoice = td.DayChoices.First(d => d.Day == 5);
                td.TimeText = "22:10";
                td.EndDayChoice = td.EndDayChoices.First(d => d.Day == 2);
                td.EndTimeText = "6:30";
                td.SaveCommand.Execute(null);
                trainError = td.Error;
                td.EndDayChoice = td.EndDayChoices.First(d => d.Day == 6);
                td.SaveCommand.Execute(null);
            }
            await adding;
            var arrives = page.Days.First(d => d.Day == 6).Lines.FirstOrDefault(l => l.IsEnd);
            var night = store.Run(db => db.TripItems.FirstOrDefault(i => i.TripId == trip.Id && i.Kind == TripItemKind.Train));
            Check(log, trainError == "It ends before it starts" && night is { Day: 5, EndDay: 6, Minutes: 1330, EndMinutes: 390 }
                       && arrives?.Text == "Arrives — The night train to Madrid" && arrives?.Time == TravelMath.Time(390) && page.Bookings.Count == 3,
                $"a night train: ending before it starts is said; arriving the next day — {arrives?.Caption}");

            // ----- the booking code, a ticket -----
            TripBookingRow FlightRow() => page.Bookings.First(b => b.Item.Kind == TripItemKind.Flight);
            page.CopyReferenceCommand.Execute(FlightRow().Item);
            Check(log, copied.LastOrDefault() == "X7KQ2M · seat 14C" && Toast("The booking code is copied"), "the booking code copied (caught here — never on the clipboard)");

            var png = ReceiptPng200(dir, "ticket-200-flight.png", "Flight 1335 · Sofia — Lisbon · seat 14C · X7KQ2M");
            TravelViewModel.PickFilesForTests = () => [png];
            await page.AttachFileCommand.ExecuteAsync(FlightRow().Item);
            var kept = FlightRow().Files.FirstOrDefault();
            int keptId = kept?.Id ?? 0;
            var inVault = store.Run(db => db.VaultFiles.FirstOrDefault(f => f.Id == keptId));
            Check(log, kept != null && inVault?.Folder == "Travel" && Toast("Kept in the File vault (folder Travel)") && page.BookingsCaption == "3 bookings · 1 with tickets",
                $"a ticket kept in the File vault, folder Travel ({kept?.Name}); {page.BookingsCaption}");
            await page.AttachFileCommand.ExecuteAsync(FlightRow().Item);
            Check(log, FlightRow().Files.Count == 1, "the same ticket again: still one");
            await page.RemoveFileCommand.ExecuteAsync(FlightRow().Files[0]);
            bool takenOff = !FlightRow().HasFiles && store.Run(db => db.VaultFiles.Any(f => f.Id == keptId));
            Undo(m => m.Contains("isn't with the booking any more", StringComparison.Ordinal));
            await Until(() => FlightRow().HasFiles, 40);
            Check(log, takenOff && FlightRow().HasFiles, "taken off the booking (it stays in the File vault); Undo: back");
            page.OpenFileCommand.Execute(FlightRow().Files[0]);
            await Until(() => vm.Shell!.GetPage<FilesViewModel>("Files")?.Selected?.Id == keptId, 100);
            Check(log, vm.Shell!.CurrentPage is FilesViewModel && vm.Shell.GetPage<FilesViewModel>("Files")?.Selected?.Id == keptId, "the ticket opens in the File vault");

            page = await PageAsync<TravelViewModel>(vm, "Travel", trip.Id);
            await Until(() => page.Selected?.Id == trip.Id && page.Days.Count == 8, 50);
            trip = page.Selected!;

            // ----- shorter, and back -----
            var editing = page.EditCommand.ExecuteAsync(trip);
            var ed = await Dialog1411<TripDialogViewModel>();
            if (ed != null)
            {
                ed.EndsOn = trip.StartsOn!.Value.AddDays(3);
                ed.SaveCommand.Execute(null);
            }
            await editing;
            var stayNow = store.Run(db => db.TripItems.FirstOrDefault(i => i.TripId == trip.Id && i.Kind == TripItemKind.Stay));
            Check(log, trip.Days == 4 && page.Days.Count == 5 && Line(TravelMath.IdeaDay, "The night train to Madrid") != null && stayNow?.EndDay == 3
                       && page.Days.First(d => d.Day == 3).Lines.Any(l => l.IsEnd && l.Item.Kind == TripItemKind.Stay)
                       && Toast("One thing was on a day it hasn't any more — it's with the ideas now"),
                "four days now: the night train (day 6) went to the ideas (said), the stay checks out on the last day");
            editing = page.EditCommand.ExecuteAsync(trip);
            ed = await Dialog1411<TripDialogViewModel>();
            if (ed != null)
            {
                ed.EndsOn = trip.StartsOn!.Value.AddDays(6);
                ed.SaveCommand.Execute(null);
            }
            await editing;
            Check(log, trip.Days == 7 && page.Days.Count == 8 && Line(TravelMath.IdeaDay, "The night train to Madrid") != null, "seven days again (what went to the ideas stays there)");

            // ----- a new idea, and Undo -----
            var making = page.New();
            var nd = await Dialog1411<TripDialogViewModel>();
            string? noWhere = null;
            if (nd != null)
            {
                nd.SaveCommand.Execute(null);
                noWhere = nd.Error;
                nd.Place = TripKotor200;
                nd.MoreDaysCommand.Execute(null);
                nd.SaveCommand.Execute(null);
            }
            await making;
            int kotorId = page.Selected?.Id ?? 0;
            Check(log, noWhere == "Where to? A place, or a name for the trip" && page.Show == "ideas" && page.Selected?.DisplayName == TripKotor200 && page.Selected?.Days == 4
                       && page.IdeasCount == 2 && Toast($"{TripKotor200} — kept"),
                $"a new idea: {page.Selected?.DisplayName}, {page.WhenText}");
            Undo(m => m.StartsWith($"{TripKotor200} — kept", StringComparison.Ordinal));
            await Until(() => page.IdeasCount == 1 && !store.Run(db => db.Trips.Any(t => t.Id == kotorId)), 40);
            Check(log, page.IdeasCount == 1 && !store.Run(db => db.Trips.Any(t => t.Id == kotorId)), "Undo: it's gone");

            // ----- deleted with all of it, and back -----
            page = await PageAsync<TravelViewModel>(vm, "Travel", trip.Id);
            await Until(() => page.Selected?.Id == trip.Id && page.Days.Count == 8, 50);
            int tripId = trip.Id;
            int itemsBefore = store.Run(db => db.TripItems.Count(i => i.TripId == tripId));
            await page.DeleteCommand.ExecuteAsync(page.Selected);
            bool gone = !store.Run(db => db.Trips.Any(t => t.Id == tripId)) && store.Run(db => db.TripItems.Count(i => i.TripId == tripId)) == 0 && page.ComingCount == 0
                        && Toast($"{TripLisbon200} deleted");
            Undo(m => m.StartsWith($"{TripLisbon200} deleted", StringComparison.Ordinal));
            await Until(() => store.Run(db => db.Trips.Any(t => t.Id == tripId)) && page.Selected?.Id == tripId && page.Days.Count == 8, 60);
            int itemsAfter = store.Run(db => db.TripItems.Count(i => i.TripId == tripId));
            Check(log, gone && itemsBefore == 7 && itemsAfter == itemsBefore && page.Selected?.Id == tripId,
                $"deleted with its {itemsBefore} plans and bookings (Recently deleted); Undo: all of it back ({itemsAfter})");
            trip = page.Selected ?? trip;

            // ----- search, opened at a booking -----
            var index = await Svc<SearchService>().BuildIndexAsync();
            var byWith = SearchService.Filter(index, "Mara");
            var byCode = SearchService.Filter(index, "X7KQ2M");
            var byPlan = SearchService.Filter(index, "castle").FirstOrDefault(r => r.Page == "Travel");
            Check(log, byWith.Any(r => r.Kind == "Trip" && r.Page == "Travel" && r.Parameter is int id && id == tripId) && !byCode.Any(r => r.Page == "Travel")
                       && byPlan is { Kind: "Trip plan", Parameter: string p } && p.StartsWith("item:", StringComparison.Ordinal),
                $"search: the trip by who's coming, a plan by its words ({byPlan?.Kind}: {byPlan?.Title} — {byPlan?.Subtitle}); never by the booking code");
            int flightId = store.Run(db => db.TripItems.Where(i => i.TripId == tripId && i.Kind == TripItemKind.Flight).Select(i => i.Id).First());
            page.SetTabCommand.Execute("days");
            page.SetShowCommand.Execute("past");
            page = await PageAsync<TravelViewModel>(vm, "Travel", "item:" + flightId);
            await Until(() => page.Selected?.Id == tripId && page.Tab == "bookings", 50);
            Check(log, page.Selected?.Id == tripId && page.Tab == "bookings" && page.Show == "coming", "opened at a booking (search, the bin): its trip, on Bookings");

            // ----- Ctrl+N, Esc -----
            page.OnNewShortcut();
            var ctrlN = await Dialog1411<TripDialogViewModel>();
            Check(log, ctrlN is { IsEdit: false, Heading: "A new trip" }, "Ctrl+N: a new trip");
            ctrlN?.Cancel();
            await Task.Delay(300);
            bool esc1 = page.OnEscape();
            bool esc2 = page.OnEscape();
            Check(log, esc1 && !esc2 && page.Selected == null && page.ShowPickHint, "Esc: the trip closes; again: nothing left to close");
            log.AppendLine("  said: " + Said());
        }
        finally
        {
            SecureClipboard.Catcher = null;
            TravelViewModel.PickFilesForTests = null;
            foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
        }
    }

    // ===== packing =====

    private static async Task TravelPack200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var today = DateTime.Today;
        bool Toast(string text) => toasts.Toasts.Any(t => t.Message == text);
        void Undo(string start) => toasts.Toasts.LastOrDefault(t => t.Message.StartsWith(start, StringComparison.Ordinal))?.ActCommand.Execute(null);
        try
        {
            await SplitReset200(vm);
            await TravelClean200Async();
            var lisbon = new Trip { Name = TripLisbon200, Place = "Lisbon", StartsOn = today.AddDays(23), EndsOn = today.AddDays(29) };
            var ghent = new Trip { Name = TripPast200, Place = "Ghent", StartsOn = today.AddDays(-72), EndsOn = today.AddDays(-70) };
            await store.AddAsync(lisbon);
            await store.AddAsync(ghent);
            await store.AddRangeAsync(new List<TripPack>
            {
                new() { TripId = ghent.Id, Text = "Passport or ID card", Group = "Documents", IsPacked = true, SortOrder = 1 },
                new() { TripId = ghent.Id, Text = "Rain boots", Group = "Clothes", IsPacked = true, SortOrder = 2 },
                new() { TripId = ghent.Id, Text = "camera", Group = "Tech", SortOrder = 3 }
            });

            var page = await PageAsync<TravelViewModel>(vm, "Travel", lisbon.Id);
            await Until(() => page.Selected?.Id == lisbon.Id && page.Days.Count == 8, 60);
            page.SetTabCommand.Execute("packing");
            Check(log, !page.HasPacking && page.PackedText == "Nothing on the list yet", "nothing to pack yet");

            await page.StartFromUsualCommand.ExecuteAsync(null);
            Check(log, page.PackGroups.Count == 6 && page.PackGroups.Sum(g => g.Items.Count) == 30 && page.PackedText == "0 of 30 packed" && Toast("30 things from the usual list"),
                $"the usual list: {page.PackedText}, in {page.PackGroups.Count} groups");
            Undo("30 things from the usual list");
            await Until(() => !page.HasPacking, 40);
            Check(log, !page.HasPacking && store.Run(db => db.TripPacks.Count(p => p.TripId == lisbon.Id)) == 0, "Undo: nothing again");

            await page.StartFromUsualCommand.ExecuteAsync(null);
            page.NewPack = "Tech: e-reader";
            await page.AddPackCommand.ExecuteAsync(null);
            page.NewPackGroup = "Health";
            page.NewPack = "Seasickness tablets";
            await page.AddPackCommand.ExecuteAsync(null);
            TripPackGroup? Group(string name) => page.PackGroups.FirstOrDefault(g => g.Name == name);
            Check(log, Group("Tech")?.Items.LastOrDefault()?.Text == "e-reader" && Group("Health")?.Items.LastOrDefault()?.Text == "Seasickness tablets" && page.NewPack == ""
                       && page.PackedText == "0 of 32 packed",
                $"“Tech: e-reader” into Tech; the group picked (Health); {page.PackedText}");

            await page.TogglePackedCommand.ExecuteAsync(Group("Documents")!.Items[0]);
            await page.TogglePackedCommand.ExecuteAsync(Group("Clothes")!.Items[0]);
            Check(log, page.PackedText == "2 of 32 packed" && Group("Documents")?.Caption == "1 of 5" && Math.Abs(page.PackProgress - 6.25) < 0.01
                       && store.Run(db => db.TripPacks.Count(p => p.TripId == lisbon.Id && p.IsPacked)) == 2,
                $"packed: {page.PackedText}; Documents {Group("Documents")?.Caption}");

            await page.DeletePackCommand.ExecuteAsync(Group("Health")!.Items.Last());
            bool off = page.PackedText == "2 of 31 packed" && Toast("Seasickness tablets is off the list");
            Undo("Seasickness tablets is off the list");
            await Until(() => page.PackedText == "2 of 32 packed", 40);
            Check(log, off && Group("Health")?.Items.Any(p => p.Text == "Seasickness tablets") == true, "off the list; Undo: back");

            var picking = page.StartFromTripCommand.ExecuteAsync(null);
            var pick = await Dialog1411<PickDialogViewModel>();
            var option = pick?.Options.FirstOrDefault(o => o.Title == TripPast200);
            Check(log, pick?.Options.Count == 1 && option?.Subtitle.StartsWith("3 things", StringComparison.Ordinal) == true, $"from another trip: {option?.Title} — {option?.Subtitle}");
            if (option != null) pick!.PickCommand.Execute(option);
            else pick?.Cancel();
            await picking;
            Check(log, Toast($"2 things from {TripPast200}") && Group("Clothes")?.Items.Any(p => p.Text == "Rain boots" && !p.IsPacked) == true
                       && Group("Tech")?.Items.Any(p => p.Text == "camera") == true && page.PackedText == "2 of 34 packed",
                $"its list came over, unpacked, without what's here already (the passport): {page.PackedText}");

            await page.StartFromUsualCommand.ExecuteAsync(null);
            Check(log, Toast("All of it is on the list already") && page.PackedText == "2 of 34 packed", "the usual list again: all of it is on the list already");

            await page.UnpackAllCommand.ExecuteAsync(null);
            bool unpacked = page.PackedText == "0 of 34 packed" && Toast("2 things unpacked");
            Undo("2 things unpacked");
            await Until(() => page.PackedText == "2 of 34 packed", 40);
            Check(log, unpacked && page.PackedText == "2 of 34 packed" && store.Run(db => db.TripPacks.Count(p => p.TripId == lisbon.Id && p.IsPacked)) == 2,
                "unpack all (home again); Undo: packed again");
        }
        finally
        {
            foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
        }
    }

    // ===== the budget, Money =====

    private static async Task TravelMoney200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var dialogs = Svc<DialogService>();
        var today = DateTime.Today;
        string cur = Svc<SettingsService>().Current.Currency;
        string Cash(decimal d) => Amounts.Exact(d, cur);
        bool Toast(string text) => toasts.Toasts.Any(t => t.Message == text);
        async Task Budget(TravelViewModel page, string answer)
        {
            var asking = page.EditBudgetCommand.ExecuteAsync(null);
            var ask = await Dialog1411<PromptDialogViewModel>();
            if (ask != null)
            {
                ask.Value = answer;
                ask.ConfirmCommand.Execute(null);
            }
            await asking;
        }
        try
        {
            await SplitReset200(vm);
            await TravelClean200Async();
            await Svc<Ledger>().SeedAsync();
            var lisbon = new Trip { Name = TripLisbon200, Place = "Lisbon", StartsOn = today.AddDays(23), EndsOn = today.AddDays(29) };
            await store.AddAsync(lisbon);
            var flight = new TripItem { TripId = lisbon.Id, Kind = TripItemKind.Flight, Day = 0, Minutes = 460, EndMinutes = 615, Title = "Flight 1335 to Lisbon", Cost = 189.90m, SortOrder = 1 };
            var stay = new TripItem { TripId = lisbon.Id, Kind = TripItemKind.Stay, Day = 0, EndDay = 4, Minutes = 900, Title = "Casa Azul", Cost = 420m, SortOrder = 2 };
            var dinner = new TripItem { TripId = lisbon.Id, Kind = TripItemKind.Cost, Day = 1, Title = "Dinner by the river", Cost = 38.50m, SortOrder = 3 };
            var aquarium = new TripItem { TripId = lisbon.Id, Kind = TripItemKind.Ticket, Day = 2, Minutes = 600, Title = "The aquarium", Cost = 22m, SortOrder = 4 };
            var walk = new TripItem { TripId = lisbon.Id, Kind = TripItemKind.Plan, Day = 2, Title = "Belém by the river", SortOrder = 5 };
            foreach (var i in new[] { flight, stay, dinner, aquarium, walk }) await store.AddAsync(i);

            var page = await PageAsync<TravelViewModel>(vm, "Travel", lisbon.Id);
            await Until(() => page.Selected?.Id == lisbon.Id && page.Costs.Count == 4, 60);
            page.SetTabCommand.Execute("budget");
            var groups = page.CostGroupRows.Select(g => $"{g.Name} {g.AmountText}").ToList();
            Check(log, page.Costs.Count == 4 && page.SpentText == Cash(670.40m) + " spent" && page.BudgetText == "No budget set" && !page.HasBudget
                       && groups.SequenceEqual([$"Getting there and around {Cash(189.90m)}", $"Stays {Cash(420m)}", $"Tickets {Cash(22m)}", $"Other {Cash(38.50m)}"])
                       && page.CostGroupRows.First(g => g.Name == "Stays").Share == 1 && page.CanAddAllToMoney,
                $"the budget: {page.SpentText} — " + string.Join(" · ", groups));

            await Budget(page, "a lot");
            bool badBudget = Toast("The budget is a number, such as 900") && !page.HasBudget;
            await Budget(page, "900");
            Check(log, badBudget && page.HasBudget && page.BudgetText == $"Of {Cash(900)} — {Cash(229.60m)} left" && Math.Abs(page.BudgetProgress - 74.49) < 0.01 && !page.IsOverBudget
                       && store.Run(db => db.Trips.First(t => t.Id == lisbon.Id).Budget) == 900m,
                $"a budget: “a lot” isn't a number (said); 900 — {page.BudgetText}");

            await page.AddToMoneyCommand.ExecuteAsync(page.Costs.First(c => c.Item.Id == flight.Id));
            var flightNow = store.Run(db => db.TripItems.First(i => i.Id == flight.Id));
            var entry = flightNow.MoneyEntryId is int eid ? store.Run(db => db.MoneyEntries.FirstOrDefault(e => e.Id == eid)) : null;
            var category = entry?.CategoryId is int cid ? store.Run(db => db.MoneyCategories.FirstOrDefault(c => c.Id == cid)) : null;
            var flightRow = page.Costs.FirstOrDefault(c => c.Item.Id == flight.Id);
            Check(log, entry is { Direction: EntryDirection.Expense } && entry.Amount == 189.90m && entry.Date == today && entry.Note == $"{TripLisbon200}: Flight 1335 to Lisbon"
                       && category?.Name.Contains("Travel", StringComparison.OrdinalIgnoreCase) == true && Toast("Added in Money")
                       && flightRow is { InMoney: true, CanAddToMoney: false } && flightRow.Caption.EndsWith("in Money", StringComparison.Ordinal),
                $"added in Money: “{entry?.Note}”, {entry?.Amount}, under {category?.Name}, on {entry?.Date:d}");

            if (entry != null)
            {
                entry.Amount = 205m;
                entry.Touch();
                await store.UpdateAsync(entry);
                // as Money's own change says it
                Svc<Ledger>().NotifyChanged();
            }
            await page.RefreshInPlaceAsync();
            await Until(() => page.Costs.FirstOrDefault(c => c.Item.Id == flight.Id)?.Amount == 205m, 40);
            Check(log, page.Costs.FirstOrDefault(c => c.Item.Id == flight.Id)?.Amount == 205m && page.SpentText == Cash(685.50m) + " spent",
                $"changed in Money (205): the budget follows — {page.SpentText}");

            await page.AddAllToMoneyCommand.ExecuteAsync(null);
            int inMoney = store.Run(db => db.TripItems.Count(i => i.TripId == lisbon.Id && i.MoneyEntryId != null));
            Check(log, Toast("3 costs added in Money") && inMoney == 4 && page.Costs.All(c => c.InMoney) && !page.CanAddAllToMoney,
                $"the rest added in Money at once ({inMoney} of {page.Costs.Count})");

            await Budget(page, "600");
            Check(log, page.IsOverBudget && page.BudgetText == $"{Cash(85.50m)} over the {Cash(600)}" && page.BudgetProgress == 100, $"over the budget: {page.BudgetText}");

            var costing = page.NewCostCommand.ExecuteAsync(null);
            var cd = await Dialog1411<TripItemDialogViewModel>();
            string? howMuch = null;
            if (cd != null)
            {
                cd.Title = "Taxi from the airport";
                cd.AddToMoney = true;
                cd.SaveCommand.Execute(null);
                howMuch = cd.Error;
                cd.CostText = "31";
                cd.SaveCommand.Execute(null);
            }
            await costing;
            var taxi = store.Run(db => db.TripItems.AsEnumerable().FirstOrDefault(i => i.TripId == lisbon.Id && i.Title == "Taxi from the airport"));
            Check(log, howMuch == "How much was it?" && taxi is { Kind: TripItemKind.Cost, Day: TravelMath.IdeaDay, MoneyEntryId: not null } && page.Costs.Count == 5,
                "a cost (not on a day: the trip hasn't begun) — how much is asked; added in Money as it's saved");

            int taxiEntry = taxi?.MoneyEntryId ?? 0;
            await page.DeleteItemCommand.ExecuteAsync(page.Costs.First(c => c.Item.Title == "Taxi from the airport").Item);
            Check(log, Toast("Taxi from the airport deleted — Money keeps what it cost") && store.Run(db => db.MoneyEntries.Any(e => e.Id == taxiEntry)) && page.Costs.Count == 4,
                "a cost deleted: Money keeps what it cost (said, with Undo)");

            page.OpenInMoneyCommand.Execute(page.Costs.First(c => c.Item.Id == flight.Id));
            // Money reads everything first (more, the longer the run): up to 10 seconds for its entry
            await Until(() => dialogs.Dialogs.OfType<EntryDialogViewModel>().Any(d => !d.IsClosing), 100);
            var money = await Dialog1411<EntryDialogViewModel>();
            Check(log, money is { IsEdit: true } && money.AmountText.StartsWith("205", StringComparison.Ordinal), $"Open in Money: the entry ({money?.AmountText})");
            money?.Cancel();
        }
        finally
        {
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
        }
    }

    // ===== Today =====

    private static async Task TravelToday200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var settings = Svc<SettingsService>().Current;
        var today = DateTime.Today;
        bool showBefore = settings.ShowPrivate;
        var tabsBefore = settings.PrivateTabs;
        try
        {
            await SplitReset200(vm);
            await TravelClean200Async();
            var bergen = new Trip { Name = TripNow200, Place = "Bergen", StartsOn = today.AddDays(-2), EndsOn = today.AddDays(2), Color = "teal" };
            var porto = new Trip { Name = TripPorto200, Place = "Porto", StartsOn = today.AddDays(3), EndsOn = today.AddDays(4), Color = "amber" };
            var lisbon = new Trip { Name = TripLisbon200, Place = "Lisbon", StartsOn = today.AddDays(23), EndsOn = today.AddDays(29) };
            foreach (var t in new[] { bergen, porto, lisbon }) await store.AddAsync(t);
            var market = new TripItem { TripId = bergen.Id, Kind = TripItemKind.Plan, Day = 2, Minutes = 600, Title = "The fish market", SortOrder = 1 };
            var walk = new TripItem { TripId = bergen.Id, Kind = TripItemKind.Plan, Day = 2, Title = "A walk through Bryggen", SortOrder = 2 };
            var train = new TripItem
            {
                TripId = bergen.Id, Kind = TripItemKind.Train, Day = 1, Minutes = 1350, EndDay = 2, EndMinutes = 480, Title = "The night train from Oslo", SortOrder = 3
            };
            var hill = new TripItem { TripId = bergen.Id, Kind = TripItemKind.Plan, Day = 3, Title = "Up the hill by the funicular", SortOrder = 4 };
            foreach (var i in new[] { market, walk, train, hill }) await store.AddAsync(i);
            await store.AddRangeAsync(new List<TripPack>
            {
                new() { TripId = porto.Id, Text = "Passport or ID card", Group = "Documents", IsPacked = true },
                new() { TripId = porto.Id, Text = "A rain jacket", Group = "Clothes" },
                new() { TripId = porto.Id, Text = "Phone charger", Group = "Tech" },
                new() { TripId = porto.Id, Text = "A book", Group = "Other" }
            });

            var page = await PageAsync<TodayViewModel>(vm, "Today", today);
            await Until(() => page.HasTripNow && page.TripLines.Count == 3 && page.TripsSoon.Count == 1, 60);
            var lines = page.TripLines.Select(l => $"{l.Time} {l.Text}".Trim()).ToList();
            Check(log, page.TravelTitle == TripNow200 && page.TravelCaption == "Day 3 of 5"
                       && lines.SequenceEqual([$"{TravelMath.Time(480)} Arrives — The night train from Oslo", $"{TravelMath.Time(600)} The fish market", "A walk through Bryggen"]),
                $"Today, a trip under way: {page.TravelTitle} — {page.TravelCaption}: " + string.Join(" · ", lines));
            Check(log, page.TripsSoon.Select(s => s.Text).SequenceEqual([$"In 3 days: {TripPorto200} — 3 left to pack"]),
                "… and one starting within the week (Lisbon, in 23 days, isn't): " + string.Join(" | ", page.TripsSoon.Select(s => s.Text)));
            await page.TickTripPlanCommand.ExecuteAsync(page.TripLines.First(l => l.Item.Id == market.Id));
            Check(log, store.Run(db => db.TripItems.First(i => i.Id == market.Id).IsDone), "ticked off on Today: done on the trip too");

            settings.ShowPrivate = false;
            settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(tabsBefore).Append("Travel"));
            await Task.Delay(500);
            await page.RefreshInPlaceAsync();
            await Until(() => !page.HasTravel, 40);
            Check(log, !page.HasTravel && PrivacyState.IsTabHidden("Travel"), "Travel a private tab, private things hidden: not on Today");
            settings.PrivateTabs = tabsBefore;
            settings.ShowPrivate = showBefore;
            await Task.Delay(500);
            await page.RefreshInPlaceAsync();
            await Until(() => page.HasTripNow, 40);
            Check(log, page.HasTripNow && page.TripLines.Count == 3, "shown again");

            // nothing on the day: a free one
            foreach (var i in store.Run(db => db.TripItems.Where(i => i.TripId == bergen.Id && i.Day == 2).ToList()))
            {
                i.Day = 3;
                await store.UpdateAsync(i);
            }
            var arriving = store.Run(db => db.TripItems.First(i => i.Id == train.Id));
            arriving.EndDay = 3;
            await store.UpdateAsync(arriving);
            await page.RefreshInPlaceAsync();
            await Until(() => page.IsFreeTripDay, 40);
            Check(log, page.IsFreeTripDay && page.TripLines.Count == 0 && page.HasTravel, "nothing on the day: a free one (said)");

            page.OpenTripNowCommand.Execute(null);
            await Until(() => vm.Shell!.GetPage<TravelViewModel>("Travel") is { } t && t.Selected?.Id == bergen.Id && t.Days.Count == 6, 60);
            var travel = vm.Shell!.GetPage<TravelViewModel>("Travel");
            Check(log, travel is { IsNow: true, StateText: "Day 3 of 5" } && travel.Selected?.Id == bergen.Id && travel.Days.FirstOrDefault(d => d.IsToday)?.Day == 2,
                $"opened from Today: the trip, today marked ({travel?.StateText})");
        }
        finally
        {
            settings.PrivateTabs = tabsBefore;
            settings.ShowPrivate = showBefore;
            await Task.Delay(300);
        }
    }

    // ===== the reminder =====

    private static async Task TravelRemind200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var toasts = Svc<ToastService>();
        var store = Svc<DataStore>();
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
            var today = DateTime.Today;
            await TravelClean200Async();
            var porto = new Trip { Name = TripPorto200, Place = "Porto", StartsOn = today.AddDays(1), EndsOn = today.AddDays(3) };
            var kotor = new Trip { Place = TripKotor200, StartsOn = today.AddDays(1), EndsOn = today.AddDays(5), RemindBefore = false };
            var later = new Trip { Name = TripIdea200, Place = "Dolomites", StartsOn = today.AddDays(2), EndsOn = today.AddDays(6) };
            foreach (var t in new[] { porto, kotor, later }) await store.AddAsync(t);
            await store.AddAsync(new TripItem { TripId = porto.Id, Kind = TripItemKind.Stay, Day = 0, EndDay = 2, Minutes = 900, Title = "A room by the river" });
            await store.AddAsync(new TripItem { TripId = porto.Id, Kind = TripItemKind.Train, Day = 0, Minutes = 460, EndMinutes = 650, Title = "The fast train to Porto" });
            await store.AddRangeAsync(new List<TripPack>
            {
                new() { TripId = porto.Id, Text = "Passport or ID card", Group = "Documents", IsPacked = true },
                new() { TripId = porto.Id, Text = "Tickets and bookings", Group = "Documents", IsPacked = true },
                new() { TripId = porto.Id, Text = "A rain jacket", Group = "Clothes" },
                new() { TripId = porto.Id, Text = "Phone charger", Group = "Tech" },
                new() { TripId = porto.Id, Text = "A book", Group = "Other" }
            });

            var check = typeof(ReminderService).GetMethod("CheckTripsAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            await (Task)check.Invoke(Svc<ReminderService>(), [today.AddHours(17)])!;
            await Task.Delay(300);
            Check(log, seen.Count == 0, "at five in the afternoon: not yet");
            await (Task)check.Invoke(Svc<ReminderService>(), [today.AddHours(19)])!;
            await Task.Delay(400);
            log.AppendLine("  reminders: " + string.Join(" | ", seen.Select(t => $"{t.Title}: {t.Message}")));
            ToastViewModel? Find(string name) => seen.LastOrDefault(t => (t.Title ?? "").EndsWith(name, StringComparison.Ordinal));
            Check(log, Find(TripPorto200)?.Message == $"Tomorrow — 3 left to pack · The fast train to Porto at {TravelMath.Time(460)}",
                "the evening before: what's left to pack, and the first booking");
            Check(log, Find(TripKotor200) == null && Find(TripIdea200) == null, "no reminder asked for, or the day after tomorrow: nothing");
            int count = seen.Count;
            await (Task)check.Invoke(Svc<ReminderService>(), [today.AddHours(21)])!;
            await Task.Delay(300);
            Check(log, seen.Count == count, "said once");
            var bell = Svc<NotificationService>().Items.FirstOrDefault(e => e.Title?.EndsWith(TripPorto200, StringComparison.Ordinal) == true);
            Check(log, bell is { Page: "Travel" } && bell.Parameter is int p && p == porto.Id, "kept in the bell: Open goes to the trip");
            vm.Shell!.NavigateTo("Travel", porto.Id);
            await Until(() => vm.Shell.GetPage<TravelViewModel>("Travel")?.Selected?.Id == porto.Id, 60);
            Check(log, vm.Shell.GetPage<TravelViewModel>("Travel")?.Selected?.Id == porto.Id, "Open: the trip");
        }
        finally
        {
            toasts.Toasts.CollectionChanged -= Record;
            (settings.ReminderSound, settings.QuietHours, settings.RemindedKeys) = (sound, quiet, keys);
        }
    }

    // ===== the look =====

    private static async Task TravelLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        var dialogs = Svc<DialogService>();
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        try
        {
            await SplitReset200(vm);
            await TravelClean200Async();
            await Svc<Ledger>().SeedAsync();
            Svc<ToastService>().Toasts.Clear();
            var lisbon = new Trip
            {
                Name = TripLisbon200, Place = "Lisbon", With = "Mara and Teo", StartsOn = today.AddDays(23), EndsOn = today.AddDays(29), Budget = 1400, Color = "sky",
                Notes = "Ask Teo about the tram pass — and the tile shop near the castle."
            };
            var bergen = new Trip { Name = TripNow200, Place = "Bergen", With = "Ivo", StartsOn = today.AddDays(-2), EndsOn = today.AddDays(2), Color = "teal" };
            var porto = new Trip { Name = TripPorto200, Place = "Porto", StartsOn = today.AddDays(4), EndsOn = today.AddDays(6), Color = "amber" };
            var dolomites = new Trip { Name = TripIdea200, Place = "Dolomites", DayCount = 5, Color = "green" };
            var ghent = new Trip { Name = TripPast200, Place = "Ghent", StartsOn = today.AddDays(-72), EndsOn = today.AddDays(-70), Color = "rose" };
            foreach (var t in new[] { lisbon, bergen, porto, dolomites, ghent }) await store.AddAsync(t);

            var ticket = await Svc<FileVault>().AddFilesAsync([ReceiptPng200(dir, "ticket-200-look.png", "Flight 1335 · Sofia — Lisbon · 07:40 · seat 14C")], "Travel");
            int ticketId = ticket.Added.Concat(ticket.Duplicates).Select(f => f.Id).FirstOrDefault();
            int L = lisbon.Id, B = bergen.Id;
            var items = new List<TripItem>
            {
                new() { TripId = L, Kind = TripItemKind.Flight, Day = 0, Minutes = 460, EndMinutes = 615, Title = "Flight 1335 to Lisbon", Place = "Sofia — Lisbon",
                        Reference = "X7KQ2M · seat 14C", Cost = 189.90m, FileIds = ticketId > 0 ? ticketId.ToString(CultureInfo.InvariantCulture) : "" },
                new() { TripId = L, Kind = TripItemKind.Stay, Day = 0, EndDay = 4, Minutes = 900, Title = "Casa Azul", Place = "Rua das Flores 12", Reference = "BK-55120", Cost = 420m },
                new() { TripId = L, Kind = TripItemKind.Plan, Day = 0, Minutes = 1170, Title = "Sunset at the viewpoint", Place = "above Alfama" },
                new() { TripId = L, Kind = TripItemKind.Plan, Day = 1, Minutes = 570, Title = "Tram 28 to the castle", IsDone = true },
                new() { TripId = L, Kind = TripItemKind.Plan, Day = 1, Title = "The tile museum", Place = "Madre de Deus" },
                new() { TripId = L, Kind = TripItemKind.Plan, Day = 1, Minutes = 1180, Title = "Fado in Alfama" },
                new() { TripId = L, Kind = TripItemKind.Cost, Day = 1, Title = "Dinner by the river", Cost = 38.50m },
                new() { TripId = L, Kind = TripItemKind.Ticket, Day = 2, Minutes = 600, Title = "The aquarium", Reference = "AQ-7781", Cost = 22m },
                new() { TripId = L, Kind = TripItemKind.Plan, Day = 2, Title = "Belém and the custard tarts" },
                new() { TripId = L, Kind = TripItemKind.Train, Day = 3, Minutes = 550, EndMinutes = 590, Title = "Train to Sintra", Place = "Rossio — Sintra", Cost = 4.60m },
                new() { TripId = L, Kind = TripItemKind.Plan, Day = 3, Title = "Sintra — the palaces and the gardens" },
                new() { TripId = L, Kind = TripItemKind.Train, Day = 4, Minutes = 480, EndMinutes = 675, Title = "Train to Porto", Place = "Santa Apolónia — Campanhã", Cost = 29m },
                new() { TripId = L, Kind = TripItemKind.Stay, Day = 4, EndDay = 6, Minutes = 1020, Title = "A room by the river", Place = "Ribeira, Porto", Cost = 170m },
                new() { TripId = L, Kind = TripItemKind.Ferry, Day = 5, Minutes = 660, EndMinutes = 710, Title = "Across the river by boat", Cost = 3.50m },
                new() { TripId = L, Kind = TripItemKind.Flight, Day = 6, Minutes = 1085, EndMinutes = 1360, Title = "Flight home", Place = "Porto — Sofia", Cost = 160m },
                new() { TripId = L, Kind = TripItemKind.Plan, Day = TravelMath.IdeaDay, Title = "A day at the beach in Cascais" },
                new() { TripId = L, Kind = TripItemKind.Plan, Day = TravelMath.IdeaDay, Title = "The bookshop by the river" },
                new() { TripId = B, Kind = TripItemKind.Stay, Day = 0, EndDay = 4, Minutes = 960, Title = "A cabin above the harbour", Cost = 380m },
                new() { TripId = B, Kind = TripItemKind.Train, Day = 1, Minutes = 1350, EndDay = 2, EndMinutes = 480, Title = "The night train from Oslo", Place = "Oslo — Bergen" },
                new() { TripId = B, Kind = TripItemKind.Plan, Day = 2, Minutes = 600, Title = "The fish market", IsDone = true },
                new() { TripId = B, Kind = TripItemKind.Plan, Day = 2, Minutes = 780, Title = "Lunch by the harbour" },
                new() { TripId = B, Kind = TripItemKind.Plan, Day = 2, Title = "A walk through Bryggen" },
                new() { TripId = B, Kind = TripItemKind.Plan, Day = 3, Title = "Up the hill by the funicular" }
            };
            for (int n = 0; n < items.Count; n++) items[n].SortOrder = n + 1;
            await store.AddRangeAsync(items);
            int order = 1;
            var packs = TravelMath.UsualList.Select(u => new TripPack { TripId = L, Text = u.Text, Group = u.Group, SortOrder = order++ }).ToList();
            foreach (var p in packs.Where((_, n) => n % 5 < 2)) p.IsPacked = true;
            packs.Add(new TripPack { TripId = L, Text = "e-reader", Group = "Tech", SortOrder = order++ });
            packs.AddRange(TravelMath.UsualList.Take(8).Select((u, n) => new TripPack { TripId = porto.Id, Text = u.Text, Group = u.Group, IsPacked = n < 3, SortOrder = n + 1 }));
            await store.AddRangeAsync(packs);

            var page = await PageAsync<TravelViewModel>(vm, "Travel", lisbon.Id);
            await Until(() => page.Selected?.Id == lisbon.Id && page.Days.Count == 8 && page.Bookings.Count == 8, 80);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "travel-days.png"));
            Check(log, page.Trips.Count == 3 && page.Days.Count == 8 && page.DaysCaption == "6 plans · 1 done", $"the look, its days: {page.Caption}; {page.DaysCaption}");

            page.SetTabCommand.Execute("bookings");
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "travel-bookings.png"));
            Check(log, page.Bookings.Count == 8 && page.BookingsCaption == "8 bookings · 1 with tickets", $"its bookings: {page.BookingsCaption}");

            page.SetTabCommand.Execute("packing");
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "travel-packing.png"));
            Check(log, page.PackedText == "12 of 31 packed" && page.PackGroups.Count == 6, $"its packing: {page.PackedText}");

            page.SetTabCommand.Execute("budget");
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "travel-budget.png"));
            Check(log, page.Costs.Count == 9 && page.HasBudget && !page.IsOverBudget, $"its budget: {page.SpentText}; {page.BudgetText}");

            page.OpenCommand.Execute(page.Trips.First(t => t.Id == bergen.Id));
            page.SetTabCommand.Execute("days");
            settings.Theme = "graphite";
            await Until(() => page.Selected?.Id == bergen.Id && page.Days.Count == 6, 50);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "travel-dark.png"));
            Check(log, page.IsNow && page.StateText == "Day 3 of 5" && page.Days.Count(d => d.IsToday) == 1, $"under way, in the dark: {page.StateText}");
            settings.Theme = theme;

            page.OpenCommand.Execute(page.Trips.First(t => t.Id == lisbon.Id));
            await Until(() => page.Selected?.Id == lisbon.Id && page.Days.Count == 8, 50);
            var editing = page.EditCommand.ExecuteAsync(page.Selected);
            var ed = await Dialog1411<TripDialogViewModel>();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "trip-dialog.png"));
            Check(log, ed is { IsEdit: true, Heading: "Trip", ShowRemind: true } && ed.Name == TripLisbon200, "the trip's dialog");
            ed?.Cancel();
            await editing;

            var adding = page.NewBookingCommand.ExecuteAsync("Train");
            var td = await Dialog1411<TripItemDialogViewModel>();
            if (td != null)
            {
                td.Title = "The night train to Madrid";
                td.Place = "Lisbon Oriente — Madrid";
                td.DayChoice = td.DayChoices.First(d => d.Day == 5);
                td.TimeText = "22:10";
                td.EndDayChoice = td.EndDayChoices.First(d => d.Day == 6);
                td.EndTimeText = "06:30";
                td.Reference = "NT-4471 · couchette 3";
                td.CostText = "64";
                td.AddToMoney = true;
            }
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "trip-item-dialog.png"));
            td?.Cancel();
            await adding;
            Check(log, page.Bookings.Count == 8, "the booking's dialog, cancelled: nothing added");

            var todayPage = await PageAsync<TodayViewModel>(vm, "Today", today);
            await Until(() => todayPage.HasTripNow && todayPage.TripLines.Count == 4 && todayPage.TripsSoon.Count == 1, 60);
            FindVisuals<FrameworkElement>(window).FirstOrDefault(e => e.Name == "TravelCard" && e.IsVisible)?.BringIntoView();
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "travel-today.png"));
            Check(log, todayPage.TripLines.Count == 4 && todayPage.TripsSoon.Count == 1, $"Today's card: {todayPage.TravelTitle} — {todayPage.TravelCaption}; " +
                                                                                           string.Join(" | ", todayPage.TripsSoon.Select(s => s.Text)));
        }
        finally
        {
            settings.Theme = theme;
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
        }
    }
}
#endif
