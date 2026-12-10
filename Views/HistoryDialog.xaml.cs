using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using PriceListTool.ViewModels;

namespace PriceListTool.Views;

public partial class HistoryDialog : Window
{
    private readonly ObservableCollection<HistoryRowViewModel> _rows;
    private readonly Func<int, bool>? _deleteEntry;

    /// <summary>사용자가 "이 시점으로 복원"을 누른 항목. null이면 복원 없이 닫힘.</summary>
    public HistoryRowViewModel? RestoreRequested { get; private set; }

    public HistoryDialog(string title, IEnumerable<HistoryRowViewModel> rows, Func<int, bool>? deleteEntry = null)
    {
        InitializeComponent();
        TitleText.Text = title;
        _deleteEntry = deleteEntry;
        _rows = new ObservableCollection<HistoryRowViewModel>(rows);
        Grid.ItemsSource = _rows;
    }

    private void OnRestoreClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HistoryRowViewModel row })
        {
            var confirm = MessageBox.Show(
                $"'{row.NewValue}' -> '{row.OldValue}' 로 되돌립니다. 계속할까요?",
                "복원 확인", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            RestoreRequested = row;
            PopupHelper.Finish(this, true);
        }
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HistoryRowViewModel row }) return;

        var confirm = MessageBox.Show(
            $"이 이력 행을 삭제할까요?\n({row.ChangedAt}  {row.FieldName})\n삭제하면 이 시점으로는 복원할 수 없습니다.",
            "이력 삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        if (_deleteEntry == null || _deleteEntry(row.Entry.Id))
            _rows.Remove(row);
    }
}
