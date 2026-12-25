using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;

namespace WinTombstone;

internal static class PreviewImage
{
    // 只在后台采集时处理一次。宽高各缩至约 1/4，常驻像素数约为原图的 1/16。
    public static Bitmap CreateBlurred(Bitmap original)
    {
        var preview = new Bitmap((original.Width + 3) / 4, (original.Height + 3) / 4, PixelFormat.Format32bppPArgb);
        try
        {
            using (var g = Graphics.FromImage(preview))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                Scale(g, original, new Rectangle(Point.Empty, preview.Size), InterpolationMode.HighQualityBilinear);
            }
            using var blur = new BlurEffect(2.5f, false);
            preview.ApplyEffect(blur, Rectangle.Empty);
            return preview;
        }
        catch { preview.Dispose(); throw; }
    }

    public static void Draw(Graphics g, Bitmap image, Rectangle bounds)
    {
        if (bounds.Size == image.Size)
            g.DrawImageUnscaled(image, bounds.Location);
        else
            Scale(g, image, bounds, InterpolationMode.Bilinear);
    }

    private static void Scale(Graphics g, Bitmap image, Rectangle bounds, InterpolationMode mode)
    {
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.InterpolationMode = mode;
        g.DrawImage(image, bounds, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, edges);
    }
}
