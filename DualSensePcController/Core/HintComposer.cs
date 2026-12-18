namespace DualSensePcController.Core;

public static class HintComposer
{
    static readonly BrowserAction[] Shown =
    {
        BrowserAction.Activate, BrowserAction.Delete, BrowserAction.PreviousTab,
        BrowserAction.NextTab, BrowserAction.Back, BrowserAction.Forward
    };

    public static List<string> Lines(
        string language,
        ButtonMap bindings,
        bool onTarget,
        string targetName,
        IReadOnlyList<SurfaceBinding> temporary)
    {
        if (!onTarget)
            return new List<string>();

        var temps = temporary ?? Array.Empty<SurfaceBinding>();
        var used = new HashSet<PadButton>();
        var lines = new List<string>();
        foreach (var action in Shown)
        {
            var owners = bindings.Pairs.Where(pair => pair.Action == action).Select(pair => pair.Button).ToArray();
            if (owners.Length == 1 && temps.FirstOrDefault(item => item.Button == owners[0]) is SurfaceBinding temp)
            {
                used.Add(owners[0]);
                lines.Add(Line(language, action, owners[0], temp, onTarget, targetName));
                continue;
            }

            var key = bindings.Label(action);
            if (key == "—")
                continue;
            if (action == BrowserAction.Activate)
            {
                var open = UiText.OpenChip(language, key);
                lines.Add(targetName.Length == 0 ? open : $"{targetName}   {open}");
                continue;
            }

            lines.Add($"{key}   {UiText.ActionName(language, action)}");
        }

        foreach (var temp in temps)
        {
            if (!used.Add(temp.Button))
                continue;
            lines.Add($"{UiText.ButtonName(temp.Button)}   {temp.Label}");
        }

        return lines;
    }

    static string Line(string language, BrowserAction action, PadButton button, SurfaceBinding temp, bool onTarget, string targetName)
    {
        var text = $"{UiText.ButtonName(button)}   {temp.Label}";
        if (action == BrowserAction.Activate && onTarget && targetName.Length > 0)
            return $"{targetName}   {text}";
        return text;
    }
}
