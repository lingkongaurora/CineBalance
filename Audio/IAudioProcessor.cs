namespace CineBalance.Audio;

/// <summary>音频引擎可互换使用的实时处理链接口（48 kHz 立体声浮点，就地处理）。</summary>
public interface IAudioProcessor
{
    AudioMetricsSnapshot Metrics { get; }
    int LookaheadFrames { get; }
    void SetSettings(ProcessorSettings settings);
    void Process(Span<float> data);
}
