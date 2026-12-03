#if DEBUG
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Downloads;
using Satchel.Services.Mail;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.4.4 checks: the sidebar (Ctrl+` and your own groups), Snippets &amp; prompts, Cheat sheets, the Recipe book,
/// Bucket list &amp; countdowns, Learning, Mail (from the copy on this PC — no Google sign-in here), and video downloads
/// (a real download when the tools are in the Tools folder: playing the file offline, seeking, moved and missing files).
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V144TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        await Task.Delay(600);
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("Sidebar", () => Sidebar144Async(window, vm, dir, log)),
                     ("Logic", () => { Logic144(log); return Task.CompletedTask; }),
                     ("Snippets & prompts", () => Snippets144Async(window, vm, dir, log)),
                     ("Cheat sheets", () => Cheats144Async(window, vm, dir, log)),
                     ("Recipe book", () => Recipes144Async(window, vm, dir, log)),
                     ("Bucket list", () => Bucket144Async(window, vm, dir, log)),
                     ("Learning", () => Learning144Async(window, vm, dir, log)),
                     ("Mail", () => Mail144Async(window, vm, dir, log)),
                     ("Video downloads", () => Downloads144Async(window, vm, dir, log)),
                     ("Search, dashboard, Today", () => Integration144Async(window, vm, dir, log)),
                 })
        {
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            File.WriteAllText(Path.Combine(dir, "v144.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v144.txt"), log.ToString());
    }

    private static T Svc<T>() where T : notnull => App.Services.GetRequiredService<T>();

    private static async Task<T> PageAsync<T>(MainWindowViewModel vm, string key, object? parameter = null, int wait = 900) where T : PageViewModel
    {
        vm.Shell!.NavigateTo(key, parameter);
        await Task.Delay(wait);
        return vm.Shell.GetPage<T>(key) ?? throw new InvalidOperationException($"{key} didn't open");
    }

    private static async Task CaptureWeb(Window window, string file, Func<Microsoft.Web.WebView2.Wpf.WebView2, bool>? pick = null)
    {
        var view = FindVisuals<Microsoft.Web.WebView2.Wpf.WebView2>(window).FirstOrDefault(w => w.IsVisible && (pick == null || pick(w)));
        if (view?.CoreWebView2 is not { } core) return;
        await using var fs = File.Create(file);
        await core.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, fs);
    }

    // ===== the sidebar =====

    private static async Task Sidebar144Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        var settings = Svc<SettingsService>().Current;
        bool before = shell.IsSidebarCollapsed;
        SimMouse.Ctrl(true);
        try { Press(window, Key.Oem3); }
        finally { SimMouse.Ctrl(false); }
        await Task.Delay(200);
        Check(log, shell.IsSidebarCollapsed != before, $"Ctrl+` collapses / expands the sidebar ({before} → {shell.IsSidebarCollapsed})");
        SimMouse.Ctrl(true);
        try { Press(window, Key.Oem3); }
        finally { SimMouse.Ctrl(false); }
        await Task.Delay(200);
        Check(log, shell.IsSidebarCollapsed == before, "Ctrl+` again brings it back");
        Check(log, Shortcuts.UsedBy(new KeyChord(ModifierKeys.Control, Key.Oem3)) != null, "Ctrl+` is in the shortcut list (so key bindings can't take it)");

        string Groups() => string.Join(" | ", shell.NavRows.Select(r => r is NavSection h ? "#" + h.Title : ((NavItem)r).Key));
        log.AppendLine("  sidebar: " + Groups());
        var mail = shell.FindNav("Mail")!;
        Check(log, mail.Section == "Organize", $"Mail starts in Organize ({mail.Section})");
        // A new group from a tab's menu.
        var newMove = mail.GroupMoves.First(m => m.Title.StartsWith("New group", StringComparison.Ordinal));
        _ = shell.MoveTabToGroupCommand.ExecuteAsync(newMove);
        if (await WaitDialog<PromptDialogViewModel>(Svc<DialogService>()) is { } prompt) { prompt.Value = "Daily"; prompt.ConfirmCommand.Execute(null); }
        await Until(() => shell.FindNav("Mail")!.Section == "Daily");
        Check(log, shell.FindNav("Mail")!.Section == "Daily", "Move to group → New group… puts Mail in “Daily”");
        Check(log, shell.NavRows.OfType<NavSection>().Any(h => h.Title == "Daily"), "the sidebar has a “Daily” header");
        // Another tab into the same group.
        var today = shell.FindNav("Bucket")!;
        await shell.MoveTabToGroupCommand.ExecuteAsync(today.GroupMoves.First(m => m.Group == "Daily"));
        Check(log, shell.FindNav("Bucket")!.Section == "Daily", "Bucket list moved into Daily too");
        Capture(window, Path.Combine(dir, "sidebar-groups.png"));
        // Rename it.
        var header = shell.NavRows.OfType<NavSection>().First(h => h.Title == "Daily");
        _ = shell.RenameGroupCommand.ExecuteAsync(header);
        if (await WaitDialog<PromptDialogViewModel>(Svc<DialogService>()) is { } rename) { rename.Value = "Every day"; rename.ConfirmCommand.Execute(null); }
        await Until(() => shell.FindNav("Mail")!.Section == "Every day");
        Check(log, shell.FindNav("Mail")!.Section == "Every day" && shell.FindNav("Bucket")!.Section == "Every day", "renaming the group takes its tabs along");
        // Up and down.
        var titles = shell.NavRows.OfType<NavSection>().Select(h => h.Title).ToList();
        int at = titles.IndexOf("Every day");
        shell.MoveGroupUpCommand.Execute(shell.NavRows.OfType<NavSection>().First(h => h.Title == "Every day"));
        await Task.Delay(150);
        var after = shell.NavRows.OfType<NavSection>().Select(h => h.Title).ToList();
        Check(log, at > 0 && after.IndexOf("Every day") == at - 1, $"Move up: {string.Join(",", titles)} → {string.Join(",", after)}");
        shell.MoveGroupDownCommand.Execute(shell.NavRows.OfType<NavSection>().First(h => h.Title == "Every day"));
        await Task.Delay(150);
        after = shell.NavRows.OfType<NavSection>().Select(h => h.Title).ToList();
        Check(log, after.IndexOf("Every day") == at, "Move down puts it back");
        // Settings keep it (the JSON).
        Check(log, settings.SidebarGroups.Contains("Every day"), "the groups are saved in settings");
        // Remove: its tabs join the group above.
        var above = after[after.IndexOf("Every day") - 1];
        shell.RemoveGroupCommand.Execute(shell.NavRows.OfType<NavSection>().First(h => h.Title == "Every day"));
        await Task.Delay(150);
        Check(log, shell.FindNav("Mail")!.Section == above && shell.NavRows.OfType<NavSection>().All(h => h.Title != "Every day"), $"Remove group: Mail moved to “{above}” ({shell.FindNav("Mail")!.Section})");
        shell.ResetGroups();
        await Task.Delay(150);
        Check(log, shell.FindNav("Mail")!.Section == "Organize" && settings.SidebarGroups == "", "Back to the built-in groups");
        log.AppendLine("  sidebar: " + Groups());
    }

    // ===== pure logic =====

    private static void Logic144(StringBuilder log)
    {
        // Snippet blanks.
        var vars = SnippetVariable.Parse("Hi {{name}}, {{greeting:hello}} — size {{size|S|M|L}}; again {{name}}");
        Check(log, vars.Count == 3 && vars[1].Default == "hello" && vars[2].Options.Count == 3, $"blanks: {string.Join(", ", vars.Select(v => v.Name + (v.IsChoice ? "[" + string.Join("/", v.Options) + "]" : ":" + v.Default)))}");
        vars[0].Value = "Ann";
        var filled = SnippetVariable.Fill("Hi {{name}}, {{greeting:hello}} — size {{size|S|M|L}}; again {{name}}", vars);
        Check(log, filled == "Hi Ann, hello — size S; again Ann", $"filled: {filled}");
        // Highlighting.
        var tokens = CodeHighlighter.Tokenize("var x = \"hi\"; // note\nGet-ChildItem -Path $env:TEMP", "csharp");
        Check(log, tokens.Any(t => t.Kind == CodeToken.Keyword && t.Text == "var") && tokens.Any(t => t.Kind == CodeToken.String) && tokens.Any(t => t.Kind == CodeToken.Comment), "C# highlighting: keyword, string, comment");
        var ps = CodeHighlighter.Tokenize("Get-ChildItem -Path $env:TEMP | Where-Object { $_.Length -gt 1MB }", "powershell");
        Check(log, ps.Any(t => t.Kind == CodeToken.Function && t.Text == "Get-ChildItem") && ps.Any(t => t.Kind == CodeToken.Variable), "PowerShell: cmdlets and $variables");
        var ph = CodeHighlighter.Tokenize("Explain {{code}}", "");
        Check(log, ph.Any(t => t.Kind == CodeToken.Placeholder && t.Text == "{{code}}"), "blanks stand out in any language");

        // Cheat sheet rows.
        var rows = CheatSheetParser.Parse("# Keys\nCtrl+Shift+P | Palette\nWin+← / Win+→ | Snap\nF5 | Run\n# Cmds\ngit status | What changed\n`a | b` | Pipe\n> A note\nTerm | Meaning");
        Check(log, rows.Count == 2 && rows[0].Rows.All(r => r.IsKeys), $"keys rows: {string.Join(", ", rows[0].Rows.Select(r => r.Kind))}");
        Check(log, rows[1].Rows[0].IsCommand && rows[1].Rows[1].IsCommand && rows[1].Rows[1].Left == "a | b" && rows[1].Rows[2].IsNote && rows[1].Rows[3].IsTerm,
            $"commands, `backticks`, notes, terms: {string.Join(", ", rows[1].Rows.Select(r => r.Kind + ":" + r.Left))}");
        Check(log, rows[0].Rows[1].Keys.Count(k => !k.IsSeparator) == 4, $"Win+← / Win+→ → {string.Join(" ", rows[0].Rows[1].Keys.Select(k => k.Text))}");
        foreach (var t in CheatSheetTemplates.All)
        {
            var sections = CheatSheetParser.Parse(t.Content);
            int n = sections.Sum(s => s.Rows.Count(r => !r.IsNote));
            Check(log, sections.Count >= 3 && n >= 15, $"template {t.Title}: {sections.Count} sections, {n} rows ({sections.SelectMany(s => s.Rows).Count(r => r.IsKeys)} keys, {sections.SelectMany(s => s.Rows).Count(r => r.IsCommand)} commands)");
        }

        // Recipe maths.
        Check(log, RecipeMath.Scale("200 g flour", 1.5) == "300 g flour", $"200 g × 1.5 → {RecipeMath.Scale("200 g flour", 1.5)}");
        Check(log, RecipeMath.Scale("1 1/2 cups milk", 2) == "3 cups milk", $"1 1/2 cups × 2 → {RecipeMath.Scale("1 1/2 cups milk", 2)}");
        Check(log, RecipeMath.Scale("½ tsp salt", 3) == "1½ tsp salt", $"½ tsp × 3 → {RecipeMath.Scale("½ tsp salt", 3)}");
        Check(log, RecipeMath.Scale("2-3 cloves garlic", 2) == "4–6 cloves garlic", $"2-3 cloves × 2 → {RecipeMath.Scale("2-3 cloves garlic", 2)}");
        Check(log, RecipeMath.Scale("salt to taste", 2) == "salt to taste", "lines without amounts stay");
        Check(log, RecipeMath.Scale("3 eggs", 0.5) == "1½ eggs", $"3 eggs × ½ → {RecipeMath.Scale("3 eggs", 0.5)}");
        Check(log, RecipeMath.Scale("2 cups flour", 1, "metric") == "480 ml flour", $"2 cups → metric: {RecipeMath.Scale("2 cups flour", 1, "metric")}");
        Check(log, RecipeMath.Scale("500 g butter", 1, "us") == "1⅛ lb butter", $"500 g → US: {RecipeMath.Scale("500 g butter", 1, "us")}");
        Check(log, RecipeMath.Scale("100 g sirene", 1, "us") == "3½ oz sirene", $"100 g → US: {RecipeMath.Scale("100 g sirene", 1, "us")}");
        var timers = RecipeMath.Timers("Bake for 25 minutes, then rest 10-15 min. Simmer 1 hour 30 minutes. 5 m from the edge.");
        Check(log, timers.Count == 3 && timers[0].Seconds == 1500 && timers[1].Seconds == 600 && timers[2].Seconds == 5400, $"timers: {string.Join(", ", timers.Select(t => $"{t.Text}={t.Seconds}s"))}");
        Check(log, RecipeMath.IsoMinutes("PT1H30M") == 90 && RecipeMath.IsoMinutes("PT45M") == 45, "ISO times (PT1H30M = 90 min)");
        var page = """
<html><head><script type="application/ld+json">{"@context":"https://schema.org","@graph":[{"@type":"WebPage","name":"x"},{"@type":["Recipe"],"name":"Banitsa &amp; yoghurt",
"description":"<p>Flaky cheese pastry</p>","recipeYield":["8","8 pieces"],"prepTime":"PT20M","cookTime":"PT40M","recipeCuisine":"Bulgarian","recipeCategory":"Breakfast",
"keywords":"pastry, cheese","author":{"@type":"Person","name":"Baba"},"image":["/img/banitsa.jpg"],
"recipeIngredient":["400 g filo","300 g sirene","4 eggs","250 ml yoghurt"],
"recipeInstructions":[{"@type":"HowToSection","name":"Filling","itemListElement":[{"@type":"HowToStep","text":"Mix the eggs, yoghurt and sirene."}]},
{"@type":"HowToStep","text":"Layer the filo with the filling."},{"@type":"HowToStep","text":"Bake 40 minutes at 200 °C."}]}]}</script></head><body></body></html>
""";
        var (recipe, image) = RecipeImport.Parse(page, "https://example.com/banitsa");
        Check(log, recipe is { Title: "Banitsa & yoghurt", Servings: 8, PrepMinutes: 20, CookMinutes: 40, Cuisine: "Bulgarian" } && recipe.Description == "Flaky cheese pastry",
            $"recipe page: {recipe?.Title} / {recipe?.Servings} / {recipe?.PrepMinutes}+{recipe?.CookMinutes} / {recipe?.Cuisine} / “{recipe?.Description}”");
        Check(log, recipe?.Ingredients.Split('\n').Length == 4 && recipe.Steps.StartsWith("## Filling\nMix", StringComparison.Ordinal) && recipe.Steps.Contains("Bake 40 minutes"),
            $"ingredients and steps (with the section): {recipe?.Steps.Replace("\n", " / ")}");
        Check(log, image == "https://example.com/img/banitsa.jpg", $"picture address: {image}");

        // Mail text.
        Check(log, MimeText.DecodeHeader("=?UTF-8?B?0J/RgNC40LLQtdGC?= =?UTF-8?Q?_=D1=81=D0=B2=D1=8F=D1=82?=") == "Привет свят", $"encoded header → {MimeText.DecodeHeader("=?UTF-8?B?0J/RgNC40LLQtdGC?= =?UTF-8?Q?_=D1=81=D0=B2=D1=8F=D1=82?=")}");
        var draft = new MailDraft { From = "Me <me@example.com>", To = "Иван <ivan@example.com>, bob@example.com", Subject = "Среща утре", Body = "Hi,\nsee you.", InReplyTo = "<abc@mail>" };
        draft.Attachments.Add(("plan.txt", "text/plain", Encoding.UTF8.GetBytes("plan")));
        var raw = Encoding.ASCII.GetString(MimeText.Build(draft));
        Check(log, raw.Contains("Subject: =?UTF-8?B?") && raw.Contains("To: =?UTF-8?B?") && raw.Contains("<ivan@example.com>, bob@example.com") && raw.Contains("multipart/mixed")
                   && raw.Contains("filename=\"plan.txt\"") && raw.Contains("In-Reply-To: <abc@mail>"), "a message to send: encoded subject and names, attachment, reply header");
        var json = """
{"id":"m1","threadId":"t1","labelIds":["INBOX","UNREAD"],"snippet":"Hello &amp; welcome","sizeEstimate":2048,"internalDate":"1762946400000",
 "payload":{"mimeType":"multipart/mixed","headers":[{"name":"From","value":"=?UTF-8?B?0JjQstCw0L0=?= <ivan@example.com>"},{"name":"Subject","value":"Report"},{"name":"Message-ID","value":"<id1@x>"}],
  "parts":[{"mimeType":"multipart/alternative","parts":[
     {"mimeType":"text/plain","headers":[{"name":"Content-Type","value":"text/plain; charset=windows-1251"}],"body":{"size":4,"data":"0uXx8g"}},
     {"mimeType":"text/html","body":{"size":20,"data":"PHA-SGk8L3A-PGltZyBzcmM9ImNpZDppbWcxIj4"}}]},
   {"mimeType":"image/png","filename":"","headers":[{"name":"Content-ID","value":"<img1>"}],"body":{"attachmentId":"att-img","size":100}},
   {"mimeType":"application/pdf","filename":"report.pdf","headers":[{"name":"Content-Disposition","value":"attachment; filename=report.pdf"}],"body":{"attachmentId":"att-pdf","size":5000}}]}}
""";
        var g = GmailApi.ParseJson(json, full: true);
        Check(log, g.Headers["From"] == "Иван <ivan@example.com>" && g.Snippet == "Hello & welcome" && g.LabelIds.Contains("UNREAD"), $"Gmail message: from {g.Headers["From"]}, “{g.Snippet}”");
        Check(log, g.Text == "Тест" && g.Html.Contains("<p>Hi</p>"), $"bodies: text “{g.Text}” (windows-1251), html {g.Html}");
        Check(log, g.Attachments.Count == 2 && g.Attachments.Single(a => a.Name == "report.pdf").IsInline == false && g.Attachments.Single(a => a.ContentId == "img1").IsInline,
            $"attachments: {string.Join(", ", g.Attachments.Select(a => a.Name + (a.IsInline ? " (inline)" : "")))}");
        var cleaned = MimeText.Clean("<html><head><style>p{color:red}</style><script>alert(1)</script><meta http-equiv=\"refresh\" content=\"0;url=x\"></head><body><p onclick=\"evil()\">Hi</p><img src=\"cid:img1\"><a href=\"javascript:bad()\">x</a></body></html>");
        Check(log, !cleaned.Contains("<script") && !cleaned.Contains("onclick") && !cleaned.Contains("refresh") && cleaned.Contains("src=\"cid/img1\"") && !cleaned.Contains("javascript:") && cleaned.Contains("p{color:red}"),
            $"mail HTML cleaned: {cleaned}");
        Check(log, MimeText.HasRemoteContent("<img src=\"https://track.example/p.gif\">") && !MimeText.HasRemoteContent("<img src=\"cid/x\">"), "outside pictures are spotted (to hold them back)");
        var held = MimeText.HoldPictures("<p><IMG style=\"display:block\" SRC=\"https://t.example/p.gif\" srcset=\"https://t.example/p2.gif 2x\" width=1><img src=\"cid/logo\"></p>");
        Check(log, held == "<p><img data-held=\"\" style=\"display:none!important\" style=\"display:block\" data-held-SRC=\"https://t.example/p.gif\" data-held-srcset=\"https://t.example/p2.gif 2x\" width=1><img src=\"cid/logo\"></p>",
            $"held-back pictures are hidden, the mail's own (cid) stay: {held}");

        // Video downloads.
        var formats = new List<VideoDownloadService.FormatInfo>
        {
            new("18", "mp4", "avc1.42001E", "mp4a.40.2", 360, 400, 28_000_000, "https", "360p"),
            new("137", "mp4", "avc1.640028", "none", 1080, 3000, 250_000_000, "https", "1080p"),
            new("136", "mp4", "avc1.4d401f", "none", 720, 1500, 120_000_000, "https", "720p"),
            new("248", "webm", "vp9", "none", 1080, 2500, 200_000_000, "https", "1080p"),
            new("400", "mp4", "av01.0.12M.08", "none", 1440, 4000, 300_000_000, "https", "1440p"),
            new("140", "m4a", "none", "mp4a.40.2", 0, 129, 10_000_000, "https", "medium"),
            new("258", "m4a", "none", "mp4a.40.2", 0, 384, 30_000_000, "https", "high"),
            new("251", "webm", "none", "opus", 0, 130, 10_000_000, "https", "medium"),
            new("311", "mp4", "avc1.4D4020", "none", 720, 4500, 0, "m3u8_native", ""),
        };
        string P(VideoDownloadService.DownloadPlan? p) => p == null ? "none" : p.FormatList + (p.Merge ? " merge" : "") + " " + p.Label;
        Check(log, P(VideoDownloadService.Plan(formats, "1080", false)) == "137,140 merge 1080p", $"1080 without FFmpeg → {P(VideoDownloadService.Plan(formats, "1080", false))}");
        Check(log, P(VideoDownloadService.Plan(formats, "720", false)) == "136,140 merge 720p", $"720 → {P(VideoDownloadService.Plan(formats, "720", false))}");
        Check(log, P(VideoDownloadService.Plan(formats, "360", false)) == "18 360p", $"360 → the single file {P(VideoDownloadService.Plan(formats, "360", false))}");
        Check(log, P(VideoDownloadService.Plan(formats, "audio", false)) == "140 Sound only", $"sound only → stereo AAC, not 5.1: {P(VideoDownloadService.Plan(formats, "audio", false))}");
        Check(log, VideoDownloadService.Plan(formats, "1080", true)?.Video == "137", "with FFmpeg at 1080: H.264 when it's as high");
        Check(log, VideoDownloadService.FinalName("A/B: C? \"D\"", "abcdefghijk", ".mp4").EndsWith("[abcdefghijk].mp4", StringComparison.Ordinal)
                   && !VideoDownloadService.FinalName("A/B: C?", "abcdefghijk", ".mp4").Contains(':'), $"file name: {VideoDownloadService.FinalName("A/B: C? \"D\"", "abcdefghijk", ".mp4")}");
        Check(log, VideoDownloadService.ErrorText("ERROR: [youtube] abcdefghijk: Sign in to confirm you’re not a bot.").Contains("isn't a bot"), "yt-dlp's bot check in plain words");
        Check(log, VideoDownloadService.ErrorText("ERROR: [youtube] abcdefghijk: Private video. Sign in if you've been granted access") == "This video is private.", "a private video in plain words");
    }

    // ===== Snippets & prompts =====

    private static async Task Snippets144Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await PageAsync<SnippetsViewModel>(vm, "Snippets");
        Capture(window, Path.Combine(dir, "snippets-empty.png"));
        await page.AddExamplesCommand.ExecuteAsync(null);
        Check(log, page.Visible.Count >= 10, $"examples added: {page.Visible.Count}");
        await page.NewCommand.ExecuteAsync("Prompt");
        var s = page.Selected!;
        s.Title = "Review my code";
        s.Body = "Review this {{language:C#}} code for {{focus|bugs|style|speed}}:\n\n{{code}}";
        s.Tags = "ai, review";
        await Task.Delay(300);
        Check(log, page.Variables.Count == 3 && page.Variables[1].IsChoice && page.Variables[2].IsLong, $"the blanks show as fields: {string.Join(", ", page.Variables.Select(v => v.Name))}");
        page.Variables[2].Value = "int x = 1;";
        Check(log, page.Filled.Contains("for bugs:") && page.Filled.Contains("int x = 1;") && page.Filled.StartsWith("Review this C# code", StringComparison.Ordinal), $"filled: {page.Filled.Replace("\n", "⏎")}");
        page.IsEditing = false;
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "snippets-prompt.png"));
        await page.FlushAsync();
        var saved = await Svc<DataStore>().FindAsync<Snippet>(s.Id);
        Check(log, saved?.Body.Contains("{{focus|bugs|style|speed}}") == true && saved.Kind == SnippetKind.Prompt, "saved (encrypted) with its blanks");
        page.SelectFilterCommand.Execute(page.KindFilters.First(k => k.Key == "kind:Command"));
        await Task.Delay(300);
        Check(log, page.Visible.All(x => x.Kind == SnippetKind.Command) && page.Visible.Count >= 4, $"Commands filter: {page.Visible.Count}");
        page.Selected = page.Visible.First(x => x.Language == "powershell");
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "snippets-command.png"));
        page.Search = "docker";
        page.SelectFilterCommand.Execute(page.AllFilter);
        await Task.Delay(300);
        Check(log, page.Visible.Count == 1, $"search “docker”: {page.Visible.Count}");
        page.Search = "";
        page.Selected = null;
        page.IsCards = false;
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "snippets-list.png"));
        page.IsCards = true;
    }

    // ===== Cheat sheets =====

    private static async Task Cheats144Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await PageAsync<CheatSheetsViewModel>(vm, "Cheats");
        Check(log, page.Selected?.TemplateKey == "satchel" && page.Sections.Count >= 8, $"Satchel's own shortcuts are the first sheet ({page.Sections.Count} sections)");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "cheats-satchel.png"));
        foreach (var t in CheatSheetTemplates.All) await page.NewFromTemplateCommand.ExecuteAsync(t);
        Check(log, page.Sheets.Count == CheatSheetTemplates.All.Count + 1, $"every ready-made sheet added: {page.Sheets.Count - 1}");
        page.OpenCommand.Execute(page.Sheets.First(s => s.TemplateKey == "windows"));
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "cheats-windows.png"));
        page.OpenCommand.Execute(page.Sheets.First(s => s.TemplateKey == "git"));
        page.Search = "commit";
        await Task.Delay(300);
        Check(log, page.Sections.Sum(s => s.Rows.Count) >= 4, $"search “commit” in Git: {page.MatchText}");
        page.SearchAll = true;
        page.Search = "undo";
        await Task.Delay(300);
        Check(log, page.Sections.Select(s => s.Sheet).Distinct().Count() >= 3, $"“undo” in every sheet: {page.MatchText} in {string.Join(", ", page.Sections.Select(s => s.Sheet).Distinct())}");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "cheats-search-all.png"));
        page.Search = "";
        page.SearchAll = false;
        page.OpenCommand.Execute(page.Sheets.First(s => s.TemplateKey == "poker"));
        page.IsEditing = true;
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "cheats-edit.png"));
        page.Selected!.Content += "\n# Mine\nCtrl+Alt+P | My own key\n";
        await Task.Delay(400);
        Check(log, page.Sections.Any(s => s.Title == "Mine"), "edits show in the preview at once");
        page.IsEditing = false;
        // One page, as a PDF.
        var pdf = Path.Combine(dir, "poker-sheet.pdf");
        var ok = await HtmlPdf.SaveAsync(CheatSheetsViewModel.PrintHtml(page.Selected, page.Selected.Content), pdf, "A4", landscape: true);
        Check(log, ok && File.Exists(pdf) && new FileInfo(pdf).Length > 10_000, $"the sheet as a PDF: {(File.Exists(pdf) ? new FileInfo(pdf).Length : 0)} bytes");
        if (File.Exists(pdf))
        {
            var text = Encoding.Latin1.GetString(File.ReadAllBytes(pdf));
            int pages = System.Text.RegularExpressions.Regex.Matches(text, @"/Type\s*/Page[^s]").Count;
            Check(log, pages == 1, $"on one page ({pages})");
        }
        await page.FlushAsync();
    }

    // ===== Recipe book =====

    private static async Task Recipes144Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await PageAsync<RecipesViewModel>(vm, "Recipes");
        Capture(window, Path.Combine(dir, "recipes-empty.png"));
        var dialogs = Svc<DialogService>();
        _ = page.NewCommand.ExecuteAsync(null);
        var d = await WaitDialog<RecipeDialogViewModel>(dialogs);
        Check(log, d != null, "New recipe opens the recipe form");
        if (d == null) return;
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "recipes-dialog.png"));
        d.Title = "Shopska salad";
        d.Servings = 2;
        d.PrepMinutes = 15;
        d.Course = "Salad";
        d.Cuisine = "Bulgarian";
        d.Tags = "quick, vegetarian";
        d.Ingredients = "## Vegetables\n2 tomatoes\n1 cucumber\n½ onion\n## Dressing\n2 tbsp sunflower oil\n1 tsp vinegar\n100 g sirene\nsalt to taste";
        d.Steps = "Chop the tomatoes, the cucumber and the onion.\nDress with the oil, vinegar and salt, and let it stand 5 minutes.\nGrate the sirene on top.";
        d.Notes = "Roasted peppers make it better.";
        d.SaveCommand.Execute(null);
        await Until(() => page.Current != null);
        Check(log, page.Current?.Title == "Shopska salad" && page.Ingredients.Count == 9 && page.Ingredients.Count(i => i.IsHeading) == 2, $"saved and open: {page.Ingredients.Count} ingredient rows");
        Check(log, page.Steps.Count == 3 && page.Steps[1].Timers.Count == 1 && page.Steps[1].Timers[0].Seconds == 300, "a timer button on the step that says “5 minutes”");
        page.Servings = 4;
        await Task.Delay(200);
        Check(log, page.Ingredients[1].Text == "4 tomatoes" && page.Ingredients[3].Text == "1 onion" && page.Ingredients[7].Text == "200 g sirene", $"4 servings: {string.Join(" · ", page.Ingredients.Select(i => i.Text))}");
        page.Units = "us";
        await Task.Delay(200);
        Check(log, page.Ingredients[7].Text.Contains("oz"), $"US units: {page.Ingredients[7].Text}");
        page.Units = "";
        page.Ingredients[1].IsChecked = true;
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "recipes-recipe.png"));
        // Cooked it.
        _ = page.CookedItCommand.ExecuteAsync(null);
        if (await WaitDialog<CookedDialogViewModel>(dialogs) is { } cooked)
        {
            cooked.RateCommand.Execute(4);
            cooked.Note = "Perfect with grilled meat";
            await Task.Delay(300);
            Capture(window, Path.Combine(dir, "recipes-cooked.png"));
            cooked.SaveCommand.Execute(null);
        }
        await Until(() => page.Cooked.Count == 1);
        Check(log, page.Cooked.Count == 1 && page.Current!.CookedCount == 1 && page.Current.Rating == 4, $"cooked it: {page.Current?.CookedText}, rating {page.Current?.Rating}");
        // The shopping list.
        await page.AddToShoppingListCommand.ExecuteAsync(null);
        var shopping = await Svc<DataStore>().RunAsync(db =>
        {
            var ids = db.TaskLists.ToList().Where(l => l.Name == "Shopping").Select(l => l.Id).ToList();
            return db.Tasks.Where(t => t.ListId != null && ids.Contains(t.ListId.Value)).ToList().Select(t => t.Title).ToList();
        });
        Check(log, shopping.Count == 6 && shopping.Contains("2 cucumbers") && !shopping.Contains("4 tomatoes"), $"shopping list (ticked ones left out): {string.Join(", ", shopping)}");
        await page.AddToShoppingListCommand.ExecuteAsync(null);
        int lists = await Svc<DataStore>().RunAsync(db => db.TaskLists.ToList().Count(l => l.Name == "Shopping"));
        Check(log, lists == 1, $"a second time it adds to the same Shopping list ({lists} lists)");
        // Cook mode.
        page.StartCookingCommand.Execute(null);
        page.NextStepCommand.Execute(null);
        await Task.Delay(500);
        Check(log, page.IsCooking && page.StepIndex == 1 && page.CurrentStep?.Number == 2, $"cook mode: {page.StepCounter}");
        Capture(window, Path.Combine(dir, "recipes-cook.png"));
        page.StopCookingCommand.Execute(null);
        page.CloseCommand.Execute(null);
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "recipes-book.png"));
        page.Search = "sirene";
        await Task.Delay(200);
        Check(log, page.Visible.Count == 1, "search finds a recipe by an ingredient");
        page.Search = "";
    }

    // ===== Bucket list & countdowns =====

    private static async Task Bucket144Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await PageAsync<BucketViewModel>(vm, "Bucket");
        Capture(window, Path.Combine(dir, "bucket-empty.png"));
        var dialogs = Svc<DialogService>();
        page.NewTitle = "Walk the Camino de Santiago";
        await page.QuickAddCommand.ExecuteAsync(null);
        Check(log, page.Selected?.Title == "Walk the Camino de Santiago" && page.Total == 1, "typed in the box and added");
        page.Selected!.Category = "Travel";
        page.Selected.Emoji = "🥾";
        page.Selected.TargetYear = DateTime.Today.Year + 1;
        _ = page.AddIdeaCommand.ExecuteAsync(null);
        if (await WaitDialog<BucketIdeasDialogViewModel>(dialogs) is { } ideas)
        {
            foreach (var i in ideas.Ideas.Take(5)) ideas.ToggleCommand.Execute(i);
            await Task.Delay(300);
            Capture(window, Path.Combine(dir, "bucket-ideas.png"));
            ideas.AddCommand.Execute(null);
        }
        await Until(() => page.Total == 6);
        Check(log, page.Total == 6, $"five ideas picked: {page.Total} on the list");
        // Done!
        var item = page.Visible.First(i => i.Title.Contains("northern lights"));
        _ = page.MarkDoneCommand.ExecuteAsync(item);
        if (await WaitDialog<BucketDoneDialogViewModel>(dialogs) is { } done)
        {
            done.Note = "Tromsø, green and purple skies at 2 am";
            done.SaveCommand.Execute(null);
        }
        await Until(() => page.DoneCount == 1);
        Check(log, page.DoneCount == 1 && item.IsDone && item.DoneAt?.Date == DateTime.Today && page.ProgressText == "1 of 6 done", $"ticked off: {page.ProgressText}");
        Capture(window, Path.Combine(dir, "bucket-done.png"));
        // A countdown to it.
        page.Selected = page.Visible.First(i => i.Title.StartsWith("Walk", StringComparison.Ordinal));
        _ = page.CountDownToCommand.ExecuteAsync(null);
        if (await WaitDialog<CountdownDialogViewModel>(dialogs) is { } cd)
        {
            cd.Date = DateTime.Today.AddDays(40);
            cd.SaveCommand.Execute(null);
        }
        await Until(() => page.Countdowns.Count == 1);
        Check(log, page.Countdowns.Count == 1 && page.Countdowns[0].DaysLeft == 40 && page.Selected?.CountdownId == page.Countdowns[0].Id, $"countdown made: {page.Countdowns.FirstOrDefault()?.DaysText}");
        _ = page.NewCountdownCommand.ExecuteAsync(null);
        if (await WaitDialog<CountdownDialogViewModel>(dialogs) is { } cd2)
        {
            cd2.Title = "Champions League final";
            cd2.Emoji = "🏁";
            cd2.Date = DateTime.Today.AddDays(9);
            cd2.SaveCommand.Execute(null);
        }
        await Until(() => page.Countdowns.Count == 2);
        Check(log, page.Countdowns.Count == 2 && page.Countdowns[0].Title == "Champions League final", "a second countdown, soonest first");
        page.Filter = "all";
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "bucket.png"));
        page.Selected = null;
        page.Filter = "done";
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "bucket-done-list.png"));
        page.Filter = "todo";
    }

    // ===== Learning =====

    private static async Task Learning144Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var deck = new Deck { Name = "Spanish verbs", Color = "orange" };
        await store.AddAsync(deck);
        await store.AddRangeAsync(Enumerable.Range(1, 6).Select(i => new Flashcard { DeckId = deck.Id, Front = $"verb {i}", Back = $"word {i}", DueAt = DateTime.Now.AddDays(i % 2 == 0 ? -1 : 2) }));
        var page = await PageAsync<LearningViewModel>(vm, "Learning");
        Capture(window, Path.Combine(dir, "learning-empty.png"));
        var dialogs = Svc<DialogService>();
        _ = page.NewCourseCommand.ExecuteAsync(null);
        if (await WaitDialog<CourseDialogViewModel>(dialogs) is { } d)
        {
            d.Title = "Spanish A2";
            d.Provider = "Duolingo";
            d.Skill = "Spanish";
            d.LessonsTotal = 20;
            d.HoursEstimate = 30;
            d.Status = LearningViewModel.Statuses.First(s => s.Value == CourseStatus.Active);
            await Task.Delay(300);
            Capture(window, Path.Combine(dir, "learning-dialog.png"));
            d.SaveCommand.Execute(null);
        }
        await Until(() => page.Selected != null);
        var course = page.Selected!;
        Check(log, course.Title == "Spanish A2" && course.StartedAt?.Date == DateTime.Today, "course added (studying since today)");
        await page.LessonDoneCommand.ExecuteAsync(null);
        await page.LessonDoneCommand.ExecuteAsync(null);
        Check(log, course.LessonsDone == 2 && Math.Abs(course.Progress - 0.1) < 0.001, $"lessons: {course.ProgressText}");
        // The timer: started 40 minutes ago (as if), then stopped.
        await page.StartTimerCommand.ExecuteAsync(course);
        Svc<SettingsService>().Current.StudyTimerStart = DateTime.Now.AddMinutes(-40);
        Check(log, page.IsTimerRunning && page.RunningCourse?.Id == course.Id, "the study timer runs");
        await page.StopTimerCommand.ExecuteAsync(null);
        await Until(() => page.Sessions.Count == 1);
        Check(log, page.Sessions.Count == 1 && page.Sessions[0].Minutes == 40 && !page.IsTimerRunning, $"stopped → logged {page.Sessions.FirstOrDefault()?.MinutesText}");
        _ = page.LogSessionCommand.ExecuteAsync(null);
        if (await WaitDialog<StudySessionDialogViewModel>(dialogs) is { } s)
        {
            // the day before the timer's session (just after midnight, that one is yesterday's: it started 40 minutes ago)
            s.Date = (page.Sessions.FirstOrDefault()?.Date ?? DateTime.Today).Date.AddDays(-1);
            s.SetMinutesCommand.Execute(45);
            s.Note = "Past tense";
            s.SaveCommand.Execute(null);
        }
        await Until(() => page.Sessions.Count == 2);
        Check(log, page.Sessions.Count == 2 && page.StreakText == "2 days in a row", $"logged by hand: {page.WeekText} this week, {page.StreakText}");
        // Links: the deck.
        _ = page.AddDeckCommand.ExecuteAsync(null);
        if (await WaitDialog<PickDialogViewModel>(dialogs) is { } pick) pick.PickCommand.Execute(pick.Options.First());
        await Until(() => page.Links.Count == 1);
        Check(log, page.Links.Count == 1 && page.Links[0].Subtitle.Contains("6 cards") && page.Links[0].Subtitle.Contains("3 due"), $"deck linked: {page.Links.FirstOrDefault()?.Subtitle}");
        // A playlist page (parsed offline).
        var html = """<html><head><meta property="og:title" content="Spanish course - YouTube"></head><script>var ytInitialData = {"x":[{"playlistVideoRenderer":{"videoId":"aaaaaaaaaa1","thumbnail":{},"title":{"runs":[{"text":"Lesson 1 \u2013 Hola"}]}}},{"playlistVideoRenderer":{"videoId":"aaaaaaaaaa2","title":{"runs":[{"text":"Lesson 2"}]}}}]};</script></html>""";
        var m = System.Text.RegularExpressions.Regex.Matches(html, "\"playlistVideoRenderer\"\\s*:\\s*\\{\\s*\"videoId\"\\s*:\\s*\"([A-Za-z0-9_-]{11})\"");
        Check(log, m.Count == 2 && YouTubePlaylists.ListId("https://www.youtube.com/watch?v=abc&list=PLx1234567890abc") == "PLx1234567890abc", "playlist ids read (watch?v=…&list=…)");
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "learning-course.png"));
        page.CloseCommand.Execute(null);
        await page.StartTimerCommand.ExecuteAsync(course);
        await Task.Delay(1200);
        Capture(window, Path.Combine(dir, "learning.png"));
        await page.StopTimerCommand.ExecuteAsync(null);
    }

    // ===== Mail (from the copy on this PC) =====

    private static async Task Mail144Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        bool online = settings.OnlineFeatures;
        settings.OnlineFeatures = false; // no Google here: the page works from the copy
        try
        {
            var page = await PageAsync<MailViewModel>(vm, "Mail");
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "mail-setup.png"));
            Check(log, page.NeedsApp, "without a Google app: the setup screen");
            _ = page.SetUpGoogleCommand.ExecuteAsync(null);
            if (await WaitDialog<GoogleSetupDialogViewModel>(Svc<DialogService>()) is { } setup)
            {
                await Task.Delay(400);
                Capture(window, Path.Combine(dir, "mail-google-setup.png"));
                var app = GoogleApp.FromJson("""{"installed":{"client_id":"123-abc.apps.googleusercontent.com","project_id":"satchel","client_secret":"GOCSPX-test","redirect_uris":["http://localhost"]}}""");
                Check(log, app?.ClientId == "123-abc.apps.googleusercontent.com" && app.ClientSecret == "GOCSPX-test", "the JSON file Google gives is read");
                setup.ClientId = app!.ClientId;
                setup.ClientSecret = app.ClientSecret;
                await setup.SaveCommand.ExecuteAsync(null);
            }
            // The sign-in dialog would open the browser (offline here it says so) — close it if it came up.
            await Task.Delay(500);
            foreach (var d in Svc<DialogService>().Dialogs.ToList()) d.Cancel();
            await Task.Delay(300);

            // Two accounts with some mail, as a sync would have left them.
            var store = Svc<DataStore>();
            var a1 = new MailAccount { Email = "me@gmail.com", DisplayName = "Me", Color = "sky", HistoryId = "100", LastSyncAt = DateTime.Now,
                LabelsJson = JsonSerializer.Serialize(new List<MailLabel> { new() { Id = "INBOX", Name = "INBOX", Type = "system", Unread = 2 }, new() { Id = "Label_1", Name = "Receipts", Type = "user" } }) };
            var a2 = new MailAccount { Email = "work@gmail.com", DisplayName = "Me at work", Color = "rose", HistoryId = "200", LastSyncAt = DateTime.Now,
                LabelsJson = JsonSerializer.Serialize(new List<MailLabel> { new() { Id = "INBOX", Name = "INBOX", Type = "system", Unread = 1 } }) };
            await store.AddAsync(a1);
            await store.AddAsync(a2);
            MailMessage Msg(MailAccount a, string id, string thread, string from, string subject, string body, int hoursAgo, params string[] labels) => new()
            {
                AccountId = a.Id, RemoteId = id, ThreadId = thread, From = from, To = a.Email, Subject = subject, Snippet = MimeText.HtmlToText(body).Replace('\n', ' '),
                BodyHtml = body.StartsWith('<') ? body : "", BodyText = body.StartsWith('<') ? "" : body, HasBody = true, Date = DateTime.Now.AddHours(-hoursAgo),
                Labels = MailMessage.JoinLabels(labels), HeadersJson = JsonSerializer.Serialize(new MailHeaders { MessageId = $"<{id}@mail>" })
            };
            await store.AddRangeAsync(new[]
            {
                Msg(a1, "m1", "t1", "Ana Petrova <ana@example.com>", "Trip to Plovdiv", "Hi!\n\nAre we still on for Saturday? I booked the train.\n\nAna", 30, "INBOX"),
                Msg(a1, "m2", "t1", "Me <me@gmail.com>", "Re: Trip to Plovdiv", "Yes! See you at 9.\n\n> Are we still on for Saturday?", 26, "SENT"),
                Msg(a1, "m3", "t1", "Ana Petrova <ana@example.com>", "Re: Trip to Plovdiv", "<div style=\"font-family:Georgia\"><p>Great — <b>platform 3</b>.</p><img src=\"https://tracker.example/pixel.gif\"><p><a href=\"https://bdz.bg\">Timetable</a></p></div>", 2, "INBOX", "UNREAD"),
                Msg(a1, "m4", "t2", "Shop <orders@shop.example>", "Your order has shipped", "<table><tr><td><h2>On its way</h2><p>Order 1042 ships today.</p></td></tr></table>", 5, "INBOX", "Label_1"),
                Msg(a2, "w1", "t3", "Boss <boss@work.example>", "Q4 planning", "Please send your numbers by Friday.", 1, "INBOX", "UNREAD", "STARRED"),
                Msg(a2, "w2", "t4", "HR <hr@work.example>", "Holiday calendar", "The office is closed on 24–26 Dec.", 50, "INBOX"),
            });
            vm.Shell!.NavigateTo("Dashboard");
            await Task.Delay(400);
            page = await PageAsync<MailViewModel>(vm, "Mail", null, 400);
            var loaded = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 80 && page.Accounts.Count < 2; i++) await Task.Delay(100);
            log.AppendLine($"  (the two accounts were there after {400 + loaded.ElapsedMilliseconds} ms)");
            await Task.Delay(400);
            Check(log, page.HasApp && page.Accounts.Count == 2 && page.IsSetUp, $"two accounts: {string.Join(", ", page.Accounts.Select(a => a.Account.Email))}");
            await page.SelectFolderCommand.ExecuteAsync(page.AllInboxes);
            await Task.Delay(300);
            Check(log, page.Messages.Count == 4 && page.Messages[0].RemoteId == "w1", $"all inboxes, one row per conversation, newest first: {string.Join(", ", page.Messages.Select(m => m.RemoteId + (m.IsThread ? "×" + m.ThreadCount : "")))}");
            Check(log, page.Messages.First(m => m.ThreadId == "t1").ThreadCount == 3 && page.Messages.First(m => m.ThreadId == "t1").IsUnread, "the trip conversation: 3 messages, unread");
            Check(log, page.AllInboxes.Count == 3, $"unread across the accounts: {page.AllInboxes.Count}");
            await page.OpenCommand.ExecuteAsync(page.Messages.First(m => m.ThreadId == "t1"));
            await Until(() => page.Thread.Count == 3, 60);
            Check(log, page.Thread.Count == 3 && page.HasBlockedPictures, "the conversation opens from the copy (offline), with the outside picture held back");
            await Task.Delay(2500);
            Capture(window, Path.Combine(dir, "mail-reading.png"));
            await CaptureWeb(window, Path.Combine(dir, "mail-reading.web.png"));
            page.ReplyCommand.Execute(null);
            await Task.Delay(500);
            Check(log, page.Compose is { } c && c.To.Contains("ana@example.com") && c.Subject == "Re: Trip to Plovdiv" && c.InReplyTo == "<m3@mail>" && c.Body.Contains("> Great"),
                $"reply: to {page.Compose?.To}, “{page.Compose?.Subject}”, quoting the last message");
            await page.Compose!.SuggestAsync("To", "an");
            Check(log, page.Compose.Suggestions.Any(s => s.Contains("ana@example.com")), $"address suggestions: {string.Join(", ", page.Compose.Suggestions)}");
            page.Compose.ClearSuggestions();
            Capture(window, Path.Combine(dir, "mail-reply.png"));
            await page.Compose.SendCommand.ExecuteAsync(null);
            Check(log, page.Compose?.Error.StartsWith("Not sent", StringComparison.Ordinal) == true, $"offline: not sent, and it says so ({page.Compose?.Error})");
            page.Compose = null;
            // One account's folder, and a label.
            var work = page.Accounts.First(a => a.Account.Email == "work@gmail.com");
            await page.SelectFolderCommand.ExecuteAsync(work.Folders.First(f => f.LabelId == "STARRED"));
            await Task.Delay(300);
            Check(log, page.Messages.Count == 1 && page.Messages[0].RemoteId == "w1", "work → Starred");
            await page.SelectFolderCommand.ExecuteAsync(page.Accounts.First(a => a.Account.Email == "me@gmail.com").Labels.First());
            await Task.Delay(300);
            Check(log, page.Messages.Count == 1 && page.Messages[0].RemoteId == "m4", "a label of your own");
            page.Search = "numbers";
            await page.SelectFolderCommand.ExecuteAsync(page.AllInboxes);
            page.Search = "numbers";
            await Task.Delay(400);
            Check(log, page.Messages.Count == 1 && page.Messages[0].RemoteId == "w1", "typing filters the copy (offline search)");
            page.Search = "";
            // Mail → task, → note.
            await page.OpenCommand.ExecuteAsync(page.Messages.First(m => m.RemoteId == "w1"));
            await Until(() => page.Thread.Count == 1);
            await page.ToTaskCommand.ExecuteAsync(null);
            await page.ToNoteCommand.ExecuteAsync(null);
            var (task, note) = await store.RunAsync(db => (db.Tasks.ToList().FirstOrDefault(t => t.Title == "Q4 planning"), db.Notes.ToList().FirstOrDefault(n => n.Title == "Q4 planning")));
            Check(log, task?.Notes.Contains("mail.google.com/mail/u/work%40gmail.com/#all/t4") == false && task?.Notes.Contains("#all/t3") == true && note?.PlainText.Contains("send your numbers") == true,
                "mail → a task (with a link back to Gmail) and → a note");
            page.NewMessageCommand.Execute(null);
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "mail-compose.png"));
            page.Compose = null;
        }
        finally
        {
            settings.OnlineFeatures = online;
        }
    }

    // ===== video downloads =====

    private static async Task Downloads144Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var downloads = Svc<VideoDownloadService>();
        var settings = Svc<SettingsService>().Current;
        var store = Svc<DataStore>();
        var folder = Path.Combine(dir, "downloads");
        downloads.SetFolder(folder);
        Check(log, downloads.Folder == folder && downloads.FolderProblem(create: true) == null && Directory.Exists(folder), $"downloads folder: {downloads.Folder}");
        // A folder on a drive that isn't there.
        var old = settings.VideoDownloadFolder;
        settings.VideoDownloadFolder = "Q:\\Satchel downloads";
        Check(log, downloads.FolderProblem(create: true)?.Contains("isn't connected") == true || Directory.Exists("Q:\\"), $"an unplugged drive is reported: {downloads.FolderProblem(create: true)}");
        settings.VideoDownloadFolder = old;

        const string id = "aqz-KE-bpKQ";
        var video = new Video { YoutubeId = id, Title = "Big Buck Bunny 60fps 4K - Official Blender Foundation Short Film", Author = "Blender", IsSaved = true, State = VideoState.Seen };
        await store.AddAsync(video);
        var videos = await PageAsync<VideosViewModel>(vm, "Videos", "Downloads", 1200);
        var mine = () => vm.Shell!.GetPage<VideosViewModel>("Videos")!.Visible.Concat(vm.Shell!.GetPage<VideosViewModel>("Videos")!.Sections.SelectMany(s => s.Items)).FirstOrDefault(v => v.YoutubeId == id);

        string? file = null;
        bool standIn = false; // a ready-made file instead of a real download (its own size, not 480p)
        if (downloads.Tools.IsReady && settings.OnlineFeatures)
        {
            log.AppendLine("  tools: " + await downloads.Tools.DescribeAsync());
            var job = downloads.Enqueue((await store.FindAsync<Video>(video.Id))!, "480");
            Check(log, job != null, "queued (480p)");
            var progress = new List<double>();
            for (int i = 0; i < 600 && job!.IsActive; i++)
            {
                await Task.Delay(500);
                if (job.State == DownloadState.Downloading) progress.Add(job.Progress);
                if (i == 12) Capture(window, Path.Combine(dir, "downloads-progress.png"));
            }
            Check(log, job!.State == DownloadState.Ready, $"downloaded: {job.State} — {job.Status} {job.Error}");
            Check(log, progress.Count > 3 && progress.Max() > 0.5, $"progress was reported ({progress.Count} updates, up to {(progress.Count > 0 ? progress.Max() : 0):P0})");
            var row = await store.FindAsync<Video>(video.Id);
            file = row == null ? null : downloads.RecordedPath(row);
            Check(log, row?.DownloadFile.EndsWith($"[{id}].mp4", StringComparison.Ordinal) == true && row.DownloadQuality == "480p" && row.DownloadBytes > 20_000_000 && File.Exists(file),
                $"recorded: {row?.DownloadFile} ({row?.DownloadQuality}, {Format.Bytes(row?.DownloadBytes ?? 0)})");
            Check(log, !Directory.Exists(Path.Combine(folder, VideoDownloadService.PartialFolderName, id)), "the unfinished parts are cleaned up");
        }
        else
        {
            // No tools here: a ready-made file stands in for the download.
            var sample = Environment.GetEnvironmentVariable("SATCHEL_TEST_VIDEO");
            log.AppendLine($"  (tools not set up — using {sample})");
            if (sample != null && File.Exists(sample))
            {
                file = Path.Combine(folder, VideoDownloadService.FinalName(video.Title, id, ".mp4"));
                File.Copy(sample, file, true);
                standIn = true;
                await downloads.RelinkAsync((await store.FindAsync<Video>(video.Id))!, file);
                if (vm.Shell!.GetPage<VideosViewModel>("Videos") is { } page)
                    await (Task)typeof(VideosViewModel).GetMethod("LoadAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(page, null)!;
                log.AppendLine($"  stand-in linked: {mine()?.DownloadFile} ({mine()?.IsDownloaded})");
            }
        }
        if (file == null || !File.Exists(file)) { Check(log, false, "no downloaded file to test with"); return; }

        // Playing the file (offline: online features off).
        bool online = settings.OnlineFeatures;
        settings.OnlineFeatures = false;
        try
        {
            vm.Shell!.NavigateTo("Dashboard");
            await Task.Delay(300);
            videos = await PageAsync<VideosViewModel>(vm, "Videos", video.Id, 1500);
            Check(log, videos.IsPlayingOffline && videos.PlayingFile == file, $"plays from the file: {videos.PlayingFile}");
            await Task.Delay(4000);
            var player = FindVisuals<YouTubePlayer>(window).FirstOrDefault(p => p.IsVisible);
            async Task<JsonElement?> Decoded()
            {
                var r = player == null ? null : await player.EvalAsync("decoded()");
                if (r == null || r == "null") return null;
                var inner = JsonSerializer.Deserialize<string>(r);
                return inner == null ? null : JsonDocument.Parse(inner).RootElement.Clone();
            }
            var st = await Decoded();
            log.AppendLine("  player: " + st);
            Check(log, st is { } a && a.GetProperty("mode").GetString() == "file" && a.GetProperty("d").GetDouble() > 600 && a.GetProperty("t").GetDouble() > 0.5
                       && (standIn ? a.GetProperty("w").GetInt32() > 0 : a.GetProperty("w").GetInt32() == 854),
                standIn ? "the file plays (10:35 long, its own size, time moving)" : "the file plays (10:35 long, 854×480, time moving)");
            Check(log, st is { } b && b.GetProperty("a").GetInt64() > 0 && b.GetProperty("vb").GetInt64() > 0, "both sound and picture are decoded");
            player?.Seek(300);
            await Task.Delay(2500);
            var st2 = await Decoded();
            double t2 = st2?.GetProperty("t").GetDouble() ?? 0;
            Check(log, t2 is > 299 and < 310, $"seeking to 5:00 works (range requests): t = {t2:0.0}");
            await CaptureWeb(window, Path.Combine(dir, "downloads-playing.web.png"), w => w.Parent is YouTubePlayer);
            Capture(window, Path.Combine(dir, "downloads-playing.png"));
            await videos.ClosePlayerCommand.ExecuteAsync(null);
            await Task.Delay(800);
        }
        finally
        {
            settings.OnlineFeatures = online;
        }

        // Moved inside the folder: found again by its id.
        var row2 = (await store.FindAsync<Video>(video.Id))!;
        var moved = Path.Combine(folder, "Films", Path.GetFileName(file));
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        File.Move(file, moved);
        var (state, path) = await downloads.CheckAsync(row2);
        Check(log, state == DownloadState.Ready && path == moved && row2.DownloadFile == Path.Combine("Films", Path.GetFileName(file)), $"moved into a subfolder → found again: {row2.DownloadFile}");
        // Gone from the folder: missing, then found in another folder.
        var elsewhere = Path.Combine(dir, "backup drive", "videos");
        Directory.CreateDirectory(elsewhere);
        File.Move(moved, Path.Combine(elsewhere, Path.GetFileName(file)));
        (state, _) = await downloads.CheckAsync(row2);
        Check(log, state == DownloadState.Missing, "moved out of the folder → missing");
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(300);
        videos = await PageAsync<VideosViewModel>(vm, "Videos", "Downloads", 1500);
        await Until(() => mine()?.IsDownloadMissing == true);
        Check(log, mine()?.IsDownloadMissing == true && videos.MissingCount == 1 && mine()?.DownloadBadgeText == "Missing", $"the card says Missing ({mine()?.DownloadBadgeText}), {videos.MissingCount} missing");
        Capture(window, Path.Combine(dir, "downloads-missing.png"));
        // Offline and missing: the player explains instead of failing.
        settings.OnlineFeatures = false;
        await videos.PlayCommand.ExecuteAsync(mine());
        await Task.Delay(1200);
        Check(log, !videos.IsPlayingOffline && mine()?.IsDownloadMissing == true, "playing a missing download offline: it explains (no crash)");
        Capture(window, Path.Combine(dir, "downloads-missing-offline.png"));
        await videos.ClosePlayerCommand.ExecuteAsync(null);
        settings.OnlineFeatures = online;
        int found = await downloads.FindInFolderAsync([mine()!], Path.Combine(dir, "backup drive"));
        Check(log, found == 1 && mine()?.IsDownloaded == true && Path.IsPathRooted(mine()!.DownloadFile), $"Look in a folder… finds it ({mine()?.DownloadFile})");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "downloads.png"));
        // Delete the downloaded copy.
        var del = await downloads.DeleteAsync(mine()!);
        Check(log, del && !File.Exists(Path.Combine(elsewhere, Path.GetFileName(file))) && !mine()!.HasDownload, "Delete the downloaded file: gone, the video stays");
    }

    // ===== search, the dashboard, Today =====

    private static async Task Integration144Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var index = await Svc<SearchService>().BuildIndexAsync();
        foreach (var kind in new[] { "Mail", "Prompt", "Recipe", "Cheat sheet", "Bucket list", "Course", "Countdown" })
            Check(log, index.Any(r => r.Kind == kind), $"search knows: {kind} ({index.Count(r => r.Kind == kind)})");
        var hits = SearchService.Filter(index, "plovdiv");
        Check(log, hits.Any(h => h.Page == "Mail" && h.Parameter is MailTarget), "searching finds mail and opens the message");
        var today = await PageAsync<TodayViewModel>(vm, "Today");
        await Until(() => today.Upcoming.Count > 0, 20);
        if (today.Upcoming.Count == 0)
        {
            try { await today.RefreshCommand.ExecuteAsync(null); log.AppendLine($"  (Today refreshed by hand: {today.Upcoming.Count})"); }
            catch (Exception ex) { log.AppendLine("  Today failed to load: " + ex); }
        }
        Check(log, today.Upcoming.Count == 2 && today.Upcoming[0].Title == "Champions League final", $"Today shows the countdowns coming up: {string.Join(", ", today.Upcoming.Select(c => c.Title + " " + c.DaysText))}");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "today.png"));
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard");
        foreach (var key in new[] { "mail", "learning", "countdowns" })
            if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == key) is { } hidden) dash.ShowWidgetCommand.Execute(hidden);
        await dash.RefreshAsync();
        await Task.Delay(800);
        var mail = dash.Widgets.OfType<MailWidget>().FirstOrDefault();
        var learning = dash.Widgets.OfType<LearningWidget>().FirstOrDefault();
        Check(log, mail != null && mail.Items.Count >= 1 && mail.Summary == "3 unread in the inboxes", $"mail widget: {mail?.Summary}, {mail?.Items.Count} shown");
        Check(log, learning != null && learning.Items.Count == 1 && learning.WeekText.Contains("studied this week"), $"learning widget: {learning?.WeekText}");
        Capture(window, Path.Combine(dir, "dashboard.png"));
        // Privacy: a private Learning tab takes its courses out of search while hidden.
        var privacy = Svc<PrivacyService>();
        privacy.SetTabPrivate("Learning", true, "Learning");
        await Task.Delay(800);
        if (PrivacyState.ShowPrivate) await privacy.ToggleVisibleAsync();
        await Task.Delay(800);
        var hidden2 = await Svc<SearchService>().BuildIndexAsync();
        Check(log, hidden2.All(r => r.Kind != "Course") && !vm.Shell!.CanOpen("Learning"), "a private Learning tab: courses out of search, tab hidden");
        privacy.SetTabPrivate("Learning", false, "Learning");
        await Task.Delay(800);
    }
}
#endif
