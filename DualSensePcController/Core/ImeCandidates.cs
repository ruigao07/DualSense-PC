using System.Runtime.InteropServices;

namespace DualSensePcController.Core;

static class ImeCandidates
{
    public static IReadOnlyList<string> Read(IntPtr hwnd)
    {
        try
        {
            var target = FocusWindow(hwnd);
            if (target == IntPtr.Zero)
                return Array.Empty<string>();
            var ctx = target;
            var himc = ImmGetContext(ctx);
            if (himc == IntPtr.Zero && hwnd != IntPtr.Zero && hwnd != ctx)
            {
                ctx = hwnd;
                himc = ImmGetContext(ctx);
            }

            if (himc == IntPtr.Zero)
                return Array.Empty<string>();
            try
            {
                var size = ImmGetCandidateListW(himc, 0, IntPtr.Zero, 0);
                if (size == 0)
                    return Array.Empty<string>();
                var buffer = Marshal.AllocHGlobal((int)size);
                try
                {
                    if (ImmGetCandidateListW(himc, 0, buffer, size) == 0)
                        return Array.Empty<string>();
                    return Parse(buffer, (int)size);
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                ImmReleaseContext(ctx, himc);
            }
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    static IntPtr FocusWindow(IntPtr fallback)
    {
        if (fallback == IntPtr.Zero)
            return IntPtr.Zero;
        var tid = Native.GetWindowThreadProcessId(fallback, out _);
        var info = new GuiThreadInfo { CbSize = Marshal.SizeOf<GuiThreadInfo>() };
        if (tid == 0 || !GetGUIThreadInfo(tid, ref info))
            return fallback;
        if (info.HwndFocus != IntPtr.Zero)
            return info.HwndFocus;
        if (info.HwndActive != IntPtr.Zero)
            return info.HwndActive;
        return fallback;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct GuiThreadInfo
    {
        public int CbSize;
        public int Flags;
        public IntPtr HwndActive;
        public IntPtr HwndFocus;
        public IntPtr HwndCapture;
        public IntPtr HwndMenuOwner;
        public IntPtr HwndMoveSize;
        public IntPtr HwndCaret;
        public Native.RECT RcCaret;
    }

    [DllImport("user32.dll")]
    static extern bool GetGUIThreadInfo(uint idThread, ref GuiThreadInfo pgui);

    static IReadOnlyList<string> Parse(IntPtr buffer, int size)
    {
        if (size < 24)
            return Array.Empty<string>();
        var count = Marshal.ReadInt32(buffer, 8);
        var pageStart = Marshal.ReadInt32(buffer, 16);
        var pageSize = Marshal.ReadInt32(buffer, 20);
        if (count <= 0)
            return Array.Empty<string>();
        if (pageSize <= 0)
            pageSize = Math.Min(count, 9);
        var start = Math.Clamp(pageStart, 0, count - 1);
        var end = Math.Min(count, start + pageSize);
        var list = new List<string>(end - start);
        for (var i = start; i < end; i++)
        {
            var offset = Marshal.ReadInt32(buffer, 24 + i * 4);
            if (offset <= 0 || offset >= size)
                continue;
            var text = Marshal.PtrToStringUni(IntPtr.Add(buffer, offset));
            if (!string.IsNullOrWhiteSpace(text))
                list.Add(text.Trim());
        }

        return list;
    }

    [DllImport("imm32.dll")]
    static extern IntPtr ImmGetContext(IntPtr hWnd);

    [DllImport("imm32.dll")]
    static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr hIMC);

    [DllImport("imm32.dll", CharSet = CharSet.Unicode)]
    static extern uint ImmGetCandidateListW(IntPtr hIMC, uint deIndex, IntPtr lpCandList, uint dwBufLen);

    [DllImport("imm32.dll", CharSet = CharSet.Unicode)]
    static extern int ImmGetCompositionStringW(IntPtr hIMC, uint dwIndex, byte[]? lpBuf, int dwBufLen);
}
