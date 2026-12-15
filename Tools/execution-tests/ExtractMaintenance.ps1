$maintScriptLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.MaintenanceScript.cs') -Raw -Encoding utf8) -split "`r?`n"
$maintBrainPart = ''
foreach ($decl in @(
    'public const float MaintenanceScriptHeartbeatSeconds\b',
    'private static readonly \(string Area, string WatchError, string Retry\) MaintPickWords\b',
    'internal sealed class MaintRowMeta\b',
    'internal sealed class MaintBuildBox\b',
    'private sealed class MaintenanceScriptRun\b',
    'private static readonly Dictionary<string, MaintenanceScriptRun> _mtsRuns\b',
    'private static void MaintenanceScriptCombatAway\(',
    'private static MaintenanceScriptRun MtsRun\b',
    'internal static bool MaintenanceScriptGoal\b',
    'internal static bool MaintenanceScriptOwnsCandidates\b',
    'internal static bool MaintenanceScriptInCharge\b',
    'private static void ClearMaintenanceRetry\(',
    'internal static void MaintenanceScriptOnGoalEnded\(',
    'private static MaintenanceScriptState MtsState\(',
    'private static void MaintenanceScriptStats\(',
    'private static bool IsMaintScrapFetchSkill\(',
    'private static bool IsMaintWorkSkill\(',
    'private static bool IsRunningMaintWorkSkill\(',
    'internal static void MaintenanceScriptBlockFromApproach\(',
    'private static void MaintenanceScriptFrame\(',
    'private static void MaintenanceScriptEnded\(',
    'private static bool MaintenanceScriptPickSafe\(',
    'private static void HandleMaintenanceScriptError\(',
    'private static void MaintenanceScriptPick\(',
    'private static void MaintenanceScriptApply\('))
{
    $maintBrainPart += Get-Member $maintScriptLines $decl 'AIBrain.MaintenanceScript member'
}
$maintResLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIMaintenance.Results.cs') -Raw -Encoding utf8) -split "`r?`n"
$maintMainLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIMaintenance.cs') -Raw -Encoding utf8) -split "`r?`n"
$maintSalvLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIMaintenance.Salvage.cs') -Raw -Encoding utf8) -split "`r?`n"
$maintFactsLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIMaintenance.Facts.cs') -Raw -Encoding utf8) -split "`r?`n"
$maintProdPart = ''
foreach ($decl in @(
    'private static long NowUnix\(',
    'private static MaintenanceSlotKind SlotKindOf\(',
    'private static void WriteResult\(State s, MaintenanceResultFact fact,',
    'private static void WriteResult\(State s, MaintenanceResultKind kind,',
    'private static void RecordCheckFail\(',
    'private static void RecordOutcome\(State s, string text,',
    'private static void RecordOutcome\(State s, MaintenanceResultFact fact,',
    'private static void RecordRetain\(',
    'private static void RecordShortage\(',
    'private static void SetSlotObservation\('))
{
    $maintProdPart += Get-Member $maintResLines $decl 'AIMaintenance.Results member'
}
foreach ($decl in @(
    'private static State Sync\(',
    'private static void ObservePending\(',
    'internal static bool ConfirmRepair\(',
    'private static void RecordRepairConfirmed\(',
    'private static void SettledResult\(',
    'private static MaintenanceLostFact CaptureLost\(',
    'internal static bool AutoAbandonLost\('))
{
    $maintProdPart += Get-Member $maintMainLines $decl 'AIMaintenance member'
}
foreach ($decl in @(
    'private static bool SettleSalvage\(',
    'internal static bool CheckSalvageStationGone\(',
    'private static void ObserveSalvage\('))
{
    $maintProdPart += Get-Member $maintSalvLines $decl 'AIMaintenance.Salvage member'
}
foreach ($decl in @(
    'private static MaintenanceStateSnapshot ReadMaintenanceState\('))
{
    $maintProdPart += Get-Member $maintFactsLines $decl 'AIMaintenance.Facts member'
}
