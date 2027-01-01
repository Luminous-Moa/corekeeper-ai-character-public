# Farm script selection boundary, area verdict, seeder patch predicate, adopted seed, and farm pick/apply extracted verbatim from production files.
$farmStepLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIFarm.StepResult.cs') -Raw -Encoding utf8) -split "`r?`n"
$farmStepPart = ''
foreach ($decl in @(
    'sealed class AreaVerdictNow\b',
    'static readonly ConditionalWeakTable<AIGoal, AreaVerdictNow> _areaVerdicts\b',
    'static bool InStepRange\(',
    'internal sealed class PlantGroundCuts\b',
    'static PlantGroundCuts ReadGroundCuts\(',
    'static void AreaVerdictNote\(',
    'internal static void RecordAreaVerdictForScript\(',
    'internal static bool AreaVerdictFor\('))
{
    $farmStepPart += Get-Member $farmStepLines $decl 'AIFarm.StepResult member'
}
$farmMemLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIFarm.Memory.cs') -Raw -Encoding utf8) -split "`r?`n"
$farmMemPart = ''
foreach ($decl in @(
    'sealed class MemBox\b',
    'static readonly ConditionalWeakTable<AIAgent, MemBox> _memBoxes\b',
    'static MemBox MemBoxOf\(',
    'internal static void SetScriptPlantSeed\(',
    'internal static string ScriptPlantSeedFor\('))
{
    $farmMemPart += Get-Member $farmMemLines $decl 'AIFarm.Memory member'
}
$farmSrcLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIFarm.cs') -Raw -Encoding utf8) -split "`r?`n"
$farmSrcPart = ''
foreach ($decl in @(
    'internal static List<int2> AreaTiles\(',
    'private static bool Coordinates\(',
    'private static bool InWhere\(',
    'internal static int AreaTileCountForScript\(',
    'internal static Func<int2, bool> SeederPatchPredicate\(',
    'internal static List<int2> BareInWhereForScript\(',
    'internal static void ReadEmptyFactsForScript\('))
{
    $farmSrcPart += Get-Member $farmSrcLines $decl 'AIFarm member'
}
$farmScriptLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.FarmScript.cs') -Raw -Encoding utf8) -split "`r?`n"
$farmBrainPart = ''
foreach ($decl in @(
    'public const float FarmScriptHeartbeatSeconds\b',
    'private const int MaxFarmApproachExhaustedPerGoal\b',
    'private static readonly \(string Area, string WatchError, string Retry\) FarmPickWords\b',
    'internal sealed class FarmRowMeta\b',
    'internal sealed class FarmBuildBox\b',
    'private sealed class FarmScriptRun\b',
    'private static readonly Dictionary<string, FarmScriptRun> _fsRuns\b',
    'private static void FarmScriptCombatAway\(',
    'private static FarmScriptRun FsRun\b',
    'internal static bool FarmScriptGoal\b',
    'internal static bool FarmScriptInCharge\b',
    'private static void ClearFarmRetry\(',
    'private static void ClearPendingStart\(',
    'private static void FarmScriptClearPendingStartIf\(',
    'internal static void FarmScriptOnGoalEnded\(',
    'private static bool IsCheckDoneDeferred\(',
    'private static void ResetFarmApproachState\(',
    'private static FarmScriptState FsState\(',
    'private static void FarmScriptStats\(',
    'static partial void RegisterFarmDestApproachArea\(',
    'private static void RegisterFarmApproachCandidate\(',
    'private static bool TryFarmApproach\(',
    'internal static bool IsFarmWorkSkill\(',
    'private static DestApproachProbe FarmDestApproachProbe\(',
    'private static void FarmDestApproachOnEnter\(',
    'private static void FarmDestApproachOnHandback\(',
    'private static void FarmScriptBlockFromApproach\(',
    'private static void RecordFarmApproachExhausted\(',
    'private static void LoadDesignatedHoeWalks\(',
    'private static void LoadPlanRoomOutWalks\(',
    'private static LifeSelection SubReq\(',
    'private static HashSet<int2> FarmWorkTiles\(',
    'private static void TrackFarmWalkForward\(',
    'private static bool IsFarmWalkingForward\(',
    'internal static void FarmScriptOnStarting\(',
    'private static void FarmScriptEnded\(',
    'private static void FarmScriptNoteDoneTiles\(',
    'private static void FarmScriptFrame\(',
    'private static bool FarmScriptPickSafe\(',
    'private static void HandleFarmScriptError\(',
    'private static void FarmMissingToolFacts\(',
    'private static void FarmScriptPick\(',
    'private static void FarmScriptApply\('))
{
    $farmBrainPart += Get-Member $farmScriptLines $decl 'AIBrain.FarmScript member'
}
