namespace CineBalance.Audio;

/// <summary>处理模式：观影动态平衡 / FPS 轻声瞬态增强。</summary>
public enum ProcessingMode
{
    Movie = 0,
    Fps = 1
}

/// <summary>用户可调的处理参数（不可变快照，音频线程通过 Volatile 读取）。</summary>
public sealed record ProcessorSettings
{
    /// <summary>当前处理模式。</summary>
    public ProcessingMode Mode { get; init; } = ProcessingMode.Movie;

    /// <summary>FPS 模式下的声场态势总开关；关闭时不运行识别器，不影响听声增强链。</summary>
    public bool AwarenessEnabled { get; init; }

    /// <summary>平衡强度 0..1，决定压缩比与响度校正力度。</summary>
    public double Strength { get; init; } = 0.68;

    /// <summary>对白清晰度 0..1，决定对白频段的均衡增益。</summary>
    public double Clarity { get; init; } = 0.55;

    /// <summary>整体音量 / 目标响度偏移，单位 dB，范围 -18..+6。</summary>
    public double VolumeDb { get; init; }

    /// <summary>输出峰值上限，单位 dBFS，范围 -12..-0.2。</summary>
    public double CeilingDb { get; init; } = -1.0;

    /// <summary>临时旁路：原样输出，用于对比原声。</summary>
    public bool Bypass { get; init; }

    /// <summary>FPS 模式：脚步/低频瞬态增强量 0..1。</summary>
    public double FootstepBoost { get; init; } = 0.65;

    /// <summary>FPS 模式：枪声/高频瞬态增强量 0..1。</summary>
    public double GunshotBoost { get; init; } = 0.55;

    /// <summary>FPS 模式：轻声事件的最大总提升，单位 dB，范围 0..12。</summary>
    public double FpsMaxBoostDb { get; init; } = 9.0;

    /// <summary>步态识别阈值 0.2..0.95（FPS 模式下的声场态势识别）。</summary>
    public double FootstepThreshold { get; init; } = 0.62;

    /// <summary>枪声识别阈值 0.2..0.95。</summary>
    public double GunshotThreshold { get; init; } = 0.68;

    public static ProcessorSettings Default { get; } = new();

    public ProcessorSettings Normalized()
    {
        var n = this with
        {
            Strength = Math.Clamp(Strength, 0.0, 1.0),
            Clarity = Math.Clamp(Clarity, 0.0, 1.0),
            VolumeDb = Math.Clamp(VolumeDb, -18.0, 6.0),
            CeilingDb = Math.Clamp(CeilingDb, -12.0, -0.2),
            FootstepBoost = Math.Clamp(FootstepBoost, 0.0, 1.0),
            GunshotBoost = Math.Clamp(GunshotBoost, 0.0, 1.0),
            FpsMaxBoostDb = Math.Clamp(FpsMaxBoostDb, 0.0, 12.0),
            FootstepThreshold = Math.Clamp(FootstepThreshold, 0.2, 0.95),
            GunshotThreshold = Math.Clamp(GunshotThreshold, 0.2, 0.95)
        };
        return n;
    }
}

public sealed record AudioMetricsSnapshot(
    double InputRms,
    double InputPeak,
    double OutputRms,
    double OutputPeak,
    double GainChangeDb,
    double LimiterReductionDb,
    bool Bypass,
    long Frames);
