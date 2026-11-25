using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// A connected mail account (Gmail today; the provider field leaves room for Outlook). The sign-in tokens are not here:
/// they're encrypted values of their own (<c>mail.token.&lt;id&gt;</c>), so a list of accounts never carries them.
/// A private account hides its messages with it.
/// </summary>
public partial class MailAccount : Entity
{
    /// <summary>"gmail" (later "outlook").</summary>
    [ObservableProperty] private string _provider = "gmail";
    [ObservableProperty][property: Encrypted] private string _email = "";
    /// <summary>The name your mail goes out with ("Alex Smith").</summary>
    [ObservableProperty][property: Encrypted] private string _displayName = "";
    [ObservableProperty] private string _color = "sky";
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private bool _notify = true;
    /// <summary>Gmail's history id at the last sync: changes since then are asked for next time.</summary>
    [ObservableProperty][property: Encrypted] private string _historyId = "";
    [ObservableProperty] private DateTime? _lastSyncAt;
    /// <summary>Why the last sync failed ("" when it worked).</summary>
    [ObservableProperty][property: Encrypted] private string _lastError = "";
    /// <summary>Needs the browser sign-in again (the refresh token was refused).</summary>
    [ObservableProperty] private bool _needsSignIn;
    /// <summary>The account's labels as JSON (<see cref="MailLabel"/>), refreshed on every sync.</summary>
    [ObservableProperty][property: Encrypted] private string _labelsJson = "";
    [ObservableProperty][property: Encrypted] private string _signature = "";

    [ObservableProperty][property: NotMapped] private int _unreadCount;
    [ObservableProperty][property: NotMapped] private bool _isSyncing;

    [NotMapped] public string Title => DisplayName.Length > 0 ? DisplayName : Email;
    [NotMapped] public string Initial => Email.Length > 0 ? char.ToUpperInvariant(Email[0]).ToString() : "@";
    [NotMapped] public bool HasError => LastError.Length > 0 || NeedsSignIn;
    [NotMapped] public string ProviderName => Provider == "gmail" ? "Gmail" : Provider;

    partial void OnEmailChanged(string value) { OnPropertyChanged(nameof(Title)); OnPropertyChanged(nameof(Initial)); }
    partial void OnDisplayNameChanged(string value) => OnPropertyChanged(nameof(Title));
    partial void OnLastErrorChanged(string value) => OnPropertyChanged(nameof(HasError));
    partial void OnNeedsSignInChanged(bool value) => OnPropertyChanged(nameof(HasError));

    public List<MailLabel> Labels()
    {
        if (string.IsNullOrWhiteSpace(LabelsJson)) return [];
        try { return JsonSerializer.Deserialize<List<MailLabel>>(LabelsJson) ?? []; }
        catch (JsonException) { return []; }
    }
}

/// <summary>A Gmail label (system ones like INBOX, SENT, STARRED, or your own).</summary>
public sealed class MailLabel
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>"system" or "user".</summary>
    public string Type { get; set; } = "user";
    public int Unread { get; set; }
    public int Total { get; set; }
    public string Color { get; set; } = "";
}

/// <summary>An attachment of a cached message (the bytes are fetched when you save or open it).</summary>
public sealed class MailAttachment
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Mime { get; set; } = "";
    public long Size { get; set; }
    /// <summary>The Content-ID of a picture shown inside the message ("cid:…"), "" for a real attachment.</summary>
    public string ContentId { get; set; } = "";
    public bool IsInline => ContentId.Length > 0;

    public string SizeText => Core.Format.Bytes(Size);
}

/// <summary>
/// A message kept on this PC so the inbox opens instantly and can be read and searched offline. Headers and the snippet
/// come with every sync; the body is fetched the first time the message is opened. Everything readable is encrypted.
/// </summary>
public partial class MailMessage : Entity
{
    [ObservableProperty] private int _accountId;
    /// <summary>Gmail's message id (opaque, not encrypted so it can be looked up).</summary>
    [ObservableProperty] private string _remoteId = "";
    [ObservableProperty] private string _threadId = "";
    /// <summary>Label ids, comma separated (",INBOX,UNREAD,Label_12,"), so "contains ,X," finds a label.</summary>
    [ObservableProperty] private string _labels = "";
    [ObservableProperty][property: Encrypted] private string _from = "";
    [ObservableProperty][property: Encrypted] private string _to = "";
    [ObservableProperty][property: Encrypted] private string _cc = "";
    [ObservableProperty][property: Encrypted] private string _subject = "";
    [ObservableProperty][property: Encrypted] private string _snippet = "";
    /// <summary>The message's own id header and references, for replies (JSON: messageId, references, replyTo).</summary>
    [ObservableProperty][property: Encrypted] private string _headersJson = "";
    [ObservableProperty][property: Encrypted] private string _bodyHtml = "";
    [ObservableProperty][property: Encrypted] private string _bodyText = "";
    [ObservableProperty][property: Encrypted] private string _attachmentsJson = "";
    [ObservableProperty] private bool _hasBody;
    [ObservableProperty] private bool _hasAttachments;
    [ObservableProperty] private DateTime _date;
    [ObservableProperty] private long _size;

    [ObservableProperty][property: NotMapped] private bool _isSelected;
    /// <summary>Messages in the same conversation (list rows show the newest one).</summary>
    [ObservableProperty][property: NotMapped] private int _threadCount = 1;
    /// <summary>The account's colour, for the unified inbox.</summary>
    [ObservableProperty][property: NotMapped] private string _accountColor = "sky";

    [NotMapped] public bool IsUnread => HasLabel("UNREAD");
    [NotMapped] public bool IsStarred => HasLabel("STARRED");
    [NotMapped] public bool IsInInbox => HasLabel("INBOX");
    [NotMapped] public bool IsSent => HasLabel("SENT");
    [NotMapped] public bool IsTrash => HasLabel("TRASH");
    [NotMapped] public string FromName => MailAddress.DisplayName(From);
    [NotMapped] public string FromAddress => MailAddress.Address(From);
    [NotMapped] public string FromInitial => FromName.Length > 0 ? char.ToUpperInvariant(FromName.TrimStart('"', '\'')[0]).ToString() : "?";
    [NotMapped] public string DisplaySubject => string.IsNullOrWhiteSpace(Subject) ? "(no subject)" : Subject;
    [NotMapped] public string DateText => Core.Format.MailDate(Date);
    [NotMapped] public bool IsThread => ThreadCount > 1;

    public bool HasLabel(string id) => Labels.Contains("," + id + ",", StringComparison.Ordinal);

    public void SetLabel(string id, bool on)
    {
        var set = LabelList().ToList();
        if (on && !set.Contains(id)) set.Add(id);
        if (!on) set.Remove(id);
        Labels = JoinLabels(set);
    }

    public IEnumerable<string> LabelList() => Labels.Split(',', StringSplitOptions.RemoveEmptyEntries);

    public static string JoinLabels(IEnumerable<string> ids)
    {
        var list = ids.Where(i => i.Length > 0).Distinct().ToList();
        return list.Count == 0 ? "" : "," + string.Join(",", list) + ",";
    }

    partial void OnLabelsChanged(string value)
    {
        OnPropertyChanged(nameof(IsUnread));
        OnPropertyChanged(nameof(IsStarred));
        OnPropertyChanged(nameof(IsInInbox));
        OnPropertyChanged(nameof(IsSent));
        OnPropertyChanged(nameof(IsTrash));
    }

    partial void OnFromChanged(string value)
    {
        OnPropertyChanged(nameof(FromName));
        OnPropertyChanged(nameof(FromAddress));
        OnPropertyChanged(nameof(FromInitial));
    }

    partial void OnSubjectChanged(string value) => OnPropertyChanged(nameof(DisplaySubject));
    partial void OnDateChanged(DateTime value) => OnPropertyChanged(nameof(DateText));
    partial void OnThreadCountChanged(int value) => OnPropertyChanged(nameof(IsThread));

    public List<MailAttachment> Attachments()
    {
        if (string.IsNullOrWhiteSpace(AttachmentsJson)) return [];
        try { return JsonSerializer.Deserialize<List<MailAttachment>>(AttachmentsJson) ?? []; }
        catch (JsonException) { return []; }
    }

    public MailHeaders Headers()
    {
        if (string.IsNullOrWhiteSpace(HeadersJson)) return new MailHeaders();
        try { return JsonSerializer.Deserialize<MailHeaders>(HeadersJson) ?? new MailHeaders(); }
        catch (JsonException) { return new MailHeaders(); }
    }
}

/// <summary>The headers a reply needs.</summary>
public sealed class MailHeaders
{
    public string MessageId { get; set; } = "";
    public string References { get; set; } = "";
    public string ReplyTo { get; set; } = "";
}

/// <summary>Small helpers for "Name &lt;address&gt;" strings.</summary>
public static class MailAddress
{
    public static string Address(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        int lt = value.LastIndexOf('<'), gt = value.LastIndexOf('>');
        if (lt >= 0 && gt > lt) return value[(lt + 1)..gt].Trim();
        return value.Trim().Trim('"');
    }

    public static string DisplayName(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        int lt = value.LastIndexOf('<');
        if (lt > 0)
        {
            var name = value[..lt].Trim().Trim('"').Trim();
            if (name.Length > 0) return name;
        }
        var address = Address(value);
        int at = address.IndexOf('@');
        return at > 0 ? address[..at] : address;
    }

    /// <summary>Splits "a@x.com, Bob &lt;b@y.com&gt;; c@z.com" into separate recipients (commas inside quotes are kept).</summary>
    public static List<string> Split(string? value)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(value)) return list;
        var current = new System.Text.StringBuilder();
        bool quoted = false, angled = false;
        foreach (var ch in value)
        {
            if (ch == '"') quoted = !quoted;
            if (ch == '<') angled = true;
            if (ch == '>') angled = false;
            if ((ch == ',' || ch == ';') && !quoted && !angled)
            {
                if (current.ToString().Trim().Length > 0) list.Add(current.ToString().Trim());
                current.Clear();
                continue;
            }
            current.Append(ch);
        }
        if (current.ToString().Trim().Length > 0) list.Add(current.ToString().Trim());
        return list;
    }

    public static bool LooksValid(string recipient)
    {
        var a = Address(recipient);
        int at = a.IndexOf('@');
        return at > 0 && at < a.Length - 3 && a.IndexOf('.', at) > at + 1 && !a.Contains(' ');
    }
}
