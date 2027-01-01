using System.Drawing.Drawing2D;
using CineBalance.Audio;
using CineBalance.Controls;


namespace CineBalance;

internal sealed class EventListControl : Control
{
    private List<SoundEvent> _events = new();
    private long _nowTick;
    private bool _awarenessOn = true;
    private static readonly Font FontTitle = new("Microsoft YaHei UI", 9.4F, FontStyle.Bold);
    private static readonly Font FontSub = new("Microsoft YaHei UI", 8.2F, FontStyle.Regular);
    private static readonly Font FontGlyph = new("Microsoft YaHei UI", 8.6F, FontStyle.Bold);
    private static readonly Font FontRight = new("Microsoft YaHei UI", 9.4F, FontStyle.Bold);
    private static readonly Font FontEmpty = new("Microsoft YaHei UI", 9.3F, FontStyle.Regular);
    public EventListControl()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
        TabStop = false;
    }
    public void SetFrame(List<SoundEvent> events, long nowTick) { _events = events; _nowTick = nowTick; Invalidate(); }
    public void SetAwarenessState(bool on) { if (_awarenessOn != on) { _awarenessOn = on; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Theme.Card);
        var items = _events.OrderByDescending(x => x.Id).Take(3).ToList();
        if (items.Count == 0)
        {
            using var eb = new SolidBrush(Theme.TextMuted);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            string emptyText = _awarenessOn
                ? "开始监听后，识别事件会显示在这里"
                : "声场态势已关闭\n用上方“声场态势”开关单独开启";
            g.DrawString(emptyText, FontEmpty, eb, ClientRectangle, sf);
            return;
        }
        int rowH = 39, gap = 5, y = 2;
        foreach (var ev in items)
        {
            var col = ev.Label == "gunshot" ? RadarRenderer.GunColor : RadarRenderer.FootColor;
            using var path = Theme.RoundedRect(new RectangleF(0, y, Width - 1, rowH), 9);
            using var fill = new SolidBrush(Color.FromArgb(13, 22, 37));
            g.FillPath(fill, path);
            using var circle = new SolidBrush(Color.FromArgb(34, col));
            g.FillEllipse(circle, 8, y + 7, 25, 25);
            using var glyphBrush = new SolidBrush(col);
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(ev.IconGlyph, FontGlyph, glyphBrush, new RectangleF(8, y + 7, 25, 25), center);
            using var title = new SolidBrush(Theme.TextPrimary);
            using var sub = new SolidBrush(Theme.TextSecondary);
            long ageMs = Math.Max(0, _nowTick - ev.CreatedTick);
            string time = DateTime.Now.AddMilliseconds(-ageMs).ToString("HH:mm:ss");
            string state = ev.Active ? "识别中" : $"置信度 {Math.Round(ev.Confidence * 100):0}%";
            g.DrawString($"{ev.TypeName} · {ev.SideText} {ev.LateralPercent}%", FontTitle, title, 43, y + 4);
            g.DrawString($"{state}  ·  {time}", FontSub, sub, 44, y + 20);
            using var rb = new SolidBrush(col);
            using var far = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
            g.DrawString($"{ev.ShortSide}{ev.LateralPercent}%", FontRight, rb, new RectangleF(Width - 98, y + 4, 84, rowH - 8), far);
            y += rowH + gap;
        }
    }
}
