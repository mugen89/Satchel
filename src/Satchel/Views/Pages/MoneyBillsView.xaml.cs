using System.Windows.Controls;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class MoneyBillsView : UserControl
{
    public MoneyBillsView() => InitializeComponent();

    private void OnCurrencyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is MoneyBillsViewModel vm && sender is ComboBox { SelectedValue: string currency } && currency != vm.MainCurrency)
            vm.SetMainCurrencyCommand.Execute(currency);
    }
}
