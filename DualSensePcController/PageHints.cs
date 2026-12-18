using System.Text;
using System.Windows.Automation;
using DualSensePcController.Core;

namespace DualSensePcController;

static class PageHints
{
    public static bool TryTarget(out string name)
    {
        var hit = Inspect();
        name = hit.OnTarget ? hit.DisplayName : "";
        return hit.OnTarget;
    }

    public static SurfaceHit Inspect()
    {
        try
        {
            var cursor = System.Windows.Forms.Cursor.Position;
            var element = AutomationElement.FromPoint(new System.Windows.Point(cursor.X, cursor.Y));
            var hwnd = RootOf(element);
            if (hwnd == IntPtr.Zero)
                hwnd = Native.GetAncestor(Native.GetForegroundWindow(), 2);
            var process = ProcessName(hwnd);
            var className = ClassName(hwnd);
            var self = IsSelf(hwnd, process);
            var target = Climb(element);
            var onTarget = target is not null && Fits(target) && !self;
            var controlType = "";
            var controlName = "";
            var display = "";
            if (onTarget && target is not null)
            {
                controlType = ShortType(target.Current.ControlType.ProgrammaticName);
                controlName = target.Current.Name ?? "";
                if (controlName.Length > 80)
                    controlName = controlName[..80];
                display = controlName.Length > 22 ? controlName[..22] : controlName;
            }

            var editable = !self && IsTextBox(element);
            return new SurfaceHit(process, className, controlType, controlName, display, onTarget, self, editable);
        }
        catch
        {
            return SurfaceHit.None;
        }
    }

    static IntPtr RootOf(AutomationElement? element)
    {
        try
        {
            var handle = element?.Current.NativeWindowHandle ?? 0;
            if (handle == 0)
                return IntPtr.Zero;
            return Native.GetAncestor(new IntPtr(handle), 2);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    static bool IsSelf(IntPtr hwnd, string process)
    {
        if (process.Equals("DualSensePcController", StringComparison.OrdinalIgnoreCase)
            || process.Equals("DualSensePcInput", StringComparison.OrdinalIgnoreCase))
            return true;
        if (hwnd == IntPtr.Zero)
            return false;
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        return pid == (uint)Environment.ProcessId;
    }

    static string ProcessName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return "";
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0)
            return "";
        try
        {
            return System.Diagnostics.Process.GetProcessById((int)pid).ProcessName;
        }
        catch
        {
            return "";
        }
    }

    static string ClassName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return "";
        var buffer = new StringBuilder(256);
        return Native.GetClassName(hwnd, buffer, buffer.Capacity) == 0 ? "" : buffer.ToString();
    }

    static string ShortType(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return "";
        var dot = name.LastIndexOf('.');
        return dot >= 0 ? name[(dot + 1)..] : name;
    }

    public static bool IsInputAt(int x, int y)
    {
        try
        {
            var element = AutomationElement.FromPoint(new System.Windows.Point(x, y));
            var hwnd = RootOf(element);
            if (hwnd == IntPtr.Zero)
                hwnd = Native.GetAncestor(Native.GetForegroundWindow(), 2);
            if (IsSelf(hwnd, ProcessName(hwnd)))
                return false;
            return IsTextBox(element);
        }
        catch
        {
            return false;
        }
    }

    static bool IsTextBox(AutomationElement? element)
    {
        for (var i = 0; element is not null && i < 3; i++)
        {
            try
            {
                var type = element.Current.ControlType;
                if (type == ControlType.Edit || type == ControlType.Spinner)
                    return true;
                if (type == ControlType.Document)
                {
                    var rect = element.Current.BoundingRectangle;
                    return !rect.IsEmpty && rect.Width is > 12 and < 880 && rect.Height is > 12 and < 240;
                }
            }
            catch
            {
                return false;
            }

            element = TreeWalker.ControlViewWalker.GetParent(element);
        }

        return false;
    }

    static AutomationElement? Climb(AutomationElement? element)
    {
        for (var i = 0; element is not null && i < 8; i++)
        {
            var type = element.Current.ControlType;
            if (type == ControlType.Hyperlink || type == ControlType.Button || type == ControlType.SplitButton)
                return element;
            if (element.TryGetCurrentPattern(InvokePattern.Pattern, out _))
                return element;
            element = TreeWalker.ControlViewWalker.GetParent(element);
        }

        return null;
    }

    static bool Fits(AutomationElement element)
    {
        var rect = element.Current.BoundingRectangle;
        return !rect.IsEmpty && rect.Width is > 8 and < 640 && rect.Height is > 8 and < 220;
    }
}
