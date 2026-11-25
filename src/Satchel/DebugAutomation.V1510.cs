#if DEBUG
using System.IO;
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
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.5.10 checks (<c>--debug-v1510-test &lt;dir&gt;</c>, <c>--debug-v1510-only part,part</c>): the Software tab —
/// paths that survive another computer, matching names in Windows' list, the usual commands, reading Windows' list (only
/// reading), places (Home and Work, which one this computer is, a new one), programs and libraries checked (by Windows'
/// list, by a command), installing (the window is caught: nothing is installed), scripts run inside Satchel (output, exit
/// code, stop) and in a window (caught), a place's own file, what a script needs, "Scan this PC", links, search, privacy,
/// the page. Made-up names only (the repo is public); the scan's real program names aren't written to the log.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V1510TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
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
        settings.Current.AutoLockMinutes = 0;
        settings.Current.LockOnSessionLock = false;
        await Task.Delay(300);
        UiCommands.LinkCatcher = _ => { };
        var windows = new List<string>();
        SoftwareService.WindowCatcher = (command, folder, admin) => windows.Add((admin ? "[admin] " : "") + command);
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Paths, names and commands", () => { Logic1510(dir, log); return Task.CompletedTask; }),
                         ("Windows' list", () => WindowsList1510Async(log)),
                         ("Places", () => Places1510Async(window, vm, dir, log)),
                         ("Programs and libraries", () => Programs1510Async(window, vm, dir, log, windows)),
                         ("Scripts", () => Scripts1510Async(window, vm, dir, log, windows)),
                         ("Scan this PC", () => Scan1510Async(window, vm, dir, log)),
                         ("Links, search, privacy", () => Links1510Async(window, vm, dir, log)),
                         ("The page", () => Page1510Async(window, vm, dir, log)),
                     })
            {
                if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v1510-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                File.WriteAllText(Path.Combine(dir, "v1510.txt"), log.ToString());
            }
        }
        finally
        {
            UiCommands.LinkCatcher = null;
            SoftwareService.WindowCatcher = null;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1510.txt"), log.ToString());
    }

    private static async Task<SoftwareViewModel> Software1510Async(MainWindowViewModel vm, object? parameter = null)
    {
        vm.Shell!.NavigateTo("Software", parameter);
        SoftwareViewModel? page = null;
        await Until(() => (page = vm.Shell.GetPage<SoftwareViewModel>("Software")) is { IsLoading: false } && page.Places.Count > 0, 80);
        await Task.Delay(200);
        return page ?? throw new InvalidOperationException("Software didn't open");
    }

    private static SoftwareItem Item1510(SoftwareViewModel page, string name) => page.All.First(s => s.Name == name);

    // ===== pure logic =====

    private static void Logic1510(string dir, StringBuilder log)
    {
        var app = AppPaths.AppDirectory.TrimEnd('\\');
        Check(log, SoftwareService.Expand("{Satchel}\\Scripts\\backup.ps1") == app + "\\Scripts\\backup.ps1"
                   && SoftwareService.Shorten(app + "\\Scripts\\backup.ps1") == "{Satchel}\\Scripts\\backup.ps1",
            $"{{Satchel}} = Satchel's folder, both ways: {SoftwareService.Shorten(app + "\\Scripts\\backup.ps1")}");
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var inProfile = Path.Combine(profile, "scripts", "tidy.py");
        Check(log, SoftwareService.Shorten(inProfile) == "%USERPROFILE%\\scripts\\tidy.py" && SoftwareService.Expand("%USERPROFILE%\\scripts\\tidy.py") == inProfile,
            "a file in your user folder is kept as %USERPROFILE%\\… (another computer, another user name) and found again");
        Check(log, SoftwareService.Shorten("Z:\\Tools\\thing.exe") == "Z:\\Tools\\thing.exe" && SoftwareService.Expand("\"C:\\A B\\c.cmd\"") == "C:\\A B\\c.cmd",
            "other paths stay as they are (quotes taken off)");

        bool M(string listed, string wanted) => SoftwareService.NameMatches(listed, wanted);
        Check(log, M("Git", "Git") && M("Git version 2.47.1", "Git") && !M("GitHub Desktop", "Git") && M("7-Zip 24.08 (x64)", "7-Zip") && M("Python 3.12.1 (64-bit)", "Python 3.12")
                   && !M("Python 3.11.9 (64-bit)", "Python 3.12") && !M("Gi", "Git") && M("visual studio code", "Visual Studio Code"),
            "names in Windows' list: \"Git\" finds \"Git version 2.47.1\", not \"GitHub Desktop\"; any case");

        var lib = new SoftwareItem { Kind = SoftwareKind.Library, Name = "requests", Flavor = "pip" };
        var git = new SoftwareItem { Kind = SoftwareKind.Program, Name = "Git", WingetId = "Git.Git" };
        var own = new SoftwareItem { Kind = SoftwareKind.Library, Name = "Odd lib", Flavor = "pip", DetectName = "odd-lib", InstallCommand = "py -m pip install odd-lib==2" };
        var module = new SoftwareItem { Kind = SoftwareKind.Library, Name = "Posh helper", Flavor = "psmodule", DetectName = "PoshHelper" };
        Check(log, SoftwareService.InstallCommandOf(lib) == "pip install requests" && SoftwareService.CheckCommandOf(lib) == "pip show requests"
                   && SoftwareService.InstallCommandOf(git) == "winget install --id Git.Git -e" && SoftwareService.CheckCommandOf(git) == "winget list --id Git.Git -e"
                   && SoftwareService.InstallCommandOf(own) == "py -m pip install odd-lib==2" && SoftwareService.CheckCommandOf(own) == "pip show odd-lib"
                   && SoftwareService.CheckCommandOf(module).Contains("Get-Module -ListAvailable -Name 'PoshHelper'", StringComparison.Ordinal)
                   && SoftwareService.InstallCommandOf(new SoftwareItem { Kind = SoftwareKind.Program, Name = "No id" }) == "",
            "the usual commands: pip, winget, a PowerShell module (by its package name); your own wins; none without an id");
        Check(log, SoftwareService.DefaultDetect(git) == SoftwareDetect.WindowsList && SoftwareService.DefaultDetect(lib) == SoftwareDetect.Command
                   && SoftwareService.DefaultDetect(new SoftwareItem { Kind = SoftwareKind.Library, Flavor = "nuget", Name = "x" }) == SoftwareDetect.Hand
                   && SoftwareService.DefaultDetect(new SoftwareItem { Kind = SoftwareKind.Script }) == SoftwareDetect.File,
            "how each is told by default: programs by Windows' list, libraries by a command (by hand when there's none), scripts by their file");

        var script = new SoftwareItem { Kind = SoftwareKind.Script, Arguments = "--fast" };
        Check(log, SoftwareService.RunCommandOf(script, "C:\\S\\a.ps1") == "powershell -NoProfile -ExecutionPolicy Bypass -File \"C:\\S\\a.ps1\" --fast"
                   && SoftwareService.RunCommandOf(script, "C:\\S\\b.py") == "python \"C:\\S\\b.py\" --fast"
                   && SoftwareService.RunCommandOf(script, "C:\\S\\c.cmd") == "\"C:\\S\\c.cmd\" --fast"
                   && SoftwareService.RunCommandOf(new SoftwareItem { Kind = SoftwareKind.Script, Flavor = "node" }, "C:\\S\\d.txt") == "node \"C:\\S\\d.txt\""
                   && SoftwareService.RunCommandOf(new SoftwareItem { Kind = SoftwareKind.Script, RunWith = "pwsh -File \"{file}\" {args}", Arguments = "x" }, "C:\\S\\e.ps1") == "pwsh -File \"C:\\S\\e.ps1\" x"
                   && SoftwareService.RunCommandOf(new SoftwareItem { Kind = SoftwareKind.Script }, "C:\\S\\f.txt") == "",
            "how a script runs: by its file's language (or the one chosen), your own way with {file} and {args}; an unknown file opens with its program");
        Check(log, SoftwareFlavors.LanguageForFile("x.PS1") == "powershell" && SoftwareFlavors.LanguageForFile("x.cmd") == "batch" && SoftwareFlavors.LanguageForFile("x.sh") == "bash"
                   && SoftwareFlavors.LanguageForFile("x.unknown") == "", "a file's language from its extension");

        var item = new SoftwareItem();
        item.SetAt(3, a => { a.Installed = true; a.Path = "D:\\x.ps1"; });
        item.SetAt(5, a => a.Installed = false);
        item.SetAt(5, a => a.Installed = null);
        Check(log, item.Places.Count == 1 && item.At(3) is { Installed: true, Path: "D:\\x.ps1" } && item.At(5) == null,
            "each place's entry is kept as JSON; one with nothing left in it goes");
        item.SetOnlyAt([5, 3]);
        Check(log, item.OnlyAt == ",3,5," && item.IsFor(3) && !item.IsFor(4) && new SoftwareItem().IsFor(4), "only at some places (,3,5,) — or every place");
    }

    // ===== Windows' list =====

    private static async Task WindowsList1510Async(StringBuilder log)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var programs = await Task.Run(SoftwareService.ReadInstalledPrograms);
        sw.Stop();
        Check(log, programs.Count > 5 && programs.All(p => p.Name.Length > 0) && programs.Select(p => (p.Name.ToLowerInvariant(), p.Version)).Distinct().Count() == programs.Count,
            $"Windows' list read (only read): {programs.Count} programs in {sw.ElapsedMilliseconds} ms, each name once, none without a name");
        var withIcon = programs.FirstOrDefault(p => SoftwareService.IconPng(p.IconSpec) != null);
        var png = withIcon == null ? null : SoftwareService.IconPng(withIcon.IconSpec);
        Check(log, png is { Length: > 100 } && png[1] == (byte)'P' && png[2] == (byte)'N' && png[3] == (byte)'G', $"a program's own icon as a PNG ({png?.Length ?? 0} bytes)");
    }

    // ===== places =====

    private static async Task Places1510Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        Check(log, page.Places.Select(p => p.Name).SequenceEqual(["Home", "Work"]) && page.NeedsPlace && page.ThisPlace == null,
            $"the first time: Home and Work, and the question which one this computer is ({string.Join(", ", page.Places.Select(p => p.Name))})");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "first-open.png"));
        await page.SetThisPlaceCommand.ExecuteAsync(page.Places[0]);
        Check(log, page.ThisPlace?.Name == "Home" && page.Places[0].Has(SoftwareService.ThisComputer) && !page.Places[1].Has(SoftwareService.ThisComputer) && page.HereName == "Home",
            "“This computer is at Home”: its name goes to Home");
        // a place of your own, then gone again
        _ = page.AddPlaceCommand.ExecuteAsync(null);
        if (await Dialog1411<CategoryDialogViewModel>() is { } add)
        {
            add.Name = "Lab";
            add.SaveCommand.Execute(null);
        }
        await Until(() => page.Places.Any(p => p.Name == "Lab"), 30);
        var lab = page.Places.FirstOrDefault(p => p.Name == "Lab");
        Check(log, lab != null && page.ThisPlace?.Name == "Home" && Svc<DataStore>().Run(db => db.SoftwarePlaces.Count()) == 3, "a new place: Lab (this computer stays at Home)");
        if (lab != null)
        {
            _ = page.EditPlaceCommand.ExecuteAsync(lab);
            (await Dialog1411<CategoryDialogViewModel>())?.DeleteCommand.Execute(null);
            (await Dialog1411<ConfirmDialogViewModel>())?.ConfirmCommand.Execute(null);
            await Until(() => page.Places.All(p => p.Name != "Lab"), 30);
        }
        Check(log, page.Places.Count == 2 && Svc<DataStore>().Run(db => db.SoftwarePlaces.Count()) == 2, "…and deleted (it asks first)");
    }

    // ===== programs and libraries =====

    private static async Task Programs1510Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log, List<string> windows)
    {
        var page = await Software1510Async(vm);
        if (page.ThisPlace == null) await page.SetThisPlaceCommand.ExecuteAsync(page.Places[0]);
        var home = page.ThisPlace!;
        var work = page.Places.First(p => !ReferenceEquals(p, home));
        var programs = await page.InstalledAsync(fresh: true);
        var real = programs.First();

        // a program Windows lists (named as it is there), and one it doesn't
        await page.New(SoftwareKind.Program);
        var listed = page.Selected!;
        listed.Name = "A program from Windows' list";
        listed.DetectName = real.Name;
        listed.Purpose = "Something on this PC";
        listed.Category = "Utilities";
        listed.MustHave = true;
        await page.New(SoftwareKind.Program);
        var ghost = page.Selected!;
        ghost.Name = "Moonbeam Editor";
        ghost.Purpose = "A made-up editor that isn't installed";
        ghost.Category = "Utilities";
        ghost.WingetId = "Moonbeam.Editor";
        ghost.MustHave = true;
        await page.FlushAsync();
        Check(log, listed.DetectBy == SoftwareDetect.WindowsList && ghost.DetectBy == SoftwareDetect.WindowsList && listed.HereState == SoftwareState.Unknown,
            "new programs are told by Windows' list; not checked yet");

        // libraries told by a command (made-up ones, with commands that answer yes and no)
        await page.New(SoftwareKind.Library);
        var yes = page.Selected!;
        yes.Name = "tidepool";
        yes.Purpose = "Reads tide tables";
        yes.Flavor = "pip";
        yes.DetectBy = SoftwareDetect.Command;
        yes.CheckCommand = "cmd /c exit 0";
        await page.New(SoftwareKind.Library);
        var no = page.Selected!;
        no.Name = "gullwing";
        no.Purpose = "Draws seabird charts";
        no.Flavor = "npm";
        no.DetectBy = SoftwareDetect.Command;
        no.CheckCommand = "cmd /c exit 1";
        no.MustHave = true;
        await page.FlushAsync();

        await page.CheckAllCommand.ExecuteAsync(null);
        Check(log, listed.HereState == SoftwareState.Installed && listed.At(home.Id)?.Version == real.Version && listed.At(home.Id)?.CheckedAt != null,
            $"“Check everything here”: the program Windows lists is installed at Home, with its version ({listed.HereText})");
        Check(log, ghost.HereState == SoftwareState.Missing && yes.HereState == SoftwareState.Installed && no.HereState == SoftwareState.Missing,
            $"the made-up program isn't; the library whose check ends with code 0 is, the other isn't ({ghost.HereText} / {yes.HereText} / {no.HereText})");
        Check(log, ghost.At(work.Id) == null && listed.At(work.Id) == null, "nothing is written for Work (this computer is at Home)");
        Check(log, page.MissingFilter.Count == 2 && page.MustHaveFilter.Count == 3 && page.UncheckedFilter.Count == 0,
            $"Missing here: the two must-haves that aren't installed ({page.MissingFilter.Count}); must have: {page.MustHaveFilter.Count}");
        if (listed.HasIcon) log.AppendLine("  (the program's own icon came from Windows)");

        // by hand: Work
        page.Selected = ghost;
        await Task.Delay(200);
        var workRow = page.PlaceRows.First(r => ReferenceEquals(r.Place, work));
        workRow.SetInstalledCommand.Execute(null);
        Check(log, ghost.At(work.Id)?.Installed == true && ghost.PlaceStates.Any(p => p.Place == work.Name && p.State == SoftwareState.Installed) && ghost.HereState == SoftwareState.Missing,
            "ticked by hand: installed at Work (still missing at Home)");
        workRow.IsFor = false;
        Check(log, ghost.OnlyAt == $",{home.Id}," && !ghost.IsFor(work.Id) && workRow.State == SoftwareState.NotHere, "not meant for Work: only at Home now");
        workRow.IsFor = true;
        Check(log, ghost.OnlyAt == "", "meant for every place again (no list kept)");

        // installing: one, then everything missing — the windows are caught, nothing is installed
        windows.Clear();
        _ = page.InstallCommand.ExecuteAsync(ghost);
        (await Dialog1411<ConfirmDialogViewModel>())?.ConfirmCommand.Execute(null);
        await Until(() => windows.Count == 1, 30);
        await Task.Delay(800);
        Check(log, windows.FirstOrDefault() == "winget install --id Moonbeam.Editor -e" && ghost.HereState == SoftwareState.Missing,
            $"Install opens a window with winget ({windows.FirstOrDefault()}); afterwards it's checked again — still missing");
        windows.Clear();
        Check(log, page.CanInstallMissing && page.MissingHereCount == 2, $"“Install what's missing”: {page.MissingHereCount} with an install command");
        _ = page.InstallMissingCommand.ExecuteAsync(null);
        var confirm = await Dialog1411<ConfirmDialogViewModel>();
        bool listsBoth = confirm?.Message.Contains("Moonbeam Editor", StringComparison.Ordinal) == true && confirm.Message.Contains("npm install -g gullwing", StringComparison.Ordinal);
        confirm?.ConfirmCommand.Execute(null);
        await Until(() => windows.Count == 1, 30);
        Check(log, listsBoth && windows.FirstOrDefault() == "winget install --id Moonbeam.Editor -e & npm install -g gullwing",
            $"…lists them first, then one window installs them one after the other: {windows.FirstOrDefault()}");
        await Task.Delay(800);

        page.SelectFilterCommand.Execute(page.MustHaveFilter);
        page.Selected = ghost;
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "must-have.png"));
        page.SelectFilterCommand.Execute(page.AllFilter);
    }

    // ===== scripts =====

    private static async Task Scripts1510Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log, List<string> windows)
    {
        var page = await Software1510Async(vm);
        if (page.ThisPlace == null) await page.SetThisPlaceCommand.ExecuteAsync(page.Places[0]);
        var home = page.ThisPlace!;
        var work = page.Places.First(p => !ReferenceEquals(p, home));
        var folder = Path.Combine(dir, "scripts");
        Directory.CreateDirectory(folder);
        var hello = Path.Combine(folder, "hello.cmd");
        File.WriteAllText(hello, "@echo off\r\necho Hello from the lighthouse\r\necho Second line %1\r\nexit /b 3\r\n");
        var ps = Path.Combine(folder, "tide.ps1");
        File.WriteAllText(ps, "Write-Output 'Tide report'\nWrite-Output ('Args: ' + ($args -join ','))\nexit 0\n");
        var slow = Path.Combine(folder, "slow.cmd");
        File.WriteAllText(slow, "@echo off\r\necho started\r\nping -n 40 127.0.0.1 >nul\r\necho never shown\r\n");

        // a batch script, run inside Satchel
        await page.New(SoftwareKind.Script);
        var s = page.Selected!;
        s.Name = "Lighthouse greeting";
        s.Purpose = "Says hello and ends with code 3";
        s.Category = "Maintenance";
        s.Path = hello;
        s.Flavor = SoftwareFlavors.LanguageForFile(hello);
        s.Arguments = "tonight";
        s.RunInWindow = false;
        s.AskBeforeRun = false;
        await page.FlushAsync();
        await Until(() => s.HereState == SoftwareState.Installed, 20);
        Check(log, s.HereState == SoftwareState.Installed && s.HereText == "Ready" && !s.IsPathMissing && s.Flavor == "batch", $"a script with its file here: {s.HereText}");
        await page.RunCommand.ExecuteAsync(s);
        Check(log, page.RunOutput.Contains("Hello from the lighthouse", StringComparison.Ordinal) && page.RunOutput.Contains("Second line tonight", StringComparison.Ordinal)
                   && page.RunStatus.Contains("code 3", StringComparison.Ordinal) && s.At(home.Id) is { ExitCode: 3, RanAt: not null },
            $"run inside Satchel: its output, the arguments, the exit code kept for Home ({page.RunStatus})");
        await Task.Delay(300);
        // the run changed the list on the side; the open entry's category box keeps showing its category (it went blank —
        // and a click into it and away would have saved it blank)
        var categoryBox = FindVisuals<ComboBox>(window).FirstOrDefault(c => c.IsVisible && c.IsEditable
            && System.Windows.Data.BindingOperations.GetBindingExpression(c, ComboBox.TextProperty)?.ParentBinding.Path.Path == "Selected.Category");
        Check(log, categoryBox?.Text == "Maintenance" && s.Category == "Maintenance", $"after the run the category box still says “{categoryBox?.Text}”");
        Capture(window, Path.Combine(dir, "script-output.png"));

        // PowerShell, its arguments
        await page.New(SoftwareKind.Script);
        var tide = page.Selected!;
        tide.Name = "Tide report";
        tide.Path = SoftwareService.Shorten(ps);
        tide.Flavor = "powershell";
        tide.Arguments = "one two";
        tide.RunInWindow = false;
        tide.AskBeforeRun = false;
        await page.FlushAsync();
        await page.RunCommand.ExecuteAsync(tide);
        Check(log, page.RunOutput.Contains("Tide report", StringComparison.Ordinal) && page.RunOutput.Contains("Args: one,two", StringComparison.Ordinal) && tide.At(home.Id)?.ExitCode == 0,
            $"a PowerShell script (with -ExecutionPolicy Bypass), its arguments: {page.RunStatus}");

        // stopped halfway
        await page.New(SoftwareKind.Script);
        var slowItem = page.Selected!;
        slowItem.Name = "Slow tide";
        slowItem.Path = slow;
        slowItem.Flavor = "batch";
        slowItem.RunInWindow = false;
        slowItem.AskBeforeRun = false;
        await page.FlushAsync();
        var running = page.RunCommand.ExecuteAsync(slowItem);
        await Until(() => page.RunOutput.Contains("started", StringComparison.Ordinal), 60);
        bool wasRunning = slowItem.IsRunning && page.IsSelectedRunning;
        page.StopRunCommand.Execute(slowItem);
        await running;
        Check(log, wasRunning && !slowItem.IsRunning && page.RunStatus.StartsWith("Stopped", StringComparison.Ordinal) && !page.RunOutput.Contains("never shown", StringComparison.Ordinal),
            $"Stop ends it (and what it started): {page.RunStatus}");

        // in a window (caught), and asking first — with what it needs that isn't installed here
        var gull = page.All.FirstOrDefault(x => x.Name == "gullwing");
        windows.Clear();
        s.RunInWindow = true;
        s.AskBeforeRun = true;
        if (gull != null) s.SetUses([gull.Id]);
        await page.FlushAsync();
        _ = page.RunCommand.ExecuteAsync(s);
        var ask = await Dialog1411<ConfirmDialogViewModel>();
        bool warns = gull == null || ask?.Message.Contains("Not installed here: gullwing", StringComparison.Ordinal) == true;
        ask?.ConfirmCommand.Execute(null);
        await Until(() => windows.Count == 1, 30);
        Check(log, ask != null && ask.Message.Contains(hello, StringComparison.Ordinal) && warns && windows.FirstOrDefault() == $"\"{hello}\" tonight",
            $"Run asks first (the command, and that gullwing isn't installed here), then opens a window: {windows.FirstOrDefault()}");
        Check(log, s.UsesText == "Needs gullwing" || gull == null, $"the list says what it needs: {s.UsesText}");

        // the file isn't there: at Work it lives somewhere else
        s.Path = Path.Combine(folder, "moved-away.cmd");
        await Until(() => s.IsPathMissing, 20);
        Check(log, s.IsPathMissing && s.HereState == SoftwareState.Missing && s.HereText == "Not found at Home" && page.MissingFilter.Count >= 1,
            $"a file that isn't there: “{s.HereText}”, in Missing here");
        s.SetAt(home.Id, a => a.Path = hello);
        await Until(() => !s.IsPathMissing, 20);
        Check(log, !s.IsPathMissing && s.HerePath == hello, "Home's own file is used at Home (the usual one is elsewhere)");
        await page.SetThisPlaceCommand.ExecuteAsync(work);
        Check(log, s.HerePath.EndsWith("moved-away.cmd", StringComparison.Ordinal) && s.IsPathMissing && s.HereText == "Not found at Work",
            "as Work: the usual file — missing there");
        await page.SetThisPlaceCommand.ExecuteAsync(home);
        Check(log, !s.IsPathMissing, "back at Home: found");

        page.Selected = s;
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "script-detail.png"));
    }

    // ===== Scan this PC =====

    private static async Task Scan1510Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        if (page.ThisPlace == null) await page.SetThisPlaceCommand.ExecuteAsync(page.Places[0]);
        int before = page.All.Count;
        _ = page.ScanCommand.ExecuteAsync(null);
        var scan = await Dialog1411<SoftwareScanDialogViewModel>();
        if (scan == null) { Check(log, false, "the scan opened"); return; }
        int tracked = scan.AllRows.Count(r => r.IsTracked);
        Check(log, scan.AllRows.Count > 5 && tracked >= 1 && scan.Rows.All(r => !r.IsTracked), $"the scan lists Windows' programs ({scan.AllRows.Count}); what's in Software already is marked and hidden ({tracked})");
        var pick = scan.Rows.Take(2).ToList();
        foreach (var r in pick) r.IsChecked = true;
        Check(log, scan.CanAdd && scan.AddText == "Add 2 programs", $"two ticked: “{scan.AddText}”");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "scan.png"));
        scan.AddCommand.Execute(null);
        await Until(() => page.All.Count == before + 2, 40);
        var added = page.All.Skip(before).ToList();
        Check(log, added.Count == 2 && added.All(a => a.Kind == SoftwareKind.Program && a.HereState == SoftwareState.Installed && a.DetectBy == SoftwareDetect.WindowsList)
                   && added.Select(a => a.Name).SequenceEqual(pick.Select(p => p.Name)),
            "they come in as programs installed at this place, told by Windows' list");
        await Until(() => added.All(a => a.HasIcon) || added.Any(a => !a.HasIcon), 10);
        log.AppendLine($"  ({added.Count(a => a.HasIcon)} of 2 have their own icon)");
    }

    // ===== links, search, privacy =====

    private static async Task Links1510Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var script = page.All.FirstOrDefault(s => s.Name == "Lighthouse greeting") ?? page.All.First();
        var links = Svc<LinkService>();
        var items = await links.ItemsAsync(fresh: true);
        var item = items.FirstOrDefault(i => i.Kind == "software" && i.Id == script.Id);
        Check(log, item != null && item.KindName == script.KindName && LinkService.PageOf("software") == "Software" && LinkService.TryParse("satchel://software/4", out var k, out _) && k == "software",
            $"Software is linkable: {item?.Title} ({item?.KindName}) — {item?.Subtitle}");
        var note = new Note
        {
            Type = NoteType.Text, Title = "Lighthouse chores",
            Content = Rich155("Run ", (script.Name, LinkService.UriOf("software", script.Id)), " every evening."), PlainText = "Run it every evening."
        };
        await Svc<DataStore>().AddAsync(note);
        links.Reset();
        var back = await links.BacklinksAsync("software", script.Id);
        Check(log, back.Count == 1 && back[0].Title == "Lighthouse chores", "a note links to the script: Linked from");
        // (the script was the open entry: its panel's Linked from was read before the note existed)
        page.Selected = null;
        await Task.Delay(200);
        links.Open(item!);
        await Until(() => page.Selected?.Id == script.Id, 40);
        Backlinks? strip = null;
        await Until(() => (strip = FindVisuals<Backlinks>(window).FirstOrDefault(b => b.IsVisible && b.Kind == "software")) is { Items.Count: 1 }, 50);
        Check(log, page.Selected?.Id == script.Id && strip is { Items.Count: 1 }, "opening the link shows the script, with Linked from in its panel");

        var hits = SearchService.Filter(await Svc<SearchService>().BuildIndexAsync(), "lighthouse greeting");
        Check(log, hits.Any(h => h.Page == "Software" && h.Parameter is int id && id == script.Id), "search (Ctrl+K) finds it");

        // private: hidden while private items are hidden
        script.IsPrivate = true;
        await Svc<DataStore>().UpdateAsync(script);
        var store = Svc<DataStore>();
        int shown = store.Run(db => db.SoftwareItems.Count());
        int all = store.Run(db => db.SoftwareItems.IgnoreQueryFilters().Count());
        Check(log, !Svc<PrivacyService>().ShowPrivate && shown == all - 1, $"marked private: left out while private items are hidden ({shown} of {all})");
        script.IsPrivate = false;
        await store.UpdateAsync(script);
    }

    // ===== the page =====

    private static async Task Page1510Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        page.SelectFilterCommand.Execute(page.AllFilter);
        page.Selected = null;
        await Task.Delay(500);
        Check(log, page.Groups.Count >= 2 && page.Groups.Any(g => g.Title == "Utilities") && page.Groups.Any(g => g.Title == "Maintenance"),
            $"the list in categories: {string.Join(", ", page.Groups.Select(g => g.Title + " " + g.Items.Count))}");
        Capture(window, Path.Combine(dir, "software.png"));
        page.SelectFilterCommand.Execute(page.ScriptsFilter);
        Check(log, page.Groups.SelectMany(g => g.Items).All(i => i.Kind == SoftwareKind.Script) && page.ListTitle == "Scripts", "Scripts shows the scripts");
        page.SelectFilterCommand.Execute(page.AllFilter);
        // the side panel folds like the others (1.5.9)
        var shell = vm.Shell!;
        await Until(() => shell.HasSidePane, 30);
        shell.ToggleSidePaneCommand.Execute(null);
        var pane = FindVisuals<SidePane>(window).FirstOrDefault(p => p.Key == "Software" && p.IsVisible);
        await Until(() => pane?.IsFolded == true, 30);
        Check(log, pane is { IsFolded: true } && Svc<SettingsService>().Current.FoldedSidePanes.Contains("Software", StringComparison.Ordinal), "its side panel folds (Ctrl+Q)");
        shell.ToggleSidePaneCommand.Execute(null);
        await Until(() => pane?.IsFolded == false, 30);
        // Ctrl+N: a new one of the kind shown
        page.SelectFilterCommand.Execute(page.LibrariesFilter);
        int count = page.All.Count;
        page.OnNewShortcut();
        await Until(() => page.All.Count == count + 1, 30);
        Check(log, page.Selected is { Kind: SoftwareKind.Library } && page.Selected.Flavor == "pip", "Ctrl+N on Libraries makes a library");
        if (page.Selected is { } fresh) await page.DeleteCommand.ExecuteAsync(fresh);
        page.SelectFilterCommand.Execute(page.AllFilter);
        Check(log, page.All.Count == count, "…and Delete takes it away (with Undo)");

        // the same fix in Snippets: the open snippet's Folder box keeps its folder when the list of folders is refreshed
        var store = Svc<DataStore>();
        await store.AddAsync(new Snippet { Title = "Harbour ping", Body = "ping harbour.example", Folder = "Harbour tools", Kind = SnippetKind.Command });
        await store.AddAsync(new Snippet { Title = "Dock list", Body = "dir", Folder = "Dock", Kind = SnippetKind.Command });
        var snippets = await PageAsync<SnippetsViewModel>(vm, "Snippets", null, 900);
        await Until(() => snippets.Visible.Any(x => x.Title == "Harbour ping"), 40);
        var snip = snippets.Visible.First(x => x.Title == "Harbour ping");
        snippets.SelectCommand.Execute(snip);
        await Task.Delay(400);
        snip.Tags = "network"; // refreshes the side panel and the folder names
        await Task.Delay(400);
        var folderBox = FindVisuals<ComboBox>(window).FirstOrDefault(c => c.IsVisible && c.IsEditable
            && System.Windows.Data.BindingOperations.GetBindingExpression(c, ComboBox.TextProperty)?.ParentBinding.Path.Path == "Selected.Folder");
        Check(log, folderBox?.Text == "Harbour tools" && snip.Folder == "Harbour tools", $"Snippets: after the folder list was refreshed, the Folder box still says “{folderBox?.Text}”");
    }
}
#endif
