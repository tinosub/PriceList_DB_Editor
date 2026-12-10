using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PriceListTool.Views;

public partial class BlockUsageDialog : Window
{
    private readonly Func<BlockUsageRow, Task>? _edit;
    private readonly Func<BlockUsageRow, Task>? _history;

    public BlockUsageDialog(string title, IEnumerable<BlockUsageRow> rows,
        Func<BlockUsageRow, Task>? edit = null, Func<BlockUsageRow, Task>? history = null)
    {
        InitializeComponent();
        TitleText.Text = title;
        _edit = edit;
        _history = history;
        Grid.ItemsSource = rows.ToList();
    }

    private async void OnGridDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_edit == null || e.OriginalSource is not DependencyObject d) return;
        if (FindAncestor<Button>(d) != null) return; // 열 제목의 필터 단추 등
        if (FindAncestor<DataGridRow>(d)?.Item is BlockUsageRow row) await _edit(row);
    }

    private async void OnEditClick(object sender, RoutedEventArgs e)
    {
        if (Grid.SelectedItem is BlockUsageRow row && _edit != null) await _edit(row);
        else MessageBox.Show("수정할 행을 먼저 선택하세요.", "확인 필요", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void OnHistoryClick(object sender, RoutedEventArgs e)
    {
        if (Grid.SelectedItem is BlockUsageRow row && _history != null) await _history(row);
        else MessageBox.Show("이력을 볼 행을 먼저 선택하세요.", "확인 필요", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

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
