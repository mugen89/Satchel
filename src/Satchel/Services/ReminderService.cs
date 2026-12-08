using System.Windows.Threading;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

public sealed record ReminderInfo(string Title, string Message, string Page, object? Parameter);

/// <summary>
/// Checks every 30 seconds while unlocked and raises reminders: events, tasks, bills, and (1.4.5) loan instalments, saving
/// goals, expiring files / cards / tokens, new episodes, the study streak, medicine doses and doctor visits.
/// </summary>
public sealed class ReminderService
{
    private readonly DataStore _store;
    private readonly SettingsService _settings;
    private readonly ToastService _toasts;
    private readonly NotificationService _notifications;
    private readonly HealthService _health;
    private readonly EpisodeService _episodes;
    private readonly HabitService _habits;
    private readonly Ledger _ledger;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly HashSet<string> _fired = [];
    private bool _checking;
    private DateTime _slowCheckAt = DateTime.MinValue;

    public ReminderService(DataStore store, SettingsService settings, ToastService toasts, NotificationService notifications, HealthService health, EpisodeService episodes,
        HabitService habits, Ledger ledger)
    {
        _habits = habits;
        _ledger = ledger;
        _store = store;
        _settings = settings;
        _toasts = toasts;
        _notifications = notifications;
        _health = health;
        _episodes = episodes;
        _timer.Tick += async (_, _) => await CheckAsync();
    }

    /// <summary>
    /// True the first time a reminder key is seen (kept in settings, so it isn't repeated after a restart). Keys end with
    /// ":yyyy-MM-dd" — the day they're about — and keys about days more than two months ago are dropped.
    /// </summary>
    private bool FirstTime(string key)
    {
        var s = _settings.Current;
        if (s.RemindedKeys.Contains(key) || !_fired.Add("k" + key)) return false;
        var cutoff = DateTime.Today.AddDays(-60).ToString("yyyy-MM-dd");
        s.RemindedKeys = [.. s.RemindedKeys.Where(k => string.CompareOrdinal(k[(k.LastIndexOf(':') + 1)..], cutoff) >= 0), key];
        _settings.ScheduleSave();
        return true;
    }

    private static string Day(DateTime d) => d.ToString("yyyy-MM-dd");

    private static string InDays(int days) => days switch
    {
        < -1 => $"{-days} days ago",
        -1 => "yesterday",
        0 => "today",
        1 => "tomorrow",
        _ => $"in {days} days"
    };

    public void Start()
    {
        _timer.Start();
        _ = CheckAsync();
    }

    public void Stop()
    {
        _timer.Stop();
        _fired.Clear();
    }

    private async Task CheckAsync()
    {
        if (_checking || !Security.Crypto.IsUnlocked) return;
        _checking = true;
        try
        {
            var now = DateTime.Now;
            var events = await _store.ListAsync<CalendarEvent>(q => q.Where(e => e.ReminderMinutes != null));
            foreach (var e in events)
            {
                foreach (var (start, _) in Recurrence.Occurrences(e, now.AddHours(-2), now.AddDays(2)))
                {
                    var trigger = start.AddMinutes(-(e.ReminderMinutes ?? 0));
                    if (trigger > now || now - trigger > TimeSpan.FromMinutes(45) || start < now.AddMinutes(-15)) continue;
                    var key = $"e{e.Id}:{start:O}";
                    if (!_fired.Add(key)) continue;
                    var minutes = (int)Math.Round((start - now).TotalMinutes);
                    var when = minutes <= 0 ? "now" : minutes < 60 ? $"in {minutes} min" : $"at {Format.Time(start)}";
                    Raise(new ReminderInfo(e.Title, $"{(e.IsAllDay ? "Today" : Format.Time(start))} · starts {when}", "Calendar", start.Date));
                }
            }

            var tasks = await _store.ListAsync<TaskItem>(q => q.Where(t => t.ReminderAt != null && t.State != TaskState.Done));
            foreach (var t in tasks)
            {
                if (t.ReminderAt is not { } at || at > now || now - at > TimeSpan.FromHours(1)) continue;
                if (!_fired.Add($"t{t.Id}:{at:O}")) continue;
                Raise(new ReminderInfo(t.Title, t.HasDue ? $"Task due {t.DueText}" : "Task reminder", "Tasks", t.Id));
            }

            // Subscriptions and bills: once per due date, RemindDays ahead (0 = never). Remembered in the
            // settings so a payment isn't announced again after every unlock or restart.
            var subs = await _store.ListAsync<Subscription>(q => q.Where(s => s.IsActive && s.RemindDays > 0));
            var announced = _settings.Current.RemindedPayments;
            foreach (var s in subs)
            {
                int days = s.DaysUntilDue;
                var key = $"{s.Id}:{s.NextDue:yyyy-MM-dd}";
                if (days > s.RemindDays || days < -7 || announced.Contains(key) || !_fired.Add("s" + key)) continue;
                // Keep the list short: drop entries for due dates more than two months old.
                var cutoff = DateTime.Today.AddDays(-60).ToString("yyyy-MM-dd");
                announced = [.. announced.Where(k => string.CompareOrdinal(k[(k.IndexOf(':') + 1)..], cutoff) >= 0), key];
                _settings.Current.RemindedPayments = announced;
                _settings.ScheduleSave();
                var when = days switch
                {
                    < -1 => $"was due {-days} days ago",
                    -1 => "was due yesterday",
                    0 => "is due today",
                    1 => "is due tomorrow",
                    _ => $"is due in {days} days"
                };
                var what = s.Kind == MoneyKind.Bill ? "Bill" : "Payment";
                Raise(new ReminderInfo(s.Name, $"{what} of {Subscription.FormatMoney(s.Amount, s.Currency)} {when}{(s.AutoPay ? " · auto-pay" : "")}", "Money", s.Id));
            }

            await CheckMedicineAsync(now);
            await CheckHabitsAsync(now);
            await CheckVisitsAsync(now);
            CheckStudy(now);
            // The rest changes once a day at most: every few minutes is plenty.
            if (now - _slowCheckAt > TimeSpan.FromMinutes(5))
            {
                _slowCheckAt = now;
                await CheckLoansAndGoalsAsync();
                await CheckExpiryAsync();
                await CheckEpisodesAsync();
                await CheckHomeAsync();
                await CheckGiftsAsync();
                await CheckMetersAsync(now);
                await CheckLicensesAsync(now);
                await CheckTripsAsync(now);
                await CheckMoneyAheadAsync(now);
            }
        }
        catch (Exception ex)
        {
            // Reminders are best effort.
            App.Log("Reminders", ex);
        }
        finally
        {
            _checking = false;
        }
    }

    /// <summary>
    /// 2.0.0 (43): will the money be there? A week ahead, once per account and day: a payment that would take the account it's
    /// paid from below zero — below the floor you chose for it, a card past its limit — counting what's due before it and
    /// what's already in the ledger dated ahead. Not while Money is private and hidden (it's said after).
    /// </summary>
    private async Task CheckMoneyAheadAsync(DateTime now)
    {
        if (PrivacyState.IsTabHidden("Money")) return;
        var d = await _ledger.LoadAsync();
        var today = now.Date;
        var to = today.AddDays(ViewModels.MoneyAhead.BellDays - 1);
        var ahead = ViewModels.MoneyAhead.Work(d, ViewModels.UpcomingBillsWidget.RowsFor(d, today, to), today, to);
        foreach (var a in ahead.Accounts.Where(a => a.IsShort))
        {
            var row = a.FirstShort!;
            var day = row.Date.Date < today ? today : row.Date.Date;
            if (!FirstTime($"short{a.Account.Id}:{Day(day)}")) continue;
            Raise(new ReminderInfo($"{a.Name} may run short",
                $"{row.Name} ({row.AmountText}) {ViewModels.MoneyAhead.When(row)} would take it to {ViewModels.MoneyAhead.Money(a.ShortAt, a.Currency)} — {a.Below}",
                "Money", row.Bill?.Id ?? (object)"Loans"));
        }
    }

    /// <summary>Loan instalments a few days ahead (like bills); saving goals a week before their date while there's still some to save.</summary>
    private async Task CheckLoansAndGoalsAsync()
    {
        var (loans, payments, goals) = await _store.RunAsync(db => (db.MoneyLoans.Where(l => l.Status == LoanStatus.Active).ToList(), db.LoanPayments.ToList(),
            db.MoneyGoals.Where(g => g.Status == GoalStatus.Active && g.TargetDate != null).ToList()));
        var currency = _settings.Current.Currency;
        var data = new LedgerData([], [], [], [], [], [], [], goals, loans, payments, [], currency, 1);
        foreach (var loan in loans)
        {
            int remind = loan.RemindDays ?? 3;
            if (remind <= 0) continue;
            var state = data.LoanStateOf(loan);
            if (state.NextDue is not { } due || state.Remaining <= 0) continue;
            int days = (due.Date - DateTime.Today).Days;
            if (days > remind || days < -7 || !FirstTime($"loan{loan.Id}:{Day(due)}")) continue;
            var amount = Math.Min(state.Instalment, state.Remaining + Math.Round(state.Remaining * loan.Rate / 1200m, 2));
            var what = loan.IsLentOut ? "Repayment to you" : "Loan instalment";
            Raise(new ReminderInfo(loan.Name, $"{what} of {Amounts.Format(amount, currency)} {(days < 0 ? "was due " : "is due ")}{InDays(days)}", "Money",
                new ViewModels.MoneyTarget("Loans", loan.Id)));
        }
        foreach (var g in goals)
        {
            if (g.TargetDate is not { } date || g.Remaining <= 0) continue;
            int days = (date.Date - DateTime.Today).Days;
            if (days is > 7 or < 0 || !FirstTime($"goal{g.Id}:{Day(date)}")) continue;
            Raise(new ReminderInfo(g.Name, $"Saving goal: {Amounts.Format(g.Remaining, currency)} still to put aside, {(days == 0 ? "and the date is today" : "the date is " + InDays(days))}",
                "Money", new ViewModels.MoneyTarget("Goals")));
        }
    }

    /// <summary>
    /// Files in the File vault and vault cards / tokens: N days before they expire, a week before, and on the day. 1.5.4: a
    /// document warns as early as its kind needs (a passport six months ahead) or as you set it, and a contract with a notice
    /// period also before the last day to cancel it.
    /// </summary>
    private async Task CheckExpiryAsync()
    {
        int ahead = _settings.Current.ExpiryRemindDays;
        if (ahead <= 0) return;
        var limit = DateTime.Today.AddDays(ahead);
        var fileLimit = DateTime.Today.AddDays(Math.Max(ahead, 400));
        var (files, accounts, profiles) = await _store.RunAsync(db => (
            db.VaultFiles.Where(f => f.ExpiresAt != null && f.ExpiresAt <= fileLimit && f.TrashedAt == null).Select(f => new { f.Id, f.Name, f.FileName, f.ExpiresAt, f.DocumentJson }).ToList(),
            db.Accounts.Where(a => a.ExpiresAt != null && a.ExpiresAt <= limit).Select(a => new { a.Id, a.Label, a.ProfileId, a.ExpiresAt }).ToList(),
            db.Profiles.Select(p => new { p.Id, p.Name }).ToList().ToDictionary(p => p.Id, p => p.Name)));

        // The step of the warning: N days before, a week before, the day itself (each said once).
        string? Step(DateTime expires)
        {
            int days = (expires.Date - DateTime.Today).Days;
            if (days < -3) return null;
            return days <= 0 ? "day" : days <= 7 ? "week" : "ahead";
        }

        foreach (var f in files)
        {
            var date = f.ExpiresAt!.Value;
            int days = (date.Date - DateTime.Today).Days;
            var name = string.IsNullOrWhiteSpace(f.Name) ? f.FileName : f.Name;
            var doc = VaultDocument.Parse(f.DocumentJson);
            if (doc.IsDocument)
            {
                var what = doc.Title;
                // a contract or insurance with notice: the last day to cancel it — two weeks before, three days before, on the day
                if (doc.NoticeDays > 0)
                {
                    var cancel = date.Date.AddDays(-doc.NoticeDays);
                    int left = (cancel - DateTime.Today).Days;
                    string? cstep = left < 0 ? null : left == 0 ? "day" : left <= 3 ? "soon" : left <= 14 ? "ahead" : null;
                    if (cstep != null && FirstTime($"xn{f.Id}{cstep}:{Day(cancel)}"))
                        Raise(new ReminderInfo(name, $"{what}: cancel by {Format.Date(cancel)} ({InDays(left)}) if it shouldn't {(doc.AutoRenews ? "renew" : "go on")} (File vault)", "Files", f.Id));
                }
                // its own warning time (0 = never)
                int lead = doc.Lead;
                if (lead <= 0) continue;
                string? dstep = days < -3 ? null : days <= 0 ? "day" : days <= 7 ? "week" : days <= lead ? "ahead" : null;
                if (dstep == null || !FirstTime($"xf{f.Id}{dstep}:{Day(date)}")) continue;
                Raise(new ReminderInfo(name, days < 0 ? $"{what} ran out {InDays(days)} (File vault)" : $"{what} runs out {InDays(days)} — {Format.Date(date)} (File vault)", "Files", f.Id));
                continue;
            }
            if (date.Date > limit) continue;
            if (Step(date) is not { } step || !FirstTime($"xf{f.Id}{step}:{Day(date)}")) continue;
            Raise(new ReminderInfo(name, days < 0 ? $"Expired {InDays(days)} (File vault)" : $"Expires {InDays(days)} — {Format.Date(date)} (File vault)", "Files", f.Id));
        }
        foreach (var a in accounts)
        {
            var date = a.ExpiresAt!.Value;
            if (Step(date) is not { } step || !FirstTime($"xa{a.Id}{step}:{Day(date)}")) continue;
            int days = (date.Date - DateTime.Today).Days;
            var profile = profiles.GetValueOrDefault(a.ProfileId, "");
            var name = string.IsNullOrWhiteSpace(a.Label) ? profile : a.Label;
            Raise(new ReminderInfo(name, (days < 0 ? $"Expired {InDays(days)}" : $"Expires {InDays(days)} — {Format.Date(date)}") + (profile.Length > 0 && profile != name ? $" ({profile})" : ""),
                "Vault", a.ProfileId));
        }
    }

    /// <summary>A new episode of a show you're watching (or plan to): on the day it airs, or within two days if Satchel wasn't open.</summary>
    private async Task CheckEpisodesAsync()
    {
        if (!_settings.Current.EpisodeAlerts) return;
        await _episodes.RefreshIfDueAsync();
        var shows = await _store.RunAsync(db => db.WatchItems.Where(w => w.Kind == WatchKind.Show && (w.Status == WatchStatus.Watching || w.Status == WatchStatus.Planned))
            .Select(w => new { w.Id, w.Title, w.EpisodesJson, w.Status }).ToList());
        foreach (var show in shows)
        {
            var fresh = WatchItem.ParseEpisodes(show.EpisodesJson)
                .Where(e => !e.Watched && CalendarFeed.ParseAirdate(e.Airdate) is { } d && d <= DateTime.Today && d >= DateTime.Today.AddDays(-2)).ToList();
            // A planned show: only its premiere is news.
            if (show.Status == WatchStatus.Planned) fresh = fresh.Where(e => e.Season == 1 && e.Number == 1).ToList();
            if (fresh.Count == 0) continue;
            var first = fresh[0];
            if (!fresh.Select(e => FirstTime($"ep{show.Id}s{e.Season}e{e.Number}:{e.Airdate}")).ToList().Any(x => x)) continue;
            var message = fresh.Count == 1 ? $"New episode: {first.Label}" : $"{fresh.Count} new episodes, from {first.Code}";
            Raise(new ReminderInfo(show.Title, message + (CalendarFeed.ParseAirdate(first.Airdate) == DateTime.Today ? " — out today" : ""), "Watching", show.Id));
        }
    }

    /// <summary>The evening nudge when today's study goal (or the streak) is still open.</summary>
    /// <summary>
    /// True the first time in two months a reminder starting so comes up — for what has no date of its own (a distance): the
    /// key gets today's date, and keys are kept two months.
    /// </summary>
    private bool FirstTimeSince(string prefix) =>
        !_settings.Current.RemindedKeys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal)) && FirstTime(prefix + Day(DateTime.Today));

    /// <summary>
    /// 2.0.0, Home &amp; car: a job's date as early as it asks (its own lead, a week before, on the day — up to three days late),
    /// by distance once a vehicle's reading comes near (once, and again two months later if it's still not done), and a
    /// warranty as other things that expire. Nothing for what's gone.
    /// </summary>
    private async Task CheckHomeAsync()
    {
        var (items, jobs, readings) = await _store.RunAsync(db => (
            db.HomeItems.Select(i => new { i.Id, i.Kind, i.Name, i.IsGone, i.WarrantyUntil }).ToList(),
            db.HomeJobs.Where(j => j.RemindDays >= 0 && (j.DueOn != null || j.DueKm > 0)).ToList(),
            db.HomeLogs.Where(l => l.Odometer > 0).Select(l => new { l.ItemId, l.Odometer }).ToList()));
        var today = DateTime.Today;
        string NameOf(int id) => items.FirstOrDefault(i => i.Id == id) is { } i
            ? string.IsNullOrWhiteSpace(i.Name) ? (i.Kind == HomeItemKind.Vehicle ? "A vehicle" : "A thing") : i.Name.Trim()
            : "Home";
        var gone = items.Where(i => i.IsGone).Select(i => i.Id).ToHashSet();
        foreach (var job in jobs.Where(j => !gone.Contains(j.ItemId)))
        {
            var title = $"{job.DisplayTitle} · {NameOf(job.ItemId)}";
            var target = new HomeTarget("Job", job.Id);
            if (job.DueOn is { } due)
            {
                int days = (due.Date - today).Days;
                string? step = days < -3 ? null : days <= 0 ? "day" : days <= 7 ? (job.RemindDays >= 7 ? "week" : null) : days <= job.RemindDays ? "ahead" : null;
                if (step != null && FirstTime($"hj{job.Id}{step}:{Day(due)}"))
                    Raise(new ReminderInfo(title, days < 0 ? $"Was due {InDays(days)} — {Format.Date(due)}" : days == 0 ? "Due today" : $"Due {InDays(days)} — {Format.Date(due)}",
                        "HomeCar", target));
            }
            if (job.DueKm > 0)
            {
                int reading = Math.Max(readings.Where(r => r.ItemId == job.ItemId).Select(r => r.Odometer).DefaultIfEmpty(0).Max(),
                    jobs.Where(j => j.ItemId == job.ItemId).Select(j => j.LastDoneKm).DefaultIfEmpty(0).Max());
                if (reading <= 0) continue;
                int left = job.DueKm - reading;
                string? step = left <= 0 ? "late" : left <= HomeMath.KmSoon(job) ? "soon" : null;
                if (step != null && FirstTimeSince($"hk{job.Id}{step}k{job.DueKm}:"))
                    Raise(new ReminderInfo(title, left <= 0
                        ? $"Due at {HomeMath.Km(job.DueKm)}, and the reading is {HomeMath.Km(reading)}"
                        : $"Due at {HomeMath.Km(job.DueKm)} — {HomeMath.Km(left)} to go", "HomeCar", target));
            }
        }
        int ahead = _settings.Current.ExpiryRemindDays;
        if (ahead <= 0) return;
        foreach (var i in items.Where(i => !i.IsGone && i.WarrantyUntil != null))
        {
            var until = i.WarrantyUntil!.Value.Date;
            int days = (until - today).Days;
            string? step = days < -3 || days > ahead ? null : days <= 0 ? "day" : days <= 7 ? "week" : "ahead";
            if (step == null || !FirstTime($"hw{i.Id}{step}:{Day(until)}")) continue;
            Raise(new ReminderInfo(NameOf(i.Id), days < 0 ? $"The warranty ended {InDays(days)}" : days == 0 ? "The warranty ends today" : $"The warranty ends {InDays(days)} — {Format.Date(until)}",
                "HomeCar", new HomeTarget("Item", i.Id)));
        }
    }

    /// <summary>
    /// 2.0.0: a week before a contact's birthday or name day (or later, up to the day, if Satchel wasn't open) — for those with
    /// gift ideas, or gifts given before: the day, the ideas and what was given. Once for each day.
    /// </summary>
    private async Task CheckGiftsAsync()
    {
        var (contacts, giftContacts) = await _store.RunAsync(db => (
            db.Contacts.Where(c => c.Birthday != null || c.NameDay > 0).ToList(),
            db.GiftIdeas.Select(g => g.ContactId).Distinct().ToList()));
        if (giftContacts.Count == 0) return;
        var currency = _settings.Current.Currency;
        foreach (var c in contacts.Where(c => giftContacts.Contains(c.Id)))
        {
            foreach (var o in Gifts.Next(c).Where(o => o.Days <= Gifts.AheadDays))
            {
                if (!FirstTime($"gift{c.Id}{o.Kind}:{Day(o.Date)}")) continue;
                var (ideas, given) = await Gifts.ForContactAsync(_store, c.Id, currency);
                var summary = Gifts.Summary(ideas, given);
                if (summary.Length == 0) continue;
                Raise(new ReminderInfo($"{c.FullName} · {o.Text}", $"{Format.FriendlyDay(o.Date)} — {summary}", "Contacts", c.Id));
            }
        }
    }

    private void CheckStudy(DateTime now)
    {
        var s = _settings.Current;
        if (!s.StudyReminder || !TimeSpan.TryParse(s.StudyReminderTime, CultureInfoInvariant, out var at) || now.TimeOfDay < at || now.TimeOfDay > at + TimeSpan.FromHours(3)) return;
        var key = $"study:{Day(now)}";
        if (s.RemindedKeys.Contains(key) || _fired.Contains("k" + key)) return;
        _ = StudyNudgeAsync(key);
    }

    private static readonly System.Globalization.CultureInfo CultureInfoInvariant = System.Globalization.CultureInfo.InvariantCulture;

    private async Task StudyNudgeAsync(string key)
    {
        var s = _settings.Current;
        var since = DateTime.Today.AddDays(-400);
        var sessions = await _store.RunAsync(db => db.StudySessions.Where(x => x.Date >= since).Select(x => new { x.Date, x.Minutes }).ToList());
        if (sessions.Count == 0) return; // nothing studied yet: nothing to keep going
        var progress = StudyGoal.Of(sessions.Select(x => (x.Date, x.Minutes)), s.StudyGoalKind, s.StudyGoalMinutes);
        if (progress.Message is not { } message || !FirstTime(key)) return;
        Raise(new ReminderInfo("Learning", message, "Learning", null));
    }

    /// <summary>Medicine at its time of day (once per dose), with "Taken" on the reminder; a low stock once a day.</summary>
    private async Task CheckMedicineAsync(DateTime now)
    {
        var today = DateTime.Today;
        var (meds, logs) = await _store.RunAsync(db => (db.Medications.Where(m => m.IsActive).ToList(),
            db.MedicationDoses.Where(d => d.ScheduledAt >= today && d.ScheduledAt < today.AddDays(1)).ToList()));
        if (meds.Count == 0) return;
        foreach (var dose in HealthService.Plan(meds.Where(m => m.Remind), logs, today))
        {
            if (!dose.IsOpen || dose.At > now || now - dose.At > TimeSpan.FromHours(2)) continue;
            var m = dose.Medication;
            if (!FirstTime($"med{m.Id}t{dose.At:HHmm}:{Day(dose.At)}")) continue;
            var text = (m.Dose.Length > 0 ? m.Dose + " · " : "") + Format.Time(dose.At) + (m.Purpose.Length > 0 ? " · " + m.Purpose : "");
            var medicationId = m.Id;
            var at = dose.At;
            Raise(new ReminderInfo("💊 " + m.DisplayName, text, "Health", new HealthTarget("Medication", m.Id)), "Taken", async () =>
            {
                await _health.TakeAsync(medicationId, at);
                _toasts.Success($"{m.DisplayName} taken");
            });
        }
        // Running low: said again every three days until there's more.
        var recent = Day(today.AddDays(-2));
        foreach (var m in meds.Where(m => m.IsLow))
        {
            var prefix = $"refill{m.Id}:";
            if (_settings.Current.RemindedKeys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal) && string.CompareOrdinal(k[prefix.Length..], recent) >= 0)) continue;
            if (FirstTime(prefix + Day(today)))
                Raise(new ReminderInfo(m.DisplayName, m.Stock <= 0 ? "None left — time to get more" : $"Only {m.Stock} left — time to get more", "Health", new HealthTarget("Medication", m.Id)));
        }
    }

    /// <summary>
    /// 2.0.0 Habits: at a habit's time, on a day it's due and not done yet; a weekly one only once the days left in the week are
    /// just enough (or too few) for what's still to do. Said once a day, not hours late (Satchel wasn't running); Done ticks it.
    /// </summary>
    private async Task CheckHabitsAsync(DateTime now)
    {
        var today = now.Date;
        var weekStart = HabitMath.WeekStart(today);
        int minutes = (int)now.TimeOfDay.TotalMinutes;
        var (habits, checks) = await _store.RunAsync(db => (
            db.Habits.Where(h => !h.IsPaused && h.RemindAt != null && h.RemindAt <= minutes).ToList(),
            db.HabitChecks.Where(c => c.Day >= weekStart).Select(c => new { c.HabitId, c.Day, c.Count }).ToList()));
        foreach (var h in habits)
        {
            if (minutes - h.RemindAt!.Value > 180 || !HabitMath.IsDue(h, today)) continue;
            var counts = checks.Where(c => c.HabitId == h.Id).GroupBy(c => c.Day.Date).ToDictionary(g => g.Key, g => g.Sum(c => c.Count));
            int target = Math.Max(1, h.Target);
            string text;
            if (h.IsWeekly)
            {
                int left = target - HabitMath.CountInWeek(counts, today), daysLeft = 8 - HabitMath.DayNumber(today);
                if (left <= 0 || daysLeft > left || HabitMath.CountOn(counts, today) > 0) continue;
                text = (left == 1 ? "Once more this week" : $"{left} more times this week") + (daysLeft == 1 ? " — today's the last day" : $" — {daysLeft} days left");
            }
            else
            {
                int done = HabitMath.CountOn(counts, today);
                if (done >= target) continue;
                text = h.IsCounted ? $"{done} of {target} today" : "Not done yet today";
            }
            if (!FirstTime($"habit{h.Id}:{Day(today)}")) continue;
            var why = h.Notes.Split('\n', 2)[0].Trim();
            var habit = h;
            Raise(new ReminderInfo(h.DisplayName, text + (why.Length > 0 ? " · " + why : ""), "Habits", h.Id), h.IsCounted && !h.IsWeekly ? "One more" : "Done", async () =>
            {
                int count = await _habits.DoneAsync(habit, today);
                _toasts.Success(habit.IsCounted && !habit.IsWeekly && count < habit.Target ? $"{habit.DisplayName} — {count} of {habit.Target} today" : $"{habit.DisplayName} — done");
            });
        }
    }

    /// <summary>
    /// 2.0.0 Meters: a meter's day to be read has come (from eight in the morning) and it wasn't read from five days before
    /// it. Once a month; Open goes to the meter with its reading to write down.
    /// </summary>
    private async Task CheckMetersAsync(DateTime now)
    {
        if (now.Hour < 8) return;
        var today = now.Date;
        var (meters, last) = await _store.RunAsync(db => (
            db.UtilityMeters.Where(m => m.RemindDay != null).ToList(),
            db.MeterReadings.GroupBy(r => r.MeterId).Select(g => new { MeterId = g.Key, Last = g.Max(r => r.Date) }).ToList()));
        foreach (var m in meters)
        {
            var lastRead = last.FirstOrDefault(l => l.MeterId == m.Id)?.Last;
            if (!MeterMath.IsDueToRead(m, lastRead, today)) continue;
            var on = new DateTime(today.Year, today.Month, Math.Min(m.RemindDay!.Value, DateTime.DaysInMonth(today.Year, today.Month)));
            if (!FirstTime($"meter{m.Id}:{Day(on)}")) continue;
            Raise(new ReminderInfo(m.DisplayName, "Time to read it · " + MeterMath.ReadAgo(lastRead, today), "Meters", "read:" + m.Id));
        }
    }

    /// <summary>
    /// 2.0.0 Licences &amp; keys: a key's renewal, end or day to redeem by is its reminder's days away or less (from eight in
    /// the morning; not for one given away, or one without a reminder). Once for each such day; Open goes to the key.
    /// </summary>
    private async Task CheckLicensesAsync(DateTime now)
    {
        if (now.Hour < 8) return;
        var today = now.Date;
        var keys = await _store.RunAsync(db => db.LicenseKeys.Where(k => k.EndsOn != null && k.RemindDays >= 0 && k.State != LicenseState.GivenAway).ToList());
        foreach (var k in keys)
        {
            if (!LicenseMath.IsDueToRemind(k, today) || LicenseMath.NextEnd(k, today) is not { } end) continue;
            if (!FirstTime($"license{k.Id}:{Day(end)}")) continue;
            Raise(new ReminderInfo(k.DisplayName, LicenseMath.EndText(k, today), "Licenses", k.Id));
        }
    }

    /// <summary>2.0.0 Travel: the evening before a trip (from six), what's left to pack and the first booking — once, for each trip.</summary>
    private async Task CheckTripsAsync(DateTime now)
    {
        if (now.Hour < 18) return;
        var tomorrow = now.Date.AddDays(1);
        var after = tomorrow.AddDays(1);
        var trips = await _store.RunAsync(db => db.Trips.Where(t => t.RemindBefore && t.StartsOn != null && t.StartsOn >= tomorrow && t.StartsOn < after).ToList());
        foreach (var t in trips)
        {
            if (!FirstTime($"trip{t.Id}:{Day(tomorrow)}")) continue;
            int id = t.Id;
            var (packed, all, first) = await _store.RunAsync(db => (db.TripPacks.Count(p => p.TripId == id && p.IsPacked), db.TripPacks.Count(p => p.TripId == id),
                TravelMath.FirstBooking(db.TripItems.Where(i => i.TripId == id).ToList())));
            Raise(new ReminderInfo(t.DisplayName, TravelMath.RemindText(packed, all, first), "Travel", t.Id));
        }
    }

    /// <summary>Doctor visits, tests and check-ups, the chosen time before.</summary>
    private async Task CheckVisitsAsync(DateTime now)
    {
        var horizon = now.AddDays(3);
        var visits = await _store.RunAsync(db => db.HealthVisits.Where(v => !v.IsDone && v.RemindMinutes != null && v.Date <= horizon && v.Date >= now.AddDays(-1)).ToList());
        foreach (var v in visits)
        {
            var start = v.HasTime ? v.Date : v.Date.Date.AddHours(9);
            var trigger = start.AddMinutes(-(v.RemindMinutes ?? 0));
            if (trigger > now || start < now.AddMinutes(-15) || !FirstTime($"visit{v.Id}:{Day(start)}")) continue;
            var minutes = (int)Math.Round((start - now).TotalMinutes);
            var when = minutes <= 0 ? "now" : minutes < 60 ? $"in {minutes} min" : start.Date == now.Date ? $"today at {Format.Time(start)}" :
                start.Date == now.Date.AddDays(1) ? (v.HasTime ? $"tomorrow at {Format.Time(start)}" : "tomorrow") : $"{Format.FriendlyDay(start)}{(v.HasTime ? " at " + Format.Time(start) : "")}";
            Raise(new ReminderInfo(v.DisplayTitle, $"{v.KindText} {when}" + (v.WhoText.Length > 0 ? " · " + v.WhoText : ""), "Health", new HealthTarget("Visits", v.Id)));
        }
    }

    /// <summary>
    /// A toast for 15 seconds, the reminder sound and the taskbar flash — or, in quiet hours, it waits in the bell until they
    /// end (2.0.0). Open goes to the item, also later from the bell; <paramref name="action"/> (Taken…) is a button of its own.
    /// </summary>
    private void Raise(ReminderInfo info, string? actionText = null, Func<Task>? action = null) =>
        _notifications.Notify(NotificationSort.Reminder, info.Message, (info.Title.StartsWith("💊") ? "" : "🔔 ") + info.Title,
            page: info.Page, parameter: info.Parameter, actionText: actionText, action: action != null ? () => _ = action() : null, durationMs: 15000);

    // ----- 2.0.0: while Satchel is locked -----

    private readonly DispatcherTimer _lockedTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private List<DateTime> _lockedDue = [];
    private readonly HashSet<DateTime> _lockedSaid = [];
    private DateTime _lockedSince, _lockedReadAt = DateTime.MinValue;
    private bool _lockedChecking, _lockedReadFailed, _lockedTimerHooked;

    /// <summary>"Unlock" on a reminder that came while Satchel was locked.</summary>
    public event Action? UnlockRequested;

    /// <summary>
    /// 2.0.0: Satchel is locked (or not unlocked since it started). When a timed reminder falls due — an event, a task, a
    /// medicine dose, a doctor visit — a toast says one is due and when, not what: only the times are read (what they're about
    /// is encrypted, and private). After unlocking the reminder itself shows as always.
    /// </summary>
    public void StartLocked()
    {
        if (!_lockedTimerHooked)
        {
            _lockedTimerHooked = true;
            _lockedTimer.Tick += async (_, _) => await CheckLockedAsync(DateTime.Now);
        }
        _lockedSince = DateTime.Now;
        _lockedSaid.Clear();
        _lockedDue = [];
        _lockedReadAt = DateTime.MinValue;
        _lockedReadFailed = false;
        _lockedTimer.Start();
    }

    public void StopLocked()
    {
        _lockedTimer.Stop();
        _lockedDue = [];
        _lockedSaid.Clear();
    }

    /// <summary>The half-minute check while locked is on (tests turn it off and say themselves when "now" is).</summary>
    internal bool LockedTimerOn
    {
        get => _lockedTimer.IsEnabled;
        set => _lockedTimer.IsEnabled = value;
    }

    /// <summary>How many fell due now and were said (the times are read again every half hour). Tests give their own "now".</summary>
    internal async Task<int> CheckLockedAsync(DateTime now)
    {
        if (_lockedChecking) return 0;
        _lockedChecking = true;
        try
        {
            if (now - _lockedReadAt > TimeSpan.FromMinutes(30))
            {
                _lockedReadAt = now;
                try
                {
                    _lockedDue = await DueTimesAsync(now.AddHours(-1), now.AddHours(26));
                    _lockedReadFailed = false;
                }
                catch (Exception ex)
                {
                    // the drive may be gone while Satchel is locked: noted once (and tried again in half an hour)
                    if (!_lockedReadFailed) App.Log("Reminders while locked", ex);
                    _lockedReadFailed = true;
                }
            }
            var due = _lockedDue.Where(t => t <= now && t > _lockedSince && now - t < TimeSpan.FromMinutes(45) && !_lockedSaid.Contains(t)).ToList();
            if (due.Count == 0) return 0;
            _lockedSaid.UnionWith(due);
            // quiet hours: nothing pops up (they show after unlocking, as always)
            if (NotificationService.IsQuietAt(_settings.Current, now)) return 0;
            var message = due.Count == 1
                ? $"A reminder is due at {Format.Time(due[0])} — unlock Satchel to see it."
                : $"{due.Count} reminders are due — unlock Satchel to see them.";
            _toasts.ShowFor(null, message, ToastKind.Info, "Unlock", 15000, "🔔 Reminder", () => UnlockRequested?.Invoke());
            if (_settings.Current.ReminderSound) System.Media.SystemSounds.Asterisk.Play();
            WindowFlash.Flash();
            return due.Count;
        }
        finally
        {
            _lockedChecking = false;
        }
    }

    /// <summary>
    /// 2.0.0: when the timed reminders between <paramref name="from"/> and <paramref name="to"/> fall due — events, tasks,
    /// medicine doses and doctor visits. Times only (no titles), so it works while Satchel is locked.
    /// </summary>
    internal async Task<List<DateTime>> DueTimesAsync(DateTime from, DateTime to)
    {
        var (events, tasks, meds, doses, visits) = await _store.RunAsync(db => (
            db.Events.Where(e => e.ReminderMinutes != null).Select(e => new
            {
                e.Start, e.End, e.IsAllDay, e.Recurrence, e.RecurrenceInterval, e.RecurrenceDays, e.RecurrenceUntil, e.RecurrenceCount, e.RecurrenceExceptions, e.ReminderMinutes
            }).ToList(),
            db.Tasks.Where(t => t.ReminderAt != null && t.ReminderAt >= from && t.ReminderAt <= to && t.State != TaskState.Done).Select(t => t.ReminderAt!.Value).ToList(),
            db.Medications.Where(m => m.IsActive && m.Remind && !m.AsNeeded).Select(m => new { m.Id, m.Times, m.Days, m.StartDate, m.EndDate }).ToList(),
            db.MedicationDoses.Where(d => d.ScheduledAt >= from.Date && d.ScheduledAt < to.Date.AddDays(1)).Select(d => new { d.MedicationId, d.ScheduledAt, d.TakenAt, d.Skipped }).ToList(),
            db.HealthVisits.Where(v => !v.IsDone && v.RemindMinutes != null && v.Date >= from.AddDays(-1) && v.Date <= to.AddDays(3)).Select(v => new { v.Date, v.HasTime, v.RemindMinutes }).ToList()));
        var times = new List<DateTime>();
        foreach (var x in events)
        {
            var e = new CalendarEvent
            {
                Start = x.Start, End = x.End, IsAllDay = x.IsAllDay, Recurrence = x.Recurrence, RecurrenceInterval = x.RecurrenceInterval, RecurrenceDays = x.RecurrenceDays,
                RecurrenceUntil = x.RecurrenceUntil, RecurrenceCount = x.RecurrenceCount, RecurrenceExceptions = x.RecurrenceExceptions
            };
            int lead = x.ReminderMinutes ?? 0;
            foreach (var (start, _) in Recurrence.Occurrences(e, from, to.AddMinutes(Math.Max(0, lead))))
            {
                var trigger = start.AddMinutes(-lead);
                if (trigger >= from && trigger <= to) times.Add(trigger);
            }
        }
        times.AddRange(tasks);
        var medications = meds.Select(m => new Medication { Id = m.Id, Times = m.Times, Days = m.Days, StartDate = m.StartDate, EndDate = m.EndDate, IsActive = true, Remind = true }).ToList();
        var logs = doses.Select(d => new MedicationDose { MedicationId = d.MedicationId, ScheduledAt = d.ScheduledAt, TakenAt = d.TakenAt, Skipped = d.Skipped }).ToList();
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
            times.AddRange(HealthService.Plan(medications, logs, day).Where(d => d.IsOpen && d.At >= from && d.At <= to).Select(d => d.At));
        foreach (var v in visits)
        {
            var start = v.HasTime ? v.Date : v.Date.Date.AddHours(9);
            var trigger = start.AddMinutes(-(v.RemindMinutes ?? 0));
            if (trigger >= from && trigger <= to) times.Add(trigger);
        }
        times.Sort();
        return times;
    }
}
