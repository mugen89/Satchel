using System.Text.Json;
using System.Text.RegularExpressions;
using Satchel.Models;
using Satchel.Services.Sheets;

namespace Satchel.Services.Import;

public static partial class CheatSheetImport
{
    // ----- CSV and spreadsheets -----

    private static CheatDraft ReadDelimited(string text, string name, char? separator)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        // "sep=;" is Excel's way of saying it
        if (text.StartsWith("sep=", StringComparison.OrdinalIgnoreCase) && text.IndexOf('\n') is 5 and var end)
        {
            separator = text[4];
            text = text[(end + 1)..];
        }
        char sep = separator ?? SeparatorOf(text);
        var rows = SpreadsheetIO.ParseDelimited(text, sep).Select(r => r.Select(c => c.Trim()).ToList()).Where(r => r.Any(c => c.Length > 0)).ToList();
        var w = new Writer(true);
        Grid(w, rows);
        return new CheatDraft { Kind = "a table", Content = w.Content };
    }

    private static char SeparatorOf(string text)
    {
        char best = ',';
        double score = 0;
        foreach (var c in (ReadOnlySpan<char>)[',', ';', '\t', '|'])
        {
            var counts = SpreadsheetIO.ParseDelimited(text[..Math.Min(text.Length, 20000)], c).Where(r => r.Any(x => x.Trim().Length > 0)).Take(40).Select(r => r.Count).ToList();
            if (counts.Count == 0) continue;
            int usual = counts.GroupBy(n => n).OrderByDescending(g => g.Count()).First().Key;
            double s = usual < 2 ? 0 : (double)counts.Count(n => n == usual) / counts.Count + Math.Min(usual, 6) * 0.02;
            if (s > score) (best, score) = (c, s);
        }
        return best;
    }

    private static CheatDraft ReadWorkbook(byte[] bytes, string fileName, string name)
    {
        var notes = new List<string>();
        var book = SpreadsheetIO.Read(bytes, fileName, notes);
        var w = new Writer(true);
        var pages = book.Sheets.Where(s => s.CellCount > 0).ToList();
        foreach (var page in pages)
        {
            var rows = new List<List<string>>();
            int columns = Math.Min(page.UsedCols, 12);
            for (int r = 0; r < page.UsedRows && rows.Count < MaxRows; r++)
            {
                var row = new List<string>(columns);
                for (int c = 0; c < columns; c++) row.Add(page.Get(r, c) is { } cell ? Words(cell) : "");
                if (row.Any(x => x.Length > 0)) rows.Add(row);
            }
            if (pages.Count > 1) w.Open(page.Name);
            Grid(w, rows);
        }
        var draft = new CheatDraft { Kind = "a spreadsheet", Content = w.Content };
        draft.Notes.AddRange(notes);
        return draft;

        // a formula that's only there to be read ("=SUM(A1:A9)") is kept as it's written
        static string Words(Cell cell) => (cell.IsFormula && cell.Display.StartsWith('#') ? cell.Raw : cell.Display).Trim();
    }

    /// <summary>Rows of cells: a header if there is one, headings between the rows, columns that are sections.</summary>
    private static void Grid(Writer w, List<List<string>> rows)
    {
        if (rows.Count == 0) return;
        // columns that are always empty don't count
        int columns = rows.Max(r => r.Count);
        foreach (var r in rows) while (r.Count < columns) r.Add("");
        for (int c = columns - 1; c >= 0; c--)
            if (rows.All(r => r[c].Length == 0)) foreach (var r in rows) r.RemoveAt(c);
        columns = rows.Max(r => r.Count);
        if (columns == 0) return;
        // one column of "left | right" lines
        if (columns == 1)
        {
            foreach (var r in rows) PlainLine(w, r[0]);
            return;
        }
        List<string>? header = null;
        int first = 0;
        while (first < rows.Count && rows[first].Count(c => c.Length > 0) == 1 && first < 3 && rows.Count > first + 2) first++;
        // a title above the table
        for (int i = 0; i < first; i++) w.Open(rows[i].First(c => c.Length > 0));
        var top = rows[first];
        if (rows.Count > first + 1 && top.Count(IsHeader) >= Math.Max(1, (top.Count(c => c.Length > 0) + 1) / 2) && !top.Any(c => c.Length > 40)
            && !CheatSheetParser.LooksLikeKeys(top.FirstOrDefault(c => c.Length > 0) ?? ""))
        {
            header = top;
            first++;
        }
        MapTable(w, new TableNode { Header = header, Rows = rows.Skip(first).Select(r => r.Select(PiecesOf).ToList()).ToList() });
    }

    // ----- commands, each under a comment that says what it does -----

    [GeneratedRegex(@"^%\s+(\S.*)$")]
    private static partial Regex TopicLine();

    [GeneratedRegex(@"^(?:[a-z0-9./~$<_]|[A-Z][a-z]+-[A-Z])")]
    private static partial Regex CommandStart();

    /// <summary>"# What it does" and the command right under it, again and again (the way `cheat` and navi keep them).</summary>
    internal static bool LooksLikeCommands(string text)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();
        if (TopicLine().IsMatch(lines.FirstOrDefault(l => l.Length > 0) ?? "")) return lines.Any(l => l.StartsWith("# ", StringComparison.Ordinal));
        int single = 0, groups = 0, commands = 0, likely = 0, barred = 0;
        for (int i = 0; i < lines.Count;)
        {
            if (lines[i].Length == 0) { i++; continue; }
            int from = i;
            while (i < lines.Count && lines[i].StartsWith("# ", StringComparison.Ordinal)) i++;
            // everything is under a comment, and nothing but comments is a heading
            if (i == from || i >= lines.Count || lines[i].Length == 0) return false;
            int body = i;
            for (; i < lines.Count && lines[i].Length > 0 && !lines[i].StartsWith("# ", StringComparison.Ordinal); i++)
            {
                var line = lines[i];
                if (line[0] is '#' or '|' or '>' or '-' or '*' || line.StartsWith("```", StringComparison.Ordinal)) return false;
                commands++;
                if (line.Contains(" | ")) barred++;
                if (CommandStart().IsMatch(line) && (line.EndsWith(" .", StringComparison.Ordinal) || line[^1] is not ('.' or '!' or '?' or ':' or ','))) likely++;
            }
            groups++;
            if (i - body == 1) single++;
        }
        return groups >= 2 && single * 10 >= groups * 8 && likely * 10 >= commands * 8 && barred < commands;
    }

    private static CheatDraft ReadCommands(string text, bool keepText)
    {
        var draft = new CheatDraft { Kind = "commands with comments" };
        var nodes = new List<Node>();
        var lines = new List<string>();
        var topics = text.Split('\n').Select(l => TopicLine().Match(l.Trim())).Where(m => m.Success).Select(m => m.Groups[1].Value.Split(',')[0].Trim()).ToList();
        // one "% name" is the sheet's, several are its sections
        if (topics.Count == 1) draft.Title = topics[0];
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (TopicLine().Match(line) is { Success: true } topic)
            {
                Flush();
                if (topics.Count > 1) nodes.Add(new HeadingNode(2, [new Piece(topic.Groups[1].Value, Mark.Plain)]));
                continue;
            }
            // navi's own: "; a remark", "$ name: where the choices come from", "@ another file"
            if (topics.Count > 0 && line.Length > 1 && line[0] is ';' or '@' or '$' && (line[0] != '$' || line.Contains(':'))) continue;
            lines.Add(raw.TrimEnd());
        }
        Flush();
        return Map(nodes, draft, keepText);

        void Flush()
        {
            if (lines.Any(l => l.Trim().Length > 0)) nodes.Add(new CodeNode("bash", [.. lines]));
            lines.Clear();
        }
    }

    // ----- plain text -----

    private static CheatDraft ReadPlain(string text, bool keepText)
    {
        var w = new Writer(keepText);
        var draft = new CheatDraft { Kind = "text" };
        var lines = text.Split('\n').Select(l => l.TrimEnd()).ToList();
        bool started = false;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0) continue;
            var next = i + 1 < lines.Count ? lines[i + 1].Trim() : "";
            // underlined, "[Name]", "== Name ==", "NAME", "Name:"
            string? head = null;
            if (next.Length >= 3 && Underline().IsMatch(next) && line.Length <= 80) { head = line; i++; }
            else if (Boxed().Match(line) is { Success: true } boxed) head = boxed.Groups[1].Value + boxed.Groups[2].Value + boxed.Groups[3].Value;
            else if (line.Length is > 2 and <= 48 && line.EndsWith(':') && !line.Contains(" - ") && Sides(line) == null) head = line.TrimEnd(':');
            else if (line.Length is > 2 and <= 48 && line.Any(char.IsLetter) && !line.Any(char.IsLower) && line.Count(char.IsLetter) >= 4 && Sides(line) == null && next.Length > 0
                     && !CheatSheetParser.LooksLikeKeys(line) && !CheatSheetParser.LooksLikeCommand(line)) head = line;
            if (head != null)
            {
                head = head.Trim().TrimEnd(':').Trim();
                // "HARBOUR KEYS" is how headings were made without any
                if (head.Length > 5 && head.Contains(' ') && !head.Any(char.IsLower)) head = char.ToUpper(head[0]) + head[1..].ToLower();
                // the first one over another heading is the sheet's name
                if (!started && draft.Title.Length == 0 && i + 1 < lines.Count && lines.Skip(i + 1).Where(l => l.Trim().Length > 0).Skip(1).Any(l => Underline().IsMatch(l.Trim())) && w.Rows == 0)
                    draft.Title = head;
                else
                {
                    w.Open(head);
                    started = true;
                }
                continue;
            }
            if (Underline().IsMatch(line)) continue;
            PlainLine(w, line);
        }
        draft.Content = w.Content;
        draft.TextLines = w.TextLines;
        draft.KeptText = keepText;
        return draft;
    }

    private static void PlainLine(Writer w, string line)
    {
        var text = Regex.Replace(line.Trim(), @"^(?:[-*•·+]|\d+[.)])\s+(?=\S)", "");
        bool bullet = text.Length != line.Trim().Length;
        if (CheatSheetParser.FindSeparator(text) > 0) { w.Line(text); return; }
        if (Sides(text) is var (left, right)) w.Row(left, right, false);
        else if (CheatSheetParser.LooksLikeKeys(text) || CheatSheetParser.LooksLikeCommand(text)) w.Row(text, "", false);
        else if (bullet) w.Keep(text);
        else w.Text(text);
    }

    private static (string, string)? Sides(string text)
    {
        // columns made with spaces or tabs come first
        if (WordsApart().Match(text) is { Success: true } apart && apart.Groups[1].Length <= 60) return (apart.Groups[1].Value.Trim().TrimEnd(':', '-').Trim(), apart.Groups[2].Value.Trim().TrimStart('-', '=', ':', '–', '—').Trim());
        return Split(PiecesOf(text), false, out var left, out var right, out _) && right.Length > 0 ? (left, right) : null;
    }

    [GeneratedRegex(@"^([=\-~*_#])\1{2,}$")]
    private static partial Regex Underline();

    [GeneratedRegex(@"^\[([^\]|]{2,60})\]$|^[=*#~-]{2,}\s*([^=*#~\-|][^|=]{0,60}?)\s*[=*#~-]{2,}$|^={1,}\s+([^=|]{2,60}?)\s*=*$")]
    private static partial Regex Boxed();

    // ----- JSON -----

    private static readonly string[] JsonLeft = ["key", "keys", "shortcut", "shortcuts", "hotkey", "keybinding", "keybindings", "binding", "command", "cmd", "syntax", "code", "option", "flag", "snippet", "left", "term", "name", "title", "label", "input", "pattern", "formula", "alias", "word", "front", "question"];
    private static readonly string[] JsonRight = ["description", "desc", "action", "what", "meaning", "does", "right", "explanation", "definition", "purpose", "text", "details", "detail", "value", "note", "notes", "summary", "label", "effect", "result", "info", "help", "command", "back", "answer"];
    private static readonly string[] JsonSection = ["section", "category", "group", "topic", "area", "context", "heading", "mode"];
    private static readonly string[] JsonRows = ["rows", "items", "entries", "shortcuts", "commands", "keys", "keybindings", "bindings", "cheats", "lines", "children", "sections", "groups", "categories", "content", "data", "sheet", "list"];

    /// <summary>Null when it isn't JSON.</summary>
    private static CheatDraft? ReadJson(string text, string name)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 32 });
        }
        catch (JsonException) { return null; }
        using (doc)
        {
            var draft = new CheatDraft { Kind = "JSON" };
            var w = new Writer(true);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                // the sheet's own name and looks, when they're beside the rows
                bool named = root.EnumerateObject().Any(p => p.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object);
                if (named)
                {
                    draft.Title = Text(root, "title", "name", "sheet");
                    draft.Description = Text(root, "description", "summary", "about");
                    draft.Icon = IconFrom(Text(root, "icon"));
                    draft.Color = ColorFrom(Text(root, "color", "colour"));
                    draft.Tags = Text(root, "tags");
                    if (root.TryGetProperty("columns", out var cols) && cols.ValueKind == JsonValueKind.Number && cols.TryGetInt32(out var n)) { draft.Columns = n; draft.HasColumns = true; }
                }
                foreach (var p in root.EnumerateObject())
                {
                    if (named && p.Value.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object)) continue;
                    if (named && p.NameEquals("tags")) continue;
                    bool holder = JsonRows.Contains(p.Name.ToLowerInvariant()) && (p.Value.ValueKind == JsonValueKind.Array || p.Value.ValueKind == JsonValueKind.Object);
                    Json(w, holder ? "" : p.Name, p.Value, 0, p.Name, holder);
                }
            }
            else Json(w, "", root, 0, "", true);
            draft.Content = w.Content;
            return draft;
        }
    }

    private static string Text(JsonElement o, params string[] names)
    {
        foreach (var n in names)
            foreach (var p in o.EnumerateObject())
                if (p.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && Value(p.Value) is { Length: > 0 } v) return v;
        return "";
    }

    private static string Value(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString() ?? "",
        JsonValueKind.Number => e.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Array => e.EnumerateArray().All(x => x.ValueKind is JsonValueKind.String or JsonValueKind.Number) ? string.Join(" or ", e.EnumerateArray().Select(Value)) : "",
        _ => ""
    };

    private static string Spaced(string name) => Regex.Replace(name, @"(?<=[a-z])(?=[A-Z])|[_]+", " ").Trim() is { Length: > 0 } s ? char.ToUpper(s[0]) + s[1..] : name;

    private static void Json(Writer w, string section, JsonElement value, int depth, string name, bool holder)
    {
        if (depth > 8) return;
        if (section.Length > 0 && value.ValueKind is JsonValueKind.Array or JsonValueKind.Object) w.Open(Spaced(section));
        switch (value.ValueKind)
        {
            case JsonValueKind.Array:
            {
                // rows of cells
                var items = value.EnumerateArray().ToList();
                if (items.Count > 0 && items.All(x => x.ValueKind == JsonValueKind.Array && x.EnumerateArray().All(y => y.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))))
                {
                    Grid(w, items.Select(x => x.EnumerateArray().Select(Value).ToList()).ToList());
                    return;
                }
                string group = "";
                var top = w.Current;
                foreach (var e in items)
                {
                    if (e.ValueKind == JsonValueKind.Object)
                    {
                        // a part with rows of its own
                        var inner = e.EnumerateObject().FirstOrDefault(p => p.Value.ValueKind == JsonValueKind.Object
                            || (p.Value.ValueKind == JsonValueKind.Array && p.Value.EnumerateArray().Any(x => x.ValueKind is JsonValueKind.Object or JsonValueKind.Array)) || (p.Value.ValueKind == JsonValueKind.Array && JsonRows.Contains(p.Name.ToLowerInvariant()) && Text(e, "title", "name", "section", "category", "group").Length > 0));
                        if (inner.Value.ValueKind != JsonValueKind.Undefined)
                        {
                            var title = Text(e, "title", "name", "section", "category", "group", "heading", "label");
                            w.Open(title.Length > 0 ? title : Spaced(inner.Name));
                            Json(w, "", inner.Value, depth + 1, inner.Name, true);
                            continue;
                        }
                        var part = Text(e, JsonSection);
                        if (part.Length > 0 && part != group && e.EnumerateObject().Count() > 2)
                        {
                            group = part;
                            w.Open(part);
                        }
                        JsonRow(w, e, part);
                    }
                    else if (e.ValueKind == JsonValueKind.Array)
                    {
                        // ["Ctrl+F", "Find"]
                        var cells = e.EnumerateArray().ToList();
                        if (cells.Count >= 2 && cells.All(c => c.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))) w.Row(Value(cells[0]), string.Join(" — ", cells.Skip(1).Select(Value).Where(v => v.Length > 0)), false);
                        else Json(w, "", e, depth + 1, name, true);
                    }
                    else if (Value(e) is { Length: > 0 } line) PlainLine(w, line);
                }
                break;
            }
            case JsonValueKind.Object:
                foreach (var p in value.EnumerateObject())
                {
                    if (p.Name.StartsWith('$')) continue;
                    if (p.Value.ValueKind is JsonValueKind.Object && Text(p.Value, JsonRight) is { Length: > 0 } about && p.Value.EnumerateObject().All(x => x.Value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))) w.Row(p.Name, about, false);
                    else if (p.Value.ValueKind is JsonValueKind.Object || (p.Value.ValueKind is JsonValueKind.Array && Value(p.Value).Length == 0))
                    {
                        var back = w.Current;
                        Json(w, depth == 0 && holder ? p.Name : back.Title.Length > 0 && depth > 0 ? $"{back.Title} · {Spaced(p.Name)}" : p.Name, p.Value, depth + 1, p.Name, false);
                        if (depth > 0) w.Back(back);
                    }
                    else w.Row(p.Name, Value(p.Value), false);
                }
                break;
            default:
                if (Value(value) is { Length: > 0 } one) w.Row(name, one, false);
                break;
        }
    }

    private static void JsonRow(Writer w, JsonElement o, string section)
    {
        var values = o.EnumerateObject().Select(p => (Name: p.Name.ToLowerInvariant(), Text: Value(p.Value))).Where(p => p.Text.Length > 0 && !p.Name.StartsWith('$') && p.Name != "id").ToList();
        if (values.Count == 0) return;
        int li = -1;
        foreach (var n in JsonLeft)
            if ((li = values.FindIndex(v => v.Name == n)) >= 0) break;
        if (li < 0) li = 0;
        int ri = -1;
        foreach (var n in JsonRight)
            if ((ri = values.FindIndex(v => v.Name == n)) >= 0 && ri != li) break; else ri = -1;
        if (ri < 0) ri = values.FindIndex(v => v != values[li] && !JsonSection.Contains(v.Name));
        var right = ri < 0 ? "" : values[ri].Text;
        // what's left says more about it
        var more = values.Where((v, i) => i != li && i != ri && !JsonSection.Contains(v.Name) && v.Name is not ("icon" or "color" or "order" or "type")).Select(v => v.Name is "when" ? $"when {v.Text}" : v.Text);
        var all = new[] { right }.Concat(more).Where(t => t.Length > 0).Distinct().ToList();
        w.Row(values[li].Text, string.Join(" — ", all), false);
    }
}
