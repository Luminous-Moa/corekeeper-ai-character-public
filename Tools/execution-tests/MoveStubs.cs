using Unity.Entities;

public static partial class AIBrain
{
    internal static void PrepareMoveApplyForTest(MoveRunPick decision, AIObservation o, bool partial, bool replanPending, AICandidate pick = null, int id = 1, int rev = -1)
    {
        var r = MsRun;
        if (r.St == null) r.St = new MoveRunState(1);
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
    internal static MoveRunState MoveStateForTest => MsRun.St;
    internal static int MoveConsecutiveErrorsForTest => MsRun.ConsecutiveErrors;
    internal static bool MoveErrorReportedForTest => MsRun.ErrorReported;
    internal static void ResetMoveScriptForTest() => _msRuns.Clear();
    // the move rules' commit of this goal revision names the run they started (as a pick's apply leaves it)
    internal static void CommitMoveRunForTest(string runKey)
    {
        var r = MsRun;
        if (r.St == null) r.St = new MoveRunState(1);
        r.GoalRev = AIGoals.GoalRevision;
        r.St.CommitRunKey = runKey ?? "";
    }
}
