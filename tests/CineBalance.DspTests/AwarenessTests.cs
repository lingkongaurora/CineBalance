using System.Reflection;
using System.Drawing;
using CineBalance.Audio;

namespace CineBalance.DspTests;

/// <summary>声场态势的保守识别策略、独立总开关与覆盖层全屏判定测试。</summary>
internal static class AwarenessTests
{
    private static int _failures;

    public static int Run()
    {
        Console.WriteLine();
        Console.WriteLine("== FPS 声场态势测试 ==");
        _failures = 0;
        DefaultSettingsKeepAwarenessOptional();
        LegacyPolicyMigratesToRobust();
        ThresholdsAreIndependent();
        SingleSpikeDoesNotTrigger();
        SustainedEvidenceConfirmsAndCooldownBlocksRetrigger();
        OneWinnerPerFrameAndPanSign();
        FullscreenGeometryChecks();

        Console.WriteLine(_failures == 0 ? "ALL AWARENESS TESTS PASSED" : $"{_failures} AWARENESS TEST(S) FAILED");
        return _failures;
    }

    private static void DefaultSettingsKeepAwarenessOptional()
    {
        var s = new AppSettings();
        Check(!s.AwarenessEnabled, "awareness master switch defaults to off");
        Check(s.AwarenessSensitivity == 0, "default sensitivity is conservative/robust");
        Check(s.OverlayEnabled, "overlay preference stays on so enabling awareness is one click");
        var proc = s.ToProcessor(false);
        Check(!proc.AwarenessEnabled, "processor settings never enable awareness implicitly");
        var fpsOn = new AppSettings { Mode = ProcessingMode.Fps, AwarenessEnabled = true }.ToProcessor(false);
        Check(fpsOn.AwarenessEnabled, "explicit FPS awareness opt-in reaches processor");
        var movieOn = new AppSettings { Mode = ProcessingMode.Movie, AwarenessEnabled = true }.ToProcessor(false);
        Check(!movieOn.AwarenessEnabled, "movie mode never runs situational awareness");
    }

    private static void LegacyPolicyMigratesToRobust()
    {
        var s = new AppSettings { AwarenessPolicyVersion = 1, AwarenessSensitivity = 2, AwarenessEnabled = true };
        s.NormalizeAwareness();
        Check(s.AwarenessPolicyVersion == 2 && s.AwarenessSensitivity == 0, "old policy version migrates to robust thresholds");
        Check(s.AwarenessEnabled, "upgrade does not override the user's explicit switch");
        s.AwarenessPolicyVersion = 2;
        s.OverlayOpacityPercent = 5; s.OverlaySize = 9999;
        s.NormalizeAwareness();
        Check(s.OverlayOpacityPercent == 35 && s.OverlaySize == 560, "overlay settings clamp to safe ranges");
    }

    private static void ThresholdsAreIndependent()
    {
        var robust = AppSettings.ThresholdsForSensitivity(0);
        var balanced = AppSettings.ThresholdsForSensitivity(1);
        var sensitive = AppSettings.ThresholdsForSensitivity(2);
        Check(Math.Abs(robust.Step - 0.60) < 1e-9 && Math.Abs(robust.Gun - 0.76) < 1e-9, "robust thresholds 0.60/0.76");
        Check(Math.Abs(balanced.Step - 0.56) < 1e-9 && Math.Abs(balanced.Gun - 0.68) < 1e-9, "balanced thresholds 0.56/0.68");
        Check(balanced.Step < robust.Step && sensitive.Step < balanced.Step && balanced.Gun < robust.Gun && sensitive.Gun < balanced.Gun,
            "sensitivity increases gradually");
        var s = new AppSettings { Mode = ProcessingMode.Fps, AwarenessEnabled = true, AwarenessSensitivity = 2 };
        var p = s.ToProcessor(false);
        Check(Math.Abs(p.FootstepThreshold - sensitive.Step) < 1e-9 && Math.Abs(p.GunshotThreshold - sensitive.Gun) < 1e-9,
            "selected thresholds reach processor settings");
    }

    private static void SingleSpikeDoesNotTrigger()
    {
        var det = new SoundDetector();
        int started = 0;
        det.Started += _ => started++;
        var frame = new FrameRecord { LevelDb = -18, IldDb = 0 };
        double[] burst = { 0.0, 0.99, 0.0 };
        double[] quiet = { 0.99, 0.0, 0.0 };
        det.Step(0, frame, burst);
        for (int i = 1; i < 16; i++) det.Step(i, frame, quiet);
        Check(started == 0, "one-frame probability spike never produces an event");
    }

    private static void SustainedEvidenceConfirmsAndCooldownBlocksRetrigger()
    {
        var det = new SoundDetector();
        det.SetThresholds(0.74, 0.80);
        int started = 0, completed = 0;
        SoundEvent? latest = null;
        det.Started += e => { started++; latest = e; };
        det.Completed += _ => completed++;
        var frame = new FrameRecord { LevelDb = -20, IldDb = -8 };
        double[] step = { 0.0, 0.96, 0.0 };
        double[] quiet = { 0.99, 0.0, 0.0 };

        int frameIndex = 0;
        det.Step(frameIndex++, frame, step);
        det.Step(frameIndex++, frame, step);
        Check(started == 0, "two footstep frames are still only a candidate");
        det.Step(frameIndex++, frame, step);
        Check(started == 1 && latest != null && latest.Label == "footstep" && latest.Pan < 0, "three sustained footstep frames confirm left-side event");

        while (completed == 0 && frameIndex < 40) det.Step(frameIndex++, frame, quiet);
        Check(completed == 1, "event completes after sustained low probabilities");

        for (int i = 0; i < 5; i++) det.Step(frameIndex++, frame, step);
        Check(started == 1, "cooldown blocks immediate footstep retrigger");
        for (int i = 0; i < 30; i++) det.Step(frameIndex++, frame, quiet);
        // 指数平滑从接近 0 重新爬升，需要多几帧才能连续 3 帧高于阈值。
        for (int i = 0; i < 7; i++) det.Step(frameIndex++, frame, step);
        Check(started == 2, "after cooldown sustained evidence can trigger again");
    }

    private static void OneWinnerPerFrameAndPanSign()
    {
        var det = new SoundDetector();
        det.SetThresholds(0.30, 0.30);
        var labels = new List<string>();
        det.Started += e => labels.Add(e.Label);
        var frame = new FrameRecord { LevelDb = -12, IldDb = 10 };
        double[] both = { 0.0, 0.93, 0.93 };
        for (int i = 0; i < 6; i++) det.Step(i, frame, both);
        Check(labels.Count == 1 && labels[0] == "footstep", "equal-confidence frame reports only one class");
        Check(SoundDetector.PanFromIld(-8) < -0.1 && SoundDetector.PanFromIld(8) > 0.1 && SoundDetector.PanFromIld(0) == 0,
            "pan sign follows left/right ILD without front-back inference");
    }

    private static void FullscreenGeometryChecks()
    {
        var type = typeof(AppSettings).Assembly.GetType("CineBalance.OverlayForm");
        var method = type?.GetMethod("CoversMonitor", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        if (method == null) { Check(false, "CoversMonitor exists for fullscreen suspension tests"); return; }
        var monitor = new Rectangle(0, 0, 1920, 1080);
        bool Cover(Rectangle r) => (bool)method.Invoke(null, new object[] { r, monitor })!;
        Check(Cover(new Rectangle(0, 0, 1920, 1080)), "borderless fullscreen window covers monitor");
        Check(Cover(new Rectangle(1, -1, 1919, 1081)), "tiny border tolerance counts as fullscreen");
        Check(!Cover(new Rectangle(100, 100, 1280, 720)), "windowed game never suspends overlay");
        Check(!Cover(new Rectangle(0, 0, 1920, 1040)), "taskbar-visible maximized window never suspends overlay");
    }

    private static void Check(bool condition, string name)
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        if (!condition) _failures++;
    }
}
