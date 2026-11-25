#if DEBUG
using System.IO;
using System.Text;
using System.Windows.Controls;
using Satchel.Core;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.5.13 checks — data folders as profiles. <c>--debug-v1513-lock &lt;dir&gt;</c> runs on the sign-in window before
/// it's unlocked (start it with <c>--debug-data-book</c> and <c>--debug-default-data</c>, never <c>--data</c>): the rules
/// (paths kept as {Satchel}\…, a folder that isn't there, a broken list, switching), the gear, the dialog (the folders,
/// one not there, forgetting, renaming, another folder — one with other things in it gets a folder of its own —, opening one,
/// back to the default), then a new profile for real: Satchel closes and opens again on it. <c>--debug-v1513-after
/// &lt;file&gt;</c> is what the Satchel opened again writes down: which folder it opened and what the sign-in window says.
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>True when it ended by switching for real (Satchel is closing and opening again).</summary>
    private static async Task<bool> V1513LockAsync(MainWindow window, MainWindowViewModel vm, LockViewModel lockVm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        void Save(string? last = null) => File.WriteAllText(Path.Combine(dir, "v1513.txt"), log + (last ?? ""));
        try
        {
            log.AppendLine("== Rules ==");
            Logic1513(dir, log);
            Save();

            log.AppendLine("== The sign-in window ==");
            Check(log, DataFolders.IsDefault && !DataFolders.IsFixed && DataFolders.Same(AppPaths.DataDirectory, Path.Combine(dir, "default")) && !lockVm.IsOtherDataFolder
                       && lockVm.ShowDataFolderGear && !lockVm.HasDataProblem,
                "no folder picked yet: the usual one is open (here, the test's own), with the gear and nothing to warn about");
            await Task.Delay(900);
            var gear = FindVisuals<Button>(window).FirstOrDefault(b => b.Name == "DataFolderButton" && b.IsVisible);
            Check(log, gear != null && gear.Command == lockVm.OpenDataFoldersCommand, "the gear is on the sign-in window");
            Capture(window, Path.Combine(dir, "lock.png"));

            log.AppendLine("== The gear's dialog ==");
            var spare = Path.Combine(dir, "spare");
            Directory.CreateDirectory(spare);
            var gone = Path.Combine(dir, "old-drive");
            DataFolders.Write(new DataFolders.Book
            {
                Folders = [new DataFolders.Folder { Name = "Spare", Path = spare }, new DataFolders.Folder { Name = "Old drive", Path = gone }]
            });
            string? restarted = null;
            DataFolders.RestartCatcher = folder => restarted = folder;
            _ = lockVm.OpenDataFoldersCommand.ExecuteAsync(null);
            var dialog = await Dialog1411<DataFolderDialogViewModel>();
            if (dialog == null) { Check(log, false, "the gear opens the data folders"); Save(); return false; }
            string Rows() => string.Join(" | ", dialog.Rows.Select(r => $"{r.Name}: {r.Status}"));
            Check(log, dialog.Rows.Count == 3 && dialog.Rows[0] is { IsDefault: true, IsCurrent: true, Status: "Open now" } && dialog.Rows[1] is { Name: "Spare", Status: "Empty — a new Satchel", CanOpen: true }
                       && dialog.Rows[2] is { Name: "Old drive", IsMissing: true, CanOpen: false, Status: "Not there now" } && dialog.IsDefault && dialog.CanSwitch,
                $"the usual one (open now), then the ones used before: {Rows()}");
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "dialog.png"));
            dialog.OpenFolderCommand.Execute(dialog.Rows[2]);
            Check(log, restarted == null && dialog.Error?.Contains("isn't there now", StringComparison.Ordinal) == true, $"one that isn't there doesn't open: {dialog.Error}");
            dialog.ForgetCommand.Execute(dialog.Rows[2]);
            Check(log, dialog.Rows.Count == 2 && DataFolders.Read().Folders.Count == 1, "Forget: out of the list (nothing is deleted)");
            _ = dialog.RenameCommand.ExecuteAsync(dialog.Rows[1]);
            var prompt = await Dialog1411<PromptDialogViewModel>();
            if (prompt != null)
            {
                prompt.Value = "Spare room";
                prompt.ConfirmCommand.Execute(null);
            }
            await Until(() => dialog.Rows.Any(r => r.Name == "Spare room"), 30);
            Check(log, dialog.Rows[1].Name == "Spare room" && DataFolders.Read().Folders.Single().Name == "Spare room", "renamed (kept)");

            // another folder: one with other things in it gets a folder of its own
            var documents = Path.Combine(dir, "documents");
            Directory.CreateDirectory(documents);
            File.WriteAllText(Path.Combine(documents, "letter.txt"), "Dear lighthouse keeper");
            DataFolderDialogViewModel.FolderCatcher = () => documents;
            _ = dialog.AddFolderCommand.ExecuteAsync(null);
            var ask = await Dialog1411<ConfirmDialogViewModel>();
            Check(log, ask?.Title == "That folder has other things in it", $"another folder with other things in it: asked first ({ask?.Title})");
            ask?.ConfirmCommand.Execute(null);
            await Until(() => restarted != null, 30);
            var made = Path.Combine(documents, "Satchel data");
            Check(log, DataFolders.Same(restarted, made) && Directory.Exists(made) && DataFolders.Same(DataFolders.Expand(DataFolders.Read().Current), made) && dialog.IsClosing,
                $"→ a folder of its own in it, kept as the one to open, then Satchel opens again ({restarted})");
            DataFolderDialogViewModel.FolderCatcher = null;

            // opening one from the list; back to the default
            var book = DataFolders.Read();
            book.Current = "";
            DataFolders.Write(book);
            restarted = null;
            _ = lockVm.OpenDataFoldersCommand.ExecuteAsync(null);
            dialog = await Dialog1411<DataFolderDialogViewModel>();
            if (dialog == null) { Check(log, false, "the gear opens again"); Save(); return false; }
            Check(log, dialog.Rows.Count == 3 && dialog.Rows.Any(r => r.Name == "Satchel data"), $"the folder just used is in the list: {Rows()}");
            dialog.OpenFolderCommand.Execute(dialog.Rows.First(r => r.Name == "Spare room"));
            Check(log, DataFolders.Same(restarted, spare) && DataFolders.Same(DataFolders.Expand(DataFolders.Read().Current), spare), "Open: kept, and Satchel opens again on it");
            restarted = null;
            DataFolders.SwitchTo("");
            Check(log, DataFolders.Same(restarted, DataFolders.DefaultFolder) && DataFolders.Read().Current == "" && DataFolders.Read().Folders.Count == 2,
                "back to the default: nothing picked (the others stay in the list)");

            // a new profile named like one in the list: refused (two of a name couldn't be told apart)
            restarted = null;
            _ = lockVm.OpenDataFoldersCommand.ExecuteAsync(null);
            dialog = await Dialog1411<DataFolderDialogViewModel>();
            if (dialog == null) { Check(log, false, "the gear opens for a new profile"); Save(); return false; }
            _ = dialog.NewProfileCommand.ExecuteAsync(null);
            var same = await Dialog1411<PromptDialogViewModel>();
            if (same != null)
            {
                same.Value = "spare ROOM";
                same.ConfirmCommand.Execute(null);
            }
            await Until(() => dialog.Error != null, 30);
            Check(log, restarted == null && dialog.Error?.Contains("already", StringComparison.Ordinal) == true && !dialog.IsClosing
                       && !Directory.Exists(Path.Combine(dir, "Profiles", "spare ROOM")),
                $"a new profile with a name in the list: refused, nothing made — {dialog.Error}");
            dialog.CancelCommand.Execute(null);
            await Task.Delay(300);

            log.AppendLine("== A new profile, for real ==");
            DataFolders.RestartCatcher = null;
            _ = lockVm.OpenDataFoldersCommand.ExecuteAsync(null);
            dialog = await Dialog1411<DataFolderDialogViewModel>();
            if (dialog == null) { Check(log, false, "the gear opens once more"); Save(); return false; }
            _ = dialog.NewProfileCommand.ExecuteAsync(null);
            prompt = await Dialog1411<PromptDialogViewModel>();
            if (prompt == null) { Check(log, false, "New profile asks for its name"); Save(); return false; }
            Check(log, prompt.Title == "New profile", "New profile… asks for its name");
            // what happens next is written by the Satchel that opens (after.txt): this one closes now
            Save((_fails == 0 ? "BEFORE RESTART PASSED" : $"{_fails} FAILED BEFORE RESTART") + "\n");
            prompt.Value = "Work desk";
            prompt.ConfirmCommand.Execute(null);
            return true;
        }
        catch (Exception ex)
        {
            Check(log, false, $"threw: {ex}");
            Save(_fails + " FAILED\n");
            return false;
        }
    }

    /// <summary>The rules, on a list of their own (the run's own list is put back after).</summary>
    private static void Logic1513(string dir, StringBuilder log)
    {
        var realBook = DataFolders.BookPath;
        var logicBook = Path.Combine(dir, "logic-book.json");
        DataFolders.BookPath = logicBook;
        try
        {
            var inside = Path.Combine(AppPaths.AppDirectory, "Profiles", "Lighthouse");
            Check(log, DataFolders.Shorten(inside) == "{Satchel}\\Profiles\\Lighthouse" && DataFolders.Same(DataFolders.Expand("{Satchel}\\Profiles\\Lighthouse"), inside),
                $"a folder inside Satchel's own is kept as {{Satchel}}\\… — found again wherever Satchel is ({DataFolders.Shorten(inside)})");
            var outside = Path.Combine(dir, "elsewhere");
            Check(log, DataFolders.Same(DataFolders.Shorten(outside), outside) && DataFolders.Same("C:\\A\\B\\", "c:\\a\\b") && !DataFolders.Same("C:\\A", "C:\\AB"),
                "others as they are; the same folder in any case, with or without a \\ at the end");
            Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(dir, "a-file.txt"), "x");
            Check(log, DataFolders.ProblemWith(Path.Combine(dir, "nowhere")) == "isn't there" && DataFolders.ProblemWith(outside) == null
                       && DataFolders.ProblemWith(Path.Combine(dir, "a-file.txt")) == "isn't there" && DataFolders.ProblemWith("") == "isn't set",
                "a folder that isn't there (or a file) can't be opened; one that is, can");
            Check(log, !DataFolders.HasData(outside) && File.Exists(Path.Combine(AppPaths.DataDirectory, "satchel.db")) && DataFolders.HasData(AppPaths.DataDirectory),
                "Satchel's data is in a folder when its satchel.db is");

            if (File.Exists(logicBook)) File.Delete(logicBook);
            Check(log, DataFolders.Same(DataFolders.Resolve(), DataFolders.DefaultFolder) && DataFolders.Problem == null, "no list yet: the usual folder, nothing to say");
            File.WriteAllText(logicBook, "{ this isn't JSON");
            Check(log, DataFolders.Same(DataFolders.Resolve(), DataFolders.DefaultFolder) && DataFolders.Problem == null, "a broken list: the usual folder (nothing breaks)");
            DataFolders.Write(new DataFolders.Book { Current = outside, Folders = [new DataFolders.Folder { Name = "Elsewhere", Path = outside }] });
            Check(log, DataFolders.Same(DataFolders.Resolve(), outside) && DataFolders.Problem == null, "a folder picked that's there: it opens");
            var missing = Path.Combine(dir, "unplugged");
            DataFolders.Write(new DataFolders.Book { Current = missing });
            var opened = DataFolders.Resolve();
            var after = DataFolders.Read();
            Check(log, DataFolders.Same(opened, DataFolders.DefaultFolder) && DataFolders.Problem?.Contains("isn't there", StringComparison.Ordinal) == true
                       && after.Current == "" && after.Folders.Any(f => DataFolders.Same(DataFolders.Expand(f.Path), missing)),
                $"a folder picked that isn't there: the usual one opens, the list goes back to the default, the folder stays in it — “{DataFolders.Problem}”");
            DataFolders.Write(new DataFolders.Book { Current = DataFolders.DefaultFolder });
            Check(log, DataFolders.Same(DataFolders.Resolve(), DataFolders.DefaultFolder) && DataFolders.Problem == null, "the usual folder picked by its path: the usual one");

            string? restarted = null;
            DataFolders.RestartCatcher = f => restarted = f;
            Check(log, DataFolders.SwitchTo(Path.Combine(dir, "nowhere")) == "That folder isn't there" && restarted == null, "switching to a folder that isn't there: refused, nothing restarts");
            Check(log, DataFolders.SwitchTo(outside, "Harbour office") == null && DataFolders.Same(restarted, outside) && DataFolders.Read().Folders.Single().Name == "Harbour office"
                       && DataFolders.Same(DataFolders.Expand(DataFolders.Read().Current), outside),
                "switching: kept for next time with its name, then Satchel opens again");
            DataFolders.IsFixed = true;
            restarted = null;
            Check(log, DataFolders.SwitchTo("") is { } fixedProblem && fixedProblem.Contains("--data", StringComparison.Ordinal) && restarted == null, "started with --data: switching is off");
            DataFolders.IsFixed = false;
            DataFolders.RestartCatcher = null;
        }
        finally
        {
            DataFolders.BookPath = realBook;
            // the run's own list starts empty again (and nothing to say)
            if (File.Exists(realBook)) File.Delete(realBook);
            DataFolders.Resolve();
        }
    }

    /// <summary>
    /// <c>--debug-v1513-after &lt;file&gt;</c>: the Satchel that opened after a switch (or a start) writes down the folder it
    /// opened, its name, what the sign-in window says, and a picture of it — then closes.
    /// </summary>
    private static async Task V1513AfterAsync(MainWindow window, MainWindowViewModel vm, string file)
    {
        await Task.Delay(900);
        var lockVm = vm.CurrentView as LockViewModel;
        var lines = new List<string>
        {
            "folder=" + AppPaths.DataDirectory,
            "default=" + DataFolders.IsDefault,
            "name=" + DataFolders.CurrentName,
            "problem=" + (DataFolders.Problem ?? ""),
            "mode=" + (lockVm?.Mode.ToString() ?? "unlocked"),
            "banner=" + (lockVm?.HasDataProblem ?? false),
            // locking again makes a new sign-in window: it doesn't say it again
            "banner-again=" + Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<LockViewModel>(App.Services).HasDataProblem,
            "pill=" + (lockVm?.IsOtherDataFolder ?? false),
            "book-current=" + DataFolders.Read().Current,
            "book-folders=" + string.Join(";", DataFolders.Read().Folders.Select(f => f.Name + "=" + f.Path)),
        };
        File.WriteAllLines(file, lines);
        Capture(window, Path.ChangeExtension(file, ".png"));
        window.Close();
    }
}
#endif
