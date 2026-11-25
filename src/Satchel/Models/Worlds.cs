using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

/// <summary>
/// A world for a game idea (1.5.6): its pages — characters, places, items, factions, creatures, lore, events, quests and a
/// game design document — link to each other with <c>[[</c> and with named relations ("apprentice of", "lives in").
/// </summary>
public partial class World : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>The game in a sentence.</summary>
    [ObservableProperty][property: Encrypted] private string _pitch = "";
    [ObservableProperty][property: Encrypted] private string _genre = "";
    /// <summary>A picture for its card (shrunk to 800 px).</summary>
    [ObservableProperty][property: Encrypted] private byte[]? _cover;
    [ObservableProperty] private string _color = "teal";
    [ObservableProperty] private string _icon = Glyphs.World;
    [ObservableProperty] private double _sortOrder;
    /// <summary>The Library document it was last exported to (exporting again updates it).</summary>
    [ObservableProperty] private int? _exportDocId;

    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "Untitled world" : Name;
    [NotMapped] public bool HasCover => Cover is { Length: > 0 };

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnCoverChanged(byte[]? value) => OnPropertyChanged(nameof(HasCover));
}

/// <summary>What a world page is about. Stored as a number — append only.</summary>
public enum WorldPageKind
{
    Design = 0,
    Character = 1,
    Place = 2,
    Item = 3,
    Faction = 4,
    Creature = 5,
    Lore = 6,
    Event = 7,
    Quest = 8,
    Note = 9
}

/// <summary>A kind of page: its names, look and the details it asks for.</summary>
public sealed record WorldKind(WorldPageKind Kind, string Name, string Plural, string Glyph, string Color, string[] Fields, string Hint);

public static class WorldKinds
{
    public static readonly IReadOnlyList<WorldKind> All =
    [
        new(WorldPageKind.Character, "Character", "Characters", Glyphs.Contact, "sky",
            ["Role", "Species", "Age", "Goal", "Flaw", "Look"], "Who they are, what they want, what stands in their way"),
        new(WorldPageKind.Place, "Place", "Places", Glyphs.MapPin, "green",
            ["Type", "Located in", "Climate", "Who lives there", "Known for"], "Towns, regions, dungeons, levels"),
        new(WorldPageKind.Item, "Item", "Items", Glyphs.Diamond, "amber",
            ["Type", "Rarity", "Effect", "Found at", "Owner"], "Weapons, tools, artefacts, keys"),
        new(WorldPageKind.Faction, "Faction", "Factions", Glyphs.Shield, "red",
            ["Leader", "Goal", "Base", "Allies", "Rivals"], "Guilds, kingdoms, crews, cults"),
        new(WorldPageKind.Creature, "Creature", "Creatures", Glyphs.Bug, "lime",
            ["Habitat", "Danger", "Abilities", "Weakness", "Behaviour"], "Beasts, monsters, spirits"),
        new(WorldPageKind.Lore, "Lore", "Lore", Glyphs.Book, "brown",
            ["Era", "Kind", "Known by", "True or myth?"], "History, myths, magic, religion"),
        new(WorldPageKind.Event, "Event", "Events", Glyphs.Calendar, "cyan",
            ["When", "Where", "Who", "Outcome"], "Wars, disasters, turning points"),
        new(WorldPageKind.Quest, "Quest", "Quests", Glyphs.Flag, "orange",
            ["Given by", "Goal", "Reward", "Where"], "Missions, chapters, objectives"),
        new(WorldPageKind.Note, "Note", "Notes", Glyphs.Lightbulb, "teal",
            [], "Anything else: ideas, mechanics, questions"),
        new(WorldPageKind.Design, "Design document", "Design document", Glyphs.Document, "slate",
            [], "The game design document"),
    ];

    public static WorldKind Of(WorldPageKind kind) => All.FirstOrDefault(k => k.Kind == kind) ?? All[^2];

    /// <summary>Relations offered when linking two pages (any text works).</summary>
    public static readonly string[] RelationNames =
    [
        "friend of", "rival of", "family of", "in love with", "mentor of", "apprentice of", "serves", "leads", "member of",
        "lives in", "found in", "guards", "owns", "made", "wants", "fears", "hunts", "part of", "happens in", "caused", "ends"
    ];
}

/// <summary>A page of a world: a character, a place, an item… or the game design document.</summary>
public partial class WorldPage : Entity
{
    [ObservableProperty] private int _worldId;
    [ObservableProperty] private WorldPageKind _kind = WorldPageKind.Character;
    [ObservableProperty][property: Encrypted] private string _title = "";
    /// <summary>One line under the title.</summary>
    [ObservableProperty][property: Encrypted] private string _summary = "";
    /// <summary>Rich text (the editor's format), so [[links]] work as in notes.</summary>
    [ObservableProperty][property: Encrypted] private string _content = "";
    /// <summary>The text of <see cref="Content"/>, for search and previews.</summary>
    [ObservableProperty][property: Encrypted] private string _text = "";
    /// <summary>The kind's details ({"Role": "Hero", …}).</summary>
    [ObservableProperty][property: Encrypted] private string _fieldsJson = "";
    [ObservableProperty][property: Encrypted] private string _tags = "";
    /// <summary>A portrait or a picture (shrunk to 800 px) — read when the page opens.</summary>
    [ObservableProperty][property: Encrypted] private byte[]? _picture;
    /// <summary>The picture small (240 px), for the cards.</summary>
    [ObservableProperty][property: Encrypted] private byte[]? _thumb;
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public WorldKind Info => WorldKinds.Of(Kind);
    [NotMapped] public string KindName => Info.Name;
    [NotMapped] public string Glyph => Info.Glyph;
    [NotMapped] public string Color => Info.Color;
    [NotMapped] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "Untitled " + Info.Name.ToLowerInvariant() : Title;
    [NotMapped] public bool HasPicture => Picture is { Length: > 0 } || Thumb is { Length: > 0 };
    /// <summary>The card's picture: the small one, else the big one.</summary>
    [NotMapped] public byte[]? CardPicture => Thumb is { Length: > 0 } ? Thumb : Picture;
    [NotMapped] public bool IsDesign => Kind == WorldPageKind.Design;

    /// <summary>The details that are filled in, "Role: Hero · Age: 17", for the card.</summary>
    [NotMapped]
    public string FieldsLine
    {
        get
        {
            var values = Fields;
            return string.Join(" · ", Info.Fields.Where(f => values.TryGetValue(f, out var v) && !string.IsNullOrWhiteSpace(v)).Take(3)
                .Select(f => $"{f}: {values[f].Trim()}"));
        }
    }

    [NotMapped]
    public Dictionary<string, string> Fields
    {
        get
        {
            if (string.IsNullOrWhiteSpace(FieldsJson)) return new(StringComparer.OrdinalIgnoreCase);
            try { return JsonSerializer.Deserialize<Dictionary<string, string>>(FieldsJson) is { } d ? new(d, StringComparer.OrdinalIgnoreCase) : new(StringComparer.OrdinalIgnoreCase); }
            catch (JsonException) { return new(StringComparer.OrdinalIgnoreCase); }
        }
    }

    public void SetField(string name, string value)
    {
        var values = Fields;
        if (string.IsNullOrWhiteSpace(value)) values.Remove(name);
        else values[name] = value;
        FieldsJson = values.Count == 0 ? "" : JsonSerializer.Serialize(values);
    }

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnPictureChanged(byte[]? value)
    {
        OnPropertyChanged(nameof(HasPicture));
        OnPropertyChanged(nameof(CardPicture));
    }

    partial void OnThumbChanged(byte[]? value)
    {
        OnPropertyChanged(nameof(HasPicture));
        OnPropertyChanged(nameof(CardPicture));
    }
    partial void OnFieldsJsonChanged(string value) => OnPropertyChanged(nameof(FieldsLine));
    partial void OnKindChanged(WorldPageKind value)
    {
        OnPropertyChanged(nameof(Info));
        OnPropertyChanged(nameof(KindName));
        OnPropertyChanged(nameof(Glyph));
        OnPropertyChanged(nameof(Color));
        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(IsDesign));
        OnPropertyChanged(nameof(FieldsLine));
    }
}

/// <summary>A named relation between two pages of a world ("Wren — apprentice of → Old Tamsin").</summary>
public partial class WorldRelation : Entity
{
    [ObservableProperty] private int _worldId;
    [ObservableProperty] private int _fromId;
    [ObservableProperty] private int _toId;
    [ObservableProperty][property: Encrypted] private string _label = "";
}
