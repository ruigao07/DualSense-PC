namespace DualSensePcController.Core;

sealed class ActionDecoder
{
    public const int DebounceMs = 40;

    static readonly PadButton[] Buttons = Enum.GetValues<PadButton>();

    readonly Dictionary<BrowserAction, long> last = new();
    readonly Dictionary<PadButton, long> lastButton = new();
    PadState previous;

    public void Seed(PadState now) => previous = now;

    public Press? Next(PadState now, ButtonMap map, bool enabled, bool capturing, long nowMs, Func<PadButton, bool>? bound = null)
    {
        PadButton? rising = null;
        foreach (var button in Buttons)
        {
            if (now.IsDown(button) && !previous.IsDown(button))
            {
                rising = button;
                break;
            }
        }

        previous = now;
        if (rising is null)
            return null;
        if (capturing)
            return new Press(rising.Value, null);

        var action = map.ActionFor(rising.Value);
        var custom = bound?.Invoke(rising.Value) == true;
        if ((action is null && !custom) || !enabled)
            return null;
        if (action is null)
        {
            if (lastButton.TryGetValue(rising.Value, out var buttonAt) && nowMs - buttonAt < DebounceMs)
                return null;
            lastButton[rising.Value] = nowMs;
            return new Press(rising.Value, null);
        }

        if (last.TryGetValue(action.Value, out var at) && nowMs - at < DebounceMs)
            return null;

        last[action.Value] = nowMs;
        return new Press(rising.Value, action);
    }
}
