#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 Invoicing, parts of <c>--debug-v200-test</c> (<c>--debug-v200-only Words,Ids,Sums,Invoice</c>): the amount in words in
/// English and Bulgarian, ЕИК / ЕГН / IBAN checks, sums and numbering, then the tab itself — your details and clients, invoices
/// with their sums and words, the page, PDF and print (caught: no printer dialog), issuing into the File vault, paid, overdue,
/// proformas, credit notes, numbers taken and missing, delete and undo, cancelling, search, private clients and the pictures.
/// Made-up names only.
/// </summary>
internal static partial class DebugAutomation
{
    private static void Same200(StringBuilder log, string got, string want, string what) =>
        Check(log, got == want, $"{what}: “{got}”{(got == want ? "" : $" — want “{want}”")}");

    private static async Task Confirm200()
    {
        if (await Dialog1411<ConfirmDialogViewModel>() is { } c) c.ConfirmCommand.Execute(null);
    }

    private static ToastViewModel? Undo200() => Svc<ToastService>().Toasts.LastOrDefault(t => t.ActionText == "Undo" && !t.IsClosing);

    // ===== the amount in words =====

    private static void Words200(StringBuilder log)
    {
        void En(decimal amount, string currency, string want, bool cents = true) =>
            Same200(log, AmountWords.English(amount, currency, cents), want, $"{amount} {currency}{(cents ? "" : " (cents in figures)")}");
        void Bg(decimal amount, string currency, string want, bool cents = true) =>
            Same200(log, AmountWords.Bulgarian(amount, currency, cents), want, $"{amount} {currency}{(cents ? "" : " (cents in figures)")}");

        En(0m, "EUR", "Zero euros");
        En(1m, "EUR", "One euro");
        En(1.01m, "EUR", "One euro and one cent");
        En(2.5m, "EUR", "Two euros and fifty cents");
        En(105m, "EUR", "One hundred and five euros");
        En(1005m, "EUR", "One thousand and five euros");
        En(1105m, "EUR", "One thousand one hundred and five euros");
        En(21.3m, "EUR", "Twenty-one euros and thirty cents");
        En(2_000_050m, "EUR", "Two million and fifty euros");
        En(1_234_567_891.25m, "BGN",
            "One billion two hundred and thirty-four million five hundred and sixty-seven thousand eight hundred and ninety-one leva and twenty-five stotinki");
        En(1.01m, "BGN", "One lev and one stotinka");
        En(2.05m, "GBP", "Two pounds and five pence");
        En(1.01m, "GBP", "One pound and one penny");
        En(1m, "USD", "One US dollar");
        En(3.99m, "CHF", "Three Swiss francs and ninety-nine centimes");
        En(12.5m, "RON", "Twelve RON and 50/100");
        En(123.45m, "EUR", "One hundred and twenty-three euros and 45 cents", cents: false);
        En(7m, "EUR", "Seven euros and 00 cents", cents: false);
        En(2.675m, "EUR", "Two euros and sixty-eight cents");
        En(-50m, "EUR", "Fifty euros");

        Bg(0m, "EUR", "Нула евро");
        Bg(1m, "EUR", "Едно евро");
        Bg(2m, "EUR", "Две евро");
        Bg(21m, "EUR", "Двадесет и едно евро");
        Bg(1.01m, "EUR", "Едно евро и един цент");
        Bg(123.45m, "EUR", "Сто двадесет и три евро и четиридесет и пет цента");
        Bg(1m, "BGN", "Един лев");
        Bg(2m, "BGN", "Два лева");
        Bg(21m, "BGN", "Двадесет и един лева");
        Bg(0.01m, "BGN", "Нула лева и една стотинка");
        Bg(0.02m, "BGN", "Нула лева и две стотинки");
        Bg(101m, "BGN", "Сто и един лева");
        Bg(110m, "BGN", "Сто и десет лева");
        Bg(1000m, "BGN", "Хиляда лева");
        Bg(1001m, "BGN", "Хиляда и един лева");
        Bg(1100m, "BGN", "Хиляда и сто лева");
        Bg(1120m, "BGN", "Хиляда сто и двадесет лева");
        Bg(2000m, "BGN", "Две хиляди лева");
        Bg(21_000m, "EUR", "Двадесет и една хиляди евро");
        Bg(1_000_000m, "EUR", "Един милион евро");
        Bg(2_005_000m, "BGN", "Два милиона и пет хиляди лева");
        Bg(1_234_567_891.25m, "BGN",
            "Един милиард двеста тридесет и четири милиона петстотин шестдесет и седем хиляди осемстотин деветдесет и един лева и двадесет и пет стотинки");
        Bg(1m, "GBP", "Една британска лира");
        Bg(2m, "GBP", "Две британски лири");
        Bg(1m, "USD", "Един щатски долар");
        Bg(2.21m, "USD", "Два щатски долара и двадесет и един цента");
        Bg(5.01m, "BGN", "Пет лева и 01 стотинка", cents: false);
        Bg(12.5m, "RON", "Дванадесет RON и 50/100");
        Same200(log, AmountWords.For("bg", 5m, "EUR"), "Пет евро", "For(\"bg\") is Bulgarian");
        Same200(log, AmountWords.For("en", 5m, "EUR"), "Five euros", "For(\"en\") is English");
    }

    // ===== ЕИК, ЕГН, IBAN =====

    private static void Ids200(StringBuilder log)
    {
        void Id(string id, bool? want, string what) => Check(log, BgIds.Check(id) == want, $"{what}: {id} → {BgIds.Check(id)?.ToString() ?? "not checked"}");
        Id("123456786", true, "a ЕИК with the right check digit");
        Id("123456787", false, "a ЕИК with a wrong one");
        Id("111111113", true, "another right one");
        Id("000000305", true, "a ЕИК whose first sum leaves 10 (the second pass)");
        Id("BG 123 456 786", true, "a VAT number: BG and spaces");
        Id("1234567860001", true, "a 13-digit ЕИК (a branch)");
        Id("1234567860002", false, "a 13-digit one with a wrong last digit");
        Id("7501020018", true, "an ЕГН");
        Id("7501020017", false, "an ЕГН with a wrong check digit");
        Id("12345", null, "too short: not checked");
        Id("DE123456789", null, "a German VAT number: not checked");
        void Iban(string iban, bool? want, string what) => Check(log, IbanCheck.Check(iban) == want, $"{what}: {iban} → {IbanCheck.Check(iban)?.ToString() ?? "not checked"}");
        Iban("BG80 BNBG 9661 1020 3456 78", true, "a Bulgarian IBAN");
        Iban("bg80bnbg96611020345678", true, "the same in small letters, without spaces");
        Iban("GB82 WEST 1234 5698 7654 32", true, "a British one");
        Iban("GB82 WEST 1234 5698 7654 33", false, "a typo in it");
        Iban("12", null, "too short: not checked");
    }

    // ===== sums and numbers =====

    private static void Sums200(StringBuilder log)
    {
        static InvoiceLine L(string qty, string price, string vat, string discount = "", string what = "x") =>
            new() { Description = what, QuantityText = qty, PriceText = price, VatText = vat, DiscountText = discount };
        var t = InvoiceMath.Totals([L("3", "19.99", "20"), L("1", "100", "20", "10"), L("2,5", "8", "9"), L("1", "50", "0"), new InvoiceLine { Description = "", PriceText = "" }]);
        Check(log, t.Net == 219.97m && t.Vat == 31.79m && t.Total == 251.76m, $"sums: {t.Net} + {t.Vat} = {t.Total} (a 10 % discount, 2,5 with a comma, an empty line left out)");
        Check(log, t.Groups.Count == 3 && t.Groups[0] is { Rate: 20, Base: 149.97m, Vat: 29.99m } && t.Groups[1] is { Rate: 9, Base: 20m, Vat: 1.80m } && t.Groups[2] is { Rate: 0, Base: 50m, Vat: 0m },
            "VAT by rate, the highest first: 20 %, 9 %, 0 %");
        Check(log, t.HasDiscount, "a discount is noticed (the page gets its column)");
        var thirds = InvoiceMath.Totals([L("1", "0.125", "20"), L("1", "0.125", "20"), L("1", "0.125", "20")]);
        Check(log, thirds.Net == 0.39m && thirds.Vat == 0.08m, $"each line rounds to cents (0.13), the VAT is worked out once on their sum: {thirds.Net} → {thirds.Vat} (not 0.09)");

        var me = new InvoiceParty { Id = 9001, Role = InvoicePartyRole.Issuer, NumberDigits = 10, NumberStart = 1, ProformaPrefix = "PF" };
        static Invoice I(InvoiceKind kind, string number, int issuer = 9001) => new() { Kind = kind, Number = number, IssuerId = issuer };
        var list = new List<Invoice>
        {
            I(InvoiceKind.Invoice, "0000000001"), I(InvoiceKind.Invoice, "0000000002"), I(InvoiceKind.CreditNote, "0000000005"), I(InvoiceKind.DebitNote, "0000000006"),
            I(InvoiceKind.Proforma, "PF0000000001"), I(InvoiceKind.Invoice, "0000000040", issuer: 9002)
        };
        Same200(log, InvoiceNumbers.Next(me, InvoiceKind.Invoice, list), "0000000007", "the next invoice (credit and debit notes count on the same row; another issuer's don't)");
        Same200(log, InvoiceNumbers.Next(me, InvoiceKind.CreditNote, list), "0000000007", "the next credit note: the same row");
        Same200(log, InvoiceNumbers.Next(me, InvoiceKind.Proforma, list), "PF0000000002", "proformas count on their own");
        var (count, first) = InvoiceNumbers.Gaps(me, InvoiceKind.Invoice, list);
        Check(log, count == 2 && first.SequenceEqual(["0000000003", "0000000004"]), $"missing numbers: {count} ({string.Join(", ", first)})");
        var dup = I(InvoiceKind.Invoice, "0000000002");
        list.Add(dup);
        Check(log, InvoiceNumbers.IsTaken(me, dup, list), "a second 0000000002 is taken");
        Check(log, !InvoiceNumbers.IsTaken(me, I(InvoiceKind.Invoice, "0000000040"), list), "another issuer's 0000000040 isn't");
        Check(log, !InvoiceNumbers.IsTaken(me, I(InvoiceKind.Proforma, "0000000002"), list), "a proforma 0000000002 isn't (its own row)");
        me.NumberStart = 1001;
        Same200(log, InvoiceNumbers.Next(me, InvoiceKind.Invoice, []), "0000001001", "the first number when you start at 1001");
        Same200(log, InvoiceNumbers.Next(me, InvoiceKind.Invoice, list), "0000001001", "never below the start");
        me.NumberStart = 1;
        me.NumberPrefix = "INV-";
        me.NumberDigits = 4;
        Same200(log, InvoiceNumbers.Format(me, InvoiceKind.Invoice, 42), "INV-0042", "a prefix and 4 digits");
        Check(log, InvoiceNumbers.ValueOf("INV-0042", "INV-") == 42 && InvoiceNumbers.ValueOf("0042", "INV-") == null && InvoiceNumbers.ValueOf("INV-42a", "INV-") == null,
            "numbers are read back with their prefix (others don't count)");
    }

    // ===== the tab =====

    private static async Task Invoices200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var settings = Svc<SettingsService>().Current;
        bool confirmBefore = settings.ConfirmDeletes;
        settings.ConfirmDeletes = true;
        settings.ShowPrivate = false;
        try
        {
            await InvoicesFlow200Async(window, vm, dir, log, store, settings);
        }
        finally
        {
            settings.ConfirmDeletes = confirmBefore;
            InvoicingViewModel.PrintCatcher = null;
        }
    }

    private static async Task InvoicesFlow200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log, DataStore store, AppSettings settings)
    {
        var page = await PageAsync<InvoicingViewModel>(vm, "Invoices");
        Check(log, page.IsFirstRun && !page.ShowList, "the first visit: “Make your own invoices”, start with your details");
        Capture(window, Path.Combine(dir, "invoices-first.png"));

        // ----- you -----
        _ = page.NewIssuerCommand.ExecuteAsync(null);
        var me = await Dialog1411<InvoicePartyDialogViewModel>();
        Check(log, me is { IsIssuer: true, IsNew: true }, "it opens the window for your details");
        if (me == null) return;
        me.Name = "Lantern Harbour Studio OOD";
        me.CompanyId = "123456787";
        Check(log, me.CompanyIdHint.Length > 0, $"a ЕИК with a wrong check digit gets a hint ({me.CompanyIdHint})");
        me.CompanyId = "123456786";
        Check(log, me.CompanyIdHint.Length == 0, "the right one doesn't");
        me.VatId = "BG123456786";
        Check(log, me.VatIdHint.Length == 0, "BG and the ЕИК as the VAT number: fine");
        me.Iban = "BG80 BNBG 9661 1020 3456 79";
        Check(log, me.IbanHint.Length > 0, "an IBAN with a typo gets a hint");
        me.Iban = "BG80 BNBG 9661 1020 3456 78";
        Check(log, me.IbanHint.Length == 0, "the right IBAN doesn't");
        me.Bic = "LNTHBGSF";
        me.Bank = "Пристанищна банка";
        me.Address = "ул. „Фар“ 7, Варна";
        me.Person = "Мила Звездева";
        me.Place = "Варна";
        Same200(log, me.NumberExample, "Invoices: 0000000001 · Proformas: PF0000000001", "the numbers it will give");
        Capture(window, Path.Combine(dir, "invoice-issuer.png"));
        me.SaveCommand.Execute(null);
        await Until(() => page.Issuers.Count == 1);
        await store.WaitIdleAsync();
        var issuer = page.Issuers.FirstOrDefault();
        Check(log, issuer is { Id: > 0, Name: "Lantern Harbour Studio OOD", Language: "bg", Currency: "EUR", PaymentDays: 14 }, "saved: in Bulgarian, in euro, 14 days to pay");
        Check(log, !page.IsFirstRun && page.ShowList, "then the list shows");
        if (issuer == null) return;

        // ----- clients -----
        async Task<InvoiceParty?> ClientAsync(Action<InvoicePartyDialogViewModel> fill)
        {
            int before = page.Clients.Count;
            _ = page.NewClientCommand.ExecuteAsync(null);
            var d = await Dialog1411<InvoicePartyDialogViewModel>();
            if (d == null) return null;
            Check(log, d.IsClient && d.IsIssuerDefault && d.CanPickContact, "a client's window: like the issuer's language, and “From your contacts”");
            fill(d);
            d.SaveCommand.Execute(null);
            await Until(() => page.Clients.Count == before + 1);
            return page.Clients.FirstOrDefault(c => c.Name == d.Name.Trim());
        }
        var bryag = await ClientAsync(d =>
        {
            d.Name = "Бряг и Фар ЕООД";
            d.CompanyId = "111111113";
            d.Person = "Дара Белева";
            d.Address = "бул. „Морски“ 12, Бургас";
            d.PaymentDaysText = "30";
        });
        var tide = await ClientAsync(d =>
        {
            d.Name = "Tidewater Supplies Ltd";
            d.SetLanguageCommand.Execute("en");
            d.Currency = "GBP";
            d.Address = "4 Quay Lane, Saltmarsh";
        });
        Check(log, bryag is { Id: > 0, PaymentDays: 30 } && tide is { Id: > 0, Language: "en", Currency: "GBP" }, "two clients: one in Bulgarian with 30 days, one in English in pounds");
        Check(log, page.ClientFilters.Count == 2, "both are in the side panel");
        if (bryag == null || tide == null) return;

        // ----- an invoice -----
        await page.SelectFilterCommand.ExecuteAsync(page.ClientFilters.First(f => ReferenceEquals(f.Payload, bryag)));
        await page.NewInvoiceCommand.ExecuteAsync(null);
        var inv1 = page.Current;
        Check(log, inv1 is { Number: "0000000001", Kind: InvoiceKind.Invoice, IsDraft: true } && inv1.ClientId == bryag.Id,
            $"New invoice with the client chosen in the side panel: {inv1?.Heading} for {inv1?.ClientName}");
        if (inv1 == null || page.Content == null) return;
        Check(log, inv1.DueOn == DateTime.Today.AddDays(30), "due in the client's 30 days");
        Check(log, page.Look?.Language == "bg" && inv1.Currency == "EUR", "in Bulgarian and in euro, like the issuer");
        Check(log, page.Content.From.Name == issuer.Name && page.Content.To.Name == bryag.Name && page.Content.To.CompanyId == "111111113", "both parties' details are on it");
        Check(log, page.Content.Lines.Count == 1 && ReferenceEquals(page.CurrentIssuer, issuer) && ReferenceEquals(page.CurrentClient, bryag), "one empty line to start");
        Check(log, page.Content is { IssuedBy: "Мила Звездева", ReceivedBy: "Дара Белева", Place: "Варна" }, "made by you, received by their person, in Варна");
        var l1 = page.Content.Lines[0];
        l1.Description = "Уеб дизайн";
        l1.QuantityText = "10";
        l1.Unit = "ч.";
        l1.PriceText = "45";
        page.AddLineCommand.Execute(null);
        var l2 = page.Content.Lines[1];
        Check(log, l2.Unit == "ч." && l2.VatText == "20", "a new line takes the unit and the VAT of the one above");
        l2.Description = "Хостинг за година";
        l2.Unit = "бр.";
        l2.PriceText = "120";
        Check(log, page.NetText == Amounts.Exact(570m, "EUR") && page.TotalText == Amounts.Exact(684m, "EUR"), $"sums: {page.NetText} and VAT make {page.TotalText}");
        Check(log, page.VatRows.Count == 1 && page.VatRows[0].Value == Amounts.Exact(114m, "EUR"), $"VAT 20 %: {page.VatRows.FirstOrDefault()?.Value}");
        Same200(log, page.WordsBgAuto, "Шестстотин осемдесет и четири евро", "in words, Bulgarian");
        Same200(log, page.WordsEnAuto, "Six hundred and eighty-four euros", "in words, English");
        await page.FlushAsync();
        var row1 = store.Run(db => db.Invoices.IgnoreQueryFilters().First(i => i.Id == inv1.Id));
        Check(log, Amounts.Read(row1.TotalText) == 684m && row1.ClientName == "Бряг и Фар ЕООД" && InvoiceContent.Parse(row1.ContentJson).Lines.Count == 2,
            "saved: the total, the client's name and the lines");

        var html = page.PreviewPage();
        Check(log, html.Contains("Фактура") && html.Contains("№ 0000000001") && html.Contains("Оригинал"), "the page: Фактура № 0000000001, Оригинал");
        int customerAt = html.IndexOf("Получател", StringComparison.Ordinal), supplierAt = html.IndexOf("Доставчик", StringComparison.Ordinal);
        Check(log, customerAt > 0 && customerAt < supplierAt, "the Bulgarian layout: the customer (Получател) before the supplier (Доставчик)");
        Check(log, html.Contains("Словом:") && html.Contains("Шестстотин осемдесет и четири евро") && !html.Contains("In words:"), "Словом: … (no English)");
        Check(log, html.Contains("BG80 BNBG 9661 1020 3456 78") && html.Contains("По банков път"), "by bank transfer, to your IBAN");
        Check(log, html.Contains("Стойност (EUR)") && html.Contains("Мярка") && html.Contains("Хостинг за година"), "the lines with their units, the amount in EUR");

        var pdf = Path.Combine(dir, "invoice-1.pdf");
        bool saved = await page.ExportPdfToAsync(pdf);
        var head = saved && File.Exists(pdf) ? Encoding.ASCII.GetString(File.ReadAllBytes(pdf).Take(5).ToArray()) : "";
        Check(log, head == "%PDF-", $"Save as PDF writes a PDF ({(File.Exists(pdf) ? new FileInfo(pdf).Length / 1024 : 0)} KB)");
        string? printed = null;
        InvoicingViewModel.PrintCatcher = h => printed = h;
        await page.PrintCommand.ExecuteAsync(null);
        InvoicingViewModel.PrintCatcher = null;
        Check(log, printed != null && printed.Contains("class=\"print\"") && printed.Contains("0000000001") && !printed.Contains("window.__inv"),
            "Print hands over the page as it prints (caught here: no printer dialog)");

        // ----- issued: kept in the File vault -----
        await page.IssueCommand.ExecuteAsync(null);
        await store.WaitIdleAsync();
        Check(log, inv1.Status == InvoiceStatus.Issued && inv1.VaultFileId > 0, $"Issue: issued and kept in the File vault (file {inv1.VaultFileId})");
        VaultFile? File1() => store.Run(db => db.VaultFiles.IgnoreQueryFilters().FirstOrDefault(f => f.Id == inv1.VaultFileId));
        var file = File1();
        bool section = store.Run(db => db.VaultSections.IgnoreQueryFilters().ToList()).Any(s => s.Name == InvoiceService.VaultSectionName);
        Check(log, file is { Version: 1, FileName: "Invoice 0000000001 - Бряг и Фар ЕООД.pdf", Folder: InvoiceService.VaultSectionName } && section,
            $"the File vault has “{file?.FileName}” in “{file?.Folder}”");
        Check(log, store.Run(db => db.Invoices.IgnoreQueryFilters().First(i => i.Id == inv1.Id)).Status == InvoiceStatus.Issued, "the status is saved");
        Check(log, page.KeptText.StartsWith("In the File vault", StringComparison.Ordinal) && !page.CanIssue && page.CanMarkPaid, $"“{page.KeptText}”; Paid is offered");
        await Task.Delay(2200);
        l2.PriceText = "150";
        await page.FlushAsync();
        Check(log, inv1.IsChangedSinceKept && page.KeptText.StartsWith("Changed since", StringComparison.Ordinal), $"a change after it was kept: “{page.KeptText}”");
        await page.KeepInVaultCommand.ExecuteAsync(null);
        await store.WaitIdleAsync();
        Check(log, File1()?.Version == 2 && !inv1.IsChangedSinceKept, $"Keep in the File vault again: version {File1()?.Version}");

        // ----- paid, undone; overdue -----
        await page.MarkPaidCommand.ExecuteAsync(null);
        Check(log, inv1.Status == InvoiceStatus.Paid && inv1.PaidOn == DateTime.Today && inv1.StatusText == "Paid " + Format.Date(DateTime.Today), $"Paid: “{inv1.StatusText}”");
        await Until(() => Undo200() != null, 20);
        Undo200()?.ActCommand.Execute(null);
        await Until(() => inv1.Status == InvoiceStatus.Issued);
        await store.WaitIdleAsync();
        Check(log, inv1.Status == InvoiceStatus.Issued && inv1.PaidOn == null && store.Run(db => db.Invoices.IgnoreQueryFilters().First(i => i.Id == inv1.Id)).Status == InvoiceStatus.Issued,
            "Undo: not paid again (saved)");
        page.DueOn = DateTime.Today.AddDays(-3);
        Check(log, inv1.IsOverdue && inv1.StatusText == "Overdue" && inv1.StatusColor == "red", $"a due date gone by: “{inv1.StatusText}”");
        await page.FlushAsync();
        Check(log, page.StatusFilters.First(f => f.Key == "overdue").Count == 1, "Overdue counts it in the side panel");

        // ----- an English one, in pounds, without VAT -----
        await page.SelectFilterCommand.ExecuteAsync(page.StatusFilters[0]);
        Check(log, !page.HasCurrent && page.ShowList && page.Rows.Count == 1, "All: back to the list, one invoice");
        await page.NewInvoiceCommand.ExecuteAsync(null);
        var inv2 = page.Current!;
        page.CurrentClient = tide;
        Check(log, inv2.Number == "0000000002" && inv2.ClientId == tide.Id && page.Look?.Language == "en" && inv2.Currency == "GBP" && inv2.DueOn == DateTime.Today.AddDays(14),
            "a client picked on the invoice brings English, pounds, and your 14 days");
        var line = page.Content!.Lines[0];
        line.Description = "Harbour map illustrations";
        line.QuantityText = "2";
        line.PriceText = "300.50";
        line.VatText = "0";
        Check(log, page.HasZeroVat, "a line at 0 % asks why no VAT");
        page.Content.VatNote = "Reverse charge: Article 196 of Directive 2006/112/EC";
        Same200(log, page.WordsEnAuto, "Six hundred and one pounds", "in words");
        html = page.PreviewPage();
        Check(log, html.Contains("No. 0000000002") && html.Contains("In words:") && html.Contains("Six hundred and one pounds") && !html.Contains("Словом:"),
            "the page in English: No. 0000000002, In words");
        Check(log, html.Contains("Reverse charge: Article 196") && html.Contains("Amount (GBP)"), "the reason for no VAT is printed; the amounts in GBP");
        int supplierEn = html.IndexOf("Supplier", StringComparison.Ordinal), customerEn = html.IndexOf("Customer", StringComparison.Ordinal);
        Check(log, supplierEn > 0 && supplierEn < customerEn, "in English the supplier comes first");
        page.SetLanguageCommand.Execute("both");
        html = page.PreviewPage();
        Check(log, page.ShowWordsBg && page.ShowWordsEn && html.Contains("Словом:") && html.Contains("Шестстотин и една британски лири") && html.Contains("In words:"),
            "Both: the words in Bulgarian and in English");
        page.SetLanguageCommand.Execute("en");

        // ----- a client's new details: drafts take them, what went out keeps its own -----
        _ = page.EditPartyCommand.ExecuteAsync(tide);
        var edit = await Dialog1411<InvoicePartyDialogViewModel>();
        if (edit != null)
        {
            edit.Address = "9 Harbour Row, Saltmarsh";
            edit.SaveCommand.Execute(null);
        }
        await Until(() => page.Content?.To.Address == "9 Harbour Row, Saltmarsh");
        Check(log, page.Content?.To.Address == "9 Harbour Row, Saltmarsh", "the open draft takes the client's new address");
        _ = page.EditPartyCommand.ExecuteAsync(bryag);
        edit = await Dialog1411<InvoicePartyDialogViewModel>();
        if (edit != null)
        {
            edit.Address = "бул. „Морски“ 14, Бургас";
            edit.SaveCommand.Execute(null);
        }
        await Until(() => bryag.Address == "бул. „Морски“ 14, Бургас");
        await page.OpenInvoiceCommand.ExecuteAsync(inv1);
        Check(log, ReferenceEquals(page.Current, inv1) && page.Content?.To.Address == "бул. „Морски“ 12, Бургас" && page.DetailsDiffer,
            "the invoice that went out keeps the old address, and says the details changed");
        page.UseNewDetailsCommand.Execute(null);
        Check(log, page.Content?.To.Address == "бул. „Морски“ 14, Бургас" && !page.DetailsDiffer, "Use the new details");

        // ----- a proforma, and the invoice made from it -----
        await page.NewInvoiceCommand.ExecuteAsync("Proforma");
        var pf = page.Current!;
        Check(log, pf.Kind == InvoiceKind.Proforma && pf.Number == "PF0000000001", $"New proforma: {pf.Heading}");
        page.SetKindCommand.Execute("Invoice");
        Check(log, pf.Number == "0000000003", $"made an invoice instead, it takes the next invoice number ({pf.Number})");
        page.SetKindCommand.Execute("Proforma");
        Check(log, pf.Number == "PF0000000001", "and back");
        page.CurrentClient = bryag;
        page.Content!.Lines[0].Description = "Лого и визитки";
        page.Content.Lines[0].PriceText = "300";
        Check(log, !page.PreviewPage().Contains("Дата на данъчно събитие") && page.PreviewPage().Contains("Проформа фактура"), "a proforma has no date of supply");
        await page.MakeInvoiceCommand.ExecuteAsync(null);
        var inv3 = page.Current!;
        Check(log, inv3.Kind == InvoiceKind.Invoice && inv3.Number == "0000000003" && page.Content?.Lines[0].Description == "Лого и визитки" && inv3.ClientId == bryag.Id,
            $"Make the invoice from it: {inv3.Heading}, the same lines");

        // ----- a credit note for the first -----
        await page.MakeCreditNoteCommand.ExecuteAsync(inv1);
        var note = page.Current!;
        Check(log, note.Kind == InvoiceKind.CreditNote && note.Number == "0000000004" && note.CorrectsId == inv1.Id && note.DueOn == null,
            $"Credit note for it: {note.Heading} (on the invoices' row), no due date");
        Check(log, page.Content?.RefNumber == "0000000001" && page.Content.RefDate == inv1.IssuedOn && ReferenceEquals(page.Corrects, inv1), "it names the invoice it corrects");
        Check(log, note.Signed == -720m, $"it takes away: {note.TotalDisplay}");
        html = page.PreviewPage();
        Check(log, html.Contains("Кредитно известие") && html.Contains("Към фактура № 0000000001 от") && html.Contains("Обща сума") && !html.Contains("Начин на плащане"),
            "the page: Кредитно известие, Към фактура № 0000000001 от …, nothing to pay");
        note.Number = "0000000002";
        Check(log, page.NumberTaken && page.NumberNote.Contains("has this number"), $"a number that's taken: “{page.NumberNote}”");
        await page.IssueCommand.ExecuteAsync(null);
        Check(log, note.IsDraft, "Issue waits until the number is changed");
        note.Number = "  ";
        await page.IssueCommand.ExecuteAsync(null);
        Check(log, note.IsDraft && page.CanUseNext, "nor with no number at all (Use the next number is offered)");
        page.UseNextNumberCommand.Execute(null);
        Check(log, note.Number == "0000000004" && !page.NumberTaken && page.NumberNote.Length == 0, "Use the next number");

        // ----- delete, a gap, undo -----
        _ = page.DeleteCommand.ExecuteAsync(inv3);
        await Confirm200();
        await Until(() => !page.All.Contains(inv3));
        await store.WaitIdleAsync();
        Check(log, !page.All.Contains(inv3) && !store.Run(db => db.Invoices.IgnoreQueryFilters().Any(i => i.Id == inv3.Id)), "a draft deleted");
        Check(log, page.NumberNote.Contains("0000000003"), $"the open note shows the gap: “{page.NumberNote}”");
        await Until(() => Undo200() != null, 20);
        Undo200()?.ActCommand.Execute(null);
        await Until(() => page.All.Any(i => i.Number == "0000000003"));
        Check(log, page.All.Any(i => i.Number == "0000000003" && i.Kind == InvoiceKind.Invoice && i.Id == inv3.Id) && page.NumberNote.Length == 0 &&
                   store.Run(db => db.Invoices.Any(i => i.Id == inv3.Id)), "Undo brings it back under its own id, and the gap is gone");

        // ----- issued and cancelled -----
        await page.OpenInvoiceCommand.ExecuteAsync(inv2);
        await page.IssueCommand.ExecuteAsync(null);
        await store.WaitIdleAsync();
        int file2 = inv2.VaultFileId;
        _ = page.CancelInvoiceCommand.ExecuteAsync(null);
        await Confirm200();
        await Until(() => inv2.IsCancelled);
        await Until(() => store.Run(db => db.VaultFiles.IgnoreQueryFilters().FirstOrDefault(f => f.Id == file2))?.Version == 2, 80);
        Check(log, inv2.IsCancelled && store.Run(db => db.Invoices.IgnoreQueryFilters().First(i => i.Id == inv2.Id)).Status == InvoiceStatus.Cancelled, "Cancel it: cancelled, and saved");
        Check(log, store.Run(db => db.VaultFiles.IgnoreQueryFilters().FirstOrDefault(f => f.Id == file2))?.Version == 2, "the File vault gets the cancelled copy as version 2");
        Check(log, page.PreviewPage().Contains("class=\"stamp\">Cancelled"), "the page is stamped Cancelled");

        // ----- the list -----
        await page.BackCommand.ExecuteAsync(null);
        int Count(string key) => page.StatusFilters.First(f => f.Key == key).Count;
        Check(log, Count("all") == 5 && Count("drafts") == 3 && Count("unpaid") == 1 && Count("overdue") == 1 && Count("paid") == 0 && Count("proforma") == 1 &&
                   Count("notes") == 1 && Count("cancelled") == 1,
            $"the side panel counts: all {Count("all")}, drafts {Count("drafts")}, not paid {Count("unpaid")}, overdue {Count("overdue")}, proformas {Count("proforma")}, notes {Count("notes")}, cancelled {Count("cancelled")}");
        Check(log, page.Rows.Count == 5 && page.SummaryText.StartsWith("5 shown", StringComparison.Ordinal), $"the list: {page.SummaryText}");
        page.Search = "визитки";
        Check(log, page.Rows.Count == 2 && page.Rows.All(r => r.ClientName == "Бряг и Фар ЕООД"), $"searching the lines finds the proforma and its invoice ({page.Rows.Count})");
        page.Search = "";
        await page.SelectFilterCommand.ExecuteAsync(page.ClientFilters.First(f => ReferenceEquals(f.Payload, tide)));
        Check(log, page.Rows.Count == 1 && page.Rows[0] == inv2, "a client in the side panel shows their invoices");
        await page.SelectFilterCommand.ExecuteAsync(page.StatusFilters[0]);

        // ----- search -----
        var index = await Svc<SearchService>().BuildIndexAsync();
        var hit = index.FirstOrDefault(r => r.Page == "Invoices" && r.Parameter is int id && id == inv1.Id);
        Check(log, hit != null && hit.Title == "Invoice 0000000001" && hit.Haystack.Contains("Уеб дизайн") && hit.Subtitle.Contains("Бряг и Фар ЕООД"),
            $"search finds the invoice by its lines: {hit?.Title} · {hit?.Subtitle}");
        Check(log, index.Any(r => r.Page == "Invoices" && r.Parameter as string == "client:" + tide.Id && r.Kind == "Client"), "and a client by name");
        vm.Shell!.NavigateTo("Dashboard");
        await Task.Delay(500);
        page = await PageAsync<InvoicingViewModel>(vm, "Invoices", inv1.Id);
        Check(log, page.Current?.Id == inv1.Id, "a search result opens that invoice");
        await page.BackCommand.ExecuteAsync(null);

        // ----- a private client hides their invoices -----
        await Svc<PrivacyService>().SetAsync(tide, true, quiet: true);
        await Task.Delay(1200);
        await store.WaitIdleAsync();
        page = vm.Shell.GetPage<InvoicingViewModel>("Invoices")!;
        int shown = store.Run(db => db.Invoices.Count()), all = store.Run(db => db.Invoices.IgnoreQueryFilters().Count());
        Check(log, shown == all - 1 && !page.All.Any(i => i.Number == "0000000002") && !page.Clients.Any(c => c.Id == tide.Id),
            $"Tidewater private (and private items hidden): its invoice is hidden too ({shown} of {all})");
        index = await Svc<SearchService>().BuildIndexAsync();
        Check(log, !index.Any(r => r.Page == "Invoices" && r.Title == "Invoice 0000000002"), "and kept out of search");
        await Svc<PrivacyService>().SetAsync(tide, false, quiet: true);
        await Task.Delay(800);
        vm.Shell.NavigateTo("Dashboard");
        await Task.Delay(400);
        await vm.Shell.ForgetPageAsync("Invoices");
        page = await PageAsync<InvoicingViewModel>(vm, "Invoices");
        Check(log, page.All.Count == 5 && page.Clients.Count == 2, "not private any more: all five back");

        // ----- a client deleted: their invoices stay, with their details -----
        var gone = page.Clients.First(c => c.Name == "Бряг и Фар ЕООД");
        _ = page.DeletePartyCommand.ExecuteAsync(gone);
        await Confirm200();
        await Until(() => !page.Clients.Contains(gone));
        await store.WaitIdleAsync();
        var theirs = page.All.Where(i => i.ClientName == "Бряг и Фар ЕООД").ToList();
        Check(log, theirs.Count == 4 && theirs.All(i => i.ClientId == 0) &&
                   store.Run(db => db.Invoices.Where(i => i.ClientId == 0).Count()) == 4,
            $"the client is deleted; their {theirs.Count} invoices stay (shown, with the name they were made with)");
        Check(log, page.ClientFilters.Count == 1, "the side panel lists the one client left");
    }

    // ===== pictures =====

    /// <summary>The page as the preview shows it: waits until the loaded page passes <paramref name="test"/> (a script), then
    /// takes it, again if a frame comes out blank (the engine paints a moment after it loads).</summary>
    private static async Task PageShot200(Window window, StringBuilder log, string file, string test, string what)
    {
        var sw = Stopwatch.StartNew();
        bool shown = false;
        while (sw.ElapsedMilliseconds < 8000)
        {
            var preview = FindVisuals<Controls.WebPreview>(window).FirstOrDefault(p => p.IsVisible);
            if (preview is { IsPageLoaded: true } && await preview.ScriptAsync($"!!({test})") == "true") { shown = true; break; }
            await Task.Delay(100);
        }
        Check(log, shown, $"the page shows {what}{(shown ? "" : " — not after 8 s")}");
        await Task.Delay(300);
        for (int i = 0; i < 10; i++)
        {
            await CaptureWeb(window, file, w => w.Parent is Controls.WebPreview && w.IsVisible);
            if (!Blank200(file)) return;
            await Task.Delay(300);
        }
        Check(log, false, $"{Path.GetFileName(file)} stays blank");
    }

    /// <summary>A picture of one colour (or none at all).</summary>
    private static bool Blank200(string file)
    {
        if (!File.Exists(file)) return true;
        try
        {
            var frame = BitmapFrame.Create(new Uri(file), BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
            var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            var px = new int[bgra.PixelWidth * bgra.PixelHeight];
            bgra.CopyPixels(px, bgra.PixelWidth * 4, 0);
            var seen = new HashSet<int>();
            for (int i = 0; i < px.Length && seen.Count < 4; i += 61) seen.Add(px[i]);
            return seen.Count < 4;
        }
        catch { return true; }
    }

    private static async Task InvoiceLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var page = await PageAsync<InvoicingViewModel>(vm, "Invoices");
        if (page.All.Count == 0) { Check(log, false, "the invoices from the part before are needed"); return; }
        await page.SelectFilterCommand.ExecuteAsync(page.StatusFilters[0]);
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "invoices-list.png"));
        var first = page.All.First(i => i.Number == "0000000001" && i.Kind == InvoiceKind.Invoice);
        await page.OpenInvoiceCommand.ExecuteAsync(first);
        await PageShot200(window, log, Path.Combine(dir, "invoice-page.png"), "document.body.innerText.includes('0000000001')", "the invoice opened");
        Capture(window, Path.Combine(dir, "invoice-editor.png"));
        foreach (var template in new[] { "modern", "minimal" })
        {
            page.SetTemplateCommand.Execute(template);
            await PageShot200(window, log, Path.Combine(dir, $"invoice-{template}.png"), $"document.querySelector('.t-{template}')", $"the {template} look as soon as it's picked");
        }
        page.SetTemplateCommand.Execute("classic");
        await PageShot200(window, log, Path.Combine(dir, "invoice-classic.png"), "document.querySelector('.t-classic')", "the classic look again");
        var english = page.All.First(i => i.Number == "0000000002");
        await page.OpenInvoiceCommand.ExecuteAsync(english);
        page.SetLanguageCommand.Execute("both");
        await PageShot200(window, log, Path.Combine(dir, "invoice-both.png"),
            "document.body.innerText.includes('0000000002') && document.body.innerText.includes('Словом') && document.body.innerText.includes('In words')",
            "another invoice, then both languages picked right after it opened");
        page.SetLanguageCommand.Execute("en");
        await page.OpenInvoiceCommand.ExecuteAsync(first);
        await Task.Delay(1200);

        var theme = settings.Theme;
        settings.Theme = "graphite";
        await Task.Delay(1500);
        Capture(window, Path.Combine(dir, "invoice-editor-dark.png"));
        await page.BackCommand.ExecuteAsync(null);
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "invoices-list-dark.png"));
        _ = page.EditPartyCommand.ExecuteAsync(page.Issuers[0]);
        await Dialog1411<InvoicePartyDialogViewModel>();
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "invoice-issuer-dark.png"));
        foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
        settings.Theme = theme;
        await Task.Delay(1000);

        // a narrow window: the editor or the page, with a switch
        window.Width = 1180;
        await page.OpenInvoiceCommand.ExecuteAsync(first);
        await Task.Delay(1500);
        Check(log, page.IsNarrow && page.ShowEditor != page.ShowPreview, $"narrow: one pane at a time (editor {page.ShowEditor}, page {page.ShowPreview})");
        Capture(window, Path.Combine(dir, "invoice-narrow-edit.png"));
        page.SetPaneCommand.Execute("preview");
        await Task.Delay(300);
        Check(log, page.ShowPreview && !page.ShowEditor, "Preview shows the page");
        await PageShot200(window, log, Path.Combine(dir, "invoice-narrow-page.png"), "document.body.innerText.includes('0000000001')", "the invoice in the narrow window");
        Capture(window, Path.Combine(dir, "invoice-narrow-preview.png"));
        page.SetPaneCommand.Execute("edit");
        window.Width = 1600;
        await Task.Delay(800);
        await page.BackCommand.ExecuteAsync(null);
        var shots = new[] { "invoices-first", "invoice-issuer", "invoices-list", "invoice-editor", "invoice-page", "invoice-modern", "invoice-minimal", "invoice-classic", "invoice-both",
            "invoice-editor-dark", "invoices-list-dark", "invoice-issuer-dark", "invoice-narrow-edit", "invoice-narrow-page" };
        var missing = shots.Where(n => !File.Exists(Path.Combine(dir, n + ".png"))).ToList();
        Check(log, missing.Count == 0, $"pictures taken{(missing.Count > 0 ? "; missing: " + string.Join(", ", missing) : "")}");
    }
}
#endif
