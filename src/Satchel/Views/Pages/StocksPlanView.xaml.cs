using System.Windows;
using System.Windows.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class StocksPlanView : UserControl
{
    public StocksPlanView() => InitializeComponent();

    /// <summary>A rule typed in place is kept as soon as the box is left.</summary>
    private void OnRuleLostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is StocksPlanViewModel vm) vm.SaveRulesCommand.Execute(null);
    }
}
