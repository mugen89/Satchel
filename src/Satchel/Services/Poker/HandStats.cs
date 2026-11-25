using System.Text.Json.Serialization;

namespace Satchel.Services.Poker;

/// <summary>
/// Counts that add up over hands, games and players: the raw material of VPIP, PFR, 3-bet and the rest. Each "…Opp" is how
/// often the player had the chance; the plain count is how often they took it.
/// </summary>
public sealed class PlayerCounts
{
    public int Hands { get; set; }
    /// <summary>Put chips in on purpose before the flop (a call or a raise; the blinds alone don't count).</summary>
    public int Vpip { get; set; }
    /// <summary>Raised before the flop.</summary>
    public int Pfr { get; set; }
    /// <summary>First in with a call (limped).</summary>
    public int Limp { get; set; }
    public int OpenOpp { get; set; }
    public int Open { get; set; }
    /// <summary>First in all-in.</summary>
    public int OpenShove { get; set; }
    public int ThreeBetOpp { get; set; }
    public int ThreeBet { get; set; }
    public int StealOpp { get; set; }
    public int Steal { get; set; }
    public int FoldToStealOpp { get; set; }
    public int FoldToSteal { get; set; }
    /// <summary>Facing an all-in before the flop, and how often it was called.</summary>
    public int FacedShove { get; set; }
    public int CalledShove { get; set; }
    public int AllInPre { get; set; }
    public int SawFlop { get; set; }
    public int CbetOpp { get; set; }
    public int Cbet { get; set; }
    public int FoldToCbetOpp { get; set; }
    public int FoldToCbet { get; set; }
    /// <summary>Bets and raises after the flop.</summary>
    public int Aggressive { get; set; }
    /// <summary>Calls after the flop.</summary>
    public int Passive { get; set; }
    /// <summary>Went to a showdown, and won chips there.</summary>
    public int Showdowns { get; set; }
    public int WonShowdown { get; set; }
    public int WonHand { get; set; }
    public long NetChips { get; set; }
    public double NetBb { get; set; }
    /// <summary>All-ins with cards still to come and every hand known: how many, the chips expected, the chips won (net).</summary>
    public int AllIns { get; set; }
    public int AllInsWon { get; set; }
    public double AllInEquity { get; set; }
    public double AllInEv { get; set; }
    public long AllInNet { get; set; }

    // ----- 1.4.8: more before the flop -----
    /// <summary>After raising, facing a re-raise: folded, or raised again (a 4-bet).</summary>
    public int FoldTo3BetOpp { get; set; }
    public int FoldTo3Bet { get; set; }
    public int FourBet { get; set; }
    /// <summary>After limping, facing a raise: folded, called or raised.</summary>
    public int LimpReactOpp { get; set; }
    public int LimpFold { get; set; }
    public int LimpCall { get; set; }
    public int LimpRaise { get; set; }
    /// <summary>Facing only limps: raised them (isolated).</summary>
    public int IsoOpp { get; set; }
    public int Iso { get; set; }
    /// <summary>The big blind facing a single raise with nobody else in: called or re-raised (else folded).</summary>
    public int BbDefendOpp { get; set; }
    public int BbCall { get; set; }
    public int Bb3Bet { get; set; }

    // ----- 1.4.8: street by street -----
    /// <summary>Acted on the street; all actions there; bets and raises there; facing a bet there, and folding to it.</summary>
    public int FlopSeen { get; set; }
    public int FlopActs { get; set; }
    public int FlopAgg { get; set; }
    public int FlopFacedBet { get; set; }
    public int FlopFoldToBet { get; set; }
    public int TurnSeen { get; set; }
    public int TurnActs { get; set; }
    public int TurnAgg { get; set; }
    public int TurnFacedBet { get; set; }
    public int TurnFoldToBet { get; set; }
    public int RiverSeen { get; set; }
    public int RiverActs { get; set; }
    public int RiverAgg { get; set; }
    public int RiverFacedBet { get; set; }
    public int RiverFoldToBet { get; set; }
    /// <summary>On the flop: checked, then faced a bet — and raised.</summary>
    public int CheckRaiseOpp { get; set; }
    public int CheckRaise { get; set; }
    /// <summary>On the flop: bet into the one who raised before the flop.</summary>
    public int DonkOpp { get; set; }
    public int Donk { get; set; }
    /// <summary>Won chips after seeing the flop; won chips without a showdown.</summary>
    public int WonSawFlop { get; set; }
    public int WonNoShowdown { get; set; }

    public void Add(PlayerCounts o)
    {
        Hands += o.Hands; Vpip += o.Vpip; Pfr += o.Pfr; Limp += o.Limp; OpenOpp += o.OpenOpp; Open += o.Open; OpenShove += o.OpenShove;
        ThreeBetOpp += o.ThreeBetOpp; ThreeBet += o.ThreeBet; StealOpp += o.StealOpp; Steal += o.Steal; FoldToStealOpp += o.FoldToStealOpp;
        FoldToSteal += o.FoldToSteal; FacedShove += o.FacedShove; CalledShove += o.CalledShove; AllInPre += o.AllInPre; SawFlop += o.SawFlop;
        CbetOpp += o.CbetOpp; Cbet += o.Cbet; FoldToCbetOpp += o.FoldToCbetOpp; FoldToCbet += o.FoldToCbet; Aggressive += o.Aggressive;
        Passive += o.Passive; Showdowns += o.Showdowns; WonShowdown += o.WonShowdown; WonHand += o.WonHand; NetChips += o.NetChips; NetBb += o.NetBb;
        AllIns += o.AllIns; AllInsWon += o.AllInsWon; AllInEquity += o.AllInEquity; AllInEv += o.AllInEv; AllInNet += o.AllInNet;
        FoldTo3BetOpp += o.FoldTo3BetOpp; FoldTo3Bet += o.FoldTo3Bet; FourBet += o.FourBet; LimpReactOpp += o.LimpReactOpp; LimpFold += o.LimpFold;
        LimpCall += o.LimpCall; LimpRaise += o.LimpRaise; IsoOpp += o.IsoOpp; Iso += o.Iso; BbDefendOpp += o.BbDefendOpp; BbCall += o.BbCall; Bb3Bet += o.Bb3Bet;
        FlopSeen += o.FlopSeen; FlopActs += o.FlopActs; FlopAgg += o.FlopAgg; FlopFacedBet += o.FlopFacedBet; FlopFoldToBet += o.FlopFoldToBet;
        TurnSeen += o.TurnSeen; TurnActs += o.TurnActs; TurnAgg += o.TurnAgg; TurnFacedBet += o.TurnFacedBet; TurnFoldToBet += o.TurnFoldToBet;
        RiverSeen += o.RiverSeen; RiverActs += o.RiverActs; RiverAgg += o.RiverAgg; RiverFacedBet += o.RiverFacedBet; RiverFoldToBet += o.RiverFoldToBet;
        CheckRaiseOpp += o.CheckRaiseOpp; CheckRaise += o.CheckRaise; DonkOpp += o.DonkOpp; Donk += o.Donk; WonSawFlop += o.WonSawFlop; WonNoShowdown += o.WonNoShowdown;
    }

    [JsonIgnore] public double? FoldTo3BetRate => Rate(FoldTo3Bet, FoldTo3BetOpp);
    [JsonIgnore] public double? FourBetRate => Rate(FourBet, FoldTo3BetOpp);
    [JsonIgnore] public double? LimpFoldRate => Rate(LimpFold, LimpReactOpp);
    [JsonIgnore] public double? LimpCallRate => Rate(LimpCall, LimpReactOpp);
    [JsonIgnore] public double? LimpRaiseRate => Rate(LimpRaise, LimpReactOpp);
    [JsonIgnore] public double? IsoRate => Rate(Iso, IsoOpp);
    [JsonIgnore] public double? BbCallRate => Rate(BbCall, BbDefendOpp);
    [JsonIgnore] public double? Bb3BetRate => Rate(Bb3Bet, BbDefendOpp);
    [JsonIgnore] public double? BbFoldRate => BbDefendOpp > 0 ? 1 - (double)(BbCall + Bb3Bet) / BbDefendOpp : null;
    [JsonIgnore] public double? CheckRaiseRate => Rate(CheckRaise, CheckRaiseOpp);
    [JsonIgnore] public double? DonkRate => Rate(Donk, DonkOpp);
    /// <summary>Won when the flop was seen (WWSF).</summary>
    [JsonIgnore] public double? Wwsf => Rate(WonSawFlop, SawFlop);
    /// <summary>Of the hands won, how many without a showdown.</summary>
    [JsonIgnore] public double? WonNoShowdownRate => Rate(WonNoShowdown, WonHand);

    /// <summary>Aggression on a street (bets and raises of all actions there), how often it was seen, folding to a bet there.</summary>
    public (int Seen, double? Aggression, double? FoldToBet, int Faced) OnStreet(Street street) => street switch
    {
        Street.Flop => (FlopSeen, Rate(FlopAgg, FlopActs), Rate(FlopFoldToBet, FlopFacedBet), FlopFacedBet),
        Street.Turn => (TurnSeen, Rate(TurnAgg, TurnActs), Rate(TurnFoldToBet, TurnFacedBet), TurnFacedBet),
        _ => (RiverSeen, Rate(RiverAgg, RiverActs), Rate(RiverFoldToBet, RiverFacedBet), RiverFacedBet)
    };

    public static double? Rate(int part, int whole) => whole > 0 ? (double)part / whole : null;

    [JsonIgnore] public double? VpipRate => Rate(Vpip, Hands);
    [JsonIgnore] public double? PfrRate => Rate(Pfr, Hands);
    [JsonIgnore] public double? LimpRate => Rate(Limp, OpenOpp);
    [JsonIgnore] public double? OpenRate => Rate(Open, OpenOpp);
    [JsonIgnore] public double? OpenShoveRate => Rate(OpenShove, OpenOpp);
    [JsonIgnore] public double? ThreeBetRate => Rate(ThreeBet, ThreeBetOpp);
    [JsonIgnore] public double? StealRate => Rate(Steal, StealOpp);
    [JsonIgnore] public double? FoldToStealRate => Rate(FoldToSteal, FoldToStealOpp);
    [JsonIgnore] public double? CallShoveRate => Rate(CalledShove, FacedShove);
    [JsonIgnore] public double? CbetRate => Rate(Cbet, CbetOpp);
    [JsonIgnore] public double? FoldToCbetRate => Rate(FoldToCbet, FoldToCbetOpp);
    [JsonIgnore] public double? Wtsd => Rate(Showdowns, SawFlop);
    [JsonIgnore] public double? Wsd => Rate(WonShowdown, Showdowns);
    /// <summary>Bets and raises for each call after the flop.</summary>
    [JsonIgnore] public double? AggressionFactor => Passive > 0 ? (double)Aggressive / Passive : Aggressive > 0 ? Aggressive : null;
    [JsonIgnore] public double? BbPer100 => Hands > 0 ? NetBb / Hands * 100 : null;
    /// <summary>Chips won in all-ins above (or below) what the cards were worth when the chips went in.</summary>
    [JsonIgnore] public double AllInLuck => AllInNet - AllInEv;

    /// <summary>A short word for how someone plays, from enough hands (null under 20).</summary>
    [JsonIgnore]
    public string? Style
    {
        get
        {
            if (Hands < 20 || VpipRate is not { } v || PfrRate is not { } p) return null;
            bool loose = v >= 0.5, aggressive = v > 0 && p / v >= 0.55;
            return (loose, aggressive) switch
            {
                (true, true) => "Loose-aggressive",
                (true, false) => "Loose-passive",
                (false, true) => "Tight-aggressive",
                _ => "Tight-passive"
            };
        }
    }
}

/// <summary>Your results with one starting hand ("AKs"): dealt, played, chips and big blinds won.</summary>
public sealed class CardCounts
{
    public int Dealt { get; set; }
    public int Played { get; set; }
    public int Won { get; set; }
    public long NetChips { get; set; }
    public double NetBb { get; set; }

    public void Add(CardCounts o)
    {
        Dealt += o.Dealt; Played += o.Played; Won += o.Won; NetChips += o.NetChips; NetBb += o.NetBb;
    }
}

/// <summary>First in with a starting hand: how often, and what you did — shoved, raised, limped (the rest folded).</summary>
public sealed class OpenCounts
{
    public int Opp { get; set; }
    public int Shove { get; set; }
    public int Raise { get; set; }
    public int Limp { get; set; }

    public void Add(OpenCounts o) { Opp += o.Opp; Shove += o.Shove; Raise += o.Raise; Limp += o.Limp; }
    [JsonIgnore] public int Fold => Math.Max(0, Opp - Shove - Raise - Limp);
}

/// <summary>Facing an all-in with a starting hand: how often, and how often you called.</summary>
public sealed class CallCounts
{
    public int Faced { get; set; }
    public int Called { get; set; }

    public void Add(CallCounts o) { Faced += o.Faced; Called += o.Called; }
}

/// <summary>Your showdowns with a made hand ("Two pair"): how many, won, chips.</summary>
public sealed class ShowdownCounts
{
    public int Count { get; set; }
    public int Won { get; set; }
    public long NetChips { get; set; }

    public void Add(ShowdownCounts o) { Count += o.Count; Won += o.Won; NetChips += o.NetChips; }
}

/// <summary>An all-in of yours with cards to come: what the cards were worth when the chips went in, and what happened.</summary>
public sealed class AllInRecord
{
    public string HandId { get; set; } = "";
    public DateTime At { get; set; }
    /// <summary>When the chips went in: 0 before the flop, 1 on the flop, 2 on the turn.</summary>
    public int Street { get; set; }
    public string Cards { get; set; } = "";
    public string Against { get; set; } = "";
    public string Board { get; set; } = "";
    public int Opponents { get; set; }
    /// <summary>Your share of the chips played for (0–1).</summary>
    public double Equity { get; set; }
    public long Pot { get; set; }
    public long Invested { get; set; }
    public double Expected { get; set; }
    public long Collected { get; set; }
    public double BigBlind { get; set; }
    /// <summary>The whole stack was at risk (you or the one you were up against had to go out if you lost).</summary>
    public bool ForTournament { get; set; }
    /// <summary>You put the last bet or raise in (you shoved); otherwise you called.</summary>
    public bool HeroShoved { get; set; }

    [JsonIgnore] public double ExpectedNet => Expected - Invested;
    [JsonIgnore] public long Net => Collected - Invested;
    [JsonIgnore] public bool Won => Collected > Invested;
    [JsonIgnore] public double Luck => Net - ExpectedNet;
}

/// <summary>
/// Something worth remembering that happened in your hands (1.4.9, the hand bucket list): a hand you made by the river or
/// flopped, a double knockout. How often in this tournament, how often the pot was yours, and the first time.
/// </summary>
public sealed class FeatRecord
{
    public int Count { get; set; }
    public int Won { get; set; }
    public string HandId { get; set; } = "";
    public DateTime At { get; set; }
    public string Cards { get; set; } = "";
    public string Board { get; set; } = "";

    public void Add(FeatRecord o)
    {
        if (o.Count == 0) return;
        if (Count == 0 || (o.At != default && o.At < At)) { HandId = o.HandId; At = o.At; Cards = o.Cards; Board = o.Board; }
        Count += o.Count;
        Won += o.Won;
    }
}

/// <summary>A big pot of yours (a hand to look back at).</summary>
public sealed class BigPot
{
    public string HandId { get; set; } = "";
    public DateTime At { get; set; }
    public long Pot { get; set; }
    public long Net { get; set; }
    public double NetBb { get; set; }
    public string Cards { get; set; } = "";
    public string Board { get; set; } = "";
    public string Position { get; set; } = "";
}

/// <summary>
/// You against one opponent — in one tournament's hands, or added up: hands together, the chips that went between you,
/// the pots, showdowns and all-ins you played against each other, how each of you answered the other's raises, shoves and
/// c-bets, what they showed, and the biggest pots between you.
/// </summary>
public sealed class VersusCounts
{
    /// <summary>Hands you were both dealt; of them, heads-up (only the two of you left).</summary>
    public int Hands { get; set; }
    public int HeadsUpHands { get; set; }
    /// <summary>Chips you won from them minus chips they won from you (each pot and side pot shared out as it was taken).</summary>
    public double NetChips { get; set; }
    public double NetBb { get; set; }
    public double HeadsUpNetBb { get; set; }
    /// <summary>Hands you both put chips in on purpose; of them, the ones where chips went your way, or theirs.</summary>
    public int Pots { get; set; }
    public int PotsWon { get; set; }
    public int PotsLost { get; set; }
    /// <summary>Showdowns with both of you in.</summary>
    public int Showdowns { get; set; }
    public int ShowdownsWon { get; set; }
    public int ShowdownsLost { get; set; }
    /// <summary>All-ins with both of you in to the end (cards to come, every hand known): your share of the pot, the luck in big blinds.</summary>
    public int AllIns { get; set; }
    public int AllInsWon { get; set; }
    public double AllInEquity { get; set; }
    public double AllInLuckBb { get; set; }
    /// <summary>Your raise before the flop (not all-in, the only raise so far): they folded, called or re-raised.</summary>
    public int YourRaiseFaced { get; set; }
    public int TheyFolded { get; set; }
    public int TheyCalled { get; set; }
    public int TheyReraised { get; set; }
    /// <summary>Their raise: you folded, called or re-raised.</summary>
    public int TheirRaiseFaced { get; set; }
    public int YouFolded { get; set; }
    public int YouCalled { get; set; }
    public int YouReraised { get; set; }
    /// <summary>Your all-in before the flop and how often they called it; theirs, and how often you called.</summary>
    public int YourShoveFaced { get; set; }
    public int TheyCalledShove { get; set; }
    public int TheirShoveFaced { get; set; }
    public int YouCalledShove { get; set; }
    /// <summary>Your c-bet and how often they folded to it; theirs, and how often you folded.</summary>
    public int YourCbetFaced { get; set; }
    public int TheyFoldedToCbet { get; set; }
    public int TheirCbetFaced { get; set; }
    public int YouFoldedToCbet { get; set; }
    /// <summary>Starting hands they showed down against you; the ones they had shoved with before the flop (when shown).</summary>
    public List<string> Showed { get; set; } = [];
    public List<string> Shoved { get; set; } = [];
    /// <summary>Hand by hand, the big blinds that went your way (above 0) or theirs.</summary>
    public List<double> NetsBb { get; set; } = [];
    public List<VersusPot> BigPots { get; set; } = [];

    public void Add(VersusCounts o)
    {
        Hands += o.Hands; HeadsUpHands += o.HeadsUpHands; NetChips += o.NetChips; NetBb += o.NetBb; HeadsUpNetBb += o.HeadsUpNetBb;
        Pots += o.Pots; PotsWon += o.PotsWon; PotsLost += o.PotsLost; Showdowns += o.Showdowns; ShowdownsWon += o.ShowdownsWon; ShowdownsLost += o.ShowdownsLost;
        AllIns += o.AllIns; AllInsWon += o.AllInsWon; AllInEquity += o.AllInEquity; AllInLuckBb += o.AllInLuckBb;
        YourRaiseFaced += o.YourRaiseFaced; TheyFolded += o.TheyFolded; TheyCalled += o.TheyCalled; TheyReraised += o.TheyReraised;
        TheirRaiseFaced += o.TheirRaiseFaced; YouFolded += o.YouFolded; YouCalled += o.YouCalled; YouReraised += o.YouReraised;
        YourShoveFaced += o.YourShoveFaced; TheyCalledShove += o.TheyCalledShove; TheirShoveFaced += o.TheirShoveFaced; YouCalledShove += o.YouCalledShove;
        YourCbetFaced += o.YourCbetFaced; TheyFoldedToCbet += o.TheyFoldedToCbet; TheirCbetFaced += o.TheirCbetFaced; YouFoldedToCbet += o.YouFoldedToCbet;
        foreach (var x in o.Showed) if (Showed.Count < 400) Showed.Add(x);
        foreach (var x in o.Shoved) if (Shoved.Count < 400) Shoved.Add(x);
        NetsBb.AddRange(o.NetsBb);
        BigPots = [.. BigPots.Concat(o.BigPots).OrderByDescending(p => p.PotBb).ThenBy(p => p.At).Take(8)];
    }

    [JsonIgnore] public double? AllInEquityAverage => AllIns > 0 ? AllInEquity / AllIns : null;
    [JsonIgnore] public double? BbPer100 => Hands > 0 ? NetBb / Hands * 100 : null;
}

/// <summary>A big pot between you and one opponent.</summary>
public sealed class VersusPot
{
    public string HandId { get; set; } = "";
    public DateTime At { get; set; }
    public double PotBb { get; set; }
    /// <summary>The big blinds that went your way (above 0) or theirs.</summary>
    public double NetBb { get; set; }
    public string Cards { get; set; } = "";
    public string TheirCards { get; set; } = "";
    public string Board { get; set; } = "";
    public bool Showdown { get; set; }
}

/// <summary>
/// Everything worked out from one tournament's hands: every player's counts, yours by position, stack depth and starting
/// hand, your all-ins, the biggest pots, your stack hand by hand, and how the tournament ended. Stored (encrypted) with
/// the hands, so the statistics never have to read hands again.
/// </summary>
public sealed class HandSetSummary
{
    /// <summary>
    /// 2 (1.4.8) added the street counts, limps, 3-bets, ranges, levels, showdowns and the hand-by-hand chips; 3 you against each
    /// opponent; 4 (1.4.9) the feats for the hand bucket list; 5 (1.4.10) your exact cards hand by hand, the flops, heads-up
    /// and the knockouts.
    /// </summary>
    public const int CurrentVersion = 5;
    public int Version { get; set; } = CurrentVersion;
    public string Hero { get; set; } = "";
    public int Hands { get; set; }
    public DateTime First { get; set; }
    public DateTime Last { get; set; }
    public int MaxLevel { get; set; }
    public long StartStack { get; set; }
    public long LastBigBlind { get; set; }
    public decimal Contribution { get; set; }
    public decimal Fee { get; set; }
    public string Currency { get; set; } = "";
    public Dictionary<string, PlayerCounts> Players { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Your counts by position: "3-BTN", "3-SB", "3-BB", "2-SB", "2-BB" (players at the table - position).</summary>
    public Dictionary<string, PlayerCounts> HeroByPosition { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Your counts by effective stack in big blinds ("<6", "6-10", "10-15", "15-20", "20+").</summary>
    public Dictionary<string, PlayerCounts> HeroByDepth { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, CardCounts> HeroByCards { get; set; } = new(StringComparer.Ordinal);
    public List<AllInRecord> AllIns { get; set; } = [];
    public List<BigPot> BigPots { get; set; } = [];
    /// <summary>Hands the others showed (starting-hand classes), per player.</summary>
    public Dictionary<string, List<string>> Shown { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Your stack at the start of each hand, and the big blind then.</summary>
    public List<long> HeroStacks { get; set; } = [];
    public List<long> BigBlinds { get; set; } = [];
    public List<string> FinishNames { get; set; } = [];
    public List<int> FinishPlaces { get; set; } = [];
    public string Winner { get; set; } = "";
    public decimal? WinnerPrize { get; set; }
    /// <summary>First in: what you did with each starting hand at each stack depth ("10-15|AKo").</summary>
    public Dictionary<string, OpenCounts> HeroOpens { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Facing an all-in: whether you called, by stack depth and starting hand ("10-15|AKo").</summary>
    public Dictionary<string, CallCounts> HeroCalls { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Your counts by blind level ("1", "2", …).</summary>
    public Dictionary<string, PlayerCounts> HeroByLevel { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Your showdowns by the hand you made ("Two pair").</summary>
    public Dictionary<string, ShowdownCounts> HeroShowdowns { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Your chips won or lost in each hand, and the all-in luck in it (0 without an all-in), hand by hand.</summary>
    public List<long> HeroNets { get; set; } = [];
    public List<double> HeroLucks { get; set; } = [];
    /// <summary>You against each of the others (by their name).</summary>
    public Dictionary<string, VersusCounts> Versus { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Feats (1.4.9): "made:Flush" (held at the end of a hand with the whole board out), "flop:Set" (flopped), "ko:double"…</summary>
    public Dictionary<string, FeatRecord> Feats { get; set; } = new(StringComparer.Ordinal);

    // ----- 1.4.10: hand by hand, the flops, heads-up and the knockouts -----
    /// <summary>
    /// Hand by hand, in the order of <see cref="HeroStacks"/>: your two cards with their suits ("AsKh", the higher card first;
    /// "" when they aren't known).
    /// </summary>
    public List<string> HeroHoles { get; set; } = [];
    /// <summary>
    /// Hand by hand, what you did: one hex digit per hand, adding up <see cref="MarkPot"/>, <see cref="MarkPlayed"/>,
    /// <see cref="MarkFlop"/> and <see cref="MarkShowdown"/>.
    /// </summary>
    public string HeroMarks { get; set; } = "";
    /// <summary>Hand by hand, how many players were dealt in: one digit per hand.</summary>
    public string Seated { get; set; } = "";
    /// <summary>How the flops you saw hit your cards.</summary>
    public FlopCounts Flops { get; set; } = new();
    /// <summary>Your share of the chips when it got heads-up with you still in (0–1; −1 = it never did), and against whom.</summary>
    public double HeadsUpShare { get; set; } = -1;
    public string HeadsUpWith { get; set; } = "";
    /// <summary>The first player out, and who knocked them out (the biggest winner of that hand).</summary>
    public string FirstOut { get; set; } = "";
    public string FirstOutBy { get; set; } = "";
    /// <summary>Players you knocked out (a double knockout counts two), and their names.</summary>
    public int HeroKnockouts { get; set; }
    public List<string> HeroKnocked { get; set; } = [];
    /// <summary>Who knocked you out, and the hand it happened in (an index into the hand-by-hand lists; −1 = not in these hands).</summary>
    public string HeroOutBy { get; set; } = "";
    public int HeroOutAt { get; set; } = -1;
    public string HeroOutHand { get; set; } = "";

    public const int MarkPot = 1, MarkPlayed = 2, MarkFlop = 4, MarkShowdown = 8;

    /// <summary>What you did in hand <paramref name="i"/> (the marks added up; 0 when it isn't known).</summary>
    public int MarksAt(int i) => i < 0 || i >= HeroMarks.Length ? 0 : HeroMarks[i] switch
    {
        >= '0' and <= '9' and var c => c - '0',
        >= 'a' and <= 'f' and var c => c - 'a' + 10,
        _ => 0
    };
    public bool TookPotAt(int i) => (MarksAt(i) & MarkPot) != 0;
    /// <summary>Players dealt in to hand <paramref name="i"/> (0 when it isn't known).</summary>
    public int SeatedAt(int i) => i >= 0 && i < Seated.Length && char.IsAsciiDigit(Seated[i]) ? Seated[i] - '0' : 0;
    /// <summary>Your net in big blinds in hand <paramref name="i"/>.</summary>
    public double NetBbAt(int i) => i < HeroNets.Count && i < BigBlinds.Count && BigBlinds[i] > 0 ? (double)HeroNets[i] / BigBlinds[i] : 0;
    /// <summary>Hand-by-hand data is there (summaries made before 1.4.10 have none until they're worked out again).</summary>
    [JsonIgnore] public bool HasHoles => HeroHoles.Count > 0;

    [JsonIgnore] public int HeroFinish => FinishNames.IndexOf(Hero) is >= 0 and var i ? FinishPlaces[i] : Winner == Hero && Hero.Length > 0 ? 1 : 0;
}

/// <summary>
/// The flops you saw and how they hit your two cards (1.4.10): with a pocket pair, a set or better; with two suited cards, a
/// flush or a flush draw; with two different ranks, a pair or better with one of them, two pair or better.
/// </summary>
public sealed class FlopCounts
{
    public int PairFlops { get; set; }
    public int PairSets { get; set; }
    public int SuitedFlops { get; set; }
    public int SuitedFlushes { get; set; }
    public int SuitedDraws { get; set; }
    public int UnpairedFlops { get; set; }
    public int UnpairedPairs { get; set; }
    public int UnpairedTwoPairs { get; set; }

    public void Add(FlopCounts o)
    {
        PairFlops += o.PairFlops; PairSets += o.PairSets; SuitedFlops += o.SuitedFlops; SuitedFlushes += o.SuitedFlushes; SuitedDraws += o.SuitedDraws;
        UnpairedFlops += o.UnpairedFlops; UnpairedPairs += o.UnpairedPairs; UnpairedTwoPairs += o.UnpairedTwoPairs;
    }

    /// <summary>One flop seen with <paramref name="hole"/> (your two cards) and <paramref name="board"/> (its first three cards are the flop).</summary>
    public void Count(IReadOnlyList<int> hole, IReadOnlyList<int> board)
    {
        if (hole.Count < 2 || board.Count < 3) return;
        var flop = board.Take(3).ToArray();
        int ra = PokerText.RankOf(hole[0]), rb = PokerText.RankOf(hole[1]);
        if (ra == rb)
        {
            PairFlops++;
            if (flop.Any(c => PokerText.RankOf(c) == ra)) PairSets++;
        }
        else
        {
            UnpairedFlops++;
            int a = flop.Count(c => PokerText.RankOf(c) == ra), b = flop.Count(c => PokerText.RankOf(c) == rb);
            if (a + b >= 1) UnpairedPairs++;
            if ((a >= 1 && b >= 1) || a >= 2 || b >= 2) UnpairedTwoPairs++;
        }
        int suit = PokerText.SuitOf(hole[0]);
        if (suit == PokerText.SuitOf(hole[1]))
        {
            SuitedFlops++;
            int same = flop.Count(c => PokerText.SuitOf(c) == suit);
            if (same == 3) SuitedFlushes++;
            else if (same == 2) SuitedDraws++;
        }
    }

    // What the cards give over every flop of the 50 cards left (19,600 flops):
    /// <summary>A pocket pair flops a set or better: 2,304 of 19,600.</summary>
    public const double SetChance = 2304 / 19600.0;
    /// <summary>Two suited cards flop a flush: 165 of 19,600; a flush draw (two more of the suit): 2,145.</summary>
    public const double FlushChance = 165 / 19600.0;
    public const double FlushDrawChance = 2145 / 19600.0;
    /// <summary>Two different ranks flop a pair or better with one of them: 6,356 of 19,600; two pair or better: 680.</summary>
    public const double PairChance = 6356 / 19600.0;
    public const double TwoPairChance = 680 / 19600.0;
}

/// <summary>Turns hands into counts (<see cref="PlayerCounts"/>) and a tournament's hands into a <see cref="HandSetSummary"/>.</summary>
public static class HandStats
{
    public static string DepthBucket(double bb) => bb switch
    {
        < 6 => "<6",
        < 10 => "6-10",
        < 15 => "10-15",
        < 20 => "15-20",
        _ => "20+"
    };

    public static readonly string[] DepthOrder = ["<6", "6-10", "10-15", "15-20", "20+"];

    /// <summary>One tournament's hands (any order; the same hand twice counts once).</summary>
    public static HandSetSummary Summarize(IEnumerable<ParsedHand> hands)
    {
        var list = hands.GroupBy(h => h.HandId).Select(g => g.First()).OrderBy(h => h.PlayedAt).ThenBy(h => h.HandId, StringComparer.Ordinal).ToList();
        var s = new HandSetSummary();
        if (list.Count == 0) return s;
        s.Hero = list.Select(h => h.Hero).FirstOrDefault(x => x.Length > 0) ?? "";
        s.Hands = list.Count;
        s.First = list[0].PlayedAt;
        s.Last = list[^1].PlayedAt;
        s.MaxLevel = list.Max(h => h.Level);
        s.StartStack = s.Hero.Length > 0 ? list[0].SeatOf(s.Hero)?.Stack ?? 0 : 0;
        s.LastBigBlind = list[^1].BigBlind;
        s.Contribution = list[0].Contribution;
        s.Fee = list[0].Fee;
        s.Currency = list[0].Currency;
        var pots = new List<BigPot>();
        var marks = new System.Text.StringBuilder(list.Count);
        var seatedText = new System.Text.StringBuilder(list.Count);
        int firstOutPlace = 0;
        foreach (var h in list)
        {
            var facts = Analyze(h);
            foreach (var (name, c) in facts.Players)
            {
                if (!s.Players.TryGetValue(name, out var total)) s.Players[name] = total = new PlayerCounts();
                total.Add(c);
            }
            foreach (var (name, v) in facts.Versus)
            {
                if (!s.Versus.TryGetValue(name, out var vs)) s.Versus[name] = vs = new VersusCounts();
                vs.Add(v);
            }
            foreach (var (name, cards) in facts.Shown)
            {
                if (name == s.Hero) continue;
                if (!s.Shown.TryGetValue(name, out var shown)) s.Shown[name] = shown = [];
                if (shown.Count < 60) shown.Add(cards);
            }
            if (facts.Hero is { } hero)
            {
                if (facts.HeroPosition.Length > 0) Merge(s.HeroByPosition, facts.HeroPosition, hero);
                if (facts.HeroDepth.Length > 0) Merge(s.HeroByDepth, facts.HeroDepth, hero);
                if (facts.HeroCards.Length > 0)
                {
                    if (!s.HeroByCards.TryGetValue(facts.HeroCards, out var cc)) s.HeroByCards[facts.HeroCards] = cc = new CardCounts();
                    cc.Add(new CardCounts { Dealt = 1, Played = hero.Vpip, Won = hero.WonHand, NetChips = hero.NetChips, NetBb = hero.NetBb });
                }
                s.HeroStacks.Add(facts.HeroStack);
                s.BigBlinds.Add(h.BigBlind);
                s.HeroNets.Add(hero.NetChips);
                s.HeroLucks.Add(Math.Round(facts.HeroAllIn?.Luck ?? 0, 2));
                // 1.4.10: the exact cards, what you did, how many were in, the flop
                s.HeroHoles.Add(h.HeroCards.Length >= 2 ? PokerText.ComboText(h.HeroCards[0], h.HeroCards[1]) : "");
                int mark = (hero.WonHand > 0 ? HandSetSummary.MarkPot : 0) | (hero.Vpip > 0 ? HandSetSummary.MarkPlayed : 0)
                         | (hero.SawFlop > 0 ? HandSetSummary.MarkFlop : 0) | (hero.Showdowns > 0 ? HandSetSummary.MarkShowdown : 0);
                marks.Append("0123456789abcdef"[mark]);
                seatedText.Append((char)('0' + Math.Clamp(h.Seats.Count, 0, 9)));
                if (hero.SawFlop > 0 && h.HeroCards.Length >= 2) s.Flops.Count(h.HeroCards, h.Board);
                if (h.Seats.Count == 2 && s.HeadsUpShare < 0)
                {
                    long both = h.Seats.Sum(x => x.Stack);
                    s.HeadsUpShare = both > 0 ? Math.Round((double)facts.HeroStack / both, 4) : 0.5;
                    s.HeadsUpWith = h.Seats.FirstOrDefault(x => x.Name != h.Hero)?.Name ?? "";
                }
                if (facts.HeroAllIn != null) s.AllIns.Add(facts.HeroAllIn);
                if (h.Level > 0) Merge(s.HeroByLevel, h.Level.ToString(System.Globalization.CultureInfo.InvariantCulture), hero);
                if (facts.HeroCards.Length > 0 && facts.HeroDepth.Length > 0)
                {
                    var key = facts.HeroDepth + "|" + facts.HeroCards;
                    if (facts.HeroOpen.Length > 0)
                    {
                        if (!s.HeroOpens.TryGetValue(key, out var oc)) s.HeroOpens[key] = oc = new OpenCounts();
                        oc.Add(new OpenCounts { Opp = 1, Shove = facts.HeroOpen == "shove" ? 1 : 0, Raise = facts.HeroOpen == "raise" ? 1 : 0, Limp = facts.HeroOpen == "limp" ? 1 : 0 });
                    }
                    if (facts.HeroFacedShove)
                    {
                        if (!s.HeroCalls.TryGetValue(key, out var cc2)) s.HeroCalls[key] = cc2 = new CallCounts();
                        cc2.Add(new CallCounts { Faced = 1, Called = facts.HeroCalledShove ? 1 : 0 });
                    }
                }
                if (facts.HeroShowdown.Length > 0)
                {
                    if (!s.HeroShowdowns.TryGetValue(facts.HeroShowdown, out var sd)) s.HeroShowdowns[facts.HeroShowdown] = sd = new ShowdownCounts();
                    sd.Add(new ShowdownCounts { Count = 1, Won = hero.WonHand, NetChips = hero.NetChips });
                }
                if (hero.Vpip > 0 || hero.NetChips != 0)
                    pots.Add(new BigPot
                    {
                        HandId = h.HandId, At = h.PlayedAt, Pot = facts.Pot, Net = hero.NetChips, NetBb = hero.NetBb, Position = facts.HeroPosition,
                        Cards = PokerText.CardsText(h.HeroCards), Board = PokerText.CardsText(h.Board)
                    });
            }
            foreach (var (key, won) in HeroFeats(h))
            {
                if (!s.Feats.TryGetValue(key, out var feat)) s.Feats[key] = feat = new FeatRecord();
                feat.Add(new FeatRecord { Count = 1, Won = won ? 1 : 0, HandId = h.HandId, At = h.PlayedAt, Cards = PokerText.CardsText(h.HeroCards), Board = PokerText.CardsText(h.Board) });
            }
            if (h.Finishes.Count > 0)
            {
                // the knockout goes to the biggest winner of the hand who is still in
                var gone = h.Finishes.Select(x => x.Name).ToHashSet(StringComparer.Ordinal);
                var taker = h.Collected.Where(kv => kv.Value > 0 && !gone.Contains(kv.Key)).OrderByDescending(kv => kv.Value).Select(kv => kv.Key).FirstOrDefault() ?? "";
                foreach (var (name, place) in h.Finishes)
                {
                    if (s.FinishNames.Contains(name)) continue;
                    if (place > firstOutPlace)
                    {
                        firstOutPlace = place;
                        s.FirstOut = name;
                        s.FirstOutBy = taker;
                    }
                    if (name == s.Hero && s.Hero.Length > 0)
                    {
                        s.HeroOutBy = taker;
                        s.HeroOutHand = h.HandId;
                        if (facts.Hero != null) s.HeroOutAt = s.HeroStacks.Count - 1;
                    }
                    else if (taker == s.Hero && s.Hero.Length > 0)
                    {
                        s.HeroKnockouts++;
                        s.HeroKnocked.Add(name);
                    }
                }
            }
            foreach (var (name, place) in h.Finishes)
            {
                if (s.FinishNames.Contains(name)) continue;
                s.FinishNames.Add(name);
                s.FinishPlaces.Add(place);
            }
            if (h.Winner.Length > 0)
            {
                s.Winner = h.Winner;
                s.WinnerPrize = h.WinnerPrize;
            }
        }
        s.BigPots = pots.OrderByDescending(p => p.Pot).ThenBy(p => p.At).Take(5).ToList();
        s.HeroMarks = marks.ToString();
        s.Seated = seatedText.ToString();
        return s;
    }

    /// <summary>The name of a made hand for the bucket list: "Royal flush", "Set" (a pocket pair that hit) or the category's.</summary>
    public static string FeatName(int score, int[] hole)
    {
        int category = score >> 20;
        if (category == 8 && ((score >> 16) & 0xF) == 12) return "Royal flush";
        if (category == 3 && hole.Length >= 2 && hole[0] >> 2 == hole[1] >> 2 && ((score >> 16) & 0xF) == hole[0] >> 2) return "Set";
        return HandRank.CategoryName(score);
    }

    /// <summary>
    /// Your feats in a hand: what you flopped (three of a kind or better, from your two cards and the flop) and what you held at
    /// the end with the whole board out (you didn't fold), whether the pot was yours, and a double knockout (both others out
    /// in a hand you won).
    /// </summary>
    public static List<(string Key, bool Won)> HeroFeats(ParsedHand h)
    {
        var list = new List<(string, bool)>();
        if (h.Hero.Length == 0 || h.HeroCards.Length < 2 || h.SeatOf(h.Hero) == null) return list;
        bool won = h.Collected.GetValueOrDefault(h.Hero) > 0;
        bool foldedPre = h.Acts.Any(a => a.Player == h.Hero && a.Kind == ActKind.Fold && a.Street == Street.Preflop);
        bool folded = h.Acts.Any(a => a.Player == h.Hero && a.Kind == ActKind.Fold);
        var hole = h.HeroCards.Take(2).ToArray();
        if (!foldedPre && h.Board.Count >= 3)
        {
            Span<int> five = [hole[0], hole[1], h.Board[0], h.Board[1], h.Board[2]];
            int score = HandRank.Evaluate(five);
            if (score >> 20 >= 3) list.Add(("flop:" + FeatName(score, hole), won));
        }
        if (!folded && h.Board.Count == 5)
        {
            var seven = hole.Concat(h.Board).ToArray();
            int score = HandRank.Evaluate(seven);
            if (score >> 20 >= 3) list.Add(("made:" + FeatName(score, hole), won));
        }
        if (won && h.Finishes.Count(f => f.Name != h.Hero) >= 2) list.Add(("ko:double", true));
        return list;
    }

    private static void Merge(Dictionary<string, PlayerCounts> map, string key, PlayerCounts c)
    {
        if (!map.TryGetValue(key, out var total)) map[key] = total = new PlayerCounts();
        total.Add(c);
    }

    /// <summary>What one hand says about each player in it.</summary>
    public sealed class Facts
    {
        public Dictionary<string, PlayerCounts> Players { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> Shown { get; } = new(StringComparer.Ordinal);
        public PlayerCounts? Hero { get; set; }
        public string HeroPosition { get; set; } = "";
        public string HeroDepth { get; set; } = "";
        public string HeroCards { get; set; } = "";
        public long HeroStack { get; set; }
        public AllInRecord? HeroAllIn { get; set; }
        /// <summary>First in: "shove", "raise", "limp" or "fold" ("" = not first in).</summary>
        public string HeroOpen { get; set; } = "";
        public bool HeroFacedShove { get; set; }
        public bool HeroCalledShove { get; set; }
        /// <summary>The hand you made at a showdown ("Two pair"), "" without one.</summary>
        public string HeroShowdown { get; set; } = "";
        public long Pot { get; set; }
        public Dictionary<string, string> Positions { get; } = new(StringComparer.Ordinal);
        /// <summary>You against each of the others dealt in (empty when you weren't).</summary>
        public Dictionary<string, VersusCounts> Versus { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>The positions at the table: "BTN", "SB", "BB" (heads-up: "SB" is also the button), and earlier seats.</summary>
    public static Dictionary<string, string> Positions(ParsedHand h)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var seats = h.Seats.OrderBy(s => s.Seat).ToList();
        int n = seats.Count;
        if (n == 0) return map;
        var sb = h.Acts.FirstOrDefault(a => a.Kind == ActKind.SmallBlind)?.Player;
        var bb = h.Acts.FirstOrDefault(a => a.Kind == ActKind.BigBlind)?.Player;
        if (n == 2)
        {
            if (sb != null) map[sb] = "SB";
            if (bb != null) map[bb] = "BB";
            foreach (var s in seats) map.TryAdd(s.Name, map.ContainsValue("SB") ? "BB" : "SB");
            return map;
        }
        // Seats in order from the button: button, small blind, big blind, then the others to act first.
        int btnIndex = seats.FindIndex(s => s.Seat == h.ButtonSeat);
        if (btnIndex < 0)
        {
            // The button sits on an empty seat (a player just went out): the seat before the small blind acts last.
            int sbIndex = sb != null ? seats.FindIndex(s => s.Name == sb) : -1;
            btnIndex = sbIndex >= 0 ? (sbIndex - 1 + n) % n : 0;
        }
        var order = Enumerable.Range(0, n).Select(i => seats[(btnIndex + i) % n].Name).ToList();
        if (sb != null && bb != null)
        {
            map[sb] = "SB";
            map[bb] = "BB";
        }
        else if (n >= 3)
        {
            map[order[1]] = "SB";
            map[order[2]] = "BB";
        }
        if (!map.ContainsKey(order[0])) map[order[0]] = "BTN";
        var rest = order.Where(x => !map.ContainsKey(x)).ToList(); // between the big blind and the button
        for (int i = 0; i < rest.Count; i++)
            map[rest[i]] = i == rest.Count - 1 ? "CO" : i == 0 ? "UTG" : "MP";
        return map;
    }

    /// <summary>
    /// The chips that went between you and each of the others in a hand (above 0: from them to you). The pot is cut in
    /// layers — a side pot for each all-in — and each layer is shared by the players still in who took it, from the top
    /// layer down (it has the fewest players who could win it), as what each player collected says.
    /// </summary>
    public static Dictionary<string, double> Transfers(string hero, IReadOnlyList<string> names, IReadOnlyDictionary<string, long> invested,
        IReadOnlySet<string> folded, IReadOnlyDictionary<string, long> collected)
    {
        var gains = new Dictionary<string, double>(StringComparer.Ordinal);
        if (!names.Contains(hero)) return gains;
        var still = names.Where(n => !folded.Contains(n)).ToList();
        var levels = still.Select(n => invested.GetValueOrDefault(n)).Where(v => v > 0).Distinct().OrderBy(v => v).ToList();
        if (levels.Count == 0) return gains;
        var layers = new List<(Dictionary<string, double> From, List<string> Eligible, double Amount)>();
        long below = 0;
        for (int i = 0; i < levels.Count; i++)
        {
            long level = levels[i];
            bool last = i == levels.Count - 1;
            var from = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var n in names)
            {
                long inv = invested.GetValueOrDefault(n);
                long part = (last ? inv : Math.Min(inv, level)) - Math.Min(inv, below);
                if (part > 0) from[n] = part;
            }
            var eligible = still.Where(n => invested.GetValueOrDefault(n) >= level).ToList();
            double amount = from.Values.Sum();
            if (amount > 0 && eligible.Count > 0) layers.Add((from, eligible, amount));
            below = level;
        }
        var left = still.ToDictionary(n => n, n => (double)Math.Max(0, collected.GetValueOrDefault(n)), StringComparer.Ordinal);
        for (int k = layers.Count - 1; k >= 0; k--)
        {
            var (from, eligible, amount) = layers[k];
            double want = eligible.Sum(n => left[n]);
            var share = eligible.ToDictionary(n => n, n => want > 0 ? left[n] / want : 1.0 / eligible.Count, StringComparer.Ordinal);
            foreach (var n in eligible) left[n] = Math.Max(0, left[n] - share[n] * amount);
            double heroShare = share.GetValueOrDefault(hero), heroIn = from.GetValueOrDefault(hero);
            foreach (var n in names)
            {
                if (n == hero) continue;
                double g = from.GetValueOrDefault(n) * heroShare - heroIn * share.GetValueOrDefault(n);
                if (g != 0) gains[n] = gains.GetValueOrDefault(n) + g;
            }
        }
        return gains;
    }

    public static Facts Analyze(ParsedHand h)
    {
        var f = new Facts();
        var names = h.Seats.Select(s => s.Name).ToList();
        foreach (var n in names) f.Players[n] = new PlayerCounts { Hands = 1 };
        int seated = names.Count;
        foreach (var (k, v) in Positions(h)) f.Positions[k] = v;
        double bb = Math.Max(1, h.BigBlind);
        if (h.Hero.Length > 0 && f.Players.ContainsKey(h.Hero))
            foreach (var n in names)
                if (n != h.Hero) f.Versus[n] = new VersusCounts { Hands = 1, HeadsUpHands = seated == 2 ? 1 : 0 };
        VersusCounts? Vs(string? name) => name != null && f.Versus.TryGetValue(name, out var found) ? found : null;

        // ----- money in and out -----
        var invested = names.ToDictionary(n => n, _ => 0L, StringComparer.Ordinal);
        foreach (var a in h.Acts)
            if (invested.ContainsKey(a.Player)) invested[a.Player] += a.Amount;
        foreach (var (n, r) in h.Returned)
            if (invested.ContainsKey(n)) invested[n] -= r;
        f.Pot = h.TotalPot > 0 ? h.TotalPot : invested.Values.Sum();
        var folded = h.Acts.Where(a => a.Kind == ActKind.Fold).Select(a => a.Player).ToHashSet(StringComparer.Ordinal);
        var allIn = h.Acts.Where(a => a.AllIn).Select(a => a.Player).ToHashSet(StringComparer.Ordinal);

        // ----- before the flop -----
        var pre = h.Acts.Where(a => a.Street == Street.Preflop && a.Kind is not (ActKind.Ante or ActKind.SmallBlind or ActKind.BigBlind)).ToList();
        var bbPlayer = h.Acts.FirstOrDefault(a => a.Kind == ActKind.BigBlind)?.Player;
        int raises = 0, callers = 0;
        string? lastRaiser = null;
        bool lastRaiseAllIn = false, lastRaiseIsSteal = false;
        var acted = new HashSet<string>(StringComparer.Ordinal);
        var faced3 = new HashSet<string>(StringComparer.Ordinal);
        var facedShove = new HashSet<string>(StringComparer.Ordinal);
        var vpip = new HashSet<string>(StringComparer.Ordinal);
        var pfr = new HashSet<string>(StringComparer.Ordinal);
        var raisedAt = new Dictionary<string, int>(StringComparer.Ordinal);
        var facedReraise = new HashSet<string>(StringComparer.Ordinal);
        var limped = new HashSet<string>(StringComparer.Ordinal);
        var limpReact = new HashSet<string>(StringComparer.Ordinal);
        var answered = new HashSet<string>(StringComparer.Ordinal);
        bool StealSpot(string p) => f.Positions.TryGetValue(p, out var pos) && (pos is "BTN" or "CO" || (pos == "SB"));
        foreach (var a in pre)
        {
            if (!f.Players.TryGetValue(a.Player, out var c)) continue;
            var p = a.Player;
            bool first = acted.Add(p);
            bool firstIn = raises == 0 && callers == 0;
            bool isRaise = a.Kind is ActKind.Raise or ActKind.Bet;
            if (first && firstIn && p != bbPlayer)
            {
                c.OpenOpp++;
                if (StealSpot(p)) c.StealOpp++;
            }
            if (first && raises == 1 && lastRaiseIsSteal && p == bbPlayer && callers == 0)
            {
                c.FoldToStealOpp++;
                if (a.Kind == ActKind.Fold) c.FoldToSteal++;
            }
            if (raises == 1 && lastRaiser != p && faced3.Add(p))
            {
                c.ThreeBetOpp++;
                if (isRaise) c.ThreeBet++;
            }
            if (lastRaiseAllIn && lastRaiser != p && facedShove.Add(p))
            {
                c.FacedShove++;
                if (a.Kind is ActKind.Call or ActKind.Raise) c.CalledShove++;
                if (p == h.Hero)
                {
                    f.HeroFacedShove = true;
                    f.HeroCalledShove = a.Kind is ActKind.Call or ActKind.Raise;
                }
                bool calls = a.Kind is ActKind.Call or ActKind.Raise;
                if (lastRaiser == h.Hero && Vs(p) is { } yours) { yours.YourShoveFaced++; if (calls) yours.TheyCalledShove++; }
                else if (p == h.Hero && Vs(lastRaiser) is { } theirs) { theirs.TheirShoveFaced++; if (calls) theirs.YouCalledShove++; }
            }
            // you and each of the others: answering the other's raise (the only one so far, not all-in)
            if (raises == 1 && !lastRaiseAllIn && lastRaiser != null && lastRaiser != p && answered.Add(p))
            {
                if (lastRaiser == h.Hero && Vs(p) is { } yours)
                {
                    yours.YourRaiseFaced++;
                    if (a.Kind == ActKind.Fold) yours.TheyFolded++;
                    else if (a.Kind == ActKind.Call) yours.TheyCalled++;
                    else if (isRaise) yours.TheyReraised++;
                }
                else if (p == h.Hero && Vs(lastRaiser) is { } theirs)
                {
                    theirs.TheirRaiseFaced++;
                    if (a.Kind == ActKind.Fold) theirs.YouFolded++;
                    else if (a.Kind == ActKind.Call) theirs.YouCalled++;
                    else if (isRaise) theirs.YouReraised++;
                }
            }
            // after raising, facing a re-raise: fold, or raise again (a 4-bet)
            if (raisedAt.TryGetValue(p, out var mine) && raises > mine && facedReraise.Add(p))
            {
                c.FoldTo3BetOpp++;
                if (a.Kind == ActKind.Fold) c.FoldTo3Bet++;
                else if (isRaise) c.FourBet++;
            }
            // after limping, facing a raise
            if (limped.Contains(p) && raises >= 1 && limpReact.Add(p))
            {
                c.LimpReactOpp++;
                if (a.Kind == ActKind.Fold) c.LimpFold++;
                else if (a.Kind == ActKind.Call) c.LimpCall++;
                else if (isRaise) c.LimpRaise++;
            }
            // facing only limps: raise them (isolate)
            if (first && raises == 0 && callers > 0)
            {
                c.IsoOpp++;
                if (isRaise) c.Iso++;
            }
            // the big blind facing one raise and nobody else in
            if (first && p == bbPlayer && raises == 1 && callers == 0)
            {
                c.BbDefendOpp++;
                if (a.Kind == ActKind.Call) c.BbCall++;
                else if (isRaise) c.Bb3Bet++;
            }
            // what you did first in, with which cards
            if (p == h.Hero && first && firstIn && p != bbPlayer)
                f.HeroOpen = a.Kind switch { ActKind.Raise or ActKind.Bet => a.AllIn ? "shove" : "raise", ActKind.Call => "limp", _ => "fold" };
            switch (a.Kind)
            {
                case ActKind.Call:
                    vpip.Add(p);
                    if (first && firstIn) c.Limp++;
                    if (raises == 0)
                    {
                        callers++;
                        limped.Add(p);
                    }
                    break;
                case ActKind.Raise or ActKind.Bet:
                    vpip.Add(p);
                    pfr.Add(p);
                    if (first && firstIn && p != bbPlayer)
                    {
                        c.Open++;
                        if (a.AllIn) c.OpenShove++;
                        if (StealSpot(p)) c.Steal++;
                    }
                    lastRaiseIsSteal = raises == 0 && callers == 0 && StealSpot(p);
                    raises++;
                    raisedAt[p] = raises;
                    lastRaiser = p;
                    lastRaiseAllIn = a.AllIn;
                    break;
            }
        }
        foreach (var p in vpip) f.Players[p].Vpip = 1;
        foreach (var p in pfr) f.Players[p].Pfr = 1;
        foreach (var p in h.Acts.Where(a => a.Street == Street.Preflop && a.AllIn).Select(a => a.Player).Distinct())
            if (f.Players.TryGetValue(p, out var c)) c.AllInPre = 1;

        // ----- after the flop -----
        var inAtFlop = names.Where(n => !h.Acts.Any(a => a.Street == Street.Preflop && a.Kind == ActKind.Fold && a.Player == n)).ToList();
        bool flopSeen = h.Board.Count >= 3 && inAtFlop.Count >= 2;
        if (flopSeen)
            foreach (var p in inAtFlop) f.Players[p].SawFlop = 1;
        var aggressor = lastRaiser;
        bool betMade = false;
        string? cbetter = null;
        var facedCbet = new HashSet<string>(StringComparer.Ordinal);
        bool aggressorActed = false;
        foreach (var a in h.Acts.Where(a => a.Street == Street.Flop))
        {
            if (!f.Players.TryGetValue(a.Player, out var c)) continue;
            if (a.Player == aggressor && !aggressorActed)
            {
                aggressorActed = true;
                if (!betMade)
                {
                    c.CbetOpp++;
                    if (a.Kind == ActKind.Bet) { c.Cbet++; cbetter = a.Player; }
                }
            }
            else if (cbetter != null && a.Player != cbetter && facedCbet.Add(a.Player))
            {
                c.FoldToCbetOpp++;
                if (a.Kind == ActKind.Fold) c.FoldToCbet++;
                if (cbetter == h.Hero && Vs(a.Player) is { } yours) { yours.YourCbetFaced++; if (a.Kind == ActKind.Fold) yours.TheyFoldedToCbet++; }
                else if (a.Player == h.Hero && Vs(cbetter) is { } theirs) { theirs.TheirCbetFaced++; if (a.Kind == ActKind.Fold) theirs.YouFoldedToCbet++; }
            }
            if (a.Kind is ActKind.Bet or ActKind.Raise) betMade = true;
        }
        foreach (var a in h.Acts.Where(a => a.Street >= Street.Flop))
        {
            if (!f.Players.TryGetValue(a.Player, out var c)) continue;
            if (a.Kind is ActKind.Bet or ActKind.Raise) c.Aggressive++;
            else if (a.Kind == ActKind.Call) c.Passive++;
        }
        var allInBeforeFlop = h.Acts.Where(a => a.Street == Street.Preflop && a.AllIn).Select(a => a.Player).ToHashSet(StringComparer.Ordinal);
        foreach (var street in new[] { Street.Flop, Street.Turn, Street.River })
        {
            long top = 0;
            var commit = new Dictionary<string, long>(StringComparer.Ordinal);
            var actedHere = new HashSet<string>(StringComparer.Ordinal);
            var facedHere = new HashSet<string>(StringComparer.Ordinal);
            var checkedHere = new HashSet<string>(StringComparer.Ordinal);
            var checkRaiseSeen = new HashSet<string>(StringComparer.Ordinal);
            var donkSeen = new HashSet<string>(StringComparer.Ordinal);
            bool betYet = false, raiserActed = false;
            foreach (var a in h.Acts.Where(a => a.Street == street))
            {
                if (!f.Players.TryGetValue(a.Player, out var c)) continue;
                var p = a.Player;
                long before = commit.GetValueOrDefault(p);
                bool facing = top > before;
                bool isAgg = a.Kind is ActKind.Bet or ActKind.Raise;
                bool firstHere = actedHere.Add(p);
                switch (street)
                {
                    case Street.Flop: if (firstHere) c.FlopSeen++; c.FlopActs++; if (isAgg) c.FlopAgg++; break;
                    case Street.Turn: if (firstHere) c.TurnSeen++; c.TurnActs++; if (isAgg) c.TurnAgg++; break;
                    default: if (firstHere) c.RiverSeen++; c.RiverActs++; if (isAgg) c.RiverAgg++; break;
                }
                if (facing && facedHere.Add(p))
                {
                    bool fold = a.Kind == ActKind.Fold;
                    switch (street)
                    {
                        case Street.Flop: c.FlopFacedBet++; if (fold) c.FlopFoldToBet++; break;
                        case Street.Turn: c.TurnFacedBet++; if (fold) c.TurnFoldToBet++; break;
                        default: c.RiverFacedBet++; if (fold) c.RiverFoldToBet++; break;
                    }
                }
                if (street == Street.Flop)
                {
                    if (checkedHere.Contains(p) && facing && checkRaiseSeen.Add(p))
                    {
                        c.CheckRaiseOpp++;
                        if (a.Kind == ActKind.Raise) c.CheckRaise++;
                    }
                    // a bet into the one who raised before the flop, before they act
                    if (aggressor != null && p != aggressor && !raiserActed && !betYet && !folded.Contains(aggressor) && !allInBeforeFlop.Contains(aggressor)
                        && f.Players.ContainsKey(aggressor) && donkSeen.Add(p))
                    {
                        c.DonkOpp++;
                        if (a.Kind == ActKind.Bet) c.Donk++;
                    }
                    if (p == aggressor) raiserActed = true;
                }
                if (a.Kind == ActKind.Check) checkedHere.Add(p);
                if (isAgg) betYet = true;
                commit[p] = Math.Max(before, a.To);
                top = Math.Max(top, commit[p]);
            }
        }

        // ----- the end -----
        var atEnd = names.Where(n => !folded.Contains(n)).ToList();
        bool showdown = h.HasShowdown && atEnd.Count >= 2;
        foreach (var n in names)
        {
            var c = f.Players[n];
            long net = h.Collected.GetValueOrDefault(n) - invested[n];
            c.NetChips = net;
            c.NetBb = Math.Round(net / bb, 3);
            bool won = h.Collected.GetValueOrDefault(n) > 0;
            if (won) c.WonHand = 1;
            if (showdown && atEnd.Contains(n) && c.SawFlop == 1)
            {
                c.Showdowns = 1;
                if (won) c.WonShowdown = 1;
            }
            if (won && c.SawFlop == 1) c.WonSawFlop = 1;
            if (won && !(showdown && atEnd.Contains(n))) c.WonNoShowdown = 1;
        }
        if (showdown && atEnd.Contains(h.Hero) && h.HeroCards.Length >= 2 && h.Board.Count == 5)
        {
            var seven = h.HeroCards.Take(2).Concat(h.Board).ToArray();
            f.HeroShowdown = HandRank.CategoryName(HandRank.Evaluate(seven));
        }
        foreach (var (n, cards) in h.Shown)
            if (cards.Length >= 2) f.Shown[n] = PokerText.HandClass(cards[0], cards[1]);

        // ----- all-in luck: every player still in shows their cards and there were cards to come -----
        if (atEnd.Count >= 2 && atEnd.Any(allIn.Contains))
        {
            var lastMoney = h.Acts.LastOrDefault(a => a.Amount > 0 && a.Kind is not ActKind.Ante);
            int street = (int)(lastMoney?.Street ?? Street.Preflop);
            int known = street switch { 0 => 0, 1 => 3, 2 => 4, _ => 5 };
            var holes = atEnd.Select(n => n == h.Hero && h.HeroCards.Length >= 2 ? h.HeroCards : h.Shown.GetValueOrDefault(n) ?? []).ToList();
            if (known < 5 && h.Board.Count >= known && holes.All(x => x.Length >= 2))
            {
                var levels = atEnd.Select(n => invested[n]).Where(v => v > 0).Distinct().OrderBy(v => v).ToList();
                var pots = new List<EquityPot>();
                long below = 0;
                foreach (var level in levels)
                {
                    long amount = invested.Values.Sum(v => Math.Min(v, level) - Math.Min(v, below));
                    var eligible = atEnd.Select((n, i) => (n, i)).Where(x => invested[x.n] >= level).Select(x => x.i).ToArray();
                    if (amount > 0 && eligible.Length > 0) pots.Add(new EquityPot(amount, eligible));
                    below = level;
                }
                var expected = Equity.Expected(holes, h.Board.Take(known).ToList(), pots, Equity.Seed(h.HandId));
                long played = pots.Sum(p => p.Amount);
                for (int i = 0; i < atEnd.Count; i++)
                {
                    var n = atEnd[i];
                    var c = f.Players[n];
                    c.AllIns = 1;
                    c.AllInEquity = played > 0 ? expected[i] / played : 0;
                    c.AllInEv = Math.Round(expected[i] - invested[n], 2);
                    c.AllInNet = h.Collected.GetValueOrDefault(n) - invested[n];
                    if (h.Collected.GetValueOrDefault(n) > invested[n]) c.AllInsWon = 1;
                }
                int heroAt = atEnd.IndexOf(h.Hero);
                if (heroAt >= 0)
                {
                    var stacks = h.Seats.ToDictionary(x => x.Name, x => x.Stack, StringComparer.Ordinal);
                    long heroStack = stacks.GetValueOrDefault(h.Hero);
                    f.HeroAllIn = new AllInRecord
                    {
                        HandId = h.HandId,
                        At = h.PlayedAt,
                        Street = street,
                        Cards = PokerText.CardsText(h.HeroCards),
                        Against = string.Join(" · ", atEnd.Where(n => n != h.Hero).Select(n => PokerText.CardsText(h.Shown.GetValueOrDefault(n) ?? []))),
                        Board = PokerText.CardsText(h.Board),
                        Opponents = atEnd.Count - 1,
                        Equity = played > 0 ? expected[heroAt] / played : 0,
                        Pot = played,
                        Invested = invested[h.Hero],
                        Expected = Math.Round(expected[heroAt], 2),
                        Collected = h.Collected.GetValueOrDefault(h.Hero),
                        BigBlind = bb,
                        HeroShoved = h.Acts.LastOrDefault(x => x.Kind is ActKind.Bet or ActKind.Raise)?.Player == h.Hero,
                        ForTournament = atEnd.Where(n => n != h.Hero).Any(n => invested[n] >= stacks.GetValueOrDefault(n) || invested[n] >= heroStack)
                    };
                }
            }
        }

        // ----- you against each of the others: the chips between you, pots, showdowns, all-ins, what they showed -----
        if (f.Versus.Count > 0)
        {
            var gains = Transfers(h.Hero, names, invested, folded, h.Collected);
            var shovers = h.Acts.Where(a => a.Street == Street.Preflop && a.AllIn && a.Kind is ActKind.Raise or ActKind.Bet).Select(a => a.Player).ToHashSet(StringComparer.Ordinal);
            foreach (var (x, v) in f.Versus)
            {
                double net = Math.Round(gains.GetValueOrDefault(x), 2);
                int sign = Math.Sign(net);
                v.NetChips = net;
                v.NetBb = Math.Round(net / bb, 3);
                v.NetsBb.Add(Math.Round(net / bb, 2));
                if (seated == 2) v.HeadsUpNetBb = v.NetBb;
                if (vpip.Contains(h.Hero) && vpip.Contains(x))
                {
                    v.Pots = 1;
                    if (sign > 0) v.PotsWon = 1; else if (sign < 0) v.PotsLost = 1;
                }
                bool both = atEnd.Contains(h.Hero) && atEnd.Contains(x);
                var theirs = h.Shown.GetValueOrDefault(x);
                if (showdown && both)
                {
                    v.Showdowns = 1;
                    if (sign > 0) v.ShowdownsWon = 1; else if (sign < 0) v.ShowdownsLost = 1;
                    if (theirs is { Length: >= 2 }) v.Showed.Add(PokerText.HandClass(theirs[0], theirs[1]));
                }
                if (f.HeroAllIn is { } ai && both)
                {
                    v.AllIns = 1;
                    if (sign > 0) v.AllInsWon = 1;
                    v.AllInEquity = Math.Round(ai.Equity, 4);
                    v.AllInLuckBb = Math.Round(ai.Luck / bb, 3);
                }
                if (shovers.Contains(x) && theirs is { Length: >= 2 }) v.Shoved.Add(PokerText.HandClass(theirs[0], theirs[1]));
                if (sign != 0 && (v.Pots == 1 || both))
                    v.BigPots.Add(new VersusPot
                    {
                        HandId = h.HandId, At = h.PlayedAt, PotBb = Math.Round(f.Pot / bb, 1), NetBb = Math.Round(net / bb, 1), Showdown = showdown && both,
                        Cards = PokerText.CardsText(h.HeroCards), TheirCards = theirs is { Length: >= 2 } ? PokerText.CardsText(theirs) : "", Board = PokerText.CardsText(h.Board)
                    });
            }
        }

        // ----- you -----
        if (h.Hero.Length > 0 && f.Players.TryGetValue(h.Hero, out var me))
        {
            f.Hero = me;
            var stacks = h.Seats.ToDictionary(x => x.Name, x => x.Stack, StringComparer.Ordinal);
            f.HeroStack = stacks.GetValueOrDefault(h.Hero);
            long biggestOther = stacks.Where(kv => kv.Key != h.Hero).Select(kv => kv.Value).DefaultIfEmpty(0).Max();
            double effective = Math.Min(f.HeroStack, biggestOther) / bb;
            f.HeroDepth = DepthBucket(effective);
            f.HeroPosition = f.Positions.TryGetValue(h.Hero, out var pos) ? $"{seated}-{pos}" : "";
            if (h.HeroCards.Length >= 2) f.HeroCards = PokerText.HandClass(h.HeroCards[0], h.HeroCards[1]);
        }
        return f;
    }
}
