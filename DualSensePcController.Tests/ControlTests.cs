using System.IO;
using System.Runtime.InteropServices;
using DualSensePcController.Core;
using Xunit;

namespace DualSensePcController.Tests;

public class ReportParserTests
{
    [Fact]
    public void UsbCrossAndOptions()
    {
        var report = new byte[64];
        report[0] = 0x01;
        report[8] = 0x20;
        report[9] = 0x20;
        var state = ReportParser.Parse(report);
        Assert.True(state.Cross);
        Assert.True(state.Options);
        Assert.False(state.Square);
    }

    [Fact]
    public void UsbCardinalDirectionsAndTriggers()
    {
        var left = ReportParser.Parse(Report(0x01, face: 0x06, misc: 0x04));
        Assert.True(left.Left);
        Assert.True(left.L2);
        Assert.False(left.Right);

        var diagonal = ReportParser.Parse(Report(0x01, face: 0x01, misc: 0));
        Assert.False(diagonal.Up);
        Assert.False(diagonal.Right);
    }

    [Fact]
    public void ReadsFaceShouldersAndTouch()
    {
        var state = ReportParser.Parse(Report(0x01, face: 0xC0, misc: 0x13, misc2: 0x03));
        Assert.True(state.Triangle);
        Assert.True(state.Circle);
        Assert.True(state.L1);
        Assert.True(state.R1);
        Assert.True(state.Create);
        Assert.True(state.PS);
        Assert.True(state.Touch);
        Assert.False(state.Cross);
    }

    [Fact]
    public void BluetoothCrossUsesTheExtraByte()
    {
        var report = new byte[78];
        report[0] = 0x31;
        report[9] = 0x20;
        Assert.True(ReportParser.Parse(report).Cross);
        Assert.False(ReportParser.Parse(Report(0x31, face: 0, misc: 0)).Cross);
    }

    static byte[] Report(byte id, byte face, byte misc, byte misc2 = 0)
    {
        var report = new byte[id == 0x31 ? 78 : 64];
        report[0] = id;
        var buttons = id == 0x31 ? 9 : 8;
        report[buttons] = face;
        report[buttons + 1] = misc;
        report[buttons + 2] = misc2;
        return report;
    }
}

public class ActionDecoderTests
{
    [Fact]
    public void DirectionPadKeepsShortcuts()
    {
        var decoder = new ActionDecoder();
        Assert.Equal(BrowserAction.PreviousTab, decoder.Next(PadState.Released with { Up = true }, ButtonMap.Default, true, false, 0)?.Action);
        decoder = new ActionDecoder();
        Assert.Equal(BrowserAction.NextTab, decoder.Next(PadState.Released with { Down = true }, ButtonMap.Default, true, false, 0)?.Action);
        decoder = new ActionDecoder();
        Assert.Equal(BrowserAction.Back, decoder.Next(PadState.Released with { Left = true }, ButtonMap.Default, true, false, 0)?.Action);
        decoder = new ActionDecoder();
        Assert.Equal(BrowserAction.Forward, decoder.Next(PadState.Released with { Right = true }, ButtonMap.Default, true, false, 0)?.Action);
    }

    [Fact]
    public void ShouldersStartFreeAndCrossSelects()
    {
        var decoder = new ActionDecoder();
        Assert.Null(decoder.Next(PadState.Released with { L1 = true }, ButtonMap.Default, true, false, 0));
        Assert.Equal(BrowserAction.Activate, decoder.Next(PadState.Released with { Cross = true }, ButtonMap.Default, true, false, 100)?.Action);
    }

    [Fact]
    public void UnmappedButtonDoesNothing()
    {
        var decoder = new ActionDecoder();
        Assert.Null(decoder.Next(PadState.Released with { L2 = true }, ButtonMap.Default, true, false, 0));
    }

    [Fact]
    public void CustomMapUsesTheAssignedButton()
    {
        var map = ButtonMap.Default.Assign(BrowserAction.Back, PadButton.L2);
        var decoder = new ActionDecoder();
        Assert.Equal(BrowserAction.Back, decoder.Next(PadState.Released with { L2 = true }, map, true, false, 0)?.Action);
        Assert.Null(decoder.Next(PadState.Released with { Left = true }, map, true, false, 100)?.Action);
    }

    [Fact]
    public void AssignStealsTheButtonFromThePreviousAction()
    {
        var map = ButtonMap.Default.Assign(BrowserAction.Back, PadButton.Square);
        Assert.Equal(BrowserAction.Back, map.ActionFor(PadButton.Square));
        Assert.Equal("—", map.Label(BrowserAction.Delete));
        Assert.Equal("—", map.Label(BrowserAction.NewTab));
    }

    [Fact]
    public void CaptureReportsTheButtonWithoutAnAction()
    {
        var decoder = new ActionDecoder();
        var press = decoder.Next(PadState.Released with { Square = true }, ButtonMap.Default, true, true, 0);
        Assert.Equal(PadButton.Square, press?.Button);
        Assert.Null(press?.Action);
    }

    [Fact]
    public void BounceInside40MillisecondsIsIgnored()
    {
        var decoder = new ActionDecoder();
        Assert.Equal(BrowserAction.Delete, decoder.Next(PadState.Released with { Square = true }, ButtonMap.Default, true, false, 0)?.Action);
        decoder.Next(PadState.Released, ButtonMap.Default, true, false, 10);
        Assert.Null(decoder.Next(PadState.Released with { Square = true }, ButtonMap.Default, true, false, 30));
        decoder.Next(PadState.Released, ButtonMap.Default, true, false, 50);
        Assert.Equal(BrowserAction.Delete, decoder.Next(PadState.Released with { Square = true }, ButtonMap.Default, true, false, 90)?.Action);
    }

    [Fact]
    public void ShortcutsWorkOutsideTheBrowser()
    {
        var decoder = new ActionDecoder();
        Assert.Equal(BrowserAction.Delete, decoder.Next(PadState.Released with { Square = true }, ButtonMap.Default, true, false, 0)?.Action);
        Assert.Equal(BrowserAction.OpenBrowser, decoder.Next(PadState.Released with { Options = true }, ButtonMap.Default, true, false, 100)?.Action);
    }

    [Fact]
    public void RemappedOpenBrowserStillFiresOnThatButton()
    {
        var map = ButtonMap.Default.Assign(BrowserAction.OpenBrowser, PadButton.Cross);
        var decoder = new ActionDecoder();
        Assert.Null(decoder.Next(PadState.Released with { Options = true }, map, true, false, 0));
        Assert.Equal(BrowserAction.OpenBrowser, decoder.Next(PadState.Released with { Cross = true }, map, true, false, 100)?.Action);
    }

    [Fact]
    public void ACustomKeyFiresEvenWhenTheButtonHasNoAction()
    {
        var decoder = new ActionDecoder();
        var press = decoder.Next(
            PadState.Released with { L1 = true },
            ButtonMap.Default,
            true,
            false,
            0,
            button => button == PadButton.L1);
        Assert.Equal(PadButton.L1, press?.Button);
        Assert.Null(press?.Action);
    }

    [Fact]
    public void DisabledDropsEveryAction()
    {
        var decoder = new ActionDecoder();
        Assert.Null(decoder.Next(PadState.Released with { Options = true }, ButtonMap.Default, false, false, 0));
    }
}

public class CommandMapTests
{
    [Fact]
    public void AButtonKeepsItsOwnKeyboardOrMouseKey()
    {
        var map = CommandMap.Empty.Set(PadButton.Circle, new ButtonCommand(KeyChord.Of(Native.VkW), MouseKey.Right));
        var command = map.For(PadButton.Circle);
        Assert.Equal(MouseKey.Right, command?.Mouse);
        Assert.Equal("W", command?.Keys.Format());
        Assert.Null(map.For(PadButton.Cross));

        var cleared = map.Set(PadButton.Circle, ButtonCommand.Empty);
        Assert.Null(cleared.For(PadButton.Circle));
        Assert.Equal("右键", UiText.CommandText("zh", new ButtonCommand(KeyChord.Empty, MouseKey.Right)));
        Assert.Equal("滚轮上", UiText.CommandText("zh", new ButtonCommand(KeyChord.Empty, MouseKey.WheelUp)));
        Assert.Equal("Mouse 4", UiText.CommandText("en", new ButtonCommand(KeyChord.Empty, MouseKey.X1)));
        Assert.Equal("鼠标左键", UiText.MouseCommandTitle("zh", MouseKey.Left));
    }

    [Fact]
    public void ACustomLightCanBeSavedAndUsedAgain()
    {
        var state = new AppState(UserSettings.Default);
        state.RememberColor(12, 34, 56);
        state.RememberColor(12, 34, 56);
        Assert.Single(state.SavedColors);
        state.RememberColor(7, 8, 9);
        Assert.Equal(new LightColor(7, 8, 9), state.SavedColors[0]);
        Assert.Equal(new LightColor(12, 34, 56), state.SavedColors[1]);
        state.ForgetColor(new LightColor(7, 8, 9));
        Assert.Equal(new LightColor(12, 34, 56), Assert.Single(state.SavedColors));
        Assert.True(LightColor.TryParse("0C2238", out var parsed));
        Assert.Equal(new LightColor(12, 34, 56), parsed);
        Assert.False(LightColor.TryParse("blue", out _));
    }
}

public class LightReportTests
{
    [Fact]
    public void LightBytesSitInsideTheUsbReport()
    {
        var report = new byte[64];
        report[2] = 0x80;
        DualSenseLink.WriteLight(report, new PadLight(true, 0xE2, 0x3B, 0x3B, 1, 0x04, 2));
        Assert.Equal(0x95, report[2]);
        Assert.Equal(2, report[9]);
        Assert.Equal(0x02, report[39]);
        Assert.Equal(0x02, report[42]);
        Assert.Equal(1, report[43]);
        Assert.Equal(0x24, report[44]);
        Assert.Equal(0xE2, report[45]);
        Assert.Equal(0x3B, report[46]);
        Assert.Equal(0x3B, report[47]);

        DualSenseLink.WriteLight(report, new PadLight(false, 0xE2, 0x3B, 0x3B, 0, 0, 0));
        Assert.Equal(0, report[9]);
        Assert.Equal(0x02, report[39]);
        Assert.Equal(0x02, report[42]);
        Assert.Equal(0, report[44]);
        Assert.Equal(0, report[45]);
        Assert.Equal(0, report[47]);
    }

    [Fact]
    public void BluetoothOutputKeepsTheRequiredTag()
    {
        var logical = new byte[64];
        logical[0] = 0x02;
        logical[1] = 0x3F;
        logical[2] = 0x80;
        logical[45] = 0x3D;
        var first = DualSenseLink.BuildBluetoothReport(logical, 0);
        var next = DualSenseLink.BuildBluetoothReport(logical, 1);
        Assert.Equal(0x31, first[0]);
        Assert.Equal(0x00, first[1]);
        Assert.Equal(0x10, first[2]);
        Assert.Equal(0x3F, first[3]);
        Assert.Equal(0x80, first[4]);
        Assert.Equal(0x3D, first[47]);
        var colored = new byte[64];
        DualSenseLink.WriteLight(colored, new PadLight(true, 0x10, 0x20, 0x30, 1, 0, 0));
        var wrapped = DualSenseLink.BuildBluetoothReport(colored, 0);
        Assert.Equal(0x02, wrapped[41]);
        Assert.Equal(0x02, wrapped[44]);
        Assert.Equal(0x10, wrapped[47]);
        Assert.Equal(0x20, wrapped[48]);
        Assert.Equal(0x30, wrapped[49]);
        Assert.Equal(0x10, next[1]);
        Assert.NotEqual(first.AsSpan(74, 4).ToArray(), next.AsSpan(74, 4).ToArray());
        Assert.True(DualSenseLink.IsBluetoothPath(@"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&0002054c_pid&0ce6#x"));
    }
}

public class TrackpadTests
{
    [Fact]
    public void ReadsUsbTouchPoint()
    {
        var report = new byte[64];
        report[0] = 0x01;
        WriteTouch(report, 33, 3, 100, 200);
        report[37] = 0x80;
        var frame = TouchParser.Parse(report);
        Assert.Equal(3, frame.First.Id);
        Assert.Equal(100, frame.First.X);
        Assert.Equal(200, frame.First.Y);
        Assert.False(frame.Second.Active);
    }

    [Fact]
    public void BluetoothTouchIsShifted()
    {
        var report = new byte[78];
        report[0] = 0x31;
        WriteTouch(report, 34, 1, 10, 20);
        report[38] = 0x80;
        var frame = TouchParser.Parse(report);
        Assert.Equal(10, frame.First.X);
        Assert.Equal(20, frame.First.Y);
    }

    [Fact]
    public void OneFingerTapClicksAndADragDoesNot()
    {
        var pad = new Trackpad();
        pad.Update(Finger(100, 100), true, true, 0);
        var tap = pad.Update(default, true, true, 120);
        Assert.Contains(tap, item => item.Kind == TrackKind.LeftDown);
        Assert.Contains(tap, item => item.Kind == TrackKind.LeftUp);

        pad.Update(Finger(100, 100), true, true, 200);
        var drag = pad.Update(Finger(180, 100), true, true, 230);
        Assert.Contains(drag, item => item.Kind == TrackKind.Move && item.X == 80);
        var release = pad.Update(default, true, true, 260);
        Assert.DoesNotContain(release, item => item.Kind == TrackKind.LeftDown);
    }

    [Fact]
    public void TwoFingersScrollDown()
    {
        var pad = new Trackpad();
        pad.Update(Pair(400, 400, 600, 400), true, true, 0);
        var scrolled = pad.Update(Pair(400, 500, 600, 500), true, true, 40);
        Assert.Contains(scrolled, item => item.Kind == TrackKind.Wheel && item.Y < 0);
        Assert.DoesNotContain(scrolled, item => item.Kind is TrackKind.ZoomIn or TrackKind.ZoomOut);
    }

    [Fact]
    public void SpreadZoomsInOnceUntilTheFingersMoveAgain()
    {
        var pad = new Trackpad();
        pad.Update(Pair(500, 400, 700, 400), true, true, 0);
        var first = pad.Update(Pair(350, 400, 950, 400), true, true, 40);
        var held = pad.Update(Pair(350, 400, 950, 400), true, true, 50);
        Assert.Equal(1, first.Count(item => item.Kind == TrackKind.ZoomIn));
        Assert.DoesNotContain(held, item => item.Kind == TrackKind.ZoomIn);
    }

    [Fact]
    public void PinchZoomsOut()
    {
        var pad = new Trackpad();
        pad.Update(Pair(200, 400, 900, 400), true, true, 0);
        var pinched = pad.Update(Pair(450, 400, 550, 400), true, true, 40);
        Assert.Contains(pinched, item => item.Kind == TrackKind.ZoomOut);
    }

    [Fact]
    public void TwoFingerTapClosesAndASwipeDoesNot()
    {
        var pad = new Trackpad();
        pad.Update(Pair(400, 400, 460, 400), true, true, 0);
        var tap = pad.Update(default, true, true, 100);
        Assert.Contains(tap, item => item.Kind == TrackKind.CloseTab);

        pad.Update(Pair(400, 400, 460, 400), true, true, 200);
        pad.Update(Pair(400, 600, 460, 600), true, true, 240);
        var release = pad.Update(default, true, true, 280);
        Assert.DoesNotContain(release, item => item.Kind == TrackKind.CloseTab);
    }

    [Fact]
    public void CircleStartsFree()
    {
        var decoder = new ActionDecoder();
        Assert.Null(decoder.Next(PadState.Released with { Circle = true }, ButtonMap.Default, true, false, 0));
    }

    static TouchFrame Finger(int x, int y) => new(new TouchContact(true, 1, x, y), TouchContact.Empty, false);

    static TouchFrame Pair(int x1, int y1, int x2, int y2) =>
        new(new TouchContact(true, 1, x1, y1), new TouchContact(true, 2, x2, y2), false);

    static void WriteTouch(byte[] report, int offset, int id, int x, int y)
    {
        report[offset] = (byte)id;
        report[offset + 1] = (byte)(x & 0xFF);
        report[offset + 2] = (byte)(((x >> 8) & 0x0F) | ((y & 0x0F) << 4));
        report[offset + 3] = (byte)((y >> 4) & 0xFF);
    }
}

public class StickTests
{
    [Fact]
    public void CenterStickIsQuietAndAHardPushIsNot()
    {
        Assert.Equal((0, 0), StickMath.Deflection(128, 128));
        Assert.True(StickMath.Deflection(255, 128).X > 0);
        Assert.True(StickMath.Deflection(128, 0).Y < 0);
    }

    [Fact]
    public void TriggerFiresOnceUntilItIsReleased()
    {
        var latch = new TriggerLatch();
        Assert.False(latch.Pull(100));
        Assert.True(latch.Pull(200));
        Assert.False(latch.Pull(220));
        Assert.False(latch.Pull(20));
        Assert.True(latch.Pull(190));
    }

    [Fact]
    public void ShortPsPressCountsAndALongHoldDoesNot()
    {
        var watch = new PsWatch();
        Assert.False(watch.Released(true, 0));
        Assert.True(watch.Released(false, 200));
        Assert.False(watch.Released(true, 1_000));
        Assert.False(watch.Released(false, 1_900));
    }

    [Fact]
    public void LegacyButtonMapUpgradesToThePointerLayout()
    {
        Assert.True(ButtonMap.Legacy.Matches(ButtonMap.Legacy));
        Assert.False(ButtonMap.Default.Matches(ButtonMap.Legacy));
        Assert.Equal(BrowserAction.Activate, ButtonMap.Default.ActionFor(PadButton.Cross));
        Assert.Equal(BrowserAction.Delete, ButtonMap.Default.ActionFor(PadButton.Square));
        Assert.Equal(BrowserAction.PreviousTab, ButtonMap.Default.ActionFor(PadButton.Up));
        Assert.Equal(BrowserAction.Forward, ButtonMap.Default.ActionFor(PadButton.Right));
        Assert.Equal(ButtonMap.Default, SettingsStore.Upgrade(ButtonMap.Basic));
        Assert.Equal(ButtonMap.Default, SettingsStore.Upgrade(ButtonMap.SavedFactory));
        Assert.Equal(ButtonMap.Default, SettingsStore.Upgrade(ButtonMap.FactoryShortcuts));
    }
}

public class ShortcutLayoutTests
{
    [Fact]
    public void KeyboardInputIs40BytesOnX64()
    {
        Assert.Equal(40, Marshal.SizeOf<Native.INPUT>());
    }

    [Fact]
    public void DefaultChordsMatchTheBrowserKeys()
    {
        Assert.Equal("Ctrl+T", KeyChord.DefaultFor(BrowserAction.NewTab).Format());
        Assert.Equal("Ctrl+Shift+Tab", KeyChord.DefaultFor(BrowserAction.PreviousTab).Format());
        Assert.Equal("F5", KeyChord.DefaultFor(BrowserAction.Refresh).Format());
        Assert.Equal("—", KeyChord.DefaultFor(BrowserAction.OpenBrowser).Format());
        Assert.Equal("Backspace", KeyChord.DefaultFor(BrowserAction.Delete).Format());
    }

    [Fact]
    public void CustomChordReplacesOnlyThatAction()
    {
        var map = ShortcutMap.Default.Set(BrowserAction.Refresh, KeyChord.Of(Native.VkControl, 0x52));
        Assert.Equal("Ctrl+R", map.For(BrowserAction.Refresh).Format());
        Assert.Equal("Ctrl+T", map.For(BrowserAction.NewTab).Format());
        Assert.Equal("F5", map.Set(BrowserAction.Refresh, KeyChord.DefaultFor(BrowserAction.Refresh)).For(BrowserAction.Refresh).Format());
    }

    [Fact]
    public void KeyboardTypeFollowsTheOperatingSystem()
    {
        Assert.Equal("Windows", KeyboardProfile.Current.SystemName);
        Assert.Equal("Win", KeyboardProfile.Current.SuperKeyName);
        Assert.Equal(Native.VkLWin, KeyboardProfile.Current.SuperKey);
        Assert.Equal("Win", KeyboardProfile.FromOperatingSystem(windows: true, mac: false).SuperKeyName);
        Assert.Equal("Cmd", KeyboardProfile.FromOperatingSystem(windows: false, mac: true).SuperKeyName);
        Assert.Equal("Super", KeyboardProfile.FromOperatingSystem(windows: false, mac: false).SuperKeyName);
        Assert.Equal("Win", KeyChord.Of(Native.VkLWin).Format());
        Assert.Equal("Ctrl+Win+E", KeyChord.Of(Native.VkControl, Native.VkLWin, 0x45).Format());
    }

    [Fact]
    public void SpeakerPathUsesTheRightChannelAndTheVolumeRange()
    {
        var report = new byte[64];
        report[1] = 0x3F;
        report[2] = 0x80;
        DualSenseLink.WriteAudio(report, 100);
        Assert.Equal(0x64, report[6]);
        Assert.Equal(0x30, report[8]);
        Assert.Equal(0x02, report[38]);
        Assert.NotEqual(0, report[1] & 0x80);

        DualSenseLink.WriteAudio(report, 0);
        Assert.Equal(0, report[6]);
        Assert.Equal(0, report[8]);
        Assert.Equal(0x3D, DualSenseLink.SpeakerVolume(1));
    }

    [Fact]
    public void ButtonSoundsArePackedInTheApp()
    {
        var names = typeof(DualSenseLink).Assembly.GetManifestResourceNames();
        Assert.Contains("DualSensePcController.Sounds.confirm.mp3", names);
        Assert.Contains("DualSensePcController.Sounds.cancel.mp3", names);
        Assert.Contains("DualSensePcController.Sounds.button_press.mp3", names);
        Assert.Contains("DualSensePcController.Sounds.success.mp3", names);
        Assert.Contains("DualSensePcController.Sounds.rotation_tilt.mp3", names);
    }

    [Fact]
    public void TestClipIsFoundUnderANestedFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "dualsense-clip-" + Guid.NewGuid().ToString("N"));
        var nested = Path.Combine(root, "album");
        Directory.CreateDirectory(nested);
        var file = Path.Combine(nested, "Extreme Ways.mp3");
        File.WriteAllBytes(file, new byte[] { 0 });
        try
        {
            Assert.Equal(file, ClipLibrary.Find(new[] { root }, 3));
            Assert.Null(ClipLibrary.Find(new string[] { root }, 0));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
