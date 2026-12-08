using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// An issuer (you) or a client for Invoicing (2.0.0). The values are copied back only on Save; returns true when saved.
/// Bulgarian ЕИК / ЕГН numbers and IBANs are checked as you type (a hint, never a stop).
/// </summary>
public sealed partial class InvoicePartyDialogViewModel : DialogViewModel
{
    private readonly InvoiceParty _party;
    private readonly DialogService? _dialogs;
    private readonly DataStore? _store;

    public InvoicePartyDialogViewModel(InvoiceParty party, bool isNew, DialogService? dialogs = null, DataStore? store = null)
    {
        _party = party;
        _dialogs = dialogs;
        _store = store;
        IsNew = isNew;
        _name = party.Name;
        _companyId = party.CompanyId;
        _vatId = party.VatId;
        _address = party.Address;
        _person = party.Person;
        _email = party.Email;
        _phone = party.Phone;
        _iban = party.Iban;
        _bic = party.Bic;
        _bank = party.Bank;
        _notes = party.Notes;
        _logo = party.Logo;
        _currency = party.Currency;
        _language = party.Language;
        _paymentDaysText = party.PaymentDays > 0 ? party.PaymentDays.ToString(CultureInfo.InvariantCulture) : "";
        _numberPrefix = party.NumberPrefix;
        _numberDigitsText = party.NumberDigits.ToString(CultureInfo.InvariantCulture);
        _numberStartText = party.NumberStart.ToString(CultureInfo.InvariantCulture);
        _proformaPrefix = party.ProformaPrefix;
        _vatText = party.VatText;
        _vatNote = party.VatNote;
        _place = party.Place;
    }

    public bool IsNew { get; }
    public bool IsIssuer => _party.IsIssuer;
    public bool IsClient => !_party.IsIssuer;
    public bool CanPickContact => IsClient && _dialogs != null && _store != null;
    public string Heading => (IsNew, IsIssuer) switch
    {
        (true, true) => "Your details",
        (true, false) => "New client",
        (false, true) => "Issuer",
        _ => "Client"
    };
    public string Intro => IsIssuer
        ? "As they're printed on your invoices. You can have more than one issuer — your company and yourself, say."
        : "As they're printed on the invoices you make for them.";
    public override double DialogWidth => 820;
    public override bool CloseOnBackdrop => false;

    public static IReadOnlyList<string> CurrencyList { get; } = ["EUR", "BGN", "USD", "GBP", "CHF", "RON", "PLN", "CZK", "HUF", "SEK", "NOK", "DKK", "TRY", "JPY", "CAD", "AUD"];

    /// <summary>Common reasons for charging no VAT. Suggestions only: which one applies is for you (or your accountant) to say.</summary>
    public static IReadOnlyList<string> VatNotes { get; } =
    [
        "чл. 113, ал. 9 от ЗДДС",
        "чл. 21, ал. 2 от ЗДДС",
        "чл. 53, ал. 1 от ЗДДС",
        "чл. 28 от ЗДДС",
        "Reverse charge: Article 196 of Directive 2006/112/EC",
        "Not registered for VAT"
    ];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _name;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(CompanyIdHint))] private string _companyId;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(VatIdHint))] private string _vatId;
    [ObservableProperty] private string _address;
    [ObservableProperty] private string _person;
    [ObservableProperty] private string _email;
    [ObservableProperty] private string _phone;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(IbanHint))] private string _iban;
    [ObservableProperty] private string _bic;
    [ObservableProperty] private string _bank;
    [ObservableProperty] private string _notes;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasLogo))] private byte[]? _logo;
    [ObservableProperty] private string _currency;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBulgarian), nameof(IsEnglish), nameof(IsBoth), nameof(IsIssuerDefault))]
    private string _language;
    [ObservableProperty] private string _paymentDaysText;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(NumberExample))] private string _numberPrefix;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(NumberExample))] private string _numberDigitsText;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(NumberExample))] private string _numberStartText;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(NumberExample))] private string _proformaPrefix;
    [ObservableProperty] private string _vatText;
    [ObservableProperty] private string _vatNote;
    [ObservableProperty] private string _place;

    public bool HasLogo => Logo is { Length: > 0 };
    public bool IsBulgarian => Language == "bg";
    public bool IsEnglish => Language == "en";
    public bool IsBoth => Language == "both";
    /// <summary>A client without a language of its own gets the issuer's.</summary>
    public bool IsIssuerDefault => Language.Length == 0;

    public string CompanyIdHint => IdHint(CompanyId);
    public string VatIdHint => VatId.Trim().StartsWith("BG", StringComparison.OrdinalIgnoreCase) ? IdHint(VatId) : "";
    public string IbanHint => IbanCheck.Check(Iban) == false ? "The IBAN's check digits don't match — a typo somewhere?" : "";

    private static string IdHint(string id) => BgIds.Check(id) == false ? "If it's a Bulgarian ЕИК or ЕГН, its check digit doesn't match." : "";

    private int Digits => int.TryParse(NumberDigitsText.Trim(), out var d) ? Math.Clamp(d, 1, 18) : 10;
    private long Start => long.TryParse(NumberStartText.Trim(), out var s) && s > 0 ? s : 1;

    public string NumberExample
    {
        get
        {
            var probe = new InvoiceParty { NumberPrefix = NumberPrefix, ProformaPrefix = ProformaPrefix, NumberDigits = Digits, NumberStart = Start };
            return $"Invoices: {InvoiceNumbers.Format(probe, InvoiceKind.Invoice, Start)} · Proformas: {InvoiceNumbers.Format(probe, InvoiceKind.Proforma, 1)}";
        }
    }

    [RelayCommand] private void SetLanguage(string? key) => Language = key is "en" or "bg" or "both" ? key : "";

    [RelayCommand]
    private async Task ChooseLogo()
    {
        if (await PictureGallery.PickAsync(600, false, "Invoicing") is { } bytes) Logo = bytes;
    }

    [RelayCommand] private void RemoveLogo() => Logo = null;

    /// <summary>A client's details from Contacts: the company (or the name), the person, the first email and phone, the address.</summary>
    [RelayCommand]
    private async Task FromContact()
    {
        if (_dialogs == null || _store == null) return;
        var contacts = await _store.RunAsync(db => db.Contacts.ToList());
        if (contacts.Count == 0) return;
        static string Full(Contact c) => $"{c.FirstName} {c.LastName}".Trim();
        var options = contacts.OrderBy(c => c.Company.Trim().Length > 0 ? c.Company : Full(c), StringComparer.CurrentCultureIgnoreCase)
            .Select(c => new PickOption(c.Company.Trim().Length > 0 ? c.Company.Trim() : Full(c), c.Company.Trim().Length > 0 ? Full(c) : First(c.Emails), Glyphs.Contact, c))
            .ToList();
        if (await _dialogs.ShowAsync(new PickDialogViewModel("From your contacts", "Their details are copied in — change them here as you like.", options, "Search contacts"))
            is not PickOption { Value: Contact contact }) return;
        Name = contact.Company.Trim().Length > 0 ? contact.Company.Trim() : Full(contact);
        if (contact.Company.Trim().Length > 0 && Full(contact).Length > 0) Person = Full(contact);
        if (First(contact.Emails) is { Length: > 0 } email) Email = email;
        if (First(contact.Phones) is { Length: > 0 } phone) Phone = phone;
        if (contact.Address.Trim().Length > 0) Address = contact.Address.Trim();
    }

    private static string First(string? list) =>
        (list ?? "").Split(['\n', '\r', ',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";

    private bool CanSave() => Name.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        _party.Name = Name.Trim();
        _party.CompanyId = CompanyId.Trim();
        _party.VatId = VatId.Trim();
        _party.Address = Address.Trim();
        _party.Person = Person.Trim();
        _party.Email = Email.Trim();
        _party.Phone = Phone.Trim();
        _party.Iban = Iban.Trim();
        _party.Bic = Bic.Trim();
        _party.Bank = Bank.Trim();
        _party.Notes = Notes.Trim();
        _party.Logo = Logo;
        _party.Currency = Currency.Trim().ToUpperInvariant();
        _party.Language = Language;
        _party.PaymentDays = int.TryParse(PaymentDaysText.Trim(), out var days) ? Math.Clamp(days, 0, 3650) : 0;
        _party.NumberPrefix = NumberPrefix.Trim();
        _party.NumberDigits = Digits;
        _party.NumberStart = Start;
        _party.ProformaPrefix = ProformaPrefix.Trim();
        _party.VatText = VatText.Trim().Length > 0 ? VatText.Trim().TrimEnd('%').Trim() : "0";
        _party.VatNote = VatNote.Trim();
        _party.Place = Place.Trim();
        _party.Touch();
        Close(true);
    }
}
