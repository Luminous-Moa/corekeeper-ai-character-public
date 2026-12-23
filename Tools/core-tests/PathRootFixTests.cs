using System;
using System.Collections.Generic;

// Unit tests for directional edge A*, short-lived stuck-edge memory, default stuck cap,
// PlanFrom directional edge exclusion, and compound leaf collision filtering.
public static class PathRootFixTests
{
    private static AITravelRules.Cell C(int x, int y) => new AITravelRules.Cell(x, y);

    private static AICritterWalk.Leaf Leaf(uint belongsTo, uint collidesWith, bool solid = true, int group = 0)
        => new AICritterWalk.Leaf { BelongsTo = belongsTo, CollidesWith = collidesWith, Solid = solid, Group = group };

    public static void Run()
    {
        DirectionalEdgeDetour();
        DirectionalEdgeAvoidingAndPlanFrom();
        StuckEdgeMemoryLifecycle();
        DefaultStuckCapRule();
        CompoundLeafCollisionFilter();
    }

    // 1. Bed-mattress escape scenario: blocking only (3,0)->(3,-1) forces an east/west detour to (3,-5)
    // without blocking (3,-1) itself from the side.
    private static void DirectionalEdgeDetour()
    {
        var map = new Dictionary<AITravelRules.Cell, bool>();
        for (int x = 0; x <= 6; x++)
            for (int y = -6; y <= 3; y++)
                map[C(x, y)] = true;
        // 1x2 solid object footprint at (3,0) and (3,1) in observed map (static occupancy kept closed).
        map[C(3, 0)] = false;
        map[C(3, 1)] = false;

        var start = C(3, 0);
        var goal = C(3, -5);
        Func<AITravelRules.Cell, AITravelRules.Cell, bool> edgeAllowed =
            (from, to) => !(from.X == 3 && from.Y == 0 && to.X == 3 && to.Y == -1);

        var path = AITravelRules.KnownPathToward(start, goal, map, null, 0f, null, AITravelRules.WalkMaxCells, edgeAllowed, out bool capped, out int dequeued);
        bool valid = path != null && !capped && dequeued > 0 && path.Count >= 7;
        bool firstSide = valid && ((path[0].X == 2 && path[0].Y == 0) || (path[0].X == 4 && path[0].Y == 0));
        bool endsGoal = valid && path[path.Count - 1].Equals(goal);
        bool noBlockedEdge = valid;
        if (valid)
        {
            var prev = start;
            for (int i = 0; i < path.Count; i++)
            {
                if (prev.X == 3 && prev.Y == 0 && path[i].X == 3 && path[i].Y == -1) noBlockedEdge = false;
                if (Math.Abs(path[i].X - prev.X) + Math.Abs(path[i].Y - prev.Y) != 1) noBlockedEdge = false;
                prev = path[i];
            }
        }
        Program.Check(valid && firstSide && endsGoal && noBlockedEdge,
            $"PRF1. directional edge detour: blocking (3,0)->(3,-1) routes side-first to (3,-5) (valid={valid}, firstSide={firstSide}, endsGoal={endsGoal}, noBlockedEdge={noBlockedEdge}, len={(path != null ? path.Count : -1)})");

        // Block east side too so west is the only valid exit: must produce (3,0)->(2,0)->(2,-1)->...->(3,-5).
        map[C(4, 0)] = false;
        var westPath = AITravelRules.KnownPathToward(start, goal, map, null, 0f, null, AITravelRules.WalkMaxCells, edgeAllowed, out bool cappedW, out _);
        bool westOk = westPath != null && !cappedW && westPath.Count == 7
            && westPath[0].Equals(C(2, 0))
            && westPath[1].Equals(C(2, -1))
            && westPath[westPath.Count - 1].Equals(goal);
        Program.Check(westOk,
            $"PRF1b. west-only bed detour starts (2,0)->(2,-1) and reaches (3,-5) in 7 steps (ok={westOk}, first={(westPath != null && westPath.Count > 0 ? westPath[0].ToString() : "none")})");
    }

    // Verify KnownPathTowardAvoiding and AIBaseGuard.PlanFrom both honor directional edge filters.
    private static void DirectionalEdgeAvoidingAndPlanFrom()
    {
        var map = new Dictionary<AITravelRules.Cell, bool>();
        for (int x = 0; x <= 6; x++)
            for (int y = -6; y <= 2; y++)
                map[C(x, y)] = true;
        map[C(3, 0)] = false;
        map[C(3, 1)] = false;

        var avoid = new[] { (4, -2, 1) };
        Func<AITravelRules.Cell, AITravelRules.Cell, bool> edgeAllowed =
            (from, to) => !(from.X == 3 && from.Y == 0 && to.X == 3 && to.Y == -1);
        var path = AITravelRules.KnownPathTowardAvoiding(
            C(3, 0), C(3, -5), map, null, 0f, null, avoid, AITravelRules.WalkMaxCells, edgeAllowed,
            out bool fallback, out bool capped, out _);
        bool avoidOk = path != null && !fallback && !capped && path[0].Equals(C(2, 0)) && path[path.Count - 1].Equals(C(3, -5));
        Program.Check(avoidOk,
            $"PRF1c. KnownPathTowardAvoiding respects edgeAllowed and avoids east zone via (2,0) (ok={avoidOk}, fallback={fallback})");

        // Pressed near south edge of (3,0) at (3.0, -0.2): without edge filter PlanFrom would pick (3,-1),
        // with (3,0)->(3,-1) blocked it must pick (4,0) or (2,0).
        Func<(int x, int y), bool> canStand = t => true;
        Func<(int x, int y), bool> allowed = t => !(t.x == 3 && (t.y == 0 || t.y == 1));
        Func<(int x, int y), (int x, int y), bool> planEdge = (a, b) => !(a.x == 3 && a.y == 0 && b.x == 3 && b.y == -1);
        var pfBlocked = AIBaseGuard.PlanFrom(3.0f, -0.2f, canStand, allowed, (3, -5), planEdge);
        bool planFromOk = (pfBlocked.x == 4 && pfBlocked.y == 0) || (pfBlocked.x == 2 && pfBlocked.y == 0);
        Program.Check(planFromOk,
            $"PRF1d. PlanFrom skips blocked directional edge (3,0)->(3,-1) even when pressed south (picked=({pfBlocked.x},{pfBlocked.y}))");
    }

    // 2. WalkStuckMemory: directional isolation, TTL expiry, and auto-cleanup when >= 2 tiles away.
    private static void StuckEdgeMemoryLifecycle()
    {
        var mem = new WalkStuckMemory();
        mem.BlockEdge(3, 0, 3, -1, now: 10f, ttlSeconds: 12f);

        bool southBlocked = mem.IsEdgeBlocked(3, 0, 3, -1, 10.5f);
        bool eastOpen = !mem.IsEdgeBlocked(3, 0, 4, 0, 10.5f);
        bool westOpen = !mem.IsEdgeBlocked(3, 0, 2, 0, 10.5f);
        bool northOpen = !mem.IsEdgeBlocked(3, 0, 3, 1, 10.5f);
        bool reverseOpen = !mem.IsEdgeBlocked(3, -1, 3, 0, 10.5f);
        bool hasFrom = mem.HasActiveFrom(3, 0, 10.5f) && !mem.HasActiveFrom(2, 0, 10.5f);
        Program.Check(southBlocked && eastOpen && westOpen && northOpen && reverseOpen && hasFrom,
            $"PRF2a. WalkStuckMemory blocks only (3,0)->(3,-1), leaving other 3 dirs and reverse open (S={southBlocked}, E={eastOpen}, W={westOpen}, N={northOpen}, rev={reverseOpen}, from={hasFrom})");

        // Still active before TTL, expires at/after TTL.
        bool beforeTtl = mem.IsEdgeBlocked(3, 0, 3, -1, 21.9f);
        bool afterTtl = !mem.IsEdgeBlocked(3, 0, 3, -1, 22.0f) && mem.Count == 0;
        Program.Check(beforeTtl && afterTtl,
            $"PRF2b. WalkStuckMemory expires after TTL (before={beforeTtl}, after={afterTtl}, count={mem.Count})");

        // Distance cleanup: kept at dist 0 and 1, cleared once >= 2 tiles away.
        mem.BlockEdge(3, 0, 3, -1, now: 30f, ttlSeconds: 12f);
        mem.ClearFarFrom(2, 0, maxDist: 2);
        bool keptAt1 = mem.IsEdgeBlocked(3, 0, 3, -1, 31f);
        mem.ClearFarFrom(2, -1, maxDist: 2);
        bool keptAtDiag1 = mem.IsEdgeBlocked(3, 0, 3, -1, 31f);
        mem.ClearFarFrom(1, 0, maxDist: 2);
        bool clearedAt2 = !mem.IsEdgeBlocked(3, 0, 3, -1, 31f) && mem.Count == 0;
        Program.Check(keptAt1 && keptAtDiag1 && clearedAt2,
            $"PRF2c. WalkStuckMemory ClearFarFrom keeps dist<2 and clears dist>=2 (at1={keptAt1}, diag1={keptAtDiag1}, clearedAt2={clearedAt2})");
    }

    // 3. Default stuck cap: even with StallPolicy.Default, consecutive non-body obstacle stucks fail
    // with SkillEnd.Stuck at DefaultMaxStucks (5), while ResetStucksOnRealProgress clears both counters on real progress.
    private static void DefaultStuckCapRule()
    {
        var defaultPolicy = StallPolicy.Default;
        Program.Check(!defaultPolicy.HasHardTimeout && !AIWalkStepRules.HardTimeoutReached(in defaultPolicy, 120f)
            && AIWalkStepRules.DefaultMaxStucks == 5,
            "PRF3a. StallPolicy.Default has no hard timeout and DefaultMaxStucks is 5");

        int stucks = 0;
        int bodyStucks = 2;
        SkillEnd code = SkillEnd.None;
        bool failedEarly = false;
        for (int i = 0; i < 4; i++)
            failedEarly |= AIWalkStepRules.ShouldFailStuck(ref stucks, out code);
        bool countAt4 = !failedEarly && stucks == 4 && code == SkillEnd.None;

        // Small jitter below escape/gain thresholds keeps counters; real anchor escape resets both obstacle and body stucks.
        bool smallMove = AIWalkStepRules.ResetStucksOnRealProgress(0.39f, 0.10f, ref stucks, ref bodyStucks);
        bool keptOk = !smallMove && stucks == 4 && bodyStucks == 2;
        bool realMove = AIWalkStepRules.ResetStucksOnRealProgress(AIWalkStepRules.StuckAnchorEscapeDistance, 0f, ref stucks, ref bodyStucks);
        bool resetOk = realMove && stucks == 0 && bodyStucks == 0;

        // Five consecutive obstacle stucks trigger SkillEnd.Stuck.
        bool hitAt5 = false;
        for (int i = 0; i < 5; i++)
        {
            bool res = AIWalkStepRules.ShouldFailStuck(ref stucks, out code);
            if (i < 4) hitAt5 |= res;
            else hitAt5 = !hitAt5 && res;
        }
        bool failOk = hitAt5 && stucks == 5 && code == SkillEnd.Stuck;

        Program.Check(countAt4 && keptOk && resetOk && failOk,
            $"PRF3b. default stuck cap rule (at4={countAt4}, kept={keptOk}, reset={resetOk}, failAt5={failOk}, code={code})");
    }

    // 4. Compound collider leaf filtering: mixed trigger + solid leaves, colliding vs non-colliding filters, and fallbacks.
    private static void CompoundLeafCollisionFilter()
    {
        const uint PlayerLayer = 4u;
        const uint AllDefaultColliders = 131329u;
        const uint WorldObjLayer = 1u;
        const uint NonCollidingLayer = 0x8000u;

        var player = new List<AICritterWalk.Leaf>
        {
            Leaf(PlayerLayer, AllDefaultColliders, solid: true),
            Leaf(2u, 0xFFFFFFFFu, solid: false), // player trigger leaf
        };

        // Compound collider with 1 trigger leaf + 2 solid leaves (like a multi-part furniture collider): blocks.
        var compoundMixed = new List<AICritterWalk.Leaf>
        {
            Leaf(WorldObjLayer, 0xFFFFFFFFu, solid: false),
            Leaf(WorldObjLayer, PlayerLayer, solid: true),
            Leaf(WorldObjLayer, PlayerLayer, solid: true),
        };
        bool blocksMixed = AIWalkStepRules.ObjectCollidesWithPlayer(player, compoundMixed, null, out bool fbMixed);

        // Compound collider with only trigger/none leaves: passable.
        var triggerOnlyCompound = new List<AICritterWalk.Leaf>
        {
            Leaf(WorldObjLayer, 0xFFFFFFFFu, solid: false),
            Leaf(WorldObjLayer, PlayerLayer, solid: false),
        };
        bool blocksTrigger = AIWalkStepRules.ObjectCollidesWithPlayer(player, triggerOnlyCompound, null, out bool fbTrigger);

        // Solid leaf on layer player does not collide with: passable.
        var nonCollidingSolid = new List<AICritterWalk.Leaf>
        {
            Leaf(NonCollidingLayer, 0xFFFFFFFFu, solid: true),
        };
        bool blocksNonColliding = AIWalkStepRules.ObjectCollidesWithPlayer(player, nonCollidingSolid, null, out bool fbNonColliding);

        // Solid leaf with negative matching group index: passable; positive matching group: blocks.
        var negGroupPlayer = new List<AICritterWalk.Leaf> { Leaf(PlayerLayer, AllDefaultColliders, solid: true, group: -7) };
        var negGroupObj = new List<AICritterWalk.Leaf> { Leaf(WorldObjLayer, PlayerLayer, solid: true, group: -7) };
        bool blocksNegGroup = AIWalkStepRules.ObjectCollidesWithPlayer(negGroupPlayer, negGroupObj, null, out bool fbNeg);

        var posGroupPlayer = new List<AICritterWalk.Leaf> { Leaf(PlayerLayer, 0u, solid: true, group: 5) };
        var posGroupObj = new List<AICritterWalk.Leaf> { Leaf(NonCollidingLayer, 0u, solid: true, group: 5) };
        bool blocksPosGroup = AIWalkStepRules.ObjectCollidesWithPlayer(posGroupPlayer, posGroupObj, null, out bool fbPos);

        // Unreadable object/player leaves return conservative fallback = true, blocks = true.
        bool blocksNullObj = AIWalkStepRules.ObjectCollidesWithPlayer(player, null, null, out bool fbNullObj);
        bool blocksNullPlayer = AIWalkStepRules.ObjectCollidesWithPlayer(null, compoundMixed, null, out bool fbNullPlayer);

        // AICritterWalk.Decide parity on mixed trigger + solid compound collider.
        var critterMixed = AICritterWalk.Decide("CompoundCritter", player, compoundMixed);
        var critterTrigger = AICritterWalk.Decide("TriggerCritter", player, triggerOnlyCompound);

        Program.Check(
            blocksMixed && !fbMixed
            && !blocksTrigger && !fbTrigger
            && !blocksNonColliding && !fbNonColliding
            && !blocksNegGroup && !fbNeg
            && blocksPosGroup && !fbPos
            && blocksNullObj && fbNullObj
            && blocksNullPlayer && fbNullPlayer
            && !critterMixed.Open && !critterMixed.Fallback
            && critterTrigger.Open && !critterTrigger.Fallback,
            $"PRF4. compound leaf filter verdicts (mixed={blocksMixed}/{fbMixed}, trigger={blocksTrigger}/{fbTrigger}, nonCol={blocksNonColliding}/{fbNonColliding}, negGrp={blocksNegGroup}, posGrp={blocksPosGroup}, nullObj={blocksNullObj}/{fbNullObj}, nullPl={blocksNullPlayer}/{fbNullPlayer})");
    }
}
