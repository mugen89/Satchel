using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>A skill in the tree, with its hours (its own, and with everything under it) and its level.</summary>
public sealed partial class SkillNode : ObservableObject
{
    public SkillNode(Skill skill, int depth, int ownMinutes, int totalMinutes, int weekMinutes)
    {
        Skill = skill;
        Depth = depth;
        OwnMinutes = ownMinutes;
        TotalMinutes = totalMinutes;
        WeekMinutes = weekMinutes;
    }

    public Skill Skill { get; }
    public int Depth { get; }
    public int OwnMinutes { get; }
    /// <summary>With the sub-skills: a parent grows with its children.</summary>
    public int TotalMinutes { get; }
    public int WeekMinutes { get; }
    public List<SkillNode> Children { get; } = [];
    public bool HasChildren => Children.Count > 0;
    [ObservableProperty] private bool _isExpanded = true;
    [ObservableProperty] private bool _isShown = true;
    [ObservableProperty] private bool _isSelected;

    public int Id => Skill.Id;
    public string Name => Skill.DisplayName;
    public string Emoji => Skill.Emoji;
    public bool HasEmoji => Skill.HasEmoji;
    public string Color => Skill.Color;
    public int Level => SkillLevels.Level(TotalMinutes);
    public string LevelName => SkillLevels.Name(Level);
    public string LevelText => $"Level {Level} · {LevelName}";
    public double Progress => SkillLevels.Progress(TotalMinutes);
    public string HoursText => Format.Hours(TotalMinutes);
    public string ToNextText => SkillLevels.ToNext(TotalMinutes) is var n && n > 0 ? $"{Format.Hours(n)} to level {Level + 1}" : "The top level";
    public string Indent => new(' ', Depth * 4);
    public System.Windows.Thickness IndentMargin => new(Depth * 16, 0, 0, 0);
    public bool HasWeeklyGoal => Skill.WeeklyGoalMinutes > 0;
    public double WeekFraction => HasWeeklyGoal ? Math.Clamp((double)WeekMinutes / Skill.WeeklyGoalMinutes, 0, 1) : 0;
    public string WeekText => HasWeeklyGoal ? $"{Format.Hours(WeekMinutes)} of {Format.Hours(Skill.WeeklyGoalMinutes)} this week" : WeekMinutes > 0 ? $"{Format.Hours(WeekMinutes)} this week" : "";
    public bool IsArchived => Skill.IsArchived;
}

/// <summary>A course linked to the skill (from Learning).</summary>
public sealed record SkillCourseRow(int Id, string Title, string Detail, double Progress);

/// <summary>
/// Skills: a tree of what you're getting good at. Each skill levels up with the hours you put in — practice logged here
/// (or timed), the study time of courses linked to it in Learning, and the hours you had before; a parent grows with its
/// sub-skills. Milestones (on the calendar), the next step, and a weekly goal.
/// </summary>
public sealed partial class SkillsViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _tick;
    private readonly DispatcherTimer _saveTimer;
    private List<Skill> _skills = [];
    private List<SkillPractice> _practice = [];
    private List<SkillMilestone> _milestones = [];
    private List<(int Id, string Title, int? SkillId, CourseStatus Status, double Hours, string SkillText, int Studied, double Progress)> _courses = [];
    private Dictionary<int, SkillNode> _nodes = [];

    public SkillsViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) => OnPropertyChanged(nameof(TimerText));
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _saveTimer.Tick += async (_, _) => await FlushAsync();
    }

    public override string Title => "Skills";

    /// <summary>The tree as rows (the side panel).</summary>
    public ObservableCollection<SkillNode> Tree { get; } = [];
    /// <summary>The top skills (the overview cards).</summary>
    public ObservableCollection<SkillNode> Roots { get; } = [];
    public ObservableCollection<SkillPractice> Practice { get; } = [];
    public ObservableCollection<SkillMilestone> Milestones { get; } = [];
    public ObservableCollection<SkillCourseRow> Courses { get; } = [];

    [ObservableProperty] private SkillNode? _selected;
    [ObservableProperty] private string _weekText = "";
    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private string _streakText = "";
    [ObservableProperty] private string _newMilestone = "";
    [ObservableProperty] private DateTime? _newMilestoneDate;

    public bool IsDetail => Selected != null;
    public bool IsEmpty => _skills.Count == 0;
    public bool HasPractice => Practice.Count > 0;
    public bool HasMilestones => Milestones.Count > 0;
    public bool HasCourses => Courses.Count > 0;
    public bool HasSubSkills => Selected?.HasChildren == true;
    public bool ShowArchived
    {
        get => _settings.Current.SkillsShowArchived;
        set { _settings.Current.SkillsShowArchived = value; _settings.ScheduleSave(); OnPropertyChanged(); Build(); }
    }

    // The practice timer (kept in settings: it survives a restart).
    public SkillNode? RunningSkill => _settings.Current.SkillTimerStart != null && _nodes.TryGetValue(_settings.Current.SkillTimerSkill, out var n) ? n : null;
    public bool IsTimerRunning => RunningSkill != null;
    public bool IsTimingSelected => Selected != null && RunningSkill?.Id == Selected.Id;
    public string TimerText => _settings.Current.SkillTimerStart is { } start ? YouTube.FormatTime((DateTime.Now - start).TotalSeconds) : "";

    partial void OnSelectedChanged(SkillNode? oldValue, SkillNode? newValue)
    {
        if (oldValue != null) { oldValue.IsSelected = false; oldValue.Skill.PropertyChanged -= OnSkillEdited; }
        if (newValue != null) { newValue.IsSelected = true; newValue.Skill.PropertyChanged += OnSkillEdited; }
        OnPropertyChanged(nameof(IsDetail));
        OnPropertyChanged(nameof(IsTimingSelected));
        OnPropertyChanged(nameof(HasSubSkills));
        FillDetail();
    }

    /// <summary>The next step and the description are typed right on the page: saved a moment later.</summary>
    private void OnSkillEdited(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Skill.NextStep) or nameof(Skill.Description))
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }
    }

    public override async Task FlushAsync()
    {
        _saveTimer.Stop();
        if (Selected?.Skill is not { } s) return;
        s.UpdatedAt = DateTime.Now;
        var (id, next, description) = (s.Id, s.NextStep, s.Description);
        // Only the two typed fields: the rest of the skill may have changed in a dialog meanwhile.
        await _store.RunAsync(db => db.Skills.Where(x => x.Id == id).ExecuteUpdate(u => u.SetProperty(x => x.NextStep, next).SetProperty(x => x.Description, description)));
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await LoadAsync();
        switch (parameter)
        {
            case int id when _nodes.TryGetValue(id, out var node): Select(node); break;
            case "new": await NewSkill(); break;
            case "practice" when Selected != null: await LogPractice(); break;
        }
        if (IsTimerRunning) _tick.Start();
    }

    public override async Task OnNavigatedFromAsync()
    {
        _tick.Stop();
        await FlushAsync();
    }

    public override void OnNewShortcut() => _ = Selected != null ? LogPractice() : NewSkill();

    public override bool OnEscape()
    {
        if (Selected != null) { Selected = null; return true; }
        return false;
    }

    private async Task LoadAsync()
    {
        // What was just typed into the next step or the description is saved before the skills are read again.
        if (_saveTimer.IsEnabled) await FlushAsync();
        var data = await _store.RunAsync(db => (
            db.Skills.OrderBy(s => s.SortOrder).ToList(),
            db.SkillPractices.OrderByDescending(p => p.Date).ToList(),
            db.SkillMilestones.OrderBy(m => m.SortOrder).ToList(),
            db.Courses.Select(c => new { c.Id, c.Title, c.SkillId, c.Status, c.HoursEstimate, c.Skill, c.LessonsTotal, c.LessonsDone }).ToList(),
            db.StudySessions.Select(s => new { s.CourseId, s.Date, s.Minutes }).ToList()));
        _skills = data.Item1;
        _practice = data.Item2;
        _milestones = data.Item3;
        var studied = data.Item5.GroupBy(s => s.CourseId).ToDictionary(g => g.Key, g => g.Sum(s => s.Minutes));
        _courses = data.Item4.Select(c => (c.Id, string.IsNullOrWhiteSpace(c.Title) ? "Untitled course" : c.Title, c.SkillId, c.Status, c.HoursEstimate, c.Skill, studied.GetValueOrDefault(c.Id),
            c.Status == CourseStatus.Done ? 1.0 : c.LessonsTotal > 0 ? Math.Clamp((double)c.LessonsDone / c.LessonsTotal, 0, 1) : 0)).ToList();
        _studyByCourse = data.Item5.Select(s => (s.CourseId, s.Date, s.Minutes)).ToList();
        Build();
    }

    private List<(int CourseId, DateTime Date, int Minutes)> _studyByCourse = [];

    /// <summary>Minutes per skill: what you had before, your practice, and the linked courses.</summary>
    private Dictionary<int, int> OwnMinutes(DateTime? since = null)
    {
        var own = _skills.ToDictionary(s => s.Id, s => since == null ? s.StartingMinutes : 0);
        foreach (var p in _practice.Where(p => since == null || p.Date >= since))
            if (own.ContainsKey(p.SkillId)) own[p.SkillId] += p.Minutes;
        foreach (var c in _courses.Where(c => c.SkillId is int sid && own.ContainsKey(sid)))
        {
            int minutes = since == null ? SkillMath.CourseMinutes(c.Studied, c.Status, c.Hours) : _studyByCourse.Where(s => s.CourseId == c.Id && s.Date >= since).Sum(s => s.Minutes);
            own[c.SkillId!.Value] += minutes;
        }
        return own;
    }

    private void Build()
    {
        var selectedId = Selected?.Id;
        var own = OwnMinutes();
        var weekStart = Format.StartOfWeek(DateTime.Today);
        var week = OwnMinutes(weekStart);
        var visible = _skills.Where(s => ShowArchived || !s.IsArchived).ToList();
        var totals = SkillMath.Totals(visible, own);
        var weekTotals = SkillMath.Totals(visible, week);
        var collapsed = PrivacyState.ParseTabs(_settings.Current.SkillsCollapsed);
        _nodes = [];
        Tree.Clear();
        Roots.Clear();
        var ids = visible.Select(s => s.Id).ToHashSet();
        void Add(Skill s, int depth, SkillNode? parent)
        {
            var node = new SkillNode(s, depth, own.GetValueOrDefault(s.Id), totals.GetValueOrDefault(s.Id), weekTotals.GetValueOrDefault(s.Id))
            {
                IsExpanded = !collapsed.Contains(s.Id.ToString(CultureInfo.InvariantCulture))
            };
            _nodes[s.Id] = node;
            parent?.Children.Add(node);
            Tree.Add(node);
            if (depth < 8)
                foreach (var child in visible.Where(x => x.ParentId == s.Id).OrderBy(x => x.SortOrder)) Add(child, depth + 1, node);
        }
        // A skill whose parent is gone (or archived and hidden) sits at the top.
        foreach (var root in visible.Where(s => s.ParentId == null || !ids.Contains(s.ParentId.Value)).OrderBy(s => s.SortOrder))
        {
            Add(root, 0, null);
            Roots.Add(_nodes[root.Id]);
        }
        ApplyFolding();

        int weekMinutes = week.Values.Sum();
        int total = own.Values.Sum() - _skills.Sum(s => s.StartingMinutes);
        WeekText = weekMinutes > 0 ? $"{Format.Hours(weekMinutes)} this week" : "Nothing this week yet";
        TotalText = total > 0 ? $"{Format.Hours(total)} logged in all" : "";
        // Days in a row with some practice (or study on a linked course).
        var days = _practice.Select(p => p.Date.Date).Concat(_studyByCourse.Where(s => _courses.Any(c => c.Id == s.CourseId && c.SkillId != null)).Select(s => s.Date.Date)).ToHashSet();
        int streak = 0;
        var d = days.Contains(DateTime.Today) ? DateTime.Today : DateTime.Today.AddDays(-1);
        while (days.Contains(d) && streak < 5000) { streak++; d = d.AddDays(-1); }
        StreakText = streak == 0 ? "" : streak == 1 ? "1 day in a row" : $"{streak} days in a row";

#pragma warning disable MVVMTK0034 // the same skill, rebuilt: keep it selected without reloading twice
        _selected = selectedId is int id && _nodes.TryGetValue(id, out var again) ? again : null;
        if (_selected is { } kept) { kept.IsSelected = true; kept.Skill.PropertyChanged -= OnSkillEdited; kept.Skill.PropertyChanged += OnSkillEdited; }
#pragma warning restore MVVMTK0034
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(IsDetail));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasSubSkills));
        RaiseTimer();
        FillDetail();
    }

    private void ApplyFolding()
    {
        foreach (var node in Tree)
        {
            bool shown = true;
            for (var p = Parent(node); p != null; p = Parent(p)) if (!p.IsExpanded) { shown = false; break; }
            node.IsShown = shown;
        }
    }

    private SkillNode? Parent(SkillNode node) => node.Skill.ParentId is int pid && _nodes.TryGetValue(pid, out var p) ? p : null;

    private void FillDetail()
    {
        Practice.Clear();
        Milestones.Clear();
        Courses.Clear();
        if (Selected is not { } node) { RaiseDetail(); return; }
        // A parent lists its sub-skills' practice too (their hours count towards it), each with the sub-skill's name.
        var ids = new HashSet<int>();
        void Walk(SkillNode n) { ids.Add(n.Id); foreach (var c in n.Children) Walk(c); }
        Walk(node);
        foreach (var p in _practice.Where(p => ids.Contains(p.SkillId)).OrderByDescending(p => p.Date).Take(200))
        {
            p.From = p.SkillId == node.Id ? "" : _nodes.GetValueOrDefault(p.SkillId)?.Name ?? "";
            Practice.Add(p);
        }
        foreach (var m in _milestones.Where(m => m.SkillId == node.Id).OrderBy(m => m.IsDone).ThenBy(m => m.SortOrder)) Milestones.Add(m);
        foreach (var c in _courses.Where(c => c.SkillId == node.Id))
            Courses.Add(new SkillCourseRow(c.Id, c.Title, $"{Course.StatusName(c.Status)} · {Format.Hours(SkillMath.CourseMinutes(c.Studied, c.Status, c.Hours))} counted", c.Progress));
        RaiseDetail();
    }

    private void RaiseDetail()
    {
        OnPropertyChanged(nameof(HasPractice));
        OnPropertyChanged(nameof(HasMilestones));
        OnPropertyChanged(nameof(HasCourses));
    }

    private void RaiseTimer()
    {
        OnPropertyChanged(nameof(RunningSkill));
        OnPropertyChanged(nameof(IsTimerRunning));
        OnPropertyChanged(nameof(IsTimingSelected));
        OnPropertyChanged(nameof(TimerText));
    }

    // ----- the tree -----

    [RelayCommand]
    private void Select(SkillNode? node) => Selected = node;

    [RelayCommand]
    private void Close() => Selected = null;

    [RelayCommand]
    private void ToggleExpand(SkillNode? node)
    {
        if (node == null || !node.HasChildren) return;
        node.IsExpanded = !node.IsExpanded;
        var collapsed = PrivacyState.ParseTabs(_settings.Current.SkillsCollapsed);
        var key = node.Id.ToString(CultureInfo.InvariantCulture);
        if (node.IsExpanded) collapsed.Remove(key); else collapsed.Add(key);
        _settings.Current.SkillsCollapsed = string.Join(",", collapsed);
        _settings.ScheduleSave();
        ApplyFolding();
    }

    /// <summary>Where a skill can sit: any skill except itself and what's under it, indented as in the tree.</summary>
    private IReadOnlyList<Choice<int>> ParentChoices(Skill? self)
    {
        var excluded = new HashSet<int>();
        if (self != null && !self.IsNew)
        {
            void Mark(int id)
            {
                if (!excluded.Add(id)) return;
                foreach (var c in _skills.Where(s => s.ParentId == id)) Mark(c.Id);
            }
            Mark(self.Id);
        }
        return Tree.Where(n => !excluded.Contains(n.Id)).Select(n => new Choice<int>(n.Id, n.Indent + n.Name)).ToList();
    }

    [RelayCommand]
    private async Task NewSkill() => await AddSkillAsync(null);

    [RelayCommand]
    private async Task NewSubSkill(SkillNode? parent) => await AddSkillAsync(parent ?? Selected);

    private async Task AddSkillAsync(SkillNode? parent)
    {
        var skill = new Skill { ParentId = parent?.Id, Color = parent?.Color ?? "lime", SortOrder = _skills.Count == 0 ? 0 : _skills.Max(s => s.SortOrder) + 1 };
        if (await _dialogs.ShowAsync(new SkillDialogViewModel(skill, isNew: true, ParentChoices(null))) is not true) return;
        await _store.AddAsync(skill);
        if (parent != null && !parent.IsExpanded) ToggleExpand(parent);
        _skills.Add(skill);
        Build();
        if (_nodes.TryGetValue(skill.Id, out var node)) Selected = node;
        _toasts.Success($"{skill.DisplayName} — {SkillLevels.Name(SkillLevels.Level(skill.StartingMinutes))} to start with");
    }

    [RelayCommand]
    private async Task EditSkill(SkillNode? node)
    {
        node ??= Selected;
        if (node == null) return;
        await FlushAsync();
        var skill = node.Skill;
        var result = await _dialogs.ShowAsync(new SkillDialogViewModel(skill, isNew: false, ParentChoices(skill)));
        if (result is "delete") { await DeleteSkill(node); return; }
        if (result is not true) return;
        skill.Touch();
        await _store.UpdateAsync(skill);
        Build();
    }

    [RelayCommand]
    private async Task DeleteSkill(SkillNode? node)
    {
        node ??= Selected;
        if (node == null) return;
        var skill = node.Skill;
        int subs = _skills.Count(s => s.ParentId == skill.Id);
        if (!await _dialogs.ConfirmAsync($"Delete {skill.DisplayName}?",
                "Its practice log and milestones go with it" + (subs > 0 ? $"; its {subs} sub-skill{(subs == 1 ? "" : "s")} move up a level" : "") +
                ". Linked courses stay in Learning. (Archive it instead to keep its hours.)", "Delete", danger: true)) return;
        if (Selected?.Id == skill.Id) Selected = null;
        if (_settings.Current.SkillTimerSkill == skill.Id) { _settings.Current.SkillTimerSkill = 0; _settings.Current.SkillTimerStart = null; }
        var parentId = skill.ParentId;
        await _store.BinAsync(skill, db =>
        {
            db.Skills.Where(s => s.ParentId == skill.Id).ExecuteUpdate(u => u.SetProperty(s => s.ParentId, parentId));
            db.Courses.IgnoreQueryFilters().Where(c => c.SkillId == skill.Id).ExecuteUpdate(u => u.SetProperty(c => c.SkillId, (int?)null));
            db.Skills.Where(s => s.Id == skill.Id).ExecuteDelete();
        });
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ToggleArchive(SkillNode? node)
    {
        node ??= Selected;
        if (node == null) return;
        node.Skill.IsArchived = !node.Skill.IsArchived;
        await _store.UpdateAsync(node.Skill);
        if (node.Skill.IsArchived && !ShowArchived && Selected?.Id == node.Id) Selected = null;
        Build();
        _toasts.Info(node.Skill.IsArchived ? $"{node.Name} archived — its hours stay" : $"{node.Name} is back");
    }

    // ----- practice -----

    [RelayCommand]
    private async Task LogPractice()
    {
        if (Selected is not { } node) return;
        var p = new SkillPractice { SkillId = node.Id, Date = DateTime.Now, Minutes = 30 };
        if (await _dialogs.ShowAsync(new SkillPracticeDialogViewModel(p, node.Name, isNew: true)) is not true) return;
        await AddPracticeAsync(p, node);
    }

    private async Task AddPracticeAsync(SkillPractice p, SkillNode node)
    {
        int before = node.Level;
        await _store.AddAsync(p);
        await LoadAsync();
        var after = _nodes.GetValueOrDefault(node.Id);
        if (after != null && after.Level > before)
            _toasts.Show($"{after.Name} is level {after.Level} now — {after.LevelName}!", ToastKind.Success, durationMs: 6000, title: "🎉 Level up");
        else _toasts.Success($"Logged {Format.Hours(p.Minutes)} of {node.Name}");
    }

    [RelayCommand]
    private async Task EditPractice(SkillPractice? p)
    {
        if (p == null || Selected is not { } node) return;
        var result = await _dialogs.ShowAsync(new SkillPracticeDialogViewModel(p, _nodes.GetValueOrDefault(p.SkillId)?.Name ?? node.Name, isNew: false));
        if (result is "delete") { await DeletePractice(p); return; }
        if (result is not true) return;
        await _store.UpdateAsync(p);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeletePractice(SkillPractice? p)
    {
        if (p == null) return;
        await _store.DeleteAsync(p);
        await LoadAsync();
        _toasts.Show($"{Format.Hours(p.Minutes)} of practice deleted", ToastKind.Info, "Undo", async () => { p.Id = 0; await _store.AddAsync(p); await LoadAsync(); }, durationMs: 5000);
    }

    [RelayCommand]
    private void StartTimer(SkillNode? node)
    {
        node ??= Selected;
        if (node == null) return;
        if (IsTimerRunning) _ = StopTimer();
        _settings.Current.SkillTimerSkill = node.Id;
        _settings.Current.SkillTimerStart = DateTime.Now;
        _settings.ScheduleSave();
        _tick.Start();
        RaiseTimer();
    }

    [RelayCommand]
    private async Task StopTimer()
    {
        if (_settings.Current.SkillTimerStart is not { } start) return;
        int skillId = _settings.Current.SkillTimerSkill;
        _settings.Current.SkillTimerSkill = 0;
        _settings.Current.SkillTimerStart = null;
        _settings.ScheduleSave();
        _tick.Stop();
        RaiseTimer();
        int minutes = (int)Math.Round((DateTime.Now - start).TotalMinutes);
        if (minutes < 1) { _toasts.Info("Less than a minute — not logged"); return; }
        if (minutes > 12 * 60)
        {
            var typed = await _dialogs.PromptAsync("How long did you practise?", $"The timer ran {Format.Hours(minutes)} — it was probably left on. Minutes to log:", "60", "minutes", "Log");
            if (!int.TryParse(typed, out minutes) || minutes <= 0) return;
        }
        if (!_nodes.TryGetValue(skillId, out var node)) return;
        await AddPracticeAsync(new SkillPractice { SkillId = skillId, Date = start, Minutes = minutes }, node);
    }

    // ----- milestones -----

    [RelayCommand]
    private async Task AddMilestone()
    {
        if (Selected is not { } node || string.IsNullOrWhiteSpace(NewMilestone)) return;
        var m = new SkillMilestone
        {
            SkillId = node.Id, Title = NewMilestone.Trim(), TargetDate = NewMilestoneDate?.Date,
            SortOrder = _milestones.Where(x => x.SkillId == node.Id).Select(x => x.SortOrder).DefaultIfEmpty(0).Max() + 1
        };
        await _store.AddAsync(m);
        _milestones.Add(m);
        NewMilestone = "";
        NewMilestoneDate = null;
        FillDetail();
    }

    [RelayCommand]
    private async Task ToggleMilestone(SkillMilestone? m)
    {
        if (m == null) return;
        // The checkbox already flipped IsDone (two-way): save it.
        await _store.UpdateAsync(m);
        if (m.IsDone) _toasts.Show($"“{m.Title}”", ToastKind.Success, durationMs: 3000, title: "Milestone reached");
        FillDetail();
    }

    [RelayCommand]
    private async Task DeleteMilestone(SkillMilestone? m)
    {
        if (m == null) return;
        await _store.DeleteAsync(m);
        _milestones.Remove(m);
        FillDetail();
    }

    // ----- courses from Learning -----

    [RelayCommand]
    private async Task LinkCourse()
    {
        if (Selected is not { } node) return;
        if (PrivacyState.IsTabHidden("Learning")) { _toasts.Info("Learning is private right now"); return; }
        // Courses about this skill (by what they teach) first.
        var options = _courses.Where(c => c.SkillId != node.Id)
            .OrderByDescending(c => c.SkillText.Trim().Equals(node.Name, StringComparison.CurrentCultureIgnoreCase))
            .ThenBy(c => c.Status == CourseStatus.Done ? 1 : 0)
            .Select(c => new PickOption(c.Title, (c.SkillId is int other && _nodes.TryGetValue(other, out var o) ? $"Counts towards {o.Name} now · " : "") + Course.StatusName(c.Status),
                Glyphs.Learn, c.Id)).ToList();
        if (options.Count == 0) { _toasts.Show("No courses in Learning yet", ToastKind.Info, "Learning", () => _nav.NavigateTo("Learning", "new"), 5000); return; }
        if (await _dialogs.ShowAsync(new PickDialogViewModel($"A course for {node.Name}", "Its study time counts towards the skill — and once it's finished, at least the hours the course takes.", options))
            is not PickOption { Value: int id }) return;
        var skillId = node.Id;
        await _store.RunAsync(db => db.Courses.Where(c => c.Id == id).ExecuteUpdate(u => u.SetProperty(c => c.SkillId, (int?)skillId)));
        await LoadAsync();
    }

    [RelayCommand]
    private async Task UnlinkCourse(SkillCourseRow? row)
    {
        if (row == null) return;
        await _store.RunAsync(db => db.Courses.Where(c => c.Id == row.Id).ExecuteUpdate(u => u.SetProperty(c => c.SkillId, (int?)null)));
        await LoadAsync();
    }

    [RelayCommand]
    private void OpenCourse(SkillCourseRow? row)
    {
        if (row != null) _nav.NavigateTo("Learning", row.Id);
    }

    public void Dispose()
    {
        _tick.Stop();
        _saveTimer.Stop();
        if (Selected != null) Selected.Skill.PropertyChanged -= OnSkillEdited;
    }
}
