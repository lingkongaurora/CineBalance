using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CineBalance.Controls;

/// <summary>横向音频电平表（0..1），带快起慢落平滑。</summary>
public sealed class LevelMeter : Control
{
    private double _display;

    public LevelMeter()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
        Height = 10;
        TabStop = false;
        AccessibleRole = AccessibleRole.Indicator;
    }

    /// <summary>输入 0..1 的目标电平；内部做平滑处理。</summary>
    public void SetLevel(double target)
    {
        if (double.IsNaN(target) || target < 0) target = 0;
        if (target > 1) target = 1;
        double factor = target > _display ? 0.55 : 0.14;
        _display += (target - _display) * factor;
        if (Math.Abs(target - _display) < 0.0015) _display = target;
        Invalidate();
    }

    public void Reset()
    {
        if (_display == 0) return;
        _display = 0;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        if (Width < 16 || Height < 4) return;

        var track = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Theme.RoundedRect(track, track.Height / 2f);
        using (var tb = new SolidBrush(Theme.Track)) g.FillPath(tb, path);

        if (_display > 0.004)
        {
            float w = (float)(_display * track.Width);
            if (w < track.Height) w = Math.Min(track.Height, track.Width);
            var state = g.Save();
            g.SetClip(path);
            using var grad = new LinearGradientBrush(track, Theme.Accent, Theme.Danger, LinearGradientMode.Horizontal);
            var blend = new ColorBlend(4)
            {
                Positions = new[] { 0f, 0.48f, 0.78f, 1f },
                Colors = new[] { Theme.Accent, Theme.AccentBlue, Theme.Amber, Theme.Danger }
            };
            grad.InterpolationColors = blend;
            g.FillRectangle(grad, track.X, track.Y, w, track.Height);
            g.Restore(state);
        }

        using var pen = new Pen(Color.FromArgb(70, Theme.BorderBright), 1f);
        g.DrawPath(pen, path);
    }
}
