// AIPlacedWalls — 기지 설계 ①단계 B2 (설계 2026-11-15-기지설계-1단계 design.md 2.1 '놓은 벽 장부', 6A.2 증거 3, 9장 B2 줄; 검수 M8):
// the world's ledger of walls a member placed, AIPlayers/<world>/placed-walls.json. The game has no 'placed' mark on a tile (a
// dirt block placed is a Dirt:wall like the natural one, Core/AIBaseWalls.cs), so the wall-dig rules (6A.2, B4) read this ledger
// to leave a member's wall alone. Unity-free: core-tests PLACEDWALLS. Written by AIPlacedWallBook (the one line in PlaceSkill's
// confirm), always on — the ledger is written with the base design off too (baseplan.off), so the walls placed before it runs are known (설계 2.1). Nothing reads it yet
// but the tests (B4 takes it as evidence 3; B8 reads the file).
//   {"v":1,"walls":[[x,y,"WallDirtBlock","Gemini",unix],…]}   rows sorted by y, then x
//   Note     a wall seen placed: kept only within NearBase tiles of some world base (main or outpost: the move side's re-close
//            places walls anywhere it explores, 설계 2.1 고침 3); the same tile again replaces the row
//   Forget   a tile seen again with no wall is dropped (wallNow: true wall, false no wall, null not seen — kept)
//   TryRead  lenient as base-plan.json: a row out of shape is dropped alone (a warning); a newer "v" is Future (never written over)
//   AIBatchWriter  the 5 s batch: the newest text, written once off the game thread after the delay (설계 2.1 '쓰기는 5초 묶음')
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;

public sealed class PlacedWall
{
    public int X, Y;
    public string Item = "", By = "";
    public long Unix;
}

public sealed class AIPlacedWalls
{
    public const int Version = 1;
    public const string FileName = "placed-walls.json";
    public const string UnknownBy = "미상";
    public const string HostBy = "호스트";
    public const int NearBase = 128;   // 설계 2.1 (고침 3): only tiles this near a world base are kept
    public static string RelPath(string world) => System.IO.Path.Combine("AIPlayers", world ?? "", FileName);

    readonly Dictionary<(int x, int y), PlacedWall> _walls = new Dictionary<(int x, int y), PlacedWall>();
    public Dictionary<string, object> Extra;   // top-level fields not known, kept as read
    public int Count => _walls.Count;
    public bool Contains(int x, int y) => _walls.ContainsKey((x, y));
    public PlacedWall At(int x, int y) => _walls.TryGetValue((x, y), out var w) ? w : null;
    public List<PlacedWall> All()
    {
        var l = new List<PlacedWall>(_walls.Values);
        l.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        return l;
    }

    public static bool NearAny(int x, int y, IEnumerable<(int x, int y)> bases)
    {
        if (bases == null) return false;
        foreach (var b in bases) { long dx = x - b.x, dy = y - b.y; if (dx * dx + dy * dy <= (long)NearBase * NearBase) return true; }
        return false;
    }

    // false: too far from every world base (not kept)
    public bool Note(int x, int y, string item, string by, long unix, IEnumerable<(int x, int y)> bases)
    {
        if (!NearAny(x, y, bases)) return false;
        _walls[(x, y)] = new PlacedWall { X = x, Y = y, Item = item ?? "", By = by ?? "", Unix = unix };
        return true;
    }

    public static bool KeepRecentHost(PlacedWall prev, long nowUnix, long windowSeconds = 1)
        => prev != null && prev.By == HostBy && nowUnix - prev.Unix <= windowSeconds;

    // Records a fallback wall observation without overwriting a recent host placement or accepting empty/None items.
    public bool NoteFallback(int x, int y, string item, string by, long unix, IEnumerable<(int x, int y)> bases)
    {
        if (string.IsNullOrEmpty(item) || item == "None") return false;
        if (KeepRecentHost(At(x, y), unix)) return false;
        return Note(x, y, item, string.IsNullOrEmpty(by) ? UnknownBy : by, unix, bases);
    }

    public bool Remove(int x, int y) => _walls.Remove((x, y));

    // the tiles dropped: seen again (wallNow false) with no wall
    public List<(int x, int y)> Forget(Func<int, int, bool?> wallNow)
    {
        var gone = new List<(int x, int y)>();
        if (wallNow == null) return gone;
        foreach (var k in _walls.Keys) if (wallNow(k.x, k.y) == false) gone.Add(k);
        foreach (var k in gone) _walls.Remove(k);
        gone.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
        return gone;
    }

    // the rows of other put in (a row on the same tile: the later one)
    public void Merge(AIPlacedWalls other)
    {
        if (other == null) return;
        foreach (var w in other._walls.Values)
            if (!_walls.TryGetValue((w.X, w.Y), out var have) || w.Unix >= have.Unix) _walls[(w.X, w.Y)] = w;
    }

    public string Write()
    {
        var sb = new StringBuilder();
        sb.Append("{\"v\":").Append(Version).Append(",\"walls\":[");
        var l = All();
        for (int i = 0; i < l.Count; i++)
        {
            var w = l[i];
            sb.Append(i > 0 ? ",\n" : "\n").Append('[').Append(I(w.X)).Append(',').Append(I(w.Y)).Append(',').Append(ExpJson.S(w.Item)).Append(',').Append(ExpJson.S(w.By))
              .Append(',').Append(w.Unix.ToString(CultureInfo.InvariantCulture)).Append(']');
        }
        sb.Append(l.Count > 0 ? "\n]" : "]");
        BPJson.Extra(sb, Extra);
        sb.Append("}\n");
        return sb.ToString();
    }

    public static AIBasePlanSet.ReadResult TryRead(string text, out AIPlacedWalls book, List<string> warnings = null)
    {
        book = null;
        Dictionary<string, object> d = null;
        try { d = string.IsNullOrWhiteSpace(text) ? null : ExpJson.Parse(text) as Dictionary<string, object>; } catch { d = null; }
        if (d == null || !(d.TryGetValue("v", out var vv) && vv is double v && v == Math.Floor(v))) return AIBasePlanSet.ReadResult.Unreadable;
        if (v > Version) return AIBasePlanSet.ReadResult.Future;
        if (v < 1 || !(d.TryGetValue("walls", out var wv) && wv is List<object> wl)) return AIBasePlanSet.ReadResult.Unreadable;
        var b = new AIPlacedWalls { Extra = BPJson.Unknown(d, "v", "walls") };
        for (int i = 0; i < wl.Count; i++)
        {
            if (!(wl[i] is List<object> r) || r.Count < 5 || !AIBasePlanSet.Num(r[0], out int x) || !AIBasePlanSet.Num(r[1], out int y) || !(r[2] is string item) || !(r[3] is string by)
                || !(r[4] is double u) || u != Math.Floor(u))
            { warnings?.Add($"walls[{i}]: [x,y,품목,멤버,unix] 꼴이 아님 — 버림"); continue; }
            var w = new PlacedWall { X = x, Y = y, Item = item, By = by, Unix = (long)u };
            if (!b._walls.TryGetValue((x, y), out var have) || w.Unix >= have.Unix) b._walls[(x, y)] = w;
        }
        book = b;
        return AIBasePlanSet.ReadResult.Ok;
    }

    public static AIBasePlanStore.Load TryLoad(string path, AIBaseAreaFiles io, out AIPlacedWalls book, List<string> warnings = null) =>
        AIBasePlanStore.LoadFile(path, io, t => (TryRead(t, out var b, warnings), b), () => new AIPlacedWalls(), "PLACEDWALLS", out book);

    // the file operations on disk (the game side's; core-tests fake them): UTF-8 without a BOM, tmp → File.Replace (as AIBase.SaveBases)
    public static AIBaseAreaFiles DiskFiles(Action<string> log) => new AIBaseAreaFiles
    {
        Exists = System.IO.File.Exists,
        Read = f => System.IO.File.ReadAllText(f, Encoding.UTF8),
        Write = (f, s) => { string dir = System.IO.Path.GetDirectoryName(f); if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir); System.IO.File.WriteAllText(f, s, new UTF8Encoding(false)); },
        Replace = (tmp, f) => System.IO.File.Replace(tmp, f, null),
        Move = (a, b) => { if (System.IO.File.Exists(b)) System.IO.File.Delete(b); System.IO.File.Move(a, b); },
        Log = log,
    };

    static string I(int v) => v.ToString(CultureInfo.InvariantCulture);
}

// The 5 s batch (설계 2.1): Post hands the newest text over and returns at once; the first Post of a quiet spell starts a worker
// that waits DelayMs and writes whatever text is newest then (the posts in between are one write). Writes never overlap and an
// older text never lands after a newer one. The worker never logs (the mod's log is main-thread only): a failure is kept and
// given to the next Post's onError, on the caller's thread (as AILatestWriter). Queue / Sleep: tests run it inline.
public sealed class AIBatchWriter
{
    readonly object _gate = new object(), _io = new object();
    readonly int _delayMs;
    readonly Action<string, string> _write;   // path, text; throws on a failure
    string _path, _text;
    long _ver, _written;
    bool _scheduled;
    Exception _error;
    public int Writes { get; private set; }
    public Action<Action> Queue = a => ThreadPool.QueueUserWorkItem(_ => a());
    public Action<int> Sleep = ms => Thread.Sleep(ms);

    public AIBatchWriter(int delayMs, Action<string, string> write) { _delayMs = delayMs; _write = write; }

    public void Post(string path, string text, Action<Exception> onError = null)
    {
        Exception e;
        lock (_gate) { e = _error; _error = null; }
        if (e != null) onError?.Invoke(e);
        lock (_gate)
        {
            _path = path; _text = text; _ver++;
            if (_scheduled) return;
            _scheduled = true;
        }
        Queue(Run);
    }

    void Run()
    {
        try
        {
            Sleep(_delayMs);
            string p, t; long v;
            lock (_gate) { p = _path; t = _text; v = _ver; _text = null; _scheduled = false; }
            if (t == null) return;
            lock (_io)
            {
                if (v <= _written) return;
                _write(p, t);
                _written = v; Writes++;
            }
        }
        catch (Exception e) { lock (_gate) { _error = e; _scheduled = false; } }
    }

    // 검수 G6 (review-b1-b4.md): the text waiting is written now on the caller's thread (the world is left: its last batch is not
    // lost to the next world's posts); the worker queued before finds nothing left. A failure (and one kept before) goes to onError.
    public void Flush(Action<Exception> onError = null)
    {
        string p, t; long v; Exception e;
        lock (_gate) { e = _error; _error = null; p = _path; t = _text; v = _ver; _text = null; }
        if (e != null) onError?.Invoke(e);
        if (t == null) return;
        try
        {
            lock (_io)
            {
                if (v <= _written) return;
                _write(p, t);
                _written = v; Writes++;
            }
        }
        catch (Exception x) { onError?.Invoke(x); }
    }

    // tests: a write is waiting
    public bool Pending { get { lock (_gate) return _scheduled; } }
}

public struct HostPlacementSnap
{
    public long PlayerId;
    public bool PlacedRunning;
    public uint PlacedTick;
    public int LastX, LastY;
    public bool TileTimerRunning;
    public uint TileTimerTick;
    public bool PrevIsWall;
    public int AimX, AimY;
    public bool AimLoaded;
    public bool AimHasWall;
    public int Frame;
}

// Watches server-side human player PlacementCD updates and confirms actual newly added wall tiles.
public sealed class HostWallWatch
{
    public const float ConfirmSeconds = 0.5f;

    struct PendingWall
    {
        public int X, Y;
        public float TriggeredAt;
    }

    string _world;
    readonly Dictionary<long, (bool running, uint tick)> _last = new Dictionary<long, (bool running, uint tick)>();
    readonly Dictionary<long, (int x, int y, bool existedWall, int frame)> _prevAim = new Dictionary<long, (int x, int y, bool existedWall, int frame)>();
    readonly List<PendingWall> _pending = new List<PendingWall>();

    public int PendingCount => _pending.Count;

    public void Clear()
    {
        _world = null;
        _last.Clear();
        _prevAim.Clear();
        _pending.Clear();
    }

    public void Step(
        string world,
        float now,
        IList<HostPlacementSnap> snaps,
        Func<int, int, (bool loaded, bool hasWall, int wallObj)> readWall,
        Action<int, int, int> onConfirmed)
    {
        if (string.IsNullOrEmpty(world)) return;
        if (_world != world) { Clear(); _world = world; }
        if (snaps != null)
        {
            for (int i = 0; i < snaps.Count; i++)
            {
                var snap = snaps[i];
                if (!_last.TryGetValue(snap.PlayerId, out var prev))
                {
                    _last[snap.PlayerId] = (snap.PlacedRunning, snap.PlacedTick);
                }
                else
                {
                    bool triggered = snap.PlacedRunning && (!prev.running || snap.PlacedTick != prev.tick);
                    _last[snap.PlayerId] = (snap.PlacedRunning, snap.PlacedTick);
                    if (triggered && snap.TileTimerRunning && snap.TileTimerTick == snap.PlacedTick && snap.PrevIsWall)
                    {
                        bool preExisted = _prevAim.TryGetValue(snap.PlayerId, out var aim)
                            && aim.x == snap.LastX && aim.y == snap.LastY
                            && snap.Frame >= aim.frame && snap.Frame - aim.frame <= 1
                            && aim.existedWall;
                        if (!preExisted) Enqueue(snap.LastX, snap.LastY, now);
                    }
                }
                if (snap.AimLoaded) _prevAim[snap.PlayerId] = (snap.AimX, snap.AimY, snap.AimHasWall, snap.Frame);
                else _prevAim.Remove(snap.PlayerId);
            }
        }
        if (_pending.Count == 0 || readWall == null) return;
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            var p = _pending[i];
            if (now - p.TriggeredAt > ConfirmSeconds) { _pending.RemoveAt(i); continue; }
            var cell = readWall(p.X, p.Y);
            if (!cell.loaded || !cell.hasWall || cell.wallObj == 0) continue;
            _pending.RemoveAt(i);
            onConfirmed?.Invoke(p.X, p.Y, cell.wallObj);
        }
    }

    void Enqueue(int x, int y, float now)
    {
        for (int i = 0; i < _pending.Count; i++)
        {
            if (_pending[i].X == x && _pending[i].Y == y)
            {
                _pending[i] = new PendingWall { X = x, Y = y, TriggeredAt = now };
                return;
            }
        }
        _pending.Add(new PendingWall { X = x, Y = y, TriggeredAt = now });
    }
}
