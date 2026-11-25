#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Mail;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.5.9 checks (<c>--debug-v159-test &lt;dir&gt;</c>, <c>--debug-v159-only part,part</c>; the update part wants a
/// stand-in for GitHub: <c>--debug-update-feed http://127.0.0.1:port</c> serving <c>--debug-v159-feed &lt;folder&gt;</c>):
/// the update check when Satchel opens and the greeting's "Update to …" button; Mail showing its list the first time it's
/// opened; links to tasks, contacts, videos, bills, vault accounts and files (titles, Linked from, opening them, the Links
/// tab, the [[ picker); every tab's side panel folding (Ctrl+Q, the top bar's button, the rail, its own memory per tab,
/// key bindings). Made-up names only (the repo is public).
/// </summary>
internal static partial class DebugAutomation
{
    private static int _note159, _task159, _contact159, _video159, _bill159, _profile159, _account159, _account159b, _file159, _loneVideo159, _loneTask159;

    private static async Task V159TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1900;
        window.Height = 1150;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.HiddenTabs = "";
        settings.Current.AutoLockMinutes = 0;
        settings.Current.LockOnSessionLock = false;
        await Task.Delay(300);
        UiCommands.LinkCatcher = _ => { };
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         // first: the check made when Satchel opened (online, against the stand-in for GitHub)
                         ("The update on the greeting", () => Update159Async(window, vm, dir, log)),
                         ("Mail the first time", () => Mail159Async(window, vm, dir, log)),
                         ("Links to more kinds", () => Links159Async(window, vm, dir, log)),
                         ("Opening them, Linked from", () => Open159Async(window, vm, dir, log)),
                         ("The Links tab and the picker", () => Graph159Async(window, vm, dir, log)),
                         ("Side panels fold", () => Panes159Async(window, vm, dir, log)),
                         ("Every tab's side panel", () => AllPanes159Async(window, vm, dir, log)),
                         ("Keys for the side panel", () => PaneKeys159Async(window, vm, dir, log)),
                     })
            {
                if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v159-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                File.WriteAllText(Path.Combine(dir, "v159.txt"), log.ToString());
            }
        }
        finally { UiCommands.LinkCatcher = null; }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v159.txt"), log.ToString());
    }

    // ===== the update check when Satchel opens, and the greeting =====

    private static string Release159(string version) =>
        "{\"tag_name\":\"v" + version + "\",\"name\":\"Satchel " + version + "\",\"draft\":false,\"prerelease\":false,\"published_at\":\"2026-11-18T09:00:00Z\","
        + "\"html_url\":\"http://127.0.0.1:9/releases/v" + version + "\",\"body\":\"- Made-up notes for " + version + "\",\"assets\":["
        + "{\"name\":\"Satchel-" + version + "-win-x64.zip\",\"browser_download_url\":\"http://127.0.0.1:9/never/Satchel-" + version + "-win-x64.zip\",\"size\":1234},"
        + "{\"name\":\"Satchel-" + version + "-win-x64.zip.sha256\",\"browser_download_url\":\"http://127.0.0.1:9/never/Satchel-" + version + "-win-x64.zip.sha256\",\"size\":64}]}";

    private static async Task Update159Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var updates = Svc<UpdateService>();
        var settings = Svc<SettingsService>().Current;
        var feed = Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v159-feed").Skip(1).FirstOrDefault();
        if (feed == null || !Environment.GetCommandLineArgs().Contains("--debug-update-feed"))
        {
            log.AppendLine("  (skipped: no stand-in for GitHub — run with --debug-update-feed and --debug-v159-feed)");
            return;
        }
        var file = Path.Combine(feed, "repos", updates.Repository.Replace('/', Path.DirectorySeparatorChar), "releases");
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", null, 600);
        // the check Satchel makes when it opens (3 s after unlocking) found 9.9.9
        var waited = System.Diagnostics.Stopwatch.StartNew();
        await Until(() => dash.Greeting.HasUpdate, 250);
        log.AppendLine($"  (the greeting showed it {waited.ElapsedMilliseconds} ms into the test)");
        Check(log, settings.LastUpdateCheck is { } at && DateTime.Now - at < TimeSpan.FromMinutes(2) && updates.Releases.Any(r => r.VersionText == "9.9.9"),
            $"opening Satchel asked (the stand-in for) GitHub — on the very first start, no once-a-day wait: {updates.Releases.Count} versions read");
        Check(log, dash.Greeting is { HasUpdate: true, UpdateText: "Update to 9.9.9" } && dash.Greeting.UpdateTip.Contains("9.9.9"),
            $"the greeting offers it: “{dash.Greeting.UpdateText}” — {dash.Greeting.UpdateTip}");
        Button? button = null;
        await Until(() => (button = FindVisuals<Button>(window).FirstOrDefault(b => b.IsVisible && b.Content as string == "Update to 9.9.9")) != null, 30);
        Check(log, button != null, "…as a button beside New note, New task, New event and Password");
        var toast = Svc<ToastService>().Toasts.Any(t => t.Message.Contains("9.9.9 is available"));
        log.AppendLine($"  (a toast said so too: {toast})");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "greeting-update.png"));

        // the button: Settings at Updates, then the install question (a development build says why it can't instead)
        Click152(button);
        SettingsViewModel? page = null;
        await Until(() => vm.Shell!.SelectedItem?.Key == "Settings" && (page = vm.Shell.GetPage<SettingsViewModel>("Settings")) != null, 50);
        await Until(() => page is { } p && (p.Updates.Status.Length > 0 || Svc<DialogService>().Dialogs.OfType<ConfirmDialogViewModel>().Any()), 40);
        var confirm = Svc<DialogService>().Dialogs.OfType<ConfirmDialogViewModel>().FirstOrDefault(d => !d.IsClosing);
        Check(log, page != null && page.Updates.Available?.VersionText == "9.9.9"
                   && (confirm?.Title.Contains("9.9.9") == true || page.Updates.StatusIsError && page.Updates.Status.Contains("development build")),
            $"Update → Settings → Updates with 9.9.9, then {(confirm != null ? "“" + confirm.Title + "”" : "“" + page?.Updates.Status + "”")}");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "settings-updates.png"));
        confirm?.Cancel(); // never downloads
        Check(log, page?.Updates.IsDownloading != true && !File.Exists(Path.Combine(UpdateService.UpdatesDirectory, "Satchel-9.9.9-win-x64.zip")), "nothing was downloaded");

        // nothing newer on GitHub any more: the button goes after the next check
        File.WriteAllText(file, "[" + Release159(AppInfo.Version) + "]");
        var result = await updates.CheckAsync();
        await Until(() => !dash.Greeting.HasUpdate, 20);
        Check(log, result.Ok && result.Available == null && !dash.Greeting.HasUpdate, $"up to date again: no button ({result.Message})");
        // a newer one again, but online features off: no button (it couldn't be installed)
        File.WriteAllText(file, "[" + Release159("9.9.10") + "," + Release159(AppInfo.Version) + "]");
        await updates.CheckAsync();
        await Until(() => dash.Greeting.HasUpdate, 20);
        bool back = dash.Greeting.UpdateText == "Update to 9.9.10";
        settings.OnlineFeatures = false;
        dash.Greeting.ShowUpdate(updates.OfferedUpdate);
        Check(log, back && !dash.Greeting.HasUpdate && updates.OfferedUpdate == null, $"9.9.10 showed ({back}); with online features off it isn't offered");
        settings.OnlineFeatures = true;
        dash.Greeting.ShowUpdate(null);
    }

    // ===== Mail the first time it's opened =====

    private static async Task Mail159Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        settings.OnlineFeatures = false; // no Google here: the page works from the copy
        var shell = vm.Shell!;
        Check(log, shell.GetPage<MailViewModel>("Mail") == null, "Mail hasn't been opened yet in this run");
        var store = Svc<DataStore>();
        var app = GoogleApp.FromJson("""{"installed":{"client_id":"159-abc.apps.googleusercontent.com","project_id":"satchel","client_secret":"GOCSPX-made-up","redirect_uris":["http://localhost"]}}""");
        await Svc<MailService>().SaveAppAsync(app!);
        var account = new MailAccount
        {
            Email = "harbour.keeper@example.com", DisplayName = "Harbour keeper", Color = "sky", HistoryId = "100", LastSyncAt = DateTime.Now,
            LabelsJson = System.Text.Json.JsonSerializer.Serialize(new List<MailLabel> { new() { Id = "INBOX", Name = "INBOX", Type = "system", Unread = 1 } })
        };
        await store.AddAsync(account);
        MailMessage Msg(string id, string from, string subject, string body, int hoursAgo, params string[] labels) => new()
        {
            AccountId = account.Id, RemoteId = id, ThreadId = "t-" + id, From = from, To = account.Email, Subject = subject, Snippet = body, BodyText = body, HasBody = true,
            Date = DateTime.Now.AddHours(-hoursAgo), Labels = MailMessage.JoinLabels(labels)
        };
        await store.AddRangeAsync(new[]
        {
            Msg("h1", "Pier office <pier@example.com>", "Mooring fees for December", "The new rates are attached.", 2, "INBOX", "UNREAD"),
            Msg("h2", "Sail club <club@example.com>", "Winter meeting", "Thursday at seven, in the boathouse.", 20, "INBOX"),
            Msg("h3", "Paint shop <shop@example.com>", "Your order is ready", "Two tins of marine blue.", 40, "INBOX"),
        });
        // the first time, straight from the dashboard — no going away and coming back
        shell.NavigateTo("Mail");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        MailViewModel? page = null;
        await Until(() => (page = shell.GetPage<MailViewModel>("Mail")) is { Messages.Count: 3 } && !page.IsOpening, 100);
        log.AppendLine($"  (the three conversations were there after {sw.ElapsedMilliseconds} ms)");
        await Task.Delay(400);
        var listPane = FindVisuals<DockPanel>(window).FirstOrDefault(d => d.Name == "ListPane");
        var listBox = FindVisuals<ListBox>(window).FirstOrDefault(l => l.Name == "List" && l.DataContext is MailViewModel);
        var rows = listBox == null ? 0 : FindVisuals<ListBoxItem>(listBox).Count(i => i.IsVisible);
        Check(log, page is { IsSetUp: true, ShowSetUp: false, IsOpening: false } && listPane?.IsVisible == true && rows == 3,
            $"the first time Mail opens, its list shows as soon as it's read: list visible={listPane?.IsVisible}, rows on screen={rows}, set up={page?.IsSetUp}");
        Check(log, listPane != null && BindingOperations.GetBindingExpression(listPane, UIElement.VisibilityProperty) != null,
            "the list keeps its binding (setting its visibility in code had replaced it — the 1.5.8 bug)");
        var setupText = FindVisuals<TextBlock>(window).FirstOrDefault(t => t.IsVisible && t.Text == "Your Gmail, inside Satchel");
        Check(log, setupText == null, "no “Connect Gmail” page in between");
        Capture(window, Path.Combine(dir, "mail-first-open.png"));
        // narrow window: the list alone, then wide again
        window.Width = 1100;
        await Task.Delay(500);
        bool narrowOk = listPane?.IsVisible == true;
        window.Width = 1900;
        await Task.Delay(500);
        Check(log, narrowOk && listPane?.IsVisible == true, "narrow and wide again: the list stays");
        shell.NavigateTo("Dashboard");
        await Task.Delay(300);
    }

    // ===== links to tasks, contacts, videos, bills, vault accounts and files =====

    private static async Task Seed159Async()
    {
        if (_note159 > 0) return;
        var store = Svc<DataStore>();
        var task = new TaskItem { Title = "Order paint for the boat", DueDate = DateTime.Today.AddDays(2) };
        var lone = new TaskItem { Title = "Nothing links to this task" };
        var contact = new Contact { FirstName = "Nora", LastName = "Quill", Company = "Quill Boats", JobTitle = "Boat builder" };
        var video = new Video { YoutubeId = "aqz-KE-bpKQ", Title = "Harbour lights tour", Author = "Sea Channel", State = VideoState.Seen, PublishedAt = DateTime.Now.AddDays(-1) };
        var loneVideo = new Video { YoutubeId = "M7lc1UVf-VE", Title = "A clip nobody links to", Author = "Sea Channel", State = VideoState.Seen, PublishedAt = DateTime.Now.AddDays(-2) };
        var bill = new Subscription { Name = "Water company", Kind = MoneyKind.Bill, Amount = 30, Cycle = BillingCycle.Monthly, NextDue = DateTime.Today.AddDays(5), Category = "Home" };
        var profile = new VaultProfile { Name = "Pebble Mail", Color = "sky", Category = "Email" };
        await store.AddAsync(task);
        await store.AddAsync(lone);
        await store.AddAsync(contact);
        await store.AddAsync(video);
        await store.AddAsync(loneVideo);
        await store.AddAsync(bill);
        await store.AddAsync(profile);
        var work = new VaultAccount { ProfileId = profile.Id, Kind = AccountKind.Email, Label = "Work", Username = "nora.work", Password = "s3cret-Pass!159", SortOrder = 0 };
        var home = new VaultAccount { ProfileId = profile.Id, Kind = AccountKind.Email, Label = "Home", Username = "nora.home", Password = "other-Pass!159", SortOrder = 1 };
        await store.AddAsync(home);
        await store.AddAsync(work);
        var (file, _) = await Svc<FileVault>().AddBytesAsync(Encoding.UTF8.GetBytes("Boat plans: a twelve metre hull, two masts."), "boat-plans.txt");
        (_task159, _loneTask159, _contact159, _video159, _loneVideo159, _bill159, _profile159, _account159, _account159b, _file159) =
            (task.Id, lone.Id, contact.Id, video.Id, loneVideo.Id, bill.Id, profile.Id, work.Id, home.Id, file.Id);
        var note = new Note
        {
            Type = NoteType.Text, Title = "Boat project",
            Content = Rich155("First ", ("Order paint for the boat", LinkService.UriOf("task", _task159)), ", call ", ("Nora Quill", LinkService.UriOf("contact", _contact159)),
                ", watch ", ("Harbour lights tour", LinkService.UriOf("video", _video159)), ", pay ", ("Water company", LinkService.UriOf("bill", _bill159)),
                ", sign in to ", ("Pebble Mail · Work", LinkService.UriOf("account", _account159)), ", plans in ", ("boat-plans.txt", LinkService.UriOf("file", _file159))),
            PlainText = "First Order paint for the boat, call Nora Quill, watch Harbour lights tour, pay Water company, sign in to Pebble Mail · Work, plans in boat-plans.txt"
        };
        await store.AddAsync(note);
        _note159 = note.Id;
        Svc<LinkService>().Reset();
    }

    private static async Task Links159Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        Svc<SettingsService>().Current.OnlineFeatures = false;
        await Seed159Async();
        var links = Svc<LinkService>();
        Check(log, LinkService.TryParse("satchel://account/5", out var kind, out var id) && kind == "account" && id == 5
                   && LinkService.TryParse("satchel://video/7", out var k2, out _) && k2 == "video" && LinkService.ParameterOf("account", 5) is "account:5"
                   && LinkService.PageOf("bill") == "Money" && LinkService.PageOf("file") == "Files",
            "satchel://account/5, video/7… are Satchel's links; an account opens the Vault (account:5), a bill Money, a file the File vault");
        var items = await links.ItemsAsync(fresh: true);
        LinkItem? Item(string kindKey, int itemId) => items.FirstOrDefault(i => i.Kind == kindKey && i.Id == itemId);
        var task = Item("task", _task159);
        var contact = Item("contact", _contact159);
        var video = Item("video", _video159);
        var bill = Item("bill", _bill159);
        var account = Item("account", _account159);
        var file = Item("file", _file159);
        Check(log, task is { Title: "Order paint for the boat", KindName: "Task" } && task.Subtitle.StartsWith("Task · due", StringComparison.Ordinal),
            $"a task: {task?.Title} — {task?.Subtitle}");
        Check(log, contact is { Title: "Nora Quill", Subtitle: "Contact · Boat builder · Quill Boats" }, $"a contact: {contact?.Title} — {contact?.Subtitle}");
        Check(log, video is { Title: "Harbour lights tour", Subtitle: "Video · Sea Channel", KindName: "Video" }, $"a video: {video?.Title} — {video?.Subtitle}");
        Check(log, bill is { Title: "Water company", KindName: "Bill" } && bill.Subtitle.StartsWith("Bill · Home", StringComparison.Ordinal), $"a bill: {bill?.Title} — {bill?.Subtitle}");
        Check(log, account is { Title: "Pebble Mail · Work", Subtitle: "Vault · Email account", KindName: "Vault account" } && Item("account", _account159b)?.Title == "Pebble Mail · Home",
            $"vault accounts, named with their profile: {account?.Title} — {account?.Subtitle}");
        Check(log, file is { Title: "boat-plans.txt", KindName: "File" }, $"a File vault file: {file?.Title} — {file?.Subtitle}");
        Check(log, items.All(i => !i.Title.Contains("Pass!159") && !i.Subtitle.Contains("Pass!159")), "no password anywhere in what can be linked");
        var found = await links.SearchAsync("pebble", 10);
        var harbour = await links.SearchAsync("harbour lights", 10);
        Check(log, found.Count(f => f.Kind == "account") == 2 && harbour.FirstOrDefault()?.Kind == "video", $"the picker's search finds them: “pebble” → {string.Join(", ", found.Select(f => f.Title))}");

        // what links to each: the note
        var from = new List<string>();
        foreach (var (k, i) in new[] { ("task", _task159), ("contact", _contact159), ("video", _video159), ("bill", _bill159), ("account", _account159), ("file", _file159) })
        {
            var back = await links.BacklinksAsync(k, i);
            from.Add($"{k}: {string.Join("+", back.Select(b => b.Title))}");
        }
        Check(log, from.All(f => f.EndsWith(": Boat project", StringComparison.Ordinal)), $"each is linked from the note: {string.Join(" · ", from)}");
        var to = await links.LinksFromAsync("note", _note159);
        Check(log, to.Count == 6, $"the note links to six things: {string.Join(", ", to.Select(t => t.KindName + " " + t.Title))}");
        Check(log, (await links.BacklinksAsync("account", _account159b)).Count == 0, "the other account of the profile isn't linked");

        // the graph: linked ones always; the unlinked ones of these kinds stay out even with "Unlinked too"
        var (nodes, edges) = await links.GraphAsync();
        var (all, _) = await links.GraphAsync(everything: true);
        Check(log, nodes.Any(n => n.Key == "video/" + _video159) && edges.Count(e => e.From.Key == "note/" + _note159) == 6,
            $"the graph: the note and its six ({nodes.Count} items, {edges.Count} links)");
        Check(log, all.All(n => n.Key != "video/" + _loneVideo159 && n.Key != "task/" + _loneTask159 && n.Key != "account/" + _account159b)
                   && all.Any(n => n.Key == "note/" + _note159),
            "Unlinked too: notes and documents nothing links to come in, but not every video, task or account");

        // a Library [[Title]] doesn't look for tasks, videos… (only notes, documents and the like)
        var resolved = LinkService.ResolveWikiLinks("Do [[Order paint for the boat]] first.", items);
        Check(log, resolved == "Do [[Order paint for the boat]] first." && LinkService.ByTitle(items, "Water company") == null,
            "a Library [[Title]] still only finds notes, documents, projects, books, boards and worlds");
    }

    private static Backlinks? Strip159(Window window, string kind) => FindVisuals<Backlinks>(window).FirstOrDefault(b => b.IsVisible && b.Kind == kind);

    private static async Task Open159Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        Svc<SettingsService>().Current.OnlineFeatures = false;
        await Seed159Async();
        var links = Svc<LinkService>();
        var shell = vm.Shell!;
        var items = await links.ItemsAsync(fresh: true);
        LinkItem Item(string kind, int id) => items.First(i => i.Kind == kind && i.Id == id);
        async Task<string> LinkedFrom(string kind)
        {
            Backlinks? strip = null;
            await Until(() => (strip = Strip159(window, kind)) is { Items.Count: > 0 }, 50);
            return strip == null ? "(no strip)" : string.Join(", ", strip.Items.Select(i => i.Title));
        }

        // a task
        links.Open(Item("task", _task159));
        await Until(() => shell.SelectedItem?.Key == "Tasks" && shell.GetPage<TasksViewModel>("Tasks")?.Detail?.Task.Id == _task159, 60);
        var taskFrom = await LinkedFrom("task");
        Check(log, shell.GetPage<TasksViewModel>("Tasks")?.Detail?.Task.Id == _task159 && taskFrom == "Boat project", $"a task link opens it in Tasks, Linked from: {taskFrom}");
        Capture(window, Path.Combine(dir, "open-task.png"));

        // a contact
        links.Open(Item("contact", _contact159));
        await Until(() => shell.GetPage<ContactsViewModel>("Contacts")?.Selected?.Id == _contact159, 60);
        var contactFrom = await LinkedFrom("contact");
        Check(log, shell.GetPage<ContactsViewModel>("Contacts")?.Selected?.Id == _contact159 && contactFrom == "Boat project", $"a contact link opens the person, Linked from: {contactFrom}");

        // a bill
        links.Open(Item("bill", _bill159));
        await Until(() => shell.GetPage<MoneyViewModel>("Money")?.Bills.Selected?.Id == _bill159, 80);
        var billFrom = await LinkedFrom("bill");
        Check(log, shell.GetPage<MoneyViewModel>("Money")?.Bills.Selected?.Id == _bill159 && billFrom == "Boat project", $"a bill link opens Money → Bills at it, Linked from: {billFrom}");
        Capture(window, Path.Combine(dir, "open-bill.png"));

        // a vault account: its profile, that account open (the other folded) and glowing for a moment
        Svc<SettingsService>().Current.VaultAccountsFolded = true;
        links.Open(Item("account", _account159));
        VaultViewModel? vault = null;
        await Until(() => (vault = shell.GetPage<VaultViewModel>("Vault")) is { SelectedProfile: { } p } && p.Id == _profile159 && vault.Accounts.Count == 2, 80);
        var work = vault?.Accounts.FirstOrDefault(a => a.Account.Id == _account159);
        var home = vault?.Accounts.FirstOrDefault(a => a.Account.Id == _account159b);
        Check(log, work is { IsExpanded: true, IsLinkTarget: true } && home is { IsExpanded: false }, $"an account link opens Pebble Mail with Work open and lit (Home stays folded: {home?.IsExpanded == false})");
        var accountFrom = await LinkedFrom("account");
        Check(log, accountFrom == "Boat project", $"the account's card: Linked from {accountFrom}");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "open-account.png"));
        await Until(() => work?.IsLinkTarget == false, 50);
        Check(log, work is { IsLinkTarget: false, IsExpanded: true }, "the glow fades after a moment, the card stays open");
        Svc<SettingsService>().Current.VaultAccountsFolded = false;

        // a File vault file
        links.Open(Item("file", _file159));
        await Until(() => shell.GetPage<FilesViewModel>("Files")?.Selected?.Id == _file159, 80);
        var fileFrom = await LinkedFrom("file");
        Check(log, shell.GetPage<FilesViewModel>("Files")?.Selected?.Id == _file159 && fileFrom == "Boat project", $"a file link opens it in the File vault, Linked from: {fileFrom}");

        // a video: it plays, with Linked from under it
        links.Open(Item("video", _video159));
        VideosViewModel? videos = null;
        await Until(() => (videos = shell.GetPage<VideosViewModel>("Videos")) is { Playing: { } v } && v.Id == _video159, 80);
        var videoFrom = await LinkedFrom("video");
        Check(log, videos?.Playing?.Id == _video159 && videoFrom == "Boat project", $"a video link plays it, Linked from: {videoFrom}");
        Capture(window, Path.Combine(dir, "open-video.png"));
        if (videos?.Playing != null) await videos.ClosePlayerCommand.ExecuteAsync(null);

        // a link inside the note opens the same way (Ctrl+click calls this)
        RichTextEditor.OpenLink(LinkService.UriOf("contact", _contact159));
        await Until(() => shell.SelectedItem?.Key == "Contacts", 40);
        Check(log, shell.SelectedItem?.Key == "Contacts" && shell.GetPage<ContactsViewModel>("Contacts")?.Selected?.Id == _contact159, "a link clicked in a note opens it too");
    }

    private static async Task Graph159Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        Svc<SettingsService>().Current.OnlineFeatures = false;
        await Seed159Async();
        var page = await PageAsync<LinksViewModel>(vm, "Links", null, 1200);
        await page.LoadAsync();
        await Until(() => page.Graph != null && !page.IsLoading, 50);
        bool Has(string key) => page.Graph?.Nodes.Any(n => n.Key == key) == true;
        Check(log, Has("video/" + _video159) && Has("account/" + _account159) && Has("bill/" + _bill159) && Has("file/" + _file159) && Has("task/" + _task159) && Has("contact/" + _contact159),
            $"the Links tab shows them: {page.StatsText}");
        page.SelectedKey = "note/" + _note159;
        await Until(() => page.LinksTo.Count == 6, 40);
        Check(log, page.LinksTo.Count == 6, $"the note links to: {string.Join(", ", page.LinksTo.Select(l => l.Title))}");
        await Task.Delay(1500);
        Capture(window, Path.Combine(dir, "links-tab.png"));
        page.ShowVideos = false;
        page.ShowAccounts = false;
        Check(log, !Has("video/" + _video159) && !Has("account/" + _account159) && Has("bill/" + _bill159), "the Videos and Vault switches take them out of the graph");
        page.ShowVideos = true;
        page.ShowAccounts = true;
        page.SelectedKey = null;
        var chips = FindVisuals<System.Windows.Controls.Primitives.ToggleButton>(window).Where(t => t.IsVisible && t.DataContext is LinksViewModel).Select(t => t.Content as string).ToList();
        Check(log, new[] { "Tasks", "Contacts", "Videos", "Bills", "Vault", "Files" }.All(chips.Contains), $"switches: {string.Join(", ", chips)}");

        // the [[ picker in a note offers them
        var editor = await NoteEditor155Async(vm, _note159);
        if (editor == null) { Check(log, false, "the note's editor opened"); return; }
        editor.FocusEditor();
        editor.Editor.CaretPosition = editor.Editor.Document.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);
        editor.TypeText(" Also ");
        editor.BeginLink();
        editor.TypeText("pebble");
        await Until(() => editor.IsLinkPickerOpen && editor.LinkList.Items.Count == 2, 50);
        var offered = editor.LinkList.Items.OfType<LinkItem>().ToList();
        Check(log, offered.Count == 2 && offered.All(o => o.Kind == "account" && o.Subtitle == "Vault · Email account"),
            $"typing [[pebble offers both vault accounts: {string.Join(", ", offered.Select(o => o.Title + " (" + o.Subtitle + ")"))}");
        await Task.Delay(300);
        CaptureWithPopup155(window, editor.LinkPopup, Path.Combine(dir, "picker-vault.png"));
        editor.InsertLink(offered.First(o => o.Id == _account159b));
        var inserted = editor.LinksInText();
        Check(log, inserted.Any(l => l.Uri == LinkService.UriOf("account", _account159b) && l.Text == "Pebble Mail · Home"), "picking one puts a link to that account into the note");
        Press(editor.Editor, Key.Escape);
        await Task.Delay(300);
    }

    // ===== side panels =====

    /// <summary>Every tab whose own side panel folds (the key the shell knows it by).</summary>
    private static readonly string[] PaneTabs159 =
    [
        "Notes", "Tasks", "Calendar", "Mail", "Vault", "Files", "Contacts", "Money", "Stocks", "Gamble", "Bookmarks", "Recipes", "Worlds",
        "Library", "Sheets", "Photos", "CV", "Learning", "Skills", "Collections", "Health", "Videos", "Music", "Feeds", "Flashcards", "Snippets", "Cheats", "Software", "Settings"
    ];

    private static SidePane? Pane159(Window window, string key) => FindVisuals<SidePane>(window).FirstOrDefault(p => p.Key == key && p.IsVisible);

    private static void CtrlKey159(Window window, Key key)
    {
        SimMouse.Ctrl(true);
        try { Press(window, key); }
        finally { SimMouse.Ctrl(false); }
    }

    private static async Task Panes159Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        settings.OnlineFeatures = false;
        settings.FoldedSidePanes = "";
        var shell = vm.Shell!;
        var topButton = FindVisuals<Button>(window).FirstOrDefault(b => b.Name == "SidePaneButton");
        var videos = await PageAsync<VideosViewModel>(vm, "Videos", null, 900);
        if (videos.Playing != null) await videos.ClosePlayerCommand.ExecuteAsync(null);
        SidePane? pane = null;
        await Until(() => (pane = Pane159(window, "Videos")) != null && shell.HasSidePane, 50);
        Check(log, pane is { IsFolded: false } && shell.HasSidePane && !shell.IsSidePaneFolded && topButton?.Visibility == Visibility.Visible,
            $"Videos: its side panel is open, the top bar's panel button is there ({topButton?.Visibility}, “{topButton?.ToolTip}”)");
        double open = pane?.ActualWidth ?? 0;
        Capture(window, Path.Combine(dir, "videos-open.png"));

        // Ctrl+Q, as typed
        CtrlKey159(window, Key.Q);
        await Until(() => pane?.IsFolded == true && pane.ActualWidth < 60, 30);
        var rail = pane == null ? null : FindVisuals<Button>(pane).FirstOrDefault(b => b.Name == "PART_Unfold");
        Check(log, pane is { IsFolded: true } && Math.Abs(pane.ActualWidth - 44) < 1.5 && rail?.IsVisible == true && shell.IsSidePaneFolded
                   && settings.FoldedSidePanes == "Videos" && (topButton?.Content as string) == Glyphs.OpenPane,
            $"Ctrl+Q folds it to a {pane?.ActualWidth:0} px rail (it was {open:0} px); remembered as “{settings.FoldedSidePanes}”");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "videos-folded.png"));

        // each tab has its own: Notes is still open; the Dashboard has none, and Ctrl+Q does nothing there
        await PageAsync<NotesViewModel>(vm, "Notes", null, 900);
        SidePane? notes = null;
        await Until(() => (notes = Pane159(window, "Notes")) != null && shell.HasSidePane, 50);
        Check(log, notes is { IsFolded: false } && !shell.IsSidePaneFolded, "Notes keeps its own: open");
        await PageAsync<DashboardViewModel>(vm, "Dashboard", null, 700);
        await Until(() => !shell.HasSidePane, 30);
        CtrlKey159(window, Key.Q);
        await Task.Delay(200);
        Check(log, !shell.HasSidePane && topButton?.Visibility == Visibility.Hidden && settings.FoldedSidePanes == "Videos",
            $"the Dashboard has no side panel: the button steps aside (keeping its place: {topButton?.Visibility}) and Ctrl+Q leaves things as they were");

        // back on Videos: still folded; the rail unfolds it
        await PageAsync<VideosViewModel>(vm, "Videos", null, 700);
        await Until(() => (pane = Pane159(window, "Videos")) != null, 30);
        rail = pane == null ? null : FindVisuals<Button>(pane).FirstOrDefault(b => b.Name == "PART_Unfold");
        Check(log, pane is { IsFolded: true } && shell.IsSidePaneFolded, "back on Videos: still folded");
        Click152(rail);
        await Until(() => pane?.IsFolded == false && pane.ActualWidth > 150, 30);
        Check(log, pane is { IsFolded: false } && settings.FoldedSidePanes == "" && Math.Abs(pane.ActualWidth - open) < 1.5, $"clicking the rail unfolds it ({pane?.ActualWidth:0} px)");

        // the top bar's button
        Click152(topButton);
        await Until(() => pane?.IsFolded == true, 30);
        bool byButton = pane?.IsFolded == true;
        Click152(topButton);
        await Until(() => pane?.IsFolded == false, 30);
        Check(log, byButton && pane?.IsFolded == false, "the top bar's button folds and unfolds it");

        // while a video plays the panel steps aside (as before) — and so does the button
        await videos.PlayCommand.ExecuteAsync(videos.Visible.FirstOrDefault() ?? (await Svc<DataStore>().ListAsync<Video>()).FirstOrDefault());
        await Until(() => videos.Playing != null && !shell.HasSidePane, 40);
        Check(log, videos.Playing == null || !shell.HasSidePane && topButton?.Visibility == Visibility.Hidden, "while a video plays there's no panel, so no button");
        if (videos.Playing != null) await videos.ClosePlayerCommand.ExecuteAsync(null);
        await Until(() => shell.HasSidePane, 30);

        // keyboard focus doesn't stay inside a panel that folds away (Library's search box)
        await PageAsync<LibraryViewModel>(vm, "Library", null, 1200);
        SidePane? library = null;
        await Until(() => (library = Pane159(window, "Library")) != null, 40);
        var box = library == null ? null : FindVisuals<TextBox>(library).FirstOrDefault(t => t.IsVisible);
        bool focused = box?.Focus() == true && box.IsKeyboardFocusWithin;
        shell.ToggleSidePaneCommand.Execute(null);
        await Until(() => library?.IsFolded == true, 30);
        await Task.Delay(300);
        var now = Keyboard.FocusedElement as DependencyObject;
        bool left = now == null || library == null || !(library.Content is DependencyObject content && IsInside159(now, content));
        Check(log, library?.IsFolded == true && (!focused || left), focused ? $"the search box had the focus; folded, it's on {now?.GetType().Name}" : "(the focus couldn't be set on this desktop — skipped)");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "library-folded.png"));
        shell.ToggleSidePaneCommand.Execute(null);
        await Until(() => library?.IsFolded == false, 30);

        // a page made again (F5 reads every tab again) comes back folded
        await PageAsync<NotesViewModel>(vm, "Notes", null, 700);
        shell.ToggleSidePaneCommand.Execute(null);
        await Until(() => shell.IsSidePaneFolded, 30);
        var before = shell.GetPage<NotesViewModel>("Notes");
        await shell.RefreshAllAsync();
        await Until(() => shell.GetPage<NotesViewModel>("Notes") is { } n && !ReferenceEquals(n, before) && Pane159(window, "Notes") != null, 60);
        var again = Pane159(window, "Notes");
        Check(log, !ReferenceEquals(shell.GetPage<NotesViewModel>("Notes"), before) && again is { IsFolded: true } && shell.HasSidePane && shell.IsSidePaneFolded,
            "after F5 (every tab made again) Notes' panel is still folded, and the button still knows it's there");
        shell.ToggleSidePaneCommand.Execute(null);
        await Until(() => !shell.IsSidePaneFolded, 30);
        Check(log, settings.FoldedSidePanes == "", $"everything unfolded again (“{settings.FoldedSidePanes}”)");
    }

    private static bool IsInside159(DependencyObject child, DependencyObject parent)
    {
        for (var d = child; d != null; d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d))
            if (ReferenceEquals(d, parent)) return true;
        return false;
    }

    private static async Task AllPanes159Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        settings.OnlineFeatures = false;
        settings.FoldedSidePanes = "";
        var shell = vm.Shell!;
        var world = await Svc<WorldService>().CreateAsync("Pane test world");
        var results = new List<string>();
        var bad = new List<string>();
        var shots = new HashSet<string> { "Mail", "Vault", "Money", "Settings", "Calendar", "Worlds", "Contacts", "Sheets" };
        foreach (var key in PaneTabs159)
        {
            shell.NavigateTo(key, key == "Worlds" ? $"world:{world.Id}" : null);
            SidePane? pane = null;
            await Until(() => shell.SelectedItem?.Key == key && (pane = Pane159(window, key)) != null && shell.HasSidePane && pane.ActualWidth > 0, 80);
            if (pane == null) { bad.Add(key + ": no panel on screen"); continue; }
            if (key == "Mail")
            {
                // made again by F5 earlier: it reads its accounts again — the spinner must give way to the list
                var sw = System.Diagnostics.Stopwatch.StartNew();
                await Until(() => shell.GetPage<MailViewModel>("Mail") is { IsOpening: false } m && (!m.IsSetUp || m.Messages.Count > 0), 150);
                var mail = shell.GetPage<MailViewModel>("Mail");
                Check(log, mail is { IsOpening: false } && (!mail.IsSetUp || mail.Messages.Count == 3),
                    $"Mail (made again by F5) finished opening in {sw.ElapsedMilliseconds} ms: {mail?.Messages.Count} conversations (set up: {mail?.IsSetUp})");
            }
            double open = pane.ActualWidth;
            shell.ToggleSidePaneCommand.Execute(null);
            await Until(() => pane.IsFolded && pane.ActualWidth < 60, 30);
            bool folded = pane.IsFolded && Math.Abs(pane.ActualWidth - 44) < 1.5 && shell.IsSidePaneFolded && settings.FoldedSidePanes.Split(',').Contains(key);
            if (shots.Contains(key))
            {
                await Task.Delay(350);
                Capture(window, Path.Combine(dir, $"folded-{key.ToLowerInvariant()}.png"));
            }
            shell.ToggleSidePaneCommand.Execute(null);
            await Until(() => !pane.IsFolded && pane.ActualWidth > 100, 30);
            bool back = !pane.IsFolded && Math.Abs(pane.ActualWidth - open) < 1.5 && !shell.IsSidePaneFolded;
            results.Add($"{key} {open:0}→44");
            if (!folded || !back) bad.Add($"{key}: folded={folded} back={back} ({open:0} → {pane.ActualWidth:0}, “{settings.FoldedSidePanes}”)");
        }
        Check(log, bad.Count == 0, bad.Count == 0 ? $"all {PaneTabs159.Length} tabs fold and unfold their own panel: {string.Join(" · ", results)}" : "panels: " + string.Join(" | ", bad));
        Check(log, settings.FoldedSidePanes == "", "and each came back");
        await Svc<WorldService>().DeleteWorldAsync(world);
    }

    private static async Task PaneKeys159Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var keys = Svc<KeyBindingService>();
        var shell = vm.Shell!;
        var ctrlQ = new KeyChord(ModifierKeys.Control, Key.Q);
        var altQ = new KeyChord(ModifierKeys.Alt, Key.Q);
        Check(log, keys.Text(KeyBindingService.SidePaneAction) == "Ctrl+Q" && KeyBindingService.TakenBy(ctrlQ) == null && keys.ActionFor(ctrlQ) == KeyBindingService.SidePaneAction,
            "Ctrl+Q by default — yours to change (not reserved)");
        var sheet = Shortcuts.All.First(g => g.Title == "Everywhere").Items.FirstOrDefault(i => i.Action.StartsWith("Fold or unfold the tab's own side panel", StringComparison.Ordinal));
        Check(log, sheet?.Keys == "Ctrl+Q", $"the cheat sheet (F1) lists it: {sheet?.Keys} — {sheet?.Action}");

        var settingsPage = await PageAsync<SettingsViewModel>(vm, "Settings", "Bindings", 900);
        Check(log, settingsPage.SidePaneKey.Keys == "Ctrl+Q", $"Settings → Key bindings has a row for it: {settingsPage.SidePaneKey.Title} — {settingsPage.SidePaneKey.Keys}");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "key-bindings.png"));
        settingsPage.CommitKey(settingsPage.SidePaneKey, altQ);
        await PageAsync<NotesViewModel>(vm, "Notes", null, 700);
        await Until(() => shell.HasSidePane, 30);
        bool oldKeys = shell.TryRunKeyBinding(ctrlQ);
        bool newKeys = shell.TryRunKeyBinding(altQ);
        await Until(() => shell.IsSidePaneFolded, 20);
        bool foldedByAlt = shell.IsSidePaneFolded;
        shell.TryRunKeyBinding(altQ);
        await Until(() => !shell.IsSidePaneFolded, 20);
        var line = Shortcuts.All.First(g => g.Title == "Everywhere").Items.First(i => i.Action.StartsWith("Fold or unfold", StringComparison.Ordinal));
        Check(log, !oldKeys && newKeys && foldedByAlt && !shell.IsSidePaneFolded && line.Keys == "Alt+Q" && shell.SidePaneTip.Contains("Alt+Q"),
            $"given Alt+Q: Ctrl+Q does nothing now ({oldKeys}), Alt+Q folds and unfolds ({foldedByAlt}), the cheat sheet and tooltip say Alt+Q (“{shell.SidePaneTip}”)");
        settingsPage = await PageAsync<SettingsViewModel>(vm, "Settings", "Bindings", 700);
        settingsPage.ClearKeyCommand.Execute(settingsPage.SidePaneKey);
        Check(log, keys.Get(KeyBindingService.SidePaneAction) == null && !shell.TryRunKeyBinding(altQ) && settingsPage.SidePaneKey.Message?.Contains("top bar") == true,
            $"cleared: no keys at all ({settingsPage.SidePaneKey.Message})");
        keys.ResetAll();
        Check(log, keys.Text(KeyBindingService.SidePaneAction) == "Ctrl+Q" && keys.Text(KeyBindingService.PrivacyAction) == "Ctrl+Shift+H", "Reset: Ctrl+Q and Ctrl+Shift+H again");
        // Ctrl+Q given to a tab before 1.5.9 (an older settings file): that stays, the new default steps aside
        (Svc<SettingsService>().Current.KeyBindings ??= [])["page:Board"] = "Ctrl+Q";
        typeof(KeyBindingService).GetField("_lookup", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(keys, null);
        Check(log, keys.Get(KeyBindingService.SidePaneAction) == null && keys.ActionFor(ctrlQ) == "page:Board",
            $"Ctrl+Q already yours for a tab: it keeps opening it ({keys.ActionFor(ctrlQ)}), the side panel has no keys until you give it some");
        keys.ResetAll();
        await PageAsync<DashboardViewModel>(vm, "Dashboard", null, 500);
    }
}
#endif
