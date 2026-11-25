#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// Version 1.5.17, cheat sheets. <c>--debug-v1517-perf &lt;dir&gt;</c> times what the user found laggy: opening the tab, switching
/// sheets, searching, editing, a window that changes width, scrolling. Each step is timed until the UI thread has laid out and
/// drawn it (<see cref="Frame150"/>), with the number of elements on the page, so the numbers before and after a change can be
/// compared. Only the page's public commands are used. Made-up content only.
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>A long made-up sheet: sections of keys, commands, terms and notes.</summary>
    private static CheatSheet LongSheet1517(string title, int sections, int rows)
    {
        var sb = new StringBuilder();
        string[] verbs = ["Open", "Close", "Move", "Copy", "Rename", "Find", "Replace", "Select", "Fold", "Run"];
        string[] things = ["the file under the cursor", "every marked line", "the window to the other screen", "what was cut last", "the whole word, and the space after it", "the tool panel"];
        for (int s = 0; s < sections; s++)
        {
            sb.Append("# Part ").Append(s + 1).Append('\n');
            for (int r = 0; r < rows; r++)
            {
                string what = $"{verbs[(s + r) % verbs.Length]} {things[(s * 3 + r) % things.Length]} ({s + 1}.{r + 1})";
                sb.Append((r % 4) switch
                {
                    0 => $"Ctrl+Shift+{(char)('A' + (s + r) % 26)} | {what}",
                    1 => $"git tide --level={s}.{r} <harbour> | {what}",
                    2 => $"A term of its own {r} | {what}",
                    _ => r % 8 == 3 ? $"> A note about part {s + 1}, line {r + 1}" : $"Alt+{r % 10} / Ctrl+K Ctrl+{(char)('A' + r % 26)} | {what}"
                }).Append('\n');
            }
            sb.Append('\n');
        }
        return new CheatSheet { Title = title, Content = sb.ToString(), Color = "sky" };
    }

    private static async Task V1517PerfAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();
        void Save() => File.WriteAllText(Path.Combine(dir, "perf.txt"), log.ToString());
        var settings = Svc<SettingsService>().Current;
        settings.OnlineFeatures = false;
        settings.HiddenTabs = "";
        settings.AutoLockMinutes = 0;
        settings.LockOnSessionLock = false;
        window.WindowState = WindowState.Normal;
        window.Width = 2200;
        window.Height = 1300;
        await Task.Delay(800);
        var store = Svc<DataStore>();
        int order = 0;
        foreach (var t in CheatSheetTemplates.All)
            await store.AddAsync(new CheatSheet { Title = t.Title, Description = t.Description, Icon = t.Icon, Color = t.Color, Columns = t.Columns, Content = t.Content.Trim() + "\n", TemplateKey = t.Key, SortOrder = order++ });
        var big = LongSheet1517("Harbour manual", 24, 16);
        big.SortOrder = order++;
        await store.AddAsync(big);
        for (int i = 0; i < 8; i++) { var s = LongSheet1517("Tide tables " + (i + 1), 8, 9); s.SortOrder = order++; await store.AddAsync(s); }
        await store.WaitIdleAsync();

        double Ms(long from) => Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        string Own()
        {
            var c = Controls.CheatBoard.Cost;
            Controls.CheatBoard.Cost = default;
            return $" [board: layout {c.Layout:0}, making {c.Realize:0}, drawing {c.Draw:0} ms for {c.Cards} cards, {c.Texts} new rows]";
        }
        async Task<double> Time(Action act)
        {
            long t = Stopwatch.GetTimestamp();
            act();
            await Frame150(window);
            return Ms(t);
        }
        int Visuals() => FindVisuals<CheatSheetsView>(window).FirstOrDefault() is { } view ? FindVisuals<DependencyObject>(view).Count() : 0;

        // ----- another page first: what any first opening costs here -----
        long other = Stopwatch.GetTimestamp();
        vm.Shell!.NavigateTo("Snippets");
        await Frame150(window);
        log.AppendLine($"first opening of Snippets, to compare: {Ms(other):0} ms");
        await Task.Delay(700);
        // ----- the first opening (the page, its list, Satchel's own keys) -----
        long first = Stopwatch.GetTimestamp();
        vm.Shell.NavigateTo("Cheats");
        double opened = Ms(first);
        window.UpdateLayout();
        double laidOut = Ms(first);
        await Frame150(window);
        double drawn = Ms(first);
        var page = vm.Shell.GetPage<CheatSheetsViewModel>("Cheats")!;
        while (page.Sections.Count == 0 && Ms(first) < 5000) await Task.Delay(5);
        double read = Ms(first);
        await Frame150(window);
        log.AppendLine($"first opening: {Ms(first):0} ms (the page made {opened:0}, laid out {laidOut:0}, drawn {drawn:0}, its sheets read {read:0}, the sheet drawn {Ms(first):0})");
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "open.png"));
        log.AppendLine($"elements on the page with Satchel's own keys ({page.Sections.Sum(s => s.Rows.Count)} rows): {Visuals()}");
        Save();

        // ----- leaving and coming back -----
        var back = new List<double>();
        for (int i = 0; i < 6; i++)
        {
            vm.Shell.NavigateTo("Clock");
            await Task.Delay(700);
            back.Add(await Time(() => vm.Shell.NavigateTo("Cheats")));
            await Task.Delay(500);
        }
        log.AppendLine("coming back to the tab: " + Stats150(back));
        Save();

        // ----- switching sheets -----
        page = vm.Shell.GetPage<CheatSheetsViewModel>("Cheats")!;
        var mine = page.Sheets.ToList();
        var sw = new List<double>();
        for (int round = 0; round < 2; round++)
            foreach (var sheet in mine)
            {
                double ms = await Time(() => page.OpenCommand.Execute(sheet));
                sw.Add(ms);
                if (round == 1 && (sheet.TemplateKey is "satchel" or "git" || sheet.Title == "Harbour manual"))
                    log.AppendLine($"  open “{sheet.DisplayTitle}” ({page.Sections.Sum(s => s.Rows.Count)} rows): {ms:0} ms, {Visuals()} elements");
                await Task.Delay(450);
            }
        log.AppendLine("switching sheets: " + Stats150(sw) + Own());
        Save();

        // ----- searching -----
        foreach (var (title, all) in new[] { ("git", false), ("Harbour manual", false), ("git", true) })
        {
            page.OpenCommand.Execute(page.Sheets.First(s => s.TemplateKey == title || s.Title == title));
            page.SearchAll = all;
            await Frame150(window);
            await Task.Delay(400);
            var keys = new List<double>();
            foreach (var q in new[] { "c", "co", "com", "comm", "com", "co", "c", "", "o", "op", "ope", "open", "ope", "op", "o", "" })
            {
                long t0 = Stopwatch.GetTimestamp();
                page.Search = q;
                double set = Ms(t0);
                t0 = Stopwatch.GetTimestamp();
                window.UpdateLayout();
                double laid = Ms(t0);
                await Frame150(window);
                double rest = Ms(t0) - laid;
                keys.Add(set + laid + rest);
                if (all) log.AppendLine($"    “{q}”: matching {set:0.0}, layout {laid:0.0}, drawing on screen {rest:0.0} ms — {page.Sections.Count} cards, {page.Sections.Sum(s => s.Rows.Count)} rows" + Own());
                await Task.Delay(120);
            }
            log.AppendLine($"search in {(all ? "every sheet" : title)}, per key: " + Stats150(keys) + Own());
            page.SearchAll = false;
            Save();
        }

        // ----- editing -----
        foreach (var name in new[] { "git", "Harbour manual" })
        {
            page.OpenCommand.Execute(page.Sheets.First(s => s.TemplateKey == name || s.Title == name));
            await Frame150(window);
            await Task.Delay(500);
            double open = await Time(() => page.IsEditing = true);
            await Task.Delay(600);
            var typed = new List<double>();
            var before = page.Selected!.Content;
            for (int i = 1; i <= 10; i++)
            {
                typed.Add(await Time(() => page.Selected!.Content = before + "Ctrl+Alt+P | " + new string('x', i) + "\n"));
                await Task.Delay(120);
            }
            page.Selected.Content = before;
            log.AppendLine($"edit “{name}”: opening {open:0} ms; a change to the text: " + Stats150(typed) + Own());
            log.AppendLine($"  elements while editing: {Visuals()}");
            page.IsEditing = false;
            await Task.Delay(400);
            double s1 = await Time(() => page.Search = "open");
            double s2 = await Time(() => page.Search = "");
            log.AppendLine($"  search after editing once: {s1:0} / {s2:0} ms");
            Save();
        }

        // ----- the window gets wider and narrower -----
        {
            // without the sheet: what the rest of the window costs
            vm.Shell.NavigateTo("Clock");
            await Task.Delay(900);
            var sizes = new List<double>();
            for (int i = 0; i < 16; i++)
            {
                double w = 2200 - (i < 8 ? i : 16 - i) * 30;
                sizes.Add(await Time(() => window.Width = w));
                await Task.Delay(60);
            }
            log.AppendLine("resizing the window with the Clock tab: " + Stats150(sizes));
            vm.Shell.NavigateTo("Cheats");
            await Task.Delay(600);
            Own();
        }
        foreach (var name in new[] { "satchel", "Harbour manual" })
        {
            page.OpenCommand.Execute(page.Sheets.First(s => s.TemplateKey == name || s.Title == name));
            await Frame150(window);
            await Task.Delay(500);
            var sizes = new List<double>();
            for (int i = 0; i < 16; i++)
            {
                double w = 2200 - (i < 8 ? i : 16 - i) * 30;
                sizes.Add(await Time(() => window.Width = w));
                await Task.Delay(60);
            }
            log.AppendLine($"resizing the window with “{name}”: " + Stats150(sizes) + Own());
            Save();
        }

        // ----- scrolling -----
        foreach (var name in new[] { "satchel", "Harbour manual" })
        {
            page.OpenCommand.Execute(page.Sheets.First(s => s.TemplateKey == name || s.Title == name));
            await Frame150(window);
            await Task.Delay(700);
            var view = FindVisuals<CheatSheetsView>(window).First();
            var scroll = FindVisuals<ScrollViewer>(view).Where(s => s.IsVisible && s.ScrollableHeight > 0).OrderByDescending(s => s.ActualWidth).FirstOrDefault();
            if (scroll == null) { log.AppendLine($"“{name}” doesn't scroll"); continue; }
            var steps = new List<double>();
            for (int i = 0; i < 40; i++)
            {
                steps.Add(await Time(() => scroll.ScrollToVerticalOffset(scroll.VerticalOffset + (i < 20 ? 48 : -48))));
                await Task.Delay(10);
            }
            log.AppendLine($"scrolling “{name}” ({scroll.ScrollableHeight:0} px to scroll): " + Stats150(steps) + Own());
            Save();
        }

        // ----- what each piece of work costs by itself -----
        {
            var parse = new List<double>();
            for (int i = 0; i < 20; i++)
            {
                long t = Stopwatch.GetTimestamp();
                CheatSheetParser.Parse(big.Content);
                parse.Add(Ms(t));
            }
            log.AppendLine("reading the long sheet's text (384 rows): " + Stats150(parse));
            if (FindVisuals<Controls.CheatBoard>(window).FirstOrDefault() is { } board)
                log.AppendLine("texts, each: " + board.Micro(CheatSheetParser.Parse(big.Content).SelectMany(s => s.Rows).Select(r => r.RightText).Where(x => x.Length > 0).ToList()));
            long io = Stopwatch.GetTimestamp();
            await store.ListAsync<CheatSheet>(q => q.OrderBy(s => s.SortOrder));
            log.AppendLine($"reading every sheet from the database: {Ms(io):0} ms");
        }
        log.AppendLine("done");
        Save();
    }
}
#endif
