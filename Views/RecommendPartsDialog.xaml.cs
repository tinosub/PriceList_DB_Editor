using System.Windows;

namespace PriceListTool.Views;

public partial class RecommendPartsDialog : Window
{
    private readonly List<SelectablePartRow> _rows;

    public List<int> SelectedPartIds { get; private set; } = new();

    public RecommendPartsDialog(string title, List<SelectablePartRow> rows)
    {
        InitializeComponent();
        TitleText.Text = title;
        _rows = rows;
        Grid.ItemsSource = _rows;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        // 마지막으로 체크한 셀이 아직 커밋 안 됐을 수 있으니 강제로 커밋
        Grid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell, true);
        Grid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true);

        SelectedPartIds = _rows.Where(r => r.IsSelected).Select(r => r.PartId).ToList();
        PopupHelper.Finish(this, true);
    }

    /// <summary>추천 부품에 아무것도 연결하지 않고, 작성한 블록만 추가</summary>
    private void OnNone(object sender, RoutedEventArgs e)
    {
        SelectedPartIds = new List<int>();
        PopupHelper.Finish(this, true);
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        PopupHelper.Finish(this, false);
    }
}
