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

/// <summary>
/// 概率平滑与事件状态机。为压低误报，实时界面比离线评估更保守：
/// 必须连续多帧超过阈值才确认事件，同帧只允许最可信的一类，事件结束后有冷却时间。
/// </summary>
public sealed class SoundDetector
{
    private const double Alpha = 0.45;
    private const int StepConfirmFrames = 3;   // 约 32 ms 的连续证据，过滤单帧尖峰
    private const int GunConfirmFrames = 2;    // 约 21 ms，兼顾枪声更短的持续时间
    private const double StepCooldownSeconds = 0.14;
    private const double GunCooldownSeconds = 0.09;
    private double _thrStep = 0.62, _thrGun = 0.68;
    private readonly double[] _smooth = new double[3];
    private bool _hasSmooth;
    private readonly ActiveState?[] _active = new ActiveState?[3];
    private readonly CandidateState?[] _candidate = new CandidateState?[3];
    private readonly double[] _cooldownUntil = new double[3];
    private int _nextId = 1;

    private sealed class ActiveState
    {
        public SoundEvent Event = null!;
        public int Below;
        public double PeakDb = -100;
        public double PeakProb;
        public double Pan;
    }

    private sealed class CandidateState
    {
        public int Count;
        public double StartTime;
        public long StartTick;
        public double LastTime;
        public double PeakProb;
        public double PeakDb = -100;
        public double Pan;
    }

    public event Action<SoundEvent>? Started;
    public event Action<SoundEvent>? Updated;
    public event Action<SoundEvent>? Completed;

    public void Reset()
    {
        _hasSmooth = false;
        Array.Clear(_smooth);
        Array.Clear(_active);
        Array.Clear(_candidate);
        Array.Clear(_cooldownUntil);
        _nextId = 1;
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

        // 同一帧只允许最可信的一类进入候选，避免同一声响同时报“脚步”和“枪声”。
        double stepMargin = _smooth[1] - _thrStep;
        double gunMargin = _smooth[2] - _thrGun;
        bool stepQualifies = stepMargin > 0 && _smooth[1] > _smooth[0] + 0.12;
        bool gunQualifies = gunMargin > 0 && _smooth[2] > _smooth[0] + 0.12;
        int winner = 0;
        if (stepQualifies || gunQualifies)
        {
            if (stepQualifies && gunQualifies) winner = stepMargin >= gunMargin ? 1 : 2;
            else winner = stepQualifies ? 1 : 2;
        }

        StepClass(1, _thrStep, frame, t, tick, winner == 1, StepConfirmFrames, StepCooldownSeconds);
        StepClass(2, _thrGun, frame, t, tick, winner == 2, GunConfirmFrames, GunCooldownSeconds);
    }

    private void StepClass(int c, double thr, FrameRecord frame, double t, long tick, bool eligible, int confirmFrames, double cooldownSeconds)
    {
        double pv = _smooth[c];
        var st = _active[c];
        if (st == null)
        {
            if (!eligible)
            {
                _candidate[c] = null;
                return;
            }
            if (t < _cooldownUntil[c]) return;
            // 一次只展示一个活动事件；另一类仍在活动时，不让新事件叠上来造成连续刷屏。
            if (_active[c == 2 ? 1 : 2] != null)
            {
                _candidate[c] = null;
                return;
            }

            double framePan = PanFromIld(frame.IldDb);
            var cand = _candidate[c];
            if (cand == null)
            {
                cand = new CandidateState
                {
                    StartTime = t, StartTick = tick, LastTime = t,
                    PeakProb = pv, PeakDb = frame.LevelDb, Pan = framePan
                };
                _candidate[c] = cand;
            }
            cand.Count++;
            cand.LastTime = t;
            if (pv > cand.PeakProb) cand.PeakProb = pv;
            if (frame.LevelDb > cand.PeakDb)
            {
                cand.PeakDb = frame.LevelDb;
                cand.Pan = framePan;
            }
            if (cand.Count < confirmFrames) return;

            _candidate[c] = null;
            var ev = new SoundEvent
            {
                Id = _nextId++, Label = c == 2 ? "gunshot" : "footstep",
                StartTime = cand.StartTime, LastTime = t, Active = true, CreatedTick = cand.StartTick,
                Confidence = cand.PeakProb, PeakDb = cand.PeakDb, Pan = cand.Pan
            };
            st = new ActiveState { Event = ev, PeakProb = cand.PeakProb, PeakDb = cand.PeakDb, Pan = cand.Pan };
            _active[c] = st;
            _candidate[c == 2 ? 1 : 2] = null;
            Started?.Invoke(ev.Clone());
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
                _cooldownUntil[c] = t + cooldownSeconds;
                Completed?.Invoke(e.Clone());
                return;
            }
        }
        if (changed) { e.LastTime = t; Updated?.Invoke(e.Clone()); }
    }
}
