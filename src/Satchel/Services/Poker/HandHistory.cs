using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Satchel.Services.Poker;

public enum Street { Preflop = 0, Flop = 1, Turn = 2, River = 3 }

public enum ActKind { Ante, SmallBlind, BigBlind, Fold, Check, Call, Bet, Raise }

/// <summary>
/// One action. <see cref="Amount"/> is the chips put in by this action; <see cref="To"/> is what the player has in front
/// of them on this street afterwards (for a raise "raises 20 to 40": Amount = the chips added, To = 40).
/// </summary>
public sealed record HandAct(Street Street, string Player, ActKind Kind, long Amount, long To, bool AllIn);

public sealed class HandSeat
{
    public int Seat { get; set; }
    public string Name { get; set; } = "";
    public long Stack { get; set; }
    public bool SittingOut { get; set; }
}

/// <summary>One hand as the site wrote it, read into its parts.</summary>
public sealed class ParsedHand
{
    public string Site { get; set; } = "PokerStars";
    public string HandId { get; set; } = "";
    public string TournamentId { get; set; } = "";
    public decimal Contribution { get; set; }
    public decimal Fee { get; set; }
    public string Currency { get; set; } = "";
    public string Game { get; set; } = "";
    public int Level { get; set; }
    public long SmallBlind { get; set; }
    public long BigBlind { get; set; }
    public long Ante { get; set; }
    public DateTime PlayedAt { get; set; }
    public int MaxSeats { get; set; }
    public int ButtonSeat { get; set; }
    public List<HandSeat> Seats { get; } = [];
    /// <summary>"Dealt to …": you.</summary>
    public string Hero { get; set; } = "";
    public int[] HeroCards { get; set; } = [];
    public List<HandAct> Acts { get; } = [];
    public List<int> Board { get; } = [];
    /// <summary>Hole cards shown (at showdown, or when a player chose to show).</summary>
    public Dictionary<string, int[]> Shown { get; } = new(StringComparer.Ordinal);
    /// <summary>Chips each player collected from the pot(s).</summary>
    public Dictionary<string, long> Collected { get; } = new(StringComparer.Ordinal);
    /// <summary>Chips that went back to a player (a bet nobody called).</summary>
    public Dictionary<string, long> Returned { get; } = new(StringComparer.Ordinal);
    public bool HasShowdown { get; set; }
    /// <summary>The hand was written to its end (its summary is there): a hand still being played is left for later.</summary>
    public bool Complete { get; set; }
    /// <summary>Players knocked out in this hand and where they finished.</summary>
    public List<(string Name, int Place)> Finishes { get; } = [];
    public string Winner { get; set; } = "";
    public decimal? WinnerPrize { get; set; }
    public long TotalPot { get; set; }
    public string Raw { get; set; } = "";

    public decimal BuyIn => Contribution + Fee;
    public bool IsTournament => TournamentId.Length > 0;
    public HandSeat? SeatOf(string name) => Seats.FirstOrDefault(s => s.Name == name);
}

/// <summary>
/// Reads PokerStars hand histories (the "HH…" files): every hand of a file, tournament or cash game, in the English the
/// client writes. Lines it doesn't know (chat, connections) are skipped.
/// </summary>
public static partial class PokerStarsHandReader
{
    [GeneratedRegex(@"^PokerStars (?:Zoom )?(?:Hand|Game) #(?<id>\d+):\s*(?<rest>.*)$")]
    private static partial Regex HeaderRegex();

    [GeneratedRegex(@"^Tournament #(?<t>\d+),\s*(?<buyin>.*?)\s+(?<game>Hold'em|Omaha|Razz|7 Card Stud|Stud|5 Card Draw|Triple Draw|Badugi|Courchevel|HORSE|8-Game|Mixed).*?- Level (?<lvl>[IVXLCDM]+) \((?<sb>\d+)/(?<bb>\d+)\)")]
    private static partial Regex TournamentRegex();

    [GeneratedRegex(@"^Table '(?<t>[^']*)'\s+(?<max>\d+)-max\s+(?:\(Play Money\)\s+)?Seat #(?<btn>\d+) is the button")]
    private static partial Regex TableRegex();

    [GeneratedRegex(@"^Seat (?<s>\d+): (?<name>.+?) \((?:\$|€|£)?(?<chips>[\d,]+(?:\.\d+)?) in chips(?:[^)]*)\)(?<rest>.*)$")]
    private static partial Regex SeatRegex();

    [GeneratedRegex(@"^\*\*\* (?<street>HOLE CARDS|FIRST FLOP|FLOP|FIRST TURN|TURN|FIRST RIVER|RIVER|SHOW DOWN|FIRST SHOW DOWN|SUMMARY) \*\*\*(?<cards>.*)$")]
    private static partial Regex StreetRegex();

    [GeneratedRegex(@"^Uncalled bet \((?<n>[\d,.]+)\) returned to (?<name>.+)$")]
    private static partial Regex ReturnedRegex();

    [GeneratedRegex(@"^(?<name>.+?) collected (?<n>[\d,.]+) from (?:the )?(?:side |main )?pot")]
    private static partial Regex CollectedRegex();

    [GeneratedRegex(@"^(?<name>.+?) finished the tournament in (?<place>\d+)(?:st|nd|rd|th) place")]
    private static partial Regex FinishedRegex();

    [GeneratedRegex(@"^(?<name>.+?) wins the tournament and receives (?<prize>.+?)(?: - congratulations!)?$")]
    private static partial Regex WinsRegex();

    [GeneratedRegex(@"^Total pot (?<n>[\d,.]+)")]
    private static partial Regex TotalPotRegex();

    [GeneratedRegex(@"\[(?<c>[^\]]+)\]")]
    private static partial Regex BracketCardsRegex();

    public static bool Looks(string text) => text.Contains("PokerStars Hand #", StringComparison.Ordinal) || text.Contains("PokerStars Game #", StringComparison.Ordinal)
                                            || text.Contains("PokerStars Zoom Hand #", StringComparison.Ordinal);

    public static List<ParsedHand> Read(string text, TimeZoneInfo? local = null)
    {
        var hands = new List<ParsedHand>();
        var block = new List<string>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim('﻿');
            if (line.StartsWith("PokerStars ", StringComparison.Ordinal) && HeaderRegex().IsMatch(line))
            {
                if (block.Count > 0 && ReadHand(block, local) is { } h) hands.Add(h);
                block.Clear();
            }
            block.Add(line);
        }
        if (block.Count > 0 && ReadHand(block, local) is { } last) hands.Add(last);
        return hands;
    }

    private static long Chips(string text) =>
        decimal.TryParse(text.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? (long)Math.Round(v) : 0;

    private static ParsedHand? ReadHand(List<string> lines, TimeZoneInfo? local)
    {
        while (lines.Count > 0 && lines[^1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
        if (lines.Count == 0) return null;
        var head = HeaderRegex().Match(lines[0]);
        if (!head.Success) return null;
        var hand = new ParsedHand { HandId = head.Groups["id"].Value, Raw = string.Join("\n", lines) };
        var rest = head.Groups["rest"].Value;
        var tm = TournamentRegex().Match(rest);
        if (tm.Success)
        {
            hand.TournamentId = tm.Groups["t"].Value;
            var buyIn = tm.Groups["buyin"].Value;
            var parts = PokerText.Amounts(buyIn);
            hand.Currency = PokerText.CurrencyIn(buyIn);
            if (parts.Count >= 2) { hand.Contribution = parts[0]; hand.Fee = parts[^1]; if (parts.Count >= 3) hand.Contribution += parts[1]; }
            else if (parts.Count == 1) hand.Contribution = parts[0];
            hand.Level = PokerText.Roman(tm.Groups["lvl"].Value);
            hand.SmallBlind = Chips(tm.Groups["sb"].Value);
            hand.BigBlind = Chips(tm.Groups["bb"].Value);
            // The game: what comes between the buy-in and " - Level".
            var level = rest.IndexOf(" - Level", StringComparison.Ordinal);
            var game = level > 0 ? rest[..level] : rest;
            var cut = game.IndexOf(tm.Groups["game"].Value, StringComparison.Ordinal);
            hand.Game = cut >= 0 ? game[cut..].Trim() : "";
        }
        else
        {
            // A cash game: "Hold'em No Limit ($0.01/$0.02 USD) - 2026/…"
            var blinds = Regex.Match(rest, @"\((?:\$|€|£)?(?<sb>[\d.]+)/(?:\$|€|£)?(?<bb>[\d.]+)");
            if (blinds.Success)
            {
                hand.SmallBlind = Chips(blinds.Groups["sb"].Value);
                hand.BigBlind = Chips(blinds.Groups["bb"].Value);
            }
            hand.Currency = PokerText.CurrencyIn(rest);
            hand.Game = rest.Split(" (")[0].Trim();
        }
        hand.PlayedAt = PokerText.SiteTime(lines[0], local) ?? DateTime.MinValue;

        var street = Street.Preflop;
        bool inSummary = false, seatsDone = false;
        var committed = new Dictionary<string, long>(StringComparer.Ordinal);
        var names = new List<string>();

        string? Who(string line, out string after)
        {
            foreach (var n in names)
            {
                if (line.Length > n.Length + 1 && line.StartsWith(n, StringComparison.Ordinal) && line[n.Length] == ':' )
                {
                    after = line[(n.Length + 1)..].Trim();
                    return n;
                }
            }
            after = "";
            return null;
        }

        void Act(string player, ActKind kind, long amount, long to, bool allIn)
        {
            hand.Acts.Add(new HandAct(street, player, kind, amount, to, allIn));
        }

        foreach (var raw in lines.Skip(1))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (TableRegex().Match(line) is { Success: true } table)
            {
                hand.MaxSeats = int.Parse(table.Groups["max"].Value, CultureInfo.InvariantCulture);
                hand.ButtonSeat = int.Parse(table.Groups["btn"].Value, CultureInfo.InvariantCulture);
                continue;
            }
            if (StreetRegex().Match(line) is { Success: true } st)
            {
                var name = st.Groups["street"].Value;
                var cards = BracketCardsRegex().Matches(st.Groups["cards"].Value).Select(m => PokerText.Cards(m.Groups["c"].Value)).ToList();
                switch (name)
                {
                    case "HOLE CARDS": seatsDone = true; break;
                    case "FLOP" or "FIRST FLOP":
                        street = Street.Flop;
                        committed.Clear();
                        if (cards.Count > 0 && hand.Board.Count == 0) hand.Board.AddRange(cards[^1]);
                        break;
                    case "TURN" or "FIRST TURN":
                        street = Street.Turn;
                        committed.Clear();
                        if (cards.Count > 0 && hand.Board.Count == 3 && cards[^1].Length == 1) hand.Board.Add(cards[^1][0]);
                        break;
                    case "RIVER" or "FIRST RIVER":
                        street = Street.River;
                        committed.Clear();
                        if (cards.Count > 0 && hand.Board.Count == 4 && cards[^1].Length == 1) hand.Board.Add(cards[^1][0]);
                        break;
                    case "SHOW DOWN" or "FIRST SHOW DOWN": hand.HasShowdown = true; break;
                    case "SUMMARY": inSummary = true; break;
                }
                continue;
            }
            if (inSummary)
            {
                if (TotalPotRegex().Match(line) is { Success: true } tp) hand.TotalPot = Chips(tp.Groups["n"].Value);
                else if (line.StartsWith("Board [", StringComparison.Ordinal) && hand.Board.Count == 0) hand.Board.AddRange(PokerText.Cards(line[6..]));
                continue;
            }
            if (!seatsDone && SeatRegex().Match(line) is { Success: true } seat)
            {
                var s = new HandSeat
                {
                    Seat = int.Parse(seat.Groups["s"].Value, CultureInfo.InvariantCulture),
                    Name = seat.Groups["name"].Value,
                    Stack = Chips(seat.Groups["chips"].Value),
                    SittingOut = seat.Groups["rest"].Value.Contains("sitting out", StringComparison.OrdinalIgnoreCase)
                };
                hand.Seats.Add(s);
                names = hand.Seats.Select(x => x.Name).OrderByDescending(x => x.Length).ToList();
                continue;
            }
            if (line.StartsWith("Dealt to ", StringComparison.Ordinal))
            {
                var bracket = line.IndexOf(" [", StringComparison.Ordinal);
                if (bracket > 9)
                {
                    var who = line[9..bracket];
                    var cards = PokerText.Cards(line[(bracket + 1)..]);
                    if (cards.Length >= 2 && hand.Hero.Length == 0)
                    {
                        hand.Hero = who;
                        hand.HeroCards = cards;
                    }
                }
                continue;
            }
            if (ReturnedRegex().Match(line) is { Success: true } ret)
            {
                var who = ret.Groups["name"].Value.Trim();
                hand.Returned[who] = hand.Returned.GetValueOrDefault(who) + Chips(ret.Groups["n"].Value);
                continue;
            }
            if (FinishedRegex().Match(line) is { Success: true } fin && names.Contains(fin.Groups["name"].Value))
            {
                hand.Finishes.Add((fin.Groups["name"].Value, int.Parse(fin.Groups["place"].Value, CultureInfo.InvariantCulture)));
                continue;
            }
            if (WinsRegex().Match(line) is { Success: true } win && names.Contains(win.Groups["name"].Value))
            {
                hand.Winner = win.Groups["name"].Value;
                hand.WinnerPrize = PokerText.Money(win.Groups["prize"].Value)?.Amount;
                continue;
            }
            if (Who(line, out var after) is { } player)
            {
                ReadAction(hand, player, after, street, committed, Act);
                continue;
            }
            if (CollectedRegex().Match(line) is { Success: true } col)
            {
                var who = col.Groups["name"].Value.Trim();
                hand.Collected[who] = hand.Collected.GetValueOrDefault(who) + Chips(col.Groups["n"].Value);
            }
        }
        hand.Complete = inSummary;
        return hand.Seats.Count > 0 ? hand : null;
    }

    private static void ReadAction(ParsedHand hand, string player, string text, Street street, Dictionary<string, long> committed,
        Action<string, ActKind, long, long, bool> act)
    {
        bool allIn = text.EndsWith("and is all-in", StringComparison.Ordinal);
        long Num(string s) => Chips(s.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "0");
        if (text.StartsWith("posts the ante ", StringComparison.Ordinal))
        {
            var n = Num(text[15..]);
            hand.Ante = Math.Max(hand.Ante, n);
            act(player, ActKind.Ante, n, 0, allIn);
            return;
        }
        if (text.StartsWith("posts small & big blinds ", StringComparison.Ordinal))
        {
            var n = Num(text[25..]);
            committed[player] = committed.GetValueOrDefault(player) + n;
            act(player, ActKind.BigBlind, n, committed[player], allIn);
            return;
        }
        if (text.StartsWith("posts small blind ", StringComparison.Ordinal))
        {
            var n = Num(text[18..]);
            committed[player] = committed.GetValueOrDefault(player) + n;
            act(player, ActKind.SmallBlind, n, committed[player], allIn);
            return;
        }
        if (text.StartsWith("posts big blind ", StringComparison.Ordinal))
        {
            var n = Num(text[16..]);
            committed[player] = committed.GetValueOrDefault(player) + n;
            act(player, ActKind.BigBlind, n, committed[player], allIn);
            return;
        }
        if (text.StartsWith("folds", StringComparison.Ordinal))
        {
            // "folds [Jh]": a card shown while folding.
            if (BracketCardsRegex().Match(text) is { Success: true } shown && PokerText.Cards(shown.Groups["c"].Value) is { Length: > 0 } c && player != hand.Hero)
                hand.Shown[player] = c;
            act(player, ActKind.Fold, 0, committed.GetValueOrDefault(player), false);
            return;
        }
        if (text.StartsWith("checks", StringComparison.Ordinal)) { act(player, ActKind.Check, 0, committed.GetValueOrDefault(player), false); return; }
        if (text.StartsWith("calls ", StringComparison.Ordinal))
        {
            var n = Num(text[6..]);
            committed[player] = committed.GetValueOrDefault(player) + n;
            act(player, ActKind.Call, n, committed[player], allIn);
            return;
        }
        if (text.StartsWith("bets ", StringComparison.Ordinal))
        {
            var n = Num(text[5..]);
            committed[player] = committed.GetValueOrDefault(player) + n;
            act(player, ActKind.Bet, n, committed[player], allIn);
            return;
        }
        if (text.StartsWith("raises ", StringComparison.Ordinal))
        {
            // "raises 20 to 40": the raise is 20, the total on this street becomes 40.
            var to = text.IndexOf(" to ", StringComparison.Ordinal);
            long total = to > 0 ? Num(text[(to + 4)..]) : committed.GetValueOrDefault(player) + Num(text[7..]);
            long added = total - committed.GetValueOrDefault(player);
            committed[player] = total;
            act(player, ActKind.Raise, Math.Max(0, added), total, allIn);
            return;
        }
        if (text.StartsWith("shows ", StringComparison.Ordinal))
        {
            if (BracketCardsRegex().Match(text) is { Success: true } m && PokerText.Cards(m.Groups["c"].Value) is { Length: >= 2 } cards) hand.Shown[player] = cards;
            return;
        }
        // "mucks hand", "doesn't show hand", "sits out", "is sitting out" and the like: nothing to keep.
    }

    /// <summary>The whole text of hands, joined the way the site writes them (one empty line between hands).</summary>
    public static string Join(IEnumerable<string> raws)
    {
        var sb = new StringBuilder();
        foreach (var r in raws)
        {
            sb.Append(r.TrimEnd());
            sb.Append("\n\n\n");
        }
        return sb.ToString();
    }
}
