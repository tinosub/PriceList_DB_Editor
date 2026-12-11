using System.Windows;
using System.Windows.Threading;

namespace AFMSpecificationTool;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Use WPF's automatic hardware rendering when a supported GPU is available,
        // with the framework's software-rendering fallback on unsupported systems.
        System.Windows.Interop.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.Default;
        ModernWpf.ThemeManager.Current.ApplicationTheme = ModernWpf.ApplicationTheme.Light;
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
    }
}