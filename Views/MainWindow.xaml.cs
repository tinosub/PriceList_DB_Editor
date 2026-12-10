using System.ComponentModel;
using System.Windows;
using PriceListTool.ViewModels;

namespace PriceListTool.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = MainViewModel.CreateDefault();
        DataContext = _vm;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_vm.IsDirty || _vm.HasPendingBlockEdits)
        {
            var r = MessageBox.Show("저장하지 않은 변경 내용이 있습니다. 저장할까요?", "저장 확인",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
                return;
            }
            if (r == MessageBoxResult.Yes && !_vm.TrySaveCurrent())
            {
                e.Cancel = true;
                return;
            }
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _vm.Cleanup();
    }
}
