using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

public partial class MoneyView : UserControl
{
    public MoneyView()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>
    /// Quick keys while you're not typing: N money out, I money in, B a basket, W move money; ← / → change the month on
    /// the overview and budgets.
    /// </summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not MoneyViewModel vm || e.Handled || Keyboard.Modifiers != ModifierKeys.None) return;
        if (Keyboard.FocusedElement is TextBoxBase or ComboBox or ComboBoxItem) return;
        switch (e.Key)
        {
            case Key.N: vm.AddEntryCommand.Execute(null); break;
            case Key.I: vm.AddIncomeCommand.Execute(null); break;
            case Key.B: vm.BasketCommand.Execute(null); break;
            case Key.W: vm.TransferCommand.Execute(null); break;
            case Key.Left when vm.Current is MoneyOverviewViewModel o: o.PrevMonthCommand.Execute(null); break;
            case Key.Right when vm.Current is MoneyOverviewViewModel o: o.NextMonthCommand.Execute(null); break;
            case Key.Left when vm.Current is MoneyBudgetsViewModel bv: bv.PrevMonthCommand.Execute(null); break;
            case Key.Right when vm.Current is MoneyBudgetsViewModel bv: bv.NextMonthCommand.Execute(null); break;
            default: return;
        }
        e.Handled = true;
    }
}
