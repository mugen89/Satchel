using System.Collections.ObjectModel;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>An ingredient line of the open recipe (scaled), to tick off while cooking.</summary>
public sealed partial class IngredientRow(string text, bool isHeading) : ObservableObject
{
    public string Text { get; } = text;
    public bool IsHeading { get; } = isHeading;
    [ObservableProperty] private bool _isChecked;
}

/// <summary>A step of the open recipe, with buttons for the times it mentions.</summary>
public sealed partial class StepRow(int number, string text, bool isHeading, IReadOnlyList<StepTimer> timers) : ObservableObject
{
    public int Number { get; } = number;
    public string Text { get; } = text;
    public bool IsHeading { get; } = isHeading;
    public IReadOnlyList<StepTimer> Timers { get; } = timers;
    public bool HasTimers => Timers.Count > 0;
    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private bool _isCurrent;
}

/// <summary>
/// The Recipe book: recipes with photos and tags; amounts that scale with the servings (and convert between metric and US
/// units); steps with one-click timers; a cook mode that keeps the screen on; "I cooked it" with a rating and a note; the
/// shopping list into Tasks; and recipes taken from a web page.
/// </summary>
public sealed partial class RecipesViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly WebService _web;
    private readonly TimerService _timers;
    private List<Recipe> _all = [];
    private bool _loaded;

    public RecipesViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, WebService web, TimerService timers)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _web = web;
        _timers = timers;
        AllFilter = new SideFilter("all", "All recipes", Glyphs.Food);
        FavoritesFilter = new SideFilter("fav", "Favorites", Glyphs.Heart);
        TryFilter = new SideFilter("try", "Want to try", Glyphs.Lightbulb);
        RecentFilter = new SideFilter("recent", "Cooked lately", Glyphs.History);
        _selectedFilter = AllFilter;
        AllFilter.IsSelected = true;
    }

    public override string Title => "Recipe book";
    public SideFilter AllFilter { get; }
    public SideFilter FavoritesFilter { get; }
    public SideFilter TryFilter { get; }
    public SideFilter RecentFilter { get; }
    public IReadOnlyList<SideFilter> MainFilters => [AllFilter, FavoritesFilter, TryFilter, RecentFilter];
    public ObservableCollection<SideFilter> CourseFilters { get; } = [];
    public ObservableCollection<SideFilter> CuisineFilters { get; } = [];
    public ObservableCollection<SideFilter> TagFilters { get; } = [];
    public ObservableCollection<Recipe> Visible { get; } = [];
    public ObservableCollection<IngredientRow> Ingredients { get; } = [];
    public ObservableCollection<StepRow> Steps { get; } = [];
    public ObservableCollection<RecipeCook> Cooked { get; } = [];
    public static IReadOnlyList<Choice<string>> UnitChoices { get; } = [new("", "As written"), new("metric", "Metric"), new("us", "US cups")];

    [ObservableProperty] private SideFilter _selectedFilter;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private Recipe? _current;
    [ObservableProperty] private int _servings = 4;
    [ObservableProperty] private bool _isCooking;
    [ObservableProperty] private int _stepIndex;
    [ObservableProperty] private bool _isImporting;

    public bool IsReading => Current != null;
    public bool IsEmpty => Visible.Count == 0;
    public bool HasAny => _all.Count > 0;
    public bool HasCooked => Cooked.Count > 0;
    public string Units
    {
        get => _settings.Current.RecipeUnits;
        set { _settings.Current.RecipeUnits = value ?? ""; OnPropertyChanged(); BuildRows(); }
    }
    public string ScaleText => Current == null || Current.Servings <= 0 || Servings == Current.Servings ? "" : $"× {(double)Servings / Current.Servings:0.##}";
    public StepRow? CurrentStep => StepIndex >= 0 && StepIndex < CookSteps.Count ? CookSteps[StepIndex] : null;
    public List<StepRow> CookSteps => Steps.Where(s => !s.IsHeading).ToList();
    public string StepCounter => CookSteps.Count == 0 ? "" : $"Step {StepIndex + 1} of {CookSteps.Count}";
    public bool CanStepBack => StepIndex > 0;
    public bool CanStepNext => StepIndex < CookSteps.Count - 1;

    partial void OnSelectedFilterChanged(SideFilter? oldValue, SideFilter newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        newValue.IsSelected = true;
        Apply();
    }

    partial void OnSearchChanged(string value) => Apply();

    partial void OnCurrentChanged(Recipe? value)
    {
        OnPropertyChanged(nameof(IsReading));
        if (value != null)
        {
#pragma warning disable MVVMTK0034 // the recipe's own servings, without rebuilding twice
            _servings = Math.Max(1, value.Servings);
#pragma warning restore MVVMTK0034
            OnPropertyChanged(nameof(Servings));
            BuildRows();
            _ = LoadCookedAsync(value);
        }
        else IsCooking = false;
        OnPropertyChanged(nameof(ScaleText));
    }

    partial void OnServingsChanged(int value)
    {
        if (value < 1) { Servings = 1; return; }
        OnPropertyChanged(nameof(ScaleText));
        BuildRows();
    }

    partial void OnStepIndexChanged(int value)
    {
        foreach (var s in Steps) s.IsCurrent = ReferenceEquals(s, CurrentStep);
        OnPropertyChanged(nameof(CurrentStep));
        OnPropertyChanged(nameof(StepCounter));
        OnPropertyChanged(nameof(CanStepBack));
        OnPropertyChanged(nameof(CanStepNext));
    }

    partial void OnIsCookingChanged(bool value)
    {
        // Cooking: the screen stays on (no dimming or sleep with flour on your hands).
        KeepAwake(value);
        if (value) StepIndex = 0;
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded) await LoadAsync();
        switch (parameter)
        {
            case int id when _all.FirstOrDefault(r => r.Id == id) is { } r: Current = r; break;
            case "new": await New(); break;
            case "import": await ImportFromWeb(); break;
        }
    }

    public override Task OnNavigatedFromAsync()
    {
        IsCooking = false;
        return base.OnNavigatedFromAsync();
    }

    public override void OnNewShortcut() => _ = New();

    public override bool OnEscape()
    {
        if (IsCooking) { IsCooking = false; return true; }
        if (Current != null) { Current = null; return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        return false;
    }

    private async Task LoadAsync()
    {
        // Lists don't need the big photos: thumbnails only (the photo loads when a recipe opens).
        _all = await _store.RunAsync(db => db.Recipes.Select(r => new Recipe
        {
            Id = r.Id, Title = r.Title, Description = r.Description, Tags = r.Tags, Cuisine = r.Cuisine, Course = r.Course, Thumb = r.Thumb, Servings = r.Servings,
            PrepMinutes = r.PrepMinutes, CookMinutes = r.CookMinutes, IsFavorite = r.IsFavorite, Color = r.Color, SortOrder = r.SortOrder, Rating = r.Rating,
            CookedCount = r.CookedCount, LastCookedAt = r.LastCookedAt, CreatedAt = r.CreatedAt, UpdatedAt = r.UpdatedAt, IsPrivate = r.IsPrivate,
            Ingredients = r.Ingredients, Steps = r.Steps, Notes = r.Notes, SourceUrl = r.SourceUrl, Author = r.Author
        }).ToList());
        _loaded = true;
        RefreshSide();
        Apply();
    }

    private void RefreshSide()
    {
        AllFilter.Count = _all.Count;
        FavoritesFilter.Count = _all.Count(r => r.IsFavorite);
        TryFilter.Count = _all.Count(r => r.CookedCount == 0);
        var key = SelectedFilter.Key;
        void Fill(ObservableCollection<SideFilter> target, string prefix, IEnumerable<string> values, string glyph)
        {
            target.Clear();
            foreach (var g in values.Where(v => v.Length > 0).GroupBy(v => v, StringComparer.CurrentCultureIgnoreCase).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Take(16))
            {
                var f = new SideFilter(prefix + g.Key, g.Key, glyph, g.Key) { Count = g.Count() };
                target.Add(f);
#pragma warning disable MVVMTK0034
                if (f.Key == key && !ReferenceEquals(f, SelectedFilter)) { _selectedFilter = f; f.IsSelected = true; }
#pragma warning restore MVVMTK0034
            }
        }
        Fill(CourseFilters, "course:", _all.SelectMany(r => r.Course.Split(',').Select(c => c.Trim())), Glyphs.Food);
        Fill(CuisineFilters, "cuisine:", _all.SelectMany(r => r.Cuisine.Split(',').Select(c => c.Trim())), Glyphs.World);
        Fill(TagFilters, "tag:", _all.SelectMany(r => r.TagList), Glyphs.Tag);
        OnPropertyChanged(nameof(HasAny));
    }

    private void Apply()
    {
        IEnumerable<Recipe> items = _all;
        var f = SelectedFilter;
        if (f == FavoritesFilter) items = items.Where(r => r.IsFavorite);
        else if (f == TryFilter) items = items.Where(r => r.CookedCount == 0);
        else if (f == RecentFilter) items = items.Where(r => r.LastCookedAt != null).OrderByDescending(r => r.LastCookedAt);
        else if (f.Key.StartsWith("course:") && f.Payload is string course) items = items.Where(r => r.Course.Split(',').Any(c => c.Trim().Equals(course, StringComparison.CurrentCultureIgnoreCase)));
        else if (f.Key.StartsWith("cuisine:") && f.Payload is string cuisine) items = items.Where(r => r.Cuisine.Split(',').Any(c => c.Trim().Equals(cuisine, StringComparison.CurrentCultureIgnoreCase)));
        else if (f.Key.StartsWith("tag:") && f.Payload is string tag) items = items.Where(r => r.TagList.Contains(tag, StringComparer.CurrentCultureIgnoreCase));
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // Search reads the ingredients too: "what can I make with leeks?"
        if (words.Length > 0)
            items = items.Where(r => words.All(w => r.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase) || r.Ingredients.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                                                    || r.Tags.Contains(w, StringComparison.CurrentCultureIgnoreCase) || r.Cuisine.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                                                    || r.Course.Contains(w, StringComparison.CurrentCultureIgnoreCase) || r.Description.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
        if (f != RecentFilter) items = items.OrderByDescending(r => r.IsFavorite).ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase);
        Visible.Clear();
        foreach (var r in items) Visible.Add(r);
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>The ingredient and step rows of the open recipe, scaled to the servings.</summary>
    private void BuildRows()
    {
        Ingredients.Clear();
        Steps.Clear();
        if (Current is not { } r) return;
        double factor = r.Servings > 0 ? (double)Servings / r.Servings : 1;
        foreach (var line in RecipeMath.Lines(r.Ingredients))
            Ingredients.Add(new IngredientRow(line.IsHeading ? line.Text : RecipeMath.Scale(line.Text, factor, Units), line.IsHeading));
        int n = 0;
        foreach (var line in RecipeMath.Lines(r.Steps))
            Steps.Add(line.IsHeading ? new StepRow(0, line.Text, true, []) : new StepRow(++n, line.Text, false, RecipeMath.Timers(line.Text)));
        StepIndex = Math.Clamp(StepIndex, 0, Math.Max(0, CookSteps.Count - 1));
        OnPropertyChanged(nameof(CookSteps));
        OnStepIndexChanged(StepIndex);
    }

    private async Task LoadCookedAsync(Recipe r)
    {
        var (cooks, photo) = await _store.RunAsync(db => (
            db.RecipeCooks.Where(c => c.RecipeId == r.Id).OrderByDescending(c => c.Date).ToList(),
            db.Recipes.Where(x => x.Id == r.Id).Select(x => x.Photo).FirstOrDefault()));
        if (!ReferenceEquals(Current, r)) return;
        if (photo != null) r.Photo = photo;
        Cooked.Clear();
        foreach (var c in cooks) Cooked.Add(c);
        OnPropertyChanged(nameof(HasCooked));
    }

    // ----- commands: the book -----

    [RelayCommand] private void SelectFilter(SideFilter? f) { if (f != null) SelectedFilter = f; }
    [RelayCommand] private void ClearSearch() => Search = "";
    [RelayCommand] private void Open(Recipe? r) => Current = r;
    [RelayCommand] private void Close() => Current = null;

    [RelayCommand]
    private async Task New()
    {
        var recipe = new Recipe { Servings = 4, Course = SelectedFilter.Key.StartsWith("course:") ? SelectedFilter.Payload as string ?? "" : "" };
        if (await _dialogs.ShowAsync(new RecipeDialogViewModel(recipe, isNew: true)) is not true) return;
        await SaveNewAsync(recipe);
    }

    private async Task SaveNewAsync(Recipe recipe)
    {
        recipe.SortOrder = _all.Count == 0 ? 0 : _all.Max(r => r.SortOrder) + 1;
        await _store.AddAsync(recipe);
        _all.Add(recipe);
        RefreshSide();
        Apply();
        Current = recipe;
    }

    /// <summary>A recipe from a web page: the page's own recipe data (most recipe sites have it), then you check and save it.</summary>
    [RelayCommand]
    private async Task ImportFromWeb()
    {
        if (!_web.IsAvailable) { _toasts.Warning("Taking recipes from the web needs online features (Settings → Sidebar & online)"); return; }
        var url = await _dialogs.PromptAsync("Recipe from a web page", "Paste the address of a recipe page. Satchel reads the recipe the page describes — ingredients, steps, times and the picture.", "", "https://…", "Get it");
        if (string.IsNullOrWhiteSpace(url)) return;
        url = url.Trim();
        if (!url.Contains("://")) url = "https://" + url;
        IsImporting = true;
        Recipe? recipe;
        try { recipe = await RecipeImport.FromUrlAsync(_web, url); }
        catch (Exception ex) { App.Log("Recipe import", ex); recipe = null; }
        finally { IsImporting = false; }
        if (recipe == null) { _toasts.Warning("Couldn't read a recipe from that page"); return; }
        if (recipe.Ingredients.Length == 0) _toasts.Info("The page has no recipe data — its title is filled in; add the rest yourself");
        if (await _dialogs.ShowAsync(new RecipeDialogViewModel(recipe, isNew: true)) is not true) return;
        await SaveNewAsync(recipe);
        _toasts.Success("Added to the book");
    }

    [RelayCommand]
    private async Task Edit()
    {
        if (Current is not { } r) return;
        if (await _dialogs.ShowAsync(new RecipeDialogViewModel(r, isNew: false)) is not true) return;
        r.UpdatedAt = DateTime.Now;
        await _store.UpdateAsync(r);
        RefreshSide();
        Apply();
#pragma warning disable MVVMTK0034
        _servings = Math.Max(1, r.Servings);
#pragma warning restore MVVMTK0034
        OnPropertyChanged(nameof(Servings));
        BuildRows();
    }

    [RelayCommand]
    private async Task ToggleFavorite(Recipe? r)
    {
        r ??= Current;
        if (r == null) return;
        r.IsFavorite = !r.IsFavorite;
        await SaveFieldsAsync(r);
        RefreshSide();
        Apply();
    }

    private Task SaveFieldsAsync(Recipe r) => _store.RunAsync(db => db.Recipes.Where(x => x.Id == r.Id).ExecuteUpdate(s => s
        .SetProperty(x => x.IsFavorite, r.IsFavorite).SetProperty(x => x.Rating, r.Rating).SetProperty(x => x.CookedCount, r.CookedCount)
        .SetProperty(x => x.LastCookedAt, r.LastCookedAt).SetProperty(x => x.UpdatedAt, DateTime.Now)));

    [RelayCommand]
    private async Task Delete(Recipe? r)
    {
        r ??= Current;
        if (r == null) return;
        if (!await _dialogs.ConfirmAsync($"Delete “{r.DisplayTitle}”?", "The recipe, its photo and the times you cooked it.", "Delete", danger: true)) return;
        if (ReferenceEquals(Current, r)) Current = null;
        _all.Remove(r);
        await _store.RunAsync(db => db.Recipes.Where(x => x.Id == r.Id).ExecuteDelete());
        RefreshSide();
        Apply();
    }

    [RelayCommand]
    private async Task Duplicate()
    {
        if (Current is not { } r) return;
        var copy = new Recipe
        {
            Title = r.Title + " (my version)", Description = r.Description, Ingredients = r.Ingredients, Steps = r.Steps, Notes = r.Notes, Tags = r.Tags,
            Cuisine = r.Cuisine, Course = r.Course, SourceUrl = r.SourceUrl, Author = r.Author, Photo = r.Photo, Thumb = r.Thumb, Servings = r.Servings,
            PrepMinutes = r.PrepMinutes, CookMinutes = r.CookMinutes, Color = r.Color, IsPrivate = r.IsPrivate
        };
        await SaveNewAsync(copy);
    }

    // ----- commands: the open recipe -----

    [RelayCommand] private void MoreServings() => Servings++;
    [RelayCommand] private void FewerServings() { if (Servings > 1) Servings--; }

    [RelayCommand]
    private void SetUnits(Choice<string>? choice)
    {
        if (choice != null) Units = choice.Value;
    }

    /// <summary>A step's time: a Clock timer starts (it rings even on another tab).</summary>
    [RelayCommand]
    private void StartTimer(StepTimer? t)
    {
        if (t == null || Current == null) return;
        var label = $"{Current.DisplayTitle}: {t.Text}";
        if (label.Length > 60) label = label[..60] + "…";
        _timers.Start(t.Seconds, label);
        _toasts.Show($"Timer started — {CountdownTimer.Format(t.Seconds)}", ToastKind.Success, "Clock", () => _nav.NavigateTo("Clock"), 3000);
    }

    /// <summary>The ingredients (as scaled now) into a "Shopping" list in Tasks.</summary>
    [RelayCommand]
    private async Task AddToShoppingList()
    {
        if (Current is not { } r) return;
        var items = Ingredients.Where(i => !i.IsHeading && !i.IsChecked).Select(i => i.Text).ToList();
        if (items.Count == 0) { _toasts.Info("Nothing to add (ticked ones count as already at home)"); return; }
        int listId = await _store.RunAsync(db =>
        {
            // Names are encrypted in the database: compared here, not in SQL.
            var list = db.TaskLists.ToList().FirstOrDefault(l => string.Equals(l.Name.Trim(), "Shopping", StringComparison.OrdinalIgnoreCase));
            if (list == null)
            {
                list = new TaskList { Name = "Shopping", Color = "green", Icon = Glyphs.Cart, SortOrder = db.TaskLists.Count() };
                db.TaskLists.Add(list);
                db.SaveChanges();
            }
            foreach (var text in items) db.Tasks.Add(new TaskItem { ListId = list.Id, Title = text, Tags = "shopping", Notes = "For " + r.DisplayTitle });
            db.SaveChanges();
            return list.Id;
        });
        _toasts.Show($"{items.Count} things on the Shopping list", ToastKind.Success, "Open", () => _nav.NavigateTo("Tasks", $"list:{listId}"), 5000);
    }

    [RelayCommand]
    private void CopyAsText()
    {
        if (Current is not { } r) return;
        SecureClipboard.Copy(RecipeMath.AsText(r, Servings, Units), sensitive: false, "The recipe is on the clipboard");
    }

    [RelayCommand]
    private void OpenSource()
    {
        if (Current is { SourceUrl.Length: > 0 } r) Behaviors.UiCommands.OpenLink(r.SourceUrl);
    }

    /// <summary>"I cooked it": when, how it went, a note for next time.</summary>
    [RelayCommand]
    private async Task CookedIt()
    {
        if (Current is not { } r) return;
        var cook = new RecipeCook { RecipeId = r.Id, Date = DateTime.Today, Servings = Servings };
        if (await _dialogs.ShowAsync(new CookedDialogViewModel(cook, r.DisplayTitle)) is not true) return;
        await _store.AddAsync(cook);
        Cooked.Insert(0, cook);
        r.CookedCount = Cooked.Count;
        r.LastCookedAt = Cooked.Max(c => c.Date);
        var rated = Cooked.Where(c => c.Rating > 0).ToList();
        if (rated.Count > 0) r.Rating = Math.Round(rated.Average(c => c.Rating), 1);
        await SaveFieldsAsync(r);
        OnPropertyChanged(nameof(HasCooked));
        RefreshSide();
        Apply();
        _toasts.Success("Noted — enjoy!");
    }

    [RelayCommand]
    private async Task DeleteCooked(RecipeCook? c)
    {
        if (c == null || Current is not { } r) return;
        await _store.DeleteAsync(c);
        Cooked.Remove(c);
        r.CookedCount = Cooked.Count;
        r.LastCookedAt = Cooked.Count > 0 ? Cooked.Max(x => x.Date) : null;
        var rated = Cooked.Where(x => x.Rating > 0).ToList();
        r.Rating = rated.Count > 0 ? Math.Round(rated.Average(x => x.Rating), 1) : 0;
        await SaveFieldsAsync(r);
        OnPropertyChanged(nameof(HasCooked));
    }

    /// <summary>A printable page (PDF) with the amounts as they are now.</summary>
    [RelayCommand]
    private async Task SavePdf()
    {
        if (Current is not { } r) return;
        var dialog = new SaveFileDialog { FileName = FileVault.SafeFileName(r.DisplayTitle) + ".pdf", Filter = "PDF|*.pdf", Title = "Save the recipe as a PDF" };
        if (dialog.ShowDialog() != true) return;
        var assets = new Dictionary<string, (byte[] Data, string Mime)>();
        if (r.Photo != null) assets["photo.jpg"] = (r.Photo, "image/jpeg");
        bool ok;
        try { ok = await HtmlPdf.SaveAsync(PrintHtml(r), dialog.FileName, "A4", assets); }
        catch (Exception ex) { App.Log("Recipe PDF", ex); ok = false; }
        if (ok) _toasts.Show("Saved as a PDF", ToastKind.Success, "Open", () => Behaviors.UiCommands.OpenLink(dialog.FileName), 5000);
        else _toasts.Warning("The PDF couldn't be made");
    }

    private string PrintHtml(Recipe r)
    {
        string E(string s) => WebUtility.HtmlEncode(s);
        var sb = new StringBuilder("""
<!doctype html><html><head><meta charset="utf-8"><style>
@page { size: A4; margin: 0 }
body{margin:0;font:13.5px/1.5 "Segoe UI",system-ui,sans-serif;color:#1f2328}
.page{padding:36px 44px}
h1{font-size:26px;margin:0 0 4px}.sub{color:#6a737d;margin-bottom:14px}
img{width:100%;max-height:300px;object-fit:cover;border-radius:10px;margin-bottom:16px}
.grid{display:grid;grid-template-columns:1fr 1.6fr;gap:28px}
h2{font-size:15px;margin:0 0 8px;text-transform:uppercase;letter-spacing:.06em;color:#b35c00}
ul{margin:0;padding-left:18px}li{margin:3px 0}
ol{margin:0;padding-left:20px}ol li{margin:0 0 8px}
h3{font-size:13.5px;margin:10px 0 4px}
.notes{margin-top:18px;padding:10px 14px;background:#f6f7f9;border-radius:8px;white-space:pre-wrap}
</style></head><body><div class="page">
""");
        if (r.Photo != null) sb.Append("<img src=\"photo.jpg\">");
        sb.Append($"<h1>{E(r.DisplayTitle)}</h1>");
        var facts = new List<string> { $"Serves {Servings}" };
        if (r.PrepMinutes > 0) facts.Add("Prep " + RecipeMath.Minutes(r.PrepMinutes));
        if (r.CookMinutes > 0) facts.Add("Cook " + RecipeMath.Minutes(r.CookMinutes));
        if (r.Subtitle.Length > 0) facts.Add(r.Subtitle);
        sb.Append($"<div class=\"sub\">{E(string.Join(" · ", facts))}</div>");
        if (!string.IsNullOrWhiteSpace(r.Description)) sb.Append($"<p>{E(r.Description)}</p>");
        sb.Append("<div class=\"grid\"><div><h2>Ingredients</h2><ul>");
        foreach (var i in Ingredients) sb.Append(i.IsHeading ? $"</ul><h3>{E(i.Text)}</h3><ul>" : $"<li>{E(i.Text)}</li>");
        sb.Append("</ul></div><div><h2>Method</h2><ol>");
        foreach (var s in Steps) sb.Append(s.IsHeading ? $"</ol><h3>{E(s.Text)}</h3><ol start=\"{s.Number + 1}\">" : $"<li>{E(s.Text)}</li>");
        sb.Append("</ol></div></div>");
        if (!string.IsNullOrWhiteSpace(r.Notes)) sb.Append($"<div class=\"notes\">{E(r.Notes)}</div>");
        if (!string.IsNullOrWhiteSpace(r.SourceUrl)) sb.Append($"<p style=\"color:#6a737d;font-size:11px\">{E(r.SourceUrl)}</p>");
        sb.Append("</div></body></html>");
        return sb.ToString();
    }

    // ----- cook mode -----

    [RelayCommand] private void StartCooking() { if (Current != null && CookSteps.Count > 0) IsCooking = true; }
    [RelayCommand] private void StopCooking() => IsCooking = false;

    [RelayCommand]
    private void NextStep()
    {
        if (CurrentStep is { } s) s.IsDone = true;
        if (CanStepNext) StepIndex++;
    }

    [RelayCommand] private void PreviousStep() { if (CanStepBack) StepIndex--; }

    [RelayCommand]
    private void GoToStep(StepRow? s)
    {
        if (s == null || s.IsHeading) return;
        int i = CookSteps.IndexOf(s);
        if (i >= 0) StepIndex = i;
    }

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    private static void KeepAwake(bool on)
    {
        const uint Continuous = 0x80000000, Display = 0x00000002, System = 0x00000001;
        try { SetThreadExecutionState(on ? Continuous | Display | System : Continuous); } catch { }
    }

    public void Dispose()
    {
        if (IsCooking) KeepAwake(false);
    }
}
