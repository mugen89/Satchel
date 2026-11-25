using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>Unread mail across the accounts (from the copy on this PC).</summary>
public sealed partial class MailWidget : WidgetViewModel
{
    public MailWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "mail";
    public override string Title => "Mail";
    public override string Glyph => Glyphs.Mail;
    public override string ActionText => "Inbox";
    public override string ActionPage => "Mail";
    public ObservableCollection<MailMessage> Items { get; } = [];
    protected override int DefaultCapacity => 5;

    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private bool _hasAccounts;

    public override void Update(DashboardData data)
    {
        Items.Clear();
        HasAccounts = data.MailAccounts > 0;
        foreach (var m in data.UnreadMail.Take(Capacity)) Items.Add(m);
        Summary = data.MailUnread switch
        {
            0 => "Nothing unread",
            1 => "1 unread in the inboxes",
            var n => $"{n} unread in the inboxes"
        };
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private void Open(MailMessage? m)
    {
        if (m != null) Owner.Navigator.NavigateTo("Mail", new MailTarget(m.AccountId, m.RemoteId));
    }

    [RelayCommand]
    private void Connect() => Owner.Navigator.NavigateTo("Mail", "setup");
}

/// <summary>What you're studying: this week's hours, the streak, courses in progress.</summary>
public sealed partial class LearningWidget : WidgetViewModel
{
    public LearningWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "learning";
    public override string Title => "Learning";
    public override string Glyph => Glyphs.Learn;
    public override string ActionText => "Courses";
    public override string ActionPage => "Learning";
    public ObservableCollection<Course> Items { get; } = [];
    protected override int DefaultCapacity => 4;

    [ObservableProperty] private string _weekText = "";

    public override void Update(DashboardData data)
    {
        Items.Clear();
        foreach (var c in data.Courses.Where(c => c.Status == CourseStatus.Active).OrderByDescending(c => c.UpdatedAt).Take(Capacity)) Items.Add(c);
        WeekText = data.StudyWeekMinutes > 0 ? $"{Format.Hours(data.StudyWeekMinutes)} studied this week" : "Nothing studied this week yet";
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private void Open(Course? c)
    {
        if (c != null) Owner.Navigator.NavigateTo("Learning", c.Id);
    }

    [RelayCommand]
    private void Create() => Owner.Navigator.NavigateTo("Learning", "new");
}
