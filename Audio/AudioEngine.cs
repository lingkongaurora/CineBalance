using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace CineBalance.Audio;

public enum EngineState
{
    Stopped,
    Running,
    Faulted
}

/// <summary>
/// 音频处理引擎：桥接端点 loopback 采集 → 所选模式的处理链（观影 / FPS 瞬态增强）→ 环形缓冲 → 真实输出设备。
/// Start/Stop 由 UI 线程调用；采集回调只做就地 DSP 与写环，不分配（除极少数预先扩容）。
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private readonly object _gate = new();
    private BridgeSession? _session;
    private WasapiRecorder? _recorder;
    private WasapiPlayer? _player;
    private AudioRingBuffer? _ring;
    private IAudioProcessor? _chain;
    private SoundPipeline? _pipeline;
    private volatile bool _awarenessEnabled;
    private bool _awarenessResetPending;
    private readonly AwarenessFeed _feed = new();
    private static readonly Lazy<MlpModel> SharedModel = new(MlpModel.LoadEmbedded, LazyThreadSafetyMode.ExecutionAndPublication);

    private EngineState _state = EngineState.Stopped;
    private volatile string? _faultMessage;
    private volatile bool _intentionalStop;
    private float[] _scratch = new float[8192];
    private int _callbackErrors;
    private int _awarenessErrors;
    private AudioMetricsSnapshot _latest = new(0, 0, 0, 0, 0, 0, false, 0);

    public EngineState State
    {
        get { lock (_gate) return _state; }
    }

    public string? FaultMessage => _faultMessage;

    public AudioMetricsSnapshot LatestMetrics => Volatile.Read(ref _latest);

    public bool IsRunning => State == EngineState.Running;
    public bool AwarenessActive { get { lock (_gate) return _awarenessEnabled && _pipeline != null && _state == EngineState.Running; } }

    public ProcessingMode Mode { get; private set; } = ProcessingMode.Movie;
    public string? BridgeName { get; private set; }
    public string? OutputName { get; private set; }
    public int CaptureLatencyMs { get; private set; }
    public int OutputLatencyMs { get; private set; }

    public double BufferedMilliseconds
    {
        get
        {
            AudioRingBuffer? ring;
            lock (_gate) ring = _ring;
            if (ring == null) return 0;
            try { return ring.BufferedMilliseconds; } catch { return 0; }
        }
    }

    public void Start(ProcessorSettings settings, string? preferredOutputId, string? preferredBridgeId)
    {
        lock (_gate)
        {
            if (_state != EngineState.Stopped || _session != null)
                throw new InvalidOperationException("音频处理已经在运行或尚未完全停止。");

            _faultMessage = null;
            _callbackErrors = 0;
            _awarenessErrors = 0;
            BridgeSession? session = null;
            WasapiPlayer? player = null;
            WasapiRecorder? recorder = null;
            SoundPipeline? awareness = null;

            try
            {
                // 1) 桥接：保存并切换系统默认播放设备、桥端点置 100%
                session = BridgeManager.Enter(preferredOutputId, preferredBridgeId);

                var normalized = settings.Normalized();
                bool fps = normalized.Mode == ProcessingMode.Fps;
                string modeName = fps ? "FPS 听声 + 态势模式" : "影院模式";
                int captureBufferMs = fps ? 10 : 20;
                int outputLatencyMs = fps ? 20 : 40;
                double highWaterSeconds = fps ? 0.06 : 0.20;

                var fmt = WaveFormat.CreateIeeeFloatWaveFormat(AudioRingBuffer.SampleRate, AudioRingBuffer.Channels);
                var ring = new AudioRingBuffer(0.60, highWaterSeconds);
                IAudioProcessor chain = fps ? new FpsAudioChain(normalized) : new AudioChain(normalized);
                if (fps)
                {
                    // 态势识别复用同一路原始回环采集；由独立线程安全事件队列交给界面/覆盖层。
                    _feed.Clear();
                    awareness = new SoundPipeline(SharedModel.Value, normalized.FootstepThreshold, normalized.GunshotThreshold);
                    awareness.Started += _feed.Upsert;
                    awareness.Updated += _feed.Upsert;
                    awareness.Completed += _feed.Upsert;
                }
                _awarenessEnabled = fps && normalized.AwarenessEnabled;
                _awarenessResetPending = false;

                // 2) 播放器先就绪（无数据时环形缓冲输出静音，不会结束）
                player = new WasapiPlayerBuilder()
                    .WithDevice(session.OutputDevice)
                    .WithLatency(outputLatencyMs)
                    .Build();
                player.Init(ring);

                // 3) 采集器：对桥接端点做系统 loopback；不使用 MMCSS Pro Audio（实测与 20ms 缓冲组合会降速）
                recorder = new WasapiRecorderBuilder()
                    .WithDevice(session.BridgeDevice)
                    .WithLoopbackCapture()
                    .WithFormat(fmt)
                    .WithBufferLength(captureBufferMs)
                    .Build();

                _session = session;
                _ring = ring;
                _chain = chain;
                _pipeline = awareness;
                _player = player;
                _recorder = recorder;
                Mode = normalized.Mode;
                BridgeName = session.BridgeName;
                OutputName = session.OutputName;
                // NAudio 的采集器在录音真正初始化前可能返回 0；界面先按配置缓冲显示，回调到来后再更新。
                CaptureLatencyMs = recorder.LatencyMilliseconds > 0 ? recorder.LatencyMilliseconds : captureBufferMs;
                OutputLatencyMs = player.LatencyMilliseconds;
                Volatile.Write(ref _latest, new AudioMetricsSnapshot(0, 0, 0, 0, 0, 0, false, 0));

                recorder.DataAvailable += OnDataAvailable;
                recorder.RecordingStopped += OnRecordingStopped;

                _intentionalStop = false;
                _state = EngineState.Running;

                player.Play();
                recorder.StartRecording();

                AppLog.Write($"{modeName}已启动：采集={session.BridgeName}（{CaptureLatencyMs}ms） → 输出={session.OutputName}（{player.LatencyMilliseconds}ms），格式={recorder.WaveFormat}");
            }
            catch (Exception ex)
            {
                AppLog.Error("启动音频处理失败", ex);
                _intentionalStop = true;
                _state = EngineState.Stopped;
                _session = null;
                _ring = null;
                _chain = null;
                _pipeline = null;
                _awarenessEnabled = false;
                _awarenessResetPending = false;
                _player = null;
                _recorder = null;
                _feed.Clear();
                if (awareness != null)
                {
                    awareness.Started -= _feed.Upsert;
                    awareness.Updated -= _feed.Upsert;
                    awareness.Completed -= _feed.Upsert;
                }

                if (recorder != null)
                {
                    try { recorder.DataAvailable -= OnDataAvailable; } catch { }
                    try { recorder.RecordingStopped -= OnRecordingStopped; } catch { }
                    try { recorder.StopRecording(); } catch { }
                    try { recorder.Dispose(); } catch { }
                }
                if (player != null)
                {
                    try { player.Stop(); } catch { }
                    try { player.Dispose(); } catch { }
                }
                if (session != null)
                {
                    try { BridgeManager.ExitBridge(session); }
                    catch (Exception rex) { AppLog.Error("启动失败后退出桥接失败", rex); }
                }

                if (ex is BridgeException) throw;
                throw new BridgeException("启动音频处理失败：" + ex.GetBaseException().Message, ex);
            }
        }
    }

    public void Stop()
    {
        WasapiRecorder? recorder;
        WasapiPlayer? player;
        BridgeSession? session;

        lock (_gate)
        {
            _intentionalStop = true;
            recorder = _recorder;
            player = _player;
            session = _session;
            _recorder = null;
            _player = null;
            _session = null;
            _chain = null;
            _pipeline = null;
            _awarenessEnabled = false;
            _awarenessResetPending = false;
            _ring = null;
            _state = EngineState.Stopped;
            _feed.Clear();
        }

        if (recorder != null)
        {
            try { recorder.DataAvailable -= OnDataAvailable; } catch { }
            try { recorder.RecordingStopped -= OnRecordingStopped; } catch { }
            try { recorder.StopRecording(); } catch (Exception ex) { AppLog.Error("停止采集失败", ex); }
            try { recorder.Dispose(); } catch (Exception ex) { AppLog.Error("释放采集器失败", ex); }
        }
        if (player != null)
        {
            try { player.Stop(); } catch (Exception ex) { AppLog.Error("停止播放失败", ex); }
            try { player.Dispose(); } catch (Exception ex) { AppLog.Error("释放播放器失败", ex); }
        }
        if (session != null)
        {
            try { BridgeManager.ExitBridge(session); }
            catch (Exception ex) { AppLog.Error("退出桥接失败", ex); }
        }

        _faultMessage = null;
        Volatile.Write(ref _latest, new AudioMetricsSnapshot(0, 0, 0, 0, 0, 0, false, 0));
    }

    public void UpdateSettings(ProcessorSettings settings)
    {
        var normalized = settings.Normalized();
        lock (_gate)
        {
            _chain?.SetSettings(normalized);
            _pipeline?.SetThresholds(normalized.FootstepThreshold, normalized.GunshotThreshold);
            bool next = _state == EngineState.Running
                        && normalized.Mode == ProcessingMode.Fps
                        && normalized.AwarenessEnabled
                        && _pipeline != null;
            if (next != _awarenessEnabled)
            {
                _awarenessEnabled = next;
                if (next) _awarenessResetPending = true;
                _feed.Clear();
            }
        }
    }

    /// <summary>界面线程读取最近识别事件快照（按 Id 合并后克隆，线程安全）。</summary>
    public List<SoundEvent> GetAwarenessEvents() => _feed.Snapshot();

    /// <summary>音频采集线程回调：buffer 仅在回调期间有效，必须立刻拷贝。</summary>
    private void OnDataAvailable(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        try
        {
            int reported = _recorder?.LatencyMilliseconds ?? 0;
            if (reported > 0) CaptureLatencyMs = reported;
            IAudioProcessor? chain;
            AudioRingBuffer? ring;
            SoundPipeline? pipeline;
            bool runAwareness;
            bool resetAwareness = false;
            lock (_gate)
            {
                chain = _chain;
                ring = _ring;
                pipeline = _pipeline;
                runAwareness = _awarenessEnabled;
                if (runAwareness && _awarenessResetPending)
                {
                    _awarenessResetPending = false;
                    resetAwareness = true;
                }
            }
            if (chain == null || ring == null) return;

            int floats = buffer.Length / sizeof(float);
            int samples = floats & ~1; // 只处理完整立体声帧
            if (samples <= 0) return;

            if (_scratch.Length < samples)
                _scratch = new float[Math.Max(samples, _scratch.Length * 2)];
            var dest = _scratch.AsSpan(0, samples);

            MemoryMarshal.Cast<byte, float>(buffer.Slice(0, samples * sizeof(float))).CopyTo(dest);
            if (pipeline != null && runAwareness)
            {
                try
                {
                    if (resetAwareness) { pipeline.Reset(); _feed.Clear(); }
                    pipeline.ProcessInterleaved(dest);
                }
                catch (Exception ex)
                {
                    int an = Interlocked.Increment(ref _awarenessErrors);
                    if (an <= 5) AppLog.Error($"态势识别回调异常（第 {an} 次，不影响音频）", ex);
                }
            }
            chain.Process(dest);
            ring.Write(dest);
            Volatile.Write(ref _latest, chain.Metrics);
        }
        catch (Exception ex)
        {
            int n = Interlocked.Increment(ref _callbackErrors);
            if (n <= 5) AppLog.Error($"音频处理回调异常（第 {n} 次）", ex);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (_intentionalStop) return;
        if (e.Exception != null)
        {
            _faultMessage = "音频采集中断：" + e.Exception.Message;
            AppLog.Error("采集流异常停止", e.Exception);
        }
        else
        {
            _faultMessage = "音频采集流意外停止，请停止后重试。";
            AppLog.Write("采集流意外停止");
        }
        lock (_gate)
        {
            if (_state == EngineState.Running) _state = EngineState.Faulted;
        }
    }

    public void Dispose()
    {
        Stop();
    }
}
