using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Application = System.Windows.Application;

namespace DualSensePcController;

static class IconFactory
{
    const string LogoUri = "pack://application:,,,/Assets/logo.png";
    const int CornerRadius = 7;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);

    public static System.Drawing.Icon TrayIcon()
    {
        using var bitmap = RoundedBitmap(32);
        var handle = bitmap.GetHicon();
        try
        {
            return (System.Drawing.Icon)System.Drawing.Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    public static ImageSource WindowIcon()
    {
        using var bitmap = RoundedBitmap(64);
        using var buffer = new MemoryStream();
        bitmap.Save(buffer, ImageFormat.Png);
        buffer.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = buffer;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    static Bitmap RoundedBitmap(int size)
    {
        var source = Application.GetResourceStream(new Uri(LogoUri, UriKind.Absolute))
            ?? throw new InvalidOperationException("Missing logo.");
        using var buffer = new MemoryStream();
        source.Stream.CopyTo(buffer);
        buffer.Position = 0;
        using var original = new Bitmap(buffer);
        var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.CompositingQuality = CompositingQuality.HighQuality;
        graphics.Clear(System.Drawing.Color.Transparent);
        var radius = Math.Max(2, size * CornerRadius / 32);
        using (var path = RoundedRect(new RectangleF(0, 0, size, size), radius))
        {
            graphics.SetClip(path);
            graphics.DrawImage(original, new Rectangle(0, 0, size, size));
        }

        return bitmap;
    }

    static GraphicsPath RoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var diameter = radius * 2;
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
