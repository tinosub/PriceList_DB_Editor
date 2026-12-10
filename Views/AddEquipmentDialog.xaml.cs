using System.Windows;

namespace PriceListTool.Views;

public partial class AddEquipmentDialog : Window
{
    public string EquipmentName { get; private set; } = "";

    public AddEquipmentDialog()
    {
        InitializeComponent();
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            MessageBox.Show("장비 이름을 입력하세요.", "확인 필요", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        EquipmentName = name;
        PopupHelper.Finish(this, true);
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        PopupHelper.Finish(this, false);
    }
}
