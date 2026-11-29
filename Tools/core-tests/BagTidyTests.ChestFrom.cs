// 가방 남김 기본값 후속 (2026-11-24, impl.md 위험 2 · 3): with chest sorting on the chests are put away at the tidy, so a chest placed
// outside a plan (the store goal's place line, the widen store's new block chest) comes from a main-base chest that holds one before one is
// made (AIChestSort.ChestFrom); and the place check's want leaves the chest items out (AIChestSort.WantRows). Off: as before.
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

        // 2. the place check's want: the chest items left out, every other row kept as it was (the tidy itself still puts the chests)
        var rows = new List<TidyItem> { On("WoodenChest", ShareKind.Chest, 2), On("Wood", ShareKind.Material, 30), On("BombPepperSeed", ShareKind.Seed, 4), On("SmallBomb", ShareKind.Explosive, 1) };
        var kept = AIChestSort.WantRows(rows);
        Check(kept.Count == 3 && !kept.Exists(t => t.Kind == ShareKind.Chest) && kept.Select(t => t.Item).SequenceEqual(new[] { "Wood", "BombPepperSeed", "SmallBomb" }) && kept.All(t => rows.Contains(t)),
            "CF-2 WantRows drops the chest rows only (the same rows, in order)");
        Check(Txt(AIShareRules.TidyPlan(rows, null, AIShareRules.TidyAt.T2)).Contains("WoodenChest:2/keep0") && !Txt(AIShareRules.TidyPlan(kept, null, AIShareRules.TidyAt.T2)).Contains("WoodenChest"),
            "CF-2 the tidy still puts the chests (TidyPlan over every row); the want has none");
        Check(AIChestSort.WantRows(null).Count == 0 && AIChestSort.WantRows(new List<TidyItem> { null }).Count == 0, "CF-2 null / null rows: nothing");

        // 3. the tilt it removes: every base chest opened and full, the bag holds only the chest about to be placed — before, that chest was
        //    the want with no room (allowed); now nothing to put (skipped)
        var full = new SortChest { Key = "a", X = 0, Y = 0, Free = 0 }; full.Items["Wood"] = 9999;
        ChestPlaceFacts F(List<TidyItem> bag) => new ChestPlaceFacts
        {
            IsChest = true, InBase = true, Count = 1, Item = "WoodenChest", TableLive = true, BaseId = "b", Chests = new List<SortChest> { full },
            Want = AIChestSort.WantOf(null, AIShareRules.TidyPlan(bag, null, AIShareRules.TidyAt.T2).ConvertAll(p => new ChestWant { Item = p.Item, N = p.Put, Group = ChestGroup.Placeable, Stack = 1 })),
        };
        var onlyChest = new List<TidyItem> { On("WoodenChest", ShareKind.Chest, 1) };
        var before = AIChestSort.PlaceAllowed(F(onlyChest)); var now = AIChestSort.PlaceAllowed(F(AIChestSort.WantRows(onlyChest)));
        Check(before.Checked && before.Allow && now.Checked && !now.Allow && now.Why.Contains("넣을 것 없음"),
            $"CF-3 the chest to place is no surplus asking for room: before allowed ({before.Log}), now skipped ({now.Why})");
        var withWood = new List<TidyItem> { On("WoodenChest", ShareKind.Chest, 1), On("Wood", ShareKind.Material, 30) };
        var wood = AIChestSort.PlaceAllowed(F(AIChestSort.WantRows(withWood)));
        Check(wood.Checked && wood.Allow, $"CF-3 a real surplus with no room still allows one ({wood.Log})");

        // 5. (review.md 중요-1) the stored chest rule both flows read: main base, no missing route lately, not all held by another member's plan,
        //    not open on the host's screen — only such chests hold one → made as before
        StoredChestRow R(int x, bool inMain = true, bool noRoute = false, int may = 1, bool host = false) =>
            new StoredChestRow { Item = "WoodenChest", X = x, Y = 0, N = 1, InMain = inMain, NoRoute = noRoute, MayTake = may, HostUsing = host };
        Check(AIChestSort.StoredOk(R(1)) && !AIChestSort.StoredOk(R(1, inMain: false)) && !AIChestSort.StoredOk(R(1, noRoute: true)) && !AIChestSort.StoredOk(R(1, may: 0))
              && !AIChestSort.StoredOk(R(1, host: true)) && !AIChestSort.StoredOk(null),
            "CF-5 StoredOk: main base, a route, a take the share allows, not the host's open chest");
        string Src5(int bag, bool on, List<StoredChestRow> rows, HashSet<(int x, int y)> tried) { var s = AIChestSort.ChestSource(bag, on, rows, tried, out var p); return s + (p != null ? "@" + p.X : ""); }
        var claimedOnly = new List<StoredChestRow> { R(1, may: 0), R(2, host: true), R(3, noRoute: true), R(4, inMain: false) };
        Check(Src5(0, true, claimedOnly, null) == AIChestSort.FromCraft,
            "CF-5 a chest item held by another member's plan (and only host-open, no-route or outside chests besides) → not taken, made as before");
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
              && bas.Contains("res.AddRange(ItemTakeCandidates(server, player, o, curKey, id => id == ci, 1, ")
              // 상자-후보-기지밖 (E): the old count is BaseRoom's fallback (off: the same count; CO-4)
              && bas.Contains("if (n == 0 && ci != ObjectID.None && haveChest > 0 && placeHere && !BaseRoom())   // 검수 review-3 H3")   // 보관base-통합 A10
              && bas.Contains("static bool StoredChestOk(ChestMem c, ObjectID ci) => c.items.TryGetValue(ci, out int k) && AIChestSort.StoredOk(StoredRow(ci, c.tile.x, c.tile.y, k, true));")
              && bas.Contains("return AIChestSort.ChestSource(0, true, rows, null, out _) == AIChestSort.FromChest;") && bas.Contains("c => StoredChestOk(c, ci)));")
              && bas.Contains("r.MayTake = AIShare.ChestTakeAllowed(r.Item, x, y, n, 1, out _);") && bas.Contains("if (r.MayTake > 0) r.HostUsing = AIHostUse.Using(AIBaseTidyRun.HostUse(), x, y, 1, 1);")
              && bas.Contains("if (st == NavStatus.Failed) { AIBase.StoredTakeNoRoute(server, _item, _tile); return Finish(SkillStatus.Failed, \"상자로 가지 못함: \" + _nav.FailReason); }")
              && bas.Contains("if (!AITestSwitches.ChestSortActive || !IsChestItem(server, item)) return;")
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
        Check(sort.Contains("AIShareRules.TidyPlan(AIChestSort.WantRows(ChestTidyItems(server, player, rest, taken)), new HashSet<string>())"),
            "CF-4 WantNow reads its surplus through WantRows (Judge runs on only)");
    }
}
