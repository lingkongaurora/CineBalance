using System.Text;
using System.Text.Json;
using CineBalance.Audio;

namespace CineBalance;

public sealed record Preset(string Name, string Description, double Strength, double Clarity, double VolumeDb, double CeilingDb);

public sealed record FpsPreset(string Name, string Description, double FootstepBoost, double GunshotBoost, double MaxBoostDb, double CeilingDb, double VolumeDb);

public static class Presets
{
    public static readonly Preset[] All =
    {
        new("轻度", "保留更多原动态", 0.40, 0.35, 0.0, -1.0),
        new("标准", "日常观影推荐", 0.68, 0.55, 0.0, -1.0),
        new("强效", "对白更突出", 0.88, 0.75, 0.0, -1.0),
        new("深夜", "小音量也清晰", 1.00, 0.65, -5.0, -2.0)
    };

    public const int StandardIndex = 1;
    public static Preset Standard => All[StandardIndex];
}

public static class FpsPresets
{
    public static readonly FpsPreset[] All =
    {
        new("轻度", "保留原声细节", 0.40, 0.30, 6.0, -1.0, 0.0),
        new("标准", "均衡增强轻声", 0.65, 0.55, 9.0, -1.0, 0.0),
        new("强力", "轻声更突出", 0.85, 0.75, 12.0, -1.0, 0.0),
        new("潜行", "突出轻脚步", 1.00, 0.45, 12.0, -2.0, 0.0)
    };

    public const int StandardIndex = 1;
    public static FpsPreset Standard => All[StandardIndex];
}

/// <summary>持久化的用户设置（JSON，保存在 %LOCALAPPDATA%\CineBalance\settings.json）。</summary>
public sealed class AppSettings
{
    public ProcessingMode Mode { get; set; } = ProcessingMode.Movie;
    public double Strength { get; set; } = 0.68;
    public double Clarity { get; set; } = 0.55;
    public double VolumeDb { get; set; } = 0.0;
    public double CeilingDb { get; set; } = -1.0;
    public double FootstepBoost { get; set; } = FpsPresets.Standard.FootstepBoost;
    public double GunshotBoost { get; set; } = FpsPresets.Standard.GunshotBoost;
    public double FpsMaxBoostDb { get; set; } = FpsPresets.Standard.MaxBoostDb;
    public double FpsCeilingDb { get; set; } = FpsPresets.Standard.CeilingDb;
    public double FpsVolumeDb { get; set; } = FpsPresets.Standard.VolumeDb;
    public string? PreferredOutputId { get; set; }
    public string? PreferredBridgeId { get; set; }
    public int SelectedPreset { get; set; } = Presets.StandardIndex;
    public int FpsSelectedPreset { get; set; } = FpsPresets.StandardIndex;

    // ---- FPS 声场态势（独立功能，与听声增强共用同一路回环采集）----
    /// <summary>声场态势总开关：默认关闭；不改变 FPS 听声增强本身。</summary>
    public bool AwarenessEnabled { get; set; } = false;
    /// <summary>识别阈值/门控策略版本，用于把旧版本默认“均衡”迁移到更保守的默认值。</summary>
    public int AwarenessPolicyVersion { get; set; } = 2;
    /// <summary>识别灵敏度：0=稳健（默认，少误报），1=均衡，2=灵敏（轻声更易触发）。</summary>
    public int AwarenessSensitivity { get; set; } = 0;
    public bool OverlayEnabled { get; set; } = true;
    public int OverlayOpacityPercent { get; set; } = 90;
    public int OverlaySize { get; set; } = 420;
    public int OverlayCorner { get; set; } = 0;
    public int OverlayMargin { get; set; } = 24;

    public static (double Step, double Gun) ThresholdsForSensitivity(int sensitivity)
    {
        return sensitivity switch
        {
            // 配合多帧确认与冷却后，用《三角洲行动》真实回放 + CC0 合成场景联合校准：
            // 稳健优先压低误报；均衡在保持高枪声召回的同时提高短促轻声脚步召回；灵敏进一步降低门槛。
            0 => (0.60, 0.76),
            2 => (0.46, 0.54),
            _ => (0.56, 0.68)
        };
    }

    public void NormalizeAwareness()
    {
        if (AwarenessPolicyVersion < 2)
        {
            // v1.2.0 及更早版本默认“均衡”，是误报投诉较多的配置；升级时一次性迁移到保守默认。
            AwarenessPolicyVersion = 2;
            AwarenessSensitivity = 0;
        }
        AwarenessSensitivity = Math.Clamp(AwarenessSensitivity, 0, 2);
        OverlayOpacityPercent = Math.Clamp(OverlayOpacityPercent, 35, 100);
        OverlaySize = Math.Clamp(OverlaySize, 280, 560);
        OverlayCorner = Math.Clamp(OverlayCorner, 0, 3);
        OverlayMargin = Math.Clamp(OverlayMargin, 0, 160);
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsPath))
            {
                string json = File.ReadAllText(AppPaths.SettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded != null)
                {
                    // 新增字段在旧 JSON 中不存在时，System.Text.Json 会保留属性初始值；
                    // 因此单独检查旧配置是否带策略版本，确保旧版默认灵敏度能迁移。
                    bool hasPolicyVersion = false;
                    try
                    {
                        using var doc = JsonDocument.Parse(json);
                        hasPolicyVersion = doc.RootElement.ValueKind == JsonValueKind.Object
                                           && doc.RootElement.TryGetProperty(nameof(AwarenessPolicyVersion), out _);
                    }
                    catch { }
                    if (!hasPolicyVersion) loaded.AwarenessPolicyVersion = 0;
                    if (!Enum.IsDefined(loaded.Mode)) loaded.Mode = ProcessingMode.Movie;
                    loaded.Strength = Math.Clamp(loaded.Strength, 0.0, 1.0);
                    loaded.Clarity = Math.Clamp(loaded.Clarity, 0.0, 1.0);
                    loaded.VolumeDb = Math.Clamp(loaded.VolumeDb, -18.0, 6.0);
                    loaded.CeilingDb = Math.Clamp(loaded.CeilingDb, -12.0, -0.2);
                    loaded.FootstepBoost = Math.Clamp(loaded.FootstepBoost, 0.0, 1.0);
                    loaded.GunshotBoost = Math.Clamp(loaded.GunshotBoost, 0.0, 1.0);
                    loaded.FpsMaxBoostDb = Math.Clamp(loaded.FpsMaxBoostDb, 0.0, 12.0);
                    loaded.FpsCeilingDb = Math.Clamp(loaded.FpsCeilingDb, -12.0, -0.2);
                    loaded.FpsVolumeDb = Math.Clamp(loaded.FpsVolumeDb, -18.0, 6.0);
                    loaded.SelectedPreset = loaded.MatchPreset();
                    loaded.FpsSelectedPreset = loaded.MatchFpsPreset();
                    loaded.NormalizeAwareness();
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("读取设置失败，使用默认设置", ex);
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            string tmp = AppPaths.SettingsPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions), new UTF8Encoding(false));
            File.Move(tmp, AppPaths.SettingsPath, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLog.Error("保存设置失败", ex);
        }
    }

    public ProcessorSettings ToProcessor(bool bypass)
    {
        var thresholds = ThresholdsForSensitivity(AwarenessSensitivity);
        return new ProcessorSettings
        {
            Mode = Mode,
            AwarenessEnabled = Mode == ProcessingMode.Fps && AwarenessEnabled,
            Strength = Strength,
            Clarity = Clarity,
            VolumeDb = Mode == ProcessingMode.Fps ? FpsVolumeDb : VolumeDb,
            CeilingDb = Mode == ProcessingMode.Fps ? FpsCeilingDb : CeilingDb,
            FootstepBoost = FootstepBoost,
            GunshotBoost = GunshotBoost,
            FpsMaxBoostDb = FpsMaxBoostDb,
            FootstepThreshold = thresholds.Step,
            GunshotThreshold = thresholds.Gun,
            Bypass = bypass
        }.Normalized();
    }

    public void ApplyPreset(Preset p)
    {
        Strength = p.Strength;
        Clarity = p.Clarity;
        VolumeDb = p.VolumeDb;
        CeilingDb = p.CeilingDb;
        SelectedPreset = MatchPreset();
    }

    public int MatchPreset()
    {
        for (int i = 0; i < Presets.All.Length; i++)
        {
            var p = Presets.All[i];
            if (Math.Abs(p.Strength - Strength) < 1e-6 &&
                Math.Abs(p.Clarity - Clarity) < 1e-6 &&
                Math.Abs(p.VolumeDb - VolumeDb) < 1e-6 &&
                Math.Abs(p.CeilingDb - CeilingDb) < 1e-6)
            {
                return i;
            }
        }
        return -1;
    }

    public void ApplyFpsPreset(FpsPreset p)
    {
        FootstepBoost = p.FootstepBoost;
        GunshotBoost = p.GunshotBoost;
        FpsMaxBoostDb = p.MaxBoostDb;
        FpsCeilingDb = p.CeilingDb;
        FpsVolumeDb = p.VolumeDb;
        FpsSelectedPreset = MatchFpsPreset();
    }

    public int MatchFpsPreset()
    {
        for (int i = 0; i < FpsPresets.All.Length; i++)
        {
            var p = FpsPresets.All[i];
            if (Math.Abs(p.FootstepBoost - FootstepBoost) < 1e-6 &&
                Math.Abs(p.GunshotBoost - GunshotBoost) < 1e-6 &&
                Math.Abs(p.MaxBoostDb - FpsMaxBoostDb) < 1e-6 &&
                Math.Abs(p.CeilingDb - FpsCeilingDb) < 1e-6 &&
                Math.Abs(p.VolumeDb - FpsVolumeDb) < 1e-6)
            {
                return i;
            }
        }
        return -1;
    }
}
