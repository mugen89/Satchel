using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>A selection on an accumulator in the bet dialog.</summary>
public sealed partial class LegRow : ObservableObject
{
    [ObservableProperty] private string _event = "";
    [ObservableProperty] private string _selection = "";
    [ObservableProperty] private string _oddsText = "";
    [ObservableProperty] private GambleStatus _result;

    public decimal? Odds => Amounts.Parse(OddsText) is > 1 and { } o ? o : null;

    public string ResultText => Result switch
    {
        GambleStatus.Won => "Won",
        GambleStatus.Lost => "Lost",
        GambleStatus.Void => "Void",
        _ => "Open"
    };

    partial void OnResultChanged(GambleStatus value) => OnPropertyChanged(nameof(ResultText));

    /// <summary>Open → won → lost → void → open.</summary>
    [RelayCommand]
    private void CycleResult() => Result = Result switch
    {
        GambleStatus.Pending => GambleStatus.Won,
        GambleStatus.Won => GambleStatus.Lost,
        GambleStatus.Lost => GambleStatus.Void,
        _ => GambleStatus.Pending
    };
}

public sealed record StatusChoice(GambleStatus Status, string Label);

/// <summary>
/// A sports bet: a single or an accumulator, with the odds you took, your own odds (expected value) and the closing odds (how
/// good the price was). Returns true when saved, "delete" from an existing bet.
/// </summary>
public sealed partial class BetDialogViewModel : DialogViewModel
{
    private readonly GambleData _data;
    private readonly GambleEntry? _existing;
    private bool _syncingOdds;

    public BetDialogViewModel(GambleData data, GambleEntry? existing)
    {
        _data = data;
        _existing = existing;
        Bookmakers = data.Used(GambleKind.Sports, e => e.Venue);
        Sports = data.Used(GambleKind.Sports, e => e.Details.Sport, ["Football", "Tennis", "Basketball", "Ice hockey", "American football", "Baseball", "Volleyball", "Esports", "Horse racing", "MMA", "Darts"]);
        Competitions = data.Used(GambleKind.Sports, e => e.Details.Competition);
        Markets = data.Used(GambleKind.Sports, e => e.Details.Market,
            ["Match result (1X2)", "Double chance", "Draw no bet", "Over / under goals", "Both teams to score", "Asian handicap", "First-half goals", "Cards", "Corners",
             "Correct score", "Anytime scorer", "Moneyline", "Handicap", "Total points"]);
        Tipsters = data.Used(GambleKind.Sports, e => e.Details.Tipster);
        if (existing != null)
        {
            var d = existing.Details;
            _date = existing.Date;
            _bookmaker = existing.Venue;
            _event = existing.Title;
            _sport = d.Sport;
            _competition = d.Competition;
            _market = d.Market;
            _selection = d.Selection;
            _oddsText = Amounts.Edit(d.Odds);
            _stakeText = Amounts.Edit(existing.Stake);
            _freeBet = d.FreeBet;
            _live = d.Live;
            _fairOddsText = Amounts.Edit(d.FairOdds);
            _closingOddsText = Amounts.Edit(d.ClosingOdds);
            _tipster = d.Tipster;
            _note = existing.Note;
            _tags = existing.Tags;
            _status = existing.Status;
            _returnText = existing.Status == GambleStatus.CashedOut ? Amounts.Edit(existing.Return) : "";
            _isMultiple = d.IsMultiple;
            _betType = d.BetType.Length > 0 ? d.BetType : d.IsMultiple ? "Accumulator" : "Single";
            foreach (var leg in d.Legs) AddLegRow(new LegRow { Event = leg.Event, Selection = leg.Selection, OddsText = Amounts.Edit(leg.Odds), Result = leg.Result });
        }
        else
        {
            var last = data.Of(GambleKind.Sports).FirstOrDefault();
            _bookmaker = last?.Venue ?? "";
            _sport = last?.Details.Sport is { Length: > 0 } s ? s : "Football";
        }
        if (Legs.Count == 0 && _isMultiple) { AddLeg(); AddLeg(); }
    }

    public string Heading => _existing == null ? "New bet" : "Edit bet";
    public bool CanDelete => _existing != null;
    public override double DialogWidth => 600;
    public string Currency => _data.Currency;
    public string CurrencySymbol => Amounts.Symbol(_data.Currency);

    public IReadOnlyList<string> Bookmakers { get; }
    public IReadOnlyList<string> Sports { get; }
    public IReadOnlyList<string> Competitions { get; }
    public IReadOnlyList<string> Markets { get; }
    public IReadOnlyList<string> Tipsters { get; }
    public IReadOnlyList<string> BetTypes { get; } = ["Single", "Accumulator", "Bet builder"];

    public static IReadOnlyList<StatusChoice> Statuses { get; } =
    [
        new(GambleStatus.Pending, "Open"), new(GambleStatus.Won, "Won"), new(GambleStatus.Lost, "Lost"), new(GambleStatus.Void, "Void"),
        new(GambleStatus.HalfWon, "Half won"), new(GambleStatus.HalfLost, "Half lost"), new(GambleStatus.CashedOut, "Cashed out")
    ];

    public ObservableCollection<LegRow> Legs { get; } = [];

    [ObservableProperty] private DateTime _date = DateTime.Now;
    [ObservableProperty] private string _bookmaker = "";
    [ObservableProperty] private string _sport = "";
    [ObservableProperty] private string _competition = "";
    [ObservableProperty] private string _event = "";
    [ObservableProperty] private string _market = "";
    [ObservableProperty] private string _selection = "";
    [ObservableProperty] private string _oddsText = "";
    [ObservableProperty] private string _stakeText = "";
    [ObservableProperty] private bool _freeBet;
    [ObservableProperty] private bool _live;
    [ObservableProperty] private string _fairOddsText = "";
    [ObservableProperty] private string _closingOddsText = "";
    [ObservableProperty] private string _tipster = "";
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private string _tags = "";
    [ObservableProperty] private GambleStatus _status;
    [ObservableProperty] private string _returnText = "";
    [ObservableProperty] private bool _isMultiple;
    [ObservableProperty] private string _betType = "Single";
    [ObservableProperty] private bool _showMore;
    [ObservableProperty] private string? _error;

    public decimal? Odds => Amounts.Parse(OddsText) is > 1 and { } o ? o : null;
    public decimal? Stake => Amounts.Parse(StakeText) is > 0 and { } s ? s : null;
    public decimal? FairOdds => Amounts.Parse(FairOddsText) is > 1 and { } o ? o : null;
    public decimal? ClosingOdds => Amounts.Parse(ClosingOddsText) is > 1 and { } o ? o : null;
    public bool IsCashOut => Status == GambleStatus.CashedOut;
    public bool HasMoreDetails => FairOddsText.Length > 0 || ClosingOddsText.Length > 0 || Tipster.Length > 0 || Tags.Length > 0 || Live;

    /// <summary>What it pays or would pay: "Returns 21.00 € if it wins" / "Paid 21.00 €".</summary>
    public string PayoutText
    {
        get
        {
            if (Stake is not { } stake) return "";
            if (Status == GambleStatus.CashedOut)
                return Amounts.Parse(ReturnText) is { } cash ? $"Cashed out for {_data.Exact(cash)} · {_data.Signed(cash - (FreeBet ? 0 : stake))}" : "How much did you get?";
            if (Odds is not { } odds) return "";
            if (Status == GambleStatus.Pending)
                return $"Returns {_data.Exact(GambleEntry.Payout(GambleStatus.Won, stake, odds, FreeBet) ?? 0)} if it wins";
            var back = GambleEntry.Payout(Status, stake, odds, FreeBet) ?? 0;
            return $"Paid {_data.Exact(back)} · {_data.Signed(back - (FreeBet ? 0 : stake))}";
        }
    }

    /// <summary>The value by your own odds and how the price compares with the closing odds.</summary>
    public string ValueText
    {
        get
        {
            var parts = new List<string>();
            if (Odds is { } odds && FairOdds is { } fair)
            {
                var edge = (double)(odds / fair) - 1;
                parts.Add(edge >= 0 ? $"{GambleData.Pct(edge)} value by your odds" : $"{GambleData.Pct(edge)} — your odds say it's a poor price");
            }
            if (Odds is { } o && ClosingOdds is { } c) parts.Add($"{GambleData.Pct((double)(o / c) - 1)} against the closing odds");
            return string.Join(" · ", parts);
        }
    }

    public bool HasValueText => ValueText.Length > 0;

    partial void OnOddsTextChanged(string value) => RaiseComputed();
    partial void OnStakeTextChanged(string value) => RaiseComputed();
    partial void OnFairOddsTextChanged(string value) => RaiseComputed();
    partial void OnClosingOddsTextChanged(string value) => RaiseComputed();
    partial void OnFreeBetChanged(bool value) => RaiseComputed();
    partial void OnReturnTextChanged(string value) => RaiseComputed();
    partial void OnStatusChanged(GambleStatus value)
    {
        OnPropertyChanged(nameof(IsCashOut));
        RaiseComputed();
    }
    partial void OnIsMultipleChanged(bool value)
    {
        if (value && Legs.Count == 0) { AddLeg(); AddLeg(); }
        if (value && BetType == "Single") BetType = "Accumulator";
        if (!value) BetType = "Single";
        UpdateCombinedOdds();
    }

    private void RaiseComputed()
    {
        Error = null;
        OnPropertyChanged(nameof(PayoutText));
        OnPropertyChanged(nameof(ValueText));
        OnPropertyChanged(nameof(HasValueText));
    }

    [RelayCommand]
    private void SetStatus(StatusChoice? choice)
    {
        if (choice != null) Status = choice.Status;
    }

    [RelayCommand] private void SetBetType(string? type)
    {
        BetType = type ?? "Single";
        IsMultiple = BetType != "Single";
    }

    [RelayCommand]
    private void AddLeg() => AddLegRow(new LegRow());

    private void AddLegRow(LegRow row)
    {
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(LegRow.OddsText) or nameof(LegRow.Result)) UpdateCombinedOdds();
        };
        Legs.Add(row);
    }

    [RelayCommand]
    private void RemoveLeg(LegRow? row)
    {
        if (row == null) return;
        Legs.Remove(row);
        UpdateCombinedOdds();
    }

    /// <summary>An accumulator's odds are the legs' odds multiplied (a void leg counts as 1).</summary>
    private void UpdateCombinedOdds()
    {
        if (!IsMultiple || _syncingOdds || Legs.Count == 0 || Legs.Any(l => l.Odds == null && l.Result != GambleStatus.Void)) return;
        decimal total = 1;
        foreach (var l in Legs) total *= l.Result == GambleStatus.Void ? 1 : l.Odds ?? 1;
        _syncingOdds = true;
        OddsText = Math.Round(total, 2).ToString("0.00", CultureInfo.InvariantCulture);
        _syncingOdds = false;
        // Every leg known: the bet's result follows (a lost leg loses it; all won or void wins it).
        if (Legs.Any(l => l.Result == GambleStatus.Lost)) Status = GambleStatus.Lost;
        else if (Legs.All(l => l.Result is GambleStatus.Won or GambleStatus.Void) && Legs.Any(l => l.Result == GambleStatus.Won)) Status = GambleStatus.Won;
    }

    [RelayCommand]
    private void Save()
    {
        if (Stake == null) { Error = "How much did you stake?"; return; }
        if (Odds == null) { Error = IsMultiple ? "Give every leg its odds (or the combined odds)." : "What odds did you take? (decimal, like 1.85)"; return; }
        if (Status == GambleStatus.CashedOut && Amounts.Parse(ReturnText) is not >= 0) { Error = "How much did the cash-out pay?"; return; }
        if (Event.Trim().Length == 0 && !IsMultiple && Selection.Trim().Length == 0) { Error = "Name the match or event (or the selection)."; return; }
        Close(true);
    }

    [RelayCommand] private void Delete() => Close("delete");

    /// <summary>Writes the dialog into a bet (a new one or the one being edited).</summary>
    public GambleEntry Apply(GambleEntry? target = null)
    {
        var e = target ?? _existing ?? new GambleEntry { Kind = GambleKind.Sports };
        var d = e.Details.Clone();
        d.Sport = Sport.Trim();
        d.Competition = Competition.Trim();
        d.Market = Market.Trim();
        d.Selection = Selection.Trim();
        d.Odds = Odds;
        d.FairOdds = FairOdds;
        d.ClosingOdds = ClosingOdds;
        d.FreeBet = FreeBet;
        d.Live = Live;
        d.Tipster = Tipster.Trim();
        d.BetType = IsMultiple ? BetType : "Single";
        d.Legs = IsMultiple ? Legs.Where(l => l.Event.Trim().Length > 0 || l.Selection.Trim().Length > 0 || l.Odds != null)
            .Select(l => new BetLeg { Event = l.Event.Trim(), Selection = l.Selection.Trim(), Odds = l.Odds, Result = l.Result }).ToList() : [];
        e.SetDetails(d);
        e.Kind = GambleKind.Sports;
        e.Date = Date;
        e.Venue = Bookmaker.Trim();
        e.Title = Event.Trim().Length > 0 ? Event.Trim() : IsMultiple ? BetType : "";
        e.Stake = Stake ?? 0;
        e.Note = Note.Trim();
        e.Tags = Tags.Trim();
        bool wasOpen = e.Status == GambleStatus.Pending;
        e.Status = Status;
        if (Status == GambleStatus.Pending) { e.ReturnText = ""; e.SettledAt = null; }
        else
        {
            e.Return = Status == GambleStatus.CashedOut ? Amounts.Parse(ReturnText) ?? 0 : GambleEntry.Payout(Status, e.Stake, d.Odds, d.FreeBet);
            if (wasOpen || e.SettledAt == null) e.SettledAt = Date.Date == DateTime.Today ? DateTime.Now : Date;
        }
        return e;
    }
}

public enum SessionMode
{
    /// <summary>A whole session, after the fact.</summary>
    Log,
    /// <summary>Starting now: the clock runs until it's ended.</summary>
    Start,
    Edit,
    /// <summary>Ending a running session: what you left with.</summary>
    End
}

/// <summary>A poker or slots session: logged afterwards, started live, edited, or ended. Returns true when saved, "delete" to delete.</summary>
public sealed partial class SessionDialogViewModel : DialogViewModel
{
    private readonly GambleData _data;
    private readonly GambleEntry? _existing;

    public SessionDialogViewModel(GambleData data, GambleKind kind, SessionMode mode, GambleEntry? existing = null)
    {
        _data = data;
        _existing = existing;
        Kind = kind;
        Mode = mode;
        Venues = data.Used(kind, e => e.Venue, kind == GambleKind.Poker ? ["Home game"] : []);
        Games = kind == GambleKind.Poker
            ? data.Used(kind, e => e.Details.Game, ["No-limit Hold'em", "Pot-limit Omaha", "Limit Hold'em", "Short deck", "Mixed games"])
            : data.Used(kind, e => e.Title);
        Providers = data.Used(kind, e => e.Details.Provider, kind == GambleKind.Slots ? ["Pragmatic Play", "Play'n GO", "NetEnt", "Push Gaming", "Hacksaw", "Nolimit City", "Novomatic", "EGT"] : []);
        StakesUsed = data.Used(kind, e => e.Details.Stakes);
        if (existing != null)
        {
            var d = existing.Details;
            _date = existing.Date.Date;
            _startTime = existing.Date.TimeOfDay;
            _venue = existing.Venue;
            _game = kind == GambleKind.Poker ? d.Game : existing.Title;
            _inText = Amounts.Edit(existing.Stake);
            _outText = Amounts.Edit(existing.Return);
            _durationText = existing.Minutes > 0 ? DurationEdit(existing.Minutes) : mode == SessionMode.End ? DurationEdit((int)Math.Max(1, (DateTime.Now - existing.Date).TotalMinutes)) : "";
            _format = d.Format.Length > 0 ? d.Format : "Cash game";
            _stakes = d.Stakes;
            _bigBlindText = Amounts.Edit(d.BigBlind);
            _online = d.Online;
            _entrantsText = d.Entrants?.ToString() ?? "";
            _positionText = d.Position?.ToString() ?? "";
            _handsText = d.Hands?.ToString() ?? "";
            _provider = d.Provider;
            _wageredText = Amounts.Edit(d.Wagered);
            _spinsText = d.Spins?.ToString() ?? "";
            _betSizeText = Amounts.Edit(d.BetSize);
            _biggestWinText = Amounts.Edit(d.BiggestWin);
            _bonus = d.Bonus;
            _note = existing.Note;
            _tags = existing.Tags;
        }
        else
        {
            var last = data.Of(kind).FirstOrDefault();
            _venue = last?.Venue ?? "";
            _format = last?.Details.Format is { Length: > 0 } f ? f : "Cash game";
            _game = kind == GambleKind.Poker ? (last?.Details.Game is { Length: > 0 } g ? g : "No-limit Hold'em") : "";
            _stakes = kind == GambleKind.Poker ? last?.Details.Stakes ?? "" : "";
            _bigBlindText = kind == GambleKind.Poker ? Amounts.Edit(last?.Details.BigBlind) : "";
            _online = last?.Details.Online ?? kind == GambleKind.Slots;
            _startTime = mode == SessionMode.Log ? DateTime.Now.AddHours(-2).TimeOfDay : DateTime.Now.TimeOfDay;
        }
    }

    public GambleKind Kind { get; }
    public SessionMode Mode { get; }
    public bool IsPoker => Kind == GambleKind.Poker;
    public bool IsSlots => Kind == GambleKind.Slots;
    public bool IsStart => Mode == SessionMode.Start;
    public bool IsEnd => Mode == SessionMode.End;
    /// <summary>All the fields (not just "what you left with").</summary>
    public bool ShowAll => Mode != SessionMode.End;
    public bool ShowResult => Mode != SessionMode.Start;
    public bool CanDelete => Mode == SessionMode.Edit && _existing != null;
    public override double DialogWidth => 560;
    public string CurrencySymbol => Amounts.Symbol(_data.Currency);

    public string Heading => (Kind, Mode) switch
    {
        (_, SessionMode.End) => "End the session",
        (GambleKind.Poker, SessionMode.Start) => "Start a poker session",
        (GambleKind.Slots, SessionMode.Start) => "Start a slots session",
        (GambleKind.Poker, SessionMode.Edit) => "Poker session",
        (GambleKind.Slots, SessionMode.Edit) => "Slots session",
        (GambleKind.Poker, _) => "Log a poker session",
        _ => "Log a slots session"
    };

    public string Hint => Mode switch
    {
        SessionMode.Start => "The clock runs until you end it. Add rebuys or top-ups as you go.",
        SessionMode.End => _existing == null ? "" : $"Started {Core.Format.Time(_existing.Date)} · {GambleData.Hours(DateTime.Now - _existing.Date)} so far · {_data.Exact(_existing.Stake)} in",
        _ => Kind == GambleKind.Poker ? "Buy-in is everything you put in (rebuys and add-ons too); cash-out is what you left with." : "Money in is what you put into the game; money out is what you left with."
    };

    public string InLabel => Kind == GambleKind.Poker ? "Buy-in" : "Money in";
    public string OutLabel => Kind == GambleKind.Poker ? (IsTournament ? "Prize" : "Cash-out") : "Money out";
    public bool IsTournament => Format is "Tournament" or "Sit & Go" or "Spin & Go";

    public IReadOnlyList<string> Venues { get; }
    public IReadOnlyList<string> Games { get; }
    public IReadOnlyList<string> Providers { get; }
    public IReadOnlyList<string> StakesUsed { get; }
    public IReadOnlyList<string> Formats { get; } = ["Cash game", "Tournament", "Sit & Go", "Spin & Go"];

    [ObservableProperty] private DateTime _date = DateTime.Today;
    [ObservableProperty] private TimeSpan _startTime;
    [ObservableProperty] private string _durationText = "";
    [ObservableProperty] private string _venue = "";
    [ObservableProperty] private string _game = "";
    [ObservableProperty] private string _inText = "";
    [ObservableProperty] private string _outText = "";
    [ObservableProperty] private string _format = "Cash game";
    [ObservableProperty] private string _stakes = "";
    [ObservableProperty] private string _bigBlindText = "";
    [ObservableProperty] private bool _online;
    [ObservableProperty] private string _entrantsText = "";
    [ObservableProperty] private string _positionText = "";
    [ObservableProperty] private string _handsText = "";
    [ObservableProperty] private string _provider = "";
    [ObservableProperty] private string _wageredText = "";
    [ObservableProperty] private string _spinsText = "";
    [ObservableProperty] private string _betSizeText = "";
    [ObservableProperty] private string _biggestWinText = "";
    [ObservableProperty] private bool _bonus;
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private string _tags = "";
    [ObservableProperty] private string? _error;

    public decimal? In => Amounts.Parse(InText) is >= 0 and { } v ? v : null;
    public decimal? Out => Amounts.Parse(OutText) is >= 0 and { } v ? v : null;
    public int? Minutes => ParseDuration(DurationText);

    public string ResultText
    {
        get
        {
            if (In is not { } i || Out is not { } o) return "";
            var net = o - i;
            var text = _data.Signed(net);
            if (Minutes is > 0 and { } m)
            {
                text += $" · {GambleData.Hours(TimeSpan.FromMinutes(m))}";
                if (m >= 15) text += $" · {_data.Signed(Math.Round(net / (decimal)(m / 60.0), 2))} an hour";
            }
            if (IsSlots && Amounts.Parse(WageredText) is > 0 and { } w) text += $" · {((double)((w + net) / w) * 100).ToString("0.#", CultureInfo.CurrentCulture)}% came back";
            return text;
        }
    }

    public bool IsResultUp => In is { } i && Out is { } o && o > i;
    public bool IsResultDown => In is { } i && Out is { } o && o < i;

    partial void OnInTextChanged(string value) => RaiseResult();
    partial void OnOutTextChanged(string value) => RaiseResult();
    partial void OnDurationTextChanged(string value) => RaiseResult();
    partial void OnWageredTextChanged(string value) => RaiseResult();
    partial void OnFormatChanged(string value)
    {
        OnPropertyChanged(nameof(IsTournament));
        OnPropertyChanged(nameof(OutLabel));
    }

    private void RaiseResult()
    {
        Error = null;
        OnPropertyChanged(nameof(ResultText));
        OnPropertyChanged(nameof(IsResultUp));
        OnPropertyChanged(nameof(IsResultDown));
    }

    [RelayCommand] private void SetFormat(string? f) => Format = f ?? "Cash game";

    [RelayCommand]
    private void Save()
    {
        if (In == null && Mode != SessionMode.End) { Error = $"How much was the {InLabel.ToLowerInvariant()}?"; return; }
        if (ShowResult && Out == null) { Error = $"How much was the {OutLabel.ToLowerInvariant()}? (0 if nothing)"; return; }
        if (Mode == SessionMode.Log && Minutes == null && DurationText.Trim().Length > 0) { Error = "Write the length like 1:30 or 90 (minutes)."; return; }
        Close(true);
    }

    [RelayCommand] private void Delete() => Close("delete");

    /// <summary>Writes the dialog into a session.</summary>
    public GambleEntry Apply()
    {
        var e = _existing ?? new GambleEntry { Kind = Kind };
        if (Mode == SessionMode.End)
        {
            if (BiggestWinText.Length > 0 || Note.Trim() != e.Note)
            {
                var de = e.Details.Clone();
                de.BiggestWin = Amounts.Parse(BiggestWinText) ?? de.BiggestWin;
                e.SetDetails(de);
                e.Note = Note.Trim();
            }
            return e;
        }
        var d = e.Details.Clone();
        if (Kind == GambleKind.Poker)
        {
            d.Format = Format;
            d.Game = Game.Trim();
            d.Stakes = Stakes.Trim();
            d.BigBlind = Amounts.Parse(BigBlindText) is > 0 and { } bb ? bb : null;
            d.Entrants = int.TryParse(EntrantsText, out var en) && en > 0 && IsTournament ? en : null;
            d.Position = int.TryParse(PositionText, out var pos) && pos > 0 && IsTournament ? pos : null;
            d.Hands = int.TryParse(HandsText, out var h) && h > 0 ? h : null;
            e.Title = string.Join(" ", new[] { d.Game, d.Stakes }.Where(s => s.Length > 0));
        }
        else
        {
            d.Provider = Provider.Trim();
            d.Wagered = Amounts.Parse(WageredText) is > 0 and { } w ? w : null;
            d.Spins = int.TryParse(SpinsText, out var sp) && sp > 0 ? sp : null;
            d.BetSize = Amounts.Parse(BetSizeText) is > 0 and { } bs ? bs : null;
            d.BiggestWin = Amounts.Parse(BiggestWinText) is > 0 and { } bw ? bw : null;
            d.Bonus = Bonus;
            e.Title = Game.Trim();
        }
        d.Online = Online;
        e.SetDetails(d);
        e.Kind = Kind;
        e.Venue = Venue.Trim();
        e.Note = Note.Trim();
        e.Tags = Tags.Trim();
        e.Stake = In ?? 0;
        if (Mode == SessionMode.Start) return e;
        e.Date = Date.Date + StartTime;
        if (e.Status != GambleStatus.Running)
        {
            e.Status = GambleStatus.Finished;
            e.Return = Out ?? 0;
            e.Minutes = Minutes ?? 0;
            e.SettledAt = e.Date.AddMinutes(e.Minutes);
        }
        return e;
    }

    /// <summary>"1:30", "90", "1h 30", "2h" → minutes.</summary>
    public static int? ParseDuration(string text)
    {
        var t = text.Trim().ToLowerInvariant().Replace(" ", "");
        if (t.Length == 0) return 0;
        if (t.Contains(':'))
        {
            var parts = t.Split(':');
            return int.TryParse(parts[0], out var hh) && int.TryParse(parts[1], out var mm) && mm < 60 ? hh * 60 + mm : null;
        }
        if (t.Contains('h'))
        {
            var parts = t.Split('h');
            if (!double.TryParse(parts[0].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var hours)) return null;
            int extra = parts.Length > 1 && parts[1].TrimEnd('m', 'i', 'n').Length > 0 && int.TryParse(parts[1].TrimEnd('m', 'i', 'n'), out var mins) ? mins : 0;
            return (int)Math.Round(hours * 60) + extra;
        }
        return int.TryParse(t.TrimEnd('m', 'i', 'n'), out var m) ? m : null;
    }

    private static string DurationEdit(int minutes) => $"{minutes / 60}:{minutes % 60:00}";
}
