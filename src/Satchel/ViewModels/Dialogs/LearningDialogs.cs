using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>A course's details. Values are copied back on Save; returns true.</summary>
public sealed partial class CourseDialogViewModel : DialogViewModel
{
    private readonly Course _course;

    public CourseDialogViewModel(Course course, bool isNew, IReadOnlyList<Choice<int>>? skills = null)
    {
        _course = course;
        IsNew = isNew;
        SkillChoices = [new Choice<int>(0, "None"), .. skills ?? []];
        _skillChoice = course.SkillId is int sid && SkillChoices.Any(c => c.Value == sid) ? sid : 0;
        _title = course.Title;
        _provider = course.Provider;
        _instructor = course.Instructor;
        _url = course.Url;
        _skill = course.Skill;
        _tags = course.Tags;
        _notes = course.Notes;
        _status = LearningViewModel.Statuses.FirstOrDefault(s => s.Value == course.Status) ?? LearningViewModel.Statuses[0];
        _lessonsTotal = course.LessonsTotal;
        _hoursEstimate = course.HoursEstimate;
        _startedAt = course.StartedAt;
        _targetDate = course.TargetDate;
        _finishedAt = course.FinishedAt;
        _color = course.Color;
        _cover = course.Cover;
        _certificateDate = course.CertificateDate;
        _certificateUrl = course.CertificateUrl;
        _credentialId = course.CredentialId;
    }

    public bool IsNew { get; }
    public string Heading => IsNew ? "New course" : "Edit course";
    public override double DialogWidth => 720;
    public override bool CloseOnBackdrop => false;
    public static IReadOnlyList<string> Providers { get; } = ["Udemy", "Coursera", "edX", "YouTube", "Pluralsight", "LinkedIn Learning", "Khan Academy", "Duolingo", "A book", "A school", "Work"];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _title;
    [ObservableProperty] private string _provider;
    [ObservableProperty] private string _instructor;
    [ObservableProperty] private string _url;
    [ObservableProperty] private string _skill;
    [ObservableProperty] private string _tags;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private Choice<CourseStatus> _status;
    [ObservableProperty] private int _lessonsTotal;
    [ObservableProperty] private double _hoursEstimate;
    [ObservableProperty] private DateTime? _startedAt;
    [ObservableProperty] private DateTime? _targetDate;
    [ObservableProperty] private DateTime? _finishedAt;
    [ObservableProperty] private string _color;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCover))]
    private byte[]? _cover;
    [ObservableProperty] private DateTime? _certificateDate;
    [ObservableProperty] private string _certificateUrl;
    [ObservableProperty] private string _credentialId;

    public bool HasCover => Cover != null;

    /// <summary>The skills in the Skills tab (1.4.5): the course's study time counts towards the one picked.</summary>
    public IReadOnlyList<Choice<int>> SkillChoices { get; }
    public bool HasSkills => SkillChoices.Count > 1;
    [ObservableProperty] private int _skillChoice;

    [RelayCommand]
    private async Task ChooseCover()
    {
        var bytes = await PictureGallery.PickAsync(900, true, "Learning");
        if (bytes != null) Cover = bytes;
    }

    [RelayCommand] private void RemoveCover() => Cover = null;

    private bool CanSave => Title.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        _course.Title = Title.Trim();
        _course.Provider = Provider.Trim();
        _course.Instructor = Instructor.Trim();
        _course.Url = Url.Trim();
        _course.Skill = Skill.Trim();
        _course.SkillId = SkillChoice == 0 ? null : SkillChoice;
        if (_course.Skill.Length == 0 && SkillChoices.FirstOrDefault(c => c.Value == SkillChoice && c.Value != 0) is { } picked) _course.Skill = picked.Label.TrimStart();
        _course.Tags = Tags.Trim();
        _course.Notes = Notes.Trim();
        _course.Status = Status.Value;
        _course.LessonsTotal = Math.Max(0, LessonsTotal);
        if (_course.LessonsDone > _course.LessonsTotal && _course.LessonsTotal > 0) _course.LessonsDone = _course.LessonsTotal;
        _course.HoursEstimate = Math.Max(0, HoursEstimate);
        _course.StartedAt = StartedAt;
        _course.TargetDate = TargetDate;
        _course.FinishedAt = Status.Value == CourseStatus.Done ? FinishedAt ?? DateTime.Today : FinishedAt;
        _course.Color = Color;
        _course.Cover = Cover;
        _course.CertificateDate = CertificateDate;
        _course.CertificateUrl = CertificateUrl.Trim();
        _course.CredentialId = CredentialId.Trim();
        Close(true);
    }
}

/// <summary>Learning's study goal: none, minutes a day or minutes a week, and the evening reminder. Returns true when saved.</summary>
public sealed partial class StudyGoalDialogViewModel : DialogViewModel
{
    private readonly Services.AppSettings _s;

    public StudyGoalDialogViewModel(Services.AppSettings settings)
    {
        _s = settings;
        _kind = settings.StudyGoalKind is "day" or "week" ? settings.StudyGoalKind : "";
        _minutesText = (settings.StudyGoalKind == "week" ? settings.StudyGoalMinutes / 60.0 : settings.StudyGoalMinutes).ToString("0.#", System.Globalization.CultureInfo.CurrentCulture);
        _reminder = settings.StudyReminder;
        _reminderTime = TimeSpan.TryParse(settings.StudyReminderTime, System.Globalization.CultureInfo.InvariantCulture, out var t) ? t : TimeSpan.FromHours(20);
    }

    public override double DialogWidth => 440;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasGoal), nameof(AmountLabel), nameof(ReminderHint), nameof(IsNone), nameof(IsDay), nameof(IsWeek))] private string _kind;

    public bool IsNone { get => Kind == ""; set { if (value) Kind = ""; } }
    public bool IsDay { get => Kind == "day"; set { if (value) Kind = "day"; } }
    public bool IsWeek { get => Kind == "week"; set { if (value) Kind = "week"; } }
    [ObservableProperty] private string _minutesText;
    [ObservableProperty] private bool _reminder;
    [ObservableProperty] private TimeSpan _reminderTime;
    [ObservableProperty] private string _error = "";

    public bool HasGoal => Kind.Length > 0;
    public string AmountLabel => Kind == "week" ? "Hours a week" : "Minutes a day";
    public string ReminderHint => Kind switch
    {
        "day" => "When today's minutes aren't there yet — and if you have a streak going, how many more keep it.",
        "week" => "In the last two days of the week, when the week's hours aren't there yet.",
        _ => "When you studied yesterday but not yet today, so a streak doesn't break."
    };

    partial void OnKindChanged(string? oldValue, string newValue)
    {
        // Keep the amount sensible when switching between a day's minutes and a week's hours.
        if (!double.TryParse(MinutesText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var v)) return;
        if (oldValue == "day" && newValue == "week") MinutesText = Math.Max(1, Math.Round(v * 7 / 60.0, 1)).ToString("0.#", System.Globalization.CultureInfo.CurrentCulture);
        else if (oldValue == "week" && newValue == "day") MinutesText = Math.Max(5, Math.Round(v * 60 / 7 / 5) * 5).ToString("0", System.Globalization.CultureInfo.CurrentCulture);
    }

    [RelayCommand]
    private void Save()
    {
        int minutes = 0;
        if (HasGoal)
        {
            if (!double.TryParse(MinutesText.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) || v <= 0)
            { Error = Kind == "week" ? "How many hours a week?" : "How many minutes a day?"; return; }
            minutes = Kind == "week" ? (int)Math.Round(v * 60) : (int)Math.Round(v);
            if (minutes > (Kind == "week" ? 7 * 24 * 60 : 24 * 60)) { Error = "That's more than there is."; return; }
        }
        _s.StudyGoalKind = Kind;
        if (minutes > 0) _s.StudyGoalMinutes = minutes;
        _s.StudyReminder = Reminder;
        _s.StudyReminderTime = $"{ReminderTime.Hours:00}:{ReminderTime.Minutes:00}";
        Close(true);
    }
}

/// <summary>Study time logged by hand. Returns true when saved.</summary>
public sealed partial class StudySessionDialogViewModel : DialogViewModel
{
    private readonly StudySession _session;

    public StudySessionDialogViewModel(StudySession session, string courseTitle)
    {
        _session = session;
        CourseTitle = courseTitle;
        _date = session.Date.Date;
        _minutes = session.Minutes;
    }

    public string CourseTitle { get; }
    public override double DialogWidth => 420;
    public static IReadOnlyList<int> Quick { get; } = [15, 30, 45, 60, 90, 120];

    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private int _minutes;
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private string _error = "";

    [RelayCommand]
    private void SetMinutes(object? value)
    {
        if (value is int n || (value is string s && int.TryParse(s, out n))) Minutes = n;
    }

    [RelayCommand]
    private void Save()
    {
        if (Minutes <= 0 || Minutes > 24 * 60) { Error = "Between 1 minute and a day."; return; }
        var day = Date ?? DateTime.Today;
        _session.Date = day.Date == DateTime.Today ? DateTime.Now : day.Date.AddHours(12);
        _session.Minutes = Minutes;
        _session.Note = Note.Trim();
        Close(true);
    }
}
