using System.Diagnostics;
using CineBalance.Audio;

namespace CineBalance.DspTests;

/// <summary>
/// FPS 听声增强链的合成回归测试：
/// 轻声脚步 / 轻声远处枪声应被提升，响枪与持续底噪应基本不动；
/// 提升必须由左右声道完全相同的增益与延迟完成（保留 ILD/ITD），并始终受限幅保护。
/// </summary>
internal static class FpsTests
{
    private const int Sr = 48000;
    private const int ChunkFrames = 480; // 10 ms，FPS 模式的采集缓冲
    private static int _failures;

    public static int Run()
    {
        Console.WriteLine($"FPS DSP tests | {Sr} Hz stereo float | chunk {ChunkFrames} frames (10 ms)");
        var standard = ToProcessor(FpsPresets.Standard);

        // 1) 轻脚步、远处轻枪声、近距离响枪、持续噪声（底噪跟踪是否停止误提升）。
        var program = MakeFpsProgram(out double[] footTimes, out double[] gunTimes,
            out double loudGunTime, out double noiseStart, out double noiseEnd);
        var sw = Stopwatch.StartNew();
        var output = Run(program, standard, new FpsAudioChain(standard));
        sw.Stop();

        double footGain = 0, gunGain = 0;
        foreach (double t in footTimes) footGain += GainDb(program, output, t, 0.085, standard);
        foreach (double t in gunTimes) gunGain += GainDb(program, output, t, 0.100, standard);
        footGain /= footTimes.Length;
        gunGain /= gunTimes.Length;
        double loudGunGain = GainDb(program, output, loudGunTime, 0.160, standard);
        double noiseGain = GainDb(program, output, noiseEnd - 0.750, 0.650, standard);
        Console.WriteLine(
            $"FPS gains: quiet footsteps {footGain:+0.00;-0.00} dB | quiet distant gunshots {gunGain:+0.00;-0.00} dB | " +
            $"loud near gunshot {loudGunGain:+0.00;-0.00} dB | steady noise {noiseGain:+0.00;-0.00} dB");

        Check(footGain >= 2.5, "quiet footsteps are lifted (>= +2.5 dB)");
        Check(gunGain >= 2.5, "quiet distant gunshots are lifted (>= +2.5 dB)");
        Check(loudGunGain <= 1.5, "loud near gunshot is left nearly untouched (<= +1.5 dB)");
        Check(noiseGain <= 1.0, "steady noise/hum is not continuously boosted (<= +1.0 dB)");
        Check(output.All(float.IsFinite), "all FPS output samples finite");

        double ceiling = Math.Pow(10, standard.CeilingDb / 20.0);
        Check(MaxAbs(output) <= ceiling + 0.0005, "FPS output peak stays under ceiling (no clipping)");

        double audioSeconds = program.Length / 2.0 / Sr;
        double elapsedSeconds = sw.Elapsed.TotalSeconds;
        Console.WriteLine(
            $"FPS processing {audioSeconds:F1} s audio took {sw.ElapsedMilliseconds} ms (realtime x{audioSeconds / elapsedSeconds:F0})");
        Check(elapsedSeconds < audioSeconds * 0.25, "FPS processing faster than 25% of realtime");
        Check(new FpsAudioChain(standard).LookaheadFrames == (int)Math.Round(0.002 * Sr),
            "FPS lookahead is 2 ms (96 frames at 48 kHz)");

        // 2) 旁路逐位直通。
        var bypass = Run(program, standard with { Bypass = true }, new FpsAudioChain(standard with { Bypass = true }));
        bool identical = true;
        for (int i = 0; i < program.Length; i++)
        {
            if (BitConverter.SingleToInt32Bits(program[i]) != BitConverter.SingleToInt32Bits(bypass[i]))
            {
                identical = false;
                break;
            }
        }
        Check(identical, "FPS bypass is bit-exact pass-through");

        // 3) 空间线索：左右声道使用同一增益与同一延迟 → ILD（声道能量比）与 ITD（声道时间差）保持不变。
        TestSpatialCues(standard);

        // 4) 所有 FPS 预设与极值都必须受限幅保护、输出有限。
        var cases = new List<(string Name, ProcessorSettings Settings)>();
        foreach (var preset in FpsPresets.All)
            cases.Add(("fps-" + preset.Name, ToProcessor(preset)));
        cases.Add(("fps-max-12dB", new ProcessorSettings
        {
            Mode = ProcessingMode.Fps, FootstepBoost = 1.0, GunshotBoost = 1.0,
            FpsMaxBoostDb = 12.0, CeilingDb = -0.2
        }.Normalized()));
        cases.Add(("fps-zero-boost", new ProcessorSettings
        {
            Mode = ProcessingMode.Fps, FootstepBoost = 0.0, GunshotBoost = 0.0,
            FpsMaxBoostDb = 0.0, CeilingDb = -12.0
        }.Normalized()));
        foreach (var (name, settings) in cases)
        {
            var o = Run(program, settings, new FpsAudioChain(settings));
            double c = Math.Pow(10, settings.CeilingDb / 20.0);
            bool ok = o.All(float.IsFinite) && MaxAbs(o) <= c + 0.0005;
            Console.WriteLine($"FPS preset [{name}] peak {Db(MaxAbs(o)):F2} dBFS, ceiling {settings.CeilingDb:F1} dB -> {(ok ? "OK" : "FAIL")}");
            Check(ok, $"FPS preset {name} stays under ceiling and finite");
        }

        // 5) 归一化边界。
        var clamped = new ProcessorSettings
        {
            Mode = ProcessingMode.Fps, FootstepBoost = -1, GunshotBoost = 2, FpsMaxBoostDb = 99, CeilingDb = 0
        }.Normalized();
        Check(clamped.Mode == ProcessingMode.Fps && clamped.FootstepBoost == 0 && clamped.GunshotBoost == 1 &&
              clamped.FpsMaxBoostDb == 12.0 && clamped.CeilingDb == -0.2,
            "FPS settings normalization clamps to safe ranges");

        // 6) 运行中切换滑块/旁路不产生非有限值。
        {
            var chain = new FpsAudioChain(standard);
            var buffer = (float[])program.Clone();
            int position = 0, step = 0;
            bool finite = true;
            while (position < buffer.Length)
            {
                int length = Math.Min(ChunkFrames * 2, buffer.Length - position);
                if (step == 100) chain.SetSettings(standard with { Bypass = true });
                if (step == 200) chain.SetSettings(standard with
                {
                    FootstepBoost = 1.0, GunshotBoost = 0.8, FpsMaxBoostDb = 12, CeilingDb = -2
                });
                if (step == 300) chain.SetSettings(standard with { Bypass = false });
                chain.Process(buffer.AsSpan(position, length));
                for (int i = 0; i < length; i++)
                    if (!float.IsFinite(buffer[position + i])) finite = false;
                position += length;
                step++;
            }
            Check(finite, "FPS live parameter and bypass switching stays finite");
        }

        // 7) 异常长度输入。
        {
            var chain = new FpsAudioChain(standard);
            Span<float> odd = stackalloc float[] { 0.5f };
            chain.Process(odd);
            Check(chain.Metrics.Frames == 0, "FPS odd sample count ignored safely");
        }

        Console.WriteLine(_failures == 0 ? "ALL FPS DSP TESTS PASSED" : $"{_failures} FPS DSP TEST(S) FAILED");
        return _failures;
    }

    private static void TestSpatialCues(ProcessorSettings standard)
    {
        int frames = (int)(3.0 * Sr);
        var input = new float[frames * 2];
        var random = new Random(77);

        // 事件 A：轻高频瞬态，左声道幅度 1.0，右声道延迟 15 个采样、幅度 0.45（ILD≈6.9 dB，ITD=0.3125 ms）。
        int gunStart = (int)(0.70 * Sr), gunLen = (int)(0.160 * Sr), gunLag = 15;
        var gunMono = new double[gunLen + gunLag];
        double prev = 0;
        for (int i = 0; i < gunLen; i++)
        {
            double t = i / (double)Sr;
            double env = (1 - Math.Exp(-t / 0.0012)) * Math.Exp(-t / 0.030);
            double white = random.NextDouble() * 2 - 1;
            double high = white - 0.88 * prev;
            prev = white;
            gunMono[i] = 0.034 * env * (0.78 * high + 0.30 * Math.Sin(2 * Math.PI * 2600 * t));
        }
        for (int i = 0; i < gunMono.Length; i++)
        {
            int f = gunStart + i;
            if (f >= frames) break;
            input[f * 2] += (float)gunMono[i];
            if (i >= gunLag) input[f * 2 + 1] += (float)(gunMono[i - gunLag] * 0.45);
        }

        // 事件 B：轻脚步，左声道幅度 1.0，右声道延迟 20 个采样、幅度 0.40（ILD≈8 dB，ITD≈0.417 ms）。
        int footStart = (int)(1.65 * Sr), footLen = (int)(0.140 * Sr), footLag = 20;
        var footMono = new double[footLen + footLag];
        double lp = 0;
        for (int i = 0; i < footLen; i++)
        {
            double t = i / (double)Sr;
            double env = (1 - Math.Exp(-t / 0.002)) * Math.Exp(-t / 0.050);
            double white = random.NextDouble() * 2 - 1;
            lp += (white - lp) * 0.06;
            footMono[i] = 0.040 * env * (0.85 * Math.Sin(2 * Math.PI * 108 * t) + 0.90 * lp);
        }
        for (int i = 0; i < footMono.Length; i++)
        {
            int f = footStart + i;
            if (f >= frames) break;
            input[f * 2] += (float)footMono[i];
            if (i >= footLag) input[f * 2 + 1] += (float)(footMono[i - footLag] * 0.40);
        }

        var chain = new FpsAudioChain(standard);
        var output = Run(input, standard, chain);
        int delay = chain.LookaheadFrames;

        for (int e = 0; e < 2; e++)
        {
            int start = e == 0 ? gunStart : footStart;
            int len = e == 0 ? gunLen : footLen;
            int lag = e == 0 ? gunLag : footLag;
            double inL = RmsChannel(input, start, start + len, 0);
            double inR = RmsChannel(input, start, start + len, 1);
            double outL = RmsChannel(output, start + delay, start + len + delay, 0);
            double outR = RmsChannel(output, start + delay, start + len + delay, 1);
            double gain = Db((outL + outR) / (inL + inR));
            double ildIn = Db(inL) - Db(inR);
            double ildOut = Db(outL) - Db(outR);
            int inputLag = BestLag(input, start, len, 40);
            int outputLag = BestLag(output, start + delay, len, 40);
            Console.WriteLine(
                $"FPS spatial event {e + 1}: gain {gain:+0.00;-0.00} dB | ILD in {ildIn:F3} dB out {ildOut:F3} dB | " +
                $"ITD lag in {inputLag} out {outputLag} samples");
            Check(gain > 1.0, $"spatial event {e + 1}: enhancement is active");
            // 增益在瞬态升降过程中随时间变化，而右耳内容相对左耳存在 ITD；
            // 同一个时变增益在不同时间点取样，会让窗口能量比出现极小的暂态偏差（实测 <0.06 dB）。
            // 0.1 dB 远小于人耳可察觉的 ILD 差异，且两耳逐采样使用完全相同的增益。
            Check(Math.Abs(ildIn - ildOut) < 0.10, $"spatial event {e + 1}: interaural level difference preserved within 0.1 dB");
            Check(inputLag == lag && outputLag == lag, $"spatial event {e + 1}: interaural time difference preserved");
        }
    }

    private static int BestLag(float[] stereo, int start, int length, int maxLag)
    {
        int bestLag = -1;
        double best = double.NegativeInfinity;
        for (int lag = 0; lag <= maxLag; lag++)
        {
            double sum = 0;
            for (int i = 0; i < length; i++)
            {
                int l = start + i, r = start + i + lag;
                if (r * 2 + 1 >= stereo.Length || l * 2 >= stereo.Length) break;
                sum += stereo[l * 2] * stereo[r * 2 + 1];
            }
            if (sum > best) { best = sum; bestLag = lag; }
        }
        return bestLag;
    }

    private static float[] MakeFpsProgram(out double[] footTimes, out double[] gunTimes,
        out double loudGunTime, out double noiseStart, out double noiseEnd)
    {
        const double totalSeconds = 9.8;
        int frames = (int)(totalSeconds * Sr);
        var buf = new float[frames * 2];
        footTimes = new[] { 0.60, 1.15, 1.70 };
        gunTimes = new[] { 2.45, 3.00, 3.55 };
        loudGunTime = 4.30;
        noiseStart = 5.20;
        noiseEnd = 9.40;
        var random = new Random(1234);

        // 轻脚步（低中频闷响 + 短促落地噪声），三种声像。
        double[][] footPans = { new[] { 1.00, 0.40 }, new[] { 0.707, 0.707 }, new[] { 0.40, 1.00 } };
        for (int e = 0; e < footTimes.Length; e++)
        {
            int start = (int)(footTimes[e] * Sr), len = (int)(0.095 * Sr);
            double lp = 0;
            for (int i = 0; i < len; i++)
            {
                double t = i / (double)Sr;
                double env = (1 - Math.Exp(-t / 0.0018)) * Math.Exp(-t / 0.036);
                double white = random.NextDouble() * 2 - 1;
                lp += (white - lp) * 0.07;
                double s = 0.050 * env * (0.80 * Math.Sin(2 * Math.PI * 105 * t) + 0.85 * lp);
                AddSample(buf, start + i, s * footPans[e][0], s * footPans[e][1]);
            }
        }

        // 远处轻枪声（高频清脆瞬态为主），三种声像。
        double[][] gunPans = { new[] { 1.00, 0.40 }, new[] { 0.707, 0.707 }, new[] { 0.40, 1.00 } };
        for (int e = 0; e < gunTimes.Length; e++)
        {
            int start = (int)(gunTimes[e] * Sr), len = (int)(0.110 * Sr);
            double prevWhite = 0;
            for (int i = 0; i < len; i++)
            {
                double t = i / (double)Sr;
                double env = (1 - Math.Exp(-t / 0.0008)) * Math.Exp(-t / 0.022);
                double white = random.NextDouble() * 2 - 1;
                double high = white - 0.90 * prevWhite;
                prevWhite = white;
                double s = 0.030 * env * (0.80 * high + 0.28 * Math.Sin(2 * Math.PI * 2300 * t));
                AddSample(buf, start + i, s * gunPans[e][0], s * gunPans[e][1]);
            }
        }

        // 近距离响枪：又响又宽，低频冲击和高频爆裂同时存在，不应被明显提升。
        {
            int start = (int)(loudGunTime * Sr), len = (int)(0.200 * Sr);
            double prevWhite = 0;
            for (int i = 0; i < len; i++)
            {
                double t = i / (double)Sr;
                double env = (1 - Math.Exp(-t / 0.0008)) * Math.Exp(-t / 0.050);
                double white = random.NextDouble() * 2 - 1;
                double high = white - 0.88 * prevWhite;
                prevWhite = white;
                double s = env * (0.58 * high + 0.42 * Math.Sin(2 * Math.PI * 75 * t) + 0.30 * Math.Sin(2 * Math.PI * 220 * t));
                s = Math.Clamp(s, -0.96, 0.96);
                AddSample(buf, start + i, s, s);
            }
        }

        // 持续环境噪声/引擎声：底噪跟踪应在一段时间后停止提升，避免把常驻声音越抬越响。
        {
            int start = (int)(noiseStart * Sr), end = (int)(noiseEnd * Sr);
            double lp1 = 0, lp2 = 0;
            for (int f = start; f < end; f++)
            {
                double t = (f - start) / (double)Sr;
                double ramp = Math.Min(1.0, t / 0.04) * Math.Min(1.0, (noiseEnd - noiseStart - t) / 0.04);
                double white = random.NextDouble() * 2 - 1;
                lp1 += (white - lp1) * 0.08;
                lp2 += (lp1 - lp2) * 0.03;
                double s = ramp * 0.022 * (0.55 * white + 1.8 * lp2 + 0.60 * Math.Sin(2 * Math.PI * 118 * t));
                AddSample(buf, f, s * 0.80, s);
            }
        }
        return buf;
    }

    private static void AddSample(float[] buf, int frame, double left, double right)
    {
        if (frame < 0 || frame * 2 + 1 >= buf.Length) return;
        buf[frame * 2] += (float)left;
        buf[frame * 2 + 1] += (float)right;
    }

    private static ProcessorSettings ToProcessor(FpsPreset p) => new ProcessorSettings
    {
        Mode = ProcessingMode.Fps,
        FootstepBoost = p.FootstepBoost,
        GunshotBoost = p.GunshotBoost,
        FpsMaxBoostDb = p.MaxBoostDb,
        CeilingDb = p.CeilingDb,
        VolumeDb = p.VolumeDb
    }.Normalized();

    private static float[] Run(float[] source, ProcessorSettings settings, FpsAudioChain chain)
    {
        var destination = (float[])source.Clone();
        for (int position = 0; position < destination.Length; position += ChunkFrames * 2)
        {
            int length = Math.Min(ChunkFrames * 2, destination.Length - position);
            chain.Process(destination.AsSpan(position, length));
        }
        return destination;
    }

    private static double GainDb(float[] input, float[] output, double startSeconds, double durationSeconds, ProcessorSettings settings)
    {
        int start = (int)(startSeconds * Sr);
        int end = Math.Min(input.Length / 2, start + (int)(durationSeconds * Sr));
        int delay = (int)Math.Round(0.002 * Sr);
        double inSum = 0, outSum = 0;
        for (int f = start; f < end; f++)
        {
            for (int c = 0; c < 2; c++)
            {
                double x = input[f * 2 + c];
                double y = output[(f + delay) * 2 + c];
                inSum += x * x;
                outSum += y * y;
            }
        }
        return 10.0 * Math.Log10((outSum + 1e-15) / (inSum + 1e-15));
    }

    private static double RmsChannel(float[] stereo, int startFrame, int endFrame, int channel)
    {
        double sum = 0;
        int count = Math.Max(0, endFrame - startFrame);
        for (int f = startFrame; f < endFrame; f++)
        {
            double v = stereo[f * 2 + channel];
            sum += v * v;
        }
        return Math.Sqrt(sum / Math.Max(1, count));
    }

    private static double MaxAbs(float[] buffer)
    {
        double peak = 0;
        foreach (float v in buffer) peak = Math.Max(peak, Math.Abs(v));
        return peak;
    }

    private static double Db(double linear) => 20.0 * Math.Log10(Math.Max(linear, 1e-12));

    private static void Check(bool condition, string name)
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        if (!condition) _failures++;
    }
}
