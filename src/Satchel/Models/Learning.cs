using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

public enum CourseStatus { Planned = 0, Active = 1, Paused = 2, Done = 3, Dropped = 4 }

/// <summary>
/// A course (online, a book you study from, a class, a playlist): progress by lessons, study hours, a certificate, and
/// links to what you learn it with — flashcard decks, Library documents, YouTube videos and playlists.
/// </summary>
public partial class Course : Entity
{
    [ObservableProperty][property: Encrypted] private string _title = "";
    /// <summary>Udemy, Coursera, YouTube, a school, a book…</summary>
    [ObservableProperty][property: Encrypted] private string _provider = "";
    [ObservableProperty][property: Encrypted] private string _instructor = "";
    [ObservableProperty][property: Encrypted] private string _url = "";
    [ObservableProperty][property: Encrypted] private string _notes = "";
    [ObservableProperty][property: Encrypted] private string _tags = "";
    /// <summary>What it teaches ("Python", "Spanish", "Poker theory").</summary>
    [ObservableProperty][property: Encrypted] private string _skill = "";
    /// <summary>The skill in the Skills tab this course counts towards (1.4.5); its study time adds to the skill's level.</summary>
    [ObservableProperty] private int? _skillId;
    [ObservableProperty][property: Encrypted] private byte[]? _cover;
    [ObservableProperty] private CourseStatus _status = CourseStatus.Planned;
    [ObservableProperty] private DateTime? _startedAt;
    [ObservableProperty] private DateTime? _finishedAt;
    [ObservableProperty] private DateTime? _targetDate;

    // The dates as text on the course ("—" when not set).
    [NotMapped] public string StartedText => StartedAt is { } d ? Core.Format.Date(d) : "—";
    [NotMapped] public string FinishedText => FinishedAt is { } d ? Core.Format.Date(d) : "—";
    [NotMapped] public string TargetText => TargetDate is { } d ? Core.Format.Date(d) : "—";
    partial void OnStartedAtChanged(DateTime? value) => OnPropertyChanged(nameof(StartedText));
    partial void OnFinishedAtChanged(DateTime? value) => OnPropertyChanged(nameof(FinishedText));
    partial void OnTargetDateChanged(DateTime? value) => OnPropertyChanged(nameof(TargetText));
    [ObservableProperty] private int _lessonsTotal;
    [ObservableProperty] private int _lessonsDone;
    /// <summary>How long the course says it takes (hours), 0 = unknown.</summary>
    [ObservableProperty] private double _hoursEstimate;
    [ObservableProperty] private string _color = "sky";
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private bool _isFavorite;
    // The certificate
    [ObservableProperty] private DateTime? _certificateDate;
    [ObservableProperty][property: Encrypted] private string _certificateUrl = "";
    [ObservableProperty][property: Encrypted] private string _credentialId = "";
    /// <summary>The certificate's file in the File vault.</summary>
    [ObservableProperty] private int? _certificateFileId;
    /// <summary>Links as JSON (<see cref="CourseLink"/>).</summary>
    [ObservableProperty][property: Encrypted] private string _linksJson = "";

    /// <summary>Minutes studied (sum of the sessions, filled by the page).</summary>
    [ObservableProperty][property: NotMapped] private int _studiedMinutes;

    [NotMapped] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "Untitled course" : Title;
    [NotMapped] public double Progress => Status == CourseStatus.Done ? 1 : LessonsTotal > 0 ? Math.Clamp((double)LessonsDone / LessonsTotal, 0, 1)
        : HoursEstimate > 0 ? Math.Clamp(StudiedMinutes / 60.0 / HoursEstimate, 0, 1) : 0;
    [NotMapped] public string ProgressText => Status == CourseStatus.Done ? "Finished" : LessonsTotal > 0 ? $"{LessonsDone} of {LessonsTotal} lessons"
        : HoursEstimate > 0 ? $"{Core.Format.Hours(StudiedMinutes)} of {HoursEstimate:0.#} h" : StudiedMinutes > 0 ? Core.Format.Hours(StudiedMinutes) + " studied" : "Not started";
    [NotMapped] public string StatusText => StatusName(Status);
    [NotMapped] public bool HasCertificate => CertificateDate != null || CertificateUrl.Length > 0 || CertificateFileId != null || CredentialId.Length > 0;
    [NotMapped] public string StudiedText => StudiedMinutes > 0 ? Core.Format.Hours(StudiedMinutes) : "";
    [NotMapped] public string Subtitle => string.Join(" · ", new[] { Provider, Skill }.Where(s => !string.IsNullOrWhiteSpace(s)));
    [NotMapped] public bool IsActive => Status == CourseStatus.Active;

    public static string StatusName(CourseStatus s) => s switch
    {
        CourseStatus.Active => "Studying",
        CourseStatus.Paused => "Paused",
        CourseStatus.Done => "Completed",
        CourseStatus.Dropped => "Dropped",
        _ => "Planned"
    };

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnStatusChanged(CourseStatus value) { RaiseProgress(); OnPropertyChanged(nameof(StatusText)); OnPropertyChanged(nameof(IsActive)); }
    partial void OnLessonsTotalChanged(int value) => RaiseProgress();
    partial void OnLessonsDoneChanged(int value) => RaiseProgress();
    partial void OnHoursEstimateChanged(double value) => RaiseProgress();
    partial void OnStudiedMinutesChanged(int value) { RaiseProgress(); OnPropertyChanged(nameof(StudiedText)); }
    partial void OnCertificateDateChanged(DateTime? value) => OnPropertyChanged(nameof(HasCertificate));
    partial void OnCertificateUrlChanged(string value) => OnPropertyChanged(nameof(HasCertificate));
    partial void OnCertificateFileIdChanged(int? value) => OnPropertyChanged(nameof(HasCertificate));
    partial void OnCredentialIdChanged(string value) => OnPropertyChanged(nameof(HasCertificate));
    partial void OnProviderChanged(string value) => OnPropertyChanged(nameof(Subtitle));
    partial void OnSkillChanged(string value) => OnPropertyChanged(nameof(Subtitle));

    private void RaiseProgress()
    {
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressText));
    }

    public List<CourseLink> Links()
    {
        if (string.IsNullOrWhiteSpace(LinksJson)) return [];
        try { return JsonSerializer.Deserialize<List<CourseLink>>(LinksJson) ?? []; }
        catch (JsonException) { return []; }
    }

    public void SetLinks(IEnumerable<CourseLink> links) => LinksJson = JsonSerializer.Serialize(links.ToList());
}

/// <summary>Something a course is learnt with: a flashcard deck, a Library document, a YouTube video or playlist, a web page.</summary>
public sealed class CourseLink
{
    /// <summary>"deck", "doc", "video", "playlist", "url".</summary>
    public string Kind { get; set; } = "url";
    /// <summary>The deck / document id (deck and doc), 0 otherwise.</summary>
    public int TargetId { get; set; }
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>A playlist's videos (YouTube ids), in order, once imported into Videos.</summary>
    public List<string> VideoIds { get; set; } = [];
}

/// <summary>A stretch of study on a course.</summary>
public partial class StudySession : Entity
{
    [ObservableProperty] private int _courseId;
    [ObservableProperty] private DateTime _date = DateTime.Now;
    [ObservableProperty] private int _minutes;
    [ObservableProperty][property: Encrypted] private string _note = "";

    [NotMapped] public string DateText => Core.Format.DateAndTime(Date);
    [NotMapped] public string MinutesText => Core.Format.Hours(Minutes);
}
