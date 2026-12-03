#if DEBUG
using System.IO;
using System.Text;
using System.Text.Json;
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
/// Version 1.5.1 checks (<c>--debug-v151-test &lt;dir&gt;</c>): the nineteen new dashboard widgets — each filled from made-up data,
/// none turned on by itself, what they do from the dashboard (Watched with Undo, Study, put money aside, a timer, a backup), the
/// GitHub releases read for every repository, private tabs and the Gamble switch, and screenshots.
/// Made-up names only (the repo is public).
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly string[] Keys151 =
    [
        "subscriptions", "networth", "goals", "budgets", "watching", "feeds", "flashcards", "photo", "bookmarks", "recipe", "snippets",
        "bucket", "github", "spins", "invoices", "timers", "boards", "year", "backup"
    ];

    private static int _show151;

    private static async Task V151TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1900;
        window.Height = 1150;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.HiddenTabs = "";
        settings.Current.ConfirmDeletes = true;
        settings.Current.AutoLockMinutes = 0;
        settings.Current.Currency = "EUR";
        await Task.Delay(300);
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("Made-up data for every widget", () => Seed151Async(log)),
                     ("Every new widget on the dashboard", () => Widgets151Async(window, vm, dir, log)),
                     ("GitHub: every repository's releases", () => GitHub151Async(log)),
                     ("Acting from the widgets", () => Actions151Async(window, vm, dir, log)),
                     ("Private tabs and the Gamble switch", () => Privacy151Async(vm, log)),
                     ("Screenshots", () => Shots151Async(window, vm, dir, log)),
                 })
        {
            if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v151-only").Skip(1).FirstOrDefault() is { } only
                && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            File.WriteAllText(Path.Combine(dir, "v151.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v151.txt"), log.ToString());
    }

    // ===== made-up data =====

    private static byte[] Png151(int w, int h, Color a, Color b)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawRectangle(new LinearGradientBrush(a, b, 35), null, new Rect(0, 0, w, h));
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    private static async Task Seed151Async(StringBuilder log)
    {
        var store = Svc<DataStore>();
        var today = DateTime.Today;

        // subscriptions (and a bill, which stays out)
        Subscription Sub(string name, decimal amount, BillingCycle cycle, int dueIn, string category, string currency = "EUR", bool auto = false) =>
            new() { Name = name, Amount = amount, Cycle = cycle, NextDue = today.AddDays(dueIn), Category = category, Currency = currency, AutoPay = auto, Kind = MoneyKind.Subscription };
        await store.AddRangeAsync(new[]
        {
            Sub("StreamBox", 15, BillingCycle.Monthly, 2, "Streaming"),
            Sub("TuneHub", 10, BillingCycle.Monthly, -1, "Music"),
            Sub("PixelSuite", 60, BillingCycle.Monthly, 10, "Software", auto: true),
            Sub("Iron Gym", 35, BillingCycle.Monthly, 20, "Gym"),
            Sub("CloudDrive", 120, BillingCycle.Yearly, 100, "Cloud"),
            Sub("Chat Helper", 20, BillingCycle.Monthly, 5, "Software", "USD"),
            new Subscription { Name = "Power company", Amount = 70, Kind = MoneyKind.Bill, NextDue = today.AddDays(3), Category = "Utilities" }
        });

        // the ledger: three accounts, a few entries, a budget and a goal
        var ledger = Svc<Ledger>();
        await ledger.SeedAsync();
        var everyday = new MoneyAccount { Name = "Everyday", Type = MoneyAccountType.Checking, Opening = 1000, OpeningDate = today.AddDays(-90), IsDefault = true, SortOrder = 0, Color = "teal" };
        var savings = new MoneyAccount { Name = "Savings", Type = MoneyAccountType.Savings, Opening = 5000, OpeningDate = today.AddDays(-90), SortOrder = 1, Color = "green" };
        var card = new MoneyAccount { Name = "Card", Type = MoneyAccountType.CreditCard, Opening = 0, OpeningDate = today.AddDays(-90), CreditLimit = 2000, SortOrder = 2, Color = "orange" };
        foreach (var a in new[] { everyday, savings, card }) await ledger.SaveAsync(a);
        var data = await ledger.LoadAsync();
        foreach (var a in data.Accounts.Where(a => a.Id != everyday.Id && a.Id != savings.Id && a.Id != card.Id).ToList())
        {
            a.IsArchived = true; // whatever the first run made: out of the way
            await ledger.SaveAsync(a);
        }
        var groceries = data.FindCategory("Groceries") ?? data.CategoriesFor(EntryDirection.Expense).First();
        var monthStart = data.MonthStart(today);
        await ledger.AddAsync(new EntryDraft { Date = today, Amount = 120, Direction = EntryDirection.Expense, AccountId = everyday.Id, CategoryId = groceries.Id, Note = "Weekly shop" });
        await ledger.AddAsync(new EntryDraft { Date = today, Amount = 300, Direction = EntryDirection.Expense, AccountId = card.Id, Note = "New boots" });
        await ledger.AddAsync(new EntryDraft { Date = monthStart.AddDays(-10), Amount = 500, Direction = EntryDirection.Income, AccountId = everyday.Id, Note = "Side job" });
        await ledger.SaveAsync(new MoneyBudget { CategoryId = groceries.Id, Amount = 300, IsActive = true });
        await ledger.SaveAsync(new MoneyGoal { Name = "New laptop", Target = 1500, Saved = 600, TargetDate = today.AddMonths(6), Color = "sky" });

        // Watching: a show part-way through (one episode airs in three days) and a movie
        string Day(int d) => today.AddDays(d).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var episodes = new List<Episode>
        {
            new() { Season = 1, Number = 1, Title = "First", Airdate = Day(-30), Watched = true },
            new() { Season = 1, Number = 2, Title = "Second", Airdate = Day(-23) },
            new() { Season = 1, Number = 3, Title = "Third", Airdate = Day(-16) },
            new() { Season = 1, Number = 4, Title = "Fourth", Airdate = Day(3) },
        };
        var show = new WatchItem { Title = "Harbour Lights", Kind = WatchKind.Show, Status = WatchStatus.Watching, EpisodesJson = JsonSerializer.Serialize(episodes), Color = "sky", LastWatchedAt = DateTime.Now.AddDays(-2) };
        await store.AddAsync(show);
        _show151 = show.Id;
        await store.AddAsync(new WatchItem { Title = "Paper Moon Run", Kind = WatchKind.Movie, Status = WatchStatus.Watching, Runtime = 112, Color = "amber" });

        // feeds: two posts not read, one read, an episode
        var blog = new Feed { Title = "Made-up Blog", Url = "https://feeds.example.invalid/blog.xml", Kind = FeedKind.Articles, Color = "orange" };
        var cast = new Feed { Title = "Made-up Cast", Url = "https://feeds.example.invalid/cast.xml", Kind = FeedKind.Podcast, Color = "teal" };
        await store.AddRangeAsync(new[] { blog, cast });
        await store.AddRangeAsync(new[]
        {
            new FeedItem { FeedId = blog.Id, Guid = "b1", Title = "Ten small habits", PublishedAt = DateTime.Now.AddHours(-3), Link = "https://example.invalid/1" },
            new FeedItem { FeedId = blog.Id, Guid = "b2", Title = "Why the ferry runs late", PublishedAt = DateTime.Now.AddDays(-1), Link = "https://example.invalid/2" },
            new FeedItem { FeedId = blog.Id, Guid = "b3", Title = "Old news", PublishedAt = DateTime.Now.AddDays(-9), IsRead = true },
            new FeedItem { FeedId = cast.Id, Guid = "c1", Title = "Episode 12: Lighthouses", PublishedAt = DateTime.Now.AddHours(-30), EnclosureUrl = "https://example.invalid/ep12.mp3", EnclosureType = "audio/mpeg", Duration = 1800 },
        });

        // flashcards: two due, one new; reviews yesterday and today
        var deck = new Deck { Name = "Spanish words", Color = "red", NewPerDay = 20 };
        await store.AddAsync(deck);
        var cards = new[]
        {
            new Flashcard { DeckId = deck.Id, Front = "el puerto", Back = "the harbour", State = CardState.Review, DueAt = DateTime.Now.AddDays(-1), IntervalDays = 3 },
            new Flashcard { DeckId = deck.Id, Front = "la ola", Back = "the wave", State = CardState.Review, DueAt = DateTime.Now.AddHours(-2), IntervalDays = 2 },
            new Flashcard { DeckId = deck.Id, Front = "el faro", Back = "the lighthouse", State = CardState.New },
        };
        await store.AddRangeAsync(cards);
        await store.AddRangeAsync(new[]
        {
            new ReviewLog { CardId = cards[0].Id, DeckId = deck.Id, ReviewedAt = DateTime.Now.AddDays(-1), Grade = 3 },
            new ReviewLog { CardId = cards[1].Id, DeckId = deck.Id, ReviewedAt = today.AddMinutes(5) > DateTime.Now ? DateTime.Now : today.AddMinutes(5), Grade = 3 },
        });

        // a photo taken on this day three years ago (and one from another day)
        var png = Png151(480, 320, Color.FromRgb(0x2A, 0x78, 0xD6), Color.FromRgb(0x1B, 0xAF, 0x7A));
        await store.AddAsync(new Photo { Caption = "Ferry at dawn", FileName = "ferry.png", Data = png, Thumb = png, Width = 480, Height = 320, Size = png.Length, TakenAt = today.AddYears(-3).AddHours(9) });
        var other = Png151(320, 320, Color.FromRgb(0xEB, 0x68, 0x34), Color.FromRgb(0xED, 0xA1, 0x00));
        await store.AddAsync(new Photo { Caption = "Orange wall", FileName = "wall.png", Data = other, Thumb = other, Width = 320, Height = 320, Size = other.Length, TakenAt = today.AddDays(-40), IsFavorite = true });

        // bookmarks: three starred, one to read later
        await store.AddRangeAsync(new[]
        {
            new Bookmark { Url = "https://docs.example.invalid/start", Title = "Team docs", IsFavorite = true, SortOrder = 0, Color = "sky" },
            new Bookmark { Url = "https://mail.example.invalid", Title = "", IsFavorite = true, SortOrder = 1, Color = "teal" },
            new Bookmark { Url = "https://maps.example.invalid/harbour", Title = "Harbour map", IsFavorite = true, SortOrder = 2 },
            new Bookmark { Url = "https://long-read.example.invalid/essay", Title = "A long essay", IsReadLater = true },
        });

        // recipes: a favourite never made, and one made three days ago (not suggested again so soon)
        await store.AddRangeAsync(new[]
        {
            new Recipe { Title = "Shakshuka", IsFavorite = true, Rating = 4.5, PrepMinutes = 10, CookMinutes = 20, Course = "Breakfast", Cuisine = "North African" },
            new Recipe { Title = "Lentil soup", Rating = 4, PrepMinutes = 15, CookMinutes = 40, CookedCount = 6, LastCookedAt = today.AddDays(-3) },
        });

        // snippets: a starred command, a prompt with a blank
        await store.AddRangeAsync(new[]
        {
            new Snippet { Title = "Undo the last commit", Body = "git reset --soft HEAD~1", Kind = SnippetKind.Command, IsFavorite = true },
            new Snippet { Title = "Explain simply", Body = "Explain this for {{audience}}:\n", Kind = SnippetKind.Prompt, UseCount = 5 },
        });

        // bucket list: one done this year, one on the go, one planned, one a dream
        await store.AddRangeAsync(new[]
        {
            new BucketItem { Title = "Swim in the sea in winter", Status = BucketStatus.Done, DoneAt = today, Emoji = "🌊" },
            new BucketItem { Title = "Learn to sail", Status = BucketStatus.Doing, Color = "sky" },
            new BucketItem { Title = "Walk the coast path", Status = BucketStatus.Planned, TargetDate = today.AddDays(60), Color = "green" },
            new BucketItem { Title = "See the northern lights", Status = BucketStatus.Dream, Color = "teal" },
        });

        // boards: a clean one with a string, and a corkboard
        var trip = new Board { Name = "Trip plan" };
        var cork = new Board { Name = "The case", Style = "cork" };
        await store.AddRangeAsync(new[] { trip, cork });
        var n1 = new StickyNote { BoardId = trip.Id, Text = "Ferry times", X = 80, Y = 80, Width = 220, Height = 160, Color = "yellow" };
        var n2 = new StickyNote { BoardId = trip.Id, Text = "Where to sleep", X = 420, Y = 140, Width = 220, Height = 200, Color = "pink" };
        var n3 = new StickyNote { BoardId = trip.Id, Text = "Packing", X = 200, Y = 420, Width = 260, Height = 180, Color = "green" };
        var c1 = new StickyNote { BoardId = cork.Id, Text = "Clue", X = 60, Y = 60, Width = 200, Height = 200, Color = "blue" };
        var c2 = new StickyNote { BoardId = cork.Id, Text = "Suspect", X = 520, Y = 260, Width = 200, Height = 200, Color = "orange" };
        await store.AddRangeAsync(new[] { n1, n2, n3, c1, c2 });
        await store.AddRangeAsync(new[] { new BoardLink { BoardId = trip.Id, FromId = n1.Id, ToId = n2.Id }, new BoardLink { BoardId = cork.Id, FromId = c1.Id, ToId = c2.Id } });

        // invoices: a section for them, one due soon, one overdue, one paid
        var vault = Svc<FileVault>();
        await store.AddAsync(new VaultSection { Name = "Power bills", IsInvoices = true, Color = "amber" });
        byte[] Pdf(string text) => Encoding.ASCII.GetBytes("%PDF-1.4\n% " + text + "\n%%EOF\n");
        async Task Invoice(string file, VaultInvoice inv)
        {
            var (f, _) = await vault.AddBytesAsync(Pdf(file), file, "Power bills");
            f.InvoiceJson = inv.ToJson();
            await store.UpdateAsync(f);
        }
        await Invoice("Power November.pdf", new VaultInvoice { Issuer = "Northwind Energy", AmountText = "45.20", IssuedOn = today.AddDays(-5), DueOn = today.AddDays(3) });
        await Invoice("Power October.pdf", new VaultInvoice { Issuer = "Northwind Energy", AmountText = "41.30", IssuedOn = today.AddDays(-35), DueOn = today.AddDays(-2) });
        await Invoice("Power September.pdf", new VaultInvoice { Issuer = "Northwind Energy", AmountText = "39.90", IssuedOn = today.AddDays(-65), DueOn = today.AddDays(-50), PaidOn = today.AddDays(-52) });

        // Spin & Go: a bankroll with games today and earlier this month
        var gamble = Svc<GambleService>();
        var bankroll = new SpinBankroll { Name = "Main roll", Site = "PokerStars", Currency = "USD", Start = 20, StartedAt = today.AddDays(-20), Goal = 100, SortOrder = 0, Color = "teal" };
        await gamble.AddBankrollAsync(bankroll);
        async Task Session(DateTime day, params bool[] wins)
        {
            var e = new GambleEntry { Kind = GambleKind.Poker, Status = GambleStatus.Finished, Venue = "PokerStars", Date = day, SettledAt = day.AddHours(1), Minutes = 60, BankrollId = bankroll.Id };
            e.SetDetails(new GambleDetails { Format = Spins.Standard, Online = true });
            await gamble.AddAsync(e);
            int i = 0;
            foreach (var win in wins)
                await gamble.AddGameAsync(e, new PokerGame
                {
                    Format = Spins.Standard, BuyIn = 1, Prize = win ? 2 : 0, Multiplier = 2, Position = win ? 1 : 3, PlayedAt = day.AddMinutes(5 + 6 * i++), Currency = "USD"
                });
        }
        var morning = DateTime.Now.AddMinutes(-60) > today ? DateTime.Now.AddMinutes(-60) : today.AddMinutes(1);
        await Session(morning, true, true, false, true);
        if (today.Day > 2) await Session(today.AddDays(-1).AddHours(20), false, false, true);

        // GitHub: a made-up account read as if checked (nothing goes online in tests)
        var github = Svc<GitHubService>();
        await github.LoadAsync();
        SetGitHub151(github);

        int tripId = trip.Id, corkId = cork.Id;
        Check(log, store.Run(db => db.Subscriptions.Count()) == 7 && store.Run(db => db.Stickies.Count(s => s.BoardId == tripId || s.BoardId == corkId)) == 5,
            "made-up subscriptions, accounts, shows, feeds, cards, photos, bookmarks, recipes, snippets, dreams, boards, invoices, games and a GitHub account");
    }

    private static GitHubRepo Repo151(string name, int stars, string language, double pushedDaysAgo, bool fork = false, bool isPrivate = false) => new()
    {
        Id = name.GetHashCode(StringComparison.Ordinal), Name = name, FullName = "harbour-dev/" + name, Owner = "harbour-dev", Description = $"The {name} project",
        HtmlUrl = "https://github.com/harbour-dev/" + name, Language = language, Stars = stars, Fork = fork, Private = isPrivate, PushedAt = DateTime.Now.AddDays(-pushedDaysAgo)
    };

    private static GitHubRelease Release151(string tag, double daysAgo, int downloads, bool pre = false) => new()
    {
        Tag = tag, Name = tag, PublishedAt = DateTime.Now.AddDays(-daysAgo), Prerelease = pre, HtmlUrl = "https://github.com/harbour-dev/alpha/releases/tag/" + tag,
        Assets = downloads > 0 ? [new GitHubAsset { Name = "app.zip", Downloads = downloads }] : []
    };

    /// <summary>A connected account with three repositories (one a fork), details for one, and release lists read on their own.</summary>
    private static void SetGitHub151(GitHubService github)
    {
        var account = new GitHubAccount { Login = "harbour-dev", Pinned = ["harbour-dev/beta"] };
        var snap = new GitHubSnapshot
        {
            FetchedAt = DateTime.Now.AddMinutes(-4),
            Profile = new GitHubProfile { Login = "harbour-dev", Name = "Harbour Dev", Followers = 12, HtmlUrl = "https://github.com/harbour-dev" },
            Repos = [Repo151("alpha", 5, "C#", 0.05), Repo151("beta", 2, "Python", 3), Repo151("gamma", 40, "Go", 1, fork: true), Repo151("delta", 0, "", 20, isPrivate: true)],
        };
        snap.Details["harbour-dev/alpha"] = new GitHubRepoDetails
        {
            FetchedAt = DateTime.Now.AddDays(-1), Releases = [Release151("v1.0", 10, 3)],
            Runs = [new GitHubRun { Id = 1, Name = "build", Status = "completed", Conclusion = "failure", Branch = "main", At = DateTime.Now.AddHours(-5) }]
        };
        // newer than the details: v1.1 came out since
        snap.ReleaseLists["harbour-dev/alpha"] = new GitHubReleaseList { At = DateTime.Now.AddMinutes(-4), Pushed = snap.Repos[0].PushedAt, Items = [Release151("v1.1", 1, 7), Release151("v1.0", 10, 3)] };
        snap.ReleaseLists["harbour-dev/beta"] = new GitHubReleaseList { At = DateTime.Now.AddMinutes(-4), Pushed = snap.Repos[1].PushedAt, Items = [Release151("v0.3-beta", 5, 0, pre: true)] };
        // 2.0.0: the accounts are a list now
        github.SetAccountsForTest([(account, snap)], account.Login);
    }

    // ===== the widgets =====

    private static async Task<DashboardViewModel> Dash151Async(MainWindowViewModel vm)
    {
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 1200);
        await dash.RefreshAsync();
        return dash;
    }

    private static async Task Widgets151Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var dash = await Dash151Async(vm);
        Check(log, Keys151.All(k => dash.HiddenWidgets.Any(w => w.Key == k)) && Keys151.All(k => dash.Widgets.All(w => w.Key != k)),
            "every new widget waits in Add widgets — none turned on by itself");
        foreach (var k in Keys151)
            if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == k) is { } hidden) dash.ShowWidgetCommand.Execute(hidden);
        await dash.RefreshAsync();
        await Task.Delay(600);
        Check(log, Keys151.All(k => dash.Widgets.Any(w => w.Key == k)), $"all nineteen added ({dash.Widgets.Count} on the dashboard)");
        var saved = Svc<DashboardProfileService>().Active.Layout;
        Check(log, Keys151.All(k => saved.Any(s => s.Key == k && s.Visible)), "the profile remembers them");
        T W<T>() where T : WidgetViewModel => dash.Widgets.OfType<T>().First();

        var subs = W<SubscriptionsWidget>();
        Check(log, subs.Items.Count == 5 && subs.Items.All(r => r.Name != "Power company") && subs.Items[0].Name == "TuneHub" && subs.Items[0].IsOverdue
                   && subs.Items[1].Name == "StreamBox" && subs.Items[1].IsDueSoon,
            $"subscriptions: the next five to renew, the overdue one first, no bills ({string.Join(", ", subs.Items.Select(r => $"{r.Name} {r.WhenText}"))})");
        Check(log, subs.MonthlyText.StartsWith("130", StringComparison.Ordinal) && subs.YearlyText.StartsWith("1,560", StringComparison.Ordinal) && subs.CountText == "6 subscriptions",
            $"what they cost: {subs.MonthlyText} a month · {subs.YearlyText} · {subs.CountText}");
        Check(log, subs.HasOther && subs.OtherText.Contains("$20", StringComparison.Ordinal), $"another currency kept apart: {subs.OtherText}");
        Check(log, subs.Slices.Count == 5 && subs.Slices[0].Label == "Software" && subs.SoonText == "1 overdue",
            $"by kind: {string.Join(", ", subs.Slices.Select(s => $"{s.Label} {s.ValueText}"))} · {subs.SoonText}");
        Check(log, subs.Items.First(r => r.Name == "PixelSuite").AutoPay && subs.Items[2].PriceText.Contains("/ mo", StringComparison.Ordinal), "auto-pay and the price per cycle");

        // The made-up Spin & Go games are in Money too (their results go to the default account, locked). They're posted there a
        // moment after they're played: on a slow disk that moment can come after the dashboard was read, so wait for both
        // sessions (one before the 3rd of the month) and read the dashboard again.
        int sessions = DateTime.Today.Day > 2 ? 2 : 1;
        var books = await Svc<Ledger>().LoadAsync();
        for (int wait = 0; wait < 40 && books.Entries.Count(e => e.Kind == EntryKind.Gamble) < sessions; wait++)
        {
            await Task.Delay(250);
            await Svc<DataStore>().WaitIdleAsync();
            books = await Svc<Ledger>().LoadAsync();
        }
        await dash.RefreshAsync();
        await Task.Delay(300);
        var net = W<NetWorthWidget>();
        var fromGames = books.Entries.Where(e => e.Kind == EntryKind.Gamble).Sum(e => e.Signed);
        var worth = books.NetWorth(books.Balances());
        Check(log, !net.IsEmpty && worth == 6080 + fromGames && net.NetWorthText == books.Exact(worth) && net.Items.Count == 3 && net.ChangeDown && net.Trend.Count == 7
                   && Math.Abs(net.Trend[^1] - (double)worth) < 0.01,
            $"net worth: {net.NetWorthText} (6,080 + {fromGames} from the games) · {net.ChangeText} · {net.Items.Count} accounts · trend {string.Join(" ", net.Trend.Select(t => t.ToString("0")))}");
        Check(log, net.Items.FirstOrDefault(t => t.Name == "Card") is { HasLimit: true, IsNegative: true }, "the card: its limit used and the balance below zero");

        var goals = W<GoalsWidget>();
        Check(log, goals.Items.Count == 1 && goals.Items[0].MonthlyText?.Contains("150", StringComparison.Ordinal) == true && goals.SummaryText.Contains("600", StringComparison.Ordinal),
            $"goals: {goals.Items.FirstOrDefault()?.Name} {goals.Items.FirstOrDefault()?.SavedText} · {goals.Items.FirstOrDefault()?.MonthlyText} · {goals.SummaryText}");

        var budgets = W<BudgetsWidget>();
        Check(log, budgets.Items.Count == 1 && Math.Abs(budgets.Items[0].Fill - 0.4) < 0.001 && budgets.MonthText.Length > 0,
            $"budgets: {budgets.Items.FirstOrDefault()?.Name} {budgets.Items.FirstOrDefault()?.SpentText} ({budgets.Items.FirstOrDefault()?.Fill:P0}) · {budgets.MonthText}");

        var watching = W<WatchingWidget>();
        var showRow = watching.Items.FirstOrDefault(r => r.Title == "Harbour Lights");
        var movieRow = watching.Items.FirstOrDefault(r => r.Title == "Paper Moon Run");
        Check(log, showRow is { CanWatch: true } && showRow.NextText == "S01E02 · Second" && showRow.LeftText == "2 to go" && watching.Summary == "1 new episode this week",
            $"watching: {showRow?.NextText} · {showRow?.LeftText} · {watching.Summary}");
        Check(log, movieRow is { CanWatch: true } && movieRow.NextText.StartsWith("Movie", StringComparison.Ordinal), $"a movie: {movieRow?.NextText}");

        var feeds = W<FeedsWidget>();
        Check(log, feeds.Items.Count == 3 && feeds.Summary == "3 unread" && feeds.Items.Count(r => r.IsAudio) == 1 && feeds.Items[0].Title == "Ten small habits",
            $"feeds: {feeds.Summary} — {string.Join(" | ", feeds.Items.Select(r => r.Title + " · " + r.Caption))}");

        var cards = W<FlashcardsWidget>();
        Check(log, cards.HeadText == "2 cards to review" && cards.Caption.Contains("+ 1 new", StringComparison.Ordinal) && cards.Caption.Contains("2-day streak", StringComparison.Ordinal)
                   && cards.Items.FirstOrDefault() is { Due: 2, New: 1, CanStudy: true },
            $"flashcards: {cards.HeadText} · {cards.Caption}");

        var photo = W<PhotoWidget>();
        Check(log, photo.Image != null && photo.Title == "On this day" && photo.WhenText.StartsWith("3 years ago today", StringComparison.Ordinal) && photo.Caption == "Ferry at dawn",
            $"photo: {photo.Title} — {photo.WhenText} · {photo.Caption} ({photo.Image?.PixelWidth}×{photo.Image?.PixelHeight})");
        // the picture really is drawn (a rectangle in a button that doesn't stretch has no width)
        window.UpdateLayout();
        var shown = FindVisuals<System.Windows.Controls.Border>(window).FirstOrDefault(r => r.Background is ImageBrush { ImageSource: BitmapSource b } && ReferenceEquals(b, photo.Image));
        Check(log, shown is { ActualWidth: > 100, ActualHeight: > 100 }, $"the photo is drawn {shown?.ActualWidth:0}×{shown?.ActualHeight:0}");

        var marks = W<BookmarksWidget>();
        Check(log, marks.Items.Count == 3 && marks.Items[1].Name == "mail.example.invalid" && marks.ReadLaterText == "1 to read later",
            $"bookmarks: {string.Join(", ", marks.Items.Select(t => t.Name))} · {marks.ReadLaterText}");

        var recipe = W<RecipeWidget>();
        Check(log, recipe.Pick is { Title: "Shakshuka", HasRating: true, HasTime: true } && recipe.Pick.CookedText == "Not made yet",
            $"what to cook: {recipe.Pick?.Title} · {recipe.Pick?.TimeText} · {recipe.Pick?.Subtitle} · {recipe.Pick?.CookedText}");

        var snippets = W<SnippetsWidget>();
        Check(log, snippets.Items.Count == 2 && snippets.Items[0].Name == "Undo the last commit" && snippets.Items[1].HasBlanks,
            $"snippets: {string.Join(", ", snippets.Items.Select(s => s.Name + " — " + s.Preview))}");

        var bucket = W<BucketWidget>();
        Check(log, bucket.DoneText == "1 of 4" && bucket.Items.Count == 3 && bucket.Items[0].Title == "Learn to sail" && bucket.Caption.Contains("1 this year", StringComparison.Ordinal),
            $"bucket list: {bucket.DoneText} {bucket.Caption} — {string.Join(", ", bucket.Items.Select(b => b.Title))}");

        var gh = W<GitHubWidget>();
        Check(log, gh.IsConnected && gh.Repos.Count == 3 && gh.Repos[0].Name == "beta" && gh.Repos.All(r => r.Name != "gamma") && gh.Repos.First(r => r.Name == "alpha").ReleaseTag == "v1.1",
            $"GitHub repositories: {string.Join(", ", gh.Repos.Select(r => r.Name + (r.HasRelease ? " " + r.ReleaseTag : "")))} (the pinned one first, no forks)");
        Check(log, gh.Releases.Select(r => r.Tag).SequenceEqual(["v1.1", "v0.3-beta", "v1.0"]) && gh.Releases[0].Url.EndsWith("/v1.1", StringComparison.Ordinal),
            $"GitHub releases, newest first: {string.Join(" | ", gh.Releases.Select(r => r.Tag + " · " + r.Detail))}");
        Check(log, gh.HasWarning && gh.WarningText.Contains("failed", StringComparison.Ordinal) && gh.Caption.Contains("3 repositories", StringComparison.Ordinal),
            $"GitHub: {gh.Caption} · {gh.WarningText}");

        var spins = W<SpinsWidget>();
        var roll = spins.Items.FirstOrDefault();
        Check(log, roll != null && roll.TodayText.Contains("4 games", StringComparison.Ordinal) && roll.TodayUp && roll.HasGoal && roll.HasTrend && roll.BalanceText.Length > 0,
            $"Spin & Go: {roll?.Name} {roll?.BalanceText} · {roll?.BuyInsText} · {roll?.TodayText} · {roll?.MonthText} · {roll?.GoalText}");

        var invoices = W<InvoicesWidget>();
        Check(log, invoices.HasSections && invoices.Items.Count == 2 && invoices.Items[0].IsOverdue && invoices.Items[1].IsSoon
                   && invoices.Summary.Contains("2 to pay", StringComparison.Ordinal) && invoices.Summary.Contains("86.50", StringComparison.Ordinal) && invoices.Summary.Contains("1 overdue", StringComparison.Ordinal),
            $"invoices: {invoices.Summary} — {string.Join(", ", invoices.Items.Select(r => r.Name + " " + r.WhenText))}");

        var timers = W<TimersWidget>();
        var tea = timers.Timers!.Start(300, "Tea");
        await Task.Delay(300);
        Check(log, timers.HasTimers && timers.Timers.Timers.Contains(tea) && !timers.IsEmpty, "timers: one running shows at once");

        var boards = W<BoardsWidget>();
        Check(log, boards.Items.Count >= 2 && boards.Items.Any(b => b.IsCork && b.Notes.Count == 2 && b.Links.Count == 1) && boards.Items.Any(b => b.Name == "Trip plan" && b.Notes.Count == 3 && b.Links.Count == 1),
            $"boards: {string.Join(", ", boards.Items.Select(b => $"{b.Name} {b.CountText}{(b.IsCork ? " (cork)" : "")}"))}");

        var year = W<YearWidget>();
        Check(log, year.PercentText.EndsWith('%') && year.YearFraction is > 0 and < 1 && year.Caption.Contains("week", StringComparison.Ordinal),
            $"year: {year.PercentText} {year.YearText} · {year.Caption} · {year.MonthText} · {year.WeekText} · {year.DayText}");

        var backup = W<BackupWidget>();
        Check(log, backup.StatusText.Length > 0 && backup.SizesText.StartsWith("Database", StringComparison.Ordinal) && backup.DriveText.Length > 0,
            $"storage: {backup.StatusText} · {backup.AutoText} · {backup.DriveText} · {backup.SizesText}");

        // a widget taken off and put back fills in by itself (only its own data is read)
        dash.HideWidgetCommand.Execute(subs);
        Check(log, dash.HiddenWidgets.Contains(subs), "hidden again: back in Add widgets");
        subs.Items.Clear();
        dash.ShowWidgetCommand.Execute(subs);
        await Until(() => subs.Items.Count == 5, 40);
        Check(log, subs.Items.Count == 5, "put back: filled in straight away");

        // refreshes asked for at once run one after another
        var t1 = dash.RefreshAsync();
        var t2 = dash.RefreshAsync();
        var t3 = dash.RefreshAsync();
        await Task.WhenAll(t1, t2, t3);
        Check(log, ReferenceEquals(t2, t1) && ReferenceEquals(t3, t1) && !dash.IsLoading && subs.Items.Count == 5, "three refreshes at once: one, plus one more round, all waited for");
        timers.Timers.Remove(tea);
        Capture(window, Path.Combine(dir, "dashboard-new.png"));
    }

    // ===== GitHub =====

    private static Task GitHub151Async(StringBuilder log)
    {
        var github = Svc<GitHubService>();
        var alpha = github.ReleasesOf("harbour-dev/alpha");
        Check(log, alpha.Select(r => r.Tag).SequenceEqual(["v1.1", "v1.0"]), $"a release list read after the details wins: {string.Join(", ", alpha.Select(r => r.Tag))}");
        var snap = github.Snapshot;
        var list = snap.ReleaseLists["harbour-dev/alpha"];
        snap.Details["harbour-dev/alpha"].FetchedAt = list.At.AddMinutes(1);
        Check(log, github.ReleasesOf("harbour-dev/alpha").Select(r => r.Tag).SequenceEqual(["v1.0"]), "details read later win");
        snap.Details["harbour-dev/alpha"].FetchedAt = DateTime.Now.AddDays(-1);
        Check(log, github.ReleasesOf("harbour-dev/delta").Count == 0, "a repository with nothing read: no releases");

        // a new release found in a release list is said once (and not for a list read the first time)
        var before = new GitHubSnapshot { FetchedAt = DateTime.Now.AddHours(-1), Repos = snap.Repos };
        before.ReleaseLists["harbour-dev/beta"] = new GitHubReleaseList { At = DateTime.Now.AddHours(-1), Items = [Release151("v0.2", 20, 0)] };
        var after = new GitHubSnapshot { FetchedAt = DateTime.Now, Repos = snap.Repos };
        after.ReleaseLists["harbour-dev/beta"] = new GitHubReleaseList { At = DateTime.Now, Items = [Release151("v0.3-beta", 1, 0), Release151("v0.2", 20, 0)] };
        after.ReleaseLists["harbour-dev/alpha"] = new GitHubReleaseList { At = DateTime.Now, Items = [Release151("v1.1", 1, 0)] };
        var changes = GitHubService.Compare(before, after);
        Check(log, changes.Count == 1 && changes[0].Text == "beta: release v0.3-beta published", $"what's new: {string.Join(" | ", changes.Select(c => c.Text))}");
        // the same release seen in fresh details too: still once
        before.Details["harbour-dev/beta"] = new GitHubRepoDetails { FetchedAt = DateTime.Now.AddHours(-1), Releases = [Release151("v0.2", 20, 0)] };
        after.Details["harbour-dev/beta"] = new GitHubRepoDetails { FetchedAt = DateTime.Now, Releases = [Release151("v0.3-beta", 1, 0), Release151("v0.2", 20, 0)] };
        changes = GitHubService.Compare(before, after);
        Check(log, changes.Count(c => c.Text.Contains("v0.3-beta", StringComparison.Ordinal)) == 1, "found both ways: said once");
        return Task.CompletedTask;
    }

    // ===== acting from the dashboard =====

    private static async Task Actions151Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        var store = Svc<DataStore>();
        // Watching open in the background holds its own copy of the show: "Watched" on the dashboard lets it go first.
        await PageAsync<WatchingViewModel>(vm, "Watching", wait: 1000);
        var dash = await Dash151Async(vm);
        Check(log, shell.GetPage<WatchingViewModel>("Watching") != null, "Watching was opened before (its page is kept)");
        var watching = dash.Widgets.OfType<WatchingWidget>().First();
        var row = watching.Items.First(r => r.Id == _show151);
        var toasts = Svc<ToastService>();
        await watching.WatchedCommand.ExecuteAsync(row);
        var saved = store.Run(db => db.WatchItems.First(w => w.Id == _show151));
        Check(log, saved.Episodes.Count(e => e.Watched) == 2 && saved.LastWatchedAt > DateTime.Now.AddMinutes(-1), $"Watched: S01E02 saved ({saved.Episodes.Count(e => e.Watched)} of 4 watched)");
        Check(log, watching.Items.First(r => r.Id == _show151).NextText == "S01E03 · Third", $"the widget moves on: {watching.Items.First(r => r.Id == _show151).NextText}");
        Check(log, shell.GetPage<WatchingViewModel>("Watching") == null, "Watching's old copy was let go (it reads the show fresh)");
        var undo = toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && t.Message.StartsWith("S01E02", StringComparison.Ordinal));
        Check(log, undo != null, $"a toast with Undo: {undo?.Message}");
        undo?.ActCommand.Execute(null);
        await Until(() => store.Run(db => db.WatchItems.First(w => w.Id == _show151)).Episodes.Count(e => e.Watched) == 1, 40);
        Check(log, store.Run(db => db.WatchItems.First(w => w.Id == _show151)).Episodes.Count(e => e.Watched) == 1, "Undo: back to one watched");
        await Until(() => watching.Items.FirstOrDefault(r => r.Id == _show151)?.NextText == "S01E02 · Second", 30);
        Check(log, watching.Items.FirstOrDefault(r => r.Id == _show151)?.NextText == "S01E02 · Second", "and the widget with it");
        var page = await PageAsync<WatchingViewModel>(vm, "Watching", wait: 1000);
        Check(log, page.All.First(w => w.Id == _show151).Episodes.Count(e => e.Watched) == 1, "Watching opened again shows the same");

        // putting money aside for a goal
        dash = await Dash151Async(vm);
        var goals = dash.Widgets.OfType<GoalsWidget>().First();
        _ = goals.AddMoneyCommand.ExecuteAsync(goals.Items[0]);
        if (await Dialog1411<PromptDialogViewModel>() is { } prompt)
        {
            prompt.Value = "100";
            prompt.ConfirmCommand.Execute(null);
        }
        await Until(() => goals.Items.FirstOrDefault()?.SavedText.Contains("700", StringComparison.Ordinal) == true, 40);
        var goal = (await Svc<Ledger>().LoadAsync()).Goals.First();
        Check(log, goals.Items[0].Goal.Saved == 700 && goal.Saved == 700 && goals.Items[0].SavedText.Contains("700", StringComparison.Ordinal) && goals.SummaryText.StartsWith("700", StringComparison.Ordinal),
            $"100 put aside: {goals.Items[0].SavedText} · {goals.SummaryText} (saved {goal.Saved})");

        // a timer from a preset
        var timers = dash.Widgets.OfType<TimersWidget>().First();
        timers.StartCommand.Execute(timers.Presets.First(p => p.Minutes == 25));
        await Task.Delay(300);
        var started = timers.Timers!.Timers.LastOrDefault();
        Check(log, started != null && started.IsRunning && Math.Abs(started.Total - 1500) < 1 && timers.HasTimers, $"a 25-minute timer: {started?.Label} {started?.RemainingText}");
        Capture(window, Path.Combine(dir, "dashboard-timer.png"));
        if (started != null) timers.Timers.Remove(started);
        Check(log, TimersWidget.ParseLength("7") == 420 && TimersWidget.ParseLength("1:30") == 5400 && TimersWidget.ParseLength("90s") == 90 && TimersWidget.ParseLength("2h") == 7200
                   && TimersWidget.ParseLength("15 min") == 900 && TimersWidget.ParseLength("soon") == null, "timer lengths: 7, 1:30, 90s, 2h, 15 min");

        // a backup now
        var backups = Svc<BackupService>();
        int before = backups.ListBackups().Count;
        var backup = dash.Widgets.OfType<BackupWidget>().First();
        await backup.BackupNowCommand.ExecuteAsync(null);
        Check(log, backups.ListBackups().Count == before + 1 && backup.StatusText == "Backed up just now" && !backup.IsStale, $"Back up now: {backup.StatusText} · {backup.SizesText}");

        // studying a deck from the widget
        var cards = dash.Widgets.OfType<FlashcardsWidget>().First();
        cards.StudyCommand.Execute(cards.Items[0]);
        await Task.Delay(1200);
        var flash = shell.GetPage<FlashcardsViewModel>("Flashcards");
        Check(log, shell.SelectedItem?.Key == "Flashcards" && flash is { IsStudying: true } && flash.SelectedDeck?.Name == "Spanish words", "Study: Flashcards opens studying that deck");
        Capture(window, Path.Combine(dir, "flashcards-study.png"));
        flash?.GetType().GetMethod("EndStudy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(flash, null);
        if (flash != null) flash.IsStudying = false;

        // Spin & Go keeps what it worked out — until a game comes in
        dash = await Dash151Async(vm);
        var spins = dash.Widgets.OfType<SpinsWidget>().First();
        Check(log, spins.Items.FirstOrDefault()?.TodayText.Contains("4 games", StringComparison.Ordinal) == true, $"Spin & Go kept: {spins.Items.FirstOrDefault()?.TodayText}");
        var gamble = Svc<GambleService>();
        var data = await gamble.LoadAsync();
        var session = data.All.Where(data.IsSpinSession).OrderByDescending(e => e.Date).First();
        await gamble.AddGameAsync(session, new PokerGame { Format = Spins.Standard, BuyIn = 1, Prize = 2, Multiplier = 2, Position = 1, PlayedAt = DateTime.Now.AddMinutes(-1), Currency = "USD" });
        await dash.RefreshAsync();
        Check(log, spins.Items.FirstOrDefault()?.TodayText.Contains("5 games", StringComparison.Ordinal) == true, $"a game added: read again ({spins.Items.FirstOrDefault()?.TodayText})");

        // the header link opens the right part of a tab
        dash = await Dash151Async(vm);
        dash.Widgets.OfType<SubscriptionsWidget>().First().ActionCommand.Execute(null);
        // Money may load from scratch here (well over a second on a busy machine): wait for it rather than a fixed time
        await Until(() => shell.SelectedItem?.Key == "Money" && shell.GetPage<MoneyViewModel>("Money")?.Current?.Key == "Bills", 40);
        var money = shell.GetPage<MoneyViewModel>("Money");
        Check(log, shell.SelectedItem?.Key == "Money" && money?.Current?.Key == "Bills", $"Subscriptions' \"All\" opens Money → {money?.Current?.Key}");
        dash = await Dash151Async(vm);
        dash.Widgets.OfType<SubscriptionsWidget>().First().OpenCommand.Execute(dash.Widgets.OfType<SubscriptionsWidget>().First().Items[0]);
        await Until(() => shell.GetPage<MoneyViewModel>("Money")?.Bills.Selected?.Name == "TuneHub", 40);
        money = shell.GetPage<MoneyViewModel>("Money");
        Check(log, money?.Bills.Selected?.Name == "TuneHub", $"a subscription opens it in Bills: {money?.Bills.Selected?.Name}");
        Capture(window, Path.Combine(dir, "money-bills-from-widget.png"));
    }

    // ===== privacy =====

    private static async Task Privacy151Async(MainWindowViewModel vm, StringBuilder log)
    {
        var shell = vm.Shell!;
        var privacy = Svc<PrivacyService>();
        var settings = Svc<SettingsService>();
        string[] money = ["subscriptions", "networth", "goals", "budgets", "money"];
        shell.NavigateTo("Dashboard");
        await Task.Delay(1000);
        privacy.SetTabPrivate("Money", true, quiet: true);
        await Task.Delay(2000);
        var dash = await Dash151Async(vm);
        Check(log, money.All(k => dash.Widgets.All(w => w.Key != k) && dash.HiddenWidgets.All(w => w.Key != k)), "Money private and hidden: its four new widgets step aside (not even in Add widgets)");
        privacy.SetTabPrivate("Money", false, quiet: true);
        await Task.Delay(2000);
        dash = await Dash151Async(vm);
        Check(log, money.Where(k => k != "money").All(k => dash.Widgets.Any(w => w.Key == k)), "not private any more: back where they were");

        // Gamble turned off in the sidebar: the Spin & Go widget goes with it (and comes back)
        settings.Current.HiddenTabs = "Gamble";
        shell.NavigateTo("Notes");
        await Task.Delay(700);
        dash = await Dash151Async(vm);
        Check(log, dash.Widgets.All(w => w.Key != "spins") && dash.HiddenWidgets.All(w => w.Key != "spins"), "Gamble turned off: no Spin & Go widget, not even to add");
        settings.Current.HiddenTabs = "";
        shell.NavigateTo("Notes");
        await Task.Delay(700);
        dash = await Dash151Async(vm);
        Check(log, dash.Widgets.Any(w => w.Key == "spins"), "Gamble on again: the widget is back in its place");
        var layout = Svc<DashboardProfileService>().Active.Layout;
        Check(log, layout.Any(s => s.Key == "spins" && s.Visible), "its place was kept while it was away");
    }

    // ===== screenshots =====

    private static async Task Shots151Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var dash = await Dash151Async(vm);
        // the new ones first, in an order that reads well
        foreach (var w in dash.Widgets.Where(w => !Keys151.Contains(w.Key)).ToList()) dash.HideWidgetCommand.Execute(w);
        await dash.RefreshAsync();
        await Task.Delay(1200);
        Capture(window, Path.Combine(dir, "widgets-1.png"));
        ScrollBy(window, 1000);
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "widgets-2.png"));
        ScrollBy(window, 1000);
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "widgets-3.png"));
        ScrollBy(window, -2000);
        dash.IsCustomizing = true;
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "widgets-customize.png"));
        dash.IsCustomizing = false;
        // narrow: one column
        window.Width = 900;
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "widgets-narrow.png"));
        window.Width = 1900;
        await Task.Delay(600);
        // everything back
        dash.ResetLayoutCommand.Execute(null);
        await Task.Delay(300);
        Check(log, Keys151.All(k => dash.HiddenWidgets.Any(w => w.Key == k)), "Reset layout: the new widgets go back to Add widgets");
    }
}
#endif
