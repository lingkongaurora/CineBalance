using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CineBalance.Controls;

public sealed class PresetButton : Control
{
    private string _title = "";
    private string _subtitle = "";
    private bool _selected;
    private bool _hover;
    private bool _down;

    public string Title
    {
        get => _title;
        set { _title = value ?? ""; AccessibleName = _title; Invalidate(); }
    }

    public string Subtitle
    {
        get => _subtitle;
        set { _subtitle = value ?? ""; Invalidate(); }
    }

    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            Invalidate();
        }
    }

    public PresetButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = Theme.Card;
        TabStop = true;
        Cursor = Cursors.Hand;
        Size = new Size(136, 84);
        AccessibleRole = AccessibleRole.RadioButton;
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled) { _hover = false; _down = false; }
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }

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
        if (_down) { _down = false; Invalidate(); }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) _down = false;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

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
        if (Width < 8 || Height < 8) return;

        var rect = new RectangleF(0.75f, 0.75f, Width - 2f, Height - 2f);
        using var path = Theme.RoundedRect(rect, 12f);

        Color fill;
        if (!Enabled || !ParentEnabled())
            fill = Theme.Field;
        else if (_selected)
            fill = _down ? Color.FromArgb(24, 66, 70) : _hover ? Color.FromArgb(26, 68, 72) : Color.FromArgb(21, 56, 60);
        else
            fill = _down ? Theme.Field : _hover ? Theme.CardHover : Theme.Field;

        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);

        Color border = _selected ? (Enabled ? Theme.Accent : Theme.BorderBright)
                     : _hover && Enabled ? Theme.BorderBright : Theme.Border;
        using (var pen = new Pen(border, _selected ? 1.6f : 1f)) g.DrawPath(pen, path);

        Color titleColor = !Enabled ? Theme.TextMuted : _selected ? Theme.Accent : Theme.TextPrimary;
        Color subColor = !Enabled ? Theme.TextMuted : _selected ? Color.FromArgb(160, 218, 214) : Theme.TextSecondary;

        TextRenderer.DrawText(g, _title, Theme.FontPresetTitle, new Rectangle(4, 13, Width - 8, 28), titleColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _subtitle, Theme.FontTiny, new Rectangle(4, 43, Width - 8, 24), subColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (Focused && ShowFocusCues && Enabled)
        {
            var fr = new RectangleF(4f, 4f, Width - 9f, Height - 9f);
            using var fp = Theme.RoundedRect(fr, 9f);
            using var pen = new Pen(Color.FromArgb(170, 255, 255, 255), 1.1f) { DashStyle = DashStyle.Dot };
            g.DrawPath(pen, fp);
        }
    }

    private bool ParentEnabled() => Parent == null || Parent.Enabled;
}
