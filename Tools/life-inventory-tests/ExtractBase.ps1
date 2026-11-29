$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../Assets/AIPlayerSpike/Scripts/AIBase.cs') -Raw -Encoding UTF8
function Extract-Method([string]$signature) {
  $start = $source.IndexOf($signature)
  if ($start -lt 0) { throw "Frozen source method not found: $signature" }
  $brace = $source.IndexOf('{', $start)
  $depth = 1
  $end = $brace + 1
  while ($depth -gt 0) { if ($source[$end] -eq '{') { $depth++ }; if ($source[$end] -eq '}') { $depth-- }; $end++ }
  return $source.Substring($start, $end - $start)
}
$storable = Extract-Method 'public static List<(int slot, ObjectID id, int amount)> Storable('
$stack = (Extract-Method 'private static bool MayStackStored(').Replace('private static bool MayStackStored(', 'public static bool MayStackStored(')
$known = (Extract-Method 'private static bool MayStoreKnownChest(').Replace('private static bool MayStoreKnownChest(', 'public static bool MayStoreKnownChest(')
$target = Extract-Method 'public static ObjectID ChestTarget('
$text = "// Verbatim method slices extracted from frozen AIBase.cs; supporting calls are stubs.`nusing Unity.Entities;`nusing ChestMem = AIBase.ChestMem;`nusing ChestView = AIBase.ChestView;`nusing Unity.Mathematics;`npublic static class ReviewBase {`n" + $storable + "`n" + $target + "`n" + $stack + "`n" + $known + @'

private static bool StorableKind(World w,ObjectID id,int variation)=>AIBase.StorableKind(w,id,variation);
private static ObjectID ChestItem(World w,Entity p)=>ObjectID.Chest;
private static List<AIBase.ChestMem> BaseChests()=>new();
}
public static class AIBrain {public static AIGoal Goal=>AIGoals.Goal;/* craft script (commit 3): the give limits of a give step the rules run; these cases are the give-first only */internal static bool CraftScriptGive(AIGoal g)=>false;}
'@
Set-Content -LiteralPath (Join-Path $PSScriptRoot 'BaseSourceSlices.cs') -Value $text -Encoding utf8





# 가방상자 검수 2 N-F5: the combat build's AIWeaponHeld.AdoptHand, verbatim from AIFightSkill.cs (the combat side's file), so
# the V6 chosen-hand record and the hand weapon it falls back to run together; the log call and the hand kind are stubs.
$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../Assets/AIPlayerSpike/Scripts/AIFightSkill.cs') -Raw -Encoding UTF8
$adopt = Extract-Method 'public static void AdoptHand('
$fight = "// Verbatim AIWeaponHeld.AdoptHand extracted from AIFightSkill.cs (ExtractBase.ps1); supporting calls are stubs.`nusing Unity.Entities;`npublic static class FightHeld {`n" + $adopt + @'

}
public static class AICombatMode { public enum HandKind { Other, Melee, Ranged } }
public static class AIPlayerSpikeMod { public static readonly List<string> Lines = new(); public static void Log(string s) => Lines.Add(s); public static void LogError(string s, System.Exception e) => Lines.Add("ERROR " + s + " " + e.Message); }
'@
Set-Content -LiteralPath (Join-Path $PSScriptRoot 'FightSourceSlices.cs') -Value $fight -Encoding utf8

# 가방상자 실기결함 검수 1 (2026-11-10): the production AIBody hand choices (ChooseSlot, HandSlot, CanHold, the weapon swap,
# ObjectHitSlot …) verbatim from AIBody.cs as class BodyHands, so the root / object / wall hands of a beam weapon run on the
# fake world with the real AIInventory chosen-hand record (Review1HandCases). AIBaseGuard's pick-up hold rule comes verbatim
# from Core/AIBaseGuard.cs.
$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../Assets/AIPlayerSpike/Scripts/AIBody.cs') -Raw -Encoding UTF8
function Extract-Expr([string]$signature) {
  $start = $source.IndexOf($signature)
  if ($start -lt 0) { throw "Frozen source member not found: $signature" }
  $m = [regex]::Match($source.Substring($start), ";\r?\n"); if (-not $m.Success) { throw "No end: $signature" }; $end = $start + $m.Index
  return $source.Substring($start, $end + 1 - $start)
}
$hands = @(
  (Extract-Method 'internal static int ChooseSlot('), (Extract-Method 'internal static int MainEnd('), (Extract-Method 'private static bool IsTool('),
  (Extract-Method 'private static bool IsGear('), (Extract-Expr 'internal static int HeldHotbarSlot('), (Extract-Expr 'private static bool SwapTarget('),
  (Extract-Method 'private static int HotbarRoom('), (Extract-Method 'private static string GearOnlyHotbar('), (Extract-Method 'private static int BagEmpty('),
  (Extract-Method 'private static int BagTool('), (Extract-Method 'internal static bool CanHold('), (Extract-Method 'internal static int HandSlot('),
  (Extract-Method 'private static int DefaultHandSlot('), (Extract-Method 'private static int PickupHandSlot('), (Extract-Method 'private static int FreeHand('),
  (Extract-Method 'internal static bool HasWorkingPick('), (Extract-Method 'internal static int WeaponSlotForAttack('), (Extract-Method 'internal static int ObjectHitSlot('),
  (Extract-Method 'internal static bool CanHitObject('), (Extract-Method 'internal static bool IsBeamWeapon('), (Extract-Method 'internal static ObjectID SlotItem(')
)
$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../Assets/AIPlayerSpike/Scripts/Core/AIBaseGuard.cs') -Raw -Encoding UTF8
$hold = Extract-Method 'public enum PickupHold {'
$holdChoice = Extract-Expr 'public static PickupHold PickupHoldChoice('
$body = "// Verbatim AIBody hand-choice methods extracted from AIBody.cs (ExtractBase.ps1) as BodyHands; supporting calls are the adapter's.`nusing System;`nusing Unity.Entities;`nusing Unity.Mathematics;`npublic static class BodyHands {`n" + ($hands -join "`n") + "`n}`n// Verbatim from Core/AIBaseGuard.cs`npublic static class AIBaseGuard {`n" + $hold + "`n" + $holdChoice + "`n}`n"
Set-Content -LiteralPath (Join-Path $PSScriptRoot 'BodyHandSlices.cs') -Value $body -Encoding utf8
