using System.Text.Json.Serialization;

namespace Satchel.Core;

/// <summary>
/// 2.0.0: a thing pinned to the sidebar — its kind and its id, nothing more. The settings can be read before Satchel is
/// unlocked, so the title is never kept here: it comes from the database once Satchel is open.
/// </summary>
public sealed record SidebarPin(string Kind, int Id)
{
    public const string Note = "Note";
    public const string Board = "Board";
    public const string Sheet = "Sheet";
    public const string Playlist = "Playlist";
    public const string Project = "Project";
    public const string Cheat = "Cheat";
    /// <summary>2.0.0 (Tags across tabs): a tag's page. Its id is its <see cref="Models.TagInfo"/>'s: the name stays in the database.</summary>
    public const string Tag = "Tag";

    /// <summary>The kinds that can be pinned (the plan's: a note, a board, a sheet, a playlist, a project, a cheat sheet; and a tag).</summary>
    public static readonly string[] Kinds = [Note, Board, Sheet, Playlist, Project, Cheat, Tag];

    /// <summary>The tab that opens it.</summary>
    [JsonIgnore]
    public string Page => Kind switch
    {
        Note => "Notes",
        Board => "Board",
        Sheet => "Sheets",
        Playlist => "Music",
        Project => "Projects",
        Cheat => "Cheats",
        Tag => "Tags",
        _ => "",
    };

    /// <summary>What that tab opens it with (as search does).</summary>
    [JsonIgnore]
    public object Parameter => Kind == Playlist ? new Services.ItemRef(Id, 0) : Id;

    /// <summary>Its kind in words ("note", "spreadsheet"…).</summary>
    [JsonIgnore]
    public string KindText => Kind switch
    {
        Note => "note",
        Board => "board",
        Sheet => "spreadsheet",
        Playlist => "playlist",
        Project => "project",
        Cheat => "cheat sheet",
        Tag => "tag",
        _ => "item",
    };

    /// <summary>The icon when the item has none of its own.</summary>
    [JsonIgnore]
    public string Glyph => Kind switch
    {
        Note => Glyphs.Notes,
        Board => Glyphs.Tiles,
        Sheet => Glyphs.Sheet,
        Playlist => Glyphs.Music,
        Project => Glyphs.Projects,
        Cheat => Glyphs.CheatSheet,
        Tag => Glyphs.Tag,
        _ => Glyphs.Pin,
    };

    [JsonIgnore]
    public bool IsKnown => Kinds.Contains(Kind) && Id > 0;

    /// <summary>The pin for an item of a kind that can be pinned (saved already: it has an id), else null.</summary>
    public static SidebarPin? For(object? item) => item switch
    {
        Models.Note { Id: > 0 } n => new(Note, n.Id),
        Models.Board { Id: > 0 } b => new(Board, b.Id),
        Models.Spreadsheet { Id: > 0 } s => new(Sheet, s.Id),
        Models.MusicPlaylist { Id: > 0 } p => new(Playlist, p.Id),
        Models.Project { Id: > 0 } p => new(Project, p.Id),
        Models.CheatSheet { Id: > 0 } c => new(Cheat, c.Id),
        Models.TagInfo { Id: > 0 } t => new(Tag, t.Id),
        _ => null,
    };
}
