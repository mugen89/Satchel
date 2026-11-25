#if DEBUG
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>Version 1.4.2 checks: the File vault, Gamble (poker, sports, slots), the CV builder and the Portfolio.</summary>
internal static partial class DebugAutomation
{
    // ===== File vault =====

    private static async Task FilesTestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        var vault = App.Services.GetRequiredService<FileVault>();
        var toasts = App.Services.GetRequiredService<ToastService>();
        var privacy = App.Services.GetRequiredService<PrivacyService>();
        var settings = App.Services.GetRequiredService<SettingsService>();
        var shell = vm.Shell!;
        settings.Current.ShowPrivate = false;
        window.WindowState = WindowState.Normal;
        window.Width = 1440;
        window.Height = 900;

        var fx = MakeVaultFixtures(Path.Combine(dir, "fixtures"));
        log.AppendLine("== Fixtures ==");
        foreach (var (name, path) in fx) log.AppendLine($"  {name}: {new FileInfo(path).Length:#,0} bytes");

        shell.NavigateTo("Files");
        await Task.Delay(1800);
        var page = shell.GetPage<FilesViewModel>("Files")!;
        Check(log, page.IsVaultEmpty, "opens empty");
        Capture(window, Path.Combine(dir, "files-0-empty.png"));

        log.AppendLine("== Adding ==");
        await page.ImportFilesAsync(fx.Values.ToList());
        await Task.Delay(400);
        var all = page.Visible.ToList();
        Check(log, all.Count == fx.Count - 1, $"{all.Count} of {fx.Count} files added (the 51 MB one is refused)");
        Check(log, toasts.Toasts.Any(t => t.Message.Contains("too big")), "a toast says the big one is too big");
        VaultFile F(string name) => all.First(f => f.FileName == name);
        foreach (var (name, kind) in new[]
                 {
                     ("work.ovpn", FileKind.Network), ("wg0.conf", FileKind.Network), ("server.pem", FileKind.Key), ("id-card.png", FileKind.Image), ("contract.pdf", FileKind.Pdf),
                     ("letter.docx", FileKind.Document), ("budget.csv", FileKind.Spreadsheet), ("chime.wav", FileKind.Audio), ("bundle.zip", FileKind.Archive),
                     ("notes.txt", FileKind.Text), ("blob.bin", FileKind.Other)
                 })
            Check(log, F(name).Kind == kind, $"{name} → {F(name).Kind}");
        Check(log, F("id-card.png").HasThumb, "the picture has a thumbnail");

        var versions = await App.Services.GetRequiredService<Data.DataStore>().RunAsync(db => db.VaultFileVersions.Select(v => new { v.FileId, v.IsCompressed, v.Size }).ToList());
        Check(log, versions.First(v => v.FileId == F("notes.txt").Id).IsCompressed, "notes.txt is stored compressed");
        Check(log, !versions.First(v => v.FileId == F("id-card.png").Id).IsCompressed, "the PNG is stored as is (already compressed)");

        bool roundTrip = true;
        foreach (var f in all)
        {
            var back = await vault.ReadAsync(f);
            if (!back.AsSpan().SequenceEqual(File.ReadAllBytes(fx[f.FileName]))) { roundTrip = false; log.AppendLine($"  mismatch: {f.FileName}"); }
        }
        Check(log, roundTrip, "every file reads back byte for byte");

        // Nothing readable in the database file: the VPN profile's host and the note text never appear in plain bytes.
        var dbBytes = ReadShared(Core.AppPaths.DatabasePath);
        Check(log, IndexOf(dbBytes, Encoding.UTF8.GetBytes("vpn.example-corp.net")) < 0 && IndexOf(dbBytes, Encoding.UTF8.GetBytes("work.ovpn")) < 0,
            "the database file holds no plain text of the files or their names");

        log.AppendLine("== Duplicates, size limit ==");
        int before = page.Visible.Count;
        await page.ImportFilesAsync([fx["work.ovpn"]]);
        Check(log, page.Visible.Count == before && toasts.Toasts.Any(t => t.Message.Contains("already in the vault")), "the same file again is spotted, not added twice");

        log.AppendLine("== Previews ==");
        foreach (var (name, mode) in new[]
                 {
                     ("work.ovpn", PreviewMode.Text), ("server.pem", PreviewMode.Text), ("id-card.png", PreviewMode.Image), ("contract.pdf", PreviewMode.Web), ("letter.docx", PreviewMode.Markdown),
                     ("budget.csv", PreviewMode.Markdown), ("chime.wav", PreviewMode.Web), ("bundle.zip", PreviewMode.Archive), ("blob.bin", PreviewMode.None), ("notes.txt", PreviewMode.Text)
                 })
        {
            await page.OpenPreviewCommand.ExecuteAsync(F(name));
            for (int i = 0; i < 40 && page.IsPreviewLoading; i++) await Task.Delay(100);
            var p = page.Preview;
            Check(log, p?.Mode == mode, $"{name}: {p?.Mode} ({p?.Summary}{(p?.Message is { Length: > 0 } m ? " — " + m : "")})");
            if (name == "letter.docx") Check(log, p?.Text.Contains("Dear landlord") == true, "the Word letter's text is in its preview");
            if (name == "bundle.zip") Check(log, p?.Entries.Count == 2, $"the ZIP lists {p?.Entries.Count} files");
            await Task.Delay(name is "contract.pdf" or "chime.wav" ? 2500 : 700);
            var shot = Path.Combine(dir, $"files-preview-{Path.GetExtension(name).TrimStart('.')}.png");
            Capture(window, shot);
            if (p?.Mode == PreviewMode.Web && FindVisuals<Microsoft.Web.WebView2.Wpf.WebView2>(window).FirstOrDefault(w => w.IsVisible) is { CoreWebView2: { } core })
            {
                await using var fs = File.Create(Path.ChangeExtension(shot, ".web.png"));
                await core.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, fs);
                log.AppendLine($"  web view at {core.Source}");
            }
        }
        page.ClosePreviewCommand.Execute(null);

        log.AppendLine("== Taking files out ==");
        var copyPath = Path.Combine(dir, "out", "copy.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(copyPath)!);
        await vault.SaveCopyAsync(F("contract.pdf"), copyPath);
        Check(log, File.ReadAllBytes(copyPath).AsSpan().SequenceEqual(File.ReadAllBytes(fx["contract.pdf"])), "Save a copy writes the same bytes");
        var temp = await vault.TempCopyAsync(F("work.ovpn"));
        Check(log, File.Exists(temp) && temp.StartsWith(FileVault.TempRoot), $"a temporary copy is in Data\\Temp ({Path.GetFileName(temp)})");
        FileVault.CleanupTemp();
        Check(log, !File.Exists(temp) && !Directory.Exists(FileVault.TempRoot), "temporary copies are wiped");

        log.AppendLine("== Versions ==");
        var notes = F("notes.txt");
        var v2 = Encoding.UTF8.GetBytes("Version two of the notes.\n" + new string('x', 400));
        await vault.ReplaceAsync(notes, v2, "notes.txt", "Replaced");
        await page.LoadAsync();
        notes = page.Visible.First(f => f.Id == notes.Id);
        Check(log, notes.Version == 2 && notes.VersionCount == 2, $"replaced: version {notes.Version}, {notes.VersionCount} versions");
        Check(log, (await vault.ReadAsync(notes)).AsSpan().SequenceEqual(v2), "the new content is the current one");
        Check(log, (await vault.ReadAsync(notes, 1)).AsSpan().SequenceEqual(File.ReadAllBytes(fx["notes.txt"])), "version 1 is still there");
        var vlist = await vault.VersionsAsync(notes.Id);
        await vault.RestoreVersionAsync(notes, vlist.First(v => v.Number == 1));
        Check(log, notes.Version == 3 && (await vault.ReadAsync(notes)).AsSpan().SequenceEqual(File.ReadAllBytes(fx["notes.txt"])), "restoring version 1 makes it version 3");
        page.Selected = notes;
        await Task.Delay(600);
        Check(log, page.Versions.Count == 3, $"the panel lists {page.Versions.Count} versions");
        Capture(window, Path.Combine(dir, "files-2-detail-versions.png"));

        log.AppendLine("== Details: folder, expiry, favourite, search ==");
        var ovpn = page.Visible.First(f => f.FileName == "work.ovpn");
        page.Selected = ovpn;
        ovpn.Folder = "VPN";
        ovpn.Note = "Office VPN — import into OpenVPN Connect. Username is my work email.";
        ovpn.ExpiresAt = DateTime.Today.AddDays(12);
        ovpn.IsFavorite = true;
        await page.FlushAsync();
        await page.LoadAsync();
        Check(log, page.Folders.Any(f => f.Title == "VPN" && f.Count == 1), "the VPN folder appears in the side panel");
        Check(log, page.MainFilters.First(f => f.Key == "expiring").Count == 1, "Expiring counts it");
        var reread = (await vault.LoadAsync()).First(f => f.Id == ovpn.Id);
        Check(log, reread.Note.StartsWith("Office VPN") && reread.Folder == "VPN" && reread.IsFavorite, "the note, folder and favourite are saved");
        page.Search = "openvpn";
        await Task.Delay(300);
        Check(log, page.Visible.Count == 1 && page.Visible[0].Id == ovpn.Id, "search finds it by its note");
        page.Search = "";
        var index = await App.Services.GetRequiredService<SearchService>().BuildIndexAsync();
        Check(log, SearchService.Filter(index, "openvpn").Any(r => r.Kind == "File" && r.Page == "Files"), "Ctrl+K search finds the file by its note");
        page.SelectFilterCommand.Execute(page.Folders.First(f => f.Title == "VPN"));
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "files-3-folder.png"));
        page.SelectFilterCommand.Execute(page.MainFilters[0]);
        page.Selected = ovpn;
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "files-1-grid.png"));
        page.ShowListCommand.Execute(null);
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "files-4-list.png"));
        page.ShowGridCommand.Execute(null);

        log.AppendLine("== Recently deleted ==");
        var blob = page.Visible.First(f => f.FileName == "blob.bin");
        await page.DeleteCommand.ExecuteAsync(blob);
        await Task.Delay(500);
        Check(log, !page.Visible.Any(f => f.Id == blob.Id) && page.MainFilters.First(f => f.Key == "deleted").Count == 1, "deleting moves it to Recently deleted");
        page.SelectFilterCommand.Execute(page.MainFilters.First(f => f.Key == "deleted"));
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "files-5-deleted.png"));
        await page.RestoreCommand.ExecuteAsync(page.Visible.First());
        await Task.Delay(500);
        Check(log, page.MainFilters.First(f => f.Key == "deleted").Count == 0, "putting it back empties Recently deleted");
        page.SelectFilterCommand.Execute(page.MainFilters[0]);
        await vault.DeleteForeverAsync([page.Visible.First(f => f.FileName == "blob.bin")]);
        await Task.Delay(500);
        int rows = await App.Services.GetRequiredService<Data.DataStore>().RunAsync(db => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .IgnoreQueryFilters(db.VaultFileVersions).Count(v => v.FileId == blob.Id));
        Check(log, !page.Visible.Any(f => f.FileName == "blob.bin") && rows == 0, "delete for good removes the file and its bytes");

        log.AppendLine("== Privacy ==");
        var pem = page.Visible.First(f => f.FileName == "server.pem");
        await privacy.SetAsync(pem, true, quiet: true);
        await Task.Delay(1500);
        page = shell.GetPage<FilesViewModel>("Files")!;
        await page.LoadAsync();
        Check(log, !page.Visible.Any(f => f.FileName == "server.pem"), "a private file is hidden while private items are hidden");
        settings.Current.ShowPrivate = true;
        await Task.Delay(1800);
        page = shell.GetPage<FilesViewModel>("Files")!;
        await page.LoadAsync();
        Check(log, page.Visible.Any(f => f.FileName == "server.pem"), "and comes back when they're shown");
        settings.Current.ShowPrivate = false;
        await Task.Delay(1500);

        log.AppendLine("== Dark theme ==");
        settings.Current.Theme = "graphite";
        await Task.Delay(800);
        page = shell.GetPage<FilesViewModel>("Files")!;
        page.Selected = page.Visible.FirstOrDefault(f => f.FileName == "work.ovpn");
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "files-6-dark.png"));
        if (page.Visible.FirstOrDefault(f => f.FileName == "work.ovpn") is { } dark)
        {
            await page.OpenPreviewCommand.ExecuteAsync(dark);
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "files-7-dark-preview.png"));
            page.ClosePreviewCommand.Execute(null);
        }
        settings.Current.Theme = "daylight";

        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "files.txt"), log.ToString());
    }

    // ===== Gamble =====

    private static async Task GambleTestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        var gamble = App.Services.GetRequiredService<GambleService>();
        var settings = App.Services.GetRequiredService<SettingsService>();
        var dialogs = App.Services.GetRequiredService<DialogService>();
        var shell = vm.Shell!;
        settings.Current.Currency = "EUR";
        window.WindowState = WindowState.Normal;
        window.Width = 1440;
        window.Height = 900;
        Directory.CreateDirectory(dir);

        log.AppendLine("== Off by default ==");
        Check(log, settings.Current.GambleOffApplied && PrivacyStateHas(settings.Current.HiddenTabs, "Gamble"), $"hidden tabs: '{settings.Current.HiddenTabs}'");
        Check(log, !shell.IsVisible("Gamble"), "Gamble isn't in the sidebar");
        Check(log, shell.IsVisible("Files") && shell.FindNav("Files")?.Title == "File vault", "the File vault is");

        shell.NavigateTo("Gamble");
        await Task.Delay(1500);
        var page = shell.GetPage<GambleViewModel>("Gamble")!;
        Capture(window, Path.Combine(dir, "gamble-0-empty.png"));

        async Task<GambleData> Settle(Func<GambleData, bool> done)
        {
            for (int i = 0; i < 40; i++)
            {
                await page.ReloadAsync();
                if (page.Data is { } d && done(d)) return d;
                await Task.Delay(100);
            }
            return page.Data!;
        }
        var today = DateTime.Today.AddHours(15);
        var older = DateTime.Today.AddMonths(-2).AddHours(20);

        log.AppendLine("== Sports bets ==");
        GambleEntry Bet(string ev, decimal stake, decimal odds, GambleStatus status, DateTime when, Action<GambleDetails>? more = null, decimal? cash = null)
        {
            var e = new GambleEntry { Kind = GambleKind.Sports, Title = ev, Venue = "Bet365", Stake = stake, Date = when };
            var d = new GambleDetails { Sport = "Football", Competition = "Premier League", Market = "Over / under goals", Selection = "Over 2.5", Odds = odds };
            more?.Invoke(d);
            e.SetDetails(d);
            e.Status = status;
            if (status != GambleStatus.Pending)
            {
                e.Return = status == GambleStatus.CashedOut ? cash : GambleEntry.Payout(status, stake, odds, d.FreeBet);
                e.SettledAt = when.AddHours(2);
            }
            return e;
        }
        var bets = new[]
        {
            Bet("Arsenal v Chelsea", 10, 2.10m, GambleStatus.Won, today, d => { d.FairOdds = 1.90m; d.ClosingOdds = 2.00m; }),
            Bet("Spurs v Villa", 10, 1.95m, GambleStatus.Lost, today, d => { d.FairOdds = 1.80m; d.ClosingOdds = 1.85m; d.Market = "Both teams to score"; d.Selection = "Yes"; }),
            Bet("Saturday treble", 5, 5.40m, GambleStatus.Won, older, d =>
            {
                d.BetType = "Accumulator"; d.Market = ""; d.Selection = "";
                d.Legs = [new BetLeg { Event = "Inter v Roma", Selection = "Inter", Odds = 1.5m, Result = GambleStatus.Won },
                          new BetLeg { Event = "Lyon v Nice", Selection = "Over 2.5", Odds = 2.0m, Result = GambleStatus.Won },
                          new BetLeg { Event = "Betis v Celta", Selection = "Betis", Odds = 1.8m, Result = GambleStatus.Won }];
            }),
            Bet("Leeds v Burnley", 20, 1.90m, GambleStatus.HalfWon, older, d => { d.Market = "Asian handicap"; d.Selection = "Leeds −0.25"; d.Competition = "Championship"; }),
            Bet("Milan v Lazio", 10, 1.70m, GambleStatus.Void, older, d => d.Competition = "Serie A"),
            Bet("Real v Sevilla", 10, 3.00m, GambleStatus.Won, today, d => { d.FreeBet = true; d.Competition = "LaLiga"; d.Market = "Match result (1X2)"; d.Selection = "Draw"; }),
            Bet("Dortmund v Leipzig", 10, 2.40m, GambleStatus.CashedOut, today, d => d.Competition = "Bundesliga", cash: 14),
            Bet("PSG v Lens", 15, 1.80m, GambleStatus.Pending, today, d => d.Competition = "Ligue 1"),
        };
        foreach (var b in bets) await gamble.AddAsync(b);
        var data = await Settle(d => d.Of(GambleKind.Sports).Count() == bets.Length);
        decimal net = data.SettledIn(GambleKind.Sports, null, null).Sum(e => e.Profit);
        // 11 − 10 + 22 + 9 + 0 + 20 (free bet) + 4 = 56
        Check(log, net == 56m, $"sports profit {net} (expected 56: 11 − 10 + 22 + 9 + 0 + 20 + 4)");
        var s = data.Stats(GambleKind.Sports);
        // staked = 10 + 10 + 5 + 20 + 10 + 0 (free) + 10 = 65 → yield 56 / 65
        Check(log, s.Staked == 65m && Math.Abs(s.Roi!.Value - 56.0 / 65) < 1e-9, $"staked {s.Staked}, yield {GambleData.Pct(s.Roi ?? 0)}");
        Check(log, s.Open == 1 && s.OpenStake == 15m, $"{s.Open} open bet, {s.OpenStake} on it");
        Check(log, s.Clv is { } clv && Math.Abs(clv - ((2.10 / 2.00 - 1) + (1.95 / 1.85 - 1)) / 2) < 1e-9, $"beat the closing odds by {GambleData.Pct(s.Clv ?? 0)} on average");
        var ev = 10m * (1 / 1.90m * 2.10m - 1) + 10m * (1 / 1.80m * 1.95m - 1);
        Check(log, s.Expected is { } x && Math.Abs(x - Math.Round(ev, 2)) <= 0.02m, $"expected by your odds {s.Expected} (≈ {ev:0.00})");
        Check(log, s.Wins == 5 && s.Losses == 1 && s.Voids == 1, $"{s.Wins} up, {s.Losses} down, {s.Voids} void");

        // settling from the list
        var open = data.Open(GambleKind.Sports).First();
        await gamble.SettleAsync(open, GambleStatus.Won);
        data = await Settle(d => !d.Open(GambleKind.Sports).Any());
        Check(log, open.Return == 27m && open.Profit == 12m, $"settled won: return {open.Return}, profit {open.Profit}");

        // the bet dialog: an accumulator's odds multiply and its result follows the legs
        var dialog = new BetDialogViewModel(data, null) { StakeText = "4" };
        dialog.SetBetTypeCommand.Execute("Accumulator");
        dialog.Legs[0].Event = "A v B"; dialog.Legs[0].OddsText = "1.5";
        dialog.Legs[1].Event = "C v D"; dialog.Legs[1].OddsText = "2";
        dialog.AddLegCommand.Execute(null);
        dialog.Legs[2].Event = "E v F"; dialog.Legs[2].OddsText = "1,8";
        Check(log, dialog.OddsText == "5.40", $"three legs multiply to {dialog.OddsText}");
        dialog.Legs[1].Result = GambleStatus.Void;
        Check(log, dialog.OddsText == "2.70", $"a void leg counts as 1: {dialog.OddsText}");
        dialog.Legs[0].Result = GambleStatus.Won; dialog.Legs[2].Result = GambleStatus.Won;
        Check(log, dialog.Status == GambleStatus.Won && dialog.PayoutText.Contains("10.80"), $"all legs in → {dialog.Status}: {dialog.PayoutText}");
        dialog.FairOddsText = "2.20";
        Check(log, dialog.ValueText.Contains("value"), $"value line: {dialog.ValueText}");
        _ = dialogs.ShowAsync(dialog);
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "gamble-dialog-bet.png"));
        dialog.Cancel();
        await Task.Delay(300);

        log.AppendLine("== Poker ==");
        GambleEntry Poker(string format, decimal buyIn, decimal cashOut, int minutes, DateTime when, Action<GambleDetails>? more = null)
        {
            var e = new GambleEntry { Kind = GambleKind.Poker, Venue = "PokerStars", Stake = buyIn, Return = cashOut, Minutes = minutes, Date = when, Status = GambleStatus.Finished };
            var d = new GambleDetails { Format = format, Game = "No-limit Hold'em", Stakes = format == "Cash game" ? "0.05/0.10" : "€20", Online = true };
            more?.Invoke(d);
            e.SetDetails(d);
            e.SettledAt = when.AddMinutes(minutes);
            e.Title = d.Game + " " + d.Stakes;
            return e;
        }
        await gamble.AddAsync(Poker("Cash game", 50, 92, 120, today.AddHours(-6), d => { d.BigBlind = 0.10m; d.Hands = 300; }));
        await gamble.AddAsync(Poker("Tournament", 20, 0, 95, older, d => { d.Entrants = 120; d.Position = 45; }));
        await gamble.AddAsync(Poker("Tournament", 20, 85, 210, older.AddDays(3), d => { d.Entrants = 60; d.Position = 3; }));
        data = await Settle(d => d.Of(GambleKind.Poker).Count() == 3);
        var p = data.Stats(GambleKind.Poker);
        Check(log, p.Net == 87m, $"poker net {p.Net} (42 − 20 + 65)");
        Check(log, p.Tournaments == 2 && p.Cashes == 1, $"{p.Cashes} of {p.Tournaments} tournaments cashed");
        Check(log, p.BbPer100 == 140m, $"big blinds per 100 hands: {p.BbPer100} (42 / 0.10 / 300 × 100)");
        Check(log, p.Hourly is { } hr && Math.Abs(hr - 87m / (425m / 60)) < 0.01m, $"an hour: {p.Hourly:0.00}");

        // a live session: start, top up, end
        var live = await gamble.StartAsync(new GambleEntry { Kind = GambleKind.Poker, Venue = "Casino", Stake = 100, Title = "NLH 1/2" });
        await gamble.TopUpAsync(live, 50);
        data = await Settle(d => d.Open().Any(e => e.Status == GambleStatus.Running));
        Check(log, page.Running.Count == 1 && live.Stake == 150 && live.Details.TopUps.Count == 1, $"running: {page.Running.Count}, {live.Stake} in after a top-up");
        page.Show("Poker");
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "gamble-2-poker-running.png"));
        var end = new SessionDialogViewModel(data, GambleKind.Poker, SessionMode.End, live) { OutText = "210" };
        _ = dialogs.ShowAsync(end);
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "gamble-dialog-end.png"));
        end.Cancel();
        await gamble.EndAsync(live, 210);
        data = await Settle(d => !d.Open().Any(e => e.Status == GambleStatus.Running));
        Check(log, live.Status == GambleStatus.Finished && live.Profit == 60 && live.Minutes >= 1, $"ended: {live.Status}, profit {live.Profit}, {live.Minutes} min");

        log.AppendLine("== Slots ==");
        GambleEntry Slot(string game, decimal moneyIn, decimal moneyOut, decimal wagered, DateTime when)
        {
            var e = new GambleEntry { Kind = GambleKind.Slots, Venue = "Casino online", Title = game, Stake = moneyIn, Return = moneyOut, Minutes = 40, Date = when, Status = GambleStatus.Finished, SettledAt = when.AddMinutes(40) };
            e.SetDetails(new GambleDetails { Provider = "Play'n GO", Wagered = wagered, Spins = 400, BiggestWin = moneyOut > moneyIn ? 48 : 6, Online = true });
            return e;
        }
        await gamble.AddAsync(Slot("Book of Dead", 100, 60, 400, today.AddHours(-3)));
        await gamble.AddAsync(Slot("Gates of Olympus", 50, 120, 200, older));
        data = await Settle(d => d.Of(GambleKind.Slots).Count() == 2);
        var sl = data.Stats(GambleKind.Slots);
        Check(log, sl.Net == 30m && sl.Rtp is { } rtp && Math.Abs(rtp - 630.0 / 600) < 1e-9, $"slots net {sl.Net}, came back {(sl.Rtp ?? 0) * 100:0.0}%");
        var slotDialog = new SessionDialogViewModel(data, GambleKind.Slots, SessionMode.Log) { Game = "Sweet Bonanza", InText = "40", OutText = "25", DurationText = "0:45", WageredText = "300" };
        Check(log, slotDialog.ResultText.Contains("95") && slotDialog.Minutes == 45, $"the session dialog sums it up: {slotDialog.ResultText}");
        Check(log, SessionDialogViewModel.ParseDuration("1h 30") == 90 && SessionDialogViewModel.ParseDuration("90") == 90 && SessionDialogViewModel.ParseDuration("2h") == 120,
            "lengths like 1h 30, 90 and 2h");
        _ = dialogs.ShowAsync(slotDialog);
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "gamble-dialog-slots.png"));
        slotDialog.Cancel();
        await Task.Delay(300);

        log.AppendLine("== Overview, limit, break ==");
        gamble.Settings.MonthlyLossLimit = 100;
        await gamble.SaveSettingsAsync();
        data = await Settle(d => d.Settings.MonthlyLossLimit == 100);
        Check(log, page.HasLimit && data.LimitUse != null, $"limit set: use {data.LimitUse:0.00}, this month {data.NetThisMonth}");
        page.Show("Overview");
        page.Overview.Period = "all";
        await Task.Delay(900);
        Check(log, page.Overview.Cards.Count == 3 && page.Overview.Points.Count > 5, $"overview: {page.Overview.Cards.Count} kinds, {page.Overview.Points.Count} chart points");
        Capture(window, Path.Combine(dir, "gamble-1-overview.png"));
        page.Show("Sports");
        await Task.Delay(900);
        Check(log, page.Sports.Breakdowns.Count >= 2, $"sports breakdowns: {string.Join(", ", page.Sports.Breakdowns.Select(b => b.Title))}");
        Capture(window, Path.Combine(dir, "gamble-3-sports.png"));
        page.Show("Slots");
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "gamble-4-slots.png"));
        page.Show("Poker");
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "gamble-2-poker.png"));
        page.Show("Limits");
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "gamble-5-limits.png"));
        var csv = GambleService.ToCsv(data);
        Check(log, csv.Split('\n').Length >= data.All.Count + 1 && csv.StartsWith("Kind,Date"), $"CSV: {csv.Split('\n').Length - 2} rows");

        await gamble.TakeBreakAsync(DateTime.Now.AddDays(1));
        await Settle(_ => page.IsOnBreak);
        Check(log, page.IsOnBreak && gamble.IsOnBreak, $"on a break {page.BreakText}");
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "gamble-6-break.png"));
        await page.AddBetAsync();
        Check(log, dialogs.Dialogs.Count == 0, "no bets while on a break");
        await gamble.EndBreakAsync();
        await Settle(_ => !page.IsOnBreak);
        Check(log, !page.IsOnBreak, "the break ended");

        var search = App.Services.GetRequiredService<SearchService>();
        Check(log, !SearchService.Filter(await search.BuildIndexAsync(), "Arsenal").Any(r => r.Page == "Gamble"), "while Gamble is off, search leaves bets out");
        settings.Current.HiddenTabs = "";
        Check(log, SearchService.Filter(await search.BuildIndexAsync(), "Arsenal").Any(r => r.Page == "Gamble" && r.Kind == "Bet"), "turned on, search finds them");
        Check(log, shell.IsVisible("Gamble"), "turning it on puts Gamble in the sidebar");

        log.AppendLine("== Dark ==");
        settings.Current.Theme = "graphite";
        await Task.Delay(900);
        page = shell.GetPage<GambleViewModel>("Gamble")!;
        page.Show("Overview");
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "gamble-7-dark.png"));
        page.Show("Sports");
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "gamble-8-dark-sports.png"));
        settings.Current.Theme = "daylight";

        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "gamble.txt"), log.ToString());
    }

    private static bool PrivacyStateHas(string keys, string key) => Core.PrivacyState.ParseTabs(keys).Contains(key);

    // ===== Online: IMDb for Watching, Steam numbers for Games =====

    private static async Task OnlineTestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        var store = App.Services.GetRequiredService<Data.DataStore>();
        var shell = vm.Shell!;
        window.WindowState = WindowState.Normal;
        window.Width = 1500;
        window.Height = 940;
        Directory.CreateDirectory(dir);

        log.AppendLine("== Watching: a film iTunes doesn't have ==");
        shell.NavigateTo("Watching");
        await Task.Delay(1500);
        var watching = shell.GetPage<WatchingViewModel>("Watching")!;
        watching.SetAddKindCommand.Execute("movie");
        watching.AddQuery = "It's All Gone Pete Tong";
        await watching.SearchOnlineCommand.ExecuteAsync(null);
        var hit = watching.SearchResults.FirstOrDefault(r => r.Title.StartsWith("It's All Gone Pete Tong", StringComparison.OrdinalIgnoreCase));
        Check(log, hit != null && hit.Year == 2004 && hit.Hit.ImdbId == "tt0388139", $"found: {hit?.Title} ({hit?.Year}) {hit?.Subtitle} — {watching.SearchResults.Count} results");
        log.AppendLine("  results: " + string.Join(" | ", watching.SearchResults.Take(6).Select(r => $"{r.Title} [{r.Hit.Source}]")));
        Capture(window, Path.Combine(dir, "watching-search.png"));
        if (hit != null)
        {
            await watching.AddResultCommand.ExecuteAsync(hit);
            await Task.Delay(800);
            var item = watching.All.FirstOrDefault(w => w.Url.Contains("tt0388139"));
            Check(log, item != null && item.Overview.Length > 40 && item.Runtime > 0 && item.Genres.Length > 0 && item.Poster != null,
                $"added with details from Wikidata / Wikipedia: {item?.Runtime} min, “{item?.Genres}”, poster {(item?.Poster?.Length ?? 0):#,0} bytes, overview: {item?.Overview[..Math.Min(80, item?.Overview.Length ?? 0)]}…");
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "watching-added.png"));
        }
        watching.SetAddKindCommand.Execute("show");
        watching.AddQuery = "Severance";
        await watching.SearchOnlineCommand.ExecuteAsync(null);
        var show = watching.SearchResults.FirstOrDefault(r => r.Title == "Severance");
        Check(log, show != null && show.Hit.Source.Contains("TVmaze") && show.Hit.Source.Contains("IMDb") && show.ExternalId.StartsWith("tvmaze:"),
            $"a show found in both: {show?.Title} [{show?.Hit.Source}] {show?.ExternalId} imdb={show?.Hit.ImdbId}");
        watching.CloseAddCommand.Execute(null);

        log.AppendLine("== Games: Steam numbers ==");
        Check(log, SteamStatsService.Pretty("ACH_WIN_100_GAMES") == "Win 100 games" && SteamStatsService.Pretty("NEW_ACHIEVEMENT_1_1") == "" && SteamStatsService.Pretty("FirstBlood") == "First blood",
            "achievement names made readable");
        var portal = new Models.Game { Title = "Portal 2", SteamAppId = 620, Platform = "PC", Status = Models.GameStatus.Completed, Color = "sky" };
        await store.AddAsync(portal);
        shell.NavigateTo("Games");
        await Task.Delay(1500);
        var games = shell.GetPage<GamesViewModel>("Games")!;

        games.Selected = games.Games.FirstOrDefault(g => g.SteamAppId == 620);
        for (int i = 0; i < 60 && (games.IsLoadingSteam || games.SteamInfo == null); i++) await Task.Delay(200);
        var s = games.SteamInfo;
        Check(log, s != null && s.HasReviews && s.ReviewPercent > 80 && s.AchievementCount > 0 && s.ReleaseDate.Length > 0,
            $"Portal 2: {s?.ReviewText} · playing now {s?.PlayersText} · {s?.PriceText} · Metacritic {s?.Metacritic} · {s?.AchievementsText} · {s?.MadeByText}");
        Check(log, s?.PlayersNow > 0, $"players right now: {s?.PlayersNow}");
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "games-steam.png"));

        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "online.txt"), log.ToString());
    }

    // ===== Portfolio =====

    private static async Task PortfolioTestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        var store = App.Services.GetRequiredService<Data.DataStore>();
        var settings = App.Services.GetRequiredService<SettingsService>();
        var dialogs = App.Services.GetRequiredService<DialogService>();
        var shell = vm.Shell!;
        window.WindowState = WindowState.Normal;
        window.Width = 1500;
        window.Height = 940;
        Directory.CreateDirectory(dir);
        var pics = Path.Combine(dir, "pictures");
        Directory.CreateDirectory(pics);
        string Pic(string name, string text, Color a, Color b)
        {
            var path = Path.Combine(pics, name);
            File.WriteAllBytes(path, DrawPicture(text, a, b));
            return path;
        }

        shell.NavigateTo("Portfolio");
        await Task.Delay(1500);
        var page = shell.GetPage<PortfolioViewModel>("Portfolio")!;
        Check(log, page.IsEmpty, "opens empty");
        Capture(window, Path.Combine(dir, "portfolio-0-empty.png"));

        // the profile
        var profileDialog = new PortfolioProfileDialogViewModel(page.Profile, null);
        profileDialog.Profile.Name = "Radoslava Petrova";
        profileDialog.Profile.Headline = "Developer and designer";
        profileDialog.Profile.Bio = "I build calm, fast desktop and web apps — and design the screens they live on.";
        profileDialog.Profile.Email = "r.petrova@mail.example";
        profileDialog.Profile.GitHub = "github.com/rpetrova";
        profileDialog.Profile.PhotoBytes = DrawCard();
        page.Profile = profileDialog.Profile;
        await store.SetSecureAsync("portfolio.profile", page.Profile.Serialize());

        // three pieces (one a draft)
        async Task<PortfolioItem> Piece(string title, string sub, string cat, string skills, string story, PortfolioStatus status, bool featured, DateTime start, DateTime end, params string[] links)
        {
            var d = new PortfolioItemDialogViewModel(null, page.Categories)
            {
                Title = title, Subtitle = sub, Category = cat, Skills = skills, Description = story, Status = status, IsFeatured = featured, StartDate = start, EndDate = end, Client = "Personal project"
            };
            d.Links.Clear();
            foreach (var l in links) d.Links.Add(new LinkRow { Label = l.Split('|')[0], Url = l.Split('|')[1] });
            var item = d.Apply();
            await store.AddAsync(item);
            return item;
        }
        var satchel = await Piece("Satchel", "A portable, encrypted organizer for Windows", "App", "C#, WPF, SQLite, WebView2",
            "## The problem\nEverything personal lived in ten apps.\n\n## What I did\n- Notes, tasks, a vault and a board in one window\n- Encrypted with **one** password\n- Runs from a flash drive",
            PortfolioStatus.Published, true, new DateTime(2026, 1, 10), new DateTime(2026, 11, 1), "Code|github.com/rpetrova/satchel", "Website|satchel.example");
        var shop = await Piece("Bakery shop", "Online orders for a local bakery", "Web", "React, Stripe", "A small shop with pickup times.", PortfolioStatus.Published, false,
            new DateTime(2025, 3, 1), new DateTime(2025, 6, 1), "Live site|bakery.example");
        var draft = await Piece("Secret redesign", "Not ready", "Design", "Figma", "Work in progress.", PortfolioStatus.Draft, false, new DateTime(2026, 9, 1), new DateTime(2026, 10, 1));
        await page.LoadAsync();
        await page.AddImageFilesAsync(page.Visible.First(i => i.Id == satchel.Id), [Pic("s1.png", "Satchel", Color.FromRgb(15, 148, 136), Color.FromRgb(8, 60, 70)),
            Pic("s2.png", "Board", Color.FromRgb(37, 99, 235), Color.FromRgb(14, 40, 90)), Pic("s3.png", "Vault", Color.FromRgb(226, 86, 11), Color.FromRgb(100, 30, 10))]);
        await page.AddImageFilesAsync(page.Visible.First(i => i.Id == shop.Id), [Pic("b1.png", "Bakery", Color.FromRgb(194, 106, 4), Color.FromRgb(90, 40, 10))]);
        await page.LoadAsync();
        Check(log, page.Visible.Count == 3 && page.Visible[0].Id == satchel.Id, $"{page.Visible.Count} pieces, the featured one first");
        Check(log, page.Visible.First(i => i.Id == satchel.Id) is { ImageCount: 3, HasCover: true }, "Satchel has 3 pictures and a cover");
        Check(log, page.Chips.Any(c => c.Key == "drafts" && c.Count == 1) && page.Chips.Any(c => c.Title == "App"), $"chips: {string.Join(", ", page.Chips.Select(c => c.Title))}");
        await Task.Delay(1200);
        Capture(window, Path.Combine(dir, "portfolio-1-grid.png"));

        // open a piece: cover, caption, viewer
        await page.OpenItemCommand.ExecuteAsync(page.Visible.First(i => i.Id == satchel.Id));
        await Task.Delay(900);
        Check(log, page.IsOpen && page.Images.Count == 3 && page.Images[0].IsCover && page.CoverImage != null, "the piece opens with its gallery and full-size cover");
        await page.SetCoverCommand.ExecuteAsync(page.Images[1]);
        Check(log, page.Open!.CoverId == page.Images[1].Id && page.Images[1].IsCover && !page.Images[0].IsCover, "another picture becomes the cover");
        page.Images[2].Caption = "The vault, unlocked";
        await store.RunAsync(db =>
        {
            var row = new PortfolioImage { Id = page.Images[2].Id, Caption = "The vault, unlocked" };
            db.Attach(row);
            db.Entry(row).Property(nameof(PortfolioImage.Caption)).IsModified = true;
            db.SaveChanges();
        });
        await Task.Delay(600);
        Capture(window, Path.Combine(dir, "portfolio-2-piece.png"));
        await page.ViewImageCommand.ExecuteAsync(page.Images[2]);
        await Task.Delay(700);
        Check(log, page.IsViewing && page.ViewingImage != null, "a picture opens large");
        Capture(window, Path.Combine(dir, "portfolio-3-viewer.png"));
        page.CloseImageCommand.Execute(null);
        page.CloseItemCommand.Execute(null);

        // the dialogs
        var itemDialog = new PortfolioItemDialogViewModel(page.Visible.First(i => i.Id == shop.Id), page.Categories);
        _ = dialogs.ShowAsync(itemDialog);
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "portfolio-dialog-item.png"));
        itemDialog.Cancel();
        var pd = new PortfolioProfileDialogViewModel(page.Profile, async () => await Task.FromResult<CvPerson?>(new CvPerson { FullName = "X" }));
        _ = dialogs.ShowAsync(pd);
        await Task.Delay(700);
        Capture(window, Path.Combine(dir, "portfolio-dialog-profile.png"));
        pd.Cancel();
        await Task.Delay(300);

        // the website
        var site = Path.Combine(dir, "site");
        int written = await page.ExportSiteToAsync(site);
        var index = File.ReadAllText(Path.Combine(site, "index.html"));
        Check(log, File.Exists(Path.Combine(site, "style.css")) && File.Exists(Path.Combine(site, "work", "satchel.html")) && File.Exists(Path.Combine(site, "images", "satchel-2.jpg"))
            && File.Exists(Path.Combine(site, "images", "me.jpg")), $"the site: {written} files (index, style, a page per piece, pictures)");
        Check(log, index.Contains("Satchel") && index.Contains("Bakery shop") && !index.Contains("Secret redesign"), "the home page lists published work only (no drafts)");
        var work = File.ReadAllText(Path.Combine(site, "work", "satchel.html"));
        Check(log, work.Contains("<h2 id=\"the-problem\">The problem</h2>") && work.Contains("<strong>one</strong>") && work.Contains("satchel-2.jpg") && work.Contains("The vault, unlocked"),
            "a piece's page: the Markdown story, the cover, captions");

        // the PDF
        var pdf = Path.Combine(dir, "portfolio.pdf");
        bool ok = await page.ExportPdfToAsync(pdf);
        int pages = ok ? System.Text.RegularExpressions.Regex.Matches(Encoding.Latin1.GetString(File.ReadAllBytes(pdf)), @"/Type\s*/Page[^s]").Count : 0;
        Check(log, ok && pages >= 3, $"the PDF: {(ok ? new FileInfo(pdf).Length.ToString("#,0") + " bytes" : "failed")}, {pages} pages (you, then a page per piece)");

        var idx = await App.Services.GetRequiredService<SearchService>().BuildIndexAsync();
        Check(log, SearchService.Filter(idx, "satchel").Any(r => r.Kind == "Work") && !SearchService.Filter(idx, "redesign").Any(r => r.Kind == "Work" && r.Title == "Secret redesign") == false,
            "search finds portfolio pieces (drafts too — they're yours)");

        // the CV takes a piece from the portfolio
        shell.NavigateTo("CV");
        await Task.Delay(1200);
        var cv = shell.GetPage<CvViewModel>("CV")!;
        if (!cv.HasCurrent) await cv.NewCvCommand.ExecuteAsync(null);
        var import = cv.ImportFromPortfolioCommand.ExecuteAsync(null);
        PickDialogViewModel? pick = null;
        for (int i = 0; i < 30 && pick == null; i++) { pick = dialogs.Dialogs.OfType<PickDialogViewModel>().LastOrDefault(); await Task.Delay(100); }
        Check(log, pick != null, "the CV asks which piece");
        var option = pick?.GetType().GetField("_all", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(pick) as List<PickOption>;
        pick?.Close(option?.FirstOrDefault(o => o.Value is PortfolioItem pi && pi.Title == "Satchel"));
        await import;
        var projects = cv.Content?.Sections.FirstOrDefault(s => s.Kind == CvSectionKind.Projects);
        Check(log, projects?.Entries.FirstOrDefault()?.Title == "Satchel" && projects.Entries[0].Link.Contains("github.com"), "the CV's Projects gets it, with its link");

        shell.NavigateTo("Portfolio");
        settings.Current.Theme = "graphite";
        await Task.Delay(1200);
        Capture(window, Path.Combine(dir, "portfolio-4-dark.png"));
        settings.Current.Theme = "daylight";

        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "portfolio.txt"), log.ToString());
    }

    private static byte[] DrawPicture(string text, Color a, Color b)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(a, b, 35), null, new Rect(0, 0, 1200, 750));
            for (int i = 0; i < 6; i++)
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), null, new Rect(120 + i * 150, 420 - i * 30, 110, 190 + i * 30), 14, 14);
            var ft = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), 92, Brushes.White, 1);
            dc.DrawText(ft, new Point(110, 150));
        }
        var rtb = new RenderTargetBitmap(1200, 750, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    // ===== CV builder =====

    private static async Task CvTestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        var settings = App.Services.GetRequiredService<SettingsService>();
        var shell = vm.Shell!;
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 940;
        Directory.CreateDirectory(dir);

        shell.NavigateTo("CV");
        await Task.Delay(1500);
        var page = shell.GetPage<CvViewModel>("CV")!;
        Check(log, page.IsEmpty && !page.HasCurrent, "opens with no CV");
        Capture(window, Path.Combine(dir, "cv-0-empty.png"));
        await page.NewCvCommand.ExecuteAsync(null);
        await Task.Delay(800);
        Check(log, page.HasCurrent && page.Content!.Sections.Count == 4, $"a new CV has {page.Content?.Sections.Count} starter sections");

        // a full CV
        var c = page.Content!;
        var p = c.Person;
        p.FullName = "Radoslava Petrova"; p.Headline = "Software developer"; p.Email = "r.petrova@mail.example"; p.Phone = "+359 88 123 4567";
        p.Location = "Sofia, Bulgaria"; p.LinkedIn = "linkedin.com/in/rpetrova"; p.GitHub = "github.com/rpetrova"; p.Extra = "Driving licence B · Open to remote work";
        c.Summary = "Developer with six years of building desktop and web apps in C# and TypeScript. I like clean interfaces, fast software and teams that ship.";
        page.Current!.Photo = DrawCard();
        var exp = c.Sections.First(s => s.Kind == CvSectionKind.Experience);
        exp.Entries.Clear();
        exp.Entries.Add(new CvEntry { SectionKind = CvSectionKind.Experience, Title = "Senior developer", Org = "Northwind Software", Location = "Sofia", Start = "Mar 2022", Current = true,
            Description = "- Led the rewrite of the desktop client in .NET 8 (WPF)\n- Cut start-up time from 9 s to 1.5 s\n- Mentored three junior developers" });
        exp.Entries.Add(new CvEntry { SectionKind = CvSectionKind.Experience, Title = "Developer", Org = "Contoso Labs", Location = "Plovdiv", Start = "Jun 2019", End = "Feb 2022",
            Description = "Built and maintained internal tools.\n- Payments dashboard in React\n- Reporting service in ASP.NET Core" });
        var edu = c.Sections.First(s => s.Kind == CvSectionKind.Education);
        edu.Entries.Clear();
        edu.Entries.Add(new CvEntry { SectionKind = CvSectionKind.Education, Title = "BSc Computer Science", Org = "Sofia University", Start = "2015", End = "2019" });
        var skills = c.Sections.First(s => s.Kind == CvSectionKind.Skills);
        skills.Entries.Clear();
        foreach (var (name, level) in new[] { ("C# / .NET", 5), ("WPF", 5), ("TypeScript", 4), ("SQL", 4), ("Docker", 3), ("Figma", 2) })
            skills.Entries.Add(new CvEntry { SectionKind = CvSectionKind.Skills, Title = name, Level = level });
        var langs = c.Sections.First(s => s.Kind == CvSectionKind.Languages);
        langs.Entries.Clear();
        langs.Entries.Add(new CvEntry { SectionKind = CvSectionKind.Languages, Title = "Bulgarian", LevelText = "Native" });
        langs.Entries.Add(new CvEntry { SectionKind = CvSectionKind.Languages, Title = "English", LevelText = "Fluent (C2)" });
        page.AddSectionCommand.Execute(page.AddableSections.First(o => o.Value is CvSectionKind.Projects));
        var proj = c.Sections.First(s => s.Kind == CvSectionKind.Projects);
        proj.Entries[0].Title = "Satchel"; proj.Entries[0].Org = "Personal project"; proj.Entries[0].Start = "2026";
        proj.Entries[0].Description = "A portable, encrypted personal organizer for Windows."; proj.Entries[0].Link = "github.com/rpetrova/satchel";
        page.AddSectionCommand.Execute(page.AddableSections.First(o => o.Value is CvSectionKind.Interests));
        var hobbies = c.Sections.First(s => s.Kind == CvSectionKind.Interests);
        hobbies.Entries[0].Title = "Climbing";
        hobbies.Entries.Add(new CvEntry { SectionKind = CvSectionKind.Interests, Title = "Chess" });
        Check(log, !page.AddableSections.Any(o => o.Value is CvSectionKind.Projects) && page.AddableSections.Any(o => o.Value is CvSectionKind.Custom), "a kind added once leaves the Add menu (except More)");
        await Task.Delay(1200);
        await page.FlushAsync();

        var reread = await App.Services.GetRequiredService<Data.DataStore>().RunAsync(db => db.Resumes.First(r => r.Id == page.Current!.Id));
        var back = CvContent.Parse(reread.ContentJson);
        Check(log, back.Person.FullName == "Radoslava Petrova" && back.Sections.Count == 6 && back.Sections.First(s => s.Kind == CvSectionKind.Skills).Entries.Count == 6,
            $"saved and read back: {back.Sections.Count} sections");
        Check(log, back.Sections.All(s => s.Entries.All(e => e.SectionKind == s.Kind)), "entries know their section after reading back");
        var body = page.PreviewBody();
        Check(log, body.Contains("Senior developer") && body.Contains("<li>Cut start-up time from 9 s to 1.5 s</li>") && body.Contains("dot on") && body.Contains("Mar 2022 – Present"),
            "the page has the jobs, bullet points, skill dots and “Present”");
        var md = CvRenderer.Markdown(c);
        Check(log, md.StartsWith("# Radoslava Petrova") && md.Contains("### Senior developer — Northwind Software, Sofia") && md.Contains("- C# / .NET — ●●●●●"), "the Markdown version");

        foreach (var tpl in new[] { "modern", "classic", "compact", "minimal" })
        {
            page.SetTemplateCommand.Execute(tpl);
            page.SetAccentCommand.Execute(tpl switch { "classic" => "blue", "compact" => "slate", "minimal" => "terracotta", _ => "teal" });
            if (tpl == "classic") page.SetFontCommand.Execute("serif"); else page.SetFontCommand.Execute("sans");
            await Task.Delay(2600);
            Capture(window, Path.Combine(dir, $"cv-{tpl}.png"));
            if (FindVisuals<Microsoft.Web.WebView2.Wpf.WebView2>(window).FirstOrDefault(w => w.IsVisible) is { CoreWebView2: { } core })
            {
                await using var fs = File.Create(Path.Combine(dir, $"cv-{tpl}.page.png"));
                await core.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, fs);
            }
            var pdf = Path.Combine(dir, $"cv-{tpl}.pdf");
            bool ok = await page.ExportPdfToAsync(pdf);
            var head = ok && File.Exists(pdf) ? Encoding.ASCII.GetString(File.ReadAllBytes(pdf), 0, 5) : "";
            int pages = ok ? System.Text.RegularExpressions.Regex.Matches(Encoding.Latin1.GetString(File.ReadAllBytes(pdf)), @"/Type\s*/Page[^s]").Count : 0;
            Check(log, ok && head == "%PDF-" && pages >= 1, $"{tpl}: PDF {(ok ? new FileInfo(pdf).Length.ToString("#,0") + " bytes" : "failed")}, {pages} page(s)");
        }

        // a live edit reaches the page without a reload
        page.SetTemplateCommand.Execute("modern");
        await Task.Delay(1500);
        p.Headline = "Senior software developer";
        await Task.Delay(1200);
        if (FindVisuals<Microsoft.Web.WebView2.Wpf.WebView2>(window).FirstOrDefault(w => w.IsVisible) is { CoreWebView2: { } live })
        {
            var text = await live.ExecuteScriptAsync("document.querySelector('.headline') && document.querySelector('.headline').textContent");
            Check(log, text.Contains("Senior software developer"), $"the preview shows the edit: {text}");
        }

        // the PDF opens in the File vault's viewer
        var files = App.Services.GetRequiredService<FileVault>();
        var result = await files.AddFilesAsync([Path.Combine(dir, "cv-modern.pdf")]);
        Check(log, result.Added.Count == 1, "the PDF goes into the File vault");
        shell.NavigateTo("Files");
        await Task.Delay(1500);
        var fv = shell.GetPage<FilesViewModel>("Files")!;
        await fv.LoadAsync();
        await fv.OpenPreviewCommand.ExecuteAsync(fv.Visible.First(f => f.FileName == "cv-modern.pdf"));
        await Task.Delay(8000);
        if (FindVisuals<Microsoft.Web.WebView2.Wpf.WebView2>(window).FirstOrDefault(w => w.IsVisible) is { CoreWebView2: { } pv })
        {
            await using var fs = File.Create(Path.Combine(dir, "cv-modern.pdf-view.png"));
            await pv.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, fs);
        }
        fv.ClosePreviewCommand.Execute(null);

        // narrow window: edit or preview
        shell.NavigateTo("CV");
        window.Width = 1180;
        await Task.Delay(1200);
        Check(log, page.IsNarrow && page.ShowEditor && !page.ShowPreview, "a narrow window shows the editor alone");
        Capture(window, Path.Combine(dir, "cv-narrow-edit.png"));
        page.SetPaneCommand.Execute("preview");
        await Task.Delay(2200);
        Check(log, !page.ShowEditor && page.ShowPreview, "and the page alone when asked");
        Capture(window, Path.Combine(dir, "cv-narrow-preview.png"));
        page.SetPaneCommand.Execute("edit");
        window.Width = 1600;

        settings.Current.Theme = "graphite";
        await Task.Delay(1500);
        Capture(window, Path.Combine(dir, "cv-dark.png"));
        settings.Current.Theme = "daylight";

        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "cv.txt"), log.ToString());
    }

    /// <summary>The PDF viewer in the File vault: does the page render, and when?</summary>
    private static async Task PdfProbeAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        var log = new StringBuilder();
        var shell = vm.Shell!;
        window.WindowState = WindowState.Normal;
        window.Width = 1440;
        window.Height = 900;
        Directory.CreateDirectory(dir);
        var pdf = Path.Combine(dir, "probe.pdf");
        File.WriteAllBytes(pdf, MakePdf(["Probe page", "If you can read this, the PDF viewer works."]));
        shell.NavigateTo("Files");
        await Task.Delay(1500);
        var page = shell.GetPage<FilesViewModel>("Files")!;
        await page.ImportFilesAsync([pdf]);
        var file = page.Visible.First(f => f.FileName == "probe.pdf");
        await page.OpenPreviewCommand.ExecuteAsync(file);
        foreach (var wait in new[] { 2000, 3000, 5000 })
        {
            await Task.Delay(wait);
            if (FindVisuals<Microsoft.Web.WebView2.Wpf.WebView2>(window).FirstOrDefault(w => w.IsVisible) is not { CoreWebView2: { } core }) { log.AppendLine("no web view"); continue; }
            var type = await core.ExecuteScriptAsync("document.contentType");
            var embeds = await core.ExecuteScriptAsync("document.querySelectorAll('embed').length");
            var html = await core.ExecuteScriptAsync("document.documentElement.outerHTML.slice(0, 300)");
            log.AppendLine($"after +{wait} ms: src={core.Source} title={core.DocumentTitle} type={type} embeds={embeds}\n  html={html}");
            await using var fs = File.Create(Path.Combine(dir, $"pdf-{wait}.png"));
            await core.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, fs);
        }
        Capture(window, Path.Combine(dir, "pdf-window.png"));
        File.WriteAllText(Path.Combine(dir, "pdf.txt"), log.ToString());
    }

    private static byte[] ReadShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return ms.ToArray();
    }

    private static int IndexOf(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle);

    /// <summary>Small real files of every kind the vault knows (plus one that's too big).</summary>
    private static Dictionary<string, string> MakeVaultFixtures(string dir)
    {
        Directory.CreateDirectory(dir);
        var files = new Dictionary<string, string>();
        void Put(string name, byte[] bytes) { var p = Path.Combine(dir, name); File.WriteAllBytes(p, bytes); files[name] = p; }
        void Text(string name, string text) => Put(name, Encoding.UTF8.GetBytes(text));

        Text("work.ovpn", "client\ndev tun\nproto udp\nremote vpn.example-corp.net 1194\nresolv-retry infinite\nnobind\npersist-key\npersist-tun\nremote-cert-tls server\ncipher AES-256-GCM\nverb 3\n<ca>\n-----BEGIN CERTIFICATE-----\nMIIBszCCAVmgAwIBAgIUQ2F0YWxvZ0NBMB4XDTI2MTExMjAwMDAwMFoXDTM2MTEx\n-----END CERTIFICATE-----\n</ca>\n");
        Text("wg0.conf", "[Interface]\nPrivateKey = yAnz5TF+lXXJte14tji3zlMNq+hd2rYUIgJBgB3fBmk=\nAddress = 10.0.0.2/32\nDNS = 1.1.1.1\n\n[Peer]\nPublicKey = xTIBA5rboUvnH4htodjb6e697QjLERt1NAB4mZqp8Dg=\nEndpoint = home.example.net:51820\nAllowedIPs = 0.0.0.0/0\n");
        Text("server.pem", "-----BEGIN PRIVATE KEY-----\nMIIEvQIBADANBgkqhkiG9w0BAQEFAASCBKcwggSjAgEAAoIBAQC7VJTUt9Us8cKj\nMzEfYyjiWA4R4/M2bS1GB4t7NXp98C3SC6dVMvDuictGeurT8jNbvJZHtCSuYEvu\n-----END PRIVATE KEY-----\n");
        Text("notes.txt", string.Join("\n", Enumerable.Range(1, 30).Select(i => $"Line {i}: the router admin page is at 192.168.1.1 — keep the backup codes with the ID scan.")));
        Text("budget.csv", "Month,Rent,Food,Transport\nSeptember,650,320,64\nOctober,650,298,71\nNovember,650,341,58\n");
        Put("id-card.png", DrawCard());
        Put("contract.pdf", MakePdf(["Rental contract", "Between the landlord and the tenant.", "Monthly rent: 650 EUR. Deposit: 1300 EUR.", "Signed in Sofia, 1 November 2026."]));
        Put("letter.docx", MakeDocx(["Dear landlord,", "Please find the signed contract attached.", "Kind regards, R."]));
        Put("chime.wav", MakeWav());
        using (var zipStream = new MemoryStream())
        {
            using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (n, t) in new[] { ("readme.txt", "Backup of the router settings."), ("config/router.cfg", "ssid=Home\nchannel=6\n") })
                {
                    using var w = new StreamWriter(zip.CreateEntry(n).Open());
                    w.Write(t);
                }
            }
            Put("bundle.zip", zipStream.ToArray());
        }
        var random = new byte[3000];
        new Random(7).NextBytes(random);
        random[0] = 0; // binary for sure
        Put("blob.bin", random);
        var big = Path.Combine(dir, "too-big.iso");
        using (var fs = File.Create(big)) fs.SetLength(FileVault.MaxFileSize + 1024 * 1024);
        files["too-big.iso"] = big;
        return files;
    }

    private static byte[] DrawCard()
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x1E, 0x6F, 0x9F)), null, new Rect(0, 0, 640, 400), 28, 28);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xF2, 0xC1, 0x4E)), null, new Point(150, 200), 90, 90);
            var ft = new FormattedText("IDENTITY CARD", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), 34, Brushes.White, 1);
            dc.DrawText(ft, new Point(270, 120));
            var ft2 = new FormattedText("No. 645 112 389", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 24, Brushes.White, 1);
            dc.DrawText(ft2, new Point(270, 180));
        }
        var rtb = new RenderTargetBitmap(640, 400, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>A one-page PDF with a few lines of text (Helvetica), with a correct cross-reference table.</summary>
    internal static byte[] MakePdf(IReadOnlyList<string> lines)
    {
        var content = new StringBuilder("BT /F1 22 Tf 72 770 Td (" + lines[0] + ") Tj /F1 13 Tf");
        foreach (var line in lines.Skip(1)) content.Append(" 0 -28 Td (" + line.Replace("(", "\\(").Replace(")", "\\)") + ") Tj");
        content.Append(" ET");
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        };
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(sb.ToString()));
            sb.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        int xref = Encoding.ASCII.GetByteCount(sb.ToString());
        sb.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) sb.Append($"{o:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    private static byte[] MakeDocx(IReadOnlyList<string> paragraphs)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Entry(string name, string xml)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                w.Write(xml);
            }
            Entry("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>");
            Entry("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
            Entry("word/document.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>"
                + string.Concat(paragraphs.Select(p => $"<w:p><w:r><w:t xml:space=\"preserve\">{System.Security.SecurityElement.Escape(p)}</w:t></w:r></w:p>")) + "</w:body></w:document>");
        }
        return ms.ToArray();
    }

    /// <summary>Half a second of a soft two-note chime (8 kHz, 16-bit mono WAV).</summary>
    private static byte[] MakeWav()
    {
        const int rate = 8000;
        int samples = rate / 2;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + samples * 2); w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(samples * 2);
        for (int i = 0; i < samples; i++)
        {
            double t = (double)i / rate, f = i < samples / 2 ? 660 : 880;
            w.Write((short)(Math.Sin(2 * Math.PI * f * t) * 6000 * Math.Exp(-3 * (t % 0.25))));
        }
        w.Flush();
        return ms.ToArray();
    }
}
#endif
