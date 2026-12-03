using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>
/// 2.0.0: the quick-capture window — a note or a task, typed in any app. Enter saves; while Satchel is locked the password
/// saves it (and Satchel stays locked).
/// </summary>
public sealed partial class CaptureViewModel : ObservableObject
{
    private readonly CaptureService _owner;
    private IReadOnlyList<string> _lists = [];
    private int _failed;
    private bool _saved;

    public CaptureViewModel(CaptureService owner, bool isTask, string? from, CaptureDraft? draft)
    {
        _owner = owner;
        _isTask = isTask;
        From = from is { Length: > 0 } f ? (f.Length > 120 ? f[..120].TrimEnd() + "…" : f) : null;
        if (draft != null)
        {
            _text = draft.Text;
            _addFrom = draft.AddFrom && From != null;
        }
        _ = LoadListsAsync();
        UpdatePreview();
    }

    [ObservableProperty][NotifyPropertyChangedFor(nameof(Hint), nameof(Placeholder))] private bool _isTask;
    [ObservableProperty] private string _text = "";
    /// <summary>"From …" goes with it (the window that was in front when the keys were pressed).</summary>
    [ObservableProperty] private bool _addFrom;
    [ObservableProperty] private string _password = "";
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasError))] private string? _error;
    [ObservableProperty] private bool _isBusy;
    /// <summary>"Saved to Notes" — the window closes a moment later.</summary>
    [ObservableProperty][NotifyPropertyChangedFor(nameof(IsDone))] private string? _done;
    /// <summary>How the task line is read: "📅 Fri 17:30   ⚑ High".</summary>
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasPreview))] private string _preview = "";

    public string? From { get; }
    public bool HasFrom => From != null;
    public string FromText => "From “" + From + "”";
    public bool HasError => !string.IsNullOrEmpty(Error);
    public bool IsDone => Done != null;
    public bool HasPreview => IsTask && Preview.Length > 0;

    /// <summary>Satchel is locked (or not set up): the password box shows.</summary>
    public bool IsLocked => !_owner.Session.IsSessionActive;
    public bool IsSetUp => _owner.Session.IsSetUp;
    public bool AsksPassword => IsLocked && IsSetUp;
    public bool NeedsSetUp => !IsSetUp;

    public string Placeholder => IsTask ? "A task — “Call the garage fri 9:00 !high #car”" : "A note — the first line is its title";
    public string Hint => IsTask
        ? "Enter adds it · Shift+Enter: notes under it · Esc closes"
        : "Enter saves · Shift+Enter: a new line · Esc closes";
    public string LockedText => "Satchel is locked: your password saves this, and Satchel stays locked.";

    public event Action? CloseRequested;
    public event Action? PasswordFocusRequested;
    public event Action? ShakeRequested;

    partial void OnIsTaskChanged(bool value)
    {
        _owner.Settings.Current.CaptureKind = value ? "task" : "note";
        _owner.Settings.ScheduleSave();
        UpdatePreview();
        OnPropertyChanged(nameof(HasPreview));
        Error = null;
    }

    partial void OnTextChanged(string value)
    {
        UpdatePreview();
        Error = null;
    }

    partial void OnPasswordChanged(string value) => Error = null;

    private async Task LoadListsAsync()
    {
        try { _lists = await _owner.ListNamesAsync(); }
        catch (Exception ex) { App.Log("Quick capture's lists", ex); }
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        var first = Text.Replace("\r\n", "\n").Split('\n')[0];
        Preview = IsTask ? CaptureService.Preview(first, _lists) : "";
        OnPropertyChanged(nameof(HasPreview));
    }

    [RelayCommand]
    private void SetKind(string? kind) => IsTask = kind == "task";

    [RelayCommand]
    private void ToggleFrom() => AddFrom = !AddFrom && HasFrom;

    [RelayCommand]
    public async Task Save()
    {
        if (IsBusy || IsDone) return;
        var text = Text.Trim();
        if (text.Length == 0)
        {
            Error = IsTask ? "Type the task first." : "Type something first.";
            return;
        }
        if (!IsSetUp)
        {
            Error = "Open Satchel and set it up first.";
            return;
        }
        IsBusy = true;
        try
        {
            CaptureResult? result = null;
            if (IsLocked)
            {
                if (Password.Length == 0)
                {
                    PasswordFocusRequested?.Invoke();
                    return;
                }
                if (_failed >= 5) await Task.Delay(Math.Min(10, _failed - 4) * 1000);
                bool ok = await _owner.Session.WhileLockedAsync(Password, async () => result = await _owner.SaveAsync(IsTask, text, AddFrom ? From : null));
                Password = "";
                if (!ok)
                {
                    _failed++;
                    Error = "Incorrect password. Try again.";
                    ShakeRequested?.Invoke();
                    PasswordFocusRequested?.Invoke();
                    return;
                }
                _failed = 0;
            }
            else result = await _owner.SaveAsync(IsTask, text, AddFrom ? From : null);
            _saved = true;
            // the keys open this kind next time
            _owner.Settings.Current.CaptureKind = IsTask ? "task" : "note";
            _owner.Settings.ScheduleSave();
            Done = result?.Message ?? "Saved";
            await Task.Delay(900);
            CloseRequested?.Invoke();
        }
        catch (Exception ex)
        {
            App.Log("Quick capture", ex);
            Error = "Couldn't save it. Is the drive still there?";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Esc: closes (what you typed is there again next time).</summary>
    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke();

    /// <summary>Not set up yet: the main window (its sign-in window makes the vault).</summary>
    [RelayCommand]
    private void OpenSatchel()
    {
        Services.TabWindowService.ShowMain();
        CloseRequested?.Invoke();
    }

    /// <summary>The window closed: unsaved text waits for next time.</summary>
    public void KeepDraft()
    {
        if (_saved || string.IsNullOrWhiteSpace(Text)) return;
        _owner.Draft = new CaptureDraft(IsTask, Text, AddFrom, From, DateTime.Now);
    }

    /// <summary>Satchel locked or unlocked while the window was open.</summary>
    public void SessionChanged()
    {
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(AsksPassword));
        _ = LoadListsAsync();
    }
}
