using System.Windows.Threading;

namespace DualSensePcController.Core;

public sealed class Session : IDisposable
{
    readonly DualSenseLink link;
    readonly Dispatcher dispatcher;
    int flash;

    public Session(AppState state)
    {
        State = state;
        dispatcher = Dispatcher.CurrentDispatcher;
        link = new DualSenseLink(
            () => state.Enabled && state.Armed,
            () => state.SoundOn,
            () => state.RumbleOn,
            () => !state.GamePaused && !state.SecureDesktop,
            button => state.Surfaces.ChordFor(SurfaceMemory.Current, button));
        link.SetMap(state.Bindings);
        link.SetShortcuts(state.Shortcuts);
        link.SetCommands(state.Commands);
        PushOutput();
        link.StatusChanged += (kind, notice) => OnUi(() =>
        {
            state.Link = kind;
            state.Notice = notice;
        });
        link.Action += fired => OnUi(() => ShowPressed(fired));
        link.Captured += (action, button) => OnUi(() => ApplyCapture(action, button));
        link.SelfTestFinished += () => OnUi(() => state.SelfTestRunning = false);
        link.PsShort += () => OnUi(OnPs);
        link.SurfaceButton += button => OnUi(() => TakeSurfaceButton(button));
        link.Start();
    }

    public AppState State { get; }

    void OnPs()
    {
        if (!State.Enabled)
            return;

        if (!State.Armed)
        {
            State.Armed = true;
            if (State.GamePaused)
                State.WakeGame();
            link.Play(HapticCue.Confirm);
            return;
        }

        if (State.GamePaused)
        {
            State.WakeGame();
            link.Play(HapticCue.Confirm);
        }
    }

    public bool BeginSurfaceCapture()
    {
        var hit = SurfaceMemory.ForBinding();
        if (hit.SurfaceKey.Length == 0)
            return false;
        link.SetCapture(null);
        State.Capture = null;
        State.ShortcutCapture = null;
        State.FaceEdit = null;
        State.PendingHit = hit;
        State.PendingButton = null;
        State.SurfacePhase = SurfacePhase.WaitButton;
        link.SetSurfaceCapture(true);
        return true;
    }

    public void TakeSurfaceButton(PadButton button)
    {
        if (State.SurfacePhase != SurfacePhase.WaitButton || button == PadButton.PS)
            return;
        link.SetSurfaceCapture(false);
        State.PendingButton = button;
        State.SurfacePhase = SurfacePhase.WaitChord;
    }

    public void CommitSurfaceChord(KeyChord chord)
    {
        if (State.SurfacePhase != SurfacePhase.WaitChord || State.PendingButton is not PadButton button || State.PendingHit is not SurfaceHit hit)
            return;
        if (hit.SurfaceKey.Length == 0 || chord.IsEmpty)
        {
            CancelSurface();
            return;
        }

        State.Surfaces = State.Surfaces.Set(new SurfaceBinding(
            hit.SurfaceKey,
            hit.OnTarget ? hit.ControlType : "",
            hit.OnTarget ? hit.ControlName : "",
            button,
            chord.Keys.ToArray(),
            chord.Format()));
        SurfaceStore.Save(State.Surfaces);
        CancelSurface();
    }

    public void CancelSurface()
    {
        link.SetSurfaceCapture(false);
        State.SurfacePhase = SurfacePhase.None;
        State.PendingButton = null;
        State.PendingHit = null;
    }

    public void ClearCurrentSurface()
    {
        var key = SurfaceMemory.ForBinding().SurfaceKey;
        if (key.Length == 0)
            key = SurfaceMemory.Current.SurfaceKey;
        if (key.Length == 0)
            return;
        State.Surfaces = State.Surfaces.WithoutSurface(key);
        SurfaceStore.Save(State.Surfaces);
    }

    public void SelfTest()
    {
        if (!link.BeginSelfTest())
            return;
        State.SelfTestRunning = true;
    }

    public void BeginCapture(BrowserAction action)
    {
        State.ShortcutCapture = null;
        if (State.Capture == action)
        {
            link.SetCapture(null);
            State.Capture = null;
            return;
        }

        link.SetCapture(action);
        State.Capture = action;
    }

    public void BeginShortcut(BrowserAction action)
    {
        link.SetCapture(null);
        State.Capture = null;
        State.FaceEdit = null;
        State.ShortcutCapture = State.ShortcutCapture == action ? null : action;
    }

    public void BeginFace(PadButton button)
    {
        link.SetCapture(null);
        State.Capture = null;
        State.ShortcutCapture = null;
        State.FaceEdit = State.FaceEdit == button ? null : button;
    }

    public void SetFaceCommand(PadButton button, ButtonCommand command)
    {
        State.Commands = State.Commands.Set(button, command);
        link.SetCommands(State.Commands);
        State.FaceEdit = null;
    }

    public void SetShortcut(BrowserAction action, KeyChord chord)
    {
        State.SetShortcut(action, chord);
        link.SetShortcuts(State.Shortcuts);
    }

    public void PushOutput()
    {
        link.SetLevels(State.SoundVolume, State.RumbleLevel, State.TriggerLevel);
        link.SetLight(State.CurrentLight());
    }

    public void SetLight(byte r, byte g, byte b, bool on)
    {
        State.ApplyLight(r, g, b, on);
        PushOutput();
    }

    public void SetLamp(byte brightness, byte player, byte mute)
    {
        State.ApplyLamp(brightness, player, mute);
        PushOutput();
    }

    public void PreviewSound() => link.Play(HapticCue.TestClip);

    public void PreviewRumble() => link.Play(HapticCue.Light);

    public void PreviewTrigger() => link.Play(HapticCue.TriggerPreview);

    public void ResetBindings()
    {
        CancelSurface();
        link.SetCapture(null);
        State.Capture = null;
        link.SetMap(ButtonMap.Default);
        State.Bindings = ButtonMap.Default;
        State.ShortcutCapture = null;
        State.Shortcuts = ShortcutMap.Default;
        link.SetShortcuts(ShortcutMap.Default);
        State.FaceEdit = null;
        State.Commands = CommandMap.Empty;
        link.SetCommands(CommandMap.Empty);
    }

    void ApplyCapture(BrowserAction action, PadButton button)
    {
        if (State.Capture != action)
            return;
        State.Bindings = State.Bindings.Assign(action, button);
        link.SetMap(State.Bindings);
        link.SetCapture(null);
        State.Capture = null;
    }

    public void SetKeyboardPad(Func<bool>? open, Func<PadButton, bool>? handle) =>
        link.SetKeyboardPad(open, handle);

    public void Dispose() => link.Dispose();

    void ShowPressed(Fired fired)
    {
        var token = Interlocked.Increment(ref flash);
        State.Highlight = fired.Action;
        State.HighlightButton = fired.ButtonId;
        _ = Task.Run(async () =>
        {
            await Task.Delay(400);
            if (token != Volatile.Read(ref flash))
                return;
            OnUi(() =>
            {
                if (token != flash)
                    return;
                State.Highlight = null;
                State.HighlightButton = null;
            });
        });
    }

    void OnUi(Action action)
    {
        if (dispatcher.CheckAccess())
            action();
        else
            dispatcher.BeginInvoke(action);
    }
}
