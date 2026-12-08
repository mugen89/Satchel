#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using Satchel.Controls;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 (38): files kept with things — the file box on a contact, a project, a task, a Home &amp; car thing, a meter, a
/// licence and a trip; the File vault behind it. Nothing is opened in another app (the vault's opening is caught), every
/// name is made up, and the files are random bytes in the test's own folder.
/// </summary>
internal static partial class DebugAutomation
{
    private static string FileBoxDir200(string dir)
    {
        var folder = Path.Combine(dir, "fileboxes");
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string FileBoxFile200(string dir, string name, int size, int seed)
    {
        var path = Path.Combine(FileBoxDir200(dir), name);
        var bytes = new byte[size];
        new Random(seed).NextBytes(bytes);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>The box called this on the window, shown for this thing, its files read.</summary>
    private static async Task<FileBox?> FileBox200Async(Window window, string name, int ownerId)
    {
        FileBox? box = null;
        await Until(() => (box = FindVisuals<FileBox>(window).FirstOrDefault(b => b.Name == name && b.OwnerId == ownerId && b.IsVisible)) != null, 50);
        if (box == null) return null;
        await box.Reading;
        await box.ReloadAsync();
        return box;
    }

    private static int Links200(string owner, int ownerId) =>
        Svc<DataStore>().Run(db => db.FileLinks.Count(l => l.Owner == owner && l.OwnerId == ownerId));

    private static async Task<Contact> FileContact200Async(string first, string last)
    {
        var store = Svc<DataStore>();
        foreach (var old in (await store.ListAsync<Contact>()).Where(c => c.FirstName == first && c.LastName == last).ToList()) await store.DeleteForGoodAsync(old);
        var contact = new Contact { FirstName = first, LastName = last, Color = "teal" };
        await store.AddAsync(contact);
        return contact;
    }

    // ===== a contact's box: adding, the same file again, a folder, a private one =====

    private static async Task FileBoxAdd200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        await SplitReset200(vm);
        var store = Svc<DataStore>();
        var vault = Svc<FileVault>();
        var mara = await FileContact200Async("Mara", "Quillon (made-up)");
        var page = await PageAsync<ContactsViewModel>(vm, "Contacts", mara.Id, 1000);
        await Until(() => page.Selected?.Id == mara.Id, 30);
        var box = await FileBox200Async(window, "ContactFiles", mara.Id);
        Check(log, box != null && box.Files.Count == 0 && box.Empty.IsVisible
                   && box.Empty.Text == "A document, a scan, a photo — kept with this contact. Drop one here, or Add a file….",
            $"a contact's Files, none yet: “{box?.Empty.Text}”");
        if (box == null) return;

        var lease = FileBoxFile200(dir, "Lease (made-up).pdf", 48_000, 381);
        var scan = FileBoxFile200(dir, "Passport scan (made-up).png", 120_000, 382);
        int inVault = (await vault.LoadAsync()).Count;
        var added = await box.AddPathsAsync([lease, scan]);
        var files = box.Files;
        var links = store.Run(db => db.FileLinks.Where(l => l.Owner == "contact" && l.OwnerId == mara.Id).OrderBy(l => l.SortOrder).ToList());
        Check(log, added == 2 && files.Count == 2 && files[0].FileName == "Lease (made-up).pdf" && files[1].FileName == "Passport scan (made-up).png"
                   && links.Count == 2 && links[0].FileId == files[0].Id && (await vault.LoadAsync()).Count == inVault + 2 && files.All(f => f.Folder == "Contacts")
                   && File.Exists(lease) && File.Exists(scan),
            $"two files kept with her, in the File vault (folder {files.FirstOrDefault()?.Folder}): {string.Join(", ", files.Select(f => f.DisplayName))}; the originals stay");
        Check(log, LastToast200() == "2 files are kept with it, in the File vault (folder Contacts)", $"said: “{LastToast200()}”");
        var first = await vault.ReadAsync(files[0]);
        Check(log, first.SequenceEqual(File.ReadAllBytes(lease)) && files[0].Subtitle.Length > 0,
            $"what's kept is the file (in the vault, encrypted): {files[0].Subtitle}");

        added = await box.AddPathsAsync([lease]);
        Check(log, added == 0 && box.Files.Count == 2 && Links200("contact", mara.Id) == 2 && (await vault.LoadAsync()).Count == inVault + 2
                   && LastToast200() == "Lease (made-up).pdf is kept with it already",
            $"the same file again: nothing doubled — “{LastToast200()}”");

        added = await box.AddPathsAsync([FileBoxDir200(dir)]);
        Check(log, added == 0 && box.Files.Count == 2 && LastToast200() == "fileboxes: folders can't be added — drop the files inside it",
            $"a folder: “{LastToast200()}”");

        // a file of the vault already (kept with another thing): the one there is kept with her too, not a copy
        var chart = FileBoxFile200(dir, "Mooring chart (made-up).pdf", 30_000, 383);
        var (inProjects, _) = await FileLinks.AddAsync(store, vault, FileLinks.Project, 990_001, [chart], isPrivate: false);
        added = await box.AddPathsAsync([chart]);
        Check(log, added == 1 && box.Files.Count == 3 && box.Files[2].Id == inProjects[0].Id && (await vault.LoadAsync()).Count == inVault + 3
                   && inProjects[0].Folder == "Projects",
            "a file the vault has already (in Projects): that one is kept with her too — not a second copy");
        await FileLinks.UnlinkAsync(store, "project", 990_001, inProjects[0].Id);

        // a private thing's new files are private in the vault too
        var secret = FileBoxFile200(dir, "Medical letter (made-up).pdf", 22_000, 384);
        var (kept, _) = await FileLinks.AddAsync(store, vault, FileLinks.Contact, mara.Id + 1_000_000, [secret], isPrivate: true);
        var stored = store.Run(db => db.VaultFiles.IgnoreQueryFilters().First(f => f.Id == kept[0].Id));
        Check(log, kept.Count == 1 && stored.IsPrivate && kept[0].IsPrivate, "a private contact's new file is private in the File vault too");
        await vault.DeleteForeverAsync(kept);
    }

    // ===== using it: opening, taking a file off (Undo), from the vault, the vault's trash, another contact =====

    private static async Task FileBoxUse200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        await SplitReset200(vm);
        var store = Svc<DataStore>();
        var vault = Svc<FileVault>();
        var toasts = Svc<ToastService>();
        var mara = (await store.ListAsync<Contact>()).First(c => c.FirstName == "Mara" && c.LastName == "Quillon (made-up)");
        var page = await PageAsync<ContactsViewModel>(vm, "Contacts", mara.Id, 1000);
        await Until(() => page.Selected?.Id == mara.Id, 30);
        var box = await FileBox200Async(window, "ContactFiles", mara.Id);
        Check(log, box?.Files.Count == 3, $"her three files, read again: {string.Join(", ", box?.Files.Select(f => f.DisplayName) ?? [])}");
        if (box == null || box.Files.Count < 3) return;
        var lease = box.Files[0];
        var scan = box.Files[1];

        // opened: a copy from Satchel's data, in the app Windows uses (caught here)
        string? opened = null;
        FileVault.OpenCatcher = path => opened = path;
        try
        {
            var ok = await box.OpenAsync(lease);
            var kept = await vault.ReadAsync(lease);
            Check(log, ok && opened != null && opened.StartsWith(FileVault.TempRoot, StringComparison.OrdinalIgnoreCase)
                       && Path.GetFileName(opened) == "Lease (made-up).pdf" && File.ReadAllBytes(opened).SequenceEqual(kept),
                $"opened: a copy in Satchel's data (Data\\Temp\\…\\{Path.GetFileName(opened ?? "")}), in its app");
        }
        finally
        {
            FileVault.OpenCatcher = null;
            vault.StopWatching();
        }

        // taken off: it stays in the vault; Undo
        await box.TakeOffAsync(scan);
        Check(log, box.Files.Count == 2 && Links200("contact", mara.Id) == 2 && (await vault.LoadAsync()).Any(f => f.Id == scan.Id)
                   && LastToast200() == "Passport scan (made-up).png isn't kept with it any more — it stays in the File vault",
            $"taken off: “{LastToast200()}”");
        toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo")?.Action?.Invoke();
        await Until(() => box.Files.Count == 3, 30);
        Check(log, box.Files.Count == 3 && box.Files.Any(f => f.Id == scan.Id), "Undo: kept with her again");

        // from the File vault: the ones with her already aren't offered
        var (map, _) = await vault.AddBytesAsync(Encoding.UTF8.GetBytes("Harbour map, made up for the test"), "Harbour map (made-up).txt", "Maps");
        var picking = box.PickFromVaultAsync();
        var pick = await Dialog1411<PickDialogViewModel>();
        var offered = pick?.Options.Select(o => (o.Value as VaultFile)?.Id ?? 0).ToList() ?? [];
        var mapOption = pick?.Options.FirstOrDefault(o => o.Value is VaultFile { } f && f.Id == map.Id);
        Check(log, pick != null && mapOption != null && !offered.Contains(lease.Id) && !offered.Contains(scan.Id) && pick.Message == "Kept with Mara Quillon (made-up)."
                   && mapOption.Subtitle.StartsWith("Maps · ", StringComparison.Ordinal),
            $"From the File vault…: “{pick?.Title}” — {pick?.Options.Count} offered, not the ones with her; {mapOption?.Title} ({mapOption?.Subtitle})");
        if (pick != null && mapOption != null) pick.PickCommand.Execute(mapOption);
        else pick?.Cancel();
        var picked = await picking;
        Check(log, picked?.Id == map.Id && box.Files.Count == 4 && box.Files[3].Id == map.Id && map.Folder == "Maps",
            $"picked: kept with her (it stays in its folder, {map.Folder}) — {box.Files.Count} now");

        // the vault's trash: gone from the box; back with it
        await vault.TrashAsync([map]);
        await Until(() => box.Files.Count == 3, 40);
        bool hidden = box.Files.Count == 3;
        await vault.TrashAsync([map], trashed: false);
        await Until(() => box.Files.Count == 4, 40);
        Check(log, hidden && box.Files.Count == 4, "deleted in the File vault: not on her panel; put back: there again");
        await vault.DeleteForeverAsync([map]);
        await Until(() => box.Files.Count == 3, 40);
        Check(log, box.Files.Count == 3 && store.Run(db => db.FileLinks.Count(l => l.FileId == map.Id)) == 0, "deleted for good: its link goes too");

        // another contact: its own box (none); back: hers
        var ivo = await FileContact200Async("Ivo", "Brannick (made-up)");
        page = await PageAsync<ContactsViewModel>(vm, "Contacts", ivo.Id, 1000);
        await Until(() => box.OwnerId == ivo.Id && box.Files.Count == 0, 40);
        bool other = box.OwnerId == ivo.Id && box.Files.Count == 0 && box.Empty.IsVisible;
        page = await PageAsync<ContactsViewModel>(vm, "Contacts", mara.Id, 1000);
        await Until(() => box.OwnerId == mara.Id && box.Files.Count == 3, 40);
        Check(log, other && box.Files.Count == 3, "another contact: its own (none yet); back to her: her three");

        // shown in the File vault
        FileBox.ShowInVault(lease);
        await Until(() => vm.Shell?.GetPage<FilesViewModel>("Files")?.Selected?.Id == lease.Id, 40);
        Check(log, vm.Shell?.GetPage<FilesViewModel>("Files")?.Selected?.Id == lease.Id, "Show it in the File vault: there, picked");
        await store.DeleteForGoodAsync(ivo);
    }

    // ===== every panel with a box =====

    private static async Task FileBoxPanels200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        await SplitReset200(vm);
        var store = Svc<DataStore>();
        var vault = Svc<FileVault>();
        int seed = 400;

        async Task Try(string what, string boxName, string owner, int id, string folder)
        {
            var box = await FileBox200Async(window, boxName, id);
            if (box == null)
            {
                Check(log, false, $"{what}: no file box shown");
                return;
            }
            var path = FileBoxFile200(dir, $"{what} paper (made-up).pdf", 9_000 + seed, ++seed);
            var added = await box.AddPathsAsync([path]);
            var link = store.Run(db => db.FileLinks.FirstOrDefault(l => l.Owner == owner && l.OwnerId == id));
            var file = link == null ? null : store.Run(db => db.VaultFiles.FirstOrDefault(f => f.Id == link.FileId));
            Check(log, added == 1 && box.Files.Count == 1 && file?.Folder == folder && file.FileName == $"{what} paper (made-up).pdf",
                $"{what}: a file kept with it, in the File vault (folder {file?.Folder})");
        }

        var project = new Project { Name = "Harbour wall repairs (made-up)" };
        await store.AddAsync(project);
        var projects = await PageAsync<ProjectsViewModel>(vm, "Projects", project.Id, 1200);
        await Until(() => projects.Selected?.Id == project.Id, 30);
        await Try("Project", "ProjectFiles", "project", project.Id, "Projects");

        var task = new TaskItem { Title = "Renew the mooring permit (made-up)" };
        await store.AddAsync(task);
        var tasks = await PageAsync<TasksViewModel>(vm, "Tasks", null, 700);
        await tasks.LoadAsync();
        tasks = await PageAsync<TasksViewModel>(vm, "Tasks", task.Id, 700);
        await Until(() => tasks.Detail?.Task.Id == task.Id, 30);
        await Try("Task", "TaskFiles", "task", task.Id, "Tasks");

        var boiler = new HomeItem { Name = "Boathouse boiler (made-up)" };
        await store.AddAsync(boiler);
        var home = await PageAsync<HomeCarViewModel>(vm, "HomeCar", new HomeTarget("Item", boiler.Id), 1000);
        await Until(() => home.Current?.Item.Id == boiler.Id, 30);
        await Try("Thing", "HomeFiles", "home", boiler.Id, "Home & car");

        var meter = new UtilityMeter { Name = "Boathouse water (made-up)", Kind = MeterKind.Water, Unit = "m³" };
        await store.AddAsync(meter);
        var meters = await PageAsync<MetersViewModel>(vm, "Meters", meter.Id, 1000);
        await Until(() => meters.Selected?.Id == meter.Id, 30);
        await Try("Meter", "MeterFiles", "meter", meter.Id, "Meters");

        var key = new LicenseKey { Name = "Chart plotter Pro (made-up)" };
        await store.AddAsync(key);
        var licenses = await PageAsync<LicensesViewModel>(vm, "Licenses", key.Id, 1000);
        await Until(() => licenses.Selected?.Id == key.Id, 30);
        await Try("Licence", "LicenseFiles", "license", key.Id, "Licences");

        var trip = new Trip { Name = "Ferry to Vell (made-up)", Place = "Vell", StartsOn = DateTime.Today.AddDays(40), EndsOn = DateTime.Today.AddDays(43) };
        await store.AddAsync(trip);
        var travel = await PageAsync<TravelViewModel>(vm, "Travel", trip.Id, 1000);
        await Until(() => travel.Selected?.Id == trip.Id, 30);
        travel.Tab = "bookings";
        await Try("Trip", "TripFiles", "trip", trip.Id, "Travel");

        // a thing deleted (into Recently deleted) and put back: its files with it again (the same id)
        var entry = await store.BinAsync(meter, db =>
        {
            db.Remove(meter);
            db.SaveChanges();
        });
        if (entry is int binned) await store.RestoreFromBinAsync(binned);
        meters = await PageAsync<MetersViewModel>(vm, "Meters", meter.Id, 1000);
        await Until(() => meters.Selected?.Id == meter.Id, 30);
        var again = await FileBox200Async(window, "MeterFiles", meter.Id);
        Check(log, again?.Files.Count == 1, $"a meter deleted and put back from Recently deleted: its file with it again ({again?.Files.Count})");
    }

    // ===== how it looks =====

    private static async Task FileBoxLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        var store = Svc<DataStore>();
        try
        {
            await SplitReset200(vm);
            var mara = (await store.ListAsync<Contact>()).First(c => c.FirstName == "Mara" && c.LastName == "Quillon (made-up)");
            var contacts = await PageAsync<ContactsViewModel>(vm, "Contacts", mara.Id, 1000);
            await Until(() => contacts.Selected?.Id == mara.Id, 30);
            var box = await FileBox200Async(window, "ContactFiles", mara.Id);
            box?.BringIntoView();
            Svc<ToastService>().Toasts.Clear();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "files-contact.png"));

            var task = (await store.ListAsync<TaskItem>()).First(t => t.Title == "Renew the mooring permit (made-up)");
            var tasks = await PageAsync<TasksViewModel>(vm, "Tasks", task.Id, 900);
            await Until(() => tasks.Detail?.Task.Id == task.Id, 30);
            (await FileBox200Async(window, "TaskFiles", task.Id))?.BringIntoView();
            Svc<ToastService>().Toasts.Clear();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "files-task.png"));
            tasks.CloseDetailCommand.Execute(null);

            var boiler = (await store.ListAsync<HomeItem>()).First(h => h.Name == "Boathouse boiler (made-up)");
            var home = await PageAsync<HomeCarViewModel>(vm, "HomeCar", new HomeTarget("Item", boiler.Id), 1000);
            await Until(() => home.Current?.Item.Id == boiler.Id, 30);
            (await FileBox200Async(window, "HomeFiles", boiler.Id))?.BringIntoView();
            Svc<ToastService>().Toasts.Clear();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "files-home.png"));

            var meter = (await store.ListAsync<UtilityMeter>()).First(m => m.Name == "Boathouse water (made-up)");
            await PageAsync<MetersViewModel>(vm, "Meters", meter.Id, 1000);
            settings.Theme = "graphite";
            (await FileBox200Async(window, "MeterFiles", meter.Id))?.BringIntoView();
            Svc<ToastService>().Toasts.Clear();
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "files-meter-dark.png"));
            Check(log, true, "pictures: files-contact, files-task, files-home, files-meter-dark");
        }
        finally { settings.Theme = theme; }
    }
}
#endif
