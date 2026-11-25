using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

// ===== 1.5.4: Documents in the File vault — IDs, passports, contracts, warranties, receipts… with their details and warnings =====

/// <summary>
/// A kind of document: how the cabinet groups it, what its fields are called, and how early to warn before it runs out
/// (a passport takes months to renew, a warranty only needs a nudge).
/// </summary>
public sealed record DocumentType(string Key, string Name, string Plural, string Glyph, string Color, int RemindDays,
    string NumberLabel, string IssuerLabel, string ValidLabel, bool HasHolder, bool HasNotice, bool HasProduct);

public static class DocumentTypes
{
    public static readonly IReadOnlyList<DocumentType> All =
    [
        new("id", "ID card", "ID cards", Glyphs.ContactCard, "blue", 90, "Document number", "Issued by", "Valid until", true, false, false),
        new("passport", "Passport", "Passports", Glyphs.Airplane, "teal", 180, "Passport number", "Issued by", "Valid until", true, false, false),
        new("driving", "Driving licence", "Driving licences", Glyphs.Car, "green", 60, "Licence number", "Issued by", "Valid until", true, false, false),
        new("residence", "Residence permit or visa", "Residence permits and visas", Glyphs.Globe, "sky", 90, "Number", "Issued by", "Valid until", true, false, false),
        new("insurance", "Insurance", "Insurance", Glyphs.Shield, "cyan", 30, "Policy number", "Insurer", "Ends", false, true, false),
        new("contract", "Contract", "Contracts", Glyphs.Document, "slate", 30, "Contract number", "With", "Ends", false, true, false),
        new("warranty", "Warranty", "Warranties", Glyphs.Box, "amber", 14, "Serial number", "Bought at", "Warranty until", false, false, true),
        new("receipt", "Receipt", "Receipts", Glyphs.Slip, "orange", 0, "Receipt number", "Shop", "Return by", false, false, true),
        new("medical", "Medical", "Medical papers", Glyphs.Health, "red", 30, "Number", "Doctor or clinic", "Valid until", true, false, false),
        new("certificate", "Certificate or diploma", "Certificates and diplomas", Glyphs.Education, "lime", 60, "Certificate number", "Issued by", "Valid until", true, false, false),
        new("car", "Car papers", "Car papers", Glyphs.Car, "brown", 30, "Number", "Issued by", "Valid until", false, false, false),
        new("property", "Home and property", "Home and property", Glyphs.Home, "rose", 30, "Number", "Issued by", "Valid until", false, false, false),
        new("tax", "Tax or official letter", "Tax and official letters", Glyphs.Bank, "slate", 14, "Reference", "From", "Reply by", false, false, false),
        new("other", "Other document", "Other documents", Glyphs.Page, "slate", 30, "Number", "Issued by", "Valid until", true, false, false),
    ];

    /// <summary>The kind with this key (an unknown key reads as "Other document").</summary>
    public static DocumentType Of(string? key) => All.FirstOrDefault(t => t.Key == key) ?? All[^1];
}

/// <summary>A document's details, kept with its file in the vault (encrypted with the rest of the file's details).</summary>
public sealed partial class VaultDocument : ObservableObject
{
    /// <summary>The kind (<see cref="DocumentTypes"/>); "" = the file isn't a document.</summary>
    [ObservableProperty] private string _type = "";
    /// <summary>Whose it is (you, a partner, a child…).</summary>
    [ObservableProperty] private string _holder = "";
    [ObservableProperty] private string _number = "";
    /// <summary>The authority, the insurer, the other side of a contract, the shop.</summary>
    [ObservableProperty] private string _issuedBy = "";
    [ObservableProperty] private DateTime? _issuedOn;
    /// <summary>How many days before it runs out to be told: −1 = the usual for its kind, 0 = never.</summary>
    [ObservableProperty] private int _remindDays = -1;
    /// <summary>Contracts and insurance: the notice to give before the end, in days (0 = none) — it sets a "cancel by" date.</summary>
    [ObservableProperty] private int _noticeDays;
    [ObservableProperty] private bool _autoRenews;
    /// <summary>Warranties and receipts: what it's for, and what it cost (invariant text).</summary>
    [ObservableProperty] private string _product = "";
    [ObservableProperty] private string _priceText = "";
    [ObservableProperty] private string _currency = "";
    /// <summary>How to renew it — what to bring, where to go, what it costs.</summary>
    [ObservableProperty] private string _steps = "";

    [JsonIgnore] public bool IsDocument => Type.Length > 0;
    [JsonIgnore] public DocumentType Info => DocumentTypes.Of(Type);
    /// <summary>Days before the end to be told (its own, or the usual for its kind).</summary>
    [JsonIgnore] public int Lead => RemindDays >= 0 ? RemindDays : Info.RemindDays;
    [JsonIgnore] public decimal? Price => decimal.TryParse(PriceText, NumberStyles.Number, CultureInfo.InvariantCulture, out var a) ? a : null;
    /// <summary>"Passport (Ana)", "Contract (Iron Gym)": its kind with whose it is, else who it's with.</summary>
    [JsonIgnore] public string Title => Info.Name + (Holder.Trim().Length > 0 ? $" ({Holder.Trim()})" : IssuedBy.Trim().Length > 0 ? $" ({IssuedBy.Trim()})" : "");

    /// <summary>What you type in the price box (your own number format); kept as invariant text.</summary>
    [JsonIgnore]
    public string PriceInput
    {
        get => Price is { } a ? a.ToString("0.00", CultureInfo.CurrentCulture) : "";
        set
        {
            var text = (value ?? "").Trim().Replace(" ", "");
            PriceText = text.Length == 0 ? ""
                : decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var a) || decimal.TryParse(text.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out a)
                    ? Math.Round(a, 2).ToString(CultureInfo.InvariantCulture) : PriceText;
        }
    }

    /// <summary>Properties worked out from the others (changing them doesn't change what's saved).</summary>
    public static readonly HashSet<string> Computed = [nameof(IsDocument), nameof(Info), nameof(Lead), nameof(Price), nameof(PriceInput), nameof(Title)];

    partial void OnTypeChanged(string value)
    {
        OnPropertyChanged(nameof(IsDocument));
        OnPropertyChanged(nameof(Info));
        OnPropertyChanged(nameof(Lead));
    }

    partial void OnRemindDaysChanged(int value) => OnPropertyChanged(nameof(Lead));

    partial void OnPriceTextChanged(string value)
    {
        OnPropertyChanged(nameof(Price));
        OnPropertyChanged(nameof(PriceInput));
    }

    public static VaultDocument Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new VaultDocument();
        try { return JsonSerializer.Deserialize<VaultDocument>(json) ?? new VaultDocument(); }
        catch (JsonException) { return new VaultDocument(); }
    }

    /// <summary>"" when it isn't a document (taking the kind away drops the details; Undo puts the JSON back).</summary>
    public string ToJson() => IsDocument ? JsonSerializer.Serialize(this) : "";
}

public partial class VaultFile
{
    /// <summary>Its document details (1.5.4) as JSON — what kind, whose, number, issued, warnings; "" = not a document.</summary>
    [ObservableProperty][property: Encrypted] private string _documentJson = "";

    private VaultDocument? _document;
    private bool _writingDocument;

    /// <summary>The document's details; changing them writes <see cref="DocumentJson"/> (which the page saves).</summary>
    [NotMapped]
    public VaultDocument Document
    {
        get
        {
            if (_document != null) return _document;
            _document = VaultDocument.Parse(DocumentJson);
            _document.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == null || VaultDocument.Computed.Contains(e.PropertyName)) return;
                _writingDocument = true;
                try { DocumentJson = _document?.ToJson() ?? ""; }
                finally { _writingDocument = false; }
            };
            return _document;
        }
    }

    partial void OnDocumentJsonChanged(string value)
    {
        if (!_writingDocument)
        {
            // new details from the database (a reload, an Undo): read again
            _document = null;
            OnPropertyChanged(nameof(Document));
        }
        RaiseDocument();
    }

    private void RaiseDocument()
    {
        OnPropertyChanged(nameof(IsDocument));
        OnPropertyChanged(nameof(DocumentLine));
        OnPropertyChanged(nameof(DocumentGlyph));
        OnPropertyChanged(nameof(DocumentColor));
        OnPropertyChanged(nameof(CancelBy));
        OnPropertyChanged(nameof(CancelByText));
        OnPropertyChanged(nameof(WarnDays));
        OnPropertyChanged(nameof(IsDocumentDue));
        OnPropertyChanged(nameof(ExpiresSoon));
        OnPropertyChanged(nameof(ValidLabel));
        OnPropertyChanged(nameof(ExpiryText));
        OnPropertyChanged(nameof(SecondLine));
    }

    [NotMapped] public bool IsDocument => !string.IsNullOrEmpty(DocumentJson) && Document.IsDocument;
    /// <summary>"Passport · Ana" on its card.</summary>
    [NotMapped] public string DocumentLine => IsDocument ? Document.Info.Name + (Document.Holder.Trim().Length > 0 ? " · " + Document.Holder.Trim() : "") : "";

    /// <summary>"Passport (Ana)", "Contract (Iron Gym)" — whose it is, else who it's with — for summaries and reminders.</summary>
    [NotMapped] public string DocumentTitle => IsDocument ? Document.Title : DisplayName;
    [NotMapped] public string DocumentGlyph => IsDocument ? Document.Info.Glyph : Glyphs.Page;
    [NotMapped] public string DocumentColor => IsDocument ? Document.Info.Color : "slate";
    /// <summary>What the end date is called for its kind ("Valid until", "Ends", "Warranty until"…).</summary>
    [NotMapped] public string ValidLabel => IsDocument ? Document.Info.ValidLabel : "Expires";

    /// <summary>Contracts and insurance with a notice period: the last day to cancel before the end.</summary>
    [NotMapped] public DateTime? CancelBy => IsDocument && Document.NoticeDays > 0 && ExpiresAt is { } e ? e.Date.AddDays(-Document.NoticeDays) : null;
    [NotMapped] public string CancelByText => CancelBy is { } c ? (c.Date < DateTime.Today ? "Notice date passed " + Format.Date(c) : "Cancel by " + Format.Date(c)) : "";

    /// <summary>How many days ahead it counts as "expiring": a document's own warning time (at least a month), else a month.</summary>
    [NotMapped] public int WarnDays => IsDocument ? Math.Max(30, Document.Lead) : 30;

    /// <summary>A document inside its warning time (or past its end), or within two weeks of the date to cancel it.</summary>
    [NotMapped]
    public bool IsDocumentDue => IsDocument
        && ((ExpiresAt is { } e && Document.Lead > 0 && (e.Date - DateTime.Today).TotalDays <= Document.Lead)
            || (CancelBy is { } c && c.Date >= DateTime.Today && (c.Date - DateTime.Today).TotalDays <= 14));
}
