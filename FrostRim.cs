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

    internal static void Draw(Graphics g, Rectangle frame, int dpi, float progress, bool releasing)
    {
        int stroke = Math.Min((int)Math.Round(2 * dpi / 96d), Math.Min(frame.Width, frame.Height) / 2);
        if (stroke <= 0) return;
        // 始终留一条饱和蓝色的外轮廓。即使高光最亮时，在浅色窗口上也能分辨边界。
        const ButtonBorderStyle solid = ButtonBorderStyle.Solid;
        var blue = Color.FromArgb(21, 140, 232);
        ControlPaint.DrawBorder(g, frame, blue, stroke, solid, blue, stroke, solid,
            blue, stroke, solid, blue, stroke, solid);

        int depth = Depth(frame, dpi);
        if (depth <= stroke || (!releasing && progress >= 1)) return;
        // 光晕在内侧衰减至透明；外侧保留一像素深色轮廓，不覆盖桌面或窗口正文。
        var inset = Rectangle.Inflate(frame, -1, -1);
        using var strip = LightStrip(stroke - 1, depth - 1, progress, releasing);
        var state = g.Save();
        try
        {
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.InterpolationMode = InterpolationMode.Bilinear;
            using var edges = new ImageAttributes();
            edges.SetWrapMode(WrapMode.TileFlipXY);
            g.TranslateTransform(inset.Left, inset.Top);
            for (int i = 0; i < 4; i++)
            {
                int width = i % 2 == 0 ? inset.Width : inset.Height;
                g.DrawImage(strip, new Rectangle(0, 0, width, strip.Height), 0, 0, strip.Width, strip.Height, GraphicsUnit.Pixel, edges);
                g.TranslateTransform(width, 0);
                g.RotateTransform(90);
            }
        }
        finally { g.Restore(state); }
    }

    // 只计算一个窄条的像素，不随截图面积分配整窗缓冲。四角先亮，亮点沿边缘相向而行；
    // 到中点后余辉一起收回。解冻只画一次较淡的轮廓，交由原 HWND 的淡出带走。
    private static Bitmap LightStrip(int stroke, int depth, float progress, bool releasing)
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
                float light = releasing ? .52f : intensity * (.14f + .86f * wake);
                float peak = releasing ? .24f : intensity * glint;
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
            var data = strip.LockBits(new(0, 0, Samples, depth), ImageLockMode.WriteOnly, strip.PixelFormat);
            try { Marshal.Copy(pixels, 0, data.Scan0, Samples * depth); }
            finally { strip.UnlockBits(data); }
            return strip;
        }
        catch { strip.Dispose(); throw; }
        finally { ArrayPool<int>.Shared.Return(pixels); }
    }

    private static float Smooth(float value)
    {
        float t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
