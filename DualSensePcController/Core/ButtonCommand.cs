namespace DualSensePcController.Core;

public enum MouseKey
{
    None,
    Left,
    Right,
    Middle,
    X1,
    X2,
    WheelUp,
    WheelDown
}

public readonly record struct ButtonCommand(KeyChord Keys, MouseKey Mouse)
{
    public static ButtonCommand Empty { get; } = new(KeyChord.Empty, MouseKey.None);

    public bool IsEmpty => Keys.IsEmpty && Mouse == MouseKey.None;
}

public sealed class CommandMap
{
    readonly Dictionary<PadButton, ButtonCommand> entries;

    public static CommandMap Empty { get; } = new(new Dictionary<PadButton, ButtonCommand>());

    public CommandMap(IReadOnlyDictionary<PadButton, ButtonCommand> entries) =>
        this.entries = new Dictionary<PadButton, ButtonCommand>(entries);

    public ButtonCommand? For(PadButton button) =>
        entries.TryGetValue(button, out var command) && !command.IsEmpty ? command : null;

    public IEnumerable<(PadButton Button, ButtonCommand Command)> Pairs =>
        entries.Where(pair => !pair.Value.IsEmpty).Select(pair => (pair.Key, pair.Value));

    public CommandMap Set(PadButton button, ButtonCommand command)
    {
        var next = new Dictionary<PadButton, ButtonCommand>(entries);
        if (command.IsEmpty)
            next.Remove(button);
        else
            next[button] = command;
        return new CommandMap(next);
    }
}
