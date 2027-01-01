using System.Drawing;
using System.Windows.Forms;
using CineBalance.Controls;

namespace CineBalance;

public sealed class HelpForm : Form
{
    private const string HelpText =
        "CineBalance 影音听感增强 · 使用帮助\n" +
        "\n" +
        "【怎么用】\n" +
        "1. 开始前，确认 Windows 正在使用你想听的扬声器或耳机。\n" +
        "2. 在主界面选择“观影模式”或“FPS 模式”。运行中不能切换模式，请先点击停止。\n" +
        "3. 点击“开始影院模式”或“开始 FPS 模式”。软件会把系统声音临时送到一个“桥接设备”，处理后再从扬声器播放。FPS 模式默认只做听声增强；声场态势是独立开关，需要时在右侧“声场态势”或“态势设置”中单独开启。\n" +
        "4. 如果电影、游戏或语音软件正在播放却突然没声音：暂停再播放，或关闭后重新打开。多数程序在默认设备切换后需要重开音频流。\n" +
        "5. 用“场景预设”快速选择，也可以拖动滑块实时微调。点击“原声对比”可临时听到未处理的声音。\n" +
        "6. 点击“停止…”或关闭软件；系统默认播放设备、桥接设备的音量和静音状态都会自动恢复。\n" +
        "\n" +
        "【观影模式：改善忽大忽小】\n" +
        "• 对白清晰度：提升 3 kHz 左右的临场感频段，轻切 70 Hz 以下的低频轰鸣。\n" +
        "• 平衡强度：快速压缩器 + 慢速响度平衡器。大声的爆炸/枪声被压住，轻声对白被抬到接近同一响度。\n" +
        "• 整体音量：对处理后的声音整体增减音量；深夜观看可适当调低。\n" +
        "• 峰值上限：5 ms 前视限幅器，保证输出峰值不超过设定值，防止破音刺耳。\n" +
        "• 观影预设：轻度保留更多原动态；标准适合日常观影；强效让对白更突出；深夜降低目标响度和峰值上限，小音量也能听清台词。\n" +
        "\n" +
        "【FPS 听声模式：听清轻声脚步与远处枪声】\n" +
        "• 适合：游戏里脚步声、落地声偏小，或远处枪声、换弹声不够清楚。\n" +
        "• 脚步增强：分析 65–320 Hz 的低频短促瞬态，把高于底噪、但本身仍较轻的脚步/落地/闷响提升，最多不超过预设的增益上限。\n" +
        "• 远处枪声增强：分析 1.1–6.8 kHz 的高频短促瞬态，提升轻声枪声、金属撞击等；响枪、爆炸与持续噪声基本不动。\n" +
        "• 轻响判定：比较短时能量与慢速底噪，再按“本身是否较轻”加权。只有高于底噪且本身较轻的短促事件才会被放大。\n" +
        "• 空间与方向：左右声道逐采样使用同一个宽带增益与相同的 2 ms 前视延迟，不做声道交换、混响、交叉馈送或相位旋转，保留原始时间差（ITD）、左右能量差（ILD）与相位线索。\n" +
        "• 重要限制：这是声学瞬态增强，不是 AI 语义识别，无法判断“这是敌人脚步还是关门/引擎声”；低于底噪或混音里已经不存在的声音无法恢复；听声辨位仍主要取决于游戏音效与耳机。\n" +
        "• 建议：先选“轻度”或“标准”，用较小音量做原声/增强对比；优先使用立体声耳机或扬声器。不同游戏/驱动的虚拟 7.1 环绕实现不同，请实际对比后再决定是否开启。\n" +
        "• 听力安全：长时间高音量或过强增益可能损伤听力；如果本身有听力困扰，请同时咨询专业医生或验配师。\n" +
        "\n" +
        "【FPS 场景预设】\n" +
        "• 轻度：保留更多原声动态，轻声最多约 +6 dB。\n" +
        "• 标准：均衡增强轻声，最多约 +9 dB（推荐先试这个）。\n" +
        "• 强力：轻声更突出，最多约 +12 dB。\n" +
        "• 潜行：更偏重轻脚步，峰值上限更严到 -2 dBFS。\n" +
        "\n" +
        "【FPS 声场态势（独立可选，默认关闭）】\n" +
        "• 声场态势和听声增强互不绑定。右侧“声场态势”开关默认关闭：关闭后只保留 FPS 听声增强，不运行识别模型、不显示雷达光点/事件；点击“态势设置”也可以开关，并可调整识别灵敏度、覆盖层透明度、大小和四角位置。\n" +
        "• 开启后，软件在同一路原始游戏采集上并行做两件事：① 瞬态听声增强后照常播放；② 把原始立体声送入本地声学模型，识别脚步 / 枪声并估计左右位置，在“声场态势”和“最近识别”里显示，也可另开透明覆盖层。\n" +
                "• 识别误报控制：默认“稳健”灵敏度（脚步 0.60 / 枪声 0.76）；均衡为 0.56 / 0.68，灵敏为 0.46 / 0.54。模型使用 CC0 素材与本机采集的《三角洲行动》枪声、脚步声重新训练；需连续 3 帧（脚步）/ 2 帧（枪声）达到阈值才报事件，同一帧只报更可信的一类，事件结束后有短暂冷却。真实游戏识别仍有误报、漏报可能，请以试听和实战校准为准。\n" +
        "• 覆盖层是置顶、鼠标穿透、不抢焦点的透明窗口，不进入任务栏；它只在“声场态势”开启、FPS 正在运行且透明覆盖层开关开启时出现。为不再和游戏争抢，检测到独占/无边框全屏游戏或全屏视频时，覆盖层会自动隐藏暂停，切回窗口化后自动恢复；任何普通 Windows 窗口都无法可靠盖住真正独占全屏，游戏请用窗口化或窗口化全屏。\n" +
        "• 识别模型用公开 CC0 授权的声音素材训练，并针对轻声脚步/枪声的短时能量、频谱和左右声道差异做判断，不是游戏内存读取、不是图像识别、不注入游戏、不联网。\n" +
        "• 方位限制：只估计左 / 中 / 右，不能可靠推断前后与高度；单声道音频会显示在中央；光点离中心的远近只表示响度/显著度，不是真实距离。\n" +
        "• 识别限制：声学识别仍有误报和漏报，尤其背景音乐、语音、载具、爆炸或虚拟 7.1 声可能干扰；它不能理解“语义”，低于底噪或混音里不存在的声音无法恢复。识别结果是辅助提示，不保证提高胜率，也不能替代听力诊断或助听设备；如果误报影响游戏，建议直接关闭“声场态势”或先选“稳健”。\n" +
        "\n" +
        "【常见问题】\n" +
        "问：要装驱动或虚拟声卡吗？\n" +
        "答：不用。软件使用 Windows 自带的系统回环采集（WASAPI loopback），只要系统里本来就有两个播放端点（例如扬声器 + 数字输出/显示器音频）。\n" +
        "\n" +
        "问：开始后某个程序没有声音或音量没有变化？\n" +
        "答：少数程序使用“独占模式”，或你手动指定了旧的播放设备，可能绕过系统默认输出。请改用默认输出/共享模式，或重新打开该程序。浏览器、Windows 媒体播放器、PotPlayer、VLC、常见游戏通常重新打开即可。\n" +
        "\n" +
        "问：切换后延迟有多大？\n" +
        "答：观影模式约 0.08–0.12 秒，口型可能略滞后；FPS 模式采用更短的采集/输出缓冲和 2 ms 前视，处理链路延迟约 0.04–0.08 秒，实际取决于声卡驱动与系统负载。识别与覆盖层与音频并行刷新，不会额外增加声音播放延迟。\n" +
        "\n" +
        "问：FPS 态势识别的数据来自哪里？\n" +
        "答：识别器只读取软件自己的系统回环采集（也就是正在播放的游戏声），不读取游戏内存、不抓屏、不模拟键鼠。训练素材均为公开 CC0 授权，详细来源、许可见发布包附带的《数据来源与许可》文档和仓库说明。\n" +
        "\n" +
        "问：FPS 模式能保证听声辨位或提升胜率吗？\n" +
        "答：不能保证。它能改善轻声脚步、远处枪声等短促声音的可听度，但不会创造原声里没有的信息，也不是语义识别；听声辨位还需要合适的耳机、游戏音频设置和练习。\n" +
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
            Text = "CineBalance 影音听感增强 v1.2.1 · 所有处理均在本机完成",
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
