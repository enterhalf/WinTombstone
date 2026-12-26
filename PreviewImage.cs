using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace WinTombstone;

internal static class PreviewImage
{
    // 只在后台采集时处理一次。宽高各缩至约 1/4，常驻像素数约为原图的 1/16。
    public static Bitmap CreateBlurred(Bitmap original)
    {
        var preview = new Bitmap((original.Width + 3) / 4, (original.Height + 3) / 4, PixelFormat.Format32bppRgb);
        try
        {
            using (var g = Graphics.FromImage(preview))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                Scale(g, original, new Rectangle(Point.Empty, preview.Size), InterpolationMode.HighQualityBilinear);
            }
            GaussianBlur(preview, original.Size);
            return preview;
        }
        catch { preview.Dispose(); throw; }
    }

    // 用原图像素定义标准差：奇数宽高分别向上取整后，仍保持相同的横、纵扩散距离。
    // 横向结果只缓存纵向卷积核覆盖的几行。即使是 4K 截图也不需要两块整图大小的临时数组。
    private static void GaussianBlur(Bitmap image, Size original)
    {
        int w = image.Width, h = image.Height;
        double sigma = Math.Clamp(Math.Min(original.Width, original.Height) / 80d, 12, 20);
        var horizontal = Kernel(sigma * w / original.Width);
        var vertical = Kernel(sigma * h / original.Height);
        int rx = horizontal.Length - 1, ry = vertical.Length - 1;
        var line = new int[w + 2 * rx];
        var ring = new int[2 * ry + 1][];
        var window = new int[ring.Length][];
        var data = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
        try
        {
            int next = 0;
            for (int y = 0; y < h; y++)
            {
                // 先读到当前窗口底部，才能覆盖输出行；下轮只替换已离开窗口的最旧一行。
                while (next < h && next <= y + ry)
                {
                    Marshal.Copy(data.Scan0 + next * data.Stride, line, rx, w);
                    line.AsSpan(0, rx).Fill(line[rx]);
                    line.AsSpan(rx + w).Fill(line[rx + w - 1]);
                    var row = ring[next % ring.Length] ??= new int[w];
                    for (int x = 0; x < w; x++) row[x] = Filter(line, x + rx, horizontal);
                    next++;
                }
                // 上下边界和左右一样延长边缘像素。每行只做一次环形寻址，像素循环不取模。
                for (int i = 0; i < window.Length; i++)
                    window[i] = ring[Math.Clamp(y - ry + i, 0, h - 1) % ring.Length];
                for (int x = 0; x < w; x++) line[x] = Filter(window[ry], x, vertical, window);
                Marshal.Copy(line, 0, data.Scan0 + y * data.Stride, w);
            }
        }
        finally { image.UnlockBits(data); }
    }

    private const int One = 1 << 14;
    private static int[] Kernel(double sigma)
    {
        // 归一化定点权重，舍入误差放回中心，保证常量颜色和边缘亮度不变。
        int radius = (int)Math.Ceiling(3 * sigma);
        var kernel = new int[radius + 1];
        double Weight(int i) => Math.Exp(-i * i / (2 * sigma * sigma));
        double sum = 1;
        for (int i = 1; i <= radius; i++) sum += 2 * Weight(i);
        kernel[0] = One;
        for (int i = 1; i <= radius; i++)
        {
            kernel[i] = (int)Math.Round(One * Weight(i) / sum);
            kernel[0] -= 2 * kernel[i];
        }

        return kernel;
    }

    private static int Filter(int[] row, int x, int[] kernel, int[][]? window = null)
    {
        int radius = kernel.Length - 1, value = row[x];
        int r = ((value >> 16) & 255) * kernel[0] + One / 2;
        int g = ((value >> 8) & 255) * kernel[0] + One / 2;
        int b = (value & 255) * kernel[0] + One / 2;
        for (int i = 1; i <= radius; i++)
        {
            int a = window == null ? row[x - i] : window[radius - i][x];
            int z = window == null ? row[x + i] : window[radius + i][x];
            int weight = kernel[i];
            r += (((a >> 16) & 255) + ((z >> 16) & 255)) * weight;
            g += (((a >> 8) & 255) + ((z >> 8) & 255)) * weight;
            b += ((a & 255) + (z & 255)) * weight;
        }
        return (r / One << 16) | (g / One << 8) | (b / One);
    }

    public static void Draw(Graphics g, Bitmap image, Rectangle bounds)
    {
        // 不支持原生缩放的设备仍能用 GDI+ 绘制同一张截图。
        if (NativeHelper.PaintPreview(g, image, bounds)) return;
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
