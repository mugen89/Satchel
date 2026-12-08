#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Software: installers on the drive" (<c>--debug-v200-only Installer</c>): what an installer says about
/// itself (the version in its name, an MSI's own, a program's details; Windows' check of its signature: signed, changed
/// since, not signed) and the command that runs it; keeping one (copied into Satchel's data, the same one not twice, no
/// room, stopped half-way, a folder, a missing file); using one (Install runs the newest from the drive — before winget,
/// after your own command —, Install what's missing, against the version installed here, its switches, deleted and put
/// back, its file going only when the bin lets it go, a program deleted with its installers and put back, opened by its
/// id); the look, light and dark. Nothing is ever run: windows are caught, and the made-up installers aren't programs.
/// </summary>
internal static partial class DebugAutomation
{
    private static string InstallerDir200(string dir, string sub)
    {
        var folder = Path.Combine(dir, "installers200", sub);
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>A made-up installer: "MZ" and bytes of its own — not a program Windows would run, and never run.</summary>
    private static string FakeSetup200(string folder, string name, int size, int seed)
    {
        var bytes = new byte[size];
        new Random(seed).NextBytes(bytes);
        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>Software with no installers kept and none of the test's programs; the test's own Installers folder emptied.</summary>
    private static async Task<SoftwareViewModel> InstallersPage200Async(MainWindowViewModel vm, string dir)
    {
        var store = Svc<DataStore>();
        await store.RunAsync(db =>
        {
            db.SoftwareInstallers.IgnoreQueryFilters().ExecuteDelete();
            var mine = db.SoftwareItems.IgnoreQueryFilters().AsEnumerable().Where(s => s.Name.EndsWith("(made-up)", StringComparison.Ordinal)).Select(s => s.Id).ToList();
            db.SoftwareItems.IgnoreQueryFilters().Where(s => mine.Contains(s.Id)).ExecuteDelete();
        });
        // only ever the test's own data folder
        var root = Path.GetFullPath(SoftwareInstallers.Root);
        if (root.StartsWith(Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase) && Directory.Exists(root)) Directory.Delete(root, recursive: true);
        var page = await PageAsync<SoftwareViewModel>(vm, "Software", null, 900);
        await page.LoadAsync();
        page.SelectedFilter = page.AllFilter;
        Svc<ToastService>().Toasts.Clear();
        return page;
    }

    /// <summary>A program of the test's own, made and opened.</summary>
    private static async Task<SoftwareItem> InstallerProgram200Async(SoftwareViewModel page, string name, string winget = "")
    {
        await Svc<DataStore>().AddAsync(new SoftwareItem
        {
            Kind = SoftwareKind.Program, Name = name + " (made-up)", Purpose = "Made up for the installers check", DetectBy = SoftwareDetect.WindowsList, WingetId = winget,
            SortOrder = -10
        });
        await page.LoadAsync();
        var item = page.All.First(s => s.Name == name + " (made-up)");
        page.Selected = item;
        return item;
    }

    private static string? LastToast200() => Svc<ToastService>().Toasts.LastOrDefault()?.Message;

    private static List<string> IncomingLeft200() =>
        Directory.Exists(SoftwareInstallers.Root) ? Directory.GetDirectories(SoftwareInstallers.Root, "~incoming-*").ToList() : [];

    // ===== what an installer says about itself =====

    private static Task InstallerFacts200(string dir, StringBuilder log)
    {
        // ----- the version it installs, from its name -----
        Check(log, SoftwareInstallers.VersionFromName("python-3.12.7-amd64.exe") == "3.12.7" && SoftwareInstallers.VersionFromName("Git-2.47.0-64-bit.exe") == "2.47.0"
                   && SoftwareInstallers.VersionFromName("VSCodeUserSetup-x64-1.95.3.exe") == "1.95.3" && SoftwareInstallers.VersionFromName("npp.8.7.1.Installer.x64.exe") == "8.7.1"
                   && SoftwareInstallers.VersionFromName("LibreOffice_24.8.2_Win_x86-64.msi") == "24.8.2" && SoftwareInstallers.VersionFromName("7z2408-x64.exe") == ""
                   && SoftwareInstallers.VersionFromName("ChromeSetup.exe") == "",
            "a version in the name: python-3.12.7-amd64 → 3.12.7, Git-2.47.0-64-bit → 2.47.0, npp.8.7.1.Installer → 8.7.1; none in 7z2408-x64 or ChromeSetup");
        Check(log, SoftwareInstallers.Plain("1, 2, 3, 0") == "1.2.3" && SoftwareInstallers.Plain("4.1.0.12") == "4.1.0.12" && SoftwareInstallers.Plain("0.0.0.0") == ""
                   && SoftwareInstallers.Plain("2.0.1+a1b2c3d") == "2.0.1" && SoftwareInstallers.Plain("beta") == "" && SoftwareInstallers.Plain(" 133.0 ") == "133.0",
            "a file's version made plain: 1, 2, 3, 0 → 1.2.3; 0.0.0.0 → nothing; 2.0.1+a1b2c3d → 2.0.1");
        Check(log, SoftwareInstallers.CompareVersions("1.10", "1.9") == 1 && SoftwareInstallers.CompareVersions("2.0", "2.0.0") == 0 && SoftwareInstallers.CompareVersions("3.1", "3.2.1") == -1
                   && SoftwareInstallers.CompareVersions("beta", "2.0") == null,
            "1.10 is newer than 1.9; 2.0 is 2.0.0; 3.1 is older than 3.2.1; beta can't be told");
        Check(log, SoftwareInstallers.KeptName("Firefox%20Setup%20133.0.exe") == "Firefox Setup 133.0.exe" && SoftwareInstallers.KeptName("100%done.exe") == "100_done.exe"
                   && SoftwareInstallers.KeptName("tool.exe") == "tool.exe",
            "a downloaded name's %20 as spaces; a % on its own taken out (a command line would read it)");

        var folder = InstallerDir200(dir, "facts");

        // ----- an MSI: its own version and name (msi.dll, read only) -----
        var msi = Path.Combine(folder, "TideTables-setup.msi");
        if (File.Exists(msi)) File.Delete(msi);
        bool made = SoftwareInstallers.MakeMsi(msi, ("ProductName", "Tide Tables (made-up)"), ("ProductVersion", "5.2.0.0"), ("Manufacturer", "Made-up Harbour Works"));
        var msiFacts = made ? SoftwareInstallers.Read(msi) : null;
        Check(log, made && SoftwareInstallers.MsiProperty(msi, "ProductVersion") == "5.2.0.0" && msiFacts is { Version: "5.2.0", Product: "Tide Tables (made-up)", Sign: InstallerSign.NotSigned },
            $"an MSI: {msiFacts?.Product} {msiFacts?.Version} (its ProductVersion 5.2.0.0), {msiFacts?.Sign}");
        var named = Path.Combine(folder, "TideTables-9.9.9.msi");
        File.Copy(msi, named, overwrite: true);
        Check(log, SoftwareInstallers.Read(named).Version == "5.2.0", "an MSI's own version comes before the one in its name");

        // ----- a program's details, and no signature -----
        var exe = Path.Combine(folder, "Satchel-copy.exe");
        File.Copy(Environment.ProcessPath!, exe, overwrite: true);
        var own = SoftwareInstallers.Plain(FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).ProductVersion);
        var exeFacts = SoftwareInstallers.Read(exe);
        Check(log, own.Length > 0 && exeFacts.Version == own && exeFacts.Sign == InstallerSign.NotSigned && exeFacts.Signer == "",
            $"a program without a version in its name: its details' ({exeFacts.Version}); {exeFacts.Sign}");
        var fake = FakeSetup200(folder, "HarbourCharts-Setup-2.4.1.exe", 40_000, 1);
        Check(log, SoftwareInstallers.Read(fake) is { Version: "2.4.1", Sign: InstallerSign.NotSigned }, "a made-up installer: 2.4.1 from its name, not signed");

        // ----- signed: Windows' own check, without the internet -----
        var dotnet = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        if (File.Exists(dotnet))
        {
            var (sign, signer) = SoftwareInstallers.Verify(dotnet);
            Check(log, sign == InstallerSign.Signed && signer.Length > 0, $"a signed program: {sign}, by {signer}");
            var changed = Path.Combine(folder, "dotnet-changed.exe");
            var bytes = File.ReadAllBytes(dotnet);
            bytes[bytes.Length / 3] ^= 0x5A;
            File.WriteAllBytes(changed, bytes);
            var (after, by) = SoftwareInstallers.Verify(changed);
            Check(log, after == InstallerSign.Changed && by == signer, $"one byte changed since it was signed: {after} (by {by})");
            var row = new SoftwareInstaller { FileName = "dotnet-changed.exe", Sign = after, Signer = by, Size = bytes.Length, Version = "9.0" };
            Check(log, row.IsSignWarning && row.SignText == "Changed since it was signed" && row.Line.Contains("Changed since it was signed", StringComparison.Ordinal),
                $"said so: “{row.Line}”");
        }
        else log.AppendLine("  (no dotnet.exe in Program Files: the signed checks are left out)");

        // ----- the command that runs it -----
        var a = new SoftwareInstaller { Id = 7, FileName = "setup.exe" };
        var b = new SoftwareInstaller { Id = 8, FileName = "tool.msi", Arguments = "/quiet /norestart" };
        var c = new SoftwareInstaller { Id = 9, FileName = "app.msix", Arguments = "/ignored" };
        Check(log, SoftwareInstallers.CommandFor(a) == $"start \"\" /wait \"{Path.Combine(SoftwareInstallers.Root, "7", "setup.exe")}\""
                   && SoftwareInstallers.CommandFor(b) == $"start \"\" /wait msiexec /i \"{Path.Combine(SoftwareInstallers.Root, "8", "tool.msi")}\" /quiet /norestart"
                   && SoftwareInstallers.CommandFor(c) == $"start \"\" /wait \"{Path.Combine(SoftwareInstallers.Root, "9", "app.msix")}\"",
            $"the commands, each waited for: {SoftwareInstallers.CommandFor(b)}");
        return Task.CompletedTask;
    }

    // ===== keeping one =====

    private static async Task InstallerKeep200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var page = await InstallersPage200Async(vm, dir);
        var folder = InstallerDir200(dir, "keep");
        var charts = await InstallerProgram200Async(page, "Harbour Charts");
        Check(log, !page.HasSelectedInstallers && page.InstallersCaption.StartsWith("None kept", StringComparison.Ordinal), $"none kept: “{page.InstallersCaption}”");

        // ----- one kept: copied into Satchel's data, looked at -----
        var v241 = FakeSetup200(folder, "HarbourCharts-Setup-2.4.1.exe", 3_200_000, 241);
        var kept = await page.KeepInstallerFromAsync(v241, charts);
        var stored = store.Run(db => db.SoftwareInstallers.IgnoreQueryFilters().AsNoTracking().ToList());
        var where = kept == null ? "" : SoftwareInstallers.PathOf(kept);
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(v241)));
        Check(log, kept is { Version: "2.4.1", Sign: InstallerSign.NotSigned, Size: 3_200_000 } && kept.ItemId == charts.Id && kept.Hash == hash && stored.Count == 1
                   && File.Exists(where) && where.StartsWith(Path.Combine(AppPaths.DataDirectory, "Installers", kept.Id.ToString()), StringComparison.OrdinalIgnoreCase)
                   && File.ReadAllBytes(where).AsSpan().SequenceEqual(File.ReadAllBytes(v241)) && File.Exists(v241) && IncomingLeft200().Count == 0,
            $"kept: {where.Replace(AppPaths.DataDirectory, "Data")} — {kept?.Line}; the original stays where it was");
        Check(log, page.SelectedInstallers.Count == 1 && page.InstallersCaption.Contains("1 kept, 3.1 MB", StringComparison.Ordinal) && !page.IsKeeping
                   && LastToast200() == "HarbourCharts-Setup-2.4.1.exe is kept on the drive — it installs Harbour Charts (made-up) 2.4.1",
            $"on the panel: “{page.InstallersCaption}”; “{LastToast200()}”");

        // ----- the same again: not kept twice (here, or for another program) -----
        var again = Path.Combine(folder, "copy of the same.exe");
        File.Copy(v241, again, overwrite: true);
        var twice = await page.KeepInstallerFromAsync(again, charts);
        Check(log, twice == null && store.Run(db => db.SoftwareInstallers.Count()) == 1 && LastToast200() == "HarbourCharts-Setup-2.4.1.exe is kept already",
            $"the same file again: “{LastToast200()}”");
        var tide = await InstallerProgram200Async(page, "Tide Tables");
        var elsewhere = await page.KeepInstallerFromAsync(again, tide);
        Check(log, elsewhere == null && LastToast200() == "HarbourCharts-Setup-2.4.1.exe is kept already — for Harbour Charts (made-up)", $"for another program: “{LastToast200()}”");

        // ----- an MSI for the other program -----
        var msi = Path.Combine(folder, "TideTables.msi");
        if (File.Exists(msi)) File.Delete(msi);
        SoftwareInstallers.MakeMsi(msi, ("ProductName", "Tide Tables (made-up)"), ("ProductVersion", "5.2.0.0"));
        var tideMsi = await page.KeepInstallerFromAsync(msi, tide);
        Check(log, tideMsi is { Version: "5.2.0", IsMsi: true } && page.Selected == tide && page.SelectedInstallers.Count == 1, $"an MSI for Tide Tables: {tideMsi?.Line}");

        // ----- no room on the drive -----
        page.Selected = charts;
        var v230 = FakeSetup200(folder, "HarbourCharts-Setup-2.3.0.exe", 1_500_000, 230);
        SoftwareInstallers.FreeSpaceCatcher = () => 40L * 1024 * 1024;
        SoftwareInstaller? noRoom;
        try { noRoom = await page.KeepInstallerFromAsync(v230, charts); }
        finally { SoftwareInstallers.FreeSpaceCatcher = null; }
        Check(log, noRoom == null && store.Run(db => db.SoftwareInstallers.Count()) == 2 && LastToast200() == "There isn't room for it on the drive: it's 1.4 MB, and 40 MB is free",
            $"too little room: “{LastToast200()}”");

        // ----- stopped half-way -----
        var big = FakeSetup200(folder, "HarbourCharts-Setup-3.0.0.exe", 24_000_000, 300);
        var running = page.KeepInstallerFromAsync(big, charts);
        bool busy = page.IsKeeping;
        page.CancelKeepCommand.Execute(null);
        var stopped = await running;
        Check(log, busy && stopped == null && !page.IsKeeping && store.Run(db => db.SoftwareInstallers.Count()) == 2 && IncomingLeft200().Count == 0
                   && LastToast200() == "HarbourCharts-Setup-3.0.0.exe wasn't kept — the copy was stopped",
            $"stopped half-way: nothing kept, nothing left behind; “{LastToast200()}”");

        // ----- the older one too; a folder; a file that's gone; one kept already -----
        var older = await page.KeepInstallerFromAsync(v230, charts);
        Check(log, older is { Version: "2.3.0" } && page.SelectedInstallers.Select(i => i.Version).SequenceEqual(["2.4.1", "2.3.0"])
                   && page.SelectedInstallers[0].IsNewest && !page.SelectedInstallers[1].IsNewest && page.InstallersCaption.Contains("2 kept", StringComparison.Ordinal),
            $"two kept, the newest first and marked: {string.Join(", ", page.SelectedInstallers.Select(i => i.Version + (i.IsNewest ? " (Install runs it)" : "")))}");
        var none1 = await page.KeepInstallerFromAsync(folder, charts);
        var t1 = LastToast200();
        var none2 = await page.KeepInstallerFromAsync(Path.Combine(folder, "not-there.exe"), charts);
        var t2 = LastToast200();
        var none3 = await page.KeepInstallerFromAsync(where, charts);
        var t3 = LastToast200();
        Check(log, none1 == null && none2 == null && none3 == null && t1 == "That's a folder — keep the installer inside it" && t2 == "not-there.exe isn't there any more"
                   && t3 == "HarbourCharts-Setup-2.4.1.exe is one Satchel keeps already" && store.Run(db => db.SoftwareInstallers.Count()) == 3,
            $"a folder: “{t1}”; gone: “{t2}”; Satchel's own: “{t3}”");

        // ----- Keep an installer… (the picker), and nothing picked -----
        var v242 = FakeSetup200(folder, "HarbourCharts-Setup-2.4.2.exe", 900_000, 242);
        SoftwareViewModel.InstallerPickCatcher = () => null;
        try
        {
            await page.KeepInstallerCommand.ExecuteAsync(null);
            int afterNone = store.Run(db => db.SoftwareInstallers.Count());
            SoftwareViewModel.InstallerPickCatcher = () => v242;
            await page.KeepInstallerCommand.ExecuteAsync(null);
            Check(log, afterNone == 3 && store.Run(db => db.SoftwareInstallers.Count()) == 4 && page.SelectedInstallers[0].Version == "2.4.2",
                $"Keep an installer…: nothing picked, nothing kept; picked: {page.SelectedInstallers[0].FileName} on top");
        }
        finally { SoftwareViewModel.InstallerPickCatcher = null; }
    }

    // ===== using one =====

    private static async Task InstallerUse200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var page = await InstallersPage200Async(vm, dir);
        var folder = InstallerDir200(dir, "use");
        var windows = new List<string>();
        SoftwareService.WindowCatcher = (command, _, _) => windows.Add(command);
        try
        {
            var charts = await InstallerProgram200Async(page, "Harbour Charts", winget: "MadeUp.HarbourCharts");
            var v241 = await page.KeepInstallerFromAsync(FakeSetup200(folder, "HarbourCharts-Setup-2.4.1.exe", 600_000, 1241), charts);
            var v230 = await page.KeepInstallerFromAsync(FakeSetup200(folder, "HarbourCharts-Setup-2.3.0.exe", 500_000, 1230), charts);
            if (v241 == null || v230 == null) { Check(log, false, "two installers kept to begin with"); return; }

            // ----- Install: the newest on the drive, before winget; your own command first -----
            Check(log, page.InstallText == SoftwareInstallers.CommandFor(v241) && page.CanInstall && page.InstallButtonText == "Install"
                       && page.InstallTip == "Runs its installer from the drive: HarbourCharts-Setup-2.4.1.exe (2.4.1)"
                       && page.InstallPlaceholder == "Its installer on the drive (HarbourCharts-Setup-2.4.1.exe) — or your own",
                $"Install runs the newest from the drive, not winget: “{page.InstallTip}”");
            var running = page.InstallCommand.ExecuteAsync(charts);
            var ask = await Dialog1411<ConfirmDialogViewModel>();
            Check(log, ask?.Title == "Install Harbour Charts (made-up) 2.4.1 from the drive?" && ask.Message.Contains("HarbourCharts-Setup-2.4.1.exe", StringComparison.Ordinal)
                       && ask.Message.Contains("It isn't signed", StringComparison.Ordinal) && ask.ConfirmText == "Install",
                $"asked first: “{ask?.Title}” — {ask?.Message.Replace("\n", " ")}");
            ask?.ConfirmCommand.Execute(null);
            await running;
            Check(log, windows.Count == 1 && windows[0] == SoftwareInstallers.CommandFor(v241) && windows[0].Contains(Path.Combine("Installers", v241.Id.ToString()), StringComparison.Ordinal),
                $"a window runs it from the drive and waits: {windows.LastOrDefault()?.Replace(AppPaths.DataDirectory, "Data")}");
            charts.InstallCommand = "made-up-install --harbour";
            Check(log, page.CommandOf(charts) == "made-up-install --harbour", "your own install command comes first");
            charts.InstallCommand = "";

            // ----- one of them, with its switches -----
            var edit = page.EditInstallerCommand.ExecuteAsync(v230);
            var dialog = await Dialog1411<InstallerDialogViewModel>();
            Check(log, dialog is { FileName: "HarbourCharts-Setup-2.3.0.exe", Version: "2.3.0", IsMsi: false } && dialog.Facts.StartsWith("488.3 KB · Not signed · kept ", StringComparison.Ordinal)
                       && dialog.ArgumentsHint.Contains("/VERYSILENT", StringComparison.Ordinal),
                $"Change…: {dialog?.FileName} — {dialog?.Facts}");
            if (dialog != null)
            {
                dialog.Version = "2.3.0 LTS";
                dialog.Arguments = "/S";
                dialog.SaveCommand.Execute(null);
            }
            await edit;
            var saved = store.Run(db => db.SoftwareInstallers.AsNoTracking().First(i => i.Id == v230.Id));
            Check(log, saved is { Version: "2.3.0 LTS", Arguments: "/S" } && SoftwareInstallers.CommandFor(v230).EndsWith("2.3.0.exe\" /S", StringComparison.Ordinal),
                $"its version and switches saved: {SoftwareInstallers.CommandFor(v230).Replace(AppPaths.DataDirectory, "Data")}");
            running = page.InstallFromDriveCommand.ExecuteAsync(v230);
            ask = await Dialog1411<ConfirmDialogViewModel>();
            ask?.ConfirmCommand.Execute(null);
            await running;
            Check(log, windows.Count == 2 && windows[^1].EndsWith("HarbourCharts-Setup-2.3.0.exe\" /S", StringComparison.Ordinal), "one of them installed from its row, with its switches");

            // ----- against the version installed here -----
            var place = page.ThisPlace;
            if (place == null)
            {
                await store.AddAsync(new SoftwarePlace { Name = "Harbour office (made-up)", Computers = SoftwareService.ThisComputer, SortOrder = 99 });
                await page.LoadAsync();
                place = page.ThisPlace;
                charts = page.All.First(s => s.Id == charts.Id);
            }
            if (place != null)
            {
                charts.SetAt(place.Id, a => { a.Installed = true; a.Version = "2.3.5"; a.CheckedAt = DateTime.Now; });
                page.Selected = null;
                page.Selected = charts;
                Check(log, page.SelectedInstallers.Select(i => i.CompareText).SequenceEqual(["Newer than the one installed here (2.3.5)", "Older than the one installed here (2.3.5)"]),
                    $"against the one here: {string.Join(" / ", page.SelectedInstallers.Select(i => i.Version + ": " + i.CompareText))}");

                // ----- Install what's missing: from the drive too -----
                charts.MustHave = true;
                charts.SetAt(place.Id, a => { a.Installed = false; a.Version = ""; });
                await page.FlushAsync();
                page.SelectedFilter = page.MustHaveFilter;
                await Until(() => page.MissingWithInstall.Contains(charts), 30);
                running = page.InstallMissingCommand.ExecuteAsync(null);
                ask = await Dialog1411<ConfirmDialogViewModel>();
                Check(log, page.MissingWithInstall.Contains(charts) && ask != null && ask.Message.Contains("Harbour Charts (made-up)  —  from the drive: HarbourCharts-Setup-2.4.1.exe", StringComparison.Ordinal),
                    $"Install what's missing lists it: {ask?.Message.Split('\n').FirstOrDefault(l => l.Contains("Harbour", StringComparison.Ordinal))}");
                ask?.ConfirmCommand.Execute(null);
                await running;
                Check(log, windows[^1].Contains(SoftwareInstallers.CommandFor(v241), StringComparison.Ordinal), "… and runs it from the drive");
                charts.MustHave = false;
                await page.FlushAsync();
                page.SelectedFilter = page.AllFilter;
                page.Selected = charts;
            }
            else Check(log, false, "a place for this computer");

            // ----- deleted: into Recently deleted, its file waiting; Undo -----
            var file230 = SoftwareInstallers.PathOf(v230);
            await page.DeleteInstallerCommand.ExecuteAsync(page.SelectedInstallers.First(i => i.Id == v230.Id));
            int swept = await SoftwareInstallers.SweepAsync(store);
            var binned = store.Run(db => db.BinEntries.IgnoreQueryFilters().AsNoTracking().Where(e => e.ItemType == nameof(SoftwareInstaller)).ToList());
            Check(log, page.SelectedInstallers.Count == 1 && binned.Count == 1 && binned[0].Title == "HarbourCharts-Setup-2.3.0.exe" && swept == 0 && File.Exists(file230)
                       && LastToast200() == "HarbourCharts-Setup-2.3.0.exe deleted — its file waits in Recently deleted",
                $"deleted: in Recently deleted as “{binned.FirstOrDefault()?.Title}”, its file still there; “{LastToast200()}”");
            toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo")?.Action?.Invoke();
            await Until(() => page.SelectedInstallers.Count == 2, 40);
            Check(log, page.SelectedInstallers.Count == 2 && store.Run(db => db.SoftwareInstallers.Any(i => i.Id == v230.Id)) && store.Run(db => db.BinEntries.Count(e => e.ItemType == nameof(SoftwareInstaller))) == 0,
                "Undo: back, with its own id");

            // ----- gone for good: its file goes too, the rest stay -----
            await page.DeleteInstallerCommand.ExecuteAsync(page.SelectedInstallers.First(i => i.Id == v230.Id));
            var entryIds = store.Run(db => db.BinEntries.IgnoreQueryFilters().Where(e => e.ItemType == nameof(SoftwareInstaller)).Select(e => e.Id).ToList());
            await store.DeleteFromBinAsync(entryIds);
            swept = await SoftwareInstallers.SweepAsync(store);
            Check(log, swept == 1 && !Directory.Exists(SoftwareInstallers.FolderOf(v230.Id)) && File.Exists(SoftwareInstallers.PathOf(v241)),
                $"taken out of Recently deleted: its file goes at the next tidy-up ({swept} folder), the other stays");

            // ----- a program deleted with its installers, and put back -----
            var tide = await InstallerProgram200Async(page, "Tide Tables");
            var msi = Path.Combine(folder, "TideTables.msi");
            if (File.Exists(msi)) File.Delete(msi);
            SoftwareInstallers.MakeMsi(msi, ("ProductName", "Tide Tables (made-up)"), ("ProductVersion", "5.2.0.0"));
            var tideMsi = await page.KeepInstallerFromAsync(msi, tide);
            await page.DeleteCommand.ExecuteAsync(tide);
            swept = await SoftwareInstallers.SweepAsync(store);
            bool goneWithIt = !store.Run(db => db.SoftwareInstallers.IgnoreQueryFilters().Any(i => i.ItemId == tide.Id)) && tideMsi != null && File.Exists(SoftwareInstallers.PathOf(tideMsi));
            toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && t.Message.Contains("Tide Tables", StringComparison.Ordinal))?.Action?.Invoke();
            await Until(() => page.All.Any(s => s.Id == tide.Id), 40);
            page.Selected = page.All.FirstOrDefault(s => s.Id == tide.Id);
            Check(log, goneWithIt && swept == 0 && page.Selected?.Id == tide.Id && page.SelectedInstallers.Count == 1 && page.SelectedInstallers[0].Id == tideMsi?.Id,
                $"a program deleted: its installers go with it (their files wait); Undo: back with its own id and its MSI ({page.SelectedInstallers.FirstOrDefault()?.FileName})");

            // ----- opened by its id (Recently changed, Recently deleted) -----
            page.Selected = null;
            await page.OnNavigatedToAsync("installer:" + v241.Id);
            Check(log, page.Selected?.Id == charts.Id && page.SelectedInstallers.Any(i => i.Id == v241.Id), "opened by its id: its program, with it on the panel");

            // ----- its file gone from the drive: said, and not run -----
            var file241 = SoftwareInstallers.PathOf(v241);
            var moved = file241 + ".away";
            File.Move(file241, moved);
            int before = windows.Count;
            await page.InstallFromDriveCommand.ExecuteAsync(page.SelectedInstallers.First(i => i.Id == v241.Id));
            var said = LastToast200();
            var row = page.SelectedInstallers.FirstOrDefault(i => i.Id == v241.Id);
            Check(log, windows.Count == before && said == "HarbourCharts-Setup-2.4.1.exe isn't in Satchel's data any more — was it deleted from the drive?" && row is { IsHere: false }
                       && row.Line == "Its file isn't in Satchel's data any more" && page.InstallerFor(charts) == null,
                $"its file gone: “{said}” — nothing runs, Install doesn't offer it");
            File.Move(moved, file241);
        }
        finally { SoftwareService.WindowCatcher = null; }
    }

    // ===== the look =====

    private static async Task InstallerLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var page = await InstallersPage200Async(vm, dir);
            var folder = InstallerDir200(dir, "look");
            var charts = await InstallerProgram200Async(page, "Harbour Charts");
            charts.Purpose = "Sea charts for the made-up harbour";
            await page.KeepInstallerFromAsync(FakeSetup200(folder, "HarbourCharts-Setup-2.4.1.exe", 2_600_000, 2241), charts);
            await page.KeepInstallerFromAsync(FakeSetup200(folder, "HarbourCharts-Setup-2.3.0.exe", 2_400_000, 2230), charts);
            var msi = Path.Combine(folder, "HarbourCharts-Tools.msi");
            if (File.Exists(msi)) File.Delete(msi);
            SoftwareInstallers.MakeMsi(msi, ("ProductName", "Harbour Charts Tools (made-up)"), ("ProductVersion", "1.2.0.0"));
            await page.KeepInstallerFromAsync(msi, charts);
            page.Selected = null;
            page.Selected = charts;
            Svc<ToastService>().Toasts.Clear();
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "software-installers.png"));
            Check(log, page.SelectedInstallers.Count == 3, $"three on the panel: {string.Join(", ", page.SelectedInstallers.Select(i => i.FileName))}");

            var edit = page.EditInstallerCommand.ExecuteAsync(page.SelectedInstallers[0]);
            var dialog = await Dialog1411<InstallerDialogViewModel>();
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "software-installer-dialog.png"));
            dialog?.CancelCommand.Execute(null);
            await edit;

            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "software-installers-dark.png"));
            Check(log, true, "pictures: software-installers, software-installer-dialog, software-installers-dark");
        }
        finally { settings.Theme = theme; }
    }
}
#endif
