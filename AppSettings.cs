using System.Text;
using System.Text.Json;
using CineBalance.Audio;

namespace CineBalance;

public sealed record Preset(string Name, string Description, double Strength, double Clarity, double VolumeDb, double CeilingDb);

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

/// <summary>持久化的用户设置（JSON，保存在 %LOCALAPPDATA%\CineBalance\settings.json）。</summary>
public sealed class AppSettings
{
    public double Strength { get; set; } = 0.68;
    public double Clarity { get; set; } = 0.55;
    public double VolumeDb { get; set; } = 0.0;
    public double CeilingDb { get; set; } = -1.0;
    public string? PreferredOutputId { get; set; }
    public string? PreferredBridgeId { get; set; }
    public int SelectedPreset { get; set; } = Presets.StandardIndex;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsPath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsPath));
                if (loaded != null)
                {
                    loaded.Strength = Math.Clamp(loaded.Strength, 0.0, 1.0);
                    loaded.Clarity = Math.Clamp(loaded.Clarity, 0.0, 1.0);
                    loaded.VolumeDb = Math.Clamp(loaded.VolumeDb, -18.0, 6.0);
                    loaded.CeilingDb = Math.Clamp(loaded.CeilingDb, -12.0, -0.2);
                    loaded.SelectedPreset = loaded.MatchPreset();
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

    public ProcessorSettings ToProcessor(bool bypass) => new ProcessorSettings
    {
        Strength = Strength,
        Clarity = Clarity,
        VolumeDb = VolumeDb,
        CeilingDb = CeilingDb,
        Bypass = bypass
    }.Normalized();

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
}
