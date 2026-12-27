# Production memory hooks, with the world/recorder boundary supplied by MemoryStubs.cs.
$experienceLines = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIExperience.cs') -Encoding utf8
$experience = @'
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
internal static partial class RecordedExperience
{
'@
foreach ($decl in @(
    'private sealed class State\b', 'public static string KeyOf\(', 'private static bool Alive\(',
    'public static void GoalStarting\(', 'public static void GoalEnding\(', 'public static void StepNotStarted\(',
    'public static void NoteUseCarried\(', 'private static ExpEndExtra EndExtra\(', 'private static string WorkArea\(',
    'public static void OnReset\(', 'private static ExpRecorder RecHeld\(',
    'private static ExpRecorder FacilityRecorder\(', 'internal static ExpRun FacilityRun\(',
    'internal static string CurrentOpenRunId\(', 'internal static void ChestOk\(',
    'private static void EnsureTrackWorld\(', 'private static string FacilityWorkKeyOf\(',
    'internal static void NoteFacilityNoPath\(', 'internal static bool TryFindLiveFacilityNoPath\(',
    'internal static long CurrentFailToken\(', 'internal static ReportFailRefSnapshot SnapshotFailRefs\(',
    'internal static void FacilityOk\(', 'internal static ExpRun OpenRun\(',
    'internal static long Act\(', 'internal static void ActAround\(', 'private static void ActFailed\(',
    'public static void Order\(', 'private static List<string> HostEnts\(', 'private static string Place\(', 'private static string Here\(', 'private static string PlaceAt\(',
    'private static string AboutJson\(', 'public static void PlanResult\(', 'private static void PlanResultRecord\('))
{
    $experience += Get-Member $experienceLines $decl 'AIExperience member'
}
$experience += "}`npublic static partial class AIActLog {`n"
$experience += Get-SourceMembers 'AIActLog' @('public static bool On\b', 'sealed class Held\b', 'public static void Hold\(', 'public static void FlushRunning\(', 'static void Write\(', 'internal static \(int id, int x, int y\) EffectiveFacilityWay\(', 'internal static void FacilityBlocked\(', 'internal static long FacilityBlockedId\(', 'public static bool WriteNow\(', 'internal static bool WriteNowId\(')
$experience += "}`npublic static partial class AIBrain {`n"
$experience += Get-SourceMembers 'AIBrain' @('public static void HandleGoalCommand\(')
$experience += "}`npublic static partial class AIBody {`n    internal static void StopCommandForTest(World server, Entity player) {`n"
$commands = Get-Content -LiteralPath (Join-Path $repoRoot 'Assets/AIPlayerSpike/Scripts/AIBody.Commands.cs') -Raw -Encoding utf8
$ordersStart = $commands.IndexOf('int[] stopOrders = AIPlanner.CarriedIds(AIBrain.Goal.source);')
$ordersEnd = $commands.IndexOf('AIBrain.SalvTakeHostStop();', $ordersStart)
if ($ordersStart -lt 0 -or $ordersEnd -lt 0) { throw 'Actual /ai stop order capture or post-clear boundary changed' }
$stopOrders = $commands.Substring($ordersStart, $ordersEnd - $ordersStart)
if ($stopOrders -notmatch '(?s)long stopCauseSeq = AITimelineSeq\.Next\(\);.*AIPlanner\.Disable\("/ai stop".*AIBrain\.ClearGoal\(new GoalEnd\("/ai stop"') {
    throw 'Actual /ai stop sequence changed. Capture the order ids and stopCauseSeq before Disable, then clear the goal'
}
$experience += $stopOrders + "`n    }`n}`n"
Set-Content -LiteralPath (Join-Path $generated 'Experience.cs') -Value $experience -Encoding utf8
