// unusedfix-8c (2026-11-20, broken-recraft.md 덤 · 사례 D, 실기 c983bb13 mn9 ChatGPT t=1291.4): the mod refused an unused answer for a broken
// WoodPantsArmor (u10) — "남은 단계 equip WoodPantsArmor가 씀 — keep만" — because the plan's step "equip WoodPantsArmor" was matched to that
// piece by the item name alone (AIUnusedGear.PlanUseOf). The step was for the new pair the same plan crafts (got 1/1 at t=1308.9).
// The rule now (AIUnusedGear.PlanUseOf(GearPiece …)): a step naming a slot binds that slot's piece only; an equip / hold step by name binds a
// broken piece only when no usable piece of the item is there and none is made by the plan (a craft step of it); other steps as before.
using System;
using System.Collections.Generic;
using System.Linq;

public static class UnusedFix8cTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "UF8C " + what);
    static GearPiece Pants(int slot, int amount) => new GearPiece { Item = "WoodPantsArmor", Kind = "PantsArmor", Value = 4, ValueWord = "방어", At = GearAt.Bag, Owner = "ChatGPT", Slot = slot, Amount = amount, Max = 100 };

    public static void Run()
    {
        // the live plan (#17, mn9 ChatGPT): craft new pants, then wear them
        var left = new List<PlanStep> { new PlanStep("craft", "WoodPantsArmor", 1, null), new PlanStep("equip", "WoodPantsArmor", 1, null) };
        var broken = Pants(12, 0);
        string u = AIUnusedGear.PlanUseOf(broken, left, null, false).Text;
        Check(u == "", $"D the broken pants (slot 12) are not the plan's: its equip is for the pair the plan crafts — unused may be answered (live: refused, '남은 단계 equip WoodPantsArmor') — got '{u}'");
        // a usable pair already in the bag: the equip by name is for that one
        var noCraft = new List<PlanStep> { new PlanStep("equip", "WoodPantsArmor", 1, null) };
        Check(AIUnusedGear.PlanUseOf(broken, noCraft, null, true).Text == "", "a usable pair of the item there: an equip by name is not the broken one's");
        // no usable pair and none made: the equip by name can only mean the broken one (as before, keep only)
        Check(AIUnusedGear.PlanUseOf(broken, noCraft, null, false).Text == "남은 단계 equip WoodPantsArmor", "no usable pair and no craft of it: the equip by name binds the broken one, as before");
        // a step naming the piece's slot binds it; another slot does not
        var bySlot = new List<PlanStep> { new PlanStep("craft", "WoodPantsArmor", 1, null), new PlanStep("equip", "WoodPantsArmor", 1, null, slot: 12) };
        var other = new List<PlanStep> { new PlanStep("equip", "WoodPantsArmor", 1, null, slot: 9) };
        Check(AIUnusedGear.PlanUseOf(broken, bySlot, null, true).Text == "남은 단계 equip WoodPantsArmor" && AIUnusedGear.PlanUseOf(broken, other, null, false).Text == "",
            "a step naming the slot binds that piece (even with a craft or a usable pair); a step naming another slot does not");
        // a usable piece: as before (the name binds it)
        Check(AIUnusedGear.PlanUseOf(Pants(12, 80), left, null, true).Text == "남은 단계 equip WoodPantsArmor", "a usable piece: an equip by name binds it, as before");
        // give / store / place by name: as before (the rule is the equip / hold steps')
        var give = new List<PlanStep> { new PlanStep("craft", "WoodPantsArmor", 1, null), new PlanStep("give", "WoodPantsArmor", 1, "member:Grok") };
        Check(AIUnusedGear.PlanUseOf(broken, give, null, true).Text == "남은 단계 give WoodPantsArmor", "a give by name: as before");
        // this plan's take (code-review-8c 하-1): the record is by name — it binds a usable piece (what the take brought), never the broken one
        var takenRec = new Dictionary<string, int> { ["WoodPantsArmor"] = 1 };
        Check(AIUnusedGear.PlanUseOf(broken, null, takenRec, true).Text == "" && AIUnusedGear.PlanUseOf(Pants(13, 90), null, takenRec, true).Text == "이번 계획 take가 꺼낸 WoodPantsArmor",
            "하-1 this plan's take record: the usable (taken) pair bound, the broken one not");
        // take → equip, before the take: the take from a chest brings a usable pair — the broken one is not the equip's
        var takeThenEquip = new List<PlanStep> { new PlanStep("take", "WoodPantsArmor", 1, "chest:-79,35"), new PlanStep("equip", "WoodPantsArmor", 1, null) };
        Check(AIUnusedGear.PlanUseOf(broken, takeThenEquip, null, false).Text == "", "하-1 take → equip before the take: the plan brings a usable pair, the broken one is not bound");
        // the wiring: the game side gives the piece and whether another usable one of the item is mine
        string us = BagTidyTests.Src("AIShare.Unused.cs");
        Check(us.Contains("p.PlanUse = AIUnusedGear.PlanUseOf(p, left, taken, pieces.Exists(q => q != p && q.Owner == name && q.At != GearAt.Chest && q.Item == p.Item && q.Usable));"),
            "wiring: AIShare.Unused gives the piece and whether another usable piece of the item is mine (bag or worn)");
    }
}

// unusedfix-8c (sim-repair.md V1 · V2, 사용자 결정 '수리대는 늘 있다고 보고, 가방에 들고 다니는 경우도'): the repair facts of a broken piece in the
// tidy_ask gear lines, the gear_broken alert and me.gear (AIRepairFacts, AIGearWear, AIUnusedGear), brief.md's gear_broken sentence. The words
// are written out here.
public static class UnusedFix8cRepairTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "UF8C-R " + what);
    static RepairCtx Known(int bag, int shared = 0, int graves = 0) => new RepairCtx { ScrapBag = bag, ScrapShared = shared, ScrapGraves = graves, StationKey = AIRepairFacts.StationKey(-80, 33) };
    static RepairCtx InBag(int bag) => new RepairCtx { ScrapBag = bag, StationInBag = true };
    static RepairCtx None(int bag, int shared, int wood, int bar) => new RepairCtx { ScrapBag = bag, ScrapShared = shared, Build = { ("Wood", 5, wood, 0), ("CopperBar", 5, bar, 0) } };

    public static void Run()
    {
        // the words
        Check(AIRepairFacts.Words(1, Known(6)) == "수리: 폐품 조각 1(가방 6·상자 몫 0) · 수리대 station:SalvageAndRepairStation@-80,33 앎", "station known, scrap enough: " + AIRepairFacts.Words(1, Known(6)));
        Check(AIRepairFacts.Words(11, Known(3, 10)) == "수리: 폐품 조각 11(가방 3·상자 몫 10) · 수리대 station:SalvageAndRepairStation@-80,33 앎", "station known, scrap short: the two numbers, no judging word");
        Check(AIRepairFacts.Words(1, InBag(6)) == "수리: 폐품 조각 1(가방 6·상자 몫 0) · 수리대 가방에 있음(놓고 수리)", "station in the bag: place it and repair");
        Check(AIRepairFacts.Words(1, None(6, 0, 34, 0)) == "수리: 폐품 조각 1(가방 6·상자 몫 0) · 수리대 짓기 Wood 5(가방 34·상자 몫 0)·CopperBar 5(가방 0·상자 몫 0)", "no station known or carried: short facts, the station's recipe with what it has");
        var both = Known(6); both.StationInBag = true;
        Check(AIRepairFacts.Words(1, both) == AIRepairFacts.Words(1, Known(6)), "a standing station known and one in the bag: the standing one");
        Check(AIRepairFacts.Words(-1, Known(6)) == "" && AIRepairFacts.Words(1, null) == "", "no repair cost known (or no context): no facts");
        Check(AIRepairFacts.Bracket("수리하면 효과 돌아옴", "수리: x") == "(수리하면 효과 돌아옴; 수리: x)" && AIRepairFacts.Bracket("", "수리: x") == "(수리: x)" && AIRepairFacts.Bracket("n", "") == "(n)" && AIRepairFacts.Bracket("", "") == "",
            "a note, then the repair facts after '; '");
        // the graph's repair cost and the station recipe (AIGearKgData)
        Check(AIGearWords.Repair("WoodSword") == 1 && AIGearWords.Repair("WoodPantsArmor") == 1 && AIGearWords.Repair("IronHelm") == 11 && AIGearWords.Repair("ShamanBossCrystalShard") == -1,
            "the repair ScrapPart from the knowledge graph (repairScrapPartsFull): WoodSword 1, WoodPantsArmor 1, IronHelm 11; none for an item without durability");
        Check(AIGearWords.StationRecipe.Count == 2 && AIGearWords.StationRecipe[0] == ("Wood", 5) && AIGearWords.StationRecipe[1] == ("CopperBar", 5), "the repair station's recipe from the graph: Wood 5, CopperBar 5");

        // tidy_ask gear line: two independent report inputs — known station (sword) and build station (broken bag armor)
        var fSword = new GearFacts { Me = "ChatGPT", Members = { "ChatGPT" } };
        var sword = new GearPiece { Item = "WoodSword", Kind = "MeleeWeapon", Value = 33, ValueWord = "피해", At = GearAt.Bag, Owner = "ChatGPT", Slot = 4, Amount = 0, Max = 88 };
        fSword.Pieces.Add(sword);
        var rsKnown = new RepairStationSnapshot { HasKnown = true, KnownX = -80, KnownY = 33, ScrapBag = 6 };
        string swordLines = string.Join("\n", UnusedTests.RenderUnusedLines(fSword, p => true, rsKnown, new Dictionary<string, int>(StringComparer.Ordinal) { [sword.Key] = 1 }).Lines);
        Check(swordLines.Contains("u1 WoodSword 피해 +33 부서짐(수리: 폐품 조각 1(가방 6·상자 몫 0) · 수리대 station:SalvageAndRepairStation@-80,33 앎) [내 가방 칸 4]"), "tidy_ask: a broken piece with no other note: '부서짐(수리: …)': " + swordLines);

        var fPants = new GearFacts { Me = "ChatGPT", Members = { "ChatGPT" } };
        var pants = new GearPiece { Item = "WoodPantsArmor", Kind = "PantsArmor", Value = 4, ValueWord = "방어", At = GearAt.Bag, Owner = "ChatGPT", Slot = 12, Amount = 0, Max = 100, Effects = { "최대 체력 +6" } };
        fPants.Pieces.Add(pants);
        var rsNone = new RepairStationSnapshot
        {
            ScrapBag = 2, ScrapShared = 9,
            BuildRecipe = new List<BuildMatFact>
            {
                new BuildMatFact { ItemId = "Wood", Need = 5, Bag = 38, Shared = 0 },
                new BuildMatFact { ItemId = "CopperBar", Need = 5, Bag = 2, Shared = 0 },
            }
        };
        string pantsLines = string.Join("\n", UnusedTests.RenderUnusedLines(fPants, p => true, rsNone, new Dictionary<string, int>(StringComparer.Ordinal) { [pants.Key] = 1 }).Lines);
        Check(pantsLines.Contains("WoodPantsArmor 방어 +4 부서짐(수리하면 효과 돌아옴; 수리: 폐품 조각 1(가방 2·상자 몫 9) · 수리대 짓기 Wood 5(가방 38·상자 몫 0)·CopperBar 5(가방 2·상자 몫 0)) {최대 체력 +6} [내 가방 칸 12]"),
            "tidy_ask: broken armor in the bag, the existing note then '; ' and the repair facts: " + pantsLines);

        // gear_broken alert and me.gear
        var g = new GearItem(4, "WoodSword", 0, GearRole.Melee, 0, 88, true) { Repair = AIRepairFacts.Words(1, InBag(6)) };
        var items = new List<GearItem> { g };
        string alert = AIGearWear.AlertText(g, true, items);
        Check(alert == "근접 무기 WoodSword[슬롯 4, 손] 0% 부서짐 — 효과 없음(내구도 0/최대 88) — 수리: 폐품 조각 1(가방 6·상자 몫 0) · 수리대 가방에 있음(놓고 수리); 가방에 쓸 만한 같은 종류 없음", "gear_broken alert: " + alert);
        string me = AIGearWear.RoleSummary(GearRole.Melee, items);
        Check(me.Contains("WoodSword[슬롯 4, 손] 부서짐(내구도 0/최대 88; 수리: 폐품 조각 1(가방 6·상자 몫 0) · 수리대 가방에 있음(놓고 수리))"), "me.gear: '(내구도 0/최대 N; 수리: …)': " + me);
        var plain = new GearItem(4, "WoodSword", 0, GearRole.Melee, 0, 88, true);
        Check(AIGearWear.AlertText(plain, true, new List<GearItem> { plain }) == "근접 무기 WoodSword[슬롯 4, 손] 0% 부서짐 — 효과 없음(내구도 0/최대 88); 가방에 쓸 만한 같은 종류 없음"
            && AIGearWear.RoleSummary(GearRole.Melee, new List<GearItem> { plain }).Contains("WoodSword[슬롯 4, 손] 부서짐(내구도 0/최대 88)"), "no repair facts: the alert and me.gear as before, byte for byte");
        var worn = new GearItem(4, "WoodSword", 0, GearRole.Melee, 10, 88, true) { Repair = "수리: x" };
        Check(!AIGearWear.AlertText(worn, false, new List<GearItem> { worn }).Contains("수리:"), "a worn (not broken) piece: no repair facts in the gear_worn alert");

        // V2: brief.md's gear_broken sentence
        string brief = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Check(brief.Contains("gear_broken이면 수리(maintain repair: 분해 및 수리 작업대에서 폐품 조각으로)할지, 대체 장비를 마련할지(craft) 정한다") && !brief.Contains("gear_broken이면 바로 대체 장비를 마련할지 정한다"), "V2 brief.md: gear_broken — repair or a replacement (sim-repair V2)");
        // the wiring (game files, read as text)
        string gs = BagTidyTests.Src("AIGearState.cs"), su = BagTidyTests.Src("AIShare.Unused.cs"), mt = BagTidyTests.Src("AIMaintenance.cs"), mf = BagTidyTests.Src("AIMaintenance.Facts.cs"), rg = BagTidyTests.Src("Core/AIReportGear.cs"), pr = BagTidyTests.Src("Core/AIReportFourZone.cs"), pl = BagTidyTests.Src("AIPlanner.cs");
        Check(!gs.Contains("Repair") && pr.Contains("AIReportGear.MeField(input.Me, input.Vitals, input.Gear, esc)") && rg.Contains("GearSummary(gear)")
            && !pl.Contains("AIMaintenance.WithRepair(") && pl.Contains("S.Gear.TryTakeEvents(AIBrain.InCombatNow, items, out string trigger, out var evItems)")
            && !su.Contains("AIMaintenance.RepairWords(") && mf.Contains("RepairCostOf(server, player, item, slot, p.Max, liveStation, stTile, out _)"),
            "중-3 wiring: AIGearState.Read fills nothing; report render reads one RepairStationSnapshot in Gather/GearFactsGather; TickGear stores events only");
        var plainList = new List<GearItem> { new GearItem(4, "WoodSword", 0, GearRole.Melee, 0, 88, true) };
        Check(AIGearWear.TroubleSummary(plainList) == "쓸 수 있는 근접 무기 없음 — 가진 1개이 부서짐; 공격은 맨손 수준: WoodSword[슬롯 4, 손] 부서짐(내구도 0/최대 88) · 무기 피해 모름",
            "중-3 the action model's 장비 상태 from a plain read: as before, no repair facts");
        var watch = new GearWatch(); var seen = new GearItem(4, "WoodSword", 0, GearRole.Melee, 5, 88, true);
        watch.Observe(new List<GearItem> { seen }); var nowBroken = new GearItem(4, "WoodSword", 0, GearRole.Melee, 0, 88, true);
        watch.Observe(new List<GearItem> { nowBroken });
        var called = new List<GearItem> { new GearItem(4, "WoodSword", 0, GearRole.Melee, 0, 88, true) { Repair = "수리: 폐품 조각 1(가방 6·상자 몫 0) · 수리대 가방에 있음(놓고 수리)" } };
        Check(watch.TryTake(false, called, out string trig, out string txt) && trig == "gear_broken" && txt.Contains("— 수리: 폐품 조각 1(가방 6·상자 몫 0) · 수리대 가방에 있음(놓고 수리);"),
            "중-3 · 하-3 the gear_broken call says the facts filled at the call (the list read then), not those of when it broke: " + txt);
        Check(mf.Contains("var h = ScrapHad(world, player);") && mf.Contains("rs.ScrapBag = h.Bag;")
            && AIRepairFacts.Words(1, Known(0, 10, 3)) == "수리: 폐품 조각 1(가방 0·상자 몫 10·무덤 3) · 수리대 station:SalvageAndRepairStation@-80,33 앎" && AIRepairFacts.Words(1, Known(2)) == "수리: 폐품 조각 1(가방 2·상자 몫 0) · 수리대 station:SalvageAndRepairStation@-80,33 앎",
            "중-1 the bag apart (what maintain repair spends), the shared chests and the graves after it when there are some");
        // 중-2: the cost as maintain_options counts it — one count (RepairCostOf) for both; an upgraded piece costs its level's
        int fullLv1 = AIGearCompare.RepairScrap(AIGearCompare.FullRepair(1, 0.5f), 0, 88), fullLv5 = AIGearCompare.RepairScrap(AIGearCompare.FullRepair(5, 0.5f), 0, 88);
        Check(fullLv1 == 1 && fullLv5 == 5 && AIRepairFacts.PickCost(fullLv5, AIGearWords.Repair("WoodSword")) == 5 && AIRepairFacts.PickCost(-1, AIGearWords.Repair("WoodSword")) == 1,
            $"중-2 an upgraded WoodSword (Lv5, repairCostMultiplier 0.5): the formula at its level {fullLv5}, not the graph's base {AIGearWords.Repair("WoodSword")}; the graph's base only when the piece is not read");
        Check(mf.Contains("int rc = RepairCostOf(world, player, item, g.Slot, g.Max, station, stTile, out bool byGame);") && mf.Contains("cost = RepairCostOf(server, player, raw, g.Slot, g.Max, liveStation, stTile, out _);")
            && mt.Contains("ReadCosts(world, player, station, \"repair\", item, req, out _)") && mt.Contains("AIGearCompare.FullRepair(em.GetComponentData<LevelCD>(varied).level, em.GetComponentData<DurabilityCD>(varied).repairCostMultiplier)"),
            "중-2 wiring: maintain_options and report repair facts count with one RepairCostOf — the game's cost at the known station, else the formula at the piece's variation level");
        // 사용자 결정 나 (2026-11-20): a repair short of ScrapPart in the bag takes the shortfall from the shared chests it may use, then repairs
        var chests = new List<AIRepairFacts.ScrapChest> {
            new AIRepairFacts.ScrapChest { Key = "chest:-70,30", X = -70, Y = 30, Seen = 20, May = 20 },   // far from the station
            new AIRepairFacts.ScrapChest { Key = "chest:-79,33", X = -79, Y = 33, Seen = 10, May = 10 },   // beside the station
            new AIRepairFacts.ScrapChest { Key = "chest:-81,34", X = -81, Y = 34, Seen = 6, May = 0 } };   // another member's share / reserved: may 0
        var pe = AIRepairFacts.PlanScrap(chests, 4, -80, 33, -75, 30);
        Check(pe.TakeKey == "chest:-79,33" && pe.Take == 4 && pe.Still == 0 && pe.Total == 30, $"나 bag short 4, a chest has enough: take 4 from the chest nearest the station (chest:-79,33), then the repair ({pe.TakeKey} {pe.Take}, total {pe.Total})");
        var ps = AIRepairFacts.PlanScrap(new List<AIRepairFacts.ScrapChest> { chests[1] }, 15, -80, 33, -75, 30);
        Check(ps.Take == 10 && ps.Still == 5 && AIRepairFacts.StillShortWords(15, ps.Total) == "공용 상자에서 꺼낼 수 있는 폐품 조각 10개, 그 뒤에도 5개 모자람", "나 the chests short too: what they give, what stays short — the stop says it: " + AIRepairFacts.StillShortWords(15, ps.Total));
        var pn = AIRepairFacts.PlanScrap(new List<AIRepairFacts.ScrapChest> { chests[2] }, 3, -80, 33, -75, 30);
        Check(pn.TakeKey == "" && pn.Take == 0 && pn.Still == 3 && pn.Total == 0, "나 a chest it may not take from (another member's share, reserved — ShareTakeCap 0): not taken");
        Check(AIRepairFacts.PlanScrap(chests, 0, 0, 0, 0, 0).Take == 0, "나 not short: no take");
        Check(mt.Contains("var fetch = ScrapFetch(world, player, observation, currentKey, request, tile, out string words);") && mt.Contains("if (why != null && chosen.Mode == \"repair\")")
            && mt.Contains("int may = AIInventory.ShareTakeCap(m.tile, ObjectID.ScrapPart, seen, seen);") && mt.Contains("AIInventoryMenu.IdleTakeRow(world, player, observation, ObjectID.ScrapPart, take, c.Key, currentKey);")
            && mt.Contains("if (words != \"\") why += \"; \" + words;") && mt.Contains("AIReportGear.ShortageHint(chosen.Mode, scrapShort)"),
            "나 wiring: repair only (upgrade as before); the known chests seen holding ScrapPart, what ShareTakeCap lets it take, the chest take errand with no goal; still short: the stop with ShortageHint");
        // 재검수 하-a1 · 하-a2 · 하-a3
        Check(pe.Order.Count == 2 && pe.Order[0].Key == "chest:-79,33" && pe.Order[1].Key == "chest:-70,30" && pn.Order.Count == 0, "하-a2 the chests it may take from, in order (beside the station first; a chest it may not take from out) — the next one is tried when no row is made for the first");
        // the shortage line's fetch words: the head alone (no trailing " — "), its count the row's own (what IdleTakeRow lets it take)
        Check(AIRepairFacts.FetchWords(4, "chest:-79,33", 4) == "수리에 쓸 폐품 조각 4개를 공용 상자 chest:-79,33에서 꺼냄(가방에 4개 더 필요)"
            && AIRepairFacts.FetchWords(3, "chest:-79,33", 4) == "수리에 쓸 폐품 조각 3개를 공용 상자 chest:-79,33에서 꺼냄(가방에 4개 더 필요)"
            && !mt.Contains("WithoutIdleHead") && !mt.Contains("fetch.desc") && !BagTidyTests.Src("AIInventoryMenu.cs").Contains("customHead")
            && mt.Contains("words = AIRepairFacts.FetchWords(row.itemCount, c.Key, shortBy);")
            && mt.Contains("{why} — {words}\", null); return fetch; }") && mt.Contains("{missWhy} — {words}\", null);"),
            "하-a1 the repair take row's shortage words are made after the row (its own count, no idle sort head, no trailing dash) and both callers say them");
        Check(AIRepairFacts.StillShortWords(4, 0) == "공용 상자에서 꺼낼 수 있는 폐품 조각 0개, 그 뒤에도 4개 모자람" && mt.Contains("foreach (var c in plan.Order)") && mt.Contains("words = AIRepairFacts.StillShortWords(firstShortBy, 0);"),
            "하-a2 no chest could be used: what stays short is all of it (not 'N개, 그 뒤에도 0개')");
        Check(AIRepairFacts.KeepFor(true, "repair", true, 4) == 4 && AIRepairFacts.KeepFor(true, "upgrade", true, 4) == 0 && AIRepairFacts.KeepFor(false, "repair", true, 4) == 0 && AIRepairFacts.KeepFor(true, "repair", false, 4) == 0 && AIRepairFacts.KeepFor(true, "repair", true, -1) == 0,
            "하-a3 tidy keeps the ScrapPart only for the open repair goal it was read under (not upgrade, not another goal, not an old revision)");
        string bp = BagTidyTests.Src("AIBasePlan.Moves.cs");
        Check(bp.Contains("public static int Carried(string member, string item) => CarriedForMove(member, item) + AIMaintenance.RepairKeep(member, item);") && mt.Contains("if (chosen.Mode == \"repair\" && chosen.MatchesGoal)")
            && mt.Contains("var me = AIAgent.Cur; if (me == null || member != me.Name || item != ObjectID.ScrapPart.ToString()) return 0;"),
            "하-a3 wiring: the repair goal's ScrapPart cost noted when it is read; AIBasePlan.Carried (every tidy path's 'not tidied' count) adds it for this member's ScrapPart only");
    }
}
