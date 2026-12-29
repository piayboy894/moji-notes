using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Moji.Core;

namespace Moji.App;
public partial class MainWindow
{
    internal static string KeyChord(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var name = key is >= Key.A and <= Key.Z or >= Key.F1 and <= Key.F12 ? key.ToString() : key is >= Key.D0 and <= Key.D9 ? ((int)key - (int)Key.D0).ToString() : "";
        if (name.Length == 0 || Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) return "";
        var mods = Keyboard.Modifiers;
        return (mods.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (mods.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + (mods.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + name;
    }

    private void RenderShortcuts(StackPanel panel, Window owner)
    {
        var buttons = new Dictionary<string, Button>();
        var reset = Ui.Small("恢复默认", () => { });
        reset.Click += (_, _) =>
        {
            if (!Confirm("恢复所有默认快捷键？", "你设置的快捷键将被替换。", "恢复默认", true)) return;
            VM.Change(w => w with { Preferences = w.Preferences with { Shortcuts = [] } }, "edit");
            Refresh();
        };
        void Refresh()
        {
            var preferences = VM.State!.Preferences;
            foreach (var action in Shortcuts.Actions)
            {
                var binding = Shortcuts.Binding(preferences, action.Id);
                var button = buttons[action.Id];
                button.Content = binding.Length == 0 ? "未设置" : binding;
                AutomationProperties.SetName(button, $"{action.Label}，{button.Content}");
            }
            reset.IsEnabled = Shortcuts.Actions.Any(a => Shortcuts.Binding(preferences, a.Id) != a.Default);
        }

        var title = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        DockPanel.SetDock(reset, Dock.Right);
        title.Children.Add(reset);
        title.Children.Add(Ui.Text("快捷键", 22, null, true));
        panel.Children.Add(title);
        foreach (var action in Shortcuts.Actions)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var button = Ui.Button("", () => EditShortcut(owner, action.Id, action.Label, action.Default, Refresh));
            button.MinWidth = 152;
            button.Padding = new Thickness(12, 8, 12, 8);
            buttons[action.Id] = button;
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            row.Children.Add(Ui.Text(action.Label, 14));
            panel.Children.Add(row);
        }
        Refresh();
    }

    private void EditShortcut(Window owner, string action, string label, string defaultBinding, Action refresh)
    {
        var current = Shortcuts.Binding(VM.State!.Preferences, action);
        var field = Ui.Input(current, "按下新的组合键");
        field.IsReadOnly = true;
        AutomationProperties.SetName(field, "新的组合键");
        var status = Ui.Text("", 12, "Sub");
        var panel = Ui.Stack(Ui.Text(label, 18, null, true),
            Ui.Spaced(field, new Thickness(0, 16, 0, 8)), status);
        panel.Margin = new Thickness(24);
        var dialog = Ui.Dialog(owner, "编辑快捷键", panel, 480);
        var save = Ui.Button("保存", () =>
        {
            var binding = field.Text;
            if (Shortcuts.Error(VM.State!.Preferences, action, binding) != null) return;
            VM.Change(w => w with { Preferences = w.Preferences with { Shortcuts = new(w.Preferences.Shortcuts) { [action] = binding } } }, "edit");
            refresh();
            dialog.DialogResult = true;
        }, true);
        void Preview(string chord, string? error = null)
        {
            field.Text = chord;
            error ??= Shortcuts.Error(VM.State!.Preferences, action, chord);
            status.Text = error ?? (chord == current ? "按下 Ctrl 或 Alt 组合键，或使用 F1–F12。" : chord == "" ? "保存后将停用此快捷键。" : "按 Enter 保存，Esc 取消。");
            status.SetResourceReference(TextBlock.ForegroundProperty, error == null ? "Sub" : "Danger");
            save.IsEnabled = error == null && chord != current;
        }
        field.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Tab or Key.Enter or Key.Escape) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt) return;
            var chord = KeyChord(e);
            if (chord.Length == 0) Preview("", "请使用 Ctrl 或 Alt 组合键，或 F1–F12。");
            else Preview(chord);
        };
        var clear = Ui.Small("清除", () => { Preview(""); field.Focus(); });
        var reset = Ui.Small("恢复默认", () => { Preview(defaultBinding); field.Focus(); });
        panel.Children.Add(DialogActions(dialog, save, leading: Ui.Row(clear, Ui.Spaced(reset, new Thickness(8, 0, 0, 0)))));
        Preview(current);
        dialog.Loaded += (_, _) => field.Focus();
        dialog.ShowDialog();
    }
}
