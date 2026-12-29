using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Moji.Core;

namespace Moji.App;
public partial class MainWindow
{
    private void ShowCloudSaves()
    {
        if (VM.State != null) BuildCloudSavesWindow().ShowDialog();
    }

    internal Window BuildCloudSavesWindow()
    {
        var panel = new DockPanel { Margin = new Thickness(24) };
        var window = Ui.Dialog(this, "云存档", panel, 848, Math.Min(640, SystemParameters.WorkArea.Height - 48));
        SaveCatalog? catalog = null;
        SaveEntry? selected = null;
        var busy = false;
        var configured = true;
        try { CloudSaveService.ValidateConfig(VM.State!.Sync); }
        catch (InvalidOperationException) { configured = false; }

        string LocalTotals() => $"本机共有 {VM.State!.LiveBooks.Count()} 本记事本，{VM.State.LiveNotes.Count()} 条记录";
        var totals = Ui.Text(LocalTotals(), 12, "Sub");
        var title = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        var settings = Ui.Button("连接设置", () => { window.Close(); SettingsDialog("sync"); });
        var refresh = Ui.Button("刷新列表", () => { });
        var create = Ui.Button("新建存档", () => { }, true);
        var actions = Ui.Row(settings, Ui.Spaced(refresh, new Thickness(8, 0, 8, 0)), create);
        actions.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(actions, Dock.Right);
        title.Children.Add(actions);
        title.Children.Add(Ui.Stack(Ui.Text("云存档", 22, null, true), Ui.Spaced(totals, new Thickness(0, 8, 0, 0))));
        DockPanel.SetDock(title, Dock.Top);
        panel.Children.Add(title);

        var status = Ui.Text("", 12, "Sub");
        var footer = new DockPanel { Margin = new Thickness(0, 20, 0, 0) };
        var overwrite = Ui.Button("覆盖存档", () => { });
        var read = Ui.Button("读取存档", () => { });
        var delete = Ui.Button("删除存档", () => { });
        delete.Style = (Style)FindResource("QuietDangerButton");
        var selectionActions = Ui.Row(delete, Ui.Spaced(overwrite, new Thickness(8, 0, 8, 0)), read);
        DockPanel.SetDock(selectionActions, Dock.Right);
        footer.Children.Add(selectionActions);
        footer.Children.Add(Ui.Spaced(status, new Thickness(0, 0, 16, 0)));
        DockPanel.SetDock(footer, Dock.Bottom);
        panel.Children.Add(footer);

        var grid = new Grid();
        var list = new ListBox { Margin = new Thickness(-4, 0, -4, 0) };
        System.Windows.Automation.AutomationProperties.SetName(list, "云存档列表");
        grid.Children.Add(list);
        var caption = Ui.Text("", 18, null, true);
        var hint = Ui.Text("", 14, "Sub");
        caption.TextAlignment = hint.TextAlignment = TextAlignment.Center;
        var empty = Ui.Stack(caption, Ui.Spaced(hint, new Thickness(0, 8, 0, 0)));
        empty.VerticalAlignment = VerticalAlignment.Center;
        empty.IsHitTestVisible = false;
        grid.Children.Add(empty);
        panel.Children.Add(grid);

        void Enable()
        {
            create.IsEnabled = catalog != null && !busy;
            overwrite.IsEnabled = read.IsEnabled = delete.IsEnabled = selected != null && !busy;
            refresh.IsEnabled = configured && !busy;
            settings.IsEnabled = list.IsEnabled = !busy;
            empty.Visibility = !busy && list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void Render(string? keep = null)
        {
            list.Items.Clear();
            selected = null;
            foreach (var entry in catalog?.Entries ?? [])
            {
                var row = new DockPanel();
                var at = new TextBlock
                {
                    Text = entry.SavedAt > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(entry.SavedAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm") : "旧版单文件存档",
                    FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0)
                };
                DockPanel.SetDock(at, Dock.Right);
                row.Children.Add(at);
                var name = new TextBlock { Text = entry.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = entry.Name };
                var details = new TextBlock { Text = $"{entry.BookCount} 本记事本 · {entry.NoteCount} 条记录 · {entry.Platform}", FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };
                row.Children.Add(Ui.Stack(name, details));
                var item = new ListBoxItem { Content = row, Tag = entry };
                list.Items.Add(item);
                if (entry.Id == keep) list.SelectedItem = item;
            }
            if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            caption.Text = !configured ? "尚未连接私有仓库" : catalog == null ? "读取云存档列表" : "还没有云存档";
            hint.Text = !configured ? "在「连接设置」中填写仓库和 GitHub Token。"
                : catalog == null ? "点击「刷新列表」查看存档，不会更改本机内容。" : "点击「新建存档」保存本机的全部记事本。";
            Enable();
        }

        async Task Run(string message, Func<Task> action)
        {
            if (busy) return;
            busy = true;
            status.Foreground = Ui.Resource("Sub");
            status.Text = message;
            Enable();
            try { await action(); }
            catch (Exception error)
            {
                status.Text = UserMessages.For(error);
                status.Foreground = Ui.Resource("Danger");
            }
            finally { busy = false; Enable(); }
        }

        string? AskName(SaveEntry? previous)
        {
            var input = Ui.Input(previous?.Name ?? "存档 " + DateTime.Now.ToString("MM-dd HH:mm"));
            input.MaxLength = 60;
            input.IsReadOnly = previous?.Legacy == true;
            var notice = previous == null ? "将本机全部记事本和记录保存到私有仓库。"
                : $"本机数据将替换云端的「{previous.Name}」，不会合并。";
            var form = Ui.Stack(Ui.Field("存档名称", input), Ui.Text(notice, 14, "Sub"));
            form.Margin = new Thickness(24);
            var dialog = Ui.Dialog(window, previous == null ? "新建存档" : "覆盖存档", form, 480);
            var submit = Ui.Button(previous == null ? "创建" : "确认覆盖", () => dialog.DialogResult = true, true);
            input.TextChanged += (_, _) => submit.IsEnabled = !string.IsNullOrWhiteSpace(input.Text);
            form.Children.Add(DialogActions(dialog, submit, danger: previous != null));
            if (previous == null) dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
            return dialog.ShowDialog() == true ? input.Text.Trim() : null;
        }

        list.SelectionChanged += (_, _) => { selected = (list.SelectedItem as ListBoxItem)?.Tag as SaveEntry; Enable(); };
        refresh.Click += async (_, _) => await Run("正在读取列表…", async () =>
        {
            catalog = await VM.ListCloudSavesAsync();
            Render(selected?.Id);
            status.Text = $"已刷新，共 {catalog.Entries.Count} 份存档";
        });
        create.Click += async (_, _) =>
        {
            var name = AskName(null);
            if (name == null) return;
            await Run("正在新建存档…", async () =>
            {
                var previousIds = catalog!.Entries.Select(entry => entry.Id).ToHashSet();
                catalog = await VM.WriteCloudSaveAsync(catalog, name);
                Render(catalog.Entries.FirstOrDefault(entry => !previousIds.Contains(entry.Id))?.Id);
                status.Text = "存档已新建";
            });
        };
        overwrite.Click += async (_, _) =>
        {
            var target = selected;
            if (target == null || AskName(target) is not { } name) return;
            await Run("正在覆盖存档…", async () =>
            {
                catalog = await VM.WriteCloudSaveAsync(catalog!, name, target);
                Render(target.Id);
                status.Text = "存档已覆盖";
            });
        };
        read.Click += async (_, _) =>
        {
            var target = selected;
            if (target == null || !Confirm($"读取「{target.Name}」？",
                $"将用存档中的 {target.BookCount} 本记事本和 {target.NoteCount} 条记录替换本机全部记事本和记录，不会合并。", "替换本机记录", true)) return;
            await Run("正在读取存档…", async () =>
            {
                await VM.ReadCloudSaveAsync(catalog!, target);
                totals.Text = LocalTotals();
                status.Text = "已用云存档替换本机记录";
            });
        };
        delete.Click += async (_, _) =>
        {
            var target = selected;
            if (target == null || !Confirm($"删除「{target.Name}」？", "只删除这份云存档，本机记录保持不变。", "删除存档", true)) return;
            await Run("正在删除存档…", async () =>
            {
                catalog = await VM.DeleteCloudSaveAsync(catalog!, target);
                Render();
                status.Text = "存档已删除";
            });
        };
        window.Closing += (_, e) => { if (busy && VM.IsUnlocked) e.Cancel = true; };
        Render();
        return window;
    }
}
