namespace CineBalance.Audio;

/// <summary>
/// 实时电影音频处理链（48 kHz 立体声浮点）：
///   EQ（低切 + 对白临场感）
///   → 快速压缩器（压住爆炸、枪声等瞬态大音量）
///   → 慢速响度平衡器（把轻声对白抬到目标响度、把持续大音量拉回）
///   → 5 ms 前视峰值限幅器（严格不超过上限，防破音）。
/// 处理在声音采集回调线程上同步执行，不使用任何分配。
/// </summary>
public sealed class AudioChain : IAudioProcessor
{
    public const double SampleRate = 48000.0;
    public const int Channels = 2;

    // —— 压缩器（固定阈值，强度只改变压缩比）——
    private const double CompThresholdDb = -24.0;
    private const double CompKneeDb = 8.0;

    // —— 响度平衡器 ——
    private const double LevelTargetDb = -20.0;   // 目标 RMS 响度（再加「整体音量」偏移）
    private const double LevelGateDb = -55.0;     // 低于此电平视为静音，冻结增益，避免抬升底噪
    private const double LevelMinDb = -18.0;
    private const double LevelMaxDb = 18.0;

    // —— 限幅器 ——
    private const double LimiterLookaheadSeconds = 0.005;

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

    private readonly double _fastAttackCoef;
    private readonly double _fastReleaseCoef;
    private readonly double _slowAttackCoef;
    private readonly double _slowReleaseCoef;
    private readonly double _levelDownCoef;
    private readonly double _levelUpCoef;
    private readonly double _limiterAttackCoef;
    private readonly double _limiterReleaseCoef;

    private ChannelEq _eqLeft;
    private ChannelEq _eqRight;

    private ProcessorSettings _pending = ProcessorSettings.Default;
    private ProcessorSettings _settings = ProcessorSettings.Default;
    private double _appliedClarity = -1.0;

    private double _fastEnv;
    private double _slowEnv;
    private double _levelGainDb;
    private double _compReductionDbEnd;
    private double _limiterGain = 1.0;
    private double _limiterReductionDbEnd;
    private double _ceilingLinear = 0.891251;

    private long _sampleIndex;
    private bool _wasBypassed;
    private AudioMetricsSnapshot _metrics = new(0, 0, 0, 0, 0, 0, false, 0);

    public AudioChain(ProcessorSettings? initial = null)
    {
        if (initial != null) _pending = initial.Normalized();
        _settings = _pending;

        _fastAttackCoef = 1.0 - Math.Exp(-1.0 / (0.006 * SampleRate));
        _fastReleaseCoef = 1.0 - Math.Exp(-1.0 / (0.120 * SampleRate));
        _slowAttackCoef = 1.0 - Math.Exp(-1.0 / (0.025 * SampleRate));
        _slowReleaseCoef = 1.0 - Math.Exp(-1.0 / (0.280 * SampleRate));
        _levelDownCoef = 1.0 - Math.Exp(-1.0 / (0.040 * SampleRate));
        _levelUpCoef = 1.0 - Math.Exp(-1.0 / (0.220 * SampleRate));
        _limiterAttackCoef = 1.0 - Math.Exp(-1.0 / (0.0003 * SampleRate));
        _limiterReleaseCoef = 1.0 - Math.Exp(-1.0 / (0.080 * SampleRate));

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
        {
            ApplySettings(pending);
        }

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

        double strength = _settings.Strength;
        double slope = 1.0 - 1.0 / (1.0 + 5.0 * strength);
        double targetDb = LevelTargetDb + _settings.VolumeDb;
        double ceiling = _ceilingLinear;
        int lookahead = _lookahead;
        int dqCap = _dqCapacity;

        double inSq = 0, inPeak = 0, outSq = 0, outPeak = 0;
        double lastCompReduction = 0, lastLevelGain = 0;

        for (int i = 0; i < frames; i++)
        {
            int k = i * 2;
            double xL = data[k];
            double xR = data[k + 1];

            inSq += xL * xL + xR * xR;
            double peakL = Math.Abs(xL); if (peakL > inPeak) inPeak = peakL;
            double peakR = Math.Abs(xR); if (peakR > inPeak) inPeak = peakR;

            // 1) 对白均衡（左右声道独立状态）
            double fL = _eqLeft.Process(xL);
            double fR = _eqRight.Process(xR);

            // 2) 快速 RMS 包络 → 压缩器
            double pow = 0.5 * (fL * fL + fR * fR);
            _fastEnv += (pow - _fastEnv) * (pow > _fastEnv ? _fastAttackCoef : _fastReleaseCoef);
            double envDb = 10.0 * Math.Log10(_fastEnv + 1e-15);
            double over = envDb - CompThresholdDb;
            double reductionDb;
            if (over >= CompKneeDb * 0.5)
            {
                reductionDb = slope * over;
            }
            else if (over > -CompKneeDb * 0.5)
            {
                double kneeT = over + CompKneeDb * 0.5;
                reductionDb = slope * kneeT * kneeT / (2.0 * CompKneeDb);
            }
            else
            {
                reductionDb = 0.0;
            }
            double compGain = Math.Pow(10.0, -reductionDb / 20.0);
            double yL = fL * compGain;
            double yR = fR * compGain;

            // 3) 慢速响度包络 → 响度平衡器
            double powY = 0.5 * (yL * yL + yR * yR);
            _slowEnv += (powY - _slowEnv) * (powY > _slowEnv ? _slowAttackCoef : _slowReleaseCoef);
            double slowDb = 10.0 * Math.Log10(_slowEnv + 1e-15);
            double wantDb;
            if (slowDb < LevelGateDb)
            {
                wantDb = _levelGainDb; // 静音/底噪：保持当前增益
            }
            else
            {
                wantDb = strength * (targetDb - slowDb);
                if (wantDb > LevelMaxDb) wantDb = LevelMaxDb;
                else if (wantDb < LevelMinDb) wantDb = LevelMinDb;
            }
            _levelGainDb += (wantDb - _levelGainDb) * (wantDb < _levelGainDb ? _levelDownCoef : _levelUpCoef);
            double levelGain = Math.Pow(10.0, _levelGainDb / 20.0);
            double zL = yL * levelGain;
            double zR = yR * levelGain;

            // 4) 前视峰值限幅器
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

            lastCompReduction = reductionDb;
            lastLevelGain = _levelGainDb;
            _sampleIndex++;
        }

        double inRms = Math.Sqrt(inSq / (frames * 2));
        double outRms = Math.Sqrt(outSq / (frames * 2));
        _compReductionDbEnd = lastCompReduction;
        _limiterReductionDbEnd = -20.0 * Math.Log10(_limiterGain + 1e-12);
        double gainChange = lastLevelGain - lastCompReduction;
        _metrics = new AudioMetricsSnapshot(inRms, inPeak, outRms, outPeak, gainChange, _limiterReductionDbEnd, false, frames);
    }

    private void ApplySettings(ProcessorSettings s)
    {
        _settings = s;
        if (Math.Abs(s.Clarity - _appliedClarity) > 1e-9)
        {
            var left = ChannelEq.Create(SampleRate, s.Clarity);
            var right = ChannelEq.Create(SampleRate, s.Clarity);
            if (_appliedClarity >= 0)
            {
                left = left.WithStatesOf(_eqLeft);
                right = right.WithStatesOf(_eqRight);
            }
            _eqLeft = left;
            _eqRight = right;
            _appliedClarity = s.Clarity;
        }
        _ceilingLinear = Math.Pow(10.0, s.CeilingDb / 20.0);
    }

    private void ResetProcessingState()
    {
        _eqLeft = ChannelEq.Create(SampleRate, _settings.Clarity);
        _eqRight = ChannelEq.Create(SampleRate, _settings.Clarity);
        _appliedClarity = _settings.Clarity;
        _fastEnv = 0;
        _slowEnv = 0;
        _levelGainDb = 0;
        _limiterGain = 1.0;
        _sampleIndex = 0;
        _dqHead = _dqTail = _dqCount = 0;
        _compReductionDbEnd = 0;
        _limiterReductionDbEnd = 0;
        Array.Clear(_delayL);
        Array.Clear(_delayR);
    }
}
