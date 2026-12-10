using System.Windows;
using System.Windows.Controls;
using PriceListTool.Models;

namespace PriceListTool.Views;

/// <summary>부품 x 장비 연결 하나의 카테고리 / 구성 구분 / 수량 수정 창 (비모달)</summary>
public partial class LinkEditDialog : Window
{
    public string? CategoryLabel { get; private set; }
    public string SelectionCode { get; private set; } = SelectionCodes.Optional;

    public LinkEditDialog(string equipment, string partNo, string partName, string? category, string? code)
    {
        InitializeComponent();
        InfoText.Text = $"장비: {equipment}\n품번: {partNo}\n품명: {partName}";
        CategoryBox.Text = category ?? "";
        KindBox.SelectedIndex = SelectionCodes.KindOf(code, out var qty);
        QtyBox.Text = qty.ToString();
        UpdateQtyVisibility();
    }

    private void UpdateQtyVisibility() =>
        QtyPanel.Visibility = KindBox.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (QtyPanel == null) return;
        UpdateQtyVisibility();
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (!SelectionCodes.TryFromKind(KindBox.SelectedIndex, QtyBox.Text, out var code))
        {
            MessageBox.Show("수량은 1 이상의 정수로 입력하세요.", "확인 필요", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        CategoryLabel = string.IsNullOrWhiteSpace(CategoryBox.Text) ? null : CategoryBox.Text.Trim();
        SelectionCode = code;
        PopupHelper.Finish(this, true);
    }

    private void OnCancel(object sender, RoutedEventArgs e) => PopupHelper.Finish(this, false);
}
