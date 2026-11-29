// The game's read window (scene replay 설계 3판 2.4, 사용자 결정 5): one per preparation (AIBrain.BuildContext.World).
// At the observation it captures every snapshot key (AIWorldKeys of kind Snapshot) from its provider; within the
// preparation a snapshot key answers that value (pinned), any other key the value of its first read (recorded in
// "reads"). The record (AIWorldRecord) goes into the scene, so the replay window (AIReplayWorld) answers the same values.
// Checks of the pinning (2.4 확인 방법):
//  - pin-diff: every 8th read of a pinned snapshot key also reads the live value; a difference is counted per key with
//    its size (SCENE-STATS pinDiff) — how often and how far the pinned value was behind.
//  - TEST ONLY pin.off (AITestSwitches.PinOff): no pinning, every read is live (the old behaviour); every read is in the
//    record and the scene is marked pinOff (not an exact replay). Compare a play with and without it.
// Cost (7.2): the capture and the reads are timed (main thread); TEST ONLY worldprobe.on also passes the path search's
// tile facts through the window once more (ProbeTile; the result is dropped, behaviour does not change).
// Moved functions record what they made (Record: the call's facts for the shadow and the rebuild, AIGenCall).
// Providers are registered by area (AIBrain.Window.cs: the common controls).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Entities;

public sealed class AILiveWorld : IAIWorld
{
    public sealed class Ctx
    {
        public World Server; public Entity Player; public bool Prefetch; public float TObs;
    }

    static readonly Dictionary<string, Func<Ctx, string>> _providers = new Dictionary<string, Func<Ctx, string>>(StringComparer.Ordinal);
    static readonly Dictionary<string, Func<string, string, double>> _sizes = new Dictionary<string, Func<string, string, double>>(StringComparer.Ordinal);

    /// <summary>A key's live reader; size (optional) says how far two values are apart for pin-diff (default 1).</summary>
    public static void Provide(string key, Func<Ctx, string> live, Func<string, string, double> size = null)
    {
        _providers[key] = live;
        if (size != null) _sizes[key] = size;
    }

    /// <summary>The distance of two float texts (pin-diff size of a float key).</summary>
    public static double FloatSize(string a, string b)
    {
        try { return Math.Abs((double)AIFmt.ParseRaw(a) - AIFmt.ParseRaw(b)); } catch { return 1; }
    }

    /// <summary>The window of the preparation being stepped (set around its steps); null outside one.</summary>
    public static AILiveWorld Active;

    public readonly Ctx Context;
    public readonly AIWorldRecord Record = new AIWorldRecord();
    public readonly List<AIGenCall> Calls = new List<AIGenCall>();
    public int Rebuilds;
    /// <summary>The pre-assembly list (kind, key) of the last assembly (C.pre; hashed by the background writer).</summary>
    public List<KeyValuePair<string, string>> Pre;
    readonly Dictionary<string, string> _first = new Dictionary<string, string>(StringComparer.Ordinal);
    // re-check S-a: a read that threw (at the observation or in the build); asking for it throws, so the build fails as
    // the direct read did before S0 (no choices built on a default that was never the game's)
    readonly Dictionary<string, Exception> _failed = new Dictionary<string, Exception>(StringComparer.Ordinal);
    readonly bool _pinOff;
    int _reads, _samples, _snapReads;
    readonly List<KeyValuePair<string, double>> _diffs = new List<KeyValuePair<string, double>>();
    long _snapTicks, _readTicks, _probeTicks;
    // S0 final review F1: the providers' own time at a first read (and at every read in pin.off) — the game's calculation
    // the read stands for, as before S0 (the dig-in Progress() path search behind skill.progress), not the recording's.
    // It is taken out of readMs and its sums (prepAllMs, prepTotalMs, the scenes-off windowMs) and shown alone (liveCalcMs).
    long _liveTicks;
    int _probeTiles;
    readonly Dictionary<long, ProbeFact> _probe = new Dictionary<long, ProbeFact>();
    struct ProbeFact { public int A, B, C, D; }

    AILiveWorld(Ctx ctx, bool pinOff) { Context = ctx; _pinOff = pinOff; Record.PinOff = pinOff; }

    /// <summary>S0w: the wide observation snapshot of this preparation (null: a window outside a preparation's observation).</summary>
    public AIWCapture Capture;
    public AIAgent Agent;
    /// <summary>S0w: tiles first read outside the view (entry → layers): at the send, those the journal changed again become overrides.</summary>
    public readonly Dictionary<string, string> TileFirst = new Dictionary<string, string>(StringComparer.Ordinal);
    /// <summary>S0w: calculation records this preparation used (2.5 (나)).</summary>
    public void UseCalc(string id, float age, float moved, string kind = null)
    {
        // S0 final review S1: a result in use with no calculation record (its search began while recording was off) is
        // marked, so a replay that needs the result knows it is not in the file
        if (string.IsNullOrEmpty(id)) { Record.Marks.Add("missing(calc:" + (kind ?? "?") + ")"); return; }
        foreach (var c in Record.Calc) if (c.Id == id) return;
        Record.Calc.Add(new AICalcRef { Id = id, Age = age, Moved = moved });
    }

    /// <summary>S0w: the wide keys (s:, w., tile:, mem:) — pinned at the observation; a tile outside the view at its first read.</summary>
    string Wide(string key, out bool wide)
    {
        wide = true;
        if (key.StartsWith(AIWorldKeys.Wide.State, StringComparison.Ordinal))
            return Capture == null ? null : Capture.StateText(key);   // from the frozen copy (S0 live run)
        if (key.StartsWith(AIWorldKeys.Wide.Obs, StringComparison.Ordinal)) return Capture?.Obs(key);
        if (key.StartsWith(AIWorldKeys.Wide.Mem, StringComparison.Ordinal))
            return Capture == null ? null : AIWState.MemAt(Capture, key.Substring(AIWorldKeys.Wide.Mem.Length));   // the writer's journal (S0 live run)
        if (AIWorldKeys.Wide.ParseTile(key, out int x, out int y))
        {
            if (Capture != null && x >= Capture.X0 && x <= Capture.X1 && y >= Capture.Y0 && y <= Capture.Y1 && Capture.TileRev >= 0)
                return AIWTiles.At(x, y, Capture.TileRev);   // the view's tiles are in the tile journal at the observation's revision
            string e = AIWorldKeys.Wide.TileEntry(x, y);
            if (TileFirst.TryGetValue(e, out var f)) return f;
            f = LiveTile(x, y);
            if (f == null) return null;
            TileFirst[e] = f;
            AIWTiles.Set(x, y, f);   // into the open revision: closed at the send (W.tiles.revEnd)
            return f;
        }
        wide = false;
        return null;
    }

    AITileReader _tr;
    string LiveTile(int x, int y)
    {
        try
        {
            if (_tr == null) _tr = new AITileReader(Context.Server);
            var sb = new System.Text.StringBuilder(16);
            foreach (var l in _tr.Layers(new Unity.Mathematics.int2(x, y)))
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(((int)l.tileType).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('.').Append(l.tileset.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("window: tile read failed", e); return null; }
    }

    /// <summary>At the send: closes the tile revision of the first reads outside the view and finds those it no longer says (overrides).</summary>
    public void SealTiles()
    {
        if (Capture == null || Capture.TileRev < 0) return;
        long end = AIWTiles.Close(out var line);
        if (line != null) SendTileLine = line;
        Record.TileRevEnd = Math.Max(end, Capture.TileRev);
        foreach (var kv in TileFirst)
        {
            var p = kv.Key.Split(',');
            int x = int.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), y = int.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture);
            if (AIWTiles.At(x, y, Record.TileRevEnd) != kv.Value) Record.TileOverride[kv.Key] = kv.Value;
        }
    }
    /// <summary>The tile journal revision the send closed (written before the scene), if any.</summary>
    public AIJournal.Line SendTileLine;

    /// <summary>The window of a preparation, captured at its observation (o.time).</summary>
    public static AILiveWorld Observe(World server, Entity player, bool prefetch, float tObs)
    {
        var w = new AILiveWorld(new Ctx { Server = server, Player = player, Prefetch = prefetch, TObs = tObs }, AITestSwitches.PinOff);
        if (w._pinOff) return w;   // TEST ONLY: everything is read live when asked
        long t0 = Stopwatch.GetTimestamp();
        foreach (var k in AIWorldKeys.All(AIWorldKeyKind.Snapshot))
        {
            string v = w.Live(k);
            if (v != null) w.Record.Obs[k] = v;
        }
        w._snapTicks = Stopwatch.GetTimestamp() - t0;
        return w;
    }

    string Live(string key, bool sample = false)
    {
        if (!_providers.TryGetValue(key, out var p)) return null;
        try { return p(Context) ?? ""; }
        catch (Exception e)
        {
            // a pin-diff sample (re-check S-a): the pinned value was used, so the scene is not marked; the sample is skipped
            if (sample) return null;
            // S0 code review S1 / re-check S-a: the scene says read-fail(key), and asking for the key throws (Get), so the
            // build fails as before S0 instead of building on a default
            AIPlayerSpikeMod.LogError("window: live read of " + key + " failed", e);
            Record.Marks.Add("read-fail(" + key + ")");
            _failed[key] = e;
            return null;
        }
    }

    /// <summary>F1: a live read the build itself asked for; its provider's time is the game's own, not the recording's.</summary>
    string LiveTimed(string key)
    {
        long t0 = Stopwatch.GetTimestamp();
        try { return Live(key); }
        finally { _liveTicks += Stopwatch.GetTimestamp() - t0; }
    }

    void ThrowIfFailed(string key)
    {
        if (_failed.TryGetValue(key, out var e)) throw new InvalidOperationException("window: read of " + key + " failed", e);
    }

    public string Get(string key)
    {
        long t0 = Stopwatch.GetTimestamp();
        try
        {
            _reads++;
            // S0w wide keys: pinned at the observation (in pin.off too: S0w has no live reader for them yet)
            string wv = Wide(key, out bool wide);
            if (wide) return wv;
            if (_pinOff)
            {
                string lv = LiveTimed(key);
                ThrowIfFailed(key);
                if (lv != null) Record.Reads.Add(new KeyValuePair<string, string>(key, lv));
                return lv;
            }
            ThrowIfFailed(key);   // S-a: failed at the observation
            if (Record.Obs.TryGetValue(key, out var v))
            {
                // (a recording statistic: not made while scenes.off has recording off — the pinned value is answered all the same)
                if (++_snapReads % 8 == 1 && AISceneLog.On)
                {
                    // pin-diff (2.4-1): how far the pinned value is behind the live one now
                    _samples++;
                    string now = Live(key, sample: true);
                    if (now != null && now != v)
                        _diffs.Add(new KeyValuePair<string, double>(key, _sizes.TryGetValue(key, out var size) ? size(v, now) : 1));
                }
                return v;
            }
            if (_first.TryGetValue(key, out v)) return v;
            v = LiveTimed(key);
            ThrowIfFailed(key);
            if (v == null) return null;   // no provider: not a window key (a coding error; the replay will say missing)
            _first[key] = v;
            Record.Reads.Add(new KeyValuePair<string, string>(key, v));
            return v;
        }
        finally { _readTicks += Stopwatch.GetTimestamp() - t0; }
    }

    /// <summary>A moved function's call as the game made it (C.gen).</summary>
    public void RecordCall(string fn, List<AICandidate> made, int from, IEnumerable<KeyValuePair<string, string>> args = null)
    {
        if (!AISceneLog.On) return;   // recording off (scenes.off): the call goes only into a scene
        try
        {
            var c = new AIGenCall { Fn = fn };
            if (args != null) foreach (var kv in args) c.Args[kv.Key] = kv.Value;
            for (int i = from; i < made.Count; i++)
            {
                var x = made[i];
                c.Out.Add(new AIGenOut { Kind = x.kind ?? "", Key = x.key ?? "", Value = x.value ?? "", Run = x.run, Progress = x.progress, Desc = x.desc ?? "" });
            }
            if (Calls.Count < 64) Calls.Add(c);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("window: record " + fn + " failed", e); }
    }

    /// <summary>
    /// TEST ONLY worldprobe.on (7.2): one path-search tile fact through the window's own tile structures, as a tile query
    /// would answer it: in the view rectangle the tile journal at the observation's revision, outside it the tile journal
    /// (AIWTiles: the "memory journal view" of 7.2) and, for a tile the journal does not have, the first-read record
    /// (the ECS read itself is the one the search already makes and is not repeated; the probe's records are dropped
    /// at the end of the preparation, so behaviour does not change). Since S0w the cost is of these real lookups.
    /// </summary>
    public void ProbeTile(int x, int y, int a, int b, int c, int d)
    {
        long t0 = Stopwatch.GetTimestamp();
        long key = AIWCapture.TileKey(x, y);
        bool inView = Capture != null && x >= Capture.X0 && x <= Capture.X1 && y >= Capture.Y0 && y <= Capture.Y1;
        string have = null;
        if (inView) have = Capture.TileRev >= 0 ? AIWTiles.At(x, y, Capture.TileRev) : null;
        else if (!_probe.TryGetValue(key, out var p)) { have = AIWTiles.Current(x, y); if (have == null) _probe[key] = new ProbeFact { A = a, B = b, C = c, D = d }; }
        if (have != null || inView) _probeKnown++;
        _probeTiles++;
        _probeTicks += Stopwatch.GetTimestamp() - t0;
    }
    int _probeKnown;

    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    public double SnapMs => Ms(_snapTicks);
    /// <summary>The window's own read cost (F1: without the providers' time at first reads, which is LiveCalcMs).</summary>
    public double ReadMs => Ms(Math.Max(0, _readTicks - _liveTicks));
    /// <summary>F1: the providers' time at first reads (pin.off: every read): the game's calculation, not the recording.</summary>
    public double LiveCalcMs => Ms(_liveTicks);

    /// <summary>The preparation's numbers into the play's stats (at the scene capture).</summary>
    public void Report(AISceneStats st)
    {
        st.Window(SnapMs + (Capture?.Ms ?? 0), ReadMs, LiveCalcMs);
        st.Pin(_reads, _samples, _diffs);
        if (_probeTiles > 0) st.Probe(_probeTiles, Ms(_probeTicks), _probeKnown);
        if (Capture != null) st.Wide(Capture.Ms, Capture.StateMs, Capture.MemMs, Capture.TileMs, Capture.ViewCount, TileFirst.Count);
        st.MemCounters(AIWState.MemChanges, AIWState.MemChecks, AIWState.MemCheckMismatch, AIWState.MemResyncs, AIWTiles.Changes);
        st.CacheCounters(AIWState.CacheChecks, AIWState.CacheMismatch);   // re-check S-d
        st.SplitCounters(System.Threading.Interlocked.Read(ref AIWState.SplitFields), System.Threading.Interlocked.Read(ref AIWState.Truncated));   // 2차 수정
        if (Capture != null) st.Hook(Capture.HookMs);
        AIWState.Sizes(out long je, out long jh);
        st.JournalSizes(je, jh, AIWTiles.Journal.Count, AIWTiles.Journal.HistoryEntries);   // M2: the live journals do not grow without end (F6)
    }
}
