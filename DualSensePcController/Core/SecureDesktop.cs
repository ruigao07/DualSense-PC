using System.Runtime.InteropServices;
using System.Text;

namespace DualSensePcController.Core;

public static class SecureDesktop
{
    const uint DesktopReadObjects = 0x0001;
    const int UoiName = 2;

    public static bool IsSecureName(string? name) =>
        !string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase);

    public static bool IsActive()
    {
        var desktop = OpenInputDesktop(0, false, DesktopReadObjects);
        if (desktop == IntPtr.Zero)
            return true;
        try
        {
            return IsSecureName(NameOf(desktop));
        }
        finally
        {
            CloseDesktop(desktop);
        }
    }

    public static string ThreadDesktopName()
    {
        var desktop = GetThreadDesktop(GetCurrentThreadId());
        return desktop == IntPtr.Zero ? "" : NameOf(desktop);
    }

    public static InputAttachment EnterInput()
    {
        const uint desktopAll = 0x01FF;
        var input = OpenInputDesktop(0, false, desktopAll);
        if (input == IntPtr.Zero)
            return InputAttachment.Fail();
        if (!IsSecureName(NameOf(input)))
        {
            CloseDesktop(input);
            return InputAttachment.Ready();
        }

        var previous = GetThreadDesktop(GetCurrentThreadId());
        if (previous == IntPtr.Zero || !SetThreadDesktop(input))
        {
            CloseDesktop(input);
            return InputAttachment.Fail();
        }

        return InputAttachment.Switched(previous, input);
    }

    static string NameOf(IntPtr desktop)
    {
        var buffer = new StringBuilder(128);
        return GetUserObjectInformation(desktop, UoiName, buffer, buffer.Capacity, out _)
            ? buffer.ToString()
            : "";
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint desiredAccess);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetUserObjectInformation(IntPtr hObj, int index, StringBuilder info, int length, out int needed);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr GetThreadDesktop(uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetThreadDesktop(IntPtr desktop);

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();
}

public readonly struct InputAttachment : IDisposable
{
    readonly IntPtr previous;
    readonly IntPtr opened;
    readonly bool switched;

    InputAttachment(bool blocked, bool switched, IntPtr previous, IntPtr opened)
    {
        Blocked = blocked;
        this.switched = switched;
        this.previous = previous;
        this.opened = opened;
    }

    public bool Blocked { get; }

    public static InputAttachment Fail() => new(true, false, IntPtr.Zero, IntPtr.Zero);

    public static InputAttachment Ready() => new(false, false, IntPtr.Zero, IntPtr.Zero);

    public static InputAttachment Switched(IntPtr previous, IntPtr opened) => new(false, true, previous, opened);

    public void Dispose()
    {
        if (switched && previous != IntPtr.Zero)
            SetThreadDesktop(previous);
        if (opened != IntPtr.Zero)
            CloseDesktop(opened);
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetThreadDesktop(IntPtr desktop);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool CloseDesktop(IntPtr desktop);
}
