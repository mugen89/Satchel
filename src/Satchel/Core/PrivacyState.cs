namespace Satchel.Core;

/// <summary>
/// Process-wide privacy switches: "show private items" and the tabs marked private. Every new database context takes a
/// snapshot of them (see <c>AppDbContext.ShowPrivate</c> and <c>AppDbContext.HiddenTabs</c>).
/// </summary>
public static class PrivacyState
{
    private static volatile bool _showPrivate;
    private static volatile HashSet<string> _privateTabs = new(StringComparer.OrdinalIgnoreCase);
    private static long _hiddenTabs;

    public static bool ShowPrivate
    {
        get => _showPrivate;
        set
        {
            _showPrivate = value;
            Recompute();
        }
    }

    /// <summary>Tabs marked private (Settings → Privacy), whether or not they're hidden right now.</summary>
    public static IReadOnlySet<string> PrivateTabs
    {
        get => _privateTabs;
        set
        {
            _privateTabs = new HashSet<string>(value, StringComparer.OrdinalIgnoreCase);
            Recompute();
        }
    }

    /// <summary>The private tabs hidden right now, a bit per tab (<see cref="TabBits"/>). 0 while private items are shown.</summary>
    public static long HiddenTabs => Interlocked.Read(ref _hiddenTabs);

    /// <summary>A private tab while private items are hidden: it's out of the sidebar, and its content is out of every list and search.</summary>
    public static bool IsTabHidden(string? key) => key != null && !_showPrivate && _privateTabs.Contains(key);

    public static bool IsTabPrivate(string? key) => key != null && _privateTabs.Contains(key);

    /// <summary>Parses the comma-separated keys kept in settings.</summary>
    public static HashSet<string> ParseTabs(string? keys) =>
        (keys ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static void Recompute()
    {
        long mask = 0;
        if (!_showPrivate)
            foreach (var key in _privateTabs) mask |= TabBits.Of(key);
        Interlocked.Exchange(ref _hiddenTabs, mask);
    }
}

/// <summary>
/// One bit per tab that keeps its own data. The database filters use them to leave a private tab's content out while
/// private items are hidden. The values are fixed: add new tabs at the end, never renumber.
/// </summary>
public static class TabBits
{
    public const long Notes = 1L << 0;
    public const long Tasks = 1L << 1;
    public const long Calendar = 1L << 2;
    public const long Projects = 1L << 3;
    public const long Vault = 1L << 4;
    public const long Contacts = 1L << 5;
    public const long Money = 1L << 6;
    public const long Bookmarks = 1L << 7;
    public const long Board = 1L << 8;
    public const long Sketch = 1L << 9;
    public const long Library = 1L << 10;
    public const long Sheets = 1L << 11;
    public const long Photos = 1L << 12;
    public const long Reading = 1L << 13;
    public const long Games = 1L << 14;
    public const long Watching = 1L << 15;
    public const long Collections = 1L << 16;
    public const long Videos = 1L << 17;
    public const long Music = 1L << 18;
    public const long Feeds = 1L << 19;
    public const long Flashcards = 1L << 20;
    public const long Clock = 1L << 21;
    // 1.4.2
    public const long Files = 1L << 22;
    public const long CV = 1L << 23;
    public const long Portfolio = 1L << 24;
    public const long Gamble = 1L << 25;
    // 1.4.4
    public const long Mail = 1L << 26;
    public const long Snippets = 1L << 27;
    public const long Recipes = 1L << 28;
    public const long Cheats = 1L << 29;
    public const long Bucket = 1L << 30;
    public const long Learning = 1L << 31;
    // 1.4.5
    public const long Health = 1L << 32;
    public const long Skills = 1L << 33;
    // 1.4.6
    public const long Stocks = 1L << 34;
    // 1.4.9
    public const long GitHub = 1L << 35;
    // 1.5.6
    public const long Worlds = 1L << 36;
    // 1.5.7
    public const long Pixels = 1L << 37;
    // 1.5.10
    public const long Software = 1L << 38;
    // 2.0.0
    public const long Invoices = 1L << 39;
    public const long Home = 1L << 40;
    public const long Meals = 1L << 41;
    public const long Tags = 1L << 42;
    public const long Habits = 1L << 43;
    public const long Meters = 1L << 44;
    public const long Licenses = 1L << 45;
    public const long Highlights = 1L << 46;
    public const long Travel = 1L << 47;

    /// <summary>The bit of a tab (0 for tabs without data of their own: Dashboard, Today, Insights, Settings).</summary>
    public static long Of(string key) => key switch
    {
        "Notes" => Notes,
        "Tasks" => Tasks,
        "Calendar" => Calendar,
        "Projects" => Projects,
        "Vault" => Vault,
        "Contacts" => Contacts,
        "Money" => Money,
        "Bookmarks" => Bookmarks,
        "Board" => Board,
        "Sketch" => Sketch,
        "Library" => Library,
        "Sheets" => Sheets,
        "Photos" => Photos,
        "Reading" => Reading,
        "Games" => Games,
        "Watching" => Watching,
        "Collections" => Collections,
        "Videos" => Videos,
        "Music" => Music,
        "Feeds" => Feeds,
        "Flashcards" => Flashcards,
        "Clock" => Clock,
        "Files" => Files,
        "CV" => CV,
        "Portfolio" => Portfolio,
        "Gamble" => Gamble,
        "Mail" => Mail,
        "Snippets" => Snippets,
        "Recipes" => Recipes,
        "Cheats" => Cheats,
        "Bucket" => Bucket,
        "Learning" => Learning,
        "Health" => Health,
        "Skills" => Skills,
        "Stocks" => Stocks,
        "GitHub" => GitHub,
        "Worlds" => Worlds,
        "Pixels" => Pixels,
        "Software" => Software,
        "Invoices" => Invoices,
        "HomeCar" => Home,
        "Meals" => Meals,
        "Tags" => Tags,
        "Habits" => Habits,
        "Meters" => Meters,
        "Licenses" => Licenses,
        "Highlights" => Highlights,
        "Travel" => Travel,
        _ => 0
    };
}
