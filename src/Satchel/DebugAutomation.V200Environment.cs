#if DEBUG
using System.IO;
using System.Text;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Software: PATH and environment variables" (<c>--debug-v200-only Env</c>): PATH's folders in the order
/// Windows looks (the missing, empty and doubled ones; a network folder not looked for), which file a command runs,
/// secret-looking values, the variables a script's file uses, names typed on it, set or not; this PC's read (only read);
/// the view over a made-up PATH and variables — the caption and the side panel's count, a value shown and hidden, which
/// one runs, what a script needs (typed, found in its file, the file written again), its entry opened, Duplicate; the
/// look, light and dark. Nothing is written to Windows: a variable "set" is set in the test's own process only.
/// </summary>
internal static partial class DebugAutomation
{
    private const string EnvSessionVar200 = "SATCHEL_TEST_SESSION_VAR";

    /// <summary>The test's folders and files under {dir}\env.</summary>
    private sealed record EnvFiles200(string Root, string SysA, string Tools, string UserBin, string Quoted, string ExportScript, string TidyScript);

    private static EnvFiles200 EnvFilesFor200(string dir)
    {
        var root = Path.Combine(dir, "env");
        string Folder(string name)
        {
            var path = Path.Combine(root, name);
            Directory.CreateDirectory(path);
            return path;
        }
        var f = new EnvFiles200(root, Folder("SysA"), Folder("Tools"), Folder("UserBin"), Folder("Quoted Folder"),
            Path.Combine(Folder("scripts"), "export.ps1"), Path.Combine(root, "scripts", "tidy.py"));
        foreach (var file in new[] { Path.Combine(f.SysA, "mutool.exe"), Path.Combine(f.Tools, "mutool.exe"), Path.Combine(f.UserBin, "mutool.cmd"), Path.Combine(f.Tools, "only.bat") })
            File.WriteAllText(file, "made-up file for the PATH test — never run");
        File.WriteAllText(f.ExportScript, "# a made-up export\n$token = $env:MADEUP_EXPORT_TOKEN\n$out = Join-Path $env:SATCHEL_TEST_DATA_DIR 'export.csv'\nWrite-Host $env:TEMP\n");
        File.WriteAllText(f.TidyScript, "# a made-up tidy-up, no variables\nprint('tidy')\n");
        return f;
    }

    /// <summary>A made-up PATH: every account's (one missing, one twice, one empty) and yours (twice, missing, quoted, a network folder).</summary>
    private static (string Machine, string User) EnvPaths200(EnvFiles200 f) =>
        ($@"{f.SysA};%SystemRoot%\made-up-missing;{f.SysA}\;;{f.Tools};",
         $@"{f.Tools};{f.UserBin};C:\Made Up\Gone;""{f.Quoted}"";\\made-up-server\tools");

    private static List<EnvVariable> EnvVariables200(EnvFiles200 f) =>
    [
        new("DATA_DIR", Path.Combine(f.Root, "data"), "user"),
        new("MADEUP_API_KEY", "sk-made-up-123", "user"),
        new("MADEUP_HOME", @"C:\Made Up", "user"),
        new("MADEUP_DB_PASSWORD", "made-up", "machine"),
        new("MADEUP_TOOLS", @"C:\Made Up Tools", "machine")
    ];

    // ===== reading and making sense of it =====

    private static Task EnvRead200Async(string dir, StringBuilder log)
    {
        var f = EnvFilesFor200(dir);
        var (machine, user) = EnvPaths200(f);
        var path = EnvironmentInfo.PathEntries(machine, user);
        string Shape(PathEntry p) => p.IsEmpty ? "empty" : p.IsMissing ? "missing" : p.IsTwice ? $"twice:{p.TwiceOf}" : "ok";
        var shapes = string.Join(" ", path.Select(p => $"{p.Number}{(p.IsMine ? "u" : "m")}:{Shape(p)}"));
        Check(log, shapes == "1m:ok 2m:missing 3m:twice:1 4m:empty 5m:ok 6u:twice:5 7u:ok 8u:missing 9u:ok 10u:ok", $"PATH in the order Windows looks: {shapes}");
        Check(log, path[1] is { Written: @"%SystemRoot%\made-up-missing", FolderText: var real, ProblemText: "The folder isn't there" } && real == Environment.ExpandEnvironmentVariables(@"%SystemRoot%\made-up-missing")
                   && path[2].ProblemText == "Listed twice — the same as 1" && path[3].ProblemText == "An empty entry" && path[0].FolderText == "" && path[0].ScopeText == "Every account"
                   && path[6].ScopeText == "Yours",
            $"made real when written with a variable ({path[1].FolderText}); what's wrong, said");
        Check(log, path[8] is { IsMissing: false, Folder: var quoted } && quoted == f.Quoted && path[9] is { Folder: @"\\made-up-server\tools", IsMissing: false },
            "a quoted folder is found; a network folder isn't looked for");

        // ----- which one runs -----
        var which = EnvironmentInfo.Which("mutool", path, ".COM;.EXE;.BAT;.CMD");
        Check(log, which.Count == 3 && which[0] is { Runs: true, Number: 1 } && which[1] is { Runs: false, Number: 5 } && which[2] is { Runs: false, Number: 7 }
                   && which[2].File.EndsWith("mutool.cmd", StringComparison.OrdinalIgnoreCase) && which[1].Text == "Hidden by the one above · PATH 5",
            $"which one runs: {string.Join(", ", which.Select(w => $"{w.Number}{(w.Runs ? "*" : "")}"))} (folders listed twice looked in once)");
        Check(log, EnvironmentInfo.Which("only", path, ".EXE;.BAT").Count == 1 && EnvironmentInfo.Which("mutool.cmd", path, ".EXE;.CMD") is [{ Number: 7 }]
                   && EnvironmentInfo.Which("nothing-here", path, ".EXE").Count == 0 && EnvironmentInfo.Which("bad|name", path).Count == 0 && EnvironmentInfo.Which(" ", path).Count == 0,
            "by PATHEXT; with its extension; not found; a name that can't be a file");
        var alias = new WhichMatch(@"C:\Users\made-up\AppData\Local\Microsoft\WindowsApps\python.exe", 3, true);
        Check(log, alias.IsStoreAlias && alias.Text == "Runs · PATH 3 · a Store alias", alias.Text);

        // ----- secrets, scripts' variables -----
        Check(log, EnvironmentInfo.LooksSecret("OPENAI_API_KEY", "x") && EnvironmentInfo.LooksSecret("GITHUB_TOKEN", "x") && EnvironmentInfo.LooksSecret("DB_PASSWORD", "x")
                   && EnvironmentInfo.LooksSecret("MADEUP_THING", "ghp_madeup") && !EnvironmentInfo.LooksSecret("DATA_DIR", @"D:\Data") && !EnvironmentInfo.LooksSecret("JAVA_HOME", @"C:\Java"),
            "secret-looking: by its name (KEY, TOKEN, PASSWORD…) or a value that starts like a token");
        var ps = EnvironmentInfo.UsedIn("$k = $env:MADEUP_API_KEY\n$env:Path += ';x'\n[Environment]::GetEnvironmentVariable('DATA_DIR')\n$again = $env:madeup_api_key", "a.ps1");
        var py = EnvironmentInfo.UsedIn("import os\na = os.environ[\"A_ONE\"]\nb = os.environ.get('B_TWO', 'x')\nc = getenv(\"C_THREE\")\nt = os.environ['TEMP']", "a.py");
        var bat = EnvironmentInfo.UsedIn("echo %MADE_UP_DIR% %%i %1 %~dp0 %PATH%\nset X=%OTHER_ONE%", "a.cmd");
        var js = EnvironmentInfo.UsedIn("const u = process.env.MADEUP_URL || process.env[\"MADEUP_PORT\"];", "a.mjs");
        Check(log, ps.SequenceEqual(["MADEUP_API_KEY", "DATA_DIR"]) && py.SequenceEqual(["A_ONE", "B_TWO", "C_THREE"]) && bat.SequenceEqual(["MADE_UP_DIR", "OTHER_ONE"])
                   && js.SequenceEqual(["MADEUP_URL", "MADEUP_PORT"]) && EnvironmentInfo.UsedIn("$env:X", "notes.txt").Count == 0,
            $"found in a file: PowerShell {string.Join(",", ps)}; Python {string.Join(",", py)}; batch {string.Join(",", bat)}; JavaScript {string.Join(",", js)} (Windows' own left out)");
        var typed = EnvironmentInfo.Names("API_KEY, DATA_DIR; $env:THIRD %FOURTH%\napi_key");
        Check(log, typed.SequenceEqual(["API_KEY", "DATA_DIR", "THIRD", "FOURTH"]), $"names typed: {string.Join(",", typed)}");
        var states = new[]
        {
            EnvironmentInfo.StateOf("A", false, "1", null, null), EnvironmentInfo.StateOf("B", true, "1", "1", null),
            EnvironmentInfo.StateOf("C", false, null, null, "1"), EnvironmentInfo.StateOf("D", true, null, null, null)
        };
        Check(log, states[0] is { State: "set", Text: "A — set (this session only)" } && states[1] is { State: "set", Text: "B — set (yours) · used in the file" }
                   && states[2] is { State: "restart", Where: "every account's" } && states[2].Text.Contains("after a restart") && states[3] is { IsMissing: true, Text: "D — not set on this computer · used in the file" },
            string.Join(" | ", states.Select(s => s.Text)));

        // ----- this PC (only read) -----
        var (m, u, vars) = EnvironmentInfo.Read();
        var real0 = EnvironmentInfo.PathEntries(m, u);
        Check(log, real0.Count > 0, $"this PC read (nothing changed): {real0.Count} folders on PATH, {real0.Count(p => p.HasProblem)} to look at, {vars.Count} variables");
        return Task.CompletedTask;
    }

    // ===== the view =====

    /// <summary>Software's "PATH and variables" over a made-up PATH and variables, with two scripts.</summary>
    private static async Task<(SoftwareViewModel Page, EnvFiles200 Files, SoftwareItem Export)> EnvPage200Async(MainWindowViewModel vm, string dir)
    {
        var f = EnvFilesFor200(dir);
        var (machine, user) = EnvPaths200(f);
        var vars = EnvVariables200(f);
        EnvironmentInfo.ForTests = () => (machine, user, vars);
        Environment.SetEnvironmentVariable(EnvSessionVar200, "made-up");
        File.WriteAllText(f.ExportScript, "# a made-up export\n$token = $env:MADEUP_EXPORT_TOKEN\n$out = Join-Path $env:SATCHEL_TEST_DATA_DIR 'export.csv'\nWrite-Host $env:TEMP\n");
        var page = await PageAsync<SoftwareViewModel>(vm, "Software", "environment", 900);
        await Until(() => page.IsEnvironmentOpen && !page.IsLoading, 100);
        var store = Svc<DataStore>();
        var names = new[] { "Nightly export", "Nightly export (copy)", "Tidy downloads" };
        foreach (var old in store.Run(db => db.SoftwareItems.AsEnumerable().Where(s => names.Contains(s.Name)).ToList())) await store.DeleteForGoodAsync(old);
        var export = new SoftwareItem { Kind = SoftwareKind.Script, Name = "Nightly export", Flavor = "powershell", Path = SoftwareService.Shorten(f.ExportScript),
            DetectBy = SoftwareDetect.File, Purpose = "Exports the made-up orders every night", Variables = EnvSessionVar200 };
        await store.AddAsync(export);
        await store.AddAsync(new SoftwareItem { Kind = SoftwareKind.Script, Name = "Tidy downloads", Flavor = "python", Path = SoftwareService.Shorten(f.TidyScript), DetectBy = SoftwareDetect.File });
        await page.LoadAsync();
        page.SelectedFilter = page.EnvironmentFilter;
        await Until(() => page.PathRows.Count == 10 && page.ScriptNeedRows.Count == 1);
        Svc<ToastService>().Toasts.Clear();
        return (page, f, page.ScriptNeedRows.FirstOrDefault()?.Script ?? export);
    }

    private static async Task EnvView200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        try
        {
            var (page, f, export) = await EnvPage200Async(vm, dir);
            Check(log, page.IsEnvironmentOpen && !page.IsListShown && page.Selected == null, "the view: its own (no list)");
            Check(log, page.EnvironmentCaption == $"10 folders on PATH · 2 aren't there · 2 listed twice · 1 empty · 5 variables — on {SoftwareService.ThisComputer}",
                page.EnvironmentCaption);
            Check(log, page.EnvironmentFilter.Count == 7, $"side panel: {page.EnvironmentFilter.Count} to look at (5 in PATH, 2 variables a script needs)");

            // ----- the variables -----
            var key = page.MyVariables.FirstOrDefault(v => v.Name == "MADEUP_API_KEY");
            var data = page.MyVariables.FirstOrDefault(v => v.Name == "DATA_DIR");
            Check(log, page.MyVariables.Count == 3 && page.MachineVariables.Count == 2 && key is { IsSecret: true } && !key.ValueText.Contains("made-up")
                       && data is { IsSecret: false } && data.ValueText == Path.Combine(f.Root, "data") && page.MachineVariables.Count(v => v.IsSecret) == 1,
                $"yours {page.MyVariables.Count}, every account's {page.MachineVariables.Count}; a key's value hidden: {key?.ValueText}");
            page.ToggleVariableCommand.Execute(key);
            var shown = key?.ValueText;
            page.ToggleVariableCommand.Execute(key);
            Check(log, shown == "sk-made-up-123" && key?.IsShown == false && key.ValueText.StartsWith("••••", StringComparison.Ordinal), "shown when asked, hidden again");

            // ----- which one runs -----
            page.WhichCommand = "mutool";
            Check(log, page.WhichRows.Count == 3 && page.WhichRows[0].Runs && page.WhichText == "Found 3 times — the first one runs", page.WhichText);
            page.WhichCommand = "nothing-here";
            Check(log, page.WhichRows.Count == 0 && page.WhichText == "“nothing-here” isn't found in PATH's folders", page.WhichText);
            page.WhichCommand = "";
            Check(log, !page.HasWhich && page.WhichText == "", "nothing asked: nothing said");

            // ----- what the scripts need -----
            var needs = page.ScriptNeedRows.FirstOrDefault();
            Check(log, needs is { Script.Name: "Nightly export", Summary: "2 aren't set here" }
                       && needs.Needs.Select(n => $"{n.Name}:{n.State}:{n.Found}").SequenceEqual([$"{EnvSessionVar200}:set:False", "MADEUP_EXPORT_TOKEN:missing:True", "SATCHEL_TEST_DATA_DIR:missing:True"]),
                $"what a script needs: {string.Join(", ", needs?.Needs.Select(n => n.Name + " " + n.State) ?? [])} (Tidy downloads needs none: not listed)");
            page.OpenScriptNeedsCommand.Execute(needs);
            Check(log, ReferenceEquals(page.SelectedFilter, page.AllFilter) && page.Selected == export && page.IsListShown && page.SelectedVariables.Count == 3 && page.HasSelectedVariables,
                $"its entry opened, with what it needs: {string.Join(", ", page.SelectedVariables.Select(v => v.Text))}");
            export.Variables = $"{EnvSessionVar200}, ANOTHER_MADE_UP";
            Check(log, page.SelectedVariables.Count == 4 && page.SelectedVariables[1] is { Name: "ANOTHER_MADE_UP", IsMissing: true, Found: false },
                "a name typed on it: there at once");
            await page.DuplicateCommand.ExecuteAsync(export);
            var copy = page.Selected;
            Check(log, copy is { Name: "Nightly export (copy)" } && copy.Variables == export.Variables, $"Duplicate keeps them: {copy?.Variables}");
            if (copy != null && copy != export) await Svc<DataStore>().DeleteForGoodAsync(copy);
            await page.LoadAsync();

            // ----- the file written again; read again as the view opens -----
            File.AppendAllText(f.ExportScript, "$later = $env:MADEUP_LATER\n");
            page.SelectedFilter = page.EnvironmentFilter;
            await Until(() => page.ScriptNeedRows.FirstOrDefault()?.Needs.Count == 5);
            Check(log, page.Selected == null && page.ScriptNeedRows.Count == 1 && page.ScriptNeedRows[0].Needs.Count == 5 && page.ScriptNeedRows[0].Needs[^1].Name == "MADEUP_LATER",
                $"opened again: the file read again (written since): {page.ScriptNeedRows.FirstOrDefault()?.Needs.Count} — {page.ScriptNeedRows.FirstOrDefault()?.Summary}");
        }
        finally
        {
            EnvironmentInfo.ForTests = null;
            Environment.SetEnvironmentVariable(EnvSessionVar200, null);
        }
    }

    private static async Task EnvLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var (page, _, export) = await EnvPage200Async(vm, dir);
            page.WhichCommand = "mutool";
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "software-environment.png"));
            Check(log, page.WhichRows.Count == 3, $"the look: {page.EnvironmentCaption}");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "software-environment-dark.png"));
            settings.Theme = theme;
            page.OpenScriptNeedsCommand.Execute(page.ScriptNeedRows.FirstOrDefault());
            await Task.Delay(900);
            // the entry's panel scrolled to them (below Run with)
            FindVisuals<System.Windows.Controls.TextBlock>(window).LastOrDefault(t => t.IsVisible && t.Text.StartsWith("SATCHEL_TEST_DATA_DIR —", StringComparison.Ordinal))?.BringIntoView();
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "software-script-variables.png"));
            Check(log, page.Selected == export && page.SelectedVariables.Count == 3, "a script's variables in its entry");
        }
        finally
        {
            settings.Theme = theme;
            EnvironmentInfo.ForTests = null;
            Environment.SetEnvironmentVariable(EnvSessionVar200, null);
        }
    }
}
#endif
