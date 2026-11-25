using System.Net;
using System.Text;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A CV template you can pick.</summary>
public sealed record CvTemplate(string Key, string Name, string Description);

/// <summary>
/// Turns a CV into an HTML page: the preview in Satchel and, printed by the browser engine, the PDF. The page is A4 or Letter;
/// on screen it sits on a grey desk with a faint line where each page ends.
/// </summary>
public static class CvRenderer
{
    public static IReadOnlyList<CvTemplate> Templates { get; } =
    [
        new("modern", "Modern", "A tinted sidebar with your photo, contact details, skills and languages."),
        new("classic", "Classic", "One column, centred name, ruled section titles."),
        new("compact", "Compact", "Smaller type and tighter spacing: fits more on one page."),
        new("minimal", "Minimal", "Lots of white space; section names in the margin."),
    ];

    /// <summary>Accent colours for CVs (from the app's palette — no purple).</summary>
    public static IReadOnlyList<ColorOption> Accents { get; } = Palettes.Accents.Where(a => a.Key is "teal" or "emerald" or "blue" or "sky" or "slate" or "terracotta" or "red" or "amber" or "frost" or "green").ToList();

    public static string AccentHex(string key) => (Palettes.Accents.FirstOrDefault(a => a.Key == key) ?? Palettes.Accents[0]).Light;

    /// <summary>The whole page: the CSS and the body.</summary>
    public static string Page(Resume cv, CvContent c, bool forPrint = false) =>
        $"<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>{E(Title(cv, c))}</title><style id=\"cvcss\">{Css(cv)}</style></head>" +
        $"<body class=\"{(forPrint ? "print" : "screen")}\"><div id=\"cvroot\">{Body(cv, c)}</div>{(forPrint ? "" : LiveScript)}</body></html>";

    /// <summary>Lets the preview swap in new content without reloading (and without losing its scroll position).</summary>
    private const string LiveScript = "<script>window.__cv=function(css,html){document.getElementById('cvcss').textContent=css;document.getElementById('cvroot').innerHTML=html;};</script>";

    public static string Title(Resume cv, CvContent c) => c.Person.FullName.Trim().Length > 0 ? $"{c.Person.FullName.Trim()} — CV" : cv.DisplayName;

    public static string Css(Resume cv)
    {
        var accent = AccentHex(cv.Accent);
        var font = cv.Font == "serif" ? "Georgia, 'Cambria', 'Times New Roman', serif" : "'Segoe UI', 'Segoe UI Variable Text', Calibri, Arial, sans-serif";
        var heading = cv.Font == "serif" ? font : "'Segoe UI Variable Display', 'Segoe UI', Calibri, Arial, sans-serif";
        bool letter = cv.Paper == "Letter";
        string w = letter ? "215.9mm" : "210mm", h = letter ? "279.4mm" : "297mm";
        var css = new StringBuilder();
        css.Append($$$"""
@page{size:{{{(letter ? "letter" : "A4")}}};margin:0}
*{box-sizing:border-box}
html,body{margin:0;padding:0}
body{font-family:{{{font}}};color:#1f2328;font-size:10pt;line-height:1.45;-webkit-print-color-adjust:exact;print-color-adjust:exact}
:root{--accent:{{{accent}}};--soft:{{{accent}}}14;--soft2:{{{accent}}}26;--muted:#5b6470;--rule:#dfe3e8}
body.screen{background:#dfe3e8;padding:22px 0}
.page{width:{{{w}}};min-height:{{{h}}};margin:0 auto;background:#fff;position:relative;padding:15mm 16mm;
 box-decoration-break:clone;-webkit-box-decoration-break:clone;overflow-wrap:anywhere}
body.screen .page{box-shadow:0 3px 18px rgba(20,30,40,.18);
 background-image:repeating-linear-gradient(to bottom,transparent 0,transparent calc({{{h}}} - 1px),#b9c0c8 calc({{{h}}} - 1px),#b9c0c8 {{{h}}})}
h1{font-family:{{{heading}}};font-size:25pt;line-height:1.1;margin:0;font-weight:600;letter-spacing:-.01em}
.headline{font-size:12pt;color:var(--accent);margin-top:3pt;font-weight:500}
.contact{margin-top:8pt;color:var(--muted);font-size:9pt;display:flex;flex-wrap:wrap;gap:2pt 14pt}
.contact span{white-space:nowrap}
a{color:inherit;text-decoration:none}
section{margin-top:13pt}
h2{font-family:{{{heading}}};font-size:10.5pt;text-transform:uppercase;letter-spacing:.08em;color:var(--accent);margin:0 0 6pt;padding-bottom:3pt;border-bottom:1px solid var(--rule);font-weight:700;break-after:avoid}
.summary{color:#2d333b}
.entry{margin-bottom:9pt;break-inside:avoid}
.top{display:flex;justify-content:space-between;gap:10pt;align-items:baseline}
.etitle{font-weight:600}
.org{color:#3d444d}
.dates{color:var(--muted);font-size:9pt;white-space:nowrap}
.desc{margin-top:2pt;color:#2d333b}
.desc p{margin:2pt 0}
.desc ul{margin:2pt 0 0 13pt;padding:0}
.desc li{margin:1pt 0}
.link{font-size:9pt;color:var(--accent)}
.skills{display:grid;grid-template-columns:1fr 1fr;gap:4pt 18pt}
.skill{display:flex;justify-content:space-between;align-items:center;gap:8pt;break-inside:avoid}
.dots{display:inline-flex;gap:3pt;flex:none}
.dot{width:6.5pt;height:6.5pt;border-radius:50%;background:var(--soft2)}
.dot.on{background:var(--accent)}
.lang{display:flex;justify-content:space-between;gap:8pt}
.lang .lvl{color:var(--muted);font-size:9pt}
.tags{display:flex;flex-wrap:wrap;gap:4pt}
.tag{padding:1pt 8pt;border-radius:9pt;background:var(--soft);color:#24303b;font-size:9pt}
.photo{width:30mm;height:30mm;border-radius:50%;object-fit:cover;display:block}
.extra{margin-top:4pt;color:var(--muted);font-size:9pt}
@media print{body.screen{background:none;padding:0}body.screen .page{box-shadow:none;background-image:none;margin:0}}
""");
        css.Append(cv.Template switch
        {
            "classic" => """
.page{padding:16mm 19mm}
header{text-align:center}
header .contact{justify-content:center}
header .photo{margin:0 auto 8pt;width:26mm;height:26mm}
h2{text-align:left;letter-spacing:.12em;font-size:10pt;color:#1f2328;border-bottom:1.4px solid var(--accent)}
.headline{color:var(--muted);font-style:italic}
""",
            "compact" => """
body{font-size:9pt;line-height:1.38}
.page{padding:11mm 13mm}
h1{font-size:20pt}
.headline{font-size:10.5pt}
header{display:flex;justify-content:space-between;gap:12pt;align-items:flex-start}
header .contact{display:block;text-align:right;margin-top:0;font-size:8.5pt}
header .contact span{display:block}
header .right{display:flex;align-items:flex-start;gap:10pt}
header .photo{width:20mm;height:20mm;border-radius:4pt}
section{margin-top:9pt}
h2{font-size:9.5pt;margin-bottom:4pt}
.entry{margin-bottom:6pt}
.skills{grid-template-columns:1fr 1fr 1fr}
""",
            "minimal" => """
.page{padding:20mm 20mm}
h1{font-weight:300;font-size:30pt;letter-spacing:-.02em}
.headline{color:var(--muted);font-weight:400}
header{display:flex;justify-content:space-between;gap:16pt;align-items:center}
header .photo{width:24mm;height:24mm}
section{display:grid;grid-template-columns:34mm 1fr;gap:0 8mm;margin-top:16pt}
h2{border:none;padding:0;color:var(--accent);font-size:9pt;letter-spacing:.1em;margin-top:1pt}
.skills{grid-template-columns:1fr 1fr}
""",
            _ => $$$"""
.page{padding:0}
.side-bg{position:absolute;top:0;bottom:0;left:0;width:68mm;background:var(--soft)}
@media print{.side-bg{position:fixed}}
.layout{display:grid;grid-template-columns:68mm 1fr;position:relative}
.side{padding:15mm 8mm 15mm 10mm;box-decoration-break:clone;-webkit-box-decoration-break:clone}
.main{padding:15mm 14mm 15mm 10mm;box-decoration-break:clone;-webkit-box-decoration-break:clone}
.side .photo{width:36mm;height:36mm;margin:0 auto 10pt;border:3pt solid #fff}
.side h2{border-bottom-color:{{{accent}}}40}
.side .contact{display:block;margin-top:0}
.side .contact span{display:block;margin-bottom:3pt;white-space:normal}
.side section:first-of-type{margin-top:0}
.side .skills{grid-template-columns:1fr}
.main h1{font-size:26pt}
"""
        });
        return css.ToString();
    }

    public static string Body(Resume cv, CvContent c)
    {
        var p = c.Person;
        string photo = cv.ShowPhoto && cv.Photo is { Length: > 0 } bytes ? $"<img class=\"photo\" src=\"data:image/jpeg;base64,{Convert.ToBase64String(bytes)}\" alt=\"\">" : "";
        var name = p.FullName.Trim().Length > 0 ? p.FullName.Trim() : "Your name";
        var head = $"<h1>{E(name)}</h1>" + (p.Headline.Trim().Length > 0 ? $"<div class=\"headline\">{E(p.Headline)}</div>" : "");
        var contact = Contact(p);
        var summary = c.Summary.Trim().Length > 0 ? $"<section><h2>{E(c.SummaryTitle.Trim().Length > 0 ? c.SummaryTitle : "Profile")}</h2><div class=\"summary\">{Text(c.Summary)}</div></section>" : "";
        var visible = c.Sections.Where(s => s.IsVisible && s.Entries.Any(e => e.IsVisible && !IsBlank(e))).ToList();
        var extra = p.Extra.Trim().Length > 0 ? $"<div class=\"extra\">{E(p.Extra)}</div>" : "";
        if (cv.Template is "classic" or "compact" or "minimal")
        {
            var header = cv.Template switch
            {
                "classic" => photo + head + contact + extra,
                "compact" => $"<div class=\"who\">{head}{extra}</div><div class=\"right\">{contact}{photo}</div>",
                _ => $"<div class=\"who\">{head}{contact}{extra}</div>{photo}"
            };
            var sb = new StringBuilder($"<div class=\"page\"><header>{header}</header>").Append(summary);
            foreach (var s in visible) sb.Append(Section(s));
            return sb.Append("</div>").ToString();
        }
        // Modern: the sidebar takes the short sections.
        var sideKinds = new[] { CvSectionKind.Skills, CvSectionKind.Languages, CvSectionKind.Interests };
        var side = new StringBuilder();
        side.Append(photo);
        side.Append("<section><h2>Contact</h2>").Append(Contact(p, block: true)).Append(extra).Append("</section>");
        foreach (var s in visible.Where(s => sideKinds.Contains(s.Kind))) side.Append(Section(s));
        var main = new StringBuilder("<header>").Append(head).Append("</header>").Append(summary);
        foreach (var s in visible.Where(s => !sideKinds.Contains(s.Kind))) main.Append(Section(s));
        return $"<div class=\"page\"><div class=\"side-bg\"></div><div class=\"layout\"><aside class=\"side\">{side}</aside><main class=\"main\">{main}</main></div></div>";
    }

    private static string Contact(CvPerson p, bool block = false)
    {
        var items = new List<string>();
        void Add(string value, string? href = null)
        {
            value = value.Trim();
            if (value.Length == 0) return;
            items.Add(href != null ? $"<span><a href=\"{E(href)}\">{E(value)}</a></span>" : $"<span>{E(value)}</span>");
        }
        Add(p.Email, p.Email.Contains('@') ? "mailto:" + p.Email.Trim() : null);
        Add(p.Phone, "tel:" + new string(p.Phone.Where(ch => char.IsDigit(ch) || ch == '+').ToArray()));
        Add(p.Location);
        Add(Short(p.Website), Url(p.Website));
        Add(Short(p.LinkedIn), Url(p.LinkedIn));
        Add(Short(p.GitHub), Url(p.GitHub));
        return items.Count == 0 ? "" : $"<div class=\"contact\">{string.Concat(items)}</div>";
    }

    private static string Section(CvSection s)
    {
        var entries = s.Entries.Where(e => e.IsVisible && !IsBlank(e)).ToList();
        var sb = new StringBuilder($"<section><h2>{E(s.Title.Trim().Length > 0 ? s.Title : CvSections.Name(s.Kind))}</h2>");
        var body = new StringBuilder();
        switch (s.Kind)
        {
            case CvSectionKind.Skills:
                body.Append("<div class=\"skills\">");
                foreach (var e in entries)
                {
                    var dots = e.Level > 0 ? "<span class=\"dots\">" + string.Concat(Enumerable.Range(1, 5).Select(i => i <= e.Level ? "<span class=\"dot on\"></span>" : "<span class=\"dot\"></span>")) + "</span>"
                        : e.LevelText.Trim().Length > 0 ? $"<span class=\"lvl\">{E(e.LevelText)}</span>" : "";
                    body.Append($"<div class=\"skill\"><span>{E(e.Title)}</span>{dots}</div>");
                }
                body.Append("</div>");
                break;
            case CvSectionKind.Languages:
                foreach (var e in entries)
                    body.Append($"<div class=\"lang\"><span>{E(e.Title)}</span><span class=\"lvl\">{E(e.LevelText)}</span></div>");
                break;
            case CvSectionKind.Interests:
                body.Append("<div class=\"tags\">");
                foreach (var e in entries) body.Append($"<span class=\"tag\">{E(e.Title)}</span>");
                body.Append("</div>");
                break;
            default:
                foreach (var e in entries) body.Append(Entry(e));
                break;
        }
        // One wrapper, so templates that lay sections out in a grid (Minimal) keep the entries together.
        sb.Append($"<div class=\"sbody\">{body}</div>");
        return sb.Append("</section>").ToString();
    }

    private static string Entry(CvEntry e)
    {
        var sb = new StringBuilder("<div class=\"entry\"><div class=\"top\"><div>");
        if (e.Title.Trim().Length > 0) sb.Append($"<span class=\"etitle\">{E(e.Title)}</span>");
        var org = string.Join(", ", new[] { e.Org.Trim(), e.Location.Trim() }.Where(x => x.Length > 0));
        if (org.Length > 0) sb.Append(e.Title.Trim().Length > 0 ? $" <span class=\"org\">· {E(org)}</span>" : $"<span class=\"etitle\">{E(org)}</span>");
        sb.Append("</div>");
        var dates = e.DatesText;
        if (dates.Length > 0) sb.Append($"<div class=\"dates\">{E(dates)}</div>");
        sb.Append("</div>");
        if (e.Description.Trim().Length > 0) sb.Append($"<div class=\"desc\">{Text(e.Description)}</div>");
        if (e.Link.Trim().Length > 0) sb.Append($"<div class=\"link\"><a href=\"{E(Url(e.Link))}\">{E(Short(e.Link))}</a></div>");
        return sb.Append("</div>").ToString();
    }

    private static bool IsBlank(CvEntry e) => e.Title.Trim().Length == 0 && e.Org.Trim().Length == 0 && e.Description.Trim().Length == 0;

    /// <summary>Paragraphs, and bullet points for lines starting with "-", "•" or "*".</summary>
    private static string Text(string text)
    {
        var sb = new StringBuilder();
        bool inList = false;
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) { if (inList) { sb.Append("</ul>"); inList = false; } continue; }
            if (line[0] is '-' or '•' or '*' or '–')
            {
                if (!inList) { sb.Append("<ul>"); inList = true; }
                sb.Append($"<li>{E(line[1..].Trim())}</li>");
            }
            else
            {
                if (inList) { sb.Append("</ul>"); inList = false; }
                sb.Append($"<p>{E(line)}</p>");
            }
        }
        if (inList) sb.Append("</ul>");
        return sb.ToString();
    }

    private static string Url(string s)
    {
        s = s.Trim();
        return s.Length == 0 || s.Contains("://") || s.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? s : "https://" + s;
    }

    private static string Short(string s) => s.Trim().Replace("https://", "").Replace("http://", "").Replace("www.", "").TrimEnd('/');

    private static string E(string s) => WebUtility.HtmlEncode(s.Trim());

    /// <summary>The CV as Markdown (to paste into a job site or keep as text).</summary>
    public static string Markdown(CvContent c)
    {
        var p = c.Person;
        var sb = new StringBuilder();
        sb.AppendLine("# " + (p.FullName.Trim().Length > 0 ? p.FullName.Trim() : "Your name"));
        if (p.Headline.Trim().Length > 0) sb.AppendLine(p.Headline.Trim());
        var contact = new[] { p.Email, p.Phone, p.Location, p.Website, p.LinkedIn, p.GitHub }.Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        if (contact.Count > 0) sb.AppendLine().AppendLine(string.Join(" · ", contact));
        if (p.Extra.Trim().Length > 0) sb.AppendLine(p.Extra.Trim());
        if (c.Summary.Trim().Length > 0) sb.AppendLine().AppendLine("## " + (c.SummaryTitle.Trim().Length > 0 ? c.SummaryTitle.Trim() : "Profile")).AppendLine().AppendLine(c.Summary.Trim());
        foreach (var s in c.Sections.Where(s => s.IsVisible))
        {
            var entries = s.Entries.Where(e => e.IsVisible && !IsBlank(e)).ToList();
            if (entries.Count == 0) continue;
            sb.AppendLine().AppendLine("## " + (s.Title.Trim().Length > 0 ? s.Title.Trim() : CvSections.Name(s.Kind))).AppendLine();
            foreach (var e in entries)
            {
                if (s.Kind is CvSectionKind.Skills or CvSectionKind.Languages or CvSectionKind.Interests)
                {
                    var level = e.LevelText.Trim().Length > 0 ? e.LevelText.Trim() : e.Level > 0 ? new string('●', e.Level) + new string('○', 5 - e.Level) : "";
                    sb.AppendLine($"- {e.Title.Trim()}{(level.Length > 0 ? " — " + level : "")}");
                    continue;
                }
                var org = string.Join(", ", new[] { e.Org.Trim(), e.Location.Trim() }.Where(x => x.Length > 0));
                sb.AppendLine($"### {string.Join(" — ", new[] { e.Title.Trim(), org }.Where(x => x.Length > 0))}");
                if (e.DatesText.Length > 0) sb.AppendLine($"*{e.DatesText}*");
                if (e.Description.Trim().Length > 0) sb.AppendLine().AppendLine(e.Description.Trim());
                if (e.Link.Trim().Length > 0) sb.AppendLine().AppendLine(e.Link.Trim());
                sb.AppendLine();
            }
        }
        return sb.ToString().TrimEnd() + "\n";
    }
}
