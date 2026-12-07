#if DEBUG
using System.Collections.Specialized;
using System.IO;
using System.Text;
using System.Windows.Controls;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "The list as a file" (<c>--debug-v200-only AsFile</c>): what you follow written as Satchel's .json (groups with
/// their colours, each with its group, tags, note, what counts as news, toasts and your version — nothing read from GitHub) and as
/// Markdown (headings, links, tags, notes under them), and both read back; a damaged one, someone else's JSON. Through the made-up
/// GitHub: saved, forgotten and added back (asked first), added again (nothing to do), merged into what you follow (its tags, and a
/// note and a group where there's none), the Markdown added back, any other file's projects listed to pick from, a file with no
/// projects, one GitHub doesn't have and a line that isn't one, added while offline. The look, light and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private const string WinchSeven200 = "harbor-tools/winch#7";
    private const string WinchNote200 = "Hauls anchors.\n\nSecond paragraph — with `code` in it.\n  indented line";

    /// <summary>A list as it might be: two groups (one folded, one empty), four followed, tags, notes, how they're checked.</summary>
    private static GitHubFollowing FileSample200() => new()
    {
        Groups =
        [
            new GitHubFollowGroup { Name = "Deck", Color = "amber", Collapsed = true },
            new GitHubFollowGroup { Name = "Rigging", Color = "sky" },
            new GitHubFollowGroup { Name = "Empty one", Color = "rose" }
        ],
        Items =
        [
            new GitHubFollow
            {
                FullName = Winch200, Group = "Deck", Labels = ["cli", "to try"], Note = WinchNote200, Watch = GitHubWatch.Prereleases, Notify = false,
                Have = "1.2", HaveFrom = @"C:\Tools\winch.exe", SnoozedUntil = DateTime.Now.AddDays(3), Repo = new GitHubRepo { FullName = Winch200, Description = "Hauls anchors without the `backache`." }
            },
            new GitHubFollow { FullName = Capstan200, Group = "Rigging", Watch = GitHubWatch.Commits },
            new GitHubFollow { FullName = "harbor-tools/winch", Number = 7, Group = "Deck", Issue = new GitHubFollowedIssue { Title = "Winch slips in the rain" } },
            new GitHubFollow { FullName = Brine200, Labels = ["salt"] }
        ]
    };

    // ===== offline =====

    private static Task AsFileRead200(StringBuilder log)
    {
        var now = DateTime.Now;
        var sample = FileSample200();
        var json = GitHubFollowFiles.ToJson(GitHubFollowFiles.From(sample, now));
        var back = GitHubFollowFiles.Read(json, out var problem);
        Check(log, problem == null && back != null && json.Contains("\"kind\": \"satchel-github-following\"", StringComparison.Ordinal) && json.Contains('\n'),
            "saved as Satchel's .json — readable, and known again");
        if (back == null) return Task.CompletedTask;
        var w = back.Items.FirstOrDefault(x => x.Key == Winch200);
        var c = back.Items.FirstOrDefault(x => x.Key == Capstan200);
        var i = back.Items.FirstOrDefault(x => x.Key == WinchSeven200);
        Check(log, string.Join(", ", back.Groups.Select(g => $"{g.Name} {g.Color}{(g.Collapsed == true ? " folded" : "")}")) == "Deck amber folded, Rigging sky, Empty one rose",
            "its groups, with their colours, folded or not — an empty one too");
        Check(log, w is { Group: "Deck", Note: WinchNote200, Watch: GitHubWatch.Prereleases, Notify: false, Have: "1.2" } && w.Tags is ["cli", "to try"]
                   && c is { Group: "Rigging", Watch: GitHubWatch.Commits, Notify: null, Tags: null, Note: null } && i is { Group: "Deck", Watch: null }
                   && back.Items.Count == 4 && back.Items.All(x => x.Added != null),
            "each: its group, tags, note (as it was), what counts as news, toasts, the version you have — the usual ones left out");
        Check(log, !json.Contains("winch.exe", StringComparison.Ordinal) && !json.Contains("snooze", StringComparison.OrdinalIgnoreCase) && !json.Contains("backache", StringComparison.Ordinal)
                   && json.Contains("Second paragraph — with", StringComparison.Ordinal),
            "not in it: where the version is read from (a path on this computer), a snooze, what's read from GitHub — “—” stays readable");

        var md = GitHubFollowFiles.ToMarkdown(sample, now);
        var lines = md.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        Check(log, lines[0].StartsWith(GitHubFollowFiles.MarkdownMark, StringComparison.Ordinal) && lines.Contains("# Following on GitHub")
                   && lines.Contains("## Deck") && lines.Contains("## Empty one") && lines.Contains("## Not in a group")
                   && lines.Contains("- [harbor-tools/winch](https://github.com/harbor-tools/winch) — Hauls anchors without the 'backache'. `#cli` `#to try`")
                   && lines.Contains("- [harbor-tools/winch#7](https://github.com/harbor-tools/winch/issues/7) — Winch slips in the rain")
                   && lines.Contains("  Hauls anchors.") && lines.Contains("    indented line")
                   && Array.IndexOf(lines, "## Deck") < Array.IndexOf(lines, "## Not in a group") && lines.Any(l => l.StartsWith("Saved from Satchel on ", StringComparison.Ordinal) && l.EndsWith("3 projects and 1 issue or pull request, in 3 groups.", StringComparison.Ordinal)),
            "as Markdown: a heading for each group (the ones in none last), a line for each — its link, what it is, your tags — and your note under it");
        var fromMd = GitHubFollowFiles.Read(md, out problem);
        var wm = fromMd?.Items.FirstOrDefault(x => x.Key == Winch200);
        Check(log, problem == null && fromMd != null && string.Join(", ", fromMd.Groups.Select(g => g.Name)) == "Deck, Rigging, Empty one" && fromMd.Items.Count == 4
                   && wm is { Group: "Deck", Note: WinchNote200, Watch: null } && wm.Tags is ["cli", "to try"]
                   && fromMd.Items.FirstOrDefault(x => x.Key == Brine200) is { Group: null, Note: null } b && b.Tags is ["salt"]
                   && fromMd.Items.Any(x => x is { Key: WinchSeven200, Group: "Deck" }),
            "the Markdown read back: its groups (the empty one too), each one's group, tags and note — paragraphs and indents kept");
        var noGroups = new GitHubFollowing { Items = [new GitHubFollow { FullName = Tether200, Note = "Kites." }] };
        var md2 = GitHubFollowFiles.ToMarkdown(noGroups, now);
        Check(log, !md2.Contains("## ", StringComparison.Ordinal) && GitHubFollowFiles.Read(md2, out _) is { Groups.Count: 0, Items: [{ Key: Tether200, Note: "Kites.", Group: null }] },
            "no groups: no headings");

        var damaged = json[..(json.Length / 2)];
        Check(log, GitHubFollowFiles.Read(damaged, out problem) == null && problem?.StartsWith("It's a list Satchel saved, but it's damaged (line ", StringComparison.Ordinal) == true
                   && problem.EndsWith(") — nothing was added.", StringComparison.Ordinal),
            $"a damaged one says so: “{problem}”");
        Check(log, GitHubFollowFiles.Read("{\"items\": [{\"key\": \"a/b\"}]}", out problem) == null && problem == null && GitHubFollowFiles.Read(SailingReadme200, out problem) == null && problem == null
                   && GitHubFollowFiles.Read("\uFEFF\r\n" + json, out _) != null,
            "someone else's JSON or an awesome list isn't Satchel's list (a BOM and blank lines before it are fine)");
        Check(log, GitHubFollowFiles.KeyOf("https://github.com/harbor-tools/winch/issues/7") == WinchSeven200 && GitHubFollowFiles.KeyOf("https://github.com/harbor-tools/winch/pull/7") == WinchSeven200
                   && GitHubFollowFiles.KeyOf("not a project") == null && GitHubFollowFiles.CleanTags(["#cli", "CLI", " ", "rust"]) is ["cli", "rust"]
                   && GitHubFollowFiles.CleanNote("  \r\n ") == "" && GitHubFollowFiles.CleanNote("a\r\nb  ") == "a\nb" && GitHubFollowFiles.CleanHave(" 1.2  beta\n") == "1.2 beta"
                   && GitHubFollowFiles.IsGroupColor("amber") && !GitHubFollowFiles.IsGroupColor("purple"),
            "a file's keys (links too), tags, notes, versions and colours tidied");
        Check(log, GitHubFollowFiles.CountText(1, 0, 0) == "1 project" && GitHubFollowFiles.CountText(0, 0, 1) == "nothing followed, in 1 group",
            "the counts in words");
        return Task.CompletedTask;
    }

    // ===== through the made-up GitHub =====

    private static async Task AsFileAdd200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var (github, fol) = await ManySetup200Async(vm);
        // with a token or not, the hour has room for them all
        ManyLeft200(github, 59);
        var toasts = Svc<ToastService>();
        var said = new List<string>();
        void Record(object? s, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null) foreach (var t in e.NewItems.OfType<ToastViewModel>()) said.Add(t.Message);
        }
        toasts.Toasts.CollectionChanged += Record;
        var settings = Svc<SettingsService>().Current;
        try
        {
            // a list: followed, grouped, tagged, noted
            var r0 = await github.FollowManyAsync([Winch200, Capstan200, Brine200, WinchSeven200]);
            var winch = github.FindFollowed(Winch200)!;
            var capstan = github.FindFollowed(Capstan200)!;
            await github.AddGroupAsync("Deck", "amber");
            await github.SetGroupAsync([winch, github.FindFollowedKey(WinchSeven200)!], "Deck");
            await github.SetLabelsAsync(winch, ["cli", "to try"]);
            await github.SetNoteAsync(winch, WinchNote200);
            winch.Watch = GitHubWatch.Prereleases;
            winch.Have = "1.0";
            capstan.Notify = false;
            github.FindGroup("Deck")!.Collapsed = true;
            await github.SaveFollowingAsync();
            Check(log, r0.Added.Count == 4 && github.Following.Items.Count == 4, "four followed, two in Deck, Winch tagged and noted");

            var jsonPath = Path.Combine(dir, "following.json");
            var mdPath = Path.Combine(dir, "following.md");
            int mark = said.Count;
            bool savedJson = await fol.SaveListAsync(jsonPath);
            bool savedMd = await fol.SaveListAsync(mdPath);
            Check(log, savedJson && savedMd && File.Exists(jsonPath) && File.ReadAllText(mdPath).StartsWith(GitHubFollowFiles.MarkdownMark, StringComparison.Ordinal)
                       && said.Skip(mark).FirstOrDefault() == "Saved 3 projects and 1 issue or pull request, in 1 group — following.json",
                $"saved as .json and as Markdown: “{said.Skip(mark).FirstOrDefault()}”");

            // forgotten, and added back
            SetFollowing1519(new GitHubFollowing { Notify = true, EveryMinutes = 0, Items = [] });
            await github.SaveFollowingAsync();
            fol.Fill();
            mark = said.Count;
            int asked = _fake200.Count;
            var running = fol.AddFromFileAsync(jsonPath);
            var ask = await Dialog1411<ConfirmDialogViewModel>();
            Check(log, ask is { Title: "Add what's in following.json?" } && ask.Message.StartsWith("It follows 3 projects and 1 issue or pull request, with their groups, tags and notes. It adds a group.", StringComparison.Ordinal),
                $"asked first: “{ask?.Title}” — {ask?.Message}");
            ask?.ConfirmCommand.Execute(null);
            await running;
            winch = github.FindFollowed(Winch200)!;
            var deck = github.FindGroup("Deck");
            Check(log, github.Following.Items.Count == 4 && winch is { Group: "Deck", Note: WinchNote200, Watch: GitHubWatch.Prereleases, Have: "1.0", Notify: true } && winch.Labels is ["cli", "to try"]
                       && github.FindFollowed(Capstan200) is { Notify: false, Group: "" } && github.FindFollowedKey(WinchSeven200) is { Group: "Deck" } && deck is { Color: "amber", Collapsed: true },
                "added back: Deck (amber, folded), Winch's tags, note, pre-releases and version, Capstan without toasts, the issue in Deck");
            Check(log, !github.Following.Items.Any(GitHubUpdates.IsWaiting) && _fake200.Count > asked && said.Skip(mark).Contains("Following 3 projects and 1 issue or pull request from following.json"),
                $"read from GitHub straight away: “{string.Join(" | ", said.Skip(mark))}”");
            Check(log, fol.Rows.Count > 0, "listed");

            // again: nothing to do
            mark = said.Count;
            await fol.AddFromFileAsync(jsonPath);
            Check(log, said.Skip(mark).SequenceEqual(["You follow everything in following.json already"]) && Svc<DialogService>().Dialogs.OfType<ConfirmDialogViewModel>().All(d => d.IsClosing),
                "added again: nothing to do, nothing asked");

            // merged into what you follow: its tags, and a note and a group where there's none
            await github.SetLabelsAsync(winch, ["mine"]);
            await github.SetNoteAsync(winch, "");
            await github.SetGroupAsync([winch], "");
            winch.Watch = GitHubWatch.Releases;
            await github.SaveFollowingAsync();
            mark = said.Count;
            running = fol.AddFromFileAsync(jsonPath);
            ask = await Dialog1411<ConfirmDialogViewModel>();
            Check(log, ask?.Message == "One you follow already gets its tags — and its note and group where they have none. 3 you follow already stay as they are.",
                $"asked: {ask?.Message}");
            ask?.ConfirmCommand.Execute(null);
            await running;
            Check(log, winch is { Group: "Deck", Note: WinchNote200, Watch: GitHubWatch.Releases } && winch.Labels is ["mine", "cli", "to try"]
                       && said.Skip(mark).SequenceEqual(["One you followed already got its tags and notes"]),
                $"merged: Winch keeps its own (its tag, releases only) and gets the list's tags, note and group — “{said.Skip(mark).FirstOrDefault()}”");

            // the Markdown, added back
            SetFollowing1519(new GitHubFollowing { Notify = true, EveryMinutes = 0, Items = [] });
            await github.SaveFollowingAsync();
            running = fol.AddFromFileAsync(mdPath);
            ask = await Dialog1411<ConfirmDialogViewModel>();
            ask?.ConfirmCommand.Execute(null);
            await running;
            winch = github.FindFollowed(Winch200)!;
            Check(log, github.Following.Items.Count == 4 && winch is { Group: "Deck", Note: WinchNote200, Watch: GitHubWatch.Releases } && winch.Labels is ["cli", "to try"]
                       && github.FindFollowedKey(WinchSeven200) is { Group: "Deck" } && github.FindGroup("Deck") != null,
                "the Markdown added back: groups, tags and notes (how each is checked stays in the .json)");

            // any other file: its projects, to pick from
            var other = Path.Combine(dir, "harbour-tools.md");
            File.WriteAllText(other, "# Harbour tools\n\n## Mooring\n\n- [Bollard](https://github.com/harbor-tools/bollard) - Tie up here.\n- [Cleat](https://github.com/harbor-tools/cleat) - Two horns.\n\nA bug: https://github.com/harbor-tools/winch/issues/7\n\nharbor-tools/capstan\n");
            await fol.AddFromFileAsync(other);
            Check(log, fol is { PicksKind: "file", PicksTitle: "In harbour-tools.md", IsBatch: true } && string.Join(", ", fol.Picks.Select(p => p.Key)) == $"{Bollard200}, {Cleat200}, {WinchSeven200}, {Capstan200}"
                       && fol.Picks[0] is { Section: "Mooring" } && fol.Picks[0].Repo.Description == "Tie up here." && fol.FollowAllText == "Follow all 2",
                $"another file: listed to pick from ({string.Join(", ", fol.Picks.Select(p => p.Key))}), “{fol.FollowAllText}”");
            await fol.FollowAllCommand.ExecuteAsync(null);
            Check(log, github.FindFollowed(Bollard200) != null && github.FindFollowed(Cleat200) != null, "Follow all: the two not followed yet");
            fol.ClosePicksCommand.Execute(null);

            var empty = Path.Combine(dir, "empty.txt");
            File.WriteAllText(empty, "Just words, no links.\n");
            mark = said.Count;
            await fol.AddFromFileAsync(empty);
            var broken = Path.Combine(dir, "broken.json");
            File.WriteAllText(broken, File.ReadAllText(jsonPath)[..200]);
            await fol.AddFromFileAsync(broken);
            Check(log, said.Count - mark == 2 && said[mark] == "There are no GitHub projects in empty.txt" && said[mark + 1].StartsWith("It's a list Satchel saved, but it's damaged", StringComparison.Ordinal) && !fol.HasPicks,
                $"no projects in it; a damaged one: “{said[^1]}”");

            // one GitHub doesn't have, a line that isn't one
            var odd = Path.Combine(dir, "odd.json");
            File.WriteAllText(odd, "{ \"kind\": \"satchel-github-following\", \"version\": 1, \"items\": [ { \"key\": \"ghost-ship/nothing\" }, { \"key\": \"not a project\" }, { \"key\": \"kite-works/tether\", \"tags\": [\"#kites\"] } ] }");
            mark = said.Count;
            running = fol.AddFromFileAsync(odd);
            ask = await Dialog1411<ConfirmDialogViewModel>();
            Check(log, ask?.Message.StartsWith("It follows 2 projects, with their groups, tags and notes. One line isn't a project and is left out.", StringComparison.Ordinal) == true, $"asked: {ask?.Message}");
            ask?.ConfirmCommand.Execute(null);
            await running;
            Check(log, github.FindFollowed(Ghost200) == null && github.FindFollowed(Tether200) is { Labels: ["kites"] }
                       && said.Skip(mark).Contains("Following 1 project from odd.json") && said.Skip(mark).Contains("GitHub doesn't have ghost-ship/nothing (or it's private) — it isn't followed"),
                $"the one GitHub doesn't have isn't followed: {string.Join(" | ", said.Skip(mark))}");

            // offline: kept, read when Satchel is back online
            SetFollowing1519(new GitHubFollowing { Notify = true, EveryMinutes = 0, Items = [] });
            await github.SaveFollowingAsync();
            settings.OnlineFeatures = false;
            mark = said.Count;
            asked = _fake200.Count;
            running = fol.AddFromFileAsync(jsonPath);
            ask = await Dialog1411<ConfirmDialogViewModel>();
            ask?.ConfirmCommand.Execute(null);
            await running;
            Check(log, github.Following.Items.Count == 4 && github.Following.Items.All(GitHubUpdates.IsWaiting) && _fake200.Count == asked
                       && said.Skip(mark).Contains("Following 3 projects and 1 issue or pull request from following.json — they're read when Satchel is online again"),
                $"offline: added, read when Satchel is online again ({_fake200.Count - asked} asked)");
            settings.OnlineFeatures = true;
            await github.CheckFollowingAsync(quiet: true);
            Check(log, !github.Following.Items.Any(GitHubUpdates.IsWaiting), "online again: the check reads them");
        }
        finally
        {
            settings.OnlineFeatures = true;
            toasts.Toasts.CollectionChanged -= Record;
        }
    }

    // ===== the look =====

    private static async Task AsFileLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var (github, fol) = await ManySetup200Async(vm);
            await github.FollowManyAsync([Winch200, Capstan200, Brine200]);
            await github.AddGroupAsync("Deck", "amber");
            await github.SetGroupAsync([github.FindFollowed(Winch200)!], "Deck");
            var path = Path.Combine(dir, "following-look.json");
            await fol.SaveListAsync(path);
            SetFollowing1519(new GitHubFollowing { Notify = true, EveryMinutes = 0, Items = [] });
            await github.SaveFollowingAsync();
            fol.Fill();
            var running = fol.AddFromFileAsync(path);
            var ask = await Dialog1411<ConfirmDialogViewModel>();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "list-file-ask.png"));
            var texts = FindVisuals<TextBlock>(window).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            Check(log, ask != null && texts.Contains("Add what's in following-look.json?") && texts.Any(t => t.StartsWith("It follows 3 projects", StringComparison.Ordinal)),
                "asked first, on screen");
            ask?.ConfirmCommand.Execute(null);
            await running;
            var other = Path.Combine(dir, "harbour-look.md");
            File.WriteAllText(other, "# Harbour tools\n\n## Mooring\n\n- [Bollard](https://github.com/harbor-tools/bollard) - Tie up here.\n- [Cleat](https://github.com/harbor-tools/cleat) - Two horns.\n- [Winch](https://github.com/harbor-tools/winch) - Hauls.\n");
            await fol.AddFromFileAsync(other);
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "list-file-picks.png"));
            texts = FindVisuals<TextBlock>(window).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            Check(log, texts.Contains("In harbour-look.md") && texts.Contains("Tie up here."), "another file's projects, to pick from");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "list-file-picks-dark.png"));
            settings.Theme = theme;
            await Task.Delay(400);
            fol.ClosePicksCommand.Execute(null);
        }
        finally
        {
            settings.Theme = theme;
        }
    }
}
#endif
