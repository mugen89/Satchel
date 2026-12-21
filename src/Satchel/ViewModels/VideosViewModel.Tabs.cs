using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Downloads;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>A tab of the Videos page: the first one (Main) or one of yours — with its new videos.</summary>
public sealed partial class VideoTabView : ObservableObject
{
    public int Id { get; init; }
    public VideoTab? Tab { get; init; }
    public string Name { get; init; } = "";
    public string Icon { get; init; } = Glyphs.Video;
    public string Color { get; init; } = "red";
    public bool IsMain => Id == 0;
    public bool IsPrivate => Tab?.IsPrivate ?? false;
    [ObservableProperty] private int _newCount;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>
/// Videos (1.4.9): tabs like profiles — each with its own channels, groups, playlists and saved videos; whole playlists
/// brought in (every video, in order) from YouTube or another site; videos from other sites (they play here once downloaded).
/// </summary>
public sealed partial class VideosViewModel
{
    private List<Video> _everyVideo = [];
    private List<VideoChannel> _everyChannel = [];
    private List<VideoGroup> _everyGroup = [];
    private List<VideoTab> _tabs = [];
    private List<VideoPlaylist> _everyPlaylist = [];
    private List<VideoPlaylistItem> _items = [];
    /// <summary>Videos that are in a playlist (they stay out of "All videos" unless they're saved or from a channel).</summary>
    private HashSet<int> _inPlaylist = [];

    public ObservableCollection<VideoTabView> Tabs { get; } = [];
    public ObservableCollection<VideoPlaylist> Playlists { get; } = [];

    [ObservableProperty] private int _currentTab;
    [ObservableProperty] private VideoPlaylist? _selectedPlaylist;
    [ObservableProperty] private bool _isImporting;
    [ObservableProperty] private string _importText = "";

    public int? CurrentTabId => CurrentTab == 0 ? null : CurrentTab;
    public bool HasTabs => Tabs.Count > 1;
    public bool HasPlaylists => Playlists.Count > 0;
    public string MainTabName => _settings.Current.VideoMainTabName is { Length: > 0 } n ? n : "Main";
    public string PlaylistInfo
    {
        get
        {
            if (SelectedPlaylist is not { } p) return "";
            var seconds = Visible.Sum(v => v.Duration);
            var length = seconds >= 3600 ? $" · {seconds / 3600:0} h {seconds % 3600 / 60:0} min" : seconds > 0 ? $" · {Math.Round(seconds / 60)} min" : "";
            var from = p.SourceUrl.Length > 0 ? (p.Site.Length > 0 ? $" · from {p.Site}" : " · from YouTube") : "";
            var synced = p.SyncedAt is { } at ? $" · checked {Format.Relative(at)}" : "";
            return $"{p.ProgressText}{length}{(p.Author.Length > 0 ? " · " + p.Author : "")}{from}{synced}";
        }
    }

    partial void OnCurrentTabChanged(int value)
    {
        ClearPick();
        _settings.Current.VideoTab = value;
        foreach (var t in Tabs) t.IsSelected = t.Id == value;
        if (!_loaded) return;
        // what was open belongs to the other tab
        SelectedChannel = null;
        SelectedGroup = null;
        SelectedPlaylist = null;
        ScopeToTab();
        RebuildGroups();
        RefreshCounts();
        Section = NewCount > 0 ? "New" : "All";
        ApplyFilter();
        OnPropertyChanged(nameof(StatusText));
    }

    partial void OnSelectedPlaylistChanged(VideoPlaylist? oldValue, VideoPlaylist? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue != null) newValue.IsSelected = true;
        ClearPick();
        OnPropertyChanged(nameof(PlaylistInfo));
        OnPropertyChanged(nameof(SectionTitle));
    }

    /// <summary>Each channel's tab (made again with the page's lists: <see cref="ScopeToTab"/>).</summary>
    private Dictionary<int, int?> _channelTabs = [];

    /// <summary>Which tab a video is in: its channel's, else its own.</summary>
    private int? TabOf(Video v)
    {
        if (v.ChannelId is int c)
        {
            if (_channelTabs.TryGetValue(c, out var tab)) return tab;
            if (_everyChannel.FirstOrDefault(x => x.Id == c) is { } channel) return channel.TabId;
        }
        return v.TabId;
    }

    private bool InTab(int? tab) => (tab ?? 0) == CurrentTab;

    /// <summary>The new videos of each tab (0 = the first), in one pass.</summary>
    private Dictionary<int, int> NewPerTab()
    {
        var counts = new Dictionary<int, int>();
        foreach (var x in _everyVideo)
            if (x is { State: VideoState.New, ChannelId: not null } && (!HideShorts || !x.IsShort))
            {
                int tab = TabOf(x) ?? 0;
                counts[tab] = counts.GetValueOrDefault(tab) + 1;
            }
        return counts;
    }

    /// <summary>The page's lists narrowed to the current tab (channels, groups, videos, playlists); the tabs with their new videos.</summary>
    private void ScopeToTab()
    {
        if (CurrentTab != 0 && _tabs.All(t => t.Id != CurrentTab))
        {
#pragma warning disable MVVMTK0034 // the tab is gone (deleted, private): the first tab, quietly
            _currentTab = 0;
#pragma warning restore MVVMTK0034
            _settings.Current.VideoTab = 0;
        }
        _channelTabs = _everyChannel.ToDictionary(c => c.Id, c => c.TabId);
        Channels.Clear();
        foreach (var c in _everyChannel.Where(c => InTab(c.TabId)).OrderBy(c => c.SortOrder)) Channels.Add(c);
        _groups = _everyGroup.Where(g => InTab(g.TabId)).OrderBy(g => g.SortOrder).ToList();
        _all = _everyVideo.Where(v => InTab(TabOf(v))).ToList();
        var selected = SelectedPlaylist?.Id;
        Playlists.Clear();
        var watched = _everyVideo.Where(v => v.State == VideoState.Watched).Select(v => v.Id).ToHashSet();
        var lists = _items.GroupBy(i => i.PlaylistId).ToDictionary(g => g.Key, g => g.Select(i => i.VideoId).ToHashSet());
        foreach (var p in _everyPlaylist.Where(p => InTab(p.TabId)).OrderBy(p => p.SortOrder))
        {
            var ids = lists.GetValueOrDefault(p.Id) ?? [];
            p.Count = ids.Count;
            p.Watched = ids.Count(watched.Contains);
            Playlists.Add(p);
        }
        if (selected != null) SelectedPlaylist = Playlists.FirstOrDefault(p => p.Id == selected);
        _inPlaylist = _items.Select(i => i.VideoId).ToHashSet();
        // the tabs, with their new videos
        var views = new List<VideoTabView> { new() { Id = 0, Name = MainTabName, Icon = Glyphs.Video, Color = "red" } };
        views.AddRange(_tabs.OrderBy(t => t.SortOrder).Select(t => new VideoTabView { Id = t.Id, Tab = t, Name = t.Name, Icon = t.Icon.Length > 0 ? t.Icon : Glyphs.Folder, Color = t.Color }));
        var perTab = NewPerTab();
        foreach (var v in views)
        {
            v.NewCount = perTab.GetValueOrDefault(v.Id);
            v.IsSelected = v.Id == CurrentTab;
        }
        Tabs.Clear();
        foreach (var v in views) Tabs.Add(v);
        OnPropertyChanged(nameof(HasTabs));
        OnPropertyChanged(nameof(HasPlaylists));
    }

    // ----- tabs -----

    [RelayCommand] private void SelectTab(VideoTabView? tab) { if (tab != null) CurrentTab = tab.Id; }

    [RelayCommand]
    private async Task NewTab()
    {
        var colors = new[] { "sky", "teal", "amber", "rose", "green", "orange", "blue", "red" };
        var dialog = new CategoryDialogViewModel("New tab", "A tab of its own — like a profile: its channels, groups, playlists and saved videos. Poker study, cooking, the kids…",
            "e.g. Poker, Study, Kids", CategoryDialogViewModel.GroupIcons, color: colors[_tabs.Count % colors.Length],
            validate: n => n.Equals(MainTabName, StringComparison.CurrentCultureIgnoreCase) || _tabs.Any(t => t.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase)) ? $"There's a tab called “{n}”." : null);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var tab = new VideoTab { Name = dialog.Name, Icon = dialog.Icon, Color = dialog.Color, SortOrder = _tabs.Count == 0 ? 1 : _tabs.Max(t => t.SortOrder) + 1 };
        await _store.AddAsync(tab);
        _tabs.Add(tab);
        ScopeToTab();
        CurrentTab = tab.Id;
        _toasts.Success($"Tab “{tab.Name}” — follow channels or bring in playlists here; a channel's ⋯ → Move to tab moves one in");
    }

    [RelayCommand]
    private async Task EditTab(VideoTabView? view)
    {
        if (view == null) return;
        if (view.IsMain)
        {
            var name = await _dialogs.PromptAsync("Rename the first tab", null, MainTabName, "Main", "Rename");
            if (string.IsNullOrWhiteSpace(name)) return;
            _settings.Current.VideoMainTabName = name.Trim();
            ScopeToTab();
            return;
        }
        if (view.Tab is not { } t) return;
        var dialog = new CategoryDialogViewModel("Tab", "Its name, icon and colour. Deleting it moves its channels, groups, playlists and videos to the first tab.", "Name",
            CategoryDialogViewModel.GroupIcons, t.Name, t.Icon, t.Color, "Delete the tab",
            n => !n.Equals(t.Name, StringComparison.CurrentCultureIgnoreCase) && (n.Equals(MainTabName, StringComparison.CurrentCultureIgnoreCase) || _tabs.Any(x => x.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase))) ? $"There's a tab called “{n}”." : null);
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete") { await DeleteTabAsync(t); return; }
        if (result is not true) return;
        t.Name = dialog.Name;
        t.Icon = dialog.Icon;
        t.Color = dialog.Color;
        await _store.UpdateAsync(t);
        ScopeToTab();
    }

    private async Task DeleteTabAsync(VideoTab t)
    {
        if (!await MayDeleteAsync($"Delete the tab “{t.Name}”?", $"Its channels, groups, playlists and videos move to “{MainTabName}” — nothing is lost.", "Delete the tab")) return;
        var id = t.Id;
        var (channels, groups, videos, playlists) = await _store.RunAsync(db => (
            db.VideoChannels.IgnoreQueryFilters().Where(c => c.TabId == id).Select(c => c.Id).ToList(), db.VideoGroups.IgnoreQueryFilters().Where(g => g.TabId == id).Select(g => g.Id).ToList(),
            db.Videos.IgnoreQueryFilters().Where(v => v.TabId == id).Select(v => v.Id).ToList(), db.VideoPlaylists.IgnoreQueryFilters().Where(p => p.TabId == id).Select(p => p.Id).ToList()));
        // one entry in Recently deleted: putting the tab back puts what was in it back in it
        await _store.BinAsync(t, db =>
        {
            db.VideoChannels.IgnoreQueryFilters().Where(c => c.TabId == id).ExecuteUpdate(s => s.SetProperty(c => c.TabId, (int?)null));
            db.VideoGroups.IgnoreQueryFilters().Where(g => g.TabId == id).ExecuteUpdate(s => s.SetProperty(g => g.TabId, (int?)null));
            db.Videos.IgnoreQueryFilters().Where(v => v.TabId == id).ExecuteUpdate(s => s.SetProperty(v => v.TabId, (int?)null));
            db.VideoPlaylists.IgnoreQueryFilters().Where(p => p.TabId == id).ExecuteUpdate(s => s.SetProperty(p => p.TabId, (int?)null));
            db.Remove(t);
            db.SaveChanges();
        });
#pragma warning disable MVVMTK0034 // reloaded right below
        _currentTab = 0;
#pragma warning restore MVVMTK0034
        _settings.Current.VideoTab = 0;
        await LoadAsync();
        _toasts.Show($"“{t.Name}” is gone — everything in it is in “{MainTabName}” now", ToastKind.Info, "Undo", async () =>
        {
            await _store.RunAsync(db =>
            {
                db.Add(t);
                db.SaveChanges();
                int? tab = t.Id;
                db.VideoChannels.IgnoreQueryFilters().Where(c => channels.Contains(c.Id)).ExecuteUpdate(s => s.SetProperty(c => c.TabId, tab));
                db.VideoGroups.IgnoreQueryFilters().Where(g => groups.Contains(g.Id)).ExecuteUpdate(s => s.SetProperty(g => g.TabId, tab));
                db.Videos.IgnoreQueryFilters().Where(v => videos.Contains(v.Id)).ExecuteUpdate(s => s.SetProperty(v => v.TabId, tab));
                db.VideoPlaylists.IgnoreQueryFilters().Where(p => playlists.Contains(p.Id)).ExecuteUpdate(s => s.SetProperty(p => p.TabId, tab));
            });
            if (!_disposed) await LoadAsync();
        }, durationMs: 8000);
    }

    [RelayCommand] private Task MoveTabLeft(VideoTabView? view) => MoveTabAsync(view, -1);
    [RelayCommand] private Task MoveTabRight(VideoTabView? view) => MoveTabAsync(view, 1);

    private async Task MoveTabAsync(VideoTabView? view, int by)
    {
        if (view?.Tab is not { } t) return;
        var order = _tabs.OrderBy(x => x.SortOrder).ToList();
        int i = order.IndexOf(t), j = i + by;
        if (i < 0 || j < 0 || j >= order.Count) return;
        (order[i], order[j]) = (order[j], order[i]);
        for (int k = 0; k < order.Count; k++) order[k].SortOrder = k + 1;
        await _store.SaveOrderAsync(order, x => x.SortOrder);
        ScopeToTab();
    }

    /// <summary>A channel (with its videos) into another tab; it leaves its group (groups belong to a tab).</summary>
    [RelayCommand]
    private async Task MoveChannelToTab(VideoChannel? channel)
    {
        if (channel == null) return;
        var options = Tabs.Where(t => t.Id != CurrentTab).Select(t => new PickOption(t.Name, t.IsMain ? "the first tab" : "", t.Icon, t, t.Color))
            .Append(new PickOption("New tab…", "Make a tab and move the channel into it", Glyphs.Add, "new", "teal")).ToList();
        var pick = await _dialogs.ShowAsync(new PickDialogViewModel($"Move {channel.Title} to…", "Its videos go with it.", options)) as PickOption;
        int? target;
        switch (pick?.Value)
        {
            case VideoTabView v: target = v.IsMain ? null : v.Id; break;
            case "new":
                var before = _tabs.Count;
                await NewTab();
                if (_tabs.Count == before) return;
                target = _tabs[^1].Id;
                break;
            default: return;
        }
        channel.TabId = target;
        channel.GroupId = null;
        await _store.UpdateAsync(channel);
        if (Section == "Channel") Section = "All";
        ScopeToTab();
        RebuildGroups();
        RefreshCounts();
        ApplyFilter();
        _toasts.Success($"{channel.Title} is in “{Tabs.FirstOrDefault(t => t.Id == (target ?? 0))?.Name}” now");
    }

    /// <summary>A saved video (not a channel's) into another tab.</summary>
    [RelayCommand]
    private async Task MoveVideoToTab(Video? video)
    {
        if (video == null) return;
        if (video.ChannelId != null) { _toasts.Info("A channel's videos stay with it — move the channel (its ⋯ → Move to tab)"); return; }
        var options = Tabs.Where(t => t.Id != CurrentTab).Select(t => new PickOption(t.Name, "", t.Icon, t, t.Color)).ToList();
        if (options.Count == 0) { _toasts.Info("Make another tab first (+ next to the tabs)"); return; }
        if (await _dialogs.ShowAsync(new PickDialogViewModel($"Move “{video.Title}” to…", null, options)) is not PickOption { Value: VideoTabView v }) return;
        video.TabId = v.IsMain ? null : v.Id;
        await _store.UpdateAsync(video);
        ScopeToTab();
        RefreshCounts();
        ApplyFilter();
    }

    // ----- playlists -----

    [RelayCommand]
    private void SelectPlaylist(VideoPlaylist? playlist)
    {
        if (playlist == null) return;
        SelectedPlaylist = playlist;
        if (Section == "Playlist") { OnPropertyChanged(nameof(SectionTitle)); ApplyFilter(); }
        else Section = "Playlist";
    }

    /// <summary>The videos of the open playlist, in its order.</summary>
    private IEnumerable<Video> PlaylistVideos(VideoPlaylist p)
    {
        var byId = _everyVideo.ToDictionary(v => v.Id);
        return _items.Where(i => i.PlaylistId == p.Id).OrderBy(i => i.SortOrder).Select(i => byId.GetValueOrDefault(i.VideoId)).OfType<Video>();
    }

    [RelayCommand]
    private async Task AddPlaylist()
    {
        var url = await _dialogs.PromptAsync("Bring in a playlist",
            "Paste a YouTube playlist link (youtube.com/playlist?list=…, or a video in one) — every video comes in, in order. Playlists of other sites work too (Dailymotion, the Internet Archive…) with the download tools set up.",
            "", "https://www.youtube.com/playlist?list=…", "Bring it in");
        if (!string.IsNullOrWhiteSpace(url)) await ImportPlaylistAsync(url.Trim(), null);
    }

    /// <summary>A playlist's videos into Videos (new ones made, ones you have reused), in order; with <paramref name="into"/>, new ones join it.</summary>
    public async Task<VideoPlaylist?> ImportPlaylistAsync(string url, VideoPlaylist? into)
    {
        if (!_web.IsAvailable) { _toasts.Info("Bringing in a playlist needs online features and a connection"); return null; }
        if (IsImporting) return null;
        IsImporting = true;
        ImportText = "Reading the playlist…";
        try
        {
            string title, author, site;
            List<(string Id, string Title, string Author, double Duration, string Site, string Url, string Thumb)> entries;
            bool partial = false;
            if (YouTubePlaylists.ListId(url) is { } listId)
            {
                if (YouTubePlaylists.IsMix(listId)) { _toasts.Warning("A mix (radio) has no end — save the videos you like instead"); return null; }
                var list = await YouTubePlaylists.FetchAsync(_web, listId, default, new Progress<int>(n => ImportText = $"Reading the playlist… {n:#,0} videos"));
                if (list == null || list.Items.Count == 0) { _toasts.Warning("Couldn't read that playlist (is it public?)"); return null; }
                title = list.Title;
                author = list.Owner;
                site = "";
                partial = list.Partial;
                entries = list.Items.Select(i => (i.Id, i.Title, i.Author, i.Duration, "", "", "")).ToList();
            }
            else if (OtherSites.LooksLikeLink(url))
            {
                if (_downloads.Tools.YtDlp == null)
                {
                    if (await _dialogs.ConfirmAsync("Set up the download tools?", "Other sites' playlists are read with yt-dlp, the free tool behind the downloads.", "Set up")) await SetUpDownloads();
                    if (_downloads.Tools.YtDlp == null) return null;
                }
                var (list, error) = await OtherSites.SignedInAsync(_signIns, url, AskSignInAsync, browser => OtherSites.ReadPlaylistAsync(_downloads.Tools, url, default, browser));
                if (list == null || list.Entries.Count == 0)
                {
                    _toasts.Warning(list == null ? "Couldn't read that: " + (error == OtherSites.SignIn ? "the site wants you signed in" : error) : "No videos in that playlist");
                    return null;
                }
                title = list.Title;
                author = list.Uploader;
                site = list.Site;
                entries = list.Entries.Select(e => (OtherSites.LocalId(e.Site, e.Id), e.Title, e.Uploader, e.Duration, e.Site, e.Url, e.Thumbnail)).ToList();
            }
            else { _toasts.Warning("That isn't a playlist link"); return null; }

            ImportText = $"Adding {entries.Count:#,0} videos…";
            var playlist = into;
            if (playlist == null)
            {
                playlist = new VideoPlaylist
                {
                    Name = title.Length > 0 ? title : "Playlist", SourceUrl = url, Author = author, Site = site, TabId = CurrentTabId,
                    SortOrder = _everyPlaylist.Count == 0 ? 0 : _everyPlaylist.Max(p => p.SortOrder) + 1, SyncedAt = DateTime.Now,
                    Color = site.Length > 0 ? "sky" : "red"
                };
                await _store.AddAsync(playlist);
            }
            // the videos: the ones you have (any tab, private ones too) are reused, the others made. The ids are encrypted
            // with a fresh nonce each time, so they can't be matched in SQL (1.4.9 tried, found none, and every check of a
            // playlist made all its videos again): they're read and matched here.
            var byYt = await MatchVideosAsync(entries.Select(e => e.Id));
            // a video you deleted stays out when the playlist is checked again (bringing a playlist in anew takes all of it)
            if (into != null && await _feed.DeletedIdsAsync() is { Count: > 0 } deleted)
                entries = entries.Where(e => byYt.ContainsKey(e.Id) || !deleted.Contains(e.Id)).ToList();
            var fresh = new List<Video>();
            foreach (var e in entries.Where(e => !byYt.ContainsKey(e.Id)).DistinctBy(e => e.Id))
                fresh.Add(new Video
                {
                    YoutubeId = e.Id, Title = e.Title.Length > 0 ? e.Title : "Video", Author = e.Author, Duration = e.Duration, State = VideoState.Seen,
                    TabId = playlist.TabId, Site = e.Site, SourceUrl = e.Url, IsPrivate = playlist.IsPrivate
                });
            if (fresh.Count > 0)
            {
                await _store.AddRangeAsync(fresh);
                await _feed.ForgetDeletedAsync(fresh.Select(v => v.YoutubeId).ToList());
            }
            foreach (var v in fresh) byYt[v.YoutubeId] = v.Id;
            var pid = playlist.Id;
            var have = await _store.RunAsync(db => db.VideoPlaylistItems.IgnoreQueryFilters().Where(i => i.PlaylistId == pid).Select(i => new { i.VideoId, i.SortOrder }).ToList());
            var inList = have.Select(h => h.VideoId).ToHashSet();
            double order = have.Count == 0 ? 0 : have.Max(h => h.SortOrder) + 1;
            var newItems = new List<VideoPlaylistItem>();
            foreach (var e in entries)
                if (byYt.TryGetValue(e.Id, out var vid) && inList.Add(vid))
                    newItems.Add(new VideoPlaylistItem { PlaylistId = pid, VideoId = vid, SortOrder = order++, IsPrivate = playlist.IsPrivate });
            if (newItems.Count > 0) await _store.AddRangeAsync(newItems);
            playlist.SyncedAt = DateTime.Now;
            await _store.UpdateAsync(playlist);
            await LoadAsync();
            if (Playlists.FirstOrDefault(p => p.Id == pid) is { } shown) SelectPlaylist(shown);
            _toasts.Success(into == null ? $"“{playlist.Name}”: {entries.Count:#,0} videos" : newItems.Count == 0 ? "Up to date" : $"{newItems.Count:#,0} new video{(newItems.Count == 1 ? "" : "s")} in “{playlist.Name}”");
            if (partial) _toasts.Info("Part of the playlist couldn't be read just now — Refresh it later for the rest.");
            // pictures in the background
            var thumbs = entries.Where(e => fresh.Any(f => f.YoutubeId == e.Id)).Take(300).ToList();
            _ = Task.Run(async () =>
            {
                foreach (var e in thumbs)
                {
                    var url2 = e.Site.Length == 0 ? YouTube.ThumbnailUrl(e.Id) : e.Thumb;
                    if (url2.Length == 0) continue;
                    var image = await _web.GetImageAsync(url2, 480);
                    if (image == null || !byYt.TryGetValue(e.Id, out var id)) continue;
                    try { await _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Where(x => x.Id == id).ExecuteUpdate(s => s.SetProperty(x => x.Thumbnail, image))); }
                    catch { /* locked meanwhile */ }
                }
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(async () => { if (!_disposed) await LoadAsync(); });
            });
            return playlist;
        }
        catch (Exception ex)
        {
            App.Log("Videos playlist", ex);
            _toasts.Error("Bringing in the playlist stopped: " + ex.Message);
            return null;
        }
        finally
        {
            IsImporting = false;
            ImportText = "";
        }
    }

    /// <summary>
    /// The videos you have (any tab, private ones too) with these YouTube ids: id → the row (the oldest, if there are two).
    /// Matched after reading, since the encrypted ids differ in the database every time they're written.
    /// </summary>
    public async Task<Dictionary<string, int>> MatchVideosAsync(IEnumerable<string> youtubeIds)
    {
        var wanted = youtubeIds.ToHashSet();
        var all = await _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Select(v => new { v.Id, v.YoutubeId }).ToList());
        return all.Where(v => wanted.Contains(v.YoutubeId)).GroupBy(v => v.YoutubeId).ToDictionary(g => g.Key, g => g.Min(v => v.Id));
    }

    [RelayCommand]
    private async Task RefreshPlaylist()
    {
        if (SelectedPlaylist is not { } p) return;
        if (p.SourceUrl.Length == 0) { _toasts.Info("This playlist wasn't brought in from a link"); return; }
        await ImportPlaylistAsync(p.SourceUrl, p);
    }

    [RelayCommand]
    private async Task RenamePlaylist()
    {
        if (SelectedPlaylist is not { } p) return;
        var name = await _dialogs.PromptAsync("Rename the playlist", null, p.Name, "Name", "Rename");
        if (string.IsNullOrWhiteSpace(name)) return;
        p.Name = name.Trim();
        await _store.UpdateAsync(p);
        OnPropertyChanged(nameof(SectionTitle));
    }

    [RelayCommand]
    private async Task DeletePlaylist()
    {
        if (SelectedPlaylist is not { } p) return;
        var mine = PlaylistVideos(p).ToList();
        // its videos that are nothing else: not saved, not a channel's, not later, not downloaded, in no other playlist
        var others = _items.Where(i => i.PlaylistId != p.Id).Select(i => i.VideoId).ToHashSet();
        var only = mine.Where(v => v.ChannelId == null && !v.IsSaved && !v.IsWatchLater && !v.HasDownload && v.BoardId == null && !others.Contains(v.Id)).ToList();
        if (!await MayDeleteAsync($"Delete “{p.Name}”?", only.Count > 0
                ? $"The playlist and its {only.Count:#,0} video{(only.Count == 1 ? "" : "s")} that aren't saved anywhere else go. Saved and downloaded ones stay."
                : "The playlist goes; its videos stay where else they are.", "Delete")) return;
        // one entry in Recently deleted: the playlist with its videos that go with it (their places and notes go along)
        var entry = await _store.BinAsync(p, db =>
        {
            db.Remove(p);
            if (only.Count > 0) db.RemoveRange(only);
            db.SaveChanges();
        });
        SelectedPlaylist = null;
        Section = "All";
        await LoadAsync();
        _toasts.Show($"“{p.Name}” deleted", ToastKind.Info, "Undo", async () =>
        {
            // all of it from Recently deleted, as it was (the videos' pictures too)
            if (entry is not int e) return;
            var back = await _store.RestoreFromBinAsync(e);
            if (back.Problem != null) _toasts.Warning("Couldn't bring it back: " + back.Problem);
            if (!_disposed) await LoadAsync();
        }, durationMs: 8000);
    }

    /// <summary>From the first video not watched yet (autoplay then goes on in the playlist's order).</summary>
    [RelayCommand]
    private async Task PlayPlaylist()
    {
        if (SelectedPlaylist is not { } p) return;
        var list = PlaylistVideos(p).ToList();
        var next = list.FirstOrDefault(v => v.State != VideoState.Watched) ?? list.FirstOrDefault();
        if (next == null) return;
        if (!Autoplay) Autoplay = true;
        await Play(next, null);
    }

    [RelayCommand]
    private async Task DownloadPlaylist()
    {
        if (SelectedPlaylist is not { } p) return;
        var list = PlaylistVideos(p).Where(v => !v.HasDownload && !v.IsDownloading).ToList();
        if (list.Count == 0) { _toasts.Info("Everything in it is downloaded already"); return; }
        if (!await _dialogs.ConfirmAsync($"Download {list.Count:#,0} videos?", "One at a time, in the playlist's order, at your download quality.", "Download")) return;
        foreach (var v in list) await Download(v);
    }

    [RelayCommand]
    private void OpenPlaylistOnSite()
    {
        if (SelectedPlaylist is { SourceUrl.Length: > 0 } p) UiCommands.OpenUrl.Execute(p.SourceUrl);
    }

    // ----- videos from other sites -----

    /// <summary>A link to a video on another site: its details read with yt-dlp, kept like a saved video.</summary>
    private async Task<Video?> SaveOtherAsync(string url)
    {
        if (_downloads.Tools.YtDlp == null)
        {
            if (!await _dialogs.ConfirmAsync("Set up the download tools?",
                    "Videos from other sites (Dailymotion, the Internet Archive, Bilibili and many more) are read with yt-dlp, the free tool behind the downloads. Then they play here straight from the site, or downloaded for offline.",
                    "Set up")) return null;
            await SetUpDownloads();
            if (_downloads.Tools.YtDlp == null) return null;
        }
        IsImporting = true;
        ImportText = "Reading the link…";
        try
        {
            var (info, error) = await OtherSites.SignedInAsync(_signIns, url, AskSignInAsync, browser => OtherSites.ReadAsync(_downloads.Tools, url, default, browser));
            if (info == null) { _toasts.Warning("Couldn't read that link: " + (error == OtherSites.SignIn ? "the site wants you signed in" : error)); return null; }
            var id = OtherSites.LocalId(info.Site, info.Id.Length > 0 ? info.Id : url);
            if (_everyVideo.FirstOrDefault(v => v.YoutubeId == id) is { } had) return had;
            var video = new Video
            {
                YoutubeId = id, Site = info.Site, SourceUrl = info.Url.Length > 0 ? info.Url : url, Title = info.Title.Length > 0 ? info.Title : info.Site + " video",
                Author = info.Uploader, Duration = info.Duration, PublishedAt = info.Published, Description = info.Description, State = VideoState.Seen, IsSaved = true, TabId = CurrentTabId
            };
            if (info.Thumbnail.Length > 0) video.Thumbnail = await _web.GetImageAsync(info.Thumbnail, 480);
            await _store.AddAsync(video);
            KeepStream(video, info.Stream); // the first play needn't ask yt-dlp again
            _everyVideo.Add(video);
            if (InTab(video.TabId)) _all.Add(video);
            return video;
        }
        finally
        {
            IsImporting = false;
            ImportText = "";
        }
    }
}
