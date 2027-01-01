using System.Drawing;
using System.Windows.Forms;
using CineBalance.Controls;

namespace CineBalance;

public sealed class HelpForm : Form
{
    private const string HelpText =
        "CineBalance 观影音量平衡 · 使用帮助\n" +
        "\n" +
        "【怎么用】\n" +
        "1. 开始前，确认 Windows 正在使用你想听的扬声器或耳机。\n" +
        "2. 点击“开始影院模式”。软件会把系统声音临时送到一个“桥接设备”，处理后再从扬声器播放。\n" +
        "3. 如果电影正在播放却突然没声音：暂停再播放，或关闭播放器重新打开。大多数播放器在默认设备切换后需要重新打开音频流。\n" +
        "4. 用“场景预设”快速选择，也可以拖动滑块实时微调。点击“原声对比”可临时听到未处理的声音。\n" +
        "5. 点击“停止影院模式”或关闭软件；系统默认播放设备、桥接设备的音量和静音状态都会自动恢复。\n" +
        "\n" +
        "【为什么能改善忽大忽小】\n" +
        "• 对白清晰度：提升 3 kHz 左右的临场感频段，轻切 70 Hz 以下的低频轰鸣。\n" +
        "• 平衡强度：快速压缩器 + 慢速响度平衡器。大声的爆炸/枪声被压住，轻声对白被抬到接近同一响度。\n" +
        "• 整体音量：对处理后的声音整体增减音量；深夜观看可适当调低。\n" +
        "• 峰值上限：5 ms 前视限幅器，保证输出峰值不超过设定值，防止破音刺耳。\n" +
        "\n" +
        "【场景预设】\n" +
        "• 轻度：保留更多原动态，适合本身比较均衡的片源。\n" +
        "• 标准：日常观影推荐。\n" +
        "• 强效：对白更突出、动态更平，适合“对白很轻、爆炸很响”的大片。\n" +
        "• 深夜：目标响度更低、峰值上限更严，小音量也能听清台词。\n" +
        "\n" +
        "【常见问题】\n" +
        "问：要装驱动或虚拟声卡吗？\n" +
        "答：不用。软件使用 Windows 自带的系统回环采集（WASAPI loopback），只要系统里本来就有两个播放端点（例如扬声器 + 数字输出/显示器音频）。\n" +
        "\n" +
        "问：开始后某个播放器没有声音或音量没有变化？\n" +
        "答：少数播放器使用“独占模式”，或你手动指定了旧的播放设备，可能绕过系统默认输出。请改用默认输出/共享模式，或重新打开播放器。浏览器、Windows 媒体播放器、PotPlayer、VLC 等通常重新打开播放即可。\n" +
        "\n" +
        "问：切换后口型有一点点不同步？\n" +
        "答：实时处理需要约 0.08–0.12 秒的采集、缓冲与输出延迟，大多数情况下不明显。\n" +
        "\n" +
        "问：软件会录音或上传声音吗？\n" +
        "答：不会。所有处理都在本机内存中实时完成，不保存音频、不联网。\n" +
        "\n" +
        "问：软件崩溃或被强制关闭时，默认播放设备会恢复吗？\n" +
        "答：会。运行期间有一个轻量看门狗进程；主程序异常退出后，它会根据状态文件恢复默认设备、桥接音量与静音状态。下次启动也会检查并恢复残留状态。\n" +
        "\n" +
        "问：自动选择的设备不对怎么办？\n" +
        "答：点击主界面右上角“高级设置”，手动选择“最终播放设备”和“桥接设备”。桥接设备应该是不会真正发声的那个端点。更改在下次启动时生效。\n" +
        "\n" +
        "【数据与隐私】\n" +
        "设置、桥接状态与运行日志仅保存在本机：%LOCALAPPDATA%\\CineBalance\n";

    public HelpForm()
    {
        Text = "使用帮助 - CineBalance";
        Font = Theme.FontBody;
        BackColor = Theme.Background;
        ForeColor = Theme.TextPrimary;
        ClientSize = new Size(760, 640);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;

        Controls.Add(new Label
        {
            Text = "使用帮助",
            Font = Theme.FontH2,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.Background,
            AutoSize = true,
            Location = new Point(24, 18),
            UseMnemonic = false
        });
        Controls.Add(new Label
        {
            Text = "CineBalance 观影音量平衡 v1.0.0 · 所有处理均在本机完成",
            Font = Theme.FontTiny,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Background,
            AutoSize = true,
            Location = new Point(24, 46),
            UseMnemonic = false
        });

        var card = new RoundPanel
        {
            Location = new Point(18, 70),
            Size = new Size(724, 502),
            BackColor = Theme.Card
        };
        var box = new RichTextBox
        {
            Text = HelpText,
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.Card,
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            DetectUrls = false,
            WordWrap = true,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            TabStop = false,
            Location = new Point(18, 16),
            Size = new Size(688, 470),
            ShortcutsEnabled = true
        };
        card.Controls.Add(box);
        Controls.Add(card);

        var close = new ModernButton
        {
            Text = "知道了",
            Filled = true,
            AccentColor = Theme.Accent,
            Font = Theme.FontBodyBold,
            BackColor = Theme.Background,
            CornerRadius = 10,
            Location = new Point(626, 586),
            Size = new Size(110, 40)
        };
        close.Click += (s, e) => Close();
        Controls.Add(close);
        AcceptButton = close;
        CancelButton = close;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Theme.ApplyDarkTitleBar(this);
    }
}
