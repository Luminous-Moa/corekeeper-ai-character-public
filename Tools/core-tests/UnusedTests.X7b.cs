// 안 쓰는 물건 정리 X7b (design.md 5-2 · 5-3 · 3-4, 7-2 X7b 1 ~ 4): the marked chest gear carried into [안 씀] by the sort — Core AIChestSort.Plan's
// unused trip (before any misplaced item, MineGear, no gear near an enemy, chests left alone), AIUnusedMove.TakeSlot / CarrySlot / ChestMarks,
// GearJudged.Look's chest marks, ShareRegistry.DropSort — by value; the game wiring by its calls.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class UnusedTests
{
    public static void RunX7b()
    {
        bool was = ChestRoleTable.UnusedOn; ChestRoleTable.UnusedOn = true;
        try { X7bCore(); X7bWiring(); }
        finally { ChestRoleTable.UnusedOn = was; }
    }

    static SortPlanFacts Facts7b(List<SortChest> rows, ChestRoleTable t, params GearMark[] marks)
    {
        var pf = new SortPlanFacts { Chests = rows, Roles = t, GroupOf = G, StackOf = S, BagFree = 20, FromX = 0, FromY = 0, NowMs = 1000, Memo = new SortMemo() };
        pf.UnusedMarks.AddRange(marks);
        return pf;
    }
    static GearMark Mark(int x, int y, int slot, string item, int dur) => new GearMark { Key = GearJudged.ChestKey(K(x, y), slot, item, 0), Chest = K(x, y), Slot = slot, Item = item, Variation = 0, Dur = dur };

    static void X7bCore()
    {
        // ---- 1 three of a name (12 · 80 · 100%): only the marked slot goes, for [안 씀], before any misplaced item
        var (rows, t) = Base(); var gear = rows.Find(c => c.X == -5 && c.Y == -1); gear.Items["CopperPickaxe"] = 3; gear.Free = 15;
        rows.Find(c => c.X == 2 && c.Y == -2).Items["Mushroom"] = 4;   // a misplaced item elsewhere
        var m = AIChestSort.Plan(Facts7b(rows, t, Mark(-5, -1, 2, "CopperPickaxe", 12)));
        Check(m.From == K(-5, -1) && m.Takes.Count == 1 && m.Takes[0].Slot == 2 && m.Takes[0].Dur == 12 && m.Takes[0].To == K(5, 3) && m.Takes[0].GearKey == GearJudged.ChestKey(K(-5, -1), 2, "CopperPickaxe", 0) && m.Takes[0].N == 1,
            $"X7b-1 the marked slot only (2 of three CopperPickaxe), for [안 씀] 5,3, before the misplaced Mushroom ({AIChestSortIdle.TripText(m)})");
        var none = AIChestSort.Plan(Facts7b(rows, t));
        Check(none.Takes.Count > 0 && none.Takes.All(x => x.Slot < 0 && x.GearKey == "") && none.Takes.Exists(x => x.Item == "Mushroom"), "X7b-1 no mark: the trip as before (by name, no slot)");
        var pick = AIChestSortIdle.PickOf(m.Takes[0], rows, m.From);
        Check(pick != null && pick.Slot == 2 && pick.Dur == 12 && pick.Variation == 0 && pick.From == "chest:-5,-1" && pick.To == "chest:5,3" && pick.Gear, "X7b-1 the idle pick names the slot and the three (PickOf)");

        // ---- 2 TakeSlot: that very slot when the three are there, else the same chest's slot of the three, else none
        var chest = new List<(int slot, string item, int variation, int amount)> { (2, "CopperPickaxe", 0, 12), (3, "CopperPickaxe", 0, 80), (4, "CopperPickaxe", 0, 100), (5, "CopperPickaxe", 0, 100) };
        var moved = new List<(int slot, string item, int variation, int amount)> { (2, "CopperPickaxe", 0, 100), (3, "CopperPickaxe", 0, 80), (7, "CopperPickaxe", 0, 12) };
        Check(AIUnusedMove.TakeSlot(chest, 2, "CopperPickaxe", 0, 12) == 2 && AIUnusedMove.TakeSlot(chest, 5, "CopperPickaxe", 0, 100) == 5 && AIUnusedMove.TakeSlot(moved, 2, "CopperPickaxe", 0, 12) == 7
            && AIUnusedMove.TakeSlot(moved, 2, "CopperPickaxe", 0, 50) == -1 && AIUnusedMove.TakeSlot(chest, 2, "CopperPickaxe", 1, 12) == -1,
            "X7b-2 the take: slot 2 (12%) itself; a 100% marked at 5 takes 5 (not 4); the slot changed → the chest's 12% at 7; none of the three (50%, another variation) → -1 (the mark goes)");
        // the ledger's chest mark follows within its chest, or goes (5-3)
        var j = new GearJudged(); var c2 = P("CopperPickaxe", "MiningPick", 40, GearAt.Chest, "", 2, 12, 100, K(-5, -1), -5, -1); j.Answer(c2, Judge.Unused, 40, "Grok", 0);
        var c7 = P("CopperPickaxe", "MiningPick", 40, GearAt.Chest, "", 7, 12, 100, K(-5, -1), -5, -1); var c2b = P("CopperPickaxe", "MiningPick", 40, GearAt.Chest, "", 2, 100, 100, K(-5, -1), -5, -1);
        var other = P("CopperPickaxe", "MiningPick", 40, GearAt.Chest, "", 1, 12, 100, K(4, 1), 4, 1);
        var ev = j.Look(new[] { other, c7 }, null, true, null, 10);
        Check(j.Get(c7.Key)?.Value == Judge.Unused && j.Get(c2.Key) == null && ev.Count == 0, "X7b-2 5-3: a chest mark follows its piece to another slot of the same chest (the three the same), not to another chest");
        ev = j.Look(new[] { other, c2b }, null, true, null, 11);
        Check(j.Count == 0 && ev.Count == 1 && ev[0].Contains("상자 칸 7 표시 지움"), $"X7b-2 5-3: found in no slot of its chest — the mark goes, one event ({string.Join(" | ", ev)})");
        // the marks the sort plans: the ledger's chest 안씀 only
        j = new GearJudged(); j.Answer(c2, Judge.Unused, 40, "Grok", 0); j.Answer(c7, Judge.Use, 40, "Grok", 0); j.Answer(Bag("CopperPickaxe", 3, 50), Judge.Unused, 40, "Grok", 0);
        var cm = AIUnusedMove.ChestMarks(j);
        Check(cm.Count == 1 && cm[0].Chest == K(-5, -1) && cm[0].Slot == 2 && cm[0].Item == "CopperPickaxe" && cm[0].Variation == 0 && cm[0].Dur == 12 && cm[0].Key == c2.Key,
            "X7b-1 the chest marks: a chest 안씀 record parsed (chest, slot, item, variation, the shown durability); 씀 and bag marks not");

        // ---- 3 MineGear (B7) → passed over (another member carries it); an enemy near → later; a chest left alone → none
        var pf = Facts7b(rows, t, Mark(-5, -1, 2, "CopperPickaxe", 12)); pf.MineGear.Add("CopperPickaxe");
        var mm = AIChestSort.Plan(pf);
        var pn = Facts7b(rows, t, Mark(-5, -1, 2, "CopperPickaxe", 12)); pn.NoGear = true; var mn = AIChestSort.Plan(pn);
        var ps = Facts7b(rows, t, Mark(-5, -1, 2, "CopperPickaxe", 12)); ps.SkipChests.Add(K(-5, -1)); var ms = AIChestSort.Plan(ps);
        Check(mm.MineSkipped >= 1 && !mm.Takes.Exists(x => x.Slot >= 0) && mn.NearSkipped >= 1 && !mn.Takes.Exists(x => x.Slot >= 0) && !ms.Takes.Exists(x => x.Slot >= 0),
            "X7b-3 B7 MineGear: a CopperPickaxe in the sorter's hand → not this member's carry; an enemy near → later; a chest left alone (another's plan) → not taken");
        // [안 씀] full → no take, said; a [안 씀] chest is never a source
        var (rf, tf) = Base(); var gf = rf.Find(c => c.X == -5 && c.Y == -1); gf.Items["CopperPickaxe"] = 3; rf.Find(c => c.X == 5 && c.Y == 3).Free = 0;
        var mf = AIChestSort.Plan(Facts7b(rf, tf, Mark(-5, -1, 2, "CopperPickaxe", 12)));
        var mu = AIChestSort.Plan(Facts7b(rows, t, Mark(5, 3, 0, "TinSword", 100)));
        Check(mf.Takes.Count == 0 && mf.UnusedNoRoom == 1 && mf.Why.StartsWith("[안 씀] 상자에 자리 없음") && !mu.Takes.Exists(x => x.Slot >= 0),
            $"X7b-3 [안 씀] full: no take ({mf.Why}); a piece already in [안 씀] is never carried");

        // ---- 4 the carry put: the carrier's slot of the three (not the hand nor a chosen hand); none → the Sort row goes
        var bag = new List<(int slot, string item, int variation, int amount)> { (0, "CopperPickaxe", 0, 12), (5, "CopperPickaxe", 0, 100), (9, "CopperPickaxe", 0, 12) };
        Check(AIUnusedMove.CarrySlot(bag, new HashSet<int> { 0 }, "CopperPickaxe", 0, 12) == 9 && AIUnusedMove.CarrySlot(bag, new HashSet<int> { 0, 9 }, "CopperPickaxe", 0, 12) == -1 && AIUnusedMove.CarrySlot(bag, null, "CopperPickaxe", 0, 80) == -1,
            "X7b-4 the put: the bag slot of the three (9, the hand's 0 left out); only in the hand / changed (80%) → none");
        var reg = new ShareRegistry();
        reg.AddOwed("Grok", "CopperPickaxe", 1, "", "chest:5,3", "정리 운반", 0, sort: true); reg.AddOwed("Grok", "CopperPickaxe", 2, "Gemini", "", "몫", 0);
        int dropped = reg.DropSort("Grok", "CopperPickaxe", 1, 10);
        Check(dropped == 1 && reg.SortOwed("Grok", "CopperPickaxe") == 0 && reg.OwedCount("Grok", "CopperPickaxe") == 2 && reg.SortRows("Grok").Count == 0,
            "X7b-4 '운반 중 바뀜': the Sort row goes (DropSort), another's share of the name stays");
        // 3-4: taken out of [안 씀] on purpose → 씀(꺼내 씀), never asked again (X4's rule; the game marks it at the confirmed take)
        j = new GearJudged(); var takenOut = Bag("WoodPantsArmor", 4, 90); j.TakenOut(takenOut, 10, 0);
        Check(j.Get(takenOut.Key)?.Value == Judge.UseTaken && !j.Due(takenOut, 99, 5000), "X7b 3-4 · scene 6: a piece taken out of [안 씀] is 씀(꺼내 씀) — not asked again even when the best rises");
    }

    static void X7bWiring()
    {
        string inv = BagTidyTests.Src("AIInventory.cs"), menu = BagTidyTests.Src("AIInventoryMenu.cs"), sort = BagTidyTests.Src("AIShare.ChestSortIdle.cs"), share = BagTidyTests.Src("AIShare.Deposits.cs"), cs = BagTidyTests.Src("AIBrain.CraftScript.cs"),
            carry = BagTidyTests.Src("AIPlanner.UnusedCarry.cs");
        Check(inv.Contains("&& (_move.errandSlot < 0 || i - inv[0].startIndex == _move.errandSlot)) sources.Add(i);") && inv.Contains("if (_move.errandSlot >= 0 && !_move.errandExactSlot && _move.mode == \"errand_take\" && !ErrandGearSlot(world)) return ErrandEnd(world, SkillStatus.Failed, $\"{AIUnusedMove.SlotGone}")
            && menu.Contains("string currentKey, int slot = -1, int variation = -1, int dur = -1)") && menu.Contains("errandSlot = slot,") && menu.Contains("errandVariation = variation, errandDur = dur,") && menu.Contains("if (frame.errandSlot >= 0) { move.errandSlot = frame.errandSlot;"),
            "X7b wiring 5-2: errandSlot — IdleTakeRow names the slot, the errand takes that slot only (else the chest's slot of the three, else it fails with SlotGone)");
        Check(sort.Contains("AIPlanner.UnusedChestMarks(rows, pf.UnusedMarks);") && sort.Contains("d.Sort.Count, d.Sort.From, currentKey, out block, d.Sort.Slot, d.Sort.Variation, d.Sort.Dur)")
            && sort.Contains("if (t.Slot >= 0) AIPlanner.UnusedCarryTaken(") && sort.Contains("(reason ?? \"\").Contains(AIUnusedMove.SlotGone)) AIPlanner.UnusedTakeGone(")
            && sort.Contains("UnusedSortRoom(b.Id, rows, roles, pf.UnusedMarks.Count);"),
            "X7b wiring: the sort plans the marks, the take names its slot, a confirmed take ends the chest record, SlotGone clears the mark, no [안 씀] room → a spare / waiting");
        Check(cs.Contains("d.DepositCount, d.DepositWhere, AIBody.Current?.Key ?? \"\", out ChestBlock block, AIPlanner.UnusedCarrySlot(server, player, d.Item));") && share.Contains("if (AITestSwitches.ChestSortActive) AIPlanner.UnusedCarryStored(key, item, n);")
            && share.Contains("if (AITestSwitches.ChestSortActive && M.Server != null) AIPlanner.UnusedTakenOut(") && carry.Contains("AIShare.Registry.DropSort(") && carry.Contains("if (!AITestSwitches.ChestSortActive || server == null) return -1;"),
            "X7b wiring: the carry's deposit names the carrier's slot of the three (none → the Sort row goes, -2), a confirmed put ends the carry, a take out of [안 씀] is 씀(꺼내 씀); off → as before");
    }
}
