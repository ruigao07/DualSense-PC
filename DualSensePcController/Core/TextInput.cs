using System.Runtime.InteropServices;

namespace DualSensePcController.Core;

static class TextInput
{
    public const uint Unicode = 0x0004;
    const ushort Return = 0x0D;

    public static Native.INPUT[] Characters(string text)
    {
        if (string.IsNullOrEmpty(text))
            return Array.Empty<Native.INPUT>();
        if (text.Length > 256)
            text = text[..256];
        var list = new List<Native.INPUT>(text.Length * 2);
        foreach (var ch in text)
        {
            if (ch == '\r')
                continue;
            if (ch == '\n')
            {
                list.Add(Key(Return, false));
                list.Add(Key(Return, true));
                continue;
            }

            list.Add(Character(ch, false));
            list.Add(Character(ch, true));
        }

        return list.ToArray();
    }

    public static Native.INPUT[] Tap(ushort virtualKey)
    {
        if (virtualKey == 0)
            return Array.Empty<Native.INPUT>();
        return new[] { Key(virtualKey, false), Key(virtualKey, true) };
    }

    public static void Send(Native.INPUT[] inputs)
    {
        if (inputs.Length == 0)
            return;
        Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Native.INPUT>());
    }

    static Native.INPUT Character(char value, bool up) => new()
    {
        type = Native.InputKeyboard,
        U = new Native.InputUnion
        {
            ki = new Native.KEYBDINPUT
            {
                wScan = value,
                dwFlags = Unicode | (up ? Native.KeyUp : 0)
            }
        }
    };

    static Native.INPUT Key(ushort virtualKey, bool up)
    {
        var flags = up ? Native.KeyUp : 0u;
        return new Native.INPUT
        {
            type = Native.InputKeyboard,
            U = new Native.InputUnion
            {
                ki = new Native.KEYBDINPUT
                {
                    wVk = virtualKey,
                    wScan = (ushort)Native.MapVirtualKey(virtualKey, 0),
                    dwFlags = flags
                }
            }
        };
    }
}
