#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.5.14 checks (<c>--debug-v1514-test &lt;dir&gt;</c>, <c>--debug-v1514-only part,part</c>): Software's notes on
/// rows and tiles when the mouse rests on them, update commands (the usual ones, your own, Update), a script's requirements
/// (a requirements.txt linked — the library you have, new ones made —, Install what's missing, Update them, Check them) and
/// places that are drives (picked from the drives plugged in, found by serial number or name whatever the letter, a letter of
/// your own on a computer, a script for the drive run from it on any computer, "isn't plugged in", the Scripts widget).
/// The drives are stand-ins (<see cref="SoftwareDrives.TestDrives"/>) on the drive the test folder is on. Made-up names only.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V1514TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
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
        SoftwareService.WindowCatcher = (command, folder, admin) => windows.Add(command);
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Setting up", () => Setup1514Async(vm, dir, log)),
                         ("Rules", () => { Logic1514(log); return Task.CompletedTask; }),
                         ("Notes", () => Notes1514Async(window, vm, dir, log)),
                         ("Updating", () => Updating1514Async(window, vm, dir, windows, log)),
                         ("Requirements", () => Requirements1514Async(window, vm, dir, windows, log)),
                         ("Drives", () => Drives1514Async(window, vm, dir, log)),
                         ("The Scripts widget", () => Widget1514Async(window, vm, dir, log)),
                     })
            {
                if (name != "Setting up" && Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v1514-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                File.WriteAllText(Path.Combine(dir, "v1514.txt"), log.ToString());
            }
        }
        finally
        {
            UiCommands.LinkCatcher = null;
            SoftwareService.WindowCatcher = null;
            SoftwareDrives.TestDrives = null;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1514.txt"), log.ToString());
    }

    /// <summary>The stand-in flash drive: on the drive the test folder is on, named DRIFTER.</summary>
    private static DriveSeen Drifter1514(string dir, string label = "DRIFTER", string serial = "D1F7-0001") =>
        new(Path.GetPathRoot(Path.GetFullPath(dir))!.TrimEnd('\\'), label, serial, DriveType.Removable, 32L << 30);

    /// <summary>A drive letter that isn't there on this computer (where the drive was when the path was saved).</summary>
    private static string GoneLetter1514()
    {
        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        for (char c = 'Z'; c >= 'G'; c--)
            if (!used.Contains(c)) return c + ":";
        return "Z:";
    }

    // ===== the entries everything below uses =====

    private static async Task Setup1514Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var home = page.Places.First(p => p.Name == "Home");
        if (page.ThisPlace != home) await page.SetThisPlaceCommand.ExecuteAsync(home);
        // a third place, for the flash drive
        _ = page.AddPlaceCommand.ExecuteAsync(null);
        if (await Dialog1411<CategoryDialogViewModel>() is { } named)
        {
            named.Name = "Dynamic flash";
            named.SaveCommand.Execute(null);
        }
        await Until(() => page.Places.Any(p => p.Name == "Dynamic flash"), 30);

        var folder = Path.Combine(dir, "drift");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "drift.cmd"), "@echo off\r\necho Drift backup ran\r\n");
        File.WriteAllText(Path.Combine(folder, "requirements.txt"), "# made-up packages\r\nRequests>=2.31\r\ntide_pool==1.0 ; python_version > '3.8'\r\n\r\n-r more.txt\r\nhttps://example.invalid/x.zip\r\nnew-gull[extra]~=0.4  # comment\r\n");

        await Entry1511(page, SoftwareKind.Library, "requests", s => { s.Flavor = "pip"; s.DetectBy = SoftwareDetect.Hand; s.SetAt(home.Id, a => a.Installed = true); });
        await Entry1511(page, SoftwareKind.Library, "Tide-Pool", s => { s.Flavor = "pip"; s.DetectBy = SoftwareDetect.Hand; s.SetAt(home.Id, a => a.Installed = false); });
        await Entry1511(page, SoftwareKind.Program, "Lantern Studio", s => { s.DetectBy = SoftwareDetect.Hand; s.WingetId = "Lantern.Studio"; s.Notes = "Licence is in the Vault.\nUse the portable build at work."; });
        await Entry1511(page, SoftwareKind.Program, "Quiet Tool", s => s.DetectBy = SoftwareDetect.Hand);
        await Entry1511(page, SoftwareKind.Script, "Report maker", s =>
        {
            s.Path = Path.Combine(folder, "report.py");
            s.Flavor = "python";
            s.Notes = "Makes the monthly report.";
        });
        page.Selected = null;
        await Task.Delay(300);
        Check(log, page.All.Count == 5 && page.Places.Count == 3, $"five made-up entries and three places ({page.All.Count}, {page.Places.Count})");
    }

    // ===== the rules =====

    private static void Logic1514(StringBuilder log)
    {
        var req = SoftwareService.ReadRequirements("# x\nRequests>=2.31\ntide_pool==1.0 ; python_version>'3.8'\n\n-r more.txt\n--index-url https://x\nhttps://x/y.zip\nnew-gull[extra]~=0.4  # c\nrequests\n");
        Check(log, string.Join(",", req) == "Requests,tide_pool,new-gull", $"a requirements file: the packages only, each once ({string.Join(",", req)})");
        var odd = SoftwareService.ReadRequirements("tide-pool @ https://example.invalid/t.whl\ngit+https://example.invalid/r.git#egg=reef_kit&subdirectory=x\n./local/pkg\n"
                                                   + "C:\\wheels\\x-1.0-py3-none-any.whl\nshell-1.0.tar.gz\nwave\t# a tab, then a comment\nkelp==1 #c\n");
        Check(log, string.Join(",", odd) == "tide-pool,reef_kit,wave,kelp", $"a package from a link, a link with its name, files left out, comments after a tab ({string.Join(",", odd)})");
        Check(log, SoftwareService.SamePackage("Tide-Pool", "tide_pool") && SoftwareService.SamePackage("ruamel.yaml", "ruamel_yaml") && !SoftwareService.SamePackage("tide", "tidepool"),
            "pip's names: case, - _ and . don't matter");

        var pip = new SoftwareItem { Kind = SoftwareKind.Library, Name = "requests", Flavor = "pip" };
        var npm = new SoftwareItem { Kind = SoftwareKind.Library, Name = "left-pad", Flavor = "npm" };
        var prog = new SoftwareItem { Kind = SoftwareKind.Program, Name = "Lantern", WingetId = "Lantern.Studio" };
        var nuget = new SoftwareItem { Kind = SoftwareKind.Library, Name = "Thing", Flavor = "nuget" };
        var script = new SoftwareItem { Kind = SoftwareKind.Script, Name = "x", Flavor = "python" };
        Check(log, SoftwareService.UpdateCommandOf(pip) == "pip install --upgrade requests" && SoftwareService.UpdateCommandOf(npm) == "npm update -g left-pad"
                   && SoftwareService.UpdateCommandOf(prog) == "winget upgrade --id Lantern.Studio -e" && SoftwareService.UpdateCommandOf(nuget) == "" && SoftwareService.UpdateCommandOf(script) == "",
            "the usual update commands: pip, npm, winget; none for NuGet or a script");
        pip.DetectName = "Requests2";
        Check(log, SoftwareService.UpdateCommandOf(pip) == "pip install --upgrade Requests2", "by its package name when it has one");
        pip.UpdateCommand = "  py -m pip install -U requests  ";
        Check(log, SoftwareService.UpdateCommandOf(pip) == "py -m pip install -U requests", "your own update command wins");

        Check(log, SoftwareDrives.Letter("f") == "F:" && SoftwareDrives.Letter("g:\\") == "G:" && SoftwareDrives.Letter("FF") == "" && SoftwareDrives.Letter("") == "",
            "a drive letter, however it's written");
        Check(log, SoftwareDrives.OnDrive(@"E:\Scripts\x.py", "G:") == @"G:\Scripts\x.py" && SoftwareDrives.OnDrive(@"\\server\share\x.py", "G:") == @"\\server\share\x.py"
                   && SoftwareDrives.OnDrive("x.py", "G:") == "x.py", "a path moved onto another letter (network and relative paths stay)");

        var flash = new SoftwarePlace { Id = 7, Name = "Flash", IsDrive = true, DriveLabel = "DRIFTER", DriveSerial = "AAAA-0001" };
        var drives = new List<DriveSeen>
        {
            new("F:", "DRIFTER", "BBBB-0002", DriveType.Removable, 1),
            new("G:", "OTHER", "AAAA-0001", DriveType.Removable, 1),
            new("H:", "DRIFTER", "CCCC-0003", DriveType.Removable, 1),
        };
        Check(log, SoftwareDrives.FindIn(flash, drives, "PC1") == "G:", "found by its serial number first (renamed, it's still found)");
        flash.DriveSerial = "";
        Check(log, SoftwareDrives.FindIn(flash, drives, "PC1") == "F:", "no serial number: by its name");
        flash.SetLetterOn("PC1", "H:");
        flash.SetLetterOn("PC2", "Q:");
        Check(log, flash.DriveLetters == "PC1=H:;PC2=Q:" && SoftwareDrives.FindIn(flash, drives, "pc1") == "H:" && SoftwareDrives.FindIn(flash, drives, "PC2") == null
                   && SoftwareDrives.FindIn(flash, drives, "PC3") == "F:",
            "a letter set on a computer wins there (nothing at it: not plugged in); other computers find it by itself");
        flash.SetLetterOn("PC1", "");
        Check(log, flash.DriveLetters == "PC2=Q:" && flash.LetterOn("PC1") == "", "the letter cleared: found by itself again");
        Check(log, SoftwareDrives.FindIn(new SoftwarePlace { Name = "Home" }, drives, "PC1") == null && new SoftwarePlace { IsDrive = true }.SideText == ""
                   && new SoftwarePlace { Computers = "A,B" }.SideText == "2 PC", "a place of computers has no drive; the side note says how many computers");
    }

    // ===== notes when the mouse rests on an entry =====

    private static async Task Notes1514Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        page.SelectFilterCommand.Execute(page.AllFilter);
        page.SetPlaceView(null);
        var lantern = Item1510(page, "Lantern Studio");
        var quiet = Item1510(page, "Quiet Tool");
        Check(log, lantern.HasNotes && lantern.NotesTip == "Licence is in the Vault.\nUse the portable build at work." && quiet.NotesTip == null,
            "an entry's notes are its tooltip; one without notes has none");
        lantern.Purpose = "Draws the lighthouse maps";
        Check(log, lantern.TileTip == "Draws the lighthouse maps\n\nLicence is in the Vault.\nUse the portable build at work." && quiet.TileTip == quiet.Line,
            "a tile's tooltip: what it's for, then its notes (no notes: what it's for)");
        quiet.Notes = new string('n', 900);
        Check(log, quiet.NotesTip is { Length: 701 } tip && tip.EndsWith('…'), "long notes are cut short in the tooltip");
        quiet.Notes = "";
        Check(log, quiet.NotesTip == null, "notes taken away: no tooltip again");

        // the rows and tiles on the page carry them
        page.SetLayoutCommand.Execute("list");
        await Task.Delay(500);
        var rows = FindVisuals<Button>(window).Where(b => b.IsVisible && b.Name == "row").ToList();
        var lanternRow = rows.FirstOrDefault(b => b.DataContext == lantern);
        var quietRow = rows.FirstOrDefault(b => b.DataContext == quiet);
        Check(log, lanternRow != null && ToolTipService.GetToolTip(lanternRow) as string == lantern.NotesTip && quietRow != null && ToolTipService.GetToolTip(quietRow) == null,
            "the rows: Lantern Studio's notes when the mouse rests on it, Quiet Tool none");
        page.SetLayoutCommand.Execute("icons");
        await Task.Delay(500);
        var tile = FindVisuals<Button>(window).FirstOrDefault(b => b.IsVisible && b.Name == "tile" && b.DataContext == lantern);
        Check(log, tile != null && ToolTipService.GetToolTip(tile) as string == lantern.TileTip, "the tiles: what it's for and its notes");
        if (lanternRow == null && tile != null)
            log.AppendLine("  (the rows weren't on screen)");
        page.SetLayoutCommand.Execute("list");
        await Task.Delay(300);
        await page.FlushAsync();
        var saved = Svc<DataStore>().Run(db => db.SoftwareItems.First(x => x.Id == lantern.Id));
        Check(log, saved.Notes == lantern.Notes, "the notes are saved as they were");
    }

    // ===== updating =====

    private static async Task Updating1514Async(MainWindow window, MainWindowViewModel vm, string dir, List<string> windows, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var requests = Item1510(page, "requests");
        page.Selected = requests;
        await Task.Delay(300);
        Check(log, page.CanUpdate && page.UpdateText == "pip install --upgrade requests" && page.UpdatePlaceholder == "pip install --upgrade requests",
            "a pip library: Update, with the usual command (shown in the empty box too)");
        windows.Clear();
        _ = page.UpdateItemCommand.ExecuteAsync(null);
        var sure = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, sure != null && sure.Message.Contains("pip install --upgrade requests", StringComparison.Ordinal), $"it asks first, naming the command: {sure?.Title}");
        sure?.ConfirmCommand.Execute(null);
        await Until(() => windows.Count > 0, 40);
        Check(log, windows.FirstOrDefault() == "pip install --upgrade requests", $"a window runs it: {windows.FirstOrDefault()}");
        // the update's own check afterwards (it refreshes the panel) over before the next part
        var toasts = Svc<ToastService>();
        await Until(() => toasts.Toasts.Any(t => t.Message.StartsWith("The update ran", StringComparison.Ordinal)), 60);
        Check(log, toasts.Toasts.Any(t => t.Message == "The update ran — requests is installed"), "when its window closes: the update ran, and it's installed");
        await Task.Delay(300);

        requests.UpdateCommand = "py -m pip install -U requests";
        Check(log, page.UpdateText == "py -m pip install -U requests" && page.CanUpdate, $"your own update command is the one used, at once ({page.UpdateText})");
        await page.FlushAsync();
        Check(log, Svc<DataStore>().Run(db => db.SoftwareItems.First(x => x.Id == requests.Id)).UpdateCommand == "py -m pip install -U requests",
            "your own update command is saved");
        requests.UpdateCommand = "";
        page.Selected = Item1510(page, "Quiet Tool");
        await Task.Delay(200);
        Check(log, !page.CanUpdate, "a program without a winget id: no Update");
        page.Selected = Item1510(page, "Lantern Studio");
        await Task.Delay(200);
        Check(log, page.CanUpdate && page.UpdateText == "winget upgrade --id Lantern.Studio -e", "with its winget id: winget upgrade");
        FindVisuals<TextBlock>(window).FirstOrDefault(t => t.IsVisible && t.Text == "Update command")?.BringIntoView();
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "update.png"));
        page.Selected = Item1510(page, "Report maker");
        await Task.Delay(200);
        Check(log, !page.CanUpdate && page.NeedsLabel == "Needs (its requirements)", "a script has no Update; its Needs is its requirements list");
        await page.FlushAsync();
        Check(log, Svc<DataStore>().Run(db => db.SoftwareItems.First(x => x.Id == requests.Id)).UpdateCommand == "", "the update command is saved (cleared again)");
    }

    // ===== a script's requirements =====

    private static async Task Requirements1514Async(MainWindow window, MainWindowViewModel vm, string dir, List<string> windows, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var home = page.Places.First(p => p.Name == "Home");
        var report = Item1510(page, "Report maker");
        page.Selected = report;
        await Task.Delay(300);
        int before = page.All.Count;
        var names = SoftwareService.ReadRequirements(File.ReadAllText(Path.Combine(dir, "drift", "requirements.txt")));
        await page.LinkRequirementsAsync(report, names, "requirements.txt");
        await Until(() => !page.IsChecking, 300);
        var gull = page.All.FirstOrDefault(x => x.Name == "new-gull");
        Check(log, page.All.Count == before + 1 && gull is { Kind: SoftwareKind.Library, Flavor: "pip", DetectBy: SoftwareDetect.Command },
            $"requirements.txt: Requests and tide_pool are the libraries you have; new-gull is made as a pip library ({page.All.Count - before} new)");
        var uses = report.Uses.Select(id => page.All.First(x => x.Id == id).Name).ToList();
        Check(log, string.Join(",", uses) == "requests,Tide-Pool,new-gull" && page.SelectedUses.Count == 3, $"all three are what it needs: {string.Join(", ", uses)}");
        await page.LinkRequirementsAsync(report, names, "requirements.txt");
        await Until(() => !page.IsChecking, 300);
        Check(log, report.Uses.Count == 3 && page.All.Count == before + 1, "linked again: nothing twice, nothing new");

        // what's missing here gets Install; the lot can be installed, updated, checked
        page.SetState(gull!, home, true);
        page.SetState(Item1510(page, "Tide-Pool"), home, true);
        await Task.Delay(300);
        Check(log, !page.HasNeedsMissing && page.SelectedUses.Count == 3, "all installed here: no Install what's missing");
        page.SetState(gull!, home, false);
        page.SetState(Item1510(page, "Tide-Pool"), home, false);
        await Task.Delay(300);
        Check(log, ReferenceEquals(page.Selected, report) && page.HasNeedsMissing && page.InstallNeedsText == "Install what's missing (2)",
            $"ticked as not installed while the script is open: its buttons count them at once ({page.InstallNeedsText})");
        Check(log, gull!.NeedsInstall && Item1510(page, "Tide-Pool").NeedsInstall && !Item1510(page, "requests").NeedsInstall,
            "not installed here, with an install command: Install beside it (requests is installed: none)");
        Check(log, page.HasNeedsMissing && page.InstallNeedsText == "Install what's missing (2)" && page.HasNeedsUpdatable && page.NeedsUpdatable.Count == 1,
            $"“{page.InstallNeedsText}”; Update them for the one that's installed");
        await Task.Delay(300);
        // the Needs section in view (its bottom edge: the buttons under it)
        if (FindVisuals<TextBlock>(window).FirstOrDefault(t => t.IsVisible && t.Text == "Needs (its requirements)") is { } needs)
            needs.BringIntoView(new Rect(0, 0, 10, 260));
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "requirements.png"));
        windows.Clear();
        _ = page.InstallNeedsCommand.ExecuteAsync(null);
        var sure = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, sure != null && sure.Message.Contains("pip install Tide-Pool", StringComparison.Ordinal) && sure.Message.Contains("pip install new-gull", StringComparison.Ordinal),
            "Install what's missing asks first, listing both");
        sure?.ConfirmCommand.Execute(null);
        await Until(() => windows.Count > 0, 40);
        Check(log, windows.FirstOrDefault() == "pip install Tide-Pool & pip install new-gull", $"one window, one after the other: {windows.FirstOrDefault()}");
        await Until(() => !page.IsChecking, 300);
        windows.Clear();
        _ = page.UpdateNeedsCommand.ExecuteAsync(null);
        var sure2 = await Dialog1411<ConfirmDialogViewModel>();
        sure2?.ConfirmCommand.Execute(null);
        await Until(() => windows.Count > 0, 40);
        Check(log, windows.FirstOrDefault() is { } updated && updated.Contains("pip install --upgrade requests", StringComparison.Ordinal),
            $"Update them: {windows.FirstOrDefault()}");
        await page.FlushAsync();
        var saved = Svc<DataStore>().Run(db => db.SoftwareItems.First(x => x.Id == report.Id));
        Check(log, saved.Uses.Count == 3, "what it needs is saved");
    }

    // ===== places that are drives =====

    private static async Task Drives1514Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var runner = Svc<ScriptRunner>();
        var toasts = Svc<ToastService>();
        var home = page.Places.First(p => p.Name == "Home");
        var flash = page.Places.First(p => p.Name == "Dynamic flash");
        var drifter = Drifter1514(dir);
        SoftwareDrives.TestDrives = [drifter];

        // a place of computers becomes the drive
        _ = page.MakeDriveCommand.ExecuteAsync(flash);
        var pick = await Dialog1411<PickDialogViewModel>();
        Check(log, pick != null && pick.Options.Count == 1 && pick.Options[0].Title == $"{drifter.Root}  DRIFTER" && pick.Options[0].Subtitle.Contains("USB / removable", StringComparison.Ordinal),
            $"“A USB / removable drive…”: the drives plugged in ({pick?.Options.FirstOrDefault()?.Title} · {pick?.Options.FirstOrDefault()?.Subtitle})");
        pick?.PickCommand.Execute(pick.Options[0]);
        await Until(() => flash.IsDrive && flash.DriveText.Length > 0, 40);
        var savedPlace = Svc<DataStore>().Run(db => db.SoftwarePlaces.First(p => p.Id == flash.Id));
        Check(log, flash.IsDrive && savedPlace is { IsDrive: true, DriveLabel: "DRIFTER", DriveSerial: "D1F7-0001", Computers: "" } && flash.DriveText == drifter.Root && flash.SideText == drifter.Root,
            $"it's the drive (saved: its name and serial number); the side panel says where it is here: {flash.SideText}");
        Check(log, page.ComputerPlaces.Count == 2 && !page.ComputerPlaces.Contains(flash), "a computer can't be at it: it's not offered as this computer's place");
        await page.SetThisPlace(flash);
        Check(log, page.ThisPlace == home, "“This computer is here” on a drive: no (this computer stays at Home)");

        // a script on the drive, saved with the letter it had on another computer
        var gone = GoneLetter1514();
        var rest = Path.GetFullPath(Path.Combine(dir, "drift", "drift.cmd"))[2..];
        await Entry1511(page, SoftwareKind.Script, "Drift backup", s =>
        {
            s.Path = gone + rest;
            s.Flavor = "batch";
            s.RunInWindow = false;
            s.AskBeforeRun = false;
            s.SetOnlyAt([flash.Id]);
        });
        var drift = page.Selected!;
        page.Selected = null;
        await Until(() => drift.HereState == SoftwareState.Installed, 40);
        Check(log, drift.HerePath == drifter.Root + rest && drift.HereState == SoftwareState.Installed && drift.HereText == $"Ready on Dynamic flash ({drifter.Root})" && !drift.IsPathMissing,
            $"saved as {gone}…, found on the drive at {drifter.Root} here: “{drift.HereText}”");
        Check(log, SoftwareService.FileAt(drift, flash, page.Places) == drifter.Root + rest && SoftwareService.FileAt(drift, home, page.Places) == drifter.Root + rest,
            "its file at the drive — and from Home too, because the drive is plugged in");

        // run from it, on this computer
        await page.Run(drift);
        await Until(() => runner.LastOf(drift.Id) != null, 80);
        var run = runner.LastOf(drift.Id);
        Check(log, run is { ExitCode: 0 } && run.Output.Contains("Drift backup ran", StringComparison.Ordinal) && drift.At(flash.Id)?.RanAt != null,
            $"it runs from the drive (kept as run there): {run?.Status}");

        // renamed drive: still found by its serial number
        SoftwareDrives.TestDrives = [Drifter1514(dir, label: "RENAMED")];
        await page.OnNavigatedToAsync(null);
        await Until(() => drift.HereState == SoftwareState.Installed, 40);
        Check(log, drift.HereState == SoftwareState.Installed && flash.DriveText == drifter.Root, "renamed in Windows: still found, by its serial number");

        // unplugged
        SoftwareDrives.TestDrives = [];
        await page.OnNavigatedToAsync(null);
        await Until(() => flash.DriveText == "Not plugged in", 40);
        Check(log, flash.DriveText == "Not plugged in" && drift.HereText == "Dynamic flash isn't plugged in" && drift.HereState == SoftwareState.NotHere && !drift.IsPathMissing,
            $"unplugged: “{flash.DriveText}”; its script says so — not missing here ({drift.HereText})");
        foreach (var t in toasts.Toasts.ToList()) t.Dismiss();
        await page.Run(drift);
        await Until(() => toasts.Toasts.Any(t => t.Message.Contains("isn't plugged into this computer", StringComparison.Ordinal)), 30);
        Check(log, toasts.Toasts.Any(t => t.Message.StartsWith("Dynamic flash isn't plugged into this computer", StringComparison.Ordinal)) && runner.LastOf(drift.Id) == run,
            "Run while it's out: it says so (nothing runs)");

        // another drive with another serial and name: the letter of your own on this computer
        var other = new DriveSeen(drifter.Root, "SPARE", "0000-0009", DriveType.Removable, 16L << 30);
        SoftwareDrives.TestDrives = [other];
        _ = page.SetDriveLetterCommand.ExecuteAsync(flash);
        var letters = await Dialog1411<PickDialogViewModel>();
        Check(log, letters != null && letters.Options.Count == 2 && letters.Options[0].Value as string == "auto" && letters.Options[0].Subtitle.Contains("not plugged in now", StringComparison.Ordinal)
                   && letters.Options[1].Title == $"Always {other.Root} on this computer",
            $"“Its drive letter on this computer…”: find it by itself, or each drive's letter ({letters?.Options.FirstOrDefault()?.Subtitle})");
        letters?.PickCommand.Execute(letters.Options[1]);
        await Until(() => flash.LetterOn(SoftwareService.ThisComputer) == other.Root, 40);
        await Until(() => drift.HereState == SoftwareState.Installed, 40);
        Check(log, flash.LetterOn(SoftwareService.ThisComputer) == other.Root && flash.DriveText == $"{other.Root} (set here)" && drift.HereState == SoftwareState.Installed,
            $"set here: the drive is at {other.Root} on this computer — its script is ready again ({flash.DriveText})");
        _ = page.SetDriveLetterCommand.ExecuteAsync(flash);
        var again = await Dialog1411<PickDialogViewModel>();
        again?.PickCommand.Execute(again.Options[0]);
        await Until(() => flash.LetterOn(SoftwareService.ThisComputer) == "", 40);
        Check(log, flash.DriveLetters == "" && flash.DriveText == "Not plugged in", "found by itself again (the spare drive isn't it)");

        SoftwareDrives.TestDrives = [drifter];
        await page.OnNavigatedToAsync(null);
        await Until(() => drift.HereState == SoftwareState.Installed, 40);
        var lantern = Item1510(page, "Lantern Studio");
        lantern.MustHave = true;
        page.SelectFilterCommand.Execute(page.MustHaveFilter);
        await Task.Delay(300);
        Check(log, page.ShowPlaceStates && string.Join(",", lantern.PlaceStates.Select(x => x.Place)) == "Home,Work",
            $"Must have: a tick for Home and Work, none for the drive ({string.Join(",", lantern.PlaceStates.Select(x => x.Place))})");
        lantern.MustHave = false;
        page.SelectFilterCommand.Execute(page.AllFilter);
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "drives.png"));
    }

    // ===== the dashboard's Scripts widget =====

    private static async Task Widget1514Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Software1510Async(vm);
        var settings = Svc<SettingsService>();
        var home = page.Places.First(p => p.Name == "Home");
        var flash = page.Places.First(p => p.Name == "Dynamic flash");
        var drift = Item1510(page, "Drift backup");
        drift.Notes = "Copies the drift folder.";
        await page.FlushAsync();
        SoftwareDrives.TestDrives = [Drifter1514(dir)];
        settings.Current.DashboardScripts = "," + drift.Id + ",";
        settings.Current.DashboardScriptsPlace = SoftwareService.ThisComputer + "=all";
        settings.Current.DashboardScriptsLayout = "tiles";
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 1200);
        await dash.RefreshAsync();
        if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == "scripts") is { } hidden) dash.ShowWidgetCommand.Execute(hidden);
        var widget = dash.Widgets.OfType<ScriptsWidget>().First();
        await dash.RefreshWidgetAsync(widget);
        await Until(() => widget.Items.Count > 0, 40);
        var tile = widget.Items.FirstOrDefault();
        Check(log, tile != null && tile.Place?.Id == flash.Id && tile.FileHere && !tile.IsAway, $"All: the drive's script runs from the drive, plugged in here ({tile?.Status})");
        Check(log, tile != null && tile.Tip.EndsWith("\n\nCopies the drift folder.", StringComparison.Ordinal), "its tooltip ends with its notes");
        SoftwareDrives.TestDrives = [];
        await dash.RefreshWidgetAsync(widget);
        await Until(() => widget.Items.FirstOrDefault()?.FileHere == false, 40);
        tile = widget.Items.FirstOrDefault();
        Check(log, tile != null && tile.Place?.Id == flash.Id && tile.Status == "Dynamic flash isn't plugged in", $"All, the drive out: “{tile?.Status}”");
        SoftwareDrives.TestDrives = [Drifter1514(dir)];

        await widget.SetPlaceCommand.ExecuteAsync(widget.PlaceChips.First(c => c.Place?.Id == flash.Id));
        await Until(() => widget.ShownPlace?.Id == flash.Id && widget.Items.Count > 0, 40);
        tile = widget.Items.FirstOrDefault();
        Check(log, tile != null && tile.Place?.Id == flash.Id && tile.FileHere && !tile.IsAway, $"Dynamic flash picked: the same ({tile?.Status})");
        var root = Drifter1514(dir).Root;
        Check(log, widget.Caption == $"Dynamic flash is {root} on this computer", $"the caption says where the drive is: “{widget.Caption}”");

        SoftwareDrives.TestDrives = [];
        await dash.RefreshWidgetAsync(widget);
        await Until(() => widget.Items.FirstOrDefault()?.FileHere == false, 40);
        tile = widget.Items.FirstOrDefault();
        Check(log, tile != null && !tile.FileHere && tile.Status == "Dynamic flash isn't plugged in" && widget.Caption == "Dynamic flash isn't plugged in",
            $"unplugged: “{tile?.Status}” · “{widget.Caption}”");
        SoftwareDrives.TestDrives = [Drifter1514(dir)];
        await widget.SetPlaceCommand.ExecuteAsync(widget.PlaceChips.First(c => c.Place?.Id == home.Id));
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "widget.png"));
    }

    // ===== on data made by 1.5.13 =====

    /// <summary>
    /// 1.5.14 opening data made by 1.5.13 (<c>--debug-v1514-upgrade &lt;dir&gt;</c>): the new columns are added and nothing else
    /// changes, every entry and place is there as it was, no place is a drive yet, and the new things save.
    /// </summary>
    private static async Task V1514UpgradeAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.AutoLockMinutes = 0;
        settings.Current.LockOnSessionLock = false;
        UiCommands.LinkCatcher = _ => { };
        SoftwareService.WindowCatcher = (_, _, _) => { };
        try
        {
            var applied = DatabaseInitializer.AppliedChanges;
            string[] columns = ["\"UpdateCommand\"", "\"IsDrive\"", "\"DriveLabel\"", "\"DriveSerial\"", "\"DriveLetters\""];
            Check(log, columns.All(c => applied.Any(a => a.Contains(c, StringComparison.Ordinal)))
                       && applied.All(a => a.StartsWith("ALTER TABLE", StringComparison.OrdinalIgnoreCase) && a.Contains("ADD COLUMN", StringComparison.OrdinalIgnoreCase)),
                $"the database gets the new columns, and only those ({applied.Count}: {string.Join(" | ", applied)})");
            var store = Svc<DataStore>();
            var before = store.Run(db => db.SoftwareItems.ToList().Select(x => (x.Id, x.Name, x.Path, x.OnlyAt, x.UsesJson)).OrderBy(x => x.Id).ToList());
            var places = store.Run(db => db.SoftwarePlaces.ToList());
            Check(log, before.Count > 0 && places.Count >= 2 && places.All(p => !p.IsDrive && p.DriveLabel == "" && p.DriveSerial == "" && p.DriveLetters == ""),
                $"{before.Count} entries and {places.Count} places made by 1.5.13; none is a drive");
            var page = await Software1510Async(vm);
            Check(log, page.All.Count == before.Count && page.All.All(x => x.UpdateCommand == "") && page.ThisPlace != null && page.ComputerPlaces.Count == page.Places.Count,
                $"the page has them all, no update commands of your own yet, this computer still at {page.ThisPlace?.Name}");
            var noted = page.All.FirstOrDefault(x => x.HasNotes);
            Check(log, noted == null || noted.NotesTip == noted.Notes.Trim() || noted.NotesTip!.EndsWith('…'), $"notes show when the mouse rests on an entry ({noted?.DisplayName ?? "none has notes"})");
            var ready = page.All.Where(x => x.IsScript && x.HereState == SoftwareState.Installed).Select(x => x.DisplayName).ToList();
            Check(log, ready.Count > 0, $"scripts are found as before: {string.Join(", ", ready)}");

            // the new things save
            var library = page.All.FirstOrDefault(x => x.IsLibrary) ?? page.All.First();
            library.UpdateCommand = "py -m pip install -U made-up";
            var last = page.Places.Last();
            SoftwareDrives.TestDrives = [Drifter1514(dir)];
            _ = page.MakeDriveCommand.ExecuteAsync(last);
            if (await Dialog1411<PickDialogViewModel>() is { } pick) pick.PickCommand.Execute(pick.Options[0]);
            await Until(() => last.IsDrive, 40);
            await page.FlushAsync();
            await Task.Delay(300);
            var savedItem = store.Run(db => db.SoftwareItems.First(x => x.Id == library.Id));
            var savedPlace = store.Run(db => db.SoftwarePlaces.First(p => p.Id == last.Id));
            Check(log, savedItem.UpdateCommand == "py -m pip install -U made-up" && savedPlace is { IsDrive: true, DriveLabel: "DRIFTER", DriveSerial: "D1F7-0001" },
                $"an update command and a drive place are saved ({savedPlace.Name} is the drive now)");
            var after = store.Run(db => db.SoftwareItems.ToList().Select(x => (x.Id, x.Name, x.Path, x.OnlyAt, x.UsesJson)).OrderBy(x => x.Id).ToList());
            Check(log, before.SequenceEqual(after), "every entry keeps its name, file, places and what it needs");
            var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 1200);
            await dash.RefreshAsync();
            if (dash.Widgets.OfType<ScriptsWidget>().FirstOrDefault() is { } widget)
            {
                await dash.RefreshWidgetAsync(widget);
                Check(log, widget.IsEmpty || widget.Items.Count > 0, $"the Scripts widget shows ({widget.Items.Count} scripts)");
            }
            else log.AppendLine("  (no Scripts widget on that dashboard)");
        }
        catch (Exception ex) { Check(log, false, $"the upgrade check threw: {ex}"); }
        finally
        {
            UiCommands.LinkCatcher = null;
            SoftwareService.WindowCatcher = null;
            SoftwareDrives.TestDrives = null;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1514-upgrade.txt"), log.ToString());
    }
}
#endif
