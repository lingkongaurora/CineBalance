using System.Runtime.InteropServices;
using NAudio.Wave;

namespace CineBalance.Audio;

/// <summary>
/// 采集回调 → 播放线程之间的环形缓冲。始终输出满帧；数据不足时补静音（绝不返回 0，否则播放器会认为流已结束）。
/// 缓冲积压超过高水位时丢弃最旧数据，避免延迟无限增长。
/// </summary>
public sealed class AudioRingBuffer : IWaveProvider
{
    public const int SampleRate = 48000;
    public const int Channels = 2;

    private readonly float[] _buffer;
    private readonly int _capacityFrames;
    private readonly int _highWaterFrames;
    private readonly object _gate = new();
    private int _readFrame;
    private int _writeFrame;
    private int _countFrames;
    private long _droppedFrames;
    private long _underrunFrames;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, Channels);

    public AudioRingBuffer(double capacitySeconds = 0.60, double highWaterSeconds = 0.20)
    {
        _capacityFrames = (int)(SampleRate * capacitySeconds);
        _highWaterFrames = (int)(SampleRate * highWaterSeconds);
        _buffer = new float[_capacityFrames * Channels];
    }

    public double BufferedMilliseconds
    {
        get { lock (_gate) return _countFrames * 1000.0 / SampleRate; }
    }

    public long DroppedFrames
    {
        get { lock (_gate) return _droppedFrames; }
    }

    public long UnderrunFrames
    {
        get { lock (_gate) return _underrunFrames; }
    }

    /// <summary>音频线程：写入交错立体声采样。</summary>
    public void Write(ReadOnlySpan<float> interleaved)
    {
        int frames = interleaved.Length / Channels;
        if (frames <= 0) return;
        lock (_gate)
        {
            if (frames > _capacityFrames)
            {
                interleaved = interleaved.Slice((frames - _capacityFrames) * Channels);
                frames = _capacityFrames;
            }

            int free = _capacityFrames - _countFrames;
            if (frames > free)
            {
                // 容量不足时先丢弃最旧的数据，再尝试把积压压到高水位以内
                int needDrop = frames - free;
                DropOldestLocked(needDrop);
            }
            if (_countFrames + frames > _highWaterFrames)
            {
                int targetDrop = _countFrames + frames - _highWaterFrames;
                if (targetDrop > 0) DropOldestLocked(Math.Min(targetDrop, _countFrames));
            }

            int first = Math.Min(frames, _capacityFrames - _writeFrame);
            interleaved.Slice(0, first * Channels)
                .CopyTo(_buffer.AsSpan(_writeFrame * Channels, first * Channels));
            if (first < frames)
            {
                interleaved.Slice(first * Channels)
                    .CopyTo(_buffer.AsSpan(0, (frames - first) * Channels));
            }
            _writeFrame += frames;
            if (_writeFrame >= _capacityFrames) _writeFrame -= _capacityFrames;
            _countFrames += frames;
        }
    }

    private void DropOldestLocked(int frames)
    {
        if (frames <= 0) return;
        if (frames > _countFrames) frames = _countFrames;
        _readFrame += frames;
        if (_readFrame >= _capacityFrames) _readFrame -= _capacityFrames;
        _countFrames -= frames;
        _droppedFrames += frames;
    }

    /// <summary>播放线程：填满输出缓冲；不足部分为零（静音）。</summary>
    public int Read(Span<byte> buffer)
    {
        int framesWanted = buffer.Length / (Channels * sizeof(float));
        int bytesWanted = framesWanted * Channels * sizeof(float);
        var dest = MemoryMarshal.Cast<byte, float>(buffer.Slice(0, bytesWanted));
        lock (_gate)
        {
            int fromRing = Math.Min(framesWanted, _countFrames);
            if (fromRing > 0)
            {
                int first = Math.Min(fromRing, _capacityFrames - _readFrame);
                _buffer.AsSpan(_readFrame * Channels, first * Channels).CopyTo(dest.Slice(0, first * Channels));
                if (first < fromRing)
                {
                    _buffer.AsSpan(0, (fromRing - first) * Channels).CopyTo(dest.Slice(first * Channels));
                }
                _readFrame += fromRing;
                if (_readFrame >= _capacityFrames) _readFrame -= _capacityFrames;
                _countFrames -= fromRing;
            }
            if (fromRing < framesWanted)
            {
                dest.Slice(fromRing * Channels).Clear();
                _underrunFrames += framesWanted - fromRing;
            }
        }
        if (bytesWanted < buffer.Length) buffer.Slice(bytesWanted).Clear();
        return buffer.Length;
    }
}
