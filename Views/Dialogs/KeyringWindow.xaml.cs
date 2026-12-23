using System.Windows;

namespace CMCore;

public partial class KeyringWindow : Window
{
    public KeyringWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => PasswordInput.Focus();
    }

    public string TakePassword()
    {
        string password = PasswordInput.Password;
        PasswordInput.Clear();

        return password;
    }

    private void Unlock_Click(object sender, RoutedEventArgs e)
    {
        using var password = PasswordInput.SecurePassword;
        if (password.Length == 0) return;
        DialogResult = true;
    }
}