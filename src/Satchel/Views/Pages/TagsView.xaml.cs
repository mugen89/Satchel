using System.Windows;
using System.Windows.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>2.0.0: Tags across tabs — every tag, and a page per tag.</summary>
public partial class TagsView : UserControl
{
    /// <summary>Narrower than this (beside another tab), Rename, Pin and Take off go under the tag's name.</summary>
    private const double Narrow = 820;

    private TagsViewModel? _vm;

    public TagsView()
    {
        InitializeComponent();
        Header.SizeChanged += (_, e) => Fit(e.NewSize.Width);
        DataContextChanged += (_, e) =>
        {
            if (_vm != null) _vm.SearchFocusRequested -= OnFindFocus;
            _vm = e.NewValue as TagsViewModel;
            if (_vm != null) _vm.SearchFocusRequested += OnFindFocus;
        };
    }

    /// <summary>Ctrl+F: find a tag.</summary>
    private void OnFindFocus()
    {
        FindBox.Focus();
        FindBox.SelectAll();
    }

    private void Fit(double width)
    {
        bool narrow = width < Narrow;
        Grid.SetRow(Tools, narrow ? 1 : 0);
        Grid.SetColumn(Tools, narrow ? 0 : 1);
        Grid.SetColumnSpan(Tools, narrow ? 2 : 1);
        Tools.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Tools.Margin = narrow ? new Thickness(0, 12, 0, 0) : new Thickness(16, 0, 0, 0);
    }
}
