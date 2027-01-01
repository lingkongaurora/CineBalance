namespace CineBalance.Audio;

/// <summary>
/// 采集线程与界面线程之间的无锁等待事件缓冲：按 Id 合并 Started/Updated/Completed，
/// 只保留最近一段时间的识别结果。界面和覆盖层每次取快照，不会阻塞音频回调。
/// </summary>
public sealed class AwarenessFeed
{
    private const int MaxRetained = 48;
    private const long DisplayWindowMs = 30_000;
    private const long RetainCompletedMs = 60_000;
    private readonly object _gate = new();
    private readonly List<SoundEvent> _events = new();

    public void Clear()
    {
        lock (_gate) _events.Clear();
    }

    public void Upsert(SoundEvent ev)
    {
        var copy = ev.Clone();
        long now = Environment.TickCount64;
        lock (_gate)
        {
            int idx = _events.FindIndex(x => x.Id == copy.Id);
            if (idx >= 0) _events[idx] = copy;
            else _events.Add(copy);
            if (_events.Count > MaxRetained)
                _events.RemoveRange(0, _events.Count - MaxRetained);
            _events.RemoveAll(e => !e.Active && e.Id != copy.Id && now - e.CreatedTick > RetainCompletedMs);
        }
    }

    public List<SoundEvent> Snapshot()
    {
        long now = Environment.TickCount64;
        lock (_gate)
        {
            var result = new List<SoundEvent>(_events.Count);
            foreach (var e in _events)
            {
                if (e.Active || now - e.CreatedTick <= DisplayWindowMs)
                    result.Add(e.Clone());
            }
            return result;
        }
    }
}
