using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CineBalance.Controls;

public sealed class ModernSlider : Control
{
    private const int PadX = 9;
    private double _min = 0;
    private double _max = 1;
    private double _value = 0;
    private double _step = 0.01;
    private bool _drag;
    private bool _hover;

    public event EventHandler? ValueChanged;

    public double Minimum
    {
        get => _min;
        set
        {
            _min = value;
            if (_max <= _min) _max = _min + 1;
            _value = ClampSnap(_value);
            Invalidate();
        }
    }

    public double Maximum
    {
        get => _max;
        set
        {
            _max = value;
            if (_max <= _min) _min = _max - 1;
            _value = ClampSnap(_value);
            Invalidate();
        }
    }

    public double Step
    {
        get => _step;
        set { _step = value > 0 ? value : 0.01; }
    }

    /// <summary>双击时恢复到的数值；NaN 表示不启用双击复位。</summary>
    public double DefaultValue { get; set; } = double.NaN;

    public double Value
    {
        get => _value;
        set => SetValue(value, raiseEvent: true);
    }

    public ModernSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = Theme.Card;
        TabStop = true;
        Height = 30;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Slider;
    }

    private void SetValue(double v, bool raiseEvent)
    {
        double nv = ClampSnap(v);
        if (Math.Abs(nv - _value) < 1e-9) return;
        _value = nv;
        Invalidate();
        if (raiseEvent) ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private double ClampSnap(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) return _min;
        if (_step > 0)
        {
            double n = Math.Round((v - _min) / _step, MidpointRounding.AwayFromZero);
            v = _min + n * _step;
        }
        v = Math.Clamp(v, _min, _max);
        return Math.Round(v, 6);
    }

    private double Fraction => _max > _min ? (_value - _min) / (_max - _min) : 0;

    private double XToValue(int x)
    {
        double usable = Math.Max(1, Width - PadX * 2);
        double frac = Math.Clamp((x - PadX) / usable, 0, 1);
        return _min + frac * (_max - _min);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled) { _drag = false; _hover = false; }
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && Enabled)
        {
            Focus();
            _drag = true;
            Capture = true;
            SetValue(XToValue(e.X), true);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag && Enabled) SetValue(XToValue(e.X), true);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_drag)
        {
            _drag = false;
            if (Capture) Capture = false;
            Invalidate();
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) _drag = false;
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left && Enabled && !double.IsNaN(DefaultValue))
            SetValue(DefaultValue, true);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Enabled) return;
        double mul = (ModifierKeys & Keys.Shift) != 0 ? 5 : 1;
        SetValue(_value + Math.Sign(e.Delta) * _step * mul, true);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        Keys k = keyData & Keys.KeyCode;
        if (k is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown)
            return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        double mul = (ModifierKeys & Keys.Shift) != 0 ? 5 : 1;
        switch (e.KeyCode)
        {
            case Keys.Left:
            case Keys.Down:
                SetValue(_value - _step * mul, true); e.Handled = true; break;
            case Keys.Right:
            case Keys.Up:
                SetValue(_value + _step * mul, true); e.Handled = true; break;
            case Keys.PageDown:
                SetValue(_value - _step * 10 * mul, true); e.Handled = true; break;
            case Keys.PageUp:
                SetValue(_value + _step * 10 * mul, true); e.Handled = true; break;
            case Keys.Home:
                SetValue(_min, true); e.Handled = true; break;
            case Keys.End:
                SetValue(_max, true); e.Handled = true; break;
        }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        if (Width < 24 || Height < 12) return;

        double frac = Fraction;
        float usable = Width - PadX * 2;
        float cy = Height / 2f;
        float trackH = 6f;
        float trackY = cy - trackH / 2f;
        var trackRect = new RectangleF(PadX, trackY, usable, trackH);
        using var trackPath = Theme.RoundedRect(trackRect, trackH / 2f);

        using (var trackBrush = new SolidBrush(Enabled ? Theme.Track : Theme.Field))
            g.FillPath(trackBrush, trackPath);

        float fillWidth = usable * (float)frac;
        if (fillWidth > 0.5f && Enabled)
        {
            var clipState = g.Save();
            g.SetClip(trackPath);
            var gradRect = new RectangleF(PadX, trackY, usable, trackH);
            using var grad = new LinearGradientBrush(gradRect, Theme.AccentBlue, Theme.Accent, LinearGradientMode.Horizontal);
            g.FillRectangle(grad, PadX, trackY, Math.Max(fillWidth, trackH), trackH);
            g.Restore(clipState);
        }

        float cx = PadX + usable * (float)frac;
        float thumbR = 7f;

        // 光晕
        if (Enabled && (_hover || _drag || Focused))
        {
            float glowR = thumbR + (_drag ? 7f : 5f);
            using var glow = new SolidBrush(Color.FromArgb(_drag ? 70 : 44, Theme.Accent));
            g.FillEllipse(glow, cx - glowR, cy - glowR, glowR * 2, glowR * 2);
        }

        // 阴影
        using (var shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
            g.FillEllipse(shadow, cx - thumbR, cy - thumbR + 1.5f, thumbR * 2, thumbR * 2);

        Color thumbFill = !Enabled ? Theme.BorderBright : _drag ? Theme.AccentHover : Color.FromArgb(241, 245, 249);
        using (var tb = new SolidBrush(thumbFill))
            g.FillEllipse(tb, cx - thumbR, cy - thumbR, thumbR * 2, thumbR * 2);

        using (var pen = new Pen(Enabled ? Theme.Accent : Theme.Border, 2f))
            g.DrawEllipse(pen, cx - thumbR, cy - thumbR, thumbR * 2, thumbR * 2);

        if (Focused && ShowFocusCues && Enabled)
        {
            float ringR = thumbR + 3.5f;
            using var fp = new Pen(Color.FromArgb(150, 255, 255, 255), 1f) { DashStyle = DashStyle.Dot };
            g.DrawEllipse(fp, cx - ringR, cy - ringR, ringR * 2, ringR * 2);
        }
    }
}
