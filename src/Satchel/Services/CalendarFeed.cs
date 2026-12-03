using System.Globalization;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A source of dates on the calendar: bills, loans, episodes, expiring files… each can be shown or hidden.</summary>
/// <param name="Tab">The tab it comes from (a layer of a tab hidden from the sidebar is left out).</param>
/// <param name="IsHistory">What you did (journal, workouts…) rather than what's coming: off until you turn it on.</param>
public sealed record CalendarLayer(string Key, string Title, string Glyph, string Color, string Tab, bool IsHistory, string Description)
{
    public bool DefaultOn => !IsHistory;
}

/// <summary>Something with a date from another tab, ready for the calendar, Today and the reminders.</summary>
/// <param name="Move">What it is, when the calendar can move it to another day (1.5.19): not what's done, paid or past history.</param>
public sealed record DatedItem(string Layer, DateTime Start, DateTime End, bool IsAllDay, string Title, string Detail, string Color, string Glyph,
    string Page, object? Parameter, bool IsDone = false, CalendarMove? Move = null)
{
    public string TimeText => IsAllDay ? "All day" : Format.Time(Start);
}

/// <summary>
/// Everything in Satchel that has a date, as calendar layers. Events, tasks and birthdays stay with the Calendar page (they
/// can be moved there); the rest comes from here. Private items and private tabs are left out by the query filters.
/// </summary>
public static class CalendarFeed
{
    public static IReadOnlyList<CalendarLayer> Layers { get; } =
    [
        new("bills", "Bills & subscriptions", Glyphs.Lightning, "amber", "Money", false, "Due dates from Money → Bills, and what you paid"),
        new("loans", "Loan payments", Glyphs.Bank, "slate", "Money", false, "Instalments still to pay, and payments made"),
        new("goals", "Saving goals", Glyphs.Flag, "green", "Money", false, "The dates your saving goals aim for"),
        new("projects", "Projects & milestones", Glyphs.Projects, "orange", "Projects", false, "Project due dates and milestones"),
        new("countdowns", "Countdowns", Glyphs.Timer, "cyan", "Bucket", false, "Countdowns from Clock and the Bucket list"),
        new("bucket", "Bucket list", Glyphs.FlagFilled, "teal", "Bucket", false, "Target dates, and the day you did it"),
        new("expiry", "Expiring", Glyphs.Warning, "red", "Files", false, "Files in the File vault and vault cards or tokens that expire"),
        new("invoices", "Invoices", Glyphs.Slip, "amber", "Files", false, "Invoices in the File vault: when one not paid yet is due, and the day you paid it"),
        new("episodes", "New episodes", Glyphs.Monitor, "sky", "Watching", false, "Episodes of the shows you watch, on the day they air"),
        new("courses", "Courses", Glyphs.Learn, "blue", "Learning", false, "Target dates of your courses, and when you finished them"),
        new("health", "Health", Glyphs.Health, "rose", "Health", false, "Doctor visits, tests and check-ups"),
        new("skills", "Skill milestones", Glyphs.Target, "lime", "Skills", false, "Milestones of your skills"),
        new("stockdates", "Stock dates", Glyphs.Market, "blue", "Stocks", false, "Dates you set on a stock to keep an eye on (results day, a meeting)"),
        new("home", "Home & car", Glyphs.Repair, "brown", "HomeCar", false, "Jobs due on your things and vehicles (a service, a renewal), and warranties that end"),
        new("meals", "Meals", Glyphs.Groceries, "lime", "Meals", false, "What you planned to cook, day by day (a cooked one shows as done)"),
        // What you did — off until turned on.
        new("journal", "Journal", Glyphs.Journal, "brown", "Notes", true, "Your journal entries, with the mood"),
        new("study", "Studying & practice", Glyphs.Education, "blue", "Learning", true, "Study sessions and skill practice"),
        new("workouts", "Workouts", Glyphs.Pulse, "rose", "Health", true, "Workouts from Health"),
        new("cooked", "Cooked", Glyphs.Food, "orange", "Recipes", true, "What you cooked from the Recipe book"),
        new("played", "Games played", Glyphs.Game, "green", "Games", true, "Play sessions from Games"),
        new("trades", "Trades", Glyphs.Market, "sky", "Stocks", true, "Buys, sales and dividends from Stocks"),
    ];

    public static CalendarLayer? Layer(string key) => Layers.FirstOrDefault(l => l.Key == key);

    /// <summary>The layers turned on, from the choices kept in settings ("-bills,+journal": changes from each layer's default).</summary>
    public static HashSet<string> Enabled(string? choices)
    {
        var set = Layers.Where(l => l.DefaultOn).Select(l => l.Key).ToHashSet();
        foreach (var part in (choices ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.Length < 2) continue;
            if (part[0] == '+') set.Add(part[1..]);
            else if (part[0] == '-') set.Remove(part[1..]);
        }
        return set;
    }

    /// <summary>The settings text for a set of layers turned on (only what differs from the defaults is written).</summary>
    public static string Choices(IReadOnlySet<string> enabled) => string.Join(",",
        Layers.Where(l => l.DefaultOn != enabled.Contains(l.Key)).Select(l => (enabled.Contains(l.Key) ? "+" : "-") + l.Key));

    /// <summary>Layers whose tab is in the sidebar (hidden tabs, like Gamble while it's off, keep their dates to themselves).</summary>
    public static IEnumerable<CalendarLayer> Available(string? hiddenTabs)
    {
        var hidden = PrivacyState.ParseTabs(hiddenTabs);
        return Layers.Where(l => !hidden.Contains(l.Tab) && !PrivacyState.IsTabHidden(l.Tab));
    }

    /// <summary>Everything in [from, to) of the given layers. Runs inside <see cref="DataStore.RunAsync{T}"/>.</summary>
    public static List<DatedItem> Collect(AppDbContext db, DateTime from, DateTime to, IReadOnlySet<string> layers, string currency)
    {
        from = from.Date;
        to = to.Date;
        var list = new List<DatedItem>();
        bool In(DateTime d) => d >= from && d < to;
        bool On(string key) => layers.Contains(key);
        void Add(string layer, DateTime start, string title, string detail, string page, object? parameter, bool done = false, DateTime? end = null, bool allDay = true,
            string? color = null, string? move = null, int moveId = 0)
        {
            var l = Layer(layer)!;
            list.Add(new DatedItem(layer, start, end ?? start, allDay, title, detail, color ?? l.Color, l.Glyph, page, parameter, done,
                move != null && !done ? new CalendarMove(move, moveId, start) : null));
        }

        // 1.5.0: invoices in the File vault's invoice sections — due (not paid yet) and paid. Their details are encrypted, so read here.
        if (On("invoices"))
        {
            var sections = db.VaultSections.Where(s => s.IsInvoices).Select(s => s.Name).ToList().Select(n => n.Trim()).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
            if (sections.Count > 0)
                foreach (var f in db.VaultFiles.Where(f => f.TrashedAt == null).Select(f => new { f.Id, f.Name, f.FileName, f.Folder, f.InvoiceJson }).ToList())
                {
                    if (f.InvoiceJson.Length == 0 || !sections.Contains(f.Folder.Trim())) continue;
                    var inv = VaultInvoice.Parse(f.InvoiceJson);
                    var who = inv.Issuer.Length > 0 ? inv.Issuer : f.Folder.Trim();
                    var amount = inv.Amount is { } a ? " · " + Amounts.Exact(a, inv.Currency.Length > 0 ? inv.Currency : currency) : "";
                    var name = string.IsNullOrWhiteSpace(f.Name) ? f.FileName : f.Name;
                    if (inv.PaidOn is { } paid && In(paid.Date)) Add("invoices", paid.Date, who + " paid", $"{name}{amount}", "Files", new ViewModels.VaultTarget(f.Id), done: true);
                    else if (inv.PaidOn == null && inv.DueOn is { } due && In(due.Date))
                        Add("invoices", due.Date, who + " due", $"{name}{amount}{(due.Date < DateTime.Today ? " · overdue" : "")}", "Files", new ViewModels.VaultTarget(f.Id),
                            color: due.Date < DateTime.Today ? "red" : null, move: "invoice", moveId: f.Id);
                }
        }

        if (On("bills"))
        {
            var subs = db.Subscriptions.Where(s => s.IsActive).ToList();
            foreach (var o in ViewModels.MoneyBillsViewModel.Occurrences(subs, from, to.AddDays(-1)))
            {
                var s = o.Item;
                var overdue = o.Date < DateTime.Today;
                Add("bills", o.Date, s.Name, $"{(s.Kind == MoneyKind.Bill ? "Bill" : "Subscription")} · {s.AmountDisplay}{(overdue ? " · overdue" : "")}{(s.AutoPay ? " · auto-pay" : "")}",
                    "Money", s.Id, move: "bill", moveId: s.Id);
            }
            var names = db.Subscriptions.Select(s => new { s.Id, s.Name }).ToList().ToDictionary(s => s.Id, s => s.Name);
            foreach (var p in db.Payments.Where(p => p.Date >= from && p.Date < to).ToList())
                Add("bills", p.Date.Date, names.GetValueOrDefault(p.SubscriptionId, "Payment"), $"Paid · {p.AmountDisplay}", "Money", p.SubscriptionId, done: true);
        }

        if (On("loans") || On("goals"))
        {
            var loans = db.MoneyLoans.ToList();
            var payments = db.LoanPayments.ToList();
            if (On("loans"))
            {
                var data = new LedgerData([], [], [], [], [], [], [], [], loans, payments, [], currency, 1);
                foreach (var loan in loans.Where(l => l.Status == LoanStatus.Active))
                    foreach (var (date, amount) in Instalments(data, loan, to))
                        if (In(date)) Add("loans", date, loan.Name, $"{(loan.IsLentOut ? "Comes back" : "Instalment")} · {Amounts.Format(amount, currency)}{(date < DateTime.Today ? " · overdue" : "")}",
                            "Money", new ViewModels.MoneyTarget("Loans", loan.Id), move: "loan", moveId: loan.Id);
                var loanNames = loans.ToDictionary(l => l.Id, l => l.Name);
                foreach (var p in payments.Where(p => In(p.Date.Date)))
                    Add("loans", p.Date.Date, loanNames.GetValueOrDefault(p.LoanId, "Loan"), $"Paid · {Amounts.Format(p.Amount, currency)}{(p.IsExtra ? " (extra)" : "")}",
                        "Money", new ViewModels.MoneyTarget("Loans", p.LoanId), done: true);
            }
            if (On("goals"))
                foreach (var g in db.MoneyGoals.Where(g => g.TargetDate != null && g.TargetDate >= from && g.TargetDate < to).ToList())
                    Add("goals", g.TargetDate!.Value.Date, g.Name,
                        g.Status == GoalStatus.Active ? (g.Remaining > 0 ? $"Saving goal · {Amounts.Format(g.Remaining, currency)} to go" : "Saving goal · saved") : "Saving goal · done",
                        "Money", new ViewModels.MoneyTarget("Goals"), done: g.Status != GoalStatus.Active || g.Remaining <= 0, move: "goal", moveId: g.Id);
        }

        if (On("projects"))
        {
            foreach (var p in db.Projects.Where(p => p.DueDate != null && p.DueDate >= from && p.DueDate < to).Select(p => new { p.Id, p.Name, p.DueDate, p.CompletedAt }).ToList())
                Add("projects", p.DueDate!.Value.Date, p.Name, p.CompletedAt != null ? "Project · finished" : "Project due", "Projects", p.Id, done: p.CompletedAt != null,
                    move: "project", moveId: p.Id);
            var projects = db.Projects.Select(p => new { p.Id, p.Name }).ToList().ToDictionary(p => p.Id, p => p.Name);
            foreach (var m in db.Milestones.Where(m => m.DueDate != null && m.DueDate >= from && m.DueDate < to).ToList())
                Add("projects", m.DueDate!.Value.Date, m.Title, $"Milestone · {projects.GetValueOrDefault(m.ProjectId, "project")}", "Projects", m.ProjectId, done: m.IsDone,
                    move: "milestone", moveId: m.Id);
        }

        if (On("countdowns"))
            foreach (var c in db.Countdowns.ToList())
            {
                var dates = c.Yearly ? Enumerable.Range(from.Year, to.Year - from.Year + 1).Select(y => new DateTime(y, c.Date.Month, Math.Min(c.Date.Day, DateTime.DaysInMonth(y, c.Date.Month))))
                                     : [c.Date.Date];
                foreach (var d in dates.Where(In))
                    Add("countdowns", d, (string.IsNullOrEmpty(c.Emoji) ? "" : c.Emoji + " ") + c.Title, c.Yearly ? "Countdown · every year" : "Countdown", "Bucket", "countdowns", color: c.Color,
                        move: "countdown", moveId: c.Id);
            }

        if (On("bucket"))
            foreach (var b in db.BucketItems.Where(b => (b.TargetDate != null && b.TargetDate >= from && b.TargetDate < to) || (b.DoneAt != null && b.DoneAt >= from && b.DoneAt < to))
                         .Select(b => new { b.Id, b.Title, b.Emoji, b.Status, b.TargetDate, b.DoneAt }).ToList())
            {
                var title = (string.IsNullOrEmpty(b.Emoji) ? "" : b.Emoji + " ") + (string.IsNullOrWhiteSpace(b.Title) ? "Something to do" : b.Title);
                if (b.Status == BucketStatus.Done && b.DoneAt is { } done && In(done.Date)) Add("bucket", done.Date, title, "Bucket list · done", "Bucket", b.Id, done: true);
                else if (b.Status != BucketStatus.Done && b.TargetDate is { } t && In(t.Date)) Add("bucket", t.Date, title, "Bucket list · by this day", "Bucket", b.Id, move: "bucket", moveId: b.Id);
            }

        if (On("expiry"))
        {
            // (the invoices' layer, 1.5.0, is below)
            foreach (var f in db.VaultFiles.Where(f => f.ExpiresAt != null && f.ExpiresAt >= from && f.ExpiresAt < to && f.TrashedAt == null)
                         .Select(f => new { f.Id, f.Name, f.FileName, f.ExpiresAt }).ToList())
                Add("expiry", f.ExpiresAt!.Value.Date, (string.IsNullOrWhiteSpace(f.Name) ? f.FileName : f.Name) + " expires", "File vault", "Files", f.Id, move: "file", moveId: f.Id);
            var profiles = db.Profiles.Select(p => new { p.Id, p.Name }).ToList().ToDictionary(p => p.Id, p => p.Name);
            foreach (var a in db.Accounts.Where(a => a.ExpiresAt != null && a.ExpiresAt >= from && a.ExpiresAt < to).Select(a => new { a.Id, a.Label, a.ProfileId, a.ExpiresAt }).ToList())
            {
                var profile = profiles.GetValueOrDefault(a.ProfileId, "");
                var title = string.IsNullOrWhiteSpace(a.Label) ? profile : a.Label;
                Add("expiry", a.ExpiresAt!.Value.Date, title + " expires", "Vault" + (profile.Length > 0 && profile != title ? " · " + profile : ""), "Vault", a.ProfileId,
                    move: "account", moveId: a.Id);
            }
        }

        if (On("episodes"))
            foreach (var w in db.WatchItems.Where(w => w.Kind == WatchKind.Show && w.Status != WatchStatus.Completed && w.Status != WatchStatus.Dropped)
                         .Select(w => new { w.Id, w.Title, w.EpisodesJson }).ToList())
                foreach (var e in WatchItem.ParseEpisodes(w.EpisodesJson))
                    if (ParseAirdate(e.Airdate) is { } aired && In(aired))
                        Add("episodes", aired, w.Title, e.Label, "Watching", w.Id, done: e.Watched);

        if (On("courses"))
            foreach (var c in db.Courses.Where(c => (c.TargetDate != null && c.TargetDate >= from && c.TargetDate < to) || (c.FinishedAt != null && c.FinishedAt >= from && c.FinishedAt < to))
                         .Select(c => new { c.Id, c.Title, c.Status, c.TargetDate, c.FinishedAt }).ToList())
            {
                var title = string.IsNullOrWhiteSpace(c.Title) ? "Untitled course" : c.Title;
                if (c.Status == CourseStatus.Done && c.FinishedAt is { } f && In(f.Date)) Add("courses", f.Date, title, "Course · finished", "Learning", c.Id, done: true);
                else if (c.Status is not (CourseStatus.Done or CourseStatus.Dropped) && c.TargetDate is { } t && In(t.Date))
                    Add("courses", t.Date, title, "Course · aim to finish", "Learning", c.Id, move: "course", moveId: c.Id);
            }

        if (On("health"))
            foreach (var v in db.HealthVisits.Where(v => v.Date >= from && v.Date < to).ToList())
                Add("health", v.Date, v.DisplayTitle, v.KindText + (v.Place.Length > 0 ? " · " + v.Place : ""), "Health", new HealthTarget("Visits", v.Id), done: v.IsDone,
                    end: v.HasTime ? v.Date.AddMinutes(Math.Max(15, v.Minutes)) : null, allDay: !v.HasTime, move: "visit", moveId: v.Id);

        if (On("skills"))
        {
            var skills = db.Skills.Select(s => new { s.Id, s.Name }).ToList().ToDictionary(s => s.Id, s => s.Name);
            foreach (var m in db.SkillMilestones.Where(m => (m.TargetDate != null && m.TargetDate >= from && m.TargetDate < to) || (m.DoneAt != null && m.DoneAt >= from && m.DoneAt < to)).ToList())
            {
                var skill = skills.GetValueOrDefault(m.SkillId, "Skill");
                if (m.DoneAt is { } d && In(d.Date)) Add("skills", d.Date, m.Title, $"Milestone · {skill} · reached", "Skills", m.SkillId, done: true);
                else if (m.DoneAt == null && m.TargetDate is { } t && In(t.Date)) Add("skills", t.Date, m.Title, $"Milestone · {skill}", "Skills", m.SkillId, move: "skill", moveId: m.Id);
            }
        }

        if (On("stockdates"))
            foreach (var s in db.Stocks.Where(s => s.EventDate != null && s.EventDate >= from && s.EventDate < to).ToList())
                Add("stockdates", s.EventDate!.Value.Date, $"{s.Symbol}: {(s.EventLabel.Length > 0 ? s.EventLabel : "date to watch")}",
                    string.IsNullOrWhiteSpace(s.Name) ? "Stocks" : s.Name, "Stocks", new ViewModels.StockTarget("", s.Id), move: "stock", moveId: s.Id);

        // 2.0.0: Home & car — jobs due (what's gone has none), jobs done (from the log), warranties ending
        if (On("home"))
        {
            var items = db.HomeItems.Select(i => new { i.Id, i.Kind, i.Name, i.IsGone, i.WarrantyUntil }).ToList();
            string NameOf(int id) => items.FirstOrDefault(i => i.Id == id) is { } i
                ? string.IsNullOrWhiteSpace(i.Name) ? (i.Kind == HomeItemKind.Vehicle ? "A vehicle" : "A thing") : i.Name.Trim()
                : "Home";
            var gone = items.Where(i => i.IsGone).Select(i => i.Id).ToHashSet();
            var jobs = db.HomeJobs.ToList();
            foreach (var j in jobs.Where(j => j.DueOn is { } d && d >= from && d < to && !gone.Contains(j.ItemId)))
            {
                var due = j.DueOn!.Value.Date;
                Add("home", due, $"{j.DisplayTitle} · {NameOf(j.ItemId)}", due < DateTime.Today ? "Due · late" : "Due" + (j.DueKm > 0 ? " · or at " + HomeMath.Km(j.DueKm) : ""),
                    "HomeCar", new HomeTarget("Job", j.Id), color: due < DateTime.Today ? "red" : null, move: "homejob", moveId: j.Id);
            }
            var titles = jobs.ToDictionary(j => j.Id, j => j.DisplayTitle);
            foreach (var l in db.HomeLogs.Where(l => l.JobId != 0 && l.Date >= from && l.Date < to).Select(l => new { l.ItemId, l.JobId, l.Date }).ToList())
                if (titles.TryGetValue(l.JobId, out var title))
                    Add("home", l.Date.Date, $"{title} · {NameOf(l.ItemId)}", "Done", "HomeCar", new HomeTarget("Job", l.JobId), done: true);
            foreach (var i in items.Where(i => !i.IsGone && i.WarrantyUntil is { } w && w >= from && w < to))
                Add("home", i.WarrantyUntil!.Value.Date, $"{NameOf(i.Id)}: warranty ends", "Home & car", "HomeCar", new HomeTarget("Item", i.Id), move: "warranty", moveId: i.Id);
        }

        // 2.0.0: Meals — what's planned each day; a cooked one shows as done
        if (On("meals"))
            foreach (var m in db.MealEntries.Where(m => m.Date >= from && m.Date < to).ToList().OrderBy(m => m.Date).ThenBy(m => m.Slot))
                Add("meals", m.Date.Date, $"{m.SlotTitle}: {m.DisplayTitle}", m.IsCooked ? "Cooked" : $"For {m.Servings}", "Meals",
                    new MealTarget("Week", m.Date.Date, m.Id), done: m.IsCooked, move: "meal", moveId: m.Id);

        // ----- history -----

        if (On("journal"))
            foreach (var n in db.Notes.Where(n => n.Type == NoteType.Journal && !n.IsTrashed && n.JournalDate >= from && n.JournalDate < to)
                         .Select(n => new { n.Id, n.Title, n.JournalDate, n.Mood }).ToList())
                Add("journal", n.JournalDate!.Value.Date, (n.Mood is >= 1 and <= 5 ? MoodEmoji[n.Mood] + " " : "") + (string.IsNullOrWhiteSpace(n.Title) ? "Journal" : n.Title),
                    "Journal entry", "Notes", n.Id, done: true);

        if (On("study"))
        {
            var courses = db.Courses.Select(c => new { c.Id, c.Title }).ToList().ToDictionary(c => c.Id, c => c.Title);
            foreach (var g in db.StudySessions.Where(s => s.Date >= from && s.Date < to).Select(s => new { s.CourseId, s.Date, s.Minutes }).ToList()
                         .GroupBy(s => (s.CourseId, s.Date.Date)))
                Add("study", g.Key.Date, "Studied " + courses.GetValueOrDefault(g.Key.CourseId, "a course"), Format.Hours(g.Sum(s => s.Minutes)), "Learning", g.Key.CourseId, done: true);
            var skills = db.Skills.Select(s => new { s.Id, s.Name }).ToList().ToDictionary(s => s.Id, s => s.Name);
            foreach (var g in db.SkillPractices.Where(s => s.Date >= from && s.Date < to).Select(s => new { s.SkillId, s.Date, s.Minutes }).ToList()
                         .GroupBy(s => (s.SkillId, s.Date.Date)))
                Add("study", g.Key.Date, "Practised " + skills.GetValueOrDefault(g.Key.SkillId, "a skill"), Format.Hours(g.Sum(s => s.Minutes)), "Skills", g.Key.SkillId, done: true);
        }

        if (On("workouts"))
            foreach (var w in db.HealthEntries.Where(e => e.Kind == HealthKind.Workout && e.Date >= from && e.Date < to).ToList())
                Add("workouts", w.Date.Date, w.WorkoutTitle, w.Summary, "Health", new HealthTarget("Workouts", w.Id), done: true);

        if (On("cooked"))
        {
            var recipes = db.Recipes.Select(r => new { r.Id, r.Title }).ToList().ToDictionary(r => r.Id, r => r.Title);
            foreach (var c in db.RecipeCooks.Where(c => c.Date >= from && c.Date < to).ToList())
                Add("cooked", c.Date.Date, "Cooked " + recipes.GetValueOrDefault(c.RecipeId, "a recipe"), c.Rating > 0 ? c.Stars : "Recipe book", "Recipes", c.RecipeId, done: true);
        }

        if (On("played"))
        {
            var games = db.Games.Select(g => new { g.Id, g.Title }).ToList().ToDictionary(g => g.Id, g => g.Title);
            foreach (var g in db.PlaySessions.Where(s => s.Date >= from && s.Date < to).Select(s => new { s.GameId, s.Date, s.Minutes }).ToList().GroupBy(s => (s.GameId, s.Date.Date)))
                Add("played", g.Key.Date, "Played " + games.GetValueOrDefault(g.Key.GameId, "a game"), Format.Hours(g.Sum(s => s.Minutes)), "Games", g.Key.GameId, done: true);
        }

        if (On("trades"))
        {
            var symbols = db.Stocks.Select(s => new { s.Id, s.Symbol }).ToList().ToDictionary(s => s.Id, s => s.Symbol);
            foreach (var t in db.StockTrades.Where(t => t.Date >= from && t.Date < to && (t.Kind == StockTradeKind.Buy || t.Kind == StockTradeKind.Sell || t.Kind == StockTradeKind.Dividend)).ToList())
            {
                var symbol = t.StockId is int sid ? symbols.GetValueOrDefault(sid, "") : "";
                var title = t.Kind switch
                {
                    StockTradeKind.Buy => $"Bought {StockFormat.Shares(t.Quantity)} {symbol}",
                    StockTradeKind.Sell => $"Sold {StockFormat.Shares(t.Quantity)} {symbol}",
                    _ => $"Dividend · {symbol}"
                };
                Add("trades", t.Date.Date, title, Amounts.Format(t.Total, currency), "Stocks", new ViewModels.StockTarget("Trades", TradeId: t.Id), done: true);
            }
        }

        return list;
    }

    public static readonly string[] MoodEmoji = ["", "😞", "😕", "😐", "🙂", "😄"];

    /// <summary>The instalments still to come for a loan (until it's paid off by the plan), from the next one on.</summary>
    public static IEnumerable<(DateTime Date, decimal Amount)> Instalments(LedgerData data, MoneyLoan loan, DateTime until)
    {
        var state = data.LoanStateOf(loan);
        if (state.NextDue is not { } due || state.Remaining <= 0 || state.Instalment <= 0) yield break;
        var balance = state.Remaining;
        var rate = loan.Rate / 1200m;
        for (int i = 0; i < 600 && balance > 0.005m && due < until; i++)
        {
            var interest = Math.Round(balance * rate, 2);
            var pay = Math.Min(state.Instalment, balance + interest);
            var principal = pay - interest;
            if (principal <= 0) { yield return (due, pay); yield break; } // the instalment doesn't cover the interest: one at a time
            yield return (due, pay);
            balance -= principal;
            var next = due.AddMonths(1);
            due = new DateTime(next.Year, next.Month, Math.Min(Math.Max(1, loan.PaymentDay), DateTime.DaysInMonth(next.Year, next.Month)));
        }
    }

    public static DateTime? ParseAirdate(string? airdate) =>
        !string.IsNullOrEmpty(airdate) && DateTime.TryParse(airdate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : null;
}
