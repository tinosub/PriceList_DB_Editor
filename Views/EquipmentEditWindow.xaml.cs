using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PriceListTool.Models;
using PriceListTool.ViewModels;

namespace PriceListTool.Views;

public partial class EquipmentEditWindow : Window
{
    public EquipmentEditWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    /// <summary>부품 목록의 행을 더블클릭하면 신규 추가와 같은 창으로 수정</summary>
    private void OnPartDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject d) return;
        if (FindAncestor<Button>(d) != null) return; // 행 안의 버튼(삭제)은 제외
        var row = FindAncestor<DataGridRow>(d);
        if (row?.Item is Part part && DataContext is MainViewModel vm)
            vm.EditPartCommand.Execute(part);
    }

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            d = d is Visual || d is System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d)
                : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }
}
