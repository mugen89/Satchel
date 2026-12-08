using System.Windows;
using System.Windows.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>2.0.0: Music → Audiobooks (the shelf and one book). A folder or file dropped on it becomes a book.</summary>
public partial class AudiobooksPanel : UserControl
{
    public AudiobooksPanel()
    {
        InitializeComponent();
        DragOver += OnDragOver;
        Drop += OnDrop;
    }

    private AudiobooksViewModel? Vm => DataContext as AudiobooksViewModel;

    private static string[] Paths(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files ? files : [];

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = Paths(e).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        var paths = Paths(e);
        if (paths.Length == 0 || Vm is not { } vm) return;
        e.Handled = true;
        foreach (var p in paths) await vm.AddPathAsync(p);
    }

    /// <summary>The open book's ⋯: the same menu as a card's.</summary>
    private void OnBookMore(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || Vm?.Open is not { } card || Resources["BookMenu"] is not ContextMenu menu) return;
        menu.DataContext = card;
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
