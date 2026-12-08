param([switch]$GenerateOnly)
$ErrorActionPreference = 'Stop'
$testRoot = $PSScriptRoot
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $testRoot '../..')).Path
$generated = Join-Path $testRoot '.generated'
New-Item -ItemType Directory -Path $generated -Force | Out-Null
$dataSource = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIDecisions.cs') -Raw -Encoding utf8
function Get-ClassText([string]$source, [string]$name) {
    $start = $source.IndexOf("public class $name`r`n")
    if ($start -lt 0) { $start = $source.IndexOf("public class $name`n") }
    if ($start -lt 0) { throw "Class $name was not found" }
    $open = $source.IndexOf('{', $start)
    $depth = 1
    $end = $open + 1
    while ($depth -gt 0 -and $end -lt $source.Length) {
        if ($source[$end] -eq '{') { $depth++ }
        if ($source[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced class $name" }
    return $source.Substring($start, $end - $start)
}
$classes = 'DecisionsSettings','DecisionsUsage','AIGoal','AICandidate' | ForEach-Object { Get-ClassText $dataSource $_ }
$data = "using System;`nusing System.Collections.Generic;`nusing Unity.Entities;`nusing Unity.Mathematics;`n" + ($classes -join "`n")
Set-Content -LiteralPath (Join-Path $generated 'Data.cs') -Value $data -Encoding utf8
# One member of a class (4 spaces in), found by its declaration and taken whole: a one-line member (field, property,
# expression body, enum) or a block up to its closing brace. Braces are counted outside comments, char and string literals.
function Get-Member([string[]]$lines, [string]$decl, [string]$what) {
    $hit = @(for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match ('^    ' + $decl)) { $i } })
    if ($hit.Count -ne 1) { throw "Actual $what declaration changed ($($hit.Count) lines match '$decl')" }
    $depth = 0; $opened = $false
    for ($j = $hit[0]; $j -lt $lines.Count; $j++) {
        $code = $lines[$j] -replace "'(\\.|[^'\\])'", "' '" -replace '"(\\.|[^"\\])*"', '""' -replace '//.*$', ''
        foreach ($ch in $code.ToCharArray()) { if ($ch -eq '{') { $depth++; $opened = $true } elseif ($ch -eq '}') { $depth-- } }
        if ($depth -lt 0) { throw "Unbalanced $what" }
        if ($depth -eq 0 -and ($opened -or $code.TrimEnd().EndsWith(';'))) { return ($lines[$hit[0]..$j] -join "`n") + "`n" }
    }
    throw "Unbalanced $what"
}
$loop = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.Loop.cs') -Raw -Encoding utf8
$loopCycle = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.Loop.Cycle.cs') -Raw -Encoding utf8
$loopBuild = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.Loop.Build.cs') -Raw -Encoding utf8
$loopInput = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.Loop.Input.cs') -Raw -Encoding utf8
$applyStart = $loopCycle.IndexOf('    private static void Apply(World server, Entity player, float now, AICandidate c)')
$applyEnd = $loopCycle.IndexOf('    // Left/right record', $applyStart)
if ($applyStart -lt 0 -or $applyEnd -lt 0) { throw 'Actual Apply method markers changed' }
$apply = "using Unity.Entities;`npublic static partial class AIBrain {`n" + $loopCycle.Substring($applyStart, $applyEnd - $applyStart) + "`n}"
$observeStart = $loop.IndexOf('    public const float ExecutionReviewSeconds')
$observeEnd = $loop.IndexOf('    public static void Tick(', $observeStart)
if ($observeStart -lt 0 -or $observeEnd -lt 0) { throw 'Actual ObserveExecution method markers changed' }
$observe = $loop.Substring($observeStart, $observeEnd - $observeStart)
$apply = "using System;`n" + $apply.Substring(0, $apply.LastIndexOf('}')) + $observe + "`n}"
Set-Content -LiteralPath (Join-Path $generated 'Apply.cs') -Value $apply -Encoding utf8
$surfaceStart = $loopBuild.IndexOf('    private static List<AICandidate> InventoryChoiceSurface(')
$surfaceEnd = $loopBuild.IndexOf('    // ---- refactor S6a:', $surfaceStart)
$jsonStart = $loopInput.IndexOf('    private static string BuildJson(')
$jsonEnd = $loopInput.IndexOf('    internal static string Trim(', $jsonStart)
if ($surfaceStart -lt 0 -or $surfaceEnd -lt 0 -or $jsonStart -lt 0 -or $jsonEnd -lt 0) { throw 'Actual menu surface/request methods changed' }
$surface = "using System;`nusing System.Collections.Generic;`nusing System.Text;`nusing Unity.Entities;`nusing UnityEngine;`npublic static partial class AIBrain {`n" + $loopBuild.Substring($surfaceStart, $surfaceEnd - $surfaceStart) + $loopInput.Substring($jsonStart, $jsonEnd - $jsonStart) + "`n}"
$budget = Get-Member ($loop -split "`r?`n") 'private static bool CallBudgetOk\(' 'CallBudgetOk'
$surface = $surface.Substring(0, $surface.LastIndexOf('}')) + $budget + "`n}"
Set-Content -LiteralPath (Join-Path $generated 'MenuSurface.cs') -Value $surface -Encoding utf8
$bodySource = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBody.cs') -Raw -Encoding utf8
$stopStart = $bodySource.IndexOf('    public static void Stop(World server, Entity player, float now, string reason, bool hard = false)')
$stopEnd = $bodySource.IndexOf('    private static bool IsDown(', $stopStart)
$endStart = $bodySource.IndexOf('    private static void EndSkill(')
$endEnd = $bodySource.IndexOf('    // Test-only commands', $endStart)
if ($stopStart -lt 0 -or $stopEnd -lt 0 -or $endStart -lt 0 -or $endEnd -lt 0) { throw 'Actual body method markers changed' }
$body = "using System;`nusing Unity.Entities;`nusing Unity.Mathematics;`nusing Unity.Transforms;`npublic static partial class AIBody {`n" + $bodySource.Substring($stopStart, $stopEnd - $stopStart) + $bodySource.Substring($endStart, $endEnd - $endStart) + "`n}"
Set-Content -LiteralPath (Join-Path $generated 'Body.cs') -Value $body -Encoding utf8
$actionSource = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIActions.cs') -Raw -Encoding utf8
$staleStart = $actionSource.IndexOf('    public static string Stale(World server, Entity player, AICandidate c)')
$staleEnd = $actionSource.IndexOf('    private static string MineStale(', $staleStart)
if ($staleStart -lt 0 -or $staleEnd -lt 0) { throw 'Actual Stale method markers changed' }
$stale = "using Unity.Entities;`npublic static partial class AIActions {`n" + $actionSource.Substring($staleStart, $staleEnd - $staleStart) + "`n}"
Set-Content -LiteralPath (Join-Path $generated 'Stale.cs') -Value $stale -Encoding utf8
$brainSource = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBrain.cs') -Raw -Encoding utf8
$endedStart = $brainSource.IndexOf('    private static bool SkillRule(')
$endedEnd = $brainSource.IndexOf('    public static void HandleGoalCommand(', $endedStart)
$dropStart = $brainSource.IndexOf('    internal static void CancelPendingChoices(')
$dropEnd = $brainSource.IndexOf('    // The goal state and its life', $dropStart)
if ($endedStart -lt 0 -or $endedEnd -lt 0 -or $dropStart -lt 0 -or $dropEnd -lt 0) { throw 'Actual skill-ended callback markers changed' }
$owedStart = $brainSource.IndexOf('    // DROP-OWED-CALL BEGIN')
$owedEnd = $brainSource.IndexOf('    // DROP-OWED-CALL END', $owedStart)
if ($owedStart -lt 0 -or $owedEnd -lt 0) { throw 'Actual DropOwedCall markers changed' }
$ended = "using System;`nusing Unity.Entities;`nusing Unity.Mathematics;`npublic static partial class AIBrain {`n" + $brainSource.Substring($endedStart, $endedEnd - $endedStart) + $brainSource.Substring($dropStart, $dropEnd - $dropStart) + $brainSource.Substring($owedStart, $owedEnd - $owedStart) + "`n}"
Set-Content -LiteralPath (Join-Path $generated 'Ended.cs') -Value $ended -Encoding utf8
$plannerSource = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIPlanner.cs') -Raw -Encoding utf8
$answerTypes = ($plannerSource -split "`n" | Where-Object { $_.StartsWith('[Serializable] public class Plan') }) -join "`n"
$planner = "using System;`nusing System.Text;`nusing System.Collections.Generic;`nusing Unity.Entities;`nusing UnityEngine;`nusing UnityEngine.Networking;`n" + $answerTypes + "`npublic static partial class AIPlanner {`n"
# The planner members the tests run (goal end and the next step, the step answer, hold, the held stop, the report and its
# request, the plan step's goal, the answer's orders), each taken whole from AIPlanner.cs. The planner's other members are
# not taken; the feature hooks these members call are boundaries in PlannerBoundary.cs. RequestReplan lives in
# AIPlanner.ReplanAfterAnswer.cs, which the project compiles whole.
$plannerLines = $plannerSource -split "`n"
foreach ($decl in @(
    'public static void AddEvent\(', 'internal static void ClearEvents\(', 'internal static void ClearSentEvents\(',
    'internal static void AddExecutionObservation\(', 'internal static int CancelPendingSkillObservations\(',
    'public static void OnGoalEnded\(', 'private static bool UpperAskable\(', 'internal static void PauseSettle\(',
    'private enum StepStart\b', 'private static \(StepStart outcome, string reason\) PreparePlannedStep\(',
    'private static void StartNextStep\(', 'private static void StepCannotStart\(',
    'internal static string ApplyStep\(', 'private static void EndByStop\(', 'private static HoldMeaning HoldMeaningNow\(',
    'private static void ApplyHold\(', 'public static bool TickPendingStop\(', 'internal static string AppendRejected\(',
    'private static void NoteRejected\(', 'public static bool ReplanPending\b', 'private static bool PendingFree\b',
    'private static void HoldTrigger\(', 'private static void DropHostWordsForUpperOff\(',
    'private static void Report\(', 'private static void ReportImpl\(', 'private static void RecordsFailedBefore\(',
    'private static void TickHeldRequest\(', 'private static void SendHeldRequest\(', 'private static void FinishAnswer\(',
    'internal static void ApplyStepExtras\(', 'private static void SetGoalFrom\(',
    'private static List<HostOrder> OnOrder\(', 'private static void ReportCompletionConflict\('))
{
    $planner += Get-Member $plannerLines $decl 'planner member'
}
$nextLine = ($plannerSource -split "`n" | Where-Object { $_.Contains('if (S._planNext) { S._planNext = false; ') -and $_.Contains('StartNextStep(') })   # the line may time StartNextStep in a frame-profiler section
if ($nextLine.Count -ne 1) { throw 'Actual next-step scheduler changed' }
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
$planner += "public static void TickNextStep(World server, Entity player, float now) {`n" + $nextLine + "`n}`npublic static bool TickHeldBranchForTest() {`n" + $heldBranch + "`nreturn false;`n}`n}"
$plannerAll = $plannerSource -split "`n"
$pendingAt = @(for ($i = 0; $i -lt $plannerAll.Count; $i++) { if ($plannerAll[$i].Contains('if (_pendingTrigger != null && now >= _retryAt)')) { $i } })
if ($pendingAt.Count -ne 1) { throw 'Actual pending report scheduler changed' }
$pendingLine = $plannerAll[$pendingAt[0]]
# an 'else' continues the branch before it. That branch may only be the test-only arena-return hold (off here): any other
# condition would be lost when the line stands alone
if ($pendingLine -match '^\s*else\s') {
    if ($plannerAll[$pendingAt[0] - 1] -notmatch '^\s*if \(_pendingTrigger != null && AITestControl\.ReturnHoldsReport\) \{ \}') { throw 'Actual pending report scheduler changed (the branch before it is not the arena-return hold)' }
    $pendingLine = $pendingLine -replace '^(\s*)else\s+', '$1'
}
$reportSource = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIPlanReport.cs') -Raw -Encoding utf8
$reportLines = @($reportSource -split "`n" | Where-Object { $_.Contains('sb.Append(') -and ($_.Contains('expedition_observation') -or $_.Contains('\"events\"') -or $_.Contains('last_answer_rejected')) })
if ($reportLines.Count -ne 3 -or ($reportSource -split "`n" | Where-Object { $_.Contains('sb.Append(AIReportGoal.PlanPart(f.Goal, Esc));') }).Count -ne 1) { throw 'Actual expedition/event/order/rejection report fields changed' }
# the order fields are drawn by Core/AIReportGoal.PlanPart (compiled whole here): its line, with the planner's state for the goal facts
$orderLine = @((Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/Core/AIReportGoal.cs') -Encoding utf8) | Where-Object { $_.Contains('sb.Append(g.Orders.ReportFields(g.NowT, esc, g.LastDecision?.Report ?? 0, g.LastEnd?.Answer ?? 0))') })
if ($orderLine.Count -ne 1) { throw 'Actual order report field changed' }
$reportLines = @($reportLines[0], $orderLine[0].Replace('g.Orders.ReportFields(g.NowT, esc, g.LastDecision?.Report ?? 0, g.LastEnd?.Answer ?? 0)', 'S.Orders.ReportFields(nowT, Esc, 0)')) + $reportLines[1..2]
# slim: the slim report (AITestSwitches.ReportSlim, Core/AIReportSlim) is off here; core-tests check its fields
$planner = $planner.Substring(0, $planner.LastIndexOf('}')) + "public static void TickPending(World server, Entity player, float now) { if (_req == null) {`n" + $pendingLine + "`n} }`nprivate static string ReportFields() { var sb = new StringBuilder(); float nowT = Time.realtimeSinceStartup; bool slim = false; var events = S.PendingEvents;`n" + ($reportLines -join "`n") + "`nreturn sb.ToString().TrimEnd(','); }`n}"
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
$planner = $planner.Substring(0, $planner.LastIndexOf('}')) + "public static List<HostOrder> ApplyOrderBoundaryForTest(World server, Entity player, float now, PlanAnswerJ a, int cut, string cutNote, StaleAction act = StaleAction.Apply) {`n" + $orderApplyLines[0] + "`nList<HostOrder> followed; AIHostOrders.KeepFollowTargets explicitFollow; string completionConflict, completionConflictKey;`nfollowed = " + $orderCallText + ";`nif (refusedAll) {`n" + ($orderApplyLines[1..2] -join "`n") + "`n}`nreturn followed; }`n}"
# The accepted set answer, narrowed to what the tests check: the owner of each explicit maximum (carry, BindPlanLimits and
# its rejection), the plan set, the carried orders' source and step 1's goal. The side work between them (K3 credit,
# smelt overlap, bag tidy, store routes, share, chest checks, the step-1 recheck) is not taken: each is its own feature
# with its own tests, and the harness has none of their game state.
$bindStart = $plannerSource.IndexOf('        var carry = new List<HostOrder>(followed);')
# the method's own Applied++ (8 spaces at the line start), not one inside an earlier block (the overlap keep's, 12 spaces)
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
$sourceAt = Get-BindLine '^\s*foreach\s*\(var o in carry\)\s*o\.Source\s*=\s*src;' 'carried order source'
$goalFrom = Get-BindLine '^\s*if\s*\(ReferenceEquals\(S\.Plan\.Current,\s*steps\[0\]\)\)' 'step 1 goal'
$goalTo = Get-BindLine 'var s0 = S\.Plan\.Current;\s*SetGoalFrom\(' 'step 1 goal (else)'
if ($goalTo -lt $goalFrom) { throw 'Actual accepted-plan step 1 goal changed (else before if)' }
# the lines not taken (the side work) may end the answer early or refuse it: only the six known early returns, else stop
$taken = @(0..$headEnd) + $setAt + $sourceAt + @($goalFrom..$goalTo)
$exits = @(for ($i = 0; $i -lt $bindLines.Count; $i++) { if ($taken -notcontains $i -and (($bindLines[$i] -replace '//.*$', '') -match '\breturn\b|AppendRejected\(|_pendingTrigger\s*=')) { $bindLines[$i].Trim() } })
if ($exits.Count -ne 6 -or @($exits | Where-Object { $_ -notmatch '^return;' }).Count -ne 0) { throw "Actual accepted-plan side branches changed ($($exits.Count) return/refusal lines not taken, 6 known): $($exits -join ' | ')" }
$bind = ($bindLines[0..$headEnd] + $bindLines[$setAt] + $bindLines[$sourceAt] + $bindLines[$goalFrom..$goalTo]) -join "`n"
$planner = $planner.Substring(0, $planner.LastIndexOf('}')) + "public static void ApplyPlanForTest(World server, Entity player, float now, List<PlanStep> steps, List<HostOrder> followed, string src) { var a = new {why = `"fixture accepted reasoning`", decision = `"set`"};`n" + $bind + "`n}`n}"
# The keep / ask answer branch from AIPlanner.cs: order application (OnOrder), HeldAnswer, bindSrc selection, and BindKeepFollow.
$keepStart = $plannerSource.IndexOf('        if (a.decision == "keep" || a.decision == "ask")')
$keepEnd = $plannerSource.IndexOf('        if (a.decision == "hold")', $keepStart)
if ($keepStart -lt 0 -or $keepEnd -lt 0) { throw 'Actual keep/ask answer branch markers changed' }
$keepBlock = $plannerSource.Substring($keepStart, $keepEnd - $keepStart)
$planner = $planner.Substring(0, $planner.LastIndexOf('}')) + "public static void ApplyKeepAskForTest(World server, Entity player, float now, PlanAnswerJ a, PlanAnswer an, int reqReport, string reqTrigger = `"goal_stalled`") { _reqReport = reqReport; _reqTrigger = reqTrigger; bool refusedAll = false; int cut = -1; string cutNote = null; StaleAction act = StaleAction.Apply; float secs = 1f; var reply = new { RecallSummaryRaw = (string)null }; List<HostOrder> followed; AIHostOrders.KeepFollowTargets explicitFollow; string completionConflict, completionConflictKey; followed = " + $orderCallText + ";`n" + $keepBlock + "`n}`n}"
Set-Content -LiteralPath (Join-Path $generated 'Planner.cs') -Value $planner -Encoding utf8
if ($GenerateOnly) { Write-Host "generated: $generated"; exit 0 }   # the extraction alone (no build)
& dotnet run --project (Join-Path $testRoot 'ExecutionTests.csproj') -c Release
exit $LASTEXITCODE

