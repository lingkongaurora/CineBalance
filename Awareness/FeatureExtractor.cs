namespace CineBalance.Audio;

public sealed class FrameRecord
{
    public float[] Features { get; } = new float[11];
    public double IldDb { get; set; }
    public double LevelDb { get; set; }
}

/// <summary>48 kHz / 1024 窗 / 512 跳帧的 11 维声学特征提取，与 Python 训练脚本逐公式一致。</summary>
public sealed class FeatureExtractor
{
    public const int SampleRate = 48000;
    public const int Win = 1024;
    public const int Hop = 512;
    public const int Nfft = 1024;

    private readonly float[] _hann = new float[Win];
    private readonly float[] _mid = new float[Win];
    private readonly float[] _re = new float[Win];
    private readonly float[] _im = new float[Win];
    private readonly double[] _spec = new double[Nfft / 2 + 1];
    private readonly double[] _freqs = new double[Nfft / 2 + 1];
    private readonly int[] _lowBins, _midBins, _highBins, _airBins, _allBins;
    private double _prevDb = -100;
    private bool _hasPrev;

    public FeatureExtractor()
    {
        for (int i = 0; i < Win; i++) _hann[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Win));
        for (int k = 0; k <= Nfft / 2; k++) _freqs[k] = (double)k * SampleRate / Nfft;
        _lowBins = Enumerable.Range(0, Nfft / 2 + 1).Where(k => _freqs[k] >= 50 && _freqs[k] < 250).ToArray();
        _midBins = Enumerable.Range(0, Nfft / 2 + 1).Where(k => _freqs[k] >= 250 && _freqs[k] < 2000).ToArray();
        _highBins = Enumerable.Range(0, Nfft / 2 + 1).Where(k => _freqs[k] >= 2000 && _freqs[k] < 8000).ToArray();
        _airBins = Enumerable.Range(0, Nfft / 2 + 1).Where(k => _freqs[k] >= 8000 && _freqs[k] < 16000).ToArray();
        _allBins = Enumerable.Range(0, Nfft / 2 + 1).Where(k => _freqs[k] >= 50 && _freqs[k] < 16000).ToArray();
    }

    public void Reset() { _prevDb = -100; _hasPrev = false; }

    /// <summary>计算一帧完整 1024 采样窗口的特征；返回的 FrameRecord 可复用于下一阶段。</summary>
    public FrameRecord Compute(float[] left, float[] right)
    {
        double sumSq = 0, peak = 0;
        for (int i = 0; i < Win; i++)
        {
            float m = 0.5f * (left[i] + right[i]);
            _mid[i] = m;
            sumSq += (double)m * m;
            double am = Math.Abs(m);
            if (am > peak) peak = am;
        }
        double rms = Math.Sqrt(sumSq / Win + 1e-12);
        double db = 20 * Math.Log10(rms + 1e-9);
        double crest = Math.Min(peak / (rms + 1e-9), 30.0);
        int zc = 0;
        for (int i = 0; i < Win - 1; i++) if ((_mid[i] >= 0) != (_mid[i + 1] >= 0)) zc++;
        double zcr = zc / (double)(Win - 1);
        double delta = _hasPrev ? Math.Clamp(db - _prevDb, -30.0, 30.0) : 0.0;
        _prevDb = db; _hasPrev = true;

        Array.Clear(_re); Array.Clear(_im);
        for (int i = 0; i < Win; i++) _re[i] = _mid[i] * _hann[i];
        Fft();
        for (int k = 0; k <= Nfft / 2; k++) _spec[k] = _re[k] * _re[k] + _im[k] * _im[k] + 1e-12;

        static double MeanBins(double[] spec, int[] bins, int len) { double s = 0; for (int i = 0; i < len; i++) s += spec[bins[i]]; return s / len; }
        double low = MeanBins(_spec, _lowBins, _lowBins.Length);
        double mdb = MeanBins(_spec, _midBins, _midBins.Length);
        double high = MeanBins(_spec, _highBins, _highBins.Length);
        double air = MeanBins(_spec, _airBins, _airBins.Length);
        double allp = low + mdb + high + air;
        double lowr = allp > 1e-10 ? low / allp : 0.25;
        double midr = allp > 1e-10 ? mdb / allp : 0.25;
        double highr = allp > 1e-10 ? high / allp : 0.25;
        double airr = allp > 1e-10 ? air / allp : 0.25;

        double psum = 0, cnum = 0, logSum = 0, allMean = 0; int n = _allBins.Length;
        for (int i = 0; i < n; i++)
        {
            double v = _spec[_allBins[i]];
            psum += v; cnum += v * _freqs[_allBins[i]]; logSum += Math.Log(v + 1e-12); allMean += v;
        }
        allMean /= n;
        double centroid = psum > 1e-10 ? Math.Min(cnum / psum, 12000.0) / 8000.0 : 0.0;
        double flat = Math.Exp(logSum / n) / (allMean + 1e-12);
        double roll;
        if (psum > 0)
        {
            double target = psum * 0.85, cum = 0; int idx = n - 1;
            for (int i = 0; i < n; i++) { cum += _spec[_allBins[i]]; if (cum >= target) { idx = i; break; } }
            roll = Math.Min(_freqs[_allBins[idx]], 16000.0) / 12000.0;
        }
        else roll = 0.0;

        double rmsL = Math.Sqrt(SumSq(left) / Win + 1e-12), rmsR = Math.Sqrt(SumSq(right) / Win + 1e-12);
        double ild = Math.Clamp(20 * Math.Log10((rmsR + 1e-7) / (rmsL + 1e-7)), -24.0, 24.0);

        var rec = new FrameRecord { IldDb = ild, LevelDb = db };
        rec.Features[0] = (float)db;
        rec.Features[1] = (float)crest;
        rec.Features[2] = (float)zcr;
        rec.Features[3] = (float)lowr;
        rec.Features[4] = (float)midr;
        rec.Features[5] = (float)highr;
        rec.Features[6] = (float)airr;
        rec.Features[7] = (float)centroid;
        rec.Features[8] = (float)flat;
        rec.Features[9] = (float)roll;
        rec.Features[10] = (float)delta;
        return rec;
    }

    private static double SumSq(float[] arr) { double s = 0; for (int i = 0; i < Win; i++) s += (double)arr[i] * arr[i]; return s; }

    private void Fft()
    {
        int n = Nfft;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (_re[i], _re[j]) = (_re[j], _re[i]);
                (_im[i], _im[j]) = (_im[j], _im[i]);
            }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len;
            float wlenR = (float)Math.Cos(ang), wlenI = (float)Math.Sin(ang);
            int half = len >> 1;
            for (int i = 0; i < n; i += len)
            {
                float wr = 1, wi = 0;
                for (int j = 0; j < half; j++)
                {
                    int u = i + j, v = u + half;
                    float vr = _re[v] * wr - _im[v] * wi;
                    float vi = _re[v] * wi + _im[v] * wr;
                    _re[v] = _re[u] - vr; _im[v] = _im[u] - vi;
                    _re[u] += vr; _im[u] += vi;
                    float nwr = wr * wlenR - wi * wlenI;
                    wi = wr * wlenI + wi * wlenR; wr = nwr;
                }
            }
        }
    }
}
