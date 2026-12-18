using System.Runtime.InteropServices;

namespace DualSensePcController.Core;

static class MouseSender
{
    static readonly object Gate = new();
    static long clickMs;
    static int clickX;
    static int clickY;
    static bool held;
    static int remainX;
    static int remainY;

    public static long LastDriveMs;
    public static long LastPointerMs;

    public static void MovePixels(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
            return;
        Note();
        Volatile.Write(ref LastPointerMs, Environment.TickCount64);
        Send(dx, dy, 0, Native.MouseMove);
    }

    public static void Note() => Volatile.Write(ref LastDriveMs, Environment.TickCount64);

    public static void Move(int touchDx, int touchDy)
    {
        var width = Math.Max(Native.GetSystemMetrics(0), 1);
        var height = Math.Max(Native.GetSystemMetrics(1), 1);
        int dx;
        int dy;
        lock (Gate)
        {
            remainX += touchDx * width * 3;
            remainY += touchDy * height * 3;
            dx = remainX / (1920 * 2);
            dy = remainY / (1080 * 2);
            remainX -= dx * 1920 * 2;
            remainY -= dy * 1080 * 2;
        }

        if (dx != 0 || dy != 0)
        {
            Note();
            Volatile.Write(ref LastPointerMs, Environment.TickCount64);
            Send(dx, dy, 0, Native.MouseMove);
        }
    }

    public static void Button(bool down)
    {
        lock (Gate)
        {
            if (down)
            {
                if (held)
                    return;
                held = true;
            }
            else if (held)
            {
                held = false;
            }
            else
            {
                return;
            }
        }

        Note();
        if (down)
            MarkClick();
        Send(0, 0, 0, down ? Native.MouseLeftDown : Native.MouseLeftUp);
    }

    public static void Wheel(int notches) => Wheel(notches, Native.MouseWheel);

    public static void WheelHorizontal(int notches) => Wheel(notches, Native.MouseHWheel);

    public static void ReleaseIfHeld() => Button(false);

    public static void Tap(MouseKey button)
    {
        switch (button)
        {
            case MouseKey.Left:
                Click(Native.MouseLeftDown, Native.MouseLeftUp, 0);
                break;
            case MouseKey.Right:
                Click(Native.MouseRightDown, Native.MouseRightUp, 0);
                break;
            case MouseKey.Middle:
                Click(Native.MouseMiddleDown, Native.MouseMiddleUp, 0);
                break;
            case MouseKey.X1:
                Click(Native.MouseXDown, Native.MouseXUp, 1);
                break;
            case MouseKey.X2:
                Click(Native.MouseXDown, Native.MouseXUp, 2);
                break;
            case MouseKey.WheelUp:
                Wheel(1);
                break;
            case MouseKey.WheelDown:
                Wheel(-1);
                break;
        }
    }

    static void Click(uint down, uint up, int data)
    {
        Note();
        if (down == Native.MouseLeftDown && data == 0)
            MarkClick();
        Send(0, 0, data, down);
        Send(0, 0, data, up);
    }

    public static bool TryTakeClick(out int x, out int y, int withinMs)
    {
        x = 0;
        y = 0;
        var at = Volatile.Read(ref clickMs);
        if (at == 0 || Environment.TickCount64 - at > withinMs)
            return false;
        if (Interlocked.Exchange(ref clickMs, 0) != at)
            return false;
        x = Volatile.Read(ref clickX);
        y = Volatile.Read(ref clickY);
        return true;
    }

    static void MarkClick()
    {
        var point = System.Windows.Forms.Cursor.Position;
        Volatile.Write(ref clickX, point.X);
        Volatile.Write(ref clickY, point.Y);
        Volatile.Write(ref clickMs, Environment.TickCount64);
    }

    static void Wheel(int notches, uint flag)
    {
        if (notches == 0)
            return;
        Note();
        Send(0, 0, notches * Native.WheelDelta, flag);
    }

    static void Send(int dx, int dy, int data, uint flags)
    {
        var input = new Native.INPUT
        {
            type = Native.InputMouse,
            U = new Native.InputUnion
            {
                mi = new Native.MOUSEINPUT
                {
                    dx = dx,
                    dy = dy,
                    mouseData = (uint)data,
                    dwFlags = flags
                }
            }
        };
        Native.SendInput(1, new[] { input }, Marshal.SizeOf<Native.INPUT>());
    }
}
