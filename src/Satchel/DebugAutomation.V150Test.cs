#if DEBUG
using System.Collections.Specialized;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Poker;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.5.0 checks (<c>--debug-v150-test &lt;dir&gt;</c>): the checklist editor after its speed-up (the note is written
/// when it saves; ticking moves only the item and what's under it), the fewest moves for a new order, Watching's sections of
/// your own and "Not completed", the File vault's sections and invoices, documents from the vault in Money (entries, bills,
/// loans), mail and videos on demand, F5, the invoices on the Calendar, and the starting hands report as a PDF.
/// Made-up names only (the repo is public).
/// </summary>
internal static partial class DebugAutomation
{
    private const BindingFlags Hidden150 = BindingFlags.Instance | BindingFlags.NonPublic;

    private static async Task V150TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.HiddenTabs = "";
        settings.Current.ConfirmDeletes = true;
        settings.Current.AutoLockMinutes = 0;
        await Task.Delay(300);
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("The fewest moves for a new order", () => { Reorder150(log); return Task.CompletedTask; }),
                     ("Checklist notes after the speed-up", () => Checklist150Async(window, vm, dir, log)),
                     ("Mail and videos on demand, F5", () => OnDemand150Async(window, vm, dir, log)),
                     ("Watching: sections of your own, Not completed", () => Watching150Async(window, vm, dir, log)),
                     ("File vault: sections and invoices", () => Vault150Async(window, vm, dir, log)),
                     ("Money: documents from the vault", () => MoneyDocs150Async(window, vm, dir, log)),
                     ("Spin & Go: the starting hands report", () => Report150Async(window, vm, dir, log)),
                 })
        {
            if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v150-only").Skip(1).FirstOrDefault() is { } only
                && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            File.WriteAllText(Path.Combine(dir, "v150.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v150.txt"), log.ToString());
    }

    // ===== Reorder.Apply =====

    private sealed class Box150(string name)
    {
        public string Name { get; } = name;
        public override string ToString() => Name;
    }

    private static void Reorder150(StringBuilder log)
    {
        var rng = new Random(150);
        int worst = 0;
        bool allRight = true;
        for (int round = 0; round < 200; round++)
        {
            int n = rng.Next(1, 40);
            var items = new System.Collections.ObjectModel.ObservableCollection<Box150>(Enumerable.Range(0, n).Select(i => new Box150("x" + i)));
            var order = items.OrderBy(_ => rng.Next()).ToList();
            if (round % 3 == 0)
            {
                // a block moved: what checklists do
                order = items.ToList();
                int start = rng.Next(n), size = rng.Next(1, n - start + 1), at = rng.Next(0, n - size + 1);
                var block = order.Skip(start).Take(size).ToList();
                order.RemoveRange(start, size);
                order.InsertRange(at, block);
            }
            int moves = 0;
            items.CollectionChanged += (_, e) => { if (e.Action == NotifyCollectionChangedAction.Move) moves++; };
            Reorder.Apply(items, order);
            allRight &= items.SequenceEqual(order);
            int changed = order.Count - LisLength150(order.Select(o => int.Parse(o.Name[1..])).ToList());
            worst = Math.Max(worst, moves - changed);
        }
        Check(log, allRight, "200 random new orders come out right");
        Check(log, worst <= 0, $"never more moves than items out of place (worst extra: {worst})");
        var list = new System.Collections.ObjectModel.ObservableCollection<Box150>(Enumerable.Range(0, 300).Select(i => new Box150("x" + i)));
        int count = 0;
        list.CollectionChanged += (_, e) => { if (e.Action == NotifyCollectionChangedAction.Move) count++; };
        var target = list.Skip(3).Take(2).ToList();
        var wanted = list.Where(x => !target.Contains(x)).Concat(target).ToList();
        Reorder.Apply(list, wanted);
        Check(log, count == 2 && list.SequenceEqual(wanted), $"two items moved to the end of 300: {count} moves");
    }

    private static int LisLength150(List<int> seq)
    {
        var tails = new List<int>();
        foreach (var x in seq)
        {
            int i = tails.BinarySearch(x);
            if (i < 0) i = ~i;
            if (i == tails.Count) tails.Add(x); else tails[i] = x;
        }
        return tails.Count;
    }

    // ===== checklist notes =====

    private static async Task Checklist150Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var notes = await PageAsync<NotesViewModel>(vm, "Notes", wait: 1000);
        await notes.NewNoteCommand.ExecuteAsync(NoteType.Checklist);
        await Task.Delay(700);
        var ed = notes.Editor!;
        ed.Note.Title = "Garden jobs";
        ed.NewItemText = string.Join("\n", Enumerable.Range(1, 40).Select(i => i % 4 == 0 ? $"  detail {i}" : $"Job {i}"));
        ed.AddItemCommand.Execute(null);
        await Task.Delay(300);
        await ed.SaveAsync();
        Check(log, ed.Items.Count == 40 && Note.ParseItems(ed.Note.Content).Count == 40, $"pasted forty lines: {ed.Items.Count} items, saved");
        // typing changes the item, not the note, until it saves
        var before = ed.Note.Content;
        ed.Items[1].Text += " — and the hedge";
        Check(log, ReferenceEquals(before, ed.Note.Content), "typing in an item doesn't rewrite the note on every key");
        await Until(() => !ReferenceEquals(before, ed.Note.Content), 30);
        Check(log, Note.ParseItems(ed.Note.Content)[1].Text.EndsWith("the hedge", StringComparison.Ordinal), "the note has the text once it saves (after the pause)");
        // the hidden rich-text editor of a checklist note gets nothing
        var rich = FindVisuals<RichTextEditor>(window).FirstOrDefault(r => r.Name == "Rich");
        Check(log, rich != null && rich.ContentText.Length == 0 && !rich.IsVisible, $"the hidden rich-text editor isn't fed the checklist ({rich?.ContentText.Length} chars)");
        // ticking a top item: only it and what's under it move
        int moves = 0;
        NotifyCollectionChangedEventHandler count = (_, e) => { if (e.Action == NotifyCollectionChangedAction.Move) moves++; };
        var job1 = ed.Items.First(i => i.Text == "Job 1");
        var job3 = ed.Items.First(i => i.Text == "Job 3");
        job1.IsChecked = true; // done: at the bottom
        int under = ChecklistTree.SubtreeEnd(ed.Items, ed.Items.IndexOf(job3)) - ed.Items.IndexOf(job3);
        ed.Items.CollectionChanged += count;
        job3.IsChecked = true;
        ed.Items.CollectionChanged -= count;
        Check(log, moves == under && ed.Items.Skip(ed.Items.Count - under).First() == job3 && ed.Items.Skip(ed.Items.Count - under).All(i => i.IsChecked),
            $"ticking Job 3 moves it and its {under - 1} sub-item(s) to the bottom in {moves} move(s)");
        moves = 0;
        ed.Items.CollectionChanged += count;
        job3.IsChecked = false;
        ed.Items.CollectionChanged -= count;
        Check(log, moves == under && !job3.IsChecked && ed.Items.IndexOf(job3) < ed.Items.IndexOf(job1), $"unticked, it comes back above the done ones ({moves} move(s))");
        // Enter, Backspace, Clear done
        var made = ed.InsertAfter(ed.Items[0]);
        made.Text = "New job";
        Check(log, ed.Items[1] == made, "Enter adds the next item right under");
        ed.RemoveAndFocusPrevious(made);
        Check(log, !ed.Items.Contains(made), "Backspace on an empty item removes it");
        ed.Items[0].IsChecked = true;
        ed.Items[4].IsChecked = true;
        int done = ed.Items.Count(i => i.IsChecked);
        ed.ClearCompletedCommand.Execute(null);
        Check(log, ed.Items.All(i => !i.IsChecked) && ed.Items.Count == 40 - done, $"Clear done takes the {done} done items away in one go");
        await notes.FlushAsync();
        Check(log, Note.ParseItems(ed.Note.Content).Count == ed.Items.Count && ed.CheckedCount == 0, "saved after leaving (Flush writes the list into the note)");
        // a code note: its text in the box, not in the hidden editor
        await notes.NewNoteCommand.ExecuteAsync(NoteType.Code);
        await Task.Delay(500);
        notes.Editor!.Note.Content = "for i in range(3):\n    print(i)";
        await Task.Delay(200);
        rich = FindVisuals<RichTextEditor>(window).FirstOrDefault(r => r.Name == "Rich");
        Check(log, rich != null && rich.ContentText.Length == 0, "a code note doesn't feed the hidden rich-text editor either");
        notes.Editor!.Note.Title = "Loop";
        await notes.FlushAsync();
        // a text note still works with the editor
        await notes.NewNoteCommand.ExecuteAsync(NoteType.Text);
        await Task.Delay(700);
        rich = FindVisuals<RichTextEditor>(window).FirstOrDefault(r => r.Name == "Rich" && r.IsVisible);
        if (rich != null)
        {
            rich.Editor.Document.Blocks.Add(RichTextEditor.CheckItem("Water the roses", false));
            rich.Flush();
        }
        notes.Editor!.Note.Title = "Roses";
        await notes.FlushAsync();
        Check(log, notes.Editor!.Note.PlainText.Contains("Water the roses", StringComparison.Ordinal), "a text note's editor still saves into the note");
        Check(log, notes is IKeepAlivePage, "Notes keeps its page while you're on other tabs");
        await notes.CloseEditorCommand.ExecuteAsync(null);
    }

    // ===== on demand, F5 =====

    private static async Task OnDemand150Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var s = Svc<SettingsService>().Current;
        Check(log, s.OnDemandApplied && s.MailCheckMinutes == 0 && s.VideoCheckMinutes == 0, $"mail and videos on demand (mail {s.MailCheckMinutes}, videos {s.VideoCheckMinutes})");
        var mail = Svc<MailService>();
        var feed = Svc<VideoFeedService>();
        Check(log, mail.OnDemand && feed.OnDemand, "both services know it");
        var mailTimer = typeof(MailService).GetField("_timer", Hidden150)?.GetValue(mail);
        var feedTimer = typeof(VideoFeedService).GetField("_timer", Hidden150)?.GetValue(feed);
        Check(log, mailTimer == null && feedTimer == null, "no background timer runs for either");
        Check(log, SettingsViewModel.MailIntervals[0].Value == 0 && SettingsViewModel.VideoIntervals[0].Value == 0, "Settings offers on demand first");
        // F5: every tab again
        Check(log, Shortcuts.UsedBy(new KeyChord(ModifierKeys.None, Key.F5)) != null, "F5 is in the shortcut list");
        var shell = vm.Shell!;
        var notesBefore = shell.GetPage<NotesViewModel>("Notes");
        var toasts = new List<string>();
        NotifyCollectionChangedEventHandler record = (_, e) =>
        {
            foreach (var t in e.NewItems?.OfType<ToastViewModel>() ?? []) toasts.Add((t.Title is { } title ? title + ": " : "") + t.Message);
        };
        Svc<ToastService>().Toasts.CollectionChanged += record;
        shell.NavigateTo("Today");
        await Task.Delay(600);
        var f5 = System.Diagnostics.Stopwatch.StartNew();
        Press(window, Key.F5);
        await Until(() => shell.IsRefreshingAll, 10);
        await Until(() => !shell.IsRefreshingAll && toasts.Count > 0, 300);
        Svc<ToastService>().Toasts.CollectionChanged -= record;
        Check(log, toasts.Any(t => t.StartsWith("Every tab reloaded", StringComparison.Ordinal)),
            $"F5 reloads every tab in {f5.Elapsed.TotalSeconds:0.0} s (still refreshing: {shell.IsRefreshingAll}) — {string.Join(" | ", toasts)}");
        Check(log, !ReferenceEquals(notesBefore, shell.GetPage<NotesViewModel>("Notes")) && shell.CurrentPage is TodayViewModel, "the pages are new, and Today is still open");
        Capture(window, Path.Combine(dir, "f5-topbar.png"));
        // where F5's time goes: each open page's save, then the reload
        var pages = (Dictionary<string, PageViewModel>)typeof(ShellViewModel).GetField("_pages", Hidden150)!.GetValue(shell)!;
        foreach (var key in new[] { "Notes", "Watching", "Files", "Money", "Calendar", "Tasks" }) { shell.NavigateTo(key); await Task.Delay(700); }
        shell.NavigateTo("Today");
        await Task.Delay(800);
        foreach (var (key, page) in pages.ToList())
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await page.FlushAsync();
            log.AppendLine($"    flush {key}: {sw.Elapsed.TotalMilliseconds:0} ms");
        }
        var total = System.Diagnostics.Stopwatch.StartNew();
        await shell.ReloadPagesAsync(all: true);
        log.AppendLine($"    ReloadPagesAsync(all) with {pages.Count} pages: {total.Elapsed.TotalMilliseconds:0} ms");
    }

    // ===== Watching =====

    private static async Task Watching150Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        await store.AddRangeAsync(new[]
        {
            new WatchItem { Title = "Harbour Lights", Kind = WatchKind.Show, Status = WatchStatus.Watching, Color = "sky", SortOrder = 0 },
            new WatchItem { Title = "Night Train", Kind = WatchKind.Movie, Status = WatchStatus.Planned, Color = "amber", SortOrder = 0 },
            new WatchItem { Title = "Old Friends", Kind = WatchKind.Movie, Status = WatchStatus.Completed, Color = "rose", SortOrder = 0 },
            new WatchItem { Title = "Paper Moons", Kind = WatchKind.Show, Status = WatchStatus.Dropped, Color = "teal", SortOrder = 0 },
            new WatchItem { Title = "Glass Garden", Kind = WatchKind.Show, Status = WatchStatus.Watching, Color = "green", SortOrder = 1 },
        });
        var w = await PageAsync<WatchingViewModel>(vm, "Watching", wait: 1200);
        await Until(() => w.All.Count >= 5, 30);
        Check(log, w.Columns.Count == 4 && w.Columns.Select(c => c.Key).SequenceEqual(["Watching", "Planned", "Completed", "OnHold"]), $"four built-in columns: {string.Join(", ", w.Columns.Select(c => c.Title))}");
        Check(log, w.LibraryFilters.Any(f => f.Value == "NotCompleted" && f.Label == "Not completed"), "the posters have a Not completed chip");
        w.IsBoardView = false;
        w.SetLibraryFilterCommand.Execute("NotCompleted");
        await Task.Delay(200);
        Check(log, w.LibraryItems.Count == 4 && w.LibraryItems.All(i => i.Status != WatchStatus.Completed), $"Not completed: everything not marked completed ({w.LibraryItems.Count})");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "watching-not-completed.png"));
        w.SetLibraryFilterCommand.Execute("Completed");
        Check(log, w.LibraryItems.Count == 1 && w.LibraryItems[0].Title == "Old Friends", "Completed still shows the completed one");
        // a section of your own
        w.IsBoardView = true;
        _ = w.NewSectionCommand.ExecuteAsync(null);
        if (await Dialog1411<CategoryDialogViewModel>() is { } nd)
        {
            nd.Name = "Rewatch";
            nd.SaveCommand.Execute(null);
        }
        await Until(() => w.Columns.Any(c => c.IsCustom), 30);
        var rewatch = w.Columns.FirstOrDefault(c => c.IsCustom);
        Check(log, rewatch is { Title: "Rewatch" } && w.Columns.Count == 5 && w.LibraryFilters.Any(f => f.Label == "Rewatch") && w.HasSections, "Section → a fifth column, a chip in the posters, a chip in the details");
        // dragged into it: it keeps its status
        var friends = w.All.First(i => i.Title == "Old Friends");
        var from = w.Columns.First(c => c.Key == "Completed");
        from.Items.Remove(friends);
        rewatch!.Items.Add(friends);
        await w.ReorderCommand.ExecuteAsync(new ReorderEventArgs { Item = friends, SourceList = from.Items, TargetList = rewatch.Items, OldIndex = 0, NewIndex = 0, SourceTag = "Completed", TargetTag = rewatch.Key });
        await Task.Delay(300);
        var savedFriends = store.Run(db => db.WatchItems.First(x => x.Id == friends.Id));
        Check(log, friends.CategoryId == rewatch.Category!.Id && friends.Status == WatchStatus.Completed && savedFriends.CategoryId == rewatch.Category.Id,
            "dragged into Rewatch: it's in the section and still completed (saved)");
        Check(log, w.FinishedThisYear >= 0 && w.Columns.First(c => c.Key == "Completed").Count == 0 && w.Columns.First(c => c.IsCustom).Count == 1, "the columns count it where it is");
        // a dropped show dragged into "On hold · dropped" stays dropped; the details' section chips
        w.SelectCommand.Execute(w.All.First(i => i.Title == "Glass Garden"));
        await w.SetSectionCommand.ExecuteAsync(rewatch.Key);
        Check(log, w.SelectedSection == rewatch.Key && w.Columns.First(c => c.IsCustom).Count == 2, "the details' chip puts it in the section");
        await w.SetSectionCommand.ExecuteAsync("");
        Check(log, w.SelectedSection == "" && w.Columns.First(c => c.Key == "Watching").Items.Any(i => i.Title == "Glass Garden"), "No section: back in its status column");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "watching-sections.png"));
        // rename and hide a built-in column
        w.GetType().GetMethod("SetColumnName", Hidden150)!.Invoke(w, ["Planned", "Up next"]);
        Check(log, w.Columns.First(c => c.Key == "Planned").Title == "Up next" && w.Columns.First(c => c.Key == "Planned").IsRenamed, "a built-in column renamed");
        w.HideColumnCommand.Execute(w.Columns.First(c => c.Key == "OnHold"));
        Check(log, w.Columns.All(c => c.Key != "OnHold") && w.HasHiddenColumns, "a built-in column hidden (shown again from the header)");
        w.ShowColumnCommand.Execute("OnHold");
        Check(log, w.Columns.Any(c => c.Key == "OnHold"), "and shown again");
        // a second section, moved left; then deleted
        _ = w.NewSectionCommand.ExecuteAsync(null);
        if (await Dialog1411<CategoryDialogViewModel>() is { } nd2)
        {
            nd2.Name = "With friends";
            nd2.SaveCommand.Execute(null);
        }
        await Until(() => w.Columns.Count(c => c.IsCustom) == 2, 30);
        await w.MoveSectionLeftCommand.ExecuteAsync(w.Columns.First(c => c.Title == "With friends"));
        Check(log, w.Columns.Where(c => c.IsCustom).Select(c => c.Title).SequenceEqual(["With friends", "Rewatch"]), "Move left puts it first among the sections");
        settings150().ConfirmDeletes = false;
        await w.DeleteSectionCommand.ExecuteAsync(w.Columns.First(c => c.Title == "Rewatch"));
        settings150().ConfirmDeletes = true;
        Check(log, w.Columns.All(c => c.Title != "Rewatch") && friends.CategoryId == null && w.Columns.First(c => c.Key == "Completed").Items.Contains(friends),
            "deleting a section puts its shows back in their status columns");
        static AppSettings settings150() => Svc<SettingsService>().Current;
    }

    // ===== the File vault =====

    private static async Task Vault150Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var vault = Svc<FileVault>();
        byte[] Pdf(string text) => Encoding.ASCII.GetBytes("%PDF-1.4\n% " + text + "\n%%EOF\n");
        // a file in an old-style folder: it becomes a section
        await vault.AddBytesAsync(Pdf("insurance"), "Car insurance 2026.pdf", "Car");
        var files = await PageAsync<FilesViewModel>(vm, "Files", wait: 1200);
        await Until(() => files.Folders.Any(f => f.Title == "Car"), 30);
        Check(log, files.Folders.Any(f => f.Title == "Car") && (await vault.SectionsAsync()).Any(s => s.Name == "Car"), "a folder from before becomes a section");
        // a section for invoices
        _ = files.NewInvoiceSectionCommand.ExecuteAsync(null);
        if (await Dialog1411<CategoryDialogViewModel>() is { } d)
        {
            d.Name = "Power bills";
            d.SaveCommand.Execute(null);
        }
        await Until(() => files.InvoiceFilters.Any(f => f.Title == "Power bills"), 30);
        Check(log, files.InvoiceFilters.Count == 2 && files.InvoiceFilters[0].Title == "All invoices" && files.IsInvoiceView && files.CurrentFolder == "Power bills",
            $"a section for invoices, opened: {string.Join(", ", files.InvoiceFilters.Select(f => f.Title))}");
        // invoices dropped in it
        var dir2 = Path.Combine(dir, "invoices");
        Directory.CreateDirectory(dir2);
        var paths = new[] { "Power October.pdf", "Power November.pdf" }.Select(n => { var p = Path.Combine(dir2, n); File.WriteAllBytes(p, Pdf(n)); return p; }).ToArray();
        await files.ImportFilesAsync(paths);
        await Until(() => files.Visible.Count == 2, 30);
        Check(log, files.Visible.Count == 2 && files.Visible.All(f => f.IsInvoice && f.Folder == "Power bills"), "dropped into the section: two invoices");
        var nov = files.Visible.First(f => f.FileName == "Power November.pdf");
        var oct = files.Visible.First(f => f.FileName == "Power October.pdf");
        files.Selected = oct;
        oct.Invoice.AmountInput = "41.30";
        oct.Invoice.IssuedOn = DateTime.Today.AddDays(-40);
        oct.Invoice.PaidOn = DateTime.Today.AddDays(-30);
        files.Selected = nov;
        nov.Invoice.Issuer = "Northwind Energy";
        nov.Invoice.Number = "INV-1107";
        nov.Invoice.AmountInput = "45.20";
        nov.Invoice.IssuedOn = DateTime.Today.AddDays(-5);
        nov.Invoice.DueOn = DateTime.Today.AddDays(4);
        await files.FlushAsync();
        var stored = Svc<DataStore>().Run(db => db.VaultFiles.First(f => f.Id == nov.Id));
        var back = VaultInvoice.Parse(stored.InvoiceJson);
        Check(log, back is { Issuer: "Northwind Energy", Number: "INV-1107", Amount: 45.20m } && back.DueOn == DateTime.Today.AddDays(4) && !back.IsPaid,
            $"the invoice's details are saved with the file (encrypted) — {stored.InvoiceJson}");
        var raw = Svc<DataStore>().Run(db => db.Database.SqlQueryRaw<string>("SELECT InvoiceJson AS Value FROM VaultFiles WHERE Id = {0}", nov.Id).ToList().FirstOrDefault()) ?? "";
        Check(log, raw.Length > 0 && !raw.Contains("Northwind", StringComparison.Ordinal), "on the drive it's encrypted");
        files.Refresh();
        Check(log, files.Visible[0] == nov && files.InvoiceSummary.Contains("2 invoices", StringComparison.Ordinal) && files.InvoiceSummary.Contains("1 not paid", StringComparison.Ordinal)
                   && files.InvoiceSummary.Contains("next due", StringComparison.Ordinal), $"newest first; the summary: {files.InvoiceSummary}");
        Check(log, nov.Invoice.StatusText == "Due in 4 days" && oct.Invoice.StatusText.StartsWith("Paid ", StringComparison.Ordinal), $"statuses: {nov.Invoice.StatusText} · {oct.Invoice.StatusText}");
        files.Selected = nov;
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "vault-invoices.png"));
        files.IsGrid = false;
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "vault-invoices-list.png"));
        files.IsGrid = true;
        // on the Calendar
        var layers = new HashSet<string> { "invoices" };
        var dated = Svc<DataStore>().Run(db => CalendarFeed.Collect(db, DateTime.Today.AddDays(-60), DateTime.Today.AddDays(30), layers, "EUR"));
        Check(log, dated.Any(x => x.Title == "Northwind Energy due" && x.Start == DateTime.Today.AddDays(4)) && dated.Any(x => x.Title == "Power bills paid" && x.IsDone),
            $"the Calendar's Invoices layer: {string.Join(" | ", dated.Select(x => $"{x.Start:d MMM} {x.Title}"))}");
        // All invoices
        files.SelectFilterCommand.Execute(files.InvoiceFilters[0]);
        Check(log, files.Visible.Count == 2 && files.IsInvoiceView, "All invoices lists them");
        // a card dragged onto another section moves it; renaming a section moves its files
        await files.MoveToSectionAsync(oct, "Car");
        Check(log, oct.Folder == "Car" && !oct.IsInvoice && files.Visible.Count == 1, "moved to Car: no longer an invoice there (its details stay with it)");
        await files.MoveToSectionAsync(oct, "Power bills");
        var powerFilter = files.InvoiceFilters.First(f => f.Title == "Power bills");
        _ = files.EditSectionCommand.ExecuteAsync(powerFilter);
        if (await Dialog1411<CategoryDialogViewModel>() is { } ed)
        {
            ed.Name = "Electricity bills";
            ed.SaveCommand.Execute(null);
        }
        await Until(() => files.InvoiceFilters.Any(f => f.Title == "Electricity bills"), 30);
        var reread = Svc<DataStore>().Run(db => db.VaultFiles.ToList()).Where(f => f.Folder == "Electricity bills").Count();
        Check(log, reread == 2 && files.InvoiceFilters.All(f => f.Title != "Power bills"), "renamed: its two files go with it");
        // a plain section for invoices and back
        var carFilter = files.Folders.First(f => f.Title == "Car");
        await files.ToggleInvoiceSectionCommand.ExecuteAsync(carFilter);
        Check(log, files.InvoiceFilters.Any(f => f.Title == "Car") && files.Folders.All(f => f.Title != "Car"), "Car became a section for invoices");
        await files.ToggleInvoiceSectionCommand.ExecuteAsync(files.InvoiceFilters.First(f => f.Title == "Car"));
        Check(log, files.Folders.Any(f => f.Title == "Car"), "and back");
        // a new plain section, then deleted: its files stay
        _ = files.NewSectionCommand.ExecuteAsync(null);
        if (await Dialog1411<CategoryDialogViewModel>() is { } d3)
        {
            d3.Name = "IDs";
            d3.SaveCommand.Execute(null);
        }
        await Until(() => files.Folders.Any(f => f.Title == "IDs"), 30);
        await vault.AddBytesAsync(Pdf("passport"), "Passport scan.pdf", "IDs");
        await files.LoadAsync();
        var every = (List<VaultFile>)typeof(FilesViewModel).GetField("_all", Hidden150)!.GetValue(files)!;
        log.AppendLine($"    before the delete: {every.Count(f => f.Folder == "IDs")} file(s) in IDs in the page; db: {Svc<DataStore>().Run(db => db.VaultFiles.ToList()).Count(f => f.Folder == "IDs")}");
        var settings = Svc<SettingsService>().Current;
        settings.ConfirmDeletes = false;
        await files.DeleteSectionCommand.ExecuteAsync(files.Folders.First(f => f.Title == "IDs"));
        log.AppendLine($"    right after: db has {Svc<DataStore>().Run(db => db.VaultFiles.ToList()).Count(f => f.Folder == "IDs")} in IDs, sections {string.Join(",", Svc<DataStore>().Run(db => db.VaultSections.ToList()).Select(x => x.Name))}");
        await Task.Delay(800);
        settings.ConfirmDeletes = true;
        var passport = Svc<DataStore>().Run(db => db.VaultFiles.ToList()).FirstOrDefault(f => f.FileName == "Passport scan.pdf");
        Check(log, passport is { Folder: "" } && files.Folders.All(f => f.Title != "IDs"),
            $"a deleted section's files stay in the vault, in no section (passport: {(passport == null ? "missing" : $"'{passport.Folder}'")}; sections: {string.Join(", ", files.Folders.Select(f => f.Title))})");
        files.SelectFilterCommand.Execute(files.InvoiceFilters.First(f => f.Title == "Electricity bills"));
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "vault-sections.png"));
    }

    // ===== documents in Money =====

    private static async Task MoneyDocs150Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var files = await PageAsync<FilesViewModel>(vm, "Files", wait: 800);
        files.SelectFilterCommand.Execute(files.InvoiceFilters.First(f => f.Title == "Electricity bills"));
        var nov = files.Visible.First(f => f.FileName == "Power November.pdf");
        files.Selected = nov;
        // Record the payment in Money: the entry opens filled in, linked to the file
        _ = files.RecordInMoneyCommand.ExecuteAsync(nov);
        var dialog = await Dialog1411<EntryDialogViewModel>();
        Check(log, dialog != null && dialog.AmountText.Replace(',', '.') == "45.20" && dialog.Payee == "Northwind Energy" && dialog.Note == "Invoice INV-1107" && dialog.VaultFileId == nov.Id
                   && dialog.Date == DateTime.Today,
            $"Record the payment in Money: the entry is filled in from the invoice ({dialog?.AmountText}, {dialog?.Payee}, {dialog?.Note})");
        await Until(() => dialog?.DocumentName.Length > 0, 30);
        Check(log, dialog?.DocumentName == "Power November.pdf" && dialog.DocumentDetail.Contains("Electricity bills", StringComparison.Ordinal), $"it shows the document: {dialog?.DocumentName} · {dialog?.DocumentDetail}");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "money-entry-document.png"));
        await dialog!.SaveCommand.ExecuteAsync(null);
        await Task.Delay(600);
        var linked = Svc<DataStore>().Run(db => db.MoneyEntries.Where(e => e.VaultFileId == nov.Id).ToList());
        Check(log, linked.Count == 1 && linked[0].Amount == 45.20m, "saved: the entry points at the invoice");
        var money = vm.Shell!.GetPage<MoneyViewModel>("Money")!;
        await Until(() => money.Entries.Days.SelectMany(g => g.Rows).Any(r => r.Entry.VaultFileId == nov.Id), 40);
        await Task.Delay(400);
        var clip = FindVisuals<Button>(window).FirstOrDefault(b => b.IsVisible && Equals(b.Content, Glyphs.Attach) && b.ToolTip is string tip && tip.StartsWith("Its document", StringComparison.Ordinal));
        Check(log, clip != null, "the entry's row shows the 📎");
        Capture(window, Path.Combine(dir, "money-entries-clip.png"));
        // the 📎 opens the invoice in the vault
        var row = money.Entries.Days.SelectMany(g => g.Rows).First(r => r.Entry.VaultFileId == nov.Id);
        money.Entries.OpenDocumentCommand.Execute(row);
        await Task.Delay(1200);
        files = vm.Shell.GetPage<FilesViewModel>("Files")!;
        Check(log, vm.Shell.CurrentPage is FilesViewModel && files.Selected?.Id == nov.Id && files.IsPreviewOpen, "the 📎 opens the file in the vault, with its preview");
        files.ClosePreviewCommand.Execute(null);
        await Until(() => files.LinkedEntries.Count == 1, 30);
        Check(log, files.LinkedEntries.Count == 1 && files.LinkedEntries[0].Title.Contains("Northwind Energy", StringComparison.Ordinal), $"the vault shows the entry under In Money: {files.LinkedEntries.FirstOrDefault()?.Title}");
        var paidNov = files.Selected;
        Check(log, paidNov?.Invoice.PaidOn == DateTime.Today && paidNov.Invoice.IsPaid, $"the payment recorded from it marks the invoice paid that day ({paidNov?.Invoice.StatusText})");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "vault-in-money.png"));
        // linking the October invoice to an entry already there: the closest by amount and date first
        var ledger = Svc<Ledger>();
        await ledger.AddAsync(new EntryDraft { Date = DateTime.Today.AddDays(-30), Amount = 41.30m, Direction = EntryDirection.Expense, PayeeName = "Northwind Energy" });
        await ledger.AddAsync(new EntryDraft { Date = DateTime.Today.AddDays(-2), Amount = 7.50m, Direction = EntryDirection.Expense, PayeeName = "Corner cafe" });
        var near = await ledger.EntriesNearAsync(41.30m, DateTime.Today.AddDays(-30));
        Check(log, near.Count >= 2 && near[0].Title.Contains("41", StringComparison.Ordinal), $"closest first: {near.FirstOrDefault()?.Title}");
        var oct = files.Visible.FirstOrDefault(f => f.FileName == "Power October.pdf") ?? Svc<DataStore>().Run(db => db.VaultFiles.ToList()).First(f => f.FileName == "Power October.pdf");
        await ledger.SetDocumentAsync(near[0].EntryId, oct.Id);
        var octLinks = await ledger.EntriesForDocumentAsync(oct.Id);
        Check(log, octLinks.Count == 1, "linked by hand");
        await ledger.SetDocumentAsync(near[0].EntryId, null);
        Check(log, (await ledger.EntriesForDocumentAsync(oct.Id)).Count == 0, "and unlinked");
        // a bill: its contract
        var store = Svc<DataStore>();
        var bill = new Subscription { Name = "Northwind Energy", Amount = 45.2m, Kind = MoneyKind.Bill, Cycle = BillingCycle.Monthly, NextDue = DateTime.Today.AddDays(4), Currency = "EUR" };
        await store.AddAsync(bill);
        money = await PageAsync<MoneyViewModel>(vm, "Money", new MoneyTarget("Bills"), 1000);
        await money.Bills.LoadAsync();
        await money.Bills.OpenAsync(bill.Id);
        _ = money.Bills.LinkDocumentCommand.ExecuteAsync(null);
        var pick = await Dialog1411<PickDialogViewModel>();
        var option = pick?.Options.FirstOrDefault(o => o.Value is int id && id == nov.Id);
        Check(log, pick != null && pick.Options.Count >= 4 && pick.Options[0].Value is string && option != null, $"the vault's files to pick from, an 'add' first ({pick?.Options.Count} options)");
        if (option != null) pick!.PickCommand.Execute(option);
        await Until(() => money.Bills.HasDocument && money.Bills.DocumentName.Length > 0, 30);
        var savedBill = store.Run(db => db.Subscriptions.First(x => x.Id == bill.Id));
        Check(log, savedBill.VaultFileId == nov.Id && money.Bills.DocumentName == "Power November.pdf", $"the bill's document: {money.Bills.DocumentName}");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "money-bill-document.png"));
        // a loan: its agreement
        var data = money.Data!;
        var loanDialog = new LoanDialogViewModel(data, null) { Name = "Car loan", PrincipalText = "6000", TermText = "24" };
        loanDialog.VaultFileId = nov.Id;
        var loan = new MoneyLoan();
        loanDialog.ApplyTo(loan);
        Check(log, loan.VaultFileId == nov.Id, "a loan keeps its agreement from the vault");
    }

    // ===== the starting hands report =====

    private static async Task Report150Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        // made-up counts on every suit of every hand
        var rng = new Random(1326);
        var hands = new List<SpinComboHand>();
        for (int row = 0; row < 13; row++)
            for (int col = 0; col < 13; col++)
            {
                var combos = SpinBucket.CombosOf(row, col).Select(c =>
                {
                    int dealt = rng.Next(0, 9);
                    int won = dealt == 0 ? 0 : rng.Next(0, dealt + 1);
                    return new SpinCombo(PokerText.ComboText(c.High, c.Low), c.High, c.Low, dealt, won, Math.Round(rng.NextDouble() * 20 - 8, 1), won > 0 ? DateTime.Today.AddDays(-rng.Next(300)) : null, null);
                }).ToList();
                hands.Add(new SpinComboHand(SpinBucket.HandAt(row, col), row, col, combos));
            }
        var info = new SpinHandReportInfo(2400, 2300, 36000, DateTime.Today.AddMonths(-8), DateTime.Today, 3);
        var html = SpinHandReport.Html(hands, info, DateTime.Now);
        File.WriteAllText(Path.Combine(dir, "hands-report.html"), html);
        Check(log, html.Contains("Every starting hand — pots won", StringComparison.Ordinal) && html.Contains("Every starting hand — dealt", StringComparison.Ordinal)
                   && html.Contains("Hand by hand", StringComparison.Ordinal) && html.Split("class=\"cell").Length - 1 == 2 * 169, "the report: two grids of the 169 hands, then hand by hand");
        var pdf = Path.Combine(dir, "hands-report.pdf");
        var ok = await HtmlPdf.SaveAsync(html, pdf, "A4", landscape: true);
        var bytes = File.Exists(pdf) ? File.ReadAllBytes(pdf) : [];
        Check(log, ok && bytes.Length > 20_000 && Encoding.ASCII.GetString(bytes, 0, 5) == "%PDF-", $"saved as a PDF ({bytes.Length / 1024} KB)");
        // the page: no grid, a button
        var gamble = await PageAsync<GambleViewModel>(vm, "Gamble", "Spins", 1200);
        gamble.SpinAndGo.View = "bucket";
        await Task.Delay(800);
        var report = FindVisuals<Button>(window).FirstOrDefault(b => b.IsVisible && Equals(b.Content, "PDF report"));
        Check(log, report != null && !FindVisuals<FrameworkElement>(window).Any(e => e.GetType().Name == "ComboGrid"), "the bucket list has a PDF report button and no grid");
        var (empty, emptyInfo) = SpinBucketPage.ReportData(gamble.Data!);
        Check(log, empty.Count == 169 && empty.Sum(h => h.Combos.Count) == 1326 && emptyInfo.Games == 0, "with no games yet the report has every hand at nought");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "bucket-report.png"));
    }
}
#endif
