using System.Drawing.Drawing2D;
using CineBalance.Audio;
using CineBalance.Controls;


namespace CineBalance;

internal sealed class RadarPreviewControl : Control
{
    private List<SoundEvent> _events = new();
    private long _nowTick;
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
    protected override void OnPaint(PaintEventArgs e)
    {
        using var bmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
        using (var bg = Graphics.FromImage(bmp)) bg.Clear(Theme.Card);
        using (var g = Graphics.FromImage(bmp))
        {
            RadarRenderer.Draw(g, new RectangleF(0, 0, Width, Height), _events, _nowTick, 1f, false, false);
            e.Graphics.DrawImageUnscaled(bmp, 0, 0);
        }
    }
}
