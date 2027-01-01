using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CineBalance.Controls;

/// <summary>圆角卡片容器。子控件背景请使用与卡片一致的 FillColor。</summary>
public sealed class RoundPanel : Panel
{
    public Color FillColor { get; set; } = Theme.Card;
    public Color BorderColor { get; set; } = Theme.Border;
    public float CornerRadius { get; set; } = 16f;

    public RoundPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // 由 OnPaint 统一绘制，避免先刷一遍方角背景造成闪烁
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color behind = Parent?.BackColor ?? Theme.Background;
        g.Clear(behind);
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (rect.Width <= 0 || rect.Height <= 0) return;
        using var path = Theme.RoundedRect(rect, CornerRadius);
        using var fill = new SolidBrush(FillColor);
        g.FillPath(fill, path);
        using var pen = new Pen(BorderColor, 1f);
        g.DrawPath(pen, path);
    }
}
