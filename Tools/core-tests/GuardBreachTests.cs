using System;
using System.Collections.Generic;
using System.IO;

// C2~C4 tests for Core/AIGuardBreach.cs and combat guard-breach integration.
public static class GuardBreachTests
{
    static void C(bool ok, string msg) => Program.Check(ok, msg);

    static GuardBreachGrid OpenGrid(int cx = 0, int cy = 0, int r = 12)
    {
        var g = new GuardBreachGrid(cx, cy, r);
        for (int x = cx - r; x <= cx + r; x++)
            for (int y = cy - r; y <= cy + r; y++)
                g.AtRef(x, y) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
        return g;
    }

    static void FillWallBox(GuardBreachGrid g, int x0, int y0, int x1, int y1, GuardBreachCellKind wallKind, int hits = 1, int objId = 301)
    {
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                if (x == x0 || x == x1 || y == y0 || y == y1)
                    g.AtRef(x, y) = new GuardBreachCell { Kind = wallKind, Hits = hits, WallObjId = objId };
    }

    public static void Run()
    {
        ToolAndCellRules();
        RealMapBaseDigGates();
        Reach49AndMarginBoundaries();
        DebtAndCooldownRules();
        PendingQueueAndC3Wiring();
        GuardApproachC4Tests();
    }

    static void ToolAndCellRules()
    {
        // H2: Single-tile tools only; Sledge excluded.
        C(AIGuardBreach.CanUseToolForBreach("MiningPick", "CopperMiningPick")
            && AIGuardBreach.CanUseToolForBreach("DrillTool", "ScarletDrill")
            && AIGuardBreach.CanUseToolForBreach("BeamWeapon", "LaserDrillTool")
            && AIGuardBreach.CanUseToolForBreach("BeamWeapon", "LightningGun")
            && !AIGuardBreach.CanUseToolForBreach("Sledge", "TinSledge")
            && !AIGuardBreach.CanUseToolForBreach("Sledge", "IronSledge")
            && !AIGuardBreach.CanUseToolForBreach("MeleeWeapon", "TinSword"),
            "GB-C2 Tool: single-tile mining tools allowed, Sledge and MeleeWeapon rejected");

        // ClassifyBreachCell: V3 base natural rock -> NaturalWall, IsPlaced/Boundary -> BaseWall, DoorSide -> Blocked, 300 hits int safe.
        var baseIn = new BreachCellInput
        {
            Observed = true, HasWall = true, CanDig = true, WallDataOk = true,
            EstMiningDamage = 50, WallReduction = 10, PrefabMaxHp = 12000, WallObjId = 301,
        };
        var natInBase = AIGuardBreach.ClassifyBreachCell(baseIn);
        C(natInBase.Kind == GuardBreachCellKind.NaturalWall && natInBase.Hits == 300,
            "GB-C2 Classify: natural rock inside base (not placed/boundary) -> NaturalWall, 300 hits int safe");

        var placed = baseIn; placed.IsPlacedWall = true;
        C(AIGuardBreach.ClassifyBreachCell(placed).Kind == GuardBreachCellKind.BaseWall, "GB-C2 Classify: IsPlacedWall -> BaseWall");

        var bound = baseIn; bound.IsProtectedBoundary = true;
        C(AIGuardBreach.ClassifyBreachCell(bound).Kind == GuardBreachCellKind.BaseWall, "GB-C2 Classify: Boundary -> BaseWall");

        var doorSide = bound; doorSide.IsDoorSide = true;
        C(AIGuardBreach.ClassifyBreachCell(doorSide).Kind == GuardBreachCellKind.Blocked, "GB-C2 Classify: DoorSide -> Blocked (V2)");

        var immune = baseIn; immune.HasImmune = true;
        var exp = baseIn; exp.IsExplosive = true;
        var weak = baseIn; weak.EstMiningDamage = 10;
        C(AIGuardBreach.ClassifyBreachCell(immune).Kind == GuardBreachCellKind.Blocked
            && AIGuardBreach.ClassifyBreachCell(exp).Kind == GuardBreachCellKind.Blocked
            && AIGuardBreach.ClassifyBreachCell(weak).Kind == GuardBreachCellKind.Blocked,
            "GB-C2 Classify: Immune/Explosive/insufficient mining damage -> Blocked");

        C(!AIGuardBreach.ShouldSkipDoorClose(true) && AIGuardBreach.ShouldSkipDoorClose(false),
            "GB-C2 V1: base door closes (SkipClose=false), non-base door skips close");
    }

    static void RealMapBaseDigGates()
    {
        var P = GuardBreachParams.Default;
        var noReach = new GuardReach49Hint { Kind = ReachKind.None };

        // Baseline positive: completely sealed 3x3 base-wall room around enemy at (4,0), player at (0,0), writable debt book -> DigBase (1 wall).
        var sealedG = OpenGrid();
        for (int x = -12; x <= 12; x++)
            for (int y = -12; y <= 12; y++)
                sealedG.AtRef(x, y) = new GuardBreachCell { Kind = GuardBreachCellKind.Blocked };
        // Sealed player pocket (-2..1, -2..2), base wall at x=2, enemy room (3..5, -1..1).
        for (int x = -2; x <= 1; x++)
            for (int y = -2; y <= 2; y++)
                sealedG.AtRef(x, y) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
        for (int x = 3; x <= 5; x++)
            for (int y = -1; y <= 1; y++)
                sealedG.AtRef(x, y) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
        sealedG.AtRef(2, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.BaseWall, Hits = 1, WallObjId = 301 };
        var posPlan = AIGuardBreach.Plan(sealedG, (0, 0), (4, 0), noReach, canDig: true, baseWallsUsedOrReserved: 0, debtBookWritable: true, null, P);
        C(posPlan.Kind == GuardWayKind.DigBase && posPlan.Walls.Count == 1 && posPlan.Walls[0].IsBaseWall,
            "GB-C2 BaseDig positive: truly sealed room with writable debt book allows 1-wall DigBase");

        // B4-2: debtBookWritable == false blocks BaseDig even in truly sealed room.
        var noBook = AIGuardBreach.Plan(sealedG, (0, 0), (4, 0), noReach, canDig: true, baseWallsUsedOrReserved: 0, debtBookWritable: false, null, P);
        C(noBook.Kind == GuardWayKind.None, "GB-C2 B4-2: non-writable debt book blocks DigBase (0 base walls)");

        // B4-1: baseWallsUsedOrReserved == 2 exhausts fight budget.
        var capHit = AIGuardBreach.Plan(sealedG, (0, 0), (4, 0), noReach, canDig: true, baseWallsUsedOrReserved: 2, debtBookWritable: true, null, P);
        C(capHit.Kind == GuardWayKind.None, "GB-C2 Budget: 2 used/reserved base walls blocks further DigBase");

        // H1 4 real-map scenes: natural wall on the other side of pocket leads to (1) border, (2) Unknown, (3) CooldownDoor, (4) ShutOtherDoor -> ALL block DigBase!
        GuardBreachGrid MakeBehindNatural(GuardBreachCellKind blockerBehindNat, bool touchBorder)
        {
            var g = OpenGrid();
            for (int x = -12; x <= 12; x++)
                for (int y = -12; y <= 12; y++)
                    g.AtRef(x, y) = new GuardBreachCell { Kind = GuardBreachCellKind.Blocked };
            for (int x = -2; x <= 1; x++)
                for (int y = -2; y <= 2; y++)
                    g.AtRef(x, y) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
            for (int x = 3; x <= 5; x++)
                for (int y = -1; y <= 1; y++)
                    g.AtRef(x, y) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
            g.AtRef(2, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.BaseWall, Hits = 1, WallObjId = 301 };
            g.AtRef(-3, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.NaturalWall, Hits = 1, WallObjId = 300 };
            if (touchBorder)
            {
                for (int x = -12; x <= -4; x++) g.AtRef(x, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
            }
            else
            {
                g.AtRef(-4, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
                g.AtRef(-5, 0) = new GuardBreachCell { Kind = blockerBehindNat };
            }
            return g;
        }

        var gBorder = MakeBehindNatural(GuardBreachCellKind.Open, touchBorder: true);
        var gUnknown = MakeBehindNatural(GuardBreachCellKind.Unknown, touchBorder: false);
        var gCdDoor = MakeBehindNatural(GuardBreachCellKind.CooldownDoor, touchBorder: false);
        var gShutDoor = MakeBehindNatural(GuardBreachCellKind.ShutOtherDoor, touchBorder: false);
        C(AIGuardBreach.Plan(gBorder, (0, 0), (4, 0), noReach, true, 0, true, null, P).Kind != GuardWayKind.DigBase
            && AIGuardBreach.Plan(gUnknown, (0, 0), (4, 0), noReach, true, 0, true, null, P).Kind != GuardWayKind.DigBase
            && AIGuardBreach.Plan(gCdDoor, (0, 0), (4, 0), noReach, true, 0, true, null, P).Kind != GuardWayKind.DigBase
            && AIGuardBreach.Plan(gShutDoor, (0, 0), (4, 0), noReach, true, 0, true, null, P).Kind != GuardWayKind.DigBase,
            "GB-C2 H1 real-map 4 scenes: border / Unknown / CooldownDoor / ShutOtherDoor behind natural wall all block DigBase");
    }

    static void Reach49AndMarginBoundaries()
    {
        var P = GuardBreachParams.Default;

        // 1) B4-6 & G6: 3 reach49 door boundary cases (same failed door blocked; unrelated failed door keeps valid door with FirstDoor; long Open + short DoorAlt picks DoorAlt & obeys cooldown).
        var blockedLocal = OpenGrid();
        FillWallBox(blockedLocal, 3, -2, 6, 2, GuardBreachCellKind.Blocked);
        // Same failed door blocked:
        var rSame = new GuardReach49Hint { Kind = ReachKind.Door, Steps = 16, Door = (10, 0) };
        var pSameBlocked = AIGuardBreach.Plan(blockedLocal, (0, 0), (4, 0), rSame, canDig: false, 0, true, d => d == (10, 0), P);
        C(pSameBlocked.Kind == GuardWayKind.None, "GB-C2 B4-6 (1): cooldown on reach49.door blocks that door candidate");

        // Unrelated failed door keeps valid reach49.door and carries FirstDoor:
        var pOtherOk = AIGuardBreach.Plan(blockedLocal, (0, 0), (4, 0), rSame, canDig: false, 0, true, d => d == (-5, 5), P);
        C(pOtherOk.Kind == GuardWayKind.Door && pOtherOk.FirstDoor == (10, 0),
            "GB-C2 B4-6 (2): unrelated failed door preserves valid reach49.door and passes FirstDoor");

        // Long Open (40 steps ~ 6.84s) + short DoorAlt (14 steps + 1.0s = 3.28s): picks DoorAlt with FirstDoor; if DoorAlt is on cooldown, falls back to Open!
        var rCoexist = new GuardReach49Hint { Kind = ReachKind.Open, Steps = 40, HasDoorAlt = true, DoorAltSteps = 14, DoorAltTile = (8, 2) };
        var pAltWins = AIGuardBreach.Plan(blockedLocal, (0, 0), (4, 0), rCoexist, canDig: false, 0, true, _ => false, P);
        var pAltCd = AIGuardBreach.Plan(blockedLocal, (0, 0), (4, 0), rCoexist, canDig: false, 0, true, d => d == (8, 2), P);
        C(pAltWins.Kind == GuardWayKind.Door && pAltWins.FirstDoor == (8, 2) && pAltCd.Kind == GuardWayKind.Open,
            "GB-C2 B4-6/G6 (3): short DoorAlt beats long Open and carries FirstDoor, while DoorAlt cooldown falls back to Open");

        // 2) G6: Local Pass A at ~7s must NOT shadow a shorter 49x49 DoorAlt at ~3.3s!
        var longLocal = OpenGrid();
        // Force a 36-tile local open U-detour around (0,0) -> (4,0) (~6.3s), while DoorAlt is 14 steps (~3.28s).
        for (int y = -10; y <= 10; y++) longLocal.AtRef(2, y) = new GuardBreachCell { Kind = GuardBreachCellKind.Blocked };
        longLocal.AtRef(2, 11) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
        var pShorter49 = AIGuardBreach.Plan(longLocal, (0, 0), (4, 0), rCoexist, canDig: false, 0, true, _ => false, P);
        C(pShorter49.Kind == GuardWayKind.Door && pShorter49.FirstDoor == (8, 2),
            "GB-C2 G6: longer local Pass A (<10s) does not shadow shorter 49x49 door candidate");

        // 3) H1 0.5s natural-dig margin boundary:
        // Direct natural wall at (2,0) between (0,0) and (4,0): stand=(3,0), 3 steps + swap(0.7) + 1 hit(0.5) = 3/5.7 + 1.2 = 1.726s.
        // Detour of 12 steps = 12/5.7 = 2.105s (faster by 0.379s < 0.5s -> Open!).
        // Detour of 14 steps = 14/5.7 = 2.456s (faster by 0.730s > 0.5s -> DigNatural!).
        var gNat = OpenGrid();
        for (int y = -12; y <= 12; y++) gNat.AtRef(2, y) = new GuardBreachCell { Kind = GuardBreachCellKind.Blocked };
        gNat.AtRef(2, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.NaturalWall, Hits = 1, WallObjId = 300 };
        var pMarginOpen = AIGuardBreach.Plan(gNat, (0, 0), (4, 0), new GuardReach49Hint { Kind = ReachKind.Open, Steps = 13 }, canDig: true, 0, true, null, P);
        var pMarginDig = AIGuardBreach.Plan(gNat, (0, 0), (4, 0), new GuardReach49Hint { Kind = ReachKind.Open, Steps = 15 }, canDig: true, 0, true, null, P);
        C(pMarginOpen.Kind == GuardWayKind.Open && pMarginDig.Kind == GuardWayKind.DigNatural && pMarginDig.Walls.Count == 1,
            "GB-C2 H1 margin: 0.38s savings takes Open, 0.73s savings (>0.5s) takes DigNatural");
    }

    static void DebtAndCooldownRules()
    {
        var P = GuardBreachParams.Default;
        C(AIGuardBreach.ShouldRecordBaseDebt(true, true, true, false, false)
            && !AIGuardBreach.ShouldRecordBaseDebt(false, true, true, false, false)
            && !AIGuardBreach.ShouldRecordBaseDebt(true, false, true, false, false)
            && !AIGuardBreach.ShouldRecordBaseDebt(true, true, false, false, false)
            && !AIGuardBreach.ShouldRecordBaseDebt(true, true, true, true, false)
            && !AIGuardBreach.ShouldRecordBaseDebt(true, true, true, false, true),
            "GB-C2 ShouldRecordBaseDebt: requires all 5 attribution/load/destroy/unsettled predicates");

        var cd = new GuardBreachCooldowns();
        cd.RecordFoeFailure(77, 10f, P, out bool r1);
        C(!r1 && !cd.IsFoeBlocked(77, 10f), "GB-C2 Cooldown: 1st failure does not block or report");
        cd.RecordFoeFailure(77, 11f, P, out bool r2);
        C(r2 && cd.IsFoeBlocked(77, 40.9f) && !cd.IsFoeBlocked(77, 41.0f), "GB-C2 Cooldown: 2nd failure blocks 30s and reports once");
        // After expiry, counter resets so next failure is #1 again.
        cd.RecordFoeFailure(77, 42f, P, out bool r3);
        C(!r3 && !cd.IsFoeBlocked(77, 42f), "GB-C2 Cooldown: expiry resets failure counter");
        cd.RecordFoeFailure(77, 43f, P, out bool r4);
        C(r4 && cd.IsFoeBlocked(77, 44f), "GB-C2 Cooldown: 2nd failure after reset blocks and reports again");
        cd.ClearFoe(77);
        C(!cd.IsFoeBlocked(77, 44f), "GB-C2 Cooldown: ClearFoe removes block immediately");
    }

    static string SrcPath(string rel)
        => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts", rel));

    static void PendingQueueAndC3Wiring()
    {
        // 1. G1 PendingBaseWallQueue: 1 reservation per (world, who, fight, x, y), cap 8 eviction + budget return,
        // 30s TTL eviction + budget return, world switch drop + budget return, and late settlement does not mutate a new fight's counters.
        var q = new PendingBaseWallQueue();
        int reserved = 0, dug = 0, activeFight = 10;
        void Adjust(string who, int fightN, int rDelta, int dDelta)
        {
            if (fightN != activeFight) return;
            reserved = Math.Max(0, reserved + rDelta);
            dug = Math.Max(0, dug + dDelta);
        }

        bool e1 = q.Enqueue("W1", "ai1", 10, 3, 4, 301, 100f, out var ev1);
        if (e1) reserved++;
        bool eDup = q.Enqueue("W1", "ai1", 10, 3, 4, 301, 101f, out _);
        if (eDup) reserved++;
        C(e1 && !eDup && ev1 == null && reserved == 1 && q.Count == 1,
            "GB-C3 G1 PendingQueue: duplicate (world,who,fight,x,y) is rejected with single reservation");

        // Insert 8 more for same member -> 9th evicts oldest (3,4) and returns its reservation
        PendingBaseWallCheck evicted = null;
        for (int k = 1; k <= 8; k++)
        {
            if (q.Enqueue("W1", "ai1", 10, 10 + k, 4, 301, 100f + k, out var ev))
            {
                reserved++;
                if (ev != null) { evicted = ev; Adjust(ev.Who, ev.FightN, -1, 0); }
            }
        }
        C(evicted != null && evicted.X == 3 && evicted.Y == 4 && q.Count == 8 && reserved == 8,
            "GB-C3 G1 PendingQueue: 9th insertion evicts oldest entry and returns its reservation");

        // Unloaded chunk keeps waiting; loaded missing wall settles & adjusts budget for active fight
        int settledMissing = 0;
        q.Drain("W1", 110f,
            (x, y) => x == 11 ? (true, true, false) : (true, false, false),
            (it, why) => Adjust(it.Who, it.FightN, -1, 0),
            (it, hasWall) => { Adjust(it.Who, it.FightN, -1, hasWall ? 0 : 1); if (!hasWall) settledMissing++; });
        C(settledMissing == 1 && reserved == 7 && dug == 1 && q.Count == 7,
            "GB-C3 G1 PendingQueue: loaded missing wall settles once, decrements reserved and increments dug");

        // Advance to a new fight (#11): late settlement of fight #10 must NOT mutate fight #11 counters
        activeFight = 11; reserved = 0; dug = 0;
        int lateMissing = 0;
        q.Drain("W1", 115f,
            (x, y) => x == 12 ? (true, true, false) : (true, false, false),
            (it, why) => Adjust(it.Who, it.FightN, -1, 0),
            (it, hasWall) => { Adjust(it.Who, it.FightN, -1, hasWall ? 0 : 1); if (!hasWall) lateMissing++; });
        C(lateMissing == 1 && reserved == 0 && dug == 0 && q.Count == 6,
            "GB-C3 G1 PendingQueue: late settlement of prior fight records debt without mutating new fight counters");

        // World change drops remaining W1 entries without reading W2 tiles
        int tileReads = 0, droppedWorld = 0;
        q.Drain("W2", 120f,
            (x, y) => { tileReads++; return (true, true, false); },
            (it, why) => { if (why == "world-changed") droppedWorld++; },
            (it, hasWall) => { });
        C(tileReads == 0 && droppedWorld == 6 && q.Count == 0,
            "GB-C3 G1 PendingQueue: world change drops entries with 0 tile reads in new world");

        // 30s TTL expiry drops and returns reservation
        activeFight = 12; reserved = 0; dug = 0;
        if (q.Enqueue("W2", "ai1", 12, 5, 5, 301, 200f, out _)) reserved++;
        int droppedTtl = 0;
        q.Drain("W2", 230.1f,
            (x, y) => (true, false, false),
            (it, why) => { if (why == "ttl-30s") { droppedTtl++; Adjust(it.Who, it.FightN, -1, 0); } },
            (it, hasWall) => { });
        C(droppedTtl == 1 && reserved == 0 && q.Count == 0,
            "GB-C3 G1 PendingQueue: 30s TTL drops unresolved entry and returns reservation");

        // 2. ReachDoorAlt returns shorter door path even when ReachOf returns Open
        var gg = GuardGrid.Make(-6, -6, 13, GuardCell.Open);
        for (int y = -5; y <= 5; y++) gg.cell[(3 - gg.loX) * gg.n + (y - gg.loY)] = GuardCell.Closed;
        gg.cell[(3 - gg.loX) * gg.n + (0 - gg.loY)] = GuardCell.OwnDoor;
        var rm = AIBaseGuard.Reach(gg, (0, 0), null);
        var ro = AIBaseGuard.ReachOf(rm, (5, 0));
        bool hasAlt = AIBaseGuard.ReachDoorAlt(rm, (5, 0), out int altSteps, out var altDoor);
        C(ro.kind == ReachKind.Open && ro.steps > 10 && hasAlt && altSteps == 5 && altDoor == (3, 0),
            "GB-C3 ReachDoorAlt: exposes short door path (5 steps via (3,0)) alongside long Open path");

        // 3. CombatScriptState GuardBaseWallsDug / GuardBaseWallsReserved reset on new fight, preserved on same FightN
        var st = new CombatScriptState(1);
        st.BeginFight(1, 10f);
        st.GuardBaseWallsDug = 1; st.GuardBaseWallsReserved = 1;
        bool sameFight = st.BeginFight(1, 11f);
        bool keptSame = !sameFight && st.GuardBaseWallsDug == 1 && st.GuardBaseWallsReserved == 1;
        bool newFight = st.BeginFight(2, 12f);
        C(keptSame && newFight && st.GuardBaseWallsDug == 0 && st.GuardBaseWallsReserved == 0,
            "GB-C3 CombatScriptState: GuardBaseWallsDug/Reserved preserved on same FightN and reset on new FightN");

        // 4. CombatCloseoutScene GuardPlan transfer via real CombatScriptAssignGuardTake & V4 promotion clear
        {
            var w = new CombatCloseoutScene.World();
            var pl = new CombatCloseoutScene.Entity { Index = 1, Version = 1 };
            var foeA = new CombatCloseoutScene.Entity { Index = 10, Version = 1 };
            var run = new CombatCloseoutScene.CombatScriptRun();
            run.St.BeginFight(21, 0f);
            CombatCloseoutScene.AIBrain.ResetBrain(run);
            var plan = new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (3, 0) };
            CombatCloseoutScene.AIBrain.AssignGuardTake(w, pl, run, foeA,
                new CombatThreatInfo { Boss = false, Melee = true },
                new CombatCloseoutScene.CombatGuardEval { UseRanged = false, ArmSlot = 2, BreachPlan = plan });
            bool planAssigned = ReferenceEquals(run.GuardPlan, plan);
            run.St.InCharge = true;
            run.MineFoes.Add(new CombatCloseoutScene.Entity { Index = 20, Version = 1 });
            CombatCloseoutScene.AIBrain.ObserveGuardPromote(w, pl, new CombatCloseoutScene.AICombatSense.Reads(), run, taking: false, now: 1f);
            C(planAssigned && run.GuardPlan == null && !run.St.GuardOnly,
                "GB-C3 GuardPlan handoff: assigned on guard take and cleared on self-defence promotion");
        }

        // 5. C3 source wiring checks (PeekPick Sledge exclusion, V4 sense/reach/skill, PendingBaseWallBook DisposeAll + Brain drain)
        string arms = File.ReadAllText(SrcPath("AICombatArms.cs"));
        string sense = File.ReadAllText(SrcPath("AICombatSense.cs"));
        string rules = File.ReadAllText(SrcPath("AICombatRules.cs"));
        string brain = File.ReadAllText(SrcPath("AIBrain.CombatScript.cs"));
        string skill = File.ReadAllText(SrcPath("AICombatScriptSkill.cs"));
        string mod = File.ReadAllText(SrcPath("AIPlayerSpikeMod.cs"));
        string loop = File.ReadAllText(SrcPath("AIBrain.Loop.cs"));
        string baseWalls = File.ReadAllText(SrcPath("AIBrain.BaseWalls.cs"));
        C(arms.Contains("internal static bool PeekPick(") && arms.Contains("AIGuardBreach.CanUseToolForBreach(")
            && sense.Contains("!AIBrain.CombatScriptIsGuarding(ents[i])")
            && rules.Contains("bool recheckWhileGuarding)") && rules.Contains("AIGuardBreach.Plan(")
            && brain.Contains("new CombatScriptSkill(st, why, st.GuardOnly ? run.GuardPlan : null)")
            && brain.Contains("PendingBaseWallBook.Drain(server, now)")
            && skill.Contains("public CombatScriptSkill(CombatScriptState st, string why, GuardBreachPlan guardPlan = null)")
            && mod.Contains("PendingBaseWallBook.ClearAll(reason);")
            && loop.Contains("PendingBaseWallBook.Drain(server, now)")
            && baseWalls.Contains("internal static class PendingBaseWallBook"),
            "GB-C3 wiring: PeekPick, V4 sense/reach/skill, EvaluateGuardHelp overload, GuardPlan handoff, PendingBaseWallBook single owner");
    }

    static void GuardApproachC4Tests()
    {
        // Helper to build a live GuardApproachScene harness with a controllable 1-wall or door+wall plan.
        GuardApproachScene.Unity.Entities.World NewWorld(int pickSlot = 2, GuardApproachScene.ObjectID pickId = GuardApproachScene.ObjectID.CopperMiningPick, int pickVar = 0, GuardApproachScene.ObjectID eqId = GuardApproachScene.ObjectID.CopperMiningPick, int eqSlot = 2, int eqVar = 0)
        {
            var w = new GuardApproachScene.Unity.Entities.World();
            for (int i = 0; i < 10; i++)
                w.EntityManager.Inventory.Add(new GuardApproachScene.Unity.Entities.ContainedObjectsBuffer());
            w.EntityManager.Inventory[0] = new GuardApproachScene.Unity.Entities.ContainedObjectsBuffer
            {
                objectID = GuardApproachScene.ObjectID.TinSword,
                objectData = new GuardApproachScene.Unity.Entities.ContainedObjectData { objectID = GuardApproachScene.ObjectID.TinSword },
            };
            if (pickSlot >= 0 && pickSlot < 10)
            {
                w.EntityManager.Inventory[pickSlot] = new GuardApproachScene.Unity.Entities.ContainedObjectsBuffer
                {
                    objectID = pickId, variation = pickVar,
                    objectData = new GuardApproachScene.Unity.Entities.ContainedObjectData { objectID = pickId, variation = pickVar },
                };
            }
            w.EntityManager.Equipped = new GuardApproachScene.Unity.Entities.EquippedObjectCD
            {
                equippedSlotIndex = eqSlot,
                containedObject = new GuardApproachScene.Unity.Entities.ContainedObjectData { objectID = eqId, variation = eqVar },
            };
            GuardApproachScene.AIBody.HeldSlotValue = eqSlot;
            return w;
        }

        // 1. K2: Valid server-tick buffer write & claim window opened strictly from send time (not observe time)
        {
            var wSup = new SwungBaseWallRecord { WorldId = "W1", Who = "ai", FightN = 1, X = 2, Y = 3, WallObjId = 301 };
            AIGuardBreachAttribution.ArmSend(wSup, currentPrimaryEmitSeq: 10, currentSwingSeq: 5);
            // Invalid tick (0) -> PrimaryEmitSeq unchanged -> ObserveEmit false -> 0 debt
            GuardApproachScene.AIBody.Reset();
            GuardApproachScene.AIBody.PrimaryEmitSeq = 10;
            GuardApproachScene.AIBody.NoteEmittedPrimary(primaryHeld: true, serverTick: 0, now: 10.00f);
            bool emittedInvalid = AIGuardBreachAttribution.ObserveEmit(wSup, GuardApproachScene.AIBody.PrimaryEmitSeq, GuardApproachScene.AIBody.PrimaryEmitAt);
            var outSup = AIGuardBreachAttribution.Evaluate(wSup, "W1", currentSwingSeq: 6, now: 10.05f, forceFinalize: false, tileLoaded: true, tileHasWall: false);

            // Valid tick 100 written at t=10.00, observed late at t=10.30 -> window ends at 10.45 (NOT 10.75!), same tick duplicate ignored
            var wSend = new SwungBaseWallRecord { WorldId = "W1", Who = "ai", FightN = 1, X = 2, Y = 3, WallObjId = 301 };
            AIGuardBreachAttribution.ArmSend(wSend, currentPrimaryEmitSeq: 10, currentSwingSeq: 5);
            GuardApproachScene.AIBody.NoteEmittedPrimary(primaryHeld: true, serverTick: 100, now: 10.00f);
            GuardApproachScene.AIBody.NoteEmittedPrimary(primaryHeld: true, serverTick: 100, now: 10.20f); // duplicate tick ignored
            bool emittedOk = AIGuardBreachAttribution.ObserveEmit(wSend, GuardApproachScene.AIBody.PrimaryEmitSeq, GuardApproachScene.AIBody.PrimaryEmitAt);
            var at1044 = AIGuardBreachAttribution.Evaluate(wSend, "W1", currentSwingSeq: 6, now: 10.44f, forceFinalize: false, tileLoaded: true, tileHasWall: false);
            var at1046 = AIGuardBreachAttribution.Evaluate(wSend, "W1", currentSwingSeq: 6, now: 10.46f, forceFinalize: false, tileLoaded: true, tileHasWall: false);
            C(!emittedInvalid && outSup == BaseWallSettleOutcome.ClearNoDebt
                && GuardApproachScene.AIBody.PrimaryEmitSeq == 11 && emittedOk
                && Math.Abs(wSend.ClaimWindowUntil - 10.45f) < 1e-4f
                && at1044 == BaseWallSettleOutcome.RecordDebt && at1046 == BaseWallSettleOutcome.ClearNoDebt,
                "GB-C4 K2: invalid/duplicate server ticks ignored; 0.45s claim window anchored to actual buffer write time");
        }

        // 2. K3: 1-hit base-wall break with 1-frame SwingSeq lag + forced exit/death -> PendingBaseWallBook -> Drain settles 1/1/1
        {
            GuardApproachScene.AIBrain.ResetAll();
            var w = NewWorld(pickSlot: 2, eqSlot: 2);
            var pl = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var foeE = new GuardApproachScene.Unity.Entities.Entity { Index = 10, Version = 1 };
            var st = new CombatScriptState(1); st.BeginFight(71, 10f);
            GuardApproachScene.AIBrain.JoinGuard(st, new CombatEntityKey(10, 1)); st.MeleeSlot = 0; st.HeldId = 10;
            GuardApproachScene.AIBrain.ActiveCombatState = st;
            var plan = new GuardBreachPlan { Kind = GuardWayKind.DigBase, EstimatedSeconds = 2f, GoalStand = (2, 0) };
            plan.Walls.Add(new GuardBreachWall { X = 1, Y = 0, StandX = 0, StandY = 0, WallObjId = (int)GuardApproachScene.ObjectID.WallStoneBlock, Tileset = 5, IsBaseWall = true });
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            GuardApproachScene.AIEdge.ProtectedWall = true;

            var sk = new GuardApproachScene.CombatScriptSkill(st, plan);
            sk.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            var foe = new GuardApproachScene.AICombatSense.Foe { E = foeE, Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f };
            var sense = new GuardApproachScene.AICombatSense.Reads { Me = new Unity.Mathematics.float3(0f, 0f, 0f) }; sense.All.Add(foe);

            // Frame 1: arrives, equips pick (already equipped), swings with primary=true, aim=true
            bool handled = sk.RunApproachTick(w, pl, 10.0f, sense, foe, default, out var bi1);
            // Valid buffer write at t=10.00
            GuardApproachScene.AIBody.NoteEmittedPrimary(bi1.primary, serverTick: 500, now: 10.0f);
            // Frame 2: AI dies / forced Cleanup while SwingSeq has NOT incremented yet (1-frame lag)!
            sk.RunCleanup(w, 10.05f);
            bool handedOff = GuardApproachScene.PendingBaseWallBook.Count == 1 && st.GuardBaseWallsReserved == 1 && st.GuardBaseWallsDug == 0 && DigFillDebt.Of("ai").Count == 0;
            // Frame 3: SwingSeq arrives and wall is now gone -> verbatim PendingBaseWallBook.Drain settles 1/1/1!
            GuardApproachScene.AIMotion.SwingSeq = 1;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = false };
            GuardApproachScene.PendingBaseWallBook.Drain(w, 10.10f);
            var savedJson = DigFillDebtBookData.FromLive().Write();
            bool settled111 = GuardApproachScene.PendingBaseWallBook.Count == 0 && st.GuardBaseWallsReserved == 0 && st.GuardBaseWallsDug == 1
                && DigFillDebt.Of("ai").Count == 1 && savedJson.Contains("[\"ai\",1,0,");

            // Negative control A: window expires without SwingSeq increment -> 0 debt, reservation returned
            GuardApproachScene.AIBrain.ResetAll();
            var st2 = new CombatScriptState(2); st2.BeginFight(72, 20f); st2.GuardOnly = true; st2.MeleeSlot = 0;
            GuardApproachScene.AIBrain.ActiveCombatState = st2;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            GuardApproachScene.AIEdge.ProtectedWall = true;
            var sk2 = new GuardApproachScene.CombatScriptSkill(st2, plan); sk2.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            sk2.RunApproachTick(w, pl, 20.0f, sense, foe, default, out var bi2);
            GuardApproachScene.AIBody.NoteEmittedPrimary(bi2.primary, serverTick: 600, now: 20.0f);
            sk2.RunCleanup(w, 20.05f);
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = false };
            GuardApproachScene.PendingBaseWallBook.Drain(w, 20.50f); // past 20.45 claim window, SwingSeq still 0
            bool expiredZero = GuardApproachScene.PendingBaseWallBook.Count == 0 && st2.GuardBaseWallsReserved == 0 && st2.GuardBaseWallsDug == 0 && DigFillDebt.Of("ai").Count == 0;

            // Negative control B (N1): SwingSeq increments AFTER claim window expires + wall destroyed by someone else -> 0 debt, 0 dug, reservation returned (1->0)
            GuardApproachScene.AIBrain.ResetAll();
            var st3 = new CombatScriptState(3); st3.BeginFight(73, 30f); st3.GuardOnly = true; st3.MeleeSlot = 0;
            GuardApproachScene.AIBrain.ActiveCombatState = st3;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            GuardApproachScene.AIEdge.ProtectedWall = true;
            var sk3 = new GuardApproachScene.CombatScriptSkill(st3, plan); sk3.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            sk3.RunApproachTick(w, pl, 30.0f, sense, foe, default, out var bi3);
            GuardApproachScene.AIBody.NoteEmittedPrimary(bi3.primary, serverTick: 700, now: 30.0f);
            sk3.RunCleanup(w, 30.05f);
            bool lateReserved1 = GuardApproachScene.PendingBaseWallBook.Count == 1 && st3.GuardBaseWallsReserved == 1;
            GuardApproachScene.AIMotion.SwingSeq = 1; // unrelated swing observed outside 30.45 claim window
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = false }; // broken by someone else
            GuardApproachScene.PendingBaseWallBook.Drain(w, 30.50f);
            bool lateSwingRejected = lateReserved1
                && GuardApproachScene.PendingBaseWallBook.Count == 0
                && st3.GuardBaseWallsReserved == 0
                && st3.GuardBaseWallsDug == 0
                && DigFillDebt.Of("ai").Count == 0;

            C(handled && bi1.primary && bi1.aim && handedOff && settled111 && expiredZero && lateSwingRejected,
                $"GB-C4 K3/N1: forced death/cleanup preserves in-window lagged swing (1/1/1); unswung expiry & out-of-window swing+external break clear 0/0/0 with reservation return (ho={handedOff} s111={settled111} exp0={expiredZero} lateRej={lateSwingRejected})");
        }

        // 3. K4: Mixed door->wall vs wall->door segment mustPassDoor ordering (Plan + Executor)
        {
            // (a) Door(1,0) -> NaturalWall(2,0) -> Enemy(3,0)
            var gDW = new GuardBreachGrid(0, 0, 4);
            for (int x = -4; x <= 4; x++) for (int y = -4; y <= 4; y++) gDW.AtRef(x, y) = new GuardBreachCell { Kind = GuardBreachCellKind.Blocked };
            gDW.AtRef(0, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
            gDW.AtRef(1, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.PassDoor, IsBaseDoor = true };
            gDW.AtRef(2, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.NaturalWall, WallObjId = 300, Tileset = 1, Hits = 2 };
            gDW.AtRef(3, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
            var planDW = AIGuardBreach.Plan(gDW, (0, 0), (3, 0), new GuardReach49Hint { Kind = ReachKind.None }, canDig: true, baseWallsUsedOrReserved: 0, debtBookWritable: true);

            // (b) NaturalWall(1,0) -> Door(2,0) -> Enemy(3,0)
            var gWD = new GuardBreachGrid(0, 0, 4);
            for (int x = -4; x <= 4; x++) for (int y = -4; y <= 4; y++) gWD.AtRef(x, y) = new GuardBreachCell { Kind = GuardBreachCellKind.Blocked };
            gWD.AtRef(0, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
            gWD.AtRef(1, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.NaturalWall, WallObjId = 300, Tileset = 1, Hits = 2 };
            gWD.AtRef(2, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.PassDoor, IsBaseDoor = true };
            gWD.AtRef(3, 0) = new GuardBreachCell { Kind = GuardBreachCellKind.Open };
            var planWD = AIGuardBreach.Plan(gWD, (0, 0), (3, 0), new GuardReach49Hint { Kind = ReachKind.None }, canDig: true, baseWallsUsedOrReserved: 0, debtBookWritable: true);

            // Run executor on door->wall (planDW): before door (1,0) is in DoorsDone, mustPassDoor=(1,0) locks wall strike (primary=false);
            // once door (1,0) finishes (_doorsDone), player reaches stand (1,0) and first swing (primary=true) fires at wall (2,0);
            // after wall breaks, post-wall walk toward enemy (3,0) has mustPassDoor == null.
            GuardApproachScene.AIBrain.ResetAll();
            var wDW = NewWorld(pickSlot: 2, eqSlot: 2);
            var plDW = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var foeDWE = new GuardApproachScene.Unity.Entities.Entity { Index = 14, Version = 1 };
            var stDW = new CombatScriptState(30); stDW.BeginFight(730, 1f); GuardApproachScene.AIBrain.JoinGuard(stDW, new CombatEntityKey(14, 1)); stDW.MeleeSlot = 0;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(2, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 1 } };
            GuardApproachScene.AIWallData.WallObj = GuardApproachScene.ObjectID.WallDirtBlock;
            var skDW = new GuardApproachScene.CombatScriptSkill(stDW, planDW);
            skDW.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived; // would arrive immediately unless mustPassDoor locks it
            var foeDW = new GuardApproachScene.AICombatSense.Foe { E = foeDWE, Pos = new Unity.Mathematics.float3(3f, 0f, 0f), Dist = 3f };
            var senseDW0 = new GuardApproachScene.AICombatSense.Reads { Me = new Unity.Mathematics.float3(0f, 0f, 0f) }; senseDW0.All.Add(foeDW);
            skDW.RunApproachTick(wDW, plDW, 1.0f, senseDW0, foeDW, default, out var preDoorDW);
            bool dwLockedBeforeDoor = skDW.WalkDriver.LastMustPassDoor.HasValue
                && skDW.WalkDriver.LastMustPassDoor.Value.x == 1 && skDW.WalkDriver.LastMustPassDoor.Value.y == 0
                && !preDoorDW.primary && skDW.PhaseCode == 1;
            // Door (1,0) is now Done (_doorsDone) and body moved to stand (1,0) -> reaches wall (2,0) and emits first strike!
            skDW.WalkDriver.DoorsDone.Add(new Unity.Mathematics.int2(1, 0));
            var senseDW1 = new GuardApproachScene.AICombatSense.Reads { Me = new Unity.Mathematics.float3(1f, 0f, 0f) }; senseDW1.All.Add(foeDW);
            skDW.RunApproachTick(wDW, plDW, 1.2f, senseDW1, foeDW, default, out var swingDW);
            bool dwSwingAfterDoor = swingDW.primary && swingDW.aim && swingDW.slot == 2;
            // Break wall (2,0) -> advances to post-wall walk toward enemy with mustPassDoor == null
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(2, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = false };
            skDW.RunApproachTick(wDW, plDW, 1.3f, senseDW1, foeDW, default, out _);
            bool dwPostNoDoor = !skDW.WalkDriver.LastMustPassDoor.HasValue;

            // Run executor on wall->door (planWD): first walk segment to wall must have mustPassDoor == null; after wall breaks, post-wall walk sets mustPassDoor == (2,0)
            GuardApproachScene.AIBrain.ResetAll();
            var w = NewWorld(pickSlot: 2, eqSlot: 2);
            var pl = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var foeE = new GuardApproachScene.Unity.Entities.Entity { Index = 11, Version = 1 };
            var st = new CombatScriptState(3); st.BeginFight(73, 1f); GuardApproachScene.AIBrain.JoinGuard(st, new CombatEntityKey(11, 1)); st.MeleeSlot = 0;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 1 } };
            GuardApproachScene.AIWallData.WallObj = GuardApproachScene.ObjectID.WallDirtBlock;
            var skWD = new GuardApproachScene.CombatScriptSkill(st, planWD);
            skWD.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Moving;
            var foe = new GuardApproachScene.AICombatSense.Foe { E = foeE, Pos = new Unity.Mathematics.float3(3f, 0f, 0f), Dist = 3f };
            var sense = new GuardApproachScene.AICombatSense.Reads { Me = new Unity.Mathematics.float3(0f, 0f, 0f) }; sense.All.Add(foe);
            skWD.RunApproachTick(w, pl, 1.0f, sense, foe, default, out _);
            bool seg1NoDoor = !skWD.WalkDriver.LastMustPassDoor.HasValue;
            skWD.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            skWD.RunApproachTick(w, pl, 1.1f, sense, foe, default, out var swingWD);
            // Break wall -> executor advances to walk toward enemy with mustPassDoor == (2,0)
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = false };
            skWD.RunApproachTick(w, pl, 1.2f, sense, foe, default, out _);
            bool seg2HasDoor = skWD.WalkDriver.LastMustPassDoor.HasValue && skWD.WalkDriver.LastMustPassDoor.Value.x == 2 && skWD.WalkDriver.LastMustPassDoor.Value.y == 0;

            C(planDW.Walls.Count == 1 && planDW.Walls[0].DoorBefore == (1, 0) && !planDW.DoorAfterLastWall.HasValue
                && dwLockedBeforeDoor && dwSwingAfterDoor && dwPostNoDoor
                && planWD.Walls.Count == 1 && !planWD.Walls[0].DoorBefore.HasValue && planWD.DoorAfterLastWall == (2, 0)
                && seg1NoDoor && swingWD.primary && seg2HasDoor,
                "GB-C4 K4: Door->Wall locks primary until door (1,0) Done then swings wall (2,0) with post mustPassDoor=null; Wall->Door swings wall first then binds DoorAfterLastWall=(2,0)");
        }

        // 4. K5 + K6 + K7 + K8 + KT: 4-direction aim/hit-tile + EquippedObjectCD mismatch + Eat preservation + TookHand restore + 10s replan cap + 7-point recheck mutations
        {
            // K5/N4: 4 cardinal directions all hit target tile when server orientation aligns; opposite server orientation blocked
            bool all4Ok = AIGuardBreach.SwingHitsTargetTile(0f, 0f, 1f, 0f, 1f, 0f, 1, 0)
                && AIGuardBreach.SwingHitsTargetTile(0f, 0f, -1f, 0f, -1f, 0f, -1, 0)
                && AIGuardBreach.SwingHitsTargetTile(0f, 0f, 0f, 1f, 0f, 1f, 0, 1)
                && AIGuardBreach.SwingHitsTargetTile(0f, 0f, 0f, -1f, 0f, -1f, 0, -1)
                && !AIGuardBreach.SwingHitsTargetTile(0f, 0f, 1f, 0f, -1f, 0f, 1, 0)
                && !AIGuardBreach.SwingHitsTargetTile(-0.6f, 0f, 1f, 0f, 1f, 0f, 1, 0);

            // N4 Executor: across all 4 cardinal directions, opposite server AnimationOrientationCD -> primary=false && SwungWall==null;
            // once server orientation aligns with wall -> primary=true && SwungWall armed!
            bool serverOrientAll4Ok = true;
            var dir4Cases = new (int wx, int wy)[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            for (int di = 0; di < dir4Cases.Length; di++)
            {
                var (wx, wy) = dir4Cases[di];
                GuardApproachScene.AIBrain.ResetAll();
                var wOr = NewWorld(pickSlot: 2, eqSlot: 2);
                wOr.EntityManager.HasOrientation = true;
                wOr.EntityManager.Orientation = new GuardApproachScene.Unity.Entities.AnimationOrientationCD
                {
                    facingDirection = new GuardApproachScene.Unity.Entities.DirectionStub
                    {
                        vec3 = new GuardApproachScene.UnityEngine.Vector3(-wx, 0f, -wy),
                    },
                };
                var plOr = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
                var foeOrE = new GuardApproachScene.Unity.Entities.Entity { Index = 12, Version = 1 };
                var stOr = new CombatScriptState((uint)(40 + di)); stOr.BeginFight(740 + di, 1f); GuardApproachScene.AIBrain.JoinGuard(stOr, new CombatEntityKey(12, 1)); stOr.MeleeSlot = 0;
                var pOr = new GuardBreachPlan { Kind = GuardWayKind.DigBase, EstimatedSeconds = 2f, GoalStand = (wx * 2, wy * 2) };
                pOr.Walls.Add(new GuardBreachWall { X = wx, Y = wy, StandX = 0, StandY = 0, WallObjId = (int)GuardApproachScene.ObjectID.WallStoneBlock, Tileset = 5, IsBaseWall = true });
                GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(wx, wy)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
                GuardApproachScene.AIEdge.ProtectedWall = true;
                var skOr = new GuardApproachScene.CombatScriptSkill(stOr, pOr); skOr.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
                var fOr = new GuardApproachScene.AICombatSense.Foe { E = foeOrE, Pos = new Unity.Mathematics.float3(wx * 2f, 0f, wy * 2f), Dist = 2f };
                var sOr = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; sOr.All.Add(fOr);

                // Frame 1: server facing opposite -> turn only (primary=false, SwungWall==null, move=0, face=axisFace)
                skOr.RunApproachTick(wOr, plOr, 1.0f, sOr, fOr, default, out var biTurn);
                bool heldTurn = !biTurn.primary && biTurn.aim && skOr.SwungWall == null
                    && Math.Abs(biTurn.face.x - wx) < 1e-3f && Math.Abs(biTurn.face.y - wy) < 1e-3f
                    && biTurn.move.x == 0f && biTurn.move.y == 0f;

                // Frame 2: server orientation now matches wall -> primary=true & attribution armed
                wOr.EntityManager.Orientation = new GuardApproachScene.Unity.Entities.AnimationOrientationCD
                {
                    facingDirection = new GuardApproachScene.Unity.Entities.DirectionStub
                    {
                        vec3 = new GuardApproachScene.UnityEngine.Vector3(wx, 0f, wy),
                    },
                };
                skOr.RunApproachTick(wOr, plOr, 1.1f, sOr, fOr, default, out var biStrike);
                bool alignedStrike = biStrike.primary && biStrike.aim && skOr.SwungWall != null && skOr.SwungWall.PendingEmitArmed
                    && skOr.SwungWall.X == wx && skOr.SwungWall.Y == wy;
                if (!heldTurn || !alignedStrike) serverOrientAll4Ok = false;
            }

            // K5 EquippedObjectCD mismatch -> primary=false, no attribution armed
            GuardApproachScene.AIBrain.ResetAll();
            var wMis = NewWorld(pickSlot: 2, pickId: GuardApproachScene.ObjectID.CopperMiningPick, eqId: GuardApproachScene.ObjectID.TinSword, eqSlot: 2);
            var pl = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var foeE = new GuardApproachScene.Unity.Entities.Entity { Index = 12, Version = 1 };
            var st = new CombatScriptState(4); st.BeginFight(74, 1f); GuardApproachScene.AIBrain.JoinGuard(st, new CombatEntityKey(12, 1)); st.MeleeSlot = 0;
            var plan1 = new GuardBreachPlan { Kind = GuardWayKind.DigBase, EstimatedSeconds = 2f, GoalStand = (2, 0) };
            plan1.Walls.Add(new GuardBreachWall { X = 1, Y = 0, StandX = 0, StandY = 0, WallObjId = (int)GuardApproachScene.ObjectID.WallStoneBlock, Tileset = 5, IsBaseWall = true });
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            GuardApproachScene.AIEdge.ProtectedWall = true;
            var skMis = new GuardApproachScene.CombatScriptSkill(st, plan1); skMis.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            var foe = new GuardApproachScene.AICombatSense.Foe { E = foeE, Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f };
            var sense = new GuardApproachScene.AICombatSense.Reads { Me = new Unity.Mathematics.float3(0f, 0f, 0f) }; sense.All.Add(foe);
            skMis.RunApproachTick(wMis, pl, 1.0f, sense, foe, default, out var biMis);
            bool eqMismatchSafe = !biMis.primary && skMis.SwungWall == null;

            // K6: Eat active during DigSwing with food in hand -> preserves eat.Slot/secondary, primary=false, 0 wall cooldown, then re-equips pick after eat!
            GuardApproachScene.AIBrain.ResetAll();
            var wEat = NewWorld(pickSlot: 2, eqSlot: 2);
            var stEat = new CombatScriptState(5); stEat.BeginFight(75, 1f); GuardApproachScene.AIBrain.JoinGuard(stEat, new CombatEntityKey(12, 1)); stEat.MeleeSlot = 0;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            GuardApproachScene.AIEdge.ProtectedWall = true;
            var skEat = new GuardApproachScene.CombatScriptSkill(stEat, plan1); skEat.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            skEat.RunApproachTick(wEat, pl, 1.0f, sense, foe, default, out var biPreEat); // enters DigSwing
            // Food now equipped in slot 5 during eat
            wEat.EntityManager.Equipped = new GuardApproachScene.Unity.Entities.EquippedObjectCD { equippedSlotIndex = 5, containedObject = new GuardApproachScene.Unity.Entities.ContainedObjectData { objectID = GuardApproachScene.ObjectID.None } };
            GuardApproachScene.AIBody.HeldSlotValue = 5;
            skEat.RunApproachTick(wEat, pl, 3.0f, sense, foe, new GuardApproachScene.EatOut { Active = true, Slot = 5, Secondary = true }, out var biEat);
            bool eatPreserved = biPreEat.primary && biEat.slot == 5 && biEat.secondary && !biEat.primary && biEat.usePress == 0
                && !GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.IsWallBlocked((1, 0), 3.0f) && skEat.GuardFails == 0;
            // Eat finishes while slot 5 still held -> transitions back to DigEquip (requests slot 2, primary=false, no wall block)
            skEat.RunApproachTick(wEat, pl, 3.1f, sense, foe, default, out var biReequip);
            bool reequipOk = biReequip.slot == 2 && !biReequip.primary && skEat.GuardFails == 0;

            // K7: Promotion without taking hand -> IsRestoringWeapon == false (0 delay); promotion AFTER taking hand -> IsRestoringWeapon == true (slot=WeaponSlot, primary=false)
            GuardApproachScene.AIBrain.ResetAll();
            var wNoHand = NewWorld(pickSlot: 2, eqSlot: 5); // holding unrelated slot 5, never entered DigEquip
            var stNH = new CombatScriptState(6); stNH.BeginFight(76, 1f); GuardApproachScene.AIBrain.JoinGuard(stNH, new CombatEntityKey(12, 1)); stNH.MeleeSlot = 0;
            var skNH = new GuardApproachScene.CombatScriptSkill(stNH, new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 0), GoalStand = (2, 0) });
            skNH.RunApproachTick(wNoHand, pl, 1.0f, sense, foe, default, out _);
            skNH.RunAbort(wNoHand, pl, 1.1f, "자위전 승격", restoreWeapon: true);
            bool noHandNoRestore = !skNH.IsRestoringWeapon && !skNH.RunApproachTick(wNoHand, pl, 1.1f, sense, foe, default, out _);

            skEat.RunAbort(wEat, pl, 3.2f, "자위전 승격", restoreWeapon: true);
            bool tookHandRestores = skEat.IsRestoringWeapon && skEat.RunApproachTick(wEat, pl, 3.2f, sense, foe, default, out var biRest) && biRest.slot == 0 && !biRest.primary;

            // K8: 9s replan preserves original 10s approach start time -> 10.1s fails
            GuardApproachScene.AIBrain.ResetAll();
            var wCap = NewWorld(pickSlot: 2, eqSlot: 0);
            var stCap = new CombatScriptState(7); stCap.BeginFight(77, 10f); GuardApproachScene.AIBrain.JoinGuard(stCap, new CombatEntityKey(12, 1)); stCap.MeleeSlot = 0;
            var doorPlan = new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 0), DoorAfterLastWall = (1, 0), GoalStand = (2, 0) };
            GuardApproachScene.AICombatRules.ReplanFactory = () => new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 1), DoorAfterLastWall = (1, 1), GoalStand = (2, 0) };
            var skCap = new GuardApproachScene.CombatScriptSkill(stCap, doorPlan);
            skCap.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Moving;
            skCap.RunApproachTick(wCap, pl, 10.0f, sense, foe, default, out _);
            // At t=19.0 (9s elapsed), door fails -> replan succeeds
            skCap.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Failed;
            skCap.WalkDriver.FailedDoorTile = new Unity.Mathematics.int2(1, 0);
            skCap.RunApproachTick(wCap, pl, 19.0f, sense, foe, default, out _);
            skCap.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Moving;
            skCap.WalkDriver.FailedDoorTile = null;
            skCap.RunApproachTick(wCap, pl, 19.1f, sense, foe, default, out _);
            // At t=20.1 (10.1s from original 10.0), must fail despite recent replan!
            skCap.RunApproachTick(wCap, pl, 20.1f, sense, foe, default, out _);
            bool capPreserved = skCap.GuardFails == 1 && skCap.LastFail.Contains("10초 초과") && stCap.GuardFoes.Count == 0 && skCap.EndSelfCalls == 0;

            // KT: 7-point pre-swing recheck mutations (immune / explosive / ef.IsDoorSide / live 4-neighbor DoorAt / low mining dmg / budget full / CanWriteFor=false / gradeUpgrade / wallObjChanged / tilesetChanged)
            bool recheckAllBlocked = true;
            string[] recheckCases = { "immune", "explosive", "efDoorSide", "liveDoor4", "lowDmg", "budgetFull", "notWritable", "gradeUpgrade", "wallObjChanged", "tilesetChanged" };
            foreach (var rc in recheckCases)
            {
                GuardApproachScene.AIBrain.ResetAll();
                var wr = NewWorld(pickSlot: 2, eqSlot: 2);
                var str = new CombatScriptState(8); str.BeginFight(78, 1f); GuardApproachScene.AIBrain.JoinGuard(str, new CombatEntityKey(12, 1)); str.MeleeSlot = 0;
                bool isBasePlan = rc != "gradeUpgrade";
                var pr = new GuardBreachPlan { Kind = isBasePlan ? GuardWayKind.DigBase : GuardWayKind.DigNatural, EstimatedSeconds = 2f, GoalStand = (2, 0) };
                pr.Walls.Add(new GuardBreachWall { X = 1, Y = 0, StandX = 0, StandY = 0, WallObjId = (int)GuardApproachScene.ObjectID.WallStoneBlock, Tileset = 5, IsBaseWall = isBasePlan });
                GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell
                {
                    HasWall = true, HasImmune = rc == "immune", Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = rc == "tilesetChanged" ? 9 : 5 },
                };
                if (rc == "explosive") GuardApproachScene.AIWallData.Explosive = true;
                if (rc == "efDoorSide") GuardApproachScene.AIEdge.DoorSideWall = true;
                if (rc == "liveDoor4") GuardApproachScene.AIEdge.LiveDoors[new Unity.Mathematics.int2(1, 1)] = new GuardApproachScene.AIEdge.DoorView { variation = 2 }; // variation 2 = east-west passage -> north-south support wall at (1,0)
                if (rc == "lowDmg") GuardApproachScene.AIWallData.MiningDamage = 5;
                if (rc == "budgetFull") str.GuardBaseWallsDug = 2;
                if (rc == "notWritable") GuardApproachScene.AIDigFillDebtBook.Writable = false;
                if (rc == "gradeUpgrade") GuardApproachScene.AIWayLayer.IsPlacedWall = true;
                if (rc == "wallObjChanged") GuardApproachScene.AIWallData.WallObj = GuardApproachScene.ObjectID.WallDirtBlock;
                var skr = new GuardApproachScene.CombatScriptSkill(str, pr); skr.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
                skr.RunApproachTick(wr, pl, 1.0f, sense, foe, default, out var bir);
                if (bir.primary) recheckAllBlocked = false;
                if ((rc == "wallObjChanged" || rc == "tilesetChanged") && (skr.GuardFails != 1 || !skr.LastFail.Contains("벽 구성 변경")))
                    recheckAllBlocked = false;
            }

            C(all4Ok && serverOrientAll4Ok && eqMismatchSafe && eatPreserved && reequipOk && noHandNoRestore && tookHandRestores && capPreserved && recheckAllBlocked,
                $"GB-C4 K5-K8/N4/KT: 4dir={all4Ok} srvOrient4={serverOrientAll4Ok} eqMis={eqMismatchSafe} eat={eatPreserved}/{reequipOk} restore={noHandNoRestore}/{tookHandRestores} cap10s={capPreserved} recheck={recheckAllBlocked}");
        }

        // 5. K1: All 3 REAL executor failures -> the foe leaves the guard fight, the mode's own end closes it -> the end's suppression -> verbatim
        //    AIBrain.OnSkillEnded. The failed foe is absorbed. An ordinary skill end still schedules preparation.
        {
            // the mode ends by its own rule (3 s with nobody to help against), the skill's Cleanup runs, then OnSkillEnded
            void EndByMode(GuardApproachScene.CombatScriptSkill s, GuardApproachScene.Unity.Entities.World ew, float at)
            {
                GuardApproachScene.AICombatChoices.Observe(ew, false, at, "script");
                GuardApproachScene.AIBrain.SyncCombatModeOff();
                s.Status = GuardApproachScene.SkillStatus.Done;
                s.RunCleanup(ew, at);
                s.RunFailedGuardEnd();
            }
            var pl = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var foeE = new GuardApproachScene.Unity.Entities.Entity { Index = 33, Version = 2 };
            var foe = new GuardApproachScene.AICombatSense.Foe { E = foeE, Name = "SlimeBlob", Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f };
            var sense = new GuardApproachScene.AICombatSense.Reads { Me = new Unity.Mathematics.float3(0f, 0f, 0f) }; sense.All.Add(foe);
            bool all3RealExitsOk = true;
            for (int mode = 0; mode < 3; mode++)
            {
                GuardApproachScene.AIBrain.ResetAll();
                var w = NewWorld(pickSlot: 2, eqSlot: 2);
                for (int attempt = 1; attempt <= 2; attempt++)
                {
                    GuardApproachScene.AICombatChoices.On = true;
                    GuardApproachScene.AIBrain._inCombat = true;
                    var st = new CombatScriptState((uint)(10 + attempt)); st.BeginFight(80 + mode * 10 + attempt, 10f * attempt);
                    GuardApproachScene.AIBrain.JoinGuard(st, new CombatEntityKey(33, 2)); st.MeleeSlot = 0;
                    GuardApproachScene.AIBrain.ActiveCombatState = st;
                    GuardApproachScene.CombatScriptSkill sk;
                    if (mode == 0) // Unopened door failure exit
                    {
                        var p = new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 0), DoorAfterLastWall = (1, 0), GoalStand = (2, 0) };
                        sk = new GuardApproachScene.CombatScriptSkill(st, p);
                        sk.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Failed;
                        sk.WalkDriver.FailedDoorTile = new Unity.Mathematics.int2(1, 0);
                        sk.WalkDriver.FailReason = "문 안 열림";
                        sk.RunApproachTick(w, pl, 10f * attempt, sense, foe, default, out _);
                    }
                    else if (mode == 1) // 10s approach timeout failure exit
                    {
                        var p = new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 0), DoorAfterLastWall = (1, 0), GoalStand = (2, 0) };
                        sk = new GuardApproachScene.CombatScriptSkill(st, p);
                        sk.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Moving;
                        sk.RunApproachTick(w, pl, 10f * attempt, sense, foe, default, out _);
                        sk.RunApproachTick(w, pl, 10f * attempt + 10.5f, sense, foe, default, out _);
                    }
                    else // Dig no-progress failure exit
                    {
                        var p = new GuardBreachPlan { Kind = GuardWayKind.DigNatural, GoalStand = (2, 0) };
                        p.Walls.Add(new GuardBreachWall { X = 1, Y = 0, StandX = 0, StandY = 0, WallObjId = (int)GuardApproachScene.ObjectID.WallStoneBlock, Tileset = 5 });
                        GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
                        sk = new GuardApproachScene.CombatScriptSkill(st, p);
                        sk.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
                        sk.RunApproachTick(w, pl, 10f * attempt, sense, foe, default, out _);
                        sk.RunApproachTick(w, pl, 10f * attempt + 3.0f, sense, foe, default, out _);
                    }
                    if (!GuardApproachScene.AICombatChoices.On || GuardApproachScene.AIBrain.HasPendingGuardSuppress || st.GuardFoes.Count != 0 || !st.GuardOnly) all3RealExitsOk = false;   // the failure itself ends nothing
                    EndByMode(sk, w, 10f * attempt + 40f);
                    if (!GuardApproachScene.AIBrain.HasPendingGuardSuppress) all3RealExitsOk = false;
                    GuardApproachScene.AIBrain.OnSkillEnded(sk, 10f * attempt + 40f);
                    if (GuardApproachScene.AIBrain._needCall) all3RealExitsOk = false;
                }
                bool modeOk = !GuardApproachScene.AICombatChoices.On && !GuardApproachScene.AIBrain._inCombat
                    && !GuardApproachScene.AIBrain._needCall
                    && !GuardApproachScene.AIBrain.HasPendingGuardSuppress
                    && GuardApproachScene.AIBrain._seenEnemies.Contains(foeE)
                    && GuardApproachScene.AIBrain.ReportedUpper.Count == 1 && !GuardApproachScene.AIBrain.ReportedUpper[0].immediate
                    && GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.IsFoeBlocked(new CombatEntityKey(33, 2), 35f);
                if (!modeOk) all3RealExitsOk = false;
            }
            // An ordinary skill end after leaving combat requests a fresh observation.
            GuardApproachScene.AIBrain.ResetAll();
            GuardApproachScene.AICombatChoices.On = false; GuardApproachScene.AIBrain._inCombat = false;
            var ordinarySkill = new GuardApproachScene.AISkill { Name = "이동", Status = GuardApproachScene.SkillStatus.Done };
            GuardApproachScene.AIBrain.OnSkillEnded(ordinarySkill, 50f);
            bool posCtrlOk = GuardApproachScene.AIBrain._needCall && GuardApproachScene.AIBrain._needReason == "기술 끝(이동 완료)";

            // N2: Separate reason (_issuePending / S._needEmergency / pre-existing _needCall) preserved on guard failure end,
            //     OnSkillEnded consumes suppression even when called during skill application.
            GuardApproachScene.AIBrain.ResetAll();
            var wN2 = NewWorld(pickSlot: 2, eqSlot: 2);
            var stN2 = new CombatScriptState(200); stN2.BeginFight(200, 10f); GuardApproachScene.AIBrain.JoinGuard(stN2, new CombatEntityKey(33, 2)); stN2.MeleeSlot = 0;
            var skN2 = new GuardApproachScene.CombatScriptSkill(stN2, new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 0), GoalStand = (2, 0) });
            skN2.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Failed;
            skN2.WalkDriver.FailedDoorTile = new Unity.Mathematics.int2(1, 0);
            skN2.RunApproachTick(wN2, pl, 10f, sense, foe, default, out _);
            EndByMode(skN2, wN2, 40f);
            GuardApproachScene.AIBrain._needCall = true;
            GuardApproachScene.AIBrain._needReason = "기지 둘레 부서짐";
            GuardApproachScene.AIBrain._issuePending = true;
            GuardApproachScene.AIBrain.S._needEmergency = true;
            GuardApproachScene.AIBrain.OnSkillEnded(skN2, 10.1f);
            bool separateReasonPreserved = GuardApproachScene.AIBrain._issuePending
                && GuardApproachScene.AIBrain.S._needEmergency
                && GuardApproachScene.AIBrain._needReason == "기지 둘레 부서짐"
                && GuardApproachScene.AIBrain._needCall;
            CombatGuardScene.AIBrain.Reset();
            CombatGuardScene.AIBrain._needCall = GuardApproachScene.AIBrain._needCall;
            CombatGuardScene.AIBrain._issuePending = GuardApproachScene.AIBrain._issuePending;
            CombatGuardScene.AIBrain._needReason = GuardApproachScene.AIBrain._needReason;
            CombatGuardScene.AIBrain.S._needEmergency = GuardApproachScene.AIBrain.S._needEmergency;
            var nextWorld = new CombatGuardScene.World();
            var nextPlayer = new CombatGuardScene.Entity { Index = 1, Version = 1 };
            CombatGuardScene.AIBrain.RunIdleWatchAndPrepare(nextWorld, nextPlayer, 10.2f, 100);
            CombatGuardScene.AIBrain.RunIdleWatchAndPrepare(nextWorld, nextPlayer, 11f, 100);
            C(separateReasonPreserved && CombatGuardScene.AIBrain.StepPrepCalls == 1
                && CombatGuardScene.AIBrain.S.Preparation.Emergency
                && CombatGuardScene.AIBrain.S.Preparation.Trigger == "기지 둘레 부서짐",
                "GB-C4 K1/N2 guard failure preserves pending damage and the breach cause for one preparation");

            bool earlyReturnsClean;
            {
                GuardApproachScene.AIBrain.ResetAll();
                var stEr = new CombatScriptState(210); stEr.BeginFight(210, 10f); GuardApproachScene.AIBrain.JoinGuard(stEr, new CombatEntityKey(33, 2)); stEr.MeleeSlot = 0;
                var skFail = new GuardApproachScene.CombatScriptSkill(stEr, new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 0), GoalStand = (2, 0) });
                skFail.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Failed;
                skFail.WalkDriver.FailedDoorTile = new Unity.Mathematics.int2(1, 0);
                skFail.RunApproachTick(wN2, pl, 10f, sense, foe, default, out _);
                EndByMode(skFail, wN2, 40f);
                GuardApproachScene.AIBrain._applying = true;
                GuardApproachScene.AIBrain.OnSkillEnded(skFail, 10.1f);
                GuardApproachScene.AIBrain._applying = false;
                bool tokenCleared = !GuardApproachScene.AIBrain.HasPendingGuardSuppress && !GuardApproachScene.AIBrain._needCall;
                var skNextNormal = new GuardApproachScene.CombatScriptSkill(stEr) { Status = GuardApproachScene.SkillStatus.Done };
                GuardApproachScene.AIBrain.OnSkillEnded(skNextNormal, 11.0f);
                earlyReturnsClean = tokenCleared && GuardApproachScene.AIBrain._needCall
                    && GuardApproachScene.AIBrain._needReason.Contains("완료");
            }
            C(all3RealExitsOk, "GB-C4 K1 three failure exits suppress a retry, queue one report and cool down the foe for 30s");
            C(posCtrlOk, "GB-C4 K1 ordinary skill completion requests a new observation");
            C(earlyReturnsClean, "GB-C4 N2 early return consumes suppression, the next skill completion wakes the watch");
        }

        // 6. K10: 64 active door cooldowns never cleared by ActiveDoors query; 65th evicts only oldest
        {
            var cd = new GuardBreachCooldowns();
            for (int i = 0; i < 64; i++) cd.MarkDoor((i, 0), now: 100f + i * 0.01f);
            var active64 = cd.ActiveDoors(101f);
            bool queryPreserved = active64.Count == 64 && cd.IsDoorBlocked((0, 0), 101f) && cd.IsDoorBlocked((63, 0), 101f);
            cd.MarkDoor((99, 0), now: 101f);
            bool evictOneOnly = cd.DoorsUntil.Count == 64 && !cd.IsDoorBlocked((0, 0), 101f) && cd.IsDoorBlocked((1, 0), 101f) && cd.IsDoorBlocked((99, 0), 101f);
            C(queryPreserved && evictOneOnly, "GB-C4 K10: 64 active door cooldowns survive ActiveDoors() query; 65th evicts only oldest entry");
        }

        // 7. V4 9 & 13 tile approach output (1:1 & ManyFight order) + K9 ranged pre-check + C4 wiring
        {
            GuardApproachScene.AIBrain.ResetAll();
            var w = NewWorld(pickSlot: 2, eqSlot: 0);
            var pl = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var foeE = new GuardApproachScene.Unity.Entities.Entity { Index = 21, Version = 1 };
            var st = new CombatScriptState(9); st.BeginFight(91, 1f); GuardApproachScene.AIBrain.JoinGuard(st, new CombatEntityKey(21, 1)); st.MeleeSlot = 0;
            var planFar = new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (5, 0), DoorAfterLastWall = (5, 0), GoalStand = (13, 0) };
            var skFar = new GuardApproachScene.CombatScriptSkill(st, planFar);
            skFar.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Moving;
            skFar.WalkDriver.NextStepInput = new GuardApproachScene.BodyInput { move = new Unity.Mathematics.float2(1f, 0f), slot = -1 };
            var f9 = new GuardApproachScene.AICombatSense.Foe { E = foeE, Pos = new Unity.Mathematics.float3(9f, 0f, 0f), Dist = 9f };
            var s9 = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; s9.All.Add(f9);
            bool end9 = skFar.RunGuardOnlyStep(w, pl, s9, ref f9, 2f, out _);
            bool act9 = skFar.RunApproachTick(w, pl, 2f, s9, f9, default, out var bi9);
            var f13 = new GuardApproachScene.AICombatSense.Foe { E = foeE, Pos = new Unity.Mathematics.float3(13f, 0f, 0f), Dist = 13f };
            var s13 = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; s13.All.Add(f13);
            bool end13 = skFar.RunGuardOnlyStep(w, pl, s13, ref f13, 2.5f, out _);
            bool act13 = skFar.RunApproachTick(w, pl, 2.5f, s13, f13, default, out var bi13);
            // Out of view -> nobody to strike or walk to: the approach ends, the guard fight stays for the mode's own rule
            GuardApproachScene.AIVision.CanSeeValue = false;
            bool endOov = skFar.RunGuardOnlyStep(w, pl, s13, ref f13, 3.0f, out var biOov);
            bool v4OutOk = !end9 && act9 && bi9.move.x > 0.5f && bi9.slot == 0
                && !end13 && act13 && bi13.move.x > 0.5f && bi13.slot == 0
                && endOov && st.GuardOnly && f13 == null && !skFar.IsApproachActive && !biOov.primary && biOov.slot == 0 && biOov.move.x == 0f && biOov.move.y == 0f && skFar.EndSelfCalls == 0;

            string rules = File.ReadAllText(SrcPath("AICombatRules.cs"));
            string skill = File.ReadAllText(SrcPath("AICombatScriptSkill.cs"));
            string many = File.ReadAllText(SrcPath("AICombatScriptSkill.Many.cs"));
            string mod = File.ReadAllText(SrcPath("AIPlayerSpikeMod.cs"));
            int idxFlee = skill.IndexOf("if (_st.FleeOrder)", StringComparison.Ordinal);
            int idxPre = skill.IndexOf("GuardApproachPreCheck(server, player, null, null, now);", StringComparison.Ordinal);
            bool wireOk = rules.Contains("if (!meleePreOk && !rangedPreOk)")
                && rules.Contains("using (AIFrameProf.S(\"guard.breach.plan\"))")
                && idxFlee > 0 && idxPre > idxFlee
                && mod.Contains("if (sentTick != 0) AIBody.NoteEmittedPrimary(ci, sentTick, now);")
                && skill.Contains("if (GuardApproachTick(") && many.Contains("if (GuardApproachStep(");
            C(v4OutOk && wireOk, $"GB-C4 V4+K9+wiring: 9/13-tile actual BodyInput move/slot + OOV exit ({v4OutOk}), K9 ranged-precheck & K2/K3 wiring ({wireOk})");
        }

        // 8. KT (Item 1): First-frame behavior via verbatim GuardOnlyStep — Boss join (no-swing vs lagged-swing),
        //    Promotion A (pre-dig, 0 restore wait) & B (post-dig, weapon slot restore + primary=false + settlement),
        //    Nobody left to help against (dead 0-settle vs aggro-drop after swung base-wall break 1-settle): the quiet, no end.
        {
            var pl = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var foeAE = new GuardApproachScene.Unity.Entities.Entity { Index = 41, Version = 1 };
            var foeBE = new GuardApproachScene.Unity.Entities.Entity { Index = 42, Version = 1 };
            var bossE = new GuardApproachScene.Unity.Entities.Entity { Index = 99, Version = 1 };

            // (a) Boss join during door walk (no swung base wall marker) -> slot=-1, primary=false, secondary=false, 0 debt/pending
            GuardApproachScene.AIBrain.ResetAll();
            var wB0 = NewWorld(pickSlot: 2, eqSlot: 0);
            var stB0 = new CombatScriptState(101); stB0.BeginFight(101, 1f); GuardApproachScene.AIBrain.JoinGuard(stB0, new CombatEntityKey(41, 1)); stB0.MeleeSlot = 0;
            GuardApproachScene.AIBrain.ActiveCombatState = stB0;
            var skB0 = new GuardApproachScene.CombatScriptSkill(stB0, new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 0), GoalStand = (2, 0) });
            var foeA0 = new GuardApproachScene.AICombatSense.Foe { E = foeAE, Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f };
            var bossFoe = new GuardApproachScene.AICombatSense.Foe { E = bossE, Name = "Glurch", Pos = new Unity.Mathematics.float3(4f, 0f, 0f), Dist = 4f, TargetsMe = true, Kind = new GuardApproachScene.AICombatSense.KindInfo { Boss = true, Jump = true } };
            var senseB0 = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; senseB0.All.Add(foeA0);
            skB0.RunApproachTick(wB0, pl, 1.0f, senseB0, foeA0, default, out _);
            senseB0.All.Add(bossFoe);
            bool endedB0 = skB0.RunGuardOnlyStep(wB0, pl, senseB0, ref foeA0, 1.1f, out var outB0);
            bool bossNoSwingOk = endedB0 && outB0.slot == -1 && !outB0.primary && !outB0.secondary
                && stB0.BossFlee && !stB0.GuardOnly && skB0.LeaveCalls == 1
                && DigFillDebt.Of("ai").Count == 0 && GuardApproachScene.PendingBaseWallBook.Count == 0 && stB0.GuardBaseWallsReserved == 0;

            // (b) Boss join during base-wall dig with 1-frame lagged swing -> slot=-1, primary=false, secondary=false, 1 pending reservation
            GuardApproachScene.AIBrain.ResetAll();
            var wB1 = NewWorld(pickSlot: 2, eqSlot: 2);
            var stB1 = new CombatScriptState(102); stB1.BeginFight(102, 2f); GuardApproachScene.AIBrain.JoinGuard(stB1, new CombatEntityKey(41, 1)); stB1.MeleeSlot = 0;
            GuardApproachScene.AIBrain.ActiveCombatState = stB1;
            var basePlan1 = new GuardBreachPlan { Kind = GuardWayKind.DigBase, EstimatedSeconds = 2f, GoalStand = (2, 0) };
            basePlan1.Walls.Add(new GuardBreachWall { X = 1, Y = 0, StandX = 0, StandY = 0, WallObjId = (int)GuardApproachScene.ObjectID.WallStoneBlock, Tileset = 5, IsBaseWall = true });
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            GuardApproachScene.AIEdge.ProtectedWall = true;
            var skB1 = new GuardApproachScene.CombatScriptSkill(stB1, basePlan1); skB1.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            var foeA1 = new GuardApproachScene.AICombatSense.Foe { E = foeAE, Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f };
            var senseB1 = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; senseB1.All.Add(foeA1);
            skB1.RunApproachTick(wB1, pl, 2.0f, senseB1, foeA1, default, out var biSwB1);
            GuardApproachScene.AIBody.NoteEmittedPrimary(biSwB1.primary, serverTick: 801, now: 2.0f);
            senseB1.All.Add(bossFoe);
            bool endedB1 = skB1.RunGuardOnlyStep(wB1, pl, senseB1, ref foeA1, 2.05f, out var outB1);
            bool bossLagSwingOk = biSwB1.primary && endedB1 && outB1.slot == -1 && !outB1.primary && !outB1.secondary
                && stB1.BossFlee && GuardApproachScene.PendingBaseWallBook.Count == 1 && stB1.GuardBaseWallsReserved == 1 && DigFillDebt.Of("ai").Count == 0;

            // (c) Promotion A via GuardOnlyStep (pre-dig, no hand taken, holding slot 5, foeA targets me) -> 0 restore delay, 0 settle
            GuardApproachScene.AIBrain.ResetAll();
            var wPA = NewWorld(pickSlot: 2, eqSlot: 5);
            var stPA = new CombatScriptState(103); stPA.BeginFight(103, 3f); GuardApproachScene.AIBrain.JoinGuard(stPA, new CombatEntityKey(41, 1)); stPA.MeleeSlot = 0;
            GuardApproachScene.AIBrain.ActiveCombatState = stPA;
            var skPA = new GuardApproachScene.CombatScriptSkill(stPA, new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 0), GoalStand = (2, 0) });
            var foePA = new GuardApproachScene.AICombatSense.Foe { E = foeAE, Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f };
            var sensePA = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; sensePA.All.Add(foePA);
            skPA.RunApproachTick(wPA, pl, 3.0f, sensePA, foePA, default, out _);
            foePA.TargetsMe = true;
            bool endedPA = skPA.RunGuardOnlyStep(wPA, pl, sensePA, ref foePA, 3.1f, out _);
            bool tickPA = skPA.RunApproachTick(wPA, pl, 3.1f, sensePA, foePA, default, out _);
            bool promoAOk = !endedPA && !stPA.GuardOnly && GuardApproachScene.AIBrain.WakeObserveCalls == 1
                && !skPA.IsRestoringWeapon && !tickPA && DigFillDebt.Of("ai").Count == 0 && GuardApproachScene.PendingBaseWallBook.Count == 0;

            // (d) Promotion B via GuardOnlyStep (post-dig, pick slot 2 held, melee slot 0, foeB targets me after base-wall swing+break)
            //     -> settles 1 debt, target switches to foeB, same-frame RunApproachTick returns weapon slot 0 + primary=false
            GuardApproachScene.AIBrain.ResetAll();
            var wPB = NewWorld(pickSlot: 2, eqSlot: 2);
            var stPB = new CombatScriptState(104); stPB.BeginFight(104, 4f); GuardApproachScene.AIBrain.JoinGuard(stPB, new CombatEntityKey(41, 1)); stPB.MeleeSlot = 0;
            GuardApproachScene.AIBrain.ActiveCombatState = stPB;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            GuardApproachScene.AIEdge.ProtectedWall = true;
            var skPB = new GuardApproachScene.CombatScriptSkill(stPB, basePlan1); skPB.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            var foePB = new GuardApproachScene.AICombatSense.Foe { E = foeAE, Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f };
            var foeB = new GuardApproachScene.AICombatSense.Foe { E = foeBE, Name = "Caveling", Pos = new Unity.Mathematics.float3(1.5f, 0f, 0f), Dist = 1.5f, TargetsMe = true };
            var sensePB = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; sensePB.All.Add(foePB);
            skPB.RunApproachTick(wPB, pl, 4.0f, sensePB, foePB, default, out var biSwPB);
            GuardApproachScene.AIBody.NoteEmittedPrimary(biSwPB.primary, serverTick: 802, now: 4.0f);
            GuardApproachScene.AIMotion.SwingSeq = 1;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = false };
            sensePB.All.Add(foeB);
            bool endedPB = skPB.RunGuardOnlyStep(wPB, pl, sensePB, ref foePB, 4.1f, out _);
            bool tickPB = skPB.RunApproachTick(wPB, pl, 4.1f, sensePB, foePB, default, out var outPB);
            bool promoBOk = biSwPB.primary && !endedPB && !stPB.GuardOnly && foePB.E == foeBE && stPB.HeldId == foeBE.Index
                && skPB.IsRestoringWeapon && tickPB && outPB.slot == 0 && !outPB.primary && !outPB.secondary
                && DigFillDebt.Of("ai").Count == 1 && stPB.GuardBaseWallsDug == 1;

            // (e) Nobody left via GuardOnlyStep: (i) dead during walk -> 0 settle; (ii) aggro dropped after swung base-wall break -> 1 settle
            GuardApproachScene.AIBrain.ResetAll();
            var wTE0 = NewWorld(pickSlot: 2, eqSlot: 0);
            var stTE0 = new CombatScriptState(105); stTE0.BeginFight(105, 5f); GuardApproachScene.AIBrain.JoinGuard(stTE0, new CombatEntityKey(41, 1)); stTE0.MeleeSlot = 0;
            var skTE0 = new GuardApproachScene.CombatScriptSkill(stTE0, new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 0), GoalStand = (2, 0) });
            var senseTE0 = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero };
            GuardApproachScene.AICombatSense.Foe deadTarget = null;
            bool endedTE0 = skTE0.RunGuardOnlyStep(wTE0, pl, senseTE0, ref deadTarget, 5.1f, out var outTE0);
            bool targetDeadOk = endedTE0 && outTE0.slot == 0 && !outTE0.primary && !outTE0.secondary && skTE0.EndSelfCalls == 0 && stTE0.GuardOnly
                && DigFillDebt.Of("ai").Count == 0 && GuardApproachScene.PendingBaseWallBook.Count == 0;

            GuardApproachScene.AIBrain.ResetAll();
            var wTE1 = NewWorld(pickSlot: 2, eqSlot: 2);
            var stTE1 = new CombatScriptState(106); stTE1.BeginFight(106, 6f); GuardApproachScene.AIBrain.JoinGuard(stTE1, new CombatEntityKey(41, 1)); stTE1.MeleeSlot = 0;
            GuardApproachScene.AIBrain.ActiveCombatState = stTE1;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            GuardApproachScene.AIEdge.ProtectedWall = true;
            var skTE1 = new GuardApproachScene.CombatScriptSkill(stTE1, basePlan1); skTE1.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            var foeTE1 = new GuardApproachScene.AICombatSense.Foe { E = foeAE, Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f };
            var senseTE1 = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; senseTE1.All.Add(foeTE1);
            skTE1.RunApproachTick(wTE1, pl, 6.0f, senseTE1, foeTE1, default, out var biSwTE1);
            GuardApproachScene.AIBody.NoteEmittedPrimary(biSwTE1.primary, serverTick: 803, now: 6.0f);
            GuardApproachScene.AIMotion.SwingSeq = 1;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = false };
            GuardApproachScene.AIEdge.MateResult = MateTarget.None;
            bool endedTE1 = skTE1.RunGuardOnlyStep(wTE1, pl, senseTE1, ref foeTE1, 6.1f, out var outTE1);
            bool targetDropSettleOk = biSwTE1.primary && endedTE1 && outTE1.slot == 0 && skTE1.IsRestoringWeapon && !outTE1.primary && !outTE1.secondary && skTE1.EndSelfCalls == 0 && stTE1.GuardOnly
                && DigFillDebt.Of("ai").Count == 1 && stTE1.GuardBaseWallsDug == 1 && GuardApproachScene.PendingBaseWallBook.Count == 0;

            C(bossNoSwingOk && bossLagSwingOk && promoAOk && promoBOk && targetDeadOk && targetDropSettleOk,
                $"GB-C4 KT GuardOnlyStep 1st-frame: boss0={bossNoSwingOk} bossLag={bossLagSwingOk} promoA={promoAOk} promoB={promoBOk} endDead={targetDeadOk} endSettle={targetDropSettleOk}");
        }

        // 9. KT (Item 2): Direct executor RecordDebt branch in SettleSwungBaseWall (no PendingBaseWallBook Drain)
        {
            GuardApproachScene.AIBrain.ResetAll();
            var w = NewWorld(pickSlot: 2, eqSlot: 2);
            var pl = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var foeE = new GuardApproachScene.Unity.Entities.Entity { Index = 55, Version = 1 };
            var st = new CombatScriptState(110); st.BeginFight(110, 10f);
            GuardApproachScene.AIBrain.JoinGuard(st, new CombatEntityKey(55, 1)); st.MeleeSlot = 0; st.HeldId = 55;
            GuardApproachScene.AIBrain.ActiveCombatState = st;
            var plan = new GuardBreachPlan { Kind = GuardWayKind.DigBase, EstimatedSeconds = 2f, GoalStand = (2, 0) };
            plan.Walls.Add(new GuardBreachWall { X = 1, Y = 0, StandX = 0, StandY = 0, WallObjId = (int)GuardApproachScene.ObjectID.WallStoneBlock, Tileset = 5, IsBaseWall = true });
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            GuardApproachScene.AIEdge.ProtectedWall = true;

            var sk = new GuardApproachScene.CombatScriptSkill(st, plan);
            sk.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            var foe = new GuardApproachScene.AICombatSense.Foe { E = foeE, Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f };
            var sense = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; sense.All.Add(foe);

            // Tick 1: swing armed & primary emitted
            bool h1 = sk.RunApproachTick(w, pl, 10.0f, sense, foe, default, out var bi1);
            GuardApproachScene.AIBody.NoteEmittedPrimary(bi1.primary, serverTick: 900, now: 10.0f);
            // Server increments SwingSeq and breaks wall BEFORE next tick
            GuardApproachScene.AIMotion.SwingSeq = 1;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = false };
            // Tick 2: executor enters !cell.HasWall -> SettleSwungBaseWall -> BaseWallSettleOutcome.RecordDebt directly!
            bool h2 = sk.RunApproachTick(w, pl, 10.10f, sense, foe, default, out var bi2);
            var debt = DigFillDebt.Of("ai");
            bool directOk = h1 && bi1.primary && h2 && !bi2.primary && bi2.slot == 0
                && debt.Count == 1 && debt.Items[0].X == 1 && debt.Items[0].Y == 0 && debt.Items[0].Source == "guard-breach" && debt.Items[0].Placed
                && st.GuardBaseWallsDug == 1 && st.GuardBaseWallsReserved == 0
                && GuardApproachScene.PendingBaseWallBook.Count == 0
                && GuardApproachScene.AIDigFillDebtBook.EnsureCalls >= 1
                && GuardApproachScene.AIEdge.Escapes.Count == 1
                && GuardApproachScene.AIBrain.InvalidateDebtCalls >= 1
                && sk.SwungWall == null;
            C(directOk, "GB-C4 KT Direct RecordDebt: RunApproachTick -> NoteEmittedPrimary -> SwingSeq++ & wall break -> next RunApproachTick directly records 1 DigFillDebt + GuardBaseWallsDug==1 (0 pending)");
        }

        // 10. KT (Item 3c): ManyFight (ManyKind.Guess) V4 9 & 13 tile approach output + OOV exit via verbatim ManyFight & ManyThreats
        {
            GuardApproachScene.AIBrain.ResetAll();
            var w = NewWorld(pickSlot: 2, eqSlot: 0);
            var pl = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var foeE = new GuardApproachScene.Unity.Entities.Entity { Index = 66, Version = 1 };
            var st = new CombatScriptState(120); st.BeginFight(120, 1f); GuardApproachScene.AIBrain.JoinGuard(st, new CombatEntityKey(66, 1)); st.MeleeSlot = 0; st.Category = CombatFightCategory.ManyRanged;
            var planMany = new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (5, 0), DoorAfterLastWall = (5, 0), GoalStand = (13, 0) };
            var skMany = new GuardApproachScene.CombatScriptSkill(st, planMany) { NextManyKind = ManyKind.Guess };
            skMany.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Moving;
            skMany.WalkDriver.NextStepInput = new GuardApproachScene.BodyInput { move = new Unity.Mathematics.float2(1f, 0f), slot = -1 };

            var f9 = new GuardApproachScene.AICombatSense.Foe { E = foeE, Name = "UnknownGuess", Pos = new Unity.Mathematics.float3(9f, 0f, 0f), Dist = 9f, Hp = 100 };
            var s9 = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; s9.All.Add(f9);
            var biM9 = skMany.RunManyFightGuardApproach(w, pl, 2.0f, s9, f9, out bool ret9);
            bool m9Ok = ret9 && skMany.ManyThreatList.Count == 1 && skMany.ManyThreatList[0].Kind == ManyKind.Guess
                && biM9.move.x > 0.5f && biM9.slot == 0 && skMany.GuardFails == 0;

            var f13 = new GuardApproachScene.AICombatSense.Foe { E = foeE, Name = "UnknownGuess", Pos = new Unity.Mathematics.float3(13f, 0f, 0f), Dist = 13f, Hp = 100 };
            var s13 = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; s13.All.Add(f13);
            var biM13 = skMany.RunManyFightGuardApproach(w, pl, 2.5f, s13, f13, out bool ret13);
            bool m13Ok = ret13 && skMany.ManyThreatList.Count == 1 && skMany.ManyThreatList[0].Kind == ManyKind.Guess
                && biM13.move.x > 0.5f && biM13.slot == 0 && skMany.GuardFails == 0;

            GuardApproachScene.AIVision.CanSeeValue = false;
            var biMOov = skMany.RunManyFightGuardApproach(w, pl, 3.0f, s13, f13, out bool retOov);
            bool mOovOk = retOov && biMOov.slot == 0 && !biMOov.primary && biMOov.move.x == 0f && st.GuardOnly && !skMany.IsApproachActive && skMany.ManyEndCalls == 0 && skMany.EndSelfCalls == 0;
            C(m9Ok && m13Ok && mOovOk, $"GB-C4 KT ManyFight Guess V4 9/13-tile: 9t={m9Ok} 13t={m13Ok} oov={mOovOk}");
        }

        // 11. KT (Item 3a) & K9 (Item 6): Verbatim AICombatRules.PlanGuardBreach (Protected / Placed / DoorSide / Natural)
        //     and verbatim AICombatRules.EvaluateGuardHelp (melee pre-check rejected -> ranged open line succeeds)
        {
            // Helper: sealed pocket (-2..1,-2..2) + wall at (2,0) + enemy room (3..5,-1..1), all else blocked
            void SetupSealedRulesRoom(GuardRulesScene.Unity.Entities.World w)
            {
                GuardRulesScene.AICombatRules.Reset();
                for (int x = -12; x <= 12; x++)
                    for (int y = -12; y <= 12; y++)
                        GuardRulesScene.AITileReader.Cells[new Unity.Mathematics.int2(x, y)] = new GuardRulesScene.AITileReader.Cell { Walkable = false };
                for (int x = -2; x <= 1; x++)
                    for (int y = -2; y <= 2; y++)
                        GuardRulesScene.AITileReader.Cells[new Unity.Mathematics.int2(x, y)] = new GuardRulesScene.AITileReader.Cell { Walkable = true };
                for (int x = 3; x <= 5; x++)
                    for (int y = -1; y <= 1; y++)
                        GuardRulesScene.AITileReader.Cells[new Unity.Mathematics.int2(x, y)] = new GuardRulesScene.AITileReader.Cell { Walkable = true };
                GuardRulesScene.AITileReader.Cells[new Unity.Mathematics.int2(2, 0)] = new GuardRulesScene.AITileReader.Cell
                {
                    HasWall = true, Wall = new GuardRulesScene.AITileReader.TileStub { tileset = 5 },
                };
            }

            var rw = new GuardRulesScene.Unity.Entities.World();
            var rp = new GuardRulesScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var rf = new GuardRulesScene.Unity.Entities.Entity { Index = 77, Version = 1 };
            var noReach = new EnemyReach { kind = ReachKind.None };

            // (a) Protected boundary wall -> IsBaseWall=true (DigBase when writable, None when not writable)
            SetupSealedRulesRoom(rw);
            GuardRulesScene.AIEdge.ProtectedWalls.Add(new Unity.Mathematics.int2(2, 0));
            var pProtOk = GuardRulesScene.AICombatRules.RunPlanGuardBreach(rw, rp, Unity.Mathematics.float3.zero, new Unity.Mathematics.int2(0, 0), new Unity.Mathematics.int2(4, 0), noReach, 0, -1, 1f, bypassCache: true);
            GuardRulesScene.AIDigFillDebtBook.Writable = false;
            var pProtNoBook = GuardRulesScene.AICombatRules.RunPlanGuardBreach(rw, rp, Unity.Mathematics.float3.zero, new Unity.Mathematics.int2(0, 0), new Unity.Mathematics.int2(4, 0), noReach, 0, -1, 1f, bypassCache: true);
            bool protOk = pProtOk.Kind == GuardWayKind.DigBase && pProtOk.Walls.Count == 1 && pProtOk.Walls[0].IsBaseWall && pProtNoBook.Kind == GuardWayKind.None;

            // (b) Placed wall (IsPlaced=true, Protected=false) -> IsBaseWall=true (DigBase when writable, None when not writable)
            SetupSealedRulesRoom(rw);
            GuardRulesScene.AIWayLayer.PlacedWalls.Add(new Unity.Mathematics.int2(2, 0));
            var pPlacedOk = GuardRulesScene.AICombatRules.RunPlanGuardBreach(rw, rp, Unity.Mathematics.float3.zero, new Unity.Mathematics.int2(0, 0), new Unity.Mathematics.int2(4, 0), noReach, 0, -1, 2f, bypassCache: true);
            GuardRulesScene.AIDigFillDebtBook.Writable = false;
            var pPlacedNoBook = GuardRulesScene.AICombatRules.RunPlanGuardBreach(rw, rp, Unity.Mathematics.float3.zero, new Unity.Mathematics.int2(0, 0), new Unity.Mathematics.int2(4, 0), noReach, 0, -1, 2f, bypassCache: true);
            bool placedOk = pPlacedOk.Kind == GuardWayKind.DigBase && pPlacedOk.Walls.Count == 1 && pPlacedOk.Walls[0].IsBaseWall && pPlacedNoBook.Kind == GuardWayKind.None;

            // (c) Door-supporting wall (live adjacent door at (2,1) with EW passage variation=2, and ef.IsDoorSide) -> Blocked (None)
            SetupSealedRulesRoom(rw);
            GuardRulesScene.AIDoorFacts.Doors[new Unity.Mathematics.int2(2, 1)] = new GuardRulesScene.AIDoorFacts.DoorView { variation = 2 };
            var pLiveDoorSide = GuardRulesScene.AICombatRules.RunPlanGuardBreach(rw, rp, Unity.Mathematics.float3.zero, new Unity.Mathematics.int2(0, 0), new Unity.Mathematics.int2(4, 0), noReach, 0, -1, 3f, bypassCache: true);
            SetupSealedRulesRoom(rw);
            GuardRulesScene.AIEdge.DoorSideWalls.Add(new Unity.Mathematics.int2(2, 0));
            var pEfDoorSide = GuardRulesScene.AICombatRules.RunPlanGuardBreach(rw, rp, Unity.Mathematics.float3.zero, new Unity.Mathematics.int2(0, 0), new Unity.Mathematics.int2(4, 0), noReach, 0, -1, 4f, bypassCache: true);
            bool doorSideBlocked = pLiveDoorSide.Kind == GuardWayKind.None && pEfDoorSide.Kind == GuardWayKind.None;

            // (d) Natural wall inside base (neither Protected nor Placed nor DoorSide) -> DigNatural even with debt book non-writable
            SetupSealedRulesRoom(rw);
            GuardRulesScene.AIDigFillDebtBook.Writable = false;
            var pNat = GuardRulesScene.AICombatRules.RunPlanGuardBreach(rw, rp, Unity.Mathematics.float3.zero, new Unity.Mathematics.int2(0, 0), new Unity.Mathematics.int2(4, 0), noReach, 0, -1, 5f, bypassCache: true);
            bool natOk = pNat.Kind == GuardWayKind.DigNatural && pNat.Walls.Count == 1 && !pNat.Walls[0].IsBaseWall;

            C(protOk && placedOk && doorSideBlocked && natOk,
                $"GB-C4 KT PlanGuardBreach classification: protected={protOk} placed={placedOk} doorSideBlocked={doorSideBlocked} natural={natOk}");

            // (e) K9: Verbatim EvaluateGuardHelp — melee fails GuardRule pre-check (high gear-level estimate -> low HitsICanTake)
            //     while ranged passes GuardRule pre-check with open fire line -> selects ranged help!
            GuardRulesScene.AICombatRules.Reset();
            var kw = new GuardRulesScene.Unity.Entities.World();
            kw.EntityManager.Hp[rp] = 100;
            kw.EntityManager.Hp[rf] = 100;
            for (int i = 0; i < 4; i++) kw.EntityManager.Inventory.Add(new GuardRulesScene.Unity.Entities.ContainedObjectsBuffer());
            kw.EntityManager.Inventory[0] = new GuardRulesScene.Unity.Entities.ContainedObjectsBuffer { objectID = GuardRulesScene.ObjectID.TinSword, objectData = new GuardRulesScene.Unity.Entities.ContainedObjectData { objectID = GuardRulesScene.ObjectID.TinSword } };
            kw.EntityManager.Inventory[1] = new GuardRulesScene.Unity.Entities.ContainedObjectsBuffer { objectID = GuardRulesScene.ObjectID.WoodBow, objectData = new GuardRulesScene.Unity.Entities.ContainedObjectData { objectID = GuardRulesScene.ObjectID.WoodBow } };
            GuardRulesScene.AICombatArms.Arms.Add(new CombatArm { Slot = 0, Id = "TinSword", Type = "MeleeWeapon", Base = 25 });
            GuardRulesScene.AICombatArms.RangedSlot = 1;
            // Unknown-damage monster falls back to MyGearLevel estimate: slot 0 gear=8 -> 1-2 hits (fails GuardRule), slot 1 gear=1 -> 6+ hits (passes GuardRule)
            GuardRulesScene.AICombatArms.SlotGearLevels[0] = 8;
            GuardRulesScene.AICombatArms.SlotGearLevels[1] = 1;
            GuardRulesScene.CombatScriptSkill.FireLineOpen = true;
            GuardRulesScene.AIExperience.MyMaxHp = 100;
            bool k9Allow = GuardRulesScene.AICombatRules.EvaluateGuardHelp(kw, rp, rf, GuardRulesScene.ObjectID.SlimeBlob, new Unity.Mathematics.float3(5f, 0f, 0f), 5f, new EnemyReach { kind = ReachKind.None }, 10f, recoveryWait: false, out var k9Ev);
            bool k9RangedPass = k9Allow && k9Ev.Allow && k9Ev.UseRanged && k9Ev.ArmSlot == 1 && k9Ev.BreachPlan == null;

            // Negative control: both melee and ranged fail pre-check -> denied
            GuardRulesScene.AICombatArms.SlotGearLevels[1] = 8;
            bool k9BothDeny = !GuardRulesScene.AICombatRules.EvaluateGuardHelp(kw, rp, rf, GuardRulesScene.ObjectID.SlimeBlob, new Unity.Mathematics.float3(5f, 0f, 0f), 5f, new EnemyReach { kind = ReachKind.None }, 11f, recoveryWait: false, out var k9EvDeny)
                && !k9EvDeny.Allow && k9EvDeny.ArmSlot == -1;

            C(k9RangedPass && k9BothDeny,
                $"GB-C4 K9 EvaluateGuardHelp: melee pre-check fail + ranged open line passes with ranged slot ({k9RangedPass}, slot={k9Ev.ArmSlot}, ranged={k9Ev.UseRanged}); both-fail denied ({k9BothDeny})");
        }

        // 12. K1/N2 NoGoalWatch selective suppression in verbatim CombatGuardScene:
        {
            var gw = new CombatGuardScene.World();
            var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
            var failedFoeA = new CombatGuardScene.Entity { Index = 88, Version = 1 };
            var newFoeB = new CombatGuardScene.Entity { Index = 89, Version = 1 };

            CombatGuardScene.AIBrain.Reset(combatModeOn: false, inCombat: false);
            CombatGuardScene.AIBrain.Goal.kind = GoalKind.None;
            CombatGuardScene.AIBrain.VisibleEnemies.Add((failedFoeA, CombatGuardScene.ObjectID.Caveling, 6f));
            gw.EntityManager.Positions[failedFoeA] = new Unity.Mathematics.float3(6f, 0f, 0f);
            // Mirrors SuppressNextGuardEndCall absorbing only the just-failed foe into _seenEnemies (no global NoThreatSuppressUntil).
            CombatGuardScene.AIBrain._seenEnemies.Add(failedFoeA);
            CombatGuardScene.AIBrain.RunIdleWatchAndPrepare(gw, gp, 10.5f, hpNow: 100, running: false);
            bool failedFoeOnlyZero = CombatGuardScene.AIBrain.StepPrepCalls == 0 && CombatGuardScene.AIBrain.S._issueSeq == 0
                && !CombatGuardScene.AIBrain._needCall && !CombatGuardScene.AIBrain._issuePending;

            // A second foe and a new HP drop are independent triggers.
            CombatGuardScene.AIBrain.VisibleEnemies.Add((newFoeB, CombatGuardScene.ObjectID.Caveling, 7f));
            gw.EntityManager.Positions[newFoeB] = new Unity.Mathematics.float3(7f, 0f, 0f);
            CombatGuardScene.AIBrain.RunIdleWatchAndPrepare(gw, gp, 11.0f, hpNow: 100, running: false);
            C(failedFoeOnlyZero, "GB-C4 K1/N2 the failed foe alone does not wake the watch");
            C(CombatGuardScene.AIBrain.StepPrepCalls == 1 && CombatGuardScene.AIBrain.S._issueSeq == 1
                && CombatGuardScene.AIBrain.S.Preparation.Trigger.Contains("새 적 보임")
                && CombatGuardScene.AIBrain._seenEnemies.Contains(newFoeB),
                "GB-C4 K1/N2 a different foe starts preparation");
            CombatGuardScene.AIBrain.CancelPendingChoices("new watch");
            CombatGuardScene.AIBrain.RunIdleWatchAndPrepare(gw, gp, 12f, hpNow: 70);
            C(CombatGuardScene.AIBrain.StepPrepCalls == 2 && CombatGuardScene.AIBrain.S._issueSeq == 2
                && CombatGuardScene.AIBrain.S.Preparation.Trigger.Contains("체력 감소"),
                "GB-C4 K1/N2 a fresh HP drop still wakes the watch with the same foes in view");
        }

        // 13. N3: Replan finding Open path after door failure hands off to ordinary Fight body with 0 fails, 0 cooldown, 0 report!
        {
            // (a) Verbatim GuardRulesScene.AICombatRules.EvaluateGuardHelp(..., recheckWhileGuarding: true) returns Allow=true, BreachPlan=null when Open path found
            GuardRulesScene.AICombatRules.Reset();
            var rw = new GuardRulesScene.Unity.Entities.World();
            var rp = new GuardRulesScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var rf = new GuardRulesScene.Unity.Entities.Entity { Index = 77, Version = 1 };
            rw.EntityManager.Hp[rp] = 100;
            rw.EntityManager.Hp[rf] = 100;
            for (int i = 0; i < 4; i++) rw.EntityManager.Inventory.Add(new GuardRulesScene.Unity.Entities.ContainedObjectsBuffer());
            rw.EntityManager.Inventory[0] = new GuardRulesScene.Unity.Entities.ContainedObjectsBuffer { objectID = GuardRulesScene.ObjectID.TinSword, objectData = new GuardRulesScene.Unity.Entities.ContainedObjectData { objectID = GuardRulesScene.ObjectID.TinSword } };
            GuardRulesScene.AICombatArms.Arms.Add(new CombatArm { Slot = 0, Id = "TinSword", Type = "MeleeWeapon", Base = 25 });
            for (int x = -4; x <= 4; x++)
                for (int y = -4; y <= 4; y++)
                    GuardRulesScene.AITileReader.Cells[new Unity.Mathematics.int2(x, y)] = new GuardRulesScene.AITileReader.Cell { Walkable = true };
            // Mark door (1,0) on cooldown so replan must take Open detour around it
            GuardRulesScene.AIBrain.CombatScriptGuardBreachCooldowns.MarkDoor((1, 0), 10f);
            GuardRulesScene.AIDoorFacts.Doors[new Unity.Mathematics.int2(1, 0)] = new GuardRulesScene.AIDoorFacts.DoorView { variation = 0 };
            bool recheckAllow = GuardRulesScene.AICombatRules.EvaluateGuardHelp(
                rw, rp, rf, GuardRulesScene.ObjectID.SlimeBlob, new Unity.Mathematics.float3(2f, 0f, 0f), 2f,
                new EnemyReach { kind = ReachKind.Door, steps = 3, door = (1, 0) }, 10.5f, recoveryWait: false, out var recheckEv, recheckWhileGuarding: true);
            bool rulesOpenOk = recheckAllow && recheckEv.Allow && !recheckEv.UseRanged && recheckEv.ArmSlot == 0 && recheckEv.BreachPlan == null;

            // (b) Verbatim GuardApproachScene executor: door fails -> replan returns Open (Allow=true, BreachPlan=null) -> hands off directly to ordinary Fight body!
            GuardApproachScene.AIBrain.ResetAll();
            var wOpen = NewWorld(pickSlot: 2, eqSlot: 0);
            var pl = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var foeE = new GuardApproachScene.Unity.Entities.Entity { Index = 77, Version = 1 };
            var stOpen = new CombatScriptState(301); stOpen.BeginFight(301, 10f); GuardApproachScene.AIBrain.JoinGuard(stOpen, new CombatEntityKey(77, 1)); stOpen.MeleeSlot = 0;
            var doorPlan = new GuardBreachPlan { Kind = GuardWayKind.Door, FirstDoor = (1, 0), DoorAfterLastWall = (1, 0), GoalStand = (2, 0) };
            GuardApproachScene.AICombatRules.ReplanEvalHook = () => (true, new GuardApproachScene.CombatGuardEval { Allow = true, UseRanged = false, BreachPlan = null });
            var skOpen = new GuardApproachScene.CombatScriptSkill(stOpen, doorPlan);
            skOpen.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Failed;
            skOpen.WalkDriver.FailedDoorTile = new Unity.Mathematics.int2(1, 0);
            skOpen.WalkDriver.FailReason = "문 안 열림";
            var foe = new GuardApproachScene.AICombatSense.Foe { E = foeE, Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f };
            var sense = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; sense.All.Add(foe);
            bool handledOpen = skOpen.RunApproachTick(wOpen, pl, 10.5f, sense, foe, default, out _);
            var foeKey = new CombatEntityKey(77, 1);
            bool execOpenDoorOk = !handledOpen // returns false -> ordinary Fight body runs immediately
                && skOpen.PhaseCode == 4 // GuardApproachPhase.Done
                && skOpen.ActivePlan == null
                && stOpen.GuardOnly
                && skOpen.GuardFails == 0
                && !GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.Foes.ContainsKey(foeKey)
                && !GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.IsFoeBlocked(foeKey, 10.5f)
                && GuardApproachScene.AIBrain.ReportedUpper.Count == 0;

            // (c) Replan finding Open during DigSwing (took pickaxe) restores melee weapon without failing, then hands off to Fight body!
            GuardApproachScene.AIBrain.ResetAll();
            var wOpenDig = NewWorld(pickSlot: 2, eqSlot: 2);
            var stOpenDig = new CombatScriptState(302); stOpenDig.BeginFight(302, 10f); GuardApproachScene.AIBrain.JoinGuard(stOpenDig, foeKey); stOpenDig.MeleeSlot = 0;
            var wallPlan = new GuardBreachPlan { Kind = GuardWayKind.DigNatural, GoalStand = (2, 0) };
            wallPlan.Walls.Add(new GuardBreachWall { X = 1, Y = 0, StandX = 0, StandY = 0, WallObjId = (int)GuardApproachScene.ObjectID.WallStoneBlock, Tileset = 5 });
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            GuardApproachScene.AICombatRules.ReplanEvalHook = () => (true, new GuardApproachScene.CombatGuardEval { Allow = true, UseRanged = false, BreachPlan = null });
            var skOpenDig = new GuardApproachScene.CombatScriptSkill(stOpenDig, wallPlan);
            skOpenDig.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            skOpenDig.RunApproachTick(wOpenDig, pl, 10.0f, sense, foe, default, out _); // enters DigSwing, sets _gTookHand=true
            bool handledDigRestore = skOpenDig.RunApproachTick(wOpenDig, pl, 13.0f, sense, foe, default, out var biRestore); // no-progress -> replan returns Open -> restore melee slot 0
            GuardApproachScene.AIBody.HeldSlotValue = 0;
            bool handledAfterRestore = skOpenDig.RunApproachTick(wOpenDig, pl, 13.1f, sense, foe, default, out _); // slot 0 held -> returns false (Fight body)
            bool execOpenDigOk = handledDigRestore && biRestore.slot == 0 && !biRestore.primary
                && !handledAfterRestore && skOpenDig.PhaseCode == 4 && skOpenDig.ActivePlan == null
                && stOpenDig.GuardOnly && skOpenDig.GuardFails == 0
                && !GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.Foes.ContainsKey(foeKey)
                && GuardApproachScene.AIBrain.ReportedUpper.Count == 0;

            C(rulesOpenOk && execOpenOk(execOpenDoorOk, execOpenDigOk),
                $"GB-C4 N3 Open replan handoff: rules={rulesOpenOk} doorToOpen={execOpenDoorOk} digToOpenRestore={execOpenDigOk}");
        }

        // 14. Live-run fix #1: 1-server-tick ConditionEffect.Mining lag after sword->pick swap waits in DigEquip without false cooldown/abort.
        {
            var pl = new GuardApproachScene.Unity.Entities.Entity { Index = 1, Version = 1 };
            var foeE = new GuardApproachScene.Unity.Entities.Entity { Index = 81, Version = 1 };
            var foe = new GuardApproachScene.AICombatSense.Foe { E = foeE, Pos = new Unity.Mathematics.float3(2f, 0f, 0f), Dist = 2f };
            var sense = new GuardApproachScene.AICombatSense.Reads { Me = Unity.Mathematics.float3.zero }; sense.All.Add(foe);

            GuardBreachPlan MakeStonePlan()
            {
                var p = new GuardBreachPlan { Kind = GuardWayKind.DigNatural, EstimatedSeconds = 2f, GoalStand = (2, 0) };
                p.Walls.Add(new GuardBreachWall { X = 1, Y = 0, StandX = 0, StandY = 0, WallObjId = (int)GuardApproachScene.ObjectID.WallStoneBlock, Tileset = 5 });
                return p;
            }

            // (a) Positive: Tick 0 (sword equipped) -> Tick 1 (pick equipped, MiningDmg=20 <= red=55 lag) stays in DigEquip with primary=false, 0 abort, 0 wall cooldown
            //     -> Tick 2 (MiningDmg=200 > 55 reflected) transitions to DigSwing and emits primary=true!
            GuardApproachScene.AIBrain.ResetAll();
            var wLag = NewWorld(pickSlot: 2, eqId: GuardApproachScene.ObjectID.TinSword, eqSlot: 0);
            GuardApproachScene.AIWallData.Reduction = 55;
            GuardApproachScene.AIWallData.MiningDamage = 20;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            var stLag = new CombatScriptState(401); stLag.BeginFight(401, 10f); GuardApproachScene.AIBrain.JoinGuard(stLag, new CombatEntityKey(81, 1)); stLag.MeleeSlot = 0;
            var skLag = new GuardApproachScene.CombatScriptSkill(stLag, MakeStonePlan());
            skLag.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;

            bool h0 = skLag.RunApproachTick(wLag, pl, 10.00f, sense, foe, default, out var bi0);
            bool tick0SwapReq = h0 && skLag.PhaseCode == 2 && bi0.slot == 2 && !bi0.primary && skLag.GuardFails == 0
                && GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.WallsUntil.Count == 0;

            // Tick 1: EquippedObjectCD switched to pickaxe, but ConditionEffect.Mining still reports 20 <= 55
            wLag.EntityManager.Equipped = new GuardApproachScene.Unity.Entities.EquippedObjectCD
            {
                equippedSlotIndex = 2,
                containedObject = new GuardApproachScene.Unity.Entities.ContainedObjectData { objectID = GuardApproachScene.ObjectID.CopperMiningPick },
            };
            GuardApproachScene.AIBody.HeldSlotValue = 2;
            bool h1 = skLag.RunApproachTick(wLag, pl, 10.05f, sense, foe, default, out var bi1);
            bool tick1LagWait = h1 && skLag.PhaseCode == 2 && bi1.slot == 2 && !bi1.primary && bi1.aim
                && skLag.GuardFails == 0
                && GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.WallsUntil.Count == 0
                && !GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.IsWallBlocked((1, 0), 10.05f);

            // Tick 2: ConditionEffect.Mining updated to 200 > 55 -> transitions to DigSwing and strikes!
            GuardApproachScene.AIWallData.MiningDamage = 200;
            bool h2 = skLag.RunApproachTick(wLag, pl, 10.10f, sense, foe, default, out var bi2);
            bool tick2SwingOk = h2 && skLag.PhaseCode == 3 && bi2.slot == 2 && bi2.primary && bi2.aim
                && skLag.GuardFails == 0
                && GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.WallsUntil.Count == 0;

            // (b) Negative control: MiningDmg stays 20 <= 55 past EquipTimeout (1.5s) -> safe abort with primary=false & wall cooldown
            GuardApproachScene.AIBrain.ResetAll();
            var wLow = NewWorld(pickSlot: 2, eqId: GuardApproachScene.ObjectID.CopperMiningPick, eqSlot: 2);
            GuardApproachScene.AIWallData.Reduction = 55;
            GuardApproachScene.AIWallData.MiningDamage = 20;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            var stLow = new CombatScriptState(402); stLow.BeginFight(402, 20f); GuardApproachScene.AIBrain.JoinGuard(stLow, new CombatEntityKey(81, 1)); stLow.MeleeSlot = 0;
            var skLow = new GuardApproachScene.CombatScriptSkill(stLow, MakeStonePlan());
            skLow.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            skLow.RunApproachTick(wLow, pl, 20.00f, sense, foe, default, out var biLow0);
            skLow.RunApproachTick(wLow, pl, 21.40f, sense, foe, default, out var biLow1);
            bool waitBeforeTimeout = !biLow0.primary && !biLow1.primary && skLow.PhaseCode == 2 && skLow.GuardFails == 0
                && GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.WallsUntil.Count == 0;
            skLow.RunApproachTick(wLow, pl, 21.60f, sense, foe, default, out var biLow2);
            bool timeoutAbortOk = !biLow2.primary && skLow.GuardFails == 1
                && GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.IsWallBlocked((1, 0), 21.60f);

            // (c) Eat preservation during DigEquip mining-lag wait + DigSwing live recheck still blocks mid-swing mining drop
            GuardApproachScene.AIBrain.ResetAll();
            var wEatLag = NewWorld(pickSlot: 2, eqId: GuardApproachScene.ObjectID.CopperMiningPick, eqSlot: 2);
            GuardApproachScene.AIWallData.Reduction = 55;
            GuardApproachScene.AIWallData.MiningDamage = 20;
            GuardApproachScene.AITileReader.Cells[new Unity.Mathematics.int2(1, 0)] = new GuardApproachScene.AITileReader.Cell { HasWall = true, Wall = new GuardApproachScene.PugTilemap.TileCD { tileset = 5 } };
            var stEatLag = new CombatScriptState(403); stEatLag.BeginFight(403, 30f); GuardApproachScene.AIBrain.JoinGuard(stEatLag, new CombatEntityKey(81, 1)); stEatLag.MeleeSlot = 0;
            var skEatLag = new GuardApproachScene.CombatScriptSkill(stEatLag, MakeStonePlan());
            skEatLag.WalkDriver.NextStepStatus = GuardApproachScene.WalkStatus.Arrived;
            skEatLag.RunApproachTick(wEatLag, pl, 30.00f, sense, foe, default, out _);
            skEatLag.RunApproachTick(wEatLag, pl, 31.00f, sense, foe, new GuardApproachScene.EatOut { Active = true, Slot = 5, Secondary = true }, out var biEatWait);
            // At 32.00 (1.0s after eat reset, 2.0s after initial 30.00), must still wait because eat reset _gDigWallStartAt
            skEatLag.RunApproachTick(wEatLag, pl, 32.00f, sense, foe, default, out var biAfterEat);
            GuardApproachScene.AIWallData.MiningDamage = 200;
            skEatLag.RunApproachTick(wEatLag, pl, 32.05f, sense, foe, default, out var biSwingReady);
            // Mid-DigSwing drop back to 20 <= 55 must still be caught immediately by DigSwing's safety recheck
            GuardApproachScene.AIWallData.MiningDamage = 20;
            skEatLag.RunApproachTick(wEatLag, pl, 32.10f, sense, foe, default, out var biSwingDrop);
            bool eatAndSwingDropOk = biEatWait.slot == 5 && biEatWait.secondary && !biEatWait.primary
                && !biAfterEat.primary && skEatLag.GuardFails == 1
                && biSwingReady.primary && !biSwingDrop.primary
                && GuardApproachScene.AIBrain.CombatScriptGuardBreachCooldowns.IsWallBlocked((1, 0), 32.10f);

            C(tick0SwapReq && tick1LagWait && tick2SwingOk && waitBeforeTimeout && timeoutAbortOk && eatAndSwingDropOk,
                $"GB-C4 MiningEquipLag: tick0={tick0SwapReq} tick1Lag={tick1LagWait} tick2Swing={tick2SwingOk} waitPreTo={waitBeforeTimeout} timeoutAbort={timeoutAbortOk} eatAndDrop={eatAndSwingDropOk}");
        }

        // 15. Live-run fix #2: Pure idle (goal='없음') + untold base wall debt + 0 wall blocks reports upward once without spinning,
        //     then resumes DF-빚메우기 automatically when a wall block enters the bag.
        {
            DebtIdleScene.AIBrain.ResetAll();
            var w = new DebtIdleScene.Unity.Entities.World();
            var pl = new DebtIdleScene.Unity.Entities.Entity { Index = 1 };
            DebtIdleScene.AIWallData.BodyPosValue = new Unity.Mathematics.float3(-14f, 0f, 4f);
            DebtIdleScene.AIBrain.BindServerPlayer(w, pl);
            var debt = DigFillDebt.Of("ai");
            debt.Add(-12, 4, (int)DebtIdleScene.ObjectID.WallStoneBlock, 0, "guard-breach", DigFillWhyKind.Other, "동료 돕기 기지 벽 돌파", placed: true);

            // Step 1: goal='없음', 0 wall blocks, 1 untold debt -> DebtWorkReady() == true
            bool readyBefore = DebtIdleScene.AIBrain.DebtWorkReady() && DebtIdleScene.AIBrain.RunStepScriptInCharge();
            bool idleUnlocked = !AIRunGate.IdleHold(false, true, false, false, false, false, readyBefore);

            // Step 2: 1 idle tick runs DigFillRows -> Told=true, 1 queued EventRecord (BaseWorldDigFillNoBlock)
            bool tick1Ran = DebtIdleScene.AIBrain.SimulateIdleTick(w, pl, 10.0f);
            bool toldAfter1 = debt.Count == 1 && debt.Items[0].Told
                && DebtIdleScene.AIPlanner.AddedEvents.Count == 1
                && DebtIdleScene.AIPlanner.AddedEvents[0].force
                && DebtIdleScene.AIPlanner.AddedEvents[0].rec.Kind == EventKind.BaseWorldEvent
                && DebtIdleScene.AIPlanner.AddedEvents[0].rec.SubKind == (int)BaseWorldEventKind.DigFillNoBlock
                && DebtIdleScene.AIPlayerSpikeMod.Logs.Exists(l => l.Contains("no wall block in the bag — told upward"))
                && DebtIdleScene.AIBrain._reqId == 0 && DebtIdleScene.AIBrain.LastPickedDebt == null
                && !DebtIdleScene.AIBrain._needCall;

            // Step 3: Next ticks (immediately and well past 2s backoff) -> DebtWorkReady() == false, IdleHold == true, 0 re-entry
            DebtIdleScene.UnityEngine.Time.frameCount++;
            bool readyImmediateAfter = DebtIdleScene.AIBrain.DebtWorkReady();
            bool anyReentry = false;
            for (int k = 1; k <= 5; k++)
            {
                if (DebtIdleScene.AIBrain.SimulateIdleTick(w, pl, 10.0f + k * 5.0f)) anyReentry = true;
            }
            bool idleLockedAfter = !readyImmediateAfter
                && !DebtIdleScene.AIBrain.DebtWorkReady()
                && AIRunGate.IdleHold(false, true, false, false, false, false, DebtIdleScene.AIBrain.DebtWorkReady())
                && !anyReentry
                && DebtIdleScene.AIPlanner.AddedEvents.Count == 1
                && !DebtIdleScene.AIBrain.RunStepScriptInCharge() && DebtIdleScene.AIBrain._reqId == 0;

            // Step 4: Wall block enters bag while Told == true -> DebtWorkReady() == true -> DF-빚메우기 picks place:WallStoneBlock@-12,4
            DebtIdleScene.AIShare.WallBag.Add(((int)DebtIdleScene.ObjectID.WallStoneBlock, 1));
            DebtIdleScene.UnityEngine.Time.frameCount++;
            bool readyWithBlock = DebtIdleScene.AIBrain.DebtWorkReady();
            bool tickWithBlock = DebtIdleScene.AIBrain.SimulateIdleTick(w, pl, 40.0f);
            var picked = DebtIdleScene.AIBrain.LastPickedDebt;
            bool pickedOk = readyWithBlock && tickWithBlock
                && picked != null && picked.placeDebtFill && picked.key == "place:WallStoneBlock@-12,4"
                && DebtIdleScene.AIBrain._reqId == 1;

            // Step 5: Negative control — standing directly on untold debt tile (<0.8f) with 0 blocks does not spin DebtWorkReady
            DebtIdleScene.AIBrain.ResetAll();
            DebtIdleScene.AIWallData.BodyPosValue = new Unity.Mathematics.float3(-12f, 0f, 4f);
            DebtIdleScene.AIBrain.BindServerPlayer(w, pl);
            DigFillDebt.Of("ai").Add(-12, 4, (int)DebtIdleScene.ObjectID.WallStoneBlock, 0, "guard-breach", DigFillWhyKind.Other, "동료 돕기 기지 벽 돌파", placed: true);
            bool standOnNoSpin = !DebtIdleScene.AIBrain.DebtWorkReady();

            C(readyBefore && idleUnlocked && tick1Ran && toldAfter1 && idleLockedAfter && pickedOk && standOnNoSpin,
                $"GB-C4 DebtIdleNoBlock: ready0={readyBefore} unlock={idleUnlocked} tick1={tick1Ran} told1={toldAfter1} lockedAfter={idleLockedAfter} blockResume={pickedOk} standNoSpin={standOnNoSpin}");
        }
    }

    static bool execOpenOk(bool a, bool b) => a && b;
}
