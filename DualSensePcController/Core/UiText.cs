namespace DualSensePcController.Core;

public static class UiText
{
    public static bool IsEnglish(string language) => language == "en";

    public static string Status(string language, LinkKind kind) => kind switch
    {
        LinkKind.Usb => "USB",
        LinkKind.Bluetooth => IsEnglish(language) ? "Bluetooth" : "蓝牙",
        LinkKind.Busy => IsEnglish(language) ? "In use" : "被占用",
        _ => IsEnglish(language) ? "Not connected" : "未连接"
    };

    public static string BusyDetail(string language) => IsEnglish(language)
        ? "The controller is in use by another program. Turn off PlayStation controller support in Steam, or quit the program using it, then reconnect."
        : "手柄正被其他程序占用。请在 Steam 中关闭 PlayStation 控制器支持，或退出占用程序，然后重新连接。";

    public static string HapticFailed(string language) => IsEnglish(language)
        ? "Haptic output did not apply."
        : "手感输出未生效";

    public static string SpeakerMissing(string language) => IsEnglish(language)
        ? "Controller speaker was not found."
        : "未找到手柄扬声器";

    public static string ClipMissing(string language) => IsEnglish(language)
        ? "Place your own Extreme Ways audio beside the app, in Music, or in AppData\\DualSensePcController. The test plays the first 10 seconds. Without that file it plays a short tone on the controller speaker."
        : "把你自己的《Extreme Ways》放到软件旁边、音乐文件夹，或 AppData\\DualSensePcController。测试会播放前 10 秒。找不到文件时，改为在手柄喇叭上播一段测试音。";

    public static string ActionName(string language, BrowserAction action) => action switch
    {
        BrowserAction.OpenBrowser => IsEnglish(language) ? "Open browser" : "打开浏览器",
        BrowserAction.NewTab => IsEnglish(language) ? "New tab" : "新建标签",
        BrowserAction.CloseTab => IsEnglish(language) ? "Close tab" : "关闭标签",
        BrowserAction.PreviousTab => IsEnglish(language) ? "Previous tab" : "上一个标签",
        BrowserAction.NextTab => IsEnglish(language) ? "Next tab" : "下一个标签",
        BrowserAction.Back => IsEnglish(language) ? "Back" : "后退",
        BrowserAction.Forward => IsEnglish(language) ? "Forward" : "前进",
        BrowserAction.ZoomOut => IsEnglish(language) ? "Zoom out" : "缩小",
        BrowserAction.ZoomIn => IsEnglish(language) ? "Zoom in" : "放大",
        BrowserAction.Activate => IsEnglish(language) ? "Select" : "确认",
        BrowserAction.Delete => IsEnglish(language) ? "Delete" : "删除",
        BrowserAction.Refresh => IsEnglish(language) ? "Refresh" : "刷新",
        _ => ""
    };

    public static string? GestureLabel(string language, BrowserAction action) => action switch
    {
        BrowserAction.ZoomOut => IsEnglish(language) ? "Pinch" : "捏合",
        BrowserAction.ZoomIn => IsEnglish(language) ? "Spread" : "张开",
        BrowserAction.CloseTab => IsEnglish(language) ? "2-tap" : "双点",
        _ => null
    };

    public static string BindingLabel(string language, ButtonMap map, BrowserAction action, bool capturing)
    {
        if (capturing)
            return PressButton(language);
        var bound = map.Label(action);
        var gesture = GestureLabel(language, action);
        if (gesture is null)
            return bound;
        return bound == "—" ? gesture : $"{bound}  /  {gesture}";
    }

    public static string CollapsedHint(string language, string button) => IsEnglish(language)
        ? $"{button}: Open browser"
        : $"{button}：打开浏览器";

    public static string ButtonName(PadButton button) => button switch
    {
        PadButton.Square => "□",
        PadButton.Cross => "×",
        PadButton.Circle => "○",
        PadButton.Triangle => "△",
        PadButton.Up => "↑",
        PadButton.Down => "↓",
        PadButton.Left => "←",
        PadButton.Right => "→",
        _ => button.ToString()
    };

    public static string ButtonTitle(string language, PadButton button) => button switch
    {
        PadButton.Options => IsEnglish(language) ? "Options" : "选项",
        PadButton.Square => IsEnglish(language) ? "Square" : "方块",
        PadButton.Up => IsEnglish(language) ? "D-pad up" : "方向上",
        PadButton.Down => IsEnglish(language) ? "D-pad down" : "方向下",
        PadButton.Left => IsEnglish(language) ? "D-pad left" : "方向左",
        PadButton.Right => IsEnglish(language) ? "D-pad right" : "方向右",
        PadButton.Cross => IsEnglish(language) ? "Cross" : "叉",
        PadButton.Triangle => IsEnglish(language) ? "Triangle" : "三角",
        PadButton.Circle => IsEnglish(language) ? "Circle" : "圆",
        PadButton.Create => IsEnglish(language) ? "Create" : "创建",
        PadButton.L3 => IsEnglish(language) ? "Left stick" : "左摇杆",
        PadButton.R3 => IsEnglish(language) ? "Right stick" : "右摇杆",
        PadButton.Touch => IsEnglish(language) ? "Touchpad" : "触摸板",
        PadButton.PS => "PS",
        _ => button.ToString()
    };

    public static string LightLabel(string language) => IsEnglish(language) ? "Light" : "灯光";

    public static string LightOff(string language) => IsEnglish(language) ? "Off" : "关";

    public static string ResetBindings(string language) => IsEnglish(language) ? "Default buttons" : "默认键位";

    public static string BindHint(string language) => IsEnglish(language)
        ? "Click a button on the controller, then press a keyboard key or a mouse button. It is saved on that button."
        : "点手柄上的一个键，再按键盘或鼠标，就会保存到这个键。";

    public static string FacePrompt(string language, PadButton button) => IsEnglish(language)
        ? $"Select a mouse or keyboard command for {ButtonTitle(language, button)}"
        : $"为 {ButtonTitle(language, button)} 选择鼠标或键盘命令";

    public static string FaceMouseHint(string language) => IsEnglish(language)
        ? "Click a command below, or press that mouse button on the empty part of the diagram. Esc cancels."
        : "点下面的命令，或在图的空白处直接按鼠标键、滚轮。Esc 取消。";

    public static string FaceKeyboardHint(string language, string superKey) => IsEnglish(language)
        ? $"Click a key, or press it on your keyboard. Turn on Ctrl, Shift, Alt, or {superKey} first for a chord. {superKey} can also be the key itself. Esc here is saved; the physical Esc key cancels."
        : $"点下面的键，或直接按键盘。先点 Ctrl、Shift、Alt 或 {superKey}，再点主键。{superKey} 也可以单独作为按键。这里的 Esc 会保存。键盘上的 Esc 是取消。";

    public static string HelperMouse(string language) => IsEnglish(language) ? "Mouse" : "鼠标";

    public static string HelperKeyboard(string language) => IsEnglish(language) ? "Keyboard" : "键盘";

    public static string SaveColor(string language) => IsEnglish(language) ? "Save color" : "保存颜色";

    public static string SavedColors(string language) => IsEnglish(language) ? "Saved colors" : "已保存的颜色";

    public static string SavedColorsEmpty(string language) => IsEnglish(language)
        ? "Save the current color, then click it here to use it again. Right-click a saved color to remove it."
        : "把当前颜色存下来，之后点这里就能再用。右键已保存的颜色可以删掉。";

    public static string RemoveColor(string language) => IsEnglish(language) ? "Right-click to remove" : "右键删除";

    public static string CurrentCommand(string language, ButtonCommand command) => IsEnglish(language)
        ? $"Current: {CommandText(language, command)}"
        : $"当前：{CommandText(language, command)}";

    public static string MouseName(string language, MouseKey mouse) => mouse switch
    {
        MouseKey.Left => IsEnglish(language) ? "Left click" : "左键",
        MouseKey.Right => IsEnglish(language) ? "Right click" : "右键",
        MouseKey.Middle => IsEnglish(language) ? "Middle click" : "中键",
        MouseKey.X1 => IsEnglish(language) ? "Mouse 4" : "侧键4",
        MouseKey.X2 => IsEnglish(language) ? "Mouse 5" : "侧键5",
        MouseKey.WheelUp => IsEnglish(language) ? "Scroll up" : "滚轮上",
        MouseKey.WheelDown => IsEnglish(language) ? "Scroll down" : "滚轮下",
        _ => "—"
    };

    public static string MouseCommandTitle(string language, MouseKey mouse) => mouse switch
    {
        MouseKey.Left => IsEnglish(language) ? "Left Mouse Click" : "鼠标左键",
        MouseKey.Right => IsEnglish(language) ? "Right Mouse Click" : "鼠标右键",
        MouseKey.Middle => IsEnglish(language) ? "Middle Mouse Click" : "鼠标中键",
        MouseKey.X1 => IsEnglish(language) ? "Mouse 4 Click" : "鼠标侧键 4",
        MouseKey.X2 => IsEnglish(language) ? "Mouse 5 Click" : "鼠标侧键 5",
        MouseKey.WheelUp => IsEnglish(language) ? "Scroll Wheel Up" : "滚轮向上",
        MouseKey.WheelDown => IsEnglish(language) ? "Scroll Wheel Down" : "滚轮向下",
        _ => "—"
    };

    public static string CommandText(string language, ButtonCommand command)
    {
        var parts = new List<string>();
        if (!command.Keys.IsEmpty)
            parts.Add(command.Keys.Format());
        if (command.Mouse != MouseKey.None)
            parts.Add(MouseName(language, command.Mouse));
        return parts.Count == 0 ? "—" : string.Join(" + ", parts);
    }

    public static string ButtonJob(
        string language,
        PadButton button,
        ButtonCommand? custom,
        ButtonMap map,
        ShortcutMap shortcuts,
        bool editing)
    {
        if (editing)
            return PressShortcut(language);
        if (custom is { IsEmpty: false } command)
            return CommandText(language, command);
        var action = map.ActionFor(button);
        if (action is null)
            return "—";
        var chord = shortcuts.For(action.Value);
        if (!chord.IsEmpty)
            return chord.Format();
        return action.Value switch
        {
            BrowserAction.Activate => MouseName(language, MouseKey.Left),
            BrowserAction.OpenBrowser => IsEnglish(language) ? "Browser" : "浏览器",
            _ => "—"
        };
    }

    public static string ClearKey(string language) => IsEnglish(language) ? "Clear" : "清除";

    public static string WaitForPs(string language) => IsEnglish(language)
        ? "Press the PS button to start"
        : "按下手柄 PS 键后开始";

    public static string Sound(string language) => IsEnglish(language) ? "Sound" : "音效";

    public static string Rumble(string language) => IsEnglish(language) ? "Vibration" : "震动";

    public static string SectionKeys(string language) => IsEnglish(language) ? "Buttons" : "键位";

    public static string SectionSound(string language) => IsEnglish(language) ? "Sound" : "音效";

    public static string SectionRumble(string language) => IsEnglish(language) ? "Vibration" : "震动";

    public static string SectionLight(string language) => IsEnglish(language) ? "Lights" : "灯光";

    public static string Volume(string language) => IsEnglish(language) ? "Volume" : "音量";

    public static string Motor(string language) => IsEnglish(language) ? "Motors" : "马达强度";

    public static string TriggerFeel(string language) => IsEnglish(language) ? "Triggers" : "扳机强度";

    public static string TriggerNote(string language) => IsEnglish(language)
        ? "Back and forward give the adaptive triggers a short pulse. Keep this low if it feels sharp."
        : "后退和前进会让自适应扳机轻轻顶一下。觉得硬就把它调低，0 是关闭。";

    public static string Brightness(string language) => IsEnglish(language) ? "Brightness" : "亮度";

    public static string BrightHigh(string language) => IsEnglish(language) ? "High" : "高";

    public static string BrightMedium(string language) => IsEnglish(language) ? "Medium" : "中";

    public static string BrightLow(string language) => IsEnglish(language) ? "Low" : "低";

    public static string PlayerLeds(string language) => IsEnglish(language) ? "Player lights" : "玩家灯";

    public static string PlayerOff(string language) => IsEnglish(language) ? "Off" : "关";

    public static string PlayerCenter(string language) => IsEnglish(language) ? "Center" : "中";

    public static string PlayerInner(string language) => IsEnglish(language) ? "Inner" : "内";

    public static string PlayerOuter(string language) => IsEnglish(language) ? "Outer" : "外";

    public static string PlayerAll(string language) => IsEnglish(language) ? "All" : "全";

    public static string MuteLed(string language) => IsEnglish(language) ? "Mute light" : "静音灯";

    public static string MuteOn(string language) => IsEnglish(language) ? "On" : "亮";

    public static string MuteBlink(string language) => IsEnglish(language) ? "Blink" : "闪";

    public static string PreviewSound(string language) => IsEnglish(language) ? "Preview sound" : "试听";

    public static string PreviewRumble(string language) => IsEnglish(language) ? "Preview motors" : "试马达";

    public static string PreviewTrigger(string language) => IsEnglish(language) ? "Preview triggers" : "试扳机";

    public static string OpenChip(string language, string button) => IsEnglish(language)
        ? $"{button}  Open"
        : $"{button}  打开";

    public static string PageChip(string language) => IsEnglish(language)
        ? "L2  Back     R2  Forward"
        : "L2  上一页     R2  下一页";

    public static string PressButton(string language) => IsEnglish(language) ? "Press" : "按下";

    public static string PressShortcut(string language) => IsEnglish(language) ? "Press keys" : "按下键盘";

    public static string PickColor(string language) => IsEnglish(language) ? "Pick color" : "选择颜色";

    public static string Red(string language) => IsEnglish(language) ? "Red" : "红";

    public static string Green(string language) => IsEnglish(language) ? "Green" : "绿";

    public static string Blue(string language) => IsEnglish(language) ? "Blue" : "蓝";

    public static string PageTitle(string language) => IsEnglish(language) ? "Controller" : "控制器";

    public static string PageSubtitle(string language) => IsEnglish(language)
        ? "Desktop controls"
        : "电脑操作";

    public static string Enable(string language) => IsEnglish(language) ? "Enabled" : "启用";

    public static string LanguageLabel(string language) => IsEnglish(language) ? "Language" : "语言";

    public static string ConnectionLabel(string language) => IsEnglish(language) ? "Connection" : "连接";

    public static string SelfTest(string language) => IsEnglish(language) ? "Haptic test" : "手感自检";

    public static string Testing(string language) => IsEnglish(language) ? "Testing…" : "自检中…";

    public static string Open(string language) => IsEnglish(language) ? "Open" : "打开";

    public static string Exit(string language) => IsEnglish(language) ? "Exit" : "退出";

    public static string KeyLabel(BrowserAction action) => action switch
    {
        BrowserAction.OpenBrowser => "Options",
        BrowserAction.NewTab => "□",
        BrowserAction.PreviousTab => "↑",
        BrowserAction.NextTab => "↓",
        BrowserAction.Back => "←  /  L2",
        BrowserAction.Forward => "→  /  R2",
        _ => "×"
    };

    public static string ShortcutLabel(BrowserAction action) => action switch
    {
        BrowserAction.OpenBrowser => "",
        BrowserAction.NewTab => "Ctrl+T",
        BrowserAction.CloseTab => "Ctrl+W",
        BrowserAction.PreviousTab => "Ctrl+Shift+Tab",
        BrowserAction.NextTab => "Ctrl+Tab",
        BrowserAction.Back => "Alt+Left",
        BrowserAction.Forward => "Alt+Right",
        BrowserAction.ZoomOut => "Ctrl+-",
        BrowserAction.ZoomIn => "Ctrl++",
        BrowserAction.Activate => "",
        BrowserAction.Refresh => "F5",
        BrowserAction.Delete => "Backspace",
        _ => ""
    };

    public static string InstallService(string language) => IsEnglish(language)
        ? "The input service runs as LocalSystem and only accepts DualSense PC on this PC. One administrator confirmation installs it. Lock screen, sign-in, and UAC typing need it. Ordinary windows can still be typed in without it."
        : "输入服务以 LocalSystem 运行，只接受这台电脑上的 DualSense PC。安装需要一次管理员确认。锁屏、登录和 UAC 上的输入需要它。不安装也可以在普通窗口里输入。";

    public static string KeyboardSection(string language) => IsEnglish(language) ? "Keyboard" : "键盘";

    public static string KeyboardLook(string language) => IsEnglish(language) ? "Appearance" : "外观";

    public static string KeyboardHighlight(string language) => IsEnglish(language) ? "Highlight" : "高亮";

    public static string KeyboardDark(string language) => IsEnglish(language) ? "Dark" : "深色";

    public static string KeyboardLight(string language) => IsEnglish(language) ? "Light" : "浅色";

    public static string KeyboardPlain(string language) => IsEnglish(language) ? "Plain" : "素色";

    public static string ScreenKeyboard(string language) => IsEnglish(language) ? "Screen keyboard" : "屏幕键盘";

    public static string InputService(string language) => IsEnglish(language) ? "Input service" : "输入服务";

    public static string InputServiceRunning(string language) => IsEnglish(language) ? "Input service is running" : "输入服务运行中";

    public static string TempBinding(string language) => IsEnglish(language) ? "Temporary keys" : "临时键位";

    public static string TempWaitButton(string language) => IsEnglish(language) ? "Press a controller button for this screen" : "按下手柄键，只用于这个界面";

    public static string TempWaitChord(string language) => IsEnglish(language) ? "Press the keyboard shortcut. Esc cancels." : "按下键盘组合键。Esc 取消。";

    public static string ClearSurface(string language) => IsEnglish(language) ? "Clear this screen" : "清除此界面";

    public static string EnglishSuggestions(string language) => IsEnglish(language) ? "English suggestions" : "英文候选";

    public static string OtherLanguages(string language) => IsEnglish(language) ? "Other languages" : "其他语言";

    public static string VoiceInput(string language) => IsEnglish(language) ? "Voice" : "语音";

    public static string LocalOnly(string language) => IsEnglish(language)
        ? "Suggestions stay on this PC. Other languages and voice stay off and do not download anything."
        : "候选留在本机。其他语言和语音默认关闭，不联网，也不下载模型。";

    public static string SurfaceMissing(string language) => IsEnglish(language)
        ? "Rest the pointer on the other window first."
        : "先把指针停在那个界面上。";

    public static string GamePausedHint(string language) => IsEnglish(language)
        ? "Fullscreen game paused input. Press PS to resume."
        : "全屏游戏已暂停输入。按 PS 恢复。";
}
