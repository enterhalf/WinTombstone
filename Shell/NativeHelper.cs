using System.Runtime.InteropServices;

namespace WinTombstone;

internal static class NativeHelper
{
    [DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(nint hwnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, uint attribute, in int value, uint size);

    internal static void SetWindowMotion(nint window, bool enabled)
    {
        int disabled = enabled ? 0 : 1;
        _ = DwmSetWindowAttribute(window, 3, in disabled, sizeof(int));
    }
}
