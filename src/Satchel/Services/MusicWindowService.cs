using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>
/// The music player out of the top bar, in a small window of its own (1.5.15) — like the videos' mini player, but for music:
/// the cover, the seek bar, the buttons and the volume always in sight; what's up next and the options fold out. It stays
/// above other windows (if you like), remembers its place and whether it was open, and goes back into the top bar when it's
/// closed. It's there while something is playing (or paused); while Satchel is locked it shows no titles and no covers, as
/// the lock screen does. The music itself is <see cref="MusicService"/>'s: detaching never interrupts it.
/// 1.5.16: three looks — the player, a slim bar (the top bar's player, out of it) and a pocket player with a click wheel. Each
/// is a window of its own; changing from one to another puts the new one where the old one was.
/// </summary>
public sealed partial class MusicWindowService : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly SessionService _session;
    private Window? _window;
    private bool _closing;
    /// <summary>Satchel is closing: the window doesn't open again (the next song would open it).</summary>
    private bool _exiting;
    /// <summary>Windows is signing out or shutting down: a window it closes wasn't put back into the top bar by you.</summary>
    private bool _sessionEnding;

    public MusicWindowService(MusicService player, SettingsService settings, SessionService session, PrivacyService privacy)
    {
        Player = player;
        _settings = settings;
        _session = session;
        Player.PropertyChanged += OnPlayerChanged;
        _session.Locked += OnSessionChanged;
        _session.Unlocked += OnSessionChanged;
        _settings.Changed += name =>
        {
            switch (name)
            {
                case nameof(AppSettings.MusicOnTop):
                    OnPropertyChanged(nameof(OnTop));
                    if (_window is Views.IMusicWindow w) w.ApplyOnTop(OnTop);
                    break;
                case nameof(AppSettings.MusicLook):
                    OnLookChanged();
                    break;
            }
        };
        privacy.TabsChanged += Update;
        privacy.VisibilityChanged += Update;
        if (Application.Current is { } app) app.SessionEnding += (_, _) => _sessionEnding = true;
    }

    public MusicService Player { get; }

    /// <summary>The window is on screen.</summary>
    public bool IsOpen => _window != null;

    /// <summary>The window (tests).</summary>
    internal Window? Window => _window;

    /// <summary>Your choice: the player has a window of its own (it opens when something plays).</summary>
    public bool IsDetached
    {
        get => _settings.Current.MusicDetached;
        set
        {
            if (_settings.Current.MusicDetached == value) return;
            _settings.Current.MusicDetached = value;
            OnPropertyChanged();
            Update();
        }
    }

    public bool IsLocked => !_session.IsUnlocked;

    /// <summary>The taskbar's text: no titles while locked.</summary>
    public string WindowTitle => IsLocked || !Player.HasTrack ? "Music" : Player.HasArtist ? $"{Player.Title} — {Player.Artist}" : Player.Title;

    public string BarText => IsLocked ? "Music" : Player.SourceName.Length > 0 ? Player.SourceName : "Music";

    public bool OnTop
    {
        get => _settings.Current.MusicOnTop;
        set => _settings.Current.MusicOnTop = value;
    }

    // ----- looks (1.5.16) -----

    public const string PlayerLook = "player", BarLook = "bar", PocketLook = "pocket";

    public static IReadOnlyList<Choice<string>> Looks { get; } = [new(PlayerLook, "Player"), new(BarLook, "Slim bar"), new(PocketLook, "Pocket player")];

    public static string LookGlyph(string look) => look switch { BarLook => "\uE8F9", PocketLook => "\uE7F5", _ => "\uEA5F" };

    /// <summary>How the detached player looks: the player, a slim bar or a pocket player.</summary>
    public string Look => Looks.Any(l => l.Value == _settings.Current.MusicLook) ? _settings.Current.MusicLook : PlayerLook;

    /// <summary>The slim bar says which song it is.</summary>
    public bool BarSong
    {
        get => _settings.Current.MusicBarSong;
        set
        {
            _settings.Current.MusicBarSong = value;
            OnPropertyChanged();
        }
    }

    public bool IsPlayerLook => Look == PlayerLook;
    public bool IsBarLook => Look == BarLook;
    public bool IsPocketLook => Look == PocketLook;

    /// <summary>Another look: the window changes into it where it is.</summary>
    [RelayCommand]
    private void SetLook(string? look)
    {
        if (look != null && look != Look && Looks.Any(l => l.Value == look)) _settings.Current.MusicLook = look;
    }

    /// <summary>Chosen in the window, in its menu or in Settings.</summary>
    private void OnLookChanged()
    {
        OnPropertyChanged(nameof(Look));
        OnPropertyChanged(nameof(IsPlayerLook));
        OnPropertyChanged(nameof(IsBarLook));
        OnPropertyChanged(nameof(IsPocketLook));
        if (_window is not { } old) return;
        var place = WindowFit.Bounds(old);
        // the old one goes without anybody noticing: it's the same player
        CloseWindow(quiet: true);
        Open(place);
        _window?.Activate();
    }

    /// <summary>Out of the top bar, in that look.</summary>
    [RelayCommand]
    private void DetachAs(string? look)
    {
        SetLook(look);
        Detach();
    }

    [RelayCommand]
    private void NextLook()
    {
        int at = 0;
        for (int i = 0; i < Looks.Count; i++) if (Looks[i].Value == Look) at = i;
        SetLook(Looks[(at + 1) % Looks.Count].Value);
    }

    /// <summary>The place of the window this one replaces (pixels), while it opens.</summary>
    internal WindowFit.RECT? OpensOver { get; private set; }

    /// <summary>What's up next, under the player.</summary>
    public bool ShowQueue
    {
        get => _settings.Current.MusicWindowQueue;
        set
        {
            _settings.Current.MusicWindowQueue = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsQueueOpen));
        }
    }

    /// <summary>Speed, sleep timer and the rest, under the player.</summary>
    public bool ShowOptions
    {
        get => _settings.Current.MusicWindowOptions;
        set
        {
            _settings.Current.MusicWindowOptions = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsOptionsOpen));
        }
    }

    /// <summary>The queue's titles aren't shown while locked.</summary>
    public bool IsQueueOpen => ShowQueue && !IsLocked;
    public bool IsOptionsOpen => ShowOptions && !IsLocked;

    /// <summary>Show the Music page (the main window comes forward).</summary>
    public event Action? OpenRequested;

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MusicService.HasTrack):
                Update();
                break;
            case nameof(MusicService.Title) or nameof(MusicService.Artist):
                OnPropertyChanged(nameof(WindowTitle));
                break;
            case nameof(MusicService.SourceName):
                OnPropertyChanged(nameof(BarText));
                break;
        }
    }

    private void OnSessionChanged()
    {
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(BarText));
        OnPropertyChanged(nameof(IsQueueOpen));
        OnPropertyChanged(nameof(IsOptionsOpen));
        Update();
    }

    /// <summary>Opens or closes the window: it's there when you've detached the player, there's a track, and Music isn't a hidden private tab.</summary>
    public void Update()
    {
        bool wanted = !_exiting && IsDetached && Player.HasTrack && !PrivacyState.IsTabHidden("Music");
        if (wanted == IsOpen) return;
        if (wanted) Open();
        else CloseWindow();
    }

    private void Open(WindowFit.RECT? over = null)
    {
        OpensOver = over;
        _window = Look switch { BarLook => new Views.MusicBarWindow(this), PocketLook => new Views.MusicPocketWindow(this), _ => new Views.MusicPlayerWindow(this) };
        _window.Closed += OnWindowClosed;
        _window.Show();
        OnPropertyChanged(nameof(IsOpen));
    }

    private void CloseWindow(bool quiet = false)
    {
        if (_window is not { } window || _closing) return;
        _closing = true;
        _window = null;
        window.Closed -= OnWindowClosed;
        // (it saves its place as it closes)
        window.Close();
        _closing = false;
        if (!quiet) OnPropertyChanged(nameof(IsOpen));
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        // Closed from outside (Alt+F4, the taskbar): back into the top bar, as with its own close button.
        if (_window == null) return;
        _window.Closed -= OnWindowClosed;
        _window = null;
        OnPropertyChanged(nameof(IsOpen));
        if (!_sessionEnding && !_exiting) IsDetached = false;
    }

    [RelayCommand]
    public void Detach()
    {
        IsDetached = true;
        Update();
        _window?.Activate();
    }

    /// <summary>Back into the top bar (the music goes on).</summary>
    [RelayCommand]
    public void Attach() => IsDetached = false;

    [RelayCommand]
    private void Toggle()
    {
        if (IsDetached) Attach();
        else Detach();
    }

    [RelayCommand]
    private void ToggleOnTop() => OnTop = !OnTop;

    [RelayCommand]
    private void ToggleQueue() => ShowQueue = !ShowQueue;

    [RelayCommand]
    private void ToggleOptions() => ShowOptions = !ShowOptions;

    [RelayCommand]
    private void OpenMusic() => OpenRequested?.Invoke();

    /// <summary>Satchel is closing: the window goes, and opens again next time something plays.</summary>
    public void CloseForExit()
    {
        _exiting = true;
        CloseWindow();
    }

    internal WindowPlacement? Placement
    {
        get => PlacementOf(PlayerLook);
        set => SavePlacement(PlayerLook, value);
    }

    internal WindowPlacement? PlacementOf(string look) => look switch { BarLook => _settings.Current.MusicBarWindow, PocketLook => _settings.Current.MusicPocketWindow, _ => _settings.Current.MusicWindow };

    internal void SavePlacement(string look, WindowPlacement? place)
    {
        switch (look)
        {
            case BarLook: _settings.Current.MusicBarWindow = place; break;
            case PocketLook: _settings.Current.MusicPocketWindow = place; break;
            default: _settings.Current.MusicWindow = place; break;
        }
        _settings.ScheduleSave();
    }

    internal double UiScale => _settings.Current.UiScale;
    internal SettingsService Settings => _settings;

    /// <summary>The main window (to open next to it the first time).</summary>
    internal static Window? MainWindow => Application.Current?.MainWindow;
}
