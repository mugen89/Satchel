using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Downloads;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// Download a video: the quality, where it goes, and — the first time — getting the free tools it needs (yt-dlp and a small
/// JavaScript engine, about 25 MB, into the Tools folder next to Satchel). Without a video it's just the setup.
/// Returns the chosen quality ("1080", "720", "480", "360", "audio"), or true after a setup-only run.
/// </summary>
public sealed partial class DownloadVideoDialogViewModel : DialogViewModel
{
    private readonly VideoDownloadService _downloads;
    private readonly SettingsService _settings;
    private readonly Video? _video;
    private readonly string? _title;
    private CancellationTokenSource? _cts;

    /// <param name="title">What's downloaded, when it's more than the one video ("12 videos", after 1.6.2).</param>
    public DownloadVideoDialogViewModel(VideoDownloadService downloads, SettingsService settings, Video? video, string? title = null)
    {
        _downloads = downloads;
        _settings = settings;
        _video = video;
        _title = title;
        Qualities = VideoDownloadService.Qualities.Select(q => new Choice<string>(q.Value, q.Label)).ToList();
        _selected = Qualities.FirstOrDefault(q => q.Value == settings.Current.VideoDownloadQuality) ?? Qualities[0];
        _alwaysUse = !settings.Current.VideoDownloadAsk;
        _getFfmpeg = false;
        _ = LoadToolsAsync();
    }

    public override double DialogWidth => 520;
    public override bool CloseOnBackdrop => !IsWorking;
    public override bool CloseOnEscape => !IsWorking;

    public bool IsSetupOnly => _video == null;
    public string Heading => _video == null ? "Video downloads" : "Download for offline";
    public string VideoTitle => _title ?? _video?.Title ?? "";
    public bool HasVideo => _video != null;
    public IReadOnlyList<Choice<string>> Qualities { get; }
    public string Folder => _downloads.Folder;
    public string FreeText => _downloads.FreeSpaceText;
    public bool NeedsTools => !_downloads.Tools.IsReady;
    public bool HasFfmpeg => _downloads.Tools.Ffmpeg != null;
    public string ConfirmText => _video == null ? (NeedsTools || (GetFfmpeg && !HasFfmpeg) ? "Get the tools" : "Done") : NeedsTools ? "Get tools and download" : "Download";

    [ObservableProperty] private Choice<string> _selected;
    [ObservableProperty] private bool _alwaysUse;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfirmText))]
    private bool _getFfmpeg;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CloseOnBackdrop), nameof(CloseOnEscape))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private bool _isWorking;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _progressText = "";
    [ObservableProperty] private string _error = "";
    [ObservableProperty] private string _toolsText = "";

    private async Task LoadToolsAsync()
    {
        try { ToolsText = await _downloads.Tools.DescribeAsync(); }
        catch { ToolsText = ""; }
    }

    private bool CanConfirm => !IsWorking;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        Error = "";
        if (NeedsTools || (GetFfmpeg && !HasFfmpeg))
        {
            IsWorking = true;
            _cts = new CancellationTokenSource();
            try
            {
                var progress = new Progress<(string What, double Fraction)>(p => { ProgressText = p.What; Progress = p.Fraction; });
                await _downloads.Tools.InstallAsync(GetFfmpeg, progress, _cts.Token);
            }
            catch (OperationCanceledException)
            {
                IsWorking = false;
                ProgressText = "";
                return;
            }
            catch (Exception ex)
            {
                IsWorking = false;
                Error = "Couldn't get the tools: " + ex.Message;
                App.Log("Download tools", ex);
                return;
            }
            IsWorking = false;
            OnPropertyChanged(nameof(NeedsTools));
            OnPropertyChanged(nameof(HasFfmpeg));
            OnPropertyChanged(nameof(ConfirmText));
            await LoadToolsAsync();
            if (!_downloads.Tools.IsReady) { Error = "The tools didn't arrive complete — try again."; return; }
        }
        if (_video == null) { Close(true); return; }
        _settings.Current.VideoDownloadQuality = Selected.Value;
        _settings.Current.VideoDownloadAsk = !AlwaysUse;
        Close(Selected.Value);
    }

    [RelayCommand]
    private void StopWorking()
    {
        _cts?.Cancel();
    }

    [RelayCommand]
    private void OpenFolder() => _downloads.OpenFolder();

    protected override void OnClosing(object? result) => _cts?.Cancel();
}

/// <summary>
/// 2.0.0 (46): a site wants you signed in — read it with your browser's sign-in? Asked once per site; gives the browser
/// ("firefox"), or nothing: not now (asked again the next time).
/// </summary>
public sealed partial class SiteSignInDialogViewModel : DialogViewModel
{
    public SiteSignInDialogViewModel(string site, IReadOnlyList<SiteSignIns.Browser> browsers)
    {
        Site = site;
        Browsers = browsers;
        _browser = browsers.FirstOrDefault();
    }

    public string Site { get; }
    public IReadOnlyList<SiteSignIns.Browser> Browsers { get; }
    public bool HasChoice => Browsers.Count > 1;
    public string Title => $"Read {Site} with your browser's sign-in?";
    public string Message =>
        $"{Site} wants you signed in for this video. yt-dlp, the free tool that reads the site, can use your {Site} sign-in from a browser on this PC "
        + $"each time it reads one of {Site}'s videos (sign in there first). Satchel doesn't keep the sign-in: it stays in the browser.";
    public string BrowserText => HasChoice ? "From:" : $"From {Browsers.FirstOrDefault()?.Name}";
    public string Note => $"Asked once for {Site} — Videos → Downloads lists the sites, to forget one. Firefox works best: Chrome and Edge keep their sign-ins locked while they're open.";
    public override double DialogWidth => 460;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AllowCommand))]
    private SiteSignIns.Browser? _browser;

    private bool CanAllow => Browser != null;

    [RelayCommand(CanExecute = nameof(CanAllow))]
    private void Allow() => Close(Browser!.Key);
}
