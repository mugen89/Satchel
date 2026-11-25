using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services.Sheets;

namespace Satchel.Services.Import;

/// <summary>A cheat sheet read from a file or from pasted text, before it's brought in.</summary>
public sealed class CheatDraft
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Color { get; set; } = "";
    public int Columns { get; set; } = 3;
    /// <summary>The file says how many columns it wants on paper.</summary>
    internal bool HasColumns { get; set; }
    public string Tags { get; set; } = "";
    /// <summary>The rows, in the text format of <see cref="CheatSheetParser"/>.</summary>
    public string Content { get; set; } = "";
    /// <summary>What it was read as ("Markdown", "a table"…).</summary>
    public string Kind { get; set; } = "";
    /// <summary>Lines of ordinary text, kept as notes or left out.</summary>
    public int TextLines { get; set; }
    internal bool KeptText { get; set; } = true;
    /// <summary>Anything to say about it ("only the first 5,000 rows").</summary>
    public List<string> Notes { get; } = [];
    public int Rows { get; private set; }
    public int Sections { get; private set; }

    public void Count()
    {
        var parsed = CheatSheetParser.Parse(Content).Where(s => s.Rows.Count > 0).ToList();
        Sections = parsed.Count;
        Rows = parsed.Sum(s => s.Rows.Count(r => !r.IsNote));
    }
}

/// <summary>
/// Cheat sheets from files and pasted text (1.5.17): Satchel's own text format (with an optional block at the top for the name,
/// icon and colour), Markdown (headings, tables, lists, code with comments), plain text, CSV and spreadsheets, JSON, web pages
/// and Word documents. Whatever it was, the result is the sheet's own text, ready to be changed.
/// </summary>
public static partial class CheatSheetImport
{
    public static readonly string[] MarkdownExtensions = [".md", ".markdown", ".mdown", ".mkd", ".cheat", ".cheatsheet"];
    public static readonly string[] TextExtensions = [".txt", ".text"];
    public static readonly string[] JsonExtensions = [".json", ".jsonc"];
    public static readonly string[] HtmlExtensions = [".html", ".htm", ".xhtml"];
    public static readonly string[] WordExtensions = [".docx", ".docm", ".doc", ".rtf"];

    public static IEnumerable<string> Extensions => MarkdownExtensions.Concat(TextExtensions).Concat(SpreadsheetIO.Extensions).Concat(JsonExtensions).Concat(HtmlExtensions).Concat(WordExtensions);

    public const string DialogFilter =
        "Cheat sheets|*.md;*.markdown;*.mdown;*.mkd;*.cheat;*.cheatsheet;*.txt;*.text;*.csv;*.tsv;*.xlsx;*.xlsm;*.xls;*.json;*.jsonc;*.html;*.htm;*.xhtml;*.docx;*.docm;*.doc;*.rtf"
        + "|Markdown and text|*.md;*.markdown;*.mdown;*.mkd;*.cheat;*.cheatsheet;*.txt;*.text|Tables (CSV, Excel)|*.csv;*.tsv;*.xlsx;*.xlsm;*.xls"
        + "|JSON|*.json;*.jsonc|Web pages|*.html;*.htm;*.xhtml|Word and rich text|*.docx;*.docm;*.doc;*.rtf|All files|*.*";

    public const long MaxFileSize = 20L * 1024 * 1024;
    public const int MaxRows = 5000;

    public static bool IsSupported(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Reads a file. Throws <see cref="InvalidDataException"/> with words for the user when it can't.</summary>
    public static CheatDraft Read(string path, bool keepText = true) => Read(Load(path), Path.GetFileName(path), keepText);

    /// <summary>A file's bytes (also while another program has it open).</summary>
    public static byte[] Load(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) throw new InvalidDataException("The file isn't there any more.");
        if (info.Length > MaxFileSize) throw new InvalidDataException("This file is too big for a cheat sheet (over 20 MB).");
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[fs.Length];
        fs.ReadExactly(bytes);
        return bytes;
    }

    public static CheatDraft Read(byte[] bytes, string fileName, bool keepText = true)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var name = NameFrom(Path.GetFileNameWithoutExtension(fileName));
        if (bytes.Length == 0) throw new InvalidDataException("The file is empty.");
        if (ext == ".pdf" || PdfFile.IsPdf(bytes)) throw new InvalidDataException("PDFs can't be read as rows (the Library opens them). A Markdown, text or Excel version can.");
        if (ext is ".xlsx" or ".xlsm" or ".xls") return Finish(ReadWorkbook(bytes, fileName, name), name);
        if (WordExtensions.Contains(ext))
        {
            var doc = DocumentImporter.Import(bytes, fileName);
            var word = ReadMarkdown(doc.Markdown, doc.Title, keepText);
            word.Kind = "a Word document";
            return Finish(word, name);
        }
        var text = TextFiles.Decode(bytes);
        if (text.Contains('\0')) throw new InvalidDataException("This file isn't text.");
        if (ext is ".csv" or ".tsv") return Finish(ReadDelimited(text, name, ext == ".tsv" ? '\t' : null), name);
        if (JsonExtensions.Contains(ext)) return Finish(ReadJson(text, name) ?? throw new InvalidDataException("The JSON in this file couldn't be read."), name);
        if (HtmlExtensions.Contains(ext)) return Finish(ReadHtml(text, name, keepText), name);
        return ReadText(text, name, keepText, plain: TextExtensions.Contains(ext));
    }

    /// <summary>Reads text: what kind it is shows from what's in it.</summary>
    public static CheatDraft ReadText(string text, string name, bool keepText = true, bool plain = false)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('﻿').TrimEnd();
        if (text.Trim().Length == 0) throw new InvalidDataException("There's nothing in it yet.");
        var start = text.TrimStart();
        if (start[0] is '{' or '[' && ReadJson(start, name) is { } json) return Finish(json, name);
        if (LooksLikeHtml(start)) return Finish(ReadHtml(text, name, keepText), name);
        var draft = new CheatDraft();
        var body = FrontMatter(text, draft);
        if (body.Trim().Length == 0) throw new InvalidDataException("There's only a heading in it, no rows.");
        CheatDraft read;
        if (LooksTabbed(body)) read = ReadDelimited(body, name, '\t');
        else if (LooksLikeCommands(body)) read = ReadCommands(body, keepText);
        else if (LooksNative(body)) read = ReadNative(body);
        else if (plain && !LooksLikeMarkdown(body)) read = ReadPlain(body, keepText);
        else read = ReadMarkdown(body, "", keepText);
        // what the block at the top says comes first
        read.Title = First(draft.Title, read.Title);
        read.Description = First(draft.Description, read.Description);
        read.Icon = First(draft.Icon, read.Icon);
        read.Color = First(draft.Color, read.Color);
        read.Tags = First(draft.Tags, read.Tags);
        if (draft.HasColumns) (read.Columns, read.HasColumns) = (draft.Columns, true);
        return Finish(read, name);
    }

    private static string First(string a, string b) => a.Length > 0 ? a : b;

    private static CheatDraft Finish(CheatDraft draft, string name)
    {
        draft.Title = ShortTitle(First(draft.Title.Trim(), name));
        if (draft.Title.Length == 0) draft.Title = "New sheet";
        draft.Description = draft.Description.Trim();
        draft.Content = draft.Content.Trim('\n', '\r', ' ') + "\n";
        draft.Columns = Math.Clamp(draft.Columns, 1, 5);
        if (draft.Icon.Length == 0 || draft.Color.Length == 0)
        {
            // a sheet about something there's a ready-made one for looks like it
            var like = CheatSheetTemplates.All.FirstOrDefault(t => Regex.IsMatch(draft.Title, @"\b" + Regex.Escape(t.Title) + @"\b", RegexOptions.IgnoreCase));
            if (draft.Icon.Length == 0) draft.Icon = like?.Icon ?? "";
            if (draft.Color.Length == 0) draft.Color = like?.Color ?? ColorFor(draft.Title);
        }
        draft.Count();
        if (!draft.HasColumns) draft.Columns = draft.Rows > 150 ? 4 : draft.Rows > 30 ? 3 : 2;
        // only ordinary text, or nothing at all
        if (draft.Rows == 0 && CheatSheetParser.Parse(draft.Content).Sum(s => s.Rows.Count) <= (draft.KeptText ? draft.TextLines : 0))
            throw new InvalidDataException("Nothing in it looks like a cheat sheet — no tables, lists or \"left | right\" lines.");
        return draft;
    }

    /// <summary>A colour of its own for a name (the same one every time).</summary>
    public static string ColorFor(string title)
    {
        int sum = 0;
        foreach (var c in title.ToLowerInvariant()) sum = unchecked(sum * 31 + c);
        return Palettes.Tags[(int)((uint)sum % (uint)Palettes.Tags.Count)].Key;
    }

    private static string NameFrom(string fileName)
    {
        var name = Regex.Replace(fileName, @"[_\-]+", " ").Trim();
        return name.Length > 0 && char.IsLower(name[0]) && !name.Any(char.IsUpper) ? char.ToUpperInvariant(name[0]) + name[1..] : name;
    }

    /// <summary>"Vim cheat sheet" is "Vim" here: everything on this tab is a cheat sheet.</summary>
    internal static string ShortTitle(string title)
    {
        title = Regex.Replace(title, @"\s+", " ").Trim().Trim('#', '*', '`').Trim();
        var cut = CheatWords().Replace(title, "").Trim(' ', '-', '–', '—', ':', '·', '|');
        return cut.Length >= 2 ? cut : title;
    }

    [GeneratedRegex(@"^(the\s+)?(cheat\s*-?\s*sheets?|cheatsheets?|quick reference( card| guide)?|reference card)\s*(for|:|-|–|—)\s*|\s*[-–—:|]?\s*(the\s+)?(cheat\s*-?\s*sheets?|cheatsheets?|quick reference( card| guide)?|reference card)$", RegexOptions.IgnoreCase)]
    private static partial Regex CheatWords();

    // ----- the block at the top: name, icon, colour -----

    /// <summary>"---", lines of "name: value", "---": read into the draft; returns the rest.</summary>
    private static string FrontMatter(string text, CheatDraft draft)
    {
        var lines = text.Split('\n');
        int first = 0;
        while (first < lines.Length && lines[first].Trim().Length == 0) first++;
        if (first >= lines.Length || lines[first].Trim() != "---") return text;
        int end = -1;
        for (int i = first + 1; i < lines.Length && i < first + 60; i++)
            if (lines[i].Trim() is "---" or "...") { end = i; break; }
        if (end < 0) return text;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? last = null;
        for (int i = first + 1; i < end; i++)
        {
            var line = lines[i];
            if (line.Trim().Length == 0 || line.TrimStart().StartsWith('#')) continue;
            var item = line.Trim();
            // "tags:" with "- one" lines under it
            if (item.StartsWith("- ", StringComparison.Ordinal) && last != null)
            {
                values[last] = (values[last].Length > 0 ? values[last] + ", " : "") + Unquote(item[2..]);
                continue;
            }
            int colon = item.IndexOf(':');
            if (colon <= 0 || char.IsWhiteSpace(line[0]) || !item[..colon].All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or ' ')) continue;
            last = item[..colon].Trim();
            values[last] = Unquote(item[(colon + 1)..]);
        }
        if (values.Count == 0) return text;
        string Value(params string[] names) => names.Select(n => values.TryGetValue(n, out var v) ? v.Trim() : "").FirstOrDefault(v => v.Length > 0) ?? "";
        draft.Title = Value("title", "name", "sheet");
        draft.Description = Value("description", "summary", "about", "subtitle", "intro");
        draft.Icon = IconFrom(Value("icon", "glyph"));
        draft.Color = ColorFrom(Value("color", "colour"));
        draft.Tags = Value("tags", "keywords").Trim('[', ']').Replace("\"", "").Trim();
        if (int.TryParse(Value("columns", "cols"), out var columns) && columns is >= 1 and <= 5) { draft.Columns = columns; draft.HasColumns = true; }
        return string.Join('\n', lines.Skip(end + 1));
    }

    private static string Unquote(string value)
    {
        value = value.Trim();
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') return value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
        if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'') return value[1..^1].Replace("''", "'");
        return value is "|" or ">" or "|-" or ">-" ? "" : value;
    }

    private static readonly Lazy<Dictionary<string, string>> IconNames = new(() => typeof(Glyphs).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string)).GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => (string)g.First().GetRawConstantValue()!, StringComparer.OrdinalIgnoreCase));

    /// <summary>An icon by its name in Satchel ("Terminal", "keyboard", "check-filled"), or "" when there's none.</summary>
    public static string IconFrom(string name)
    {
        var key = new string(name.Where(char.IsLetterOrDigit).ToArray());
        return key.Length > 0 && IconNames.Value.TryGetValue(key, out var glyph) ? glyph : "";
    }

    private static string IconName(string glyph) => IconNames.Value.FirstOrDefault(p => p.Value == glyph).Key ?? "";

    private static string ColorFrom(string name)
    {
        name = name.Trim().ToLowerInvariant();
        if (Palettes.Tags.Any(t => t.Key == name)) return name;
        return name switch
        {
            "yellow" or "gold" => "amber",
            "pink" or "magenta" or "coral" => "rose",
            "gray" or "grey" or "black" or "white" => "slate",
            "emerald" or "mint" => "green",
            "aqua" or "turquoise" => "cyan",
            "navy" => "blue",
            "terracotta" => "orange",
            "" => "",
            _ => ""
        };
    }

    // ----- Satchel's own format -----

    private static bool IsTableRule(string line) => line.Contains('-') && TableRule().IsMatch(line);

    [GeneratedRegex(@"^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)+\|?\s*$")]
    private static partial Regex TableRule();

    /// <summary>Mostly "left | right" lines, and none of Markdown's tables or code blocks.</summary>
    internal static bool LooksNative(string text)
    {
        int rows = 0, other = 0;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] is '#' or '>') continue;
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal) || line[0] == '|' || IsTableRule(line)) return false;
            var row = CheatSheetParser.ParseRow(line);
            // a bullet in front of it is Markdown's
            if (line.Length > 1 && line[0] is '-' or '*' or '+' && line[1] == ' ') other++;
            else if (!row.IsNote && (row.Right.Length > 0 || row.IsKeys)) rows++;
            else other++;
        }
        return rows > 0 && rows >= other;
    }

    private static bool LooksTabbed(string text)
    {
        int tabbed = 0, all = 0;
        foreach (var raw in text.Split('\n'))
        {
            if (raw.Trim().Length == 0) continue;
            all++;
            if (raw.Trim().Contains('\t')) tabbed++;
        }
        return tabbed >= 2 && tabbed * 10 >= all * 7;
    }

    private static CheatDraft ReadNative(string text)
    {
        var draft = new CheatDraft { Kind = "Satchel's format" };
        var lines = text.Split('\n').Select(l => l.TrimEnd()).ToList();
        // "# Name" with nothing under it but "## Sections" is the sheet's name
        int first = lines.FindIndex(l => l.Trim().Length > 0);
        if (first >= 0 && Level(lines[first]) == 1 && lines.Count(l => Level(l) == 1) == 1)
        {
            int next = lines.FindIndex(first + 1, l => Level(l) > 1);
            var between = next < 0 ? [] : lines.Skip(first + 1).Take(next - first - 1).Where(l => l.Trim().Length > 0).ToList();
            if (next > 0 && between.All(l => CheatSheetParser.ParseRow(l.Trim()).IsNote))
            {
                draft.Title = lines[first].Trim().TrimStart('#').Trim();
                if (between.Count > 0)
                {
                    draft.Description = Sentence(string.Join(" ", between.Select(l => l.Trim().TrimStart('>').Trim())));
                    for (int i = next - 1; i > first; i--) lines.RemoveAt(i);
                }
                lines.RemoveAt(first);
            }
        }
        draft.Content = string.Join('\n', lines);
        return draft;
    }

    private static int Level(string line)
    {
        line = line.TrimStart();
        int n = 0;
        while (n < line.Length && line[n] == '#') n++;
        return n;
    }

    /// <summary>The first words of a text, up to the end of a sentence, for a description.</summary>
    internal static string Sentence(string text, int max = 160)
    {
        text = Regex.Replace(text, @"\s+", " ").Trim();
        if (text.Length <= max) return text;
        int dot = -1;
        for (int i = 20; i < max; i++)
            if (text[i] is '.' or '!' or '?' && i + 1 < text.Length && text[i + 1] == ' ') dot = i;
        if (dot > 0) return text[..(dot + 1)];
        int space = text.LastIndexOf(' ', max - 1);
        return text[..(space > 40 ? space : max - 1)].TrimEnd(',', ';', ':', '-', '–') + "…";
    }

    // ----- a sheet as a file -----

    /// <summary>The sheet as a Markdown file that can be brought in again: its name, icon and colour at the top, then its text.</summary>
    public static string Export(CheatSheet sheet, string content)
    {
        var sb = new StringBuilder("---\n");
        void Add(string name, string value)
        {
            if (value.Length == 0) return;
            value = Regex.Replace(value, @"\s+", " ").Trim();
            bool quote = value.IndexOfAny([':', '#', '"', '\'', '[', ']', '{', '}', '|', '>', '&', '*', '!', '%', '@', '`']) >= 0;
            sb.Append(name).Append(": ").Append(quote ? "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"" : value).Append('\n');
        }
        Add("title", sheet.DisplayTitle);
        Add("description", sheet.Description);
        Add("icon", IconName(sheet.Icon));
        Add("color", sheet.Color);
        Add("columns", sheet.Columns.ToString());
        Add("tags", sheet.Tags);
        return sb.Append("---\n\n").Append(content.Replace("\r", "").Trim()).Append('\n').ToString();
    }
}
