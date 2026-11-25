using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Satchel.Models;

namespace Satchel.Services.Mail;

/// <summary>A Gmail API call failed (the message says why, in plain words).</summary>
public sealed class GmailException(string message, HttpStatusCode? status = null, bool isRateLimit = false) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
    /// <summary>Google said "too many requests" and kept saying it after Satchel waited.</summary>
    public bool IsRateLimit { get; } = isRateLimit;
}

/// <summary>
/// Keeps one account's requests under Gmail's per-user limit. Every call has a cost in Google's "quota units" (a message's
/// headers 5, a conversation 10, sending 100…) and a Google Cloud project made since May 2026 allows a user 6,000 a minute
/// (older ones 15,000) — about 100 a second, and Gmail turns away bursts above that. So Satchel spends at most 50 a second,
/// with a little burst for a quick click, and stops for as long as Google asks when it says "slow down".
/// </summary>
public sealed class GmailPacer(double unitsPerSecond = 50, double burst = 100)
{
    private readonly object _lock = new();
    private readonly double _rate = unitsPerSecond;
    private readonly double _burst = burst;
    private double _tokens = burst;
    private DateTime _last = DateTime.UtcNow;
    private DateTime _pausedUntil = DateTime.MinValue;

    /// <summary>Waits until a call of this cost fits.</summary>
    public async Task WaitAsync(int cost, CancellationToken ct)
    {
        cost = (int)Math.Min(cost, _burst);
        while (true)
        {
            TimeSpan wait;
            lock (_lock)
            {
                var now = DateTime.UtcNow;
                if (now < _pausedUntil) wait = _pausedUntil - now;
                else
                {
                    _tokens = Math.Min(_burst, _tokens + (now - _last).TotalSeconds * _rate);
                    _last = now;
                    if (_tokens >= cost)
                    {
                        _tokens -= cost;
                        return;
                    }
                    wait = TimeSpan.FromSeconds((cost - _tokens) / _rate);
                }
            }
            await Task.Delay(wait < TimeSpan.FromMilliseconds(20) ? TimeSpan.FromMilliseconds(20) : wait, ct);
        }
    }

    /// <summary>Google said "too many": no calls for this long (every call of the account waits).</summary>
    public void Pause(TimeSpan span)
    {
        lock (_lock)
        {
            var until = DateTime.UtcNow + span;
            if (until > _pausedUntil) _pausedUntil = until;
            _tokens = 0;
            _last = until;
        }
    }
}

/// <summary>A message as Gmail sends it: headers, labels and (with "full") its parts.</summary>
public sealed class GmailMessage
{
    public string Id { get; set; } = "";
    public string ThreadId { get; set; } = "";
    public List<string> LabelIds { get; set; } = [];
    public string Snippet { get; set; } = "";
    public long SizeEstimate { get; set; }
    public DateTime Date { get; set; }
    public Dictionary<string, string> Headers { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string Html { get; set; } = "";
    public string Text { get; set; } = "";
    public List<MailAttachment> Attachments { get; } = [];
    public bool HasBody { get; set; }
    public bool LooksLikeAttachments { get; set; }
}

/// <summary>What changed in a mailbox since a history id.</summary>
public sealed class GmailChanges
{
    public HashSet<string> Added { get; } = [];
    public HashSet<string> Deleted { get; } = [];
    /// <summary>Messages whose labels changed (their new label list).</summary>
    public Dictionary<string, List<string>> Labels { get; } = [];
    public string HistoryId { get; set; } = "";
}

/// <summary>
/// The Gmail REST API (gmail.googleapis.com), called with an access token. Everything goes through one HttpClient and the
/// account's <see cref="GmailPacer"/>; a "token expired" answer gets one retry with a fresh token, and Google's "slow down"
/// answers a wait of as long as Google asks (or longer each time), a few times, before giving up.
/// </summary>
public sealed class GmailApi(Func<bool, CancellationToken, Task<string>> accessToken, GmailPacer? pacer = null)
{
    private const string Base = "https://gmail.googleapis.com/gmail/v1/users/me";
    private static HttpClient Http => GoogleAuth.Http;
    private readonly GmailPacer _pacer = pacer ?? new GmailPacer();

    /// <summary>The message shown when Google keeps saying "too many requests".</summary>
    public const string RateLimitText = "Gmail asked Satchel to slow down (too many requests in a minute). The mail catches up by itself in a minute or two.";

    /// <param name="cost">The call's price in Google's quota units (see Gmail's "Usage limits" page).</param>
    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct, int cost = 5)
    {
        bool refreshed = false;
        for (int attempt = 0; ; attempt++)
        {
            await _pacer.WaitAsync(cost, ct);
            var token = await accessToken(refreshed, ct);
            using var request = new HttpRequestMessage(method, Base + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body != null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await Http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized && !refreshed)
            {
                refreshed = true;
                continue;
            }
            var text = await response.Content.ReadAsStringAsync(ct);
            if (IsRateLimit(response.StatusCode, text))
            {
                // Wait as long as Google asks, else 2, 4, 8, 16 seconds — every call of this account waits with it.
                var wait = RetryAfter(response) ?? TimeSpan.FromSeconds(Math.Pow(2, attempt + 1) + Random.Shared.NextDouble());
                if (attempt >= 4 || wait > TimeSpan.FromMinutes(2))
                {
                    _pacer.Pause(TimeSpan.FromSeconds(60));
                    throw new GmailException(RateLimitText, response.StatusCode, isRateLimit: true);
                }
                _pacer.Pause(wait);
                continue;
            }
            if ((int)response.StatusCode >= 500 && attempt < 2)
            {
                await Task.Delay(TimeSpan.FromSeconds(1.5 * (attempt + 1)), ct);
                continue;
            }
            if (!response.IsSuccessStatusCode) throw new GmailException(Describe(response.StatusCode, text), response.StatusCode);
            return JsonDocument.Parse(text.Length == 0 ? "{}" : text);
        }
    }

    /// <summary>"Too many requests": a 429, or a 403 whose reason is a rate or quota limit.</summary>
    public static bool IsRateLimit(HttpStatusCode status, string body) =>
        status == (HttpStatusCode)429
        || (status == HttpStatusCode.Forbidden && (body.Contains("rateLimitExceeded", StringComparison.OrdinalIgnoreCase)
                                                    || body.Contains("userRateLimitExceeded", StringComparison.OrdinalIgnoreCase)
                                                    || body.Contains("Quota exceeded", StringComparison.OrdinalIgnoreCase)
                                                    || body.Contains("RESOURCE_EXHAUSTED", StringComparison.OrdinalIgnoreCase)));

    private static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        var header = response.Headers.RetryAfter;
        if (header?.Delta is { } delta) return delta;
        if (header?.Date is { } date && date > DateTimeOffset.UtcNow) return date - DateTimeOffset.UtcNow;
        return null;
    }

    private static string Describe(HttpStatusCode status, string body)
    {
        string message = "";
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var e) && e.TryGetProperty("message", out var m)) message = m.GetString() ?? "";
        }
        catch { /* not JSON */ }
        if (status == HttpStatusCode.Forbidden && message.Contains("has not been used", StringComparison.OrdinalIgnoreCase))
            return "The Gmail API isn't switched on for your Google app yet (Google Cloud → APIs & Services → Library → Gmail API → Enable).";
        if (status == HttpStatusCode.Forbidden && message.Contains("insufficient", StringComparison.OrdinalIgnoreCase))
            return "Satchel wasn't given access to mail — sign in again and tick \"Read, compose and send email\".";
        return $"Gmail: {(message.Length > 0 ? message : status.ToString())}";
    }

    // ----- the account -----

    public async Task<(string Email, string HistoryId, int Messages)> ProfileAsync(CancellationToken ct = default)
    {
        using var doc = await SendAsync(HttpMethod.Get, "/profile", null, ct, cost: 1);
        var r = doc.RootElement;
        return (Str(r, "emailAddress"), Str(r, "historyId"), r.TryGetProperty("messagesTotal", out var t) ? t.GetInt32() : 0);
    }

    /// <summary>The name mail goes out with, and the signature (the primary "send as" address).</summary>
    public async Task<(string Name, string Signature)> SendAsAsync(CancellationToken ct = default)
    {
        try
        {
            using var doc = await SendAsync(HttpMethod.Get, "/settings/sendAs", null, ct, cost: 1);
            if (doc.RootElement.TryGetProperty("sendAs", out var list))
                foreach (var s in list.EnumerateArray())
                    if (s.TryGetProperty("isPrimary", out var p) && p.GetBoolean())
                        return (Str(s, "displayName"), Str(s, "signature"));
        }
        catch (GmailException) { /* not essential */ }
        return ("", "");
    }

    public async Task<List<MailLabel>> LabelsAsync(CancellationToken ct = default)
    {
        using var doc = await SendAsync(HttpMethod.Get, "/labels", null, ct, cost: 1);
        var list = new List<MailLabel>();
        if (!doc.RootElement.TryGetProperty("labels", out var labels)) return list;
        foreach (var l in labels.EnumerateArray())
        {
            var label = new MailLabel { Id = Str(l, "id"), Name = Str(l, "name"), Type = Str(l, "type") };
            if (l.TryGetProperty("color", out var c)) label.Color = Str(c, "backgroundColor");
            // Hidden system labels (CHAT, CATEGORY_* are shown as categories elsewhere) stay out of the list.
            if (Str(l, "labelListVisibility") == "labelHide" && label.Type == "user") continue;
            list.Add(label);
        }
        return list;
    }

    public async Task<(int Unread, int Total)> LabelCountsAsync(string labelId, CancellationToken ct = default)
    {
        using var doc = await SendAsync(HttpMethod.Get, "/labels/" + Uri.EscapeDataString(labelId), null, ct, cost: 1);
        var r = doc.RootElement;
        int Int(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        return (Int("messagesUnread"), Int("messagesTotal"));
    }

    // ----- messages -----

    /// <summary>Message ids in a label and/or matching a Gmail search ("from:bob has:attachment"), newest first.</summary>
    public async Task<(List<(string Id, string ThreadId)> Ids, string? NextPage)> ListAsync(string? labelId, string? query, int max, string? pageToken, CancellationToken ct = default)
    {
        var q = new List<string> { "maxResults=" + Math.Clamp(max, 1, 500) };
        if (!string.IsNullOrEmpty(labelId)) q.Add("labelIds=" + Uri.EscapeDataString(labelId));
        if (!string.IsNullOrWhiteSpace(query)) q.Add("q=" + Uri.EscapeDataString(query));
        if (!string.IsNullOrEmpty(pageToken)) q.Add("pageToken=" + Uri.EscapeDataString(pageToken));
        // Spam and trash only when asked for.
        if (labelId is "SPAM" or "TRASH") q.Add("includeSpamTrash=true");
        using var doc = await SendAsync(HttpMethod.Get, "/messages?" + string.Join("&", q), null, ct);
        var ids = new List<(string, string)>();
        if (doc.RootElement.TryGetProperty("messages", out var list))
            foreach (var m in list.EnumerateArray()) ids.Add((Str(m, "id"), Str(m, "threadId")));
        var next = doc.RootElement.TryGetProperty("nextPageToken", out var n) ? n.GetString() : null;
        return (ids, next);
    }

    private static readonly string MetadataHeaders = string.Join("&", new[] { "From", "To", "Cc", "Subject", "Date", "Message-ID", "References", "Reply-To", "Content-Type" }
        .Select(h => "metadataHeaders=" + h));

    public async Task<GmailMessage> MetadataAsync(string id, CancellationToken ct = default)
    {
        using var doc = await SendAsync(HttpMethod.Get, $"/messages/{id}?format=metadata&{MetadataHeaders}", null, ct);
        return Parse(doc.RootElement, full: false);
    }

    /// <summary>Many messages' headers at once (several requests side by side).</summary>
    public async Task<List<GmailMessage>> MetadataManyAsync(IEnumerable<string> ids, CancellationToken ct = default)
    {
        using var gate = new SemaphoreSlim(4);
        var tasks = ids.Distinct().Select(async id =>
        {
            await gate.WaitAsync(ct);
            try { return await MetadataAsync(id, ct); }
            catch (GmailException ex) when (ex.Status == HttpStatusCode.NotFound) { return null; } // deleted meanwhile
            finally { gate.Release(); }
        }).ToList();
        var results = await Task.WhenAll(tasks);
        return results.Where(r => r != null).Select(r => r!).ToList();
    }

    /// <summary>Every message of a conversation, with bodies and attachments listed.</summary>
    public async Task<List<GmailMessage>> ThreadAsync(string threadId, CancellationToken ct = default)
    {
        using var doc = await SendAsync(HttpMethod.Get, $"/threads/{threadId}?format=full", null, ct, cost: 10);
        var list = new List<GmailMessage>();
        if (doc.RootElement.TryGetProperty("messages", out var messages))
            foreach (var m in messages.EnumerateArray()) list.Add(Parse(m, full: true));
        return list;
    }

    public async Task<GmailMessage> FullAsync(string id, CancellationToken ct = default)
    {
        using var doc = await SendAsync(HttpMethod.Get, $"/messages/{id}?format=full", null, ct);
        return Parse(doc.RootElement, full: true);
    }

    public async Task<byte[]> AttachmentAsync(string messageId, string attachmentId, CancellationToken ct = default)
    {
        using var doc = await SendAsync(HttpMethod.Get, $"/messages/{messageId}/attachments/{attachmentId}", null, ct);
        return GoogleAuth.FromBase64Url(Str(doc.RootElement, "data"));
    }

    public async Task ModifyAsync(IReadOnlyCollection<string> ids, IEnumerable<string> add, IEnumerable<string> remove, CancellationToken ct = default)
    {
        if (ids.Count == 0) return;
        var body = new { ids = ids.ToArray(), addLabelIds = add.ToArray(), removeLabelIds = remove.ToArray() };
        using var _ = await SendAsync(HttpMethod.Post, "/messages/batchModify", body, ct, cost: 50);
    }

    public async Task TrashAsync(string id, CancellationToken ct = default)
    {
        using var _ = await SendAsync(HttpMethod.Post, $"/messages/{id}/trash", null, ct);
    }

    public async Task UntrashAsync(string id, CancellationToken ct = default)
    {
        using var _ = await SendAsync(HttpMethod.Post, $"/messages/{id}/untrash", null, ct);
    }

    /// <summary>Sends a whole message (RFC 2822 bytes); with a thread id it joins that conversation. Returns the new id.</summary>
    public async Task<(string Id, string ThreadId)> SendRawAsync(byte[] message, string? threadId, CancellationToken ct = default)
    {
        object body = string.IsNullOrEmpty(threadId)
            ? new { raw = GoogleAuth.Base64Url(message) }
            : new { raw = GoogleAuth.Base64Url(message), threadId };
        using var doc = await SendAsync(HttpMethod.Post, "/messages/send", body, ct, cost: 100);
        return (Str(doc.RootElement, "id"), Str(doc.RootElement, "threadId"));
    }

    /// <summary>
    /// What changed since <paramref name="historyId"/>. Null when Gmail no longer has that far back (about a week): sync
    /// the first pages again instead.
    /// </summary>
    public async Task<GmailChanges?> HistoryAsync(string historyId, CancellationToken ct = default)
    {
        var changes = new GmailChanges { HistoryId = historyId };
        string? page = null;
        int pages = 0;
        do
        {
            var path = $"/history?startHistoryId={Uri.EscapeDataString(historyId)}&maxResults=500&historyTypes=messageAdded&historyTypes=messageDeleted&historyTypes=labelAdded&historyTypes=labelRemoved"
                       + (page != null ? "&pageToken=" + Uri.EscapeDataString(page) : "");
            JsonDocument doc;
            try { doc = await SendAsync(HttpMethod.Get, path, null, ct, cost: 2); }
            catch (GmailException ex) when (ex.Status == HttpStatusCode.NotFound) { return null; }
            using (doc)
            {
                var r = doc.RootElement;
                if (r.TryGetProperty("history", out var history))
                    foreach (var h in history.EnumerateArray())
                    {
                        void Each(string name, Action<JsonElement> act)
                        {
                            if (h.TryGetProperty(name, out var arr)) foreach (var x in arr.EnumerateArray()) if (x.TryGetProperty("message", out var m)) act(m);
                        }
                        Each("messagesAdded", m => { changes.Added.Add(Str(m, "id")); changes.Deleted.Remove(Str(m, "id")); });
                        Each("messagesDeleted", m => { changes.Deleted.Add(Str(m, "id")); changes.Added.Remove(Str(m, "id")); });
                        Each("labelsAdded", m => changes.Labels[Str(m, "id")] = LabelsOf(m));
                        Each("labelsRemoved", m => changes.Labels[Str(m, "id")] = LabelsOf(m));
                    }
                changes.HistoryId = Str(r, "historyId").Length > 0 ? Str(r, "historyId") : changes.HistoryId;
                page = r.TryGetProperty("nextPageToken", out var n) ? n.GetString() : null;
            }
        } while (page != null && ++pages < 20);
        return changes;
    }

    private static List<string> LabelsOf(JsonElement m)
    {
        var list = new List<string>();
        if (m.TryGetProperty("labelIds", out var ids)) foreach (var id in ids.EnumerateArray()) list.Add(id.GetString() ?? "");
        return list;
    }

    // ----- reading a message -----

    /// <summary>A message from Gmail's JSON (the same reading the sync uses), for checks.</summary>
    public static GmailMessage ParseJson(string json, bool full)
    {
        using var doc = JsonDocument.Parse(json);
        return Parse(doc.RootElement, full);
    }

    private static GmailMessage Parse(JsonElement m, bool full)
    {
        var msg = new GmailMessage
        {
            Id = Str(m, "id"),
            ThreadId = Str(m, "threadId"),
            Snippet = WebUtility.HtmlDecode(Str(m, "snippet")),
            SizeEstimate = m.TryGetProperty("sizeEstimate", out var se) ? se.GetInt64() : 0,
            LabelIds = LabelsOf(m),
        };
        if (m.TryGetProperty("internalDate", out var d) && long.TryParse(d.GetString(), out var ms))
            msg.Date = DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
        if (!m.TryGetProperty("payload", out var payload)) return msg;
        if (payload.TryGetProperty("headers", out var headers))
            foreach (var h in headers.EnumerateArray())
                msg.Headers.TryAdd(Str(h, "name"), MimeText.DecodeHeader(Str(h, "value")));
        var type = msg.Headers.GetValueOrDefault("Content-Type") ?? Str(payload, "mimeType");
        msg.LooksLikeAttachments = type.StartsWith("multipart/mixed", StringComparison.OrdinalIgnoreCase);
        if (full)
        {
            Walk(payload, msg);
            msg.HasBody = true;
        }
        return msg;
    }

    /// <summary>Goes through the MIME tree: the text and HTML bodies, and the attachments (including pictures shown in the HTML).</summary>
    private static void Walk(JsonElement part, GmailMessage msg)
    {
        var mime = Str(part, "mimeType").ToLowerInvariant();
        var filename = Str(part, "filename");
        var partHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (part.TryGetProperty("headers", out var hs))
            foreach (var h in hs.EnumerateArray()) partHeaders.TryAdd(Str(h, "name"), Str(h, "value"));
        string data = "", attachmentId = "";
        long size = 0;
        if (part.TryGetProperty("body", out var body))
        {
            data = Str(body, "data");
            attachmentId = Str(body, "attachmentId");
            size = body.TryGetProperty("size", out var s) ? s.GetInt64() : 0;
        }
        var disposition = partHeaders.GetValueOrDefault("Content-Disposition") ?? "";
        var contentId = (partHeaders.GetValueOrDefault("Content-ID") ?? partHeaders.GetValueOrDefault("X-Attachment-Id") ?? "").Trim().Trim('<', '>');
        bool isBodyText = (mime is "text/plain" or "text/html") && filename.Length == 0 && !disposition.StartsWith("attachment", StringComparison.OrdinalIgnoreCase);
        if (isBodyText && data.Length > 0)
        {
            var text = MimeText.Decode(GoogleAuth.FromBase64Url(data), MimeText.Charset(partHeaders.GetValueOrDefault("Content-Type") ?? mime));
            if (mime == "text/html") msg.Html += text;
            else msg.Text += (msg.Text.Length > 0 ? "\n" : "") + text;
        }
        else if (attachmentId.Length > 0 || filename.Length > 0)
        {
            msg.Attachments.Add(new MailAttachment
            {
                Id = attachmentId,
                Name = filename.Length > 0 ? MimeText.DecodeHeader(filename) : (contentId.Length > 0 ? contentId : "attachment"),
                Mime = mime,
                Size = size,
                // A picture the HTML shows inline ("cid:…") rather than a file to save.
                ContentId = mime.StartsWith("image/") && contentId.Length > 0 && !disposition.StartsWith("attachment", StringComparison.OrdinalIgnoreCase) ? contentId : "",
            });
            // Small inline parts can come with their data straight away.
            if (attachmentId.Length == 0 && data.Length > 0) msg.Attachments[^1].Id = "inline:" + data;
        }
        if (part.TryGetProperty("parts", out var parts))
            foreach (var p in parts.EnumerateArray()) Walk(p, msg);
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
