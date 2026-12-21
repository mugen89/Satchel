using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Satchel.Core;
using Satchel.Models;
using Satchel.Security;

namespace Satchel.Data;

public sealed class AppDbContext : DbContext
{
    private static readonly ValueConverter<string, string> EncryptedString =
        new(v => Crypto.EncryptString(v), v => Crypto.DecryptString(v));

    private static readonly ValueConverter<byte[], byte[]> EncryptedBytes =
        new(v => Crypto.EncryptBytes(v), v => Crypto.DecryptBytes(v));

    public DbSet<KeyValue> KeyValues => Set<KeyValue>();
    public DbSet<Notebook> Notebooks => Set<Notebook>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<TaskList> TaskLists => Set<TaskList>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<CalendarCategory> CalendarCategories => Set<CalendarCategory>();
    public DbSet<CalendarEvent> Events => Set<CalendarEvent>();
    /// <summary>1.5.19: holidays that come back every year (or once).</summary>
    public DbSet<CalendarHoliday> Holidays => Set<CalendarHoliday>();
    public DbSet<VaultProfile> Profiles => Set<VaultProfile>();
    public DbSet<VaultAccount> Accounts => Set<VaultAccount>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<Board> Boards => Set<Board>();
    public DbSet<StickyNote> Stickies => Set<StickyNote>();
    public DbSet<BoardLink> BoardLinks => Set<BoardLink>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Milestone> Milestones => Set<Milestone>();
    public DbSet<ProjectResource> ProjectResources => Set<ProjectResource>();
    public DbSet<ProjectUpdate> ProjectUpdates => Set<ProjectUpdate>();
    public DbSet<LibraryDoc> LibraryDocs => Set<LibraryDoc>();
    public DbSet<DocAsset> DocAssets => Set<DocAsset>();
    /// <summary>1.5.8: highlights and margin notes in Library documents.</summary>
    public DbSet<DocHighlight> DocHighlights => Set<DocHighlight>();
    public DbSet<Book> Books => Set<Book>();
    public DbSet<ReadingSession> ReadingSessions => Set<ReadingSession>();
    public DbSet<BookQuote> BookQuotes => Set<BookQuote>();
    public DbSet<Game> Games => Set<Game>();
    public DbSet<PlaySession> PlaySessions => Set<PlaySession>();
    public DbSet<Sketch> Sketches => Set<Sketch>();
    public DbSet<VideoChannel> VideoChannels => Set<VideoChannel>();
    public DbSet<Video> Videos => Set<Video>();
    public DbSet<VideoNote> VideoNotes => Set<VideoNote>();
    public DbSet<MusicPlaylist> MusicPlaylists => Set<MusicPlaylist>();
    public DbSet<MusicTrack> MusicTracks => Set<MusicTrack>();
    public DbSet<Bookmark> Bookmarks => Set<Bookmark>();
    public DbSet<Feed> Feeds => Set<Feed>();
    public DbSet<FeedItem> FeedItems => Set<FeedItem>();
    public DbSet<WatchItem> WatchItems => Set<WatchItem>();
    public DbSet<WatchCategory> WatchCategories => Set<WatchCategory>();
    public DbSet<VaultSection> VaultSections => Set<VaultSection>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Tracker> Trackers => Set<Tracker>();
    public DbSet<TrackerItem> TrackerItems => Set<TrackerItem>();
    public DbSet<Deck> Decks => Set<Deck>();
    public DbSet<Flashcard> Flashcards => Set<Flashcard>();
    public DbSet<ReviewLog> ReviewLogs => Set<ReviewLog>();
    public DbSet<Album> Albums => Set<Album>();
    public DbSet<Photo> Photos => Set<Photo>();
    public DbSet<Countdown> Countdowns => Set<Countdown>();
    public DbSet<SecureValue> SecureValues => Set<SecureValue>();
    public DbSet<Spreadsheet> Spreadsheets => Set<Spreadsheet>();
    public DbSet<LibraryFolder> LibraryFolders => Set<LibraryFolder>();
    public DbSet<VideoGroup> VideoGroups => Set<VideoGroup>();
    // 1.4.9: Videos tabs and playlists
    public DbSet<VideoTab> VideoTabs => Set<VideoTab>();
    public DbSet<VideoPlaylist> VideoPlaylists => Set<VideoPlaylist>();
    public DbSet<VideoPlaylistItem> VideoPlaylistItems => Set<VideoPlaylistItem>();
    // 1.4.11: videos you deleted (so a channel's feed doesn't bring them back)
    public DbSet<VideoDeleted> DeletedVideos => Set<VideoDeleted>();
    public DbSet<GameCategory> GameCategories => Set<GameCategory>();
    // The Money ledger
    public DbSet<MoneyAccount> MoneyAccounts => Set<MoneyAccount>();
    public DbSet<MoneyCategory> MoneyCategories => Set<MoneyCategory>();
    public DbSet<MoneyPayee> MoneyPayees => Set<MoneyPayee>();
    public DbSet<MoneyItem> MoneyItems => Set<MoneyItem>();
    public DbSet<MoneyEntry> MoneyEntries => Set<MoneyEntry>();
    public DbSet<MoneyBudget> MoneyBudgets => Set<MoneyBudget>();
    public DbSet<MoneyRule> MoneyRules => Set<MoneyRule>();
    public DbSet<MoneyGoal> MoneyGoals => Set<MoneyGoal>();
    public DbSet<MoneyLoan> MoneyLoans => Set<MoneyLoan>();
    public DbSet<LoanPayment> LoanPayments => Set<LoanPayment>();
    // 1.4.2: File vault, CV builder, Portfolio, Gamble
    public DbSet<VaultFile> VaultFiles => Set<VaultFile>();
    public DbSet<VaultFileVersion> VaultFileVersions => Set<VaultFileVersion>();
    public DbSet<Resume> Resumes => Set<Resume>();
    public DbSet<PortfolioItem> PortfolioItems => Set<PortfolioItem>();
    public DbSet<PortfolioImage> PortfolioImages => Set<PortfolioImage>();
    public DbSet<GambleEntry> GambleEntries => Set<GambleEntry>();
    public DbSet<PokerGame> PokerGames => Set<PokerGame>();
    public DbSet<PokerHandSet> PokerHandSets => Set<PokerHandSet>();
    // 1.4.9: Spin & Go bankrolls
    public DbSet<SpinBankroll> SpinBankrolls => Set<SpinBankroll>();
    public DbSet<SpinBankrollMove> SpinBankrollMoves => Set<SpinBankrollMove>();
    // 1.4.4: Mail, Snippets & prompts, Recipe book, Cheat sheets, Bucket list, Learning
    public DbSet<MailAccount> MailAccounts => Set<MailAccount>();
    public DbSet<MailMessage> MailMessages => Set<MailMessage>();
    public DbSet<Snippet> Snippets => Set<Snippet>();
    public DbSet<Recipe> Recipes => Set<Recipe>();
    public DbSet<RecipeCook> RecipeCooks => Set<RecipeCook>();
    public DbSet<CheatSheet> CheatSheets => Set<CheatSheet>();
    public DbSet<BucketItem> BucketItems => Set<BucketItem>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<StudySession> StudySessions => Set<StudySession>();
    // 1.4.5
    public DbSet<HealthEntry> HealthEntries => Set<HealthEntry>();
    public DbSet<Medication> Medications => Set<Medication>();
    public DbSet<MedicationDose> MedicationDoses => Set<MedicationDose>();
    public DbSet<HealthVisit> HealthVisits => Set<HealthVisit>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<SkillPractice> SkillPractices => Set<SkillPractice>();
    public DbSet<SkillMilestone> SkillMilestones => Set<SkillMilestone>();
    // 1.5.6: Worlds
    public DbSet<World> Worlds => Set<World>();
    public DbSet<WorldPage> WorldPages => Set<WorldPage>();
    public DbSet<WorldRelation> WorldRelations => Set<WorldRelation>();
    // 1.5.7: Pixel studio
    public DbSet<Sprite> Sprites => Set<Sprite>();
    // 1.5.10: Software
    public DbSet<SoftwareItem> SoftwareItems => Set<SoftwareItem>();
    public DbSet<SoftwarePlace> SoftwarePlaces => Set<SoftwarePlace>();
    // 1.5.11: Software's lists (what a task needs)
    public DbSet<SoftwareList> SoftwareLists => Set<SoftwareList>();
    /// <summary>2.0.0: Software's settings files, and the copies kept of them (from each place).</summary>
    public DbSet<SettingsFile> SettingsFiles => Set<SettingsFile>();
    public DbSet<SettingsVersion> SettingsVersions => Set<SettingsVersion>();
    // 1.5.12: Software's own categories
    public DbSet<SoftwareCategory> SoftwareCategories => Set<SoftwareCategory>();
    /// <summary>2.0.0: programs' installers kept on the drive (their files in Data\Installers).</summary>
    public DbSet<SoftwareInstaller> SoftwareInstallers => Set<SoftwareInstaller>();
    // 2.0.0: Invoicing — issuers and clients, and the invoices you make
    public DbSet<InvoiceParty> InvoiceParties => Set<InvoiceParty>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    // 2.0.0: Home & car — things and vehicles, the jobs that come back, fuel and costs
    public DbSet<HomeItem> HomeItems => Set<HomeItem>();
    public DbSet<HomeJob> HomeJobs => Set<HomeJob>();
    public DbSet<HomeLog> HomeLogs => Set<HomeLog>();
    // 2.0.0: Meals — the week's meals from the Recipe book, and what each week's shopping cost
    public DbSet<MealEntry> MealEntries => Set<MealEntry>();
    public DbSet<MealWeek> MealWeeks => Set<MealWeek>();
    // 2.0.0: Habits — what you mean to do every day or so many times a week, and the days each was done
    public DbSet<Habit> Habits => Set<Habit>();
    public DbSet<HabitCheck> HabitChecks => Set<HabitCheck>();
    // 2.0.0: Meters — electricity, water, gas and heat meters, and what each showed when
    public DbSet<UtilityMeter> UtilityMeters => Set<UtilityMeter>();
    public DbSet<MeterReading> MeterReadings => Set<MeterReading>();
    // 2.0.0: Licences & keys — software and game keys, yours, to redeem and given away
    public DbSet<LicenseKey> LicenseKeys => Set<LicenseKey>();
    // 2.0.0: Highlights — when each highlight comes back on Today, starred, resting, its flashcard; cheat sheets' marked rows
    public DbSet<HighlightMark> HighlightMarks => Set<HighlightMark>();
    // 2.0.0: Travel — trips, their days' plans, bookings and costs, their packing lists
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<TripItem> TripItems => Set<TripItem>();
    public DbSet<TripPack> TripPacks => Set<TripPack>();
    // 2.0.0: Audiobooks (in Music) — a folder or a file on the drive, its chapters, your place and speed
    public DbSet<Audiobook> Audiobooks => Set<Audiobook>();
    // 2.0.0: files of the File vault kept with a contact, a project, a task, a Home & car thing, a meter, a licence, a trip
    public DbSet<FileLink> FileLinks => Set<FileLink>();
    // 2.0.0: Satchel's own picture gallery — the pictures you customise things with
    public DbSet<GalleryPicture> GalleryPictures => Set<GalleryPicture>();
    // 1.4.6: Stocks
    public DbSet<StockPortfolio> StockPortfolios => Set<StockPortfolio>();
    public DbSet<Stock> Stocks => Set<Stock>();
    public DbSet<StockTrade> StockTrades => Set<StockTrade>();
    public DbSet<StockNewsItem> StockNews => Set<StockNewsItem>();
    // 2.0.0: Recently deleted (what each delete took is kept in BinCells, a table of its own: see Bin)
    public DbSet<BinEntry> BinEntries => Set<BinEntry>();
    // 2.0.0: Recently changed (one row per thing: see RecentInterceptor)
    public DbSet<RecentChange> RecentChanges => Set<RecentChange>();
    // 2.0.0: Tags across tabs — a tag pinned to the sidebar, or taken off everything (the tags stay in each thing's own Tags)
    public DbSet<TagInfo> TagInfos => Set<TagInfo>();
    // 2.0.0: A clean-up pass — what you kept when it asked (a kind and an id)
    public DbSet<CleanupMark> CleanupMarks => Set<CleanupMark>();
    // 2.0.0: Templates — your own notes, projects and boards to make again
    public DbSet<TemplateItem> TemplateItems => Set<TemplateItem>();
    // 2.0.0: Contacts — gift ideas, and the gifts given
    public DbSet<GiftIdea> GiftIdeas => Set<GiftIdea>();

    /// <summary>2.0.0: a delete into Recently deleted is running on this context: what it changes on the way isn't anybody's edit.</summary>
    internal bool Binning { get; set; }

    /// <summary>
    /// "Show private items" as it was when this context was created. The query filters below read it, and EF passes it
    /// as a parameter, so every query (lists, search, dashboard) leaves private items out while it's off.
    /// </summary>
    public bool ShowPrivate { get; private init; } = PrivacyState.ShowPrivate;

    /// <summary>
    /// The private tabs hidden when this context was created (a bit per tab, <see cref="TabBits"/>; 0 while private items
    /// are shown). Everything a hidden tab keeps is filtered out, like a private item.
    /// </summary>
    public long HiddenTabs { get; private init; } = PrivacyState.HiddenTabs;

    public static string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = AppPaths.DatabasePath,
        // No pooling: when the file is open is up to the DataStore (it can be on a flash drive).
        Pooling = false,
        DefaultTimeout = 30
    }.ToString();

    /// <summary>The connection this context works on: null = its own, opened and closed for every query.</summary>
    private readonly SqliteConnection? _connection;
    private readonly bool _preparing;

    /// <summary>Opens and closes the file for every query: only for making a new database.</summary>
    public AppDbContext() { }

    /// <summary>Works on a connection that's open and stays open (1.5.18, see <see cref="DataStore"/>).</summary>
    public AppDbContext(SqliteConnection open)
    {
        _connection = open;
        Database.SetDbConnection(open);
    }

    /// <summary>
    /// 2.0.0: strict — sees what's there as it's shown with private items hidden, whatever the switch says now (whether a thing
    /// being deleted is private, by its own flag or what it belongs to). Tabs aren't looked at: <see cref="HiddenTabs"/> is 0.
    /// </summary>
    internal static AppDbContext Strict(SqliteConnection open) => new(open) { ShowPrivate = false, HiddenTabs = 0 };

    private AppDbContext(SqliteConnection connection, bool preparing)
    {
        _connection = connection;
        _preparing = preparing;
    }

    /// <summary>
    /// Opens a connection that's going to be kept. EF puts the functions its queries use on it here, once — doing that for every
    /// context would take longer, and it fails while a reader is still open.
    /// </summary>
    internal static SqliteConnection OpenToKeep()
    {
        var connection = new SqliteConnection(ConnectionString);
        try
        {
            using (var db = new AppDbContext(connection, preparing: true)) db.Database.OpenConnection();
            if (connection.State != System.Data.ConnectionState.Open) connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (_connection == null) options.UseSqlite(ConnectionString);
        else if (_preparing) options.UseSqlite(_connection);
        else options.UseSqlite();
        options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
        // 2.0.0: what's read and written keeps tabs in their own windows in step
        options.AddInterceptors(Services.DataChanges.Interceptor, BinInterceptor.Instance, RecentInterceptor.Instance);
#if DEBUG
        if (SqlLog is { } log) options.LogTo(log, [DbLoggerCategory.Database.Command.Name], Microsoft.Extensions.Logging.LogLevel.Information);
#endif
    }

#if DEBUG
    /// <summary>Debug: every SQL command with its time (--debug-sql-log &lt;file&gt;, 1.5.8).</summary>
    public static Action<string>? SqlLog;
#endif

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        KeepStoredPictures();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        KeepStoredPictures();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// A video read without its picture (the Videos page's list) leaves the stored picture as it is when it's saved — whatever
    /// saves it (a toggle, the mini player's place). Added again it would come back without one: that's put back from
    /// Recently deleted instead (what Undo does).
    /// </summary>
    private void KeepStoredPictures()
    {
        foreach (var e in ChangeTracker.Entries<Video>())
        {
            if (!e.Entity.LacksThumbnail) continue;
            if (e.State == EntityState.Modified) e.Property(v => v.Thumbnail).IsModified = false;
#if DEBUG
            else if (e.State == EntityState.Added) throw new InvalidOperationException($"Video {e.Entity.Id} was read without its picture: added again, it would lose it");
#endif
        }
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Encrypt every property marked [Encrypted].
        foreach (var entityType in b.Model.GetEntityTypes().ToList())
        {
            foreach (var prop in entityType.ClrType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.GetCustomAttribute<EncryptedAttribute>() == null) continue;
                var pb = b.Entity(entityType.ClrType).Property(prop.Name);
                if (prop.PropertyType == typeof(string)) pb.HasConversion(EncryptedString);
                else if (prop.PropertyType == typeof(byte[])) pb.HasConversion(EncryptedBytes);
            }
        }

        b.Entity<RecentChange>().HasIndex(r => r.ChangedAt);
        b.Entity<RecentChange>().HasIndex(r => new { r.ItemType, r.ItemId });
        b.Entity<CleanupMark>().HasIndex(m => new { m.Kind, m.ItemId });

        b.Entity<Note>().HasOne<Notebook>().WithMany().HasForeignKey(n => n.NotebookId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Note>().HasIndex(n => n.NotebookId);

        b.Entity<TaskItem>().HasOne<TaskList>().WithMany().HasForeignKey(t => t.ListId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<TaskItem>().HasIndex(t => t.ListId);

        b.Entity<CalendarEvent>().HasOne<CalendarCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<CalendarEvent>().HasIndex(e => e.Start);

        b.Entity<VaultAccount>().HasOne<VaultProfile>().WithMany().HasForeignKey(a => a.ProfileId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<VaultAccount>().HasIndex(a => a.ProfileId);

        b.Entity<StickyNote>().HasOne<Board>().WithMany().HasForeignKey(s => s.BoardId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<BoardLink>().HasOne<Board>().WithMany().HasForeignKey(l => l.BoardId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<BoardLink>().HasOne<StickyNote>().WithMany().HasForeignKey(l => l.FromId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<BoardLink>().HasOne<StickyNote>().WithMany().HasForeignKey(l => l.ToId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<Attachment>().HasIndex(a => new { a.OwnerType, a.OwnerId });

        b.Entity<Project>().HasOne<TaskList>().WithMany().HasForeignKey(p => p.TaskListId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Project>().HasOne<Notebook>().WithMany().HasForeignKey(p => p.NotebookId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Project>().HasOne<Board>().WithMany().HasForeignKey(p => p.BoardId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Milestone>().HasOne<Project>().WithMany().HasForeignKey(m => m.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ProjectResource>().HasOne<Project>().WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ProjectUpdate>().HasOne<Project>().WithMany().HasForeignKey(u => u.ProjectId).OnDelete(DeleteBehavior.Cascade);
        // 2.0.0: a contact's gift ideas go with the contact; a Money entry that paid for one leaves it (what it cost goes with the entry)
        b.Entity<GiftIdea>().HasOne<Contact>().WithMany().HasForeignKey(g => g.ContactId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<GiftIdea>().HasOne<MoneyEntry>().WithMany().HasForeignKey(g => g.MoneyEntryId).OnDelete(DeleteBehavior.SetNull);
        // 2.0.0: a settings file's copies go with it
        b.Entity<SettingsVersion>().HasOne<SettingsFile>().WithMany().HasForeignKey(v => v.FileId).OnDelete(DeleteBehavior.Cascade);
        // 2.0.0: a program's installers on the drive go with it (their files when the bin lets them go)
        b.Entity<SoftwareInstaller>().HasOne<SoftwareItem>().WithMany().HasForeignKey(i => i.ItemId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<SoftwareInstaller>().HasIndex(i => i.ItemId);
        // 2.0.0: a habit's days go with it
        b.Entity<HabitCheck>().HasOne<Habit>().WithMany().HasForeignKey(c => c.HabitId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<HabitCheck>().HasIndex(c => new { c.HabitId, c.Day });
        // 2.0.0: a meter's readings go with it
        b.Entity<MeterReading>().HasOne<UtilityMeter>().WithMany().HasForeignKey(r => r.MeterId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<MeterReading>().HasIndex(r => new { r.MeterId, r.Date });
        // 2.0.0: Travel — a trip's plans, bookings, costs and packing go with it
        b.Entity<TripItem>().HasOne<Trip>().WithMany().HasForeignKey(i => i.TripId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<TripItem>().HasIndex(i => new { i.TripId, i.Day });
        b.Entity<FileLink>().HasIndex(l => new { l.Owner, l.OwnerId });
        b.Entity<FileLink>().HasIndex(l => l.FileId);
        b.Entity<GalleryPicture>().HasIndex(p => p.Hash);
        b.Entity<TripPack>().HasOne<Trip>().WithMany().HasForeignKey(p => p.TripId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<TripPack>().HasIndex(p => p.TripId);

        b.Entity<DocAsset>().HasOne<LibraryDoc>().WithMany().HasForeignKey(a => a.DocId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<DocHighlight>().HasOne<LibraryDoc>().WithMany().HasForeignKey(h => h.DocId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<DocHighlight>().HasIndex(h => h.DocId);
        // Folders are kept consistent by the Library itself (deleting one moves its contents up a level).
        b.Entity<LibraryDoc>().HasIndex(d => d.FolderId);

        b.Entity<ReadingSession>().HasOne<Book>().WithMany().HasForeignKey(s => s.BookId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<BookQuote>().HasOne<Book>().WithMany().HasForeignKey(q => q.BookId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<PlaySession>().HasOne<Game>().WithMany().HasForeignKey(s => s.GameId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<Video>().HasOne<VideoChannel>().WithMany().HasForeignKey(v => v.ChannelId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Video>().HasOne<Board>().WithMany().HasForeignKey(v => v.BoardId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<VideoNote>().HasOne<Video>().WithMany().HasForeignKey(n => n.VideoId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<MusicTrack>().HasOne<MusicPlaylist>().WithMany().HasForeignKey(t => t.PlaylistId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<FeedItem>().HasOne<Feed>().WithMany().HasForeignKey(i => i.FeedId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<FeedItem>().HasIndex(i => i.FeedId);
        b.Entity<Payment>().HasOne<Subscription>().WithMany().HasForeignKey(p => p.SubscriptionId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<TrackerItem>().HasOne<Tracker>().WithMany().HasForeignKey(i => i.TrackerId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Flashcard>().HasOne<Deck>().WithMany().HasForeignKey(c => c.DeckId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Flashcard>().HasIndex(c => c.DeckId);
        b.Entity<ReviewLog>().HasOne<Deck>().WithMany().HasForeignKey(r => r.DeckId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ReviewLog>().HasIndex(r => r.ReviewedAt);
        b.Entity<Photo>().HasOne<Album>().WithMany().HasForeignKey(p => p.AlbumId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<SecureValue>().HasIndex(v => v.Key).IsUnique();

        // Money ledger: deleting a category, payee or item leaves its entries uncategorised / unnamed; accounts with entries
        // are archived rather than deleted (the page asks), so their history keeps adding up.
        b.Entity<MoneyEntry>().HasOne<MoneyCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<MoneyEntry>().HasOne<MoneyAccount>().WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<MoneyEntry>().HasOne<MoneyAccount>().WithMany().HasForeignKey(e => e.TransferAccountId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<MoneyEntry>().HasOne<MoneyPayee>().WithMany().HasForeignKey(e => e.PayeeId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<MoneyEntry>().HasOne<MoneyItem>().WithMany().HasForeignKey(e => e.ItemId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<MoneyEntry>().HasIndex(e => e.Date);
        b.Entity<MoneyBudget>().HasOne<MoneyCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<MoneyRule>().HasOne<MoneyCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<LoanPayment>().HasOne<MoneyLoan>().WithMany().HasForeignKey(p => p.LoanId).OnDelete(DeleteBehavior.Cascade);

        // File vault: a file's versions go with it.
        b.Entity<VaultFileVersion>().HasOne<VaultFile>().WithMany().HasForeignKey(v => v.FileId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<VaultFileVersion>().HasIndex(v => v.FileId);
        // Portfolio: pictures go with their piece; a deleted project leaves the piece in place.
        b.Entity<PortfolioImage>().HasOne<PortfolioItem>().WithMany().HasForeignKey(i => i.ItemId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<PortfolioImage>().HasIndex(i => i.ItemId);
        b.Entity<PortfolioItem>().HasOne<Project>().WithMany().HasForeignKey(i => i.ProjectId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<GambleEntry>().HasIndex(e => e.Date);
        // Gamble: the games of a session (Spin & Go) go with it.
        b.Entity<PokerGame>().HasOne<GambleEntry>().WithMany().HasForeignKey(g => g.SessionId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<PokerGame>().HasIndex(g => g.SessionId);
        b.Entity<PokerHandSet>().HasIndex(h => h.FirstAt);
        // 1.4.9: a playlist's places go with it (and with a video that's deleted)
        b.Entity<VideoPlaylistItem>().HasOne<VideoPlaylist>().WithMany().HasForeignKey(i => i.PlaylistId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<VideoPlaylistItem>().HasOne<Video>().WithMany().HasForeignKey(i => i.VideoId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<VideoPlaylistItem>().HasIndex(i => i.PlaylistId);
        // 1.4.4: an account's cached mail goes with it; a recipe's cooking log and a course's study log with them.
        b.Entity<MailMessage>().HasOne<MailAccount>().WithMany().HasForeignKey(m => m.AccountId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<MailMessage>().HasIndex(m => new { m.AccountId, m.RemoteId });
        b.Entity<MailMessage>().HasIndex(m => m.Date);
        b.Entity<RecipeCook>().HasOne<Recipe>().WithMany().HasForeignKey(c => c.RecipeId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<RecipeCook>().HasIndex(c => c.RecipeId);
        b.Entity<StudySession>().HasOne<Course>().WithMany().HasForeignKey(s => s.CourseId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<StudySession>().HasIndex(s => s.CourseId);
        // 1.4.5: Health and Skills. A medicine's dose log goes with it; a skill's practice and milestones with it
        // (sub-skills are moved up a level by the page before a skill is deleted).
        b.Entity<HealthEntry>().HasIndex(e => new { e.Kind, e.Date });
        b.Entity<MedicationDose>().HasOne<Medication>().WithMany().HasForeignKey(d => d.MedicationId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<MedicationDose>().HasIndex(d => d.MedicationId);
        b.Entity<HealthVisit>().HasIndex(v => v.Date);
        b.Entity<SkillPractice>().HasOne<Skill>().WithMany().HasForeignKey(p => p.SkillId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<SkillPractice>().HasIndex(p => p.SkillId);
        b.Entity<SkillMilestone>().HasOne<Skill>().WithMany().HasForeignKey(m => m.SkillId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<SkillMilestone>().HasIndex(m => m.SkillId);
        // 1.5.6: Worlds. A world's pages and relations go with it (a page's relations are removed by the page when it goes).
        b.Entity<WorldPage>().HasOne<World>().WithMany().HasForeignKey(p => p.WorldId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<WorldPage>().HasIndex(p => p.WorldId);
        b.Entity<WorldRelation>().HasOne<World>().WithMany().HasForeignKey(r => r.WorldId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<WorldRelation>().HasIndex(r => r.WorldId);
        // 1.4.6: Stocks. A portfolio's trades go with it; a stock's news with it. A stock with trades isn't deleted (the page
        // asks to delete the trades first), so trades keep their stock. The Money entries made from trades and from Gamble
        // aren't foreign keys: LedgerLinks keeps them in step (an orphan is removed on the next pass).
        b.Entity<StockTrade>().HasOne<StockPortfolio>().WithMany().HasForeignKey(t => t.PortfolioId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<StockTrade>().HasIndex(t => t.PortfolioId);
        b.Entity<StockNewsItem>().HasOne<Stock>().WithMany().HasForeignKey(n => n.StockId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<StockNewsItem>().HasIndex(n => n.PublishedAt);

        ConfigurePrivacy(b);
    }

    /// <summary>
    /// Private items are filtered out at the query level. Children follow their parent: the notes of a private notebook,
    /// the accounts of a private profile, the stickies of a private board and so on are hidden with it.
    /// </summary>
    private void ConfigurePrivacy(ModelBuilder b)
    {
        var configured = new HashSet<Type>();
        void Filter<T>(Expression<Func<T, bool>> filter) where T : class
        {
            b.Entity<T>().HasQueryFilter(filter);
            configured.Add(typeof(T));
        }

        // Each line starts with the tab the rows belong to: a private tab hides all of them while private items are hidden.
        // Notes
        Filter<Notebook>(x => (HiddenTabs & TabBits.Notes) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Note>(n => (HiddenTabs & TabBits.Notes) == 0 && (ShowPrivate || (!n.IsPrivate && (n.NotebookId == null || Notebooks.Any(x => x.Id == n.NotebookId)))));
        // Tasks
        Filter<TaskList>(x => (HiddenTabs & TabBits.Tasks) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<TaskItem>(t => (HiddenTabs & TabBits.Tasks) == 0 && (ShowPrivate || (!t.IsPrivate && (t.ListId == null || TaskLists.Any(x => x.Id == t.ListId)))));
        // Calendar
        Filter<CalendarCategory>(x => (HiddenTabs & TabBits.Calendar) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<CalendarEvent>(e => (HiddenTabs & TabBits.Calendar) == 0 && (ShowPrivate || (!e.IsPrivate && (e.CategoryId == null || CalendarCategories.Any(x => x.Id == e.CategoryId)))));
        Filter<CalendarHoliday>(x => (HiddenTabs & TabBits.Calendar) == 0 && (ShowPrivate || !x.IsPrivate));
        // Projects
        Filter<Project>(x => (HiddenTabs & TabBits.Projects) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Milestone>(m => (HiddenTabs & TabBits.Projects) == 0 && (ShowPrivate || (!m.IsPrivate && Projects.Any(x => x.Id == m.ProjectId))));
        Filter<ProjectResource>(r => (HiddenTabs & TabBits.Projects) == 0 && (ShowPrivate || (!r.IsPrivate && Projects.Any(x => x.Id == r.ProjectId))));
        Filter<ProjectUpdate>(u => (HiddenTabs & TabBits.Projects) == 0 && (ShowPrivate || (!u.IsPrivate && Projects.Any(x => x.Id == u.ProjectId))));
        // Vault
        Filter<VaultProfile>(x => (HiddenTabs & TabBits.Vault) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<VaultAccount>(a => (HiddenTabs & TabBits.Vault) == 0 && (ShowPrivate || (!a.IsPrivate && Profiles.Any(x => x.Id == a.ProfileId))));
        // Contacts, Money, Bookmarks
        Filter<Contact>(x => (HiddenTabs & TabBits.Contacts) == 0 && (ShowPrivate || !x.IsPrivate));
        // 2.0.0: a private contact hides its gift ideas
        Filter<GiftIdea>(g => (HiddenTabs & TabBits.Contacts) == 0 && (ShowPrivate || (!g.IsPrivate && Contacts.Any(x => x.Id == g.ContactId))));
        Filter<Subscription>(x => (HiddenTabs & TabBits.Money) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Payment>(p => (HiddenTabs & TabBits.Money) == 0 && (ShowPrivate || (!p.IsPrivate && Subscriptions.Any(x => x.Id == p.SubscriptionId))));
        // The ledger: an entry is hidden with a private account or category; a budget with its category; payments with their loan.
        Filter<MoneyAccount>(x => (HiddenTabs & TabBits.Money) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<MoneyCategory>(x => (HiddenTabs & TabBits.Money) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<MoneyPayee>(x => (HiddenTabs & TabBits.Money) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<MoneyItem>(x => (HiddenTabs & TabBits.Money) == 0 && (ShowPrivate || !x.IsPrivate));
        // Results from Gamble and Stocks (1.4.6) are hidden with their tab while it's private.
        Filter<MoneyEntry>(e => (HiddenTabs & TabBits.Money) == 0
                                && ((e.GambleEntryId == null && e.SpinMoveId == null) || (HiddenTabs & TabBits.Gamble) == 0)
                                && (e.StockTradeId == null || (HiddenTabs & TabBits.Stocks) == 0)
                                && (ShowPrivate || (!e.IsPrivate
                                && (e.AccountId == null || MoneyAccounts.Any(a => a.Id == e.AccountId))
                                && (e.CategoryId == null || MoneyCategories.Any(c => c.Id == e.CategoryId)))));
        Filter<MoneyBudget>(x => (HiddenTabs & TabBits.Money) == 0 && (ShowPrivate || (!x.IsPrivate && (x.CategoryId == null || MoneyCategories.Any(c => c.Id == x.CategoryId)))));
        Filter<MoneyRule>(x => (HiddenTabs & TabBits.Money) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<MoneyGoal>(x => (HiddenTabs & TabBits.Money) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<MoneyLoan>(x => (HiddenTabs & TabBits.Money) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<LoanPayment>(p => (HiddenTabs & TabBits.Money) == 0 && (ShowPrivate || (!p.IsPrivate && MoneyLoans.Any(l => l.Id == p.LoanId))));
        Filter<Bookmark>(x => (HiddenTabs & TabBits.Bookmarks) == 0 && (ShowPrivate || !x.IsPrivate));
        // Board
        Filter<Board>(x => (HiddenTabs & TabBits.Board) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<StickyNote>(s => (HiddenTabs & TabBits.Board) == 0 && (ShowPrivate || (!s.IsPrivate && Boards.Any(x => x.Id == s.BoardId))));
        // A connection is hidden with its board, and with either note it ties together (a private note takes its strings along).
        Filter<BoardLink>(l => (HiddenTabs & TabBits.Board) == 0 && (ShowPrivate || (!l.IsPrivate && Boards.Any(x => x.Id == l.BoardId)
                                                && Stickies.Any(s => s.Id == l.FromId) && Stickies.Any(s => s.Id == l.ToId))));
        // Sketch, Sheets
        Filter<Sketch>(x => (HiddenTabs & TabBits.Sketch) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Spreadsheet>(x => (HiddenTabs & TabBits.Sheets) == 0 && (ShowPrivate || !x.IsPrivate));
        // Library: a document in a private folder is hidden with it (a private folder's subfolders are marked private too).
        Filter<LibraryFolder>(x => (HiddenTabs & TabBits.Library) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<LibraryDoc>(d => (HiddenTabs & TabBits.Library) == 0 && (ShowPrivate || (!d.IsPrivate && (d.FolderId == null || LibraryFolders.Any(f => f.Id == d.FolderId)))));
        Filter<DocAsset>(a => (HiddenTabs & TabBits.Library) == 0 && (ShowPrivate || (!a.IsPrivate && LibraryDocs.Any(x => x.Id == a.DocId))));
        Filter<DocHighlight>(h => (HiddenTabs & TabBits.Library) == 0 && (ShowPrivate || (!h.IsPrivate && LibraryDocs.Any(x => x.Id == h.DocId))));
        // Photos
        Filter<Album>(x => (HiddenTabs & TabBits.Photos) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Photo>(p => (HiddenTabs & TabBits.Photos) == 0 && (ShowPrivate || (!p.IsPrivate && (p.AlbumId == null || Albums.Any(x => x.Id == p.AlbumId)))));
        // Reading
        Filter<Book>(x => (HiddenTabs & TabBits.Reading) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<ReadingSession>(s => (HiddenTabs & TabBits.Reading) == 0 && (ShowPrivate || (!s.IsPrivate && Books.Any(x => x.Id == s.BookId))));
        Filter<BookQuote>(q => (HiddenTabs & TabBits.Reading) == 0 && (ShowPrivate || (!q.IsPrivate && Books.Any(x => x.Id == q.BookId))));
        // Games: a game in a private category is hidden with it.
        Filter<GameCategory>(x => (HiddenTabs & TabBits.Games) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Game>(g => (HiddenTabs & TabBits.Games) == 0 && (ShowPrivate || (!g.IsPrivate && (g.CategoryId == null || GameCategories.Any(c => c.Id == g.CategoryId)))));
        Filter<PlaySession>(s => (HiddenTabs & TabBits.Games) == 0 && (ShowPrivate || (!s.IsPrivate && Games.Any(x => x.Id == s.GameId))));
        // Watching, Collections
        Filter<WatchCategory>(x => (HiddenTabs & TabBits.Watching) == 0 && (ShowPrivate || !x.IsPrivate));
        // a show in a private section of your own is hidden with it (as games in a private category)
        Filter<WatchItem>(x => (HiddenTabs & TabBits.Watching) == 0 && (ShowPrivate || (!x.IsPrivate && (x.CategoryId == null || WatchCategories.Any(c => c.Id == x.CategoryId)))));
        Filter<Tracker>(x => (HiddenTabs & TabBits.Collections) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<TrackerItem>(i => (HiddenTabs & TabBits.Collections) == 0 && (ShowPrivate || (!i.IsPrivate && Trackers.Any(x => x.Id == i.TrackerId))));
        // Videos: a private group hides its channels, a private channel its videos.
        // 1.4.9: a private Videos tab hides its groups, channels, playlists and videos
        Filter<VideoTab>(x => (HiddenTabs & TabBits.Videos) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<VideoGroup>(x => (HiddenTabs & TabBits.Videos) == 0 && (ShowPrivate || (!x.IsPrivate && (x.TabId == null || VideoTabs.Any(t => t.Id == x.TabId)))));
        Filter<VideoChannel>(c => (HiddenTabs & TabBits.Videos) == 0 && (ShowPrivate || (!c.IsPrivate && (c.GroupId == null || VideoGroups.Any(g => g.Id == c.GroupId))
                                                                                            && (c.TabId == null || VideoTabs.Any(t => t.Id == c.TabId)))));
        Filter<Video>(v => (HiddenTabs & TabBits.Videos) == 0 && (ShowPrivate || (!v.IsPrivate && (v.ChannelId == null || VideoChannels.Any(x => x.Id == v.ChannelId))
                                                                                  && (v.TabId == null || VideoTabs.Any(t => t.Id == v.TabId)))));
        Filter<VideoPlaylist>(p => (HiddenTabs & TabBits.Videos) == 0 && (ShowPrivate || (!p.IsPrivate && (p.TabId == null || VideoTabs.Any(t => t.Id == p.TabId)))));
        Filter<VideoPlaylistItem>(i => (HiddenTabs & TabBits.Videos) == 0 && (ShowPrivate || (!i.IsPrivate && VideoPlaylists.Any(p => p.Id == i.PlaylistId))));
        Filter<VideoNote>(n => (HiddenTabs & TabBits.Videos) == 0 && (ShowPrivate || (!n.IsPrivate && Videos.Any(x => x.Id == n.VideoId))));
        // 1.4.11: the deleted videos' ids are only read past the filters (by the feed), but belong to the tab all the same
        Filter<VideoDeleted>(x => (HiddenTabs & TabBits.Videos) == 0 && (ShowPrivate || !x.IsPrivate));
        // Music, Feeds
        Filter<MusicPlaylist>(x => (HiddenTabs & TabBits.Music) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<MusicTrack>(t => (HiddenTabs & TabBits.Music) == 0 && (ShowPrivate || (!t.IsPrivate && MusicPlaylists.Any(x => x.Id == t.PlaylistId))));
        Filter<Feed>(x => (HiddenTabs & TabBits.Feeds) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<FeedItem>(i => (HiddenTabs & TabBits.Feeds) == 0 && (ShowPrivate || (!i.IsPrivate && Feeds.Any(x => x.Id == i.FeedId))));
        // Flashcards, Clock
        Filter<Deck>(x => (HiddenTabs & TabBits.Flashcards) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Flashcard>(c => (HiddenTabs & TabBits.Flashcards) == 0 && (ShowPrivate || (!c.IsPrivate && Decks.Any(x => x.Id == c.DeckId))));
        Filter<ReviewLog>(r => (HiddenTabs & TabBits.Flashcards) == 0 && (ShowPrivate || (!r.IsPrivate && Decks.Any(x => x.Id == r.DeckId))));
        // Countdowns live in Clock and in the Bucket list (1.4.4): either tab being private and hidden hides them.
        Filter<Countdown>(x => (HiddenTabs & (TabBits.Clock | TabBits.Bucket)) == 0 && (ShowPrivate || !x.IsPrivate));
        // File vault: a version is hidden with its file.
        Filter<VaultFile>(x => (HiddenTabs & TabBits.Files) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<VaultSection>(x => (HiddenTabs & TabBits.Files) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<VaultFileVersion>(v => (HiddenTabs & TabBits.Files) == 0 && (ShowPrivate || (!v.IsPrivate && VaultFiles.Any(f => f.Id == v.FileId))));
        // CV builder, Portfolio (a picture is hidden with its piece), Gamble
        Filter<Resume>(x => (HiddenTabs & TabBits.CV) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<PortfolioItem>(x => (HiddenTabs & TabBits.Portfolio) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<PortfolioImage>(i => (HiddenTabs & TabBits.Portfolio) == 0 && (ShowPrivate || (!i.IsPrivate && PortfolioItems.Any(x => x.Id == i.ItemId))));
        // 1.4.9: a private bankroll hides its sessions (and so their games) and its deposits and withdrawals.
        Filter<SpinBankroll>(x => (HiddenTabs & TabBits.Gamble) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<SpinBankrollMove>(m => (HiddenTabs & TabBits.Gamble) == 0 && (ShowPrivate || (!m.IsPrivate && SpinBankrolls.Any(b => b.Id == m.BankrollId))));
        Filter<GambleEntry>(x => (HiddenTabs & TabBits.Gamble) == 0 && (ShowPrivate || (!x.IsPrivate && (x.BankrollId == 0 || SpinBankrolls.Any(b => b.Id == x.BankrollId)))));
        Filter<PokerGame>(g => (HiddenTabs & TabBits.Gamble) == 0 && (ShowPrivate || (!g.IsPrivate && GambleEntries.Any(e => e.Id == g.SessionId))));
        Filter<PokerHandSet>(x => (HiddenTabs & TabBits.Gamble) == 0 && (ShowPrivate || !x.IsPrivate));
        // 1.4.4: a private mail account hides its messages; a recipe its cooking log; a course its study log.
        Filter<MailAccount>(x => (HiddenTabs & TabBits.Mail) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<MailMessage>(m => (HiddenTabs & TabBits.Mail) == 0 && (ShowPrivate || (!m.IsPrivate && MailAccounts.Any(a => a.Id == m.AccountId))));
        Filter<Snippet>(x => (HiddenTabs & TabBits.Snippets) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Recipe>(x => (HiddenTabs & TabBits.Recipes) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<RecipeCook>(c => (HiddenTabs & TabBits.Recipes) == 0 && (ShowPrivate || (!c.IsPrivate && Recipes.Any(r => r.Id == c.RecipeId))));
        Filter<CheatSheet>(x => (HiddenTabs & TabBits.Cheats) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<BucketItem>(x => (HiddenTabs & TabBits.Bucket) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Course>(x => (HiddenTabs & TabBits.Learning) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<StudySession>(s => (HiddenTabs & TabBits.Learning) == 0 && (ShowPrivate || (!s.IsPrivate && Courses.Any(c => c.Id == s.CourseId))));
        // 1.4.5: a private medicine hides its doses; a private skill its practice and milestones.
        Filter<HealthEntry>(x => (HiddenTabs & TabBits.Health) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Medication>(x => (HiddenTabs & TabBits.Health) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<MedicationDose>(d => (HiddenTabs & TabBits.Health) == 0 && (ShowPrivate || (!d.IsPrivate && Medications.Any(m => m.Id == d.MedicationId))));
        Filter<HealthVisit>(x => (HiddenTabs & TabBits.Health) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Skill>(x => (HiddenTabs & TabBits.Skills) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<SkillPractice>(p => (HiddenTabs & TabBits.Skills) == 0 && (ShowPrivate || (!p.IsPrivate && Skills.Any(s => s.Id == p.SkillId))));
        Filter<SkillMilestone>(m => (HiddenTabs & TabBits.Skills) == 0 && (ShowPrivate || (!m.IsPrivate && Skills.Any(s => s.Id == m.SkillId))));
        // 1.5.6: Worlds. A private world hides its pages; a relation shows while both its pages do.
        Filter<World>(x => (HiddenTabs & TabBits.Worlds) == 0 && (ShowPrivate || !x.IsPrivate));
        // 1.5.7: Pixel studio
        Filter<Sprite>(x => (HiddenTabs & TabBits.Pixels) == 0 && (ShowPrivate || !x.IsPrivate));
        // 1.5.10: Software (a private place only hides itself: its entries stay, without its details)
        Filter<SoftwareItem>(x => (HiddenTabs & TabBits.Software) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<SoftwarePlace>(x => (HiddenTabs & TabBits.Software) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<SoftwareList>(x => (HiddenTabs & TabBits.Software) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<SettingsFile>(x => (HiddenTabs & TabBits.Software) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<SettingsVersion>(v => (HiddenTabs & TabBits.Software) == 0 && (ShowPrivate || (!v.IsPrivate && SettingsFiles.Any(f => f.Id == v.FileId))));
        Filter<SoftwareCategory>(x => (HiddenTabs & TabBits.Software) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<SoftwareInstaller>(x => (HiddenTabs & TabBits.Software) == 0 && (ShowPrivate || (!x.IsPrivate && SoftwareItems.Any(s => s.Id == x.ItemId))));
        // 2.0.0: Invoicing. A private client or issuer hides its invoices (a deleted one leaves them: their ids go to 0).
        Filter<InvoiceParty>(x => (HiddenTabs & TabBits.Invoices) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Invoice>(x => (HiddenTabs & TabBits.Invoices) == 0 && (ShowPrivate || (!x.IsPrivate
            && (x.ClientId == 0 || InvoiceParties.Any(p => p.Id == x.ClientId)) && (x.IssuerId == 0 || InvoiceParties.Any(p => p.Id == x.IssuerId)))));
        // 2.0.0: Home & car. A private thing or vehicle hides its jobs and its log (the home's own jobs have ItemId 0).
        Filter<HomeItem>(x => (HiddenTabs & TabBits.Home) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<HomeJob>(x => (HiddenTabs & TabBits.Home) == 0 && (ShowPrivate || (!x.IsPrivate && (x.ItemId == 0 || HomeItems.Any(i => i.Id == x.ItemId)))));
        Filter<HomeLog>(x => (HiddenTabs & TabBits.Home) == 0 && (ShowPrivate || (!x.IsPrivate && (x.ItemId == 0 || HomeItems.Any(i => i.Id == x.ItemId)))));
        // 2.0.0: Meals. A meal from a recipe goes when the recipe can't be seen (private, or the Recipe book hidden): its name is the recipe's.
        Filter<MealEntry>(x => (HiddenTabs & TabBits.Meals) == 0 && (ShowPrivate || (!x.IsPrivate && (x.RecipeId == null || Recipes.Any(r => r.Id == x.RecipeId)))));
        Filter<MealWeek>(x => (HiddenTabs & TabBits.Meals) == 0 && (ShowPrivate || !x.IsPrivate));
        // 2.0.0: Habits
        Filter<Habit>(x => (HiddenTabs & TabBits.Habits) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<HabitCheck>(x => (HiddenTabs & TabBits.Habits) == 0 && (ShowPrivate || (!x.IsPrivate && Habits.Any(h => h.Id == x.HabitId))));
        // 2.0.0: Meters
        Filter<UtilityMeter>(x => (HiddenTabs & TabBits.Meters) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<MeterReading>(x => (HiddenTabs & TabBits.Meters) == 0 && (ShowPrivate || (!x.IsPrivate && UtilityMeters.Any(m => m.Id == x.MeterId))));
        // 2.0.0: Licences & keys
        Filter<LicenseKey>(x => (HiddenTabs & TabBits.Licenses) == 0 && (ShowPrivate || !x.IsPrivate));
        // 2.0.0: Highlights (the highlights themselves keep their own tabs' privacy, where they're kept)
        Filter<HighlightMark>(x => (HiddenTabs & TabBits.Highlights) == 0 && (ShowPrivate || !x.IsPrivate));
        // 2.0.0: Travel (a private trip's plans and packing are private with it)
        Filter<Trip>(x => (HiddenTabs & TabBits.Travel) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<TripItem>(x => (HiddenTabs & TabBits.Travel) == 0 && (ShowPrivate || (!x.IsPrivate && Trips.Any(t => t.Id == x.TripId))));
        Filter<TripPack>(x => (HiddenTabs & TabBits.Travel) == 0 && (ShowPrivate || (!x.IsPrivate && Trips.Any(t => t.Id == x.TripId))));
        // 2.0.0: files kept with things are the File vault's (its files are filtered as they're read)
        Filter<FileLink>(x => (HiddenTabs & TabBits.Files) == 0 && (ShowPrivate || !x.IsPrivate));
        // 2.0.0: the picture gallery belongs to no tab
        Filter<GalleryPicture>(x => ShowPrivate || !x.IsPrivate);
        // 2.0.0: Audiobooks live in Music
        Filter<Audiobook>(x => (HiddenTabs & TabBits.Music) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<WorldPage>(p => (HiddenTabs & TabBits.Worlds) == 0 && (ShowPrivate || (!p.IsPrivate && Worlds.Any(w => w.Id == p.WorldId))));
        Filter<WorldRelation>(r => (HiddenTabs & TabBits.Worlds) == 0 && (ShowPrivate || (!r.IsPrivate && WorldPages.Any(p => p.Id == r.FromId)
                                                                                         && WorldPages.Any(p => p.Id == r.ToId))));
        // 1.4.6: Stocks. A private portfolio hides its trades; a private stock its trades and news.
        Filter<StockPortfolio>(x => (HiddenTabs & TabBits.Stocks) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<Stock>(x => (HiddenTabs & TabBits.Stocks) == 0 && (ShowPrivate || !x.IsPrivate));
        Filter<StockTrade>(t => (HiddenTabs & TabBits.Stocks) == 0 && (ShowPrivate || (!t.IsPrivate && StockPortfolios.Any(p => p.Id == t.PortfolioId)
                                                                                       && (t.StockId == null || Stocks.Any(s => s.Id == t.StockId)))));
        Filter<StockNewsItem>(n => (HiddenTabs & TabBits.Stocks) == 0 && (ShowPrivate || (!n.IsPrivate && (n.StockId == null || Stocks.Any(s => s.Id == n.StockId)))));
        // 2.0.0: what's in Recently deleted is hidden as the thing was: private, or with its tab(s)
        Filter<BinEntry>(x => (HiddenTabs & x.TabBits) == 0 && (ShowPrivate || !x.IsPrivate));
        // 2.0.0: a tag's own row goes with the Tags tab
        Filter<TagInfo>(x => (HiddenTabs & TabBits.Tags) == 0 && (ShowPrivate || !x.IsPrivate));
        // 2.0.0: a template hides with the tab it makes things for, and when it's private (saved from something private)
        Filter<TemplateItem>(x => (HiddenTabs & (x.Kind == "project" ? TabBits.Projects : x.Kind == "board" ? TabBits.Board : TabBits.Notes)) == 0
                                  && (ShowPrivate || !x.IsPrivate));

        // Everything else only looks at its own flag.
        var own = typeof(AppDbContext).GetMethod(nameof(OwnFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var type in b.Model.GetEntityTypes().Select(e => e.ClrType).Where(t => typeof(Entity).IsAssignableFrom(t) && !configured.Contains(t)).ToList())
            own.MakeGenericMethod(type).Invoke(this, [b]);
    }

    private void OwnFilter<T>(ModelBuilder b) where T : Entity => b.Entity<T>().HasQueryFilter(e => ShowPrivate || !e.IsPrivate);
}
