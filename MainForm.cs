using System.Drawing;
using System.Windows.Forms;
using CineBalance.Audio;
using CineBalance.Controls;

namespace CineBalance;

public sealed class MainForm : Form
{
    private readonly AudioEngine _engine = new();
    private readonly AppSettings _settings;
    private readonly ToolTip _tips = new();
    private readonly System.Windows.Forms.Timer _tickTimer = new() { Interval = 80 };
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 700 };

    private readonly ModernButton _startButton = new();
    private readonly ModernButton _settingsButton = new();
    private readonly ModernButton _helpButton = new();
    private readonly ModernButton _resetButton = new();
    private readonly ModernButton _movieModeButton = new();
    private readonly ModernButton _fpsModeButton = new();
    private readonly StatusBadge _statusBadge = new();

    private readonly PresetButton[] _presetButtons = new PresetButton[Presets.All.Length];
    private readonly SliderRow _strengthRow = new();
    private readonly SliderRow _clarityRow = new();
    private readonly SliderRow _volumeRow = new();
    private readonly SliderRow _ceilingRow = new();
    private readonly ToggleSwitch _bypassToggle = new();

    private readonly RoundPanel _radarCard = new();
    private readonly RoundPanel _eventsCard = new();
    private readonly RadarPreviewControl _radarPreview = new();
    private readonly EventListControl _eventList = new();
    private readonly ToggleSwitch _awarenessToggle = new();
    private readonly Label _lblAwarenessState = new();
    private Label _lblAwarenessNote = new();
    private Label _lblEventsCaption = new();
    private readonly ToggleSwitch _overlayToggle = new();
    private readonly ModernButton _awarenessSettingsButton = new();
    private readonly Label _lblVersion = new();
    private readonly OverlayForm _overlay;

    private readonly LevelMeter _meterIn = new();
    private readonly LevelMeter _meterOut = new();
    private readonly Label _lblDevice = new();
    private readonly Label _lblInDb = new();
    private readonly Label _lblOutDb = new();
    private readonly Label _lblGain = new();
    private readonly Label _lblLimiter = new();
    private readonly Label _lblLatency = new();
    private readonly Label _lblStatusDetail = new();
    private Label _lblHeroTitle = new();
    private Label _lblHeroSubtitle = new();
    private Label _lblGainCaption = new();
    private Label _lblTips = new();
    private Label _lblTipsFooter = new();
    private Label _lblFooterHint = new();

    private Image? _appIconImage;
    private bool _syncingUi;
    private bool _busy;
    private string _busyText = "";
    private bool _faultHandled;
    private bool _closeRequested;

    public MainForm()
    {
        _settings = AppSettings.Load();

        Text = "CineBalance 影音听感增强";
        Font = Theme.FontBody;
        BackColor = Theme.Background;
        ForeColor = Theme.TextPrimary;
        ClientSize = new Size(1000, 700);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;

        BuildUi();
        _overlay = new OverlayForm(_settings)
        {
            EventsProvider = () => _engine.GetAwarenessEvents(),
            IsListeningProvider = () => !_busy && _settings.AwarenessEnabled && _engine.State == EngineState.Running && _settings.Mode == ProcessingMode.Fps
        };
        WireEvents();
        LoadControlsFromSettings();

        _tickTimer.Tick += OnTick;
        _saveTimer.Tick += (s, e) => { _saveTimer.Stop(); SaveSettingsNow(); };
        _tickTimer.Start();
        UpdateUiState();
    }

    // ------------------------------------------------------------------ UI 构建
    private static Label MakeLabel(string text, Font font, Color color, Color back, Point location, Size? size = null, ContentAlignment align = ContentAlignment.MiddleLeft)
    {
        var l = new Label
        {
            Text = text,
            Font = font,
            ForeColor = color,
            BackColor = back,
            Location = location,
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

    private void BuildUi()
    {
        // ---------------- 顶部栏 ----------------
        var iconBox = new PictureBox
        {
            Location = new Point(18, 14),
            Size = new Size(44, 44),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Theme.Background,
            TabStop = false
        };
        try
        {
            using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("CineBalance.app.ico");
            if (stream != null)
            {
                using var icon = new Icon(stream, 64, 64);
                _appIconImage = icon.ToBitmap();
                iconBox.Image = _appIconImage;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("加载应用图标失败", ex);
        }
        Controls.Add(iconBox);

        Controls.Add(MakeLabel("CineBalance 影音听感增强", Theme.FontH2, Theme.TextPrimary, Theme.Background, new Point(72, 13)));
        Controls.Add(MakeLabel("电影对白增强 · FPS 听声 · 可选声场态势 · 峰值保护", Theme.FontSmall, Theme.TextSecondary, Theme.Background, new Point(72, 38)));

        _helpButton.Text = "使用帮助";
        _helpButton.Filled = false;
        _helpButton.Font = Theme.FontSmall;
        _helpButton.BackColor = Theme.Background;
        _helpButton.CornerRadius = 9;
        _helpButton.Location = new Point(630, 18);
        _helpButton.Size = new Size(72, 32);
        Controls.Add(_helpButton);

        _settingsButton.Text = "高级设置";
        _settingsButton.Filled = false;
        _settingsButton.Font = Theme.FontSmall;
        _settingsButton.BackColor = Theme.Background;
        _settingsButton.CornerRadius = 9;
        _settingsButton.Location = new Point(708, 18);
        _settingsButton.Size = new Size(84, 32);
        Controls.Add(_settingsButton);

        _statusBadge.BackColor = Theme.Background;
        _statusBadge.Location = new Point(802, 18);
        _statusBadge.Size = new Size(180, 32);
        Controls.Add(_statusBadge);

        // ---------------- Hero ----------------
        _lblHeroTitle = MakeLabel("对白听得清，大片不炸耳", Theme.FontH1, Theme.TextPrimary, Theme.Background, new Point(18, 76));
        _lblHeroSubtitle = MakeLabel("实时平衡电影音轨：轻声对白自动抬高，爆炸枪声自动压住，峰值严格限幅。", Theme.FontBody, Theme.TextSecondary, Theme.Background, new Point(20, 116));
        Controls.Add(_lblHeroTitle);
        Controls.Add(_lblHeroSubtitle);

        Controls.Add(MakeLabel("模式", Theme.FontSmall, Theme.TextMuted, Theme.Background, new Point(486, 80), new Size(40, 34), ContentAlignment.MiddleRight));
        ConfigureModeButton(_movieModeButton, "观影模式", new Point(532, 78));
        ConfigureModeButton(_fpsModeButton, "FPS 听声", new Point(638, 78));
        Controls.Add(_movieModeButton);
        Controls.Add(_fpsModeButton);

        _startButton.Text = "开始影院模式";
        _startButton.Font = Theme.FontButtonBig;
        _startButton.Filled = true;
        _startButton.AccentColor = Theme.Accent;
        _startButton.BackColor = Theme.Background;
        _startButton.CornerRadius = 14;
        _startButton.Location = new Point(772, 80);
        _startButton.Size = new Size(210, 50);
        Controls.Add(_startButton);

        // ---------------- 左列：场景预设 ----------------
        var presetCard = new RoundPanel
        {
            Location = new Point(18, 148),
            Size = new Size(612, 142),
            BackColor = Theme.Card
        };
        presetCard.Controls.Add(MakeLabel("场景预设", Theme.FontH2, Theme.TextPrimary, Theme.Card, new Point(18, 12)));
        presetCard.Controls.Add(MakeLabel("一键切换 · 也可手动微调", Theme.FontTiny, Theme.TextMuted, Theme.Card, new Point(300, 14), new Size(294, 22), ContentAlignment.MiddleRight));
        for (int i = 0; i < Presets.All.Length; i++)
        {
            var p = Presets.All[i];
            var b = new PresetButton
            {
                Title = p.Name,
                Subtitle = p.Description,
                BackColor = Theme.Card,
                Location = new Point(18 + i * 146, 46),
                Size = new Size(136, 84),
                Tag = i
            };
            _presetButtons[i] = b;
            presetCard.Controls.Add(b);
        }
        Controls.Add(presetCard);

        // ---------------- 左列：精细调节 ----------------
        var tuneCard = new RoundPanel
        {
            Location = new Point(18, 302),
            Size = new Size(612, 344),
            BackColor = Theme.Card
        };
        tuneCard.Controls.Add(MakeLabel("精细调节", Theme.FontH2, Theme.TextPrimary, Theme.Card, new Point(18, 12)));

        _resetButton.Text = "恢复推荐值";
        _resetButton.Filled = false;
        _resetButton.Font = Theme.FontSmall;
        _resetButton.BackColor = Theme.Card;
        _resetButton.CornerRadius = 8;
        _resetButton.Location = new Point(486, 9);
        _resetButton.Size = new Size(108, 28);
        tuneCard.Controls.Add(_resetButton);

        SetupRow(_strengthRow, "平衡强度", 0.0, 1.0, 0.01, Presets.Standard.Strength, 48);
        SetupRow(_clarityRow, "对白清晰度", 0.0, 1.0, 0.01, Presets.Standard.Clarity, 108);
        SetupRow(_volumeRow, "整体音量", -18.0, 6.0, 0.5, 0.0, 168);
        SetupRow(_ceilingRow, "峰值上限", -12.0, -0.2, 0.1, Presets.Standard.CeilingDb, 228);

        foreach (var row in AllRows())
        {
            tuneCard.Controls.Add(row);
        }

        _bypassToggle.Text = "原声对比（临时旁路）";
        _bypassToggle.BackColor = Theme.Card;
        _bypassToggle.Location = new Point(18, 300);
        _bypassToggle.Size = new Size(300, 28);
        tuneCard.Controls.Add(_bypassToggle);
        tuneCard.Controls.Add(MakeLabel("开启后直接输出未处理声音", Theme.FontTiny, Theme.TextMuted, Theme.Card, new Point(326, 302), new Size(268, 24), ContentAlignment.MiddleRight));
        Controls.Add(tuneCard);

        // ---------------- 右列：实时状态 ----------------
        var statusCard = new RoundPanel
        {
            Location = new Point(646, 148),
            Size = new Size(336, 286),
            BackColor = Theme.Card
        };
        statusCard.Controls.Add(MakeLabel("实时状态", Theme.FontH2, Theme.TextPrimary, Theme.Card, new Point(18, 12)));
        statusCard.Controls.Add(MakeLabel("设备链路", Theme.FontTiny, Theme.TextMuted, Theme.Card, new Point(18, 40)));

        ConfigureValueLabel(_lblDevice, Theme.FontBody, Theme.TextSecondary, new Rectangle(18, 56, 300, 22));
        statusCard.Controls.Add(_lblDevice);

        statusCard.Controls.Add(MakeLabel("输入 · 处理前", Theme.FontSmall, Theme.TextSecondary, Theme.Card, new Point(18, 86)));
        ConfigureValueLabel(_lblInDb, Theme.FontSmallBold, Theme.TextPrimary, new Rectangle(180, 85, 138, 22), ContentAlignment.MiddleRight);
        statusCard.Controls.Add(_lblInDb);

        _meterIn.BackColor = Theme.Card;
        _meterIn.Location = new Point(18, 110);
        _meterIn.Size = new Size(300, 10);
        statusCard.Controls.Add(_meterIn);

        statusCard.Controls.Add(MakeLabel("输出 · 处理后", Theme.FontSmall, Theme.TextSecondary, Theme.Card, new Point(18, 132)));
        ConfigureValueLabel(_lblOutDb, Theme.FontSmallBold, Theme.TextPrimary, new Rectangle(180, 131, 138, 22), ContentAlignment.MiddleRight);
        statusCard.Controls.Add(_lblOutDb);

        _meterOut.BackColor = Theme.Card;
        _meterOut.Location = new Point(18, 156);
        _meterOut.Size = new Size(300, 10);
        statusCard.Controls.Add(_meterOut);

        _lblGainCaption = MakeLabel("平衡增益", Theme.FontTiny, Theme.TextMuted, Theme.Card, new Point(18, 184));
        statusCard.Controls.Add(_lblGainCaption);
        statusCard.Controls.Add(MakeLabel("限幅器", Theme.FontTiny, Theme.TextMuted, Theme.Card, new Point(121, 184)));
        statusCard.Controls.Add(MakeLabel("缓冲", Theme.FontTiny, Theme.TextMuted, Theme.Card, new Point(224, 184)));

        ConfigureValueLabel(_lblGain, Theme.FontValue, Theme.Accent, new Rectangle(18, 202, 98, 26));
        ConfigureValueLabel(_lblLimiter, Theme.FontValue, Theme.AccentBlue, new Rectangle(121, 202, 98, 26));
        ConfigureValueLabel(_lblLatency, Theme.FontValue, Theme.TextPrimary, new Rectangle(224, 202, 94, 26));
        statusCard.Controls.Add(_lblGain);
        statusCard.Controls.Add(_lblLimiter);
        statusCard.Controls.Add(_lblLatency);

        ConfigureValueLabel(_lblStatusDetail, Theme.FontTiny, Theme.TextSecondary, new Rectangle(18, 242, 300, 26));
        statusCard.Controls.Add(_lblStatusDetail);
        Controls.Add(statusCard);

        // ---------------- 右列：使用提示 ----------------
        var tipsCard = new RoundPanel
        {
            Location = new Point(646, 446),
            Size = new Size(336, 200),
            BackColor = Theme.Card
        };
        tipsCard.Controls.Add(MakeLabel("使用提示", Theme.FontH2, Theme.TextPrimary, Theme.Card, new Point(18, 12)));
        _lblTips = MakeLabel(
            "• 开始前先确认 Windows 正在使用你想听的扬声器或耳机。\n" +
            "• 开始后若视频无声：暂停再播放，或重开视频。\n" +
            "• 设备自动选择不对时，可在“高级设置”中指定。\n" +
            "• 停止或异常退出会恢复默认播放设备与桥接音量。\n" +
            "• 纯本地处理：不录音、不联网、无需安装驱动。",
            Theme.FontSmall, Theme.TextSecondary, Theme.Card, new Point(18, 44), new Size(300, 116));
        _lblTips.TextAlign = ContentAlignment.TopLeft;
        tipsCard.Controls.Add(_lblTips);
        _lblTipsFooter = MakeLabel("提示：处理延迟约 0.08–0.12 秒，口型可能略滞后。", Theme.FontTiny, Theme.TextMuted, Theme.Card, new Point(18, 166), new Size(300, 20));
        tipsCard.Controls.Add(_lblTipsFooter);
        Controls.Add(tipsCard);

        // ---------------- 第三列：FPS 声场态势（仅 FPS 模式显示）----------------
        _radarCard.Location = new Point(998, 148);
        _radarCard.Size = new Size(300, 286);
        _radarCard.BackColor = Theme.Card;
        _radarCard.Controls.Add(MakeLabel("声场态势", Theme.FontH2, Theme.TextPrimary, Theme.Card, new Point(16, 12)));
        _radarCard.Controls.Add(MakeLabel("FPS 态势感知", Theme.FontTiny, Theme.TextMuted, Theme.Card, new Point(160, 14), new Size(124, 22), ContentAlignment.MiddleRight));
        _radarPreview.BackColor = Theme.Card;
        _radarPreview.Location = new Point(12, 36);
        _radarPreview.Size = new Size(276, 140);
        _radarCard.Controls.Add(_radarPreview);

        _awarenessToggle.Text = "声场态势";
        _awarenessToggle.Font = Theme.FontSmall;
        _awarenessToggle.BackColor = Theme.Card;
        _awarenessToggle.Location = new Point(16, 180);
        _awarenessToggle.Size = new Size(158, 28);
        _radarCard.Controls.Add(_awarenessToggle);

        _awarenessSettingsButton.Text = "态势设置";
        _awarenessSettingsButton.Filled = false;
        _awarenessSettingsButton.Font = Theme.FontSmall;
        _awarenessSettingsButton.BackColor = Theme.Card;
        _awarenessSettingsButton.CornerRadius = 8;
        _awarenessSettingsButton.Location = new Point(186, 178);
        _awarenessSettingsButton.Size = new Size(98, 30);
        _radarCard.Controls.Add(_awarenessSettingsButton);

        _overlayToggle.Text = "透明覆盖层";
        _overlayToggle.Font = Theme.FontSmall;
        _overlayToggle.BackColor = Theme.Card;
        _overlayToggle.Location = new Point(16, 210);
        _overlayToggle.Size = new Size(144, 26);
        _radarCard.Controls.Add(_overlayToggle);

        ConfigureValueLabel(_lblAwarenessState, Theme.FontTiny, Theme.TextMuted, new Rectangle(162, 212, 122, 22), ContentAlignment.MiddleRight);
        _lblAwarenessState.BackColor = Theme.Card;
        _lblAwarenessState.Text = "已关闭";
        _radarCard.Controls.Add(_lblAwarenessState);

        _lblAwarenessNote = MakeLabel("关闭时只保留听声增强，不运行识别。", Theme.FontTiny, Theme.TextMuted, Theme.Card, new Point(16, 240), new Size(268, 32));
        _lblAwarenessNote.TextAlign = ContentAlignment.TopLeft;
        _radarCard.Controls.Add(_lblAwarenessNote);
        Controls.Add(_radarCard);

        _eventsCard.Location = new Point(998, 446);
        _eventsCard.Size = new Size(300, 200);
        _eventsCard.BackColor = Theme.Card;
        _eventsCard.Controls.Add(MakeLabel("最近识别", Theme.FontH2, Theme.TextPrimary, Theme.Card, new Point(16, 12)));
        _lblEventsCaption = MakeLabel("态势关闭", Theme.FontTiny, Theme.TextMuted, Theme.Card, new Point(146, 14), new Size(138, 22), ContentAlignment.MiddleRight);
        _eventsCard.Controls.Add(_lblEventsCaption);
        _eventList.BackColor = Theme.Card;
        _eventList.Location = new Point(12, 38);
        _eventList.Size = new Size(276, 154);
        _eventsCard.Controls.Add(_eventList);
        Controls.Add(_eventsCard);

        // ---------------- 页脚 ----------------
        _lblFooterHint = MakeLabel("提示：请让播放器使用系统默认音频输出；独占模式或手动指定旧设备的播放器可能绕过本软件。", Theme.FontTiny, Theme.TextMuted, Theme.Background, new Point(18, 658), new Size(780, 22));
        Controls.Add(_lblFooterHint);
        ConfigureValueLabel(_lblVersion, Theme.FontTiny, Theme.TextMuted, new Rectangle(850, 658, 132, 22), ContentAlignment.MiddleRight);
        _lblVersion.BackColor = Theme.Background;
        _lblVersion.Text = "CineBalance v1.2.1";
        Controls.Add(_lblVersion);
    }

    private void SetupRow(SliderRow row, string title, double min, double max, double step, double defaultValue, int y)
    {
        row.Title = title;
        row.BackColor = Theme.Card;
        row.Location = new Point(18, y);
        row.Size = new Size(576, 58);
        row.Slider.BackColor = Theme.Card;
        row.Slider.Minimum = min;
        row.Slider.Maximum = max;
        row.Slider.Step = step;
        row.Slider.DefaultValue = defaultValue;
    }

    private static void ConfigureModeButton(ModernButton button, string text, Point location)
    {
        button.Text = text;
        button.Font = Theme.FontBodyBold;
        button.Filled = false;
        button.AccentColor = Theme.Accent;
        button.BackColor = Theme.Background;
        button.CornerRadius = 10;
        button.Location = location;
        button.Size = new Size(100, 34);
    }

    private IEnumerable<SliderRow> AllRows()
    {
        yield return _strengthRow;
        yield return _clarityRow;
        yield return _volumeRow;
        yield return _ceilingRow;
    }

    private static void ConfigureValueLabel(Label l, Font font, Color color, Rectangle bounds, ContentAlignment align = ContentAlignment.MiddleLeft)
    {
        l.AutoSize = false;
        l.Font = font;
        l.ForeColor = color;
        l.BackColor = Theme.Card;
        l.Bounds = bounds;
        l.TextAlign = align;
        l.UseMnemonic = false;
        l.TabStop = false;
    }

    private void WireEvents()
    {
        _startButton.Click += OnStartStopClicked;
        _settingsButton.Click += OnSettingsClicked;
        _helpButton.Click += OnHelpClicked;
        _resetButton.Click += (s, e) => ResetCurrentPreset();
        _movieModeButton.Click += (s, e) => SwitchMode(ProcessingMode.Movie);
        _fpsModeButton.Click += (s, e) => SwitchMode(ProcessingMode.Fps);
        _bypassToggle.CheckedChanged += OnBypassChanged;
        _awarenessToggle.CheckedChanged += OnAwarenessToggleChanged;
        _overlayToggle.CheckedChanged += OnOverlayToggleChanged;
        _awarenessSettingsButton.Click += OnAwarenessSettingsClicked;

        foreach (var b in _presetButtons)
            b.Click += OnPresetClicked;

        foreach (var row in AllRows())
            row.ValueChanged += OnSliderValueChanged;

        _tips.AutoPopDelay = 15000;
        _tips.InitialDelay = 400;
        _tips.ReshowDelay = 120;
        _tips.ShowAlways = true;
        _tips.SetToolTip(_helpButton, "查看使用说明、原理与常见问题。");
        _tips.SetToolTip(_bypassToggle, "临时旁路全部音效处理，直接播放原始声音，方便 A/B 对比。");
        _tips.SetToolTip(_awarenessToggle, "声场态势独立总开关：关闭后只保留 FPS 听声增强，不运行识别，也不显示雷达与覆盖层。");
        _tips.SetToolTip(_overlayToggle, "仅在声场态势开启后有效：显示置顶、鼠标穿透的 3D 声场覆盖层；检测到全屏游戏会自动隐藏暂停。");
        _tips.SetToolTip(_awarenessSettingsButton, "独立开关声场态势，调整识别灵敏度、覆盖层透明度、大小和位置。");
    }

    // ------------------------------------------------------------------ 设置与预设
    private void LoadControlsFromSettings()
    {
        _syncingUi = true;
        if (_settings.Mode == ProcessingMode.Fps)
        {
            _strengthRow.Slider.Value = _settings.FootstepBoost;
            _clarityRow.Slider.Value = _settings.GunshotBoost;
            _volumeRow.Slider.Value = _settings.FpsVolumeDb;
            _ceilingRow.Slider.Value = _settings.FpsCeilingDb;
        }
        else
        {
            _strengthRow.Slider.Value = _settings.Strength;
            _clarityRow.Slider.Value = _settings.Clarity;
            _volumeRow.Slider.Value = _settings.VolumeDb;
            _ceilingRow.Slider.Value = _settings.CeilingDb;
        }
        _syncingUi = false;
        ApplyModeCopy();
        UpdateAwarenessControls();
        UpdateValueLabels();
        UpdatePresetSelection();
    }

    private void SwitchMode(ProcessingMode mode)
    {
        if (_busy || _engine.State != EngineState.Stopped || _settings.Mode == mode) return;
        _settings.Mode = mode;
        LoadControlsFromSettings();
        UpdateUiState();
        DebounceSave();
        AppLog.Write(mode == ProcessingMode.Fps ? "切换工作模式：FPS 听声（态势为独立开关）" : "切换工作模式：观影模式");
    }

    private void ResetCurrentPreset()
    {
        if (_busy) return;
        if (_settings.Mode == ProcessingMode.Fps) ApplyFpsPreset(FpsPresets.Standard);
        else ApplyPreset(Presets.Standard);
    }

    private void ApplyModeCopy()
    {
        bool fps = _settings.Mode == ProcessingMode.Fps;
        if (fps)
        {
            _lblHeroTitle.Text = "听清脚步，看清方向";
            _lblHeroSubtitle.Text = "放大轻声脚步与远处枪声的短促瞬态；声场态势为独立开关，默认关闭，可随时单独开启或关掉。";
            _strengthRow.Title = "脚步增强";
            _clarityRow.Title = "远处枪声增强";
            _lblGainCaption.Text = "瞬态增益";
            _lblTips.Text =
                "• 放大轻声脚步、落地与远处枪声的短促瞬态。\n" +
                "• 声场态势为独立开关，默认关闭；关闭时只做听声增强。\n" +
                "• 开启后识别原始采集并在右侧显示 3D 声场与事件。\n" +
                "• 方向同增益同延迟（建议戴耳机）；只估计左右，不读语义。\n" +
                "• 纯本地处理：不录音、不联网、不注入游戏。";
            _lblTipsFooter.Text = "提示：FPS 延迟约 0.04–0.08 秒；识别有误报可能。";
            _lblFooterHint.Text = "提示：游戏与语音软件应使用系统默认输出；声场态势默认关闭；覆盖层检测到全屏游戏会自动暂停，窗口化时显示。";
            _startButton.Text = "开始 FPS 模式";
            _tips.SetToolTip(_startButton, "启动/停止 FPS 模式（听声增强 + 态势识别与覆盖层）。开始时系统默认播放设备会临时切换到桥接设备，停止时自动恢复。");
            _tips.SetToolTip(_settingsButton, "手动指定最终播放设备与桥接设备（下次启动当前模式时生效）。");
            _tips.SetToolTip(_movieModeButton, "电影/剧集：动态平衡对白与爆炸，改善忽大忽小。");
            _tips.SetToolTip(_fpsModeButton, "FPS 游戏：听声增强 + 可选声场态势（独立开关）；需先停止当前模式才能切换。");
            SetRowTip(_strengthRow, "越高，越能把轻声脚步、落地等低频瞬态从底噪中抬出来。双击滑块恢复推荐值。");
            SetRowTip(_clarityRow, "越高，越能把远处枪声、换弹、金属撞击等高频瞬态抬出来。双击滑块恢复推荐值。");
            SetRowTip(_volumeRow, "在处理后的声音上整体增减音量。建议先用较小音量试听。");
            SetRowTip(_ceilingRow, "输出峰值上限（dBFS）。越接近 0 上限越高；数值越负越安全。");
            _tips.SetToolTip(_resetButton, "恢复 FPS“标准”预设的推荐参数。");
            _strengthRow.Slider.DefaultValue = FpsPresets.Standard.FootstepBoost;
            _clarityRow.Slider.DefaultValue = FpsPresets.Standard.GunshotBoost;
            _volumeRow.Slider.DefaultValue = FpsPresets.Standard.VolumeDb;
            _ceilingRow.Slider.DefaultValue = FpsPresets.Standard.CeilingDb;
        }
        else
        {
            _lblHeroTitle.Text = "对白听得清，大片不炸耳";
            _lblHeroSubtitle.Text = "实时平衡电影音轨：轻声对白自动抬高，爆炸枪声自动压住，峰值严格限幅。";
            _strengthRow.Title = "平衡强度";
            _clarityRow.Title = "对白清晰度";
            _lblGainCaption.Text = "平衡增益";
            _lblTips.Text =
                "• 开始前先确认 Windows 正在使用你想听的扬声器或耳机。\n" +
                "• 开始后若视频无声：暂停再播放，或重开视频。\n" +
                "• 设备自动选择不对时，可在“高级设置”中指定。\n" +
                "• 停止或异常退出会恢复默认播放设备与桥接音量。\n" +
                "• 纯本地处理：不录音、不联网、无需安装驱动。";
            _lblTipsFooter.Text = "提示：处理延迟约 0.08–0.12 秒，口型可能略滞后。";
            _lblFooterHint.Text = "提示：请让播放器使用系统默认音频输出；独占模式或手动指定旧设备的播放器可能绕过本软件。";
            _startButton.Text = "开始影院模式";
            _tips.SetToolTip(_startButton, "启动/停止影院模式。开始时系统默认播放设备会临时切换到桥接设备，停止时自动恢复。");
            _tips.SetToolTip(_settingsButton, "手动指定最终播放设备与桥接设备（下次启动当前模式时生效）。");
            _tips.SetToolTip(_movieModeButton, "电影/剧集：动态平衡对白与爆炸，改善忽大忽小。");
            _tips.SetToolTip(_fpsModeButton, "FPS 游戏：听声增强 + 可选声场态势（独立开关）；需先停止当前模式才能切换。");
            SetRowTip(_strengthRow, "越高，轻声对白抬得越多，大场面压得越紧。双击滑块可恢复推荐值。");
            SetRowTip(_clarityRow, "提升人声临场感频段，让台词更靠前。");
            SetRowTip(_volumeRow, "在处理后的声音上整体增减音量；深夜观看可适当调低。");
            SetRowTip(_ceilingRow, "输出峰值上限（dBFS）。越接近 0 上限越高；数值越负越安全。");
            _tips.SetToolTip(_resetButton, "恢复观影“标准”预设的推荐参数。");
            _strengthRow.Slider.DefaultValue = Presets.Standard.Strength;
            _clarityRow.Slider.DefaultValue = Presets.Standard.Clarity;
            _volumeRow.Slider.DefaultValue = Presets.Standard.VolumeDb;
            _ceilingRow.Slider.DefaultValue = Presets.Standard.CeilingDb;
        }

        for (int i = 0; i < _presetButtons.Length; i++)
        {
            _presetButtons[i].Title = fps ? FpsPresets.All[i].Name : Presets.All[i].Name;
            _presetButtons[i].Subtitle = fps ? FpsPresets.All[i].Description : Presets.All[i].Description;
        }
        _movieModeButton.Filled = !fps;
        _fpsModeButton.Filled = fps;
        _movieModeButton.Invalidate();
        _fpsModeButton.Invalidate();
        ApplyWindowLayout();
    }

    /// <summary>按工作模式切换窗口宽度：FPS 模式多出雷达与事件第三列。</summary>
    private void ApplyWindowLayout()
    {
        bool fps = _settings.Mode == ProcessingMode.Fps;
        _radarCard.Visible = fps;
        _eventsCard.Visible = fps;
        int targetWidth = fps ? 1316 : 1000;
        _lblVersion.Location = new Point(targetWidth - 150, 658);
        _lblFooterHint.Size = new Size(fps ? 1080 : 780, 22);
        if (ClientSize.Width == targetWidth) return;

        int centerX = Left + Width / 2;
        int centerY = Top + Height / 2;
        ClientSize = new Size(targetWidth, 700);
        if (Visible && IsHandleCreated)
        {
            var area = Screen.FromControl(this).WorkingArea;
            int x = Math.Clamp(centerX - Width / 2, area.Left, Math.Max(area.Left, area.Right - Width));
            int y = Math.Clamp(centerY - Height / 2, area.Top, Math.Max(area.Top, area.Bottom - Height));
            Location = new Point(x, y);
            Invalidate(true);
        }
    }

    private void UpdateAwarenessControls()
    {
        _syncingUi = true;
        _awarenessToggle.Checked = _settings.AwarenessEnabled;
        _overlayToggle.Checked = _settings.OverlayEnabled;
        _syncingUi = false;
        _radarPreview.SetAwarenessState(_settings.AwarenessEnabled);
        _eventList.SetAwarenessState(_settings.AwarenessEnabled);
        _lblEventsCaption.Text = _settings.AwarenessEnabled ? "最新 3 条 · 实时刷新" : "态势关闭";
        var th = AppSettings.ThresholdsForSensitivity(_settings.AwarenessSensitivity);
        string level = _settings.AwarenessSensitivity switch { 0 => "稳健", 2 => "灵敏", _ => "均衡" };
        _tips.SetToolTip(_settingsButton, "手动指定最终播放设备与桥接设备（下次启动当前模式时生效）。");
        _tips.SetToolTip(_awarenessSettingsButton,
            $"声场态势总开关：{(_settings.AwarenessEnabled ? "开" : "关")}；识别灵敏度：{level}（脚步阈值 {th.Step:0.00} / 枪声阈值 {th.Gun:0.00}）。\n点击调整独立开关、灵敏度、覆盖层透明度、大小与位置。");
        RefreshAwarenessStatus();
    }

    /// <summary>刷新第三列的态势状态（不重建控件、不做昂贵绘制，适合在 80ms 定时器中调用）。</summary>
    private void RefreshAwarenessStatus()
    {
        if (IsDisposed || Disposing) return;
        bool master = _settings.AwarenessEnabled;
        bool fps = _settings.Mode == ProcessingMode.Fps;
        bool running = _engine.State == EngineState.Running && fps;
        string text;
        Color color;
        string note;
        if (!master)
        {
            text = "已关闭";
            color = Theme.TextMuted;
            note = "关闭时只保留听声增强，不运行识别。";
        }
        else if (!running)
        {
            text = "已启用";
            color = Theme.AccentBlue;
            note = "开始 FPS 听声后运行识别并显示雷达。";
        }
        else if (!_settings.OverlayEnabled)
        {
            text = "识别中";
            color = Theme.Accent;
            note = "透明覆盖层已关闭；识别仅在内存中运行。";
        }
        else if (_overlay.Suspended)
        {
            text = "全屏暂停";
            color = Theme.Amber;
            note = "检测到全屏游戏/视频：覆盖层已自动隐藏，切回窗口化自动恢复。";
        }
        else
        {
            text = "运行中";
            color = Theme.Accent;
            note = "覆盖层只在窗口化时显示；全屏游戏自动隐藏，不抢焦点。";
        }
        if (_lblAwarenessState.Text != text) _lblAwarenessState.Text = text;
        if (_lblAwarenessState.ForeColor != color) _lblAwarenessState.ForeColor = color;
        if (_lblAwarenessNote.Text != note) _lblAwarenessNote.Text = note;
    }

    private void OnAwarenessToggleChanged(object? sender, EventArgs e)
    {
        if (_syncingUi) return;
        _settings.AwarenessEnabled = _awarenessToggle.Checked;
        DebounceSave();
        if (!_settings.AwarenessEnabled) ClearAwarenessView();
        PushLiveSettings();
        UpdateAwarenessControls();
        UpdateUiState();
        AppLog.Write(_settings.AwarenessEnabled ? "声场态势：开启" : "声场态势：关闭（仅保留听声增强）");
    }

    private void OnOverlayToggleChanged(object? sender, EventArgs e)
    {
        if (_syncingUi) return;
        _settings.OverlayEnabled = _overlayToggle.Checked;
        DebounceSave();
        UpdateAwarenessControls();
        UpdateUiState();
        AppLog.Write(_overlayToggle.Checked ? "游戏覆盖层：开启" : "游戏覆盖层：关闭");
    }

    private void OnAwarenessSettingsClicked(object? sender, EventArgs e)
    {
        if (_busy) return;
        using var dlg = new AwarenessSettingsForm(_settings);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        dlg.ApplyTo(_settings);
        SaveSettingsNow();
        UpdateAwarenessControls();
        PushLiveSettings();
        try { _overlay.ApplySettings(); } catch (Exception ex) { AppLog.Error("更新覆盖层设置失败", ex); }
        UpdateUiState();
        _overlay.RefreshNow();
        AppLog.Write($"态势设置已更新：态势={(_settings.AwarenessEnabled ? "开" : "关")}，灵敏度={_settings.AwarenessSensitivity}，覆盖层={(_settings.OverlayEnabled ? "开" : "关")}，透明度={_settings.OverlayOpacityPercent}%，大小={_settings.OverlaySize}，角落={_settings.OverlayCorner}");
    }

    private void SyncOverlayVisibility()
    {
        if (IsDisposed || Disposing) return;
        bool show = !_busy
                    && _settings.Mode == ProcessingMode.Fps
                    && _settings.AwarenessEnabled
                    && _settings.OverlayEnabled
                    && _engine.State == EngineState.Running;
        try
        {
            if (show) _overlay.ShowOverlay();
            else _overlay.HideOverlay();
        }
        catch (Exception ex)
        {
            AppLog.Error("切换游戏覆盖层失败", ex);
        }
    }

    private void ClearAwarenessView()
    {
        long now = Environment.TickCount64;
        _radarPreview.SetFrame(new List<SoundEvent>(), now);
        _eventList.SetFrame(new List<SoundEvent>(), now);
    }

    private void SetRowTip(SliderRow row, string text)
    {
        _tips.SetToolTip(row, text);
        _tips.SetToolTip(row.Slider, text);
    }

    private void OnPresetClicked(object? sender, EventArgs e)
    {
        if (_busy) return;
        if (sender is PresetButton b && b.Tag is int idx && idx >= 0 && idx < _presetButtons.Length)
        {
            if (_settings.Mode == ProcessingMode.Fps) ApplyFpsPreset(FpsPresets.All[idx]);
            else ApplyPreset(Presets.All[idx]);
        }
    }

    private void ApplyPreset(Preset p)
    {
        if (_busy || _settings.Mode != ProcessingMode.Movie) return;
        _settings.ApplyPreset(p);
        _syncingUi = true;
        _strengthRow.Slider.Value = p.Strength;
        _clarityRow.Slider.Value = p.Clarity;
        _volumeRow.Slider.Value = p.VolumeDb;
        _ceilingRow.Slider.Value = p.CeilingDb;
        _syncingUi = false;
        UpdateValueLabels();
        UpdatePresetSelection();
        DebounceSave();
        AppLog.Write($"应用预设：{p.Name}");
        PushLiveSettings();
    }

    private void ApplyFpsPreset(FpsPreset p)
    {
        if (_busy || _settings.Mode != ProcessingMode.Fps) return;
        _settings.ApplyFpsPreset(p);
        _syncingUi = true;
        _strengthRow.Slider.Value = p.FootstepBoost;
        _clarityRow.Slider.Value = p.GunshotBoost;
        _volumeRow.Slider.Value = p.VolumeDb;
        _ceilingRow.Slider.Value = p.CeilingDb;
        _syncingUi = false;
        UpdateValueLabels();
        UpdatePresetSelection();
        DebounceSave();
        AppLog.Write($"应用 FPS 预设：{p.Name}");
        PushLiveSettings();
    }

    private void OnSliderValueChanged(object? sender, EventArgs e)
    {
        if (_syncingUi) return;
        if (_settings.Mode == ProcessingMode.Fps)
        {
            _settings.FootstepBoost = _strengthRow.Slider.Value;
            _settings.GunshotBoost = _clarityRow.Slider.Value;
            _settings.FpsVolumeDb = _volumeRow.Slider.Value;
            _settings.FpsCeilingDb = _ceilingRow.Slider.Value;
            _settings.FpsSelectedPreset = _settings.MatchFpsPreset();
        }
        else
        {
            _settings.Strength = _strengthRow.Slider.Value;
            _settings.Clarity = _clarityRow.Slider.Value;
            _settings.VolumeDb = _volumeRow.Slider.Value;
            _settings.CeilingDb = _ceilingRow.Slider.Value;
            _settings.SelectedPreset = _settings.MatchPreset();
        }
        UpdateValueLabels();
        UpdatePresetSelection();
        DebounceSave();
        PushLiveSettings();
    }

    private void UpdateValueLabels()
    {
        if (_settings.Mode == ProcessingMode.Fps)
        {
            double footAmount = _strengthRow.Slider.Value * _settings.FpsMaxBoostDb;
            double gunAmount = _clarityRow.Slider.Value * _settings.FpsMaxBoostDb;
            _strengthRow.ValueText = $"{_strengthRow.Slider.Value * 100:0}% · +{footAmount:0.0} dB";
            _clarityRow.ValueText = $"{_clarityRow.Slider.Value * 100:0}% · +{gunAmount:0.0} dB";
        }
        else
        {
            _strengthRow.ValueText = $"{_strengthRow.Slider.Value * 100:0}%";
            _clarityRow.ValueText = $"{_clarityRow.Slider.Value * 100:0}%";
        }
        double v = _volumeRow.Slider.Value;
        _volumeRow.ValueText = (v > 0 ? "+" : "") + v.ToString("0.0") + " dB";
        _ceilingRow.ValueText = _ceilingRow.Slider.Value.ToString("0.0") + " dBFS";
    }

    private void UpdatePresetSelection()
    {
        int matched = _settings.Mode == ProcessingMode.Fps ? _settings.MatchFpsPreset() : _settings.MatchPreset();
        for (int i = 0; i < _presetButtons.Length; i++)
            _presetButtons[i].Selected = i == matched;
    }

    private void OnBypassChanged(object? sender, EventArgs e)
    {
        if (_syncingUi) return;
        if (!_engine.IsRunning) return;
        AppLog.Write(_bypassToggle.Checked ? "旁路：开启（原声对比）" : "旁路：关闭");
        PushLiveSettings();
    }

    private void PushLiveSettings()
    {
        if (_busy || _engine.State != EngineState.Running) return;
        try
        {
            _engine.UpdateSettings(_settings.ToProcessor(_bypassToggle.Checked));
        }
        catch (Exception ex)
        {
            AppLog.Error("实时应用参数失败", ex);
        }
    }

    private void DebounceSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveSettingsNow()
    {
        _saveTimer.Stop();
        _settings.Save();
    }

    // ------------------------------------------------------------------ 启动 / 停止 / 故障
    private async void OnStartStopClicked(object? sender, EventArgs e)
    {
        if (_busy) return;
        EngineState st = _engine.State;
        if (st == EngineState.Running || st == EngineState.Faulted)
            await StopEngineAsync();
        else
            await StartEngineAsync();
    }

    private async Task StartEngineAsync()
    {
        _busy = true;
        _busyText = "正在启动…";
        _faultHandled = false;

        if (_bypassToggle.Checked)
        {
            _syncingUi = true;
            _bypassToggle.Checked = false;
            _syncingUi = false;
        }

        SaveSettingsNow();
        var processor = _settings.ToProcessor(false);
        string modeLabel = processor.Mode == ProcessingMode.Fps
            ? (processor.AwarenessEnabled ? "FPS 听声 + 态势模式" : "FPS 听声模式")
            : "影院模式";
        string? outputId = _settings.PreferredOutputId;
        string? bridgeId = _settings.PreferredBridgeId;
        _meterIn.Reset();
        _meterOut.Reset();
        if (processor.Mode == ProcessingMode.Fps) ClearAwarenessView();
        UpdateUiState();

        try
        {
            await Task.Run(() => _engine.Start(processor, outputId, bridgeId));
            AppLog.Write($"界面：{modeLabel}启动完成");
        }
        catch (Exception ex)
        {
            AppLog.Error($"界面：启动{modeLabel}失败", ex);
            _busy = false;
            UpdateUiState();
            ShowError(ex is BridgeException ? ex.Message : $"启动{modeLabel}失败：" + ex.Message);
            CloseIfRequested();
            return;
        }

        _busy = false;
        UpdateUiState();
        CloseIfRequested();
    }

    private async Task StopEngineAsync()
    {
        if (_busy) return;
        _busy = true;
        _busyText = "正在停止…";
        UpdateUiState();

        try
        {
            await Task.Run(() => _engine.Stop());
        }
        catch (Exception ex)
        {
            AppLog.Error("界面：停止音频处理失败", ex);
        }

        _busy = false;
        _faultHandled = false;
        if (_bypassToggle.Checked)
        {
            _syncingUi = true;
            _bypassToggle.Checked = false;
            _syncingUi = false;
        }
        _meterIn.Reset();
        _meterOut.Reset();
        ClearAwarenessView();
        UpdateUiState();
        CloseIfRequested();
    }

    private void CloseIfRequested()
    {
        if (!_closeRequested || _busy || IsDisposed) return;
        BeginInvoke(new Action(Close));
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_busy) return;
        if (_engine.State == EngineState.Faulted && !_faultHandled)
        {
            _faultHandled = true;
            string msg = _engine.FaultMessage ?? "音频处理意外中断。";
            _ = HandleFaultAsync(msg);
            return;
        }
        if (_engine.State == EngineState.Running)
        {
            UpdateLiveMetrics();
            if (_settings.Mode == ProcessingMode.Fps && _settings.AwarenessEnabled)
            {
                var events = _engine.GetAwarenessEvents();
                long now = Environment.TickCount64;
                _radarPreview.SetFrame(events, now);
                _eventList.SetFrame(events, now);
            }
        }
        RefreshAwarenessStatus();
    }

    private async Task HandleFaultAsync(string message)
    {
        await StopEngineAsync();
        ShowError(message + "\n\n系统声音已停止处理，默认播放设备已尝试恢复。请重新点击“开始”按钮。");
    }

    private void ShowError(string message)
    {
        if (IsDisposed) return;
        MessageBox.Show(this, message, "CineBalance 影音听感增强", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void UpdateUiState()
    {
        // 窗口关闭过程中可能有后台启动/停止刚完成；已释放的窗体不能再碰控件句柄。
        if (IsDisposed || Disposing) return;
        bool running = _engine.State == EngineState.Running;
        bool editing = !_busy;
        bool fps = _settings.Mode == ProcessingMode.Fps;

        _startButton.Enabled = editing;
        _settingsButton.Enabled = editing;
        _helpButton.Enabled = editing;
        _resetButton.Enabled = editing;
        bool canSwitchMode = editing && _engine.State == EngineState.Stopped;
        _movieModeButton.Enabled = canSwitchMode;
        _fpsModeButton.Enabled = canSwitchMode;
        foreach (var b in _presetButtons) b.Enabled = editing;
        foreach (var row in AllRows())
        {
            row.Enabled = editing;
            row.Slider.Enabled = editing;
        }
        _bypassToggle.Enabled = running && !_busy;
        _awarenessToggle.Enabled = fps && editing;
        _overlayToggle.Enabled = fps && editing && _settings.AwarenessEnabled;
        _awarenessSettingsButton.Enabled = fps && editing;

        if (_busy)
        {
            _startButton.Text = _busyText;
            _startButton.AccentColor = _busyText.Contains("停止") ? Theme.Danger : Theme.Accent;
        }
        else if (running)
        {
            _startButton.Text = fps ? "停止 FPS 模式" : "停止影院模式";
            _startButton.AccentColor = Theme.Danger;
        }
        else
        {
            _startButton.Text = fps ? "开始 FPS 模式" : "开始影院模式";
            _startButton.AccentColor = Theme.Accent;
        }
        _startButton.Invalidate();

        if (_busy)
            _statusBadge.SetState(_busyText, Theme.Amber);
        else if (running)
            _statusBadge.SetState(fps
                ? (_settings.AwarenessEnabled ? "FPS 听声 + 态势运行中" : "FPS 听声运行中")
                : "影院模式运行中", Theme.Accent);
        else if (_engine.State == EngineState.Faulted)
            _statusBadge.SetState("音频已中断", Theme.Danger);
        else
            _statusBadge.SetState("待机", Theme.TextSecondary);

        if (!running)
        {
            _lblDevice.Text = string.IsNullOrEmpty(_settings.PreferredOutputId) ? "自动选择（尚未启动）" : "已指定播放设备（尚未启动）";
            _lblInDb.Text = "—";
            _lblOutDb.Text = "—";
            _lblGain.Text = "0.0 dB";
            _lblLimiter.Text = "0.0 dB";
            _lblLatency.Text = "0 ms";
            _lblLatency.ForeColor = Theme.TextPrimary;
            _lblStatusDetail.Text = fps ? "待机 · 采集约 10 ms / 输出约 20 ms" : "待机 · 采集约 20 ms / 输出约 40 ms";
        }
        SyncOverlayVisibility();
    }

    private void UpdateLiveMetrics()
    {
        var m = _engine.LatestMetrics;
        double inDb = RmsToDb(m.InputRms);
        double outDb = RmsToDb(m.OutputRms);

        _lblInDb.Text = FormatDbText(m.InputRms, inDb);
        _lblOutDb.Text = FormatDbText(m.OutputRms, outDb);
        _meterIn.SetLevel(DbToLevel(inDb));
        _meterOut.SetLevel(DbToLevel(outDb));

        _lblGain.Text = (m.GainChangeDb >= 0 ? "+" : "-") + Math.Abs(m.GainChangeDb).ToString("0.0") + " dB";
        _lblLimiter.Text = m.LimiterReductionDb > 0.05 ? "-" + m.LimiterReductionDb.ToString("0.0") + " dB" : "0.0 dB";

        int bufMs = (int)Math.Round(_engine.BufferedMilliseconds);
        _lblLatency.Text = bufMs + " ms";
        int warnBufferMs = _engine.Mode == ProcessingMode.Fps ? 150 : 400;
        _lblLatency.ForeColor = bufMs > warnBufferMs ? Theme.Amber : Theme.TextPrimary;

        string bridgeName = _engine.BridgeName ?? "桥接设备";
        string outputName = _engine.OutputName ?? "播放设备";
        _lblDevice.Text = ShortDeviceName(bridgeName) + " → " + ShortDeviceName(outputName);
        _tips.SetToolTip(_lblDevice, bridgeName + " → " + outputName);

        if (m.Bypass)
            _lblStatusDetail.Text = "旁路中：当前输出的是未处理的原声";
        else
            _lblStatusDetail.Text = $"缓冲 {bufMs} ms · 采集 {_engine.CaptureLatencyMs} ms · 输出 {_engine.OutputLatencyMs} ms";
    }

    private static double RmsToDb(double rms) => 20.0 * Math.Log10(Math.Max(rms, 1e-9));

    // 状态卡片较窄：去掉“ (Realtek High Definition Audio)”这类驱动后缀，完整名称保留在悬停提示和高级设置里。
    private static string ShortDeviceName(string name)
    {
        int p = name.IndexOf(" (", StringComparison.Ordinal);
        return p > 0 ? name.Substring(0, p) : name;
    }

    private static string FormatDbText(double rms, double db)
    {
        if (rms < 1e-6) return "—";
        return db.ToString("0.0") + " dBFS";
    }

    private static double DbToLevel(double db) => Math.Clamp((db + 60.0) / 60.0, 0.0, 1.0);

    // ------------------------------------------------------------------ 其它交互 / 生命周期
    private void OnSettingsClicked(object? sender, EventArgs e)
    {
        if (_busy) return;
        using var dlg = new SettingsForm(_settings.PreferredOutputId, _settings.PreferredBridgeId);
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _settings.PreferredOutputId = dlg.SelectedOutputId;
            _settings.PreferredBridgeId = dlg.SelectedBridgeId;
            SaveSettingsNow();
            AppLog.Write("高级设置已更新，将在下次启动当前模式时生效。");
            if (_engine.State != EngineState.Running)
                _lblDevice.Text = string.IsNullOrEmpty(_settings.PreferredOutputId) ? "自动选择（尚未启动）" : "已指定播放设备（尚未启动）";
        }
    }

    private void OnHelpClicked(object? sender, EventArgs e)
    {
        if (_busy) return;
        using var f = new HelpForm();
        f.ShowDialog(this);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Theme.ApplyDarkTitleBar(this);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_busy)
        {
            // 启动/停止通常只需几百毫秒；等它完成后再关闭，避免恢复流程被打断
            e.Cancel = true;
            _closeRequested = true;
            return;
        }
        _tickTimer.Stop();
        _saveTimer.Stop();
        try { _overlay.HideOverlay(); } catch { }
        try { _engine.Stop(); }
        catch (Exception ex) { AppLog.Error("关闭时停止音频引擎失败", ex); }
        SaveSettingsNow();
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _tickTimer.Dispose();
        _saveTimer.Dispose();
        _tips.Dispose();
        try { _overlay.Dispose(); } catch { }
        try { _engine.Dispose(); } catch { }
        try { _appIconImage?.Dispose(); } catch { }
        base.OnFormClosed(e);
    }
}
