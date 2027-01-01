using System.Drawing;
using System.Windows.Forms;
using CineBalance.Controls;

namespace CineBalance;

/// <summary>FPS 态势识别与透明覆盖层的参数对话框。保存后立即生效，无需重启监听。</summary>
internal sealed class AwarenessSettingsForm : Form
{
    private readonly ModernSlider _opacity;
    private readonly ModernSlider _size;
    private readonly Label _lblOpacity;
    private readonly Label _lblSize;
    private readonly Label _lblHint;
    private readonly ToggleSwitch _toggle;
    private readonly ModernButton _btnStable;
    private readonly ModernButton _btnBalanced;
    private readonly ModernButton _btnSensitive;
    private readonly ModernButton _btnCorner;
    private int _sensitivity;
    private bool _overlayEnabled;
    private int _corner;
    private readonly int _margin;

    private static readonly string[] CornerNames = { "右上角", "左上角", "右下角", "左下角" };
    private static readonly string[] SensitivityHints =
    {
        "稳健：阈值更高，减少误触发，适合背景音较复杂的游戏。",
        "均衡：日常推荐，在触发速度与误报之间取平衡。",
        "灵敏：阈值更低，更容易捕捉轻声脚步与远处枪声，背景嘈杂时误报可能增加。"
    };
    private static readonly string[] SensitivityShort = { "稳健", "均衡", "灵敏" };

    public int Sensitivity => _sensitivity;
    public bool OverlayEnabled => _overlayEnabled;
    public int OverlayOpacityPercent => (int)Math.Round(_opacity.Value);
    public int OverlaySize => (int)Math.Round(_size.Value);
    public int OverlayCorner => _corner;

    public AwarenessSettingsForm(AppSettings current)
    {
        _sensitivity = Math.Clamp(current.AwarenessSensitivity, 0, 2);
        _overlayEnabled = current.OverlayEnabled;
        _corner = Math.Clamp(current.OverlayCorner, 0, 3);
        _margin = Math.Clamp(current.OverlayMargin, 0, 160);

        Text = "态势感知设置 - CineBalance";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Background;
        ForeColor = Theme.TextPrimary;
        Font = Theme.FontBody;
        ClientSize = new Size(600, 526);

        var title = new Label
        {
            Text = "态势感知设置",
            Font = new Font(Theme.FontName, 14F, FontStyle.Bold),
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.Background,
            AutoSize = true,
            Location = new Point(28, 22)
        };
        Controls.Add(title);

        var desc = new Label
        {
            Text = "FPS 听声运行时自动识别脚步与枪声；检测复用同一路原始采集，不改变左右声道差，也不额外注入声音。",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.Background,
            Location = new Point(29, 60),
            Size = new Size(544, 22)
        };
        Controls.Add(desc);

        Controls.Add(MakeLabel("识别灵敏度", 30, 108, 12));
        _btnStable = MakeChoice("稳健", 150, 100, 92, () => SetSensitivity(0));
        _btnBalanced = MakeChoice("均衡", 250, 100, 92, () => SetSensitivity(1));
        _btnSensitive = MakeChoice("灵敏", 350, 100, 92, () => SetSensitivity(2));
        Controls.Add(_btnStable);
        Controls.Add(_btnBalanced);
        Controls.Add(_btnSensitive);
        _lblHint = new Label
        {
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.Background,
            Location = new Point(30, 146),
            Size = new Size(544, 36)
        };
        Controls.Add(_lblHint);

        _toggle = new ToggleSwitch
        {
            Name = "AwarenessOverlayToggle",
            Text = "显示透明覆盖层（置顶 · 鼠标穿透）",
            Location = new Point(28, 194),
            Size = new Size(430, 30),
            BackColor = Theme.Background,
            Checked = _overlayEnabled
        };
        Controls.Add(_toggle);
        _toggle.CheckedChanged += (s, e) => _overlayEnabled = _toggle.Checked;

        _lblOpacity = MakeValueLabel(498, 238, "90%");
        var lblOpacityCap = MakeLabel("覆盖层透明度", 30, 238, 12);
        _opacity = MakeSlider("AwarenessOpacitySlider", 164, 231, 320, 35, 100, 1, Math.Clamp(current.OverlayOpacityPercent, 35, 100));
        _opacity.ValueChanged += (s, e) => _lblOpacity.Text = $"{OverlayOpacityPercent}%";
        Controls.Add(lblOpacityCap);
        Controls.Add(_opacity);
        Controls.Add(_lblOpacity);
        _lblOpacity.Text = $"{OverlayOpacityPercent}%";

        _lblSize = MakeValueLabel(498, 288, "420 px");
        var lblSizeCap = MakeLabel("覆盖层大小", 30, 288, 12);
        _size = MakeSlider("AwarenessSizeSlider", 164, 281, 320, 280, 560, 10, Math.Clamp(current.OverlaySize, 280, 560));
        _size.ValueChanged += (s, e) => _lblSize.Text = $"{OverlaySize} px";
        Controls.Add(lblSizeCap);
        Controls.Add(_size);
        Controls.Add(_lblSize);
        _lblSize.Text = $"{OverlaySize} px";

        var lblCornerCap = MakeLabel("覆盖层位置", 30, 338, 12);
        _btnCorner = new ModernButton
        {
            Name = "AwarenessCornerButton",
            Filled = false,
            Location = new Point(164, 328),
            Size = new Size(152, 36),
            BackColor = Theme.Background,
            Font = Theme.FontBodyBold,
            Text = CornerNames[_corner] + "  ▾"
        };
        _btnCorner.Click += (s, e) =>
        {
            _corner = (_corner + 1) % 4;
            _btnCorner.Text = CornerNames[_corner] + "  ▾";
        };
        Controls.Add(lblCornerCap);
        Controls.Add(_btnCorner);

        var tip = new Label
        {
            Text = "覆盖层只会在 FPS 听声运行且开关开启时出现；靠近屏幕角落，不进入任务栏、不抢焦点。\n独占全屏游戏请改用无边框窗口或窗口化全屏；普通窗口化游戏可直接覆盖。",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Background,
            Location = new Point(30, 382),
            Size = new Size(544, 48)
        };
        Controls.Add(tip);

        var reset = new ModernButton
        {
            Text = "恢复推荐值",
            Filled = false,
            CornerRadius = 10,
            Location = new Point(28, 464),
            Size = new Size(126, 40),
            BackColor = Theme.Background,
            DialogResult = DialogResult.None
        };
        reset.Click += (s, e) =>
        {
            _overlayEnabled = true;
            _toggle.Checked = true;
            _opacity.Value = 90;
            _size.Value = 420;
            _corner = 0;
            _btnCorner.Text = CornerNames[_corner] + "  ▾";
            SetSensitivity(1);
        };
        Controls.Add(reset);

        var cancel = new ModernButton
        {
            Text = "取消",
            Filled = false,
            CornerRadius = 10,
            Location = new Point(334, 464),
            Size = new Size(110, 40),
            BackColor = Theme.Background,
            DialogResult = DialogResult.Cancel
        };
        var save = new ModernButton
        {
            Text = "保存设置",
            Filled = true,
            CornerRadius = 10,
            Location = new Point(456, 464),
            Size = new Size(116, 40),
            BackColor = Theme.Background,
            DialogResult = DialogResult.OK
        };
        Controls.Add(cancel);
        Controls.Add(save);
        AcceptButton = save;
        CancelButton = cancel;
        SetSensitivity(_sensitivity);
    }

    public void ApplyTo(AppSettings s)
    {
        s.AwarenessSensitivity = _sensitivity;
        s.OverlayEnabled = _overlayEnabled;
        s.OverlayOpacityPercent = OverlayOpacityPercent;
        s.OverlaySize = OverlaySize;
        s.OverlayCorner = _corner;
        s.OverlayMargin = _margin;
        s.NormalizeAwareness();
    }

    private void SetSensitivity(int value)
    {
        _sensitivity = Math.Clamp(value, 0, 2);
        _lblHint.Text = SensitivityHints[_sensitivity];
        StyleChoice(_btnStable, _sensitivity == 0);
        StyleChoice(_btnBalanced, _sensitivity == 1);
        StyleChoice(_btnSensitive, _sensitivity == 2);
    }

    private static void StyleChoice(ModernButton button, bool selected)
    {
        button.Filled = selected;
        button.Invalidate();
    }

    private static Label MakeLabel(string text, int x, int y, int height)
    {
        return new Label
        {
            Text = text,
            Font = Theme.FontBodyBold,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.Background,
            AutoSize = true,
            Location = new Point(x, y)
        };
    }

    private static Label MakeValueLabel(int x, int y, string text)
    {
        return new Label
        {
            Text = text,
            Font = Theme.FontValue,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.Background,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleRight,
            Location = new Point(x, y),
            Size = new Size(76, 24)
        };
    }

    private ModernButton MakeChoice(string text, int x, int y, int width, Action onClick)
    {
        var b = new ModernButton
        {
            Text = text,
            Filled = false,
            CornerRadius = 10,
            Location = new Point(x, y),
            Size = new Size(width, 36),
            BackColor = Theme.Background
        };
        b.Click += (s, e) => onClick();
        return b;
    }

    private static ModernSlider MakeSlider(string name, int x, int y, int width, double min, double max, double step, double value)
    {
        var slider = new ModernSlider
        {
            Name = name,
            Location = new Point(x, y),
            Size = new Size(width, 34),
            BackColor = Theme.Background,
            Minimum = min,
            Maximum = max,
            Step = step
        };
        slider.Value = value;
        return slider;
    }
}
