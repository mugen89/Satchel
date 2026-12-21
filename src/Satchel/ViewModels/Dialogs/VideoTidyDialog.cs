using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Data;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>
/// After 1.6.2: the Videos tab's "Tidy up" (<see cref="VideoTidy"/>) — the rules, each with how many videos it finds as you
/// change them; what always stays; and whether it tidies up on its own once a day. Deleting happens here (the window waits for
/// it); gives the <see cref="VideoTidy.Result"/>, or null when nothing went. The rules are kept for next time.
/// </summary>
public sealed partial class VideoTidyDialogViewModel : DialogViewModel
{
    private readonly DataStore _store;
    private readonly SettingsService _settings;
    private readonly IReadOnlySet<int> _busy;
    private readonly DateTime _now = DateTime.Now;
    private List<VideoTidy.Row> _rows = [];

    public VideoTidyDialogViewModel(DataStore store, SettingsService settings, IReadOnlySet<int> busy)
    {
        _store = store;
        _settings = settings;
        _busy = busy;
        var s = settings.Current;
        _seen = s.VideoTidySeen;
        _seenAge = Age(s.VideoTidySeenDays);
        _watched = s.VideoTidyWatched;
        _watchedAge = Age(s.VideoTidyWatchedDays);
        _neverOpened = s.VideoTidyNew;
        _neverOpenedAge = Age(s.VideoTidyNewDays);
        _shorts = s.VideoTidyShorts;
        _shortsAge = Age(s.VideoTidyShortsDays);
        _perChannel = s.VideoTidyPerChannel;
        _perChannelKeep = Keep(s.VideoTidyPerChannelKeep);
        _auto = s.VideoTidyAuto;
        _ = LoadAsync();
    }

    public override double DialogWidth => 620;
    public override bool CloseOnBackdrop => !IsWorking;
    public override bool CloseOnEscape => !IsWorking;

    private static readonly IReadOnlyList<Choice<int>> AgeChoices =
    [
        new(3, "3 days"), new(7, "1 week"), new(14, "2 weeks"), new(30, "1 month"), new(60, "2 months"), new(90, "3 months"),
        new(180, "6 months"), new(365, "1 year"), new(730, "2 years")
    ];

    private static readonly IReadOnlyList<Choice<int>> KeepChoices = [new(25, "25"), new(50, "50"), new(100, "100"), new(200, "200"), new(500, "500"), new(1000, "1,000")];

    public IReadOnlyList<Choice<int>> Ages => AgeChoices;
    public IReadOnlyList<Choice<int>> Keeps => KeepChoices;

    private static Choice<int> Age(int days) => AgeChoices.FirstOrDefault(a => a.Value == days) ?? AgeChoices.MinBy(a => Math.Abs(a.Value - days))!;
    private static Choice<int> Keep(int count) => KeepChoices.FirstOrDefault(k => k.Value == count) ?? KeepChoices.MinBy(k => Math.Abs(k.Value - count))!;

    [ObservableProperty] private bool _seen;
    [ObservableProperty] private Choice<int> _seenAge;
    [ObservableProperty] private bool _watched;
    [ObservableProperty] private Choice<int> _watchedAge;
    [ObservableProperty] private bool _neverOpened;
    [ObservableProperty] private Choice<int> _neverOpenedAge;
    [ObservableProperty] private bool _shorts;
    [ObservableProperty] private Choice<int> _shortsAge;
    [ObservableProperty] private bool _perChannel;
    [ObservableProperty] private Choice<int> _perChannelKeep;
    [ObservableProperty] private bool _auto;
    [ObservableProperty] private bool _isLoading = true;
    [ObservableProperty] private string _error = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CloseOnBackdrop), nameof(CloseOnEscape))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand), nameof(SaveRulesCommand))]
    private bool _isWorking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SeenFound), nameof(WatchedFound), nameof(NeverOpenedFound), nameof(ShortsFound), nameof(PerChannelFound),
        nameof(OverviewText), nameof(KeptText), nameof(SizeText), nameof(ConfirmText), nameof(HasSomething), nameof(HasNothing))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private VideoTidy.Plan? _plan;

    private VideoTidy.Rules Rules => new(Seen, SeenAge.Value, Watched, WatchedAge.Value, NeverOpened, NeverOpenedAge.Value, Shorts, ShortsAge.Value,
        PerChannel, PerChannelKeep.Value);

    private async Task LoadAsync()
    {
        try
        {
            _rows = await _store.RunAsync(db => VideoTidy.Read(db, _busy));
        }
        catch (Exception ex)
        {
            App.Log("Videos: reading them for a tidy-up", ex);
            Error = "The videos couldn't be read.";
        }
        IsLoading = false;
        Recount();
    }

    private void Recount()
    {
        if (!IsLoading) Plan = VideoTidy.Make(_rows, Rules, _now);
    }

    partial void OnSeenChanged(bool value) => Recount();
    partial void OnSeenAgeChanged(Choice<int> value) => Recount();
    partial void OnWatchedChanged(bool value) => Recount();
    partial void OnWatchedAgeChanged(Choice<int> value) => Recount();
    partial void OnNeverOpenedChanged(bool value) => Recount();
    partial void OnNeverOpenedAgeChanged(Choice<int> value) => Recount();
    partial void OnShortsChanged(bool value) => Recount();
    partial void OnShortsAgeChanged(Choice<int> value) => Recount();
    partial void OnPerChannelChanged(bool value) => Recount();
    partial void OnPerChannelKeepChanged(Choice<int> value) => Recount();

    // what each rule finds on its own (the videos you keep aren't counted)
    public string SeenFound => Found(Plan?.Seen);
    public string WatchedFound => Found(Plan?.Watched);
    public string NeverOpenedFound => Found(Plan?.New);
    public string ShortsFound => Found(Plan?.Shorts);
    public string PerChannelFound => Found(Plan?.PerChannel);
    private static string Found(int? count) => count is int n ? n.ToString("#,0") : "…";

    public string OverviewText => Plan is { } p
        ? $"{Videos(p.All)} in Satchel · {p.AllNew:#,0} new · {p.AllWatched:#,0} watched · {p.AllKept:#,0} you keep"
        : "Counting the videos…";

    public string KeptText => "Never tidied away: saved, in Watch later, downloaded, in a playlist, on a board, with notes, half-watched, or playing now"
                              + (Plan is { Kept: > 0 } p ? $" — {p.Kept:#,0} of the ones the rules find stay for that." : ".");

    public string SizeText => Plan is { Ids.Count: > 0, Bytes: > 0 } p
        ? $"Their pictures take about {Format.Bytes(p.Bytes)}: the database gets that room back once Recently deleted lets them go (30 days)."
        : "";

    public bool HasSomething => Plan is { Ids.Count: > 0 };
    public bool HasNothing => Plan is { Ids.Count: 0 };
    public string ConfirmText => Plan is { Ids.Count: > 0 } p ? $"Delete {Videos(p.Ids.Count)}" : "Delete";

    private static string Videos(int n) => n == 1 ? "1 video" : $"{n:#,0} videos";

    private bool CanConfirm => !IsWorking && Plan is { Ids.Count: > 0 };

    /// <summary>Deletes what the rules take: one entry in Recently deleted.</summary>
    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        Save();
        IsWorking = true;
        Error = "";
        try
        {
            var done = await VideoTidy.RunAsync(_store, Rules, _busy, DateTime.Now);
            // tidying up on its own starts counting its day from this one
            if (Auto) _settings.Current.VideoTidyLastAuto = DateTime.Now;
            Close(done);
        }
        catch (Exception ex)
        {
            App.Log("Videos: tidying up", ex);
            Error = "Couldn't tidy up: " + ex.Message;
            IsWorking = false;
        }
    }

    private bool CanSaveRules => !IsWorking;

    /// <summary>Nothing to delete now: the rules (and tidying up on its own) are kept all the same.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveRules))]
    private void SaveRules()
    {
        Save();
        if (Auto) _settings.Current.VideoTidyLastAuto ??= DateTime.Now;
        Close(null);
    }

    private void Save()
    {
        var s = _settings.Current;
        (s.VideoTidySeen, s.VideoTidySeenDays, s.VideoTidyWatched, s.VideoTidyWatchedDays) = (Seen, SeenAge.Value, Watched, WatchedAge.Value);
        (s.VideoTidyNew, s.VideoTidyNewDays, s.VideoTidyShorts, s.VideoTidyShortsDays) = (NeverOpened, NeverOpenedAge.Value, Shorts, ShortsAge.Value);
        (s.VideoTidyPerChannel, s.VideoTidyPerChannelKeep, s.VideoTidyAuto) = (PerChannel, PerChannelKeep.Value, Auto);
    }
}
