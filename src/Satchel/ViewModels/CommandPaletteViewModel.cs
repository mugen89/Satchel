using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.ViewModels;

public sealed class PaletteItem
{
    public required string Title { get; init; }
    public string Subtitle { get; init; } = "";
    public required string Glyph { get; init; }
    public required string Kind { get; init; }
    public string? ColorKey { get; init; }
    public required Func<Task> Run { get; init; }
    public string Keywords { get; init; } = "";
    /// <summary>The tab the command opens (commands for a hidden private tab are left out).</summary>
    public string? Page { get; init; }
    /// <summary>2.0.0: Shift+Enter — the tab (and what it opens) beside the open one; null: as with Enter.</summary>
    public Func<Task>? RunBeside { get; init; }
    public bool HasSubtitle => !string.IsNullOrWhiteSpace(Subtitle);
}

/// <summary>Ctrl+K: jump anywhere, run commands, search all content.</summary>
public sealed partial class CommandPaletteViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private readonly SearchService _search;
    private readonly SettingsService _settings;
    private readonly SessionService _session;
    private readonly BackupService _backups;
    private readonly ToastService _toasts;
    private readonly MainWindowViewModel _main;
    private readonly DialogService _dialogs;
    private readonly PrivacyService _privacy;
    private readonly MusicService _music;
    private readonly TimerService _timers;
    private readonly DashboardProfileService _dashboards;
    private readonly KeyBindingService _keys;
    private readonly List<PaletteItem> _commands;
    private List<SearchResult> _index = [];
    /// <summary>2.0.0: every tag, for "#car" (null until it's read).</summary>
    private TagIndex? _tags;

    public CommandPaletteViewModel(ShellViewModel shell, MainWindowViewModel main, SearchService search, SettingsService settings, SessionService session, BackupService backups,
        ToastService toasts, DialogService dialogs, PrivacyService privacy, MusicService music, TimerService timers, DashboardProfileService dashboards,
        KeyBindingService keys)
    {
        _dashboards = dashboards;
        _keys = keys;
        _main = main;
        _dialogs = dialogs;
        _privacy = privacy;
        _music = music;
        _timers = timers;
        _shell = shell;
        _search = search;
        _settings = settings;
        _session = session;
        _backups = backups;
        _toasts = toasts;
        _commands = BuildCommands();
        Refresh();
        _ = LoadIndexAsync();
        _ = LoadTagsAsync();
    }

    public ObservableCollection<PaletteItem> Results { get; } = [];
    public event Action? CloseRequested;

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private PaletteItem? _selected;
    [ObservableProperty] private bool _isIndexing = true;

    public bool IsEmpty => Results.Count == 0;
    public string Hint => IsIndexing ? "Unlocking your content for search…" : "Type to search everything in Satchel — or run a command";

    partial void OnQueryChanged(string value) => Refresh();

    private async Task LoadIndexAsync()
    {
        try
        {
            _index = await _search.BuildIndexAsync();
        }
        catch
        {
            _index = [];
        }
        IsIndexing = false;
        OnPropertyChanged(nameof(Hint));
        if (!string.IsNullOrWhiteSpace(Query)) Refresh();
    }

    private async Task LoadTagsAsync()
    {
        if (Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<TagService>(App.Services) is not { } tags) return;
        try
        {
            _tags = tags.Last ?? await tags.GetAsync();
        }
        catch (Exception ex)
        {
            App.Log("Tags for the palette", ex);
            return;
        }
        if (!string.IsNullOrWhiteSpace(Query)) Refresh();
    }

    /// <summary>2.0.0: tags that fit what's typed open their page ("#car": up to 8 of them first; "car": the 3 that fit best).</summary>
    private void AddTags(string q)
    {
        if (_tags is not { } index || !_shell.CanOpen("Tags")) return;
        var key = TagService.KeyOf(q);
        if (key.Length == 0) return;
        bool hash = q.StartsWith('#');
        foreach (var tag in index.Tags.Where(t => t.Key.Contains(key, StringComparison.Ordinal))
                     .OrderBy(t => t.Key == key ? 0 : t.Key.StartsWith(key, StringComparison.Ordinal) ? 1 : 2).ThenByDescending(t => t.Count).Take(hash ? 8 : 3))
        {
            var name = tag.Name;
            Results.Add(new PaletteItem
            {
                Title = "#" + name,
                Subtitle = $"{tag.Count} {(tag.Count == 1 ? "thing" : "things")} · {TagListItem.TabsOf(tag.Tabs)}",
                Glyph = Glyphs.Tag,
                Kind = "Tag",
                Page = "Tags",
                Run = () => { _shell.NavigateTo("Tags", name); return Task.CompletedTask; },
                RunBeside = () => _shell.OpenBesideAsync("Tags", name)
            });
        }
    }

    private List<PaletteItem> BuildCommands()
    {
        PaletteItem Go(string page, string glyph, string keywords = "", string? title = null) => new()
        {
            Title = $"Go to {title ?? page}", Glyph = glyph, Kind = "Page", Keywords = keywords, Subtitle = _keys.Text(KeyBindingService.PageAction(page)) ?? "",
            Page = page, Run = () => { _shell.NavigateTo(page); return Task.CompletedTask; },
            RunBeside = page == "Settings" ? null : () => _shell.OpenBesideAsync(page)
        };
        PaletteItem Nav(string title, string glyph, string page, object param, string keywords = "") => new()
        {
            Title = title, Glyph = glyph, Kind = "Create", Keywords = keywords, Page = page,
            Run = () => { _shell.NavigateTo(page, param); return Task.CompletedTask; },
            RunBeside = page == "Settings" ? null : () => _shell.OpenBesideAsync(page, param)
        };

        var list = new List<PaletteItem>
        {
            Nav("New note", Glyphs.Notes, "Notes", "new", "add write text"),
            Nav("New checklist", Glyphs.Checklist, "Notes", "new-checklist", "todo list"),
            Nav("New code snippet", Glyphs.Code, "Notes", "new-code", "snippet"),
            Nav("New journal entry", Glyphs.Journal, "Notes", "new-journal", "diary"),
            Nav("New task", Glyphs.Tasks, "Tasks", "focus", "todo add"),
            Nav("New event", Glyphs.Calendar, "Calendar", "new", "meeting appointment"),
            Nav("New vault profile", Glyphs.Shield, "Vault", "new", "password login account"),
            Nav("New contact", Glyphs.AddPerson, "Contacts", "new", "person"),
            Nav("New project", Glyphs.Projects, "Projects", "new", "plan goal milestone"),
            Nav("New trip", Glyphs.Airplane, "Travel", "new-trip", "trip travel holiday vacation journey itinerary flight hotel пътуване почивка"),
            Nav("New Markdown document", Glyphs.Document, "Library", "new", "md write"),
            Nav("Import Markdown files", Glyphs.Import, "Library", "import", "md open"),
            Nav("Add a book", Glyphs.Book, "Reading", "new", "reading list"),
            Nav("Add a game", Glyphs.Game, "Games", "new", "backlog"),
            Nav("New sketch", Glyphs.Pen, "Sketch", "new", "draw doodle"),
            Nav("New sprite", Glyphs.Grid, "Pixels", "new", "pixel art sprite draw game animation"),
            // 1.5.10
            Nav("New program (Software)", Glyphs.AppIcon, "Software", "new-program", "software program app install must have winget"),
            Nav("New library (Software)", Glyphs.Puzzle, "Software", "new-library", "software library package pip npm nuget module"),
            Nav("New script (Software)", Glyphs.Terminal, "Software", "new-script", "software script powershell python batch run"),
            Nav("Scan this PC for programs", Glyphs.Search, "Software", "scan", "software installed programs scan pc apps"),
            Nav("New software list (what a task needs)", Glyphs.Checklist, "Software", "new-list", "software list task template setup needs install kit"),
            Nav("Add to the board from Satchel", Glyphs.Import, "Board", "insert", "insert board note photo video game book show bookmark pull"),
            Nav("New spreadsheet", Glyphs.Sheet, "Sheets", "new", "new spreadsheet sheet table budget excel calc"),
            Nav("Import a spreadsheet (Excel, CSV)", Glyphs.Import, "Sheets", "import", "import excel xlsx xls csv spreadsheet open"),
            Nav("Import documents into the Library", Glyphs.Import, "Library", "import", "import word docx doc rtf markdown md txt text excel library"),
            Nav("Save a YouTube video", Glyphs.Video, "Videos", "add", "watch later"),
            Nav("Follow a YouTube channel", Glyphs.AddPerson, "Videos", "follow", "subscribe"),
            Nav("Add a bookmark", Glyphs.Bookmark, "Bookmarks", "add", "link url save website"),
            Nav("Add a subscription or bill", Glyphs.Card, "Money", "new", "payment rent netflix spotify"),
            Nav("Add an expense", Glyphs.Card, "Money", "expense", "money spent spending paid bought ledger cost"),
            Nav("Add income", Glyphs.Card, "Money", "income", "money earned salary refund received ledger"),
            Nav("Add a basket of things", Glyphs.Cart, "Money", "basket", "shopping receipt groceries several items dailies"),
            Nav("Move money between accounts", Glyphs.Transfer, "Money", "transfer", "withdraw atm savings transfer account"),
            Nav("Money: entries", Glyphs.List, "Money", "Entries", "ledger transactions expenses income history"),
            Nav("Money: budgets", Glyphs.PieChart, "Money", "Budgets", "budget cap limit category"),
            Nav("Money: accounts and net worth", Glyphs.Bank, "Money", "Accounts", "balance net worth bank cash"),
            Nav("Money: goals", Glyphs.Flag, "Money", "Goals", "saving savings goal planned purchase"),
            Nav("Money: loans", Glyphs.Bank, "Money", "Loans", "loan credit debt mortgage lent"),
            Nav("Money: reports", Glyphs.AreaChart, "Money", "Reports", "report compare period spending trend"),
            Nav("Add a show or movie", Glyphs.Monitor, "Watching", "new", "series film tv episode"),
            Nav("Add photos", Glyphs.Photo, "Photos", "import", "pictures images screenshots gallery"),
            Nav("Follow a site or podcast", Glyphs.Feed, "Feeds", "add", "rss atom news blog subscribe"),
            Nav("Add music from YouTube", Glyphs.Music, "Music", "add", "song playlist youtube music"),
            Nav("New countdown", Glyphs.CalendarClock, "Bucket", "countdown", "days until event birthday trip"),
            Nav("Write an email", Glyphs.Mail, "Mail", "compose", "mail gmail compose send message new"),
            Nav("Connect Gmail", Glyphs.Mail, "Mail", "setup", "mail gmail google account sign in add"),
            Nav("New snippet", Glyphs.Braces, "Snippets", "new", "code snippet command"),
            Nav("New AI prompt", Glyphs.Sparkle, "Snippets", "new-prompt", "prompt ai chatgpt claude template"),
            Nav("New shell command", Glyphs.Terminal, "Snippets", "new-command", "powershell bash command snippet"),
            Nav("New recipe", Glyphs.Food, "Recipes", "new", "recipe cook food meal dish"),
            Nav("Recipe from a web page", Glyphs.Food, "Recipes", "import", "recipe import url web cook"),
            Nav("Plan a meal", Glyphs.Groceries, "Meals", "new-meal", "meal plan week menu dinner lunch breakfast cook what to eat меню"),
            Nav("Shopping list for the week's meals", Glyphs.Cart, "Meals", "list", "shopping list groceries buy ingredients week meals пазар списък"),
            Nav("What the basket cost", Glyphs.Cash, "Meals", "basket", "basket groceries food shopping cost receipt spent"),
            Nav("New cheat sheet", Glyphs.CheatSheet, "Cheats", "new", "cheat sheet reference keys commands"),
            Nav("Import a cheat sheet", Glyphs.Import, "Cheats", "import", "cheat sheet import file markdown csv excel bring in"),
            Nav("Paste a cheat sheet", Glyphs.CheatSheet, "Cheats", "paste", "cheat sheet import paste text ai answer"),
            Nav("Satchel's keyboard cheat sheet", Glyphs.CheatSheet, "Cheats", "satchel", "keys shortcuts sheet print"),
            Nav("Add to the bucket list", Glyphs.FlagFilled, "Bucket", "new", "bucket list goal dream once"),
            Nav("New course", Glyphs.Learn, "Learning", "new", "course learn study class"),
            Nav("Log your weight", Glyphs.AreaChart, "Health", "weight", "health weight scale kg lb body"),
            Nav("Log a night's sleep", Glyphs.Moon, "Health", "sleep", "health sleep night bed hours"),
            Nav("Log a workout", Glyphs.Pulse, "Health", "workout", "health workout exercise run gym walk sport"),
            Nav("New medicine", Glyphs.Drop, "Health", "medicine", "health medicine pill tablet medication supplement vitamin reminder"),
            Nav("New doctor visit", Glyphs.ContactCard, "Health", "visit", "health doctor appointment dentist test checkup vaccination"),
            Nav("New habit", Glyphs.Habit, "Habits", "new-habit", "habit habits routine daily weekly streak every day tracker навик"),
            Nav("Read a meter", Glyphs.Gauge, "Meters", "read", "meter reading read electricity water gas heat kwh utility показание електромер водомер"),
            Nav("New meter", Glyphs.Gauge, "Meters", "new-meter", "meter electricity water gas heat utility new add"),
            Nav("New key", Glyphs.Key, "Licenses", "new-key", "licence license key serial product activation software game new add"),
            Nav("Keys to redeem", Glyphs.Gift, "Licenses", "redeem", "redeem unredeemed bundle gift game keys licence license"),
            Nav("Today's highlights", Glyphs.Highlight, "Highlights", "today", "highlights quotes review today daily come back spaced remember"),
            Nav("New skill", Glyphs.Target, "Skills", "new", "skill tree level practice learn hobby"),
            Nav("New world", Glyphs.World, "Worlds", "new", "world game idea wiki characters places lore design document gdd"),
            Nav("Video downloads", Glyphs.Download, "Videos", "Downloads", "download offline youtube video yt-dlp"),
            Nav("Study flashcards", Glyphs.Education, "Flashcards", "study", "review cards learn"),
            Nav("Add files to the vault", Glyphs.ProtectedDocument, "Files", "add", "file vault encrypt document vpn profile key certificate store keep upload"),
            Nav("Paste files into the vault", Glyphs.ProtectedDocument, "Files", "paste", "file vault clipboard"),
            Nav("New CV", Glyphs.ContactInfo, "CV", "new", "cv resume curriculum vitae job application"),
            Nav("New invoice", Glyphs.Invoice, "Invoices", "new", "invoice bill client vat proforma фактура"),
            Nav("New invoicing client", Glyphs.Contact, "Invoices", "new-client", "invoice client customer company клиент"),
            Nav("New thing you own", Glyphs.Box, "HomeCar", "new-thing", "home thing own appliance warranty receipt serial number"),
            Nav("New vehicle", Glyphs.Car, "HomeCar", "new-vehicle", "car vehicle motorbike scooter van plate insurance registration"),
            Nav("Log fuel", Glyphs.Drop, "HomeCar", "fuel", "fuel petrol diesel gas litres refuel tank car консумация гориво"),
            Nav("Log a home or car cost", Glyphs.Cash, "HomeCar", "cost", "cost repair service parts car home expense"),
            Nav("New home or car job", Glyphs.Repeat, "HomeCar", "new-job", "job service filter tyres boiler check inspection insurance renewal"),
            Nav("Add work to the portfolio", Glyphs.Work, "Portfolio", "new", "portfolio project case study showcase"),
            Nav("Buy shares", Glyphs.Market, "Stocks", "buy", "stocks buy shares invest etf fund trade"),
            Nav("Add a stock to the watchlist", Glyphs.View, "Stocks", "watch", "stocks watchlist follow ticker etf fund"),
            Nav("Practice trading with play money", Glyphs.Education, "Stocks", "practice", "stocks paper trading practice learn demo"),
            Nav("Stock news", Glyphs.Feed, "Stocks", "News", "stocks news headlines market feed"),
            Nav("Connect GitHub", Glyphs.Code, "GitHub", "connect", "github connect profile token repositories"),
            Nav("Follow a project on GitHub", Glyphs.View, "GitHub", "following", "github follow track watch other people projects releases updates new version"),
            Nav("Spin & Go: a withdrawal", Glyphs.Upload, "Gamble", "spins-withdraw", "spin go poker bankroll withdraw cash out money"),
            Nav("Spin & Go: a deposit", Glyphs.Download, "Gamble", "spins-deposit", "spin go poker bankroll deposit money in"),
            Nav("Spin & Go: bankroll", Glyphs.Bank, "Gamble", "spins-bankroll", "spin go poker bankroll balance withdrawals deposits"),
            Nav("Spin & Go: days", Glyphs.CalendarDay, "Gamble", "spins-days", "spin go poker days daily calendar best worst day"),
            Nav("Spin & Go: streaks", Glyphs.Flame, "Gamble", "spins-streaks", "spin go poker streaks runs downswing upswing"),
            Nav("Spin & Go: hand bucket list", Glyphs.FlagFilled, "Gamble", "spins-bucket", "spin go poker bucket list royal flush hands goals every starting hand 1326 suits"),
            Nav("Spin & Go: heads-up", Glyphs.People, "Gamble", "spins-headsup", "spin go poker heads up chips knockouts knocked out exits game length records"),
            Nav("Spin & Go: cards", Glyphs.Card, "Gamble", "spins-cards", "spin go poker cards dealt luck pocket pairs aces premiums sets flops odds card dead"),
            Nav("Add a bet", Glyphs.Target, "Gamble", "bet", "gamble sports bet betting odds football"),
            Nav("Log a poker session", Glyphs.Diamond, "Gamble", "poker", "gamble poker cash game tournament"),
            Nav("Start a Spin & Go session", Glyphs.Lightning, "Gamble", "spins-start", "gamble poker spin go spins jackpot sit multiplier pokerstars"),
            Nav("Log a Spin & Go session", Glyphs.Lightning, "Gamble", "spins-log", "gamble poker spin go spins games past"),
            Nav("Bring in Spin & Go files", Glyphs.Import, "Gamble", "spins-import", "gamble poker spin go import hand history histories tournament summary pokerstars files"),
            Nav("Pull in new Spin & Go files", Glyphs.Sync, "Gamble", "spins-pull", "gamble poker spin go pull fresh new files folders pokerstars refresh"),
            Nav("Spin & Go head to head", Glyphs.Contact, "Gamble", "spins-rivals", "gamble poker spin go opponent rival versus vs head to head regular player between us"),
            Nav("Log a slots session", Glyphs.Seven, "Gamble", "slots", "gamble slots casino"),
            new() { Title = "Start a timer", Glyph = Glyphs.Timer, Kind = "Tool", Keywords = "countdown pomodoro focus alarm", Subtitle = "Ctrl+Shift+T",
                    Run = () => _main.StartTimerPromptAsync() },
            new() { Title = _timers.StopwatchRunning ? "Stop the stopwatch" : "Start the stopwatch", Glyph = Glyphs.Clock, Kind = "Tool", Keywords = "lap time",
                    Run = () => { _timers.ToggleStopwatch(); return Task.CompletedTask; } },
            new() { Title = "Keyboard shortcuts", Glyph = Glyphs.Help, Kind = "Help", Keywords = "keys cheat sheet hotkeys help", Subtitle = "F1 or Ctrl+/",
                    Run = () => _dialogs.ShowAsync(new Dialogs.ShortcutsDialogViewModel()) },
            new() { Title = _privacy.ShowPrivate ? "Hide private items" : "Show private items", Glyph = Glyphs.Hide, Kind = "Privacy", Keywords = "private secret hidden",
                    Subtitle = _keys.Text(KeyBindingService.PrivacyAction) ?? "", Run = () => _privacy.ToggleVisibleAsync() },
            new() { Title = "Key bindings", Glyph = Glyphs.Keyboard, Kind = "Settings", Keywords = "keys shortcuts hotkeys map tabs keyboard custom",
                    Run = () => { _shell.NavigateTo("Settings", "Bindings"); return Task.CompletedTask; } },
            new() { Title = "Check for updates", Glyph = Glyphs.Sync, Kind = "Settings", Keywords = "update upgrade new version release what's new changelog github",
                    Subtitle = $"Version {AppInfo.Version}", Run = () => { _shell.NavigateTo("Settings", "Updates"); return Task.CompletedTask; } },
            new() { Title = "Password generator", Glyph = Glyphs.Lightning, Kind = "Tool", Keywords = "generate random",
                    Run = () => { _shell.NavigateTo("Vault", "generator"); return Task.CompletedTask; } },
            Go("Dashboard", Glyphs.Home, "home"),
            Go("Notes", Glyphs.Notes),
            Go("Tasks", Glyphs.Tasks),
            Go("Calendar", Glyphs.Calendar),
            Go("Vault", Glyphs.Shield, "passwords"),
            Go("Board", Glyphs.Tiles, "sticky"),
            Go("Worlds", Glyphs.World, "worlds wiki game ideas characters places items factions creatures lore quests relations design document gdd"),
            Go("Contacts", Glyphs.People),
            Go("Projects", Glyphs.Projects, "plans goals"),
            Go("Travel", Glyphs.Airplane, "trips travel holidays vacations itinerary packing list bookings flights hotels tickets пътуване почивка"),
            Go("Sketch", Glyphs.Pen, "draw"),
            Go("Pixels", Glyphs.Grid, "pixel studio pixel art sprites animation frames layers palette sprite sheet gif"),
            Go("Licenses", Glyphs.Key, "licences licenses keys serials product keys activation seats renewals bundles redeem software games лиценз ключ", "Licences & keys"),
            Go("Software", Glyphs.Package, "software programs apps libraries packages scripts installed must have setup pc winget pip npm home work"),
            Go("Library", Glyphs.Library, "markdown documents read word"),
            Go("Sheets", Glyphs.Sheet, "spreadsheets excel table budget formulas calc csv"),
            Go("Highlights", Glyphs.Highlight, "highlights quotes highlighted marked notes review flashcards remember цитати"),
            Go("Reading", Glyphs.Book, "books"),
            Go("Games", Glyphs.Game, "backlog play"),
            Go("Videos", Glyphs.Video, "youtube channels"),
            Go("Today", Glyphs.CalendarDay, "diary day weather"),
            Go("Money", Glyphs.Card, "ledger expenses income budgets accounts subscriptions bills payments"),
            Go("Stocks", Glyphs.Market, "stocks shares investing portfolio watchlist etf trading dividends broker"),
            Go("GitHub", Glyphs.Code, "github repositories repos projects code stars issues pull requests releases actions commits"),
            Go("Links", Glyphs.Link, "links graph backlinks linked from wiki connections map notes projects books boards documents"),
            // 2.0.0: Tags across tabs
            Go("Tags", Glyphs.Tag, "tags tag hashtag labels across tabs everything tagged rename merge"),
            Go("Gamble", Glyphs.Dice, "bets betting poker sports slots casino"),
            Go("Files", Glyphs.ProtectedDocument, "file vault documents vpn keys encrypted", "File vault"),
            Go("CV", Glyphs.ContactInfo, "cv resume curriculum vitae", "CV builder"),
            Go("Invoices", Glyphs.Invoice, "invoices invoicing bills clients vat proforma credit note фактури", "Invoicing"),
            Go("HomeCar", Glyphs.Repair, "home car house vehicle things warranty receipt service insurance registration fuel costs", "Home & car"),
            Go("Meals", Glyphs.Groceries, "meals plan week menu dinner lunch shopping list groceries basket food cost"),
            Go("Habits", Glyphs.Habit, "habits routine daily weekly streak tracker heatmap year tick навици"),
            Go("Meters", Glyphs.Gauge, "meters utilities electricity water gas heating readings usage consumption kwh leak bill ток вода газ парно"),
            Go("Portfolio", Glyphs.Work, "portfolio work projects showcase website"),
            Go("Bookmarks", Glyphs.Bookmark, "links websites read later"),
            Go("Photos", Glyphs.Photo, "pictures gallery screenshots albums"),
            Go("Watching", Glyphs.Monitor, "shows movies tv series"),
            Go("Collections", Glyphs.Grid9, "trackers lists inventory"),
            Go("Music", Glyphs.Music, "songs playlists youtube"),
            new() { Title = "All tracks", Glyph = "\uE93C", Kind = "Music", Page = "Music", Keywords = "music songs every playlist tags filter library",
                    Run = () => { _shell.NavigateTo("Music", "all"); return Task.CompletedTask; } },
            Go("Feeds", Glyphs.Feed, "rss news podcasts"),
            Go("Flashcards", Glyphs.Education, "cards decks study learn"),
            Go("Clock", Glyphs.Timer, "timer stopwatch world clocks countdowns"),
            Go("Insights", Glyphs.Pulse, "charts stats statistics activity"),
            Go("Recent", Glyphs.History, "recently changed edited modified recent history latest last edits what changed", "Recently changed"),
            Go("Bin", Glyphs.Delete, "recently deleted trash bin recycle restore undelete put back", "Recently deleted"),
            // 2.0.0: templates
            Nav("New note from a template", Glyphs.Page, "Notes", "templates", "template weekly review meeting notes trip plan game idea checklist"),
            Nav("New project from a template", Glyphs.Page, "Projects", "templates", "template trip plan game idea moving house event party"),
            Nav("New board from a template", Glyphs.Page, "Board", "templates", "template weekly review game idea trip plan meeting brainstorm"),
            Go("Cleanup", Glyphs.Broom, "clean up cleanup stale tidy declutter overdue unread feeds unwatched channels never opened bookmarks old notes archive unfollow", "Clean-up"),
            Go("Settings", Glyphs.Settings, "preferences options"),
            new() { Title = "Lock now", Glyph = Glyphs.Lock, Kind = "Security", Keywords = "lock sign out", Run = () => _session.LockAsync() },
            // 2.0.0: quick capture (its keys work in any app), and quitting even with Satchel kept in the tray
            new() { Title = "Quick capture", Glyph = Glyphs.Lightning, Kind = "Tool", Keywords = "quick note task capture jot inbox idea hotkey any app",
                    Subtitle = _keys.Text(KeyBindingService.CaptureAction) ?? "", Run = () => { ((CaptureService)App.Services.GetService(typeof(CaptureService))!).Open(); return Task.CompletedTask; } },
            new() { Title = "Quit Satchel", Glyph = Glyphs.Power, Kind = "App", Keywords = "quit exit close shut down tray",
                    Run = () => { App.Quit(); return Task.CompletedTask; } },
            new() { Title = "Refresh every tab", Subtitle = "F5", Glyph = Glyphs.Refresh, Kind = "Tool", Keywords = "reload refresh check mail videos feeds sync update",
                    Run = () => _shell.RefreshAllAsync() },
            new() { Title = "Back up now", Glyph = Glyphs.Save, Kind = "Data", Keywords = "backup save copy",
                    Run = async () => { await _backups.CreateBackupAsync(); _settings.Current.LastBackupAt = DateTime.Now; _toasts.Success("Backup created"); } },
            new() { Title = "Toggle compact sidebar", Glyph = Glyphs.Menu, Kind = "View", Keywords = "collapse expand",
                    Run = () => { _settings.Current.SidebarCollapsed = !_settings.Current.SidebarCollapsed; return Task.CompletedTask; } },
        };
        // 2.0.0: two tabs side by side
        if (_shell.IsSplit)
        {
            if (_shell.CanSwapSides && _shell.SideItem is { } beside)
                list.Add(new PaletteItem
                {
                    Title = "Swap sides", Glyph = Glyphs.Swap, Kind = "View", Keywords = "side by side split two tabs beside switch places left right",
                    Subtitle = $"{_shell.SelectedItem?.Title} \u2194 {beside.Title}", Run = () => _shell.SwapSides()
                });
            list.Add(new PaletteItem
            {
                Title = "Close side by side", Glyph = Glyphs.Close, Kind = "View", Keywords = "split two tabs beside one tab single",
                Subtitle = "Ctrl+W", Run = () => _shell.CloseSide()
            });
        }
        else
            list.Add(new PaletteItem
            {
                Title = "Side by side…", Glyph = Glyphs.SideBySide, Kind = "View", Keywords = "split two tabs beside compare pane panes divide",
                Subtitle = "Or Ctrl+click a tab in the sidebar — or Shift+Enter on one here",
                Run = () => { _shell.OpenPicker(); return Task.CompletedTask; }
            });
        // 2.0.0: the note, board, spreadsheet, playlist, project or cheat sheet open, pinned to the sidebar (or unpinned)
        if (_shell.ActivePin is { } pin)
        {
            bool pinned = _shell.IsPinned(pin);
            list.Add(new PaletteItem
            {
                Title = pinned ? $"Unpin this {pin.KindText} from the sidebar" : $"Pin this {pin.KindText} to the sidebar",
                Glyph = pinned ? Glyphs.Unpin : Glyphs.Pin, Kind = "View", Keywords = "pin unpin sidebar shortcut quick access keep handy favourite favorite",
                Subtitle = pinned ? "" : "One click away, under the tabs",
                Run = () => _shell.TogglePinAsync(pin)
            });
        }
        if (_music.HasTrack)
        {
            list.Add(new PaletteItem
            {
                Title = _music.IsPlaying ? "Pause music" : "Play music", Subtitle = _music.Title, Glyph = Glyphs.Music, Kind = "Music", Keywords = "song resume",
                Run = () => { _music.PlayPause(); return Task.CompletedTask; }
            });
            list.Add(new PaletteItem
            {
                Title = "Next song", Glyph = Glyphs.Music, Kind = "Music", Keywords = "skip track",
                Run = () => { _music.Next(); return Task.CompletedTask; }
            });
            var player = _shell.MusicWindow;
            list.Add(new PaletteItem
            {
                Title = player.IsOpen ? "Music player back into the top bar" : "Music player in its own window", Glyph = player.IsOpen ? "\uEE47" : "\uEE49", Kind = "Music",
                Keywords = "detach attach float mini player window pop out music", Run = () => { player.ToggleCommand.Execute(null); return Task.CompletedTask; }
            });
            foreach (var look in MusicWindowService.Looks)
            {
                if (player.IsOpen && look.Value == player.Look) continue;
                list.Add(new PaletteItem
                {
                    Title = look.Value switch { MusicWindowService.BarLook => "Music as a slim bar", MusicWindowService.PocketLook => "Music as a pocket player", _ => "Music as the whole player" },
                    Subtitle = "In a window of its own", Glyph = MusicWindowService.LookGlyph(look.Value), Kind = "Music", Keywords = "detach look minimal mini tiny ipod click wheel window float",
                    Run = () => { player.DetachAsCommand.Execute(look.Value); return Task.CompletedTask; }
                });
            }
            list.Add(new PaletteItem
            {
                Title = _music.IsMuted ? "Unmute the music" : "Mute the music", Glyph = "\uE74F", Kind = "Music", Keywords = "volume silent sound",
                Run = () => { _music.ToggleMuteCommand.Execute(null); return Task.CompletedTask; }
            });
        }
        var profiles = _dashboards.All;
        if (profiles.Count > 1)
            for (int i = 0; i < profiles.Count; i++)
            {
                var index = i;
                var p = profiles[i];
                list.Add(new PaletteItem
                {
                    Title = $"Dashboard: {p.Name}", Glyph = string.IsNullOrEmpty(p.Icon) ? Glyphs.Home : p.Icon, Kind = "Dashboard",
                    Subtitle = i < 9 ? $"Alt+{i + 1}" : "", Keywords = "profile layout setup widgets switch",
                    Run = () => { _shell.OpenDashboardProfileAt(index); return Task.CompletedTask; }
                });
            }
        // Pages hidden in Settings stay out of "Go to" (their data is kept).
        list.RemoveAll(item => item.Kind == "Page" && item.Title.StartsWith("Go to ", StringComparison.Ordinal) && item.Title != "Go to Settings"
                               && !_shell.IsVisible(item.Page ?? item.Title[6..]));
        // A private tab, while private items are hidden, leaves no trace here at all.
        list.RemoveAll(item => item.Page != null && !_shell.CanOpen(item.Page));
        if (!_shell.CanOpen("Music")) list.RemoveAll(item => item.Kind == "Music");
        if (!_shell.CanOpen("Clock")) list.RemoveAll(item => item.Title is "Start a timer" || item.Title.EndsWith("the stopwatch", StringComparison.Ordinal));
        if (!_shell.CanOpen("Vault")) list.RemoveAll(item => item.Title == "Password generator");
        foreach (var t in ThemeService.Themes)
            list.Add(new PaletteItem
            {
                Title = $"Theme: {t.Name}", Glyph = t.IsDark ? Glyphs.Moon : Glyphs.Sun, Kind = "Theme", Keywords = "appearance color dark light",
                Run = () => { _settings.Current.Theme = t.Key; return Task.CompletedTask; }
            });
        return list;
    }

    private void Refresh()
    {
        Results.Clear();
        var q = Query.Trim();
        if (q.Length == 0)
        {
            foreach (var c in _commands.Where(c => c.Kind is "Create" or "Tool" or "Security").Take(10)) Results.Add(c);
        }
        else
        {
            // 2.0.0: "#car" — the tag's page first
            if (q.StartsWith('#')) AddTags(q);
            var terms = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            // (2.0.0: a command whose name starts with what's typed comes first — "pin" finds Pin this note…, not a tab whose
            // keywords happen to hold "pin")
            foreach (var c in _commands.Where(c => terms.All(t => c.Title.Contains(t, StringComparison.OrdinalIgnoreCase) || c.Keywords.Contains(t, StringComparison.OrdinalIgnoreCase)))
                         .OrderBy(c => c.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1).Take(6))
                Results.Add(c);
            if (!q.StartsWith('#')) AddTags(q);
            foreach (var r in SearchService.Filter(_index, q, 30).Where(r => _shell.CanOpen(r.Page)))
            {
                var result = r;
                Results.Add(new PaletteItem
                {
                    Title = r.Title,
                    Subtitle = r.Subtitle,
                    Glyph = string.IsNullOrEmpty(r.Glyph) ? Glyphs.Document : r.Glyph,
                    Kind = r.Kind,
                    ColorKey = r.ColorKey,
                    Run = () => { _shell.NavigateTo(result.Page, result.Parameter); return Task.CompletedTask; },
                    RunBeside = result.Page == "Settings" ? null : () => _shell.OpenBesideAsync(result.Page, result.Parameter)
                });
            }
        }
        Selected = Results.FirstOrDefault();
        OnPropertyChanged(nameof(IsEmpty));
    }

    public void Move(int delta)
    {
        if (Results.Count == 0) return;
        int i = Selected == null ? -1 : Results.IndexOf(Selected);
        i = (i + delta + Results.Count) % Results.Count;
        Selected = Results[i];
    }

    [RelayCommand]
    private async Task Execute(PaletteItem? item)
    {
        item ??= Selected;
        if (item == null) return;
        CloseRequested?.Invoke();
        await item.Run();
    }

    /// <summary>2.0.0, Shift+Enter: the tab (and what it opens) beside the open one — anything else runs as with Enter.</summary>
    [RelayCommand]
    private async Task ExecuteBeside(PaletteItem? item)
    {
        item ??= Selected;
        if (item == null) return;
        CloseRequested?.Invoke();
        await (item.RunBeside ?? item.Run)();
    }

    [RelayCommand]
    public void Close() => CloseRequested?.Invoke();
}
