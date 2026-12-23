using System.Windows;
using CMCore.Models;

namespace CMCore;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try { _ = AppSettings.Current; }
        catch (Exception ex)
        {
            MessageBox.Show($"{ex.Message}\n\nConfiguration file:\n{AppPaths.SettingsFile}", "CM Core Configuration", MessageBoxButton.OK, MessageBoxImage.Error);

            Shutdown(-1);
            return;
        }

        try
        {
            MainWindow = new MainWindow();
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"CM Core could not start.\n\n{ex.Message}", "CM Core Startup", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }
}