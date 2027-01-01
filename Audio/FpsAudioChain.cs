namespace CineBalance.Audio;

/// <summary>
/// FPS 听声增强处理链（48 kHz 立体声浮点，2 ms 前视延迟）：
///   低频分析带（脚步/落地/碰撞的闷响）与高频分析带（远处枪声/换弹/破空声的清脆瞬态）
///   各自做自适应底噪 + 瞬态检测 → 只对“高于底噪且本身较轻”的短促事件提升增益
///   → 把同一个宽带增益同时乘到左右声道 → 2 ms 前视峰值限幅器。
///
/// 空间线索保护：不做声道交换、不加混响/延时/交叉馈送，左右声道使用完全相同的增益曲线，
/// 因此保留原始的时间差（ITD）、左右能量差（ILD）与相位关系；只改变轻瞬态的响度。
/// 这是声学特征增强，不是语义分类：低频瞬态（脚步、关门、引擎脉冲）会触发脚步通道，
/// 高频瞬态（枪声、玻璃、金属撞击）会触发枪声通道，用户可用滑块分别调节或旁路对比。
/// </summary>
public sealed class FpsAudioChain : IAudioProcessor
{
    public const double SampleRate = 48000.0;
    public const int Channels = 2;

    private const double LimiterLookaheadSeconds = 0.002;

    // 两个检测带：4 阶（两级二阶）巴特沃斯响应，仅用于分析，不进入输出音色链路。
    private const double FootBandLowHz = 65.0;
    private const double FootBandHighHz = 320.0;
    private const double GunBandLowHz = 1100.0;
    private const double GunBandHighHz = 6800.0;

    // “轻”权重：分析带快速包络功率越低，越接近满额提升；越响越不提升。
    private const double FootFullBoostDb = -38.0;
    private const double FootNoBoostDb = -10.0;
    private const double GunFullBoostDb = -44.0;
    private const double GunNoBoostDb = -12.0;

    // 瞬态门：高于慢速底噪 5 dB 开始，10 dB 全开（功率比 3.162..10）。
    private const double GateMinRatio = 3.16227766;
    private const double GateFullRatio = 10.0;
    private const double PowerFloor = 1e-12;

    private struct BandFilter4
    {
        public Biquad Hp1, Hp2, Lp1, Lp2;

        public static BandFilter4 Create(double lowHz, double highHz)
        {
            var hp = Biquad.HighPass(SampleRate, lowHz, 0.70710678);
            var lp = Biquad.LowPass(SampleRate, highHz, 0.70710678);
            return new BandFilter4 { Hp1 = hp, Hp2 = hp, Lp1 = lp, Lp2 = lp };
        }

        public double Process(double x)
        {
            x = Hp1.Process(x);
            x = Hp2.Process(x);
            x = Lp1.Process(x);
            x = Lp2.Process(x);
            return x;
        }
    }

    private readonly int _lookahead;
    private readonly float[] _delayL;
    private readonly float[] _delayR;

    // 滑动窗口最大值（单调队列）
    private readonly long[] _dqIndex;
    private readonly float[] _dqValue;
    private readonly int _dqCapacity;
    private int _dqHead;
    private int _dqTail;
    private int _dqCount;

    // 分析包络系数
    private readonly double _footAttackCoef, _footReleaseCoef;
    private readonly double _gunAttackCoef, _gunReleaseCoef;
    private readonly double _footBgRiseCoef, _footBgFallCoef;
    private readonly double _gunBgRiseCoef, _gunBgFallCoef;
    private readonly double _footGainAttackCoef, _footGainReleaseCoef;
    private readonly double _gunGainAttackCoef, _gunGainReleaseCoef;
    private readonly double _limiterAttackCoef, _limiterReleaseCoef;

    private BandFilter4 _footLeft, _footRight;
    private BandFilter4 _gunLeft, _gunRight;

    private ProcessorSettings _pending = ProcessorSettings.Default;
    private ProcessorSettings _settings = ProcessorSettings.Default;
    private double _ceilingLinear = 0.891251;
    private double _maxGain = 2.818383;

    private double _footFastPow, _gunFastPow;
    private double _footBgPow, _gunBgPow;
    private double _footGain = 1.0;
    private double _gunGain = 1.0;
    private double _limiterGain = 1.0;
    private double _limiterReductionDbEnd;

    private long _sampleIndex;
    private bool _wasBypassed;
    private AudioMetricsSnapshot _metrics = new(0, 0, 0, 0, 0, 0, false, 0);

    public FpsAudioChain(ProcessorSettings? initial = null)
    {
        if (initial != null) _pending = initial.Normalized();
        _settings = _pending;

        // 快速包络是“短时平均功率”，不是峰值保持：升/降系数相同才能保证
        // 对持续底噪、交流哼声等稳态信号，短时功率与慢速底噪收敛到同一均值，
        // 不会因为随机峰值长期高于均值而被误判为连续瞬态。
        _footAttackCoef = Coef(0.020);
        _footReleaseCoef = _footAttackCoef;
        _gunAttackCoef = Coef(0.010);
        _gunReleaseCoef = _gunAttackCoef;
        _footBgRiseCoef = Coef(0.600);
        _footBgFallCoef = _footBgRiseCoef;
        _gunBgRiseCoef = Coef(0.500);
        _gunBgFallCoef = _gunBgRiseCoef;
        _footGainAttackCoef = Coef(0.008);
        _footGainReleaseCoef = Coef(0.140);
        _gunGainAttackCoef = Coef(0.0015);
        _gunGainReleaseCoef = Coef(0.180);
        _limiterAttackCoef = Coef(0.0003);
        _limiterReleaseCoef = Coef(0.080);

        _lookahead = Math.Max(1, (int)Math.Round(LimiterLookaheadSeconds * SampleRate));
        _delayL = new float[_lookahead];
        _delayR = new float[_lookahead];
        _dqCapacity = _lookahead + 2;
        _dqIndex = new long[_dqCapacity];
        _dqValue = new float[_dqCapacity];

        ApplySettings(_pending);
        ResetProcessingState();
    }

    public AudioMetricsSnapshot Metrics => Volatile.Read(ref _metrics);

    public int LookaheadFrames => _lookahead;

    private static double Coef(double seconds) => 1.0 - Math.Exp(-1.0 / (seconds * SampleRate));

    /// <summary>由 UI 线程调用，可在任意时刻更新参数。</summary>
    public void SetSettings(ProcessorSettings settings)
    {
        Volatile.Write(ref _pending, settings.Normalized());
    }

    /// <summary>就地处理一段交错的立体声浮点采样。data.Length 必须为偶数。</summary>
    public void Process(Span<float> data)
    {
        var pending = Volatile.Read(ref _pending);
        if (!ReferenceEquals(pending, _settings) && pending != _settings)
            ApplySettings(pending);

        int frames = data.Length / 2;
        if (frames == 0) return;

        if (_settings.Bypass)
        {
            double bInSq = 0, bPeak = 0;
            for (int i = 0; i < data.Length; i++)
            {
                double v = data[i];
                bInSq += v * v;
                double a = Math.Abs(v);
                if (a > bPeak) bPeak = a;
            }
            double bRms = Math.Sqrt(bInSq / data.Length);
            _metrics = new AudioMetricsSnapshot(bRms, bPeak, bRms, bPeak, 0, 0, true, frames);
            _wasBypassed = true;
            return;
        }

        if (_wasBypassed)
        {
            ResetProcessingState();
            _wasBypassed = false;
        }

        double footAmount = _settings.FootstepBoost * _settings.FpsMaxBoostDb;
        double gunAmount = _settings.GunshotBoost * _settings.FpsMaxBoostDb;
        double ceiling = _ceilingLinear;
        double maxGain = _maxGain;
        int lookahead = _lookahead;
        int dqCap = _dqCapacity;

        double inSq = 0, inPeak = 0, outSq = 0, outPeak = 0;
        double lastGainDb = 0;

        for (int i = 0; i < frames; i++)
        {
            int k = i * 2;
            double xL = data[k];
            double xR = data[k + 1];

            inSq += xL * xL + xR * xR;
            double pL = Math.Abs(xL); if (pL > inPeak) inPeak = pL;
            double pR = Math.Abs(xR); if (pR > inPeak) inPeak = pR;

            // 1) 仅用于检测的分频带包络（左右耳分开滤波、能量合并，保证检测不受声像位置影响）
            double fL = _footLeft.Process(xL);
            double fR = _footRight.Process(xR);
            double gL = _gunLeft.Process(xL);
            double gR = _gunRight.Process(xR);
            double footPow = 0.5 * (fL * fL + fR * fR);
            double gunPow = 0.5 * (gL * gL + gR * gR);

            _footFastPow = Approach(_footFastPow, footPow, _footAttackCoef, _footReleaseCoef);
            _gunFastPow = Approach(_gunFastPow, gunPow, _gunAttackCoef, _gunReleaseCoef);
            _footBgPow = Approach(_footBgPow, footPow, _footBgRiseCoef, _footBgFallCoef);
            _gunBgPow = Approach(_gunBgPow, gunPow, _gunBgRiseCoef, _gunBgFallCoef);

            // 2) 瞬态门 + “本身较轻”权重 → 目标增益（dB）
            double footTarget = 1.0;
            if (footAmount > 1e-9)
            {
                double gate = SnrGate(_footFastPow, _footBgPow);
                if (gate > 1e-5)
                {
                    double quiet = QuietWeight(_footFastPow, FootFullBoostDb, FootNoBoostDb);
                    double db = footAmount * gate * quiet;
                    if (db > 0.0001) footTarget = Math.Pow(10.0, db / 20.0);
                }
            }
            double gunTarget = 1.0;
            if (gunAmount > 1e-9)
            {
                double gate = SnrGate(_gunFastPow, _gunBgPow);
                if (gate > 1e-5)
                {
                    double quiet = QuietWeight(_gunFastPow, GunFullBoostDb, GunNoBoostDb);
                    double db = gunAmount * gate * quiet;
                    if (db > 0.0001) gunTarget = Math.Pow(10.0, db / 20.0);
                }
            }

            // 3) 增益平滑（快起慢放），两个通道共用同一个总增益；总提升不超过“最大提升”
            _footGain = Approach(_footGain, footTarget, _footGainAttackCoef, _footGainReleaseCoef);
            _gunGain = Approach(_gunGain, gunTarget, _gunGainAttackCoef, _gunGainReleaseCoef);
            double gain = Math.Min(_footGain * _gunGain, maxGain);

            double zL = xL * gain;
            double zR = xR * gain;

            // 4) 2 ms 前视峰值限幅器（左右联动，保留声像）
            long t = _sampleIndex;
            float peak = (float)Math.Max(Math.Abs(zL), Math.Abs(zR));
            while (_dqCount > 0)
            {
                int back = _dqTail - 1;
                if (back < 0) back += dqCap;
                if (_dqValue[back] <= peak)
                {
                    _dqTail = back;
                    _dqCount--;
                }
                else
                {
                    break;
                }
            }
            _dqIndex[_dqTail] = t;
            _dqValue[_dqTail] = peak;
            _dqTail++;
            if (_dqTail == dqCap) _dqTail = 0;
            _dqCount++;

            long oldestAllowed = t - lookahead;
            while (_dqCount > 0 && _dqIndex[_dqHead] < oldestAllowed)
            {
                _dqHead++;
                if (_dqHead == dqCap) _dqHead = 0;
                _dqCount--;
            }

            float windowMax = _dqCount > 0 ? _dqValue[_dqHead] : 0f;
            double targetGain = windowMax > ceiling ? ceiling / windowMax : 1.0;
            _limiterGain += (targetGain - _limiterGain) *
                            (targetGain < _limiterGain ? _limiterAttackCoef : _limiterReleaseCoef);

            int pos = (int)(t % lookahead);
            float oldL = _delayL[pos];
            float oldR = _delayR[pos];
            _delayL[pos] = (float)zL;
            _delayR[pos] = (float)zR;

            double outL = oldL * _limiterGain;
            double outR = oldR * _limiterGain;
            if (outL > 0.9999) outL = 0.9999; else if (outL < -0.9999) outL = -0.9999;
            if (outR > 0.9999) outR = 0.9999; else if (outR < -0.9999) outR = -0.9999;

            data[k] = (float)outL;
            data[k + 1] = (float)outR;

            outSq += outL * outL + outR * outR;
            double ao = Math.Abs(outL); if (ao > outPeak) outPeak = ao;
            double aor = Math.Abs(outR); if (aor > outPeak) outPeak = aor;

            lastGainDb = 20.0 * Math.Log10(gain + 1e-12);
            _sampleIndex++;
        }

        double inRms = Math.Sqrt(inSq / (frames * 2));
        double outRms = Math.Sqrt(outSq / (frames * 2));
        _limiterReductionDbEnd = -20.0 * Math.Log10(_limiterGain + 1e-12);
        _metrics = new AudioMetricsSnapshot(inRms, inPeak, outRms, outPeak, lastGainDb,
            _limiterReductionDbEnd, false, frames);
    }

    private static double Approach(double current, double target, double risingCoef, double fallingCoef)
        => current + (target - current) * (target > current ? risingCoef : fallingCoef);

    private static double SnrGate(double fastPow, double bgPow)
    {
        double ratio = fastPow / (bgPow + PowerFloor);
        double t = Math.Clamp((ratio - GateMinRatio) / (GateFullRatio - GateMinRatio), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private static double QuietWeight(double fastPow, double fullBoostDb, double noBoostDb)
    {
        double db = 10.0 * Math.Log10(fastPow + 1e-15);
        double t = Math.Clamp((noBoostDb - db) / (noBoostDb - fullBoostDb), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private void ApplySettings(ProcessorSettings s)
    {
        _settings = s;
        _ceilingLinear = Math.Pow(10.0, s.CeilingDb / 20.0);
        _maxGain = Math.Pow(10.0, s.FpsMaxBoostDb / 20.0);
    }

    private void ResetProcessingState()
    {
        _footLeft = BandFilter4.Create(FootBandLowHz, FootBandHighHz);
        _footRight = BandFilter4.Create(FootBandLowHz, FootBandHighHz);
        _gunLeft = BandFilter4.Create(GunBandLowHz, GunBandHighHz);
        _gunRight = BandFilter4.Create(GunBandLowHz, GunBandHighHz);
        _footFastPow = 0;
        _gunFastPow = 0;
        _footBgPow = 0;
        _gunBgPow = 0;
        _footGain = 1.0;
        _gunGain = 1.0;
        _limiterGain = 1.0;
        _limiterReductionDbEnd = 0;
        _sampleIndex = 0;
        _dqHead = _dqTail = _dqCount = 0;
        Array.Clear(_delayL);
        Array.Clear(_delayR);
    }
}
