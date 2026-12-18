using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

// 보고 사실 층 상자 재료 실기 고침: STK-cover — a take step the preparation in front of it fills moves only the rest (nothing left:
// passed over; the walk, C5 and the step start read it the same way).
public static class StockCoverTests
{
    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static int Count(string s, string sub) { int n = 0, i = 0; while ((i = s.IndexOf(sub, i, StringComparison.Ordinal)) >= 0) { n++; i += sub.Length; } return n; }
    static string Body(string src, string head) { int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return ""; int j = src.IndexOf("\n    }\n", i, StringComparison.Ordinal); return j < 0 ? src.Substring(i) : src.Substring(i, j - i); }

    const string Furnace = "station:Furnace@6,-7", Anvil = "station:CopperAnvil@3,-10";
    // the scene 라 world: the main base's chest a (in reach), the outpost's chest P; base:main takes from the main base's only
    static PlanWorld World(int inBase, int outpost, int furnaceOut = 0)
    {
        var w = new PlanWorld { TakeLabel = AIStockScope.TakeLabel };
        if (inBase > 0) w.Chests.Add(new PlanChest { Key = "2,3", X = 2, Y = 3, Items = { ["CopperBar"] = inBase } });
        if (outpost > 0) w.Chests.Add(new PlanChest { Key = "42,-25", X = 42, Y = -25, Items = { ["CopperBar"] = outpost } });
        // 이동 재구축 3c-3 C9: a chest found with no way lately counts and is taken from after the chests with a way (a past failure only
        // orders) — the main base's no-way chest A would fill every take of this scene, so the scene has none (the order itself:
        // StockScopeTests STK-plan, SharePlanTests GC1)
        w.TakeIn = (where, item) => c => c.Key != "42,-25";
        w.Craft = (item, where) => item == "CopperHelm" ? new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 6) } } : null;
        w.Smelt = (output, where) => output == "CopperBar" ? new PlanSmeltCost { Station = Furnace, Input = "CopperOre", Per = 1, Seconds = 7f } : null;
        if (furnaceOut > 0) w.StationShare[Furnace + "|CopperBar"] = furnaceOut;
        return w;
    }
    static List<PlanStep> Plan(out PlanStep take)
    {
        take = new PlanStep("take", "CopperBar", 6, "base:main");
        return new List<PlanStep> { new PlanStep("hold", "CopperMiningPick", 1, slot: 4), take, new PlanStep("craft", "CopperHelm", 1, Anvil), new PlanStep("give", "CopperHelm", 1, "Luminous") };
    }
    // the queue as the planner leaves it after ReceiveFill: the inserts in front of their steps, then Cover
    static AIPlanQueue Apply(List<PlanStep> steps, PlanFillResult f)
    {
        var q = new AIPlanQueue(); q.Set("llm:gemini#34", steps);
        foreach (var ins in f.Inserts) q.InsertFill(f, ins.before, ins.steps);
        return q;
    }

    public static void RunCover()
    {
        // ---- scene 라: the outpost chest fills the whole take → the take moves nothing more (passed over), no shortage said
        var steps = Plan(out var take); var w = World(0, 10);
        var f = AIPlanMaterials.Fill(steps, w);
        var q = Apply(steps, f);
        Program.Check(f.Inserts.Count == 1 && ReferenceEquals(f.Inserts[0].before, take) && f.Inserts[0].steps.Count == 1 && f.Inserts[0].steps[0].Text == "take CopperBar 6 chest:42,-25"
                      && f.Covered.TryGetValue(take, out int c1) && c1 == 6 && !f.After.Short && AIPlanMaterials.ShortText(f.After) == null
                      && AIPlanMaterials.LogLine(f).Contains("CopperBar need 6 have 0") && AIPlanMaterials.LogLine(f).Contains("fill=6 left=0"),
            "STK-cover 라: the outpost chest P fills take base:main's 6; the walk after says no shortage (fill=6 left=0): " + AIPlanMaterials.LogLine(f));
        Program.Check(take.Covered == 6 && take.TakeCovered && take.GoalCount == 0 && take.Text == "take CopperBar 6 base:main"
                      && string.Join(" → ", q.Steps().ConvertAll(s => s.Text)) == "hold CopperMiningPick 1 slot=4 → take CopperBar 6 chest:42,-25 → take CopperBar 6 base:main → craft CopperHelm 1 station:CopperAnvil@3,-10 → give CopperHelm 1 Luminous",
            "STK-cover 라: the take keeps its words and moves nothing more (GoalCount 0: passed over at its start)");
        // walked again as the plan stands (the share walk, C5 later): from the start, and from the take with the 6 in the bag
        var again = AIPlanMaterials.Walk(q.Steps(), w);
        var w6 = World(0, 4); w6.BagMaterial["CopperBar"] = 6; w6.BagTotal["CopperBar"] = 6;
        var rest = q.Steps(); rest = rest.GetRange(2, rest.Count - 2);
        Program.Check(!again.Short && !AIPlanMaterials.Walk(rest, w6).Short,
            "STK-cover 라: walked again from the start and from the take (6 in the bag) — nothing short, the take draws nothing");
        Program.Check(AIPlanReceive.C5Inserts(f, take, out bool filled).Count == 1 && filled,
            "STK-cover C5: a take step the preparation fills is filled (the steps go in front of it)");
        Program.Check(AIPlanMaterials.CoveredPassText(3, 5, take, 0) == "계획 3/5단계 건너뜀: take CopperBar 6 base:main — 이 단계 몫 CopperBar 6개를 앞 단계에서 채운 것으로 셈해 꺼낼 것이 남지 않음(지금 가방 CopperBar 0개)",
            "STK-cover the words when the take is passed over say the plan's count and the bag now (a preparation that came back empty is not said as brought): " + AIPlanMaterials.CoveredPassText(3, 5, take, 0));

        // ---- the preparation fills only part: the take moves the rest and is still short of it (said with the rest)
        steps = Plan(out take); w = World(0, 4);
        f = AIPlanMaterials.Fill(steps, w); Apply(steps, f);
        var row = f.After.Direct.Find(d => d.Item == "CopperBar");
        Program.Check(f.Inserts.Count == 1 && f.Inserts[0].steps[0].Text == "take CopperBar 4 chest:42,-25" && take.Covered == 4 && take.GoalCount == 2
                      && row != null && row.Need == 2 && row.Have == 0 && row.Missing == 2 && AIPlanMaterials.LogLine(f).Contains("fill=4 left=2")
                      && AIPlanReceive.C5Inserts(f, take, out bool part).Count == 0 && !part,
            "STK-cover partly filled: P has 4 → the take moves the other 2 (GoalCount 2) and the walk says 2 short at it; C5 puts nothing in for a part: " + AIPlanMaterials.LogLine(f));
        var running = AIPlanShare.Remaining(take, 1, false);
        Program.Check(running != null && running.Count == 5 && running.Covered == 4 && running.GoalCount == 1,
            "STK-cover the share walk's running take keeps what the preparation brought (2 to move, 1 moved → 1 left)");

        // ---- the take's own scope is no preparation: 2 in the main base chest stay the take's; only the 4 short come from P
        steps = Plan(out take); w = World(2, 10);
        f = AIPlanMaterials.Fill(steps, w); Apply(steps, f);
        Program.Check(f.Inserts.Count == 1 && f.Inserts[0].steps.Count == 1 && f.Inserts[0].steps[0].Text == "take CopperBar 4 chest:42,-25" && take.GoalCount == 2 && !f.After.Short,
            "STK-cover a take's own chests (where base:main: (2,3) holds 2) are not taken again by its preparation: P gives the 4 short, the take moves 2: "
            + string.Join(" → ", f.Inserts.ConvertAll(x => string.Join(" → ", x.steps.ConvertAll(s => s.Text)))));

        // ---- other preparation kinds in front of a take: the furnace's output (smelt take) fills it the same way
        steps = Plan(out take); w = World(0, 0, furnaceOut: 6);
        f = AIPlanMaterials.Fill(steps, w); Apply(steps, f);
        Program.Check(f.Inserts.Count == 1 && f.Inserts[0].steps[0].Text == $"smelt CopperBar 6 {Furnace} mode=take" && take.GoalCount == 0 && !f.After.Short,
            "STK-cover a smelt take in front of the take fills it too (GoalCount 0)");
        // a craft step's preparation leaves the craft as it was (it uses the bag): no cover
        var craft = new PlanStep("craft", "CopperHelm", 1, Anvil);
        f = AIPlanMaterials.Fill(new List<PlanStep> { craft }, World(0, 10));
        Program.Check(f.Inserts.Count == 1 && f.Covered.Count == 0 && craft.GoalCount == 1 && !f.After.Short,
            "STK-cover a craft's preparation brings its materials into the bag; the craft itself runs as it was (no cover)");

        // ---- the step starts as compiled from the planner (PlannerStartScene): a filled take is passed over before any other gate or
        // check; a part-filled take is checked and set with the rest (2 of 6)
        string nextFull = PlannerStartScene.Run("next", "covered"), movedFull = PlannerStartScene.Run("moved", "covered"), currentFull = PlannerStartScene.Run("current", "covered");
        string nextPart = PlannerStartScene.Run("next", "partial"), currentPart = PlannerStartScene.Run("current", "partial");
        string pass = "event:계획 2/2단계 건너뜀: take CopperBar 6 base:main — 이 단계 몫 CopperBar 6개를 앞 단계에서 채운 것으로 셈해 꺼낼 것이 남지 않음(지금 가방 CopperBar 6개)";
        string rest2 = "event:계획 2/2단계 take CopperBar 6 base:main: 이 단계 몫 4개를 앞 단계에서 채운 것으로 셈해 남은 2개만 꺼냄";
        string lastFull = PlannerStartScene.Run("next", "covered-last");
        Program.Check(nextFull == "advance share defer-CopperBar " + pass && movedFull == "share defer-CopperBar " + pass && currentFull == pass
                      && lastFull == "advance share defer-CopperBar ended-goal_done:" + pass.Substring(6)
                      && nextPart == "advance share defer-CopperBar " + rest2 + " chest-CopperBar route-CopperBar owed-CopperBar check-CopperBar-2-dirty goal-CopperBar-2"
                      && currentPart == rest2 + " chest-CopperBar route-CopperBar owed-CopperBar check-CopperBar-2-clean goal-CopperBar-2",
            $"STK-cover the step starts with the planner's own gate: filled → passed over with its words ({nextFull} | {movedFull} | {currentFull}); the last step → the plan ends with them once, no second event ({lastFull}); part-filled → said once, the rest 2 ({nextPart} | {currentPart})");

        // ---- C5 on a running take that already moved 4 of 6 (in the bag) and found its base empty: the walk counts its rest (2), the
        // outpost's 3 fill it, and the step put down and started again moves nothing (4 moved + 2 brought); with 6 there only 2 are taken
        foreach (int outpost in new[] { 3, 6 })
        {
            steps = Plan(out take); w = World(0, outpost); w.BagMaterial["CopperBar"] = 4; w.BagTotal["CopperBar"] = 4;
            var q5 = new AIPlanQueue(); q5.Set("llm:gemini#34", steps);
            var walked = new List<PlanStep>(steps); walked[1] = AIPlanShare.Remaining(take, 4, false);
            f = AIPlanMaterials.Fill(walked.GetRange(1, walked.Count - 1), w);
            var put = AIPlanReceive.C5Inserts(f, take, out bool c5);
            bool inPlan = c5 && q5.InsertFill(f, f.Inserts.Find(x => ReferenceEquals(x.before.Origin, take)).before, put);
            Program.Check(walked[1].Count == 2 && ReferenceEquals(walked[1].Origin, take) && c5 && inPlan && put.Count == 1 && put[0].Text == "take CopperBar 2 chest:42,-25"
                          && take.Covered == 6 && take.GoalCount == 0 && q5.Steps()[1] == put[0] && q5.Steps()[2] == take,
                $"STK-cover C5 on a running take (4 of 6 moved, outpost {outpost}): its rest 2 is filled ({string.Join(" | ", put.ConvertAll(s => s.Text))}), the take restarts with nothing left (Covered {take.Covered})");
        }
        string share = NoComments(Src("AIPlanner.Share.cs")), mat = NoComments(Src("AIPlanner.Materials.cs")), k3 = NoComments(Src("AIPlanner.CraftK3.cs"));
        bool Scoped(string body, string start, string calculation, bool publish = false)
        {
            string owner = publish ? "w == null ? new AITunnel.MaterialPlans() : null" : "new AITunnel.MaterialPlans()";
            return Regex.Replace(body, @"\s+", " ").Contains($"using (var materialPlans = {owner}) {{ {start}, ref w, materialPlans); {calculation}; }}");
        }
        Program.Check(Count(share + mat + k3, "PlanFrom(server, player, ") == 5
                      && Scoped(Body(mat, "private static bool C5Fill("), "var rest = PlanFrom(server, player, i", "f = AIPlanMaterials.Fill(rest, w)")
                      && Scoped(Body(mat, "private static void ReceiveFill("), "var plan = PlanFrom(server, player, 0", "f = AIPlanMaterials.Fill(plan, w)")
                      && Scoped(Body(share, "private static void PublishShareWalk("), "var rest = PlanFrom(server, player, at", "r = AIPlanMaterials.Walk(rest, w, at)", publish: true)
                      && Body(share, "internal static bool EmptyTakeRecheck(").Contains("var rest = PlanFrom(server, player, i + 1, ref w);")
                      && Scoped(Body(k3, "private static K3Facts K3Collect("), "var rest = PlanFrom(server, player, i", "fill = AIPlanMaterials.Fill(rest, w)")
                      && Count(share + mat + k3, "WalkSteps(") == 2
                      && Body(share, "private static List<PlanStep> PlanFrom(").Contains("if (w == null) w = PlanWorldNow(server, player, rest.FindAll(x => x != null), materialPlans);")
                      && Body(share, "private static List<PlanStep> PlanFrom(").Contains("rest[0] = AIPlanShare.Remaining(cur, done,"),
            "STK-cover PlanFrom counts the running step's rest. Only receive, C5, K3 and a new share world own material plans through Fill/Walk. Empty take stays independent.");

        // ---- one place puts a Fill's steps in and marks the take (AIPlanQueue.InsertFill): a step not in the plan gets nothing
        steps = Plan(out take); f = AIPlanMaterials.Fill(steps, World(0, 10));
        var q2 = new AIPlanQueue(); q2.Set("llm:gemini#34", new List<PlanStep> { steps[0] });
        bool outside = q2.InsertFill(f, take, f.Inserts[0].steps);
        Program.Check(!outside && q2.Count == 1 && take.Covered == 0 && Apply(steps, f).Count == 5 && take.Covered == 6,
            "STK-cover InsertFill: steps go in front of a step of the plan and the take is marked; a step not in the plan gets neither");

        // ---- the game side: three places put the inserts in and Cover them; the step start passes a filled take and sets the rest
        string pm = NoComments(Src("AIPlanner.Materials.cs")), ps = NoComments(Src("AIPlanner.Share.cs")), pl = NoComments(Src("AIPlanner.cs"));
        Program.Check(Count(pm + ps, "S.Plan.InsertFill(f, ") == 3 && pm.Contains("if (!S.Plan.InsertFill(f, ins.before, ins.steps)) continue;") && pm.Contains("S.Plan.InsertFill(f, mine[0].before, all);")
                      && ps.Contains("foreach (var ins in f.Inserts) S.Plan.InsertFill(f, ins.before, ins.steps, AIPlanShare.Prep);") && !(pm + ps).Contains("f.Cover(") && !(pm + ps).Contains("InsertBefore(at, ins.steps"),
            "STK-cover every place that puts P2's steps into the plan (ReceiveFill, C5Fill, the empty take) marks the take they fill");
        string prep = Body(pl, "private static (StepStart outcome, string reason) PreparePlannedStep(");
        Program.Check(prep.Contains("if (CoveredTakeGate(server, player, st) || ChestStepGate(") && prep.Contains("CheckGoal(server, player, st, st.GoalCount);")
                      && Body(pl, "private static void StartNextStep(").Contains("SetGoalFrom(server, player, st, st.GoalCount, S.Plan.Source);")
                      && Body(pm, "private static void StartCurrentStep(").Contains("SetGoalFrom(server, player, st, st.GoalCount, S.Plan.Source);")
                      && Body(pm, "private static bool CoveredTakeGate(").Contains("if (S.Plan.HasNext) { AddEventRecord(EventRecord.CraftMaterialsCoveredPass("),
            "STK-cover the step start: a take with nothing left is passed over (CoveredTakeGate), any other step is checked and set with GoalCount");
    }


    // STK-store: an earlier store step of the plan into the chests a later take takes from supplies that take (the walk counts it) — no
    // preparation from another chest for that much; a store that puts in less leaves the take short of the rest, as before. The walk asks
    // PlanWorld.StoreFeeds (the game's: AIInventory.ChestWhere both ways, in PlanWorldNow); here a rule stands for it: a main-base store
    // ("base", "base:main", or a chest (2,3)/(5,5) of the main base) feeds a main-base take or the same chest; the outpost feeds nothing
    static bool MainBaseRule(string s, string t, string item)
    {
        bool mainChest(string x) => x == "chest:2,3" || x == "chest:5,5";
        bool mainStore = s == "base" || s == "base:main" || mainChest(s);
        return mainStore && (t == "base:main" || t == s);
    }
    public static void RunStore()
    {
        PlanWorld W(int bag, int outpost = 10) { var w = World(0, outpost); w.StoreFeeds = MainBaseRule; if (bag > 0) { w.BagMaterial["CopperBar"] = bag; w.BagTotal["CopperBar"] = bag; } return w; }
        List<PlanStep> P(string storeWhere, out PlanStep take, string takeWhere = "base:main")
        {
            take = new PlanStep("take", "CopperBar", 6, takeWhere);
            return new List<PlanStep> { new PlanStep("store", "CopperBar", 6, storeWhere), take, new PlanStep("craft", "CopperHelm", 1, Anvil) };
        }
        // the store fills the take whole (live #17: store CopperBar 6 base:main → take CopperBar 6 base:main)
        var f = AIPlanMaterials.Fill(P("base:main", out var take), W(6));
        Program.Check(!f.Inserted && !f.Before.Short && f.Covered.Count == 0 && AIPlanMaterials.LogLine(f) == "short: none" && take.GoalCount == 6,
            "STK-store a store into the take's own chests supplies it: no preparation from the outpost, no shortage: " + AIPlanMaterials.LogLine(f));
        // the store puts in only 4 (the bag held 4): the take is short of 2 and only those 2 come from the outpost
        var steps4 = P("base:main", out take); f = AIPlanMaterials.Fill(steps4, W(4));
        var q = new AIPlanQueue(); q.Set("llm:gemini#17", steps4);
        foreach (var ins in f.Inserts) q.InsertFill(f, ins.before, ins.steps);
        Program.Check(f.Inserts.Count == 1 && f.Inserts[0].steps[0].Text == "take CopperBar 2 chest:42,-25" && take.Covered == 2 && take.GoalCount == 4 && !f.After.Short
                      && AIPlanMaterials.LogLine(f).Contains("CopperBar need 6 have 4") && AIPlanMaterials.LogLine(f).Contains("fill=2 left=0"),
            "STK-store a store of 4 (the bag's) supplies 4; the outpost gives the 2 short and the take moves 4: " + AIPlanMaterials.LogLine(f));
        // the shortage words say the have count holds the store's share (not in the chests now): no outpost, 4 stored
        var w4 = W(4, 0); var short4 = AIPlanMaterials.Walk(P("base:main", out _), w4);
        string text4 = AIPlanMaterials.ShortText(short4);
        Program.Check(short4.Direct.Count >= 1 && short4.Direct[0].Have == 4 && short4.Direct[0].HaveText == "꺼낼 상자(where base:main); 앞 store 단계가 넣을 몫 4"
                      && text4.Contains("2단계 take CopperBar 6 base:main: 4/6 — 꺼낼 상자(where base:main); 앞 store 단계가 넣을 몫 4"),
            "STK-store the words of a part-supplied take say the 4 are the store's share, not the base chests': " + text4);
        // a store into the outpost (the rule: not the take's chests) supplies nothing: the preparation as before
        f = AIPlanMaterials.Fill(P("base:tile:42,-27", out take), W(6));
        Program.Check(f.Inserts.Count == 1 && f.Inserts[0].steps[0].Text == "take CopperBar 6 chest:42,-25" && take.Covered == 0,
            "STK-store by the rule a store into the outpost supplies no main-base take (preparation as before)");
        // differing wheres (live #16: store CopperBar 6 base → take CopperBar 6 base:main) — the rule decides; no rule (null): no store supplies
        f = AIPlanMaterials.Fill(P("base", out take), W(6));
        var wn = W(6); wn.StoreFeeds = null;
        var fn = AIPlanMaterials.Fill(P("base:main", out _), wn);
        Program.Check(!f.Inserted && !f.Before.Short && fn.Inserts.Count == 1,
            "STK-store 'base' into the main base feeds base:main by the rule; with no StoreFeeds a store supplies nothing (the walk never guesses)");
        // the places form of a chest ("chest:<ID>@x,y") is read as the executor reads it ("chest:x,y") before the rule is asked
        f = AIPlanMaterials.Fill(P("chest:InventoryChest@2,3", out take, "chest:InventoryChest@2,3"), W(6));
        var fb = AIPlanMaterials.Fill(P("chest:InventoryChest@2,3", out _), W(6));
        Program.Check(!f.Inserted && !f.Before.Short && !fb.Inserted && !fb.Before.Short,
            "STK-store a store and a take naming the chest in the places form (chest:InventoryChest@2,3) — the rule gets chest:2,3: the store supplies the same chest and base:main");
        // a named unseen chest counts an earlier store into it first: a later take of the main base does not count that store again
        var wu = W(0, 0); wu.Unseen.Add("5,5"); wu.BagMaterial["CopperBar"] = 6; wu.BagTotal["CopperBar"] = 6;
        var su = new List<PlanStep> { new PlanStep("store", "CopperBar", 6, "chest:5,5"), new PlanStep("take", "CopperBar", 6, "chest:5,5"), new PlanStep("take", "CopperBar", 6, "base:main") };
        var wu1 = AIPlanMaterials.Walk(su, wu);
        Program.Check(wu1.Direct.Count == 1 && wu1.Direct[0].Step == 2 && wu1.Direct[0].Missing == 6,
            "STK-store a store into an unseen named chest is the take of that chest's; the later base:main take is short of its 6 (not fed twice)");
        string pm = NoComments(Src("AIPlanner.Materials.cs"));
        Program.Check(pm.Contains("if (m != null && AIInventory.ChestWhere(server, player, storeWhere, m, ObjectID.None, true)) into.Add(m);")
                      && pm.Contains("f = into.Count > 0 && into.TrueForAll(m => AIInventory.ChestWhere(server, player, takeWhere, m, iid, false, visibleTiles, nowUnix));"),
            "STK-store the game side: a store feeds a take when every chest it may put into (ChestWhere, store) is one the take takes from (ChestWhere, take)");
    }
}
