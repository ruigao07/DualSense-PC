using System.IO;
using System.Text.Json;

namespace DualSensePcController.Core;

public sealed class UserSettings
{
    public static UserSettings Default { get; } = new();

    public string Language { get; init; } = "zh";
    public bool Enabled { get; init; } = true;
    public bool LightOn { get; init; } = true;
    public bool SoundOn { get; init; }
    public int SoundVolume { get; init; } = 65;
    public bool RumbleOn { get; init; } = true;
    public int RumbleLevel { get; init; } = 40;
    public int TriggerLevel { get; init; } = 20;
    public byte LightBrightness { get; init; } = 1;
    public byte PlayerLeds { get; init; }
    public byte MuteLed { get; init; }
    public byte LightR { get; init; } = 0x3D;
    public byte LightG { get; init; } = 0x8B;
    public byte LightB { get; init; } = 0xFD;
    public ButtonMap Bindings { get; init; } = ButtonMap.Default;
    public ShortcutMap Shortcuts { get; init; } = ShortcutMap.Default;
    public CommandMap Commands { get; init; } = CommandMap.Empty;
    public IReadOnlyList<LightColor> SavedColors { get; init; } = Array.Empty<LightColor>();
    public double? HintX { get; init; }
    public double? HintY { get; init; }
    public bool EnglishCompletion { get; init; } = true;
    public bool OtherLanguages { get; init; }
    public bool VoiceInput { get; init; }
    public string KeyboardStyle { get; init; } = KeyboardStyles.Dark;
    public string KeyboardHighlight { get; init; } = "3D8BFD";
}

static class SettingsStore
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DualSensePcController",
        "settings.json");

    public static UserSettings Load()
    {
        try
        {
            if (!File.Exists(Path))
                return UserSettings.Default;
            var file = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(Path));
            if (file is null)
                return UserSettings.Default;
            var highlight = LightColor.TryParse(file.KeyboardHighlight, out var parsed) ? parsed.Hex : "3D8BFD";
            return new UserSettings
            {
                Language = file.Language == "en" ? "en" : "zh",
                Enabled = file.Enabled,
                LightOn = file.LightOn,
                SoundOn = file.SoundOn,
                SoundVolume = Clamp(file.SoundVolume, 65),
                RumbleOn = file.RumbleOn,
                RumbleLevel = Clamp(file.RumbleLevel, 40),
                TriggerLevel = Clamp(file.TriggerLevel, 20),
                LightBrightness = file.LightBrightness is null or > 2 ? (byte)1 : file.LightBrightness.Value,
                PlayerLeds = (byte)((file.PlayerLeds ?? 0) & 0x1F),
                MuteLed = file.MuteLed is null or > 2 ? (byte)0 : file.MuteLed.Value,
                LightR = file.LightR,
                LightG = file.LightG,
                LightB = file.LightB,
                Bindings = Upgrade(file.Bindings is null
                    ? ButtonMap.Default
                    : ButtonMap.FromEntries(file.Bindings.Select(entry => (entry.Button, entry.Action)))),
                Shortcuts = ReadShortcuts(file.Shortcuts),
                Commands = ReadCommands(file.Commands),
                SavedColors = ReadColors(file.SavedColors),
                HintX = file.HintX,
                HintY = file.HintY,
                EnglishCompletion = file.EnglishCompletion ?? true,
                OtherLanguages = file.OtherLanguages,
                VoiceInput = file.VoiceInput,
                KeyboardStyle = KeyboardStyles.Normalize(file.KeyboardStyle),
                KeyboardHighlight = highlight
            };
        }
        catch
        {
            return UserSettings.Default;
        }
    }

    public static void Save(AppState state)
    {
        var directory = System.IO.Path.GetDirectoryName(Path)!;
        Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(new FileModel
        {
            Language = state.Language == "en" ? "en" : "zh",
            Enabled = state.Enabled,
            LightOn = state.LightOn,
            SoundOn = state.SoundOn,
            SoundVolume = state.SoundVolume,
            RumbleOn = state.RumbleOn,
            RumbleLevel = state.RumbleLevel,
            TriggerLevel = state.TriggerLevel,
            LightBrightness = state.LightBrightness,
            PlayerLeds = state.PlayerLeds,
            MuteLed = state.MuteLed,
            LightR = state.LightR,
            LightG = state.LightG,
            LightB = state.LightB,
            Bindings = state.Bindings.Pairs
                .Select(pair => new BindingEntry
                {
                    Button = pair.Button.ToString(),
                    Action = pair.Action.ToString()
                })
                .ToList(),
            Shortcuts = state.Shortcuts.Pairs
                .Select(pair => new ShortcutEntry
                {
                    Action = pair.Action.ToString(),
                    Keys = pair.Chord.Keys.Select(key => (int)key).ToList()
                })
                .ToList(),
            Commands = state.Commands.Pairs
                .Select(pair => new CommandEntry
                {
                    Button = pair.Button.ToString(),
                    Keys = pair.Command.Keys.Keys.Select(key => (int)key).ToList(),
                    Mouse = pair.Command.Mouse.ToString()
                })
                .ToList(),
            SavedColors = state.SavedColors.Select(color => color.Hex).ToList(),
            HintX = state.HintX,
            HintY = state.HintY,
            EnglishCompletion = state.EnglishCompletion,
            OtherLanguages = state.OtherLanguages,
            VoiceInput = state.VoiceInput,
            KeyboardStyle = state.KeyboardStyle,
            KeyboardHighlight = state.KeyboardHighlight.Hex
        }, Json);
        File.WriteAllText(Path, json);
    }

    sealed class FileModel
    {
        public string Language { get; set; } = "zh";
        public bool Enabled { get; set; } = true;
        public bool LightOn { get; set; } = true;
        public bool SoundOn { get; set; }
        public int? SoundVolume { get; set; }
        public bool RumbleOn { get; set; } = true;
        public int? RumbleLevel { get; set; }
        public int? TriggerLevel { get; set; }
        public byte? LightBrightness { get; set; }
        public byte? PlayerLeds { get; set; }
        public byte? MuteLed { get; set; }
        public byte LightR { get; set; } = 0x3D;
        public byte LightG { get; set; } = 0x8B;
        public byte LightB { get; set; } = 0xFD;
        public List<BindingEntry>? Bindings { get; set; }
        public List<ShortcutEntry>? Shortcuts { get; set; }
        public List<CommandEntry>? Commands { get; set; }
        public List<string>? SavedColors { get; set; }
        public double? HintX { get; set; }
        public double? HintY { get; set; }
        public bool? EnglishCompletion { get; set; }
        public bool OtherLanguages { get; set; }
        public bool VoiceInput { get; set; }
        public string? KeyboardStyle { get; set; }
        public string? KeyboardHighlight { get; set; }
    }

    static ShortcutMap ReadShortcuts(List<ShortcutEntry>? entries)
    {
        var map = ShortcutMap.Default;
        if (entries is null)
            return map;
        foreach (var entry in entries)
        {
            if (!Enum.TryParse(entry.Action, out BrowserAction action))
                continue;
            if (!KeyChord.TryFromNumbers(entry.Keys, out var chord))
                continue;
            map = map.Set(action, chord);
        }

        return map;
    }

    static CommandMap ReadCommands(List<CommandEntry>? entries)
    {
        var map = CommandMap.Empty;
        if (entries is null)
            return map;
        foreach (var entry in entries)
        {
            if (!Enum.TryParse(entry.Button, out PadButton button))
                continue;
            if (!Enum.TryParse(entry.Mouse, out MouseKey mouse))
                mouse = MouseKey.None;
            var keys = KeyChord.Empty;
            if (entry.Keys is { Count: > 0 } && !KeyChord.TryFromNumbers(entry.Keys, out keys))
                continue;
            map = map.Set(button, new ButtonCommand(keys, mouse));
        }

        return map;
    }

    static IReadOnlyList<LightColor> ReadColors(List<string>? entries)
    {
        if (entries is null)
            return Array.Empty<LightColor>();
        var colors = new List<LightColor>();
        foreach (var entry in entries)
        {
            if (!LightColor.TryParse(entry, out var color) || colors.Contains(color))
                continue;
            colors.Add(color);
            if (colors.Count == 12)
                break;
        }

        return colors;
    }

    static int Clamp(int? value, int fallback) => value is null or < 0 or > 100 ? fallback : value.Value;

    internal static ButtonMap Upgrade(ButtonMap map)
    {
        if (map.Matches(ButtonMap.Legacy)
            || map.Matches(ButtonMap.FactoryShortcuts)
            || map.Matches(ButtonMap.SavedFactory)
            || map.Matches(ButtonMap.Basic))
            return ButtonMap.Default;
        return map
            .AddIfFree(PadButton.Up, BrowserAction.PreviousTab)
            .AddIfFree(PadButton.Down, BrowserAction.NextTab)
            .AddIfFree(PadButton.Left, BrowserAction.Back)
            .AddIfFree(PadButton.Right, BrowserAction.Forward);
    }

    sealed class BindingEntry
    {
        public string Button { get; set; } = "";
        public string Action { get; set; } = "";
    }

    sealed class ShortcutEntry
    {
        public string Action { get; set; } = "";
        public List<int> Keys { get; set; } = new();
    }

    sealed class CommandEntry
    {
        public string Button { get; set; } = "";
        public List<int> Keys { get; set; } = new();
        public string Mouse { get; set; } = "";
    }
}
