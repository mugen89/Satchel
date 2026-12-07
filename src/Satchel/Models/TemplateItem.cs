using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>
/// 2.0.0: a template of your own — a note, a project or a board to make again ("Save as a template"). What it makes is kept
/// as JSON (<see cref="TemplateNote"/>, <see cref="TemplateProject"/> or <see cref="TemplateBoard"/>), encrypted. The
/// ready-made ones live in code (<see cref="Services.TemplateService"/>).
/// </summary>
public partial class TemplateItem : Entity
{
    /// <summary>"note", "project" or "board".</summary>
    [ObservableProperty] private string _kind = "";
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>What it makes, as JSON.</summary>
    [ObservableProperty][property: Encrypted] private string _body = "";
    /// <summary>A line about what's in it: "Checklist · Before you go…", "5 milestones, 8 tasks".</summary>
    [ObservableProperty][property: Encrypted] private string _summary = "";
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private int _useCount;
    [ObservableProperty] private DateTime? _lastUsedAt;
}

/// <summary>A note to make: its type, title and content as the editor keeps it — or, for the ready-made ones, <see cref="Markup"/>.</summary>
public sealed class TemplateNote
{
    public NoteType Type { get; set; }
    public string Title { get; set; } = "";
    /// <summary>As the note keeps it (rich text, a checklist's items, code).</summary>
    public string Content { get; set; } = "";
    /// <summary>
    /// Ready-made: a few lines to build it from — "# " a heading, "- " a bullet (in a checklist "- [ ] " an item, indented by
    /// two spaces under the one above), anything else a paragraph.
    /// </summary>
    public string Markup { get; set; } = "";
    public string Tags { get; set; } = "";
    public string Color { get; set; } = "default";
    public string? Language { get; set; }
}

/// <summary>A project to make, with its milestones, tasks, notes and board.</summary>
public sealed class TemplateProject
{
    public string Description { get; set; } = "";
    public string Tags { get; set; } = "";
    public string Color { get; set; } = "";
    public string Icon { get; set; } = "";
    public List<TemplateStep> Milestones { get; set; } = [];
    public List<TemplateTask> Tasks { get; set; } = [];
    public List<TemplateNote> Notes { get; set; } = [];
    public TemplateBoard? Board { get; set; }
}

/// <summary>A milestone: due this many days after the project starts (null: no date).</summary>
public sealed class TemplateStep
{
    public string Title { get; set; } = "";
    public int? Days { get; set; }
}

/// <summary>A task, due this many days after it's made (null: no date).</summary>
public sealed class TemplateTask
{
    public string Title { get; set; } = "";
    public string Notes { get; set; } = "";
    public TaskPriority Priority { get; set; }
    /// <summary>As the task keeps them (JSON), none ticked.</summary>
    public string Subtasks { get; set; } = "";
    public string Tags { get; set; } = "";
    public int? Days { get; set; }
}

/// <summary>A board: its look, its notes and the lines between them.</summary>
public sealed class TemplateBoard
{
    public string Background { get; set; } = "dots";
    public string Style { get; set; } = "";
    public List<TemplateSticky> Stickies { get; set; } = [];
    public List<TemplateLink> Links { get; set; } = [];
}

public sealed class TemplateSticky
{
    public StickyKind Kind { get; set; }
    public string Text { get; set; } = "";
    public string Content { get; set; } = "";
    public string Url { get; set; } = "";
    public string Caption { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string Color { get; set; } = "yellow";
    public string Pin { get; set; } = "";
    public double FontSize { get; set; }
    public double X { get; set; } = 80;
    public double Y { get; set; } = 80;
    public double Width { get; set; } = 220;
    public double Height { get; set; } = 200;
    public double Rotation { get; set; }
    public int ZIndex { get; set; }
}

/// <summary>A line between two of the board's notes (their places in <see cref="TemplateBoard.Stickies"/>).</summary>
public sealed class TemplateLink
{
    public int From { get; set; }
    public int To { get; set; }
    public string Color { get; set; } = "";
    public string Label { get; set; } = "";
    public bool Arrow { get; set; }
}
