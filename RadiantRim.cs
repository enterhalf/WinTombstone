using System.Buffers;
using System.Drawing.Imaging;
using System.Numerics;
using static WinTombstone.FrostRim;

namespace WinTombstone;

// 同一个 120 KiB 的预乘窄条依次合成四边；不保留上一帧，也不从已绘制角标的画面取色。
internal sealed class RadiantRim : IDisposable
{
    private const int Samples = 640, Rows = 48;
    internal static readonly Color Outline = Color.FromArgb(104, 175, 202);
    private readonly Bitmap _strip = new(Samples, Rows, PixelFormat.Format32bppPArgb);
    private EdgeSamples? _source;

    internal static int Depth(Rectangle frame, int dpi) =>
        Math.Min((int)Math.Round(64 * dpi / 96d), Math.Min(frame.Width, frame.Height) / 6);

    public void Dispose() => _strip.Dispose();

    internal void Draw(Graphics g, Rectangle frame, int depth, Bitmap? image, Rectangle client, float entry, float exit)
    {
        // 入场只展开，不回落。静止和解冻首帧使用相同的褶面；中途恢复也只收窄，不倒放相位。
        float phase = .46f * Smooth(entry);
        float opening = .70f * Smooth(entry * (2 - entry)) * (1 - Smooth(exit / .86f));
        if (opening < .016f) return;
        if (image != null && (_source == null || !_source.Matches(image, client, frame, depth)))
            _source = new EdgeSamples(image, client, frame, depth);

        var pixels = ArrayPool<int>.Shared.Rent(Samples * Rows);
        try
        {
            DrawStrip(g, frame, depth, _strip, (edge, width) =>
            {
                LightRealm(pixels, _source, edge, width, depth, phase, opening);
                Upload(_strip, pixels);
            });
        }
        finally { ArrayPool<int>.Shared.Return(pixels); }
    }

    private static float Beam(float x) => 1 / (1 + x * x);

    private static int Pixel(Vector3 color, float alpha)
    {
        int a = (int)(255 * alpha + .5f);
        var rgb = color * alpha + new Vector3(.5f);
        return (a << 24) | ((int)rgb.X << 16) | ((int)rgb.Y << 8) | (int)rgb.Z;
    }

    // 平滑插值固定格点，不逐帧换随机数。沿边移动采样坐标，细褶跟着宽褶流动。
    private static float Noise(float x)
    {
        static float Knot(int i)
        {
            uint n = unchecked((uint)i * 0x9e3779b9u);
            n = unchecked((n ^ (n >> 16)) * 0x85ebca6bu);
            return (n >> 16) * (2f / 65535) - 1;
        }
        int k = (int)MathF.Floor(x);
        float a = Knot(k);
        return a + (Knot(k + 1) - a) * Smooth(x - k);
    }

    private static void LightRealm(int[] pixels, EdgeSamples? source, int edge, int width, int depth,
        float phase, float opening)
    {
        float scale = .08f + .92f * opening, power = .86f * Smooth(1.6f * opening);
        float length = Math.Min(34, (width + 2f) / depth);
        float tangent = (float)depth / (width + 1);
        float rowStep = (depth - 1f) / (Rows * depth);
        for (int x = 0; x < Samples; x++)
        {
            // 绘制区域内缩一像素。纹素中心先映回客户区像素中心，再按 EdgeSamples 的坐标归一化。
            float along = (x + .5f) * width / Samples;
            float u = (along + .5f) / (width + 1);
            float corner = (Math.Min(along, width - along) + .5f) / depth;
            float free = Smooth((corner - .55f) / .59f);
            float p = edge * 37.67f + u * length;
            float swell = free * Noise(.57f * p - 1.25f * phase);
            float fold = free * Noise(1.47f * p - 2.3f * phase + .68f * swell + 4.8f);
            float grain = free * Noise(4.12f * p - 3.05f * phase + .97f * fold + 3.5f);
            float tear = Smooth(.99f * grain + .35f * fold);
            float wave = Smooth(.56f + .43f * swell + .42f * fold);
            float axis = .089f + .16f * wave + .018f * fold;
            float cut = axis + .020f * grain + .086f * tear * tear;
            float lip = .033f + .102f * wave + .079f * tear * tear;
            float prism = .14f + .86f * Smooth(.74f * grain + .51f * fold + .21f);
            float shear = .16f * fold + .18f * swell + .058f * grain;
            float pull = .26f + .049f * swell + .04f * fold;

            // 同一褶面有透光和聚光两侧。沿边计算一次各向的光强、宽度，避免整圈等亮或等暗。
            float facet = free * Noise(1.04f * p - 1.68f * phase + .29f * fold + 13.7f);
            float focus = Smooth(.42f + .77f * facet + .33f * grain + .29f * fold);
            float flare = Smooth(.41f + .70f * facet - .61f * grain + .26f * swell);
            float shade = Smooth(.34f + .73f * facet + .52f * grain - .29f * swell);
            float shadowWidth = 1 / (.021f + .036f * shade);
            float ridgeWidth = 1 / (.014f + .027f * focus);
            float faceWidth = 1 / (1.13f * lip + .018f);
            float cyan = .14f + .86f * Smooth(.46f + .66f * fold + .46f * facet - .21f * swell);
            float rose = Smooth(.31f + .69f * grain - .72f * facet + .35f * swell);
            float rayOrigin = grain - .29f * fold + .16f * facet - .22f;

            for (int y = 0; y < Rows; y++)
            {
                int index = y * Samples + x;
                float v = .5f / depth + (y + .5f) * rowStep;
                float z = v / scale;
                if (z >= 1) { pixels[index] = 0; continue; }
                float alpha = power * (1 - Smooth((z - .51f) / .48f));
                // 对角线处两面的距离场圆滑相接，位移归零，避免相邻边上错位的文字拼在一起。
                float join = Math.Max(0, 1 - (corner - v) / (.24f * scale));
                z -= .06f * join * join;
                float d = z - cut;
                // 亮唇两侧从相反方向拉取截图，法线和切线同时偏移，进入内沿前回到原坐标。
                float q = (z - axis) * 4.8f;
                float bend = 2 * q * Beam(q) * scale * (1 - Smooth((z - .32f) / .56f)) * Smooth((corner - v) * 2.8f);
                var rgb = Refract(source, edge, u + tangent * shear * bend, Math.Abs(v + pull * bend),
                    tangent, prism * bend);

                // 用已折射的像素估算明度，浅底减少吸收。暗影只聚在背光的窄褶里，保留底图细节。
                float light = (rgb.X + 2 * rgb.Y + rgb.Z) * (1f / 1020);
                float hollow = Smooth((d + .010f) / .037f) * Beam((d - .018f - .028f * shade) * shadowWidth);
                float fog = Beam((z - axis - .074f) * 3.92f);
                rgb = Vector3.Lerp(rgb, new(174, 214, 245), (.21f + .14f * wave + .16f * flare) * fog);
                rgb = Vector3.Lerp(rgb, new(21, 53, 88), (.084f + .63f * shade) * (1 - .34f * light) * hollow);

                // 细雾沿褶面偏斜向内扩散。青、粉两束的聚光位置和强度不同，不做等距的轮廓描线。
                float ray = flare * Beam(4.6f * (rayOrigin + 3.7f * shear * d));
                float scatter = (.11f * flare + .26f * ray) * Beam((z - axis - .19f) * 4.1f);
                rgb = Vector3.Lerp(rgb, new(237, 248, 255), scatter);
                rgb = Vector3.Lerp(rgb, new(106, 225, 255), (.43f * cyan + .16f * ray) * Beam((d + .04f * facet + .03f) / .081f));
                rgb = Vector3.Lerp(rgb, new(255, 175, 220), .54f * rose * Beam((d + .63f * lip + .03f * grain) / .089f));
                if (d < .16f)
                {
                    // 乳白半透面只在局部汇成亮棱，深底仍能看到近白的峰值。
                    float face = Smooth((d + 1.5f * lip + .014f) * faceWidth) * (1 - Smooth((d + .024f) / .047f));
                    float body = (.41f + .48f * focus + .09f * tear * tear) * face;
                    float glint = (.53f + .46f * flare) * Beam((d + .24f * lip) * ridgeWidth);
                    rgb = Vector3.Lerp(rgb, new(253, 254, 255), body + (1 - body) * glint);
                }
                pixels[index] = Pixel(rgb, alpha);
            }
        }
    }

    private static Vector3 Refract(EdgeSamples? source, int edge, float u, float v, float tangent, float split)
    {
        if (source == null) return new(20, 39, 73);
        int color = source.Sample(edge, u, v);
        float red = (color >> 16) & 255;
        // 强折射处长波稍偏离主采样，截屏内容本身也会产生轻微色散。
        if (Math.Abs(split) > .04f)
        {
            int shifted = source.Sample(edge, u + tangent * .024f * split, v + .029f * split);
            red += .65f * (((shifted >> 16) & 255) - red);
        }
        return new(red, (color >> 8) & 255, color & 255);
    }
}
