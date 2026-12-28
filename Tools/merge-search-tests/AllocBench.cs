// 할당줄이기 alloc1 (2026-11-24, impl-5.md): the decision preparation's path batch, measured in bytes allocated on this thread
// (GC.GetAllocatedBytesForCurrentThread: exact on .NET), and the pools' no-mix checks.
//   alloc [--n N]   the bench maps and N random scenarios: one batch each (capture, the plans, the validation, the release
//                   when the code has it), 6 times in a row; first and steady (median of runs 2-6) bytes. Run on the old
//                   commit and on the working tree (run.sh --compare-alloc <rev>) for the before / after table.
//   pool  [--n N]   pooled batches do not mix: two batches live at once (interleaved plans) = each alone on fresh tables;
//                   a released batch cannot be read; the pools stay bounded; a reused table starts empty.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Entities;
using Unity.Mathematics;
using Random = System.Random;

public static class AllocBench
{
    static readonly (string name, Action<Random> build, Func<int2, List<Program.Ask>> asks)[] Cases =
    {
        ("prep 120x120, 6 targets", rr => Program.Open(rr, 120, 0.12), st => Program.Around(st, new[] { (20, 5), (-30, 12), (8, -40), (45, 40), (-50, -20), (3, 3) })),
        ("prep 120x120, 4 + 2 unreachable", rr => { Program.Open(rr, 120, 0.12); Program.Box(new int2(100, 100), 3); Program.Box(new int2(15, 20), 3); }, st => Program.Around(st, new[] { (20, 5), (-30, 12), (8, -40), (45, 40), (40, 40), (-45, -40) })),
        ("prep 200x200, 10 mixed (2 walk-only)", rr => Program.Open(rr, 200, 0.15), st => { var l = Program.Around(st, new[] { (20, 5), (-30, 12), (8, -40), (45, 40), (-50, -20), (3, 3), (70, -60), (-80, 75), (10, 10), (-5, 30) }); l[8] = new Program.Ask { T = l[8].T, WalkOnly = true, Damage = -1 }; l[9] = new Program.Ask { T = l[9].T, WalkOnly = true, Damage = -1 }; return l; }),
    };

    internal static void ResetSim()
    {
        Sim.Map = new Dictionary<int2, SimCell>(); Sim.Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>();
        Sim.Walls = new Dictionary<int, (bool, int, int, ObjectID)> { [1] = (true, 10, 0, ObjectID.DirtWall), [4] = (true, 80, 40, ObjectID.IronWall) };
        Sim.Roots = new Dictionary<int, (bool, int, int, ObjectID)>();
        Sim.EdgeActive = false; Sim.Effect = 0; Sim.ThrowAt = null; Sim.ViewRadius = 1e6f;
    }

    // one preparation's batch: capture, the plans whole, the validation, the release (new code); its lines and tiles
    // the plans on the shared trees (StepSearches, BeginPlan) as a build with many routes does; walk-only / no-explosive asks single
    static bool Shared;
    static AITunnel.PlanJob Job(AITunnel.PlanBatch batch, Program.Ask a) =>
        Shared && !a.WalkOnly && !a.NoExplosive ? batch.BeginPlan(a.T, a.Damage, a.AllowEdge) : Program.Begin(batch, a);
    static void Trees(AITunnel.PlanBatch batch) { if (Shared) while (!batch.StepSearches(32)) { } }

    static long OneBatch(List<Program.Ask> asks, List<string> lines, out int tiles)
    {
        long b0 = GC.GetAllocatedBytesForCurrentThread();
        var batch = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
        while (!batch.StepCapture(32)) { }
        var jobs = new List<AITunnel.PlanJob>(asks.Count);
        Trees(batch);
        foreach (var a in asks) { var job = Job(batch, a); job.RunUntilDone(); jobs.Add(job); }
        batch.BeginValidation();
        while (!batch.StepValidation(32)) { }
        tiles = batch.CapturedTileCount;
        long b1 = GC.GetAllocatedBytesForCurrentThread();
        if (lines != null) { for (int i = 0; i < jobs.Count; i++) lines.Add(Program.Describe(jobs[i], asks[i], i)); lines.Add($"valid {batch.Changed} '{batch.Reason}' tiles {tiles}"); }
        long b2 = GC.GetAllocatedBytesForCurrentThread();
        Program.ReleaseBatch(batch);
        long b3 = GC.GetAllocatedBytesForCurrentThread();
        return (b1 - b0) + (b3 - b2);   // the lines (the test's own text) are left out
    }

    // alloc1 (HEAD 덧붙임): the tile fact store's share of a batch — the same tiles read into a fresh batch's facts (Fact: tileFacts,
    // readTiles, ReadFact) alone, against the whole batch; and the time of those reads and of the validation (on the stub world:
    // the reader here is a dictionary, so the game's reader cost comes from tileread.sh)
    static readonly FieldInfo ReadTilesField = typeof(AITunnel.PlanBatch).GetField("readTiles", BindingFlags.NonPublic | BindingFlags.Instance);
    public static int Facts()
    {
        Console.WriteLine($"FACTS code {(Program.ReleaseMethod != null ? "new" : "old")}");
        foreach (bool sh in new[] { false, true })
            foreach (var (name0, build, mk) in Cases)
            {
                Shared = sh;
                long allB = 0, factB = 0, valB = 0; double allMs = 0, factMs = 0, valMs = 0; int tiles = 0, reps = 0;
                for (int rep = 0; rep < 6; rep++)
                {
                    ResetSim(); build(new Random(7));
                    var asks = mk(new int2((int)Sim.Pos.x, (int)Sim.Pos.z));
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    long b0 = GC.GetAllocatedBytesForCurrentThread();
                    var batch = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
                    while (!batch.StepCapture(32)) { }
                    Trees(batch);
                    foreach (var a in asks) Job(batch, a).RunUntilDone();
                    var read = new List<int2>((List<int2>)ReadTilesField.GetValue(batch));
                    long bv = GC.GetAllocatedBytesForCurrentThread(); var sv = System.Diagnostics.Stopwatch.StartNew();
                    batch.BeginValidation(); while (!batch.StepValidation(32)) { }
                    sv.Stop(); long bv2 = GC.GetAllocatedBytesForCurrentThread();
                    Program.ReleaseBatch(batch);
                    long b1 = GC.GetAllocatedBytesForCurrentThread(); sw.Stop();
                    // the same tiles alone into a fresh batch's fact store
                    var fb = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
                    while (!fb.StepCapture(32)) { }
                    long f0 = GC.GetAllocatedBytesForCurrentThread(); var sf = System.Diagnostics.Stopwatch.StartNew();
                    foreach (var t in read) fb.Fact(t);
                    sf.Stop(); long f1 = GC.GetAllocatedBytesForCurrentThread();
                    Program.ReleaseBatch(fb);
                    if (rep == 0) continue;   // steady (the pools warm in the new code)
                    reps++; allB += b1 - b0 - (read.Count * 8L + 32); factB += f1 - f0; valB += bv2 - bv; allMs += sw.Elapsed.TotalMilliseconds; factMs += sf.Elapsed.TotalMilliseconds; valMs += sv.Elapsed.TotalMilliseconds; tiles = read.Count;
                }
                Console.WriteLine($"FACTS {name0} [{(sh ? "shared trees" : "merged single")}]: tiles {tiles}; batch {allB / reps} B, of it the fact store {factB / reps} B ({100.0 * factB / Math.Max(1, allB):F0}%), validation {valB / reps} B; time batch {allMs / reps:F2} ms, fact reads {factMs / reps:F2} ms ({100 * factMs / allMs:F0}%), validation {valMs / reps:F2} ms ({100 * valMs / allMs:F0}%)");
            }
        Shared = false;
        return 0;
    }

    public static int Run(int n, int seed)
    {
        bool pooled = Program.ReleaseMethod != null;
        Console.WriteLine($"ALLOC code {(pooled ? "new (pooled batches)" : "old")} — bytes per batch (capture + plans + validation{(pooled ? " + release" : "")})");
        var all = new List<(string name, long first, long steady, int tiles)>();
        var lines = new List<string>();   // every plan's line (path, walls, facts, visited) and validation: old = new (run.sh compares the digests)
        foreach (bool sh in new[] { false, true })
        foreach (var (name0, build, mk) in Cases)
        {
            Shared = sh; string name = name0 + (sh ? " [shared trees]" : " [merged single]");
            var bytes = new List<long>(); int tiles = 0;
            for (int rep = 0; rep < 6; rep++)
            {
                ResetSim(); build(new Random(7));
                var st = new int2((int)Sim.Pos.x, (int)Sim.Pos.z);
                var asks = mk(st);
                bytes.Add(OneBatch(asks, lines, out tiles));
            }
            all.Add((name, bytes[0], Median(bytes.Skip(1)), tiles));
        }
        Shared = false;
        // random scenarios (the check's maps), one after another as preparations follow each other
        var rs = new List<long>(); long rtiles = 0;
        for (int s = 4; s < 4 + n; s++)
        {
            var r = new Random(seed * 7919 + s);
            Program.BuildMap(r, s, out var asks, out _, out _);
            Sim.ThrowAt = null;
            rs.Add(OneBatch(asks, lines, out int t)); rtiles += t;
        }
        Type.GetType("BodyPlanBench")?.GetMethod("Run").Invoke(null, new object[] { lines });   // the walk's single searches over a whole window
        foreach (var x in all) Console.WriteLine($"ALLOC {x.name}: tiles {x.tiles} first {x.first} B, steady {x.steady} B");
        ulong h = 14695981039346656037UL; foreach (var l in lines) { foreach (char c in l) { h ^= c; h *= 1099511628211UL; } h ^= 10; h *= 1099511628211UL; }
        Console.WriteLine($"PLANS DIGEST {h:x16} lines {lines.Count}");
        Console.WriteLine($"ALLOC random {n} scenarios: mean {(long)rs.Average()} B (first {rs[0]}), median {Median(rs.Skip(1))} B, mean tiles {rtiles / Math.Max(1, n)}");
        return 0;
    }

    static long Median(IEnumerable<long> v) { var l = v.OrderBy(x => x).ToList(); return l.Count == 0 ? 0 : l[l.Count / 2]; }

    static int failures;
    static void Check(bool ok, string what) { if (ok) Console.WriteLine("  [OK] " + what); else { failures++; Console.WriteLine("  [FAIL] " + what); } }

    public static int PoolCheck(int seed, int n)
    {
        if (Program.ReleaseMethod == null) { Console.WriteLine("POOL CHECKS FAILED: this AITunnel has no PlanBatch.Release"); return 1; }
        var tsType = typeof(AITunnel.PlanBatch).GetNestedType("TileScratch", BindingFlags.NonPublic);
        var scratchField = typeof(AITunnel.PlanBatch).GetField("scratch", BindingFlags.NonPublic | BindingFlags.Instance);
        var clearTiles = tsType.GetMethod("ClearPool", BindingFlags.NonPublic | BindingFlags.Static);
        int Pooled() => (int)tsType.GetProperty("Pooled", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var es = typeof(AITunnelMerge.Expansion).GetNestedType("Scratch");
        int EPooled() => (int)es.GetProperty("Pooled").GetValue(null);
        int EMax = (int)es.GetField("PoolMax").GetValue(null);
        void ClearPools() { clearTiles.Invoke(null, null); es.GetMethod("ClearPool").Invoke(null, null); }
        string NoRed(string l) => System.Text.RegularExpressions.Regex.Replace(l, " red -?[0-9]+ ", " ");

        // P1: two live batches (two members' preparations at once), their plans interleaved step by step, on pooled tables
        // taken from earlier batches = each batch alone on fresh tables (pools cleared before each)
        int same = 0, total = 0;
        for (int s = 0; s < 2 * n; s++)
        {
            Shared = s >= n;
            ResetSim(); var rr = new Random(seed + s); Program.Open(rr, 90, 0.10 + 0.1 * rr.NextDouble());
            var c = new int2(45, 45);
            var p1 = new float3(c.x + 0.5f, 0, c.y + 0.5f); var p2 = new float3(c.x - 9.5f + rr.Next(5), 0, c.y + 7.5f);
            var asks1 = Enumerable.Range(0, 4).Select(k => new Program.Ask { T = new int2(5 + rr.Next(80), 5 + rr.Next(80)), Damage = -1, WalkOnly = k == 3 }).ToList();
            var asks2 = Enumerable.Range(0, 4).Select(k => new Program.Ask { T = new int2(5 + rr.Next(80), 5 + rr.Next(80)), Damage = -1, WalkOnly = k == 2 }).ToList();
            // alone, fresh
            ClearPools();
            var alone1 = Alone(p1, asks1); ClearPools();
            var alone2 = Alone(p2, asks2);
            // warm the pools with other batches (other start), then two at once
            for (int w = 0; w < 3; w++) { Sim.Pos = new float3(10.5f + w * 20, 0, 70.5f); var l = new List<string>(); OneBatch(asks1, l, out _); }
            var b1 = AITunnel.BeginBatch(Program.Server, Program.Player, p1); while (!b1.StepCapture(32)) { }
            var b2 = AITunnel.BeginBatch(Program.Server, Program.Player, p2); while (!b2.StepCapture(32)) { }
            if (ReferenceEquals(scratchField.GetValue(b1), scratchField.GetValue(b2))) { failures++; Console.WriteLine($"  [FAIL] scenario {s}: two live batches share one table"); }
            Trees(b1); Trees(b2);
            var j1 = asks1.Select(a => Job(b1, a)).ToList();
            var j2 = asks2.Select(a => Job(b2, a)).ToList();
            var rnd = new Random(s);
            var live = j1.Select(j => (j, 1)).Concat(j2.Select(j => (j, 2))).ToList();
            while (live.Count > 0) { int k = rnd.Next(live.Count); if (live[k].j.Step(1 + rnd.Next(40))) live.RemoveAt(k); }
            b1.BeginValidation(); while (!b1.StepValidation(32)) { }
            b2.BeginValidation(); while (!b2.StepValidation(32)) { }
            var got1 = j1.Select((j, i) => Program.Describe(j, asks1[i], i)).Append($"valid {b1.Changed} '{b1.Reason}' tiles {b1.CapturedTileCount}").ToList();
            var got2 = j2.Select((j, i) => Program.Describe(j, asks2[i], i)).Append($"valid {b2.Changed} '{b2.Reason}' tiles {b2.CapturedTileCount}").ToList();
            Program.ReleaseBatch(b1); Program.ReleaseBatch(b2);
            total++;
            if (got1.Select(NoRed).SequenceEqual(alone1.Select(NoRed)) && got2.Select(NoRed).SequenceEqual(alone2.Select(NoRed))) same++;
            else if (failures++ < 5)
            {
                Console.WriteLine($"  [FAIL] scenario {s}: interleaved pooled batches differ from alone");
                for (int i = 0; i < got1.Count; i++) if (got1[i] != alone1[i]) { Console.WriteLine("    1 alone: " + alone1[i]); Console.WriteLine("    1 mixed: " + got1[i]); break; }
                for (int i = 0; i < got2.Count; i++) if (got2[i] != alone2[i]) { Console.WriteLine("    2 alone: " + alone2[i]); Console.WriteLine("    2 mixed: " + got2[i]); break; }
            }
        }
        Shared = false;
        Check(same == total, $"P1 (merged single searches, then the shared trees) two live pooled batches, plans interleaved, after other batches used the pools = each alone on fresh tables ({same}/{total} scenarios, 8 plans each)");

        // P2: a released batch cannot be read; its counts stay; its expansions are released
        {
            ResetSim(); Program.Open(new Random(3), 60, 0.1); var st = new int2(30, 30);
            var b = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos); while (!b.StepCapture(32)) { }
            var job = Program.Begin(b, new Program.Ask { T = new int2(st.x + 12, st.y - 9), Damage = -1 }); job.RunUntilDone();
            int tiles = b.CapturedTileCount; string merge = b.MergeSummary();
            Program.ReleaseBatch(b);
            bool countsKept = b.CapturedTileCount == tiles && tiles > 0 && b.MergeSummary() == merge;
            bool threw = false;
            try { b.BeginSinglePlan(new int2(st.x + 3, st.y)).RunUntilDone(); } catch (Exception) { threw = true; }
            Check(threw, "P2a a plan on a released batch throws (its tables are gone; nothing reads another batch's tiles)");
            Check(countsKept, $"P2b the PREP counts stay after the release (tiles {tiles}, merge {merge})");
            Program.ReleaseBatch(b);
            Check(true, "P2c a second release does nothing (no exception)");
        }

        // P3: bounded pools; a reused table starts empty
        {
            ClearPools();
            var batches = new List<AITunnel.PlanBatch>();
            ResetSim(); Program.Open(new Random(4), 60, 0.1);
            for (int i = 0; i < 12; i++) { var b = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos); while (!b.StepCapture(32)) { } Program.Begin(b, new Program.Ask { T = new int2(40, 20 + i), Damage = -1 }).RunUntilDone(); batches.Add(b); }
            foreach (var b in batches) Program.ReleaseBatch(b);
            int tp = Pooled(), ep = EPooled();
            Check(tp <= 4 && ep <= EMax && tp > 0 && ep > 0, $"P3a after 12 live batches released the pools hold at most 4 tile tables ({tp}) and {EMax} expansion parts ({ep})");
            var nb = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
            Check(nb.CapturedTileCount == 0 && Pooled() == tp - 1, "P3b a batch taking a used table starts with no tile in it");
            Program.ReleaseBatch(nb);
        }
        Console.WriteLine(failures == 0 ? "POOL CHECKS OK" : $"POOL CHECKS FAILED ({failures})");
        return failures;
    }

    static List<string> Alone(float3 pos, List<Program.Ask> asks)
    {
        Sim.Pos = pos; var l = new List<string>(); OneBatch(asks, l, out _); return l;
    }
}
