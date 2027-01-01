namespace CineBalance.Audio;

/// <summary>流式缓冲、一帧延迟的上下文预测和事件检测。所有方法在采集回调线程依次调用。</summary>
public sealed class SoundPipeline
{
    private readonly MlpModel _model;
    private readonly FeatureExtractor _extractor = new();
    private readonly SoundDetector _detector = new();
    private readonly float[] _windowL = new float[FeatureExtractor.Win];
    private readonly float[] _windowR = new float[FeatureExtractor.Win];
    private readonly FrameRecord?[] _ring = new FrameRecord?[3];
    private readonly float[] _context = new float[33];
    private readonly double[] _probs = new double[3];
    private int _fill, _ringCount, _frameIndex;
    private double _levelDb = -100;

    public SoundPipeline(MlpModel model, double thrStep = 0.62, double thrGun = 0.68)
    {
        _model = model;
        _detector.SetThresholds(thrStep, thrGun);
        _detector.Started += e => Started?.Invoke(e);
        _detector.Updated += e => Updated?.Invoke(e);
        _detector.Completed += e => Completed?.Invoke(e);
    }

    public event Action<SoundEvent>? Started;
    public event Action<SoundEvent>? Updated;
    public event Action<SoundEvent>? Completed;
    public double CurrentLevelDb => _levelDb;

    public void SetThresholds(double step, double gun) => _detector.SetThresholds(step, gun);

    public void Reset()
    {
        Array.Clear(_windowL); Array.Clear(_windowR); Array.Clear(_ring);
        _fill = 0; _ringCount = 0; _frameIndex = 0; _levelDb = -100;
        _extractor.Reset(); _detector.Reset();
    }

    public void ProcessInterleaved(ReadOnlySpan<float> interleaved)
    {
        int frames = interleaved.Length / 2;
        for (int i = 0; i < frames; i++)
        {
            _windowL[_fill] = interleaved[2 * i];
            _windowR[_fill] = interleaved[2 * i + 1];
            _fill++;
            if (_fill == FeatureExtractor.Win)
            {
                var frame = _extractor.Compute(_windowL, _windowR);
                _levelDb = frame.LevelDb;
                if (_ringCount < 3) _ring[_ringCount++] = frame;
                else { _ring[0] = _ring[1]; _ring[1] = _ring[2]; _ring[2] = frame; }

                if (_ringCount >= 2)
                {
                    // 与 Python context3 一致：中心帧 i 的上下文是 [i-1, i, i+1]；实时模式因此晚 1 帧（约 10.7 ms）决策。
                    var f0 = _ring[_ringCount == 2 ? 0 : 0]!;
                    var f1 = _ring[_ringCount == 2 ? 0 : 1]!;
                    var f2 = _ring[_ringCount == 2 ? 1 : 2]!;
                    var center = _ringCount == 2 ? _ring[0]! : _ring[1]!;
                    Array.Copy(f0.Features, 0, _context, 0, 11);
                    Array.Copy(f1.Features, 0, _context, 11, 11);
                    Array.Copy(f2.Features, 0, _context, 22, 11);
                    _model.Predict(_context, _probs);
                    _detector.Step(_frameIndex - 1, center, _probs);
                }
                _frameIndex++;
                Array.Copy(_windowL, FeatureExtractor.Hop, _windowL, 0, FeatureExtractor.Win - FeatureExtractor.Hop);
                Array.Copy(_windowR, FeatureExtractor.Hop, _windowR, 0, FeatureExtractor.Win - FeatureExtractor.Hop);
                _fill = FeatureExtractor.Hop;
            }
        }
    }
}
