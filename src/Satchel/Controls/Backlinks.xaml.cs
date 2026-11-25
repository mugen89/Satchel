using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>
/// "Linked from" (1.5.5): the notes, board notes and documents that link to an item, as chips that open them. Reads them
/// again whenever it's shown or the item changes.
/// </summary>
public partial class Backlinks : UserControl
{
    private int _request;

    public Backlinks()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => { if (IsVisible) _ = ReloadAsync(); };
    }

    /// <summary>A <see cref="LinkService.Kinds"/> kind: "note", "project", "book", "board", "doc", "page" — or (1.5.9) "task", "contact", "video", "bill", "account", "file".</summary>
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(Backlinks), new PropertyMetadata("", OnTargetChanged));
    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    public static readonly DependencyProperty ItemIdProperty = DependencyProperty.Register(
        nameof(ItemId), typeof(int), typeof(Backlinks), new PropertyMetadata(0, OnTargetChanged));
    public int ItemId { get => (int)GetValue(ItemIdProperty); set => SetValue(ItemIdProperty, value); }

    /// <summary>Show the hint when nothing links here (else the whole strip steps aside).</summary>
    public static readonly DependencyProperty ShowEmptyProperty = DependencyProperty.Register(
        nameof(ShowEmpty), typeof(bool), typeof(Backlinks), new PropertyMetadata(true));
    public bool ShowEmpty { get => (bool)GetValue(ShowEmptyProperty); set => SetValue(ShowEmptyProperty, value); }

    /// <summary>On one line: "Linked from" and the chips beside it (a toolbar).</summary>
    public static readonly DependencyProperty CompactProperty = DependencyProperty.Register(
        nameof(Compact), typeof(bool), typeof(Backlinks), new PropertyMetadata(false, (d, e) =>
        {
            var b = (Backlinks)d;
            b.Panel.Orientation = (bool)e.NewValue ? Orientation.Horizontal : Orientation.Vertical;
            b.Header.Margin = (bool)e.NewValue ? new Thickness(0, 0, 8, 0) : new Thickness(0, 0, 0, 6);
            b.Header.VerticalAlignment = (bool)e.NewValue ? VerticalAlignment.Center : VerticalAlignment.Top;
            b.List.Margin = (bool)e.NewValue ? new Thickness(0, 6, 0, 0) : new Thickness(0);
        }));
    public bool Compact { get => (bool)GetValue(CompactProperty); set => SetValue(CompactProperty, value); }

    /// <summary>What was found last (for tests).</summary>
    public IReadOnlyList<LinkItem> Items { get; private set; } = [];

    private static void OnTargetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Backlinks b && b.IsVisible) _ = b.ReloadAsync();
    }

    public async Task ReloadAsync()
    {
        int request = ++_request;
        if (ItemId <= 0 || string.IsNullOrEmpty(Kind) || App.Services?.GetService<LinkService>() is not { } links)
        {
            Show([]);
            return;
        }
        try
        {
            var found = await links.BacklinksAsync(Kind, ItemId);
            if (request == _request) Show(found);
        }
        catch (Exception ex) { App.Log("Linked from", ex); }
    }

    private void Show(IReadOnlyList<LinkItem> found)
    {
        Items = found;
        List.ItemsSource = found;
        HeaderRun.Text = found.Count == 0 ? "Linked from" : $"Linked from ({found.Count})";
        Empty.Visibility = found.Count == 0 && ShowEmpty ? Visibility.Visible : Visibility.Collapsed;
        Panel.Visibility = found.Count == 0 && !ShowEmpty ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is LinkItem item) App.Services?.GetService<LinkService>()?.Open(item);
    }
}
