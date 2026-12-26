using System.Windows;
using System.Windows.Threading;
using SSHeer.Core;

namespace SSHeer;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        L10n.Current = SystemLanguages.SystemPreferred();

        using var mutex = new Mutex(true, @"Local\SSHeer.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                L10n.S("SSHeer уже запущен.", "SSHeer is already running."),
                "SSHeer",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        AppModel? model = null;
        app.DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            try
            {
                model?.ShutdownNow();
            }
            catch
            {
            }
            MessageBox.Show(
                L10n.S("Произошла непредвиденная ошибка. Системный прокси будет восстановлен при следующем запуске.",
                    "An unexpected error occurred. The system proxy will be restored on the next launch.") +
                "\n\n" + args.Exception.Message,
                "SSHeer",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            app.Shutdown(1);
        };

        try
        {
            model = new AppModel(app.Dispatcher);
            var window = new MainWindow(model);
            app.MainWindow = window;
            app.Run(window);
        }
        catch (Exception error)
        {
            try
            {
                model?.ShutdownNow();
            }
            catch
            {
            }
            MessageBox.Show(error.Message, "SSHeer", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            try
            {
                mutex.ReleaseMutex();
            }
            catch
            {
            }
        }
    }
}
