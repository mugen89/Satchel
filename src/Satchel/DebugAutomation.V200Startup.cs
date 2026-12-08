#if DEBUG
using System.IO;
using System.Text;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Software: what starts with Windows" (<c>--debug-v200-only Startup</c>): a command split into its file
/// and the rest, Task Manager's on and off, shortcuts read, an app's name, this PC's list read (only read — nothing is
/// written to the registry or the Startup folders); the Software entry each one is (by its file, a script named in the
/// command, the same name, one name inside the other); the view with a made-up list — what each is for, the caption, one
/// added to Software and opened, a new entry from the view; the look, light and dark. Every file and shortcut is in the
/// test's own folder.
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>The test's own files (made-up programs and a script) and two shortcuts, under {dir}\startup.</summary>
    private sealed record StartupFiles200(string Root, string Flowpad, string Clock, string Updater, string SyncBat, string Morning, string ClockLink, string GoneLink);

    private static StartupFiles200 StartupFilesFor200(string dir)
    {
        var root = Path.Combine(dir, "startup");
        string Make(string relative)
        {
            var path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "made-up file for the startup test — never run");
            return path;
        }
        var files = new StartupFiles200(root, Make(@"Flowpad\flowpad.exe"), Make(@"Tray Clock\clock.exe"), Make(@"Updater\updater.exe"), Make(@"Made Up Tools\sync now.bat"),
            Make(@"scripts\morning.ps1"), Path.Combine(root, "links", "Tray Clock.lnk"), Path.Combine(root, "links", "Gone.lnk"));
        Directory.CreateDirectory(Path.Combine(root, "links"));
        ShellLinks.Write(files.ClockLink, files.Clock, "--small");
        var gone = Make(@"gone\gone.exe");
        ShellLinks.Write(files.GoneLink, gone);
        File.Delete(gone);
        return files;
    }

    /// <summary>A made-up PC's startup places: two of yours, a shortcut, every account's (one 32-bit and off), an app's task.</summary>
    private static List<StartupRaw> StartupRaws200(StartupFiles200 f) =>
    [
        new("user-run", "Flowpad", $"\"{f.Flowpad}\" --tray", false),
        new("user-folder", "Tray Clock", "", false, f.ClockLink),
        new("machine-run32", "MadeUp Updater", $"\"{f.Updater}\" /silent", true),
        new("app", "PixelNotes", "MadeUpCo.PixelNotes_1a2b3c4d5e6f7!PixelNotesStartup", false),
        new("machine-run", "Old Helper", @"C:\Program Files\Made Up Old Helper\helper.exe", false),
        new("user-run", "Morning sync", $"powershell.exe -NoProfile -WindowStyle Hidden -File \"{f.Morning}\"", false)
    ];

    // ===== reading and making sense of it =====

    private static Task StartupRead200Async(string dir, StringBuilder log)
    {
        var f = StartupFilesFor200(dir);
        var windir = Environment.ExpandEnvironmentVariables("%windir%");
        // ----- a command: its file and the rest -----
        var cases = new (string Command, string Exe, string Args)[]
        {
            ($"\"{f.Flowpad}\" --tray", f.Flowpad, "--tray"),
            (@"C:\Program Files\Made Up\flowpad.exe -m", @"C:\Program Files\Made Up\flowpad.exe", "-m"),
            (@"%windir%\system32\made-up-tray.exe", windir + @"\system32\made-up-tray.exe", ""),
            ("rundll32.exe made-up.dll,Start", "rundll32.exe", "made-up.dll,Start"),
            ($"{f.SyncBat} --quiet", f.SyncBat, "--quiet"),
            ($"\"{f.Morning}", f.Morning, ""),
            ("   ", "", "")
        };
        var wrong = cases.Where(c => StartupApps.SplitCommand(c.Command) != (c.Exe, c.Args)).Select(c => $"{c.Command} → {StartupApps.SplitCommand(c.Command)}").ToList();
        Check(log, wrong.Count == 0, wrong.Count == 0 ? $"{cases.Length} commands split into the file and the rest (quoted, up to the .exe, %windir%, a .bat in a folder with spaces)" : "split wrong: " + string.Join("; ", wrong));

        // ----- Task Manager's bytes, an app's name -----
        Check(log, !StartupApps.IsTurnedOff(null) && !StartupApps.IsTurnedOff([]) && !StartupApps.IsTurnedOff([2, 0, 0]) && !StartupApps.IsTurnedOff([6])
                   && StartupApps.IsTurnedOff([3, 0, 0]) && StartupApps.IsTurnedOff([7]),
            "Task Manager's bytes: none, 2 and 6 are on; 3 and 7 are off");
        Check(log, StartupApps.AppName("MadeUpCo.PixelNotes_1a2b3c4d5e6f7") == "PixelNotes" && StartupApps.AppName("Flowpad_9z8y7x") == "Flowpad" && StartupApps.AppName("Plain") == "Plain",
            $"an app's name from its package: {StartupApps.AppName("MadeUpCo.PixelNotes_1a2b3c4d5e6f7")}, {StartupApps.AppName("Flowpad_9z8y7x")}");

        // ----- shortcuts (the test's own) -----
        var (target, args) = ShellLinks.Read(f.ClockLink);
        Check(log, string.Equals(target, f.Clock, StringComparison.OrdinalIgnoreCase) && args == "--small", $"a shortcut read: {Path.GetFileName(target)} {args}");
        Check(log, ShellLinks.Read(Path.Combine(f.Root, "no-such.lnk")) == ("", ""), "a shortcut that isn't there: nothing, no error");

        // ----- made sense of -----
        var raws = StartupRaws200(f);
        raws.Add(new StartupRaw("common-folder", "sync now.bat", f.SyncBat, false));
        raws.Add(new StartupRaw("user-folder", "Gone", "", true, f.GoneLink));
        var built = StartupApps.Build(raws);
        Check(log, built.Select(e => e.Name).SequenceEqual(["Flowpad", "Morning sync", "Old Helper", "PixelNotes", "sync now.bat", "Tray Clock", "Gone", "MadeUp Updater"]),
            $"by name, the ones turned off last: {string.Join(", ", built.Select(e => e.Name))}");
        StartupEntry E(string name) => built.First(e => e.Name == name);
        Check(log, E("Tray Clock") is { Command: var cmd, Arguments: "--small", FileMissing: false, SourceText: "Startup folder · your account" }
                   && cmd == $"\"{f.Clock}\" --small" && string.Equals(E("Tray Clock").ExePath, f.Clock, StringComparison.OrdinalIgnoreCase),
            $"a shortcut: {E("Tray Clock").Command}");
        Check(log, E("Gone") is { FileMissing: true, IsOff: true } && E("Old Helper") is { FileMissing: true, SourceText: "Registry · every account" }
                   && E("Flowpad") is { FileMissing: false, Arguments: "--tray" } && E("sync now.bat") is { FileMissing: false, ExePath: var bat } && bat == f.SyncBat,
            "files that aren't there (a shortcut's target, a command's) are said; a Startup folder file with spaces in its path is there");
        Check(log, E("PixelNotes") is { ExePath: "", FileMissing: false, SourceText: "App startup task · your account" }
                   && E("MadeUp Updater") is { IsOff: true, SourceText: "Registry · every account (32-bit)", Arguments: "/silent" },
            "an app's startup task, and a 32-bit one turned off");

        // ----- this PC (only read) -----
        var real = StartupApps.ReadRaw();
        var realBuilt = StartupApps.Build(real);
        Check(log, realBuilt.Count == real.Count, $"this PC read (nothing changed): {realBuilt.Count(e => !e.IsOff)} start with Windows, {realBuilt.Count(e => e.IsOff)} turned off");
        return Task.CompletedTask;
    }

    // ===== the Software entry each one is =====

    private static Task StartupMatch200Async(string dir, StringBuilder log)
    {
        var f = StartupFilesFor200(dir);
        var pwsh = new SoftwareItem { Kind = SoftwareKind.Program, Name = "PowerShell 7", DetectName = "PowerShell 7-x64", Path = @"%windir%\System32\WindowsPowerShell\v1.0\powershell.exe" };
        var flowpad = new SoftwareItem { Kind = SoftwareKind.Program, Name = "Flowpad Desktop", Path = f.Flowpad };
        var morning = new SoftwareItem { Kind = SoftwareKind.Script, Name = "Morning notes", Path = f.Morning };
        var clipperPro = new SoftwareItem { Kind = SoftwareKind.Program, Name = "Clipper Pro" };
        var clipper = new SoftwareItem { Kind = SoftwareKind.Program, Name = "Clipper" };
        var git = new SoftwareItem { Kind = SoftwareKind.Program, Name = "Git" };
        var trayLib = new SoftwareItem { Kind = SoftwareKind.Library, Name = "Tray Clock" };
        var pixel = new SoftwareItem { Kind = SoftwareKind.Program, Name = "Pixel Notes" };
        var items = new List<SoftwareItem> { pwsh, clipperPro, flowpad, morning, clipper, git, trayLib, pixel };
        string PathOf(SoftwareItem s) => s.Path.Length > 0 ? SoftwareService.Expand(s.Path) : "";
        SoftwareItem? Match(StartupRaw raw) => StartupApps.MatchIn(items, StartupApps.Build([raw])[0], PathOf);

        Check(log, Match(new("user-run", "FP", $"\"{f.Flowpad}\" --tray", false)) == flowpad, "by its file (another name in the registry)");
        Check(log, Match(new("user-run", "Wake", $"powershell.exe -NoProfile -File \"{f.Morning}\"", false)) == morning,
            "a script named in a powershell command: the script — not PowerShell");
        Check(log, Match(new("user-run", "PowerShell", @"powershell.exe -Command Get-Date", false)) == pwsh,
            "PowerShell by its name there");
        Check(log, Match(new("user-run", "Clipper", @"C:\Made Up\cl.exe", false)) == clipper && Match(new("user-run", "MadeUpCo Clipper Helper", @"C:\Made Up\clh.exe", false)) == clipper,
            "the same name first (Clipper, though Clipper Pro is before it); one name inside the other (5 letters or more)");
        Check(log, Match(new("user-run", "GitHub Desktop", @"C:\Made Up\gh.exe", false)) == null && Match(new("user-folder", "Tray Clock", "", false, f.ClockLink)) == null,
            "a short name isn't looked for inside others (Git in GitHub Desktop); libraries aren't matched");
        Check(log, Match(new("app", "PixelNotes", "MadeUpCo.PixelNotes_1a2b!Startup", false)) == pixel, "an app by its name (PixelNotes is Pixel Notes)");
        return Task.CompletedTask;
    }

    // ===== the view =====

    /// <summary>Software's "Starts with Windows" over a made-up list, with three of them in Software.</summary>
    private static async Task<(SoftwareViewModel Page, StartupFiles200 Files)> StartupPage200Async(MainWindowViewModel vm, string dir)
    {
        var f = StartupFilesFor200(dir);
        var raws = StartupRaws200(f);
        StartupApps.ForTests = () => raws;
        var page = await PageAsync<SoftwareViewModel>(vm, "Software", "startup", 900);
        // the page's own first load done (at a slow moment it outlasts the wait above)
        await Until(() => page.IsStartupOpen && !page.IsLoading, 100);
        var store = Svc<DataStore>();
        var names = new[] { "Flowpad", "Pixel Notes", "Morning sync", "Tray Clock" };
        foreach (var old in store.Run(db => db.SoftwareItems.AsEnumerable().Where(s => names.Contains(s.Name)).ToList())) await store.DeleteForGoodAsync(old);
        await store.AddAsync(new SoftwareItem { Kind = SoftwareKind.Program, Name = "Flowpad", Path = SoftwareService.Shorten(f.Flowpad), DetectBy = SoftwareDetect.File,
            Purpose = "Keeps the made-up notebooks in step between computers" });
        await store.AddAsync(new SoftwareItem { Kind = SoftwareKind.Program, Name = "Pixel Notes" });
        await store.AddAsync(new SoftwareItem { Kind = SoftwareKind.Script, Name = "Morning sync", Flavor = "powershell", Path = SoftwareService.Shorten(f.Morning), DetectBy = SoftwareDetect.File,
            Purpose = "Pulls the notes before work\nand more on a second line" });
        await page.LoadAsync();
        page.SelectedFilter = page.StartupFilter;
        await Until(() => page.StartupRows.Count == 6 && page.StartupRows.Count(r => r.IsInSoftware) == 3);
        Svc<ToastService>().Toasts.Clear();
        return (page, f);
    }

    private static async Task StartupView200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        try
        {
            var (page, f) = await StartupPage200Async(vm, dir);
            StartupRow? R(string name) => page.StartupRows.FirstOrDefault(r => r.Entry.Name == name);
            Check(log, page.IsStartupOpen && !page.IsListShown && page.Selected == null && page.StartupFilter.Count == 5,
                $"the view: its own (no list), side panel {page.StartupFilter.Count}");
            Check(log, page.StartupCaption == $"5 start with Windows · 1 turned off · 3 in Software — on {SoftwareService.ThisComputer}", page.StartupCaption);
            Check(log, R("Flowpad") is { IsInSoftware: true, Purpose: "Keeps the made-up notebooks in step between computers", Where: "Registry · your account" }
                       && R("Morning sync") is { Item.Kind: SoftwareKind.Script, Purpose: "Pulls the notes before work" },
                $"what each is for, from Software: {R("Flowpad")?.Purpose} · {R("Morning sync")?.Purpose} (the first line)");
            Check(log, R("PixelNotes") is { Title: "Pixel Notes", Purpose: "In Software — what it's for isn't said yet", Where: "App startup task · your account · “PixelNotes”" },
                $"one in Software with nothing said: {R("PixelNotes")?.Purpose} — {R("PixelNotes")?.Where}");
            Check(log, R("Old Helper") is { FileMissing: true, IsInSoftware: false, Purpose: "Not in Software" } && R("MadeUp Updater") is { IsOff: true }
                       && page.StartupRows[^1].Entry.Name == "MadeUp Updater",
                "one whose file isn't there; one turned off, last");

            // ----- one added to Software -----
            var before = page.AllFilter.Count;
            await page.AddStartupToSoftwareCommand.ExecuteAsync(R("Tray Clock"));
            var added = R("Tray Clock")?.Item;
            var toast = Svc<ToastService>().Toasts.LastOrDefault();
            Check(log, added is { Kind: SoftwareKind.Program, Name: "Tray Clock", DetectBy: SoftwareDetect.File } && SoftwareService.Expand(added.Path) == f.Clock
                       && (page.ThisPlace == null || added.HereState == SoftwareState.Installed) && page.StartupCaption.Contains("4 in Software"),
                $"added to Software: {added?.Name}, its file {added?.Path}, {added?.HereText} — {page.StartupCaption}");
            Check(log, toast is { Message: "Tray Clock added to Software — say what it's for", ActionText: "Open" }, $"toast: {toast?.Message}");
            await Until(() => added?.Icon != null, 20);
            toast?.Action?.Invoke();
            Check(log, ReferenceEquals(page.SelectedFilter, page.AllFilter) && page.Selected == added && page.IsListShown,
                $"Open: Everything, with it open ({page.Selected?.Name})");

            // ----- back: read again, matched by its file now -----
            page.SelectedFilter = page.StartupFilter;
            await Until(() => page.Selected == null && R("Tray Clock")?.Item?.Id == added?.Id);
            Check(log, page.Selected == null && R("Tray Clock") is { IsInSoftware: true, Where: "Startup folder · your account" } && page.StartupRows.Count(r => r.IsInSoftware) == 4,
                $"opened again: read again, Tray Clock found by its file ({R("Tray Clock")?.Item?.Name} #{R("Tray Clock")?.Item?.Id}, added #{added?.Id}, {R("Tray Clock")?.Where}; "
                + $"{page.StartupRows.Count(r => r.IsInSoftware)} in Software; open: {page.Selected?.Name ?? "none"})");

            // ----- a new entry from here goes to the list -----
            await page.New(SoftwareKind.Program);
            var made = page.Selected;
            Check(log, ReferenceEquals(page.SelectedFilter, page.AllFilter) && made != null && made.Kind == SoftwareKind.Program && page.IsListShown,
                "a new program from this view: in Everything, open");
            if (made != null) made.Name = "Made-up new program";
            Check(log, page.AllFilter.Count >= before + 2, $"Everything: {before} → {page.AllFilter.Count}");
        }
        finally
        {
            StartupApps.ForTests = null;
        }
    }

    private static async Task StartupLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var (page, _) = await StartupPage200Async(vm, dir);
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "software-startup.png"));
            Check(log, page.StartupRows.Count == 6, $"the look: {page.StartupCaption}");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "software-startup-dark.png"));
        }
        finally
        {
            settings.Theme = theme;
            StartupApps.ForTests = null;
        }
    }
}
#endif
