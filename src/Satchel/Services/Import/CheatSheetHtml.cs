using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Satchel.Services.Import;

public static partial class CheatSheetImport
{
    private static bool LooksLikeHtml(string start)
    {
        var head = start[..Math.Min(start.Length, 600)].ToLowerInvariant();
        if (head.StartsWith("<!doctype html", StringComparison.Ordinal) || head.StartsWith("<html", StringComparison.Ordinal)) return true;
        // a piece of a page — but a README often begins with a centred picture and is Markdown all the same
        return head.StartsWith('<') && HtmlStart().IsMatch(head) && !LooksLikeMarkdown(start);
    }

    [GeneratedRegex(@"^<(table|h[1-6]|ul|ol|dl|div|section|article|body|head|meta|p|pre)\b[^>]*>")]
    private static partial Regex HtmlStart();

    internal static CheatDraft ReadHtml(string html, string name, bool keepText)
    {
        var draft = new CheatDraft { Kind = "a web page" };
        var title = Regex.Match(html, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var pageTitle = title.Success ? Flat(WebUtility.HtmlDecode(title.Groups[1].Value)).Trim() : "";
        var about = Regex.Match(html, @"<meta[^>]+name\s*=\s*[""']description[""'][^>]+content\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
        if (about.Success) draft.Description = Sentence(WebUtility.HtmlDecode(about.Groups[1].Value));
        // only the page's own part, when it says which that is
        var main = Regex.Match(html, @"<(main|article)\b[^>]*>(.*)</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var nodes = HtmlNodes(main.Success && main.Length > html.Length / 8 ? main.Groups[2].Value : html);
        Map(nodes, draft, keepText);
        // "Vim cheat sheet - Some site": what's before the dash
        if (draft.Title.Length == 0 && pageTitle.Length > 0) draft.Title = Regex.Split(pageTitle, @"\s+[|·–—-]\s+")[0];
        return draft;
    }

    private static readonly HashSet<string> Skipped = ["script", "style", "svg", "noscript", "template", "iframe", "nav", "footer", "form", "select", "button", "head", "aside", "canvas", "video", "audio", "object", "math"];
    private static readonly HashSet<string> Voids = ["br", "hr", "img", "input", "meta", "link", "area", "base", "col", "embed", "source", "track", "wbr"];
    private static readonly HashSet<string> BlockTags = ["p", "div", "section", "article", "main", "header", "body", "html", "figure", "figcaption", "address", "fieldset", "details", "center", "blockquote"];

    /// <summary>A web page (or a piece of one) as headings, tables, lists, code and text. Forgiving: tags nobody closed are fine.</summary>
    internal static List<Node> HtmlNodes(string html)
    {
        var nodes = new List<Node>();
        var text = new List<Piece>();
        var skip = new Stack<string>();
        var lists = new Stack<(bool Ordered, int Number)>();
        int heading = 0;
        bool quote = false, item = false;
        string itemNumber = "";
        int itemAt = -1;
        // a table being read; one inside another is read as part of its cell
        int tables = 0;
        List<List<List<Piece>>>? rows = null;
        List<List<Piece>>? row = null;
        List<Piece>? cell = null;
        List<string>? header = null;
        bool headerRow = false;
        // a code block
        StringBuilder? pre = null;
        string preLanguage = "";
        List<Piece>? term = null;
        var marks = new Stack<Core>();

        Core Style() => marks.Count > 0 ? marks.Peek() : new Core("", Mark.Plain);

        void Put(string words)
        {
            if (words.Length == 0) return;
            (cell ?? text).Add(new Piece(words, Style().Mark));
        }

        void Flush()
        {
            var pieces = Tidy(text);
            text = [];
            if (IsBlank(pieces)) { item = false; return; }
            if (heading > 0) nodes.Add(new HeadingNode(heading, pieces));
            else if (item)
            {
                nodes.Add(new ItemNode(Math.Max(0, lists.Count - 1), itemNumber, pieces, false));
                itemAt = nodes.Count - 1;
            }
            else nodes.Add(new TextNode(pieces, quote) { Inside = lists.Count });
            item = false;
            itemNumber = "";
        }

        // the list's line that what comes now belongs to
        void HasMore()
        {
            if (lists.Count > 0 && itemAt == nodes.Count - 1 && itemAt >= 0 && nodes[itemAt] is ItemNode parent)
                nodes[itemAt] = new ItemNode(parent.Depth, parent.Number, parent.Text, true);
        }

        void EndCell()
        {
            if (cell == null) return;
            row ??= [];
            row.Add(Tidy(cell));
            cell = null;
        }

        void EndRow()
        {
            EndCell();
            if (row is { Count: > 0 })
            {
                if (headerRow && header == null && rows!.Count == 0) header = row.Select(c => Marked(c)).ToList();
                else rows!.Add(row);
            }
            row = null;
            headerRow = false;
        }

        foreach (Match m in HtmlToken().Matches(html))
        {
            if (m.Groups["text"].Success)
            {
                if (skip.Count > 0) continue;
                var raw = WebUtility.HtmlDecode(m.Groups["text"].Value);
                if (pre != null) { pre.Append(raw); continue; }
                Put(Regex.Replace(raw, @"\s+", " "));
                continue;
            }
            if (!m.Groups["tag"].Success) continue; // a comment
            bool close = m.Groups["close"].Value.Length > 0;
            var tag = m.Groups["tag"].Value.ToLowerInvariant();
            var attributes = m.Groups["attr"].Value;
            if (skip.Count > 0)
            {
                if (tag != skip.Peek()) { if (!close && Skipped.Contains(tag) && !attributes.EndsWith('/')) skip.Push(tag); continue; }
                if (close) skip.Pop(); else if (!attributes.EndsWith('/')) skip.Push(tag);
                continue;
            }
            if (Skipped.Contains(tag))
            {
                if (!close && !attributes.EndsWith('/') && !Voids.Contains(tag)) skip.Push(tag);
                continue;
            }
            if (pre != null && tag != "pre")
            {
                // highlighted code is full of spans; only a line break matters
                if (tag == "br") pre.Append('\n');
                if (tag == "code" && !close && preLanguage.Length == 0) preLanguage = LanguageOf(attributes);
                continue;
            }
            switch (tag)
            {
                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    if (cell != null) break;
                    Flush();
                    heading = close ? 0 : tag[1] - '0';
                    break;
                case "summary":
                    if (cell != null) break;
                    Flush();
                    heading = close ? 0 : 4;
                    break;
                case "br":
                    (cell ?? text).Add(new Piece("\n", Mark.Plain));
                    break;
                case "hr":
                    if (cell == null) Flush();
                    break;
                case "pre":
                    if (close)
                    {
                        if (pre != null)
                        {
                            var lines = pre.ToString().Replace("\r", "").Split('\n').Select(l => l.TrimEnd()).ToList();
                            while (lines.Count > 0 && lines[0].Length == 0) lines.RemoveAt(0);
                            while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
                            if (cell != null) cell.Add(new Piece(string.Join(" ", lines.Select(l => l.Trim())), Mark.Code));
                            else if (lines.Count > 0)
                            {
                                HasMore();
                                nodes.Add(new CodeNode(preLanguage, lines) { Inside = lists.Count });
                            }
                        }
                        pre = null;
                    }
                    else
                    {
                        if (cell == null) Flush();
                        pre = new StringBuilder();
                        preLanguage = LanguageOf(attributes);
                    }
                    break;
                case "table":
                    if (!close)
                    {
                        if (tables++ == 0) { Flush(); rows = []; header = null; row = null; cell = null; headerRow = false; }
                    }
                    else if (tables > 0 && --tables == 0 && rows != null)
                    {
                        EndRow();
                        if (rows.Count > 0)
                        {
                            HasMore();
                            nodes.Add(new TableNode { Header = header, Rows = rows, Inside = lists.Count });
                        }
                        rows = null;
                    }
                    break;
                case "caption":
                    if (tables == 1 && !close) { cell = []; }
                    else if (tables == 1 && cell != null)
                    {
                        var name = Tidy(cell);
                        cell = null;
                        if (!IsBlank(name)) nodes.Add(new HeadingNode(4, name));
                    }
                    break;
                case "thead" or "tbody" or "tfoot" or "colgroup":
                    break;
                case "tr":
                    if (tables != 1) break;
                    EndRow();
                    if (!close) row = [];
                    break;
                case "td" or "th":
                    if (tables != 1) break;
                    EndCell();
                    if (!close)
                    {
                        cell = [];
                        if (tag == "th" && (row == null || row.Count == 0)) headerRow = true;
                        else if (tag == "td") headerRow = false;
                    }
                    break;
                case "ul" or "ol":
                    if (cell != null) break;
                    Flush();
                    if (!close)
                    {
                        HasMore();
                        lists.Push((tag == "ol", 0));
                    }
                    else if (lists.Count > 0) lists.Pop();
                    break;
                case "li":
                    if (cell != null) { if (!close && cell.Count > 0) cell.Add(new Piece("\n", Mark.Plain)); break; }
                    Flush();
                    if (!close)
                    {
                        item = true;
                        if (lists.Count > 0 && lists.Pop() is var list)
                        {
                            lists.Push((list.Ordered, list.Number + 1));
                            itemNumber = list.Ordered ? list.Number + 1 + "." : "";
                        }
                    }
                    break;
                case "dt":
                    if (cell != null) break;
                    if (!close) { Flush(); if (term is { Count: > 0 }) { } term = null; }
                    else { term = Tidy(text); text = []; }
                    break;
                case "dd":
                    if (cell != null) break;
                    if (!close) { term ??= Tidy(text); text = []; }
                    else
                    {
                        var words = Tidy(text);
                        text = [];
                        if (term is { Count: > 0 } && !IsBlank(term)) nodes.Add(new TermNode(term, words));
                        else if (!IsBlank(words)) nodes.Add(new TextNode(words));
                        term = null;
                    }
                    break;
                case "code" or "tt" or "samp": Style2(Mark.Code); break;
                case "kbd": Style2(Mark.Key); break;
                case "b" or "strong": Style2(Mark.Bold); break;
                case "blockquote":
                    if (cell != null) break;
                    Flush();
                    quote = !close;
                    break;
                default:
                    if (BlockTags.Contains(tag))
                    {
                        if (cell != null) { if (cell.Count > 0 && !close) cell.Add(new Piece("\n", Mark.Plain)); }
                        else if (heading == 0 && term == null) { bool was = item && IsBlank(text); Flush(); item = was; }
                    }
                    break;

                    void Style2(Mark mark)
                    {
                        if (!close) marks.Push(new Core(tag, Style().Mark == Mark.Key ? Mark.Key : mark));
                        else if (marks.Any(x => x.Tag == tag)) while (marks.Pop().Tag != tag) { }
                    }
            }
        }
        if (rows != null) { EndRow(); if (rows.Count > 0) nodes.Add(new TableNode { Header = header, Rows = rows }); }
        Flush();
        // keep the first level free for the page's own name
        return nodes;
    }

    private readonly record struct Core(string Tag, Mark Mark);

    private static string LanguageOf(string attributes)
    {
        var m = Regex.Match(attributes, @"(?:language|lang|highlight-source|brush:)[-: ]*([A-Za-z0-9+#]+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : "";
    }

    /// <summary>Neighbouring pieces of a kind joined, spaces made one, the ends trimmed.</summary>
    private static List<Piece> Tidy(List<Piece> pieces)
    {
        var list = new List<Piece>();
        foreach (var p in pieces)
        {
            if (p.Text.Length == 0) continue;
            if (list.Count > 0 && list[^1].Mark == p.Mark && p.Mark is Mark.Plain or Mark.Bold && list.Count > 0 && list[^1].Mark == p.Mark) list[^1] = new Piece(list[^1].Text + p.Text, p.Mark);
            else list.Add(p);
        }
        for (int i = 0; i < list.Count; i++) list[i] = list[i] with { Text = Regex.Replace(Flat(list[i].Text), @" ?\n ?", "\n") };
        while (list.Count > 0 && list[0].Text.Trim().Length == 0) list.RemoveAt(0);
        while (list.Count > 0 && list[^1].Text.Trim().Length == 0) list.RemoveAt(list.Count - 1);
        if (list.Count > 0) list[0] = list[0] with { Text = list[0].Text.TrimStart() };
        if (list.Count > 0) list[^1] = list[^1] with { Text = list[^1].Text.TrimEnd() };
        return list;
    }

    [GeneratedRegex(@"<!--.*?-->|<(?<close>/?)(?<tag>[A-Za-z][A-Za-z0-9]*)(?<attr>(?:[^>""']|""[^""]*""|'[^']*')*)>|<[!?][^>]*>|(?<text>[^<]+|<)", RegexOptions.Singleline)]
    private static partial Regex HtmlToken();
}
