using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

// =====================================================================================================================
// 2.0.0: Invoicing — the invoices you make and send. (The File vault's "Invoices & bills" are the ones you receive.)
// =====================================================================================================================

public enum InvoicePartyRole { Issuer = 0, Client = 1 }

public enum InvoiceKind { Invoice = 0, Proforma = 1, CreditNote = 2, DebitNote = 3 }

public enum InvoiceStatus { Draft = 0, Issued = 1, Paid = 2, Cancelled = 3 }

/// <summary>
/// Someone on an invoice: an issuer (you, or a company of yours) or a client. Each invoice keeps its own copy of both
/// (<see cref="InvoiceContent.From"/> and <see cref="InvoiceContent.To"/>), so an address changed later doesn't change an
/// invoice that went out.
/// </summary>
public partial class InvoiceParty : Entity
{
    [ObservableProperty] private InvoicePartyRole _role;
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>The company's registration number (the ЕИК in Bulgaria; a person's ЕГН).</summary>
    [ObservableProperty][property: Encrypted] private string _companyId = "";
    /// <summary>The VAT number ("BG123456789"); "" = not registered for VAT.</summary>
    [ObservableProperty][property: Encrypted] private string _vatId = "";
    /// <summary>The address as printed (one or more lines).</summary>
    [ObservableProperty][property: Encrypted] private string _address = "";
    /// <summary>Who answers for it (the МОЛ in Bulgaria), or a contact person.</summary>
    [ObservableProperty][property: Encrypted] private string _person = "";
    [ObservableProperty][property: Encrypted] private string _email = "";
    [ObservableProperty][property: Encrypted] private string _phone = "";
    [ObservableProperty][property: Encrypted] private string _iban = "";
    [ObservableProperty][property: Encrypted] private string _bic = "";
    [ObservableProperty][property: Encrypted] private string _bank = "";
    /// <summary>Your own notes about them (never printed).</summary>
    [ObservableProperty][property: Encrypted] private string _notes = "";
    /// <summary>An issuer's logo (PNG), printed at the top.</summary>
    [ObservableProperty][property: Encrypted] private byte[]? _logo;
    /// <summary>For new invoices: the currency ("" = the issuer's, else EUR).</summary>
    [ObservableProperty] private string _currency = "";
    /// <summary>For new invoices: "en", "bg" or "both" ("" = the issuer's).</summary>
    [ObservableProperty] private string _language = "";
    /// <summary>For new invoices: days to pay (0 = the issuer's; an issuer's 0 = no due date).</summary>
    [ObservableProperty] private int _paymentDays;
    /// <summary>An issuer's numbering: "INV-" + 10 digits counting from 1 = INV-0000000001. Proformas count on their own.</summary>
    [ObservableProperty] private string _numberPrefix = "";
    [ObservableProperty] private int _numberDigits = 10;
    [ObservableProperty] private long _numberStart = 1;
    [ObservableProperty] private string _proformaPrefix = "PF";
    /// <summary>An issuer's VAT rate for new lines, in % ("20"; "0" when not registered for VAT).</summary>
    [ObservableProperty] private string _vatText = "20";
    /// <summary>An issuer's usual reason for charging no VAT (printed when a line has 0 %).</summary>
    [ObservableProperty] private string _vatNote = "";
    /// <summary>An issuer's town, printed as the place of issue.</summary>
    [ObservableProperty][property: Encrypted] private string _place = "";
    [ObservableProperty] private string _color = "teal";
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public bool IsIssuer => Role == InvoicePartyRole.Issuer;
    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? (IsIssuer ? "Unnamed issuer" : "Unnamed client") : Name.Trim();
    [NotMapped] public bool HasLogo => Logo is { Length: > 0 };
    [NotMapped] public string Glyph => IsIssuer ? Glyphs.Work : Glyphs.Contact;

    /// <summary>The line under the name in lists: the IDs and the first line of the address.</summary>
    [NotMapped]
    public string Line => string.Join(" · ", new[]
    {
        CompanyId.Trim(), VatId.Trim(), Address.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? ""
    }.Where(s => s.Length > 0));

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnLogoChanged(byte[]? value) => OnPropertyChanged(nameof(HasLogo));
    partial void OnRoleChanged(InvoicePartyRole value)
    {
        OnPropertyChanged(nameof(IsIssuer));
        OnPropertyChanged(nameof(Glyph));
    }

    /// <summary>What an invoice copies of them.</summary>
    public InvoicePartyInfo Info() => new()
    {
        Name = Name.Trim(), CompanyId = CompanyId.Trim(), VatId = VatId.Trim(), Address = Address.Trim(), Person = Person.Trim(),
        Email = Email.Trim(), Phone = Phone.Trim(), Iban = Iban.Trim(), Bic = Bic.Trim(), Bank = Bank.Trim()
    };
}

/// <summary>
/// An invoice, a proforma, or a credit or debit note. What's printed is one JSON document (<see cref="InvoiceContent"/>,
/// encrypted); the look (<see cref="InvoiceLook"/>) sits next to it. The client's name and the total are kept apart too,
/// for the list (also encrypted).
/// </summary>
public partial class Invoice : Entity
{
    [ObservableProperty] private InvoiceKind _kind;
    [ObservableProperty] private InvoiceStatus _status;
    /// <summary>The issuer and the client it was made for (0 = deleted since: the invoice keeps its copy of them).</summary>
    [ObservableProperty] private int _issuerId;
    [ObservableProperty] private int _clientId;
    [ObservableProperty][property: Encrypted] private string _number = "";
    [ObservableProperty] private DateTime _issuedOn = DateTime.Today;
    /// <summary>The date of the supply (the tax event) when it isn't the date of issue.</summary>
    [ObservableProperty] private DateTime? _suppliedOn;
    [ObservableProperty] private DateTime? _dueOn;
    [ObservableProperty] private DateTime? _paidOn;
    [ObservableProperty] private string _currency = "EUR";
    [ObservableProperty][property: Encrypted] private string _contentJson = "";
    [ObservableProperty] private string _lookJson = "";
    [ObservableProperty][property: Encrypted] private string _clientName = "";
    /// <summary>The total with VAT, as invariant text ("1200.00").</summary>
    [ObservableProperty][property: Encrypted] private string _totalText = "";
    /// <summary>A credit or debit note: the invoice it corrects (0 = one that isn't in Satchel; the content names it).</summary>
    [ObservableProperty] private int _correctsId;
    /// <summary>Its PDF in the File vault (0 = not kept yet) and when it was kept last.</summary>
    [ObservableProperty] private int _vaultFileId;
    [ObservableProperty] private DateTime? _keptAt;

    [NotMapped] public decimal Total => Amounts.Read(TotalText);
    /// <summary>What it adds to what you're owed: a credit note takes away.</summary>
    [NotMapped] public decimal Signed => Kind == InvoiceKind.CreditNote ? -Total : Total;
    [NotMapped] public string KindTitle => InvoiceKinds.Title(Kind);
    [NotMapped] public string NumberText => string.IsNullOrWhiteSpace(Number) ? "No number" : Number.Trim();
    [NotMapped] public string Heading => $"{KindTitle} {NumberText}";
    [NotMapped] public string ClientText => string.IsNullOrWhiteSpace(ClientName) ? "No client yet" : ClientName.Trim();
    [NotMapped] public string TotalDisplay => Amounts.Exact(Signed, Currency);
    /// <summary>Waits for money: an invoice or a debit note that went out and isn't paid.</summary>
    [NotMapped] public bool IsUnpaid => Status == InvoiceStatus.Issued && Kind is InvoiceKind.Invoice or InvoiceKind.DebitNote;
    [NotMapped] public bool IsOverdue => IsUnpaid && DueOn is { } due && due.Date < DateTime.Today;
    [NotMapped] public bool IsDraft => Status == InvoiceStatus.Draft;
    [NotMapped] public bool IsCancelled => Status == InvoiceStatus.Cancelled;
    /// <summary>Changed since its PDF was kept in the File vault.</summary>
    [NotMapped] public bool IsChangedSinceKept => VaultFileId > 0 && KeptAt is { } kept && UpdatedAt > kept.AddSeconds(2);

    [NotMapped]
    public string StatusText => Status switch
    {
        InvoiceStatus.Draft => "Draft",
        InvoiceStatus.Paid => PaidOn is { } p ? "Paid " + Format.Date(p) : "Paid",
        InvoiceStatus.Cancelled => "Cancelled",
        _ when IsOverdue => "Overdue",
        _ when IsUnpaid => DueOn is { } d ? "Due " + Format.Date(d) : "Not paid yet",
        _ when Kind == InvoiceKind.Proforma => "Sent",
        _ => "Issued"
    };

    /// <summary>A palette key for the status chip.</summary>
    [NotMapped]
    public string StatusColor => Status switch
    {
        InvoiceStatus.Draft => "slate",
        InvoiceStatus.Paid => "green",
        InvoiceStatus.Cancelled => "slate",
        _ when IsOverdue => "red",
        _ when IsUnpaid => "amber",
        _ => "teal"
    };

    [NotMapped] public string DateText => Format.Date(IssuedOn);

    partial void OnKindChanged(InvoiceKind value) => RaiseShown();
    partial void OnStatusChanged(InvoiceStatus value) => RaiseShown();
    partial void OnNumberChanged(string value) => RaiseShown();
    partial void OnDueOnChanged(DateTime? value) => RaiseShown();
    partial void OnPaidOnChanged(DateTime? value) => RaiseShown();
    partial void OnIssuedOnChanged(DateTime value) => RaiseShown();
    partial void OnClientNameChanged(string value) => RaiseShown();
    partial void OnTotalTextChanged(string value) => RaiseShown();
    partial void OnCurrencyChanged(string value) => RaiseShown();
    partial void OnKeptAtChanged(DateTime? value) => OnPropertyChanged(nameof(IsChangedSinceKept));
    partial void OnVaultFileIdChanged(int value) => OnPropertyChanged(nameof(IsChangedSinceKept));
    protected override void OnUpdatedAtChangedCore() => OnPropertyChanged(nameof(IsChangedSinceKept));

    private void RaiseShown()
    {
        foreach (var name in new[] { nameof(Total), nameof(Signed), nameof(KindTitle), nameof(NumberText), nameof(Heading), nameof(ClientText), nameof(TotalDisplay),
                     nameof(IsUnpaid), nameof(IsOverdue), nameof(IsDraft), nameof(IsCancelled), nameof(StatusText), nameof(StatusColor), nameof(DateText) })
            OnPropertyChanged(name);
    }

    /// <summary>The list's line refreshes (the day turned, a save made it older than its PDF).</summary>
    public void RaiseState()
    {
        RaiseShown();
        OnPropertyChanged(nameof(IsChangedSinceKept));
    }
}

public static class InvoiceKinds
{
    public static IReadOnlyList<InvoiceKind> All { get; } = [InvoiceKind.Invoice, InvoiceKind.Proforma, InvoiceKind.CreditNote, InvoiceKind.DebitNote];

    public static string Title(InvoiceKind kind) => kind switch
    {
        InvoiceKind.Proforma => "Proforma",
        InvoiceKind.CreditNote => "Credit note",
        InvoiceKind.DebitNote => "Debit note",
        _ => "Invoice"
    };

    /// <summary>Notes that correct an invoice name it.</summary>
    public static bool Corrects(InvoiceKind kind) => kind is InvoiceKind.CreditNote or InvoiceKind.DebitNote;
}

/// <summary>A party as an invoice keeps it.</summary>
public sealed partial class InvoicePartyInfo : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _companyId = "";
    [ObservableProperty] private string _vatId = "";
    [ObservableProperty] private string _address = "";
    [ObservableProperty] private string _person = "";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _phone = "";
    [ObservableProperty] private string _iban = "";
    [ObservableProperty] private string _bic = "";
    [ObservableProperty] private string _bank = "";

    [JsonIgnore] public bool IsEmpty => Name.Trim().Length == 0 && Address.Trim().Length == 0 && CompanyId.Trim().Length == 0;

    /// <summary>A copy (a new object: a MemberwiseClone would carry the original's PropertyChanged listeners).</summary>
    public InvoicePartyInfo Clone() => new()
    {
        Name = Name, CompanyId = CompanyId, VatId = VatId, Address = Address, Person = Person, Email = Email, Phone = Phone, Iban = Iban, Bic = Bic, Bank = Bank
    };

    /// <summary>The same details (what a refresh from the card would change).</summary>
    public bool SameAs(InvoicePartyInfo other) =>
        Name == other.Name && CompanyId == other.CompanyId && VatId == other.VatId && Address == other.Address && Person == other.Person &&
        Email == other.Email && Phone == other.Phone && Iban == other.Iban && Bic == other.Bic && Bank == other.Bank;
}

/// <summary>A line of an invoice. Numbers are kept as typed ("1,5", "12.50") and read with either decimal separator.</summary>
public sealed partial class InvoiceLine : ObservableObject
{
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _quantityText = "1";
    [ObservableProperty] private string _unit = "";
    /// <summary>The price of one, without VAT.</summary>
    [ObservableProperty] private string _priceText = "";
    /// <summary>The VAT rate in %.</summary>
    [ObservableProperty] private string _vatText = "20";
    /// <summary>A discount in % ("" = none).</summary>
    [ObservableProperty] private string _discountText = "";

    [JsonIgnore] public decimal Quantity => Amounts.Parse(QuantityText) ?? 0;
    [JsonIgnore] public decimal Price => Amounts.Parse(PriceText) ?? 0;
    [JsonIgnore] public decimal VatRate => Math.Clamp(Amounts.Parse(VatText) ?? 0, 0, 100);
    [JsonIgnore] public decimal Discount => Math.Clamp(Amounts.Parse(DiscountText) ?? 0, 0, 100);
    /// <summary>Nothing written on it (left off the page).</summary>
    [JsonIgnore] public bool IsEmpty => Description.Trim().Length == 0 && Price == 0;
    /// <summary>The line's amount without VAT, after the discount, rounded to cents.</summary>
    [JsonIgnore] public decimal Net => Math.Round(Quantity * Price * (1 - Discount / 100m), 2, MidpointRounding.AwayFromZero);
    [JsonIgnore] public string NetText => Net.ToString("#,0.00", CultureInfo.CurrentCulture);

    partial void OnQuantityTextChanged(string value) => RaiseAmount();
    partial void OnPriceTextChanged(string value) => RaiseAmount();
    partial void OnDiscountTextChanged(string value) => RaiseAmount();

    private void RaiseAmount()
    {
        OnPropertyChanged(nameof(Net));
        OnPropertyChanged(nameof(NetText));
    }

    /// <summary>A copy (a new object: a MemberwiseClone would carry the original's PropertyChanged listeners).</summary>
    public InvoiceLine Clone() => new()
    {
        Description = Description, QuantityText = QuantityText, Unit = Unit, PriceText = PriceText, VatText = VatText, DiscountText = DiscountText
    };
}

/// <summary>Everything written on an invoice apart from its numbers and dates. Serialized as is; the editor binds to it.</summary>
public sealed partial class InvoiceContent : ObservableObject
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public InvoicePartyInfo From { get; set; } = new();
    public InvoicePartyInfo To { get; set; } = new();
    public ObservableCollection<InvoiceLine> Lines { get; set; } = [];
    /// <summary>"bank", "cash", "card" or "other".</summary>
    [ObservableProperty] private string _payment = "bank";
    /// <summary>What "other" means ("PayPal", "Set off against invoice 41").</summary>
    [ObservableProperty] private string _paymentText = "";
    /// <summary>Why no VAT is charged ("чл. 113, ал. 9 от ЗДДС", "Reverse charge").</summary>
    [ObservableProperty] private string _vatNote = "";
    [ObservableProperty] private string _notes = "";
    /// <summary>Who made it out (Съставил) and who received it (Получил).</summary>
    [ObservableProperty] private string _issuedBy = "";
    [ObservableProperty] private string _receivedBy = "";
    [ObservableProperty] private string _place = "";
    /// <summary>A credit or debit note: the invoice it corrects, and why.</summary>
    [ObservableProperty] private string _refNumber = "";
    [ObservableProperty] private DateTime? _refDate;
    [ObservableProperty] private string _reason = "";
    /// <summary>The amount in words, written by hand ("" = Satchel writes it).</summary>
    [ObservableProperty] private string _wordsEn = "";
    [ObservableProperty] private string _wordsBg = "";

    public static InvoiceContent Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new InvoiceContent();
        try { return JsonSerializer.Deserialize<InvoiceContent>(json, Json) ?? new InvoiceContent(); }
        catch (JsonException) { return new InvoiceContent(); }
    }

    public string Serialize() => JsonSerializer.Serialize(this, Json);

    public InvoiceContent Clone() => Parse(Serialize());

    /// <summary>The lines that are printed (empty ones are left out).</summary>
    [JsonIgnore] public IEnumerable<InvoiceLine> Printed => Lines.Where(l => !l.IsEmpty);
}

/// <summary>How an invoice looks. Kept with each invoice; a new one starts with the look of the issuer's last invoice.</summary>
public sealed partial class InvoiceLook : ObservableObject
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    /// <summary>"classic", "modern" or "minimal".</summary>
    [ObservableProperty] private string _template = "classic";
    /// <summary>A palette key (teal, blue, slate…).</summary>
    [ObservableProperty] private string _accent = "teal";
    /// <summary>"sans" or "serif".</summary>
    [ObservableProperty] private string _font = "sans";
    /// <summary>"A4" or "Letter".</summary>
    [ObservableProperty] private string _paper = "A4";
    /// <summary>"en", "bg" or "both" (Bulgarian with English under it).</summary>
    [ObservableProperty] private string _language = "bg";
    [ObservableProperty] private bool _showLogo = true;
    [ObservableProperty] private bool _showWords = true;
    /// <summary>The cents in words too ("четиридесет и пет цента"), or in figures ("45 цента").</summary>
    [ObservableProperty] private bool _centsInWords = true;
    [ObservableProperty] private bool _showSignatures = true;
    [ObservableProperty] private bool _showBank = true;
    /// <summary>"original", "copy" or "" (no mark).</summary>
    [ObservableProperty] private string _mark = "original";

    public static InvoiceLook Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new InvoiceLook();
        try { return JsonSerializer.Deserialize<InvoiceLook>(json, Json) ?? new InvoiceLook(); }
        catch (JsonException) { return new InvoiceLook(); }
    }

    public string Serialize() => JsonSerializer.Serialize(this, Json);

    public InvoiceLook Clone() => Parse(Serialize());
}
