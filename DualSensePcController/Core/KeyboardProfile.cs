namespace DualSensePcController.Core;

public readonly record struct KeyboardProfile(string SystemName, string SuperKeyName, ushort SuperKey)
{
    public static KeyboardProfile Current { get; } = Detect();

    public static KeyboardProfile Detect() => FromOperatingSystem(OperatingSystem.IsWindows(), OperatingSystem.IsMacOS());

    public static KeyboardProfile FromOperatingSystem(bool windows, bool mac) =>
        windows ? new KeyboardProfile("Windows", "Win", Native.VkLWin) :
        mac ? new KeyboardProfile("macOS", "Cmd", Native.VkLWin) :
        new KeyboardProfile("Linux", "Super", Native.VkLWin);
}
