#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.EntityFrameworkCore;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.Services.Import;
using Satchel.Services.Sheets;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// Version 1.5.17 checks, cheat sheets: <c>--debug-v1517-test &lt;dir&gt;</c> (<c>--debug-v1517-only part,part</c>; <c>--debug-v1517-sheet
/// &lt;file&gt;</c> = a real sheet to import). What a line of text is read as, every kind of file, the import dialog, undo, updating,
/// pasting, dropping, the drawn sheet (mouse, keyboard, search, scrolling, themes), files out and in again, speed. Made-up content;
/// the clipboard is never touched.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly List<string> _copied1517 = [];

    private static async Task V1517TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        Calm1517();
        window.WindowState = WindowState.Normal;
        window.Width = 1700;
        window.Height = 1050;
        await Task.Delay(700);
        SimMouse.Prepare(window);
        SecureClipboard.Catcher = _copied1517.Add;
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Lines", () => { Lines1517Test(log); return Task.CompletedTask; }),
                         ("Reading files", () => { Reading1517(log, dir); return Task.CompletedTask; }),
                         ("Import", () => Import1517Async(vm, dir, log)),
                         ("Update and add", () => Update1517Async(vm, dir, log)),
                         ("Paste", () => Paste1517Async(vm, log)),
                         ("Drop", () => Drop1517Async(window, vm, dir, log)),
                         ("Board", () => Board1517Async(window, vm, dir, log)),
                         ("Search", () => Search1517Async(window, vm, dir, log)),
                         ("Edit", () => Edit1517Async(window, vm, log)),
                         ("Files out", () => Out1517Async(vm, dir, log)),
                         ("Real sheet", () => Real1517Async(window, vm, dir, log)),
                         ("Look and privacy", () => Privacy1517Async(vm, log)),
                         ("Themes and sizes", () => Themes1517Async(window, vm, dir, log)),
                         ("Speed", () => Speed1517Async(window, vm, log)),
                     })
            {
                if (Arg1517("--debug-v1517-only") is { } only && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
                await Task.Delay(300);
                File.WriteAllText(Path.Combine(dir, "v1517.txt"), log.ToString());
            }
        }
        finally { SecureClipboard.Catcher = null; }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1517.txt"), log.ToString());
    }

    /// <summary>No sheets but the ones a part makes, and the page on them.</summary>
    private static async Task<CheatSheetsViewModel> FreshCheats1517Async(MainWindowViewModel vm, params CheatSheet[] sheets)
    {
        vm.Shell!.NavigateTo("Clock");
        await Task.Delay(300);
        await vm.Shell.ForgetPageAsync("Cheats");
        await Svc<DataStore>().RunAsync(db => { db.CheatSheets.IgnoreQueryFilters().ExecuteDelete(); });
        int order = 0;
        foreach (var s in sheets) { s.SortOrder = order++; await Svc<DataStore>().AddAsync(s); }
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        var page = await Cheats1517Async(vm);
        page.Search = "";
        page.SearchAll = false;
        return page;
    }

    private static List<CheatSheet> DbSheets1517() => Svc<DataStore>().Run(db => db.CheatSheets.IgnoreQueryFilters().OrderBy(s => s.SortOrder).ToList());
    private static ToastViewModel? Undo1517() => Svc<ToastService>().Toasts.LastOrDefault(t => t.ActionText == "Undo" && !t.IsClosing);

    private static string Kinds1517(string text) => string.Join(" · ", CheatSheetParser.Parse(text).SelectMany(s => s.Rows).Select(r => r.Kind + ":" + r.Left));
    private static string Row1517(string line) => CheatSheetParser.ParseRow(line) is var r ? $"{r.Kind}[{r.Left}]{r.Right}" : "";
    private static string Caps1517(string keys) => string.Join(" ", CheatSheetParser.SplitKeys(keys).Select(k => k.IsSeparator ? $"({k.Text})" : k.Text));

    // ===== what a line is =====

    private static void Lines1517Test(StringBuilder log)
    {
        void Is(string line, string want) { var got = Row1517(line); Check(log, got == want, $"“{line}” → {got}{(got == want ? "" : $" — wanted {want}")}"); }
        void Keys(string text, string want) { var got = CheatSheetParser.LooksLikeKeys(text) ? Caps1517(text) : "not keys"; Check(log, got == want, $"keys “{text}” → {got}{(got == want ? "" : $" — wanted {want}")}"); }
        // a lone backtick is a key, not the beginning of code (two rows of 1.4.4–1.5.16 were drawn as one block because of it)
        Is("Ctrl+` or Ctrl+\\ | Collapse the sidebar", "Keys[Ctrl+` or Ctrl+\\]Collapse the sidebar");
        Is("Ctrl+` | Terminal", "Keys[Ctrl+`]Terminal");
        Is("Ctrl+` or Alt+` | Two `of them` here", "Keys[Ctrl+` or Alt+`]Two `of them` here");
        Is("`a | b` | A pipe", "Command[a | b]A pipe");
        Is("`Ctrl+C` | Code because it says so", "Command[Ctrl+C]Code because it says so");
        Is("`` !`git status` `` | Output", "Command[!`git status`]Output");
        Is("`    indented` | Kept", "Command[    indented]Kept");
        Is("git status | What changed", "Command[git status]What changed");
        Is("git add .", "Command[git add .]");
        Is("Find in files | Everywhere", "Term[Find in files]Everywhere");
        Is("find . -name x | Files called x", "Command[find . -name x]Files called x");
        Is("CLAUDE.md | Instructions", "Command[CLAUDE.md]Instructions");
        Is("Node.js | A runtime", "Term[Node.js]A runtime");
        Is("SOME_API_KEY | The key", "Command[SOME_API_KEY]The key");
        Is("--model opus | The model", "Command[--model opus]The model");
        Is("C:\\Windows | A folder", "Command[C:\\Windows]A folder");
        Is("<br> | A line break", "Command[<br>]A line break");
        Is("Get-ChildItem -Recurse | Files", "Command[Get-ChildItem -Recurse]Files");
        Is("=SUM(A1:A9) | A sum", "Command[=SUM(A1:A9)]A sum");
        Is("Market order | Buy now", "Term[Market order]Buy now");
        Is("> A note | with a bar", "Note[A note | with a bar]");
        Is("Just a sentence with `code` in it", "Note[Just a sentence with `code` in it]");
        Is("Tab\tbetween", "Keys[Tab]between");
        Is("Esc |", "Keys[Esc]");
        Keys("Ctrl+Shift+P", "Ctrl (+) Shift (+) P");
        Keys("ctrl+k ctrl+s", "Ctrl (+) k Ctrl (+) s");
        Keys("Ctrl + Shift + O", "Ctrl (+) Shift (+) O");
        Keys("Ctrl + -", "Ctrl (+) -");
        Keys("Ctrl++", "Ctrl (+) +");
        Keys("Ctrl+P/Ctrl+N", "Ctrl (+) P (/) Ctrl (+) N");
        Keys("q, Ctrl+C, Esc", "q (,) Ctrl (+) C (,) Esc");
        Keys("Ctrl+click · Shift+click", "Ctrl (+) Click (·) Shift (+) Click");
        Keys("Ctrl-C", "Ctrl (+) C");
        Keys("Shift-Tab", "Shift (+) Tab");
        Keys("⌘⇧P", "⌘ ⇧ P");
        Keys("Ctrl+,", "Ctrl (+) ,");
        Keys("Alt+/", "Alt (+) /");
        Keys("Esc Esc", "Esc Esc");
        Keys("\\ + Enter", "\\ (+) Enter");
        Keys("F5", "F5");
        Keys("Delete the line", "not keys");
        Keys("and/or", "not keys");
        // single letters beside keys are keys; a list of terms stays terms
        var mail = Kinds1517(Lines1517("# Mail", "R | Reply", "J / K | Next", "Ctrl+Enter | Send", "Archive | A folder"));
        Check(log, mail == "Keys:R · Keys:J / K · Keys:Ctrl+Enter · Term:Archive", $"letters beside keys: {mail}");
        var vim = Kinds1517(Lines1517("# Motions", "h | left", "j | down", "k | up", "l | right", "gg | top"));
        Check(log, vim == "Keys:h · Keys:j · Keys:k · Keys:l · Term:gg", $"mostly single letters: {vim}");
        var few = Kinds1517(Lines1517("# Grades", "A | Very good", "B | Good", "Fail | Again"));
        Check(log, few == "Term:A · Term:B · Term:Fail", $"a few letters among words stay words: {few}");
        // `code` and **bold** in the words
        var (text, spans) = CheatInline.Read("press `Tab` or **hold** it");
        Check(log, text == "press Tab or hold it" && string.Join(",", spans.Select(s => $"{text.Substring(s.Start, s.Length)}:{s.IsCode}")) == "Tab:True,hold:False", $"`code` and **bold**: “{text}” with {spans.Count} stretches");
        var (lone, none) = CheatInline.Read("Ctrl+` or Alt+`, and 2 ** 3");
        Check(log, lone == "Ctrl+` or Alt+`, and 2 ** 3" && none.Count == 0, $"lone backticks and stars stay: “{lone}”");
        Check(log, CheatSheetParser.Matches(CheatSheetParser.ParseRow("x | the `git status` command"), "", ["git status"]), "a search finds words across the marks");
        // an edit keeps the rows it didn't touch
        var before = CheatSheetParser.Parse("# A\nCtrl+A | All\nCtrl+B | Bold\n").SelectMany(s => s.Rows).ToList();
        var after = CheatSheetParser.Parse("# A\nCtrl+A | All\nCtrl+B | Bold text\nCtrl+C | Copy\n").SelectMany(s => s.Rows).ToList();
        Check(log, ReferenceEquals(before[0], after[0]) && !ReferenceEquals(before[1], after[1]) && after.Count == 3, "an unchanged line is the same row again");
        // a line written and read again
        foreach (var (left, right, code) in new[] { ("# heading", "Markdown", true), ("> quote", "Markdown", true), ("a | b", "A pipe", false), ("a`b", "A tick", true), ("end", "Closes", true), ("return", "", true), ("Ctrl+S", "Save", false), ("A term", "What it means", false), ("| x |", "A row", true) })
        {
            var r = CheatSheetParser.ParseRow(CheatSheetParser.ToLine(left, right, code));
            Check(log, r.Left == left && r.Right == right && (!code || r.IsCommand || r.IsKeys), $"“{left}” written as {CheatSheetParser.ToLine(left, right, code)} reads as {r.Kind} “{r.Left}”");
        }
        // the ready-made sheets and Satchel's own
        foreach (var t in CheatSheetTemplates.All)
        {
            var rows = CheatSheetParser.Parse(t.Content).SelectMany(s => s.Rows).ToList();
            var bad = rows.Where(r => !r.IsNote && r.Right.Length == 0).ToList();
            Check(log, rows.Count >= 15 && bad.Count == 0, $"“{t.Title}”: {rows.Count} rows{(bad.Count == 0 ? "" : ", without words: " + string.Join(" / ", bad.Select(b => b.Left)))}");
        }
        var satchel = CheatSheetParser.Parse(CheatSheetParser.FromShortcuts(Shortcuts.All));
        var odd = satchel.SelectMany(s => s.Rows).Where(r => r.IsCommand || r.Right.Length == 0).Select(r => r.Left).ToList();
        Check(log, satchel.Any(s => s.Title == "Cheat sheets") && odd.All(o => o.StartsWith("= then", StringComparison.Ordinal)), $"Satchel's own keys: {satchel.Sum(s => s.Rows.Count)} rows, none drawn as code by mistake ({string.Join(", ", odd)})");
    }

    // ===== every kind of file =====

    private static CheatDraft Read1517(string name, string text) => CheatSheetImport.Read(Encoding.UTF8.GetBytes(text), name);

    private static string Flat1517(CheatDraft d) => d.Content.Trim().Replace("\n\n", "\n").Replace("\n", " / ");

    private static void Reading1517(StringBuilder log, string dir)
    {
        void Reads(string what, string name, string text, string title, string kind, string content)
        {
            CheatDraft d;
            try { d = Read1517(name, text); }
            catch (Exception ex) { Check(log, false, $"{what}: {ex.GetType().Name} {ex.Message}"); return; }
            var got = Flat1517(d);
            bool ok = d.Title == title && d.Kind == kind && got == content;
            Check(log, ok, $"{what}: “{d.Title}”, {d.Kind}, {d.Sections} sections, {d.Rows} rows" + (ok ? "" : $"\n         got:    {got}\n         wanted: {content} (“{title}”, {kind})"));
        }
        void Refuses(string what, string name, byte[] bytes, string words)
        {
            try { var d = CheatSheetImport.Read(bytes, name); Check(log, false, $"{what}: read as {d.Kind}, {d.Rows} rows"); }
            catch (InvalidDataException ex) { Check(log, ex.Message.Contains(words, StringComparison.OrdinalIgnoreCase), $"{what}: “{ex.Message}”"); }
        }

        Reads("Satchel's format with its block", "tide.md", Lines1517("---", "title: \"Tide: pool\"", "description: Made-up keys", "icon: keyboard", "colour: amber", "columns: 4", "tags: [sea, made up]", "---", "", "# Moving", "Ctrl+← / Ctrl+→ | The pool before / after", "> At low tide"),
            "Tide: pool", "Satchel's format", "# Moving / Ctrl+← / Ctrl+→ | The pool before / after / > At low tide");
        var front = Read1517("tide.md", Lines1517("---", "title: Tide", "icon: Keyboard", "color: amber", "columns: 4", "tags: [sea, made up]", "---", "# A", "Ctrl+A | All"));
        Check(log, front is { Color: "amber", Columns: 4, Tags: "sea, made up" } && front.Icon == Glyphs.Keyboard, $"its block: colour {front.Color}, {front.Columns} columns, tags {front.Tags}, icon {(front.Icon == Glyphs.Keyboard ? "keyboard" : "?")}");
        Reads("a name over the sections", "x.md", Lines1517("# Tide pool", "> Made-up keys", "## Moving", "Ctrl+L | Left"), "Tide pool", "Satchel's format", "## Moving / Ctrl+L | Left");
        Reads("an AI's answer", "answer.md", Lines1517("# Lantern CLI Cheat Sheet", "", "A quick reference.", "", "## Basics", "", "- `lantern init` – create one", "- `lantern light <name>`: light it", "- **Wick**: the part that burns", "- Keep it dry", "", "## Keys", "", "| Shortcut | Action |",
                "|---|---|", "| `Ctrl+L` | Light / put out |", "| <kbd>Alt</kbd>+<kbd>F4</kbd> | Leave |", "", "```bash", "# Show every lantern", "lantern ls --all", "", "lantern trim --by 3mm   # cut the wick", "lantern run \\", "  --oil whale", "```"),
            "Lantern CLI", "Markdown", "# Basics / `lantern init` | create one / `lantern light <name>` | light it / Wick | the part that burns / > Keep it dry / # Keys / Ctrl+L | Light / put out / Alt+F4 | Leave / lantern ls --all | Show every lantern / lantern trim --by 3mm | cut the wick / lantern run --oil whale");
        Reads("tables without a header", "drift.md", Lines1517("## Options", "", "| `-a` | All |", "| --- | --- |", "| `-b, --both` | Both \\| of them |", "", "## Keys", "", "| `g` | Top |", "| `G` | Bottom |"), "Drift", "Markdown", "# Options / -a | All / -b, --both | Both | of them / # Keys / `g` | Top / `G` | Bottom");
        Reads("a rule of single dashes", "dash.md", Lines1517("## Flags", "", "| To load | Use |", "| - | - |", "| Settings | `--settings <file>` |", "| [A plugin](https://example.org/plugins) | `--plugin <dir>` |", "", "## Keys", "", "| Key | What |", "|:-|:-:|", "| `Ctrl+K` | Find |"), "Dash", "Markdown", "# Flags / --settings <file> | Settings / --plugin <dir> | A plugin / # Keys / Ctrl+K | Find");
        Reads("columns for each system", "os.md", Lines1517("| Action | Windows / Linux | macOS |", "|---|---|---|", "| Copy | Ctrl+C | Cmd+C |", "| Help | F1 | F1 |"), "Os", "Markdown", "Ctrl+C | Copy (Mac: Cmd+C) / F1 | Help");
        Reads("the keys in the second column", "second.md", Lines1517("## Copying", "", "| What | Press |", "|---|---|", "| Copy | Ctrl+C |", "| Paste | Ctrl+V |"), "Copying", "Markdown", "Ctrl+C | Copy / Ctrl+V | Paste");
        Reads("lists inside lists", "nested.md", Lines1517("# Tools", "## Navigation", "- Words", "  - `w` next word", "  - `b` word before", "- `G` end of file", "", "## Contents", "- [Tools](#tools)"), "Tools", "Markdown", "# Navigation / `G` | end of file / # Navigation · Words / `w` | next word / `b` | word before");
        Reads("words that are keys too", "ruby.md", Lines1517("## Words", "- `end`: closes a block", "- `return`: gives a value back", "- `Tab`: the key"), "Words", "Markdown", "`end` | closes a block / `return` | gives a value back / Tab | the key");
        Reads("code that isn't a command", "py.md", Lines1517("## Loops", "", "```python", "for x in items:", "    work(x)", "```"), "Loops", "Markdown", "`for x in items:` / `    work(x)`");
        Reads("a table with sections", "keys.csv", "Section,Shortcut,Description\nFiles,Ctrl+O,Open\nFiles,Ctrl+S,\"Save it, with notes\"\nView,F11,Full screen\n", "Keys", "a table", "# Files / Ctrl+O | Open / Ctrl+S | Save it, with notes / # View / F11 | Full screen");
        Reads("a Bulgarian table", "bg.csv", "Раздел;Клавиши;Действие\nФайл;Ctrl+O;Отваря\n;Ctrl+S;Запазва\nИзглед;F11;Цял екран\n", "Bg", "a table", "# Файл / Ctrl+O | Отваря / Ctrl+S | Запазва / # Изглед / F11 | Цял екран");
        Reads("columns with tabs", "t.tsv", "Ctrl+C\tCopy\nCtrl+V\tPaste\n", "T", "a table", "Ctrl+C | Copy / Ctrl+V | Paste");
        Reads("formulas with examples", "f.csv", "Formula,What it does,Example\n=SUM(range),Adds,=SUM(A1:A9)\n=TODAY(),Today,\n", "F", "a table", "=SUM(range) | Adds — e.g. =SUM(A1:A9) / =TODAY() | Today");
        Reads("JSON objects", "o.json", "[{\"section\":\"Boat\",\"key\":\"Ctrl+B\",\"description\":\"Row\"},{\"section\":\"Shore\",\"key\":\"Ctrl+S\",\"description\":\"Land\"}]", "O", "JSON", "# Boat / Ctrl+B | Row / # Shore / Ctrl+S | Land");
        Reads("JSON with sections", "g.json", "{\"title\":\"Gull tool\",\"sections\":[{\"title\":\"Flying\",\"rows\":[{\"command\":\"gull fly\",\"what\":\"Take off\"},[\"Ctrl+F\",\"Fish\"]]}]}", "Gull tool", "JSON", "# Flying / gull fly | Take off / Ctrl+F | Fish");
        Reads("JSON as a map", "m.json", "{\"Harbour\":{\"Ctrl+1\":\"North\"},\"Weather\":{\"fog\":{\"description\":\"Stay in\"}}}", "M", "JSON", "# Harbour / Ctrl+1 | North / # Weather / fog | Stay in");
        Reads("JSON with a map of sections", "s.json", "{\"name\":\"Tide\",\"sections\":{\"Moving\":{\"Ctrl+1\":\"North\"},\"Looking\":[{\"key\":\"F5\",\"action\":\"Look\"}]}}", "Tide", "JSON", "# Moving / Ctrl+1 | North / # Looking / F5 | Look");
        Reads("a README that begins with a picture", "README.md", Lines1517("<p align=\"center\"><img src=\"x.png\"></p>", "", "<h1 align=\"center\">Drift</h1>", "", "## Keys", "", "| Key | What |", "|---|---|", "| `Ctrl+D` | Drift |", "", "<details><summary>More</summary>", "", "- `drift off`: stop", "", "</details>"),
            "Drift", "Markdown", "# Keys / Ctrl+D | Drift / # Keys · More / `drift off` | stop");
        Reads("a table inside a list", "inlist.md", Lines1517("## Sails", "", "- Up and down:", "", "  | `Ctrl+U` | Up |", "  | `Ctrl+D` | Down |", "", "- `sail trim`: tidy"), "Sails", "Markdown", "`sail trim` | tidy / # Up and down / Ctrl+U | Up / Ctrl+D | Down");
        Reads("a tldr page", "lantern.md", Lines1517("# lantern", "", "> Look after made-up lanterns.", "> Often used with `reef`.", "> More information: <https://example.org/lantern>.", "", "- [l]ist every lantern:", "", "`lantern ls {{[-a|--all]}}`", "", "- Light one and keep the log in a [f]ile:", "", "`lantern light {{name}} -f {{path/to/log}}`", "", "- Put one out:", "", "`lantern out {{3}}`"),
            "lantern", "Markdown", "> More information: https://example.org/lantern. / lantern ls --all | List every lantern / `lantern light <name> -f <path/to/log>` | Light one and keep the log in a file / `lantern out <3>` | Put one out");
        Reads("commands under comments", "lantern.txt", Lines1517("# To list every lantern:", "lantern ls --all", "", "# Light one", "lantern light <name> | tee log", "", "# Put one out", "# (it stays warm for a while)", "lantern out 3", "", "# Add everything here", "lantern add ."),
            "Lantern", "commands with comments", "lantern ls --all | List every lantern / `lantern light <name> | tee log` | Light one / `lantern out 3` | Put one out (it stays warm for a while) / `lantern add .` | Add everything here");
        Reads("the same the way navi keeps them", "x.cheat", Lines1517("% lantern, made up", "; a remark", "", "# Light one", "lantern light <name>", "", "# Put one out", "lantern out <name>", "", "$ name: lantern ls | cut -f1"), "lantern", "commands with comments", "`lantern light <name>` | Light one / `lantern out <name>` | Put one out");
        Reads("sections with one line each stay sections", "two.txt", Lines1517("# Moving", "Ctrl+1 | North", "", "# Looking", "F5 | Look"), "Two", "Satchel's format", "# Moving / Ctrl+1 | North / # Looking / F5 | Look");
        Refuses("headings with a sentence each", "prose2.md", Encoding.UTF8.GetBytes(Lines1517("# The harbour", "It is quiet there.", "", "# The pier", "Nobody goes there in winter.")), "Nothing in it looks like");
        Reads("words before one command", "lead.md", Lines1517("# Lantern", "", "Made-up lanterns for a made-up coast.", "", "## Using it", "", "Install it with:", "", "```bash", "lantern install", "```", "", "To list every lantern, run the following command:", "", "```", "$ lantern ls --all", "3 lanterns", "```", "", "Use this command to put one out:", "", "    lantern out 3",
                "", "Some commands that belong together:", "", "```sh", "lantern trim", "lantern fill", "```", "", "It rains a lot there. Nobody minds.", "", "```sh", "lantern dry", "```"),
            "Lantern", "Markdown", "# Using it / `lantern install` | Install it / lantern ls --all | List every lantern / `lantern out 3` | Put one out / > Some commands that belong together: / `lantern trim` / `lantern fill` / > It rains a lot there. Nobody minds. / `lantern dry`");
        Reads("steps with a command each", "steps.md", Lines1517("# Reef setup", "", "## Steps", "", "1. Get the charts:", "   ```bash", "   reef pull charts", "   ```", "2. Build them", "", "   ```bash", "   reef build \\", "     --fast", "   ```", "3. Do two things:", "   ```bash", "   reef one", "   reef two   # the second", "   ```", "4. `reef go`: off we go"),
            "Reef setup", "Markdown", "# Steps / `reef pull charts` | Get the charts / reef build --fast | Build them / `reef go` | off we go / # Steps · Do two things / `reef one` / `reef two` | the second");
        Reads("the same on a web page", "lead.html", "<html><body><h1>Lantern</h1><h2>Using it</h2><p>To list every lantern, run:</p><pre>lantern ls --all</pre><ol><li><p>Get the charts:</p><pre>reef pull charts</pre></li><li>Keys there<table><tr><td>Ctrl+U</td><td>Up</td></tr><tr><td>Ctrl+D</td><td>Down</td></tr></table></li></ol></body></html>",
            "Lantern", "a web page", "# Using it / lantern ls --all | List every lantern / `reef pull charts` | Get the charts / # Using it · Keys there / Ctrl+U | Up / Ctrl+D | Down");
        Reads("an editor's key bindings", "kb.json", "// mine\n[ { \"key\": \"ctrl+k ctrl+w\", \"command\": \"closeAll\", \"when\": \"editorFocus\" }, ]", "Kb", "JSON", "ctrl+k ctrl+w | closeAll — when editorFocus");
        Reads("a saved web page", "page.html", "<!DOCTYPE html><html><head><title>Anchor Cheat Sheet | Some site</title><style>td{}</style><script>var x='<table>';</script></head><body><nav><ul><li>Home</li></ul></nav><main><h1>Anchor</h1><h2>Drop &amp; lift</h2>"
              + "<table><tr><th>Key</th><th>What</th></tr><tr><td><kbd>Ctrl</kbd> + <kbd>D</kbd></td><td>Drop <b>it</b></td></tr><tr><td><kbd>F2</kbd></td><td>Lift</td></tr></table><h2>Commands</h2><ul><li><code>anchor drop</code> &ndash; drops it<ul><li><code>--rusty</code>: an old one</li></ul></li></ul>"
              + "<dl><dt>Fluke</dt><dd>Digs in</dd></dl><pre><code class=\"language-bash\"># clean it\nanchor scrub\n</code></pre></main><footer>x</footer></body></html>",
            "Anchor", "a web page", "# Drop & lift / Ctrl + D | Drop **it** / F2 | Lift / # Commands / `anchor drop` | drops it / --rusty | an old one / Fluke | Digs in / `anchor scrub` | clean it");
        Reads("plain text", "harbour.txt", Lines1517("HARBOUR KEYS", "============", "", "Moving", "------", "Ctrl+Left     one pier left", "PgUp          up the hill", "", "[Boats]", "row      - slowly", "Words:", "bollard: what you tie to"),
            "Harbour keys", "text", "# Moving / Ctrl+Left | one pier left / PgUp | up the hill / # Boats / row | slowly / # Words / bollard | what you tie to");
        var wide = CheatSheetImport.Read(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("# Wide\nCtrl+W | Close\n")).ToArray(), "wide.txt");
        Check(log, wide.Rows == 1 && wide.Content.Contains("Ctrl+W | Close"), $"UTF-16: {wide.Rows} row");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var old = CheatSheetImport.Read(Encoding.GetEncoding(1251).GetBytes("# Клавиши\nCtrl+С | Копира избраното\nCtrl+V | Поставя го\n"), "стар.txt");
        Check(log, old.Content.Contains("Копира избраното"), "an old Cyrillic file reads right");
        // a workbook
        var book = Workbook.New("Keys");
        string[][] cells = [["Category", "Key", "Description"], ["Files", "Ctrl+O", "Open a chart"], ["Files", "Ctrl+S", "Save"], ["View", "F11", "Full screen"]];
        for (int r = 0; r < cells.Length; r++)
            for (int c = 0; c < 3; c++) book.SetRaw(book.Sheets[0], r, c, cells[r][c]);
        book.Recalculate();
        var xlsx = CheatSheetImport.Read(SpreadsheetIO.WriteXlsx(book), "chart keys.xlsx");
        Check(log, xlsx is { Title: "Chart keys", Kind: "a spreadsheet", Rows: 3, Sections: 2 } && Flat1517(xlsx) == "# Files / Ctrl+O | Open a chart / Ctrl+S | Save / # View / F11 | Full screen", $"a workbook: {Flat1517(xlsx)}");
        // text between the rows
        var prose = "## Trim\n\n`lantern trim` cuts the wick.\n\nA long wick smokes, so trim it before you light the lamp.\n\n- `lantern out`: put it out\n";
        var kept = CheatSheetImport.Read(Encoding.UTF8.GetBytes(prose), "p.md");
        var left = CheatSheetImport.Read(Encoding.UTF8.GetBytes(prose), "p.md", keepText: false);
        Check(log, kept.TextLines > 0 && kept.Content.Contains("> A long wick") && !left.Content.Contains("A long wick") && left.Rows == kept.Rows, $"the text between the rows is kept or left out ({kept.TextLines} lines)");
        Refuses("an empty file", "e.md", [], "empty");
        Refuses("blank lines", "b.md", Encoding.UTF8.GetBytes("\n  \n"), "nothing in it");
        Refuses("only its block", "f.md", Encoding.UTF8.GetBytes("---\ntitle: X\n---\n"), "no rows");
        Refuses("a letter", "l.txt", Encoding.UTF8.GetBytes("Dear harbour master,\nnothing here is a sheet.\n"), "cheat sheet");
        Refuses("a PDF", "x.pdf", Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n"), "PDF");
        Refuses("not text", "x.md", Enumerable.Repeat((byte)0, 400).ToArray(), "");
        Refuses("broken JSON", "x.json", Encoding.UTF8.GetBytes("{ \"a\": "), "JSON");
        foreach (var (title, want) in new[] { ("Vim Cheat Sheet", "Vim"), ("The Ultimate Git Cheatsheet", "The Ultimate Git"), ("Cheat sheet: Docker", "Docker"), ("Cheat Sheet", "Cheat Sheet"), ("Bash quick reference", "Bash") })
            Check(log, CheatSheetImport.ShortTitle(title) == want, $"“{title}” is called “{CheatSheetImport.ShortTitle(title)}”");
        Check(log, Read1517("git tricks.md", "# A\ngit tide | x\n").Icon == Glyphs.Code && Read1517("my git.md", "# A\ngit tide | x\n").Color == "orange", "a sheet about Git looks like the ready-made one");
        Check(log, Palettes.Tags.Any(t => t.Key == CheatSheetImport.ColorFor("Anything")) && CheatSheetImport.ColorFor("Anything") == CheatSheetImport.ColorFor("anything"), "others get a colour of their own");
        Check(log, Read1517("small.md", "# A\nCtrl+A | All\n").Columns == 2 && Read1517("long.md", "# A\n" + string.Concat(Enumerable.Range(0, 200).Select(i => $"tide {i} | x {i}\n").Select(l => "`" + l.Replace(" | ", "` | ")))).Columns == 4, "more columns on paper for a longer sheet");
        // thousands of lines
        var sb = new StringBuilder("## Big\n\n| Key | What |\n|---|---|\n");
        for (int i = 0; i < 6000; i++) sb.Append($"| `tide {i}` | Number {i} |\n");
        var clock = Stopwatch.StartNew();
        var big = Read1517("big.md", sb.ToString());
        Check(log, big.Rows == CheatSheetImport.MaxRows && big.Notes.Count > 0, $"6,000 rows: {big.Rows} read in {clock.ElapsedMilliseconds} ms — {string.Join(" ", big.Notes)}");
        _ = dir;
    }

    // ===== importing =====

    private static string WriteFile1517(string dir, string name, string text)
    {
        var folder = Path.Combine(dir, "files");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }

    private const string Lantern1517 = "---\ntitle: Lantern\ncolor: rose\nicon: lightbulb\n---\n\nCtrl+L | Light / put out\nCtrl+O | Add oil\n";

    private static async Task Import1517Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await FreshCheats1517Async(vm);
        var path = WriteFile1517(dir, "lantern.md", Lantern1517);
        _ = page.ImportFilesAsync([path]);
        var d = await ImportDialog1517Async();
        Check(log, !d.HasSeveral && d.Selected is { Title: "Lantern", Color: "rose", IsReady: true } i && i.Target?.Kind == CheatTargetKind.New && i.Preview.Sum(s => s.Rows.Count) == 2, $"the dialog: {d.Heading}, “{d.Selected?.Title}”, {d.Selected?.CountText}");
        Check(log, d.ImportLabel == "Import" && d.CanImport, $"its button: {d.ImportLabel}");
        d.Selected!.Title = "";
        Check(log, !d.CanImport && !d.ImportCommand.CanExecute(null), "no name: nothing to import yet");
        d.Selected.Title = "Lantern of mine";
        d.SetColorCommand.Execute("sky");
        Check(log, DbSheets1517().Count == 0, "nothing is stored before it's confirmed");
        d.ImportCommand.Execute(null);
        await Until(() => page.Selected?.Title == "Lantern of mine" && Undo1517() != null);
        var db = DbSheets1517();
        Check(log, db.Count == 1 && db[0] is { Title: "Lantern of mine", Color: "sky", Source: "lantern.md" } s0 && s0.Icon == Glyphs.Lightbulb && page.Sections.Count == 1, $"imported: “{db.FirstOrDefault()?.Title}”, {db.FirstOrDefault()?.Color}, from {db.FirstOrDefault()?.Source}");
        Check(log, Undo1517()?.Message.Contains("2 rows") == true, $"it says so: {Undo1517()?.Message}");
        var raw = Svc<DataStore>().Run(x => x.Database.SqlQueryRaw<string>("SELECT Source AS Value FROM CheatSheets").ToList());
        Check(log, raw.Count == 1 && !raw[0].Contains("lantern", StringComparison.OrdinalIgnoreCase), "the file's name is stored encrypted");
        Undo1517()!.ActCommand.Execute(null);
        await Until(() => DbSheets1517().Count == 0 && page.Sheets.Count == 1);
        Check(log, DbSheets1517().Count == 0 && page.Sheets.Count == 1 && page.Selected == page.SatchelSheet, $"Undo takes it out again ({page.Sheets.Count - 1} of your own left)");

        // several: one untick, one that can't be read
        var csv = WriteFile1517(dir, "chart keys.csv", "Section,Shortcut,Description\nFiles,Ctrl+O,Open\nFiles,Ctrl+S,Save\nView,F11,Full screen\n");
        var json = WriteFile1517(dir, "gull.json", "{\"title\":\"Gull tool\",\"sections\":[{\"title\":\"Flying\",\"rows\":[{\"command\":\"gull fly\",\"what\":\"Take off\"}]}]}");
        var letter = WriteFile1517(dir, "letter.txt", "Dear harbour master,\nnothing here is a sheet.\n");
        _ = page.ImportFilesAsync([path, csv, json, letter]);
        d = await ImportDialog1517Async();
        Check(log, d.HasSeveral && d.Items.Count == 4 && d.Items.Count(x => x.IsOn) == 3 && d.Items[3] is { HasProblem: true, IsOn: false } && d.ImportLabel == "Import 3 sheets", $"four files: {string.Join(", ", d.Items.Select(x => x.ListTitle + " " + x.ListText))} — {d.ImportLabel}");
        d.Items[2].IsOn = false;
        Check(log, d.ImportLabel == "Import 2 sheets", $"one unticked: {d.ImportLabel}");
        d.PickCommand.Execute(d.Items[1]);
        Check(log, d.Selected == d.Items[1] && d.Selected.Preview.Count == 2, "clicking one shows it");
        {
            // more talk than rows: the talk stays out, unless it's asked for
            var talk = new StringBuilder("# Pier\n\n## Keys\n\n- `Ctrl+P`: the pier\n- `Ctrl+Q`: leave\n");
            for (int k = 1; k <= 12; k++) talk.Append("\nNobody has counted the planks for year ").Append(k).Append(".\n");
            var mostly = new CheatImportItem("pier.md", keep => CheatSheetImport.Read(Encoding.UTF8.GetBytes(talk.ToString()), "pier.md", keep), [], null);
            Check(log, mostly is { IsReady: true, KeepText: false, HasText: true } && mostly.Preview.Sum(s => s.Rows.Count) == 2, $"more talk than rows: left out ({mostly.TextLabel})");
            mostly.KeepText = true;
            Check(log, mostly.Preview.Sum(s => s.Rows.Count) == 14, "ticked: the talk comes as notes");
            mostly.KeepText = false;
            Check(log, mostly is { IsReady: true, HasText: true } && mostly.Preview.Sum(s => s.Rows.Count) == 2, "and goes again");
            var lists = new CheatImportItem("list.md", keep => CheatSheetImport.Read(Encoding.UTF8.GetBytes("# Rules\n\nThere are two of them.\n\nThey are old.\n\nVery old.\n\n- Keep it dry\n- Keep it lit\n"), "list.md", keep), [], null);
            lists.KeepText = false;
            Check(log, lists is { IsReady: true, HasText: true } && lists.Preview.Sum(s => s.Rows.Count) == 2, $"a list of notes without its text is still a sheet ({lists.Problem ?? "read"})");
        }
        for (int k = 0; k < 8; k++) { d.PickCommand.Execute(d.Items[k % 3]); await Task.Delay(120); }
        Check(log, d.Items.Take(3).All(x => x.Target?.Kind == CheatTargetKind.New), "where each goes stays chosen while looking at the others");
        d.ImportCommand.Execute(null);
        await Until(() => page.Sheets.Count == 3 && Undo1517()?.Message.Contains("2 sheets") == true);
        Check(log, string.Join(",", DbSheets1517().Select(s => s.Title)) == "Lantern,Chart keys" && page.Selected?.Title == "Chart keys", $"two in: {string.Join(", ", DbSheets1517().Select(s => s.Title))}");
        Undo1517()!.ActCommand.Execute(null);
        await Until(() => DbSheets1517().Count == 0);
        Check(log, DbSheets1517().Count == 0, "Undo takes both out");

        // thousands of rows: the preview shows the beginning
        var many = WriteFile1517(dir, "many.md", "# Many\n" + string.Concat(Enumerable.Range(0, 2000).Select(n => $"Ctrl+{(char)('A' + n % 26)} | Number {n}\n")));
        _ = page.ImportFilesAsync([many]);
        d = await ImportDialog1517Async();
        Check(log, d.Selected!.Draft!.Rows == 2000 && d.Selected.Preview.Sum(s => s.Rows.Count) == 500, $"2,000 rows: {d.Selected.CountText}; the preview has {d.Selected.Preview.Sum(s => s.Rows.Count)}");
        d.ImportCommand.Execute(null);
        await Until(() => page.Selected?.Source == "many.md");
        Check(log, page.Sections.Sum(s => s.Rows.Count) == 2000, "all of them are imported");
        await Task.Delay(500);
        // one card of 2,000 rows: only those near what's seen are drawn, and the rest as they come into sight
        Controls.CheatBoard.Cost = default;
        var window = (MainWindow)Application.Current.MainWindow;
        var clock2 = Stopwatch.StartNew();
        page.OpenCommand.Execute(page.SatchelSheet);
        await Frame150(window);
        page.OpenCommand.Execute(page.Sheets.First(s => s.Source == "many.md"));
        await Frame150(window);
        Check(log, Board1517(window).RealizedCount == 1 && Controls.CheatBoard.Cost.Draw < 120, $"one card of 2,000 rows: opened again in {clock2.ElapsedMilliseconds} ms, {Controls.CheatBoard.Cost.Draw:0} ms of it drawing");
        var scroll = FindVisuals<ScrollViewer>(window).First(s => s.Name == "SheetScroll");
        scroll.ScrollToEnd();
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "many-end.png"));
        Check(log, HasColor1517(window, Board1517(window), ((SolidColorBrush)window.FindResource("StrokeStrongBrush")).Color), $"its end is drawn too ({scroll.VerticalOffset:0} px down)");
        await Until(() => Undo1517()?.Message.Contains("many", StringComparison.OrdinalIgnoreCase) == true);
        Undo1517()!.ActCommand.Execute(null);
        await Until(() => DbSheets1517().Count == 0);

        // cancelled, and nothing readable
        _ = page.ImportFilesAsync([path]);
        d = await ImportDialog1517Async();
        d.Cancel();
        await Task.Delay(400);
        Check(log, DbSheets1517().Count == 0, "cancelled: nothing stored");
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        await page.ImportFilesAsync([letter]);
        Check(log, !Svc<DialogService>().Dialogs.Any(x => !x.IsClosing) && Svc<ToastService>().Toasts.Any(t => t.Kind == ToastKind.Warning && t.Message.StartsWith("letter.txt")), $"a file that can't be read: {Svc<ToastService>().Toasts.LastOrDefault()?.Message}");
        await page.ImportFilesAsync([Path.Combine(dir, "files", "gone.md")]);
        Check(log, Svc<ToastService>().Toasts.LastOrDefault()?.Message.Contains("isn't there") == true, $"a file that's gone: {Svc<ToastService>().Toasts.LastOrDefault()?.Message}");

        // a file another program has open
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            _ = page.ImportFilesAsync([path]);
            d = await ImportDialog1517Async();
            Check(log, d.Selected?.IsReady == true, "a file that's open in another program can still be read");
            d.Cancel();
        }
        // the text between the rows
        var md = WriteFile1517(dir, "wick.md", "## Trim\n\n- `lantern trim`: cuts the wick\n\nA long wick smokes, so trim it before lighting.\n");
        _ = page.ImportFilesAsync([md]);
        d = await ImportDialog1517Async();
        int with = d.Selected!.Preview.Sum(s => s.Rows.Count);
        d.Selected.KeepText = false;
        Check(log, d.Selected.HasText && with == 2 && d.Selected.Preview.Sum(s => s.Rows.Count) == 1, $"{d.Selected.TextLabel}: {with} lines with it, {d.Selected.Preview.Sum(s => s.Rows.Count)} without");
        d.Cancel();
        await Task.Delay(300);
        // from the palette, with the page never opened
        vm.Shell!.NavigateTo("Clock");
        await Task.Delay(400);
        await vm.Shell.ForgetPageAsync("Cheats");
        vm.Shell.NavigateTo("Cheats", "paste");
        d = await ImportDialog1517Async();
        Check(log, d.IsPaste, "“Paste a cheat sheet” in the search palette opens the dialog");
        d.Cancel();
        await Task.Delay(300);
    }

    private static async Task Update1517Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await FreshCheats1517Async(vm);
        var path = WriteFile1517(dir, "lantern.md", Lantern1517);
        _ = page.ImportFilesAsync([path]);
        (await ImportDialog1517Async()).ImportCommand.Execute(null);
        await Until(() => page.Selected?.Source == "lantern.md");
        var mine = page.Selected!;
        int id = mine.Id;
        mine.Content += "\n# Mine\nCtrl+M | My own row\n";
        mine.Title = "My lantern";
        mine.Color = "lime";
        mine.IsFavorite = true;
        await page.FlushAsync();
        // the same file, changed
        File.WriteAllText(path, Lantern1517 + "Ctrl+T | Trim the wick\n");
        _ = page.ImportFilesAsync([path]);
        var d = await ImportDialog1517Async();
        Check(log, d.Selected is { Target: { Kind: CheatTargetKind.Replace } t } i && t.Sheet == mine && i.Title == "My lantern" && i.Color == "lime" && d.ImportLabel == "Update the sheet", $"the same file again: {d.Selected?.Target?.Label}, called “{d.Selected?.Title}” — {d.Selected?.TargetNote}");
        d.ImportCommand.Execute(null);
        await Until(() => mine.Content.Contains("Trim the wick"));
        await Task.Delay(300);
        var db = DbSheets1517();
        Check(log, db.Count == 1 && db[0].Id == id && db[0].Content.Contains("Trim the wick") && !db[0].Content.Contains("My own row") && db[0] is { Title: "My lantern", Color: "lime", IsFavorite: true }, $"updated in its place: {db.Count} sheet, {db[0].Title}, {db[0].Color}, favourite {db[0].IsFavorite}");
        Check(log, page.Sections.SelectMany(s => s.Rows).Any(r => r.Right == "Trim the wick"), "the new row shows at once");
        Undo1517()!.ActCommand.Execute(null);
        await Until(() => mine.Content.Contains("My own row"));
        await Task.Delay(300);
        Check(log, DbSheets1517()[0].Content.Contains("My own row") && !DbSheets1517()[0].Content.Contains("Trim the wick") && page.Sections.Any(s => s.Title == "Mine"), "Undo brings the old rows back, on the page too");
        // another file with the same name offers it, but makes a new one
        var other = WriteFile1517(dir, "other.md", "---\ntitle: My lantern\n---\nCtrl+X | Other\n");
        _ = page.ImportFilesAsync([other]);
        d = await ImportDialog1517Async();
        Check(log, d.Selected!.Target?.Kind == CheatTargetKind.New && d.Selected.Targets.Any(x => x.Kind == CheatTargetKind.Replace && x.Sheet == mine), $"another file with that name: {d.Selected.Target?.Label} — or {string.Join(", ", d.Selected.Targets.Skip(1).Select(x => x.Label))}");
        // rows for the open sheet
        d.Selected.Target = d.Selected.Targets.First(x => x.Kind == CheatTargetKind.Append);
        Check(log, !d.Selected.CanName && d.ImportLabel == "Add the rows" && d.Selected.Title == "My lantern", $"added to the open sheet: {d.Selected.TargetNote}");
        int before = page.Sections.Sum(s => s.Rows.Count);
        d.ImportCommand.Execute(null);
        await Until(() => mine.Content.Contains("Ctrl+X | Other"));
        await Task.Delay(300);
        Check(log, DbSheets1517().Count == 1 && DbSheets1517()[0].Source == "lantern.md" && page.Sections.Sum(s => s.Rows.Count) == before + 1 && Undo1517()?.Message.StartsWith("1 row added") == true, $"one more row ({Undo1517()?.Message})");
        Undo1517()!.ActCommand.Execute(null);
        await Until(() => !mine.Content.Contains("Ctrl+X | Other"));
        Check(log, !mine.Content.Contains("Ctrl+X | Other"), "Undo takes it out");
        // two updates of the same sheet in one go, undone together
        var a = WriteFile1517(dir, "lantern.md", Lantern1517 + "Ctrl+1 | One\n");
        _ = page.ImportFilesAsync([a, other]);
        d = await ImportDialog1517Async();
        d.Items[1].Target = d.Items[1].Targets.First(x => x.Kind == CheatTargetKind.Append);
        d.ImportCommand.Execute(null);
        await Until(() => mine.Content.Contains("Ctrl+1 | One") && mine.Content.Contains("Ctrl+X | Other"));
        Check(log, mine.Content.Contains("Ctrl+1 | One") && mine.Content.Contains("Ctrl+X | Other"), "updated, then added to, in one import");
        await Until(() => Undo1517() != null);
        Undo1517()!.ActCommand.Execute(null);
        await Until(() => mine.Content.Contains("My own row"));
        Check(log, mine.Content.Contains("My own row") && !mine.Content.Contains("One"), "both undone together");
        // the open sheet is deleted in the meantime
        Check(log, page.Sheets.Count == 2, $"{page.Sheets.Count - 1} sheet at the end");
    }

    // ===== pasting =====

    private static async Task Paste1517Async(MainWindowViewModel vm, StringBuilder log)
    {
        var page = await FreshCheats1517Async(vm);
        _ = page.PasteCommand.ExecuteAsync(null);
        var d = await ImportDialog1517Async();
        Check(log, d is { IsPaste: true, CanImport: false, CloseOnEscape: true } && d.Selected?.Problem?.StartsWith("Paste the text") == true, $"empty: {d.Selected?.Problem}");
        d.Text = "Dear all, this is not a sheet.";
        await Task.Delay(500);
        Check(log, d.Selected!.HasProblem && !d.CanImport, $"words only: {d.Selected.Problem}");
        d.Text = Lines1517("## Tide", "Ctrl+T | The next high tide", "tide --table 7 | A week of them");
        await Until(() => d.Selected.IsReady, 20);
        Check(log, d.Selected is { IsReady: true, Title: "Pasted sheet" } && d.Selected.Preview.Count == 1 && d.CanImport && d.Selected.IsOn && !d.CloseOnEscape, $"read as it's pasted: {d.Selected.CountText} (Esc doesn't throw it away)");
        d.Text = "Key\tWhat\nCtrl+C\tCopy\nCtrl+V\tPaste\n";
        await Until(() => d.Selected.Draft?.Kind == "a table", 20);
        Check(log, d.Selected.Draft is { Kind: "a table", Rows: 2 }, $"from a spreadsheet: {d.Selected.CountText}");
        d.Selected.Title = "From the sheet";
        d.Text = "Key\tWhat\nCtrl+C\tCopy\nCtrl+V\tPaste\nCtrl+X\tCut\n";
        // pressed before the moment of waiting is over
        d.ImportCommand.Execute(null);
        await Until(() => page.Selected?.Title == "From the sheet");
        Check(log, page.Selected is { Title: "From the sheet", Source: "" } && page.Sections.Sum(s => s.Rows.Count) == 3, $"imported with the last change: {page.Sections.Sum(s => s.Rows.Count)} rows, the name typed stays");
        Undo1517()!.ActCommand.Execute(null);
        await Until(() => DbSheets1517().Count == 0);
        Check(log, DbSheets1517().Count == 0, "Undo");
    }

    // ===== dropping files on the page =====

    private static async Task Drop1517Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await FreshCheats1517Async(vm);
        var view = FindVisuals<CheatSheetsView>(window).First();
        var path = WriteFile1517(dir, "dropped.md", Lantern1517);
        var pdf = WriteFile1517(dir, "dropped.pdf", "%PDF-1.7");
        DragEventArgs Args(RoutedEvent e, params string[] files)
        {
            var data = new DataObject();
            data.SetData(DataFormats.FileDrop, files);
            var made = (DragEventArgs)typeof(DragEventArgs).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0].Invoke([data, DragDropKeyStates.None, DragDropEffects.Copy, view, new Point(50, 50)]);
            made.RoutedEvent = e;
            return made;
        }
        var over = Args(DragDrop.PreviewDragOverEvent, path, pdf);
        view.RaiseEvent(over);
        await Task.Delay(300);
        var zone = FindVisuals<DropOverlay>(view).First();
        Check(log, over.Effects == DragDropEffects.Copy && zone.Visibility == Visibility.Visible, $"files over the page: {zone.Title}");
        Capture(window, Path.Combine(dir, "drop.png"));
        var no = Args(DragDrop.PreviewDragOverEvent, pdf);
        view.RaiseEvent(no);
        await Task.Delay(300);
        Check(log, no.Effects == DragDropEffects.None, "a PDF isn't taken");
        view.RaiseEvent(Args(DragDrop.PreviewDropEvent, path, pdf));
        var d = await ImportDialog1517Async();
        Check(log, d.Items.Count == 1 && d.Selected?.FileName == "dropped.md" && zone.Visibility != Visibility.Visible, $"dropped: {d.Items.Count} file in the dialog");
        d.ImportCommand.Execute(null);
        await Until(() => page.Selected?.Source == "dropped.md");
        Check(log, page.Selected?.Source == "dropped.md", "and imported");
    }

    // ===== the drawn sheet =====

    private static async Task<CheatSheetsViewModel> Long1517Async(MainWindowViewModel vm)
    {
        var page = await FreshCheats1517Async(vm, LongSheet1517("Harbour manual", 24, 16), new CheatSheet { Title = "Small", Content = "# One\nCtrl+1 | First\n> A note\ngit tide | Second\nA term | Third\n\n# Two\nEsc | Out\n" });
        page.OpenCommand.Execute(page.Sheets.First(s => s.Title == "Harbour manual"));
        await Task.Delay(700);
        return page;
    }

    private static Point On1517(Window window, CheatBoard board, CheatRow row) => board.TranslatePoint(board.MiddleOf(row)!.Value, window);

    private static async Task Board1517Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Long1517Async(vm);
        var view = FindVisuals<CheatSheetsView>(window).First();
        var board = Board1517(window);
        var scroll = FindVisuals<ScrollViewer>(view).First(s => s.Name == "SheetScroll");
        int elements = FindVisuals<DependencyObject>(view).Count();
        Check(log, page.Sections.Sum(s => s.Rows.Count) == 384 && board.CardCount == 24 && board.RealizedCount < 24 && elements < 1000, $"384 rows: {board.CardCount} cards, {board.RealizedCount} of them exist, {elements} elements on the page (it was 21,900)");
        Check(log, board.Columns >= 2, $"{board.Columns} columns of {board.ColumnWidth} px");
        // nothing over anything else
        bool apart = true;
        var rects = page.Sections.Select(s => board.CardRect(s.Heading)!.Value).ToList();
        for (int i = 0; i < rects.Count; i++)
            for (int j = i + 1; j < rects.Count; j++)
                if (Rect.Intersect(rects[i], rects[j]) is { IsEmpty: false, Width: > 0.5, Height: > 0.5 }) apart = false;
        Check(log, apart && rects.All(r => r.Left >= 0 && r.Right <= board.ActualWidth + 0.5), "no card is over another, none sticks out");
        // scrolling: what comes into sight is made
        double firstHeight = scroll.ScrollableHeight;
        scroll.ScrollToEnd();
        await Task.Delay(400);
        Check(log, board.RealizedCount is > 0 and < 24, $"scrolled to the end: {board.RealizedCount} cards exist");
        Capture(window, Path.Combine(dir, "board-end.png"));
        scroll.ScrollToTop();
        await Task.Delay(300);
        page.OpenCommand.Execute(page.Sheets.First(s => s.Title == "Small"));
        await Task.Delay(500);
        Check(log, scroll.VerticalOffset == 0 && scroll.ScrollableHeight == 0 && board.CardCount == 2 && firstHeight > 500, "another sheet shows from its top");

        // ----- the mouse -----
        var one = page.Sections[0].Rows[0];
        var note = page.Sections[0].Rows[1];
        _copied1517.Clear();
        SimMouse.MoveTo(window, On1517(window, board, one));
        await Task.Delay(150);
        Check(log, ReferenceEquals(board.HoverRow, one) && board.Cursor == Cursors.Hand && board.ToolTip as string == "Click to copy", $"the mouse on a row: {board.HoverRow?.Left}");
        SimMouse.MoveTo(window, On1517(window, board, note));
        await Task.Delay(150);
        Check(log, board.HoverRow == null && board.Cursor == null && board.ToolTip == null, "on a note: nothing");
        await SimMouse.ClickAsync(window, On1517(window, board, page.Sections[0].Rows[2]));
        Check(log, _copied1517.LastOrDefault() == "git tide" && Svc<ToastService>().Toasts.Any(t => t.Message == "Copied"), $"a click copies the command: {_copied1517.LastOrDefault()}");
        await SimMouse.ClickAsync(window, On1517(window, board, one));
        Check(log, _copied1517.LastOrDefault() == "Ctrl+1", $"and keys: {_copied1517.LastOrDefault()}");
        int copies = _copied1517.Count;
        await SimMouse.ClickAsync(window, On1517(window, board, note));
        Check(log, _copied1517.Count == copies, "a note isn't copied");
        // pressed on one row, let go on another: nothing
        await SimMouse.PathAsync(window, [On1517(window, board, one), On1517(window, board, page.Sections[0].Rows[2])]);
        Check(log, _copied1517.Count == copies, "pressed on a row and let go on another: nothing");
        SimMouse.MoveTo(window, new Point(5, 5));
        await Task.Delay(150);
        Check(log, board.HoverRow == null, "the mouse away: nothing marked");
        // the row's menu
        await SimMouse.ClickAsync(window, On1517(window, board, page.Sections[0].Rows[2]), right: true);
        await Task.Delay(300);
        var menu = board.ContextMenu!;
        Check(log, menu.IsOpen && board.MenuRow?.Left == "git tide", $"its menu: {board.MenuRow?.Left}");
        var items = menu.Items.OfType<MenuItem>().ToList();
        items[1].Command.Execute(items[1].CommandParameter);
        items[2].Command.Execute(items[2].CommandParameter);
        Check(log, _copied1517[^2] == "Second" && _copied1517[^1] == "git tide — Second", $"Copy what it does: “{_copied1517[^2]}”; the whole line: “{_copied1517[^1]}”");
        menu.IsOpen = false;
        await Task.Delay(200);

        // ----- the keyboard -----
        Check(log, board.FocusFirst() && board.IsKeyboardFocused && ReferenceEquals(board.CurrentRow, one), "the keyboard starts at the first row");
        Press(board, Key.Down);
        Check(log, board.CurrentRow?.Left == "git tide", $"↓ goes on over the note: {board.CurrentRow?.Left}");
        Press(board, Key.Right);
        Check(log, board.CurrentRow?.Left == "Esc", $"→ the next column: {board.CurrentRow?.Left}");
        Press(board, Key.Left);
        Check(log, board.CurrentRow?.Left is "Ctrl+1" or "git tide", $"← back: {board.CurrentRow?.Left}");
        Press(board, Key.End);
        Check(log, board.CurrentRow?.Left == "Esc", "End: the last row");
        Press(board, Key.Enter);
        Check(log, _copied1517.LastOrDefault() == "Esc", $"Enter copies it: {_copied1517.LastOrDefault()}");
        Press(board, Key.Home);
        var box = FindVisuals<TextBox>(view).First(t => t.Name == "SearchBox");
        Press(board, Key.Up);
        await Task.Delay(100);
        Check(log, box.IsKeyboardFocused, "↑ from the first row: back in the search box");
        box.Text = "second";
        Press(box, Key.Enter);
        await Task.Delay(150);
        Check(log, _copied1517.LastOrDefault() == "git tide" && page.Search == "second", $"Enter in the search box copies the first match: {_copied1517.LastOrDefault()}");
        Press(box, Key.Down);
        await Task.Delay(100);
        Check(log, board.IsKeyboardFocused && board.CurrentRow?.Left == "git tide", "↓ goes to the rows");
        page.Search = "";
        // far down: the row comes into sight
        page.OpenCommand.Execute(page.Sheets.First(s => s.Title == "Harbour manual"));
        await Task.Delay(500);
        board.FocusFirst();
        Press(board, Key.End);
        await Task.Delay(400);
        Check(log, scroll.VerticalOffset > 300, $"End on a long sheet scrolls to it ({scroll.VerticalOffset:0} px)");
        Press(board, Key.Home);
        await Task.Delay(300);
        Check(log, scroll.VerticalOffset < 30, "Home comes back");

        // ----- kept while on other tabs -----
        scroll.ScrollToVerticalOffset(400);
        await Task.Delay(200);
        vm.Shell!.NavigateTo("Clock");
        await Task.Delay(600);
        vm.Shell.NavigateTo("Cheats");
        await Task.Delay(400);
        Check(log, page is IKeepAlivePage && ReferenceEquals(FindVisuals<CheatSheetsView>(window).First(), view) && Math.Abs(scroll.VerticalOffset - 400) < 1 && view.IsVisible, $"back on the tab: the same view, where it was ({scroll.VerticalOffset:0} px)");
        Check(log, page.ReloadParameter is int id && id == page.Selected!.Id, "F5 comes back to the same sheet");
    }

    private static async Task Search1517Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Long1517Async(vm);
        var board = Board1517(window);
        page.Search = "tide 3";
        await Task.Delay(400);
        Check(log, page.Sections.Count > 0 && page.Sections.SelectMany(s => s.Rows).All(r => (r.Left + r.RightText).Contains("tide", StringComparison.OrdinalIgnoreCase)), $"“tide 3”: {page.MatchText} in {page.Sections.Count} cards");
        page.Search = "harbour";
        await Task.Delay(400);
        // the marks are drawn: their colour is on the page
        Capture(window, Path.Combine(dir, "marks.png"));
        Check(log, HasColor1517(window, board, ColorUtil.Blend(((SolidColorBrush)window.FindResource("SurfaceBrush")).Color, ((SolidColorBrush)window.FindResource("WarningBrush")).Color, ThemeState.Instance.IsDark ? 0.38 : 0.30)), "the words searched for are marked");
        page.Search = "zzz";
        await Task.Delay(300);
        Check(log, page is { IsNoMatch: true } && board.CardCount == 0 && page.MatchText == "0 matches", $"nothing: {page.MatchText}");
        page.Search = "";
        await Task.Delay(300);
        Check(log, board.CardCount == 24 && page.Terms.Count == 0, "cleared: everything again");
        // the columns stay where they are while typing
        page.OpenCommand.Execute(page.Sheets.First(s => s.Title == "Small"));
        await Task.Delay(300);
        page.SearchAll = true;
        page.Search = "first";
        await Task.Delay(500);
        Check(log, page.Sections.Count >= 1 && page.Sections.Any(s => s.Heading == "Small · One") && page.Sections.All(s => s.SheetRef != null), $"in every sheet: {string.Join(" | ", page.Sections.Select(s => s.Heading))}");
        page.Search = "open";
        await Task.Delay(500);
        var other = page.Sections.First(s => s.Sheet == "Harbour manual" || s.Sheet == "Satchel");
        var rect = board.CardRect(other.Heading)!.Value;
        var title = board.TranslatePoint(new Point(rect.X + 40, rect.Y + 20), window);
        SimMouse.MoveTo(window, title);
        await Task.Delay(150);
        Check(log, board.ToolTip as string == "Open this sheet" && board.Cursor == Cursors.Hand, "a card's name can be clicked");
        await SimMouse.ClickAsync(window, title);
        await Task.Delay(300);
        Check(log, page.Selected == other.SheetRef && !page.SearchAll && page.Search == "open" && page.Sections.Count > 0, $"it opens the sheet, still searched: {page.Selected?.DisplayTitle}, {page.MatchText}");
        // thousands of matches: the first ones
        page.SearchAll = true;
        for (int i = 0; i < 4; i++) await Svc<DataStore>().AddAsync(LongSheet1517("More " + i, 20, 20));
        vm.Shell!.NavigateTo("Clock");
        await Task.Delay(300);
        await vm.Shell.ForgetPageAsync("Cheats");
        page = await Cheats1517Async(vm);
        page.SearchAll = true;
        page.Search = "e";
        await Task.Delay(700);
        int shown = page.Sections.Sum(s => s.Rows.Count(r => !r.IsNote));
        Check(log, shown is >= CheatSheetsViewModel.MaxFound and < CheatSheetsViewModel.MaxFound + 60 && page.MatchText.Contains("the first"), $"every sheet, one letter: {page.MatchText} ({shown} rows shown)");
        page.Search = "";
        page.SearchAll = false;
    }

    /// <summary>A colour is somewhere on an element's part of the window.</summary>
    private static bool HasColor1517(Window window, FrameworkElement element, Color color)
    {
        var root = (FrameworkElement)window.Content;
        root.UpdateLayout();
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(root);
        var pixels = new byte[rtb.PixelWidth * rtb.PixelHeight * 4];
        rtb.CopyPixels(pixels, rtb.PixelWidth * 4, 0);
        int found = 0;
        for (int i = 0; i + 3 < pixels.Length; i += 4)
            if (Math.Abs(pixels[i] - color.B) < 4 && Math.Abs(pixels[i + 1] - color.G) < 4 && Math.Abs(pixels[i + 2] - color.R) < 4) found++;
        _ = element;
        return found > 60;
    }

    private static async Task Edit1517Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var page = await Long1517Async(vm);
        page.IsEditing = true;
        await Task.Delay(700);
        var boards = FindVisuals<CheatBoard>(window).Where(b => b.IsVisible).ToList();
        var edit = boards.FirstOrDefault(b => b.Name == "EditBoard");
        Check(log, boards.Count == 1 && edit != null && edit.CardCount == 24, $"editing: the sheet beside the text ({boards.Count} board shown)");
        var first = page.Sections[0].Rows;
        Controls.CheatBoard.Cost = default;
        page.Selected!.Content += "Ctrl+Alt+Z | A row of my own\n";
        await Frame150(window);
        int texts = Controls.CheatBoard.Cost.Texts;
        Check(log, texts == 1 && page.Sections[0].Rows.SequenceEqual(first) && page.Sections[^1].Rows[^1].Right == "A row of my own", $"a new row: {texts} row laid out, the others as they were");
        // hidden, the other board has nothing to do
        Controls.CheatBoard.Cost = default;
        page.IsEditing = false;
        await Frame150(window);
        page.Selected.Content += "Ctrl+Alt+Y | Another\n";
        await Frame150(window);
        var shown = FindVisuals<CheatBoard>(window).Single(b => b.IsVisible);
        Check(log, shown.Name == "Board" && shown.CardCount == 24, "back to reading");
        await page.FlushAsync();
        Check(log, DbSheets1517().First(s => s.Title == "Harbour manual").Content.Contains("Another"), "the changes are stored");
        page.IsEditing = true;
        await Task.Delay(200);
        Check(log, page.OnEscape() && !page.IsEditing, "Esc stops editing");
        // a new sheet, and a copy
        await page.NewBlankCommand.ExecuteAsync(null);
        Check(log, page.IsEditing && page.Selected?.Title == "New sheet" && page.Sections.Count == 2, "a blank sheet opens for editing");
        page.IsEditing = false;
        await page.DuplicateCommand.ExecuteAsync(null);
        Check(log, page.Selected?.Title == "New sheet (copy)" && page.Sheets.Count == 5, $"a copy: {page.Selected?.Title}");
    }

    // ===== a sheet as a file, and back =====

    private static async Task Out1517Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await FreshCheats1517Async(vm);
        int same = 0;
        var odd = new List<string>();
        foreach (var t in CheatSheetTemplates.All)
        {
            var s = new CheatSheet { Title = t.Title, Description = t.Description, Icon = t.Icon, Color = t.Color, Columns = t.Columns, Content = t.Content.Trim() + "\n", Tags = "made, up" };
            var back = CheatSheetImport.ReadText(CheatSheetImport.Export(s, s.Content), "x");
            bool ok = back.Title == s.Title && back.Description == s.Description && back.Icon == s.Icon && back.Color == s.Color && back.Columns == s.Columns && back.Tags == s.Tags && back.Content.Trim() == s.Content.Replace("\r", "").Trim();
            if (ok) same++; else odd.Add($"{t.Title} ({back.Kind}, “{back.Title}”)");
        }
        Check(log, odd.Count == 0, $"every ready-made sheet written to a file and read again is the same: {same} of {CheatSheetTemplates.All.Count}{(odd.Count > 0 ? " — not: " + string.Join(", ", odd) : "")}");
        var made = new CheatSheet { Title = "A \"quoted\": name #1", Description = "It's — with: marks", Color = "sky", Icon = Glyphs.Keyboard, Content = "# One\n`a | b` | Pipe\nCtrl+` | Tick\n> A note\n\n# Two\n`` x`y `` | Both\n" };
        var read = CheatSheetImport.ReadText(CheatSheetImport.Export(made, made.Content), "x");
        Check(log, read.Title == made.Title && read.Description == made.Description && read.Content.Trim() == made.Content.Trim(), $"awkward names too: {read.Title} — {read.Description}");
        await Svc<DataStore>().AddAsync(made);
        page = await Refresh1517Async(vm);
        page.OpenCommand.Execute(page.Sheets.First(s => s.Title == made.Title));
        var path = Path.Combine(dir, "files", "out.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Check(log, await page.SaveAsFileAsync(path) && File.ReadAllBytes(path)[0] == (byte)'-', "Save as a file");
        _ = page.ImportFilesAsync([path]);
        var d = await ImportDialog1517Async();
        Check(log, d.Selected is { IsReady: true } i && i.Title == made.Title && i.Targets.Count >= 2, $"and imported again: {d.Selected?.CountText}");
        d.Cancel();
        page.OpenCommand.Execute(page.SatchelSheet);
        Check(log, await page.SaveAsFileAsync(path) && CheatSheetImport.Read(path).Rows > 150, $"Satchel's own keys as a file: {CheatSheetImport.Read(path).Rows} rows");
        Check(log, !await page.SaveAsFileAsync(Path.Combine(dir, "no", "such", "folder", "x.md")), "a folder that isn't there: a message, no crash");
        // the PDF still has the words
        var html = CheatSheetsViewModel.PrintHtml(made, "# A\ngit x | Press `Tab` **now** <b>\n> See `this`\n");
        Check(log, html.Contains("Press <code>Tab</code> <b>now</b> &lt;b&gt;") && html.Contains("See <code>this</code>"), "`code` and **bold** in the PDF");
    }

    private static async Task<CheatSheetsViewModel> Refresh1517Async(MainWindowViewModel vm)
    {
        vm.Shell!.NavigateTo("Clock");
        await Task.Delay(300);
        await vm.Shell.ForgetPageAsync("Cheats");
        return await Cheats1517Async(vm);
    }

    // ===== the sheet made for this version =====

    private static async Task Real1517Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        if (Arg1517("--debug-v1517-sheet") is not { } file) { log.AppendLine("  (no --debug-v1517-sheet)"); return; }
        var page = await FreshCheats1517Async(vm);
        _ = page.ImportFilesAsync([file]);
        var d = await ImportDialog1517Async();
        Check(log, d.Selected is { IsReady: true, Title: "Claude Code", Color: "orange" } i && i.Draft!.Kind == "Satchel's format" && i.Icon == Glyphs.Terminal && i.Draft.Columns == 4, $"{d.Selected?.CountText} — {d.Selected?.Description}");
        d.ImportCommand.Execute(null);
        await Until(() => page.Selected?.Title == "Claude Code");
        await Task.Delay(500);
        var rows = page.Sections.SelectMany(s => s.Rows).ToList();
        var terms = rows.Where(r => r.IsTerm).Select(r => r.Left).ToList();
        var bare = rows.Where(r => !r.IsNote && r.Right.Length == 0).Select(r => r.Left).ToList();
        Check(log, page.Sections.Count == 23 && rows.Count(r => !r.IsNote) == 231 && terms.Count == 0 && bare.Count == 0, $"{page.Sections.Count} sections, {rows.Count(r => r.IsKeys)} rows of keys, {rows.Count(r => r.IsCommand)} of commands{(terms.Count > 0 ? ", terms: " + string.Join(", ", terms) : "")}{(bare.Count > 0 ? ", without words: " + string.Join(", ", bare) : "")}");
        var twice = rows.Where(r => !r.IsNote).GroupBy(r => r.Left).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Check(log, twice.All(t => t is "Esc" or "?" or "Ctrl+O"), $"nothing is in it twice{(twice.Count > 0 ? " besides " + string.Join(", ", twice) : "")}");
        Capture(window, Path.Combine(dir, "claude-code.png"));
        var pdf = Path.Combine(dir, "claude-code.pdf");
        var ok = await HtmlPdf.SaveAsync(CheatSheetsViewModel.PrintHtml(page.Selected!, page.Selected!.Content), pdf, "A4", landscape: true);
        int pages = File.Exists(pdf) ? System.Text.RegularExpressions.Regex.Matches(Encoding.Latin1.GetString(File.ReadAllBytes(pdf)), @"/Type\s*/Page[^s]").Count : 0;
        Check(log, ok && pages == 1, $"on one page as a PDF ({pages})");
    }

    // ===== looks, privacy, the old tests' ground =====

    private static async Task Privacy1517Async(MainWindowViewModel vm, StringBuilder log)
    {
        var page = await FreshCheats1517Async(vm, new CheatSheet { Title = "Open one", Content = "Ctrl+1 | x\n" }, new CheatSheet { Title = "Secret one", Content = "Ctrl+2 | y\n" });
        page.OpenCommand.Execute(page.Sheets.First(s => s.Title == "Open one"));
        _ = page.LookCommand.ExecuteAsync(null);
        var look = await Dialog1411<CategoryDialogViewModel>();
        Check(log, look is { Name: "Open one", SaveText: "Save" } && look.Icons.Count == 30, $"Name, icon and colour: {look?.Heading}");
        look!.Name = "Opened";
        look.SetIconCommand.Execute(Glyphs.Keyboard);
        look.SetColorCommand.Execute("lime");
        look.SaveCommand.Execute(null);
        await Until(() => DbSheets1517().Any(s => s.Title == "Opened"));
        var stored = DbSheets1517().First(s => s.Title == "Opened");
        Check(log, stored.Color == "lime" && stored.Icon == Glyphs.Keyboard, "stored");
        var privacy = Svc<PrivacyService>();
        int id = page.Selected!.Id;
        var was = page;
        await privacy.SetVisibleAsync(true);
        await Until(() => vm.Shell!.GetPage<CheatSheetsViewModel>("Cheats") is { } p && !ReferenceEquals(p, was) && p.Sheets.Count == 3 && p.Selected?.Id == id, 60);
        page = vm.Shell!.GetPage<CheatSheetsViewModel>("Cheats")!;
        Check(log, page.Selected?.Id == id, $"private items shown: the page reads everything again, still on “{page.Selected?.DisplayTitle}”");
        await privacy.SetAsync(page.Sheets.First(s => s.Title == "Secret one"), true, quiet: true);
        was = page;
        await privacy.SetVisibleAsync(false);
        await Until(() => vm.Shell!.GetPage<CheatSheetsViewModel>("Cheats") is { } p && !ReferenceEquals(p, was) && p.Sheets.Count == 2 && p.Selected != null, 60);
        page = vm.Shell!.GetPage<CheatSheetsViewModel>("Cheats")!;
        Check(log, page.Sheets.Count == 2 && page.Sheets.All(s => s.Title != "Secret one") && page.Selected?.Id == id, $"private items hidden: {string.Join(", ", page.Sheets.Select(s => s.DisplayTitle))}; still on “{page.Selected?.DisplayTitle}”");
        page.SearchAll = true;
        page.Search = "Ctrl+2";
        Check(log, page.Sections.All(s => s.Sheet != "Secret one"), "not found in every sheet either");
        // a file whose sheet is private and hidden makes a new one (the hidden one isn't offered)
        await privacy.SetVisibleAsync(true);
        await Until(() => vm.Shell!.GetPage<CheatSheetsViewModel>("Cheats") is { } p && p.Sheets.Count == 3, 60);
        page = vm.Shell!.GetPage<CheatSheetsViewModel>("Cheats")!;
        Check(log, page.Sheets.Count == 3, "shown again");
        await privacy.SetAsync(page.Sheets.First(s => s.Title == "Secret one"), false, quiet: true);
        await privacy.SetVisibleAsync(false);
        await Task.Delay(600);
        // search (Ctrl+K) finds it
        var hits = SearchService.Filter(await Svc<SearchService>().BuildIndexAsync(), "Opened");
        Check(log, hits.Any(h => h.Page == "Cheats"), "the search palette finds it");
    }

    private static async Task Themes1517Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Long1517Async(vm);
        var board = Board1517(window);
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            settings.Theme = "graphite";
            await Task.Delay(700);
            Check(log, HasColor1517(window, board, ((SolidColorBrush)window.FindResource("SurfaceBrush")).Color) && HasColor1517(window, board, ((SolidColorBrush)window.FindResource("TextBrush")).Color), "a dark theme: the sheet is drawn in its colours");
            Capture(window, Path.Combine(dir, "themes-graphite.png"));
            settings.Theme = "sand";
            await Task.Delay(700);
            Check(log, HasColor1517(window, board, ((SolidColorBrush)window.FindResource("TextBrush")).Color), "a light one again");
        }
        finally { settings.Theme = theme; }
        await Task.Delay(500);
        foreach (var (w, columns) in new[] { (1000.0, 1), (1300.0, 2), (1700.0, 3), (2300.0, 4) })
        {
            window.Width = w;
            await Task.Delay(400);
            var rects = page.Sections.Select(s => board.CardRect(s.Heading)!.Value).ToList();
            Check(log, board.Columns >= columns - 1 && board.Columns <= columns + 1 && rects.All(r => r.Right <= board.ActualWidth + 0.5) && board.RealizedCount > 0, $"a window of {w:0} px: {board.Columns} columns of {board.ColumnWidth:0} px, {board.RealizedCount} cards drawn");
        }
        window.Width = 1700;
        await Task.Delay(300);
        // bigger letters
        var scale = settings.UiScale;
        settings.UiScale = 1.25;
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "themes-scale.png"));
        Check(log, board.RealizedCount > 0 && board.ActualWidth > 100, "a bigger interface");
        settings.UiScale = scale;
        await Task.Delay(400);
        // without animations
        var animations = settings.AnimationsEnabled;
        settings.AnimationsEnabled = false;
        await Task.Delay(300);
        page.OpenCommand.Execute(page.Sheets.First(s => s.Title == "Small"));
        await Task.Delay(200);
        var views = FindVisuals<Border>(board).Where(b => b.IsVisible && b.Child is FrameworkElement && b.ActualHeight > 20).ToList();
        Check(log, views.Count == 2 && views.All(v => v.Opacity == 1), "without animations the cards are there at once");
        settings.AnimationsEnabled = animations;
    }

    // ===== speed =====

    private static async Task Speed1517Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var page = await Long1517Async(vm);
        async Task<double> Time(Action act)
        {
            long t = Stopwatch.GetTimestamp();
            act();
            await Frame150(window);
            return Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        }
        double Median(List<double> ms) => ms.OrderBy(x => x).ElementAt(ms.Count / 2);
        var sheets = page.Sheets.ToList();
        var open = new List<double>();
        for (int round = 0; round < 3; round++)
            foreach (var s in sheets) { open.Add(await Time(() => page.OpenCommand.Execute(s))); await Task.Delay(120); }
        Check(log, Median(open) < 150, $"opening a sheet: median {Median(open):0} ms (Satchel's own keys took 1,300 before)");
        var back = new List<double>();
        for (int i = 0; i < 4; i++)
        {
            vm.Shell!.NavigateTo("Clock");
            await Task.Delay(500);
            back.Add(await Time(() => vm.Shell.NavigateTo("Cheats")));
            await Task.Delay(200);
        }
        Check(log, Median(back) < 100, $"coming back to the tab: median {Median(back):0} ms (1,440 before)");
        page.OpenCommand.Execute(page.Sheets.First(s => s.Title == "Harbour manual"));
        await Task.Delay(300);
        page.SearchAll = true;
        var keys = new List<double>();
        foreach (var q in new[] { "o", "op", "ope", "open", "ope", "op", "c", "co", "cop", "copy", "" }) { keys.Add(await Time(() => page.Search = q)); await Task.Delay(80); }
        Check(log, Median(keys) < 200, $"a key of a search in every sheet: median {Median(keys):0} ms, at most {keys.Max():0} (1,370 and 10,500 before)");
        page.SearchAll = false;
        page.IsEditing = true;
        await Task.Delay(500);
        var typed = new List<double>();
        for (int i = 0; i < 6; i++) { typed.Add(await Time(() => page.Selected!.Content += "x")); await Task.Delay(80); }
        Check(log, Median(typed) < 250, $"a change to a text of 384 rows: median {Median(typed):0} ms (2,450 before)");
        page.IsEditing = false;
    }

    // ===== from 1.5.16 =====

    /// <summary>A database as 1.5.16 left it: sheets, without the new column. <c>--debug-v1517-before</c>, then <c>--debug-v1517-upgrade</c> on the same folder.</summary>
    private static async Task V1517BeforeAsync(MainWindowViewModel vm, string dir)
    {
        Directory.CreateDirectory(dir);
        Calm1517();
        vm.Shell!.NavigateTo("Dashboard");
        var store = Svc<DataStore>();
        int order = 0;
        foreach (var t in CheatSheetTemplates.All.Take(3))
            await store.AddAsync(new CheatSheet { Title = t.Title, Description = t.Description, Icon = t.Icon, Color = t.Color, Columns = t.Columns, Content = t.Content.Trim() + "\n", TemplateKey = t.Key, SortOrder = order++ });
        await store.AddAsync(new CheatSheet { Title = "Lantern", Content = Lines1517("Ctrl+L | Light", "Ctrl+` | Tick"), Color = "rose", IsFavorite = true, SortOrder = order });
        await store.WaitIdleAsync();
        await store.RunAsync(db => { db.Database.ExecuteSqlRaw("ALTER TABLE \"CheatSheets\" DROP COLUMN \"Source\""); });
        File.WriteAllText(Path.Combine(dir, "before.txt"), "made");
        // at once: nothing may read that table any more
        Environment.Exit(0);
    }

    private static async Task V1517UpgradeAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        var applied = DatabaseInitializer.AppliedChanges;
        Check(log, applied.Count == 1 && applied[0].StartsWith("ALTER TABLE \"CheatSheets\" ADD COLUMN \"Source\"", StringComparison.OrdinalIgnoreCase), $"the database gets the one new column ({string.Join(" | ", applied)})");
        Calm1517();
        try
        {
            var rows = DbSheets1517();
            Check(log, rows.Count == 4 && rows.All(s => s is { Source: "", Title.Length: > 2, Content.Length: > 10 }), $"the sheets from 1.5.16 are as they were: {string.Join(", ", rows.Select(s => s.Title))}");
            var page = await Cheats1517Async(vm);
            Check(log, string.Join(",", page.Sheets.Select(s => s.DisplayTitle)) == "Satchel,Lantern,Git,PowerShell,Docker", $"in the list, the favourite first: {string.Join(", ", page.Sheets.Select(s => s.DisplayTitle))}");
            page.OpenCommand.Execute(page.Sheets.First(s => s.Title == "Lantern"));
            await Task.Delay(500);
            Check(log, page.Sections.SelectMany(s => s.Rows).All(r => r.IsKeys) && Board1517(window).RealizedCount == 1, "drawn");
            // a file called like one of them: offered as an update, a new sheet unless you say so
            var path = WriteFile1517(dir, "lantern.md", Lantern1517);
            _ = page.ImportFilesAsync([path]);
            var d = await ImportDialog1517Async();
            Check(log, d.Selected!.Target?.Kind == CheatTargetKind.New && d.Selected.Targets.Any(t => t.Kind == CheatTargetKind.Replace), $"an import beside it: {string.Join(", ", d.Selected.Targets.Select(t => t.Label))}");
            d.Selected.Target = d.Selected.Targets.First(t => t.Kind == CheatTargetKind.Replace);
            d.ImportCommand.Execute(null);
            await Until(() => DbSheets1517().Any(s => s.Source == "lantern.md"));
            Check(log, DbSheets1517().Count == 4 && DbSheets1517().First(s => s.Source == "lantern.md") is { Title: "Lantern", Color: "rose", IsFavorite: true }, "updated in its place");
            Capture(window, Path.Combine(dir, "upgrade.png"));
        }
        catch (Exception ex) { Check(log, false, "threw: " + ex); }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1517-upgrade.txt"), log.ToString());
    }
}
#endif
