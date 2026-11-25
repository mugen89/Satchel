using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Mail;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>A mailbox in the side panel: all inboxes, or an account's Inbox / Starred / Sent / a label…</summary>
public sealed partial class MailFolderItem(string key, string title, string glyph, MailAccount? account, string? labelId, int indent = 0) : ObservableObject
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
    public MailAccount? Account { get; } = account;
    public string? LabelId { get; } = labelId;
    public int Indent { get; } = indent;
    public bool IsUserLabel => LabelId != null && LabelId.StartsWith("Label_", StringComparison.Ordinal);
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Badge))]
    private int _count;
    public string? Badge => Count > 0 ? (Count > 999 ? "999+" : Count.ToString()) : null;
}

/// <summary>An account in the side panel with its mailboxes.</summary>
public sealed partial class MailAccountView(MailAccount account) : ObservableObject
{
    public MailAccount Account { get; } = account;
    public ObservableCollection<MailFolderItem> Folders { get; } = [];
    public ObservableCollection<MailFolderItem> Labels { get; } = [];
    [ObservableProperty] private bool _isExpanded = true;
    [ObservableProperty] private bool _showLabels;
    public bool HasLabels => Labels.Count > 0;
}

/// <summary>An attachment of the open conversation, with the message it came with.</summary>
public sealed record MailAttachmentRow(MailMessage Message, MailAttachment Attachment)
{
    public string Name => Attachment.Name;
    public string SizeText => Attachment.SizeText;
    public string Glyph => FileKinds.Glyph(FileKinds.Detect(Attachment.Name, default));
}

/// <summary>
/// Mail: Gmail accounts side by side (or one inbox for all of them), conversations, replies, attachments into the File vault
/// and mail into tasks or notes. Works from the copy on this PC first, so it opens instantly and reads offline.
/// </summary>
public sealed partial class MailViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly MailService _mail;
    private readonly FileVault _vault;
    private List<MailAccount> _accounts = [];
    private List<MailMessage> _rows = [];
    private int _loadVersion;
    private bool _loaded;

    public MailViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, MailService mail, FileVault vault)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _mail = mail;
        _vault = vault;
        AllInboxes = new MailFolderItem("all", "All inboxes", Glyphs.Mail, null, "INBOX");
        _mail.Changed += OnMailChanged;
    }

    public override string Title => "Mail";

    public MailFolderItem AllInboxes { get; }
    public ObservableCollection<MailAccountView> Accounts { get; } = [];
    public ObservableCollection<MailMessage> Messages { get; } = [];
    public ObservableCollection<MailMessage> Thread { get; } = [];
    public ObservableCollection<MailAttachmentRow> Attachments { get; } = [];

    [ObservableProperty] private MailFolderItem? _selectedFolder;
    [ObservableProperty] private MailMessage? _selected;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _isSearchResults;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isThreadLoading;
    [ObservableProperty] private bool _hasApp;
    [ObservableProperty] private string? _nextPage;
    [ObservableProperty] private string _threadError = "";
    [ObservableProperty] private bool _showPictures;
    [ObservableProperty] private bool _hasBlockedPictures;
    [ObservableProperty] private MailComposeViewModel? _compose;

    public bool HasAccounts => Accounts.Count > 0;
    public bool IsSetUp => HasApp && HasAccounts;
    /// <summary>"Connect Gmail" — only once the first read has shown it isn't set up (1.5.9: it flashed while Mail opened).</summary>
    public bool ShowSetUp => _loaded && !IsSetUp;
    /// <summary>The accounts and the mailbox are being read for the first time.</summary>
    public bool IsOpening => !_loaded;
    public bool NeedsApp => !HasApp;
    public bool NeedsAccount => HasApp && !HasAccounts;
    public bool HasSelection => Selected != null;
    public bool IsComposing => Compose != null;

    /// <summary>A mail being written isn't saved anywhere yet: F5 leaves the page (and it) alone.</summary>
    public override bool KeepOnRefresh => Compose != null;
    public bool IsReading => Selected != null && Compose == null;
    public bool IsEmpty => Messages.Count == 0 && !IsBusy;
    public bool HasMore => NextPage != null && !IsSearchResults;
    public bool HasAttachments => Attachments.Count > 0;
    public bool IsOnline => _mail.IsOnline;
    public bool IsUnifiedFolder => SelectedFolder?.Account == null;
    public string FolderTitle => IsSearchResults ? $"Search: {Search}" : SelectedFolder == null ? "Mail"
        : SelectedFolder.Account == null ? SelectedFolder.Title : $"{SelectedFolder.Title} · {SelectedFolder.Account.Email}";
    public string ThreadSubject => Thread.LastOrDefault()?.DisplaySubject ?? Selected?.DisplaySubject ?? "";
    public bool IsSelectedStarred => Thread.Any(m => m.IsStarred);
    public bool IsSelectedUnread => Thread.Any(m => m.IsUnread);
    public bool IsSelectedTrash => Selected?.IsTrash == true;
    public string StatusText
    {
        get
        {
            if (!_mail.IsOnline) return "Offline — showing the copy on this PC";
            if (_accounts.FirstOrDefault(a => a.NeedsSignIn) is { } expired) return $"{expired.Email} needs signing in again";
            if (_accounts.FirstOrDefault(a => a.LastError.Length > 0) is { } failed) return failed.LastError;
            var last = _accounts.Where(a => a.LastSyncAt != null).Select(a => a.LastSyncAt!.Value).DefaultIfEmpty().Max();
            return last == default ? "" : "Checked " + Format.Relative(last);
        }
    }

    /// <summary>The reader should show this page (HTML, its pictures, and whether outside pictures stay blocked).</summary>
    public event Action<string, Dictionary<string, (byte[] Data, string Mime)>, bool>? RenderRequested;
    public event Action? ReaderCleared;
    public event Action? SearchFocusRequestedMail;

    partial void OnSelectedFolderChanged(MailFolderItem? oldValue, MailFolderItem? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue != null)
        {
            newValue.IsSelected = true;
            _settings.Current.MailFolder = newValue.Account == null ? "all" : $"{newValue.Account.Id}:{newValue.LabelId}";
        }
        OnPropertyChanged(nameof(FolderTitle));
        OnPropertyChanged(nameof(IsUnifiedFolder));
    }

    partial void OnSelectedChanged(MailMessage? oldValue, MailMessage? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue != null) newValue.IsSelected = true;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(IsReading));
        if (newValue != null) _ = LoadThreadAsync(newValue);
    }

    partial void OnComposeChanged(MailComposeViewModel? value)
    {
        OnPropertyChanged(nameof(IsComposing));
        OnPropertyChanged(nameof(IsReading));
    }

    partial void OnNextPageChanged(string? value) => OnPropertyChanged(nameof(HasMore));

    partial void OnSearchChanged(string value)
    {
        // Typing filters what's already here; Enter searches Gmail.
        if (value.Trim().Length == 0 && IsSearchResults) { IsSearchResults = false; _ = LoadFolderAsync(); return; }
        ApplyLocalFilter();
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded) await LoadAsync();
        else await RefreshAccountsAsync();
        switch (parameter)
        {
            case MailTarget target: await OpenTargetAsync(target); break;
            case "compose": NewMessage(); break;
            case "setup": await SetUpGoogle(); break;
        }
        // On demand (1.5.0): opening Mail checks Gmail when it's been two minutes (or not yet since Satchel started).
        if (_mail.OnDemand && _mail.IsOnline && !IsBusy && _accounts.Any(a => !a.NeedsSignIn)
            && (_mail.LastSync is not { } last || DateTime.Now - last > TimeSpan.FromMinutes(2)))
            _ = Refresh();
    }

    public override void OnNewShortcut() => NewMessage();
    public override void OnSearchShortcut() => SearchFocusRequestedMail?.Invoke();

    public override bool OnEscape()
    {
        if (Compose != null) { _ = Discard(); return true; }
        if (Selected != null) { CloseReader(); return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        return false;
    }

    private async Task LoadAsync()
    {
        try
        {
            HasApp = await _mail.GetAppAsync() != null;
            await RefreshAccountsAsync();
        }
        finally
        {
            // (even when reading failed: the spinner gives way to the page)
            _loaded = true;
            OnPropertyChanged(nameof(ShowSetUp));
            OnPropertyChanged(nameof(IsOpening));
        }
        // The mailbox open last time.
        var key = _settings.Current.MailFolder;
        MailFolderItem? folder = AllInboxes;
        if (key != "all" && key.Split(':') is [var idText, var label] && int.TryParse(idText, out var id))
            folder = Accounts.FirstOrDefault(a => a.Account.Id == id)?.Folders.Concat(Accounts.First(a => a.Account.Id == id).Labels).FirstOrDefault(f => f.LabelId == label) ?? AllInboxes;
        SelectedFolder = folder;
        await LoadFolderAsync();
    }

    private async Task RefreshAccountsAsync()
    {
        _accounts = await _mail.AccountsAsync();
        var selectedKey = SelectedFolder?.Key;
        var expanded = Accounts.ToDictionary(a => a.Account.Id, a => (a.IsExpanded, a.ShowLabels));
        Accounts.Clear();
        foreach (var a in _accounts)
        {
            var view = new MailAccountView(a);
            if (expanded.TryGetValue(a.Id, out var state)) { view.IsExpanded = state.IsExpanded; view.ShowLabels = state.ShowLabels; }
            var labels = a.Labels();
            int Unread(string id) => labels.FirstOrDefault(l => l.Id == id)?.Unread ?? 0;
            a.UnreadCount = Unread("INBOX");
            view.Folders.Add(new MailFolderItem($"{a.Id}:INBOX", "Inbox", Glyphs.Mail, a, "INBOX") { Count = Unread("INBOX") });
            view.Folders.Add(new MailFolderItem($"{a.Id}:STARRED", "Starred", Glyphs.Star, a, "STARRED"));
            view.Folders.Add(new MailFolderItem($"{a.Id}:SENT", "Sent", Glyphs.Send, a, "SENT"));
            view.Folders.Add(new MailFolderItem($"{a.Id}:all", "All mail", Glyphs.Archive, a, ""));
            view.Folders.Add(new MailFolderItem($"{a.Id}:SPAM", "Spam", Glyphs.Warning, a, "SPAM"));
            view.Folders.Add(new MailFolderItem($"{a.Id}:TRASH", "Trash", Glyphs.Delete, a, "TRASH"));
            foreach (var l in labels.Where(l => l.Type == "user").OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase))
                view.Labels.Add(new MailFolderItem($"{a.Id}:{l.Id}", l.Name, Glyphs.Tag, a, l.Id, l.Name.Count(c => c == '/')) { Count = l.Unread });
            Accounts.Add(view);
        }
        AllInboxes.Count = _accounts.Sum(a => a.UnreadCount);
        // Keep the open mailbox selected (a fresh object after the rebuild).
        if (selectedKey != null && selectedKey != "all")
        {
            var again = Accounts.SelectMany(v => v.Folders.Concat(v.Labels)).FirstOrDefault(f => f.Key == selectedKey);
#pragma warning disable MVVMTK0034 // swap the instance without reloading
            if (again != null) { _selectedFolder = again; again.IsSelected = true; OnPropertyChanged(nameof(SelectedFolder)); }
            else if (SelectedFolder?.Account != null) { _selectedFolder = AllInboxes; AllInboxes.IsSelected = true; OnPropertyChanged(nameof(SelectedFolder)); }
#pragma warning restore MVVMTK0034
        }
        OnPropertyChanged(nameof(HasAccounts));
        OnPropertyChanged(nameof(IsSetUp));
        OnPropertyChanged(nameof(ShowSetUp));
        OnPropertyChanged(nameof(NeedsAccount));
        OnPropertyChanged(nameof(NeedsApp));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(IsOnline));
    }

    private bool _reloadPending;

    private async void OnMailChanged()
    {
        if (!_loaded || _reloadPending) return;
        _reloadPending = true;
        await Task.Delay(250); // several changes in a row: one reload
        _reloadPending = false;
        try
        {
            await RefreshAccountsAsync();
            if (!IsSearchResults) await LoadFolderAsync(fromCacheOnly: true);
        }
        catch (Exception ex) { App.Log("Mail reload", ex); }
    }

    /// <summary>Shows a mailbox: the copy at once, then Gmail's current first page (when online).</summary>
    private async Task LoadFolderAsync(bool fromCacheOnly = false)
    {
        int version = ++_loadVersion;
        var folder = SelectedFolder ?? AllInboxes;
        var label = string.IsNullOrEmpty(folder.LabelId) ? null : folder.LabelId;
        var cached = await _mail.CachedAsync(folder.Account?.Id, label);
        if (version != _loadVersion) return;
        SetRows(cached);
        if (fromCacheOnly || !_mail.IsOnline || folder.Account == null && _accounts.Count == 0) return;
        if (folder.Account is { } account && !account.NeedsSignIn)
        {
            IsBusy = true;
            try
            {
                var (page, next) = await _mail.FetchFolderAsync(account, label, null, null);
                if (version != _loadVersion) return;
                NextPage = next;
                var fresh = await _mail.CachedAsync(account.Id, label);
                if (version == _loadVersion) SetRows(fresh);
            }
            catch (Exception ex) when (ex is GmailException or HttpRequestException or GoogleSignInExpiredException or TaskCanceledException or InvalidOperationException)
            {
                _toasts.Warning(ex.Message);
            }
            finally
            {
                if (version == _loadVersion) IsBusy = false;
            }
        }
        else NextPage = null;
    }

    /// <summary>One row per conversation: its newest message, with how many there are.</summary>
    private void SetRows(List<MailMessage> list)
    {
        var colors = _accounts.ToDictionary(a => a.Id, a => a.Color);
        var rows = list.GroupBy(m => (m.AccountId, m.ThreadId.Length > 0 ? m.ThreadId : m.RemoteId)).Select(g =>
        {
            var newest = g.OrderByDescending(m => m.Date).First();
            newest.ThreadCount = Math.Max(g.Count(), g.Max(m => m.ThreadCount));
            if (g.Any(m => m.IsUnread) && !newest.IsUnread) newest.SetLabel("UNREAD", true);
            if (g.Any(m => m.IsStarred) && !newest.IsStarred) newest.SetLabel("STARRED", true);
            if (g.Any(m => m.HasAttachments)) newest.HasAttachments = true;
            newest.AccountColor = colors.GetValueOrDefault(newest.AccountId, "sky");
            return newest;
        }).OrderByDescending(m => m.Date).ToList();
        _rows = rows;
        ApplyLocalFilter();
        // Keep the open conversation selected.
        if (Selected != null && Messages.FirstOrDefault(m => m.AccountId == Selected.AccountId && m.ThreadId == Selected.ThreadId) is { } same && !ReferenceEquals(same, Selected))
        {
#pragma warning disable MVVMTK0034
            _selected = same;
#pragma warning restore MVVMTK0034
            same.IsSelected = true;
        }
    }

    private void ApplyLocalFilter()
    {
        var q = Search.Trim();
        IEnumerable<MailMessage> items = _rows;
        if (q.Length > 0 && !IsSearchResults)
        {
            var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            items = items.Where(m => words.All(w => m.Subject.Contains(w, StringComparison.CurrentCultureIgnoreCase) || m.From.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                                                    || m.To.Contains(w, StringComparison.CurrentCultureIgnoreCase) || m.Snippet.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
        }
        Messages.Clear();
        foreach (var m in items.Take(500)) Messages.Add(m);
        OnPropertyChanged(nameof(IsEmpty));
    }

    private MailAccount? AccountOf(MailMessage m) => _accounts.FirstOrDefault(a => a.Id == m.AccountId);

    // ----- folders and search -----

    [RelayCommand]
    private async Task SelectFolder(MailFolderItem? folder)
    {
        if (folder == null) return;
        IsSearchResults = false;
#pragma warning disable MVVMTK0034 // clear the box without running a search
        if (Search.Length > 0) { _search = ""; OnPropertyChanged(nameof(Search)); }
#pragma warning restore MVVMTK0034
        CloseReader();
        Compose = null;
        SelectedFolder = folder;
        NextPage = null;
        await LoadFolderAsync();
    }

    [RelayCommand]
    private void ToggleLabels(MailAccountView? view)
    {
        if (view != null) view.ShowLabels = !view.ShowLabels;
    }

    [RelayCommand]
    private async Task LoadMore()
    {
        if (NextPage == null || SelectedFolder?.Account is not { } account) return;
        IsBusy = true;
        try
        {
            var label = string.IsNullOrEmpty(SelectedFolder.LabelId) ? null : SelectedFolder.LabelId;
            var (_, next) = await _mail.FetchFolderAsync(account, label, null, NextPage);
            NextPage = next;
            SetRows(await _mail.CachedAsync(account.Id, label, max: 400 + 50 * 20));
        }
        catch (Exception ex) { _toasts.Warning(ex.Message); }
        finally { IsBusy = false; }
    }

    /// <summary>Enter in the search box: Gmail's own search (from:, has:attachment, before:…) across the accounts.</summary>
    [RelayCommand]
    private async Task SearchGmail()
    {
        var q = Search.Trim();
        if (q.Length == 0) return;
        if (!_mail.IsOnline) { _toasts.Info("Offline: the list is filtered on this PC only"); return; }
        IsBusy = true;
        try
        {
            var accounts = SelectedFolder?.Account is { } one ? [one] : _accounts;
            var results = await _mail.SearchAsync(accounts, q);
            IsSearchResults = true;
            NextPage = null;
            SetRows(results);
            OnPropertyChanged(nameof(FolderTitle));
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void ClearSearch()
    {
        Search = "";
        if (IsSearchResults) { IsSearchResults = false; _ = LoadFolderAsync(); }
        OnPropertyChanged(nameof(FolderTitle));
    }

    [RelayCommand]
    private async Task Refresh()
    {
        if (!_mail.IsOnline) { _toasts.Info("Satchel is offline"); return; }
        IsBusy = true;
        try
        {
            var accounts = SelectedFolder?.Account is { } one ? [one] : _accounts;
            foreach (var a in accounts.Where(a => !a.NeedsSignIn)) await _mail.SyncAsync(a, full: false, notify: false, CancellationToken.None);
            await RefreshAccountsAsync();
            await LoadFolderAsync();
        }
        finally { IsBusy = false; }
    }

    // ----- reading -----

    [RelayCommand]
    private async Task Open(MailMessage? m)
    {
        if (m == null) return;
        Compose = null;
        if (ReferenceEquals(Selected, m)) await LoadThreadAsync(m);
        else Selected = m;
    }

    private async Task OpenTargetAsync(MailTarget target)
    {
        if (target.AccountId == 0) return;
        var inbox = Accounts.FirstOrDefault(a => a.Account.Id == target.AccountId)?.Folders.FirstOrDefault(f => f.LabelId == "INBOX");
        if (inbox != null && !ReferenceEquals(SelectedFolder, inbox)) await SelectFolder(inbox);
        var m = Messages.FirstOrDefault(x => x.AccountId == target.AccountId && x.RemoteId == target.RemoteId)
                ?? (await _mail.CachedAsync(target.AccountId, null)).FirstOrDefault(x => x.RemoteId == target.RemoteId);
        if (m != null) await Open(m);
    }

    private int _threadVersion;

    private async Task LoadThreadAsync(MailMessage m)
    {
        int version = ++_threadVersion;
        ThreadError = "";
        IsThreadLoading = true;
        ShowPictures = _settings.Current.MailLoadImages;
        try
        {
            var account = AccountOf(m) ?? throw new InvalidOperationException("The account of this message is gone.");
            var thread = m.ThreadId.Length > 0 ? await _mail.OpenThreadAsync(account, m.ThreadId) : [m];
            if (version != _threadVersion) return;
            Thread.Clear();
            foreach (var t in thread) Thread.Add(t);
            Attachments.Clear();
            foreach (var t in thread)
                foreach (var a in t.Attachments().Where(a => !a.IsInline)) Attachments.Add(new MailAttachmentRow(t, a));
            OnPropertyChanged(nameof(HasAttachments));
            OnPropertyChanged(nameof(ThreadSubject));
            OnPropertyChanged(nameof(IsSelectedStarred));
            OnPropertyChanged(nameof(IsSelectedUnread));
            OnPropertyChanged(nameof(IsSelectedTrash));
            // Opened = read (the list row too).
            if (m.IsUnread) { m.SetLabel("UNREAD", false); }
            await RenderAsync(account, version);
        }
        catch (Exception ex) when (ex is GmailException or HttpRequestException or GoogleSignInExpiredException or TaskCanceledException or InvalidOperationException)
        {
            if (version == _threadVersion) ThreadError = ex.Message;
        }
        finally
        {
            if (version == _threadVersion) IsThreadLoading = false;
        }
    }

    private async Task RenderAsync(MailAccount account, int version)
    {
        var focus = Thread.FirstOrDefault(t => t.RemoteId == Selected?.RemoteId) ?? Thread.LastOrDefault();
        var html = MimeText.ConversationPage(Thread.ToList(), ThemeState.Instance.IsDark, focus, holdPictures: !ShowPictures);
        HasBlockedPictures = Thread.Any(t => MimeText.HasRemoteContent(t.BodyHtml));
        // Pictures inside the mail ("cid:") are part of it: they're fetched and shown straight away.
        var assets = new Dictionary<string, (byte[] Data, string Mime)>();
        long budget = 15L << 20;
        foreach (var t in Thread)
            foreach (var a in t.Attachments().Where(a => a.IsInline && t.BodyHtml.Contains("cid:" + a.ContentId, StringComparison.OrdinalIgnoreCase)))
            {
                if (a.Size > budget) continue;
                try
                {
                    var bytes = await _mail.AttachmentAsync(account, t, a);
                    budget -= bytes.Length;
                    assets["cid/" + a.ContentId] = (bytes, a.Mime);
                }
                catch { /* offline or gone: the picture stays empty */ }
            }
        if (version != _threadVersion) return;
        RenderRequested?.Invoke(html, assets, !ShowPictures);
    }

    [RelayCommand]
    private async Task ShowPicturesNow()
    {
        ShowPictures = true;
        if (Selected != null && AccountOf(Selected) is { } account) await RenderAsync(account, _threadVersion);
    }

    [RelayCommand]
    private void CloseReader()
    {
        Selected = null;
        Thread.Clear();
        Attachments.Clear();
        OnPropertyChanged(nameof(HasAttachments));
        ReaderCleared?.Invoke();
    }

    /// <summary>The next / previous conversation in the list (J / K, or the arrows).</summary>
    public void Step(int delta)
    {
        if (Messages.Count == 0) return;
        int i = Selected == null ? -1 : Messages.IndexOf(Selected);
        int j = Math.Clamp(i + delta, 0, Messages.Count - 1);
        if (j != i) _ = Open(Messages[j]);
    }

    // ----- acting on the open conversation -----

    private async Task ActAsync(Func<MailAccount, List<MailMessage>, Task> action, string? done, bool closes)
    {
        if (Selected is not { } m || AccountOf(m) is not { } account) return;
        if (!_mail.IsOnline) { _toasts.Warning("You're offline — changes are made at Gmail, so they wait until you're back online"); return; }
        var thread = Thread.Count > 0 ? Thread.ToList() : [m];
        try
        {
            await action(account, thread);
            if (done != null) _toasts.Success(done);
            if (closes)
            {
                int index = Messages.IndexOf(m);
                Messages.Remove(m);
                _rows.Remove(m);
                CloseReader();
                if (Messages.Count > 0 && index >= 0) await Open(Messages[Math.Min(index, Messages.Count - 1)]);
            }
            OnPropertyChanged(nameof(IsSelectedStarred));
            OnPropertyChanged(nameof(IsSelectedUnread));
        }
        catch (Exception ex) when (ex is GmailException or HttpRequestException or GoogleSignInExpiredException or TaskCanceledException or InvalidOperationException)
        {
            _toasts.Warning(ex.Message);
        }
    }

    private bool InFolder(string label) => SelectedFolder?.LabelId == label || (SelectedFolder?.Account == null && label == "INBOX");

    [RelayCommand]
    private Task Archive() => ActAsync((a, t) => _mail.ModifyAsync(a, t, [], ["INBOX"]), "Archived", closes: InFolder("INBOX"));

    [RelayCommand]
    private Task Delete() => ActAsync((a, t) => _mail.TrashAsync(a, t), "Moved to the trash", closes: true);

    [RelayCommand]
    private Task Restore() => ActAsync((a, t) => _mail.UntrashAsync(a, t), "Back in the inbox", closes: InFolder("TRASH"));

    [RelayCommand]
    private Task MarkSpam() => ActAsync((a, t) => _mail.ModifyAsync(a, t, ["SPAM"], ["INBOX"]), "Marked as spam", closes: true);

    [RelayCommand]
    private Task ToggleUnread()
    {
        bool unread = !IsSelectedUnread;
        return ActAsync(async (a, t) =>
        {
            await _mail.ModifyAsync(a, unread ? [t.Last()] : t, unread ? ["UNREAD"] : [], unread ? [] : ["UNREAD"]);
            Selected?.SetLabel("UNREAD", unread);
        }, unread ? "Marked unread" : "Marked read", closes: false);
    }

    [RelayCommand]
    private Task ToggleStar()
    {
        bool star = !IsSelectedStarred;
        return ActAsync(async (a, t) =>
        {
            await _mail.ModifyAsync(a, star ? [t.Last()] : t.Where(x => x.IsStarred).ToList(), star ? ["STARRED"] : [], star ? [] : ["STARRED"]);
            Selected?.SetLabel("STARRED", star);
        }, null, closes: false);
    }

    /// <summary>Star or unstar straight from the list.</summary>
    [RelayCommand]
    private async Task StarRow(MailMessage? m)
    {
        if (m == null || AccountOf(m) is not { } account) return;
        bool star = !m.IsStarred;
        try
        {
            await _mail.ModifyAsync(account, [m], star ? ["STARRED"] : [], star ? [] : ["STARRED"]);
            if (ReferenceEquals(m, Selected)) OnPropertyChanged(nameof(IsSelectedStarred));
        }
        catch (Exception ex) { _toasts.Warning(ex.Message); }
    }

    [RelayCommand]
    private Task MoveToLabel(MailFolderItem? label) =>
        label?.LabelId == null ? Task.CompletedTask : ActAsync((a, t) => _mail.ModifyAsync(a, t, [label.LabelId], InFolder("INBOX") ? ["INBOX"] : []), $"Moved to {label.Title}", closes: InFolder("INBOX"));

    public IEnumerable<MailFolderItem> LabelsOfSelected => Selected is { } m ? Accounts.FirstOrDefault(a => a.Account.Id == m.AccountId)?.Labels ?? [] : [];

    [RelayCommand]
    private void OpenInGmail()
    {
        if (Selected is { } m && AccountOf(m) is { } a) Behaviors.UiCommands.OpenLink(MailService.GmailUrl(a, m));
    }

    /// <summary>A task from the message: its subject, who sent it, the start, and a link back to it.</summary>
    [RelayCommand]
    private async Task ToTask()
    {
        if (Selected is not { } m || AccountOf(m) is not { } a) return;
        var last = Thread.LastOrDefault() ?? m;
        var notes = $"From {last.From}\n{Format.DateAndTime(last.Date)}\n\n{Snip(MimeText.PlainOf(last), 600)}\n\nIn Gmail: {MailService.GmailUrl(a, last)}";
        var task = new TaskItem { Title = last.DisplaySubject, Notes = notes };
        await _store.AddAsync(task);
        _toasts.Show("Task created from the mail", ToastKind.Success, "Open", () => _nav.NavigateTo("Tasks", task.Id), 5000);
    }

    /// <summary>A note with the message's text (the whole conversation, oldest first).</summary>
    [RelayCommand]
    private async Task ToNote()
    {
        if (Selected is not { } m) return;
        var lines = new List<string>();
        foreach (var t in Thread.Count > 0 ? Thread : [m])
        {
            lines.Add($"{t.From} — {Format.DateAndTime(t.Date)}");
            lines.AddRange(MimeText.PlainOf(t).Replace("\r", "").Split('\n'));
            lines.Add("");
        }
        var (content, plain) = RichTextUtil.Append(null, lines);
        var note = new Note { Type = NoteType.Text, Title = m.DisplaySubject, Content = content, PlainText = plain, Tags = "mail" };
        await _store.AddAsync(note);
        _toasts.Show("Saved as a note", ToastKind.Success, "Open", () => _nav.NavigateTo("Notes", note.Id), 5000);
    }

    private static string Snip(string text, int max) => text.Length > max ? text[..max] + "…" : text;

    // ----- attachments -----

    private async Task<byte[]?> FetchAsync(MailAttachmentRow row)
    {
        if (AccountOf(row.Message) is not { } account) return null;
        try { return await _mail.AttachmentAsync(account, row.Message, row.Attachment); }
        catch (Exception ex) { _toasts.Warning("Couldn't get the attachment: " + ex.Message); return null; }
    }

    [RelayCommand]
    private async Task SaveAttachment(MailAttachmentRow? row)
    {
        if (row == null) return;
        var dialog = new SaveFileDialog { FileName = FileVault.SafeFileName(row.Name), Title = "Save the attachment" };
        if (dialog.ShowDialog() != true) return;
        if (await FetchAsync(row) is not { } bytes) return;
        try
        {
            await File.WriteAllBytesAsync(dialog.FileName, bytes);
            _toasts.Success("Saved");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _toasts.Warning("Couldn't save it: " + ex.Message); }
    }

    /// <summary>Into the File vault (encrypted), in a "Mail" folder.</summary>
    [RelayCommand]
    private async Task AttachmentToVault(MailAttachmentRow? row)
    {
        if (row == null) return;
        if (await FetchAsync(row) is not { } bytes) return;
        if (bytes.LongLength > FileVault.MaxFileSize) { _toasts.Warning("That file is bigger than the vault takes (50 MB)"); return; }
        var (file, isNew) = await _vault.AddBytesAsync(bytes, row.Name, "Mail");
        _toasts.Show(isNew ? "In the File vault (folder “Mail”)" : "The vault already has this file", ToastKind.Success, "Open", () => _nav.NavigateTo("Files", file.Id), 5000);
    }

    /// <summary>Opens it in its app (a temporary copy, removed when Satchel locks or closes).</summary>
    [RelayCommand]
    private async Task OpenAttachment(MailAttachmentRow? row)
    {
        if (row == null) return;
        if (await FetchAsync(row) is not { } bytes) return;
        try
        {
            var dir = Path.Combine(FileVault.TempRoot, Guid.NewGuid().ToString("N")[..10]);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, FileVault.SafeFileName(row.Name));
            await File.WriteAllBytesAsync(path, bytes);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { _toasts.Warning("Couldn't open it: " + ex.Message); }
    }

    // ----- writing -----

    private MailComposeViewModel NewCompose() => new(_accounts, _store, _mail, _toasts, OnComposeFinished);

    [RelayCommand]
    private void NewMessage()
    {
        if (_accounts.Count == 0) { _toasts.Info("Connect a Gmail account first"); return; }
        var c = NewCompose();
        c.FromAccount = SelectedFolder?.Account ?? _accounts.FirstOrDefault(a => !a.NeedsSignIn) ?? _accounts[0];
        c.ApplySignature();
        Compose = c;
    }

    /// <summary>A "mailto:" link in a message opens here, in the composer.</summary>
    public bool HandleLink(string uri)
    {
        if (!uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) return false;
        NewMessage();
        if (Compose is { } c)
        {
            var rest = uri[7..];
            var q = rest.IndexOf('?');
            c.To = Uri.UnescapeDataString(q >= 0 ? rest[..q] : rest);
            if (q >= 0)
                foreach (var part in rest[(q + 1)..].Split('&'))
                {
                    var kv = part.Split('=', 2);
                    if (kv.Length != 2) continue;
                    var v = Uri.UnescapeDataString(kv[1].Replace('+', ' '));
                    if (kv[0].Equals("subject", StringComparison.OrdinalIgnoreCase)) c.Subject = v;
                    else if (kv[0].Equals("body", StringComparison.OrdinalIgnoreCase)) c.Body = v + c.Body;
                    else if (kv[0].Equals("cc", StringComparison.OrdinalIgnoreCase)) { c.Cc = v; c.ShowCc = true; }
                }
        }
        return true;
    }

    [RelayCommand] private void Reply() => StartReply(all: false);
    [RelayCommand] private void ReplyAll() => StartReply(all: true);

    private void StartReply(bool all)
    {
        if (Selected is not { } sel || AccountOf(sel) is not { } account) return;
        var m = Thread.LastOrDefault(t => !t.IsSent) ?? Thread.LastOrDefault() ?? sel;
        var headers = m.Headers();
        var c = NewCompose();
        c.FromAccount = account;
        var replyTo = headers.ReplyTo.Length > 0 ? headers.ReplyTo : m.From;
        // A reply to your own sent message goes to the same people again.
        bool mine = MailAddress.Address(m.From).Equals(account.Email, StringComparison.OrdinalIgnoreCase);
        c.To = mine ? m.To : replyTo;
        if (all)
        {
            var others = MailAddress.Split(m.To).Concat(MailAddress.Split(m.Cc))
                .Where(r => !MailAddress.Address(r).Equals(account.Email, StringComparison.OrdinalIgnoreCase)
                            && !MailAddress.Address(r).Equals(MailAddress.Address(c.To), StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
            if (others.Count > 0) { c.Cc = string.Join(", ", others); c.ShowCc = true; }
        }
        c.Subject = MimeText.ReplySubject(m.Subject);
        c.InReplyTo = headers.MessageId;
        c.References = (headers.References + " " + headers.MessageId).Trim();
        c.ThreadId = m.ThreadId;
        c.Body = MimeText.Quote(m);
        c.ApplySignature();
        c.CaretAtStart = true;
        Compose = c;
    }

    [RelayCommand]
    private async Task Forward()
    {
        if (Selected is not { } sel || AccountOf(sel) is not { } account) return;
        var m = Thread.LastOrDefault() ?? sel;
        var c = NewCompose();
        c.FromAccount = account;
        c.Subject = MimeText.ForwardSubject(m.Subject);
        c.Body = MimeText.ForwardBlock(m);
        c.ApplySignature();
        c.CaretAtStart = true;
        Compose = c;
        // The attachments travel with a forward.
        foreach (var row in Attachments.Where(r => ReferenceEquals(r.Message, m)).ToList())
            if (await FetchAsync(row) is { } bytes) c.Attachments.Add(new ComposeAttachment(row.Name, row.Attachment.Mime, bytes));
    }

    private void OnComposeFinished(bool sent)
    {
        Compose = null;
        if (sent) _ = RefreshAccountsAsync();
    }

    [RelayCommand]
    private async Task Discard()
    {
        if (Compose is { } c && c.HasContent && !await _dialogs.ConfirmAsync("Discard this message?", "What you wrote isn't saved anywhere.", "Discard", danger: true)) return;
        Compose = null;
    }

    // ----- accounts and setup -----

    [RelayCommand]
    private async Task SetUpGoogle()
    {
        if (await _dialogs.ShowAsync(new GoogleSetupDialogViewModel(_mail)) is true)
        {
            HasApp = await _mail.GetAppAsync() != null;
            OnPropertyChanged(nameof(NeedsApp));
            OnPropertyChanged(nameof(NeedsAccount));
            OnPropertyChanged(nameof(IsSetUp));
            OnPropertyChanged(nameof(ShowSetUp));
            if (HasApp && _accounts.Count == 0) await AddAccount();
        }
    }

    [RelayCommand]
    private async Task AddAccount()
    {
        if (await _mail.GetAppAsync() == null) { await SetUpGoogle(); return; }
        var dialog = new MailSignInDialogViewModel(ct => _mail.AddAccountAsync(ct), "Connecting Gmail");
        if (await _dialogs.ShowAsync(dialog) is MailAccount account)
        {
            await RefreshAccountsAsync();
            _toasts.Success($"{account.Email} is connected");
            var inbox = Accounts.FirstOrDefault(a => a.Account.Id == account.Id)?.Folders.FirstOrDefault();
            if (_accounts.Count == 1 && inbox != null) await SelectFolder(inbox);
            else await LoadFolderAsync();
        }
    }

    [RelayCommand]
    private async Task SignInAgain(MailAccount? account)
    {
        if (account == null) return;
        var dialog = new MailSignInDialogViewModel(async ct => { await _mail.SignInAgainAsync(account, ct); return account; }, "Signing in again");
        if (await _dialogs.ShowAsync(dialog) is MailAccount)
        {
            _toasts.Success("Signed in again");
            await RefreshAccountsAsync();
            await LoadFolderAsync();
        }
    }

    [RelayCommand]
    private async Task SyncAccount(MailAccount? account)
    {
        if (account == null) return;
        await _mail.SyncAsync(account, full: true, notify: false, CancellationToken.None);
        await RefreshAccountsAsync();
        await LoadFolderAsync();
    }

    [RelayCommand]
    private async Task ToggleNotify(MailAccount? account)
    {
        if (account == null) return;
        account.Notify = !account.Notify;
        await _mail.UpdateAccountAsync(account);
        _toasts.Info(account.Notify ? $"New-mail notices on for {account.Email}" : $"No new-mail notices for {account.Email}");
    }

    [RelayCommand]
    private async Task SetAccountColor(object? args)
    {
        if (args is not object[] { Length: 2 } a || a[0] is not MailAccount account || a[1] is not string color) return;
        account.Color = color;
        await _mail.UpdateAccountAsync(account);
        await RefreshAccountsAsync();
        SetRows(_rows);
    }

    [RelayCommand]
    private async Task RemoveAccount(MailAccount? account)
    {
        if (account == null) return;
        if (!await _dialogs.ConfirmAsync($"Remove {account.Email}?", "Satchel forgets the account and its copy of the mail on this PC, and ends its access at Google. Your mail stays in Gmail.", "Remove", danger: true))
            return;
        await _mail.RemoveAccountAsync(account);
        CloseReader();
        await RefreshAccountsAsync();
        await SelectFolder(AllInboxes);
    }

    [RelayCommand]
    private void OpenMailSettings() => _nav.NavigateTo("Settings", "Online");

    public void Dispose() => _mail.Changed -= OnMailChanged;
}

/// <summary>A file attached to a message being written.</summary>
public sealed record ComposeAttachment(string Name, string Mime, byte[] Data)
{
    public string SizeText => Format.Bytes(Data.LongLength);
}

/// <summary>Writing a message: from which account, to whom, the text, files; sends through Gmail.</summary>
public sealed partial class MailComposeViewModel : ObservableObject
{
    private readonly DataStore _store;
    private readonly MailService _mail;
    private readonly ToastService _toasts;
    private readonly Action<bool> _finished;
    private List<string>? _addressBook;

    public MailComposeViewModel(List<MailAccount> accounts, DataStore store, MailService mail, ToastService toasts, Action<bool> finished)
    {
        Accounts = accounts;
        _store = store;
        _mail = mail;
        _toasts = toasts;
        _finished = finished;
    }

    public List<MailAccount> Accounts { get; }
    public bool HasSeveralAccounts => Accounts.Count > 1;
    public ObservableCollection<ComposeAttachment> Attachments { get; } = [];
    public ObservableCollection<string> Suggestions { get; } = [];

    [ObservableProperty] private MailAccount? _fromAccount;
    [ObservableProperty] private string _to = "";
    [ObservableProperty] private string _cc = "";
    [ObservableProperty] private string _bcc = "";
    [ObservableProperty] private bool _showCc;
    [ObservableProperty] private string _subject = "";
    [ObservableProperty] private string _body = "";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _isSending;
    [ObservableProperty] private string _error = "";
    /// <summary>The field the suggestions are for ("To", "Cc", "Bcc").</summary>
    [ObservableProperty] private string _activeField = "To";

    public string InReplyTo { get; set; } = "";
    public string References { get; set; } = "";
    public string ThreadId { get; set; } = "";
    public bool CaretAtStart { get; set; }
    public bool IsReply => ThreadId.Length > 0;
    public string Heading => IsReply ? "Reply" : Subject.StartsWith("Fwd:", StringComparison.OrdinalIgnoreCase) ? "Forward" : "New message";
    public bool HasContent => To.Trim().Length > 0 || Subject.Trim().Length > 0 && !IsReply || Attachments.Count > 0 || Body.Trim().Length > 0 && !Body.TrimStart().StartsWith("On ", StringComparison.Ordinal) && !Body.TrimStart().StartsWith("--", StringComparison.Ordinal);
    public bool HasSuggestions => Suggestions.Count > 0;
    public bool HasAttachments => Attachments.Count > 0;
    public string AttachmentsText => Attachments.Count == 0 ? "" : $"{Attachments.Count} file{(Attachments.Count == 1 ? "" : "s")} · {Format.Bytes(Attachments.Sum(a => a.Data.LongLength))}";

    partial void OnFromAccountChanged(MailAccount? oldValue, MailAccount? newValue)
    {
        // Swap the signature when the account changes.
        if (oldValue != null && oldValue.Signature.Length > 0)
        {
            var old = "\n\n--\n" + MimeText.HtmlToText(oldValue.Signature);
            if (Body.Contains(old)) Body = Body.Replace(old, "");
        }
        if (oldValue != null) ApplySignature();
    }

    /// <summary>The account's Gmail signature (as text) under the message.</summary>
    public void ApplySignature()
    {
        if (FromAccount is not { Signature.Length: > 0 } a) return;
        var sig = "\n\n--\n" + MimeText.HtmlToText(a.Signature);
        if (Body.Contains(sig)) return;
        // Above the quoted text of a reply.
        int quote = Body.IndexOf("\n\nOn ", StringComparison.Ordinal);
        int fwd = Body.IndexOf("\n\n---------- Forwarded", StringComparison.Ordinal);
        int at = quote >= 0 ? quote : fwd;
        Body = at >= 0 ? Body.Insert(at, sig) : Body + sig;
    }

    /// <summary>Addresses you've written to or heard from, and your contacts' — for the suggestions.</summary>
    private async Task<List<string>> AddressBookAsync()
    {
        if (_addressBook != null) return _addressBook;
        var (contacts, recent) = await _store.RunAsync(db => (
            db.Contacts.Select(c => new { c.FirstName, c.LastName, c.Emails }).ToList(),
            db.MailMessages.OrderByDescending(m => m.Date).Take(1500).Select(m => new { m.From, m.To, m.Cc }).ToList()));
        var book = new List<string>();
        foreach (var c in contacts)
            foreach (var e in (c.Emails ?? "").Split(['\n', ',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(e => e.Contains('@')))
            {
                var name = $"{c.FirstName} {c.LastName}".Trim();
                book.Add(name.Length > 0 ? $"{name} <{e}>" : e);
            }
        foreach (var r in recent)
            foreach (var who in MailAddress.Split(r.From).Concat(MailAddress.Split(r.To)).Concat(MailAddress.Split(r.Cc)))
                if (MailAddress.LooksValid(who)) book.Add(who);
        _addressBook = book.GroupBy(b => MailAddress.Address(b), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.Contains('<')).First()).ToList();
        return _addressBook;
    }

    /// <summary>The view tells what's being typed in an address field: suggestions for the last address.</summary>
    public async Task SuggestAsync(string field, string text)
    {
        ActiveField = field;
        var last = text.Split(',', ';').LastOrDefault()?.Trim() ?? "";
        Suggestions.Clear();
        if (last.Length >= 2)
        {
            var book = await AddressBookAsync();
            foreach (var s in book.Where(b => b.Contains(last, StringComparison.CurrentCultureIgnoreCase)).Take(6)) Suggestions.Add(s);
        }
        OnPropertyChanged(nameof(HasSuggestions));
    }

    [RelayCommand]
    private void PickSuggestion(string? value)
    {
        if (value == null) return;
        string Apply(string current)
        {
            var parts = current.Split(',').Select(p => p.Trim()).ToList();
            if (parts.Count > 0) parts[^1] = value;
            return string.Join(", ", parts.Where(p => p.Length > 0)) + ", ";
        }
        switch (ActiveField)
        {
            case "Cc": Cc = Apply(Cc); break;
            case "Bcc": Bcc = Apply(Bcc); break;
            default: To = Apply(To); break;
        }
        Suggestions.Clear();
        OnPropertyChanged(nameof(HasSuggestions));
    }

    public void ClearSuggestions()
    {
        Suggestions.Clear();
        OnPropertyChanged(nameof(HasSuggestions));
    }

    [RelayCommand] private void ToggleCc() => ShowCc = !ShowCc;

    [RelayCommand]
    private void AddFiles()
    {
        var dialog = new OpenFileDialog { Multiselect = true, Title = "Attach files" };
        if (dialog.ShowDialog() != true) return;
        AddPaths(dialog.FileNames);
    }

    public void AddPaths(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) continue;
                if (info.Length + Attachments.Sum(a => a.Data.LongLength) > 24L << 20) { _toasts.Warning("Gmail takes up to 25 MB of attachments per message"); break; }
                Attachments.Add(new ComposeAttachment(info.Name, MimeText.TypeOf(info.Name), File.ReadAllBytes(path)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _toasts.Warning($"Couldn't read {Path.GetFileName(path)}"); }
        }
        RaiseAttachments();
    }

    [RelayCommand]
    private void RemoveAttachment(ComposeAttachment? a)
    {
        if (a != null) Attachments.Remove(a);
        RaiseAttachments();
    }

    private void RaiseAttachments()
    {
        OnPropertyChanged(nameof(HasAttachments));
        OnPropertyChanged(nameof(AttachmentsText));
    }

    private bool CanSend => !IsSending;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task Send()
    {
        Error = "";
        if (FromAccount == null) { Error = "Pick the account to send from."; return; }
        var recipients = MailAddress.Split(To).Concat(MailAddress.Split(Cc)).Concat(MailAddress.Split(Bcc)).ToList();
        if (recipients.Count == 0) { Error = "Who is it to?"; return; }
        if (recipients.FirstOrDefault(r => !MailAddress.LooksValid(r)) is { } bad) { Error = $"“{bad}” doesn't look like an email address."; return; }
        IsSending = true;
        try
        {
            var draft = new MailDraft
            {
                To = To, Cc = Cc, Bcc = Bcc, Subject = Subject, Body = Body,
                InReplyTo = InReplyTo, References = References, ThreadId = ThreadId
            };
            foreach (var a in Attachments) draft.Attachments.Add((a.Name, a.Mime, a.Data));
            await _mail.SendAsync(FromAccount, draft);
            _toasts.Success("Sent");
            _finished(true);
        }
        catch (Exception ex) when (ex is GmailException or HttpRequestException or GoogleSignInExpiredException or TaskCanceledException or InvalidOperationException)
        {
            Error = "Not sent: " + ex.Message;
        }
        finally
        {
            IsSending = false;
        }
    }
}
