using System.Windows.Input;
using System.Linq;

namespace DualSensePcController.Core;

public readonly struct KeyChord
{
    public ushort[] Keys { get; }

    public KeyChord(ushort[] keys) => Keys = keys ?? Array.Empty<ushort>();

    public bool IsEmpty => Keys.Length == 0;

    public static KeyChord Empty { get; } = new(Array.Empty<ushort>());

    public static KeyChord DefaultFor(BrowserAction action) => action switch
    {
        BrowserAction.NewTab => Of(Native.VkControl, Native.VkT),
        BrowserAction.CloseTab => Of(Native.VkControl, Native.VkW),
        BrowserAction.PreviousTab => Of(Native.VkControl, Native.VkShift, Native.VkTab),
        BrowserAction.NextTab => Of(Native.VkControl, Native.VkTab),
        BrowserAction.Back => Of(Native.VkMenu, Native.VkLeft),
        BrowserAction.Forward => Of(Native.VkMenu, Native.VkRight),
        BrowserAction.ZoomOut => Of(Native.VkControl, Native.VkOemMinus),
        BrowserAction.ZoomIn => Of(Native.VkControl, Native.VkOemPlus),
        BrowserAction.Refresh => Of(Native.VkF5),
        BrowserAction.Delete => Of(Native.VkBack),
        _ => Empty
    };

    public static KeyChord Of(params ushort[] keys) => new(keys);

    public bool SameAs(KeyChord other)
    {
        if (Keys.Length != other.Keys.Length)
            return false;
        for (var i = 0; i < Keys.Length; i++)
        {
            if (Keys[i] != other.Keys[i])
                return false;
        }

        return true;
    }

    public string Format()
    {
        if (IsEmpty)
            return "—";
        return string.Join("+", Keys.Select(Name));
    }

    public static bool TryFromNumbers(IEnumerable<int>? numbers, out KeyChord chord)
    {
        if (numbers is null)
        {
            chord = Empty;
            return false;
        }

        var keys = new List<ushort>();
        foreach (var number in numbers)
        {
            if (number is < 1 or > 0xFE)
            {
                chord = Empty;
                return false;
            }

            keys.Add((ushort)number);
        }

        chord = keys.Count == 0 ? Empty : new KeyChord(keys.ToArray());
        return keys.Count > 0;
    }

    static string Name(ushort vk) => vk switch
    {
        Native.VkControl => "Ctrl",
        Native.VkShift => "Shift",
        Native.VkMenu => "Alt",
        Native.VkLWin or Native.VkRWin => KeyboardProfile.Current.SuperKeyName,
        Native.VkTab => "Tab",
        Native.VkBack => "Backspace",
        Native.VkLeft => "Left",
        Native.VkRight => "Right",
        Native.VkF5 => "F5",
        Native.VkOemPlus => "+",
        Native.VkOemMinus => "-",
        _ => KeyName(vk)
    };

    static string KeyName(ushort vk)
    {
        var key = KeyInterop.KeyFromVirtualKey(vk);
        return key == Key.None ? vk.ToString("X2") : key.ToString();
    }
}

public sealed class ShortcutMap
{
    readonly Dictionary<BrowserAction, KeyChord> overrides;

    public static ShortcutMap Default { get; } = new(new Dictionary<BrowserAction, KeyChord>());

    public ShortcutMap(IReadOnlyDictionary<BrowserAction, KeyChord> overrides) =>
        this.overrides = new Dictionary<BrowserAction, KeyChord>(overrides);

    public KeyChord For(BrowserAction action) =>
        overrides.TryGetValue(action, out var chord) ? chord : KeyChord.DefaultFor(action);

    public IEnumerable<(BrowserAction Action, KeyChord Chord)> Pairs =>
        overrides.Select(pair => (pair.Key, pair.Value));

    public ShortcutMap Set(BrowserAction action, KeyChord chord)
    {
        var next = new Dictionary<BrowserAction, KeyChord>(overrides);
        if (chord.SameAs(KeyChord.DefaultFor(action)))
            next.Remove(action);
        else
            next[action] = chord;
        return new ShortcutMap(next);
    }
}
