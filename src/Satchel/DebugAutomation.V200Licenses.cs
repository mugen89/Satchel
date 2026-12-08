#if DEBUG
using System.Collections.Specialized;
using System.IO;
using System.Reflection;
using System.Text;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Licences &amp; keys" (<c>--debug-v200-only License</c>): the key hidden but for its end, the computers
/// and the seats, the next renewal (a month's end kept), ended, near, the day to redeem by, the reminder's days, what's said
/// on the side and above, the same key twice, Money's category; the tab — the lists, a key shown and hidden, copied (caught
/// here: the clipboard is the user's), this computer added (over its seats: said) and taken off, a new key (asked for a
/// name, a price that's a number, the day it renews; the same key kept already: said once), added in Money and undone, a
/// game linked and opened in Games, redeemed and back, given away and back, deleted and back, a key pasted in the filter,
/// search (not the key), Software's program with its keys (and a new one from there), Ctrl+N, Ctrl+K, Esc; the reminder
/// (from eight, once; not for one given away or without one); the look, light and dark, and the dialog. Made-up keys.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly string[] LicenseNames200 =
        ["Inkwell Studio 5", "Lumen Photo Suite", "Cinder Keep", "Starfall Rally", "Mossy Hollow", "Tidewater Notes", "Quillwright Pro", "Harbor Lights", "Brightline Backup"];
    private const string LicenseProgram200 = "Inkwell Studio";
    private const string LicenseGame200 = "Cinder Keep";

    private static async Task LicenseClean200Async()
    {
        var store = Svc<DataStore>();
        foreach (var old in store.Run(db => db.LicenseKeys.AsEnumerable().Where(k => LicenseNames200.Contains(k.Name)).ToList())) await store.DeleteForGoodAsync(old);
        foreach (var old in store.Run(db => db.SoftwareItems.Where(s => s.Kind == SoftwareKind.Program).AsEnumerable().Where(s => s.Name == LicenseProgram200).ToList()))
            await store.DeleteForGoodAsync(old);
        foreach (var old in store.Run(db => db.Games.AsEnumerable().Where(g => g.Title == LicenseGame200).ToList())) await store.DeleteForGoodAsync(old);
        foreach (var old in store.Run(db => db.MoneyEntries.AsEnumerable().Where(e => (e.Note ?? "").StartsWith("A licence: ", StringComparison.Ordinal)
                                                                                     || (e.Note ?? "").StartsWith("A game key: ", StringComparison.Ordinal)).ToList()))
            await store.DeleteForGoodAsync(old);
    }

    // ===== the days, the seats, the words =====

    private static void LicenseMath200(StringBuilder log)
    {
        var today = new DateTime(2026, 12, 8);
        string D(DateTime d) => Format.Date(d);

        Check(log, LicenseKey.Mask("qw7k-29xd-lm4p-8rtn") == "•••• •••• 8rtn" && LicenseKey.Mask("AB12-CD") == "•••• ••••" && LicenseKey.Mask("  ") == "",
            $"the key hidden but for its end: {LicenseKey.Mask("qw7k-29xd-lm4p-8rtn")}; a short one all hidden; none: nothing");
        var lines = LicenseKey.Lines("Study PC\r\nold laptop\n study pc \n\nOLD LAPTOP\n");
        Check(log, lines.SequenceEqual(["Study PC", "old laptop"]), "the computers: a line each, each once: " + string.Join(", ", lines));
        Check(log, new LicenseKey { Seats = 3, InstalledOn = "A\nB" } is { SeatsText: "2 of 3 computers", IsOverSeats: false }
                   && new LicenseKey { Seats = 1, InstalledOn = "A\nB" } is { SeatsText: "2 of 1 computer", IsOverSeats: true }
                   && new LicenseKey { InstalledOn = "A" }.SeatsText == "on 1 computer" && new LicenseKey().SeatsText == "",
            "seats: 2 of 3; over them; on one, none said; nothing");

        // the next day
        var monthly = new LicenseKey { Renews = true, RenewMonths = 1, EndsOn = new DateTime(2026, 1, 31) };
        var yearly = new LicenseKey { Renews = true, RenewMonths = 12, EndsOn = new DateTime(2025, 3, 10) };
        var renewsToday = new LicenseKey { Renews = true, RenewMonths = 12, EndsOn = new DateTime(2025, 12, 8) };
        var renewsSoon = new LicenseKey { Renews = true, EndsOn = new DateTime(2026, 12, 20), Store = "the maker's site" };
        var ended = new LicenseKey { EndsOn = new DateTime(2026, 10, 1), Store = "the maker's site" };
        var endsTomorrow = new LicenseKey { EndsOn = today.AddDays(1) };
        var redeem = new LicenseKey { State = LicenseState.ToRedeem, EndsOn = new DateTime(2026, 12, 13), From = "a winter bundle" };
        var given = new LicenseKey { State = LicenseState.GivenAway, EndsOn = today.AddDays(3), GivenTo = "Mara", GivenOn = new DateTime(2026, 11, 2) };
        var none = new LicenseKey { Kind = LicenseKind.Software, Version = "5.2" };
        Check(log, LicenseMath.NextEnd(monthly, today) == new DateTime(2026, 12, 31) && LicenseMath.NextEnd(yearly, today) == new DateTime(2027, 3, 10)
                   && LicenseMath.NextEnd(renewsToday, today) == today && LicenseMath.NextEnd(renewsSoon, today) == new DateTime(2026, 12, 20)
                   && LicenseMath.NextEnd(ended, today) == new DateTime(2026, 10, 1) && LicenseMath.NextEnd(given, today) == null && LicenseMath.NextEnd(none, today) == null,
            $"the next renewal: a month's from the 31st → {D(LicenseMath.NextEnd(monthly, today)!.Value)} (its end kept); a year's → {D(LicenseMath.NextEnd(yearly, today)!.Value)}; today's; ended: its day; given away, none: nothing");
        Check(log, LicenseMath.IsPast(ended, today) && !LicenseMath.IsPast(renewsSoon, today) && LicenseMath.IsSoon(renewsSoon, today) && LicenseMath.IsSoon(redeem, today)
                   && !LicenseMath.IsSoon(yearly, today) && !LicenseMath.IsSoon(given, today) && LicenseMath.IsSoon(renewsToday, today),
            "past, near (its reminder's days), far, given away");
        Check(log, LicenseMath.IsDueToRemind(new LicenseKey { EndsOn = today.AddDays(14) }, today) && !LicenseMath.IsDueToRemind(new LicenseKey { EndsOn = today.AddDays(15) }, today)
                   && LicenseMath.IsDueToRemind(new LicenseKey { EndsOn = today }, today) && !LicenseMath.IsDueToRemind(new LicenseKey { EndsOn = today.AddDays(-1) }, today)
                   && !LicenseMath.IsDueToRemind(new LicenseKey { EndsOn = today.AddDays(3), RemindDays = -1 }, today)
                   && LicenseMath.IsSoon(new LicenseKey { EndsOn = today.AddDays(10), RemindDays = -1 }, today)
                   && !LicenseMath.IsDueToRemind(new LicenseKey { EndsOn = today.AddDays(1), RemindDays = 0 }, today) && LicenseMath.IsDueToRemind(renewsToday, today)
                   && !LicenseMath.IsDueToRemind(given, today),
            "the reminder: 14 days before, not 15; the day itself; not after; none without one (near still said); 0: on the day; given away: none");

        Check(log, LicenseMath.EndText(renewsSoon, today) == $"Renews on {D(new DateTime(2026, 12, 20))} — in 12 days" && LicenseMath.EndText(renewsToday, today) == "Renews today"
                   && LicenseMath.EndText(ended, today) == $"Ended on {D(new DateTime(2026, 10, 1))}" && LicenseMath.EndText(endsTomorrow, today) == $"Ends on {D(today.AddDays(1))} — tomorrow"
                   && LicenseMath.EndText(redeem, today) == $"Redeem it by {D(new DateTime(2026, 12, 13))} — in 5 days"
                   && LicenseMath.EndText(new LicenseKey { State = LicenseState.ToRedeem, EndsOn = today }, today) == "Redeem it today — its last day"
                   && LicenseMath.EndText(new LicenseKey { State = LicenseState.ToRedeem, EndsOn = today.AddDays(-2) }, today) == $"Its day to redeem by was {D(today.AddDays(-2))}"
                   && LicenseMath.EndText(given, today) == $"Given to Mara on {D(new DateTime(2026, 11, 2))}"
                   && LicenseMath.EndText(new LicenseKey { State = LicenseState.GivenAway }, today) == "Given away" && LicenseMath.EndText(none, today) == "",
            $"what's said above: {LicenseMath.EndText(renewsSoon, today)} / {LicenseMath.EndText(ended, today)} / {LicenseMath.EndText(redeem, today)} / {LicenseMath.EndText(given, today)}");

        var mine = new LicenseKey { Store = "Pinewood Games", Seats = 3, InstalledOn = "Study PC\nOld laptop" };
        Check(log, LicenseMath.SideText(mine, today) == "Pinewood Games · 2 of 3 computers" && LicenseMath.SideText(renewsSoon, today) == "renews in 12 days · the maker's site"
                   && LicenseMath.SideText(ended, today) == $"ended {D(new DateTime(2026, 10, 1))} · the maker's site" && LicenseMath.SideText(none, today) == "Software 5.2"
                   && LicenseMath.SideText(redeem, today) == "redeem it within 5 days · from a winter bundle"
                   && LicenseMath.SideText(new LicenseKey { State = LicenseState.ToRedeem, EndsOn = today.AddDays(60) }, today) == $"by {D(today.AddDays(60))}"
                   && LicenseMath.SideText(new LicenseKey { State = LicenseState.ToRedeem }, today) == "to redeem"
                   && LicenseMath.SideText(given, today) == $"given to Mara · {D(new DateTime(2026, 11, 2))}",
            $"the side: {LicenseMath.SideText(mine, today)} / {LicenseMath.SideText(renewsSoon, today)} / {LicenseMath.SideText(redeem, today)} / {LicenseMath.SideText(given, today)}");

        var kept = new LicenseKey { Name = "Lumen Photo Suite", Key = "lps4417-9920kx7q" };
        Check(log, LicenseMath.Normalize("ab-12 cd") == "AB12CD" && LicenseMath.SameKey("LPS-4417-9920-KX7Q", [kept]) == kept && LicenseMath.SameKey("LPS4", [new LicenseKey { Key = "lps4" }]) == null
                   && LicenseMath.SameKey("", [kept]) == null,
            "the same key: without dashes, spaces or case; short ones aren't compared");

        var categories = new List<MoneyCategory>
        {
            new() { Id = 1, Name = "Entertainment", Kind = LedgerCategoryKind.Expense }, new() { Id = 2, Name = "Subscriptions", Kind = LedgerCategoryKind.Expense },
            new() { Id = 3, Name = "Other", Kind = LedgerCategoryKind.Expense }, new() { Id = 4, Name = "Software sales", Kind = LedgerCategoryKind.Income }
        };
        Check(log, LicenseMath.CategoryFor(LicenseKind.Game, false, categories) == 1 && LicenseMath.CategoryFor(LicenseKind.Software, true, categories) == 2
                   && LicenseMath.CategoryFor(LicenseKind.Software, false, categories) == null && LicenseMath.CategoryFor(LicenseKind.Other, false, categories) == null,
            "Money's category: a game → entertainment, one that renews → subscriptions, else none (an income one isn't taken)");
        categories.Add(new MoneyCategory { Id = 5, Name = "Software & apps", Kind = LedgerCategoryKind.Expense });
        Check(log, LicenseMath.CategoryFor(LicenseKind.Software, false, categories) == 5 && LicenseMath.CategoryFor(LicenseKind.Software, true, categories) == 2,
            "a software category of your own: taken");
        Check(log, LicenseMath.Every(1) == "a month" && LicenseMath.Every(3) == "3 months" && LicenseMath.Every(12) == "a year" && LicenseMath.Every(24) == "2 years"
                   && LicenseMath.EveryLabel(1) == "every month" && LicenseMath.EveryLabel(3) == "every 3 months" && LicenseMath.EveryLabel(12) == "every year" && LicenseMath.EveryLabel(36) == "every 3 years",
            "how often: a month, 3 months, a year, 2 years");
    }

    // ===== the tab =====

    private static async Task LicenseTab200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var dialogs = Svc<DialogService>();
        var today = DateTime.Today;
        var copied = new List<string>();
        // what would be copied is caught here: the clipboard is the user's
        SecureClipboard.Catcher = copied.Add;
        string Said() => string.Join(" | ", toasts.Toasts.Select(t => t.Message));
        try
        {
            await SplitReset200(vm);
            await Svc<Ledger>().SeedAsync();
            await LicenseClean200Async();
            var program = new SoftwareItem { Kind = SoftwareKind.Program, Name = LicenseProgram200, Version = "5.2" };
            await store.AddAsync(program);
            var game = new Game { Title = LicenseGame200, Status = GameStatus.Playing };
            await store.AddAsync(game);
            var lumen = new LicenseKey { Name = "Lumen Photo Suite", Key = "LPS-4417-9920-KX7Q", Seats = 1, InstalledOn = "Study PC", Store = "the maker's site", Color = "orange" };
            var cinder = new LicenseKey { Name = "Cinder Keep", Kind = LicenseKind.Game, Key = "CK9QZ-7TT4M-P0L2D", Store = "Pinewood Games", Account = "player.one@example.com", Color = "sky" };
            var starfall = new LicenseKey { Name = "Starfall Rally", Kind = LicenseKind.Game, State = LicenseState.ToRedeem, Key = "SR-2X9K-QQ41-7VBN", From = "a winter bundle", EndsOn = today.AddDays(5) };
            var mossy = new LicenseKey { Name = "Mossy Hollow", Kind = LicenseKind.Game, State = LicenseState.ToRedeem, Key = "MH-7Q2P-0XKD-91TZ", From = "a winter bundle" };
            foreach (var k in new[] { lumen, cinder, starfall, mossy }) await store.AddAsync(k);

            var page = await PageAsync<LicensesViewModel>(vm, "Licenses");
            await Until(() => page.MineCount == 2 && page.Selected != null, 50);
            Check(log, page.Show == LicenseState.InUse && page.Keys.Select(k => k.Name).SequenceEqual(["Cinder Keep", "Lumen Photo Suite"]) && page is { MineCount: 2, RedeemCount: 2, GivenCount: 0 }
                       && page.Caption == "4 keys · 2 to redeem · 1 coming up" && page.Selected?.Id == cinder.Id,
                $"opened: yours, by name, the first open — {page.Caption}");

            // ----- the key: hidden, shown, copied -----
            Check(log, page.ShownKey == "•••• •••• 0L2D" && !page.KeyShown && page.Subtitle == "Game · Pinewood Games" && !page.HasEnd && page.IsMine && !page.HasLinks,
                $"the key hidden but for its end: {page.ShownKey} — {page.Subtitle}");
            page.ToggleKeyCommand.Execute(null);
            Check(log, page.KeyShown && page.ShownKey == "CK9QZ-7TT4M-P0L2D", "Show: the key");
            Check(log, page.OnEscape() && !page.KeyShown && page.Selected?.Id == cinder.Id, "Esc: hidden again, the key still open");
            toasts.Toasts.Clear();
            page.CopyKeyCommand.Execute(null);
            page.CopyAccountCommand.Execute(null);
            Check(log, copied.SequenceEqual(["CK9QZ-7TT4M-P0L2D", "player.one@example.com"]) && Said().Contains("Key copied — clears automatically", StringComparison.Ordinal),
                $"copied (caught here): the key, then the account — said: {Said()}");
            page.ToggleKeyCommand.Execute(null);
            page.OpenCommand.Execute(page.Keys.First(k => k.Id == lumen.Id));
            Check(log, !page.KeyShown && page.ShownKey == "•••• •••• KX7Q", "another key: hidden again");

            // ----- the computers -----
            Check(log, page.ShowComputers && page.Computers.Count == 1 && page.SeatsCaption == "For 1 computer — on 1" && page.CanAddThisComputer && !page.IsOverSeats,
                $"its computers: {page.SeatsCaption}");
            toasts.Toasts.Clear();
            await page.AddThisComputerCommand.ExecuteAsync(null);
            var row = page.Keys.First(k => k.Id == lumen.Id);
            Check(log, page.Computers.Count == 2 && page.Computers.Count(c => c.IsThis) == 1 && !page.CanAddThisComputer && page.IsOverSeats
                       && page.OverSeatsText == "On 2 computers — it's for 1" && row.HasWarning && Said().Contains("Lumen Photo Suite is on 2 computers now — it's for 1", StringComparison.Ordinal)
                       && store.Run(db => db.LicenseKeys.First(k => k.Id == lumen.Id).InstalledOn).Split('\n').Length == 2,
                $"this computer added: over its seats, said — {page.OverSeatsText}");
            await page.RemoveComputerCommand.ExecuteAsync(page.Computers.First(c => c.IsThis));
            page.NewComputer = "Old laptop";
            await page.AddComputerCommand.ExecuteAsync(null);
            Check(log, page.Computers.Select(c => c.Name).SequenceEqual(["Study PC", "Old laptop"]) && page.NewComputer == "" && page.IsOverSeats, "another one by its name");
            await page.RemoveComputerCommand.ExecuteAsync(page.Computers.First(c => c.Name == "Old laptop"));
            Check(log, page.Computers.Count == 1 && !page.IsOverSeats && !page.Keys.First(k => k.Id == lumen.Id).HasWarning, "taken off: within its seats again");

            // ----- a new key -----
            toasts.Toasts.Clear();
            var making = page.New();
            var make = await Dialog1411<LicenseDialogViewModel>();
            Check(log, make is { IsEdit: false, Heading: "A new key", State: LicenseState.InUse, Kind: LicenseKind.Software, KeyShown: true, Seats: 1, EndMode: "none", Remind: true, RemindDays: 14,
                           CanAddToMoney: true, ShowProgram: true, ShowGame: false, ShowEndDate: false } && make.BoughtOn == today,
                "A new key: software, yours, bought today, no end; Money and Software's programs offered");
            if (make != null)
            {
                make.SaveCommand.Execute(null);
                Check(log, make.Error == "What is it for? The program's or the game's name" && dialogs.Dialogs.Contains(make), "no name: asked");
                make.Name = "Quillwright Pro";
                make.Key = "qwp1-88ab-cd92-ee01";
                make.PriceText = "abc";
                make.SaveCommand.Execute(null);
                Check(log, make.Error == "The price is a number, such as 39.99", "a price that isn't a number: asked");
                make.PriceText = "59.90";
                make.EndMode = "renews";
                Check(log, make is { ShowEndDate: true, ShowRenew: true, ShowRemind: true, EndLabel: "Renews next on" } && make.Renew.Months == 12, "it renews: the day, every year, the reminder");
                make.SaveCommand.Execute(null);
                Check(log, make.Error == "On which day does it renew next?", "no day: asked");
                make.EndsOn = today.AddDays(10);
                make.MoreSeatsCommand.Execute(null);
                make.Program = make.Programs.First(p => p.Name == LicenseProgram200);
                make.AddToMoney = true;
                make.Key = "lps 4417 9920 kx7q";
                make.SaveCommand.Execute(null);
                Check(log, make.Error == "That key is kept already, as Lumen Photo Suite — Save again to keep it twice" && dialogs.Dialogs.Contains(make),
                    $"the same key kept already (written otherwise): said — {make.Error}");
                make.Key = "QWP1-88AB-CD92-EE01";
                make.SaveCommand.Execute(null);
            }
            await making;
            var quill = page.Selected;
            await Until(() => page.HasPaid, 50);
            var paid = quill?.MoneyEntryId is int entryId ? store.Run(db => db.MoneyEntries.FirstOrDefault(e => e.Id == entryId)) : null;
            var category = paid?.CategoryId is int cat ? store.Run(db => db.MoneyCategories.First(c => c.Id == cat).Name) : "";
            Check(log, quill is { Name: "Quillwright Pro", State: LicenseState.InUse, Renews: true, RenewMonths: 12, Seats: 2, Key: "QWP1-88AB-CD92-EE01" } && quill.EndsOn == today.AddDays(10)
                       && quill.SoftwareItemId == program.Id && quill.Id > 0 && page.Keys.Contains(quill),
                "kept, open: it renews every year, for 2 computers, Software's program linked");
            Check(log, paid is { Amount: 59.90m, Direction: EntryDirection.Expense, Note: "A licence: Quillwright Pro" } && paid.Date == today && category == "Subscriptions"
                       && page.PaidText == $"{Cash200(59.90m)} — in Money" && page.BoughtText == $"Bought on {Format.Date(today)}"
                       && Said().Contains("Quillwright Pro — kept, and added in Money", StringComparison.Ordinal),
                $"added in Money: {page.PaidText}, under {category}");
            Check(log, page.EndText == $"Renews on {Format.Date(today.AddDays(10))} — in 10 days" && !page.EndIsWarning && quill!.IsSoon && quill.SideText == "renews in 10 days"
                       && page.HasProgram && page.ProgramName == LicenseProgram200 && page.Caption == "5 keys · 2 to redeem · 2 coming up",
                $"above: {page.EndText} (it renews by itself: not a warning); the side: {quill?.SideText}; {page.Caption}");

            // undone: gone, and Money's expense with it
            toasts.Toasts.LastOrDefault(t => t.Message.StartsWith("Quillwright Pro — kept", StringComparison.Ordinal))?.ActCommand.Execute(null);
            await Until(() => !page.Keys.Any(k => k.Name == "Quillwright Pro"), 50);
            Check(log, !page.Keys.Any(k => k.Name == "Quillwright Pro") && store.Run(db => db.LicenseKeys.Count(k => k.Name == "Quillwright Pro")) == 0
                       && paid != null && store.Run(db => db.MoneyEntries.Count(e => e.Id == paid.Id)) == 0,
                "Undo: gone, and Money's expense taken back");
            quill = new LicenseKey { Name = "Quillwright Pro", Key = "QWP1-88AB-CD92-EE01", Seats = 2, SoftwareItemId = program.Id, Renews = true, EndsOn = today.AddDays(10), Color = "green" };
            await store.AddAsync(quill);

            // ----- changed: the game it's for -----
            await page.LoadAsync();
            page.OpenCommand.Execute(page.Keys.First(k => k.Id == cinder.Id));
            var changing = page.EditCommand.ExecuteAsync(null);
            var change = await Dialog1411<LicenseDialogViewModel>();
            Check(log, change is { IsEdit: true, Heading: "Key", KeyShown: false, MaskedKey: "•••• •••• 0L2D", ShowGame: true, ShowProgram: false, Account: "player.one@example.com" }
                       && change.Game.Id == null,
                "Change: the key hidden until it's asked for; Games' games to pick from");
            if (change != null)
            {
                change.ShowKeyCommand.Execute(null);
                Check(log, change is { KeyShown: true, Key: "CK9QZ-7TT4M-P0L2D" }, "Show and change it: the key");
                change.Game = change.Games.First(g => g.Name == LicenseGame200);
                change.SaveCommand.Execute(null);
            }
            await changing;
            Check(log, page.Selected?.GameId == game.Id && page.HasGame && page.GameName == LicenseGame200, $"the game it's for: {page.GameName}");
            page.OpenGameCommand.Execute(null);
            await Until(() => vm.Shell!.CurrentPage is GamesViewModel g && g.Selected?.Id == game.Id, 100);
            Check(log, vm.Shell!.CurrentPage is GamesViewModel { Selected: { } opened } && opened.Id == game.Id, "Open in Games: the game");

            // ----- to redeem: redeemed, given away -----
            page = await PageAsync<LicensesViewModel>(vm, "Licenses", "redeem");
            await Until(() => page.Show == LicenseState.ToRedeem && page.Keys.Count == 2, 50);
            Check(log, page.Keys.Select(k => k.Name).SequenceEqual(["Starfall Rally", "Mossy Hollow"]) && page.Selected?.Id == starfall.Id && page.IsToRedeem
                       && page.EndText == $"Redeem it by {Format.Date(today.AddDays(5))} — in 5 days" && page.EndIsWarning
                       && page.Keys[0].SideText == "redeem it within 5 days · from a winter bundle" && page.Subtitle == "Game · to redeem · from a winter bundle",
                $"Ctrl+K “Keys to redeem”: the nearest day first — {page.EndText}");
            toasts.Toasts.Clear();
            await page.RedeemedCommand.ExecuteAsync(null);
            Check(log, page.Keys.Count == 1 && page.Selected?.Id == mossy.Id && store.Run(db => db.LicenseKeys.First(k => k.Id == starfall.Id)) is { State: LicenseState.InUse, EndsOn: null }
                       && page.MineCount == 4 && Said().Contains("Starfall Rally — redeemed, with your keys now", StringComparison.Ordinal),
                $"Redeemed: with yours now, the next one open — said: {Said()}");
            toasts.Toasts.LastOrDefault(t => t.Message.StartsWith("Starfall Rally — redeemed", StringComparison.Ordinal))?.ActCommand.Execute(null);
            await Until(() => page.Keys.Count == 2 && page.Selected?.Id == starfall.Id, 50);
            Check(log, page.Keys.Count == 2 && page.Selected?.Id == starfall.Id && store.Run(db => db.LicenseKeys.First(k => k.Id == starfall.Id)).EndsOn == today.AddDays(5),
                "Undo: to redeem again, its day back");

            page.OpenCommand.Execute(page.Keys.First(k => k.Id == mossy.Id));
            var giving = page.GiveAwayCommand.ExecuteAsync(null);
            var to = await Dialog1411<PromptDialogViewModel>();
            Check(log, to is { Title: "Given away", ConfirmText: "Given away" }, $"Given away…: {to?.Message}");
            if (to != null)
            {
                to.Value = "Mara";
                to.ConfirmCommand.Execute(null);
            }
            await giving;
            Check(log, page.Keys.Count == 1 && page.GivenCount == 1 && store.Run(db => db.LicenseKeys.First(k => k.Id == mossy.Id)) is { State: LicenseState.GivenAway, GivenTo: "Mara" } g2
                       && g2.GivenOn == today,
                "given away to Mara, today");
            page.SetShowCommand.Execute(LicenseState.GivenAway);
            Check(log, page.Keys.Count == 1 && page.Selected?.Id == mossy.Id && page.IsGiven && page.EndText == $"Given to Mara on {Format.Date(today)}"
                       && page.Keys[0].SideText == $"given to Mara · {Format.Date(today)}" && !page.EndIsWarning,
                $"the ones given away: {page.Keys[0].SideText}");
            await page.NotGivenCommand.ExecuteAsync(null);
            Check(log, page.Keys.Count == 0 && page.IsListEmpty && page.EmptyListText == "None given away." && page.RedeemCount == 2
                       && store.Run(db => db.LicenseKeys.First(k => k.Id == mossy.Id)) is { State: LicenseState.ToRedeem, GivenTo: "", GivenOn: null },
                "Not given after all: to redeem again");

            // ----- deleted, and back -----
            page.SetShowCommand.Execute(LicenseState.InUse);
            toasts.Toasts.Clear();
            await page.DeleteCommand.ExecuteAsync(page.Keys.First(k => k.Id == lumen.Id));
            Check(log, !page.Keys.Any(k => k.Id == lumen.Id) && store.Run(db => db.LicenseKeys.Count(k => k.Id == lumen.Id)) == 0, $"deleted — said: {Said()}");
            toasts.Toasts.LastOrDefault(t => t.Message.StartsWith("Lumen Photo Suite deleted", StringComparison.Ordinal))?.ActCommand.Execute(null);
            await Until(() => page.Selected?.Id == lumen.Id, 50);
            Check(log, page.Selected?.Id == lumen.Id && page.Selected.Key == "LPS-4417-9920-KX7Q", "Undo: back, with its key");

            // ----- found: a key pasted in the filter; search (not by the key) -----
            page.Search = "lps4417-99";
            Check(log, page.Keys.Count == 1 && page.Keys[0].Id == lumen.Id, "a key pasted in the filter: which one it is");
            page.Search = "zzz";
            Check(log, page.Keys.Count == 0 && page.EmptyListText == "None of these match.", "nothing matching: said");
            page.Search = "";
            var index = await Svc<SearchService>().BuildIndexAsync();
            var hits = SearchService.Filter(index, "quillwright");
            Check(log, hits.Any(x => x is { Kind: "Key", Title: "Quillwright Pro", Page: "Licenses" } && x.Parameter is int qid && qid == quill.Id)
                       && !SearchService.Filter(index, "QWP1-88AB").Any(x => x.Kind == "Key"),
                "search finds a key by its name, not by the key itself");

            // ----- Software: a program's keys -----
            vm.Shell!.NavigateTo("Software", program.Id);
            await Until(() => vm.Shell.GetPage<SoftwareViewModel>("Software") is { Selected: { } s } sw && s.Id == program.Id && sw.SelectedKeys.Count == 1, 100);
            var software = vm.Shell.GetPage<SoftwareViewModel>("Software");
            Check(log, software?.SelectedKeys.Count == 1 && software.SelectedKeys[0].Name == "Quillwright Pro", "Software: the program shows its key");
            software?.OpenKeyCommand.Execute(software.SelectedKeys.FirstOrDefault());
            await Until(() => vm.Shell.CurrentPage is LicensesViewModel { Selected: { } open } && open.Id == quill.Id, 100);
            Check(log, vm.Shell.CurrentPage is LicensesViewModel { Selected: { } o } && o.Id == quill.Id, "… and opens it here");
            vm.Shell.NavigateTo("Software", program.Id);
            await Until(() => vm.Shell.GetPage<SoftwareViewModel>("Software")?.Selected?.Id == program.Id, 100);
            vm.Shell.GetPage<SoftwareViewModel>("Software")?.AddKeyCommand.Execute(null);
            var fromSoftware = await Dialog1411<LicenseDialogViewModel>();
            Check(log, fromSoftware is { IsEdit: false, Name: LicenseProgram200, Version: "5.2", Kind: LicenseKind.Software } && fromSoftware.Program.Id == program.Id,
                "Add a key… from Software: its name, version and the program, filled in");
            fromSoftware?.Cancel();
            await Task.Delay(300);

            // ----- Ctrl+N, Esc -----
            page = await PageAsync<LicensesViewModel>(vm, "Licenses", quill.Id);
            await Until(() => page.Selected?.Id == quill.Id, 50);
            page.OnNewShortcut();
            var shortcut = await Dialog1411<LicenseDialogViewModel>();
            Check(log, shortcut is { IsEdit: false, State: LicenseState.InUse }, "Ctrl+N: a new key");
            shortcut?.Cancel();
            await Task.Delay(300);
            Check(log, page.OnEscape() && page.Selected == null && page.ShowPickHint && !page.OnEscape(), "Esc: closed (a word to pick one); again: nothing to close");
            page.OpenCommand.Execute(page.Keys.FirstOrDefault());
        }
        finally
        {
            SecureClipboard.Catcher = null;
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
        }
    }

    // ===== the reminder =====

    private static async Task LicenseRemind200Async(MainWindowViewModel vm, StringBuilder log)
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
            await LicenseClean200Async();
            var renews = new LicenseKey { Name = "Inkwell Studio 5", Renews = true, EndsOn = today.AddDays(10).AddYears(-1) };
            var redeem = new LicenseKey { Name = "Starfall Rally", Kind = LicenseKind.Game, State = LicenseState.ToRedeem, EndsOn = today.AddDays(1), RemindDays = 7 };
            var far = new LicenseKey { Name = "Lumen Photo Suite", EndsOn = today.AddDays(20) };
            var given = new LicenseKey { Name = "Mossy Hollow", Kind = LicenseKind.Game, State = LicenseState.GivenAway, EndsOn = today.AddDays(3), GivenTo = "Mara" };
            var quietOne = new LicenseKey { Name = "Tidewater Notes", EndsOn = today.AddDays(3), RemindDays = -1 };
            var ended = new LicenseKey { Name = "Harbor Lights", EndsOn = today.AddDays(-1) };
            foreach (var k in new[] { renews, redeem, far, given, quietOne, ended }) await store.AddAsync(k);

            var check = typeof(ReminderService).GetMethod("CheckLicensesAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            await (Task)check.Invoke(Svc<ReminderService>(), [today.AddHours(7)])!;
            await Task.Delay(300);
            Check(log, seen.Count == 0, "at seven in the morning: not yet");
            await (Task)check.Invoke(Svc<ReminderService>(), [today.AddHours(9)])!;
            await Task.Delay(400);
            log.AppendLine("  reminders: " + string.Join(" | ", seen.Select(t => $"{t.Title}: {t.Message}")));
            ToastViewModel? Find(string name) => seen.LastOrDefault(t => (t.Title ?? "").EndsWith(name, StringComparison.Ordinal));
            Check(log, Find("Inkwell Studio 5")?.Message == $"Renews on {Format.Date(today.AddDays(10))} — in 10 days", "renews in 10 days (it began a year ago): said");
            Check(log, Find("Starfall Rally")?.Message == $"Redeem it by {Format.Date(today.AddDays(1))} — tomorrow", "to redeem by tomorrow: said");
            Check(log, Find("Lumen Photo Suite") == null && Find("Mossy Hollow") == null && Find("Tidewater Notes") == null && Find("Harbor Lights") == null,
                "20 days away, given away, no reminder, ended yesterday: nothing");
            int count = seen.Count;
            await (Task)check.Invoke(Svc<ReminderService>(), [today.AddHours(10)])!;
            await Task.Delay(300);
            Check(log, seen.Count == count, "each said once");
            var bell = Svc<NotificationService>().Items.FirstOrDefault(e => e.Title?.EndsWith("Inkwell Studio 5", StringComparison.Ordinal) == true);
            Check(log, bell is { Page: "Licenses" } && bell.Parameter is int p && p == renews.Id, "kept in the bell: Open goes to the key");
            vm.Shell!.NavigateTo("Licenses", renews.Id);
            await Until(() => vm.Shell.GetPage<LicensesViewModel>("Licenses")?.Selected?.Id == renews.Id, 60);
            Check(log, vm.Shell.GetPage<LicensesViewModel>("Licenses")?.Selected?.Id == renews.Id, "Open: the key");
        }
        finally
        {
            toasts.Toasts.CollectionChanged -= Record;
            (settings.ReminderSound, settings.QuietHours, settings.RemindedKeys) = (sound, quiet, keys);
        }
    }

    // ===== the look =====

    private static async Task LicenseLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        var dialogs = Svc<DialogService>();
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        try
        {
            await SplitReset200(vm);
            await LicenseClean200Async();
            await Svc<Ledger>().SeedAsync();
            Svc<ToastService>().Toasts.Clear();
            var program = new SoftwareItem { Kind = SoftwareKind.Program, Name = LicenseProgram200, Version = "5.2" };
            await store.AddAsync(program);
            var game = new Game { Title = LicenseGame200, Status = GameStatus.Playing };
            await store.AddAsync(game);
            var paid = await Svc<Ledger>().AddAsync(new EntryDraft
            {
                Date = today.AddMonths(-11).AddDays(-6), Amount = 89, Direction = EntryDirection.Expense, Note = "A licence: Inkwell Studio 5",
                AccountId = (await Svc<Ledger>().LoadAsync()).DefaultAccount?.Id
            });
            var inkwell = new LicenseKey
            {
                Name = "Inkwell Studio 5", Key = "IWS5-K29D-LM4P-8RTN-QQ7V", Account = "reader@example.com", Store = "the maker's site", Version = "5.2", Seats = 3,
                InstalledOn = "Study PC\nOld laptop", BoughtOn = paid.Date, MoneyEntryId = paid.Id, Renews = true, EndsOn = paid.Date.AddYears(1), SoftwareItemId = program.Id,
                Color = "teal", Notes = "The yearly plan — the brushes pack came with it."
            };
            var keys = new[]
            {
                inkwell,
                new LicenseKey { Name = "Lumen Photo Suite", Key = "LPS-4417-9920-KX7Q", Seats = 1, InstalledOn = "Study PC", Store = "the maker's site", Version = "2024", BoughtOn = today.AddYears(-2).AddDays(40), Price = 79, Color = "orange" },
                new LicenseKey { Name = "Cinder Keep", Kind = LicenseKind.Game, Key = "CK9QZ-7TT4M-P0L2D", Store = "Pinewood Games", Account = "player.one@example.com", GameId = game.Id, Color = "sky" },
                new LicenseKey { Name = "Brightline Backup", Key = "BB-20-7716-4430", Seats = 2, InstalledOn = "Study PC\nOld laptop\nThe den's mini PC", Store = "Brightline", Color = "green" },
                new LicenseKey { Name = "Tidewater Notes", Key = "TWN-1180-5521", EndsOn = today.AddDays(-50), Store = "the maker's site", Color = "slate" },
                new LicenseKey { Name = "Starfall Rally", Kind = LicenseKind.Game, State = LicenseState.ToRedeem, Key = "SR-2X9K-QQ41-7VBN", From = "a winter bundle", EndsOn = today.AddDays(5), Color = "amber" },
                new LicenseKey { Name = "Mossy Hollow", Kind = LicenseKind.Game, State = LicenseState.ToRedeem, Key = "MH-7Q2P-0XKD-91TZ", From = "a winter bundle", Color = "green" },
                new LicenseKey { Name = "Harbor Lights", Kind = LicenseKind.Game, State = LicenseState.ToRedeem, Key = "HL-55QX-2PZ7-0LMA", From = "a gift from a friend", EndsOn = today.AddDays(70), Color = "sky" },
            };
            foreach (var k in keys) await store.AddAsync(k);

            var page = await PageAsync<LicensesViewModel>(vm, "Licenses", inkwell.Id);
            await Until(() => page.Selected?.Id == inkwell.Id && page.HasPaid, 100);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "licenses.png"));
            Check(log, page.Keys.Count == 5 && page.RedeemCount == 3 && page.HasLinks && page.HasPaid && page.Computers.Count == 2,
                $"the look: {page.Caption}; {page.EndText}; {page.PaidText}");

            page.SetShowCommand.Execute(LicenseState.ToRedeem);
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "licenses-dark.png"));
            Check(log, page.Selected?.Name == "Starfall Rally" && page.EndIsWarning, $"to redeem, in the dark: {page.EndText}");
            settings.Theme = theme;

            page.SetShowCommand.Execute(LicenseState.InUse);
            var making = page.New();
            var make = await Dialog1411<LicenseDialogViewModel>();
            if (make != null)
            {
                make.Name = "Quillwright Pro";
                make.Key = "QWP1-88AB-CD92-EE01";
                make.Account = "reader@example.com";
                make.Store = "the maker's site";
                make.Version = "3";
                make.MoreSeatsCommand.Execute(null);
                make.InstalledOn = "Study PC";
                make.EndMode = "renews";
                make.EndsOn = today.AddMonths(12);
                make.PriceText = "59.90";
                make.AddToMoney = true;
                make.SetColorCommand.Execute("green");
            }
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "license-dialog.png"));
            make?.Cancel();
            await making;
            Check(log, page.MineCount == 5 && !page.Keys.Any(k => k.Name == "Quillwright Pro"), "the dialog, cancelled: nothing added");
        }
        finally
        {
            settings.Theme = theme;
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
        }
    }
}
#endif
