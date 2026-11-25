using Satchel.Core;
using Satchel.Models;
using Satchel.ViewModels.Dialogs;

namespace Satchel.Services;

/// <summary>
/// Documents from the File vault for Money (1.5.0): picking one — the invoices first, newest first — or adding a new file to
/// the vault right there; saying what a linked one is; opening it.
/// </summary>
public static class VaultDocuments
{
    private const string AddNew = "\u0001add";

    /// <summary>The id of the file picked (or just added), or null when cancelled. Problems adding a file come back as <paramref name="problem"/>.</summary>
    public static async Task<(int? Id, string? Problem)> PickAsync(DialogService dialogs, FileVault vault, string currency, string message)
    {
        var sections = await vault.SectionsAsync();
        var invoiceNames = sections.Where(s => s.IsInvoices).Select(s => s.Name.Trim()).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        bool IsInvoice(VaultFile f) => invoiceNames.Contains(f.Folder.Trim());
        var files = (await vault.LoadAsync()).Where(f => !f.IsTrashed)
            .OrderByDescending(IsInvoice)
            .ThenByDescending(f => IsInvoice(f) ? f.Invoice.IssuedOn ?? f.CreatedAt : f.CreatedAt).ToList();
        var options = new List<PickOption> { new("Add a file to the vault…", "A PDF, a scan or a photo of the invoice, receipt or contract", Glyphs.Add, AddNew) };
        foreach (var f in files) options.Add(new PickOption(f.DisplayName, Detail(f, IsInvoice(f), currency), f.Glyph, f.Id, f.Color));
        if (await dialogs.ShowAsync(new PickDialogViewModel("A document from the vault", message, options, "Search the vault")) is not PickOption { Value: var value }) return (null, null);
        if (value is int id) return (id, null);
        // a new file: into a section of your choice
        var pick = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Add the document to the vault", Filter = "Documents and pictures|*.pdf;*.png;*.jpg;*.jpeg;*.webp;*.heic;*.tif;*.tiff;*.doc;*.docx;*.txt|All files|*.*"
        };
        if (pick.ShowDialog() != true) return (null, null);
        string folder = "";
        if (sections.Count > 0)
        {
            var where = new List<PickOption> { new("No section", "Just in the vault", Glyphs.ProtectedDocument, "") };
            where.AddRange(sections.OrderByDescending(s => s.IsInvoices).Select(s => new PickOption(s.Name.Trim(), s.IsInvoices ? "Invoices" : "Files", s.Glyph, s.Name.Trim(), s.Color)));
            if (await dialogs.ShowAsync(new PickDialogViewModel("Which section of the vault?", null, where)) is not PickOption { Value: string chosen }) return (null, null);
            folder = chosen;
        }
        var result = await vault.AddFilesAsync([pick.FileName], folder);
        if ((result.Added.FirstOrDefault() ?? result.Duplicates.FirstOrDefault()) is { } added) return (added.Id, null);
        return (null, result.Problems.FirstOrDefault() ?? "The file couldn't be added");
    }

    /// <summary>"Electricity bills · €45.20 · 3 Nov 2026" for an invoice; "IDs · PDF · 210 KB" for another file.</summary>
    public static string Detail(VaultFile f, bool isInvoice, string currency)
    {
        var inv = isInvoice ? f.Invoice : null;
        if (inv is { HasAmount: true })
            return $"{f.Folder.Trim()} · {Amounts.Exact(inv.Amount!.Value, inv.Currency.Length > 0 ? inv.Currency : currency)}" + (inv.IssuedOn is { } on ? " · " + Format.Date(on) : "");
        return string.Join(" · ", new[] { f.Folder.Trim(), f.Subtitle }.Where(x => x.Length > 0));
    }

    /// <summary>The linked file's name and a line about it; ("A document in the vault", why it can't be seen) when it's private and hidden or gone.</summary>
    public static async Task<(string Name, string Detail, VaultFile? File)> DescribeAsync(FileVault vault, int id, string currency)
    {
        var file = (await vault.LoadAsync()).FirstOrDefault(f => f.Id == id);
        if (file == null) return ("A document in the vault", "Private and hidden, or deleted", null);
        var invoices = (await vault.SectionsAsync()).Where(s => s.IsInvoices).Select(s => s.Name.Trim()).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        return (file.DisplayName, (file.IsTrashed ? "In Recently deleted · " : "") + Detail(file, invoices.Contains(file.Folder.Trim()), currency), file);
    }
}
