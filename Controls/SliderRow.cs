using System.Drawing;
using System.Windows.Forms;

namespace CineBalance.Controls;

/// <summary>一行滑块：上方为名称与当前数值，下方为 ModernSlider。</summary>
public sealed class SliderRow : Control
{
    private string _title = "";
    private string _valueText = "";

    public ModernSlider Slider { get; }

    public event EventHandler? ValueChanged;

    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? "";
            Slider.AccessibleName = _title;
            Invalidate();
        }
    }

    public string ValueText
    {
        get => _valueText;
        set { _valueText = value ?? ""; Invalidate(); }
    }

    public SliderRow()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
        Slider = new ModernSlider { BackColor = Theme.Card };
        Slider.ValueChanged += (s, e) =>
        {
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        };
        Controls.Add(Slider);
        Height = 58;
        AccessibleRole = AccessibleRole.Grouping;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // 基类构造/属性设置期间可能先触发 OnResize，此时 Slider 尚未赋值。
        if (Slider != null) Slider.SetBounds(0, 24, Width, 30);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        TextRenderer.DrawText(g, _title, Theme.FontBody, new Rectangle(0, 0, Width - 100, 23), Theme.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _valueText, Theme.FontValue, new Rectangle(Width - 150, 0, 150, 23), Theme.Accent,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}
