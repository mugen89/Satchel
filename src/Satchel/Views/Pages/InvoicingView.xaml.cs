using System.ComponentModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>Invoicing (2.0.0): the list of invoices, or one open beside its page (live, as you type).</summary>
public partial class InvoicingView : UserControl
{
    private InvoicingViewModel? _vm;

    public InvoicingView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as InvoicingViewModel);
        SizeChanged += (_, _) => UpdateLayoutMode();
        PreviewHost.SizeChanged += (_, _) => FitPage();
        Preview.PageLoaded += FitPage;
        Unloaded += (_, _) => Preview.Clear();
        Loaded += (_, _) => { UpdateLayoutMode(); Refresh(full: true); };
    }

    private void Attach(InvoicingViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.PreviewChanged -= Refresh;
            _vm.PrintRequested -= OnPrintRequested;
            _vm.PropertyChanged -= OnVmChanged;
            _vm.SearchFocusRequested -= OnSearchFocus;
        }
        _vm = vm;
        if (_vm == null) return;
        _vm.PreviewChanged += Refresh;
        _vm.PrintRequested += OnPrintRequested;
        _vm.PropertyChanged += OnVmChanged;
        _vm.SearchFocusRequested += OnSearchFocus;
        UpdateLayoutMode();
        Refresh(full: true);
    }

    private void OnSearchFocus()
    {
        if (_vm is { HasCurrent: true }) return;
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(InvoicingViewModel.ShowEditor) or nameof(InvoicingViewModel.ShowPreview) or nameof(InvoicingViewModel.HasCurrent)) ApplyPanes();
        else if (e.PropertyName == nameof(InvoicingViewModel.PageWidthPx)) FitPage();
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
        bool open = _vm.HasCurrent, editor = open && _vm.ShowEditor, preview = open && _vm.ShowPreview;
        if (!open)
        {
            // The list takes both columns.
            EditorColumn.Width = new GridLength(1, GridUnitType.Star);
            EditorColumn.MinWidth = 0;
            PreviewColumn.Width = new GridLength(0);
        }
        else
        {
            EditorColumn.Width = editor ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            EditorColumn.MinWidth = editor ? 400 : 0;
            PreviewColumn.Width = preview ? new GridLength(editor ? 1.15 : 1, GridUnitType.Star) : new GridLength(0);
        }
        EditorPane.Visibility = editor ? Visibility.Visible : Visibility.Collapsed;
        PreviewPane.Visibility = preview ? Visibility.Visible : Visibility.Collapsed;
        Dispatcher.BeginInvoke(FitPage, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>New content for the page: a full reload, or just the content swapped in (keeps the scroll position, no flicker).</summary>
    private async void Refresh(bool full) => await RefreshAsync(full);

    private async Task RefreshAsync(bool full)
    {
        if (_vm == null || !IsLoaded) return;
        if (!_vm.HasCurrent) { Preview.Clear(); return; }
        if (full || !Preview.IsPageLoaded)
        {
            Preview.ShowHtml(_vm.PreviewPage());
            return;
        }
        var script = $"window.__inv({JsonSerializer.Serialize(_vm.PreviewCss())},{JsonSerializer.Serialize(_vm.PreviewBody())})";
        if (await Preview.ScriptAsync(script) == null) Preview.ShowHtml(_vm.PreviewPage());
    }

    /// <summary>The page fills the preview's width (zoomed out on small windows, a little in on big ones).</summary>
    private void FitPage()
    {
        if (_vm == null || PreviewHost.ActualWidth < 50) return;
        Preview.ZoomFactor = Math.Clamp((PreviewHost.ActualWidth - 24) / (_vm.PageWidthPx + 48), 0.35, 1.6);
    }

    /// <summary>Print what the preview shows (the newest edits swapped in first): Windows' own printer dialog.</summary>
    private async void OnPrintRequested()
    {
        if (_vm == null) return;
        if (!_vm.ShowPreview) _vm.SetPaneCommand.Execute("preview");
        await RefreshAsync(full: false);
        for (int i = 0; i < 40 && !Preview.IsPageLoaded; i++) await Task.Delay(50);
        try
        {
            if (Preview.Core is { } core) core.ShowPrintUI(CoreWebView2PrintDialogKind.System);
        }
        catch (Exception ex) { (App.Services.GetService(typeof(Services.ToastService)) as Services.ToastService)?.Error("The printer dialog couldn't open: " + ex.Message); }
    }
}
