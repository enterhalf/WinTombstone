using System.Drawing.Drawing2D;

namespace WinTombstone;

public partial class OverlayForm
{
    private readonly record struct Badges(Rectangle Top, Rectangle Identity, Rectangle Toggle);
    private (Rectangle Frame, int Dpi, string Name, string Language) _badgeKey;
    private Badges _badges;
    private const TextFormatFlags LabelFlags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    // 绘制和鼠标命中共享布局。开关两种文案取较宽者，切换状态时不会挪动热区。
    private Badges LayoutBadges()
    {
        var frame = Frame;
        var key = (frame, DeviceDpi, Text, Localization.CurrentLanguage);
        if (_badgeKey == key) return _badges;
        _badgeKey = key;
        int Px(int value) => LogicalToDeviceUnits(value);
        int Measure(string value) => TextRenderer.MeasureText(value, _statusFont, new Size(int.MaxValue, int.MaxValue),
            LabelFlags & ~TextFormatFlags.EndEllipsis).Width;
        bool compact = frame.Width < Px(240) || frame.Height < Px(125);
        int margin = Px(compact ? 6 : 16), height = Px(compact ? 32 : 38);
        var area = Rectangle.Inflate(frame, -margin, -margin);
        if (area.Width < height || area.Height < height) return _badges = default;

        int nameWidth = Math.Min(Px(260), Px(52) + Measure(Text));
        int toggleWidth = Px(52) + Math.Max(Measure(Localization.Get("AutoOn")), Measure(Localization.Get("AutoOff")));
        // 窄窗口先省略开关文字，为应用名留空间；再退化为图标和雪花。
        if (area.Width < toggleWidth + Math.Min(nameWidth, Px(106))) toggleWidth = height;
        var toggle = new Rectangle(area.Right - toggleWidth, area.Bottom - height, toggleWidth, height);
        int Fit(int available) => available < height ? 0 : available < Px(72) ? height : Math.Min(nameWidth, available);
        int width = Fit(area.Width - toggleWidth);
        var identity = width == 0 ? Rectangle.Empty : new Rectangle(toggle.Left - width, toggle.Top, width, height);
        var top = Rectangle.Empty;
        if (_blurred)
        {
            int space = area.Height >= 2 * height + Px(4) ? area.Width : area.Width - toggleWidth - width - Px(4);
            int topWidth = Fit(space);
            if (topWidth > 0) top = new(area.Left, area.Top, topWidth, height);
        }
        return _badges = new(top, identity, toggle);
    }

    internal Rectangle ToggleBounds => LayoutBadges().Toggle;
    internal Rectangle IdentityBounds => LayoutBadges().Identity;
    internal Rectangle TopIdentityBounds => LayoutBadges().Top;

    private void PaintBadges(Graphics g)
    {
        var (top, identity, toggle) = LayoutBadges();
        if (toggle.IsEmpty) return;
        int Px(int value) => LogicalToDeviceUnits(value);
        int h = toggle.Height;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var fill = new SolidBrush(Color.FromArgb(238, 15, 34, 55));
        using var edge = new Pen(Color.FromArgb(72, 165, 215, 255));
        var radius = new Size(h / 2, h / 2);
        void Plate(Rectangle rect)
        {
            rect.Width--;
            rect.Height--;
            g.FillRoundedRectangle(fill, rect, radius);
            g.DrawRoundedRectangle(edge, rect, radius);
        }
        void Identity(Rectangle rect)
        {
            int iconSize = Px(20);
            int pad = (h - iconSize) / 2;
            g.DrawIcon(_appIcon ?? SystemIcons.Application, new Rectangle(rect.Left + pad, rect.Top + pad, iconSize, iconSize));
            if (rect.Width == h) return;
            var label = Rectangle.FromLTRB(rect.Left + pad + iconSize + Px(8), rect.Top, rect.Right - Px(12), rect.Bottom);
            TextRenderer.DrawText(g, Text, _statusFont, label, Color.White, LabelFlags);
        }

        if (!top.IsEmpty)
        {
            Plate(top);
            Identity(top);
        }
        Plate(identity.IsEmpty ? toggle : Rectangle.Union(identity, toggle));
        if (!identity.IsEmpty)
        {
            Identity(identity);
            g.DrawLine(edge, toggle.Left, toggle.Top + Px(9), toggle.Left, toggle.Bottom - Px(9));
        }
        if (toggle.Width > h)
        {
            string text = Localization.Get(_targetApp.AutoFreeze ? "AutoOn" : "AutoOff");
            var label = Rectangle.FromLTRB(toggle.Left + Px(8), toggle.Top, toggle.Right - h, toggle.Bottom);
            TextRenderer.DrawText(g, text, _statusFont, label, Color.AliceBlue, LabelFlags | TextFormatFlags.HorizontalCenter);
        }
        using var pen = new Pen(_targetApp.AutoFreeze ? Color.DeepSkyBlue : Color.LightCyan, 1.4f * DeviceDpi / 96f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        Snowflake.Draw(g, pen, toggle.Right - h / 2f, toggle.Top + h / 2f, Px(10));
    }
}
