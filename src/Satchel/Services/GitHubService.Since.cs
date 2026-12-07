using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;

namespace Satchel.Services;

/// <summary>
/// 2.0.0: a version — read from a release's tag ("v1.22.3", "app-v2.0.0-rc.1", "@scope/pkg@1.2.3", "2024.05.01"), typed ("1.21") or
/// read from a program's file. <see cref="Family"/> is what comes before the number ("app", "@scope/pkg"; "" for "v1.2" and
/// "release-1.2"): a project that puts out several things tags each with its own. <see cref="Text"/> is the version as written.
/// </summary>
public sealed record GitHubVersion(string Family, IReadOnlyList<int> Parts, string Pre, string Text)
{
    public bool IsPre => Pre.Length > 0;
}

/// <summary>
/// 2.0.0: what came out since the version you have — <see cref="Newer"/> newest first (pre-releases only when they count, else
/// <see cref="PreLeftOut"/>). <see cref="Match"/> is the release that's yours, when it's among them; <see cref="Complete"/> says the
/// releases read go back to yours (so the count is the whole of it).
/// </summary>
public sealed record GitHubSince(GitHubVersion? Yours, GitHubRelease? Match, IReadOnlyList<GitHubRelease> Newer, int PreLeftOut, bool Complete, GitHubRelease? Newest)
{
    public bool IsBehind => Newer.Count > 0;
}

/// <summary>2.0.0: "Everything since your version" — versions read and compared, and what's out since yours.</summary>
public static partial class GitHubVersions
{
    /// <summary>The number in a tag: "1.22.3", "2024.05.01", "35".</summary>
    [GeneratedRegex(@"\d+(?:\.\d+)*")]
    private static partial Regex Number();

    /// <summary>A pre-release after the number: "-beta.2", "rc1", "-preview.3.24172.9", "b3" ("1.2b3"), "-M1".</summary>
    [GeneratedRegex(@"^[-._ ]?(dev|nightly|snapshot|canary|alpha|beta|next|milestone|preview|pre|insiders?|rc|cr|(?:a|b|c|m)(?=\d))(?![a-z])[-._]?(\d+(?:\.\d+)*)?", RegexOptions.IgnoreCase)]
    private static partial Regex PreLabel();

    /// <summary>"breaking" — not "no breaking changes", "non-breaking", "without breaking" or "not a breaking change".</summary>
    [GeneratedRegex(@"(?<!\bno[ \t]+|\bnon[- ]?|\bwithout[ \t]+(?:any[ \t]+)?|\bnot[ \t]+a[ \t]+)\bbreaking\b", RegexOptions.IgnoreCase)]
    private static partial Regex Breaking();

    /// <summary>Reads a version: the first number with a dot in it (else the first number), what's before it, a pre-release after it.</summary>
    public static GitHubVersion? Parse(string? text)
    {
        var s = (text ?? "").Trim();
        if (s.Length == 0) return null;
        var numbers = Number().Matches(s).Cast<Match>().ToList();
        if (numbers.Count == 0) return null;
        var m = numbers.FirstOrDefault(x => x.Value.Contains('.')) ?? numbers[0];
        var parts = new List<int>();
        foreach (var p in m.Value.Split('.'))
        {
            if (!int.TryParse(p.Length > 9 ? p[..9] : p, out var n)) return null;
            parts.Add(n);
        }
        // what's after it: "+build" is build metadata (not a pre-release); a known word is one
        var after = s[(m.Index + m.Length)..];
        var pre = "";
        string text2 = m.Value;
        if (!after.StartsWith('+') && PreLabel().Match(after) is { Success: true } p2)
        {
            pre = (p2.Groups[1].Value + (p2.Groups[2].Success ? "." + p2.Groups[2].Value : "")).ToLowerInvariant();
            text2 += p2.Value;
        }
        return new GitHubVersion(FamilyOf(s[..m.Index]), parts, pre, text2.Trim());
    }

    /// <summary>"app-v" → "app", "@scope/pkg@" → "@scope/pkg", "release-" / "v" / "Version " → "".</summary>
    private static string FamilyOf(string before)
    {
        static string TrimSeparators(string x) => x.TrimEnd('-', '_', '/', '@', '.', ' ', ':', '#');
        var f = TrimSeparators(before.ToLowerInvariant());
        foreach (var word in new[] { "version", "release", "ver", "rel", "v" })
            if (f.EndsWith(word, StringComparison.Ordinal) && (f.Length == word.Length || !char.IsLetterOrDigit(f[^(word.Length + 1)])))
            {
                f = TrimSeparators(f[..^word.Length]);
                break;
            }
        return f;
    }

    /// <summary>A release's version: from its tag, else from its name.</summary>
    public static GitHubVersion? Of(GitHubRelease r) => Parse(r.Tag) ?? Parse(r.Name);

    /// <summary>1.21 = 1.21.0; 1.10 > 1.9; a pre-release comes before its release (dev &lt; alpha &lt; beta &lt; preview &lt; rc).</summary>
    public static int Compare(GitHubVersion a, GitHubVersion b)
    {
        int n = Math.Max(a.Parts.Count, b.Parts.Count);
        for (int i = 0; i < n; i++)
        {
            int x = i < a.Parts.Count ? a.Parts[i] : 0, y = i < b.Parts.Count ? b.Parts[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        if (a.IsPre != b.IsPre) return a.IsPre ? -1 : 1;
        if (!a.IsPre) return 0;
        int rank = PreRank(a.Pre).CompareTo(PreRank(b.Pre));
        if (rank != 0) return rank;
        var an = PreNumbers(a.Pre);
        var bn = PreNumbers(b.Pre);
        for (int i = 0; i < Math.Max(an.Count, bn.Count); i++)
        {
            int x = i < an.Count ? an[i] : 0, y = i < bn.Count ? bn[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return string.CompareOrdinal(a.Pre, b.Pre);
    }

    public static readonly IComparer<GitHubVersion> Comparer = Comparer<GitHubVersion>.Create(Compare);

    private static int PreRank(string pre)
    {
        var word = new string(pre.TakeWhile(char.IsLetter).ToArray());
        return word switch
        {
            "dev" or "nightly" or "snapshot" or "canary" => 0,
            "alpha" or "a" or "milestone" or "m" => 1,
            "beta" or "b" => 2,
            "next" or "preview" or "pre" or "insider" or "insiders" => 3,
            _ => 4 // rc, cr, c
        };
    }

    private static List<int> PreNumbers(string pre) =>
        Number().Matches(pre).Cast<Match>().SelectMany(m => m.Value.Split('.')).Select(p => int.TryParse(p.Length > 9 ? p[..9] : p, out var n) ? n : 0).ToList();

    /// <summary>A pre-release, by GitHub's mark or by its tag ("-beta.2").</summary>
    private static bool IsPreRelease(GitHubRelease r, GitHubVersion v) => r.Prerelease || v.IsPre;

    /// <summary>
    /// What's out since <paramref name="have"/>: the releases newer than it, in its family (the one the release that's yours is in),
    /// newest first. Pre-releases count when <paramref name="withPre"/> or when yours is one. <paramref name="allRead"/>: these are all
    /// its releases (so the count is whole even when yours isn't among them).
    /// </summary>
    public static GitHubSince Since(IEnumerable<GitHubRelease> releases, string? have, bool withPre, bool allRead)
    {
        var yours = Parse(have);
        if (yours == null) return new GitHubSince(null, null, [], 0, false, null);
        var list = releases.Where(r => !r.Draft).Select(r => (R: r, V: Of(r)!)).Where(x => x.V != null).ToList();
        if (list.Count == 0) return new GitHubSince(yours, null, [], 0, allRead, null);
        // its family: the one of the release that's yours (the same as typed, when there's a choice), else the one typed, else the most usual lately
        var matches = list.Where(x => Compare(x.V, yours) == 0).ToList();
        string family = matches.Count > 0
            ? (matches.Any(x => x.V.Family == yours.Family) ? yours.Family : matches[0].V.Family)
            : list.Any(x => x.V.Family == yours.Family) ? yours.Family
            : list.Take(10).GroupBy(x => x.V.Family).OrderByDescending(g => g.Count()).First().Key;
        var mine = list.Where(x => x.V.Family == family).ToList();
        var match = mine.FirstOrDefault(x => Compare(x.V, yours) == 0 && x.V.Text == yours.Text).R ?? mine.FirstOrDefault(x => Compare(x.V, yours) == 0).R;
        bool pre = withPre || yours.IsPre;
        var newer = mine.Where(x => Compare(x.V, yours) > 0).ToList();
        var shown = newer.Where(x => pre || !IsPreRelease(x.R, x.V))
            .OrderByDescending(x => x.V, Comparer).ThenByDescending(x => x.R.PublishedAt ?? DateTime.MinValue)
            .Select(x => x.R).ToList();
        // the newest that counts (when only pre-releases are out, the newest of those)
        var counted = mine.Where(x => pre || !IsPreRelease(x.R, x.V)).ToList();
        var newest = (counted.Count > 0 ? counted : mine)
            .OrderByDescending(x => x.V, Comparer).ThenByDescending(x => x.R.PublishedAt ?? DateTime.MinValue)
            .Select(x => x.R).FirstOrDefault();
        bool complete = allRead || match != null || mine.Any(x => Compare(x.V, yours) < 0);
        return new GitHubSince(yours, match, shown, newer.Count - shown.Count, complete, newest);
    }

    /// <summary>
    /// What's out since the version you have of a project you follow, from what's kept of it: its newest 10 releases — or its tags,
    /// when it has none. Pre-releases count when they're news for it.
    /// </summary>
    public static GitHubSince Since(GitHubFollow f, bool? withPre = null)
    {
        bool pre = withPre ?? f.Watch == GitHubWatch.Prereleases;
        return f.Releases.Count > 0
            ? Since(f.Releases, f.Have, pre, allRead: f.Releases.Count < 10)
            : Since(f.Tags.Select(t => new GitHubRelease { Tag = t.Name, PublishedAt = t.FoundAt }), f.Have, pre, allRead: f.Tags.Count < 10);
    }

    private static string Count(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";

    /// <summary>The panel's line under the version you have.</summary>
    public static string HaveText(GitHubSince s, string? have, bool tagsOnly = false)
    {
        var typed = (have ?? "").Trim();
        if (typed.Length == 0) return "";
        if (s.Yours == null) return $"“{typed}” isn't a version — type it as it's written on GitHub, like 1.4.2.";
        var what = tagsOnly ? "tag" : "release";
        if (s.Newest == null) return tagsOnly ? "Its tags have no version numbers to compare with." : "It has no releases with a version number yet.";
        if (!s.IsBehind)
        {
            var newestV = Of(s.Newest);
            if (newestV != null && Compare(s.Yours, newestV) > 0) return $"Newer than its newest {what} ({s.Newest.Tag}).";
            return $"You have the newest {what}" + (s.PreLeftOut > 0 ? $" — {Count(s.PreLeftOut, "pre-release")} since." : ".");
        }
        return (s.Complete ? "" : "At least ") + $"{Count(s.Newer.Count, what)} since yours — the newest is {s.Newer[0].Tag}"
               + (s.PreLeftOut > 0 ? $" (and {Count(s.PreLeftOut, "pre-release")})" : "") + (tagsOnly ? " (it has no releases, so no notes)." : ".");
    }

    /// <summary>The list's line: "You have 1.21 — 4 newer", "You have 1.22.3 — the newest" ("" when there's nothing to say).</summary>
    public static string RowText(GitHubSince s, string? have)
    {
        var typed = (have ?? "").Trim();
        if (typed.Length == 0 || s.Yours == null || s.Newest == null) return "";
        return s.IsBehind ? $"You have {typed} — {s.Newer.Count}{(s.Complete ? "" : "+")} newer" : $"You have {typed} — the newest";
    }

    /// <summary>A toast's end for a project you're behind on: " — you have 1.21".</summary>
    public static string Behind(GitHubFollow f) =>
        f.IsIssue || f.Have.Length == 0 ? "" : Since(f, withPre: true) is { Yours: not null, IsBehind: true } ? $" — you have {f.Have}" : "";

    /// <summary>Its notes speak of breaking changes.</summary>
    public static bool MentionsBreaking(string? notes) => !string.IsNullOrEmpty(notes) && Breaking().IsMatch(notes);

    /// <summary>
    /// A program's version, from its file (.exe or .dll): its product version ("1.6.0" of "1.6.0+3dfd27a"), else its file version;
    /// null when the file isn't there or has none.
    /// </summary>
    public static string? ProgramVersion(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            if (!File.Exists(path)) return null;
            var info = FileVersionInfo.GetVersionInfo(path);
            foreach (var raw in new[] { info.ProductVersion, info.FileVersion })
            {
                var s = (raw ?? "").Trim();
                int plus = s.IndexOf('+');
                if (plus > 0) s = s[..plus];
                s = s.Replace(", ", ".").Replace(',', '.');
                if (Parse(s) is { Parts.Count: >= 2 } v && v.Parts.Any(p => p > 0)) return v.Text;
            }
            if (info.ProductMajorPart + info.ProductMinorPart + info.ProductBuildPart + info.ProductPrivatePart > 0)
                return $"{info.ProductMajorPart}.{info.ProductMinorPart}.{info.ProductBuildPart}" + (info.ProductPrivatePart > 0 ? $".{info.ProductPrivatePart}" : "");
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }
}

public sealed partial class GitHubService
{
    /// <summary>Pages of 100 read at most for "everything since" (500 releases back).</summary>
    private const int SincePages = 5;
    /// <summary>A release's notes, kept whole up to this (characters) for "everything since".</summary>
    private const int SinceNotesLimit = 40000;

    /// <summary>2.0.0: the version you have of a project you follow — typed, or read from a program's file (<paramref name="from"/>).</summary>
    public async Task SetHaveAsync(GitHubFollow f, string? have, string? from)
    {
        var h = (have ?? "").Trim();
        if (h.Length > 60) h = h[..60];
        var p = (from ?? "").Trim();
        if (h == f.Have && p == f.HaveFrom) return;
        f.Have = h;
        f.HaveFrom = p;
        await SaveAndRaiseAsync();
    }

    /// <summary>The version you have, read again from its program (when it's there): true when it changed.</summary>
    internal static bool ReadHave(GitHubFollow f)
    {
        if (f.HaveFrom.Length == 0 || GitHubVersions.ProgramVersion(f.HaveFrom) is not { } v || v == f.Have) return false;
        f.Have = v;
        return true;
    }

    /// <summary>
    /// 2.0.0: its releases with their notes in full, newest first, 100 at a time — back to <paramref name="yours"/> (at most 500). Not
    /// kept: the page shows them while it's open. <c>AllRead</c>: that's every release it has.
    /// </summary>
    public async Task<(List<GitHubRelease>? Releases, bool AllRead, string? Problem)> ReadReleasesSinceAsync(GitHubFollow f, GitHubVersion yours)
    {
        await LoadAsync();
        if (!_web.IsAvailable) return (null, false, _web.Enabled ? "Satchel is offline" : "Online features are off (Settings → Sidebar & online)");
        var list = new List<GitHubRelease>();
        for (int page = 1; page <= SincePages; page++)
        {
            var (status, body, _, limited, last) = await SendHealthAsync($"/repos/{f.FullName}/releases?per_page=100&page={page}", FollowToken, null, null);
            if (body == null)
            {
                var problem = limited ? "GitHub's limit is used up for now — try again in a while" + (HasFollowToken ? "" : " (a token raises it: connect with one under Yours)")
                    : status == HttpStatusCode.NotFound ? $"GitHub doesn't have “{f.FullName}” any more — or it's private"
                    : status == 0 ? "Couldn't reach GitHub" : $"GitHub answered {(int)status}";
                return (list.Count > 0 ? list : null, false, problem);
            }
            var read = ReadReleases(body, notes: true, notesLimit: SinceNotesLimit).Where(r => !r.Draft).ToList();
            list.AddRange(read);
            bool allRead = read.Count < 100 || last <= page;
            // back to yours: it's there, or nothing on this page is newer (a project that mends older lines can mix them)
            var versions = read.Select(GitHubVersions.Of).Where(v => v != null).ToList();
            bool reached = versions.Any(v => GitHubVersions.Compare(v!, yours) == 0) || versions.Count > 0 && versions.All(v => GitHubVersions.Compare(v!, yours) <= 0);
            if (allRead || reached) return (list, allRead, null);
        }
        return (list, false, null);
    }
}
