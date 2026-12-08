using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>2.0.0 Licences &amp; keys: a computer a key is on (this one said).</summary>
public sealed record LicenseComputerRow(string Name, bool IsThis)
{
    public string Text => IsThis ? Name + " — this computer" : Name;
}

/// <summary>
/// 2.0.0 Licences &amp; keys (Tools, after Software): software and game keys — yours, to redeem (a bundle's, a gift's) and
/// given away; each with its key (hidden until shown; copied, it clears by itself), the account, the store and the version,
/// the computers it may be on and is on, when it was bought and for how much (an expense in Money), when it ends or renews
/// with a reminder, and the program in Software or the game in Games it's for.
/// </summary>
public sealed partial class LicensesViewModel : PageViewModel
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private List<LicenseKey> _all = [];
    private Dictionary<int, string> _programs = [];
    private Dictionary<int, string> _games = [];
    private int _paidReads;

    public LicensesViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
    }

    private static Ledger Ledger => App.Services.GetRequiredService<Ledger>();

    public override string Title => "Licences & keys";

    public ObservableCollection<LicenseKey> Keys { get; } = [];
    public ObservableCollection<LicenseComputerRow> Computers { get; } = [];
    [ObservableProperty] private LicenseKey? _selected;
    /// <summary>The list on the side: yours, to redeem, or given away.</summary>
    [ObservableProperty] private LicenseState _show;
    [ObservableProperty] private string _search = "";
    /// <summary>The open key's key, shown (it hides again on another key).</summary>
    [ObservableProperty] private bool _keyShown;
    [ObservableProperty] private string _newComputer = "";

    public bool HasAny => _all.Count > 0;
    public bool HasSelection => Selected != null;
    public bool ShowPickHint => HasAny && Selected == null;
    public bool IsListEmpty => HasAny && Keys.Count == 0;
    public string EmptyListText => Search.Trim().Length > 0 ? "None of these match." : Show switch
    {
        LicenseState.ToRedeem => "None to redeem — a bundle's extra keys or a gift's go here, until they're used or given away.",
        LicenseState.GivenAway => "None given away.",
        _ => "None of yours yet."
    };

    public int MineCount => _all.Count(k => k.State == LicenseState.InUse);
    public int RedeemCount => _all.Count(k => k.State == LicenseState.ToRedeem);
    public int GivenCount => _all.Count(k => k.State == LicenseState.GivenAway);

    /// <summary>"8 keys · 3 to redeem · 1 coming up".</summary>
    public string Caption
    {
        get
        {
            if (_all.Count == 0) return "None yet";
            int redeem = _all.Count(k => k.State == LicenseState.ToRedeem), soon = _all.Count(k => k.IsSoon);
            return string.Join(" · ", new[]
            {
                _all.Count == 1 ? "1 key" : $"{_all.Count} keys",
                redeem > 0 ? $"{redeem} to redeem" : "",
                soon > 0 ? $"{soon} coming up" : ""
            }.Where(s => s.Length > 0));
        }
    }

    // ----- the open key -----
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _endText = "";
    /// <summary>Its day is near or past: said in the warning colour.</summary>
    [ObservableProperty] private bool _endIsWarning;
    [ObservableProperty] private string _boughtText = "";
    /// <summary>What Money says it cost: "39.99 € — in Money" (with its day, "39.99 € · 12/03/2026 — in Money", when that isn't the day it was bought).</summary>
    [ObservableProperty] private string _paidText = "";
    [ObservableProperty] private string _seatsCaption = "";
    [ObservableProperty] private string _overSeatsText = "";
    [ObservableProperty] private string _programName = "";
    [ObservableProperty] private string _gameName = "";

    public bool HasEnd => EndText.Length > 0;
    public bool HasBought => BoughtText.Length > 0 || PaidText.Length > 0;
    public bool HasPaid => PaidText.Length > 0;
    public bool IsOverSeats => OverSeatsText.Length > 0;
    public bool HasProgram => ProgramName.Length > 0;
    public bool HasGame => GameName.Length > 0;
    public bool HasLinks => HasProgram || HasGame;
    public bool IsMine => Selected?.State == LicenseState.InUse;
    public bool IsToRedeem => Selected?.State == LicenseState.ToRedeem;
    public bool IsGiven => Selected?.State == LicenseState.GivenAway;
    /// <summary>The computers card: for one in use, or one that's on any.</summary>
    public bool ShowComputers => Selected is { } k && (k.State == LicenseState.InUse || k.SeatsUsed > 0);
    public bool CanAddThisComputer => Selected is { State: LicenseState.InUse } k && !k.IsOn(SoftwareService.ThisComputer);
    public string ThisComputerTip => "Add " + SoftwareService.ThisComputer;
    public string ShownKey => Selected is not { } k ? "" : KeyShown ? k.Key.Trim() : k.MaskedKey;

    partial void OnEndTextChanged(string value) => OnPropertyChanged(nameof(HasEnd));
    partial void OnBoughtTextChanged(string value) => OnPropertyChanged(nameof(HasBought));
    partial void OnPaidTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasPaid));
        OnPropertyChanged(nameof(HasBought));
    }
    partial void OnOverSeatsTextChanged(string value) => OnPropertyChanged(nameof(IsOverSeats));
    partial void OnProgramNameChanged(string value) => RaiseLinks();
    partial void OnGameNameChanged(string value) => RaiseLinks();
    private void RaiseLinks()
    {
        OnPropertyChanged(nameof(HasProgram));
        OnPropertyChanged(nameof(HasGame));
        OnPropertyChanged(nameof(HasLinks));
    }
    partial void OnKeyShownChanged(bool value) => OnPropertyChanged(nameof(ShownKey));

    partial void OnSelectedChanged(LicenseKey? oldValue, LicenseKey? newValue)
    {
        if (oldValue != null) oldValue.IsOpen = false;
        if (newValue != null) newValue.IsOpen = true;
        KeyShown = false;
        NewComputer = "";
        Build();
    }

    partial void OnShowChanged(LicenseState value)
    {
        Fill();
        Selected = Keys.FirstOrDefault();
    }

    partial void OnSearchChanged(string value)
    {
        Fill();
        if (Selected == null || !Keys.Contains(Selected)) Selected = Keys.FirstOrDefault();
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await LoadAsync();
        switch (parameter)
        {
            case int id when _all.FirstOrDefault(k => k.Id == id) is { } key:
                OpenKey(key);
                break;
            case "redeem":
                Search = "";
                Show = LicenseState.ToRedeem;
                break;
            case "new-key":
                await New();
                break;
            // from a program in Software: a key for it
            case string s when s.StartsWith("new-key:", StringComparison.Ordinal) && int.TryParse(s[8..], out var programId):
                await NewAsync(LicenseState.InUse, programId);
                break;
        }
    }

    public override async Task<bool> RefreshInPlaceAsync()
    {
        await LoadAsync();
        return true;
    }

    /// <summary>Ctrl+N: a new key (in the list that's open: yours, or to redeem).</summary>
    public override void OnNewShortcut() => _ = New();

    public override bool OnEscape()
    {
        if (KeyShown)
        {
            KeyShown = false;
            return true;
        }
        if (Selected == null) return false;
        Selected = null;
        return true;
    }

    public async Task LoadAsync()
    {
        var keep = Selected?.Id;
        var (keys, programs, games) = await _store.RunAsync(db => (db.LicenseKeys.ToList(),
            db.SoftwareItems.Where(s => s.Kind == SoftwareKind.Program).Select(s => new { s.Id, s.Name }).ToList(),
            db.Games.Select(g => new { g.Id, g.Title }).ToList()));
        _all = keys;
        _programs = programs.ToDictionary(p => p.Id, p => p.Name);
        _games = games.ToDictionary(g => g.Id, g => g.Title);
        foreach (var k in _all) Work(k);
        Fill();
        var pick = Keys.FirstOrDefault(k => k.Id == keep) ?? Keys.FirstOrDefault();
        if (ReferenceEquals(pick, Selected)) Build();
        else Selected = pick;
    }

    /// <summary>A key: its list, and it open.</summary>
    private void OpenKey(LicenseKey key)
    {
        if (Search.Length > 0 && !Matches(key, Search.Trim())) Search = "";
        // its list (a key just added or moved is in it now)
        if (Show != key.State) Show = key.State;
        else Fill();
        Selected = Keys.FirstOrDefault(k => k.Id == key.Id) ?? key;
    }

    /// <summary>The side's line and marks.</summary>
    private static void Work(LicenseKey k)
    {
        var today = DateTime.Today;
        k.SideText = LicenseMath.SideText(k, today);
        k.IsSoon = LicenseMath.IsSoon(k, today);
        k.HasWarning = LicenseMath.IsPast(k, today) || (k.State == LicenseState.InUse && k.IsOverSeats);
    }

    private static bool Matches(LicenseKey k, string q)
    {
        bool In(string s) => s.Contains(q, StringComparison.CurrentCultureIgnoreCase);
        if (In(k.Name) || In(k.Store) || In(k.Account) || In(k.Version) || In(k.From) || In(k.GivenTo) || In(k.Notes) || In(k.InstalledOn)) return true;
        // a key pasted in: which one is it?
        var typed = LicenseMath.Normalize(q);
        return typed.Length >= 5 && LicenseMath.Normalize(k.Key).Contains(typed, StringComparison.Ordinal);
    }

    /// <summary>The side's list: the keys in the list that's open (and that match), in its order.</summary>
    private void Fill()
    {
        var today = DateTime.Today;
        var q = Search.Trim();
        var list = _all.Where(k => k.State == Show && (q.Length == 0 || Matches(k, q)));
        var byName = StringComparer.CurrentCultureIgnoreCase;
        list = Show switch
        {
            // the nearest day to redeem by first
            LicenseState.ToRedeem => list.OrderBy(k => LicenseMath.NextEnd(k, today) ?? DateTime.MaxValue).ThenBy(k => k.DisplayName, byName),
            LicenseState.GivenAway => list.OrderByDescending(k => k.GivenOn ?? DateTime.MinValue).ThenBy(k => k.DisplayName, byName),
            _ => list.OrderBy(k => k.DisplayName, byName)
        };
        Keys.Clear();
        foreach (var k in list) Keys.Add(k);
        RaiseList();
    }

    private void RaiseList()
    {
        foreach (var n in new[] { nameof(HasAny), nameof(Caption), nameof(ShowPickHint), nameof(IsListEmpty), nameof(EmptyListText),
                     nameof(MineCount), nameof(RedeemCount), nameof(GivenCount) })
            OnPropertyChanged(n);
    }

    /// <summary>The open key: its line, its day, what it cost, its computers and links.</summary>
    private void Build()
    {
        var k = Selected;
        var today = DateTime.Today;
        Computers.Clear();
        if (k == null)
        {
            Subtitle = EndText = BoughtText = PaidText = SeatsCaption = OverSeatsText = ProgramName = GameName = "";
            EndIsWarning = false;
        }
        else
        {
            Subtitle = string.Join(" · ", new[]
            {
                LicenseKey.KindName(k.Kind),
                k.Version.Length > 0 ? "version " + k.Version : "",
                k.Store,
                k.State == LicenseState.ToRedeem ? "to redeem" + (k.From.Length > 0 ? " · from " + k.From : "") : ""
            }.Where(s => s.Length > 0));
            EndText = LicenseMath.EndText(k, today);
            // past, or near and lost then (one that renews by itself is only said)
            EndIsWarning = k.State != LicenseState.GivenAway && (LicenseMath.IsPast(k, today) || (LicenseMath.IsSoon(k, today) && !(k.State == LicenseState.InUse && k.Renews)));
            BoughtText = k.BoughtOn is { } on
                ? "Bought on " + Format.Date(on) + (k.Price is { } p && k.MoneyEntryId == null ? " for " + LicenseMath.Cash(p, k.Currency) : "")
                : k.Price is { } price && k.MoneyEntryId == null ? LicenseMath.Cash(price, k.Currency) : "";
            var here = SoftwareService.ThisComputer;
            foreach (var c in k.Installs) Computers.Add(new LicenseComputerRow(c, string.Equals(c, here, StringComparison.OrdinalIgnoreCase)));
            SeatsCaption = k.Seats > 0 ? $"For {k.Seats} computer{(k.Seats == 1 ? "" : "s")} — on {(k.SeatsUsed == 0 ? "none yet" : k.SeatsUsed.ToString())}"
                : k.SeatsUsed == 0 ? "Not on any computer yet" : k.SeatsUsed == 1 ? "On 1 computer" : $"On {k.SeatsUsed} computers";
            OverSeatsText = k.IsOverSeats ? $"On {k.SeatsUsed} computers — it's for {k.Seats}" : "";
            ProgramName = k.SoftwareItemId is int pid && _programs.TryGetValue(pid, out var pn) ? pn : "";
            GameName = k.GameId is int gid && _games.TryGetValue(gid, out var gn) ? gn : "";
            PaidText = "";
        }
        foreach (var n in new[] { nameof(HasSelection), nameof(ShowPickHint), nameof(IsMine), nameof(IsToRedeem), nameof(IsGiven), nameof(ShowComputers),
                     nameof(CanAddThisComputer), nameof(ShownKey) })
            OnPropertyChanged(n);
        _ = LoadPaidAsync();
    }

    /// <summary>What Money says it cost (Money hidden, or the entry gone: nothing).</summary>
    private async Task LoadPaidAsync()
    {
        var version = ++_paidReads;
        if (Selected?.MoneyEntryId is not int id) return;
        var entry = await Ledger.EntryAsync(id);
        if (version != _paidReads) return;
        var amount = entry != null ? Amounts.Exact(entry.Amount, _settings.Current.Currency) : "";
        PaidText = entry == null ? "" : Selected?.BoughtOn?.Date == entry.Date.Date ? $"{amount} — in Money" : $"{amount} · {Format.Date(entry.Date)} — in Money";
    }

    // ----- keys -----

    /// <summary>The programs in Software and the games in Games, by name, to pick the one a key is for.</summary>
    private (List<LicenseLinkChoice> Programs, List<LicenseLinkChoice> Games) Links()
    {
        var byName = StringComparer.CurrentCultureIgnoreCase;
        return (_programs.Where(p => p.Value.Trim().Length > 0).OrderBy(p => p.Value, byName).Select(p => new LicenseLinkChoice(p.Key, p.Value)).ToList(),
            _games.Where(g => g.Value.Trim().Length > 0).OrderBy(g => g.Value, byName).Select(g => new LicenseLinkChoice(g.Key, g.Value)).ToList());
    }

    [RelayCommand]
    public Task New() => NewAsync(Show == LicenseState.ToRedeem ? LicenseState.ToRedeem : LicenseState.InUse, null);

    [RelayCommand]
    private Task NewToRedeem() => NewAsync(LicenseState.ToRedeem, null);

    [RelayCommand]
    private void SetShow(LicenseState state) => Show = state;

    private async Task NewAsync(LicenseState state, int? programId)
    {
        var money = await Ledger.LoadAsync();
        var (programs, games) = Links();
        var dialog = new LicenseDialogViewModel(null, state, programs, games, _all, money, null, _settings.Current.Currency);
        // from a program in Software: its name and version, and it linked
        if (programId is int pid && dialog.Programs.FirstOrDefault(p => p.Id == pid) is { } program)
        {
            dialog.Name = program.Name;
            dialog.Program = program;
            dialog.Version = (await _store.RunAsync(db => db.SoftwareItems.Where(s => s.Id == pid).Select(s => s.Version).FirstOrDefault())) ?? "";
        }
        if (await _dialogs.ShowAsync(dialog) is not "save") return;
        var k = new LicenseKey();
        dialog.ApplyTo(k);
        MoneyEntry? added = null;
        if (dialog.AddToMoney && dialog.CanAddToMoney)
        {
            added = await Ledger.AddAsync(dialog.MoneyDraft(money));
            k.MoneyEntryId = added.Id;
        }
        await _store.AddAsync(k);
        _all.Add(k);
        Work(k);
        OpenKey(k);
        RaiseList();
        _toasts.Show(added != null ? $"{k.DisplayName} — kept, and added in Money" : $"{k.DisplayName} — kept", ToastKind.Success, "Undo", async () =>
        {
            await _store.DeleteForGoodAsync(k);
            // the expense it added is taken back (it was only just made)
            if (added != null) await _store.DeleteForGoodAsync(added);
            await LoadAsync();
        }, durationMs: 6000);
    }

    [RelayCommand]
    private async Task Edit(LicenseKey? k)
    {
        k ??= Selected;
        if (k == null) return;
        var money = await Ledger.LoadAsync();
        MoneyEntry? paidBy = k.MoneyEntryId is int id ? await Ledger.EntryAsync(id) : null;
        var (programs, games) = Links();
        var dialog = new LicenseDialogViewModel(k, k.State, programs, games, _all, money, paidBy, _settings.Current.Currency);
        switch (await _dialogs.ShowAsync(dialog))
        {
            case "save":
                dialog.ApplyTo(k);
                if (dialog.AddToMoney && dialog.CanAddToMoney)
                    k.MoneyEntryId = (await Ledger.AddAsync(dialog.MoneyDraft(money))).Id;
                k.Touch();
                await _store.UpdateAsync(k);
                Work(k);
                OpenKey(k);
                Build();
                break;
            case "delete":
                await DeleteAsync(k);
                break;
            case "money":
                OpenMoney();
                break;
        }
    }

    [RelayCommand]
    private Task Delete(LicenseKey? k) => (k ?? Selected) is { } key ? DeleteAsync(key) : Task.CompletedTask;

    private async Task DeleteAsync(LicenseKey k)
    {
        var bin = await _store.BinAsync(k, db =>
        {
            db.Remove(k);
            db.SaveChanges();
        });
        _all.RemoveAll(x => x.Id == k.Id);
        var at = Keys.IndexOf(k);
        Fill();
        if (Selected == null || !Keys.Contains(Selected)) Selected = Keys.Count == 0 ? null : Keys[Math.Clamp(at, 0, Keys.Count - 1)];
        if (bin is { } entry)
            _toasts.Show(k.MoneyEntryId != null ? $"{k.DisplayName} deleted — Money keeps what it cost" : $"{k.DisplayName} deleted", ToastKind.Info, "Undo", async () =>
            {
                await _store.RestoreFromBinAsync(entry);
                await LoadAsync();
                if (_all.FirstOrDefault(x => x.Id == k.Id) is { } back) OpenKey(back);
            }, durationMs: 6000);
    }

    [RelayCommand]
    private void Open(LicenseKey? k)
    {
        if (k != null) Selected = k;
    }

    [RelayCommand]
    private void ToggleKey() => KeyShown = !KeyShown;

    /// <summary>The key to the clipboard — kept out of Windows' clipboard history, and cleared after a while.</summary>
    [RelayCommand]
    private void CopyKey(LicenseKey? k)
    {
        k ??= Selected;
        if (k is { HasKey: true }) SecureClipboard.Copy(k.Key.Trim(), sensitive: true, "Key copied — clears automatically");
    }

    [RelayCommand]
    private void CopyAccount()
    {
        if (Selected is { Account.Length: > 0 } k) SecureClipboard.Copy(k.Account, sensitive: false, "Copied");
    }

    /// <summary>A key to redeem, redeemed: with yours now (the list stays on the ones to redeem).</summary>
    [RelayCommand]
    private async Task Redeemed(LicenseKey? k)
    {
        k ??= Selected;
        if (k is not { State: LicenseState.ToRedeem }) return;
        await SetStateAsync(k, () =>
        {
            k.State = LicenseState.InUse;
            k.EndsOn = null;
            k.Renews = false;
        }, $"{k.DisplayName} — redeemed, with your keys now");
    }

    /// <summary>A key given away: to whom (if it's said), today.</summary>
    [RelayCommand]
    private async Task GiveAway(LicenseKey? k)
    {
        k ??= Selected;
        if (k == null || k.State == LicenseState.GivenAway) return;
        var to = await _dialogs.PromptAsync("Given away", $"Who did {k.DisplayName} go to? (It can stay unsaid.)", "", "A name", "Given away", allowEmpty: true);
        if (to == null) return;
        await SetStateAsync(k, () =>
        {
            k.State = LicenseState.GivenAway;
            k.GivenTo = to.Trim();
            k.GivenOn = DateTime.Today;
        }, $"{k.DisplayName} — given away" + (to.Trim().Length > 0 ? " to " + to.Trim() : ""));
    }

    /// <summary>A key given away, back: to redeem again.</summary>
    [RelayCommand]
    private async Task NotGiven(LicenseKey? k)
    {
        k ??= Selected;
        if (k is not { State: LicenseState.GivenAway }) return;
        await SetStateAsync(k, () =>
        {
            k.State = LicenseState.ToRedeem;
            k.GivenTo = "";
            k.GivenOn = null;
        }, $"{k.DisplayName} — back with the ones to redeem");
    }

    /// <summary>A key moved to another list (Undo puts it back as it was); the list stays, on the next one.</summary>
    private async Task SetStateAsync(LicenseKey k, Action change, string said)
    {
        var before = (k.State, k.EndsOn, k.Renews, k.GivenTo, k.GivenOn);
        var at = Keys.IndexOf(k);
        change();
        k.Touch();
        await _store.UpdateAsync(k);
        Work(k);
        Fill();
        if (Selected == null || !Keys.Contains(Selected)) Selected = Keys.Count == 0 ? null : Keys[Math.Clamp(at, 0, Keys.Count - 1)];
        _toasts.Show(said, ToastKind.Success, "Undo", async () =>
        {
            (k.State, k.EndsOn, k.Renews, k.GivenTo, k.GivenOn) = before;
            await _store.UpdateAsync(k);
            Work(k);
            OpenKey(k);
            RaiseList();
        }, durationMs: 6000);
    }

    // ----- computers -----

    [RelayCommand]
    private Task AddThisComputer() => AddComputerAsync(SoftwareService.ThisComputer);

    [RelayCommand]
    private async Task AddComputer()
    {
        var name = NewComputer.Trim();
        if (name.Length == 0) return;
        NewComputer = "";
        await AddComputerAsync(name);
    }

    private async Task AddComputerAsync(string name)
    {
        if (Selected is not { } k || k.IsOn(name)) return;
        k.InstalledOn = string.Join("\n", k.Installs.Append(name.Trim()));
        await SaveComputersAsync(k);
        if (k.IsOverSeats) _toasts.Show($"{k.DisplayName} is on {k.SeatsUsed} computers now — it's for {k.Seats}", ToastKind.Warning, durationMs: 6000);
    }

    [RelayCommand]
    private async Task RemoveComputer(LicenseComputerRow? row)
    {
        if (row == null || Selected is not { } k) return;
        k.InstalledOn = string.Join("\n", k.Installs.Where(c => !string.Equals(c, row.Name, StringComparison.OrdinalIgnoreCase)));
        await SaveComputersAsync(k);
    }

    private async Task SaveComputersAsync(LicenseKey k)
    {
        k.Touch();
        await _store.UpdateAsync(k);
        Work(k);
        RaiseList();
        if (ReferenceEquals(k, Selected)) Build();
    }

    // ----- elsewhere -----

    [RelayCommand]
    private void OpenMoney()
    {
        if (Selected?.MoneyEntryId is int id) _nav.NavigateTo("Money", new MoneyTarget("Entries", id));
    }

    [RelayCommand]
    private void OpenProgram()
    {
        if (Selected?.SoftwareItemId is int id) _nav.NavigateTo("Software", id);
    }

    [RelayCommand]
    private void OpenGame()
    {
        if (Selected?.GameId is int id) _nav.NavigateTo("Games", id);
    }
}
