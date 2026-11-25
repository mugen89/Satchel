using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Satchel.Services.Import;

/// <summary>
/// E-books (1.5.8): an EPUB (2 or 3) becomes one Markdown document for the Library's reader — the title and author at the
/// top, the cover, then each chapter in reading order (headings one level down, so the book's title stays the top), with
/// its pictures, lists, quotes, tables and links. Named HTML entities are turned into characters first, so XHTML that
/// isn't strict XML still reads.
/// </summary>
public static partial class EpubConverter
{
    private static readonly XNamespace Opf = "http://www.idpf.org/2007/opf";
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace Container = "urn:oasis:names:tc:opendocument:xmlns:container";

    public static bool IsEpub(byte[] bytes)
    {
        if (bytes.Length < 4 || bytes[0] != 'P' || bytes[1] != 'K') return false;
        try
        {
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            if (zip.GetEntry("mimetype") is { } m)
            {
                using var r = new StreamReader(m.Open());
                if (r.ReadToEnd().Trim() == "application/epub+zip") return true;
            }
            return zip.GetEntry("META-INF/container.xml") != null;
        }
        catch (InvalidDataException) { return false; }
    }

    public static ConvertedDoc Convert(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var notes = new List<string>();
        var container = XDocument.Parse(Text(zip, "META-INF/container.xml") ?? throw new InvalidDataException("This e-book has no table of its parts (META-INF/container.xml)."));
        var opfPath = container.Descendants(Container + "rootfile").Select(r => (string?)r.Attribute("full-path")).FirstOrDefault(p => !string.IsNullOrEmpty(p))
                      ?? throw new InvalidDataException("This e-book doesn't say where its contents are.");
        var opf = XDocument.Parse(Clean(Text(zip, opfPath) ?? throw new InvalidDataException("This e-book's contents are missing.")));
        var opfDir = Dir(opfPath);

        string? title = opf.Descendants(Dc + "title").Select(t => Squash(t.Value)).FirstOrDefault(t => t.Length > 0);
        var authors = opf.Descendants(Dc + "creator").Select(c => Squash(c.Value)).Where(c => c.Length > 0).Distinct().ToList();
        var items = opf.Descendants(Opf + "item").Select(i => new
        {
            Id = (string?)i.Attribute("id") ?? "",
            Href = (string?)i.Attribute("href") ?? "",
            Type = (string?)i.Attribute("media-type") ?? "",
            Props = (string?)i.Attribute("properties") ?? ""
        }).ToList();
        var byId = items.Where(i => i.Id.Length > 0).GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.First());

        var images = new List<DocImage>();
        var imageNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? AddImage(string path)
        {
            if (imageNames.TryGetValue(path, out var known)) return known;
            var entry = zip.GetEntry(path);
            if (entry == null) return null;
            using var s = entry.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            var name = Path.GetFileName(path);
            if (name.Length == 0 || images.Any(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))) name = $"{images.Count + 1}-{name}";
            images.Add(new DocImage(name, ms.ToArray()));
            imageNames[path] = name;
            return name;
        }

        var md = new StringBuilder();
        md.Append("# ").Append(Escape(title ?? "Untitled book")).Append("\n\n");
        if (authors.Count > 0) md.Append('*').Append(Escape(string.Join(", ", authors))).Append("*\n\n");
        // the cover: an item marked so (EPUB 3), or the one a <meta name="cover"> names (EPUB 2)
        var coverId = opf.Descendants(Opf + "meta").Where(m => (string?)m.Attribute("name") == "cover").Select(m => (string?)m.Attribute("content")).FirstOrDefault();
        var cover = items.FirstOrDefault(i => i.Props.Split(' ').Contains("cover-image")) ?? (coverId != null && byId.TryGetValue(coverId, out var c) ? c : null);
        if (cover != null && cover.Type.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && AddImage(Resolve(opfDir, cover.Href)) is { } coverName)
            md.Append("![Cover](").Append(coverName).Append(")\n\n");

        int chapters = 0;
        foreach (var idref in opf.Descendants(Opf + "itemref").Select(r => (string?)r.Attribute("idref")))
        {
            if (idref == null || !byId.TryGetValue(idref, out var item) || item.Props.Split(' ').Contains("nav")) continue;
            var path = Resolve(opfDir, item.Href);
            var html = Text(zip, path);
            if (html == null) { notes.Add($"A part of the book was missing ({item.Href})."); continue; }
            var chapter = Chapter(html, Dir(path), AddImage);
            // a cover page that's only the cover picture again: skip it
            if (cover != null && Regex.IsMatch(chapter.Trim(), @"^!\[[^\]]*\]\([^)]*\)$") && imageNames.Count > 0) continue;
            if (chapter.Trim().Length == 0) continue;
            md.Append(chapter.Trim()).Append("\n\n");
            chapters++;
        }
        if (chapters == 0) throw new InvalidDataException("This e-book has no readable chapters.");
        var markdown = Regex.Replace(md.ToString(), @"\n{3,}", "\n\n").TrimEnd() + "\n";
        return new ConvertedDoc(markdown, title, images, notes);
    }

    // ----- one chapter -----

    private static string Chapter(string html, string dir, Func<string, string?> addImage)
    {
        XDocument doc;
        try { doc = XDocument.Parse(Clean(html)); }
        catch (System.Xml.XmlException)
        {
            // not XML after all: its text, paragraph by paragraph
            var text = WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(html, @"(?is)<(script|style)\b.*?</\1>", ""), @"(?s)<[^>]+>", "\n"));
            return string.Join("\n\n", text.Split('\n').Select(Squash).Where(l => l.Length > 0).Select(Escape));
        }
        var body = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "body") ?? doc.Root;
        if (body == null) return "";
        var sb = new StringBuilder();
        Blocks(body, sb, new Ctx(dir, addImage));
        return sb.ToString();
    }

    private sealed record Ctx(string Dir, Func<string, string?> AddImage, int ListDepth = 0, string Quote = "");

    private static readonly HashSet<string> BlockTags =
        ["p", "div", "section", "article", "header", "footer", "main", "aside", "figure", "figcaption", "blockquote", "ul", "ol", "li", "pre", "hr",
         "table", "h1", "h2", "h3", "h4", "h5", "h6", "dl", "dt", "dd", "center", "address"];

    private static void Blocks(XElement parent, StringBuilder sb, Ctx ctx)
    {
        var inline = new StringBuilder();
        void FlushInline()
        {
            var text = Squash(inline.ToString());
            if (text.Length > 0) Para(sb, ctx, text);
            inline.Clear();
        }
        foreach (var node in parent.Nodes())
        {
            if (node is XText t) { inline.Append(Escape(t.Value)); continue; }
            if (node is not XElement e) continue;
            var name = e.Name.LocalName.ToLowerInvariant();
            if (name is "script" or "style" or "nav" or "head") continue;
            if (!BlockTags.Contains(name)) { inline.Append(Inline(e, ctx)); continue; }
            FlushInline();
            switch (name)
            {
                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                {
                    int level = Math.Min(6, name[1] - '0' + 1);
                    var text = Squash(Inline(e, ctx));
                    if (text.Length > 0) sb.Append(ctx.Quote).Append(new string('#', level)).Append(' ').Append(text).Append("\n\n");
                    break;
                }
                case "p" or "figcaption" or "dt" or "dd" or "address":
                {
                    if (e.Elements().Any(c => BlockTags.Contains(c.Name.LocalName.ToLowerInvariant()))) Blocks(e, sb, ctx);
                    else
                    {
                        var text = Squash(Inline(e, ctx));
                        if (text.Length > 0) Para(sb, ctx, text);
                    }
                    break;
                }
                case "blockquote":
                    Blocks(e, sb, ctx with { Quote = ctx.Quote + "> " });
                    break;
                case "ul" or "ol":
                {
                    int n = 1;
                    foreach (var li in e.Elements().Where(x => x.Name.LocalName.Equals("li", StringComparison.OrdinalIgnoreCase)))
                    {
                        var marker = name == "ol" ? $"{n++}. " : "- ";
                        var indent = new string(' ', ctx.ListDepth * 2);
                        var own = Squash(string.Concat(li.Nodes().Select(x => x is XText tx ? Escape(tx.Value)
                            : x is XElement xe && !BlockTags.Contains(xe.Name.LocalName.ToLowerInvariant()) ? Inline(xe, ctx) : "")));
                        // a paragraph inside the item counts as its text
                        if (own.Length == 0 && li.Elements().FirstOrDefault(x => x.Name.LocalName is "p" or "div") is { } inner) own = Squash(Inline(inner, ctx));
                        sb.Append(ctx.Quote).Append(indent).Append(marker).Append(own).Append('\n');
                        foreach (var nested in li.Elements().Where(x => x.Name.LocalName is "ul" or "ol"))
                            Blocks(new XElement("wrap", nested), sb, ctx with { ListDepth = ctx.ListDepth + 1 });
                    }
                    if (ctx.ListDepth == 0) sb.Append('\n');
                    break;
                }
                case "pre":
                    sb.Append(ctx.Quote).Append("```\n").Append(e.Value.Replace("\r\n", "\n").TrimEnd()).Append("\n```\n\n");
                    break;
                case "hr":
                    sb.Append(ctx.Quote).Append("---\n\n");
                    break;
                case "table":
                {
                    var rows = e.Descendants().Where(x => x.Name.LocalName == "tr").ToList();
                    for (int r = 0; r < rows.Count; r++)
                    {
                        var cells = rows[r].Elements().Where(x => x.Name.LocalName is "td" or "th").Select(x => Squash(Inline(x, ctx)).Replace("|", "\\|")).ToList();
                        if (cells.Count == 0) continue;
                        sb.Append(ctx.Quote).Append("| ").Append(string.Join(" | ", cells)).Append(" |\n");
                        if (r == 0) sb.Append(ctx.Quote).Append('|').Append(string.Concat(cells.Select(_ => " --- |"))).Append('\n');
                    }
                    sb.Append('\n');
                    break;
                }
                default:
                    Blocks(e, sb, ctx);
                    break;
            }
        }
        FlushInline();
    }

    private static void Para(StringBuilder sb, Ctx ctx, string text) => sb.Append(ctx.Quote).Append(text).Append("\n\n");

    private static string Inline(XElement e, Ctx ctx)
    {
        var name = e.Name.LocalName.ToLowerInvariant();
        string Kids() => string.Concat(e.Nodes().Select(n => n is XText t ? Escape(t.Value) : n is XElement x ? Inline(x, ctx) : ""));
        switch (name)
        {
            case "em" or "i" or "cite" or "var":
            {
                var inner = Kids();
                return inner.Trim().Length == 0 ? inner : Wrap(inner, "*");
            }
            case "strong" or "b":
            {
                var inner = Kids();
                return inner.Trim().Length == 0 ? inner : Wrap(inner, "**");
            }
            case "code" or "kbd" or "samp" or "tt":
                return "`" + e.Value.Replace("`", "'") + "`";
            case "br":
                return "  \n";
            case "a":
            {
                var href = (string?)e.Attribute("href") ?? "";
                var inner = Kids();
                // links inside the book become text; links out stay links
                return href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    ? $"[{inner.Trim()}]({href})"
                    : inner;
            }
            case "img" or "image":
            {
                var src = (string?)e.Attribute("src") ?? e.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value ?? "";
                if (src.Length == 0 || src.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return "";
                var stored = ctx.AddImage(Resolve(ctx.Dir, src));
                var alt = Squash((string?)e.Attribute("alt") ?? "");
                return stored == null ? "" : $"\n\n![{Escape(alt)}]({stored})\n\n";
            }
            case "svg":
                return string.Concat(e.Descendants().Where(x => x.Name.LocalName == "image").Select(x => Inline(x, ctx)));
            case "sup":
                return Kids().Trim().Length == 0 ? "" : "^" + Kids().Trim();
            default:
                return BlockTags.Contains(name) ? " " + Kids() + " " : Kids();
        }
    }

    /// <summary>Marks around the words (not their spaces): "*word* " rather than "*word *".</summary>
    private static string Wrap(string text, string mark)
    {
        var core = text.Trim();
        return text[..(text.Length - text.TrimStart().Length)] + mark + core + mark + text[text.TrimEnd().Length..];
    }

    // ----- text -----

    private static string? Text(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path) ?? zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, path, StringComparison.OrdinalIgnoreCase));
        if (entry == null) return null;
        using var r = new StreamReader(entry.Open(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return r.ReadToEnd();
    }

    /// <summary>No DOCTYPE, and named entities (&amp;nbsp;, &amp;mdash;…) as characters — XML knows only five.</summary>
    private static string Clean(string xml)
    {
        xml = Regex.Replace(xml, @"<!DOCTYPE[^>\[]*(\[[^\]]*\])?\s*>", "", RegexOptions.IgnoreCase);
        return NamedEntity().Replace(xml, m => m.Groups[1].Value is "amp" or "lt" or "gt" or "quot" or "apos"
            ? m.Value
            : WebUtility.HtmlDecode(m.Value) is { } decoded && decoded != m.Value ? $"&#{char.ConvertToUtf32(decoded, 0)};" : "");
    }

    [GeneratedRegex(@"&([A-Za-z][A-Za-z0-9]*);")]
    private static partial Regex NamedEntity();

    /// <summary>Spaces and line breaks as one space, as a browser shows them (Markdown's line breaks kept).</summary>
    private static string Squash(string text)
    {
        var parts = text.Split("  \n");
        return string.Join("  \n", parts.Select(p => Regex.Replace(p, @"\s+", " ").Trim())).Trim();
    }

    private static string Escape(string text)
    {
        var s = Regex.Replace(text, @"([\\`*_\[\]<])", @"\$1");
        return s;
    }

    private static string Dir(string path) => path.Contains('/') ? path[..(path.LastIndexOf('/') + 1)] : "";

    /// <summary>A path inside the book, from a link relative to a part ("../images/a.jpg#x" → "OEBPS/images/a.jpg").</summary>
    public static string Resolve(string dir, string href)
    {
        var clean = href.Split('#')[0].Split('?')[0];
        try { clean = Uri.UnescapeDataString(clean); } catch (UriFormatException) { }
        var parts = new List<string>();
        foreach (var part in (clean.StartsWith('/') ? clean[1..] : dir + clean).Split('/'))
        {
            if (part is "" or ".") continue;
            if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; }
            parts.Add(part);
        }
        return string.Join('/', parts);
    }
}

/// <summary>PDFs in the Library (1.5.8): recognised, pages counted roughly, the title if it's plain text.</summary>
public static partial class PdfFile
{
    /// <summary>The name the PDF is kept under, among the document's assets.</summary>
    public const string AssetName = "document.pdf";

    public static bool IsPdf(byte[] bytes)
    {
        int n = Math.Min(bytes.Length, 1024);
        for (int i = 0; i + 4 < n; i++)
            if (bytes[i] == '%' && bytes[i + 1] == 'P' && bytes[i + 2] == 'D' && bytes[i + 3] == 'F' && bytes[i + 4] == '-') return true;
        return false;
    }

    /// <summary>"/Type /Page" objects (not "/Pages"); when pages are packed away in object streams, the largest /Count.</summary>
    public static int PageCount(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        int pages = PageObject().Matches(text).Count;
        if (pages > 0) return pages;
        return CountEntry().Matches(text).Select(m => int.TryParse(m.Groups[1].Value, out var c) ? c : 0).DefaultIfEmpty(0).Max();
    }

    public static string? Title(byte[] bytes)
    {
        var m = TitleEntry().Match(Encoding.Latin1.GetString(bytes, 0, Math.Min(bytes.Length, 2_000_000)));
        if (!m.Success) return null;
        var t = m.Groups[1].Value.Trim();
        return t.Length is > 1 and < 200 && t.All(c => c >= ' ' && c < 0x7F) ? t : null;
    }

    [GeneratedRegex(@"/Type\s*/Page(?![A-Za-z])")]
    private static partial Regex PageObject();

    [GeneratedRegex(@"/Count\s+(\d+)")]
    private static partial Regex CountEntry();

    [GeneratedRegex(@"/Title\s*\(([^)\\]*)\)")]
    private static partial Regex TitleEntry();
}
