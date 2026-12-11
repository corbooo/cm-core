using System.Windows;
using CMCore.Services;

namespace CMCore;

public partial class MainWindow : Window
{
    private readonly SshService _sshService = new();

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void CheckUptime_Click(object sender, RoutedEventArgs e)
    {
        UptimeButton.IsEnabled = false;
        OutputText.Text = "Connecting...";

        try
        {
            OutputText.Text = await _sshService.ExecuteAsync("uptime -p");
        }
        catch (Exception ex)
        {
            OutputText.Text = $"Error: {ex.Message}";
        }
        finally
        {
            UptimeButton.IsEnabled = true;
        }
    }
}