using System.Windows.Threading;
using DualSensePcController.Core;
using HidSharp;

namespace DualSensePcController;

static class SecureKeyboardHost
{
    public static void Run(string style)
    {
        if (!SecureDesktop.IsSecureName(SecureDesktop.ThreadDesktopName()))
        {
            ServiceLog.Write("锁屏键盘没有出现在 Winlogon 桌面上。");
            return;
        }

        var state = new AppState(UserSettings.Default);
        state.KeyboardStyle = KeyboardStyles.Normalize(style);
        state.EnglishCompletion = true;
        InputGate.SetTyping(true);
        var app = new System.Windows.Application();
        var keyboard = new ScreenKeyboard(state, direct: true);
        var pointer = new SecurePointer();
        pointer.Start();
        keyboard.ShowForSecure();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        timer.Tick += (_, _) =>
        {
            if (!SecureDesktop.IsActive())
                app.Shutdown();
        };
        timer.Start();
        app.Run();
        pointer.Dispose();
    }
}

sealed class SecurePointer : IDisposable
{
    readonly CancellationTokenSource cancel = new();
    Thread? thread;

    public void Start()
    {
        thread = new Thread(Read) { IsBackground = true, Name = "DualSense secure pointer" };
        thread.Start();
    }

    public void Dispose()
    {
        cancel.Cancel();
        thread?.Join(800);
        cancel.Dispose();
    }

    void Read()
    {
        HidStream? stream = null;
        try
        {
            stream = Open();
            if (stream is null)
                return;
            var buffer = new byte[547];
            var remX = 0.0;
            var remY = 0.0;
            var cross = false;
            var last = Environment.TickCount64;
            while (!cancel.IsCancellationRequested)
            {
                int read;
                try
                {
                    read = stream.Read(buffer, 0, buffer.Length);
                }
                catch
                {
                    continue;
                }

                if (read < 8)
                    continue;
                var now = Environment.TickCount64;
                var dt = (int)Math.Clamp(now - last, 1, 40);
                last = now;
                var axes = ReportParser.ReadAxes(buffer.AsSpan(0, read));
                var (lx, ly) = StickMath.Deflection(axes.LeftX, axes.LeftY);
                remX += lx * 0.010 * dt;
                remY += ly * 0.010 * dt;
                var dx = Math.Clamp((int)remX, -14, 14);
                var dy = Math.Clamp((int)remY, -14, 14);
                remX -= dx;
                remY -= dy;
                if (dx != 0 || dy != 0)
                    MouseSender.MovePixels(dx, dy);
                var pad = ReportParser.Parse(buffer.AsSpan(0, read));
                if (pad.Cross == cross)
                    continue;
                cross = pad.Cross;
                MouseSender.Button(cross);
            }
        }
        finally
        {
            stream?.Dispose();
        }
    }

    static HidStream? Open()
    {
        List<HidDevice> devices;
        try
        {
            devices = DeviceList.Local.GetHidDevices(0x054C, 0x0CE6).ToList();
        }
        catch
        {
            return null;
        }

        foreach (var device in devices)
        {
            int length;
            try
            {
                length = device.GetMaxInputReportLength();
            }
            catch
            {
                continue;
            }

            if (length < 64)
                continue;
            var configuration = new OpenConfiguration();
            configuration.SetOption(OpenOption.Exclusive, false);
            configuration.SetOption(OpenOption.Interruptible, true);
            if (!device.TryOpen(configuration, out var opened))
                continue;
            opened.ReadTimeout = 200;
            return opened;
        }

        return null;
    }
}
