using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Moji.App;

// Monitor bounds and HWND placement stay in Win32 coordinates, including
// on secondary displays with a different DPI or a negative screen origin.
internal sealed class FullScreenWindow
{
    private readonly Window window;
    private readonly nint handle;
    private readonly WindowStyle style;
    private readonly ResizeMode resizeMode;
    private readonly double minWidth, minHeight;
    private WindowPlacement placement = new() { Length = Marshal.SizeOf<WindowPlacement>() };

    private FullScreenWindow(Window window)
    {
        this.window = window;
        handle = new WindowInteropHelper(window).Handle;
        style = window.WindowStyle;
        resizeMode = window.ResizeMode;
        minWidth = window.MinWidth;
        minHeight = window.MinHeight;
    }

    public static FullScreenWindow? Enter(Window window)
    {
        const int nearest = 2, noZOrder = 0x0004, frameChanged = 0x0020;
        var saved = new FullScreenWindow(window);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetWindowPlacement(saved.handle, ref saved.placement) ||
            !GetMonitorInfo(MonitorFromWindow(saved.handle, nearest), ref info)) return null;

        window.WindowState = WindowState.Normal;
        window.MinHeight = window.MinWidth = 0;
        window.WindowStyle = WindowStyle.None;
        window.ResizeMode = ResizeMode.NoResize;
        var screen = info.Monitor;
        if (SetWindowPos(saved.handle, 0, screen.Left, screen.Top, screen.Right - screen.Left,
            screen.Bottom - screen.Top, noZOrder | frameChanged)) return saved;
        saved.Restore();
        return null;
    }

    public void Restore()
    {
        window.WindowStyle = style;
        window.ResizeMode = resizeMode;
        window.MinWidth = minWidth;
        window.MinHeight = minHeight;
        // Restore both the show state and the pre-maximize rectangle. Windows
        // adjusts an off-screen placement if a monitor has been disconnected.
        if (!SetWindowPlacement(handle, ref placement)) window.WindowState = WindowState.Maximized;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Bounds { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Bounds Monitor, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct WindowPlacement
    {
        public int Length, Flags, ShowCommand;
        public System.Drawing.Point MinPosition, MaxPosition;
        public Bounds NormalPosition;
    }

    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, int flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(nint window, ref WindowPlacement placement);
    [DllImport("user32.dll")] private static extern bool SetWindowPlacement(nint window, ref WindowPlacement placement);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, int flags);
}
