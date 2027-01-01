// Permanent unit and state-transition tests for combat bundle 3:
// projectile hit-lag tail & hit coordinate preservation, flee graph distance / RequireExit / live recheck,
// side-tell dodge & dodge-deferred category shift, health-escape flee-reason cleanup,
// live-dodge StepOk wall alignment, and ManyMode.Stand out-of-range safe approach.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

public static class CombatBundle3Tests
{
    static readonly CombatScriptParams P = CombatScriptParams.Default;

    static CombatGround MakeGround(float cx, float cy, Func<int, int, byte> cellAt)
    {
        var g = new CombatGround(7);
        g.Build(cx, cy, 0f, cellAt);
        return g;
    }

    public static void Run()
    {
        TestLiveProjectileSpeedAndClearance();
        TestProjectileWindowEntryAndRetreat();
        TestProjectileLagTailAndHitGap();
        TestFleeHomeDistRequireExitAndRecheck();
        TestSideTellDodgeAndShiftDeferred();
        TestHealthEscapeManyShiftAndFleeReasons();
        TestLiveWayClearsStepOk();
        TestManyStandApproach();
        TestFleeHazardAvoidanceAndFallback();
    }

    static void TestLiveProjectileSpeedAndClearance()
    {
        var shots = new[] { new LiveProjectile { DirX = 1f, Radius = 0.5f, SpeedRead = true } };
        int side = 0;
        bool Evaluate(float x, float y, out RangeLiveOut result)
            => AICombatRange.EvaluateLiveProjectiles(new V2(x, y), 0.3f, 5.7f, 0f, null, shots, ref side, out result, hitLagSec: 0.4f);

        foreach (float speed in new[] { 0f, 0.00005f, 0.01f, 0.05f })
        {
            shots[0].Speed = speed;
            float ahead = AICombatRange.LiveMaxAhead(0.3f, 0.5f, speed, false);
            Program.Check(AICombatRange.LiveSpeed(shots[0]) == speed && Math.Abs(ahead - (1.15f + 2f * speed)) < 1e-5f
                && !Evaluate(2f, 0f, out _) && !AICombatRange.HasLiveProjectileForOwner(new V2(2f, 0f), 0.3f, shots, 0)
                && AICombatRange.LiveKeepsClear(new V2(2f, 1.4f), new V2(0f, -1f), 5.7f, 0.3f, shots, extraClearPad: AICombatRange.LiveHoldPad)
                && Evaluate(0.5f, 0f, out var overlap) && !overlap.Hold && overlap.ImpactIn == 0f
                && Evaluate(1f, 0f, out var near) && Math.Abs(near.ImpactIn - (speed == 0.05f ? 4f : 10f)) < 1e-4f,
                $"Live projectile speed {speed} must preserve finite impact times and limit reach (ahead={ahead})");
        }

        shots[0].Speed = 0.00005f;
        Program.Check(Evaluate(-1.15001f, 0f, out var tail) && tail.InTail && tail.ImpactIn == 0f,
            "A nearly stopped shot in its lag tail must have a finite remaining time");
        shots[0].SpeedRead = false;
        Program.Check(AICombatRange.LiveSpeed(shots[0]) == 10f && Evaluate(6f, 0f, out var fast) && !fast.Hold
            && AICombatRange.LiveMaxAhead(0.3f, 0.5f, 8.5f, false) == 18f
            && Math.Abs(AICombatRange.LiveMaxAhead(0.3f, 0.5f, 10f, true) - 1.15f) < 1e-5f,
            "Unread speed uses the fast shot window while a ghost stays at its last position");

        shots[0].Speed = 10f;
        var me = new V2(4f, 1.45f);
        var inward = new V2(0f, -1f);
        bool Allowed(V2 move) => AICombatRange.LiveKeepsClear(me, move, 1f, 0.3f, shots, extraClearPad: AICombatRange.LiveHoldPad);
        Program.Check(Evaluate(me.x, me.y, out var clear) && clear.Hold
            && Evaluate(me.x, me.y - 0.3f, out var back) && !back.Hold
            && AICombatRange.LiveKeepsClear(me, inward, 1f, 0.3f, shots) && !Allowed(inward)
            && Allowed(new V2(1f, 0f)) && Allowed(new V2(0f, 1f)),
            "A 0.3 tile step back into dodge range must be blocked during passive hold only");
    }

    static void TestProjectileWindowEntryAndRetreat()
    {
        var shots = new[] { new LiveProjectile { DirX = 1f, Radius = 0.5f, SpeedRead = true } };
        var diagonal = new V2(-3f, 1f);
        Program.Check(!AICombatRange.LiveKeepsClear(new V2(2f, 0f), diagonal, P.Walk, 0.3f, shots)
            && AICombatRange.LiveKeepsClear(new V2(1f, 0f), new V2(3f, 1f), P.Walk, 0.3f, shots)
            && AICombatRange.LiveKeepsClear(new V2(2f, 1.4f), diagonal, P.Walk, 0.3f, shots),
            "Block entry near a stationary shot but allow an outward step from inside and a safe pass");

        var corridor = MakeGround(0f, 0f, (x, y) => y == 0 ? CombatGround.Open : CombatGround.Tile);
        int side = -1;
        foreach (float x in new[] { 1f, -1f })
        {
            var me = new V2(x, 0f);
            Program.Check(AICombatRange.EvaluateLiveProjectiles(me, 0.3f, P.Walk, 0f, corridor, shots, ref side, out var retreat)
                && !retreat.Hold && !retreat.Forced && retreat.MoveX * x > 0.99f && Math.Abs(retreat.MoveY) < 1e-5f && side == -1,
                $"Retreat straight away from a stationary shot in a one-tile corridor at x={x}");
        }
        var front = new V2(1f, 0f);
        Program.Check(AICombatRange.EvaluateLiveProjectiles(front, 0.3f, P.Walk, 0f, null, shots, ref side, out var open)
            && !open.Forced && Math.Abs(open.MoveY) > 0.5f, "Keep a safe lateral dodge on open ground");
        var near = new V2(0.5f, 0f);
        Program.Check(AICombatRange.EvaluateLiveProjectiles(near, 0.3f, 6f, 0f, null, shots, ref side, out var overlap)
            && !AICombatRange.LiveWalksOut(near, new V2(-1f, 0f), 0.3f, 6f, null, shots, overlap),
            "Reaching the far side of the window through a shot must fail the transit check");

        shots[0].Speed = 0.7f;
        Program.Check(AICombatRange.EvaluateLiveProjectiles(front, 0.3f, P.Walk, 0f, corridor, shots, ref side, out var slow)
            && !AICombatRange.LiveWalksOut(front, new V2(1f, 0f), 0.3f, P.Walk, corridor, shots, slow),
            "A retreat must clear the moving shot's reach at the end of the step");
    }

    // CB3-1: Projectile hit-lag tail, live-pass non-extension, wall-vanish static ghost, KeepsClear, and hit-frame coordinates.
    static void TestProjectileLagTailAndHitGap()
    {
        float lag20 = AICombatRange.ProjectileHitLagSeconds(true, 4, 20f, 0.2f);
        float lag60 = AICombatRange.ProjectileHitLagSeconds(true, 0, 60f, 0.2f);
        float lagFb = AICombatRange.ProjectileHitLagSeconds(false, 0, 20f, 0.2f);
        bool lagCalcOk = Math.Abs(lag20 - 0.40f) < 1e-4f
            && Math.Abs(lag60 - (4f / 60f)) < 1e-4f
            && Math.Abs(lagFb - 0.40f) < 1e-4f;

        // Live projectile in its lag tail holds clear with ImpactIn > 0 and blocks re-entry.
        var tailShot = new List<LiveProjectile>
        {
            new LiveProjectile { Id = 10, OwnerId = 77, X = 0f, Y = 0f, DirX = 1f, DirY = 0f, Speed = 10f, Radius = 0.5f }
        };
        var meTail = new V2(-2.0f, 1.3f);
        int side = 0;
        bool liveTailAct = AICombatRange.EvaluateLiveProjectiles(meTail, 0.3f, 5.7f, 0f, null, tailShot, ref side, out var loTail, hitLagSec: 0.4f, stepLook: P.StepLook);
        bool inTailFlagOk = liveTailAct && loTail.Hold && loTail.InTail;
        var approachShot = new List<LiveProjectile>
        {
            new LiveProjectile { Id = 11, OwnerId = 77, X = -4.0f, Y = 0f, DirX = 1f, DirY = 0f, Speed = 10f, Radius = 0.5f }
        };
        int sideAp = 0;
        bool liveApproachHold = AICombatRange.EvaluateLiveProjectiles(new V2(0f, 1.35f), 0.3f, 5.7f, 0f, null, approachShot, ref sideAp, out var loAp, hitLagSec: 0.4f, stepLook: P.StepLook);
        bool approachNotTail = liveApproachHold && loAp.Hold && !loAp.InTail;

        // Non-combat PickNonCombatDodge sets InTail only for tail-only Hold, never for approaching Hold or combined bestStand.
        var ncTail = AIHazardStep.PickNonCombatDodge(meTail.x, meTail.y, 0.3f, 5.7f, null, tailShot, loTail, true, null, null, P, 0.4f);
        var ncApproach = AIHazardStep.PickNonCombatDodge(0f, 1.35f, 0.3f, 5.7f, null, approachShot, loAp, true, null, null, P, 0.4f);
        var ncStandGround = MakeGround(0f, 0f, (x, y) => (x == 0 && y >= 0 && y <= 4) ? CombatGround.Open : CombatGround.Tile);
        var ncStandShot = new List<LiveProjectile>
        {
            new LiveProjectile { Id = 12, OwnerId = 77, X = 6f, Y = 1.35f, DirX = -1f, DirY = 0f, Speed = 10f, SpeedRead = true, Radius = 0.5f }
        };
        int sideStand = 0;
        AICombatRange.EvaluateLiveProjectiles(new V2(0f, 0f), 0.3f, 5.7f, 0f, ncStandGround, ncStandShot, ref sideStand, out var loStand, hitLagSec: 0.4f, stepLook: P.StepLook);
        var ncStandTells = new List<AIHazardStep.NonCombatTellThreat>
        {
            new AIHazardStep.NonCombatTellThreat { EntityId = 5, X = 0f, Y = -1.0f, Radius = 2.2f, Pad = 0.5f, Left = 0.4f, Hit = 30 }
        };
        var ncStand = AIHazardStep.PickNonCombatDodge(0f, 0f, 0.3f, 5.7f, ncStandGround, ncStandShot, loStand, true, _ => 500, ncStandTells, P, 0.4f);
        Program.Check(AIHazardStep.IsPassiveProjectileHold(ncTail) && AIHazardStep.IsPassiveProjectileHold(ncApproach)
            && !AIHazardStep.IsPassiveProjectileHold(ncStand), "A combined projectile and tell stop must retain priority");
        bool nonCombatHoldInTailOk = ncTail.Hold && ncTail.InTail && ncApproach.Hold && !ncApproach.InTail
            && ncStand.Kind == AIHazardStep.NonCombatDodgeKind.Projectile && ncStand.Hold && !ncStand.InTail;
        bool ownerLag = AICombatRange.HasLiveProjectileForOwner(meTail, 0.3f, tailShot, 77, 0.4f)
            && !AICombatRange.HasLiveProjectileForOwner(meTail, 0.3f, tailShot, 77, 0f);
        bool keepsBlockIn = !AICombatRange.LiveKeepsClear(meTail, new V2(0f, -1f), 5.7f, 0.3f, tailShot, AICombatRange.HoldLook, null, 0.4f);
        bool keepsAllowOut = AICombatRange.LiveKeepsClear(meTail, new V2(0f, 1f), 5.7f, 0.3f, tailShot, AICombatRange.HoldLook, null, 0.4f)
            && AICombatRange.LiveKeepsClear(meTail, new V2(-1f, 0f), 5.7f, 0.3f, tailShot, AICombatRange.HoldLook, null, 0.4f);

        // KeepsClear allows stepping outward when already inside the line during a lag-tail hold, and rejects crossing.
        bool keepsInsideOut = AICombatRange.KeepsClear(new V2(2f, 0.5f), new V2(0f, 1f), 5.7f, new V2(0f, 0f), new V2(1f, 0f), 1.1f, 0.3f);
        bool keepsInsideCross = !AICombatRange.KeepsClear(new V2(2f, 0.5f), new V2(0f, -1f), 5.7f, new V2(0f, 0f), new V2(1f, 0f), 1.1f, 0.3f);

        // Predictive Step holds through the lag tail with ImpactIn > 0 and finishes after physPass + lagTail.
        var rm = new RangeDodgeMemory();
        var R = RangeProfile.Shaman;
        var sIn = new RangeShotIn
        {
            Now = 0f, Me = new V2(5f, 1.3f), Shooter = new V2(0f, 0f),
            Phase = RangePhase.Shot, AimMe = true, HasLine = true,
            LineFrom = new V2(0f, 0f), LineDir = new V2(1f, 0f),
            ShotN = 1, ShotAge = 0f, Walk = 5.7f, Body = 0.3f, HitLagSec = 0.4f,
        };
        AICombatRange.Step(sIn, rm, R);
        sIn.Now = 0.60f; sIn.ShotAge = 0.60f;
        var oTail = AICombatRange.Step(sIn, rm, R);
        sIn.Now = 0.90f; sIn.ShotAge = 0.90f;
        var oDone = AICombatRange.Step(sIn, rm, R);
        bool stepTailOk = !oTail.Passed && oTail.Dodging && oTail.Hold && oTail.ImpactIn > 0.2f && oDone.Passed;

        // Live projectile passing normally beyond aPass is removed immediately and never double-extended as ghost.
        var lagTracker = new ProjectileLagTail();
        var mePass = new V2(-2.0f, 0.5f);
        var livePass = new List<LiveProjectile>
        {
            new LiveProjectile { Id = 101, OwnerId = 77, X = 0f, Y = 0f, DirX = 1f, DirY = 0f, Speed = 10f, Radius = 0.5f }
        };
        lagTracker.Merge(1.0f, 0.4f, mePass, 0.3f, livePass);
        livePass[0] = new LiveProjectile { Id = 101, OwnerId = 77, X = 4.0f, Y = 0f, DirX = 1f, DirY = 0f, Speed = 10f, Radius = 0.5f };
        lagTracker.Merge(1.4f, 0.4f, mePass, 0.3f, livePass);
        bool noGhostWhileAlive = livePass.Count == 1 && !livePass[0].IsGhost;
        livePass.Clear();
        lagTracker.Merge(1.45f, 0.4f, mePass, 0.3f, livePass);
        bool noDoubleExtend = livePass.Count == 0;

        // Vanished near shot stays static ghost for hitLagSec; vanished far wall shot (+5 ahead) creates no ghost.
        var wallTracker = new ProjectileLagTail();
        var meWall = new V2(0f, 0.5f);
        var liveWall = new List<LiveProjectile>
        {
            new LiveProjectile { Id = 201, OwnerId = 88, X = -0.4f, Y = 0f, DirX = 1f, DirY = 0f, Speed = 10f, Radius = 0.5f },
            new LiveProjectile { Id = 202, OwnerId = 88, X = -5.0f, Y = 0f, DirX = 1f, DirY = 0f, Speed = 10f, Radius = 0.5f },
        };
        wallTracker.Merge(2.0f, 0.4f, meWall, 0.3f, liveWall);
        liveWall.Clear();
        wallTracker.Merge(2.05f, 0.4f, meWall, 0.3f, liveWall);
        bool ghostCreatedOnlyNear = liveWall.Count == 1 && liveWall[0].Id == 201 && liveWall[0].IsGhost && Math.Abs(liveWall[0].TailLeft - 0.40f) < 1e-4f;

        // Stepping temporarily outside lateral react range (y = 3.0) keeps the ghost alive; returning at t=2.25 sees reduced TailLeft (0.20s) and blocks re-entry.
        var liveAway = new List<LiveProjectile>();
        wallTracker.Merge(2.15f, 0.4f, new V2(0f, 3.0f), 0.3f, liveAway);
        var liveBack = new List<LiveProjectile>();
        wallTracker.Merge(2.25f, 0.4f, new V2(0f, 1.3f), 0.3f, liveBack);
        int ghostSide = 0;
        bool ghostBackEval = AICombatRange.EvaluateLiveProjectiles(new V2(0f, 1.3f), 0.3f, 5.7f, 0f, null, liveBack, ref ghostSide, out var loGhostBack, hitLagSec: 0.4f, stepLook: P.StepLook);
        bool ghostSurvivesOutAndBack = liveBack.Count == 1 && liveBack[0].Id == 201 && liveBack[0].IsGhost
            && Math.Abs(liveBack[0].TailLeft - 0.20f) < 1e-3f
            && ghostBackEval && loGhostBack.Hold && loGhostBack.InTail && Math.Abs(loGhostBack.ImpactIn - 0.20f) < 1e-3f
            && !AICombatRange.LiveKeepsClear(new V2(0f, 1.3f), new V2(0f, -1f), 5.7f, 0.3f, liveBack, 0.3f, null, 0.4f);

        // Static ghost does not advance past its vanish wall in LiveKeepsClear or LiveWalksOut.
        bool ghostBounded = AICombatRange.LiveKeepsClear(new V2(2.5f, 0.5f), new V2(0f, -1f), 5.7f, 0.3f, liveWall, 0.3f, null, 0.4f);
        var ghostAndLive = new List<LiveProjectile>
        {
            liveWall[0],
            new LiveProjectile { Id = 203, OwnerId = 89, X = 2.0f, Y = 4.0f, DirX = 0f, DirY = -1f, Speed = 10f, Radius = 0.5f },
        };
        var livePrimary = new RangeLiveOut
        {
            Active = true, Dodging = true, Need = 1.1f, ImpactIn = 0.3f,
            From = new V2(2.0f, 4.0f), Dir = new V2(0f, -1f), At = 1,
        };
        bool ghostDoesNotAdvance = AICombatRange.LiveWalksOut(new V2(2.0f, 0f), new V2(1f, 0f), 0.3f, 5.7f, null, ghostAndLive, livePrimary, null, 0.4f, P.StepLook);

        liveWall.Clear();
        wallTracker.Merge(2.50f, 0.4f, meWall, 0.3f, liveWall);
        bool ghostExpired = liveWall.Count == 0;

        // QueueRangeRecHit / ClaimRangeRecHit preserves exact hit-frame player coordinates across delayed claims.
        var st = new CombatScriptState(1u);
        st.BeginFight(1, 0f);
        st.QueueRangeRecHit(7, 500L, 10.2f, 3.5f, -1.25f);
        bool claimed = st.ClaimRangeRecHit(7, 10.0f, out long recTick, out float recAt, out float recMeX, out float recMeY);
        bool coordsPreserved = claimed && recTick == 500L
            && Math.Abs(recAt - 10.2f) < 1e-4f
            && Math.Abs(recMeX - 3.5f) < 1e-4f
            && Math.Abs(recMeY - (-1.25f)) < 1e-4f;

        Program.Check(lagCalcOk && inTailFlagOk && approachNotTail && nonCombatHoldInTailOk
            && loTail.MoveX == 0f && loTail.MoveY == 0f && loTail.ImpactIn > 0f
            && ownerLag && keepsBlockIn && keepsAllowOut && keepsInsideOut && keepsInsideCross && stepTailOk
            && noGhostWhileAlive && noDoubleExtend && ghostCreatedOnlyNear && ghostSurvivesOutAndBack && ghostBounded && ghostDoesNotAdvance && ghostExpired
            && coordsPreserved,
            $"CB3-1 C3 lag tail & hitGap: lag={lagCalcOk} tail={inTailFlagOk}/{approachNotTail}/{nonCombatHoldInTailOk} owner={ownerLag} keeps={keepsBlockIn}/{keepsAllowOut}/{keepsInsideOut}/{keepsInsideCross} step={stepTailOk} noDbl={noGhostWhileAlive}/{noDoubleExtend} ghost={ghostCreatedOnlyNear}/{ghostSurvivesOutAndBack}/{ghostBounded}/{ghostDoesNotAdvance}/{ghostExpired} coords={coordsPreserved}");
    }

    // CB3-2: Graph-distance TryToward, 9x9 enclosed room RequireExit, near-gain check, and live RemainingWayBlocked.
    static void TestFleeHomeDistRequireExitAndRecheck()
    {
        // 1) TryToward follows decreasing HomeDist graph cost instead of a Euclidean-closer dead end.
        Func<int, int, bool> deadEndHall = (x, y) => y == 0 && x >= -6 && x <= 3;
        Func<int, int, int> graphDist = (x, y) => y == 0 && x >= -6 && x <= 3 ? 20 + x : AIHomeMap.None;
        var fiGraph = new CombatFlightIn
        {
            Start = (0, 0), MeX = 0f, MeY = 0f,
            Foes = new List<KeepAwayFoe> { new KeepAwayFoe(0f, 12f, 2.0f) },
            Open = deadEndHall,
            ChaserDist = 12f, ChaserZone = 2.0f, PreferRetreat = true,
            HasRetreat = true, RetreatTile = (20, 0), RetreatLabel = "기지",
            HomeDist = graphDist, HomeStartCost = 20,
        };
        var planGraph = AICombatFlee.PlanFlight(fiGraph, P);
        bool graphTowardOk = planGraph.Ok && planGraph.Kind == CombatFlightKind.Toward && planGraph.Dest.x <= -2;

        // 2) Hand-calculated 9x9 closed room [-4..4]^2 with foe at (0,0) zone 3.4, contact start (-2,0): RequireExit must fail.
        var roomFoes = new List<KeepAwayFoe> { new KeepAwayFoe(0f, 0f, 3.4f) };
        Func<int, int, bool> closedRoom = (x, y) => Math.Abs(x) <= 4 && Math.Abs(y) <= 4;
        var fiClosed = new CombatFlightIn
        {
            Start = (-2, 0), MeX = -2f, MeY = 0f, Foes = roomFoes, Open = closedRoom,
            ChaserDist = 2f, ChaserZone = 3.4f, RequireExit = true,
        };
        var planClosed = AICombatFlee.PlanFlight(fiClosed, P);

        // Opening a door at (-5,0) + corridor (-6,0)..(-12,0) accepts only the door escape, not the opposite corner.
        Func<int, int, bool> doorRoom = (x, y) => (Math.Abs(x) <= 4 && Math.Abs(y) <= 4) || (y == 0 && x <= -5 && x >= -12);
        var fiDoor = fiClosed; fiDoor.Open = doorRoom;
        var planDoor = AICombatFlee.PlanFlight(fiDoor, P);
        bool roomExitOk = !planClosed.Ok && planDoor.Ok && planDoor.Dest.x <= -5 && planDoor.Dest.y == 0;

        // 3) TryToward under RequireExit rejects candidates with near - nearNow < FleeTowardMinGain even when HomeDist improves.
        var sideFoes = new List<KeepAwayFoe> { new KeepAwayFoe(0f, 4f, 2.0f) };
        Func<int, int, bool> lOpen = (x, y) => (y == 0 && x >= 0 && x <= 3) || (x == 3 && y <= 0 && y >= -12);
        Func<int, int, int> lHome = (x, y) => (x == 3 && y <= 0 && y >= -12) ? 17 : (y == 0 && x >= 0 && x <= 3 ? 20 - x : AIHomeMap.None);
        var fiGain = new CombatFlightIn
        {
            Start = (0, 0), MeX = 0f, MeY = 0f, Foes = sideFoes, Open = lOpen,
            ChaserDist = 4f, ChaserZone = 2.0f, PreferRetreat = true, HasRetreat = true, RetreatTile = (20, 0), RetreatLabel = "기지",
            HomeDist = lHome, HomeStartCost = 20, RequireExit = true,
        };
        var planGain = AICombatFlee.PlanFlight(fiGain, P);
        bool towardGainOk = planGain.Ok && planGain.Kind == CombatFlightKind.Toward && planGain.Dest.y <= -2;

        // 4) RemainingWayBlocked: straight escape from a close rear chaser (zone 3.4) returns false; front or dest invasion returns true.
        var way = new List<(int x, int y)> { (1, 0), (2, 0), (3, 0), (4, 0), (5, 0) };
        var rearChaser = new List<KeepAwayFoe> { new KeepAwayFoe(0f, 0f, 3.4f) };
        bool rearStraightOk = !AICombatFlee.RemainingWayBlocked((1, 0), way, (5, 0), rearChaser, P);
        var frontInvader = new List<KeepAwayFoe> { new KeepAwayFoe(0f, 0f, 3.4f), new KeepAwayFoe(3f, 2f, 2.2f) };
        bool frontBlocked = AICombatFlee.RemainingWayBlocked((1, 0), way, (5, 0), frontInvader, P);
        var destInvader = new List<KeepAwayFoe> { new KeepAwayFoe(5f, 0f, 2.2f) };
        bool destBlocked = AICombatFlee.RemainingWayBlocked((1, 0), way, (5, 0), destInvader, P);

        // 5) First unreached PathTiles step invasion is detected when included; distant destination beyond look horizon does not false-block.
        var firstStepWay = new List<(int x, int y)> { (0, 0), (1, 0), (2, 0), (3, 0), (4, 0), (5, 0) };
        var firstStepFoe = new List<KeepAwayFoe> { new KeepAwayFoe(2f, 0f, 2.2f) };
        bool firstStepBlocked = AICombatFlee.RemainingWayBlocked((0, 0), firstStepWay, (5, 0), firstStepFoe, P, destWithinLook: true);
        var farDestFoe = new List<KeepAwayFoe> { new KeepAwayFoe(15f, 0f, 2.2f) };
        bool farDestIgnored = !AICombatFlee.RemainingWayBlocked((0, 0), firstStepWay, (15, 0), farDestFoe, P, destWithinLook: false);

        // 6) L-corner chaser 3.0 tiles behind (zone 3.4): corner step (1,0) is 3.16 tiles (< 3.0 + 0.2), so PlanFlight fails with no alternate;
        //    dynamic recheck keeps the current flee path instead of invoking FleeCannot.
        var lCornerFoe = new List<KeepAwayFoe> { new KeepAwayFoe(0f, -3f, 3.4f) };
        var lCornerWay = new List<(int x, int y)> { (0, 0), (1, 0), (2, 0), (3, 0) };
        bool lCornerDetected = AICombatFlee.RemainingWayBlocked((0, 0), lCornerWay, (3, 0), lCornerFoe, P, destWithinLook: true);
        Func<int, int, bool> lCornerOpen = (x, y) => (x == 0 && y <= 0 && y >= -4) || (y == 0 && x >= 0 && x <= 4);
        var lCornerPlan = AICombatFlee.PlanFlight(new CombatFlightIn
        {
            Start = (0, 0), MeX = 0f, MeY = 0f, Foes = lCornerFoe, Open = lCornerOpen,
            ChaserDist = 3f, ChaserZone = 3.4f,
        }, P);
        bool lCornerNoAlt = !lCornerPlan.Ok;

        Program.Check(graphTowardOk && roomExitOk && towardGainOk && rearStraightOk && frontBlocked && destBlocked
            && firstStepBlocked && farDestIgnored && lCornerDetected && lCornerNoAlt,
            $"CB3-2 C4+B-1 flee: graph={graphTowardOk}({planGraph.Dest.x}) room={roomExitOk}(closed={planClosed.Ok},door={planDoor.Ok}@{planDoor.Dest.x},{planDoor.Dest.y}) gain={towardGainOk}({planGain.Dest.x},{planGain.Dest.y}) recheck={rearStraightOk}/{frontBlocked}/{destBlocked}/{firstStepBlocked}/{farDestIgnored}/{lCornerDetected}/{lCornerNoAlt}");
    }

    // CB3-3: MeleeAttackDanger pending/immune, PickSideTellDodge weighing/wall/stand, and ShiftDeferredByDodge immediate re-observe.
    static void TestSideTellDodgeAndShiftDeferred()
    {
        var frPending = new CombatFoeRead { Phase = 2, SinceTellEnd = 0.05f, HitMeAgo = -1f };
        bool dPend = AICombatBody.MeleeAttackDanger(frPending, P, out bool t1, out bool p1, out float hi1, out _);
        bool pendingOk = dPend && !t1 && p1 && Math.Abs(hi1 - 0.15f) < 1e-3f;

        var frImmune = new CombatFoeRead { Phase = 2, SinceTellEnd = 0.05f, HitMeAgo = 0.1f };
        bool dImm = AICombatBody.MeleeAttackDanger(frImmune, P, out _, out _, out _, out float immLeft);
        bool immuneOk = !dImm && immLeft > 0.5f;

        // Zero-alloc AIChargeMath.RunLeft matches ChargeView overload (TD1: speed=4, maxRun=3s -> 12.9 tiles anticipation, 5.5 tiles at 2s charging).
        float laneAnt = AIChargeMath.RunLeft(ChargePhase.Anticipation, 0f, 4f, 3f) + 1.5f;
        float laneChg = AIChargeMath.RunLeft(ChargePhase.Charging, 2f, 4f, 3f) + 1.5f;
        float viewAnt = AIChargeMath.RunLeft(new ChargeView { phase = ChargePhase.Anticipation, phaseElapsed = 0f }, 4f, 3f) + 1.5f;
        float viewChg = AIChargeMath.RunLeft(new ChargeView { phase = ChargePhase.Charging, phaseElapsed = 2f }, 4f, 3f) + 1.5f;
        bool chargeLaneOk = Math.Abs(laneAnt - 12.9f) < 1e-3f && Math.Abs(laneChg - 5.5f) < 1e-3f
            && Math.Abs(laneAnt - viewAnt) < 1e-5f && Math.Abs(laneChg - viewChg) < 1e-5f
            && laneAnt >= 10f;

        // PickSideTellDodge weighs a pending melee tell (Left = 0.15s) + second tell + projectile shotCost.
        var tells = new List<AIHazardStep.NonCombatTellThreat>
        {
            new AIHazardStep.NonCombatTellThreat { EntityId = 1, X = -1.7f, Y = 0f, Radius = 2.5f, Pad = 0.5f, Left = 0.15f, Hit = 80 },
            new AIHazardStep.NonCombatTellThreat { EntityId = 2, X = 0.6f, Y = 1.8f, Radius = 2.5f, Pad = 0.5f, Left = 0.30f, Hit = 80 },
        };
        var openG = MakeGround(0f, 0f, (x, y) => CombatGround.Open);
        bool pickedOpen = AIHazardStep.PickSideTellDodge(0f, 0f, 1f, 0f, 5.7f, 0f, openG, tells, (x, y) => y < -0.95f ? 100 : 0, P, out float mx1, out float my1);
        int dmgPicked = AIHazardStep.Remains(0f, 0f, mx1, my1, 5.7f, 0f, openG, tells, P) + (my1 < -0.95f ? 100 : 0);
        int dmgBad = AIHazardStep.Remains(0f, 0f, -1f, 0f, 5.7f, 0f, openG, tells, P);
        bool weighedOk = pickedOpen && mx1 > 0.3f && dmgPicked == 0 && dmgBad >= 80;

        // Wall at (1, 0) fails StepOk so (+1, 0) is rejected.
        var wallEast = MakeGround(0f, 0f, (x, y) => x == 1 && y == 0 ? CombatGround.Tile : CombatGround.Open);
        var tellWest = new List<AIHazardStep.NonCombatTellThreat>
        {
            new AIHazardStep.NonCombatTellThreat { EntityId = 1, X = -1.7f, Y = 0f, Radius = 2.5f, Pad = 0.5f, Left = 0.15f, Hit = 80 },
        };
        bool pickedWall = AIHazardStep.PickSideTellDodge(0f, 0f, 1f, 0f, 5.7f, 0f, wallEast, tellWest, null, P, out float mxW, out float myW);
        bool wallExcluded = pickedWall && wallEast.StepOk(0f, 0f, mxW, myW, P.StepLook, out _, out _, out _);

        // Standing (0, 0) is chosen when every moving direction takes strictly more damage than standing.
        var bigTell = new List<AIHazardStep.NonCombatTellThreat>
        {
            new AIHazardStep.NonCombatTellThreat { EntityId = 1, X = 0f, Y = 0f, Radius = 4.0f, Pad = 0.5f, Left = 0.15f, Hit = 50 },
        };
        bool pickedStand = AIHazardStep.PickSideTellDodge(0f, 0f, 1f, 0f, 5.7f, 0f, openG, bigTell,
            (x, y) => (x == 0f && y == 0f) ? 0 : 200, P, out float mxS, out float myS);
        bool standOk = pickedStand && mxS == 0f && myS == 0f;

        // Hook + CategoryShift: dodging defers shift and latches ShiftDeferredByDodge; ending dodge triggers immediate observe & shift without 1s wait.
        var st = new CombatScriptState(2u);
        st.BeginFight(1, 0f);
        st.TakeOver(0f);
        st.Category = CombatFightCategory.Melee1;
        st.ObserveOwed = false;
        st.LastHeavyAt = 1.0f;
        st.LastLightAt = 1.0f;
        var obMany = new CombatObserved { FightOn = true, FightN = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.ManyRanged, Threats = 2, Mine = 2 };
        var hi1In = new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = true, Now = 1.25f, Event = true, Dodging = true };
        var o1 = AICombatScript.Hook(hi1In, st, P, _ => obMany, () => true, null);
        bool deferredOk = o1.Observed && !o1.Shifted && st.ShiftDeferredByDodge && st.Category == CombatFightCategory.Melee1;

        var hi2In = new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = true, Now = 1.30f, Event = false, Urgent = false, Dodging = false };
        var o2 = AICombatScript.Hook(hi2In, st, P, _ => obMany, () => true, null);
        bool immediateShiftOk = o2.Observed && o2.Shifted && o2.ShiftTo == CombatFightCategory.ManyRanged && !st.ShiftDeferredByDodge;

        Program.Check(pendingOk && immuneOk && chargeLaneOk && weighedOk && wallExcluded && standOk && deferredOk && immediateShiftOk,
            $"CB3-3 C15 side-tell & deferred shift: pend={pendingOk} imm={immuneOk} chg={chargeLaneOk}({laneAnt:F1}/{laneChg:F1}) weigh={weighedOk}({dmgPicked}/{dmgBad}) wall={wallExcluded} stand={standOk} shift={deferredOk}/{immediateShiftOk}");
    }

    // CB3-4: EscapedByHealth preserves QuietEatDue while clearing FleeHealth so same-FightN many shift works; FleePending & BOS33/BOS34 preserved.
    static void TestHealthEscapeManyShiftAndFleeReasons()
    {
        var st = new CombatScriptState(3u);
        st.BeginFight(10, 0f);
        st.TakeOver(0f);
        st.Category = CombatFightCategory.Melee1;
        st.FleeOrder = true;
        st.Fleeing = true;
        st.FleeHealth = true;
        st.FleeEarlyHealth = true;
        st.FleeWhy = "체력 이탈";
        st.EscapeEnd(5.0f, "달아남", 40, 1);

        bool escStateOk = st.EscapedByHealth && !st.FleeHealth && !st.FleeEarlyHealth && !st.IsFleeingNow
            && st.FleeWhy == "체력 이탈"
            && AICombatScript.QuietEatDue(st, 5.5f, -999f, P);

        // Re-engage in the same FightN=10, then observe 2 foes -> CategoryShift succeeds.
        var obSolo = new CombatObserved { FightOn = true, FightN = 10, Safety = CombatSafety.Ok, Category = CombatFightCategory.Melee1, Threats = 1, Mine = 1 };
        var oTake = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 10, Now = 6.0f, Candidate = true }, st, P, _ => obSolo, () => true, null);
        bool reengagedOk = oTake.Start && st.InCharge && !st.IsFleeingNow && !st.FleeHealth;

        var obMany = new CombatObserved { FightOn = true, FightN = 10, Safety = CombatSafety.Ok, Category = CombatFightCategory.ManyRanged, Threats = 2, Mine = 2 };
        var oShift = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 10, SkillMine = true, Now = 6.5f, Event = true }, st, P, _ => obMany, () => true, null);
        bool shiftedSameFight = oShift.Shifted && oShift.ShiftTo == CombatFightCategory.ManyRanged;

        // FleePending preserves flee reasons on takeover; normal takeover clears them.
        var stPend = new CombatScriptState(4u);
        stPend.BeginFight(11, 0f);
        stPend.FleeHealth = true;
        stPend.LatchFleePending("① pending", 1.0f, P);
        AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 11, Now = 1.05f, Candidate = true }, stPend, P, _ => new CombatObserved { FightOn = true, FightN = 11, Safety = CombatSafety.Ok, Category = CombatFightCategory.Melee1, Threats = 1, Mine = 1 }, () => true, null);
        bool pendingPreserved = stPend.FleeHealth;

        var stNorm = new CombatScriptState(5u);
        stNorm.BeginFight(12, 0f);
        stNorm.FleeHealth = true;
        AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 12, Now = 2.0f, Candidate = true }, stNorm, P, _ => new CombatObserved { FightOn = true, FightN = 12, Safety = CombatSafety.Ok, Category = CombatFightCategory.Melee1, Threats = 1, Mine = 1 }, () => true, null);
        bool normalCleared = !stNorm.FleeHealth;

        // BOS33/BOS34 regression: active survival flee blocks boss-assist cancellation.
        var stBoss = new CombatScriptState(6u);
        stBoss.BeginFight(13, 0f);
        stBoss.TakeOver(0f);
        stBoss.BossFlee = true;
        stBoss.Fleeing = true;
        stBoss.FleeHealth = true;
        stBoss.FleePriorSurvival = true;
        stBoss.ObserveOwed = true;
        var obBossAllow = new CombatObserved { FightOn = true, FightN = 13, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, HasBossEntityId = true, BossEntityId = 99, Threats = 1, Mine = 1 };
        var oBoss = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 13, SkillMine = true, Now = 3.0f }, stBoss, P, _ => obBossAllow, () => true, null);
        bool bossSurvivalKept = !oBoss.CancelBossFleeToAssist && !stBoss.BossAllowed && stBoss.BossFlee;

        // CancelBossFleeToAssist clears flee reasons while preserving display FleeWhy.
        var stAssist = new CombatScriptState(7u);
        stAssist.BeginFight(14, 0f);
        stAssist.TakeOver(0f);
        stAssist.BossFlee = true;
        stAssist.Fleeing = true;
        stAssist.FleeWhy = "보스 회피";
        stAssist.ObserveOwed = true;
        var obBossAllow14 = new CombatObserved { FightOn = true, FightN = 14, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, HasBossEntityId = true, BossEntityId = 99, Threats = 1, Mine = 1 };
        var oAssist = AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 14, SkillMine = true, Now = 4.0f }, stAssist, P, _ => obBossAllow14, () => true, null);
        bool assistKeepsWhy = oAssist.CancelBossFleeToAssist && !stAssist.BossFlee && !stAssist.IsFleeingNow && stAssist.FleeWhy == "보스 회피";

        Program.Check(escStateOk && reengagedOk && shiftedSameFight && pendingPreserved && normalCleared && bossSurvivalKept && assistKeepsWhy,
            $"CB3-4 R1 flee reasons: esc={escStateOk} re={reengagedOk} shift={shiftedSameFight} pend={pendingPreserved} norm={normalCleared} boss={bossSurvivalKept} assist={assistKeepsWhy}");
    }

    // CB3-5: LiveWayClears aligns with WalkOnGround StepOk (0.70) and prefers stepOk directions even on forced dodge.
    static void TestLiveWayClearsStepOk()
    {
        // Solid wall at (0, 1) -> edge at y = +0.5; me at (0, -0.05) has 0.55 clearance to +y (FreeRun >= 0.45 but StepOk(0.70) == false).
        var g = MakeGround(0f, -0.05f, (x, y) => y >= 1 ? CombatGround.Tile : CombatGround.Open);
        var me = new V2(0f, -0.05f);
        bool northStepBlocked = !g.StepOk(me.x, me.y, 0f, 1f, P.StepLook, out _, out _, out _)
            && g.FreeRun(me.x, me.y, 0f, 1f, 2f) >= 0.45f;
        bool southStepOpen = g.StepOk(me.x, me.y, 0f, -1f, P.StepLook, out _, out _, out _);

        var projs = new List<LiveProjectile>
        {
            new LiveProjectile { Id = 301, OwnerId = 50, X = -4.0f, Y = -0.05f, DirX = 1f, DirY = 0f, Speed = 10f, Radius = 0.5f }
        };
        int side = 1; // prefers +y if both were equal
        bool okNormal = AICombatRange.EvaluateLiveProjectiles(me, 0.3f, 5.7f, 0f, g, projs, ref side, out var loNormal, stepLook: P.StepLook);
        bool choseSouthNormal = okNormal && !loNormal.Hold && loNormal.MoveY < -0.5f;

        // Forced dodge (imminent shot at x = -0.6): +40 stepOk priority still selects open -y over wall-blocked +y.
        var projsForced = new List<LiveProjectile>
        {
            new LiveProjectile { Id = 302, OwnerId = 50, X = -0.6f, Y = -0.05f, DirX = 1f, DirY = 0f, Speed = 10f, Radius = 0.5f }
        };
        int sideF = 1;
        bool okForced = AICombatRange.EvaluateLiveProjectiles(me, 0.3f, 5.7f, 0f, g, projsForced, ref sideF, out var loForced, stepLook: P.StepLook);
        bool choseSouthForced = okForced && !loForced.Hold && loForced.MoveY < -0.5f;

        Program.Check(northStepBlocked && southStepOpen && choseSouthNormal && choseSouthForced,
            $"CB3-5 C16-3 StepOk align: northBlk={northStepBlocked} southOpen={southStepOpen} norm={choseSouthNormal}({loNormal.MoveY:F2}) forced={choseSouthForced}({loForced.MoveY:F2})");
    }

    // CB3-6: ManyMode.Stand safely approaches out-of-range targets with MoveAsIs and respects walls/shots/guards.
    static void TestManyStandApproach()
    {
        var openG = MakeGround(0f, 0f, (x, y) => CombatGround.Open);
        var farThreats = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Name = "A", Kind = ManyKind.Melee, X = 13f, Y = 0f, Dist = 13f, Zone = 2f, Band = 6f, Chase = 3f, Hp = 50, HitsLeft = 2, LineOpen = true, TargetsMe = true, ShotGateOk = true, MeleeQuiet = true },
            new ManyThreat { Id = 2, Name = "B", Kind = ManyKind.Melee, X = 14f, Y = 2f, Dist = 14.14f, Zone = 2f, Band = 6f, Chase = 3f, Hp = 50, HitsLeft = 2, LineOpen = true, TargetsMe = true, ShotGateOk = true, MeleeQuiet = true },
        };

        var oOpen = AICombatMany.Frame(new ManyFrameIn
        {
            Now = 1f, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = farThreats, G = openG,
            CanShoot = true, ShootMax = 10f,
        }, new ManyMemory(), P);
        bool openApproachOk = oOpen.Mode == ManyMode.Stand && oOpen.MoveX > 0.9f && oOpen.MoveAsIs && !oOpen.Shoot;

        // Wall straight ahead at (1, 0) causes +/-30 or +/-60 safe detour with MoveAsIs.
        var wallEast = MakeGround(0f, 0f, (x, y) => x == 1 && y == 0 ? CombatGround.Tile : CombatGround.Open);
        var oDetour = AICombatMany.Frame(new ManyFrameIn
        {
            Now = 1f, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = farThreats, G = wallEast,
            CanShoot = true, ShootMax = 10f,
        }, new ManyMemory(), P);
        bool detourOk = oDetour.Mode == ManyMode.Stand && oDetour.MoveX > 0.3f && Math.Abs(oDetour.MoveY) > 0.3f && oDetour.MoveAsIs;

        // ShotCost blocking every angle keeps character safely standing.
        var oShotBlock = AICombatMany.Frame(new ManyFrameIn
        {
            Now = 1f, MeX = 0f, MeY = 0f, WalkEff = 5.7f, T = farThreats, G = openG,
            CanShoot = true, ShootMax = 10f, ShotCost = (x, y) => 100,
        }, new ManyMemory(), P);
        bool shotBlockOk = oShotBlock.Mode == ManyMode.Stand && oShotBlock.MoveX == 0f && oShotBlock.MoveY == 0f && !oShotBlock.MoveAsIs;

        // Guard flags suppress Stand approach.
        var oSafeRet = AICombatMany.Frame(new ManyFrameIn { Now = 1f, WalkEff = 5.7f, T = farThreats, G = openG, CanShoot = true, ShootMax = 10f, SafeRetreat = true }, new ManyMemory(), P);
        var oRepos = AICombatMany.Frame(new ManyFrameIn { Now = 1f, WalkEff = 5.7f, T = farThreats, G = openG, CanShoot = true, ShootMax = 10f, Reposition = true }, new ManyMemory(), P);
        var oNoStrike = AICombatMany.Frame(new ManyFrameIn { Now = 1f, WalkEff = 5.7f, T = farThreats, G = openG, CanShoot = true, ShootMax = 10f, NoStrike = true }, new ManyMemory(), P);
        var oZeroRange = AICombatMany.Frame(new ManyFrameIn { Now = 1f, WalkEff = 5.7f, T = farThreats, G = openG, CanShoot = true, ShootMax = 0f }, new ManyMemory(), P);
        bool guardsOk = !oSafeRet.MoveAsIs && oSafeRet.MoveX == 0f
            && !oRepos.MoveAsIs && oRepos.MoveX == 0f
            && !oNoStrike.MoveAsIs && oNoStrike.MoveX == 0f
            && !oZeroRange.MoveAsIs && oZeroRange.MoveX == 0f;

        Program.Check(openApproachOk && detourOk && shotBlockOk && guardsOk,
            $"CB3-6 C16-2 ManyMode.Stand approach: open={openApproachOk} detour={detourOk}({oDetour.MoveX:F2},{oDetour.MoveY:F2}) shotBlk={shotBlockOk} guards={guardsOk}");
    }

    // CB3-7: Flee hazard detour, narrow-corridor fallback, hazard-start escape, live recheck, r=0 avoid zone, and WalkOnGround avoidTile.
    static void TestFleeHazardAvoidanceAndFallback()
    {
        var chaser = new List<KeepAwayFoe> { new KeepAwayFoe(-2f, 0f, 1.5f) };
        var retreatWay = new List<(int x, int y)>();
        for (int x = 1; x <= 10; x++) retreatWay.Add((x, 0));

        // 1) PlanFlight: 2-tile corridor detours around hazard on RetreatWay; 1-tile corridor falls back with ThroughHazard;
        //    starting on a hazard still exits on Pass 1 without ThroughHazard; Hazard == null keeps baseline behavior.
        Func<int, int, bool> twoWide = (x, y) => (y == 0 || y == 1) && x >= -2 && x <= 10;
        var fiDetour = new CombatFlightIn
        {
            Start = (0, 0), MeX = 0f, MeY = 0f, Foes = chaser, Open = twoWide,
            ChaserDist = 2f, ChaserZone = 1.0f, PreferRetreat = true,
            HasRetreat = true, RetreatTile = (10, 0), RetreatLabel = "기지",
            RetreatWay = retreatWay,
            Hazard = (x, y) => x == 2 && y == 0,
        };
        var pDetour = AICombatFlee.PlanFlight(fiDetour, P);
        bool detourOk = pDetour.Ok && !pDetour.ThroughHazard && pDetour.Way != null
            && !pDetour.Way.Exists(t => t.x == 2 && t.y == 0);

        Func<int, int, bool> oneWide = (x, y) => y == 0 && x >= 0 && x <= 10;
        var fiFallback = new CombatFlightIn
        {
            Start = (0, 0), MeX = 0f, MeY = 0f, Foes = chaser, Open = oneWide,
            ChaserDist = 2f, ChaserZone = 1.0f, PreferRetreat = true,
            HasRetreat = true, RetreatTile = (10, 0), RetreatLabel = "기지",
            RetreatWay = retreatWay,
            Hazard = (x, y) => x == 1 && y == 0,
        };
        var pFallback = AICombatFlee.PlanFlight(fiFallback, P);
        bool fallbackOk = pFallback.Ok && pFallback.ThroughHazard && pFallback.Kind == CombatFlightKind.Retreat;

        var startRetreatWay = new List<(int x, int y)> { (0, 0) };
        startRetreatWay.AddRange(retreatWay);
        var fiStartHaz = fiFallback;
        fiStartHaz.RetreatWay = startRetreatWay;
        fiStartHaz.Hazard = (x, y) => x == 0 && y == 0;
        var pStartHazRetreat = AICombatFlee.PlanFlight(fiStartHaz, P);
        var fiStartHazAway = fiStartHaz;
        fiStartHazAway.HasRetreat = false;
        fiStartHazAway.RetreatWay = null;
        var pStartHazAway = AICombatFlee.PlanFlight(fiStartHazAway, P);
        bool startHazOk = pStartHazRetreat.Ok && !pStartHazRetreat.ThroughHazard
            && pStartHazAway.Ok && !pStartHazAway.ThroughHazard;

        var fiNoHaz = fiFallback;
        fiNoHaz.Hazard = null;
        var pNoHaz = AICombatFlee.PlanFlight(fiNoHaz, P);
        bool noHazCompatOk = pNoHaz.Ok && !pNoHaz.ThroughHazard && pNoHaz.Kind == CombatFlightKind.Retreat;

        // Pass 1 without any hazard rejection skips the redundant pass 2 search.
        int openCallsSafeHaz = 0, openCallsBase = 0, hazCallsNoReject = 0;
        var blockedFoe = new List<KeepAwayFoe> { new KeepAwayFoe(1f, 0f, 2.5f) };
        var fiNoReject = new CombatFlightIn
        {
            Start = (0, 0), MeX = 0f, MeY = 0f, Foes = blockedFoe,
            Open = (x, y) => { openCallsSafeHaz++; return y == 0 && x >= 0 && x <= 1; },
            ChaserDist = 1f, ChaserZone = 2.0f, PreferRetreat = false,
            Hazard = (x, y) => { hazCallsNoReject++; return false; },
        };
        var pNoReject = AICombatFlee.PlanFlight(fiNoReject, P);
        var fiNoRejectBase = fiNoReject;
        fiNoRejectBase.Open = (x, y) => { openCallsBase++; return y == 0 && x >= 0 && x <= 1; };
        fiNoRejectBase.Hazard = null;
        var pNoRejectBase = AICombatFlee.PlanFlight(fiNoRejectBase, P);
        bool noRedundantPass2Ok = !pNoReject.Ok && !pNoReject.ThroughHazard && !pNoReject.HazardRejected
            && !pNoRejectBase.Ok && hazCallsNoReject == 1 && openCallsSafeHaz == openCallsBase;

        // NoHazardFallback suppresses pass 2 fallback while reporting HazardRejected.
        var fiNoFb = fiFallback;
        fiNoFb.NoHazardFallback = true;
        var pNoFb = AICombatFlee.PlanFlight(fiNoFb, P);
        bool noFallbackFlagOk = !pNoFb.Ok && !pNoFb.ThroughHazard && pNoFb.HazardRejected;

        // 2) RemainingWayBlocked: detects hazard on k >= 1 and destWithinLook with empty or non-empty foes, while ignoring start.
        var emptyFoes = new List<KeepAwayFoe>();
        var farFoes = new List<KeepAwayFoe> { new KeepAwayFoe(0f, 20f, 1.5f) };
        var remWay = new List<(int x, int y)> { (0, 0), (1, 0), (2, 0), (3, 0) };
        var onlyStartWay = new List<(int x, int y)> { (0, 0) };
        Func<int, int, bool> hMid = (x, y) => x == 2 && y == 0;
        Func<int, int, bool> hDest = (x, y) => x == 3 && y == 0;
        Func<int, int, bool> hStart = (x, y) => x == 0 && y == 0;
        bool recheckOk = AICombatFlee.RemainingWayBlocked((0, 0), remWay, (3, 0), emptyFoes, P, destWithinLook: false, hazard: hMid)
            && AICombatFlee.RemainingWayBlocked((0, 0), onlyStartWay, (3, 0), emptyFoes, P, destWithinLook: true, hazard: hDest)
            && !AICombatFlee.RemainingWayBlocked((0, 0), onlyStartWay, (3, 0), emptyFoes, P, destWithinLook: false, hazard: hDest)
            && !AICombatFlee.RemainingWayBlocked((0, 0), remWay, (3, 0), emptyFoes, P, destWithinLook: true, hazard: hStart)
            && AICombatFlee.RemainingWayBlocked((0, 0), remWay, (3, 0), farFoes, P, destWithinLook: true, hazard: hMid)
            && !AICombatFlee.RemainingWayBlocked((0, 0), remWay, (3, 0), farFoes, P, destWithinLook: true, hazard: hStart)
            && !AICombatFlee.RemainingWayBlocked((0, 0), remWay, (3, 0), farFoes, P, destWithinLook: true, hazard: null);

        // 3) AITravelRules.AvoidTileBlocked with r = 0 blocks only the exact trap tile and allows stepping off from on top of it.
        var r0Zones = new[] { (2, 0, 0) };
        bool avoidR0Ok = AITravelRules.AvoidTileBlocked(r0Zones, 2, 0, 0f, 0f)
            && !AITravelRules.AvoidTileBlocked(r0Zones, 2, 1, 0f, 0f)
            && !AITravelRules.AvoidTileBlocked(r0Zones, 1, 0, 0f, 0f)
            && !AITravelRules.AvoidTileBlocked(r0Zones, 2, 1, 2f, 0f)
            && !AITravelRules.AvoidTileBlocked(r0Zones, 3, 0, 2f, 0f)
            && AITravelRules.AvoidTileBlocked(r0Zones, 2, 0, 2f, 0f);

        // 4) HazardSkillScene.CombatScriptSkill.RealWalkOnGround(avoidTile): turns to a safe alt when straight is hazardous,
        //    and falls back to the straight step when every allowed direction is hazardous.
        HazardSkillScene.Scene.Reset();
        var hw = new HazardSkillScene.World();
        var openG = MakeGround(0f, 0f, (x, y) => CombatGround.Open);
        var wkTurn = HazardSkillScene.CombatWalkState.Initial;
        var mvTurn = HazardSkillScene.CombatScriptSkill.RealWalkOnGround(ref wkTurn, hw, openG, float3.zero, new float2(1f, 0f), 10f, 5, (x, y) => x == 1 && y == 0);
        var wkFb = HazardSkillScene.CombatWalkState.Initial;
        var mvFb = HazardSkillScene.CombatScriptSkill.RealWalkOnGround(ref wkFb, hw, openG, float3.zero, new float2(1f, 0f), 10f, 5, (x, y) => true);
        var wkAlts1 = HazardSkillScene.CombatWalkState.Initial;
        var mvAlts1 = HazardSkillScene.CombatScriptSkill.RealWalkOnGround(ref wkAlts1, hw, openG, float3.zero, new float2(1f, 0f), 10f, 1, (x, y) => x == 1 && y == 0);
        // Blocked diagonal corner (+45 deg -> (1,1)) is not treated as safe; picks open safe diagonal (-45 deg -> (1,-1)).
        var diagWallG = MakeGround(0f, 0f, (x, y) => (x == 1 && y == 1) ? CombatGround.Tile : CombatGround.Open);
        var wkDiagWall = HazardSkillScene.CombatWalkState.Initial;
        var mvDiagWall = HazardSkillScene.CombatScriptSkill.RealWalkOnGround(ref wkDiagWall, hw, diagWallG, float3.zero, new float2(1f, 0f), 10f, 5, (x, y) => x == 1 && y == 0);
        HazardSkillScene.Scene.Reset();
        bool walkAvoidOk = mvTurn.x > 0.6f && mvTurn.y > 0.6f && wkTurn.Turned && !wkTurn.Blocked
            && mvFb.x > 0.99f && Math.Abs(mvFb.y) < 1e-4f && !wkFb.Turned && !wkFb.Blocked
            && mvAlts1.x > 0.99f && Math.Abs(mvAlts1.y) < 1e-4f && !wkAlts1.Turned && !wkAlts1.Blocked
            && mvDiagWall.x > 0.6f && mvDiagWall.y < -0.6f && wkDiagWall.Turned && !wkDiagWall.Blocked;

        Program.Check(detourOk && fallbackOk && startHazOk && noHazCompatOk && noRedundantPass2Ok && noFallbackFlagOk && recheckOk && avoidR0Ok && walkAvoidOk,
            $"CB3-7 flee hazard avoid/fallback: detour={detourOk} fb={fallbackOk} startHaz={startHazOk} compat={noHazCompatOk} noDup={noRedundantPass2Ok} noFb={noFallbackFlagOk} recheck={recheckOk} r0={avoidR0Ok} walk={walkAvoidOk}");
    }
}
