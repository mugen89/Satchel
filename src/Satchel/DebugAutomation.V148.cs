#if DEBUG
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Poker;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.4.8 checks: Pull from the folders (only new or changed files; a hand history the client is still writing;
/// hands that aren't finished yet), the extended hand counts and the upgrade of hands worked out by 1.4.7, the Board
/// (tiles, adding, hiding, sizing, the starting layout) and the Studio (every kind of chart, saving, pinning, deleting),
/// with screenshots. Made-up names only.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V148TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.Currency = "EUR";
        settings.Current.HiddenTabs = "";
        await Task.Delay(300);
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("Pull", () => Pull148Async(window, vm, dir, log)),
                     ("Hands", () => Hands148Async(window, vm, dir, log)),
                     ("Board", () => Board148Async(window, vm, dir, log)),
                     ("Studio", () => Studio148Async(window, vm, dir, log)),
                     ("Shared pools", () => Pools148Async(window, vm, dir, log)),
                     ("Head to head", () => Rivals148Async(window, vm, dir, log)),
                 })
        {
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            File.WriteAllText(Path.Combine(dir, "v148.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v148.txt"), log.ToString());
    }

    private static async Task<GambleViewModel> GamblePage148(MainWindowViewModel vm)
    {
        var shell = vm.Shell!;
        shell.NavigateTo("Gamble");
        await Until(() => shell.GetPage<GambleViewModel>("Gamble")?.Data != null, 60);
        var page = shell.GetPage<GambleViewModel>("Gamble")!;
        page.Show("Spins");
        return page;
    }

    // ===== Pull =====

    private static async Task Pull148Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var gamble = Svc<GambleService>();
        var import = Svc<SpinImportService>();
        var ts = Path.Combine(dir, "pokerstars", "TournSummary", Hero);
        var hh = Path.Combine(dir, "pokerstars", "HandHistory", Hero);
        Directory.CreateDirectory(ts);
        Directory.CreateDirectory(hh);
        var page = await GamblePage148(vm);
        var spins = page.SpinAndGo;
        Check(log, !spins.HasFolders && spins.PullText == "", "no folders yet: no Pull button");

        var start = DateTime.Today.AddDays(-1).AddHours(19);
        File.WriteAllText(Path.Combine(ts, "TS 9300000001.txt"), Ts147("9300000001", 1, 2, start, start.AddMinutes(2), [(Hero, "Bulgaria", 2), ("AlphaFox", "Germany", 0), ("Brazuca77", "Brazil", 0)], 1));
        // the client is still writing the hand history: the third hand has no summary yet
        var full = Hh147("9300000001", start);
        var cut = full.IndexOf("*** SHOW DOWN ***", full.IndexOf("300000000003", StringComparison.Ordinal), StringComparison.Ordinal);
        var hhFile = Path.Combine(hh, "HH 9300000001.txt");
        File.WriteAllText(hhFile, full[..cut]);
        File.WriteAllText(Path.Combine(hh, "readme.txt"), "not poker");

        gamble.Settings.SpinSummaryFolder = Path.Combine(dir, "pokerstars", "TournSummary");
        gamble.Settings.SpinHandFolder = Path.Combine(dir, "pokerstars", "HandHistory");
        await gamble.SaveSettingsAsync();
        spins.RefreshPullText();
        Check(log, spins.HasFolders && spins.PullText == "Not pulled yet", $"folders set: the Pull button shows ({spins.PullText})");

        var (fresh, seen) = await import.FreshFilesAsync(gamble.Settings.SpinFolders());
        Check(log, fresh.Count == 3 && seen == 3, $"three new files in the folders ({fresh.Count} of {seen})");
        await page.PullSpinFilesAsync();
        var data = await gamble.LoadAsync();
        var game = data.Games.SingleOrDefault(g => g.TournamentId == "9300000001");
        Check(log, game != null && game.Hands == 2, $"pulled: the game and its 2 finished hands ({game?.Hands})");
        Check(log, spins.PullText.StartsWith("Pulled", StringComparison.Ordinal), $"it says when ({spins.PullText})");
        // 1.4.9: the import learns the screen name in the files; the pull mustn't write the bankroll back over it
        Check(log, data.Bankrolls.Any(b => b.HasHero(Hero) && b.LastPull != null), $"the bankroll keeps the screen name the pull learned, and when it pulled ({string.Join("; ", data.Bankrolls.Select(b => b.HeroNames))})");
        // 1.4.9: the folders moved into a bankroll with the first pull
        var bankrolls = (await gamble.LoadAsync()).Bankrolls;
        Check(log, gamble.Settings.SpinFolders().Count == 0 && bankrolls.Count == 1 && bankrolls[0].Folders().Count == 2,
            $"1.4.9: the folders moved into a bankroll ({bankrolls.Count}: {bankrolls.FirstOrDefault()?.DisplayName}, {bankrolls.FirstOrDefault()?.Folders().Count} folders)");
        (fresh, seen) = await import.FreshFilesAsync(bankrolls[0].Folders());
        Check(log, fresh.Count == 0, "a second look: nothing new");
        await page.PullSpinFilesAsync();

        // the hand ends: the file grows
        await Task.Delay(1100);
        File.WriteAllText(hhFile, full);
        File.SetLastWriteTimeUtc(hhFile, DateTime.UtcNow);
        (fresh, _) = await import.FreshFilesAsync(bankrolls[0].Folders());
        Check(log, fresh.Count == 1 && fresh[0].EndsWith("HH 9300000001.txt", StringComparison.OrdinalIgnoreCase), "the hand history changed: read again");
        await page.PullSpinFilesAsync();
        data = await gamble.LoadAsync();
        game = data.Games.Single(g => g.TournamentId == "9300000001");
        Check(log, game.Hands == 3 && data.HandSets.Single(h => h.TournamentId == "9300000001").Summary.AllIns.Count == 2, "the third hand came in with the next pull");

        // reading a file the client holds open for writing
        using (var open = new FileStream(hhFile, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var text = SpinImportService.ReadShared(hhFile);
            Check(log, text.Contains("300000000003", StringComparison.Ordinal), "a file still open in the poker client can be read");
        }

        // PokerStars' own folders (none on a test PC is fine; it mustn't fail)
        var (fs, fh) = SpinImportService.FindPokerStarsFolders();
        log.AppendLine($"   PokerStars folders on this PC: '{fs}' '{fh}'");

        // the folders: since 1.4.9 in the bankroll's dialog
        var dialogs = Svc<DialogService>();
        var task = page.EditSpinFoldersAsync();
        SpinBankrollDialogViewModel? folders = null;
        for (int i = 0; i < 40 && folders == null; i++) { await Task.Delay(100); folders = dialogs.Dialogs.OfType<SpinBankrollDialogViewModel>().LastOrDefault(); }
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "folders-dialog.png"));
        Check(log, folders != null && folders.SummaryFolder.EndsWith("TournSummary", StringComparison.Ordinal) && folders.Status.Length > 0,
            $"the bankroll's dialog shows its folders ({folders?.Status})");
        if (folders != null)
        {
            folders.HandFolder = Path.Combine(dir, "nowhere");
            folders.SaveCommand.Execute(null);
            Check(log, folders.Error.Length > 0 && dialogs.Dialogs.Contains(folders), $"a folder that doesn't exist can't be saved ({folders.Error})");
            folders.Cancel();
        }
        await task;
        // more games for the Board and the Studio: the made-up ten days
        var many = Path.Combine(dir, "many");
        Directory.CreateDirectory(many);
        File.WriteAllText(Path.Combine(many, "TS many.txt"), MadeUpGames147());
        var r = await import.ImportAsync(await import.ReadAsync([many]));
        Check(log, r.GamesAdded == 240, $"240 made-up games for the views ({r.GamesAdded})");
        await page.ReloadAsync();
        spins.View = "overview";
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "pull-overview.png"));
    }

    // ===== Hands =====

    private static async Task Hands148Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var gamble = Svc<GambleService>();
        var store = Svc<DataStore>();
        // a hand set worked out by 1.4.7 (version 1): worked out again from its text
        var set = await store.RunAsync(db => db.PokerHandSets.IgnoreQueryFilters().AsTracking().First());
        set.SummaryJson = "{\"Version\":1,\"Hero\":\"TestHero\",\"Hands\":3}";
        await store.RunAsync(db => { db.Attach(set); db.Entry(set).Property(x => x.SummaryJson).IsModified = true; db.SaveChanges(); });
        var page = await GamblePage148(vm);
        await page.ReloadAsync();
        bool upgraded = false;
        for (int i = 0; i < 60 && !upgraded; i++)
        {
            await Task.Delay(150);
            var d = await gamble.LoadAsync();
            upgraded = d.HandSets.All(h => h.Summary.Version == HandSetSummary.CurrentVersion && h.Summary.Hands > 0);
        }
        Check(log, upgraded, "hands worked out by an older version are worked out again from their text");
        var data = await gamble.LoadAsync();
        var s = data.HandSets.Single().Summary;
        Check(log, s.HeroNets.Count == 3 && s.HeroByLevel.ContainsKey("1") && s.HeroOpens.Count > 0 && s.HeroShowdowns.Count > 0, "the new counts are there");
        var me = s.Players[Hero];
        Check(log, me.FlopSeen == 0 && me.Iso == 0 && me.WonNoShowdown == 0 && me.WonSawFlop == 2, $"hero: no flop played, 2 wins after the flop (all-ins) ({me.WonSawFlop})");
        var fox = s.Players["AlphaFox"];
        Check(log, fox.BbDefendOpp == 0 && fox.Iso == 1 && fox.IsoOpp == 1, "AlphaFox isolated your limp");
        Check(log, s.HeroShowdowns.ContainsKey("One pair") && s.HeroShowdowns["One pair"].Won == 2, "two showdowns won with one pair");
        Check(log, s.AllIns.Count(a => a.HeroShoved) == 1 && s.AllIns.Count(a => !a.HeroShoved) == 1, "one all-in you shoved, one you called");

        var spins = page.SpinAndGo;
        spins.View = "hands";
        await Task.Delay(800);
        var hands = spins.HandsPage;
        Check(log, hands.MoreTiles.Count == 8 && hands.Streets.Rows.Count == 3 && hands.TableSizes.Rows.Count == 2 && hands.Levels.Rows.Count >= 1, "more tiles, streets, table sizes, levels");
        Check(log, hands.EquityBuckets.Rows.Count >= 3 && hands.Showdowns.Rows.Count >= 1 && hands.ChipPoints.Count == 4, $"all-ins by equity, showdowns, the chips line ({hands.ChipPoints.Count} points)");
        Check(log, hands.RangeGrid.Count == 169 && hands.RangeGrid.Any(c => c.Label == "AA" && c.Value == 1), "the shoving range: AA shoved every time");
        hands.SetRangeKindCommand.Execute("call");
        Check(log, hands.RangeGrid.Any(c => c.Label == "QQ" && c.Value == 1) && hands.RangeNote.Contains("called", StringComparison.Ordinal), "the calling range: QQ called");
        hands.SetRangeDepthCommand.Execute("<6");
        Check(log, hands.RangeGrid.All(c => c.Value == null), "no all-ins faced under 6 big blinds");
        hands.SetRangeDepthCommand.Execute("");
        hands.SetRangeKindCommand.Execute("shove");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "hands.png"));
        CaptureScrolled(window, Path.Combine(dir, "hands-2.png"), 0.5);
    }

    /// <summary>A screenshot further down the Spin &amp; Go page (0 = top, 1 = bottom).</summary>
    private static void CaptureScrolled(MainWindow window, string path, double at)
    {
        var scroll = FindVisuals<System.Windows.Controls.ScrollViewer>(window).FirstOrDefault(s => s.Name == "Scroll" && s.IsVisible && s.ScrollableHeight > 0);
        if (scroll == null) { Capture(window, path); return; }
        scroll.ScrollToVerticalOffset(scroll.ScrollableHeight * at);
        scroll.UpdateLayout();
        Capture(window, path);
        scroll.ScrollToTop();
    }

    // ===== Board =====

    private static async Task Board148Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>();
        var page = await GamblePage148(vm);
        var spins = page.SpinAndGo;
        spins.View = "board";
        await Task.Delay(900);
        var board = spins.BoardPage;
        Check(log, spins.Views.Any(v => v.Value == "board") && spins.Views.Any(v => v.Value == "studio"), "the Board and the Studio are views");
        Check(log, board.Tiles.Count == 13 && board.Tiles.All(t => t.Content != null), $"the starting tiles, all filled ({board.Tiles.Count})");
        Capture(window, Path.Combine(dir, "board.png"));
        board.ToggleArrangeCommand.Execute(null);
        await Task.Delay(400);
        Check(log, board.IsArranging && board.Tiles.All(t => t.IsWiggling) && board.Available.Count == 22, $"arranging: tiles to add ({board.Available.Count}; 1.4.10 added six)");
        Capture(window, Path.Combine(dir, "board-arranging.png"));
        board.AddCommand.Execute(board.Available.First(a => a.Key == "chips"));
        board.AddCommand.Execute(board.Available.First(a => a.Key == "rangegrid"));
        Check(log, board.Tiles.Count == 15 && board.Tiles.Last().Content is HeatContent && settings.Current.SpinBoard.Contains("rangegrid", StringComparison.Ordinal),
            "two tiles added, filled and kept");
        var curve = board.Tiles.First(t => t.Key == "curve");
        board.BeginResize(curve);
        curve.Span = 4;
        curve.Height = 400;
        board.EndResize(curve);
        Check(log, settings.Current.SpinBoard.Contains("\"Key\":\"curve\",\"Span\":4,\"Height\":400", StringComparison.Ordinal) && curve.ChartHeight == 322,
            $"sizing a tile is kept (chart {curve.ChartHeight} px)");
        board.RemoveCommand.Execute(board.Tiles.First(t => t.Key == "net"));
        Check(log, board.Tiles.All(t => t.Key != "net") && board.Available.Any(a => a.Key == "net"), "a tile taken off can be added again");
        // the layout comes back after the page is made again
        spins.View = "overview";
        await page.ReloadAsync();
        var fresh = new SpinBoardPage(spins);
        fresh.Refresh(spins.Analysis!, page.Data!);
        Check(log, fresh.Tiles.Count == 14 && fresh.Tiles.First(t => t.Key == "curve").Span == 4, "the Board reads its layout back");
        board.ToggleArrangeCommand.Execute(null);
        spins.View = "board";
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "board-changed.png"));
        board.ResetCommand.Execute(null);
        Check(log, board.Tiles.Count == 13 && settings.Current.SpinBoard == "" && board.Tiles.Any(t => t.Key == "net"), "back to the starting tiles");
        board.OpenCommand.Execute("AlphaFox");
        await Task.Delay(400);
        Check(log, spins.View == "opponents" && spins.OpponentsPage.Selected?.Name == "AlphaFox", "a player on a Board table opens in Opponents");
    }

    // ===== Studio =====

    private static async Task Studio148Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>();
        var page = await GamblePage148(vm);
        var spins = page.SpinAndGo;
        spins.View = "studio";
        await Task.Delay(800);
        var studio = spins.StudioPage;
        Check(log, studio.Preview is StudioContent { Series.Points.Count: 24 }, "the first chart: win rate by the 24 hours");
        Capture(window, Path.Combine(dir, "studio.png"));
        foreach (var kind in new[] { "bars", "columns", "hbars", "line", "area", "dots" })
        {
            studio.SetKindCommand.Execute(kind);
            Check(log, studio.Preview is StudioContent sc && sc.Spec.Kind == kind, $"{kind}: drawn");
        }
        studio.Metric = "net";
        studio.GroupBy = "game";
        studio.Cumulative = true;
        studio.SetKindCommand.Execute("area");
        studio.SetColorCommand.Execute(studio.Colors[2]);
        var running = (StudioContent)studio.Preview!;
        Check(log, running.Series.Points.Count == spins.Analysis!.Rows.Count && Math.Abs(running.Series.Points[^1].Value - (double)spins.Analysis.All.Net) < 0.001 && !running.Spec.ToneBySign && running.Spec.Color == 2,
            $"a running total of net, game by game, ends at the net ({running.Series.Points[^1].Value})");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "studio-area.png"));
        studio.Cumulative = false;
        studio.Metric = "games";
        studio.GroupBy = "pool";
        studio.SetKindCommand.Execute("donut");
        Check(log, studio.Preview is DonutContent { Slices.Count: > 0 } donut && donut.Slices.Sum(x => x.Value) == spins.Analysis!.Rows.Count, "a donut of the pools adds up to every game");
        studio.Metric = "winrate";
        studio.GroupBy = "hour";
        studio.Split = "weekday";
        studio.SetKindCommand.Execute("heat");
        Check(log, studio.Preview is HeatContent { Cells.Count: 168 }, "a grid of weekday × hour");
        studio.GroupBy = "country";
        studio.SetKindCommand.Execute("table");
        Check(log, studio.Preview is TableContent { Table.Rows.Count: > 0 }, "a table by country");
        studio.SetKindCommand.Execute("hbars");
        studio.SortByValue = true;
        studio.Values = true;
        studio.Name = "Countries, best first";
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "studio-hbars.png"));
        studio.SaveCommand.Execute(null);
        Check(log, studio.Saved.Count == 1 && studio.IsEditing && settings.Current.SpinCharts.Contains("Countries, best first", StringComparison.Ordinal), "saved and kept");
        studio.PinCommand.Execute(studio.Saved[0]);
        var key = SpinBoardPage.ChartPrefix + studio.Saved[0].Id;
        Check(log, spins.BoardPage.Tiles.Any(t => t.Key == key && t.Content is StudioContent), "pinned: a tile on the Board");
        studio.UseStarterCommand.Execute(studio.Starters.First(x => x.Kind == "heat"));
        Check(log, !studio.IsEditing && studio.Preview is HeatContent, "a starter chart opens as a new chart");
        studio.SaveCommand.Execute(null);
        studio.PinCommand.Execute(studio.Saved.Last());
        spins.View = "board";
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "board-with-charts.png"));
        spins.View = "studio";
        await Task.Delay(300);
        studio.DeleteCommand.Execute(studio.Saved[0]);
        Check(log, studio.Saved.Count == 1 && spins.BoardPage.Tiles.All(t => t.Key != key), "deleting a chart takes its tile off the Board");
        // every measure by every grouping draws without an error
        int drawn = 0;
        foreach (var m in SpinMetrics.Metrics)
            foreach (var d in SpinMetrics.Dimensions)
            {
                var spec = new SpinChartSpec { Metric = m.Key, GroupBy = d.Key, Kind = "columns" };
                if (SpinStudioPage.Content(spec, spins.Analysis!) is StudioContent) drawn++;
            }
        Check(log, drawn == SpinMetrics.Metrics.Count * SpinMetrics.Dimensions.Count, $"every measure by every grouping: {drawn} charts");
    }

    // ===== Shared pools: bigger multipliers pay 2nd too =====

    private static async Task Pools148Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var import = Svc<SpinImportService>();
        var page = await GamblePage148(vm);
        var spins = page.SpinAndGo;
        var t = DateTime.Today.AddDays(-2).AddHours(11);
        var files = Path.Combine(dir, "shared");
        Directory.CreateDirectory(files);
        // a $10 pool shared 80 / 20: you finish 2nd and still win $2
        File.WriteAllText(Path.Combine(files, "TS 9300000777.txt"),
            Ts147("9300000777", 1, 10, t, t.AddMinutes(6), [("CobraKai88", "Brazil", 8), (Hero, "Bulgaria", 2), ("DeltaWing", "Germany", 0)], 2));
        var r = await import.ImportAsync(await import.ReadAsync([files]));
        await page.ReloadAsync();
        var data = page.Data!;
        var game = data.Games.Single(g => g.TournamentId == "9300000777");
        Check(log, r.GamesAdded == 1 && game.Position == 2 && game.Prize == 2 && game.Multiplier == 10, $"a 10x pool shared 80 / 20: your 2nd place paid $2 ({game.Prize})");
        var seen = SpinPayouts.Seen(data.SpinGames(null, null));
        Check(log, seen.Count == 1 && seen[0].Multiplier == 10 && Math.Abs(seen[0].First - 0.8) < 0.001 && Math.Abs(seen[0].Second - 0.2) < 0.001 && seen[0].Third == 0,
            "the split is learned from the file: 80 / 20 / 0 at 10x");
        var a = spins.Analysis!;
        var row = a.Rows.Single(x => x.Game.TournamentId == "9300000777");
        double total = data.SpinGames(null, null).Where(x => x.IsImported && x.BuyIn > 0 && x.Multiplier > 0 && x.Details.Players.Count >= 2 && x.Details.Players.All(p => p.Place > 0))
            .Sum(x => (double)(x.Details.Players.Sum(p => p.Prize) / x.BuyIn));
        total += SpinPayouts.PriorPool;
        Check(log, Math.Abs(a.PlaceShares[1] - 2 / total) < 1e-9 && Math.Abs(a.PlaceShares[0] - (1 - 2 / total)) < 1e-9 && row.Prize == row.BuyIn * 2,
            $"2nd place's share of all the prize money: {a.PlaceShares[1]:P2}");
        Check(log, row.LuckFreePrize > 0 && row.LuckFreePrize < row.BuyIn * 0.05m, $"without the multiplier luck, that 2nd place is worth its small share ({row.LuckFreePrize})");
        var g = a.All;
        double m = g.ExpectedMultiplier ?? 0, others = 0;
        for (int k = 2; k <= a.PlaceShares.Length; k++) others += a.PlaceShares[k - 1] * a.Rows.Count(x => x.Place == k) / (double)a.Rows.Count;
        double beExpected = (1 - m * others) / (m * a.PlaceShares[0]);
        Check(log, g.BreakEven is { } be && Math.Abs(be - beExpected) < 1e-9 && be > 0.35 && be < 0.37 && g.SharedPrizes == row.Prize,
            $"break-even counts what shared pools pay 2nd places ({g.BreakEven:P2})");
        spins.View = "buyins";
        await Task.Delay(700);
        var shared = spins.BuyInsPage.SharedPools;
        Check(log, spins.BuyInsPage.HasSharedPools && shared.Rows.Count == 1 && shared.Rows[0].Cells[3].Text == "80%" && shared.Rows[0].Cells[4].Text == "20%" && shared.Rows[0].Cells[6].Text == "2nd",
            "Buy-ins shows the shared pool: 80% / 20%, you 2nd");
        CaptureScrolled(window, Path.Combine(dir, "buyins-shared.png"), 0);
        // logging by hand uses the split the files showed (no pay table of your own)
        var table = SpinPayouts.TableFor(data, "PokerStars");
        Check(log, table?.SplitFor(10) is { First: 80, Second: 20, Third: 0 } && table.SplitFor(5) == null && Spins.SplitFrom == 10,
            "a pay table from the files: from 10x 80 / 20, under it the winner takes it all");
        var logger = new SpinLogger("USD", [], _ => Task.CompletedTask, () => SpinPayouts.TableFor(data, "PokerStars")) { BuyIn = 1, Multiplier = 10 };
        Check(log, logger.Make(1)?.Prize == 8 && logger.Make(2)?.Prize == 2 && logger.Make(3)?.Prize == 0 && logger.PrizeHint.Contains("80 / 20"),
            $"logging a 10x game by hand pays 2nd place $2 ({logger.PrizeHint})");
        logger.Multiplier = 3;
        Check(log, logger.Make(1)?.Prize == 3 && logger.Make(2)?.Prize == 0, "a 3x pool still goes to the winner");
    }

    // ===== Head to head =====

    private static async Task Rivals148Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var gamble = Svc<GambleService>();
        var page = await GamblePage148(vm);
        var spins = page.SpinAndGo;
        var data = await gamble.LoadAsync();
        var s = data.HandSets.Single(h => h.TournamentId == "9300000001").Summary;
        var fox = s.Versus.GetValueOrDefault("AlphaFox");
        var bra = s.Versus.GetValueOrDefault("Brazuca77");
        Check(log, fox is { Hands: 3, HeadsUpHands: 2, Pots: 2, PotsWon: 1, PotsLost: 1, Showdowns: 1, ShowdownsWon: 1, AllIns: 1, AllInsWon: 1 }
                   && Math.Abs(fox.NetBb - 15) < 0.01 && Math.Abs(fox.HeadsUpNetBb - 15) < 0.01,
            $"you against AlphaFox: 3 hands, 2 heads-up, +15 bb, pots 1-1, a showdown and an all-in won ({fox?.Hands}, {fox?.HeadsUpHands}, {fox?.NetBb}, {fox?.PotsWon}-{fox?.PotsLost})");
        Check(log, fox is { TheirRaiseFaced: 1, YouFolded: 1, TheirShoveFaced: 1, YouCalledShove: 1, YourRaiseFaced: 0 } && fox.Showed.SequenceEqual(["ATo"]) && fox.Shoved.SequenceEqual(["ATo"])
                   && fox.NetsBb.SequenceEqual([0.0, -1.0, 16.0]) && fox.BigPots.Count == 2,
            $"AlphaFox raised and you folded; shoved ATo and you called; hand by hand 0, -1, +16 ({string.Join(", ", fox?.NetsBb ?? [])})");
        Check(log, bra is { Hands: 1, YourShoveFaced: 1, TheyCalledShove: 1, Showdowns: 1, ShowdownsWon: 1, AllIns: 1 } && Math.Abs(bra.NetChips - 300) < 0.01 && bra.Showed.SequenceEqual(["KK"]),
            "you against Brazuca77: your shove called, KK beaten, +300 chips");
        Check(log, Math.Abs(s.Versus.Values.Sum(v => v.NetChips) - s.Players[Hero].NetChips) < 0.01, "the chips between you and each opponent add up to yours");

        spins.View = "rivals";
        await Task.Delay(900);
        var rivals = spins.RivalsPage;
        Check(log, spins.Views.Any(v => v.Value == "rivals") && rivals.Players.Count > 0 && rivals.Selected?.Name == rivals.Players[0].Name && rivals.Players.All(p => p.Games >= 3)
                   && rivals.Players.Zip(rivals.Players.Skip(1)).All(x => x.First.Games >= x.Second.Games),
            $"Head to head: players met 3 times or more, most first, the one met most opened ({rivals.Players.Count}, {rivals.Selected?.Name})");
        var top = rivals.Selected!;
        Check(log, top.Tiles.Count == 8 && top.RunPoints.Count == rivals.Players[0].Games + 1 && top.Hours.Count > 0 && top.Games.Rows.Count == rivals.Players[0].Games && rivals.Players[0].IsSelected,
            "the player met most: results, the running total game by game, the hours, the games");
        Capture(window, Path.Combine(dir, "rivals-top.png"));
        rivals.Search = "alpha";
        Check(log, rivals.Players.Count == 1 && rivals.Players[0].Name == "AlphaFox", "a search finds a player by name");
        rivals.PickCommand.Execute(rivals.Players[0]);
        var d = rivals.Selected!;
        Check(log, d.Name == "AlphaFox" && d.HasHands && d.HandTiles.Count == 8 && d.ChipPoints.Count == 4 && Math.Abs(d.ChipPoints[^1].Value - 15) < 0.01 && rivals.Players[0].IsSelected,
            $"AlphaFox: between you in the hands; the chips line ends at +15 bb ({d.ChipPoints.LastOrDefault()?.Value})");
        Check(log, d.Answers.Rows.Count == 6 && d.Answers.Rows[1].Cells[1].Text == "1" && d.Answers.Rows[1].Cells[2].Text == "100%" && d.Styles.Rows.Count == 18
                   && d.HasShown && d.ShownGrid.Count == 169 && d.ShownGrid.Single(c => c.Label == "ATo").Value == 1 && d.Pots.Rows.Count == 2,
            "how you answer each other, the styles side by side, the hands they showed (ATo), the biggest pots");
        rivals.Search = "";
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "rivals.png"));
        CaptureScrolled(window, Path.Combine(dir, "rivals-2.png"), 0.45);
        CaptureScrolled(window, Path.Combine(dir, "rivals-3.png"), 1);
        // from Opponents, and from the command palette
        spins.ShowOpponent("Brazuca77");
        await Task.Delay(300);
        spins.OpponentsPage.HeadToHeadCommand.Execute(null);
        await Task.Delay(400);
        Check(log, spins.View == "rivals" && rivals.Selected?.Name == "Brazuca77", "Opponents -> Head to head opens the same player");
        spins.View = "overview";
        await page.OnNavigatedToAsync("spins-rivals");
        Check(log, spins.View == "rivals", "the command palette opens Head to head");
    }
}
#endif
