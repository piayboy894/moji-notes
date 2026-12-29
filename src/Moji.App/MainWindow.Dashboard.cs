using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Moji.Core;

namespace Moji.App;

public partial class MainWindow
{
    private void RenderDashboard()
    {
        UpdateWorkspaceChrome();
        editorRequest++;
        var previous = sharedEditor;
        sharedEditor = null;
        if (previous != null) { previous.Deactivate(); editorRelease = previous.Flush(); }
        ParkEditor();

        var state = VM.State!;
        var books = state.LiveBooks.ToDictionary(b => b.Id);
        if (books.Count == 0)
        {
            notebookCards = null;
            Body.Content = FirstNotebookPrompt();
            return;
        }

        var content = new StackPanel { Margin = new Thickness(24, 0, 24, 22) };
        var notes = state.Notes.Where(n => !n.Archived && n.DeletedAt == null && n.PurgedAt == null && books.ContainsKey(n.NotebookId)).ToList();
        var counts = notes.GroupBy(n => n.NotebookId).ToDictionary(group => group.Key, group => group.Count());
        var shelf = notebookCards = new WrapPanel { Margin = new Thickness(-8, 0, -8, 8) };
        // Actual button bounds are the drag slots. Only reflow on width changes,
        // never while swapping a dragged item with its placeholder.
        shelf.SizeChanged += (_, change) =>
        {
            if (!change.WidthChanged || draggingNotebook) return;
            var width = change.NewSize.Width;
            var columns = Math.Max(1, (int)(width / 176));
            var itemWidth = Math.Clamp(Math.Floor(width / columns) - 16, 144, 214);
            foreach (var tile in shelf.Children.OfType<Button>()) tile.Width = itemWidth;
        };
        foreach (var book in state.LiveBooks)
            notebookCards.Children.Add(NotebookTile(book, counts.GetValueOrDefault(book.Id)));
        notebookCards.Children.Add(AddNotebookTile());
        content.Children.Add(notebookCards);

        var recent = notes.OrderByDescending(n => n.UpdatedAt).Take(6).ToList();
        var recentHeading = new DockPanel { Margin = new Thickness(5, 4, 4, 10) };
        if (recent.Count > 0)
        {
            var all = Ui.Button("", () => Navigate("all"));
            all.Background = Brushes.Transparent;
            all.BorderThickness = new Thickness(0);
            all.Padding = new Thickness(8, 4, 8, 4);
            all.MinHeight = 32;
            all.Content = Ui.Row(Ui.Text("查看全部", 13, "Accent"), new NativeIcon { Kind = "Arrow", Width = 16, Height = 16, Foreground = Ui.Resource("Accent"), Margin = new Thickness(8, 0, 0, 0) });
            AutomationProperties.SetName(all, "查看全部记录");
            DockPanel.SetDock(all, Dock.Right);
            recentHeading.Children.Add(all);
        }
        recentHeading.Children.Add(Ui.Text("最近记录", 18, bold: true));
        content.Children.Add(recentHeading);
        var rows = new StackPanel();
        foreach (var note in recent)
        {
            if (rows.Children.Count > 0) rows.Children.Add(new Border { Background = Ui.Resource("FrostRule"), Height = 1, Margin = new Thickness(67, 0, 16, 0) });
            rows.Children.Add(RecentRecord(note, books[note.NotebookId]));
        }
        if (recent.Count == 0)
            rows.Children.Add(Ui.Spaced(Ui.Text("新建记录后，就能从这里继续编辑。", 14, "Sub"), new Thickness(20, 24, 20, 24)));
        content.Children.Add(new Border
        {
            Background = Ui.Resource("FrostCard"), CornerRadius = new CornerRadius(16), Padding = new Thickness(4), Child = rows
        });
        Body.Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }

    private UIElement FirstNotebookPrompt()
    {
        var covers = new Grid { Width = 224, Height = 152, Margin = new Thickness(0, 0, 0, 24), IsHitTestVisible = false };
        foreach (var (color, x, angle) in new[] { ("#739DBC", -40, -14), ("#D99D5C", 40, 14), ("#7768C7", 0, 0) })
        {
            var cover = new NotebookCover { Width = 108, Height = 136, CoverColor = color, RenderTransformOrigin = new Point(.5, .9) };
            var position = new TransformGroup();
            position.Children.Add(new RotateTransform(angle));
            position.Children.Add(new TranslateTransform(x, 0));
            cover.RenderTransform = position;
            covers.Children.Add(cover);
        }
        var heading = Ui.Text("创建第一本记事本", 22, bold: true);
        var introduction = Ui.Text("可以用它写笔记、整理提示词，或保存账号密码。", 14, "Sub");
        introduction.Margin = new Thickness(0, 8, 0, 24);
        heading.TextAlignment = introduction.TextAlignment = TextAlignment.Center;
        var create = Ui.Button("新建记事本", () => NotebookDialog(), true);
        create.Name = "AddNotebookCard";
        create.HorizontalAlignment = HorizontalAlignment.Center;
        create.Padding = new Thickness(24, 10, 24, 10);
        var panel = Ui.Stack(covers, heading, introduction, create);
        panel.Margin = new Thickness(24, 24, 24, 72);
        panel.VerticalAlignment = VerticalAlignment.Center;
        return panel;
    }

    // Resolve the destination at click time, including changes made by dragging covers.
    private void QuickCreate()
    {
        var books = VM.State!.LiveBooks.ToList();
        if (books.Count == 0) { NotebookDialog(); return; }
        if (books.Count == 1) { AddNote(books[0].Id); return; }
        FrameworkElement anchor = NewRecordButton.IsVisible ? NewRecordButton : PageTitle;
        anchor.BringIntoView();
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        foreach (var book in books)
        {
            var item = DesktopNativeUi.Item(book.Name, () => AddNote(book.Id), NativeIcon.ForNotebook(book));
            item.ToolTip = RecordTools.ModeName(book.Mode);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private static Button ShelfButton(UIElement face, string label, Action open)
    {
        var button = Ui.Button("", open, tip: label);
        button.Width = 176;
        button.Height = 174;
        button.Style = (Style)Application.Current.FindResource("BookButton");
        button.Margin = new Thickness(8, 0, 8, 12);
        button.Background = Brushes.Transparent;
        button.Padding = button.BorderThickness = new Thickness(0);
        button.Content = face;
        AutomationProperties.SetName(button, label);
        return button;
    }

    private Button NotebookTile(Notebook book, int count)
    {
        var face = new Grid { IsHitTestVisible = false };
        face.Children.Add(new NotebookCover {
            Mode = book.Mode, CoverColor = book.Color, CoverColorEnd = book.ColorEnd,
            Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 5, Opacity = .18, Color = Color.FromRgb(38, 45, 82), Direction = 270 }
        });
        // The cover is always paper-colored, independent of the window palette.
        var ink = NotebookAppearance.Mix(NotebookAppearance.Parse(book.Color), Colors.Black, .64).ToString();
        var contents = new DockPanel { Margin = new Thickness(26, 18, 17, 25) };
        var icon = new Border
        {
            Width = 36, Height = 36, HorizontalAlignment = HorizontalAlignment.Left,
            Background = Ui.Brush("#77FFFFFF"), BorderBrush = Ui.Brush("#A0FFFFFF"),
            CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1),
            Child = new NativeIcon { Kind = NativeIcon.ForNotebook(book), Width = 20, Height = 20, Foreground = Ui.Brush(ink) }
        };
        DockPanel.SetDock(icon, Dock.Top);
        contents.Children.Add(icon);
        var number = Ui.Text($"{count} 条记录", 12, ink);
        DockPanel.SetDock(number, Dock.Bottom);
        contents.Children.Add(number);
        var title = Ui.Text(book.Name, 18, ink, true);
        title.LineHeight = 24;
        title.MaxHeight = 48;
        title.VerticalAlignment = VerticalAlignment.Bottom;
        title.Margin = new Thickness(0, 0, 0, 5);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        contents.Children.Add(title);
        face.Children.Add(contents);
        var button = ShelfButton(face, $"{book.Name} · {RecordTools.ModeName(book.Mode)} · {count} 条记录", () => { if (!draggingNotebook) Navigate(book.Id); });
        var menu = new ContextMenu();
        menu.Items.Add(MenuItem("新建记录", () => AddNote(book.Id)));
        menu.Items.Add(MenuItem("编辑记事本", () => NotebookDialog(book)));
        menu.Items.Add(MenuItem("删除记事本", () => DeleteNotebook(book)));
        AddOrderActions(menu, book);
        var paste = MenuItem("粘贴记录", () => _ = PasteRecords(book.Id));
        menu.Opened += (_, _) => paste.IsEnabled = HasRecordClipboard();
        menu.Items.Add(paste);
        button.ContextMenu = menu;
        AttachNotebookDrag(button, book, true);
        return button;
    }

    private Button AddNotebookTile()
    {
        var face = new Grid();
        face.Children.Add(new System.Windows.Shapes.Rectangle { Fill = Ui.Resource("Frost"), Stroke = Ui.Resource("Outline"), StrokeDashArray = new DoubleCollection { 4, 5 }, RadiusX = 16, RadiusY = 16, Margin = new Thickness(1, 1, 1, 3) });
        var hint = Ui.Stack(new NativeIcon { Kind = "Plus", Width = 24, Height = 24, Foreground = Ui.Resource("Accent"), Margin = new Thickness(0, 0, 0, 8) }, Ui.Text("新建记事本", 14, "Sub"));
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.VerticalAlignment = VerticalAlignment.Center;
        face.Children.Add(hint);
        var add = ShelfButton(face, "新建记事本", () => NotebookDialog());
        add.Name = "AddNotebookCard";
        return add;
    }

    private UIElement RecentRecord(Note note, Notebook book)
    {
        var row = new DockPanel { Height = 66 };
        var dots = Ui.Icon("More", () => { }, "更多操作");
        dots.Width = dots.Height = dots.MinWidth = dots.MinHeight = 32;
        dots.Margin = new Thickness(0, 0, 12, 0);
        dots.Padding = new Thickness(4);
        dots.BorderThickness = new Thickness(0);
        dots.Background = Brushes.Transparent;
        dots.Click += (_, _) => {
            var menu = NoteMenu(note.Id);
            menu.PlacementTarget = dots;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        };
        DockPanel.SetDock(dots, Dock.Right);
        row.Children.Add(dots);

        var details = new DockPanel();
        var when = Ui.Text(RecordTools.Relative(note.UpdatedAt), 12, "Sub");
        when.Width = 96;
        when.TextAlignment = TextAlignment.Right;
        DockPanel.SetDock(when, Dock.Right);
        details.Children.Add(when);
        var origin = new DockPanel { Width = 136, VerticalAlignment = VerticalAlignment.Center };
        origin.Children.Add(new System.Windows.Shapes.Ellipse { Fill = NotebookAppearance.Swatch(book.Color, book.ColorEnd), Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0) });
        origin.Children.Add(SingleLine(book.Name, 12, "Sub"));
        DockPanel.SetDock(origin, Dock.Right);
        details.Children.Add(origin);
        details.Children.Add(new Border {
            Width = 38, Height = 38, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 13, 0),
            Background = Ui.Resource("FrostCard"), BorderBrush = Ui.Resource("FrostEdge"), BorderThickness = new Thickness(1),
            Child = new NativeIcon { Kind = NativeIcon.ForMode(book.Mode), Width = 19, Height = 19, Foreground = Ui.Resource("OnSelected") }
        });
        var title = string.IsNullOrWhiteSpace(note.Title) ? "未命名记录" : note.Title;
        var preview = RecordPreview.ForList(note, book.Mode);
        var summary = Ui.Stack(SingleLine(title, 15, "Ink", true));
        if (!string.IsNullOrWhiteSpace(preview)) summary.Children.Add(Ui.Spaced(SingleLine(preview, 13, "Sub"), new Thickness(0, 3, 0, 0)));
        summary.VerticalAlignment = VerticalAlignment.Center;
        summary.Margin = new Thickness(0, 0, 24, 0);
        details.Children.Add(summary);
        var label = book.Mode == NoteMode.Password ? "查看记录" : "继续编辑";
        var open = Ui.Button("", () => _ = ResumeRecent(note, book.Mode), tip: label);
        open.Content = details;
        open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        open.Background = Brushes.Transparent;
        open.BorderThickness = new Thickness(0);
        open.Padding = new Thickness(16, 0, 12, 0);
        open.ContextMenu = new ContextMenu();
        open.ContextMenuOpening += (_, _) => open.ContextMenu = NoteMenu(note.Id);
        AutomationProperties.SetName(open, $"{label} {title}");
        row.Children.Add(open);
        return row;

        static TextBlock SingleLine(string text, double size, string color, bool bold = false)
        {
            var block = Ui.Text(text, size, color, bold);
            block.TextWrapping = TextWrapping.NoWrap;
            block.TextTrimming = TextTrimming.CharacterEllipsis;
            return block;
        }
    }

    private async Task ResumeRecent(Note note, NoteMode mode)
    {
        var epoch = VM.WorkspaceEpoch;
        Navigate(note.NotebookId, note.Id);
        if (mode == NoteMode.Password) return;
        var originalFocus = Keyboard.FocusedElement;
        await editorTransition;
        if (VM.WorkspaceEpoch == epoch && VM.SelectedId == note.Id && sharedEditor is { } editor &&
            editor.Ready.IsCompletedSuccessfully && IsActive && !editor.Browser.IsKeyboardFocusWithin &&
            (Keyboard.FocusedElement == null || ReferenceEquals(Keyboard.FocusedElement, originalFocus)))
            await editor.Command("focus", "end");
    }
}
