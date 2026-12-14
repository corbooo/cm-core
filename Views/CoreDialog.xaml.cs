using System.Windows;

namespace CMCore;

public partial class CoreDialog : Window
{
    private CoreDialog(string title, string message, bool confirmation)
    {
        InitializeComponent();

        Title = title;
        HeadingText.Text = title;
        MessageText.Text = message;

        if (!confirmation)
        {
            CancelButton.Content = "OK";
            ConfirmButton.Visibility = Visibility.Collapsed;
        }

        Loaded += (_, _) => CancelButton.Focus();
    }

    public static bool Confirm(Window owner, string title, string message)
    {
        var dialog = new CoreDialog(title, message, true) { Owner = owner };
        return dialog.ShowDialog() == true;
    }

    public static void Notice(Window owner, string title, string message)
    {
        var dialog = new CoreDialog(title, message, false) { Owner = owner };
        dialog.ShowDialog();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) { DialogResult = false; }
    private void Confirm_Click(object sender, RoutedEventArgs e) { DialogResult = true; }
}
