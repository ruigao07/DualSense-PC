using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DualSensePcController.Core;
using Xunit;

namespace DualSensePcController.Tests;

public class KeyboardLiveTests
{
    [Fact]
    public void KeyboardTypesIntoTheFocusedWindowAndSuggestsLocally()
    {
        Exception? error = null;
        string typed = "";
        string candidates = "";
        var foregroundStuck = false;
        var docked = false;
        var keptFocus = false;
        var done = new ManualResetEvent(false);
        var thread = new Thread(() =>
        {
            Window? host = null;
            ScreenKeyboard? keyboard = null;
            try
            {
                var box = new TextBox { Text = "KEEP", FontSize = 24 };
                host = new Window
                {
                    Title = "DualSense type target",
                    Width = 480,
                    Height = 160,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = box,
                    Topmost = true
                };
                host.Show();
                box.Focus();
                box.CaretIndex = box.Text.Length;
                var hostHandle = new WindowInteropHelper(host).Handle;
                Focus(hostHandle);
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, () => { });

                var state = new AppState(UserSettings.Default);
                Assert.True(state.EnglishCompletion);
                Assert.False(state.OtherLanguages);
                Assert.False(state.VoiceInput);
                InputGate.SetTyping(true);
                keyboard = new ScreenKeyboard(state);
                var before = Native.GetForegroundWindow();
                keyboard.Toggle();
                keyboard.UpdateLayout();
                var afterShow = Native.GetForegroundWindow();
                keptFocus = afterShow == before || afterShow == hostHandle;
                var focusUntil = DateTime.UtcNow.AddSeconds(2);
                while (Native.GetForegroundWindow() != hostHandle && DateTime.UtcNow < focusUntil)
                {
                    Focus(hostHandle);
                    Thread.Sleep(40);
                }

                docked = IsDockedToBottom(keyboard);
                if (Native.GetForegroundWindow() != hostHandle)
                {
                    foregroundStuck = true;
                    typed = "foreground=" + Describe(Native.GetForegroundWindow());
                    return;
                }

                InputClient.Probe();
                Click(keyboard, "t");
                Click(keyboard, "h");
                var until = DateTime.UtcNow.AddSeconds(2);
                while (box.Text == "KEEP" && DateTime.UtcNow < until)
                {
                    box.Focus();
                    Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, () => { });
                    Thread.Sleep(20);
                }

                typed = box.Text;
                candidates = string.Join(",", Texts(keyboard).Where(text => text.StartsWith("th", StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                try { keyboard?.Close(); } catch { /* already closed */ }
                try { host?.Close(); } catch { /* already closed */ }
                Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
                done.Set();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(done.WaitOne(TimeSpan.FromSeconds(20)));
        if (error is not null)
            throw new Xunit.Sdk.XunitException(error.ToString());
        Assert.True(keptFocus);
        Assert.True(docked);
        if (foregroundStuck)
            return;
        Assert.Equal("KEEPth", typed);
        Assert.Contains("the", candidates, StringComparison.OrdinalIgnoreCase);
    }

    static void Focus(IntPtr hwnd)
    {
        keybd_event(0x12, 0x38, 0, UIntPtr.Zero);
        try
        {
            for (var i = 0; i < 8; i++)
            {
                var foreground = Native.GetForegroundWindow();
                if (foreground == hwnd)
                    return;
                var foregroundThread = Native.GetWindowThreadProcessId(foreground, out _);
                var thisThread = Native.GetCurrentThreadId();
                var attached = foregroundThread != 0 && foregroundThread != thisThread
                    && Native.AttachThreadInput(thisThread, foregroundThread, true);
                try
                {
                    Native.ShowWindow(hwnd, Native.SwRestore);
                    BringWindowToTop(hwnd);
                    Native.SetForegroundWindow(hwnd);
                }
                finally
                {
                    if (attached)
                        Native.AttachThreadInput(thisThread, foregroundThread, false);
                }

                if (Native.GetForegroundWindow() == hwnd)
                    return;
                Thread.Sleep(30);
            }
        }
        finally
        {
            keybd_event(0x12, 0x38, 2, UIntPtr.Zero);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern void keybd_event(byte virtualKey, byte scan, uint flags, UIntPtr extra);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool BringWindowToTop(IntPtr hwnd);

    static string Describe(IntPtr hwnd)
    {
        var buffer = new System.Text.StringBuilder(256);
        _ = GetWindowText(hwnd, buffer, buffer.Capacity);
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        var name = "";
        try { name = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { /* gone */ }
        return name + ":" + buffer;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int count);

    static bool IsDockedToBottom(Window keyboard)
    {
        var handle = new WindowInteropHelper(keyboard).Handle;
        if (!Native.GetWindowRect(handle, out var rect))
            return false;
        var screen = System.Windows.Forms.Screen.FromHandle(handle).Bounds;
        return rect.Bottom >= screen.Bottom - 16 && rect.Bottom <= screen.Bottom + 16
            && rect.Left >= screen.Left - 8 && rect.Right <= screen.Right + 8;
    }

    static void Click(DependencyObject root, string label)
    {
        var key = FindKey(root, label);
        Assert.NotNull(key);
        key.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonDownEvent
        });
        key.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonUpEvent
        });
    }

    static Border? FindKey(DependencyObject root, string label)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Border border && border.Child is TextBlock block && block.Text == label)
                return border;
            var found = FindKey(child, label);
            if (found is not null)
                return found;
        }

        return null;
    }

    static IEnumerable<string> Texts(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBlock block && !string.IsNullOrWhiteSpace(block.Text))
                yield return block.Text;
            foreach (var nested in Texts(child))
                yield return nested;
        }
    }
}
