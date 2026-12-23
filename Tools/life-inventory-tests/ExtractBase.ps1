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
$storable = Extract-Method 'public static List<(int slot, ObjectID id, int amount)> Storable('   # with StorableKinds and SlotsOf after it: the first braces are SlotsOf's
$bare = $source.Substring($source.IndexOf('public static bool BareStoreTakes('))
$bare = $bare.Substring(0, $bare.IndexOf(';') + 1)
$stack = (Extract-Method 'private static bool MayStackStored(').Replace('private static bool MayStackStored(', 'public static bool MayStackStored(')
$known = (Extract-Method 'private static bool MayStoreKnownChest(').Replace('private static bool MayStoreKnownChest(', 'public static bool MayStoreKnownChest(')
$target = Extract-Method 'public static ObjectID ChestTarget('
$prepAlt = (Extract-Method 'internal static bool HasStorePrepAlternative(').Replace('internal static bool HasStorePrepAlternative(', 'public static bool HasStorePrepAlternative(')
$storeSkill = Extract-Method 'public class StoreSkill : AISkill'
$takeSkill = Extract-Method 'public class TakeSkill : AISkill'
$text = "// Verbatim method slices extracted from frozen AIBase.cs; supporting calls are stubs.`nusing System.Collections.Generic;`nusing Inventory;`nusing Unity.Entities;`nusing ChestMem = AIBase.ChestMem;`nusing ChestView = AIBase.ChestView;`nusing Unity.Mathematics;`nusing Unity.Transforms;`npublic static class ReviewBase {`n" + $bare + "`n" + $storable + "`n" + $target + "`n" + $stack + "`n" + $known + "`n" + $prepAlt + @'

public static bool TestStoredChestKnown;
public static bool TestStoreAwayFromBase;
public static System.Func<int2, TunnelPlan> TestPlanC;
private static bool StorableKind(World w,ObjectID id,int variation)=>AIBase.StorableKind(w,id,variation);
private static ObjectID ChestItem(World w,Entity p)=>ObjectID.Chest;
private static List<AIBase.ChestMem> BaseChests()=>new();
private static List<AIBase.ChestMem> StoreRoomChests(string where)=>BaseChests();
private static bool BaseRoomForStore(World w,Entity p,List<(int slot, ObjectID id, int amount)> storable,string where,System.Func<bool> legacyRoom)=>legacyRoom();
private static bool StoredChestKnown(ObjectID ci)=>TestStoredChestKnown;
private static bool StoreAwayFromBase(AIGoal g,float3 pos)=>TestStoreAwayFromBase;
private static bool BaseStand(World w,Entity p,out int2 stand){stand=default;return TestStoreAwayFromBase;}
private static List<ChestView> ChestsInView(World w,Entity p)=>AIBase.ChestsInView(w,p);
private static List<ChestMem> KnownChests()=>AIBase.KnownChests();
private static bool StoredChestOk(ChestMem c,ObjectID ci)=>c.items.TryGetValue(ci,out int n)&&n>0;
private static bool InViewChest(List<ChestView> inView,ChestMem c)=>inView.Exists(x=>math.all(AIBody.TileOf(x.pos)==c.tile)&&x.id==c.id);
private static List<int2> StoreSpotTiles(int2 c,int r,System.Func<int2,bool> inBase)=>null;
private static bool InMainBase(int2 tile)=>AIBase.InMainBase(tile);
private sealed class PlanSlotProbe { public bool Handled, CanActNow, Waiting; public int RouteSteps = -1; }
private static class AIBasePlanPlace { public static PlanSlotProbe ProbePlanSlot(World w,Entity p,ObjectID ci)=>new(); }
private static class AIPlaceSpot { public const int SearchR=6; public static List<AICandidate> Candidates(World w,Entity p,ObjectID item,string head,string why,bool prog,out string w1,out string w2,bool b1,object area,bool areaOnly,object hold,bool plan,List<int2> boundary,string label){w1="";w2="";return new();} }
}
public static partial class AIBrain {public static AIGoal Goal=>AIGoals.Goal;internal static bool CraftScriptGive(AIGoal g)=>AIPlanner.SalvagingGoal(g);internal static TunnelPlan PlanC(World w,Entity p,int2 t,out string why){why="";return ReviewBase.TestPlanC!=null?ReviewBase.TestPlanC(t):null;}}
'@ + "`n" + $storeSkill + "`n" + $takeSkill + "`n"
[System.IO.File]::WriteAllText((Join-Path $PSScriptRoot 'BaseSourceSlices.cs'), ($text -replace "`r`n", "`n").TrimEnd() + "`n", [System.Text.UTF8Encoding]::new($false))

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
  (Extract-Method 'private static bool TryReadMiningCandidate('), (Extract-Method 'internal static int ChooseSlot('), (Extract-Method 'internal static int MainEnd('), (Extract-Method 'private static bool IsTool('),
  (Extract-Method 'private static bool IsGear('), (Extract-Expr 'internal static int HeldHotbarSlot('), (Extract-Expr 'private static bool SwapTarget('),
  (Extract-Method 'private static int HotbarRoom('), (Extract-Method 'private static string GearOnlyHotbar('), (Extract-Method 'private static int BagEmpty('),
  (Extract-Method 'private static bool TryBestBagMining('), (Extract-Method 'private static int BagTool('), (Extract-Expr 'internal static bool CanHold('), (Extract-Method 'internal static bool CanHoldAt('), (Extract-Method 'internal static bool PlannedMiningTool('), (Extract-Method 'internal static int HandSlot('),
  (Extract-Method 'private static int DefaultHandSlot('), (Extract-Method 'private static int PickupHandSlot('), (Extract-Method 'private static int FreeHand('),
  (Extract-Method 'internal static int WeaponSlotForAttack('), (Extract-Method 'private static bool TryMeleeObjectSlot('), (Extract-Method 'private static bool TryAttackNonMelee('), (Extract-Method 'internal static int ObjectHitSlot('),
  (Extract-Method 'internal static bool CanHitObject('), (Extract-Method 'internal static bool IsBeamWeapon('), (Extract-Method 'internal static bool IsNonMeleeWeapon('), (Extract-Method 'internal static ObjectID SlotItem(')
)
$body = "// Verbatim AIBody hand-choice methods extracted from AIBody.cs (ExtractBase.ps1) as BodyHands; supporting calls are the adapter's.`nusing System;`nusing Unity.Entities;`nusing Unity.Mathematics;`npublic static class BodyHands {`n" + ($hands -join "`n") + "`n}`n"
Set-Content -LiteralPath (Join-Path $PSScriptRoot 'BodyHandSlices.cs') -Value $body -Encoding utf8
