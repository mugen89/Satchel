using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// The mini player: a small window that keeps a video playing while you use other tabs — or other apps (it can stay on
/// top). It saves your place like the Videos page does, takes timestamped notes, and hands the video back to the Videos
/// page at the same moment. It closes when Satchel locks, and when the video becomes hidden (private).
/// </summary>
public sealed partial class MiniPlayerService : ObservableObject
{
    private readonly DataStore _store;
    private readonly SettingsService _settings;
    private readonly SessionService _session;
    private readonly PrivacyService _privacy;
    private readonly ToastService _toasts;
    private Views.MiniPlayerWindow? _window;
    private DateTime _lastSave;
    private bool _closing;

    public MiniPlayerService(DataStore store, SettingsService settings, SessionService session, PrivacyService privacy, ToastService toasts)
    {
        _store = store;
        _settings = settings;
        _session = session;
        _privacy = privacy;
        _toasts = toasts;
        _session.Locking += CloseAsync;
        _privacy.VisibilityChanged += OnPrivacyChanged;
        _privacy.TabsChanged += OnPrivacyChanged;
        _privacy.ItemChanged += _ => OnPrivacyChanged();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen), nameof(Title), nameof(Author))]
    private Video? _video;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentTimeText))]
    private double _currentTime;

    [ObservableProperty] private double _duration;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private bool _isNoteOpen;
    [ObservableProperty] private string _newNote = "";

    public bool IsOpen => Video != null;
    public string Title => Video?.Title ?? "";
    public string Author => Video?.Author ?? "";
    public string CurrentTimeText => YouTube.FormatTime(CurrentTime);
    public double Speed => _settings.Current.VideoSpeed;
    public string SpeedText => SpeedLabel(Speed);

    public bool OnTop
    {
        get => _settings.Current.VideoMiniOnTop;
        set
        {
            _settings.Current.VideoMiniOnTop = value;
            OnPropertyChanged();
            _window?.ApplyOnTop(value);
        }
    }

    /// <summary>The video goes back to the Videos page at this moment (the shell navigates there).</summary>
    public event Action<Video, double>? ExpandRequested;

    /// <summary>Closed (by you, by locking, or because the video became hidden).</summary>
    public event Action? Closed;

    public static IReadOnlyList<double> Speeds { get; } = [0.5, 0.75, 1, 1.25, 1.5, 1.75, 2];
    public static string SpeedLabel(double s) => s == 1 ? "1×" : $"{s:0.##}×";

    /// <summary>
    /// Starts (or switches) the mini player. <paramref name="localFile"/>: a downloaded copy to play instead of streaming;
    /// <paramref name="stream"/>: another site's video, played from the site (1.4.11).
    /// </summary>
    public void Open(Video video, double start, bool autoplay, string? localFile = null, Downloads.OtherSites.Stream? stream = null)
    {
        _closing = false;
        Video = video;
        CurrentTime = start;
        Duration = video.Duration;
        IsNoteOpen = false;
        NewNote = "";
        if (_window == null)
        {
            _window = new Views.MiniPlayerWindow(this);
            _window.Closed += OnWindowClosed;
            _window.Show();
        }
        else _window.Activate();
        _window.Load(video.YoutubeId, start, autoplay, Speed, localFile, stream);
        OnPropertyChanged(nameof(SpeedText));
    }

    /// <summary>Position from the mini window's player, about once a second (and on every state change).</summary>
    public void Report(double time, double duration, int? state = null)
    {
        if (Video is not { } v) return;
        if (state is { } s)
        {
            IsPlaying = s is 1 or 3;
            if (s == 0) _ = OnEndedAsync(v);
        }
        if (time > 0 || duration > 0) CurrentTime = time;
        if (duration > 0) Duration = duration;
        // Watching counts as using Satchel: auto-lock waits while a video plays.
        if (IsPlaying) _session.ResetIdle();
        v.Position = time;
        if (duration > 0) v.Duration = duration;
        if (duration > 30 && time / duration > 0.9 && v.State != VideoState.Watched)
        {
            v.State = VideoState.Watched;
            v.WatchedAt = DateTime.Now;
            if (v.IsWatchLater) v.IsWatchLater = false;
            _ = SaveAsync(v);
        }
        else if ((DateTime.Now - _lastSave).TotalSeconds > 15) _ = SaveAsync(v);
    }

    private async Task OnEndedAsync(Video v)
    {
        await SaveAsync(v);
        IsPlaying = false;
    }

    private async Task SaveAsync(Video v)
    {
        if (v.Id <= 0) return;
        _lastSave = DateTime.Now;
        using var quiet = DataChanges.Quiet();
        try { await _store.UpdateAsync(v); }
        catch (Exception ex) { App.Log("Mini player save", ex); }
    }

    [RelayCommand]
    private void TogglePlay() => _window?.Player.TogglePlay();

    [RelayCommand]
    private void Back10() => _window?.Player.Skip(-10);

    [RelayCommand]
    private void Forward10() => _window?.Player.Skip(10);

    [RelayCommand]
    private void SetSpeed(object? value)
    {
        double s = value switch { double d => d, string text when double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p) => p, _ => 1 };
        _settings.Current.VideoSpeed = Math.Clamp(s, 0.25, 2);
        _window?.Player.SetRate(_settings.Current.VideoSpeed);
        OnPropertyChanged(nameof(Speed));
        OnPropertyChanged(nameof(SpeedText));
    }

    /// <summary>The speed was changed in YouTube's own menu.</summary>
    public void OnRateChanged(double rate)
    {
        _settings.Current.VideoSpeed = rate;
        OnPropertyChanged(nameof(Speed));
        OnPropertyChanged(nameof(SpeedText));
    }

    [RelayCommand]
    private void ToggleOnTop() => OnTop = !OnTop;

    [RelayCommand]
    private void ToggleNote()
    {
        IsNoteOpen = !IsNoteOpen;
        if (IsNoteOpen) _window?.FocusNote();
    }

    [RelayCommand]
    private async Task AddNote()
    {
        if (Video is not { Id: > 0 } v || string.IsNullOrWhiteSpace(NewNote)) return;
        var (seconds, text) = VideoNotes.Parse(NewNote, CurrentTime);
        if (text.Length == 0) return;
        var note = await VideoNotes.AddAsync(_store, v, seconds, text);
        NewNote = "";
        _toasts.Show($"Note at {note.TimeText}", ToastKind.Success, durationMs: 1400);
    }

    /// <summary>Back to the Videos page, at the same moment.</summary>
    [RelayCommand]
    public async Task Expand()
    {
        if (Video is not { } v) return;
        var at = CurrentTime;
        await CloseAsync();
        ExpandRequested?.Invoke(v, at);
    }

    [RelayCommand]
    private Task Close() => CloseAsync();

    /// <summary>Saves your place and closes the window.</summary>
    public async Task CloseAsync()
    {
        if (_closing) return;
        _closing = true;
        var v = Video;
        if (v != null) await SaveAsync(v);
        var window = _window;
        _window = null;
        Video = null;
        IsPlaying = false;
        IsNoteOpen = false;
        if (window != null)
        {
            window.Closed -= OnWindowClosed;
            window.SavePlacement();
            window.Player.Stop();
            window.Close();
        }
        Closed?.Invoke();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        // Closed from outside (Alt+F4, the taskbar): same as the close button.
        if (_window == null) return;
        _window.Closed -= OnWindowClosed;
        _window = null;
        _ = CloseAsync();
    }

    /// <summary>The video (its channel, group or the Videos tab) may have just become hidden: then the mini player closes.</summary>
    private async void OnPrivacyChanged()
    {
        if (Video is not { Id: > 0 } v || _closing) return;
        try
        {
            if (await _store.FindAsync<Video>(v.Id) == null) await CloseAsync();
        }
        catch { /* locked meanwhile */ }
    }

    /// <summary>Where the window remembers its place.</summary>
    internal WindowPlacement? Placement
    {
        get => _settings.Current.VideoMiniWindow;
        set
        {
            _settings.Current.VideoMiniWindow = value;
            _settings.ScheduleSave();
        }
    }

    /// <summary>The main window (to open next to it the first time).</summary>
    internal static Window? MainWindow => Application.Current?.MainWindow;
}
