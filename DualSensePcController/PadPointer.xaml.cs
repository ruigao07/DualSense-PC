using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using DualSensePcController.Core;
using Forms = System.Windows.Forms;

namespace DualSensePcController;

public partial class PadPointer : Window
{
    const double TipX = 3.25;
    const double TipY = 2.6;
    static readonly uint[] CursorIds =
    {
        32512, 32513, 32514, 32515, 32516,
        32642, 32643, 32644, 32645, 32646,
        32648, 32649, 32650
    };

    static IntPtr blank;
    bool systemHidden;
    bool seeded;
    bool padOwns;
    System.Drawing.Point lastPoint;

    static string MarkerPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DualSensePcController",
        "cursor-hidden");

    public PadPointer()
    {
        InitializeComponent();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => RestoreSystemCursor();
    }

    public static void RepairSystemCursor()
    {
        var abandoned = File.Exists(MarkerPath);
        ReloadSystemCursors();
        if (!abandoned)
            return;
        TryDelete(MarkerPath);
        ErrorLog.Write("系统光标被换成空白指针后进程没有恢复，鼠标指针不可见。已重新加载系统光标。");
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = Native.GetWindowLongPtr(hwnd, Native.GwlExStyle).ToInt64();
        style |= Native.WsExTransparent | Native.WsExToolWindow | Native.WsExNoActivate;
        Native.SetWindowLongPtr(hwnd, Native.GwlExStyle, new IntPtr(style));
    }

    public void Follow(bool armed)
    {
        var point = Forms.Cursor.Position;
        if (!seeded)
        {
            seeded = true;
            lastPoint = point;
        }

        var moved = point != lastPoint;
        lastPoint = point;
        var driven = Environment.TickCount64 - MouseSender.LastPointerMs < 120;
        if (driven)
            padOwns = true;
        else if (moved)
            padOwns = false;

        if (!armed || !padOwns)
        {
            if (IsVisible)
                Hide();
            RestoreSystemCursor();
            return;
        }

        if (!IsVisible)
            Show();
        var dip = ToDip(point);
        Left = dip.X - TipX;
        Top = dip.Y - TipY;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, Native.SwpNoMove | Native.SwpNoSize | Native.SwpNoActivate);
        HideSystemCursor();
    }

    public void RestoreSystemCursor()
    {
        if (!systemHidden && !File.Exists(MarkerPath))
            return;
        ReloadSystemCursors();
        TryDelete(MarkerPath);
        Mouse.OverrideCursor = null;
        systemHidden = false;
    }

    static void ReloadSystemCursors()
    {
        var reloaded = Native.SystemParametersInfo(Native.SpiSetCursors, 0, IntPtr.Zero, 0);
        var count = Native.ShowCursor(true);
        var guard = 0;
        while (count < 0 && guard++ < 32)
            count = Native.ShowCursor(true);
        while (count > 0 && guard++ < 64)
            count = Native.ShowCursor(false);
        if (!reloaded)
            ErrorLog.Write("重新加载系统光标失败，鼠标指针可能仍然不可见。");
    }

    void HideSystemCursor()
    {
        var count = Native.ShowCursor(false);
        if (count >= 0)
        {
            while ((count = Native.ShowCursor(false)) >= 0) { }
        }
        else if (count < -1)
        {
            while (count < -1)
                count = Native.ShowCursor(true);
        }

        if (systemHidden)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath)!);
            File.WriteAllText(MarkerPath, DateTime.Now.ToString("o"));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("无法记录光标隐藏状态。 " + ex.Message);
        }

        ApplyBlankCursors();
        Mouse.OverrideCursor = System.Windows.Input.Cursors.None;
        systemHidden = true;
    }

    static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("无法清除光标隐藏标记。 " + ex.Message);
        }
    }

    static void ApplyBlankCursors()
    {
        if (blank == IntPtr.Zero)
            blank = CreateBlank();
        if (blank == IntPtr.Zero)
            return;
        foreach (var id in CursorIds)
            Native.SetSystemCursor(Native.CopyIcon(blank), id);
    }

    static IntPtr CreateBlank()
    {
        var width = Native.GetSystemMetrics(Native.SmCxCursor);
        var height = Native.GetSystemMetrics(Native.SmCyCursor);
        if (width <= 0 || height <= 0)
        {
            width = 32;
            height = 32;
        }

        var row = ((width + 15) / 16) * 2;
        var and = new byte[row * height];
        var xor = new byte[row * height];
        Array.Fill(and, (byte)0xFF);
        return Native.CreateCursor(Native.GetModuleHandle(null), 0, 0, width, height, and, xor);
    }

    System.Windows.Point ToDip(System.Drawing.Point point)
    {
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is null)
            return new System.Windows.Point(point.X, point.Y);
        return source.CompositionTarget.TransformFromDevice.Transform(new System.Windows.Point(point.X, point.Y));
    }

    protected override void OnClosed(EventArgs e)
    {
        RestoreSystemCursor();
        base.OnClosed(e);
    }
}
