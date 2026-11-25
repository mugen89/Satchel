using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class WorldsView : UserControl
{
    private WorldsViewModel? _vm;
    private bool _fitPending;

    public WorldsView()
    {
        InitializeComponent();
        WorldGraph.NodeActivated += item => _ = _vm?.OpenGraphItemAsync(item);
        PictureSpot.DragOver += OnPictureDragOver;
        PictureSpot.Drop += OnPictureDrop;
        DataContextChanged += (_, e) =>
        {
            if (_vm != null)
            {
                _vm.FlushRequested -= FlushEditors;
                _vm.TitleFocusRequested -= FocusTitle;
                _vm.FitRequested -= Fit;
                _vm.PropertyChanged -= OnVmChanged;
            }
            _vm = e.NewValue as WorldsViewModel;
            if (_vm != null)
            {
                _vm.FlushRequested += FlushEditors;
                _vm.TitleFocusRequested += FocusTitle;
                _vm.FitRequested += Fit;
                _vm.PropertyChanged += OnVmChanged;
            }
        };
        Unloaded += (_, _) => FlushEditors();
    }

    /// <summary>What's typed in the editors goes into the pages before they're saved.</summary>
    private void FlushEditors()
    {
        PageEditor.Flush();
        DesignEditor.Flush();
    }

    /// <summary>A new page: the caret goes to its title — unless another page is open by the time this runs (it waits for input
    /// priority, and a late focus would pull the caret out of what you're typing in).</summary>
    private void FocusTitle()
    {
        var page = _vm?.Page;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (page == null || !ReferenceEquals(_vm?.Page, page)) return;
            PageTitle.Focus();
            Keyboard.Focus(PageTitle);
        });
    }

    private void Fit() => WorldGraph.FitAll();

    /// <summary>A new graph is fitted to the window once it has settled a little.</summary>
    private async void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WorldsViewModel.Graph) || _fitPending) return;
        _fitPending = true;
        await Task.Delay(700);
        _fitPending = false;
        WorldGraph.FitAll();
    }

    private void OnPictureClick(object sender, MouseButtonEventArgs e) => _vm?.ChoosePictureCommand.Execute(null);

    private void OnPictureDragOver(object sender, DragEventArgs e)
    {
        e.Effects = ImageService.HasImage(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnPictureDrop(object sender, DragEventArgs e)
    {
        var images = ImageService.FromDataObject(e.Data, 800);
        if (images.Count > 0) _vm?.SetPicture(images[0]);
        e.Handled = true;
    }
}
