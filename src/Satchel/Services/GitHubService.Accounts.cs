using System.Text.Json;

namespace Satchel.Services;

/// <summary>The GitHub accounts connected (2.0.0), kept encrypted under one key, and which of them the tab shows.</summary>
public sealed class GitHubAccountList
{
    public List<GitHubAccount> Items { get; set; } = [];
    /// <summary>The login of the account the tab shows (or showed last, while all of them are shown together).</summary>
    public string Current { get; set; } = "";
    /// <summary>The tab shows every account's repositories together (with two or more).</summary>
    public bool ShowAll { get; set; }
}

/// <summary>A token's hourly limit as GitHub last said it (Remaining −1 = not known).</summary>
public readonly record struct GitHubRate(int Limit, int Remaining, DateTime? Reset);

// 2.0.0: several GitHub accounts, each with its own token, pins, notes, choices and what was fetched. The tab shows one of them, or
// all of them together; every account is checked and says what's new.
public sealed partial class GitHubService
{
    private const string AccountsKey = "github.accounts";
    /// <summary>What was fetched for an account is kept under this plus its login in lower case.</summary>
    private const string SnapshotPrefix = "github.snapshot:";

    private GitHubAccountList _accounts = new();
    private readonly Dictionary<string, GitHubSnapshot> _snapshots = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _checking = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Each token's hourly limit ("" = requests without a token, which share this computer's limit).</summary>
    private readonly Dictionary<string, GitHubRate> _rates = new(StringComparer.Ordinal);

    /// <summary>The accounts connected, in the order they were added.</summary>
    public IReadOnlyList<GitHubAccount> Accounts => _accounts.Items;

    /// <summary>The tab shows every account together (only with two or more).</summary>
    public bool ShowAll => _accounts.ShowAll && _accounts.Items.Count > 1;

    /// <summary>The account the tab shows (while all are shown: the one picked last); an empty, unconnected one when there's none.</summary>
    public GitHubAccount Account => Find(_accounts.Current) ?? _accounts.Items.FirstOrDefault() ?? new GitHubAccount();

    /// <summary>What was fetched for <see cref="Account"/>.</summary>
    public GitHubSnapshot Snapshot => SnapshotOf(Account);

    /// <summary>A check of some account is under way.</summary>
    public bool IsBusy
    {
        get { lock (_checking) return _checking.Count > 0; }
    }

    /// <summary>The account with this login (case doesn't matter), if it's connected.</summary>
    public GitHubAccount? Find(string login) =>
        string.IsNullOrEmpty(login) ? null : _accounts.Items.FirstOrDefault(a => string.Equals(a.Login, login, StringComparison.OrdinalIgnoreCase));

    /// <summary>This very account is still in the list (not taken out or replaced while something ran).</summary>
    private bool IsListed(GitHubAccount a) => _accounts.Items.Contains(a);

    /// <summary>What was fetched for an account (an empty snapshot for one that isn't in the list).</summary>
    public GitHubSnapshot SnapshotOf(GitHubAccount a)
    {
        if (!a.IsConnected) return new GitHubSnapshot();
        lock (_snapshots)
        {
            if (_snapshots.TryGetValue(a.Login, out var s)) return s;
            if (!IsListed(a)) return new GitHubSnapshot();
            return _snapshots[a.Login] = new GitHubSnapshot();
        }
    }

    private void SetSnapshot(GitHubAccount a, GitHubSnapshot s)
    {
        CopyRate(a, s);
        lock (_snapshots) _snapshots[a.Login] = s;
    }

    /// <summary>The order a repository two accounts can see is read in: the account shown, then those with a token, then the rest.</summary>
    private List<GitHubAccount> Preferred()
    {
        var shown = Account;
        return _accounts.Items.OrderBy(a => ReferenceEquals(a, shown) ? 0 : a.HasToken ? 1 : 2).ToList();
    }

    /// <summary>The account a repository is read with (null when no account has it).</summary>
    public GitHubAccount? AccountOfRepo(string fullName) =>
        Preferred().FirstOrDefault(a => SnapshotOf(a).Repos.Any(r => string.Equals(r.FullName, fullName, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Every account's repositories together: one that two accounts can see counts once, with the account it's read with.</summary>
    public List<(GitHubRepo Repo, GitHubAccount Account)> AllRepos()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<(GitHubRepo, GitHubAccount)>();
        foreach (var a in Preferred())
            foreach (var r in SnapshotOf(a).Repos)
                if (seen.Add(r.FullName)) list.Add((r, a));
        return list;
    }

    /// <summary>The tab shows this account, or all of them together ("").</summary>
    public async Task ShowAsync(string login)
    {
        await LoadAsync();
        if (login.Length == 0)
        {
            if (_accounts.Items.Count < 2 || _accounts.ShowAll) return;
            _accounts.ShowAll = true;
        }
        else if (Find(login) is { } a)
        {
            if (!ShowAll && string.Equals(_accounts.Current, a.Login, StringComparison.OrdinalIgnoreCase)) return;
            _accounts.Current = a.Login;
            _accounts.ShowAll = false;
        }
        else return;
        await SaveAccountsAsync();
        Changed?.Invoke();
    }

    // ----- kept in the vault -----

    private static string SnapshotKeyOf(string login) => SnapshotPrefix + login.ToLowerInvariant();

    private async Task ReadAccountsAsync()
    {
        var list = new GitHubAccountList();
        var snapshots = new Dictionary<string, GitHubSnapshot>(StringComparer.OrdinalIgnoreCase);
        bool moved = false;
        try
        {
            var saved = await _store.GetSecureAsync(AccountsKey);
            if (!string.IsNullOrWhiteSpace(saved))
                list = JsonSerializer.Deserialize<GitHubAccountList>(saved, Json) ?? new GitHubAccountList();
            else if (await _store.GetSecureAsync(AccountKey) is { Length: > 0 } one)
            {
                // 1.4.9–1.5.19 kept one account under "github.account" and what was fetched under "github.snapshot": it's the first
                // account of the list now, and the old keys go (the token is kept in one place only)
                moved = true;
                GitHubAccount? old = null;
                try { old = JsonSerializer.Deserialize<GitHubAccount>(one, Json); }
                catch (JsonException) { }
                if (old is { IsConnected: true })
                {
                    list.Items.Add(old);
                    list.Current = old.Login;
                    snapshots[old.Login] = await ReadSnapshotAsync(SnapshotKey);
                }
            }
        }
        catch (JsonException) { list = new GitHubAccountList(); }
        list.Items ??= [];
        // one account per profile
        list.Items = list.Items.Where(a => a is { IsConnected: true }).GroupBy(a => a.Login, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        foreach (var a in list.Items)
        {
            a.Pinned ??= [];
            a.Notes = new Dictionary<string, string>(a.Notes ?? [], StringComparer.OrdinalIgnoreCase);
            if (!snapshots.ContainsKey(a.Login)) snapshots[a.Login] = await ReadSnapshotAsync(SnapshotKeyOf(a.Login));
        }
        // 2.0.0: each account's repositories' traffic, kept apart
        var books = new Dictionary<string, GitHubTrafficBook>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in list.Items) books[a.Login] = await ReadTrafficBookAsync(a.Login);
        _accounts = list;
        lock (_snapshots)
        {
            _snapshots.Clear();
            foreach (var (login, s) in snapshots) _snapshots[login] = s;
        }
        lock (_traffic)
        {
            _traffic.Clear();
            foreach (var (login, b) in books) _traffic[login] = b;
        }
        if (!moved) return;
        await SaveAccountsAsync();
        foreach (var a in list.Items) await SaveSnapshotAsync(a);
        await _store.SetSecureAsync(AccountKey, null);
        await _store.SetSecureAsync(SnapshotKey, null);
    }

    private async Task<GitHubSnapshot> ReadSnapshotAsync(string key)
    {
        try
        {
            var text = await _store.GetSecureAsync(key);
            var s = string.IsNullOrWhiteSpace(text) ? new GitHubSnapshot() : JsonSerializer.Deserialize<GitHubSnapshot>(text, Json) ?? new GitHubSnapshot();
            s.Details = new Dictionary<string, GitHubRepoDetails>(s.Details ?? [], StringComparer.OrdinalIgnoreCase);
            s.ReleaseLists = new Dictionary<string, GitHubReleaseList>(s.ReleaseLists ?? [], StringComparer.OrdinalIgnoreCase);
            s.Repos ??= [];
            s.Events ??= [];
            s.Contributions ??= [];
            return s;
        }
        catch (JsonException) { return new GitHubSnapshot(); }
    }

    /// <summary>The accounts (their tokens, pins, notes and choices) and which one the tab shows.</summary>
    public Task SaveAccountsAsync() => _store.SetSecureAsync(AccountsKey, JsonSerializer.Serialize(_accounts, Json));

    private Task SaveSnapshotAsync(GitHubAccount a)
    {
        if (!IsListed(a)) return Task.CompletedTask;
        var s = SnapshotOf(a);
        CopyRate(a, s);
        return _store.SetSecureAsync(SnapshotKeyOf(a.Login), JsonSerializer.Serialize(s, Json));
    }

    /// <summary>Adds an account, or puts it in the place of <paramref name="replacing"/>; it's the one the tab shows from now on.</summary>
    private async Task PutAccountAsync(GitHubAccount account, GitHubAccount? replacing, bool keepSnapshot)
    {
        var items = _accounts.Items;
        int at = replacing != null ? items.IndexOf(replacing) : -1;
        if (at >= 0) items[at] = account;
        else items.Add(account);
        if (replacing != null && !string.Equals(replacing.Login, account.Login, StringComparison.OrdinalIgnoreCase))
        {
            lock (_snapshots) _snapshots.Remove(replacing.Login);
            await _store.SetSecureAsync(SnapshotKeyOf(replacing.Login), null);
            // 2.0.0: its repositories' traffic goes with it (the same profile again keeps it)
            lock (_traffic) _traffic.Remove(replacing.Login);
            await _store.SetSecureAsync(TrafficKeyOf(replacing.Login), null);
        }
        if (!keepSnapshot) SetSnapshot(account, new GitHubSnapshot());
        _accounts.Current = account.Login;
        _accounts.ShowAll = false;
        await SaveAccountsAsync();
    }

    private async Task RemoveAccountAsync(GitHubAccount account)
    {
        _accounts.Items.RemoveAll(a => string.Equals(a.Login, account.Login, StringComparison.OrdinalIgnoreCase));
        lock (_snapshots) _snapshots.Remove(account.Login);
        if (string.Equals(_accounts.Current, account.Login, StringComparison.OrdinalIgnoreCase)) _accounts.Current = _accounts.Items.FirstOrDefault()?.Login ?? "";
        if (_accounts.Items.Count < 2) _accounts.ShowAll = false;
        await SaveAccountsAsync();
        await _store.SetSecureAsync(SnapshotKeyOf(account.Login), null);
        // 2.0.0: and the visitors kept for its repositories
        lock (_traffic) _traffic.Remove(account.Login);
        await _store.SetSecureAsync(TrafficKeyOf(account.Login), null);
    }

    /// <summary>On lock: nothing of the accounts stays in memory.</summary>
    private void ForgetAccounts()
    {
        _accounts = new GitHubAccountList();
        lock (_snapshots) _snapshots.Clear();
        lock (_traffic) _traffic.Clear();
        lock (_rates) _rates.Clear();
    }

    // ----- checks under way, one at a time per account -----

    private bool BeginCheck(GitHubAccount a)
    {
        lock (_checking) return _checking.Add(a.Login);
    }

    private void EndCheck(GitHubAccount a)
    {
        lock (_checking) _checking.Remove(a.Login);
    }

    // ----- each token's hourly limit -----

    /// <summary>Called as answers come in (possibly off the window's thread).</summary>
    private void NoteRate(string token, int limit, int remaining, DateTime? reset)
    {
        lock (_rates)
        {
            var old = _rates.TryGetValue(token, out var o) ? o : new GitHubRate(0, -1, null);
            _rates[token] = new GitHubRate(limit >= 0 ? limit : old.Limit, remaining >= 0 ? remaining : old.Remaining, reset ?? old.Reset);
        }
    }

    /// <summary>A token's hourly limit as GitHub last said it ("" = requests without a token).</summary>
    public GitHubRate RateOf(string token)
    {
        lock (_rates) return _rates.TryGetValue(token, out var r) ? r : new GitHubRate(0, -1, null);
    }

    /// <summary>An account's hourly limit: as GitHub said it this time, else as it was kept (while that hour lasts).</summary>
    public GitHubRate RateOf(GitHubAccount a)
    {
        if (RateOf(a.Token) is { Limit: > 0 } now) return now;
        var s = SnapshotOf(a);
        return s.RateLimit > 0 && s.RateReset is { } reset && reset > DateTime.Now ? new GitHubRate(s.RateLimit, s.RateRemaining, reset) : new GitHubRate(0, -1, null);
    }

    private void CopyRate(GitHubAccount a, GitHubSnapshot s)
    {
        if (RateOf(a.Token) is not { Limit: > 0 } r) return;
        s.RateLimit = r.Limit;
        s.RateRemaining = r.Remaining;
        s.RateReset = r.Reset;
    }

    /// <summary>The token the projects you follow are read with: the shown account's, else the first account's that has one ("" = none).</summary>
    private string FollowToken => Account.HasToken ? Account.Token : _accounts.Items.FirstOrDefault(a => a.HasToken)?.Token ?? "";

    /// <summary>Some account has a token (the projects you follow are read with it: more requests an hour).</summary>
    public bool HasFollowToken => FollowToken.Length > 0;

    /// <summary>The hourly limit the projects you follow are read under.</summary>
    public GitHubRate FollowRate => RateOf(FollowToken);

#if DEBUG
    /// <summary>Tests: these accounts and what was fetched, as if read from the vault (nothing is saved).</summary>
    internal void SetAccountsForTest(IEnumerable<(GitHubAccount Account, GitHubSnapshot Snapshot)> list, string current = "", bool showAll = false)
    {
        var accounts = new GitHubAccountList { Current = current, ShowAll = showAll };
        lock (_snapshots)
        {
            _snapshots.Clear();
            foreach (var (a, s) in list)
            {
                accounts.Items.Add(a);
                _snapshots[a.Login] = s;
            }
        }
        _accounts = accounts;
        _loaded = true;
    }

    /// <summary>Tests: everything read from the vault again, as after unlocking.</summary>
    internal Task ReloadForTestAsync()
    {
        _loaded = false;
        _loading = null;
        return LoadAsync();
    }
#endif
}
