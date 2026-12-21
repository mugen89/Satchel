using System.Text.RegularExpressions;

namespace Satchel.Core;

/// <summary>
/// The links and the times in a text, such as a video's description: "https://…" and "www.…" addresses, and "1:23" or
/// "1:02:03" times. Added after 1.6.2 for the Videos tab's details view and the player's description.
/// </summary>
public static partial class TextLinks
{
    public enum Kind { Text, Link, Time }

    /// <summary>A piece of the text: plain text; a link (<see cref="Part.Value"/> = the address to open); or a time (in seconds).</summary>
    public readonly record struct Part(Kind Kind, string Text, string Value = "", double Seconds = 0);

    // An address runs to the next space or quote. A time stands on its own: not part of a longer number, a date or "10:30am".
    [GeneratedRegex(@"(?<link>\b(?:https?://|www\.)[^\s<>""]+)|(?<time>(?<![\w:.,/])(?:\d{1,2}:)?\d{1,2}:\d{2}(?![\w:]))", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    /// <summary>The text in pieces, in order; put together again they are the text.</summary>
    public static List<Part> Split(string? text, bool times = true)
    {
        var parts = new List<Part>();
        if (string.IsNullOrEmpty(text)) return parts;
        int at = 0;
        foreach (Match m in Pattern().Matches(text))
        {
            if (m.Index < at) continue;
            Part part;
            if (m.Groups["link"].Success)
            {
                var raw = TrimEnd(m.Value);
                if (Address(raw) is not { } address) continue;
                part = new Part(Kind.Link, raw, address);
            }
            else
            {
                if (!times || YouTube.ParseTime(m.Value) is not { } seconds) continue;
                part = new Part(Kind.Time, m.Value, m.Value, seconds);
            }
            if (m.Index > at) parts.Add(new Part(Kind.Text, text[at..m.Index]));
            parts.Add(part);
            at = m.Index + part.Text.Length;
        }
        if (at < text.Length) parts.Add(new Part(Kind.Text, text[at..]));
        return parts;
    }

    /// <summary>The addresses in a text, each once, in the order they come.</summary>
    public static List<string> Links(string? text)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var links = new List<string>();
        foreach (var p in Split(text, times: false))
            if (p.Kind == Kind.Link && seen.Add(p.Value.TrimEnd('/'))) links.Add(p.Value);
        return links;
    }

    /// <summary>A short name for an address: "github.com/someone/thing" (no "https://", no "www.").</summary>
    public static string Label(string address, int max = 44)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return address;
        var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
        var rest = Uri.UnescapeDataString(uri.PathAndQuery).TrimEnd('/');
        var label = host + rest;
        return label.Length > max ? label[..(max - 1)] + "…" : label;
    }

    // "(see https://a.b/c)." — the closing bracket and the full stop belong to the sentence, a bracket that the address opened stays
    private static string TrimEnd(string s)
    {
        while (s.Length > 0)
        {
            char c = s[^1];
            bool drop = c switch
            {
                '.' or ',' or ';' or ':' or '!' or '?' or '\'' or '*' or '…' => true,
                ')' => Count(s, '(') < Count(s, ')'),
                ']' => Count(s, '[') < Count(s, ']'),
                '}' => Count(s, '{') < Count(s, '}'),
                _ => false
            };
            if (!drop) break;
            s = s[..^1];
        }
        return s;
    }

    private static int Count(string s, char c)
    {
        int n = 0;
        foreach (var ch in s) if (ch == c) n++;
        return n;
    }

    private static string? Address(string raw)
    {
        var full = raw.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + raw : raw;
        return Uri.TryCreate(full, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.Host.Contains('.') ? full : null;
    }
}
