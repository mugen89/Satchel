using System.Globalization;
using System.Text.RegularExpressions;

namespace Satchel.Services.Poker;

/// <summary>A line of a tournament summary's results: where a player finished (or that they're still playing).</summary>
public sealed class SummaryPlace
{
    /// <summary>The number in front of the line: the place for players who are out; only the order for those still playing.</summary>
    public int Line { get; set; }
    public string Name { get; set; } = "";
    /// <summary>As the site writes it ("Bulgaria", "New Zealand"); "" when not given.</summary>
    public string Country { get; set; } = "";
    public decimal Prize { get; set; }
    /// <summary>The summary was saved while this player was still in the game: their place isn't known from it.</summary>
    public bool StillPlaying { get; set; }
    /// <summary>The place, when it's known (0 for a player still playing).</summary>
    public int Place => StillPlaying ? 0 : Line;
}

/// <summary>
/// One tournament as a site's summary file tells it: buy-in (prize part, bounty, fee), players, the prize pool, start and
/// end, every player's place, country and prize, and where you finished.
/// </summary>
public sealed class TournamentSummary
{
    public string Site { get; set; } = "PokerStars";
    public string TournamentId { get; set; } = "";
    /// <summary>"No Limit Hold'em".</summary>
    public string Game { get; set; } = "";
    /// <summary>The part of the buy-in that goes to the prize pool ($0.92 of a $1 Spin &amp; Go).</summary>
    public decimal Contribution { get; set; }
    public decimal Bounty { get; set; }
    /// <summary>The site's fee ($0.08 of a $1 Spin &amp; Go).</summary>
    public decimal Fee { get; set; }
    public decimal BuyIn => Contribution + Bounty + Fee;
    /// <summary>"USD", "EUR"… ("" = play money or a freeroll).</summary>
    public string Currency { get; set; } = "";
    public bool Freeroll { get; set; }
    public int Players { get; set; }
    public decimal PrizePool { get; set; }
    /// <summary>On your own clock.</summary>
    public DateTime? Started { get; set; }
    public DateTime? Finished { get; set; }
    public List<SummaryPlace> Places { get; } = [];
    /// <summary>Your place ("You finished in 2nd place"); 0 = not in the file.</summary>
    public int HeroPlace { get; set; }
    /// <summary>"You finished in 2nd place and received $1.20."</summary>
    public decimal? HeroReceived { get; set; }
    /// <summary>The hand you went out in (or won the last hand of).</summary>
    public string EliminatedAtHand { get; set; } = "";
    public string SourceFile { get; set; } = "";

    public SummaryPlace? HeroLine => HeroPlace > 0 ? Places.FirstOrDefault(p => p.Line == HeroPlace && !p.StillPlaying) ?? Places.FirstOrDefault(p => p.Line == HeroPlace) : null;
    public string HeroName => HeroLine?.Name ?? "";
    public decimal HeroPrize => HeroLine is { Prize: > 0 } l ? l.Prize : HeroReceived ?? 0;

    /// <summary>Every place is known (the summary was saved after the end).</summary>
    public bool IsComplete => Finished != null && Places.Count > 0 && Places.All(p => !p.StillPlaying);

    /// <summary>The prize pool as a multiple of the buy-in (2 = the winner gets twice the buy-in).</summary>
    public double Multiplier => BuyIn > 0 && PrizePool > 0 ? Math.Round((double)(PrizePool / BuyIn), 2) : 0;

    /// <summary>
    /// A Spin &amp; Go: a few players and a prize pool drawn at random — so it isn't simply the players' prize parts added up
    /// (a regular three-player sit &amp; go pays 3 × $0.92 = $2.76; a $1 Spin &amp; Go pays $2, $3, $5… $1,000).
    /// </summary>
    public bool IsSpin => Players is >= 2 and <= 8 && PrizePool > 0 && Contribution > 0 && Math.Abs(PrizePool - Players * Contribution) > 0.009m;

    /// <summary>The format the game is stored with.</summary>
    public string Format => IsSpin ? (Players == 3 ? Models.Spins.Standard : Models.Spins.Max) : Players is > 0 and <= 10 ? "Sit & Go" : "Tournament";
}

/// <summary>
/// Reads PokerStars tournament summaries (the "TS…" files the client saves or e-mails). A file can hold one summary or
/// several one after another.
/// </summary>
public static partial class PokerStarsSummaryReader
{
    [GeneratedRegex(@"^PokerStars Tournament #(?<id>\d+),\s*(?<game>.*)$")]
    private static partial Regex HeaderRegex();

    [GeneratedRegex(@"^\s*(?<n>\d+):\s+(?<name>.+?)\s\((?<country>[^()]*)\),\s?(?<rest>.*)$")]
    private static partial Regex PlaceRegex();

    [GeneratedRegex(@"^\s*(?<n>\d+):\s+(?<name>.+?),\s?(?<rest>.*)$")]
    private static partial Regex PlaceNoCountryRegex();

    [GeneratedRegex(@"^You finished in (?<place>\d+)(?:st|nd|rd|th) place(?<rest>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex HeroRegex();

    [GeneratedRegex(@"eliminated at hand #(?<hand>\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex HandRegex();

    [GeneratedRegex(@"^(?<n>\d+)\s+players?\b", RegexOptions.IgnoreCase)]
    private static partial Regex PlayersRegex();

    /// <summary>Does this text look like a PokerStars tournament summary?</summary>
    public static bool Looks(string text) => text.Contains("PokerStars Tournament #", StringComparison.Ordinal) && text.Contains("Buy-In", StringComparison.OrdinalIgnoreCase);

    public static List<TournamentSummary> Read(string text, string sourceFile = "", TimeZoneInfo? local = null)
    {
        var list = new List<TournamentSummary>();
        TournamentSummary? t = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim('﻿');
            if (HeaderRegex().Match(line.Trim()) is { Success: true } h)
            {
                if (t != null) list.Add(t);
                t = new TournamentSummary { TournamentId = h.Groups["id"].Value, Game = h.Groups["game"].Value.Trim(), SourceFile = sourceFile };
                continue;
            }
            if (t == null) continue;
            var trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            if (trimmed.StartsWith("Buy-In:", StringComparison.OrdinalIgnoreCase))
            {
                var value = trimmed["Buy-In:".Length..].Trim();
                if (value.StartsWith("Freeroll", StringComparison.OrdinalIgnoreCase)) { t.Freeroll = true; continue; }
                var parts = PokerText.Amounts(value);
                t.Currency = PokerText.CurrencyIn(value);
                // prize part / fee, or prize part / bounty / fee
                if (parts.Count == 2) { t.Contribution = parts[0]; t.Fee = parts[1]; }
                else if (parts.Count >= 3) { t.Contribution = parts[0]; t.Bounty = parts[1]; t.Fee = parts[2]; }
                else if (parts.Count == 1) t.Contribution = parts[0];
                continue;
            }
            if (trimmed.StartsWith("Freeroll", StringComparison.OrdinalIgnoreCase)) { t.Freeroll = true; continue; }
            if (PlayersRegex().Match(trimmed) is { Success: true } pm)
            {
                t.Players = int.Parse(pm.Groups["n"].Value, CultureInfo.InvariantCulture);
                continue;
            }
            if (trimmed.StartsWith("Total Prize Pool:", StringComparison.OrdinalIgnoreCase))
            {
                if (PokerText.Money(trimmed["Total Prize Pool:".Length..]) is { } pool)
                {
                    t.PrizePool = pool.Amount;
                    if (t.Currency.Length == 0) t.Currency = pool.Currency;
                }
                continue;
            }
            if (trimmed.StartsWith("Tournament started", StringComparison.OrdinalIgnoreCase)) { t.Started = PokerText.SiteTime(trimmed, local); continue; }
            if (trimmed.StartsWith("Tournament finished", StringComparison.OrdinalIgnoreCase)) { t.Finished = PokerText.SiteTime(trimmed, local); continue; }
            if (HeroRegex().Match(trimmed) is { Success: true } hero)
            {
                t.HeroPlace = int.Parse(hero.Groups["place"].Value, CultureInfo.InvariantCulture);
                var rest = hero.Groups["rest"].Value;
                if (HandRegex().Match(rest) is { Success: true } hand) t.EliminatedAtHand = hand.Groups["hand"].Value;
                var received = rest.IndexOf("received", StringComparison.OrdinalIgnoreCase);
                if (received >= 0 && PokerText.Money(rest[(received + 8)..]) is { } got) t.HeroReceived = got.Amount;
                continue;
            }
            // "  1: TestHero (Bulgaria), $3.00 (100%)" — the results start with spaces and a number.
            if (raw.Length > 0 && char.IsWhiteSpace(raw[0]) && ReadPlace(trimmed) is { } place)
            {
                t.Places.Add(place);
                continue;
            }
        }
        if (t != null) list.Add(t);
        // A summary needs at least its number and a buy-in or a pool to be worth keeping.
        return list.Where(x => x.TournamentId.Length > 0 && (x.BuyIn > 0 || x.PrizePool > 0 || x.Freeroll)).ToList();
    }

    private static SummaryPlace? ReadPlace(string line)
    {
        string name, country = "", rest;
        int n;
        var m = PlaceRegex().Match(line);
        if (m.Success)
        {
            name = m.Groups["name"].Value;
            country = m.Groups["country"].Value.Trim();
            rest = m.Groups["rest"].Value;
            n = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
        }
        else
        {
            var m2 = PlaceNoCountryRegex().Match(line);
            if (!m2.Success) return null;
            name = m2.Groups["name"].Value;
            rest = m2.Groups["rest"].Value;
            n = int.Parse(m2.Groups["n"].Value, CultureInfo.InvariantCulture);
        }
        var place = new SummaryPlace { Line = n, Name = name.Trim(), Country = country };
        rest = rest.Trim();
        if (rest.StartsWith("still playing", StringComparison.OrdinalIgnoreCase)) place.StillPlaying = true;
        else if (rest.Length > 0 && PokerText.Money(rest) is { } prize) place.Prize = prize.Amount;
        return place.Name.Length > 0 ? place : null;
    }
}
