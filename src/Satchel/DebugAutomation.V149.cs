#if DEBUG
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Downloads;
using Satchel.Services.Poker;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.4.9 checks: Spin &amp; Go bankrolls (made from the sessions there were, import into a bankroll, deposits,
/// withdrawals, bonuses and corrections, the balance over time, months, the bankroll rule, the variance check, moving and
/// deleting, a private bankroll, deposits and withdrawals in Money), the streaks maths, the hand summary's feats and the
/// hand bucket list, every new view (Bankroll, Days, Streaks, Sessions, Bucket list, Head to head → Their style), Bookmarks
/// (groups, moving cards between them, card looks, the click), Videos (tabs, playlists, videos from other sites), the
/// download plan for other sites and GitHub's answers. Made-up names only. <c>--debug-v149-online</c> adds the real
/// internet: a whole YouTube playlist, Music's import, a public GitHub profile (octocat) and a video on another site.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V149TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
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
                     ("Streaks maths", () => { Streaks149(log); return Task.CompletedTask; }),
                     ("Hands and the bucket list", () => Bucket149Async(log)),
                     ("Bankrolls", () => Bankrolls149Async(log)),
                     ("Money", () => Money149Async(log)),
                     ("Views", () => Views149Async(window, vm, dir, log)),
                     ("Bookmarks", () => Bookmarks149Async(window, vm, dir, log)),
                     ("Videos", () => Videos149Async(window, vm, dir, log)),
                     ("Other sites and GitHub (offline)", () => { Offline149(log); return Task.CompletedTask; }),
                     ("GitHub page", () => GitHubPage149Async(window, vm, dir, log)),
                 })
        {
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            File.WriteAllText(Path.Combine(dir, "v149.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v149.txt"), log.ToString());
    }

    // ===== the streaks maths =====

    private static SpinRow Row149(int i, bool win, decimal profit, double mult = 2, int place = 0, DateTime? at = null)
    {
        var start = at ?? DateTime.Today.AddDays(-3).AddMinutes(i * 5);
        return new()
        {
            Game = new PokerGame { Id = i + 1, PlayedAt = start, Multiplier = mult, Position = win ? 1 : place > 0 ? place : 3 },
            BuyIn = 1, Prize = 1 + profit, Level = 1, Multiplier = mult, Place = win ? 1 : place > 0 ? place : 3, Players = 3,
            Start = start, End = start.AddMinutes(4), ExpectedMultiplier = 2.76
        };
    }

    private static void Streaks149(StringBuilder log)
    {
        // W W L L L W L W W W
        var pattern = new[] { true, true, false, false, false, true, false, true, true, true };
        var rows = pattern.Select((w, i) => Row149(i, w, w ? 1 : -1)).ToList();
        var s = SpinStreaks.Of(rows);
        Check(log, s.LongestWins == 3 && s.LongestLosses == 3, $"longest runs: 3 won, 3 without a win ({s.LongestWins}, {s.LongestLosses})");
        Check(log, s.Current is { Wins: true, Length: 3, IsCurrent: true }, $"the run now: 3 won ({s.Current?.Length})");
        Check(log, s.Runs.Count == 5 && s.Runs.Sum(r => r.Length) == 10, $"five runs covering every game ({s.Runs.Count})");
        Check(log, s.BestStretch?.Net == 3 && s.WorstStretch?.Net == -3, $"best stretch +3 (the last three), worst −3 ({s.BestStretch?.Net}, {s.WorstStretch?.Net})");
        Check(log, s.Drawdown?.Net == -3 && s.Drawdown.Games == 3, $"the biggest drop from a high: 3 over 3 games ({s.Drawdown?.Net}, {s.Drawdown?.Games})");
        Check(log, Math.Abs(SpinStreaks.ChanceOfRun(3, 0.5, 2) - 0.375) < 1e-9, $"a run of 2 in 3 coin flips: 3/8 ({SpinStreaks.ChanceOfRun(3, 0.5, 2)})");
        Check(log, Math.Abs(SpinStreaks.ChanceOfRun(10, 0.5, 10) - 1 / 1024.0) < 1e-9, "ten in a row in ten: 1/1024");
        var expected = SpinStreaks.ExpectedLongest(1000, 0.62);
        Check(log, expected is > 12 and < 16, $"1,000 games at a 38% win rate: the longest run without a win is about 13–15 by chance ({expected:0.0})");
        var counts = s.Counts(false);
        Check(log, counts.First(c => c.Length == 1).Yours == 1 && counts.First(c => c.Length == 3).Yours == 1, "runs without a win counted by length (one of 1, one of 3)");
        var days = SpinStreaks.Of(rows.Select((r, i) => Row149(i, r.IsWin, r.Profit)).ToList()).DayRuns;
        Check(log, days.Count == 1 && days[0].Up && days[0].Days == 1, $"days in a row: one winning day ({days.Count})");
        // an even day (net 0) is neither, as in Days: it breaks a run of winning days
        var evenRows = new List<SpinRow>
        {
            Row149(0, true, 1, at: DateTime.Today.AddDays(-5).AddHours(20)),
            Row149(1, true, 1, at: DateTime.Today.AddDays(-4).AddHours(20)), Row149(2, false, -1, at: DateTime.Today.AddDays(-4).AddHours(21)),
            Row149(3, true, 1, at: DateTime.Today.AddDays(-3).AddHours(20)),
        };
        var evenRuns = SpinStreaks.Of(evenRows).DayRuns;
        Check(log, evenRuns.Count == 2 && evenRuns.All(r => r.Up && r.Days == 1), $"an even day in between: two winning runs of one day, not one of three ({evenRuns.Count})");
    }

    // ===== hands: the feats and the bucket list =====

    private static string Hh149(string tournament, DateTime start) => $"""
PokerStars Hand #400000000001: Tournament #{tournament}, $0.92+$0.08 USD Hold'em No Limit - Level I (10/20) - {Stamp147(start)}
Table '{tournament} 1' 3-max Seat #1 is the button
Seat 1: AlphaFox (500 in chips)
Seat 2: TestHero (500 in chips)
Seat 3: Brazuca77 (500 in chips)
TestHero: posts small blind 10
Brazuca77: posts big blind 20
*** HOLE CARDS ***
Dealt to TestHero [7c 7d]
AlphaFox: folds
TestHero: raises 20 to 40
Brazuca77: calls 20
*** FLOP *** [7h Kd 2c]
TestHero: bets 40
Brazuca77: calls 40
*** TURN *** [7h Kd 2c] [Ks]
TestHero: bets 80
Brazuca77: calls 80
*** RIVER *** [7h Kd 2c Ks] [9d]
TestHero: checks
Brazuca77: checks
*** SHOW DOWN ***
TestHero: shows [7c 7d] (a full house, Sevens full of Kings)
Brazuca77: shows [Ah Qh] (a pair of Kings)
TestHero collected 320 from pot
*** SUMMARY ***
Total pot 320 | Rake 0
Board [7h Kd 2c Ks 9d]
Seat 1: AlphaFox (button) folded before Flop (didn't bet)
Seat 2: TestHero (small blind) showed [7c 7d] and won (320) with a full house, Sevens full of Kings
Seat 3: Brazuca77 (big blind) showed [Ah Qh] and lost with a pair of Kings



PokerStars Hand #400000000002: Tournament #{tournament}, $0.92+$0.08 USD Hold'em No Limit - Level I (10/20) - {Stamp147(start.AddSeconds(50))}
Table '{tournament} 1' 3-max Seat #2 is the button
Seat 1: AlphaFox (500 in chips)
Seat 2: TestHero (660 in chips)
Seat 3: Brazuca77 (340 in chips)
Brazuca77: posts small blind 10
AlphaFox: posts big blind 20
*** HOLE CARDS ***
Dealt to TestHero [7s 2d]
TestHero: raises 640 to 660 and is all-in
Brazuca77: calls 330 and is all-in
AlphaFox: calls 480 and is all-in
Uncalled bet (160) returned to TestHero
*** FLOP *** [7h 2c 2s]
*** TURN *** [7h 2c 2s] [Td]
*** RIVER *** [7h 2c 2s Td] [4h]
*** SHOW DOWN ***
TestHero: shows [7s 2d] (a full house, Deuces full of Sevens)
Brazuca77: shows [Kh Kd] (two pair, Kings and Deuces)
AlphaFox: shows [Ac Ad] (two pair, Aces and Deuces)
TestHero collected 320 from side pot
TestHero collected 1020 from main pot
AlphaFox finished the tournament in 2nd place
Brazuca77 finished the tournament in 3rd place
TestHero wins the tournament and receives $2.00 - congratulations!
*** SUMMARY ***
Total pot 1340 Main pot 1020. Side pot 320. | Rake 0
Board [7h 2c 2s Td 4h]
Seat 1: AlphaFox (big blind) showed [Ac Ad] and lost with two pair, Aces and Deuces
Seat 2: TestHero (button) showed [7s 2d] and won (1340) with a full house, Deuces full of Sevens
Seat 3: Brazuca77 (small blind) showed [Kh Kd] and lost with two pair, Kings and Deuces



""";

    private static async Task Bucket149Async(StringBuilder log)
    {
        var start = DateTime.Today.AddDays(-2).AddHours(20);
        var hands = PokerStarsHandReader.Read(Hh149("9490000001", start)).Where(h => h.IsTournament && h.Complete).ToList();
        Check(log, hands.Count == 2, $"two finished hands read ({hands.Count})");
        var feats1 = HandStats.HeroFeats(hands[0]).Select(f => f.Key).ToList();
        Check(log, feats1.Contains("flop:Set") && feats1.Contains("made:Full house"), $"hand 1: a set on the flop, a full house by the river ({string.Join(", ", feats1)})");
        var feats2 = HandStats.HeroFeats(hands[1]);
        Check(log, feats2.Any(f => f.Key == "ko:double" && f.Won) && feats2.Any(f => f.Key == "made:Full house" && f.Won),
            $"hand 2: a double knockout, won with a full house ({string.Join(", ", feats2.Select(f => f.Key))})");
        var summary = HandStats.Summarize(hands);
        Check(log, summary.Version >= 4 && summary.Feats.TryGetValue("made:Full house", out var fh) && fh.Count == 2 && fh.Won == 2 && fh.HandId == "400000000001",
            $"the summary (version 4) keeps the feats: full house ×2, first in hand #1 ({summary.Feats.GetValueOrDefault("made:Full house")?.HandId})");
        Check(log, HandStats.FeatName(HandRank.Evaluate([PokerText.Card("As"), PokerText.Card("Ks"), PokerText.Card("Qs"), PokerText.Card("Js"), PokerText.Card("Ts")]), []) == "Royal flush",
            "a royal flush is named as one");
        // into the app: the game and its hands, then the bucket list
        var import = Svc<SpinImportService>();
        var folder = Path.Combine(Path.GetTempPath(), "satchel-v149-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "TS 9490000001.txt"), Ts147("9490000001", 1, 2, start, start.AddMinutes(2), [(Hero, "Bulgaria", 2), ("AlphaFox", "Germany", 0), ("Brazuca77", "Brazil", 0)], 1));
        File.WriteAllText(Path.Combine(folder, "HH 9490000001.txt"), Hh149("9490000001", start));
        var r = await import.ImportAsync(await import.ReadAsync([folder]));
        Check(log, r.GamesAdded == 1 && r.HandsAdded == 2, $"the game and its 2 hands brought in ({r.GamesAdded}, {r.HandsAdded})");
        var data = await Svc<GambleService>().LoadAsync();
        var a = SpinAnalysis.Build(data, new SpinFilter());
        var items = SpinBucket.Build(a.Rows, [], []);
        bool Done(string key) => items.FirstOrDefault(i => i.Key == key)?.Done == true;
        Check(log, Done("flop:Set") && Done("made:Full house") && Done("hand:72o") && Done("allin:underdog") && Done("allin:20") && Done("allin:3way") && Done("ko:double"),
            $"the bucket list ticks: flop a set, a full house, won with 7-2, an all-in as the underdog, at 20% or less, against two, a double knockout ({string.Join(", ", items.Where(i => i.Done).Select(i => i.Key))})");
        Check(log, !Done("made:Royal flush") && !Done("pool:10") && items.First(i => i.Key == "set:pairs").Progress == 1,
            "not yet: a royal flush, a 10× pool; every pocket pair at 1 of 13");
        var first = items.First(i => i.Key == "ko:double");
        Check(log, first.Game?.Game.TournamentId == "9490000001" && first.HandId == "400000000002", $"the first time is kept with its game and hand (#{first.HandId})");
        var grid = SpinBucket.Hands(a.Rows);
        Check(log, grid.Count == 169 && grid.Count(h => h.Won > 0) == 2 && grid.First(h => h.Hand == "72o").Won == 1, $"169 starting hands, 2 won with (77, 72o) ({grid.Count(h => h.Won > 0)})");
        // goals of your own
        var own = new SpinBucketGoal { Title = "Play a $10 spin" };
        var withOwn = SpinBucket.Build(a.Rows, [own], ["pool:1000"]);
        Check(log, withOwn.Any(i => i.Own == own && !i.Done) && withOwn.All(i => i.Key != "pool:1000"), "a goal of your own is on the list; a hidden item isn't");
        try { Directory.Delete(folder, true); } catch { }
    }

    // ===== bankrolls =====

    private static async Task Bankrolls149Async(StringBuilder log)
    {
        var gamble = Svc<GambleService>();
        var import = Svc<SpinImportService>();
        var store = Svc<DataStore>();
        var data = await gamble.LoadAsync();
        Check(log, data.Bankrolls.Count == 1 && data.Bankrolls[0].DisplayName == "PokerStars" && data.Bankrolls[0].HasHero(Hero),
            $"the first import made a bankroll named after the site, with the screen name ({data.Bankrolls.Count}: {data.Bankrolls.FirstOrDefault()?.DisplayName})");
        var main = data.Bankrolls[0];
        Check(log, data.All.Where(data.IsSpinSession).All(e => e.BankrollId == main.Id), "every Spin & Go session is in it");

        // a session from before bankrolls: it joins the open bankroll
        var old = new GambleEntry { Kind = GambleKind.Poker, Status = GambleStatus.Finished, Venue = "PokerStars", Date = DateTime.Today.AddDays(-30), SettledAt = DateTime.Today.AddDays(-30).AddHours(1), Minutes = 60 };
        old.SetDetails(new GambleDetails { Format = Spins.Standard, Online = true });
        await gamble.AddAsync(old);
        await gamble.AddGameAsync(old, new PokerGame { Format = Spins.Standard, BuyIn = 1, Prize = 2, Multiplier = 2, Position = 1, PlayedAt = DateTime.Today.AddDays(-30).AddMinutes(10), Currency = "USD" });
        await store.RunAsync(db => db.GambleEntries.Where(e => e.Id == old.Id).ExecuteUpdate(s => s.SetProperty(e => e.BankrollId, 0)));
        data = await gamble.LoadAsync();
        Check(log, data.All.First(e => e.Id == old.Id).BankrollId == main.Id, "a session without a bankroll joins the open one by itself");

        // 240 made-up games into it
        var many = Path.Combine(Path.GetTempPath(), "satchel-v149m-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(many);
        File.WriteAllText(Path.Combine(many, "TS many.txt"), MadeUpGames147());
        var r = await import.ImportAsync(await import.ReadAsync([many]));
        Check(log, r.GamesAdded == 240 && r.BankrollId == main.Id, $"240 made-up games went to the bankroll with the screen name ({r.GamesAdded}, {r.BankrollId})");
        try { Directory.Delete(many, true); } catch { }

        // money in and out
        main.Start = 20;
        await gamble.UpdateBankrollAsync(main);
        await gamble.AddMoveAsync(new SpinBankrollMove { BankrollId = main.Id, Kind = BankrollMoveKind.Deposit, Amount = 50, Fee = 1, Date = DateTime.Today.AddDays(-10), Method = "Skrill" });
        await gamble.AddMoveAsync(new SpinBankrollMove { BankrollId = main.Id, Kind = BankrollMoveKind.Withdrawal, Amount = 30, Fee = 2, Date = DateTime.Today.AddDays(-5), Method = "Skrill" });
        await gamble.AddMoveAsync(new SpinBankrollMove { BankrollId = main.Id, Kind = BankrollMoveKind.Withdrawal, Amount = 10, Date = DateTime.Today.AddDays(-1), IsPending = true });
        await gamble.AddMoveAsync(new SpinBankrollMove { BankrollId = main.Id, Kind = BankrollMoveKind.Bonus, Amount = 5, Date = DateTime.Today.AddDays(-2) });
        await gamble.AddMoveAsync(new SpinBankrollMove { BankrollId = main.Id, Kind = BankrollMoveKind.Adjustment, Amount = -1.5m, Date = DateTime.Today });
        data = await gamble.LoadAsync();
        main = data.BankrollById(main.Id)!;
        var s = SpinBankrolls.Of(data, main);
        var results = SpinAnalysis.Build(data, new SpinFilter(Bankroll: main.Id, Currency: data.BankrollCurrency(main))).Rows.Sum(x => x.Profit);
        Check(log, s.Deposits == 50 && s.Withdrawals == 40 && s.Pending == 10 && s.Bonuses == 5 && s.Adjustments == -1.5m && s.DepositFees == 1 && s.WithdrawalFees == 2,
            $"in 50 (fee 1) · out 40, 10 on its way (fee 2) · bonus 5 · correction −1.50 ({s.Deposits}, {s.Withdrawals}, {s.Pending}, {s.Bonuses}, {s.Adjustments})");
        Check(log, s.Results == results && s.Balance == 20 + 50 - 40 + 5 - 1.5m + results, $"balance = 20 + 50 − 40 + 5 − 1.50 + the games {Amounts.Signed(results, "USD")} = {s.Balance}");
        Check(log, s.CashedProfit == 40 - 2 - 50 - 1 - 20, $"taken out beyond what went in: 38 − 51 − 20 = {s.CashedProfit}");
        Check(log, s.Timeline.Count == 1 + s.Games + 5 && s.Timeline[^1].Balance == s.Balance && s.Timeline[0].Kind == BankrollPoint.Start,
            $"the balance over time: the start, every game and move, ending at the balance ({s.Timeline.Count} points)");
        var months = SpinBankrolls.Months(s);
        Check(log, months.Count > 0 && months[0].EndBalance == s.Balance, $"month by month, the newest ending at the balance ({months.Count} months)");
        var ladder = SpinBankrolls.Ladder(s);
        var one = ladder.First(l => l.BuyIn == 1);
        Check(log, s.Level == 1 && Math.Abs(one.BuyIns - (double)s.Balance) < 0.001 && one.Status.Length > 0, $"at $1 the balance is {one.BuyIns:0.#} buy-ins ({one.Status})");
        var outlook = SpinBankrolls.Outlook(s);
        Check(log, outlook != null && outlook.ChanceUp is >= 0 and <= 1 && outlook.ChanceBroke is >= 0 and <= 1 && outlook.LowEnd <= outlook.MedianEnd && outlook.MedianEnd <= outlook.HighEnd,
            $"the variance check: up {outlook?.ChanceUp:P0}, broke {outlook?.ChanceBroke:P0}, ends {outlook?.LowEnd}–{outlook?.HighEnd}");
        Check(log, SpinBankrolls.Outlook(s)?.MedianEnd == outlook?.MedianEnd, "the same games give the same runs (seeded)");

        // a second bankroll; a few sessions move into it
        var second = new SpinBankroll { Name = "Challenge", Site = "PokerStars", Currency = "USD", Start = 20, StartedAt = DateTime.Today.AddDays(-15), SortOrder = 1, Color = "teal" };
        await gamble.AddBankrollAsync(second);
        var some = data.All.Where(e => e.BankrollId == main.Id).OrderBy(e => e.Date).Take(2).Select(e => e.Id).ToList();
        var moved = await gamble.MoveSessionsAsync(main.Id, second.Id, some);
        data = await gamble.LoadAsync();
        var a2 = SpinAnalysis.Build(data, new SpinFilter(Bankroll: second.Id));
        Check(log, moved == 2 && a2.Rows.Count > 0 && a2.Rows.All(x => x.BankrollId == second.Id), $"two sessions moved: the second bankroll's games ({a2.Rows.Count})");
        var all = SpinBankrolls.All(data);
        Check(log, all.Count == 2 && all[main.Id].Games + all[second.Id].Games == SpinAnalysis.Build(data, new SpinFilter()).Rows.Count, "every game is in one bankroll or the other");

        // a private bankroll hides its sessions and games
        var privacy = Svc<PrivacyService>();
        await privacy.SetAsync(second, true, quiet: true);
        data = await gamble.LoadAsync();
        Check(log, data.Bankrolls.All(b => b.Id != second.Id) && data.All.All(e => e.BankrollId != second.Id), "a private bankroll hides its sessions (and so their games)");
        await privacy.SetAsync(second, false, quiet: true);

        // deleting a bankroll (with its games) and undoing it
        data = await gamble.LoadAsync();
        second = data.BankrollById(second.Id)!;
        int before = data.Games.Count;
        var undo = await gamble.DeleteBankrollAsync(second);
        data = await gamble.LoadAsync();
        Check(log, data.Bankrolls.Count == 1 && data.Games.Count < before, $"deleting a bankroll takes its games ({before} → {data.Games.Count})");
        await undo();
        data = await gamble.LoadAsync();
        Check(log, data.Bankrolls.Count == 2 && data.Games.Count == before, $"undo brings it back with its games ({data.Games.Count})");
    }

    private static async Task Money149Async(StringBuilder log)
    {
        var gamble = Svc<GambleService>();
        var links = Svc<LedgerLinks>();
        var ledger = Svc<Ledger>();
        var store = Svc<DataStore>();
        await ledger.SeedAsync();
        var accounts = store.Run(db => db.MoneyAccounts.ToList());
        var bank = accounts.First(a => a.Name == "Bank card");
        var savings = accounts.First(a => a.Name == "Savings");
        var b = new SpinBankroll { Name = "Money test", Site = "Winamax", Currency = "EUR", Start = 0, StartedAt = DateTime.Today, SortOrder = 5 };
        await gamble.AddBankrollAsync(b);
        await links.SetGambleSiteAccountAsync("Winamax", savings.Id);
        await gamble.AddMoveAsync(new SpinBankrollMove { BankrollId = b.Id, Kind = BankrollMoveKind.Deposit, Amount = 50, Fee = 1, Date = DateTime.Today, MoneyAccountId = bank.Id });
        await gamble.AddMoveAsync(new SpinBankrollMove { BankrollId = b.Id, Kind = BankrollMoveKind.Withdrawal, Amount = 30, Fee = 2, Date = DateTime.Today, MoneyAccountId = bank.Id });
        var pending = new SpinBankrollMove { BankrollId = b.Id, Kind = BankrollMoveKind.Withdrawal, Amount = 10, Date = DateTime.Today, MoneyAccountId = bank.Id, IsPending = true };
        await gamble.AddMoveAsync(pending);
        await gamble.AddMoveAsync(new SpinBankrollMove { BankrollId = b.Id, Kind = BankrollMoveKind.Bonus, Amount = 5, Date = DateTime.Today, Note = "chest" });
        await gamble.AddMoveAsync(new SpinBankrollMove { BankrollId = b.Id, Kind = BankrollMoveKind.Adjustment, Amount = 3, Date = DateTime.Today });
        await WaitLinks();
        var ids = store.Run(db => db.SpinBankrollMoves.IgnoreQueryFilters().Where(m => m.BankrollId == b.Id).Select(m => m.Id).ToList()).ToHashSet();
        List<MoneyEntry> Mine() => store.Run(db => db.MoneyEntries.IgnoreQueryFilters().Where(e => e.SpinMoveId != null).ToList()).Where(e => ids.Contains(Math.Abs(e.SpinMoveId!.Value))).ToList();
        var entries = Mine();
        var deposit = entries.FirstOrDefault(e => e.IsTransfer && e.AccountId == bank.Id && e.TransferAccountId == savings.Id);
        var withdrawal = entries.FirstOrDefault(e => e.IsTransfer && e.AccountId == savings.Id && e.TransferAccountId == bank.Id);
        Check(log, deposit?.Amount == 50 && withdrawal?.Amount == 28, $"a deposit is a transfer bank → the site's account (50); a withdrawal site → bank, less its fee (28) ({deposit?.Amount}, {withdrawal?.Amount})");
        Check(log, entries.Count(e => !e.IsTransfer && e.Direction == EntryDirection.Expense && e.Note.Contains("fee")) == 2, "each fee is money out");
        Check(log, entries.Any(e => !e.IsTransfer && e.Direction == EntryDirection.Income && e.Amount == 5 && e.AccountId == savings.Id), "a bonus is money in, in the site's account");
        Check(log, entries.Count == 5, $"the withdrawal on its way and the correction stay out of Money ({entries.Count} entries)");
        pending.IsPending = false;
        await gamble.UpdateMoveAsync(pending);
        await WaitLinks();
        entries = Mine();
        Check(log, entries.Count == 6 && entries.Any(e => e.IsTransfer && e.Amount == 10), "once it arrives, it's in Money");
        Check(log, entries.All(e => e.IsLinked && e.LinkedTab == "Gamble"), "they're locked in Money (changed in Spin & Go)");
        var undo = await gamble.DeleteBankrollAsync(b);
        await WaitLinks();
        Check(log, Mine().Count == 0, "deleting the bankroll takes them out of Money");
        await undo();
        await WaitLinks();
        // the undo adds them again (new ids, as elsewhere in Gamble)
        ids = store.Run(db => db.SpinBankrollMoves.IgnoreQueryFilters().Where(m => m.BankrollId == b.Id).Select(m => m.Id).ToList()).ToHashSet();
        Check(log, ids.Count == 5 && Mine().Count == 6, $"undo brings the moves back, and their entries in Money ({ids.Count}, {Mine().Count})");
        await gamble.DeleteBankrollAsync(store.Run(db => db.SpinBankrolls.IgnoreQueryFilters().First(x => x.Id == b.Id)));
        await WaitLinks();
        await links.SetGambleSiteAccountAsync("Winamax", null);
    }

    // ===== the views =====

    private static async Task Views149Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await GamblePage148(vm);
        var spins = page.SpinAndGo;
        await page.ReloadAsync();
        var data = page.Data!;
        var main = data.Bankrolls.First(b => b.DisplayName == "PokerStars");
        spins.Bankroll = 0;
        spins.View = "overview";
        await Task.Delay(300);
        Check(log, spins.BankrollCards.Count == 3 && spins.BankrollCards[0].IsAll && spins.BankrollCards.Count(c => c.IsSelected) == 1,
            $"the strip: every bankroll, then each one ({spins.BankrollCards.Count})");
        Check(log, spins.Tiles.Any(t => t.Label == "Balance") && spins.RecentDays.Rows.Count > 0, "the overview shows the balance and the recent days");
        Capture(window, Path.Combine(dir, "overview-all.png"));
        spins.Bankroll = main.Id;
        await Task.Delay(300);
        Check(log, spins.Analysis!.Rows.All(r => r.BankrollId == main.Id) && spins.Analysis.Currency == "USD", "one bankroll: only its games, in its currency");
        spins.View = "bankroll";
        await Task.Delay(400);
        var bp = spins.BankrollPage;
        Check(log, !bp.IsAll && bp.Name == "PokerStars" && bp.Tiles.Count >= 8 && bp.Points.Count > 100 && bp.Moves.Rows.Count == 5 && bp.Months.Rows.Count > 0 && bp.Ladder.Rows.Count > 0 && bp.HasOutlook,
            $"Bankroll: tiles, the balance over time, 5 moves, months, the rule, the variance check ({bp.Tiles.Count}, {bp.Points.Count}, {bp.Moves.Rows.Count})");
        Capture(window, Path.Combine(dir, "bankroll.png"));
        // a withdrawal recorded through its dialog, the way a person would
        var balanceBefore = SpinBankrolls.Of(page.Data!, main).Balance;
        var dialogs = Svc<DialogService>();
        var withdraw = spins.WithdrawCommand.ExecuteAsync(spins.BankrollCards.First(c => c.Id == main.Id));
        SpinMoveDialogViewModel? md = null;
        for (int i = 0; i < 30 && md == null; i++) { await Task.Delay(100); md = dialogs.Dialogs.OfType<SpinMoveDialogViewModel>().LastOrDefault(); }
        var preview = md?.BalanceText ?? "";
        if (md != null) { md.AmountText = "12.50"; md.FeeText = "0.50"; md.Method = "Skrill"; preview = md.BalanceText; md.SaveCommand.Execute(null); }
        await withdraw;
        await Until(() => bp.Moves.Rows.Count == 6, 50);
        var afterWithdraw = SpinBankrolls.Of(page.Data!, page.Data!.BankrollById(main.Id)!);
        Check(log, md != null && bp.Moves.Rows.Count == 6 && afterWithdraw.Balance == balanceBefore - 12.5m && afterWithdraw.WithdrawalFees == 2.5m && preview.Contains("→"),
            $"a withdrawal through its dialog: the balance {balanceBefore} → {afterWithdraw.Balance}, the fee counted, the dialog showed \"{preview}\"");
        spins.Bankroll = 0;
        await Task.Delay(300);
        Check(log, bp.IsAll && bp.Bankrolls.Rows.Count == 2 && bp.Tiles.Count > 0, $"Bankroll with every bankroll: the table of bankrolls ({bp.Bankrolls.Rows.Count})");
        Capture(window, Path.Combine(dir, "bankroll-all.png"));
        spins.Bankroll = main.Id;
        spins.View = "days";
        await Task.Delay(400);
        var dp = spins.DaysPage;
        var dayCount = spins.Analysis!.Rows.Select(x => x.Start.Date).Distinct().Count();
        Check(log, dp.Table.Rows.Count == dayCount && dp.Calendar.Count > 0 && dp.Tiles.Count == 8 && dp.Weekdays.Rows.Count > 0, $"Days: every day ({dp.Table.Rows.Count} of {dayCount}), the calendar, the tiles");
        dp.OpenDayCommand.Execute(spins.Analysis.Rows[0].Start.Date);
        Check(log, dp.HasSelected && dp.Selected!.Games.Rows.Count == spins.Analysis.Rows.Count(x => x.Start.Date == spins.Analysis.Rows[0].Start.Date), "a day opens with its games");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "days.png"));
        spins.View = "streaks";
        await Task.Delay(400);
        var sp = spins.StreaksPage;
        Check(log, sp.Tiles.Count == 10 && sp.WinRuns.Rows.Count > 0 && sp.LossRuns.Rows.Count > 0 && sp.Strip.Count == Math.Min(200, spins.Analysis.Rows.Count) && sp.Droughts.Rows.Count == 6,
            $"Streaks: tiles, the runs, the strip of the last games, the waits ({sp.Tiles.Count}, {sp.Strip.Count})");
        Capture(window, Path.Combine(dir, "streaks.png"));
        spins.View = "sessions";
        await Task.Delay(300);
        Check(log, spins.SessionsPage.Rows.Count > 0 && spins.SessionsPage.Tiles.Count == 5, $"Sessions: the list and the tiles ({spins.SessionsPage.Rows.Count})");
        Capture(window, Path.Combine(dir, "sessions.png"));
        spins.Bankroll = 0;
        spins.View = "bucket";
        await Task.Delay(400);
        var bk = spins.BucketPage;
        var (gridHands, _) = SpinBucketPage.ReportData(spins.Owner.Data!);
        Check(log, bk.Groups.Count >= 5 && gridHands.Count == 169 && gridHands.Sum(h => h.Combos.Count) == 1326 && bk.DoneText.Contains(" of "),
            $"Bucket list: {bk.DoneText}, {bk.Groups.Count} categories, every starting hand for the report");
        bk.NewGoal = "Play a $10 spin";
        await bk.AddGoalCommand.ExecuteAsync(null);
        await Until(() => bk.Groups.Any(g => g.Title == "Your own"), 30);
        var mine = bk.Groups.FirstOrDefault(g => g.Title == "Your own")?.Items.FirstOrDefault();
        Check(log, mine != null && !mine.Done, "a goal of your own is added");
        if (mine != null)
        {
            await bk.ToggleGoalCommand.ExecuteAsync(mine);
            await Until(() => bk.Groups.FirstOrDefault(g => g.Title == "Your own")?.Items.FirstOrDefault()?.Done == true, 30);
            Check(log, bk.Groups.First(g => g.Title == "Your own").Items[0].Done, "and ticked off");
        }
        Capture(window, Path.Combine(dir, "bucket.png"));
        // head to head: their style
        spins.View = "rivals";
        await Task.Delay(400);
        spins.RivalsPage.OpenName("AlphaFox");
        await Task.Delay(300);
        var rival = spins.RivalsPage.Selected;
        Check(log, rival != null && rival.HasStyle && rival.StylePoints.Any(p => p.Kind == StylePoint.Them) && rival.StylePoints.Any(p => p.Kind == StylePoint.Pool)
                   && rival.Traits.Rows.Count > 10 && rival.Ranges?.Cells.Count == 169 && (rival.Tips.Count > 0 || rival.StyleLabel == "Not enough hands yet"),
            $"Head to head → their style: the map, {rival?.Traits.Rows.Count} traits against the average opponent, tips, estimated ranges ({rival?.Name}: style {rival?.HasStyle}, points {string.Join("/", rival?.StylePoints.Select(p => p.Kind) ?? [])}, ranges {rival?.Ranges?.Cells.Count}, tips {rival?.Tips.Count})");
        Capture(window, Path.Combine(dir, "rivals-style.png"));
        // a style from enough hands: a made-up calling station against a made-up pool
        var poolCounts = new PlayerCounts { Hands = 10000, Vpip = 5500, Pfr = 3300, OpenOpp = 6000, OpenShove = 600, FacedShove = 2000, CalledShove = 600 };
        var station = new PlayerCounts { Hands = 300, Vpip = 250, Pfr = 40, OpenOpp = 200, OpenShove = 2, FacedShove = 60, CalledShove = 45 };
        var prof = PlayerStyle.Profile(station, poolCounts);
        Check(log, prof.Known && prof.Label == "Loose-passive" && prof.Chips.Contains("Calling station") && prof.Chips.Contains("Calls all-ins wide") && prof.Tips.Any(t => t.Contains("call an all-in")),
            $"a made-up calling station: {prof.Label} · {string.Join(", ", prof.Chips)} · {prof.Tips.Count} tips");
        var few = PlayerStyle.Profile(new PlayerCounts { Hands = 5, Vpip = 3, Pfr = 1 }, poolCounts);
        Check(log, !few.Known && few.Tips.Count == 0 && few.Label == "Not enough hands yet", "5 hands: not enough for a style yet");
        var top = PlayerStyle.TopRange(0.1);
        Check(log, top.Contains("AA") && top.Contains("KK") && !top.Contains("72o") && PlayerStyle.Order[0].Hand == "AA" && PlayerStyle.Order.Count == 169,
            $"the hand order for ranges: AA first, the top 10% has AA and KK but not 7-2 ({top.Count} hands)");
        spins.View = "overview";
    }

    // ===== Bookmarks =====

    private static async Task Bookmarks149Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        shell.NavigateTo("Bookmarks");
        await Until(() => shell.GetPage<BookmarksViewModel>("Bookmarks") != null, 50);
        var page = shell.GetPage<BookmarksViewModel>("Bookmarks")!;
        await Task.Delay(400);
        foreach (var u in new[] { "https://example.com/a", "https://example.org/b", "https://example.net/c", "https://example.com/d" }) await page.AddUrlAsync(u);
        var dialogs = Svc<DialogService>();
        // a new group (the dialog is filled in like a person would)
        var task = page.NewGroupCommand.ExecuteAsync(null);
        CategoryDialogViewModel? group = null;
        for (int i = 0; i < 30 && group == null; i++) { await Task.Delay(100); group = dialogs.Dialogs.OfType<CategoryDialogViewModel>().LastOrDefault(); }
        if (group != null) { group.Name = "Poker tools"; group.Color = "teal"; group.SaveCommand.Execute(null); }
        await task;
        Check(log, page.Sections.Any(s => s.Title == "Poker tools" && s.IsEmpty && s.IsGroup) && page.FolderNames.Contains("Poker tools"),
            "a new group shows at once, empty, ready for cards");
        // a card dragged into it
        var card = page.Visible.First(b => b.Url == "https://example.org/b");
        var target = page.Sections.First(s => s.Title == "Poker tools");
        target.Items.Add(card);
        page.Sections.First(s => s.Items.Contains(card) && !ReferenceEquals(s, target)).Items.Remove(card);
        await page.ReorderBookmarksCommand.ExecuteAsync(new ReorderEventArgs { Item = card, SourceList = target.Items, TargetList = target.Items, TargetTag = target, NewIndex = 0 });
        var stored = Svc<DataStore>().Run(db => db.Bookmarks.ToList()).First(b => b.Url == "https://example.org/b");
        Check(log, stored.Folder == "Poker tools", $"a card dragged into a group is in it ({stored.Folder})");
        Check(log, page.Sections.First(s => s.Title == "Poker tools").Items.Count == 1, "the group shows its card");
        // the page's look and a card's own
        page.CardStyle = "tile";
        Check(log, page.Visible.All(b => b.IsTile), "Tiles: every card a big icon");
        var custom = page.Visible.First(b => b.Url == "https://example.com/a");
        var task2 = page.CustomizeCommand.ExecuteAsync(custom);
        BookmarkCardDialogViewModel? look = null;
        for (int i = 0; i < 30 && look == null; i++) { await Task.Delay(100); look = dialogs.Dialogs.OfType<BookmarkCardDialogViewModel>().LastOrDefault(); }
        if (look != null) { look.Style = "compact"; look.Badge = "♠"; look.Color = "rose"; look.ShowNotes = true; look.SaveCommand.Execute(null); }
        await task2;
        Check(log, custom.IsCompact && custom.HasBadge && custom.HasAccent && custom.CardStyle == "compact", "a card's own look: compact, a badge, an accent");
        page.CardStyle = "full";
        Check(log, custom.IsCompact && page.Visible.Where(b => b != custom).All(b => b.IsFull), "its own look stays when the page's changes");
        page.ClickOpens = true;
        Check(log, Svc<SettingsService>().Current.BookmarksClickOpens, "a click can open the link (a setting)");
        page.ClickOpens = false;
        page.GroupBy = "site";
        Check(log, page.Sections.Any(s => s.Title == "example.com" && s.Items.Count == 2), $"grouped by site ({string.Join(", ", page.Sections.Select(s => s.Title))})");
        page.GroupBy = "folder";
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "bookmarks.png"));
        // deleting the group keeps its links
        var task3 = page.DeleteGroupCommand.ExecuteAsync(page.Sections.First(s => s.Title == "Poker tools"));
        ConfirmDialogViewModel? confirm = null;
        for (int i = 0; i < 30 && confirm == null; i++) { await Task.Delay(100); confirm = dialogs.Dialogs.OfType<ConfirmDialogViewModel>().LastOrDefault(); }
        confirm?.ConfirmCommand.Execute(null);
        await task3;
        stored = Svc<DataStore>().Run(db => db.Bookmarks.ToList()).First(b => b.Url == "https://example.org/b");
        Check(log, stored.Folder == "" && page.Sections.All(s => s.Title != "Poker tools"), "deleting a group: its links stay, out of a group");
    }

    // ===== Videos =====

    private static async Task Videos149Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        // a channel and its videos, a playlist with two of them and one of its own, a video from another site
        var channel = new VideoChannel { YoutubeId = "UCtest149", Title = "Made-up Channel", Handle = "@madeup149" };
        await store.AddAsync(channel);
        var videos = Enumerable.Range(1, 4).Select(i => new Video { YoutubeId = $"vid149{i:00000}", ChannelId = channel.Id, Title = $"Channel video {i}", Author = "Made-up Channel", PublishedAt = DateTime.Today.AddDays(-i), State = VideoState.New }).ToList();
        await store.AddRangeAsync(videos);
        var loose = new Video { YoutubeId = "pl149000001", Title = "Only in the playlist", Author = "Someone", State = VideoState.Seen };
        var external = new Video { YoutubeId = "vimeo-149", Site = "Vimeo", SourceUrl = "https://vimeo.com/149", Title = "A made-up Vimeo video", Author = "Someone", IsSaved = true, State = VideoState.Seen };
        await store.AddAsync(loose);
        await store.AddAsync(external);
        var playlist = new VideoPlaylist { Name = "Made-up course", SourceUrl = "https://www.youtube.com/playlist?list=PLmadeup149" };
        await store.AddAsync(playlist);
        await store.AddRangeAsync(new[] { new VideoPlaylistItem { PlaylistId = playlist.Id, VideoId = videos[2].Id, SortOrder = 0 }, new VideoPlaylistItem { PlaylistId = playlist.Id, VideoId = loose.Id, SortOrder = 1 },
            new VideoPlaylistItem { PlaylistId = playlist.Id, VideoId = videos[0].Id, SortOrder = 2 } });
        var shell = vm.Shell!;
        shell.NavigateTo("Videos");
        await Until(() => shell.GetPage<VideosViewModel>("Videos") != null, 50);
        var page = shell.GetPage<VideosViewModel>("Videos")!;
        // Wait for the first load (a fixed 800 ms once wasn't enough, 1.5.0) and say how long it took.
        var loadWatch = System.Diagnostics.Stopwatch.StartNew();
        await Until(() => page.Playlists.Any(p => p.Id == playlist.Id), 100);
        log.AppendLine($"  ..   Videos loaded in {loadWatch.ElapsedMilliseconds} ms");
        await Task.Delay(200);
        page.SelectSectionCommand.Execute("All");
        Check(log, page.Visible.Any(v => v.Id == external.Id) && page.Visible.All(v => v.Id != loose.Id),
            "All videos: another site's video shows; a video that's only in a playlist stays in its playlist");
        Check(log, external.IsExternal && external.Url == "https://vimeo.com/149", "a video from another site keeps its link");
        page.SelectPlaylistCommand.Execute(page.Playlists.First(p => p.Id == playlist.Id));
        Check(log, page.Section == "Playlist" && page.Visible.Select(v => v.Id).SequenceEqual(new[] { videos[2].Id, loose.Id, videos[0].Id }),
            $"a playlist in its own order ({string.Join(", ", page.Visible.Select(v => v.Title))})");
        Check(log, page.Playlists.First(p => p.Id == playlist.Id).Count == 3 && page.PlaylistInfo.Contains("3 videos"), $"its progress ({page.PlaylistInfo})");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "videos-playlist.png"));
        // a tab of its own
        var dialogs = Svc<DialogService>();
        var task = page.NewTabCommand.ExecuteAsync(null);
        CategoryDialogViewModel? tab = null;
        for (int i = 0; i < 30 && tab == null; i++) { await Task.Delay(100); tab = dialogs.Dialogs.OfType<CategoryDialogViewModel>().LastOrDefault(); }
        if (tab != null) { tab.Name = "Poker"; tab.SaveCommand.Execute(null); }
        await task;
        Check(log, page.Tabs.Count == 2 && page.CurrentTab != 0 && page.Channels.Count == 0 && page.Playlists.Count == 0, "a new tab: empty, and it's open");
        page.SelectTabCommand.Execute(page.Tabs[0]);
        Check(log, page.CurrentTab == 0 && page.Channels.Any(c => c.Id == channel.Id), "back on the first tab: the channel is there");
        // the channel moves into the tab
        var poker = page.Tabs[1];
        var move = page.MoveChannelToTabCommand.ExecuteAsync(page.Channels.First(c => c.Id == channel.Id));
        PickDialogViewModel? pick = null;
        for (int i = 0; i < 30 && pick == null; i++) { await Task.Delay(100); pick = dialogs.Dialogs.OfType<PickDialogViewModel>().LastOrDefault(); }
        pick?.Close(new PickOption(poker.Name, "", poker.Icon, poker, poker.Color));
        await move;
        Check(log, page.Channels.All(c => c.Id != channel.Id) && page.Tabs[1].NewCount == 4 && page.Tabs[0].NewCount == 0,
            $"a channel moved to the tab takes its new videos along ({page.Tabs[1].NewCount} new there)");
        page.SelectTabCommand.Execute(page.Tabs[1]);
        Check(log, page.Channels.Count == 1 && page.NewCount == 4, "the tab shows its channel and its new videos");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "videos-tab.png"));
        // a private tab: gone with everything in it while private items are hidden (the page reloads without it)
        var privacy = Svc<PrivacyService>();
        var pokerTab = page.Tabs[1].Tab!;
        var before = page;
        await privacy.SetAsync(pokerTab, true, quiet: true);
        VideosViewModel? hidden = null;
        await Until(() => (hidden = shell.GetPage<VideosViewModel>("Videos")) != null && !ReferenceEquals(hidden, before) && hidden.Tabs.Count > 0, 80);
        Check(log, hidden != null && !ReferenceEquals(hidden, before) && hidden.Tabs.Count == 1 && hidden.CurrentTab == 0 && hidden.Channels.All(c => c.Id != channel.Id) && hidden.Tabs[0].NewCount == 0,
            $"a private tab disappears with its channel and its new videos ({hidden?.Tabs.Count} tabs, {hidden?.Channels.Count} channels)");
        await privacy.SetAsync(pokerTab, false, quiet: true);
        await shell.ReloadPagesAsync(all: false);
        await Until(() => shell.GetPage<VideosViewModel>("Videos") is { } again && !ReferenceEquals(again, hidden) && again.Tabs.Count == 2, 80);
        page = shell.GetPage<VideosViewModel>("Videos")!;
        Check(log, page.Tabs.Count == 2, "not private any more: the tab is back");
        // deleting the tab moves everything back
        var del = page.EditTabCommand.ExecuteAsync(page.Tabs[1]);
        CategoryDialogViewModel? edit = null;
        for (int i = 0; i < 30 && edit == null; i++) { await Task.Delay(100); edit = dialogs.Dialogs.OfType<CategoryDialogViewModel>().LastOrDefault(); }
        edit?.DeleteCommand.Execute(null);
        ConfirmDialogViewModel? confirm = null;
        for (int i = 0; i < 30 && confirm == null; i++) { await Task.Delay(100); confirm = dialogs.Dialogs.OfType<ConfirmDialogViewModel>().LastOrDefault(); }
        confirm?.ConfirmCommand.Execute(null);
        await del;
        await Until(() => page.Tabs.Count == 1, 30);
        Check(log, page.Tabs.Count == 1 && page.CurrentTab == 0 && page.Channels.Any(c => c.Id == channel.Id), "deleting the tab brings its channel back to the first tab");
    }

    // ===== other sites and GitHub, offline =====

    private static void Offline149(StringBuilder log)
    {
        Check(log, OtherSites.LocalId("Vimeo", "76979871") == "vimeo-76979871" && OtherSites.LocalId("Twitter", "a/b?c") == "twitter-a-b-c", "ids of Satchel's own for other sites' videos");
        var json = """{"id":"76979871","title":"The New Vimeo Player","uploader":"Vimeo","duration":62,"upload_date":"20131008","extractor_key":"Vimeo","webpage_url":"https://vimeo.com/76979871","thumbnail":"https://i.vimeocdn.com/x.jpg"}""";
        using (var doc = System.Text.Json.JsonDocument.Parse(json))
        {
            var info = OtherSites.ReadInfo(doc.RootElement, "");
            Check(log, info.Site == "Vimeo" && info.Title == "The New Vimeo Player" && info.Duration == 62 && info.Published == new DateTime(2013, 10, 8) && info.Url == "https://vimeo.com/76979871",
                "yt-dlp's answer read: site, title, length, date, link");
        }
        var formats = new List<VideoDownloadService.FormatInfo>
        {
            new("hls-720", "mp4", "avc1", "mp4a", 720, 2000, 0, "m3u8_native", ""),
            new("http-540", "mp4", "avc1", "mp4a", 540, 1500, 0, "https", ""),
        };
        var noFf = VideoDownloadService.PlanOther(formats, "1080", ffmpeg: false);
        var ff = VideoDownloadService.PlanOther(formats, "720", ffmpeg: true);
        var hlsOnly = VideoDownloadService.PlanOther([formats[0]], "1080", ffmpeg: false);
        Check(log, noFf?.Label == "540p" && noFf.Selector!.Contains("protocol^=http") && ff?.Selector!.StartsWith("bv*[height<=720]") == true && hlsOnly == null,
            $"another site's downloads: without FFmpeg a single file (540p), with it the best up to 720p, a stream in pieces needs FFmpeg ({noFf?.Label}, {ff?.Label})");
        // GitHub's answers
        var repos = GitHubService.ReadRepos("""[{"id":1,"name":"Hello","full_name":"octo/Hello","owner":{"login":"octo"},"private":false,"fork":false,"stargazers_count":7,"forks_count":2,"open_issues_count":3,"language":"C#","pushed_at":"2026-11-01T10:00:00Z","license":{"spdx_id":"MIT"},"topics":["a","b"]}]""");
        Check(log, repos.Count == 1 && repos[0].FullName == "octo/Hello" && repos[0].Stars == 7 && repos[0].License == "MIT" && repos[0].Topics.Count == 2 && repos[0].PushedAt != null, "repositories read");
        var releases = GitHubService.ReadReleases("""[{"tag_name":"v1.4.8","name":"1.4.8","published_at":"2026-11-14T12:00:00Z","assets":[{"name":"Satchel.zip","download_count":12,"size":100},{"name":"Satchel.zip.sha256","download_count":3,"size":1}]}]""");
        Check(log, releases.Count == 1 && releases[0].Downloads == 15, "releases with their downloads");
        var runs = GitHubService.ReadRuns("""{"workflow_runs":[{"id":5,"name":"build","head_branch":"main","status":"completed","conclusion":"failure","run_number":9}]}""");
        Check(log, runs.Count == 1 && runs[0].Failed && !runs[0].Running, "Actions runs: a failed one");
        var events = GitHubService.ReadEvents("""[{"type":"PushEvent","repo":{"name":"octo/Hello"},"actor":{"login":"octo"},"created_at":"2026-11-14T10:00:00Z","payload":{"ref":"refs/heads/main","size":2,"commits":[{"message":"Fix it\nmore"}]}},{"type":"WatchEvent","repo":{"name":"octo/Hello"},"created_at":"2026-11-14T09:00:00Z","payload":{}}]""");
        Check(log, events.Count == 2 && events[0].Text == "pushed 2 commits to main: Fix it" && events[1].Text == "starred it", $"events in words ({events.FirstOrDefault()?.Text})");
        var issues = GitHubService.ReadIssues("""[{"number":4,"title":"A bug","user":{"login":"x"},"comments":1},{"number":5,"title":"A change","user":{"login":"y"},"pull_request":{}}]""");
        Check(log, issues.Count(i => i.IsPull) == 1 && issues.Count(i => !i.IsPull) == 1, "issues and pull requests told apart");
        var before = new GitHubSnapshot { FetchedAt = DateTime.Now.AddHours(-1), Repos = [new GitHubRepo { FullName = "octo/Hello", Name = "Hello", Stars = 5, Forks = 2, OpenIssues = 3 }] };
        before.Details["octo/Hello"] = new GitHubRepoDetails { Releases = [], Runs = [] };
        var after = new GitHubSnapshot { FetchedAt = DateTime.Now, Repos = [new GitHubRepo { FullName = "octo/Hello", Name = "Hello", Stars = 7, Forks = 2, OpenIssues = 3 }, new GitHubRepo { FullName = "octo/New", Name = "New" }] };
        after.Details["octo/Hello"] = new GitHubRepoDetails { Releases = releases, Runs = runs };
        var changes = GitHubService.Compare(before, after);
        Check(log, changes.Any(c => c.Text.Contains("2 new stars")) && changes.Any(c => c.Text.Contains("New repository")) && changes.Any(c => c.Text.Contains("v1.4.8"))
                   && changes.Any(c => c.Text.Contains("failed")), $"what's new: stars, a repository, a release, a failed run ({changes.Count})");
        // the YouTube playlist page reader on the 2025 layout (offline)
        var page = YouTubePlaylists.Read("""{"contents":[{"lockupViewModel":{"contentId":"abcdefghijk","contentType":"LOCKUP_CONTENT_TYPE_VIDEO","metadata":{"lockupMetadataViewModel":{"title":{"content":"First"},"metadata":{"contentMetadataViewModel":{"metadataRows":[{"metadataParts":[{"text":{"content":"Some Channel"}}]}]}}}},"contentImage":{"thumbnailViewModel":{"overlays":[{"thumbnailBottomOverlayViewModel":{"badges":[{"thumbnailBadgeViewModel":{"text":"1:02:03"}}]}}]}}}},{"continuationItemRenderer":{"continuationEndpoint":{"continuationCommand":{"token":"NEXT"}}}}],"metadata":{"playlistMetadataRenderer":{"title":"A list"}}}""");
        Check(log, page.Items.Count == 1 && page.Items[0].Id == "abcdefghijk" && page.Items[0].Author == "Some Channel" && page.Items[0].Duration == 3723 && page.Continuation == "NEXT" && page.Title == "A list",
            "YouTube's 2025 playlist layout read: id, title, channel, length, the next page");
        var page2 = YouTubePlaylists.Read("""{"contents":[{"lockupViewModel":{"contentId":"bcdefghijkl","contentType":"LOCKUP_CONTENT_TYPE_VIDEO"}},{"continuationItemViewModel":{"trigger":"CONTINUATION_TRIGGER_ON_ITEM_SHOWN","continuationCommand":{"innertubeCommand":{"commandMetadata":{"webCommandMetadata":{"sendPost":true,"apiUrl":"/youtubei/v1/browse"}},"continuationCommand":{"token":"NEXT2","request":"CONTINUATION_REQUEST_TYPE_BROWSE"}}}}}]}""");
        Check(log, page2.Items.Count == 1 && page2.Continuation == "NEXT2", $"the November 2026 layout: the next page's token one level deeper ({page2.Continuation})");
    }

    private static async Task GitHubPage149Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        shell.NavigateTo("GitHub");
        await Until(() => shell.GetPage<GitHubViewModel>("GitHub") != null, 50);
        var page = shell.GetPage<GitHubViewModel>("GitHub")!;
        await Task.Delay(400);
        Check(log, !page.IsConnected, "GitHub: not connected yet — the connect card");
        page.LoginInput = "someone";
        await page.ConnectCommand.ExecuteAsync(null);
        Check(log, !page.IsConnected && page.ConnectError.Contains("Online features"), $"offline it says why it can't connect ({page.ConnectError})");
        Capture(window, Path.Combine(dir, "github-connect.png"));
    }

    // ===== the internet =====

    private static async Task V149OnlineAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = true;
        settings.Current.HiddenTabs = "";
        await Task.Delay(500);
        var web = Svc<WebService>();
        log.AppendLine("== YouTube playlists ==");
        try
        {
            // a public channel's uploads: well over 100 videos, so the continuation pages are read
            var list = await YouTubePlaylists.FetchAsync(web, "UUX6b17PVsYBQ0ip5gyeme-Q", default, null, 450);
            Check(log, list != null && list.Items.Count >= 300 && list.Items.All(i => i.Id.Length == 11) && list.Items.Count(i => i.Title.Length > 0) > 290 && !list.FromFeed,
                $"a long playlist read past the first 100 ({list?.Items.Count} videos, {list?.Items.Count(i => i.Duration > 0)} with a length, partial {list?.Partial})");
            var tracks = await Svc<MusicService>().FetchPlaylistAsync("PL8dPuuaLjXtPAJr1ysd5yGIyiSFuh0mIL");
            Check(log, tracks is { Tracks.Count: > 10 }, $"Music brings in a whole playlist ({tracks?.Tracks.Count} tracks, \"{tracks?.Title}\")");
        }
        catch (Exception ex) { Check(log, false, "playlists threw: " + ex); }
        log.AppendLine("== GitHub ==");
        try
        {
            var github = Svc<GitHubService>();
            var problem = await github.ConnectAsync("octocat", "");
            Check(log, problem == null && github.Account.Login == "octocat" && github.Snapshot.Repos.Count > 3 && github.Snapshot.Profile?.Avatar != null,
                $"a public profile connects: {github.Snapshot.Repos.Count} repositories, the avatar ({problem})");
            var hello = github.Snapshot.Repos.FirstOrDefault(r => r.Name == "Hello-World");
            var details = hello == null ? null : await github.FetchDetailsAsync(hello);
            Check(log, details != null && details.Commits.Count > 0, $"a repository's details: {details?.Commits.Count} commits, {details?.Issues.Count} open issues");
            var shell = vm.Shell!;
            shell.NavigateTo("GitHub");
            await Until(() => shell.GetPage<GitHubViewModel>("GitHub") != null, 50);
            var page = shell.GetPage<GitHubViewModel>("GitHub")!;
            await Task.Delay(800);
            Check(log, page.IsConnected && page.Repos.Count == github.Snapshot.Repos.Count && page.Tiles.Count >= 5, $"the page lists them ({page.Repos.Count})");
            if (hello != null) await page.OpenRepoAsync(hello.FullName);
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "github.png"));
            log.AppendLine($"   requests left this hour: {github.Snapshot.RateRemaining}");
            await github.DisconnectAsync();
        }
        catch (Exception ex) { Check(log, false, "GitHub threw: " + ex); }
        log.AppendLine("== Another site ==");
        try
        {
            var tools = Svc<VideoDownloadService>().Tools;
            if (tools.YtDlp == null) log.AppendLine("   (yt-dlp isn't in Tools — skipped)");
            else
            {
                var (info, error) = await OtherSites.ReadAsync(tools, "https://www.dailymotion.com/video/x5kesuj");
                Check(log, info != null && info.Site == "Dailymotion" && info.Title.Length > 0 && info.Duration > 0, $"a Dailymotion video read with yt-dlp: \"{info?.Title}\" ({error})");
                var (archive, aerr) = await OtherSites.ReadAsync(tools, "https://archive.org/details/XD300-23_68HighlightsAResearchCntAugHumanIntellect");
                Check(log, archive != null && archive.Title.Length > 0 && archive.Site == "Internet Archive", $"an Internet Archive video: \"{archive?.Title}\" from {archive?.Site} ({aerr})");
                var (vimeo, verr) = await OtherSites.ReadAsync(tools, "https://vimeo.com/76979871");
                log.AppendLine($"   Vimeo (wants a sign-in in November 2026): {(vimeo != null ? "read" : verr)}");
            }
        }
        catch (Exception ex) { Check(log, false, "another site threw: " + ex); }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v149-online.txt"), log.ToString());
    }
}
#endif
