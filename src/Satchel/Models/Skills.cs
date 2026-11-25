using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// A skill in your skill tree (sub-skills sit under a parent: Music › Guitar › Fingerstyle). Its level grows with the hours
/// you log — your own practice, the time studied on courses linked to it in Learning, and what you had before you started.
/// </summary>
public partial class Skill : Entity
{
    [ObservableProperty] private int? _parentId;
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty][property: Encrypted] private string _description = "";
    /// <summary>The next thing to work on.</summary>
    [ObservableProperty][property: Encrypted] private string _nextStep = "";
    [ObservableProperty] private string _emoji = "";
    [ObservableProperty] private string _color = "lime";
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private bool _isArchived;
    /// <summary>Practice before you tracked it here (minutes), so the level starts where you really are.</summary>
    [ObservableProperty] private int _startingMinutes;
    /// <summary>A practice goal (minutes a week, 0 = none).</summary>
    [ObservableProperty] private int _weeklyGoalMinutes;

    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "New skill" : Name;
    [NotMapped] public bool HasEmoji => Emoji.Length > 0;
    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnEmojiChanged(string value) => OnPropertyChanged(nameof(HasEmoji));
}

/// <summary>Time spent on a skill, and what you did.</summary>
public partial class SkillPractice : Entity
{
    [ObservableProperty] private int _skillId;
    [ObservableProperty] private DateTime _date = DateTime.Now;
    [ObservableProperty] private int _minutes = 30;
    [ObservableProperty][property: Encrypted] private string _note = "";

    [NotMapped] public string DateText => Core.Format.FriendlyDay(Date) + (Date.TimeOfDay != TimeSpan.Zero ? " · " + Core.Format.Time(Date) : "");
    [NotMapped] public string MinutesText => Core.Format.Hours(Minutes);
    [NotMapped] public bool HasNote => !string.IsNullOrWhiteSpace(Note);

    /// <summary>The sub-skill's name when this practice is listed under its parent skill (not stored).</summary>
    [NotMapped] public string From { get; set; } = "";
    [NotMapped] public string Caption => From.Length > 0 ? $"{DateText} · {From}" : DateText;
}

/// <summary>Something to reach with a skill ("play a whole song", "B2 exam"), maybe by a date.</summary>
public partial class SkillMilestone : Entity
{
    [ObservableProperty] private int _skillId;
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty] private DateTime? _targetDate;
    [ObservableProperty] private DateTime? _doneAt;
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public bool IsDone
    {
        get => DoneAt != null;
        set { if (value != IsDone) DoneAt = value ? DateTime.Now : null; }
    }
    [NotMapped] public bool IsOverdue => !IsDone && TargetDate is { } t && t.Date < DateTime.Today;
    [NotMapped] public string WhenText => DoneAt is { } d ? "Reached " + Core.Format.Date(d) : TargetDate is { } t ? "By " + Core.Format.Date(t) : "";
    [NotMapped] public bool HasWhen => WhenText.Length > 0;

    partial void OnDoneAtChanged(DateTime? value)
    {
        OnPropertyChanged(nameof(IsDone));
        OnPropertyChanged(nameof(IsOverdue));
        OnPropertyChanged(nameof(WhenText));
        OnPropertyChanged(nameof(HasWhen));
    }

    partial void OnTargetDateChanged(DateTime? value)
    {
        OnPropertyChanged(nameof(IsOverdue));
        OnPropertyChanged(nameof(WhenText));
        OnPropertyChanged(nameof(HasWhen));
    }
}

/// <summary>Levels from practice hours: each step takes longer than the one before.</summary>
public static class SkillLevels
{
    /// <summary>Hours needed for each level (level 1 at 0 h … level 10 at 1000 h).</summary>
    public static readonly int[] Hours = [0, 3, 10, 25, 50, 100, 200, 400, 700, 1000];
    public static readonly string[] Names = ["Beginner", "Novice", "Apprentice", "Practitioner", "Capable", "Skilled", "Advanced", "Expert", "Master", "Grandmaster"];

    public static int Level(int minutes)
    {
        double h = minutes / 60.0;
        int level = 1;
        for (int i = 1; i < Hours.Length; i++) if (h >= Hours[i]) level = i + 1;
        return level;
    }

    public static string Name(int level) => Names[Math.Clamp(level, 1, Names.Length) - 1];

    /// <summary>How far into the current level (0–1); 1 at the top level.</summary>
    public static double Progress(int minutes)
    {
        int level = Level(minutes);
        if (level >= Hours.Length) return 1;
        double from = Hours[level - 1] * 60.0, to = Hours[level] * 60.0;
        return Math.Clamp((minutes - from) / (to - from), 0, 1);
    }

    /// <summary>Minutes still to go to the next level (0 at the top).</summary>
    public static int ToNext(int minutes)
    {
        int level = Level(minutes);
        return level >= Hours.Length ? 0 : Math.Max(0, Hours[level] * 60 - minutes);
    }
}
