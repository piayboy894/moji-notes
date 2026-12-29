using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Moji.Core;

namespace Moji.App;

public partial class MainWindow
{
    private FullScreenWindow? fullScreen;

    private void EditorAction(string action)
    {
        switch (action)
        {
            case "retry": if (CurrentNote() is { } retry) RenderEditor(retry); break;
            case "new": AddNote(); break;
            case "cloud": ShowCloudSaves(); break;
            case "search": FocusGlobalSearch(); break;
            case "save": _ = SaveWithFeedback(CurrentNote()?.Id); break;
            case "toggleFocus": ToggleFocus(); break;
            case "exitFocus": ExitFocus(); break;
            case "recordMenu": ShowFocusMenu(); break;
            case "image-error": Toast("图片无法插入，请换一张图片重试"); break;
        }
    }

    private void ToggleFocus()
    {
        if (fullScreen != null) { ExitFocus(); return; }
        if (inOverview || VM.View is "home" or "trash" || recordListPane == null || Body.Content != workspaceRoot ||
            CurrentNote() is not { DeletedAt: null, PurgedAt: null } note || note.Id != renderedId) return;

        // Only hide the native exit button when its replacement is available.
        var credential = VM.State!.Notebooks.First(b => b.Id == note.NotebookId).Mode == NoteMode.Password;
        CancelOverviewEntry(revealEditor: true);
        if (!credential && (sharedEditor == null || sharedEditor.Parent != recordBody ||
            !sharedEditor.IsCurrent(note) || !sharedEditor.Browser.IsVisible))
        {
            Toast("正文尚未就绪，请稍后重试");
            return;
        }

        CloseGlobalSearch();
        fullScreen = FullScreenWindow.Enter(this);
        if (fullScreen == null) { Toast("暂时无法进入全屏"); return; }
        SetFocusLayout(true);
        sharedEditor?.Browser.Focus();
    }

    private void ExitFocus()
    {
        if (fullScreen is not { } previous) return;
        fullScreen = null;
        SetFocusLayout(false);
        previous.Restore();
    }

    private void SetFocusLayout(bool enabled)
    {
        UpdateWorkspaceChrome();
        sharedEditor?.SetFocusMode(enabled);
    }

    private void ToggleCurrentFavorite()
    {
        if (CurrentNote() is not { } note) return;
        VM.EditNote(note.Id, n => n with { Favorite = !n.Favorite });
        UpdateFavoriteButton(CurrentNote()!.Favorite);
        if (VM.View == "star" && !CurrentNote()!.Favorite) RefreshNoteList();
    }

    private void ShowFocusMenu()
    {
        if (fullScreen == null || sharedEditor == null || CurrentNote() is not { } note || recordContext != note.Id) return;
        var menu = NoteMenu(note.Id);
        var notebook = new MenuItem { Header = "记事本" };
        notebook.Items.Add(MenuItem("返回卡片网格", ReturnToOverview));
        if (CanCreateRecord) notebook.Items.Add(MenuItem("新建记录", AddNote));
        notebook.Items.Add(MenuItem("导入文件", () => _ = ImportFiles()));
        notebook.Items.Add(MenuItem("通用设置", () => SettingsDialog()));
        menu.Items.Insert(0, MenuItem("编辑记录标题", () => EditFocusTitle(note)));
        menu.Items.Insert(1, MenuItem(note.Favorite ? "取消收藏" : "收藏记录", ToggleCurrentFavorite));
        menu.Items.Insert(2, MenuItem("版本历史", () => HistoryDialog(note.Id)));
        menu.Items.Insert(3, notebook);
        menu.Items.Insert(4, new Separator());
        menu.PlacementTarget = sharedEditor.Browser;
        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    private void EditFocusTitle(Note note)
    {
        var epoch = VM.WorkspaceEpoch;
        var input = Ui.Input(note.Title, "记录标题");
        var content = Ui.Stack(input);
        content.Margin = new Thickness(24);
        var dialog = Ui.Dialog(this, "编辑记录标题", content, 480);
        var cancel = Ui.Button("取消", () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        var save = Ui.Button("保存", () => dialog.DialogResult = true, true);
        save.IsDefault = true;
        var actions = Ui.Row(cancel, Ui.Spaced(save, new Thickness(10, 0, 0, 0)));
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        content.Children.Add(Ui.Spaced(actions, new Thickness(0, 16, 0, 0)));
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        if (dialog.ShowDialog() == true && epoch == VM.WorkspaceEpoch && recordContext == note.Id)
            recordTitle!.Text = input.Text.Replace("\r", "").Replace("\n", "");
    }
}
