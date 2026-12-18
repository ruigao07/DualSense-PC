namespace DualSensePcController.Core;

static class ShortcutSender
{
    public static bool Send(KeyChord chord)
    {
        var keys = chord.Keys;
        if (keys.Length == 0)
            return false;

        var inputs = new Native.INPUT[keys.Length * 2];
        for (var i = 0; i < keys.Length; i++)
            inputs[i] = Key(keys[i], up: false);
        for (var i = 0; i < keys.Length; i++)
            inputs[keys.Length + i] = Key(keys[keys.Length - 1 - i], up: true);

        var sent = Native.SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf<Native.INPUT>());
        return sent == inputs.Length;
    }

    static Native.INPUT Key(ushort virtualKey, bool up)
    {
        var flags = up ? Native.KeyUp : 0u;
        ushort scan = 0;
        if (virtualKey is Native.VkLWin or Native.VkRWin)
        {
            flags |= Native.KeyExtended;
            scan = (ushort)Native.MapVirtualKey(virtualKey, 0);
        }

        return new Native.INPUT
        {
            type = Native.InputKeyboard,
            U = new Native.InputUnion
            {
                ki = new Native.KEYBDINPUT
                {
                    wVk = virtualKey,
                    wScan = scan,
                    dwFlags = flags
                }
            }
        };
    }
}
