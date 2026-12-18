using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DualSensePcController.Core;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using Forms = System.Windows.Forms;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DualSensePcController;

public partial class ScreenKeyboard : Window
{
    const int WmMouseActivate = 0x0021;
    const int MaNoActivate = 3;

    readonly AppState state;
    readonly TypingBuffer buffer = new();
    readonly bool direct;
    bool symbols;
    bool shift;
    bool wanted;
    IntPtr chosenLayout;
    KeyboardTheme theme = KeyboardTheme.For(KeyboardStyles.Dark);
    readonly DispatcherTimer hoverTimer;
    readonly DispatcherTimer candidateTimer;
    readonly List<Border> caps = new();
    readonly List<string> candidateItems = new();
    Border? hovered;
    int open;
    int candidateIndex;
    bool candidateIme;
    string candidateFingerprint = "";
    int lastInsetTop = int.MinValue;

    public ScreenKeyboard(AppState state, bool direct = false)
    {
        this.state = state;
        this.direct = direct;
        InitializeComponent();
        theme = KeyboardTheme.For(state.KeyboardStyle);
        hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(32) };
        hoverTimer.Tick += (_, _) => TrackHover();
        candidateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        candidateTimer.Tick += (_, _) => RefreshCandidates();
        IsVisibleChanged += (_, _) =>
        {
            Volatile.Write(ref open, IsVisible ? 1 : 0);
            if (IsVisible)
            {
                hoverTimer.Start();
                if (!direct)
                    candidateTimer.Start();
            }
            else
            {
                hoverTimer.Stop();
                candidateTimer.Stop();
                hovered = null;
                candidateItems.Clear();
                candidateIndex = 0;
                candidateFingerprint = "";
                lastInsetTop = int.MinValue;
                if (!direct)
                    KeyboardInset.Release();
            }
        };
        state.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(AppState.EnglishCompletion)
                or nameof(AppState.OtherLanguages)
                or nameof(AppState.VoiceInput))
                Dispatcher.BeginInvoke(RefreshCandidates);
            if (args.PropertyName == nameof(AppState.KeyboardStyle))
                Dispatcher.BeginInvoke(Restyle);
            if (args.PropertyName == nameof(AppState.KeyboardHighlight) && hovered is not null)
                Dispatcher.BeginInvoke(() => ApplyFace(hovered, true));
        };
        Restyle();
    }

    public void Toggle()
    {
        if (IsVisible)
        {
            wanted = false;
            Hide();
            return;
        }

        if (!InputGate.Typing)
            return;
        wanted = true;
        ShowAtBottom();
    }

    public void ShowForSecure()
    {
        wanted = true;
        ShowAtBottom();
    }

    public void OpenFromClick(bool onInput)
    {
        if (!onInput || IsVisible || !InputGate.Typing)
            return;
        wanted = true;
        ShowAtBottom();
    }

    public void ApplyGate(bool allow)
    {
        if (!allow)
        {
            if (IsVisible)
            {
                wanted = true;
                Hide();
            }

            return;
        }

        if (wanted && !IsVisible)
            ShowAtBottom();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = Native.GetWindowLongPtr(hwnd, Native.GwlExStyle).ToInt64();
        style |= Native.WsExToolWindow | Native.WsExNoActivate;
        Native.SetWindowLongPtr(hwnd, Native.GwlExStyle, new IntPtr(style));
        if (PresentationSource.FromVisual(this) is HwndSource source)
            source.AddHook(KeepInactive);
    }

    static IntPtr KeepInactive(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmMouseActivate)
            return IntPtr.Zero;
        handled = true;
        return new IntPtr(MaNoActivate);
    }

    void ShowAtBottom()
    {
        var previous = Native.GetForegroundWindow();
        if (!IsVisible)
            Show();
        var hwnd = new WindowInteropHelper(this).Handle;
        Native.ShowWindow(hwnd, Native.SwShowNoActivate);
        UpdateLayout();
        Place(previous);
        if (previous != IntPtr.Zero && previous != hwnd && Native.GetForegroundWindow() == hwnd)
            Native.SetForegroundWindow(previous);
        if (!direct)
        {
            var target = previous;
            Dispatcher.BeginInvoke(() =>
            {
                if (!IsVisible)
                    return;
                try
                {
                    var screen = Forms.Screen.FromPoint(Forms.Cursor.Position);
                    ApplyInset(target != IntPtr.Zero ? target : Native.GetForegroundWindow(),
                        new WindowInteropHelper(this).Handle, screen);
                }
                catch (Exception ex)
                {
                    ErrorLog.Write("键盘腾空调度失败: " + ex.Message);
                }
            }, DispatcherPriority.ApplicationIdle);
        }
    }

    void Place(IntPtr liftTarget = default)
    {
        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var screen = Forms.Screen.FromPoint(Forms.Cursor.Position);
            var bounds = screen.Bounds;
            Width = Math.Max(320, bounds.Width / dpi.DpiScaleX);
            UpdateLayout();
            var height = Math.Max(ActualHeight, 1) * dpi.DpiScaleY;
            Left = bounds.Left / dpi.DpiScaleX;
            Top = Math.Max(bounds.Top, bounds.Bottom - height) / dpi.DpiScaleY;
            UpdateLayout();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("键盘定位失败: " + ex.Message);
        }
    }

    void ApplyInset(IntPtr target, IntPtr keyboardHwnd, Forms.Screen screen)
    {
        try
        {
            UpdateLayout();
            var topLeft = PointToScreen(new System.Windows.Point(0, 0));
            var keyboardTop = (int)Math.Round(topLeft.Y);
            if (Math.Abs(keyboardTop - lastInsetTop) <= 2 && lastInsetTop != int.MinValue)
                return;
            lastInsetTop = keyboardTop;
            KeyboardInset.Apply(target, keyboardHwnd, keyboardTop, screen.Bounds, screen.Primary);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("键盘腾空失败: " + ex.Message);
        }
    }

    public bool IsOpen => Volatile.Read(ref open) == 1;

    public bool TryPad(PadButton button)
    {
        if (!IsVisible)
            return false;
        if (candidateItems.Count > 0)
        {
            if (button == PadButton.L1)
            {
                MoveCandidate(-1);
                return true;
            }

            if (button == PadButton.R1)
            {
                MoveCandidate(1);
                return true;
            }

            if (button == PadButton.Cross)
            {
                ConfirmCandidate();
                return true;
            }
        }

        switch (button)
        {
            case PadButton.Square:
                Backspace();
                return true;
            case PadButton.Circle:
                HideFromUser();
                return true;
            case PadButton.Triangle:
                ToggleShift();
                return true;
            case PadButton.L2:
                Insert(" ");
                return true;
            case PadButton.R2:
                Enter();
                return true;
            default:
                return false;
        }
    }

    void Restyle()
    {
        theme = KeyboardTheme.For(state.KeyboardStyle);
        Shell.Background = new SolidColorBrush(theme.Shell);
        Shell.BorderBrush = new SolidColorBrush(theme.Line);
        Shell.Effect = theme.Radius == 0
            ? null
            : new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 28,
                ShadowDepth = 0,
                Opacity = 0.55,
                Color = Colors.Black
            };
        BuildKeys();
        RefreshCandidates();
    }

    void BuildKeys()
    {
        Rows.Children.Clear();
        caps.Clear();
        hovered = null;
        var layout = KeyboardLayouts.Resolve(chosenLayout);
        chosenLayout = layout.Handle;
        var zh = layout.Language == "zh";
        string Word(string en, string chinese) => zh ? chinese : en;
        if (symbols)
        {
            AddRow(Row("1234567890", Insert));
            AddRow(Row("-/:;()$&@\"", Insert));
            AddRow(Row(".,?!'#%+=", Insert));
            AddRow(
                new KeyCap(layout.Label, 1.3, CycleLanguage),
                new KeyCap(Word("ABC", "字母"), 1.4, ShowLetters),
                new KeyCap("space", 4.4, () => Insert(" "), Hint: "L2"),
                new KeyCap("enter", 1.5, Enter, Hint: "R2"),
                new KeyCap(Word("hide", "收起"), 1.3, HideFromUser, Hint: "○"));
            return;
        }

        AddRow(Glyphs(shift ? layout.TopShift : layout.Top, layout.Ime));
        AddRow(Glyphs(shift ? layout.HomeShift : layout.Home, layout.Ime));
        AddRow(new[] { new KeyCap("shift", 1.5, ToggleShift, Hint: "△") }
            .Concat(Glyphs(shift ? layout.BottomShift : layout.Bottom, layout.Ime))
            .Append(new KeyCap("⌫", 1.5, Backspace, Hint: "□"))
            .ToArray());
        AddRow(
            new KeyCap(layout.Label, 1.3, CycleLanguage),
            new KeyCap("123", 1.3, ShowSymbols),
            new KeyCap("space", 4.4, () => Insert(" "), Hint: "L2"),
            new KeyCap("enter", 1.5, Enter, Hint: "R2"),
            new KeyCap(Word("hide", "收起"), 1.3, HideFromUser, Hint: "○"));
    }

    KeyCap[] Glyphs(KeyboardLayouts.KeyFace[] faces, bool ime) =>
        faces.Select(face => new KeyCap(face.Text, 1, () => PressGlyph(face.Text, face.VirtualKey, ime), face.VirtualKey, ime)).ToArray();

    void CycleLanguage()
    {
        var next = KeyboardLayouts.ActivateNext(chosenLayout);
        chosenLayout = next.Handle;
        BuildKeys();
    }

    static KeyCap[] Row(string chars, Action<string> insert) =>
        chars.Select(ch => new KeyCap(ch.ToString(), 1, () => insert(ch.ToString()))).ToArray();

    void AddRow(params KeyCap[] keys)
    {
        var row = new Grid { Margin = new Thickness(4, 0, 4, 0) };
        foreach (var key in keys)
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(key.Span, GridUnitType.Star) });
        for (var i = 0; i < keys.Length; i++)
        {
            var cap = Make(keys[i]);
            Grid.SetColumn(cap, i);
            row.Children.Add(cap);
        }

        Rows.Children.Add(row);
    }

    Border Make(KeyCap key)
    {
        var label = key.Label;
        var latched = key.Label == "shift" && shift;
        var fill = latched ? theme.Accent : theme.Key;
        var ink = latched && theme.Radius == 0 ? theme.Shell : theme.Ink;
        var title = new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(ink),
            FontSize = label.Length > 2 ? 13 : 16,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        UIElement face = title;
        if (!string.IsNullOrEmpty(key.Hint))
        {
            var grid = new Grid();
            grid.Children.Add(title);
            grid.Children.Add(new TextBlock
            {
                Text = key.Hint,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xB8, ink.R, ink.G, ink.B)),
                Margin = new Thickness(0, 0, 5, 3),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false
            });
            face = grid;
        }

        var cap = new Border
        {
            Height = 48,
            Margin = new Thickness(3),
            CornerRadius = new CornerRadius(theme.Radius),
            Background = new SolidColorBrush(fill),
            BorderBrush = new SolidColorBrush(theme.Line),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            Tag = new KeyPaint(fill, ink),
            Child = face
        };
        caps.Add(cap);
        cap.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            cap.Background = new SolidColorBrush(theme.Pressed);
        };
        cap.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            ApplyFace(cap, hovered == cap);
            key.Press();
        };
        return cap;
    }

    void TrackHover()
    {
        if (!IsVisible)
            return;
        Border? under = null;
        try
        {
            var cursor = Forms.Cursor.Position;
            var point = PointFromScreen(new System.Windows.Point(cursor.X, cursor.Y));
            var hit = VisualTreeHelper.HitTest(this, point)?.VisualHit as DependencyObject;
            while (hit is not null)
            {
                if (hit is Border border && caps.Contains(border))
                {
                    under = border;
                    break;
                }

                hit = VisualTreeHelper.GetParent(hit);
            }
        }
        catch
        {
            return;
        }

        if (under == hovered)
            return;
        if (hovered is not null)
            ApplyFace(hovered, false);
        hovered = under;
        if (hovered is not null)
            ApplyFace(hovered, true);
    }

    void ApplyFace(Border cap, bool hot)
    {
        if (cap.Tag is not KeyPaint paint)
            return;
        if (!hot)
        {
            cap.Background = new SolidColorBrush(paint.Fill);
            cap.BorderBrush = new SolidColorBrush(theme.Line);
            PaintGlyphs(cap.Child, paint.Ink, muted: true);
            return;
        }

        var color = Color.FromRgb(state.KeyboardHighlight.R, state.KeyboardHighlight.G, state.KeyboardHighlight.B);
        cap.Background = new SolidColorBrush(color);
        cap.BorderBrush = new SolidColorBrush(color);
        var ink = UseDarkInk(color) ? Color.FromRgb(0x14, 0x14, 0x14) : Color.FromRgb(0xF7, 0xF7, 0xF7);
        PaintGlyphs(cap.Child, ink, muted: false);
    }

    static void PaintGlyphs(UIElement? face, Color ink, bool muted)
    {
        if (face is TextBlock one)
        {
            one.Foreground = new SolidColorBrush(ink);
            return;
        }

        if (face is not Grid grid)
            return;
        for (var i = 0; i < grid.Children.Count; i++)
        {
            if (grid.Children[i] is not TextBlock text)
                continue;
            if (i == 0)
                text.Foreground = new SolidColorBrush(ink);
            else
                text.Foreground = new SolidColorBrush(muted
                    ? Color.FromArgb(0xB8, ink.R, ink.G, ink.B)
                    : ink);
        }
    }

    static bool UseDarkInk(Color color) => color.R * 0.299 + color.G * 0.587 + color.B * 0.114 > 160;

    void PressGlyph(string shown, ushort virtualKey, bool ime)
    {
        if (string.IsNullOrEmpty(shown))
            return;
        if (ime && virtualKey != 0 && !shift)
            SendKey(virtualKey);
        else
            SendText(shown);
        buffer.Type(shown);
        RefreshCandidates();
        if (!shift)
            return;
        shift = false;
        BuildKeys();
    }

    void Insert(string text)
    {
        buffer.Type(text);
        SendText(text);
        RefreshCandidates();
    }

    void Backspace()
    {
        buffer.Backspace();
        SendKey(Native.VkBack);
        RefreshCandidates();
    }

    void Enter()
    {
        buffer.ClearWord();
        SendKey(0x0D);
        RefreshCandidates();
    }

    void Accept(string word)
    {
        var count = buffer.WordLength;
        buffer.ClearWord();
        for (var i = 0; i < count; i++)
            SendKey(Native.VkBack);
        SendText(word + " ");
        RefreshCandidates();
    }

    void SendText(string text)
    {
        if (direct)
        {
            Core.TextInput.Send(Core.TextInput.Characters(text));
            return;
        }

        InputClient.Type(text);
    }

    void SendKey(ushort key)
    {
        if (direct)
        {
            Core.TextInput.Send(Core.TextInput.Tap(key));
            return;
        }

        InputClient.Tap(key);
    }

    void ToggleShift()
    {
        shift = !shift;
        BuildKeys();
    }

    void ShowSymbols()
    {
        symbols = true;
        shift = false;
        BuildKeys();
    }

    void ShowLetters()
    {
        symbols = false;
        BuildKeys();
    }

    void HideFromUser()
    {
        wanted = false;
        Hide();
    }

    void RefreshCandidates()
    {
        var focus = Native.GetForegroundWindow();
        var ime = ImeCandidates.Read(focus);
        IReadOnlyList<string> words;
        var imeMode = ime.Count > 0;
        if (imeMode)
            words = ime;
        else
        {
            var options = new CompletionOptions(state.EnglishCompletion, state.OtherLanguages, state.VoiceInput);
            words = EnglishLexicon.Suggest(buffer.Word, options, 32);
        }

        var fingerprint = (imeMode ? "ime:" : "en:") + string.Join('\u001f', words);
        if (fingerprint == candidateFingerprint && Candidates.Children.Count == candidateItems.Count)
        {
            PaintCandidateSelection();
            return;
        }

        candidateFingerprint = fingerprint;
        candidateIme = imeMode;
        candidateItems.Clear();
        candidateItems.AddRange(words);
        if (candidateIndex >= candidateItems.Count)
            candidateIndex = Math.Max(0, candidateItems.Count - 1);
        Candidates.Children.Clear();
        if (candidateItems.Count == 0)
            return;

        Candidates.UpdateLayout();
        var budget = Math.Max(120, Candidates.ActualWidth > 1 ? Candidates.ActualWidth : ActualWidth - 48);
        double used = 0;
        for (var i = 0; i < candidateItems.Count; i++)
        {
            var chosen = candidateItems[i];
            var index = i;
            var label = imeMode ? $"{i + 1}.{chosen}" : chosen;
            var chip = new Border
            {
                MinWidth = 56,
                Height = 34,
                Margin = new Thickness(3, 0, 3, 0),
                CornerRadius = new CornerRadius(theme.Radius),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Tag = index,
                Child = new TextBlock
                {
                    Text = label,
                    FontSize = 14,
                    Margin = new Thickness(10, 0, 10, 0),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            chip.Measure(new System.Windows.Size(double.PositiveInfinity, 34));
            var need = chip.DesiredSize.Width + 6;
            if (used > 0 && used + need > budget)
                break;
            used += need;
            chip.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                candidateIndex = index;
                ConfirmCandidate();
            };
            Candidates.Children.Add(chip);
        }

        while (candidateItems.Count > Candidates.Children.Count)
            candidateItems.RemoveAt(candidateItems.Count - 1);
        if (candidateIndex >= candidateItems.Count)
            candidateIndex = Math.Max(0, candidateItems.Count - 1);
        PaintCandidateSelection();
    }

    void MoveCandidate(int delta)
    {
        if (candidateItems.Count == 0)
            return;
        candidateIndex = (candidateIndex + delta + candidateItems.Count) % candidateItems.Count;
        PaintCandidateSelection();
    }

    void ConfirmCandidate()
    {
        if (candidateItems.Count == 0 || candidateIndex < 0 || candidateIndex >= candidateItems.Count)
            return;
        var chosen = candidateItems[candidateIndex];
        if (candidateIme)
        {
            var digit = (ushort)(0x30 + candidateIndex + 1);
            if (digit is >= 0x31 and <= 0x39)
                SendKey(digit);
            candidateFingerprint = "";
            RefreshCandidates();
            return;
        }

        Accept(chosen);
    }

    void PaintCandidateSelection()
    {
        for (var i = 0; i < Candidates.Children.Count; i++)
        {
            if (Candidates.Children[i] is not Border chip)
                continue;
            var on = i == candidateIndex;
            chip.Background = new SolidColorBrush(on ? theme.Accent : theme.Chip);
            chip.BorderBrush = new SolidColorBrush(on ? theme.Accent : theme.Line);
            if (chip.Child is TextBlock text)
                text.Foreground = new SolidColorBrush(on && theme.Radius == 0 ? theme.Shell : theme.Ink);
        }
    }

    readonly record struct KeyCap(string Label, double Span, Action Press, ushort VirtualKey = 0, bool ImeLetter = false, string Hint = "");

    sealed class KeyPaint
    {
        public KeyPaint(Color fill, Color ink)
        {
            Fill = fill;
            Ink = ink;
        }

        public Color Fill { get; }
        public Color Ink { get; }
    }
}
