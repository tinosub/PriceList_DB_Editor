using System.Windows;
using System.Windows.Threading;

namespace PriceListTool;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // 시스템이 다크 모드여도 항상 밝은 테마로 고정
        ModernWpf.ThemeManager.Current.ApplicationTheme = ModernWpf.ApplicationTheme.Light;

        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"예상치 못한 오류가 발생했습니다. 방금 하던 작업은 저장되지 않았을 수 있습니다.\n\n{e.Exception.Message}",
            "오류", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    private void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            MessageBox.Show($"치명적 오류가 발생했습니다.\n\n{ex.Message}", "오류",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        var message = e.Exception.InnerException?.Message ?? e.Exception.Message;
        Current?.Dispatcher.Invoke(() =>
        {
            MessageBox.Show($"백그라운드 작업 중 오류가 발생했습니다.\n\n{message}", "오류",
                MessageBoxButton.OK, MessageBoxImage.Error);
        });
    }
}
