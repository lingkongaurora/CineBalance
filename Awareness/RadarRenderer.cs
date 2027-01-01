using System.Drawing.Drawing2D;
using System.Drawing.Text;
using CineBalance.Audio;


namespace CineBalance.Controls;

/// <summary>透视半球声场可视化。左右由真实双声道 ILD 计算；圆心→外沿只示意响度/显著度，不代表前后距离。</summary>
internal static class RadarRenderer
{
    public const double MarkerLifetimeMs = 2800;
    public static readonly Color FootColor = Color.FromArgb(79, 209, 197);
    public static readonly Color GunColor = Color.FromArgb(251, 113, 133);
    private static readonly Font FontCardTitle = new("Microsoft YaHei UI", 10.5F, FontStyle.Bold);
    private static readonly Font FontCardSmall = new("Microsoft YaHei UI", 8.2F, FontStyle.Regular);
    private static readonly Font FontCardTiny = new("Microsoft YaHei UI", 7.5F, FontStyle.Regular);
    private static readonly Font FontMarker = new("Microsoft YaHei UI", 8.4F, FontStyle.Bold);
    private static readonly Font FontBig = new("Microsoft YaHei UI", 11F, FontStyle.Bold);
    private static readonly StringFormat SfCenter = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
    private static readonly StringFormat SfNear = new() { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
    private static readonly StringFormat SfFar = new() { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };

    public static void Draw(Graphics g, RectangleF rect, IReadOnlyList<SoundEvent> events, long nowTick, float opacity, bool card, bool listening)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (!card)
        {
            g.Clear(Theme.Card);
        }
        else
        {
            g.Clear(Color.FromArgb(0, 0, 0, 0));
            float a = Math.Clamp(opacity, 0f, 1f);
            using var path = Theme.RoundedRect(new RectangleF(1.5f, 1.5f, rect.Width - 3f, rect.Height - 3f), 26f);
            using var fill = new SolidBrush(Color.FromArgb((int)(78 * a), 7, 14, 27));
            g.FillPath(fill, path);
            using var outline = new Pen(Color.FromArgb((int)(118 * a), 76, 222, 226), 1.3f);
            g.DrawPath(outline, path);
            // top inner sheen
            using var sheen = new LinearGradientBrush(new RectangleF(0, 0, rect.Width, 120), Color.FromArgb((int)(32 * a), 90, 230, 235), Color.FromArgb(0, 90, 230, 235), LinearGradientMode.Vertical);
            using var clip = Theme.RoundedRect(new RectangleF(1.5f, 1.5f, rect.Width - 3f, rect.Height - 3f), 26f);
            var oldClip = g.Clip; g.SetClip(clip); g.FillRectangle(sheen, 0, 0, rect.Width, 120); g.Clip = oldClip;
        }

        float W = rect.Width, H = rect.Height;
        float scale = Math.Clamp(Math.Min(W, H) / 400f, 0.72f, 1.35f);
        // 独立覆盖层是近方形卡片；主界面第三列的预览更宽更矮，用独立的半径公式，避免雷达缩成一小团。
        float R = card ? Math.Min(W * 0.335f, (H - 66f) * 0.43f) : Math.Min(W * 0.38f, (H - 16f) * 0.48f);
        float cx = rect.Left + W / 2f;
        float cy = rect.Top + H * 0.555f + (card ? 6f : 2f);
        float ry = R * 0.40f;
        float alphaBase = Math.Clamp(opacity, 0.2f, 1f);
        int A(float v) => Math.Clamp((int)(v * alphaBase), 0, 255);

        if (card)
        {
            using var dot = new SolidBrush(Color.FromArgb(A(255), listening ? 52 : 148, listening ? 211 : 163, listening ? 153 : 184));
            g.FillEllipse(dot, rect.Left + 22 * scale, rect.Top + 19 * scale, 8 * scale, 8 * scale);
            using var title = new SolidBrush(Color.FromArgb(A(248), 241, 245, 249));
            g.DrawString("FPS 态势感知", FontCardTitle, title, new RectangleF(rect.Left + 36 * scale, rect.Top + 10 * scale, 170 * scale, 28 * scale), SfNear);
            string stateText = listening ? "LIVE · 实时声场" : "待机 · 等待声音";
            Color stateColor = listening ? Color.FromArgb(A(235), 94, 234, 212) : Color.FromArgb(A(215), 148, 163, 184);
            using var st = new SolidBrush(stateColor);
            g.DrawString(stateText, FontCardSmall, st, new RectangleF(rect.Right - 170 * scale, rect.Top + 12 * scale, 148 * scale, 24 * scale), SfFar);
        }

        // Ambient radar dish glow
        using (var glowPath = new GraphicsPath())
        {
            glowPath.AddEllipse(cx - R, cy - ry, 2 * R, 2 * ry);
            using var glow = new PathGradientBrush(glowPath)
            {
                CenterColor = Color.FromArgb(A(65), 34, 211, 238),
                SurroundColors = new[] { Color.FromArgb(0, 34, 211, 238) }
            };
            g.FillPath(glow, glowPath);
        }

        // Ground grid rings
        for (int i = 4; i >= 1; i--)
        {
            float k = i * 0.25f;
            using var pen = new Pen(Color.FromArgb(A(i == 4 ? 135 : 78), 82, 215, 235), (i == 4 ? 1.35f : 1f) * scale);
            g.DrawEllipse(pen, cx - R * k, cy - ry * k, 2 * R * k, 2 * ry * k);
        }
        // Radial spokes on the ground plane
        using (var spoke = new Pen(Color.FromArgb(A(54), 88, 196, 222), 1f * scale))
        {
            for (int deg = 0; deg < 360; deg += 30)
            {
                double a = deg * Math.PI / 180;
                g.DrawLine(spoke, cx, cy, cx + R * MathF.Cos((float)a), cy + ry * MathF.Sin((float)a));
            }
        }
        // 3D dome arcs above the plane
        using (var domeOuter = new Pen(Color.FromArgb(A(126), 102, 228, 244), 1.7f * scale))
        using (var domeInner = new Pen(Color.FromArgb(A(72), 102, 214, 236), 1.1f * scale))
        {
            g.DrawArc(domeOuter, cx - R, cy - R, 2 * R, 2 * R, 200, 140);
            g.DrawArc(domeInner, cx - R * 0.72f, cy - R * 0.72f, 2 * R * 0.72f, 2 * R * 0.72f, 200, 140);
            g.DrawArc(domeInner, cx - R * 0.44f, cy - R * 0.44f, 2 * R * 0.44f, 2 * R * 0.44f, 200, 140);
        }
        // Slowly rotating sweep wedge
        float sweepDeg = (float)((nowTick % 10000) / 10000.0 * 360.0);
        using (var wedge = new GraphicsPath())
        {
            wedge.AddEllipse(cx - R * 0.92f, cy - ry * 0.92f, 2 * R * 0.92f, 2 * ry * 0.92f);
            using var sweepBrush = new PathGradientBrush(wedge)
            {
                CenterColor = Color.FromArgb(A(78), 78, 232, 218),
                SurroundColors = new[] { Color.FromArgb(A(20), 78, 232, 218) }
            };
            g.FillPath(sweepBrush, wedge);
        }
        float sa = (float)(sweepDeg * Math.PI / 180);
        using (var sweepPen = new Pen(Color.FromArgb(A(150), 112, 244, 230), 1.6f * scale))
            g.DrawLine(sweepPen, cx, cy, cx + R * MathF.Cos(sa), cy + ry * MathF.Sin(sa));
        // Center speaker / listener
        using (var coreGlow = new SolidBrush(Color.FromArgb(A(110), 79, 209, 197)))
            g.FillEllipse(coreGlow, cx - 10 * scale, cy - 10 * scale, 20 * scale, 20 * scale);
        using (var core = new SolidBrush(Color.FromArgb(A(255), 167, 243, 208)))
            g.FillEllipse(core, cx - 4.5f * scale, cy - 4.5f * scale, 9 * scale, 9 * scale);
        using (var centerDot = new SolidBrush(Color.FromArgb(A(255), 236, 255, 252)))
            g.FillEllipse(centerDot, cx - 1.8f * scale, cy - 1.8f * scale, 3.6f * scale, 3.6f * scale);

        // Event markers (newest on top)
        int shown = 0;
        foreach (var ev in events.OrderBy(e => e.CreatedTick).ThenBy(e => e.Id))
        {
            double ageMs = nowTick - ev.CreatedTick;
            if (ageMs < 0 || ageMs > MarkerLifetimeMs) continue;
            double age = ageMs / 1000.0;
            float fadeIn = (float)Math.Clamp(age / 0.12, 0, 1);
            float fadeOut = age > 1.9 ? (float)Math.Clamp((MarkerLifetimeMs / 1000.0 - age) / 0.9, 0, 1) : 1f;
            float evAlpha = fadeIn * fadeOut * alphaBase;
            if (evAlpha <= 0.01f) continue;
            Color col = ev.Label == "gunshot" ? GunColor : FootColor;
            float p = (float)Math.Clamp(ev.Pan, -1, 1);
            float ang = p * MathF.PI / 2f;
            float strength = (float)Math.Clamp((ev.PeakDb + 52.0) / 44.0, 0, 1);
            float rad = 0.88f - 0.28f * strength;
            float gx = cx + MathF.Sin(ang) * R * rad;
            float gy = cy - MathF.Cos(ang) * ry * rad;
            float bob = MathF.Sin((float)age * 5.2f + ev.Id) * 2.2f * scale;
            float lift = (24f + 14f * strength) * scale + bob;
            float ox = gx, oy = gy - lift;

            // fading concentric pulse
            float pulse = (float)((age * 0.8 + ev.Id * 0.23) % 1.0);
            using (var pulsePen = new Pen(Color.FromArgb((int)(Math.Clamp((1 - pulse) * 110 * fadeOut, 0, 255)), col), 1.3f * scale))
                g.DrawEllipse(pulsePen, gx - pulse * 26 * scale, gy - pulse * 10 * scale, pulse * 52 * scale, pulse * 20 * scale);
            // vertical beam from ground grid to floating orb
            using (var beam = new LinearGradientBrush(new PointF(ox, gy - 2), new PointF(ox, oy), Color.FromArgb((int)(150 * fadeOut), col), Color.FromArgb(0, col)))
                g.DrawLine(new Pen(beam, 1.5f * scale), ox, gy, ox, oy);
            // glow + orb
            using (var orbGlow = new SolidBrush(Color.FromArgb((int)(80 * evAlpha), col)))
                g.FillEllipse(orbGlow, ox - 17 * scale, oy - 17 * scale, 34 * scale, 34 * scale);
            using (var orb = new SolidBrush(Color.FromArgb((int)(255 * evAlpha), col)))
                g.FillEllipse(orb, ox - 7.5f * scale, oy - 7.5f * scale, 15 * scale, 15 * scale);
            using (var orbCore = new SolidBrush(Color.FromArgb((int)(245 * evAlpha), 255, 255, 255)))
                g.FillEllipse(orbCore, ox - 2.6f * scale, oy - 2.6f * scale, 5.2f * scale, 5.2f * scale);
            using (var confPen = new Pen(Color.FromArgb((int)(230 * evAlpha), col), 1.8f * scale))
                g.DrawArc(confPen, ox - 12 * scale, oy - 12 * scale, 24 * scale, 24 * scale, -90, (float)(360 * Math.Clamp(ev.Confidence, 0, 1)));
            // label pill, alternate above/below to reduce collisions
            string label = $"{ev.TypeName} · {ev.ShortSide} {ev.LateralPercent}%";
            var textSize = g.MeasureString(label, FontMarker);
            float pw = textSize.Width + 16 * scale, ph = 22 * scale;
            float px = Math.Clamp(ox - pw / 2, rect.Left + 12, rect.Right - pw - 12);
            float preferredY = shown % 2 == 0 ? oy - 31 * scale : oy + 18 * scale;
            float py = Math.Clamp(preferredY, rect.Top + (card ? 46 : 6) * scale, rect.Bottom - (card ? 38 : 6) * scale - ph);
            using (var pillPath = Theme.RoundedRect(new RectangleF(px, py, pw, ph), ph / 2f))
            using (var pillFill = new SolidBrush(Color.FromArgb((int)(185 * evAlpha), 7, 14, 26)))
            using (var pillBorder = new Pen(Color.FromArgb((int)(150 * evAlpha), col), 1f))
            {
                g.FillPath(pillFill, pillPath); g.DrawPath(pillBorder, pillPath);
            }
            using var tb = new SolidBrush(Color.FromArgb((int)(250 * evAlpha), 241, 245, 249));
            g.DrawString(label, FontMarker, tb, new RectangleF(px, py, pw, ph), SfCenter);
            shown++;
        }

        // Legend and honest limitation label
        if (card)
        {
            using var s1 = new SolidBrush(Color.FromArgb(A(220), 148, 163, 184));
            using var s2 = new SolidBrush(Color.FromArgb(A(170), 104, 121, 145));
            float footY = rect.Bottom - 38 * scale;
            using var dotF = new SolidBrush(Color.FromArgb(A(235), FootColor));
            using var dotG = new SolidBrush(Color.FromArgb(A(235), GunColor));
            g.FillEllipse(dotF, rect.Left + 22 * scale, footY + 4 * scale, 7 * scale, 7 * scale);
            g.DrawString("脚步", FontCardTiny, s1, rect.Left + 33 * scale, footY - 1 * scale);
            g.FillEllipse(dotG, rect.Left + 72 * scale, footY + 4 * scale, 7 * scale, 7 * scale);
            g.DrawString("枪声", FontCardTiny, s1, rect.Left + 83 * scale, footY - 1 * scale);
            g.DrawString("仅左右定位 · 前后/高度不由双声道推断", FontCardTiny, s2, new RectangleF(rect.Left + 120 * scale, footY - 2 * scale, rect.Width - 142 * scale, 24 * scale), SfFar);
        }
    }
}
