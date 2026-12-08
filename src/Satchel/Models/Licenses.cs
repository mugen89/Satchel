using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

/// <summary>2.0.0 Licences &amp; keys: what a key is for.</summary>
public enum LicenseKind { Software = 0, Game = 1, Other = 2 }

/// <summary>2.0.0 Licences &amp; keys: where a key stands — yours (in use), still to redeem (a bundle's extra, a gift), or given away.</summary>
public enum LicenseState { InUse = 0, ToRedeem = 1, GivenAway = 2 }

/// <summary>
/// 2.0.0 Licences &amp; keys: a software or game key — the key itself, the account it's on, the store, the version, how many
/// computers it may be on and which ones it is on, when it was bought and for how much (and the Money entry that paid for
/// it), when it ends or renews (with a reminder), the program in Software or the game in Games it's for; a key not
/// redeemed yet with where it came from and the day to redeem it by; one given away with to whom and when.
/// </summary>
public partial class LicenseKey : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty] private LicenseKind _kind;
    [ObservableProperty] private LicenseState _state;
    /// <summary>The key, serial or licence text (a licence block can take several lines).</summary>
    [ObservableProperty][property: Encrypted] private string _key = "";
    /// <summary>The e-mail or user name it's registered to.</summary>
    [ObservableProperty][property: Encrypted] private string _account = "";
    /// <summary>Where it's from, or redeemed: a game store, the maker's site…</summary>
    [ObservableProperty][property: Encrypted] private string _store = "";
    [ObservableProperty][property: Encrypted] private string _version = "";
    /// <summary>How many computers it may be on (0: not said).</summary>
    [ObservableProperty] private int _seats;
    /// <summary>The computers it's on, a line each.</summary>
    [ObservableProperty][property: Encrypted] private string _installedOn = "";
    [ObservableProperty] private DateTime? _boughtOn;
    /// <summary>What it cost (null: not said) — Money's entry says it when there is one.</summary>
    [ObservableProperty] private decimal? _price;
    [ObservableProperty] private string _currency = "EUR";
    /// <summary>The expense in Money that paid for it (added from here).</summary>
    [ObservableProperty] private int? _moneyEntryId;
    /// <summary>When it ends or renews next — for a key not redeemed yet, the day to redeem it by.</summary>
    [ObservableProperty] private DateTime? _endsOn;
    /// <summary>It renews by itself (a subscription), every <see cref="RenewMonths"/> months from <see cref="EndsOn"/>.</summary>
    [ObservableProperty] private bool _renews;
    [ObservableProperty] private int _renewMonths = 12;
    /// <summary>Days before the end (or the renewal, or the day to redeem by) to be reminded; -1: no reminder.</summary>
    [ObservableProperty] private int _remindDays = 14;
    /// <summary>Where a key to redeem came from: a bundle, a gift…</summary>
    [ObservableProperty][property: Encrypted] private string _from = "";
    /// <summary>Given away: to whom, and when.</summary>
    [ObservableProperty][property: Encrypted] private string _givenTo = "";
    [ObservableProperty] private DateTime? _givenOn;
    /// <summary>The program in Software it's for.</summary>
    [ObservableProperty] private int? _softwareItemId;
    /// <summary>The game in Games it's for.</summary>
    [ObservableProperty] private int? _gameId;
    [ObservableProperty][property: Encrypted] private string _notes = "";
    [ObservableProperty] private string _color = "teal";

    // ----- worked out by the page (not saved) -----
    [ObservableProperty][property: NotMapped] private bool _isOpen;
    /// <summary>The side's line: the store and the computers, what's coming up, where it came from, to whom it went.</summary>
    [ObservableProperty][property: NotMapped] private string _sideText = "";
    /// <summary>Its end, renewal or day to redeem by is near.</summary>
    [ObservableProperty][property: NotMapped] private bool _isSoon;
    /// <summary>Ended, past its day to redeem by, or on more computers than it's for.</summary>
    [ObservableProperty][property: NotMapped] private bool _hasWarning;

    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "A key" : Name.Trim();
    [NotMapped] public string Glyph => GlyphOf(Kind);
    [NotMapped] public bool HasKey => Key.Trim().Length > 0;
    /// <summary>The key hidden but for its last four letters or digits: "•••• •••• 4F2K".</summary>
    [NotMapped] public string MaskedKey => Mask(Key);
    /// <summary>The computers it's on (each once).</summary>
    [NotMapped] public List<string> Installs => Lines(InstalledOn);
    [NotMapped] public int SeatsUsed => Installs.Count;
    [NotMapped] public bool IsOverSeats => Seats > 0 && SeatsUsed > Seats;
    /// <summary>"2 of 3 computers", "on 1 computer", "" (on none, and how many not said).</summary>
    [NotMapped] public string SeatsText => Seats > 0 ? $"{SeatsUsed} of {Seats} computer{(Seats == 1 ? "" : "s")}"
        : SeatsUsed == 0 ? "" : SeatsUsed == 1 ? "on 1 computer" : $"on {SeatsUsed} computers";

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnKindChanged(LicenseKind value) => OnPropertyChanged(nameof(Glyph));
    partial void OnKeyChanged(string value)
    {
        OnPropertyChanged(nameof(MaskedKey));
        OnPropertyChanged(nameof(HasKey));
    }
    partial void OnSeatsChanged(int value) => RaiseSeats();
    partial void OnInstalledOnChanged(string value) => RaiseSeats();
    private void RaiseSeats()
    {
        OnPropertyChanged(nameof(Installs));
        OnPropertyChanged(nameof(SeatsUsed));
        OnPropertyChanged(nameof(SeatsText));
        OnPropertyChanged(nameof(IsOverSeats));
    }

    /// <summary>Is <paramref name="computer"/> one of the computers it's on (case aside)?</summary>
    public bool IsOn(string computer) => Installs.Contains(computer.Trim(), StringComparer.OrdinalIgnoreCase);

    public static string KindName(LicenseKind kind) => kind switch
    {
        LicenseKind.Software => "Software",
        LicenseKind.Game => "Game",
        _ => "Other"
    };

    public static string GlyphOf(LicenseKind kind) => kind switch
    {
        LicenseKind.Software => Glyphs.Package,
        LicenseKind.Game => Glyphs.Game,
        _ => Glyphs.Key
    };

    /// <summary>"•••• •••• 4F2K" (the last four letters or digits); a short one all hidden; none: "".</summary>
    public static string Mask(string? key)
    {
        var k = (key ?? "").Trim();
        if (k.Length == 0) return "";
        var signs = k.Where(char.IsLetterOrDigit).ToList();
        return signs.Count <= 8 ? "•••• ••••" : "•••• •••• " + new string([.. signs.TakeLast(4)]);
    }

    /// <summary>Lines, each once (case aside), blanks left out.</summary>
    public static List<string> Lines(string? text) =>
        (text ?? "").Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
