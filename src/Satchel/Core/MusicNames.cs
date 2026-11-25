using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Satchel.Core;

/// <summary>
/// A cleaner name for a YouTube title (1.5.15, the "Tidy up" button when a song is renamed): "Nightjar - Slow Lanterns
/// (Official Video) [4K]" → Slow Lanterns by Nightjar. Only suggests; you decide.
/// </summary>
public static partial class MusicNames
{
    // (Official Video), [Lyric Video], (HD), (4K Remaster)…: a bracket that only says what kind of upload it is
    [GeneratedRegex(@"\s*[\(\[\{【]([^\)\]\}】]*)[\)\]\}】]")]
    private static partial Regex Bracket();

    [GeneratedRegex(@"^(?:the\s+)?(?:(?:official|lyrics?|lyric|music|audio|video|visuali[sz]er|clip|mv|m/v|hd|hq|uhd|4k|8k|1080p|720p|60\s?fps|full|only|with|w/|animated|premiere|out\s+now|high\s+quality|explicit|clean|new|en|eng|sub|subs|subtitles|captions|free|download|copyright|no|royalty)\s*)+$", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();

    [GeneratedRegex(@"\s+(?:official\s+(?:music\s+)?(?:video|audio|visuali[sz]er)|lyrics?\s+video|official\s+lyrics?|(?:hd|hq|4k))\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingNoise();

    [GeneratedRegex(@"\s+[-–—]\s+")]
    private static partial Regex Dash();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s+(?:feat\.?|ft\.?)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex Featuring();

    /// <summary>A suggested title and artist. What can't be made cleaner comes back as it is.</summary>
    public static (string Title, string Artist) Tidy(string title, string artist)
    {
        var t = StripSymbols(title);
        // brackets that only say what kind of upload it is
        t = Bracket().Replace(t, m => Noise().IsMatch(m.Groups[1].Value.Trim()) ? "" : m.Value);
        // "Name | Smoky Late Night Music | 4K": what comes after the first bar is for the search engine
        int bar = t.IndexOfAny(['|', '｜', '•']);
        if (bar >= 3 && t[..bar].Trim().Length >= 3) t = t[..bar];
        t = TrailingNoise().Replace(t.Trim(), "");
        t = Clean(t);
        if (t.Length == 0) return (title.Trim(), artist.Trim());

        // "Artist - Title" (a dash with room around it); a topic channel's own name already is the artist
        var parts = Dash().Split(t, 2);
        if (parts.Length == 2 && parts[0].Trim().Length is >= 2 and <= 60 && parts[1].Trim().Length >= 2)
        {
            var left = Clean(parts[0]);
            var right = Clean(parts[1]);
            // "Title - Artist", when the channel says who the artist is
            if (Same(right, artist) && !Same(left, artist)) return (left, right);
            return (right, left);
        }
        return (t, MusicArtist(artist));
    }

    /// <summary>The channel's name without what channels add ("Nightjar Official", "NightjarVEVO").</summary>
    public static string MusicArtist(string channel)
    {
        var a = channel.Trim();
        foreach (var end in (string[])[" - Topic", "VEVO", " Official Channel", " Official", " (Official)", " TV"])
            if (a.Length > end.Length + 1 && a.EndsWith(end, StringComparison.OrdinalIgnoreCase)) a = a[..^end.Length].TrimEnd();
        return a;
    }

    private static bool Same(string a, string b)
    {
        static string Letters(string s) => new(MusicArtist(s).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        var (x, y) = (Letters(Featuring().Split(a)[0]), Letters(b));
        return x.Length > 1 && x == y;
    }

    private static string Clean(string s) => Spaces().Replace(s, " ").Trim().Trim('-', '–', '—', '|', '·', ',', ';', ':').Trim().Trim('"', '“', '”', '„').Trim();

    /// <summary>Without emoji and ornaments (letters of any language, digits and punctuation stay).</summary>
    private static string StripSymbols(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var rune in s.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            bool ornament = category is UnicodeCategory.OtherSymbol or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
                            || rune.Value is 0xFE0F or 0x200D or (>= 0x1F000 and <= 0x1FAFF);
            sb.Append(ornament ? " " : rune.ToString());
        }
        return sb.ToString();
    }
}
