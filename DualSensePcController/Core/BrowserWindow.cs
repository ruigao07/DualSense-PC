using System.Diagnostics;
using System.IO;

namespace DualSensePcController.Core;

static class BrowserWindow
{
    static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi"
    };

    public static bool IsForeground()
    {
        var hwnd = Native.GetForegroundWindow();
        return hwnd != IntPtr.Zero && Names.Contains(ProcessName(hwnd));
    }

    public static bool OpenOrFocus()
    {
        if (FindLargest("chrome") != IntPtr.Zero)
            return FocusRunning();
        return LaunchChrome() || LaunchDefault();
    }

    public static bool FocusRunning()
    {
        var hwnd = FindLargest("chrome");
        if (hwnd == IntPtr.Zero)
            return false;

        if (Native.IsIconic(hwnd))
            Native.ShowWindow(hwnd, Native.SwRestore);

        var foreground = Native.GetForegroundWindow();
        var foregroundThread = Native.GetWindowThreadProcessId(foreground, out _);
        var thisThread = Native.GetCurrentThreadId();
        var attached = foregroundThread != 0 && foregroundThread != thisThread
            && Native.AttachThreadInput(thisThread, foregroundThread, true);
        try
        {
            Native.ShowWindow(hwnd, Native.SwRestore);
            return Native.SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attached)
                Native.AttachThreadInput(thisThread, foregroundThread, false);
        }
    }

    public static bool LaunchChrome()
    {
        var path = ChromeExecutable();
        if (path is null)
            return false;
        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = false
        });
        return true;
    }

    public static bool LaunchDefault()
    {
        var path = DefaultBrowserExecutable();
        if (path is null || !File.Exists(path))
            return false;
        if (string.Equals(System.IO.Path.GetFileName(path), "explorer.exe", StringComparison.OrdinalIgnoreCase))
            return false;

        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = false
        });
        return true;
    }

    static string? ChromeExecutable()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe")
        };
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe");
        var registered = key?.GetValue(string.Empty) as string;
        return !string.IsNullOrWhiteSpace(registered) && File.Exists(registered) ? registered : null;
    }

    static IntPtr FindLargest(string? only = null)
    {
        IntPtr best = IntPtr.Zero;
        long bestArea = 0;
        Native.EnumWindows((hwnd, _) =>
        {
            if (!Native.IsWindowVisible(hwnd) || Native.GetWindow(hwnd, Native.GwOwner) != IntPtr.Zero)
                return true;
            var name = ProcessName(hwnd);
            if (only is not null)
            {
                if (!string.Equals(name, only, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            else if (!Names.Contains(name))
            {
                return true;
            }
            if (!Native.GetWindowRect(hwnd, out var rect))
                return true;
            long area = (long)(rect.Right - rect.Left) * (rect.Bottom - rect.Top);
            if (area > bestArea)
            {
                bestArea = area;
                best = hwnd;
            }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    static string ProcessName(IntPtr hwnd)
    {
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0)
            return "";
        try
        {
            return Process.GetProcessById((int)pid).ProcessName;
        }
        catch
        {
            return "";
        }
    }

    static string? DefaultBrowserExecutable()
    {
        using var choice = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
        var progId = choice?.GetValue("ProgId") as string;
        if (string.IsNullOrWhiteSpace(progId))
            return null;
        using var commandKey = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(progId + @"\shell\open\command");
        return ExtractExecutable(commandKey?.GetValue(string.Empty) as string);
    }

    static string? ExtractExecutable(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
            return null;
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            return end > 1 ? command[1..end] : null;
        }
        var space = command.IndexOf(' ');
        return space > 0 ? command[..space] : command;
    }
}
