using System.Windows;

namespace PriceListTool.Views;

public partial class SharedPartsDialog : Window
{
    public SharedPartsDialog(string title, IEnumerable<SharedPartRow> rows)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        Grid.ItemsSource = rows;
    }
}
