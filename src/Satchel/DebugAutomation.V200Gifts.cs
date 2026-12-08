#if DEBUG
using System.Collections.Specialized;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Contacts: gift ideas" (<c>--debug-v200-only Gift</c>): ideas written on a contact's page (Enter in the
/// box), changed (a price, a link), given (when, for what — guessed from the birthday or name day — and added in Money as an
/// expense), undone, given again, its cost followed from Money, opened in Money, back with the ideas, deleted and put back;
/// a contact deleted takes its ideas along and brings them back. The name day: the contact's dialog, its row, the Birthdays
/// list, the calendar and the dashboard's widget (with the ideas waiting). The reminder a week before, once. The look, light
/// and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task<Contact> GiftContact200Async(string first, string last, DateTime? birthday = null, int nameDay = 0)
    {
        var store = Svc<DataStore>();
        foreach (var old in (await store.ListAsync<Contact>()).Where(c => c.FirstName == first && c.LastName == last).ToList()) await store.DeleteForGoodAsync(old);
        var contact = new Contact { FirstName = first, LastName = last, Birthday = birthday, NameDay = nameDay, Color = "rose" };
        await store.AddAsync(contact);
        return contact;
    }

    private static async Task<ContactsViewModel> GiftPage200Async(MainWindowViewModel vm, Contact contact)
    {
        var page = await PageAsync<ContactsViewModel>(vm, "Contacts", contact.Id, 1000);
        await Until(() => page.Selected?.Id == contact.Id, 30);
        await page.LoadGiftsAsync();
        return page;
    }

    // ===== ideas, given, Money =====

    private static async Task GiftIdeas200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        string Last() => toasts.Toasts.LastOrDefault()?.Message ?? "";
        await SplitReset200(vm);
        await Svc<Ledger>().SeedAsync();
        var today = DateTime.Today;
        var mira = await GiftContact200Async("Mira", "Dobreva", new DateTime(1991, today.AddDays(5).Month, today.AddDays(5).Day));
        var page = await GiftPage200Async(vm, mira);
        Check(log, page is { ShowGiftsEmpty: true, GiftsWhenText: "Birthday in 5 days" } && page.GiftsEmptyText.Contains("a week before", StringComparison.Ordinal),
            $"a contact with none: “{page.GiftsWhenText}” — {page.GiftsEmptyText}");

        // written in the box, Enter
        await Task.Delay(300);
        var view = FindVisuals<ContactsView>(window).FirstOrDefault(v => v.IsVisible);
        var box = view == null ? null : FindVisuals<TextBox>(view).FirstOrDefault(t => t.Name == "GiftBox");
        if (box != null)
        {
            box.Text = "A wool scarf";
            Press(box, Key.Enter);
        }
        await Until(() => page.GiftIdeas.Count == 1, 30);
        Check(log, page.GiftIdeas.Count == 1 && page.GiftIdeas[0].Title == "A wool scarf" && page.NewGiftText == "" && !page.ShowGiftsEmpty,
            $"typed in the box, Enter: “{page.GiftIdeas.FirstOrDefault()?.Title}”, the box empty again");
        foreach (var idea in new[] { "Tickets to the theatre", "A book about birds" })
        {
            page.NewGiftText = idea;
            await page.AddGiftIdeaCommand.ExecuteAsync(null);
        }
        Check(log, string.Join(" · ", page.GiftIdeas.Select(r => r.Title)) == "A wool scarf · Tickets to the theatre · A book about birds", "three, in the order written");

        // a price and a link
        var scarf = page.GiftIdeas[0];
        var running = page.EditGiftCommand.ExecuteAsync(scarf);
        var edit = await Dialog1411<GiftDialogViewModel>();
        Check(log, edit is { Heading: "Gift idea", IsIdea: true, ShowPrice: true, PriceLabel: "About what it costs", ForText: "For Mira Dobreva" }, $"a click: “{edit?.Heading}”, {edit?.ForText}");
        if (edit != null)
        {
            edit.PriceText = "lots";
            edit.SaveCommand.Execute(null);
            Check(log, edit.Error == "The price isn't a number." && !edit.IsClosing, $"“lots”: {edit.Error}");
            edit.PriceText = "35";
            edit.Link = "https://wool-shop.example/scarf";
            edit.SaveCommand.Execute(null);
        }
        await running;
        scarf = page.GiftIdeas[0];
        Check(log, scarf.Detail == $"about {Cash200(35)} · wool-shop.example" && scarf.HasLink, $"saved: “{scarf.Detail}”");

        // given: for the birthday (in 5 days), added in Money
        running = page.GiveGiftCommand.ExecuteAsync(scarf);
        var give = await Dialog1411<GiftDialogViewModel>();
        Check(log, give is { Giving: true, Heading: "Given", IsGiven: true, Occasion: "birthday", PriceText: "35", CanAddToMoney: true, PriceLabel: "What it cost", AddToMoney: false }
                   && give.GivenOn == today,
            $"Given…: today, for the birthday (guessed), {give?.PriceText} — Add it in Money offered, off");
        if (give != null)
        {
            give.AddToMoney = true;
            give.SaveCommand.Execute(null);
        }
        await running;
        await Until(() => page.GiftsGiven.Count == 1, 30);
        var paid = (await store.ListAsync<MoneyEntry>()).Where(e => e.Note == "A gift for Mira Dobreva: A wool scarf").ToList();
        var category = paid.FirstOrDefault()?.CategoryId is { } cat ? store.Run(db => db.MoneyCategories.First(c => c.Id == cat).Name) : "";
        Check(log, page.GiftIdeas.Count == 2 && page.GiftsGiven.Count == 1 && Last() == "A wool scarf — given, and added in Money",
            $"given: two ideas left, one given — “{Last()}”");
        Check(log, paid.Count == 1 && paid[0] is { Amount: 35, Direction: EntryDirection.Expense } && paid[0].Date == today && category == "Gifts & charity",
            $"Money: −{Cash200(paid.FirstOrDefault()?.Amount ?? 0)}, today, {category}");
        Check(log, page.GiftsGiven[0].Detail == $"Birthday {today.Year} · {Cash200(35)}" && page.GiftsGiven[0].FromMoney, $"given before: “{page.GiftsGiven[0].Title}” — {page.GiftsGiven[0].Detail}");

        // undone: an idea again, and the expense taken back
        toasts.Toasts.LastOrDefault()?.Action?.Invoke();
        await Until(() => page.GiftsGiven.Count == 0, 30);
        Check(log, page.GiftIdeas.Count == 3 && page.GiftsGiven.Count == 0 && !(await store.ListAsync<MoneyEntry>()).Any(e => e.Note == "A gift for Mira Dobreva: A wool scarf"),
            "Undo: back with the ideas, and Money's expense taken back");

        // given again; Money changes what it cost
        running = page.GiveGiftCommand.ExecuteAsync(page.GiftIdeas[0]);
        give = await Dialog1411<GiftDialogViewModel>();
        if (give != null)
        {
            give.AddToMoney = true;
            give.SaveCommand.Execute(null);
        }
        await running;
        await Until(() => page.GiftsGiven.Count == 1, 30);
        var entry = (await store.ListAsync<MoneyEntry>()).First(e => e.Note == "A gift for Mira Dobreva: A wool scarf");
        var ledger = Svc<Ledger>();
        await ledger.UpdateAsync(entry, new EntryDraft { Date = entry.Date, Amount = 32, Direction = entry.Direction, AccountId = entry.AccountId, CategoryId = entry.CategoryId, Note = entry.Note });
        await page.LoadGiftsAsync();
        Check(log, page.GiftsGiven[0].Detail == $"Birthday {today.Year} · {Cash200(32)}", $"changed in Money to 32: “{page.GiftsGiven[0].Detail}”");

        // opened: what Money says; Open in Money
        running = page.OpenGivenCommand.ExecuteAsync(page.GiftsGiven[0]);
        var given = await Dialog1411<GiftDialogViewModel>();
        Check(log, given is { Heading: "A gift given", IsPaidInMoney: true, ShowPrice: false, CanUngive: true, CanAddToMoney: false, Occasion: "birthday" }
                   && given.PaidText.StartsWith(Cash200(32), StringComparison.Ordinal),
            $"a gift given, opened: “{given?.PaidText}”");
        given?.OpenInMoneyCommand.Execute(null);
        await running;
        // Money reads everything first (more, the longer the run): up to 10 seconds for its entry
        await Until(() => Svc<DialogService>().Dialogs.OfType<EntryDialogViewModel>().Any(d => !d.IsClosing), 100);
        var money = await Dialog1411<EntryDialogViewModel>();
        Check(log, money is { IsEdit: true } && money.AmountText.StartsWith("32", StringComparison.Ordinal), $"Open in Money: the entry ({money?.AmountText})");
        money?.CancelCommand.Execute(null);
        await Task.Delay(300);

        // not given after all: back with the ideas (Money keeps its entry)
        page = await GiftPage200Async(vm, mira);
        running = page.OpenGivenCommand.ExecuteAsync(page.GiftsGiven[0]);
        given = await Dialog1411<GiftDialogViewModel>();
        given?.NotGivenCommand.Execute(null);
        await running;
        Check(log, page.GiftIdeas.Count == 3 && page.GiftsGiven.Count == 0 && Last() == "A wool scarf — back with the ideas"
                   && (await store.ListAsync<MoneyEntry>()).Any(e => e.Id == entry.Id),
            $"Not given: “{Last()}” (Money keeps its entry)");

        // given without Money, for another day
        running = page.GiveGiftCommand.ExecuteAsync(page.GiftIdeas.First(r => r.Title == "A book about birds"));
        give = await Dialog1411<GiftDialogViewModel>();
        if (give != null)
        {
            give.GivenOn = today.AddDays(4);
            bool guessed = give.Occasion == "birthday";
            give.GivenOn = today.AddDays(-40);
            guessed &= give.Occasion == Gifts.GuessOccasion(mira, today.AddDays(-40));
            give.Occasion = "christmas";
            give.GivenOn = today.AddDays(1);
            guessed &= give.Occasion == "christmas";
            Check(log, guessed, "another day: what it was for is guessed again (4 days on: the birthday), until one is picked");
            give.GivenOn = today.AddDays(-40);
            give.Occasion = "other";
            give.PriceText = "18.50";
            give.SaveCommand.Execute(null);
        }
        await running;
        await Until(() => page.GiftsGiven.Count == 1, 30);
        Check(log, page.GiftsGiven[0].Detail == $"{Core.Format.Date(today.AddDays(-40))} · {Cash200(18.5m)}" && !page.GiftsGiven[0].FromMoney && Last() == "A book about birds — given",
            $"given without Money, another day: “{page.GiftsGiven[0].Detail}”");

        // deleted, put back
        var tickets = page.GiftIdeas.First(r => r.Title == "Tickets to the theatre");
        await page.DeleteGiftCommand.ExecuteAsync(tickets);
        Check(log, page.GiftIdeas.All(r => r.Title != "Tickets to the theatre") && Last() == "“Tickets to the theatre” deleted", $"deleted: “{Last()}”");
        toasts.Toasts.LastOrDefault()?.Action?.Invoke();
        await Until(() => page.GiftIdeas.Any(r => r.Title == "Tickets to the theatre"), 30);
        Check(log, page.GiftIdeas.Any(r => r.Title == "Tickets to the theatre"), "Undo: back");

        // the contact deleted takes them along, and brings them back
        int Ideas() => store.Run(db => db.GiftIdeas.IgnoreQueryFilters().Count(g => g.ContactId == mira.Id));
        int before = Ideas();
        var bin = await store.BinAsync(mira, db =>
        {
            db.Remove(mira);
            db.SaveChanges();
        });
        int gone = Ideas();
        if (bin is { } binId) await store.RestoreFromBinAsync(binId);
        Check(log, before == 3 && gone == 0 && Ideas() == 3, $"the contact deleted: its {before} gifts with it ({gone} left); put back: {Ideas()}");
    }

    // ===== the name day =====

    private static async Task GiftNameDay200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        var day = today.AddDays(3);
        var nikola = await GiftContact200Async("Nikola", "Vranev", nameDay: Contact.MakeNameDay(day.Month, day.Day));
        string Long(int month, int d) => new DateTime(2000, month, d).ToString("d MMMM");
        Check(log, nikola is { HasNameDay: true, HasOccasion: true } && nikola.NextNameDay == day && nikola.NameDayText == $"{Long(day.Month, day.Day)} · in 3 days",
            $"a name day: “{nikola.NameDayText}”");
        Check(log, Contact.MakeNameDay(2, 31) == 229 && Contact.MakeNameDay(0, 5) == 0 && Contact.MakeNameDay(12, 6) == 1206, "made from a month and a day (31 February is the 29th; no month, none)");

        // the contact's dialog
        var editor = new ContactEditorViewModel(nikola);
        Check(log, editor is { HasNameDay: true } && editor.NameDayMonth == day.Month && editor.NameDayOfMonth == day.Day && ContactEditorViewModel.NameDayMonths.Count == 13,
            $"the contact's dialog: {ContactEditorViewModel.NameDayMonths[editor.NameDayMonth].Label} {editor.NameDayOfMonth}");
        editor.NameDayMonth = 0;
        var copy = new Contact();
        editor.ApplyTo(copy);
        Check(log, copy.NameDay == 0 && !copy.HasNameDay, "“None”: no name day");
        editor.NameDayMonth = 12;
        editor.NameDayOfMonth = 6;
        editor.ApplyTo(copy);
        Check(log, copy.NameDay == 1206 && copy.NameDayText.StartsWith(Long(12, 6), StringComparison.Ordinal), $"6 December: “{copy.NameDayText}”");

        // its page: the row, the Birthdays list
        var page = await GiftPage200Async(vm, nikola);
        var row = page.Rows.FirstOrDefault(r => r.Label == "Name day");
        Check(log, row?.Value == nikola.NameDayText && page.GiftsWhenText == "Name day in 3 days", $"its page: “Name day: {row?.Value}”, “{page.GiftsWhenText}”");
        page.Filter = "Birthdays";
        var group = page.Groups.FirstOrDefault();
        var order = group?.Items.Select(c => c.FullName).ToList() ?? [];
        Check(log, group?.Letter == "Upcoming birthdays and name days" && order.Contains("Nikola Vranev")
                   && group.Items.Zip(group.Items.Skip(1)).All(p => p.First.NextOccasion <= p.Second.NextOccasion),
            $"Birthdays: “{group?.Letter}” — {string.Join(", ", order.Take(4))}");
        page.Filter = "All";

        // the calendar
        var cal = await PageAsync<CalendarViewModel>(vm, "Calendar", null, 1000);
        var collect = typeof(CalendarViewModel).GetMethod("Collect", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var found = (List<Occurrence>)collect.Invoke(cal, [today, today.AddDays(10)])!;
        Check(log, found.Any(o => o.Title == "Nikola Vranev's name day" && o.Start == day && o.Kind == OccurrenceKind.Birthday), "the calendar: “Nikola Vranev's name day”, with the birthdays");

        // the dashboard's widget, with the ideas waiting
        await store.AddAsync(new GiftIdea { ContactId = nikola.Id, Text = "A chess clock" });
        await store.AddAsync(new GiftIdea { ContactId = nikola.Id, Text = "Running socks" });
        await store.AddAsync(new GiftIdea { ContactId = nikola.Id, Text = "A mug", GivenOn = today.AddYears(-1), Occasion = "nameday" });
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", null, 900);
        var widget = new BirthdaysWidget(dash);
        var data = new DashboardData
        {
            Contacts = await store.ListAsync<Contact>(),
            GiftIdeaCounts = store.Run(db => db.GiftIdeas.Where(g => g.GivenOn == null).Select(g => g.ContactId).ToList()).GroupBy(i => i).ToDictionary(g => g.Key, g => g.Count())
        };
        widget.Update(data);
        var line = widget.Items.FirstOrDefault(r => r.Contact.Id == nikola.Id);
        Check(log, line?.Text == $"Name day · {nikola.NameDayText} · 2 gift ideas", $"the Birthdays widget: “{line?.Text}”");
    }

    // ===== a week before =====

    private static async Task GiftRemind200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var toasts = Svc<ToastService>();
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
            var store = Svc<DataStore>();
            var today = DateTime.Today;
            var soon = await GiftContact200Async("Lora", "Hristova", new DateTime(1988, today.AddDays(6).Month, today.AddDays(6).Day));
            var later = await GiftContact200Async("Petar", "Kolev", new DateTime(1979, today.AddDays(12).Month, today.AddDays(12).Day));
            var none = await GiftContact200Async("Vesela", "Ilieva", new DateTime(1995, today.AddDays(2).Month, today.AddDays(2).Day));
            var nameDay = await GiftContact200Async("Teodor", "Marinov", nameDay: Contact.MakeNameDay(today.Month, today.Day));
            await store.AddAsync(new GiftIdea { ContactId = soon.Id, Text = "A silk scarf", SortOrder = 1 });
            await store.AddAsync(new GiftIdea { ContactId = soon.Id, Text = "Earrings", SortOrder = 2 });
            await store.AddAsync(new GiftIdea { ContactId = soon.Id, Text = "A plant", GivenOn = today.AddYears(-1), Occasion = "birthday", PriceText = Amounts.Write(24m) });
            await store.AddAsync(new GiftIdea { ContactId = later.Id, Text = "A fishing rod" });
            await store.AddAsync(new GiftIdea { ContactId = nameDay.Id, Text = "A pen", GivenOn = today.AddYears(-1), Occasion = "nameday" });

            var check = typeof(ReminderService).GetMethod("CheckGiftsAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            await (Task)check.Invoke(Svc<ReminderService>(), null)!;
            await Task.Delay(400);
            log.AppendLine("  reminders: " + string.Join(" | ", seen.Select(t => $"{t.Title}: {t.Message}")));
            bool Has(string title, string message = "") => seen.Any(t => (t.Title ?? "").Contains(title, StringComparison.Ordinal) && t.Message.Contains(message, StringComparison.Ordinal));
            Check(log, Has("Lora Hristova · Birthday in 6 days", $"{Core.Format.FriendlyDay(today.AddDays(6))} — 2 gift ideas: A silk scarf, Earrings · Given before: A plant ({Cash200(24)})"),
                "6 days before: the day, the ideas, what was given before and what it cost");
            Check(log, !Has("Petar Kolev"), "12 days before: not yet");
            Check(log, !Has("Vesela Ilieva"), "no ideas, nothing given: no reminder");
            Check(log, Has("Teodor Marinov · Name day today", "Given before: A pen"), "a name day, today, with only what was given before");
            int count = seen.Count;
            await (Task)check.Invoke(Svc<ReminderService>(), null)!;
            await Task.Delay(300);
            Check(log, seen.Count == count, "each said once");
            var bell = Svc<NotificationService>().Items.FirstOrDefault(e => e.Title?.Contains("Lora Hristova", StringComparison.Ordinal) == true);
            Check(log, bell is { Page: "Contacts" } && bell.Parameter is int id && id == soon.Id, "kept in the bell: Open goes to the contact");
        }
        finally
        {
            toasts.Toasts.CollectionChanged -= Record;
            (settings.ReminderSound, settings.QuietHours, settings.RemindedKeys) = (sound, quiet, keys);
        }
    }

    // ===== how it looks =====

    private static async Task GiftLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            await Svc<Ledger>().SeedAsync();
            var store = Svc<DataStore>();
            var today = DateTime.Today;
            var ana = await GiftContact200Async("Ana", "Petrova", new DateTime(1990, today.AddDays(9).Month, today.AddDays(9).Day), Contact.MakeNameDay(1, 17));
            ana.Phones = ContactEntry.Serialize([new ContactEntry { Label = "Mobile", Value = "+359 88 000 0000" }]);
            await store.UpdateAsync(ana);
            await store.AddAsync(new GiftIdea { ContactId = ana.Id, Text = "A linen apron", PriceText = Amounts.Write(28m), Link = "https://linen.example/apron", SortOrder = 1 });
            await store.AddAsync(new GiftIdea { ContactId = ana.Id, Text = "Tickets to the spring concert", SortOrder = 2 });
            await store.AddAsync(new GiftIdea { ContactId = ana.Id, Text = "A cookbook — Balkan baking", PriceText = Amounts.Write(22.9m), SortOrder = 3 });
            await store.AddAsync(new GiftIdea { ContactId = ana.Id, Text = "A ceramic teapot", GivenOn = today.AddYears(-1).AddDays(9), Occasion = "birthday", PriceText = Amounts.Write(41m) });
            await store.AddAsync(new GiftIdea { ContactId = ana.Id, Text = "Wool socks", GivenOn = new DateTime(today.Year - 1, 12, 24), Occasion = "christmas", PriceText = Amounts.Write(12m) });
            var page = await GiftPage200Async(vm, ana);
            Svc<ToastService>().Toasts.Clear();
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "contacts-gifts.png"));
            Check(log, page.GiftIdeas.Count == 3 && page.GiftsGiven.Count == 2, $"{page.GiftsWhenText}: {page.GiftIdeas.Count} ideas, {page.GiftsGiven.Count} given before");
            var running = page.GiveGiftCommand.ExecuteAsync(page.GiftIdeas[0]);
            var give = await Dialog1411<GiftDialogViewModel>();
            Check(log, give is { CanDelete: false, CanUngive: false }, "marking one given: no Delete, no Not given");
            if (give != null) give.AddToMoney = true;
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "contacts-gift-given-dialog.png"));
            give?.CancelCommand.Execute(null);
            await running;
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "contacts-gifts-dark.png"));
        }
        finally
        {
            settings.Theme = theme;
        }
    }
}
#endif
