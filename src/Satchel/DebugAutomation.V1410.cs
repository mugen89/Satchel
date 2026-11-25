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

namespace Satchel;

/// <summary>
/// Version 1.4.10 checks: every exact starting hand (1,326, the bucket list's grid), the flop odds (counted over every flop),
/// the hand summary's new parts (your cards hand by hand, what you did, players dealt in, the flops, heads-up, the knockouts,
/// how you went out) on a known hand history and on made-up Spin &amp; Go games played out hand by hand by simple made-up
/// players (the truth of each game is kept and compared), the Heads-up and Cards views, the new Bucket list grid and items,
/// the Board tiles, the Studio groupings and an older summary worked out again. Made-up names only.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V1410TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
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
        var sims = new List<SpinSim1410>();
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("Every exact starting hand", () => { Combos1410(log); return Task.CompletedTask; }),
                     ("Flop odds", () => { Flops1410(log); return Task.CompletedTask; }),
                     ("The summary's new parts", () => { Summary1410(log); return Task.CompletedTask; }),
                     ("Made-up games played out", () => { Simulated1410(log, sims); return Task.CompletedTask; }),
                     ("Into the app", () => Import1410Async(dir, log, sims)),
                     ("Views", () => Views1410Async(window, vm, dir, log, sims)),
                     ("An older summary worked out again", () => Upgrade1410Async(log)),
                 })
        {
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            File.WriteAllText(Path.Combine(dir, "v1410.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1410.txt"), log.ToString());
    }

    // ===== every exact starting hand =====

    private static void Combos1410(StringBuilder log)
    {
        var cells = new List<(int Row, int Col, List<(int High, int Low)> Combos)>();
        for (int r = 0; r < 13; r++)
            for (int c = 0; c < 13; c++)
                cells.Add((r, c, SpinBucket.CombosOf(r, c).ToList()));
        var all = cells.SelectMany(x => x.Combos).ToList();
        var keys = all.Select(x => PokerText.ComboText(x.High, x.Low)).ToHashSet(StringComparer.Ordinal);
        Check(log, cells.Count == 169 && all.Count == 1326 && keys.Count == 1326, $"169 hands, 1,326 exact hands, none twice ({all.Count}, {keys.Count} different)");
        Check(log, cells.All(x => x.Combos.Count == (x.Row == x.Col ? 6 : x.Row < x.Col ? 4 : 12)), "a pair has six, a suited hand four, an offsuit hand twelve");
        // every pair of two different cards is there once
        int every = 0;
        for (int a = 0; a < 52; a++)
            for (int b = 0; b < a; b++)
                if (keys.Contains(PokerText.ComboText(a, b))) every++;
        Check(log, every == 1326, $"every two cards of the 52 are one of them ({every})");
        // each sits in its hand's cell: the class matches the cell, and the suits' square fits the kind
        bool fits = cells.All(x => x.Combos.All(k =>
        {
            var combo = new SpinCombo(PokerText.ComboText(k.High, k.Low), k.High, k.Low, 0, 0, 0, null, null);
            bool place = x.Row == x.Col ? combo.SuitRow < combo.SuitColumn : x.Row < x.Col ? combo.SuitRow == combo.SuitColumn : combo.SuitRow != combo.SuitColumn;
            return PokerText.HandClass(k.High, k.Low) == SpinBucket.HandAt(x.Row, x.Col) && place && combo.SuitRow is >= 0 and < 4 && combo.SuitColumn is >= 0 and < 4;
        }));
        Check(log, fits, "each in its hand's cell; suited on the square's diagonal, a pair above it, offsuit around it");
        var aces = cells.First(x => x.Row == 0 && x.Col == 0).Combos.Select(k => new SpinCombo(PokerText.ComboText(k.High, k.Low), k.High, k.Low, 0, 0, 0, null, null).Text).ToList();
        Check(log, string.Join(" ", aces) == "A♠ A♥ A♠ A♦ A♠ A♣ A♥ A♦ A♥ A♣ A♦ A♣", $"the six pocket aces, spades first ({string.Join(" ", aces)})");
        Check(log, PokerText.ComboText(PokerText.Card("Kh"), PokerText.Card("As")) == "AsKh" && PokerText.ComboCards("AsKh") is [var x1, var x2] && x1 == PokerText.Card("As") && x2 == PokerText.Card("Kh")
                   && PokerText.ComboCards("AsAs").Length == 0 && PokerText.ComboCards("Zz9c").Length == 0, "the cards written as one hand (\"AsKh\", the higher first) and read back");
        var counts = new SpinCombo("AsKh", PokerText.Card("As"), PokerText.Card("Kh"), 4, 2, 3.5, DateTime.Today, null);
        Check(log, counts.CountsText == "dealt 4 · won 2 · +3.5 bb" && counts.HighCard == "A♠" && counts.LowCard == "K♥" && !counts.HighIsRed && counts.LowIsRed,
            $"an exact hand's counts and cards ({counts.CountsText})");
    }

    // ===== the flop odds =====

    private static void Flops1410(StringBuilder log)
    {
        // every flop of the 50 cards left, counted the way the summary counts flops
        FlopCounts Every(string a, string b)
        {
            var hole = new[] { PokerText.Card(a), PokerText.Card(b) };
            var rest = Enumerable.Range(0, 52).Where(c => !hole.Contains(c)).ToArray();
            var f = new FlopCounts();
            for (int i = 0; i < rest.Length; i++)
                for (int j = i + 1; j < rest.Length; j++)
                    for (int k = j + 1; k < rest.Length; k++)
                        f.Count(hole, [rest[i], rest[j], rest[k]]);
            return f;
        }
        var pair = Every("7c", "7d");
        Check(log, pair.PairFlops == 19600 && pair.PairSets == 2304 && Math.Abs(FlopCounts.SetChance - pair.PairSets / 19600.0) < 1e-12,
            $"a pocket pair: 2,304 of the 19,600 flops give a set or better ({pair.PairSets}, {FlopCounts.SetChance:P2})");
        var suited = Every("As", "Ks");
        Check(log, suited.SuitedFlops == 19600 && suited.SuitedFlushes == 165 && suited.SuitedDraws == 2145, $"two suited cards: a flush 165, a flush draw 2,145 ({suited.SuitedFlushes}, {suited.SuitedDraws})");
        Check(log, suited.UnpairedFlops == 19600 && suited.UnpairedPairs == 6356 && suited.UnpairedTwoPairs == 680,
            $"two different ranks: a pair or better 6,356, two pair or better 680 ({suited.UnpairedPairs}, {suited.UnpairedTwoPairs})");
        var off = Every("Ah", "Kd");
        Check(log, off.SuitedFlops == 0 && off.UnpairedPairs == 6356 && off.PairFlops == 0, "offsuit: no flush counts, the same pairs");
    }

    // ===== the summary's new parts on a known hand history =====

    private static void Summary1410(StringBuilder log)
    {
        var start = DateTime.Today.AddDays(-2).AddHours(20);
        var s = HandStats.Summarize(PokerStarsHandReader.Read(Hh149("9410000001", start)).Where(h => h.IsTournament && h.Complete));
        Check(log, s.Version == 5 && s.HeroHoles.SequenceEqual(["7d7c", "7s2d"]) && s.HasHoles, $"version 5 keeps your cards hand by hand, the higher card first ({string.Join(", ", s.HeroHoles)})");
        Check(log, s.HeroMarks == "ff" && s.TookPotAt(0) && s.TookPotAt(1) && s.MarksAt(0) == 15 && s.MarksAt(5) == 0,
            $"what you did: took the pot, played it, saw the flop, went to a showdown — both hands ({s.HeroMarks})");
        Check(log, s.Seated == "33" && s.SeatedAt(1) == 3 && s.SeatedAt(2) == 0, $"three dealt in, both hands ({s.Seated})");
        Check(log, s.Flops is { PairFlops: 1, PairSets: 1, UnpairedFlops: 1, UnpairedPairs: 1, UnpairedTwoPairs: 1, SuitedFlops: 0 },
            "the flops: 77 hit a set; 7-2 paired both (a full house)");
        Check(log, s.HeadsUpShare < 0 && s.HeadsUpWith == "", "never heads-up: both knocked out in one hand");
        Check(log, s.FirstOut == "Brazuca77" && s.FirstOutBy == Hero && s.HeroKnockouts == 2 && s.HeroKnocked.SequenceEqual(["AlphaFox", "Brazuca77"]),
            $"the first out (3rd) and who did it; you knocked out two ({s.FirstOut} by {s.FirstOutBy}; {string.Join(", ", s.HeroKnocked)})");
        Check(log, s.HeroOutAt == -1 && s.HeroOutBy == "" && s.HeroOutHand == "", "you didn't go out");
        Check(log, Math.Abs(s.NetBbAt(0) - 8) < 1e-9, $"your net in big blinds hand by hand (+8 in hand 1: {s.NetBbAt(0)})");
        // the JSON keeps them
        var back = System.Text.Json.JsonSerializer.Deserialize<HandSetSummary>(System.Text.Json.JsonSerializer.Serialize(s))!;
        Check(log, back.HeroHoles.Count == 2 && back.HeroMarks == "ff" && back.Flops.PairSets == 1 && back.HeroKnocked.Count == 2, "and they're saved with it");
        var old = System.Text.Json.JsonSerializer.Deserialize<HandSetSummary>("""{"Version":4,"Hero":"TestHero","Hands":3}""")!;
        Check(log, !old.HasHoles && old.HeadsUpShare < 0 && old.HeroOutAt == -1 && old.MarksAt(0) == 0, "a summary from before 1.4.10 reads as having none of it");
    }

    // ===== made-up games played out hand by hand =====

    /// <summary>A made-up Spin &amp; Go played out by simple made-up players: its hand histories (the hands you were in) and the truth.</summary>
    private sealed class SpinSim1410
    {
        public required string Id { get; init; }
        public required string[] Names { get; init; }
        public DateTime Start { get; init; }
        public DateTime End { get; set; }
        public string Hands { get; set; } = "";
        public int HeroPlace { get; set; }
        public double Multiplier { get; init; } = 2;
        public List<string> Order { get; } = [];   // 1st, 2nd, 3rd
        public double HeadsUpShare { get; set; } = -1;
        public int HeadsUpHands { get; set; }
        public string FirstOut { get; set; } = "";
        public string FirstOutBy { get; set; } = "";
        public string HeroOutBy { get; set; } = "";
        public List<string> HeroKnocked { get; } = [];
        public List<string> HeroHoles { get; } = [];
        public List<bool> HeroPots { get; } = [];
        public int HandsWritten { get; set; }
    }

    private static readonly (int Small, int Big)[] Levels1410 =
        [(10, 20), (15, 30), (20, 40), (30, 60), (40, 80), (50, 100), (60, 120), (80, 160), (100, 200), (120, 240), (150, 300), (180, 360), (200, 400), (250, 500), (300, 600)];

    private static string Roman1410(int n)
    {
        var map = new (int, string)[] { (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") };
        var sb = new StringBuilder();
        foreach (var (v, r) in map) while (n >= v) { sb.Append(r); n -= v; }
        return sb.ToString();
    }

    /// <summary>
    /// Plays one Spin &amp; Go out: three players with 500 chips, blinds up every five hands, each player shoving, raising,
    /// limping, calling or folding by how strong their two cards are (and how deep they are), betting made hands after the
    /// flop. Pots and side pots are shared out by the hands' ranks. Only the hands you were in are written.
    /// </summary>
    private static SpinSim1410 Simulate1410(string id, DateTime start, Random rng, string[] opponents, long firstHandId)
    {
        var names = new[] { Hero, opponents[0], opponents[1] }.OrderBy(_ => rng.Next()).ToArray();
        var style = names.Select(n => n == Hero ? 0.0 : n == opponents[0] ? -0.03 : 0.03).ToArray(); // a loose one, a tight one
        double roll = rng.NextDouble();
        var sim = new SpinSim1410 { Id = id, Names = names, Start = start, Multiplier = roll < 0.75 ? 2 : roll < 0.93 ? 3 : roll < 0.98 ? 5 : 10 };
        var stack = new long[] { 500, 500, 500 };
        int button = rng.Next(3), handNo = 0;
        long handId = firstHandId;
        var t = start;
        var text = new StringBuilder();
        var finished = new List<(int Seat, int Place)>();
        int Next(int i) { for (int k = 1; k <= 3; k++) { int j = (i + k) % 3; if (stack[j] > 0) return j; } return i; }
        while (stack.Count(x => x > 0) > 1 && handNo < 400)
        {
            if (handNo > 0) button = Next(button);
            var (small, big) = Levels1410[Math.Min(handNo / 5, Levels1410.Length - 1)];
            int level = Math.Min(handNo / 5, Levels1410.Length - 1) + 1;
            handNo++;
            var alive = Enumerable.Range(0, 3).Where(i => stack[i] > 0).ToList();
            bool headsUp = alive.Count == 2;
            int sbSeat = headsUp ? button : Next(button), bbSeat = Next(sbSeat);
            var preOrder = headsUp ? new List<int> { sbSeat, bbSeat } : [button, sbSeat, bbSeat];
            var postOrder = headsUp ? new List<int> { bbSeat, sbSeat } : [sbSeat, bbSeat, button];
            var deck = Enumerable.Range(0, 52).OrderBy(_ => rng.Next()).ToArray();
            var hole = new int[3][];
            int d = 0;
            foreach (var i in alive) hole[i] = [deck[d++], deck[d++]];
            var board = deck.Skip(d).Take(5).ToArray();
            int heroSeat = Array.IndexOf(names, Hero);
            bool heroIn = stack[heroSeat] > 0;
            var startStacks = (long[])stack.Clone();
            var lines = new List<string>();
            var commit = new long[3];
            var total = new long[3];
            var folded = new bool[3];
            var allIn = new bool[3];
            foreach (var i in Enumerable.Range(0, 3).Where(i => stack[i] == 0)) folded[i] = true;
            int raiser = -1;
            void Put(int i, long amount)
            {
                amount = Math.Min(amount, stack[i]);
                stack[i] -= amount;
                commit[i] += amount;
                total[i] += amount;
                if (stack[i] == 0) allIn[i] = true;
            }
            string AllInText(int i) => allIn[i] ? " and is all-in" : "";
            Put(sbSeat, small);
            lines.Add($"{names[sbSeat]}: posts small blind {commit[sbSeat]}{AllInText(sbSeat)}");
            Put(bbSeat, big);
            lines.Add($"{names[bbSeat]}: posts big blind {commit[bbSeat]}{AllInText(bbSeat)}");
            lines.Add("*** HOLE CARDS ***");
            if (heroIn) lines.Add($"Dealt to {Hero} [{PokerText.CardsText(hole[heroSeat])}]");
            int Left() => alive.Count(i => !folded[i]);
            // one round of betting; the board so far for after the flop
            void Round(List<int> order, int shown)
            {
                long current = commit.Max();
                var acted = new HashSet<int>();
                for (int guard = 0; guard < 12; guard++)
                {
                    bool any = false;
                    foreach (var i in order)
                    {
                        if (folded[i] || allIn[i] || Left() < 2) continue;
                        if (acted.Contains(i) && commit[i] == current) continue;
                        if (alive.Count(x => !folded[x] && !allIn[x]) == 1 && commit[i] >= current) continue;
                        long toCall = current - commit[i];
                        double eq = SpinCards.EquityOf(PokerText.HandClass(hole[i][0], hole[i][1])) - style[i];
                        double depth = (stack[i] + commit[i]) / (double)big;
                        string act;
                        long raiseTo = 0;
                        if (shown == 0)
                        {
                            bool unopened = current <= big;
                            if (unopened && toCall == 0) act = eq >= 0.62 ? "shove" : "check";
                            else if (unopened)
                            {
                                double shoveAt = depth < 8 ? 0.45 : depth < 13 ? 0.54 : 0.63;
                                act = eq >= shoveAt ? "shove" : depth >= 10 && eq >= 0.52 && rng.NextDouble() < 0.6 ? "raise" : eq >= 0.46 && rng.NextDouble() < 0.5 ? "call" : "fold";
                                raiseTo = 2 * big;
                            }
                            else if (toCall >= stack[i]) act = eq >= (depth < 6 ? 0.42 : depth < 12 ? 0.52 : 0.6) ? "call" : "fold";
                            else act = eq >= 0.66 ? "shove" : eq >= 0.5 ? "call" : "fold";
                        }
                        else
                        {
                            int made = HandRank.Evaluate(hole[i].Concat(board.Take(shown)).ToArray()) >> 20;
                            if (toCall == 0)
                            {
                                bool bet = made >= 2 || (made == 1 && rng.NextDouble() < 0.5) || (i == raiser && shown == 3 && rng.NextDouble() < 0.5);
                                act = bet ? "bet" : "check";
                                raiseTo = Math.Max(big, total.Sum() / 2);
                            }
                            else act = made >= 3 && rng.NextDouble() < 0.4 ? "shove" : made >= 1 || rng.NextDouble() < 0.15 ? "call" : "fold";
                        }
                        if (act == "check" && toCall > 0) act = "fold";
                        switch (act)
                        {
                            case "fold":
                                folded[i] = true;
                                lines.Add($"{names[i]}: folds");
                                break;
                            case "check":
                                lines.Add($"{names[i]}: checks");
                                break;
                            case "call":
                            {
                                long before = stack[i];
                                Put(i, toCall);
                                lines.Add($"{names[i]}: calls {before - stack[i]}{AllInText(i)}");
                                break;
                            }
                            case "bet":
                            {
                                long before = stack[i];
                                Put(i, raiseTo);
                                lines.Add($"{names[i]}: bets {before - stack[i]}{AllInText(i)}");
                                current = commit[i];
                                acted.Clear();
                                raiser = i;
                                break;
                            }
                            default: // a raise, or all in
                            {
                                long target = act == "shove" ? commit[i] + stack[i] : Math.Max(raiseTo, current + big);
                                long before = stack[i];
                                Put(i, target - commit[i]);
                                long added = before - stack[i];
                                if (commit[i] <= current) lines.Add($"{names[i]}: calls {added}{AllInText(i)}");
                                else
                                {
                                    lines.Add(current == 0 ? $"{names[i]}: bets {added}{AllInText(i)}" : $"{names[i]}: raises {commit[i] - current} to {commit[i]}{AllInText(i)}");
                                    current = commit[i];
                                    acted.Clear();
                                    raiser = i;
                                }
                                break;
                            }
                        }
                        acted.Add(i);
                        any = true;
                    }
                    if (!any) break;
                }
                // chips nobody could match go back
                int top = Enumerable.Range(0, 3).OrderByDescending(x => commit[x]).First();
                long second = Enumerable.Range(0, 3).Where(x => x != top).Max(x => commit[x]);
                if (commit[top] > second)
                {
                    long back = commit[top] - second;
                    stack[top] += back;
                    total[top] -= back;
                    commit[top] = second;
                    if (stack[top] > 0) allIn[top] = false;
                    lines.Add($"Uncalled bet ({back}) returned to {names[top]}");
                }
                Array.Clear(commit);
            }
            Round(preOrder, 0);
            int shownCards = 0;
            foreach (var (street, cards) in new[] { ("FLOP", 3), ("TURN", 4), ("RIVER", 5) })
            {
                if (Left() < 2) break;
                shownCards = cards;
                lines.Add(street switch
                {
                    "FLOP" => $"*** FLOP *** [{PokerText.CardsText(board.Take(3))}]",
                    "TURN" => $"*** TURN *** [{PokerText.CardsText(board.Take(3))}] [{PokerText.CardText(board[3])}]",
                    _ => $"*** RIVER *** [{PokerText.CardsText(board.Take(4))}] [{PokerText.CardText(board[4])}]"
                });
                if (alive.Count(i => !folded[i] && !allIn[i]) >= 2) Round(postOrder, cards);
            }
            // the pots
            var collected = new long[3];
            var inHand = alive.Where(i => !folded[i]).ToList();
            if (inHand.Count == 1) collected[inHand[0]] = total.Sum();
            else
            {
                lines.Add("*** SHOW DOWN ***");
                foreach (var i in inHand) lines.Add($"{names[i]}: shows [{PokerText.CardsText(hole[i])}] (a hand)");
                var score = inHand.ToDictionary(i => i, i => HandRank.Evaluate(hole[i].Concat(board).ToArray()));
                long below = 0;
                foreach (var levelTop in inHand.Select(i => total[i]).Distinct().OrderBy(v => v))
                {
                    long amount = Enumerable.Range(0, 3).Sum(x => Math.Min(total[x], levelTop) - Math.Min(total[x], below));
                    var eligible = inHand.Where(i => total[i] >= levelTop).ToList();
                    int best = eligible.Max(i => score[i]);
                    var winners = eligible.Where(i => score[i] == best).ToList();
                    for (int w = 0; w < winners.Count; w++) collected[winners[w]] += amount / winners.Count + (w == 0 ? amount % winners.Count : 0);
                    below = levelTop;
                }
            }
            for (int i = 0; i < 3; i++) stack[i] += collected[i];
            bool sidePots = inHand.Count > 1 && inHand.Select(i => total[i]).Distinct().Count() > 1;
            foreach (var i in Enumerable.Range(0, 3).Where(i => collected[i] > 0)) lines.Add($"{names[i]} collected {collected[i]} from {(sidePots ? "main pot" : "pot")}");
            // who went out
            var gone = alive.Where(i => stack[i] == 0).OrderBy(i => startStacks[i]).ToList();
            int taker = Enumerable.Range(0, 3).Where(i => collected[i] > 0 && !gone.Contains(i)).OrderByDescending(i => collected[i]).DefaultIfEmpty(-1).First();
            int placeNow = alive.Count;
            foreach (var g in gone)
            {
                finished.Add((g, placeNow));
                lines.Add($"{names[g]} finished the tournament in {Spins.Place(placeNow)} place");
                if (sim.FirstOut.Length == 0) { sim.FirstOut = names[g]; sim.FirstOutBy = taker >= 0 ? names[taker] : ""; }
                if (g == heroSeat) sim.HeroOutBy = taker >= 0 ? names[taker] : "";
                else if (taker == heroSeat && heroIn) sim.HeroKnocked.Add(names[g]);
                placeNow--;
            }
            if (stack.Count(x => x > 0) == 1)
            {
                int winner = Array.FindIndex(stack, x => x > 0);
                lines.Add($"{names[winner]} wins the tournament and receives ${sim.Multiplier * (sim.Multiplier >= 10 ? 0.8 : 1) * 1:0.00} - congratulations!");
                finished.Add((winner, 1));
            }
            lines.Add("*** SUMMARY ***");
            lines.Add($"Total pot {total.Sum()} | Rake 0");
            if (shownCards > 0) lines.Add($"Board [{PokerText.CardsText(board.Take(shownCards))}]");
            if (heroIn)
            {
                text.Append($"PokerStars Hand #{handId}: Tournament #{id}, $0.92+$0.08 USD Hold'em No Limit - Level {Roman1410(level)} ({small}/{big}) - {Stamp147(t)}\r\n");
                text.Append($"Table '{id} 1' 3-max Seat #{button + 1} is the button\r\n");
                foreach (var i in alive) text.Append($"Seat {i + 1}: {names[i]} ({startStacks[i]} in chips)\r\n");
                foreach (var line in lines) text.Append(line).Append("\r\n");
                text.Append("\r\n\r\n\r\n");
                sim.HeroHoles.Add(PokerText.ComboText(hole[heroSeat][0], hole[heroSeat][1]));
                sim.HeroPots.Add(collected[heroSeat] > 0);
                sim.HandsWritten++;
                if (headsUp)
                {
                    sim.HeadsUpHands++;
                    if (sim.HeadsUpShare < 0) sim.HeadsUpShare = (double)startStacks[heroSeat] / alive.Sum(i => startStacks[i]);
                }
            }
            handId++;
            t = t.AddSeconds(25 + rng.Next(40));
        }
        sim.End = t;
        sim.Hands = text.ToString();
        foreach (var (seat, place) in finished.OrderBy(f => f.Place)) sim.Order.Add(names[seat]);
        sim.HeroPlace = sim.Order.IndexOf(Hero) + 1;
        return sim;
    }

    private static void Simulated1410(StringBuilder log, List<SpinSim1410> sims)
    {
        var rng = new Random(1410);
        var people = People147.Select(p => p.Name).Where(n => n is not ("AlphaFox" or "Brazuca77")).ToArray();
        var start = DateTime.Today.AddDays(-12).AddHours(18);
        for (int g = 0; g < 160; g++)
        {
            var a = people[rng.Next(people.Length)];
            var b = people.Where(x => x != a).ElementAt(rng.Next(people.Length - 1));
            var sim = Simulate1410((9410000100 + g).ToString(CultureInfo.InvariantCulture), start, rng, [a, b], 941_000_000_000 + g * 1000L);
            sims.Add(sim);
            start = sim.End.AddMinutes(g % 12 == 11 ? 600 + rng.Next(240) : 1 + rng.Next(4));
        }
        int hands = sims.Sum(s => s.HandsWritten);
        Check(log, sims.All(s => s.Order.Count == 3 && s.HeroPlace is >= 1 and <= 3) && hands > 1500, $"160 games played out to the end, {hands:#,0} hands you were in");
        int bad = 0;
        var why = new List<string>();
        foreach (var sim in sims)
        {
            var parsed = PokerStarsHandReader.Read(sim.Hands).Where(h => h.IsTournament && h.Complete).ToList();
            var s = HandStats.Summarize(parsed);
            var problems = new List<string>();
            if (parsed.Count != sim.HandsWritten) problems.Add($"hands {parsed.Count}/{sim.HandsWritten}");
            if (!s.HeroHoles.SequenceEqual(sim.HeroHoles)) problems.Add("cards");
            if (!Enumerable.Range(0, sim.HeroPots.Count).All(i => s.TookPotAt(i) == sim.HeroPots[i])) problems.Add("pots");
            if (Math.Abs(s.HeadsUpShare - (sim.HeadsUpShare < 0 ? -1 : Math.Round(sim.HeadsUpShare, 4))) > 1e-9) problems.Add($"heads-up {s.HeadsUpShare}/{sim.HeadsUpShare}");
            if (s.Seated.Count(c => c == '2') != sim.HeadsUpHands) problems.Add("heads-up hands");
            if (s.HeroKnocked.Count != sim.HeroKnocked.Count || !s.HeroKnocked.SequenceEqual(sim.HeroKnocked)) problems.Add($"knocked {string.Join("/", s.HeroKnocked)} vs {string.Join("/", sim.HeroKnocked)}");
            // the first out and the one who took you out are in the hands only while you were still in
            if (sim.HeroPlace < 3 || sim.FirstOut == Hero)
            {
                if (s.FirstOut != sim.FirstOut || s.FirstOutBy != sim.FirstOutBy) problems.Add($"first out {s.FirstOut}/{s.FirstOutBy} vs {sim.FirstOut}/{sim.FirstOutBy}");
            }
            if (sim.HeroPlace > 1 && (s.HeroOutBy != sim.HeroOutBy || s.HeroOutAt != sim.HandsWritten - 1)) problems.Add($"out by {s.HeroOutBy}@{s.HeroOutAt} vs {sim.HeroOutBy}");
            if (sim.HeroPlace == 1 && s.HeroOutAt != -1) problems.Add("out though won");
            if (s.HeroFinish != sim.HeroPlace) problems.Add($"place {s.HeroFinish}/{sim.HeroPlace}");
            if (problems.Count > 0) { bad++; if (why.Count < 5) why.Add($"#{sim.Id}: {string.Join(", ", problems)}"); }
        }
        Check(log, bad == 0, $"the summary of every game matches what happened: cards, pots, heads-up chips and hands, knockouts, the first out, who took you out, your place ({bad} wrong){(why.Count > 0 ? ": " + string.Join(" | ", why) : "")}");
        Check(log, sims.Count(s => s.HeadsUpShare >= 0) > 60 && sims.Count(s => s.HeroKnocked.Count > 0) > 40 && sims.Count(s => s.FirstOut == Hero) > 10,
            $"the games cover heads-ups ({sims.Count(s => s.HeadsUpShare >= 0)}), your knockouts ({sims.Count(s => s.HeroKnocked.Count > 0)}) and going out first ({sims.Count(s => s.FirstOut == Hero)})");
    }

    // ===== into the app =====

    private static async Task Import1410Async(string dir, StringBuilder log, List<SpinSim1410> sims)
    {
        var import = Svc<SpinImportService>();
        var folder = Path.Combine(dir, "made-up-files");
        Directory.CreateDirectory(folder);
        var countries = People147.ToDictionary(p => p.Name, p => p.Country, StringComparer.Ordinal);
        foreach (var sim in sims)
        {
            decimal pool = (decimal)sim.Multiplier;
            var places = sim.Order.Select((n, i) => (Name: n, Country: n == Hero ? "Bulgaria" : countries.GetValueOrDefault(n, "Spain"),
                Prize: (decimal?)(i == 0 ? (sim.Multiplier >= 10 ? pool * 0.8m : pool) : i == 1 && sim.Multiplier >= 10 ? pool * 0.2m : 0))).ToArray();
            File.WriteAllText(Path.Combine(folder, $"TS {sim.Id}.txt"), Ts147(sim.Id, 1, pool, sim.Start, sim.End, places, sim.HeroPlace));
            File.WriteAllText(Path.Combine(folder, $"HH {sim.Id}.txt"), sim.Hands);
        }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var r = await import.ImportAsync(await import.ReadAsync([folder]));
        Check(log, r.GamesAdded == sims.Count && r.HandsAdded == sims.Sum(s => s.HandsWritten), $"the games and their hands brought in ({r.GamesAdded}, {r.HandsAdded:#,0}) in {watch.Elapsed.TotalSeconds:0.0} s");
        var data = await Svc<GambleService>().LoadAsync();
        var a = SpinAnalysis.Build(data, new SpinFilter());
        Check(log, a.Rows.Count == sims.Count && a.Rows.All(x => x.Hands?.Summary is { Version: 5, HasHoles: true }), "every game has its hands, worked out by this version");

        // the bucket list's grid against the truth
        var combos = SpinBucket.Combos(a.Rows);
        var every = combos.SelectMany(h => h.Combos).ToList();
        var dealt = sims.SelectMany(s => s.HeroHoles).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var won = sims.SelectMany(s => s.HeroHoles.Zip(s.HeroPots)).Where(x => x.Second).GroupBy(x => x.First).ToDictionary(g => g.Key, g => g.Count());
        Check(log, every.Count == 1326 && every.Sum(c => c.Dealt) == sims.Sum(s => s.HandsWritten) && every.All(c => c.Dealt == dealt.GetValueOrDefault(c.Combo) && c.Won == won.GetValueOrDefault(c.Combo)),
            $"every exact hand dealt and won as often as in the games ({every.Count(c => c.IsDealt)} dealt, {every.Count(c => c.IsWon)} won of 1,326)");
        Check(log, combos.All(h => h.Dealt == h.Combos.Sum(c => c.Dealt)) && combos.Where(h => h.WonCombos > 0).All(h => h.Combos.Any(c => c.FirstWon != null && c.Game != null)),
            "the hands add up, and a won one keeps the game of its first win");
        var classes = SpinBucket.Hands(a.Rows).ToDictionary(h => h.Hand);
        Check(log, combos.All(h => classes[h.Hand].Dealt == h.Dealt && classes[h.Hand].Won == h.Won), "the 169 and the 1,326 agree (dealt and won)");
        var items = SpinBucket.Build(a.Rows, [], []);
        var all1326 = items.First(i => i.Key == "set:combos");
        var aces = items.First(i => i.Key == "combo:aces");
        var complete = items.First(i => i.Key == "combo:complete");
        Check(log, all1326.Goal == 1326 && all1326.Progress == every.Count(c => c.IsWon) && aces.Goal == 6 && aces.Progress == combos.First(h => h.Hand == "AA").WonCombos
                   && complete.Done == combos.Any(h => h.Complete),
            $"the bucket list: all 1,326 ({all1326.WhenText}), all six pocket aces ({aces.WhenText}), every suit of one hand ({(complete.Done ? complete.Detail : "not yet")})");

        // heads-up and the knockouts against the truth
        var e = SpinEndings.Of(a.Rows);
        var simById = sims.ToDictionary(s => s.Id);
        int hus = sims.Count(s => s.HeroPlace <= 2);
        Check(log, e.Games.Count == sims.Count && e.HeadsUps == hus && e.HeadsUpWins == sims.Count(s => s.HeroPlace == 1) && e.FirstOuts == sims.Count(s => s.HeroPlace == 3),
            $"heads-up reached {e.HeadsUps} times, won {e.HeadsUpWins}, out first {e.FirstOuts}");
        Check(log, e.Shares.Count == sims.Count(s => s.HeroPlace <= 2 && s.HeadsUpShare >= 0)
                   && e.Shares.All(x => Math.Abs(x.Share - Math.Round(simById[x.Row.Game.TournamentId].HeadsUpShare, 4)) < 1e-9),
            $"your chips at each heads-up ({e.Shares.Count}, average {e.AverageShare:P0}); beyond them {SpinTables.Points(e.HeadsUpEdge)}");
        Check(log, e.Knockouts == sims.Sum(s => s.HeroKnocked.Count) && e.FirstYours.Count == sims.Count(s => s.FirstOutBy == Hero && s.FirstOut != Hero) && e.FirstYou.Count == sims.Count(s => s.FirstOut == Hero),
            $"knockouts {e.Knockouts}; the first one yours {e.FirstYours.Count}, someone else's {e.FirstTheirs.Count}, you out first {e.FirstYou.Count}");
        Check(log, e.Exits.Count == sims.Count(s => s.HeroPlace > 1) && e.Exits.All(x => x.By == simById[x.Row.Game.TournamentId].HeroOutBy && x.Cards.Length > 0),
            $"how you went out, {e.Exits.Count} times, with your cards and who took you out");
        Check(log, e.KnockedOutBy.Sum(x => x.Times) == e.Exits.Count(x => x.By.Length > 0) && e.YouKnockedOut.Sum(x => x.Times) == e.Knockouts && e.Records.Count >= 5,
            $"who knocked you out and who you knocked out add up; {e.Records.Count} records");

        // the cards against the truth
        var c = SpinCards.Of(a.Rows);
        var holes = sims.SelectMany(s => s.HeroHoles).Select(PokerText.ComboCards).ToList();
        int pairs = holes.Count(h => PokerText.RankOf(h[0]) == PokerText.RankOf(h[1]));
        int suitedCount = holes.Count(h => PokerText.SuitOf(h[0]) == PokerText.SuitOf(h[1]));
        var groups = c.Groups.ToDictionary(g => g.Name);
        Check(log, c.Hands == holes.Count && groups["Pocket pairs"].Dealt == pairs && groups["Suited"].Dealt == suitedCount,
            $"Cards: {c.Hands:#,0} hands, {pairs} pocket pairs, {suitedCount} suited");
        Check(log, groups["Pocket pairs"].Combos == 78 && groups["Pocket aces"].Combos == 6 && groups["Premiums"].Combos == 34 && groups["Ace-king"].Combos == 16 && groups["At least one ace"].Combos == 198
                   && groups["Two Broadway cards"].Combos == 160 && groups["Suited"].Combos == 312 && groups["Suited connectors"].Combos == 44
                   && groups["The best tenth"].Combos is > 110 and < 160 && groups["The weakest quarter"].Combos is > 300 and < 360,
            $"the groups hold the right share of the 1,326 (best tenth {groups["The best tenth"].Combos}, weakest quarter {groups["The weakest quarter"].Combos})");
        Check(log, c.AverageEquity is > 0.45 and < 0.55 && Math.Abs(SpinCards.ExpectedEquity - 0.5) < 0.01 && SpinCards.EquitySpread is > 0.05 and < 0.15,
            $"your hands' average chance against a random hand {c.AverageEquity:P1} (an average hand {SpinCards.ExpectedEquity:P1}, spread {SpinCards.EquitySpread:0.000})");
        var f = c.Flops;
        Check(log, f.PairFlops > 20 && f.UnpairedFlops > 200 && f.PairSets <= f.PairFlops && f.UnpairedTwoPairs <= f.UnpairedPairs && f.SuitedDraws <= f.SuitedFlops,
            $"the flops you saw: {f.PairFlops} with a pair ({f.PairSets} sets), {f.UnpairedFlops} with two ranks, {f.SuitedFlops} suited");
        var pairWait = c.Waits[0];
        int longest = 0, run = 0;
        foreach (var h in holes) { if (PokerText.RankOf(h[0]) == PokerText.RankOf(h[1])) run = 0; else longest = Math.Max(longest, ++run); }
        Check(log, pairWait.Longest == longest && pairWait.Times == pairs && Math.Abs(pairWait.OneIn - 17) < 0.01, $"the longest wait for a pair: {pairWait.Longest} hands (normal about {pairWait.NormalLongest:0})");
        // the Studio's new groupings
        var huChips = SpinMetrics.Dimensions.First(x => x.Key == "huchips").Groups(a);
        var firstKo = SpinMetrics.Dimensions.First(x => x.Key == "firstko").Groups(a);
        Check(log, huChips.Sum(g => g.Games) == e.Shares.Count && firstKo.Sum(g => g.Games) == e.FirstYours.Count + e.FirstTheirs.Count + e.FirstYou.Count,
            $"the Studio groups games by your chips at heads-up ({huChips.Sum(g => g.Games)}) and by the first knockout ({firstKo.Sum(g => g.Games)})");
    }

    // ===== the views =====

    private static async Task Views1410Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log, List<SpinSim1410> sims)
    {
        var page = await GamblePage148(vm);
        var spins = page.SpinAndGo;
        await page.ReloadAsync();
        spins.Bankroll = 0;
        Check(log, spins.Pages.Any(p => p.Key == "headsup") && spins.Pages.Any(p => p.Key == "cards") && spins.ViewGroups.First(g => g.Title == "Cards").Views.Any(v => v.Value == "cards"),
            "Heads-up and Cards are among the views");
        spins.View = "headsup";
        await Until(() => spins.HeadsUpPage.Tiles.Count > 0, 40);
        var hu = spins.HeadsUpPage;
        Check(log, !hu.IsEmpty && hu.Tiles.Count == 8 && hu.ByShare.Rows.Count >= 3 && hu.FirstKnockout.Rows.Count == 3 && hu.ExitWhen.Rows.Count == 6 && hu.ExitHow.Rows.Count == 6
                   && hu.OutBy.Rows.Count > 0 && hu.Knocked.Rows.Count > 0 && hu.Lengths.Rows.Count > 0 && hu.Records.Rows.Count >= 5 && hu.LastExits.Rows.Count > 0 && !hu.HasWait,
            $"Heads-up: 8 tiles, by your chips ({hu.ByShare.Rows.Count} rows), the first knockout, exits, who knocked out whom, lengths, {hu.Records.Rows.Count} records, the last exits");
        await Task.Delay(400); // the view switcher's highlight fades in
        Capture(window, Path.Combine(dir, "headsup.png"));
        ScrollBy(window, 900);
        Capture(window, Path.Combine(dir, "headsup-2.png"));
        ScrollBy(window, 900);
        Capture(window, Path.Combine(dir, "headsup-3.png"));
        ScrollBy(window, -1800);
        // a row opens head to head
        var outRow = hu.OutBy.Rows[0];
        hu.OpenCommand.Execute(outRow.Tag);
        await Task.Delay(400);
        Check(log, spins.View == "rivals" && spins.RivalsPage.Selected?.Name == (string)outRow.Tag!, $"a player who knocked you out opens head to head ({spins.RivalsPage.Selected?.Name})");
        spins.View = "cards";
        await Until(() => spins.CardsPage.Tiles.Count > 0, 40);
        var cp = spins.CardsPage;
        Check(log, !cp.IsEmpty && cp.Tiles.Count == 8 && cp.Dealt.Rows.Count == 12 && cp.Flops.Rows.Count == 5 && cp.Waits.Rows.Count == 5 && cp.Best.Rows.Count > 0 && cp.Worst.Rows.Count > 0
                   && cp.LuckNote.Length > 0 && !cp.HasWait,
            $"Cards: 8 tiles, what you were dealt (12 groups), the flops (5), the waits (5), best and worst hands — \"{cp.LuckNote}\"");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "cards.png"));
        ScrollBy(window, 900);
        Capture(window, Path.Combine(dir, "cards-2.png"));
        ScrollBy(window, -900);
        // a starting hand among the best lists its suits (1.5.0: the grid on the bucket list is a PDF now)
        var bestHand = (string)cp.Best.Rows[0].Tag!;
        cp.OpenCommand.Execute(bestHand);
        var handList = await Dialog1411<ViewModels.Dialogs.PickDialogViewModel>();
        Check(log, handList != null && handList.Title.StartsWith(bestHand + " — ", StringComparison.Ordinal) && handList.Options.Count == Services.Poker.PlayerStyle.Combos(bestHand),
            $"a best hand lists its suits ({handList?.Title}, {handList?.Options.Count} suits)");
        if (handList?.Options.FirstOrDefault(o => o.Value is Services.Poker.SpinCombo { Game: not null }) is { } firstWon)
        {
            handList.PickCommand.Execute(firstWon);
            await Task.Delay(500);
            Check(log, spins.View == "games" && spins.GamesPage.Selected?.Title.Length > 0, "an exact hand opens the game of its first win");
        }
        else handList?.CancelCommand.Execute(null);
        spins.View = "bucket";
        await Task.Delay(400);
        // the report's data: every starting hand with its suits from every session
        var (reportHands, reportInfo) = SpinBucketPage.ReportData(spins.Owner.Data!);
        var reportEvery = reportHands.SelectMany(h => h.Combos).ToList();
        Check(log, reportHands.Count == 169 && reportEvery.Count == 1326 && reportEvery.Count(c => c.IsDealt) > 0 && reportInfo.Waiting == 0 && reportInfo.Hands > 0,
            $"the report's data: 169 hands, 1,326 suits, {reportEvery.Count(c => c.IsWon)} won, {reportInfo.Hands} hands from {reportInfo.WithHands} tournaments");
        Capture(window, Path.Combine(dir, "bucket.png"));
        // the Board's new tiles
        spins.View = "board";
        await Task.Delay(300);
        var board = spins.BoardPage;
        foreach (var key in new[] { "huedge", "knockouts", "cardluck", "combos", "hushare", "dealt" })
            if (board.Available.FirstOrDefault(x => x.Key == key) is { } choice) board.AddCommand.Execute(choice);
        await Task.Delay(400);
        var added = board.Tiles.Where(t => t.Key is "huedge" or "knockouts" or "cardluck" or "combos" or "hushare" or "dealt").ToList();
        Check(log, added.Count == 6 && added.All(t => t.Content != null) && added.Where(t => t.Content is FigureContent).All(t => ((FigureContent)t.Content!).Stat.Value != "—")
                   && added.Where(t => t.Content is TableContent).All(t => ((TableContent)t.Content!).Table.Rows.Count > 0),
            $"the Board's new tiles are filled ({string.Join(", ", added.Select(t => t.Content is FigureContent fc ? fc.Stat.Value : t.Content is TableContent tc ? tc.Table.Rows.Count + " rows" : "?"))})");
        ScrollBy(window, 1600);
        Capture(window, Path.Combine(dir, "board-new-tiles.png"));
        ScrollBy(window, -1600);
        spins.View = "overview";
        await Task.Delay(200);
    }

    /// <summary>Scrolls the page up or down by <paramref name="by"/> pixels (for screenshots further down).</summary>
    private static void ScrollBy(MainWindow window, double by)
    {
        if (FindVisuals<System.Windows.Controls.ScrollViewer>(window).FirstOrDefault(s => s.Name == "Scroll" && s.IsVisible) is not { } scroll) return;
        scroll.ScrollToVerticalOffset(Math.Clamp(scroll.VerticalOffset + by, 0, scroll.ScrollableHeight));
        scroll.UpdateLayout();
    }

    // ===== an older summary =====

    private static async Task Upgrade1410Async(StringBuilder log)
    {
        var store = Svc<DataStore>();
        var import = Svc<SpinImportService>();
        var set = await store.RunAsync(db => db.PokerHandSets.IgnoreQueryFilters().OrderBy(h => h.Id).First());
        var full = System.Text.Json.JsonSerializer.Deserialize<HandSetSummary>(set.SummaryJson)!;
        // as 1.4.9 wrote it: version 4, none of the new parts
        var older = System.Text.Json.JsonSerializer.Deserialize<HandSetSummary>(set.SummaryJson)!;
        older.Version = 4;
        older.HeroHoles = [];
        older.HeroMarks = "";
        older.Seated = "";
        older.Flops = new FlopCounts();
        older.HeadsUpShare = -1;
        older.FirstOut = older.FirstOutBy = older.HeroOutBy = older.HeroOutHand = "";
        older.HeroKnockouts = 0;
        older.HeroKnocked = [];
        older.HeroOutAt = -1;
        var json = System.Text.Json.JsonSerializer.Serialize(older);
        await store.RunAsync(db => db.PokerHandSets.IgnoreQueryFilters().Where(h => h.Id == set.Id).ExecuteUpdate(s => s.SetProperty(h => h.SummaryJson, json).SetProperty(h => h.UpdatedAt, DateTime.Now)));
        var data = await Svc<GambleService>().LoadAsync();
        var a = SpinAnalysis.Build(data, new SpinFilter());
        var row = a.Rows.First(r => r.Hands?.Id == set.Id);
        Check(log, row.Hands!.Summary is { Version: 4, HasHoles: false }, "an older summary has none of the exact cards");
        int redone = await import.UpgradeHandSetsAsync([set.Id]);
        var after = await store.RunAsync(db => db.PokerHandSets.IgnoreQueryFilters().First(h => h.Id == set.Id));
        var back = System.Text.Json.JsonSerializer.Deserialize<HandSetSummary>(after.SummaryJson)!;
        Check(log, redone == 1 && back.Version == HandSetSummary.CurrentVersion && back.HeroHoles.SequenceEqual(full.HeroHoles) && back.HeroMarks == full.HeroMarks && back.HeroKnocked.SequenceEqual(full.HeroKnocked),
            $"worked out again from its stored hands: version {back.Version}, the same {back.HeroHoles.Count} cards as before");
    }
}
#endif
