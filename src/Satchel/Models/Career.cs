using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

// =====================================================================================================================
// CV builder
// =====================================================================================================================

/// <summary>
/// A CV. Its content (details, profile and sections) is one JSON document (<see cref="CvContent"/>), encrypted like the rest;
/// the look (template, colour, font) sits next to it.
/// </summary>
public partial class Resume : Entity
{
    /// <summary>Your name for this CV ("Developer, short"), not printed.</summary>
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty][property: Encrypted] private string _contentJson = "";
    [ObservableProperty][property: Encrypted] private byte[]? _photo;
    /// <summary>"modern", "classic", "compact" or "minimal".</summary>
    [ObservableProperty] private string _template = "modern";
    /// <summary>A palette key (teal, blue…): headings, lines and the sidebar.</summary>
    [ObservableProperty] private string _accent = "teal";
    /// <summary>"sans" or "serif".</summary>
    [ObservableProperty] private string _font = "sans";
    /// <summary>"A4" or "Letter".</summary>
    [ObservableProperty] private string _paper = "A4";
    [ObservableProperty] private bool _showPhoto = true;
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private DateTime? _exportedAt;

    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "Untitled CV" : Name;
    [NotMapped] public bool HasPhoto => Photo is { Length: > 0 };

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnPhotoChanged(byte[]? value) => OnPropertyChanged(nameof(HasPhoto));
}

public enum CvSectionKind
{
    Experience = 0,
    Education = 1,
    Skills = 2,
    Languages = 3,
    Projects = 4,
    Certificates = 5,
    Courses = 6,
    Awards = 7,
    Volunteering = 8,
    Interests = 9,
    References = 10,
    Custom = 11
}

/// <summary>Everything written on a CV. Serialized as is; the editor binds to it directly.</summary>
public sealed partial class CvContent : ObservableObject
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public CvPerson Person { get; set; } = new();
    [ObservableProperty] private string _summaryTitle = "Profile";
    [ObservableProperty] private string _summary = "";
    public ObservableCollection<CvSection> Sections { get; set; } = [];

    public static CvContent Parse(string? json)
    {
        CvContent c;
        if (string.IsNullOrWhiteSpace(json)) c = new CvContent();
        else
        {
            try { c = JsonSerializer.Deserialize<CvContent>(json, Json) ?? new CvContent(); }
            catch (JsonException) { c = new CvContent(); }
        }
        foreach (var s in c.Sections) s.Attach();
        return c;
    }

    public string Serialize() => JsonSerializer.Serialize(this, Json);

    public CvContent Clone() => Parse(Serialize());

    /// <summary>A new CV: the sections most people need, in the usual order.</summary>
    public static CvContent Starter(CvPerson? person = null)
    {
        var c = new CvContent();
        if (person != null) c.Person = person.Clone();
        foreach (var kind in new[] { CvSectionKind.Experience, CvSectionKind.Education, CvSectionKind.Skills, CvSectionKind.Languages })
            c.Sections.Add(CvSection.Create(kind));
        return c;
    }
}

public sealed partial class CvPerson : ObservableObject
{
    [ObservableProperty] private string _fullName = "";
    /// <summary>What you do, under the name: "Software developer".</summary>
    [ObservableProperty] private string _headline = "";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _phone = "";
    [ObservableProperty] private string _location = "";
    [ObservableProperty] private string _website = "";
    [ObservableProperty] private string _linkedIn = "";
    [ObservableProperty] private string _gitHub = "";
    /// <summary>One more line of details: "Driving licence B · Born 1990".</summary>
    [ObservableProperty] private string _extra = "";

    public CvPerson Clone() => (CvPerson)MemberwiseClone();
}

public sealed partial class CvSection : ObservableObject
{
    [ObservableProperty] private CvSectionKind _kind;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private bool _isVisible = true;
    /// <summary>Open in the editor (kept so the editor comes back the way you left it).</summary>
    [ObservableProperty] private bool _isExpanded = true;
    public ObservableCollection<CvEntry> Entries { get; set; } = [];

    [JsonIgnore] public string Glyph => CvSections.Glyph(Kind);
    [JsonIgnore] public string KindName => CvSections.Name(Kind);
    [JsonIgnore] public string AddText => CvSections.AddText(Kind);
    [JsonIgnore] public bool HasLevels => Kind is CvSectionKind.Skills or CvSectionKind.Languages;
    [JsonIgnore] public bool IsSimple => Kind is CvSectionKind.Interests;
    [JsonIgnore] public bool IsLanguages => Kind == CvSectionKind.Languages;
    [JsonIgnore] public bool IsSkills => Kind == CvSectionKind.Skills;
    /// <summary>Kinds with an organisation, dates and a description.</summary>
    [JsonIgnore] public bool HasDetails => Kind is not (CvSectionKind.Skills or CvSectionKind.Languages or CvSectionKind.Interests);

    partial void OnKindChanged(CvSectionKind value)
    {
        Attach();
        OnPropertyChanged(nameof(Glyph));
        OnPropertyChanged(nameof(KindName));
        OnPropertyChanged(nameof(HasLevels));
        OnPropertyChanged(nameof(HasDetails));
    }

    public static CvSection Create(CvSectionKind kind) => new() { Kind = kind, Title = CvSections.Name(kind) };

    /// <summary>Tells the entries which kind of section they're in (for the editor's hints).</summary>
    public void Attach()
    {
        foreach (var e in Entries) e.SectionKind = Kind;
    }
}

public sealed partial class CvEntry : ObservableObject
{
    /// <summary>The role, degree, skill, language, project, certificate…</summary>
    [ObservableProperty] private string _title = "";
    /// <summary>The company, school, issuer or client.</summary>
    [ObservableProperty] private string _org = "";
    [ObservableProperty] private string _location = "";
    /// <summary>Dates as written ("Mar 2021", "2019").</summary>
    [ObservableProperty] private string _start = "";
    [ObservableProperty] private string _end = "";
    /// <summary>Still going: printed as "Present".</summary>
    [ObservableProperty] private bool _current;
    /// <summary>Lines starting with "-" or "•" become bullet points.</summary>
    [ObservableProperty] private string _description = "";
    /// <summary>Skills: 0 (none shown) to 5. Languages use <see cref="LevelText"/>.</summary>
    [ObservableProperty] private int _level;
    [ObservableProperty] private string _levelText = "";
    [ObservableProperty] private string _link = "";
    [ObservableProperty] private bool _isVisible = true;
    [ObservableProperty] private bool _isExpanded = true;

    [JsonIgnore] public string Heading => Title.Length > 0 ? Title : Org.Length > 0 ? Org : "New entry";
    [JsonIgnore] public string DatesText => CvSections.Dates(Start, End, Current);

    private CvSectionKind _sectionKind;

    /// <summary>The kind of section it's in (set by the section; the editor's hints follow it).</summary>
    [JsonIgnore] public CvSectionKind SectionKind
    {
        get => _sectionKind;
        set
        {
            if (_sectionKind == value) return;
            _sectionKind = value;
            OnPropertyChanged(nameof(SectionKind));
            foreach (var n in new[] { nameof(TitleHint), nameof(OrgHint), nameof(ShowLocation), nameof(ShowEnd), nameof(ShowLink), nameof(StartHint), nameof(DescriptionHint) })
                OnPropertyChanged(n);
        }
    }

    [JsonIgnore] public string TitleHint => SectionKind switch
    {
        CvSectionKind.Experience => "Job title",
        CvSectionKind.Education => "Degree, course or certificate",
        CvSectionKind.Projects => "Project",
        CvSectionKind.Certificates => "Certificate",
        CvSectionKind.Courses => "Course",
        CvSectionKind.Awards => "Award",
        CvSectionKind.Volunteering => "Role",
        CvSectionKind.References => "Name",
        CvSectionKind.Skills => "Skill",
        CvSectionKind.Languages => "Language",
        CvSectionKind.Interests => "Interest",
        _ => "Title"
    };

    [JsonIgnore] public string OrgHint => SectionKind switch
    {
        CvSectionKind.Experience => "Company",
        CvSectionKind.Education => "School or university",
        CvSectionKind.Projects => "Client, team or company",
        CvSectionKind.Certificates => "Issued by",
        CvSectionKind.Courses => "Provider",
        CvSectionKind.Awards => "Given by",
        CvSectionKind.Volunteering => "Organisation",
        CvSectionKind.References => "Position and company",
        _ => "Where"
    };

    [JsonIgnore] public bool ShowLocation => SectionKind is CvSectionKind.Experience or CvSectionKind.Education or CvSectionKind.Volunteering;
    [JsonIgnore] public bool ShowEnd => SectionKind is CvSectionKind.Experience or CvSectionKind.Education or CvSectionKind.Projects or CvSectionKind.Volunteering or CvSectionKind.Custom;
    [JsonIgnore] public bool ShowLink => SectionKind is CvSectionKind.Projects or CvSectionKind.Certificates or CvSectionKind.Custom or CvSectionKind.Courses;
    [JsonIgnore] public string StartHint => ShowEnd ? "From (Mar 2021)" : "Date";

    [JsonIgnore] public string DescriptionHint => SectionKind switch
    {
        CvSectionKind.Experience => "What you did and achieved. Start lines with “-” for bullet points.",
        CvSectionKind.References => "Phone, email — or “Available on request”",
        _ => "Details (optional). Lines starting with “-” become bullet points."
    };

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(Heading));
    partial void OnOrgChanged(string value) => OnPropertyChanged(nameof(Heading));
    partial void OnStartChanged(string value) => OnPropertyChanged(nameof(DatesText));
    partial void OnEndChanged(string value) => OnPropertyChanged(nameof(DatesText));
    partial void OnCurrentChanged(bool value) => OnPropertyChanged(nameof(DatesText));

    public CvEntry Clone()
    {
        var c = (CvEntry)MemberwiseClone();
        return c;
    }
}

public static class CvSections
{
    public static IReadOnlyList<CvSectionKind> All { get; } = Enum.GetValues<CvSectionKind>();

    public static string Name(CvSectionKind kind) => kind switch
    {
        CvSectionKind.Experience => "Experience",
        CvSectionKind.Education => "Education",
        CvSectionKind.Skills => "Skills",
        CvSectionKind.Languages => "Languages",
        CvSectionKind.Projects => "Projects",
        CvSectionKind.Certificates => "Certificates",
        CvSectionKind.Courses => "Courses",
        CvSectionKind.Awards => "Awards",
        CvSectionKind.Volunteering => "Volunteering",
        CvSectionKind.Interests => "Interests",
        CvSectionKind.References => "References",
        _ => "More"
    };

    public static string Glyph(CvSectionKind kind) => kind switch
    {
        CvSectionKind.Experience => Glyphs.Work,
        CvSectionKind.Education => Glyphs.Education,
        CvSectionKind.Skills => Glyphs.Lightning,
        CvSectionKind.Languages => Glyphs.Globe,
        CvSectionKind.Projects => Glyphs.Projects,
        CvSectionKind.Certificates => Glyphs.Completed,
        CvSectionKind.Courses => Glyphs.Book,
        CvSectionKind.Awards => Glyphs.StarFilled,
        CvSectionKind.Volunteering => Glyphs.Heart,
        CvSectionKind.Interests => Glyphs.Lightbulb,
        CvSectionKind.References => Glyphs.People,
        _ => Glyphs.List
    };

    public static string AddText(CvSectionKind kind) => kind switch
    {
        CvSectionKind.Experience => "Add a job",
        CvSectionKind.Education => "Add a school or degree",
        CvSectionKind.Skills => "Add a skill",
        CvSectionKind.Languages => "Add a language",
        CvSectionKind.Projects => "Add a project",
        CvSectionKind.Certificates => "Add a certificate",
        CvSectionKind.Courses => "Add a course",
        CvSectionKind.Awards => "Add an award",
        CvSectionKind.Volunteering => "Add a role",
        CvSectionKind.Interests => "Add an interest",
        CvSectionKind.References => "Add a reference",
        _ => "Add an item"
    };

    /// <summary>"Mar 2021 – Present", "2019 – 2021", "2020".</summary>
    public static string Dates(string start, string end, bool current)
    {
        start = start.Trim();
        end = current ? "Present" : end.Trim();
        if (start.Length > 0 && end.Length > 0) return start == end ? start : $"{start} – {end}";
        return start.Length > 0 ? start : end;
    }

    /// <summary>Language levels, from the most to the least fluent (CEFR).</summary>
    public static IReadOnlyList<string> LanguageLevels { get; } = ["Native", "Fluent (C2)", "Advanced (C1)", "Upper intermediate (B2)", "Intermediate (B1)", "Elementary (A2)", "Beginner (A1)"];
}

// =====================================================================================================================
// Portfolio
// =====================================================================================================================

public enum PortfolioStatus
{
    Published = 0,
    Draft = 1,
    Archived = 2
}

/// <summary>A link on a portfolio piece: the live site, the code, a case study.</summary>
public sealed class PortfolioLink
{
    public string Label { get; set; } = "";
    public string Url { get; set; } = "";

    /// <summary>What a link button says: its label, or the address without "https://".</summary>
    [JsonIgnore] public string Text => Label.Trim().Length > 0 ? Label.Trim() : Url.Trim().Replace("https://", "").Replace("http://", "").TrimEnd('/');

    public static List<PortfolioLink> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<PortfolioLink>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    public static string Serialize(IEnumerable<PortfolioLink> links) => JsonSerializer.Serialize(links.Where(l => l.Url.Trim().Length > 0).ToList());
}

/// <summary>A piece of work to show: a site, an app, a design, photos, writing. Its pictures are <see cref="PortfolioImage"/> rows.</summary>
public partial class PortfolioItem : Entity
{
    [ObservableProperty][property: Encrypted] private string _title = "";
    /// <summary>Your role or a one-line pitch, shown under the title.</summary>
    [ObservableProperty][property: Encrypted] private string _subtitle = "";
    [ObservableProperty][property: Encrypted] private string _client = "";
    [ObservableProperty][property: Encrypted] private string _category = "";
    /// <summary>The story of the work, in Markdown.</summary>
    [ObservableProperty][property: Encrypted] private string _description = "";
    /// <summary>Tools and skills, comma separated.</summary>
    [ObservableProperty][property: Encrypted] private string _skills = "";
    [ObservableProperty][property: Encrypted] private string _linksJson = "";
    [ObservableProperty] private DateTime? _startDate;
    [ObservableProperty] private DateTime? _endDate;
    [ObservableProperty] private PortfolioStatus _status;
    [ObservableProperty] private bool _isFeatured;
    /// <summary>The picture shown on its card (one of its images).</summary>
    [ObservableProperty] private int? _coverId;
    /// <summary>The project in the Projects tab it came from, if any.</summary>
    [ObservableProperty] private int? _projectId;
    [ObservableProperty] private string _color = "teal";
    [ObservableProperty] private double _sortOrder;

    [ObservableProperty][property: NotMapped] private byte[]? _coverThumb;
    [ObservableProperty][property: NotMapped] private int _imageCount;

    [NotMapped] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "Untitled work" : Title;
    [NotMapped] public IReadOnlyList<string> SkillList => Note.SplitTags(Skills);
    [NotMapped] public bool HasSkills => SkillList.Count > 0;
    [NotMapped] public bool HasCover => CoverThumb is { Length: > 0 };
    [NotMapped] public bool IsDraft => Status == PortfolioStatus.Draft;
    [NotMapped] public bool IsArchived => Status == PortfolioStatus.Archived;
    [NotMapped] public string YearText => (EndDate ?? StartDate) is { } d ? d.Year.ToString() : "";
    [NotMapped] public string MetaText => string.Join(" · ", new[] { Category, YearText }.Where(s => !string.IsNullOrWhiteSpace(s)));
    [NotMapped] public List<PortfolioLink> Links => PortfolioLink.Parse(LinksJson);

    [NotMapped] public string DatesText
    {
        get
        {
            static string M(DateTime d) => d.ToString("MMM yyyy", System.Globalization.CultureInfo.CurrentCulture);
            return (StartDate, EndDate) switch
            {
                ({ } s, { } e) when s.Year == e.Year && s.Month == e.Month => M(s),
                ({ } s, { } e) => $"{M(s)} – {M(e)}",
                ({ } s, null) => $"Since {M(s)}",
                (null, { } e) => M(e),
                _ => ""
            };
        }
    }

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnSkillsChanged(string value)
    {
        OnPropertyChanged(nameof(SkillList));
        OnPropertyChanged(nameof(HasSkills));
    }
    partial void OnCoverThumbChanged(byte[]? value) => OnPropertyChanged(nameof(HasCover));
    partial void OnStatusChanged(PortfolioStatus value)
    {
        OnPropertyChanged(nameof(IsDraft));
        OnPropertyChanged(nameof(IsArchived));
    }
    partial void OnCategoryChanged(string value) => OnPropertyChanged(nameof(MetaText));
    partial void OnStartDateChanged(DateTime? value) { OnPropertyChanged(nameof(YearText)); OnPropertyChanged(nameof(MetaText)); OnPropertyChanged(nameof(DatesText)); }
    partial void OnEndDateChanged(DateTime? value) { OnPropertyChanged(nameof(YearText)); OnPropertyChanged(nameof(MetaText)); OnPropertyChanged(nameof(DatesText)); }
}

/// <summary>A picture of a portfolio piece: the full image (loaded when shown large) and a thumbnail.</summary>
public partial class PortfolioImage : Entity
{
    [ObservableProperty] private int _itemId;
    [ObservableProperty][property: Encrypted] private byte[]? _data;
    [ObservableProperty][property: Encrypted] private byte[]? _thumb;
    [ObservableProperty][property: Encrypted] private string _caption = "";
    [ObservableProperty] private int _width;
    [ObservableProperty] private int _height;
    [ObservableProperty] private double _sortOrder;

    [ObservableProperty][property: NotMapped] private bool _isCover;
}

/// <summary>Who the portfolio belongs to (kept encrypted in the database as one JSON value).</summary>
public sealed partial class PortfolioProfile : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _headline = "";
    [ObservableProperty] private string _bio = "";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _location = "";
    [ObservableProperty] private string _website = "";
    [ObservableProperty] private string _linkedIn = "";
    [ObservableProperty] private string _gitHub = "";
    [ObservableProperty] private string _photo = "";
    /// <summary>A palette key for the exported site.</summary>
    [ObservableProperty] private string _accent = "teal";
    /// <summary>The exported site's look: "light" or "dark".</summary>
    [ObservableProperty] private string _siteTheme = "light";

    [JsonIgnore] public byte[]? PhotoBytes
    {
        get
        {
            if (string.IsNullOrEmpty(Photo)) return null;
            try { return Convert.FromBase64String(Photo); } catch (FormatException) { return null; }
        }
        set => Photo = value is { Length: > 0 } ? Convert.ToBase64String(value) : "";
    }

    [JsonIgnore] public bool IsEmpty => string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(Headline) && string.IsNullOrWhiteSpace(Bio);

    partial void OnPhotoChanged(string value) => OnPropertyChanged(nameof(PhotoBytes));

    public static PortfolioProfile Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new PortfolioProfile();
        try { return JsonSerializer.Deserialize<PortfolioProfile>(json) ?? new PortfolioProfile(); }
        catch (JsonException) { return new PortfolioProfile(); }
    }

    public string Serialize() => JsonSerializer.Serialize(this);
}
