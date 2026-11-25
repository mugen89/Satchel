using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.DefinitionLists;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Satchel.Services.Import;

public static partial class CheatSheetImport
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseGridTables()
        .UseTaskLists()
        .UseDefinitionLists()
        .UseEmphasisExtras()
        .UseAutoLinks()
        .UseListExtras()
        .Build();

    /// <summary>Headings, tables, code blocks or lists in Markdown's way.</summary>
    internal static bool LooksLikeMarkdown(string text)
    {
        int bullets = 0;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.StartsWith('#') || line.TrimStart().StartsWith("```", StringComparison.Ordinal) || IsTableRule(line)) return true;
            if (Bullet().IsMatch(line) && (line.Contains('`') || line.Contains("**")) && ++bullets > 1) return true;
        }
        return false;
    }

    [GeneratedRegex(@"^\s*[-*+]\s+\S")]
    private static partial Regex Bullet();

    internal static CheatDraft ReadMarkdown(string text, string title, bool keepText)
    {
        // "{: .class}" lines and "{#anchors}" are for web pages; comments are for writers
        text = Regex.Replace(text, @"<!--.*?-->", "", RegexOptions.Singleline);
        text = Regex.Replace(text, @"^\s*\{[:#.][^}\n]*\}\s*$", "", RegexOptions.Multiline);
        if (TldrPage().IsMatch(text)) text = FromTldr(text);
        text = WithTableRules(text);
        var nodes = new List<Node>();
        Blocks(Markdown.Parse(text, Pipeline), nodes, 0, 0);
        return Map(nodes, new CheatDraft { Kind = "Markdown", Title = title }, keepText);
    }

    /// <summary>A tldr page: the name, what it is in quoted lines, then "- What it does:" and the command in code.</summary>
    [GeneratedRegex(@"\A\s*#[ \t]+[^\n]+\n\s*(?:>[^\n]*\n)+(?=[\s\S]*^- [^\n]+:[ \t]*\n[ \t]*\n`[^`\n]+`[ \t]*$)", RegexOptions.Multiline)]
    private static partial Regex TldrPage();

    private static string FromTldr(string text)
    {
        // the quoted lines are the description; "More information" and "See also" stay quoted
        text = Regex.Replace(text, @"^>[ \t]*(?!More information|See also)(?=\S)", "", RegexOptions.Multiline);
        text = Regex.Replace(text, @"^(?=>)", "\n", RegexOptions.Multiline);
        // "{{[-a|--all]}}" is either of them, "{{name}}" is what you put in
        text = Regex.Replace(text, @"\{\{\[([^|\]\n]+)\|([^\]\n]+)\]\}\}", "$2");
        text = Regex.Replace(text, @"\{\{([^{}\n]+)\}\}", "<$1>");
        // "[c]reate" only shows where a letter comes from
        return Regex.Replace(text, @"^- .*$", m => Regex.Replace(m.Value, @"\[(\w{1,3})\](?=\w)|(?<=\w)\[(\w{1,3})\]", "$1$2"), RegexOptions.Multiline);
    }

    /// <summary>Tables without a header, or with their rule further down (kramdown's way), get an empty header, so they're read as tables.</summary>
    private static string WithTableRules(string text)
    {
        var lines = text.Split('\n').ToList();
        bool fence = false;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i].TrimStart();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal)) fence = !fence;
            if (fence || !IsBarRow(line)) continue;
            int end = i;
            while (end + 1 < lines.Count && IsBarRow(lines[end + 1].TrimStart())) end++;
            if (end > i && IsTableRule(lines[i + 1])) { i = end; continue; }
            for (int k = end; k >= i; k--)
                if (IsTableRule(lines[k])) { lines.RemoveAt(k); end--; }
            if (end < i) { i = end; continue; }
            int cells = SplitCells(lines[i]).Count;
            // (a table inside a list keeps its place there)
            var indent = lines[i][..(lines[i].Length - line.Length)];
            lines.Insert(i, indent + "|" + string.Concat(Enumerable.Repeat(" --- |", cells)));
            lines.Insert(i, indent + "|" + string.Concat(Enumerable.Repeat("   |", cells)));
            // a table needs an empty line before it
            if (i > 0 && lines[i - 1].Trim().Length > 0) { lines.Insert(i, ""); end++; }
            i = end + 2;
        }
        return string.Join('\n', lines);
    }

    private static bool IsBarRow(string line) => line.StartsWith('|') && line.TrimEnd().Length > 2 && line.TrimEnd().EndsWith('|');

    private static void Blocks(ContainerBlock container, List<Node> nodes, int depth, int inside)
    {
        foreach (var block in container)
        {
            switch (block)
            {
                case HeadingBlock h:
                    if (Pieces(h.Inline) is { Count: > 0 } heading && !IsBlank(heading)) nodes.Add(new HeadingNode(h.Level, heading));
                    break;
                case Table t:
                    nodes.Add(TableOf(t, inside));
                    break;
                case ListBlock list:
                    if (!IsContents(list)) Items(list, nodes, inside);
                    break;
                case FencedCodeBlock f:
                    nodes.Add(new CodeNode(f.Info ?? "", LinesOf(f)) { Inside = inside });
                    break;
                case CodeBlock c:
                    nodes.Add(new CodeNode("", LinesOf(c)) { Inside = inside });
                    break;
                case QuoteBlock q:
                    foreach (var inner in q)
                    {
                        if (inner is ParagraphBlock qp) nodes.Add(new TextNode(Pieces(qp.Inline), true) { Inside = inside });
                        else if (inner is ContainerBlock qc && depth < 8) Blocks(qc, nodes, depth + 1, inside);
                    }
                    break;
                case DefinitionList dl:
                    foreach (var item in dl.OfType<DefinitionItem>())
                    {
                        var term = new List<Piece>();
                        var words = new List<Piece>();
                        foreach (var part in item)
                        {
                            if (part is DefinitionTerm name)
                            {
                                if (term.Count > 0) term.Add(new Piece(" / ", Mark.Plain));
                                term.AddRange(Pieces(name.Inline));
                            }
                            else if (part is ParagraphBlock dp)
                            {
                                if (words.Count > 0) words.Add(new Piece(" · ", Mark.Plain));
                                words.AddRange(Pieces(dp.Inline));
                            }
                        }
                        if (term.Count > 0) nodes.Add(new TermNode(term, words) { Inside = inside });
                    }
                    break;
                case ParagraphBlock p:
                    if (Pieces(p.Inline) is { Count: > 0 } words2 && !IsBlank(words2)) nodes.Add(new TextNode(words2) { Inside = inside });
                    break;
                case HtmlBlock html:
                    if (depth < 4) nodes.AddRange(HtmlNodes(string.Join('\n', LinesOf(html))));
                    break;
                case ThematicBreakBlock or LinkReferenceDefinitionGroup:
                    break;
                case ContainerBlock inner:
                    if (depth < 8) Blocks(inner, nodes, depth + 1, inside);
                    break;
            }
        }
    }

    private static List<string> LinesOf(LeafBlock block)
    {
        var list = new List<string>();
        if (block.Lines.Lines == null) return list;
        for (int i = 0; i < block.Lines.Count; i++) list.Add(block.Lines.Lines[i].Slice.ToString().TrimEnd('\r'));
        while (list.Count > 0 && list[^1].Trim().Length == 0) list.RemoveAt(list.Count - 1);
        return list;
    }

    /// <summary>A list that only points at the headings of the same page.</summary>
    private static bool IsContents(ListBlock list)
    {
        int links = 0, all = 0;
        foreach (var p in list.Descendants<ParagraphBlock>())
        {
            all++;
            if (p.Inline?.FirstChild is LinkInline { IsImage: false, NextSibling: null, Url: ['#', ..] }) links++;
        }
        return all > 0 && links == all;
    }

    private static void Items(ListBlock list, List<Node> nodes, int depth)
    {
        int number = 1;
        if (list.IsOrdered && int.TryParse(list.OrderedStart, out var from)) number = from;
        foreach (var item in list.OfType<ListItemBlock>())
        {
            var text = item.OfType<ParagraphBlock>().FirstOrDefault();
            bool children = item.Any(b => b is ListBlock or Table or CodeBlock);
            if (text != null) nodes.Add(new ItemNode(depth, list.IsOrdered ? number + "." : "", Pieces(text.Inline), children));
            number++;
            foreach (var block in item)
            {
                if (ReferenceEquals(block, text)) continue;
                switch (block)
                {
                    case ListBlock inner: Items(inner, nodes, depth + 1); break;
                    case ParagraphBlock p: nodes.Add(new ItemNode(depth + 1, "", Pieces(p.Inline), false)); break;
                    case Table t: nodes.Add(TableOf(t, depth + 1)); break;
                    case CodeBlock c: nodes.Add(new CodeNode((c as FencedCodeBlock)?.Info ?? "", LinesOf(c)) { Inside = depth + 1 }); break;
                    case QuoteBlock q:
                        foreach (var said in q.OfType<ParagraphBlock>()) nodes.Add(new TextNode(Pieces(said.Inline), true) { Inside = depth + 1 });
                        break;
                }
            }
        }
    }

    private static TableNode TableOf(Table table, int inside)
    {
        List<string>? header = null;
        var rows = new List<List<List<Piece>>>();
        foreach (var row in table.OfType<TableRow>())
        {
            var cells = row.OfType<TableCell>().Select(CellOf).ToList();
            if (row.IsHeader && header == null && rows.Count == 0) header = cells.Select(c => Marked(c)).ToList();
            else rows.Add(cells);
        }
        return new TableNode { Header = header, Rows = rows, Inside = inside };
    }

    private static List<Piece> CellOf(TableCell cell)
    {
        var pieces = new List<Piece>();
        foreach (var p in cell.Descendants<ParagraphBlock>())
        {
            if (pieces.Count > 0) pieces.Add(new Piece("\n", Mark.Plain));
            // "\|" in a cell's code is a plain bar
            pieces.AddRange(Pieces(p.Inline, false).Select(x => x.Mark == Mark.Code ? x with { Text = x.Text.Replace("\\|", "|") } : x));
        }
        return pieces;
    }

    /// <summary>A paragraph's words in pieces: code, bold, keys (&lt;kbd&gt;), the rest; of a link alone on its line where it goes too (not in tables).</summary>
    private static List<Piece> Pieces(ContainerInline? container, bool addresses = true)
    {
        var list = new List<Piece>();
        var style = Mark.Plain;
        Walk(container, Mark.Plain);
        // neighbours of a kind are one piece
        for (int i = list.Count - 1; i > 0; i--)
            if (list[i].Mark == list[i - 1].Mark && list[i].Mark != Mark.Code && list[i].Mark != Mark.Key)
            {
                list[i - 1] = new Piece(list[i - 1].Text + list[i].Text, list[i].Mark);
                list.RemoveAt(i);
            }
        return list;

        void Add(string text, Mark mark)
        {
            if (text.Length > 0) list.Add(new Piece(text, style != Mark.Plain ? style : mark));
        }

        void Walk(ContainerInline? inlines, Mark mark)
        {
            if (inlines == null) return;
            foreach (var inline in inlines)
            {
                switch (inline)
                {
                    case LiteralInline l: Add(l.Content.ToString(), mark); break;
                    case CodeInline c: Add(c.Content, Mark.Code); break;
                    case LineBreakInline: list.Add(new Piece("\n", Mark.Plain)); break;
                    case HtmlEntityInline e: Add(e.Transcoded.ToString(), mark); break;
                    case AutolinkInline a: Add(a.Url, mark); break;
                    case TaskList: break;
                    case HtmlInline h:
                    {
                        var tag = h.Tag.ToLowerInvariant();
                        if (tag.StartsWith("<br", StringComparison.Ordinal)) list.Add(new Piece("\n", Mark.Plain));
                        else if (tag.StartsWith("<kbd", StringComparison.Ordinal)) style = Mark.Key;
                        else if (tag.StartsWith("<code", StringComparison.Ordinal)) style = Mark.Code;
                        else if (tag is "<b>" or "<strong>") style = Mark.Bold;
                        else if (tag is "</kbd>" or "</code>" or "</b>" or "</strong>") style = Mark.Plain;
                        break;
                    }
                    case LinkInline { IsImage: true } image:
                        // a picture's words only where there's nothing else
                        if (image.NextSibling == null && image.PreviousSibling == null) break;
                        break;
                    case LinkInline link:
                    {
                        int before = list.Count;
                        Walk(link, mark);
                        // nothing but a link on the line: where it goes is what there is to know
                        if (addresses && link.Parent == container && link.NextSibling == null && link.PreviousSibling == null && link.Url is { } url && url.Contains("://", StringComparison.Ordinal) && list.Count > before)
                            list.Add(new Piece(" — " + url, Mark.Plain));
                        break;
                    }
                    case EmphasisInline { DelimiterChar: '*' or '_', DelimiterCount: >= 2 } bold: Walk(bold, Mark.Bold); break;
                    case ContainerInline other: Walk(other, mark); break;
                }
            }
        }
    }
}
