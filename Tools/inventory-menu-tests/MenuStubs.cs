// The clock and the frame profiler the actual inventory rows read (not part of the shared life-inventory stubs).
using System.Collections.Generic;
namespace UnityEngine { public static class Time { public static float realtimeSinceStartup; } }

// Frame profiler stub tracking offline section timings.
public static class AIFrameProf
{
    static readonly List<string> _names = new();
    static readonly Dictionary<string, int> _ids = new(StringComparer.Ordinal);
    public static readonly Dictionary<string, (double ms, int n)> Sections = new();
    public static int Id(string name) { if (!_ids.TryGetValue(name, out int id)) { id = _names.Count; _names.Add(name); _ids[name] = id; } return id; }
    public readonly struct Scope : IDisposable
    {
        readonly string _n; readonly long _t0;
        public Scope(string n) { _n = n; _t0 = System.Diagnostics.Stopwatch.GetTimestamp(); }
        public Scope(int id) : this(id >= 0 && id < _names.Count ? _names[id] : "") { }
        public void Dispose() { double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - _t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; Sections.TryGetValue(_n, out var x); Sections[_n] = (x.ms + ms, x.n + 1); }
    }
    public static Scope S(string name) => new Scope(name);
}
