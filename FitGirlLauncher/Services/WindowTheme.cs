using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace FitGirlLauncher.Services;

/// <summary>
/// Dark look for the code-built secondary windows (Steam match picker, screenshot
/// viewer): app background/text/font on the root, plus a dark native title bar via
/// DWM so they don't show a white Windows caption. The main window draws its own
/// title bar instead (see MainWindow.xaml).
/// </summary>
public static class WindowTheme
{
    // DWMWA_USE_IMMERSIVE_DARK_MODE: 20 on Windows 10 20H1+ and Windows 11, 19 on older 10 builds.
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeOld = 19;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void ApplyDark(Window window)
    {
        if (Application.Current.TryFindResource("BgBrush") is Brush bg)
            window.Background = bg;
        if (Application.Current.TryFindResource("TextBrush") is Brush text)
            window.Foreground = text;
        window.FontFamily = new FontFamily("Segoe UI");
        window.FontSize = 13;
        try
        {
            window.Icon = new System.Windows.Media.Imaging.BitmapImage(
                new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute));
        }
        catch
        {
            // Icon is cosmetic — never let it stop a window from opening.
        }

        window.SourceInitialized += (_, _) => UseDarkTitleBar(window);
    }

    public static void UseDarkTitleBar(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            var on = 1;
            if (DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkModeOld, ref on, sizeof(int));
        }
        catch
        {
            // Older Windows without the attribute: keep the default title bar.
        }
    }
}
