using System.Net.Http;
using System.Text.Json;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services.Mail;

namespace Satchel.Services;

/// <summary>Opens a message in the Mail tab (account and Gmail message id).</summary>
public sealed record MailTarget(int AccountId, string RemoteId);

/// <summary>
/// Mail accounts (Gmail): signing in through the browser, keeping each account's sign-in encrypted, and a copy of recent
/// mail on this PC (encrypted like everything else) so the inbox opens instantly and can be read offline. While Satchel is
/// open and unlocked it checks for new mail every few minutes, using Gmail's change history (only what changed travels).
/// </summary>
public sealed class MailService
{
    private const string AppKey = "mail.google.app";
    private static string TokenKey(int accountId) => $"mail.token.{accountId}";
    private const int KeepPerAccount = 4000;

    private readonly DataStore _store;
    private readonly SettingsService _settings;
    private readonly ToastService _toasts;
    private readonly NotificationService _notifications;
    private readonly WebService _web;
    private readonly Dictionary<int, (string Token, DateTime Expires)> _access = [];
    private readonly SemaphoreSlim _syncGate = new(1, 1);
    private DispatcherTimer? _timer;
    private GoogleApp? _app;

    public MailService(DataStore store, SettingsService settings, ToastService toasts, NotificationService notifications, WebService web)
    {
        _store = store;
        _settings = settings;
        _toasts = toasts;
        _notifications = notifications;
        _web = web;
        _settings.Changed += name => { if (name == nameof(AppSettings.MailCheckMinutes) && _started) Start(); };
    }

    /// <summary>Accounts or messages changed (the Mail page reloads its lists).</summary>
    public event Action? Changed;
    /// <summary>Unread messages in the inboxes (the sidebar badge).</summary>
    public event Action<int>? UnreadChanged;
    /// <summary>"Open" on a new-mail notification.</summary>
    public event Action<MailTarget?>? OpenRequested;

    public bool IsOnline => _web.IsAvailable;
    public int UnreadTotal { get; private set; }

    // ===== the Google app =====

    public async Task<GoogleApp?> GetAppAsync()
    {
        if (_app != null) return _app;
        var json = await _store.GetSecureAsync(AppKey);
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { _app = JsonSerializer.Deserialize<GoogleApp>(json); }
        catch (JsonException) { _app = null; }
        return _app is { IsSet: true } ? _app : null;
    }

    public async Task SaveAppAsync(GoogleApp app)
    {
        _app = app;
        _access.Clear();
        await _store.SetSecureAsync(AppKey, JsonSerializer.Serialize(app));
    }

    // ===== accounts =====

    public Task<List<MailAccount>> AccountsAsync() => _store.ListAsync<MailAccount>(q => q.OrderBy(a => a.SortOrder).ThenBy(a => a.Id));

    private async Task<GoogleTokens?> TokensAsync(int accountId)
    {
        var json = await _store.GetSecureAsync(TokenKey(accountId));
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<GoogleTokens>(json); }
        catch (JsonException) { return null; }
    }

    private Task SaveTokensAsync(int accountId, GoogleTokens tokens) => _store.SetSecureAsync(TokenKey(accountId), JsonSerializer.Serialize(tokens));

    /// <summary>One pacer per account: Gmail's limit is per user, so every call for an account shares it (sync, folders, reading).</summary>
    private readonly Dictionary<int, GmailPacer> _pacers = [];

    private GmailPacer PacerFor(int accountId) => _pacers.TryGetValue(accountId, out var p) ? p : _pacers[accountId] = new GmailPacer();

    private GmailApi ApiFor(MailAccount account) => new((refresh, ct) => AccessTokenAsync(account, refresh, ct), PacerFor(account.Id));

    private async Task<string> AccessTokenAsync(MailAccount account, bool forceRefresh, CancellationToken ct)
    {
        if (!forceRefresh && _access.TryGetValue(account.Id, out var cached) && cached.Expires > DateTime.Now) return cached.Token;
        var app = await GetAppAsync() ?? throw new InvalidOperationException("Set up your Google app first (Mail → Connect Gmail).");
        var tokens = await TokensAsync(account.Id) ?? throw new GoogleSignInExpiredException("This account needs signing in again.");
        try
        {
            var (token, expires) = await GoogleAuth.RefreshAsync(app, tokens, ct);
            _access[account.Id] = (token, expires);
            if (account.NeedsSignIn)
            {
                account.NeedsSignIn = false;
                await SaveAccountAsync(account);
            }
            return token;
        }
        catch (GoogleSignInExpiredException)
        {
            account.NeedsSignIn = true;
            await SaveAccountAsync(account);
            throw;
        }
    }

    private Task SaveAccountAsync(MailAccount a) => _store.RunAsync(db =>
    {
        db.MailAccounts.IgnoreQueryFilters().Where(x => x.Id == a.Id).ExecuteUpdate(s => s
            .SetProperty(x => x.Email, a.Email)
            .SetProperty(x => x.DisplayName, a.DisplayName)
            .SetProperty(x => x.Color, a.Color)
            .SetProperty(x => x.Notify, a.Notify)
            .SetProperty(x => x.HistoryId, a.HistoryId)
            .SetProperty(x => x.LastSyncAt, a.LastSyncAt)
            .SetProperty(x => x.LastError, a.LastError)
            .SetProperty(x => x.NeedsSignIn, a.NeedsSignIn)
            .SetProperty(x => x.LabelsJson, a.LabelsJson)
            .SetProperty(x => x.Signature, a.Signature)
            .SetProperty(x => x.SortOrder, a.SortOrder)
            .SetProperty(x => x.UpdatedAt, DateTime.Now));
    });

    public Task UpdateAccountAsync(MailAccount a) => SaveAccountAsync(a);

    private static readonly string[] Colors = ["sky", "rose", "teal", "amber", "green", "orange", "cyan", "lime", "red", "blue"];

    /// <summary>Connects a Gmail account: the browser opens Google's sign-in; when it comes back, the inbox is fetched.</summary>
    public async Task<MailAccount> AddAccountAsync(CancellationToken ct)
    {
        if (!_web.IsAvailable) throw new InvalidOperationException("Satchel is offline — turn on online features (Settings → Sidebar & online).");
        var app = await GetAppAsync() ?? throw new InvalidOperationException("Set up your Google app first.");
        var (tokens, access, expires) = await GoogleAuth.SignInAsync(app, null, ct);
        var probe = new GmailApi((_, _) => Task.FromResult(access));
        var (email, historyId, _) = await probe.ProfileAsync(ct);
        var (name, signature) = await probe.SendAsAsync(ct);
        var all = await _store.RunAsync(db => db.MailAccounts.IgnoreQueryFilters().ToList());
        var account = all.FirstOrDefault(a => a.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
        if (account == null)
        {
            account = new MailAccount
            {
                Email = email, DisplayName = name, Signature = signature,
                Color = Colors[all.Count % Colors.Length], SortOrder = all.Count == 0 ? 0 : all.Max(a => a.SortOrder) + 1
            };
            await _store.AddAsync(account);
        }
        else
        {
            account.NeedsSignIn = false;
            account.LastError = "";
            if (name.Length > 0) account.DisplayName = name;
            await SaveAccountAsync(account);
        }
        await SaveTokensAsync(account.Id, tokens);
        _access[account.Id] = (access, expires);
        Changed?.Invoke();
        await SyncAsync(account, full: account.HistoryId.Length == 0, notify: false, ct);
        return account;
    }

    /// <summary>Signs an account in again (Google ended the sign-in). The same address has to be chosen.</summary>
    public async Task SignInAgainAsync(MailAccount account, CancellationToken ct)
    {
        var app = await GetAppAsync() ?? throw new InvalidOperationException("Set up your Google app first.");
        var (tokens, access, expires) = await GoogleAuth.SignInAsync(app, account.Email, ct);
        var probe = new GmailApi((_, _) => Task.FromResult(access));
        var (email, _, _) = await probe.ProfileAsync(ct);
        if (!email.Equals(account.Email, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"That was {email} — pick {account.Email} on Google's page (or add {email} as another account).");
        await SaveTokensAsync(account.Id, tokens);
        _access[account.Id] = (access, expires);
        account.NeedsSignIn = false;
        account.LastError = "";
        await SaveAccountAsync(account);
        await SyncAsync(account, full: false, notify: false, ct);
    }

    /// <summary>Removes an account from Satchel: its copy of the mail goes, and its access at Google is ended.</summary>
    public async Task RemoveAccountAsync(MailAccount account)
    {
        if (await TokensAsync(account.Id) is { } tokens && _web.IsAvailable) await GoogleAuth.RevokeAsync(tokens);
        await _store.SetSecureAsync(TokenKey(account.Id), null);
        _access.Remove(account.Id);
        await _store.RunAsync(db => db.MailAccounts.IgnoreQueryFilters().Where(a => a.Id == account.Id).ExecuteDelete());
        Changed?.Invoke();
        await PublishUnreadAsync();
    }

    // ===== syncing =====

    private bool _started;

    /// <summary>Mail is checked when you ask (1.5.0, the default): opening Mail, F5, the refresh button — not in the background.</summary>
    public bool OnDemand => _settings.Current.MailCheckMinutes <= 0;

    /// <summary>When every account was last brought up to date (this session).</summary>
    public DateTime? LastSync { get; private set; }

    public void Start()
    {
        Stop();
        _started = true;
        int minutes = _settings.Current.MailCheckMinutes;
        if (minutes > 0)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(Math.Max(1, minutes)) };
            _timer.Tick += async (_, _) => await SyncAllAsync(notify: true);
            _timer.Start();
        }
        // The unread badge from the copy on this PC soon after unlocking; with background checks, a first look at Gmail too
        // (not straight away, so the start stays quick).
        var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        first.Tick += async (_, _) =>
        {
            first.Stop();
            if (!_started) return;
            await PublishUnreadAsync();
            if (!OnDemand) await SyncAllAsync(notify: true);
        };
        first.Start();
    }

    public void Stop()
    {
        _started = false;
        _timer?.Stop();
        _timer = null;
        _access.Clear();
    }

    public bool IsSyncing { get; private set; }

    public async Task SyncAllAsync(bool notify)
    {
        if (!_web.IsAvailable || PrivacyState.IsTabHidden("Mail")) return;
        List<MailAccount> accounts;
        try { accounts = await AccountsAsync(); }
        catch { return; } // locked meanwhile
        foreach (var a in accounts.Where(a => !a.NeedsSignIn)) await SyncAsync(a, full: false, notify, CancellationToken.None);
        LastSync = DateTime.Now;
    }

    /// <summary>
    /// Brings an account's copy up to date: labels and unread counts, then what changed since last time (or the first pages
    /// of Inbox, Sent and Starred the first time, or when Gmail's history doesn't reach back that far).
    /// </summary>
    public async Task SyncAsync(MailAccount account, bool full, bool notify, CancellationToken ct)
    {
        if (!_web.IsAvailable) return;
        LastSync = DateTime.Now;
        await _syncGate.WaitAsync(ct);
        IsSyncing = true;
        account.IsSyncing = true;
        try
        {
            var api = ApiFor(account);
            var labels = await api.LabelsAsync(ct);
            foreach (var l in labels.Where(l => l.Id == "INBOX" || l.Type == "user").Take(60))
            {
                try { (l.Unread, l.Total) = await api.LabelCountsAsync(l.Id, ct); }
                catch (GmailException) { }
            }
            account.LabelsJson = JsonSerializer.Serialize(labels);
            account.UnreadCount = labels.FirstOrDefault(l => l.Id == "INBOX")?.Unread ?? 0;

            var newUnread = new List<MailMessage>();
            GmailChanges? changes = null;
            if (!full && account.HistoryId.Length > 0) changes = await api.HistoryAsync(account.HistoryId, ct);
            DateTime since = account.LastSyncAt ?? DateTime.Now.AddDays(-1);
            if (changes == null)
            {
                var (_, historyId, _) = await api.ProfileAsync(ct);
                var ids = new List<string>();
                foreach (var (label, count) in new[] { ("INBOX", 60), ("SENT", 25), ("STARRED", 25) })
                {
                    var (page, _) = await api.ListAsync(label, null, count, null, ct);
                    ids.AddRange(page.Select(p => p.Id));
                }
                var metas = await api.MetadataManyAsync(ids, ct);
                var stored = await UpsertAsync(account, metas, withBody: false);
                newUnread.AddRange(stored.Where(m => m.IsInInbox && m.IsUnread && m.Date > since));
                account.HistoryId = historyId;
                await PruneAsync(account.Id);
            }
            else
            {
                if (changes.Deleted.Count > 0)
                {
                    var gone = changes.Deleted.ToList();
                    await _store.RunAsync(db => db.MailMessages.IgnoreQueryFilters().Where(m => m.AccountId == account.Id && gone.Contains(m.RemoteId)).ExecuteDelete());
                }
                if (changes.Labels.Count > 0) await ApplyLabelsAsync(account.Id, changes.Labels);
                var added = changes.Added.Except(changes.Deleted).Take(300).ToList();
                if (added.Count > 0)
                {
                    var metas = await api.MetadataManyAsync(added, ct);
                    var stored = await UpsertAsync(account, metas, withBody: false);
                    newUnread.AddRange(stored.Where(m => m.IsInInbox && m.IsUnread));
                }
                account.HistoryId = changes.HistoryId;
            }
            account.LastSyncAt = DateTime.Now;
            account.LastError = "";
            account.NeedsSignIn = false;
            await SaveAccountAsync(account);
            if (notify && newUnread.Count > 0 && account.Notify && _settings.Current.MailNotify) Notify(account, newUnread);
        }
        catch (GoogleSignInExpiredException ex)
        {
            account.NeedsSignIn = true;
            account.LastError = ex.Message;
            await SaveAccountAsync(account);
        }
        catch (Exception ex) when (ex is GmailException or HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException)
        {
            account.LastError = ex is TaskCanceledException ? "Gmail didn't answer in time." : ex.Message;
            try { await SaveAccountAsync(account); } catch { }
        }
        finally
        {
            account.IsSyncing = false;
            IsSyncing = false;
            _syncGate.Release();
        }
        Changed?.Invoke();
        await PublishUnreadAsync();
    }

    private void Notify(MailAccount account, List<MailMessage> fresh)
    {
        if (fresh.Count == 1)
        {
            var m = fresh[0];
            _notifications.Notify(NotificationSort.News, $"{m.FromName}: {m.DisplaySubject}", "New mail · " + account.Email, page: "Mail",
                parameter: new MailTarget(account.Id, m.RemoteId), durationMs: 7000);
        }
        else
            _notifications.Notify(NotificationSort.News, $"{fresh.Count} new messages in {account.Email}", page: "Mail", durationMs: 7000);
    }

    public async Task PublishUnreadAsync()
    {
        try
        {
            var accounts = await AccountsAsync();
            UnreadTotal = accounts.Sum(a => a.Labels().FirstOrDefault(l => l.Id == "INBOX")?.Unread ?? 0);
        }
        catch { UnreadTotal = 0; }
        UnreadChanged?.Invoke(UnreadTotal);
    }

    /// <summary>Saves Gmail's messages into the copy (new ones added, known ones updated; bodies only when they came along).</summary>
    private Task<List<MailMessage>> UpsertAsync(MailAccount account, IReadOnlyCollection<GmailMessage> list, bool withBody) => _store.RunAsync(db =>
    {
        var ids = list.Select(m => m.Id).ToList();
        var existing = db.MailMessages.IgnoreQueryFilters().AsTracking().Where(m => m.AccountId == account.Id && ids.Contains(m.RemoteId)).ToList()
            .ToDictionary(m => m.RemoteId);
        var result = new List<MailMessage>();
        foreach (var g in list)
        {
            if (!existing.TryGetValue(g.Id, out var m))
            {
                m = new MailMessage { AccountId = account.Id, RemoteId = g.Id, IsPrivate = account.IsPrivate };
                db.MailMessages.Add(m);
            }
            Fill(m, g, withBody);
            result.Add(m);
        }
        db.SaveChanges();
        return result;
    });

    private static void Fill(MailMessage m, GmailMessage g, bool withBody)
    {
        m.ThreadId = g.ThreadId;
        m.Labels = MailMessage.JoinLabels(g.LabelIds);
        if (g.Headers.Count > 0)
        {
            m.From = g.Headers.GetValueOrDefault("From") ?? "";
            m.To = g.Headers.GetValueOrDefault("To") ?? "";
            m.Cc = g.Headers.GetValueOrDefault("Cc") ?? "";
            m.Subject = g.Headers.GetValueOrDefault("Subject") ?? "";
            m.HeadersJson = JsonSerializer.Serialize(new MailHeaders
            {
                MessageId = g.Headers.GetValueOrDefault("Message-ID") ?? g.Headers.GetValueOrDefault("Message-Id") ?? "",
                References = g.Headers.GetValueOrDefault("References") ?? "",
                ReplyTo = g.Headers.GetValueOrDefault("Reply-To") ?? "",
            });
        }
        if (g.Snippet.Length > 0) m.Snippet = g.Snippet;
        if (g.Date != default) m.Date = g.Date;
        m.Size = g.SizeEstimate;
        if (withBody)
        {
            m.BodyHtml = g.Html;
            m.BodyText = g.Text;
            m.AttachmentsJson = g.Attachments.Count == 0 ? "" : JsonSerializer.Serialize(g.Attachments);
            m.HasBody = true;
            m.HasAttachments = g.Attachments.Any(a => !a.IsInline);
        }
        else if (!m.HasBody) m.HasAttachments = g.LooksLikeAttachments;
        m.UpdatedAt = DateTime.Now;
    }

    private Task ApplyLabelsAsync(int accountId, Dictionary<string, List<string>> labels) => _store.RunAsync(db =>
    {
        var ids = labels.Keys.ToList();
        foreach (var m in db.MailMessages.IgnoreQueryFilters().AsTracking().Where(m => m.AccountId == accountId && ids.Contains(m.RemoteId)).ToList())
            m.Labels = MailMessage.JoinLabels(labels[m.RemoteId]);
        db.SaveChanges();
    });

    /// <summary>Keeps the newest few thousand messages per account (starred ones always stay).</summary>
    private Task PruneAsync(int accountId) => _store.RunAsync(db =>
    {
        var count = db.MailMessages.IgnoreQueryFilters().Count(m => m.AccountId == accountId);
        if (count <= KeepPerAccount) return;
        var cutoff = db.MailMessages.IgnoreQueryFilters().Where(m => m.AccountId == accountId).OrderByDescending(m => m.Date).Skip(KeepPerAccount).Select(m => m.Date).FirstOrDefault();
        db.MailMessages.IgnoreQueryFilters().Where(m => m.AccountId == accountId && m.Date <= cutoff && !m.Labels.Contains(",STARRED,")).ExecuteDelete();
    });

    // ===== reading =====

    /// <summary>The copy on this PC for a mailbox (an account or all of them, a label or all mail), newest first.</summary>
    public Task<List<MailMessage>> CachedAsync(int? accountId, string? labelId, int max = 400) => _store.RunAsync(db =>
    {
        IQueryable<MailMessage> q = db.MailMessages;
        if (accountId is int id) q = q.Where(m => m.AccountId == id);
        if (!string.IsNullOrEmpty(labelId)) { var token = "," + labelId + ","; q = q.Where(m => m.Labels.Contains(token)); }
        else q = q.Where(m => !m.Labels.Contains(",TRASH,") && !m.Labels.Contains(",SPAM,"));
        // Bodies stay in the database for lists (they can be large): the reader loads them.
        var list = q.OrderByDescending(m => m.Date).Take(max).Select(m => new MailMessage
        {
            Id = m.Id, AccountId = m.AccountId, RemoteId = m.RemoteId, ThreadId = m.ThreadId, Labels = m.Labels, From = m.From, To = m.To, Cc = m.Cc,
            Subject = m.Subject, Snippet = m.Snippet, Date = m.Date, HasAttachments = m.HasAttachments, HasBody = m.HasBody, Size = m.Size, IsPrivate = m.IsPrivate,
            HeadersJson = m.HeadersJson
        }).ToList();
        // A conversation counts all its messages (your sent replies too), like Gmail.
        var threads = list.Select(m => m.ThreadId).Where(t => t.Length > 0).Distinct().ToList();
        var counts = db.MailMessages.Where(m => threads.Contains(m.ThreadId) && !m.Labels.Contains(",TRASH,"))
            .GroupBy(m => new { m.AccountId, m.ThreadId }).Select(g => new { g.Key.AccountId, g.Key.ThreadId, Count = g.Count() }).ToList()
            .ToDictionary(x => (x.AccountId, x.ThreadId), x => x.Count);
        foreach (var m in list) m.ThreadCount = counts.GetValueOrDefault((m.AccountId, m.ThreadId), 1);
        return list;
    });

    /// <summary>A mailbox fetched from Gmail (one page), saved into the copy. Returns the page and the next page's token.</summary>
    public async Task<(List<MailMessage> Messages, string? Next)> FetchFolderAsync(MailAccount account, string? labelId, string? query, string? pageToken, int count = 50)
    {
        var api = ApiFor(account);
        var (ids, next) = await api.ListAsync(labelId, query, count, pageToken);
        var metas = await api.MetadataManyAsync(ids.Select(i => i.Id));
        var stored = await UpsertAsync(account, metas, withBody: false);
        // Gmail's order (newest first).
        var order = ids.Select((x, i) => (x.Id, i)).ToDictionary(x => x.Id, x => x.i);
        return (stored.OrderBy(m => order.GetValueOrDefault(m.RemoteId, int.MaxValue)).ToList(), next);
    }

    /// <summary>
    /// A whole conversation for the reader, bodies included: from the copy when it's all there (offline too), else from
    /// Gmail (and saved). Unread messages in it are marked read.
    /// </summary>
    public async Task<List<MailMessage>> OpenThreadAsync(MailAccount account, string threadId)
    {
        var cached = await _store.RunAsync(db => db.MailMessages.Where(m => m.AccountId == account.Id && m.ThreadId == threadId).OrderBy(m => m.Date).ToList());
        bool complete = cached.Count > 0 && cached.All(m => m.HasBody);
        if (!complete && _web.IsAvailable)
        {
            try
            {
                var full = await ApiFor(account).ThreadAsync(threadId);
                await UpsertAsync(account, full, withBody: true);
                cached = await _store.RunAsync(db => db.MailMessages.Where(m => m.AccountId == account.Id && m.ThreadId == threadId).OrderBy(m => m.Date).ToList());
            }
            catch (Exception ex) when (ex is GmailException or HttpRequestException or TaskCanceledException or GoogleSignInExpiredException)
            {
                if (cached.Count == 0) throw;
            }
        }
        var unread = cached.Where(m => m.IsUnread).ToList();
        if (unread.Count > 0 && _web.IsAvailable) _ = ModifyAsync(account, unread, [], ["UNREAD"]);
        return cached;
    }

    public async Task<byte[]> AttachmentAsync(MailAccount account, MailMessage message, MailAttachment attachment)
    {
        if (attachment.Id.StartsWith("inline:", StringComparison.Ordinal)) return GoogleAuth.FromBase64Url(attachment.Id[7..]);
        if (!_web.IsAvailable) throw new InvalidOperationException("Attachments are fetched from Gmail when you open them — you're offline.");
        return await ApiFor(account).AttachmentAsync(message.RemoteId, attachment.Id);
    }

    // ===== changing =====

    /// <summary>Adds / removes labels (read, starred, archived…) at Gmail and in the copy.</summary>
    public async Task ModifyAsync(MailAccount account, IReadOnlyCollection<MailMessage> messages, string[] add, string[] remove)
    {
        if (messages.Count == 0) return;
        await ApiFor(account).ModifyAsync(messages.Select(m => m.RemoteId).ToList(), add, remove);
        foreach (var m in messages)
        {
            foreach (var a in add) m.SetLabel(a, true);
            foreach (var r in remove) m.SetLabel(r, false);
        }
        var map = messages.ToDictionary(m => m.RemoteId, m => m.LabelList().ToList());
        await ApplyLabelsAsync(account.Id, map);
        if (add.Contains("UNREAD") || remove.Contains("UNREAD") || add.Contains("INBOX") || remove.Contains("INBOX")) _ = RefreshUnreadAsync(account);
        Changed?.Invoke();
    }

    public async Task TrashAsync(MailAccount account, IReadOnlyCollection<MailMessage> messages)
    {
        var api = ApiFor(account);
        foreach (var m in messages)
        {
            await api.TrashAsync(m.RemoteId);
            m.SetLabel("TRASH", true);
            m.SetLabel("INBOX", false);
        }
        await ApplyLabelsAsync(account.Id, messages.ToDictionary(m => m.RemoteId, m => m.LabelList().ToList()));
        _ = RefreshUnreadAsync(account);
        Changed?.Invoke();
    }

    public async Task UntrashAsync(MailAccount account, IReadOnlyCollection<MailMessage> messages)
    {
        var api = ApiFor(account);
        foreach (var m in messages)
        {
            await api.UntrashAsync(m.RemoteId);
            m.SetLabel("TRASH", false);
            m.SetLabel("INBOX", true);
        }
        await ApplyLabelsAsync(account.Id, messages.ToDictionary(m => m.RemoteId, m => m.LabelList().ToList()));
        Changed?.Invoke();
    }

    private async Task RefreshUnreadAsync(MailAccount account)
    {
        try
        {
            var (unread, total) = await ApiFor(account).LabelCountsAsync("INBOX");
            var labels = account.Labels();
            if (labels.FirstOrDefault(l => l.Id == "INBOX") is { } inbox) { inbox.Unread = unread; inbox.Total = total; }
            account.LabelsJson = JsonSerializer.Serialize(labels);
            account.UnreadCount = unread;
            await SaveAccountAsync(account);
            await PublishUnreadAsync();
        }
        catch { /* the next sync fixes it */ }
    }

    /// <summary>Sends a message (a reply joins its conversation) and keeps a copy in Sent.</summary>
    public async Task SendAsync(MailAccount account, MailDraft draft)
    {
        if (!_web.IsAvailable) throw new InvalidOperationException("You're offline — the message wasn't sent.");
        if (string.IsNullOrWhiteSpace(draft.From))
            draft.From = account.DisplayName.Length > 0 ? $"{account.DisplayName} <{account.Email}>" : account.Email;
        var api = ApiFor(account);
        var (id, _) = await api.SendRawAsync(MimeText.Build(draft), draft.ThreadId.Length > 0 ? draft.ThreadId : null);
        try
        {
            var sent = await api.MetadataAsync(id);
            await UpsertAsync(account, [sent], withBody: false);
        }
        catch { /* it went; the copy catches up on the next sync */ }
        Changed?.Invoke();
    }

    /// <summary>Searches Gmail (its own search syntax: from:, has:attachment, before:…) in these accounts; results are kept.</summary>
    public async Task<List<MailMessage>> SearchAsync(IReadOnlyCollection<MailAccount> accounts, string query)
    {
        var all = new List<MailMessage>();
        foreach (var a in accounts.Where(a => !a.NeedsSignIn))
        {
            try
            {
                var (messages, _) = await FetchFolderAsync(a, null, query, null, 50);
                foreach (var m in messages) m.AccountColor = a.Color;
                all.AddRange(messages);
            }
            catch (Exception ex) when (ex is GmailException or HttpRequestException or GoogleSignInExpiredException or TaskCanceledException)
            {
                a.LastError = ex.Message;
            }
        }
        return all.OrderByDescending(m => m.Date).ToList();
    }

    /// <summary>The web address of a conversation in Gmail (opens in the browser, signed in as that account).</summary>
    public static string GmailUrl(MailAccount account, MailMessage m) =>
        $"https://mail.google.com/mail/u/{Uri.EscapeDataString(account.Email)}/#all/{m.ThreadId}";

    public void RequestOpen(MailTarget? target) => OpenRequested?.Invoke(target);
}
