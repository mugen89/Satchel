using System.ComponentModel.DataAnnotations.Schema;
using System.Text;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// A cheat sheet of your own: sections of "keys or command | what it does" rows, kept as plain text so it's quick to write.
/// <code>
/// # Section
/// Ctrl+Shift+P | Command palette
/// git status | What changed
/// &gt; A note shown under the section
/// </code>
/// </summary>
public partial class CheatSheet : Entity
{
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _description = "";
    [ObservableProperty][property: Encrypted] private string _content = "";
    [ObservableProperty][property: Encrypted] private string _tags = "";
    [ObservableProperty] private string _icon = "";
    [ObservableProperty] private string _color = "teal";
    /// <summary>Columns on the printed page (2–4).</summary>
    [ObservableProperty] private int _columns = 3;
    [ObservableProperty] private bool _isFavorite;
    [ObservableProperty] private double _sortOrder;
    /// <summary>The ready-made sheet it started from ("git", "docker"…), "" for your own.</summary>
    [ObservableProperty] private string _templateKey = "";
    /// <summary>The file it was brought in from ("Claude Code.md"; 1.5.17): the same file brought in again updates this sheet.</summary>
    [ObservableProperty][property: Encrypted] private string _source = "";

    [NotMapped] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "Untitled sheet" : Title;
    [NotMapped] public string DisplayIcon => string.IsNullOrEmpty(Icon) ? Core.Glyphs.CheatSheet : Icon;
    [NotMapped] public int RowCount => CheatSheetParser.Parse(Content).Sum(s => s.Rows.Count(r => r.Kind != CheatRowKind.Note));

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnIconChanged(string value) => OnPropertyChanged(nameof(DisplayIcon));
    partial void OnContentChanged(string value) => OnPropertyChanged(nameof(RowCount));
}

public enum CheatRowKind { Keys, Command, Term, Note }

/// <summary>One row of a sheet: the keys / command / term on the left and what it means on the right.</summary>
public sealed class CheatRow
{
    private string? _rightText;
    private IReadOnlyList<CheatSpan> _rightSpans = [];

    public CheatRowKind Kind { get; init; }
    public string Left { get; init; } = "";
    public string Right { get; init; } = "";
    /// <summary>Key combinations split into keycaps ("Ctrl", "Shift", "P"), with "or" / "/" between alternatives.</summary>
    public IReadOnlyList<CheatKey> Keys { get; init; } = [];
    public bool IsKeys => Kind == CheatRowKind.Keys;
    public bool IsCommand => Kind == CheatRowKind.Command;
    public bool IsTerm => Kind == CheatRowKind.Term;
    public bool IsNote => Kind == CheatRowKind.Note;

    /// <summary>The words on the right (a note's own words) without the marks of `code` and **bold** (1.5.17).</summary>
    public string RightText
    {
        get
        {
            if (_rightText == null) (_rightText, _rightSpans) = CheatInline.Read(IsNote ? Left : Right);
            return _rightText;
        }
    }

    /// <summary>The stretches of <see cref="RightText"/> that are code or bold.</summary>
    public IReadOnlyList<CheatSpan> RightSpans => RightText.Length > 0 ? _rightSpans : [];

    /// <summary>Both sides as one line of plain text.</summary>
    public string Line => IsNote ? RightText : RightText.Length == 0 ? Left : $"{Left} — {RightText}";
}

/// <summary>A stretch of a row's words that is `code` or **bold**.</summary>
public readonly record struct CheatSpan(int Start, int Length, bool IsCode);

/// <summary>A keycap, or a word between keycaps ("or", "then", "/").</summary>
public sealed record CheatKey(string Text, bool IsSeparator);

public sealed class CheatSection
{
    public string Title { get; init; } = "";
    public List<CheatRow> Rows { get; } = [];
    public bool HasTitle => Title.Length > 0;
}

/// <summary>`code` and **bold** inside a row's words (1.5.17). A lone backtick ("Ctrl+`") stays what it is.</summary>
public static class CheatInline
{
    public static (string Text, IReadOnlyList<CheatSpan> Spans) Read(string raw)
    {
        if (raw.IndexOf('`') < 0 && raw.IndexOf("**", StringComparison.Ordinal) < 0) return (raw, []);
        var sb = new StringBuilder(raw.Length);
        var spans = new List<CheatSpan>();
        int bold = -1;
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (c == '`' && CodeEnd(raw, i) is var end && end > i)
            {
                int start = sb.Length;
                int ticks = Ticks(raw, i);
                var inner = raw[(i + ticks)..(end - ticks + 1)].Trim();
                sb.Append(inner);
                spans.Add(new CheatSpan(start, inner.Length, true));
                i = end;
                continue;
            }
            if (c == '*' && i + 1 < raw.Length && raw[i + 1] == '*')
            {
                if (bold < 0 && i + 2 < raw.Length && raw[i + 2] is not (' ' or '*') && raw.IndexOf("**", i + 2, StringComparison.Ordinal) is > 0 and var close && raw[close - 1] != ' ')
                {
                    bold = sb.Length;
                    i++;
                    continue;
                }
                if (bold >= 0)
                {
                    spans.Add(new CheatSpan(bold, sb.Length - bold, false));
                    bold = -1;
                    i++;
                    continue;
                }
            }
            sb.Append(c);
        }
        return (sb.ToString(), spans);
    }

    /// <summary>How many backticks stand together here.</summary>
    public static int Ticks(string text, int at)
    {
        int n = 0;
        while (at + n < text.Length && text[at + n] == '`') n++;
        return n;
    }

    /// <summary>
    /// The last backtick of the code that starts here, or -1: an opening backtick follows a space, a bracket or nothing, a closing
    /// one is followed by a space, punctuation or nothing — so the key in "Ctrl+` or Alt+`" isn't taken for code.
    /// </summary>
    public static int CodeEnd(string text, int at)
    {
        if (at > 0 && !(char.IsWhiteSpace(text[at - 1]) || "([{<\"'“‘„/,;:–—·=→*".Contains(text[at - 1]) || (at > 1 && text[at - 1] == '+' && text[at - 2] == '`'))) return -1;
        int n = Ticks(text, at);
        for (int i = at + n; i < text.Length; i++)
        {
            if (text[i] != '`') continue;
            int m = Ticks(text, i);
            if (m == n && i > at + n && (i + m >= text.Length || char.IsWhiteSpace(text[i + m]) || char.IsPunctuation(text[i + m]) || "+=→<>|".Contains(text[i + m]))) return i + m - 1;
            i += m - 1;
        }
        return -1;
    }

    /// <summary>The text without the backticks around its code.</summary>
    public static string WithoutTicks(string text)
    {
        if (text.IndexOf('`') < 0) return text;
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '`' && CodeEnd(text, i) is var end && end > i)
            {
                int n = Ticks(text, i);
                sb.Append(text, i + n, end - n - (i + n) + 1);
                i = end;
                continue;
            }
            sb.Append(text[i]);
        }
        return sb.ToString();
    }
}

/// <summary>Reads and writes the plain-text format of a cheat sheet.</summary>
public static partial class CheatSheetParser
{
    private static readonly Dictionary<string, string> KeyNames = new[]
    {
        "Ctrl", "Control", "Alt", "Shift", "Win", "Cmd", "Command", "Option", "Opt", "Meta", "Super", "Fn", "Esc", "Escape", "Tab", "Enter", "Return",
        "Space", "Spacebar", "Backspace", "Delete", "Del", "Insert", "Ins", "Home", "End", "PgUp", "PgDn", "PageUp", "PageDown", "Up", "Down", "Left",
        "Right", "↑", "↓", "←", "→", "PrtSc", "PrintScreen", "CapsLock", "NumLock", "ScrollLock", "Menu", "Pause", "Break", "AltGr", "Plus", "Minus", "Wheel", "Click",
        "Middle-click", "Right-click", "Double-click", "Drag", "Scroll", "⌘", "⌥", "⇧", "⌃", "⏎", "↵", "⌫", "⇥", "␣"
    }.ToDictionary(k => k, StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> Modifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "Ctrl", "Control", "Alt", "Shift", "Win", "Cmd", "Command", "Option", "Opt", "Meta", "Super", "AltGr", "Fn"
    };

    private static readonly HashSet<string> Between = ["or", "then", "/", ",", "…", "...", "+", "to", "and", "·", "•", "&", "-", "–", "—"];

    /// <summary>Shell commands: their own (lower-case) names — "Find in files" is a term, "find . -name x" is a command.</summary>
    private static readonly HashSet<string> Tools =
    [
        "git", "docker", "kubectl", "npm", "npx", "pnpm", "yarn", "bun", "deno", "dotnet", "winget", "choco", "scoop", "pip", "pipx", "uv", "conda", "poetry", "python", "python3", "py", "node", "cd", "ls", "dir",
        "cat", "grep", "rg", "find", "curl", "wget", "ssh", "scp", "sftp", "rsync", "sudo", "apt", "apt-get", "dnf", "pacman", "brew", "wsl", "code", "cargo", "rustup", "go", "java", "javac", "mvn", "gradle",
        "psql", "mysql", "sqlite3", "redis-cli", "ffmpeg", "yt-dlp", "tar", "zip", "unzip", "chmod", "chown", "mkdir", "rmdir", "rm", "cp", "mv", "echo", "export", "set", "setx", "ipconfig", "ifconfig", "ping", "netstat",
        "tasklist", "taskkill", "sfc", "dism", "robocopy", "xcopy", "where", "which", "compose", "helm", "terraform", "az", "aws", "gcloud", "gh", "vim", "nano", "claude", "pwsh", "powershell", "cmd", "bash", "zsh", "make",
        "cmake", "tmux", "sed", "awk", "systemctl", "journalctl", "nslookup", "dig", "tracert", "kill", "adb", "php", "composer", "ruby", "gem", "perl", "lua", "nginx", "certbot", "openssl", "gpg", "ollama", "n8n"
    ];

    /// <summary>Lines read before (an edit leaves the rows it didn't touch as they are, so their cards stay as they are too).</summary>
    [ThreadStatic] private static Dictionary<string, CheatRow>? _lines;

    private static CheatRow Known(string key, Func<CheatRow> make)
    {
        var lines = _lines ??= new Dictionary<string, CheatRow>(StringComparer.Ordinal);
        if (lines.TryGetValue(key, out var row)) return row;
        if (lines.Count > 6000) lines.Clear();
        return lines[key] = make();
    }

    public static List<CheatSection> Parse(string? content)
    {
        var sections = new List<CheatSection>();
        CheatSection? current = null;
        foreach (var raw in (content ?? "").Replace("\r", "").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0 || line.Trim().Length == 0) continue;
            var trimmed = line.TrimStart();
            if (trimmed[0] == '#')
            {
                current = new CheatSection { Title = trimmed.TrimStart('#').Trim() };
                sections.Add(current);
                continue;
            }
            if (current == null)
            {
                current = new CheatSection();
                sections.Add(current);
            }
            current.Rows.Add(Known(trimmed, () => ParseRow(trimmed)));
        }
        // "R | Reply" beside "Ctrl+Enter | Send" is a key too (1.5.17)
        foreach (var section in sections) PlainKeys(section.Rows);
        return sections;
    }

    /// <summary>Single letters ("R", "J / K") are keys where the rows around them are keys, or where most rows are single letters.</summary>
    private static void PlainKeys(List<CheatRow> rows)
    {
        int plain = 0, rest = 0;
        bool keys = false;
        foreach (var r in rows)
        {
            if (r.IsKeys) keys = true;
            else if (r.IsTerm && IsPlainKeys(r.Left)) plain++;
            else if (!r.IsNote) rest++;
        }
        if (plain == 0 || (!keys && (plain < 4 || plain * 2 < rest * 3))) return;
        for (int i = 0; i < rows.Count; i++)
            if (rows[i] is { IsTerm: true } r && IsPlainKeys(r.Left))
                rows[i] = Known("\u0001" + r.Left + "\u0001" + r.Right, () => new CheatRow { Kind = CheatRowKind.Keys, Left = r.Left, Right = r.Right, Keys = SplitKeys(r.Left) });
    }

    public static CheatRow ParseRow(string line)
    {
        if (line.StartsWith('>')) return new CheatRow { Kind = CheatRowKind.Note, Left = line.TrimStart('>').Trim() };
        // `backticks` around the left side make it code, whatever is in it ("|" too)
        if (line[0] == '`' && QuotedLeft(line, out var quoted, out var rest)) return new CheatRow { Kind = CheatRowKind.Command, Left = quoted, Right = rest };
        int bar = FindSeparator(line);
        string raw = (bar >= 0 ? line[..bar] : line).Trim();
        string left = CheatInline.WithoutTicks(raw);
        // a sentence with `code` in it
        if (bar < 0 && left.Length != raw.Length && !LooksLikeKeys(left)) return new CheatRow { Kind = CheatRowKind.Note, Left = raw };
        string right = bar >= 0 ? line[(bar + 1)..].Trim() : "";
        if (LooksLikeKeys(left)) return new CheatRow { Kind = CheatRowKind.Keys, Left = left, Right = right, Keys = SplitKeys(left) };
        if (LooksLikeCommand(left)) return new CheatRow { Kind = CheatRowKind.Command, Left = left, Right = right };
        return bar < 0 ? new CheatRow { Kind = CheatRowKind.Note, Left = line.Trim() } : new CheatRow { Kind = CheatRowKind.Term, Left = left, Right = right };
    }

    /// <summary>A left side all in backticks: what's between them, and what's after the separator. Two backticks let one be inside.</summary>
    private static bool QuotedLeft(string line, out string left, out string right)
    {
        left = right = "";
        int n = CheatInline.Ticks(line, 0);
        for (int i = n; i < line.Length; i++)
        {
            if (line[i] != '`') continue;
            int m = CheatInline.Ticks(line, i);
            if (m == n && i > n)
            {
                var after = line[(i + m)..];
                var gap = after.TrimStart(' ');
                bool ends = gap.Length == 0, bar = gap.Length > 0 && (gap[0] == '\t' || (gap[0] == '|' && after.Length > gap.Length && (gap.Length == 1 || gap[1] is ' ' or '\t')));
                if (ends || bar)
                {
                    left = line[n..i].TrimEnd();
                    if (n > 1 && left.StartsWith(' ')) left = left[1..];
                    // "`a` or `b`": two pieces of code, not one with backticks in it
                    if (n == 1 && left.Contains('`')) left = left.Replace("`", "");
                    right = ends ? "" : gap[1..].Trim();
                    return left.Trim().Length > 0;
                }
            }
            i += m - 1;
        }
        return false;
    }

    /// <summary>The first " | " (or a tab) that isn't inside backticks — "|" alone can be part of a command.</summary>
    internal static int FindSeparator(string line)
    {
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '`' && CheatInline.CodeEnd(line, i) is var end && end > i) { i = end; continue; }
            if (c == '\t' && i > 0) return i;
            if (c == '|' && i > 0 && line[i - 1] == ' ' && (i == line.Length - 1 || line[i + 1] is ' ' or '\t')) return i;
        }
        return -1;
    }

    /// <summary>"Ctrl+Shift+P", "Alt+F4", "F5", "Ctrl+K Ctrl+S", "Ctrl+B / I / U", "Win+Shift+S or PrtSc", "⌘⇧P".</summary>
    public static bool LooksLikeKeys(string text)
    {
        if (text.Length is 0 or > 60) return false;
        var tokens = Tokens(text);
        if (tokens.Count == 0 || tokens[0].IsSeparator) return false;
        bool named = false;
        int keys = 0;
        foreach (var t in tokens)
        {
            if (t.IsSeparator) continue;
            keys++;
            var k = t.Text;
            if (KeyNames.ContainsKey(k) || IsFunctionKey(k)) { named = true; continue; }
            if (!IsShortKey(k)) return false;
        }
        return named || (keys >= 2 && text.Contains('+'));
    }

    /// <summary>A letter, a digit, a symbol, or a few symbols ("[", "[[", "1…9").</summary>
    private static bool IsShortKey(string k) => k.Length == 1 || (k.Length <= 3 && k.All(ch => !char.IsLetter(ch)));

    /// <summary>Only single keys ("R", "J / K", "1 … 9"): keys when the rows around it are.</summary>
    private static bool IsPlainKeys(string text)
    {
        if (text.Length is 0 or > 24) return false;
        var tokens = Tokens(text);
        return tokens.Count > 0 && !tokens[0].IsSeparator && tokens.All(t => t.IsSeparator || IsShortKey(t.Text) || KeyNames.ContainsKey(t.Text) || IsFunctionKey(t.Text));
    }

    private static bool IsFunctionKey(string k) => k.Length is 2 or 3 && (k[0] is 'F' or 'f') && int.TryParse(k[1..], out var n) && n is >= 1 and <= 24;

    public static IReadOnlyList<CheatKey> SplitKeys(string text) => Tokens(text);

    private static List<CheatKey> Tokens(string text)
    {
        var list = new List<CheatKey>();
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            // "Ctrl + -": after a plus, a symbol is the key itself
            bool afterPlus = list.Count > 0 && list[^1] is { IsSeparator: true, Text: "+" };
            if (Between.Contains(word) && !(afterPlus && word.Length == 1))
            {
                list.Add(new CheatKey(word, true));
                continue;
            }
            // "q, Esc" and "Ctrl+P/Ctrl+N": the comma and the slash are between keys
            var rest = word;
            bool comma = rest.Length > 1 && rest[^1] is ',' or ';' && rest[^2] != '+';
            if (comma) rest = rest[..^1];
            var pieces = rest.Split('/');
            if (pieces.Length == 1 || pieces.Any(p => p.Length == 0 || p.EndsWith('+')) || !pieces.All(IsCombination)) pieces = [rest];
            for (int i = 0; i < pieces.Length; i++)
            {
                if (i > 0) list.Add(new CheatKey("/", true));
                AddCombination(list, pieces[i]);
            }
            if (comma) list.Add(new CheatKey(",", true));
        }
        // Keys that end in "+" (separator) are a typo; drop dangling separators.
        while (list.Count > 0 && list[^1].IsSeparator) list.RemoveAt(list.Count - 1);
        return list;
    }

    /// <summary>"Ctrl+Shift+P" → Ctrl, Shift, P (a lone "+" key is written "Plus" or "Ctrl++").</summary>
    private static List<string> Parts(string word)
    {
        var parts = new List<string>();
        var sb = new StringBuilder();
        foreach (char c in word)
        {
            if (c == '+' && sb.Length > 0)
            {
                parts.Add(sb.ToString());
                sb.Clear();
                continue;
            }
            sb.Append(c);
        }
        if (sb.Length > 0) parts.Add(sb.ToString());
        return parts;
    }

    private static bool IsCombination(string word) => Parts(word).All(p => IsShortKey(p) || KeyNames.ContainsKey(p) || IsFunctionKey(p));

    private static void AddCombination(List<CheatKey> list, string word)
    {
        var parts = Parts(word);
        for (int i = 0; i < parts.Count; i++)
        {
            if (i > 0) list.Add(new CheatKey("+", true));
            AddKeys(list, parts[i]);
        }
    }

    private static void AddKeys(List<CheatKey> list, string part)
    {
        if (KeyNames.TryGetValue(part, out var name)) { list.Add(new CheatKey(name, false)); return; }
        // "Ctrl-C", "Shift-Tab"
        int dash = part.IndexOf('-');
        if (dash > 0 && dash < part.Length - 1 && Modifiers.Contains(part[..dash]))
        {
            var pieces = part.Split('-', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < pieces.Length; i++)
            {
                if (i > 0) list.Add(new CheatKey("+", true));
                list.Add(new CheatKey(KeyNames.TryGetValue(pieces[i], out var n) ? n : pieces[i], false));
            }
            return;
        }
        // "⌘⇧P"
        int mac = 0;
        while (mac < part.Length - 1 && part[mac] is '⌘' or '⌥' or '⇧' or '⌃') mac++;
        for (int i = 0; i < mac; i++) list.Add(new CheatKey(part[i].ToString(), false));
        var key = part[mac..];
        list.Add(new CheatKey(KeyNames.TryGetValue(key, out var known) ? known : key, false));
    }

    /// <summary>Shell commands, code, formulas, file names: shown in a monospaced font and copied with one click.</summary>
    public static bool LooksLikeCommand(string text)
    {
        if (text.Length == 0) return false;
        char c = text[0];
        if (c is '=' or '$' or '-' or '.' or '/') return true;
        if (c is '@' or '!' or '~' or '%' && text.Length > 1 && text[1] != ' ') return true;
        if (text.Contains("::") || text.Contains("()") || text.Contains("=>") || text.Contains("&&") || text.Contains(" | ") || text.Contains("${") || text.Contains("$(")) return true;
        int space = text.IndexOf(' ');
        var first = space < 0 ? text : text[..space];
        if (Tools.Contains(first)) return true;
        return CommandShape().IsMatch(text);
    }

    /// <summary>
    /// PowerShell verbs (Get-ChildItem), SQL, functions (VLOOKUP(…)), options (--help), paths, HTML tags, SOME_VARIABLE, file names.
    /// </summary>
    [GeneratedRegex(@"^[A-Z][a-z]+-[A-Z][A-Za-z]+(\s|$)|^(SELECT|INSERT|UPDATE|DELETE|CREATE|ALTER|DROP|WITH)\b|^[A-Z][A-Z0-9.]*\(|(^|\s)--[a-z]|^[A-Za-z]:\\|^</?[A-Za-z][^>]*>$|^[A-Z][A-Z0-9]*(_[A-Z0-9]+)+(=\S*)?$|^(?![A-Z][a-z]+\.js$)[\w./~*-]+\.(md|json|jsonc|ya?ml|toml|ini|cfg|conf|xml|html|css|js|ts|tsx|py|cs|xaml|csproj|sln|sh|ps1|bat|cmd|txt|log|exe|env)$")]
    private static partial Regex CommandShape();

    /// <summary>Rows that match a search (every word somewhere in the row or its section title).</summary>
    public static bool Matches(CheatRow row, string sectionTitle, IReadOnlyList<string> terms)
    {
        foreach (var t in terms)
            if (!row.Left.Contains(t, StringComparison.OrdinalIgnoreCase) && !row.RightText.Contains(t, StringComparison.OrdinalIgnoreCase)
                && !sectionTitle.Contains(t, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    /// <summary>
    /// A row's line in the text format: the left side goes in backticks when it would be read as something else (a section, a
    /// note, two columns), or when it's code that doesn't look like it.
    /// </summary>
    public static string ToLine(string left, string right, bool isCode = false)
    {
        left = left.Trim().Replace('\t', ' ');
        right = OneLine(right);
        bool quote = left.Length > 0 && (left[0] is '#' or '>' or '`' || left.Contains(" | ") || left.EndsWith(" |", StringComparison.Ordinal) || left.StartsWith("| ", StringComparison.Ordinal)
                                         || (isCode && !LooksLikeCommand(left)));
        if (quote) left = left.Contains('`') ? "`` " + left + " ``" : "`" + left + "`";
        return right.Length == 0 ? left : left + " | " + right;
    }

    private static string OneLine(string text) => WhiteSpace().Replace(text, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    /// <summary>Satchel's own shortcuts (the F1 cheat sheet) in the same text format.</summary>
    public static string FromShortcuts(IEnumerable<Core.ShortcutGroup> groups)
    {
        var sb = new StringBuilder();
        foreach (var g in groups)
        {
            sb.Append("# ").AppendLine(g.Title);
            foreach (var e in g.Items) sb.Append(e.Keys).Append(" | ").AppendLine(e.Action);
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
