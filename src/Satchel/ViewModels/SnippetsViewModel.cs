using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>
/// Snippets &amp; prompts: code, shell commands, AI prompts and bits of text you reuse. Highlighted by language; blanks like
/// <c>{{name}}</c> are filled in before copying. Copy counts and "last used" bring the ones you need to the top.
/// </summary>
public sealed partial class SnippetsViewModel : PageViewModel, IDisposable
{
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _saveTimer;
    private readonly HashSet<Snippet> _dirty = [];
    private List<Snippet> _all = [];
    private bool _loaded;

    public SnippetsViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings)
    {
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _saveTimer.Tick += async (_, _) => await FlushAsync();
        AllFilter = new SideFilter("all", "All snippets", Glyphs.Braces);
        FavoritesFilter = new SideFilter("fav", "Favorites", Glyphs.Star);
        RecentFilter = new SideFilter("recent", "Recently used", Glyphs.History);
        KindFilters =
        [
            new SideFilter("kind:Code", "Code", Glyphs.Code, SnippetKind.Code),
            new SideFilter("kind:Command", "Commands", Glyphs.Terminal, SnippetKind.Command),
            new SideFilter("kind:Prompt", "AI prompts", Glyphs.Sparkle, SnippetKind.Prompt),
            new SideFilter("kind:Text", "Text", Glyphs.Document, SnippetKind.Text),
        ];
        _selectedFilter = AllFilter;
        AllFilter.IsSelected = true;
    }

    public override string Title => "Snippets & prompts";
    public SideFilter AllFilter { get; }
    public SideFilter FavoritesFilter { get; }
    public SideFilter RecentFilter { get; }
    public IReadOnlyList<SideFilter> MainFilters => [AllFilter, FavoritesFilter, RecentFilter];
    public IReadOnlyList<SideFilter> KindFilters { get; }
    public ObservableCollection<SideFilter> LanguageFilters { get; } = [];
    public ObservableCollection<SideFilter> TagFilters { get; } = [];
    public ObservableCollection<Snippet> Visible { get; } = [];
    public ObservableCollection<SnippetVariable> Variables { get; } = [];
    public ObservableCollection<string> FolderNames { get; } = [];
    /// <summary>For the language box (records: WPF binds to properties, not tuple fields).</summary>
    public static IReadOnlyList<Choice<string>> Languages { get; } = CodeHighlighter.Languages.Select(l => new Choice<string>(l.Value, l.Label)).ToList();
    public static IReadOnlyList<Choice<SnippetKind>> Kinds { get; } =
        [new(SnippetKind.Code, "Code", Glyphs.Code), new(SnippetKind.Command, "Command", Glyphs.Terminal), new(SnippetKind.Prompt, "Prompt", Glyphs.Sparkle), new(SnippetKind.Text, "Text", Glyphs.Document)];

    /// <summary>Chat sites for "Copy and open" on prompts.</summary>
    public static IReadOnlyList<Choice<string>> AiSites { get; } =
    [
        new("https://claude.ai/new", "Claude"), new("https://chatgpt.com/", "ChatGPT"), new("https://gemini.google.com/app", "Gemini"),
        new("https://www.perplexity.ai/", "Perplexity"), new("https://copilot.microsoft.com/", "Copilot")
    ];

    [ObservableProperty] private SideFilter _selectedFilter;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private Snippet? _selected;
    [ObservableProperty] private bool _isEditing;
    /// <summary>The snippet with its blanks filled in (what Copy gives you).</summary>
    [ObservableProperty] private string _filled = "";

    public bool HasSelection => Selected != null;
    public bool IsEmpty => Visible.Count == 0;
    public bool HasAny => _all.Count > 0;
    public bool HasVariables => Variables.Count > 0;
    public bool IsCards
    {
        get => _settings.Current.SnippetsView != "List";
        set { _settings.Current.SnippetsView = value ? "Cards" : "List"; OnPropertyChanged(); OnPropertyChanged(nameof(IsList)); }
    }
    public bool IsList => !IsCards;
    public bool IsPrompt => Selected?.Kind == SnippetKind.Prompt;
    public string SelectedLanguage
    {
        get => Selected?.Language ?? "";
        set { if (Selected != null && value != null) Selected.Language = value; OnPropertyChanged(); }
    }
    public Choice<SnippetKind>? SelectedKind
    {
        get => Selected == null ? null : Kinds.FirstOrDefault(k => k.Value == Selected.Kind);
        set { if (Selected != null && value != null) { Selected.Kind = value.Value; OnPropertyChanged(); OnPropertyChanged(nameof(IsPrompt)); } }
    }

    partial void OnSelectedFilterChanged(SideFilter? oldValue, SideFilter newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        newValue.IsSelected = true;
        Apply();
    }

    partial void OnSearchChanged(string value) => Apply();

    partial void OnSelectedChanged(Snippet? oldValue, Snippet? newValue)
    {
        if (oldValue != null) oldValue.PropertyChanged -= OnSnippetChanged;
        if (newValue != null) newValue.PropertyChanged += OnSnippetChanged;
        IsEditing = newValue != null && newValue.Body.Length == 0;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectedLanguage));
        OnPropertyChanged(nameof(SelectedKind));
        OnPropertyChanged(nameof(IsPrompt));
        RebuildVariables();
    }

    private void OnSnippetChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not Snippet s) return;
        if (e.PropertyName is nameof(Snippet.Body)) RebuildVariables();
        if (e.PropertyName is nameof(Snippet.UpdatedAt) or nameof(Snippet.DisplayTitle) or nameof(Snippet.TagList) or nameof(Snippet.HasTags) or nameof(Snippet.HasDescription)
            or nameof(Snippet.Variables) or nameof(Snippet.HasVariables) or nameof(Snippet.Preview) or nameof(Snippet.KindName) or nameof(Snippet.KindGlyph)
            or nameof(Snippet.LanguageName) or nameof(Snippet.HasLanguage) or nameof(Entity.IsPrivate)) return;
        _dirty.Add(s);
        _saveTimer.Stop();
        _saveTimer.Start();
        if (e.PropertyName is nameof(Snippet.Kind) or nameof(Snippet.Language) or nameof(Snippet.Tags) or nameof(Snippet.IsFavorite) or nameof(Snippet.Folder)) RefreshSide();
    }

    /// <summary>The blanks of the open snippet, keeping what you already typed in them.</summary>
    private void RebuildVariables()
    {
        var old = Variables.ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase);
        foreach (var v in Variables) v.PropertyChanged -= OnVariableChanged;
        Variables.Clear();
        if (Selected != null)
            foreach (var v in SnippetVariable.Parse(Selected.Body))
            {
                if (old.TryGetValue(v.Name, out var typed) && (!v.IsChoice || v.Options.Contains(typed))) v.Value = typed;
                v.PropertyChanged += OnVariableChanged;
                Variables.Add(v);
            }
        OnPropertyChanged(nameof(HasVariables));
        UpdateFilled();
    }

    private void OnVariableChanged(object? sender, PropertyChangedEventArgs e) => UpdateFilled();

    private void UpdateFilled() => Filled = Selected == null ? "" : SnippetVariable.Fill(Selected.Body, Variables);

    public override async Task FlushAsync()
    {
        _saveTimer.Stop();
        if (_dirty.Count == 0) return;
        var batch = _dirty.ToList();
        _dirty.Clear();
        foreach (var s in batch) s.UpdatedAt = DateTime.Now;
        await _store.UpdateRangeAsync(batch);
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded) await LoadAsync();
        switch (parameter)
        {
            case int id when _all.FirstOrDefault(s => s.Id == id) is { } s: Selected = s; break;
            case "new": await New(SnippetKind.Code); break;
            case "new-prompt": await New(SnippetKind.Prompt); break;
            case "new-command": await New(SnippetKind.Command); break;
        }
    }

    public override void OnNewShortcut() => _ = New(SelectedFilter.Payload is SnippetKind k ? k : SnippetKind.Code);

    public override bool OnEscape()
    {
        if (IsEditing && Selected != null && Selected.Body.Length > 0) { IsEditing = false; return true; }
        if (Selected != null) { Selected = null; return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        return false;
    }

    private async Task LoadAsync()
    {
        _all = await _store.ListAsync<Snippet>();
        _loaded = true;
        RefreshSide();
        Apply();
    }

    private void RefreshSide()
    {
        AllFilter.Count = _all.Count;
        FavoritesFilter.Count = _all.Count(s => s.IsFavorite);
        foreach (var k in KindFilters) k.Count = _all.Count(s => s.Kind == (SnippetKind)k.Payload!);
        var selectedKey = SelectedFilter.Key;
        LanguageFilters.Clear();
        foreach (var g in _all.Where(s => s.Language.Length > 0).GroupBy(s => s.Language).OrderByDescending(g => g.Count()).ThenBy(g => g.Key))
        {
            var f = new SideFilter("lang:" + g.Key, CodeHighlighter.LanguageName(g.Key), Glyphs.Code, g.Key) { Count = g.Count() };
            LanguageFilters.Add(f);
            Reselect(f, selectedKey);
        }
        TagFilters.Clear();
        foreach (var g in _all.SelectMany(s => s.TagList).GroupBy(t => t, StringComparer.CurrentCultureIgnoreCase).OrderByDescending(g => g.Count()).Take(20))
        {
            var f = new SideFilter("tag:" + g.Key, "#" + g.Key, Glyphs.Tag, "#" + g.Key) { Count = g.Count() };
            TagFilters.Add(f);
            Reselect(f, selectedKey);
        }
        NameList.Sync(FolderNames, _all.Select(s => s.Folder.Trim()).Where(f => f.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(f => f).ToList());
        OnPropertyChanged(nameof(HasAny));
    }

    private void Reselect(SideFilter f, string selectedKey)
    {
#pragma warning disable MVVMTK0034 // the same filter after a rebuild: swap it without filtering again
        if (f.Key == selectedKey && !ReferenceEquals(f, SelectedFilter)) { _selectedFilter = f; f.IsSelected = true; }
#pragma warning restore MVVMTK0034
    }

    private void Apply()
    {
        IEnumerable<Snippet> items = _all;
        var f = SelectedFilter;
        if (f == FavoritesFilter) items = items.Where(s => s.IsFavorite);
        else if (f == RecentFilter) items = items.Where(s => s.LastUsedAt != null).OrderByDescending(s => s.LastUsedAt).Take(40);
        else if (f.Payload is SnippetKind kind) items = items.Where(s => s.Kind == kind);
        else if (f.Key.StartsWith("lang:") && f.Payload is string lang) items = items.Where(s => s.Language == lang);
        else if (f.Key.StartsWith("tag:") && f.Payload is string tag) items = items.Where(s => s.TagList.Contains(tag[1..], StringComparer.CurrentCultureIgnoreCase));
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0)
            items = items.Where(s => words.All(w => s.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase) || s.Body.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                                                    || s.Description.Contains(w, StringComparison.CurrentCultureIgnoreCase) || s.Tags.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                                                    || s.Folder.Contains(w, StringComparison.CurrentCultureIgnoreCase) || s.LanguageName.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
        // Favourites, then the ones you use most, then the newest.
        if (f != RecentFilter) items = items.OrderByDescending(s => s.IsFavorite).ThenByDescending(s => s.UseCount).ThenByDescending(s => s.CreatedAt);
        Visible.Clear();
        foreach (var s in items.Take(1000)) Visible.Add(s);
        OnPropertyChanged(nameof(IsEmpty));
    }

    // ----- commands -----

    [RelayCommand] private void SelectFilter(SideFilter? filter) { if (filter != null) SelectedFilter = filter; }
    [RelayCommand] private void ShowCards() => IsCards = true;
    [RelayCommand] private void ShowList() => IsCards = false;
    [RelayCommand] private void ClearSearch() => Search = "";
    [RelayCommand] private void Select(Snippet? s) => Selected = s;
    [RelayCommand] private void CloseDetail() => Selected = null;
    [RelayCommand] private void ToggleEdit() => IsEditing = !IsEditing;

    [RelayCommand]
    private async Task New(object? kind)
    {
        var k = kind switch { SnippetKind sk => sk, string text when Enum.TryParse<SnippetKind>(text, out var parsed) => parsed, _ => SnippetKind.Code };
        var s = new Snippet
        {
            Kind = k, Title = "",
            Language = k switch { SnippetKind.Command => "powershell", SnippetKind.Code => SelectedFilter.Payload as string ?? "", _ => "" },
            Folder = "",
        };
        if (SelectedFilter.Key.StartsWith("lang:") && SelectedFilter.Payload is string lang) s.Language = lang;
        await _store.AddAsync(s);
        _all.Add(s);
        RefreshSide();
        Apply();
        Selected = s;
        IsEditing = true;
    }

    /// <summary>Copies the snippet with its blanks filled in (the card's Copy fills them with their defaults).</summary>
    [RelayCommand]
    private async Task Copy(Snippet? s)
    {
        s ??= Selected;
        if (s == null) return;
        var text = ReferenceEquals(s, Selected) ? Filled : SnippetVariable.Fill(s.Body, SnippetVariable.Parse(s.Body));
        SecureClipboard.Copy(text, sensitive: false, s.HasVariables && ReferenceEquals(s, Selected) ? "Copied, with your values filled in" : "Copied");
        await MarkUsedAsync(s);
    }

    [RelayCommand]
    private async Task CopyRaw(Snippet? s)
    {
        s ??= Selected;
        if (s == null) return;
        SecureClipboard.Copy(s.Body, sensitive: false, "Copied as it is (with the {{blanks}})");
        await MarkUsedAsync(s);
    }

    /// <summary>A prompt: copied (filled in), and the chat site opens to paste it.</summary>
    [RelayCommand]
    private async Task CopyAndOpen(Choice<string>? site)
    {
        if (Selected == null || site == null) return;
        SecureClipboard.Copy(Filled, sensitive: false, $"Prompt copied — paste it into {site.Label}");
        Behaviors.UiCommands.OpenLink(site.Value);
        await MarkUsedAsync(Selected);
    }

    private async Task MarkUsedAsync(Snippet s)
    {
        s.UseCount++;
        s.LastUsedAt = DateTime.Now;
        _dirty.Add(s);
        await FlushAsync();
    }

    [RelayCommand]
    private void ResetBlanks()
    {
        foreach (var v in Variables) v.Value = v.IsChoice ? v.Options[0] : v.Default;
    }

    [RelayCommand]
    private async Task ToggleFavorite(Snippet? s)
    {
        s ??= Selected;
        if (s == null) return;
        s.IsFavorite = !s.IsFavorite;
        await FlushAsync();
        Apply();
    }

    [RelayCommand]
    private async Task Duplicate(Snippet? s)
    {
        s ??= Selected;
        if (s == null) return;
        await FlushAsync();
        var copy = new Snippet
        {
            Title = s.Title + " (copy)", Body = s.Body, Description = s.Description, Tags = s.Tags, Folder = s.Folder, Kind = s.Kind,
            Language = s.Language, Color = s.Color, IsPrivate = s.IsPrivate
        };
        await _store.AddAsync(copy);
        _all.Add(copy);
        RefreshSide();
        Apply();
        Selected = copy;
    }

    [RelayCommand]
    private async Task Delete(Snippet? s)
    {
        s ??= Selected;
        if (s == null) return;
        await FlushAsync();
        _all.Remove(s);
        if (ReferenceEquals(Selected, s)) Selected = null;
        await _store.DeleteAsync(s);
        RefreshSide();
        Apply();
        _toasts.Show($"“{s.DisplayTitle}” deleted", ToastKind.Info, "Undo", async () =>
        {
            s.Id = 0;
            await _store.AddAsync(s);
            _all.Add(s);
            RefreshSide();
            Apply();
        }, durationMs: 6000);
    }

    /// <summary>All snippets as one Markdown file (fenced code blocks) — readable anywhere, and a backup.</summary>
    [RelayCommand]
    private async Task Export()
    {
        var dialog = new SaveFileDialog { FileName = "Snippets.md", Filter = "Markdown|*.md", Title = "Export snippets" };
        if (dialog.ShowDialog() != true) return;
        await FlushAsync();
        var sb = new StringBuilder("# Snippets & prompts\n\n");
        foreach (var g in _all.OrderBy(s => s.Kind).ThenBy(s => s.Title).GroupBy(s => s.Kind))
        {
            sb.Append("## ").Append(Snippet.KindTitle(g.Key)).Append("\n\n");
            foreach (var s in g)
            {
                sb.Append("### ").Append(s.DisplayTitle).Append("\n\n");
                if (s.HasDescription) sb.Append(s.Description.Trim()).Append("\n\n");
                if (s.HasTags) sb.Append(string.Join(" ", s.TagList.Select(t => "#" + t))).Append("\n\n");
                sb.Append("```").Append(s.Language).Append('\n').Append(s.Body.TrimEnd()).Append("\n```\n\n");
            }
        }
        try
        {
            await File.WriteAllTextAsync(dialog.FileName, sb.ToString());
            _toasts.Success($"Exported {_all.Count} snippets");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _toasts.Warning("Couldn't write the file: " + ex.Message); }
    }

    /// <summary>A few useful ones to start from (only added once you ask).</summary>
    [RelayCommand]
    private async Task AddExamples()
    {
        var examples = SnippetExamples.All();
        foreach (var e in examples.Where(e => !_all.Any(s => s.Title == e.Title))) { await _store.AddAsync(e); _all.Add(e); }
        RefreshSide();
        Apply();
        _toasts.Success("Examples added — change them or delete what you don't need");
    }

    public void Dispose()
    {
        _saveTimer.Stop();
        if (Selected != null) Selected.PropertyChanged -= OnSnippetChanged;
    }
}

/// <summary>The starter snippets (prompts with blanks, everyday commands, a little code).</summary>
public static class SnippetExamples
{
    public static List<Snippet> All() =>
    [
        new()
        {
            Kind = SnippetKind.Prompt, Title = "Explain this code", Tags = "ai, code",
            Description = "Paste code into the blank; pick how deep the explanation goes.",
            Body = "Explain what this {{language:C#}} code does, {{depth|step by step|in two sentences|for a beginner}}. Point out anything risky or surprising.\n\n```\n{{code}}\n```"
        },
        new()
        {
            Kind = SnippetKind.Prompt, Title = "Rewrite in a friendlier tone", Tags = "ai, writing",
            Body = "Rewrite the text below so it sounds {{tone|friendly but professional|warm and casual|short and direct}}. Keep the meaning and the facts; {{length|keep the length|make it shorter}}.\n\n{{text}}"
        },
        new()
        {
            Kind = SnippetKind.Prompt, Title = "Summarize", Tags = "ai",
            Body = "Summarize this in {{count:5}} bullet points for someone who has {{time:two minutes}}. End with the one thing to do next.\n\n{{text}}"
        },
        new()
        {
            Kind = SnippetKind.Prompt, Title = "Write a commit message", Tags = "ai, git",
            Body = "Write a git commit message for this change: a subject line under 60 characters in the imperative mood, a blank line, then what changed and why.\n\n{{diff}}"
        },
        new()
        {
            Kind = SnippetKind.Command, Language = "powershell", Title = "Biggest files in a folder", Tags = "files",
            Body = "Get-ChildItem -Path \"{{folder:.}}\" -Recurse -File -ErrorAction SilentlyContinue |\n  Sort-Object Length -Descending |\n  Select-Object -First {{count:20}} FullName, @{n='MB';e={[math]::Round($_.Length / 1MB, 1)}}"
        },
        new()
        {
            Kind = SnippetKind.Command, Language = "powershell", Title = "What's using a port", Tags = "network",
            Body = "Get-NetTCPConnection -LocalPort {{port:8080}} | Select-Object LocalAddress, LocalPort, State, OwningProcess, @{n='Process';e={(Get-Process -Id $_.OwningProcess).ProcessName}}"
        },
        new()
        {
            Kind = SnippetKind.Command, Language = "bash", Title = "Undo the last commit (keep the changes)", Tags = "git",
            Body = "git reset --soft HEAD~{{commits:1}}"
        },
        new()
        {
            Kind = SnippetKind.Command, Language = "bash", Title = "Clean up Docker", Tags = "docker",
            Body = "docker system prune {{what|-f|-af --volumes}}"
        },
        new()
        {
            Kind = SnippetKind.Code, Language = "csharp", Title = "Retry with back-off", Tags = "c#, async",
            Body = "async Task<T> RetryAsync<T>(Func<Task<T>> work, int attempts = 3)\n{\n    for (int i = 1; ; i++)\n    {\n        try { return await work(); }\n        catch when (i < attempts)\n        {\n            await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, i)));\n        }\n    }\n}"
        },
        new()
        {
            Kind = SnippetKind.Code, Language = "sql", Title = "Duplicates in a table", Tags = "sql",
            Body = "SELECT {{column:email}}, COUNT(*) AS copies\nFROM {{table:users}}\nGROUP BY {{column:email}}\nHAVING COUNT(*) > 1\nORDER BY copies DESC;"
        },
        new()
        {
            Kind = SnippetKind.Text, Title = "Out of office", Tags = "mail",
            Body = "Hi,\n\nI'm away until {{date}} with little access to email. For anything urgent, please contact {{colleague}}.\n\nThanks,\n{{name}}"
        },
    ];
}
