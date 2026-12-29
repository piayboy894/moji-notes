using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Moji.Core;

namespace Moji.App;

internal partial class NotebookOverviewView : Grid
{
    internal NotebookOverviewView() => InitializeComponent();
}

public partial class MainWindow
{
    private NotebookOverviewView? overviewRoot;
    private ListBox? overviewGrid => overviewRoot?.OverviewGrid;
    private bool inOverview, refreshingOverview;
    private readonly DispatcherTimer filterDelay = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private (long Epoch, string View, string Search, string Sort)? overviewLocation;
    private ListBox? ActiveRecordList => inOverview ? overviewGrid : noteList;

    private void RenderOverview()
    {
        UpdateWorkspaceChrome();
        editorRequest++;
        sharedEditor?.Deactivate();
        sharedEditor = null;
        ParkEditor();
        VM.SelectedId = "";
        recordContext = "";
        overviewRoot ??= CreateOverview();
        Body.Content = overviewRoot;
        RefreshOverview();
    }

    private NotebookOverviewView CreateOverview()
    {
        var view = new NotebookOverviewView();
        var grid = view.OverviewGrid;
        grid.ItemsSource = noteRows;
        view.OverviewSearch.ContextMenu = DesktopNativeUi.TextMenu(view.OverviewSearch);
        view.ClearSearch.Click += (_, _) => ClearOverviewSearch();
        view.OverviewSort.SelectionChanged += (_, _) =>
        {
            if (refreshingOverview) return;
            VM.Sort = view.OverviewSort.SelectedIndex switch { 1 => "created", 2 => "name", _ => "updated" };
            RefreshOverview();
        };
        // Avoid rescanning rich documents on every keystroke. Enter and Down
        // commit the current query immediately before acting on its results.
        filterDelay.Tick += (_, _) => { filterDelay.Stop(); if (inOverview) RefreshOverview(); };
        view.Unloaded += (_, _) => filterDelay.Stop();
        view.OverviewSearch.TextChanged += (_, _) =>
        {
            if (refreshingOverview || !inOverview) return;
            VM.Search = view.OverviewSearch.Text;
            view.ClearSearch.Visibility = VM.Search.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            filterDelay.Stop();
            if (string.IsNullOrWhiteSpace(VM.Search)) RefreshOverview();
            else
            {
                // Don't apply a click or batch action to the previous query.
                grid.IsHitTestVisible = view.SelectionTools.IsEnabled = view.EmptyAction.IsEnabled = false;
                filterDelay.Start();
            }
        };
        view.OverviewSearch.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Down) || Keyboard.Modifiers != ModifierKeys.None) return;
            e.Handled = true;
            if (filterDelay.IsEnabled) RefreshOverview();
            if (noteRows.Count == 0) return;
            var row = noteRows[0];
            if (e.Key == Key.Enter) OpenOverviewRecord(row.Note.Id);
            else
            {
                grid.SelectedItem = row;
                grid.ScrollIntoView(row);
                grid.UpdateLayout();
                (grid.ItemContainerGenerator.ContainerFromItem(row) as ListBoxItem)?.Focus();
            }
        };

        view.SelectRecords.Click += (_, _) =>
        {
            grid.SelectionMode = SelectionMode.Multiple;
            UpdateOverviewSelection();
            grid.Focus();
        };
        view.Cancel.Click += (_, _) => CancelOverviewSelection();
        view.SelectAll.Click += (_, _) =>
        {
            if (grid.SelectedItems.Count == grid.Items.Count) grid.UnselectAll();
            else grid.SelectAll();
        };
        view.Delete.Click += (_, _) => DeleteSelection();
        view.EmptyAction.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(VM.Search)) ClearOverviewSearch();
            else if (VM.View is "star" or "archive") Navigate("all");
            else if (CanCreateRecord) AddNote();
            else QuickCreate();
        };
        grid.AddHandler(Button.ClickEvent, new RoutedEventHandler((_, e) =>
        {
            if (e.OriginalSource is Button { Name: "OverviewPin", DataContext: NoteRow row })
            {
                e.Handled = true;
                ToggleRecordPin(row.Note.Id);
            }
        }));
        grid.SelectionChanged += (_, _) =>
        {
            if (!refreshingOverview && inOverview) UpdateOverviewSelection();
        };
        RectangleSelection.Attach(grid, fromEmptySpaceOnly: true);
        AttachRecordDrag(grid);
        grid.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (e.Handled || draggingRecords || Keyboard.Modifiers != ModifierKeys.None || grid.SelectionMode == SelectionMode.Multiple ||
                grid.SelectedItems.Count > 1 || FromButton(e.OriginalSource as DependencyObject)) return;
            if (RecordContainer(e.OriginalSource as DependencyObject)?.DataContext is NoteRow row)
            {
                e.Handled = true;
                OpenOverviewRecord(row.Note.Id);
            }
        };
        grid.PreviewMouseRightButtonDown += (_, e) =>
        {
            if (RecordContainer(e.OriginalSource as DependencyObject) is { IsSelected: false } item) grid.SelectedItem = item.DataContext;
        };
        grid.ContextMenu = new ContextMenu();
        grid.ContextMenuOpening += (_, _) => grid.ContextMenu = BuildListMenu();
        view.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || view.OverviewSort.IsDropDownOpen) return;
            if (grid.SelectedItems.Count > 0 || grid.SelectionMode == SelectionMode.Multiple) CancelOverviewSelection();
            else if (VM.Search.Length > 0) ClearOverviewSearch();
            else return;
            e.Handled = true;
        };
        grid.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && grid.SelectedItems.Count == 1 && grid.SelectedItem is NoteRow row)
            { e.Handled = true; OpenOverviewRecord(row.Note.Id); }
            else if (e.Key == Key.Delete && grid.SelectedItems.Count > 0) { e.Handled = true; DeleteSelection(); }
            else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; grid.SelectAll(); }
        };
        return view;
    }

    private void FocusOverviewSearch()
    {
        if (overviewRoot == null) return;
        overviewRoot.OverviewSearch.Focus();
        overviewRoot.OverviewSearch.SelectAll();
    }

    private void ClearOverviewSearch()
    {
        overviewRoot!.OverviewSearch.Clear();
        FocusOverviewSearch();
    }

    private void CancelOverviewSelection()
    {
        overviewGrid!.UnselectAll();
        overviewGrid.SelectionMode = SelectionMode.Extended;
        UpdateOverviewSelection();
        overviewGrid.Focus();
    }

    private void UpdateOverviewSelection()
    {
        var view = overviewRoot!;
        var grid = view.OverviewGrid;
        var count = grid.SelectedItems.Count;
        var selecting = grid.SelectionMode == SelectionMode.Multiple || count > 0;
        view.ResultCount.Text = count > 0 ? $"已选 {count} 条" : $"{grid.Items.Count} 条记录";
        view.SelectionTools.Visibility = selecting ? Visibility.Visible : Visibility.Collapsed;
        view.BrowseTools.Visibility = selecting ? Visibility.Collapsed : Visibility.Visible;
        view.Delete.IsEnabled = count > 0;
        view.SelectAll.Content = count == grid.Items.Count ? "取消全选" : "全选";
        view.SelectRecords.IsEnabled = grid.Items.Count > 0;
    }

    private void RefreshOverview()
    {
        if (overviewRoot is not { } view || refreshingOverview || !inOverview) return;
        filterDelay.Stop();
        var grid = view.OverviewGrid;
        var location = (VM.WorkspaceEpoch, VM.View, VM.Search, VM.Sort);
        var changed = overviewLocation != location;
        refreshingOverview = true;
        try
        {
            if (changed) grid.SelectionMode = SelectionMode.Extended;
            var selected = changed ? [] : grid.SelectedItems.Cast<NoteRow>().Select(r => r.Note.Id).ToHashSet();
            var notes = VM.Filtered().ToList();
            PopulateRows(notes);
            if (selected.Count > 0)
                foreach (var row in noteRows.Where(r => selected.Contains(r.Note.Id))) grid.SelectedItems.Add(row);
            if (view.OverviewSearch.Text != VM.Search) view.OverviewSearch.Text = VM.Search;
            view.ClearSearch.Visibility = VM.Search.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            view.OverviewSort.SelectedIndex = VM.Sort switch { "created" => 1, "name" => 2, _ => 0 };
            if (changed) EntryDescendant<ScrollViewer>(grid)?.ScrollToTop();
            overviewLocation = location;
            if (notes.Count == 0) grid.SelectionMode = SelectionMode.Extended;
            UpdateOverviewSelection();
            view.Empty.Visibility = notes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (notes.Count == 0) ShowOverviewHint(view);
        }
        finally
        {
            grid.IsHitTestVisible = view.SelectionTools.IsEnabled = view.EmptyAction.IsEnabled = true;
            refreshingOverview = false;
        }
    }

    private void ShowOverviewHint(NotebookOverviewView view)
    {
        var book = VM.State!.LiveBooks.FirstOrDefault(b => b.Id == VM.View);
        (view.EmptyIcon.Kind, view.EmptyTitle.Text, view.EmptyHint.Text, view.EmptyAction.Content) =
            !string.IsNullOrWhiteSpace(VM.Search) ? ("Search", "没有找到相关记录", "试试其他关键词，或清除搜索查看全部记录。", "清除搜索") :
            VM.View switch
            {
                "star" => ("Star", "还没有收藏", "打开记录，点亮星标后就能在这里找到它。", "查看全部记录"),
                "archive" => ("Archive", "还没有归档记录", "将暂时不用的记录归档，随时可以在这里找回。", "查看全部记录"),
                "all" when !VM.State.LiveBooks.Any() => ("Book", "还没有记事本", "先创建一本记事本，就可以开始记录了。", "新建记事本"),
                _ => (book == null ? "Document" : NativeIcon.ForNotebook(book), "还没有记录", book?.Mode switch
                {
                    NoteMode.Prompt => "写下第一条提示词，把经常替换的文字转为变量。",
                    NoteMode.Password => "添加账号后，可以在这里查看和复制登录信息。",
                    _ => "写下第一条笔记，以后从卡片继续编辑。"
                }, "新建记录")
            };
    }

    internal void OpenOverviewRecord(string id)
    {
        if (VM.State?.LiveNotes.Any(n => n.Id == id) != true) return;
        BeginOverviewEntry(id);
    }

    internal void ReturnToOverview()
    {
        CancelOverviewEntry();
        ExitFocus();
        if (selectingRecords) SetRecordSelection(false);
        inOverview = true;
        VM.SelectedId = "";
        RenderOverview();
        Reveal(overviewRoot!, x: -12);
    }

    private Button OverviewBackButton(TextBlock label)
    {
        var button = Ui.Button("", ReturnToOverview, tip: "返回卡片网格");
        button.Name = "BackToOverview";
        button.Background = Brushes.Transparent;
        button.BorderThickness = new Thickness(0);
        button.Padding = new Thickness(4, 4, 8, 4);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        var path = new DockPanel();
        path.Children.Add(new NativeIcon { Kind = "ChevronLeft", Width = 16, Height = 16, Foreground = Ui.Resource("Sub"), Margin = new Thickness(0, 0, 8, 0) });
        path.Children.Add(label);
        button.Content = path;
        AutomationProperties.SetName(button, "返回卡片网格");
        return button;
    }
}
