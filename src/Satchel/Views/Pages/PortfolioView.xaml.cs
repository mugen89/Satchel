using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class PortfolioView : UserControl
{
    private PortfolioViewModel? _vm;

    public PortfolioView()
    {
        InitializeComponent();
        _ = new FileDropTarget(this, DropZone, ImageService.IsImageFile, files => _vm?.DropImagesAsync(files) ?? Task.CompletedTask);
        DataContextChanged += (_, _) => Attach(DataContext as PortfolioViewModel);
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void Attach(PortfolioViewModel? vm)
    {
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = vm;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
        RenderStory();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PortfolioViewModel.Open))
        {
            RenderStory();
            PieceScroller.ScrollToTop();
        }
        else if (e.PropertyName == nameof(PortfolioViewModel.IsViewing) && _vm?.IsViewing == true) Focus();
    }

    /// <summary>The piece's story, written in Markdown, shown like the Library shows documents.</summary>
    private void RenderStory()
    {
        var md = _vm?.Open?.Description ?? "";
        if (md.Trim().Length == 0)
        {
            Story.Document = new FlowDocument();
            Story.Visibility = Visibility.Collapsed;
            return;
        }
        Brush R(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;
        bool dark = ThemeState.Instance.IsDark;
        var style = new ReaderStyle(Brushes.Transparent, R("TextBrush"), R("TextMutedBrush"), R("AccentTextBrush"),
            new SolidColorBrush(Color.FromArgb(dark ? (byte)40 : (byte)22, 128, 128, 128)), R("StrokeBrush"), R("AccentBrush"),
            new FontFamily("Segoe UI Variable Text, Segoe UI"), new FontFamily("Segoe UI Variable Display, Segoe UI"), (FontFamily)FindResource("MonoFont"),
            15.5, 1.6, false, dark);
        var doc = MarkdownRenderer.Render(md, style, _ => null, url => UiCommands.OpenUrl.Execute(url), out _);
        doc.PagePadding = new Thickness(6, 0, 6, 0);
        Story.Document = doc;
        Story.Visibility = Visibility.Visible;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm is not { IsViewing: true } || Keyboard.Modifiers != ModifierKeys.None) return;
        if (Keyboard.FocusedElement is TextBoxBase) return;
        switch (e.Key)
        {
            case Key.Left: _vm.PreviousImageCommand.Execute(null); break;
            case Key.Right: _vm.NextImageCommand.Execute(null); break;
            default: return;
        }
        e.Handled = true;
    }
}
