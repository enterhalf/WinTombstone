namespace WinTombstone;

internal static class Snowflake
{
    public static void Draw(Graphics g, Pen pen, float cx, float cy, float radius)
    {
        const int arms = 6;
        float branchAngle = (float)(Math.PI / 4);
        float branchStart = 0.45f;
        float branchEnd = 0.75f;
        float branchLen = radius * 0.38f;

        for (int i = 0; i < arms; i++)
        {
            float angle = (float)(i * Math.PI * 2 / arms - Math.PI / 2);
            float dx = (float)Math.Cos(angle);
            float dy = (float)Math.Sin(angle);

            float ex = cx + dx * radius;
            float ey = cy + dy * radius;
            g.DrawLine(pen, cx, cy, ex, ey);

            for (int s = -1; s <= 1; s += 2)
            {
                float bAngle = angle + branchAngle * s;
                float bdx = (float)Math.Cos(bAngle);
                float bdy = (float)Math.Sin(bAngle);

                float bx1 = cx + dx * radius * branchStart;
                float by1 = cy + dy * radius * branchStart;
                g.DrawLine(pen, bx1, by1, bx1 + bdx * branchLen, by1 + bdy * branchLen);

                float bx2 = cx + dx * radius * branchEnd;
                float by2 = cy + dy * radius * branchEnd;
                g.DrawLine(pen, bx2, by2, bx2 + bdx * branchLen * 0.7f, by2 + bdy * branchLen * 0.7f);
            }
        }
    }
}
