using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using C = AITravelRules.Cell;

public static class PerfStage3ATests
{
    static string Src(string rel) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static void Check(bool ok, string msg) => Program.Check(ok, msg);

    public static void Run()
    {
        CheckWalkPathModernization();
        CheckPlanMaterialsAndBatchWiring();
        CheckFrontierBoundsAndHotPath();
        CheckC5UsedCleanup();
    }

    static void CheckWalkPathModernization()
    {
        Check(AITravelRules.WalkMaxCells == 6000 && AIDoorPass.WayDoorMaxCells == 6000,
            $"P3A-1 caps: WalkMaxCells={AITravelRules.WalkMaxCells}, WayDoorMaxCells={AIDoorPass.WayDoorMaxCells}");

        var map = new Dictionary<C, bool>();
        for (int x = 0; x < 40; x++)
            for (int y = 0; y < 40; y++)
                map[new C(x, y)] = true;

        // Unobserved goal: early exit with 0 dequeues and capped=false
        var pUnseen = AITravelRules.KnownPathToward(new C(0, 0), new C(99, 99), map, null, 0f, null, 6000, out bool capUnseen, out int dqUnseen);
        var pUnseenBfs = AITravelRules.KnownPathCapped(new C(0, 0), new C(99, 99), map, null, 0f, null, 6000, out bool capUnseenBfs, out int dqUnseenBfs);
        Check(pUnseen == null && !capUnseen && dqUnseen == 0 && pUnseenBfs == null && !capUnseenBfs && dqUnseenBfs == 0,
            $"P3A-1 HasReachableApproach early exit on unseen goal (toward dq={dqUnseen} cap={capUnseen}, bfs dq={dqUnseenBfs} cap={capUnseenBfs})");

        // Blocked goal and blocked neighborhood within tolerance=1.5f: early exit with 0 dequeues
        var walledGoal = new C(20, 20);
        for (int dx = -2; dx <= 2; dx++)
            for (int dy = -2; dy <= 2; dy++)
                map[new C(walledGoal.X + dx, walledGoal.Y + dy)] = false;
        var pWalled = AITravelRules.KnownPathToward(new C(0, 0), walledGoal, map, null, 1.5f, null, 6000, out bool capWalled, out int dqWalled);
        Check(pWalled == null && !capWalled && dqWalled == 0,
            $"P3A-1 HasReachableApproach early exit when entire tolerance disk is blocked (dq={dqWalled}, cap={capWalled})");

        // openToo admits blocked goal cell
        var doorMap = new Dictionary<C, bool>();
        for (int x = 0; x <= 5; x++) doorMap[new C(x, 0)] = x < 5;
        var pDoor = AITravelRules.KnownPathToward(new C(0, 0), new C(5, 0), doorMap, null, 0f, c => c.Equals(new C(5, 0)), 100, out bool capDoor, out int dqDoor);
        Check(pDoor != null && !capDoor && pDoor.Count == 5 && pDoor[4].Equals(new C(5, 0)) && dqDoor > 0,
            $"P3A-1 openToo goal passes HasReachableApproach (len={pDoor?.Count}, dq={dqDoor})");

        // maxCells <= 0 contract: capped=true even for unseen goal
        var pZero1 = AITravelRules.KnownPathToward(new C(0, 0), new C(99, 99), map, null, 0f, null, 0, out bool capZero1, out int dqZero1);
        var pZero2 = AITravelRules.KnownPathCapped(new C(0, 0), new C(99, 99), map, null, 0f, null, 0, out bool capZero2, out int dqZero2);
        var pZero3 = AITravelRules.KnownPathTowardAvoiding(new C(0, 0), new C(99, 99), map, null, 0f, null, new[] { (10, 10, 3) }, 0, out bool fbZero3, out bool capZero3, out int dqZero3);
        Check(pZero1 == null && capZero1 && dqZero1 == 0
            && pZero2 == null && capZero2 && dqZero2 == 0
            && pZero3 == null && !fbZero3 && capZero3 && dqZero3 == 0,
            "P3A-1 maxCells<=0 returns null with capped=true before HasReachableApproach");

        // Abnormal tolerances (NaN, Infinity, >16f) and int.MaxValue overflow defense
        bool tolBypass = AITravelRules.HasReachableApproach(new C(99, 99), float.NaN, map, null, null)
            && AITravelRules.HasReachableApproach(new C(99, 99), float.PositiveInfinity, map, null, null)
            && AITravelRules.HasReachableApproach(new C(99, 99), 20f, map, null, null);
        var extremeMap = new Dictionary<C, bool> { [new C(int.MaxValue, int.MaxValue)] = true, [new C(int.MaxValue - 1, int.MaxValue)] = true };
        var pExtreme = AITravelRules.KnownPathToward(new C(int.MaxValue - 1, int.MaxValue), new C(int.MaxValue, int.MaxValue), extremeMap, null, 1.5f, null, 100, out bool capExt, out _);
        var pInfTol = AITravelRules.KnownPathToward(new C(0, 0), new C(3, 0), doorMap, null, float.PositiveInfinity, null, 100, out _, out _);
        Check(tolBypass && pExtreme != null && !capExt && pInfTol != null,
            "P3A-1 tolerance guards (NaN/Inf/>16f) and int.MaxValue bounds handle edge inputs safely");

        // KnownPathTowardAvoiding: detour, outward escape, target-inside skip pass 1, start==goal inside zone, unseen skip both
        var open = new Dictionary<C, bool>();
        for (int x = -2; x <= 32; x++)
            for (int y = -12; y <= 12; y++)
                open[new C(x, y)] = true;
        var az = new[] { (15, 0, 5) };
        var detour = AITravelRules.KnownPathTowardAvoiding(new C(0, 0), new C(30, 0), open, null, 0f, null, az, 6000, out bool fbDet, out bool capDet, out int dqDet);
        int detourInside = detour == null ? -1 : detour.Count(c => (c.X - 15) * (c.X - 15) + c.Y * c.Y <= 25);
        var escape = AITravelRules.KnownPathTowardAvoiding(new C(15, 0), new C(30, 0), open, null, 0f, null, az, 6000, out bool fbEsc, out bool capEsc, out _);
        var insideGoal = AITravelRules.KnownPathTowardAvoiding(new C(0, 0), new C(15, 0), open, null, 0f, null, az, 6000, out bool fbIn, out bool capIn, out int dqIn);
        var directRef = AITravelRules.KnownPathToward(new C(0, 0), new C(15, 0), open, null, 0f, null, 6000, out _, out int dqDirect);
        var sameInside = AITravelRules.KnownPathTowardAvoiding(new C(15, 0), new C(15, 0), open, null, 0f, null, az, 6000, out bool fbSame, out bool capSame, out int dqSame);
        var unseenAz = AITravelRules.KnownPathTowardAvoiding(new C(0, 0), new C(200, 0), open, null, 0f, null, az, 6000, out bool fbUn, out bool capUn, out int dqUn);
        Check(detour != null && !fbDet && !capDet && detourInside == 0 && dqDet > 0
            && escape != null && !fbEsc && !capEsc
            && insideGoal != null && fbIn && !capIn && dqIn == dqDirect
            && sameInside != null && sameInside.Count == 0 && fbSame && !capSame && dqSame == 1
            && unseenAz == null && !fbUn && !capUn && dqUn == 0,
            $"P3A-1 KnownPathTowardAvoiding: detourInside={detourInside}, escFb={fbEsc}, inGoalDq={dqIn}/{dqDirect}, sameIn={sameInside?.Count}/fb={fbSame}, unseenDq={dqUn}");

        // Consecutive scratch reuse produces consistent shortest paths without leaking prior search state
        var r1 = AITravelRules.KnownPathToward(new C(0, 0), new C(25, 8), open, null, 0f, null, 6000, out _, out _);
        var r2 = AITravelRules.KnownPathToward(new C(25, 8), new C(0, 0), open, null, 0f, null, 6000, out _, out _);
        var r3 = AITravelRules.KnownPathToward(new C(0, 0), new C(25, 8), open, null, 0f, null, 10, out bool capR3, out int dqR3);
        var r4 = AITravelRules.KnownPathToward(new C(0, 0), new C(5, 0), open, null, 0f, null, 6000, out _, out _);
        Check(r1 != null && r1.Count == 33 && r2 != null && r2.Count == 33
            && r3 == null && capR3 && dqR3 == 10
            && r4 != null && r4.Count == 5 && r4[4].Equals(new C(5, 0)),
            "P3A-1 ThreadStatic TowardScratch reuse stays clean across normal and capped searches");

        // Wiring: AITravel and AIWalkStep
        string tr = Src("AITravel.cs");
        string ws = Src("AIWalkStep.cs");
        int startIdx = ws.IndexOf("public void Start(", StringComparison.Ordinal);
        int retargetIdx = ws.IndexOf("public void Retarget(", Math.Max(0, startIdx), StringComparison.Ordinal);
        string startMethod = startIdx >= 0 && retargetIdx > startIdx ? ws.Substring(startIdx, retargetIdx - startIdx) : "";
        int leakIdx = ws.IndexOf("private void LogLeak(", StringComparison.Ordinal);
        int arrivedIdx = ws.IndexOf("private void LogArrivedOnce(", Math.Max(0, leakIdx), StringComparison.Ordinal);
        string logLeakMethod = leakIdx >= 0 && arrivedIdx > leakIdx ? ws.Substring(leakIdx, arrivedIdx - leakIdx) : "";
        Check(tr.Contains("AITravelRules.KnownPathToward(Cell(start), Cell(goal), s.Map, WrapPathAllowed(s, allowed, openTooCell), tolerance, openTooCell, AITravelRules.WalkMaxCells")
            && tr.Contains("AITravelRules.KnownPathTowardAvoiding(Cell(start), Cell(goal), s.Map, WrapPathAllowed(s, allowed, openTooCell), tolerance, openTooCell, avoidZones, AITravelRules.WalkMaxCells")
            && tr.Contains("s.OverGround.Contains(p) && (openToo == null || !openToo(p))")
            && ws.Contains("private int2 _startStandTile;")
            && startMethod.Contains("_startStandTile = AIEdge.StandTile(server, p);")
            && startMethod.Contains("_knownPathStale = true;")
            && !startMethod.Contains("KnownPathExists(")
            && ws.Contains("ReferenceEquals(_objBlockedNow, _objBlockedAtStart) && math.all(from == _startStandTile) && !HasBlockedDoors")
            && logLeakMethod.Contains("if (_knownPathStale)") && logLeakMethod.Contains("KnownPathExists(_startStandTile, Target)"),
            "P3A-1 wiring: AITravel uses KnownPathToward/Avoiding(WalkMaxCells) + OverGround filter; AIWalkStep defers KnownPathExists to StepInner/LogLeak");
    }

    static void CheckPlanMaterialsAndBatchWiring()
    {
        // AIPlanMaterials.Fill: need==0 skips ChestRoute; need>0 evaluates candidate chests at most once and records NoRoute before takeDraws skip
        var wSmelt = new PlanWorld();
        wSmelt.BagMaterial["CopperBar"] = 2; wSmelt.BagTotal["CopperBar"] = 2;
        wSmelt.BagMaterial["CopperOre"] = 5; wSmelt.BagTotal["CopperOre"] = 5;
        wSmelt.Craft = (item, where) => item == "CopperSword" ? new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 5) } } : null;
        wSmelt.Smelt = (output, where) => output == "CopperBar" ? new PlanSmeltCost { Station = "station:Furnace@0,-2", Input = "CopperOre", Per = 1, Seconds = 7f } : null;
        wSmelt.Chests.Add(new PlanChest { Key = "30,0", X = 30, Y = 0, Items = { ["CopperBar"] = 10 } });
        int smeltRouteCalls = 0;
        wSmelt.ChestRoute = c => { smeltRouteCalls++; return true; };
        var rSmelt = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("craft", "CopperSword", 1, "station:Anvil@1,0") }, wSmelt);
        Check(rSmelt.Inserted && !rSmelt.After.Short && smeltRouteCalls == 0,
            $"P3A-2 Fill skips ChestRoute when smelt covers full shortage (calls={smeltRouteCalls})");

        var routeCounts = new Dictionary<string, int>();
        var wChest = new PlanWorld();
        wChest.Craft = (item, where) => item == "CopperSword" ? new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 5) } } : null;
        wChest.Chests.Add(new PlanChest { Key = "inactive", X = 30, Y = 0, Active = false, Items = { ["CopperBar"] = 10 } });
        wChest.Chests.Add(new PlanChest { Key = "near", X = 2, Y = 0, Active = true, Items = { ["CopperBar"] = 10 } });
        wChest.Chests.Add(new PlanChest { Key = "other", X = 30, Y = 1, Active = true, Items = { ["Wood"] = 10 } });
        wChest.Chests.Add(new PlanChest { Key = "bad", X = 30, Y = 2, Active = true, Items = { ["CopperBar"] = 2 } });
        wChest.Chests.Add(new PlanChest { Key = "good", X = 30, Y = 3, Active = true, Items = { ["CopperBar"] = 4 } });
        wChest.ChestRoute = c =>
        {
            routeCounts[c.Key] = (routeCounts.TryGetValue(c.Key, out int n) ? n : 0) + 1;
            return c.Key == "good";
        };
        var rChest = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("craft", "CopperSword", 1, "station:Anvil@1,0") }, wChest);
        bool onlyCands = !routeCounts.ContainsKey("inactive") && !routeCounts.ContainsKey("near") && !routeCounts.ContainsKey("other");
        // Each candidate chest is evaluated once in Fill (not twice), plus once in the next-round Walk and once in Walk(after).
        routeCounts.TryGetValue("bad", out int bc);
        routeCounts.TryGetValue("good", out int gc);
        bool onceInFill = bc == 3 && gc == 3;
        bool goodFirst = rChest.Steps.Count >= 2 && rChest.Steps[0].Where == "chest:good" && rChest.Steps[1].Where == "chest:bad" && rChest.NoRoute.Count == 1 && rChest.NoRoute[0].X == 30 && rChest.NoRoute[0].Y == 2;
        Check(onlyCands && onceInFill && goodFirst,
            $"P3A-2 Fill evaluates ChestRoute once per candidate chest and orders reachable before unreachable (onlyCands={onlyCands}, bc={bc}, gc={gc}, goodFirst={goodFirst})");

        // NoRoute is still recorded when takeDraws(c) skips the chest
        var wTake = new PlanWorld();
        wTake.ByCode = _ => true;
        wTake.Chests.Add(new PlanChest { Key = "10,10", X = 10, Y = 10, Active = true, Items = { ["Wood"] = 2 } });
        int takeRouteCalls = 0;
        wTake.ChestRoute = c => { takeRouteCalls++; return false; };
        var rTake = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("take", "Wood", 5, "chest:10,10") }, wTake);
        Check(takeRouteCalls > 0 && rTake.NoRoute.Count == 1 && rTake.NoRoute[0].Item == "Wood" && !rTake.Inserted,
            $"P3A-2 Fill preserves NoRoute recording before takeDraws skip (calls={takeRouteCalls}, noRoute={rTake.NoRoute.Count})");

        // Wiring checks: AICraft, AITunnel.Batch, AIPlayerSpikeMod, AIShare/UnusedMove
        string craft = Src("AICraft.cs");
        string batch = Src("AITunnel.Batch.cs");
        string mod = Src("AIPlayerSpikeMod.cs");
        string dep = Src("AIShare.Deposits.cs");
        string tidy = Src("AIShare.Tidy.cs");
        string unused = Src("AIPlanner.UnusedMove.cs");
        Check(craft.Contains("if (!walls) { try { blocked = AIObjects.BlockedInView(server, player, out _); } catch { } }")
            && craft.Contains("bool ObjBlocked(int2 t) => blocked != null && AIVision.CanSee(me, t) && blocked.Contains(t) && !AIEdge.PassDoorTile(t);")
            && !batch.Contains("using UnityEngine;")
            && batch.Contains("internal static Func<int> FrameClock;")
            && batch.Contains("internal bool CanFastReuseSameFrame(World server, Entity player)")
            && batch.Contains("if (fc >= 0 && fc == capturedFrame && AITravel.MapRev == capturedMapRev) validatedCount = readTiles.Count;")
            && mod.Contains("AITunnel.PlanBatch.FrameClock = () => Time.frameCount;")
            && mod.Contains("AITunnel.PlanBatch.FrameClock = null;")
            && dep.Contains("using (var mp = new AITunnel.MaterialPlans())")
            && tidy.Contains("using (var mp = new AITunnel.MaterialPlans())")
            && tidy.Contains("TidyItemSteps(w, p, main, t, mp, reserve, res, missed, missedBlocks)")
            && tidy.Contains("AIPlanner.UnusedSteps(w, p, \"store\", failed, missedBlocks, missed, out emitWaiting, mp, reserve)")
            && tidy.Contains("DepositChestInInternal(w, p, id, m.X, m.Y, main, materialPlans: materialPlans, maxRank: 2, blocks: blocks, reserve: reserve, mainOwnedOnly: true, skip: skip)")
            && unused.Contains("AITunnel.MaterialPlans materialPlans")
            && unused.Contains("UnusedBagMoves(server, player, label, failed, ReportMiss, materialPlans, out int waiting, reserve)")
            && unused.Contains("AIShare.DepositChestInInternal(server, player, id, at.x, at.z, main, materialPlans: materialPlans"),
            "P3A-2 wiring: AICraft RingTiles deprioritizes blocked tiles, PlanBatch FrameClock/CanFastReuseSameFrame/incremental validation without UnityEngine, and Deposits/Tidy/UnusedMove share MaterialPlans");
    }

    static void CheckFrontierBoundsAndHotPath()
    {
        Check(MoveBlindRules.FrontierMaxManhattan == 160
            && MoveBlindRules.FrontierInRange(0, 0, 160, 0)
            && !MoveBlindRules.FrontierInRange(0, 0, 161, 0)
            && MoveBlindRules.FrontierInRange(10, -10, 90, 70)
            && !MoveBlindRules.FrontierInRange(10, -10, 91, 70)
            && !MoveBlindRules.FrontierInRange(int.MinValue, 0, int.MaxValue, 0),
            "P3A-3 FrontierInRange enforces exact 160-tile Manhattan radius with overflow safety");

        bool msOk = Math.Abs(MoveBlindRules.FrontierStepTimeBudgetMs(0.0, urgent: false) - 2.0) < 1e-9
            && Math.Abs(MoveBlindRules.FrontierStepTimeBudgetMs(1.2, urgent: false) - 0.8) < 1e-9
            && Math.Abs(MoveBlindRules.FrontierStepTimeBudgetMs(2.0, urgent: false) - 0.0) < 1e-9
            && Math.Abs(MoveBlindRules.FrontierStepTimeBudgetMs(3.5, urgent: false) - 0.0) < 1e-9
            && Math.Abs(MoveBlindRules.FrontierStepTimeBudgetMs(-0.5, urgent: false) - 2.0) < 1e-9
            && Math.Abs(MoveBlindRules.FrontierStepTimeBudgetMs(0.0, urgent: true) - 2.0) < 1e-9
            && Math.Abs(MoveBlindRules.FrontierStepTimeBudgetMs(1.8, urgent: true) - 0.5) < 1e-9
            && Math.Abs(MoveBlindRules.FrontierStepTimeBudgetMs(3.5, urgent: true) - 0.5) < 1e-9;
        Check(msOk, "P3A-3 FrontierStepTimeBudgetMs shares 2.0ms frame cap across background jobs while keeping 0.5ms urgent floor");

        string tun = Src("AITunnel.cs");
        string batch = Src("AITunnel.Batch.cs");
        string loop = Src("AIBrain.Loop.cs");
        string explore = Src("AIBrain.Candidates.Explore.cs");
        int msCheck = loop.IndexOf("double msBudget = MoveBlindRules.FrontierStepTimeBudgetMs(_frontierFrameMsUsed, S._fPending);", StringComparison.Ordinal);
        int jobInc = loop.IndexOf("S._fJobFrames++;", StringComparison.Ordinal);
        Check(tun.Contains("public readonly int Explosive, BaseEdge, Placed, FillLimit, FillShort, RangeCap;")
            && tun.Contains("internal const int PoolMax = 4, KeepMaxNodes = 1 << 17;")
            && tun.Contains("if (f.Wall && f.Explosive)")
            && tun.Contains("if (!MoveBlindRules.FrontierInRange(Start.x, Start.y, nb.x, nb.y)) continue;")
            && tun.Contains("if (AITravel.Known(nb)) _rangeCapClusters.Add(ClusterKey(nb));")
            && tun.Contains("if ((work > 0 || (pops & 63) == 63) && maxTicks > 0 && System.Diagnostics.Stopwatch.GetTimestamp() - stepT0 >= maxTicks) break;")
            && batch.Contains("internal const int FrontierPoolMax = 4, FrontierKeepMaxTiles = 1 << 17;")
            && msCheck > 0 && jobInc > msCheck
            && loop.Contains("if (budget > 0 && msBudget > 0.0)")
            && loop.Contains("_frontierFrameMsUsed += (System.Diagnostics.Stopwatch.GetTimestamp() - ft0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;")
            && explore.Contains("rejects.OutOfRange += frontierBlocked.RangeCap;"),
            "P3A-3 wiring: FrontierJob range cap + RangeCap + f.Explosive + PoolMax=4 + stale-pop check, Loop shared ms budget, Explore OutOfRange");
    }

    static void CheckC5UsedCleanup()
    {
        string planner = Src("AIPlanner.cs");
        int setAt = planner.IndexOf("S.Plan.Set(src, steps);", StringComparison.Ordinal);
        int clearAt = planner.IndexOf("S._c5Used.Clear();", Math.Max(0, setAt), StringComparison.Ordinal);
        Check(setAt > 0 && clearAt > setAt && clearAt - setAt < 800,
            "P3A-4 wiring: AIPlanner clears S._c5Used alongside other per-plan sets on new plan receipt");
    }
}
