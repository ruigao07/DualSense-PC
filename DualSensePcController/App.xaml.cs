using System.Windows;
using System.Windows.Threading;
using DualSensePcController.Core;
using Forms = System.Windows.Forms;

namespace DualSensePcController;

public partial class App : System.Windows.Application
{
    readonly DispatcherTimer focusTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    readonly DispatcherTimer hintTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    readonly DispatcherTimer pointerTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    Session? session;
    MainWindow? window;
    OverlayWindow? overlay;
    HintWindow? hints;
    PadPointer? pointer;
    ScreenKeyboard? keyboard;
    int hintBusy;
    int clickBusy;
    int modeTick;
    Forms.NotifyIcon? tray;
    bool exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        PadPointer.RepairSystemCursor();
        DispatcherUnhandledException += (_, args) =>
        {
            ErrorLog.Write("界面线程异常，正在恢复系统光标。 " + args.Exception.Message);
            args.Handled = true;
            ShutdownNow();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            ErrorLog.Write("未处理异常，正在恢复系统光标。 " + args.ExceptionObject);
            try { pointer?.RestoreSystemCursor(); } catch { /* already exiting */ }
            PadPointer.RepairSystemCursor();
        };

        var settings = SettingsStore.Load();
        var state = new AppState(settings);
        state.Surfaces = SurfaceStore.Load();
        session = new Session(state);
        keyboard = new ScreenKeyboard(state);
        session.SetKeyboardPad(
            () => keyboard?.IsOpen == true,
            button =>
            {
                if (keyboard is null)
                    return false;
                var handled = false;
                Dispatcher.Invoke(() => handled = keyboard.TryPad(button));
                return handled;
            });
        overlay = new OverlayWindow(state);
        hints = new HintWindow();
        hints.UseSaved(state.HintX, state.HintY);
        hints.Moved += (x, y) =>
        {
            state.HintX = x;
            state.HintY = y;
        };
        pointer = new PadPointer();
        window = new MainWindow(session, ToggleKeyboard);
        window.Closing += (_, args) =>
        {
            if (exiting)
                return;
            args.Cancel = true;
            window.Hide();
        };

        state.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(AppState.Language) or nameof(AppState.Enabled)
                or nameof(AppState.LightOn) or nameof(AppState.Bindings)
                or nameof(AppState.Shortcuts)
                or nameof(AppState.Commands)
                or nameof(AppState.SavedColors)
                or nameof(AppState.SoundOn) or nameof(AppState.RumbleOn)
                or nameof(AppState.SoundVolume) or nameof(AppState.RumbleLevel)
                or nameof(AppState.TriggerLevel) or nameof(AppState.LightBrightness)
                or nameof(AppState.HintX) or nameof(AppState.HintY)
                or nameof(AppState.EnglishCompletion) or nameof(AppState.OtherLanguages)
                or nameof(AppState.VoiceInput) or nameof(AppState.KeyboardStyle)
                or nameof(AppState.KeyboardHighlight))
                SettingsStore.Save(state);
            if (args.PropertyName == nameof(AppState.KeyboardStyle))
                InputClient.RememberStyle(state.KeyboardStyle);
            if (args.PropertyName == nameof(AppState.Language))
                BuildTrayMenu();
        };

        tray = new Forms.NotifyIcon
        {
            Icon = IconFactory.TrayIcon(),
            Visible = true,
            Text = "DualSense PC"
        };
        tray.DoubleClick += (_, _) => ShowWindow();
        BuildTrayMenu();

        focusTimer.Tick += (_, _) => state.BrowserFocused = BrowserWindow.IsForeground();
        focusTimer.Start();
        hintTimer.Tick += (_, _) => PollHints(state);
        hintTimer.Start();
        InputGate.SetTyping(state.Enabled && !state.GamePaused && !state.SecureDesktop);
        pointerTimer.Tick += (_, _) => FollowPointer(state);
        pointerTimer.Start();
        _ = Task.Run(() =>
        {
            InputInstall.EnsureRunning();
            InputClient.Probe();
            InputClient.RememberStyle(state.KeyboardStyle);
        });
        state.BrowserFocused = BrowserWindow.IsForeground();
        window.Show();
    }

    void FollowPointer(AppState state)
    {
        if (++modeTick >= 8)
        {
            modeTick = 0;
            var secure = SecureDesktop.IsActive();
            nint gameHwnd = 0;
            var fullscreen = !secure && GameWatch.IsFullscreen(out gameHwnd);
            state.NoteMode(secure, fullscreen, gameHwnd);
        }

        var typing = state.Enabled && !state.GamePaused && !state.SecureDesktop;
        InputGate.SetTyping(typing);
        pointer?.Follow(typing && state.Armed);
        keyboard?.ApplyGate(typing);
        WatchFieldClick(state, typing);
    }

    void WatchFieldClick(AppState state, bool typing)
    {
        if (!typing || !state.Armed || keyboard is null)
            return;
        if (Volatile.Read(ref clickBusy) == 1)
            return;
        if (!MouseSender.TryTakeClick(out var x, out var y, 600))
            return;
        Interlocked.Exchange(ref clickBusy, 1);
        _ = Task.Run(() =>
        {
            var onInput = PageHints.IsInputAt(x, y);
            Dispatcher.BeginInvoke(() =>
            {
                clickBusy = 0;
                if (state.Armed && state.Enabled && !state.GamePaused && !state.SecureDesktop)
                    keyboard?.OpenFromClick(onInput);
            });
        });
    }

    void PollHints(AppState state)
    {
        if (!state.Armed || !state.Enabled || state.GamePaused || state.SecureDesktop)
        {
            hints?.ShowLines(Array.Empty<string>());
            return;
        }

        if (Interlocked.Exchange(ref hintBusy, 1) == 1)
            return;
        var language = state.Language;
        var bindings = state.Bindings;
        var surfaces = state.Surfaces;
        _ = Task.Run(() =>
        {
            var hit = PageHints.Inspect();
            SurfaceMemory.Note(hit);
            var lines = HintComposer.Lines(language, bindings, hit.OnTarget, hit.DisplayName, surfaces.Visible(hit));
            Dispatcher.BeginInvoke(() =>
            {
                hintBusy = 0;
                window?.NoteSurface(hit);
                if (state.Armed && state.Enabled && !state.GamePaused && !state.SecureDesktop)
                    hints?.ShowLines(lines);
                else
                    hints?.ShowLines(Array.Empty<string>());
            });
        });
    }

    void ToggleKeyboard()
    {
        ServicePrompt.Ask(session?.State.Language ?? "zh");
        if (!InputClient.ServiceKnownDown)
            _ = Task.Run(InputClient.Probe);
        keyboard?.Toggle();
    }

    void ShowWindow()
    {
        if (window is null)
            return;
        window.Show();
        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        window.Activate();
    }

    void BuildTrayMenu()
    {
        if (tray is null || session is null)
            return;
        var language = session.State.Language;
        var menu = new Forms.ContextMenuStrip();
        var open = new Forms.ToolStripMenuItem(UiText.Open(language));
        open.Click += (_, _) => Dispatcher.Invoke(ShowWindow);
        var keys = new Forms.ToolStripMenuItem(UiText.ScreenKeyboard(language));
        keys.Click += (_, _) => Dispatcher.Invoke(ToggleKeyboard);
        var exit = new Forms.ToolStripMenuItem(UiText.Exit(language));
        exit.Click += (_, _) => Dispatcher.Invoke(ShutdownNow);
        menu.Items.Add(open);
        menu.Items.Add(keys);
        menu.Items.Add(exit);
        tray.ContextMenuStrip = menu;
    }

    void ShutdownNow()
    {
        if (exiting)
            return;
        exiting = true;
        focusTimer.Stop();
        hintTimer.Stop();
        pointerTimer.Stop();
        pointer?.RestoreSystemCursor();
        pointer?.Close();
        keyboard?.Close();
        KeyboardInset.Release();
        session?.Dispose();
        if (tray is not null)
        {
            tray.Visible = false;
            tray.Dispose();
            tray = null;
        }
        overlay?.Close();
        hints?.Close();
        window?.Close();
        Shutdown();
    }
}
