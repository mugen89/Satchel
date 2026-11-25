using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

/// <summary>What a file in the File vault is, decided when it comes in (extension first, then a look at its content).</summary>
public enum FileKind
{
    Other = 0,
    Document = 1,
    Pdf = 2,
    Text = 3,
    Image = 4,
    Spreadsheet = 5,
    Network = 6,
    Key = 7,
    Archive = 8,
    Audio = 9,
    Video = 10
}

/// <summary>
/// A section of the File vault you name yourself (1.5.0, the folders before it): "Anthropic bills", "Electricity bills", "IDs",
/// "Car"… Its files are the ones whose <see cref="VaultFile.Folder"/> is its name. A section for invoices shows each file's
/// invoice — who it's from, its number, the amount, the dates, whether it's paid — and Money can link entries to them.
/// </summary>
public partial class VaultSection : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty] private string _icon = "";
    [ObservableProperty] private string _color = "slate";
    /// <summary>A section for bills and invoices (listed under "Invoices &amp; bills", with the invoice details on its files).</summary>
    [ObservableProperty] private bool _isInvoices;
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public string Glyph => Icon.Length > 0 ? Icon : IsInvoices ? Glyphs.Slip : Glyphs.Folder;
}

/// <summary>An invoice's details, kept with its file in the vault (encrypted with the rest of the file's details).</summary>
public sealed partial class VaultInvoice : ObservableObject
{
    /// <summary>Who it's from ("" = the section's name).</summary>
    [ObservableProperty] private string _issuer = "";
    [ObservableProperty] private string _number = "";
    /// <summary>The amount as invariant text ("" = not filled in).</summary>
    [ObservableProperty] private string _amountText = "";
    /// <summary>Its currency code ("" = the app's).</summary>
    [ObservableProperty] private string _currency = "";
    [ObservableProperty] private DateTime? _issuedOn;
    [ObservableProperty] private DateTime? _dueOn;
    [ObservableProperty] private DateTime? _paidOn;

    [JsonIgnore] public decimal? Amount => decimal.TryParse(AmountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var a) ? a : null;
    [JsonIgnore] public bool HasAmount => Amount != null;
    [JsonIgnore] public bool IsPaid => PaidOn != null;
    [JsonIgnore] public bool IsOverdue => !IsPaid && DueOn is { } d && d.Date < DateTime.Today;
    [JsonIgnore] public bool IsDueSoon => !IsPaid && DueOn is { } d && (d.Date - DateTime.Today).TotalDays <= 7;
    [JsonIgnore] public bool IsBlank => Issuer.Length == 0 && Number.Length == 0 && AmountText.Length == 0 && IssuedOn == null && DueOn == null && PaidOn == null;

    /// <summary>What you type in the amount box (your own number format); kept as invariant text.</summary>
    [JsonIgnore]
    public string AmountInput
    {
        get => Amount is { } a ? a.ToString("0.00", CultureInfo.CurrentCulture) : "";
        set
        {
            var text = (value ?? "").Trim().Replace(" ", "");
            AmountText = text.Length == 0 ? ""
                : decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var a) || decimal.TryParse(text.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out a)
                    ? Math.Round(a, 2).ToString(CultureInfo.InvariantCulture) : AmountText;
        }
    }

    /// <summary>"Paid 12 Nov 2026", "Due in 3 days", "Overdue since 2 Nov", "Not paid".</summary>
    [JsonIgnore]
    public string StatusText
    {
        get
        {
            if (PaidOn is { } p) return "Paid " + Format.Date(p);
            if (DueOn is not { } d) return "Not paid";
            int days = (d.Date - DateTime.Today).Days;
            return days switch
            {
                < 0 => "Overdue since " + Format.Date(d),
                0 => "Due today",
                1 => "Due tomorrow",
                <= 30 => $"Due in {days} days",
                _ => "Due " + Format.Date(d)
            };
        }
    }

    partial void OnAmountTextChanged(string value)
    {
        OnPropertyChanged(nameof(Amount));
        OnPropertyChanged(nameof(HasAmount));
        OnPropertyChanged(nameof(AmountInput));
    }

    partial void OnDueOnChanged(DateTime? value) => RaiseStatus();
    partial void OnPaidOnChanged(DateTime? value) => RaiseStatus();

    private void RaiseStatus()
    {
        OnPropertyChanged(nameof(IsPaid));
        OnPropertyChanged(nameof(IsOverdue));
        OnPropertyChanged(nameof(IsDueSoon));
        OnPropertyChanged(nameof(StatusText));
    }

    public static VaultInvoice Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new VaultInvoice();
        try { return JsonSerializer.Deserialize<VaultInvoice>(json) ?? new VaultInvoice(); }
        catch (JsonException) { return new VaultInvoice(); }
    }

    public string ToJson() => IsBlank ? "" : JsonSerializer.Serialize(this);
}

/// <summary>
/// A file kept in the File vault. Its bytes live in <see cref="VaultFileVersion"/> rows (encrypted, usually compressed), so a
/// list of files never loads them; only opening, previewing or saving a copy does.
/// </summary>
public partial class VaultFile : Entity
{
    /// <summary>Its invoice (1.5.0) as JSON — who from, number, amount, dates, paid; "" = none. Shown when it's in an invoices section.</summary>
    [ObservableProperty][property: Encrypted] private string _invoiceJson = "";
    /// <summary>It's in a section for invoices (set by the page). Not saved.</summary>
    [ObservableProperty][property: NotMapped] private bool _isInvoice;

    private VaultInvoice? _invoice;
    private bool _writingInvoice;

    /// <summary>The invoice's details; changing them writes <see cref="InvoiceJson"/> (which the page saves).</summary>
    [NotMapped]
    public VaultInvoice Invoice
    {
        get
        {
            if (_invoice != null) return _invoice;
            _invoice = VaultInvoice.Parse(InvoiceJson);
            _invoice.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(VaultInvoice.StatusText) or nameof(VaultInvoice.IsPaid) or nameof(VaultInvoice.IsOverdue) or nameof(VaultInvoice.IsDueSoon)
                    or nameof(VaultInvoice.Amount) or nameof(VaultInvoice.HasAmount) or nameof(VaultInvoice.AmountInput)) return;
                _writingInvoice = true;
                try { InvoiceJson = _invoice?.ToJson() ?? ""; }
                finally { _writingInvoice = false; }
            };
            return _invoice;
        }
    }

    partial void OnInvoiceJsonChanged(string value)
    {
        if (_writingInvoice) return;
        // new details from the database (a reload): read again
        _invoice = null;
        OnPropertyChanged(nameof(Invoice));
    }

    /// <summary>
    /// An optional name of your own, shown above the file name (only inside Satchel, to keep things organised).
    /// Empty = the card shows the file name. Before 1.4.3 it started as the file name without its extension.
    /// </summary>
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>The name it gets when it's saved or opened (with the extension).</summary>
    [ObservableProperty][property: Encrypted] private string _fileName = "";
    [ObservableProperty][property: Encrypted] private string _note = "";
    [ObservableProperty][property: Encrypted] private string _tags = "";
    [ObservableProperty][property: Encrypted] private string _folder = "";
    /// <summary>SHA-256 of the current version (hex), to spot the same file coming in twice.</summary>
    [ObservableProperty][property: Encrypted] private string _hash = "";
    /// <summary>A small preview for pictures.</summary>
    [ObservableProperty][property: Encrypted] private byte[]? _thumb;
    [ObservableProperty] private FileKind _kind;
    [ObservableProperty] private long _size;
    /// <summary>The number of the current version (versions are kept when a file is replaced).</summary>
    [ObservableProperty] private int _version = 1;
    [ObservableProperty] private DateTime? _expiresAt;
    [ObservableProperty] private DateTime? _openedAt;
    /// <summary>When the original file was last changed on disk.</summary>
    [ObservableProperty] private DateTime? _fileModifiedAt;
    [ObservableProperty] private bool _isFavorite;
    /// <summary>In "Recently deleted" since then (removed for good after 30 days).</summary>
    [ObservableProperty] private DateTime? _trashedAt;
    [ObservableProperty] private double _sortOrder;

    [ObservableProperty][property: NotMapped] private int _versionCount = 1;
    /// <summary>The name is being edited on its card.</summary>
    [ObservableProperty][property: NotMapped] private bool _isRenaming;
    /// <summary>The file chosen on the page (a click on its name then renames it).</summary>
    [ObservableProperty][property: NotMapped] private bool _isSelectedCard;

    [NotMapped] public string Extension => Path.GetExtension(FileName).TrimStart('.').ToUpperInvariant();
    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? (string.IsNullOrWhiteSpace(FileName) ? "Untitled file" : FileName) : Name;
    [NotMapped] public string SizeText => Format.Bytes(Size);
    [NotMapped] public string KindName => FileKinds.Name(Kind);
    [NotMapped] public string KindLabel => FileKinds.Singular(Kind);
    [NotMapped] public string Glyph => FileKinds.Glyph(Kind);
    [NotMapped] public string Color => FileKinds.Color(Kind);
    [NotMapped] public string TypeText => Extension.Length > 0 && Extension.Length <= 6 ? Extension : KindName;
    [NotMapped] public string Subtitle => $"{TypeText} · {SizeText}";
    [NotMapped] public bool HasCustomName => !string.IsNullOrWhiteSpace(Name);
    /// <summary>The note as one line for cards and rows (the details panel shows all of it).</summary>
    [NotMapped] public string NotePreview => string.Join(" ", Note.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    /// <summary>Under the name in the list: the real file name when the file has a name of its own, else what kind of file it is.</summary>
    [NotMapped] public string SecondLine => HasCustomName ? FileName : IsDocument ? DocumentLine : KindLabel;
    [NotMapped] public string VersionText => $"v{Math.Max(Version, VersionCount)}";
    [NotMapped] public string OpenedText => OpenedAt is { } o ? "Opened " + Format.Relative(o) : "Never opened";
    [NotMapped] public bool WasOpened => OpenedAt != null;
    [NotMapped] public IReadOnlyList<string> TagList => Models.Note.SplitTags(Tags);
    [NotMapped] public bool HasTags => TagList.Count > 0;
    [NotMapped] public bool HasNote => !string.IsNullOrWhiteSpace(Note);
    [NotMapped] public bool HasThumb => Thumb is { Length: > 0 };
    [NotMapped] public bool HasFolder => !string.IsNullOrWhiteSpace(Folder);
    [NotMapped] public bool IsTrashed => TrashedAt != null;
    [NotMapped] public bool HasVersions => VersionCount > 1;
    [NotMapped] public bool IsExpired => ExpiresAt is { } e && e.Date < DateTime.Today;
    /// <summary>Expires within 30 days (or has already) — a document within its own warning time (1.5.4).</summary>
    [NotMapped] public bool ExpiresSoon => ExpiresAt is { } e && (e.Date - DateTime.Today).TotalDays <= WarnDays;
    [NotMapped] public bool HasExpiry => ExpiresAt != null;

    [NotMapped] public string ExpiryText
    {
        get
        {
            if (ExpiresAt is not { } e) return "";
            var days = (e.Date - DateTime.Today).Days;
            return days switch
            {
                < -1 => $"Expired {-days} days ago",
                -1 => "Expired yesterday",
                0 => "Expires today",
                1 => "Expires tomorrow",
                <= 60 => $"Expires in {days} days",
                // a document far from its end says it its own way ("Valid until …", "Warranty until …") — 1.5.4
                _ => IsDocument ? $"{Document.Info.ValidLabel} {Format.Date(e)}" : $"Expires {Format.Date(e)}"
            };
        }
    }

    /// <summary>Text you can read in the vault: text, settings, keys and certificates in PEM form.</summary>
    [NotMapped] public bool IsTextual => Kind is FileKind.Text or FileKind.Network || (Kind == FileKind.Key && FileKinds.IsTextKey(Extension));

    partial void OnNameChanged(string value)
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(HasCustomName));
        OnPropertyChanged(nameof(SecondLine));
    }
    partial void OnOpenedAtChanged(DateTime? value)
    {
        OnPropertyChanged(nameof(OpenedText));
        OnPropertyChanged(nameof(WasOpened));
    }
    partial void OnVersionChanged(int value) => OnPropertyChanged(nameof(VersionText));
    partial void OnFileNameChanged(string value)
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(Extension));
        OnPropertyChanged(nameof(TypeText));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(SecondLine));
    }
    partial void OnTagsChanged(string value)
    {
        OnPropertyChanged(nameof(TagList));
        OnPropertyChanged(nameof(HasTags));
    }
    partial void OnNoteChanged(string value)
    {
        OnPropertyChanged(nameof(HasNote));
        OnPropertyChanged(nameof(NotePreview));
    }
    partial void OnFolderChanged(string value) => OnPropertyChanged(nameof(HasFolder));
    partial void OnThumbChanged(byte[]? value) => OnPropertyChanged(nameof(HasThumb));
    partial void OnSizeChanged(long value)
    {
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(Subtitle));
    }
    partial void OnKindChanged(FileKind value)
    {
        OnPropertyChanged(nameof(KindName));
        OnPropertyChanged(nameof(KindLabel));
        OnPropertyChanged(nameof(SecondLine));
        OnPropertyChanged(nameof(Glyph));
        OnPropertyChanged(nameof(Color));
        OnPropertyChanged(nameof(TypeText));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(IsTextual));
    }
    partial void OnVersionCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasVersions));
        OnPropertyChanged(nameof(VersionText));
    }
    partial void OnTrashedAtChanged(DateTime? value) => OnPropertyChanged(nameof(IsTrashed));
    partial void OnExpiresAtChanged(DateTime? value)
    {
        OnPropertyChanged(nameof(ExpiryText));
        OnPropertyChanged(nameof(IsExpired));
        OnPropertyChanged(nameof(ExpiresSoon));
        OnPropertyChanged(nameof(HasExpiry));
        OnPropertyChanged(nameof(CancelBy));
        OnPropertyChanged(nameof(CancelByText));
        OnPropertyChanged(nameof(IsDocumentDue));
    }
}

/// <summary>The bytes of one version of a vault file (encrypted at rest like everything else; compressed when that helps).</summary>
public partial class VaultFileVersion : Entity
{
    [ObservableProperty] private int _fileId;
    [ObservableProperty] private int _number = 1;
    [ObservableProperty] private long _size;
    /// <summary>The stored bytes are Brotli-compressed (decompressed when read).</summary>
    [ObservableProperty] private bool _isCompressed;
    [ObservableProperty][property: Encrypted] private string _hash = "";
    [ObservableProperty][property: Encrypted] private string _fileName = "";
    /// <summary>Where this version came from: "Added", "Replaced", "Changes from the opened copy".</summary>
    [ObservableProperty][property: Encrypted] private string _source = "";
    [ObservableProperty][property: Encrypted] private byte[] _data = [];

    [NotMapped] public string SizeText => Format.Bytes(Size);
}

/// <summary>Names, icons, colours and detection for <see cref="FileKind"/>.</summary>
public static class FileKinds
{
    private static readonly Dictionary<string, FileKind> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = FileKind.Pdf,
        [".doc"] = FileKind.Document, [".docx"] = FileKind.Document, [".docm"] = FileKind.Document, [".dot"] = FileKind.Document, [".dotx"] = FileKind.Document,
        [".rtf"] = FileKind.Document, [".odt"] = FileKind.Document, [".pages"] = FileKind.Document, [".epub"] = FileKind.Document, [".ppt"] = FileKind.Document,
        [".pptx"] = FileKind.Document, [".odp"] = FileKind.Document, [".xps"] = FileKind.Document,
        [".xlsx"] = FileKind.Spreadsheet, [".xlsm"] = FileKind.Spreadsheet, [".xls"] = FileKind.Spreadsheet, [".csv"] = FileKind.Spreadsheet, [".tsv"] = FileKind.Spreadsheet,
        [".ods"] = FileKind.Spreadsheet, [".numbers"] = FileKind.Spreadsheet,
        [".txt"] = FileKind.Text, [".text"] = FileKind.Text, [".md"] = FileKind.Text, [".markdown"] = FileKind.Text, [".log"] = FileKind.Text, [".json"] = FileKind.Text,
        [".xml"] = FileKind.Text, [".yaml"] = FileKind.Text, [".yml"] = FileKind.Text, [".ini"] = FileKind.Text, [".cfg"] = FileKind.Text, [".toml"] = FileKind.Text,
        [".env"] = FileKind.Text, [".ps1"] = FileKind.Text, [".sh"] = FileKind.Text, [".bat"] = FileKind.Text, [".cmd"] = FileKind.Text, [".reg"] = FileKind.Text,
        [".html"] = FileKind.Text, [".htm"] = FileKind.Text, [".css"] = FileKind.Text, [".js"] = FileKind.Text, [".py"] = FileKind.Text, [".cs"] = FileKind.Text,
        [".sql"] = FileKind.Text, [".conf"] = FileKind.Text, [".properties"] = FileKind.Text,
        [".ovpn"] = FileKind.Network, [".rdp"] = FileKind.Network, [".pbk"] = FileKind.Network, [".tblk"] = FileKind.Network, [".mobileconfig"] = FileKind.Network,
        [".wg"] = FileKind.Network, [".nmconnection"] = FileKind.Network, [".vpn"] = FileKind.Network, [".pcf"] = FileKind.Network, [".sstp"] = FileKind.Network,
        [".pem"] = FileKind.Key, [".crt"] = FileKind.Key, [".cer"] = FileKind.Key, [".der"] = FileKind.Key, [".key"] = FileKind.Key, [".pfx"] = FileKind.Key,
        [".p12"] = FileKind.Key, [".p7b"] = FileKind.Key, [".pub"] = FileKind.Key, [".ppk"] = FileKind.Key, [".gpg"] = FileKind.Key, [".asc"] = FileKind.Key,
        [".kdbx"] = FileKind.Key, [".jks"] = FileKind.Key, [".keystore"] = FileKind.Key, [".csr"] = FileKind.Key, [".sig"] = FileKind.Key,
        [".zip"] = FileKind.Archive, [".7z"] = FileKind.Archive, [".rar"] = FileKind.Archive, [".tar"] = FileKind.Archive, [".gz"] = FileKind.Archive,
        [".tgz"] = FileKind.Archive, [".bz2"] = FileKind.Archive, [".xz"] = FileKind.Archive, [".cab"] = FileKind.Archive, [".iso"] = FileKind.Archive,
        [".png"] = FileKind.Image, [".jpg"] = FileKind.Image, [".jpeg"] = FileKind.Image, [".jfif"] = FileKind.Image, [".gif"] = FileKind.Image, [".bmp"] = FileKind.Image,
        [".webp"] = FileKind.Image, [".tif"] = FileKind.Image, [".tiff"] = FileKind.Image, [".ico"] = FileKind.Image, [".heic"] = FileKind.Image, [".svg"] = FileKind.Image,
        [".mp3"] = FileKind.Audio, [".wav"] = FileKind.Audio, [".flac"] = FileKind.Audio, [".m4a"] = FileKind.Audio, [".ogg"] = FileKind.Audio, [".aac"] = FileKind.Audio,
        [".wma"] = FileKind.Audio, [".opus"] = FileKind.Audio,
        [".mp4"] = FileKind.Video, [".mkv"] = FileKind.Video, [".mov"] = FileKind.Video, [".avi"] = FileKind.Video, [".webm"] = FileKind.Video, [".wmv"] = FileKind.Video,
        [".m4v"] = FileKind.Video,
    };

    /// <summary>The kinds in the order the side panel lists them.</summary>
    public static IReadOnlyList<FileKind> Order { get; } =
        [FileKind.Document, FileKind.Pdf, FileKind.Image, FileKind.Text, FileKind.Network, FileKind.Key, FileKind.Spreadsheet, FileKind.Archive, FileKind.Audio, FileKind.Video, FileKind.Other];

    /// <summary>The kind of a file from its name and (when the extension doesn't say) the first bytes.</summary>
    public static FileKind Detect(string fileName, ReadOnlySpan<byte> head)
    {
        var ext = Path.GetExtension(fileName);
        var text = LooksLikeText(head) ? System.Text.Encoding.UTF8.GetString(head[..Math.Min(head.Length, 4096)]) : null;
        // A WireGuard or other VPN profile saved as .conf / .txt is still a VPN profile.
        if (text != null && (ext.Length == 0 || ext.Equals(".conf", StringComparison.OrdinalIgnoreCase) || ext.Equals(".txt", StringComparison.OrdinalIgnoreCase)))
        {
            if (text.Contains("[Interface]") && text.Contains("PrivateKey")) return FileKind.Network;
            if (text.Contains("client") && text.Contains("remote ") && (text.Contains("<ca>") || text.Contains("dev tun"))) return FileKind.Network;
            if (text.Contains("-----BEGIN ")) return FileKind.Key;
        }
        if (ByExtension.TryGetValue(ext, out var kind)) return kind;
        if (head.Length >= 4 && head[0] == '%' && head[1] == 'P' && head[2] == 'D' && head[3] == 'F') return FileKind.Pdf;
        if (text != null)
        {
            if (text.Contains("-----BEGIN ")) return FileKind.Key;
            return FileKind.Text;
        }
        return FileKind.Other;
    }

    /// <summary>Mostly printable bytes (UTF-8 or a single-byte code page) — worth showing as text.</summary>
    public static bool LooksLikeText(ReadOnlySpan<byte> bytes)
    {
        int n = Math.Min(bytes.Length, 8192), control = 0;
        if (n == 0) return true;
        for (int i = 0; i < n; i++)
        {
            byte b = bytes[i];
            if (b == 0) return false;
            if (b < 0x09 || (b > 0x0D && b < 0x20)) control++;
        }
        return control < n / 100 + 1;
    }

    /// <summary>Key and certificate files that are text (PEM and friends), shown like text.</summary>
    public static bool IsTextKey(string extension) => extension is "PEM" or "CRT" or "CER" or "KEY" or "PUB" or "CSR" or "ASC" or "PPK" || extension.Length == 0;

    public static string Name(FileKind kind) => kind switch
    {
        FileKind.Document => "Documents",
        FileKind.Pdf => "PDFs",
        FileKind.Text => "Text & settings",
        FileKind.Image => "Pictures",
        FileKind.Spreadsheet => "Spreadsheets",
        FileKind.Network => "VPN & network",
        FileKind.Key => "Keys & certificates",
        FileKind.Archive => "Archives",
        FileKind.Audio => "Audio",
        FileKind.Video => "Video",
        _ => "Other files"
    };

    /// <summary>A single one, for a file's subtitle ("Document", "VPN profile").</summary>
    public static string Singular(FileKind kind) => kind switch
    {
        FileKind.Document => "Document",
        FileKind.Pdf => "PDF",
        FileKind.Text => "Text",
        FileKind.Image => "Picture",
        FileKind.Spreadsheet => "Spreadsheet",
        FileKind.Network => "VPN / network profile",
        FileKind.Key => "Key or certificate",
        FileKind.Archive => "Archive",
        FileKind.Audio => "Audio",
        FileKind.Video => "Video",
        _ => "File"
    };

    public static string Glyph(FileKind kind) => kind switch
    {
        FileKind.Document => Glyphs.Document,
        FileKind.Pdf => Glyphs.Pdf,
        FileKind.Text => Glyphs.Page,
        FileKind.Image => Glyphs.Picture,
        FileKind.Spreadsheet => Glyphs.Sheet,
        FileKind.Network => Glyphs.Vpn,
        FileKind.Key => Glyphs.Key,
        FileKind.Archive => Glyphs.Archive,
        FileKind.Audio => Glyphs.Music,
        FileKind.Video => Glyphs.Video,
        _ => Glyphs.ProtectedDocument
    };

    public static string Color(FileKind kind) => kind switch
    {
        FileKind.Document => "blue",
        FileKind.Pdf => "red",
        FileKind.Text => "slate",
        FileKind.Image => "amber",
        FileKind.Spreadsheet => "green",
        FileKind.Network => "teal",
        FileKind.Key => "orange",
        FileKind.Archive => "brown",
        FileKind.Audio => "rose",
        FileKind.Video => "sky",
        _ => "cyan"
    };
}
