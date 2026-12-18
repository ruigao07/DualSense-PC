using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DualSensePcController.Core;
using Brushes = System.Windows.Media.Brushes;
using Forms = System.Windows.Forms;

namespace DualSensePcController;

public readonly record struct HintChip(int X, int Y, string Text);

public partial class HintWindow : Window
{
    public const double MarginRight = 24;
    public const double MarginBottom = 28;
    const int WmMouseActivate = 0x0021;
    const int MaNoActivate = 3;

    bool positioned;
    bool dragging;
    double originLeft;
    double originTop;
    int grabX;
    int grabY;
    double? savedX;
    double? savedY;

    public event Action<double, double>? Moved;

    public HintWindow()
    {
        InitializeComponent();
    }

    public void UseSaved(double? x, double? y)
    {
        if (x is null || y is null)
            return;
        savedX = x;
        savedY = y;
        positioned = false;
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

    public void ShowLines(IReadOnlyList<string> lines)
    {
        Lines.Children.Clear();
        if (lines.Count == 0)
        {
            Hide();
            return;
        }

        foreach (var line in lines)
        {
            Lines.Children.Add(new TextBlock
            {
                Text = line,
                Foreground = Brushes.White,
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 2)
            });
        }

        if (!IsVisible)
            Show();
        UpdateLayout();
        Place();
    }

    void Place()
    {
        if (dragging)
            return;
        if (!positioned)
        {
            if (savedX is double x && savedY is double y)
            {
                Left = x;
                Top = y;
            }
            else
                PlaceAtCorner();
            positioned = true;
        }

        KeepOnScreen();
    }

    void PlaceAtCorner()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var area = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        var width = ActualWidth * dpi.DpiScaleX;
        var height = ActualHeight * dpi.DpiScaleY;
        var x = area.Right - MarginRight * dpi.DpiScaleX - width;
        var y = area.Bottom - MarginBottom * dpi.DpiScaleY - height;
        if (x < area.Left)
            x = area.Left + 8;
        if (y < area.Top)
            y = area.Top + 8;
        Left = x / dpi.DpiScaleX;
        Top = y / dpi.DpiScaleY;
    }

    void KeepOnScreen()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var width = ActualWidth * dpi.DpiScaleX;
        var height = ActualHeight * dpi.DpiScaleY;
        var x = Left * dpi.DpiScaleX;
        var y = Top * dpi.DpiScaleY;
        var area = Forms.Screen.FromPoint(new System.Drawing.Point((int)x, (int)y)).WorkingArea;
        if (x + width > area.Right)
            x = area.Right - width;
        if (y + height > area.Bottom)
            y = area.Bottom - height;
        if (x < area.Left)
            x = area.Left;
        if (y < area.Top)
            y = area.Top;
        Left = x / dpi.DpiScaleX;
        Top = y / dpi.DpiScaleY;
    }

    void BeginDrag(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        dragging = true;
        originLeft = Left;
        originTop = Top;
        var point = Forms.Cursor.Position;
        grabX = point.X;
        grabY = point.Y;
        Card.CaptureMouse();
        e.Handled = true;
    }

    void Drag(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!dragging || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed)
            return;
        var point = Forms.Cursor.Position;
        var dpi = VisualTreeHelper.GetDpi(this);
        Left = originLeft + (point.X - grabX) / dpi.DpiScaleX;
        Top = originTop + (point.Y - grabY) / dpi.DpiScaleY;
    }

    void EndDrag(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!dragging)
            return;
        dragging = false;
        Card.ReleaseMouseCapture();
        KeepOnScreen();
        positioned = true;
        savedX = Left;
        savedY = Top;
        Moved?.Invoke(Left, Top);
        e.Handled = true;
    }
}
