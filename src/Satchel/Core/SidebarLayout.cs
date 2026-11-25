using System.Text.Json;

namespace Satchel.Core;

/// <summary>
/// Your own sidebar groups: their names and order, and which tab sits in which group. Tabs you haven't moved stay in their
/// built-in group ("Organize", "Keep"…); "" is the top of the sidebar, above every group (Dashboard, Today). Kept in
/// settings as JSON; empty = the built-in groups.
/// </summary>
public sealed class SidebarLayout
{
    public static readonly IReadOnlyList<string> DefaultGroups = ["Organize", "Keep", "Create", "Track", "Media", "Tools"];

    public List<string> Groups { get; set; } = [];
    public Dictionary<string, string> Tabs { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>A group's icon and colour (1.4.5), by group name.</summary>
    public Dictionary<string, GroupLook> Looks { get; set; } = new(StringComparer.CurrentCultureIgnoreCase);

    public bool IsDefault => Tabs.Count == 0 && Looks.Count == 0 && Groups.SequenceEqual(DefaultGroups);

    public GroupLook? LookOf(string group) => Looks.TryGetValue(group, out var look) && (look.Icon.Length > 0 || look.Color.Length > 0) ? look : null;

    public static SidebarLayout Parse(string? json)
    {
        SidebarLayout? layout = null;
        if (!string.IsNullOrWhiteSpace(json))
        {
            try { layout = JsonSerializer.Deserialize<SidebarLayout>(json); }
            catch (JsonException) { }
        }
        layout ??= new SidebarLayout();
        layout.Tabs = new Dictionary<string, string>(layout.Tabs ?? [], StringComparer.OrdinalIgnoreCase);
        layout.Looks = new Dictionary<string, GroupLook>(layout.Looks ?? [], StringComparer.CurrentCultureIgnoreCase);
        layout.Groups = (layout.Groups ?? []).Where(g => !string.IsNullOrWhiteSpace(g)).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (layout.Groups.Count == 0 && layout.Tabs.Count == 0) layout.Groups = [.. DefaultGroups];
        return layout;
    }

    public string Serialize() => IsDefault ? "" : JsonSerializer.Serialize(this);

    /// <summary>The group a tab is in: the one you gave it, else its built-in one.</summary>
    public string GroupOf(string key, string builtIn) => Tabs.TryGetValue(key, out var g) ? g : builtIn;

    /// <summary>The order groups appear in: yours first, then any built-in group that still has tabs and isn't in your list.</summary>
    public int Rank(string group)
    {
        if (group.Length == 0) return -1;
        int i = Groups.FindIndex(g => g.Equals(group, StringComparison.CurrentCultureIgnoreCase));
        if (i >= 0) return i;
        int d = DefaultGroups.ToList().IndexOf(group);
        return 1000 + (d >= 0 ? d : 100);
    }

    public void EnsureGroup(string group)
    {
        if (group.Length > 0 && !Groups.Any(g => g.Equals(group, StringComparison.CurrentCultureIgnoreCase))) Groups.Add(group);
    }
}

/// <summary>A sidebar group's icon (a glyph) and colour (a palette key); empty = none.</summary>
public sealed class GroupLook
{
    public string Icon { get; set; } = "";
    public string Color { get; set; } = "";
}
