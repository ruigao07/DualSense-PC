using System.Windows;
using System.Windows.Media.Effects;
using DualSensePcController.Core;
using Controls = System.Windows.Controls;
using Media = System.Windows.Media;

namespace DualSensePcController;

public partial class ControllerFace : Controls.UserControl
{
    readonly Dictionary<PadButton, (Controls.Button Button, Controls.TextBlock Job)> keys;
    readonly Dictionary<PadButton, Media.Brush> inks = new();
    readonly Media.Brush hotInk = Paint(0xF7, 0xFB, 0xFF);
    readonly List<FaceLabel> faceLabels = new();

    public ControllerFace()
    {
        InitializeComponent();
        Art.SizeChanged += (_, _) => LayoutLabels();
        Body.Data = Shell();
        FaceMark(BtnL2, "L2");
        FaceMark(BtnR2, "R2");
        FaceMark(BtnL1, "L1");
        FaceMark(BtnR1, "R1");
        FaceMark(BtnPs, "PS");
        keys = new Dictionary<PadButton, (Controls.Button, Controls.TextBlock)>
        {
            [PadButton.L2] = (BtnL2, Caption(BtnL2, 0, -18, 172)),
            [PadButton.L1] = (BtnL1, Caption(BtnL1, 0, 32, 150)),
            [PadButton.R2] = (BtnR2, Caption(BtnR2, 0, -18, 172)),
            [PadButton.R1] = (BtnR1, Caption(BtnR1, 0, 32, 150)),
            [PadButton.Touch] = (BtnTouch, Caption(BtnTouch, 48, 116, 160)),
            [PadButton.Create] = (BtnCreate, Caption(BtnCreate, -50, -20, 86, TextAlignment.Right)),
            [PadButton.Options] = (BtnOptions, Caption(BtnOptions, -10, 38, 72)),
            [PadButton.Up] = (BtnUp, Caption(BtnUp, -29, -18, 100)),
            [PadButton.Left] = (BtnLeft, Caption(BtnLeft, -142, 10, 88, TextAlignment.Right)),
            [PadButton.Right] = (BtnRight, Caption(BtnRight, -210, 10, 110, TextAlignment.Right)),
            [PadButton.Down] = (BtnDown, Caption(BtnDown, -29, 44, 100)),
            [PadButton.L3] = (BtnL3, Caption(BtnL3, -8, 68, 82)),
            [PadButton.R3] = (BtnR3, Caption(BtnR3, -8, 68, 82)),
            [PadButton.PS] = (BtnPs, Caption(BtnPs, -18, 48, 80)),
            [PadButton.Triangle] = (BtnTriangle, Caption(BtnTriangle, 134, 14, 84, TextAlignment.Left)),
            [PadButton.Square] = (BtnSquare, Caption(BtnSquare, 184, 0, 84, TextAlignment.Left)),
            [PadButton.Circle] = (BtnCircle, Caption(BtnCircle, 84, 28, 84, TextAlignment.Left)),
            [PadButton.Cross] = (BtnCross, Caption(BtnCross, 134, 18, 84, TextAlignment.Left))
        };
        foreach (var (button, pair) in keys)
        {
            inks[button] = pair.Button.Foreground;
            System.Windows.Automation.AutomationProperties.SetName(pair.Button, button.ToString());
            var picked = button;
            pair.Button.Click += (_, _) => Picked?.Invoke(picked);
        }
    }

    public event Action<PadButton>? Picked;

    public void Show(AppState state)
    {
        Art.MaxHeight = state.FaceEdit is null ? 440 : 292;
        foreach (var (button, pair) in keys)
        {
            var hot = state.FaceEdit == button || state.HighlightButton == button.ToString();
            var custom = state.Commands.For(button);
            var caption = custom is { IsEmpty: false } command
                ? UiText.CommandText(state.Language, command)
                : "";
            pair.Job.Text = caption;
            pair.Job.Visibility = caption.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            var job = UiText.ButtonJob(state.Language, button, custom, state.Bindings, state.Shortcuts, false);
            var title = UiText.ButtonTitle(state.Language, button);
            pair.Button.ToolTip = job is "—" ? title : $"{title}    {job}";
            pair.Button.Foreground = hot ? hotInk : inks[button];
            pair.Button.Effect = hot
                ? new DropShadowEffect
                {
                    Color = Media.Color.FromRgb(0xD7, 0xE8, 0xFF),
                    BlurRadius = 16,
                    ShadowDepth = 0,
                    Opacity = 0.9
                }
                : null;
        }

        LayoutLabels();
    }

    static Media.Geometry Shell()
    {
        var deck = new Media.RectangleGeometry(new Rect(108, 124, 704, 170), 72, 72);
        var left = new Media.EllipseGeometry(new System.Windows.Point(270, 348), 146, 158);
        var right = new Media.EllipseGeometry(new System.Windows.Point(650, 348), 146, 158);
        var center = new Media.EllipseGeometry(new System.Windows.Point(460, 308), 176, 132);
        var grips = new Media.CombinedGeometry(Media.GeometryCombineMode.Union, left, right);
        var decked = new Media.CombinedGeometry(Media.GeometryCombineMode.Union, grips, center);
        var shell = new Media.CombinedGeometry(Media.GeometryCombineMode.Union, decked, deck);
        var flat = shell.GetFlattenedPathGeometry();
        flat.Freeze();
        return flat;
    }

    void FaceMark(Controls.Button button, string text)
    {
        var mark = new Controls.TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        mark.SetBinding(Controls.TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Controls.Button.Foreground)) { Source = button });
        var box = new Controls.Grid { IsHitTestVisible = false };
        box.Children.Add(mark);
        LabelLayer.Children.Add(box);
        faceLabels.Add(new FaceLabel(box, mark, Controls.Canvas.GetLeft(button), Controls.Canvas.GetTop(button), button.Width, button.Height, 12, 16));
    }

    Controls.TextBlock Caption(Controls.Button button, double dx, double dy, double width, TextAlignment align = TextAlignment.Center)
    {
        var text = new Controls.TextBlock
        {
            FontSize = 12,
            FontFamily = new Media.FontFamily("Segoe UI"),
            Foreground = Paint(0xE7, 0xED, 0xF4),
            TextAlignment = align,
            TextWrapping = TextWrapping.Wrap,
            IsHitTestVisible = false
        };
        LabelLayer.Children.Add(text);
        faceLabels.Add(new FaceLabel(text, text, Controls.Canvas.GetLeft(button) + dx, Controls.Canvas.GetTop(button) + dy, width, 0, 12, 16));
        return text;
    }

    void LayoutLabels()
    {
        if (Art.ActualWidth <= 0 || Art.ActualHeight <= 0 || Pad.Width <= 0 || Pad.Height <= 0)
            return;
        var scale = Math.Min(Art.ActualWidth / Pad.Width, Art.ActualHeight / Pad.Height);
        if (scale <= 0 || double.IsNaN(scale) || double.IsInfinity(scale))
            return;
        var originX = (Art.ActualWidth - (Pad.Width * scale)) / 2;
        var originY = (Art.ActualHeight - (Pad.Height * scale)) / 2;
        var dpi = Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (dpi <= 0)
            dpi = 1;
        double Snap(double value) => Math.Round(value * dpi) / dpi;
        double SnapEven(double value)
        {
            var px = Math.Max(8, Math.Round(value * dpi));
            if (px % 2 != 0)
                px += 1;
            return px / dpi;
        }

        double SnapFont(double dip)
        {
            var px = Math.Max(8, Math.Round(dip * dpi));
            return px / dpi;
        }

        foreach (var label in faceLabels)
        {
            label.Text.FontSize = SnapFont(label.Font * scale);
            label.Text.LineHeight = double.NaN;
            Controls.Canvas.SetLeft(label.Element, Snap(originX + (label.X * scale)));
            Controls.Canvas.SetTop(label.Element, Snap(originY + (label.Y * scale)));
            label.Element.Width = SnapEven(label.Width * scale);
            if (label.Height > 0)
                label.Element.Height = SnapEven(label.Height * scale);
        }
    }

    readonly record struct FaceLabel(FrameworkElement Element, Controls.TextBlock Text, double X, double Y, double Width, double Height, double Font, double Line);

    static Media.SolidColorBrush Paint(byte r, byte g, byte b)
    {
        var brush = new Media.SolidColorBrush(Media.Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
