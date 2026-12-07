using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.ViewModels;

// ===== 1.5.3: the projects you follow on GitHub =====

/// <summary>A project you follow, on the dashboard: its newest release (or commit) and whether it's news.</summary>
public sealed record FollowLine(GitHubFollow Follow, GitHubUpdate? Latest, int NewCount)
{
    public string FullName => Follow.FullName;
    /// <summary>"terminal" — "terminal #812" for an issue or a pull request (2.0.0).</summary>
    public string Name => Follow.ShortName;
    public string Owner => Follow.Owner;
    public byte[]? Avatar => Follow.Avatar;
    public bool IsNew => NewCount > 0;
    public string NewText => Follow.IsIssue ? GitHubUpdates.IssueNewsText(GitHubUpdates.Unseen(Follow)) : NewCount == 1 ? "new" : $"{NewCount} new";
    /// <summary>The newest release's tag (a commit's title when every commit counts; an issue's state).</summary>
    public string LatestText => Follow.IsIssue ? GitHubUpdates.StatusText(Follow.Issue) : Latest?.Title ?? (Follow.CheckedAt == null ? "not checked yet" : "nothing yet");

    public string Detail => Follow.IsIssue
        ? Follow.Issue?.Title ?? ""
        : Latest == null
            ? Follow.Owner
            : string.Join(" · ", new[] { GitHubFollowingSection.KindText(Latest.Kind), Latest.At is { } at ? Format.Relative(at) : "" }.Where(s => s.Length > 0));

    /// <summary>2.0.0: " · quiet for a year", " · archived" after the detail ("" for one that's alive).</summary>
    public string MarkText => GitHubAlive.Mark(Follow, DateTime.Now).Length > 0 ? " · " + GitHubAlive.StateText(Follow, DateTime.Now).ToLower(CultureInfo.CurrentCulture) : "";

    public string Url => Latest?.Url ?? Follow.HtmlUrl;
    public string OpenTip => Latest == null || Follow.IsIssue ? "Open it on GitHub" : $"Open the {GitHubFollowingSection.KindText(Latest.Kind)} on GitHub";
    /// <summary>For the order: its newest update — an issue's last change when it has none.</summary>
    public DateTime SortAt => Latest?.At ?? Follow.Issue?.UpdatedAt ?? DateTime.MinValue;
}

/// <summary>
/// Following on GitHub (1.5.3): the projects you follow, the ones with news first — each with its newest release, a click from the
/// GitHub tab or from the release itself.
/// </summary>
public sealed partial class GitHubFollowingWidget : WidgetViewModel
{
    private readonly GitHubService? _github;

    public GitHubFollowingWidget(DashboardViewModel owner) : base(owner)
    {
        _github = DashboardViewModel.Service<GitHubService>();
        if (_github != null) _github.FollowingChanged += OnFollowingChanged;
    }

    public override string Key => "ghfollow";
    public override string Title => "Following on GitHub";
    public override string Glyph => Glyphs.View;
    public override string ActionText => "All";
    public override string ActionPage => "GitHub";
    public override object? ActionParameter => "following";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 6;

    public ObservableCollection<FollowLine> Items { get; } = [];
    [ObservableProperty] private string _caption = "";
    [ObservableProperty] private string _moreText = "";
    [ObservableProperty] private string _warningText = "";
    [ObservableProperty] private bool _isChecking;

    public bool HasMore => MoreText.Length > 0;
    public bool HasWarning => WarningText.Length > 0;
    partial void OnMoreTextChanged(string value) => OnPropertyChanged(nameof(HasMore));
    partial void OnWarningTextChanged(string value) => OnPropertyChanged(nameof(HasWarning));

    public override async Task<object?> LoadAsync(DashboardData data)
    {
        if (_github == null) return null;
        await _github.LoadAsync();
        return _github;
    }

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var github = data.Get<GitHubService>(Key);
        var following = github?.Following;
        if (github == null || following == null || following.Items.Count == 0)
        {
            Caption = MoreText = WarningText = "";
            IsEmpty = true;
            return;
        }
        // 2.0.0: a snoozed one's news don't count as new
        var now = DateTime.Now;
        var lines = following.Items.Select(f => new FollowLine(f, GitHubUpdates.Latest(f), GitHubUpdates.NewsCount(f, now)))
            .OrderByDescending(l => l.IsNew).ThenByDescending(l => l.SortAt).ThenBy(l => l.Follow.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var line in lines.Take(Capacity)) Items.Add(line);
        int news = lines.Count(l => l.IsNew);
        Caption = string.Join(" · ", new[]
        {
            GitHubUpdates.CountText(following.Items),
            news switch { 0 => "", 1 => "1 with news", _ => $"{news} with news" },
            following.CheckedAt is { } at ? "checked " + Format.Relative(at) : "not checked yet"
        }.Where(s => s.Length > 0));
        MoreText = lines.Count > Capacity ? $"+ {lines.Count - Capacity} more" : "";
        WarningText = following.LastError;
        IsChecking = github.IsCheckingFollowing;
        IsEmpty = false;
    }

    /// <summary>A check started or finished, or you followed or let go of one: the spinner, then what it found.</summary>
    private void OnFollowingChanged()
    {
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            IsChecking = _github?.IsCheckingFollowing == true;
            if (!IsChecking && Owner.Widgets.Contains(this)) _ = Owner.RefreshWidgetAsync(this);
        });
    }

    public override void Detach()
    {
        if (_github != null) _github.FollowingChanged -= OnFollowingChanged;
    }

    [RelayCommand]
    private void Open(FollowLine? line)
    {
        if (line != null) Owner.Navigator.NavigateTo("GitHub", GitHubService.FollowPrefix + line.Follow.Key);
    }

    /// <summary>The newest release on GitHub (its news counts as seen).</summary>
    [RelayCommand]
    private async Task OpenOnGitHub(FollowLine? line)
    {
        if (line == null) return;
        UiCommands.OpenUrl.Execute(line.Url);
        if (line.IsNew && _github != null) await _github.MarkSeenAsync(line.Follow);
    }

    [RelayCommand] private void Add() => Owner.Navigator.NavigateTo("GitHub", "following");

    /// <summary>Checks them now (the same as Check now in GitHub → Following).</summary>
    [RelayCommand]
    private async Task Check()
    {
        if (_github == null || _github.IsCheckingFollowing) return;
        if (DashboardViewModel.Service<WebService>() is { IsAvailable: false })
        {
            Owner.Toasts.Info("You're offline (or online features are off in Settings)");
            return;
        }
        var changes = await _github.CheckFollowingAsync(quiet: true, force: true);
        Owner.Toasts.Info(changes.Count == 0 ? (_github.Following.LastError.Length > 0 ? _github.Following.LastError : "Nothing new") : changes.Count == 1 ? changes[0].Text : GitHubUpdates.NewsText(changes));
    }
}
