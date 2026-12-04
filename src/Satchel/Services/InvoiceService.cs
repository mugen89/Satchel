using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>The VAT of one rate: the lines' amounts without VAT and the tax on them.</summary>
public sealed record InvoiceVatGroup(decimal Rate, decimal Base, decimal Vat);

/// <summary>An invoice's sums: without VAT, the VAT (by rate) and the total.</summary>
public sealed record InvoiceTotals(decimal Net, decimal Vat, decimal Total, IReadOnlyList<InvoiceVatGroup> Groups, bool HasDiscount);

/// <summary>
/// The sums of an invoice. Each line is rounded to cents; the VAT is worked out once per rate on the sum of its lines
/// (as Bulgarian invoices show it), so the total is what the page adds up to.
/// </summary>
public static class InvoiceMath
{
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static InvoiceTotals Totals(IEnumerable<InvoiceLine> lines)
    {
        var printed = lines.Where(l => !l.IsEmpty).ToList();
        var groups = printed.GroupBy(l => l.VatRate).OrderByDescending(g => g.Key)
            .Select(g =>
            {
                var net = g.Sum(l => l.Net);
                return new InvoiceVatGroup(g.Key, net, Round(net * g.Key / 100m));
            }).ToList();
        decimal sumNet = groups.Sum(g => g.Base), sumVat = groups.Sum(g => g.Vat);
        return new InvoiceTotals(sumNet, sumVat, sumNet + sumVat, groups, printed.Any(l => l.Discount > 0));
    }

    /// <summary>"20", "9", "7.5": a rate as printed.</summary>
    public static string RateText(decimal rate) => rate.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Invoice numbers. Each issuer counts on: invoices, credit notes and debit notes share one row of numbers (as Bulgarian
/// law wants), proformas have their own. A number is the prefix and the count with leading zeros ("0000000042").
/// </summary>
public static class InvoiceNumbers
{
    public static bool OwnRow(InvoiceKind kind) => kind == InvoiceKind.Proforma;

    public static bool SameRow(InvoiceKind a, InvoiceKind b) => OwnRow(a) == OwnRow(b);

    public static string Prefix(InvoiceParty issuer, InvoiceKind kind) => (OwnRow(kind) ? issuer.ProformaPrefix : issuer.NumberPrefix).Trim();

    public static string Format(InvoiceParty issuer, InvoiceKind kind, long value) =>
        Prefix(issuer, kind) + value.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(Math.Clamp(issuer.NumberDigits, 1, 18), '0');

    /// <summary>The count in a number of this row ("INV-0042" with "INV-" → 42); null when it isn't one.</summary>
    public static long? ValueOf(string? number, string prefix)
    {
        var n = (number ?? "").Trim();
        if (prefix.Length > 0)
        {
            if (!n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
            n = n[prefix.Length..];
        }
        if (n.Length is 0 or > 18 || !n.All(char.IsAsciiDigit)) return null;
        return long.Parse(n, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The counts this issuer has used in the row of this kind (the invoice <paramref name="except"/> left out).</summary>
    public static List<long> Used(InvoiceParty issuer, InvoiceKind kind, IEnumerable<Invoice> invoices, Invoice? except = null)
    {
        var prefix = Prefix(issuer, kind);
        return invoices.Where(i => i.IssuerId == issuer.Id && !ReferenceEquals(i, except) && SameRow(i.Kind, kind))
            .Select(i => ValueOf(i.Number, prefix)).Where(v => v != null).Select(v => v!.Value).ToList();
    }

    /// <summary>The next number: one past the highest used, and never below where the issuer starts counting.</summary>
    public static string Next(InvoiceParty issuer, InvoiceKind kind, IEnumerable<Invoice> invoices, Invoice? except = null)
    {
        var used = Used(issuer, kind, invoices, except);
        return Format(issuer, kind, Math.Max(Math.Max(1, issuer.NumberStart), used.Count == 0 ? 0 : used.Max() + 1));
    }

    /// <summary>Another invoice of this issuer has this number in the same row.</summary>
    public static bool IsTaken(InvoiceParty issuer, Invoice invoice, IEnumerable<Invoice> invoices)
    {
        var number = invoice.Number.Trim();
        return number.Length > 0 && invoices.Any(i => !ReferenceEquals(i, invoice) && i.IssuerId == issuer.Id && SameRow(i.Kind, invoice.Kind) &&
                                                      string.Equals(i.Number.Trim(), number, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Numbers missing from the row (a deleted invoice leaves a gap): how many, and the first few.</summary>
    public static (long Count, IReadOnlyList<string> First) Gaps(InvoiceParty issuer, InvoiceKind kind, IEnumerable<Invoice> invoices, int show = 5)
    {
        var used = Used(issuer, kind, invoices).Distinct().OrderBy(v => v).ToList();
        if (used.Count == 0) return (0, []);
        long from = Math.Min(Math.Max(1, issuer.NumberStart), used[0]);
        long count = used[^1] - from + 1 - used.Count;
        var first = new List<string>();
        long expect = from;
        foreach (var v in used)
        {
            for (long missing = expect; missing < v && first.Count < show; missing++) first.Add(Format(issuer, kind, missing));
            if (first.Count >= show) break;
            expect = v + 1;
        }
        return (count, first);
    }
}

/// <summary>Bulgarian identity numbers: the ЕИК (9 or 13 digits) and the ЕГН (10) carry a check digit.</summary>
public static class BgIds
{
    /// <summary>True: the check digit is right; false: it's wrong; null: not a Bulgarian number (or not one we can check).</summary>
    public static bool? Check(string? id)
    {
        var s = (id ?? "").Trim().Replace(" ", "");
        if (s.StartsWith("BG", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        if (s.Length == 0 || !s.All(char.IsAsciiDigit)) return null;
        var d = s.Select(c => c - '0').ToArray();
        return d.Length switch
        {
            9 => Eik9(d),
            13 => Eik9(d) && Eik13(d),
            10 => Egn(d),
            _ => null
        };
    }

    private static bool Eik9(int[] d)
    {
        int sum = 0;
        for (int i = 0; i < 8; i++) sum += d[i] * (i + 1);
        int r = sum % 11;
        if (r == 10)
        {
            sum = 0;
            for (int i = 0; i < 8; i++) sum += d[i] * (i + 3);
            r = sum % 11 == 10 ? 0 : sum % 11;
        }
        return d[8] == r;
    }

    private static bool Eik13(int[] d)
    {
        int r = (d[8] * 2 + d[9] * 7 + d[10] * 3 + d[11] * 5) % 11;
        if (r == 10)
        {
            r = (d[8] * 4 + d[9] * 9 + d[10] * 5 + d[11] * 7) % 11;
            if (r == 10) r = 0;
        }
        return d[12] == r;
    }

    private static bool Egn(int[] d)
    {
        int[] weights = [2, 4, 8, 5, 10, 9, 7, 3, 6];
        int r = weights.Select((w, i) => w * d[i]).Sum() % 11;
        return d[9] == (r == 10 ? 0 : r);
    }
}

/// <summary>An IBAN's check digits (ISO 13616: the number mod 97 is 1).</summary>
public static class IbanCheck
{
    /// <summary>True: right; false: a typo somewhere; null: too short to be one.</summary>
    public static bool? Check(string? iban)
    {
        var s = new string((iban ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        if (s.Length < 15 || s.Length > 34 || !char.IsAsciiLetterUpper(s[0]) || !char.IsAsciiLetterUpper(s[1])) return null;
        int mod = 0;
        foreach (var ch in s[4..] + s[..4])
        {
            if (char.IsAsciiDigit(ch)) mod = (mod * 10 + (ch - '0')) % 97;
            else if (char.IsAsciiLetterUpper(ch)) mod = (mod * 100 + (ch - 'A' + 10)) % 97;
            else return false;
        }
        return mod == 1;
    }
}

/// <summary>
/// Invoicing's data (2.0.0): issuers, clients and invoices, and keeping an invoice's PDF in the File vault (in the section
/// "Issued invoices"; keeping it again after a change adds a version).
/// </summary>
public sealed class InvoiceService
{
    public const string VaultSectionName = "Issued invoices";

    private readonly DataStore _store;
    private readonly FileVault _vault;

    public InvoiceService(DataStore store, FileVault vault)
    {
        _store = store;
        _vault = vault;
    }

    public Task<List<InvoiceParty>> PartiesAsync() => _store.RunAsync(db => db.InvoiceParties.OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToList());

    public Task<List<Invoice>> InvoicesAsync() => _store.RunAsync(db => db.Invoices.ToList());

    public Task SavePartyAsync(InvoiceParty party) => party.Id == 0 ? _store.AddAsync(party) : _store.UpdateAsync(party);

    /// <summary>A party goes; its invoices stay with their copy of it (their id for it becomes 0).</summary>
    public Task DeletePartyAsync(InvoiceParty party) => _store.BinAsync(party, db =>
    {
        db.Invoices.IgnoreQueryFilters().Where(i => i.ClientId == party.Id).ExecuteUpdate(s => s.SetProperty(i => i.ClientId, 0));
        db.Invoices.IgnoreQueryFilters().Where(i => i.IssuerId == party.Id).ExecuteUpdate(s => s.SetProperty(i => i.IssuerId, 0));
        db.InvoiceParties.IgnoreQueryFilters().Where(p => p.Id == party.Id).ExecuteDelete();
    });

    public Task AddAsync(Invoice invoice) => _store.AddAsync(invoice);

    public Task SaveAsync(Invoice invoice) => _store.UpdateAsync(invoice);

    public Task DeleteAsync(Invoice invoice) => _store.DeleteAsync(invoice);

    // ----- the PDF and the File vault -----

    /// <summary>The invoice as a PDF, in memory.</summary>
    public static Task<byte[]?> PdfAsync(Invoice invoice, InvoiceContent content, InvoiceLook look, byte[]? logo) =>
        HtmlPdf.BytesAsync(InvoiceRenderer.Page(invoice, content, look, logo, forPrint: true), look.Paper);

    /// <summary>"Invoice 0000000042 - Tidewater Ltd.pdf"</summary>
    public static string FileName(Invoice invoice, InvoiceContent content)
    {
        var client = content.To.Name.Trim();
        return FileVault.SafeFileName($"{InvoiceKinds.Title(invoice.Kind)} {invoice.NumberText}{(client.Length > 0 ? " - " + client : "")}") + ".pdf";
    }

    /// <summary>
    /// Puts the invoice's PDF in the File vault: the first time as a new file in "Issued invoices", later as a new version
    /// of the same file (a file you deleted since gets a new one). A private invoice makes a private file. Returns the file.
    /// </summary>
    public async Task<VaultFile> KeepAsync(Invoice invoice, InvoiceContent content, InvoiceLook look, byte[]? logo, bool isPrivate)
    {
        var bytes = await PdfAsync(invoice, content, look, logo) ?? throw new InvalidOperationException("The PDF couldn't be made.");
        var name = FileName(invoice, content);
        var file = invoice.VaultFileId > 0
            ? await _store.RunAsync(db => db.VaultFiles.IgnoreQueryFilters().FirstOrDefault(f => f.Id == invoice.VaultFileId && f.TrashedAt == null))
            : null;
        if (file != null) await _vault.ReplaceAsync(file, bytes, name, "Invoicing");
        else
        {
            await EnsureSectionAsync();
            (file, _) = await _vault.AddBytesAsync(bytes, name, VaultSectionName);
        }
        if (file.IsPrivate != isPrivate)
        {
            var id = file.Id;
            await _store.RunAsync(db => db.VaultFiles.IgnoreQueryFilters().Where(f => f.Id == id).ExecuteUpdate(s => s.SetProperty(f => f.IsPrivate, isPrivate)));
            file.IsPrivate = isPrivate;
        }
        invoice.VaultFileId = file.Id;
        invoice.KeptAt = DateTime.Now;
        await _store.SaveColumnsAsync(invoice, [nameof(Invoice.VaultFileId), nameof(Invoice.KeptAt)]);
        return file;
    }

    /// <summary>The File vault's section for issued invoices (made the first time; a private one counts too).</summary>
    private async Task EnsureSectionAsync()
    {
        var sections = await _store.RunAsync(db => db.VaultSections.IgnoreQueryFilters().ToList());
        if (sections.Any(s => string.Equals(s.Name.Trim(), VaultSectionName, StringComparison.OrdinalIgnoreCase))) return;
        await _vault.SaveSectionAsync(new VaultSection
        {
            Name = VaultSectionName, Icon = Glyphs.Invoice, Color = "teal", SortOrder = (sections.Count == 0 ? 0 : sections.Max(s => s.SortOrder)) + 1
        });
    }
}
