// BF2 — 가방상자 실기결함 (2026-11-10, work/2026-11/2026-11-10-가방상자-실기/analysis.md): the Unity-free rules behind
// the fixes of the live run's defects (maintenance where / slot identity, life entry note, beam weapon hands, root stop).
using System;
using System.Collections.Generic;

public static class Bagfix2Tests
{
    public static void Run()
    {
        // 1: a beam weapon mines walls only; the root stop says the hand and the tile
        Program.Check(AIHandCapabilities.MinesTarget("BeamWeapon", "LaserDrillTool", true) && !AIHandCapabilities.MinesTarget("BeamWeapon", "LaserDrillTool", false)
            && !AIHandCapabilities.MinesTarget("BeamWeapon", "LightningGun", false) && AIHandCapabilities.MinesTarget("MiningPick", "WoodMiningPick", false)
            && AIHandCapabilities.MinesTarget("DrillTool", "Drill", false), "BF2 1a. beam weapons mine walls, not roots / objects; picks and drills both");
        string stop = AIHandCapabilities.RootNoProgressText("LaserDrillTool", -35, 23);
        Program.Check(stop.Contains("12초") && stop.Contains("(-35,23)") && stop.Contains("LaserDrillTool"), "BF2 1b. the root stop names the seconds, the tile and the hand: " + stop);

        // 2a: the upper answer "station:UpgradeForge" (live t=719.5, refused by the bridge) is a form the step takes
        Program.Check(AIMaintenanceRules.BareStation("station:UpgradeForge") && !AIMaintenanceRules.BareStation("station:") && !AIMaintenanceRules.BareStation("station:UpgradeForge@1,2") && !AIMaintenanceRules.BareStation("pot:CookingPot"),
            "BF2 2a. a station kind without a tile is a bare station; empty / tiled / other kinds are not");
        // 2b: the where is filled from the one known station; several or none say why
        var one = new List<string> { "station:UpgradeForge@-46,16", "station:SalvageAndRepairStation@1,1" };
        Program.Check(AIMaintenanceRules.ResolveWhere("", "UpgradeForge", one, out string w1) == "station:UpgradeForge@-46,16" && w1 == null, "BF2 2b. no where + one forge known → that forge");
        Program.Check(AIMaintenanceRules.ResolveWhere("station:UpgradeForge", "UpgradeForge", one, out _) == "station:UpgradeForge@-46,16", "BF2 2c. the kind alone + one forge known → that forge");
        var two = new List<string> { "station:UpgradeForge@-46,16", "station:UpgradeForge@3,4", "station:UpgradeForge@-46,16" };
        Program.Check(AIMaintenanceRules.ResolveWhere(null, "UpgradeForge", two, out string w2) == null && w2.Contains("2곳") && w2.Contains("@3,4"), "BF2 2d. two forges (a duplicate counted once) → no where, the reason lists them: " + w2);
        Program.Check(AIMaintenanceRules.ResolveWhere("", "UpgradeForge", new List<string>(), out string w3) == null && w3.Contains("없음"), "BF2 2e. no forge known → the reason: " + w3);
        Program.Check(AIMaintenanceRules.ResolveWhere("station:SalvageAndRepairStation", "UpgradeForge", one, out string w4) == null && w4.Contains("종류"), "BF2 2f. another kind → the reason: " + w4);
        Program.Check(AIMaintenanceRules.ResolveWhere("station:UpgradeForge@9,9", "UpgradeForge", one, out _) == "station:UpgradeForge@9,9", "BF2 2g. a full where stays as given (CheckGoal judges it)");
        // 2h: the slot's item is fixed by the goal (live #386-#390: IronHelm worn from slot 12, CopperHelm came into slot 12)
        string changed = AIMaintenanceRules.SlotItemChanged("IronHelm", "CopperHelm", 12);
        Program.Check(changed != null && changed.Contains("CopperHelm") && changed.Contains("IronHelm") && changed.Contains("12"), "BF2 2h. the slot now holds another item → no maintenance of it, the fact: " + changed);
        Program.Check(AIMaintenanceRules.SlotItemChanged("IronHelm", "IronHelm", 12) == null && AIMaintenanceRules.SlotItemChanged("IronHelm#v2", "IronHelm", 12) == null && AIMaintenanceRules.SlotItemChanged("", "CopperHelm", 12) == null,
            "BF2 2i. the same item (a variation suffix aside) or no goal item → no objection");
        // 2j: the life list's open entry says the goal's branch is in it
        Program.Check(LifeGoalPath.EntryGoalNote("장비 정비 upgrade 1회 · IronHelm · slot=12", "장비 정비").Contains("장비 정비") && LifeGoalPath.EntryGoalNote("탐험", "") == "",
            "BF2 2j. the open entry names the goal's branch only when the goal has one");

        // 3: the live run's place goal tile:-40,10 (area 3): the AI 3.34 tiles away was given only the walk to the centre
        Program.Check(AIPlaces.PlaceFromHere(3.34f, 3f, 5) && AIPlaces.PlaceFromHere(2f, 3f, 5) && !AIPlaces.PlaceFromHere(8.5f, 3f, 5) && !AIPlaces.PlaceFromHere(1f, 0f, 5),
            "BF2 3a. placing is looked for within the area + the options' look (3.34 of area 3: yes; 8.5: walk); no area (base): its own rule");
        Program.Check(AIPlaces.HoldCentre(14, true, 2) && !AIPlaces.HoldCentre(1, true, 2) && !AIPlaces.HoldCentre(14, true, 0) && !AIPlaces.HoldCentre(14, false, 2),
            "BF2 3b. the centre is held back while more than one is left and another spot is offered; the last one / the only spot may take it");
        Program.Check(AIPlaces.Covers(-40, 10, 1, 1, -40, 10) && !AIPlaces.Covers(-41, 10, 1, 1, -40, 10) && AIPlaces.Covers(-41, 9, 2, 2, -40, 10), "BF2 3c. a footprint covers the centre (1x1, 2x2)");
        string ns = AIPlaces.NoStandText("칸 (-40,10)", 3f, 12, "InventoryChest 12");
        Program.Check(ns.Contains("반경 3") && ns.Contains("InventoryChest 12") && !ns.Contains("벽"), "BF2 3d. no stand says the area is filled with objects (not a wall reason): " + ns);

        // 5: the menu repeat hold (MenuRepeatHold on ListBrowseMemory)
        var m = new ListBrowseMemory(); var hold = new MenuRepeatHold();
        for (int i = 0; i < 3; i++) { m.Opened(i, "A|B"); m.Saw("분류 목록(착용 장비)"); m.Closed(i + 0.5f); }
        string rep = hold.Check(m, "A|B", 4f, 7, "가방 메뉴", out bool held);
        Program.Check(held && rep != null && rep.Contains("3번"), "BF2 5a. three empty looks in a row hold the entry and report once: " + rep);
        Program.Check(hold.Check(m, "A|B", 5f, 7, "가방 메뉴", out held) == null && held, "BF2 5b. the hold stays with the same contents, no second report");
        Program.Check(hold.Check(m, "A|B|C", 6f, 7, "가방 메뉴", out held) == null && !held && hold.LastRelease == "내용 바뀜" && !m.Repeated, "BF2 5c. new contents release it and the count starts over");
        for (int i = 0; i < 3; i++) { m.Opened(10 + i, "A|B|C"); m.Closed(10.5f + i); }
        hold.Check(m, "A|B|C", 14f, 7, "가방 메뉴", out held); hold.Answered();
        Program.Check(held && hold.Check(m, "A|B|C", 15f, 7, "가방 메뉴", out bool held2) == null && !held2 && hold.LastRelease == "위쪽 답", "BF2 5d. an upper answer releases it");
        for (int i = 0; i < 3; i++) { m.Opened(20 + i, "A|B|C"); m.Closed(20.5f + i); }
        Program.Check(hold.Check(m, "A|B|C", 24f, 7, "가방 메뉴", out held) == null && held, "BF2 5e. the same goal and contents held again: no repeated report");
        Program.Check(hold.Check(m, "A|B|C", 24f + MenuRepeatHold.MaxSeconds + 1f, 7, "가방 메뉴", out held) == null && !held, "BF2 5f. the hold ends after MaxSeconds");
        var m2 = new ListBrowseMemory(); var hold2 = new MenuRepeatHold();
        for (int i = 0; i < 3; i++) { m2.Opened(i, "A"); m2.Closed(i + 0.5f); m2.BodyAction(); }
        Program.Check(hold2.Check(m2, "A", 4f, 7, "생활 목록", out held) == null && !held, "BF2 5g. a body action between looks: no hold");

        // 8: the PERF line's watched sections — values without a long frame, 0 calls said, a fresh window after the line
        var w = new AIPerfWatch();
        string idle = w.LineAndReset();
        Program.Check(idle.StartsWith("watch inventory.nearest 0회", StringComparison.Ordinal), "BF2 8a. a window without a call says inventory.nearest 0회: " + idle);
        w.Add(0, 1, 3.2, 3.2); w.Add(0, 2, 20.5, 12.26); w.Add(1, 1, 7.0, 7.0); w.Add(0, 0, 99, 99);
        string line = w.LineAndReset();
        Program.Check(line.Contains("inventory.nearest 3회 최대 12.3ms 합 23.7ms") && line.Contains("planner.answer 1회 최대 7.0ms") && line.Contains("prep 0회"), "BF2 8b. calls, longest call and total per window: " + line);
        Program.Check(w.LineAndReset().Contains("inventory.nearest 0회"), "BF2 8c. the line starts the window over");
        // 기지 자원 동기화 (K5 S5): the base stock sections are watched too, after the earlier ones (their order kept)
        int bk = Array.IndexOf(AIPerfWatch.Watched, "basestock.known");
        w.Add(bk, 4, 1.6, 0.9);
        string bs = w.LineAndReset();
        Program.Check(Array.IndexOf(AIPerfWatch.Watched, "rec.wait") == 9 && Array.IndexOf(AIPerfWatch.Watched, "basestock.read") == 10 && Array.IndexOf(AIPerfWatch.Watched, "basestock.watch") == 13
            && bs.Contains("basestock.read 0회, basestock.one 0회, basestock.known 4회 최대 0.9ms 합 1.6ms, basestock.watch 0회, planner.k3.seen 0회, inv.errandpick 0회"),
            "BF2 8d. the PERF watch line has the base stock sections, then planner.k3.seen, then the later sections: " + bs);
        // the chest errand sections, the frame's work outside the members' ticks and the planner tick's parts are watched, after the earlier ones
        string[] later = { "inv.errandpick", "inv.menumoves", "inv.menugoal", "chest.inview", "chest.pairscan", "scenes.pump", "records.pump", "basearea.frame", "replies.flush",
            "pl.join", "pl.sharewalk", "pl.pause", "pl.next", "pl.deposit", "pl.bagtidy", "pl.k3tick", "pl.salvwatch", "pl.orphan", "pl.gear", "pl.smelt", "pl.finds", "pl.craftscript", "pl.held", "pl.end.owed", "pl.end.alerts", "pl.end.settle", "baseplan.movewatch" };
        int k3 = Array.IndexOf(AIPerfWatch.Watched, "planner.k3.seen");
        bool inOrder = AIPerfWatch.Watched.Length == k3 + 1 + later.Length;
        for (int i = 0; inOrder && i < later.Length; i++) inOrder = AIPerfWatch.Watched[k3 + 1 + i] == later[i];
        w.Add(Array.IndexOf(AIPerfWatch.Watched, "chest.inview"), 3, 0.9, 0.5);
        string lt = w.LineAndReset();
        Program.Check(inOrder && lt.Contains("chest.inview 3회 최대 0.5ms 합 0.9ms") && lt.EndsWith("baseplan.movewatch 0회", StringComparison.Ordinal),
            "BF2 8e. the later watched sections follow planner.k3.seen in order, with calls, longest and total like the others: " + lt.Substring(Math.Max(0, lt.Length - 160)));

        // 9 (사용자 결정 2026-11-10): the gear summary names the mining weapon in its own line, the same form as the others,
        // with both damages and the walls-only fact (the live run's summary: picks and melee only, LaserDrillTool absent)
        var gear = new List<GearItem>
        {
            new GearItem(0, "WoodMiningPick", 0, GearRole.Pick, 150, 200, false, 39, 0),
            new GearItem(2, "WoodSword", 0, GearRole.Melee, 80, 100, false, 0, 15),
            new GearItem(6, "LaserDrillTool", 0, GearRole.MiningWeapon, 231, 250, true, 839, 76),
        };
        string sum = AIGearWear.Summary(gear);
        Program.Check(sum.Contains("캐는 무기 1개 중 쓸 수 있는 것 1개") && sum.Contains("LaserDrillTool[슬롯 6, 손] 쓸 만함(내구도 231/250, 92%) · 캐기 피해 839(추정) · 무기 피해 76"),
            "BF2 9a. the mining weapon has its own line with its state and both damages: " + sum);
        Program.Check(sum.Contains("뿌리·물체는 지나침") && sum.Contains("곡괭이 1자루 중") && sum.Contains("근접 무기 1개 중"),
            "BF2 9b. the mining weapon is in neither the pick count nor the melee count; its line says it mines walls only (실기결함 1)");
        Program.Check(sum.Contains("WoodMiningPick[슬롯 0] 쓸 만함(내구도 150/200, 75%) · 캐기 피해 39(추정)") && sum.Contains("WoodSword[슬롯 2] 쓸 만함(내구도 80/100, 80%) · 무기 피해 15"),
            "BF2 9c. the same damage facts on every line of a role (pick: mining, melee: weapon)");
        Program.Check(!AIGearWear.Summary(gear.GetRange(0, 2)).Contains("캐는 무기"), "BF2 9d. no mining weapon carried: no line for it");
        Program.Check(AIGearWear.RoleSummary(GearRole.Pick, new List<GearItem> { new GearItem(0, "TinMiningPick", 0, GearRole.Pick, 100, 100) }).Contains("캐기 피해 모름(아직 들어 보지 않음)"),
            "BF2 9e. a pick never held says its mining damage is not known");
        Program.Check(AIGearWear.TroubleSummary(new List<GearItem> { new GearItem(6, "LaserDrillTool", 0, GearRole.MiningWeapon, 10, 250, true, 839, 76) }).StartsWith("캐는 무기"),
            "BF2 9f. a worn mining weapon is said in the trouble line too");
    }
}
