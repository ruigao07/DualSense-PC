using System.Diagnostics;
using System.Text;
using Forms = System.Windows.Forms;

namespace DualSensePcController.Core;

public static class GameRules
{
    public static bool IsPaused(bool fullscreenGame, nint foreground, nint wokenFor) =>
        fullscreenGame && foreground != 0 && foreground != wokenFor;

    public static bool IsGame(bool exclusiveFullscreen, bool borderlessFullscreen, bool excluded) =>
        !excluded && (exclusiveFullscreen || borderlessFullscreen);

    public static bool LooksBorderless(int style, bool coversMonitor)
    {
        if (!coversMonitor)
            return false;
        const int caption = 0x00C00000;
        return (style & caption) == 0;
    }

    public static bool IsShellOrBrowser(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
            return true;
        return Excluded.Contains(processName);
    }

    static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost",
        "ApplicationFrameHost", "SystemSettings", "TextInputHost", "LockApp", "LogonUI",
        "dwm", "csrss", "sihost", "taskhostw", "RuntimeBroker", "WidgetService", "Widgets",
        "PhoneExperienceHost", "DualSensePcController", "DualSensePcInput",
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "msedgewebview2"
    };
}

public static class GameWatch
{
    const int GwlStyle = -16;
    const uint GaRoot = 2;
    const int Exclusive = 3;

    public static bool IsFullscreen(out nint hwnd)
    {
        hwnd = Native.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return false;
        hwnd = Native.GetAncestor(hwnd, GaRoot);
        if (hwnd == IntPtr.Zero)
            return false;
        var className = ClassName(hwnd);
        if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
            return false;
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == (uint)Environment.ProcessId)
            return false;
        string name;
        try
        {
            name = Process.GetProcessById((int)pid).ProcessName;
        }
        catch
        {
            return false;
        }

        var excluded = GameRules.IsShellOrBrowser(name);
        var exclusive = QueryExclusive();
        var borderless = GameRules.LooksBorderless(Style(hwnd), CoversMonitor(hwnd));
        return GameRules.IsGame(exclusive, borderless, excluded);
    }

    static bool QueryExclusive()
    {
        try
        {
            return Native.SHQueryUserNotificationState(out var state) == 0 && state == Exclusive;
        }
        catch
        {
            return false;
        }
    }

    static int Style(nint hwnd) => (int)Native.GetWindowLongPtr(hwnd, GwlStyle).ToInt64();

    static bool CoversMonitor(nint hwnd)
    {
        if (!Native.GetWindowRect(hwnd, out var rect))
            return false;
        var screen = Forms.Screen.FromHandle(hwnd).Bounds;
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        return width >= screen.Width - 4
            && height >= screen.Height - 4
            && rect.Left <= screen.Left + 4
            && rect.Top <= screen.Top + 4;
    }

    static string ClassName(nint hwnd)
    {
        var buffer = new StringBuilder(256);
        return Native.GetClassName(hwnd, buffer, buffer.Capacity) == 0 ? "" : buffer.ToString();
    }
}
