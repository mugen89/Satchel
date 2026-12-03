using System.Globalization;
using System.Net;
using System.Text;
using Satchel.Core;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>An invoice look you can pick.</summary>
public sealed record InvoiceTemplate(string Key, string Name, string Description);

/// <summary>
/// Turns an invoice into an HTML page (2.0.0): the preview in Satchel, and — printed by the browser engine — the PDF and
/// the paper copy. In English, in Bulgarian, or in both (Bulgarian with the English beside it). On screen the page sits on
/// a grey desk with a faint line where each page ends; printed, it's just the page.
/// </summary>
public static class InvoiceRenderer
{
    public static IReadOnlyList<InvoiceTemplate> Templates { get; } =
    [
        new("classic", "Classic", "The usual Bulgarian layout: the title in the middle, the customer and the supplier side by side in boxes."),
        new("modern", "Modern", "Your logo and name at the top under a band of colour; the total in a block of colour."),
        new("minimal", "Minimal", "Plain type and thin lines; only the total in colour."),
    ];

    /// <summary>The same colours as CVs (no purple).</summary>
    public static IReadOnlyList<ColorOption> Accents => CvRenderer.Accents;

    public static string Page(Invoice invoice, InvoiceContent content, InvoiceLook look, byte[]? logo, bool forPrint = false) =>
        $"<!doctype html><html lang=\"{(look.Language == "en" ? "en" : "bg")}\"><head><meta charset=\"utf-8\"><title>{E(Title(invoice, content))}</title>" +
        $"<style id=\"invcss\">{Css(look)}</style></head><body class=\"{(forPrint ? "print" : "screen")}\"><div id=\"invroot\">{Body(invoice, content, look, logo)}</div>" +
        (forPrint ? "" : LiveScript) + "</body></html>";

    /// <summary>Lets the preview swap in new content without reloading (and without losing its scroll position).</summary>
    private const string LiveScript =
        "<script>window.__inv=function(css,html){document.getElementById('invcss').textContent=css;document.getElementById('invroot').innerHTML=html;};</script>";

    public static string Title(Invoice invoice, InvoiceContent content) =>
        $"{InvoiceKinds.Title(invoice.Kind)} {invoice.NumberText}{(content.To.Name.Trim().Length > 0 ? " — " + content.To.Name.Trim() : "")}";

    /// <summary>The amount in words as printed: the one written by hand, else Satchel's.</summary>
    public static string WordsFor(string language, Invoice invoice, InvoiceContent content, InvoiceLook look, decimal total)
    {
        var own = language == "bg" ? content.WordsBg.Trim() : content.WordsEn.Trim();
        return own.Length > 0 ? own : AmountWords.For(language, total, invoice.Currency, look.CentsInWords);
    }

    // ----- the words on the page -----

    private sealed class Lang(string code)
    {
        private static readonly CultureInfo Bg = CultureInfo.GetCultureInfo("bg-BG");
        private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-GB");

        public string Code { get; } = code is "en" or "both" ? code : "bg";
        public bool IsEnglish => Code == "en";
        private CultureInfo Culture => IsEnglish ? En : Bg;

        /// <summary>A label: one language, or Bulgarian with the English after it.</summary>
        public string T(string en, string bg) => Code switch
        {
            "en" => E(en),
            "bg" => E(bg),
            _ => $"{E(bg)}<span class=\"en\">{E(en)}</span>"
        };

        public string Date(DateTime d) => IsEnglish ? d.ToString("d MMM yyyy", En) : d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        public string Money(decimal v) => v.ToString("#,0.00", Culture);
        public string Quantity(decimal v) => v.ToString("#,0.###", Culture);
        public string Price(decimal v) => v.ToString(Math.Round(v, 2) == v ? "#,0.00" : "#,0.00##", Culture);
        public string Rate(decimal v) => v.ToString("0.##", Culture) + " %";
    }

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    /// <summary>Text with its line breaks kept.</summary>
    private static string Lines(string? s) => string.Join("<br>", (s ?? "").Trim().Replace("\r", "").Split('\n').Select(E));

    private static string KindTitle(InvoiceKind kind, Lang l) => kind switch
    {
        InvoiceKind.Proforma => l.T("Proforma invoice", "Проформа фактура"),
        InvoiceKind.CreditNote => l.T("Credit note", "Кредитно известие"),
        InvoiceKind.DebitNote => l.T("Debit note", "Дебитно известие"),
        _ => l.T("Invoice", "Фактура")
    };

    // ----- the page -----

    public static string Css(InvoiceLook look)
    {
        var accent = CvRenderer.AccentHex(look.Accent);
        var font = look.Font == "serif" ? "Georgia, Cambria, 'Times New Roman', serif" : "'Segoe UI', 'Segoe UI Variable Text', Calibri, Arial, sans-serif";
        bool letter = look.Paper == "Letter";
        string w = letter ? "215.9mm" : "210mm", h = letter ? "279.4mm" : "297mm";
        return $$$"""
@page{size:{{{(letter ? "letter" : "A4")}}};margin:0}
*{box-sizing:border-box}
html,body{margin:0;padding:0}
body{font-family:{{{font}}};color:#1f2328;font-size:9.5pt;line-height:1.42;-webkit-print-color-adjust:exact;print-color-adjust:exact}
:root{--accent:{{{accent}}};--soft:{{{accent}}}14;--soft2:{{{accent}}}2b;--muted:#5b6470;--rule:#d5dae0;--ink:#1f2328}
body.screen{background:#dfe3e8;padding:22px 0}
.page{width:{{{w}}};min-height:{{{h}}};margin:0 auto;background:#fff;position:relative;padding:14mm 15mm 16mm;overflow-wrap:anywhere}
body.screen .page{box-shadow:0 3px 18px rgba(20,30,40,.18);
 background-image:repeating-linear-gradient(to bottom,transparent 0,transparent calc({{{h}}} - 1px),#b9c0c8 calc({{{h}}} - 1px),#b9c0c8 {{{h}}})}
@media print{body.screen{background:none;padding:0}body.screen .page{box-shadow:none;background-image:none;margin:0}}
.en{color:var(--muted);font-weight:400}
.en::before{content:" / "}
th .en,.box-title .en,.dates .k .en,.title .en,.sign .en{display:block;font-size:.82em}
th .en::before,.box-title .en::before,.dates .k .en::before,.title .en::before,.sign .en::before{content:none}
.title .en{font-size:.42em;letter-spacing:.12em;margin-top:2pt}
.logo img{max-height:18mm;max-width:62mm;object-fit:contain;display:block}
.no{font-size:12pt;font-weight:600;margin-top:2pt}
.mark{display:inline-block;border:1.5px solid var(--accent);color:var(--accent);padding:2pt 8pt;border-radius:3pt;text-transform:uppercase;letter-spacing:.08em;
 font-size:8pt;font-weight:700;white-space:nowrap}
.mark .en{color:var(--accent);opacity:.8}
.ref{margin-top:6pt;color:#2d333b}
.dates{margin-top:8pt}
.dates .k{color:var(--muted)}
.parties{display:grid;grid-template-columns:1fr 1fr;gap:8mm;margin-top:11pt}
.box-title{font-weight:700;color:var(--accent);text-transform:uppercase;letter-spacing:.06em;font-size:8pt;margin-bottom:4pt}
.party .name{font-weight:700;font-size:10.5pt;margin-bottom:2pt}
.kv{display:grid;grid-template-columns:auto 1fr;gap:1pt 8pt}
.kv .k{color:var(--muted);white-space:nowrap}
table.lines{width:100%;border-collapse:collapse;margin-top:13pt}
thead{display:table-header-group}
tr{break-inside:avoid}
table.lines th{text-align:left;font-weight:600;font-size:8.5pt;padding:5pt 6pt;vertical-align:bottom}
table.lines td{padding:5pt 6pt;vertical-align:top;border-bottom:1px solid var(--rule)}
table.lines .num{text-align:right;white-space:nowrap}
table.lines .n{width:7mm;color:var(--muted)}
.sums{margin-left:auto;width:84mm;margin-top:9pt;break-inside:avoid}
.sums .row{display:flex;justify-content:space-between;gap:12pt;padding:2.5pt 0}
.sums .row .v{white-space:nowrap;text-align:right}
.sums .total{font-weight:700;font-size:11pt;padding:5pt 0}
.words{margin-top:10pt;break-inside:avoid}
.words .k,.pay .k,.vatnote .k,.notes .k{color:var(--muted)}
.pay,.vatnote{margin-top:6pt}
.bank{display:flex;flex-wrap:wrap;gap:1pt 14pt;margin-top:2pt}
.notes{margin-top:8pt}
.signs{display:flex;gap:16mm;margin-top:26pt;break-inside:avoid}
.sign{flex:1}
.sign .line{border-bottom:1px solid #8a939d;height:24pt;margin-bottom:3pt}
.sign .who{color:var(--muted)}
.stamp{position:absolute;top:100mm;left:0;right:0;text-align:center;transform:rotate(-16deg);font-size:46pt;font-weight:800;color:rgba(192,57,43,.2);
 letter-spacing:.12em;text-transform:uppercase;pointer-events:none}
.stamp .en{color:inherit;display:block;font-size:.5em}
.stamp .en::before{content:none}

.t-classic header{display:grid;grid-template-columns:1fr auto 1fr;align-items:start;gap:10pt}
.t-classic .head-mid{text-align:center}
.t-classic .head-right{text-align:right}
.t-classic .title{font-size:21pt;letter-spacing:.18em;text-transform:uppercase;margin:0;font-weight:700}
.t-classic .dates{display:flex;justify-content:center;flex-wrap:wrap;gap:2pt 16pt}
.t-classic .dates .k .en{display:inline;font-size:1em}
.t-classic .dates .k .en::before{content:" / "}
.t-classic .ref{text-align:center}
.t-classic .box{border:1px solid var(--rule);border-radius:3pt;padding:7pt 9pt}
.t-classic table.lines th{background:var(--soft);border:1px solid var(--rule)}
.t-classic table.lines td{border:1px solid var(--rule)}
.t-classic .sums .total{border-top:1.5px solid var(--ink);margin-top:2pt}

.t-modern{padding-top:0}
.t-modern .band{height:5mm;background:var(--accent);margin:0 -15mm 9mm}
.t-modern header{display:flex;justify-content:space-between;align-items:flex-start;gap:14pt}
.t-modern .brand .issuer{font-size:14pt;font-weight:700;margin-top:4pt}
.t-modern .brand .logo + .issuer{margin-top:6pt}
.t-modern .head-right{text-align:right}
.t-modern .title{font-size:25pt;color:var(--accent);margin:0;font-weight:300;letter-spacing:.03em;text-transform:uppercase;line-height:1.1}
.t-modern .head-right .mark{margin-top:6pt}
.t-modern .dates{display:grid;grid-template-columns:repeat(auto-fit,minmax(32mm,1fr));gap:6pt 10pt;background:var(--soft);padding:7pt 10pt;border-radius:4pt;margin-top:12pt}
.t-modern .dates .k{display:block;font-size:7.5pt;text-transform:uppercase;letter-spacing:.06em}
.t-modern .dates .v{font-weight:600}
.t-modern table.lines th{background:var(--accent);color:#fff}
.t-modern table.lines th .en{color:rgba(255,255,255,.82)}
.t-modern table.lines tbody tr:nth-child(even) td{background:#f6f8fa}
.t-modern table.lines td{border-bottom:none}
.t-modern .sums .total{background:var(--accent);color:#fff;padding:7pt 10pt;border-radius:4pt;margin-top:5pt}
.t-modern .sums .total .en{color:rgba(255,255,255,.85)}

.t-minimal{padding:18mm 20mm}
.t-minimal header{display:flex;justify-content:space-between;align-items:flex-end;gap:14pt;border-bottom:1px solid var(--ink);padding-bottom:9pt}
.t-minimal .title{font-size:20pt;font-weight:300;margin:0;letter-spacing:.04em}
.t-minimal .no{color:var(--muted);font-weight:400;font-size:11pt}
.t-minimal .head-right{text-align:right}
.t-minimal .dates{display:flex;flex-wrap:wrap;gap:2pt 18pt;color:var(--muted)}
.t-minimal .dates .k .en{display:inline;font-size:1em}
.t-minimal .dates .k .en::before{content:" / "}
.t-minimal .box-title{color:var(--muted);font-weight:600;letter-spacing:.1em;font-size:7.5pt}
.t-minimal table.lines th{border-bottom:1px solid var(--ink);font-weight:500;color:var(--muted);font-size:7.5pt;text-transform:uppercase;letter-spacing:.05em}
.t-minimal table.lines td{border-bottom:1px solid #eceff2}
.t-minimal .sums .total{border-top:1px solid var(--ink);color:var(--accent);font-size:12pt;margin-top:3pt}
""";
    }

    public static string Body(Invoice invoice, InvoiceContent c, InvoiceLook look, byte[]? logo)
    {
        var l = new Lang(look.Language);
        var template = Templates.Any(t => t.Key == look.Template) ? look.Template : "classic";
        var totals = InvoiceMath.Totals(c.Lines);
        var lines = c.Printed.ToList();
        var currency = (invoice.Currency ?? "").Trim().ToUpperInvariant();
        var sb = new StringBuilder();
        sb.Append($"<div class=\"page t-{template} l-{l.Code}\">");
        if (template == "modern") sb.Append("<div class=\"band\"></div>");
        if (invoice.Status == InvoiceStatus.Cancelled) sb.Append($"<div class=\"stamp\">{l.T("Cancelled", "Анулирана")}</div>");

        // ----- the head -----
        string logoHtml = look.ShowLogo && logo is { Length: > 0 } ? $"<div class=\"logo\"><img src=\"{DataUri(logo)}\" alt=\"\"></div>" : "";
        string title = $"<h1 class=\"title\">{KindTitle(invoice.Kind, l)}</h1>";
        string number = $"<div class=\"no\">{(l.IsEnglish ? "No." : "№")} {E(invoice.NumberText)}</div>";
        string mark = look.Mark switch
        {
            "original" => $"<span class=\"mark\">{l.T("Original", "Оригинал")}</span>",
            "copy" => $"<span class=\"mark\">{l.T("Copy", "Копие")}</span>",
            _ => ""
        };
        switch (template)
        {
            case "modern":
                sb.Append("<header><div class=\"brand\">").Append(logoHtml);
                if (c.From.Name.Trim().Length > 0) sb.Append($"<div class=\"issuer\">{E(c.From.Name.Trim())}</div>");
                sb.Append($"</div><div class=\"head-right\">{title}{number}{(mark.Length > 0 ? "<div>" + mark + "</div>" : "")}</div></header>");
                break;
            case "minimal":
                sb.Append($"<header><div>{title}{number}</div><div class=\"head-right\">{logoHtml}{(mark.Length > 0 ? "<div style=\"margin-top:6pt\">" + mark + "</div>" : "")}</div></header>");
                break;
            default:
                sb.Append($"<header><div class=\"head-left\">{logoHtml}</div><div class=\"head-mid\">{title}{number}</div><div class=\"head-right\">{mark}</div></header>");
                break;
        }

        // ----- dates, and the invoice a note corrects -----
        var dates = new List<(string K, string V)> { (l.T("Date of issue", "Дата на издаване"), l.Date(invoice.IssuedOn)) };
        if (invoice.Kind != InvoiceKind.Proforma) dates.Add((l.T("Date of supply", "Дата на данъчно събитие"), l.Date(invoice.SuppliedOn ?? invoice.IssuedOn)));
        if (invoice.DueOn is { } due && invoice.Kind != InvoiceKind.CreditNote) dates.Add((l.T("Due date", "Срок за плащане"), l.Date(due)));
        if (c.Place.Trim().Length > 0) dates.Add((l.T("Place of issue", "Място на издаване"), E(c.Place.Trim())));
        sb.Append("<div class=\"dates\">");
        foreach (var (k, v) in dates)
            sb.Append(template == "modern" ? $"<div><span class=\"k\">{k}</span><span class=\"v\">{v}</span></div>" : $"<span><span class=\"k\">{k}:</span> {v}</span>");
        sb.Append("</div>");
        if (InvoiceKinds.Corrects(invoice.Kind) && (c.RefNumber.Trim().Length > 0 || c.Reason.Trim().Length > 0))
        {
            sb.Append("<div class=\"ref\">");
            if (c.RefNumber.Trim().Length > 0)
            {
                var on = c.RefDate is { } rd ? " " + (l.IsEnglish ? "of" : "от") + " " + l.Date(rd) : "";
                sb.Append(l.Code switch
                {
                    "en" => $"To invoice No. {E(c.RefNumber.Trim())}{on}",
                    "bg" => $"Към фактура № {E(c.RefNumber.Trim())}{on}",
                    _ => $"Към фактура № {E(c.RefNumber.Trim())}{on}<span class=\"en\">To invoice No. {E(c.RefNumber.Trim())}</span>"
                });
            }
            if (c.Reason.Trim().Length > 0) sb.Append($"<div><span class=\"k\" style=\"color:var(--muted)\">{l.T("Reason", "Основание")}:</span> {E(c.Reason.Trim())}</div>");
            sb.Append("</div>");
        }

        // ----- who: in the Bulgarian layout the customer comes first -----
        string supplier = Party(l.T("Supplier", "Доставчик"), c.From, l), customer = Party(l.T("Customer", "Получател"), c.To, l);
        sb.Append("<div class=\"parties\">").Append(template == "classic" && !l.IsEnglish ? customer + supplier : supplier + customer).Append("</div>");

        // ----- the lines -----
        bool units = lines.Any(x => x.Unit.Trim().Length > 0), rates = totals.Groups.Count > 1, discount = totals.HasDiscount;
        sb.Append("<table class=\"lines\"><thead><tr>");
        sb.Append($"<th class=\"n\">{(l.IsEnglish ? "#" : "№")}</th><th>{l.T("Description", "Наименование на стоката / услугата")}</th>");
        if (units) sb.Append($"<th>{l.T("Unit", "Мярка")}</th>");
        sb.Append($"<th class=\"num\">{l.T("Qty", "К-во")}</th><th class=\"num\">{l.T("Unit price", "Ед. цена")}</th>");
        if (discount) sb.Append($"<th class=\"num\">{l.T("Discount", "Отстъпка")}</th>");
        if (rates) sb.Append($"<th class=\"num\">{l.T("VAT", "ДДС")}</th>");
        sb.Append($"<th class=\"num\">{l.T($"Amount ({currency})", $"Стойност ({currency})")}</th></tr></thead><tbody>");
        int i = 0;
        foreach (var line in lines)
        {
            sb.Append($"<tr><td class=\"n\">{++i}</td><td>{Lines(line.Description)}</td>");
            if (units) sb.Append($"<td>{E(line.Unit.Trim())}</td>");
            sb.Append($"<td class=\"num\">{l.Quantity(line.Quantity)}</td><td class=\"num\">{l.Price(line.Price)}</td>");
            if (discount) sb.Append($"<td class=\"num\">{(line.Discount > 0 ? l.Rate(line.Discount) : "")}</td>");
            if (rates) sb.Append($"<td class=\"num\">{l.Rate(line.VatRate)}</td>");
            sb.Append($"<td class=\"num\">{l.Money(line.Net)}</td></tr>");
        }
        if (lines.Count == 0) sb.Append($"<tr><td class=\"n\"></td><td colspan=\"{3 + (units ? 1 : 0) + (discount ? 1 : 0) + (rates ? 1 : 0) + 1}\" style=\"color:var(--muted)\">—</td></tr>");
        sb.Append("</tbody></table>");

        // ----- the sums -----
        sb.Append("<div class=\"sums\">");
        if (totals.Groups.Count <= 1)
        {
            var rate = totals.Groups.FirstOrDefault()?.Rate ?? (lines.FirstOrDefault()?.VatRate ?? 0);
            Row(sb, l.T("Tax base", "Данъчна основа"), l.Money(totals.Net));
            Row(sb, l.T($"VAT {l.Rate(rate)}", $"ДДС {l.Rate(rate)}"), l.Money(totals.Vat));
        }
        else
            foreach (var g in totals.Groups)
            {
                Row(sb, l.T($"Tax base at {l.Rate(g.Rate)}", $"Данъчна основа {l.Rate(g.Rate)}"), l.Money(g.Base));
                Row(sb, l.T($"VAT {l.Rate(g.Rate)}", $"ДДС {l.Rate(g.Rate)}"), l.Money(g.Vat));
            }
        var totalLabel = InvoiceKinds.Corrects(invoice.Kind) ? l.T("Total", "Обща сума") : l.T("Amount due", "Сума за плащане");
        sb.Append($"<div class=\"row total\"><span>{totalLabel}</span><span class=\"v\">{l.Money(totals.Total)} {E(currency)}</span></div>");
        sb.Append("</div>");

        // ----- in words -----
        if (look.ShowWords)
        {
            var amount = Math.Abs(totals.Total);
            sb.Append("<div class=\"words\">");
            if (l.Code != "en") sb.Append($"<div><span class=\"k\">Словом:</span> {E(WordsFor("bg", invoice, c, look, amount))}</div>");
            if (l.Code != "bg") sb.Append($"<div><span class=\"k\">In words:</span> {E(WordsFor("en", invoice, c, look, amount))}</div>");
            sb.Append("</div>");
        }

        // ----- payment (a credit note takes money off: nothing to pay), VAT, notes -----
        if (invoice.Kind != InvoiceKind.CreditNote)
        {
            var method = c.Payment switch
            {
                "cash" => l.T("Cash", "В брой"),
                "card" => l.T("Card", "С карта"),
                "other" => E(c.PaymentText.Trim().Length > 0 ? c.PaymentText.Trim() : "—"),
                _ => l.T("Bank transfer", "По банков път")
            };
            sb.Append($"<div class=\"pay\"><span class=\"k\">{l.T("Payment", "Начин на плащане")}:</span> {method}");
            if (c.Payment == "bank" && look.ShowBank && (c.From.Iban.Trim().Length > 0 || c.From.Bank.Trim().Length > 0))
            {
                sb.Append("<div class=\"bank\">");
                if (c.From.Iban.Trim().Length > 0) sb.Append($"<span><span class=\"k\">IBAN:</span> {E(c.From.Iban.Trim())}</span>");
                if (c.From.Bic.Trim().Length > 0) sb.Append($"<span><span class=\"k\">BIC:</span> {E(c.From.Bic.Trim())}</span>");
                if (c.From.Bank.Trim().Length > 0) sb.Append($"<span><span class=\"k\">{l.T("Bank", "Банка")}:</span> {E(c.From.Bank.Trim())}</span>");
                sb.Append("</div>");
            }
            sb.Append("</div>");
        }
        if (c.VatNote.Trim().Length > 0 && (lines.Count == 0 || lines.Any(x => x.VatRate == 0)))
            sb.Append($"<div class=\"vatnote\"><span class=\"k\">{l.T("No VAT charged", "Основание за неначисляване на ДДС")}:</span> {E(c.VatNote.Trim())}</div>");
        if (c.Notes.Trim().Length > 0) sb.Append($"<div class=\"notes\">{Lines(c.Notes)}</div>");

        // ----- signatures -----
        if (look.ShowSignatures)
            sb.Append("<div class=\"signs\">")
              .Append(Sign(l.T("Received by", "Получил"), c.ReceivedBy))
              .Append(Sign(l.T("Issued by", "Съставил"), c.IssuedBy))
              .Append("</div>");
        sb.Append("</div>");
        return sb.ToString();
    }

    private static void Row(StringBuilder sb, string label, string value) =>
        sb.Append($"<div class=\"row\"><span>{label}</span><span class=\"v\">{value}</span></div>");

    private static string Sign(string label, string name) =>
        $"<div class=\"sign\"><div class=\"line\"></div><div>{label}</div>{(name.Trim().Length > 0 ? $"<div class=\"who\">{E(name.Trim())}</div>" : "")}</div>";

    private static string Party(string heading, InvoicePartyInfo p, Lang l)
    {
        var sb = new StringBuilder($"<div class=\"box party\"><div class=\"box-title\">{heading}</div>");
        if (p.Name.Trim().Length > 0) sb.Append($"<div class=\"name\">{E(p.Name.Trim())}</div>");
        var rows = new List<(string K, string V)>();
        if (p.CompanyId.Trim().Length > 0) rows.Add((l.T("Company ID", "ЕИК"), E(p.CompanyId.Trim())));
        if (p.VatId.Trim().Length > 0) rows.Add((l.T("VAT ID", "ИН по ДДС"), E(p.VatId.Trim())));
        if (p.Address.Trim().Length > 0) rows.Add((l.T("Address", "Адрес"), Lines(p.Address)));
        if (p.Person.Trim().Length > 0) rows.Add((l.T("Represented by", "МОЛ"), E(p.Person.Trim())));
        if (p.Email.Trim().Length > 0) rows.Add((l.T("Email", "Имейл"), E(p.Email.Trim())));
        if (p.Phone.Trim().Length > 0) rows.Add((l.T("Phone", "Телефон"), E(p.Phone.Trim())));
        if (rows.Count > 0)
        {
            sb.Append("<div class=\"kv\">");
            foreach (var (k, v) in rows) sb.Append($"<span class=\"k\">{k}:</span><span>{v}</span>");
            sb.Append("</div>");
        }
        return sb.Append("</div>").ToString();
    }

    private static string DataUri(byte[] picture)
    {
        var mime = picture.Length > 2 && picture[0] == 0xFF && picture[1] == 0xD8 ? "image/jpeg" : "image/png";
        return $"data:{mime};base64,{Convert.ToBase64String(picture)}";
    }
}
