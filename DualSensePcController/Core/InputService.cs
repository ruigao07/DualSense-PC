using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;

namespace DualSensePcController.Core;

public sealed class InputPumpService : ServiceBase
{
    InputServer? server;

    public InputPumpService()
    {
        ServiceName = InputNames.Service;
        CanStop = true;
        AutoLog = true;
    }

    protected override void OnStart(string[] args)
    {
        server = new InputServer();
        server.Start();
    }

    protected override void OnStop() => server?.Dispose();
}

sealed class InputServer : IDisposable
{
    readonly object listenGate = new();
    readonly object brokerGate = new();
    readonly CancellationTokenSource cancel = new();
    NamedPipeServerStream? listening;
    Stream? broker;
    byte[] nonce = Array.Empty<byte>();
    uint brokerPid;
    Thread? acceptThread;
    Thread? watchThread;

    public void Start()
    {
        acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "DualSense input" };
        watchThread = new Thread(WatchLoop) { IsBackground = true, Name = "DualSense broker" };
        acceptThread.Start();
        watchThread.Start();
        ServiceLog.Write("输入服务已启动。");
    }

    public void Dispose()
    {
        cancel.Cancel();
        lock (listenGate)
        {
            try { listening?.Dispose(); } catch { /* unblocks the accept wait */ }
        }

        lock (brokerGate)
        {
            try { broker?.Dispose(); } catch { /* broker will exit */ }
            broker = null;
        }

        KillBroker();
        cancel.Dispose();
    }

    void AcceptLoop()
    {
        while (!cancel.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                pipe = CreatePipe();
            }
            catch (Exception ex)
            {
                ServiceLog.Write("输入管道未建好。 " + ex.Message);
                if (cancel.Token.WaitHandle.WaitOne(400))
                    break;
                continue;
            }

            lock (listenGate)
                listening = pipe;
            try
            {
                pipe.WaitForConnection();
            }
            catch
            {
                pipe.Dispose();
                continue;
            }

            lock (listenGate)
            {
                if (ReferenceEquals(listening, pipe))
                    listening = null;
            }

            if (cancel.IsCancellationRequested)
            {
                pipe.Dispose();
                break;
            }

            var connected = pipe;
            ThreadPool.QueueUserWorkItem(_ => Handle(connected));
        }
    }

    void WatchLoop()
    {
        if (cancel.Token.WaitHandle.WaitOne(400))
            return;
        LaunchBroker();
        while (!cancel.Token.WaitHandle.WaitOne(1500))
        {
            if (!BrokerAlive())
                LaunchBroker();
        }
    }

    void Handle(NamedPipeServerStream pipe)
    {
        var keep = false;
        try
        {
            if (!InputFrames.TryRead(pipe, out var op, out var payload))
                return;
            var pid = ClientPid(pipe);
            var image = pid == 0 ? null : ProcessIdentity.ImagePath(pid);
            var sid = pid == 0 ? null : ProcessIdentity.UserSid(pid);
            if (op == InputFrames.Hello)
            {
                if (!BrokerHelloOk(pid, image, payload))
                {
                    pipe.WriteByte((byte)InputResult.Denied);
                    return;
                }

                lock (brokerGate)
                {
                    try { broker?.Dispose(); } catch { /* replaced */ }
                    broker = pipe;
                }

                keep = true;
                return;
            }

            if (!ClientOk(image, sid))
            {
                pipe.WriteByte((byte)InputResult.Denied);
                return;
            }

            var result = Forward(InputFrames.Write(op, payload));
            pipe.WriteByte((byte)result);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("输入请求被拒绝。 " + ex.Message);
        }
        finally
        {
            if (!keep)
                pipe.Dispose();
        }
    }

    InputResult Forward(byte[] frame)
    {
        Stream? stream;
        lock (brokerGate)
            stream = broker;
        if (stream is null)
            return InputResult.Unavailable;
        lock (stream)
        {
            try
            {
                stream.Write(frame, 0, frame.Length);
                stream.Flush();
                var reply = stream.ReadByte();
                if (reply < 0)
                {
                    DropBroker(stream);
                    return InputResult.Unavailable;
                }

                return (InputResult)reply;
            }
            catch
            {
                DropBroker(stream);
                return InputResult.Unavailable;
            }
        }
    }

    void DropBroker(Stream stream)
    {
        lock (brokerGate)
        {
            if (!ReferenceEquals(broker, stream))
                return;
            broker = null;
        }

        try { stream.Dispose(); } catch { /* already closed */ }
    }

    bool ClientOk(string? image, string? sid)
    {
        var policy = ServicePolicy.Read();
        var own = Environment.ProcessPath;
        if (PathGuard.SamePath(image, own) || PathGuard.SamePath(image, policy.ServiceExe))
            return true;
        return PathGuard.ClientAllowed(image, policy.DesktopExe, policy.ServiceExe)
            && PathGuard.UserAllowed(sid, policy.UserSid);
    }

    bool BrokerHelloOk(uint pid, string? image, byte[] payload)
    {
        var expected = nonce;
        if (brokerPid == 0 || pid != brokerPid || expected.Length == 0 || payload.Length != expected.Length)
            return false;
        if (!payload.AsSpan().SequenceEqual(expected))
            return false;
        var policy = ServicePolicy.Read();
        return PathGuard.SamePath(image, Environment.ProcessPath) || PathGuard.SamePath(image, policy.ServiceExe);
    }

    void LaunchBroker()
    {
        var session = ProcessLauncher.ActiveSession();
        if (session is 0 or 0xFFFFFFFF)
            return;
        KillBroker();
        lock (brokerGate)
        {
            try { broker?.Dispose(); } catch { /* new broker replaces it */ }
            broker = null;
        }

        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe))
            return;
        var next = RandomNumberGenerator.GetBytes(16);
        var command = $"\"{exe}\" --input-broker {Convert.ToHexString(next)}";
        if (!ProcessLauncher.StartInSession(session, command, out var pid))
        {
            ServiceLog.Write("未能在当前桌面启动输入代理。");
            return;
        }

        nonce = next;
        brokerPid = pid;
    }

    bool BrokerAlive()
    {
        var pid = brokerPid;
        if (pid == 0)
            return false;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return !process.HasExited;
        }
        catch
        {
            return false;
        }
    }

    void KillBroker()
    {
        var pid = brokerPid;
        brokerPid = 0;
        if (pid == 0)
            return;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (!process.HasExited)
                process.Kill(true);
        }
        catch
        {
            // Already gone.
        }
    }

    static uint ClientPid(NamedPipeServerStream pipe)
    {
        try
        {
            return ProcessIdentity.ClientPid(pipe.SafePipeHandle.DangerousGetHandle());
        }
        catch
        {
            return 0;
        }
    }

    static NamedPipeServerStream CreatePipe()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            InputNames.Pipe,
            PipeDirection.InOut,
            8,
            PipeTransmissionMode.Byte,
            PipeOptions.WriteThrough,
            4096,
            4096,
            security);
    }
}

public static class InputBroker
{
    static string keyboardStyle = KeyboardStyles.Dark;
    static int hostPid;
    static int hostMissLogged;
    static int watch = 1;

    public static void Run(string hexNonce)
    {
        if (!TryNonce(hexNonce, out var nonce))
            return;
        var watcher = new Thread(WatchSecure) { IsBackground = true, Name = "DualSense secure keyboard" };
        watcher.Start();
        using var pipe = new NamedPipeClientStream(".", InputNames.Pipe, PipeDirection.InOut);
        try
        {
            pipe.Connect(5000);
            var hello = InputFrames.Write(InputFrames.Hello, nonce);
            pipe.Write(hello, 0, hello.Length);
            pipe.Flush();
            while (InputFrames.TryRead(pipe, out var op, out var payload))
            {
                pipe.WriteByte((byte)Perform(op, payload));
                pipe.Flush();
            }
        }
        catch
        {
            // The service closed the pipe.
        }
        finally
        {
            Volatile.Write(ref watch, 0);
        }
    }

    static bool TryNonce(string hex, out byte[] nonce)
    {
        nonce = Array.Empty<byte>();
        if (hex.Length != 32)
            return false;
        nonce = new byte[16];
        for (var i = 0; i < 16; i++)
        {
            if (!byte.TryParse(hex.AsSpan(i * 2, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out nonce[i]))
                return false;
        }

        return true;
    }

    static InputResult Perform(byte op, byte[] payload)
    {
        if (op == InputFrames.Style)
        {
            keyboardStyle = KeyboardStyles.Normalize(Encoding.UTF8.GetString(payload));
            return InputResult.Ok;
        }

        using var attachment = SecureDesktop.EnterInput();
        if (attachment.Blocked)
            return InputResult.Secure;
        try
        {
            if (op == InputFrames.TypeText)
                TextInput.Send(TextInput.Characters(Encoding.UTF8.GetString(payload)));
            else if (op == InputFrames.TapKey && payload.Length >= 2)
                TextInput.Send(TextInput.Tap(BinaryPrimitives.ReadUInt16LittleEndian(payload)));
            else if (op != InputFrames.Ping)
                return InputResult.Denied;
            return InputResult.Ok;
        }
        catch
        {
            return InputResult.Unavailable;
        }
    }

    static void WatchSecure()
    {
        while (Volatile.Read(ref watch) == 1)
        {
            Thread.Sleep(400);
            if (Volatile.Read(ref watch) == 0 || !SecureDesktop.IsActive())
                continue;
            if (HostAlive())
                continue;
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
                continue;
            var style = keyboardStyle;
            var command = $"\"{exe}\" --secure-keyboard {style}";
            if (ProcessLauncher.StartOnDesktop(command, "winsta0\\Winlogon", out var pid))
            {
                Volatile.Write(ref hostPid, (int)pid);
                Interlocked.Exchange(ref hostMissLogged, 0);
                continue;
            }

            if (Interlocked.Exchange(ref hostMissLogged, 1) == 0)
                ServiceLog.Write("未能在锁屏桌面打开键盘。 " + Marshal.GetLastWin32Error());
        }
    }

    static bool HostAlive()
    {
        var pid = Volatile.Read(ref hostPid);
        if (pid == 0)
            return false;
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch
        {
            return false;
        }
    }
}

public static class InputInstall
{
    public static string ServiceBinaryPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "DualSensePcController",
        "DualSensePcInput.exe");

    public static bool IsRunning()
    {
        try
        {
            using var controller = new ServiceController(InputNames.Service);
            return controller.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;
        }
        catch
        {
            return false;
        }
    }

    public static bool MatchesApp()
    {
        var source = Environment.ProcessPath;
        return source is not null && File.Exists(ServiceBinaryPath) && SameHash(source, ServiceBinaryPath);
    }

    public static void EnsureRunning()
    {
        try
        {
            using var controller = new ServiceController(InputNames.Service);
            if (controller.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending)
                return;
            controller.Start();
            controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(8));
        }
        catch
        {
            // Missing, or this user cannot start it until the administrator install finishes.
        }
    }

    public static int Run()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User is null || !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            return 1;
        var source = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(source))
            return 2;
        try
        {
            StopIfPresent();
            Directory.CreateDirectory(Path.GetDirectoryName(ServiceBinaryPath)!);
            if (File.Exists(ServiceBinaryPath))
                File.SetAttributes(ServiceBinaryPath, FileAttributes.Normal);
            if (!PathGuard.SamePath(source, ServiceBinaryPath))
                File.Copy(source, ServiceBinaryPath, true);
            if (!ServiceControl.Install(ServiceBinaryPath))
                return 3;
            ServicePolicy.Write(source, ServiceBinaryPath, identity.User.Value);
            EnsureRunning();
            return IsRunning() ? 0 : 4;
        }
        catch (Exception ex)
        {
            ServiceLog.Write("安装输入服务失败。 " + ex.Message);
            return 5;
        }
    }

    static void StopIfPresent()
    {
        try
        {
            using var controller = new ServiceController(InputNames.Service);
            if (controller.Status == ServiceControllerStatus.Stopped)
                return;
            controller.Stop();
            controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
            Thread.Sleep(300);
        }
        catch
        {
            // The service is not installed yet.
        }
    }

    static bool SameHash(string left, string right)
    {
        using var algorithm = SHA256.Create();
        using var a = File.OpenRead(left);
        using var b = File.OpenRead(right);
        return algorithm.ComputeHash(a).AsSpan().SequenceEqual(algorithm.ComputeHash(b));
    }
}

static class ServicePolicy
{
    const string KeyPath = @"SOFTWARE\DualSensePcController";

    public static (string DesktopExe, string ServiceExe, string UserSid) Read()
    {
        using var key = Registry.LocalMachine.OpenSubKey(KeyPath);
        return (
            key?.GetValue("DesktopExe") as string ?? "",
            key?.GetValue("ServiceExe") as string ?? "",
            key?.GetValue("UserSid") as string ?? "");
    }

    public static void Write(string desktopExe, string serviceExe, string userSid)
    {
        using var key = Registry.LocalMachine.CreateSubKey(KeyPath);
        key.SetValue("DesktopExe", desktopExe);
        key.SetValue("ServiceExe", serviceExe);
        key.SetValue("UserSid", userSid);
    }
}

static class ServiceLog
{
    public static void Write(string message)
    {
        try
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "DualSensePcController",
                "service.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
        }
        catch
        {
            // The desktop log is a different file.
        }
    }
}

static class ServiceControl
{
    const uint ScManagerCreate = 0x0002;
    const uint ScManagerConnect = 0x0001;
    const uint ServiceAllAccess = 0xF01FF;
    const uint ServiceWin32OwnProcess = 0x00000010;
    const uint ServiceAutoStart = 0x00000002;
    const uint ServiceErrorNormal = 0x00000001;
    const uint DescriptionLevel = 1;
    const uint DaclSecurityInformation = 0x4;
    const int ErrorServiceAlreadyRunning = 1056;

    public static bool Install(string exe)
    {
        var scm = OpenSCManager(null, null, ScManagerConnect | ScManagerCreate);
        if (scm == IntPtr.Zero)
            return false;
        var bin = $"\"{exe}\" --input-service";
        try
        {
            var service = OpenService(scm, InputNames.Service, ServiceAllAccess);
            if (service == IntPtr.Zero)
            {
                service = CreateService(
                    scm,
                    InputNames.Service,
                    "DualSense PC Input",
                    ServiceAllAccess,
                    ServiceWin32OwnProcess,
                    ServiceAutoStart,
                    ServiceErrorNormal,
                    bin,
                    null,
                    IntPtr.Zero,
                    null,
                    null,
                    null);
            }
            else if (!ChangeServiceConfig(
                service,
                ServiceWin32OwnProcess,
                ServiceAutoStart,
                ServiceErrorNormal,
                bin,
                null,
                IntPtr.Zero,
                null,
                null,
                null,
                "DualSense PC Input"))
            {
                CloseServiceHandle(service);
                return false;
            }

            if (service == IntPtr.Zero)
                return false;
            try
            {
                var description = new ServiceDescription
                {
                    Text = "Injects input for DualSense PC on this computer only."
                };
                ChangeServiceConfig2(service, DescriptionLevel, ref description);
                AllowInteractiveStart(service);
                if (!StartService(service, 0, IntPtr.Zero) && Marshal.GetLastWin32Error() != ErrorServiceAlreadyRunning)
                    ServiceLog.Write("输入服务已安装，但没有启动。 " + Marshal.GetLastWin32Error());
                return true;
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(scm);
        }
    }

    static void AllowInteractiveStart(IntPtr service)
    {
        const string sddl = "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPWPDTLOCRRC;;;IU)";
        if (!ConvertStringSecurityDescriptorToSecurityDescriptor(sddl, 1, out var descriptor, out _))
            return;
        try
        {
            SetServiceObjectSecurity(service, DaclSecurityInformation, descriptor);
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ServiceDescription
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string Text;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr OpenSCManager(string? machine, string? database, uint access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr OpenService(IntPtr manager, string service, uint access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateService(
        IntPtr manager,
        string service,
        string display,
        uint access,
        uint serviceType,
        uint startType,
        uint errorControl,
        string binaryPath,
        string? loadOrderGroup,
        IntPtr tagId,
        string? dependencies,
        string? startName,
        string? password);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ChangeServiceConfig(
        IntPtr service,
        uint serviceType,
        uint startType,
        uint errorControl,
        string binaryPath,
        string? loadOrderGroup,
        IntPtr tagId,
        string? dependencies,
        string? startName,
        string? password,
        string display);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ChangeServiceConfig2(IntPtr service, uint infoLevel, ref ServiceDescription info);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool StartService(IntPtr service, uint argc, IntPtr argv);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool CloseServiceHandle(IntPtr handle);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(
        string sddl,
        uint revision,
        out IntPtr descriptor,
        out uint size);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool SetServiceObjectSecurity(IntPtr service, uint securityInformation, IntPtr descriptor);

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);
}

static class ProcessLauncher
{
    const uint TokenAssignPrimary = 0x0001;
    const uint TokenDuplicate = 0x0002;
    const uint TokenQuery = 0x0008;
    const uint TokenAdjustDefault = 0x0080;
    const uint TokenAdjustSession = 0x0100;
    const uint TokenAdjustPrivileges = 0x0020;
    const uint TokenAllAccess = 0xF01FF;
    const int TokenSessionId = 12;
    const uint CreateNoWindow = 0x08000000;
    const uint CreateUnicodeEnvironment = 0x00000400;
    const uint CreateBreakawayFromJob = 0x01000000;
    const uint PrivilegeEnabled = 0x00000002;

    public static bool StartOnDesktop(string commandLine, string desktop, out uint pid)
    {
        pid = 0;
        var startup = new StartupInfo
        {
            cb = Marshal.SizeOf<StartupInfo>(),
            desktop = desktop
        };
        var command = new StringBuilder(commandLine);
        if (!CreateProcess(null, command, IntPtr.Zero, IntPtr.Zero, false, CreateUnicodeEnvironment, IntPtr.Zero, null, ref startup, out var info))
            return false;
        pid = info.processId;
        CloseHandle(info.thread);
        CloseHandle(info.process);
        return true;
    }

    public static uint ActiveSession() => WTSGetActiveConsoleSessionId();

    public static bool StartInSession(uint sessionId, string commandLine, out uint pid)
    {
        pid = 0;
        Enable("SeAssignPrimaryTokenPrivilege");
        Enable("SeIncreaseQuotaPrivilege");
        Enable("SeTcbPrivilege");
        if (!OpenProcessToken(GetCurrentProcess(), TokenDuplicate | TokenAssignPrimary | TokenQuery | TokenAdjustDefault | TokenAdjustSession, out var token))
            return false;
        try
        {
            if (!DuplicateTokenEx(token, TokenAllAccess, IntPtr.Zero, 2, 1, out var duplicate))
                return false;
            try
            {
                if (!SetTokenInformation(duplicate, TokenSessionId, ref sessionId, sizeof(uint)))
                    return false;
                var startup = new StartupInfo
                {
                    cb = Marshal.SizeOf<StartupInfo>(),
                    desktop = "winsta0\\default"
                };
                var command = new StringBuilder(commandLine);
                var flags = CreateNoWindow | CreateUnicodeEnvironment | CreateBreakawayFromJob;
                if (!CreateProcessAsUser(duplicate, null, command, IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, null, ref startup, out var info))
                {
                    flags = CreateNoWindow | CreateUnicodeEnvironment;
                    command = new StringBuilder(commandLine);
                    if (!CreateProcessAsUser(duplicate, null, command, IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, null, ref startup, out info))
                        return false;
                }

                pid = info.processId;
                CloseHandle(info.thread);
                CloseHandle(info.process);
                return true;
            }
            finally
            {
                CloseHandle(duplicate);
            }
        }
        finally
        {
            CloseHandle(token);
        }
    }

    static void Enable(string privilege)
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out var token))
            return;
        try
        {
            if (!LookupPrivilegeValue(null, privilege, out var luid))
                return;
            var privileges = new TokenPrivileges
            {
                Count = 1,
                Luid = luid,
                Attributes = PrivilegeEnabled
            };
            AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            CloseHandle(token);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Luid
    {
        public uint Low;
        public int High;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TokenPrivileges
    {
        public uint Count;
        public Luid Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int cb;
        public string? reserved;
        public string? desktop;
        public string? title;
        public int x;
        public int y;
        public int width;
        public int height;
        public int charsX;
        public int charsY;
        public int fill;
        public int flags;
        public short show;
        public short reserved2;
        public IntPtr reserved3;
        public IntPtr stdIn;
        public IntPtr stdOut;
        public IntPtr stdErr;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo
    {
        public IntPtr process;
        public IntPtr thread;
        public uint processId;
        public uint threadId;
    }

    [DllImport("kernel32.dll")]
    static extern uint WTSGetActiveConsoleSessionId();

    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr attributes, int level, int type, out IntPtr duplicate);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool SetTokenInformation(IntPtr token, int @class, ref uint value, uint length);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool LookupPrivilegeValue(string? system, string name, out Luid luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPrivileges privileges, uint length, IntPtr previous, IntPtr returned);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(
        string? application,
        StringBuilder command,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        bool inherit,
        uint flags,
        IntPtr environment,
        string? directory,
        ref StartupInfo startup,
        out ProcessInfo info);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcessAsUser(
        IntPtr token,
        string? application,
        StringBuilder command,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        bool inherit,
        uint flags,
        IntPtr environment,
        string? directory,
        ref StartupInfo startup,
        out ProcessInfo info);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr handle);
}

static class ProcessIdentity
{
    const uint ProcessQueryLimited = 0x1000;
    const int TokenUser = 1;

    public static uint ClientPid(IntPtr pipe)
    {
        return GetNamedPipeClientProcessId(pipe, out var pid) ? pid : 0;
    }

    public static string? ImagePath(uint pid)
    {
        var process = OpenProcess(ProcessQueryLimited, false, pid);
        if (process == IntPtr.Zero)
            return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(process, 0, buffer, ref size) ? buffer.ToString() : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    public static string? UserSid(uint pid)
    {
        var process = OpenProcess(ProcessQueryLimited, false, pid);
        if (process == IntPtr.Zero)
            return null;
        try
        {
            if (!OpenProcessToken(process, 0x0008, out var token))
                return null;
            try
            {
                GetTokenInformation(token, TokenUser, IntPtr.Zero, 0, out var needed);
                if (needed <= 0)
                    return null;
                var buffer = Marshal.AllocHGlobal(needed);
                try
                {
                    if (!GetTokenInformation(token, TokenUser, buffer, needed, out _))
                        return null;
                    var user = Marshal.PtrToStructure<TokenUserInfo>(buffer);
                    return new SecurityIdentifier(user.User.Sid).Value;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                CloseHandle(token);
            }
        }
        finally
        {
            CloseHandle(process);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SidAndAttributes
    {
        public IntPtr Sid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TokenUserInfo
    {
        public SidAndAttributes User;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out uint clientProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool GetTokenInformation(IntPtr token, int @class, IntPtr buffer, int length, out int returned);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr handle);
}
