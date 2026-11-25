using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Satchel.Services;

public enum CodeToken { Text, Comment, String, Number, Keyword, Type, Function, Variable, Tag, Attribute, Placeholder }

/// <summary>
/// Syntax highlighting for snippets and cheat sheets: comments, strings, numbers, keywords, types, function calls,
/// variables ($x, %X%), HTML / XML tags and JSON keys, per language — plus <c>{{blanks}}</c> to fill in.
/// </summary>
public static partial class CodeHighlighter
{
    public static IReadOnlyList<(string Value, string Label)> Languages { get; } =
    [
        ("", "Plain text"), ("csharp", "C#"), ("python", "Python"), ("javascript", "JavaScript"), ("typescript", "TypeScript"),
        ("powershell", "PowerShell"), ("bash", "Bash / shell"), ("cmd", "Command prompt"), ("sql", "SQL"), ("json", "JSON"),
        ("yaml", "YAML"), ("html", "HTML"), ("xml", "XML / XAML"), ("css", "CSS"), ("markdown", "Markdown"), ("java", "Java"),
        ("cpp", "C / C++"), ("go", "Go"), ("rust", "Rust"), ("php", "PHP"), ("ruby", "Ruby"), ("kotlin", "Kotlin"),
        ("swift", "Swift"), ("lua", "Lua"), ("dockerfile", "Dockerfile"), ("ini", "INI / TOML"), ("regex", "Regex"), ("excel", "Excel formula")
    ];

    public static string LanguageName(string? value) =>
        string.IsNullOrEmpty(value) ? "" : Languages.FirstOrDefault(l => l.Value == value).Label ?? value;

    /// <summary>A language from a file extension or a fence name ("ps1", "sh", "js"…).</summary>
    public static string Normalize(string? name)
    {
        var n = (name ?? "").Trim().ToLowerInvariant();
        return n switch
        {
            "cs" or "c#" => "csharp",
            "py" => "python",
            "js" or "jsx" or "node" => "javascript",
            "ts" or "tsx" => "typescript",
            "ps" or "ps1" or "pwsh" => "powershell",
            "sh" or "shell" or "zsh" => "bash",
            "bat" or "batch" => "cmd",
            "yml" => "yaml",
            "htm" => "html",
            "xaml" => "xml",
            "md" => "markdown",
            "c" or "c++" or "h" or "hpp" => "cpp",
            "rs" => "rust",
            "rb" => "ruby",
            "kt" => "kotlin",
            "toml" => "ini",
            "docker" => "dockerfile",
            _ => Languages.Any(l => l.Value == n) ? n : ""
        };
    }

    private static readonly Dictionary<string, HashSet<string>> KeywordSets = new()
    {
        ["csharp"] = Set("abstract as async await base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false finally fixed float for foreach get goto if implicit in init int interface internal is lock long namespace new null object operator out override params partial private protected public readonly record ref required return sbyte sealed set short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using value var virtual void volatile when where while with yield"),
        ["java"] = Set("abstract assert boolean break byte case catch char class const continue default do double else enum extends final finally float for if implements import instanceof int interface long native new null package private protected public return short static super switch synchronized this throw throws transient true false try var void volatile while record"),
        ["javascript"] = Set("async await break case catch class const continue debugger default delete do else export extends false finally for from function get if import in instanceof let new null of return set static super switch this throw true try typeof undefined var void while with yield"),
        ["typescript"] = Set("abstract any as async await boolean break case catch class const constructor continue declare default delete do else enum export extends false finally for from function get if implements import in infer instanceof interface keyof let module namespace never new null number object of private protected public readonly return set static string super switch symbol this throw true try type typeof undefined unknown var void while"),
        ["python"] = Set("and as assert async await break class continue def del elif else except False finally for from global if import in is lambda None nonlocal not or pass raise return True try while with yield match case self print len range"),
        ["powershell"] = Set("begin break catch class continue data default do dynamicparam else elseif end enum exit filter finally for foreach function if in param process return switch throw trap try until using while -eq -ne -gt -ge -lt -le -like -notlike -match -notmatch -contains -notcontains -in -notin -and -or -not -is -isnot -replace -split -join"),
        ["bash"] = Set("if then else elif fi case esac for select while until do done in function time return local export readonly declare unset shift exit echo cd ls grep sed awk cat sudo source alias set true false"),
        ["cmd"] = Set("echo set if else for in do goto call exit not exist defined errorlevel rem setlocal endlocal pause cd dir copy del move ren md rd start"),
        ["sql"] = Set("select from where insert into values update set delete join left right inner outer full cross on group by order having limit offset as and or not null is in exists between like distinct union all create table view index drop alter add column primary key foreign references default case when then else end with returning count sum avg min max cast coalesce true false asc desc"),
        ["go"] = Set("break case chan const continue default defer else fallthrough for func go goto if import interface map package range return select struct switch type var true false nil"),
        ["rust"] = Set("as async await break const continue crate dyn else enum extern false fn for if impl in let loop match mod move mut pub ref return self Self static struct super trait true type unsafe use where while"),
        ["cpp"] = Set("auto bool break case catch char class const constexpr continue default delete do double else enum explicit extern false float for friend goto if inline int long namespace new nullptr operator private protected public return short signed sizeof static struct switch template this throw true try typedef typename union unsigned using virtual void volatile while include define"),
        ["php"] = Set("abstract and array as break callable case catch class clone const continue declare default do echo else elseif empty enddeclare endfor endforeach endif endswitch endwhile extends final finally fn for foreach function global goto if implements include instanceof insteadof interface isset list match namespace new or print private protected public readonly require return static switch throw trait try unset use var while xor yield true false null"),
        ["ruby"] = Set("alias and begin break case class def defined? do else elsif end ensure false for if in module next nil not or redo rescue retry return self super then true undef unless until when while yield puts require"),
        ["kotlin"] = Set("as break class continue do else false for fun if in interface is null object package return super this throw true try typealias val var when while data sealed override private public internal open"),
        ["swift"] = Set("associatedtype class deinit enum extension fileprivate func import init inout internal let open operator private protocol public rethrows static struct subscript typealias var break case continue default defer do else fallthrough for guard if in repeat return switch where while as false is nil self Self super throw throws true try"),
        ["lua"] = Set("and break do else elseif end false for function goto if in local nil not or repeat return then true until while"),
        ["css"] = Set("important inherit initial unset auto none"),
        ["yaml"] = Set("true false null yes no on off"),
        ["json"] = Set("true false null"),
        ["dockerfile"] = Set("FROM RUN CMD LABEL EXPOSE ENV ADD COPY ENTRYPOINT VOLUME USER WORKDIR ARG ONBUILD STOPSIGNAL HEALTHCHECK SHELL AS"),
        ["excel"] = Set("TRUE FALSE"),
    };

    private static HashSet<string> Set(string words) => new(words.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

    [GeneratedRegex(@"\{\{[^{}]+\}\}")]
    private static partial Regex PlaceholderRegex();

    // One pattern per family; named groups say what a match is.
    [GeneratedRegex(@"(?<comment>//[^\n]*|/\*[\s\S]*?\*/)|(?<string>@?""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])*'|`(?:\\.|[^`\\])*`)|(?<number>\b0x[0-9a-fA-F]+\b|\b\d+(?:\.\d+)?[fFdDmMlLuU]?\b)|(?<word>\b[A-Za-z_][A-Za-z0-9_]*\b)")]
    private static partial Regex CLike();

    [GeneratedRegex(@"(?<comment>#[^\n]*)|(?<string>""""""[\s\S]*?""""""|'''[\s\S]*?'''|[rRbBfF]?""(?:\\.|[^""\\\n])*""|[rRbBfF]?'(?:\\.|[^'\\\n])*')|(?<number>\b\d+(?:\.\d+)?\b)|(?<var>\$\{?[A-Za-z_][A-Za-z0-9_:]*\}?|\$\d)|(?<word>-?\b[A-Za-z_][A-Za-z0-9_\-]*\b)")]
    private static partial Regex HashLike();

    [GeneratedRegex(@"(?<comment>^\s*(?:rem\b|::)[^\n]*)|(?<string>""[^""\n]*"")|(?<var>%[A-Za-z0-9_~:]+%?|!\w+!)|(?<number>\b\d+\b)|(?<word>\b[A-Za-z_][A-Za-z0-9_]*\b)", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex CmdLike();

    [GeneratedRegex(@"(?<comment>--[^\n]*|/\*[\s\S]*?\*/)|(?<string>'(?:''|[^'])*'|""[^""]*"")|(?<number>\b\d+(?:\.\d+)?\b)|(?<word>\b[A-Za-z_][A-Za-z0-9_]*\b)")]
    private static partial Regex SqlLike();

    [GeneratedRegex(@"(?<comment><!--[\s\S]*?-->)|(?<tag></?[A-Za-z][\w:.-]*|/?>)|(?<attr>\b[\w:.-]+(?=\s*=))|(?<string>""[^""]*""|'[^']*')")]
    private static partial Regex MarkupLike();

    [GeneratedRegex(@"(?<attr>""(?:\\.|[^""\\])*""(?=\s*:))|(?<string>""(?:\\.|[^""\\])*"")|(?<number>-?\b\d+(?:\.\d+)?(?:[eE][+-]?\d+)?\b)|(?<word>\b(?:true|false|null)\b)")]
    private static partial Regex JsonLike();

    [GeneratedRegex(@"(?<comment>/\*[\s\S]*?\*/)|(?<string>""[^""]*""|'[^']*')|(?<attr>[\w-]+(?=\s*:))|(?<number>-?\b\d+(?:\.\d+)?(?:px|em|rem|%|vh|vw|s|ms|deg)?\b|#[0-9a-fA-F]{3,8}\b)|(?<tag>[.#]?[A-Za-z_][\w-]*(?=[^{};]*\{))")]
    private static partial Regex CssLike();

    [GeneratedRegex(@"(?<comment>#[^\n]*)|(?<attr>^\s*-?\s*[\w.-]+(?=\s*:))|(?<string>""(?:\\.|[^""\\])*""|'[^']*')|(?<number>\b\d+(?:\.\d+)?\b)|(?<word>\b[A-Za-z_]+\b)", RegexOptions.Multiline)]
    private static partial Regex YamlLike();

    [GeneratedRegex(@"(?<comment>^\s*[;#][^\n]*)|(?<tag>^\s*\[[^\]\n]+\])|(?<attr>^\s*[\w.-]+(?=\s*=))|(?<string>""[^""\n]*""|'[^'\n]*')|(?<number>\b\d+(?:\.\d+)?\b)", RegexOptions.Multiline)]
    private static partial Regex IniLike();

    [GeneratedRegex(@"(?<comment>^#{1,6}\s[^\n]*)|(?<string>`[^`\n]+`|\*\*[^*\n]+\*\*)|(?<tag>^\s*(?:[-*+]|\d+\.)\s)|(?<attr>\[[^\]\n]+\]\([^)\n]+\))", RegexOptions.Multiline)]
    private static partial Regex MarkdownLike();

    [GeneratedRegex(@"(?<string>""[^""]*"")|(?<func>\b[A-Z][A-Z0-9.]*(?=\())|(?<var>\$?[A-Z]{1,3}\$?\d+(?::\$?[A-Z]{1,3}\$?\d+)?)|(?<number>\b\d+(?:\.\d+)?%?)")]
    private static partial Regex ExcelLike();

    [GeneratedRegex(@"(?<string>\[[^\]\n]*\])|(?<var>\\[dDwWsSbBnrt]|\\.)|(?<keyword>[()|?*+{}^$])")]
    private static partial Regex RegexLike();

    /// <summary>Splits code into coloured pieces.</summary>
    public static List<(string Text, CodeToken Kind)> Tokenize(string code, string? language)
    {
        var lang = Normalize(language);
        var result = new List<(string, CodeToken)>();
        if (string.IsNullOrEmpty(code)) return result;
        // Blanks to fill in win over everything else, so they always stand out.
        int at = 0;
        foreach (Match p in PlaceholderRegex().Matches(code))
        {
            if (p.Index > at) TokenizePlain(code[at..p.Index], lang, result);
            result.Add((p.Value, CodeToken.Placeholder));
            at = p.Index + p.Length;
        }
        if (at < code.Length) TokenizePlain(code[at..], lang, result);
        return result;
    }

    private static void TokenizePlain(string code, string lang, List<(string, CodeToken)> result)
    {
        Regex? regex = lang switch
        {
            "" => null,
            "python" or "bash" or "powershell" or "ruby" or "dockerfile" => HashLike(),
            "cmd" => CmdLike(),
            "sql" => SqlLike(),
            "html" or "xml" => MarkupLike(),
            "json" => JsonLike(),
            "css" => CssLike(),
            "yaml" => YamlLike(),
            "ini" => IniLike(),
            "markdown" => MarkdownLike(),
            "excel" => ExcelLike(),
            "regex" => RegexLike(),
            _ => CLike()
        };
        if (regex == null)
        {
            result.Add((code, CodeToken.Text));
            return;
        }
        var keywords = KeywordSets.GetValueOrDefault(lang);
        bool caseInsensitive = lang is "sql" or "cmd" or "powershell";
        int last = 0;
        foreach (Match m in regex.Matches(code))
        {
            if (m.Length == 0) continue;
            if (m.Index > last) result.Add((code[last..m.Index], CodeToken.Text));
            CodeToken kind = CodeToken.Text;
            if (m.Groups["comment"].Success) kind = CodeToken.Comment;
            else if (m.Groups["string"].Success) kind = CodeToken.String;
            else if (m.Groups["number"].Success) kind = CodeToken.Number;
            else if (m.Groups["var"].Success) kind = CodeToken.Variable;
            else if (m.Groups["tag"].Success) kind = CodeToken.Tag;
            else if (m.Groups["attr"].Success) kind = CodeToken.Attribute;
            else if (m.Groups["func"].Success) kind = CodeToken.Function;
            else if (m.Groups["keyword"].Success) kind = CodeToken.Keyword;
            else if (m.Groups["word"].Success)
            {
                var w = m.Value;
                bool isKeyword = keywords != null && (keywords.Contains(w) || (caseInsensitive && keywords.Contains(w.ToLowerInvariant())));
                if (isKeyword) kind = CodeToken.Keyword;
                else if (lang == "powershell" && Regex.IsMatch(w, @"^[A-Z][a-z]+-[A-Z]\w+$")) kind = CodeToken.Function; // Get-ChildItem
                else if (NextNonSpace(code, m.Index + m.Length) == '(') kind = CodeToken.Function;
                else if (lang is "csharp" or "java" or "typescript" or "kotlin" or "swift" or "go" or "rust" or "cpp" && w.Length > 1 && char.IsUpper(w[0]) && w.Any(char.IsLower))
                    kind = CodeToken.Type;
                else if (lang is "powershell" && w.StartsWith('-') && w.Length > 1) kind = CodeToken.Attribute; // -Path
            }
            result.Add((m.Value, kind));
            last = m.Index + m.Length;
        }
        if (last < code.Length) result.Add((code[last..], CodeToken.Text));
    }

    private static char NextNonSpace(string s, int from)
    {
        for (int i = from; i < s.Length; i++) if (s[i] != ' ') return s[i];
        return '\0';
    }

    /// <summary>The colour of a kind of token (none of them purple), for light or dark themes.</summary>
    public static Brush? BrushFor(CodeToken kind, bool dark) => kind switch
    {
        CodeToken.Comment => Frozen(dark ? "#7F8C8D" : "#6A737D"),
        CodeToken.String => Frozen(dark ? "#98C379" : "#0A7F46"),
        CodeToken.Number => Frozen(dark ? "#E5A75C" : "#B35C00"),
        CodeToken.Keyword => Frozen(dark ? "#61AFEF" : "#005CC5"),
        CodeToken.Type => Frozen(dark ? "#4FC1C9" : "#0F7C86"),
        CodeToken.Function => Frozen(dark ? "#E5C07B" : "#8A6100"),
        CodeToken.Variable => Frozen(dark ? "#F28B82" : "#C2185B"),
        CodeToken.Tag => Frozen(dark ? "#56B6C2" : "#116D8A"),
        CodeToken.Attribute => Frozen(dark ? "#E06C75" : "#B4232C"),
        _ => null
    };

    private static readonly Dictionary<string, SolidColorBrush> Cache = new();

    private static SolidColorBrush Frozen(string hex)
    {
        if (Cache.TryGetValue(hex, out var b)) return b;
        b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        Cache[hex] = b;
        return b;
    }

    /// <summary>Runs for a TextBlock: coloured code, blanks as accent chips.</summary>
    public static IEnumerable<Inline> Inlines(string code, string? language, bool dark, Brush? placeholderBackground = null, Brush? placeholderForeground = null)
    {
        foreach (var (text, kind) in Tokenize(code, language))
        {
            if (kind == CodeToken.Placeholder)
            {
                yield return new Run(text) { Background = placeholderBackground, Foreground = placeholderForeground, FontWeight = FontWeights.SemiBold };
                continue;
            }
            var run = new Run(text);
            if (BrushFor(kind, dark) is { } brush) run.Foreground = brush;
            if (kind == CodeToken.Comment) run.FontStyle = FontStyles.Italic;
            yield return run;
        }
    }
}

/// <summary>
/// <c>c:CodeView.Code</c> + <c>c:CodeView.Language</c> on a TextBlock: shows the code highlighted, and redraws when the
/// theme switches between light and dark. <c>MaxLines</c> keeps card previews short.
/// </summary>
public static class CodeView
{
    public static readonly DependencyProperty CodeProperty = DependencyProperty.RegisterAttached(
        "Code", typeof(string), typeof(CodeView), new PropertyMetadata(null, OnChanged));
    public static string? GetCode(DependencyObject o) => (string?)o.GetValue(CodeProperty);
    public static void SetCode(DependencyObject o, string? v) => o.SetValue(CodeProperty, v);

    public static readonly DependencyProperty LanguageProperty = DependencyProperty.RegisterAttached(
        "Language", typeof(string), typeof(CodeView), new PropertyMetadata(null, OnChanged));
    public static string? GetLanguage(DependencyObject o) => (string?)o.GetValue(LanguageProperty);
    public static void SetLanguage(DependencyObject o, string? v) => o.SetValue(LanguageProperty, v);

    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(CodeView), new PropertyMetadata(false));

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb) return;
        Render(tb);
        if (!(bool)tb.GetValue(HookedProperty))
        {
            tb.SetValue(HookedProperty, true);
            void OnTheme(object? s, System.ComponentModel.PropertyChangedEventArgs a)
            {
                if (a.PropertyName == nameof(ThemeState.IsDark)) tb.Dispatcher.BeginInvoke(() => Render(tb));
            }
            tb.Loaded += (_, _) => { ThemeState.Instance.PropertyChanged -= OnTheme; ThemeState.Instance.PropertyChanged += OnTheme; };
            tb.Unloaded += (_, _) => ThemeState.Instance.PropertyChanged -= OnTheme;
        }
    }

    private static void Render(TextBlock tb)
    {
        tb.Inlines.Clear();
        var code = GetCode(tb) ?? "";
        var bg = tb.TryFindResource("AccentSubtleBrush") as Brush;
        var fg = tb.TryFindResource("AccentTextBrush") as Brush;
        tb.Inlines.AddRange(CodeHighlighter.Inlines(code, GetLanguage(tb), ThemeState.Instance.IsDark, bg, fg));
    }
}
