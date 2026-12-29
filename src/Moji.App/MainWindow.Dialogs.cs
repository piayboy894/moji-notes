using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using Moji.Core;

namespace Moji.App;
public partial class MainWindow
{
    private Window DialogOwner => Application.Current.Windows.OfType<Window>().LastOrDefault(w => w.IsActive) ?? this;

    // Destructive operations always give Enter to Cancel until the user explicitly
    // focuses the action. Forms share the same layout and Escape behavior.
    private static DockPanel DialogActions(Window dialog, Button submit, bool danger = false, UIElement? leading = null)
    {
        var cancel = Ui.Button("取消", () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        cancel.IsDefault = danger;
        cancel.MinWidth = 76;
        submit.IsDefault = !danger;
        submit.MinWidth = Math.Max(88, submit.MinWidth);
        if (danger)
        {
            submit.Style = (Style)dialog.FindResource("DangerButton");
            dialog.Loaded += (_, _) => cancel.Focus();
        }

        var row = Ui.Row(cancel, Ui.Spaced(submit, new Thickness(8, 0, 0, 0)));
        var footer = new DockPanel { Margin = new Thickness(0, 24, 0, 0), LastChildFill = false };
        DockPanel.SetDock(row, Dock.Right);
        footer.Children.Add(row);
        if (leading != null) footer.Children.Add(leading);
        return footer;
    }

    private bool Confirm(string title, string text, string acceptText = "确认", bool danger = false)
    {
        var body = new StackPanel { Margin = new Thickness(24) };
        var dialog = Ui.Dialog(DialogOwner, "墨记", body, 480);
        var detail = Ui.Text(text, 14, "Sub");
        detail.LineHeight = 24;
        var message = Ui.Stack(Ui.Text(title, 18, null, true), Ui.Spaced(detail, new Thickness(0, 12, 0, 0)));
        body.Children.Add(new ScrollViewer { Content = message, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var accept = Ui.Button(acceptText, () => dialog.DialogResult = true, true);
        body.Children.Add(DialogActions(dialog, accept, danger));
        return dialog.ShowDialog() == true;
    }

    private string? AskPassword(string title)
    {
        var password = new PasswordBox();
        var panel = Ui.Stack(Ui.Text(title, 14, null, true), Ui.Spaced(password, new Thickness(0, 8, 0, 0)));
        panel.Margin = new Thickness(24);
        var dialog = Ui.Dialog(DialogOwner, title, panel, 420);
        var submit = Ui.Button("解密并继续", () => dialog.DialogResult = true, true);
        panel.Children.Add(DialogActions(dialog, submit));
        dialog.Loaded += (_, _) => password.Focus();
        try { return dialog.ShowDialog() == true ? password.Password : null; }
        finally { password.Clear(); }
    }

    public void AddNote()
    {
        if (!CanCreateRecord) return;
        AddNote(VM.View);
    }

    private void AddNote(string notebookId)
    {
        if (VM.State?.LiveBooks.Any(b => b.Id == notebookId) != true) return;
        var note = NoteCreation.InNotebook(VM.State!, notebookId);
        VM.Change(w => w with { Notes = [note, ..w.Notes] },"new-note"); Navigate(note.NotebookId, note.Id, true);_ = FocusNewRecord(note.Id);
    }
    private async Task FocusNewRecord(string id){await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Input);if(VM.SelectedId==id){titleBox?.Focus();titleBox?.SelectAll();}}
    private void NotebookDialog(Notebook? book=null)
    {
        var name=Ui.Input(book?.Name??"", "输入记事本名称"); name.Name="NotebookName";
        var modes=new ComboBox{ItemsSource=new[]{"普通文本","提示词","账号密码"},SelectedIndex=(int)(book?.Mode??NoteMode.Text),IsEnabled=book==null,Name="NotebookMode"};
        var chosenColor=book?.Color??"#75876D"; var chosenEnd=book?.ColorEnd??"";
        var chosenIcon=book==null?"Book":NativeIcon.ForNotebook(book); var gradient=chosenEnd.Length>0;
        var palette=new WrapPanel(); var icons=new WrapPanel(); var custom=new StackPanel{Orientation=Orientation.Horizontal};
        var preview=new Border{Height=64,CornerRadius=new CornerRadius(12),Padding=new Thickness(16),Margin=new Thickness(0,0,0,20)};
        var sampleIcon = new NativeIcon { Width = 24, Height = 24, Margin = new Thickness(0, 0, 12, 0) };
        var sampleName = Ui.Text("", 18, "#25263A", true);
        sampleName.TextWrapping = TextWrapping.NoWrap;
        sampleName.TextTrimming = TextTrimming.CharacterEllipsis;
        preview.Child = new DockPanel { Children = { sampleIcon, sampleName } };
        var solid = chosenColor;
        var gradientStart = gradient ? chosenColor : NotebookAppearance.Gradients[0].Start;
        var gradientEnd = gradient ? chosenEnd : NotebookAppearance.Gradients[0].End;
        Button? solidTab=null,gradientTab=null;
        void Refresh(){
            preview.Background=gradient?NotebookAppearance.Swatch(chosenColor,chosenEnd):new SolidColorBrush(NotebookAppearance.Mix(NotebookAppearance.Parse(chosenColor),Colors.White,.75));
            sampleIcon.Kind = chosenIcon;
            sampleIcon.Foreground = Ui.Brush(NotebookAppearance.Ink(chosenColor));
            sampleName.Text = string.IsNullOrWhiteSpace(name.Text) ? "新记事本" : name.Text.Trim();
            foreach (Button button in icons.Children)
            {
                var active = button.Tag?.ToString() == chosenIcon;
                button.Background = active ? Ui.Resource("AccentLight") : Brushes.Transparent;
                button.Foreground = Ui.Resource(active ? "OnSelected" : "Sub");
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, active ? "已选择" : "");
            }
            foreach (Button button in palette.Children)
            {
                var active = button.Tag?.ToString() == chosenColor + "|" + chosenEnd;
                button.BorderBrush = active ? Ui.Resource("Accent") : Brushes.Transparent;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, active ? "已选择" : "");
            }
            if(solidTab!=null)solidTab.Background=!gradient?Ui.Resource("AccentLight"):Brushes.Transparent;
            if(gradientTab!=null)gradientTab.Background=gradient?Ui.Resource("AccentLight"):Brushes.Transparent;
        }
        void RenderPalette(){
            palette.Children.Clear();custom.Children.Clear();var presets=gradient?NotebookAppearance.Gradients:NotebookAppearance.Solids;var index=0;
            foreach(var preset in presets){var value=preset;var button=Ui.Button("",()=>{chosenColor=value.Start;chosenEnd=value.End;Refresh();},tip:value.Name);
                System.Windows.Automation.AutomationProperties.SetName(button, value.Name);
                button.BorderThickness = new Thickness(2);
                button.Content=new Border{Width=40,Height=28,CornerRadius=new CornerRadius(4),Background=NotebookAppearance.Swatch(value.Start,value.End)};button.Width=52;button.Height=40;button.Padding=new Thickness(4);button.Margin=new Thickness(2);button.Tag=value.Start+"|"+value.End;button.Name=gradient?"NotebookGradient"+index:"NotebookColor"+value.Start.TrimStart('#');palette.Children.Add(button);index++;
            }
            custom.Children.Add(Ui.Button(gradient?"起始色":"自定义颜色",()=>PickNotebookColor(chosenColor,value=>{chosenColor=value;Refresh();})));
            if(gradient)custom.Children.Add(Ui.Spaced(Ui.Button("结束色",()=>PickNotebookColor(chosenEnd,value=>{chosenEnd=value;Refresh();})),new Thickness(8,0,0,0)));
            Refresh();
        }
        void SelectMode(bool next)
        {
            if (gradient == next) return;
            if (gradient) (gradientStart, gradientEnd) = (chosenColor, chosenEnd);
            else solid = chosenColor;
            gradient = next;
            chosenColor = next ? gradientStart : solid;
            chosenEnd = next ? gradientEnd : "";
            RenderPalette();
        }
        solidTab = Ui.Button("纯色", () => SelectMode(false));
        gradientTab = Ui.Button("渐变", () => SelectMode(true));
        foreach(var(icon,label)in NotebookAppearance.Icons){var value=icon;var button=Ui.Icon(icon,()=>{chosenIcon=value;Refresh();},label);button.Tag=icon;icons.Children.Add(button);}
        var hint = Ui.Text("", 12, "Sub");
        void ExplainMode() => hint.Text = book != null ? "创建后无法更改记录模式。" : (NoteMode)modes.SelectedIndex switch
        {
            NoteMode.Prompt => "可把选中的文字转成变量，也可保存多个版本。",
            NoteMode.Password => "使用账号、密码和网站等专用字段。本机数据未加密。",
            _ => "适合日常笔记，支持图片、列表和文本格式。"
        };
        modes.SelectionChanged += (_, _) => ExplainMode();
        ExplainMode();
        var content=Ui.Stack(preview,Ui.Field("记事本名称",name),Ui.Field("记录模式",Ui.Stack(modes, Ui.Spaced(hint, new Thickness(0, 8, 0, 0)))),Ui.Field("封面颜色",Ui.Stack(Ui.Spaced(Ui.Row(solidTab,gradientTab),new Thickness(0,0,0,8)),palette,Ui.Spaced(custom,new Thickness(2,8,0,0)))),Ui.Field("图标",icons));
        var root = new DockPanel { Margin = new Thickness(24) };
        var dialog = Ui.Dialog(this, book == null ? "新建记事本" : "编辑记事本", root, 560, Math.Min(800, SystemParameters.WorkArea.Height - 48));
        var save=Ui.Button(book==null?"创建记事本":"保存修改",()=>{
            if(string.IsNullOrWhiteSpace(name.Text))return;
            if(book==null){var created=new Notebook{Name=name.Text.Trim(),Mode=(NoteMode)modes.SelectedIndex,Color=chosenColor,ColorEnd=chosenEnd,Icon=chosenIcon};VM.Change(v=>v with{Notebooks=[..v.Notebooks,created]});dialog!.Close();Navigate(created.Id);}
            else{VM.Change(v=>v with{Notebooks=v.Notebooks.Select(b=>b.Id==book.Id?b with{Name=name.Text.Trim(),Color=chosenColor,ColorEnd=chosenEnd,Icon=chosenIcon,UpdatedAt=Clock.Now,Revision=Clock.Id}:b).ToList()});dialog!.Close();}
        },true);
        save.IsEnabled = !string.IsNullOrWhiteSpace(name.Text);
        name.TextChanged += (_, _) =>
        {
            save.IsEnabled = !string.IsNullOrWhiteSpace(name.Text);
            sampleName.Text = save.IsEnabled ? name.Text.Trim() : "新记事本";
        };
        Button? delete = null;
        if (book != null)
        {
            delete = Ui.Button("删除记事本", () => { if (DeleteNotebook(book)) dialog.Close(); });
            delete.Style = (Style)FindResource("QuietDangerButton");
        }
        var buttons = DialogActions(dialog, save, leading: delete);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        RenderPalette();
        dialog.Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
        dialog.ShowDialog();
    }
    private void PickNotebookColor(string current,Action<string> apply)
    {
        var initial = NotebookAppearance.Parse(current);
        var preview = new Border { Height = 52, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(initial) };
        var code = Ui.Text("", 14, null, true);
        var panel = Ui.Stack(preview, Ui.Spaced(code, new Thickness(0, 12, 0, 16)));
        panel.Margin = new Thickness(24);
        var sliders = new[] { initial.R, initial.G, initial.B }.Select(value =>
            new Slider { Minimum = 0, Maximum = 255, Value = value, TickFrequency = 1, IsSnapToTickEnabled = true }).ToArray();
        void Refresh()
        {
            code.Text = $"#{(int)sliders[0].Value:X2}{(int)sliders[1].Value:X2}{(int)sliders[2].Value:X2}";
            preview.Background = Ui.Brush(code.Text);
        }
        foreach (var (slider, label) in sliders.Zip(new[] { "红色", "绿色", "蓝色" }))
        {
            slider.ValueChanged += (_, _) => Refresh();
            System.Windows.Automation.AutomationProperties.SetName(slider, label);
            panel.Children.Add(Ui.Field(label, slider));
        }
        Refresh();
        var dialog = Ui.Dialog(DialogOwner, "自定义颜色", panel, 400);
        panel.Children.Add(DialogActions(dialog, Ui.Button("使用此颜色", () => dialog.DialogResult = true, true)));
        if (dialog.ShowDialog() == true) apply(code.Text);
    }

    private bool DeleteNotebook(Notebook book)
    {
        var count = VM.State!.LiveNotes.Count(note => note.NotebookId == book.Id);
        var detail = count > 0 ? $"其中的 {count} 条记录将移到回收站，还原记录时会一并恢复记事本。" : "空记事本删除后无法从回收站单独还原。";
        if (!Confirm("删除「" + book.Name + "」？", detail, "删除记事本", true)) return false;
        VM.Change(v=>v with{Notebooks=v.Notebooks.Select(b=>b.Id==book.Id?b with{DeletedAt=Clock.Now,UpdatedAt=Clock.Now,Revision=Clock.Id}:b).ToList(),Notes=v.Notes.Select(n=>n.NotebookId==book.Id&&n.DeletedAt==null?n.Apply(n with{DeletedAt=Clock.Now}):n).ToList()});
        Navigate("home");
        return true;
    }

    private void HistoryDialog(string id)
    {
        var note = VM.State!.Notes.First(n => n.Id == id);
        var canRestore = VM.State.Notebooks.First(b => b.Id == note.NotebookId).Mode != NoteMode.Password || editingCredentialId == id;
        var root = new DockPanel { Margin = new Thickness(24) };
        var dialog = Ui.Dialog(this, "版本历史", root, 864, Math.Min(600, SystemParameters.WorkArea.Height - 48));
        var heading = Ui.Text("版本历史", 22, null, true);
        heading.Margin = new Thickness(0, 0, 0, 16);
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);
        if (note.History.Count == 0)
        {
            var empty = Ui.Text("还没有历史版本。编辑记录后会自动保留最近 40 个版本。", 14, "Sub");
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            root.Children.Add(empty);
            dialog.ShowDialog();
            return;
        }
        var list = new ListBox { Width = 228 };
        var preview = new RichTextBox
        {
            IsReadOnly = true, BorderThickness = new Thickness(0), Background = Ui.Resource("Panel"),
            Foreground = Ui.Resource("Ink"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(16), Margin = new Thickness(16, 0, 0, 0)
        };
        var restore = Ui.Button("恢复此版本", () => { }, true);
        restore.IsEnabled = false;
        var hint = Ui.Text(canRestore ? "恢复前会保留当前内容的快照。" : "请先点击“编辑密码”，再恢复历史版本。", 12, "Sub");
        var footer = DialogActions(dialog, restore, leading: hint);
        restore.IsDefault = false;
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(list);
        root.Children.Add(preview);
        foreach (var version in note.History)
        {
            var time = DateTimeOffset.FromUnixTimeMilliseconds(version.At).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss");
            var title = new TextBlock { Text = string.IsNullOrWhiteSpace(version.Title) ? "未命名记录" : version.Title,
                FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            var date = new TextBlock { Text = time, FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };
            list.Items.Add(new ListBoxItem { Content = Ui.Stack(title, date), Tag = version });
        }
        list.SelectionChanged += (_, _) =>
        {
            restore.IsEnabled = canRestore && list.SelectedItem is ListBoxItem { Tag: NoteVersion };
            if (list.SelectedItem is not ListBoxItem { Tag: NoteVersion h }) return;
            var text = RichDocument.PlainText(new Note { Content = h.Content, Variables = h.Variables });
            preview.Document = new FlowDocument
            {
                FontFamily = dialog.FontFamily, FontSize = VM.State!.Preferences.FontSize,
                Foreground = Ui.Resource("Ink"), PagePadding = new Thickness(0),
                Blocks = { new Paragraph(new Run(h.Title)) { FontWeight = FontWeights.SemiBold }, new Paragraph(new Run(text)) }
            };
            preview.ScrollToHome();
        };
        restore.Click += (_, _) =>
        {
            if (!canRestore || list.SelectedItem is not ListBoxItem { Tag: NoteVersion h }) return;
            VM.EditNote(id,n=>n with{Title=h.Title,Content=h.Content,Username=h.Username,Password=h.Password,Url=h.Url,Otp=h.Otp,Tags=[..h.Tags],Variables=[..h.Variables],Fields=[..h.Fields]},true);
            dialog.Close();
            renderedId = "";
            RenderEditor(CurrentNote()!);
            Toast("历史版本已恢复");
        };
        list.SelectedIndex = 0;
        dialog.Loaded += (_, _) => list.Focus();
        dialog.ShowDialog();
    }

    private void PasswordGenerator(Action<string> apply)
    {
        var generated=Ui.Input(CryptoService.GeneratePassword());generated.FontFamily=new FontFamily("Consolas");generated.FontSize=18;generated.IsReadOnly=true;var length=new Slider{Minimum=12,Maximum=64,Value=20,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,8,0,10)};var symbols=new CheckBox{Content="包含特殊符号",IsChecked=true};var label=Ui.Text("密码长度 · 20",11);void Generate(){label.Text="密码长度 · "+(int)length.Value;generated.Text=CryptoService.GeneratePassword((int)length.Value,symbols.IsChecked==true);}length.ValueChanged+=(_,_)=>Generate();symbols.Checked+=(_,_)=>Generate();symbols.Unchecked+=(_,_)=>Generate();Window? dialog=null;var content=Ui.Stack(generated,Ui.Spaced(label,new Thickness(0,24,0,4)),length,symbols,Ui.Spaced(Ui.Row(Ui.Button("重新生成",Generate),Ui.Spaced(Ui.Button("复制",()=>Copy(generated.Text,true)),new Thickness(8,0,8,0)),Ui.Button("使用此密码",()=>{apply(generated.Text);dialog!.Close();},true)),new Thickness(0,20,0,0)));content.Margin=new Thickness(25);dialog=Ui.Dialog(this,"生成强密码",content,590);dialog.ShowDialog();
    }
    private void ExportNote(Note note){var save=new SaveFileDialog{Filter="普通文本|*.txt|HTML 文档|*.html",FileName=RecordTools.SafeName(note.Title)+".txt"};if(save.ShowDialog(DialogOwner)!=true)return;File.WriteAllText(save.FileName,save.FilterIndex==1?RichDocument.PlainText(note):"<!doctype html><meta charset=\"utf-8\"><title>"+System.Net.WebUtility.HtmlEncode(note.Title)+"</title>"+EditorContent.Html(PromptVariables.Display(note)));Toast("记录已导出");}
    private async void PrintNote(Note note){if(sharedEditor!=null){await sharedEditor.Ready;sharedEditor.Browser.CoreWebView2.ShowPrintUI(Microsoft.Web.WebView2.Core.CoreWebView2PrintDialogKind.System);}}

    private async Task ImportFiles()
    {
        var imported=0;var open=new OpenFileDialog{Filter="文本与墨记备份|*.md;*.markdown;*.txt;*.moji;*.mojibak;*.json",Multiselect=true};if(open.ShowDialog(DialogOwner)!=true)return;
        try{foreach(var path in open.FileNames){if(new FileInfo(path).Length>30_000_000)throw new InvalidDataException("导入文件请控制在 30 MB 以内");if(new[]{".moji",".mojibak",".json"}.Contains(Path.GetExtension(path).ToLowerInvariant())){var text=await File.ReadAllTextAsync(path); Workspace backup;
            using(var document=System.Text.Json.JsonDocument.Parse(text)){if(document.RootElement.TryGetProperty("format",out var format)&&format.GetString()=="moji-encrypted"){var envelope=Json.Deserialize<EncryptedEnvelope>(text);var password=AskPassword("旧备份密码");if(password==null)continue;using var key=await Task.Run(()=>CryptoService.Derive(password,envelope.Salt,envelope.Iterations));backup=CryptoService.Decrypt<Workspace>(envelope,key);}else backup=Json.Deserialize<Workspace>(text);}backup.Validate();if(!Confirm("读取「"+Path.GetFileName(path)+"」？",$"将用存档中的 {backup.LiveBooks.Count()} 本记事本和 {backup.LiveNotes.Count()} 条记录替换本机全部数据，不会合并。","替换本机记录",true))continue;await VM.ReplaceDataAsync(GameSaves.Capture(backup));}else{var book=VM.State!.LiveBooks.FirstOrDefault(b=>b.Id==VM.View&&b.Mode!=NoteMode.Password)??ChooseImportNotebook();if(book==null)continue;var note=new Note{NotebookId=book.Id,Title=Path.GetFileNameWithoutExtension(path),Content=await File.ReadAllTextAsync(path)};VM.Change(v=>v with{Notes=[..v.Notes,note]});Navigate(book.Id,note.Id);}imported++;}if(imported>0)Toast($"已导入 {imported} 个文件");}catch(Exception error){Toast(UserMessages.For(error));}
    }
    private Notebook? ChooseImportNotebook()
    {
        Notebook? selected=null;Window? dialog=null;var panel=new StackPanel{Margin=new Thickness(22)};
        foreach(var book in VM.State!.LiveBooks.Where(b=>b.Mode!=NoteMode.Password))panel.Children.Add(Ui.Button(book.Name,()=>{selected=book;dialog!.Close();}));
        if(panel.Children.Count==0)panel.Children.Add(Ui.Text("请先新建文本或提示词记事本",13));
        dialog=Ui.Dialog(DialogOwner,"导入到记事本",new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=480},450);dialog.ShowDialog();return selected;
    }
    private async Task ExportBackup()
    {
        if(VM.State==null)return;var save=new SaveFileDialog{Filter="墨记存档|*.moji",FileName=$"墨记-存档-{DateTime.Now:yyyy-MM-dd}.moji"};if(save.ShowDialog(DialogOwner)!=true)return;
        try{await File.WriteAllTextAsync(save.FileName,Json.Serialize(GameSaves.Capture(VM.State)));Toast("存档已导出");}catch(Exception e){Toast(UserMessages.For(e));}
    }
    private void ExportAllMarkdown(){var save=new SaveFileDialog{Filter="文本压缩包|*.zip",FileName=$"墨记-文本集-{DateTime.Now:yyyy-MM-dd}.zip"};if(save.ShowDialog(DialogOwner)!=true)return;try{if(File.Exists(save.FileName))File.Delete(save.FileName);RecordTools.ExportTexts(VM.State!,save.FileName);Toast("文本集已导出，不包含密码库");}catch(Exception e){Toast(UserMessages.For(e));}}
    private void OpenUrl(string value){if(Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.Scheme is "https" or "http")Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});else Toast("请填写有效的 http 或 https 地址");}
}
