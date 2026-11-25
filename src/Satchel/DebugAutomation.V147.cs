#if DEBUG
using System.Diagnostics;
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
/// Version 1.4.7 checks: the PokerStars readers (tournament summaries, hand histories), the import (batches, duplicates,
/// more complete summaries, hands before their summary, a game logged by hand replaced, sessions by the gap, dollars
/// converted), the statistics (every buy-in, time findings on games made to differ by the hour, opponents, countries,
/// hands and all-in luck) and every Spin &amp; Go view with screenshots. Every name in here is made up.
/// <c>--debug-spin-real &lt;dir&gt; --debug-spin-files &lt;folder;folder&gt;</c> brings in real files on this PC only (nothing of
/// them is kept in the code) and takes screenshots of each view.
/// </summary>
internal static partial class DebugAutomation
{
    private const string Hero = "TestHero";

    private static async Task V147TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false; // no exchange rates from the internet: they're set by hand below
        settings.Current.Currency = "EUR";
        settings.Current.HiddenTabs = ""; // Gamble is off by default
        await Task.Delay(300);
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("Readers", () => Readers147Async(log)),
                     ("Import", () => Import147Async(dir, log)),
                     ("Statistics", () => Stats147Async(dir, log)),
                     ("Pages", () => Pages147Async(window, vm, dir, log)),
                 })
        {
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            File.WriteAllText(Path.Combine(dir, "v147.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v147.txt"), log.ToString());
    }

    // ===== made-up files =====

    private static readonly (string Name, string Country)[] People147 =
    [
        ("AlphaFox", "Germany"), ("Brazuca77", "Brazil"), ("Kiwi_Ace", "New Zealand"), ("Matador.ES", "Spain"), ("Volga99", "Russia"),
        ("RioGrande", "Brazil"), ("NordicNit", "Sweden"), ("Pampas", "Argentina"), ("Danube", "Bulgaria"), ("MapleLeaf", "Canada"),
        ("Acropolis", "Greece"), ("Tequila", "Mexico")
    ];

    /// <summary>A time on this PC's clock as PokerStars writes it: Moscow time, with Eastern time in brackets.</summary>
    private static string Stamp147(DateTime local)
    {
        var utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeZoneInfo.Local);
        var et = TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time"));
        return $"{utc.AddHours(3).ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture)} MSK [{et.ToString("yyyy/MM/dd H:mm:ss", CultureInfo.InvariantCulture)} ET]";
    }

    /// <summary>A tournament summary. <paramref name="places"/> are the lines 1, 2, 3 in order (prize null = still playing).</summary>
    private static string Ts147(string id, decimal buyIn, decimal pool, DateTime start, DateTime? end, (string Name, string Country, decimal? Prize)[] places, int heroPlace)
    {
        decimal fee = buyIn switch { 5m => 0.35m, 0.25m => 0.02m, _ => Math.Round(buyIn * 0.08m, 2) };
        var sb = new StringBuilder();
        sb.Append($"PokerStars Tournament #{id}, No Limit Hold'em\r\n");
        sb.Append($"Buy-In: ${(buyIn - fee).ToString("0.00", CultureInfo.InvariantCulture)}/${fee.ToString("0.00", CultureInfo.InvariantCulture)} USD\r\n");
        sb.Append($"{places.Length} players\r\n");
        sb.Append($"Total Prize Pool: ${pool.ToString("0.00", CultureInfo.InvariantCulture)} USD \r\n");
        sb.Append($"Tournament started {Stamp147(start)}\r\n");
        if (end is { } e) sb.Append($"Tournament finished {Stamp147(e)}\r\n");
        for (int i = 0; i < places.Length; i++)
        {
            var p = places[i];
            var rest = p.Prize is null ? "still playing" : p.Prize > 0 ? $"${p.Prize.Value.ToString("0.00", CultureInfo.InvariantCulture)} ({p.Prize.Value / pool * 100:0}%)" : "";
            sb.Append($"  {i + 1}: {p.Name} ({p.Country}), {rest}\r\n");
        }
        sb.Append($"\r\nYou finished in {Spins.Place(heroPlace)} place (eliminated at hand #3{id}).\r\n\r\n\r\n");
        return sb.ToString();
    }

    private static string Hh147(string tournament, DateTime start) => $"""
PokerStars Hand #300000000001: Tournament #{tournament}, $0.92+$0.08 USD Hold'em No Limit - Level I (10/20) - {Stamp147(start)}
Table '{tournament} 1' 3-max Seat #1 is the button
Seat 1: AlphaFox (300 in chips)
Seat 2: TestHero (300 in chips)
Seat 3: Brazuca77 (300 in chips)
TestHero: posts small blind 10
Brazuca77: posts big blind 20
*** HOLE CARDS ***
Dealt to TestHero [Ah As]
AlphaFox: folds
TestHero: raises 280 to 300 and is all-in
Brazuca77: calls 280 and is all-in
*** FLOP *** [2c 7d 9h]
*** TURN *** [2c 7d 9h] [Jd]
*** RIVER *** [2c 7d 9h Jd] [3s]
*** SHOW DOWN ***
TestHero: shows [Ah As] (a pair of Aces)
Brazuca77: shows [Kh Kd] (a pair of Kings)
TestHero collected 600 from pot
Brazuca77 finished the tournament in 3rd place
*** SUMMARY ***
Total pot 600 | Rake 0
Board [2c 7d 9h Jd 3s]
Seat 1: AlphaFox (button) folded before Flop (didn't bet)
Seat 2: TestHero (small blind) showed [Ah As] and won (600) with a pair of Aces
Seat 3: Brazuca77 (big blind) showed [Kh Kd] and lost with a pair of Kings



PokerStars Hand #300000000002: Tournament #{tournament}, $0.92+$0.08 USD Hold'em No Limit - Level I (10/20) - {Stamp147(start.AddSeconds(40))}
Table '{tournament} 1' 3-max Seat #2 is the button
Seat 1: AlphaFox (300 in chips)
Seat 2: TestHero (600 in chips)
TestHero: posts small blind 10
AlphaFox: posts big blind 20
*** HOLE CARDS ***
Dealt to TestHero [7c 2d]
TestHero: calls 10
AlphaFox: raises 60 to 80
TestHero: folds
Uncalled bet (60) returned to AlphaFox
AlphaFox collected 40 from pot
AlphaFox: doesn't show hand
*** SUMMARY ***
Total pot 40 | Rake 0
Seat 1: AlphaFox (big blind) collected (40)
Seat 2: TestHero (button) (small blind) folded before Flop



PokerStars Hand #300000000003: Tournament #{tournament}, $0.92+$0.08 USD Hold'em No Limit - Level I (10/20) - {Stamp147(start.AddSeconds(90))}
Table '{tournament} 1' 3-max Seat #1 is the button
Seat 1: AlphaFox (320 in chips)
Seat 2: TestHero (580 in chips)
AlphaFox: posts small blind 10
TestHero: posts big blind 20
*** HOLE CARDS ***
Dealt to TestHero [Qs Qd]
AlphaFox: raises 300 to 320 and is all-in
TestHero: calls 300
*** FLOP *** [4c 8s Kd]
*** TURN *** [4c 8s Kd] [5h]
*** RIVER *** [4c 8s Kd 5h] [2s]
*** SHOW DOWN ***
AlphaFox: shows [Ac Td] (high card Ace)
TestHero: shows [Qs Qd] (a pair of Queens)
TestHero collected 640 from pot
AlphaFox finished the tournament in 2nd place
TestHero wins the tournament and receives $2.00 - congratulations!
*** SUMMARY ***
Total pot 640 | Rake 0
Board [4c 8s Kd 5h 2s]
Seat 1: AlphaFox (button) (small blind) showed [Ac Td] and lost with high card Ace
Seat 2: TestHero (big blind) showed [Qs Qd] and won (640) with a pair of Queens



""";

    /// <summary>240 made-up summaries over ten days, three weeks ago: mornings won 1 in 4, evenings 1 in 2.</summary>
    private static string MadeUpGames147()
    {
        var sb = new StringBuilder();
        long id = 9200000000;
        int n = 0;
        var first = DateTime.Today.AddDays(-20);
        for (int d = 0; d < 10; d++)
        {
            foreach (var (from, wins) in new[] { (9, 4), (19, 2) })
            {
                var t = first.AddDays(d).AddHours(from);
                for (int i = 0; i < 12; i++, n++)
                {
                    bool win = n % wins == 0;
                    decimal pool = n % 10 == 7 ? 3 : n == 123 ? 25 : 2;
                    var pa = People147[n % People147.Length];
                    var pb = People147[(n * 7 + 3) % People147.Length];
                    if (pb.Name == pa.Name) pb = People147[(n + 1) % People147.Length];
                    int place = win ? 1 : (n % 2 == 0 ? 2 : 3);
                    (string, string, decimal?)[] lines = place switch
                    {
                        1 => [(Hero, "Bulgaria", pool), (pa.Name, pa.Country, 0), (pb.Name, pb.Country, 0)],
                        2 => [(pa.Name, pa.Country, pool), (Hero, "Bulgaria", 0), (pb.Name, pb.Country, 0)],
                        _ => [(pa.Name, pa.Country, pool), (pb.Name, pb.Country, 0), (Hero, "Bulgaria", 0)]
                    };
                    sb.Append(Ts147((++id).ToString(CultureInfo.InvariantCulture), 1, pool, t, t.AddMinutes(4), lines, place));
                    t = t.AddMinutes(5);
                }
            }
        }
        return sb.ToString();
    }

    // ===== the readers =====

    private static Task Readers147Async(StringBuilder log)
    {
        var start = new DateTime(2026, 11, 10, 20, 0, 0);
        var t = PokerStarsSummaryReader.Read(Ts147("9100000001", 1, 2, start, start.AddMinutes(2),
            [(Hero, "Bulgaria", 2), ("AlphaFox", "Germany", 0), ("Brazuca77", "Brazil", 0)], 1)).Single();
        Check(log, t.BuyIn == 1 && t.Contribution == 0.92m && t.Fee == 0.08m && t.Currency == "USD" && t.Multiplier == 2 && t.IsSpin, $"summary: $0.92/$0.08 = $1, 2× pool ({t.BuyIn}, {t.Multiplier}×)");
        Check(log, t.Started == start && t.Finished == start.AddMinutes(2), $"times come back on this PC's clock ({t.Started:HH:mm:ss})");
        Check(log, t.HeroName == Hero && t.HeroPlace == 1 && t.HeroPrize == 2 && t.IsComplete, "you won $2, complete");
        Check(log, Spins.RoundBuyIn(1.00m) == 1 && Spins.RoundBuyIn(0.25m) == 0.25m && Spins.RoundBuyIn(4.65m + 0.35m) == 5 && Spins.RoundBuyIn(0.99m) == 1,
            "buy-ins as people say them: $1, $0.25, $5");
        Check(log, SpinAnalysis.LevelText(1, "USD") == "$1" && SpinAnalysis.LevelText(0.25m, "USD") == "$0.25", "the $1 label");
        var hands = PokerStarsHandReader.Read(Hh147("9100000001", start));
        Check(log, hands.Count == 3 && hands.All(h => h.TournamentId == "9100000001" && h.Hero == Hero), $"three hands read ({hands.Count})");
        foreach (var h in hands)
        {
            var f = HandStats.Analyze(h);
            Check(log, f.Players.Values.Sum(c => c.NetChips) == 0, $"hand {h.HandId}: the chips add up");
        }
        var s = HandStats.Summarize(hands);
        var me = s.Players[Hero];
        Check(log, s.Hands == 3 && s.HeroFinish == 1 && s.Winner == Hero && s.WinnerPrize == 2, "the tournament from its hands: you won $2");
        Check(log, me.Vpip == 3 && me.Pfr == 1 && me.Limp == 1 && me.OpenShove == 1 && me.CalledShove == 1, $"your counts (VPIP {me.Vpip}, PFR {me.Pfr}, limp {me.Limp}, shove {me.OpenShove}, called {me.CalledShove})");
        Check(log, s.AllIns.Count == 2 && Math.Abs(s.AllIns[0].Equity - 0.82) < 0.02 && s.AllIns[1].Equity > 0.6 && s.AllIns.All(a => a.Won), $"two all-ins: AA ~82%, QQ ~70% ({string.Join(", ", s.AllIns.Select(a => a.Equity.ToString("P0", CultureInfo.InvariantCulture)))})");
        Check(log, s.HeroByPosition.ContainsKey("3-SB") && s.HeroByPosition.ContainsKey("2-SB") && s.HeroByPosition.ContainsKey("2-BB"), "by position: 3-handed SB, heads-up SB and BB");
        Check(log, s.HeroByCards["AA"].Dealt == 1 && s.HeroByCards["72o"].NetChips == -20, "starting hands: AA, 72o lost 20");
        Check(log, s.Shown["Brazuca77"].SequenceEqual(["KK"]) && s.Shown["AlphaFox"].SequenceEqual(["ATo"]), "hands the others showed");
        return Task.CompletedTask;
    }

    // ===== the import =====

    private static async Task Import147Async(string dir, StringBuilder log)
    {
        var import = Svc<SpinImportService>();
        var gamble = Svc<GambleService>();
        var store = Svc<DataStore>();
        var files = Path.Combine(dir, "files");
        Directory.CreateDirectory(files);
        var day = DateTime.Today.AddDays(-3);
        var start = day.AddHours(20);

        // hands first (their summary comes later)
        var hh = Path.Combine(files, "HH 9100000001.txt");
        File.WriteAllText(hh, "﻿" + Hh147("9100000001", start), new UTF8Encoding(false));
        var b1 = await import.ReadAsync([hh]);
        await import.CheckAsync(b1);
        Check(log, b1.Hands.Count == 3 && b1.NewHands == 3 && b1.HandsWithoutGame == 3 && b1.Summaries.Count == 0, $"hands before their summary: 3 new, waiting for their game ({b1.HandsWithoutGame})");
        var r1 = await import.ImportAsync(b1);
        Check(log, r1.HandsAdded == 3 && r1.GamesAdded == 0, "the hands are kept");
        Check(log, (await gamble.LoadAsync()).HandSets.Single().HasGame == false, "they wait for their game");

        // the summaries: a won game (with the hands above), a partial one (3rd, others still in), a $5 game, and a game a day later
        var ts1 = Path.Combine(files, "TS 9100000001.txt");
        File.WriteAllText(ts1, Ts147("9100000001", 1, 2, start, start.AddMinutes(2), [(Hero, "Bulgaria", 2), ("AlphaFox", "Germany", 0), ("Brazuca77", "Brazil", 0)], 1));
        var ts2 = Path.Combine(files, "TS 9100000002 partial.txt");
        File.WriteAllText(ts2, Ts147("9100000002", 1, 3, start.AddMinutes(1), null, [("Kiwi_Ace", "New Zealand", null), ("Matador.ES", "Spain", null), (Hero, "Bulgaria", 0)], 3));
        var ts3 = Path.Combine(files, "TS 9100000003.txt");
        File.WriteAllText(ts3, Ts147("9100000003", 5, 10, start.AddMinutes(4), start.AddMinutes(9), [("Volga99", "Russia", 10), (Hero, "Bulgaria", 0), ("Kiwi_Ace", "New Zealand", 0)], 2));
        var ts4 = Path.Combine(files, "TS 9100000004.txt");
        File.WriteAllText(ts4, Ts147("9100000004", 1, 2, start.AddDays(1), start.AddDays(1).AddMinutes(3), [(Hero, "Bulgaria", 2), ("RioGrande", "Brazil", 0), ("Danube", "Bulgaria", 0)], 1));
        File.WriteAllText(Path.Combine(files, "notes.txt"), "not a poker file");
        var b2 = await import.ReadAsync([files]);
        await import.CheckAsync(b2);
        Check(log, b2.Summaries.Count == 4 && b2.NewGames == 4 && b2.KnownHands == 3 && b2.NewHands == 0 && b2.Unread.Count == 1,
            $"a folder: 4 new games, the 3 hands already in, 1 other file ({b2.NewGames}/{b2.KnownHands}/{b2.Unread.Count})");
        Check(log, b2.Heroes.SequenceEqual([Hero]) && b2.Currencies.SequenceEqual(["USD"]), "you and the currency are found");
        var dialog = new SpinImportDialogViewModel(b2, await gamble.LoadAsync());
        Check(log, dialog.CanImport && dialog.Lines.Any(l => l.Label == "Games" && l.Value == "4 new") && dialog.HasMoney, $"the preview: {string.Join(" | ", dialog.Lines.Select(l => l.Label + " " + l.Value))}");
        var sw = Stopwatch.StartNew();
        var r2 = await import.ImportAsync(b2);
        Check(log, r2.GamesAdded == 4 && r2.SessionsMade == 2 && r2.RatesMissing, $"4 games in 2 sessions (an evening, the next evening); no rate offline ({r2.SessionsMade} sessions, {sw.ElapsedMilliseconds} ms)");
        var data = await gamble.LoadAsync();
        var games = data.Games.Where(g => g.IsImported).ToList();
        Check(log, games.Count == 4 && games.All(g => g.Currency == "USD" && g.Site == "PokerStars"), "the games keep their site and dollars");
        var won = games.Single(g => g.TournamentId == "9100000001");
        Check(log, won.Hands == 3 && won.Details.LastHandAt != null && won.Position == 1 && won.Prize == 2 && won.Multiplier == 2,
            $"the hands joined their game when its summary came ({won.Hands} hands)");
        Check(log, data.HandSets.Single().HasGame, "and they know it");
        var partial = games.Single(g => g.TournamentId == "9100000002");
        Check(log, partial.Position == 3 && !partial.Details.Complete && partial.Details.Players.Count(p => p.Place == 0) == 2, "a partial summary: you 3rd, the others' places not known");
        var sessions = data.All.Where(e => e.Details.Imported).OrderBy(e => e.Date).ToList();
        Check(log, sessions.Count == 2 && data.GamesOf(sessions[0].Id).Count == 3 && sessions[0].Details.Tables == 2,
            $"the first session: 3 games, 2 tables at once at most ({sessions[0].Details.Tables})");
        Check(log, sessions[0].Details.GamesCurrency == "USD" && sessions[0].Details.FxRate == null && sessions[0].Stake == 7,
            $"no rate yet: counted 1:1 ({sessions[0].Stake} in)");

        // the same files again: nothing new
        var b3 = await import.ReadAsync([files]);
        await import.CheckAsync(b3);
        Check(log, b3.NewGames == 0 && b3.KnownGames == 4 && b3.NewHands == 0 && !b3.HasNew, "the same files again: nothing new");
        var r3 = await import.ImportAsync(b3);
        data = await gamble.LoadAsync();
        Check(log, r3.GamesAdded == 0 && data.Games.Count(g => g.IsImported) == 4 && data.HandSets.Count == 1, "and nothing is doubled");

        // the partial game, saved again after it ended: the final places replace the first summary
        var ts2b = Path.Combine(files, "TS 9100000002 final.txt");
        File.WriteAllText(ts2b, Ts147("9100000002", 1, 3, start.AddMinutes(1), start.AddMinutes(6), [("Kiwi_Ace", "New Zealand", 3), ("Matador.ES", "Spain", 0), (Hero, "Bulgaria", 0)], 3));
        var b4 = await import.ReadAsync([ts2b]);
        await import.CheckAsync(b4);
        Check(log, b4.BetterGames == 1 && b4.NewGames == 0, "a later summary of the same game: an update");
        await import.ImportAsync(b4);
        data = await gamble.LoadAsync();
        partial = data.Games.Single(g => g.TournamentId == "9100000002");
        Check(log, partial.Details.Complete && partial.Details.Players.Single(p => p.Name == "Kiwi_Ace").Place == 1 && partial.Minutes == 5, "now with every place and its length");

        // a game logged by hand, and the same game from the file
        var handSession = new GambleEntry { Kind = GambleKind.Poker, Venue = "PokerStars", Status = GambleStatus.Finished, Date = day.AddHours(10), Minutes = 30 };
        handSession.SetDetails(new GambleDetails { Format = Spins.Standard, Tables = 1 });
        handSession.SettledAt = handSession.Date.AddMinutes(30);
        await gamble.AddAsync(handSession);
        await gamble.SetGamesAsync(handSession, [new PokerGame { Format = Spins.Standard, BuyIn = 1, Multiplier = 3, Position = 1, Prize = 3, PlayedAt = day.AddHours(10).AddMinutes(9) }]);
        var ts5 = Path.Combine(files, "TS 9100000005.txt");
        File.WriteAllText(ts5, Ts147("9100000005", 1, 3, day.AddHours(10).AddMinutes(4), day.AddHours(10).AddMinutes(8), [(Hero, "Bulgaria", 3), ("Pampas", "Argentina", 0), ("NordicNit", "Sweden", 0)], 1));
        var ts6 = Path.Combine(files, "TS 9100000006.txt");
        File.WriteAllText(ts6, Ts147("9100000006", 1, 2, day.AddHours(10).AddMinutes(12), day.AddHours(10).AddMinutes(16), [("Pampas", "Argentina", 2), (Hero, "Bulgaria", 0), ("Acropolis", "Greece", 0)], 2));
        var b5 = await import.ReadAsync([ts5, ts6]);
        var r5 = await import.ImportAsync(b5);
        data = await gamble.LoadAsync();
        var inHand = data.GamesOf(handSession.Id);
        Check(log, r5.GamesReplaced == 1 && inHand.Count == 2 && inHand.All(g => g.IsImported),
            $"the hand-logged game is replaced by the file's, and the other game of that time joins the session ({r5.GamesReplaced} replaced, {inHand.Count} games)");

        // a rate typed in: the sessions' amounts in euros follow
        await gamble.Fx.SetManualAsync("USD", "EUR", 0.9m);
        await gamble.FixMissingRatesAsync();
        data = await gamble.LoadAsync();
        var first = data.All.Where(e => e.Details.Imported).OrderBy(e => e.Date).First();
        Check(log, first.Details.FxRate == 0.9m && first.Stake == 6.3m && first.Details.GamesStake == 7, $"with a rate: $7 in = 6.30 € ({first.Stake})");
        Check(log, data.SpinCurrency == "USD", "Spin & Go shows the games in dollars");

        // a summary saved while you were still in the game: left out until it comes again finished
        var runningDir = Path.Combine(dir, "files-running");
        Directory.CreateDirectory(runningDir);
        var running = Ts147("9100000009", 1, 2, start.AddDays(2), null, [("Volga99", "Russia", null), ("Tequila", "Mexico", null), (Hero, "Bulgaria", null)], 1);
        running = running[..running.IndexOf("\r\nYou finished", StringComparison.Ordinal)] + "\r\n";
        File.WriteAllText(Path.Combine(runningDir, "TS running.txt"), running);
        var bRunning = await import.ReadAsync([runningDir]);
        Check(log, bRunning.StillRunning == 1 && bRunning.Summaries.Count == 0 && bRunning.IsEmpty, "a summary saved while you were still playing is left out");

        // deleting a session takes its games' hands with it; Undo brings both back
        var withHands = data.All.Where(e => e.Details.Imported).OrderBy(e => e.Date).First();
        var undo = await gamble.DeleteAsync([withHands]);
        data = await gamble.LoadAsync();
        Check(log, data.HandSets.Count == 0 && data.Games.All(g => g.TournamentId != "9100000001"), "deleting the session took its hands too");
        await undo();
        data = await gamble.LoadAsync();
        Check(log, data.HandSets.Count == 1 && data.Games.Single(g => g.TournamentId == "9100000001").Hands == 3 && data.HandSets[0].HasGame,
            "and Undo brought the games and the hands back");
    }

    // ===== the statistics =====

    private static async Task Stats147Async(string dir, StringBuilder log)
    {
        var import = Svc<SpinImportService>();
        var gamble = Svc<GambleService>();
        // 240 more games over ten days: mornings won 1 in 4, evenings 1 in 2 — the findings must see it
        var files = Path.Combine(dir, "files-many");
        Directory.CreateDirectory(files);
        var path = Path.Combine(files, "TS many.txt");
        File.WriteAllText(path, MadeUpGames147());
        var sw = Stopwatch.StartNew();
        var batch = await import.ReadAsync([path]);
        var r = await import.ImportAsync(batch);
        var importMs = sw.ElapsedMilliseconds;
        Check(log, r.GamesAdded == 240, $"240 games in one file ({r.GamesAdded}, {importMs} ms, {r.SessionsMade} sessions)");
        var data = await gamble.LoadAsync();
        sw.Restart();
        var a = SpinAnalysis.Build(data, new SpinFilter());
        var buildMs = sw.ElapsedMilliseconds;
        Check(log, a.Rows.Count == 246 && a.Currency == "USD", $"the analysis covers every Spin & Go game ({a.Rows.Count}, {buildMs} ms)");
        Check(log, a.All.ExpectedMultiplier is { } em && Math.Abs(em - 2.76) < 0.01 && a.All.BreakEven is { } be && Math.Abs(be - 1 / 2.76) < 0.001,
            $"the average pool at $1 is 2.76× (3 × $0.92), break-even {a.All.BreakEven:P1}");
        var many = SpinAnalysis.Narrow(a, a.Rows.Where(x => x.Game.TournamentId.StartsWith("92", StringComparison.Ordinal)).ToList());
        Check(log, many.All.Wins == 90, $"the made-up games: 30 + 60 wins ({many.All.Wins})");
        var parts = many.ByPartOfDay();
        var morning = parts.Single(g => g.Name.StartsWith("Morning", StringComparison.Ordinal));
        var evening = parts.Single(g => g.Name.StartsWith("Evening", StringComparison.Ordinal));
        Check(log, morning.Games == 120 && morning.Wins == 30 && evening.Wins == 60, $"mornings 30 of 120, evenings 60 of 120 ({morning.Wins}, {evening.Wins})");
        var insights = many.Insights();
        Check(log, insights.Any(i => i.Title.StartsWith("Evening", StringComparison.Ordinal) && i.Tone > 0 && Math.Abs(i.Z) > 2.58)
                   && insights.Any(i => i.Title.StartsWith("Morning", StringComparison.Ordinal) && i.Tone < 0),
            $"the findings see it: {string.Join(" | ", insights.Take(4).Select(i => $"{i.Title} {i.Strength} z={i.Z:0.0}"))}");
        Check(log, many.ByHourWindow().Count == 2 && many.ByHourWindow().Sum(g => g.Games) == 240 && many.ByWeekday().Sum(g => g.Games) == 240, "hour windows (09–12, 18–21) and weekdays add up");
        var volume = many.ByDayVolume();
        Check(log, volume.Count == 1 && volume[0].Games == 240 && volume[0].Name.Contains("11", StringComparison.Ordinal), $"days of 24 games each ({string.Join(", ", volume.Select(v => v.Name + " " + v.Games))})");
        var ofDay = many.ByGameOfDay();
        Check(log, ofDay.Count == 2 && ofDay[0].Games == 100 && ofDay[1].Games == 140, $"the day's games 1–10 and 11–25 ({string.Join(", ", ofDay.Select(v => v.Games))})");
        Check(log, many.All.Seconds == 30 && Math.Abs(many.All.HeadsUpReached!.Value - 0.5) < 1e-9 && Math.Abs(many.All.HeadsUpWon!.Value - 0.75) < 1e-9,
            $"heads-up: reached in half the games, won 3 of 4 ({many.All.HeadsUpReached:P0}, {many.All.HeadsUpWon:P0})");
        var levels = a.ByLevel();
        Check(log, levels.Count == 2 && levels.Any(l => l.Name == "$5" && l.Games == 1), $"two buy-ins: {string.Join(", ", levels.Select(l => l.Name + " " + l.Games))}");
        var tables = a.ByTables();
        Check(log, tables.Any(t => t.Name == "2 tables"), "tables at once: two at the same time in the first session");
        var runs = many.ByRunBefore();
        Check(log, runs.Sum(g => g.Games) == 240 && runs.Any(g => g.Name.Contains("without a win", StringComparison.Ordinal)), "after wins and losses");
        var opponents = SpinPeople.Opponents(a);
        Check(log, opponents.Count >= 12 && opponents.All(o => o.Name != Hero), $"opponents: {opponents.Count}, you not among them");
        var fox = opponents.Single(o => o.Name == "AlphaFox");
        Check(log, fox.Hands is { Hands: 3 } && fox.Country == "Germany", "an opponent with hands: AlphaFox, 3 hands, Germany");
        var countries = SpinPeople.CountriesOf(a);
        Check(log, countries.Any(c => c.Country == "Brazil" && c.Code == "BR" && c.Region == "South America"), "countries with codes and regions");
        var hands = SpinPeople.Hero(a);
        Check(log, hands.Hands == 3 && hands.AllIns.Count == 2 && hands.ChipEvWinRate is > 0.6, $"your hands: 3, two all-ins, chip-EV win rate {hands.ChipEvWinRate:P0}");
        var swings = a.Swings();
        Check(log, swings.BestRun >= 1 && swings.WorstRun >= 3, $"streaks: best {swings.BestRun}, worst {swings.WorstRun}");
        log.AppendLine($"   timings: import 240 games {importMs} ms, analysis of {a.Rows.Count} games {buildMs} ms");
    }

    // ===== the pages =====

    private static async Task Pages147Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        var dialogs = Svc<DialogService>();
        shell.NavigateTo("Gamble");
        await Task.Delay(1500);
        var page = shell.GetPage<GambleViewModel>("Gamble")!;
        await page.ReloadAsync();
        page.Show("Spins");
        var spins = page.SpinAndGo;
        await Until(() => spins.Analysis?.Rows.Count >= 246);
        spins.View = "overview";
        await Task.Delay(500);
        // 1.4.9: the bankroll's Balance (and Today) come before the 1.4.7 tiles
        Check(log, spins.Tiles.Count(t => t.Label is not ("Balance" or "Today")) == 8 && spins.HasGames && spins.Highlights.Count > 0,
            $"the overview: tiles and findings ({spins.Tiles.Count} tiles, {spins.Highlights.Count} findings)");
        Check(log, spins.Levels.Count == 3 && spins.HasLevels, "buy-in filter: every, $1, $5");
        Capture(window, Path.Combine(dir, "spin-overview.png"));
        var sw = Stopwatch.StartNew();
        foreach (var key in new[] { "buyins", "time", "opponents", "countries", "hands", "games" })
        {
            sw.Restart();
            spins.View = key;
            await Task.Delay(700);
            var p = spins.CurrentPage;
            Check(log, p != null && p.Key == key && !p.IsEmpty, $"the {key} view ({sw.ElapsedMilliseconds} ms with drawing)");
            Capture(window, Path.Combine(dir, $"spin-{key}.png"));
        }
        Check(log, spins.BuyInsPage.Levels.Count == 2 && spins.BuyInsPage.Compare.Rows.Count == 3, "buy-ins: two cards and a table with a total");
        Check(log, spins.TimePage.HourBars.Count == 24 && spins.TimePage.Heat.Count == 168 && spins.TimePage.Insights.Count > 0, "time: 24 hours, 7 × 24 grid, findings");
        spins.View = "opponents";
        await Task.Delay(300);
        spins.OpponentsPage.OpenName("AlphaFox");
        await Task.Delay(500);
        Check(log, spins.OpponentsPage.Selected is { Name: "AlphaFox", HasHands: true }, "an opponent opens with how they play");
        Capture(window, Path.Combine(dir, "spin-opponent.png"));
        spins.OpponentsPage.Search = "brazil";
        await Task.Delay(200);
        Check(log, spins.OpponentsPage.Table.Rows.Count == 2, $"search by country: 2 players from Brazil ({spins.OpponentsPage.Table.Rows.Count})");
        spins.OpponentsPage.Search = "";
        spins.View = "games";
        await Task.Delay(300);
        var row = spins.Analysis!.Rows.First(r => r.Game.TournamentId == "9100000001");
        spins.GamesPage.OpenCommand.Execute(row);
        await Task.Delay(500);
        Check(log, spins.GamesPage.Selected is { HasAllIns: true } g && g.Players.Rows.Count == 3, "a game opens with its players and all-ins");
        Capture(window, Path.Combine(dir, "spin-game.png"));
        spins.GamesPage.OpenCommand.Execute("AlphaFox");
        await Task.Delay(400);
        Check(log, spins.View == "opponents" && spins.OpponentsPage.Selected?.Name == "AlphaFox", "a player in a game opens their page in Opponents");
        spins.CountriesPage.OpenCommand.Execute("Brazil");
        await Task.Delay(300);
        Check(log, spins.View == "opponents" && spins.OpponentsPage.Search == "Brazil", "a country opens its players");
        spins.OpponentsPage.Search = "";
        spins.View = "games";
        await Task.Delay(300);
        spins.GamesPage.Search = "Kiwi";
        await Task.Delay(200);
        Check(log, spins.GamesPage.Table.Rows.Count > 0 && spins.GamesPage.Table.Rows.All(x => x.Tag is SpinRow sr && sr.Opponents.Any(o => o.Name == "Kiwi_Ace")), "games with a player");
        spins.GamesPage.Search = "";
        spins.SetLevelCommand.Execute("5");
        await Task.Delay(400);
        Check(log, spins.Analysis!.Rows.Count == 1 && spins.Filtered, "the $5 filter: one game");
        spins.ClearFiltersCommand.Execute(null);
        await Task.Delay(400);
        spins.Period = "week";
        await Task.Delay(400);
        Check(log, spins.Analysis!.Rows.All(r => r.Start >= Core.Format.StartOfWeek(DateTime.Today)), "this week only");
        spins.Period = "all";
        spins.View = "overview";
        await Task.Delay(400);

        // the preview dialog as it opens from the page
        var files = Path.Combine(dir, "files");
        var task = page.ImportSpinFilesAsync([files]);
        SpinImportDialogViewModel? preview = null;
        for (int i = 0; i < 50 && preview == null; i++)
        {
            await Task.Delay(100);
            preview = dialogs.Dialogs.OfType<SpinImportDialogViewModel>().LastOrDefault();
        }
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "spin-import-dialog.png"));
        Check(log, preview != null && !preview.CanImport, "the preview says when there's nothing new");
        preview?.Cancel();
        await task;
    }

    // ===== real files (this PC only) =====

    private static async Task SpinRealAsync(MainWindow window, MainWindowViewModel vm, string dir, string folders)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = Environment.GetCommandLineArgs().Contains("--debug-online");
        settings.Current.HiddenTabs = "";
        await Task.Delay(300);
        var import = Svc<SpinImportService>();
        var paths = folders.Split(';', StringSplitOptions.RemoveEmptyEntries);
        var sw = Stopwatch.StartNew();
        var batch = await import.ReadAsync(paths);
        await import.CheckAsync(batch);
        log.AppendLine($"read {batch.Files.Count} files in {sw.ElapsedMilliseconds} ms: {batch.Summaries.Count} summaries, {batch.Hands.Count} hands, {batch.Unread.Count} other, {batch.Failed.Count} failed");
        log.AppendLine($"new games {batch.NewGames}, new hands {batch.NewHands}, hands without a game {batch.HandsWithoutGame}, heroes {string.Join(",", batch.Heroes)}");
        sw.Restart();
        var r = await import.ImportAsync(batch);
        log.AppendLine($"imported in {sw.ElapsedMilliseconds} ms: {r}");
        var shell = vm.Shell!;
        shell.NavigateTo("Gamble");
        await Task.Delay(1500);
        var page = shell.GetPage<GambleViewModel>("Gamble")!;
        await page.ReloadAsync();
        page.Show("Spins");
        var spins = page.SpinAndGo;
        await Until(() => spins.Analysis?.Rows.Count > 0);
        var a = spins.Analysis!;
        log.AppendLine($"games {a.Rows.Count}, won {a.All.Wins}, net {a.Signed(a.All.Net)}, luck-free {a.Signed(a.All.LuckFreeNet)}, break-even {a.All.BreakEven:P1}");
        foreach (var key in new[] { "overview", "board", "buyins", "time", "opponents", "rivals", "countries", "hands", "games", "studio" })
        {
            spins.View = key;
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, $"real-{key}.png"));
        }
        File.WriteAllText(Path.Combine(dir, "real.txt"), log.ToString());
    }
}
#endif
