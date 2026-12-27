using System.Buffers;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace WinTombstone;

// 同一条冰蓝高光旋转到四边。长度用归一化坐标，宽高不同的窗口也会在四边中点同时合拢。
internal static class FrostRim
{
    private const int Samples = 320;
    internal static int Depth(Rectangle frame, int dpi) =>
        Math.Min((int)Math.Round(22 * dpi / 96d), Math.Min(frame.Width, frame.Height) / 6);

    internal static int Stroke(Rectangle frame, int dpi) =>
        Math.Min((int)Math.Round(2 * dpi / 96d), Math.Min(frame.Width, frame.Height) / 2);

    internal static int DrawOutline(Graphics g, Rectangle frame, int dpi)
    {
        int stroke = Stroke(frame, dpi);
        const ButtonBorderStyle solid = ButtonBorderStyle.Solid;
        var color = Color.FromArgb(21, 140, 232);
        if (stroke <= 0)
        {
            if (Math.Min(frame.Width, frame.Height) == 1)
            {
                using var brush = new SolidBrush(color);
                g.FillRectangle(brush, frame);
            }
            return 0;
        }
        ControlPaint.DrawBorder(g, frame, color, stroke, solid, color, stroke, solid,
            color, stroke, solid, color, stroke, solid);
        return stroke;
    }

    internal static void Draw(Graphics g, Rectangle frame, int dpi, float progress)
    {
        int stroke = DrawOutline(g, frame, dpi);
        int depth = Depth(frame, dpi);
        if (stroke <= 0 || depth <= stroke || progress >= 1) return;
        using var strip = LightStrip(stroke - 1, depth - 1, progress);
        // 只有冰蓝高光内缩一像素，露出最外沿的蓝边。
        DrawStrip(g, Rectangle.Inflate(frame, -1, -1), strip.Height, strip);
    }

    // 冰蓝复用单张纹理；光界力铺到可见框外沿，每边单独取样，四角按对角线划分。
    internal static void DrawStrip(Graphics g, Rectangle frame, int height, Bitmap strip,
        Action<int, int>? prepareEdge = null, bool preScaled = false)
    {
        var state = g.Save();
        try
        {
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.InterpolationMode = preScaled ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
            using var edges = preScaled ? null : new ImageAttributes();
            edges?.SetWrapMode(WrapMode.TileFlipXY);
            g.TranslateTransform(frame.Left, frame.Top);
            for (int i = 0; i < 4; i++)
            {
                int width = i % 2 == 0 ? frame.Width : frame.Height;
                GraphicsState? sector = null;
                if (prepareEdge != null)
                {
                    prepareEdge(i, width);
                    sector = g.Save();
                    using var clip = new GraphicsPath();
                    ReadOnlySpan<Point> points = [new(0, 0), new(width, 0), new(width - height, height), new(height, height)];
                    clip.AddPolygon(points);
                    g.SetClip(clip, CombineMode.Intersect);
                }
                var bounds = new Rectangle(0, 0, width, height);
                // 预缩放后只取当前边已写入的矩形，旋转时不再二次采样。
                if (preScaled) g.DrawImage(strip, bounds, bounds, GraphicsUnit.Pixel);
                else g.DrawImage(strip, bounds, 0, 0, strip.Width, strip.Height, GraphicsUnit.Pixel, edges);
                if (sector != null) g.Restore(sector);
                g.TranslateTransform(width, 0);
                g.RotateTransform(90);
            }
        }
        finally { g.Restore(state); }
    }

    internal static void Upload(Bitmap strip, int[] pixels)
    {
        var data = strip.LockBits(new(0, 0, strip.Width, strip.Height), ImageLockMode.WriteOnly, strip.PixelFormat);
        try { Marshal.Copy(pixels, 0, data.Scan0, data.Width * data.Height); }
        finally { strip.UnlockBits(data); }
    }

    // 只计算一个窄条的像素，不随截图面积分配整窗缓冲。四角先亮，亮点沿边缘相向而行；
    // 到中点后余辉一起收回。解冻不再叠加新的高光。
    private static Bitmap LightStrip(int stroke, int depth, float progress)
    {
        var strip = new Bitmap(Samples, depth, PixelFormat.Format32bppPArgb);
        var pixels = ArrayPool<int>.Shared.Rent(Samples * depth);
        try
        {
            float travel = Math.Min(1, progress / .69f);
            float front = travel * (1.6f - .6f * travel);
            float decay = 1 - Smooth((progress - .58f) / .42f);
            float intensity = (.36f + .64f * Smooth(progress / .15f)) * decay;
            for (int x = 0; x < Samples / 2; x++)
            {
                float distance = x * 2f / (Samples - 1);
                float delta = distance - front;
                float glint = MathF.Exp(-delta * delta * 95);
                float wake = MathF.Exp(-delta * delta * (delta > 0 ? 22 : 3.5f));
                float light = intensity * (.14f + .86f * wake);
                float peak = intensity * glint;
                for (int y = 0; y < depth; y++)
                {
                    float falloff = 1 - Math.Max(0, y - stroke) / (float)(depth - stroke);
                    float alpha = y < stroke ? light : light * .76f * falloff * falloff * falloff;
                    float sheen = y < stroke ? peak : peak * falloff * falloff;
                    int a = (int)(255 * alpha + .5f);
                    int r = (int)((21 + 199 * sheen) * alpha + .5f);
                    int g = (int)((168 + 85 * sheen) * alpha + .5f);
                    int color = (a << 24) | (r << 16) | (g << 8) | a;
                    pixels[y * Samples + x] = pixels[(y + 1) * Samples - 1 - x] = color;
                }
            }
            Upload(strip, pixels);
            return strip;
        }
        catch { strip.Dispose(); throw; }
        finally { ArrayPool<int>.Shared.Return(pixels); }
    }

    internal static float Smooth(float value)
    {
        float t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
