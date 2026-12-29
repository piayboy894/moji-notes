using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Moji.App;

// WPF brushes only paint the client area. Keep the native frame (including
// snap layouts, hit testing and caption buttons) and theme its HWND separately.
internal static class WindowCaption
{
    private enum Attribute
    {
        LegacyDarkMode = 19, ImmersiveDarkMode = 20,
        CornerPreference = 33, BorderColor = 34, CaptionColor = 35, TextColor = 36
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, Attribute attribute, ref int value, int size);

    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static extern nint DefWindowProc(nint hwnd, uint message, nint wParam, nint lParam);

    public static void Attach(Window window) => window.SourceInitialized += (_, _) => Apply(window);

    public static void Apply(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0 || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)) return;
        var palette = Ui.CurrentPalette;
        var highContrast = SystemParameters.HighContrast;
        var dark = palette.Dark && !highContrast ? 1 : 0;
        bool Set(Attribute attribute, int value) => DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int)) >= 0;

        // Windows 10 1809/1903/1909 used a different attribute number.
        var mode = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985)
            ? Attribute.ImmersiveDarkMode : Attribute.LegacyDarkMode;
        var applied = Set(mode, dark);
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            int ColorRef(string key)
            {
                if (highContrast) return -1; // DWMWA_COLOR_DEFAULT
                var color = (Color)ColorConverter.ConvertFromString(palette.Colors[key]);
                return color.R | (color.G << 8) | (color.B << 16);
            }

            Set(Attribute.CornerPreference, 2);
            Set(Attribute.BorderColor, ColorRef("Line"));
            // Fall back to the system's matched foreground and background as a pair.
            if (!Set(Attribute.CaptionColor, ColorRef("Bg")) || !Set(Attribute.TextColor, ColorRef("Ink")))
            {
                Set(Attribute.CaptionColor, -1);
                Set(Attribute.TextColor, -1);
            }
        }
        else if (applied && window.IsVisible)
        {
            // Windows 10 caches the caption until the next non-client activation.
            // Repaint just the frame without transferring focus or moving the window.
            const uint wmNcActivate = 0x0086;
            var active = window.IsActive ? 1 : 0;
            DefWindowProc(hwnd, wmNcActivate, 1 - active, 0);
            DefWindowProc(hwnd, wmNcActivate, active, 0);
        }
    }
}
