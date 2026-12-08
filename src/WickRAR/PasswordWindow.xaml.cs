using System.Windows;

namespace WickRAR;

public partial class PasswordWindow : Window
{
    PasswordWindow(string archiveName, bool wrongBefore)
    {
        InitializeComponent();
        Message.Text = $"\"{archiveName}\" está protegido por senha.";
        if (wrongBefore) WrongText.Visibility = Visibility.Visible;
        Loaded += (_, _) => Box.Focus();
    }

    /// <returns>A senha digitada, ou null se o usuário cancelar.</returns>
    public static string? Ask(Window owner, string archiveName, bool wrongBefore)
    {
        var w = new PasswordWindow(archiveName, wrongBefore) { Owner = owner };
        return w.ShowDialog() == true ? w.Box.Password : null;
    }

    void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (Box.Password.Length == 0) { Box.Focus(); return; }
        DialogResult = true;
    }
}
