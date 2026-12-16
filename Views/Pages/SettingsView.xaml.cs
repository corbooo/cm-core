using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

using CMCore.Services;

namespace CMCore;

public partial class SettingsView : UserControl
{
    private readonly DiagnosticsService _diagnosticsService;

    public SettingsView(DiagnosticsService diagnosticsService)
    {
        InitializeComponent();

        _diagnosticsService = diagnosticsService;

        string? version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);

        VersionText.Text = $"Version {version}";
    }

    private void Diagnostics_Click(object sender, RoutedEventArgs e)
    {
        var window = new DiagnosticsWindow(_diagnosticsService)  { Owner = Window.GetWindow(this)  };
        window.ShowDialog();
    }

    private void Configuration_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            AppPaths.EnsureDataDirectory();

            Process.Start(new ProcessStartInfo
            {
                FileName = AppPaths.DataDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex) { CoreDialog.Notice(Window.GetWindow(this)!, "Configuration", ex.Message); }
    }
}