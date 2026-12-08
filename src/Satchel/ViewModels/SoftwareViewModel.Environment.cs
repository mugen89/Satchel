using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>2.0.0: a variable in "PATH and variables" — a value that looks secret is hidden until it's asked for.</summary>
public sealed partial class EnvVariableRow(EnvVariable variable) : ObservableObject
{
    public EnvVariable Variable { get; } = variable;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(ValueText))] private bool _isShown;

    public string Name => Variable.Name;
    public bool IsSecret => Variable.LooksSecret;
    public string ValueText => IsSecret && !IsShown ? "•••••••• (hidden: it looks like a key or a password)" : Variable.Value;
}

/// <summary>2.0.0: a script and the variables it needs, each set here or not.</summary>
public sealed record ScriptNeeds(SoftwareItem Script, IReadOnlyList<VariableNeed> Needs)
{
    public int MissingCount => Needs.Count(n => n.IsMissing);
    public string Summary => MissingCount == 0 ? "Everything it needs is set" : MissingCount == 1 ? "1 isn't set here" : $"{MissingCount} aren't set here";
}

/// <summary>
/// 2.0.0: Software's "PATH and variables" — PATH's folders in the order Windows looks (the missing, empty and doubled
/// ones said), which file a command runs, the variables (yours and every account's; secret-looking values hidden), and
/// what your scripts need set (typed on the script, or found in its file). Only read: nothing on Windows is changed here.
/// </summary>
public sealed partial class SoftwareViewModel
{
    public SideFilter EnvironmentFilter { get; }
    public ObservableCollection<PathEntry> PathRows { get; } = [];
    public ObservableCollection<EnvVariableRow> MyVariables { get; } = [];
    public ObservableCollection<EnvVariableRow> MachineVariables { get; } = [];
    public ObservableCollection<WhichMatch> WhichRows { get; } = [];
    public ObservableCollection<ScriptNeeds> ScriptNeedRows { get; } = [];
    /// <summary>The open script's variables.</summary>
    public ObservableCollection<VariableNeed> SelectedVariables { get; } = [];
    [ObservableProperty] private string _whichCommand = "";
    private int _environmentReads;
    /// <summary>The variables a script's file uses, by its path, as long as the file isn't written again.</summary>
    private readonly ConcurrentDictionary<string, (DateTime Written, List<string> Names)> _usedIn = new(StringComparer.OrdinalIgnoreCase);

    public bool IsEnvironmentOpen => ReferenceEquals(SelectedFilter, EnvironmentFilter);
    public bool HasMyVariables => MyVariables.Count > 0;
    public bool HasMachineVariables => MachineVariables.Count > 0;
    public bool HasScriptNeeds => ScriptNeedRows.Count > 0;
    public bool HasSelectedVariables => SelectedVariables.Count > 0;
    public bool HasWhich => WhichCommand.Trim().Length > 0;
    public string WhichText => !HasWhich ? "" : WhichRows.Count == 0 ? $"“{WhichCommand.Trim()}” isn't found in PATH's folders"
        : WhichRows.Count == 1 ? "Found once" : $"Found {WhichRows.Count} times — the first one runs";

    /// <summary>"31 folders on PATH · 2 aren't there · 1 listed twice · 18 variables — on DESK-1".</summary>
    public string EnvironmentCaption
    {
        get
        {
            var parts = new List<string> { PathRows.Count == 1 ? "1 folder on PATH" : $"{PathRows.Count} folders on PATH" };
            int missing = PathRows.Count(p => p.IsMissing), twice = PathRows.Count(p => p.IsTwice), empty = PathRows.Count(p => p.IsEmpty);
            if (missing > 0) parts.Add(missing == 1 ? "1 isn't there" : $"{missing} aren't there");
            if (twice > 0) parts.Add($"{twice} listed twice");
            if (empty > 0) parts.Add(empty == 1 ? "1 empty" : $"{empty} empty");
            int vars = MyVariables.Count + MachineVariables.Count;
            parts.Add(vars == 1 ? "1 variable" : $"{vars} variables");
            return string.Join(" · ", parts) + $" — on {SoftwareService.ThisComputer}";
        }
    }

    /// <summary>Reads PATH, the variables and what the scripts need again (off the UI thread).</summary>
    public async Task LookAtEnvironmentAsync()
    {
        int read = ++_environmentReads;
        var scripts = _all.Where(s => s.Kind == SoftwareKind.Script).Select(s => (Item: s, File: PathHere(s), Typed: s.Variables)).ToList();
        var (path, variables, needs) = await Task.Run(() =>
        {
            var (machine, user, vars) = EnvironmentInfo.Read();
            var entries = EnvironmentInfo.PathEntries(machine, user);
            var scriptNeeds = scripts.Select(s => new ScriptNeeds(s.Item, NeedsOf(s.Typed, s.File))).Where(n => n.Needs.Count > 0).ToList();
            return (entries, vars, scriptNeeds);
        });
        // a later look is on its way: that one is shown
        if (read != _environmentReads) return;
        PathRows.Clear();
        foreach (var p in path) PathRows.Add(p);
        MyVariables.Clear();
        MachineVariables.Clear();
        foreach (var v in variables) (v.IsMine ? MyVariables : MachineVariables).Add(new EnvVariableRow(v));
        ScriptNeedRows.Clear();
        foreach (var n in needs.OrderByDescending(n => n.MissingCount > 0).ThenBy(n => n.Script.DisplayName, StringComparer.CurrentCultureIgnoreCase)) ScriptNeedRows.Add(n);
        // the side panel: what to look at — folders missing, empty or twice, and variables a script needs that aren't set
        EnvironmentFilter.Count = path.Count(p => p.HasProblem) + needs.Sum(n => n.MissingCount);
        RunWhich();
        RaiseEnvironment();
    }

    private void RaiseEnvironment()
    {
        foreach (var n in new[] { nameof(IsEnvironmentOpen), nameof(IsListShown), nameof(HasMyVariables), nameof(HasMachineVariables), nameof(HasScriptNeeds), nameof(EnvironmentCaption) })
            OnPropertyChanged(n);
    }

    partial void OnWhichCommandChanged(string value) => RunWhich();

    private void RunWhich()
    {
        WhichRows.Clear();
        if (HasWhich)
            foreach (var m in EnvironmentInfo.Which(WhichCommand, PathRows.ToList())) WhichRows.Add(m);
        OnPropertyChanged(nameof(HasWhich));
        OnPropertyChanged(nameof(WhichText));
    }

    /// <summary>What a script needs: the names typed on it, then the ones its file uses — each set here or not.</summary>
    private List<VariableNeed> NeedsOf(string typed, string file)
    {
        var found = UsedInFile(file);
        var names = EnvironmentInfo.Names(typed);
        foreach (var n in found)
            if (!names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n);
        return names.Select(n => EnvironmentInfo.StateOf(n, found.Contains(n, StringComparer.OrdinalIgnoreCase))).ToList();
    }

    /// <summary>The variables a script's file uses (read again only when it's written again; 1 MB at most).</summary>
    private List<string> UsedInFile(string file)
    {
        try
        {
            if (file.Length == 0 || !File.Exists(file)) return [];
            var info = new FileInfo(file);
            if (info.Length > 1024 * 1024) return [];
            if (_usedIn.TryGetValue(file, out var known) && known.Written == info.LastWriteTimeUtc) return known.Names;
            var names = EnvironmentInfo.UsedIn(File.ReadAllText(file), file);
            _usedIn[file] = (info.LastWriteTimeUtc, names);
            return names;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return [];
        }
    }

    /// <summary>The open script's variables, worked out again (its file, what's typed, what's set here).</summary>
    private void RefreshSelectedVariables()
    {
        SelectedVariables.Clear();
        if (Selected is { Kind: SoftwareKind.Script } s)
            foreach (var n in NeedsOf(s.Variables, PathHere(s))) SelectedVariables.Add(n);
        OnPropertyChanged(nameof(HasSelectedVariables));
    }

    [RelayCommand]
    private Task LookAtEnvironment() => LookAtEnvironmentAsync();

    [RelayCommand]
    private void ToggleVariable(EnvVariableRow? row)
    {
        if (row != null) row.IsShown = !row.IsShown;
    }

    /// <summary>A script from "What your scripts need": its entry, in Everything.</summary>
    [RelayCommand]
    private void OpenScriptNeeds(ScriptNeeds? needs)
    {
        if (needs?.Script is not { } item || !_all.Contains(item)) return;
        Search = "";
        SelectedFilter = AllFilter;
        if (!InPlaceView(item)) SetPlaceView(null);
        Selected = item;
    }

    /// <summary>Windows' own window for them (Satchel only reads them).</summary>
    [RelayCommand]
    private void OpenWindowsEnvironment()
    {
        try { Process.Start(new ProcessStartInfo("rundll32.exe", "sysdm.cpl,EditEnvironmentVariables") { UseShellExecute = false }); }
        catch (System.ComponentModel.Win32Exception) { _toasts.Info("Windows' window for them didn't open — Settings → System → About → Advanced system settings has it"); }
    }
}
