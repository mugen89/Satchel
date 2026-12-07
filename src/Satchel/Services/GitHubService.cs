using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;
using Satchel.Data;
using Satchel.Security;

namespace Satchel.Services;

/// <summary>How the GitHub tab is connected (kept encrypted): whose profile, an optional read-only token, your choices.</summary>
public sealed class GitHubAccount
{
    /// <summary>The profile watched (a username).</summary>
    public string Login { get; set; } = "";
    /// <summary>A personal access token (read-only is enough): private repositories, the contribution calendar, more requests an hour.</summary>
    public string Token { get; set; } = "";
    /// <summary>Whose token it is (when it's the watched profile, private repositories show too).</summary>
    public string TokenLogin { get; set; } = "";
    public DateTime ConnectedAt { get; set; } = DateTime.Now;
    /// <summary>A toast for new stars, forks, issues, pull requests, releases and failed runs.</summary>
    public bool Notify { get; set; } = true;
    /// <summary>Minutes between checks while Satchel is open (0 = only by hand).</summary>
    public int EveryMinutes { get; set; } = 30;
    /// <summary>Repositories pinned to the top (full names); notes of your own about repositories.</summary>
    public List<string> Pinned { get; set; } = [];
    public Dictionary<string, string> Notes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore] public bool HasToken => Token.Trim().Length > 0;
    [JsonIgnore] public bool IsConnected => Login.Trim().Length > 0;
    [JsonIgnore] public bool OwnToken => HasToken && string.Equals(TokenLogin, Login, StringComparison.OrdinalIgnoreCase);
}

public sealed class GitHubProfile
{
    public string Login { get; set; } = "";
    public string Name { get; set; } = "";
    public string Bio { get; set; } = "";
    public string Company { get; set; } = "";
    public string Location { get; set; } = "";
    public string Blog { get; set; } = "";
    public string HtmlUrl { get; set; } = "";
    public string AvatarUrl { get; set; } = "";
    public byte[]? Avatar { get; set; }
    public int PublicRepos { get; set; }
    public int PrivateRepos { get; set; }
    public int Followers { get; set; }
    public int Following { get; set; }
    public DateTime? CreatedAt { get; set; }
}

public sealed class GitHubRepo
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Owner { get; set; } = "";
    public string Description { get; set; } = "";
    public string HtmlUrl { get; set; } = "";
    public string Language { get; set; } = "";
    public bool Private { get; set; }
    public bool Fork { get; set; }
    public bool Archived { get; set; }
    public int Stars { get; set; }
    public int Forks { get; set; }
    public int Watchers { get; set; }
    /// <summary>GitHub's count: open issues and open pull requests together.</summary>
    public int OpenIssues { get; set; }
    /// <summary>Issues are turned on for it (2.0.0; GitHub's "has_issues" — true when the answer doesn't say).</summary>
    public bool HasIssues { get; set; } = true;
    public long SizeKb { get; set; }
    public string DefaultBranch { get; set; } = "";
    public string License { get; set; } = "";
    public List<string> Topics { get; set; } = [];
    public DateTime? CreatedAt { get; set; }
    public DateTime? PushedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    /// <summary>The owner's picture (1.5.3, for the projects you follow).</summary>
    public string OwnerAvatarUrl { get; set; } = "";
}

public sealed class GitHubCommit
{
    public string Sha { get; set; } = "";
    public string Message { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTime? At { get; set; }
    public string HtmlUrl { get; set; } = "";
    public string Title => Message.Split('\n', 2)[0].Trim();
    public string Short => Sha.Length > 7 ? Sha[..7] : Sha;
}

public sealed class GitHubAsset
{
    public string Name { get; set; } = "";
    public int Downloads { get; set; }
    public long Size { get; set; }
    /// <summary>Its download link (1.5.3).</summary>
    public string Url { get; set; } = "";
}

public sealed class GitHubRelease
{
    public string Tag { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime? PublishedAt { get; set; }
    public bool Draft { get; set; }
    public bool Prerelease { get; set; }
    public string HtmlUrl { get; set; } = "";
    public List<GitHubAsset> Assets { get; set; } = [];
    public int Downloads => Assets.Sum(a => a.Downloads);
    /// <summary>Its notes (Markdown) - read for the projects you follow (1.5.3), not for your own.</summary>
    public string Body { get; set; } = "";
}

/// <summary>A repository's latest releases, read on their own (1.5.1) — so every repository shows its releases, not only the ones with details.</summary>
public sealed class GitHubReleaseList
{
    public DateTime At { get; set; }
    /// <summary>The repository's last push when they were read (a newer push reads them again).</summary>
    public DateTime? Pushed { get; set; }
    public List<GitHubRelease> Items { get; set; } = [];
}

public sealed class GitHubIssue
{
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public bool IsPull { get; set; }
    public int Comments { get; set; }
    public List<string> Labels { get; set; } = [];
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string HtmlUrl { get; set; } = "";
}

public sealed class GitHubRun
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Branch { get; set; } = "";
    public string Event { get; set; } = "";
    /// <summary>"queued", "in_progress", "completed"…</summary>
    public string Status { get; set; } = "";
    /// <summary>"success", "failure", "cancelled", "skipped"… ("" while it runs).</summary>
    public string Conclusion { get; set; } = "";
    public int Number { get; set; }
    public DateTime? At { get; set; }
    public string HtmlUrl { get; set; } = "";
    public bool Failed => Conclusion is "failure" or "timed_out" or "startup_failure";
    public bool Running => Status is "queued" or "in_progress" or "waiting" or "pending" or "requested";
}

/// <summary>Views or clones of the last 14 days (owners only).</summary>
public sealed class GitHubTraffic
{
    public int Views { get; set; }
    public int Visitors { get; set; }
    public int Clones { get; set; }
    public int Cloners { get; set; }
}

/// <summary>A repository looked at closely: commits, releases, open issues and pull requests, Actions runs, languages, traffic.</summary>
public sealed class GitHubRepoDetails
{
    public DateTime FetchedAt { get; set; }
    public List<GitHubCommit> Commits { get; set; } = [];
    public List<GitHubRelease> Releases { get; set; } = [];
    public List<GitHubIssue> Issues { get; set; } = [];
    public List<GitHubRun> Runs { get; set; } = [];
    public Dictionary<string, long> Languages { get; set; } = [];
    public GitHubTraffic? Traffic { get; set; }
    public int ReleaseDownloads => Releases.Sum(r => r.Downloads);
}

/// <summary>Something that happened on GitHub (a push, a star, an issue, a release).</summary>
public sealed class GitHubEvent
{
    public string Type { get; set; } = "";
    public string Repo { get; set; } = "";
    public string Actor { get; set; } = "";
    public DateTime At { get; set; }
    public string Text { get; set; } = "";
    public int Commits { get; set; }
    public string Url { get; set; } = "";
}

/// <summary>A day of the contribution calendar.</summary>
public sealed record GitHubDay(DateTime Date, int Count);

/// <summary>Everything fetched last time (kept encrypted), so the tab opens at once and changes can be spotted.</summary>
public sealed class GitHubSnapshot
{
    public DateTime? FetchedAt { get; set; }
    public GitHubProfile? Profile { get; set; }
    public List<GitHubRepo> Repos { get; set; } = [];
    public Dictionary<string, GitHubRepoDetails> Details { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The latest releases of every repository of yours, by full name (1.5.1).</summary>
    public Dictionary<string, GitHubReleaseList> ReleaseLists { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<GitHubEvent> Events { get; set; } = [];
    public List<GitHubDay> Contributions { get; set; } = [];
    public int ContributionsTotal { get; set; }
    public int RateLimit { get; set; }
    public int RateRemaining { get; set; }
    public DateTime? RateReset { get; set; }
    public string LastError { get; set; } = "";
}

/// <summary>What changed since the last check (for the toasts).</summary>
public sealed record GitHubChange(string Repo, string Text, string Url);

/// <summary>
/// The GitHub tab (1.4.9): a profile's repositories and what goes on in them — read from GitHub's public API. With only a
/// username: public repositories, 60 requests an hour (Satchel asks for details only of the repositories you open or pin).
/// With a personal access token (read-only is enough): private repositories too, the contribution calendar, Actions,
/// traffic, 5,000 requests an hour. The token is kept encrypted and only ever sent to api.github.com. While Satchel is open
/// it checks every so often and says when something new happens — stars, forks, issues, pull requests, releases, failed runs.
/// 2.0.0: several accounts (<see cref="Accounts"/>), each with its own token, pins, notes, choices and what was fetched.
/// </summary>
public sealed partial class GitHubService
{
    /// <summary>Where 1.4.9–1.5.19 kept the one account and what was fetched for it (moved into the list of accounts when read).</summary>
    private const string AccountKey = "github.account";
    private const string SnapshotKey = "github.snapshot";
    private const string Api = "https://api.github.com";
    private static readonly HttpClient Http = CreateClient();
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly DataStore _store;
    private readonly WebService _web;
    private readonly ToastService _toasts;
    private readonly NotificationService _notifications;
    private readonly DispatcherTimer _timer;

    public GitHubService(DataStore store, WebService web, ToastService toasts, NotificationService notifications, SessionService session)
    {
        _store = store;
        _web = web;
        _toasts = toasts;
        _notifications = notifications;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
        _timer.Tick += async (_, _) => await CheckDueAsync();
        // 1.5.3: other people's projects you follow are checked on a timer of their own
        _followTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(60) };
        _followTimer.Tick += async (_, _) => await CheckFollowingAsync(quiet: false);
        session.Unlocked += () => _ = StartAsync();
        session.Locked += () =>
        {
            _timer.Stop();
            _followTimer.Stop();
            ForgetAccounts();
            Following = new GitHubFollowing();
            _loaded = false;
            _loading = null;
        };
    }

    private static HttpClient CreateClient()
    {
        var http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            Timeout = TimeSpan.FromSeconds(25)
        };
        // GitHub asks every client for a name of its own (nothing personal in it).
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Satchel/{Core.AppInfo.Version}");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        http.DefaultRequestHeaders.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        return http;
    }

    private bool _loaded;

    /// <summary>Something new was fetched (pages follow).</summary>
    public event Action? Changed;

    private Task? _loading;

    /// <summary>The saved state, read once after unlocking — callers at the same moment share the one read (1.5.3).</summary>
    public Task LoadAsync() => _loaded ? Task.CompletedTask : _loading ??= LoadCoreAsync();

    private async Task LoadCoreAsync()
    {
        try
        {
            await ReadSavedAsync();
            _loaded = true;
        }
        finally { _loading = null; }
        // the projects you follow are in (the sidebar's badge, the pages)
        RaiseFollowing();
    }

    private async Task ReadSavedAsync()
    {
        await ReadAccountsAsync();
        await LoadFollowingAsync();
    }

    /// <summary>On unlock: the saved state, then a check a little later of the accounts not checked for a while, and the timer.</summary>
    public async Task StartAsync()
    {
        if (!Crypto.IsUnlocked) return;
        await LoadAsync();
        _ = StartFollowingAsync();
        if (Accounts.Count == 0) return;
        ApplyTimer();
        var stale = Accounts.Where(a => SnapshotOf(a).FetchedAt is not { } at || DateTime.Now - at > Interval(a)).ToList();
        if (stale.Count == 0) return;
        await Task.Delay(TimeSpan.FromSeconds(8));
        foreach (var a in stale) await CheckAccountAsync(a, quiet: false);
    }

    /// <summary>An account's time between checks (at least 5 minutes; "only when I refresh" counts as 30 for the check after unlocking).</summary>
    private static TimeSpan Interval(GitHubAccount a) => TimeSpan.FromMinutes(Math.Max(5, a.EveryMinutes > 0 ? a.EveryMinutes : 30));

    /// <summary>The timer runs as often as the account checked most often wants.</summary>
    public void ApplyTimer()
    {
        _timer.Stop();
        var every = Accounts.Where(a => a.EveryMinutes > 0).Select(a => a.EveryMinutes).DefaultIfEmpty(0).Min();
        if (every <= 0) return;
        _timer.Interval = TimeSpan.FromMinutes(Math.Max(5, every));
        _timer.Start();
    }

    /// <summary>The timer: each account whose own time between checks has (about) passed.</summary>
    private async Task CheckDueAsync()
    {
        foreach (var a in Accounts.ToList())
            if (a.EveryMinutes > 0 && (SnapshotOf(a).FetchedAt is not { } at || DateTime.Now - at >= Interval(a) - TimeSpan.FromMinutes(1)))
                await CheckAccountAsync(a, quiet: false);
    }

    // ----- connecting -----

    /// <summary>
    /// Checks the username (and the token, when given) and keeps them: a new account, or (2.0.0) <paramref name="editing"/> with a new
    /// token or profile. Null when it worked, else what went wrong.
    /// </summary>
    public async Task<string?> ConnectAsync(string login, string token, GitHubAccount? editing = null)
    {
        await LoadAsync();
        login = login.Trim().TrimStart('@');
        if (login.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(login, UriKind.Absolute, out var u)) login = u.AbsolutePath.Trim('/').Split('/')[0];
        token = token.Trim();
        if (login.Length == 0 && token.Length == 0) return "Type your GitHub username (and a token if you like).";
        if (!_web.IsAvailable) return _web.Enabled ? "Satchel is offline." : "Online features are off (Settings → Sidebar & online).";
        string tokenLogin = "";
        if (token.Length > 0)
        {
            var (status, body, _) = await SendAsync(HttpMethod.Get, "/user", token);
            if (status == HttpStatusCode.Unauthorized) return "GitHub didn't accept that token (it may have expired or been mistyped).";
            if (body == null) return "Couldn't reach GitHub.";
            using var doc = JsonDocument.Parse(body);
            tokenLogin = Str(doc.RootElement, "login");
            if (login.Length == 0) login = tokenLogin;
        }
        var (st, userBody, _) = await SendAsync(HttpMethod.Get, "/users/" + Uri.EscapeDataString(login), token);
        if (st == HttpStatusCode.NotFound) return $"There's no GitHub user called “{login}”.";
        if (st == HttpStatusCode.Forbidden && token.Length == 0) return "GitHub's limit for requests without a token is used up for now (60 an hour) — try again later, or add a token.";
        if (userBody == null) return "Couldn't reach GitHub.";
        using (var doc = JsonDocument.Parse(userBody)) login = Str(doc.RootElement, "login") is { Length: > 0 } l ? l : login;
        // 2.0.0: one account per profile
        if (Find(login) is { } other && !ReferenceEquals(other, editing))
            return editing == null ? $"@{other.Login} is connected already — pick it above (its token is changed from its ⋯ menu)." : $"@{other.Login} is connected already.";
        // the same profile keeps its pins, notes, choices and what was fetched; another profile starts afresh
        var keep = editing != null && string.Equals(editing.Login, login, StringComparison.OrdinalIgnoreCase) ? editing : null;
        var account = new GitHubAccount
        {
            Login = login, Token = token, TokenLogin = tokenLogin, ConnectedAt = DateTime.Now,
            Notify = keep?.Notify ?? true, EveryMinutes = keep?.EveryMinutes ?? 30,
            Pinned = keep?.Pinned ?? [], Notes = keep?.Notes ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        };
        await PutAccountAsync(account, editing, keepSnapshot: keep != null);
        ApplyTimer();
        await CheckAccountAsync(account, quiet: true);
        return null;
    }

    /// <summary>Takes an account out (the one shown, unless another is given): its token, what was fetched, its pins and notes.</summary>
    public async Task DisconnectAsync(GitHubAccount? account = null)
    {
        await LoadAsync();
        account ??= Account;
        if (!account.IsConnected) return;
        await RemoveAccountAsync(account);
        ApplyTimer();
        Changed?.Invoke();
    }

    // ----- checking -----

    /// <summary>Every account, one after another (F5, the dashboard, Refresh while all are shown): what changed.</summary>
    public async Task<List<GitHubChange>> CheckAsync(bool quiet)
    {
        var changes = new List<GitHubChange>();
        if (!Crypto.IsUnlocked) return changes;
        await LoadAsync();
        foreach (var a in Accounts.ToList()) changes.AddRange(await CheckAccountAsync(a, quiet));
        return changes;
    }

    /// <summary>
    /// Fetches an account's profile, its repositories, the latest events (and the contribution calendar with a token), plus the
    /// details of the pinned repositories (and with a token, of those pushed to since last time). Compares with the last
    /// check and, unless <paramref name="quiet"/>, says what's new.
    /// </summary>
    public async Task<List<GitHubChange>> CheckAccountAsync(GitHubAccount account, bool quiet)
    {
        var changes = new List<GitHubChange>();
        if (!Crypto.IsUnlocked) return changes;
        await LoadAsync();
        if (!account.IsConnected || !IsListed(account) || !_web.IsAvailable) return changes;
        // the same account being checked already (the timer's check, say): this one isn't needed
        if (!BeginCheck(account)) return changes;
        Changed?.Invoke();
        try
        {
            var before = SnapshotOf(account);
            var next = new GitHubSnapshot
            {
                Details = new Dictionary<string, GitHubRepoDetails>(before.Details, StringComparer.OrdinalIgnoreCase), Profile = before.Profile,
                ReleaseLists = new Dictionary<string, GitHubReleaseList>(before.ReleaseLists, StringComparer.OrdinalIgnoreCase)
            };
            var token = account.Token;
            // the profile (the avatar only when it changed)
            var (_, user, _) = await SendAsync(HttpMethod.Get, account.OwnToken ? "/user" : "/users/" + Uri.EscapeDataString(account.Login), token);
            if (user != null)
            {
                var p = ReadProfile(user);
                p.Avatar = before.Profile?.AvatarUrl == p.AvatarUrl && before.Profile?.Avatar != null ? before.Profile.Avatar
                    : await _web.GetImageAsync(p.AvatarUrl + (p.AvatarUrl.Contains('?') ? "&" : "?") + "s=160", 160);
                next.Profile = p;
            }
            else if (before.Profile == null) { next.LastError = "Couldn't read the profile."; }
            // the repositories (yours with an own token: private ones too)
            var repos = new List<GitHubRepo>();
            for (int page = 1; page <= 10; page++)
            {
                var path = account.OwnToken
                    ? $"/user/repos?per_page=100&page={page}&sort=pushed&affiliation=owner,collaborator,organization_member"
                    : $"/users/{Uri.EscapeDataString(account.Login)}/repos?per_page=100&page={page}&sort=pushed&type=owner";
                var (status, body, _) = await SendAsync(HttpMethod.Get, path, token);
                if (body == null) { if (status == HttpStatusCode.Forbidden) next.LastError = "GitHub's hourly limit is used up — the rest comes at the next check."; break; }
                var list = ReadRepos(body);
                repos.AddRange(list);
                if (list.Count < 100) break;
            }
            next.Repos = repos.Count > 0 || user != null ? repos : before.Repos;
            // what happened lately
            var (_, events, _) = await SendAsync(HttpMethod.Get, $"/users/{Uri.EscapeDataString(account.Login)}/events{(account.OwnToken ? "" : "/public")}?per_page=100", token);
            next.Events = events != null ? ReadEvents(events) : before.Events;
            // the contribution calendar (GitHub only gives it to signed-in requests)
            if (account.HasToken)
            {
                var (days, total) = await ContributionsAsync(account);
                next.Contributions = days.Count > 0 ? days : before.Contributions;
                next.ContributionsTotal = days.Count > 0 ? total : before.ContributionsTotal;
            }
            next.FetchedAt = DateTime.Now;
            // taken out (or changed) while this ran: what was fetched isn't kept
            if (!IsListed(account)) return changes;
            SetSnapshot(account, next);
            // details: the pinned ones, and (with a token) every repository pushed to since the last check
            var wanted = next.Repos.Where(r => account.Pinned.Contains(r.FullName, StringComparer.OrdinalIgnoreCase)
                    || (account.HasToken && (!before.Details.ContainsKey(r.FullName) || before.Repos.FirstOrDefault(o => o.FullName == r.FullName)?.PushedAt != r.PushedAt) && next.Repos.IndexOf(r) < 30))
                .Take(account.HasToken ? 30 : 4).ToList();
            foreach (var r in wanted)
                if (await FetchDetailsAsync(account, r, save: false) is null) break;
            await FetchReleaseListsAsync(account);
            if (!IsListed(account)) return changes;
            changes = Compare(before, next);
            await SaveSnapshotAsync(account);
            if (!quiet && account.Notify && before.FetchedAt != null) Announce(account, changes);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            SnapshotOf(account).LastError = "The check stopped: " + ex.Message;
        }
        catch (Exception ex)
        {
            App.Log("GitHub check", ex);
            SnapshotOf(account).LastError = "The check stopped: " + ex.Message;
        }
        finally
        {
            EndCheck(account);
            Changed?.Invoke();
        }
        return changes;
    }

    /// <summary>A repository's details (commits, releases, issues, runs, languages, traffic), read with the account that sees it; null when GitHub said no.</summary>
    public Task<GitHubRepoDetails?> FetchDetailsAsync(GitHubRepo r, bool save = true) =>
        AccountOfRepo(r.FullName) is { } a ? FetchDetailsAsync(a, r, save) : Task.FromResult<GitHubRepoDetails?>(null);

    private async Task<GitHubRepoDetails?> FetchDetailsAsync(GitHubAccount account, GitHubRepo r, bool save)
    {
        if (!_web.IsAvailable) return null;
        var token = account.Token;
        var path = "/repos/" + r.FullName;
        var d = new GitHubRepoDetails { FetchedAt = DateTime.Now };
        var (status, commits, _) = await SendAsync(HttpMethod.Get, path + "/commits?per_page=20", token);
        if (commits == null && status == HttpStatusCode.Forbidden) return null;
        if (commits != null) d.Commits = ReadCommits(commits);
        var (_, releases, _) = await SendAsync(HttpMethod.Get, path + "/releases?per_page=50", token);
        if (releases != null) d.Releases = ReadReleases(releases);
        var (_, issues, _) = await SendAsync(HttpMethod.Get, path + "/issues?state=open&per_page=50", token);
        if (issues != null) d.Issues = ReadIssues(issues);
        var (_, langs, _) = await SendAsync(HttpMethod.Get, path + "/languages", token);
        if (langs != null) d.Languages = ReadLanguages(langs);
        var snapshot = SnapshotOf(account);
        // Actions and traffic cost requests: with a token (traffic only for repositories you can push to)
        if (account.HasToken)
        {
            var (_, runs, _) = await SendAsync(HttpMethod.Get, path + "/actions/runs?per_page=15", token);
            if (runs != null) d.Runs = ReadRuns(runs);
            if (account.OwnToken && string.Equals(r.Owner, account.Login, StringComparison.OrdinalIgnoreCase))
            {
                var (sv, views, _) = await SendAsync(HttpMethod.Get, path + "/traffic/views", token);
                var (_, clones, _) = await SendAsync(HttpMethod.Get, path + "/traffic/clones", token);
                if (views != null || clones != null) d.Traffic = ReadTraffic(views, clones);
                _ = sv;
            }
        }
        else if (snapshot.Details.TryGetValue(r.FullName, out var old)) d.Runs = old.Runs;
        snapshot.Details[r.FullName] = d;
        if (save)
        {
            await SaveSnapshotAsync(account);
            Changed?.Invoke();
        }
        return d;
    }

    /// <summary>
    /// The latest releases of an account's repositories (1.5.1), one request each: ones not read yet, ones pushed to since, and the
    /// rest twice a day — a few per check without a token (60 requests an hour), more with one. Repositories whose details were just
    /// read have their releases in those.
    /// </summary>
    private async Task FetchReleaseListsAsync(GitHubAccount account)
    {
        var s = SnapshotOf(account);
        var now = DateTime.Now;
        foreach (var gone in s.ReleaseLists.Keys.Where(k => !s.Repos.Any(r => string.Equals(r.FullName, k, StringComparison.OrdinalIgnoreCase))).ToList())
            s.ReleaseLists.Remove(gone);
        var due = s.Repos.Where(r => !r.Fork)
            .Where(r => !(s.Details.TryGetValue(r.FullName, out var d) && now - d.FetchedAt < TimeSpan.FromMinutes(10)))
            .Where(r => !s.ReleaseLists.TryGetValue(r.FullName, out var l) || l.Pushed != r.PushedAt || now - l.At > TimeSpan.FromHours(12))
            .OrderBy(r => s.ReleaseLists.ContainsKey(r.FullName)).ThenByDescending(r => r.PushedAt)
            .Take(account.HasToken ? 40 : 6).ToList();
        foreach (var r in due)
        {
            var (status, body, _) = await SendAsync(HttpMethod.Get, $"/repos/{r.FullName}/releases?per_page=6", account.Token);
            if (body == null)
            {
                if (status == HttpStatusCode.Forbidden) break; // the hourly limit: the rest next time
                continue;
            }
            s.ReleaseLists[r.FullName] = new GitHubReleaseList { At = now, Pushed = r.PushedAt, Items = ReadReleases(body) };
        }
    }

    /// <summary>A repository's releases (not drafts), newest first — from its details or its release list, whichever was read last (with the account that sees it).</summary>
    public List<GitHubRelease> ReleasesOf(string fullName) => ReleasesOf(AccountOfRepo(fullName) is { } a ? SnapshotOf(a) : Snapshot, fullName);

    /// <summary>A repository's releases in one account's snapshot.</summary>
    public static List<GitHubRelease> ReleasesOf(GitHubSnapshot s, string fullName)
    {
        s.Details.TryGetValue(fullName, out var d);
        s.ReleaseLists.TryGetValue(fullName, out var l);
        var list = d != null && (l == null || d.FetchedAt >= l.At) ? d.Releases : l?.Items ?? [];
        return list.Where(x => !x.Draft).OrderByDescending(x => x.PublishedAt ?? DateTime.MinValue).ToList();
    }

    // ----- what's new -----

    public static List<GitHubChange> Compare(GitHubSnapshot before, GitHubSnapshot after)
    {
        var list = new List<GitHubChange>();
        var old = before.Repos.ToDictionary(r => r.FullName, StringComparer.OrdinalIgnoreCase);
        foreach (var r in after.Repos)
        {
            if (!old.TryGetValue(r.FullName, out var o))
            {
                if (before.FetchedAt != null) list.Add(new GitHubChange(r.FullName, $"New repository: {r.Name}", r.HtmlUrl));
                continue;
            }
            if (r.Stars > o.Stars) list.Add(new GitHubChange(r.FullName, $"{r.Name}: {Plural(r.Stars - o.Stars, "new star", "new stars")} ({r.Stars:#,0})", r.HtmlUrl + "/stargazers"));
            if (r.Forks > o.Forks) list.Add(new GitHubChange(r.FullName, $"{r.Name}: {Plural(r.Forks - o.Forks, "new fork", "new forks")}", r.HtmlUrl + "/forks"));
            if (r.OpenIssues > o.OpenIssues) list.Add(new GitHubChange(r.FullName, $"{r.Name}: {Plural(r.OpenIssues - o.OpenIssues, "new issue or pull request", "new issues or pull requests")}", r.HtmlUrl + "/issues"));
        }
        foreach (var (name, d) in after.Details)
        {
            if (!before.Details.TryGetValue(name, out var od) || ReferenceEquals(od, d)) continue;
            var short_ = name.Split('/').Last();
            foreach (var rel in d.Releases.Where(x => !x.Draft && !od.Releases.Any(y => y.Tag == x.Tag)))
                list.Add(new GitHubChange(name, $"{short_}: release {rel.Tag} published", rel.HtmlUrl));
            foreach (var run in d.Runs.Where(x => x.Failed && !od.Runs.Any(y => y.Id == x.Id && y.Failed)))
                list.Add(new GitHubChange(name, $"{short_}: “{run.Name}” failed on {run.Branch}", run.HtmlUrl));
            foreach (var issue in d.Issues.Where(x => !od.Issues.Any(y => y.Number == x.Number)))
                list.Add(new GitHubChange(name, $"{short_}: {(issue.IsPull ? "pull request" : "issue")} #{issue.Number} {issue.Title}", issue.HtmlUrl));
        }
        // 1.5.1: releases read on their own (said the same way as above, so one found both ways is said once)
        foreach (var (name, l) in after.ReleaseLists)
        {
            if (!before.ReleaseLists.TryGetValue(name, out var ol) || ReferenceEquals(ol, l)) continue;
            var short_ = name.Split('/').Last();
            foreach (var rel in l.Items.Where(x => !x.Draft && !ol.Items.Any(y => y.Tag == x.Tag)
                                                 && !(before.Details.TryGetValue(name, out var bd) && bd.Releases.Any(y => y.Tag == x.Tag))))
                list.Add(new GitHubChange(name, $"{short_}: release {rel.Tag} published", rel.HtmlUrl));
        }
        // a repository whose issue count rose and whose new issues are listed already says it once
        return list.GroupBy(c => c.Text).Select(g => g.First()).ToList();
    }

    private void Announce(GitHubAccount account, List<GitHubChange> changes)
    {
        // a private tab that's hidden says nothing (the toasts would show its repositories)
        if (changes.Count == 0 || Core.PrivacyState.IsTabHidden("GitHub")) return;
        // 2.0.0: with several accounts the toast says whose news it is
        var title = Accounts.Count > 1 ? "GitHub · @" + account.Login : "GitHub";
        if (changes.Count <= 3)
            foreach (var c in changes)
                _notifications.Notify(NotificationSort.News, c.Text, title, page: "GitHub", parameter: c.Repo, durationMs: 9000);
        else
            _notifications.Notify(NotificationSort.News, $"{changes.Count} new things: " + string.Join(" · ", changes.Take(3).Select(c => c.Text)) + " …", title,
                page: "GitHub", durationMs: 12000);
    }

    // ----- the requests -----

    /// <summary>A request to the API: (status, body when it worked, the rate limit left). Keeps the token's rate limit seen last.</summary>
    private async Task<(HttpStatusCode Status, string? Body, int Remaining)> SendAsync(HttpMethod method, string path, string token, string? json = null)
    {
        if (!_web.IsAvailable) return (0, null, -1);
        try
        {
            using var request = new HttpRequestMessage(method, path.StartsWith("http", StringComparison.Ordinal) ? path : Api + path);
            if (token.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (json != null) request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            using var response = await SendRawAsync(request).ConfigureAwait(false);
            int remaining = ReadRate(response, token);
            if (!response.IsSuccessStatusCode) return (response.StatusCode, null, remaining);
            return (response.StatusCode, await response.Content.ReadAsStringAsync().ConfigureAwait(false), remaining);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return (0, null, -1);
        }
    }

    /// <summary>Notes the rate limit GitHub says is left for this token (2.0.0: each token has its own); the requests left (-1 when it didn't say).</summary>
    private int ReadRate(HttpResponseMessage response, string token)
    {
        int remaining = -1, limit = -1;
        DateTime? reset = null;
        if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var rem) && int.TryParse(rem.FirstOrDefault(), out var r)) remaining = r;
        if (response.Headers.TryGetValues("X-RateLimit-Limit", out var lim) && int.TryParse(lim.FirstOrDefault(), out var l)) limit = l;
        if (response.Headers.TryGetValues("X-RateLimit-Reset", out var rs) && long.TryParse(rs.FirstOrDefault(), out var unix))
            reset = DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
        if (remaining >= 0 || limit >= 0 || reset != null) NoteRate(token, limit, remaining, reset);
        return remaining;
    }

#if DEBUG
    /// <summary>Tests answer for GitHub here (nothing goes online).</summary>
    internal static Func<HttpRequestMessage, Task<HttpResponseMessage>>? FakeApi { get; set; }
    private static Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage request) => FakeApi != null ? FakeApi(request) : Http.SendAsync(request);
#else
    private static Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage request) => Http.SendAsync(request);
#endif

    private async Task<(List<GitHubDay> Days, int Total)> ContributionsAsync(GitHubAccount account)
    {
        var query = JsonSerializer.Serialize(new
        {
            query = "query($login:String!){user(login:$login){contributionsCollection{contributionCalendar{totalContributions weeks{contributionDays{date contributionCount}}}}}}",
            variables = new { login = account.Login }
        });
        var (_, body, _) = await SendAsync(HttpMethod.Post, "/graphql", account.Token, query);
        var days = new List<GitHubDay>();
        if (body == null) return (days, 0);
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("data", out var data) || !data.TryGetProperty("user", out var u) || u.ValueKind != JsonValueKind.Object) return (days, 0);
            var cal = u.GetProperty("contributionsCollection").GetProperty("contributionCalendar");
            int total = cal.TryGetProperty("totalContributions", out var t) ? t.GetInt32() : 0;
            foreach (var w in cal.GetProperty("weeks").EnumerateArray())
                foreach (var d in w.GetProperty("contributionDays").EnumerateArray())
                    if (DateTime.TryParse(Str(d, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                        days.Add(new GitHubDay(date.Date, d.TryGetProperty("contributionCount", out var c) ? c.GetInt32() : 0));
            return (days, total);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return (days, 0); }
    }

    // ----- reading GitHub's answers (public for the tests) -----

    private static string Str(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static int Int(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
    private static long Long(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;
    private static bool Bool(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    private static DateTime? When(JsonElement e, string name) => Str(e, name) is { Length: > 0 } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.LocalDateTime : null;

    public static GitHubProfile ReadProfile(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var e = doc.RootElement;
        return new GitHubProfile
        {
            Login = Str(e, "login"), Name = Str(e, "name"), Bio = Str(e, "bio"), Company = Str(e, "company"), Location = Str(e, "location"), Blog = Str(e, "blog"),
            HtmlUrl = Str(e, "html_url"), AvatarUrl = Str(e, "avatar_url"), PublicRepos = Int(e, "public_repos"), PrivateRepos = Int(e, "total_private_repos"),
            Followers = Int(e, "followers"), Following = Int(e, "following"), CreatedAt = When(e, "created_at")
        };
    }

    public static List<GitHubRepo> ReadRepos(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<GitHubRepo>();
        // a search answers {"items": [...]} (1.5.3)
        var root = doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("items", out var items) ? items : doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in root.EnumerateArray())
            if (e.ValueKind == JsonValueKind.Object) list.Add(ReadRepo(e));
        return list;
    }

    /// <summary>One repository (1.5.3: also on its own, for a project you follow).</summary>
    public static GitHubRepo ReadRepo(JsonElement e) => new()
    {
        Id = Long(e, "id"), Name = Str(e, "name"), FullName = Str(e, "full_name"), Owner = e.TryGetProperty("owner", out var o) ? Str(o, "login") : "",
        OwnerAvatarUrl = e.TryGetProperty("owner", out var o2) ? Str(o2, "avatar_url") : "",
        Description = Str(e, "description"), HtmlUrl = Str(e, "html_url"), Language = Str(e, "language"), Private = Bool(e, "private"), Fork = Bool(e, "fork"),
        Archived = Bool(e, "archived"), Stars = Int(e, "stargazers_count"), Forks = Int(e, "forks_count"), Watchers = Int(e, "subscribers_count"),
        OpenIssues = Int(e, "open_issues_count"), SizeKb = Long(e, "size"), DefaultBranch = Str(e, "default_branch"),
        HasIssues = !(e.TryGetProperty("has_issues", out var hasIssues) && hasIssues.ValueKind == JsonValueKind.False),
        License = e.TryGetProperty("license", out var lic) && lic.ValueKind == JsonValueKind.Object ? Str(lic, "spdx_id") : "",
        Topics = e.TryGetProperty("topics", out var t) && t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : "").Where(x => x.Length > 0).ToList() : [],
        CreatedAt = When(e, "created_at"), PushedAt = When(e, "pushed_at"), UpdatedAt = When(e, "updated_at")
    };

    public static List<GitHubCommit> ReadCommits(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<GitHubCommit>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var c = e.TryGetProperty("commit", out var cc) ? cc : default;
            var author = e.TryGetProperty("author", out var a) && a.ValueKind == JsonValueKind.Object ? Str(a, "login") : "";
            if (author.Length == 0 && c.ValueKind == JsonValueKind.Object && c.TryGetProperty("author", out var ca)) author = Str(ca, "name");
            list.Add(new GitHubCommit
            {
                Sha = Str(e, "sha"), Message = c.ValueKind == JsonValueKind.Object ? Str(c, "message") : "", Author = author, HtmlUrl = Str(e, "html_url"),
                At = c.ValueKind == JsonValueKind.Object && c.TryGetProperty("author", out var ca2) ? When(ca2, "date") : null
            });
        }
        return list;
    }

    /// <param name="notes">Keep each release's notes (for the projects you follow), at most <paramref name="notesLimit"/> characters.</param>
    public static List<GitHubRelease> ReadReleases(string json, bool notes = false, int notesLimit = 8000)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<GitHubRelease>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var body = notes ? Str(e, "body") : "";
            list.Add(new GitHubRelease
            {
                Tag = Str(e, "tag_name"), Name = Str(e, "name"), PublishedAt = When(e, "published_at") ?? When(e, "created_at"), Draft = Bool(e, "draft"), Prerelease = Bool(e, "prerelease"),
                HtmlUrl = Str(e, "html_url"), Body = body.Length > notesLimit ? body[..notesLimit] : body,
                Assets = e.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array
                    ? assets.EnumerateArray().Select(x => new GitHubAsset { Name = Str(x, "name"), Downloads = Int(x, "download_count"), Size = Long(x, "size"), Url = Str(x, "browser_download_url") }).ToList() : []
            });
        }
        return list;
    }

    public static List<GitHubIssue> ReadIssues(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<GitHubIssue>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in doc.RootElement.EnumerateArray())
            list.Add(new GitHubIssue
            {
                Number = Int(e, "number"), Title = Str(e, "title"), Author = e.TryGetProperty("user", out var u) ? Str(u, "login") : "", IsPull = e.TryGetProperty("pull_request", out _),
                Comments = Int(e, "comments"), CreatedAt = When(e, "created_at"), UpdatedAt = When(e, "updated_at"), HtmlUrl = Str(e, "html_url"),
                Labels = e.TryGetProperty("labels", out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray().Select(x => Str(x, "name")).Where(x => x.Length > 0).ToList() : []
            });
        return list;
    }

    public static List<GitHubRun> ReadRuns(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<GitHubRun>();
        if (!doc.RootElement.TryGetProperty("workflow_runs", out var runs) || runs.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in runs.EnumerateArray())
            list.Add(new GitHubRun
            {
                Id = Long(e, "id"), Name = Str(e, "name"), Branch = Str(e, "head_branch"), Event = Str(e, "event"), Status = Str(e, "status"), Conclusion = Str(e, "conclusion"),
                Number = Int(e, "run_number"), At = When(e, "created_at"), HtmlUrl = Str(e, "html_url")
            });
        return list;
    }

    public static Dictionary<string, long> ReadLanguages(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var map = new Dictionary<string, long>();
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return map;
        foreach (var p in doc.RootElement.EnumerateObject())
            if (p.Value.ValueKind == JsonValueKind.Number) map[p.Name] = p.Value.GetInt64();
        return map;
    }

    private static GitHubTraffic ReadTraffic(string? views, string? clones)
    {
        var t = new GitHubTraffic();
        if (views != null) { using var d = JsonDocument.Parse(views); t.Views = Int(d.RootElement, "count"); t.Visitors = Int(d.RootElement, "uniques"); }
        if (clones != null) { using var d = JsonDocument.Parse(clones); t.Clones = Int(d.RootElement, "count"); t.Cloners = Int(d.RootElement, "uniques"); }
        return t;
    }

    public static List<GitHubEvent> ReadEvents(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<GitHubEvent>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var type = Str(e, "type");
            var repo = e.TryGetProperty("repo", out var r) ? Str(r, "name") : "";
            var actor = e.TryGetProperty("actor", out var a) ? Str(a, "login") : "";
            var p = e.TryGetProperty("payload", out var pl) ? pl : default;
            var at = When(e, "created_at") ?? DateTime.Now;
            var url = "https://github.com/" + repo;
            string text;
            int commits = 0;
            switch (type)
            {
                case "PushEvent":
                    commits = p.ValueKind == JsonValueKind.Object ? (Int(p, "size") is > 0 and var size ? size : p.TryGetProperty("commits", out var cs) && cs.ValueKind == JsonValueKind.Array ? cs.GetArrayLength() : 1) : 1;
                    var branch = Str(p, "ref").Replace("refs/heads/", "");
                    text = $"pushed {Plural(commits, "commit", "commits")} to {(branch.Length > 0 ? branch : "a branch")}";
                    if (p.ValueKind == JsonValueKind.Object && p.TryGetProperty("commits", out var list2) && list2.ValueKind == JsonValueKind.Array && list2.GetArrayLength() > 0)
                        text += ": " + Str(list2[list2.GetArrayLength() - 1], "message").Split('\n')[0];
                    break;
                case "CreateEvent": text = Str(p, "ref_type") is "repository" ? "created the repository" : $"created {Str(p, "ref_type")} {Str(p, "ref")}".Trim(); break;
                case "DeleteEvent": text = $"deleted {Str(p, "ref_type")} {Str(p, "ref")}".Trim(); break;
                case "WatchEvent": text = "starred it"; break;
                case "ForkEvent": text = "forked it"; break;
                case "ReleaseEvent":
                    var rel = p.ValueKind == JsonValueKind.Object && p.TryGetProperty("release", out var rr) ? rr : default;
                    text = $"{Str(p, "action")} release {Str(rel, "tag_name")}".Trim();
                    url = Str(rel, "html_url") is { Length: > 0 } ru ? ru : url;
                    break;
                case "IssuesEvent":
                    var issue = p.ValueKind == JsonValueKind.Object && p.TryGetProperty("issue", out var ii) ? ii : default;
                    text = $"{Str(p, "action")} issue #{Int(issue, "number")}: {Str(issue, "title")}";
                    url = Str(issue, "html_url") is { Length: > 0 } iu ? iu : url;
                    break;
                case "PullRequestEvent":
                    var pr = p.ValueKind == JsonValueKind.Object && p.TryGetProperty("pull_request", out var pp) ? pp : default;
                    text = $"{Str(p, "action")} pull request #{Int(pr, "number")}: {Str(pr, "title")}";
                    url = Str(pr, "html_url") is { Length: > 0 } pu ? pu : url;
                    break;
                case "IssueCommentEvent": text = "commented on an issue"; break;
                case "PullRequestReviewEvent": text = "reviewed a pull request"; break;
                case "PublicEvent": text = "made it public"; break;
                case "MemberEvent": text = "added a collaborator"; break;
                default: text = type.Replace("Event", "").ToLowerInvariant(); break;
            }
            list.Add(new GitHubEvent { Type = type, Repo = repo, Actor = actor, At = at, Text = text, Commits = commits, Url = url });
        }
        return list;
    }

    private static string Plural(int n, string one, string many) => $"{n:#,0} {(n == 1 ? one : many)}";
}
