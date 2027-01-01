using System.Drawing.Drawing2D;
using CineBalance.Audio;
using CineBalance.Controls;


namespace CineBalance;

internal sealed class RadarPreviewControl : Control
{
    private List<SoundEvent> _events = new();
    private long _nowTick;
    private bool _awarenessOn = true;
    public RadarPreviewControl()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
        TabStop = false;
    }
    public void SetFrame(List<SoundEvent> events, long nowTick)
    {
        _events = events; _nowTick = nowTick; Invalidate();
    }
    public void SetAwarenessState(bool on)
    {
        if (_awarenessOn != on) { _awarenessOn = on; Invalidate(); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        using var bmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
        using (var bg = Graphics.FromImage(bmp)) bg.Clear(Theme.Card);
        using (var g = Graphics.FromImage(bmp))
        {
            if (_awarenessOn)
            {
                RadarRenderer.Draw(g, new RectangleF(0, 0, Width, Height), _events, _nowTick, 1f, false, false);
            }
            else
            {
                RadarRenderer.Draw(g, new RectangleF(0, 0, Width, Height), new List<SoundEvent>(), _nowTick, 0.35f, false, false);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var veil = new SolidBrush(Color.FromArgb(150, Theme.Card));
                g.FillRectangle(veil, 0, 0, Width, Height);
                using var font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
                using var text = new SolidBrush(Theme.TextSecondary);
                using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("声场态势已关闭\n用上方开关单独开启", font, text, new RectangleF(0, 0, Width, Height), format);
            }
            e.Graphics.DrawImageUnscaled(bmp, 0, 0);
        }
    }
}
