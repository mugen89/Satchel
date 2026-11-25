using System.Text;
using System.Text.RegularExpressions;
using Satchel.Models;

namespace Satchel.Services.Import;

/// <summary>
/// What a document is made of, whatever it was written in (Markdown, a web page, a table, plain text), and how each piece becomes
/// rows: headings are sections, a table's columns and a list's items are split into "what you press" and "what it does", the
/// comments in code say what a command does, other text becomes notes.
/// </summary>
public static partial class CheatSheetImport
{
    internal enum Mark { Plain, Code, Bold, Key }

    /// <summary>A stretch of text; "\n" starts a new line.</summary>
    internal readonly record struct Piece(string Text, Mark Mark);

    internal abstract class Node
    {
        /// <summary>How many lists it's inside of: a table or a block of code that belongs to a list's line.</summary>
        public int Inside { get; init; }
    }

    internal sealed class HeadingNode(int level, List<Piece> text) : Node
    {
        public int Level { get; } = level;
        public List<Piece> Text { get; } = text;
    }

    internal sealed class TableNode : Node
    {
        public List<string>? Header { get; init; }
        public List<List<List<Piece>>> Rows { get; init; } = [];
    }

    internal sealed class ItemNode(int depth, string number, List<Piece> text, bool hasChildren) : Node
    {
        public int Depth { get; } = depth;
        public string Number { get; } = number;
        public List<Piece> Text { get; } = text;
        public bool HasChildren { get; } = hasChildren;
    }

    internal sealed class CodeNode(string language, List<string> lines) : Node
    {
        public string Language { get; } = language;
        public List<string> Lines { get; } = lines;
    }

    internal sealed class TextNode(List<Piece> text, bool isQuote = false) : Node
    {
        public List<Piece> Text { get; } = text;
        public bool IsQuote { get; } = isQuote;
    }

    internal sealed class TermNode(List<Piece> term, List<Piece> text) : Node
    {
        public List<Piece> Term { get; } = term;
        public List<Piece> Text { get; } = text;
    }

    // ----- text of pieces -----

    private static string Flat(string text) => Spaces().Replace(text, " ");

    [GeneratedRegex(@"[ \t\r\f\v ]+")]
    private static partial Regex Spaces();

    /// <summary>The words only.</summary>
    internal static string Plain(IEnumerable<Piece> pieces, string lineBreak = " ")
    {
        var sb = new StringBuilder();
        foreach (var p in pieces) sb.Append(p.Text);
        return Flat(sb.ToString().Replace("\n", lineBreak)).Trim();
    }

    /// <summary>The words with `code` and **bold** marked.</summary>
    internal static string Marked(IEnumerable<Piece> pieces, string lineBreak = " ")
    {
        var sb = new StringBuilder();
        foreach (var p in pieces)
        {
            var text = p.Text.Replace("\n", lineBreak);
            if (text.Trim().Length == 0) { sb.Append(text); continue; }
            switch (p.Mark)
            {
                case Mark.Code:
                    var code = text.Trim();
                    sb.Append(code.Contains('`') ? code : "`" + code + "`");
                    break;
                case Mark.Bold:
                    sb.Append("**").Append(text.Trim()).Append("**");
                    if (text.EndsWith(' ')) sb.Append(' ');
                    break;
                default:
                    sb.Append(text);
                    break;
            }
        }
        return Flat(sb.ToString()).Trim();
    }

    /// <summary>Text with `code` and **bold** in it, in pieces.</summary>
    internal static List<Piece> PiecesOf(string text)
    {
        var (plain, spans) = CheatInline.Read(text);
        var list = new List<Piece>();
        int at = 0;
        foreach (var s in spans.OrderBy(s => s.Start))
        {
            if (s.Start < at) continue;
            if (s.Start > at) list.Add(new Piece(plain[at..s.Start], Mark.Plain));
            list.Add(new Piece(plain.Substring(s.Start, s.Length), s.IsCode ? Mark.Code : Mark.Bold));
            at = s.Start + s.Length;
        }
        if (at < plain.Length) list.Add(new Piece(plain[at..], Mark.Plain));
        return list;
    }

    private static bool IsBlank(List<Piece> pieces) => pieces.All(p => p.Text.Trim().Length == 0);

    /// <summary>Nothing but code (with "or", "/" … between the pieces).</summary>
    private static bool AllCode(IReadOnlyList<Piece> pieces) =>
        pieces.Any(p => p.Mark == Mark.Code) && pieces.All(p => p.Mark == Mark.Code || IsJoin(p.Text));

    private static bool IsJoin(string text) => Join().IsMatch(text);

    [GeneratedRegex(@"^\s*(?:/|,|;|or|and|\+|then|\||&|to|…|\.\.\.)?\s*$")]
    private static partial Regex Join();

    // ----- the sheet being written -----

    private sealed class Part(string title)
    {
        public string Title { get; } = title;
        public List<string> Lines { get; } = [];
    }

    private sealed class Writer(bool keepText)
    {
        private readonly List<Part> _sections = [];
        private Part? _current;

        public int Rows { get; private set; }
        public int TextLines { get; private set; }
        public Part Current => _current ?? Open("");

        public Part Open(string title)
        {
            _current = new Part(Flat(title).Trim());
            _sections.Add(_current);
            return _current;
        }

        public void Back(Part section) => _current = section;

        public void Row(string left, string right, bool code)
        {
            if (Rows >= MaxRows) return;
            int indent = code ? left.Length - left.TrimStart(' ').Length : 0;
            left = new string(' ', indent) + Flat(left.Replace("\n", " ")).Trim();
            right = Flat(right.Replace("\n", " ")).Trim();
            if (left.Trim().Length == 0)
            {
                if (right.Length > 0) Keep(right);
                return;
            }
            Rows++;
            bool keys = CheatSheetParser.LooksLikeKeys(left.Trim()) && (!code || KeysInCode(left.Trim()));
            // the indentation of a line of code stays
            if (indent > 0 && !keys && !left.Contains('`')) { Current.Lines.Add("`" + left + "`" + (right.Length > 0 ? " | " + right : "")); return; }
            Current.Lines.Add(CheatSheetParser.ToLine(left, right, code && !keys));
        }

        /// <summary>A note that's part of the sheet (a list's line).</summary>
        public void Keep(string text)
        {
            text = Flat(text.Replace("\n", " ")).Trim();
            if (text.Length > 0) Current.Lines.Add("> " + text.TrimStart('>', ' '));
        }

        /// <summary>Ordinary text between the rows: a note, unless it's left out.</summary>
        public void Text(string text)
        {
            text = Flat(text.Replace("\n", " ")).Trim();
            if (text.Length == 0) return;
            TextLines++;
            if (keepText) Keep(text);
        }

        public void Line(string line)
        {
            Rows++;
            Current.Lines.Add(line);
        }

        public string Content
        {
            get
            {
                var sb = new StringBuilder();
                foreach (var s in _sections)
                {
                    if (s.Lines.Count == 0) continue;
                    if (sb.Length > 0) sb.Append('\n');
                    if (s.Title.Length > 0) sb.Append("# ").Append(s.Title).Append('\n');
                    else if (sb.Length > 0) sb.Append("#\n");
                    foreach (var l in s.Lines) sb.Append(l).Append('\n');
                }
                return sb.ToString();
            }
        }
    }

    /// <summary>`Ctrl+C` and `Tab` in code are keys; `end` and `return` are words of a language.</summary>
    private static bool KeysInCode(string text)
    {
        foreach (var k in CheatSheetParser.SplitKeys(text))
        {
            if (k.IsSeparator) continue;
            if (k.Text.Length > 1 && text.Contains('+')) return true;
            if (k.Text.Length == 1 && "←→↑↓⌘⌥⇧⌃⏎⌫⇥".Contains(k.Text[0])) return true;
            if (k.Text.Length > 1 && char.IsUpper(k.Text[0]) && text.Contains(k.Text, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    // ----- from the pieces to rows -----

    private static CheatDraft Map(List<Node> nodes, CheatDraft draft, bool keepText)
    {
        var w = new Writer(keepText);
        var heads = nodes.OfType<HeadingNode>().ToList();
        // the one heading at the top is the sheet's name
        HeadingNode? title = null;
        if (heads.Count > 0)
        {
            int top = heads.Min(h => h.Level);
            bool rowsBefore = nodes.TakeWhile(n => n != heads[0]).Any(n => n is TableNode or CodeNode or ItemNode or TermNode);
            if (!rowsBefore && heads[0].Level == top && heads.Count(h => h.Level == top) == 1) title = heads[0];
        }
        int sectionLevel = heads.Where(h => h != title).Select(h => h.Level).DefaultIfEmpty(2).Min();
        var names = new string[8];
        bool started = false, described = draft.Description.Length > 0, skipping = false;
        var bases = new Stack<(int Depth, Part Section)>();
        void Unwind(int depth)
        {
            while (bases.Count > 0 && bases.Peek().Depth >= depth) w.Back(bases.Pop().Section);
        }

        for (int n = 0; n < nodes.Count; n++)
        {
            var node = nodes[n];
            if (node is HeadingNode h)
            {
                bases.Clear();
                skipping = false;
                var name = HeadingText(Plain(h.Text));
                if (h == title)
                {
                    if (draft.Title.Length == 0) draft.Title = name;
                    continue;
                }
                started = true;
                int level = Math.Clamp(h.Level, 1, 6);
                names[level] = name;
                for (int k = level + 1; k < names.Length; k++) names[k] = "";
                if (Contents().IsMatch(name)) { skipping = true; continue; }
                // "Options" under "Resize" is "Resize · Options"
                string parent = "";
                for (int k = level - 1; k >= sectionLevel && parent.Length == 0; k--) parent = names[k] ?? "";
                w.Open(h.Level > sectionLevel && parent.Length > 0 && parent.Length + name.Length <= 42 && !name.Contains(parent, StringComparison.CurrentCultureIgnoreCase) ? $"{parent} · {name}" : name);
                continue;
            }
            if (skipping) continue;
            if (node is not ItemNode) Unwind(node.Inside);
            // the words before one command say what it does
            if (n + 1 < nodes.Count && LeadsTo(nodes, n) is { Length: > 0 } words)
            {
                if (node is ItemNode line) Unwind(line.Depth);
                started = true;
                if (nodes[++n] is CodeNode one) MapCode(w, one, words);
                else w.Row(Plain(((TextNode)nodes[n]).Text), words, true);
                continue;
            }
            switch (node)
            {
                case TextNode t:
                    if (!started && !described && !t.IsQuote && n < 6 && nodes.Skip(n + 1).Any(x => x is not TextNode))
                    {
                        // the words under the name say what it's about (unless they're rows themselves)
                        described = true;
                        if (!Lines(t.Text).Any(l => IsRow(l)))
                        {
                            draft.Description = Sentence(Plain(t.Text));
                            continue;
                        }
                    }
                    MapText(w, t, names.LastOrDefault(x => !string.IsNullOrEmpty(x)) ?? "");
                    break;
                case TableNode table:
                    started = true;
                    MapTable(w, table);
                    break;
                case CodeNode code:
                    started = true;
                    MapCode(w, code);
                    break;
                case TermNode term:
                {
                    started = true;
                    var left = Plain(term.Term, " / ");
                    w.Row(left, Marked(term.Text), AllCode(term.Term));
                    break;
                }
                case ItemNode item:
                    started = true;
                    Unwind(item.Depth);
                    MapItem(w, item, bases);
                    break;
            }
        }
        draft.Content = w.Content;
        draft.TextLines = w.TextLines;
        draft.KeptText = keepText;
        if (w.Rows >= MaxRows) draft.Notes.Add($"Only the first {MaxRows:N0} rows were read.");
        return draft;
    }

    /// <summary>A heading without numbers, anchors and marks.</summary>
    private static string HeadingText(string text)
    {
        text = Regex.Replace(text, @"\s*\{[:#.][^}]*\}\s*$", "");
        text = Regex.Replace(text, @"^\d+(\.\d+)*[.)]\s+", "");
        return text.Trim().Trim('#').TrimEnd(':').Trim();
    }

    [GeneratedRegex(@"^(table of contents|contents|toc|index|on this page|navigation menu)$", RegexOptions.IgnoreCase)]
    private static partial Regex Contents();

    [GeneratedRegex(@"^(note|notes|tip|tips|warning|caution|important|info|hint|example|examples|see also|see|remember|ps|nb|source|credit|credits)$", RegexOptions.IgnoreCase)]
    private static partial Regex NoteWord();

    /// <summary>
    /// What the words at <paramref name="n"/> say about the one command that comes right after them ("Show every lantern:" and
    /// then a single line of code); nothing when they're about more than that.
    /// </summary>
    private static string LeadsTo(List<Node> nodes, int n)
    {
        var code = nodes[n + 1];
        if (!(code is CodeNode block ? IsOneCommand(block) : code is TextNode { IsQuote: false } line && AllCode(line.Text) && Lines(line.Text).Count == 1)) return "";
        switch (nodes[n])
        {
            case TextNode { IsQuote: false } t when Lines(t.Text) is { Count: > 0 } lines && t.Inside == code.Inside:
                if (!Plain(lines[^1]).EndsWith(':') || lines.Any(IsRow)) return "";
                return Lead(Marked(t.Text));
            case ItemNode item when !IsBlank(item.Text) && (code.Inside == item.Depth + 1 || (code.Inside <= item.Depth && Plain(item.Text).EndsWith(':'))):
                // only the code belongs to the line
                if (code.Inside > item.Depth && n + 2 < nodes.Count && nodes[n + 2] is var next && (next is ItemNode below ? below.Depth > item.Depth : next.Inside > item.Depth)) return "";
                return Split(item.Text, false, out _, out _, out _) ? "" : Lead(Marked(item.Text));
            default:
                return "";
        }
    }

    /// <summary>"To list them all, run:" is "List them all".</summary>
    private static string Lead(string text)
    {
        // of a longer text the last sentence
        if (text.Length > 90 && text.LastIndexOf(". ", StringComparison.Ordinal) is > 0 and var stop) text = text[(stop + 2)..];
        text = text.TrimEnd(':', ' ');
        if (text.Length > 240) return "";
        if (LeadTo().Match(text) is { Success: true } to) text = to.Groups["what"].Value;
        else if (LeadRun().Match(text) is { Success: true } run) text = run.Groups["what"].Value;
        else if (LeadWith().Match(text) is { Success: true } with) text = with.Groups["what"].Value;
        text = text.Trim(' ', ',', ';');
        if (text.Length is 0 or > 160) return "";
        return char.IsLower(text[0]) ? char.ToUpper(text[0]) + text[1..] : text;
    }

    [GeneratedRegex(@"^To\s+(?<what>.+?)(?:[,;]?\s+(?:please\s+|just\s+|you\s+can\s+)?(?:run|use|type|enter|execute|issue|call)(?:\s+(?:this|the)(?:\s+following)?(?:\s+commands?)?(?:\s+below)?)?)?$", RegexOptions.IgnoreCase)]
    private static partial Regex LeadTo();

    [GeneratedRegex(@"^(?:please\s+|then\s+|now\s+)?(?:run|use|type|enter|execute|issue|call)\s+(?:this|the)(?:\s+following)?(?:\s+commands?)?(?:\s+below)?\s+to\s+(?<what>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex LeadRun();

    [GeneratedRegex(@"^(?:you\s+can\s+)?(?<what>\S+\s.*?\S)\s+(?:with|using|via|by\s+(?:running|typing|using))(?:\s+(?:this|the)(?:\s+following)?(?:\s+commands?)?)?$", RegexOptions.IgnoreCase)]
    private static partial Regex LeadWith();

    private static bool IsOneCommand(CodeNode node)
    {
        var mark = CommentMark(LanguageIn(node));
        var lines = JoinedLines(node).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (Shells.Contains(LanguageIn(node)) && lines.Any(l => l.StartsWith("$ ", StringComparison.Ordinal))) lines.RemoveAll(l => !l.StartsWith("$ ", StringComparison.Ordinal));
        return lines.Count == 1 && lines[0].Length <= 160 && !IsComment(lines[0], mark, out _) && TrailingComment(lines[0], mark, LanguageIn(node)).Right.Length == 0;
    }

    private static List<List<Piece>> Lines(List<Piece> pieces)
    {
        var lines = new List<List<Piece>> { new() };
        foreach (var p in pieces)
        {
            var parts = p.Text.Split('\n');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) lines.Add([]);
                if (parts[i].Length > 0) lines[^1].Add(p with { Text = parts[i] });
            }
        }
        return lines.Where(l => !IsBlank(l)).ToList();
    }

    private static bool IsRow(List<Piece> line)
    {
        var text = Marked(line);
        return text.StartsWith('|') || CheatSheetParser.FindSeparator(text) > 0 || Split(line, true, out _, out _, out _);
    }

    private static void MapText(Writer w, TextNode t, string parent)
    {
        var lines = Lines(t.Text);
        if (lines.Count == 0) return;
        if (t.IsQuote) { w.Text(Regex.Replace(Marked(t.Text), @"^\[!\w+\]\s*", "")); return; }
        // a line of its own in bold is a heading
        if (lines.Count == 1 && lines[0].All(p => p.Mark == Mark.Bold || p.Text.Trim() is "" or ":") && Plain(lines[0]) is { Length: > 0 and <= 60 } name)
        {
            name = name.TrimEnd(':').Trim();
            w.Open(parent.Length > 0 && parent.Length + name.Length <= 42 ? $"{parent} · {name}" : name);
            return;
        }
        if (!lines.Any(IsRow))
        {
            w.Text(Marked(t.Text));
            return;
        }
        foreach (var line in lines)
        {
            var text = Marked(line);
            if (text.StartsWith('|'))
            {
                var cells = SplitCells(text);
                if (cells.All(c => c.Trim(' ', '-', ':').Length == 0)) continue;
                w.Row(CheatInline.WithoutTicks(cells[0]).Trim('*'), string.Join(" — ", cells.Skip(1).Where(c => c.Length > 0)), cells[0].StartsWith('`'));
                continue;
            }
            if (CheatSheetParser.FindSeparator(text) > 0) { w.Line(text); continue; }
            if (Split(line, true, out var left, out var right, out var code)) w.Row(left, right, code);
            else w.Text(text);
        }
    }

    private static List<string> SplitCells(string line)
    {
        line = line.Trim().Trim('|');
        var cells = new List<string>();
        var sb = new StringBuilder();
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '\\' && i + 1 < line.Length && line[i + 1] == '|') { sb.Append('|'); i++; continue; }
            if (line[i] == '`' && CheatInline.CodeEnd(line, i) is var end && end > i) { sb.Append(line, i, end - i + 1); i = end; continue; }
            if (line[i] == '|') { cells.Add(sb.ToString().Trim()); sb.Clear(); continue; }
            sb.Append(line[i]);
        }
        cells.Add(sb.ToString().Trim());
        return cells;
    }

    private static void MapItem(Writer w, ItemNode item, Stack<(int, Part)> bases)
    {
        if (IsBlank(item.Text)) return;
        if (Split(item.Text, false, out var left, out var right, out var code)) { w.Row(left, right, code); return; }
        var plain = Plain(item.Text);
        if (item.HasChildren && plain.Length <= 60)
        {
            // "- Words" with its own list is a part of the section
            var at = w.Current;
            bases.Push((item.Depth, at));
            var name = plain.TrimEnd(':').Trim();
            w.Open(at.Title.Length > 0 && at.Title.Length + name.Length <= 42 ? $"{at.Title} · {name}" : name);
            return;
        }
        if (AllCode(item.Text) || CheatSheetParser.LooksLikeKeys(plain)) { w.Row(plain, "", AllCode(item.Text)); return; }
        w.Keep((item.Number.Length > 0 ? item.Number + " " : "") + Marked(item.Text));
    }

    /// <summary>
    /// A line in two: what's in code, in keys or in bold first and the words after it, or what's before a dash, a colon, an arrow.
    /// In ordinary text only the clear cases count.
    /// </summary>
    private static bool Split(List<Piece> pieces, bool inText, out string left, out string right, out bool code)
    {
        left = right = "";
        code = false;
        int first = pieces.FindIndex(p => p.Text.Trim().Length > 0);
        if (first < 0) return false;
        if (pieces[first].Mark != Mark.Plain)
        {
            int end = first + 1;
            while (end < pieces.Count)
            {
                if (pieces[end].Mark != Mark.Plain && pieces[end].Mark == pieces[first].Mark) { end++; continue; }
                if (pieces[end].Mark == Mark.Plain && (IsJoin(pieces[end].Text) || (pieces[first].Mark == Mark.Key && pieces[end].Text is "-" or "‑")) && end + 1 < pieces.Count && pieces[end + 1].Mark == pieces[first].Mark) { end += 2; continue; }
                break;
            }
            var head = pieces.GetRange(first, end - first);
            var rest = Marked(pieces.Skip(end));
            left = Plain(head);
            code = head.All(p => p.Mark == Mark.Code || IsJoin(p.Text));
            bool clear = false;
            if (left.EndsWith(':') && left.Length > 1 && head[0].Mark != Mark.Code) { left = left[..^1].TrimEnd(); clear = true; }
            var sep = LeadSeparator().Match(rest);
            if (sep.Success) { rest = rest[sep.Length..]; clear = true; }
            right = rest.Trim();
            if (left.Length == 0 || NoteWord().IsMatch(left)) return false;
            if (right.Length == 0) return !inText && (code || head[0].Mark == Mark.Key || CheatSheetParser.LooksLikeKeys(left));
            if (clear) return left.Length <= 120;
            // "`git status` shows what changed" in a list is a row; "**Always** use tabs" is a sentence
            return head[0].Mark != Mark.Bold && left.Length <= 80 && (!inText || (right.Length <= 70 && !right.EndsWith('.')));
        }
        var text = Marked(pieces.Skip(first));
        for (int i = 1; i < text.Length; i++)
        {
            if (text[i] == '`' && CheatInline.CodeEnd(text, i) is var close && close > i) { i = close; continue; }
            int length = SeparatorAt(text, i);
            if (length == 0) continue;
            var l = text[..i].Trim();
            var r = text[(i + length)..].Trim();
            if (l.Length is 0 or > 60 || r.Length == 0) continue;
            if (NoteWord().IsMatch(l) || l.EndsWith("http", StringComparison.OrdinalIgnoreCase) || l.EndsWith("https", StringComparison.OrdinalIgnoreCase)) return false;
            bool colon = text[i] is ':' or '=';
            if (colon && l.Length > 48) continue;
            var words = CheatInline.WithoutTicks(l).Replace("**", "");
            if (inText && !CheatSheetParser.LooksLikeKeys(words) && !CheatSheetParser.LooksLikeCommand(words)) return false;
            left = words;
            right = r;
            return true;
        }
        return false;
    }

    [GeneratedRegex(@"^\s*(?:->|=>|:=|[-–—:=→•·|]|\.{2,})\s+|^\s*(?:->|=>|[–—→:])\s*")]
    private static partial Regex LeadSeparator();

    /// <summary>The length of a separator between two sides that starts here: a tab, two spaces, " - ", ": ", " = ", " → "…</summary>
    private static int SeparatorAt(string text, int i)
    {
        char c = text[i];
        if (c == '\t') return 1;
        if (c == ':' && i + 1 < text.Length && text[i + 1] == ' ') return 2;
        if (c != ' ') return 0;
        foreach (var s in (ReadOnlySpan<string>)[" - ", " – ", " — ", " -- ", " -> ", " => ", " → ", " : ", " = ", " | "])
            if (string.CompareOrdinal(text, i, s, 0, s.Length) == 0) return s.Length;
        return 0;
    }

    // ----- tables -----

    private static readonly HashSet<string> LeftNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "key", "keys", "shortcut", "shortcuts", "hotkey", "hotkeys", "keybinding", "keybindings", "key binding", "key bindings", "binding", "keystroke", "keystrokes", "key combination", "combination", "combo", "keyboard shortcut",
        "command", "commands", "cmd", "syntax", "code", "option", "options", "flag", "flags", "switch", "argument", "arguments", "parameter", "parameters", "method", "operator", "symbol", "pattern", "expression", "selector",
        "property", "attribute", "element", "tag", "term", "word", "variable", "setting", "field", "alias", "formula", "snippet", "prefix", "press", "type", "gesture", "button", "input",
        "клавиш", "клавиши", "клавишна комбинация", "комбинация", "бърз клавиш", "бързи клавиши", "команда", "команди", "функция", "формула", "термин", "дума", "опция", "параметър"
    };

    /// <summary>The clearest of them: with "Method | Shortcut" the shortcut is what you press.</summary>
    private static readonly HashSet<string> KeyNamesInHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "key", "keys", "shortcut", "shortcuts", "hotkey", "hotkeys", "keybinding", "keybindings", "key binding", "key bindings", "keystroke", "key combination", "combination", "keyboard shortcut", "command", "commands", "cmd",
        "syntax", "code", "flag", "flags", "formula", "клавиш", "клавиши", "клавишна комбинация", "бърз клавиш", "бързи клавиши", "команда", "команди", "формула"
    };

    private static readonly HashSet<string> RightNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "description", "desc", "action", "actions", "what", "what it does", "what does it do", "meaning", "purpose", "explanation", "definition", "result", "effect", "details", "detail", "notes", "note", "use", "usage", "use case",
        "summary", "info", "comment", "comments", "remark", "remarks", "output", "value", "default", "example", "examples", "context", "when", "where", "function", "does", "about", "translation", "operation", "task",
        "описание", "действие", "действия", "значение", "какво прави", "обяснение", "бележка", "бележки", "резултат", "превод", "пример"
    };

    private static readonly HashSet<string> SectionNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "section", "category", "group", "topic", "area", "chapter", "heading", "block", "subject", "module", "mode", "context", "type", "kind",
        "раздел", "категория", "група", "тема", "модул", "програма"
    };

    private static string Header(string text) => Regex.Replace(text, @"[^\p{L}\p{Nd}/ ]", " ").Trim() is var t ? Regex.Replace(t, @"\s+", " ") : "";

    private static bool IsHeader(string text) => Header(text) is { Length: > 0 } h && (LeftNames.Contains(h) || RightNames.Contains(h) || SectionNames.Contains(h) || Os(h) != 0 || h.Equals("name", StringComparison.OrdinalIgnoreCase));

    /// <summary>1 = Windows or Linux, 2 = Mac.</summary>
    private static int Os(string header)
    {
        var h = header.ToLowerInvariant();
        if (Regex.IsMatch(h, @"\b(mac|macos|os x|osx)\b")) return 2;
        return Regex.IsMatch(h, @"\b(windows|win|linux|pc|ubuntu)\b") ? 1 : 0;
    }

    private static bool IsKeyLike(List<Piece> cell)
    {
        var text = Plain(cell);
        return text.Length > 0 && (AllCode(cell) || CheatSheetParser.LooksLikeKeys(text) || CheatSheetParser.LooksLikeCommand(text) || cell.Any(p => p.Mark == Mark.Key));
    }

    private static void MapTable(Writer w, TableNode table)
    {
        var rows = table.Rows.Where(r => r.Any(c => !IsBlank(c))).ToList();
        if (rows.Count == 0) return;
        var header = table.Header;
        // a header that's a row itself ("| `x` | Delete |" over the rule)
        if (header != null && header.Count > 0 && !header.Any(IsHeader) && header.Where(x => x.Trim().Length > 0).ToList() is { Count: > 0 } named
            && (named[0].Contains('`') || CheatSheetParser.LooksLikeKeys(CheatInline.WithoutTicks(named[0])) || (named.Count == 2 && CheatSheetParser.LooksLikeCommand(CheatInline.WithoutTicks(named[0])))))
        {
            rows.Insert(0, header.Select(PiecesOf).ToList());
            header = null;
        }
        int columns = Math.Max(rows.Max(r => r.Count), header?.Count ?? 0);
        foreach (var r in rows) while (r.Count < columns) r.Add([]);
        var names = Enumerable.Range(0, columns).Select(c => header != null && c < header.Count ? Header(CheatInline.WithoutTicks(header[c])) : "").ToArray();
        if (columns == 1)
        {
            foreach (var r in rows)
            {
                if (Split(r[0], false, out var l, out var rr, out var cc)) w.Row(l, rr, cc);
                else if (IsKeyLike(r[0])) w.Row(Plain(r[0]), "", AllCode(r[0]));
                else w.Keep(Marked(r[0]));
            }
            return;
        }

        int left = LeftColumn(rows, names, columns);
        int section = SectionColumn(rows, names, columns, left);
        int other = columns == 2 || names[left].Length == 0 ? -1 : Array.FindIndex(names, n => Os(n) == 2);
        if (other == left || Os(names[left]) != 1) other = -1;
        // what it does: a column called that, then the others as they come
        var right = Enumerable.Range(0, columns).Where(c => c != left && c != section && c != other)
            .OrderBy(c => names[c].ToLowerInvariant() is "description" or "action" or "what it does" or "meaning" or "purpose" ? 0 : 1).ThenBy(c => c).ToList();
        var top = w.Current;
        string group = "";
        foreach (var r in rows)
        {
            if (section >= 0)
            {
                var g = Plain(r[section]);
                if (g.Length > 0 && g != group)
                {
                    group = g;
                    w.Open(top.Title.Length > 0 && top.Title.Length + g.Length <= 42 ? $"{top.Title} · {g}" : g);
                }
            }
            // a line with one cell only is a heading inside the table
            else if (columns >= 2 && r.Count(c => !IsBlank(c)) == 1 && !IsBlank(r[0]) && !IsKeyLike(r[0]) && Plain(r[0]) is { Length: <= 60 } line)
            {
                w.Open(top.Title.Length > 0 && top.Title.Length + line.Length <= 42 ? $"{top.Title} · {line.TrimEnd(':')}" : line.TrimEnd(':'));
                continue;
            }
            var l = Plain(r[left], " / ");
            var parts = new List<string>();
            foreach (var c in right)
            {
                if (IsBlank(r[c])) continue;
                var text = Marked(r[c], " · ");
                var plain = Plain(r[c]);
                if (plain is "-" or "–" or "—" || plain.Equals(l, StringComparison.CurrentCultureIgnoreCase)) continue;
                if (names[c].ToLowerInvariant() is "example" or "examples" && parts.Count > 0 && (r[c].Any(x => x.Mark == Mark.Code) || CheatSheetParser.LooksLikeCommand(plain))) text = "e.g. " + text;
                else if (names[c].Equals("default", StringComparison.OrdinalIgnoreCase) && parts.Count > 0) text = "default: " + text;
                parts.Add(text);
            }
            if (other >= 0 && Plain(r[other]) is { Length: > 0 } mac && mac != l) parts.Add($"(Mac: {mac})");
            w.Row(l, string.Join(" — ", parts).Replace(" — (Mac:", " (Mac:"), AllCode(r[left]));
        }
        if (section >= 0) w.Back(top);
    }

    /// <summary>The column with what you press or type.</summary>
    private static int LeftColumn(List<List<List<Piece>>> rows, string[] names, int columns)
    {
        // "Action | Windows | Mac"
        int win = Array.FindIndex(names, n => Os(n) == 1);
        if (win >= 0 && names.Any(n => Os(n) == 2)) return win;
        int named = Array.FindIndex(names, n => KeyNamesInHeaders.Contains(n));
        if (named >= 0) return named;
        // by what's in it: keys, commands, code
        bool firstIsWords = RightNames.Contains(names[0]) && !LeftNames.Contains(names[0]);
        double Share(int c)
        {
            int filled = rows.Count(r => !IsBlank(r[c]));
            return filled == 0 ? 0 : (double)rows.Count(r => IsKeyLike(r[c])) / filled;
        }
        double first = Share(0);
        if (first >= 0.5 && !firstIsWords) return 0;
        for (int c = 1; c < columns; c++)
            if (first < 0.3 && Share(c) >= 0.6) return c;
        // by the names that are left
        bool firstIsSection = columns >= 3 && (names[0].Length == 0 || SectionNames.Contains(names[0])) && Repeats(rows, 0);
        if (firstIsWords || firstIsSection)
        {
            int known = Array.FindIndex(names, 1, n => LeftNames.Contains(n));
            return known > 0 ? known : firstIsSection || columns == 2 && !RightNames.Contains(names[1]) ? 1 : 0;
        }
        return 0;
    }

    private static int SectionColumn(List<List<List<Piece>>> rows, string[] names, int columns, int left)
    {
        if (columns < 3) return -1;
        for (int c = 0; c < columns; c++)
        {
            if (c == left || !SectionNames.Contains(names[c])) continue;
            // "Section" and "Category" mean it; "Type" or "Mode" only when they repeat themselves
            bool meant = names[c].ToLowerInvariant() is "section" or "category" or "group" or "chapter" or "heading" or "раздел" or "категория" or "група";
            if (Repeats(rows, c) || (meant && !IsBlank(rows[0][c]) && rows.Select(r => Plain(r[c])).Where(v => v.Length > 0).Distinct().Count() < rows.Count && rows.All(r => Plain(r[c]).Length <= 48))) return c;
        }
        // any first column that repeats itself
        return left != 0 && !RightNames.Contains(names[0]) && Repeats(rows, 0) ? 0 : -1;
    }

    /// <summary>The same few values again and again (or blank under the first of them), in runs.</summary>
    private static bool Repeats(List<List<List<Piece>>> rows, int column)
    {
        if (rows.Count < 3) return false;
        var values = rows.Select(r => Plain(r[column])).ToList();
        int distinct = values.Where(v => v.Length > 0).Distinct().Count();
        if (distinct == 0 || IsBlank(rows[0][column]) || values.Any(v => v.Length > 48)) return false;
        int runs = 1;
        string last = values[0];
        foreach (var v in values.Skip(1))
        {
            if (v.Length == 0 || v == last) continue;
            runs++;
            last = v;
        }
        return distinct * 2 <= rows.Count && runs <= distinct + Math.Max(1, distinct / 3);
    }

    // ----- code -----

    private static string CommentMark(string language) => language switch
    {
        "js" or "javascript" or "ts" or "typescript" or "jsx" or "tsx" or "java" or "c" or "cpp" or "c++" or "cs" or "csharp" or "c#" or "go" or "rust" or "rs" or "swift" or "kotlin" or "php" or "scala" or "dart" or "scss" or "less" or "jsonc" or "json5" => "//",
        "sql" or "mysql" or "pgsql" or "tsql" or "lua" or "haskell" or "hs" or "ada" => "--",
        "vim" or "viml" => "\"",
        "ini" or "asm" or "lisp" or "clojure" or "scheme" or "ahk" => ";",
        "tex" or "latex" or "matlab" or "erlang" => "%",
        "bat" or "cmd" or "batch" or "dos" => "REM",
        _ => "#"
    };

    private static readonly HashSet<string> Shells = ["", "bash", "sh", "zsh", "fish", "shell", "console", "shell-session", "shellsession", "terminal", "powershell", "ps1", "pwsh", "ps", "cmd", "bat", "batch", "dos", "text", "txt", "plain", "plaintext"];

    private static string LanguageIn(CodeNode node) => node.Language.Trim().ToLowerInvariant().Split(' ', ',', '{')[0];

    /// <summary>Its lines; in a shell's code one that ends in "\" goes on in the next.</summary>
    private static List<string> JoinedLines(CodeNode node)
    {
        bool shell = Shells.Contains(LanguageIn(node));
        var lines = new List<string>();
        string? open = null;
        foreach (var raw in node.Lines)
        {
            var line = raw.TrimEnd();
            if (open != null) line = open + " " + line.Trim();
            open = null;
            if (shell && line.EndsWith('\\') && !line.EndsWith("\\\\", StringComparison.Ordinal)) { open = line[..^1].TrimEnd(); continue; }
            lines.Add(line);
        }
        if (open != null) lines.Add(open);
        return lines;
    }

    private static void MapCode(Writer w, CodeNode node, string said = "")
    {
        var language = LanguageIn(node);
        var mark = CommentMark(language);
        bool shell = Shells.Contains(language), words = language is "" or "text" or "txt" or "plain" or "plaintext";
        var lines = JoinedLines(node);
        // with prompts in it, lines without one are what the commands answered
        bool prompts = shell && lines.Any(l => l.TrimStart().StartsWith("$ ", StringComparison.Ordinal));
        string? comment = said.Length > 0 ? said : null;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                // a comment by itself
                if (comment != null) w.Keep(comment);
                comment = null;
                continue;
            }
            if (IsComment(trimmed, mark, out var note))
            {
                note = note.Trim('=', '-', '#', '*', '/', ' ', '\t');
                if (note.EndsWith(':')) note = Lead(note);
                if (note.Length == 0) continue;
                comment = comment == null ? note : comment + " " + note;
                continue;
            }
            if (prompts && !trimmed.StartsWith("$ ", StringComparison.Ordinal)) continue;
            if (shell) trimmed = Prompt().Replace(trimmed, "");
            var (left, right) = TrailingComment(trimmed, mark, language);
            if (right.Length == 0 && words && WordsApart().Match(left) is { Success: true } m && m.Groups[1].Length <= 44) (left, right) = (m.Groups[1].Value.TrimEnd(), m.Groups[2].Value);
            bool isRow = right.Length > 0 || comment != null;
            if (right.Length == 0 && comment != null) right = comment;
            else if (comment != null) w.Keep(comment);
            comment = null;
            // a block of code keeps its indentation
            int indent = line.Length - line.TrimStart().Length;
            if (!shell && !isRow && indent > 0) left = new string(' ', Math.Min(indent, 16)) + left;
            w.Row(left, right, true);
        }
        if (comment != null) w.Keep(comment);
    }

    private static bool IsComment(string line, string mark, out string said)
    {
        said = "";
        if (mark == "REM")
        {
            if (line.StartsWith("::", StringComparison.Ordinal)) { said = line[2..].Trim(); return true; }
            if (line.StartsWith("REM ", StringComparison.OrdinalIgnoreCase)) { said = line[4..].Trim(); return true; }
            return false;
        }
        if (!line.StartsWith(mark, StringComparison.Ordinal) || line.StartsWith("#!", StringComparison.Ordinal) || line.StartsWith("#include", StringComparison.Ordinal)) return false;
        said = line[mark.Length..].Trim();
        return true;
    }

    /// <summary>"git status  # what changed" in two. The mark needs a space on both sides, and not to be inside quotes.</summary>
    private static (string Left, string Right) TrailingComment(string line, string mark, string language)
    {
        if (mark is "\"" or "REM" or "%") return (line, "");
        bool single = false, quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '\'' && !quoted) single = !single;
            else if (c == '"' && !single) quoted = !quoted;
            if (single || quoted || i == 0 || line[i - 1] is not (' ' or '\t')) continue;
            foreach (var m in language.Length == 0 ? new[] { "#", "//" } : [mark])
                if (string.CompareOrdinal(line, i, m, 0, m.Length) == 0 && i + m.Length < line.Length && line[i + m.Length] is ' ' or '\t')
                    return (line[..i].TrimEnd(), line[(i + m.Length)..].Trim());
        }
        return (line, "");
    }

    [GeneratedRegex(@"^(?:\$|%|❯|➜|PS[^>]*>|[A-Za-z]:\\[^>]*>|>)\s+")]
    private static partial Regex Prompt();

    [GeneratedRegex(@"^(\S.*?)(?:\t+| {2,})(\S.*)$")]
    private static partial Regex WordsApart();
}
