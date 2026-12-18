using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace DualSensePcController.Core;

public static class KeyboardLayouts
{
    const uint WmInputLangRequest = 0x0050;

    static readonly ushort[] TopKeys = { 0x51, 0x57, 0x45, 0x52, 0x54, 0x59, 0x55, 0x49, 0x4F, 0x50 };
    static readonly ushort[] HomeKeys = { 0x41, 0x53, 0x44, 0x46, 0x47, 0x48, 0x4A, 0x4B, 0x4C };
    static readonly ushort[] BottomKeys = { 0x5A, 0x58, 0x43, 0x56, 0x42, 0x4E, 0x4D };
    static readonly string[] TopFallback = { "q", "w", "e", "r", "t", "y", "u", "i", "o", "p" };
    static readonly string[] HomeFallback = { "a", "s", "d", "f", "g", "h", "j", "k", "l" };
    static readonly string[] BottomFallback = { "z", "x", "c", "v", "b", "n", "m" };

    public readonly record struct KeyFace(string Text, ushort VirtualKey);

    public readonly record struct Layout(
        IntPtr Handle,
        string Label,
        string Language,
        bool Ime,
        KeyFace[] Top,
        KeyFace[] Home,
        KeyFace[] Bottom,
        KeyFace[] TopShift,
        KeyFace[] HomeShift,
        KeyFace[] BottomShift);

    public static int NextIndex(int count, int current)
    {
        if (count <= 1)
            return 0;
        if (current < 0 || current >= count)
            return 0;
        return (current + 1) % count;
    }

    public static Layout Current() => Resolve(IntPtr.Zero);

    public static Layout Resolve(IntPtr chosen)
    {
        var list = Read();
        if (chosen != IntPtr.Zero)
        {
            foreach (var layout in list)
            {
                if (layout.Handle == chosen)
                    return layout;
            }
        }

        var active = CurrentHandle();
        foreach (var layout in list)
        {
            if (layout.Handle == active)
                return layout;
        }

        return list[0];
    }

    public static Layout ActivateNext(IntPtr current)
    {
        var list = Read();
        var handle = current == IntPtr.Zero ? CurrentHandle() : current;
        var index = 0;
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Handle != handle)
                continue;
            index = i;
            break;
        }

        var next = list[NextIndex(list.Count, index)];
        var hwnd = Native.GetForegroundWindow();
        if (hwnd != IntPtr.Zero && next.Handle != IntPtr.Zero)
            PostMessage(hwnd, WmInputLangRequest, IntPtr.Zero, next.Handle);
        return next;
    }

    public static string ShortName(int lcid)
    {
        try
        {
            var culture = CultureInfo.GetCultureInfo(lcid);
            return culture.TwoLetterISOLanguageName switch
            {
                "zh" => "中文",
                "en" => "EN",
                "ja" => "JP",
                "ko" => "KO",
                "fr" => "FR",
                "de" => "DE",
                "ru" => "RU",
                "es" => "ES",
                var other => other.ToUpperInvariant()
            };
        }
        catch (CultureNotFoundException)
        {
            return "EN";
        }
    }

    static List<Layout> Read()
    {
        var count = GetKeyboardLayoutList(0, null);
        if (count <= 0)
            return new List<Layout> { English() };
        var buffer = new IntPtr[count];
        count = GetKeyboardLayoutList(buffer.Length, buffer);
        var list = new List<Layout>();
        for (var i = 0; i < count; i++)
        {
            if (buffer[i] != IntPtr.Zero)
                list.Add(Describe(buffer[i]));
        }

        return list.Count == 0 ? new List<Layout> { English() } : list;
    }

    static Layout English() => Describe(IntPtr.Zero);

    static Layout Describe(IntPtr handle)
    {
        var value = handle == IntPtr.Zero ? 0u : unchecked((uint)handle.ToInt64());
        var lcid = (int)(value & 0xFFFF);
        var language = "en";
        try
        {
            if (lcid != 0)
                language = CultureInfo.GetCultureInfo(lcid).TwoLetterISOLanguageName;
        }
        catch (CultureNotFoundException)
        {
            language = "en";
        }

        var ime = handle != IntPtr.Zero && (value >> 16) != (value & 0xFFFF);
        return new Layout(
            handle,
            lcid == 0 ? "EN" : ShortName(lcid),
            language,
            ime,
            Faces(TopKeys, TopFallback, handle, false),
            Faces(HomeKeys, HomeFallback, handle, false),
            Faces(BottomKeys, BottomFallback, handle, false),
            Faces(TopKeys, TopFallback, handle, true),
            Faces(HomeKeys, HomeFallback, handle, true),
            Faces(BottomKeys, BottomFallback, handle, true));
    }

    static KeyFace[] Faces(ushort[] keys, string[] fallback, IntPtr handle, bool shift)
    {
        var faces = new KeyFace[keys.Length];
        for (var i = 0; i < keys.Length; i++)
            faces[i] = new KeyFace(Glyph(keys[i], handle, shift, fallback[i]), keys[i]);
        return faces;
    }

    static string Glyph(uint virtualKey, IntPtr handle, bool shift, string fallback)
    {
        var plain = shift && fallback.Length == 1 ? fallback.ToUpperInvariant() : fallback;
        if (handle == IntPtr.Zero)
            return plain;
        var state = new byte[256];
        if (shift)
            state[0x10] = 0x80;
        var scan = Native.MapVirtualKey(virtualKey, 0);
        var buffer = new StringBuilder(8);
        var count = ToUnicodeEx(virtualKey, scan, state, buffer, buffer.Capacity, 4, handle);
        if (count <= 0)
            return plain;
        var text = buffer.ToString();
        if (text.Length > count)
            text = text[..count];
        if (text.Length == 0 || char.IsControl(text[0]))
            return plain;
        return text.Length == 1 ? text : text[..1];
    }

    static IntPtr CurrentHandle()
    {
        var hwnd = Native.GetForegroundWindow();
        var thread = hwnd == IntPtr.Zero ? 0u : Native.GetWindowThreadProcessId(hwnd, out _);
        var layout = GetKeyboardLayout(thread);
        return layout == IntPtr.Zero ? GetKeyboardLayout(0) : layout;
    }

    [DllImport("user32.dll")]
    static extern int GetKeyboardLayoutList(int count, IntPtr[]? list);

    [DllImport("user32.dll")]
    static extern IntPtr GetKeyboardLayout(uint threadId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int ToUnicodeEx(uint virtualKey, uint scanCode, byte[] keyState, StringBuilder buffer, int bufferSize, uint flags, IntPtr layout);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
}
