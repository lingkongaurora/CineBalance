using System.Diagnostics;
using CineBalance;
using CineBalance.Audio;

namespace CineBalance.DspTests;

/// <summary>
/// 无第三方测试框架依赖的 DSP 回归测试。
/// 生成合成的“轻声对白 → 大场面爆炸 → 轻声对白 → 静音 → 对白”，验证
/// 对白提升、大场面压制、动态范围收窄、峰值限幅、旁路直通和实时性能。
/// </summary>
internal static class Program
{
    private const int Sr = 48000;
    private const int ChunkFrames = 960; // 20 ms，与真实采集回调块一致
    private static int _failures;

    private static int Main()
    {
        Console.WriteLine($"CineBalance DSP tests | {Sr} Hz stereo float | chunk {ChunkFrames} frames");

        float[] quiet = MakeDialogue((int)(6.0 * Sr));
        float[] loud = MakeExplosion((int)(3.0 * Sr));
        float[] tail = MakeDialogue((int)(2.0 * Sr));
        float[] input = Concat(quiet, loud, quiet, new float[(int)(1.5 * Sr) * 2], tail);
        int totalFrames = input.Length / 2;

        int qEnd = (int)(6.0 * Sr);
        int lEnd = qEnd + (int)(3.0 * Sr);
        int q2End = lEnd + (int)(6.0 * Sr);
        int silEnd = q2End + (int)(1.5 * Sr);
        int tailEnd = silEnd + (int)(2.0 * Sr);

        var inQ = Measure(input, 0, qEnd);
        var inL = Measure(input, qEnd, lEnd);
        var inQ2 = Measure(input, lEnd, q2End);
        var inTail = Measure(input, silEnd, tailEnd);
        Console.WriteLine(
            $"INPUT  quiet {Db(inQ.rms):F2} dBFS / peak {Db(inQ.peak):F2} | " +
            $"loud {Db(inL.rms):F2} dBFS / peak {Db(inL.peak):F2} | " +
            $"quiet2 {Db(inQ2.rms):F2} dBFS | tail {Db(inTail.rms):F2} dBFS");

        Check(inL.peak > 0.95 && inL.peak < 1.0, "test signal loud peak within range");

        // 1) 标准预设：核心听感目标与性能。
        var standard = ToProcessor(Presets.Standard);
        var sw = Stopwatch.StartNew();
        var output = Run(input, standard);
        sw.Stop();

        var outQ = Measure(output, (int)(0.3 * Sr), qEnd);
        var outL = Measure(output, qEnd + (int)(0.1 * Sr), lEnd - (int)(0.2 * Sr));
        var outQ2 = Measure(output, lEnd + (int)(0.4 * Sr), q2End);
        var outInitial = Measure(output, 0, (int)(0.004 * Sr));
        var outSilence = Measure(output, q2End + (int)(0.5 * Sr), silEnd);
        var outTail = Measure(output, silEnd + (int)(0.4 * Sr), tailEnd);

        Console.WriteLine(
            $"OUTPUT quiet {Db(outQ.rms):F2} dBFS / peak {Db(outQ.peak):F2} | " +
            $"loud {Db(outL.rms):F2} dBFS / peak {Db(outL.peak):F2} | " +
            $"quiet2 {Db(outQ2.rms):F2} dBFS | silence {Db(outSilence.rms):F1} dBFS | " +
            $"tail {Db(outTail.rms):F2} dBFS");

        Check(Math.Abs(Db(outQ.rms) - Db(outQ2.rms)) < 1.5, "quiet dialogue steady across scene boundary");
        Check(Db(outQ.rms) - Db(inQ.rms) > 8.0, "quiet dialogue is lifted (>= +8 dB)");
        Check(Db(outL.rms) - Db(inL.rms) < -6.0, "loud scene is tamed (<= -6 dB RMS)");

        double inRange = Db(inL.rms) - Db(inQ.rms);
        double outRange = Math.Max(Db(outL.rms), Db(outQ2.rms)) - Math.Min(Db(outL.rms), Db(outQ2.rms));
        Console.WriteLine($"Dynamic range between dialogue and loud scene: input {inRange:F1} dB -> output {outRange:F1} dB");
        Check(outRange < inRange - 10.0, "dialogue-vs-loud dynamic range narrowed by >= 10 dB");
        Check(Db(outQ.peak) <= standard.CeilingDb + 0.05, "quiet peak under ceiling");
        Check(Db(outL.peak) <= standard.CeilingDb + 0.05, "loud peak below ceiling (no clipping)");
        Check(output.All(float.IsFinite), "all output samples finite");
        Check(Db(outInitial.rms) < -100, "initial lookahead silence is clean");
        Check(Db(outSilence.rms) < -95, "digital silence stays silent (no noise pumping)");
        Check(Db(outTail.rms) - Db(inTail.rms) > 6.0, "speech resumes correctly after silence");

        double elapsedSeconds = sw.Elapsed.TotalSeconds;
        double audioSeconds = totalFrames / (double)Sr;
        Console.WriteLine($"Processing {audioSeconds:F1} s audio took {sw.ElapsedMilliseconds} ms (realtime x{audioSeconds / elapsedSeconds:F0})");
        Check(elapsedSeconds < audioSeconds * 0.25, "processing faster than 25% of realtime");

        // 2) 旁路必须逐位直通。
        var bypassOut = Run(input, standard with { Bypass = true });
        bool identical = true;
        for (int i = 0; i < input.Length; i++)
        {
            if (BitConverter.SingleToInt32Bits(input[i]) != BitConverter.SingleToInt32Bits(bypassOut[i]))
            {
                identical = false;
                break;
            }
        }
        Check(identical, "bypass is bit-exact pass-through");

        // 3) 所有内置预设以及参数极值都必须受限幅器保护且输出有限。
        var cases = new List<(string Name, ProcessorSettings Settings)>();
        foreach (var preset in Presets.All)
        {
            cases.Add((preset.Name, ToProcessor(preset)));
        }
        cases.Add(("max volume +6 dB / ceiling -0.2", new ProcessorSettings
        {
            Strength = 1.0, Clarity = 1.0, VolumeDb = 6.0, CeilingDb = -0.2
        }.Normalized()));
        cases.Add(("min strength / volume -18 dB / ceiling -12", new ProcessorSettings
        {
            Strength = 0.0, Clarity = 0.0, VolumeDb = -18.0, CeilingDb = -12.0
        }.Normalized()));

        foreach (var (name, settings) in cases)
        {
            var o = Run(input, settings);
            var oq = Measure(o, (int)(0.3 * Sr), qEnd);
            var ol = Measure(o, qEnd + (int)(0.1 * Sr), lEnd - (int)(0.2 * Sr));
            double ceiling = Math.Pow(10, settings.CeilingDb / 20.0);
            bool peakOk = ol.peak <= ceiling + 0.0005 && oq.peak <= ceiling + 0.0005;
            bool allFinite = o.All(float.IsFinite);
            Console.WriteLine(
                $"preset [{name}] quiet {Db(oq.rms):F1} dB, loud {Db(ol.rms):F1} dB, " +
                $"peaks {Db(oq.peak):F2}/{Db(ol.peak):F2} dBFS, ceiling {settings.CeilingDb:F1} dB -> " +
                $"{(peakOk && allFinite ? "OK" : "FAIL")}");
            Check(peakOk && allFinite, $"preset {name} stays under ceiling and finite");
        }

        // 4) 参数归一化边界。
        var clamped = new ProcessorSettings
        {
            Strength = 2.0, Clarity = -1.0, VolumeDb = 99.0, CeilingDb = 0.0
        }.Normalized();
        Check(clamped.Strength == 1.0 && clamped.Clarity == 0.0 &&
              clamped.VolumeDb == 6.0 && clamped.CeilingDb == -0.2,
            "settings normalization clamps to safe ranges");

        // 5) 运行中切换参数/旁路不产生非有限值。
        {
            var chain = new AudioChain(standard);
            var buffer = (float[])input.Clone();
            int position = 0;
            int step = 0;
            bool finite = true;
            while (position < buffer.Length)
            {
                int length = Math.Min(ChunkFrames * 2, buffer.Length - position);
                if (step == 100) chain.SetSettings(standard with { Bypass = true });
                if (step == 200) chain.SetSettings(standard with { Strength = 0.95, Clarity = 0.7, VolumeDb = 3, CeilingDb = -2 });
                if (step == 300) chain.SetSettings(standard with { Bypass = false });
                chain.Process(buffer.AsSpan(position, length));
                for (int i = 0; i < length; i++)
                {
                    if (!float.IsFinite(buffer[position + i])) finite = false;
                }
                position += length;
                step++;
            }
            Check(finite, "live parameter and bypass switching stays finite");
        }

        // 6) 异常长度输入不应崩溃。
        {
            var chain = new AudioChain(standard);
            Span<float> odd = stackalloc float[] { 0.5f };
            chain.Process(odd);
            Check(chain.Metrics.Frames == 0, "odd sample count ignored safely");
        }

        _failures += FpsTests.Run();
        _failures += AwarenessTests.Run();

        Console.WriteLine(_failures == 0 ? "ALL DSP TESTS PASSED" : $"{_failures} DSP TEST(S) FAILED");
        return _failures == 0 ? 0 : 1;
    }

    private static ProcessorSettings ToProcessor(Preset preset) => new ProcessorSettings
    {
        Strength = preset.Strength,
        Clarity = preset.Clarity,
        VolumeDb = preset.VolumeDb,
        CeilingDb = preset.CeilingDb
    }.Normalized();

    private static float[] Run(float[] source, ProcessorSettings settings)
    {
        var chain = new AudioChain(settings);
        var destination = (float[])source.Clone();
        for (int position = 0; position < destination.Length; position += ChunkFrames * 2)
        {
            int length = Math.Min(ChunkFrames * 2, destination.Length - position);
            chain.Process(destination.AsSpan(position, length));
        }
        return destination;
    }

    private static (double rms, double peak) Measure(float[] buffer, int startFrame, int endFrame)
    {
        double sumSquares = 0;
        double peak = 0;
        for (int frame = startFrame; frame < endFrame; frame++)
        {
            for (int channel = 0; channel < 2; channel++)
            {
                double value = buffer[frame * 2 + channel];
                sumSquares += value * value;
                peak = Math.Max(peak, Math.Abs(value));
            }
        }
        int count = (endFrame - startFrame) * 2;
        return (Math.Sqrt(sumSquares / count), peak);
    }

    private static double Db(double linear) => 20.0 * Math.Log10(Math.Max(linear, 1e-12));

    private static void Check(bool condition, string name)
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        if (!condition) _failures++;
    }

    private static float[] MakeDialogue(int frames)
    {
        var random = new Random(7);
        var buffer = new float[frames * 2];
        double phase1 = 0, phase2 = 0, phase3 = 0, phase4 = 0;
        for (int frame = 0; frame < frames; frame++)
        {
            double t = frame / (double)Sr;
            // 类似念白的音节包络（约 2.2 Hz）叠加轻微气息噪声。
            double envelope = 0.25 + 0.75 * Math.Pow(Math.Abs(Math.Sin(2 * Math.PI * 2.2 * t + 0.3)), 0.7);
            envelope *= 0.75 + 0.25 * Math.Sin(2 * Math.PI * 0.7 * t);
            double f0 = 180 + 50 * Math.Sin(2 * Math.PI * 1.3 * t);
            phase1 += 2 * Math.PI * f0 / Sr;
            phase2 += 2 * Math.PI * 620 / Sr;
            phase3 += 2 * Math.PI * 1450 / Sr;
            phase4 += 2 * Math.PI * 2600 / Sr;
            double value = 0.0060 * Math.Sin(phase1) + 0.0065 * Math.Sin(phase2) +
                           0.0050 * Math.Sin(phase3) + 0.0025 * Math.Sin(phase4);
            value *= envelope;
            value += (random.NextDouble() * 2 - 1) * 0.0008 * envelope;
            // 左右声道略有差异，模拟立体声对白。
            buffer[frame * 2] = (float)(value * (1.0 + 0.08 * Math.Sin(2 * Math.PI * 0.31 * t)));
            buffer[frame * 2 + 1] = (float)(value * (1.0 - 0.08 * Math.Sin(2 * Math.PI * 0.31 * t)));
        }
        return buffer;
    }

    private static float[] MakeExplosion(int frames)
    {
        var random = new Random(42);
        var buffer = new float[frames * 2];
        double lowPass = 0;
        for (int frame = 0; frame < frames; frame++)
        {
            double t = frame / (double)Sr;
            double envelope = Math.Exp(-t * 0.75) * 0.6 + 0.4;
            envelope *= t < 0.02 ? t / 0.02 : 1.0;
            envelope *= t > 2.5 ? Math.Max(0, (3.0 - t) / 0.5) : 1.0;
            double noise = random.NextDouble() * 2 - 1;
            lowPass += (noise - lowPass) * 0.12;
            double sample = 0.52 * Math.Sin(2 * Math.PI * 48 * t) +
                            0.34 * Math.Sin(2 * Math.PI * 85 * t) + 0.58 * lowPass;
            sample *= envelope;
            sample = Math.Clamp(sample * 1.25, -0.985, 0.985);
            buffer[frame * 2] = (float)sample;
            buffer[frame * 2 + 1] = (float)(sample * 0.97);
        }
        return buffer;
    }

    private static float[] Concat(params float[][] parts)
    {
        var result = new float[parts.Sum(part => part.Length)];
        int position = 0;
        foreach (var part in parts)
        {
            Array.Copy(part, 0, result, position, part.Length);
            position += part.Length;
        }
        return result;
    }
}
