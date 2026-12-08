// GW — tool / weapon wear in words and the gear_worn / gear_broken calls (Core/AIGearWear, 2026-11-08 장비 상태: "수치로만
// 적지 말고 직관적으로", "내구도 30퍼센트 정도에서 하고 부서졌을때도 하고").
using System;
using System.Collections.Generic;
using System.IO;

public static class GearWearTests
{
    static GearItem Pick(int slot, int amount, int max = 120, bool held = false, string id = "WoodMiningPick") => new GearItem(slot, id, 0, GearRole.Pick, amount, max, held);
    static GearItem Sword(int slot, int amount, int max = 100, bool held = false, string id = "CopperSword") => new GearItem(slot, id, 0, GearRole.Melee, amount, max, held);

    public static void Run()
    {
        // words
        string broken = AIGearWear.StateText(0, 120, GearRole.Pick), worn = AIGearWear.StateText(12, 120, GearRole.Pick), ok = AIGearWear.StateText(70, 120, GearRole.Pick);
        Program.Check(broken == "부서짐(내구도 0/최대 120) — 들고 쳐도 도구 효과 없음(캐기는 맨손 수준)", "GW1. a broken pick says 부서짐, 0 of max, and that hitting with it does nothing: " + broken);
        Program.Check(worn == "닳음(내구도 12/120, 10%) — 곧 부서짐", "GW2. a worn pick says 닳음, amount/max, percent and 곧 부서짐: " + worn);
        Program.Check(ok == "쓸 만함(내구도 70/120, 58%)", "GW3. a usable pick says 쓸 만함 with amount/max and percent: " + ok);
        Program.Check(AIGearWear.StateText(120, 120) == "새것(내구도 120/120)" && AIGearWear.StateText(150, 120).StartsWith("보강됨(내구도 150/최대 120"), "GW4. full and reinforced (above max) have their own words");
        Program.Check(AIGearWear.StateText(1, 0) == null && AIGearWear.StateText(0, 0) == null && AIGearWear.Level(1, 0) == WearLevel.NoDurability,
            "GW5. an item without durability (a lantern's 1, a stack) gets no durability words at all");
        Program.Check(AIGearWear.StateText(0, 100, GearRole.Melee).Contains("무기 효과 없음") && AIGearWear.StateText(0, 50, GearRole.None).Contains("장비 효과 없음"),
            "GW6. a broken weapon says no weapon effect; a broken armour piece no equipment effect");
        // the 30% line
        Program.Check(AIGearWear.Level(36, 120) == WearLevel.Usable && AIGearWear.Level(35, 120) == WearLevel.Worn && AIGearWear.Level(1, 120) == WearLevel.Worn && AIGearWear.Level(30, 100) == WearLevel.Usable && AIGearWear.Level(29, 100) == WearLevel.Worn,
            "GW7. 30% exactly is still usable; under 30% is worn (35/120 = 29.2%)");

        // summary lines
        var twoBroken = new List<GearItem> { Pick(0, 0, held: true), Pick(12, 0) };
        string s = AIGearWear.RoleSummary(GearRole.Pick, twoBroken);
        Program.Check(s.StartsWith("쓸 수 있는 곡괭이 없음 — 2자루 모두 부서짐; 캐기는 맨손 수준: WoodMiningPick[슬롯 0, 손] 부서짐(") && s.Contains("WoodMiningPick[슬롯 12] 부서짐("),
            "GW8. two broken picks: 'no usable pick — both broken; mining is bare-handed', each named with its slot (the live case of 42503a6a): " + s);
        Program.Check(AIGearWear.RoleSummary(GearRole.Melee, twoBroken) == "근접 무기 없음 — 공격은 맨손 수준", "GW9. no melee weapon is said as such");
        string mixed = AIGearWear.RoleSummary(GearRole.Melee, new List<GearItem> { Sword(1, 10, held: true), Sword(14, 90, id: "TinSword") });
        Program.Check(mixed.StartsWith("근접 무기 2개 중 쓸 수 있는 것 2개: CopperSword[슬롯 1, 손] 닳음(") && mixed.Contains("TinSword[슬롯 14] 쓸 만함("), "GW10. a worn and a usable weapon are each said: " + mixed);
        Program.Check(AIGearWear.RoleSummary(GearRole.Pick, new List<GearItem> { Pick(0, 5) }).Contains("모두 닳아 곧 부서짐"), "GW11. only worn picks: 'all worn, soon broken'");
        Program.Check(AIGearWear.TroubleSummary(new List<GearItem> { Pick(0, 100), Sword(1, 80) }) == "" && AIGearWear.TroubleSummary(twoBroken).StartsWith("쓸 수 있는 곡괭이 없음"),
            "GW12. the action model's line is empty when all is well and the same words when worn or broken");

        // the calls: under 30% once, broken once, re-armed by repair
        var w = new GearWatch(); string trig, text;
        w.Observe(new List<GearItem> { Pick(0, 120, held: true) });
        Program.Check(w.PendingCount == 0, "GW13. a good pick: no call");
        w.Observe(new List<GearItem> { Pick(0, 40, held: true) }); w.Observe(new List<GearItem> { Pick(0, 36, held: true) });
        Program.Check(w.PendingCount == 0, "GW14. down to 30% exactly: no call yet");
        w.Observe(new List<GearItem> { Pick(0, 35, held: true) });
        Program.Check(w.TryTake(false, new List<GearItem> { Pick(0, 35, held: true) }, out trig, out text) && trig == "gear_worn" && text.StartsWith("곡괭이 WoodMiningPick[슬롯 0, 손] 29% 닳음 — 곧 부서짐(내구도 35/120)") && text.EndsWith("가방에 쓸 만한 같은 종류 없음"),
            "GW15. first under 30%: one gear_worn naming the item, its %, 닳음 — 곧 부서짐 and no spare: " + text);
        w.Observe(new List<GearItem> { Pick(0, 20, held: true) }); w.Observe(new List<GearItem> { Pick(0, 3, held: true) });
        Program.Check(w.PendingCount == 0, "GW16. further wear of the same pick does not call again");
        w.Observe(new List<GearItem> { Pick(0, 0, held: true) });
        Program.Check(w.TryTake(false, new List<GearItem> { Pick(0, 0, held: true) }, out trig, out text) && trig == "gear_broken" && text.Contains("0% 부서짐 — 효과 없음(내구도 0/최대 120)"), "GW17. reaching 0: one gear_broken: " + text);
        w.Observe(new List<GearItem> { Pick(0, 0, held: true) });
        Program.Check(w.PendingCount == 0, "GW18. still broken: no second call");
        w.Observe(new List<GearItem> { Pick(0, 120, held: true) }); w.Observe(new List<GearItem> { Pick(0, 30, held: true) });
        Program.Check(w.TryTake(false, new List<GearItem> { Pick(0, 30, held: true) }, out trig, out _) && trig == "gear_worn", "GW19. repaired above 30% re-arms: the next fall under 30% calls again");
        // a pick that broke straight from above 30% (one big hit) calls broken only
        var w2 = new GearWatch(); w2.Observe(new List<GearItem> { Pick(0, 50) }); w2.Observe(new List<GearItem> { Pick(0, 0) });
        Program.Check(w2.TryTake(false, new List<GearItem> { Pick(0, 0) }, out trig, out _) && trig == "gear_broken" && w2.PendingCount == 0, "GW20. 50% to 0 at once: one gear_broken, no separate gear_worn");
        // first seen: silent (start, picked up, taken from a chest)
        var w3 = new GearWatch(); w3.Observe(new List<GearItem> { Pick(0, 0), Pick(12, 10) });
        Program.Check(w3.PendingCount == 0, "GW21. items already worn / broken when first seen do not call (the report's gear line says it)");
        w3.Observe(new List<GearItem> { Pick(0, 0), Pick(12, 10), Pick(20, 5, id: "CopperMiningPick") });
        Program.Check(w3.PendingCount == 0, "GW22. a worn pick newly in the bag does not call");
        // moved / swapped items keep their marks
        var w4 = new GearWatch(); w4.Observe(new List<GearItem> { Pick(0, 0), Pick(12, 100) }); w4.Observe(new List<GearItem> { Pick(0, 100), Pick(12, 0) });
        Program.Check(w4.PendingCount == 0, "GW23. swapping a broken and a good pick between slots does not call (marks follow the item)");
        w4.Observe(new List<GearItem> { Pick(3, 100), Pick(12, 0) });
        Program.Check(w4.PendingCount == 0, "GW24. moving the good pick to another slot does not call");
        // 검수 작은 것 1: the worn spare B (35) leaves the bag in the same second the held A wears 36 -> 35
        var w4b = new GearWatch();
        w4b.Observe(new List<GearItem> { Pick(0, 50, held: true), Pick(12, 50) });
        w4b.Observe(new List<GearItem> { Pick(0, 50, held: true), Pick(12, 35) });
        w4b.TryTake(false, new List<GearItem> { Pick(0, 50, held: true), Pick(12, 35) }, out _, out _);
        w4b.Observe(new List<GearItem> { Pick(0, 36, held: true), Pick(12, 35) });
        w4b.Observe(new List<GearItem> { Pick(0, 35, held: true) });
        Program.Check(w4b.TryTake(false, new List<GearItem> { Pick(0, 35, held: true) }, out trig, out text) && trig == "gear_worn" && text.Contains("[슬롯 0, 손]"),
            "GW24b. the held pick wearing onto the amount of a worn same-kind pick that just left still calls gear_worn (same slot, a little lower, is the same pick): " + text);
        var w4c = new GearWatch(); w4c.Observe(new List<GearItem> { Pick(0, 35), Pick(12, 100) }); w4c.Observe(new List<GearItem> { Pick(0, 100), Pick(12, 35) });
        Program.Check(w4c.PendingCount == 0, "GW24c. swapping a worn and a good pick of the same kind still does not call");
        // spare of the same kind
        var w5 = new GearWatch(); var spareItems = new List<GearItem> { Sword(1, 50, held: true), Sword(14, 90, id: "TinSword") };
        w5.Observe(spareItems); spareItems[0] = Sword(1, 20, held: true); w5.Observe(spareItems);
        Program.Check(w5.TryTake(false, spareItems, out trig, out text) && text.StartsWith("근접 무기 CopperSword[슬롯 1, 손] 20% 닳음") && text.Contains("가방에 쓸 수 있는 같은 종류 1개 더(TinSword[슬롯 14] 90%)"),
            "GW25. the call says the spare usable item of the same kind: " + text);
        // in a fight: wait for its end
        var w6 = new GearWatch(); w6.Observe(new List<GearItem> { Sword(1, 60) }); w6.Observe(new List<GearItem> { Sword(1, 0) });
        Program.Check(!w6.TryTake(true, new List<GearItem> { Sword(1, 0) }, out trig, out _) && w6.Deferred && w6.PendingCount == 1, "GW26. broken in a fight: the call waits (deferred)");
        w6.Observe(new List<GearItem> { Sword(1, 0) });
        Program.Check(w6.PendingCount == 1 && w6.TryTake(false, new List<GearItem> { Sword(1, 0) }, out trig, out _) && trig == "gear_broken" && !w6.Deferred, "GW27. after the fight the waiting call goes once");
        // two at once: broken wins the trigger, both are said
        var w7 = new GearWatch(); w7.Observe(new List<GearItem> { Pick(0, 50), Sword(1, 50) }); w7.Observe(new List<GearItem> { Pick(0, 0), Sword(1, 20) });
        Program.Check(w7.TryTake(false, new List<GearItem> { Pick(0, 0), Sword(1, 20) }, out trig, out text) && trig == "gear_broken" && text.Contains("곡괭이 WoodMiningPick") && text.Contains("근접 무기 CopperSword"),
            "GW28. a broken pick and a worn sword together: one gear_broken call saying both");
        // items without durability are not watched
        var w8 = new GearWatch(); w8.Observe(new List<GearItem> { new GearItem(5, "SmallLantern", 0, GearRole.None, 1, 0) }); w8.Observe(new List<GearItem> { new GearItem(5, "SmallLantern", 0, GearRole.None, 0, 0) });
        Program.Check(w8.PendingCount == 0, "GW29. an item without durability never calls");

        // wiring
        string root = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string planner = Repo.Read(Path.Combine(root, "AIPlanner.cs")), report = Repo.Read(Path.Combine(root, "AIPlanReport.cs")), loop = Repo.Read(Path.Combine(root, "AIBrain.Loop.cs"));
        string inv = File.ReadAllText(Path.Combine(root, "AIInventory.cs")), state = File.ReadAllText(Path.Combine(root, "AIGearState.cs"));
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Program.Check(planner.Contains("TickGear(server, player, now);") && planner.Contains("S.Gear.TryTakeEvents(AIBrain.InCombatNow, items, out string trigger, out var evItems)") && planner.Contains("Report(server, player, trigger);"),
            "GW30. wiring: the planner tick watches the gear, holds the call through a fight and reports gear_worn / gear_broken");
        Program.Check(report.Contains("\\\"gear_alert\\\":") && report.Contains("\\\"gear\\\":\\\"{Esc(AIReportGear.GearSummary(f.Gear))}\\\"") && File.ReadAllText(Path.Combine(root, "AIReportGather.cs")).Contains("F.Gear = AIMaintenance.GearFactsGather(server, player, F);") && report.Contains("\\\"hand\\\":\\\"{Esc(AIReportGear.HandText(f.Gear.Hand))}\\\""),
            "GW31. wiring: the report carries gear_alert, me.gear and the hand with its wear");
        Program.Check(loop.Contains("손에 든 것 {AIPlanReport.HandText(server, player, o)}") && loop.Contains("AIGearWear.TroubleSummary(AIGearState.Read(server, player))"),
            "GW32. wiring: the action model's input says the hand's wear and the same gear words when worn or broken");
        string stockCore = File.ReadAllText(Path.Combine(root, "Core", "AIReportStock.cs"));
        Program.Check(inv.Contains("State = AIGearState.SlotFacts(a)") && stockCore.Contains("s.State == null ? \"\" : $\"\\\"state\\\":") && !inv.Contains("\\\"state\\\":{a.amount}") && state.Contains("if (info == null || info.isStackable) return 0;"),
            "GW33. wiring: bag slots say a durability item's wear in words (its level and numbers, the meaning in the brief) and no state for items without durability");
        Program.Check(brief.Contains("gear_worn") && brief.Contains("gear_broken") && brief.Contains("gear_alert"), "GW34. the bridge brief names both triggers and gear_alert");
        RunArmor(state);
    }

    // 공용생활 6-3 · 6-4 (커밋 11): the five ways compared (장비수리조사 E10 numbers)
    public static void RunCompare()
    {
        // the repair formula of the knowledge data: ceil(max(1, round(level × 2 × multiplier)) × (1 − durability / max))
        Program.Check(AIGearCompare.RepairScrap(5, 12, 90) == 5 && AIGearCompare.RepairScrap(6, 19, 100) == 5 && AIGearCompare.RepairScrap(6, 13, 100) == 6 && AIGearCompare.RepairScrap(5, 90, 90) == 0 && AIGearCompare.RepairScrap(5, 0, 90) == 5 && AIGearCompare.RepairScrap(0, 3, 9) == -1,
            "GC1. repair ScrapPart: helm 12/90 (full 5) → 5, breast 19% (full 6) → 5, 13% (full 6) → 6, full → 0, broken → full");
        Program.Check(AIGearCompare.FullRepair(3, 0.8f) == 5 && AIGearCompare.FullRepair(1, 0.1f) == 1 && AIMaintenanceRules.SalvageScrap(true, 3, 0.8f) == 10,
            "GC2. full repair max(1, round(3 × 2 × 0.8)) = 5; salvage of the 13% helm → ScrapPart 10 (observed 48379)");
        // I13 as corrected: picking one lowers the count the 'only usable one' rule reads — two usable picks → one candidate
        var all = new List<SalvageOption>
        {
            new SalvageOption { Id = "WoodMiningPick", Slot = 12, Percent = 42, Scrap = 1, Mines = true },
            new SalvageOption { Id = "CopperMiningPick", Slot = 13, Percent = 6, Scrap = 2, Mines = true },
            new SalvageOption { Id = "WoodSword", Slot = 14, Percent = 0, Scrap = 2, Weapon = true, Broken = true },
            new SalvageOption { Id = "WoodHelm", Slot = 15, Percent = 100, Scrap = 1 },
        };
        var picked = AIGearCompare.Pick(all, 2, 1);
        Program.Check(picked.Count == 3 && picked[0].Id == "WoodSword" && picked[1].Id == "CopperMiningPick" && picked[2].Id == "WoodHelm" && !picked.Exists(x => x.Id == "WoodMiningPick") && AIGearCompare.ScrapOf(picked) == 5,
            "GC3. candidates: broken first, then the least left; two usable picks → only one (the other stays the last usable); three at most");
        Program.Check(AIGearCompare.Pick(all, 1, 1).Exists(x => x.Id == "CopperMiningPick") == false && AIGearCompare.Pick(all, 1, 1)[0].Id == "WoodSword",
            "GC3. one usable pick: none of the picks is a candidate; a broken weapon is");
        var helm = new GearCase { Id = "CopperHelm", Place = "머리 착용", Amount = 12, Max = 90, Armor = true, RepairScrap = 5, RepairByGame = true, RepairAt = "@-4,1", SalvageScrap = 10, SalvageBack = "CopperBar 1~2", NewCost = "CopperBar 6(가방 3·상자 몫 4)", NewAt = "CopperAnvil" };
        var have = new ScrapHave { Bag = 0, Shared = 0, Graves = 2, GraveAt = "tile:-30,12" };
        string line = AIGearCompare.Line(helm, have, picked, "");
        Program.Check(line.StartsWith("CopperHelm[머리 착용] 13%(12/90) — ①수리 ScrapPart 5(수리대 @-4,1, 게임 비용) · 가진 ScrapPart 가방 0·상자 몫 0·무덤 2(tile:-30,12) → 3 모자람 ②분해 뒤 수리: WoodSword[14] 부서짐 +2, CopperMiningPick[13] 6% +2, WoodHelm[15] 100% +1 → 모자람 채움")
            && line.Contains("③이것 분해(먼저 벗음) 뒤 새로: ScrapPart +10, CopperBar 1~2") && line.EndsWith("④새로 CopperBar 6(가방 3·상자 몫 4) @CopperAnvil") && line.Length <= AIGearCompare.LineMax,
            "GC4. E10 helm line (" + line.Length + " chars): " + line);
        var none = new GearCase { Id = "CopperMiningPick", Place = "슬롯 3", Amount = 30, Max = 120, RepairScrap = 1, NewCost = "Wood 4(가방 15), CopperBar 2(가방 0)" };
        string l2 = AIGearCompare.Line(none, new ScrapHave(), new List<SalvageOption>(), "Wood 15(가방 15), CopperBar 21(가방 0)");
        Program.Check(l2.Contains("①수리 ScrapPart 1(아는 수리대 없음, 식으로 계산)") && l2.Contains("②분해 뒤 수리: 분해할 후보 없음") && l2.EndsWith("⑤수리대 짓기 Wood 15(가방 15), CopperBar 21(가방 0)"),
            "GC5. E3: no repair station known → the formula, and ⑤ the station's cost: " + l2);
        var breast = new GearCase { Id = "CopperBreastArmor", Place = "몸 착용", Amount = 19, Max = 100, Armor = true, RepairScrap = 5 };
        var pants = new GearCase { Id = "CopperPantsArmor", Place = "다리 착용", Amount = 17, Max = 95, Armor = true, RepairScrap = 5 };
        var set = AIGearCompare.SetLine(new List<GearCase> { helm, breast, pants }, have, picked);
        Program.Check(set == "묶음: 닳은 3부위 수리 ScrapPart 15(가진 ScrapPart 가방 0·상자 몫 0·무덤 2) · 분해로 얻을 수 있는 것 +5(가방 후보) · 닳은 것 분해 +10(CopperHelm)" && AIGearCompare.SetLine(new List<GearCase> { helm }, have, picked) == "",
            "GC6. the bundle line for more than one worn piece: " + set);
        string brief = AIGearCompare.Brief(new List<GearCase> { helm, breast, pants, none });
        Program.Check(brief == "닳은 장비 4개(CopperHelm 13%·CopperBreastArmor 19%·CopperPantsArmor 17%·…) — 비교는 장비 계기 때 실음",
            "GC7. the one short line otherwise: " + brief);
        Program.Check(AIGearCompare.Full("gear_worn", false, false, false, "") && AIGearCompare.Full("periodic", true, false, false, "") && AIGearCompare.Full("periodic", false, true, false, "") && AIGearCompare.Full("periodic", false, false, true, "") && AIGearCompare.Full("periodic", false, false, false, "투구를 수리해") && !AIGearCompare.Full("periodic", false, false, false, "gather Wood 20")
            && AIGearCompare.StateSig(new List<GearCase> { helm }) != AIGearCompare.StateSig(new List<GearCase> { helm, breast }) && AIGearCompare.StateSig(new List<GearCase> { new GearCase { Id = "CopperHelm", Place = "머리 착용", Amount = 11 } }) == AIGearCompare.StateSig(new List<GearCase> { helm }),
            "GC8. the full lines on a gear trigger, a state change, a queued alert, a maintenance goal/plan, or host maintain speech");
        string root = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string rep = File.ReadAllText(Path.Combine(root, "AIReportGather.cs")), sb = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "select-brief.mjs"));
        Program.Check(rep.Contains("F.MaintainOptions = AIMaintenance.GatherMaintainOptionsData(server, player, F);") && File.ReadAllText(Path.Combine(root, "AIPlanReport.cs")).Contains("string maintOptions = AIReportGear.MaintainOptionsField(f.Gear, Esc); if (maintOptions != \"\") sb.Append(maintOptions);") && sb.Contains("gf.maintainOptions.shown") && File.ReadAllText(Path.Combine(root, "AIMaintenance.Facts.cs")).Contains("bool showFull = AIGearCompare.Full(f.Trigger, f.MaintChanged, hasAlert, MaintainGoalOrPlan(), HostSpeechText());"),
            "GC9. wiring: the report carries maintain_options only in full (no one-line form, R0 size); the bridge keeps b.do.maintain with the full lines");
    }

    // 공용생활 6-2 (커밋 10, 사용자 결정 11-08): worn armor only, 30% and 0% once each, the slot words unchanged
    static GearItem Helm(int slot, int amount, int max = 90, string id = "CopperHelm") => new GearItem(slot, id, 0, GearRole.Armor, amount, max);
    static void RunArmor(string state)
    {
        Program.Check(AIGearWear.StateText(0, 90, GearRole.Armor) == AIGearWear.StateText(0, 90, GearRole.None) && AIGearWear.StateText(12, 90, GearRole.Armor) == AIGearWear.StateText(12, 90, GearRole.None),
            "GW40. armor's state words are the default ones (slot / equipment words do not change): " + AIGearWear.StateText(0, 90, GearRole.Armor));
        var w = new GearWatch();
        var ok = new List<GearItem> { Pick(0, 100), Helm(40, 50) };
        w.Observe(ok);
        w.Observe(new List<GearItem> { Pick(0, 100), Helm(40, 26) });
        bool t1 = w.TryTake(false, ok, out string trig1, out string text1);
        w.Observe(new List<GearItem> { Pick(0, 100), Helm(40, 25) });
        bool t2 = w.TryTake(false, ok, out _, out _);
        w.Observe(new List<GearItem> { Pick(0, 100), Helm(40, 0) });
        bool t3 = w.TryTake(false, ok, out string trig3, out string text3);
        Program.Check(t1 && trig1 == "gear_worn" && text1.StartsWith("방어구 CopperHelm[슬롯 40] 28% 닳음 — 곧 부서짐(내구도 26/90)") && !t2 && t3 && trig3 == "gear_broken" && text3.StartsWith("방어구 CopperHelm[슬롯 40] 0% 부서짐"),
            "GW41. a worn helm under 30% calls gear_worn once, at 0 gear_broken once: " + text1 + " | " + text3);
        var good = new List<GearItem> { Pick(0, 100), Sword(1, 80), Helm(40, 50) };
        var bad = new List<GearItem> { Pick(0, 100), Sword(1, 80), Helm(40, 12) };
        Program.Check(!AIGearWear.Summary(good).Contains("방어구") && AIGearWear.Summary(bad).EndsWith(" / 방어구 1개 중 쓸 수 있는 것 1개 — 모두 닳아 곧 부서짐: CopperHelm[슬롯 40] 닳음(내구도 12/90, 13%) — 곧 부서짐")
            && AIGearWear.TroubleSummary(good) == "" && AIGearWear.TroubleSummary(bad).StartsWith("방어구 1개"),
            "GW42. me.gear says armor only when a worn piece is under 30% or broken: " + AIGearWear.Summary(bad));
        Program.Check(state.Contains("if (s.name == \"head\" || s.name == \"chest\" || s.name == \"legs\") armor.Add(s.slot);") && state.Contains("var role = armor.Contains(i) ? (x.objectID == ObjectID.None ? GearRole.None : GearRole.Armor) : RoleOf(x);")
            && state.Contains("if (AIHandCapabilities.IsMiningTool(t)) return GearRole.Pick;") && !state.Contains("return GearRole.Armor;"),
            "GW43. wiring: AIGearState.Read watches the worn head / chest / legs slots only (vanity, bag armor not); RoleOf (slot words) unchanged");

        // GearWatch with history ring: DetectedSeq, Episode increment after re-arm, overwrite guard, Clear resets episodes
        var ring = new GearSlotHistoryRing();
        var wh = new GearWatch(ring);
        wh.Observe(new List<GearItem> { Pick(0, 80, max: 100, held: true) });
        ring.Record(new GearSlotChange { Slot = 5, ItemId = "WoodSword", Variation = 0, Kind = GearSlotChangeKind.MovedInBag, OtherSlot = 12, Amount = 50, Unix = 100 });
        wh.Observe(new List<GearItem> { Pick(0, 20, max: 100, held: true) }); // DetectedSeq = 1, Episode = 1
        bool got1 = wh.TryTakeEvents(false, new List<GearItem> { Pick(0, 20, max: 100, held: true) }, out string tr1, out var ev1);
        wh.Observe(new List<GearItem> { Pick(0, 100, max: 100, held: true) }); // re-arm
        wh.Observe(new List<GearItem> { Pick(0, 15, max: 100, held: true) }); // Episode = 2
        bool got2 = wh.TryTakeEvents(false, new List<GearItem> { Pick(0, 15, max: 100, held: true) }, out _, out var ev2);
        wh.Clear();
        wh.Observe(new List<GearItem> { Pick(0, 80, max: 100, held: true) });
        wh.Observe(new List<GearItem> { Pick(0, 10, max: 100, held: true) }); // Episode resets to 1 after Clear
        bool got3 = wh.TryTakeEvents(false, new List<GearItem> { Pick(0, 10, max: 100, held: true) }, out _, out var ev3);
        Program.Check(got1 && tr1 == "gear_worn" && ev1[0].DetectedSeq == 1 && ev1[0].Episode == 1
              && got2 && ev2[0].Episode == 2
              && got3 && ev3[0].Episode == 1,
            "GW44. GearWatch tracks DetectedSeq and Episode across re-arm and resets Episode on Clear");
    }
}
