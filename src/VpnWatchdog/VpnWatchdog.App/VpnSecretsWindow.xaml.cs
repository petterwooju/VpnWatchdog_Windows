using System.Windows;
using VpnWatchdog.Shared;

namespace VpnWatchdog.App;

public partial class VpnSecretsWindow : Window
{
    public VpnSecretsWindow()
    {
        InitializeComponent();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var user = UsernameBox.Text?.Trim() ?? "";
        var pwd = PasswordBox.Password ?? "";

        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pwd))
        {
            MessageBox.Show(this, "用户名和密码不能为空。\nUsername and password are required.", "VpnWatchdog");
            return;
        }

        // 固定 01.lynx（后续可做成可配置）
        CredentialStore.Save("01.lynx", user, pwd);
        MessageBox.Show(this, "已保存。\nSaved.", "VpnWatchdog");
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
