using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Moji.Core;

namespace Moji.App;
public partial class MainWindow
{
    internal void SettingsDialog(string initial = "general")
    {
        var layout = new DockPanel { Background = Ui.Resource("Panel") };
        var tabs = new StackPanel { Width = 176, Margin = new Thickness(12, 24, 12, 0) };
        var nav = new Border { Background = Ui.Resource("Side"), Child = tabs };
        layout.Children.Add(nav);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        layout.Children.Add(scroll);
        var dialog = Ui.Dialog(this, "偏好设置", layout, 880, Math.Min(720, SystemParameters.WorkArea.Height - 48));
        var buttons = new Dictionary<string, Button>();
        // Keep form state and pending update progress when switching sections.
        var sections = new Dictionary<string, StackPanel>();
        void Show(string tab)
        {
            foreach (var (key, button) in buttons)
            {
                button.Background = key == tab ? Ui.Resource("AccentLight") : Brushes.Transparent;
                button.Foreground = Ui.Resource(key == tab ? "OnSelected" : "Ink");
                button.FontWeight = key == tab ? FontWeights.SemiBold : FontWeights.Normal;
                AutomationProperties.SetItemStatus(button, key == tab ? "已选择" : "");
            }
            if (!sections.TryGetValue(tab, out var content))
            {
                content = new StackPanel { Margin = new Thickness(32, 24, 32, 24) };
                sections.Add(tab, content);
                switch (tab)
                {
                    case "general": RenderGeneralSettings(content, dialog); break;
                    case "sync": RenderConnectionSettings(content, dialog); break;
                    case "shortcuts": RenderShortcuts(content, dialog); break;
                    case "data": RenderDataSettings(content); break;
                    case "about": RenderAboutSettings(content); break;
                }
            }
            var changed = scroll.Content != null && scroll.Content != content;
            scroll.Content = content;
            scroll.ScrollToTop();
            if (changed) Reveal(content, y: 5);
        }

        foreach (var (id, label) in new[] { ("general","通用设置"), ("sync","云存档连接"), ("shortcuts","快捷键"), ("data","数据管理"), ("about","关于与更新") })
        {
            var button = Ui.Button(label, () => Show(id));
            button.Style = (Style)FindResource("NavButton");
            button.Margin = new Thickness(0, 2, 0, 2);
            button.Padding = new Thickness(12, 8, 12, 8);
            button.FontSize = 14;
            tabs.Children.Add(button);
            buttons[id] = button;
        }
        Show(initial);
        dialog.ShowDialog();
        if (VM.IsUnlocked) RefreshShell();
    }

    private static void SettingsHeading(StackPanel content, string title, string? detail = null)
    {
        content.Children.Add(Ui.Text(title, 22, null, true));
        if (detail != null) content.Children.Add(Ui.Spaced(Ui.Text(detail, 12, "Sub"), new Thickness(0, 8, 0, 0)));
        content.Children.Add(new Border { Height = 24 });
    }

    private void RenderGeneralSettings(StackPanel content, Window dialog)
    {
        SettingsHeading(content, "通用设置", "外观和字号调整后立即生效。");
        RenderThemeSettings(content);
        RenderFontSetting(content, dialog);

        var size = new Slider
        {
            Name = "EditorFontSize", Minimum = 11, Maximum = 28, TickFrequency = 1,
            IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 2, Value = VM.State!.Preferences.FontSize
        };
        AutomationProperties.SetName(size, "编辑器字号");
        var label = Ui.Text("", 14, null, true);
        var row = new DockPanel();
        var defaultSize = new Preferences().FontSize;
        var reset = Ui.Small("恢复默认", () => size.Value = defaultSize);
        DockPanel.SetDock(reset, Dock.Right);
        row.Children.Add(reset);
        row.Children.Add(label);
        var example = Ui.Text("今天天气晴朗，适合散步。  Aa 123", size.Value);
        void Preview()
        {
            label.Text = $"编辑器字号    {size.Value:0}";
            example.FontSize = size.Value;
            reset.IsEnabled = size.Value != defaultSize;
        }
        Preview();
        size.ValueChanged += (_, _) =>
        {
            Preview();
            VM.Change(v => v with { Preferences = v.Preferences with { FontSize = size.Value } }, "edit");
        };
        content.Children.Add(row);
        content.Children.Add(Ui.Spaced(size, new Thickness(0, 8, 0, 12)));
        content.Children.Add(new Border { Background = Ui.Resource("Soft"), Padding = new Thickness(16, 12, 16, 12),
            MinHeight = 68, CornerRadius = new CornerRadius(8), Child = example });
    }

    private void RenderConnectionSettings(StackPanel content, Window dialog)
    {
        SettingsHeading(content, "云存档连接", "使用自己的 GitHub 私有仓库。存档需要手动创建和读取。");
        var repo = Ui.Input(VM.State!.Sync.Repository, "用户名/仓库名");
        var token = new PasswordBox { Password = VM.State.Sync.Token };
        AutomationProperties.SetName(repo, "数据仓库");
        AutomationProperties.SetName(token, "GitHub Token");
        content.Children.Add(Ui.Field("数据仓库（用户名/仓库名）", repo));
        content.Children.Add(Ui.Field("GitHub Token", token));
        content.Children.Add(Ui.Text("只需授予该仓库的 Contents 读写权限。Token 仅保存在本机。", 12, "Sub"));
        var help = Ui.Small("创建 GitHub 授权  ↗", () => OpenUrl("https://github.com/settings/personal-access-tokens/new"));
        help.HorizontalAlignment = HorizontalAlignment.Left;
        content.Children.Add(Ui.Spaced(help, new Thickness(0, 12, 0, 24)));

        var status = Ui.Text("", 12, "Sub");
        var save = Ui.Button("保存设置", () => { }, true);
        var open = Ui.Button("打开云存档", () => { });
        var revert = Ui.Button("撤销修改", () =>
        {
            repo.Text = VM.State!.Sync.Repository;
            token.Password = VM.State.Sync.Token;
            repo.Focus();
        });
        content.Children.Add(Ui.Row(save, Ui.Spaced(open, new Thickness(8, 0, 8, 0)), revert));
        content.Children.Add(Ui.Spaced(status, new Thickness(0, 12, 0, 0)));

        SyncSettings Draft() => VM.State!.Sync with { Repository = repo.Text.Trim(), Token = token.Password.Trim() };
        void Validate()
        {
            var draft = Draft();
            var changed = draft.Repository != VM.State!.Sync.Repository || draft.Token != VM.State.Sync.Token;
            var incomplete = draft.Token.Length == 0 || draft.Repository.Length == 0;
            string? error = null;
            try { CloudSaveService.ValidateConfig(draft); }
            catch (InvalidOperationException ex) { error = UserMessages.For(ex); }
            // Saving an incomplete connection is allowed so credentials can be removed.
            save.IsEnabled = changed && (incomplete || error == null);
            open.IsEnabled = error == null;
            revert.IsEnabled = changed;
            status.Text = !incomplete && error != null ? error
                : changed ? "有未保存的修改" : incomplete ? "填写仓库和 Token 后即可打开云存档。" : "";
            status.SetResourceReference(TextBlock.ForegroundProperty, !incomplete && error != null ? "Danger" : "Sub");
        }
        void Save()
        {
            if (!save.IsEnabled) return;
            var draft = Draft();
            VM.Change(v => v with { Sync = draft with { Base = [] }, Preferences = v.Preferences with { AutoSync = false } }, "edit");
            Validate();
            status.Text = "连接设置已应用";
        }
        repo.TextChanged += (_, _) => Validate();
        token.PasswordChanged += (_, _) => Validate();
        save.Click += (_, _) => Save();
        open.Click += (_, _) => { Save(); dialog.Close(); ShowCloudSaves(); };
        dialog.Closed += (_, _) => token.Clear();
        Validate();
    }

    private void RenderDataSettings(StackPanel content)
    {
        var totals = Ui.Text("", 12, "Sub");
        totals.Loaded += (_, _) => totals.Text = $"{VM.State!.LiveBooks.Count()} 本记事本 · {VM.State.LiveNotes.Count()} 条记录";
        content.Children.Add(Ui.Text("数据管理", 22, null, true));
        content.Children.Add(Ui.Spaced(totals, new Thickness(0, 8, 0, 16)));
        void Option(string title, string hint, string button, Action action)
        {
            var row = new DockPanel();
            var control = Ui.Button(button, action);
            control.MinWidth = 88;
            control.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(control, button + title);
            DockPanel.SetDock(control, Dock.Right);
            row.Children.Add(control);
            var description = Ui.Stack(Ui.Text(title, 14, null, true), Ui.Spaced(Ui.Text(hint, 12, "Sub"), new Thickness(0, 4, 0, 0)));
            description.Margin = new Thickness(0, 0, 16, 0);
            row.Children.Add(description);
            content.Children.Add(new Border { Child = row, Padding = new Thickness(0, 20, 0, 20),
                BorderBrush = Ui.Resource("Line"), BorderThickness = new Thickness(0, 0, 0, 1) });
        }
        Option("本地存档", "含全部记事本、密码和历史记录。文件未加密，请妥善保管。", "导出", () => _ = ExportBackup());
        Option("文本集", "按记事本导出 ZIP，不含账号密码记录。", "导出", ExportAllMarkdown);
        Option("导入与恢复", "导入 Markdown、TXT，或用墨记存档替换本机数据。", "导入", () => _ = ImportFiles());
        Option("本地数据目录", VM.Store.DirectoryPath, "打开", () => Process.Start(new ProcessStartInfo("explorer.exe", VM.Store.DirectoryPath) { UseShellExecute = true }));
        content.Children.Add(Ui.Spaced(Ui.Text("清空回收站不会删除 GitHub 提交历史中的旧存档。", 12, "Sub"), new Thickness(0, 16, 0, 0)));
    }

    // The startup check, manual refresh and a reopened dialog share one result.
    private readonly UpdateService updater = new();
    private UpdateCheckResult? updateCheck;
    private string? downloadedUpdate, updateError;
    private bool checkingUpdate;
    private double? updateProgress;
    private event Action? UpdateChanged;

    private string UpdateStatus()
    {
        if (checkingUpdate) return "正在检查更新…";
        if (updateProgress is double fraction) return $"正在下载 {fraction:P0}";
        if (updateError != null) return updateError;
        if (updateCheck == null) return "软件更新";
        if (updateCheck.Published is not { } release) return "暂未找到适用于本机的正式版";
        if (downloadedUpdate != null) return $"v{release.Version} 已下载并通过校验";
        if (updateCheck.Available != null) return $"可更新至正式版 v{release.Version}";
        return release.Version == updateCheck.Current
            ? $"已是最新正式版 v{release.Version}"
            : $"最新正式版为 v{release.Version}，低于本机版本";
    }

    private void RenderAboutSettings(StackPanel content)
    {
        SettingsHeading(content, "关于墨记", $"当前版本  v{App.CurrentVersion}{(App.IsPreview ? " 预览版" : "")}  ·  Windows");
        var status = Ui.Text("", 15, null, true);
        status.Name = "UpdateStatus";
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var progress = new ProgressBar { Minimum = 0, Maximum = 1, Height = 4, Margin = new Thickness(0, 10, 0, 0) };
        var check = Ui.Button("检查更新", () => _ = CheckUpdates(true));
        var update = Ui.Button("下载更新", () => _ = DownloadOrInstallUpdate(), true);
        update.Name = "UpdateAction";
        update.Margin = new Thickness(8, 0, 0, 0);
        void Refresh()
        {
            status.Text = UpdateStatus();
            check.IsEnabled = !checkingUpdate && updateProgress == null;
            update.IsEnabled = check.IsEnabled && updateCheck?.Available != null;
            update.Visibility = updateCheck?.Available == null || checkingUpdate ? Visibility.Collapsed : Visibility.Visible;
            update.Content = downloadedUpdate == null ? "下载更新" : "重启并更新";
            progress.Visibility = updateProgress == null ? Visibility.Collapsed : Visibility.Visible;
            progress.Value = updateProgress ?? 0;
        }
        content.Loaded += (_, _) => { UpdateChanged += Refresh; Refresh(); };
        content.Unloaded += (_, _) => UpdateChanged -= Refresh;
        Refresh();
        content.Children.Add(status);
        content.Children.Add(progress);
        content.Children.Add(Ui.Spaced(Ui.Row(check, update), new Thickness(0, 14, 0, 0)));
        content.Children.Add(Ui.Spaced(Ui.Text("仅检查 GitHub 上的公开正式版。下载后，由你决定何时重启安装。", 12, "Sub"), new Thickness(0, 12, 0, 24)));
        var releases = Ui.Button("项目与下载  ↗", () => OpenUrl("https://github.com/piayboy894/moji-notes/releases"));
        var report = Ui.Button("反馈问题  ↗", () => OpenUrl("https://github.com/piayboy894/moji-notes/issues"));
        content.Children.Add(Ui.Row(releases, Ui.Spaced(report, new Thickness(8, 0, 0, 0))));
        content.Children.Add(Ui.Spaced(Ui.Text("当前发行版未附 Windows 发行者签名。SHA-256 用于验证下载完整性。", 12, "Sub"), new Thickness(0, 16, 0, 0)));
    }

    private async Task CheckUpdates(bool userInitiated)
    {
        if (checkingUpdate || updateProgress != null || (!userInitiated && updateCheck != null)) return;
        checkingUpdate = true;
        updateError = null;
        UpdateChanged?.Invoke();
        try
        {
            var arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";
            var result = await updater.InspectAsync(App.CurrentVersion, arch, App.IsPreview);
            if (result.Available != updateCheck?.Available || !File.Exists(downloadedUpdate)) downloadedUpdate = null;
            updateCheck = result;
            if (!userInitiated && result.Available is { } release)
                Toast($"墨记 v{release.Version} 已发布，可在「关于与更新」中更新");
        }
        catch (Exception error)
        {
            if (downloadedUpdate == null) updateCheck = null;
            updateError = UserMessages.For(error, "检查更新未完成，请稍后重试。");
        }
        finally { checkingUpdate = false; UpdateChanged?.Invoke(); }
    }

    private async Task DownloadOrInstallUpdate()
    {
        if (checkingUpdate || updateProgress != null || updateCheck?.Available is not { } release) return;
        if (downloadedUpdate != null && File.Exists(downloadedUpdate))
        {
            try { await VM.SaveAsync(); UpdateService.StartReplacement(downloadedUpdate, Environment.ProcessPath!); Close(); }
            catch (Exception error) { Toast("更新未能启动：" + UserMessages.For(error)); }
            return;
        }
        downloadedUpdate = updateError = null;
        updateProgress = 0;
        UpdateChanged?.Invoke();
        try
        {
            downloadedUpdate = await updater.DownloadAsync(release, Path.Combine(VM.Store.DirectoryPath, "updates"),
                new Progress<double>(fraction =>
                {
                    if (updateProgress == null) return;
                    updateProgress = Math.Clamp(fraction, 0, 1);
                    UpdateChanged?.Invoke();
                }));
        }
        catch (Exception error) { updateError = UserMessages.For(error, "下载未完成，请重试。"); }
        finally { updateProgress = null; UpdateChanged?.Invoke(); }
    }
}
