using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Documents;
using Moji.Core;
using Microsoft.Win32;

namespace Moji.App;
public partial class MainWindow : Window
{
    public WorkspaceViewModel VM { get; }
    private readonly DispatcherTimer toastTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly DispatcherTimer sessionTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool closing, closePending, loadingEditor;
    private ListBox? noteList;
    private readonly Dictionary<string,TextBlock> notebookCounts=[];
    private readonly ObservableCollection<NoteRow> noteRows = [];
    private ContentControl? editorHost;
    private SharedEditorView? sharedEditor;
    private SharedEditorView? cachedEditor;
    private Task editorRelease=Task.CompletedTask;
    private long backgroundAt;
    private bool editorWasMinimized;
    private int editorRequest;
    private TextBox? titleBox;
    private string renderedId = "";
    private string editingCredentialId = "";
    private string clipboardSecret = "";
    private long clipboardAt;
    public MainWindow(WorkspaceViewModel? viewModel = null, bool smoke = false)
    {
        InitializeComponent(); WindowCaption.Attach(this); VM = viewModel ?? new(); InitializeChrome(); VM.DataChanged += DataChanged; VM.Notice += Toast;GlobalSearchInput.ContextMenu=DesktopNativeUi.TextMenu(GlobalSearchInput);
        VM.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(VM.SaveStatus)) UpdateSaveIndicator(); };
        TrashNav.ContextMenu=BuildTrashNavigationMenu();TrashNav.ContextMenuOpening+=(_,_)=>TrashNav.ContextMenu=BuildTrashNavigationMenu();
        Microsoft.Win32.SystemEvents.UserPreferenceChanged+=SystemThemeChanged;
        ToastPopup.PlacementTarget=Root;ToastPopup.CustomPopupPlacementCallback=(popup,target,offset)=>[new CustomPopupPlacement(new Point((target.Width-popup.Width)/2,Math.Max(0,target.Height-popup.Height-(editorExpanded && ToastPopup.PlacementTarget == Root ? 80 : 24))),PopupPrimaryAxis.Vertical)];
        toastTimer.Tick += (_, _) => { ToastPopup.IsOpen=false; toastTimer.Stop(); };
        sessionTimer.Tick += (_, _) => SessionTick(); sessionTimer.Start();
        PreviewKeyDown += KeyDownHandler; Closing += ClosingHandler;
        Root.SizeChanged += (_,_) => { AbortNotebookDrag();CancelOverviewEntry(revealEditor: true); };
        Body.SizeChanged += (_,_) => CancelOverviewEntry(revealEditor:true);
        Deactivated += (_,_) => { AbortNotebookDrag();backgroundAt=System.Diagnostics.Stopwatch.GetTimestamp(); };
        StateChanged += (_,_) => { if(WindowState==WindowState.Minimized)editorWasMinimized=true; };
        Activated += async (_,_) => {
            if(cachedEditor==null||VM.State==null||(!editorWasMinimized&&(backgroundAt==0||System.Diagnostics.Stopwatch.GetElapsedTime(backgroundAt)<TimeSpan.FromSeconds(30))))return;
            editorWasMinimized=false;backgroundAt=0;
            try{await cachedEditor.ResumeAsync();}catch(Exception error){AppDiagnostics.Write("foreground-editor",error.GetType().Name);}
        };
        Closed += (_,_) => { CancelOverviewEntry();AbortNotebookDrag(); Microsoft.Win32.SystemEvents.UserPreferenceChanged-=SystemThemeChanged;ClearSecretClipboard();ToastPopup.IsOpen=false;CloseGlobalSearch(); sessionTimer.Stop(); toastTimer.Stop(); cachedEditor?.Dispose();VM.Dispose(); };
        VM.FlushEditor=async()=>{if(cachedEditor!=null)await cachedEditor.Flush();};
        Loaded += async (_, _) => { if (smoke) return; await OpenWorkspaceAsync(); };
    }
    private void SystemThemeChanged(object sender,Microsoft.Win32.UserPreferenceChangedEventArgs e){Dispatcher.BeginInvoke(()=>{if(!IsLoaded||VM.State==null)return;AbortNotebookDrag();Ui.RefreshSystemTheme(VM.State.Preferences);if(cachedEditor!=null)_=cachedEditor.RefreshAppearance();if(VM.View=="home")RenderDashboard();});}
    private void SessionTick()
    {
        if (!VM.IsUnlocked) return;
        if (!string.IsNullOrEmpty(clipboardSecret) && Clock.Now - clipboardAt >= 30000) ClearSecretClipboard();

    }
    private void DataChanged(string kind)
    {
        if(kind is "open" or "replace"){inOverview=false;ExitFocus();GlobalSearchInput.Clear();CancelOverviewEntry();AbortNotebookDrag();CloseGlobalSearch();cachedEditor?.Dispose();cachedEditor=null;sharedEditor=null;EditorWarmHost.Children.Clear();editorRequest++;WarmEditor();}
        if (kind == "open")
        { AuthHost.Content = null; AuthHost.Visibility = Visibility.Collapsed; Shell.Visibility = Visibility.Visible; Ui.Theme(VM.State!.Preferences); RefreshShell(); var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; timer.Tick += async (_, _) => { timer.Stop(); if (VM.IsUnlocked) await CheckUpdates(false); }; timer.Start(); return; }
        if (kind == "edit") { Ui.Theme(VM.State!.Preferences);var byId=VM.State!.Notes.ToDictionary(n=>n.Id);foreach(var row in noteRows)if(byId.TryGetValue(row.Note.Id,out var n)&&!ReferenceEquals(row.Note,n))row.Replace(n); UpdateStats();if(cachedEditor!=null)_ = cachedEditor.RefreshAppearance();return; }
        if(kind == "notebook-order") { ReorderNotebookPanels(); return; }
        if(kind == "new-note") { UpdateStats(); return; }
        RefreshShell();
    }
    public void Navigate(string view, string? selected = null, bool editCredential = false)
    { ExitFocus();CancelOverviewEntry();AbortNotebookDrag();CloseGlobalSearch();if(selectingRecords)SetRecordSelection(false);inOverview=selected==null && view is not ("home" or "trash");editingCredentialId = editCredential ? selected ?? "" : ""; VM.View = view; VM.Search = ""; VM.SelectedId = selected ?? ""; renderedId = ""; RefreshShell(); }
    public void RefreshShell()
    {
        if (VM.State == null) return; Ui.Theme(VM.State.Preferences); var counts = UpdateStats(); UpdateShortcutHints();
        BooksPanel.Children.Clear();notebookCounts.Clear(); foreach (var book in VM.State.LiveBooks)
        {
            var button = Ui.Button("", () => {if(!draggingNotebook)Navigate(book.Id);}); button.Style = (Style)FindResource("NavButton");
            var row = new DockPanel(); var count = Ui.Text(counts.GetValueOrDefault(book.Id).ToString(), 12); notebookCounts[book.Id]=count;count.Tag="count";count.Foreground = Ui.Resource("Sub"); count.HorizontalAlignment = HorizontalAlignment.Right; DockPanel.SetDock(count, Dock.Right); row.Children.Add(count);
            row.Children.Add(new NativeIcon { Tag=book.Id, Kind = NativeIcon.ForNotebook(book), Width = 18, Height = 18, Foreground = new SolidColorBrush(NotebookAppearance.Parse(book.Color)), Margin = new Thickness(0,0,12,0) }); var name = Ui.Text(book.Name, 14); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.Margin = new Thickness(0,0,6,0); row.Children.Add(name); button.ToolTip=book.Name;
            System.Windows.Automation.AutomationProperties.SetName(button, book.Name); button.Content = row;SetNavigationSelection(button,VM.View==book.Id);
            var menu = new ContextMenu(); menu.Items.Add(MenuItem("编辑记事本", () => NotebookDialog(book))); menu.Items.Add(MenuItem("删除记事本", () => DeleteNotebook(book))); AddOrderActions(menu,book);var pasteRecords=MenuItem("粘贴记录",()=>_ = PasteRecords(book.Id));pasteRecords.IsEnabled=HasRecordClipboard();menu.Opened+=(_,_)=>pasteRecords.IsEnabled=HasRecordClipboard();menu.Items.Add(pasteRecords); button.ContextMenu = menu;
            AttachRecordDrop(button,book); AttachNotebookDrag(button,book,false);BooksPanel.Children.Add(button);
        }
        SetNavigationSelection(HomeNav,VM.View=="home");SetNavigationSelection(AllNav,VM.View=="all");SetNavigationSelection(StarNav,VM.View=="star");SetNavigationSelection(TrashNav,VM.View=="trash");SetNavigationSelection(ArchiveNav,VM.View=="archive");
        PageTitle.Text = ViewTitle(); UpdateWorkspaceChrome(); if (VM.View == "home") RenderDashboard(); else if(VM.View=="trash")RenderTrash();else if(inOverview)RenderOverview();else RenderWorkspace();
    }
    private void SetNavigationSelection(Button button,bool selected)
    {
        button.SetResourceReference(Control.BackgroundProperty, selected ? "FrostActive" : "Clear");
        button.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        if (button.Content is not DockPanel row) return;
        foreach (var text in row.Children.OfType<TextBlock>())
        {
            bool count = text.Tag as string == "count";
            text.SetResourceReference(TextBlock.ForegroundProperty, selected ? "OnSelected" : count ? "Sub" : "Ink");
            text.FontWeight = selected && !count ? FontWeights.SemiBold : FontWeights.Normal;
        }
        foreach (var icon in row.Children.OfType<NativeIcon>().Where(icon => icon.Tag == null))
            icon.SetResourceReference(NativeIcon.ForegroundProperty, selected ? "Accent" : "Sub");
    }
    private UIElement NavContent(string kind, string title, int? count = null)
    {
        var row = new DockPanel();
        if (count != null) { var number = Ui.Text(count.Value.ToString(), 12); number.Tag="count";number.Foreground = Ui.Resource("Sub"); DockPanel.SetDock(number, Dock.Right); row.Children.Add(number); }
        row.Children.Add(new NativeIcon { Kind = kind, Width = 18, Height = 18, Foreground = Ui.Resource("Sub"), Margin = new Thickness(0,0,12,0) }); row.Children.Add(Ui.Text(title, 14)); return row;
    }
    private void SetNavContent(Button button,string icon,string title,int? count=null){if(button.Content is not DockPanel row){button.Content=NavContent(icon,title,count);return;}if(count!=null&&row.Children.OfType<TextBlock>().FirstOrDefault(t=>t.Tag?.ToString()=="count") is {} number&&number.Text!=count.ToString())number.Text=count.ToString();}
    private Dictionary<string, int> UpdateStats()
    {
        if (VM.State is not { } state) return [];
        var counts = state.LiveBooks.ToDictionary(b => b.Id, _ => 0);
        int all = 0, favorites = 0, trashed = 0;
        foreach (var note in state.Notes)
        {
            if (note.PurgedAt != null) continue;
            if (note.DeletedAt != null) { trashed++; continue; }
            if (note.Archived || !counts.TryGetValue(note.NotebookId, out var count)) continue;
            counts[note.NotebookId] = count + 1;
            all++;
            if (note.Favorite) favorites++;
        }
        SetNavContent(HomeNav,"Dashboard","工作台");
        SetNavContent(AllNav,"Document","全部记录",all);
        SetNavContent(ArchiveNav,"Archive","归档记录");
        SetNavContent(StarNav,"Star","我的收藏",favorites);
        SetNavContent(TrashNav,"Trash","回收站",trashed);
        foreach (var (id,label) in notebookCounts)
        {
            var count = counts.GetValueOrDefault(id).ToString();
            if (label.Text != count) label.Text = count;
        }
        UpdateSaveIndicator();
        return counts;
    }
    private bool CanCreateRecord => VM.State?.LiveBooks.Any(b => b.Id == VM.View) == true;
    private string ViewTitle() => VM.State?.LiveBooks.FirstOrDefault(b => b.Id == VM.View)?.Name ?? VM.View switch { "home" => "工作台", "star" => "我的收藏", "archive" => "归档记录", "trash" => "回收站", _ => "全部记录" };
    internal Note? CurrentNote() => VM.State?.Notes.FirstOrDefault(n => n.Id == VM.SelectedId);
    public void Toast(string message) { var owner=Application.Current.Windows.OfType<Window>().LastOrDefault(w=>w.IsActive);var target=owner?.Content as FrameworkElement??Root;ToastPopup.PlacementTarget=target;ToastBorder.MaxWidth=Math.Max(160,Math.Min(780,target.ActualWidth-40));ToastText.Text=message;ToastPopup.IsOpen=true;toastTimer.Stop();toastTimer.Start(); }
    public void Copy(string value, bool secret = false)
    { try { Clipboard.SetText(value); if (secret) { clipboardSecret = value; clipboardAt = Clock.Now; } Toast(secret ? "已复制，30 秒后清除剪贴板" : "已复制"); } catch { Toast("复制失败，剪贴板正被其他应用使用"); } }
    private void ClearSecretClipboard() { try { if (Clipboard.ContainsText() && Clipboard.GetText() == clipboardSecret) Clipboard.Clear(); } catch { } clipboardSecret = ""; }
    private void ClosingHandler(object? sender, CancelEventArgs e)
    {
        if(closing)return;e.Cancel=true;if(closePending)return;closePending=true;IsEnabled=false;
        // Even a completed SaveAsync must resume after WPF has left its Closing callback.
        Dispatcher.BeginInvoke(new Action(async()=>{
            try{await VM.SaveAsync();closing=true;closePending=false;Close();}
            catch(Exception){closing=false;closePending=false;IsEnabled=true;ShowSaveFailure();}
        }),DispatcherPriority.Background);
    }
    private void ShowSaveFailure()
    {
        var panel=Ui.Stack(Ui.Text("内容仍在当前窗口中。请重试保存，或先导出一份存档。",13));panel.Margin=new Thickness(24);Window? dialog=null;
        var status=Ui.Text("",12);panel.Children.Add(Ui.Spaced(status,new Thickness(0,14,0,14)));
        var retry=Ui.Button("重试保存",async()=>{try{await VM.SaveAsync();dialog!.Close();Close();}catch(Exception){status.Text="暂时无法保存，请导出存档到其他位置。";}},true);
        panel.Children.Add(Ui.Row(Ui.Button("继续编辑",()=>dialog!.Close()),Ui.Button("导出存档",()=>_ = ExportBackup()),retry));
        dialog=Ui.Dialog(this,"暂时无法保存",panel,560);dialog.ShowDialog();
    }
    private void KeyDownHandler(object sender, KeyEventArgs e)
    {
        if (!VM.IsUnlocked || e.IsRepeat) return;
        if(e.Key==Key.Escape && draggingNotebook){e.Handled=true;_ = EndNotebookDrag(false);return;}
        if(draggingNotebook)return;
        if(e.Key==Key.Escape&&SearchDropdownOpen){e.Handled=true;DismissSearch();return;}
        var action = Shortcuts.Resolve(VM.State!.Preferences, KeyChord(e));
        // The editor handles its own popovers and forwards these keys over the bridge.
        if (sharedEditor?.Browser.IsKeyboardFocusWithin == true && (e.Key == Key.Escape || action == "focus")) return;
        if (e.Key == Key.Escape && editorExpanded) { e.Handled = true; ExitFocus(); return; }
        if (action == null && KeyChord(e) == "Ctrl+F" && !editorExpanded && sharedEditor?.Browser.IsKeyboardFocusWithin != true)
        {
            if (inOverview) { e.Handled = true; FocusOverviewSearch(); }
            else if (IsDetail && recordSearch != null)
            {
                e.Handled = true; recordsHidden = false; UpdateWorkspaceChrome();
                recordSearch.Focus(); recordSearch.SelectAll();
            }
            if (e.Handled) return;
        }
        if (e.Key == Key.Escape && selectingRecords) { e.Handled = true; SetRecordSelection(false); return; }
        switch (action) {
            case "recordCopy": case "recordCut": if(InRecordKeyboardContext){e.Handled=true;_ = CopyRecords(SelectedIds(),action=="recordCut");}break;
            case "recordPaste": if(InRecordKeyboardContext){e.Handled=true;_ = PasteRecords();}break;
            case "search": e.Handled = true; FocusGlobalSearch(); break;
            case "new":
                if (VM.View=="home") { e.Handled = true; QuickCreate(); }
                else if (CanCreateRecord) { e.Handled = true; AddNote(); }
                break;
            case "cloud": e.Handled = true; ShowCloudSaves(); break;
            case "save": e.Handled = true; _ = SaveWithFeedback(CurrentNote()?.Id); break;
            case "focus": e.Handled = true; ToggleFocus(); break;

            case "undo": case "redo": case "bold": if (sharedEditor != null && Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase) { e.Handled = true; _ = sharedEditor.Command(action); } break;
        }
    }
    private void HomeClick(object sender, RoutedEventArgs e) => Navigate("home");
    private void AllClick(object sender, RoutedEventArgs e) => Navigate("all");
    private void StarClick(object sender, RoutedEventArgs e) => Navigate("star");
    private void ArchiveClick(object sender, RoutedEventArgs e) => Navigate("archive");
    private void TrashClick(object sender, RoutedEventArgs e) => Navigate("trash");
    private void NewNotebookClick(object sender, RoutedEventArgs e) => NotebookDialog();
    private void NewNoteClick(object sender, RoutedEventArgs e)
    {
        if (VM.View == "home") QuickCreate();
        else AddNote();
    }
    private void SettingsClick(object sender, RoutedEventArgs e) => SettingsDialog();
    private void SyncClick(object sender, RoutedEventArgs e) => ShowCloudSaves();
    private void ImportClick(object sender, RoutedEventArgs e) => _ = ImportFiles();
    private MenuItem MenuItem(string title, Action action)=>DesktopNativeUi.Item(title,action);
}
internal sealed class NoteRow(Note note, NoteMode mode) : INotifyPropertyChanged
{
    private string? snippet;
    public NoteMode Mode { get; } = mode;
    public Note Note { get; private set; } = note;
    public string Title => string.IsNullOrWhiteSpace(Note.Title) ? "未命名记录" : Note.Title;
    public bool ShowRuleAbove
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            PropertyChanged?.Invoke(this, new(nameof(ShowRuleAbove)));
        }
    }
    public bool IsSelecting {get;private set;}
    public void SetSelecting(bool value){IsSelecting=value;PropertyChanged?.Invoke(this,new(nameof(IsSelecting)));}
    public bool IsPinned=>Note.Pinned;
    public string PinIcon=>Note.Pinned?"PinFilled":"Pin";
    public string PinLabel=>Note.Pinned?"取消置顶":"置顶记录";
    public string Snippet => snippet ??= RecordPreview.ForList(Note, Mode);
    public string Meta => RecordTools.Relative(Note.UpdatedAt);
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Replace(Note value) { if(Note.Content!=value.Content||Note.Username!=value.Username||Note.Password!=value.Password||!Note.Variables.SequenceEqual(value.Variables))snippet=null;Note = value; PropertyChanged?.Invoke(this, new(null)); }
}
internal static class Strings { public static string Truncate(this string value, int length) => value.Length <= length ? value : value[..length] + "…"; }
