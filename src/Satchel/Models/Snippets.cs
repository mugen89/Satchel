using System.ComponentModel.DataAnnotations.Schema;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

public enum SnippetKind { Code = 0, Command = 1, Prompt = 2, Text = 3 }

/// <summary>
/// A snippet: code, a shell command, an AI prompt or a bit of text you paste often. <c>{{name}}</c> marks a blank you fill
/// in before copying (<c>{{name:default}}</c>, or <c>{{name|one|two}}</c> for a choice).
/// </summary>
public partial class Snippet : Entity
{
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _body = "";
    [ObservableProperty][property: Encrypted] private string _description = "";
    [ObservableProperty][property: Encrypted] private string _tags = "";
    [ObservableProperty][property: Encrypted] private string _folder = "";
    [ObservableProperty] private SnippetKind _kind;
    /// <summary>Highlighting language ("csharp", "python", "powershell", "bash", "sql", "json"…); "" = plain text.</summary>
    [ObservableProperty] private string _language = "";
    [ObservableProperty] private bool _isFavorite;
    [ObservableProperty] private int _useCount;
    [ObservableProperty] private DateTime? _lastUsedAt;
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private string _color = "slate";

    [NotMapped] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "Untitled" : Title;
    [NotMapped] public IReadOnlyList<string> TagList => Note.SplitTags(Tags);
    [NotMapped] public bool HasTags => TagList.Count > 0;
    [NotMapped] public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    [NotMapped] public IReadOnlyList<SnippetVariable> Variables => SnippetVariable.Parse(Body);
    [NotMapped] public bool HasVariables => Variables.Count > 0;
    [NotMapped] public string KindName => KindTitle(Kind);
    [NotMapped] public string KindGlyph => Glyph(Kind);
    [NotMapped] public string LanguageName => Services.CodeHighlighter.LanguageName(Language);
    [NotMapped] public bool HasLanguage => Language.Length > 0;
    /// <summary>The first lines, for cards.</summary>
    [NotMapped] public string Preview
    {
        get
        {
            var lines = Body.Replace("\r", "").Split('\n');
            var text = string.Join("\n", lines.Take(8));
            if (text.Length > 600) text = text[..600];
            return lines.Length > 8 ? text + "\n…" : text;
        }
    }

    public static string KindTitle(SnippetKind kind) => kind switch
    {
        SnippetKind.Command => "Command",
        SnippetKind.Prompt => "Prompt",
        SnippetKind.Text => "Text",
        _ => "Code"
    };

    public static string Glyph(SnippetKind kind) => kind switch
    {
        SnippetKind.Command => Core.Glyphs.Terminal,
        SnippetKind.Prompt => Core.Glyphs.Sparkle,
        SnippetKind.Text => Core.Glyphs.Document,
        _ => Core.Glyphs.Code
    };

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnTagsChanged(string value) { OnPropertyChanged(nameof(TagList)); OnPropertyChanged(nameof(HasTags)); }
    partial void OnDescriptionChanged(string value) => OnPropertyChanged(nameof(HasDescription));
    partial void OnBodyChanged(string value)
    {
        OnPropertyChanged(nameof(Variables));
        OnPropertyChanged(nameof(HasVariables));
        OnPropertyChanged(nameof(Preview));
    }
    partial void OnKindChanged(SnippetKind value) { OnPropertyChanged(nameof(KindName)); OnPropertyChanged(nameof(KindGlyph)); }
    partial void OnLanguageChanged(string value) { OnPropertyChanged(nameof(LanguageName)); OnPropertyChanged(nameof(HasLanguage)); }
}

/// <summary>A blank in a snippet: <c>{{name}}</c>, <c>{{name:default}}</c> or <c>{{name|a|b|c}}</c>.</summary>
public sealed partial class SnippetVariable : ObservableObject
{
    public SnippetVariable(string name, string defaultValue, IReadOnlyList<string> options)
    {
        Name = name;
        Default = defaultValue;
        Options = options;
        _value = options.Count > 0 ? options[0] : defaultValue;
    }

    public string Name { get; }
    public string Default { get; }
    public IReadOnlyList<string> Options { get; }
    public bool IsChoice => Options.Count > 0;
    public bool IsLong => Name.Contains("text", StringComparison.OrdinalIgnoreCase) || Name.Contains("code", StringComparison.OrdinalIgnoreCase)
                          || Name.Contains("content", StringComparison.OrdinalIgnoreCase) || Name.Contains("paste", StringComparison.OrdinalIgnoreCase);
    [ObservableProperty] private string _value;

    [GeneratedRegexAttribute(@"\{\{\s*([^{}:|]+?)\s*(?::([^{}|]*?))?(?:\|([^{}]*))?\s*\}\}")]
    private static partial Regex Blank();

    public static IReadOnlyList<SnippetVariable> Parse(string? body)
    {
        var list = new List<SnippetVariable>();
        if (string.IsNullOrEmpty(body)) return list;
        foreach (Match m in Blank().Matches(body))
        {
            var name = m.Groups[1].Value.Trim();
            if (name.Length == 0 || list.Any(v => v.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            var options = m.Groups[3].Success ? m.Groups[3].Value.Split('|').Select(o => o.Trim()).Where(o => o.Length > 0).ToList() : [];
            list.Add(new SnippetVariable(name, m.Groups[2].Success ? m.Groups[2].Value : "", options));
        }
        return list;
    }

    /// <summary>The body with every blank filled in (blanks left empty keep their default, or vanish).</summary>
    public static string Fill(string body, IEnumerable<SnippetVariable> values)
    {
        var map = values.ToDictionary(v => v.Name, v => v.Value ?? "", StringComparer.OrdinalIgnoreCase);
        return Blank().Replace(body, m =>
        {
            var name = m.Groups[1].Value.Trim();
            if (map.TryGetValue(name, out var v) && v.Length > 0) return v;
            return m.Groups[2].Success ? m.Groups[2].Value : "";
        });
    }

    /// <summary>Where the blanks are, for highlighting.</summary>
    public static IEnumerable<(int Start, int Length)> Spans(string text)
    {
        foreach (Match m in Blank().Matches(text)) yield return (m.Index, m.Length);
    }
}
