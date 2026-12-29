using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Moji.Core;

namespace Moji.App;

public partial class MainWindow
{
    // User choices survive navigation and full screen. A narrow window initially
    // prioritizes the document until the user explicitly opens the sidebar.
    private bool? sidebarChoice;
    private bool recordsHidden;
    private bool IsDetail => VM.View is not ("home" or "trash") && !inOverview;
    private bool ShowSidebar => sidebarChoice ?? (ActualWidth >= 1120 || !IsDetail);

    private void InitializeChrome()
    {
        recordBook = Ui.Text("", 16, null, true);
        recordBook.TextWrapping = TextWrapping.NoWrap;
        recordBook.TextTrimming = TextTrimming.CharacterEllipsis;
        RecordPath.Content = OverviewBackButton(recordBook);
        DocumentHeading.SizeChanged += (_, _) => UpdateSaveLabel();
        SizeChanged += (_, e) =>
        {
            if (sidebarChoice == null && (e.PreviousSize.Width >= 1120) != (e.NewSize.Width >= 1120))
                UpdateWorkspaceChrome();
        };
        if (SystemParameters.WorkArea is { Width: > 0, Height: > 0 } area)
        {
            Width = Math.Min(Width, area.Width);
            Height = Math.Min(Height, area.Height);
        }
    }

    private void UpdateWorkspaceChrome()
    {
        var normal = fullScreen == null;
        var detail = IsDetail;
        var sidebar = ShowSidebar || restoreCompactSidebar;
        var records = !recordsHidden || selectingRecords;
        NotebookSidebar.Visibility = normal && sidebar ? Visibility.Visible : Visibility.Collapsed;
        ToggleSidebar.Visibility = SectionHeading.Visibility = normal ? Visibility.Visible : Visibility.Collapsed;
        // Password records have no WebView toolbar. Keep their native exit control.
        var nativeFocus = !normal && DocumentTitle.Content is TextBox title && title != recordTitle;
        AppHeader.Visibility = normal || nativeFocus ? Visibility.Visible : Visibility.Collapsed;
        // Match the body columns without inserting a header above the note.
        // When the list is closed, move its controls to the far right so the
        // title stays aligned with the first character, even with both panes shut.
        var trailing = detail && !records;
        Grid.SetColumn(ToggleSidebar, sidebar ? 0 : 1);
        ToggleSidebar.HorizontalAlignment = sidebar || trailing ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        Grid.SetColumn(SectionHeading, trailing ? 1 : 0);
        Grid.SetColumn(DocumentHeading, trailing ? 0 : 1);
        AppHeader.ColumnDefinitions[trailing ? 1 : 0].Width = detail ? new GridLength(normal ? RecordPaneWidth : 0) : new GridLength(1, GridUnitType.Star);
        AppHeader.ColumnDefinitions[trailing ? 0 : 1].Width = detail ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        SectionTools.Margin = new Thickness(!sidebar && !trailing ? 46 : detail ? 10 : 16, 0, !sidebar && trailing ? 48 : 10, 0);
        SectionHeading.SetResourceReference(Border.BackgroundProperty, detail ? records ? "Bg" : "Panel" : "Clear");
        DocumentHeading.SetResourceReference(Panel.BackgroundProperty, detail ? "Panel" : "Clear");
        CompactSearch.Visibility = sidebar ? Visibility.Collapsed : Visibility.Visible;
        ToggleRecords.Visibility = RecordPath.Visibility = detail ? Visibility.Visible : Visibility.Collapsed;
        PageHeading.Visibility = detail ? Visibility.Collapsed : Visibility.Visible;
        var count = VM.View == "home" ? VM.State?.LiveBooks.Count() ?? 0 : 0;
        ShelfCount.Text = count == 0 ? "" : $"{count} 本";
        if (count > 0) PageTitle.Text = "我的记事本";
        NewRecordButton.Visibility = !detail && (CanCreateRecord || count > 0) ? Visibility.Visible : Visibility.Collapsed;
        DetailCreate.Visibility = CanCreateRecord && detail ? Visibility.Visible : Visibility.Collapsed;
        if (recordListPane != null) recordListPane.Visibility = normal && records ? Visibility.Visible : Visibility.Collapsed;
        if (!detail) SetDocumentHeading();
        UpdateSaveLabel();
        if (detail)
        {
            var bookId = CurrentNote()?.NotebookId;
            if (VM.State?.LiveBooks.FirstOrDefault(b => b.Id == bookId) is { } currentBook)
                UpdateBookPath(currentBook);
            else recordBook!.Text = ViewTitle();
        }
        DescribeToggle(ToggleSidebar, sidebar ? "收起侧栏" : "展开侧栏", !sidebar);
        DescribeToggle(ToggleRecords, records ? "收起记录列表" : "展开记录列表", !records);
    }

    private void SetDocumentHeading(TextBox? title = null, StackPanel? actions = null)
    {
        // Keep reusable inputs alive across record switches. The overview has
        // neither a mounted title nor actions which could edit the previous note.
        DocumentTitle.Content = title;
        DocumentActions.Content = actions;
        UpdateSaveLabel();
    }

    private void UpdateSaveLabel()
    {
        // Leave room for the title on very narrow canvases. Errors always show a retry label.
        var compact = IsDetail && DocumentHeading.ActualWidth < 540;
        SaveText.Visibility = compact && VM.SaveStatus != "保存失败" ? Visibility.Collapsed : Visibility.Visible;
        SaveIndicator.MinWidth = compact ? 34 : 78;
        if (convertVariable != null) convertVariable.Content = DocumentHeading.ActualWidth < 640 ? "变量" : "转化为变量";
    }

    private static void DescribeToggle(Button button, string label, bool highlighted)
    {
        button.ToolTip = label;
        AutomationProperties.SetName(button, label);
        button.SetResourceReference(Control.BackgroundProperty, highlighted ? "AccentLight" : "Clear");
    }

    private void UpdateShortcutHints()
    {
        var preferences = VM.State!.Preferences;
        string Label(string text, string id) => Shortcuts.Binding(preferences, id) is { Length: > 0 } key ? $"{text}  {key}" : text;
        SearchKeys.Text = Shortcuts.Binding(preferences, "search");
        UpdateSearchHint();
        CompactSearch.ToolTip = Label("全局搜索", "search");
        SyncButton.ToolTip = Label("云存档", "cloud");
        DetailCreate.ToolTip = NewRecordButton.ToolTip = Label("新建记录", "new");
    }

    // Set the final column geometry once. Animating widths would reflow the
    // document and reposition the native WebView on every rendered frame.
    private void Reveal(UIElement surface, double x = 0, double y = 0)
    {
        if (!(RecordMotionOverride ?? SystemParameters.ClientAreaAnimation) || SystemParameters.HighContrast) return;
        var shift = new TranslateTransform();
        surface.RenderTransform = shift;
        static DoubleAnimation Enter(double from, double to) => new(from, to, TimeSpan.FromMilliseconds(155))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        if (x != 0) shift.BeginAnimation(TranslateTransform.XProperty, Enter(x, 0));
        if (y != 0) shift.BeginAnimation(TranslateTransform.YProperty, Enter(y, 0));
        surface.BeginAnimation(UIElement.OpacityProperty, Enter(.65, 1));
    }

    private static void FinishReveal(UIElement surface)
    {
        surface.BeginAnimation(UIElement.OpacityProperty, null);
        surface.RenderTransform = Transform.Identity;
    }

    private void ToggleSidebarClick(object sender, RoutedEventArgs e)
    {
        CloseGlobalSearch();
        sidebarChoice = !ShowSidebar;
        UpdateWorkspaceChrome();
        if (ShowSidebar) Reveal(NotebookSidebar.Child, x: -10);
        else Reveal(SectionTools, x: 8);
    }

    private void ToggleRecordsClick(object sender, RoutedEventArgs e)
    {
        if (selectingRecords) SetRecordSelection(false);
        recordsHidden = !recordsHidden;
        UpdateWorkspaceChrome();
        if (!recordsHidden && recordListPane != null)
        {
            Reveal(recordListPane, x: -10);
            _ = RevealSelectedRecord();
        }
        Reveal(SectionTools, x: recordsHidden ? -8 : 8);
    }

    private void CompactSearchClick(object sender, RoutedEventArgs e) => FocusGlobalSearch();

    private void UpdateSaveIndicator()
    {
        string status = VM.SaveStatus;
        bool failed = status == "保存失败";
        UpdateSaveLabel();
        SaveText.Text = failed ? "保存失败，重试" : status;
        SaveText.SetResourceReference(TextBlock.ForegroundProperty, failed ? "Danger" : "Sub");
        SaveGlyph.Kind = failed ? "Restore" : status == "已保存" ? "Check" : "More";
        SaveGlyph.SetResourceReference(NativeIcon.ForegroundProperty, failed ? "Danger" : status == "已保存" ? "Success" : "Sub");
        SaveIndicator.ToolTip = failed ? "重试保存到本机" : $"{status} · 立即保存到本机";
        AutomationProperties.SetName(SaveIndicator, failed ? SaveText.Text : (string)SaveIndicator.ToolTip);
    }

    private void SaveClick(object sender, RoutedEventArgs e) => _ = SaveWithFeedback();

    private async Task SaveWithFeedback(string? versionId = null)
    {
        var epoch = VM.WorkspaceEpoch;
        try
        {
            if (versionId != null) VM.Checkpoint(versionId);
            await VM.SaveAsync();
            if (epoch == VM.WorkspaceEpoch && VM.SaveStatus == "已保存")
                Toast(versionId == null ? "已保存到本机" : "当前版本已保存");
        }
        catch (Exception error)
        {
            AppDiagnostics.Write("manual-save", error.GetType().Name);
            if (epoch == VM.WorkspaceEpoch) Toast("未能完成保存，请重试");
        }
    }

    private void FocusRecordBody()
    {
        if (sharedEditor?.Browser is { IsVisible: true } browser) browser.Focus();
        else titleBox?.Focus();
    }
}
