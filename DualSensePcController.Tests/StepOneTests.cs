using System.IO;
using DualSensePcController.Core;
using Xunit;

namespace DualSensePcController.Tests;

public class StepOneTests
{
    [Fact]
    public void SuggestionsComeFromTheLocalWordList()
    {
        var options = new CompletionOptions(true, false, false);
        var words = EnglishLexicon.Suggest("th", options);
        Assert.Equal(8, words.Count);
        Assert.Equal("the", words[0]);
        Assert.All(words, word => Assert.StartsWith("th", word, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("The", EnglishLexicon.Suggest("Th", options)[0]);
        Assert.Empty(EnglishLexicon.Suggest("", options));
    }

    [Fact]
    public void OtherLanguagesAndVoiceDoNotAddWords()
    {
        var english = EnglishLexicon.Suggest("th", new CompletionOptions(true, false, false));
        var extra = EnglishLexicon.Suggest("th", new CompletionOptions(true, true, true));
        Assert.Equal(english, extra);
        Assert.Empty(EnglishLexicon.Suggest("th", new CompletionOptions(false, true, true)));
    }

    [Fact]
    public void TypedBufferIgnoresTextItDidNotSend()
    {
        var buffer = new TypingBuffer();
        buffer.Type("th");
        Assert.Equal("th", buffer.Word);
        buffer.Type(" ");
        Assert.Equal("", buffer.Word);
        buffer.Type("cat");
        buffer.Backspace();
        Assert.Equal("ca", buffer.Word);
    }

    [Fact]
    public void TemporaryKeysStayOffTheGlobalMap()
    {
        var global = ButtonMap.Default;
        var surfaces = SurfaceMap.Empty.Set(new SurfaceBinding(
            "notepad|notepad",
            "Button",
            "Save",
            PadButton.Square,
            new ushort[] { 0x11, 0x53 },
            "Ctrl+S"));
        Assert.Equal(BrowserAction.Delete, global.ActionFor(PadButton.Square));
        Assert.True(global.Matches(ButtonMap.Default));

        var save = new SurfaceHit("notepad", "Notepad", "Button", "Save", "Save", true, false);
        var other = new SurfaceHit("code", "Notepad", "Button", "Save", "Save", true, false);
        var chord = surfaces.ChordFor(save, PadButton.Square);
        Assert.NotNull(chord);
        Assert.Equal(new ushort[] { 0x11, 0x53 }, chord.Value.Keys);
        Assert.Null(surfaces.ChordFor(other, PadButton.Square));
        Assert.NotEmpty(surfaces.Visible(save));
        Assert.Empty(surfaces.Visible(new SurfaceHit("notepad", "Notepad", "Button", "Save", "Save", false, false)));
    }

    [Fact]
    public void GrayLabelHidesWithoutATargetAndShowsTheTemporaryKey()
    {
        var hidden = HintComposer.Lines("zh", ButtonMap.Default, false, "Save", Array.Empty<SurfaceBinding>());
        Assert.Empty(hidden);

        var plain = HintComposer.Lines("zh", ButtonMap.Default, true, "Save", Array.Empty<SurfaceBinding>());
        Assert.Contains(plain, line => line.Contains("删除", StringComparison.Ordinal));

        var temp = new SurfaceBinding("notepad|notepad", "", "", PadButton.Square, new ushort[] { 0x11, 0x53 }, "Ctrl+S");
        var lines = HintComposer.Lines("zh", ButtonMap.Default, true, "Save", new[] { temp });
        Assert.Contains("□   Ctrl+S", lines);
        Assert.DoesNotContain(lines, line => line.Contains("删除", StringComparison.Ordinal));
        Assert.Equal(BrowserAction.Delete, ButtonMap.Default.ActionFor(PadButton.Square));
    }

    [Fact]
    public void FullscreenGamePausesUntilPsWakesThatWindow()
    {
        Assert.True(GameRules.IsPaused(true, 10, 0));
        Assert.False(GameRules.IsPaused(true, 10, 10));
        Assert.False(GameRules.IsPaused(false, 10, 0));
        Assert.True(GameRules.IsPaused(true, 11, 10));
        Assert.True(GameRules.IsShellOrBrowser("chrome"));
        Assert.False(GameRules.IsShellOrBrowser("game"));
        Assert.False(GameRules.IsGame(true, true, excluded: true));
        Assert.True(GameRules.IsGame(false, true, excluded: false));
        Assert.True(GameRules.LooksBorderless(0, coversMonitor: true));
        Assert.False(GameRules.LooksBorderless(0x00C00000, coversMonitor: true));
    }

    [Fact]
    public void LockAndLoginDesktopsAreNotDefault()
    {
        Assert.True(SecureDesktop.IsSecureName("Winlogon"));
        Assert.True(SecureDesktop.IsSecureName(null));
        Assert.False(SecureDesktop.IsSecureName("Default"));
    }

    [Fact]
    public void InputFrameRoundTripAndRoute()
    {
        using var stream = new MemoryStream();
        var frame = InputFrames.Write(InputFrames.TypeText, "hi"u8.ToArray());
        stream.Write(frame);
        stream.Position = 0;
        Assert.True(InputFrames.TryRead(stream, out var op, out var payload));
        Assert.Equal(InputFrames.TypeText, op);
        Assert.Equal("hi"u8.ToArray(), payload);

        Assert.Equal(InjectPlan.Route.Drop, InjectPlan.Choose(false, InputResult.Ok));
        Assert.Equal(InjectPlan.Route.Drop, InjectPlan.Choose(true, InputResult.Secure));
        Assert.Equal(InjectPlan.Route.Service, InjectPlan.Choose(true, InputResult.Ok));
        Assert.Equal(InjectPlan.Route.Local, InjectPlan.Choose(true, InputResult.Unavailable));
        InputClient.ForgetPause();
        InputClient.Probe();
        Assert.True(InputClient.ServiceKnownDown);
        InputClient.ForgetPause();
    }

    [Fact]
    public void ServiceOnlyAcceptsThisProgram()
    {
        Assert.True(PathGuard.ClientAllowed(@"C:\Apps\DualSense PC.exe", @"C:\Apps\DualSense PC.exe", @"C:\ProgramData\DualSensePcInput.exe"));
        Assert.False(PathGuard.ClientAllowed(@"C:\Apps\other.exe", @"C:\Apps\DualSense PC.exe", @"C:\ProgramData\DualSensePcInput.exe"));
        Assert.True(PathGuard.UserAllowed("S-1-5-21-1", "S-1-5-21-1"));
        Assert.False(PathGuard.UserAllowed("S-1-5-21-2", "S-1-5-21-1"));
        Assert.False(PathGuard.UserAllowed("S-1-5-21-1", ""));
    }

    [Fact]
    public void CharactersUseUnicodeInput()
    {
        var inputs = TextInput.Characters("A");
        Assert.Equal(2, inputs.Length);
        Assert.Equal((ushort)'A', inputs[0].U.ki.wScan);
        Assert.Equal(TextInput.Unicode, inputs[0].U.ki.dwFlags);
        Assert.Equal(TextInput.Unicode | 0x0002, inputs[1].U.ki.dwFlags);
        Assert.Equal(0, inputs[0].U.ki.wVk);
    }

    [Fact]
    public void KeyboardStylesAndEditableFields()
    {
        Assert.Equal(KeyboardStyles.Dark, KeyboardStyles.Normalize(null));
        Assert.Equal(KeyboardStyles.Dark, KeyboardStyles.Normalize("nope"));
        Assert.Equal(KeyboardStyles.Light, KeyboardStyles.Normalize("Light"));
        Assert.Equal(KeyboardStyles.Plain, KeyboardStyles.Normalize("plain"));
        Assert.True(FieldRules.IsEditableName("ControlType.Edit"));
        Assert.True(FieldRules.IsEditableName("ControlType.Document"));
        Assert.False(FieldRules.IsEditableName("ControlType.Button"));
        Assert.Equal(0, KeyboardLayouts.NextIndex(0, 3));
        Assert.Equal(0, KeyboardLayouts.NextIndex(1, 0));
        Assert.Equal(1, KeyboardLayouts.NextIndex(3, 0));
        Assert.Equal(0, KeyboardLayouts.NextIndex(3, 2));
        Assert.Equal("EN", KeyboardLayouts.ShortName(0x0409));
        Assert.Equal("中文", KeyboardLayouts.ShortName(0x0804));
        Assert.True(LightColor.TryParse("E23B3B", out var color));
        Assert.Equal("E23B3B", color.Hex);
    }
}
