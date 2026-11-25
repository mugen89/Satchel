using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// Opens Gamble at a section (search, the palette): "Poker", "Sports", "Slots", "Overview", "Limits", "Spins" — for Spin &amp; Go
/// also a view ("bankroll", "days"…) and a bankroll.
/// </summary>
public sealed record GambleTarget(string Section, int? EntryId = null, string? View = null, int? BankrollId = null);

/// <summary>One part of the Gamble tab, shown in the page's content area.</summary>
public abstract partial class GambleSection : ObservableObject
{
    protected GambleSection(GambleViewModel owner) => Owner = owner;

    public GambleViewModel Owner { get; }
    public abstract string Key { get; }
    public abstract string Title { get; }
    public abstract string Glyph { get; }
    public virtual string? Badge => null;

    [ObservableProperty] private bool _isSelected;

    public virtual void Refresh(GambleData data) { }

    /// <summary>Ctrl+N while this section is open.</summary>
    public virtual void OnNew() { }

    public void RaiseBadge() => OnPropertyChanged(nameof(Badge));
}

/// <summary>A poker or slots session that's running now (the side panel and the section show it with its clock).</summary>
public sealed partial class RunningSession(GambleEntry entry, GambleData data) : ObservableObject
{
    public GambleEntry Entry { get; } = entry;
    public bool IsSpins { get; } = data.IsSpinSession(entry);
    public string Glyph => IsSpins ? Glyphs.Lightning : GambleEntry.KindGlyph(Entry.Kind);
    public string Color => IsSpins ? "orange" : GambleEntry.KindColor(Entry.Kind);
    public string Title => IsSpins
        ? "Spin & Go" + (data.GameCount(Entry.Id) is > 0 and var n ? $" · {n} game{(n == 1 ? "" : "s")}" : "")
        : GambleEntry.KindName(Entry.Kind) + (Entry.Title.Length > 0 ? " · " + Entry.Title : "");
    public string Venue => Entry.Venue;
    public string InText => $"{data.Exact(Entry.Stake)} in" + (Entry.Details.TopUps.Count > 0 ? $" ({Entry.Details.TopUps.Count} top-up{(Entry.Details.TopUps.Count == 1 ? "" : "s")})" : "");
    public string ElapsedText
    {
        get
        {
            var t = DateTime.Now - Entry.Date;
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00} h" : $"{Math.Max(0, (int)t.TotalMinutes)} min";
        }
    }

    public void Tick() => OnPropertyChanged(nameof(ElapsedText));
}

/// <summary>
/// Gamble: poker sessions, sports bets and slots sessions — what went in, what came out, and how it adds up — with a monthly
/// loss limit, a reminder while a session runs, and breaks. Off by default (Settings → Sidebar &amp; online turns it on).
/// </summary>
public sealed partial class GambleViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly SessionService _session;
    private readonly DispatcherTimer _reload;
    private readonly DispatcherTimer _clock;
    private readonly Services.Poker.SpinImportService _import;
    private readonly LedgerLinks _links;
    private readonly Data.DataStore _store;
    private bool _loaded, _disposed, _ratesChecked, _handsChecked;

    public GambleViewModel(INavigator nav, GambleService gamble, DialogService dialogs, ToastService toasts, SettingsService settings, SessionService session,
        Services.Poker.SpinImportService import, LedgerLinks links, Data.DataStore store)
    {
        _nav = nav;
        _import = import;
        _links = links;
        _store = store;
        Service = gamble;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _session = session;
        Overview = new GambleOverviewViewModel(this);
        Poker = new GambleKindViewModel(this, GambleKind.Poker);
        SpinAndGo = new GambleSpinsViewModel(this);
        SpinAndGo.View = settings.Current.SpinView is { Length: > 0 } view && SpinAndGo.Views.Any(v => v.Value == view) ? view : "overview";
        Sports = new GambleKindViewModel(this, GambleKind.Sports);
        Slots = new GambleKindViewModel(this, GambleKind.Slots);
        Limits = new GambleLimitsViewModel(this);
        Sections = [Overview, Poker, SpinAndGo, Sports, Slots, Limits];
        _reload = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _reload.Tick += async (_, _) => { _reload.Stop(); await ReloadAsync(); };
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _clock.Tick += (_, _) =>
        {
            foreach (var r in Running) r.Tick();
            SpinAndGo.Tick();
        };
        Service.Changed += OnChanged;
    }

    public override string Title => "Gamble";
    public INavigator Navigator => _nav;
    public GambleService Service { get; }
    public DialogService Dialogs => _dialogs;
    public ToastService Toasts => _toasts;
    public SettingsService Settings => _settings;

    public GambleOverviewViewModel Overview { get; }
    public GambleKindViewModel Poker { get; }
    /// <summary>Spin &amp; Go: sessions of many short games, logged game by game.</summary>
    public GambleSpinsViewModel SpinAndGo { get; }
    public GambleKindViewModel Sports { get; }
    public GambleKindViewModel Slots { get; }
    public GambleLimitsViewModel Limits { get; }
    public IReadOnlyList<GambleSection> Sections { get; }

    public ObservableCollection<RunningSession> Running { get; } = [];

    [ObservableProperty] private GambleSection? _current;
    [ObservableProperty] private GambleData? _data;
    [ObservableProperty] private string _monthNetText = "";
    [ObservableProperty] private bool _isMonthUp;
    [ObservableProperty] private bool _isMonthDown;
    [ObservableProperty] private string _limitText = "";
    [ObservableProperty] private double _limitUse;
    [ObservableProperty] private int _limitLevel;
    [ObservableProperty] private bool _hasLimit;
    [ObservableProperty] private bool _isOnBreak;
    [ObservableProperty] private string _breakText = "";

    public string Currency => _settings.Current.Currency;
    public bool HasRunning => Running.Count > 0;

    partial void OnCurrentChanged(GambleSection? oldValue, GambleSection? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue == null) return;
        newValue.IsSelected = true;
        _settings.Current.GambleSection = newValue.Key;
        if (Data != null) newValue.Refresh(Data);
    }

    public override object? ReloadParameter => Current == null ? null : new GambleTarget(Current.Key);

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded)
        {
            await ReloadAsync();
            _loaded = true;
        }
        switch (parameter)
        {
            case GambleTarget t:
                Show(t.Section);
                if (t.BankrollId is int bk) SpinAndGo.Bankroll = bk;
                if (t.View is { Length: > 0 } view) SpinAndGo.View = view;
                if (t.EntryId is int id && Data?.All.FirstOrDefault(e => e.Id == id) is { } entry) await EditAsync(entry);
                break;
            case "bet": Show("Sports"); await AddBetAsync(); break;
            case "spins-start": await StartSpinsAsync(); break;
            case "spins-log": Show("Spins"); await OpenSpinSessionAsync(null); break;
            case "spins-import": Show("Spins"); SpinAndGo.ImportFilesCommand.Execute(null); break;
            case "spins-pull": Show("Spins"); await PullSpinFilesAsync(); break;
            case "spins-rivals": Show("Spins"); SpinAndGo.View = "rivals"; break;
            case "spins-bankroll": Show("Spins"); SpinAndGo.View = "bankroll"; break;
            case "spins-days": Show("Spins"); SpinAndGo.View = "days"; break;
            case "spins-streaks": Show("Spins"); SpinAndGo.View = "streaks"; break;
            case "spins-bucket": Show("Spins"); SpinAndGo.View = "bucket"; break;
            case "spins-headsup": Show("Spins"); SpinAndGo.View = "headsup"; break;
            case "spins-cards": Show("Spins"); SpinAndGo.View = "cards"; break;
            case "spins-withdraw": Show("Spins"); await AddMoveAsync(null, BankrollMoveKind.Withdrawal); break;
            case "spins-deposit": Show("Spins"); await AddMoveAsync(null, BankrollMoveKind.Deposit); break;
            case "poker": Show("Poker"); await LogSessionAsync(GambleKind.Poker); break;
            case "slots": Show("Slots"); await LogSessionAsync(GambleKind.Slots); break;
            case string key when Sections.Any(s => s.Key == key): Show(key); break;
            default:
                if (Current == null) Show(_settings.Current.GambleSection);
                break;
        }
    }

    public override void OnNewShortcut()
    {
        if (IsOnBreak) return;
        if (Current is GambleKindViewModel or GambleSpinsViewModel) Current.OnNew();
        else _ = AddBetAsync();
    }

    public void Show(string key) => Current = Sections.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)) ?? Overview;

    [RelayCommand] private void SelectSection(string? key) => Show(key ?? "Overview");

    private void OnChanged()
    {
        if (_disposed) return;
        _reload.Stop();
        _reload.Start();
    }

    public async Task ReloadAsync()
    {
        var data = await Service.LoadAsync();
        if (_disposed) return;
        Data = data;
        IsOnBreak = Service.IsOnBreak;
        BreakText = Service.Settings.BreakUntil is { } until ? $"until {Format.DateAndTime(until)}" : "";
        var net = data.NetThisMonth;
        MonthNetText = data.Signed(net);
        IsMonthUp = net > 0;
        IsMonthDown = net < 0;
        HasLimit = data.LimitUse != null;
        LimitUse = Math.Min(1, data.LimitUse ?? 0);
        LimitLevel = data.LimitUse is >= 1 ? 2 : data.LimitUse is >= 0.75 ? 1 : 0;
        LimitText = data.Settings.MonthlyLossLimit is { } limit
            ? (net < 0 ? $"{data.Money(-net)} of {data.Money(limit)} lost this month" : $"Limit {data.Money(limit)} a month — nothing lost")
            : "";
        Running.Clear();
        foreach (var e in data.Open().Where(e => e.Status == GambleStatus.Running).OrderBy(e => e.Date)) Running.Add(new RunningSession(e, data));
        OnPropertyChanged(nameof(HasRunning));
        if (Running.Count > 0) _clock.Start(); else _clock.Stop();
        if (Current == null) Show(_settings.Current.GambleSection);
        else Current.Refresh(data);
        foreach (var s in Sections) s.RaiseBadge();
        // Hands worked out by an older version get the newer counts (from their stored text), once, in the background.
        if (!_handsChecked && data.HandSets.Any(h => h.Summary.Version < Services.Poker.HandSetSummary.CurrentVersion))
        {
            _handsChecked = true;
            var ids = data.HandSets.Where(h => h.Summary.Version < Services.Poker.HandSetSummary.CurrentVersion).Select(h => h.Id).ToList();
            _ = UpgradeHandsAsync(ids);
        }
        // Sessions in dollars saved while offline get their rate once it can be fetched.
        if (!_ratesChecked && data.All.Any(e => e.Details.GamesCurrency.Length > 0 && e.Details.FxRate == null))
        {
            _ratesChecked = true;
            _ = Service.FixMissingRatesAsync();
        }
    }

    // ----- Spin & Go files -----

    private bool _pulling;
    /// <summary>The "no exchange rate yet" note was shown (once a run is enough).</summary>
    private bool _rateNoted;

    /// <summary>
    /// The files in the folders set up for Spin &amp; Go that are new or changed since the last read (a hand-history file
    /// the client is still writing counts as changed): read and saved in one go, no preview. Without folders, the folder
    /// setup opens. <paramref name="quiet"/>: no note when nothing's new (the pull when the page opens).
    /// </summary>
    public async Task PullSpinFilesAsync(bool quiet = false, int? onlyBankroll = null)
    {
        if (_pulling || await ReadyAsync() is not { } data) return;
        // folders set the 1.4.8 way go into a bankroll first
        if (await Service.AdoptLegacyFoldersAsync())
        {
            await ReloadAsync();
            if (Data is not { } fresh) return;
            data = fresh;
        }
        // Each bankroll pulls its own folders (only open ones, or the one asked for).
        var targets = data.Bankrolls.Where(b => (onlyBankroll == null ? !b.IsClosed : b.Id == onlyBankroll) && b.Folders().Count > 0).ToList();
        if (targets.Count == 0)
        {
            if (!quiet) await EditSpinFoldersAsync();
            return;
        }
        _pulling = true;
        SpinAndGo.IsImporting = true;
        try
        {
            int files = 0, seenAll = 0, unfinished = 0;
            var parts = new List<string>();
            int games = 0, updated = 0, replaced = 0, hands = 0;
            var currencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var where = new List<string>();
            bool ratesMissing = false;
            string rateCurrency = "";
            foreach (var b in targets)
            {
                var (fresh, seen) = await _import.FreshFilesAsync(b.Folders());
                seenAll += seen;
                var pulledAt = DateTime.Now;
                b.LastPull = pulledAt;
                SpinAndGo.PulledAt = pulledAt;
                await Service.SetLastPullAsync(b.Id, pulledAt);
                if (fresh.Count > 0)
                {
                    var batch = await _import.ReadAsync(fresh);
                    var r = await _import.ImportAsync(batch, b.Id);
                    files += fresh.Count;
                    unfinished += batch.Unfinished;
                    games += r.GamesAdded;
                    updated += r.GamesUpdated;
                    replaced += r.GamesReplaced;
                    hands += r.HandsAdded;
                    if (r.GamesAdded + r.GamesUpdated + r.HandsAdded > 0) where.Add(b.DisplayName);
                    foreach (var c in batch.Currencies) currencies.Add(c);
                    if (r.RatesMissing) { ratesMissing = true; rateCurrency = r.Currency; }
                }
            }
            if (games > 0) parts.Add($"{games} game{(games == 1 ? "" : "s")}");
            if (updated > 0) parts.Add($"{updated} updated");
            if (replaced > 0) parts.Add($"{replaced} logged by hand replaced");
            if (hands > 0) parts.Add($"{hands} hand{(hands == 1 ? "" : "s")}");
            if (files == 0)
            {
                if (!quiet) _toasts.Info($"Nothing new in the folders ({seenAll} file{(seenAll == 1 ? "" : "s")} checked)");
                return;
            }
            var text = parts.Count > 0 ? $"Pulled in {string.Join(" · ", parts)} from {files} new file{(files == 1 ? "" : "s")}" + (targets.Count > 1 && where.Count > 0 ? " · " + string.Join(", ", where) : "")
                : $"{files} new file{(files == 1 ? "" : "s")} read — nothing new in them";
            if (unfinished > 0) text += $" · {unfinished} hand{(unfinished == 1 ? "" : "s")} still being played (next pull)";
            if (parts.Count > 0 || !quiet) _toasts.Success(text);
            if (ratesMissing && !_rateNoted && (_rateNoted = true))
                _toasts.Show($"No exchange rate yet ({string.Join(", ", currencies)} → {rateCurrency}): Gamble's totals count the games 1:1 until Satchel can fetch one.",
                    ToastKind.Warning, durationMs: 9000, title: "Exchange rate");
        }
        catch (Exception ex)
        {
            App.Log("Spin & Go pull", ex);
            _toasts.Error("The pull stopped: " + ex.Message);
        }
        finally
        {
            _pulling = false;
            SpinAndGo.IsImporting = false;
            SpinAndGo.RefreshPullText();
        }
    }

    private async Task UpgradeHandsAsync(IReadOnlyCollection<int> ids)
    {
        try
        {
            if (await _import.UpgradeHandSetsAsync(ids, Service.NotifyChanged) > 0) Service.NotifyChanged();
        }
        catch (Exception ex)
        {
            App.Log("Spin & Go hands (working them out again)", ex);
        }
    }

    /// <summary>Spin &amp; Go → the folders Pull reads: each bankroll has its own (its dialog). With none yet, a new bankroll.</summary>
    public async Task EditSpinFoldersAsync()
    {
        if (await ReadyAsync() is not { } data) return;
        if (!data.Bankrolls.Any()) { await NewBankrollAsync(); return; }
        if (await PickBankrollAsync(data, "Folders of which bankroll?", "Each bankroll pulls from its own folders.", includeClosed: false) is { } b) await EditBankrollAsync(b);
    }

    // ----- bankrolls (1.4.9) -----

    /// <summary>
    /// The bankroll to act on: the one Spin &amp; Go shows, else the only open one, else one you pick (null = cancelled).
    /// </summary>
    public async Task<SpinBankroll?> PickBankrollAsync(GambleData data, string title, string? message = null, bool includeClosed = false)
    {
        if (data.BankrollById(SpinAndGo.Bankroll) is { } shown && (includeClosed || !shown.IsClosed)) return shown;
        var list = data.Bankrolls.Where(b => includeClosed || !b.IsClosed).ToList();
        if (list.Count == 0) return null;
        if (list.Count == 1) return list[0];
        var options = list.Select(b =>
        {
            var st = Services.Poker.SpinBankrolls.Of(data, b);
            var site = b.Site.Length > 0 && b.Site != b.DisplayName ? b.Site + " · " : "";
            return new PickOption(b.DisplayName, $"{site}{Amounts.Exact(st.Balance, st.Currency)} · {st.Games:#,0} games", Glyphs.Bank, b, b.Color);
        }).ToList();
        return await _dialogs.ShowAsync(new PickDialogViewModel(title, message, options)) is PickOption { Value: SpinBankroll picked } ? picked : null;
    }

    public async Task NewBankrollAsync()
    {
        if (await ReadyAsync() is not { } data) return;
        var sites = data.Bankrolls.Select(b => b.Site).Concat(["PokerStars", "GGPoker", "888poker", "partypoker", "Winamax", "iPoker"])
            .Where(x => x.Trim().Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        var vm = new SpinBankrollDialogViewModel(null, sites, data.SpinCurrency, 0, "");
        var result = await _dialogs.ShowAsync(vm);
        if (result is not (true or "pull")) return;
        var b = new SpinBankroll { SortOrder = data.Bankrolls.Count == 0 ? 0 : data.Bankrolls.Max(x => x.SortOrder) + 1 };
        vm.Apply(b);
        if (b.Name.Length == 0) b.Name = b.Site.Length > 0 ? b.Site : "My bankroll";
        await Service.AddBankrollAsync(b);
        SpinAndGo.Bankroll = b.Id;
        _toasts.Success($"Bankroll “{b.DisplayName}” made" + (b.Start != 0 ? $" with {Amounts.Exact(b.Start, data.BankrollCurrency(b))}" : ""));
        if (result is "pull") await PullSpinFilesAsync(onlyBankroll: b.Id);
    }

    public async Task EditBankrollAsync(SpinBankroll b)
    {
        if (await ReadyAsync() is not { } data) return;
        var state = Services.Poker.SpinBankrolls.Of(data, b);
        var sites = data.Bankrolls.Select(x => x.Site).Concat(["PokerStars", "GGPoker", "888poker", "partypoker", "Winamax", "iPoker"])
            .Where(x => x.Trim().Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        var vm = new SpinBankrollDialogViewModel(b, sites, data.BankrollCurrency(b), state.Games, Amounts.Exact(state.Balance, state.Currency));
        var result = await _dialogs.ShowAsync(vm);
        if (result is "delete") { await DeleteBankrollAsync(b); return; }
        if (result is not (true or "pull")) return;
        vm.Apply(b);
        if (b.Name.Length == 0) b.Name = b.Site.Length > 0 ? b.Site : "My bankroll";
        await Service.UpdateBankrollAsync(b);
        if (result is "pull") await PullSpinFilesAsync(onlyBankroll: b.Id);
        else _toasts.Success("Saved");
    }

    public async Task DeleteBankrollAsync(SpinBankroll b)
    {
        if (Data is not { } data) return;
        var state = Services.Poker.SpinBankrolls.Of(data, b);
        var others = data.Bankrolls.Where(x => x.Id != b.Id).ToList();
        var what = state.Games == 0 && state.Moves.Count == 0 ? "It has no games or money moves yet."
            : $"Its {state.Games:#,0} game{(state.Games == 1 ? "" : "s")} (with their hands) and {state.Moves.Count} deposit{(state.Moves.Count == 1 ? "" : "s")} and withdrawal{(state.Moves.Count == 1 ? "" : "s")} go with it.";
        if (state.Games > 0 && others.Count > 0)
        {
            var options = new List<PickOption> { new("Delete it with its games", what, Glyphs.Delete, "delete", "red") };
            options.AddRange(others.Select(o => new PickOption($"Move its games to {o.DisplayName}, then delete it", "Deposits and withdrawals are deleted with it", Glyphs.Move, o, o.Color)));
            var pick = await _dialogs.ShowAsync(new PickDialogViewModel($"Delete “{b.DisplayName}”?", null, options));
            if (pick is not PickOption chosen) return;
            if (chosen.Value is SpinBankroll target)
            {
                await Service.MoveSessionsAsync(b.Id, target.Id);
                var undoMove = await Service.DeleteBankrollAsync(b);
                if (SpinAndGo.Bankroll == b.Id) SpinAndGo.Bankroll = target.Id;
                _toasts.Success($"Its games are in {target.DisplayName} now; “{b.DisplayName}” is deleted");
                return;
            }
        }
        else if (!await _dialogs.ConfirmAsync($"Delete “{b.DisplayName}”?", what, "Delete", danger: true)) return;
        var undo = await Service.DeleteBankrollAsync(b);
        if (SpinAndGo.Bankroll == b.Id) SpinAndGo.Bankroll = 0;
        _toasts.Show($"Bankroll “{b.DisplayName}” deleted", ToastKind.Info, "Undo", async () => await undo(), durationMs: 8000);
    }

    public async Task ToggleClosedAsync(SpinBankroll b)
    {
        b.IsClosed = !b.IsClosed;
        b.ClosedAt = b.IsClosed ? DateTime.Now : null;
        await Service.UpdateBankrollAsync(b);
        if (b.IsClosed && SpinAndGo.Bankroll == b.Id) SpinAndGo.Bankroll = 0;
        _toasts.Success(b.IsClosed ? $"“{b.DisplayName}” is closed — its numbers stay (Show closed)" : $"“{b.DisplayName}” is open again");
    }

    /// <summary>Where Money keeps this bankroll's site's results ("" = no account of its own) and the accounts to pick from.</summary>
    private async Task<(string SiteAccount, List<MoneyAccountChoice> Accounts)> MoneyChoicesAsync(SpinBankroll b)
    {
        try
        {
            var links = await _links.GetSettingsAsync();
            var accounts = await _store.RunAsync(db => db.MoneyAccounts.ToList());
            accounts = accounts.Where(a => !a.IsArchived).OrderByDescending(a => a.IsDefault).ThenBy(a => a.SortOrder).ThenBy(a => a.Id).ToList();
            var siteKey = b.Site.Trim().ToLowerInvariant();
            var siteAccount = siteKey.Length > 0 && links.GambleSites.TryGetValue(siteKey, out var id) ? accounts.FirstOrDefault(a => a.Id == id)?.Name ?? "" : "";
            return (siteAccount, accounts.Select(a => new MoneyAccountChoice(a.Id, a.Name, Glyphs.Bank, a.Color)).ToList());
        }
        catch (Exception ex)
        {
            App.Log("Spin & Go → Money accounts", ex);
            return ("", []);
        }
    }

    /// <summary>A deposit, withdrawal, bonus or correction for a bankroll (null = the one shown, the only one, or one you pick).</summary>
    public async Task AddMoveAsync(SpinBankroll? b, BankrollMoveKind kind)
    {
        if (await ReadyAsync() is not { } data) return;
        if (!data.Bankrolls.Any()) { _toasts.Info("Make a bankroll first — it starts with an amount"); await NewBankrollAsync(); return; }
        b ??= await PickBankrollAsync(data, "Which bankroll?", null);
        if (b == null) return;
        var state = Services.Poker.SpinBankrolls.Of(data, b);
        var (siteAccount, accounts) = await MoneyChoicesAsync(b);
        var vm = new SpinMoveDialogViewModel(b, state.Currency, state.Balance, null, kind, accounts, siteAccount, Methods(data));
        if (await _dialogs.ShowAsync(vm) is not true) return;
        var move = new SpinBankrollMove();
        vm.Apply(move);
        await Service.AddMoveAsync(move);
        _toasts.Success($"{SpinBankrollMove.KindName(move.Kind)} saved · {b.DisplayName} {Amounts.Exact(state.Balance + move.Change, state.Currency)}");
    }

    public async Task EditMoveAsync(SpinBankrollMove m)
    {
        if (Data is not { } data || data.BankrollById(m.BankrollId) is not { } b) return;
        var state = Services.Poker.SpinBankrolls.Of(data, b);
        var (siteAccount, accounts) = await MoneyChoicesAsync(b);
        var vm = new SpinMoveDialogViewModel(b, state.Currency, state.Balance, m, m.Kind, accounts, siteAccount, Methods(data));
        var result = await _dialogs.ShowAsync(vm);
        if (result is "delete")
        {
            var undo = await Service.DeleteMoveAsync(m);
            _toasts.Show($"{SpinBankrollMove.KindName(m.Kind)} deleted", ToastKind.Info, "Undo", async () => await undo(), durationMs: 6000);
            return;
        }
        if (result is not true) return;
        vm.Apply(m);
        await Service.UpdateMoveAsync(m);
        _toasts.Success("Saved");
    }

    /// <summary>The site says the balance is X: a correction of the difference.</summary>
    public async Task SetBalanceAsync(SpinBankroll? b)
    {
        if (await ReadyAsync() is not { } data) return;
        b ??= await PickBankrollAsync(data, "Which bankroll?");
        if (b == null) return;
        var state = Services.Poker.SpinBankrolls.Of(data, b);
        var text = await _dialogs.PromptAsync("What does the site say?", $"Satchel works out {Amounts.Exact(state.Balance, state.Currency)} for {b.DisplayName}. Type the balance the site shows; the difference goes in as a correction (Money isn't changed).",
            Amounts.Edit(state.Balance), "0.00", "Set the balance");
        if (text == null) return;
        if (Amounts.Parse(text) is not { } balance || balance < 0) { _toasts.Warning("That isn't an amount"); return; }
        var diff = Math.Round(balance - state.Balance, 2);
        if (diff == 0) { _toasts.Info("That's what Satchel has — nothing to correct"); return; }
        await Service.AddMoveAsync(new SpinBankrollMove { BankrollId = b.Id, Kind = BankrollMoveKind.Adjustment, Amount = diff, Date = DateTime.Now, Note = "Set to the site's balance" });
        _toasts.Success($"Corrected by {Amounts.Signed(diff, state.Currency)} · {b.DisplayName} {Amounts.Exact(balance, state.Currency)}");
    }

    /// <summary>Ways money moved before (most used first), and the usual ones.</summary>
    private static List<string> Methods(GambleData data)
    {
        var used = data.Moves.Select(m => m.Method.Trim()).Where(m => m.Length > 0).GroupBy(m => m, StringComparer.CurrentCultureIgnoreCase)
            .OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
        foreach (var m in new[] { "Skrill", "Neteller", "Bank transfer", "Card", "PayPal", "Crypto", "Revolut", "Cash" })
            if (!used.Contains(m, StringComparer.CurrentCultureIgnoreCase)) used.Add(m);
        return used;
    }

    /// <summary>
    /// Tournament summaries and hand histories (files or folders): read, checked against what's already in, shown in a
    /// preview, then saved — duplicates skipped, more complete summaries updating their game.
    /// </summary>
    public async Task ImportSpinFilesAsync(string[] paths)
    {
        if (await ReadyAsync() is not { } data) return;
        Services.Poker.SpinImportBatch batch;
        try
        {
            batch = await _import.ReadAsync(paths);
            await _import.CheckAsync(batch);
        }
        catch (Exception ex)
        {
            App.Log("Spin & Go import (reading)", ex);
            _toasts.Error("Couldn't read those files: " + ex.Message);
            return;
        }
        if (batch.IsEmpty)
        {
            _toasts.Warning(batch.Files.Count == 0 ? "No .txt files there" : "No tournament summaries or hand histories in those files (PokerStars, in English, for now)");
            return;
        }
        // The bankroll: the one with the batch's screen name, the one shown, the only one, or one you pick.
        var bankroll = data.Bankrolls.FirstOrDefault(b => !b.IsClosed && batch.Heroes.Any(b.HasHero));
        if (bankroll == null && data.Bankrolls.Any())
        {
            bankroll = await PickBankrollAsync(data, "Into which bankroll?", "These files' screen name isn't in a bankroll yet; it will be in the one you pick.");
            if (bankroll == null) return;
        }
        var dialog = new SpinImportDialogViewModel(batch, data);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        try
        {
            var r = await _import.ImportAsync(batch, bankroll?.Id ?? 0);
            var parts = new List<string>();
            if (r.GamesAdded > 0) parts.Add($"{r.GamesAdded} game{(r.GamesAdded == 1 ? "" : "s")}");
            if (r.GamesUpdated > 0) parts.Add($"{r.GamesUpdated} updated");
            if (r.GamesReplaced > 0) parts.Add($"{r.GamesReplaced} logged by hand replaced");
            if (r.HandsAdded > 0) parts.Add($"{r.HandsAdded} hand{(r.HandsAdded == 1 ? "" : "s")}");
            var skipped = r.GamesSkipped + r.HandsSkipped;
            var text = parts.Count > 0 ? "Brought in " + string.Join(" · ", parts) : "Nothing new";
            if (skipped > 0) text += $" · {skipped} already in";
            if (data.Bankrolls.Count > 1 && data.BankrollById(r.BankrollId) is { } into) text += $" · into {into.DisplayName}";
            _toasts.Success(text);
            if (r.RatesMissing && !_rateNoted && (_rateNoted = true))
                _toasts.Show($"No exchange rate yet ({string.Join(", ", batch.Currencies)} → {r.Currency}): Gamble's totals count the games 1:1 until Satchel can fetch one (Online features, internet).",
                    ToastKind.Warning, durationMs: 12000, title: "Exchange rate");
            Show("Spins");
        }
        catch (Exception ex)
        {
            App.Log("Spin & Go import", ex);
            _toasts.Error("The import stopped: " + ex.Message);
        }
    }

    // ----- adding and changing -----

    [RelayCommand] private Task AddBet() => AddBetAsync();
    [RelayCommand] private Task LogPoker() => LogSessionAsync(GambleKind.Poker);
    [RelayCommand] private Task LogSlots() => LogSessionAsync(GambleKind.Slots);
    [RelayCommand] private Task StartPoker() => StartSessionAsync(GambleKind.Poker);
    [RelayCommand] private Task StartSlots() => StartSessionAsync(GambleKind.Slots);
    [RelayCommand] private Task StartSpins() => StartSpinsAsync();

    private async Task<GambleData?> ReadyAsync()
    {
        if (Data == null) await ReloadAsync();
        if (Service.IsOnBreak) { _toasts.Info("You're on a break " + BreakText); return null; }
        return Data;
    }

    public async Task AddBetAsync()
    {
        if (await ReadyAsync() is not { } data) return;
        var dialog = new BetDialogViewModel(data, null);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var bet = dialog.Apply();
        await Service.AddAsync(bet);
        Warn(bet);
        _toasts.Success(bet.IsOpen ? "Bet saved — settle it when the result is in" : "Bet saved");
    }

    public async Task LogSessionAsync(GambleKind kind)
    {
        if (await ReadyAsync() is not { } data) return;
        var dialog = new SessionDialogViewModel(data, kind, SessionMode.Log);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var session = dialog.Apply();
        await Service.AddAsync(session);
        Warn(session);
        _toasts.Success($"Session saved · {data.Signed(session.Profit)}");
    }

    public async Task StartSessionAsync(GambleKind kind)
    {
        if (await ReadyAsync() is not { } data) return;
        var dialog = new SessionDialogViewModel(data, kind, SessionMode.Start);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        await Service.StartAsync(dialog.Apply());
        Show(kind == GambleKind.Poker ? "Poker" : "Slots");
        var every = Service.Settings.RealityCheckMinutes;
        _toasts.Success(every > 0 ? $"Session started — a time check every {GambleData.Hours(TimeSpan.FromMinutes(every))}" : "Session started");
    }

    /// <summary>Opens a bet or a session to change it (or end it, if it's running).</summary>
    public async Task EditAsync(GambleEntry entry)
    {
        if (Data is not { } data) return;
        // Spin & Go with games (or playing now): the session with its games. One logged as amounts only keeps the plain dialog.
        if (data.IsSpinSession(entry) && (data.GameCount(entry.Id) > 0 || entry.Status == GambleStatus.Running))
        {
            await OpenSpinSessionAsync(entry);
            return;
        }
        object? result;
        if (entry.Kind == GambleKind.Sports)
        {
            var dialog = new BetDialogViewModel(data, entry);
            result = await _dialogs.ShowAsync(dialog);
            if (result is true) { dialog.Apply(); await Service.UpdateAsync(entry); return; }
        }
        else
        {
            var dialog = new SessionDialogViewModel(data, entry.Kind, SessionMode.Edit, entry);
            result = await _dialogs.ShowAsync(dialog);
            if (result is true) { dialog.Apply(); await Service.UpdateAsync(entry); return; }
        }
        if (result is "delete") await DeleteAsync(entry);
    }

    [RelayCommand] private Task Edit(GambleEntry? entry) => entry == null ? Task.CompletedTask : EditAsync(entry);

    [RelayCommand] private Task OpenRow(GambleRow? row) => row == null ? Task.CompletedTask : EditAsync(row.Entry);

    public async Task DeleteAsync(GambleEntry entry)
    {
        var undo = await Service.DeleteAsync([entry]);
        _toasts.Show(entry.Kind == GambleKind.Sports ? "Bet deleted" : "Session deleted", ToastKind.Info, "Undo", async () => await undo(), durationMs: 5000);
    }

    [RelayCommand] private Task DeleteRow(GambleRow? row) => row == null ? Task.CompletedTask : DeleteAsync(row.Entry);

    // ----- settling bets -----

    [RelayCommand] private Task Won(GambleRow? row) => SettleAsync(row, GambleStatus.Won);
    [RelayCommand] private Task Lost(GambleRow? row) => SettleAsync(row, GambleStatus.Lost);
    [RelayCommand] private Task Void(GambleRow? row) => SettleAsync(row, GambleStatus.Void);
    [RelayCommand] private Task HalfWon(GambleRow? row) => SettleAsync(row, GambleStatus.HalfWon);
    [RelayCommand] private Task HalfLost(GambleRow? row) => SettleAsync(row, GambleStatus.HalfLost);

    private async Task SettleAsync(GambleRow? row, GambleStatus status)
    {
        if (row?.Entry is not { } bet || Data is not { } data) return;
        await Service.SettleAsync(bet, status);
        var text = $"{GambleEntry.StatusName(status)} · {data.Signed(bet.Profit)}";
        _toasts.Show(text, status is GambleStatus.Won or GambleStatus.HalfWon ? ToastKind.Success : ToastKind.Info, "Undo", async () => await Service.SettleAsync(bet, GambleStatus.Pending));
        Warn(bet);
    }

    [RelayCommand]
    private async Task CashOut(GambleRow? row)
    {
        if (row?.Entry is not { } bet || Data is not { } data) return;
        var text = await _dialogs.PromptAsync("Cash out", $"How much did “{GambleData.Describe(bet)}” pay when you cashed it out? (Stake {data.Exact(bet.Stake)})", "", "0.00", "Save");
        if (text == null) return;
        if (Amounts.Parse(text) is not { } amount || amount < 0) { _toasts.Warning("That isn't an amount"); return; }
        await Service.SettleAsync(bet, GambleStatus.CashedOut, amount);
        _toasts.Success($"Cashed out · {data.Signed(bet.Profit)}");
    }

    // ----- live sessions -----

    [RelayCommand]
    private async Task TopUp(RunningSession? running)
    {
        if (running == null || Data is not { } data) return;
        var text = await _dialogs.PromptAsync(running.Entry.Kind == GambleKind.Poker ? "Rebuy or add-on" : "Top up", "How much more did you put in?", "", "0.00", "Add");
        if (text == null) return;
        if (Amounts.Parse(text) is not { } amount || amount <= 0) { _toasts.Warning("That isn't an amount"); return; }
        await Service.TopUpAsync(running.Entry, amount);
        _toasts.Success($"Added {data.Exact(amount)} · {data.Exact(running.Entry.Stake)} in now");
    }

    [RelayCommand]
    private async Task EndSession(RunningSession? running)
    {
        if (running == null || Data is not { } data) return;
        if (data.IsSpinSession(running.Entry) && data.GameCount(running.Entry.Id) > 0)
        {
            await EndSpinSessionAsync(running.Entry);
            return;
        }
        var dialog = new SessionDialogViewModel(data, running.Entry.Kind, SessionMode.End, running.Entry);
        if (await _dialogs.ShowAsync(dialog) is not true || dialog.Out is not { } cashOut) return;
        dialog.Apply();
        await Service.EndAsync(running.Entry, cashOut);
        Warn(running.Entry);
        _toasts.Success($"Session ended · {data.Signed(running.Entry.Profit)} in {GambleData.Hours(TimeSpan.FromMinutes(running.Entry.Minutes))}");
    }

    [RelayCommand]
    private async Task OpenRunning(RunningSession? running)
    {
        if (running == null) return;
        if (running.IsSpins)
        {
            Show("Spins");
            return;
        }
        Show(running.Entry.Kind == GambleKind.Poker ? "Poker" : "Slots");
        await EditAsync(running.Entry);
    }

    // ----- Spin & Go -----

    /// <summary>Starts a Spin &amp; Go session (site, tables and format as last time; change them on the session card).</summary>
    public async Task StartSpinsAsync()
    {
        if (await ReadyAsync() is not { } data) return;
        Show("Spins");
        if (data.All.Any(e => e.Status == GambleStatus.Running && data.IsSpinSession(e)))
        {
            _toasts.Info("A Spin & Go session is already running — log its games here");
            return;
        }
        var bankroll = data.Bankrolls.Any() ? await PickBankrollAsync(data, "Play from which bankroll?") : null;
        if (data.Bankrolls.Any() && bankroll == null) return;
        var last = data.All.FirstOrDefault(e => data.IsSpinSession(e) && (bankroll == null || e.BankrollId == bankroll.Id)) ?? data.All.FirstOrDefault(data.IsSpinSession);
        var entry = new GambleEntry { Kind = GambleKind.Poker, Venue = bankroll?.Site is { Length: > 0 } bs ? bs : last?.Venue ?? "", BankrollId = bankroll?.Id ?? 0 };
        entry.SetDetails(new GambleDetails
        {
            Format = last?.Details.Format is { Length: > 0 } f && Models.Spins.IsSpin(f) ? f : Models.Spins.Standard,
            Game = "No-limit Hold'em",
            Online = true,
            Tables = last?.Details.Tables is > 0 and { } t ? t : 1
        });
        await Service.StartAsync(entry);
        var every = Service.Settings.RealityCheckMinutes;
        _toasts.Success("Session started — log each game as it ends" + (every > 0 ? $" · a time check every {GambleData.Hours(TimeSpan.FromMinutes(every))}" : ""));
    }

    /// <summary>A game from the live logger, into the running session.</summary>
    public async Task LogLiveSpinAsync(PokerGame game)
    {
        if (SpinAndGo.Live?.Current is not { } session) return;
        game.Format = session.Details.Format is { Length: > 0 } f ? f : Models.Spins.Standard;
        // Typed in the site's currency (the one Spin & Go shows), when that isn't the app's.
        if (Data is { } d && !d.SpinCurrency.Equals(d.Currency, StringComparison.OrdinalIgnoreCase)) game.Currency = d.SpinCurrency;
        await Service.AddGameAsync(session, game);
        await SpinGoalChecksAsync(session);
    }

    /// <summary>Sessions already told they reached the stop-loss (once is enough).</summary>
    private readonly HashSet<int> _stopLossSaid = [];

    /// <summary>After each game: the stop-loss, the break reminder, and the day's / week's goal reached.</summary>
    private async Task SpinGoalChecksAsync(GambleEntry session)
    {
        var s = Service.Settings;
        if (s.SpinStopLoss is not > 0 && s.SpinBreakEvery is not > 0 && s.SpinGamesPerDay is not > 0 && s.SpinGamesPerWeek is not > 0) return;
        var (count, net, today, week) = await Service.SpinCountsAsync(session.Id);
        var currency = Service.Currency;
        if (s.SpinStopLoss is > 0 and { } stop && net <= -stop && _stopLossSaid.Add(session.Id))
        {
            _toasts.Show($"This session is {Amounts.Format(-net, currency)} down — your stop-loss is {Amounts.Format(stop, currency)}. Time to stop?", ToastKind.Warning,
                "End the session", () => { if (SpinAndGo.Live?.Current is { } live) _ = EndSpinSessionAsync(live); }, durationMs: 20000, title: "Stop-loss reached");
            return;
        }
        if (s.SpinBreakEvery is > 0 and { } every && count % every == 0)
            _toasts.Show($"{count} games in this session. A few minutes away from the tables keeps the next ones sharp.", ToastKind.Info, durationMs: 9000, title: "Time for a short break?");
        if (s.SpinGamesPerDay is > 0 and { } perDay && today == perDay)
            _toasts.Show($"{perDay} games today — that's the day's goal.", ToastKind.Success, durationMs: 6000);
        else if (s.SpinGamesPerWeek is > 0 and { } perWeek && week == perWeek)
            _toasts.Show($"{perWeek} games this week — that's the week's goal.", ToastKind.Success, durationMs: 6000);
    }

    /// <summary>Spin &amp; Go → Goals and pay tables.</summary>
    public async Task EditSpinSettingsAsync()
    {
        var sites = Data?.Used(GambleKind.Poker, e => Data.IsSpinSession(e) ? e.Venue : "", []) ?? [];
        var vm = new SpinSettingsDialogViewModel(Service.Settings, sites, Service.Currency);
        if (await _dialogs.ShowAsync(vm) is not true) return;
        vm.ApplyTo(Service.Settings);
        await Service.SaveSettingsAsync();
        if (Data != null) SpinAndGo.Refresh(Data);
        _toasts.Success("Saved");
    }

    public async Task DeleteSpinGameAsync(GambleEntry session, PokerGame game)
    {
        var undo = await Service.DeleteGamesAsync(session, [game]);
        _toasts.Show($"Game removed ({game.MultiplierText} · {game.PlaceText})", ToastKind.Info, "Undo", async () => await undo(), durationMs: 5000);
    }

    /// <summary>Ends the running Spin &amp; Go session: what came out is what its games paid.</summary>
    public async Task EndSpinSessionAsync(GambleEntry session)
    {
        if (Data is not { } data) return;
        int games = data.GameCount(session.Id);
        if (games == 0)
        {
            if (!await _dialogs.ConfirmAsync("End the session?", "No games were logged in it, so it ends with nothing in and nothing out.", "End it")) return;
            await Service.EndAsync(session, 0);
            return;
        }
        await Service.EndWithGamesAsync(session);
        Warn(session);
        _toasts.Success($"Session ended · {games} game{(games == 1 ? "" : "s")} · {data.Signed(session.Profit)} in {GambleData.Hours(TimeSpan.FromMinutes(session.Minutes))}");
    }

    /// <summary>
    /// A Spin &amp; Go session with its games: a new one to log game by game (null), or one to look through and fix. The running
    /// session lives on its card in Spin &amp; Go; <paramref name="force"/> opens it here anyway (to fix a prize or a game).
    /// </summary>
    public async Task OpenSpinSessionAsync(GambleEntry? session, bool force = false)
    {
        if (await ReadyAsync() is not { } data) return;
        if (session?.Status == GambleStatus.Running && !force)
        {
            Show("Spins");
            return;
        }
        SpinBankroll? bankroll = null;
        if (session == null && data.Bankrolls.Any())
        {
            bankroll = await PickBankrollAsync(data, "Log games into which bankroll?");
            if (bankroll == null) return;
        }
        var games = session == null ? [] : data.GamesOf(session.Id).Select(g => g.Copy()).ToList();
        var dialog = new SpinSessionDialogViewModel(data, session, games);
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete" && session != null)
        {
            await DeleteAsync(session);
            return;
        }
        if (result is not true) return;
        var entry = session ?? new GambleEntry { Kind = GambleKind.Poker, Status = GambleStatus.Finished, BankrollId = bankroll?.Id ?? 0 };
        dialog.Apply(entry);
        if (session == null) await Service.AddAsync(entry);
        else await Service.UpdateAsync(entry);
        await Service.SetGamesAsync(entry, dialog.ResultGames());
        Show("Spins");
        Warn(entry);
        _toasts.Success(session == null ? $"Session saved · {dialog.GameCount} games · {data.Signed(entry.Profit)}" : "Session saved");
    }

    /// <summary>After a loss: a word when this month's losses pass the limit you set.</summary>
    private void Warn(GambleEntry entry)
    {
        if (entry.Profit >= 0 || Service.Settings.MonthlyLossLimit is not > 0 || Service.Settings.MonthlyLossLimit is not { } limit || Data is not { } data) return;
        var lost = -(data.NetThisMonth + entry.Profit);
        if (lost >= limit)
            _toasts.Show($"This month's losses ({data.Money(lost)}) have reached the limit you set ({data.Money(limit)}). Maybe take a break?",
                ToastKind.Warning, "Take a break", () => Show("Limits"), durationMs: 10000, title: "Monthly limit");
    }

    // ----- the break -----

    [RelayCommand]
    private async Task EndBreak()
    {
        var ok = await _dialogs.ShowAsync(new VerifyPasswordDialogViewModel(_session, "End the break early?",
            "You chose this break to step away for a while. To end it early, type your master password."));
        if (ok is not true) return;
        await Service.EndBreakAsync();
        _toasts.Info("The break is over");
    }

    public void Dispose()
    {
        _disposed = true;
        _reload.Stop();
        _clock.Stop();
        Service.Changed -= OnChanged;
    }
}
