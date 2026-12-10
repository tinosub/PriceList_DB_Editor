using System.Windows.Controls;
using System.Windows.Input;
using PriceListTool.ViewModels;

namespace PriceListTool.Views;

public partial class DetailPanel : UserControl
{
    public DetailPanel()
    {
        InitializeComponent();
    }

    /// <summary>상세 제목(부품명) 더블클릭 → 해당 부품 편집창 (모든 상세 화면 공통)</summary>
    private void OnTitleMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2) return;
        if (DataContext is MainViewModel vm && vm.SelectedPartRow?.Part is { } part)
        {
            e.Handled = true;
            vm.EditPartCommand.Execute(part);
        }
    }
}
