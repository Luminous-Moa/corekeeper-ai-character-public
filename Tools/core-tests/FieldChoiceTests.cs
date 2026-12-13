// FC: the field model's choice surface for a goal-driven executor (Core/AIFieldChoices, 2026-11-08 목표 계층 2단계).
using System.Collections.Generic;

public static class FieldChoiceTests
{
    static FieldChoice C(string kind, string key, params string[] products)
    {
        var c = new FieldChoice { kind = kind, key = key, desc = kind + " " + key, visible = kind != "dig" };
        c.products.AddRange(products);
        return c;
    }

    public static void Run()
    {
        // the copper case (decisions-202006 #60): gather CopperOre 0/8, mushrooms and dirt walls in view, 21 remembered copper
        var g = new FieldGoal { kind = GoalKind.Gather, item = "CopperOre" };
        g.wanted.Add("CopperOre");
        var list = new List<FieldChoice>
        {
            C("away", "away:1"), C("eat", "eat:FoodRation"), C("break", "break:1", "Mushroom"), C("gather_group", "gather:mine:1", "WallDirtBlock"),
            C("wait", "wait"), C("stop_action", "control:stop"), C("continue", "follow:2"),
            C("explore", "travel:explore:a"), C("dig", "dig:4,27", "CopperOre"), C("retreat", "retreat:0,-2"), C("doorclose", "door:1"),
        };
        list[2].food = true;
        string log = AIFieldChoices.Refine(list, g);
        var kept = list.FindAll(c => !c.removed).ConvertAll(c => c.kind);
        Program.Check(kept.Contains("away") && kept.Contains("eat") && kept.Contains("stop_action") && kept.Contains("continue")
            && kept.Contains("retreat") && kept.Contains("doorclose") && kept.Contains("explore") && kept.Contains("dig"),
            "FC copper: retreat, eating, control, doors, explore and the remembered goal ore stay");
        Program.Check(!kept.Contains("break") && !kept.Contains("gather_group") && !kept.Contains("wait"),
            "FC copper: unrelated mushroom/dirt gathering and wait go");
        Program.Check(list[8].desc.EndsWith(" (주요 목표 CopperOre 나옴)"), "FC tag: the remembered goal ore says it gives the main goal item");
        Program.Check(list[7].desc.EndsWith(" 화면에 목표 CopperOre 없음 — 목표 CopperOre 탐색을 위한 이동."), "FC explore: no goal item on screen -> the explore choice says it is the search move");
        Program.Check(log.Contains("wait 1") && log.Contains("목표와 무관한 채집 break 1"), "FC log: what was left out, by kind");

        // nothing direct gives the item: the explore stays, the unrelated wall group goes
        var g2 = new FieldGoal { kind = GoalKind.Gather, item = "TinOre" }; g2.wanted.Add("TinOre");
        var l2 = new List<FieldChoice> { C("explore", "travel:explore:b"), C("gather_group", "gather:mine:2", "WallDirtBlock") };
        AIFieldChoices.Refine(l2, g2);
        Program.Check(!l2[0].removed && l2[1].removed, "FC: with no direct goal choice the explore stays; the unrelated wall group goes");

        // hunger: food gathering stays while the bag has no food and hunger is low; extra goals are tagged with progress
        var g3 = new FieldGoal { kind = GoalKind.Gather, item = "CopperOre", foodNeed = true }; g3.wanted.Add("CopperOre");
        g3.extra.Add(("Wood", 4, 10));
        var l3 = new List<FieldChoice> { C("break", "break:2", "Mushroom"), C("gather_group", "gather:root:1", "Wood"), C("gather_group", "gather:mine:3", "CopperOre"), C("gather_group", "gather:mine:4", "WallDirtBlock") };
        l3[0].food = true;
        AIFieldChoices.Refine(l3, g3);
        Program.Check(!l3[0].removed && !l3[0].desc.Contains("목표"), "FC hunger: food gathering stays untagged while hungry with no food");
        Program.Check(!l3[1].removed && l3[1].desc.EndsWith(" (보조 목표 Wood 나옴, 4/10)"), "FC extra: an unfilled secondary goal item stays with have/count");
        Program.Check(!l3[2].removed && l3[2].desc.EndsWith(" (주요 목표 CopperOre 나옴)") && l3[3].removed, "FC: the main goal group is tagged, dirt goes");
        // craft: missing materials are the step's materials
        var g4 = new FieldGoal { kind = GoalKind.Craft, item = "CopperSword" }; g4.wanted.Add("CopperBar"); g4.wanted.Add("CopperOre");
        var l4 = new List<FieldChoice> { C("gather_group", "gather:mine:5", "CopperOre") };
        AIFieldChoices.Refine(l4, g4);
        Program.Check(!l4[0].removed && l4[0].desc.EndsWith(" (주요 목표 재료 CopperOre 나옴)"),
            "FC craft: a material is tagged as the step's material");

        // no goal: unchanged
        var none = new List<FieldChoice> { C("wait", "wait"), C("break", "break:3", "Mushroom") };
        AIFieldChoices.Refine(none, new FieldGoal { kind = GoalKind.None });
        Program.Check(!none.Exists(c => c.removed), "FC: no goal keeps every choice");
        // follow: gathering goes
        var l5 = new List<FieldChoice> { C("follow", "follow:1"), C("break", "break:4", "Mushroom") };
        AIFieldChoices.Refine(l5, new FieldGoal { kind = GoalKind.Follow });
        Program.Check(!l5[0].removed && l5[1].removed, "FC follow: following stays; unrelated gathering goes");
        // wait: a follow goal keeps it (decisions-145406 #24: host near, wait graded best); with only eating/control left it stays
        var l6 = new List<FieldChoice> { C("mine", "mine:7", "WallDirtBlock"), C("wait", "wait") };
        AIFieldChoices.Refine(l6, new FieldGoal { kind = GoalKind.Follow });
        var l7 = new List<FieldChoice> { C("eat", "eat:Mushroom"), C("wait", "wait"), C("stop_action", "control:stop") };
        AIFieldChoices.Refine(l7, new FieldGoal { kind = GoalKind.Store });
        Program.Check(l6[0].removed && !l6[1].removed && !l7[1].removed, "FC wait: kept under a follow goal and when no other body work is offered");
        ReviewFixes();
        CombatHealWiring();
    }

    // 검수 F2: the combat options mark their healing eat (the way memory reads it as a combat survival option)
    static void CombatHealWiring()
    {
        string cand = Repo.Read(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.cs"));
        Program.Check(cand.Contains("lCombat.Add(new AICandidate { kind = \"eat\", key = k, itemId = hi.id, itemVariation = hi.variation, combatHeal = true,"),
            "FC wiring (검수 F2): the combat options mark their healing eat");
    }

    // review 막음-2 / 고칠 것-1 (2026-11-08): through AIFieldChoices.Describe — the same call RefineForGoal makes with
    // the candidate's gives / resources / item, progress and hungerFood — then Refine.
    static FieldChoice D(string kind, string key, string objectId, string[] gives, bool progress = false, bool hunger = false, string[] res = null)
        => AIFieldChoices.Describe(kind, key, kind + " " + key, false, false, gives, res, objectId, progress, hunger, p => p == "HeartBerry" || p == "Mushroom");

    static void ReviewFixes()
    {
        // wood: a woody object (its own id is not Wood) breaks into Wood -> gather Wood keeps it; the old object-id judgement dropped it
        var gw = new FieldGoal { kind = GoalKind.Gather, item = "Wood" }; gw.wanted.Add("Wood");
        var lw = new List<FieldChoice> { D("break", "break:10", "WoodenCrate", new[] { "Wood" }), D("break", "break:11", "WoodenCrate", null), D("gather_group", "gather:break:12|break:13", "WoodenCrate", new[] { "Wood" }) };
        AIFieldChoices.Refine(lw, gw);
        Program.Check(!lw[0].removed && lw[0].desc.EndsWith("(주요 목표 Wood 나옴)") && lw[1].removed && !lw[2].removed,
            "FC 막음-2: break / break group judged by what it yields (Wood), not by the object's own id");
        // extra goal Wood: a root yields Wood (gives) under a copper step
        var ge = new FieldGoal { kind = GoalKind.Gather, item = "CopperOre" }; ge.wanted.Add("CopperOre"); ge.extra.Add(("Wood", 2, 10));
        var le = new List<FieldChoice> { D("root", "root:1,1", "", new[] { "Wood" }), D("break", "break:20", "RootCD", new[] { "Wood" }) };
        AIFieldChoices.Refine(le, ge);
        Program.Check(!le[0].removed && !le[1].removed && le[1].desc.Contains("보조 목표 Wood 나옴, 2/10"), "FC 막음-2: a Wood secondary goal keeps roots and wood-giving breaks");
        // hunger: a ripe food plant (own id HeartBerryPlant) is food through gives / hungerFood
        var gh = new FieldGoal { kind = GoalKind.Gather, item = "CopperOre", foodNeed = true }; gh.wanted.Add("CopperOre");
        var lh = new List<FieldChoice> { D("break", "break:30", "HeartBerryPlant", new[] { "HeartBerry" }), D("break", "break:31", "HeartBerryPlant", null, hunger: true), D("break", "break:32", "WoodenCrate", new[] { "Wood" }) };
        AIFieldChoices.Refine(lh, gh);
        Program.Check(!lh[0].removed && lh[0].food && !lh[1].removed && lh[2].removed, "FC 막음-2: hunger food breaks stay while hungry with no food (gives / hungerFood)");
        // farm: "break for seeds" is progress -> never left out; cook ingredients marked progress the same
        var gf = new FieldGoal { kind = GoalKind.Farm };
        var lf = new List<FieldChoice> { D("break", "break:40", "HeartBerryPlant", null, progress: true), D("break", "break:41", "WoodenCrate", null) };
        AIFieldChoices.Refine(lf, gf);
        Program.Check(!lf[0].removed && lf[1].removed, "FC 막음-2: a progress gathering choice (farm seeds, cook ingredients) is never left out");
        // 고칠 것-1: a remembered goal ore is direct, a visible goal ore wall is observed without a direct row -> the explore
        // note does not say the goal is out of view
        var gc = new FieldGoal { kind = GoalKind.Gather, item = "CopperOre" }; gc.wanted.Add("CopperOre"); gc.hiddenVisible.Add("CopperOre");
        var lc = new List<FieldChoice> { AIFieldChoices.Describe("dig", "dig:9,9", "기억한 광석 쪽으로", true, false, null, null, "CopperOre", true, false, null),
            C("explore", "travel:explore:a") };
        AIFieldChoices.Refine(lc, gc);
        Program.Check(!lc[1].removed && !lc[1].desc.Contains("화면에 목표"),
            "FC 고칠 것-1: a visible goal target observed without a direct row gives no false 'not in view'");
        var gn = new FieldGoal { kind = GoalKind.Gather, item = "TinOre" }; gn.wanted.Add("TinOre"); gn.hiddenVisible.Add("CopperOre");
        var ln = new List<FieldChoice> { C("explore", "travel:explore:a") };
        AIFieldChoices.Refine(ln, gn);
        Program.Check(ln[0].desc.EndsWith(" 화면에 목표 TinOre 없음 — 목표 TinOre 탐색을 위한 이동."),
            "FC 고칠 것-1: an observed target of another item does not count as the goal in view");
        var gd = new FieldGoal { kind = GoalKind.Gather, item = "CopperOre" }; gd.wanted.Add("CopperOre");
        var ld = new List<FieldChoice> { AIFieldChoices.Describe("dig", "dig:5,5", "파 들어가기 — 보이는 목표 광석", false, true, null, null, "", true, false, null), C("explore", "travel:explore:b") };
        AIFieldChoices.Refine(ld, gd);
        Program.Check(ld[0].goalTarget && !ld[1].desc.Contains("화면에 목표"), "FC 고칠 것-1: a dig to a visible goal ore counts as the goal in view");
        // wiring: the production builders and RefineForGoal use these fields
        var filter = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.Loop.Build.cs"), "FilterCandidateChoices", "AIBrain");
        string root = Repo.Root;
        string cand = Repo.Read(System.IO.Path.Combine(root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.cs"));
        string loop = Repo.Read(System.IO.Path.Combine(root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Loop.cs"));
        string gath = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "Assets", "AIPlayerSpike", "Scripts", "AIGathering.cs"));
        string exp = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "Assets", "AIPlayerSpike", "Scripts", "AIExpedition.cs"));
        Program.Check(cand.Contains("progress = b.prog, gives = b.gives, hungerFood = b.hunger,") && cand.Contains("AIDrops.Known(AIDrops.RootSource) ? AIDrops.Likely(AIDrops.RootSource) : new List<ObjectID> { ObjectID.Wood }")
            && gath.Contains("gives = groupGives, hungerFood = groupHunger") && loop.Contains("AIFieldChoices.Describe(c.kind, c.key, c.desc, remembered, visibleGoalWalk, gives, res, single, c.progress, c.hungerFood,")
            && loop.Contains("g.hiddenVisible.Add(h)") && !loop.Contains("bagFull") && exp.Contains("s.HiddenVisible.Add(t.Item)") && exp.Contains("!goalDirect.Contains(c)")
            && RoslynRules.OrderOk(filter, n => RoslynRules.CallSpan(n, "RefineForGoal"), n => RoslynRules.CallSpan(n, "InstantDoneHold"),
                n => RoslynRules.CallSpan(n, "WayBeforeGather"), n => RoslynRules.CallSpan(n, "AvoidZones"))
            && RoslynRules.CallSpan(filter, "ListOpenHolds") < 0 && RoslynRules.CallSpan(filter, "TreeOnly") < 0,
            "FC review wiring: builders carry gives / hungerFood, hidden visible goals reach RefineForGoal; the filter runs refinement, instant-done hold, the goal's way, avoid zones (no list hold, no tree rule)");
        Program.Check(cand.Contains("stepUsesOres && goalOre && !veinTaken && direct < DirectGoalOres && attempts < DirectGoalOres * 2")
            && cand.Contains("AIGatheringRules.Components(ores, v => v.o.ore.ToString(), v => v.p.x, v => v.p.y)") && cand.Contains("if (p != null) { direct++; if (vein >= 0) veinDone.Add(vein); }"),
            "FC 작은 것 4 / re-review a: remembered-ore direct routes only for gather/craft steps, one per connected vein; a failed route lets the vein's next tile try");
        // re-review a: a 1x3 vein (its ends do not touch) is one group; another ore beside it is its own group
        var vein = new List<(int x, int y, string ore)> { (0, 0, "CopperOre"), (1, 0, "CopperOre"), (2, 0, "CopperOre"), (3, 0, "TinOre"), (9, 9, "CopperOre") };
        var groups = AIGatheringRules.Components(vein, v => v.ore, v => v.x, v => v.y);
        Program.Check(groups.Count == 3 && groups.Exists(gr => gr.Count == 3 && gr.TrueForAll(v => v.ore == "CopperOre")), "re-review a: a connected 1x3 vein is one vein (ends included), other ores and far tiles are other veins");
    }
}
