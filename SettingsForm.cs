using System.Drawing;
using System.Windows.Forms;
using CineBalance.Controls;
using NAudio.CoreAudioApi;

namespace CineBalance;

/// <summary>高级设置：手动指定最终播放设备与桥接设备。结果通过 SelectedOutputId / SelectedBridgeId 返回。</summary>
public sealed class SettingsForm : Form
{
    private readonly List<(string Id, string Name)> _outputs = new();
    private readonly List<(string Id, string Name)> _bridges = new();
    private readonly ComboBox _outputCombo = new();
    private readonly ComboBox _bridgeCombo = new();
    private readonly ModernButton _saveButton = new();
    private readonly ModernButton _cancelButton = new();
    private readonly Label _countLabel = new();

    public string? SelectedOutputId =>
        _outputCombo.SelectedIndex > 0 && _outputCombo.SelectedIndex - 1 < _outputs.Count
            ? _outputs[_outputCombo.SelectedIndex - 1].Id
            : null;

    public string? SelectedBridgeId =>
        _bridgeCombo.SelectedIndex > 0 && _bridgeCombo.SelectedIndex - 1 < _bridges.Count
            ? _bridges[_bridgeCombo.SelectedIndex - 1].Id
            : null;

    public SettingsForm(string? preferredOutputId, string? preferredBridgeId)
    {
        Text = "高级设置 - CineBalance";
        Font = Theme.FontBody;
        BackColor = Theme.Background;
        ForeColor = Theme.TextPrimary;
        ClientSize = new Size(620, 452);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;

        Controls.Add(MakeLabel("高级设置", Theme.FontH2, Theme.TextPrimary, Theme.Background, new Point(24, 18)));
        Controls.Add(MakeLabel("设备选择在下次点击“开始”时生效，观影与 FPS 模式共用。", Theme.FontTiny, Theme.TextMuted, Theme.Background, new Point(24, 46)));
        Controls.Add(MakeLabel("最终播放设备（实际出声的扬声器或耳机）", Theme.FontBody, Theme.TextPrimary, Theme.Background, new Point(24, 82)));
        StyleCombo(_outputCombo);
        _outputCombo.Location = new Point(24, 106);
        _outputCombo.Size = new Size(572, 32);
        Controls.Add(_outputCombo);
        Controls.Add(MakeLabel("自动：跟随启动时的系统默认播放设备。", Theme.FontTiny, Theme.TextMuted, Theme.Background, new Point(24, 142)));

        Controls.Add(MakeLabel("桥接设备（音频临时经过的端点）", Theme.FontBody, Theme.TextPrimary, Theme.Background, new Point(24, 180)));
        StyleCombo(_bridgeCombo);
        _bridgeCombo.Location = new Point(24, 204);
        _bridgeCombo.Size = new Size(572, 32);
        Controls.Add(_bridgeCombo);
        Controls.Add(MakeLabel(
            "CineBalance 先让系统把声音送到桥接端点，处理后再从“最终播放设备”播放。\n" +
            "请选择不会真正发声的端点（如“数字输出”“显示器音频”），或与扬声器不同的另一个端点。\n" +
            "软件不会改动桥接设备的音量，停止时会恢复为原值。",
            Theme.FontTiny, Theme.TextSecondary, Theme.Background, new Point(24, 240), new Size(572, 66), ContentAlignment.TopLeft));

        _countLabel.AutoSize = false;
        _countLabel.Location = new Point(24, 326);
        _countLabel.Size = new Size(572, 36);
        _countLabel.Font = Theme.FontTiny;
        _countLabel.ForeColor = Theme.TextMuted;
        _countLabel.BackColor = Theme.Background;
        _countLabel.UseMnemonic = false;
        Controls.Add(_countLabel);

        _cancelButton.Text = "取消";
        _cancelButton.Filled = false;
        _cancelButton.Font = Theme.FontBody;
        _cancelButton.BackColor = Theme.Background;
        _cancelButton.CornerRadius = 10;
        _cancelButton.Location = new Point(374, 392);
        _cancelButton.Size = new Size(96, 40);
        _cancelButton.DialogResult = DialogResult.Cancel;
        Controls.Add(_cancelButton);

        _saveButton.Text = "保存设置";
        _saveButton.Filled = true;
        _saveButton.AccentColor = Theme.Accent;
        _saveButton.Font = Theme.FontBody;
        _saveButton.BackColor = Theme.Background;
        _saveButton.CornerRadius = 10;
        _saveButton.Location = new Point(480, 392);
        _saveButton.Size = new Size(116, 40);
        _saveButton.Click += OnSaveClicked;
        Controls.Add(_saveButton);

        AcceptButton = _saveButton;
        CancelButton = _cancelButton;

        LoadDevices(preferredOutputId, preferredBridgeId);
    }

    private static Label MakeLabel(string text, Font font, Color color, Color back, Point loc, Size? size = null, ContentAlignment align = ContentAlignment.MiddleLeft)
    {
        var l = new Label
        {
            Text = text,
            Font = font,
            ForeColor = color,
            BackColor = back,
            Location = loc,
            UseMnemonic = false,
            AutoSize = size == null,
            TabStop = false
        };
        if (size != null)
        {
            l.AutoSize = false;
            l.Size = size.Value;
            l.TextAlign = align;
        }
        return l;
    }

    private void StyleCombo(ComboBox c)
    {
        c.DropDownStyle = ComboBoxStyle.DropDownList;
        c.FlatStyle = FlatStyle.Flat;
        c.DrawMode = DrawMode.OwnerDrawFixed;
        c.ItemHeight = 26;
        c.BackColor = Theme.Field;
        c.ForeColor = Theme.TextPrimary;
        c.Font = Theme.FontBody;
        c.IntegralHeight = false;
        c.MaxDropDownItems = 8;
        c.DrawItem += OnComboDrawItem;
    }

    private static void OnComboDrawItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox cb || e.Index < 0 || e.Index >= cb.Items.Count) return;
        bool isEdit = (e.State & DrawItemState.ComboBoxEdit) != 0;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        Color back = selected && !isEdit ? Theme.AccentDark : isEdit ? Theme.Field : Theme.Card;
        using (var b = new SolidBrush(back)) e.Graphics.FillRectangle(b, e.Bounds);
        string text = cb.Items[e.Index]?.ToString() ?? "";
        int pad = isEdit ? 8 : 10;
        var r = new Rectangle(e.Bounds.X + pad, e.Bounds.Y, Math.Max(0, e.Bounds.Width - pad - 4), e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics, text, cb.Font, r, Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void LoadDevices(string? preferredOutputId, string? preferredBridgeId)
    {
        var deviceNames = new List<string>();
        try
        {
            using var en = new MMDeviceEnumerator();
            var active = en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            foreach (var d in active)
            {
                try
                {
                    if (d.State != DeviceState.Active) continue;
                    string id = d.ID;
                    string name = string.IsNullOrWhiteSpace(d.FriendlyName) ? "未命名设备" : d.FriendlyName.Trim();
                    name = Uniquify(name, deviceNames);
                    _outputs.Add((id, name));
                    _bridges.Add((id, name));
                }
                finally
                {
                    try { d.Dispose(); } catch { }
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("枚举播放设备失败", ex);
        }

        PopulateCombo(_outputCombo, _outputs, "自动（跟随系统默认播放设备）", preferredOutputId);
        PopulateCombo(_bridgeCombo, _bridges, "自动选择（推荐：数字/显示器等不发声端点）", preferredBridgeId);

        if (_outputs.Count == 0)
        {
            _countLabel.ForeColor = Theme.Danger;
            _countLabel.Text = "未检测到活动的播放设备，请检查扬声器/耳机是否已连接并被 Windows 识别。";
        }
        else if (_outputs.Count == 1)
        {
            _countLabel.ForeColor = Theme.Amber;
            _countLabel.Text = "当前只检测到 1 个活动播放设备：需要至少两个不同端点（例如扬声器 + 数字输出）。请查看“使用帮助”。";
        }
        else
        {
            _countLabel.ForeColor = Theme.TextMuted;
            _countLabel.Text = $"检测到 {_outputs.Count} 个活动播放设备。若自动选择不理想，可分别手动指定。";
        }
    }

    private static string Uniquify(string name, List<string> existing)
    {
        if (!existing.Contains(name))
        {
            existing.Add(name);
            return name;
        }
        for (int k = 2; k < 50; k++)
        {
            string candidate = $"{name} ({k})";
            if (!existing.Contains(candidate))
            {
                existing.Add(candidate);
                return candidate;
            }
        }
        string fallback = $"{name} ({existing.Count + 1})";
        existing.Add(fallback);
        return fallback;
    }

    private static void PopulateCombo(ComboBox combo, List<(string Id, string Name)> devices, string autoText, string? preferredId)
    {
        combo.BeginUpdate();
        try
        {
            combo.Items.Clear();
            combo.Items.Add(autoText);
            foreach (var d in devices) combo.Items.Add(d.Name);
            int selected = 0;
            if (!string.IsNullOrEmpty(preferredId))
            {
                int idx = devices.FindIndex(d => string.Equals(d.Id, preferredId, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) selected = idx + 1;
            }
            combo.SelectedIndex = selected;
        }
        finally
        {
            combo.EndUpdate();
        }
    }

    private void OnSaveClicked(object? sender, EventArgs e)
    {
        string? outId = SelectedOutputId;
        string? brId = SelectedBridgeId;
        if (outId != null && brId != null && string.Equals(outId, brId, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this,
                "“最终播放设备”和“桥接设备”不能是同一个设备。\n请把其中一个设为“自动”，或选择另一个端点。",
                "CineBalance 影音听感增强", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Theme.ApplyDarkTitleBar(this);
    }
}
