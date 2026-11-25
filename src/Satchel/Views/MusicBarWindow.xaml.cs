using System.Windows;
using System.Windows.Controls.Primitives;
using Satchel.Services;

namespace Satchel.Views;

/// <summary>The detached music player as a slim bar (1.5.16): what the top bar's player is, in a window of its own. A double click on the song makes it the whole player.</summary>
public partial class MusicBarWindow : MusicFloatingWindow
{
    public MusicBarWindow(MusicWindowService service)
    {
        InitializeComponent();
        Start(service, MusicWindowService.BarLook);
    }

    protected override Thickness ShadowRoom => Bar.Margin;

    protected override bool OnDoubleClicked()
    {
        // once the click is over: this window closes
        Dispatcher.BeginInvoke(() => Service.SetLookCommand.Execute(MusicWindowService.PlayerLook));
        return true;
    }

    protected override void AddItems(System.Windows.Controls.ContextMenu menu) =>
        menu.Items.Add(Item("Song name", Core.Glyphs.Music, () => Service.BarSong = !Service.BarSong, Service.BarSong));

    private void OnMenu(object sender, RoutedEventArgs e) => OpenMenu(MenuButton, PlacementMode.Bottom);
}
