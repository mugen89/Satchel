using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>A sum on the editor's totals ("VAT 20 %", "200.00").</summary>
public sealed record InvoiceSumRow(string Label, string Value);

/// <summary>
/// Invoicing (2.0.0): invoices, proformas and credit or debit notes you make for your clients. The list of them with
/// filters (drafts, not paid, overdue…, a client); an invoice opens in an editor beside a live preview of the page, which
/// prints, saves as a PDF and is kept in the File vault. The amount is written in words in English and Bulgarian.
/// </summary>
public sealed partial class InvoicingViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly InvoiceService _service;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _renderTimer;
    private readonly List<Invoice> _all = [];
    private bool _loaded, _dirty, _disposed, _structureChanged;

    public InvoicingViewModel(INavigator nav, InvoiceService service, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings)
    {
        _nav = nav;
        _service = service;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _saveTimer.Tick += async (_, _) => await FlushAsync();
        _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _renderTimer.Tick += (_, _) =>
        {
            _renderTimer.Stop();
            if (_disposed) return;
            PreviewChanged?.Invoke(_structureChanged);
            _structureChanged = false;
        };
    }

    public override string Title => "Invoicing";

    public ObservableCollection<InvoiceParty> Issuers { get; } = [];
    public ObservableCollection<InvoiceParty> Clients { get; } = [];
    /// <summary>The invoices the filter and the search let through, newest first.</summary>
    public ObservableCollection<Invoice> Rows { get; } = [];
    public ObservableCollection<SideFilter> StatusFilters { get; } = [];
    public ObservableCollection<SideFilter> ClientFilters { get; } = [];
    public ObservableCollection<SideFilter> IssuerFilters { get; } = [];

    /// <summary>"all", "drafts", "unpaid", "overdue", "paid", "proforma", "notes", "cancelled", "client:ID" or "issuer:ID".</summary>
    [ObservableProperty] private string _filter = "all";
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _summaryText = "";

    public IReadOnlyList<Invoice> All => _all;
    public bool HasIssuer => Issuers.Count > 0;
    public bool HasInvoices => _all.Count > 0;
    public bool HasRows => Rows.Count > 0;
    public bool ShowIssuerFilters => Issuers.Count > 1;
    /// <summary>The very first visit: nothing to show but the start.</summary>
    public bool IsFirstRun => _loaded && !HasIssuer && !HasInvoices;
    public bool ShowList => Current == null && !IsFirstRun;
    public string FilterTitle => StatusFilters.Concat(ClientFilters).Concat(IssuerFilters).FirstOrDefault(f => f.Key == Filter)?.Title ?? "All";
    public string EmptyText => Search.Trim().Length > 0 ? "Nothing matches the search." : Filter switch
    {
        "drafts" => "No drafts.",
        "unpaid" => "Nothing waits for payment.",
        "overdue" => "Nothing is overdue.",
        "paid" => "Nothing paid yet.",
        "proforma" => "No proformas yet.",
        "notes" => "No credit or debit notes.",
        "cancelled" => "Nothing cancelled.",
        _ => "No invoices here yet."
    };

    public override object? ReloadParameter => Current?.Id;

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded) await LoadAsync();
        else foreach (var i in _all) i.RaiseState(); // the day may have turned: overdue
        switch (parameter)
        {
            case int id when _all.FirstOrDefault(i => i.Id == id) is { } inv:
                await OpenAsync(inv);
                break;
            case "new":
                await NewInvoice(null);
                break;
            case "new-client":
                await NewClient();
                break;
            case "new-issuer":
                await NewIssuer();
                break;
            case string key when key.StartsWith("client:") || key.StartsWith("issuer:") || StatusFilters.Any(f => f.Key == key):
                await CloseAsync();
                Filter = key;
                break;
        }
        RefreshList();
    }

    private async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            var parties = await _service.PartiesAsync();
            var invoices = await _service.InvoicesAsync();
            Issuers.Clear();
            Clients.Clear();
            foreach (var p in parties.Where(p => p.IsIssuer).OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase)) Issuers.Add(p);
            foreach (var p in parties.Where(p => !p.IsIssuer).OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase)) Clients.Add(p);
            _all.Clear();
            _all.AddRange(invoices);
            _loaded = true;
            BuildFilters();
        }
        finally { IsLoading = false; }
        RaiseLists();
    }

    public override void OnNewShortcut() => _ = NewInvoice(null);

    public override bool OnEscape()
    {
        if (Current == null) return false;
        _ = CloseAsync();
        return true;
    }

    // ----- the list -----

    partial void OnFilterChanged(string value)
    {
        foreach (var f in StatusFilters.Concat(ClientFilters).Concat(IssuerFilters)) f.IsSelected = f.Key == value;
        RefreshList();
    }

    partial void OnSearchChanged(string value) => RefreshList();

    [RelayCommand]
    private async Task SelectFilter(SideFilter? filter)
    {
        if (filter == null) return;
        await CloseAsync();
        Filter = filter.Key;
        RefreshList();
    }

    private void BuildFilters()
    {
        if (StatusFilters.Count == 0)
        {
            StatusFilters.Add(new SideFilter("all", "All", Glyphs.Invoice));
            StatusFilters.Add(new SideFilter("drafts", "Drafts", Glyphs.Edit));
            StatusFilters.Add(new SideFilter("unpaid", "Not paid yet", Glyphs.Clock, colorKey: "amber"));
            StatusFilters.Add(new SideFilter("overdue", "Overdue", Glyphs.Warning, colorKey: "red"));
            StatusFilters.Add(new SideFilter("paid", "Paid", Glyphs.CheckFilled, colorKey: "green"));
            StatusFilters.Add(new SideFilter("proforma", "Proformas", Glyphs.Document));
            StatusFilters.Add(new SideFilter("notes", "Credit & debit notes", Glyphs.Undo));
            StatusFilters.Add(new SideFilter("cancelled", "Cancelled", Glyphs.Close));
        }
        ClientFilters.Clear();
        foreach (var c in Clients) ClientFilters.Add(new SideFilter("client:" + c.Id, c.DisplayName, Glyphs.Contact, c, c.Color));
        IssuerFilters.Clear();
        foreach (var p in Issuers) IssuerFilters.Add(new SideFilter("issuer:" + p.Id, p.DisplayName, Glyphs.Work, p, p.Color));
        if (Filter.Contains(':') && !ClientFilters.Concat(IssuerFilters).Any(f => f.Key == Filter)) Filter = "all";
        foreach (var f in StatusFilters.Concat(ClientFilters).Concat(IssuerFilters)) f.IsSelected = f.Key == Filter;
    }

    private bool Passes(Invoice i, string filter) => filter switch
    {
        "drafts" => i.IsDraft,
        "unpaid" => i.IsUnpaid,
        "overdue" => i.IsOverdue,
        "paid" => i.Status == InvoiceStatus.Paid,
        "proforma" => i.Kind == InvoiceKind.Proforma,
        "notes" => InvoiceKinds.Corrects(i.Kind),
        "cancelled" => i.IsCancelled,
        _ when filter.StartsWith("client:") => int.TryParse(filter[7..], out var c) && i.ClientId == c,
        _ when filter.StartsWith("issuer:") => int.TryParse(filter[7..], out var p) && i.IssuerId == p,
        _ => true
    };

    private bool Matches(Invoice i)
    {
        var q = Search.Trim();
        if (q.Length == 0) return true;
        if (i.Number.Contains(q, StringComparison.OrdinalIgnoreCase) || i.ClientName.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
            i.KindTitle.Contains(q, StringComparison.CurrentCultureIgnoreCase) || i.TotalDisplay.Contains(q, StringComparison.CurrentCultureIgnoreCase))
            return true;
        // What the lines say (read only while searching).
        var content = InvoiceContent.Parse(i.ContentJson);
        return content.Lines.Any(l => l.Description.Contains(q, StringComparison.CurrentCultureIgnoreCase)) ||
               content.Notes.Contains(q, StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>Counts, the rows and the summary, after anything changed.</summary>
    public void RefreshList()
    {
        if (!_loaded) return;
        foreach (var f in StatusFilters.Concat(ClientFilters).Concat(IssuerFilters)) f.Count = _all.Count(i => Passes(i, f.Key));
        var rows = _all.Where(i => Passes(i, Filter) && Matches(i))
            .OrderByDescending(i => i.IssuedOn).ThenByDescending(i => i.Number, StringComparer.OrdinalIgnoreCase).ThenByDescending(i => i.Id).ToList();
        if (!rows.SequenceEqual(Rows))
        {
            Rows.Clear();
            foreach (var r in rows) Rows.Add(r);
        }
        var counted = rows.Where(i => !i.IsDraft && !i.IsCancelled && i.Kind != InvoiceKind.Proforma).ToList();
        string Sum(IEnumerable<Invoice> list) => string.Join(" + ", list.GroupBy(i => i.Currency).Select(g => Amounts.Exact(g.Sum(x => x.Signed), g.Key)));
        var parts = new List<string> { rows.Count == 1 ? "1 shown" : $"{rows.Count} shown" };
        if (counted.Count > 0) parts.Add(Sum(counted) + " in all");
        if (rows.Any(i => i.IsUnpaid)) parts.Add(Sum(rows.Where(i => i.IsUnpaid)) + " not paid yet");
        SummaryText = string.Join(" · ", parts);
        if (Current != null) UpdateNumberNote(); // a deleted or restored invoice changes the gaps
        RaiseLists();
    }

    private void RaiseLists()
    {
        OnPropertyChanged(nameof(HasIssuer));
        OnPropertyChanged(nameof(HasInvoices));
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(ShowIssuerFilters));
        OnPropertyChanged(nameof(IsFirstRun));
        OnPropertyChanged(nameof(ShowList));
        OnPropertyChanged(nameof(FilterTitle));
        OnPropertyChanged(nameof(EmptyText));
    }

    // ----- issuers and clients -----

    [RelayCommand]
    private async Task NewIssuer()
    {
        var party = new InvoiceParty { Role = InvoicePartyRole.Issuer, Language = "bg", Currency = "EUR", PaymentDays = 14 };
        if (await _dialogs.ShowAsync<bool>(new InvoicePartyDialogViewModel(party, isNew: true)) != true) return;
        await AddPartyAsync(party);
        if (Current != null && Current.IsDraft) CurrentIssuer = party;
        _toasts.Success(Issuers.Count == 1 ? "Your details are in — now make an invoice" : $"Issuer “{party.DisplayName}” added");
    }

    [RelayCommand]
    private async Task NewClient()
    {
        var party = new InvoiceParty { Role = InvoicePartyRole.Client, Color = "sky" };
        if (await _dialogs.ShowAsync<bool>(new InvoicePartyDialogViewModel(party, isNew: true, _dialogs, _store)) != true) return;
        await AddPartyAsync(party);
        if (Current != null) CurrentClient = party;
        _toasts.Success($"Client “{party.DisplayName}” added");
    }

    private async Task AddPartyAsync(InvoiceParty party)
    {
        await _service.SavePartyAsync(party);
        var list = party.IsIssuer ? Issuers : Clients;
        int at = 0;
        while (at < list.Count && string.Compare(list[at].DisplayName, party.DisplayName, StringComparison.CurrentCultureIgnoreCase) <= 0) at++;
        list.Insert(at, party);
        BuildFilters();
        RefreshList();
    }

    [RelayCommand]
    private async Task EditParty(object? item)
    {
        var party = item as InvoiceParty ?? (item as SideFilter)?.Payload as InvoiceParty;
        if (party == null) return;
        var before = party.Info();
        var logo = party.Logo;
        if (await _dialogs.ShowAsync<bool>(new InvoicePartyDialogViewModel(party, isNew: false, _dialogs, _store)) != true) return;
        await _service.SavePartyAsync(party);
        // A new name moves it in its list.
        var list = party.IsIssuer ? Issuers : Clients;
        var sorted = list.OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
        for (int i = 0; i < sorted.Count; i++)
            if (!ReferenceEquals(list[i], sorted[i])) list.Move(list.IndexOf(sorted[i]), i);
        BuildFilters();
        if (!before.SameAs(party.Info())) await UpdateDraftsAsync(party);
        if (!ReferenceEquals(logo, party.Logo) && Current != null && Current.IssuerId == party.Id) Changed(render: true, structure: true);
        RefreshList();
    }

    /// <summary>Drafts take a party's new details (invoices that went out keep theirs: "Use the new details" in the editor).</summary>
    private async Task UpdateDraftsAsync(InvoiceParty party)
    {
        var info = party.Info();
        foreach (var inv in _all.Where(i => i.IsDraft && (party.IsIssuer ? i.IssuerId == party.Id : i.ClientId == party.Id)).ToList())
        {
            if (ReferenceEquals(inv, Current) && Content != null)
            {
                CopyInto(info, party.IsIssuer ? Content.From : Content.To);
                continue;
            }
            var c = InvoiceContent.Parse(inv.ContentJson);
            CopyInto(info, party.IsIssuer ? c.From : c.To);
            inv.ContentJson = c.Serialize();
            if (!party.IsIssuer) inv.ClientName = info.Name;
            await _service.SaveAsync(inv);
        }
    }

    [RelayCommand]
    private async Task DeleteParty(object? item)
    {
        var party = item as InvoiceParty ?? (item as SideFilter)?.Payload as InvoiceParty;
        if (party == null) return;
        int count = _all.Count(i => party.IsIssuer ? i.IssuerId == party.Id : i.ClientId == party.Id);
        var what = party.IsIssuer ? "issuer" : "client";
        var message = count == 0 ? $"“{party.DisplayName}” will be deleted."
            : $"“{party.DisplayName}” will be deleted. Its {(count == 1 ? "invoice stays" : count + " invoices stay")}, with its details on {(count == 1 ? "it" : "them")}.";
        if (!await _dialogs.ConfirmAsync($"Delete this {what}?", message, "Delete", danger: true)) return;
        await FlushAsync();
        await _service.DeletePartyAsync(party);
        foreach (var inv in _all)
        {
            if (inv.ClientId == party.Id && !party.IsIssuer) inv.ClientId = 0;
            if (inv.IssuerId == party.Id && party.IsIssuer) inv.IssuerId = 0;
        }
        _opening = true;
        try
        {
            if (ReferenceEquals(CurrentIssuer, party)) CurrentIssuer = null;
            if (ReferenceEquals(CurrentClient, party)) CurrentClient = null;
        }
        finally { _opening = false; }
        (party.IsIssuer ? Issuers : Clients).Remove(party);
        BuildFilters();
        RefreshList();
        _toasts.Info($"{(party.IsIssuer ? "Issuer" : "Client")} deleted");
    }

    internal static void CopyInto(InvoicePartyInfo from, InvoicePartyInfo to)
    {
        to.Name = from.Name;
        to.CompanyId = from.CompanyId;
        to.VatId = from.VatId;
        to.Address = from.Address;
        to.Person = from.Person;
        to.Email = from.Email;
        to.Phone = from.Phone;
        to.Iban = from.Iban;
        to.Bic = from.Bic;
        to.Bank = from.Bank;
    }

    // ----- invoices -----

    /// <summary>The issuer for a new invoice: the filter's, else the one of the newest invoice, else the first (asked for when there's none).</summary>
    private async Task<InvoiceParty?> IssuerForNewAsync()
    {
        if (Issuers.Count == 0)
        {
            await NewIssuer();
            if (Issuers.Count == 0) return null;
        }
        if (Filter.StartsWith("issuer:") && Issuers.FirstOrDefault(p => "issuer:" + p.Id == Filter) is { } chosen) return chosen;
        var last = _all.Where(i => i.IssuerId > 0).OrderByDescending(i => i.CreatedAt).FirstOrDefault();
        return Issuers.FirstOrDefault(p => p.Id == last?.IssuerId) ?? Issuers[0];
    }

    /// <summary>A new draft: the next number, today's date, the due date from the client's (or your) days to pay, the issuer's last look.</summary>
    [RelayCommand]
    private async Task NewInvoice(object? kind)
    {
        await FlushAsync();
        var issuer = await IssuerForNewAsync();
        if (issuer == null) return;
        var k = kind switch
        {
            InvoiceKind x => x,
            string s when Enum.TryParse<InvoiceKind>(s, true, out var x) => x,
            _ => InvoiceKind.Invoice
        };
        var client = Filter.StartsWith("client:") ? Clients.FirstOrDefault(c => "client:" + c.Id == Filter) : null;
        var invoice = Draft(issuer, client, k);
        var content = InvoiceContent.Parse(invoice.ContentJson);
        content.Lines.Add(new InvoiceLine { VatText = issuer.VatText });
        invoice.ContentJson = content.Serialize();
        await _service.AddAsync(invoice);
        _all.Add(invoice);
        RefreshList();
        await OpenAsync(invoice);
    }

    /// <summary>A draft for this issuer and client (not saved): numbered, dated, with their details, the look and the language.</summary>
    private Invoice Draft(InvoiceParty issuer, InvoiceParty? client, InvoiceKind kind)
    {
        var last = _all.Where(i => i.IssuerId == issuer.Id).OrderByDescending(i => i.CreatedAt).FirstOrDefault();
        var look = last != null ? InvoiceLook.Parse(last.LookJson) : new InvoiceLook();
        look.Mark = "original";
        look.Language = client?.Language is { Length: > 0 } cl ? cl : issuer.Language is { Length: > 0 } il ? il : last != null ? look.Language : "bg";
        var currency = client?.Currency is { Length: > 0 } cc ? cc : issuer.Currency is { Length: > 0 } ic ? ic : last?.Currency ?? "EUR";
        int days = client?.PaymentDays > 0 ? client.PaymentDays : issuer.PaymentDays;
        var content = new InvoiceContent
        {
            From = issuer.Info(), To = client?.Info() ?? new InvoicePartyInfo(), VatNote = issuer.VatNote, IssuedBy = issuer.Person,
            ReceivedBy = client?.Person ?? "", Place = issuer.Place
        };
        return new Invoice
        {
            Kind = kind, Status = InvoiceStatus.Draft, IssuerId = issuer.Id, ClientId = client?.Id ?? 0, IssuedOn = DateTime.Today, Currency = currency,
            DueOn = days > 0 && kind != InvoiceKind.CreditNote ? DateTime.Today.AddDays(days) : null,
            Number = InvoiceNumbers.Next(issuer, kind, _all), ContentJson = content.Serialize(), LookJson = look.Serialize(), ClientName = content.To.Name
        };
    }

    /// <summary>A copy as a new draft: the next number and today's date (the due date keeps its distance).</summary>
    [RelayCommand]
    private async Task Duplicate(Invoice? source) => await CopyAsync(source, null, "Copied as a new draft");

    /// <summary>A proforma's invoice: the same lines, as an invoice with the next invoice number.</summary>
    [RelayCommand]
    private async Task MakeInvoice(Invoice? source) => await CopyAsync(source, InvoiceKind.Invoice, "The invoice is ready as a draft");

    [RelayCommand]
    private async Task MakeCreditNote(Invoice? source) => await CopyAsync(source, InvoiceKind.CreditNote, "Credit note made — change the lines to what's credited");

    [RelayCommand]
    private async Task MakeDebitNote(Invoice? source) => await CopyAsync(source, InvoiceKind.DebitNote, "Debit note made — change the lines to what's added");

    private async Task CopyAsync(Invoice? source, InvoiceKind? kind, string toast)
    {
        source ??= Current;
        if (source == null) return;
        await FlushAsync();
        var issuer = Issuers.FirstOrDefault(p => p.Id == source.IssuerId) ?? await IssuerForNewAsync();
        if (issuer == null) return;
        var k = kind ?? source.Kind;
        var content = InvoiceContent.Parse(source.ContentJson);
        content.WordsBg = content.WordsEn = "";
        if (InvoiceKinds.Corrects(k) && kind != null)
        {
            content.RefNumber = source.Number.Trim();
            content.RefDate = source.IssuedOn;
            content.Reason = "";
        }
        else if (!InvoiceKinds.Corrects(k))
        {
            content.RefNumber = content.Reason = "";
            content.RefDate = null;
        }
        var look = InvoiceLook.Parse(source.LookJson);
        look.Mark = "original";
        var copy = new Invoice
        {
            Kind = k, Status = InvoiceStatus.Draft, IssuerId = source.IssuerId, ClientId = source.ClientId, IssuedOn = DateTime.Today, Currency = source.Currency,
            DueOn = source.DueOn is { } due && k != InvoiceKind.CreditNote ? DateTime.Today.AddDays(Math.Max(0, (due.Date - source.IssuedOn.Date).Days)) : null,
            CorrectsId = InvoiceKinds.Corrects(k) && kind != null ? source.Id : InvoiceKinds.Corrects(k) ? source.CorrectsId : 0,
            Number = InvoiceNumbers.Next(issuer, k, _all), ContentJson = content.Serialize(), LookJson = look.Serialize(), ClientName = source.ClientName,
            TotalText = Amounts.Write(InvoiceMath.Totals(content.Lines).Total), IsPrivate = source.IsPrivate
        };
        await _service.AddAsync(copy);
        _all.Add(copy);
        RefreshList();
        await OpenAsync(copy);
        _toasts.Success(toast);
    }

    [RelayCommand]
    private async Task Delete(Invoice? invoice)
    {
        invoice ??= Current;
        if (invoice == null) return;
        if (!invoice.IsDraft)
        {
            if (!await _dialogs.ConfirmAsync("Delete an invoice that went out?",
                    $"{invoice.Heading} was issued. Deleting it leaves a gap in your numbering — to keep the number, mark it cancelled instead (in the ⋯ menu). " +
                    "Its PDF stays in the File vault.", "Delete", danger: true)) return;
        }
        else if (_settings.Current.ConfirmDeletes && !await _dialogs.ConfirmAsync("Delete this draft?", $"{invoice.Heading} will be deleted.", "Delete", danger: true))
            return;
        if (ReferenceEquals(invoice, Current))
        {
            await FlushAsync();
            Open(null);
        }
        await _service.DeleteAsync(invoice);
        _all.Remove(invoice);
        RefreshList();
        _toasts.Show($"{invoice.Heading} deleted", ToastKind.Info, "Undo", () => _ = RestoreAsync(invoice), durationMs: 6000);
    }

    /// <summary>Undo of a delete: the same invoice again, under its own id (so the notes that correct it still point at it).</summary>
    private async Task RestoreAsync(Invoice gone)
    {
        var back = new Invoice
        {
            Id = gone.Id, Kind = gone.Kind, Status = gone.Status, IssuerId = Issuers.Any(p => p.Id == gone.IssuerId) ? gone.IssuerId : 0,
            ClientId = Clients.Any(p => p.Id == gone.ClientId) ? gone.ClientId : 0, Number = gone.Number, IssuedOn = gone.IssuedOn, SuppliedOn = gone.SuppliedOn,
            DueOn = gone.DueOn, PaidOn = gone.PaidOn, Currency = gone.Currency, ContentJson = gone.ContentJson, LookJson = gone.LookJson, ClientName = gone.ClientName,
            TotalText = gone.TotalText, CorrectsId = gone.CorrectsId, VaultFileId = gone.VaultFileId, KeptAt = gone.KeptAt, IsPrivate = gone.IsPrivate,
            CreatedAt = gone.CreatedAt, UpdatedAt = gone.UpdatedAt
        };
        try { await _service.AddAsync(back); }
        catch (Exception ex)
        {
            // its id taken after all: a new one, and the notes that corrected it follow
            App.Log("Invoice undo", ex);
            back.Id = 0;
            await _service.AddAsync(back);
            foreach (var note in _all.Where(i => i.CorrectsId == gone.Id))
            {
                note.CorrectsId = back.Id;
                await _store.SaveColumnsAsync(note, [nameof(Invoice.CorrectsId)]);
            }
        }
        _all.Add(back);
        RefreshList();
        _toasts.Success($"{back.Heading} is back");
    }

    public void Dispose()
    {
        _disposed = true;
        _saveTimer.Stop();
        _renderTimer.Stop();
        Detach();
    }
}
