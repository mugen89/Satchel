using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Media;
using System.Text.Json;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Data;
using Satchel.Security;

namespace Satchel.Services;

/// <summary>What a notification is: the bell counts all but your own actions' messages, and quiet hours hold news and reminders.</summary>
public enum NotificationSort
{
    /// <summary>What you just did: Saved, Deleted — Undo… Never counted, never held.</summary>
    You,
    /// <summary>Something new that came by itself: mail, GitHub, feeds, videos, a price alert, an update.</summary>
    News,
    /// <summary>A reminder: events, tasks, bills, medicine… (with the reminder sound and the taskbar flash).</summary>
    Reminder,
    /// <summary>A timer you set: it rings in quiet hours too.</summary>
    Alarm,
}

/// <summary>2.0.0: one line in the bell's history.</summary>
public sealed partial class NotificationEntry : ObservableObject
{
    private readonly NotificationService _owner;

    internal NotificationEntry(NotificationService owner) => _owner = owner;

    public string? Title { get; init; }
    public string Message { get; init; } = "";
    public ToastKind Kind { get; init; }
    public NotificationSort Sort { get; init; }
    /// <summary>The tab it came from or is about: its icon, and a private tab's lines hide with it.</summary>
    public string? Source { get; init; }
    /// <summary>Made while private items were shown: it may name one, so it hides with them.</summary>
    public bool WhilePrivate { get; init; }
    /// <summary>The toast's own button (Undo, Taken, Restart…): it works once, and until Satchel locks.</summary>
    public string? ActionText { get; init; }
    internal Action? Action { get; set; }
    /// <summary>Where Open goes: as often as you like, after a restart too.</summary>
    public string? Page { get; init; }
    public object? Parameter { get; init; }
    public string? OpenText { get; init; }
    internal int DurationMs { get; init; } = 9000;

    [ObservableProperty][NotifyPropertyChangedFor(nameof(TimeText))] private DateTime _at = DateTime.Now;
    [ObservableProperty] private bool _isSeen;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(TimeText))] private bool _isHeld;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(TimesText), nameof(HasTimes))] private int _times = 1;
    /// <summary>Not seen before the bell was opened (it stands out while the bell is open).</summary>
    [ObservableProperty] private bool _isNew;

    public bool HasTitle => !string.IsNullOrEmpty(Title);
    public bool IsYours => Sort == NotificationSort.You;
    public string? ButtonText => Action != null ? ActionText : Page != null ? OpenText ?? "Open" : null;
    public bool HasButton => ButtonText != null;
    public string TimesText => $"×{Times}";
    public bool HasTimes => Times > 1;
    public string Glyph => _owner.GlyphOf(this);
    public string TimeText => IsHeld ? "Waits for quiet hours to end" : When(At);
    internal bool IsHidden => !PrivacyState.ShowPrivate && (WhilePrivate || PrivacyState.IsTabPrivate(Source));
    internal bool Counts => Sort != NotificationSort.You && !IsSeen && !IsHidden;

    /// <summary>"just now", "12 min ago", "14:05", "Yesterday 18:04", "Mon, 3 Dec 09:00".</summary>
    internal static string When(DateTime at)
    {
        var now = DateTime.Now;
        if (at.Date == now.Date)
        {
            var span = now - at;
            if (span.TotalMinutes < 1) return "just now";
            if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} min ago";
            return Format.Time(at);
        }
        return $"{Format.FriendlyDay(at)} {Format.Time(at)}";
    }

    internal void Refresh()
    {
        OnPropertyChanged(nameof(TimeText));
        OnPropertyChanged(nameof(ButtonText));
        OnPropertyChanged(nameof(HasButton));
    }

    /// <summary>The toast's ×: you've seen it.</summary>
    internal void MarkSeen() => _owner.MarkSeen(this);

    /// <summary>The toast's button.</summary>
    internal void RunFromToast() => _owner.Run(this, fromBell: false);

    [RelayCommand]
    private void Run() => _owner.Run(this, fromBell: true);

    [RelayCommand]
    private void Remove() => _owner.Remove(this);
}

/// <summary>
/// 2.0.0: the bell at the top of the window. It keeps the last <see cref="Keep"/> toasts and reminders with their buttons,
/// and counts the news, reminders and timers you may have missed (a toast that went by itself, or one quiet hours held).
/// Quiet hours (Settings → General) hold reminders and news until they end: no pop-up, sound or flash. The history is
/// kept encrypted in the database and read again after unlocking; Open works after a restart, a toast's own button
/// (Undo…) until Satchel locks.
/// </summary>
public sealed partial class NotificationService : ObservableObject
{
    public const int Keep = 100;
    private const string StoreKey = "notifications.history";
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly DataStore _store;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly DispatcherTimer _saveSoon = new() { Interval = TimeSpan.FromSeconds(2) };
    /// <summary>The history from the database is in (until then nothing is written over it).</summary>
    private bool _loaded;

    public NotificationService(ToastService toasts, SettingsService settings, DataStore store, SessionService session, PrivacyService privacy)
    {
        _toasts = toasts;
        _settings = settings;
        _store = store;
        View = new ListCollectionView(Items) { Filter = o => o is NotificationEntry { IsHidden: false } };
        _toasts.Shown += OnToastShown;
        _settings.Changed += name =>
        {
            if (name is nameof(AppSettings.QuietHours) or nameof(AppSettings.QuietFrom) or nameof(AppSettings.QuietTo)) UpdateQuiet();
        };
        privacy.VisibilityChanged += Refilter;
        privacy.TabsChanged += Refilter;
        session.Locking += FlushAsync;
        session.Locked += OnLocked;
        session.Unlocked += () => _ = OnUnlockedAsync();
        _clock.Tick += (_, _) => UpdateQuiet();
        _saveSoon.Tick += async (_, _) => await FlushAsync();
    }

    /// <summary>Newest first.</summary>
    public ObservableCollection<NotificationEntry> Items { get; } = [];
    /// <summary>The bell's list: <see cref="Items"/> without what's private while private items are hidden.</summary>
    public ICollectionView View { get; }

    /// <summary>A notification's Open (the main window's shell goes there).</summary>
    public event Action<string, object?>? OpenRequested;
    /// <summary>"Show" on the toast after quiet hours: the bell opens in the main window.</summary>
    public event Action? BellRequested;

    /// <summary>The tabs' icons, from the shell.</summary>
    internal IReadOnlyDictionary<string, string> TabGlyphs { get; set; } = new Dictionary<string, string>();
    /// <summary>The tab a toast came from: the tab of its window, or the one open in the main window (from the shell).</summary>
    internal Func<object?, string?>? SourceOf { get; set; }

    [ObservableProperty] private bool _isBellOpen;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(BadgeText), nameof(HasUnseen), nameof(BellTooltip))] private int _unseen;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(BellTooltip), nameof(HeldText), nameof(HasHeld))] private int _held;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(BellGlyph), nameof(BellTooltip))] private bool _isQuietNow;
    [ObservableProperty] private bool _isEmpty = true;

    public bool HasUnseen => Unseen > 0;
    public bool HasHeld => Held > 0;
    public string BadgeText => Unseen > 9 ? "9+" : Unseen.ToString(CultureInfo.CurrentCulture);
    public string BellGlyph => IsQuietNow ? Glyphs.Moon : Glyphs.Bell;
    public string HeldText => Held == 1 ? "1 notification waits for quiet hours to end" : $"{Held} notifications wait for quiet hours to end";

    public string BellTooltip
    {
        get
        {
            var tip = Unseen switch { 0 => "Notifications", 1 => "Notifications — 1 you may have missed", _ => $"Notifications — {Unseen} you may have missed" };
            return IsQuietNow ? $"{tip} · quiet hours until {QuietToText}" : tip;
        }
    }

    /// <summary>"22:00–07:00" in the clock format you chose.</summary>
    public string QuietText => $"{QuietFromText}–{QuietToText}";
    private string QuietFromText => Format.Time(DateTime.Today + ParseTime(_settings.Current.QuietFrom, 22));
    private string QuietToText => Format.Time(DateTime.Today + ParseTime(_settings.Current.QuietTo, 7));

    // ----- quiet hours -----

    /// <summary>Within quiet hours (they can go past midnight: 22:00–07:00). The same time twice is no quiet time at all.</summary>
    public static bool IsQuietAt(AppSettings s, DateTime now)
    {
        if (!s.QuietHours) return false;
        var from = ParseTime(s.QuietFrom, 22);
        var to = ParseTime(s.QuietTo, 7);
        var t = now.TimeOfDay;
        if (from == to) return false;
        return from < to ? t >= from && t < to : t >= from || t < to;
    }

    public static TimeSpan ParseTime(string? text, int fallbackHour) =>
        TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var t) && t >= TimeSpan.Zero && t < TimeSpan.FromDays(1)
            ? new TimeSpan(t.Hours, t.Minutes, 0) : TimeSpan.FromHours(fallbackHour);

    public static string TimeText(TimeSpan t) => $"{t.Hours:00}:{t.Minutes:00}";

    /// <summary>Every 30 seconds and when the setting changes: once quiet hours are over, what they held shows.</summary>
    private void UpdateQuiet()
    {
        IsQuietNow = IsQuietAt(_settings.Current, DateTime.Now);
        OnPropertyChanged(nameof(QuietText));
        OnPropertyChanged(nameof(BellTooltip));
        if (!IsQuietNow && Held > 0) Release();
    }

    /// <summary>
    /// Quiet hours are over (or were switched off): what they held shows now — up to three as their own toasts, more as one
    /// that opens the bell. What you've seen in the bell meanwhile doesn't show again.
    /// </summary>
    private void Release()
    {
        var held = Items.Where(e => e.IsHeld).OrderBy(e => e.At).ToList();
        foreach (var e in held) e.IsHeld = false;
        var show = held.Where(e => !e.IsSeen && !e.IsHidden).ToList();
        if (show.Count is > 0 and <= 3)
            foreach (var e in show) _toasts.ShowFor(e, e.Message, e.Kind, e.ButtonText, e.DurationMs, e.Title);
        else if (show.Count > 3)
            _toasts.ShowFor(null, $"{show.Count} notifications came while it was quiet.", ToastKind.Info, "Show", 15000, "Quiet hours are over",
                () => BellRequested?.Invoke());
        if (show.Count > 0) WindowFlash.Flash();
        Changed();
    }

    // ----- recording -----

    /// <summary>
    /// News, a reminder or a timer: kept in the bell, and shown as a toast — or, in quiet hours, held until they end (news
    /// and reminders; a timer rings anyway). <paramref name="page"/> and <paramref name="parameter"/> are where Open goes;
    /// <paramref name="action"/> is a button of its own (it works once, until Satchel locks).
    /// </summary>
    public NotificationEntry Notify(NotificationSort sort, string message, string? title = null, string? source = null, string? page = null,
        object? parameter = null, string? openText = null, string? actionText = null, Action? action = null, int durationMs = 9000,
        ToastKind kind = ToastKind.Info)
    {
        var entry = new NotificationEntry(this)
        {
            Sort = sort, Title = title, Message = message, Kind = kind, Source = source ?? page, Page = page, Parameter = parameter,
            OpenText = openText, ActionText = action != null ? actionText ?? "Open" : null, Action = action, DurationMs = durationMs,
            WhilePrivate = PrivacyState.ShowPrivate, IsSeen = sort == NotificationSort.You,
        };
        bool hold = sort is NotificationSort.News or NotificationSort.Reminder && IsQuietAt(_settings.Current, DateTime.Now);
        entry.IsHeld = hold;
        Add(entry);
        if (hold)
        {
            IsQuietNow = true;
            return entry;
        }
        _toasts.ShowFor(entry, message, kind, entry.ButtonText, durationMs, title);
        if (sort == NotificationSort.Reminder)
        {
            if (_settings.Current.ReminderSound) SystemSounds.Asterisk.Play();
            WindowFlash.Flash();
        }
        return entry;
    }

    /// <summary>Every other toast (what you just did) is kept too; the same one again soon after adds up (×3).</summary>
    private void OnToastShown(ToastViewModel toast)
    {
        if (toast.Entry != null) return;
        var now = DateTime.Now;
        if (toast.Action == null && Items.FirstOrDefault() is { Sort: NotificationSort.You, ActionText: null, Page: null } last
            && last.Message == toast.Message && last.Title == toast.Title && last.Kind == toast.Kind && now - last.At < TimeSpan.FromMinutes(5))
        {
            last.Times++;
            last.At = now;
            toast.Entry = last;
            Changed();
            return;
        }
        string? source = null;
        try { source = SourceOf?.Invoke(toast.Place); } catch { /* the shell is going */ }
        var entry = new NotificationEntry(this)
        {
            Sort = NotificationSort.You, IsSeen = true, Title = toast.Title, Message = toast.Message, Kind = toast.Kind,
            ActionText = toast.Action != null ? toast.ActionText : null, Action = toast.Action, Source = source, WhilePrivate = PrivacyState.ShowPrivate,
        };
        toast.Entry = entry;
        Add(entry);
    }

    private void Add(NotificationEntry entry)
    {
        Items.Insert(0, entry);
        // full: your own actions' messages go first, then the oldest
        while (Items.Count > Keep)
            Items.Remove(Items.LastOrDefault(e => e.Sort == NotificationSort.You && !e.IsHeld) ?? Items.LastOrDefault(e => !e.IsHeld) ?? Items[^1]);
        Changed();
    }

    // ----- the bell -----

    internal string GlyphOf(NotificationEntry e)
    {
        if (e.Source != null && TabGlyphs.TryGetValue(e.Source, out var glyph)) return glyph;
        return e.Sort switch
        {
            NotificationSort.Reminder => Glyphs.Bell,
            NotificationSort.Alarm => Glyphs.Timer,
            _ => e.Kind switch
            {
                ToastKind.Success => Glyphs.Completed,
                ToastKind.Warning => Glyphs.Warning,
                ToastKind.Error => Glyphs.Error,
                _ => Glyphs.Info,
            },
        };
    }

    partial void OnIsBellOpenChanged(bool value)
    {
        if (value)
        {
            foreach (var e in Items)
            {
                e.IsNew = e.Counts;
                e.IsSeen = true;
                e.Refresh();
            }
            Changed();
        }
        else
            foreach (var e in Items) e.IsNew = false;
    }

    /// <summary>Opens the bell (the toast after quiet hours, or a test).</summary>
    public void OpenBell() => BellRequested?.Invoke();

    /// <summary>A line's button, in its toast or in the bell: its own button once (then Open, if it has a place to go), else Open.</summary>
    internal void Run(NotificationEntry e, bool fromBell)
    {
        if (fromBell) IsBellOpen = false;
        e.IsSeen = true;
        if (e.Action is { } action)
        {
            e.Action = null;
            e.Refresh();
            try { action(); }
            catch (Exception ex)
            {
                App.Log("A notification's button", ex);
                _toasts.Warning("That can't be done any more");
            }
        }
        else if (e.Page != null) OpenRequested?.Invoke(e.Page, e.Parameter);
        Changed();
    }

    internal void MarkSeen(NotificationEntry e)
    {
        if (e.IsSeen) return;
        e.IsSeen = true;
        Changed();
    }

    internal void Remove(NotificationEntry e)
    {
        Items.Remove(e);
        Changed();
    }

    [RelayCommand]
    private void ClearAll()
    {
        Items.Clear();
        Changed();
    }

    /// <summary>The bell's "Change": the quiet hours' times in Settings.</summary>
    [RelayCommand]
    private void OpenQuietSettings()
    {
        IsBellOpen = false;
        OpenRequested?.Invoke("Settings", "General");
    }

    private void Refilter()
    {
        View.Refresh();
        Changed(save: false);
    }

    private void Changed(bool save = true)
    {
        Unseen = Items.Count(e => e.Counts);
        Held = Items.Count(e => e.IsHeld && !e.IsHidden);
        IsEmpty = View.IsEmpty;
        if (save && _loaded)
        {
            _saveSoon.Stop();
            _saveSoon.Start();
        }
    }

    // ----- kept encrypted in the database -----

    private sealed class Saved
    {
        public DateTime At { get; set; }
        public string? Title { get; set; }
        public string Message { get; set; } = "";
        public ToastKind Kind { get; set; }
        public NotificationSort Sort { get; set; }
        public string? Source { get; set; }
        public bool WhilePrivate { get; set; }
        public string? Page { get; set; }
        public string? ParameterType { get; set; }
        public string? Parameter { get; set; }
        public string? OpenText { get; set; }
        public bool Seen { get; set; }
        public bool Held { get; set; }
        public int Times { get; set; } = 1;
    }

    /// <summary>Saves now (before locking, closing, and a moment after each change).</summary>
    public async Task FlushAsync()
    {
        _saveSoon.Stop();
        if (!_loaded || !Crypto.IsUnlocked) return;
        try
        {
            var json = JsonSerializer.Serialize(Items.Select(ToSaved).ToList());
            using var quiet = DataChanges.Quiet(); // no tab shows it
            await _store.SetSecureAsync(StoreKey, json);
        }
        catch (Exception ex)
        {
            App.Log("Saving the notifications", ex);
        }
    }

    private async Task OnUnlockedAsync()
    {
        var loaded = new List<NotificationEntry>();
        try
        {
            var json = await _store.GetSecureAsync(StoreKey);
            if (!string.IsNullOrEmpty(json))
            {
                bool quiet = IsQuietAt(_settings.Current, DateTime.Now);
                foreach (var s in JsonSerializer.Deserialize<List<Saved>>(json) ?? []) loaded.Add(FromSaved(s, quiet));
            }
        }
        catch (Exception ex)
        {
            App.Log("Reading the notifications", ex);
        }
        if (!Crypto.IsUnlocked) return; // locked again meanwhile
        // what came while it was reading is newer
        var during = Items.ToList();
        Items.Clear();
        foreach (var e in during.Concat(loaded).OrderByDescending(e => e.At).Take(Keep)) Items.Add(e);
        _loaded = true;
        Changed(save: during.Count > 0);
        UpdateQuiet();
        _clock.Start();
    }

    private void OnLocked()
    {
        _clock.Stop();
        _saveSoon.Stop();
        _loaded = false;
        IsBellOpen = false;
        // nothing of it stays in memory while Satchel is locked (and the buttons' pages are gone)
        Items.Clear();
        Changed(save: false);
    }

    private static Saved ToSaved(NotificationEntry e)
    {
        var (type, parameter) = Pack(e.Parameter);
        return new Saved
        {
            At = e.At, Title = e.Title, Message = e.Message, Kind = e.Kind, Sort = e.Sort, Source = e.Source, WhilePrivate = e.WhilePrivate,
            Page = e.Page, ParameterType = type, Parameter = parameter, OpenText = e.OpenText, Seen = e.IsSeen, Held = e.IsHeld, Times = e.Times,
        };
    }

    private NotificationEntry FromSaved(Saved s, bool quietNow) => new(this)
    {
        At = s.At, Title = s.Title, Message = s.Message, Kind = s.Kind, Sort = s.Sort, Source = s.Source, WhilePrivate = s.WhilePrivate,
        Page = s.Page, Parameter = Unpack(s.ParameterType, s.Parameter), OpenText = s.OpenText, IsSeen = s.Seen, Times = Math.Max(1, s.Times),
        // held from a quiet time that's over now: it waits in the bell (counted), without a late toast
        IsHeld = s.Held && quietNow,
    };

    /// <summary>Where Open goes, kept as JSON with its type: numbers, text, dates and Satchel's own targets (MailTarget…).</summary>
    private static (string? Type, string? Json) Pack(object? parameter)
    {
        if (parameter == null) return (null, null);
        var type = parameter.GetType();
        if (!(type.IsPrimitive || type == typeof(string) || type == typeof(DateTime) || type.Assembly == typeof(NotificationService).Assembly)) return (null, null);
        try { return (type.FullName, JsonSerializer.Serialize(parameter, type)); }
        catch { return (null, null); }
    }

    private static object? Unpack(string? typeName, string? json)
    {
        if (typeName == null || json == null) return null;
        try
        {
            var type = typeof(NotificationService).Assembly.GetType(typeName) ?? (typeName.StartsWith("System.", StringComparison.Ordinal) ? Type.GetType(typeName) : null);
            return type == null ? null : JsonSerializer.Deserialize(json, type);
        }
        catch
        {
            return null;
        }
    }
}
