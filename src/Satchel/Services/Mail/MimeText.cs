using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Satchel.Models;

namespace Satchel.Services.Mail;

/// <summary>A message being written: who to, what, and files to attach.</summary>
public sealed class MailDraft
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string Cc { get; set; } = "";
    public string Bcc { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public string InReplyTo { get; set; } = "";
    public string References { get; set; } = "";
    public string ThreadId { get; set; } = "";
    public List<(string Name, string Mime, byte[] Data)> Attachments { get; } = [];
}

/// <summary>
/// Text in mail: decoding headers ("=?UTF-8?B?…?=") and bodies in their character sets, writing a message to send, and
/// turning a conversation into one page for the reading pane — scripts off, outside pictures held back until you ask.
/// </summary>
public static partial class MimeText
{
    static MimeText() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    // ----- reading -----

    [GeneratedRegex(@"=\?([^?]+)\?([bBqQ])\?([^?]*)\?=")]
    private static partial Regex EncodedWord();

    [GeneratedRegex(@"\?=\s+=\?")]
    private static partial Regex BetweenWords();

    /// <summary>Decodes RFC 2047 encoded words in a header ("=?UTF-8?B?0J/RgNC40LLQtdGC?=" → "Привет").</summary>
    public static string DecodeHeader(string value)
    {
        if (string.IsNullOrEmpty(value) || !value.Contains("=?")) return value;
        value = BetweenWords().Replace(value, "?==?"); // spaces between encoded words don't count
        return EncodedWord().Replace(value, m =>
        {
            try
            {
                var enc = GetEncoding(m.Groups[1].Value);
                var text = m.Groups[3].Value;
                byte[] bytes = m.Groups[2].Value.Equals("B", StringComparison.OrdinalIgnoreCase)
                    ? Convert.FromBase64String(text.PadRight(text.Length + (4 - text.Length % 4) % 4, '='))
                    : QuotedPrintable(text.Replace('_', ' '));
                return enc.GetString(bytes);
            }
            catch { return m.Value; }
        });
    }

    private static byte[] QuotedPrintable(string s)
    {
        var bytes = new List<byte>();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '=' && i + 2 < s.Length && Uri.IsHexDigit(s[i + 1]) && Uri.IsHexDigit(s[i + 2]))
            {
                bytes.Add(Convert.ToByte(s.Substring(i + 1, 2), 16));
                i += 2;
            }
            else bytes.AddRange(Encoding.UTF8.GetBytes(s[i].ToString()));
        }
        return bytes.ToArray();
    }

    public static string Charset(string contentType)
    {
        var m = Regex.Match(contentType, @"charset\s*=\s*""?([^"";\s]+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : "utf-8";
    }

    public static Encoding GetEncoding(string name)
    {
        try { return Encoding.GetEncoding(name.Trim().Trim('"')); }
        catch { return Encoding.UTF8; }
    }

    public static string Decode(byte[] bytes, string charset)
    {
        var text = GetEncoding(charset).GetString(bytes);
        return text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
    }

    // ----- writing -----

    /// <summary>A whole message (RFC 2822), UTF-8 everywhere, attachments in base64. Gmail adds the Date and Message-ID.</summary>
    public static byte[] Build(MailDraft d)
    {
        var sb = new StringBuilder();
        void Header(string name, string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) sb.Append(name).Append(": ").Append(value).Append("\r\n");
        }
        Header("From", Addresses(d.From));
        Header("To", Addresses(d.To));
        Header("Cc", Addresses(d.Cc));
        Header("Bcc", Addresses(d.Bcc));
        Header("Subject", EncodeHeader(d.Subject));
        Header("In-Reply-To", d.InReplyTo);
        Header("References", d.References);
        Header("MIME-Version", "1.0");
        var bodyBytes = Encoding.UTF8.GetBytes(d.Body.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        if (d.Attachments.Count == 0)
        {
            Header("Content-Type", "text/plain; charset=UTF-8");
            Header("Content-Transfer-Encoding", "base64");
            sb.Append("\r\n").Append(Base64Lines(bodyBytes));
            return Encoding.ASCII.GetBytes(sb.ToString());
        }
        var boundary = "satchel_" + Guid.NewGuid().ToString("N");
        Header("Content-Type", $"multipart/mixed; boundary=\"{boundary}\"");
        sb.Append("\r\n");
        sb.Append("--").Append(boundary).Append("\r\n");
        sb.Append("Content-Type: text/plain; charset=UTF-8\r\nContent-Transfer-Encoding: base64\r\n\r\n");
        sb.Append(Base64Lines(bodyBytes));
        foreach (var (name, mime, data) in d.Attachments)
        {
            var encodedName = EncodeHeader(name).Replace("\"", "'");
            sb.Append("--").Append(boundary).Append("\r\n");
            sb.Append($"Content-Type: {(string.IsNullOrWhiteSpace(mime) ? "application/octet-stream" : mime)}; name=\"{encodedName}\"\r\n");
            sb.Append($"Content-Disposition: attachment; filename=\"{encodedName}\"\r\n");
            sb.Append("Content-Transfer-Encoding: base64\r\n\r\n");
            sb.Append(Base64Lines(data));
        }
        sb.Append("--").Append(boundary).Append("--\r\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    private static string Base64Lines(byte[] data)
    {
        var b64 = Convert.ToBase64String(data);
        var sb = new StringBuilder(b64.Length + b64.Length / 76 * 2 + 4);
        for (int i = 0; i < b64.Length; i += 76) sb.Append(b64, i, Math.Min(76, b64.Length - i)).Append("\r\n");
        return sb.ToString();
    }

    /// <summary>Non-ASCII header text as an encoded word.</summary>
    public static string EncodeHeader(string value)
    {
        if (string.IsNullOrEmpty(value) || value.All(c => c < 128 && c >= 32)) return value ?? "";
        return "=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(value)) + "?=";
    }

    /// <summary>"Name &lt;a@b&gt;, c@d" with the names encoded when they need it.</summary>
    private static string Addresses(string list) =>
        string.Join(", ", MailAddress.Split(list).Select(r =>
        {
            var address = MailAddress.Address(r);
            int lt = r.LastIndexOf('<');
            var name = lt > 0 ? r[..lt].Trim().Trim('"') : "";
            return name.Length == 0 ? address : $"{(name.All(c => c < 128) ? "\"" + name.Replace("\"", "") + "\"" : EncodeHeader(name))} <{address}>";
        }));

    /// <summary>The media type of a file to attach, from its extension.</summary>
    public static string TypeOf(string fileName) => System.IO.Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".txt" or ".log" or ".md" => "text/plain",
        ".csv" => "text/csv",
        ".htm" or ".html" => "text/html",
        ".jpg" or ".jpeg" or ".jfif" => "image/jpeg",
        ".png" => "image/png",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".svg" => "image/svg+xml",
        ".zip" => "application/zip",
        ".7z" => "application/x-7z-compressed",
        ".doc" => "application/msword",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xls" => "application/vnd.ms-excel",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".ppt" => "application/vnd.ms-powerpoint",
        ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        ".mp3" => "audio/mpeg",
        ".m4a" => "audio/mp4",
        ".mp4" => "video/mp4",
        ".json" => "application/json",
        ".ics" => "text/calendar",
        ".vcf" => "text/vcard",
        _ => "application/octet-stream"
    };

    // ----- replies -----

    public static string ReplySubject(string subject) =>
        Regex.IsMatch(subject ?? "", @"^\s*re\s*:", RegexOptions.IgnoreCase) ? subject! : "Re: " + subject;

    public static string ForwardSubject(string subject) =>
        Regex.IsMatch(subject ?? "", @"^\s*(fwd?|fw)\s*:", RegexOptions.IgnoreCase) ? subject! : "Fwd: " + subject;

    /// <summary>The original as quoted lines under the reply ("On … wrote:").</summary>
    public static string Quote(MailMessage m)
    {
        var text = PlainOf(m);
        var lines = text.Replace("\r", "").Split('\n').Select(l => "> " + l);
        return $"\n\nOn {Core.Format.DateAndTime(m.Date)}, {m.From} wrote:\n" + string.Join("\n", lines);
    }

    public static string ForwardBlock(MailMessage m) =>
        $"\n\n---------- Forwarded message ----------\nFrom: {m.From}\nDate: {Core.Format.DateAndTime(m.Date)}\nSubject: {m.Subject}\nTo: {m.To}\n{(m.Cc.Length > 0 ? "Cc: " + m.Cc + "\n" : "")}\n{PlainOf(m)}";

    /// <summary>The message as plain text (the text part, or the HTML with its tags removed).</summary>
    public static string PlainOf(MailMessage m)
    {
        if (!string.IsNullOrWhiteSpace(m.BodyText)) return m.BodyText.Trim();
        if (!string.IsNullOrWhiteSpace(m.BodyHtml)) return HtmlToText(m.BodyHtml);
        return m.Snippet;
    }

    [GeneratedRegex(@"<(script|style|head)[^>]*>[\s\S]*?</\1>", RegexOptions.IgnoreCase)]
    private static partial Regex Blocks();

    [GeneratedRegex(@"<\s*(br|/p|/div|/tr|/li|/h[1-6])\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreaks();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tags();

    public static string HtmlToText(string html)
    {
        var s = Blocks().Replace(html, "");
        s = LineBreaks().Replace(s, "\n");
        s = Tags().Replace(s, "");
        s = WebUtility.HtmlDecode(s);
        s = Regex.Replace(s, @"[ \t ]+", " ");
        s = Regex.Replace(s, @"\n\s*\n\s*\n+", "\n\n");
        return s.Trim();
    }

    // ----- showing a conversation -----

    [GeneratedRegex(@"<(script|iframe|object|embed|frameset|frame|applet|form)\b[\s\S]*?(</\1\s*>|/>)", RegexOptions.IgnoreCase)]
    private static partial Regex Dangerous();

    [GeneratedRegex(@"<meta[^>]+http-equiv\s*=\s*[""']?refresh[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaRefresh();

    [GeneratedRegex(@"\son[a-z]+\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", RegexOptions.IgnoreCase)]
    private static partial Regex EventAttributes();

    [GeneratedRegex(@"(src|background)\s*=\s*([""'])\s*(https?:)?//", RegexOptions.IgnoreCase)]
    private static partial Regex RemoteSource();

    [GeneratedRegex(@"url\(\s*['""]?\s*https?://", RegexOptions.IgnoreCase)]
    private static partial Regex RemoteCssUrl();

    [GeneratedRegex(@"(https?://[^\s<>""']+)", RegexOptions.IgnoreCase)]
    private static partial Regex UrlRegex();

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ImgTag();

    [GeneratedRegex(@"\ssrc\s*=\s*[""']?\s*(https?:)?//", RegexOptions.IgnoreCase)]
    private static partial Regex RemoteImgSource();

    [GeneratedRegex(@"\s(src|srcset)\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex ImgSourceAttribute();

    /// <summary>
    /// Pictures from the internet taken out of the page until you ask for them: nothing is fetched and no broken-picture
    /// boxes show. (Satchel's own attributes go first: with duplicates, the first one counts.)
    /// </summary>
    public static string HoldPictures(string html) => ImgTag().Replace(html, m =>
        !RemoteImgSource().IsMatch(m.Value) ? m.Value
            : "<img data-held=\"\" style=\"display:none!important\"" + ImgSourceAttribute().Replace(m.Value[4..], " data-held-$1="));

    /// <summary>True when the HTML loads pictures from the internet (they're held back until you ask).</summary>
    public static bool HasRemoteContent(string html) => RemoteSource().IsMatch(html) || RemoteCssUrl().IsMatch(html);

    /// <summary>
    /// One page for a conversation: every message as a card (older ones folded), each body in its own shadow root so one
    /// mail's styles can't touch another's. Scripts are stripped (and switched off in the viewer); "cid:" pictures point at
    /// the attachments Satchel serves next to the page.
    /// </summary>
    public static string ConversationPage(IReadOnlyList<MailMessage> messages, bool dark, MailMessage? focus, bool holdPictures = false)
    {
        var sb = new StringBuilder();
        string bg = dark ? "#1b1d21" : "#f3f4f6", fg = dark ? "#e6e7ea" : "#1f2328", muted = dark ? "#9aa0a8" : "#6a737d", card = dark ? "#24272c" : "#ffffff", line = dark ? "#33373d" : "#e3e6ea";
        sb.Append($$"""
<!doctype html><html><head><meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="script-src 'none'; object-src 'none'; frame-src 'none'; form-action 'none'">
<style>
html,body{margin:0;background:{{bg}};color:{{fg}};font:14px/1.5 "Segoe UI",system-ui,sans-serif}
.wrap{padding:14px 16px 28px}
details,.msg{background:{{card}};border:1px solid {{line}};border-radius:12px;margin:0 0 10px;overflow:hidden}
summary{list-style:none;cursor:pointer;padding:10px 14px;display:flex;gap:10px;align-items:baseline}
summary::-webkit-details-marker{display:none}
.from{font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.snip{color:{{muted}};white-space:nowrap;overflow:hidden;text-overflow:ellipsis;flex:1}
.date{color:{{muted}};font-size:12px;white-space:nowrap}
.head{padding:12px 16px 4px;display:flex;justify-content:space-between;gap:12px}
.who{min-width:0}.to{color:{{muted}};font-size:12.5px;word-break:break-word}
.paper{background:#fff;color:#1f2328;margin:8px 10px 12px;border-radius:8px;padding:12px 14px;overflow-x:auto}
.paper.text{white-space:pre-wrap;word-wrap:break-word;font:14px/1.55 "Segoe UI",system-ui,sans-serif}
.paper.text .q{color:#6a737d}
a{color:#0b6bcb}
</style></head><body><div class="wrap">
""");
        for (int i = 0; i < messages.Count; i++)
        {
            var m = messages[i];
            bool open = ReferenceEquals(m, focus) || i == messages.Count - 1 || m.IsUnread;
            var from = WebUtility.HtmlEncode(m.FromName.Length > 0 ? m.FromName : m.From);
            var when = WebUtility.HtmlEncode(Core.Format.DateAndTime(m.Date));
            sb.Append(open ? "<details open>" : "<details>");
            sb.Append($"<summary><span class=\"from\">{from}</span><span class=\"snip\">{(open ? "" : WebUtility.HtmlEncode(m.Snippet))}</span><span class=\"date\">{when}</span></summary>");
            var to = WebUtility.HtmlEncode("to " + m.To + (m.Cc.Length > 0 ? ", cc " + m.Cc : ""));
            sb.Append($"<div class=\"head\"><div class=\"who\"><div class=\"to\">{WebUtility.HtmlEncode(m.FromAddress)} {to}</div></div></div>");
            if (!string.IsNullOrWhiteSpace(m.BodyHtml))
            {
                var html = Clean(m.BodyHtml);
                if (holdPictures) html = HoldPictures(html);
                sb.Append("<div class=\"paper\"><template shadowrootmode=\"open\"><style>:host{all:initial;display:block;font:14px/1.5 \"Segoe UI\",system-ui,sans-serif;color:#1f2328;overflow-wrap:anywhere}img{max-width:100%;height:auto}</style>");
                sb.Append(html);
                sb.Append("</template></div>");
            }
            else
            {
                sb.Append("<div class=\"paper text\">").Append(TextToHtml(m.HasBody ? m.BodyText : m.Snippet)).Append("</div>");
            }
            sb.Append("</details>");
        }
        sb.Append("</div></body></html>");
        return sb.ToString();
    }

    /// <summary>Takes out what could run code or jump away; "cid:" pictures point at the files served next to the page.</summary>
    public static string Clean(string html)
    {
        html = Dangerous().Replace(html, "");
        html = MetaRefresh().Replace(html, "");
        html = EventAttributes().Replace(html, "");
        html = Regex.Replace(html, @"javascript\s*:", "about:", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"(src\s*=\s*[""'])cid:", "$1cid/", RegexOptions.IgnoreCase);
        // Whole documents: keep what's inside <body> (and the <style>s from <head>).
        var styles = string.Concat(Regex.Matches(html, @"<style[^>]*>[\s\S]*?</style>", RegexOptions.IgnoreCase).Select(x => x.Value));
        var body = Regex.Match(html, @"<body[^>]*>([\s\S]*)</body>", RegexOptions.IgnoreCase);
        if (body.Success) html = styles + body.Groups[1].Value;
        return html;
    }

    /// <summary>Plain text as HTML: links clickable, quoted lines ("&gt; …") greyed.</summary>
    public static string TextToHtml(string text)
    {
        var sb = new StringBuilder();
        foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
        {
            var encoded = WebUtility.HtmlEncode(raw);
            encoded = UrlRegex().Replace(encoded, m => $"<a href=\"{m.Value}\">{m.Value}</a>");
            sb.Append(raw.TrimStart().StartsWith('>') ? $"<span class=\"q\">{encoded}</span>" : encoded).Append('\n');
        }
        return sb.ToString();
    }
}
