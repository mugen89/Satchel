using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.ViewModels;

/// <summary>2.0.0: the shape a widget's small preview takes in the gallery (Customize → Add widgets).</summary>
public enum WidgetSketch
{
    Rows, Checks, Progress, Picture, Quote, Figure, Line, Bars, Ring, Calendar, Clock, Weather, Player, Input, Tiles, Board
}

/// <summary>
/// 2.0.0: what the gallery says about each widget — a line on what it shows and the shape of its preview — and which tab
/// it goes with, for grouping it like the sidebar.
/// </summary>
public static class WidgetGallery
{
    private static readonly Dictionary<string, (WidgetSketch Sketch, string Blurb)> Entries = new(StringComparer.Ordinal)
    {
        ["greeting"] = (WidgetSketch.Figure, "A hello with the time and the date, and news of an update"),
        ["agenda"] = (WidgetSketch.Rows, "What's coming up today and the next few days, from every tab"),
        ["tasks"] = (WidgetSketch.Checks, "Today's tasks to tick off, and a box to add one"),
        ["pinned"] = (WidgetSketch.Tiles, "The notes you've pinned, a click away"),
        ["quicknote"] = (WidgetSketch.Input, "Jot down a note without leaving the dashboard"),
        ["favorites"] = (WidgetSketch.Rows, "Your favourite logins, with their live 2FA codes"),
        ["security"] = (WidgetSketch.Ring, "Weak, reused and old passwords, and a score"),
        ["calendar"] = (WidgetSketch.Calendar, "This month, with the days that have something on"),
        ["stats"] = (WidgetSketch.Tiles, "Notes, tasks done, events and accounts, counted"),
        ["birthdays"] = (WidgetSketch.Rows, "Birthdays coming up, with the gift ideas waiting"),
        ["projects"] = (WidgetSketch.Progress, "Your active projects and how far along each is"),
        ["reading"] = (WidgetSketch.Picture, "The books you're reading and how far you've got"),
        ["videos"] = (WidgetSketch.Picture, "New videos from the channels you follow"),
        ["games"] = (WidgetSketch.Picture, "The games you're playing now"),
        ["weather"] = (WidgetSketch.Weather, "The weather where you are, and the next five days"),
        ["clocks"] = (WidgetSketch.Clock, "The time here and in the places you pick"),
        ["countdowns"] = (WidgetSketch.Figure, "The days left until the dates you count down to"),
        ["quote"] = (WidgetSketch.Quote, "A quote a day, to think about"),
        ["rediscover"] = (WidgetSketch.Quote, "An older note picked at random, to find again"),
        ["music"] = (WidgetSketch.Player, "What's playing, with play, pause and skip"),
        ["money"] = (WidgetSketch.Bars, "This month's spending, the budget, and what's due next"),
        ["mail"] = (WidgetSketch.Rows, "Unread mail across your accounts"),
        ["learning"] = (WidgetSketch.Progress, "This week's study, the streak, the courses under way"),
        ["expiring"] = (WidgetSketch.Rows, "Documents, cards and tokens that expire soon"),
        ["health"] = (WidgetSketch.Line, "Today's medicine, your weight, sleep and the next visit"),
        ["skills"] = (WidgetSketch.Progress, "Your top skills and how far each is to the next level"),
        ["stocks"] = (WidgetSketch.Line, "What your portfolio is worth and today's move"),
        ["subscriptions"] = (WidgetSketch.Ring, "What subscriptions cost a month and a year, by kind"),
        ["bills"] = (WidgetSketch.Bars, "Bills and instalments due this week or month — ✓ paid"),
        ["networth"] = (WidgetSketch.Line, "All you own minus what you owe, over six months"),
        ["goals"] = (WidgetSketch.Progress, "How far along each goal is, and put some aside"),
        ["budgets"] = (WidgetSketch.Progress, "Every monthly budget: how much of each is gone"),
        ["watching"] = (WidgetSketch.Checks, "The next episode of each show — ✓ when watched"),
        ["feeds"] = (WidgetSketch.Rows, "The newest posts and episodes from your feeds"),
        ["flashcards"] = (WidgetSketch.Figure, "Cards due today, deck by deck, with Study"),
        ["photo"] = (WidgetSketch.Picture, "A photo from this day years ago, or one of the day"),
        ["bookmarks"] = (WidgetSketch.Rows, "Your starred bookmarks, and what's waiting to be read"),
        ["recipe"] = (WidgetSketch.Picture, "Something to cook from your Recipe book"),
        ["snippets"] = (WidgetSketch.Rows, "The snippets and prompts you use most, with Copy"),
        ["bucket"] = (WidgetSketch.Checks, "How much of your bucket list is done, and what's next"),
        ["github"] = (WidgetSketch.Rows, "Your repositories and their newest releases"),
        ["ghfollow"] = (WidgetSketch.Rows, "Projects you follow on GitHub, news first"),
        ["spins"] = (WidgetSketch.Line, "Your Spin & Go bankrolls and the balance line"),
        ["invoices"] = (WidgetSketch.Rows, "Invoices still to pay, the overdue ones first"),
        ["timers"] = (WidgetSketch.Clock, "Start a timer in a click; the running ones count down"),
        ["boards"] = (WidgetSketch.Board, "Your boards in miniature, notes and strings"),
        ["year"] = (WidgetSketch.Progress, "How far through the year, month, week and day you are"),
        ["backup"] = (WidgetSketch.Ring, "The last backup, the data's size and the drive's room"),
        ["scripts"] = (WidgetSketch.Rows, "Run the scripts you pick, for the place you're at"),
        ["habits"] = (WidgetSketch.Checks, "Today's habits, ticked there, with their streaks"),
        ["meters"] = (WidgetSketch.Rows, "The meters to read, and this month's use and cost"),
        ["travel"] = (WidgetSketch.Picture, "The next trip: how soon, its picture, the packing"),
        ["licenses"] = (WidgetSketch.Rows, "Licences and keys that end, renew or wait to be redeemed"),
        ["home"] = (WidgetSketch.Rows, "Home and car jobs late or due soon, done from there"),
        ["meals"] = (WidgetSketch.Checks, "Today's and tomorrow's meals, ticked as cooked"),
        ["highlights"] = (WidgetSketch.Quote, "One of the day's highlights from what you read and keep"),
        ["recent"] = (WidgetSketch.Rows, "What you added and changed this week, in every tab"),
        ["audiobooks"] = (WidgetSketch.Player, "The audiobooks on the go — ▶ where you stopped"),
    };

    public static bool Has(string key) => Entries.ContainsKey(key);
    public static string Blurb(string key) => Entries.TryGetValue(key, out var e) ? e.Blurb : "";
    public static WidgetSketch Sketch(string key) => Entries.TryGetValue(key, out var e) ? e.Sketch : WidgetSketch.Rows;

    /// <summary>
    /// The tab a widget goes with in the gallery: its own tab, else the one closest to what it shows. None (the greeting,
    /// the weather…) = the top of the sidebar, shown first as "General".
    /// </summary>
    public static string? TabOf(WidgetViewModel w) => w.Tab ?? w.Key switch
    {
        "recent" => "Recent",
        _ => null
    };

    /// <summary>What the gallery calls the top of the sidebar (Dashboard, Today…), which isn't a group.</summary>
    public const string TopTitle = "General";
}

/// <summary>2.0.0: a group of widgets in the gallery, named like the sidebar's group its tabs are in.</summary>
public sealed partial class WidgetGroup : ObservableObject
{
    private readonly Action<WidgetGroup> _picked;

    public WidgetGroup(string name, IEnumerable<WidgetViewModel> items, Action<WidgetGroup> picked)
    {
        Name = name;
        Items = items.ToList();
        _picked = picked;
    }

    /// <summary>The sidebar group's name; "" for the top of the sidebar.</summary>
    public string Name { get; }
    public string Title => Name.Length == 0 ? WidgetGallery.TopTitle : Name;
    public IReadOnlyList<WidgetViewModel> Items { get; }
    public int Count => Items.Count;

    [ObservableProperty] private bool _isSelected;

    partial void OnIsSelectedChanged(bool value)
    {
        if (value) _picked(this);
    }
}
