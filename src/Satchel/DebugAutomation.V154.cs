#if DEBUG
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Media;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// Version 1.5.4 checks (<c>--debug-v154-test &lt;dir&gt;</c>, <c>--debug-v154-only part,part</c>): the Vault's accounts folded
/// (Collapse all / Expand all, remembered; one account alone stays open; one the health filter points at stays open; copy
/// from a folded card — checked without touching the clipboard), and the File vault's Documents (kinds with their own
/// details and warning times, the documents view grouped by kind, files dropped on a kind coming in as it, "not a document"
/// with Undo, a contract's date to cancel by, the reminders), the list in groups that fold (by section, kind, document,
/// month — remembered), the side panel's groups that fold, screenshots. Made-up names only (the repo is public).
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V154TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1900;
        window.Height = 1150;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.HiddenTabs = "";
        settings.Current.ConfirmDeletes = true;
        settings.Current.AutoLockMinutes = 0;
        settings.Current.LockOnSessionLock = false; // Windows locking itself mid-run must not lock the test's vault
        settings.Current.VaultAccountsFolded = false;
        settings.Current.FilesGroupBy = "none";
        settings.Current.FilesFoldedGroups = "";
        settings.Current.FilesFoldedSide = "";
        settings.Current.ExpiryRemindDays = 30;
        settings.Current.FilesView = "Grid";
        await Task.Delay(300);
        UiCommands.LinkCatcher = _ => { };
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Vault: accounts folded", () => Vault154Async(window, vm, dir, log)),
                         ("File vault: documents", () => Documents154Async(window, vm, dir, log)),
                         ("File vault: groups that fold", () => Groups154Async(window, vm, dir, log)),
                         ("File vault: reminders", () => Reminders154Async(log)),
                         ("Screenshots", () => Shots154Async(window, vm, dir, log)),
                     })
            {
                if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v154-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                File.WriteAllText(Path.Combine(dir, "v154.txt"), log.ToString());
            }
        }
        finally { UiCommands.LinkCatcher = null; }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v154.txt"), log.ToString());
    }

    // ===== the Vault =====

    private static async Task Vault154Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var settings = Svc<SettingsService>().Current;
        var harbour = new VaultProfile { Name = "Harbour Mail", Color = "teal" };
        var solo = new VaultProfile { Name = "Solo Shop", Color = "amber" };
        await store.AddRangeAsync(new[] { harbour, solo });
        await store.AddRangeAsync(new[]
        {
            new VaultAccount { ProfileId = harbour.Id, Kind = AccountKind.Login, Label = "Work", Username = "dock.worker", Password = "Correct-Horse-Battery-91!", SortOrder = 1 },
            new VaultAccount { ProfileId = harbour.Id, Kind = AccountKind.Login, Label = "Personal", Email = "lantern@example.org", Password = "abc", SortOrder = 2 },
            new VaultAccount { ProfileId = harbour.Id, Kind = AccountKind.Login, Label = "Old one", Username = "keeper", Password = "Another-Long-Pass-77?", SortOrder = 3 },
            new VaultAccount { ProfileId = solo.Id, Kind = AccountKind.Login, Label = "Shop", Username = "buyer", Password = "Shop-Pass-2026-River!", SortOrder = 1 },
        });
        var vault = await PageAsync<VaultViewModel>(vm, "Vault", null, 1200);
        await Until(() => vault.Profiles.Any(p => p.Name == "Harbour Mail"), 50);
        vault.SelectedProfile = vault.Profiles.First(p => p.Name == "Harbour Mail");
        await Task.Delay(300);
        Check(log, vault.Accounts.Count == 3 && vault.Accounts.All(a => a.IsExpanded) && vault.FoldText == "Collapse all" && vault.CanFold && vault.FoldGlyph == Glyphs.ChevronUp,
            $"three accounts, all open as before — \"{vault.FoldText}\" above them");
        vault.ToggleFoldAllCommand.Execute(null);
        Check(log, vault.Accounts.All(a => !a.IsExpanded) && settings.VaultAccountsFolded && vault.FoldText == "Expand all" && vault.FoldGlyph == Glyphs.ChevronDown,
            "Collapse all: every card down to its name — and it's remembered");
        var personal = vault.Accounts.First(a => a.Account.Label == "Personal");
        var work = vault.Accounts.First(a => a.Account.Label == "Work");
        Check(log, work.HasUserName && work.HasPassword && work.UserNameTip == "Copy the user name" && personal.HasUserName && personal.UserNameTip == "Copy the email"
                   && work.CopyUserNameCommand.CanExecute(null) && work.CopyPasswordCommand.CanExecute(null),
            "a folded card copies the user name (or the email) and the password without opening (the copy itself isn't run: tests never touch the clipboard)");
        Capture(window, Path.Combine(dir, "vault-folded.png"));
        vault.SelectedProfile = vault.Profiles.First(p => p.Name == "Solo Shop");
        await Task.Delay(300);
        Check(log, vault.Accounts.Count == 1 && vault.Accounts[0].IsExpanded && !vault.CanFold, "a profile with one account shows it open (nothing to fold)");
        vault.SelectedProfile = vault.Profiles.First(p => p.Name == "Harbour Mail");
        await Task.Delay(300);
        Check(log, vault.Accounts.All(a => !a.IsExpanded), "back to the three: they open folded");
        vault.Accounts[1].ToggleExpandedCommand.Execute(null);
        Check(log, vault.Accounts[1].IsExpanded && vault.FoldText == "Collapse all", "one opened by hand: the button says Collapse all again");
        // the health filter points at the weak one: it opens, the rest stay folded
        await Until(() => vault.WeakFilter.Count > 0, 50);
        vault.SelectedFilter = vault.WeakFilter;
        await Task.Delay(400);
        if (vault.SelectedProfile?.Name != "Harbour Mail" && vault.Profiles.FirstOrDefault(p => p.Name == "Harbour Mail") is { } hp) vault.SelectedProfile = hp;
        await Task.Delay(300);
        var weak = vault.Accounts.FirstOrDefault(a => a.Account.Label == "Personal");
        Check(log, weak is { IsHighlighted: true, IsExpanded: true } && vault.Accounts.Where(a => a.Account.Label != "Personal").All(a => !a.IsExpanded),
            $"Weak passwords: the weak account stands open and marked, the others folded ({vault.WeakFilter.Count} weak)");
        vault.SelectedFilter = vault.AllFilter;
        await Task.Delay(300);
        vault.SelectedProfile = vault.Profiles.First(p => p.Name == "Harbour Mail");
        await Task.Delay(300);
        vault.ToggleFoldAllCommand.Execute(null);
        if (vault.Accounts.Any(a => !a.IsExpanded)) vault.ToggleFoldAllCommand.Execute(null);
        Check(log, vault.Accounts.All(a => a.IsExpanded) && !settings.VaultAccountsFolded, "Expand all: everything open again, and that's remembered too");
    }

    // ===== documents =====

    private static readonly byte[] FakePdf154 = Encoding.ASCII.GetBytes("%PDF-1.4\n% made-up test document\n1 0 obj << >> endobj\ntrailer << >>\n%%EOF\n");

    private static async Task<VaultFile> AddFile154(string name, byte[] bytes, string folder = "")
    {
        var (file, _) = await Svc<FileVault>().AddBytesAsync(bytes, name, folder);
        return file;
    }

    private static async Task Documents154Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var fv = Svc<FileVault>();
        await fv.SaveSectionAsync(new VaultSection { Name = "IDs", Icon = Glyphs.ContactCard, Color = "blue", SortOrder = 1 });
        await fv.SaveSectionAsync(new VaultSection { Name = "Network", Icon = Glyphs.Wifi, Color = "sky", SortOrder = 2 });
        var today = DateTime.Today;
        var passport = await AddFile154("passport-lantern.pdf", FakePdf154.Concat(Encoding.ASCII.GetBytes("1")).ToArray(), "IDs");
        passport.Document.Type = "passport";
        passport.Document.Holder = "Ana";
        passport.Document.Number = "P1234567";
        passport.Document.IssuedBy = "Harbour City office";
        passport.Document.IssuedOn = today.AddYears(-9);
        passport.Document.Steps = "Two photos, the old passport, the fee at the counter";
        passport.ExpiresAt = today.AddDays(150);
        var idCard = await AddFile154("id-card-front.png", Png151(320, 200, Colors.SteelBlue, Colors.LightSkyBlue), "IDs");
        idCard.Document.Type = "id";
        idCard.Document.Holder = "Ana";
        idCard.ExpiresAt = today.AddDays(400);
        var contract = await AddFile154("gym-contract.pdf", FakePdf154.Concat(Encoding.ASCII.GetBytes("2")).ToArray());
        contract.Document.Type = "contract";
        contract.Document.IssuedBy = "Iron Gym";
        contract.Document.NoticeDays = 30;
        contract.Document.AutoRenews = true;
        contract.ExpiresAt = today.AddDays(40);
        var laptop = await AddFile154("laptop-receipt.pdf", FakePdf154.Concat(Encoding.ASCII.GetBytes("3")).ToArray());
        laptop.Document.Type = "warranty";
        laptop.Document.Product = "Laptop";
        laptop.Document.PriceInput = "899";
        laptop.Document.IssuedBy = "Byte Store";
        laptop.ExpiresAt = today.AddDays(700);
        var wifi = await AddFile154("home-wifi.conf", Encoding.UTF8.GetBytes("[network]\nssid=made-up\n"), "Network");
        var notes = await AddFile154("notes.txt", Encoding.UTF8.GetBytes("made-up notes"));
        notes.ExpiresAt = today.AddDays(150);
        await fv.SaveAsync([passport, idCard, contract, laptop, notes]);
        Check(log, passport.IsDocument && passport.DocumentLine == "Passport · Ana" && passport.Document.Lead == 180 && laptop.Document.Price == 899m && !wifi.IsDocument
                   && passport.SecondLine == "Passport · Ana" && idCard.ExpiryText.StartsWith("Valid until", StringComparison.Ordinal) && laptop.ExpiryText.StartsWith("Warranty until", StringComparison.Ordinal),
            $"documents have a kind and details of their own: {passport.DocumentLine}, warned {passport.Document.Lead} days ahead; the laptop's warranty cost {laptop.Document.Price}");
        Check(log, passport.ExpiresSoon && !notes.ExpiresSoon && contract.CancelBy == today.AddDays(10) && contract.CancelByText.StartsWith("Cancel by", StringComparison.Ordinal) && contract.IsDocumentDue
                   && !idCard.IsDocumentDue,
            $"a passport 150 days from its end counts as expiring (it warns six months ahead), a plain file 150 days out doesn't; the gym contract: {contract.CancelByText}");

        var files = await PageAsync<FilesViewModel>(vm, "Files", null, 1200);
        await files.LoadAsync();
        await Task.Delay(300);
        var docs = files.DocumentFilters;
        Check(log, docs.Count == 5 && docs[0].Title == "All documents" && docs[0].Count == 4
                   && docs.Skip(1).Select(d => d.Title).SequenceEqual(["ID cards", "Passports", "Contracts", "Warranties"]),
            $"the side panel's Documents: {string.Join(", ", docs.Select(d => $"{d.Title} ({d.Count})"))}");
        files.SelectFilterCommand.Execute(docs[0]);
        await Task.Delay(300);
        Check(log, files.IsDocumentView && files.Visible.Count == 4 && files.IsGrouped && files.GroupBy == "document"
                   && files.Groups.Select(g => g.Title).SequenceEqual(["ID cards", "Passports", "Contracts", "Warranties"]),
            $"All documents: four, in groups by kind ({string.Join(", ", files.Groups.Select(g => $"{g.Title} {g.CountText}"))})");
        Check(log, files.DocumentSummary.StartsWith("4 documents", StringComparison.Ordinal) && files.DocumentSummary.Contains("cancel Contract (Iron Gym) by", StringComparison.Ordinal)
                   && files.DocumentSummary.Contains("next to run out: Contract (Iron Gym)", StringComparison.Ordinal),
            $"its summary: {files.DocumentSummary}");
        var expiring = files.MainFilters.First(f => f.Key == "expiring");
        Check(log, expiring.Count == 1, $"Expiring: the passport only — each document by its own warning time ({expiring.Count})");

        // dropped on a kind of document: it comes in as one
        files.SelectFilterCommand.Execute(docs.First(d => d.Title == "Warranties"));
        await Task.Delay(300);
        var kettle = Path.Combine(dir, "kettle-receipt.pdf");
        File.WriteAllBytes(kettle, FakePdf154.Concat(Encoding.ASCII.GetBytes("kettle")).ToArray());
        await files.ImportFilesAsync([kettle]);
        await Task.Delay(500);
        var added = files.Visible.FirstOrDefault(f => f.FileName == "kettle-receipt.pdf");
        Check(log, added is { IsDocument: true } && added.Document.Type == "warranty" && files.DocumentFilters.First(d => d.Title == "Warranties").Count == 2,
            "a file dropped on Warranties comes in as a warranty");

        // a file becomes a document, then not, then Undo
        files.SelectFilterCommand.Execute(files.MainFilters[0]);
        await Task.Delay(300);
        var wifiFile = files.Visible.First(f => f.FileName == "home-wifi.conf");
        files.SelectCommand.Execute(wifiFile);
        await Task.Delay(200);
        Check(log, !files.IsSelectedDocument, "a settings file isn't a document");
        files.MakeDocumentCommand.Execute("other");
        await Task.Delay(200);
        Check(log, wifiFile.IsDocument && files.IsSelectedDocument && wifiFile.DocumentLine == "Other document", "picking a kind makes it a document");
        var toasts = Svc<ToastService>();
        files.ClearDocumentCommand.Execute(null);
        await Task.Delay(200);
        var undo = toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && t.Message.Contains("isn't a document", StringComparison.Ordinal));
        Check(log, !wifiFile.IsDocument && undo != null, "Not a document: its details go, with Undo");
        undo?.ActCommand.Execute(null);
        await Task.Delay(300);
        Check(log, wifiFile.IsDocument && wifiFile.Document.Type == "other", "Undo: a document again");
        await files.FlushAsync();
        var fromDb = (await fv.LoadAsync()).First(f => f.Id == passport.Id);
        var wifiDb = (await fv.LoadAsync()).First(f => f.Id == wifiFile.Id);
        Check(log, fromDb.Document.Number == "P1234567" && fromDb.Document.Holder == "Ana" && fromDb.Document.Steps.StartsWith("Two photos", StringComparison.Ordinal) && wifiDb.IsDocument,
            "kept in the database (encrypted with the file's details) — read back the same");
        files.MakeDocumentCommand.Execute("other");
        files.ClearDocumentCommand.Execute(null);
        await files.FlushAsync();
    }

    // ===== groups =====

    private static async Task Groups154Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var files = await PageAsync<FilesViewModel>(vm, "Files", null, 900);
        files.SelectFilterCommand.Execute(files.MainFilters[0]);
        await Task.Delay(200);
        Check(log, !files.IsGrouped && files.Groups.Count == 0, "All files: no groups until you ask (as before)");
        files.SetGroupByCommand.Execute("section");
        await Task.Delay(200);
        Check(log, files.IsGrouped && files.Groups.Select(g => g.Title).SequenceEqual(["IDs", "Network", "No section"]) && files.GroupText == "Section",
            $"by section, in your order, the files without one last: {string.Join(", ", files.Groups.Select(g => $"{g.Title} ({g.Files.Count})"))}");
        Check(log, files.Visible.SequenceEqual(files.Groups.SelectMany(g => g.Files)), "the list follows the groups' order (the viewer's next and previous too)");
        var ids = files.Groups.First(g => g.Title == "IDs");
        files.ToggleGroupCommand.Execute(ids);
        Check(log, !ids.IsExpanded && settings.FilesFoldedGroups.Contains("section:IDs", StringComparison.Ordinal), "a group folds — remembered");
        files.SelectFilterCommand.Execute(files.MainFilters.First(f => f.Key == "favorites"));
        files.SelectFilterCommand.Execute(files.MainFilters[0]);
        await Task.Delay(200);
        Check(log, files.Groups.First(g => g.Title == "IDs").IsExpanded == false && files.Groups.First(g => g.Title == "Network").IsExpanded, "after going elsewhere and back: still folded");
        files.FoldAllGroupsCommand.Execute(null);
        Check(log, files.Groups.All(g => !g.IsExpanded), "Fold every group");
        files.FoldAllGroupsCommand.Execute(null);
        Check(log, files.Groups.All(g => g.IsExpanded), "and open them all");
        files.SetGroupByCommand.Execute("kind");
        await Task.Delay(200);
        Check(log, files.Groups.Count >= 3 && files.GroupText == "Kind of file", $"by kind of file: {string.Join(", ", files.Groups.Select(g => g.Title))}");
        files.SetGroupByCommand.Execute("month");
        await Task.Delay(200);
        Check(log, files.Groups.Count == 1 && files.Groups[0].Title == DateTime.Today.ToString("MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture),
            $"by month added: {files.Groups.FirstOrDefault()?.Title}");
        files.SetGroupByCommand.Execute("document");
        await Task.Delay(200);
        Check(log, files.Groups.Last().Title == "Not a document" && files.Groups.First().Title == "ID cards", "by kind of document: the rest last as \"Not a document\"");
        files.SelectFilterCommand.Execute(files.MainFilters.First(f => f.Key == "deleted"));
        await Task.Delay(200);
        Check(log, !files.IsGrouped, "Recently deleted is never grouped");
        files.SelectFilterCommand.Execute(files.MainFilters[0]);
        files.SetGroupByCommand.Execute("none");
        await Task.Delay(200);
        Check(log, !files.IsGrouped, "No groups again");

        // the side panel's groups fold (the chosen entry stays in sight)
        var network = files.Folders.First(f => f.Title == "Network");
        files.SelectFilterCommand.Execute(network);
        await Task.Delay(200);
        files.ToggleSideCommand.Execute("sections");
        Check(log, files.SectionsFolded && files.Folders.Where(f => f.Title != "Network").All(f => f.IsFoldedAway) && !network.IsFoldedAway
                   && settings.FilesFoldedSide.Contains("sections", StringComparison.Ordinal),
            "Sections folded: only the open one stays in sight — remembered");
        files.ToggleSideCommand.Execute("documents");
        Check(log, files.DocumentsFolded && files.DocumentFilters.All(f => f.IsFoldedAway), "Documents folded");
        files.ToggleSideCommand.Execute("documents");
        files.ToggleSideCommand.Execute("sections");
        Check(log, !files.SectionsFolded && !files.DocumentsFolded && files.Folders.All(f => !f.IsFoldedAway), "and open again");
    }

    // ===== reminders =====

    private static async Task Reminders154Async(StringBuilder log)
    {
        var reminders = Svc<ReminderService>();
        var toasts = Svc<ToastService>();
        var settings = Svc<SettingsService>().Current;
        settings.RemindedKeys = [];
        settings.ExpiryRemindDays = 30;
        var seen = new List<ToastViewModel>();
        void Record(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null) seen.AddRange(e.NewItems.OfType<ToastViewModel>());
        }
        toasts.Toasts.CollectionChanged += Record;
        try
        {
            var check = typeof(ReminderService).GetMethod("CheckExpiryAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            await (Task)check.Invoke(reminders, null)!;
            await Task.Delay(300);
            string All() => string.Join(" | ", seen.Select(t => $"{t.Title}: {t.Message}"));
            log.AppendLine("  toasts: " + All());
            Check(log, seen.Any(t => t.Message.StartsWith("Passport (Ana) runs out in 150 days", StringComparison.Ordinal)), "the passport, 150 days ahead (it warns six months before)");
            Check(log, seen.Any(t => t.Message.StartsWith("Contract (Iron Gym): cancel by", StringComparison.Ordinal) && t.Message.Contains("in 10 days", StringComparison.Ordinal) && t.Message.Contains("renew", StringComparison.Ordinal)),
                "the gym contract: cancel by in 10 days if it shouldn't renew");
            Check(log, !seen.Any(t => (t.Title ?? "").Contains("id-card", StringComparison.Ordinal) || t.Message.StartsWith("ID card", StringComparison.Ordinal))
                       && !seen.Any(t => (t.Title ?? "").Contains("notes.txt", StringComparison.Ordinal)) && !seen.Any(t => t.Message.StartsWith("Warranty", StringComparison.Ordinal)),
                "nothing yet for the ID card (400 days), the warranty (700) or the plain file (150 days, past the usual month)");
            int before = seen.Count;
            await (Task)check.Invoke(reminders, null)!;
            await Task.Delay(200);
            Check(log, seen.Count == before, "each said once");
        }
        finally { toasts.Toasts.CollectionChanged -= Record; }
    }

    // ===== screenshots =====

    private static async Task Shots154Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var files = await PageAsync<FilesViewModel>(vm, "Files", null, 900);
        files.SelectFilterCommand.Execute(files.DocumentFilters[0]);
        await Task.Delay(400);
        var passport = files.Visible.FirstOrDefault(f => f.FileName == "passport-lantern.pdf");
        if (passport != null) files.SelectCommand.Execute(passport);
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "documents.png"));
        var contract = files.Visible.FirstOrDefault(f => f.FileName == "gym-contract.pdf");
        if (contract != null) files.SelectCommand.Execute(contract);
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "documents-contract.png"));
        files.SelectCommand.Execute(null);
        files.ShowListCommand.Execute(null);
        files.SelectFilterCommand.Execute(files.MainFilters[0]);
        files.SetGroupByCommand.Execute("section");
        files.ToggleSideCommand.Execute("kinds");
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "files-grouped-list.png"));
        files.ToggleSideCommand.Execute("kinds");
        files.ShowGridCommand.Execute(null);
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "files-grouped-cards.png"));
        files.SetGroupByCommand.Execute("none");
        window.Width = 1100;
        files.SelectFilterCommand.Execute(files.DocumentFilters[0]);
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "documents-narrow.png"));
        window.Width = 1900;
        await Task.Delay(300);
        Check(log, true, "screenshots taken");
    }
}
#endif
