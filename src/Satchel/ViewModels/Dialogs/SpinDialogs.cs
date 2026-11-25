using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// A Spin &amp; Go session with its games: log a session played earlier game by game, or look through one (and fix a prize,
/// remove a game logged by mistake). The same logger as at the tables; the session adds its games up when it's saved.
/// </summary>
public sealed partial class SpinSessionDialogViewModel : DialogViewModel
{
    private readonly GambleData _data;
    private readonly GambleEntry? _existing;
    private readonly DateTime? _originalStart;
    private readonly bool _isRunning;

    public SpinSessionDialogViewModel(GambleData data, GambleEntry? existing, IReadOnlyList<PokerGame> games)
    {
        _data = data;
        _existing = existing;
        _isRunning = existing?.Status == GambleStatus.Running;
        Venues = data.Used(GambleKind.Poker, e => data.IsSpinSession(e) ? e.Venue : "", ["PokerStars", "GGPoker", "888poker", "partypoker", "Winamax", "iPoker"]);
        var last = data.All.FirstOrDefault(data.IsSpinSession);
        if (existing != null)
        {
            _date = existing.Date.Date;
            _startText = existing.Date.ToString("HH:mm", CultureInfo.InvariantCulture);
            _durationText = existing.Minutes > 0 ? $"{existing.Minutes / 60}:{existing.Minutes % 60:00}" : "";
            _venue = existing.Venue;
            _tables = existing.Details.Tables is > 0 and { } t ? t : 1;
            _isMax = existing.Details.Format == Spins.Max;
            _note = existing.Note;
            _originalStart = existing.Date;
        }
        else
        {
            _date = DateTime.Today;
            _startText = DateTime.Now.AddHours(-1).ToString("HH:mm", CultureInfo.InvariantCulture);
            _durationText = "";
            _venue = last?.Venue ?? "";
            _tables = last?.Details.Tables is > 0 and { } t ? t : 1;
            _isMax = last?.Details.Format == Spins.Max;
        }
        Logger = new SpinLogger(data.SpinCurrency, data.SpinGames(null, null).ToList(), AddAsync, () => Services.Poker.SpinPayouts.TableFor(data, Venue)) { IsMax = _isMax };
        int n = 0;
        foreach (var g in games.OrderBy(g => g.PlayedAt).ThenBy(g => g.Id)) Games.Add(new SpinGameRow(g, data.CurrencyOf(g), ++n, Recount));
        Recount();
    }

    public override double DialogWidth => 880;
    public bool IsNew => _existing == null;
    public bool IsRunning => _isRunning;
    public string Heading => IsNew ? "Log a Spin & Go session" : _isRunning ? "Spin & Go — playing now" : "Spin & Go session";
    public IReadOnlyList<string> Venues { get; }
    public SpinLogger Logger { get; }
    public ObservableCollection<SpinGameRow> Games { get; } = [];
    public int GameCount => Games.Count;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private DateTime? _date;
    [ObservableProperty] private string _startText;
    [ObservableProperty] private string _durationText;
    [ObservableProperty] private string _venue;
    partial void OnVenueChanged(string value) => Logger?.RefreshHint();
    [ObservableProperty] private int _tables;
    [ObservableProperty] private bool _isMax;
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _netText = "";
    [ObservableProperty] private int _tone;

    public bool IsUp => Tone > 0;
    public bool IsDown => Tone < 0;
    public bool HasGames => Games.Count > 0;

    partial void OnToneChanged(int value)
    {
        OnPropertyChanged(nameof(IsUp));
        OnPropertyChanged(nameof(IsDown));
    }

    partial void OnIsMaxChanged(bool value) => Logger.IsMax = value;

    [RelayCommand] private void MoreTables() => Tables = Math.Min(24, Tables + 1);
    [RelayCommand] private void FewerTables() => Tables = Math.Max(1, Tables - 1);

    /// <summary>A game from the logger: at the end of the list (placed in time when the session is saved).</summary>
    private Task AddAsync(PokerGame game)
    {
        game.Format = IsMax ? Spins.Max : Spins.Standard;
        if (!_data.SpinCurrency.Equals(_data.Currency, StringComparison.OrdinalIgnoreCase)) game.Currency = _data.SpinCurrency;
        if (!_isRunning) game.PlayedAt = DateTime.MinValue;
        Games.Add(new SpinGameRow(game, _data.CurrencyOf(game), Games.Count + 1, Recount));
        Recount();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void DeleteGame(SpinGameRow? row)
    {
        if (row == null) return;
        Games.Remove(row);
        for (int i = 0; i < Games.Count; i++) Games[i].Number = i + 1;
        Recount();
    }

    private void Recount()
    {
        var games = Games.Select(r => r.Game).ToList();
        var s = SpinStats.From(_data, games);
        NetText = _data.SpinSigned(s.Net);
        Tone = Math.Sign(s.Net);
        Summary = games.Count == 0
            ? "No games yet: pick the buy-in and the prize pool it drew, then where you finished — once per game."
            : $"{games.Count} game{(games.Count == 1 ? "" : "s")} · won {s.Wins} ({SpinStats.Percent(s.WinRate)}) · {_data.SpinMoney(s.BuyIns)} in · {_data.SpinMoney(s.Prizes)} back"
              + (s.Roi is { } r ? $" · {GambleData.Pct(r)} return" : "")
              + (s.AverageMultiplier is { } a ? $" · {Spins.Multiplier(Math.Round(a, 2))} average pool" : "");
        OnPropertyChanged(nameof(GameCount));
        OnPropertyChanged(nameof(HasGames));
        SaveCommand.NotifyCanExecuteChanged();
    }

    private bool CanSave => Games.Count > 0 && Date != null;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() => Close(true);

    [RelayCommand]
    private void DeleteSession() => Close("delete");

    /// <summary>When the session started.</summary>
    public DateTime Start
    {
        get
        {
            var day = (Date ?? DateTime.Today).Date;
            return TimeSpan.TryParse(StartText.Trim(), CultureInfo.InvariantCulture, out var t) && t >= TimeSpan.Zero && t < TimeSpan.FromDays(1) ? day + t : day;
        }
    }

    public int Minutes => SessionDialogViewModel.ParseDuration(DurationText) ?? 0;

    /// <summary>Writes the session's own fields; its games are saved next (and the amounts come from them).</summary>
    public void Apply(GambleEntry entry)
    {
        int minutes = Minutes;
        entry.Kind = GambleKind.Poker;
        entry.Venue = Venue.Trim();
        entry.Note = Note.Trim();
        if (entry.Status != GambleStatus.Running)
        {
            entry.Date = Start;
            entry.Minutes = minutes;
            entry.Status = GambleStatus.Finished;
            entry.SettledAt = Start.AddMinutes(Math.Max(1, minutes));
        }
        var d = entry.Details.Clone();
        d.Format = IsMax ? Spins.Max : Spins.Standard;
        if (d.Game.Length == 0) d.Game = "No-limit Hold'em";
        d.Online = true;
        d.Tables = Tables;
        entry.SetDetails(d);
    }

    /// <summary>
    /// The games to save. Games logged here are spread over the session in the order they were logged; games already there
    /// move with the session when its start changed.
    /// </summary>
    public List<PokerGame> ResultGames()
    {
        var start = Start;
        var shift = _originalStart is { } o && !_isRunning ? start - o : TimeSpan.Zero;
        var list = Games.Select(r => r.Game).ToList();
        double length = Minutes > 0 ? Minutes : list.Count * 4.0;
        double step = length / Math.Max(1, list.Count);
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].PlayedAt == DateTime.MinValue) list[i].PlayedAt = start.AddMinutes(step * (i + 1));
            else list[i].PlayedAt += shift;
        }
        return list;
    }
}

/// <summary>
/// Spin &amp; Go goals and pay tables: games a day / a week, a stop-loss for a session, a break reminder every N games; and per
/// site its fee (for the real break-even) and how it shares the big prize pools, so 2nd and 3rd fill themselves in.
/// </summary>
public sealed partial class SpinSettingsDialogViewModel : DialogViewModel
{
    public SpinSettingsDialogViewModel(GambleSettings s, IReadOnlyList<string> sites, string currency)
    {
        Currency = Amounts.Symbol(currency);
        Sites = sites;
        _perDay = s.SpinGamesPerDay?.ToString(CultureInfo.CurrentCulture) ?? "";
        _perWeek = s.SpinGamesPerWeek?.ToString(CultureInfo.CurrentCulture) ?? "";
        _stopLoss = Amounts.Edit(s.SpinStopLoss);
        _breakEvery = s.SpinBreakEvery?.ToString(CultureInfo.CurrentCulture) ?? "";
        _gap = (s.SpinSessionGap > 0 ? s.SpinSessionGap : 30).ToString(CultureInfo.CurrentCulture);
        _names = string.Join(", ", s.SpinHeroNames);
        foreach (var t in s.SpinPayTables) Tables.Add(new PayTableEdit(t));
        if (Tables.Count == 0) Tables.Add(new PayTableEdit(new SpinPayTable { Site = sites.FirstOrDefault() ?? "", FeePercent = 7, Splits = [new SpinSplit()] }));
    }

    public override double DialogWidth => 640;
    public string Currency { get; }
    public IReadOnlyList<string> Sites { get; }
    public ObservableCollection<PayTableEdit> Tables { get; } = [];

    [ObservableProperty] private string _perDay;
    [ObservableProperty] private string _perWeek;
    [ObservableProperty] private string _stopLoss;
    [ObservableProperty] private string _breakEvery;
    /// <summary>Games from files further apart than this (minutes) start a new session.</summary>
    [ObservableProperty] private string _gap;
    /// <summary>Your screen names, comma-separated (left out of the opponents).</summary>
    [ObservableProperty] private string _names;
    [ObservableProperty] private string _error = "";

    [RelayCommand] private void AddTable() => Tables.Add(new PayTableEdit(new SpinPayTable { FeePercent = 7, Splits = [new SpinSplit()] }));
    [RelayCommand] private void RemoveTable(PayTableEdit? t) { if (t != null) Tables.Remove(t); }

    private static int? Count(string text) => int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var n) && n > 0 ? Math.Min(n, 100_000) : null;

    [RelayCommand]
    private void Save()
    {
        foreach (var t in Tables)
        {
            if (t.Validate() is { } problem) { Error = problem; return; }
        }
        Close(true);
    }

    public void ApplyTo(GambleSettings s)
    {
        s.SpinGamesPerDay = Count(PerDay);
        s.SpinGamesPerWeek = Count(PerWeek);
        s.SpinStopLoss = Amounts.Parse(StopLoss) is > 0 and { } stop ? stop : null;
        s.SpinBreakEvery = Count(BreakEvery);
        s.SpinPayTables = [.. Tables.Select(t => t.ToTable()).Where(t => t.FeePercent > 0 || t.Splits.Count > 0)];
        s.SpinSessionGap = Count(Gap) is { } gap ? Math.Clamp(gap, 5, 600) : 30;
        s.SpinHeroNames = Names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();
    }
}

/// <summary>A site's pay table while it's being edited.</summary>
public sealed partial class PayTableEdit : ObservableObject
{
    public PayTableEdit(SpinPayTable t)
    {
        _site = t.Site;
        _fee = t.FeePercent > 0 ? t.FeePercent.ToString("0.##", CultureInfo.CurrentCulture) : "";
        foreach (var split in t.Splits) Splits.Add(new SplitEdit(split, Changed));
        Changed();
    }

    [ObservableProperty] private string _site;
    [ObservableProperty] private string _fee;
    [ObservableProperty] private string _breakEvenText = "";
    public ObservableCollection<SplitEdit> Splits { get; } = [];

    partial void OnFeeChanged(string value) => Changed();

    private static double Number(string text) =>
        double.TryParse(text.Trim().TrimEnd('%', 'x', 'X', '×').Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private void Changed()
    {
        var probe = new SpinPayTable { FeePercent = Number(Fee) };
        BreakEvenText = probe.BreakEven is { } be ? $"Breaks even at {be.ToString("0.0%", CultureInfo.CurrentCulture)} of games won (the winner taking the pool)" : "Type the site's fee to see the break-even win rate";
    }

    [RelayCommand] private void AddSplit() => Splits.Add(new SplitEdit(new SpinSplit { FromMultiplier = Splits.Count == 0 ? 100 : Splits.Max(s => s.From) * 10 }, Changed));
    [RelayCommand] private void RemoveSplit(SplitEdit? s) { if (s != null) Splits.Remove(s); }

    public string? Validate()
    {
        var fee = Number(Fee);
        if (fee is < 0 or >= 50) return $"{(Site.Length > 0 ? Site : "The pay table")}: the fee should be a percentage under 50.";
        foreach (var s in Splits)
            if (s.Validate() is { } problem) return $"{(Site.Length > 0 ? Site : "The pay table")}: {problem}";
        return null;
    }

    public SpinPayTable ToTable() => new()
    {
        Site = Site.Trim(),
        FeePercent = Number(Fee),
        Splits = [.. Splits.Select(s => s.ToSplit()).Where(s => s.FromMultiplier > 0).OrderBy(s => s.FromMultiplier)]
    };
}

/// <summary>"From 10×: 80 / 20 / 0" while it's being edited.</summary>
public sealed partial class SplitEdit : ObservableObject
{
    private readonly Action _changed;

    public SplitEdit(SpinSplit s, Action changed)
    {
        _changed = changed;
        _fromText = s.FromMultiplier.ToString("0.##", CultureInfo.CurrentCulture);
        _first = s.First.ToString("0.##", CultureInfo.CurrentCulture);
        _second = s.Second.ToString("0.##", CultureInfo.CurrentCulture);
        _third = s.Third.ToString("0.##", CultureInfo.CurrentCulture);
    }

    [ObservableProperty] private string _fromText;
    [ObservableProperty] private string _first;
    [ObservableProperty] private string _second;
    [ObservableProperty] private string _third;

    private static double Number(string text) =>
        double.TryParse(text.Trim().TrimEnd('%', 'x', 'X', '×').Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    public double From => Number(FromText);

    partial void OnFromTextChanged(string value) => _changed();

    public string? Validate()
    {
        if (From < 2) return "a shared pool starts from 2× or more.";
        double sum = Number(First) + Number(Second) + Number(Third);
        if (Math.Abs(sum - 100) > 0.5) return $"the shares from {Spins.Multiplier(From)} add up to {sum:0.#}%, not 100%.";
        return null;
    }

    public SpinSplit ToSplit() => new() { FromMultiplier = From, First = Number(First), Second = Number(Second), Third = Number(Third) };
}

/// <summary>
/// What a batch of files holds, before it's saved: games (new, already in, more complete than before), hands (new, already
/// in), files that weren't poker files, the screen names and dates found, and how dollars become the app's currency.
/// </summary>
public sealed partial class SpinImportDialogViewModel : DialogViewModel
{
    public SpinImportDialogViewModel(Services.Poker.SpinImportBatch batch, GambleData data)
    {
        Batch = batch;
        var lines = new List<SpinImportLine>();
        static string N(int n) => n.ToString("#,0", CultureInfo.CurrentCulture);
        if (batch.Summaries.Count > 0 || batch.SummaryFiles > 0)
        {
            lines.Add(new SpinImportLine("Games", $"{N(batch.NewGames)} new", batch.NewGames > 0 ? 1 : 0,
                string.Join(" · ", new[]
                {
                    batch.KnownGames > 0 ? $"{N(batch.KnownGames)} already in (skipped)" : "",
                    batch.BetterGames > 0 ? $"{N(batch.BetterGames)} already in, now with the final places (updated)" : "",
                    $"from {N(batch.SummaryFiles)} summar{(batch.SummaryFiles == 1 ? "y" : "ies")}"
                }.Where(s => s.Length > 0))));
        }
        if (batch.Hands.Count > 0 || batch.HandFiles > 0)
        {
            lines.Add(new SpinImportLine("Hands", $"{N(batch.NewHands)} new", batch.NewHands > 0 ? 1 : 0,
                string.Join(" · ", new[]
                {
                    $"{N(batch.HandTournaments)} tournament{(batch.HandTournaments == 1 ? "" : "s")}",
                    batch.KnownHands > 0 ? $"{N(batch.KnownHands)} already in (skipped)" : "",
                    batch.HandsWithoutGame > 0 ? $"{N(batch.HandsWithoutGame)} of a tournament whose summary isn't in yet — kept, and joined to the game when its summary comes" : ""
                }.Where(s => s.Length > 0))));
        }
        if (batch.RepeatsInBatch > 0)
            lines.Add(new SpinImportLine("Repeats", N(batch.RepeatsInBatch), 0, "the same tournament or hand more than once in these files — counted once"));
        if (batch.NotSpins > 0)
            lines.Add(new SpinImportLine("Left out", N(batch.NotSpins), 0, "tournaments that aren't a Spin & Go (or play money, freerolls) — only Spin & Go for now"));
        if (batch.StillRunning > 0)
            lines.Add(new SpinImportLine("Still playing", N(batch.StillRunning), 0, "summaries saved while you were still in the game — left out; bring them in again once they've ended"));
        if (batch.Unfinished > 0)
            lines.Add(new SpinImportLine("Being played", N(batch.Unfinished), 0, "a hand the site was still writing — it comes with the next pull"));
        if (batch.CashHands > 0)
            lines.Add(new SpinImportLine("Cash games", N(batch.CashHands), 0, "hands from cash tables — not read yet"));
        if (batch.Unread.Count > 0)
            lines.Add(new SpinImportLine("Other files", N(batch.Unread.Count), 0, string.Join(", ", batch.Unread.Take(4)) + (batch.Unread.Count > 4 ? "…" : "")));
        if (batch.Failed.Count > 0)
            lines.Add(new SpinImportLine("Couldn't open", N(batch.Failed.Count), -1, string.Join(" · ", batch.Failed.Take(3))));
        Lines = lines;
        Heroes = batch.Heroes.Count > 0 ? string.Join(", ", batch.Heroes) : "";
        Dates = batch.From is { } f && batch.To is { } t
            ? f.Date == t.Date ? $"{f:ddd d MMM yyyy}, {f:HH:mm}–{t:HH:mm} on your clock" : $"{f:d MMM yyyy} – {t:d MMM yyyy} (times on your clock)"
            : "";
        var other = batch.Currencies.Where(c => !c.Equals(data.Currency, StringComparison.OrdinalIgnoreCase)).ToList();
        Money = other.Count > 0
            ? $"The games are in {string.Join(", ", other)}. Spin & Go shows them in {string.Join(", ", other)}; Gamble's totals, the monthly limit and Money get them in {data.Currency}, with each day's rate (fetched once; kept for offline use)."
            : "";
        Sessions = batch.NewGames > 0 ? "Games less than 30 minutes apart become one session; a game played while a session you logged by hand was on goes into it, and a game you logged by hand that's in these files is replaced by the file's version." : "";
    }

    public Services.Poker.SpinImportBatch Batch { get; }
    public override double DialogWidth => 620;
    public IReadOnlyList<SpinImportLine> Lines { get; }
    public string Heroes { get; }
    public string Dates { get; }
    public string Money { get; }
    public string Sessions { get; }
    public bool HasHeroes => Heroes.Length > 0;
    public bool HasDates => Dates.Length > 0;
    public bool HasMoney => Money.Length > 0;
    public bool HasSessions => Sessions.Length > 0;
    public bool CanImport => Batch.HasNew;
    public string Heading => Batch.HasNew ? "Bring in these files?" : "Nothing new in these files";
    public string ImportLabel => Batch.HasNew ? "Bring them in" : "Nothing to add";

    [RelayCommand(CanExecute = nameof(CanImport))]
    private void Import() => Close(true);
}

/// <summary>
/// Spin &amp; Go → the folders Pull reads: one for tournament summaries, one for hand histories (subfolders count; either
/// kind of file is read from either folder). PokerStars' own folders can be found on this PC.
/// </summary>
public sealed partial class SpinFoldersDialogViewModel : DialogViewModel
{
    public SpinFoldersDialogViewModel(string summaries, string hands, bool pullOnOpen, DateTime? lastPull, int known)
    {
        _summaryFolder = summaries;
        _handFolder = hands;
        _pullOnOpen = pullOnOpen;
        Status = lastPull is { } at
            ? $"Last pulled {Core.Format.FriendlyDay(at).ToLowerInvariant()} at {at:HH:mm} · {known:#,0} file{(known == 1 ? "" : "s")} read so far"
            : known > 0 ? $"{known:#,0} file{(known == 1 ? "" : "s")} read so far" : "Nothing pulled yet";
    }

    public override double DialogWidth => 640;
    public string Status { get; }
    /// <summary>Pull right after saving.</summary>
    public bool PullNow { get; private set; }

    [ObservableProperty] private string _summaryFolder;
    [ObservableProperty] private string _handFolder;
    [ObservableProperty] private bool _pullOnOpen;
    [ObservableProperty] private string _findText = "";

    [RelayCommand]
    private void BrowseSummaries()
    {
        if (Pick("Tournament summaries", SummaryFolder) is { } f) SummaryFolder = f;
    }

    [RelayCommand]
    private void BrowseHands()
    {
        if (Pick("Hand histories", HandFolder) is { } f) HandFolder = f;
    }

    private static string? Pick(string title, string start)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = $"The folder with your {title.ToLowerInvariant()}" };
        if (start.Length > 0 && System.IO.Directory.Exists(start)) dialog.InitialDirectory = start;
        return dialog.ShowDialog() == true && dialog.FolderName.Length > 0 ? dialog.FolderName : null;
    }

    [RelayCommand]
    private void Find()
    {
        var (summaries, hands) = Services.Poker.SpinImportService.FindPokerStarsFolders();
        if (summaries.Length > 0) SummaryFolder = summaries;
        if (hands.Length > 0) HandFolder = hands;
        FindText = summaries.Length + hands.Length == 0
            ? "No PokerStars folders on this PC. In the PokerStars client: Settings → Playing History → Hand History, switch on saving hand histories and tournament summaries; the folder is shown there."
            : $"Found {(summaries.Length > 0 && hands.Length > 0 ? "both" : summaries.Length > 0 ? "the summaries" : "the hand histories")} — check them and save.";
    }

    private bool Valid(string folder) => folder.Trim().Length == 0 || System.IO.Directory.Exists(folder.Trim());
    public bool CanSave => Valid(SummaryFolder) && Valid(HandFolder);
    public string Problem => CanSave ? "" : "That folder doesn't exist on this PC.";

    partial void OnSummaryFolderChanged(string value) { OnPropertyChanged(nameof(CanSave)); OnPropertyChanged(nameof(Problem)); }
    partial void OnHandFolderChanged(string value) { OnPropertyChanged(nameof(CanSave)); OnPropertyChanged(nameof(Problem)); }

    [RelayCommand]
    private void Save()
    {
        if (!CanSave) return;
        Close(true);
    }

    [RelayCommand]
    private void SaveAndPull()
    {
        if (!CanSave || SummaryFolder.Trim().Length + HandFolder.Trim().Length == 0) return;
        PullNow = true;
        Close(true);
    }
}

/// <summary>A line of the import summary: what, how many, more about it.</summary>
public sealed record SpinImportLine(string Label, string Value, int Tone, string Detail)
{
    public bool IsGood => Tone > 0;
    public bool IsBad => Tone < 0;
}
