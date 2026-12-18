// Repeated standalone chest-route misses, with and without the material calculation's live expansion.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Mathematics;
using static Program;
using Batch = AITunnel.PlanBatch;
using Job = AITunnel.PlanJob;
using Owner = AITunnel.MaterialPlans;
using Tiles = AITunnel.PlanBatch.TileScratch;
using Expansion = AITunnelMerge.Expansion.Scratch;

public static class MaterialPlanCheck
{
    static int compared;
    static int2 East(int x) => new int2(x, 0);

    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static void CaptureObjects()
    {
        AIObjects.FrameBreakables = new Dictionary<int2, AIObjects.Breakable>();
        AIObjects.FrameBlocked = AIObjects.BlockedInViewAt(Server, Player, Sim.Pos, AIObjects.FrameBreakables);
        AIObjects.FrameOccupied = null;
    }

    static void ResetObservation()
    {
        Sim.Reads.Clear(); Sim.PlaceLog.Clear();
        AITunnel.LastToolShortRed = 77;
        AITunnel.LastBlockKind = AITunnelSearch.PlanBlockKind.Other;
        AITunnel.LastUnseenBlocked = true;
    }

    // Program.Describe includes both plans, the path, walls, breaks, risk, reason and visited digest.
    static string Observe(Job job, int2 target)
    {
        var line = Describe(job, new Ask { T = target, Damage = -1 }, 0);
        return $"{line} cost {job.PathCost} capped {job.AllCapped} block {job.BlockKind} unseen {job.UnseenBlocked} " +
            $"last {AITunnel.LastBlockKind}/{AITunnel.LastUnseenBlocked} log {string.Join("|", Sim.PlaceLog)}";
    }

    static string Leg(TunnelPlan p) =>
        $"partial {p.partial} gateFront {p.gateFront} nearFront {p.nearFront} noCloser {p.noCloser} shutEdge {p.shutEdge} gate ({p.gate.x},{p.gate.y}) rest {p.estRestTiles} front '{p.frontWords}'";

    // Compare the window and fill metadata on failed plans too. An edge leg owns its own full path.
    static void SamePlan(string name, TunnelPlan one, TunnelPlan many)
    {
        if (one == null || many == null) { Require(one == many, $"{name}: different reachability"); return; }
        var a = new StringBuilder(); Plan(a, one);
        var b = new StringBuilder(); Plan(b, many);
        Require(a.ToString() == b.ToString() && one.EstimatedSeconds == many.EstimatedSeconds &&
            one.breaks.SequenceEqual(many.breaks), $"{name}: differing route\n{a}\n{b}");
        Require(one.partial == many.partial && one.gate.Equals(many.gate) && one.estRestTiles == many.estRestTiles &&
            one.legTurned == many.legTurned && one.legTaboo == many.legTaboo && one.windowCut == many.windowCut &&
            one.frontRun == many.frontRun && one.front.Equals(many.front) && one.frontFacts.Equals(many.frontFacts) &&
            one.frontWords == many.frontWords && one.startH == many.startH && one.planDrift == many.planDrift &&
            one.gateScore == many.gateScore && one.gateFront == many.gateFront && one.nearFront == many.nearFront &&
            one.noCloser == many.noCloser && one.FrontAtEdge == many.FrontAtEdge && one.oldAway == many.oldAway &&
            one.shutEdge == many.shutEdge, $"{name}: first leg differs\n{Leg(one)}\n{Leg(many)}");
        Require(one.noFill == many.noFill && one.fillBag == many.fillBag && one.fillNote == many.fillNote &&
            one.fills.SequenceEqual(many.fills), $"{name}: fill tiles differ");
        if (one.edgeLeg != null || many.edgeLeg != null) SamePlan(name + " edge", one.edgeLeg, many.edgeLeg);
    }

    static Job Compare(string name, Owner owner, int2 target, HashSet<int2> accumulated = null)
    {
        ResetObservation();
        var single = AITunnel.BeginPlan(Server, Player, target);
        single.RunUntilDone();
        Require(single.IsCompleted && single.ValidationCompleted && !single.Changed, $"{name}: standalone validation failed");
        var expected = Observe(single, target);
        int n = single.Batch.CapturedTileCount;
        Require(n > 0 && Sim.Reads.Count == 2 * n && Sim.Reads.Take(n).SequenceEqual(Sim.Reads.Skip(n)),
            $"{name}: standalone did not re-read the captured tiles");
        var validated = accumulated ?? new HashSet<int2>();
        validated.UnionWith(Sim.Reads.Take(n));

        ResetObservation();
        var actual = owner.Run(Server, Player, target);
        Require(actual.IsCompleted && actual.ValidationCompleted && !actual.Changed && actual.LastValidationWork > 0,
            $"{name}: material validation failed or was skipped: {actual.Reason}");
        Require(actual.Batch.CapturedTileCount == validated.Count &&
            Sim.Reads.Skip(Sim.Reads.Count - validated.Count).SequenceEqual(validated),
            $"{name}: material validation missed a tile or changed order ({validated.Count} expected)");
        var observed = Observe(actual, target);
        Require(expected == observed, $"{name}: standalone / material differ\n{expected}\n{observed}");
        Require(single.Visited.SequenceEqual(actual.Visited), $"{name}: tile visit order differs");
        SamePlan(name, single.Result, actual.Result);
        SamePlan(name + " inner", InnerPlan(single), InnerPlan(actual));
        compared++;
        return actual;
    }

    // One far miss exhausts the window. Every later far miss must use the same expansion.
    static Job[] Series(string name, params int2[] targets)
    {
        CaptureObjects();
        var jobs = new Job[targets.Length];
        var tiles = new HashSet<int2>();
        var owner = new Owner();
        using (owner)
        {
            for (int i = 0; i < targets.Length; ++i)
            {
                var j = jobs[i] = Compare($"{name} #{i + 1}", owner, targets[i], tiles);
                Require(j.Batch == jobs[0].Batch && !j.Batch.Released, $"{name}: batch was replaced at {i}");
                if (i == 1)
                {
                    var summary = j.Batch.MergeSummary();
                    var counts = summary.Split(' ')[0].Split('/');
                    Require(int.Parse(counts[0]) >= 2 && int.Parse(counts[2]) > 0 && long.Parse(counts[3]) > 0,
                        $"{name}: second target expanded from scratch ({summary})");
                    Console.WriteLine($"material {name}: merge={summary}, validated {tiles.Count} tiles, gate {j.Result?.gate}, reason '{j.Reason}'");
                }
            }
        }
        Require(owner.Closed && jobs.All(j => j.Batch.Released), $"{name}: owner retained its batch");
        return jobs;
    }

    static void Lane()
    {
        Batch.FillCapsFor = null;
        CrossFillCheck.Band(K.Open, 0, 0);
        Sim.Map.Clear();
        Sim.Gen = t => Sim.Observe(new SimCell { Kind = t.y == 0 ? K.Open : K.Wall, Tileset = 9, Mem = true, Map = AITravel.MapWalk });
    }

    static void Routes()
    {
        Lane();
        Sim.Walls[6] = (true, 20, 0, ObjectID.BombWall);
        Sim.Explosive.Add(ObjectID.BombWall);
        Sim.Map[East(3)] = new SimCell { Kind = K.Wall, Tileset = 6 };
        Sim.Map[East(6)] = new SimCell { Kind = K.Brk };
        Sim.Breakables[East(6)] = (10, 0, ObjectID.Pot, 1, 42);
        var same = Series("same leg", East(90), East(110));
        Require(same[0].Result.path.SequenceEqual(same[1].Result.path) && same[0].Result.breaks.Count == 1 &&
            same[0].Result.RiskText(Server) != "", "same leg: missing obstacle or risk");
        foreach (int d in new[] { 1, -1 })
        {
            var jobs = Series($"fork {d}", East(70 * d), East(-80 * d), East(120 * d), East(-80 * d));
            Require(jobs[0].Result.path[0].x == d && jobs[1].Result.path[0].x == -d &&
                jobs[1].Result.path.SequenceEqual(jobs[3].Result.path), "first steps did not diverge or duplicate changed");
        }
        var boundary = Series("41 then 40", East(41), East(40));
        Require(boundary[0].Result.partial && !boundary[1].Result.partial, "40/41 window boundary");
        Sim.EdgeActive = true;
        Sim.Map[East(3)] = new SimCell { Kind = K.Wall, Tileset = 1, Edge = true };
        var edge = Series("closed edge", East(80), East(91), East(3));
        Require(edge[1].Result.passes == 2 && edge[1].Result.edgeClosed > 0 && edge[1].Result.edgeRoute &&
            edge[2].Batch.MergeFallbacks == 1, "closed edge: second pass or closed-target fallback missing");

        foreach (bool north in new[] { false, true })
        {
            CrossFillCheck.Pocket(true, north: north);
            var p = Series($"pocket north={north}", East(-58), East(-60))[1].Result;
            Require(p.ShutLeg && (p.edgeLeg != null) == north, "pocket: edge leg presence differs");
        }
    }

    static FillCaps Bag(int count)
    {
        var caps = new FillCaps();
        if (count > 0) caps.Items.Add(new FillItem(1, count, false, true, true, false));
        return caps;
    }

    static void Fills()
    {
        Job Band(K kind, int count, bool round)
        {
            CrossFillCheck.Band(kind, 3, round ? 12 : 60);
            for (int x = -10; x <= 30; x++)
                foreach (int y in new[] { -22, 22 })
                    Sim.Map[new int2(x, y)] = Sim.Observe(new SimCell { Kind = K.Wall, Tileset = 9, Mem = true, Map = AITravel.MapWalk });
            Batch.FillCapsFor = (s, p, pos) => Bag(count);
            return Series($"{kind} bag={count} round={round}", East(65), East(72))[1];
        }
        foreach (var kind in new[] { K.Water, K.Pit })
        {
            Require(Band(kind, 3, true).Result.fills.Count == 3, $"{kind}: three fills not used");
            var detour = Band(kind, 2, true).Result;
            Require(detour.noFill && detour.fillNote != "" && detour.fills.Count == 0, $"{kind}: noFill detour missing");
            var shortBag = Band(kind, 2, false);
            Require(shortBag.Result == null && shortBag.Reason.Contains("메우려면 블록"), $"{kind}: noFill failure missing");
            var empty = Band(kind, 0, false);
            string expectedKind = kind == K.Water ? "메우지 않은 물 " : kind == K.Pit ? "메우지 않은 구덩이 " : "메우지 않은 용암 ";
            Require(empty.Result == null && empty.Reason.Contains(expectedKind), $"{kind}: missing blocked reason");
        }
        var ground = Band(K.WaterGround, 3, false);
        Require(ground.Result == null && ground.Reason.Contains("바닥 위 물"), "water over ground: missing blocked reason");

        void MemoryCorridor(byte why, bool unknownTs = false, K sideKind = K.Wall)
        {
            CrossFillCheck.Band(K.Open, 0, 0);
            Sim.ViewRadius = 6f; Sim.TileReads = 0;
            for (int x = -10; x <= 30; x++)
                for (int y = -45; y <= 45; y++)
                    if (y != 0)
                    {
                        var c = Sim.Map[new int2(x, y)];
                        c.Kind = sideKind; c.Tileset = sideKind == K.Wall ? 9 : 0;
                        Sim.Map[new int2(x, y)] = Sim.Observe(c);
                    }
            var st = Sim.Map[new int2(20, 0)];
            st.Kind = K.Open;
            st.Map = AITravel.MapBlocked;
            st.Why = why;
            st.HasMemTileset = false;
            st.MemTilesetUnknown = unknownTs;
            Sim.Map[new int2(20, 0)] = st;
            Batch.FillCapsFor = (s, p, pos) => Bag(3);
        }
        int oovReads = 0;
        Sim.OnTileRead = p => { if (!Sim.IsInView(Sim.Pos, p)) oovReads++; };
        try
        {
            MemoryCorridor(AIMapWhy.Water);
            oovReads = 0;
            var oovWater = Series("oov water memory", East(60), East(70))[1];
            Require(oovWater.Result != null && oovWater.Result.fills.Count == 1 && oovReads == 0,
                "out-of-view remembered water did not fill or called tr.Read out of view");
            MemoryCorridor(AIMapWhy.Object);
            Sim.Pos = new float3(16, 0, 0); Sim.ViewRadius = 2;
            oovReads = 0;
            var objShut = Series("object shut", East(73), East(75))[1];
            Require(objShut.Result == null && oovReads == 0,
                "object tile should stay shut with 0 out-of-view tr.Read");
            MemoryCorridor(AIMapWhy.Wall, unknownTs: true, sideKind: K.Obj);
            Sim.Pos = new float3(16, 0, 0); Sim.ViewRadius = 2;
            oovReads = 0;
            var unkWallShut = Series("unknown wall shut", East(76), East(78))[1];
            Require(unkWallShut.Result == null && !unkWallShut.Reason.Contains("도구 부족") && unkWallShut.UnseenBlocked && oovReads == 0,
                "legacy wall with unknown tileset should stay shut as unseen (not tool-short) with 0 out-of-view tr.Read");
        }
        finally { Sim.OnTileRead = null; }
    }

    static void FailureFlags()
    {
        foreach (bool unseen in new[] { false, true })
        {
            Lane();
            Sim.Map[East(-1)] = Sim.Observe(new SimCell { Kind = K.Wall, Tileset = 9, Mem = true, Map = AITravel.MapWalk });
            Sim.Walls[4] = (true, 80, 40, ObjectID.IronWall);
            if (unseen) { Sim.ViewRadius = 0; Sim.Map[East(1)] = default; }
            else Sim.Map[East(1)] = new SimCell { Kind = K.Wall, Tileset = 4 };
            var j = Series(unseen ? "fog" : "tool", East(65), East(69))[1];
            Require(j.Result == null && j.UnseenBlocked == unseen && (unseen || AITunnel.LastToolShortRed == 40),
                "expected a blocked route with its own visibility/tool state");

            using var owner = new Owner();
            AITunnel.PlanMaterial(Server, Player, East(65), out _, owner, "test.cs", 10);
            ResetObservation();
            var single = AITunnel.Plan(Server, Player, East(69), out var why);
            var flags = (AITunnel.LastBlockKind, AITunnel.LastUnseenBlocked, AITunnel.LastToolShortRed);
            ResetObservation();
            int calls = 0;
            AIFrameProf.OnPlanSync = (file, line) => { Require(file == "test.cs" && line == 11, "wrong PLAN-SYNC caller"); calls++; };
            var actual = AITunnel.PlanMaterial(Server, Player, East(69), out var why2, owner, "test.cs", 11);
            AIFrameProf.OnPlanSync = null;
            Require(calls == 1 && single == actual && why == why2 &&
                flags == (AITunnel.LastBlockKind, AITunnel.LastUnseenBlocked, AITunnel.LastToolShortRed),
                "PlanMaterial did not publish the standalone flags, reason and one PLAN-SYNC");
        }
    }

    static void InputChanges()
    {
        void Change(string name, Action<FillCaps> mutate)
        {
            Lane(); CaptureObjects();
            var caps = Bag(3);
            Batch.FillCapsFor = (s, p, pos) => caps;
            using var owner = new Owner();
            var first = Compare(name, owner, East(60));
            caps = Bag(3);
            mutate(caps);
            var second = Compare(name + " changed", owner, East(80));
            Require(first.Batch.Released && !first.Changed && first.Batch != second.Batch &&
                second.Batch.MergeRequests == 0 && second.Batch.Released, $"{name}: changed input shared or retained a batch");
        }
        Change("fractional position", c => Sim.Pos = new float3(.125f, 0, 0));
        Change("tool", c => Sim.Effect++);
        Change("edge", c => Sim.EdgeActive = true);
        Change("edge revision", c => Sim.EdgeVersion++);
        Change("obstacles", c => AIObjects.FrameBlocked = new HashSet<int2>());
        Change("occupied", c => AIObjects.FrameOccupied = new HashSet<int2> { East(1) });
        Change("breakables", c => AIObjects.FrameBreakables = new Dictionary<int2, AIObjects.Breakable>());
        Change("bag count", c => c.Items[0] = new FillItem(1, 2, false, true, true, false));
        Change("bag id", c => c.Items[0] = new FillItem(2, 3, false, true, true, false));
        Change("bag flags", c => c.Items[0] = new FillItem(1, 3, false, true, false, false));
        Change("banned tiles", c => c.BanHash++);
        Change("kind disabled", c => c.KindOff = k => k == FillKind.Water);
        Change("capture hook", c => Batch.FillCapsFor = (s, p, pos) => c);
        Change("capture failed", c => Batch.FillCapsFor = (s, p, pos) => throw new InvalidOperationException());
        Console.WriteLine("material changes: movement, tool, edge, objects and fill inputs rejected before reuse");
    }

    static void ValidationChanges()
    {
        Lane(); CaptureObjects();
        using (var owner = new Owner())
        {
            var first = Compare("before edit", owner, East(65));
            var retained = first.Result;
            Sim.Map[East(1)] = new SimCell { Kind = K.Wall, Tileset = 1 };
            var second = Compare("retry", owner, East(70));
            Require(owner.Closed && first.Changed && first.Batch.Released && second.Batch != first.Batch &&
                second.Batch.MergeRequests == 0 && second.Result.walls.Count == 1 && retained.walls.Count == 0,
                "a changed prior tile did not discard only the reused attempt");
        }

        // Throw the standalone and material validations off on the same tile, also after a rejected reuse.
        foreach (bool retry in new[] { false, true })
        {
            (string why, int red, AITunnelSearch.PlanBlockKind block, bool unseen) FailValidation(bool shared)
            {
                Lane(); CaptureObjects();
                using var owner = new Owner();
                if (retry)
                {
                    if (shared) owner.Run(Server, Player, East(60));
                    Sim.Map[East(1)] = new SimCell { Kind = K.Wall, Tileset = 1 };
                }
                ResetObservation();
                int reads = 0, changeAt = shared && retry ? 3 : 2;
                Sim.BeforeRead = t =>
                {
                    if (t.Equals(East(1)) && ++reads == changeAt)
                        Sim.Map[East(1)] = new SimCell { Kind = retry ? K.Open : K.Wall, Tileset = 1 };
                };
                var job = shared ? owner.Run(Server, Player, East(70)) : AITunnel.BeginPlan(Server, Player, East(70));
                if (!shared) job.RunUntilDone();
                Sim.BeforeRead = null;
                Require(job.Changed && job.ValidationCompleted && job.IsCompleted && job.Result == null && reads == changeAt,
                    $"validation failure missing or retried again (shared={shared}, retry={retry}, reads={reads})");
                return (job.Reason, AITunnel.LastToolShortRed, AITunnel.LastBlockKind, AITunnel.LastUnseenBlocked);
            }
            Require(FailValidation(false) == FailValidation(true), $"validation failure changed reason or flags (retry={retry})");
        }
        Console.WriteLine("material validation: previous tile changed, standalone retry succeeded / failed, first miss changed");
    }

    static void Cleanup()
    {
        Lane(); CaptureObjects();
        var owner = new Owner();
        using (owner)
        {
            Sim.ThrowAt = East(2);
            bool threw = false;
            try { owner.Run(Server, Player, East(60)); }
            catch (InvalidOperationException e) when (e.Message == "stub read failure") { threw = true; }
            Require(threw && owner.Closed, "read exception swallowed or failed expansion retained");
        }
        var clean = Series("first miss after exception", East(60));
        Require(clean[0].Result.path.Count > 0, "abandoned search polluted the next calculation");
    }

    public static int Run()
    {
        compared = 0;
        long tiles = Tiles.Taken - Tiles.Reused - Tiles.Pooled;
        long expansions = Expansion.Taken - Expansion.Reused - Expansion.Pooled;
        try
        {
            Routes();
            Fills();
            FailureFlags();
            InputChanges();
            ValidationChanges();
            Cleanup();
            Require(tiles == Tiles.Taken - Tiles.Reused - Tiles.Pooled &&
                expansions == Expansion.Taken - Expansion.Reused - Expansion.Pooled, "material tile or expansion pool leak");
            Console.WriteLine($"MATERIAL PLAN CHECKS OK ({compared} validated comparisons, exception and pool cleanup)");
            return 0;
        }
        catch (Exception e) { Console.WriteLine($"MATERIAL PLAN CHECKS FAILED: {e}"); return 1; }
        finally
        {
            Batch.FillCapsFor = null;
            Sim.Gen = null; Sim.BeforeRead = null; Sim.EdgeVersion = 0; Sim.ThrowAt = null;
            AIObjects.FrameBlocked = null; AIObjects.FrameOccupied = null; AIObjects.FrameBreakables = null;
            AIFrameProf.OnPlanSync = null;
        }
    }
}
