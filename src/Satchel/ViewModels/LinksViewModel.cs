using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>
/// Links (1.5.5): the graph of what links to what — notes, projects, books, boards and Library documents (and since 1.5.9
/// tasks, contacts, videos, bills, vault accounts and File vault files) — with what the chosen item links to and what links
/// to it. Made by typing <c>[[</c> in a note or a board note, or <c>[[Title]]</c> in a Library document.
/// </summary>
public sealed partial class LinksViewModel : PageViewModel
{
    private readonly LinkService _links;
    private List<LinkItem> _allNodes = [];
    private List<(LinkItem From, LinkItem To)> _allEdges = [];

    public LinksViewModel(INavigator nav, LinkService links) => _links = links;

    public override string Title => "Links";

    [ObservableProperty] private LinkGraphData? _graph;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _showAll;
    [ObservableProperty] private string? _selectedKey;
    [ObservableProperty] private LinkItem? _selected;
    [ObservableProperty] private IReadOnlyList<LinkItem> _linksTo = [];
    [ObservableProperty] private IReadOnlyList<LinkItem> _linkedFrom = [];
    [ObservableProperty] private string _statsText = "";
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private bool _showNotes = true;
    [ObservableProperty] private bool _showProjects = true;
    [ObservableProperty] private bool _showBooks = true;
    [ObservableProperty] private bool _showBoards = true;
    [ObservableProperty] private bool _showDocs = true;
    /// <summary>Worlds and their pages (1.5.6).</summary>
    [ObservableProperty] private bool _showWorlds = true;
    // 1.5.9: what else can be linked to
    [ObservableProperty] private bool _showTasks = true;
    [ObservableProperty] private bool _showContacts = true;
    [ObservableProperty] private bool _showVideos = true;
    [ObservableProperty] private bool _showBills = true;
    [ObservableProperty] private bool _showAccounts = true;
    [ObservableProperty] private bool _showFiles = true;
    [ObservableProperty] private bool _showSoftware = true;

    public bool HasSelected => Selected != null;
    public bool HasLinksTo => LinksTo.Count > 0;
    public bool HasLinkedFrom => LinkedFrom.Count > 0;

    /// <summary>The view fits the graph to the window when asked.</summary>
    public event Action? FitRequested;

    partial void OnShowAllChanged(bool value) => _ = LoadAsync();
    partial void OnShowNotesChanged(bool value) => Apply();
    partial void OnShowProjectsChanged(bool value) => Apply();
    partial void OnShowBooksChanged(bool value) => Apply();
    partial void OnShowBoardsChanged(bool value) => Apply();
    partial void OnShowDocsChanged(bool value) => Apply();
    partial void OnShowWorldsChanged(bool value) => Apply();
    partial void OnShowTasksChanged(bool value) => Apply();
    partial void OnShowContactsChanged(bool value) => Apply();
    partial void OnShowVideosChanged(bool value) => Apply();
    partial void OnShowBillsChanged(bool value) => Apply();
    partial void OnShowAccountsChanged(bool value) => Apply();
    partial void OnShowFilesChanged(bool value) => Apply();
    partial void OnShowSoftwareChanged(bool value) => Apply();
    partial void OnLinksToChanged(IReadOnlyList<LinkItem> value) => OnPropertyChanged(nameof(HasLinksTo));
    partial void OnLinkedFromChanged(IReadOnlyList<LinkItem> value) => OnPropertyChanged(nameof(HasLinkedFrom));

    partial void OnSelectedKeyChanged(string? value)
    {
        Selected = value == null ? null : _allNodes.FirstOrDefault(n => n.Key == value);
        OnPropertyChanged(nameof(HasSelected));
        _ = LoadSelectedAsync();
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await LoadAsync();
        if (parameter is string key && _allNodes.Any(n => n.Key == key)) SelectedKey = key;
    }

    public override bool OnEscape()
    {
        if (SelectedKey != null) { SelectedKey = null; return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        return false;
    }

    public override void OnNewShortcut() => _ = LoadAsync();

    [RelayCommand]
    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            var (nodes, edges) = await _links.GraphAsync(ShowAll);
            _allNodes = nodes;
            _allEdges = edges;
            Apply();
            if (SelectedKey != null && _allNodes.All(n => n.Key != SelectedKey)) SelectedKey = null;
            else await LoadSelectedAsync();
        }
        finally { IsLoading = false; }
    }

    private bool Shown(LinkItem i) => i.Kind switch
    {
        "note" => ShowNotes,
        "project" => ShowProjects,
        "book" => ShowBooks,
        "board" => ShowBoards,
        "doc" => ShowDocs,
        "world" or "page" => ShowWorlds,
        "task" => ShowTasks,
        "contact" => ShowContacts,
        "video" => ShowVideos,
        "bill" => ShowBills,
        "account" => ShowAccounts,
        "file" => ShowFiles,
        "software" => ShowSoftware,
        _ => true
    };

    /// <summary>The graph with the kinds you chose.</summary>
    private void Apply()
    {
        var nodes = _allNodes.Where(Shown).ToList();
        var keys = nodes.Select(n => n.Key).ToHashSet(StringComparer.Ordinal);
        var edges = _allEdges.Where(e => keys.Contains(e.From.Key) && keys.Contains(e.To.Key)).ToList();
        Graph = new LinkGraphData(nodes, edges);
        IsEmpty = _allEdges.Count == 0 && !ShowAll;
        var degree = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (a, b) in edges)
        {
            degree[a.Key] = degree.GetValueOrDefault(a.Key) + 1;
            degree[b.Key] = degree.GetValueOrDefault(b.Key) + 1;
        }
        var most = degree.OrderByDescending(kv => kv.Value).FirstOrDefault();
        var top = most.Key != null ? nodes.FirstOrDefault(n => n.Key == most.Key) : null;
        StatsText = string.Join(" · ", new[]
        {
            nodes.Count == 1 ? "1 item" : $"{nodes.Count} items",
            edges.Count == 1 ? "1 link" : $"{edges.Count} links",
            top != null ? $"most linked: {top.Title} ({most.Value})" : ""
        }.Where(s => s.Length > 0));
    }

    private async Task LoadSelectedAsync()
    {
        if (Selected is not { } item)
        {
            LinksTo = [];
            LinkedFrom = [];
            return;
        }
        var to = await _links.LinksFromAsync(item.Kind, item.Id);
        var from = await _links.BacklinksAsync(item.Kind, item.Id);
        if (!ReferenceEquals(Selected, item)) return;
        LinksTo = to;
        LinkedFrom = from;
    }

    [RelayCommand]
    private void Open(LinkItem? item)
    {
        if ((item ?? Selected) is { } i) _links.Open(i);
    }

    /// <summary>An item in the side lists: chosen in the graph (a second click opens it).</summary>
    [RelayCommand]
    private void Pick(LinkItem? item)
    {
        if (item == null) return;
        if (_allNodes.Any(n => n.Key == item.Key) && SelectedKey != item.Key) SelectedKey = item.Key;
        else _links.Open(item);
    }

    [RelayCommand] private void Fit() => FitRequested?.Invoke();
    [RelayCommand] private void ClearSearch() => Search = "";
}
