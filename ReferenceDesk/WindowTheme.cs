using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
namespace ReferenceDesk;
internal static class WindowTheme
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    public static void Apply(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window) return;
        window.Icon ??= App.BrandIcon;
        window.SetResourceReference(FrameworkElement.StyleProperty, typeof(Window));
        int enabled = 1;
        DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20, ref enabled, 4);
    }
}
