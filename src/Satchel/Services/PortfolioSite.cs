using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using Markdig;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A piece of work with its pictures loaded, ready to export.</summary>
public sealed record PortfolioPiece(PortfolioItem Item, IReadOnlyList<PortfolioImage> Images);

/// <summary>
/// The portfolio as a small static website (a home page with your work, and a page per piece) or as one PDF. The site needs
/// no server: open index.html, or put the folder on GitHub Pages or any web host.
/// </summary>
public static class PortfolioSite
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().DisableHtml().Build();

    /// <summary>Every file of the site by its path ("index.html", "work/my-app.html", "images/…").</summary>
    public static Dictionary<string, byte[]> Build(PortfolioProfile profile, IReadOnlyList<PortfolioPiece> pieces)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var slugs = Slugs(pieces);
        files["style.css"] = Encoding.UTF8.GetBytes(Css(profile));
        var photo = profile.PhotoBytes;
        if (photo != null) files["images/me.jpg"] = photo;
        foreach (var piece in pieces)
        {
            var slug = slugs[piece.Item];
            for (int i = 0; i < piece.Images.Count; i++)
            {
                if (piece.Images[i].Data is { Length: > 0 } data) files[$"images/{slug}-{i + 1}.jpg"] = data;
                if (piece.Images[i].Thumb is { Length: > 0 } thumb) files[$"images/{slug}-{i + 1}-small.jpg"] = thumb;
            }
            files[$"work/{slug}.html"] = Encoding.UTF8.GetBytes(WorkPage(profile, piece, slug, pieces, slugs));
        }
        files["index.html"] = Encoding.UTF8.GetBytes(Home(profile, pieces, slugs));
        return files;
    }

    /// <summary>Writes the site into a folder (files of an earlier export with the same names are replaced).</summary>
    public static async Task<int> SaveAsync(PortfolioProfile profile, IReadOnlyList<PortfolioPiece> pieces, string folder)
    {
        var files = Build(profile, pieces);
        foreach (var (path, bytes) in files)
        {
            var full = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await File.WriteAllBytesAsync(full, bytes);
        }
        return files.Count;
    }

    private static Dictionary<PortfolioItem, string> Slugs(IReadOnlyList<PortfolioPiece> pieces)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var map = new Dictionary<PortfolioItem, string>();
        foreach (var p in pieces)
        {
            var baseSlug = Slug(p.Item.DisplayTitle);
            var slug = baseSlug;
            for (int n = 2; !used.Add(slug); n++) slug = $"{baseSlug}-{n}";
            map[p.Item] = slug;
        }
        return map;
    }

    public static string Slug(string text)
    {
        var sb = new StringBuilder();
        foreach (var ch in text.Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsAsciiLetterOrDigit(ch)) sb.Append(ch);
            else if (char.IsLetter(ch)) sb.Append(ch); // Cyrillic and other scripts stay readable
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        var slug = sb.ToString().Trim('-');
        return slug.Length == 0 ? "work" : slug.Length > 60 ? slug[..60].Trim('-') : slug;
    }

    private static string E(string? s) => WebUtility.HtmlEncode((s ?? "").Trim());

    private static string Url(string s)
    {
        s = s.Trim();
        return s.Contains("://") || s.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? s : s.Contains('@') && !s.Contains('/') ? "mailto:" + s : "https://" + s;
    }

    private static string Short(string s) => s.Trim().Replace("https://", "").Replace("http://", "").Replace("www.", "").TrimEnd('/');

    public static string Css(PortfolioProfile profile, bool print = false)
    {
        var accent = CvRenderer.AccentHex(profile.Accent);
        bool dark = profile.SiteTheme == "dark" && !print;
        string bg = dark ? "#121417" : "#f6f7f9", surface = dark ? "#1b1f24" : "#ffffff", text = dark ? "#e6e9ed" : "#1f2328", muted = dark ? "#9aa3ad" : "#5b6470",
            line = dark ? "#2b3138" : "#e3e7ec";
        return $$$"""
:root{--accent:{{{accent}}};--bg:{{{bg}}};--surface:{{{surface}}};--text:{{{text}}};--muted:{{{muted}}};--line:{{{line}}}}
*{box-sizing:border-box}
html{-webkit-text-size-adjust:100%}
body{margin:0;background:var(--bg);color:var(--text);font:16px/1.6 "Segoe UI",system-ui,-apple-system,Roboto,Arial,sans-serif;-webkit-print-color-adjust:exact;print-color-adjust:exact}
a{color:var(--accent);text-decoration:none}
a:hover{text-decoration:underline}
.wrap{max-width:1120px;margin:0 auto;padding:0 24px}
.hero{padding:56px 0 28px;display:flex;gap:28px;align-items:center}
.hero img{width:120px;height:120px;border-radius:50%;object-fit:cover;flex:none;border:4px solid var(--surface);box-shadow:0 4px 18px rgba(0,0,0,.12)}
.hero h1{margin:0;font-size:40px;line-height:1.1;letter-spacing:-.02em}
.hero .headline{color:var(--accent);font-size:19px;margin-top:6px;font-weight:500}
.hero .bio{color:var(--muted);margin:12px 0 0;max-width:720px}
.links{display:flex;flex-wrap:wrap;gap:8px 18px;margin-top:14px;font-size:15px}
.filters{display:flex;flex-wrap:wrap;gap:8px;margin:18px 0 22px}
.filters button{border:1px solid var(--line);background:var(--surface);color:var(--text);border-radius:999px;padding:6px 14px;font:inherit;font-size:14px;cursor:pointer}
.filters button.on{background:var(--accent);border-color:var(--accent);color:#fff}
.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(300px,1fr));gap:22px;padding-bottom:56px}
.card{display:block;background:var(--surface);border:1px solid var(--line);border-radius:14px;overflow:hidden;color:inherit;transition:transform .18s ease,box-shadow .18s ease}
.card:hover{transform:translateY(-3px);box-shadow:0 10px 28px rgba(0,0,0,.12);text-decoration:none}
.cover{aspect-ratio:16/10;background:linear-gradient(135deg,{{{accent}}}33,{{{accent}}}0d);display:flex;align-items:center;justify-content:center;color:var(--accent);font-size:42px;font-weight:600}
.cover img{width:100%;height:100%;object-fit:cover;display:block}
.card .body{padding:16px 18px 18px}
.card h3{margin:0;font-size:19px;line-height:1.3}
.meta{color:var(--muted);font-size:14px;margin-top:2px}
.sub{margin-top:8px;color:var(--text);font-size:15px}
.tags{display:flex;flex-wrap:wrap;gap:6px;margin-top:12px}
.tag{font-size:12.5px;padding:2px 10px;border-radius:999px;background:{{{accent}}}1f;color:var(--text)}
.star{color:#e0a100;margin-left:6px;font-size:15px}
.work{padding:32px 0 64px}
.back{display:inline-block;margin-bottom:20px;font-size:15px}
.work .heroimg{width:100%;max-height:520px;object-fit:cover;border-radius:16px;display:block;border:1px solid var(--line)}
.work h1{font-size:38px;line-height:1.15;margin:26px 0 4px;letter-spacing:-.02em}
.work .subtitle{font-size:19px;color:var(--muted)}
.facts{display:flex;flex-wrap:wrap;gap:6px 26px;margin:18px 0;color:var(--muted);font-size:15px}
.facts b{color:var(--text);font-weight:600}
.buttons{display:flex;flex-wrap:wrap;gap:10px;margin:8px 0 26px}
.buttons a{background:var(--accent);color:#fff;padding:9px 18px;border-radius:10px;font-weight:600;font-size:15px}
.buttons a.ghost{background:transparent;color:var(--accent);border:1px solid var(--accent)}
.story{max-width:760px;font-size:17px}
.story img{max-width:100%;border-radius:10px}
.story h2,.story h3{margin-top:1.6em}
.story blockquote{margin:1em 0;padding:.2em 1em;border-left:3px solid var(--accent);color:var(--muted)}
.story code{background:{{{accent}}}14;padding:.1em .35em;border-radius:5px}
.gallery{display:grid;grid-template-columns:repeat(auto-fill,minmax(260px,1fr));gap:16px;margin-top:34px}
.gallery figure{margin:0}
.gallery img{width:100%;border-radius:12px;display:block;border:1px solid var(--line)}
.gallery figcaption{color:var(--muted);font-size:14px;margin-top:6px}
.next{margin-top:48px;padding-top:22px;border-top:1px solid var(--line);display:flex;justify-content:space-between;gap:16px;font-size:15px}
footer{color:var(--muted);font-size:13px;padding:26px 0 40px;border-top:1px solid var(--line)}
@media (max-width:640px){.hero{flex-direction:column;align-items:flex-start;padding-top:32px}.hero h1{font-size:32px}.work h1{font-size:30px}}
@media print{.filters,.next,.back{display:none}.card:hover{transform:none;box-shadow:none}}
""";
    }

    private static string Head(string title, string cssPath, string description) =>
        $"<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
        $"<title>{E(title)}</title><meta name=\"description\" content=\"{E(description)}\"><link rel=\"stylesheet\" href=\"{cssPath}\"></head><body>";

    private static string ProfileLinks(PortfolioProfile p)
    {
        var links = new List<string>();
        if (p.Email.Trim().Length > 0) links.Add($"<a href=\"{E(Url(p.Email))}\">{E(p.Email)}</a>");
        foreach (var u in new[] { p.Website, p.LinkedIn, p.GitHub }.Where(u => u.Trim().Length > 0)) links.Add($"<a href=\"{E(Url(u))}\">{E(Short(u))}</a>");
        if (p.Location.Trim().Length > 0) links.Add($"<span>{E(p.Location)}</span>");
        return links.Count == 0 ? "" : $"<div class=\"links\">{string.Concat(links)}</div>";
    }

    private static string Home(PortfolioProfile p, IReadOnlyList<PortfolioPiece> pieces, Dictionary<PortfolioItem, string> slugs)
    {
        var name = p.Name.Trim().Length > 0 ? p.Name.Trim() : "Portfolio";
        var sb = new StringBuilder(Head(name, "style.css", p.Headline));
        sb.Append("<div class=\"wrap\"><header class=\"hero\">");
        if (p.PhotoBytes != null) sb.Append($"<img src=\"images/me.jpg\" alt=\"{E(name)}\">");
        sb.Append($"<div><h1>{E(name)}</h1>");
        if (p.Headline.Trim().Length > 0) sb.Append($"<div class=\"headline\">{E(p.Headline)}</div>");
        if (p.Bio.Trim().Length > 0) sb.Append($"<p class=\"bio\">{E(p.Bio).Replace("\n", "<br>")}</p>");
        sb.Append(ProfileLinks(p)).Append("</div></header>");
        var categories = pieces.Select(x => x.Item.Category.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (categories.Count > 1)
        {
            sb.Append("<nav class=\"filters\"><button class=\"on\" data-cat=\"\">All</button>");
            foreach (var c in categories) sb.Append($"<button data-cat=\"{E(c)}\">{E(c)}</button>");
            sb.Append("</nav>");
        }
        sb.Append("<main class=\"grid\">");
        foreach (var piece in pieces) sb.Append(Card(piece, $"work/{slugs[piece.Item]}.html", $"images/{slugs[piece.Item]}"));
        sb.Append("</main>");
        sb.Append($"<footer>© {DateTime.Today.Year} {E(name)}</footer></div>");
        if (categories.Count > 1)
            sb.Append("<script>document.querySelectorAll('.filters button').forEach(b=>b.onclick=()=>{document.querySelectorAll('.filters button').forEach(x=>x.classList.toggle('on',x===b));" +
                      "document.querySelectorAll('.card').forEach(c=>c.style.display=!b.dataset.cat||c.dataset.cat===b.dataset.cat?'':'none');});</script>");
        return sb.Append("</body></html>").ToString();
    }

    private static string Card(PortfolioPiece piece, string href, string imageBase)
    {
        var i = piece.Item;
        int cover = CoverIndex(piece);
        var img = cover >= 0 ? $"<img src=\"{imageBase}-{cover + 1}-small.jpg\" alt=\"\" loading=\"lazy\">" : E(i.DisplayTitle.Length > 0 ? i.DisplayTitle[..1].ToUpperInvariant() : "•");
        var sb = new StringBuilder($"<a class=\"card\" href=\"{href}\" data-cat=\"{E(i.Category)}\"><div class=\"cover\">{img}</div><div class=\"body\">");
        sb.Append($"<h3>{E(i.DisplayTitle)}{(i.IsFeatured ? "<span class=\"star\">★</span>" : "")}</h3>");
        if (i.MetaText.Length > 0) sb.Append($"<div class=\"meta\">{E(i.MetaText)}</div>");
        if (i.Subtitle.Trim().Length > 0) sb.Append($"<div class=\"sub\">{E(i.Subtitle)}</div>");
        if (i.SkillList.Count > 0) sb.Append("<div class=\"tags\">" + string.Concat(i.SkillList.Take(5).Select(s => $"<span class=\"tag\">{E(s)}</span>")) + "</div>");
        return sb.Append("</div></a>").ToString();
    }

    private static int CoverIndex(PortfolioPiece piece)
    {
        if (piece.Images.Count == 0) return -1;
        var i = piece.Images.ToList().FindIndex(x => x.Id == piece.Item.CoverId);
        return i >= 0 ? i : 0;
    }

    private static string Story(PortfolioItem i) => i.Description.Trim().Length > 0 ? Markdown.ToHtml(i.Description, Pipeline) : "";

    private static string Facts(PortfolioItem i)
    {
        var facts = new List<string>();
        if (i.Client.Trim().Length > 0) facts.Add($"<span><b>For</b> {E(i.Client)}</span>");
        if (i.DatesText.Length > 0) facts.Add($"<span><b>When</b> {E(i.DatesText)}</span>");
        if (i.Category.Trim().Length > 0) facts.Add($"<span><b>What</b> {E(i.Category)}</span>");
        return facts.Count == 0 ? "" : $"<div class=\"facts\">{string.Concat(facts)}</div>";
    }

    private static string WorkPage(PortfolioProfile p, PortfolioPiece piece, string slug, IReadOnlyList<PortfolioPiece> all, Dictionary<PortfolioItem, string> slugs)
    {
        var i = piece.Item;
        var name = p.Name.Trim().Length > 0 ? p.Name.Trim() : "Portfolio";
        var sb = new StringBuilder(Head($"{i.DisplayTitle} — {name}", "../style.css", i.Subtitle));
        sb.Append($"<div class=\"wrap\"><article class=\"work\"><a class=\"back\" href=\"../index.html\">← {E(name)}</a>");
        int cover = CoverIndex(piece);
        if (cover >= 0) sb.Append($"<img class=\"heroimg\" src=\"../images/{slug}-{cover + 1}.jpg\" alt=\"\">");
        sb.Append($"<h1>{E(i.DisplayTitle)}</h1>");
        if (i.Subtitle.Trim().Length > 0) sb.Append($"<div class=\"subtitle\">{E(i.Subtitle)}</div>");
        sb.Append(Facts(i));
        var links = i.Links;
        if (links.Count > 0)
            sb.Append("<div class=\"buttons\">" + string.Concat(links.Select((l, n) => $"<a class=\"{(n == 0 ? "" : "ghost")}\" href=\"{E(Url(l.Url))}\">{E(l.Label.Trim().Length > 0 ? l.Label : Short(l.Url))}</a>")) + "</div>");
        sb.Append($"<div class=\"story\">{Story(i)}</div>");
        if (i.SkillList.Count > 0) sb.Append("<div class=\"tags\">" + string.Concat(i.SkillList.Select(s => $"<span class=\"tag\">{E(s)}</span>")) + "</div>");
        var others = piece.Images.Select((img, n) => (img, n)).Where(x => x.n != cover && x.img.Data is { Length: > 0 }).ToList();
        if (others.Count > 0)
        {
            sb.Append("<div class=\"gallery\">");
            foreach (var (img, n) in others)
                sb.Append($"<figure><a href=\"../images/{slug}-{n + 1}.jpg\"><img src=\"../images/{slug}-{n + 1}.jpg\" alt=\"{E(img.Caption)}\" loading=\"lazy\"></a>" +
                          (img.Caption.Trim().Length > 0 ? $"<figcaption>{E(img.Caption)}</figcaption>" : "") + "</figure>");
            sb.Append("</div>");
        }
        int at = all.ToList().FindIndex(x => ReferenceEquals(x.Item, i));
        var prev = at > 0 ? all[at - 1] : null;
        var next = at >= 0 && at < all.Count - 1 ? all[at + 1] : null;
        sb.Append("<nav class=\"next\">");
        sb.Append(prev != null ? $"<a href=\"{slugs[prev.Item]}.html\">← {E(prev.Item.DisplayTitle)}</a>" : "<span></span>");
        sb.Append(next != null ? $"<a href=\"{slugs[next.Item]}.html\">{E(next.Item.DisplayTitle)} →</a>" : "<span></span>");
        sb.Append("</nav></article>");
        sb.Append($"<footer>© {DateTime.Today.Year} {E(name)}</footer></div></body></html>");
        return sb.ToString();
    }

    /// <summary>The whole portfolio as one printable page: you first, then a page per piece.</summary>
    public static (string Html, Dictionary<string, (byte[] Data, string Mime)> Assets) Printable(PortfolioProfile p, IReadOnlyList<PortfolioPiece> pieces)
    {
        var assets = new Dictionary<string, (byte[], string)>(StringComparer.OrdinalIgnoreCase);
        var slugs = Slugs(pieces);
        var name = p.Name.Trim().Length > 0 ? p.Name.Trim() : "Portfolio";
        var sb = new StringBuilder($"<!doctype html><html><head><meta charset=\"utf-8\"><title>{E(name)}</title><style>{Css(p, print: true)}" +
                                   "@page{size:A4;margin:14mm 0}body{background:#fff;font-size:13px}.wrap{max-width:none;padding:0 16mm}.piece{break-before:page}" +
                                   ".work .heroimg{max-height:120mm}.gallery{grid-template-columns:repeat(3,1fr)}.gallery figure{break-inside:avoid}.story{font-size:14px}</style></head><body><div class=\"wrap\">");
        sb.Append("<header class=\"hero\">");
        if (p.PhotoBytes is { } photo) { assets["me.jpg"] = (photo, "image/jpeg"); sb.Append("<img src=\"me.jpg\" alt=\"\">"); }
        sb.Append($"<div><h1>{E(name)}</h1>");
        if (p.Headline.Trim().Length > 0) sb.Append($"<div class=\"headline\">{E(p.Headline)}</div>");
        if (p.Bio.Trim().Length > 0) sb.Append($"<p class=\"bio\">{E(p.Bio).Replace("\n", "<br>")}</p>");
        sb.Append(ProfileLinks(p)).Append("</div></header><div class=\"grid\">");
        foreach (var piece in pieces)
        {
            var slug = slugs[piece.Item];
            for (int n = 0; n < piece.Images.Count; n++)
            {
                if (piece.Images[n].Data is { Length: > 0 } d) assets[$"{slug}-{n + 1}.jpg"] = (d, "image/jpeg");
                if (piece.Images[n].Thumb is { Length: > 0 } t) assets[$"{slug}-{n + 1}-small.jpg"] = (t, "image/jpeg");
            }
            sb.Append(Card(piece, "#" + slug, slug));
        }
        sb.Append("</div>");
        foreach (var piece in pieces)
        {
            var i = piece.Item;
            var slug = slugs[i];
            int cover = CoverIndex(piece);
            sb.Append($"<article class=\"work piece\" id=\"{slug}\">");
            if (cover >= 0) sb.Append($"<img class=\"heroimg\" src=\"{slug}-{cover + 1}.jpg\" alt=\"\">");
            sb.Append($"<h1>{E(i.DisplayTitle)}</h1>");
            if (i.Subtitle.Trim().Length > 0) sb.Append($"<div class=\"subtitle\">{E(i.Subtitle)}</div>");
            sb.Append(Facts(i));
            if (i.Links.Count > 0) sb.Append("<div class=\"links\">" + string.Concat(i.Links.Select(l => $"<a href=\"{E(Url(l.Url))}\">{E(l.Label.Trim().Length > 0 ? l.Label + ": " : "")}{E(Short(l.Url))}</a>")) + "</div>");
            sb.Append($"<div class=\"story\">{Story(i)}</div>");
            if (i.SkillList.Count > 0) sb.Append("<div class=\"tags\">" + string.Concat(i.SkillList.Select(s => $"<span class=\"tag\">{E(s)}</span>")) + "</div>");
            var others = piece.Images.Select((img, n) => (img, n)).Where(x => x.n != cover && x.img.Thumb is { Length: > 0 }).Take(6).ToList();
            if (others.Count > 0)
                sb.Append("<div class=\"gallery\">" + string.Concat(others.Select(x => $"<figure><img src=\"{slug}-{x.n + 1}-small.jpg\" alt=\"\">" +
                    (x.img.Caption.Trim().Length > 0 ? $"<figcaption>{E(x.img.Caption)}</figcaption>" : "") + "</figure>")) + "</div>");
            sb.Append("</article>");
        }
        sb.Append("</div></body></html>");
        return (sb.ToString(), assets);
    }
}
