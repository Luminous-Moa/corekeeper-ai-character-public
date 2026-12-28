// The reach map built in the arrays of an earlier one (AIBaseGuard.Reach with ReachCells, AIEdge.Reach.cs ReachNow).
//   RRU1/2: 400 random windows one after another, each built in the arrays of the map before the last = AIBaseGuard.Reach of 2318bf894
//           (OldReach below, new arrays); the map handed out last stays as it is while the next one is built
//   RRU3:   the bytes of a map from the second reuse on
//   RRU4:   ReachNow keeps, reuses and drops the two maps
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

public static class ReachReuseTests
{
    public static void Run()
    {
        Same();
        Bytes();
        TwoMaps();
    }

    sealed class Window
    {
        public int N, LoX, LoY; public GuardCell[] Cell; public bool[] View, Other; public (int x, int y) From;
        public BaseMemory Mem; public BigObjectMemory Big;
        // the grid the game side makes: into the given arrays (null: new ones)
        public GuardGrid Grid(ReachCells into)
        {
            int t = N * N;
            var g = into == null ? GuardGrid.Make(LoX, LoY, N, GuardCell.Unknown) : GuardGrid.Make(LoX, LoY, N, GuardCell.Unknown, ReachCells.Of(ref into.read, t));
            if (View != null) g.view = into == null ? new bool[t] : ReachCells.Of(ref into.view, t);
            for (int i = 0; i < t; i++)
            {
                if (View != null) g.view[i] = View[i];
                if (Cell[i] == GuardCell.Unknown) continue;
                g.cell[i] = Cell[i];
                if (Other != null && Other[i]) (g.otherDoor ?? (g.otherDoor = into == null ? new bool[t] : ReachCells.Cleared(ref into.otherDoor, t)))[i] = true;
            }
            return g;
        }
    }

    static Window Make(Random r, int n, bool mem, bool big, bool other)
    {
        int t = n * n;
        var w = new Window { N = n, LoX = r.Next(-60, 60), LoY = r.Next(-60, 60), Cell = new GuardCell[t] };
        double pw = r.NextDouble() * 0.45, pu = r.NextDouble() * 0.3;
        for (int i = 0; i < t; i++) { double v = r.NextDouble(); w.Cell[i] = v < pw ? GuardCell.Closed : v < pw + pu ? GuardCell.Unknown : v < pw + pu + 0.05 ? GuardCell.OwnDoor : v < pw + pu + 0.08 ? GuardCell.ShutDoor : v < pw + pu + 0.13 ? GuardCell.Low : GuardCell.Open; }
        if (big || r.Next(4) > 0)
        {
            w.View = new bool[t]; int vx = r.Next(n), vy = r.Next(n), h = 3 + r.Next(9);
            for (int i = 0; i < t; i++) w.View[i] = Math.Abs(i / n - vx) <= h && Math.Abs(i % n - vy) <= h;
        }
        if (other) { w.Other = new bool[t]; for (int i = 0; i < t; i++) w.Other[i] = w.Cell[i] == GuardCell.OwnDoor && r.Next(2) == 0; }
        w.From = r.Next(12) == 0 ? (w.LoX - 2, w.LoY) : (w.LoX + r.Next(n), w.LoY + r.Next(n));
        (int x, int y) At() => (w.LoX + r.Next(-3, n + 3), w.LoY + r.Next(-3, n + 3));
        if (mem)
        {
            var shape = new BaseShape(); var c = At(); int hw = 2 + r.Next(12), hh = 2 + r.Next(12);
            var walls = new List<(int, int)>(); var doors = new List<(int, int)>(); var seen = new EdgeLastSeen();
            for (int x = c.x - hw; x <= c.x + hw; x++)
                for (int y = c.y - hh; y <= c.y + hh; y++)
                {
                    if (Math.Abs(x - c.x) < hw && Math.Abs(y - c.y) < hh) { shape.inside.Add(EdgeGrid.Key(x, y)); continue; }
                    shape.edge.Add((x, y)); shape.edgeSet.Add(EdgeGrid.Key(x, y));
                    int k = r.Next(8);
                    if (k == 0) shape.gap.Add(EdgeGrid.Key(x, y)); else if (k == 1) doors.Add((x, y)); else if (k < 5) walls.Add((x, y));
                    if (r.Next(3) == 0) seen.Note(x, y, r.Next(5) == 0);
                }
            w.Mem = new BaseMemory(shape, walls, doors, r.Next(4) == 0 ? null : seen);
        }
        if (big)
        {
            w.Big = new BigObjectMemory();
            for (int k = 1 + r.Next(5); k > 0; k--) { var c = At(); w.Big.Seen(k, "Big" + k % 3, c.x, c.y, new List<(int x, int y)> { c, (c.x + 1, c.y), (c.x, c.y + 1), (c.x + 1, c.y + 1) }); }
        }
        return w;
    }

    // every field of a map but the arrays' keeper, its grid's too
    static string Dump(object m)
    {
        var sb = new StringBuilder();
        foreach (var f in m.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (f.FieldType == typeof(ReachCells)) continue;
            var v = f.GetValue(m);
            sb.Append(f.Name).Append(':');
            if (v == null) sb.Append("null");
            else if (v is GuardGrid g) sb.Append('{').Append(Dump(g)).Append('}');
            else if (v is int[] steps) { sb.Append(steps.Length); foreach (int x in steps) sb.Append(',').Append(x); }
            else if (v is bool[] marks) { sb.Append(marks.Length).Append(' '); foreach (bool x in marks) sb.Append(x ? '1' : '0'); }
            else if (v is GuardCell[] cells) { sb.Append(cells.Length).Append(' '); foreach (var x in cells) sb.Append((char)('0' + (int)x)); }
            else if (v is Array) throw new InvalidOperationException("a map's array of a kind not compared: " + f.Name);
            else sb.Append(v);
            sb.Append(';');
        }
        return sb.ToString();
    }

    static void Same()
    {
        var r = new Random(1227);
        int same = 0, total = 0, kept = 0, reused = 0, memGone = 0, otherGone = 0, bigGone = 0; string first = "";
        ReachMap last = null, before = null; string lastText = null; bool hadMem = false, hadOther = false, hadBig = false;
        for (int k = 0; k < 400; k++)
        {
            bool mem = r.Next(2) == 0, big = r.Next(2) == 0, other = r.Next(2) == 0;
            var w = Make(r, r.Next(20) == 0 ? 21 : 49, mem, big, other);
            string old = Dump(OldReach(w.Grid(null), w.From, w.Mem, w.Big));
            var cells = before?.cells ?? new ReachCells(); var openArray = cells.open;
            var m = AIBaseGuard.Reach(w.Grid(cells), w.From, w.Mem, w.Big, cells);
            string now = Dump(m), plain = Dump(AIBaseGuard.Reach(w.Grid(null), w.From, w.Mem, w.Big));
            total++;
            if (now == old && plain == old) same++;
            else if (first == "") { int i = 0; while (i < now.Length && i < old.Length && now[i] == old[i]) i++; first = $"(window {k}, char {i})"; }
            if (last == null || Dump(last) == lastText) kept++;
            if (openArray != null && ReferenceEquals(openArray, m.open)) reused++;
            if (before != null)
            {
                if (hadMem && !mem) memGone++;
                if (hadOther && !other) otherGone++;
                if (hadBig && !big) bigGone++;
            }
            hadMem = last?.rawMaybe != null && last.baseMemory; hadOther = last?.g.otherDoor != null; hadBig = last != null && last.memBig > 0;   // of the map the next build writes over
            before = last; last = m; lastText = now;
        }
        Program.Check(same == total, $"RRU1. a reach map built in an earlier map's arrays, and one in new arrays = the one of 2318bf894: every distance, door, cell, count and null ({same}/{total}) {first}");
        Program.Check(kept == total && reused > 300 && memGone > 20 && otherGone > 20 && bigGone > 5,
            $"RRU2. the map handed out last did not change under the next build ({kept}/{total}); arrays used again {reused} times, over a map with the base's memory by one without {memGone}, with another's door by one without {otherGone}, with a large object remembered by one without {bigGone}");
    }

    static void Bytes()
    {
        var r = new Random(7);
        long Steady(Window w, bool old)
        {
            var maps = new ReachMap[2]; long best = long.MaxValue;
            for (int k = 0; k < 8; k++)
            {
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                if (old) maps[k & 1] = OldReach(w.Grid(null), w.From, w.Mem, w.Big);
                else { var cells = maps[k & 1]?.cells ?? new ReachCells(); maps[k & 1] = AIBaseGuard.Reach(w.Grid(cells), w.From, w.Mem, w.Big, cells); }
                best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - b0);
            }
            return best;
        }
        var plain = Make(r, 49, false, false, false); var full = Make(r, 49, true, true, true);
        long p = Steady(plain, false), f = Steady(full, false), op = Steady(plain, true), of = Steady(full, true);
        Program.Check(p <= 10_000 && f <= 10_000 && op > 60_000 && of > 60_000, $"RRU3. a 49x49 reach map in an earlier one's arrays: {p} B, with the base's memory, a large object and another's door {f} B (at most 10000; 2318bf894: {op} B, {of} B)");
    }

    // ReachNow of AIEdge.Reach.cs on a stand-in grid
    static void TwoMaps()
    {
        string src = @"
using System;
using Unity.Mathematics;
namespace ReachNowScene
{
    public sealed class World { }
    public struct Entity { }
    public static class Time { public static float realtimeSinceStartup; }
    public static class AIBody { public static float3 At; public static float3 Pos(World w, Entity e) => At; }
    public static class AIObjects { public static BigObjectMemory BigSeen(Entity e) => null; }
    public static class AIPlayerSpikeMod { public static void LogError(string what, Exception e) => throw new Exception(what, e); }
    public static class AIEdge
    {
        public sealed class State { public ReachMap reach; public int2 reachAt; public float reachTime = -1f; public ReachMap reachBefore; public bool planSet; }
        static State S = new State();
        static bool _throw, _nest; static ReachMap _inner;
        static int2 StandTile(World w, float3 p) => new int2((int)math.round(p.x), (int)math.round(p.z));
        static BaseMemory MemoryNow() => null;
        static void BreachesNow(World w, Entity e, out string note) { note = """"; if (!_nest) return; _nest = false; _inner = ReachNow(w, e); }
        static GuardGrid GuardGridAround(World w, Entity e, int2 c, ReachCells cells)
        {
            var g = GuardGrid.Make(c.x - 4, c.y - 4, 9, GuardCell.Open, ReachCells.Of(ref cells.read, 81));
            for (int y = 0; y < 9; y++) g.cell[g.Idx(c.x + 1 + (c.x & 1), c.y - 4 + y)] = GuardCell.Closed;
            if (_throw) { _throw = false; throw new InvalidOperationException(""grid""); }
            return g;
        }
"
            + RoslynScene.Method("AIEdge.Reach.cs", "AIEdge", "ReachNow") + @"
        static ReachMap Go(float t, int x) { Time.realtimeSinceStartup = t; AIBody.At = new float3(x, 0, 0); return ReachNow(new World(), default); }
        public static string Checks()
        {
            var a = Go(1f, 0); var aOpen = a.open; var aWas = (int[])a.open.Clone();
            if (!ReferenceEquals(Go(1.2f, 0), a)) return ""a map of the same tile within 0.4 s is not kept"";
            var b = Go(2f, 1); var bOpen = b.open; var bWas = (int[])b.open.Clone();
            for (int i = 0; i < 81; i++) if (a.open[i] != aWas[i]) return ""the map just handed out changed"";
            var c = Go(3f, 0);
            if (!ReferenceEquals(c.open, aOpen) || ReferenceEquals(c.open, b.open)) return ""the third map is not in the first one's arrays"";
            for (int i = 0; i < 81; i++) if (b.open[i] != bWas[i] || c.open[i] != aWas[i]) return ""a distance differs"";
            _throw = true; bool threw = false;
            try { Go(4f, 1); } catch (InvalidOperationException) { threw = true; }
            if (!threw || !ReferenceEquals(S.reach, c) || S.reachBefore != null) return ""after a build that threw: the map now is not kept, or the half-written one is"";
            for (int i = 0; i < 81; i++) if (c.open[i] != aWas[i]) return ""a build that threw changed the map now"";
            var d = Go(5f, 1);
            if (ReferenceEquals(d.open, bOpen) || !ReferenceEquals(S.reachBefore, c)) return ""after a build that threw its arrays are used"";
            S.planSet = true; _nest = true;
            var e = Go(6f, 0);
            if (_inner == null || ReferenceEquals(_inner, e) || !ReferenceEquals(S.reach, e) || !ReferenceEquals(S.reachBefore, _inner)) return ""a build inside a build: the two maps are not the last two"";
            if (ReferenceEquals(_inner.open, e.open) || ReferenceEquals(_inner.g.cell, e.g.cell)) return ""a build inside a build shares its arrays"";
            for (int i = 0; i < 81; i++) if (_inner.open[i] != aWas[i] || e.open[i] != aWas[i]) return ""a build inside a build: a distance differs"";
            return """";
        }
    }
}";
        string bad = (string)RoslynScene.Compile("ReachNowScene", src).GetType("ReachNowScene.AIEdge").GetMethod("Checks").Invoke(null, null);
        Program.Check(bad == "", $"RRU4. ReachNow: kept 0.4 s on a tile, built in the arrays of the map before the last, never in those of the last; a build that throws leaves the map now; a build inside a build has its own arrays {bad}");
    }

    // AIBaseGuard.Reach as it was at 2318bf894, on the Bfs / Spread copies of OldGuard57738 (the same answers: AllocTests AL6)
    static ReachMap OldReach(GuardGrid g, (int x, int y) from, BaseMemory mem = null, BigObjectMemory big = null)
    {
        Func<int, bool> noBorder = null;
        int memEdge = 0, memBeyond = 0, memHidden = 0, memPlanned = 0, memSeenOpen = 0, memBig = 0; string bigNames = "";
        bool[] rawMaybe = null, rawFly = null;
        bool bigLayer = big != null && big.Count > 0 && g.view != null;   // 검수 F4: out of view only, so only with the view known
        if (mem != null || bigLayer)
        {
            // recheck N3: the ways as they were without memory (whether memory changed an enemy's answer)
            rawMaybe = OldGuard57738.SpreadOld(g, from, c => c == GuardCell.Open || c == GuardCell.Unknown);
            rawFly = OldGuard57738.SpreadOld(g, from, c => c == GuardCell.Open || c == GuardCell.Unknown || c == GuardCell.Low);
            var g2 = new GuardGrid { n = g.n, loX = g.loX, loY = g.loY, cell = (GuardCell[])g.cell.Clone() };
            if (mem != null)
            {
                // 재검수 R5: the last looks are noted in one place, the breach scan (Breaches); the reach map only reads them
                for (int i = 0; i < g2.cell.Length; i++)
                {
                    if (g2.cell[i] != GuardCell.Unknown) continue;
                    int x = g.loX + i / g.n, y = g.loY + i % g.n;
                    var r = mem.Remembered(x, y);
                    if (r.HasValue) { g2.cell[i] = r.Value; if (mem.shape.IsEdge(x, y)) memEdge++; }
                }
                // 재실측 N-b, HEAD decision (검수 F2): an edge tile seen before but out of view now is what the AI saw there at its
                // last look — the objects are read in view only, so a natural edge of an object (TheCore between the inside and
                // the core room) read open ground once the AI was 15 tiles away; and a hole seen open (a root dug out, a placed
                // wall broken) stays open (it was hidden as "closed as planned"). No look kept: what the plan says (closed).
                // A door tile is kept as read.
                if (g.view != null)
                    for (int i = 0; i < g2.cell.Length; i++)
                    {
                        if (g.view[i] || g.cell[i] == GuardCell.Unknown) continue;
                        int x = g.loX + i / g.n, y = g.loY + i % g.n;
                        if (!mem.shape.IsEdge(x, y)) continue;
                        bool? last = mem.seen?.Last(x, y);
                        if (mem.doors.Contains(EdgeGrid.Key(x, y)))
                        {
                            // 실측결함수정3 N4 (HEAD decision: out of view = the last look): an own door seen gone (its tile seen
                            // open) is open out of view; seen hanging, it is the door as last seen (the game side reads a
                            // door that fell unseen as the remembered door, AIEdge.GuardGridAround)
                            if (last == true && g2.cell[i] != GuardCell.Open) { g2.cell[i] = GuardCell.Open; memSeenOpen++; }
                            continue;
                        }
                        if (g.cell[i] == GuardCell.OwnDoor || g.cell[i] == GuardCell.ShutDoor) continue;
                        if (last == true) { g2.cell[i] = GuardCell.Open; memSeenOpen++; continue; }
                        if (g2.cell[i] != GuardCell.Open) continue;
                        if (last == false) { g2.cell[i] = GuardCell.Closed; memHidden++; }
                        else if (mem.Remembered(x, y) == GuardCell.Closed) { g2.cell[i] = GuardCell.Closed; memPlanned++; }
                    }
            }
            if (bigLayer)
            {
                // 재실측 N-b, 검수 F3/F4: a large object seen before closes its tiles out of view only (a tile in view is what
                // it is now); an edge tile whose last look was open stays open (that look is of the tile itself)
                var ids = new HashSet<long>(); var names = new List<string>();
                for (int i = 0; i < g2.cell.Length; i++)
                {
                    if (g.view[i] || g2.cell[i] != GuardCell.Open || g.cell[i] == GuardCell.Unknown) continue;
                    int x = g.loX + i / g.n, y = g.loY + i % g.n;
                    var o = big.At(x, y);
                    if (!o.HasValue || mem?.seen?.Last(x, y) == true && mem.shape.IsEdge(x, y)) continue;
                    g2.cell[i] = GuardCell.Closed;
                    if (ids.Add(o.Value.id) && !names.Contains(o.Value.name)) names.Add(o.Value.name);
                }
                memBig = ids.Count; bigNames = string.Join(", ", names);
            }
            g2.view = g.view; g2.otherDoor = g.otherDoor;
            g = g2;
            if (mem != null && !mem.OpenBeyond(g)) { noBorder = i => mem.InBase(g.loX + i / g.n, g.loY + i % g.n); foreach (var e in mem.shape.edge) if (!g.In(e.x, e.y)) memBeyond++; }
        }
        var m = new ReachMap { g = g, baseMemory = mem != null, memEdge = memEdge, memBeyond = memBeyond, memHidden = memHidden, memPlanned = memPlanned, memSeenOpen = memSeenOpen, memBig = memBig, memBigNames = bigNames, rawMaybe = rawMaybe, rawFly = rawFly };
        int T = g.n * g.n;
        m.open = OldGuard57738.BfsOld(g, from, c => c == GuardCell.Open, null, out _);
        m.door = OldGuard57738.BfsOld(g, from, c => c == GuardCell.Open || c == GuardCell.OwnDoor, m.via = new int[T], out _);
        m.maybe = OldGuard57738.SpreadOld(g, from, c => c == GuardCell.Open || c == GuardCell.Unknown, noBorder);
        m.maybeDoor = OldGuard57738.SpreadOld(g, from, c => c == GuardCell.Open || c == GuardCell.Unknown || c == GuardCell.OwnDoor, noBorder);
        m.fly = OldGuard57738.SpreadOld(g, from, c => c == GuardCell.Open || c == GuardCell.Unknown || c == GuardCell.Low, noBorder);
        m.flyKnown = OldGuard57738.BfsOld(g, from, c => c == GuardCell.Open || c == GuardCell.Low, null, out _);   // combat entry: known tiles only
        m.near = OldGuard57738.BfsOld(g, from, c => c == GuardCell.Open || c == GuardCell.Unknown || c == GuardCell.Low, null, out _);
        m.nearDoor = OldGuard57738.BfsOld(g, from, c => c == GuardCell.Open || c == GuardCell.Unknown || c == GuardCell.Low || c == GuardCell.OwnDoor || c == GuardCell.ShutDoor, null, out _);
        m.nearOwnDoor = OldGuard57738.BfsOld(g, from, c => c == GuardCell.Open || c == GuardCell.Unknown || c == GuardCell.Low || c == GuardCell.OwnDoor, null, out _);
        return m;
    }
}
