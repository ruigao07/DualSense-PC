using System.Runtime.InteropServices;
using System.Text;

namespace DualSensePcController.Core;

static class KeyboardInset
{
    const uint GaRoot = 2;
    const uint SwpNoZOrder = 0x0004;
    const uint SwpFrameChanged = 0x0020;
    const int SwShowNormal = 1;
    const int MinHeight = 160;

    static bool held;
    static IntPtr windowHwnd;
    static WINDOWPLACEMENT savedPlacement;
    static bool wasMaximized;

    public static void Apply(IntPtr focusTarget, IntPtr keyboardHwnd, int keyboardTop, System.Drawing.Rectangle screenBounds, bool primary)
    {
        try
        {
            if (held || keyboardTop <= screenBounds.Top + MinHeight)
                return;
            ShrinkOnce(focusTarget, keyboardHwnd, keyboardTop, screenBounds);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("键盘腾空失败: " + ex.Message);
        }
    }

    public static void Release()
    {
        if (!held)
            return;
        held = false;
        var hwnd = windowHwnd;
        windowHwnd = IntPtr.Zero;
        try
        {
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd))
                return;
            if (wasMaximized)
                SetWindowPlacement(hwnd, ref savedPlacement);
            else
                Native.SetWindowPos(
                    hwnd,
                    IntPtr.Zero,
                    savedPlacement.rcNormalPosition.Left,
                    savedPlacement.rcNormalPosition.Top,
                    savedPlacement.rcNormalPosition.Right - savedPlacement.rcNormalPosition.Left,
                    savedPlacement.rcNormalPosition.Bottom - savedPlacement.rcNormalPosition.Top,
                    Native.SwpNoActivate | SwpNoZOrder);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("键盘腾空还原失败: " + ex.Message);
        }
        finally
        {
            wasMaximized = false;
        }
    }

    static void ShrinkOnce(IntPtr candidate, IntPtr keyboardHwnd, int keyboardTop, System.Drawing.Rectangle screenBounds)
    {
        if (candidate == IntPtr.Zero)
            return;
        var root = Native.GetAncestor(candidate, GaRoot);
        if (root == IntPtr.Zero)
            root = candidate;
        if (root == keyboardHwnd || !Native.IsWindow(root) || !Native.IsWindowVisible(root) || Native.IsIconic(root))
            return;

        var name = new StringBuilder(64);
        Native.GetClassName(root, name, name.Capacity);
        if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd")
            return;

        if (!Native.GetWindowRect(root, out var rect))
            return;
        var midX = (rect.Left + rect.Right) / 2;
        var midY = (rect.Top + rect.Bottom) / 2;
        if (!screenBounds.Contains(midX, midY))
            return;

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width < 80 || height < MinHeight || rect.Bottom <= keyboardTop + 4)
            return;

        var newHeight = Math.Max(MinHeight, keyboardTop - rect.Top);
        if (newHeight >= height - 4)
            return;

        var placement = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(root, ref placement))
            return;

        wasMaximized = Native.IsZoomed(root) || placement.showCmd == 3;
        savedPlacement = placement;
        if (!wasMaximized)
        {
            savedPlacement.rcNormalPosition = rect;
            Native.SetWindowPos(
                root,
                IntPtr.Zero,
                rect.Left,
                rect.Top,
                width,
                newHeight,
                Native.SwpNoActivate | SwpNoZOrder);
        }
        else
        {
            var origin = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea
                ?? System.Drawing.Rectangle.Empty;
            var next = placement;
            next.length = placement.length;
            next.showCmd = SwShowNormal;
            next.rcNormalPosition = new Native.RECT
            {
                Left = rect.Left - origin.Left,
                Top = rect.Top - origin.Top,
                Right = rect.Left - origin.Left + width,
                Bottom = rect.Top - origin.Top + newHeight
            };
            if (!SetWindowPlacement(root, ref next))
                return;
            Native.SetWindowPos(
                root,
                IntPtr.Zero,
                rect.Left,
                rect.Top,
                width,
                newHeight,
                Native.SwpNoActivate | SwpNoZOrder | SwpFrameChanged);
        }

        windowHwnd = root;
        held = true;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WINDOWPLACEMENT
    {
        public int length;
        public int flags;
        public int showCmd;
        public int minX;
        public int minY;
        public int maxX;
        public int maxY;
        public Native.RECT rcNormalPosition;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);
}
