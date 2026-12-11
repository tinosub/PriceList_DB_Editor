using System.Windows;
using System.Windows.Threading;

namespace AFMSpecificationTool;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        ModernWpf.ThemeManager.Current.ApplicationTheme = ModernWpf.ApplicationTheme.Light;
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
    }
}