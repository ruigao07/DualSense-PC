using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DualSensePcController.Core;

public enum LinkKind
{
    Disconnected,
    Busy,
    Usb,
    Bluetooth
}

public readonly record struct PadLight(bool BarOn, byte R, byte G, byte B, byte Brightness, byte Player, byte Mute);

public readonly record struct LightColor(byte R, byte G, byte B)
{
    public string Hex => $"{R:X2}{G:X2}{B:X2}";

    public static bool TryParse(string? text, out LightColor color)
    {
        color = default;
        if (text is not { Length: 6 })
            return false;
        if (!byte.TryParse(text.AsSpan(0, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var r)
            || !byte.TryParse(text.AsSpan(2, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var g)
            || !byte.TryParse(text.AsSpan(4, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var b))
            return false;
        color = new LightColor(r, g, b);
        return true;
    }
}

public enum DeviceNotice
{
    None,
    Busy,
    HapticFailed,
    SpeakerMissing,
    ClipMissing
}

public enum SurfacePhase
{
    None,
    WaitButton,
    WaitChord
}

public sealed class AppState : INotifyPropertyChanged
{
    string language;
    bool enabled;
    bool lightOn;
    bool soundOn;
    int soundVolume;
    bool rumbleOn;
    int rumbleLevel;
    int triggerLevel;
    bool armed;
    byte lightR;
    byte lightG;
    byte lightB;
    byte lightBrightness;
    byte playerLeds;
    byte muteLed;
    ButtonMap bindings;
    ShortcutMap shortcuts;
    CommandMap commands;
    readonly List<LightColor> savedColors;
    PadButton? faceEdit;
    double? hintX;
    double? hintY;
    BrowserAction? capture;
    BrowserAction? shortcutCapture;
    LinkKind link = LinkKind.Disconnected;
    DeviceNotice notice;
    bool browserFocused;
    bool selfTestRunning;
    BrowserAction? highlight;
    string? highlightButton;
    bool englishCompletion;
    bool otherLanguages;
    bool voiceInput;
    string keyboardStyle = KeyboardStyles.Dark;
    LightColor keyboardHighlight = new(0x3D, 0x8B, 0xFD);
    bool gamePaused;
    bool secureDesktop;
    SurfacePhase surfacePhase;
    SurfaceHit? pendingHit;
    PadButton? pendingButton;
    SurfaceMap surfaces = SurfaceMap.Empty;
    nint gameHwnd;
    nint wokenHwnd;

    public AppState(UserSettings settings)
    {
        language = settings.Language == "en" ? "en" : "zh";
        enabled = settings.Enabled;
        lightOn = settings.LightOn;
        soundOn = settings.SoundOn;
        soundVolume = settings.SoundVolume;
        rumbleOn = settings.RumbleOn;
        rumbleLevel = settings.RumbleLevel;
        triggerLevel = settings.TriggerLevel;
        lightR = settings.LightR;
        lightG = settings.LightG;
        lightB = settings.LightB;
        lightBrightness = settings.LightBrightness;
        playerLeds = settings.PlayerLeds;
        muteLed = settings.MuteLed;
        bindings = settings.Bindings;
        shortcuts = settings.Shortcuts;
        commands = settings.Commands;
        savedColors = new List<LightColor>();
        foreach (var color in settings.SavedColors)
        {
            if (savedColors.Contains(color))
                continue;
            savedColors.Add(color);
            if (savedColors.Count == 12)
                break;
        }
        hintX = settings.HintX;
        hintY = settings.HintY;
        englishCompletion = settings.EnglishCompletion;
        otherLanguages = settings.OtherLanguages;
        voiceInput = settings.VoiceInput;
        keyboardStyle = KeyboardStyles.Normalize(settings.KeyboardStyle);
        keyboardHighlight = LightColor.TryParse(settings.KeyboardHighlight, out var highlight)
            ? highlight
            : new LightColor(0x3D, 0x8B, 0xFD);
    }

    public double? HintX
    {
        get => hintX;
        set => Set(ref hintX, value);
    }

    public double? HintY
    {
        get => hintY;
        set => Set(ref hintY, value);
    }

    public string Language
    {
        get => language;
        set => Set(ref language, value == "en" ? "en" : "zh");
    }

    public bool Enabled
    {
        get => enabled;
        set => Set(ref enabled, value);
    }

    public bool LightOn => lightOn;
    public byte LightR => lightR;

    public bool SoundOn
    {
        get => soundOn;
        set => Set(ref soundOn, value);
    }

    public int SoundVolume
    {
        get => soundVolume;
        set => Set(ref soundVolume, Math.Clamp(value, 0, 100));
    }

    public bool RumbleOn
    {
        get => rumbleOn;
        set => Set(ref rumbleOn, value);
    }

    public int RumbleLevel
    {
        get => rumbleLevel;
        set => Set(ref rumbleLevel, Math.Clamp(value, 0, 100));
    }

    public int TriggerLevel
    {
        get => triggerLevel;
        set => Set(ref triggerLevel, Math.Clamp(value, 0, 100));
    }

    public byte LightBrightness => lightBrightness;
    public byte PlayerLeds => playerLeds;
    public byte MuteLed => muteLed;

    public PadLight CurrentLight() => new(lightOn, lightR, lightG, lightB, lightBrightness, playerLeds, muteLed);

    public void ApplyLamp(byte brightness, byte player, byte mute)
    {
        brightness = brightness > 2 ? (byte)1 : brightness;
        player = (byte)(player & 0x1F);
        mute = mute > 2 ? (byte)0 : mute;
        if (lightBrightness == brightness && playerLeds == player && muteLed == mute)
            return;
        lightBrightness = brightness;
        playerLeds = player;
        muteLed = mute;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LightBrightness)));
    }

    public bool Armed
    {
        get => armed;
        set => Set(ref armed, value);
    }
    public byte LightG => lightG;
    public byte LightB => lightB;

    public ButtonMap Bindings
    {
        get => bindings;
        set => Set(ref bindings, value);
    }

    public ShortcutMap Shortcuts
    {
        get => shortcuts;
        set => Set(ref shortcuts, value);
    }

    public CommandMap Commands
    {
        get => commands;
        set => Set(ref commands, value);
    }

    public IReadOnlyList<LightColor> SavedColors => savedColors;

    public void RememberColor(byte r, byte g, byte b)
    {
        var color = new LightColor(r, g, b);
        var existing = savedColors.FindIndex(item => item.Equals(color));
        if (existing == 0)
            return;
        if (existing > 0)
            savedColors.RemoveAt(existing);
        savedColors.Insert(0, color);
        if (savedColors.Count > 12)
            savedColors.RemoveAt(savedColors.Count - 1);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SavedColors)));
    }

    public void ForgetColor(LightColor color)
    {
        if (!savedColors.Remove(color))
            return;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SavedColors)));
    }

    public PadButton? FaceEdit
    {
        get => faceEdit;
        set => Set(ref faceEdit, value);
    }

    public BrowserAction? Capture
    {
        get => capture;
        set => Set(ref capture, value);
    }

    public BrowserAction? ShortcutCapture
    {
        get => shortcutCapture;
        set => Set(ref shortcutCapture, value);
    }

    public void SetShortcut(BrowserAction action, KeyChord chord)
    {
        shortcuts = shortcuts.Set(action, chord);
        shortcutCapture = null;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Shortcuts)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShortcutCapture)));
    }

    public void ApplyLight(byte r, byte g, byte b, bool on)
    {
        if (lightR == r && lightG == g && lightB == b && lightOn == on)
            return;
        lightR = r;
        lightG = g;
        lightB = b;
        lightOn = on;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LightOn)));
    }

    public LinkKind Link
    {
        get => link;
        set => Set(ref link, value);
    }

    public DeviceNotice Notice
    {
        get => notice;
        set => Set(ref notice, value);
    }

    public bool BrowserFocused
    {
        get => browserFocused;
        set => Set(ref browserFocused, value);
    }

    public bool SelfTestRunning
    {
        get => selfTestRunning;
        set => Set(ref selfTestRunning, value);
    }

    public BrowserAction? Highlight
    {
        get => highlight;
        set => Set(ref highlight, value);
    }

    public string? HighlightButton
    {
        get => highlightButton;
        set => Set(ref highlightButton, value);
    }

    public bool EnglishCompletion
    {
        get => englishCompletion;
        set => Set(ref englishCompletion, value);
    }

    public bool OtherLanguages
    {
        get => otherLanguages;
        set => Set(ref otherLanguages, value);
    }

    public bool VoiceInput
    {
        get => voiceInput;
        set => Set(ref voiceInput, value);
    }

    public string KeyboardStyle
    {
        get => keyboardStyle;
        set => Set(ref keyboardStyle, KeyboardStyles.Normalize(value));
    }

    public LightColor KeyboardHighlight
    {
        get => keyboardHighlight;
        set => Set(ref keyboardHighlight, value);
    }

    public bool GamePaused => gamePaused;
    public bool SecureDesktop => secureDesktop;

    public SurfaceMap Surfaces
    {
        get => surfaces;
        set => Set(ref surfaces, value);
    }

    public SurfacePhase SurfacePhase
    {
        get => surfacePhase;
        set => Set(ref surfacePhase, value);
    }

    public SurfaceHit? PendingHit
    {
        get => pendingHit;
        set => Set(ref pendingHit, value);
    }

    public PadButton? PendingButton
    {
        get => pendingButton;
        set => Set(ref pendingButton, value);
    }

    public void NoteMode(bool secure, bool fullscreen, nint hwnd)
    {
        if (secureDesktop != secure)
        {
            secureDesktop = secure;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SecureDesktop)));
        }

        if (!fullscreen)
            wokenHwnd = 0;
        gameHwnd = hwnd;
        var paused = GameRules.IsPaused(fullscreen, hwnd, wokenHwnd);
        if (gamePaused == paused)
            return;
        gamePaused = paused;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GamePaused)));
    }

    public void WakeGame()
    {
        wokenHwnd = gameHwnd;
        if (!gamePaused)
            return;
        gamePaused = false;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GamePaused)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
