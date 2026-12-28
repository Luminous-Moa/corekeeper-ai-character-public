// merge-search-tests (mergesearch-20261113): the real AITunnel batch plans (AITunnel.cs up to the tunnel skill, cut by
// run.sh, with AITunnelSearch / AITunnelMerge / AIPathBreak / AIMoveEstimate from Core) on random synthetic maps.
//   check  [--n N] [--seed S]   each scenario twice — the separate searches (PlanBatch.MergeOff) and the merged ones — and
//                               compares every plan field, reason, visited list, plan log line, read list and validation
//                               result line by line; edge asks: separate ⊆ merged. Prints the merged lines' digest.
//   lines  [--n N] [--seed S]   prints the lines of the default mode (old code: separate; new code: merged) for run.sh
//                               --compare (old commit against the working tree), and the digest
//   bench                       representative maps: expansions and time, separate against merged
// Exit code: number of failures.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Entities;
using Unity.Mathematics;
using Random = System.Random;

public static class Program
{
    internal static readonly World Server = new World();
    internal static readonly Entity Player = new Entity { Index = 1, Version = 1 };
    static readonly FieldInfo MergeOffField = typeof(AITunnel.PlanBatch).GetField("MergeOff", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
    static readonly MethodInfo MergeSummaryMethod = typeof(AITunnel.PlanBatch).GetMethod("MergeSummary");
    static readonly PropertyInfo VisitedProp = typeof(AITunnel.PlanJob).GetProperty("Visited", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
    static readonly FieldInfo VisitedField = typeof(AITunnel.PlanJob).GetField("visited", BindingFlags.NonPublic | BindingFlags.Instance);
    static readonly FieldInfo PlanField = typeof(AITunnel.PlanJob).GetField("plan", BindingFlags.NonPublic | BindingFlags.Instance);
    // 모드성능 S4: the decision window's test switch (null on a tree before S4: always unbounded)
    internal static readonly FieldInfo WindowOffField = typeof(AITunnel.PlanBatch).GetField("WindowOff", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
    // the asked tiles of a finished single search stay readable (Describe); null on a tree that never gives them back
    static readonly FieldInfo KeepVisitedField = typeof(AITunnel.PlanBatch).GetField("KeepVisited", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
    internal static void KeepVisited(bool on) => KeepVisitedField?.SetValue(null, on);
    static int failures;

    public static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.OutputEncoding = new UTF8Encoding(false);
        string cmd = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "check";
        int n = 400, seed = 20261113;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--n") n = int.Parse(args[i + 1]);
            if (args[i] == "--seed") seed = int.Parse(args[i + 1]);
        }
        KeepVisited(true);
        var searchPool = Type.GetType("SearchPoolCheck")?.GetMethod("Run");
        if (cmd == "bench") return Bench();
        if (cmd == "alloc") return AllocBench.Run(n == 400 ? 40 : n, seed);   // 할당줄이기 alloc1 (impl-5.md): bytes per preparation batch
        if (cmd == "facts") return AllocBench.Facts();   // alloc1: the tile fact store's share of a batch (bytes, time)
        if (cmd == "pool")   // alloc1: pooled batches do not mix; the single search's tables (SearchPoolCheck.cs)
        {
            int bad = AllocBench.PoolCheck(seed, n == 400 ? 60 : n);
            if (searchPool == null) { Console.WriteLine("SEARCH POOL CHECKS FAILED: this tree has no PlanJob.JobScratch"); return bad + 1; }
            return bad + (int)searchPool.Invoke(null, new object[] { seed, n == 400 ? 60 : n });
        }
        if (cmd == "dump") { int ds = n; foreach (var off in new[] { true, false }) { Console.WriteLine(off ? "== separate" : "== merged"); foreach (var l in RunScenario(seed, ds, off).Lines) Console.WriteLine(l.Length > 400 ? l.Substring(0, 400) : l); } return 0; }
        bool canMerge = MergeOffField != null;
        if (cmd == "lines")
        {
            ulong all = 14695981039346656037UL; int count = 0;
            for (int s = 0; s < n + 4; s++)
                foreach (var l in RunScenario(seed, s, null).Lines)
                {
                    if (l.StartsWith("INFO ")) continue;
                    Console.WriteLine(l); all = Fnv(all, l); count++;
                }
            Console.WriteLine($"DIGEST {all:x16} lines {count} code {(canMerge ? "new" : "old")}");
            return 0;
        }
        if (!canMerge) { Console.WriteLine("FAIL: this AITunnel has no PlanBatch.MergeOff (old code: use lines)"); return 1; }
        var material = Type.GetType("MaterialPlanCheck")?.GetMethod("Run");
        if (cmd == "material")
        {
            if (material == null) { Console.WriteLine("MATERIAL PLAN CHECKS FAILED: this tree has no PlanMaterial"); return 1; }
            return (int)material.Invoke(null, null);
        }
        if (cmd == "slice") return SliceCheck(seed, n);
        // 모드성능 S3: the home distance map against the real walk-only plans (HomeCheck.cs, built only when the tree has AIHomeMap)
        // (the home map is compared with the old unbounded walk-only plan: the window off — 모드성능 S4)
        if (cmd == "homebench" || cmd == "home") WindowOffField?.SetValue(null, true);
        // 모드성능 S4: the decision window against the old unbounded searches (WindowCheck.cs, built only when the tree has AIWindowLeg)
        if (cmd == "bodylines") { var wb = Type.GetType("WindowCheck")?.GetMethod("BodyLines"); if (wb == null) { Console.WriteLine("BODYLINES: this tree has no WindowCheck"); return 1; } return (int)wb.Invoke(null, new object[] { seed, n }); }   // farleg 검수 L2
        if (cmd == "window" || cmd == "windowbench")
        {
            var wc = Type.GetType("WindowCheck");
            if (wc == null) { Console.WriteLine("WINDOW CHECKS FAILED: this tree has no AIWindowLeg"); return 1; }
            return cmd == "window" ? (int)wc.GetMethod("Run").Invoke(null, new object[] { seed, n }) : (int)wc.GetMethod("Bench").Invoke(null, null);
        }
        // farleg F1 (FarLegCheck.cs, built only when AIWindowLeg has FrontJob): the far-leg rule on fogged caves
        if (cmd == "farleg") { var fl = Type.GetType("FarLegCheck"); if (fl == null) { Console.WriteLine("FARLEG CHECKS FAILED: this tree has no AIWindowLeg.FrontJob"); return 1; } return (int)fl.GetMethod("Run").Invoke(null, new object[] { seed, n }); }
        // crossfill X2 (CrossFillCheck.cs, built only when the tree has Core/AIFillCross): the fill tiles on water / pit / lava bands
        if (cmd == "crossfill-alloc") { var ca = Type.GetType("CrossFillCheck"); if (ca == null) { Console.WriteLine("CROSSFILL ALLOC FAILED: this tree has no AIFillCross"); return 1; } return (int)ca.GetMethod("AllocOn").Invoke(null, new object[] { seed, n == 400 ? 40 : n }); }   // 재검수 N1: the switch on against off, bytes and notes
        if (cmd == "crossfill") { var cf = Type.GetType("CrossFillCheck"); if (cf == null) { Console.WriteLine("CROSSFILL CHECKS FAILED: this tree has no AIFillCross"); return 1; } return (int)cf.GetMethod("Run").Invoke(null, new object[] { seed, n }); }
        if (cmd == "frontier") { var fc = Type.GetType("FrontierCheck"); if (fc == null) { Console.WriteLine("FRONTIER CHECKS FAILED: this tree has no FrontierCheck"); return 1; } return (int)fc.GetMethod("Run").Invoke(null, null); }
        if (cmd == "perf-s1") { var ps = Type.GetType("PerfStage1Check"); if (ps == null) { Console.WriteLine("PERF STAGE 1 CHECKS FAILED: this tree has no PerfStage1Check"); return 1; } return (int)ps.GetMethod("Run").Invoke(null, null); }
        if (cmd == "perf-s2a") { var ps = Type.GetType("PerfStage2aCheck"); if (ps == null) { Console.WriteLine("PERF STAGE 2A CHECKS FAILED: this tree has no PerfStage2aCheck"); return 1; } return (int)ps.GetMethod("Run").Invoke(null, null); }
        if (cmd == "perf-s2b1") { var ps = Type.GetType("PerfStage2b1Check"); if (ps == null) { Console.WriteLine("PERF STAGE 2B1 CHECKS FAILED: this tree has no PerfStage2b1Check"); return 1; } return (int)ps.GetMethod("Run").Invoke(null, null); }
        if (cmd == "perf-s3a") { var ps = Type.GetType("PerfStage3ACheck"); if (ps == null) { Console.WriteLine("PERF STAGE 3A CHECKS FAILED: this tree has no PerfStage3ACheck"); return 1; } return (int)ps.GetMethod("Run").Invoke(null, null); }
        if (cmd == "homebench") { var hb = Type.GetType("HomeBench")?.GetMethod("Run"); return hb == null ? 1 : (int)hb.Invoke(null, null); }
        if (cmd == "home") { var hm = Type.GetType("HomeCheck")?.GetMethod("Run"); if (hm == null) { Console.WriteLine("HOME CHECKS FAILED: this tree has no AIHomeMap"); return 1; } return (int)hm.Invoke(null, new object[] { seed, n }); }
        ulong digest = 14695981039346656037UL; int lines = 0, jobs = 0, fallbacks = 0, edgeExtra = 0;
        long sepExp = 0, madeExp = 0; int requests = 0, fromExisting = 0;
        for (int s = 0; s < n + 4; s++)
        {
            var a = RunScenario(seed, s, true);
            var b = RunScenario(seed, s, false);
            var la = a.Lines.Where(l => !l.StartsWith("INFO ") && !l.StartsWith("EDGE ")).ToList();
            var lb = b.Lines.Where(l => !l.StartsWith("INFO ") && !l.StartsWith("EDGE ")).ToList();
            int diffAt = -1;
            for (int i = 0; i < Math.Max(la.Count, lb.Count); i++)
                if (i >= la.Count || i >= lb.Count || la[i] != lb[i]) { diffAt = i; break; }
            if (diffAt >= 0)
            {
                failures++;
                if (failures <= 5)
                {
                    Console.WriteLine($"[FAIL] scenario {s}: line {diffAt} differs");
                    Console.WriteLine("  separate: " + (diffAt < la.Count ? Trim(la[diffAt]) : "<none>"));
                    Console.WriteLine("  merged:   " + (diffAt < lb.Count ? Trim(lb[diffAt]) : "<none>"));
                }
            }
            if (!a.EdgeAsks.IsSubsetOf(b.EdgeAsks)) { failures++; if (failures <= 5) Console.WriteLine($"[FAIL] scenario {s}: a separate edge ask is missing from the merged ones"); }
            edgeExtra += b.EdgeAsks.Count - a.EdgeAsks.Count;
            foreach (var l in lb) { digest = Fnv(digest, l); lines++; }
            jobs += b.Jobs; fallbacks += b.Fallbacks; sepExp += b.SingleExpanded; madeExp += b.Made; requests += b.Requests; fromExisting += b.FromExisting;
        }
        Console.WriteLine($"scenarios {n + 4}, jobs {jobs}, merged requests {requests}, answered from an existing expansion {fromExisting}, fallbacks {fallbacks}, edge asks only merged {edgeExtra}");
        Console.WriteLine($"expansions: separate {sepExp}, merged {madeExp} ({(sepExp == 0 ? 0 : 100.0 * (sepExp - madeExp) / sepExp):F1}% fewer)");
        Console.WriteLine($"DIGEST {digest:x16} lines {lines}");
        if (cmd == "check" && material != null) failures += (int)material.Invoke(null, null);
        var perfS1 = Type.GetType("PerfStage1Check")?.GetMethod("Run");
        if (cmd == "check" && perfS1 != null) failures += (int)perfS1.Invoke(null, null);
        var perfS2b1 = Type.GetType("PerfStage2b1Check")?.GetMethod("Run");
        if (cmd == "check" && perfS2b1 != null) failures += (int)perfS2b1.Invoke(null, null);
        var perfS3a = Type.GetType("PerfStage3ACheck")?.GetMethod("Run");
        if (cmd == "check" && perfS3a != null) failures += (int)perfS3a.Invoke(null, null);
        if (cmd == "check" && searchPool != null) failures += (int)searchPool.Invoke(null, new object[] { seed, 40 });
        var toolShort = Type.GetType("ToolShortCheck")?.GetMethod("Run");   // PlannedDamage on the tool the hand takes; a failed plan's tool-short reduction
        if (cmd == "check" && toolShort != null) failures += (int)toolShort.Invoke(null, null);
        // the game-data bonus is unknown (false) when AIMiningData is not wired in (no copy of its read here)
        if (cmd == "check" && AITunnel.DataMiningBonus(null, ObjectID.Pot, 0, out _)) { failures++; Console.WriteLine("[FAIL] AITunnel.DataMiningBonus with no ExtraDataMiningBonus wired must be false"); }
        Console.WriteLine(failures == 0 ? "MERGE SEARCH CHECKS OK" : $"MERGE SEARCH CHECKS FAILED ({failures})");
        return failures;
    }

    static string Trim(string s) => s.Length > 600 ? s.Substring(0, 600) + "…" : s;

    // 모드성능 S2 (2026-11-23 design.md 3-② 1, AheadPlan): a route measured ahead is the same job PlanC ran whole, run in steps
    // of 32 units and earlier than the build's other asks. On the real AITunnel, per scenario (the merged single searches as in
    // production): every ask whole (Step(4096) = RunUntilDone) in the build's order, against every ask in steps of 32 in the
    // reverse order — each ask's plan line (plan fields, reason, tool-short reduction, visited list, the plan's own facts) the
    // same. Then the shared trees (StepSearches) and their per-target queries (BeginPlan) of the plain asks, whole against in
    // steps of 32 in the same order (a query's facts — tool-short walls, unknown cells — count the trees' cells read by the
    // queries before it, so the order is kept: AheadPlan never measures a shared-tree query). Scenarios with an injected read
    // failure are left out (which ask meets it first follows the order).
    // 검수1 L1: mode 0 no failure (ThrowAt cleared), 1 the old way (each ask whole), 2 the ahead way (each ask in steps of 32
    // first; on an exception the job is abandoned and PlanC runs the ask whole). An exception PlanC meets ends the build.
    static List<string> L1Run(int seed, int id, int mode, bool always)
    {
        var r = new Random(seed * 7919 + id);
        BuildMap(r, id, out var asks, out _, out _);
        if (mode == 0) Sim.ThrowAt = null;
        Sim.ThrowAlways = always;
        MergeOffField.SetValue(null, false);
        Sim.Reads.Clear(); Sim.EdgeAsks.Clear(); Sim.PlaceLog.Clear();
        var lines = new List<string>();
        try
        {
            var batch = AITunnel.BeginBatch(Server, Player, Sim.Pos);
            while (!batch.StepCapture(32)) { }
            for (int i = 0; i < asks.Count; i++)
            {
                var a = asks[i];
                if (mode == 2)
                {
                    AITunnel.PlanJob aj = null; bool failed = false;
                    try { aj = Begin(batch, a); while (!aj.Step(32)) { } }
                    catch (Exception) { failed = true; try { aj?.Abandon(); } catch { } }
                    if (!failed) { lines.Add(Describe(aj, a, i)); continue; }   // PlanC takes it
                }
                try { var job = Begin(batch, a); while (!job.Step(4096)) { } lines.Add(Describe(job, a, i)); }
                catch (Exception e) { lines.Add($"J {i} EXC {e.GetType().Name}: {e.Message}"); break; }
            }
        }
        finally { Sim.ThrowAlways = false; }
        return lines;
    }

    static int SliceCheck(int seed, int n)
    {
        int asksSeen = 0, sharedSeen = 0, skipped = 0, fails = 0;
        for (int s = 0; s < n + 4; s++)
        {
            int id = s >= 0 && s < 4 ? 1000000 + s : s;
            var lines = new List<string>[4];
            for (int mode = 0; mode < 4; mode++)
            {
                var r = new Random(seed * 7919 + id);
                BuildMap(r, id, out var asks, out _, out var start);
                if (Sim.ThrowAt.HasValue) { lines = null; break; }
                MergeOffField.SetValue(null, false);
                Sim.Reads.Clear(); Sim.EdgeAsks.Clear(); Sim.PlaceLog.Clear();
                var batch = AITunnel.BeginBatch(Server, Player, Sim.Pos);
                while (!batch.StepCapture(32)) { }
                bool shared = mode >= 2, sliced = mode % 2 == 1;
                var order = Enumerable.Range(0, asks.Count).Where(i => !shared || (!asks[i].WalkOnly && !asks[i].NoExplosive && asks[i].Damage < 0)).ToList();
                if (sliced && !shared) order.Reverse();   // (shared-tree queries: the same order — their facts count the trees' cells read so far)
                if (shared) while (!batch.StepSearches(sliced ? 32 : 4096)) { }
                var res = new SortedDictionary<int, string>();
                foreach (int i in order)
                {
                    var a = asks[i];
                    var job = shared ? batch.BeginPlan(a.T, -1, a.AllowEdge) : Begin(batch, a);
                    while (!job.Step(sliced ? 32 : 4096)) { }
                    res[i] = Describe(job, a, i);
                }
                lines[mode] = res.Values.ToList();
            }
            if (lines == null) { skipped++; continue; }
            for (int k = 0; k < 2; k++)
            {
                var wl = lines[2 * k]; var sl = lines[2 * k + 1];
                int at = -1;
                for (int i = 0; i < Math.Max(wl.Count, sl.Count); i++) if (i >= wl.Count || i >= sl.Count || wl[i] != sl[i]) { at = i; break; }
                if (at >= 0)
                {
                    fails++;
                    if (fails <= 5)
                    {
                        Console.WriteLine($"[FAIL] scenario {s} ({(k == 0 ? "single searches" : "shared trees")}): ask line {at} differs");
                        Console.WriteLine("  whole:  " + (at < wl.Count ? Trim(wl[at]) : "<none>"));
                        Console.WriteLine("  sliced: " + (at < sl.Count ? Trim(sl[at]) : "<none>"));
                    }
                }
                if (k == 0) asksSeen += wl.Count; else sharedSeen += wl.Count;
            }
        }
        Console.WriteLine($"scenarios {n + 4} (left out with a read failure {skipped}), single asks {asksSeen}, shared-tree asks {sharedSeen}");
        // 모드성능 검수1 L1: a read failure inside an ahead search (sliced). AheadPlan abandons the job and keeps nothing; the merged
        // expansion it was continuing is marked Broken and replaced, so PlanC's own search runs on clean state:
        //   transient (the read fails once): every ask's line = the same scenario with no failure at all (no half-advanced
        //     expansion left behind)
        //   repeating (the read fails every time): the lines = the old way (each ask whole, no ahead) — the same plans before it
        //     and the same exception at the same ask (PlanC throws at its site, as before)
        int l1Transient = 0, l1Repeat = 0;
        for (int s = 0; s < n + 4; s++)
        {
            int id = s >= 0 && s < 4 ? 1000000 + s : s;
            var probe = new Random(seed * 7919 + id); BuildMap(probe, id, out _, out _, out _);
            if (!Sim.ThrowAt.HasValue) continue;
            var clean = L1Run(seed, id, 0, false); var aheadOnce = L1Run(seed, id, 2, false);
            var oldAlways = L1Run(seed, id, 1, true); var aheadAlways = L1Run(seed, id, 2, true);
            bool sawExc = aheadAlways.Count > 0 && aheadAlways[aheadAlways.Count - 1].Contains(" EXC ");
            if (!clean.SequenceEqual(aheadOnce)) { fails++; if (fails <= 8) Console.WriteLine($"[FAIL] L1 scenario {s}: after a transient read failure in an ahead search the plans differ from a clean run"); }
            if (!oldAlways.SequenceEqual(aheadAlways)) { fails++; if (fails <= 8) Console.WriteLine($"[FAIL] L1 scenario {s}: with a repeating read failure the ahead way differs from the old way"); }
            l1Transient++; if (sawExc) l1Repeat++;
        }
        Console.WriteLine($"L1: scenarios with a read failure {l1Transient} (transient: clean = ahead; repeating: old = ahead, of which {l1Repeat} end in the same exception)");
        Console.WriteLine(fails == 0 ? "SLICE CHECKS OK" : $"SLICE CHECKS FAILED ({fails})");
        return fails;
    }

    internal sealed class Outcome
    {
        public readonly List<string> Lines = new List<string>();
        public HashSet<int2> EdgeAsks = new HashSet<int2>();
        public int Jobs, Fallbacks, Requests, FromExisting;
        public long SingleExpanded, Made;
    }

    // ---- scenarios
    internal struct Ask { public int2 T; public bool WalkOnly, NoExplosive, AllowEdge; public int Damage; }

    internal static void BuildMap(Random r, int s, out List<Ask> asks, out bool interleave, out int2 start)
    {
        Sim.Map = new Dictionary<int2, SimCell>();
        Sim.Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>();
        Sim.Walls = new Dictionary<int, (bool, int, int, ObjectID)>
        {
            [1] = (true, 10, 0, ObjectID.DirtWall), [2] = (true, 30, 10, ObjectID.StoneWall), [3] = (true, 50, 25, ObjectID.TinWall),
            [4] = (true, 80, 40, ObjectID.IronWall), [5] = (false, 0, 0, ObjectID.None), [6] = (true, 20, 0, ObjectID.BombWall),
            [7] = (true, 90, 60, ObjectID.None), [8] = (true, 40, 0, ObjectID.ScarletWall),
        };
        Sim.Roots = new Dictionary<int, (bool, int, int, ObjectID)> { [1] = (true, 20, 0, ObjectID.BigRoot), [2] = (true, 60, 55, ObjectID.BigRoot), [3] = (false, 0, 0, ObjectID.None) };
        Sim.Explosive = new HashSet<ObjectID> { ObjectID.BombWall };
        bool large = s >= 1000000;
        int w = large ? 400 : r.Next(6, 48), h = large ? 400 : r.Next(6, 40);
        int ox = r.Next(-50, 50), oy = r.Next(-50, 50);
        double pWall = large ? 0.08 : r.NextDouble() * 0.45, pWater = r.NextDouble() * 0.1;
        Sim.ViewRadius = large ? 1000f : (float)(2 + r.NextDouble() * 14);
        Sim.EdgeActive = s >= 1000002 || r.NextDouble() < 0.7;
        // every tenth map: a whole ring of edge walls round the start with one open gap, the targets mostly outside —
        // the first way goes round by the gap, the edge way through the ring (the detour check and plan.alt)
        bool ringMap = s >= 1000002 || s % 10 == 9;
        Sim.Effect = r.Next(0, 31);
        if (ringMap && !large) { w = 44; h = 44; pWall *= 0.3; Sim.ViewRadius = 30f; }
        start = ringMap && !large ? new int2(ox + 22, oy + 22) : new int2(ox + r.Next(w), oy + r.Next(h));
        Sim.Pos = new float3(start.x, 0, start.y);
        int ring = ringMap && !large ? r.Next(8, 16) : r.Next(2, 12);
        int ent = 100;
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                var t = new int2(ox + x, oy + y);
                var c = new SimCell();
                double p = r.NextDouble();
                if (p < pWall) { c.Kind = K.Wall; c.Tileset = 1 + r.Next(8); }
                else if (p < pWall + pWater) c.Kind = K.Water;
                else if (!large && p < pWall + pWater + 0.03) { c.Kind = K.Root; c.Tileset = 1 + r.Next(3); }
                else if (!large && p < pWall + pWater + 0.06) { c.Kind = K.Door; c.DoorThere = r.Next(2) == 0; c.DoorBlocked = r.Next(2) == 0; }
                else if (!large && p < pWall + pWater + 0.08) c.Kind = K.Obj;
                else if (!large && p < pWall + pWater + 0.11)
                {
                    c.Kind = K.Brk;
                    // a multi-tile object: the neighbour to the west of the same kind shares its entity half the time
                    var west = new int2(t.x - 1, t.y);
                    if (Sim.Breakables.TryGetValue(west, out var wb) && r.Next(2) == 0) Sim.Breakables[t] = wb;
                    else Sim.Breakables[t] = (r.Next(5, 40), r.Next(0, 12), r.Next(2) == 0 ? ObjectID.Pot : ObjectID.Crate, r.Next(1, 3), ent++);
                }
                else c.Kind = K.Open;
                c.Mem = large || r.NextDouble() < 0.6;
                double m = r.NextDouble();
                c.Map = large ? AITravel.MapWalk : m < 0.6 ? AITravel.MapWalk : m < 0.85 ? AITravel.MapUnknown : AITravel.MapBlocked;
                int d = Math.Abs(t.x - start.x) + Math.Abs(t.y - start.y);
                if (c.Kind == K.Wall && (d == ring || d == ring + 1) && r.NextDouble() < 0.8) c.Edge = true;
                if (ringMap && d == ring) { bool gap = t.x > start.x && Math.Abs(t.y - start.y) <= 1; c.Kind = gap ? K.Open : K.Wall; c.Tileset = 1; c.Edge = !gap; c.Mem = true; c.Map = AITravel.MapWalk; }
                if (c.Map != AITravel.MapUnknown) c = Sim.Observe(c);
                Sim.Map[t] = c;
            }
        if (Sim.Map.TryGetValue(start, out var sc) && r.Next(3) > 0) { sc.Kind = K.Open; if (sc.Map != AITravel.MapUnknown) sc = Sim.Observe(sc); Sim.Map[start] = sc; }
        var cells = Sim.Map.Keys.ToList();
        var edges = cells.Where(t => Sim.Map[t].Edge).ToList();
        asks = new List<Ask>();
        int n = large ? 6 : r.Next(1, 15);
        for (int i = 0; i < n; i++)
        {
            var a = new Ask { Damage = -1 };
            double p = r.NextDouble();
            if (p < 0.05) a.T = start;
            else if (p < 0.20 && asks.Count > 0) a.T = asks[r.Next(asks.Count)].T;
            else if (p < 0.25) a.T = new int2(ox - 5 - r.Next(5), oy + r.Next(h));
            else if (p < 0.33 && edges.Count > 0) a.T = edges[r.Next(edges.Count)];
            else if (p < 0.50) a.T = new int2(start.x + r.Next(-3, 4), start.y + r.Next(-3, 4));
            else if (ringMap && !large && r.Next(2) == 0) { a.T = new int2(start.x - ring - 1 - r.Next(5), start.y + r.Next(-4, 5)); }
            else a.T = cells[r.Next(cells.Count)];
            double f = r.NextDouble();
            a.WalkOnly = f < 0.18; a.NoExplosive = !a.WalkOnly && f < 0.32 || f < 0.03;
            a.AllowEdge = r.NextDouble() < 0.1;
            if (r.NextDouble() < 0.05) a.Damage = r.Next(21, 70);
            asks.Add(a);
            // FirstOfThree: three stands around one target, asked in turn
            if (!large && r.NextDouble() < 0.1)
                for (int k = 0; k < 3; k++) asks.Add(new Ask { T = new int2(a.T.x + (k == 0 ? 1 : k == 1 ? -1 : 0), a.T.y + (k == 2 ? 1 : 0)), Damage = -1 });
        }
        interleave = !large && r.NextDouble() < 0.2;
        Sim.ThrowAt = !interleave && r.NextDouble() < 0.08 ? cells[r.Next(cells.Count)] : (int2?)null;
    }

    internal static Outcome RunScenario(int seed, int s, bool? mergeOff)
    {
        int id = s >= 0 && s < 4 ? 1000000 + s : s;   // the first four are the large maps (the search cap; the last two with an edge ring)
        var r = new Random(seed * 7919 + id);
        BuildMap(r, id, out var asks, out bool interleave, out var start);
        if (mergeOff.HasValue) MergeOffField.SetValue(null, mergeOff.Value);
        var o = new Outcome();
        var sched = new Random(seed + id * 31);
        Sim.Reads.Clear(); Sim.EdgeAsks.Clear(); Sim.PlaceLog.Clear();
        o.Lines.Add($"S {id} start ({start.x},{start.y}) cells {Sim.Map.Count} asks {asks.Count} edge {Sim.EdgeActive} effect {Sim.Effect} view {Sim.ViewRadius:F2} interleave {interleave} throw {(Sim.ThrowAt.HasValue ? $"({Sim.ThrowAt.Value.x},{Sim.ThrowAt.Value.y})" : "-")}");
        var batch = AITunnel.BeginBatch(Server, Player, Sim.Pos);
        while (!batch.StepCapture(32)) { }
        var results = new string[asks.Count];
        if (!interleave)
        {
            for (int i = 0; i < asks.Count; i++) results[i] = RunJob(batch, asks[i], sched, i, o);
        }
        else
        {
            // two searches at a time, stepped alternately with small budgets
            var live = new List<(int i, AITunnel.PlanJob job)>();
            int next = 0;
            while (next < asks.Count || live.Count > 0)
            {
                while (live.Count < 2 && next < asks.Count) { live.Add((next, Begin(batch, asks[next]))); next++; }
                int k = sched.Next(live.Count);
                var (i, job) = live[k];
                if (job.Step(1 + sched.Next(40))) { results[i] = Describe(job, asks[i], i); o.Jobs++; live.RemoveAt(k); }
            }
        }
        foreach (var l in results) o.Lines.Add(l);
        // two searches stepped alternately finish in an order that depends on their work units: their log lines sorted
        foreach (var l in interleave ? Sim.PlaceLog.OrderBy(x => x, StringComparer.Ordinal).ToList() : Sim.PlaceLog) o.Lines.Add("LOG " + l);
        var reads = Sim.Reads.ToList();
        o.Lines.Add(interleave ? $"READSET {Hash(reads.Distinct().OrderBy(t => t.x).ThenBy(t => t.y))} n {reads.Distinct().Count()}"
            : $"READS {Hash(reads)} n {reads.Count}");
        o.EdgeAsks = new HashSet<int2>(Sim.EdgeAsks);
        o.Lines.Add($"EDGE {o.EdgeAsks.Count}");
        if (MergeSummaryMethod != null && mergeOff != true)
        {
            string m = (string)MergeSummaryMethod.Invoke(batch, null);
            o.Lines.Add("INFO merge " + m);
            var parts = m.Split(' ')[0].Split('/');
            o.Requests = int.Parse(parts[0]); o.FromExisting = int.Parse(parts[2]);
            var f = typeof(AITunnel.PlanBatch).GetField("MergeSingleExpanded", BindingFlags.NonPublic | BindingFlags.Instance);
            o.SingleExpanded = (long)f.GetValue(batch); o.Made = o.SingleExpanded - long.Parse(parts[3]);
            o.Fallbacks = (int)typeof(AITunnel.PlanBatch).GetField("MergeFallbacks", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(batch);
        }
        // validation: unchanged, one read tile changed, or one tile no search read changed
        int mode = r.Next(3);
        var readSet = new HashSet<int2>(reads);
        int2? mutated = null;
        // Restrict mode 1 live terrain mutations to in-view read tiles so validation semantics match across commits.
        var inViewReads = (interleave ? readSet.OrderBy(t => t.x).ThenBy(t => t.y) : reads.AsEnumerable())
            .Where(t => Sim.Map.ContainsKey(t) && Sim.IsInView(Sim.Pos, t)).ToList();
        if (mode == 1 && inViewReads.Count > 0) mutated = inViewReads[r.Next(inViewReads.Count)];
        if (mode == 2) { var unread = Sim.Map.Keys.Where(t => !readSet.Contains(t)).ToList(); if (unread.Count > 0) mutated = unread[r.Next(unread.Count)]; }
        if (mutated.HasValue && Sim.Map.TryGetValue(mutated.Value, out var mc))
        {
            mc.Kind = mc.Kind == K.Wall ? K.Open : K.Wall; mc.Tileset = 1; Sim.Map[mutated.Value] = mc;
        }
        Sim.Reads.Clear();
        batch.BeginValidation();
        while (!batch.StepValidation(1 + sched.Next(40))) { }
        var vreads = Sim.Reads.ToList();
        // interleaved: the validation order follows the read order, so a stop at the changed tile is compared by its reason
        o.Lines.Add($"VALID mode {mode} changed {batch.Changed} reason '{batch.Reason}' reads {(interleave ? (batch.Changed ? "-" : Hash(vreads.Distinct().OrderBy(t => t.x).ThenBy(t => t.y)) + " n " + vreads.Count) : Hash(vreads) + " n " + vreads.Count)}");
        ReleaseBatch(batch);   // alloc1: the next scenario takes this batch's tables and expansions from the pools (old code: none)
        return o;
    }

    // alloc1 (impl-5.md A1·A2): the batch's release, when the code has it (the old code drops the batch to the GC)
    internal static readonly MethodInfo ReleaseMethod = typeof(AITunnel.PlanBatch).GetMethod("Release");
    internal static void ReleaseBatch(AITunnel.PlanBatch batch) => ReleaseMethod?.Invoke(batch, null);

    internal static AITunnel.PlanJob Begin(AITunnel.PlanBatch batch, Ask a) =>
        batch.BeginSinglePlan(a.T, a.Damage, a.AllowEdge, a.WalkOnly, a.NoExplosive);

    static string RunJob(AITunnel.PlanBatch batch, Ask a, Random sched, int i, Outcome o)
    {
        AITunnel.PlanJob job = null;
        try
        {
            job = Begin(batch, a);
            int[] budgets = { 1, 3, 32, 4096 };
            int budget = budgets[sched.Next(budgets.Length)];
            while (!job.Step(budget)) { }
        }
        catch (Exception e)
        {
            try { job?.Abandon(); } catch { }
            return $"J {i} t=({a.T.x},{a.T.y}) {Flags(a)} EXC {e.GetType().Name}: {e.Message}";
        }
        o.Jobs++;
        return Describe(job, a, i);
    }

    internal static string Flags(Ask a) => $"w{(a.WalkOnly ? 1 : 0)}x{(a.NoExplosive ? 1 : 0)}e{(a.AllowEdge ? 1 : 0)}g{a.Damage}";

    internal static TunnelPlan InnerPlan(AITunnel.PlanJob job) => (TunnelPlan)PlanField.GetValue(job);

    internal static string Describe(AITunnel.PlanJob job, Ask a, int i)
    {
        var sb = new StringBuilder();
        sb.Append($"J {i} t=({a.T.x},{a.T.y}) {Flags(a)} reason '{job.Reason}' red {AITunnel.LastToolShortRed} ");
        var plan = job.Result;
        Plan(sb, plan);
        sb.Append(" inner ");   // the job's own plan object, also when no way was found (its facts feed the reason and the log)
        plan = InnerPlan(job);
        Plan(sb, plan);
        object Get() => VisitedProp != null ? VisitedProp.GetValue(job) : VisitedField.GetValue(job);
        var visitedObj = Get();
        IEnumerable<int2> visited = (IEnumerable<int2>)visitedObj;
        // mergesearch-review 1: a HashSet (routekeep tests "is HashSet<int2>"), the same object on every read (no allocation per call)
        sb.Append($" vset {visitedObj is HashSet<int2>} vsame {ReferenceEquals(visitedObj, Get())}");
        var v = visited.ToList();
        sb.Append($" visited {v.Count} {Hash(v)}");
        return sb.ToString();
    }

    internal static void Plan(StringBuilder sb, TunnelPlan p)
    {
        if (p == null) { sb.Append("plan null"); return; }
        sb.Append("path[");
        foreach (var t in p.path) sb.Append(t.x).Append(',').Append(t.y).Append(' ');
        sb.Append("] walls[");
        foreach (var w in p.walls) sb.Append($"{w.p.x},{w.p.y}:{w.obj}:{w.hits} ");
        sb.Append("] breaks[");
        foreach (var b in p.breaks) sb.Append($"{b.Key.x},{b.Key.y}:{b.Value.kind}:{b.Value.e.Index} ");
        sb.Append($"] hits {p.totalHits} ts {p.toolShortSeen} tsRed {p.toolShortRed} tsEx {p.toolShortExample} dmg {p.damage}/{p.miningEffect} '{p.damageNote}'");
        sb.Append($" edgeRoute {p.edgeRoute} edgeClosed {p.edgeClosed} passes {p.passes} firstCapped {p.firstCapped} walk {p.walkOnly} noExp {p.noExplosive} shared {p.sharedSearch}");
        sb.Append($" risk '{p.RiskText(Server)}' sec {p.EstimatedSeconds:F4} blocks '{p.BlockSummary()}'");
    }

    static ulong Fnv(ulong h, string s) { foreach (char c in s) { h ^= c; h *= 1099511628211UL; } h ^= '\n'; h *= 1099511628211UL; return h; }
    internal static string Hash(IEnumerable<int2> tiles)
    {
        ulong h = 14695981039346656037UL;
        foreach (var t in tiles) { h ^= (uint)t.x; h *= 1099511628211UL; h ^= (uint)t.y; h *= 1099511628211UL; }
        return h.ToString("x16");
    }

    // ---- speed: representative maps, separate against merged (expansions and wall time)
    static int Bench()
    {
        if (MergeOffField == null) { Console.WriteLine("bench needs the new code"); return 1; }
        var cases = new (string name, Action<Random> build, Func<int2, List<Ask>> asks)[]
        {
            ("prep 120x120, 6 targets reachable", rr => Open(rr, 120, 0.12), st => Around(st, new[] { (20, 5), (-30, 12), (8, -40), (45, 40), (-50, -20), (3, 3) })),
            ("prep 120x120, 4 reachable + 2 unreachable", rr => { Open(rr, 120, 0.12); Box(new int2(60 + 40, 60 + 40), 3); Box(new int2(60 - 45, 60 - 40), 3); }, st => Around(st, new[] { (20, 5), (-30, 12), (8, -40), (45, 40), (40, 40), (-45, -40) })),
            ("FirstOfThree, 3 stands unreachable", rr => { Open(rr, 120, 0.12); Box(new int2(60 + 30, 60 + 30), 4); }, st => Around(st, new[] { (31, 30), (29, 30), (30, 31) })),
            ("prep 200x200, 10 mixed (2 walk-only)", rr => Open(rr, 200, 0.15), st => { var l = Around(st, new[] { (20, 5), (-30, 12), (8, -40), (45, 40), (-50, -20), (3, 3), (70, -60), (-80, 75), (10, 10), (-5, 30) }); l[8] = new Ask { T = l[8].T, WalkOnly = true, Damage = -1 }; l[9] = new Ask { T = l[9].T, WalkOnly = true, Damage = -1 }; return l; }),
        };
        foreach (var (name, build, mk) in cases)
        {
            double[] ms = new double[2]; long sep = 0, made = 0; string summary = "";
            for (int mode = 0; mode < 2; mode++)
            {
                var best = double.MaxValue;
                for (int rep = 0; rep < 5; rep++)
                {
                    var rr = new Random(7);
                    Sim.Map = new Dictionary<int2, SimCell>(); Sim.Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>();
                    Sim.Walls = new Dictionary<int, (bool, int, int, ObjectID)> { [1] = (true, 10, 0, ObjectID.DirtWall), [4] = (true, 80, 40, ObjectID.IronWall) };
                    Sim.Roots = new Dictionary<int, (bool, int, int, ObjectID)>();
                    Sim.EdgeActive = false; Sim.Effect = 0; Sim.ThrowAt = null; Sim.ViewRadius = 1e6f;
                    build(rr);
                    var st = new int2((int)Sim.Pos.x, (int)Sim.Pos.z);
                    MergeOffField.SetValue(null, mode == 0);
                    var batch = AITunnel.BeginBatch(Server, Player, Sim.Pos);
                    while (!batch.StepCapture(32)) { }
                    var sw = Stopwatch.StartNew();
                    foreach (var a in mk(st)) { var job = Begin(batch, a); job.RunUntilDone(); }
                    sw.Stop();
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
                    if (mode == 1)
                    {
                        summary = (string)MergeSummaryMethod.Invoke(batch, null);
                        sep = (long)typeof(AITunnel.PlanBatch).GetField("MergeSingleExpanded", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(batch);
                        made = sep - long.Parse(summary.Split(' ')[0].Split('/')[3]);
                    }
                }
                ms[mode] = best;
            }
            Console.WriteLine($"BENCH {name}: expansions separate {sep} merged {made} ({100.0 * (sep - made) / Math.Max(1, sep):F0}% fewer); time separate {ms[0]:F1} ms merged {ms[1]:F1} ms; merge={summary}");
        }
        return 0;
    }

    internal static void Open(Random r, int size, double pWall)
    {
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
            {
                double p = r.NextDouble();
                var c = Sim.Observe(new SimCell { Kind = p < pWall ? K.Wall : K.Open, Tileset = p < pWall * 0.3 ? 4 : 1, Mem = true, Map = AITravel.MapWalk });
                Sim.Map[new int2(x, y)] = c;
            }
        Sim.Pos = new float3(size / 2, 0, size / 2);
        var s = Sim.Map[new int2(size / 2, size / 2)]; s.Kind = K.Open; Sim.Map[new int2(size / 2, size / 2)] = s;
    }
    // a pocket closed by tool-short walls (IronWall, reduction 40 > damage 20): the tiles inside cannot be reached
    internal static void Box(int2 c, int half)
    {
        for (int x = -half; x <= half; x++)
            for (int y = -half; y <= half; y++)
            {
                var t = new int2(c.x + x, c.y + y);
                var cell = Sim.Map[t];
                bool rim = Math.Abs(x) == half || Math.Abs(y) == half;
                cell.Kind = rim ? K.Wall : K.Open; cell.Tileset = 4; Sim.Map[t] = cell;
            }
    }
    internal static List<Ask> Around(int2 st, (int dx, int dy)[] d) => d.Select(v => new Ask { T = new int2(st.x + v.dx, st.y + v.dy), Damage = -1 }).ToList();
}
