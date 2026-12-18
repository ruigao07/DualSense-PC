using System.Buffers.Binary;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace DualSensePcController.Core;

public enum InputResult : byte
{
    Ok = 0,
    Denied = 1,
    Secure = 2,
    Unavailable = 3
}

public static class InputNames
{
    public const string Service = "DualSensePcInput";
    public const string Pipe = "DualSensePc.Input";
}

public static class InjectPlan
{
    public enum Route
    {
        Drop,
        Service,
        Local
    }

    public static Route Choose(bool canType, InputResult result)
    {
        if (!canType || result == InputResult.Secure)
            return Route.Drop;
        if (result == InputResult.Ok)
            return Route.Service;
        return Route.Local;
    }
}

public static class InputGate
{
    static int typing;

    public static bool Typing => Volatile.Read(ref typing) == 1;

    public static void SetTyping(bool allow) => Volatile.Write(ref typing, allow ? 1 : 0);
}

public static class PathGuard
{
    public static bool SamePath(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
            return false;
        try
        {
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool ClientAllowed(string? image, string? desktopExe, string? serviceExe) =>
        SamePath(image, desktopExe) || SamePath(image, serviceExe);

    public static bool UserAllowed(string? clientSid, string? registeredSid)
    {
        if (string.IsNullOrWhiteSpace(registeredSid))
            return false;
        return string.Equals(clientSid, registeredSid, StringComparison.OrdinalIgnoreCase);
    }
}

public static class InputFrames
{
    public const byte TypeText = 1;
    public const byte TapKey = 2;
    public const byte Ping = 3;
    public const byte Hello = 4;
    public const byte Style = 5;
    public const int MaxPayload = 1024;

    public static byte[] Write(byte op, ReadOnlySpan<byte> payload)
    {
        var buffer = new byte[5 + payload.Length];
        buffer[0] = op;
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(1), payload.Length);
        payload.CopyTo(buffer.AsSpan(5));
        return buffer;
    }

    public static bool TryRead(Stream stream, out byte op, out byte[] payload)
    {
        op = 0;
        payload = Array.Empty<byte>();
        Span<byte> head = stackalloc byte[5];
        if (!ReadExact(stream, head))
            return false;
        op = head[0];
        var length = BinaryPrimitives.ReadInt32LittleEndian(head[1..]);
        if (length is < 0 or > MaxPayload)
            return false;
        payload = new byte[length];
        return length == 0 || ReadExact(stream, payload);
    }

    public static bool ReadExact(Stream stream, Span<byte> buffer)
    {
        var filled = 0;
        while (filled < buffer.Length)
        {
            var read = stream.Read(buffer[filled..]);
            if (read <= 0)
                return false;
            filled += read;
        }

        return true;
    }
}

public static class InputPipe
{
    public static InputResult Type(string text, int timeoutMs = 40)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length > InputFrames.MaxPayload)
            return InputResult.Denied;
        return Transact(InputFrames.TypeText, bytes, timeoutMs);
    }

    public static InputResult Tap(ushort virtualKey, int timeoutMs = 40)
    {
        Span<byte> payload = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, virtualKey);
        return Transact(InputFrames.TapKey, payload.ToArray(), timeoutMs);
    }

    public static InputResult Ping(int timeoutMs = 40) =>
        Transact(InputFrames.Ping, Array.Empty<byte>(), timeoutMs);

    public static InputResult Style(string style, int timeoutMs = 40)
    {
        var bytes = Encoding.UTF8.GetBytes(KeyboardStyles.Normalize(style));
        return Transact(InputFrames.Style, bytes, timeoutMs);
    }

    static InputResult Transact(byte op, byte[] payload, int timeoutMs)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", InputNames.Pipe, PipeDirection.InOut, PipeOptions.None);
            pipe.Connect(timeoutMs);
            var frame = InputFrames.Write(op, payload);
            pipe.Write(frame, 0, frame.Length);
            pipe.Flush();
            var reply = pipe.ReadByte();
            return reply < 0 ? InputResult.Unavailable : (InputResult)reply;
        }
        catch
        {
            return InputResult.Unavailable;
        }
    }
}

public static class InputClient
{
    static readonly object Gate = new();
    static readonly Queue<Work> Pending = new();
    static int pumping;
    static int deniedLogged;
    static int refreshGen;
    static long downUntil;

    readonly record struct Work(bool Text, string Value, ushort Key);

    public static void Type(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;
        Enqueue(new Work(true, text, 0));
    }

    public static void Tap(ushort virtualKey)
    {
        if (virtualKey == 0)
            return;
        Enqueue(new Work(false, "", virtualKey));
    }

    public static void ForgetPause()
    {
        Interlocked.Increment(ref refreshGen);
        Volatile.Write(ref downUntil, 0);
    }

    public static bool ServiceKnownDown => Environment.TickCount64 < Volatile.Read(ref downUntil);

    public static void RememberStyle(string style)
    {
        var name = KeyboardStyles.Normalize(style);
        ThreadPool.QueueUserWorkItem(_ => InputPipe.Style(name));
    }

    public static void Probe()
    {
        var result = InputPipe.Ping();
        if (result is InputResult.Unavailable or InputResult.Denied)
            MarkDown();
        else if (result == InputResult.Ok)
            Volatile.Write(ref downUntil, 0);
    }

    static void MarkDown()
    {
        var until = Environment.TickCount64 + 2000;
        Volatile.Write(ref downUntil, until);
        var gen = Interlocked.Increment(ref refreshGen);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var wait = until - Environment.TickCount64 - 300;
            if (wait > 0)
                Thread.Sleep((int)Math.Min(wait, 5000));
            if (gen != Volatile.Read(ref refreshGen))
                return;
            if (Environment.TickCount64 + 400 < Volatile.Read(ref downUntil))
                return;
            Probe();
        });
    }

    static void Enqueue(Work work)
    {
        if (!InputGate.Typing)
            return;
        if (ServiceKnownDown)
        {
            try
            {
                DeliverLocal(work);
            }
            catch (Exception ex)
            {
                ErrorLog.Write("输入未送出。 " + ex.Message);
            }

            return;
        }

        lock (Gate)
        {
            Pending.Enqueue(work);
            if (pumping == 1)
                return;
            pumping = 1;
        }

        ThreadPool.QueueUserWorkItem(_ => Pump());
    }

    static void Pump()
    {
        while (true)
        {
            Work work;
            lock (Gate)
            {
                if (Pending.Count == 0)
                {
                    pumping = 0;
                    if (Pending.Count == 0)
                        return;
                    pumping = 1;
                }

                work = Pending.Dequeue();
            }

            try
            {
                Deliver(work);
            }
            catch (Exception ex)
            {
                ErrorLog.Write("输入未送出。 " + ex.Message);
            }
        }
    }

    static void Deliver(Work work)
    {
        if (!InputGate.Typing || SecureDesktop.IsActive())
            return;
        var result = InputResult.Unavailable;
        if (Environment.TickCount64 >= Volatile.Read(ref downUntil))
        {
            result = work.Text ? InputPipe.Type(work.Value) : InputPipe.Tap(work.Key);
            if (result is InputResult.Unavailable or InputResult.Denied)
                MarkDown();
        }

        if (InjectPlan.Choose(true, result) != InjectPlan.Route.Local)
            return;
        if (result == InputResult.Denied && Interlocked.Exchange(ref deniedLogged, 1) == 0)
            ErrorLog.Write("输入服务没有接受这个程序，普通窗口改为本机输入。");
        DeliverLocal(work);
    }

    static void DeliverLocal(Work work)
    {
        if (!InputGate.Typing || SecureDesktop.IsActive())
            return;
        if (work.Text)
            TextInput.Send(TextInput.Characters(work.Value));
        else
            TextInput.Send(TextInput.Tap(work.Key));
    }
}
