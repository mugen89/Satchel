using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>A skill: its name and look, where it sits in the tree, what you had before, a weekly goal. Returns true or "delete".</summary>
public sealed partial class SkillDialogViewModel : DialogViewModel
{
    private readonly Skill _skill;

    public SkillDialogViewModel(Skill skill, bool isNew, IReadOnlyList<Choice<int>> parents)
    {
        _skill = skill;
        IsNew = isNew;
        ParentChoices = [new Choice<int>(0, "None — a skill of its own"), .. parents];
        _parent = skill.ParentId is int p && ParentChoices.Any(c => c.Value == p) ? p : 0;
        _name = skill.Name;
        _emoji = skill.Emoji;
        _color = skill.Color;
        _description = skill.Description;
        _nextStep = skill.NextStep;
        _startingHours = skill.StartingMinutes > 0 ? (skill.StartingMinutes / 60.0).ToString("0.#", CultureInfo.CurrentCulture) : "";
        _weeklyHours = skill.WeeklyGoalMinutes > 0 ? (skill.WeeklyGoalMinutes / 60.0).ToString("0.#", CultureInfo.CurrentCulture) : "";
        _isArchived = skill.IsArchived;
    }

    public bool IsNew { get; }
    public string Heading => IsNew ? (Parent != 0 ? "New sub-skill" : "New skill") : "Edit skill";
    public override double DialogWidth => 560;
    public IReadOnlyList<Choice<int>> ParentChoices { get; }
    public IReadOnlyList<ColorOption> Colors => Palettes.Tags;
    public static IReadOnlyList<string> Emojis { get; } = ["🎸", "🎹", "🎨", "✍️", "📷", "💻", "🧠", "🗣️", "🌍", "🏃", "🏋️", "🧘", "♟️", "🃏", "🍳", "🔧", "📈", "🎮", "🎤", "🧪"];
    public string LevelHint => "Levels grow with the hours: 3 h, 10 h, 25 h, 50 h, 100 h, 200 h, 400 h, 700 h and 1000 h for the top one.";

    [ObservableProperty][NotifyCanExecuteChangedFor(nameof(SaveCommand))] private string _name;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(Heading))] private int _parent;
    [ObservableProperty] private string _emoji;
    [ObservableProperty] private string _color;
    [ObservableProperty] private string _description;
    [ObservableProperty] private string _nextStep;
    [ObservableProperty] private string _startingHours;
    [ObservableProperty] private string _weeklyHours;
    [ObservableProperty] private bool _isArchived;
    [ObservableProperty] private string _error = "";

    [RelayCommand] private void SetEmoji(string? e) => Emoji = Emoji == e ? "" : e ?? "";
    [RelayCommand] private void SetColor(string? c) { if (c != null) Color = c; }
    [RelayCommand] private void Delete() => Close("delete");

    private bool CanSave => !string.IsNullOrWhiteSpace(Name);

    private static double? Hours(string text)
    {
        var t = text.Trim().Replace(',', '.');
        if (t.Length == 0) return 0;
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0 && v < 100_000 ? v : null;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (Hours(StartingHours) is not { } start) { Error = "Hours before you started here: a number, like 20."; return; }
        if (Hours(WeeklyHours) is not { } weekly || weekly > 7 * 24) { Error = "A weekly goal in hours, like 3 (or leave it empty)."; return; }
        _skill.Name = Name.Trim();
        _skill.ParentId = Parent == 0 ? null : Parent;
        _skill.Emoji = Emoji.Trim();
        _skill.Color = Color;
        _skill.Description = Description.Trim();
        _skill.NextStep = NextStep.Trim();
        _skill.StartingMinutes = (int)Math.Round(start * 60);
        _skill.WeeklyGoalMinutes = (int)Math.Round(weekly * 60);
        _skill.IsArchived = IsArchived;
        Close(true);
    }
}

/// <summary>Practice logged by hand: when, how long, what you did. Returns true when saved.</summary>
public sealed partial class SkillPracticeDialogViewModel : DialogViewModel
{
    private readonly SkillPractice _practice;

    public SkillPracticeDialogViewModel(SkillPractice practice, string skillName, bool isNew)
    {
        _practice = practice;
        SkillName = skillName;
        IsNew = isNew;
        _date = practice.Date.Date;
        _minutes = practice.Minutes;
        _note = practice.Note;
    }

    public string SkillName { get; }
    public bool IsNew { get; }
    public string Heading => IsNew ? "Log practice" : "Practice";
    public override double DialogWidth => 440;
    public static IReadOnlyList<int> Quick { get; } = [15, 30, 45, 60, 90, 120];

    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private int _minutes;
    [ObservableProperty] private string _note;
    [ObservableProperty] private string _error = "";

    [RelayCommand]
    private void SetMinutes(object? value)
    {
        if (value is int n || (value is string s && int.TryParse(s, out n))) Minutes = n;
    }

    [RelayCommand] private void Delete() => Close("delete");

    [RelayCommand]
    private void Save()
    {
        if (Minutes <= 0 || Minutes > 24 * 60) { Error = "Between 1 minute and a day."; return; }
        var day = Date ?? DateTime.Today;
        // Today keeps the time it was logged; another day sits at noon.
        _practice.Date = day.Date == DateTime.Today ? (_practice.Date.Date == DateTime.Today ? _practice.Date : DateTime.Now) : day.Date.AddHours(12);
        _practice.Minutes = Minutes;
        _practice.Note = Note.Trim();
        Close(true);
    }
}
