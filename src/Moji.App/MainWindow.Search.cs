using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Moji.Core;

namespace Moji.App;
internal sealed record SearchHit(string Id,string NotebookId,string Title,string Detail,string Icon,bool Archived,bool IsNotebook = false)
{
    public override string ToString()=>Title;
}
public partial class MainWindow
{
    private Popup? globalSearchPopup;
    private ListBox? globalSearchResults;
    private TextBlock? globalSearchEmpty, searchHeading;
    private IInputElement? searchOrigin;
    private bool restoreCompactSidebar;
    private CancellationTokenSource? searchCancellation;
    private bool suppressGlobalSearch,searchBusy,openSearchWhenReady;
    internal ListBox? GlobalSearchResults=>globalSearchResults;
    internal FrameworkElement? SearchDropdownVisual=>globalSearchPopup?.Child as FrameworkElement;
    internal bool SearchDropdownOpen=>globalSearchPopup?.IsOpen==true;
    private void EnsureSearchDropdown()
    {
        if(globalSearchPopup!=null)return;
        var list=new ListBox{Name="GlobalSearchResults",MaxHeight=344,BorderThickness=new(0),Focusable=false,Margin=new(3)};list.SetResourceReference(Control.FontFamilyProperty,"AppFont");globalSearchResults=list;
        list.ItemTemplate=(DataTemplate)XamlReader.Parse("""
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:local="clr-namespace:Moji.App;assembly=Moji.Notes"><DockPanel><local:NativeIcon Kind="{Binding Icon}" Width="19" Height="19" Margin="0,0,11,0" VerticalAlignment="Top" Foreground="{Binding Foreground,RelativeSource={RelativeSource AncestorType=ListBoxItem}}"/><StackPanel><TextBlock Text="{Binding Title}" FontSize="14" FontWeight="SemiBold" TextTrimming="CharacterEllipsis" Foreground="{Binding Foreground,RelativeSource={RelativeSource AncestorType=ListBoxItem}}"/><TextBlock Text="{Binding Detail}" FontSize="12" Margin="0,4,0,0" TextTrimming="CharacterEllipsis" Style="{StaticResource RecordSecondary}"/></StackPanel></DockPanel></DataTemplate>
        """);
        list.ItemContainerStyle=new Style(typeof(ListBoxItem),(Style)FindResource(typeof(ListBoxItem)));list.ItemContainerStyle.Setters.Add(new Setter(FocusableProperty,false));list.ItemContainerStyle.Setters.Add(new Setter(MarginProperty,new Thickness(3,2,3,2)));
        list.PreviewMouseLeftButtonUp+=(_,e)=>{for(var node=e.OriginalSource as DependencyObject;node!=null;node=VisualTreeHelper.GetParent(node))if(node is ListBoxItem{DataContext:SearchHit hit}){e.Handled=true;OpenSearchHit(hit);break;}};
        globalSearchEmpty=Ui.Text("",12,"Sub");globalSearchEmpty.Margin=new(15,18,15,18);globalSearchEmpty.Visibility=Visibility.Collapsed;var grid=new Grid();grid.Children.Add(list);grid.Children.Add(globalSearchEmpty);
        var content = new DockPanel();
        searchHeading = Ui.Text("", 12, "Sub", true);
        searchHeading.Margin = new Thickness(16,10,16,2);
        DockPanel.SetDock(searchHeading,Dock.Top); content.Children.Add(searchHeading);
        var hints = Ui.Text("↑ ↓ 选择      Enter 打开      Esc 关闭", 12, "Sub");
        hints.Margin = new Thickness(16,6,16,10);
        DockPanel.SetDock(hints,Dock.Bottom); content.Children.Add(hints);
        content.Children.Add(grid);
        var frame=new Border{Child=content,MinHeight=50,CornerRadius=new(16),BorderThickness=new(1),Padding=new(5),Margin=new(8),Effect=new DropShadowEffect{BlurRadius=21,ShadowDepth=4,Opacity=.16,Color=Color.FromRgb(28,36,60)}};frame.SetResourceReference(Border.BackgroundProperty,"FrostPopup");frame.SetResourceReference(Border.BorderBrushProperty,"Line");frame.SetResourceReference(TextElement.FontFamilyProperty,"AppFont");
        globalSearchPopup=new Popup{PlacementTarget=GlobalSearchInput,Placement=PlacementMode.Bottom,HorizontalOffset=-8,VerticalOffset=2,Width=408,AllowsTransparency=true,Focusable=false,StaysOpen=false,PopupAnimation=PopupAnimation.Fade,Child=frame};globalSearchPopup.Closed+=(_,_)=>{
            searchCancellation?.Cancel();
            if (restoreCompactSidebar)
            {
                restoreCompactSidebar=false;
                UpdateWorkspaceChrome();
            }
        };
    }
    private void UpdateSearchHint()
    {
        SearchHint.Visibility = GlobalSearchInput.Text.Length == 0 && SearchKeys.Text.Length > 0
            ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void FocusGlobalSearch()
    {
        if (VM?.State == null) return;
        if (!GlobalSearchInput.IsKeyboardFocusWithin)
            searchOrigin = Keyboard.FocusedElement;
        ExitFocus();
        if (!ShowSidebar)
        {
            restoreCompactSidebar = true;
            UpdateWorkspaceChrome();
        }
        Dispatcher.BeginInvoke(() =>
        {
            if (!GlobalSearchInput.IsVisible) return;
            GlobalSearchInput.Focus();
            GlobalSearchInput.SelectAll();
            RefreshGlobalSearch();
        }, DispatcherPriority.Input);
    }

    private void DismissSearch()
    {
        CloseGlobalSearch();
        if (searchOrigin is UIElement { IsVisible: true, IsEnabled: true } origin) origin.Focus();
        else if (IsDetail) FocusRecordBody();
        else ToggleSidebar.Focus();
        searchOrigin = null;
    }

    private async void RefreshGlobalSearch()
    {
        if (VM?.State == null || !GlobalSearchInput.IsVisible) return;
        EnsureSearchDropdown();
        searchCancellation?.Cancel();
        searchCancellation?.Dispose();
        searchCancellation = new CancellationTokenSource();
        var token = searchCancellation.Token;
        var state = VM.State;
        var query = GlobalSearchInput.Text.Trim();
        searchBusy = true;
        openSearchWhenReady = false;
        searchHeading!.Text = query.Length == 0 ? "最近编辑" : "搜索结果";
        globalSearchResults!.ItemsSource = null;
        globalSearchEmpty!.Text = "正在搜索…";
        globalSearchEmpty.Visibility = Visibility.Visible;
        globalSearchPopup!.IsOpen = true;
        try
        {
            if (query.Length > 0) await Task.Delay(100, token);
            var hits = await Task.Run(() => FindSearchHits(state, query, token), token);
            if (token.IsCancellationRequested || !SearchDropdownOpen) return;
            globalSearchResults.ItemsSource = hits;
            globalSearchResults.SelectedIndex = hits.Count > 0 ? 0 : -1;
            globalSearchEmpty.Text = query.Length == 0 ? "暂无记录" : "没有匹配的记事本或记录，试试更短的关键词";
            globalSearchEmpty.Visibility = hits.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (openSearchWhenReady && hits.Count > 0) OpenSearchHit(hits[0]);
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (!token.IsCancellationRequested)
            {
                AppDiagnostics.Write("global-search",error.GetType().Name);
                globalSearchEmpty.Text="暂时无法搜索，请重试";
                globalSearchEmpty.Visibility=Visibility.Visible;
            }
        }
        finally { if (!token.IsCancellationRequested) searchBusy=false; }
    }

    private static List<SearchHit> FindSearchHits(Workspace state, string query, CancellationToken token) =>
        WorkspaceSearch.Find(state,query,token).Select(hit => new SearchHit(
            hit.NoteId ?? hit.Book.Id, hit.Book.Id, hit.Title,
            hit.NoteId == null ? "记事本 · " + RecordTools.ModeName(hit.Book.Mode) :
                hit.Book.Name+" · "+RecordTools.Relative(hit.UpdatedAt)+(hit.Archived ? " · 归档" : ""),
            NativeIcon.ForNotebook(hit.Book),hit.Archived,hit.NoteId == null)).ToList();

    private async void OpenSearchHit(SearchHit hit)
    {
        CloseGlobalSearch();
        searchOrigin=null;
        suppressGlobalSearch=true;
        GlobalSearchInput.Clear();
        suppressGlobalSearch=false;
        if (VM.State?.LiveBooks.Any(book => book.Id == hit.NotebookId) != true) return;
        if (hit.IsNotebook) { Navigate(hit.NotebookId); return; }
        if (!VM.State.Notes.Any(n => n.Id == hit.Id && n.NotebookId == hit.NotebookId &&
            n.Archived == hit.Archived && n.DeletedAt == null && n.PurgedAt == null)) return;
        Navigate(hit.Archived ? "archive" : hit.NotebookId, hit.Id);
        await FocusOpenedRecord(hit.Id);
    }
    private void CloseGlobalSearch()
    {
        openSearchWhenReady=false;
        searchBusy=false;
        searchCancellation?.Cancel();
        if (globalSearchPopup!=null) globalSearchPopup.IsOpen=false;
    }
    private void GlobalSearchChanged(object sender,TextChangedEventArgs e)
    {
        if (GlobalSearchClear == null || SearchHint == null) return;
        UpdateSearchHint();
        GlobalSearchClear.Visibility = GlobalSearchInput.Text.Length>0 ? Visibility.Visible : Visibility.Collapsed;
        if (!suppressGlobalSearch && GlobalSearchInput.IsKeyboardFocusWithin) RefreshGlobalSearch();
    }
    private void GlobalSearchMouseUp(object sender,MouseButtonEventArgs e)
    {
        if (!SearchDropdownOpen && GlobalSearchInput.IsKeyboardFocusWithin) RefreshGlobalSearch();
    }
    private void GlobalSearchCleared(object sender,RoutedEventArgs e)
    {
        GlobalSearchInput.Focus();
        GlobalSearchInput.Clear();
    }
    private void GlobalSearchKeyDown(object sender,KeyEventArgs e)
    {
        if (e.Key==Key.Escape) { DismissSearch(); e.Handled=true; return; }
        if (e.Key==Key.Tab) { CloseGlobalSearch(); return; }
        if (e.Key is not (Key.Up or Key.Down or Key.Enter)) return;
        e.Handled=true;
        if (!SearchDropdownOpen) { RefreshGlobalSearch(); if (e.Key==Key.Enter) openSearchWhenReady=true; return; }
        if (e.Key==Key.Enter)
        {
            if (globalSearchResults?.SelectedItem is SearchHit hit) OpenSearchHit(hit);
            else if (searchBusy) openSearchWhenReady=true;
            return;
        }
        if (globalSearchResults!.Items.Count==0) return;
        globalSearchResults.SelectedIndex=Math.Clamp(globalSearchResults.SelectedIndex+(e.Key==Key.Down?1:-1),0,globalSearchResults.Items.Count-1);
        globalSearchResults.ScrollIntoView(globalSearchResults.SelectedItem);
    }
}
