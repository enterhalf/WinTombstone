using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace WinTombstone;

// 截图由覆盖窗持有，弱引用只用于识别同一张预览。构造后采样不再访问 GDI+。
internal sealed class EdgeSamples
{
    private const int MaxAlong = 768, MaxAcross = 72;
    private readonly WeakReference<Bitmap> _image;
    private readonly Rectangle _client, _frame;
    private readonly int _depth;
    private readonly Band[] _bands = new Band[4];

    internal EdgeSamples(Bitmap image, Rectangle client, Rectangle frame, int depth)
    {
        _image = new(image);
        _client = client;
        _frame = frame;
        _depth = depth;

        frame = Rectangle.Intersect(client, frame);
        if (frame.Width <= 0 || frame.Height <= 0) throw new ArgumentOutOfRangeException(nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        var size = image.Size;
        var format = image.PixelFormat == PixelFormat.Format32bppRgb
            ? PixelFormat.Format32bppRgb : PixelFormat.Format32bppArgb;
        for (int edge = 0; edge < 4; edge++)
        {
            bool vertical = (edge & 1) != 0;
            var x = new Axis(size.Width, client.Width, frame.Left - client.Left, frame.Width,
                edge is 1 or 2, vertical ? depth : null);
            var y = new Axis(size.Height, client.Height, frame.Top - client.Top, frame.Height,
                edge is 2 or 3, vertical ? null : depth);
            _bands[edge] = new(x, y, ReadBand(image, format, x, y));
        }
    }

    internal bool Matches(Bitmap image, Rectangle client, Rectangle frame, int depth) =>
        _client == client && _frame == frame && _depth == depth &&
        _image.TryGetTarget(out var source) && ReferenceEquals(source, image);

    // 上、右、下、左顺时针；u = 0..1 走完整条边，v = 0..1.5 从外沿向内走 v × depth 像素。
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Sample(int edge, float u, float v)
    {
        ref readonly var band = ref _bands[edge];
        if ((edge & 1) != 0) (u, v) = (v, u);
        float x = band.X.Map(u), y = band.Y.Map(v);
        int ix = float.ConvertToIntegerNative<int>(x), iy = float.ConvertToIntegerNative<int>(y);
        int pitch = band.X.Count + 1, i = iy * pitch + ix;
        var p = band.Pixels;
        return Interpolate(p[i], p[i + 1], p[i + pitch], p[i + pitch + 1], x - ix, y - iy);
    }

    // 四个字节并行插值，最后只舍入一次，丢弃截图中不可靠的 alpha，返回 0x00RRGGBB。
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Unpack(int pixel)
    {
        var bytes = Vector128.CreateScalar(pixel).AsByte();
        var channels = Vector128.WidenLower(Vector128.WidenLower(bytes));
        return Vector128.ConvertToSingle(channels.AsInt32());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Interpolate(int tl, int tr, int bl, int br, float x, float y)
    {
        var a = Unpack(tl);
        var b = Unpack(bl);
        var top = a + (Unpack(tr) - a) * x;
        var bottom = b + (Unpack(br) - b) * x;
        var rgb = top + (bottom - top) * y;
        var values = Vector128.ConvertToInt32Native(rgb + Vector128.Create(.5f));
        var words = Vector128.Narrow(values, values);
        return Vector128.Narrow(words, words).AsInt32().ToScalar() & 0xffffff;
    }

    private readonly record struct Band(Axis X, Axis Y, int[] Pixels);

    private readonly struct Axis
    {
        internal readonly int First, Length, Count;
        private readonly float _origin, _rate, _min, _max;
        private readonly double _offset, _step;

        // 在完整客户区内按像素中心映射，最大化裁剪不改变缩放比例。切向取整条边，
        // 法向只取 1.5 倍深度；保留两侧的相邻原像素，缩略图无需先放大再采样。
        internal Axis(int pixels, int client, int offset, int length, bool reverse, int? depth)
        {
            double scale = (double)pixels / client;
            double start = (offset + (reverse ? length - .5 : .5)) * scale - .5;
            double direction = reverse ? -scale : scale;
            double extent = depth.HasValue ? Math.Min(length - 1, depth.Value * 1.5) : length - 1;
            double end = start + direction * extent;
            double low = Math.Clamp(Math.Min(start, end), 0, pixels - 1);
            double high = Math.Clamp(Math.Max(start, end), 0, pixels - 1);
            First = (int)Math.Floor(low);
            Length = (int)Math.Ceiling(high) - First + 1;
            Count = Math.Min(Length, depth.HasValue ? MaxAcross : MaxAlong);

            // 缩采时两端精确对齐可见像素中心，不把边框外的相邻像素当成端点。
            _offset = Length == Count ? 0 : low - First;
            _step = Length == Count ? 1 : (high - low) / (Count - 1);
            _origin = (float)((start - First - _offset) / _step);
            _rate = (float)(direction * (depth ?? length - 1) / _step);
            _min = Length == Count ? (float)(low - First) : 0;
            _max = Length == Count ? (float)(high - First) : Count - 1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal float Map(float t) => float.ClampNative(_origin + _rate * t, _min, _max);

        // 返回相对 LockBits 区域的原图下标和相邻像素权重。
        internal (int Index, float Weight) Source(int i)
        {
            if (Length == Count) return (i, 0);
            double position = Math.Min(_offset + i * _step, Length - 1);
            return ((int)position, (float)(position - (int)position));
        }
    }

    private static int[] ReadBand(Bitmap image, PixelFormat format, Axis x, Axis y)
    {
        // 末行、末列各复制一次，双线性插值无需在热路径判断邻点越界（含 1×1）。
        int pitch = x.Count + 1;
        var pixels = GC.AllocateUninitializedArray<int>(pitch * (y.Count + 1));
        Span<(int Index, float Weight)> columns = stackalloc (int, float)[x.Count];
        for (int i = 0; i < x.Count; i++) columns[i] = x.Source(i);
        var data = image.LockBits(new(x.First, y.First, x.Length, y.Length), ImageLockMode.ReadOnly, format);
        try
        {
            for (int j = 0; j < y.Count; j++)
            {
                var (row, weight) = y.Source(j);
                nint line = data.Scan0 + (nint)row * data.Stride;
                int dest = j * pitch;
                // 缩略图通常可按行原样复制；清晰大图只读缩采需要的相邻像素。
                if (x.Length == x.Count && weight == 0)
                    Marshal.Copy(line, pixels, dest, x.Count);
                else
                {
                    for (int i = 0; i < x.Count; i++)
                    {
                        var (column, fraction) = columns[i];
                        nint src = line + column * 4;
                        nint below = src + data.Stride;
                        int a = Marshal.ReadInt32(src);
                        int b = fraction == 0 ? a : Marshal.ReadInt32(src, 4);
                        int c = weight == 0 ? a : Marshal.ReadInt32(below);
                        int d = weight == 0 ? b : fraction == 0 ? c : Marshal.ReadInt32(below, 4);
                        pixels[dest + i] = Interpolate(a, b, c, d, fraction, weight);
                    }
                }
                pixels[dest + x.Count] = pixels[dest + x.Count - 1];
            }
            Array.Copy(pixels, (y.Count - 1) * pitch, pixels, y.Count * pitch, pitch);
        }
        finally { image.UnlockBits(data); }
        return pixels;
    }
}
