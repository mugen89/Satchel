using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>Writing or changing a recipe. The values are copied back only on Save. Returns true when saved.</summary>
public sealed partial class RecipeDialogViewModel : DialogViewModel
{
    private readonly Recipe _recipe;

    public RecipeDialogViewModel(Recipe recipe, bool isNew)
    {
        _recipe = recipe;
        IsNew = isNew;
        _title = recipe.Title;
        _description = recipe.Description;
        _servings = Math.Max(1, recipe.Servings);
        _prepMinutes = recipe.PrepMinutes;
        _cookMinutes = recipe.CookMinutes;
        _course = recipe.Course;
        _cuisine = recipe.Cuisine;
        _tags = recipe.Tags;
        _sourceUrl = recipe.SourceUrl;
        _ingredients = recipe.Ingredients;
        _steps = recipe.Steps;
        _notes = recipe.Notes;
        _photo = recipe.Photo ?? recipe.Thumb;
        _photoChanged = false;
    }

    public bool IsNew { get; }
    public string Heading => IsNew ? "New recipe" : "Edit recipe";
    public override double DialogWidth => 780;
    public override bool CloseOnBackdrop => false;
    public static IReadOnlyList<string> Courses { get; } = ["Breakfast", "Lunch", "Dinner", "Starter", "Soup", "Salad", "Side", "Dessert", "Baking", "Snack", "Drink", "Sauce"];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _title;
    [ObservableProperty] private string _description;
    [ObservableProperty] private int _servings;
    [ObservableProperty] private int _prepMinutes;
    [ObservableProperty] private int _cookMinutes;
    [ObservableProperty] private string _course;
    [ObservableProperty] private string _cuisine;
    [ObservableProperty] private string _tags;
    [ObservableProperty] private string _sourceUrl;
    [ObservableProperty] private string _ingredients;
    [ObservableProperty] private string _steps;
    [ObservableProperty] private string _notes;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPhoto))]
    private byte[]? _photo;
    private bool _photoChanged;

    public bool HasPhoto => Photo != null;

    [RelayCommand]
    private async Task ChoosePhoto()
    {
        var bytes = await PictureGallery.PickAsync(1600, true, "Recipes");
        if (bytes == null) return;
        Photo = bytes;
        _photoChanged = true;
    }

    [RelayCommand]
    private void PastePhoto()
    {
        var bytes = ImageService.FromClipboard(1600, photo: true);
        if (bytes == null) return;
        Photo = bytes;
        _photoChanged = true;
    }

    [RelayCommand]
    private void RemovePhoto()
    {
        Photo = null;
        _photoChanged = true;
    }

    /// <summary>A picture dropped on the dialog.</summary>
    public void DropPhoto(byte[] bytes)
    {
        Photo = bytes;
        _photoChanged = true;
    }

    private bool CanSave => Title.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        _recipe.Title = Title.Trim();
        _recipe.Description = Description.Trim();
        _recipe.Servings = Math.Clamp(Servings, 1, 200);
        _recipe.PrepMinutes = Math.Max(0, PrepMinutes);
        _recipe.CookMinutes = Math.Max(0, CookMinutes);
        _recipe.Course = Course.Trim();
        _recipe.Cuisine = Cuisine.Trim();
        _recipe.Tags = Tags.Trim();
        _recipe.SourceUrl = SourceUrl.Trim();
        _recipe.Ingredients = Ingredients.Trim();
        _recipe.Steps = Steps.Trim();
        _recipe.Notes = Notes.Trim();
        if (_photoChanged || (_recipe.Photo == null && Photo != null && IsNew))
        {
            _recipe.Photo = Photo == null ? null : ImageService.Resize(Photo, 1600, photo: true);
            _recipe.Thumb = Photo == null ? null : ImageService.Resize(Photo, 480, photo: true);
        }
        Close(true);
    }
}

/// <summary>"I cooked it": the day, how it went (1–5), how many it fed, a note for next time. Returns true when saved.</summary>
public sealed partial class CookedDialogViewModel : DialogViewModel
{
    private readonly RecipeCook _cook;

    public CookedDialogViewModel(RecipeCook cook, string recipeTitle)
    {
        _cook = cook;
        RecipeTitle = recipeTitle;
        _date = cook.Date;
        _servings = cook.Servings;
    }

    public string RecipeTitle { get; }
    public override double DialogWidth => 440;

    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private int _rating;
    [ObservableProperty] private int _servings;
    [ObservableProperty] private string _note = "";

    [RelayCommand]
    private void Rate(object? value)
    {
        if (value is int n || (value is string s && int.TryParse(s, out n))) Rating = Rating == n ? 0 : n;
    }

    [RelayCommand]
    private void Save()
    {
        _cook.Date = Date ?? DateTime.Today;
        _cook.Rating = Rating;
        _cook.Servings = Math.Max(0, Servings);
        _cook.Note = Note.Trim();
        Close(true);
    }
}
