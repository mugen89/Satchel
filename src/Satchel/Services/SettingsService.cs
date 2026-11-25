using System.ComponentModel;
using System.Text.Json;
using System.Windows.Threading;
using Satchel.Core;
using Satchel.Data;
using Satchel.Security;

namespace Satchel.Services;

public sealed class SettingsService
{
    private const string Key = "app.settings";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly DataStore _store;
    private readonly DispatcherTimer _saveTimer;

    public AppSettings Current { get; private set; } = new();

    public event Action<string>? Changed;

    public SettingsService(DataStore store)
    {
        _store = store;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _saveTimer.Tick += async (_, _) => { _saveTimer.Stop(); await SaveAsync(); };
    }

    public void Load()
    {
        try
        {
            var json = _store.GetValue(Key);
            if (!string.IsNullOrWhiteSpace(json))
                Current = JsonSerializer.Deserialize<AppSettings>(json, Json) ?? new AppSettings();
        }
        catch
        {
            Current = new AppSettings();
        }
        bool migrated = Migrate(Current);
        Current.PropertyChanged += OnChanged;
        Current.Generator.PropertyChanged += (_, _) => ScheduleSave();
        ApplyGlobals();
        if (migrated) ScheduleSave();
    }

    /// <summary>One-time changes for settings saved by an older version. True when something changed.</summary>
    private static bool Migrate(AppSettings s)
    {
        bool changed = false;
        // 1.4.2: Gamble starts hidden — on a new install and once after the update (Settings → Sidebar & online turns it on).
        if (!s.GambleOffApplied)
        {
            var hidden = PrivacyState.ParseTabs(s.HiddenTabs);
            hidden.Add("Gamble");
            s.HiddenTabs = string.Join(",", hidden);
            s.GambleOffApplied = true;
            changed = true;
        }
        // 1.5.0: mail and videos are checked on demand — when their tab opens or on F5 — not in the background (asked for to
        // keep the app quick). Settings → Sidebar & online can bring the background checks back.
        if (!s.OnDemandApplied)
        {
            s.MailCheckMinutes = 0;
            s.VideoCheckMinutes = 0;
            s.OnDemandApplied = true;
            changed = true;
        }
        return changed;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        ApplyGlobals();
        ScheduleSave();
        Changed?.Invoke(e.PropertyName ?? "");
    }

    private void ApplyGlobals()
    {
        Format.Use24Hour = Current.Use24HourClock;
        Format.DatePattern = Current.DateFormat;
        Format.WeekStartsMonday = Current.WeekStartsMonday;
        SecureClipboard.ClearAfterSeconds = Current.ClipboardClearSeconds;
        Anim.Enabled = Current.AnimationsEnabled;
    }

    public void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>Background save (the UI never waits for the drive).</summary>
    public async Task SaveAsync()
    {
        try
        {
            await _store.SetValueAsync(Key, JsonSerializer.Serialize(Current, Json));
        }
        catch
        {
            // Settings are non-critical; ignore transient write failures (e.g. drive busy).
        }
    }

    public void SaveNow()
    {
        _saveTimer.Stop();
        try
        {
            _store.SetValue(Key, JsonSerializer.Serialize(Current, Json));
        }
        catch
        {
            // Settings are non-critical; ignore transient write failures (e.g. drive busy).
        }
    }

    public string? GetValue(string key) => _store.GetValue(key);
    public void SetValue(string key, string? value) => _store.SetValue(key, value);
}
