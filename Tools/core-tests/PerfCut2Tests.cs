using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// 모드성능 2차 R0·R1·R2 (work/2026-11/2026-11-23-모드성능-설계/design-2.md, impl-4.md): the same results with less work.
//   GR*: AIGatheringRules.Components (R1 P1) against the pairwise scan it replaced (copied below as it was at 254a5837).
// The other parts of the stage are added below as their commits come (R0 lines, R1 scans / report / home map blocks, R2 steps).
public static partial class PerfCut2Tests
{
    static string Src(string f) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        Lines();
        Components();
        HomeBlocks();
        Report();
        BrkScene.ScanTests.Run();   // BV*: the breakables / food scans as they are against 254a5837 (BrkScene.cs, srccut)
    }

    // ---------------------------------------------------------------- R1 T1: the report reads the view and the bag once
    static void Report()
    {
        string obs = Src("AIObservation.cs"), rep = Src("AIReportGather.cs") + Src("AIPlanReport.cs"), kn = Src("AIKnowledge.cs"), cr = Src("AICraft.cs");
        // RP1: WithoutTiles copies every field of the class but the tile ones (what Take(…, false) leaves empty) — read from the
        // class itself, so a field added later and not copied fails here
        string cls = obs.Substring(obs.IndexOf("public class AIObservation"));
        string head = cls.Substring(0, cls.IndexOf("public AIObservation WithoutTiles()"));
        var fields = new List<string>();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(head, @"(?m)^    public (?:readonly )?(?!static)[\w<>(), .\[\]]+? ((?:\w+, )*\w+)(?: = [^;]+)?;"))
            foreach (var f in m.Groups[1].Value.Split(',')) fields.Add(f.Trim());
        string[] tiles = { "walls", "walkable", "ores", "wallTiles", "rootTiles", "naturalFloorTiles", "grid", "gridLayers" };
        string body = cls.Substring(cls.IndexOf("public AIObservation WithoutTiles()")); body = body.Substring(0, body.IndexOf("return o;"));
        var notCopied = fields.Where(f => !tiles.Contains(f) && !body.Contains(f + " = " + f) && !body.Contains("o." + f + ".AddRange(" + f + ")")).ToList();
        var tileCopied = tiles.Where(t => body.Contains(t)).ToList();
        Program.Check(fields.Count >= 17 && notCopied.Count == 0 && tileCopied.Count == 0 && obs.Contains("if (withTiles)\n        {"),
            $"RP1. AIObservation.WithoutTiles = Take(…, false): every one of its {fields.Count} fields but the tile ones copied (not copied: {string.Join(",", notCopied)}; tile ones copied: {string.Join(",", tileCopied)}), the tile parts only under withTiles in Take");
        // RP2: the report takes the view once (with the tiles) and the bag once, and hands both to KnownItems and every recipe row;
        // KnownItems / Materials read them themselves when not given (their other callers, as before) and only read the bag counts
        string mat = cr.Substring(cr.IndexOf("public static List<(ObjectID id, int need, int have)> Materials(World server, Entity player, ObjectID item, int count, Dictionary<ObjectID, int> inv)"));
        mat = mat.Substring(0, mat.IndexOf("\n    }\n"));
        Program.Check(rep.Contains("F.OTiles = AIObservation.Take(server, player, true);\n        F.O = F.OTiles.WithoutTiles();") && !rep.Contains("AIObservation.Take(server, player, false)")
            && rep.Contains("AIKnowledge.KnownItems(server, player, F.OTiles, F.InvAll)") && rep.Contains("AICraft.CaptureButtonCostContext(server, player)") && rep.Contains("AICraft.TryUnitButtonCosts(")
            && kn.Contains("public static List<ObjectID> KnownItems(World world, Entity player) => KnownItems(world, player, null, null);") && kn.Contains("var observation = withTiles ?? AIObservation.Take(world, player, true);")
            && kn.Contains("AICraft.AddMaterialIds(item, known)") && cr.Contains("public static void AddMaterialIds(ObjectID item, HashSet<ObjectID> into)") && cr.Contains("=> Materials(server, player, item, count, null);")
            && mat.Contains("if (inv == null) inv = AIBody.InventoryCounts(server, player);") && mat.Contains("inv.TryGetValue(r.objectID, out int have);") && !System.Text.RegularExpressions.Regex.IsMatch(mat, @"inv\[|inv\.(Add|Remove|Clear)"),
            "RP2. the report reads the view (with tiles) and the bag once for KnownItems and the can_do rows; KnownItems / Materials read them when not given; Materials only reads the bag counts (no write to the shared one)");
    }

    // ---------------------------------------------------------------- R1 (design-2.md R4-2): the home map blocks reused
    // a map's every answer over a box: distance, next direction, the cost kept, and its counters
    static string MapShape(AIHomeMap m, int r)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(m.Tiles).Append('/').Append(m.Pops).Append('/').Append(m.CostReads).Append('/').Append(m.Capped).Append('/').Append(m.Blocks).Append(':');
        for (int x = -r; x <= r; x++) for (int y = -r; y <= r; y++) sb.Append(m.DistAt(x, y)).Append(',').Append(m.NextDir(x, y)).Append(';');
        var way = new List<(int x, int y)>();
        foreach (var s in new[] { (r - 3, r - 5), (-r + 4, 2), (7, -r + 6) }) { var a = m.Leg(s, 40, way, out int total, out bool reached); sb.Append(a).Append(total).Append(reached).Append(way.Count); }
        return sb.ToString();
    }
    static void HomeBlocks()
    {
        int R = 90;
        var rnd = new Random(11);
        var cost = new Dictionary<(int, int), int>();
        int Cost(int x, int y)
        {
            if (Math.Abs(x) > R || Math.Abs(y) > R) return -1;
            if (!cost.TryGetValue((x, y), out int c)) { int v = rnd.Next(100); c = v < 22 ? -1 : v < 26 ? 2 : 1; if (x == 0 && y == 0) c = 1; cost[(x, y)] = c; }
            return c;
        }
        void Run(AIHomeMap m) { while (!m.Step(64)) { } }
        // HM8a: a map on reused blocks (a different map's, released) = a map on new blocks, before and after repairs
        var fresh = new AIHomeMap(Cost); fresh.Begin((0, 0)); Run(fresh);
        var pool = new AIHomeMap.BlockPool();
        var other = new AIHomeMap((x, y) => Math.Abs(x) > 60 || Math.Abs(y) > 60 ? -1 : 3, AIHomeMap.DefaultMaxTiles, pool); other.Begin((20, -30)); Run(other);
        int otherBlocks = other.Blocks;
        other.Release();
        bool released = other.Blocks == 0 && !other.HasSource && pool.Kept == otherBlocks;
        var reused = new AIHomeMap(Cost, AIHomeMap.DefaultMaxTiles, pool); reused.Begin((0, 0)); Run(reused);
        bool same = MapShape(fresh, R + 2) == MapShape(reused, R + 2);
        // the same cost changes told to both (a wall dug open, a door, a tile closed), repaired in steps
        foreach (var (x, y, c) in new[] { (5, 5, 1), (-12, 30, -1), (40, -41, 2), (3, 0, -1), (-60, -60, 1) })
        {
            cost[(x, y)] = c; fresh.TileChanged(x, y); reused.TileChanged(x, y);
        }
        Run(fresh); Run(reused);
        bool sameAfter = MapShape(fresh, R + 2) == MapShape(reused, R + 2);
        Program.Check(released && same && sameAfter && pool.Reused > 0,
            $"HM8a. a home map built on the blocks of another, released map (pool reused {pool.Reused} of {pool.Taken}) answers every tile, next direction and leg as one built on new blocks, before and after five repairs; a released map answers nothing");
        // HM8b: the slots — a refresh (built beside, swapped in) gives the old map's blocks back and the new one takes them; the swapped
        // map = a fresh build; the pool keeps at most its cap
        var slots = new AIHomeSlots(Cost);
        slots.SetFar((0, 0), "first"); while (!slots.Step(64)) { }
        int built = slots.Far.Map.Blocks;
        slots.Rebuild("refresh"); while (!slots.Step(64)) { }
        int afterFirst = slots.Pool.Kept;   // the first refresh took new blocks (the pool was empty), then got the old map's back
        slots.Rebuild("refresh"); while (!slots.Step(64)) { }
        var check = new AIHomeMap(Cost); check.Begin((0, 0)); Run(check);
        bool slotSame = MapShape(slots.Far.Map, R + 2) == MapShape(check, R + 2);
        var small = new AIHomeMap.BlockPool(3); var m3 = new AIHomeMap(Cost, AIHomeMap.DefaultMaxTiles, small); m3.Begin((0, 0)); Run(m3); m3.Release();
        Program.Check(afterFirst == built && slots.Pool.Reused >= built && slotSame && slots.Swaps == 2 && small.Kept == 3,
            $"HM8b. slots: a refresh gives the swapped-out map's {built} blocks back (kept {afterFirst}), the next refresh reuses them ({slots.Pool.Reused}), the swapped map = a fresh build; a pool keeps at most its cap (3)");
    }

    // ---------------------------------------------------------------- R0: the step bands, the sections and GC windows
    static void Lines()
    {
        // R0a: the step size bands (≤1, 1-2.5, 2.5-5, 5-15, >15; an edge value falls in the lower band), the phases of the big ones
        {
            var b = new AIStepBands();
            bool edges = AIStepBands.BandOf(1.0) == 0 && AIStepBands.BandOf(1.01) == 1 && AIStepBands.BandOf(2.5) == 1 && AIStepBands.BandOf(5.0) == 2 && AIStepBands.BandOf(15.0) == 3 && AIStepBands.BandOf(15.1) == 4;
            for (int i = 0; i < 90; i++) b.Add("cands:walls", 0.3);
            b.Add("start:take", 1.5); b.Add("cands:walls", 3.0); b.Add("cands:walls", 4.0); b.Add("start:take", 2.6);
            b.Add("cands:digore>cands:breakables", 8.0); b.Add("cands:breakables>cands:memores", 31.0);
            for (int i = 0; i < 7; i++) b.Add("p" + i, 6.0);
            string t = b.TailAndReset();
            string again = b.TailAndReset();
            Program.Check(edges && t.StartsWith(" steps=90/1/3/8/1 stepP50=0.30ms stepP95=6.00ms stepMax=31.0ms")
                && t.Contains(" step2.5-5=[cands:walls x2 7.0ms, start:take x1 2.6ms]") && t.Contains(" step5-15=[cands:digore>cands:breakables x1 8.0ms, p0 x1 6.0ms, p1 x1 6.0ms, p2 x1 6.0ms, p3 x1 6.0ms, +3]")
                && t.Contains(" step>15=[cands:breakables>cands:memores x1 31.0ms]") && again == " steps=0/0/0/0/0 stepP50=0.00ms stepP95=0.00ms stepMax=0.0ms step2.5-5=[] step5-15=[] step>15=[]",
                $"R0a. BUDGET step bands: edges in the lower band, counts 90/1/3/8/1, p50/p95/max, the top 5 phases of each band above 2.5 ms (by count, then ms; +3 more), reset after the line: {t}");
        }
        // R0b: the sections' window — the frames' ms and bytes add up, the frame max is the largest frame's, sorted by ms / by bytes
        {
            var w = new AISectionWindow(4);
            string[] names = { "brain", "prep", "cand.mem.veins", "idle" }; bool[] top = { true, false, false, false };
            w.AddFrame(4, new[] { 10.0, 8.0, 5.0, 0 }, new[] { 1, 1, 2, 0 }, new long[] { 3000000, 2000000, 1500000, 0 });
            w.AddFrame(4, new[] { 30.0, 25.0, 20.0, 0 }, new[] { 1, 3, 1, 0 }, new long[] { -1, 1048576, 10485760, 0 });   // (a not-countable -1 adds nothing)
            string line = w.LineAndReset(30, 4, names, top, "heap");
            string off = w.LineAndReset(30, 4, names, top, null);
            w.AddFrame(4, new[] { 9.0, 8.0, 1.0, 0 }, new[] { 1, 2, 3, 0 }, new long[] { 3145728, 2097152, 1048576, 0 }, new long[] { 1048576, 1048576, 1048576, 0 }, new[] { 1, 2, 2, 0 });
            w.AddFrame(4, new[] { 0, 0, 0, 1.0 }, new[] { 0, 0, 0, 7 }, new long[4], new long[4], new[] { 0, 0, 0, 2 });   // asked for, nothing seen: its calls still show
            string alloc = w.AllocLine(30, 4, names, "heap");
            w.LineAndReset(30, 4, names, top, "heap");
            string allocAgain = w.AllocLine(30, 4, names, "heap");
            Program.Check(alloc == "ALLOC 30s: mod=3.00MB | self/all: brain 1.00/3.00(n 1), cand.mem.veins 1.00/1.00(n 2), prep 1.00/2.00(n 2), idle 0.00/0.00(n 2) (heap)" && allocAgain == "ALLOC 30s: mod=0.00MB | self/all: - (heap)",
                $"R0b2. ALLOC line: mod = the own bytes' sum, each section's own bytes / with its nested sections, cleared with SECTIONS: {alloc} / {allocAgain}");
            Program.Check(line == "SECTIONS 30s: mod=40.0ms | ms: brain 40.0(n 2, frame max 30.0), prep 33.0(n 4, frame max 25.0), cand.mem.veins 25.0(n 3, frame max 20.0) | alloc: cand.mem.veins 11.43MB, prep 2.91MB, brain 2.86MB (heap)"
                && off == "SECTIONS 30s: mod=0.0ms | ms: - | alloc: off",
                $"R0b. SECTIONS line: ms and calls summed over the frames, the largest frame, mod = the top sections, bytes in MB by section with the counter's name; empty and off: {line}");
        }
        // R0c: the GC window — collections, the frames that saw one, the gaps, allocation per second, the used heap
        {
            var g = new AIGcWindow();
            g.Frame(1.0, 16.7, 0, 1048576); g.Frame(2.0, 52.0, 1, -1); g.Frame(8.0, 56.0, 1, 2097152); g.Frame(11.0, 50.0, 2, 1048576);
            string line = g.LineAndReset(30, "recorder", 1135L << 20);
            string empty = g.LineAndReset(30, null, -1);
            Program.Check(line == "GCSTAT 30s: n=4 frames=3 gcFrameMs=52.0/56.0 gapS=3.0/3.0 allocMB/s=0.13(recorder) usedMB=1135" && empty == "GCSTAT 30s: n=0 frames=0 gcFrameMs=0.0/0.0 gapS=0.0/0.0 allocMB/s=-(off) usedMB=?",
                $"R0c. GCSTAT line: 4 collections in 3 frames (52 / 56 / 50 ms), gaps 6 and 3 s, 4 MB over 30 s, used 1135 MB; an empty window: {line}");
        }
        // R0d: the allocation counter — the main thread's own when it moved by what was allocated (Unity's 32-bit Mono), else the heap's
        // used size when reading it is cheap (the 64-bit embedded Mono: 6 ns, the thread counter read 0), else off (impl-4.md R0)
        Program.Check(AIAllocMeter.Pick(65536, 4000, 65536) == "thread" && AIAllocMeter.Pick(0, 6, 65536) == "heap" && AIAllocMeter.Pick(-1, 6, 65536) == "heap" && AIAllocMeter.Pick(0, 4000, 65536) == null
            && AIAllocMeter.Delta(100, 600, 3, 3) == 500 && AIAllocMeter.Delta(100, 600, 3, 4) == -1 && AIAllocMeter.Delta(600, 100, 3, 3) == -1,
            "R0d. the counter picked: thread when it moved ≥ half the probe, heap when a read costs ≤ 500 ns, else off; a stretch with a collection or a drop is not counted");
        // R0g: the frame pacing tail (the user: a stutter is a frame time that jumps, not a low average) — p50 / p95 / p99, the rise over
        // the frame before (p99, > 8 ms, > 16 ms), frames over the fixed caps 16.7 / 22.2 / 33.3 ms; the same ms counts at 120 Hz and 60 Hz
        {
            var w = new AIBudgetWindow();
            double T = 1000.0 / 120;
            for (int i = 0; i < 96; i++) w.EndFrame(8.33, T, 1.25, 0.83);
            w.EndFrame(20.0, T, 1.25, 0.83);   // +11.7: over 16.7, a jump > 8
            w.EndFrame(8.33, T, 1.25, 0.83);
            w.EndFrame(40.0, T, 1.25, 0.83);   // +31.7: over every cap, a jump > 16
            w.EndFrame(0, T, 1.25, 0.83);      // not a frame: the chain breaks
            w.EndFrame(25.0, T, 1.25, 0.83);   // over 16.7 and 22.2, no jump (no frame before it)
            string t120 = w.PacingTailAndReset();
            var w60 = new AIBudgetWindow();
            for (int i = 0; i < 100; i++) w60.EndFrame(16.67, 1000.0 / 60, 2.5, 1.67);   // a steady 60 Hz run: no frame over the 60 fps cap
            w60.EndFrame(33.4, 1000.0 / 60, 2.5, 1.67);
            string t60 = w60.PacingTailAndReset();
            Program.Check(t120 == " frameP50=8.33ms frameP95=8.33ms frameP99=25.00ms jumpP99=31.67ms jump8=2 jump16=1 over16.7=3 over22.2=2 over33.3=1"
                && t60 == " frameP50=16.67ms frameP95=16.67ms frameP99=16.67ms jumpP99=0.00ms jump8=1 jump16=1 over16.7=1 over22.2=1 over33.3=0",
                $"R0g. BUDGET frame pacing: frame p50/p95/p99, the rise over the frame before (p99, >8, >16 ms; a non-frame breaks it), frames over 16.7 / 22.2 / 33.3 ms (a steady 60 Hz is not over the 60 fps cap): {t120} / {t60}");
        }
        // R0e: the wiring — every preparation step goes to the bands, the 30 s lines are written after BUDGET, the sections count bytes
        {
            string prep = Src("AIBrain.Preparation.cs"), agents = Src("AIAgents.cs"), prof = Src("AIFrameProf.cs");
            Program.Check(prep.Contains("job.PhaseMs.TryGetValue(phase, out double sum); job.PhaseMs[phase] = sum + ms;\n        string tag = gcHit ? phase + \"(gc)\" : phase;\n        AIFrameProf.Steps.Add(tag, ms);")
                && agents.Contains("AIFrameProf.Budget.LineAndReset(secs) + AIFrameProf.Budget.PacingTailAndReset() + AIFrameProf.Steps.TailAndReset()") && agents.Contains("AIFrameProf.GcLineAndReset(secs)") && agents.Contains("AIFrameProf.SectionsLineAndReset(secs)")
                && agents.Contains("\"GC Allocated In Frame\"") && agents.Contains("GCSTAT start: incremental=")
                && prof.Contains("if (a != null) { long d = AIAllocMeter.Delta(_a0, a(), _g0, GC.CollectionCount(0)); if (d > 0) { f.bytes[_i] += d; f.self[_i] += Math.Max(0, d - _nestedBytes); _nestedBytes = d; } f.an[_i]++; _nestedBytes += _outerNested; }") && prof.Contains("Sections.AddFrame(_count, f.ms, f.n, f.bytes, f.self, f.an);") && Src("AIPlayerSpikeMod.cs").Contains("using (new AIFrameProf.Scope(pid))\n                try\n                {\n                    Tick(hosted, server);") && agents.Contains("AIFrameProf.AllocLine(secs)") && agents.IndexOf("AIFrameProf.AllocLine(secs)") < agents.IndexOf("AIFrameProf.SectionsLineAndReset(secs)"),
                "R0e. wiring: StepTimed feeds the bands, AIPerf writes BUDGET + bands, GCSTAT (start line once, the frame allocation recorder when valid) and SECTIONS; a section's bytes are counted at its end");
        }
        // R0f: the sub-sections (design-2.md R0): the breakables scan, the remembered ores' list and veins, the assembly, compose / filter /
        // finish, the goal check after the build, the input, the combat parts, the home map worker's parts, the body job's one-frame max
        {
            string g = Src("AIBrain.Candidates.Gather.cs"), c = Src("AIBrain.Candidates.cs"), l = Src("AIBrain.Loop.cs"), cb = Src("AIBrain.Candidates.Combat.cs"), h = Src("AIHomePath.cs"), bp = Src("AIBodyPlans.cs"), cm = Src("AICombat.cs"), ga = Src("AIGathering.cs");
            string[] want = { "cand.brk.scan", "cand.mem.list", "cand.mem.veins" }, wantC = { "cand.asm.select", "cand.asm.mark", "cand.asm.finish", "cand.asm.life" },
                wantL = { "cand.compose\"", "cand.compose.travel", "cand.compose.exped", "cand.compose.inv", "cand.filter", "cand.finish", "goals.after" };
            bool all = want.All(x => g.Contains("AIFrameProf.S(\"" + x)) && wantC.All(x => c.Contains("AIFrameProf.S(\"" + x)) && wantL.All(x => l.Contains("AIFrameProf.S(\"" + x))
                && cb.Contains("AIFrameProf.S(\"cand.combat.threat\")") && cb.Contains("AIFrameProf.S(\"cand.combat.retreat\")") && cm.Contains("AIFrameProf.S(\"keepaway.pick\")") && ga.Contains("AIFrameProf.S(\"cand.compose.gather\")")
                && h.Contains("AIFrameProf.S(\"home.sync\")") && h.Contains("AIFrameProf.S(\"home.origin\")") && h.Contains("AIFrameProf.S(\"home.step\")") && bp.Contains("oneMax={_oneMax:F2}");
            Program.Check(all, "R0f. sub-sections in place: cand.brk.scan, cand.mem.list / veins, cand.asm.*, cand.compose.*, cand.filter, cand.finish, goals.after, input.build, cand.combat.threat / retreat, keepaway.pick, home.sync / origin / step, PATH body oneMax=");
        }
    }

    // ---------------------------------------------------------------- R1 P1: the vein grouping
    // AIGatheringRules.Components as it was at 254a5837 (every pair, the family read twice per pair)
    static List<List<T>> OldComponents<T>(IList<T> candidates, Func<T, string> family, Func<T, int> x, Func<T, int> y)
    {
        var result = new List<List<T>>();
        var seen = new bool[candidates.Count];
        for (int i = 0; i < candidates.Count; i++)
        {
            if (seen[i]) continue;
            var cluster = new List<T>(); var pending = new Queue<int>();
            pending.Enqueue(i); seen[i] = true;
            while (pending.Count > 0)
            {
                int at = pending.Dequeue(); var a = candidates[at]; cluster.Add(a);
                for (int j = 0; j < candidates.Count; j++)
                {
                    if (seen[j] || family(a) != family(candidates[j])) continue;
                    long dx = (long)x(a) - x(candidates[j]), dy = (long)y(a) - y(candidates[j]);
                    if (Math.Abs(dx) > 1 || Math.Abs(dy) > 1) continue;
                    seen[j] = true; pending.Enqueue(j);
                }
            }
            result.Add(cluster);
        }
        return result;
    }

    static string Shape(List<List<int>> g) => string.Join(" | ", g.Select(c => string.Join(",", c)));

    static void Components()
    {
        // GR1: random sets (duplicates in a cell, diagonal touches, mixed and null families, the int edges), every group, member
        // and member order the same as the pairwise scan
        var rnd = new Random(20261124);
        string[] fams = { "CopperOre", "TinOre", "IronOre", null, "" };
        int cases = 0, diff = 0, groups = 0, multi = 0; string firstDiff = null;
        for (int r = 0; r < 3000; r++)
        {
            int n = rnd.Next(0, r % 10 == 0 ? 400 : 60);
            int span = 1 + rnd.Next(r % 3 == 0 ? 4 : 24);
            int fk = 1 + rnd.Next(fams.Length);
            bool edge = r % 17 == 0;
            var xs = new int[n]; var ys = new int[n]; var fs = new string[n];
            for (int i = 0; i < n; i++)
            {
                xs[i] = edge ? (rnd.Next(2) == 0 ? int.MaxValue - rnd.Next(3) : int.MinValue + rnd.Next(3)) : rnd.Next(-span, span);
                ys[i] = edge ? (rnd.Next(2) == 0 ? int.MaxValue - rnd.Next(3) : int.MinValue + rnd.Next(3)) : rnd.Next(-span, span);
                fs[i] = fams[rnd.Next(fk)];
            }
            var idx = Enumerable.Range(0, n).ToList();
            var a = OldComponents(idx, i => fs[i], i => xs[i], i => ys[i]);
            var b = AIGatheringRules.Components(idx, i => fs[i], i => xs[i], i => ys[i]);
            cases++; groups += b.Count; multi += b.Count(c => c.Count > 1);
            var ids = AIGatheringRules.ComponentIds(idx, i => Array.IndexOf(fams, fs[i]), i => xs[i], i => ys[i]);
            if (ids.Length != n || a.Where((c, gi) => c.Any(i => ids[i] != gi)).Any()) { diff++; if (firstDiff == null) firstDiff = $"case {r}: the ids {string.Join(",", ids)} / {Shape(a)}"; }
            string sa = Shape(a), sb = Shape(b);
            if (sa != sb) { diff++; if (firstDiff == null) firstDiff = $"case {r}: old {sa} / new {sb}"; }
        }
        Program.Check(diff == 0 && multi > 1000,
            $"GR1. Components = the pairwise scan of 254a5837 on {cases} random sets ({groups} groups, {multi} with more than one member; duplicates, diagonals, five families with null and \"\", int edges): same groups, members and member order{(firstDiff == null ? "" : " — first difference " + firstDiff)}");

        // GR2: the family is read once per candidate (the old scan: twice per pair left unseen — the enum ToString of every
        // remembered ore pair). Fails on the old scan.
        {
            var rnd2 = new Random(7);
            int n = 205;
            var xs = new int[n]; var ys = new int[n]; var fs = new string[n];
            for (int i = 0; i < n; i++) { int vein = i / 6; xs[i] = vein * 7 % 120 + i % 3; ys[i] = vein * 11 % 90 + i % 2; fs[i] = fams[vein % 3]; }
            var idx = Enumerable.Range(0, n).ToList();
            int calls = 0, oldCalls = 0;
            var b = AIGatheringRules.Components(idx, i => { calls++; return fs[i]; }, i => xs[i], i => ys[i]);
            var a = OldComponents(idx, i => { oldCalls++; return fs[i]; }, i => xs[i], i => ys[i]);
            Program.Check(calls == n && oldCalls > 20 * n && Shape(a) == Shape(b),
                $"GR2. {n} remembered ores in veins of 6: the family read {calls} times (once each; the old scan {oldCalls}), the same {b.Count} veins");
        }

        // GR4: the veins by their numbers cost the answer's array and the callbacks, not the lists
        {
            int n = 538; var xs = new int[n]; var ys = new int[n]; for (int i = 0; i < n; i++) { xs[i] = i % 40 * 2; ys[i] = i / 40; }
            var idx = Enumerable.Range(0, n).ToList(); for (int k = 0; k < 3; k++) AIGatheringRules.ComponentIds(idx, i => i % 5, i => xs[i], i => ys[i]);
            long b0 = GC.GetAllocatedBytesForCurrentThread(); AIGatheringRules.ComponentIds(idx, i => i % 5, i => xs[i], i => ys[i]); long ids = GC.GetAllocatedBytesForCurrentThread() - b0;
            b0 = GC.GetAllocatedBytesForCurrentThread(); AIGatheringRules.Components(idx, i => fams[i % 3], i => xs[i], i => ys[i]); long lists = GC.GetAllocatedBytesForCurrentThread() - b0;
            Program.Check(ids < 4 * n + 1024 && ids * 4 < lists, $"GR4. {n} ores: {ids} bytes for the vein numbers ({lists} for the lists)");
        }

        // GR3: the three callers use it as before (the vein index of a tile, the gather groups re-sorted by distance)
        {
            string gather = Src("AIBrain.Candidates.Gather.cs"), ways = Src("AIBrain.GatherWays.cs"), groupsSrc = Src("AIGathering.cs");
            Program.Check(gather.Contains("AIGatheringRules.ComponentIds(ores, v => (int)v.o.ore, v => v.p.x, v => v.p.y)")
                && ways.Contains("AIGatheringRules.ComponentIds(ores, v => (int)v.o.ore, v => v.p.x, v => v.p.y)")
                && groupsSrc.Contains("AIGatheringRules.Components(targets, t => t.Family, t => t.Tile.x, t => t.Tile.y)"),
                "GR3. the callers (remembered ore veins, gather ways, gather groups) use it (the veins by their numbers)");
        }
    }
}
