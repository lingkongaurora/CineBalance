using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CineBalance.Controls;

public sealed class ToggleSwitch : Control
{
    private bool _checked;
    private bool _hover;

    public event EventHandler? CheckedChanged;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = Theme.Card;
        Height = 28;
        Width = 300;
        Cursor = Cursors.Hand;
        TabStop = true;
        Font = Theme.FontBody;
        AccessibleRole = AccessibleRole.CheckButton;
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
        if (!Enabled) _hover = false;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && Enabled)
        {
            Focus();
            Checked = !Checked;
        }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override bool IsInputKey(Keys keyData)
    {
        Keys k = keyData & Keys.KeyCode;
        if (k == Keys.Space || k == Keys.Enter) return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            Checked = !Checked;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        if (Width < 52 || Height < 12) return;

        const float pillW = 42f;
        const float pillH = 22f;
        float py = (Height - pillH) / 2f;
        var pill = new RectangleF(0.5f, py + 0.5f, pillW - 1f, pillH - 1f);
        using var path = Theme.RoundedRect(pill, pillH / 2f);

        Color fill = !Enabled ? Theme.Field : _checked ? Theme.Accent : _hover ? Theme.CardHover : Theme.Track;
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        if (!_checked)
        {
            using var pen = new Pen(_hover && Enabled ? Theme.BorderBright : Theme.Border, 1.2f);
            g.DrawPath(pen, path);
        }

        float knobD = 16f;
        float knobX = _checked ? pillW - 3f - knobD : 3f;
        float knobY = py + (pillH - knobD) / 2f;
        Color knobFill = !Enabled ? Theme.BorderBright : _checked ? Color.FromArgb(8, 34, 36) : Color.FromArgb(203, 213, 225);
        using (var kb = new SolidBrush(knobFill))
            g.FillEllipse(kb, knobX, knobY, knobD, knobD);

        Color textColor = Enabled ? Theme.TextPrimary : Theme.TextMuted;
        var textRect = new Rectangle((int)pillW + 10, 0, Math.Max(0, Width - (int)pillW - 10), Height);
        TextRenderer.DrawText(g, Text, Font, textRect, textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (Focused && ShowFocusCues && Enabled)
        {
            using var fp = new Pen(Color.FromArgb(160, 255, 255, 255), 1f) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(fp, 2.5f, 2.5f, Width - 6f, Height - 6f);
        }
    }
}
