using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

public enum GambleKind
{
    Poker = 0,
    Sports = 1,
    Slots = 2
}

/// <summary>Where a bet or a session stands.</summary>
public enum GambleStatus
{
    /// <summary>A bet waiting for its result.</summary>
    Pending = 0,
    Won = 1,
    Lost = 2,
    /// <summary>The stake comes back (a push, a cancelled match).</summary>
    Void = 3,
    /// <summary>Asian lines: half the stake won, half back.</summary>
    HalfWon = 4,
    /// <summary>Asian lines: half the stake lost, half back.</summary>
    HalfLost = 5,
    CashedOut = 6,
    /// <summary>A poker or slots session going on right now.</summary>
    Running = 7,
    /// <summary>A session that's over: money out is what you left with.</summary>
    Finished = 8
}

/// <summary>
/// One thing in the Gamble tab: a poker session, a sports bet or a slots session. Money in is <see cref="Stake"/> (a buy-in,
/// a stake, what you put into a slot), money out is <see cref="Return"/> (a cash-out, a payout, what you left with).
/// The details that only one kind has live in <see cref="DetailsJson"/>. Amounts and names are encrypted, so sums are made in memory.
/// </summary>
public partial class GambleEntry : Entity
{
    [ObservableProperty] private GambleKind _kind;
    [ObservableProperty] private GambleStatus _status;
    /// <summary>When the bet was placed or the session started.</summary>
    [ObservableProperty] private DateTime _date = DateTime.Now;
    /// <summary>When the bet was settled or the session ended.</summary>
    [ObservableProperty] private DateTime? _settledAt;
    /// <summary>How long a session lasted.</summary>
    [ObservableProperty] private int _minutes;
    /// <summary>The bookmaker, poker room, casino or site.</summary>
    [ObservableProperty][property: Encrypted] private string _venue = "";
    /// <summary>The event (bets), the game (poker) or the slot.</summary>
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _stakeText = "0";
    /// <summary>Empty while a bet is open or a session is running.</summary>
    [ObservableProperty][property: Encrypted] private string _returnText = "";
    [ObservableProperty][property: Encrypted] private string _note = "";
    [ObservableProperty][property: Encrypted] private string _tags = "";
    [ObservableProperty][property: Encrypted] private string _detailsJson = "";
    /// <summary>The Spin &amp; Go bankroll a session's games are played from (1.4.9); 0 = none (bets, slots, other poker).</summary>
    [ObservableProperty] private int _bankrollId;

    private GambleDetails? _details;

    [NotMapped] public decimal Stake { get => Amounts.Read(StakeText); set => StakeText = Amounts.Write(value); }
    [NotMapped] public decimal? Return { get => Amounts.ReadOptional(ReturnText); set => ReturnText = Amounts.Write(value); }
    [NotMapped] public bool IsOpen => Status is GambleStatus.Pending or GambleStatus.Running;
    [NotMapped] public bool IsSettled => !IsOpen;

    /// <summary>What it cost: the stake, except for a free bet (the bookmaker's money).</summary>
    [NotMapped] public decimal Cost => Details.FreeBet ? 0 : Stake;

    /// <summary>Won or lost once it's settled (0 while open).</summary>
    [NotMapped] public decimal Profit => IsOpen ? 0 : (Return ?? 0) - Cost;

    /// <summary>The kind-specific details (a copy is read from <see cref="DetailsJson"/> once and kept).</summary>
    [NotMapped] public GambleDetails Details => _details ??= GambleDetails.Parse(DetailsJson);

    public void SetDetails(GambleDetails details)
    {
        DetailsJson = details.Serialize();
        _details = details;
    }

    partial void OnDetailsJsonChanged(string value) => _details = null;

    /// <summary>The length of a running session so far, or of a finished one.</summary>
    [NotMapped] public TimeSpan Duration => Status == GambleStatus.Running ? DateTime.Now - Date : TimeSpan.FromMinutes(Minutes);

    public static string KindName(GambleKind kind) => kind switch
    {
        GambleKind.Poker => "Poker",
        GambleKind.Sports => "Sports",
        _ => "Slots"
    };

    public static string KindGlyph(GambleKind kind) => kind switch
    {
        GambleKind.Poker => Glyphs.Diamond,
        GambleKind.Sports => Glyphs.Target,
        _ => Glyphs.Seven
    };

    public static string KindColor(GambleKind kind) => kind switch
    {
        GambleKind.Poker => "red",
        GambleKind.Sports => "teal",
        _ => "amber"
    };

    public static string StatusName(GambleStatus status) => status switch
    {
        GambleStatus.Pending => "Open",
        GambleStatus.Won => "Won",
        GambleStatus.Lost => "Lost",
        GambleStatus.Void => "Void",
        GambleStatus.HalfWon => "Half won",
        GambleStatus.HalfLost => "Half lost",
        GambleStatus.CashedOut => "Cashed out",
        GambleStatus.Running => "Playing now",
        _ => "Finished"
    };

    /// <summary>
    /// What a sports bet pays back when it's settled this way (cash-outs are typed in). A free bet's stake never comes back,
    /// so it pays only the winnings.
    /// </summary>
    public static decimal? Payout(GambleStatus status, decimal stake, decimal? odds, bool freeBet)
    {
        decimal o = odds ?? 1m;
        decimal back = freeBet ? 0 : 1;
        return status switch
        {
            GambleStatus.Won => Math.Round(stake * (o - 1) + stake * back, 2),
            GambleStatus.Lost => 0,
            GambleStatus.Void => Math.Round(stake * back, 2),
            GambleStatus.HalfWon => Math.Round(stake / 2 * (o - 1) + stake * back, 2),
            GambleStatus.HalfLost => Math.Round(stake / 2 * back, 2),
            _ => null
        };
    }
}

/// <summary>
/// One game inside a poker session — above all a Spin &amp; Go: many short games per session, often on several tables at once.
/// A session with games adds them up (buy-ins in, prizes out). Today they're typed in one by one as they end; later they can
/// be read from hand-history files (<see cref="TournamentId"/> keeps a game that's read twice from counting twice).
/// </summary>
public partial class PokerGame : Entity
{
    /// <summary>The session (a poker <see cref="GambleEntry"/>) it was played in.</summary>
    [ObservableProperty] private int _sessionId;
    /// <summary>"Spin &amp; Go", "Spin &amp; Go Max", "Sit &amp; Go" or "Tournament".</summary>
    [ObservableProperty] private string _format = Spins.Standard;
    [ObservableProperty][property: Encrypted] private string _buyInText = "0";
    [ObservableProperty][property: Encrypted] private string _prizeText = "0";
    /// <summary>The prize pool a Spin &amp; Go drew, as a multiple of the buy-in (2 = the winner gets twice the buy-in). 0 = none.</summary>
    [ObservableProperty] private double _multiplier;
    /// <summary>Where you finished: 1 = won. 0 = not known.</summary>
    [ObservableProperty] private int _position;
    /// <summary>Players at the start (3 in a Spin &amp; Go; 3–8 in a Spin &amp; Go Max).</summary>
    [ObservableProperty] private int _players = 3;
    /// <summary>When it ended (or started, for games read from files).</summary>
    [ObservableProperty] private DateTime _playedAt = DateTime.Now;
    [ObservableProperty] private double _minutes;
    [ObservableProperty] private int _hands;
    /// <summary>The site's tournament number (hand histories): the same game read twice is only kept once.</summary>
    [ObservableProperty][property: Encrypted] private string _tournamentId = "";
    /// <summary>"" = typed in; "import" = read from a file.</summary>
    [ObservableProperty] private string _source = "";
    [ObservableProperty][property: Encrypted] private string _note = "";
    /// <summary>The site the game was played on (games read from files; typed-in games use their session's site).</summary>
    [ObservableProperty][property: Encrypted] private string _site = "";
    /// <summary>The currency of the buy-in and prize ("USD" at PokerStars); "" = the app's own currency.</summary>
    [ObservableProperty] private string _currency = "";
    /// <summary>What the site's files tell about the game (<see cref="PokerGameDetails"/>): the buy-in's parts, every player.</summary>
    [ObservableProperty][property: Encrypted] private string _detailsJson = "";

    private PokerGameDetails? _details;

    [NotMapped] public decimal BuyIn { get => Amounts.Read(BuyInText); set => BuyInText = Amounts.Write(value); }
    [NotMapped] public decimal Prize { get => Amounts.Read(PrizeText); set => PrizeText = Amounts.Write(value); }
    [NotMapped] public decimal Profit => Prize - BuyIn;
    [NotMapped] public bool IsWin => Position == 1;
    [NotMapped] public string PlaceText => Spins.Place(Position);
    [NotMapped] public string MultiplierText => Spins.Multiplier(Multiplier);
    [NotMapped] public bool IsImported => Source == Spins.ImportSource;
    /// <summary>The details from the site's files (read once and kept).</summary>
    [NotMapped] public PokerGameDetails Details => _details ??= PokerGameDetails.Parse(DetailsJson);

    public void SetDetails(PokerGameDetails details)
    {
        DetailsJson = details.Serialize();
        _details = details;
    }

    partial void OnDetailsJsonChanged(string value) => _details = null;

    public PokerGame Copy() => new()
    {
        Id = Id, SessionId = SessionId, Format = Format, BuyInText = BuyInText, PrizeText = PrizeText, Multiplier = Multiplier, Position = Position,
        Players = Players, PlayedAt = PlayedAt, Minutes = Minutes, Hands = Hands, TournamentId = TournamentId, Source = Source, Note = Note,
        Site = Site, Currency = Currency, DetailsJson = DetailsJson, IsPrivate = IsPrivate, CreatedAt = CreatedAt, UpdatedAt = UpdatedAt
    };
}

/// <summary>A player in a game read from a site's files.</summary>
public sealed class PokerGamePlayer
{
    public string Name { get; set; } = "";
    public string Country { get; set; } = "";
    /// <summary>Where they finished; 0 = not known (still playing when the summary was saved).</summary>
    public int Place { get; set; }
    public decimal Prize { get; set; }
    public bool IsHero { get; set; }
}

/// <summary>
/// A game as the site's files tell it (stored as JSON next to the game, encrypted): the buy-in's prize part and fee, the
/// prize pool, when it ended, every player with their country and place, and whether the result is complete.
/// </summary>
public sealed class PokerGameDetails
{
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    public string Game { get; set; } = "";
    public decimal Contribution { get; set; }
    public decimal Fee { get; set; }
    public decimal Bounty { get; set; }
    public decimal PrizePool { get; set; }
    /// <summary>Your screen name in this game.</summary>
    public string Hero { get; set; } = "";
    public DateTime? Finished { get; set; }
    /// <summary>Every place is known (the summary was saved after the game ended).</summary>
    public bool Complete { get; set; }
    public string EliminatedAtHand { get; set; } = "";
    public List<PokerGamePlayer> Players { get; set; } = [];
    /// <summary>The file the game was read from.</summary>
    public string File { get; set; } = "";
    public DateTime? ImportedAt { get; set; }
    /// <summary>When the last hand of yours in this game was played (from the hand histories).</summary>
    public DateTime? LastHandAt { get; set; }

    public IEnumerable<PokerGamePlayer> Opponents => Players.Where(p => !p.IsHero);

    public static PokerGameDetails Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new PokerGameDetails();
        try { return JsonSerializer.Deserialize<PokerGameDetails>(json, Json) ?? new PokerGameDetails(); }
        catch (JsonException) { return new PokerGameDetails(); }
    }

    public string Serialize() => JsonSerializer.Serialize(this, Json);
}

/// <summary>
/// One tournament's hands from a site's hand-history files: the hands themselves (compressed, encrypted) and what was
/// worked out from them (<see cref="Services.Poker.HandSetSummary"/>). Linked to its game by the site and tournament number
/// — the hands can come before or after the tournament's summary.
/// </summary>
public partial class PokerHandSet : Entity
{
    [ObservableProperty][property: Encrypted] private string _site = "";
    [ObservableProperty][property: Encrypted] private string _tournamentId = "";
    [ObservableProperty][property: Encrypted] private string _hero = "";
    [ObservableProperty] private int _hands;
    [ObservableProperty] private DateTime _firstAt;
    [ObservableProperty] private DateTime _lastAt;
    /// <summary>The hand numbers, comma-separated (a hand read twice is kept once).</summary>
    [ObservableProperty][property: Encrypted] private string _handIds = "";
    /// <summary>The worked-out counts as JSON.</summary>
    [ObservableProperty][property: Encrypted] private string _summaryJson = "";
    /// <summary>The hands' text, Brotli-compressed.</summary>
    [property: Encrypted] public byte[] RawData { get; set; } = [];
}

/// <summary>
/// A Spin &amp; Go bankroll (1.4.9): the money kept for the games at a site — an account, or a challenge you set yourself. It
/// starts with an amount; then games (read from its own folders, or logged by hand), deposits, withdrawals and bonuses
/// move it. Every session of games belongs to one bankroll. A private bankroll hides its sessions and games.
/// </summary>
public partial class SpinBankroll : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>The site ("PokerStars"); the games read from files say it too.</summary>
    [ObservableProperty][property: Encrypted] private string _site = "";
    /// <summary>The currency of the amounts ("USD" at PokerStars); "" = the one Spin &amp; Go shows.</summary>
    [ObservableProperty] private string _currency = "";
    /// <summary>What was there before the first game.</summary>
    [ObservableProperty][property: Encrypted] private string _startText = "0";
    [ObservableProperty] private DateTime _startedAt = DateTime.Today;
    [ObservableProperty] private string _color = "orange";
    [ObservableProperty][property: Encrypted] private string _note = "";
    [ObservableProperty] private double _sortOrder;
    /// <summary>Closed: kept with its numbers, out of the totals and the strip.</summary>
    [ObservableProperty] private bool _isClosed;
    [ObservableProperty] private DateTime? _closedAt;
    /// <summary>Where the site saves this account's tournament summaries / hand histories ("" = not set). Subfolders count.</summary>
    [ObservableProperty][property: Encrypted] private string _summaryFolder = "";
    [ObservableProperty][property: Encrypted] private string _handFolder = "";
    /// <summary>Pull in new files each time Spin &amp; Go opens.</summary>
    [ObservableProperty] private bool _pullOnOpen;
    [ObservableProperty] private DateTime? _lastPull;
    /// <summary>Your screen names on this account, comma-separated: files with them come here.</summary>
    [ObservableProperty][property: Encrypted] private string _heroNames = "";
    /// <summary>The balance you're aiming for ("" = none).</summary>
    [ObservableProperty][property: Encrypted] private string _goalText = "";
    /// <summary>Buy-ins to keep for a level (the bankroll rule; 0 = 100). Below half of it, step down.</summary>
    [ObservableProperty] private int _buyInsRule;

    [NotMapped] public decimal Start { get => Amounts.Read(StartText); set => StartText = Amounts.Write(value); }
    [NotMapped] public decimal? Goal { get => Amounts.ReadOptional(GoalText); set => GoalText = Amounts.Write(value); }
    [NotMapped] public int Rule => BuyInsRule > 0 ? BuyInsRule : 100;
    [NotMapped] public string DisplayName => Name.Trim().Length > 0 ? Name.Trim() : Site.Trim().Length > 0 ? Site.Trim() : "Bankroll";

    [NotMapped] public IReadOnlyList<string> Heroes => HeroNames.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public bool HasHero(string name) => name.Length > 0 && Heroes.Contains(name, StringComparer.Ordinal);

    public void AddHeroes(IEnumerable<string> names)
    {
        var list = Heroes.ToList();
        foreach (var n in names.Select(n => n.Trim()).Where(n => n.Length > 0))
            if (!list.Contains(n, StringComparer.Ordinal)) list.Add(n);
        HeroNames = string.Join(", ", list);
    }

    /// <summary>Its folders for Pull (that exist).</summary>
    public List<string> Folders() => new[] { SummaryFolder, HandFolder }
        .Where(f => f.Trim().Length > 0 && System.IO.Directory.Exists(f.Trim())).Select(f => f.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    [NotMapped] public bool HasFolders => SummaryFolder.Trim().Length > 0 || HandFolder.Trim().Length > 0;
}

public enum BankrollMoveKind
{
    /// <summary>Money put in (from a bank, a card, a wallet).</summary>
    Deposit = 0,
    /// <summary>Money taken out (a cash-out).</summary>
    Withdrawal = 1,
    /// <summary>Money the site gave (rewards, a chest, rakeback, a bonus).</summary>
    Bonus = 2,
    /// <summary>A correction so the balance matches the site's (either way).</summary>
    Adjustment = 3
}

/// <summary>Money into or out of a bankroll that isn't a game: a deposit, a withdrawal, a bonus, a correction.</summary>
public partial class SpinBankrollMove : Entity
{
    [ObservableProperty] private int _bankrollId;
    [ObservableProperty] private BankrollMoveKind _kind;
    [ObservableProperty] private DateTime _date = DateTime.Now;
    /// <summary>What went in or out of the bankroll (always above 0, except an adjustment, which has a sign).</summary>
    [ObservableProperty][property: Encrypted] private string _amountText = "0";
    /// <summary>What moving it cost on top (a withdrawal fee, a card fee); "" = none.</summary>
    [ObservableProperty][property: Encrypted] private string _feeText = "";
    /// <summary>How: "Skrill", "Bank transfer", "Card"…</summary>
    [ObservableProperty][property: Encrypted] private string _method = "";
    [ObservableProperty][property: Encrypted] private string _note = "";
    /// <summary>A withdrawal asked for but not arrived yet.</summary>
    [ObservableProperty] private bool _isPending;
    /// <summary>The Money account it came from or went to (null = not in Money).</summary>
    [ObservableProperty] private int? _moneyAccountId;

    [NotMapped] public decimal Amount { get => Amounts.Read(AmountText); set => AmountText = Amounts.Write(value); }
    [NotMapped] public decimal Fee { get => Amounts.ReadOptional(FeeText) ?? 0; set => FeeText = value == 0 ? "" : Amounts.Write(value); }

    /// <summary>What it does to the balance: + for money in, − for money out.</summary>
    [NotMapped] public decimal Change => Kind switch
    {
        BankrollMoveKind.Withdrawal => -Math.Abs(Amount),
        BankrollMoveKind.Adjustment => Amount,
        _ => Math.Abs(Amount)
    };

    public static string KindName(BankrollMoveKind kind) => kind switch
    {
        BankrollMoveKind.Deposit => "Deposit",
        BankrollMoveKind.Withdrawal => "Withdrawal",
        BankrollMoveKind.Bonus => "Bonus",
        _ => "Correction"
    };

    public static string KindGlyph(BankrollMoveKind kind) => kind switch
    {
        BankrollMoveKind.Deposit => Glyphs.Download,
        BankrollMoveKind.Withdrawal => Glyphs.Upload,
        BankrollMoveKind.Bonus => Glyphs.Sparkle,
        _ => Glyphs.Edit
    };
}

/// <summary>Spin &amp; Go basics (PokerStars and the like): three players, a random prize pool drawn before the start, winner takes most.</summary>
public static class Spins
{
    public const string Standard = "Spin & Go";
    /// <summary>3 to 8 players, drawn at random like the prize.</summary>
    public const string Max = "Spin & Go Max";
    /// <summary><see cref="PokerGame.Source"/> of games read from a site's files.</summary>
    public const string ImportSource = "import";

    /// <summary>
    /// A buy-in as people say it, for labels and grouping: "$0.92/$0.08" is a $1 game. Within 2% of a round amount, the
    /// round amount; otherwise the exact one. (The game keeps the exact amount for the money.)
    /// </summary>
    public static decimal RoundBuyIn(decimal total)
    {
        if (total <= 0) return 0;
        foreach (var step in new[] { 1m, 0.5m, 0.25m, 0.1m, 0.05m, 0.01m })
        {
            var round = Math.Round(total / step, MidpointRounding.AwayFromZero) * step;
            if (round > 0 && Math.Abs(round - total) <= total * 0.02m) return round;
        }
        return Math.Round(total, 2);
    }

    public static bool IsSpin(string? format) => format is Standard or Max || (format?.StartsWith("Spin", StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>Usual prize pools (2× is by far the most common — around three games in four).</summary>
    public static readonly double[] Multipliers = [2, 3, 5, 10, 25, 100, 1000];

    /// <summary>Usual buy-ins.</summary>
    public static readonly decimal[] BuyIns = [0.25m, 1, 2, 5, 10, 25, 50, 100];

    /// <summary>From here up, the prize may be shared with 2nd (and 3rd) — PokerStars pays 80% / 20% at 10× (the site's own table decides).</summary>
    public const double SplitFrom = 10;

    public static string Multiplier(double m) => m <= 0 ? "" : m.ToString(m % 1 == 0 ? "0" : "0.##", CultureInfo.CurrentCulture) + "×";

    public static string Place(int position) => position switch
    {
        <= 0 => "—",
        _ => position + (position % 100 is 11 or 12 or 13 ? "th" : (position % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" })
    };

    /// <summary>What a game pays when the prize isn't typed in: the winner takes the whole pool (buy-in × multiplier).</summary>
    public static decimal AutoPrize(decimal buyIn, double multiplier, int position) =>
        position == 1 && multiplier > 0 ? Math.Round(buyIn * (decimal)multiplier, 2) : 0;

    /// <summary>What a place pays with the site's pay table: a shared pool's share, or the whole pool for the winner.</summary>
    public static decimal Prize(decimal buyIn, double multiplier, int position, Services.SpinPayTable? table)
    {
        if (multiplier <= 0 || position <= 0) return 0;
        if (table?.SplitFor(multiplier) is not { } split) return AutoPrize(buyIn, multiplier, position);
        return Math.Round(buyIn * (decimal)multiplier * (decimal)split.ShareOf(position), 2);
    }
}

/// <summary>A selection on an accumulator or a bet builder.</summary>
public sealed class BetLeg
{
    public string Event { get; set; } = "";
    public string Market { get; set; } = "";
    public string Selection { get; set; } = "";
    public decimal? Odds { get; set; }
    /// <summary>Pending until it's known; Won / Lost / Void.</summary>
    public GambleStatus Result { get; set; }
}

/// <summary>More money put in during a running session (a rebuy, a top-up).</summary>
public sealed class TopUp
{
    public DateTime At { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>The details only one kind has. Stored as JSON (encrypted) next to the entry.</summary>
public sealed class GambleDetails
{
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    // ----- sports -----
    public string Sport { get; set; } = "";
    public string Competition { get; set; } = "";
    public string Market { get; set; } = "";
    public string Selection { get; set; } = "";
    /// <summary>Decimal odds taken (an accumulator's combined odds).</summary>
    public decimal? Odds { get; set; }
    /// <summary>Your own price for it (from your model or research): sets the expected value.</summary>
    public decimal? FairOdds { get; set; }
    /// <summary>The odds just before the start: beating them is the best sign of good bets.</summary>
    public decimal? ClosingOdds { get; set; }
    /// <summary>"Single", "Accumulator", "Bet builder" or "System".</summary>
    public string BetType { get; set; } = "";
    public List<BetLeg> Legs { get; set; } = [];
    public bool FreeBet { get; set; }
    public bool Live { get; set; }
    public string Tipster { get; set; } = "";

    // ----- poker -----
    /// <summary>"Cash game", "Tournament", "Sit & Go" or "Spin & Go".</summary>
    public string Format { get; set; } = "";
    public string Game { get; set; } = "";
    /// <summary>Blinds as written: "0.05/0.10".</summary>
    public string Stakes { get; set; } = "";
    public decimal? BigBlind { get; set; }
    public bool Online { get; set; }
    public int? Entrants { get; set; }
    public int? Position { get; set; }
    public int? Hands { get; set; }
    /// <summary>How many tables at once (multi-tabling), mostly for Spin &amp; Go sessions.</summary>
    public int? Tables { get; set; }
    /// <summary>A session the file import made (its games were read from a site's files).</summary>
    public bool Imported { get; set; }
    /// <summary>The currency its games are in, when it isn't the app's ("USD" at PokerStars); the amounts here are converted.</summary>
    public string GamesCurrency { get; set; } = "";
    /// <summary>One unit of <see cref="GamesCurrency"/> in the app's currency, as used for the amounts (null = no rate known yet, 1:1).</summary>
    public decimal? FxRate { get; set; }
    /// <summary>What went in and came out in the games' own currency.</summary>
    public decimal? GamesStake { get; set; }
    public decimal? GamesReturn { get; set; }

    // ----- slots -----
    public string Provider { get; set; } = "";
    /// <summary>Total of all spins (turnover), for the real return-to-player.</summary>
    public decimal? Wagered { get; set; }
    public decimal? BetSize { get; set; }
    public decimal? BiggestWin { get; set; }
    public int? Spins { get; set; }
    public bool Bonus { get; set; }

    // ----- sessions -----
    public List<TopUp> TopUps { get; set; } = [];

    public static GambleDetails Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new GambleDetails();
        try { return JsonSerializer.Deserialize<GambleDetails>(json, Json) ?? new GambleDetails(); }
        catch (JsonException) { return new GambleDetails(); }
    }

    public string Serialize() => JsonSerializer.Serialize(this, Json);

    public GambleDetails Clone() => Parse(Serialize());

    public bool IsMultiple => Legs.Count > 1 || BetType is "Accumulator" or "Bet builder" or "System";

    /// <summary>The chance you gave it (from your own odds), or null.</summary>
    public double? FairChance => FairOdds is > 1 and { } f ? 1 / (double)f : null;

    public static string Odds2(decimal? odds) => odds is { } o ? o.ToString(o >= 10 ? "0.0#" : "0.00", CultureInfo.CurrentCulture) : "";
}
