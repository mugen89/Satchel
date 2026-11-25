namespace Satchel.Services;

/// <summary>
/// The tabs' own side panels (1.5.9) — Videos' sections, Notes' notebooks, Library's list…: which are folded to a slim rail
/// (each tab remembers its own, in <see cref="AppSettings.FoldedSidePanes"/>), and which tabs have one on screen right now
/// (the top bar shows its fold button only then, and Ctrl+Q does nothing on a tab without one).
/// </summary>
public sealed class SidePaneService
{
    private readonly SettingsService _settings;
    /// <summary>Side panels on screen, per tab (a tab can have several — or one hidden for a while, like Videos' while a video plays).</summary>
    private readonly Dictionary<string, int> _shown = new(StringComparer.OrdinalIgnoreCase);

    public SidePaneService(SettingsService settings)
    {
        _settings = settings;
        _settings.Changed += name =>
        {
            if (name == nameof(AppSettings.FoldedSidePanes)) Changed?.Invoke();
        };
    }

    /// <summary>A panel was folded or unfolded (any tab).</summary>
    public event Action? Changed;

    /// <summary>A tab's panel came on screen or left it.</summary>
    public event Action? ShownChanged;

    private HashSet<string> Folded =>
        _settings.Current.FoldedSidePanes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public bool IsFolded(string? key) => !string.IsNullOrEmpty(key) && Folded.Contains(key);

    public void SetFolded(string key, bool folded)
    {
        if (string.IsNullOrEmpty(key)) return;
        var set = Folded;
        if (folded ? set.Add(key) : set.Remove(key))
            _settings.Current.FoldedSidePanes = string.Join(",", set.Order(StringComparer.OrdinalIgnoreCase));
    }

    public void Toggle(string key) => SetFolded(key, !IsFolded(key));

    /// <summary>The tab has a side panel on screen (folded or not).</summary>
    public bool HasPane(string? key) => !string.IsNullOrEmpty(key) && _shown.TryGetValue(key, out var n) && n > 0;

    /// <summary>A panel tells it's on screen (true) or no longer (false) — always in pairs.</summary>
    public void Report(string key, bool shown)
    {
        if (string.IsNullOrEmpty(key)) return;
        int n = _shown.GetValueOrDefault(key) + (shown ? 1 : -1);
        if (n <= 0) _shown.Remove(key);
        else _shown[key] = n;
        ShownChanged?.Invoke();
    }
}
