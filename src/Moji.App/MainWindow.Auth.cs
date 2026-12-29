using Moji.Core;
using System.Windows;
using System.Windows.Controls;

namespace Moji.App;
public partial class MainWindow
{
    private async Task OpenWorkspaceAsync()
    {
        try
        {
            if (!await VM.OpenAsync()) ShowMigration();
        }
        catch (Exception error)
        {
            var retry = Ui.Button("重试", () => { }, true);
            retry.IsDefault = true;
            retry.Click += async (_, _) =>
            {
                retry.IsEnabled = false;
                retry.Content = "正在打开…";
                await OpenWorkspaceAsync();
            };
            ShowStartupForm("无法打开本机数据", UserMessages.For(error), retry);
            retry.Loaded += (_, _) => retry.Focus();
        }
    }

    private void ShowStartupForm(string title, string detail, params UIElement[] fields)
    {
        var form = Ui.Stack(Ui.Text(title, 22, null, true),
            Ui.Spaced(Ui.Text(detail, 14, "Sub"), new Thickness(0, 8, 0, 24)));
        foreach (var field in fields) form.Children.Add(field);
        form.Width = 360;
        form.HorizontalAlignment = HorizontalAlignment.Center;
        form.VerticalAlignment = VerticalAlignment.Center;
        AuthHost.Content = form;
        AuthHost.Visibility = Visibility.Visible;
        Shell.Visibility = Visibility.Collapsed;
    }

    private void ShowMigration()
    {
        var password = new PasswordBox();
        System.Windows.Automation.AutomationProperties.SetName(password, "旧密码");
        var status = Ui.Text("", 12, "Danger");
        status.Margin = new Thickness(0, 0, 0, 16);
        status.Visibility = Visibility.Collapsed;
        var button = Ui.Button("迁移并打开", () => { }, true);
        button.IsDefault = true;
        button.Click += async (_, _) =>
        {
            if (!button.IsEnabled) return;
            button.IsEnabled = password.IsEnabled = false;
            button.Content = "正在迁移…";
            status.Visibility = Visibility.Collapsed;
            try
            {
                await VM.MigrateAsync(password.Password);
                password.Clear();
            }
            catch (Exception error)
            {
                button.IsEnabled = password.IsEnabled = true;
                button.Content = "迁移并打开";
                status.Text = UserMessages.For(error);
                status.Visibility = Visibility.Visible;
                password.Focus();
                password.SelectAll();
            }
        };
        password.PasswordChanged += (_, _) => status.Visibility = Visibility.Collapsed;
        password.Loaded += (_, _) => password.Focus();
        ShowStartupForm("迁移旧版数据", "输入旧密码即可迁移到本机。下次打开墨记时无需密码。", Ui.Field("旧密码", password), status, button);
    }
}
