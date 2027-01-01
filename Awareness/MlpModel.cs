using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CineBalance.Audio;

/// <summary>纯本地三层感知机（33 → 40 tanh → 3 softmax），与训练脚本逐参数一致。</summary>
public sealed class MlpModel
{
    public int SampleRate { get; }
    public int Win { get; }
    public int Hop { get; }
    public int Hidden { get; }

    private readonly float[] _mean;
    private readonly float[] _std;
    private readonly float[][] _w1; // [33][40]
    private readonly float[] _b1;
    private readonly float[][] _w2; // [40][3]
    private readonly float[] _b2;

    private MlpModel(Dto d)
    {
        SampleRate = d.SampleRate;
        Win = d.Win;
        Hop = d.Hop;
        Hidden = d.Hidden;
        _mean = ToFloats(d.Mean);
        _std = ToFloats(d.Std);
        _w1 = ToJagged(d.W1);
        _b1 = ToFloats(d.B1);
        _w2 = ToJagged(d.W2);
        _b2 = ToFloats(d.B2);
    }

    private static float[] ToFloats(double[] values) => values.Select(v => (float)v).ToArray();
    private static float[][] ToJagged(double[][] values) => values.Select(ToFloats).ToArray();

    public static MlpModel LoadEmbedded()
    {
        var asm = Assembly.GetExecutingAssembly();
        using Stream s = asm.GetManifestResourceStream("CineBalance.model.json")
            ?? throw new InvalidDataException("内嵌识别模型缺失（CineBalance.model.json）。");
        var dto = JsonSerializer.Deserialize<Dto>(s, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("识别模型内容无效。");
        if (dto.Format != "fps-awareness-mlp-v1" || dto.SampleRate != FeatureExtractor.SampleRate ||
            dto.Win != FeatureExtractor.Win || dto.Hop != FeatureExtractor.Hop || dto.Hidden != 40 ||
            dto.Mean.Length != 33 || dto.Std.Length != 33 ||
            dto.W1.Length != 33 || dto.W1[0].Length != 40 || dto.W2.Length != 40 || dto.W2[0].Length != 3)
            throw new InvalidDataException("识别模型格式与当前程序版本不匹配。");
        return new MlpModel(dto);
    }

    /// <summary>输入为已按 [-1,0,1] 排列的 33 维上下文特征（原始尺度）。</summary>
    public void Predict(ReadOnlySpan<float> input, Span<double> probs)
    {
        Span<float> x = stackalloc float[33];
        for (int i = 0; i < 33; i++) x[i] = (input[i] - _mean[i]) / _std[i];
        Span<float> hidden = stackalloc float[40];
        for (int j = 0; j < Hidden; j++)
        {
            float z = _b1[j];
            for (int i = 0; i < 33; i++) z += x[i] * _w1[i][j];
            hidden[j] = MathF.Tanh(z);
        }
        Span<double> logits = stackalloc double[3];
        double max = double.NegativeInfinity;
        for (int k = 0; k < 3; k++)
        {
            double z = _b2[k];
            for (int j = 0; j < Hidden; j++) z += hidden[j] * _w2[j][k];
            logits[k] = z;
            if (z > max) max = z;
        }
        double sum = 0;
        for (int k = 0; k < 3; k++) { probs[k] = Math.Exp(logits[k] - max); sum += probs[k]; }
        for (int k = 0; k < 3; k++) probs[k] /= sum;
    }

    private sealed class Dto
    {
        [JsonPropertyName("format")] public string Format { get; set; } = "";
        [JsonPropertyName("sample_rate")] public int SampleRate { get; set; }
        [JsonPropertyName("win")] public int Win { get; set; }
        [JsonPropertyName("hop")] public int Hop { get; set; }
        [JsonPropertyName("hidden")] public int Hidden { get; set; }
        [JsonPropertyName("mean")] public double[] Mean { get; set; } = [];
        [JsonPropertyName("std")] public double[] Std { get; set; } = [];
        [JsonPropertyName("w1")] public double[][] W1 { get; set; } = [];
        [JsonPropertyName("b1")] public double[] B1 { get; set; } = [];
        [JsonPropertyName("w2")] public double[][] W2 { get; set; } = [];
        [JsonPropertyName("b2")] public double[] B2 { get; set; } = [];
    }
}
