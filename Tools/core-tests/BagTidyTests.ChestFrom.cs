// 가방 남김 기본값 후속 (2026-11-24, impl.md 위험 2): with chest sorting on the chests are put away at the tidy, so a chest placed
// outside a plan (the store goal's place line, the widen store's new block chest) comes from a main-base chest that holds one before one is
// made (AIChestSort.ChestFrom). Off: as before.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BagTidyTests
{
    public static void RunChestFrom()
    {
        // 1. where the chest comes from: the bag first; on + one stored → taken; on + none stored → made; off → never taken (made as before)
        Check(AIChestSort.ChestFrom(1, true, true) == AIChestSort.FromBag && AIChestSort.ChestFrom(2, false, false) == AIChestSort.FromBag,
            "CF-1 a chest item in the bag is placed (on and off)");
        Check(AIChestSort.ChestFrom(0, true, true) == AIChestSort.FromChest,
            "CF-1 on, none in the bag, one stored in a main-base chest → taken out (not made)");
        Check(AIChestSort.ChestFrom(0, true, false) == AIChestSort.FromCraft,
            "CF-1 on, none in the bag, none stored or reachable → made as before");
        Check(AIChestSort.ChestFrom(0, false, true) == AIChestSort.FromCraft && AIChestSort.ChestFrom(0, false, false) == AIChestSort.FromCraft,
            "CF-1 off: a stored chest is never taken — made as before");

        // 5. (review.md 중요-1) the stored chest rule both flows read: main base, no missing route lately, not all held by another member's plan,
        //    not open on the host's screen — only such chests hold one → made as before
        StoredChestRow R(int x, bool inMain = true, bool noRoute = false, int may = 1, bool host = false) =>
            new StoredChestRow { Item = "WoodenChest", X = x, Y = 0, N = 1, InMain = inMain, NoRoute = noRoute, MayTake = may, HostUsing = host };
        Check(AIChestSort.StoredOk(R(1)) && !AIChestSort.StoredOk(R(1, inMain: false)) && !AIChestSort.StoredOk(R(1, noRoute: true)) && !AIChestSort.StoredOk(R(1, may: 0))
              && !AIChestSort.StoredOk(R(1, host: true)) && !AIChestSort.StoredOk(null),
            "CF-5 StoredOk: main base, a route, a take the share allows, not the host's open chest");
        string Src5(int bag, bool on, List<StoredChestRow> rows, HashSet<(int x, int y)> tried) { var s = AIChestSort.ChestSource(bag, on, rows, tried, out var p); return s + (p != null ? "@" + p.X : ""); }
        var claimedOnly = new List<StoredChestRow> { R(1, may: 0), R(2, host: true), R(3, noRoute: true), R(4, inMain: false) };
        // GC2 (이동 재구축 3c-3): a chest found with no way lately is tried after the others (a past failure only orders), once (tried)
        Check(Src5(0, true, claimedOnly, null) == AIChestSort.FromChest + "@3" && Src5(0, true, claimedOnly, new HashSet<(int x, int y)> { (3, 0) }) == AIChestSort.FromCraft
              && Src5(0, true, new List<StoredChestRow> { R(1, noRoute: true), R(2) }, null) == AIChestSort.FromChest + "@2",
            "CF-5 · GC2 a chest item held by another member's plan, host-open or outside → not taken; the no-route chest after the others, once (tried), then made");
        Check(Src5(0, true, new List<StoredChestRow> { R(1, may: 0), R(2) }, null) == AIChestSort.FromChest + "@2",
            "CF-5 the claimed chest skipped, the free one taken");
        // 6. the widen store's order (TakeOrMake → StoredChest): take → (not taken) the next stored chest → made; the bag first; off: made
        var rows6 = new List<StoredChestRow> { R(1), R(2, may: 0), R(3) }; var tried = new HashSet<(int x, int y)>(); var seq = new List<string>();
        for (int i = 0; i < 4; i++) { string s = AIChestSort.ChestSource(0, true, rows6, tried, out var p); seq.Add(s + (p != null ? "@" + p.X : "")); if (p == null) break; tried.Add((p.X, p.Y)); }
        Check(string.Join(" ", seq) == "take@1 take@3 craft", $"CF-6 widen order: take the nearest, then the next free one, then make ({string.Join(" ", seq)})");
        Check(Src5(1, true, rows6, null) == AIChestSort.FromBag && Src5(0, false, rows6, null) == AIChestSort.FromCraft && Src5(0, true, null, null) == AIChestSort.FromCraft,
            "CF-6 the bag's first; off never takes; no rows → made");

        // 4. the wiring: on only (ChestSortActive / sortOn), the off lines as they were
        string bas = Src("AIBase.cs"), widen = Src("AIBaseWidenStoreRun.cs"), sort = Src("AIShare.ChestSort.cs"), door = Src("AIBaseWidenDoorRun.cs");
        Check(bas.Contains("if (AITestSwitches.ChestSortActive && AIChestSort.ChestFrom(have, true, StoredChestKnown(ci)) == AIChestSort.FromChest) return ObjectID.None;")
              && bas.Contains("if (AITestSwitches.ChestSortActive && n == 0 && ci != ObjectID.None && AIChestSort.ChestFrom(haveChest, true, StoredChestKnown(ci)) == AIChestSort.FromChest")
              && bas.Contains("foreach (var t in ItemTakeCandidates(server, player, o, curKey, id => id == ci, 1, ") && bas.Contains("if (t.kind == \"take\") t.targetLabel = AIChestSort.StoredChestTakeLabel;")
              // the labelled take kept by the bag surface, taken by the ① rules' store step as its chest preparation (behaviour: execution-tests ● stored chest take)
              && Src("AIBrain.Loop.Build.cs").Contains("c.kind == \"take\" && c.targetLabel != AIChestSort.StoredChestTakeLabel")
              && Src("AIBrain.CraftScript.cs").Contains("if (Goal.kind == GoalKind.Store && CraftScriptState.StorePrepRow(k, c.progress)) return CraftRole.ChestPrep;")
              // 상자-후보-기지밖 (E): the old count is BaseRoom's fallback (off: the same count; CO-4)
              && bas.Contains("if (n == 0 && ci != ObjectID.None && haveChest > 0 && placeHere && !BaseRoom())   // 검수 review-3 H3")   // 보관base-통합 A10
              // a no-way chest taken from after the others, a tried one left out (behaviour: TAKE-SCENE TK2 on the cut members)
              && bas.Contains("return AIChestSort.SourceTakes(r, rows, tried);")
              && bas.Contains("AIChestSort.ChestSource(0, true, StoredRows(ci, out var tried), tried, out _) == AIChestSort.FromChest;") && bas.Contains("c => StoredChestOk(c, ci)))")
              && bas.Contains("r.MayTake = AIShare.ChestTakeAllowed(r.Item, x, y, n, 1, out _);") && bas.Contains("if (r.MayTake > 0) r.HostUsing = AIHostUse.Using(AIBaseTidyRun.HostUse(), x, y, 1, 1);")
              && bas.Contains("if (st == WalkStatus.Failed) { PreRecordedWayId = AIBase.StoredTakeNoRoute(server, _item, _tile, _walk.Words(\"상자로 가지 못함: \"), _walk.FailCode, Key); return FinishWalkFail(_walk, \"상자로 가지 못함: \"); }")
              && bas.Contains("if (!AITestSwitches.ChestSortActive || !IsChestItem(server, item)) return -1;")
              && bas.Contains("if (chestOk != null && !chestOk(c)) continue;"),
            "CF-4 store goal: ChestTarget makes no chest while a main-base chest holds one (on only); the take line (on only) before it; the bag's place line as it was");
        Check(widen.Contains("var stored = AITestSwitches.ChestSortActive && _chestItem != ObjectID.None ? AIBaseWidenStoreRun.StoredChest(server, player, _chestItem, _takeTried) : null;")
              && widen.Contains("if (AIChestSort.ChestFrom(have, AITestSwitches.ChestSortActive, stored.HasValue) == AIChestSort.FromChest)")
              && widen.Contains("new TakeSkill(stored.Value.chest, _chestItem, 1), Ph.Take")
              && widen.Contains("if (have > 0) return PlaceChest(server, player, d, n, now);\n            return TakeOrMake(server, player, d, have, now);")
              && door.Contains("KnownDoorChests(World server, Entity player) => KnownChestsWith(server, player, id => AIEdge.IsDoorItem(server, id));")
              && door.Contains("var r = AIBase.StoredRow(id, x, y, n, false);\n            if (!AIChestSort.StoredOk(r)) return;")
              && widen.Contains("var rows = AIBaseWidenDoorRun.KnownStoredRows(server, player, id => id == chestItem);") && widen.Contains("while (AIChestSort.ChestSource(0, true, rows, tried, out var pick) == AIChestSort.FromChest)"),
            "CF-4 widen store: a stored chest item (the door step's known chests) taken before one is made, on only; the bag's first as before");
        Check(sort.Contains("if (AIBasePick.Parse(w, out bool pickMain, out int px, out int py))") && sort.Contains("var mb = AIShareBases.Main(SharedBases());")
              && sort.Contains("TryFirstPair(w, \"rect:\"") && sort.Contains("var b = StandingBase(p.x, p.z);"),
            "CF-4 PlaceTile matches AIPlaceGoal.Resolve (main base, outpost, rect/line, standing base) without cross-talk");
    }
}
