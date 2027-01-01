$moveScriptLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.MoveScript.cs') -Raw -Encoding utf8) -split "`r?`n"
$moveBrainPart = Get-SourceMembers 'AIBrain.Candidates.Follow' @('internal struct FollowHostState\b')
$moveBrainPart += Get-SourceMembers 'AIBrain.StepScript' @('private static bool IsDangerWaitReported\(')
foreach ($decl in @(
    'private sealed partial class State\b',
    'public const float MoveScriptHeartbeatSeconds\b',
    'private sealed class MoveScriptRun\b',
    'private static readonly Dictionary<string, MoveScriptRun> _msRuns\b',
    'private static MoveScriptRun MsRun\b',
    'internal static void MoveScriptWake\(',
    'internal static bool MoveScriptGoal\b',
    'internal static bool MoveScriptInCharge\b',
    'internal static bool IsMoveScriptActivelyProgressing\(',
    'internal static bool PeekMoveScriptProgressing\(',
    'internal static bool MoveScriptPeerGraveWaiting\b',
    'internal static bool\? AppliedFollowBlocked\b',
    'internal static bool MoveScriptGraveTidyHolds\(',
    'private static \(int x, int y, int dir\)\[\] MoveMouth\(',
    'private static void MoveScriptFrame\(',
    'private static void MoveScriptStats\(',
    'private static void MoveScriptEnded\(',
    'private static MoveRunState MsState\(',
    'private static bool MoveTidyOwed\(',
    'private static bool MoveDest\(',
    'private static void MoveDestRow\(',
    'private sealed class MoveFledRound\b',
    'private const float MoveFledGuardBlockSeconds\b',
    'private static readonly Dictionary<string, MoveFledRound> _msFledRounds\b',
    'private static readonly Dictionary<string, \(long sig, float until, int spotId\)> _msFledGuardBlocked\b',
    'private static readonly Dictionary<string, Dictionary<string, float>> _graveHazardCooldowns\b',
    'private static readonly int2\[\] GraveCardinals\b',
    'internal static void MoveFledRoundsClear\(',
    'private static string FledGuardBlockKey\(',
    'private static bool IsMoveFledGuardBlocked\(',
    'internal static bool IsMoveFledGuardActive\(',
    'internal static int MoveFledGuardSpotId\(',
    'internal static void InvalidateMoveFledRound\(',
    'private static Dictionary<string, float> GraveHazardCooldownsOf\(',
    'private static bool IsGraveHazardCooling\(',
    'private static void InspectOwnGraveHazard\(',
    'private static bool FledDetourCrossesAvoidZone\(',
    'private static void MoveScriptExitRow\(',
    'private static bool IsAgentOpeningOwnGrave\(',
    'private static bool TryFindNearbyEscortPeerOpeningGrave\(',
    'internal static void WakeEscortLeadersForGraveOpen\(',
    'private static bool MoveScriptPickSafe\(',
    'private static void MoveScriptPick\(',
    'private static string MoveTacticApproachKey\(',
    'private static bool IsExitEntryDamageFloor\(',
    'private static int CountRouteDamageFloor\(',
    'private static int ScanExitDamageFloor\(',
    'private static bool IsMoveHoe\(',
    'private static bool AreAllMoveHoeTargetsCleared\(',
    'private static void FinishMoveHoe\(',
    'private static void StartMoveHoe\(',
    'private static void StopMoveTacticSkill\(',
    'private static void ApplyMoveTactic\(',
    'private static bool MoveDangerActive\(',
    'private static void UpdateMoveTactic\(',
    'private static bool LiveFledPushSafe\(',
    'private static int FindMoveFledBoundary\(',
    'private static void TryPollMoveTactic\(',
    'private static bool EvaluateMoveTacticBoundary\(',
    'private static void MoveScriptApply\('))
{
    $moveBrainPart += Get-Member $moveScriptLines $decl 'AIBrain.MoveScript member'
}
$moveApproachPart = ''
foreach ($decl in @(
    'private static void SnapshotDestApproachForRun\('))
{
    $moveApproachPart += Get-Member $moveScriptLines $decl 'AIBrain.MoveScript member'
}

# Destination approach registry/orchestrator and CraftScript blocked handoff pipeline extracted verbatim from production files.
$destApproachSource = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.DestApproach.cs') -Raw -Encoding utf8
$destApproachLines = $destApproachSource -split "`r?`n"
$destAreaStart = $destApproachSource.IndexOf('internal sealed class DestApproachArea')
$destAreaEnd = $destApproachSource.IndexOf('public static partial class AIBrain', $destAreaStart)
if ($destAreaStart -lt 0 -or $destAreaEnd -lt 0) { throw 'Actual DestApproachArea markers changed' }
$destAreaDecl = $destApproachSource.Substring($destAreaStart, $destAreaEnd - $destAreaStart)
$destBrainPart = ''
foreach ($decl in @(
    'private static List<DestApproachArea> _approachAreas;',
    'private static bool _approachBuiltinsRegistered;',
    'private static readonly Dictionary<string, DestApproachState> _destApproach\b',
    'private static readonly Dictionary<string, \(int goalRev, int2 tile\)> _destApproachChestPin\b',
    'static partial void RegisterExtraDestApproachAreas\(',
    'static partial void RegisterFarmDestApproachArea\(',
    'private static List<DestApproachArea> EnsureDestApproachAreas\(',
    'internal static void RegisterDestApproachArea\(',
    'internal static bool HasDestApproachArea\(',
    'private static DestApproachArea FindDestApproachAreaById\(',
    'private static DestApproachArea FindOwningDestApproachArea\(',
    'private static DestApproachState GetDestApproachState\(',
    'internal static bool TryGetActiveDestApproach\(',
    'internal static bool DestApproachOn\b',
    'internal static bool DestApproachWalkOnly\b',
    'internal static bool IsDestApproachReplanPending\(',
    'internal static bool IsHostUserCommandRunning\(',
    'internal static bool DestApproachOwnsBody\b',
    'internal static bool DestApproachOwnsSkill\(',
    'internal static bool DestApproachWalkOnlyForBody\b',
    'internal static bool DestApproachDest\(',
    'internal static string DestApproachDestWhy\(',
    'internal static void DestApproachClear\(',
    'internal static void SetDestApproachChestPin\(',
    'internal static bool PeekDestApproachChestPin\(',
    'internal static void ClearDestApproachChestPin\(',
    'internal static bool IsDestApproachExhausted\(',
    'internal static void NotifyDestApproachProgress\(',
    'internal static void DestApproachAway\(',
    'private static void StopNonWalkOnlySkillForDestApproach\(',
    'private static float TryDestApproachDist\(',
    'internal static bool RequestDestApproach\(',
    'internal static bool HandbackDestApproach\(',
    'internal static void UpdateDestApproach\(',
    'internal static void DestApproachFrame\(',
    'internal static bool FlushPendingDestApproachBlock\(',
    'internal static void DispatchDestApproachBlocked\(',
    'internal static bool CanUseApproachPlan\(',
    'internal static bool CanUseDirectMovePlan\(',
    'internal static string ApproachRouteRejectWhy\(',
    'private static void RegisterCraftDestApproachArea\(',
    'private static bool IsCraftWorkSkill\(',
    'private static bool IsRunningCraftWorkSkill\(',
    'internal static bool IsDestApproachWorkSkill\(',
    'private static bool AllowChestForApproach\(',
    'private static bool ChestErrandGoal\(',
    'private static DestApproachProbe DirectChestApproachProbe\(',
    'private static void CraftDestApproachOnEnter\(',
    'private static void CraftDestApproachOnHandback\(',
    'private static void ConsumeReadyUnseenErrandFail\(',
    'private static void ReleaseUnseenErrandFailForAlternative\('))
{
    $destBrainPart += Get-Member $destApproachLines $decl 'AIBrain.DestApproach member'
}
