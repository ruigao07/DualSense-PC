using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using DualSensePcController.Core;
using Key = System.Windows.Input.Key;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DualSensePcController;

public partial class MainWindow : Window
{
    readonly Session session;
    readonly Action toggleKeyboard;
    string surfaceSummary = "";
    readonly BindingRow[] rows;
    readonly List<(ushort Vk, Button Button)> keyCaps = new();
    readonly KeyboardProfile keyboard = KeyboardProfile.Current;
    Button? modCtrl;
    Button? modShift;
    Button? modAlt;
    Button? modSuper;
    Button? keyboardClear;
    bool refreshing;
    bool ready;
    int section;
    int helperTab;
    bool chordCtrl;
    bool chordShift;
    bool chordAlt;
    bool chordSuper;
    bool winDown;
    PadButton? chordFace;

    public MainWindow(Session session, Action toggleKeyboard)
    {
        this.session = session;
        this.toggleKeyboard = toggleKeyboard;
        InitializeComponent();
        Icon = IconFactory.WindowIcon();
        rows = Enum.GetValues<BrowserAction>().Select(action => new BindingRow(action)).ToArray();
        Bindings.ItemsSource = rows;
        Face.Picked += button => session.BeginFace(button);
        session.State.PropertyChanged += OnState;
        EnableBox.Checked += EnableChanged;
        EnableBox.Unchecked += EnableChanged;
        SoundBox.Checked += SoundChanged;
        SoundBox.Unchecked += SoundChanged;
        RumbleBox.Checked += RumbleChanged;
        RumbleBox.Unchecked += RumbleChanged;
        EnglishCompletionBox.Checked += EnglishChanged;
        EnglishCompletionBox.Unchecked += EnglishChanged;
        OtherLanguagesBox.Checked += OtherLanguagesChanged;
        OtherLanguagesBox.Unchecked += OtherLanguagesChanged;
        VoiceBox.Checked += VoiceChanged;
        VoiceBox.Unchecked += VoiceChanged;
        BuildKeyboard();
        Apply();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var dark = 1;
        if (Native.DwmSetWindowAttribute(hwnd, Native.DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
            Native.DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
        FitToScreen();
    }

    void FitToScreen()
    {
        var work = SystemParameters.WorkArea;
        MaxWidth = work.Width;
        MaxHeight = work.Height;
        if (MinHeight > work.Height)
            MinHeight = work.Height;
        if (MinWidth > work.Width)
            MinWidth = work.Width;
        if (Width > work.Width)
            Width = work.Width;
        if (Height > work.Height)
            Height = work.Height;
        if (Left < work.Left)
            Left = work.Left;
        if (Top < work.Top)
            Top = work.Top;
        if (Left + Width > work.Right)
            Left = Math.Max(work.Left, work.Right - Width);
        if (Top + Height > work.Bottom)
            Top = Math.Max(work.Top, work.Bottom - Height);
    }

    void OnState(object? sender, PropertyChangedEventArgs e) => Apply();

    void Apply()
    {
        var state = session.State;
        refreshing = true;
        PageTitle.Text = UiText.PageTitle(state.Language);
        PageSubtitle.Text = state.Armed
            ? UiText.PageSubtitle(state.Language)
            : UiText.WaitForPs(state.Language);
        EnableLabel.Text = UiText.Enable(state.Language);
        SoundTitle.Text = UiText.SectionSound(state.Language);
        SoundLabel.Text = UiText.Sound(state.Language);
        VolumeLabel.Text = UiText.Volume(state.Language);
        PreviewSoundButton.Content = UiText.PreviewSound(state.Language);
        RumbleTitle.Text = UiText.SectionRumble(state.Language);
        RumbleLabel.Text = UiText.Rumble(state.Language);
        MotorLabel.Text = UiText.Motor(state.Language);
        TriggerLabel.Text = UiText.TriggerFeel(state.Language);
        TriggerNoteText.Text = UiText.TriggerNote(state.Language);
        PreviewRumbleButton.Content = UiText.PreviewRumble(state.Language);
        PreviewTriggerButton.Content = UiText.PreviewTrigger(state.Language);
        LightTitle.Text = UiText.SectionLight(state.Language);
        LanguageLabel.Text = UiText.LanguageLabel(state.Language);
        ConnectionLabel.Text = UiText.ConnectionLabel(state.Language);
        ConnectionValue.Text = UiText.Status(state.Language, state.Link);
        StatusText.Text = ConnectionValue.Text;
        EnableBox.IsChecked = state.Enabled;
        SoundBox.IsChecked = state.SoundOn;
        RumbleBox.IsChecked = state.RumbleOn;
        SoundSlider.Value = state.SoundVolume;
        RumbleSlider.Value = state.RumbleLevel;
        TriggerSlider.Value = state.TriggerLevel;
        TestButton.Content = state.SelfTestRunning ? UiText.Testing(state.Language) : UiText.SelfTest(state.Language);
        TestButton.IsEnabled = !state.SelfTestRunning && state.Link is LinkKind.Usb or LinkKind.Bluetooth;
        LightLabel.Text = UiText.LightLabel(state.Language);
        LightOff.Content = UiText.LightOff(state.Language);
        PickColorButton.Content = UiText.PickColor(state.Language);
        RedLabel.Text = UiText.Red(state.Language);
        GreenLabel.Text = UiText.Green(state.Language);
        BlueLabel.Text = UiText.Blue(state.Language);
        SaveColorButton.Content = UiText.SaveColor(state.Language);
        SavedColorsLabel.Text = UiText.SavedColors(state.Language);
        SavedColorsEmpty.Visibility = state.SavedColors.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SavedColorsEmpty.Text = UiText.SavedColorsEmpty(state.Language);
        ShowSavedColors(state);
        RedSlider.Value = state.LightR;
        GreenSlider.Value = state.LightG;
        BlueSlider.Value = state.LightB;
        ColorSwatch.Background = new SolidColorBrush(Color.FromRgb(state.LightR, state.LightG, state.LightB));
        BrightnessLabel.Text = UiText.Brightness(state.Language);
        BrightHigh.Content = UiText.BrightHigh(state.Language);
        BrightMedium.Content = UiText.BrightMedium(state.Language);
        BrightLow.Content = UiText.BrightLow(state.Language);
        PlayerLabel.Text = UiText.PlayerLeds(state.Language);
        PlayerOffButton.Content = UiText.PlayerOff(state.Language);
        PlayerCenterButton.Content = UiText.PlayerCenter(state.Language);
        PlayerInnerButton.Content = UiText.PlayerInner(state.Language);
        PlayerOuterButton.Content = UiText.PlayerOuter(state.Language);
        PlayerAllButton.Content = UiText.PlayerAll(state.Language);
        MuteLabel.Text = UiText.MuteLed(state.Language);
        MuteOffButton.Content = UiText.LightOff(state.Language);
        MuteOnButton.Content = UiText.MuteOn(state.Language);
        MuteBlinkButton.Content = UiText.MuteBlink(state.Language);
        TabKeys.Content = UiText.SectionKeys(state.Language);
        TabSound.Content = UiText.SectionSound(state.Language);
        TabRumble.Content = UiText.SectionRumble(state.Language);
        TabLight.Content = UiText.SectionLight(state.Language);
        TabKeyboard.Content = UiText.KeyboardSection(state.Language);
        ResetButton.Content = UiText.ResetBindings(state.Language);
        BindHint.Text = UiText.BindHint(state.Language);
        if (state.FaceEdit != chordFace)
        {
            chordFace = state.FaceEdit;
            chordCtrl = chordShift = chordAlt = chordSuper = false;
            winDown = false;
        }
        BindHelper.Visibility = state.FaceEdit is PadButton ? Visibility.Visible : Visibility.Collapsed;
        HelperMouseTab.Content = UiText.HelperMouse(state.Language);
        HelperKeyboardTab.Content = UiText.HelperKeyboard(state.Language);
        MarkHelperTab(HelperMouseTab, helperTab == 0);
        MarkHelperTab(HelperKeyboardTab, helperTab == 1);
        MouseHelper.Visibility = helperTab == 0 ? Visibility.Visible : Visibility.Collapsed;
        KeyboardHelper.Visibility = helperTab == 1 ? Visibility.Visible : Visibility.Collapsed;
        PaintChord(modCtrl, chordCtrl);
        PaintChord(modShift, chordShift);
        PaintChord(modAlt, chordAlt);
        PaintChord(modSuper, chordSuper);
        if (keyboardClear is not null)
            keyboardClear.Content = UiText.ClearKey(state.Language);
        MousePickLeft.Content = UiText.MouseCommandTitle(state.Language, MouseKey.Left);
        MousePickRight.Content = UiText.MouseCommandTitle(state.Language, MouseKey.Right);
        MousePickMiddle.Content = UiText.MouseCommandTitle(state.Language, MouseKey.Middle);
        MousePickX1.Content = UiText.MouseCommandTitle(state.Language, MouseKey.X1);
        MousePickX2.Content = UiText.MouseCommandTitle(state.Language, MouseKey.X2);
        MousePickWheelUp.Content = UiText.MouseCommandTitle(state.Language, MouseKey.WheelUp);
        MousePickWheelDown.Content = UiText.MouseCommandTitle(state.Language, MouseKey.WheelDown);
        ClearFaceButton.Content = UiText.ClearKey(state.Language);
        if (state.FaceEdit is PadButton faceButton)
        {
            HelperTitle.Text = UiText.FacePrompt(state.Language, faceButton);
            HelperNote.Text = helperTab == 0
                ? UiText.FaceMouseHint(state.Language)
                : UiText.FaceKeyboardHint(state.Language, keyboard.SuperKeyName);
            var command = state.Commands.For(faceButton);
            HelperCurrent.Text = command is ButtonCommand bound
                ? UiText.CurrentCommand(state.Language, bound)
                : "";
            var mouse = command?.Mouse ?? MouseKey.None;
            MarkCommand(MousePickLeft, mouse == MouseKey.Left);
            MarkCommand(MousePickRight, mouse == MouseKey.Right);
            MarkCommand(MousePickMiddle, mouse == MouseKey.Middle);
            MarkCommand(MousePickX1, mouse == MouseKey.X1);
            MarkCommand(MousePickX2, mouse == MouseKey.X2);
            MarkCommand(MousePickWheelUp, mouse == MouseKey.WheelUp);
            MarkCommand(MousePickWheelDown, mouse == MouseKey.WheelDown);
            ushort? currentKey = command is ButtonCommand boundKey && boundKey.Mouse == MouseKey.None && !boundKey.Keys.IsEmpty
                ? boundKey.Keys.Keys[^1]
                : null;
            foreach (var (vk, cap) in keyCaps)
                MarkCommand(cap, currentKey == vk);
        }

        Face.Show(state);
        MarkLight(LightBlue, state.LightOn && state.LightR == 0x3D && state.LightG == 0x8B && state.LightB == 0xFD, false);
        MarkLight(LightWhite, state.LightOn && state.LightR == 0xFF && state.LightG == 0xFF && state.LightB == 0xFF, true);
        MarkLight(LightRed, state.LightOn && state.LightR == 0xE2 && state.LightG == 0x3B && state.LightB == 0x3B, false);
        MarkLight(LightGreen, state.LightOn && state.LightR == 0x3D && state.LightG == 0xDC && state.LightB == 0x97, false);
        MarkLight(LightOff, !state.LightOn, false);
        MarkChoice(BrightHigh, state.LightBrightness == 0);
        MarkChoice(BrightMedium, state.LightBrightness == 1);
        MarkChoice(BrightLow, state.LightBrightness == 2);
        MarkChoice(PlayerOffButton, state.PlayerLeds == 0);
        MarkChoice(PlayerCenterButton, state.PlayerLeds == 0x04);
        MarkChoice(PlayerInnerButton, state.PlayerLeds == 0x0A);
        MarkChoice(PlayerOuterButton, state.PlayerLeds == 0x11);
        MarkChoice(PlayerAllButton, state.PlayerLeds == 0x1F);
        MarkChoice(MuteOffButton, state.MuteLed == 0);
        MarkChoice(MuteOnButton, state.MuteLed == 1);
        MarkChoice(MuteBlinkButton, state.MuteLed == 2);
        MarkTab(TabKeys, section == 0);
        MarkTab(TabSound, section == 1);
        MarkTab(TabRumble, section == 2);
        MarkTab(TabLight, section == 3);
        MarkTab(TabKeyboard, section == 4);

        var selected = new SolidColorBrush(Color.FromRgb(0x2E, 0x2E, 0x2E));
        var idle = Brushes.Transparent;
        ChineseButton.Background = state.Language == "zh" ? selected : idle;
        EnglishButton.Background = state.Language == "en" ? selected : idle;
        StyleDarkButton.Content = UiText.KeyboardDark(state.Language);
        StyleLightButton.Content = UiText.KeyboardLight(state.Language);
        StylePlainButton.Content = UiText.KeyboardPlain(state.Language);
        StyleDarkButton.Background = state.KeyboardStyle == KeyboardStyles.Dark ? selected : idle;
        StyleLightButton.Background = state.KeyboardStyle == KeyboardStyles.Light ? selected : idle;
        StylePlainButton.Background = state.KeyboardStyle == KeyboardStyles.Plain ? selected : idle;
        KeyboardSection.Text = UiText.KeyboardSection(state.Language);
        KeyboardLookLabel.Text = UiText.KeyboardLook(state.Language);
        KeyboardHighlightLabel.Text = UiText.KeyboardHighlight(state.Language);
        PickHighlightButton.Content = UiText.PickColor(state.Language);
        PaintKeyboardPreview(state.KeyboardStyle);
        PaintHighlightChoices(state);

        StatusDot.Fill = state.Link switch
        {
            LinkKind.Usb or LinkKind.Bluetooth => new SolidColorBrush(Color.FromRgb(0x3D, 0xDC, 0x97)),
            LinkKind.Busy => new SolidColorBrush(Color.FromRgb(0xE2, 0xB3, 0x40)),
            _ => new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x8E))
        };

        var notice = state.Notice switch
        {
            DeviceNotice.Busy => UiText.BusyDetail(state.Language),
            DeviceNotice.HapticFailed => UiText.HapticFailed(state.Language),
            DeviceNotice.SpeakerMissing => UiText.SpeakerMissing(state.Language),
            DeviceNotice.ClipMissing => UiText.ClipMissing(state.Language),
            _ => ""
        };
        NoticeBanner.Visibility = notice.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        NoticeText.Text = notice;

        foreach (var row in rows)
        {
            row.Title = UiText.ActionName(state.Language, row.Action);
            row.Key = UiText.BindingLabel(state.Language, state.Bindings, row.Action, state.Capture == row.Action);
            row.Shortcut = state.ShortcutCapture == row.Action
                ? UiText.PressShortcut(state.Language)
                : state.Shortcuts.For(row.Action).Format();
            row.Active = state.Highlight == row.Action || state.Capture == row.Action || state.ShortcutCapture == row.Action;
        }

        KeyboardButton.Content = UiText.ScreenKeyboard(state.Language);
        ServiceButton.Content = UiText.InputService(state.Language);
        TempBindButton.Content = state.SurfacePhase == SurfacePhase.None
            ? UiText.TempBinding(state.Language)
            : UiText.PressShortcut(state.Language);
        TempClearButton.Content = UiText.ClearSurface(state.Language);
        EnglishCompletionLabel.Text = UiText.EnglishSuggestions(state.Language);
        OtherLanguagesLabel.Text = UiText.OtherLanguages(state.Language);
        VoiceLabel.Text = UiText.VoiceInput(state.Language);
        LocalOnlyNote.Text = UiText.LocalOnly(state.Language);
        EnglishCompletionBox.IsChecked = state.EnglishCompletion;
        OtherLanguagesBox.IsChecked = state.OtherLanguages;
        VoiceBox.IsChecked = state.VoiceInput;
        SurfaceText.Text = state.SurfacePhase switch
        {
            SurfacePhase.WaitButton => UiText.TempWaitButton(state.Language),
            SurfacePhase.WaitChord => UiText.TempWaitChord(state.Language),
            _ => state.GamePaused ? UiText.GamePausedHint(state.Language) : surfaceSummary
        };

        refreshing = false;
        ready = true;
    }

    public void NoteSurface(SurfaceHit hit)
    {
        if (!hit.Self && hit.SurfaceKey.Length > 0)
            surfaceSummary = hit.Summary;
        if (session.State.SurfacePhase == SurfacePhase.None && !session.State.GamePaused)
            SurfaceText.Text = surfaceSummary;
    }

    void EnableChanged(object sender, RoutedEventArgs e)
    {
        if (refreshing)
            return;
        session.State.Enabled = EnableBox.IsChecked == true;
    }

    void EnglishChanged(object sender, RoutedEventArgs e)
    {
        if (refreshing)
            return;
        session.State.EnglishCompletion = EnglishCompletionBox.IsChecked == true;
    }

    void OtherLanguagesChanged(object sender, RoutedEventArgs e)
    {
        if (refreshing)
            return;
        session.State.OtherLanguages = OtherLanguagesBox.IsChecked == true;
    }

    void VoiceChanged(object sender, RoutedEventArgs e)
    {
        if (refreshing)
            return;
        session.State.VoiceInput = VoiceBox.IsChecked == true;
    }

    void KeyboardClicked(object sender, RoutedEventArgs e) => toggleKeyboard();

    void ServiceClicked(object sender, RoutedEventArgs e)
    {
        if (InputInstall.IsRunning() && InputInstall.MatchesApp())
        {
            ServiceButton.Content = UiText.InputServiceRunning(session.State.Language);
            return;
        }

        ServicePrompt.Ask(session.State.Language, force: true);
    }

    void TempBindClicked(object sender, RoutedEventArgs e)
    {
        if (session.State.SurfacePhase != SurfacePhase.None)
        {
            session.CancelSurface();
            return;
        }

        if (!session.BeginSurfaceCapture())
            SurfaceText.Text = UiText.SurfaceMissing(session.State.Language);
    }

    void TempClearClicked(object sender, RoutedEventArgs e) => session.ClearCurrentSurface();

    void SoundChanged(object sender, RoutedEventArgs e)
    {
        if (refreshing)
            return;
        session.State.SoundOn = SoundBox.IsChecked == true;
    }

    void RumbleChanged(object sender, RoutedEventArgs e)
    {
        if (refreshing)
            return;
        session.State.RumbleOn = RumbleBox.IsChecked == true;
    }

    void SoundVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (refreshing)
            return;
        session.State.SoundVolume = (int)Math.Round(SoundSlider.Value);
        session.PushOutput();
    }

    void RumbleLevelChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (refreshing)
            return;
        session.State.RumbleLevel = (int)Math.Round(RumbleSlider.Value);
        session.PushOutput();
    }

    void TriggerLevelChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (refreshing)
            return;
        session.State.TriggerLevel = (int)Math.Round(TriggerSlider.Value);
        session.PushOutput();
    }

    void ShowKeys(object sender, RoutedEventArgs e) => ShowSection(0);

    void ShowSound(object sender, RoutedEventArgs e) => ShowSection(1);

    void ShowRumble(object sender, RoutedEventArgs e) => ShowSection(2);

    void ShowLight(object sender, RoutedEventArgs e) => ShowSection(3);

    void ShowKeyboard(object sender, RoutedEventArgs e) => ShowSection(4);

    void ShowSection(int index)
    {
        section = index;
        KeysDiagram.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        KeysFace.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        KeysSettings.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        SoundPage.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        RumblePage.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        LightPage.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
        KeyboardPage.Visibility = index == 4 ? Visibility.Visible : Visibility.Collapsed;
        Apply();
    }

    void PreviewSoundClicked(object sender, RoutedEventArgs e) => session.PreviewSound();

    void PreviewRumbleClicked(object sender, RoutedEventArgs e) => session.PreviewRumble();

    void PreviewTriggerClicked(object sender, RoutedEventArgs e) => session.PreviewTrigger();

    void BrightHighClicked(object sender, RoutedEventArgs e) => Lamp(0, session.State.PlayerLeds, session.State.MuteLed);

    void BrightMediumClicked(object sender, RoutedEventArgs e) => Lamp(1, session.State.PlayerLeds, session.State.MuteLed);

    void BrightLowClicked(object sender, RoutedEventArgs e) => Lamp(2, session.State.PlayerLeds, session.State.MuteLed);

    void PlayerOffClicked(object sender, RoutedEventArgs e) => Lamp(session.State.LightBrightness, 0, session.State.MuteLed);

    void PlayerCenterClicked(object sender, RoutedEventArgs e) => Lamp(session.State.LightBrightness, 0x04, session.State.MuteLed);

    void PlayerInnerClicked(object sender, RoutedEventArgs e) => Lamp(session.State.LightBrightness, 0x0A, session.State.MuteLed);

    void PlayerOuterClicked(object sender, RoutedEventArgs e) => Lamp(session.State.LightBrightness, 0x11, session.State.MuteLed);

    void PlayerAllClicked(object sender, RoutedEventArgs e) => Lamp(session.State.LightBrightness, 0x1F, session.State.MuteLed);

    void MuteOffClicked(object sender, RoutedEventArgs e) => Lamp(session.State.LightBrightness, session.State.PlayerLeds, 0);

    void MuteOnClicked(object sender, RoutedEventArgs e) => Lamp(session.State.LightBrightness, session.State.PlayerLeds, 1);

    void MuteBlinkClicked(object sender, RoutedEventArgs e) => Lamp(session.State.LightBrightness, session.State.PlayerLeds, 2);

    void Lamp(byte brightness, byte player, byte mute) => session.SetLamp(brightness, player, mute);

    void ChineseClicked(object sender, RoutedEventArgs e) => session.State.Language = "zh";

    void EnglishClicked(object sender, RoutedEventArgs e) => session.State.Language = "en";

    void StyleDarkClicked(object sender, RoutedEventArgs e) => session.State.KeyboardStyle = KeyboardStyles.Dark;

    void StyleLightClicked(object sender, RoutedEventArgs e) => session.State.KeyboardStyle = KeyboardStyles.Light;

    void StylePlainClicked(object sender, RoutedEventArgs e) => session.State.KeyboardStyle = KeyboardStyles.Plain;

    void PaintKeyboardPreview(string style)
    {
        var theme = KeyboardTheme.For(style);
        KeyboardPreview.Background = new SolidColorBrush(theme.Shell);
        KeyboardPreview.BorderBrush = new SolidColorBrush(theme.Line);
        KeyboardPreview.CornerRadius = new CornerRadius(theme.Radius == 0 ? 0 : 10);
        var root = new StackPanel();
        string[][] rows =
        [
            ["Q", "W", "E", "R", "T", "Y"],
            ["A", "S", "D", "F", "G", "H"],
            ["shift", "Z", "X", "C", "⌫"],
            ["123", "space", "enter", "hide"]
        ];
        double[][] spans =
        [
            [1, 1, 1, 1, 1, 1],
            [1, 1, 1, 1, 1, 1],
            [1.4, 1, 1, 1, 1.4],
            [1.2, 3.2, 1.4, 1.2]
        ];
        for (var r = 0; r < rows.Length; r++)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            for (var c = 0; c < rows[r].Length; c++)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(spans[r][c], GridUnitType.Star) });
            for (var c = 0; c < rows[r].Length; c++)
            {
                var label = rows[r][c];
                var accent = label is "shift" or "enter";
                var cap = new Border
                {
                    Height = 28,
                    Margin = new Thickness(2),
                    CornerRadius = new CornerRadius(theme.Radius),
                    Background = new SolidColorBrush(accent ? theme.Accent : theme.Key),
                    BorderBrush = new SolidColorBrush(theme.Line),
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock
                    {
                        Text = label,
                        FontSize = label.Length > 2 ? 10 : 12,
                        Foreground = new SolidColorBrush(accent && theme.Radius == 0 ? theme.Shell : theme.Ink),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Grid.SetColumn(cap, c);
                grid.Children.Add(cap);
            }

            root.Children.Add(grid);
        }

        KeyboardPreview.Child = root;
    }

    void PickHighlightClicked(object sender, RoutedEventArgs e)
    {
        var current = session.State.KeyboardHighlight;
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B)
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            return;
        session.State.KeyboardHighlight = new LightColor(dialog.Color.R, dialog.Color.G, dialog.Color.B);
    }

    void PaintHighlightChoices(AppState state)
    {
        HighlightColors.Children.Clear();
        foreach (var color in HighlightPalette)
        {
            var chosen = state.KeyboardHighlight.Equals(color);
            var swatch = new Button
            {
                Style = (Style)FindResource("TestButton"),
                Width = 36,
                MinWidth = 36,
                Height = 28,
                MinHeight = 28,
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(0),
                Focusable = false,
                Background = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B)),
                BorderBrush = chosen ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A)),
                BorderThickness = new Thickness(chosen ? 2 : 1),
                Tag = color
            };
            swatch.Click += HighlightClicked;
            HighlightColors.Children.Add(swatch);
        }
    }

    void HighlightClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: LightColor color })
            session.State.KeyboardHighlight = color;
    }

    static readonly LightColor[] HighlightPalette =
    {
        new(0x3D, 0x8B, 0xFD),
        new(0xE2, 0x3B, 0x3B),
        new(0x3D, 0xDC, 0x97),
        new(0xF0, 0xC1, 0x4B),
        new(0xFF, 0xFF, 0xFF),
        new(0xFF, 0x7A, 0x1A),
        new(0xE7, 0xA0, 0xE4),
        new(0x5C, 0xE1, 0xE6)
    };

    void TestClicked(object sender, RoutedEventArgs e) => session.SelfTest();

    void BindingClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: BindingRow row })
            session.BeginCapture(row.Action);
    }

    void ShortcutClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: BindingRow row })
            session.BeginShortcut(row.Action);
    }

    void ShowHelperMouse(object sender, RoutedEventArgs e)
    {
        helperTab = 0;
        Apply();
    }

    void ShowHelperKeyboard(object sender, RoutedEventArgs e)
    {
        helperTab = 1;
        Apply();
    }

    void ChordClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string name })
            return;
        if (name == "Ctrl")
            chordCtrl = !chordCtrl;
        else if (name == "Shift")
            chordShift = !chordShift;
        else if (name == "Alt")
            chordAlt = !chordAlt;
        else if (name == keyboard.SuperKeyName)
            chordSuper = !chordSuper;
        Apply();
    }

    void FaceKeyClicked(object sender, RoutedEventArgs e)
    {
        if (session.State.FaceEdit is not PadButton button || sender is not Button { Tag: ushort vk })
            return;
        var keys = new List<ushort>();
        if (chordCtrl)
            keys.Add(Native.VkControl);
        if (chordSuper && vk != keyboard.SuperKey)
            keys.Add(keyboard.SuperKey);
        if (chordShift)
            keys.Add(Native.VkShift);
        if (chordAlt)
            keys.Add(Native.VkMenu);
        keys.Add(vk);
        chordCtrl = chordShift = chordAlt = chordSuper = false;
        session.SetFaceCommand(button, new ButtonCommand(new KeyChord(keys.ToArray()), MouseKey.None));
    }

    void BuildKeyboard()
    {
        var style = (Style)FindResource("KeyCap");
        var chords = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        };
        modCtrl = ChordButton(style, "Ctrl");
        modShift = ChordButton(style, "Shift");
        modAlt = ChordButton(style, "Alt");
        modSuper = ChordButton(style, keyboard.SuperKeyName);
        keyboardClear = new Button { Style = (Style)FindResource("TestButton"), Height = 28, MinWidth = 72, Margin = new Thickness(12, 2, 2, 2), Focusable = false };
        keyboardClear.Click += ClearFaceClicked;
        chords.Children.Add(modCtrl);
        chords.Children.Add(modShift);
        chords.Children.Add(modAlt);
        chords.Children.Add(modSuper);
        chords.Children.Add(keyboardClear);
        KeyboardRows.Children.Add(chords);

        AddKeyRow(style, ("Esc", (ushort)0x1B, 44), ("F1", (ushort)0x70, 32), ("F2", (ushort)0x71, 32), ("F3", (ushort)0x72, 32), ("F4", (ushort)0x73, 32), ("F5", (ushort)0x74, 32), ("F6", (ushort)0x75, 32), ("F7", (ushort)0x76, 32), ("F8", (ushort)0x77, 32), ("F9", (ushort)0x78, 32), ("F10", (ushort)0x79, 32), ("F11", (ushort)0x7A, 32), ("F12", (ushort)0x7B, 32));
        AddKeyRow(style, ("1", (ushort)0x31, 32), ("2", (ushort)0x32, 32), ("3", (ushort)0x33, 32), ("4", (ushort)0x34, 32), ("5", (ushort)0x35, 32), ("6", (ushort)0x36, 32), ("7", (ushort)0x37, 32), ("8", (ushort)0x38, 32), ("9", (ushort)0x39, 32), ("0", (ushort)0x30, 32), ("-", Native.VkOemMinus, 32), ("+", Native.VkOemPlus, 32), ("Bksp", Native.VkBack, 52));
        AddKeyRow(style, ("Tab", Native.VkTab, 48), ("Q", (ushort)0x51, 32), ("W", Native.VkW, 32), ("E", (ushort)0x45, 32), ("R", (ushort)0x52, 32), ("T", Native.VkT, 32), ("Y", (ushort)0x59, 32), ("U", (ushort)0x55, 32), ("I", (ushort)0x49, 32), ("O", (ushort)0x4F, 32), ("P", (ushort)0x50, 32));
        AddKeyRow(style, ("A", (ushort)0x41, 32), ("S", (ushort)0x53, 32), ("D", (ushort)0x44, 32), ("F", (ushort)0x46, 32), ("G", (ushort)0x47, 32), ("H", (ushort)0x48, 32), ("J", (ushort)0x4A, 32), ("K", (ushort)0x4B, 32), ("L", (ushort)0x4C, 32), ("Enter", (ushort)0x0D, 56));
        AddKeyRow(style, ("Z", (ushort)0x5A, 32), ("X", (ushort)0x58, 32), ("C", (ushort)0x43, 32), ("V", (ushort)0x56, 32), ("B", (ushort)0x42, 32), ("N", (ushort)0x4E, 32), ("M", (ushort)0x4D, 32), (",", (ushort)0xBC, 32), (".", (ushort)0xBE, 32), ("/", (ushort)0xBF, 32));
        AddKeyRow(style, (keyboard.SuperKeyName, keyboard.SuperKey, 52), ("Space", (ushort)0x20, 160), ("Del", (ushort)0x2E, 40), ("Home", (ushort)0x24, 48), ("End", (ushort)0x23, 40), ("PgUp", (ushort)0x21, 48), ("PgDn", (ushort)0x22, 48));
        AddKeyRow(style, ("←", Native.VkLeft, 36), ("↑", (ushort)0x26, 36), ("↓", (ushort)0x28, 36), ("→", Native.VkRight, 36));
    }

    Button ChordButton(Style style, string name)
    {
        var button = new Button { Content = name, Tag = name, Style = style, MinWidth = 52 };
        button.Click += ChordClicked;
        return button;
    }

    void AddKeyRow(Style style, params (string Text, ushort Vk, double Width)[] keys)
    {
        var row = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        };
        foreach (var (text, vk, width) in keys)
        {
            var button = new Button { Content = text, Tag = vk, Style = style, MinWidth = width };
            button.Click += FaceKeyClicked;
            keyCaps.Add((vk, button));
            row.Children.Add(button);
        }

        KeyboardRows.Children.Add(row);
    }

    static void PaintChord(Button? button, bool on)
    {
        if (button is null)
            return;
        button.Background = new SolidColorBrush(on ? Color.FromRgb(0x3D, 0x8B, 0xFD) : Color.FromRgb(0x3A, 0x44, 0x56));
    }

    static void MarkHelperTab(Button button, bool selected)
    {
        button.Background = selected
            ? new SolidColorBrush(Color.FromRgb(0x4B, 0x55, 0x68))
            : Brushes.Transparent;
        button.Foreground = selected
            ? Brushes.White
            : new SolidColorBrush(Color.FromRgb(0xC5, 0xCE, 0xD8));
    }

    void FaceMouseClicked(object sender, RoutedEventArgs e)
    {
        if (session.State.FaceEdit is not PadButton button || sender is not FrameworkElement { Tag: string name })
            return;
        if (!Enum.TryParse(name, out MouseKey mouse) || mouse == MouseKey.None)
            return;
        session.SetFaceCommand(button, new ButtonCommand(KeyChord.Empty, mouse));
    }

    void ClearFaceClicked(object sender, RoutedEventArgs e)
    {
        if (session.State.FaceEdit is not PadButton button)
            return;
        session.SetFaceCommand(button, ButtonCommand.Empty);
    }

    void CancelFaceClicked(object sender, RoutedEventArgs e)
    {
        if (session.State.FaceEdit is PadButton button)
            session.BeginFace(button);
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        if (session.State.FaceEdit is not PadButton button)
        {
            base.OnPreviewMouseDown(e);
            return;
        }

        var source = e.OriginalSource as DependencyObject;
        if (IsWithin(source, BindHelper) || IsPadKey(source))
            return;

        var mouse = e.ChangedButton switch
        {
            MouseButton.Left => MouseKey.Left,
            MouseButton.Right => MouseKey.Right,
            MouseButton.Middle => MouseKey.Middle,
            MouseButton.XButton1 => MouseKey.X1,
            MouseButton.XButton2 => MouseKey.X2,
            _ => MouseKey.None
        };
        if (mouse == MouseKey.None)
            return;
        if (mouse == MouseKey.Left && !IsWithin(source, KeysDiagram))
            return;

        e.Handled = true;
        session.SetFaceCommand(button, new ButtonCommand(KeyChord.Empty, mouse));
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (session.State.FaceEdit is not PadButton button)
        {
            base.OnPreviewMouseWheel(e);
            return;
        }

        var source = e.OriginalSource as DependencyObject;
        if (IsWithin(source, BindHelper) || !IsWithin(source, KeysDiagram))
        {
            base.OnPreviewMouseWheel(e);
            return;
        }

        e.Handled = true;
        var mouse = e.Delta > 0 ? MouseKey.WheelUp : MouseKey.WheelDown;
        session.SetFaceCommand(button, new ButtonCommand(KeyChord.Empty, mouse));
    }

    static bool IsPadKey(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is Button)
                return true;
            if (source is ControllerFace)
                return false;
            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    static bool IsWithin(DependencyObject? source, DependencyObject root)
    {
        while (source is not null)
        {
            if (ReferenceEquals(source, root))
                return true;
            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    static void MarkCommand(Button button, bool selected)
    {
        button.BorderBrush = selected ? Brushes.White : Brushes.Transparent;
        button.BorderThickness = new Thickness(selected ? 1.5 : 0);
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        var capturingFace = session.State.FaceEdit is PadButton;
        var capturingShortcut = session.State.ShortcutCapture is BrowserAction;
        var capturingSurface = session.State.SurfacePhase != SurfacePhase.None;
        if (!capturingFace && !capturingShortcut && !capturingSurface)
        {
            base.OnPreviewKeyDown(e);
            return;
        }

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            winDown = false;
            if (capturingSurface)
                session.CancelSurface();
            else if (capturingFace && session.State.FaceEdit is PadButton faceButton)
                session.BeginFace(faceButton);
            else if (session.State.ShortcutCapture is BrowserAction action)
                session.BeginShortcut(action);
            return;
        }

        if (session.State.SurfacePhase == SurfacePhase.WaitButton)
            return;

        if (key is Key.LWin or Key.RWin)
        {
            winDown = true;
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt)
            return;

        var vk = (ushort)KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0)
            return;

        var keys = new List<ushort>();
        AppendModifiers(keys, vk);
        if (keys.Count == 0 || keys[^1] != vk)
            keys.Add(vk);
        CommitChord(keys);
    }

    protected override void OnPreviewKeyUp(System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is not (Key.LWin or Key.RWin) || !winDown)
        {
            base.OnPreviewKeyUp(e);
            return;
        }

        winDown = false;
        if (session.State.FaceEdit is not PadButton && session.State.ShortcutCapture is null && session.State.SurfacePhase != SurfacePhase.WaitChord)
        {
            base.OnPreviewKeyUp(e);
            return;
        }

        e.Handled = true;
        CommitChord([keyboard.SuperKey]);
    }

    void AppendModifiers(List<ushort> keys, ushort mainVk)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            keys.Add(Native.VkControl);
        var win = winDown
            || Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)
            || Keyboard.IsKeyDown(Key.LWin)
            || Keyboard.IsKeyDown(Key.RWin);
        if (win && mainVk != keyboard.SuperKey)
            keys.Add(keyboard.SuperKey);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            keys.Add(Native.VkShift);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            keys.Add(Native.VkMenu);
        winDown = false;
    }

    void CommitChord(IReadOnlyList<ushort> keys)
    {
        var chord = new KeyChord(keys.ToArray());
        if (session.State.SurfacePhase == SurfacePhase.WaitChord)
            session.CommitSurfaceChord(chord);
        else if (session.State.FaceEdit is PadButton faceButton)
            session.SetFaceCommand(faceButton, new ButtonCommand(chord, MouseKey.None));
        else if (session.State.ShortcutCapture is BrowserAction action)
            session.SetShortcut(action, chord);
    }

    void ShowSavedColors(AppState state)
    {
        SavedColorList.Children.Clear();
        var swatchStyle = (Style)FindResource("TestButton");
        foreach (var color in state.SavedColors)
        {
            var selected = state.LightOn && state.LightR == color.R && state.LightG == color.G && state.LightB == color.B;
            var swatch = new Button
            {
                Style = swatchStyle,
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B)),
                BorderBrush = selected ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A)),
                BorderThickness = new Thickness(selected ? 2 : 1),
                ToolTip = $"{color.Hex}    {UiText.RemoveColor(state.Language)}",
                Focusable = false,
                Tag = color
            };
            swatch.Click += SavedColorClicked;
            swatch.MouseRightButtonUp += SavedColorRemove;
            SavedColorList.Children.Add(swatch);
        }
    }

    void SaveColorClicked(object sender, RoutedEventArgs e) =>
        session.State.RememberColor(session.State.LightR, session.State.LightG, session.State.LightB);

    void SavedColorClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: LightColor color })
            session.SetLight(color.R, color.G, color.B, true);
    }

    void SavedColorRemove(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button { Tag: LightColor color })
            return;
        e.Handled = true;
        session.State.ForgetColor(color);
    }

    void ColorChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!ready || refreshing || RedSlider is null || GreenSlider is null || BlueSlider is null)
            return;
        session.SetLight((byte)RedSlider.Value, (byte)GreenSlider.Value, (byte)BlueSlider.Value, true);
    }

    void PickColorClicked(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.Color.FromArgb(session.State.LightR, session.State.LightG, session.State.LightB)
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            session.SetLight(dialog.Color.R, dialog.Color.G, dialog.Color.B, true);
    }

    void LightBlueClicked(object sender, RoutedEventArgs e) => session.SetLight(0x3D, 0x8B, 0xFD, true);

    void LightWhiteClicked(object sender, RoutedEventArgs e) => session.SetLight(0xFF, 0xFF, 0xFF, true);

    void LightRedClicked(object sender, RoutedEventArgs e) => session.SetLight(0xE2, 0x3B, 0x3B, true);

    void LightGreenClicked(object sender, RoutedEventArgs e) => session.SetLight(0x3D, 0xDC, 0x97, true);

    void LightOffClicked(object sender, RoutedEventArgs e) => session.SetLight(0, 0, 0, false);

    void ResetClicked(object sender, RoutedEventArgs e) => session.ResetBindings();

    static void MarkTab(Button button, bool selected) =>
        button.Background = selected
            ? new SolidColorBrush(Color.FromRgb(0x2E, 0x2E, 0x2E))
            : Brushes.Transparent;

    static void MarkChoice(Button button, bool selected)
    {
        button.Background = new SolidColorBrush(selected ? Color.FromRgb(0x24, 0x30, 0x44) : Color.FromRgb(0x2C, 0x2C, 0x2C));
        button.BorderBrush = new SolidColorBrush(selected ? Color.FromRgb(0x3D, 0x8B, 0xFD) : Color.FromRgb(0x3A, 0x3A, 0x3A));
    }

    static void MarkLight(Button button, bool selected, bool whiteFill)
    {
        button.BorderBrush = new SolidColorBrush(selected
            ? (whiteFill ? Color.FromRgb(0x3D, 0x8B, 0xFD) : Color.FromRgb(0xF3, 0xF3, 0xF3))
            : Color.FromRgb(0x3A, 0x3A, 0x3A));
        button.BorderThickness = new Thickness(selected ? 2 : 1);
    }
}

sealed class BindingRow : INotifyPropertyChanged
{
    string title = "";
    string key = "";
    string shortcut = "";
    bool active;

    public BindingRow(BrowserAction action) => Action = action;

    public BrowserAction Action { get; }

    public string Shortcut
    {
        get => shortcut;
        set
        {
            if (shortcut == value)
                return;
            shortcut = value;
            OnChanged();
        }
    }

    public string Key
    {
        get => key;
        set
        {
            if (key == value)
                return;
            key = value;
            OnChanged();
        }
    }

    public string Title
    {
        get => title;
        set
        {
            if (title == value)
                return;
            title = value;
            OnChanged();
        }
    }

    public bool Active
    {
        get => active;
        set
        {
            if (active == value)
                return;
            active = value;
            OnChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    void OnChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
