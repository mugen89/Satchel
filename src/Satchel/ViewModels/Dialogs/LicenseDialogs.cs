using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>2.0.0 Licences &amp; keys: what a key is for, to pick.</summary>
public sealed partial class LicenseKindChoice(LicenseKind kind, bool isOn) : ObservableObject
{
    public LicenseKind Kind { get; } = kind;
    public string Name => LicenseKey.KindName(Kind);
    public string Glyph => LicenseKey.GlyphOf(Kind);
    [ObservableProperty] private bool _isOn = isOn;
}

/// <summary>2.0.0 Licences &amp; keys: a program in Software or a game in Games a key is for (none: Id null).</summary>
public sealed record LicenseLinkChoice(int? Id, string Name);

/// <summary>2.0.0 Licences &amp; keys: how often it renews.</summary>
public sealed record RenewChoice(int Months, string Label);

/// <summary>
/// 2.0.0 Licences &amp; keys: a key — what it's for, yours, to redeem or given away, the key (hidden until shown, for one
/// already kept), the account, the store and the version; for one in use the computers it may be on and is on, when it
/// was bought and for how much (and an expense in Money), when it ends or renews and the reminder; for one to redeem
/// where it came from and the day to redeem it by; for one given away to whom and when; the program in Software or the
/// game in Games; a colour and notes. The same key kept already is said once (Save again keeps both).
/// </summary>
public sealed partial class LicenseDialogViewModel : DialogViewModel
{
    private readonly List<LicenseKey> _others;
    private string _warnedFor = "";

    public LicenseDialogViewModel(LicenseKey? key, LicenseState state, IReadOnlyList<LicenseLinkChoice> programs, IReadOnlyList<LicenseLinkChoice> games,
        IEnumerable<LicenseKey> others, LedgerData? money, MoneyEntry? paidBy, string currency)
    {
        IsEdit = key != null;
        _others = others.Where(o => key == null || o.Id != key.Id).ToList();
        var kind = key?.Kind ?? LicenseKind.Software;
        Kinds = Enum.GetValues<LicenseKind>().Select(k => new LicenseKindChoice(k, k == kind)).ToList();
        _kind = kind;
        _state = key?.State ?? state;
        _name = key?.Name ?? "";
        _key = key?.Key ?? "";
        // a key already kept stays hidden until it's asked for
        _keyShown = key == null || !key.HasKey;
        _account = key?.Account ?? "";
        _store = key?.Store ?? "";
        _version = key?.Version ?? "";
        _seats = key?.Seats ?? 1;
        _installedOn = key?.InstalledOn ?? "";
        _boughtOn = key?.BoughtOn ?? (key == null ? DateTime.Today : null);
        _priceText = LicenseMath.Write(key?.Price);
        _currency = string.IsNullOrWhiteSpace(key?.Currency) ? currency : key.Currency;
        _endMode = key is not { State: LicenseState.InUse, EndsOn: not null } ? "none" : key.Renews ? "renews" : "ends";
        _endsOn = key?.EndsOn;
        Renewals = LicenseMath.RenewPeriods.Select(m => new RenewChoice(m, LicenseMath.EveryLabel(m))).ToList();
        _renew = Renewals.FirstOrDefault(r => r.Months == (key?.RenewMonths ?? 12)) ?? Renewals.First(r => r.Months == 12);
        _remind = key == null || key.RemindDays >= 0;
        _remindDays = key is { RemindDays: >= 0 } ? key.RemindDays : 14;
        _from = key?.From ?? "";
        _givenTo = key?.GivenTo ?? "";
        _givenOn = key?.GivenOn ?? DateTime.Today;
        Programs = [new LicenseLinkChoice(null, "None"), .. programs];
        _program = Programs.FirstOrDefault(p => p.Id == key?.SoftwareItemId) ?? Programs[0];
        Games = [new LicenseLinkChoice(null, "None"), .. games];
        _game = Games.FirstOrDefault(g => g.Id == key?.GameId) ?? Games[0];
        _notes = key?.Notes ?? "";
        _color = string.IsNullOrEmpty(key?.Color) ? "teal" : key.Color;
        PaidBy = paidBy;
        MoneyCurrency = money?.Currency ?? currency;
        PayAccounts = money?.OpenAccounts.ToList() ?? [];
        _payFrom = money?.DefaultAccount;
    }

    public bool IsEdit { get; }
    public string Heading => IsEdit ? "Key" : State == LicenseState.ToRedeem ? "A key to redeem" : "A new key";
    public override double DialogWidth => 580;
    public IReadOnlyList<LicenseKindChoice> Kinds { get; }
    public IReadOnlyList<RenewChoice> Renewals { get; }
    public IReadOnlyList<LicenseLinkChoice> Programs { get; }
    public IReadOnlyList<LicenseLinkChoice> Games { get; }
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public bool HasPrograms => Programs.Count > 1;
    public bool HasGames => Games.Count > 1;

    [ObservableProperty][NotifyPropertyChangedFor(nameof(ShowProgram), nameof(ShowGame), nameof(NamePlaceholder))] private LicenseKind _kind;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(IsMine), nameof(IsToRedeem), nameof(IsGiven), nameof(ShowEndDate), nameof(EndLabel), nameof(ShowRenew), nameof(ShowRemind), nameof(Heading))]
    private LicenseState _state;
    [ObservableProperty] private string _name;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(MaskedKey))] private string _key;
    [ObservableProperty] private bool _keyShown;
    [ObservableProperty] private string _account;
    [ObservableProperty] private string _store;
    [ObservableProperty] private string _version;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(SeatsLabel))] private int _seats;
    [ObservableProperty] private string _installedOn;
    [ObservableProperty] private DateTime? _boughtOn;
    [ObservableProperty] private string _priceText;
    [ObservableProperty] private string _currency;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(ShowEndDate), nameof(EndLabel), nameof(ShowRenew), nameof(ShowRemind))] private string _endMode;
    [ObservableProperty] private DateTime? _endsOn;
    [ObservableProperty] private RenewChoice _renew;
    [ObservableProperty] private bool _remind;
    [ObservableProperty] private int _remindDays;
    [ObservableProperty] private string _from;
    [ObservableProperty] private string _givenTo;
    [ObservableProperty] private DateTime? _givenOn;
    [ObservableProperty] private LicenseLinkChoice _program;
    [ObservableProperty] private LicenseLinkChoice _game;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private string _color;
    [ObservableProperty] private bool _addToMoney;
    [ObservableProperty] private MoneyAccount? _payFrom;
    [ObservableProperty] private string? _error;

    public bool IsMine => State == LicenseState.InUse;
    public bool IsToRedeem => State == LicenseState.ToRedeem;
    public bool IsGiven => State == LicenseState.GivenAway;
    public string MaskedKey => LicenseKey.Mask(Key);
    public string NamePlaceholder => Kind == LicenseKind.Game ? "The game" : Kind == LicenseKind.Software ? "The program, and its edition" : "What it unlocks";
    public bool ShowProgram => Kind == LicenseKind.Software && HasPrograms;
    public bool ShowGame => Kind == LicenseKind.Game && HasGames;
    public string SeatsLabel => Seats == 0 ? "any number (not said)" : Seats == 1 ? "1 computer" : $"{Seats} computers";
    /// <summary>A day for it: the end or the renewal (yours), the day to redeem by (to redeem).</summary>
    public bool ShowEndDate => IsToRedeem || (IsMine && EndMode != "none");
    public string EndLabel => IsToRedeem ? "Redeem it by (if it says)" : EndMode == "renews" ? "Renews next on" : "Ends on";
    public bool ShowRenew => IsMine && EndMode == "renews";
    public bool ShowRemind => ShowEndDate;

    /// <summary>The Money entry that paid for it: what it cost comes from there.</summary>
    public MoneyEntry? PaidBy { get; }
    public bool IsPaidInMoney => PaidBy != null;
    public bool ShowPrice => !IsPaidInMoney;
    public string MoneyCurrency { get; }
    public string PaidText => PaidBy is { } e ? $"{Amounts.Exact(e.Amount, MoneyCurrency)} · {Format.Date(e.Date)} — in Money" : "";
    public List<MoneyAccount> PayAccounts { get; }
    /// <summary>Money doesn't have it yet, and has an account to take it from.</summary>
    public bool CanAddToMoney => PaidBy == null && PayAccounts.Count > 0;

    partial void OnNameChanged(string value) => Error = null;
    partial void OnKeyChanged(string value) => Error = null;
    partial void OnPriceTextChanged(string value) => Error = null;
    partial void OnEndsOnChanged(DateTime? value) => Error = null;

    [RelayCommand]
    private void SetKind(LicenseKindChoice? choice)
    {
        if (choice == null) return;
        Kind = choice.Kind;
        foreach (var k in Kinds) k.IsOn = k.Kind == choice.Kind;
    }

    [RelayCommand] private void ShowKey() => KeyShown = true;
    [RelayCommand] private void FewerSeats() => Seats = Math.Max(0, Seats - 1);
    [RelayCommand] private void MoreSeats() => Seats = Math.Min(99, Seats + 1);
    [RelayCommand] private void FewerDays() => RemindDays = Math.Max(0, RemindDays - 1);
    [RelayCommand] private void MoreDays() => RemindDays = Math.Min(90, RemindDays + 1);

    [RelayCommand]
    private void AddThisComputer()
    {
        var here = SoftwareService.ThisComputer;
        if (LicenseKey.Lines(InstalledOn).Contains(here, StringComparer.OrdinalIgnoreCase)) return;
        InstalledOn = (InstalledOn.TrimEnd() + "\n" + here).Trim();
    }

    [RelayCommand]
    private void SetColor(string? color)
    {
        if (color != null) Color = color;
    }

    [RelayCommand]
    private void Save()
    {
        if (string.IsNullOrWhiteSpace(Name)) { Error = "What is it for? The program's or the game's name"; return; }
        if (ShowPrice && PriceText.Trim().Length > 0 && Amounts.Parse(PriceText) is null or < 0) { Error = "The price is a number, such as 39.99"; return; }
        if (AddToMoney && CanAddToMoney && Amounts.Parse(PriceText) is not > 0) { Error = "What did it cost? Money needs an amount"; return; }
        if (IsMine && EndMode != "none" && EndsOn == null) { Error = EndMode == "renews" ? "On which day does it renew next?" : "On which day does it end?"; return; }
        // the same key kept already: said once — Save again keeps both
        if (LicenseMath.SameKey(Key, _others) is { } same && _warnedFor != LicenseMath.Normalize(Key))
        {
            _warnedFor = LicenseMath.Normalize(Key);
            Error = $"That key is kept already, as {same.DisplayName} — Save again to keep it twice";
            return;
        }
        Close("save");
    }

    [RelayCommand] private void Delete() => Close("delete");
    [RelayCommand] private void OpenInMoney() => Close("money");

    public void ApplyTo(LicenseKey k)
    {
        k.Kind = Kind;
        k.State = State;
        k.Name = Name.Trim();
        k.Key = Key.Trim();
        k.Account = Account.Trim();
        k.Store = Store.Trim();
        k.Version = Version.Trim();
        k.Seats = Math.Clamp(Seats, 0, 99);
        k.InstalledOn = string.Join("\n", LicenseKey.Lines(InstalledOn));
        k.BoughtOn = BoughtOn?.Date;
        if (ShowPrice) k.Price = Amounts.Parse(PriceText) is { } p and > 0 ? p : null;
        k.Currency = Currency.Trim().Length > 0 ? Currency.Trim().ToUpperInvariant() : "EUR";
        switch (State)
        {
            case LicenseState.InUse:
                k.EndsOn = EndMode == "none" ? null : EndsOn?.Date;
                k.Renews = EndMode == "renews";
                break;
            case LicenseState.ToRedeem:
                k.EndsOn = EndsOn?.Date;
                k.Renews = false;
                break;
        }
        k.RenewMonths = Renew.Months;
        k.RemindDays = Remind ? Math.Clamp(RemindDays, 0, 90) : -1;
        k.From = From.Trim();
        if (State == LicenseState.GivenAway)
        {
            k.GivenTo = GivenTo.Trim();
            k.GivenOn = GivenOn?.Date ?? DateTime.Today;
        }
        else
        {
            k.GivenTo = "";
            k.GivenOn = null;
        }
        k.SoftwareItemId = Kind == LicenseKind.Software ? Program.Id : null;
        k.GameId = Kind == LicenseKind.Game ? Game.Id : null;
        k.Notes = Notes.Trim();
        k.Color = Color;
    }

    /// <summary>The expense Money gets ("Add it in Money"): on the day it was bought, from its store, under a fitting category.</summary>
    public EntryDraft MoneyDraft(LedgerData money) => new()
    {
        Date = (BoughtOn ?? DateTime.Today).Date,
        Amount = Amounts.Parse(PriceText) ?? 0,
        Direction = EntryDirection.Expense,
        AccountId = PayFrom?.Id ?? money.DefaultAccount?.Id,
        CategoryId = LicenseMath.CategoryFor(Kind, IsMine && EndMode == "renews", money.Categories),
        PayeeName = Store.Trim().Length > 0 ? Store.Trim() : null,
        Note = (Kind == LicenseKind.Game ? "A game key: " : "A licence: ") + Name.Trim()
    };
}
