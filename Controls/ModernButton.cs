using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CineBalance.Controls;

public sealed class ModernButton : Control, IButtonControl
{
    private bool _hover;
    private bool _down;

    /// <summary>作为对话框的 AcceptButton / CancelButton 时由 Form 读取。</summary>
    public DialogResult DialogResult { get; set; } = DialogResult.None;

    public void NotifyDefault(bool value)
    {
        Invalidate();
    }

    public void PerformClick()
    {
        if (Enabled) OnClick(EventArgs.Empty);
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        // 与 WinForms Button 一致：设置 DialogResult 的按钮点击后结束模态对话框。
        if (DialogResult != DialogResult.None)
        {
            var form = FindForm();
            if (form != null) form.DialogResult = DialogResult;
        }
    }

    /// <summary>主按钮的填充色；次要按钮用于悬停边框色。</summary>
    public Color AccentColor { get; set; } = Theme.Accent;

    /// <summary>true = 实心主按钮；false = 深色描边按钮。</summary>
    public bool Filled { get; set; } = true;

    public int CornerRadius { get; set; } = 10;

    public ModernButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        BackColor = Theme.Background;
        ForeColor = Theme.TextPrimary;
        Font = Theme.FontBodyBold;
        Cursor = Cursors.Hand;
        TabStop = true;
        Size = new Size(110, 40);
        AccessibleRole = AccessibleRole.PushButton;
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        AccessibleName = Text;
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled) { _hover = false; _down = false; }
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        if (!Capture) _down = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && Enabled)
        {
            _down = true;
            Focus();
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_down)
        {
            _down = false;
            Invalidate();
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) _down = false;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        Keys k = keyData & Keys.KeyCode;
        if (k == Keys.Enter || k == Keys.Space) return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            OnClick(EventArgs.Empty);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        if (Width < 4 || Height < 4) return;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Theme.RoundedRect(rect, Math.Min(CornerRadius, Math.Min(Width, Height) / 2f));

        Color fill;
        if (!Enabled)
        {
            fill = Filled ? Theme.Track : Theme.Field;
        }
        else if (Filled)
        {
            fill = _down ? ControlPaint.Dark(AccentColor, 0.10f)
                 : _hover ? ControlPaint.Light(AccentColor, 0.12f)
                 : AccentColor;
        }
        else
        {
            fill = _down ? Theme.Field : _hover ? Theme.CardHover : Theme.Card;
        }

        using (var brush = new SolidBrush(fill))
            g.FillPath(brush, path);

        if (!Filled && Enabled)
        {
            using var pen = new Pen(_hover ? AccentColor : Theme.BorderBright, 1.2f);
            g.DrawPath(pen, path);
        }

        Color textColor = !Enabled
            ? Theme.TextMuted
            : Filled
                ? Color.FromArgb(7, 30, 34)
                : Color.FromArgb(226, 232, 240);

        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), textColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (Focused && ShowFocusCues && Enabled)
        {
            var focusRect = new RectangleF(3.5f, 3.5f, Width - 8f, Height - 8f);
            using var fp = Theme.RoundedRect(focusRect, Math.Max(2f, Math.Min(CornerRadius, Math.Min(Width, Height) / 2f) - 3f));
            using var pen = new Pen(Color.FromArgb(170, 255, 255, 255), 1.2f) { DashStyle = DashStyle.Dot };
            g.DrawPath(pen, fp);
        }
    }
}
