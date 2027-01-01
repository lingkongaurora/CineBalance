using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CineBalance.Controls;

public sealed class StatusBadge : Control
{
    private string _statusText = "待机";
    private Color _statusColor = Theme.TextSecondary;

    public StatusBadge()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Background;
        Height = 32;
        Width = 180;
        Font = Theme.FontSmall;
        TabStop = false;
        AccessibleRole = AccessibleRole.StatusBar;
    }

    public void SetState(string text, Color color)
    {
        text ??= "";
        if (_statusText == text && _statusColor == color) return;
        _statusText = text;
        _statusColor = color;
        AccessibleName = "状态：" + text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        if (Width < 40 || Height < 16) return;

        Size textSize = TextRenderer.MeasureText(_statusText, Font, new Size(2000, 200),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        float pillH = Math.Min(28f, Height - 2f);
        float pillW = Math.Min(Width, textSize.Width + 40f);
        float px = Width - pillW;
        float py = (Height - pillH) / 2f;
        var rect = new RectangleF(px + 0.5f, py + 0.5f, pillW - 1f, pillH - 1f);
        using var path = Theme.RoundedRect(rect, pillH / 2f);

        using (var fill = new SolidBrush(Color.FromArgb(26, _statusColor))) g.FillPath(fill, path);
        using (var border = new Pen(Color.FromArgb(74, _statusColor), 1f)) g.DrawPath(border, path);

        float dot = 8f;
        float dotX = px + 13f;
        float dotY = (Height - dot) / 2f;
        using (var db = new SolidBrush(_statusColor)) g.FillEllipse(db, dotX, dotY, dot, dot);

        Color textColor = ControlPaint.Light(_statusColor, 0.45f);
        var textRect = new Rectangle((int)(px + 27f), 0, (int)Math.Max(0, pillW - 36f), Height);
        TextRenderer.DrawText(g, _statusText, Font, textRect, textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}
