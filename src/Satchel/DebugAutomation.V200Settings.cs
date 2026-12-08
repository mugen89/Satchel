#if DEBUG
using System.IO;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Software: settings files" (<c>--debug-v200-only Settings</c>): the line-by-line comparison and how a file
/// here stands against its copies; keeping one (a first copy, encrypted), a change kept by itself (and not in Recently
/// changed), one kept by hand, what changed; a copy put here — the file there before kept first, as a backup that isn't the
/// newest — and Undo; a file missing here and one never kept here, put here together, and Undo; a copy and a file deleted
/// and put back; opened by its id; the look, light and dark. Every file is in the test's own folder — never a real profile's.
/// </summary>
internal static partial class DebugAutomation
{
    private static string SettingsDir200(string dir, string sub)
    {
        var folder = Path.Combine(dir, "settings-files", sub);
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Software's Settings files, with none kept yet (the test's own database).</summary>
    private static async Task<SoftwareViewModel> SettingsPage200Async(MainWindowViewModel vm)
    {
        var page = await PageAsync<SoftwareViewModel>(vm, "Software", null, 900);
        await Svc<DataStore>().RunAsync(db =>
        {
            db.SettingsVersions.IgnoreQueryFilters().ExecuteDelete();
            db.SettingsFiles.IgnoreQueryFilters().ExecuteDelete();
        });
        await page.LoadAsync();
        page.SelectedFilter = page.SettingsFilesFilter;
        await Task.Delay(300);
        Svc<ToastService>().Toasts.Clear();
        return page;
    }

    /// <summary>One kept as you would: Keep a settings file…, its name and where it is, Keep it.</summary>
    private static async Task<SettingsFile?> SettingsAdd200Async(SoftwareViewModel page, string name, string path)
    {
        var running = page.AddSettingsFileCommand.ExecuteAsync(null);
        var add = await Dialog1411<SettingsFileDialogViewModel>();
        if (add == null) return null;
        add.Name = name;
        add.Path = path;
        add.SaveCommand.Execute(null);
        await running;
        return page.SettingsList.FirstOrDefault(f => f.Name == name);
    }

    private static List<SettingsVersion> SettingsStored200() =>
        Svc<DataStore>().Run(db => db.SettingsVersions.IgnoreQueryFilters().AsNoTracking().OrderBy(v => v.Id).ToList());

    // ===== the comparison, and how a file stands =====

    private static Task SettingsDiff200Async(string dir, StringBuilder log)
    {
        // ----- line by line -----
        var twenty = string.Join("\n", Enumerable.Range(1, 20).Select(i => $"line {i}"));
        var diff = SettingsFiles.Compare(twenty, twenty.Replace("line 10", "line ten"))!;
        Check(log, diff.Count == 8 && diff[0] is { IsGap: true, Text: "7 lines the same" } && diff[1].Text == "line 8" && diff[3] is { IsRemoved: true, Text: "line 10", Old: 10 }
                   && diff[4] is { IsAdded: true, Text: "line ten", New: 10 } && diff[6].Text == "line 12" && diff[7] is { IsGap: true, Text: "8 lines the same" }
                   && SettingsFiles.Summary(diff) == "1 line added, 1 taken out",
            $"one line changed: {string.Concat(diff.Select(d => d.Kind))} — {SettingsFiles.Summary(diff)}, two lines around it, the rest left out");
        var same = SettingsFiles.Compare(twenty.Replace("\n", "\r\n"), twenty)!;
        Check(log, same.Count == 0 && SettingsFiles.Summary(same) == "No change", "Windows' line ends against the others: no change");
        var added = SettingsFiles.Compare("a\nb", "a\nb\nc\nd")!;
        var removed = SettingsFiles.Compare("x\ny\nz", "z")!;
        Check(log, SettingsFiles.Summary(added) == "2 lines added" && added.Count(d => d.IsAdded) == 2 && SettingsFiles.Summary(removed) == "2 taken out",
            $"added at the end: {SettingsFiles.Summary(added)}; taken from the top: {SettingsFiles.Summary(removed)}");
        var rewritten = SettingsFiles.Compare(string.Join("\n", Enumerable.Range(1, 1000).Select(i => $"old {i}")), string.Join("\n", Enumerable.Range(1, 1000).Select(i => $"new {i}")))!;
        Check(log, rewritten.Count == SettingsFiles.MaxShown + 1 && rewritten[^1] is { IsGap: true, Text: "500 more lines not shown" },
            $"rewritten from top to bottom: the first {SettingsFiles.MaxShown} lines, then “{rewritten[^1].Text}”");
        var huge = SettingsFiles.Compare(string.Join("\n", Enumerable.Range(1, 3000).Select(i => $"a{i}")), string.Join("\n", Enumerable.Range(1, 3000).Select(i => $"b{i}")));
        Check(log, huge == null, "too long to compare line by line: none (the dialog says so)");
        Check(log, !SettingsFiles.IsText([0x41, 0x00, 0x42]) && SettingsFiles.IsText("a = 1"u8.ToArray()) && SettingsFiles.Text([0xEF, 0xBB, 0xBF, (byte)'h', (byte)'i']) == "hi",
            "a NUL: not text; the UTF-8 mark is left out of the text");

        // ----- reading it -----
        var folder = SettingsDir200(dir, "service");
        var small = Path.Combine(folder, "small.conf");
        File.WriteAllText(small, "a = 1\n");
        var big = Path.Combine(folder, "big.conf");
        File.WriteAllBytes(big, new byte[SettingsFiles.MaxBytes + 1]);
        var (bytes, problem) = SettingsFiles.Read(small);
        var (_, gone) = SettingsFiles.Read(Path.Combine(folder, "not-there.conf"));
        var (_, tooBig) = SettingsFiles.Read(big);
        File.Delete(big);
        Check(log, bytes != null && Encoding.UTF8.GetString(bytes) == "a = 1\n" && problem == null && gone == "missing" && tooBig == "too big",
            $"read: {bytes?.Length} bytes; not there: {gone}; over 2 MB: {tooBig}");

        // ----- how the file here stands (Home = 7 is here, Office = 8 another place; newest first) -----
        byte[] a = "a = 1\n"u8.ToArray(), b = "a = 2\n"u8.ToArray(), c = "a = 3\n"u8.ToArray();
        static string Where(SettingsVersion v) => v.PlaceId == 7 ? "Home" : v.PlaceId == 8 ? "Office" : v.Computer;
        static SettingsVersion V(byte[] content, int place, int minutesAgo, string reason = "") => new()
        {
            Hash = SettingsFiles.Hash(content), PlaceId = place, Computer = place == 0 ? SoftwareService.ThisComputer : "", TakenAt = DateTime.Now.AddMinutes(-minutesAgo),
            Reason = reason, Size = content.Length
        };
        var copies = new List<SettingsVersion> { V(b, 8, 10), V(a, 7, 60) };
        (string State, string Text) St(byte[]? here, string? why, List<SettingsVersion> list, int place) => SettingsFiles.StateOf(here, why, list, place, Where);
        Check(log, St(a, null, [], 7).State == "none" && St(null, "missing", [], 7).State == "absent" && St(null, "missing", copies, 7) is { State: "missing" } missing
                   && missing.Text.StartsWith("Not on this computer — the newest copy is from Office", StringComparison.Ordinal),
            $"none kept yet; neither here nor kept; not here: “{St(null, "missing", copies, 7).Text}”");
        Check(log, St(b, null, copies, 7).State == "same" && St(a, null, copies, 7) is { State: "older" } older && older.Text.StartsWith("An older copy — Office has a newer one", StringComparison.Ordinal)
                   && St(c, null, copies, 7) is { State: "changed" } changed && changed.Text.StartsWith("Changed here since the copy of", StringComparison.Ordinal)
                   && St(c, null, copies, 9).State == "different" && St(null, "too big", copies, 7) is { State: "unreadable", Text: "Too big to keep (more than 2 MB)" },
            $"the newest; “{St(a, null, copies, 7).Text}”; “{St(c, null, copies, 7).Text}”; never kept at a third place: different; too big: unreadable");
        var withBackup = new List<SettingsVersion> { V(c, 7, 1, "before"), V(b, 8, 10), V(a, 7, 60) };
        Check(log, St(b, null, withBackup, 7).State == "same" && SettingsFiles.Newest(withBackup)?.Hash == SettingsFiles.Hash(b)
                   && SettingsFiles.Newest([V(c, 7, 1, "before")])?.Reason == "before",
            "the file there before a copy was put over it: kept, but not the newest version (unless there's nothing else)");
        var newerHere = new List<SettingsVersion> { V(b, 7, 5), V(a, 7, 60) };
        Check(log, St(a, null, newerHere, 7).Text.StartsWith("An older copy — a newer one was kept here", StringComparison.Ordinal), $"older than one kept here: “{St(a, null, newerHere, 7).Text}”");
        Check(log, SettingsFiles.IsFromHere(V(a, 0, 5), 7) && SettingsFiles.IsFromHere(V(a, 7, 5), 7) && !SettingsFiles.IsFromHere(V(a, 8, 5), 7) && SettingsFiles.IsFromHere(V(a, 0, 5), 0),
            "from here: this place, or this computer before it had a place");
        return Task.CompletedTask;
    }

    // ===== kept: a first copy, a change by itself, by hand, what changed =====

    private static async Task SettingsKeep200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        string Last() => toasts.Toasts.LastOrDefault()?.Message ?? "";
        var folder = SettingsDir200(dir, "keep");
        var git = Path.Combine(folder, "gitconfig");
        File.WriteAllText(git, "[user]\n\tname = Mara Iliev\n\temail = mara@example.test\n[core]\n\tautocrlf = true\n");
        var page = await SettingsPage200Async(vm);
        Check(log, page is { IsSettingsOpen: true, IsListShown: false, HasSettingsFiles: false, Selected: null } && page.ListTitle == "Settings files"
                   && page.SettingsFilesFilter.IsSelected && page.SetupFilters.Contains(page.SettingsFilesFilter),
            "Settings files, under Setting up a computer: a view of its own, none kept yet");

        // ----- kept: a first copy -----
        var running = page.AddSettingsFileCommand.ExecuteAsync(null);
        var add = await Dialog1411<SettingsFileDialogViewModel>();
        Check(log, add is { IsNew: true, IsEdit: false, AutoKeep: true } && add.Presets.Count == 7 && add.Presets.Any(p => p.Path == @"%USERPROFILE%\.gitconfig"),
            $"the usual ones offered: {string.Join(", ", add?.Presets.Select(p => p.Name) ?? [])}");
        if (add != null)
        {
            add.SaveCommand.Execute(null);
            Check(log, add.Error != null && !add.IsClosing, $"no path: “{add.Error}”");
            add.Path = git;
            Check(log, add.Error == null && add.HereText == "Here: " + git, $"a path: {add.HereText}");
            add.Name = "Git (made-up)";
            add.SaveCommand.Execute(null);
        }
        await running;
        var file = page.SettingsList.FirstOrDefault();
        var stored = SettingsStored200();
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + Path.DirectorySeparatorChar;
        Check(log, file is { DisplayName: "Git (made-up)", HereState: "same", CopiesText: "1 copy" } && ReferenceEquals(page.SelectedSettings, file) && page.HasSettingsFiles
                   && (file.Path.StartsWith("%USERPROFILE%", StringComparison.Ordinal) || !git.StartsWith(profile, StringComparison.OrdinalIgnoreCase))
                   && stored.Count == 1 && stored[0].Content is { } first && first.SequenceEqual(File.ReadAllBytes(git)) && stored[0].Reason == ""
                   && Last() == "Git (made-up) — a first copy is kept",
            $"kept: “{file?.HereText}”, {file?.CopiesText}, where: {file?.Path}; “{Last()}”");
        Check(log, BinScalar200("SELECT COUNT(*) FROM \"SettingsVersions\" WHERE instr(\"Content\", CAST('mara@example.test' AS BLOB)) > 0") == 0
                   && BinScalar200("SELECT COUNT(*) FROM \"SettingsFiles\" WHERE \"Path\" LIKE '%gitconfig%' OR \"Name\" LIKE '%(made-up)%'") == 0,
            "the copy, its name and where it is are encrypted in the database");

        // ----- changed here: kept by itself, and not in Recently changed -----
        toasts.Toasts.Clear();
        File.AppendAllText(git, "[alias]\n\tco = checkout\n");
        await page.LookAtSettingsAsync(keep: true);
        stored = SettingsStored200();
        Check(log, file is { HereState: "same", CopiesText: "2 copies" } && stored.Count == 2 && stored[1].Reason == "auto" && page.SettingsCopyRows.Count == 2
                   && page.SettingsCopyRows[0] is { IsNewest: true, IsLikeHere: true } && page.SettingsCopyRows[0].Detail.Contains("kept when it changed", StringComparison.Ordinal)
                   && !page.SettingsCopyRows[1].IsNewest && !page.SettingsCopyRows[1].IsLikeHere
                   && Last() == "A settings file changed here: a copy of it is kept",
            $"changed here: “{Last()}” — {file?.CopiesText}, the newest like the file here");

        // ----- kept by hand only, with a note -----
        running = page.EditSettingsFileCommand.ExecuteAsync(file);
        var edit = await Dialog1411<SettingsFileDialogViewModel>();
        Check(log, edit is { IsEdit: true, IsNew: false, AutoKeep: true, Name: "Git (made-up)" } && edit.HereText.StartsWith("Here: ", StringComparison.Ordinal), $"its dialog: {edit?.HereText}");
        if (edit != null)
        {
            edit.AutoKeep = false;
            edit.Notes = "The made-up laptop's too";
            edit.SaveCommand.Execute(null);
        }
        await running;
        File.AppendAllText(git, "\tst = status\n");
        toasts.Toasts.Clear();
        await page.LookAtSettingsAsync(keep: true);
        Check(log, file is { AutoKeep: false, Notes: "The made-up laptop's too", HereState: "changed", NeedsAttention: true, CopiesText: "2 copies" }
                   && file.HereText.StartsWith("Changed here since the copy of", StringComparison.Ordinal) && toasts.Toasts.Count == 0
                   && page is { CanKeepSettingsCopy: true, CanCompareSettings: true, CanPutSettingsHere: true } && page.SettingsCopyRows.All(r => !r.IsLikeHere),
            $"not kept by itself any more: “{file?.HereText}”");

        // ----- what changed -----
        running = page.CompareSettingsCommand.ExecuteAsync(null);
        var cmp = await Dialog1411<SettingsCompareDialogViewModel>();
        Check(log, cmp is { Summary: "1 line added", HasLines: true, Heading: "Git (made-up)" } && cmp.Lines.Count(l => l.IsAdded) == 1 && cmp.Lines.First(l => l.IsAdded).Text == "\tst = status"
                   && cmp.From.EndsWith("to the file here", StringComparison.Ordinal),
            $"what changed: {cmp?.Summary} — {cmp?.From}");
        cmp?.CancelCommand.Execute(null);
        await running;

        // ----- kept by hand (and not twice) -----
        toasts.Toasts.Clear();
        await page.KeepSettingsCopyCommand.ExecuteAsync(null);
        Check(log, file is { HereState: "same", CopiesText: "3 copies" } && Last() == "Git (made-up) — a copy is kept" && !page.CanKeepSettingsCopy, $"Keep a copy: “{Last()}”");
        await page.KeepSettingsCopyCommand.ExecuteAsync(null);
        Check(log, file?.CopiesText == "3 copies" && Last() == "No change since the newest copy", $"again: “{Last()}”");
        await Task.Delay(300);
        stored = SettingsStored200();
        var recent = store.Run(db => db.RecentChanges.IgnoreQueryFilters().Where(r => r.ItemType == nameof(SettingsVersion)).Select(r => r.ItemId).ToList());
        var auto = stored.First(v => v.Reason == "auto").Id;
        Check(log, recent.Count == 2 && !recent.Contains(auto), $"in Recently changed: the copies kept by you ({recent.Count}), not the one kept by itself");
    }

    // ===== a copy put here, the file there before kept, Undo =====

    private static async Task SettingsPut200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var toasts = Svc<ToastService>();
        string Last() => toasts.Toasts.LastOrDefault()?.Message ?? "";
        var folder = SettingsDir200(dir, "put");
        var profile = Path.Combine(folder, "profile.ps1");
        const string v1 = "# a made-up profile\nSet-Alias ll Get-ChildItem\n";
        File.WriteAllText(profile, v1);
        var page = await SettingsPage200Async(vm);
        var file = await SettingsAdd200Async(page, "PowerShell profile (made-up)", profile);
        File.AppendAllText(profile, "Set-Alias g git\n");
        await page.KeepSettingsCopyCommand.ExecuteAsync(null);
        File.AppendAllText(profile, "Set-Alias k kubectl\n");
        await page.KeepSettingsCopyCommand.ExecuteAsync(null);
        var v3 = File.ReadAllBytes(profile);
        Check(log, file is { CopiesText: "3 copies", HereState: "same" }, $"three copies: {file?.CopiesText}");

        // ----- the oldest put here -----
        var running = page.PutSettingsHereCommand.ExecuteAsync(page.SettingsCopyRows[^1]);
        var confirm = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, confirm?.Title == "Put PowerShell profile (made-up) here?" && confirm.Message.Contains("is kept as a copy first", StringComparison.Ordinal) && confirm.Message.Contains(profile, StringComparison.Ordinal),
            $"asked first: “{confirm?.Title}” — {confirm?.Message}");
        confirm?.ConfirmCommand.Execute(null);
        await running;
        Check(log, File.ReadAllText(profile) == v1 && file is { HereState: "older", CopiesText: "3 copies" } && file.HereText.StartsWith("An older copy — a newer one was kept here", StringComparison.Ordinal)
                   && Last() == "PowerShell profile (made-up) — put here" && page.SettingsCopyRows[^1].IsLikeHere,
            $"put here: “{file?.HereText}” (no copy of what was there: it's one already); “{Last()}”");
        toasts.Toasts.LastOrDefault()?.Action?.Invoke();
        await Until(() => file?.HereState == "same", 30);
        Check(log, File.ReadAllBytes(profile).SequenceEqual(v3) && file?.HereState == "same", "Undo: the file as it was");

        // ----- the newest put over a change: the change kept first, as a backup -----
        File.AppendAllText(profile, "Set-Alias t terraform\n");
        await page.LookAtSettingsAsync(keep: false);
        Check(log, file?.HereState == "changed", "changed here");
        running = page.PutSettingsHereCommand.ExecuteAsync(null);
        confirm = await Dialog1411<ConfirmDialogViewModel>();
        confirm?.ConfirmCommand.Execute(null);
        await running;
        var backup = page.SettingsCopyRows.FirstOrDefault(r => r.Copy.Reason == "before");
        Check(log, File.ReadAllBytes(profile).SequenceEqual(v3) && file is { HereState: "same", CopiesText: "4 copies" } && backup is { IsNewest: false, IsLikeHere: false }
                   && backup.Detail.Contains("the file there before a copy was put over it", StringComparison.Ordinal) && page.SettingsCopyRows.Single(r => r.IsNewest).IsLikeHere,
            $"the newest put back: {file?.HereText}; what was there kept — “{backup?.Detail}”, not the newest");
        toasts.Toasts.LastOrDefault()?.Action?.Invoke();
        await Until(() => file?.HereState == "changed", 30);
        Check(log, File.ReadAllText(profile).EndsWith("Set-Alias t terraform\n", StringComparison.Ordinal) && file?.HereState == "changed"
                   && page.SettingsCopyRows.FirstOrDefault(r => r.Copy.Reason == "before")?.IsLikeHere == true,
            $"Undo: the change back — “{file?.HereText}”");

        // ----- a copy opened -----
        running = page.OpenSettingsCopyCommand.ExecuteAsync(page.SettingsCopyRows.First(r => r.IsNewest));
        var copy = await Dialog1411<SettingsCopyDialogViewModel>();
        Check(log, copy is { CanPut: true, CanCompare: true, Heading: "PowerShell profile (made-up)" } && copy.Text.Contains("Set-Alias k kubectl", StringComparison.Ordinal)
                   && !copy.Text.Contains("terraform", StringComparison.Ordinal) && copy.When.Contains(" · ", StringComparison.Ordinal),
            $"a copy opened: {copy?.When} — {copy?.Detail}");
        copy?.CancelCommand.Execute(null);
        await running;
    }

    // ===== a new computer: one missing, one never kept here — put here together, Undo =====

    private static async Task SettingsNewPc200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        string Last() => toasts.Toasts.LastOrDefault()?.Message ?? "";
        var folder = SettingsDir200(dir, "new-pc");
        var termFolder = Path.Combine(folder, "terminal");
        if (Directory.Exists(termFolder)) Directory.Delete(termFolder, true);
        var term = Path.Combine(termFolder, "settings.json");
        var code = Path.Combine(folder, "code-settings.json");
        File.WriteAllText(code, "{\n  \"editor.fontSize\": 14\n}\n");
        var page = await SettingsPage200Async(vm);
        var t = new SettingsFile { Name = "Windows Terminal (made-up)", Path = SoftwareService.Shorten(term), SortOrder = 1 };
        var c = new SettingsFile { Name = "VS Code settings (made-up)", Path = SoftwareService.Shorten(code), SortOrder = 2 };
        await store.AddAsync(t);
        await store.AddAsync(c);
        // kept on another computer
        var termBytes = "{\n  \"theme\": \"made-up dark\"\n}\n"u8.ToArray();
        var codeBytes = "{\n  \"editor.fontSize\": 15\n}\n"u8.ToArray();
        foreach (var (f, bytes) in new[] { (t, termBytes), (c, codeBytes) })
            await store.AddAsync(new SettingsVersion
            {
                FileId = f.Id, Computer = "MADE-UP-LAPTOP", TakenAt = DateTime.Now.AddDays(-2), Content = bytes, Hash = SettingsFiles.Hash(bytes), Size = bytes.Length
            });
        await page.LoadAsync();
        var term1 = page.SettingsList.FirstOrDefault(f => f.Id == t.Id);
        var code1 = page.SettingsList.FirstOrDefault(f => f.Id == c.Id);
        Check(log, term1 is { HereState: "missing", NeedsAttention: true } && term1.HereText.StartsWith("Not on this computer — the newest copy is from MADE-UP-LAPTOP", StringComparison.Ordinal)
                   && code1 is { HereState: "different", NeedsAttention: true } && page.SettingsToPutCount == 2 && page.PutAllSettingsText == "Put the newest copies here (2)"
                   && page.SettingsCaption.StartsWith("2 settings files · 2 to put here", StringComparison.Ordinal) && SettingsStored200().Count == 2,
            $"on a new computer: “{term1?.HereText}”; “{code1?.HereText}” (not kept by itself); {page.SettingsCaption}");
        var running = page.PutAllSettingsHereCommand.ExecuteAsync(null);
        var confirm = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, confirm?.Title == "Put 2 settings files here?" && confirm.Message.Contains("Windows Terminal (made-up)", StringComparison.Ordinal)
                   && confirm.Message.Contains("VS Code settings (made-up)", StringComparison.Ordinal),
            $"asked first: “{confirm?.Title}” — {confirm?.Message}");
        confirm?.ConfirmCommand.Execute(null);
        await running;
        Check(log, File.Exists(term) && File.ReadAllBytes(term).SequenceEqual(termBytes) && File.ReadAllBytes(code).SequenceEqual(codeBytes)
                   && term1 is { HereState: "same", CopiesText: "1 copy" } && code1 is { HereState: "same", CopiesText: "2 copies from 2 places" }
                   && Last() == "2 settings files put here" && !page.CanPutAllSettings,
            $"both put here (the missing one's folder made): {term1?.HereText}; the other's file kept first — {code1?.CopiesText}; “{Last()}”");
        toasts.Toasts.LastOrDefault()?.Action?.Invoke();
        await Until(() => term1?.HereState == "missing" && code1?.HereState == "different", 30);
        Check(log, !File.Exists(term) && File.ReadAllText(code).Contains("14", StringComparison.Ordinal) && term1?.HereState == "missing" && code1?.HereState == "different",
            "Undo: the new one taken away again, the other as it was");
    }

    // ===== deleted: a copy, a file with its copies — and put back =====

    private static async Task SettingsDelete200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        string Last() => toasts.Toasts.LastOrDefault()?.Message ?? "";
        var folder = SettingsDir200(dir, "delete");
        var ssh = Path.Combine(folder, "ssh-config");
        File.WriteAllText(ssh, "Host made-up-box\n  HostName 192.0.2.10\n  User mara\n");
        var page = await SettingsPage200Async(vm);
        var file = await SettingsAdd200Async(page, "SSH config (made-up)", ssh);
        File.AppendAllText(ssh, "  Port 2222\n");
        await page.KeepSettingsCopyCommand.ExecuteAsync(null);
        Check(log, file?.CopiesText == "2 copies", $"two copies: {file?.CopiesText}");

        // ----- a copy -----
        toasts.Toasts.Clear();
        await page.DeleteSettingsCopyCommand.ExecuteAsync(page.SettingsCopyRows[^1]);
        var entry = BinEntries200().LastOrDefault();
        Check(log, file?.CopiesText == "1 copy" && Last().StartsWith("The copy of ", StringComparison.Ordinal) && entry is { ItemType: nameof(SettingsVersion), Tab: "Software" }
                   && entry.Title.StartsWith("SSH config (made-up), ", StringComparison.Ordinal),
            $"a copy deleted: “{Last()}” — in Recently deleted as “{entry?.Title}”");
        toasts.Toasts.LastOrDefault()?.Action?.Invoke();
        await Until(() => file?.CopiesText == "2 copies", 30);
        Check(log, file?.CopiesText == "2 copies" && page.SettingsCopyRows.Count == 2, "Undo: it's back");

        // ----- the file, with its copies (the file itself stays) -----
        var running = page.EditSettingsFileCommand.ExecuteAsync(file);
        var edit = await Dialog1411<SettingsFileDialogViewModel>();
        edit?.DeleteCommand.Execute(null);
        await running;
        var left = store.Run(db => db.SettingsVersions.IgnoreQueryFilters().Count(v => v.FileId == file!.Id));
        entry = BinEntries200().LastOrDefault();
        Check(log, page.SettingsList.Count == 0 && !page.HasSettingsFiles && left == 0 && File.Exists(ssh) && entry is { ItemType: nameof(SettingsFile), Title: "SSH config (made-up)" }
                   && entry.Rows >= 3 && Last() == "SSH config (made-up) deleted, with its copies (the file itself stays)",
            $"deleted: “{Last()}” — {entry?.Rows} rows kept in Recently deleted, the file on the disk untouched");
        toasts.Toasts.LastOrDefault()?.Action?.Invoke();
        await Until(() => page.SettingsList.Count == 1, 30);
        var back = page.SettingsList.FirstOrDefault();
        Check(log, back is { DisplayName: "SSH config (made-up)", HereState: "same", CopiesText: "2 copies" } && ReferenceEquals(page.SelectedSettings, back),
            $"Undo: the file and its copies back ({back?.CopiesText})");

        // ----- the list again, and opened by its id (Recently changed or deleted, a pin) -----
        page.SelectedFilter = page.AllFilter;
        await Task.Delay(200);
        Check(log, page is { IsSettingsOpen: false, IsListShown: true }, "Everything: the list of programs again");
        await PageAsync<SoftwareViewModel>(vm, "Software", "settings:" + back!.Id, 700);
        Check(log, page.IsSettingsOpen && page.SelectedSettings?.Id == back.Id && Svc<SettingsService>().Current.SoftwareFilter == "settings",
            "opened by its id: Settings files, that one open (and the view remembered)");
    }

    // ===== how it looks =====

    private static async Task SettingsLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var store = Svc<DataStore>();
            var page = await SettingsPage200Async(vm);
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "software-settings-empty.png"));

            var folder = SettingsDir200(dir, "look");
            var git = Path.Combine(folder, "gitconfig");
            var prof = Path.Combine(folder, "Microsoft.PowerShell_profile.ps1");
            var term = Path.Combine(folder, "terminal-settings.json");
            if (File.Exists(term)) File.Delete(term);
            const string gitText = "[user]\n\tname = Mara Iliev\n\temail = mara@example.test\n[alias]\n\tco = checkout\n\tst = status\n";
            const string profOld = "# a made-up profile\nSet-Alias ll Get-ChildItem\nfunction proj { Set-Location D:\\Projects }\n";
            File.WriteAllText(git, gitText);
            File.WriteAllText(prof, profOld.Replace("Set-Alias ll Get-ChildItem\n", "Set-Alias ll Get-ChildItem\nSet-Alias g git\nImport-Module posh-git\n"));
            int here = page.ThisPlace?.Id ?? 0;
            var g = new SettingsFile { Name = "Git", Path = SoftwareService.Shorten(git), SortOrder = 1, Notes = "Aliases and the made-up name — the same on every computer" };
            var p = new SettingsFile { Name = "PowerShell profile", Path = SoftwareService.Shorten(prof), SortOrder = 2, AutoKeep = false };
            var t = new SettingsFile { Name = "Windows Terminal", Path = SoftwareService.Shorten(term), SortOrder = 3 };
            foreach (var f in new[] { g, p, t }) await store.AddAsync(f);
            async Task Keep(SettingsFile f, string text, int placeId, string computer, double daysAgo, string reason = "")
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                await store.AddAsync(new SettingsVersion
                {
                    FileId = f.Id, PlaceId = placeId, Computer = computer, TakenAt = DateTime.Now.AddDays(-daysAgo), Content = bytes, Hash = SettingsFiles.Hash(bytes),
                    Size = bytes.Length, Reason = reason
                });
            }
            await Keep(g, gitText.Replace("\tst = status\n", ""), here, SoftwareService.ThisComputer, 12);
            await Keep(g, gitText.Replace("\tst = status\n", "\tst = status -sb\n"), 0, "MADE-UP-LAPTOP", 3, "auto");
            await Keep(g, gitText, here, SoftwareService.ThisComputer, 0.02);
            await Keep(p, profOld, here, SoftwareService.ThisComputer, 6);
            await Keep(t, "{\n  \"theme\": \"made-up dark\",\n  \"defaultProfile\": \"pwsh\"\n}\n", 0, "MADE-UP-LAPTOP", 1, "auto");
            await page.LoadAsync();
            page.SelectedSettings = page.SettingsList.FirstOrDefault(f => f.Name == "Git");
            Svc<ToastService>().Toasts.Clear();
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "software-settings.png"));
            Check(log, page.SettingsList.Select(f => f.HereState).SequenceEqual(["same", "changed", "missing"]) && page.SettingsCopyRows.Count == 3
                       && page.SettingsList[0].CopiesText == "3 copies from 2 places" && page.SettingsFilesFilter.Count == 3,
                $"{page.SettingsCaption}: {string.Join(", ", page.SettingsList.Select(f => f.DisplayName + " " + f.HereState))}");

            page.SelectedSettings = page.SettingsList.FirstOrDefault(f => f.Name == "PowerShell profile");
            var running = page.CompareSettingsCommand.ExecuteAsync(null);
            var cmp = await Dialog1411<SettingsCompareDialogViewModel>();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "software-settings-compare.png"));
            Check(log, cmp is { Summary: "2 lines added" }, $"what changed in the profile: {cmp?.Summary}");
            cmp?.CancelCommand.Execute(null);
            await running;

            running = page.AddSettingsFileCommand.ExecuteAsync(null);
            var add = await Dialog1411<SettingsFileDialogViewModel>();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "software-settings-add.png"));
            add?.CancelCommand.Execute(null);
            await running;

            page.SelectedSettings = page.SettingsList.FirstOrDefault(f => f.Name == "Git");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "software-settings-dark.png"));
        }
        finally
        {
            settings.Theme = theme;
        }
    }
}
#endif
