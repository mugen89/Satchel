using System.ComponentModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel.Views.Pages;

public partial class CvView : UserControl
{
    private CvViewModel? _vm;

    public CvView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as CvViewModel);
        SizeChanged += (_, _) => UpdateLayoutMode();
        PreviewHost.SizeChanged += (_, _) => FitPage();
        Preview.PageLoaded += FitPage;
        Unloaded += (_, _) => Preview.Clear();
        Loaded += (_, _) => { UpdateLayoutMode(); Refresh(full: true); };
    }

    private void Attach(CvViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.PreviewChanged -= Refresh;
            _vm.PropertyChanged -= OnVmChanged;
        }
        _vm = vm;
        if (_vm == null) return;
        _vm.PreviewChanged += Refresh;
        _vm.PropertyChanged += OnVmChanged;
        UpdateLayoutMode();
        Refresh(full: true);
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CvViewModel.ShowEditor) or nameof(CvViewModel.ShowPreview) or nameof(CvViewModel.HasCurrent)) ApplyPanes();
    }

    /// <summary>Narrow windows show the editor or the page (a switch at the top); wide ones show both.</summary>
    private void UpdateLayoutMode()
    {
        if (_vm == null) return;
        _vm.IsNarrow = ActualWidth > 0 && ActualWidth < 1300;
        ApplyPanes();
    }

    private void ApplyPanes()
    {
        if (_vm == null) return;
        bool editor = _vm.ShowEditor, preview = _vm.ShowPreview;
        EditorColumn.Width = editor ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        EditorColumn.MinWidth = editor ? 380 : 0;
        PreviewColumn.Width = preview ? new GridLength(editor ? 1.15 : 1, GridUnitType.Star) : new GridLength(0);
        EditorPane.Visibility = editor && _vm.HasCurrent ? Visibility.Visible : Visibility.Collapsed;
        PreviewPane.Visibility = preview && _vm.HasCurrent ? Visibility.Visible : Visibility.Collapsed;
        Dispatcher.BeginInvoke(FitPage, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>New content for the page: a full reload, or just the content swapped in (keeps the scroll position, no flicker).</summary>
    private async void Refresh(bool full)
    {
        if (_vm == null || !IsLoaded) return;
        if (!_vm.HasCurrent) { Preview.Clear(); return; }
        if (full || !Preview.IsPageLoaded)
        {
            Preview.ShowHtml(_vm.PreviewPage());
            return;
        }
        var script = $"window.__cv({JsonSerializer.Serialize(_vm.PreviewCss())},{JsonSerializer.Serialize(_vm.PreviewBody())})";
        if (await Preview.ScriptAsync(script) == null) Preview.ShowHtml(_vm.PreviewPage());
    }

    /// <summary>The page fills the preview's width (zoomed out on small windows, a little in on big ones).</summary>
    private void FitPage()
    {
        if (_vm == null || PreviewHost.ActualWidth < 50) return;
        Preview.ZoomFactor = Math.Clamp((PreviewHost.ActualWidth - 24) / (_vm.PageWidthPx + 48), 0.35, 1.6);
    }

    private void OnAddSectionClick(object sender, RoutedEventArgs e)
    {
        if (_vm == null) return;
        var menu = new ContextMenu { PlacementTarget = AddSectionButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var option in _vm.AddableSections)
        {
            var item = new MenuItem { Header = option.Title, Icon = option.Glyph, ToolTip = option.HasSubtitle ? option.Subtitle : null };
            var chosen = option;
            item.Click += (_, _) => _vm.AddSectionCommand.Execute(chosen);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
}
