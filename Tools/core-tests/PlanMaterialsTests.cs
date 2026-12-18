// P1: 실행층 정비 ① 커밋 5 — P1 (the plan walked once on a virtual bag), P2 (preparation steps put in), the short mark, C5,
// the received plan's first step and the repeat words (design 5-1 ~ 5-4, 9장 코어 시험 목록, 10장 지킬 것 1~9 · 13 · 14 · 16).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class PlanMaterialsTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static PlanStep S(string d, string item, int n = 0, string where = null, string mode = null, string countIs = null) { var s = new PlanStep(d, item, n, where, mode: mode); s.CountIs = countIs; return s; }
    const string Anvil = "station:Anvil@1,0", Furnace = "station:Furnace@0,-2";
    static PlanWorld World(Dictionary<string, int> bag, Dictionary<string, PlanCraftCost> crafts = null, bool smelt = true)
    {
        var w = new PlanWorld();
        foreach (var kv in bag) { w.BagMaterial[kv.Key] = kv.Value; w.BagTotal[kv.Key] = kv.Value; }
        crafts = crafts ?? new Dictionary<string, PlanCraftCost>();
        w.Craft = (item, where) => crafts.TryGetValue(item, out var c) ? c : null;
        w.Smelt = (output, where) => smelt && output == "CopperBar" ? new PlanSmeltCost { Station = Furnace, Input = "CopperOre", Per = 1, Seconds = 7f } : null;
        return w;
    }
    static PlanCraftCost Bars(int n) => new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", n) } };
    static Dictionary<string, PlanCraftCost> Suit() => new Dictionary<string, PlanCraftCost> { ["CopperHelm"] = Bars(6), ["CopperBreastArmor"] = Bars(8), ["CopperPantsArmor"] = Bars(7), ["CopperSword"] = Bars(5) };

    public static void Run()
    {
        // ---- K1: the user play's full set (827.2): bar 23, ore 0, 26 needed
        var k1 = new List<PlanStep> { S("craft", "CopperHelm", 1, Anvil), S("craft", "CopperBreastArmor", 1, Anvil), S("craft", "CopperPantsArmor", 1, Anvil), S("craft", "CopperSword", 1, Anvil),
            S("give", "CopperHelm", 1, "host"), S("give", "CopperBreastArmor", 1, "host"), S("give", "CopperPantsArmor", 1, "host"), S("give", "CopperSword", 1, "host") };
        var w = World(new Dictionary<string, int> { ["CopperBar"] = 23 }, Suit());
        var walk = AIPlanMaterials.Walk(k1, w);
        string text = AIPlanMaterials.ShortText(walk);
        Program.Check(walk.DirectByItem.Count == 1 && walk.DirectByItem["CopperBar"] == 3 && walk.FirstShort == 3 && walk.Direct[0].Have == 2 && walk.Direct[0].Need == 5
            && walk.Chained.Count == 1 && walk.Chained[0].Step == 7 && walk.Chained[0].FromStep == 3 && text.Contains("CopperBar 3 모자람(4단계 craft CopperSword 1 station:Anvil@1,0: 2/5") && text.Contains("이어진 부족: give CopperSword 1 host(4단계 부족에서 이어짐)") && text.Contains("CopperBar 제련 가능 0(가방·시설 10칸 안 상자의 CopperOre 0)"),
            "K1: direct shortage CopperBar 3 at step 4 (2/5), the give of the sword a chained shortage (not summed again), smelting 0: " + text);
        // nothing short → no words; the plan is never refused (no refusal path at all)
        Program.Check(AIPlanMaterials.ShortText(AIPlanMaterials.Walk(k1, World(new Dictionary<string, int> { ["CopperBar"] = 26 }, Suit()))) == null && !Src("Core/AIPlanMaterials.cs").Contains("Refuse"),
            "K1 with 26 bars: nothing short; P1 refuses nothing (사용자 결정 11-12: taken, the shortage only said)");
        // ---- count_is (개정 2): a total gather adds only what is missing, a more one its count; a total craft already had makes nothing
        var g = AIPlanMaterials.Walk(new List<PlanStep> { S("gather", "CopperOre", 10, countIs: "total"), S("give", "CopperOre", 12, "host") }, World(new Dictionary<string, int> { ["CopperOre"] = 4 }));
        var gm = AIPlanMaterials.Walk(new List<PlanStep> { S("gather", "CopperOre", 10, countIs: "more"), S("give", "CopperOre", 12, "host") }, World(new Dictionary<string, int> { ["CopperOre"] = 4 }));
        Program.Check(g.DirectByItem["CopperOre"] == 2 && !gm.Short, "count_is: a total gather 10 with 4 had adds 6 (give 12 short 2), a more gather adds 10 (enough)");
        var helmHad = AIPlanMaterials.Walk(new List<PlanStep> { S("craft", "CopperHelm", 1, Anvil, countIs: "total") }, World(new Dictionary<string, int> { ["CopperHelm"] = 1, ["CopperBar"] = 0 }, Suit()));
        var helmMore = AIPlanMaterials.Walk(new List<PlanStep> { S("craft", "CopperHelm", 1, Anvil, countIs: "more") }, World(new Dictionary<string, int> { ["CopperHelm"] = 2, ["CopperBar"] = 0 }, Suit()));
        Program.Check(!helmHad.Short && helmMore.Short && AIPlanMaterials.ShortText(helmMore).Contains("이 단계에서 더 만들 수 1 — 가방에 이미 2"), "count_is: a total craft already had uses nothing; a more step says what this step makes beyond the bag: " + AIPlanMaterials.ShortText(helmMore));
        // ---- material vs completion total (S8a · S8b): the station's chests are material, never the total; worn gear / the cursor are not the total
        w = World(new Dictionary<string, int> { ["CopperBar"] = 2 }, Suit()); w.NearStation[Anvil + "|CopperBar"] = 3;
        Program.Check(!AIPlanMaterials.Walk(new List<PlanStep> { S("craft", "CopperSword", 1, Anvil) }, w).Short, "material: the bag 2 + the anvil's chests 3 make the sword (Have.Material's range)");
        w = World(new Dictionary<string, int>()); w.BagMaterial["CopperHelm"] = 1; w.BagTotal["CopperHelm"] = 0;   // the helm is worn (or on the cursor): not the total
        var worn = AIPlanMaterials.Walk(new List<PlanStep> { S("gather", "CopperHelm", 1, countIs: "total"), S("give", "CopperHelm", 2, "host") }, w);
        Program.Check(!worn.Short, "completion total: a worn / cursor one is not counted as had (the gather adds 1), the bag buffer still has it to give (검수 M2)");
        // ---- the station's share, smelt put / take, take, recover_grave, store
        w = World(new Dictionary<string, int> { ["CopperOre"] = 27, ["CopperBar"] = 10 }, Suit());
        var r15 = new List<PlanStep> { S("smelt", "CopperBar", 27, Furnace, "put"), S("smelt", "CopperBar", 0, Furnace, "take"), S("craft", "CopperHelm", 1, Anvil), S("craft", "CopperBreastArmor", 1, Anvil), S("craft", "CopperPantsArmor", 1, Anvil), S("craft", "CopperSword", 1, Anvil) };
        Program.Check(!AIPlanMaterials.Walk(r15, w).Short, "smelt: put 27 → take all → 37 bars for the 26 of the set (the station's share goes to the bag by the take only)");
        w = World(new Dictionary<string, int> { ["CopperOre"] = 0, ["CopperBar"] = 10 }, Suit()); w.StationShare[Furnace + "|CopperBar"] = 20;
        var after = AIPlanMaterials.Walk(new List<PlanStep> { S("smelt", "CopperBar", 0, Furnace, "take"), S("craft", "CopperHelm", 1, Anvil), S("craft", "CopperBreastArmor", 1, Anvil), S("craft", "CopperPantsArmor", 1, Anvil), S("craft", "CopperSword", 1, Anvil) }, w);
        Program.Check(!after.Short, "the station's share (out + still in the input) is counted: no false 'ore 0, smelting 0' after a put (검수 2 F4)");
        // 2단계 다 못 함, 뒤 단계 충분 (개정 4)
        w = World(new Dictionary<string, int> { ["CopperOre"] = 20, ["CopperBar"] = 10 }, Suit());
        walk = AIPlanMaterials.Walk(r15, w); text = AIPlanMaterials.ShortText(walk);
        Program.Check(walk.DirectByItem["CopperOre"] == 7 && walk.Chained.Count == 0 && walk.NotAllButEnough.Contains(0) && text.Contains("1단계는 다 못 함, 뒤 단계 재료는 충분"),
            "a step short with its later steps fine: ore 20 for put 27 — 'step 1 cannot all, the later steps have enough' (the count is not changed): " + text);
        w = World(new Dictionary<string, int>()); w.Grave = where => new Dictionary<string, int> { ["CopperBar"] = 5 };
        Program.Check(!AIPlanMaterials.Walk(new List<PlanStep> { S("recover_grave", null, 0, "grave:3,4"), S("give", "CopperBar", 5, "host") }, w).Short, "recover_grave adds the grave's lost list (DownLoss.Items)");
        w = World(new Dictionary<string, int> { ["Wood"] = 30 });
        Program.Check(AIPlanMaterials.Walk(new List<PlanStep> { S("store", "Wood", 0), S("give", "Wood", 1, "host") }, w).Short && !AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("store", "Wood", 0, null, 5), S("give", "Wood", 5, "host") }, w).Short,
            "store: no count = all of it; keep = down to that many");
        w = World(new Dictionary<string, int>()); w.Chests.Add(new PlanChest { Key = "5,5", X = 5, Y = 5, Items = { ["Wood"] = 3 } });
        Program.Check(AIPlanMaterials.Walk(new List<PlanStep> { S("take", "Wood", 4, "chest:5,5") }, w).DirectByItem["Wood"] == 1, "take: what the chest holds moves; the rest is short");
        // ---- P2 (5-2)
        w = World(new Dictionary<string, int> { ["CopperBar"] = 2, ["CopperOre"] = 9 }, Suit());
        var f = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "CopperSword", 1, Anvil) }, w);
        Program.Check(f.Inserted && string.Join(" → ", f.Steps.Select(x => x.Text)).StartsWith("smelt CopperBar 3 station:Furnace@0,-2 mode=put → smelt CopperBar 3 station:Furnace@0,-2 mode=take → craft CopperSword") && !f.After.Short
            && AIPlanMaterials.InsertText(f).Contains("굽는 데 약 21초") && f.Steps.Last().CountIs == null,
            "P2: ore at hand and a known furnace → smelt put + take before the craft (the inserted steps' CountIs null): " + AIPlanMaterials.InsertText(f));
        w = World(new Dictionary<string, int> { ["CopperBar"] = 2 }, Suit()); w.StationShare[Furnace + "|CopperBar"] = 5; w.StationLeft[Furnace + "|CopperBar"] = 14f;
        f = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "CopperSword", 1, Anvil) }, w);
        Program.Check(f.Inserted && f.Steps[0].Text == "smelt CopperBar 3 station:Furnace@0,-2 mode=take" && f.Steps.Count == 2 && AIPlanMaterials.InsertText(f).Contains("시설 안 5개, 약 14초 뒤 다 나옴"),
            "P2: the result already in the station → smelt take only (with when it is all out): " + AIPlanMaterials.InsertText(f));
        w = World(new Dictionary<string, int>(), Suit(), smelt: false); w.Chests.Add(new PlanChest { Key = "1,1", X = 1, Y = 1, Items = { ["CopperHelm"] = 1 } });
        f = AIPlanMaterials.Fill(new List<PlanStep> { S("give", "CopperHelm", 1, "host") }, w);
        Program.Check(f.Inserted && f.Steps[0].Text == "take CopperHelm 1 chest:1,1" && !f.After.Short, "P2: give with the bag short and a known chest (a station-side one too) holding it → take first ('상자에 넣어 둔 투구 줘')");
        w = World(new Dictionary<string, int> { ["CopperBar"] = 2 }, Suit(), smelt: false); w.Chests.Add(new PlanChest { Key = "2,0", X = 2, Y = 0, Items = { ["CopperBar"] = 9 } });
        Program.Check(!AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "CopperSword", 1, Anvil) }, w).Inserted, "P2: a chest within the anvil's 10 tiles is the button's own (no take for a craft from it)");
        w.Chests[0].X = 30;
        Program.Check(AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "CopperSword", 1, Anvil) }, w).Steps[0].Text == "take CopperBar 3 chest:2,0", "P2: a chest out of the anvil's range → take before the craft");
        w = World(new Dictionary<string, int> { ["CopperBar"] = 2, ["CopperOre"] = 1 }, Suit());
        f = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "CopperSword", 1, Anvil) }, w);
        Program.Check(f.Inserted && f.Steps[0].Count == 1 && f.After.DirectByItem["CopperBar"] == 2 && f.ShortRaw.Contains("CopperOre"), "P2 in part: ore 1 for a shortage of 3 → put / take 1, still 2 short (said), CopperOre is the raw the idle work looks for");
        // ---- 5-4 repeat words (지킬 것 16)
        var rep = new BlockRepeat(); string key = BlockRepeat.KeyOf("craft", "CopperSword", Anvil, "CopperBar");
        int n1 = rep.Note(key, 0f), n2 = rep.Note(key, 600f), n3 = rep.Note(key, 600f + BlockRepeat.WindowSeconds + 601f);
        Program.Check(n1 == 1 && n2 == 2 && n3 == 1 && BlockRepeat.Phrase(1) == null && BlockRepeat.Phrase(2) == "직전 계획과 같은 단계·같은 부족으로 2번째 막힘", "repeat: the 2nd block of the same step and shortage within 30 min is said; outside the window it counts from 1");
        // ---- the queue (5-2): InsertBefore marks by=code and keeps the running step
        var q = new AIPlanQueue(); var a = S("craft", "CopperSword", 1, Anvil); var b = S("give", "CopperSword", 1, "host");
        q.Set("llm:x#1", new List<PlanStep> { a, b }); var p1 = S("smelt", "CopperBar", 3, Furnace, "put"); var p2 = S("smelt", "CopperBar", 3, Furnace, "take");
        q.InsertBefore(0, new List<PlanStep> { p1, p2 });
        bool cur = ReferenceEquals(q.Current, p1) && q.Count == 4 && q.ByCode.Contains(p1) && q.ByCode.Contains(p2) && !q.ByCode.Contains(a);
        q.Advance(); q.Advance(); var p3 = S("take", "CopperBar", 1, "chest:9,9"); q.InsertBefore(q.Index + 1, new List<PlanStep> { p3 });
        Program.Check(cur && ReferenceEquals(q.Current, a) && q.IndexOf(p3) == 3, "queue: InsertBefore at the running step makes the first put-in step current; later ones leave the running step alone");

        // ---- the short mark (지킬 것 7) and the Apply order (지킬 것 1~6), C5 (지킬 것 9)
        string inv = Src("AIInventory.cs"), places = Src("AIPlaces.cs"), smelt = Src("AISmelt.cs"), pl = Src("AIPlanner.cs"), pm = Src("AIPlanner.Materials.cs"), cs = Src("AIBrain.CraftScript.cs");
        Program.Check(inv.Contains("if (none) { if (recipientErr == null && slot < 0) AIStepShort.Mark(); return \"지정 물품/출발 슬롯이 가방에 없음\"; }") && !inv.Contains("GoalKind.Equip) AIStepShort") && inv.Split(new[] { "AIStepShort.Mark()" }, StringSplitOptions.None).Length == 2,
            "short mark: give / drop with the bag lacking it — a give with a valid trackable recipient, never a named slot; equip / hold never (sentences unchanged)");
        int pShort = places.IndexOf("string shortWhy = null;"), pResolve = places.IndexOf("string err = Resolve(server, player, r, out var t, true);", pShort), pMark = places.IndexOf("if (shortWhy != null) { AIStepShort.Mark(); return shortWhy; }");
        int sShort = smelt.IndexOf("string shortWhy = AIStockJudge.Short(r.PerOutput, bag, chests)"), sBlock = smelt.IndexOf("string block = AISmeltRules.PutBlock(k.view, r, use);", sShort), sMark = smelt.IndexOf("if (shortWhy != null) { AIStepShort.Mark(); return AIStepRefusal.ItemWords(shortWhy, r.Input, k.id.ToString()); }");
        Program.Check(pShort > 0 && pResolve > pShort && pMark > pResolve && sShort > 0 && sBlock > sShort && sMark > sBlock && places.Split(new[] { "return shortWhy;" }, StringSplitOptions.None).Length == 2 && smelt.Split(new[] { "return AIStepRefusal.ItemWords(shortWhy, r.Input, k.id.ToString());" }, StringSplitOptions.None).Length == 2,
            "short mark (G2): place's spot and shape, smelt put's input slot are checked before the mark (no earlier return of the short words)");
        int set = pl.IndexOf("        S.Plan.Set(src, steps);"), carry = pl.IndexOf("foreach (var o in carry) o.Source = src;"), fill = pl.IndexOf("{ ReceiveFill(server, player, first, out p2Event, out p1Event);"),
            re = pl.IndexOf("recheck = CheckGoal(server, player, c0, c0.Count);"), ev1 = pl.IndexOf("if (p2Event != null) AddEventRecord(p2Event, force: true);"), drop = pl.IndexOf("if (drop != null) DropNote(drop, cut, src);"), wait = pl.IndexOf("SmeltWaitNote(server, player, S.Plan.Steps());"), branch = pl.IndexOf("ReceiveFailed(server, player, now, recheck);");
        Program.Check(set < carry && carry < fill && fill < re && re < ev1 && ev1 < drop && drop < wait && wait < branch && pl.Contains("if (errs[0] != null && AIStepShort.Marked) { firstShort = errs[0]; errs[0] = null; }"),
            "Apply (지킬 것 1): CheckReason (a short first step not cut) → … → Set → carry → P1 · P2 → step 1 again (Plan.Current) → events → branch");
        Program.Check(pm.Contains("AIGoals.ClearGoal(new GoalEnd(\"새 계획을 받았으나 1단계를 시작할 수 없어 하던 목표를 끝냄\", \"cancelled\") { By = EndBy.Upper, ByAnswer = true });") && pm.Contains("AIBrain.CancelPendingChoices(\"received plan: step 1 cannot start\");") && pm.Contains("StepCannotStart(server, player, now, S.Plan.Current, bad, true);")
            && Src("AIPlanner.StepResult.cs").Contains("if (queue) { if (_pendingTrigger == null || PlanInbox.Priority(trigger) > PlanInbox.Priority(_pendingTrigger)) { _pendingTrigger = trigger; _retryAt = now; } break; }")
            && pl.Contains("\"받음, 1단계 시작 못 함: \" + recheck"),
            "fail branch (지킬 것 4~6): whatever the error, taken → the goal that ran ends (ClearGoal + CancelPendingChoices + Stop) → 'cannot start' on Plan.Current without Advance → the report queued, one report");
        Program.Check(pm.Contains("if (first != null) S._c5Used.Add(first);") && pm.Contains("if (st == null || !S._c5Used.Add(st)) return false;") && pl.Contains("if (AIStepShort.Marked && C5Fill(server, player, st, bad)) { StartCurrentStep(server, player, now); return; }")
            && cs.Contains("ApplyEmptyTakeRecheckBranch(ref why, emptyPassed, emptyText, w => AIPlanner.BlockedRecheck(server, player, now, w))") && cs.Contains("recheck=inserted area=craft"),
            "C5 (지킬 것 9): once per step by reference over the three places (received · cannot start · blocked); a short (give: recipient in view) step only at place 2");
        Program.Check(cs.Contains("int againN = AIPlanner.BlockedAgain(run.ShortItem, now);") && pm.Contains("PLAN {AIAgent.Cur.Name}: blocked again:"),
            "repeat words (5-4): the blocked step's stop words carry it; nothing is stopped");
        Program.Check(pm.Contains("w.BagMaterial[name] = have.Material; w.BagTotal[name] = have.Total;") && pm.Contains("AIGoalCountSources.Have(server, player, id, default, false)") && pm.Contains("AIChestStock.Near(nearAt.Value, at, AIStockScope.NearKind.Craft)") && pm.Contains("w.NearStation[(where ?? \"\") + \"|\" + x.item] = nearPart != null ? nearPart.Count(x.item) : 0;"),
            "P1's two values come from goalcount's Have (the total without the cursor slot, M2) and the button's chests (the chest stock's near scope: 10 tiles, 20 nearest)");
    }
}
