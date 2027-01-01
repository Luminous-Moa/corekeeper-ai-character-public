param([switch]$GenerateOnly)
$ErrorActionPreference = 'Stop'
$testRoot = $PSScriptRoot
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $testRoot '../..')).Path
$generated = Join-Path $testRoot '.generated'
New-Item -ItemType Directory -Path $generated -Force | Out-Null
# One type or member (normally 4 spaces in), found by its declaration and taken whole: a one-line member (field, property,
# expression body, enum) or a block up to its closing brace. Braces are counted outside comments, char, string, verbatim
# string, and nested interpolated string literals.
function Get-Member([string[]]$lines, [string]$decl, [string]$what, [string]$indent = "    ") {
    $hit = @(for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -cmatch ('^' + $indent + $decl)) { $i } })
    if ($hit.Count -ne 1) { throw "Actual $what declaration changed ($($hit.Count) lines match '$decl')" }
    $depth = 0; $opened = $false; $inBlock = $false
    for ($j = $hit[0]; $j -lt $lines.Count; $j++) {
        $s = $lines[$j]
        $len = $s.Length
        $k = 0
        $interpStack = New-Object System.Collections.Generic.Stack[int]
        $inStr = $false; $inInterp = $false
        $lastCodeChar = ''
        while ($k -lt $len) {
            $ch = $s[$k]
            if ($inBlock) {
                if ($ch -eq '*' -and $k + 1 -lt $len -and $s[$k + 1] -eq '/') { $inBlock = $false; $k += 2; continue }
                $k++; continue
            }
            if ($inStr) {
                if ($ch -eq '\' -and $k + 1 -lt $len) { $k += 2; continue }
                if ($ch -eq '"') { $inStr = $false }
                $k++; continue
            }
            if ($inInterp) {
                if ($ch -eq '\' -and $k + 1 -lt $len) { $k += 2; continue }
                if ($ch -eq '{') {
                    if ($k + 1 -lt $len -and $s[$k + 1] -eq '{') { $k += 2; continue }
                    $interpStack.Push(0); $inInterp = $false; $k++; continue
                }
                if ($ch -eq '}') {
                    if ($k + 1 -lt $len -and $s[$k + 1] -eq '}') { $k += 2; continue }
                    $k++; continue
                }
                if ($ch -eq '"') { $inInterp = $false }
                $k++; continue
            }
            if ($ch -eq '/' -and $k + 1 -lt $len -and $s[$k + 1] -eq '/') { break }
            if ($ch -eq '/' -and $k + 1 -lt $len -and $s[$k + 1] -eq '*') { $inBlock = $true; $k += 2; continue }
            if ($ch -eq "'") {
                $k++
                if ($k -lt $len -and $s[$k] -eq '\') { $k += 2 } else { $k++ }
                if ($k -lt $len -and $s[$k] -eq "'") { $k++ }
                $lastCodeChar = "'"; continue
            }
            if ($ch -eq '$' -and $k + 1 -lt $len -and $s[$k + 1] -eq '"') { $inInterp = $true; $k += 2; $lastCodeChar = '"'; continue }
            if ($ch -eq '@' -and $k + 1 -lt $len -and $s[$k + 1] -eq '"') {
                $k += 2
                while ($k -lt $len) {
                    if ($s[$k] -eq '"') {
                        if ($k + 1 -lt $len -and $s[$k + 1] -eq '"') { $k += 2; continue }
                        $k++; break
                    }
                    $k++
                }
                $lastCodeChar = '"'; continue
            }
            if ($ch -eq '"') { $inStr = $true; $k++; $lastCodeChar = '"'; continue }
            if ($ch -eq '{') {
                if ($interpStack.Count -gt 0) { $interpStack.Push($interpStack.Pop() + 1) }
                else { $depth++; $opened = $true }
                $lastCodeChar = '{'; $k++; continue
            }
            if ($ch -eq '}') {
                if ($interpStack.Count -gt 0) {
                    $top = $interpStack.Pop()
                    if ($top -eq 0) { $inInterp = $true }
                    else { $interpStack.Push($top - 1) }
                } else { $depth-- }
                $lastCodeChar = '}'; $k++; continue
            }
            if (-not [char]::IsWhiteSpace($ch)) { $lastCodeChar = $ch }
            $k++
        }
        if ($depth -lt 0) { throw "Unbalanced $what" }
        if ($depth -eq 0 -and ($opened -or $lastCodeChar -eq ';')) { return ($lines[$hit[0]..$j] -join "`n") + "`n" }
    }
    throw "Unbalanced $what"
}
$dataSource = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIDecisions.cs') -Encoding utf8
$classes = 'DecisionsSettings','AIGoal','AICandidate' | ForEach-Object {
    Get-Member $dataSource "public class $_\b" "AIDecisions.cs ($_)" ''
}
$data = "using System;`nusing System.Collections.Generic;`nusing Unity.Entities;`nusing Unity.Mathematics;`n" + ($classes -join "`n")
Set-Content -LiteralPath (Join-Path $generated 'Data.cs') -Value $data -Encoding utf8
# Read each declaration exactly once. The nested preparation constructor captures ownership at entry.
function Get-SourceMembers([string]$file, [string[]]$declarations) {
    $lines = Get-Content -LiteralPath (Join-Path $repoRoot "Assets/AIPlayerSpike/Scripts/$file.cs") -Encoding utf8
    $members = ''
    foreach ($declaration in $declarations) {
        $members += Get-Member $lines $declaration "$file.cs ($declaration)"
    }
    return $members
}
$head = "using System;`nusing System.Collections.Generic;`nusing Unity.Entities;`nusing Unity.Mathematics;`nusing UnityEngine;`n"
$brainHead = $head + "public static partial class AIBrain {`n"
$apply = "using Unity.Transforms;`n" + $brainHead
$apply += Get-SourceMembers 'AIBrain' @(
    'private sealed partial class State\b', 'private static State StateOf\(', 'private static State S\b',
    'public static int Revision\b', 'public static bool InCombatNow\b', 'private static int _reqRev\b',
    'private static int _reqId\b', 'private static string _reqTrigger\b', 'private static float _lastCallStart\b',
    'private static float _retryAt\b', 'private static bool _applying\b', 'internal static bool _needCall\b',
    'internal static string _needReason\b', 'private static HashSet<Entity> _seenEnemies\b',
    'private static Dictionary<Entity, ObjectID> _callEnemies\b', 'internal static int _hpAtLastCall\b',
    'private static int _exploreOptions\b', 'private static string _exploreFrontierNote\b',
    'private static string _skippedNote\b', 'internal static void WakeNoneIssue\(',
    'private static void WakeThreatIssue\(', 'private static void ConsumeCombatIssue\(',
    'internal static void ResetIdleEngagement\(', 'internal static void CancelPendingChoices\(',
    'internal static void ForgetPlace\(', 'public static void ClearGoal\(', 'internal static void DropOwedCall\(',
    'public static int Switches\b', 'public static int SwitchBoundary\b', 'public static int SwitchEmergency\b',
    'public static int SwitchShort\b', 'public static int SwitchMid\b', 'public static int SwitchIdle\b', 'public static int Held\b',
    'public static int HeldDropped\b', 'public static int ContinueChosen\b',
    'internal static void HeadFields\(', 'internal static string Summary\(')
$apply += Get-SourceMembers 'AIBrain.Loop' @(
    'private sealed partial class State\b', 'public const float ExecutionReviewSeconds\b',
    'public static string ExecutionObservation\b', 'private static void ClearUpperExecutionMirror\(',
    'public static void ObserveExecution\(', 'public static void ObserveGoalCondition\(',
    'public static void OnGoalObservationChanged\(', 'internal static ExecutionObsFact PeekExecutionObs\(',
    'internal static CraftPrepFacts PeekPrepFacts\(', 'internal static void AppendNeedReason\(',
    'private static void RefreshPendingExecution\(', 'private static bool\? ReadCarriedBagFull\(',
    'internal static void NoteBagTidyStart\(', 'internal static void NoteBagTidyEnd\(',
    'internal static bool AutoBagTidyPending\(', 'private static bool IsAutoBagTidyRunning\(',
    'internal static bool GoalHasPinnedSlot\(', 'internal static bool GoalPinsSlot\(',
    'private static bool\? ObserveBagFullTick\(', 'private static bool IsSafetyPick\(',
    'private static bool TryStartAutoBagTidy\(', 'private static void NoGoalWatch\(',
    'private static bool IdleHold\(', 'private static void TryBeginPreparation\(',
    'private static void NoteBreach\(', 'internal static void WakePendingBreach\(')
$apply += Get-SourceMembers 'AIBrain.SalvTake' @(
    'private sealed class SalvTakeRun\b',
    'private static readonly Dictionary<string, SalvTakeRun> _stRuns\b',
    'private static SalvTakeRun StRun\b',
    'internal static bool SalvTakeHostStopped\b',
    'internal static void SalvTakeHostStop\(')
$apply += Get-SourceMembers 'AIBrain.Loop.Cycle' @(
    'private sealed partial class State\b', 'private static void BeginPreparation\(',
    'private static IEnumerable<int> CompletePreparationSteps\(',
    'private static void CheckGoalAfterGatherPickFailure\(', 'private static void CheckGoalAfterBuild\(',
    'private static string StaleReason\(', 'private static void Apply\(')
$apply += Get-SourceMembers 'AIBrain.Loop.Motion' @(
    'private sealed partial class State\b', 'private const float MaxHoldSeconds\b',
    'private static AICandidate _held\b', 'private static int _heldId\b', 'private static float _heldAt\b',
    'internal static bool _sd\b', 'private static bool IsEmergencyTrigger\(', 'private static bool EmergencyRule\(',
    'private static void ClearHeld\(', 'private static void DropHeld\(',
    'private static AnswerOutcome ApplyOrHold\(', 'private static void TryApplyHeld\(', 'private static void Switch\(')
$apply += Get-SourceMembers 'AIBrain.Loop.Build' @(
    'private sealed partial class State\b', 'private static string _blockNote\b',
    'internal static void SetBlockNote\(string', 'internal static void SetBlockNote\(IReadOnlyList',
    'internal static bool _inCombat\b',
    'internal static string Trim\(', 'private static void BuildFailed\(', 'private static void ResetBuildFailures\(', 'private static void BuildFinished\(',
    'private static long R2Sig\(')
$apply += "}`npublic static partial class AIEdge {`n"
$apply += Get-SourceMembers 'AIEdge' @('private static State S\b', 'public static bool PlanActive\b')
$apply += Get-SourceMembers 'AIEdge.Guard' @(
    'public static string NewBreach\(', 'internal static string RecheckPendingBreach\(',
    'public static string WithPendingBreach\(', 'public static bool BreachPending\b')
Set-Content -LiteralPath (Join-Path $generated 'Apply.cs') -Value ($apply + "}") -Encoding utf8
$surface = Get-SourceMembers 'AIBrain.Loop.Build' @(
    'private static List<AICandidate> InventoryChoiceSurface\(')
$surface += "}`npublic static partial class AIInventoryMenu {`n"
$surface += Get-SourceMembers 'AIInventoryMenu' @('internal static AICandidate GoalChestFirst\(', 'public static bool IsGoalChestDirect\(')
$surface += "}`npublic static partial class AIInventory {`n"
$surface += Get-SourceMembers 'AIInventory' @('internal static bool Errand\(')
$surface += Get-SourceMembers 'AIInventory.GiveSpot' @('internal static string InvalidUseWhy\(')
Set-Content -LiteralPath (Join-Path $generated 'InventoryChoiceSurface.cs') -Value ($brainHead + $surface + "}") -Encoding utf8
$body = $head + "using Unity.Transforms;`npublic static partial class AIBody {`n"
$body += Get-SourceMembers 'AIBody' @(
    'private static bool TickClosingTail\(',
    'private static void CompleteOrStartTail\(')
$stopBody = Get-SourceMembers 'AIBody' @('public static void Stop\(World server, Entity player, float now, string reason, bool hard = false\)')
if ($stopBody -notmatch 'if \(AIDetonate\.DeferStop\(server, player, now, reason, hard\)\) return;') { throw 'Actual AIBody.Stop DeferStop line changed' }
$stopBody = $stopBody -replace '(if \(AIDetonate\.DeferStop\(server, player, now, reason, hard\)\) return;)', "`$1`n        Stops++;"
if ($stopBody -notmatch 'case AIBaseGuard\.TailOnStop\.KeepTail:') { throw 'Actual AIBody.Stop KeepTail branch changed' }
$stopBody = $stopBody -replace '(case AIBaseGuard\.TailOnStop\.KeepTail:)', "`$1`n                KeepTailStops++;"
$body += $stopBody
$body += Get-SourceMembers 'AIBody' @('private static void EndSkill\(')
Set-Content -LiteralPath (Join-Path $generated 'Body.cs') -Value ($body + "}") -Encoding utf8
$stale = Get-SourceMembers 'AIActions' @('public static string Stale\(')
Set-Content -LiteralPath (Join-Path $generated 'Stale.cs') -Value ($head + "public static partial class AIActions {`n" + $stale + "}") -Encoding utf8
$ended = $head + "using Unity.Transforms;`npublic static partial class AIBrain {`n"
$ended += Get-SourceMembers 'AIBrain' @(
    'private static bool SkillRule\(', 'private static void SkillMismatch\(', 'public static void OnSkillEnded\(')
$combatScriptSource = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.CombatScript.cs') -Raw -Encoding utf8
$combatScriptLines = $combatScriptSource -split "`r?`n"
$dropWalkObs = Get-Member $combatScriptLines 'private static void CombatScriptDropWalkObservations\(' 'CombatScriptDropWalkObservations'
$suppressNextGuard = Get-Member $combatScriptLines 'internal static void SuppressNextGuardEndCall\(' 'SuppressNextGuardEndCall'
$consumeSuppressGuard = Get-Member $combatScriptLines 'internal static bool ConsumeSuppressGuardEndCall\(' 'ConsumeSuppressGuardEndCall'
$combatSkillLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AICombatScriptSkill.cs') -Raw -Encoding utf8) -split "`r?`n"
$endGuardHelp = Get-Member $combatSkillLines 'private BodyInput EndGuardHelp\(' 'EndGuardHelp'
$endGuardHelp += "`n" + (Get-Member $combatSkillLines 'private void SuppressFailedGuardEnd\(' 'SuppressFailedGuardEnd')
$csEndStart = @(for ($i = 0; $i -lt $combatScriptLines.Count; $i++) { if ($combatScriptLines[$i].Contains('var cause = AICombatScript.EndCause(')) { $i } })
$csEndStop = @(for ($i = 0; $i -lt $combatScriptLines.Count; $i++) { if ($combatScriptLines[$i].Contains('if (fx.HandBack || cause == CombatEndCause.Down) CombatScriptDropWalkObservations(s, st);')) { $i } })
if ($csEndStart.Count -ne 1 -or $csEndStop.Count -ne 1 -or $csEndStop[0] -lt $csEndStart[0]) { throw 'Actual CombatScriptSkillEnded hand-back/Down markers changed' }
$csEndBlock = ($combatScriptLines[$csEndStart[0]..$csEndStop[0]] -join "`n")
$csEndWrapper = "    public static void CombatScriptSkillEndForTest(CombatScriptSkill s, CombatScriptState st, float now, bool restarting = false)`n    {`n        var run = new { Restarting = restarting };`n" + $csEndBlock + "`n    }`n"
$ended += Get-SourceMembers 'AIBrain.CombatScript' @('private static void CombatScriptCancelPendingChoices\(')
$ended += $dropWalkObs + $suppressNextGuard + $consumeSuppressGuard + $csEndWrapper + "`n}`npublic sealed partial class CombatScriptSkill {`n" + $endGuardHelp + "`n}"
Set-Content -LiteralPath (Join-Path $generated 'Ended.cs') -Value $ended -Encoding utf8
$plannerSource = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIPlanner.cs') -Raw -Encoding utf8
$plannerLines = $plannerSource -split "`r?`n"
. (Join-Path $testRoot 'ExtractExperience.ps1')
$answerTypes = ($plannerLines | Where-Object { $_.StartsWith('[Serializable] public class Plan') }) -join "`n"
$planner = "using System;`nusing System.Text;`nusing System.Collections.Generic;`nusing Unity.Entities;`nusing Unity.Mathematics;`nusing UnityEngine;`nusing UnityEngine.Networking;`n" + $answerTypes + "`npublic static partial class AIPlanner {`n"
# Stage 8a H9: real production planner State, Answer, Apply, CheckReason, StepForm, Disable, Reset, TurnOn, AlertsSettled,
# PauseSettle, OnBackUp, OnHostSaid, OnHostGoal, Say, OnOrder, ApplyHold, goal end & next step, and BagTidyAnswerEnd.
# Delivery/Events/StepResult/ReplanAfterAnswer are compiled whole via ExecutionTests.csproj.
foreach ($decl in @(
    'internal sealed class State\b', 'internal static IdleWorkState Idle\b', 'internal static bool PlanActive\b',
    'public static void Reset\(', 'private static HostOrder HostTileNow\(',
    'private static void OnOrderChanged\(', 'private static void OnOrderClosedAtEnd\(',
    'private static void SetOrder\(', 'private static void OnOrderReplaced\(',
    'private static void TurnOn\(', 'public static void OnHostSaid\(',
    'private static void Say\(', 'public static void Disable\(', 'public static void OnHostGoal\(',
    'public static void OnGoalEnded\(', 'private static bool UpperAskable\(', 'internal static void PauseSettle\(',
    'private static bool DeferReceivedFirstStep\(',
    'private enum StepStart\b', 'private static \(StepStart outcome, string reason\) PreparePlannedStep\(',
    'private static void StartNextStep\(', 'private static void StepCannotStart\(',
    'internal static string ApplyStep\(', 'internal static bool HasPendingStopFor\(', 'internal static bool HasSentPendingStopFor\(',
    'private static void EndByStop\(', 'private static void EndDirectByStop\(', 'private static HoldMeaning HoldMeaningNow\(',
    'private static void ApplyHold\(', 'public static bool TickPendingStop\(', 'internal static string AppendRejected\(',
    'private static void NoteRejected\(', 'public static void OnBackUp\(', 'private static void AlertsSettled\(',
    'private static bool PendingFree\b',
    'private static void Answer\(', 'private static void Apply\(',
    'private static bool DeferForIdleDeposit\(', 'private static bool PrepareDeferredCurrentStep\(',
    'private static void ApplyPlanPref\(', 'private static void MarkPlanPrefOrdersApplied\(',
    'internal static void ApplyStepExtras\(', 'private static void SetGoalFrom\(', 'private static int GoalSlot\(',
    'private static List<HostOrder> OnOrder\(', 'private static void ReportCompletionConflict\(',
    'private static string CheckReason\(', 'private static string CheckFarmRootConfirm\(', 'private static bool IsFirstStepTakeForInvalidUse\(', 'private static string TakeForInvalidUseWhy\(', 'private static bool IsInvalidUseStep\(', 'private static string CraftRefused\(', 'private static string StepForm\(',
    'private static string Trim\('))
{
    $planner += Get-Member $plannerLines $decl 'planner member'
}
$planner += Get-SourceMembers 'AIPlanner.StationIntent' @(
    'private enum SiAt\b', 'private static long SiNowMs\b', 'private static string SiSig\(', 'private static void SyncSiRowKey\(',
    'private static void StationIntentTaken\(World server, Entity player, float now, SiAt at, ref string note\)')
$chestSortLines = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIPlanner.ChestSort.cs') -Encoding utf8
$planner += Get-Member $chestSortLines 'private static bool ChestFirstSkip\(' 'first step deferral'
$planner += Get-SourceMembers 'AIPlanner.Share' @(
    'private static void SoftSide\(', 'private static void ShareAfterDone\(')
$planner += Get-SourceMembers 'AIPlanner.BagTidy' @(
    'private static void BagTidyT1Held\(', 'private static void BagTidyPlanDone\(', 'private static void BagTidyAskAnswer\(', 'private static void BagTidyAskTaken\(')
$planner += Get-SourceMembers 'AIPlanner.UnusedMove' @(
    'internal static bool UnusedStepGate\(', 'internal static void UnusedStepDone\(', 'private static void UnusedMoved\(')
$bagTidyLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIPlanner.BagTidy.cs') -Raw -Encoding utf8) -split "`r?`n"
foreach ($decl in @('internal static bool HostHoldOpen\b', 'private static void BagTidyAnswerEnd\(int report\)', 'private static void BagTidyAnswerEnd\(int report, bool taken\)'))
{
    $planner += Get-Member $bagTidyLines $decl 'bag-tidy member'
}
$goalFactsLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIPlanner.GoalFacts.cs') -Raw -Encoding utf8) -split "`r?`n"
foreach ($decl in @('private static StepResult LastEnd\b', 'private static DecisionFacts LastAnswer\b', 'private static OrderGoal OrderGoalOf\(', 'private static void OnOrderStopped\('))
{
    $planner += Get-Member $goalFactsLines $decl 'goal-facts member'
}
$lowHpLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIPlanner.LowHp.cs') -Raw -Encoding utf8) -split "`r?`n"
$planner += Get-Member $lowHpLines 'static void PendingPut\(' 'low-hp PendingPut'
$storeRouteLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIPlanner.StoreRoute.cs') -Raw -Encoding utf8) -split "`r?`n"
foreach ($decl in @('private static bool IsPlannedTidy\(', 'private static bool TidyGate\(', 'private static bool LockRecheck\(', 'internal static string RouteAskedWhere\(', 'private static string RouteTail\(', 'private static void RoutePass\(', 'private static bool RouteBlocked\('))
{
    $planner += Get-Member $storeRouteLines $decl 'store-route member'
}
$owedStoreLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIPlanner.OwedStore.cs') -Raw -Encoding utf8) -split "`r?`n"
foreach ($decl in @('internal static string StoreStepKind\(', 'private static string OwedStoreHead\(', 'private static void OwedStoreHeldEnd\(', 'private static bool OwedRouteStepHeld\('))
{
    $planner += Get-Member $owedStoreLines $decl 'owed-store member'
}
$planShortLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIPlanner.PlanShort.cs') -Raw -Encoding utf8) -split "`r?`n"
$planner += Get-Member $planShortLines 'internal static List<string> PeekPlanAndExtraItems\(' 'plan-short PeekPlanAndExtraItems'
$coopLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIPlanner.Coop.cs') -Raw -Encoding utf8) -split "`r?`n"
foreach ($decl in @(
    'public const string CoopTrigger\b',
    'private const float CoopTickIntervalSeconds\b', 'private const float CoopExpireIntervalSeconds\b',
    'private static float _coopExpireNextAt\b', 'private static List<string> CollectOnlineIds\(',
    'private static void RefreshEscortActivities\(', 'private static EscortActivityMember ReadEscortActivityMember\(',
    'internal static void TickCoop\(', 'private static bool CoopHeldCurrent\(',
    'private static bool HasBlockingPendingCoopAlert\(', 'private static CoopNotifyContext BuildCoopNotifyContext\(',
    'private static void MarkCoopNotifyOutcome\(', 'private static void MarkCoopNotifySetOutcome\(',
    'private static void FlushDeferredCoopNotify\(', 'private static CoopNotifyScope ApplyCoop\(',
    'private static void RollbackCoopCommit\(', 'private static void ClearCoopTxn\(', 'private readonly struct CoopNotifyScope\b',
    'private static bool SupersededCoopAlert\(',
    'internal static bool CoopSendNow\(float now, ref string pendingTrigger, ref float retryAt\)',
    'private static bool CoopSendNow\(World server, float now\)',
    'private static void DrainBoardAlertsToState\(', 'private static bool HasCoopParticipant\(',
    'private static List<CoopView> RefreshCoop\(', 'private static string CoopNoticeReason\(', 'private static void ReplaceCoopProgress\(',
    'internal static IReadOnlyList<CoopAlertEvent> TakeCoopAlerts\(World',
    'internal static List<CoopView> CoopSnapshotFor\(', 'private static string MemberNameOf\(',
    'internal static void OnCoopItemDelivered\(',
    'private static string ValidateCoopItem\(', 'private static void LinkEscortGrave\('))
{
    $planner += Get-Member $coopLines $decl 'coop member'
}
$planner += Get-SourceMembers 'AIPlanner.GravePickup' @('public const string GravePickupTrigger\b', 'private static bool LightweightCombatSendNow\(')
# Exercise the production escort lifecycle with the harness's test agents and positions.
$escortStart = [Array]::FindIndex([string[]]$coopLines, [Predicate[string]]{param($line) $line.StartsWith('    internal static void OnCoopDown(')})
if ($escortStart -lt 0) { throw 'Missing escort lifecycle' }
$planner += ($coopLines[$escortStart..($coopLines.Count-1)] -join [Environment]::NewLine).TrimEnd().TrimEnd('}') + [Environment]::NewLine
$nextLine = @($plannerLines | Where-Object { $_.Contains('if (S._planNext) { S._planNext = false; ') -and $_.Contains('StartNextStep(') })   # the line may time StartNextStep in a frame-profiler section
if ($nextLine.Count -ne 1) { throw 'Actual next-step scheduler changed' }
$resumeLine = @($plannerLines | Where-Object { $_.Contains('HeldResumeTick(server, player, now);') })   # a waiting keep on a held step starts it again just before the next-step line
if ($resumeLine.Count -ne 1) { throw 'Actual held-resume tick changed' }
$orphanAt = @(for ($i = 0; $i -lt $plannerLines.Count; $i++) { if ($plannerLines[$i].Contains('using (AIFrameProf.S("pl.orphan"))')) { $i } })
if ($orphanAt.Count -ne 1) { throw 'Actual orphan branch in Tick changed' }
$orphanBlock = Get-Member $plannerLines '    using \(AIFrameProf\.S\("pl\.orphan"\)\)' 'orphan branch in Tick'
$heldAt = @(for ($i = 0; $i -lt $plannerLines.Count; $i++) { if ($plannerLines[$i].Contains('using (AIFrameProf.S("pl.held"))')) { $i } })
if ($heldAt.Count -ne 1) { throw 'Actual held-report branch in Tick changed' }
$heldDepth = 0; $heldOpened = $false; $heldEnd = -1
for ($j = $heldAt[0]; $j -lt $plannerLines.Count; $j++) {
    $code = $plannerLines[$j] -replace '"(\\.|[^"\\])*"', '""' -replace '//.*$', ''
    foreach ($ch in $code.ToCharArray()) { if ($ch -eq '{') { $heldDepth++; $heldOpened = $true } elseif ($ch -eq '}') { $heldDepth-- } }
    if ($heldOpened -and $heldDepth -eq 0) { $heldEnd = $j; break }
}
if ($heldEnd -lt 0) { throw 'Unbalanced held-report branch in Tick' }
$heldBranch = ($plannerLines[$heldAt[0]..$heldEnd] -join "`n") -replace '\breturn;', 'return true;'
$planner += "public static void TickNextStep(World server, Entity player, float now) {`n" + $resumeLine[0] + "`n" + $nextLine[0] + "`n}`npublic static void TickOrphanBranchForTest(World server, Entity player) {`n" + $orphanBlock + "`n}`npublic static bool TickHeldBranchForTest(float? nowOverride = null) { float now = nowOverride ?? Time.realtimeSinceStartup;`n" + $heldBranch + "`nreturn false;`n}`n}"
$plannerAll = $plannerLines
$pendingAt = @(for ($i = 0; $i -lt $plannerAll.Count; $i++) { if ($plannerAll[$i].Contains('if (_pendingTrigger != null && now >= _retryAt)')) { $i } })
if ($pendingAt.Count -ne 1) { throw 'Actual pending report scheduler changed' }
$pendingLine = $plannerAll[$pendingAt[0]]
# an 'else' continues the branch before it. That branch may only be the test-only arena-return hold (off here): any other
# condition would be lost when the line stands alone
if ($pendingLine -match '^\s*else\s') {
    if ($plannerAll[$pendingAt[0] - 1] -notmatch '^\s*if \(_pendingTrigger != null && AITestControl\.ReturnHoldsReport\) \{ \}') { throw 'Actual pending report scheduler changed (the branch before it is not the arena-return hold)' }
    $pendingLine = $pendingLine -replace '^(\s*)else\s+', '$1'
}
$turnLine = @($plannerAll | Where-Object { $_ -match '^\s*if \(ReportTurnTaken\) return;' })
if ($turnLine.Count -ne 1) { throw 'Actual one-report-a-frame check in Tick changed' }
$planner = $planner.Substring(0, $planner.LastIndexOf('}')) + "public static void TickPending(World server, Entity player, float now) { if (S.Delivery == null) {`n" + $turnLine[0] + "`n" + $pendingLine + "`n} }`n}"
$orderApplyLines = $plannerSource -split "`n" | Where-Object {
    $_.Contains('bool refusedAll = ') -or
    $_.Contains('completionConflict == null ? cutNote : cutNote') -or $_.Contains('ReportCompletionConflict(server, player, completionConflict, completionConflictKey);')
}
if ($orderApplyLines.Count -ne 3) { throw 'Actual rejected-plan order application changed' }
# the answer's order call, however it is written around (var followed = …; / try { followed = …; } finally …): only the call is taken,
# its out variables declared here
$orderCall = [regex]::Matches($plannerSource, 'followed\s*=\s*(OnOrder\([^;]*\));')
if ($orderCall.Count -ne 1) { throw 'Actual rejected-plan order call changed' }
$orderCallText = $orderCall[0].Groups[1].Value -replace 'out\s+var\s+', 'out '
$planner = $planner.Substring(0, $planner.LastIndexOf('}')) + "public static List<HostOrder> ApplyOrderBoundaryForTest(World server, Entity player, float now, PlanAnswerJ a, int cut, string cutNote, StaleAction act = StaleAction.Apply) {`n" + $orderApplyLines[0] + "`nlong decisionSeq = AITimelineSeq.Next(); if (S.LastDecision == null) S.LastDecision = new DecisionFacts { Decision = a?.decision ?? `"set`", Order = a?.order, Why = a?.why ?? `"`", Report = _reqReport, At = now, Unix = UnixNow, AppliedSeq = decisionSeq }; List<HostOrder> followed; AIHostOrders.KeepFollowTargets explicitFollow; OrderCompletionConflictReplanPayload completionConflict; string completionConflictKey;`nlong prevOrderSeq = S._orderCauseSeq; S._orderCauseSeq = S.LastDecision.AppliedSeq; try { followed = " + $orderCallText + "; } finally { S._orderCauseSeq = prevOrderSeq; }`nif (refusedAll) {`n" + ($orderApplyLines[1..2] -join "`n") + "`n}`nreturn followed; }`n}"
# The accepted set answer, narrowed to what the tests check: the owner of each explicit maximum (carry, BindPlanLimits and
# its rejection), the plan set, the carried orders' source and step 1's goal. The side work between them (K3 credit,
# smelt overlap, bag tidy, store routes, share, chest checks, the step-1 recheck) is not taken: each is its own feature
# with its own tests, and the harness has none of their game state.
$bindStart = $plannerSource.IndexOf('        var carry = new List<HostOrder>(followed);')
# The method's own Applied++ follows the transfer's finally. Earlier branch-local counts are indented.
$bindEnd = $plannerSource.IndexOf("`n        Applied++;", $bindStart)
if ($bindStart -lt 0 -or $bindEnd -lt 0) { throw 'Actual accepted-plan ownership and application markers changed' }
$bindText = $plannerSource.Substring($bindStart, $bindEnd - $bindStart)
$bindLines = $bindText -split "`n"
function Get-BindLine([string]$pattern, [string]$what) {
    $hit = @(for ($i = 0; $i -lt $bindLines.Count; $i++) { if ($bindLines[$i] -match $pattern) { $i } })
    if ($hit.Count -ne 1) { throw "Actual accepted-plan $what changed ($($hit.Count) lines match)" }
    return $hit[0]
}
$headEnd = Get-BindLine '^\s*S\.HeldWatch\s*=\s*false;' 'head (carry … HeldWatch)'
$setAt = Get-BindLine '^\s*S\.Plan\.Set\(src,\s*steps\)' 'plan set'
$captureAt = Get-BindLine '^\s*var previousGoal = AIGoals\.Goal;' 'previous goal before transfer'
$sourceAt = Get-BindLine '^\s*foreach\s*\(var o in carry\)\s*o\.Source\s*=\s*src;' 'carried order source'
$startGoal = Get-BindLine '^\s*using \(AIFrameProf\.S\("pa\.goal"\)\)' 'step 1 goal block'
$goalFrom = Get-BindLine '^\s*if\s*\(ReferenceEquals\(S\.Plan\.Current,\s*steps\[0\]\)\)' 'step 1 goal'
# a received plan's step 1 is rechecked and set with its own Count: the whole step is handed over, the count named beside it
$recheckAt = Get-BindLine 'recheck = CheckGoal\(server, player, c0, c0\.Count\);' 'step 1 recheck (its own count)'
$goalOwn = Get-BindLine '^\s*\{ SetGoalFrom\(server, player, steps\[0\], steps\[0\]\.Count, src\);' 'step 1 goal (its own count)'
$goalTo = Get-BindLine 'var s0 = S\.Plan\.Current;\s*SetGoalFrom\(server, player, s0, s0\.Count, src\);' 'step 1 goal (else)'
$releaseAt = Get-BindLine '^\s*finally\b' 'end of order transfer'
if ($captureAt -le $setAt -or $sourceAt -le $captureAt -or $recheckAt -le $sourceAt -or $startGoal -le $recheckAt -or $goalFrom -le $startGoal -or $goalOwn -le $goalFrom -or $goalTo -le $goalOwn -or $releaseAt -le $goalTo) {
    throw 'Actual accepted-plan order changed. Keep the previous goal, carry, the step 1 recheck, both SetGoalFrom paths and finally together before Applied++'
}
# the lines not taken (the side work) may end the answer early or refuse it: only the eight known early returns, else stop
$taken = @(0..$headEnd) + $setAt + @($captureAt..$sourceAt) + @($startGoal..($bindLines.Count - 1))
$exits = @(for ($i = 0; $i -lt $bindLines.Count; $i++) { if ($taken -notcontains $i -and (($bindLines[$i] -replace '//.*$', '') -match '\breturn\b|(AppendRejected|NotePartialReject)\(|_pendingTrigger\s*=')) { $bindLines[$i].Trim() } })
if ($exits.Count -ne 8 -or @($exits | Where-Object { $_ -notmatch '^return;' }).Count -ne 0) { throw "Actual accepted-plan side branches changed ($($exits.Count) return/refusal lines not taken, 8 known): $($exits -join ' | ')" }
$bind = $bindLines[$taken] -join "`n"
$planner = $planner.Substring(0, $planner.LastIndexOf('}')) + "public static void ApplyPlanForTest(World server, Entity player, float now, List<PlanStep> steps, List<HostOrder> followed, string src) { bool askedBefore = _askedAgain; _askedAgain = false; var a = new {why = `"fixture accepted reasoning`", decision = `"set`"}; if (S.LastDecision == null) S.LastDecision = new DecisionFacts { Decision = `"set`", Why = a.why, Report = _reqReport, At = now, Unix = UnixNow, AppliedSeq = AITimelineSeq.Next() };`n" + $bind + "`n}`n}"
# The keep / ask answer branch from AIPlanner.cs: order application (OnOrder), HeldAnswer, bindSrc selection, and BindKeepFollow.
$keepStart = $plannerSource.IndexOf('        if (a.decision == "keep" || a.decision == "ask")')
$keepEnd = $plannerSource.IndexOf('        if (a.decision == "hold")', $keepStart)
if ($keepStart -lt 0 -or $keepEnd -lt 0) { throw 'Actual keep/ask answer branch markers changed' }
$keepBlock = $plannerSource.Substring($keepStart, $keepEnd - $keepStart)
$planner = $planner.Substring(0, $planner.LastIndexOf('}')) + "public static void ApplyKeepAskForTest(World server, Entity player, float now, PlanAnswerJ a, PlanAnswer an, int reqReport, string reqTrigger = `"goal_stalled`") { _reqReport = reqReport; _reqTrigger = reqTrigger; long decisionSeq = AITimelineSeq.Next(); bool refusedAll = false; int cut = -1; string cutNote = null; StaleAction act = StaleAction.Apply; float secs = 1f; var reply = new { RecallSummaryRaw = (string)null }; List<HostOrder> followed; AIHostOrders.KeepFollowTargets explicitFollow; OrderCompletionConflictReplanPayload completionConflict; string completionConflictKey; long prevOrderSeq = S._orderCauseSeq; S._orderCauseSeq = decisionSeq; try { followed = " + $orderCallText + "; } finally { S._orderCauseSeq = prevOrderSeq; } S.LastDecision = new DecisionFacts { Decision = a?.decision ?? `"keep`", Order = a?.order, Why = a?.why ?? `"`", Report = reqReport, At = now, Unix = UnixNow, AppliedSeq = decisionSeq };`n" + $keepBlock + "`n}`n}"
Set-Content -LiteralPath (Join-Path $generated 'Planner.cs') -Value $planner -Encoding utf8
. (Join-Path $testRoot 'ExtractJoin.ps1')
$life = Get-SourceMembers 'AILife' @(
    'private sealed class State\b', 'private static State S\b', 'private static State Sync\(',
    'public static void Reset\(', 'public static void OnGoalChanged\(',
    'public static List<LifeRepeatFailureFact> TakeExecutionFailures\(', 'private static string Clean\(',
    'private static string Branch\(', 'public static LifeSelection ForGoal\(', 'private static LifeSelection ProgressKey\(',
    'public static int Remaining\(', 'public static int ConfirmedWork\(', 'public static bool RequestSatisfied\(',
    'public static string ExecuteStale\(', 'public static void Starting\(', 'public static void Ended\(',
    'internal static LifeObsFact PeekUpperObs\(')
Set-Content -LiteralPath (Join-Path $generated 'LifeBoundary.cs') -Value ($head + "public static partial class AILife {`n" + $life + "}") -Encoding utf8
. (Join-Path $testRoot 'ExtractFarm.ps1')
$stepScriptPart = Get-SourceMembers 'AIBrain.StepScript' @(
    'private sealed class StepArea\b', 'private static readonly StepArea\[\] _stepAreas\b',
    'private static void ClearRetryUntil\(',
    'private sealed class DebtPickState\b', 'private static readonly Dictionary<string, DebtPickState> _debtPicks\b',
    'private static DebtPickState DebtStateOf\(', 'private const float DebtStaleBackoff\b',
    'internal static void ClearDebtPicks\(', 'internal static void InvalidateDebtReady\(',
    'internal static bool DebtWorkReady\(', 'private static bool TryPickBaseFill\(', 'private static void ApplyDebtPick\(',
    'private static bool StepScriptPickSafe\(', 'private static float RecordScriptDecision\(',
    'private static void StopSkillForDangerWait\(',
    'private sealed class DangerWaitState\b',
    'private static readonly Dictionary<string, DangerWaitState> _dangerWaits\b',
    'private const float DangerWaitReportSeconds\b',
    'private const float DangerWaitGapResetSeconds\b',
    'private static void MarkDangerWaitReported\(',
    'private static void NoteDangerWaitReport\(',
    'private static void StepScriptFrame\(', 'private static void StepScriptApply\(', 'private static bool StepScriptBlockedByCombat\b',
    'private static void ClearUnappliedCommit\(', 'private static void StepScriptRollbackHeldEat\(', 'private static void StepScriptRollbackHeldExitPick\(', 'private static void StepScriptConfirmHeldExitPick\(', 'internal static void StepScriptDropPicks\(',
    'internal static bool StepScriptHasPendingPick\(', 'private static bool StepScriptHasSafetyPick\(', 'private static void StepScriptEnded\(',
    'private static StepArea StepScriptOwner\(', 'private static bool StepScriptInCharge\(',
    'private static bool StepScriptSuppressAfterBuildCheck\(')
$stepScriptPart += Get-SourceMembers 'AIBrain.BaseWalls' @('private static string MbWho\b', 'internal static bool IsDebtCandidate\(')
$stepScriptPart += Get-SourceMembers 'AIBrain.NoProgress' @(
    'private static readonly Dictionary<string, NoProgressWatch> _npWatch\b',
    'private static readonly Dictionary<string, NoProgressVerdict> _npNow\b',
    'private static NoProgressWatch NpWatch\b', 'internal static NoProgressVerdict NoProgressNow\b',
    'private static NoProgressFacts NpFacts\(')
$stepScriptPart += Get-SourceMembers 'AIBrain.BlindDig' @('internal static bool IsDigExploreMode\b')
. (Join-Path $testRoot 'ExtractMove.ps1')
. (Join-Path $testRoot 'ExtractMaintenance.ps1')
$maintBoundary = "using System;`nusing System.Collections.Generic;`nusing Unity.Entities;`nusing Unity.Mathematics;`npublic static partial class AIMaintenance {`n" + $maintProdPart + "`n}"
Set-Content -LiteralPath (Join-Path $generated 'MaintenanceBoundary.cs') -Value $maintBoundary -Encoding utf8
$maintTake = "using System;`nusing System.Collections.Generic;`nusing Unity.Entities;`nusing Unity.Mathematics;`nnamespace MaintTakeScene {`n" + $maintTakeSkill + "public static partial class AIMaintenance {`n" + $maintTakePart + "}`n}"
Set-Content -LiteralPath (Join-Path $generated 'MaintenanceTake.cs') -Value $maintTake -Encoding utf8
$farmBoundary = "using System;`nusing System.Collections.Generic;`nusing System.Runtime.CompilerServices;`nusing System.Text;`nusing Unity.Entities;`nusing Unity.Mathematics;`nusing UnityEngine;`npublic static partial class AIFarm {`n" + $farmStepPart + $farmMemPart + $farmSrcPart + "`n}`npublic static partial class AIBrain {`n" + $stepScriptPart + $farmBrainPart + $moveBrainPart + $maintBrainPart + "`n}"
# the farm and maintenance retry clears share one body: it is taken once, from the file that declares it (AIBrain.StepScript.cs)
$retryClears = [regex]::Matches($farmBoundary, '(?m)^\s*private static void ClearRetryUntil\(').Count
if ($retryClears -ne 1) { throw "Expected one ClearRetryUntil in the extracted AIBrain boundary, found $retryClears" }
Set-Content -LiteralPath (Join-Path $generated 'FarmBoundary.cs') -Value $farmBoundary -Encoding utf8
$baseLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBase.cs') -Raw -Encoding utf8) -split "`r?`n"
$baseErrandPart = ''
foreach ($decl in @(
    'internal static void ErrandEnded\(',
    'internal static bool ErrandFailedFor\(',
    'internal static string ErrandFailWhy\(',
    'internal static int2 ErrandFailTile\b',
    'internal static string ErrandFailWords\b',
    'internal static ErrandFailKind ErrandFailKind\b',
    'internal static string ErrandFailKey\b',
    'internal static string ErrandFailMode\b',
    'internal static ObjectID ErrandFailItem\b',
    'internal static bool ErrandFailUnseen\b',
    'internal static bool TryMatchErrandUnseenFail\(',
    'internal static bool ClearErrandFailFor\('))
{
    $baseErrandPart += Get-Member $baseLines $decl 'AIBase errand member'
}
$craftScriptLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.CraftScript.cs') -Raw -Encoding utf8) -split "`r?`n"
$craftBlockPart = ''
foreach ($decl in @(
    'private sealed class CraftScriptRun\b',
    'private static readonly Dictionary<string, CraftScriptRun> _csRuns\b',
    'private static CraftScriptRun CsRun\b',
    'internal static bool TryRunningIdleDeposit\(',
    'internal static bool IsIdleDepositInFlight\(',
    'internal static bool IdleInCharge\b',
    'internal static bool IdleRetryHold\(',
    'public const float CraftScriptHeartbeatSeconds\b',
    'private static CraftScriptState CsState\(',
    'internal static bool IsDirectGoal\(',
    'private static bool DirectSkillMatches\(',
    'internal static bool DirectChestPin\(',
    'internal static bool TryDirectChestPinTile\(',
    'private static void SetDirectChestPin\(',
    'internal static void CarryDirectChestRun\(',
    'internal static bool ReleaseDirectChestApproach\(',
    'private static void DirectChestEnded\(',
    'internal static bool IsDirectSkillRunningFor\(',
    'private static bool DirectGoalStarted\(',
    'internal static bool CraftScriptDirectBusy\(',
    'internal static void CraftScriptOnGoalCleared\(',
    'internal static void CaptureDirectBeforeReplace\(',
    'internal static void CancelNonCombatEatForDirectGoal\(',
    'internal static void ApplyDirectHandoff\(',
    'internal static void CancelReplacedDirectRun\(',
    'internal static void ClearDirectEndForReplaced\(',
    'internal static bool CraftScriptCheckDirectDone\(',
    'internal static void CraftScriptSettleDirectStop\(',
    'private static void SettleDirectEnd\(',
    'private static void CraftScriptLoadDirect\(',
    'private static void CraftScriptStats\(',
    'private static void CraftScriptFrame\(',
    'private static void CraftScriptEnded\(',
    'private static void IdlePick\(',
    'private static void IdleApply\(',
    'private static void ApplyIdleWork\(',
    'private static void ApplyIdleReflex\(',
    'private static bool ConfirmIdleSkillStarted\(',
    'private static void OnIdleReflexSkillApplied\(',
    'private static void ClearCraftPick\(',
    'private static bool CraftScriptPickSafe\(',
    'private static readonly HashSet<string> _csLoaded\b',
    'private static ChestBlock CandidateChestBlock\(',
    'internal const string TeamStationLabel\b',
    'internal const string SmeltNearLabel\b',
    'private static string CraftRoleOf\(',
    'private static void CraftScriptPick\(',
    'internal static bool CraftScriptReleaseDefer\(',
    'internal static bool CraftScriptGoal\b',
    'internal static bool CraftScriptInCharge\b',
    'private static void ApplyDirectBlocked\(',
    'private static void CraftScriptApply\(',
    'private static int ApplyEmptyTakeRecheckBranch\(',
    'private static string BuildFarTakeHint\(',
    'internal static void CraftScriptBlockFromApproach\('))
{
    $craftBlockPart += Get-Member $craftScriptLines $decl 'AIBrain.CraftScript member'
}
$prepLines = (Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.Preparation.cs') -Raw -Encoding utf8) -split "`r?`n"
$prepPart = ''
foreach ($decl in @(
    'static int _slowLogged;',
    'internal static double PreparationBudgetMs\b',
    'private static readonly AIPrepQueue _prepQueue\b',
    'internal const int R2Split\b',
    'private static bool R2Through\(',
    'internal const double R2FitSlackMs\b',
    'private static readonly Dictionary<object, Dictionary<string, double>> _r2Est\b',
    'private static double R2Estimate\(',
    'private static void R2Learn\(',
    'private static Preparation _buildingJob;',
    'private static void CancelPreparation\(',
    'private static void StepPreparation\(',
    'private const double SlowStepMs\b',
    'internal static long WalkOnlyKey\(',
    'internal static long NoExplosiveKey\(',
    'private static void StepTimed\('))
{
    $prepPart += Get-Member $prepLines $decl 'AIBrain.Preparation member'
}
$prepPart += "    internal sealed partial class Preparation {`n"
$prepPart += Get-Member $prepLines '    internal ChestBlocks ChestBlocks;' 'AIBrain.Preparation chest candidate facts'
$prepPart += Get-Member $prepLines '    public Preparation\(World world, Entity player,' 'AIBrain.Preparation constructor'
$prepPart += "    }`n"
$destBoundary = "using System;`nusing System.Collections.Generic;`nusing System.Diagnostics;`nusing Unity.Entities;`nusing Unity.Mathematics;`nusing UnityEngine;`n" + $destAreaDecl + "`npublic static partial class AIBase {`n" + $baseErrandPart + "`n}`npublic static partial class AIBrain {`n" + $destBrainPart + $craftBlockPart + $moveApproachPart + $prepPart + "`n}"
Set-Content -LiteralPath (Join-Path $generated 'DestApproachBoundary.cs') -Value $destBoundary -Encoding utf8
if ($GenerateOnly) { Write-Host "generated: $generated"; exit 0 }   # the extraction alone (no build)
& dotnet run --project (Join-Path $testRoot 'ExecutionTests.csproj') -c Release
exit $LASTEXITCODE

