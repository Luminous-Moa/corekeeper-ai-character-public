using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

// The far exploration's game side (AIFarExplore.cs): not in these tests. An exploration step has no far destination here.
internal static class AIFarExplore
{
    internal static bool Open => false;
    internal static bool Relooking => false;
    internal static FarMoveFacts MoveFacts(World server, Entity player, float now) => null;
    internal static void Decided(MoveRunPick d, World server, Entity player, float now) { }
    internal static void Leaving(List<(int x, int y)> exits) { }
    internal static void NoteRetreat(World server, Entity player, float now) { }
    internal static void WalkEnded(AISkill skill, float now) { }
    internal static void TakeDeep(DeepReply deep) { }
    internal static void Reset() { }
}

internal static class AIBossTacticClient
{
    internal static void ResetForCurrent() { }
}

internal static class AIMoveTacticClient
{
    internal static bool HasPendingForCurrent() => false;
    internal static byte LastAllowedMaskForCurrent() => 0;
    internal static MoveTacticAskGate CheckAskGate(int goalRev, int curX, int curY, bool hasDest, float goalDist, float now) => MoveTacticAskGate.WaitGap;
    internal static float NextAllowedAtForCurrent() => -999f;
    internal static bool CanBypassReplanGapForFuse(int goalRev) => false;
    internal static void NoteFuseReplanSent(int goalRev) { }
    internal static bool IsFuseReplanActiveForCurrent(float now) => false;
    internal static bool CanUseFallback(float now) => false;
    internal static void NoteFallbackUsed(float now) { }
    internal static bool HasRecentFailure(float now, out MoveTacticBlock block, out string why) { block = MoveTacticBlock.None; why = ""; return false; }
    internal static bool HasRecentBlockFailure(MoveTacticBlock block, float now) => false;
    internal static MoveTacticBlock ActiveBlockForCurrent(float now) => MoveTacticBlock.None;
    internal static string ActiveBouncedKeyForCurrent(float now) => "";
    internal static float ActiveBlockStartedAtForCurrent(float now) => -1f;
    internal static string PendingBouncedKeyForCurrent() => "";
    internal static MoveTacticSnapshot LastSnapForCurrent() => default;
    internal static bool IsBreachFloorActiveForCurrent(float now) => false;
    internal static bool IsBreachFloorActiveForCurrent() => false;
    internal static int ActiveFledSpotIdForCurrent(float now) => -1;
    internal static int ActiveFledPushSpotIdForCurrent(float now) => -1;
    internal static int PendingFledSpotIdForCurrent() => -1;
    internal static List<int2> PendingHoeTargetsForCurrent() => null;
    internal static List<int2> ActiveHoeTargetsForCurrent() => null;
    internal static bool IsHoeFloorExpired(float now) => false;
    internal static bool IsFledPushExpired(float now) => false;
    internal static bool IsFledWaitExpired(float now) => false;
    internal static bool ExpireHoeFloorIfTimedOut(float now) => false;
    internal static bool ExpireFledPushIfTimedOut(float now) => false;
    internal static bool ExpireFledWaitIfTimedOut(float now) => false;
    internal static void ApplyBlock(MoveTacticBlock block, int holdSec, int askId, int goalRev, bool fromBridge, string reason, string bouncedKey, float now, List<int2> hoeTargets = null, int fledSpotId = -1, Action stopOnAbort = null) { }
    internal static void SetApplyingSkillKey(string key) { }
    internal static string ApplyingSkillKeyForCurrent() => "";
    internal static void NoteDetourDryDirectWalkPending(string key) { }
    internal static void ClearDetourDryDirectWalkPending(string key = null) { }
    internal static void TryExtendDetourDryForPendingDirectWalk(string key) { }
    internal static void ExtendDetourDryForDirectWalk() { }
    internal static bool IsDetourDryDirectWalkActiveForCurrent() => false;
    internal static bool IsDetourDryExpired(float now) => false;
    internal static bool ExpireDetourDryIfTimedOut(float now) => false;
    internal static void CancelActiveBlock(string why) { }
    internal static void NoteBlockFailed(string shortWhy, float now) { }
    internal static bool TryRequest(int goalRev, string worldGuid, string approachKey, int curX, int curY, bool hasDest, float goalDist, MoveTacticTrigger trigger, byte allowedMask, in MoveTacticSnapshot snap, string bouncedKey, float now, List<int2> hoeTargets = null) => false;
    internal static bool Poll(int curGoalRev, string curWorldGuid, string curApproachKey, byte curAllowedMask, bool inCombat, bool wasDown, float now, out MoveTacticBook.ReplyOutcome outcome, out MoveTacticBlock block, out int holdSec, out int askId, out string why, out string bouncedKey, out MoveTacticSnapshot lastSnap)
    {
        outcome = MoveTacticBook.ReplyOutcome.IgnoredStale;
        block = MoveTacticBlock.None;
        holdSec = 0;
        askId = 0;
        why = "";
        bouncedKey = "";
        lastSnap = default;
        return false;
    }
    internal static void AbortForCurrent() { }
    internal static void ResetForCurrent() { }
}

internal static class AIDestGlobalPath
{
    internal static (int x, int y, int r)[] Zones(World server, Entity player, int2 destTile, bool avoidFled, bool exemptAvoid) => null;
    internal static bool HasWork(World server, Entity player, float now) => false;
    internal static double Work(double allowMs) => 0d;
    internal static void PrepareAndAddRow(
        World server, Entity player,
        MoveRunFacts f,
        int2 destTile, string destLabel,
        bool hasFullInWindow,
        List<AICandidate> cands, List<MoveRow> rows,
        string runningKey, float now,
        out DestGlobalFacts facts)
    {
        facts = null;
    }
    internal static string Stale(World server, Entity player, AICandidate c) => null;
    internal static void Started(string key, bool isFrontier, int2 endTile) { }
    internal static void WalkEnded(AISkill skill, float now) { }
    internal static void Invalidate() { }
    internal static void Reset() { }
}

public static partial class AIBrain
{
    internal static void PrepareMoveApplyForTest(MoveRunPick decision, AIObservation o, bool partial, bool replanPending, AICandidate pick = null, int id = 1, int rev = -1)
    {
        var r = MsRun;
        if (r.St == null) r.St = new MoveRunState(1);
        if (r.St.GraveHazardCooldowns == null) r.St.GraveHazardCooldowns = GraveHazardCooldownsOf(AIAgent.Cur?.Id);
        r.GoalRev = AIGoals.GoalRevision;
        SnapshotDestApproachForRun(r, o, partial, replanPending || partial);
        r.Pick = pick;
        r.Decision = decision;
        r.Row = null;
        r.Pending = true;
        r.Id = id;
        r.Rev = rev >= 0 ? rev : Revision;
    }
    internal static bool LastMoveApproachNoCloserForTest => MsRun.ApproachNoCloser;
    internal static int LastMoveUpperCallsForTest => MsRun.UpperCalls;
    internal static void RunMoveScriptApplyForTest(World server, Entity player, float now)
        => MoveScriptApply(server, player, now);
    internal static void RunMoveApplyForTest(World server, Entity player, float now) => MoveScriptApply(server, player, now);
    internal static MoveRunPick MoveLastDecisionForTest => MsRun.Decision;
    internal static bool MovePendingForTest => MsRun.Pending;
    internal static bool StepScriptSuppressAfterBuildCheckForTest() => StepScriptSuppressAfterBuildCheck();
    internal static MoveRunState MoveStateForTest => MsRun.St;
    internal static int MoveConsecutiveErrorsForTest => MsRun.ConsecutiveErrors;
    internal static bool MoveErrorReportedForTest => MsRun.ErrorReported;
    internal static void ResetMoveScriptForTest()
    {
        _msRuns.Clear();
        _msFledRounds.Clear();
        _msFledGuardBlocked.Clear();
        _graveHazardCooldowns.Clear();
        _dangerWaits.Clear();
        AIContinuousHazard.TileHazardousHook = null;
        AITileReader.WalkableHook = null;
        AIObjects.BlockedForTest.Clear();
        AIEdge.ShutDoorsForTest.Clear();
        LiveDangerHpForTest = 100;
        LiveDangerMaxHpForTest = 100;
        LiveDangerHotLeftForTest = 0f;
        LiveDangerHasHealFoodForTest = false;
    }
    internal static void RunNoteDangerWaitForTest(World server, Entity player, string ownerName, int ownerGoalRev, string rule, int spotId, bool transientWait, float now)
        => NoteDangerWaitReport(server, player, ownerName, ownerGoalRev, rule, spotId, transientWait, now);
    internal static void RunMoveScriptEndedForTest(AISkill s, float now) => MoveScriptEnded(s, now);
    internal static bool IsGraveHazardCoolingForTest(string key, float now) => IsGraveHazardCooling(MbWho, key, now);
    internal static (int id, bool firstLayer) FledBoundaryForTest(MoveRunFacts facts, params MoveRow[] rows)
    {
        var run = new MoveScriptRun { St = new MoveRunState(1) };
        int id = FindMoveFledBoundary(new List<MoveRow>(rows), facts, MoveRunParams.Default, run,
            facts.Now, true, new HashSet<MoveRow>(), out bool firstLayer);
        return (id, firstLayer);
    }
    internal static void StopPushForTest(World server, Entity player, float now)
        => StopMoveTacticSkill(server, player, now, MoveTacticBlock.FledPush, "fled_push 안전선 해제");
    internal static void SeedMoveFledRoundForTest(int2 tile)
    {
        string key = $"{AIAgent.Cur?.Id ?? ""}|{tile.x},{tile.y}|0|0|0|1";
        _msFledRounds[key] = new MoveFledRound { At = 0f, From = default, MapRev = 0, Plan = null, Why = "" };
    }
    internal static int MoveFledRoundCountForTest => _msFledRounds.Count;
    internal static bool IsMoveFledGuardBlockedForTest(int2 tile, long fledSig, float now)
        => IsMoveFledGuardBlocked(AIAgent.Cur?.Id, tile, fledSig, now);
    internal static void InspectOwnGraveHazardForTest(World server, Entity player, int2 meTile, int2 graveTile,
        out bool graveTileHaz, out bool anyAdjHaz, out bool foundSafeStand, out int2 safeStand)
    {
        AITileReader tr = null;
        HashSet<int2> blocked = null;
        InspectOwnGraveHazard(server, player, meTile, graveTile, ref tr, ref blocked, out graveTileHaz, out anyAdjHaz, out foundSafeStand, out safeStand);
    }
    internal static bool FledDetourCrossesAvoidZoneForTest(IReadOnlyList<AvoidZone> avoidZones, float3 livePos, int2 tile, IReadOnlyList<int2> path, bool headedGrave)
        => FledDetourCrossesAvoidZone(avoidZones, livePos, tile, path, headedGrave);
    internal static void RunStopNonWalkOnlySkillForDestApproachForTest(World server, Entity player)
        => StopNonWalkOnlySkillForDestApproach(server, player);
    private static void MoveDestFledDetours(World server, Entity player, MoveScriptRun run, AIObservation o,
        List<AICandidate> cands, List<MoveRow> rows, MoveRunFacts f, bool destStep, bool gateNow, float now,
        Func<int2, ObjectID, bool> placed, AISkill cur) { }
    // the move rules' commit of this goal revision names the run they started (as a pick's apply leaves it)
    internal static void CommitMoveRunForTest(string runKey)
    {
        var r = MsRun;
        if (r.St == null) r.St = new MoveRunState(1);
        if (r.St.GraveHazardCooldowns == null) r.St.GraveHazardCooldowns = GraveHazardCooldownsOf(AIAgent.Cur?.Id);
        r.GoalRev = AIGoals.GoalRevision;
        r.St.CommitRunKey = runKey ?? "";
    }
    internal static void CommitGraveFollowForTest(string key)
    {
        var r = MsRun;
        if (r.St == null) r.St = new MoveRunState(1);
        if (r.St.GraveHazardCooldowns == null) r.St.GraveHazardCooldowns = GraveHazardCooldownsOf(AIAgent.Cur?.Id);
        r.GoalRev = AIGoals.GoalRevision;
        r.St.CommitKey = key ?? "";
        r.St.CommitRunKey = key ?? "";
        r.St.CommitCat = MoveRunState.CatFollowGrave;
    }
    private static void RecordExploreNoTarget(World server, Entity player) { }
    private static void RefreshMoveDangerRows(World server, Entity player, MoveRunFacts f, List<AICandidate> cands, List<MoveRow> rows)
    {
        foreach (var row in rows)
            if (row.InHotZone && row.HotZoneSpotId >= 0 && row.HotZoneSpotId == f.MoveTacticFledSpotId)
            {
                row.InHotZone = false; row.HotZoneSpotId = -1; row.HotZoneWhy = "";
            }
    }
    private static bool ScanMoveHoeTargets(World server, Entity player, AITileReader tr, List<MoveRow> rows,
        HashSet<MoveRow> blocked, MoveRunFacts f, string bouncedKey, int otherDryExits,
        out List<int2> targets, out int hoeSize, out int durPct)
    {
        targets = null; hoeSize = durPct = 0;
        return AIHoeFloor.HasWorkingHoe(server, player);
    }
    private static void ReadMoveTacticMineStats(World server, Entity player, out bool canMine, out int pickDmg, out int pickDurPct)
    {
        canMine = true;
        pickDmg = 100;
        pickDurPct = 100;
    }
    private static void ReadMoveTacticHealCounts(World server, Entity player, int maxHp, out int potions, out int healFoods)
    {
        potions = 0;
        healFoods = 0;
    }
    private static bool TryReadMoveTacticLiveSafety(
        World server, Entity player, float now,
        out int liveHp, out int liveMaxHp, out float2 livePos, out int2 liveTile,
        out bool hasThreat, out bool contHazard, out bool onDamageFloor)
    {
        liveHp = 100;
        liveMaxHp = 100;
        livePos = default;
        liveTile = default;
        hasThreat = false;
        contHazard = false;
        onDamageFloor = false;
        return false;
    }
    private static bool TryReadMoveTacticLiveBreachSafe(World server, Entity player, float now, out bool safe)
    {
        safe = true;
        return true;
    }
}
