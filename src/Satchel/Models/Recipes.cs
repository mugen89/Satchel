using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// A recipe. Ingredients and steps are plain text, one per line ("## For the sauce" starts a group), so they're quick to
/// type or paste; amounts are read from the lines to scale them with the servings.
/// </summary>
public partial class Recipe : Entity
{
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _description = "";
    [ObservableProperty][property: Encrypted] private string _ingredients = "";
    [ObservableProperty][property: Encrypted] private string _steps = "";
    [ObservableProperty][property: Encrypted] private string _notes = "";
    [ObservableProperty][property: Encrypted] private string _tags = "";
    [ObservableProperty][property: Encrypted] private string _cuisine = "";
    /// <summary>Breakfast, Lunch, Dinner, Dessert, Snack, Drink, Side, Baking… (free text).</summary>
    [ObservableProperty][property: Encrypted] private string _course = "";
    [ObservableProperty][property: Encrypted] private string _sourceUrl = "";
    [ObservableProperty][property: Encrypted] private string _author = "";
    [ObservableProperty][property: Encrypted] private byte[]? _photo;
    [ObservableProperty][property: Encrypted] private byte[]? _thumb;
    [ObservableProperty] private int _servings = 4;
    [ObservableProperty] private int _prepMinutes;
    [ObservableProperty] private int _cookMinutes;
    [ObservableProperty] private bool _isFavorite;
    [ObservableProperty] private string _color = "orange";
    [ObservableProperty] private double _sortOrder;
    /// <summary>Your rating (1–5), or the average of the times you cooked it; 0 = none.</summary>
    [ObservableProperty] private double _rating;
    [ObservableProperty] private int _cookedCount;
    [ObservableProperty] private DateTime? _lastCookedAt;

    [NotMapped] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "Untitled recipe" : Title;
    [NotMapped] public int TotalMinutes => PrepMinutes + CookMinutes;
    [NotMapped] public string TimeText => TotalMinutes > 0 ? Services.RecipeMath.Minutes(TotalMinutes) : "";
    [NotMapped] public bool HasTime => TotalMinutes > 0;
    [NotMapped] public string PrepText => PrepMinutes > 0 ? Services.RecipeMath.Minutes(PrepMinutes) : "—";
    [NotMapped] public string CookText => CookMinutes > 0 ? Services.RecipeMath.Minutes(CookMinutes) : "—";
    [NotMapped] public bool HasPhoto => Thumb != null || Photo != null;
    [NotMapped] public IReadOnlyList<string> TagList => Note.SplitTags(Tags);
    [NotMapped] public bool HasRating => Rating > 0;
    [NotMapped] public string RatingText => Rating > 0 ? Rating.ToString("0.#") : "";
    [NotMapped] public string CookedText => CookedCount switch
    {
        0 => "Not cooked yet",
        1 => "Cooked once",
        _ => $"Cooked {CookedCount} times"
    };
    [NotMapped] public string Subtitle => string.Join(" · ", new[] { Course, Cuisine }.Where(s => !string.IsNullOrWhiteSpace(s)));
    /// <summary>The line under the title on the recipe: course · cuisine · how often it was cooked.</summary>
    [NotMapped] public string HeaderText => string.Join(" · ", new[] { Subtitle, CookedText }.Where(s => s.Length > 0));
    [NotMapped] public int IngredientCount => Services.RecipeMath.Lines(Ingredients).Count(l => !l.IsHeading);

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnPrepMinutesChanged(int value) => RaiseTime();
    partial void OnCookMinutesChanged(int value) => RaiseTime();
    partial void OnThumbChanged(byte[]? value) => OnPropertyChanged(nameof(HasPhoto));
    partial void OnPhotoChanged(byte[]? value) => OnPropertyChanged(nameof(HasPhoto));
    partial void OnTagsChanged(string value) => OnPropertyChanged(nameof(TagList));
    partial void OnRatingChanged(double value) { OnPropertyChanged(nameof(HasRating)); OnPropertyChanged(nameof(RatingText)); }
    partial void OnCookedCountChanged(int value) { OnPropertyChanged(nameof(CookedText)); OnPropertyChanged(nameof(HeaderText)); }
    partial void OnCourseChanged(string value) { OnPropertyChanged(nameof(Subtitle)); OnPropertyChanged(nameof(HeaderText)); }
    partial void OnCuisineChanged(string value) { OnPropertyChanged(nameof(Subtitle)); OnPropertyChanged(nameof(HeaderText)); }
    partial void OnIngredientsChanged(string value) => OnPropertyChanged(nameof(IngredientCount));

    private void RaiseTime()
    {
        OnPropertyChanged(nameof(PrepText));
        OnPropertyChanged(nameof(CookText));
        OnPropertyChanged(nameof(TotalMinutes));
        OnPropertyChanged(nameof(TimeText));
        OnPropertyChanged(nameof(HasTime));
    }
}

/// <summary>A time you cooked a recipe: when, how it went (1–5) and a note for next time.</summary>
public partial class RecipeCook : Entity
{
    [ObservableProperty] private int _recipeId;
    [ObservableProperty] private DateTime _date = DateTime.Today;
    [ObservableProperty] private int _rating;
    [ObservableProperty] private int _servings;
    [ObservableProperty][property: Encrypted] private string _note = "";

    [NotMapped] public string DateText => Core.Format.Date(Date);
    [NotMapped] public string Stars => Rating > 0 ? new string('★', Rating) + new string('☆', 5 - Rating) : "";
}
