using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using HidSharp;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace DualSensePcController.Core;

enum HapticCue
{
    Confirm,
    TickLight,
    Light,
    Strong,
    Back,
    Forward,
    ZoomOut,
    ZoomIn,
    Cancel,
    Success,
    TriggerPreview,
    TestClip,
    SelfTest
}

sealed class DualSenseLink : IDisposable
{
    const int Vendor = 0x054C;
    const int Product = 0x0CE6;

    readonly object gate = new();
    readonly BlockingCollection<HapticCue> cues = new();
    readonly CancellationTokenSource cancel = new();
    readonly ActionDecoder decoder = new();
    readonly Trackpad trackpad = new();
    readonly Func<bool> enabled;
    readonly Func<bool> sound;
    readonly Func<bool> rumble;
    readonly Func<bool> allowInput;
    readonly Func<PadButton, KeyChord?>? surfaceChord;
    readonly PsWatch psWatch = new();
    int stickScroll;
    double pointerRemX;
    double pointerRemY;
    long lastSteer;
    Func<bool>? keyboardOpen;
    Func<PadButton, bool>? keyboardPad;

    ButtonMap bindings = ButtonMap.Default;
    ShortcutMap shortcuts = ShortcutMap.Default;
    CommandMap commands = CommandMap.Empty;
    int capture = -1;
    int surfaceCapture;
    int ready;
    bool primed;
    byte lightR = 0x3D;
    byte lightG = 0x8B;
    byte lightB = 0xFD;
    bool lightOn = true;
    byte lightBrightness = 1;
    byte playerLeds;
    byte muteLed;
    int soundVolume = 65;
    int rumbleLevel = 40;
    int triggerLevel = 20;
    Thread? readThread;
    Thread? hapticThread;
    HidStream? stream;
    bool bluetooth;
    bool lightReady;
    byte btSeq;
    int inputLength = 64;
    int outputLength = 64;
    int selfTest;

    public DualSenseLink(
        Func<bool> enabled,
        Func<bool> sound,
        Func<bool> rumble,
        Func<bool>? allowInput = null,
        Func<PadButton, KeyChord?>? surfaceChord = null)
    {
        this.enabled = enabled;
        this.sound = sound;
        this.rumble = rumble;
        this.allowInput = allowInput ?? (() => true);
        this.surfaceChord = surfaceChord;
    }

    public LinkKind Kind { get; private set; } = LinkKind.Disconnected;
    public DeviceNotice Notice { get; private set; }

    public event Action<LinkKind, DeviceNotice>? StatusChanged;
    public event Action<Fired>? Action;
    public event Action<BrowserAction, PadButton>? Captured;
    public event Action? PsShort;
    public event Action<PadButton>? SurfaceButton;

    public void SetMap(ButtonMap map) => Volatile.Write(ref bindings, map);

    public void SetShortcuts(ShortcutMap map) => Volatile.Write(ref shortcuts, map);

    public void SetCommands(CommandMap map) => Volatile.Write(ref commands, map);

    public void SetCapture(BrowserAction? action) =>
        Volatile.Write(ref capture, action is null ? -1 : (int)action);

    public void SetSurfaceCapture(bool on) => Volatile.Write(ref surfaceCapture, on ? 1 : 0);

    public void SetKeyboardPad(Func<bool>? open, Func<PadButton, bool>? handle)
    {
        Volatile.Write(ref keyboardOpen, open);
        Volatile.Write(ref keyboardPad, handle);
    }

    public void SetLevels(int sound, int rumble, int trigger)
    {
        soundVolume = Math.Clamp(sound, 0, 100);
        rumbleLevel = Math.Clamp(rumble, 0, 100);
        triggerLevel = Math.Clamp(trigger, 0, 100);
    }

    public void SetLight(PadLight light)
    {
        lock (gate)
        {
            lightR = light.R;
            lightG = light.G;
            lightB = light.B;
            lightOn = light.BarOn;
            lightBrightness = light.Brightness;
            playerLeds = light.Player;
            muteLed = light.Mute;
        }

        if (Volatile.Read(ref ready) == 0)
            return;

        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                WriteMotors(0, 0, false, false);
            }
            catch
            {
                if (Volatile.Read(ref ready) == 1 && Kind is LinkKind.Usb or LinkKind.Bluetooth)
                    MarkWriteFailed();
            }
        });
    }

    public void Start()
    {
        hapticThread = new Thread(HapticLoop) { IsBackground = true, Name = "DualSense haptics" };
        hapticThread.Start();
        readThread = new Thread(ReadLoop) { IsBackground = true, Name = "DualSense input" };
        readThread.Start();
    }

    public void Play(HapticCue cue)
    {
        if (cancel.IsCancellationRequested || (Volatile.Read(ref selfTest) == 1 && cue != HapticCue.SelfTest))
            return;
        try
        {
            cues.Add(cue);
        }
        catch (InvalidOperationException)
        {
            // The queue is closed during shutdown.
        }
    }

    public bool BeginSelfTest()
    {
        if (Kind is not (LinkKind.Usb or LinkKind.Bluetooth))
            return false;
        if (Interlocked.Exchange(ref selfTest, 1) == 1)
            return false;
        cues.Add(HapticCue.SelfTest);
        return true;
    }

    public void Dispose()
    {
        cancel.Cancel();
        cues.CompleteAdding();
        CloseStream();
        MouseSender.ReleaseIfHeld();
        try { readThread?.Join(800); } catch { /* process exit */ }
        try { hapticThread?.Join(800); } catch { /* process exit */ }
        cancel.Dispose();
        cues.Dispose();
    }

    void ReadLoop()
    {
        var lastSecureCheck = 0L;
        while (!cancel.IsCancellationRequested)
        {
            if (SecureDesktop.IsActive())
            {
                CloseStream();
                if (cancel.Token.WaitHandle.WaitOne(400))
                    break;
                continue;
            }

            if (!EnsureOpen())
            {
                if (cancel.Token.WaitHandle.WaitOne(800))
                    break;
                continue;
            }

            var buffer = new byte[Math.Max(inputLength, 64)];
            while (!cancel.IsCancellationRequested)
            {
                if (SecureDesktopDue(ref lastSecureCheck) && SecureDesktop.IsActive())
                {
                    CloseStream();
                    break;
                }

                HidStream? current;
                lock (gate)
                    current = stream;
                if (current is null)
                    break;

                int count;
                try
                {
                    count = current.Read(buffer, 0, buffer.Length);
                }
                catch (TimeoutException)
                {
                    continue;
                }
                catch (Exception)
                {
                    CloseStream();
                    Publish(LinkKind.Disconnected, DeviceNotice.None);
                    break;
                }

                if (count <= 0)
                    continue;

                try
                {
                    var state = ReportParser.Parse(buffer.AsSpan(0, count));
                    if (!primed)
                    {
                        decoder.Seed(state);
                        psWatch.Seed(state.PS);
                        primed = true;
                        continue;
                    }

                    var nowMs = Environment.TickCount64;
                    if (psWatch.Released(state.PS, nowMs))
                        PsShort?.Invoke();

                    var capturing = Volatile.Read(ref capture) >= 0;
                    var surfaceListen = Volatile.Read(ref surfaceCapture) == 1;
                    var live = enabled() && allowInput() && !capturing && !surfaceListen;
                    var axes = ReportParser.ReadAxes(buffer.AsSpan(0, count));
                    if (live)
                        Steer(axes);

                    RunTrackpad(buffer.AsSpan(0, count), capturing, nowMs);
                    var press = decoder.Next(
                        state,
                        Volatile.Read(ref bindings),
                        enabled(),
                        capturing,
                        nowMs,
                        button => surfaceListen || HasCommand(button) || HasSurface(button) || KeyboardWants(button));
                    if (press is null)
                        continue;

                    if (surfaceListen)
                    {
                        SurfaceButton?.Invoke(press.Value.Button);
                        continue;
                    }

                    if (capturing)
                    {
                        var slot = Volatile.Read(ref capture);
                        if (slot >= 0)
                            Captured?.Invoke((BrowserAction)slot, press.Value.Button);
                        continue;
                    }

                    if (!live)
                        continue;

                    if (KeyboardWants(press.Value.Button)
                        && Volatile.Read(ref keyboardPad)?.Invoke(press.Value.Button) == true)
                    {
                        Play(HapticCue.TickLight);
                        continue;
                    }

                    Fire(new Fired(press.Value.Action, press.Value.Button.ToString(), press.Value.Button));
                }
                catch (Exception)
                {
                    // A bad Bluetooth report must not take the process down.
                }
            }
        }
    }

    static bool SecureDesktopDue(ref long last)
    {
        var now = Environment.TickCount64;
        if (now - last < 400)
            return false;
        last = now;
        return true;
    }

    bool EnsureOpen()
    {
        List<HidDevice> devices;
        try
        {
            devices = DeviceList.Local.GetHidDevices(Vendor, Product)
                .Where(IsGamepad)
                .OrderBy(device => device.GetMaxInputReportLength() is 78 or 64 ? 0 : 1)
                .ThenByDescending(device => device.GetMaxInputReportLength())
                .ToList();
        }
        catch
        {
            Publish(LinkKind.Disconnected, DeviceNotice.None);
            return false;
        }

        if (devices.Count == 0)
        {
            Publish(LinkKind.Disconnected, DeviceNotice.None);
            return false;
        }

        foreach (var device in devices)
        {
            try
            {
                var configuration = new OpenConfiguration();
                configuration.SetOption(OpenOption.Exclusive, false);
                configuration.SetOption(OpenOption.Interruptible, true);
                if (!device.TryOpen(configuration, out var opened))
                    continue;

                opened.ReadTimeout = 200;
                opened.WriteTimeout = 400;
                lock (gate)
                {
                    stream = opened;
                    btSeq = 0;
                }

                inputLength = Math.Max(device.GetMaxInputReportLength(), 64);
                bluetooth = inputLength > 64 || IsBluetoothPath(device.DevicePath);
                var described = device.GetMaxOutputReportLength();
                outputLength = bluetooth ? (described >= 78 ? described : 78) : 48;
                Volatile.Write(ref ready, 1);
                Notice = DeviceNotice.None;
                Publish(bluetooth ? LinkKind.Bluetooth : LinkKind.Usb, DeviceNotice.None);
                try { WriteMotors(0, 0, false, false); } catch { MarkWriteFailed(); }
                return true;
            }
            catch
            {
                CloseStream();
            }
        }

        Publish(LinkKind.Busy, DeviceNotice.Busy);
        return false;
    }

    void HapticLoop()
    {
        try
        {
            foreach (var cue in cues.GetConsumingEnumerable(cancel.Token))
            {
                try
                {
                    if (cue == HapticCue.SelfTest)
                        RunSelfTest();
                    else
                        RunCue(cue);
                }
                catch
                {
                    MarkWriteFailed();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // shutdown
        }
    }

    void RunSelfTest()
    {
        try
        {
            Pulse(90, 60, false, false, 140);
            Thread.Sleep(140);
            Pulse(0, 0, leftTrigger: true, rightTrigger: false, 120);
        }
        finally
        {
            Interlocked.Exchange(ref selfTest, 0);
            SelfTestFinished?.Invoke();
        }
    }

    public event Action? SelfTestFinished;

    void RunCue(HapticCue cue)
    {
        switch (cue)
        {
            case HapticCue.TickLight:
            case HapticCue.Light:
                Pulse(50, 30, false, false, 90);
                break;
            case HapticCue.Strong:
            case HapticCue.Success:
                Pulse(120, 80, false, false, 120);
                break;
            case HapticCue.Cancel:
                Pulse(80, 50, false, false, 100);
                break;
            case HapticCue.Back:
                Pulse(40, 24, leftTrigger: true, rightTrigger: false, 100);
                break;
            case HapticCue.Forward:
                Pulse(40, 24, leftTrigger: false, rightTrigger: true, 100);
                break;
            case HapticCue.ZoomOut:
            case HapticCue.ZoomIn:
                Pulse(30, 18, false, false, 80);
                break;
            case HapticCue.TriggerPreview:
                Pulse(0, 0, leftTrigger: true, rightTrigger: false, 100);
                break;
            case HapticCue.Confirm:
            case HapticCue.TestClip:
                break;
        }
    }

    void PlayClip(string name, double fallbackHz, int fallbackMs, float gain)
    {
        if (!sound())
            return;
        var scale = Math.Clamp(soundVolume, 0, 100) / 100f;
        if (scale <= 0.01f)
            return;

        var resource = $"DualSensePcController.Sounds.{name}.mp3";
        using var raw = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
        if (raw is null)
        {
            Tone(fallbackHz, fallbackMs, gain);
            return;
        }

        try
        {
            using var copy = new MemoryStream();
            raw.CopyTo(copy);
            copy.Position = 0;
            using var mp3 = new Mp3FileReader(copy);
            using var resampled = new MediaFoundationResampler(mp3, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2));
            var clip = new RightChannelClip(resampled.ToSampleProvider(), scale * 0.7f, seconds: 1);
            if (!PlayProvider(clip, 650))
                Tone(fallbackHz, fallbackMs, gain);
        }
        catch
        {
            Tone(fallbackHz, fallbackMs, gain);
        }
    }

    void Tone(double frequency, int milliseconds, float gain)
    {
        if (!sound())
            return;
        var scale = Math.Clamp(soundVolume, 0, 100) / 100f;
        if (scale <= 0.01f)
            return;
        PlayTone(frequency, milliseconds, gain * scale);
    }

    void Pulse(byte left, byte right, bool leftTrigger, bool rightTrigger, int holdMs)
    {
        var scale = rumble() ? Math.Clamp(rumbleLevel, 0, 100) / 100f : 0f;
        var trigger = Math.Clamp(triggerLevel, 0, 100) > 0;
        WriteMotors((byte)(left * scale), (byte)(right * scale), leftTrigger && trigger, rightTrigger && trigger);
        Thread.Sleep(holdMs);
        WriteMotors(0, 0, false, false);
    }

    void WriteMotors(byte left, byte right, bool leftTrigger, bool rightTrigger)
    {
        lock (gate)
        {
            if (stream is null)
                throw new IOException("Controller is closed.");
            if (bluetooth && !lightReady)
            {
                var setup = new byte[64];
                setup[39] = 0x02;
                setup[42] = 0x02;
                var unlock = BuildBluetoothReport(setup, btSeq);
                btSeq = (byte)((btSeq + 1) & 0x0F);
                stream.Write(unlock, 0, unlock.Length);
                lightReady = true;
            }

            var report = BuildReport(left, right, leftTrigger, rightTrigger);
            stream.Write(report, 0, report.Length);
        }
    }

    byte[] BuildReport(byte left, byte right, bool leftTrigger, bool rightTrigger)
    {
        var logical = new byte[64];
        PadLight light;
        var trigger = Math.Clamp(triggerLevel, 0, 100);
        lock (gate)
            light = new PadLight(lightOn, lightR, lightG, lightB, lightBrightness, playerLeds, muteLed);

        logical[0] = 0x02;
        logical[1] = 0x01 | 0x02 | 0x04 | 0x08 | 0x10 | 0x20;
        logical[2] = 0x80;
        logical[3] = right;
        logical[4] = left;
        WriteAudio(logical, 0);
        WriteLight(logical, light);
        WriteTrigger(logical, 11, rightTrigger, trigger);
        WriteTrigger(logical, 22, leftTrigger, trigger);

        if (!bluetooth)
        {
            var usb = new byte[outputLength];
            Array.Copy(logical, usb, Math.Min(logical.Length, usb.Length));
            return usb;
        }

        byte seq;
        lock (gate)
        {
            seq = btSeq;
            btSeq = (byte)((btSeq + 1) & 0x0F);
        }

        return BuildBluetoothReport(logical, seq);
    }

    internal static bool IsBluetoothPath(string path) =>
        path.Contains("bth", StringComparison.OrdinalIgnoreCase)
        || path.Contains("00001124", StringComparison.OrdinalIgnoreCase);

    static bool IsGamepad(HidDevice device)
    {
        int input;
        try
        {
            input = device.GetMaxInputReportLength();
        }
        catch
        {
            return false;
        }

        if (input is >= 64 and <= 78)
            return true;
        return input is > 78 and <= 547 && IsBluetoothPath(device.DevicePath);
    }

    internal static byte[] BuildBluetoothReport(byte[] logical, int sequence)
    {
        var bt = new byte[78];
        bt[0] = 0x31;
        bt[1] = (byte)((sequence & 0x0F) << 4);
        bt[2] = 0x10;
        Array.Copy(logical, 1, bt, 3, 47);
        var crc = Crc32(bt.AsSpan(0, 74));
        bt[74] = (byte)crc;
        bt[75] = (byte)(crc >> 8);
        bt[76] = (byte)(crc >> 16);
        bt[77] = (byte)(crc >> 24);
        return bt;
    }

    internal static byte SpeakerVolume(int volume)
    {
        volume = Math.Clamp(volume, 0, 100);
        if (volume <= 0)
            return 0;
        return (byte)(0x3D + (0x64 - 0x3D) * volume / 100);
    }

    internal static void WriteAudio(byte[] logical, int volume)
    {
        logical[1] = (byte)((logical[1] & ~0x10) | 0x20 | 0x80);
        logical[2] = (byte)(logical[2] | 0x80);
        var level = SpeakerVolume(volume);
        logical[6] = level;
        logical[8] = level == 0 ? (byte)0 : (byte)0x30;
        logical[38] = 0x02;
    }

    internal static void WriteLight(byte[] logical, PadLight light)
    {
        logical[2] = (byte)(logical[2] | 0x01 | 0x04 | 0x10);
        logical[9] = light.Mute > 2 ? (byte)0 : light.Mute;
        // Bluetooth keeps the startup lightbar animation until this setup is sent.
        logical[39] = 0x02;
        logical[42] = 0x02;
        logical[43] = light.Brightness > 2 ? (byte)1 : light.Brightness;
        logical[44] = light.Player == 0 ? (byte)0 : (byte)((light.Player & 0x1F) | 0x20);
        logical[45] = light.BarOn ? light.R : (byte)0;
        logical[46] = light.BarOn ? light.G : (byte)0;
        logical[47] = light.BarOn ? light.B : (byte)0;
    }

    static void WriteTrigger(byte[] report, int offset, bool engaged, int level)
    {
        if (!engaged || level <= 0)
        {
            report[offset] = 0x00;
            return;
        }

        report[offset] = 0x01;
        report[offset + 1] = 30;
        report[offset + 2] = (byte)(8 + level * 80 / 100);
    }

    static uint Crc32(ReadOnlySpan<byte> reportPrefix)
    {
        uint crc = 0xFFFFFFFF;
        void Mix(byte value)
        {
            crc ^= value;
            for (var i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }

        Mix(0xA2);
        foreach (var value in reportPrefix)
            Mix(value);
        return ~crc;
    }

    void PlayTestClip()
    {
    }

    void PlayFallback()
    {
        Tone(523, 160, 0.22f);
        Thread.Sleep(30);
        Tone(659, 160, 0.22f);
        Thread.Sleep(30);
        Tone(784, 240, 0.22f);
    }

    void PlayTone(double frequency, int milliseconds, float gain)
    {
        MMDevice? speaker = null;
        try
        {
            speaker = FindSpeaker();
            if (speaker is null)
            {
                MarkSpeakerMissing();
                return;
            }

            if (Notice == DeviceNotice.SpeakerMissing)
                Publish(Kind, DeviceNotice.None);

            var tone = new RightChannelTone(frequency, milliseconds, gain);
            PlayProvider(speaker, tone, milliseconds + 150);
        }
        catch
        {
            MarkSpeakerMissing();
        }
        finally
        {
            speaker?.Dispose();
        }
    }

    bool PlayProvider(ISampleProvider source, int maxMs)
    {
        MMDevice? speaker = null;
        try
        {
            speaker = FindSpeaker();
            if (speaker is null)
            {
                MarkSpeakerMissing();
                return false;
            }

            if (Notice == DeviceNotice.SpeakerMissing)
                Publish(Kind, DeviceNotice.None);
            return PlayProvider(speaker, source, maxMs);
        }
        catch
        {
            MarkSpeakerMissing();
            return false;
        }
        finally
        {
            speaker?.Dispose();
        }
    }

    bool PlayProvider(MMDevice speaker, ISampleProvider source, int maxMs)
    {
        using var output = new WasapiOut(speaker, AudioClientShareMode.Shared, true, 100);
        output.Init(source);
        using var done = new ManualResetEventSlim(false);
        output.PlaybackStopped += (_, _) => done.Set();
        output.Play();
        var waited = 0;
        while (waited < maxMs && !cancel.IsCancellationRequested)
        {
            if (done.Wait(20))
                break;
            waited += 20;
        }

        try { output.Stop(); } catch { /* already stopped */ }
        return true;
    }

    static MMDevice? FindSpeaker()
    {
        using var enumerator = new MMDeviceEnumerator();
        foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            var name = device.FriendlyName ?? "";
            if (name.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase))
            {
                device.Dispose();
                continue;
            }

            if (name.Contains("Wireless Controller", StringComparison.OrdinalIgnoreCase)
                || name.Contains("DualSense", StringComparison.OrdinalIgnoreCase))
                return device;
            device.Dispose();
        }
        return null;
    }

    void MarkWriteFailed()
    {
        if (Kind is LinkKind.Usb or LinkKind.Bluetooth)
            Publish(Kind, DeviceNotice.HapticFailed);
    }

    void MarkSpeakerMissing()
    {
        if (Kind is LinkKind.Usb or LinkKind.Bluetooth && Notice != DeviceNotice.HapticFailed)
            Publish(Kind, DeviceNotice.SpeakerMissing);
    }

    void CloseStream()
    {
        primed = false;
        trackpad.Reset();
        MouseSender.ReleaseIfHeld();
        Volatile.Write(ref ready, 0);
        lock (gate)
        {
            lightReady = false;
            try { stream?.Dispose(); } catch { /* already closed */ }
            stream = null;
        }
    }

    void Publish(LinkKind kind, DeviceNotice notice)
    {
        Kind = kind;
        Notice = notice;
        StatusChanged?.Invoke(kind, notice);
    }

    static HapticCue CueFor(BrowserAction? action) => action switch
    {
        BrowserAction.OpenBrowser => HapticCue.Confirm,
        BrowserAction.NewTab => HapticCue.TickLight,
        BrowserAction.Back => HapticCue.Back,
        BrowserAction.Forward => HapticCue.Forward,
        BrowserAction.Refresh => HapticCue.Success,
        BrowserAction.CloseTab => HapticCue.Cancel,
        BrowserAction.ZoomOut => HapticCue.ZoomOut,
        BrowserAction.ZoomIn => HapticCue.ZoomIn,
        BrowserAction.Activate => HapticCue.TickLight,
        BrowserAction.Delete => HapticCue.TickLight,
        _ => HapticCue.Light
    };

    void Fire(Fired fired)
    {
        if (!Perform(fired))
            return;
        Play(CueFor(fired.Action));
        Action?.Invoke(fired);
    }

    void Steer(Axes axes)
    {
        var now = Environment.TickCount64;
        var dt = lastSteer == 0 ? 8 : (int)Math.Clamp(now - lastSteer, 1, 40);
        lastSteer = now;

        var (lx, ly) = StickMath.Deflection(axes.LeftX, axes.LeftY);
        pointerRemX += lx * 0.010 * dt;
        pointerRemY += ly * 0.010 * dt;
        var dx = Math.Clamp((int)pointerRemX, -14, 14);
        var dy = Math.Clamp((int)pointerRemY, -14, 14);
        pointerRemX -= dx;
        pointerRemY -= dy;
        if (dx != 0 || dy != 0)
            MouseSender.MovePixels(dx, dy);

        var (_, ry) = StickMath.Deflection(axes.RightX, axes.RightY);
        stickScroll += ry * dt;
        if (stickScroll >= 3500)
        {
            MouseSender.Wheel(-1);
            stickScroll -= 3500;
        }
        else if (stickScroll <= -3500)
        {
            MouseSender.Wheel(1);
            stickScroll += 3500;
        }
    }

    void RunTrackpad(ReadOnlySpan<byte> report, bool capturing, long nowMs)
    {
        var allow = !capturing && enabled() && allowInput() && Volatile.Read(ref surfaceCapture) == 0;
        var ownClick = !HasCommand(PadButton.Touch)
            && Volatile.Read(ref bindings).ActionFor(PadButton.Touch) is null;
        foreach (var ev in trackpad.Update(TouchParser.Parse(report), allow, ownClick, nowMs))
        {
            switch (ev.Kind)
            {
                case TrackKind.Move:
                    MouseSender.Move(ev.X, ev.Y);
                    break;
                case TrackKind.LeftDown:
                    MouseSender.Button(true);
                    break;
                case TrackKind.LeftUp:
                    MouseSender.Button(false);
                    break;
                case TrackKind.Wheel:
                    MouseSender.Wheel(ev.Y);
                    break;
                case TrackKind.HWheel:
                    MouseSender.WheelHorizontal(ev.X);
                    break;
                case TrackKind.ZoomIn:
                case TrackKind.ZoomOut:
                case TrackKind.CloseTab:
                    var action = ev.Kind switch
                    {
                        TrackKind.ZoomIn => BrowserAction.ZoomIn,
                        TrackKind.ZoomOut => BrowserAction.ZoomOut,
                        _ => BrowserAction.CloseTab
                    };
                    Fire(new Fired(action, "Touch", PadButton.Touch));
                    break;
            }
        }
    }

    bool HasCommand(PadButton button) => Volatile.Read(ref commands).For(button) is not null;

    bool HasSurface(PadButton button) =>
        surfaceChord?.Invoke(button) is KeyChord chord && !chord.IsEmpty;

    bool KeyboardWants(PadButton button) =>
        Volatile.Read(ref keyboardOpen)?.Invoke() == true
        && button is PadButton.Square or PadButton.Circle or PadButton.Triangle
            or PadButton.L1 or PadButton.L2 or PadButton.R1 or PadButton.R2 or PadButton.Cross;

    bool Perform(Fired fired)
    {
        if (surfaceChord?.Invoke(fired.Button) is KeyChord extra && !extra.IsEmpty)
            return ShortcutSender.Send(extra);

        var custom = Volatile.Read(ref commands).For(fired.Button);
        if (custom is ButtonCommand command)
            return SendCommand(command);

        if (fired.Action is not BrowserAction action)
            return false;
        var chord = Volatile.Read(ref shortcuts).For(action);
        if (action == BrowserAction.OpenBrowser)
        {
            var opened = BrowserWindow.OpenOrFocus();
            if (!chord.IsEmpty)
                ShortcutSender.Send(chord);
            return opened;
        }

        if (!chord.IsEmpty)
            return ShortcutSender.Send(chord);
        if (action != BrowserAction.Activate)
            return false;

        MouseSender.Tap(MouseKey.Left);
        return true;
    }

    static bool SendCommand(ButtonCommand command)
    {
        var sent = false;
        if (!command.Keys.IsEmpty)
            sent = ShortcutSender.Send(command.Keys);
        if (command.Mouse != MouseKey.None)
        {
            MouseSender.Tap(command.Mouse);
            sent = true;
        }

        return sent;
    }

    sealed class RightChannelTone : ISampleProvider
    {
        readonly double step;
        readonly float gain;
        int framesLeft;
        double phase;

        public RightChannelTone(double frequency, int milliseconds, float gain)
        {
            this.gain = gain;
            step = 2 * Math.PI * frequency / WaveFormat.SampleRate;
            framesLeft = WaveFormat.SampleRate * milliseconds / 1000;
        }

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

        public int Read(float[] buffer, int offset, int count)
        {
            var frames = Math.Min(count / 2, framesLeft);
            for (var i = 0; i < frames; i++)
            {
                var sample = (float)(Math.Sin(phase) * gain);
                phase += step;
                buffer[offset + (i * 2)] = 0;
                buffer[offset + (i * 2) + 1] = sample;
            }

            framesLeft -= frames;
            return frames * 2;
        }
    }

    sealed class RightChannelClip : ISampleProvider
    {
        readonly ISampleProvider source;
        readonly float[] raw = new float[8192];
        readonly float gain;
        long framesLeft;

        public RightChannelClip(ISampleProvider source, float gain, int seconds)
        {
            this.source = source;
            this.gain = gain;
            framesLeft = 48000L * seconds;
        }

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

        public int Read(float[] buffer, int offset, int count)
        {
            var frames = (int)Math.Min(count / 2, framesLeft);
            frames = Math.Min(frames, raw.Length / 2);
            if (frames <= 0)
                return 0;
            var got = source.Read(raw, 0, frames * 2);
            var gotFrames = got / 2;
            for (var i = 0; i < gotFrames; i++)
            {
                var sample = (raw[i * 2] + raw[(i * 2) + 1]) * 0.5f * gain;
                buffer[offset + (i * 2)] = 0;
                buffer[offset + (i * 2) + 1] = sample;
            }

            framesLeft -= gotFrames;
            return gotFrames * 2;
        }
    }
}
