using System.Drawing.Drawing2D;
using System.Globalization;

namespace WinTombstone;

public partial class OverlayForm
{
    private readonly record struct Badges(Rectangle Top, Rectangle Identity, Rectangle Toggle, string Label);
    private (Rectangle Frame, int Dpi, string Name, string Language) _badgeKey;
    private Badges _badges;
    private const TextFormatFlags LabelFlags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    // 绘制和鼠标命中共享布局。开关两种文案取较宽者，切换状态时不会挪动热区。
    private Badges LayoutBadges()
    {
        var frame = Frame;
        var key = (frame, DeviceDpi, _appName, Localization.CurrentLanguage);
        if (_badgeKey == key) return _badges;
        _badgeKey = key;
        int Px(int value) => LogicalToDeviceUnits(value);
        bool small = frame.Width < Px(112) || frame.Height < Px(82);
        bool compact = frame.Width < Px(240) || frame.Height < Px(125);
        int margin = Px(small ? 3 : compact ? 6 : 16);
        var area = Rectangle.Inflate(frame, -margin, -margin);
        int height = Math.Min(Px(small ? 24 : compact ? 32 : 38), Math.Min(area.Width, area.Height));
        if (height < Px(22)) return _badges = default;

        // 图标或雪花占一格，文字另一侧留四分之一格，与绘制时的边距一致。
        int WithLabel(string value) => height + height / 4 + Px(2) + TextRenderer.MeasureText(value, _statusFont,
            new Size(int.MaxValue, int.MaxValue), LabelFlags & ~TextFormatFlags.EndEllipsis).Width;
        string label = _appName;
        int nameWidth = Math.Min(Px(260), WithLabel(label));
        string first = StringInfo.GetNextTextElement(label);
        int minName = Math.Min(nameWidth, WithLabel(first + "..."));
        if (area.Width < minName)
        {
            // 整行都放不下省略号时，至少显示首个完整字符；再窄才仅保留图标。
            label = first;
            nameWidth = WithLabel(label);
            if (nameWidth > area.Width) nameWidth = height;
            minName = nameWidth;
        }

        // 矮窗不能上下分行时，两角平分文字空间。先收起开关文案，再截断应用名。
        int gap = Px(small ? 2 : 4);
        bool twoRows = area.Height >= 2 * height + gap;
        bool split = _blurred && !twoRows && area.Width >= 2 * minName + gap;
        int copies = split ? 2 : 1;
        int available = area.Width - (split ? gap : 0);
        int fullToggle = Math.Max(WithLabel(Localization.Get("AutoOn")), WithLabel(Localization.Get("AutoOff")));
        int toggleWidth = available >= copies * nameWidth + fullToggle ? fullToggle
            : available >= copies * minName + height ? height : 0;
        int width = Math.Min(nameWidth, (available - toggleWidth) / copies);
        var identity = new Rectangle(area.Right - toggleWidth - width, area.Bottom - height, width, height);
        var top = Rectangle.Empty;
        if (_blurred && (twoRows || split))
            top = new(area.Left, area.Top, split ? width : Math.Min(nameWidth, area.Width), height);

        var toggle = Rectangle.Empty;
        if (toggleWidth > 0) toggle = new(identity.Right, identity.Top, toggleWidth, height);
        // 极窄窗把雪花独立放到右下角标上方；连一格都放不下时不能留下隐形热区。
        else if (twoRows && (top.IsEmpty || identity.Top - top.Bottom >= height + 2 * gap))
            toggle = new(area.Right - height, identity.Top - gap - height, height, height);
        return _badges = new(top, identity, toggle, label);
    }

    internal Rectangle ToggleBounds => LayoutBadges().Toggle;
    internal Rectangle IdentityBounds => LayoutBadges().Identity;
    internal Rectangle TopIdentityBounds => LayoutBadges().Top;

    private void PaintBadges(Graphics g)
    {
        var (top, identity, toggle, name) = LayoutBadges();
        if (identity.IsEmpty) return;
        int Px(int value) => LogicalToDeviceUnits(value);
        int h = identity.Height;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var fill = new SolidBrush(Color.FromArgb(238, 15, 34, 55));
        using var iconTile = new SolidBrush(Color.FromArgb(105, 202, 229, 255));
        using var edge = new Pen(Color.FromArgb(72, 165, 215, 255));
        var radius = new Size((h - 1) / 2, (h - 1) / 2);
        void Plate(Rectangle rect)
        {
            rect.Width--;
            rect.Height--;
            g.FillRoundedRectangle(fill, rect, radius);
            g.DrawRoundedRectangle(edge, rect, radius);
        }
        void Identity(Rectangle rect)
        {
            int iconSize = Math.Min(Px(20), h - Px(8));
            int pad = (h - iconSize) / 2;
            var icon = new Rectangle(rect.Left + pad, rect.Top + pad, iconSize, iconSize);
            // 给透明底的深色、浅色图标都留出对比度，不依赖截图或边缘动效的明暗。
            g.FillRoundedRectangle(iconTile, Rectangle.Inflate(icon, Px(2), Px(2)), new Size(Px(5), Px(5)));
            g.DrawIcon(_appIcon ?? SystemIcons.Application, icon);
            if (rect.Width == h) return;
            var label = Rectangle.FromLTRB(rect.Left + h, rect.Top, rect.Right - h / 4, rect.Bottom);
            TextRenderer.DrawText(g, name, _statusFont, label, Color.White, LabelFlags);
        }

        if (!top.IsEmpty)
        {
            Plate(top);
            Identity(top);
        }
        bool joined = !toggle.IsEmpty && toggle.Left == identity.Right;
        Plate(joined ? Rectangle.Union(identity, toggle) : identity);
        Identity(identity);
        if (toggle.IsEmpty) return;
        if (joined) g.DrawLine(edge, toggle.Left, toggle.Top + h / 4, toggle.Left, toggle.Bottom - h / 4);
        else Plate(toggle);
        if (toggle.Width > h)
        {
            string text = Localization.Get(_targetApp.AutoFreeze ? "AutoOn" : "AutoOff");
            var label = Rectangle.FromLTRB(toggle.Left + h / 4, toggle.Top, toggle.Right - h, toggle.Bottom);
            TextRenderer.DrawText(g, text, _statusFont, label, Color.AliceBlue, LabelFlags | TextFormatFlags.HorizontalCenter);
        }
        using var pen = new Pen(_targetApp.AutoFreeze ? Color.DeepSkyBlue : Color.LightCyan, 1.4f * DeviceDpi / 96f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
        Snowflake.Draw(g, pen, toggle.Right - h / 2f, toggle.Top + h / 2f, Math.Min(Px(10), h / 3f));
    }
}
