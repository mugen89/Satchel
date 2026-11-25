#if DEBUG
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Satchel.Controls;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>Version 1.5.17, cheat sheets: <c>--debug-v1517-look &lt;dir&gt; --debug-v1517-sheet &lt;file&gt;</c> — screenshots of every new thing. Made-up content, besides the sheet given.</summary>
internal static partial class DebugAutomation
{
    private static string? Arg1517(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static void Calm1517()
    {
        var settings = Svc<SettingsService>().Current;
        settings.OnlineFeatures = false;
        settings.HiddenTabs = "";
        settings.AutoLockMinutes = 0;
        settings.LockOnSessionLock = false;
    }

    private static async Task<CheatSheetsViewModel> Cheats1517Async(MainWindowViewModel vm, object? parameter = null)
    {
        vm.Shell!.NavigateTo("Cheats", parameter);
        await Until(() => vm.Shell.GetPage<CheatSheetsViewModel>("Cheats") is { } p && p.Selected != null && p.Sections.Count > 0);
        await Task.Delay(500);
        return vm.Shell.GetPage<CheatSheetsViewModel>("Cheats")!;
    }

    private static CheatBoard Board1517(Window window) => FindVisuals<CheatBoard>(window).First(b => b.Name == "Board");

    /// <summary>The import dialog, once it's there.</summary>
    private static async Task<CheatImportDialogViewModel> ImportDialog1517Async()
    {
        CheatImportDialogViewModel? d = null;
        await Until(() => (d = Svc<DialogService>().Dialogs.OfType<CheatImportDialogViewModel>().LastOrDefault(x => !x.IsClosing)) != null);
        await Task.Delay(700);
        return d ?? throw new InvalidOperationException("no import dialog");
    }

    private static string Lines1517(params string[] lines) => string.Join("\n", lines) + "\n";

    private static async Task V1517LookAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        Directory.CreateDirectory(dir);
        Calm1517();
        window.WindowState = WindowState.Normal;
        if (!Environment.GetCommandLineArgs().Contains("--debug-window"))
        {
            window.Width = 1700;
            window.Height = 1050;
        }
        await Task.Delay(700);
        SecureClipboard.Catcher = _ => { };
        async Task Shot(string name, int wait = 500)
        {
            await Task.Delay(wait);
            Capture(window, Path.Combine(dir, name + ".png"));
        }
        try
        {
            var page = await Cheats1517Async(vm);
            await Shot("1-satchel");

            // ----- the file -----
            var sheet = Arg1517("--debug-v1517-sheet");
            if (sheet != null)
            {
                _ = page.ImportFilesAsync([sheet]);
                var one = await ImportDialog1517Async();
                await Shot("2-import-one");
                one.ImportCommand.Execute(null);
                await Until(() => page.Selected?.Source.Length > 0);
                await Shot("3-imported", 1000);
                var scroll = FindVisuals<ScrollViewer>(window).First(s => s.Name == "SheetScroll");
                scroll.ScrollToEnd();
                await Shot("4-imported-end");
                scroll.ScrollToTop();
                page.Search = "background";
                await Shot("5-search", 700);
                page.Search = "";
                // the same file again
                _ = page.ImportFilesAsync([sheet]);
                var again = await ImportDialog1517Async();
                await Shot("6-import-again");
                again.Cancel();
                await Task.Delay(400);
                page.IsEditing = true;
                await Shot("7-editing", 900);
                page.IsEditing = false;
            }

            // ----- several files, one that can't be read -----
            var files = Path.Combine(dir, "files");
            Directory.CreateDirectory(files);
            File.WriteAllText(Path.Combine(files, "lantern.md"), Lines1517("# Lantern cheat sheet", "", "Made-up keys for a made-up app.", "", "## Light", "", "| Key | What it does |", "|---|---|", "| `Ctrl+L` | Light / put out |", "| `Ctrl+Shift+O` | Add oil |", "", "## Commands", "",
                "- `lantern trim` - cut the wick", "- `lantern fill --oil whale`: fill it", "- **Wick** – the part that burns", "", "Trim it before lighting; a long wick smokes.", "", "```bash", "# show them all", "lantern ls", "lantern out   # put it out", "```"));
            File.WriteAllText(Path.Combine(files, "chart keys.csv"), "Section,Shortcut,Description\nFiles,Ctrl+O,Open a chart\nFiles,Ctrl+S,Save it\nView,F11,Full screen\nView,Ctrl+0,Normal size\nView,Ctrl+Shift+G,Show the grid\n");
            File.WriteAllText(Path.Combine(files, "gull.json"), "{\"title\":\"Gull tool\",\"color\":\"amber\",\"sections\":[{\"title\":\"Flying\",\"rows\":[{\"command\":\"gull fly\",\"what\":\"Take off\"},{\"command\":\"gull land\",\"what\":\"Come down\"}]}]}");
            File.WriteAllText(Path.Combine(files, "letter.txt"), "Dear harbour master,\nnothing in this letter is a cheat sheet.\n");
            _ = page.ImportFilesAsync(Directory.GetFiles(files).OrderBy(f => f));
            var several = await ImportDialog1517Async();
            several.Selected = several.Items.First(i => i.FileName == "lantern.md");
            await Shot("8-import-several");
            several.Selected.KeepText = false;
            several.Selected.Color = "rose";
            await Shot("9-import-several-changed");
            several.Selected = several.Items.First(i => i.HasProblem);
            await Shot("10-import-problem");
            several.ImportCommand.Execute(null);
            await Until(() => page.Sheets.Any(s => s.Source == "lantern.md"));
            page.OpenCommand.Execute(page.Sheets.First(s => s.Source == "lantern.md"));
            await Shot("11-lantern", 900);

            // ----- pasted -----
            _ = page.PasteCommand.ExecuteAsync(null);
            var paste = await ImportDialog1517Async();
            await Shot("12-paste-empty");
            paste.Text = Lines1517("## Tide", "Ctrl+T | The next high tide", "tide --table 7 | A week of them", "> Times are local");
            await Shot("13-paste", 900);
            paste.Selected!.Target = paste.Selected.Targets.First(t => t.Kind == CheatTargetKind.Append);
            await Shot("14-paste-append");
            paste.ImportCommand.Execute(null);
            await Shot("15-appended", 1200);

            // ----- every sheet -----
            page.SearchAll = true;
            page.Search = "open";
            await Shot("16-every-sheet", 900);
            page.Search = "";
            page.SearchAll = false;
            page.OpenCommand.Execute(page.SatchelSheet);
            await Task.Delay(600);

            // ----- the mouse and the keyboard on the rows -----
            SimMouse.Prepare(window);
            var board = Board1517(window);
            var row = page.Sections[0].Rows[3];
            var at = board.TranslatePoint(board.MiddleOf(row)!.Value, window);
            SimMouse.MoveTo(window, at);
            await Shot("17-hover", 300);
            SimMouse.MoveTo(window, new Point(5, 5));
            board.FocusFirst();
            Press(board, Key.Down);
            Press(board, Key.Down);
            Press(board, Key.Right);
            await Shot("18-keyboard", 300);
            page.LookCommand.Execute(null);
            page.OpenCommand.Execute(page.Sheets.First(s => s.Source == "lantern.md"));
            await Task.Delay(400);
            page.LookCommand.Execute(null);
            await Shot("19-look", 700);
            foreach (var d in Svc<DialogService>().Dialogs.ToList()) d.Cancel();
            await Task.Delay(400);
            File.WriteAllText(Path.Combine(dir, "look.txt"), "done: " + string.Join(", ", page.Sheets.Select(s => s.DisplayTitle)));
        }
        finally { SecureClipboard.Catcher = null; }
    }
}
#endif
