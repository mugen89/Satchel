using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class FilesView : UserControl
{
    private FilesViewModel? _vm;
    private Point? _dragStart;
    private VaultFile? _dragFile;
    private bool _draggingOut;

    public FilesView()
    {
        InitializeComponent();
        // Files dropped anywhere on the page go into the vault (into the open folder, if one is open).
        _ = new FileDropTarget(this, DropZone, path => !_draggingOut && FileVault.CanAdd(path), files => _vm?.ImportFilesAsync(files) ?? Task.CompletedTask);
        DataContextChanged += (_, _) => Attach(DataContext as FilesViewModel);
        PreviewKeyDown += OnPreviewKeyDown;
        WebView.DownloadRequested += () => _vm?.SaveCopyCommand.Execute(null);
        Unloaded += (_, _) => WebView.Clear();
    }

    private void Attach(FilesViewModel? vm)
    {
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = vm;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
        ShowPreview(_vm?.Preview);
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilesViewModel.Preview)) ShowPreview(_vm?.Preview);
        else if (e.PropertyName == nameof(FilesViewModel.IsPreviewOpen) && _vm?.IsPreviewOpen == true) Dispatcher.BeginInvoke(() => Focus());
    }

    /// <summary>Puts the preview in the matching viewer (only one is visible at a time).</summary>
    private void ShowPreview(FilePreview? p)
    {
        ImageScroller.Visibility = TextView.Visibility = DocView.Visibility = WebView.Visibility = ArchiveView.Visibility = NoPreview.Visibility = Visibility.Collapsed;
        ImageView.Source = null;
        TextView.Text = "";
        DocView.Document = null;
        if (p?.Mode != PreviewMode.Web) WebView.Clear();
        if (p == null) return;
        switch (p.Mode)
        {
            case PreviewMode.Image:
                ImageView.Source = p.Image;
                ImageScroller.Visibility = Visibility.Visible;
                break;
            case PreviewMode.Text:
                TextView.Text = p.Text;
                TextView.ScrollToHome();
                TextView.Visibility = Visibility.Visible;
                break;
            case PreviewMode.Markdown:
                DocView.Document = Render(p);
                DocView.Visibility = Visibility.Visible;
                break;
            case PreviewMode.Web when p.Bytes != null:
                WebView.Visibility = Visibility.Visible;
                WebView.ShowFile(p.Bytes, p.Mime, _vm?.PreviewFile?.FileName is { Length: > 0 } name ? name : "file", p.IsMedia, p.IsVideo);
                break;
            case PreviewMode.Archive:
                ArchiveView.Visibility = Visibility.Visible;
                break;
            default:
                NoPreview.Visibility = Visibility.Visible;
                break;
        }
    }

    private System.Windows.Documents.FlowDocument Render(FilePreview p)
    {
        Brush R(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;
        bool dark = ThemeState.Instance.IsDark;
        var style = new ReaderStyle(R("SurfaceBrush"), R("TextBrush"), R("TextMutedBrush"), R("AccentTextBrush"),
            new SolidColorBrush(Color.FromArgb(dark ? (byte)40 : (byte)22, 128, 128, 128)), R("StrokeBrush"), R("AccentBrush"),
            new FontFamily("Segoe UI Variable Text, Segoe UI"), new FontFamily("Segoe UI Variable Display, Segoe UI"), (FontFamily)FindResource("MonoFont"),
            15, 1.55, false, dark);
        var images = p.Images;
        var doc = MarkdownRenderer.Render(p.Text, style,
            url => images.FirstOrDefault(i => string.Equals(i.Name, url, StringComparison.OrdinalIgnoreCase)) is { } img ? ImageService.ToBitmap(img.Data) : null,
            url => UiCommands.OpenUrl.Execute(url), out _);
        doc.PagePadding = new Thickness(30, 22, 30, 30);
        doc.MaxPageWidth = 900;
        return doc;
    }

    // ----- keys -----

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm == null || e.Handled) return;
        bool typing = Keyboard.FocusedElement is TextBoxBase or ComboBox or ComboBoxItem or PasswordBox;
        var mods = Keyboard.Modifiers;
        if (mods == ModifierKeys.Control && e.Key == Key.V && !typing)
        {
            _vm.PasteCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (mods != ModifierKeys.None || typing) return;
        switch (e.Key)
        {
            case Key.Space or Key.Enter when !_vm.IsPreviewOpen && _vm.Selected is { IsTrashed: false }:
                _vm.OpenPreviewCommand.Execute(_vm.Selected);
                break;
            case Key.Left when _vm.IsPreviewOpen:
                _vm.PreviewPreviousCommand.Execute(null);
                break;
            case Key.Right when _vm.IsPreviewOpen:
                _vm.PreviewNextCommand.Execute(null);
                break;
            case Key.Delete when _vm.Selected != null && !_vm.IsPreviewOpen:
                _vm.DeleteCommand.Execute(_vm.Selected);
                break;
            case Key.F2 when _vm.Selected is { IsTrashed: false } && !_vm.IsPreviewOpen:
                if (_vm.IsGrid) _vm.BeginRename(_vm.Selected);
                else _vm.RenameCommand.Execute(_vm.Selected);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    // ----- mouse: open, drag out -----

    private void OnFileDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: VaultFile { IsTrashed: false } file }) _vm?.OpenPreviewCommand.Execute(file);
        e.Handled = true;
    }

    private void OnFileMouseDown(object sender, MouseButtonEventArgs e)
    {
        // A click inside the rename box on a card is typing, not a drag or a selection.
        if (e.OriginalSource is DependencyObject d && FindParent<TextBox>(d) != null) return;
        _dragStart = e.GetPosition(this);
        _dragFile = (sender as FrameworkElement)?.DataContext as VaultFile;
        Focus();
    }

    private static T? FindParent<T>(DependencyObject d) where T : DependencyObject
    {
        for (var x = d; x != null; x = x is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            if (x is T t) return t;
        return null;
    }

    // ----- renaming on the card -----

    /// <summary>A click on the name of the card that's already selected renames it (like Explorer); otherwise the click selects.</summary>
    private void OnNameMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_vm == null || e.ClickCount != 1 || sender is not FrameworkElement { DataContext: VaultFile { IsTrashed: false } file }) return;
        if (!ReferenceEquals(_vm.Selected, file)) return;
        _vm.BeginRename(file);
        e.Handled = true;
    }

    private void OnRenameBoxVisible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox { IsVisible: true } box)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => { box.Focus(); box.SelectAll(); });
    }

    private void OnRenameKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm == null) return;
        if (e.Key == Key.Enter) { _vm.CommitRename(); Focus(); e.Handled = true; }
        else if (e.Key == Key.Escape) { _vm.CancelRename(); Focus(); e.Handled = true; }
    }

    private void OnRenameLostFocus(object sender, KeyboardFocusChangedEventArgs e) => _vm?.CommitRename();

    private async void OnFileMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragStart is not { } start || _dragFile == null || e.LeftButton != MouseButtonState.Pressed || _draggingOut) return;
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - start.X) < SystemParameters.MinimumHorizontalDragDistance * 3 && Math.Abs(p.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance * 3) return;
        var file = _dragFile;
        _dragStart = null;
        await DragOutAsync((DependencyObject)sender, file);
    }

    private void OnDragSourceDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && _vm?.Selected is { IsTrashed: false } file)
        {
            _vm.OpenPreviewCommand.Execute(file);
            return;
        }
        _dragStart = e.GetPosition(this);
        _dragFile = _vm?.Selected;
    }

    private void OnDragSourceMove(object sender, MouseEventArgs e) => OnFileMouseMove(sender, e);

    // ----- a card dragged onto a section in the side panel (1.5.0) -----

    private void OnSectionDragOver(object sender, DragEventArgs e)
    {
        if (!_draggingOut || _dragFile == null || sender is not FrameworkElement { DataContext: SideFilter { Payload: string } }) return;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void OnSectionDrop(object sender, DragEventArgs e)
    {
        if (_vm == null || !_draggingOut || _dragFile is not { } file || sender is not FrameworkElement { DataContext: SideFilter { Key: "folder", Payload: string section } } || section.Length == 0) return;
        e.Handled = true;
        e.Effects = DragDropEffects.Copy;
        await _vm.MoveToSectionAsync(file, section);
    }

    /// <summary>
    /// Drags a file out of the vault: a temporary copy is handed to Explorer or the app it's dropped on (and wiped with the
    /// other temporary copies later).
    /// </summary>
    private async Task DragOutAsync(DependencyObject source, VaultFile file)
    {
        if (_vm == null || file.IsTrashed) return;
        _draggingOut = true;
        try
        {
            var path = await _vm.TempCopyForDragAsync(file);
            if (Mouse.LeftButton != MouseButtonState.Pressed) return;
            var data = new DataObject(DataFormats.FileDrop, new[] { path });
            DragDrop.DoDragDrop(source, data, DragDropEffects.Copy);
        }
        catch (Exception ex)
        {
            App.Log("File vault drag", ex);
        }
        finally
        {
            _draggingOut = false;
        }
    }
}
