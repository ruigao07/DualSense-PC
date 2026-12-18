using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using DualSensePcController.Core;

namespace DualSensePcController;

public partial class OverlayWindow : Window
{
    public OverlayWindow(AppState state)
    {
        InitializeComponent();
        state.PropertyChanged += (_, _) => Hide();
        Hide();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = Native.GetWindowLongPtr(hwnd, Native.GwlExStyle).ToInt64();
        style |= Native.WsExTransparent | Native.WsExToolWindow | Native.WsExNoActivate;
        Native.SetWindowLongPtr(hwnd, Native.GwlExStyle, new IntPtr(style));
    }

}
