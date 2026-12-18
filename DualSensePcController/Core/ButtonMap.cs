namespace DualSensePcController.Core;

public sealed class ButtonMap
{
    readonly Dictionary<PadButton, BrowserAction> entries;

    public static ButtonMap Basic { get; } = new(new Dictionary<PadButton, BrowserAction>
    {
        [PadButton.Options] = BrowserAction.OpenBrowser,
        [PadButton.Cross] = BrowserAction.Activate,
        [PadButton.Square] = BrowserAction.Delete
    });

    public static ButtonMap Default { get; } = new(new Dictionary<PadButton, BrowserAction>
    {
        [PadButton.Options] = BrowserAction.OpenBrowser,
        [PadButton.Cross] = BrowserAction.Activate,
        [PadButton.Square] = BrowserAction.Delete,
        [PadButton.Up] = BrowserAction.PreviousTab,
        [PadButton.Down] = BrowserAction.NextTab,
        [PadButton.Left] = BrowserAction.Back,
        [PadButton.Right] = BrowserAction.Forward
    });

    public static ButtonMap FactoryShortcuts { get; } = new(new Dictionary<PadButton, BrowserAction>
    {
        [PadButton.Options] = BrowserAction.OpenBrowser,
        [PadButton.Square] = BrowserAction.NewTab,
        [PadButton.Triangle] = BrowserAction.Refresh,
        [PadButton.Circle] = BrowserAction.CloseTab,
        [PadButton.Cross] = BrowserAction.Activate,
        [PadButton.L1] = BrowserAction.PreviousTab,
        [PadButton.R1] = BrowserAction.NextTab,
        [PadButton.Up] = BrowserAction.PreviousTab,
        [PadButton.Down] = BrowserAction.NextTab,
        [PadButton.Left] = BrowserAction.Back,
        [PadButton.Right] = BrowserAction.Forward
    });

    public static ButtonMap SavedFactory { get; } = new(new Dictionary<PadButton, BrowserAction>
    {
        [PadButton.Options] = BrowserAction.OpenBrowser,
        [PadButton.Square] = BrowserAction.NewTab,
        [PadButton.Triangle] = BrowserAction.Refresh,
        [PadButton.Circle] = BrowserAction.CloseTab,
        [PadButton.Cross] = BrowserAction.Activate,
        [PadButton.R1] = BrowserAction.NextTab,
        [PadButton.Up] = BrowserAction.PreviousTab,
        [PadButton.Down] = BrowserAction.NextTab,
        [PadButton.Left] = BrowserAction.Back,
        [PadButton.Right] = BrowserAction.Forward
    });

    public static ButtonMap Legacy { get; } = new(new Dictionary<PadButton, BrowserAction>
    {
        [PadButton.Options] = BrowserAction.OpenBrowser,
        [PadButton.Square] = BrowserAction.NewTab,
        [PadButton.Up] = BrowserAction.PreviousTab,
        [PadButton.Down] = BrowserAction.NextTab,
        [PadButton.Left] = BrowserAction.Back,
        [PadButton.Right] = BrowserAction.Forward,
        [PadButton.Cross] = BrowserAction.Refresh
    });

    public ButtonMap(IReadOnlyDictionary<PadButton, BrowserAction> entries) =>
        this.entries = new Dictionary<PadButton, BrowserAction>(entries);

    public BrowserAction? ActionFor(PadButton button) =>
        entries.TryGetValue(button, out var action) ? action : null;

    public bool Matches(ButtonMap other)
    {
        var left = Pairs.ToArray();
        var right = other.Pairs.ToArray();
        if (left.Length != right.Length)
            return false;
        for (var i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i])
                return false;
        }

        return true;
    }

    public IEnumerable<(PadButton Button, BrowserAction Action)> Pairs =>
        Enum.GetValues<PadButton>()
            .Where(button => entries.ContainsKey(button))
            .Select(button => (button, entries[button]));

    public string Label(BrowserAction action)
    {
        var names = Pairs.Where(pair => pair.Action == action).Select(pair => UiText.ButtonName(pair.Button)).ToArray();
        return names.Length == 0 ? "—" : string.Join("  /  ", names);
    }

    public ButtonMap AddIfFree(PadButton button, BrowserAction action)
    {
        if (ActionFor(button) is not null)
            return this;
        var next = new Dictionary<PadButton, BrowserAction>(entries) { [button] = action };
        return new ButtonMap(next);
    }

    public ButtonMap Ensure(BrowserAction action, PadButton button)
    {
        if (Pairs.Any(pair => pair.Action == action) || ActionFor(button) is not null)
            return this;
        var next = new Dictionary<PadButton, BrowserAction>(entries) { [button] = action };
        return new ButtonMap(next);
    }

    public ButtonMap Assign(BrowserAction action, PadButton button)
    {
        var next = new Dictionary<PadButton, BrowserAction>(entries);
        foreach (var key in next.Where(pair => pair.Value == action).Select(pair => pair.Key).ToArray())
            next.Remove(key);
        next[button] = action;
        return new ButtonMap(next);
    }

    public static ButtonMap FromEntries(IEnumerable<(string Button, string Action)> entries)
    {
        var map = new Dictionary<PadButton, BrowserAction>();
        foreach (var (buttonName, actionName) in entries)
        {
            if (!Enum.TryParse(buttonName, out PadButton button))
                continue;
            if (!Enum.TryParse(actionName, out BrowserAction action))
                continue;
            map[button] = action;
        }

        return new ButtonMap(map);
    }
}
