namespace CineBalance.Audio;

/// <summary>用户可调的处理参数（不可变快照，音频线程通过 Volatile 读取）。</summary>
public sealed record ProcessorSettings
{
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

    public static ProcessorSettings Default { get; } = new();

    public ProcessorSettings Normalized()
    {
        var n = this with
        {
            Strength = Math.Clamp(Strength, 0.0, 1.0),
            Clarity = Math.Clamp(Clarity, 0.0, 1.0),
            VolumeDb = Math.Clamp(VolumeDb, -18.0, 6.0),
            CeilingDb = Math.Clamp(CeilingDb, -12.0, -0.2)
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
