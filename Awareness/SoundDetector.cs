namespace CineBalance.Audio;

public sealed class SoundEvent
{
    public int Id { get; set; }
    public string Label { get; set; } = "footstep";
    public string TypeName => Label == "gunshot" ? "枪声" : "脚步";
    public string IconGlyph => Label == "gunshot" ? "枪" : "步";
    public double StartTime { get; set; }
    public double LastTime { get; set; }
    public double EndTime { get; set; }
    public bool Active { get; set; }
    public double Pan { get; set; }
    public double Confidence { get; set; }
    public double PeakDb { get; set; }
    public double LatencyMs { get; set; }
    public long CreatedTick { get; set; }
    public string SideText => Pan < -0.12 ? "左侧" : Pan > 0.12 ? "右侧" : "中央";
    public string ShortSide => Pan < -0.12 ? "左" : Pan > 0.12 ? "右" : "中";
    public int LateralPercent => (int)Math.Round(Math.Abs(Pan) * 100);

    public SoundEvent Clone() => (SoundEvent)MemberwiseClone();
}

/// <summary>概率平滑与事件状态机：与 Python detect() 相同参数、同一触发/结束规则。</summary>
public sealed class SoundDetector
{
    private const double Alpha = 0.45;
    private double _thrStep = 0.62, _thrGun = 0.68;
    private readonly double[] _smooth = new double[3];
    private bool _hasSmooth;
    private readonly ActiveState?[] _active = new ActiveState?[3];
    private int _nextId = 1;

    private sealed class ActiveState
    {
        public SoundEvent Event = null!;
        public int Below;
        public double PeakDb = -100;
        public double PeakProb;
        public double Pan;
    }

    public event Action<SoundEvent>? Started;
    public event Action<SoundEvent>? Updated;
    public event Action<SoundEvent>? Completed;

    public void Reset()
    {
        _hasSmooth = false; Array.Clear(_smooth); _active[0] = _active[1] = _active[2] = null; _nextId = 1;
    }

    public void SetThresholds(double step, double gun) { _thrStep = step; _thrGun = gun; }

    public static double PanFromIld(double ildDb)
    {
        double ild = Math.Clamp(ildDb, -24.0, 24.0);
        double g = Math.Pow(10.0, ild / 20.0);
        return Math.Clamp(4.0 / Math.PI * Math.Atan(g) - 1.0, -1.0, 1.0);
    }

    public void Step(int frameIndex, FrameRecord frame, ReadOnlySpan<double> probs)
    {
        if (!_hasSmooth) { _smooth[0] = probs[0]; _smooth[1] = probs[1]; _smooth[2] = probs[2]; _hasSmooth = true; }
        else for (int k = 0; k < 3; k++) _smooth[k] = (1 - Alpha) * _smooth[k] + Alpha * probs[k];

        double t = (frameIndex * FeatureExtractor.Hop + FeatureExtractor.Win / 2.0) / FeatureExtractor.SampleRate;
        long tick = Environment.TickCount64;
        StepClass(1, _thrStep, frame, t, tick);
        StepClass(2, _thrGun, frame, t, tick);
    }

    private void StepClass(int c, double thr, FrameRecord frame, double t, long tick)
    {
        double pv = _smooth[c];
        var st = _active[c];
        if (st == null)
        {
            if (pv > thr && pv > _smooth[0] + 0.12)
            {
                double openPan = PanFromIld(frame.IldDb);
                var ev = new SoundEvent
                {
                    Id = _nextId++, Label = c == 2 ? "gunshot" : "footstep",
                    StartTime = t, LastTime = t, Active = true, CreatedTick = tick,
                    Confidence = pv, PeakDb = frame.LevelDb, Pan = openPan
                };
                st = new ActiveState { Event = ev, PeakProb = pv, PeakDb = frame.LevelDb, Pan = openPan };
                _active[c] = st;
                Started?.Invoke(ev.Clone());
            }
            return;
        }
        var e = st.Event;
        e.LastTime = t;
        bool changed = false;
        if (pv > st.PeakProb) { st.PeakProb = pv; e.Confidence = pv; changed = true; }
        if (pv > thr * 0.5)
        {
            st.Below = 0;
            if (frame.LevelDb > st.PeakDb)
            {
                st.PeakDb = frame.LevelDb; st.Pan = PanFromIld(frame.IldDb);
                e.PeakDb = st.PeakDb; e.Pan = st.Pan; changed = true;
            }
        }
        else
        {
            st.Below++;
            if (st.Below >= 4)
            {
                e.Active = false; e.EndTime = t; e.LastTime = t;
                _active[c] = null;
                Completed?.Invoke(e.Clone());
                return;
            }
        }
        if (changed) { e.LastTime = t; Updated?.Invoke(e.Clone()); }
    }
}
