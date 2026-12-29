using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Moji.Core;

namespace Moji.App;

internal static partial class NativeSmoke
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint dc, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);

    // RenderTargetBitmap only captures WPF content. Ask Windows for this HWND
    // alone so the screenshot includes its real caption without grabbing the desktop.
    private static void CaptureFrame(Window window, string path)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        using var bitmap = new System.Drawing.Bitmap((int)Math.Round(window.ActualWidth * dpi.DpiScaleX),
            (int)Math.Round(window.ActualHeight * dpi.DpiScaleY), System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using (var g = System.Drawing.Graphics.FromImage(bitmap))
        {
            var dc = g.GetHdc();
            try
            {
                const uint renderFullContent = 2;
                if (!PrintWindow(new WindowInteropHelper(window).Handle, dc, renderFullContent))
                    throw new Exception("Windows could not capture the native frame");
            }
            finally { g.ReleaseHdc(dc); }
        }
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static async Task CheckVersionActions(MainWindow window, SharedEditorView editor, string output)
    {
        var web = editor.Browser.CoreWebView2;
        window.Activate();
        editor.Browser.Focus();
        await Render();
        await web.CallDevToolsProtocolMethodAsync("Runtime.evaluate", Json.Serialize(new {
            expression = "document.querySelector('.moji-copy-version').click()", userGesture = true
        }));
        await Until(() => Clipboard.GetText() == "Hello 世界");
        Task OpenMenu(int index) => Script(editor, $"document.querySelectorAll('.moji-version-more')[{index}].dispatchEvent(new KeyboardEvent('keydown',{{key:'ArrowDown',bubbles:true,cancelable:true}}))");
        await OpenMenu(0);
        if (await web.ExecuteScriptAsync("!!document.querySelector('.moji-delete-version')") != "false")
            throw new Exception("The last prompt version cannot be removed");
        await Script(editor, "Array.from(document.querySelectorAll('.moji-version-menu [role=menuitem]')).find(i=>i.textContent==='创建副本').click()");
        await OpenMenu(1);
        if (await web.ExecuteScriptAsync("document.querySelectorAll('.moji-version-sheet').length===2 && document.querySelectorAll('.moji-version-sheet .tiptap')[1].innerText==='Hello 世界' && !!document.querySelector('.moji-version-menu .moji-delete-version')") != "true")
            throw new Exception("Missing prompt duplicate or version action menu");
        CaptureFrame(window, Path.Combine(output, "prompt-version-menu.png"));
        await Script(editor, "document.querySelector('.moji-delete-version').click()");
        await Script(editor, "document.querySelector('.moji-delete-dialog[open] .confirm').click()");
        if (await web.ExecuteScriptAsync("document.querySelectorAll('.moji-version-sheet').length") != "1")
            throw new Exception("Prompt duplicate was not removed");
    }

    private static async Task CheckFocusMode(MainWindow window, SharedEditorView editor, string output)
    {
        var title = FindNamed<TextBox>(window, "RecordTitle")!;
        var list = FindNamed<ListBox>(window, "RecordList")!;
        var browser = editor.Browser;
        var original = window.RestoreBounds;
        var vm = window.VM;
        var saved = vm.State!;
        var time = Clock.Now;
        Note Sample(string name, string text, int hours) => new()
        {
            NotebookId = vm.View, Title = name, Content = text, CreatedAt = time, UpdatedAt = time - hours * 3600000L
        };
        vm.Change(w => w with { Preferences = w.Preferences with { Theme = "light" },
            Notes = [.. w.Notes.Select(n => n.Id == vm.SelectedId ? n with { Title = "写作草稿" } : n),
            Sample("需求评审", "确认搜索入口和筛选条件的优先级", 2),
            Sample("会议纪要", "周三同步项目进度和待办事项", 4),
            Sample("下周计划", "整理访谈记录，准备原型演示", 6),
            Sample("资料清单", "汇总产品文档与设计文件", 24)] });
        await window.ReadyEditor();
        window.Width = 944; window.Height = 668; window.Left = 20; window.Top = 20;
        await Render();
        CheckRowRules(list);
        window.ToggleRecordPin(((NoteRow)list.Items[3]).Note.Id);
        await Render();
        CaptureFrame(window, Path.Combine(output, "window-before.png"));
        CheckRowRules(list);
        CaptureElement(list, Path.Combine(output, "rows-light.png"));
        var filter = FindNamed<TextBox>(window, "RecordSearch")!;
        filter.Text = "资料清单";
        await Render();
        CheckRowRules(list, single: true);
        filter.Clear();
        await Render();
        CheckRowRules(list);
        var sidebar = window.NotebookSidebar.IsVisible;
        var frame = Frame();
        var text = await browser.CoreWebView2.ExecuteScriptAsync("window.MojiEditor.editor.getHTML()");
        const string exit = "document.querySelector('.moji-focus-bar button[aria-label=退出全屏]')";
        (Rect, Size, WindowState, WindowStyle, ResizeMode, bool) Frame() =>
            (window.RestoreBounds, window.RenderSize, window.WindowState, window.WindowStyle, window.ResizeMode, window.Topmost);

        async Task CheckExpanded()
        {
            await editor.RefreshAppearance();
            await Render();
            var inset = browser.TranslatePoint(new Point(), window.Root);
            if (Frame() != frame || window.WindowStyle == WindowStyle.None || title.IsVisible ||
                window.AppHeader.IsVisible || list.IsVisible || window.NotebookSidebar.IsVisible ||
                Math.Abs(inset.X) > 1 || Math.Abs(inset.Y) > 1 ||
                Math.Abs(browser.ActualWidth - window.Root.ActualWidth) > 1 ||
                Math.Abs(browser.ActualHeight - window.Root.ActualHeight) > 1 ||
                await browser.CoreWebView2.ExecuteScriptAsync($"!!{exit} && !document.fullscreenElement") != "true")
                throw new Exception($"F11 must fill only the client area: {frame} -> {Frame()}, {browser.RenderSize} at {inset} of {window.Root.RenderSize}");
        }

        title.Focus();
        title.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(title), 0, Key.F11)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        await CheckExpanded();
        CaptureFrame(window, Path.Combine(output, "window-expanded.png"));
        await using (var stream = File.Create(Path.Combine(output, "editor-fullscreen.png")))
            await browser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);

        window.Width += 32; window.Height += 26; window.Left += 10; window.Top += 10;
        await Render();
        if (Frame() == frame) throw new Exception("Cannot resize while writing");
        frame = Frame();
        await CheckExpanded();
        await Script(editor, exit + ".click()");
        await Until(() => title.IsVisible);
        if (Frame() != frame || !list.IsVisible || window.NotebookSidebar.IsVisible != sidebar)
            throw new Exception("Leaving focus changed the user's new window placement or pane choices");
        vm.Change(w => w with { Preferences = w.Preferences with { Theme = "dark" } }, "edit");
        await Render();
        CheckRowRules(list);
        CaptureElement(list, Path.Combine(output, "rows-dark.png"));
        CaptureFrame(window, Path.Combine(output, "window-resized.png"));

        window.WindowState = WindowState.Maximized;
        await Render();
        frame = Frame();
        await Script(editor, "document.dispatchEvent(new KeyboardEvent('keydown',{key:'F11',bubbles:true}))");
        await Until(() => !title.IsVisible);
        await CheckExpanded();
        window.Navigate(vm.View, vm.SelectedId);
        var current = await window.ReadyEditor();
        await Render();
        if (Frame() != frame || !title.IsVisible || !ReferenceEquals(browser, current.Browser) ||
            await browser.CoreWebView2.ExecuteScriptAsync($"!!{exit}") != "false" ||
            await browser.CoreWebView2.ExecuteScriptAsync("window.MojiEditor.editor.getHTML()") != text)
            throw new Exception("Navigation lost the maximized frame or the live document");
        window.WindowState = WindowState.Normal;
        window.Width = original.Width; window.Height = original.Height;
        window.Left = original.Left; window.Top = original.Top;
        vm.Change(_ => saved);
        await window.ReadyEditor();
        await Render();
    }

    private static void CheckRowRules(ListBox list, bool single = false)
    {
        var visible = 0;
        foreach (var row in FindAll<ListBoxItem>(list))
        {
            var rule = (Border)row.Template.FindName("rowRule", row);
            var index = list.ItemContainerGenerator.IndexFromContainer(row);
            var betweenPlainRows = index > 0 && !row.IsSelected && !list.SelectedItems.Contains(list.Items[index - 1]);
            if (rule.IsVisible != betweenPlainRows || rule.IsHitTestVisible || rule.Height != 1)
                throw new Exception($"Unexpected reading-list rule at row {index}");
            if (rule.IsVisible) visible++;
        }
        if (single ? list.Items.Count != 1 || visible != 0 : visible < 2)
            throw new Exception($"Unexpected divider count {visible} for {list.Items.Count} records");
    }

    private static async Task CheckWindowThemes(MainWindow window, SharedEditorView editor, string output)
    {
        var vm = window.VM;
        var note = vm.State!.Notes.First(n => n.Id == vm.SelectedId);
        Exception? failure = null;
        _ = Application.Current.Dispatcher.BeginInvoke(new Action(async () =>
        {
            var dialog = window.OwnedWindows.OfType<Window>().Single(w => w.Title == "偏好设置");
            try
            {
                foreach (var palette in ThemeCatalog.All)
                {
                    FindNamed<Button>(dialog, "Theme_" + palette.Id)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Render();
                    if (((SolidColorBrush)Ui.Resource("Ink")).Color != (Color)ColorConverter.ConvertFromString(palette.Colors["Ink"]) ||
                        ((SolidColorBrush)Ui.Resource("OnAccent")).Color != (Color)ColorConverter.ConvertFromString(palette.Colors["OnAccent"]) ||
                        Ui.Palette(vm.State.Preferences).Id != palette.Id ||
                        await editor.Browser.CoreWebView2.ExecuteScriptAsync("document.documentElement.dataset.palette") != Json.Serialize(palette.Id) ||
                        vm.State.Notes.First(n => n.Id == note.Id).Content != note.Content)
                        throw new Exception("Palette did not reach the persistent native/editor surface");
                    CheckCaption(window, palette);
                    CheckCaption(dialog, palette);
                    Capture(window, Path.Combine(output, "theme-" + palette.Id + ".png"));
                    if (palette.Id is "obsidian" or "cloud")
                    {
                        CaptureFrame(dialog, Path.Combine(output, $"settings-{palette.Id}.png"));
                        CaptureFrame(window, Path.Combine(output, $"owner-{palette.Id}.png"));
                    }
                }
                Capture(dialog, Path.Combine(output, "theme-picker.png"));
                FindNamed<Button>(dialog, "Theme_cloud")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Render();
                CheckCaption(window, ThemeCatalog.All.First());
                CheckCaption(dialog, ThemeCatalog.All.First());
            }
            catch (Exception error) { failure = error; }
            finally { dialog.Close(); }
        }), DispatcherPriority.ContextIdle);
        window.SettingsDialog();
        if (failure != null) throw failure;
        await window.ReadyEditor();
        await Render();
    }

    private static void CheckCaption(Window window, AppPalette palette)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || SystemParameters.HighContrast) return;
        var hwnd = new WindowInteropHelper(window).Handle;
        // Some DWM versions only implement the setter for these attributes.
        if (DwmGetWindowAttribute(hwnd, 20, out var dark, sizeof(int)) == 0 && (dark != 0) != palette.Dark)
            throw new Exception($"{window.Title} did not switch its native frame to {palette.Id}");
        var c = (Color)ColorConverter.ConvertFromString(palette.Colors["Bg"]);
        if (DwmGetWindowAttribute(hwnd, 35, out var color, sizeof(int)) == 0 && color != (c.R | (c.G << 8) | (c.B << 16)))
            throw new Exception($"{window.Title} has the wrong caption color for {palette.Id}: {color:X8}");
    }
}
