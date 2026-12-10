using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PriceListTool.Views;

/// <summary>Description Block 추가: [신규 작성] 또는 [기존 블록 연결] 탭</summary>
public partial class AddDescriptionBlockDialog : Window
{
    private readonly IReadOnlyList<BlockSearchRow> _allBlocks;

    /// <summary>true면 '기존 블록 연결' (SelectedBlockIds), false면 신규 작성 (SourceSheet/ItemLabel/RawText)</summary>
    public bool IsExistingMode { get; private set; }
    public List<int> SelectedBlockIds { get; private set; } = new();
    public List<BlockSearchRow> SelectedBlocks { get; private set; } = new();

    public string SourceSheet { get; private set; } = "System";
    public string ItemLabel { get; private set; } = "";
    public string RawText { get; private set; } = "";

    public AddDescriptionBlockDialog(IReadOnlyList<BlockSearchRow> allBlocks)
    {
        InitializeComponent();
        _allBlocks = allBlocks;
        ResultCountText.Text = "검색어를 입력하고 [검색] 또는 Enter를 누르세요.";
    }

    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Tabs)) return; // 안쪽 그리드/콤보의 선택 변경 이벤트는 무시
        var existing = Tabs.SelectedIndex == 1;
        OkButton.Content = existing ? "선택 블록 연결" : "추가";
        if (existing) Dispatcher.BeginInvoke(new Action(() => SearchBox.Focus()));
    }

    private void OnSearch(object sender, RoutedEventArgs e) => RunSearch();

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        RunSearch();
    }

    /// <summary>쉼표로 나눈 모든 검색어가 (품목명 또는 문구내용)에 들어 있는 블록을 전부 표시</summary>
    private void RunSearch()
    {
        var terms = SearchBox.Text.Split(',')
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (terms.Count == 0)
        {
            ResultGrid.ItemsSource = null;
            ResultCountText.Text = "검색어를 입력하세요.";
            return;
        }

        var hits = _allBlocks
            .Where(b => terms.All(t =>
                b.ItemLabel.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                b.Text.Contains(t, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        ResultGrid.ItemsSource = hits;
        ResultCountText.Text = $"검색 결과 {hits.Count}건  (검색어: {string.Join(" + ", terms)})";
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (Tabs.SelectedIndex == 1)
        {
            var selected = ResultGrid.SelectedItems.OfType<BlockSearchRow>().ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("연결할 블록을 검색 결과에서 선택하세요.", "확인 필요", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            IsExistingMode = true;
            SelectedBlockIds = selected.Select(b => b.BlockId).ToList();
            SelectedBlocks = selected;
            PopupHelper.Finish(this, true);
            return;
        }

        var label = ItemLabelBox.Text.Trim();
        if (string.IsNullOrEmpty(label))
        {
            MessageBox.Show("품목명을 입력하세요.", "확인 필요", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        IsExistingMode = false;
        SourceSheet = SysRadio.IsChecked == true ? "Sys" : "Cantilever";
        ItemLabel = label;
        RawText = RawTextEditor.MarkupText; // 서식(<b>/<sup>/<sub>) 포함
        PopupHelper.Finish(this, true);
    }

    private void OnCancel(object sender, RoutedEventArgs e) => PopupHelper.Finish(this, false);
}
