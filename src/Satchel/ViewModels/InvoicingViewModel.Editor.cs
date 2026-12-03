using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>Invoicing's editor: the open invoice, its lines and totals, its look, and what can be done with it.</summary>
public sealed partial class InvoicingViewModel
{
    private bool _opening;

    [ObservableProperty] private Invoice? _current;
    [ObservableProperty] private InvoiceContent? _content;
    [ObservableProperty] private InvoiceLook? _look;
    [ObservableProperty] private InvoiceParty? _currentIssuer;
    [ObservableProperty] private InvoiceParty? _currentClient;
    /// <summary>A credit or debit note: the invoice it corrects (picked from the issuer's invoices).</summary>
    [ObservableProperty] private Invoice? _corrects;
    [ObservableProperty] private bool _isNarrow;
    [ObservableProperty] private string _numberNote = "";
    [ObservableProperty] private bool _numberTaken;
    [ObservableProperty] private string _netText = "";
    [ObservableProperty] private IReadOnlyList<InvoiceSumRow> _vatRows = [];
    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private string _wordsBgAuto = "";
    [ObservableProperty] private string _wordsEnAuto = "";

    /// <summary>Invoices a credit or debit note can correct.</summary>
    public ObservableCollection<Invoice> Correctable { get; } = [];

    /// <summary>The preview needs new content: true = reload the page, false = swap the content in.</summary>
    public event Action<bool>? PreviewChanged;
    /// <summary>The page asks to print what it shows (the view opens the printer dialog).</summary>
    public event Action? PrintRequested;
#if DEBUG
    /// <summary>Tests: what would be printed (no printer dialog opens).</summary>
    public static Action<string>? PrintCatcher { get; set; }
#endif

    public IReadOnlyList<InvoiceTemplate> Templates => InvoiceRenderer.Templates;
    public IReadOnlyList<ColorOption> Accents => InvoiceRenderer.Accents;
    public IReadOnlyList<string> CurrencyList => InvoicePartyDialogViewModel.CurrencyList;
    public IReadOnlyList<string> VatNotes => InvoicePartyDialogViewModel.VatNotes;
    public static IReadOnlyList<string> Units { get; } = ["бр.", "ч.", "ден", "мес.", "кг", "м", "услуга", "pcs", "h", "day", "month", "kg", "m", "service"];

    public bool HasCurrent => Current != null;
    public bool ShowEditor => HasCurrent && (!IsNarrow || _settings.Current.InvoicesPane != "preview");
    public bool ShowPreview => HasCurrent && (!IsNarrow || _settings.Current.InvoicesPane == "preview");
    public bool IsEditPane => _settings.Current.InvoicesPane != "preview";
    public bool IsPreviewPane => _settings.Current.InvoicesPane == "preview";
    public string EditorTitle => Current?.Heading ?? "";

    public bool IsInvoice => Current?.Kind == InvoiceKind.Invoice;
    public bool IsProforma => Current?.Kind == InvoiceKind.Proforma;
    public bool IsCreditNote => Current?.Kind == InvoiceKind.CreditNote;
    public bool IsDebitNote => Current?.Kind == InvoiceKind.DebitNote;
    public bool CorrectsOther => Current != null && InvoiceKinds.Corrects(Current.Kind);
    public bool ShowSupplied => Current != null && Current.Kind != InvoiceKind.Proforma;
    public bool ShowDue => Current != null && Current.Kind != InvoiceKind.CreditNote;
    public bool CanIssue => Current?.IsDraft == true;
    public bool CanMarkPaid => Current?.IsUnpaid == true;
    public bool IsPaid => Current?.Status == InvoiceStatus.Paid;
    public bool CanCancel => Current is { IsDraft: false, IsCancelled: false };
    public bool CanReopen => Current is { IsDraft: false };
    public bool IsKept => Current?.VaultFileId > 0;
    public string KeptText => Current is not { VaultFileId: > 0 } inv ? "Not in the File vault yet"
        : inv.IsChangedSinceKept ? "Changed since it was kept in the File vault" : inv.KeptAt is { } at ? "In the File vault · kept " + Format.Relative(at) : "In the File vault";
    /// <summary>The issuer's or the client's card says something else than the invoice (it went out before they changed).</summary>
    public bool DetailsDiffer => Content != null && ((CurrentIssuer != null && !CurrentIssuer.Info().SameAs(Content.From)) ||
                                                     (CurrentClient != null && !CurrentClient.Info().SameAs(Content.To)));
    public string NextNumber => Current != null && CurrentIssuer != null ? InvoiceNumbers.Next(CurrentIssuer, Current.Kind, _all, Current) : "";
    public bool CanUseNext => Current is { IsDraft: true } inv && NextNumber.Length > 0 && !string.Equals(inv.Number.Trim(), NextNumber, StringComparison.OrdinalIgnoreCase);

    public bool IsBank => Content?.Payment is null or "bank";
    public bool IsCash => Content?.Payment == "cash";
    public bool IsCard => Content?.Payment == "card";
    public bool IsOtherPayment => Content?.Payment == "other";
    public bool IsBulgarian => Look?.Language == "bg";
    public bool IsEnglish => Look?.Language == "en";
    public bool IsBoth => Look?.Language == "both";
    public bool IsOriginal => Look?.Mark == "original";
    public bool IsCopy => Look?.Mark == "copy";
    public bool IsNoMark => Look != null && Look.Mark is not ("original" or "copy");
    public bool ShowWordsBg => Look != null && Look.Language != "en";
    public bool ShowWordsEn => Look != null && Look.Language != "bg";
    public bool HasZeroVat => Content?.Lines.Any(l => !l.IsEmpty && l.VatRate == 0) == true;
    public string PaperText => Look?.Paper == "Letter" ? "US Letter" : "A4";
    /// <summary>The width of a page on screen, in WPF pixels (A4 = 210 mm).</summary>
    public double PageWidthPx => (Look?.Paper == "Letter" ? 215.9 : 210) / 25.4 * 96;

    // The date boxes want DateTime? (an invoice always has a date of issue).
    public DateTime? IssuedOn
    {
        get => Current?.IssuedOn;
        set { if (Current != null && value is { } d && d.Date != Current.IssuedOn) Current.IssuedOn = d.Date; }
    }

    public DateTime? SuppliedOn
    {
        get => Current?.SuppliedOn;
        set { if (Current != null && value?.Date != Current.SuppliedOn) Current.SuppliedOn = value?.Date; }
    }

    public DateTime? DueOn
    {
        get => Current?.DueOn;
        set { if (Current != null && value?.Date != Current.DueOn) Current.DueOn = value?.Date; }
    }

    public DateTime? PaidOn
    {
        get => Current?.PaidOn;
        set
        {
            if (Current is not { Status: InvoiceStatus.Paid } inv || value is not { } d || d.Date == inv.PaidOn) return;
            inv.PaidOn = d.Date;
            _ = SaveStatusAsync(inv);
        }
    }

    public DateTime? RefDate
    {
        get => Content?.RefDate;
        set { if (Content != null && value?.Date != Content.RefDate) Content.RefDate = value?.Date; }
    }

    // ----- opening and closing -----

    [RelayCommand]
    private async Task OpenInvoice(Invoice? invoice)
    {
        if (invoice != null) await OpenAsync(invoice);
    }

    private async Task OpenAsync(Invoice? invoice)
    {
        if (ReferenceEquals(invoice, Current)) return;
        await FlushAsync();
        Open(invoice);
    }

    private void Open(Invoice? invoice)
    {
        Detach();
        _opening = true;
        try
        {
            Current = invoice;
            Content = invoice == null ? null : InvoiceContent.Parse(invoice.ContentJson);
            Look = invoice == null ? null : InvoiceLook.Parse(invoice.LookJson);
            CurrentIssuer = invoice == null ? null : Issuers.FirstOrDefault(p => p.Id == invoice.IssuerId);
            CurrentClient = invoice == null ? null : Clients.FirstOrDefault(p => p.Id == invoice.ClientId);
            FillCorrectable();
            Corrects = invoice is { CorrectsId: > 0 } ? Correctable.FirstOrDefault(i => i.Id == invoice.CorrectsId) : null;
        }
        finally { _opening = false; }
        _dirty = false;
        Attach();
        UpdateTotals();
        UpdateNumberNote();
        RaiseEditor();
        RaiseLists();
        PreviewChanged?.Invoke(true);
    }

    [RelayCommand] private Task Back() => CloseAsync();

    private async Task CloseAsync()
    {
        if (Current == null) return;
        await FlushAsync();
        Open(null);
        RefreshList();
    }

    private void FillCorrectable()
    {
        Correctable.Clear();
        if (Current is not { } inv || !InvoiceKinds.Corrects(inv.Kind)) return;
        foreach (var i in _all.Where(i => i.Kind == InvoiceKind.Invoice && !i.IsDraft && !i.IsCancelled && !ReferenceEquals(i, inv) &&
                                          (inv.IssuerId == 0 || i.IssuerId == inv.IssuerId)).OrderByDescending(i => i.IssuedOn).ThenByDescending(i => i.Number))
            Correctable.Add(i);
    }

    partial void OnCurrentIssuerChanged(InvoiceParty? value)
    {
        if (_opening || Current is not { } inv || Content is not { } c || value == null) return;
        inv.IssuerId = value.Id;
        var oldPerson = c.From.Person;
        CopyInto(value.Info(), c.From);
        if (c.IssuedBy.Trim().Length == 0 || c.IssuedBy == oldPerson) c.IssuedBy = value.Person;
        if (c.Place.Trim().Length == 0) c.Place = value.Place;
        if (inv.IsDraft) inv.Number = InvoiceNumbers.Next(value, inv.Kind, _all, inv);
        FillCorrectable();
        UpdateNumberNote();
        Changed(render: true);
        RaiseEditor();
    }

    partial void OnCurrentClientChanged(InvoiceParty? value)
    {
        if (_opening || Current is not { } inv || Content is not { } c || value == null) return;
        inv.ClientId = value.Id;
        var oldPerson = c.To.Person;
        CopyInto(value.Info(), c.To);
        if (c.ReceivedBy.Trim().Length == 0 || c.ReceivedBy == oldPerson) c.ReceivedBy = value.Person;
        if (inv.IsDraft)
        {
            if (value.Language.Length > 0 && Look != null) Look.Language = value.Language;
            if (value.Currency.Length > 0) inv.Currency = value.Currency;
            if (value.PaymentDays > 0 && inv.Kind != InvoiceKind.CreditNote) inv.DueOn = inv.IssuedOn.AddDays(value.PaymentDays);
        }
        inv.ClientName = c.To.Name;
        Changed(render: true);
        RaiseEditor();
    }

    partial void OnCorrectsChanged(Invoice? value)
    {
        if (_opening || Current is not { } inv || Content is not { } c || value == null) return;
        inv.CorrectsId = value.Id;
        c.RefNumber = value.Number.Trim();
        c.RefDate = value.IssuedOn;
        if (CurrentClient == null && Clients.FirstOrDefault(p => p.Id == value.ClientId) is { } client) CurrentClient = client;
        RaiseEditor();
    }

    partial void OnIsNarrowChanged(bool value) => RaisePanes();

    partial void OnCurrentChanged(Invoice? value) => RaiseLists();

    private void RaisePanes()
    {
        OnPropertyChanged(nameof(ShowEditor));
        OnPropertyChanged(nameof(ShowPreview));
        OnPropertyChanged(nameof(IsEditPane));
        OnPropertyChanged(nameof(IsPreviewPane));
    }

    [RelayCommand]
    private void SetPane(string? pane)
    {
        _settings.Current.InvoicesPane = pane == "preview" ? "preview" : "edit";
        RaisePanes();
        if (ShowPreview) PreviewChanged?.Invoke(true);
    }

    // ----- watching for edits -----

    private void Attach()
    {
        if (Current != null) Current.PropertyChanged += OnInvoiceChanged;
        if (Content != null)
        {
            Content.PropertyChanged += OnContentChanged;
            Content.From.PropertyChanged += OnContentChanged;
            Content.To.PropertyChanged += OnContentChanged;
            Content.Lines.CollectionChanged += OnLinesChanged;
            foreach (var l in Content.Lines) l.PropertyChanged += OnLineChanged;
        }
        if (Look != null) Look.PropertyChanged += OnLookChanged;
    }

    private void Detach()
    {
        if (Current != null) Current.PropertyChanged -= OnInvoiceChanged;
        if (Content != null)
        {
            Content.PropertyChanged -= OnContentChanged;
            Content.From.PropertyChanged -= OnContentChanged;
            Content.To.PropertyChanged -= OnContentChanged;
            Content.Lines.CollectionChanged -= OnLinesChanged;
            foreach (var l in Content.Lines) l.PropertyChanged -= OnLineChanged;
        }
        if (Look != null) Look.PropertyChanged -= OnLookChanged;
    }

    private static readonly HashSet<string> Printed =
    [
        nameof(Invoice.Kind), nameof(Invoice.Number), nameof(Invoice.IssuedOn), nameof(Invoice.SuppliedOn), nameof(Invoice.DueOn), nameof(Invoice.Currency),
        nameof(Invoice.IssuerId), nameof(Invoice.ClientId), nameof(Invoice.CorrectsId)
    ];

    private void OnInvoiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Invoice.Status) or nameof(Invoice.PaidOn):
                // Saved on its own (it isn't the page): only a cancellation shows on it.
                RaiseEditor();
                Changed(render: true, save: false);
                return;
            case nameof(Invoice.UpdatedAt) or nameof(Invoice.KeptAt) or nameof(Invoice.VaultFileId) or nameof(Invoice.IsChangedSinceKept):
                OnPropertyChanged(nameof(KeptText));
                OnPropertyChanged(nameof(IsKept));
                return;
            case { } name when Printed.Contains(name):
                if (name is nameof(Invoice.Number) or nameof(Invoice.Kind) or nameof(Invoice.IssuerId)) UpdateNumberNote();
                if (name == nameof(Invoice.Currency)) UpdateTotals();
                RaiseEditor();
                Changed(render: true);
                return;
        }
    }

    private void OnContentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(InvoicePartyInfo.IsEmpty)) return;
        if (e.PropertyName is nameof(InvoiceContent.Payment) or nameof(InvoiceContent.RefDate)) RaiseEditor();
        if (ReferenceEquals(sender, Content?.To) && e.PropertyName == nameof(InvoicePartyInfo.Name) && Current != null) Current.ClientName = Content!.To.Name;
        if (sender is InvoicePartyInfo) OnPropertyChanged(nameof(DetailsDiffer));
        Changed(render: true);
    }

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null) foreach (InvoiceLine l in e.OldItems) l.PropertyChanged -= OnLineChanged;
        if (e.NewItems != null) foreach (InvoiceLine l in e.NewItems) l.PropertyChanged += OnLineChanged;
        UpdateTotals();
        Changed(render: true);
    }

    private void OnLineChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(InvoiceLine.Net) or nameof(InvoiceLine.NetText)) return;
        UpdateTotals();
        Changed(render: true);
    }

    private void OnLookChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InvoiceLook.CentsInWords)) UpdateTotals();
        RaiseEditor();
        Changed(render: true, structure: e.PropertyName == nameof(InvoiceLook.Paper));
    }

    private void Changed(bool render, bool structure = false, bool save = true)
    {
        if (Current == null) return;
        if (save)
        {
            _dirty = true;
            _saveTimer.Stop();
            _saveTimer.Start();
        }
        if (structure) _structureChanged = true;
        if (!render) return;
        _renderTimer.Stop();
        _renderTimer.Start();
    }

    public override async Task FlushAsync()
    {
        _saveTimer.Stop();
        if (!_dirty || Current is not { } inv || Content is not { } content || Look is not { } look) return;
        _dirty = false;
        inv.ContentJson = content.Serialize();
        inv.LookJson = look.Serialize();
        inv.ClientName = content.To.Name.Trim();
        inv.TotalText = Amounts.Write(InvoiceMath.Totals(content.Lines).Total);
        inv.Touch();
        await _service.SaveAsync(inv);
        RefreshList(); // the side panel's counts (a new due date can make it overdue)
    }

    private void UpdateTotals()
    {
        if (Current is not { } inv || Content is not { } content)
        {
            NetText = TotalText = WordsBgAuto = WordsEnAuto = "";
            VatRows = [];
            return;
        }
        var t = InvoiceMath.Totals(content.Lines);
        var currency = inv.Currency;
        NetText = Amounts.Exact(t.Net, currency);
        VatRows = t.Groups.Count == 0
            ? [new InvoiceSumRow("VAT", Amounts.Exact(0, currency))]
            : t.Groups.Select(g => new InvoiceSumRow(t.Groups.Count > 1 ? $"VAT {InvoiceMath.RateText(g.Rate)} % on {Amounts.Exact(g.Base, currency)}" : $"VAT {InvoiceMath.RateText(g.Rate)} %",
                Amounts.Exact(g.Vat, currency))).ToList();
        TotalText = Amounts.Exact(t.Total, currency);
        var cents = Look?.CentsInWords ?? true;
        WordsBgAuto = AmountWords.Bulgarian(Math.Abs(t.Total), currency, cents);
        WordsEnAuto = AmountWords.English(Math.Abs(t.Total), currency, cents);
        OnPropertyChanged(nameof(HasZeroVat));
    }

    private void UpdateNumberNote()
    {
        if (Current is not { } inv || CurrentIssuer is not { } issuer)
        {
            NumberTaken = false;
            NumberNote = "";
            return;
        }
        NumberTaken = InvoiceNumbers.IsTaken(issuer, inv, _all);
        if (NumberTaken) NumberNote = $"Another {(InvoiceNumbers.OwnRow(inv.Kind) ? "proforma" : "invoice or note")} of {issuer.DisplayName} has this number.";
        else
        {
            var (count, first) = InvoiceNumbers.Gaps(issuer, inv.Kind, _all);
            NumberNote = count == 0 ? "" : $"Missing from your numbers: {string.Join(", ", first)}{(count > first.Count ? $" and {count - first.Count} more" : "")}";
        }
        OnPropertyChanged(nameof(NextNumber));
        OnPropertyChanged(nameof(CanUseNext));
    }

    private void RaiseEditor()
    {
        foreach (var name in new[]
                 {
                     nameof(HasCurrent), nameof(ShowEditor), nameof(ShowPreview), nameof(EditorTitle), nameof(IssuedOn), nameof(SuppliedOn), nameof(DueOn), nameof(PaidOn),
                     nameof(RefDate), nameof(IsInvoice), nameof(IsProforma), nameof(IsCreditNote), nameof(IsDebitNote), nameof(CorrectsOther), nameof(ShowSupplied),
                     nameof(ShowDue), nameof(CanIssue), nameof(CanMarkPaid), nameof(IsPaid), nameof(CanCancel), nameof(CanReopen), nameof(IsKept), nameof(KeptText),
                     nameof(DetailsDiffer), nameof(NextNumber), nameof(CanUseNext), nameof(IsBank), nameof(IsCash), nameof(IsCard), nameof(IsOtherPayment),
                     nameof(IsBulgarian), nameof(IsEnglish), nameof(IsBoth), nameof(IsOriginal), nameof(IsCopy), nameof(IsNoMark), nameof(ShowWordsBg),
                     nameof(ShowWordsEn), nameof(HasZeroVat), nameof(PaperText), nameof(PageWidthPx)
                 })
            OnPropertyChanged(name);
    }

    // ----- the preview -----

    public string PreviewPage() => Current != null && Content != null && Look != null ? InvoiceRenderer.Page(Current, Content, Look, CurrentIssuer?.Logo) : "";
    public string PreviewCss() => Look != null ? InvoiceRenderer.Css(Look) : "";
    public string PreviewBody() => Current != null && Content != null && Look != null ? InvoiceRenderer.Body(Current, Content, Look, CurrentIssuer?.Logo) : "";

    // ----- the head: kind, number, dates -----

    [RelayCommand]
    private void SetKind(string? key)
    {
        if (Current is not { } inv || !Enum.TryParse<InvoiceKind>(key, true, out var kind) || kind == inv.Kind) return;
        bool otherRow = !InvoiceNumbers.SameRow(inv.Kind, kind);
        inv.Kind = kind;
        if (inv.IsDraft && otherRow && CurrentIssuer != null) inv.Number = InvoiceNumbers.Next(CurrentIssuer, kind, _all, inv);
        if (kind == InvoiceKind.CreditNote) inv.DueOn = null;
        FillCorrectable();
        RaiseEditor();
    }

    [RelayCommand]
    private void UseNextNumber()
    {
        if (Current != null && CurrentIssuer != null) Current.Number = InvoiceNumbers.Next(CurrentIssuer, Current.Kind, _all, Current);
    }

    [RelayCommand]
    private void SetDueDays(string? days)
    {
        if (Current != null && int.TryParse(days, out var d)) Current.DueOn = Current.IssuedOn.AddDays(d);
    }

    /// <summary>An invoice that went out keeps the details it was made with; this takes the cards' new ones.</summary>
    [RelayCommand]
    private void UseNewDetails()
    {
        if (Content == null) return;
        if (CurrentIssuer != null) CopyInto(CurrentIssuer.Info(), Content.From);
        if (CurrentClient != null) CopyInto(CurrentClient.Info(), Content.To);
        OnPropertyChanged(nameof(DetailsDiffer));
    }

    [RelayCommand] private Task EditIssuer() => CurrentIssuer is { } p ? EditParty(p) : NewIssuer();
    [RelayCommand] private Task EditClient() => CurrentClient is { } p ? EditParty(p) : NewClient();

    // ----- lines -----

    [RelayCommand]
    private void AddLine()
    {
        if (Content == null) return;
        var last = Content.Lines.LastOrDefault();
        Content.Lines.Add(new InvoiceLine { VatText = last?.VatText ?? CurrentIssuer?.VatText ?? "20", Unit = last?.Unit ?? "" });
    }

    [RelayCommand]
    private void RemoveLine(InvoiceLine? line)
    {
        if (line != null) Content?.Lines.Remove(line);
    }

    [RelayCommand]
    private void CopyLine(InvoiceLine? line)
    {
        if (line == null || Content == null) return;
        Content.Lines.Insert(Content.Lines.IndexOf(line) + 1, line.Clone());
    }

    [RelayCommand] private void MoveLineUp(InvoiceLine? line) => MoveLine(line, -1);
    [RelayCommand] private void MoveLineDown(InvoiceLine? line) => MoveLine(line, 1);

    private void MoveLine(InvoiceLine? line, int delta)
    {
        if (line == null || Content == null) return;
        int i = Content.Lines.IndexOf(line), j = i + delta;
        if (i < 0 || j < 0 || j >= Content.Lines.Count) return;
        Content.Lines.Move(i, j);
    }

    // ----- payment and look -----

    [RelayCommand]
    private void SetPayment(string? key)
    {
        if (Content != null && key is "bank" or "cash" or "card" or "other") Content.Payment = key;
    }

    [RelayCommand] private void SetTemplate(string? key) { if (Look != null && key != null) Look.Template = key; }
    [RelayCommand] private void SetAccent(string? key) { if (Look != null && key != null) Look.Accent = key; }
    [RelayCommand] private void SetFont(string? font) { if (Look != null && font != null) Look.Font = font; }
    [RelayCommand] private void SetPaper(string? paper) { if (Look != null && paper != null) Look.Paper = paper; }
    [RelayCommand] private void SetLanguage(string? language) { if (Look != null && language is "en" or "bg" or "both") Look.Language = language; }
    [RelayCommand] private void SetMark(string? mark) { if (Look != null) Look.Mark = mark is "original" or "copy" ? mark : ""; }

    // ----- status -----

    /// <summary>The draft goes out: it's marked issued and its PDF is kept in the File vault.</summary>
    [RelayCommand]
    private async Task Issue()
    {
        if (Current is not { IsDraft: true } inv || Content is not { } content) return;
        if (inv.Number.Trim().Length == 0)
        {
            _toasts.Warning("Give it a number first (Use the next number fills it in)");
            return;
        }
        if (NumberTaken)
        {
            _toasts.Warning("Another invoice has this number — change it first");
            return;
        }
        if (!content.Printed.Any() && !await _dialogs.ConfirmAsync("Issue it with nothing on it?", "The invoice has no lines yet.", "Issue it")) return;
        await FlushAsync();
        inv.Status = InvoiceStatus.Issued;
        await SaveStatusAsync(inv);
        await KeepCoreAsync($"{inv.Heading} issued and kept in the File vault");
    }

    [RelayCommand]
    private async Task MarkPaid(Invoice? invoice)
    {
        invoice ??= Current;
        if (invoice is not { IsUnpaid: true } inv) return;
        inv.Status = InvoiceStatus.Paid;
        inv.PaidOn = DateTime.Today;
        await SaveStatusAsync(inv);
        _toasts.Show($"{inv.Heading} paid", ToastKind.Success, "Undo", () =>
        {
            inv.Status = InvoiceStatus.Issued;
            inv.PaidOn = null;
            _ = SaveStatusAsync(inv);
        });
    }

    [RelayCommand]
    private async Task MarkUnpaid(Invoice? invoice)
    {
        invoice ??= Current;
        if (invoice is not { Status: InvoiceStatus.Paid } inv) return;
        inv.Status = InvoiceStatus.Issued;
        inv.PaidOn = null;
        await SaveStatusAsync(inv);
    }

    /// <summary>Back to a draft (to put a mistake right before it goes out again).</summary>
    [RelayCommand]
    private async Task Reopen(Invoice? invoice)
    {
        invoice ??= Current;
        if (invoice is not { IsDraft: false } inv) return;
        inv.Status = InvoiceStatus.Draft;
        inv.PaidOn = null;
        await SaveStatusAsync(inv);
    }

    /// <summary>Cancelled keeps its number and its place in the list; the File vault gets the copy with the mark.</summary>
    [RelayCommand]
    private async Task CancelInvoice(Invoice? invoice)
    {
        invoice ??= Current;
        if (invoice is not { IsDraft: false, IsCancelled: false } inv) return;
        if (!await _dialogs.ConfirmAsync($"Cancel {inv.Heading}?", "It keeps its number and stays in the list, marked cancelled." +
                (inv.VaultFileId > 0 ? " The File vault gets the cancelled copy as a new version." : ""), "Cancel it", danger: true, cancelText: "Keep it"))
            return;
        await FlushAsync();
        inv.Status = InvoiceStatus.Cancelled;
        inv.PaidOn = null;
        await SaveStatusAsync(inv);
        if (inv.VaultFileId == 0) return;
        if (ReferenceEquals(inv, Current)) await KeepCoreAsync($"{inv.Heading} cancelled — the File vault has the cancelled copy");
        else
        {
            try
            {
                await _service.KeepAsync(inv, InvoiceContent.Parse(inv.ContentJson), InvoiceLook.Parse(inv.LookJson), Issuers.FirstOrDefault(p => p.Id == inv.IssuerId)?.Logo,
                    PrivateCopy(inv));
            }
            catch (Exception ex) { _toasts.Error("The cancelled copy couldn't be kept in the File vault: " + ex.Message); }
        }
    }

    /// <summary>A status change is saved on its own (the page itself didn't change, so it isn't "changed since it was kept").</summary>
    private async Task SaveStatusAsync(Invoice inv)
    {
        await _store.SaveColumnsAsync(inv, [nameof(Invoice.Status), nameof(Invoice.PaidOn)]);
        RaiseEditor();
        RefreshList();
    }

    private bool PrivateCopy(Invoice inv) =>
        inv.IsPrivate || Clients.FirstOrDefault(p => p.Id == inv.ClientId)?.IsPrivate == true || Issuers.FirstOrDefault(p => p.Id == inv.IssuerId)?.IsPrivate == true;

    // ----- print, PDF, File vault -----

    [RelayCommand]
    private async Task KeepInVault() => await KeepCoreAsync("Kept in the File vault");

    private async Task<VaultFile?> KeepCoreAsync(string done)
    {
        if (Current is not { } inv || Content is not { } content || Look is not { } look) return null;
        await FlushAsync();
        IsLoading = true;
        try
        {
            var file = await _service.KeepAsync(inv, content, look, CurrentIssuer?.Logo, PrivateCopy(inv));
            RaiseEditor();
            _toasts.Show(done + (file.Version > 1 ? $" (version {file.Version})" : ""), ToastKind.Success, "Open it",
                () => _nav.NavigateTo("Files", new VaultTarget(file.Id, true)));
            return file;
        }
        catch (Exception ex)
        {
            _toasts.Error("It couldn't be kept in the File vault: " + ex.Message);
            return null;
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private void OpenInVault()
    {
        if (Current is { VaultFileId: > 0 } inv) _nav.NavigateTo("Files", new VaultTarget(inv.VaultFileId, true));
    }

    [RelayCommand]
    private async Task SavePdf()
    {
        if (Current is not { } inv || Content is not { } content || Look is not { } look) return;
        await FlushAsync();
        var dialog = new SaveFileDialog { Title = "Save the invoice as a PDF", FileName = InvoiceService.FileName(inv, content), Filter = "PDF|*.pdf" };
        if (dialog.ShowDialog() != true) return;
        IsLoading = true;
        try
        {
            if (await HtmlPdf.SaveAsync(InvoiceRenderer.Page(inv, content, look, CurrentIssuer?.Logo, forPrint: true), dialog.FileName, look.Paper))
                _toasts.Show($"Saved {Path.GetFileName(dialog.FileName)}", ToastKind.Success, "Open it", () => UiCommands.OpenFile(dialog.FileName));
            else _toasts.Error("The PDF couldn't be made");
        }
        catch (Exception ex) { _toasts.Error("The PDF couldn't be made: " + ex.Message); }
        finally { IsLoading = false; }
    }

    /// <summary>Writes the PDF without asking where (tests).</summary>
    public async Task<bool> ExportPdfToAsync(string path)
    {
        if (Current is not { } inv || Content is not { } content || Look is not { } look) return false;
        await FlushAsync();
        return await HtmlPdf.SaveAsync(InvoiceRenderer.Page(inv, content, look, CurrentIssuer?.Logo, forPrint: true), path, look.Paper);
    }

    [RelayCommand]
    private async Task Print()
    {
        if (Current is not { } inv || Content is not { } content || Look is not { } look) return;
        await FlushAsync();
#if DEBUG
        if (PrintCatcher is { } catcher)
        {
            catcher(InvoiceRenderer.Page(inv, content, look, CurrentIssuer?.Logo, forPrint: true));
            return;
        }
#endif
        PrintRequested?.Invoke();
    }
}
