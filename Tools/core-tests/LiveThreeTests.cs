// The observed target catalog (ExpeditionQuery), its dead ends and goal ways, and explicit host cancellation from the third
// live run. work/2026-11/2026-11-09-선택지정비-3차실기/analysis.md.
using System;
using System.Collections.Generic;
using System.IO;

public static class LiveThreeTests
{
    static Dictionary<string, string> Goal() => new Dictionary<string, string> { ["CopperOre"] = "목표 품목" };
    // the loop's catalog: thousands of remembered exploration ends to the west, two remembered goal ores behind tool-short
    // walls, one visible goal ore, a few dirt walls in the gather branch
    static void Fill(ExpeditionQuery q, int frontiers)
    {
        for (int i = 0; i < frontiers; i++)
        {
            int x = -120 + i % 100, y = -16 + i / 100;
            q.Add("frontier:" + x + "," + y, "travel", "dig", x, y, $"서쪽 기억한 탐색 끝 ({x},{y})");
        }
        q.Add("remember:43,42", "travel", "dig", 43, 42, "기억한 광석 CopperOre (43,42)");
        q.Add("remember:44,43", "travel", "dig", 44, 43, "기억한 광석 CopperOre (44,43)");
        q.Add("visible:61,3", "travel", "dig", 61, 3, "보이는 채집 대상 CopperOre (61,3)");
        for (int i = 0; i < 5; i++) q.Add("mine:" + i, "gather", "WallDirtBlock", 10 + i, 0, "흙벽 캐기");
        q.Add("explore:n", "travel", "explore", 0, 30, "탐험 출발 북");
    }

    public static void Run()
    {
        // the build's catalog: its owner, world and goal revision; stable keys, one target per key
        {
            var q = new ExpeditionQuery("m1", "w1", 7); Fill(q, 300);
            Program.Check(q.Owner == "m1" && q.World == "w1" && q.GoalRevision == 7 && q.Count == 300 + 3 + 5 + 1,
                "catalog: owner, world, goal revision and every observed target");
            q.Add("mine:0", "gather", "Wood", 99, 99, "다른 설명");
            var t = q.Find("mine:0");
            Program.Check(q.Count == 309 && t != null && t.Item == "WallDirtBlock" && t.X == 10 && q.Contains("visible:61,3") && !q.Contains("nope") && q.Find(null) == null,
                "catalog: a key already registered keeps its first target; Find / Contains read the keys");
            bool noKey = false, badBranch = false;
            try { q.Add("", "gather", "Wood", 0, 0, "x"); } catch (ArgumentException) { noKey = true; }
            try { q.Add("k", "menu", "Wood", 0, 0, "x"); } catch (ArgumentException) { badBranch = true; }
            Program.Check(noKey && badBranch, "catalog: a target needs its stable key and a gather / travel branch");
        }
        // A: known dead ends are left out of what may still be offered
        {
            var q = new ExpeditionQuery(); Fill(q, 300);
            var dead = new HashSet<string>(); foreach (var t in q.Targets) if (t.Key.StartsWith("frontier:")) dead.Add(t.Key);
            var q2 = new ExpeditionQuery(); Fill(q2, 300); q2.Excluded = k => dead.Contains(k);
            Program.Check(q2.OfferableCount == 3 + 5 + 1 && q.OfferableCount == q.Count && q2.Count == q.Count && q2.IsExcluded("frontier:-120,-16") && !q2.IsExcluded("remember:43,42") && !q2.IsExcluded(null),
                "A: the offerable count leaves out the dead ends; the catalog keeps them");
        }
        // A: the goal's items, their roles and the goal ways per branch, counting only offerable goal targets
        {
            var q = new ExpeditionQuery(); Fill(q, 50);
            Program.Check(!q.HasGoal && q.GoalItemOf(q.Find("remember:43,42")) == null, "A: no goal: no goal target");
            q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목", ["Wood"] = null, ["None"] = "x", [""] = "y" });
            Program.Check(q.HasGoal && q.GoalRole("CopperOre") == "목표 품목" && q.GoalRole("Wood") == "목표" && q.GoalRole("None") == null && q.GoalRole("WallDirtBlock") == null,
                "A: the goal roles (a role without a word is '목표'; None and empty items are no goal)");
            q.SetGoal(Goal());
            q.Excluded = k => k == "remember:43,42";
            Program.Check(q.GoalItemOf(q.Find("remember:44,43")) == "CopperOre" && q.GoalItemOf(q.Find("visible:61,3")) == "CopperOre"
                && q.GoalItemOf(q.Find("frontier:-120,-16")) == null && q.GoalItemOf(q.Find("mine:0")) == null,
                "A: a walk / dig label names its goal item; other targets lead to none");
            var ways = q.GoalWays("travel");
            Program.Check(ways.TryGetValue("CopperOre", out int n) && n == 2 && q.GoalWays("gather").Count == 0
                && q.GoalWays("travel", new HashSet<string> { "visible:61,3" })["CopperOre"] == 1,
                "A/B: goal ways per branch (travel 2 after the dead end, gather 0; skipped keys are not counted)");
            var none = new ExpeditionQuery(); Fill(none, 50); none.SetGoal(Goal());
            none.Excluded = k => k.StartsWith("remember:") || k.StartsWith("visible:");
            Program.Check(none.GoalWays("travel").Count == 0, "A: no goal way when every goal target is a known dead end");
            Program.Check(ExpeditionQuery.LabelItem("보이는 채집 대상 CopperOre (61,3)") == "CopperOre" && ExpeditionQuery.LabelItem("기억한 광석 TinOre (1,2)") == "TinOre"
                && ExpeditionQuery.LabelItem("서쪽 기억한 탐색 끝 (1,2)") == null && ExpeditionQuery.LabelItem(null) == null,
                "A: the item a walk / dig label names");
        }
        // 재실기 고칠 것 1: a target that is a direct choice now is hidden — no goal way
        {
            var q = new ExpeditionQuery(); q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
            q.Add("ore:1", "gather", "CopperOre", 1, 1, "구리", null); q.Add("ore:2", "gather", "CopperOre", 2, 1, "구리", null);
            q.Add("wood:1", "gather", "Wood", 5, 5, "나무", null);
            q.NotLeaf = k => k.StartsWith("ore:");   // the two CopperOre targets are direct choices now
            Program.Check(q.IsHidden("ore:1") && !q.IsHidden("wood:1") && !q.IsExcluded("ore:1") && q.GoalWays("gather").Count == 0 && q.OfferableCount == 3,
                "고칠 것 1: hidden targets are no goal ways (they stay offerable targets)");
        }
        // 재실기 고칠 것 2: a wall that is not a goal item is never a goal way
        {
            var q = new ExpeditionQuery(); q.SetGoal(new Dictionary<string, string> { ["Wood"] = "목표 품목" });
            q.Add("dig:60,-22", "travel", "dig", 60, -22, "보이는 벽 WallDirtBlock (60,-22)");
            q.Add("dig:61,3", "travel", "dig", 61, 3, "보이는 채집 대상 Wood (61,3)");
            Program.Check(ExpeditionQuery.LabelItem("보이는 벽 WallDirtBlock (60,-22)") == null && q.GoalWays("travel")["Wood"] == 1
                && q.GoalItemOf(q.Find("dig:60,-22")) == null, "고칠 것 2: a non-goal wall has no goal way");
        }
        // the loop's catalog (t1415-1479: 7849 remembered exploration ends): every target is kept; the goal ways found missing
        // leave the goal ways while the catalog and its count stay
        {
            var dead = new HashSet<string>();
            var q = new ExpeditionQuery(); Fill(q, 7849); q.SetGoal(Goal());
            q.Excluded = k => dead.Contains(k);
            int before = q.GoalWays("travel")["CopperOre"];
            foreach (var t in q.Targets) if (q.GoalItemOf(t) != null && t.Branch == "travel") dead.Add(t.Key);
            Program.Check(before == 3 && q.GoalWays("travel").Count == 0 && q.Count == 7849 + 9 && q.OfferableCount == 7849 + 6,
                $"loop catalog: the goal ways found missing are gone, the catalog keeps {q.Count} targets ({q.OfferableCount} offerable)");
        }
        // Pending main-goal deferred route scope in ExpeditionQuery
        {
            var empty = new ExpeditionQuery();
            empty.SetGoal(new Dictionary<string, string> { ["IronOre"] = "목표 품목" });
            Program.Check(!empty.HasPendingMainGoalTarget, "empty query has no pending main-goal target");

            var q = new ExpeditionQuery();
            q.SetGoal(new Dictionary<string, string>
            {
                ["IronOre"] = "목표 품목",
                ["Wood"] = "목표 재료",
                ["CopperOre"] = ExpeditionQuery.SecondaryGoalRole,
            });
            q.Add("dig:1,1", "travel", "dig", 1, 1, "기억한 광석 TinOre (1,1)");
            q.MarkDeferred("dig:1,1");
            q.Add("dig:2,2", "travel", "dig", 2, 2, "보이는 벽 WallDirtBlock (2,2)");
            q.MarkDeferred("dig:2,2");
            q.Add("mine:3,3", "gather", "IronOre", 3, 3, "보이는 철 벽"); // concrete gather row (not deferred)
            q.Add("dig:4,4", "travel", "dig", 4, 4, "기억한 광석 CopperOre (4,4)");
            q.MarkDeferred("dig:4,4");
            Program.Check(!q.HasPendingMainGoalTarget && !q.IsMainGoal(q.Find("dig:4,4")),
                "unrelated ore, non-goal wall, concrete gather row and secondary goal do not pend");

            q.Add("dig:5,5", "travel", "dig", 5, 5, "기억한 광석 IronOre (5,5)");
            q.MarkDeferred("dig:5,5");
            q.Add("dig:6,6", "travel", "dig", 6, 6, "보이는 채집 대상 Wood (6,6)");
            q.MarkDeferred("dig:6,6");
            Program.Check(q.HasPendingMainGoalTarget && q.IsMainGoal(q.Find("dig:5,5")) && q.IsMainGoal(q.Find("dig:6,6")),
                "unevaluated deferred main-goal item or material pends");

            // Failed evaluation removes the route from pending immediately.
            q.ClearDeferred("dig:5,5");
            Program.Check(q.HasPendingMainGoalTarget && !q.IsPendingMainGoal("dig:5,5"),
                "clearing a failed route leaves remaining unevaluated main-goal target pending");

            q.Excluded = k => k == "dig:6,6";
            Program.Check(!q.HasPendingMainGoalTarget, "excluded main-goal target stops pending");

            // Evaluated-found route stays pending when it survives as a live browse leaf, and drops when not a leaf.
            q.Add("dig:7,7", "travel", "dig", 7, 7, "기억한 광석 IronOre (7,7)");
            q.MarkDeferred("dig:7,7");
            q.MarkEvaluatedFound("dig:7,7");
            var droppedKeys = new List<string>();
            q.SettleEvaluated(new HashSet<string> { "dig:7,7" }, k => droppedKeys.Add(k));
            Program.Check(q.HasPendingMainGoalTarget && droppedKeys.Count == 0,
                "evaluated main-goal route surviving as a live browse leaf stays pending");

            q.MarkEvaluatedFound("dig:7,7");
            q.SettleEvaluated(new HashSet<string>(), k => droppedKeys.Add(k));
            Program.Check(!q.HasPendingMainGoalTarget && droppedKeys.Count == 1 && droppedKeys[0] == "dig:7,7",
                "evaluated main-goal route missing from live browse leaves leaves pending and notifies drop");

            // Direct-choice NotLeaf does not pend.
            q.Add("dig:8,8", "travel", "dig", 8, 8, "기억한 광석 IronOre (8,8)");
            q.MarkDeferred("dig:8,8");
            q.NotLeaf = k => k == "dig:8,8";
            Program.Check(!q.HasPendingMainGoalTarget, "direct-choice main-goal target (NotLeaf) does not pend");

            // Pending main-goal routes sort ahead of closer secondary-goal and non-pending (veinTaken) routes.
            var pq = new ExpeditionQuery();
            pq.SetGoal(new Dictionary<string, string>
            {
                ["IronOre"] = "목표 품목",
                ["CopperOre"] = ExpeditionQuery.SecondaryGoalRole,
            });
            var routes = new List<(string key, int distSq)>();
            for (int i = 1; i <= 4; i++)
            {
                string k = $"dig:{i},0";
                pq.Add(k, "travel", "dig", i, 0, $"기억한 광석 CopperOre ({i},0)");
                pq.MarkDeferred(k);
                routes.Add((k, i * i));
            }
            pq.Add("dig:2,1", "travel", "dig", 2, 1, "기억한 광석 IronOre (2,1)"); // veinTaken: not marked pending
            routes.Add(("dig:2,1", 5));
            pq.Add("dig:50,0", "travel", "dig", 50, 0, "기억한 광석 IronOre (50,0)");
            pq.MarkDeferred("dig:50,0");
            routes.Add(("dig:50,0", 2500));
            routes.Sort((a, b) =>
            {
                bool pa = pq.IsPendingMainGoal(a.key), pb = pq.IsPendingMainGoal(b.key);
                return pa != pb ? (pa ? -1 : 1) : a.distSq.CompareTo(b.distSq);
            });
            Program.Check(routes[0].key == "dig:50,0" && pq.IsPendingMainGoal("dig:50,0") && !pq.IsPendingMainGoal("dig:2,1"),
                "pending main-goal route sorts ahead of closer secondary goals and non-pending vein tiles");

            // Mixed ore-wall target selection preserves the matched main or secondary goal item.
            string wMainWall = AIFieldChoices.PickWallTarget("WallDirtBlock", "CopperOre", true, true, false, false, true, out bool isOre1);
            string wMainOre = AIFieldChoices.PickWallTarget("WallDirtBlock", "CopperOre", true, false, true, true, false, out bool isOre2);
            string wExtraWall = AIFieldChoices.PickWallTarget("WallDirtBlock", "CopperOre", true, false, false, true, false, out bool isOre3);
            string wNone = AIFieldChoices.PickWallTarget("WallDirtBlock", "CopperOre", true, false, false, false, false, out bool isOre4);
            var mq = new ExpeditionQuery();
            mq.SetGoal(new Dictionary<string, string> { ["WallDirtBlock"] = "목표 품목", ["CopperOre"] = ExpeditionQuery.SecondaryGoalRole });
            mq.Add("dig:3,4", "travel", "dig", 3, 4, $"보이는 채집 대상 {wMainWall} (3,4)");
            mq.MarkDeferred("dig:3,4");
            bool mixedPends = mq.HasPendingMainGoalTarget && mq.IsMainGoal(mq.Find("dig:3,4"));
            mq.ClearDeferred("dig:3,4");
            Program.Check(wMainWall == "WallDirtBlock" && !isOre1 && wMainOre == "CopperOre" && isOre2
                && wExtraWall == "WallDirtBlock" && !isOre3 && wNone == "CopperOre" && isOre4
                && mixedPends && !mq.HasPendingMainGoalTarget,
                "mixed ore-wall preserves matched main/secondary goal item for label and pending scope");
        }
        // runtime wiring (source checks; behaviour of the runtime parts: execution-tests)
        string scripts = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts");
        string exp = File.ReadAllText(Path.Combine(scripts, "AIExpedition.cs")).Replace("\r\n", "\n");
        string cand = Repo.Read(Path.Combine(scripts, "AIBrain.Candidates.cs")).Replace("\r\n", "\n");
        string cycle = File.ReadAllText(Path.Combine(scripts, "AIBrain.Loop.Cycle.cs")).Replace("\r\n", "\n");
        string stepScript = File.ReadAllText(Path.Combine(scripts, "AIBrain.StepScript.cs")).Replace("\r\n", "\n");
        string brain = File.ReadAllText(Path.Combine(scripts, "AIBrain.cs")).Replace("\r\n", "\n");
        string goals = File.ReadAllText(Path.Combine(scripts, "AIGoals.cs")).Replace("\r\n", "\n");
        string cmds = File.ReadAllText(Path.Combine(scripts, "AIBody.Commands.cs")).Replace("\r\n", "\n");
        Program.Check(cand.Contains("if (pending) query.MarkDeferred(key);")
            && cand.Contains("cands.Sort(CompareGoalRoute);")
            && cand.Contains("near.Sort(CompareGoalRoute);")
            && cand.Contains("if (says == WayPlanSays.None) query.ClearDeferred(route.Key);")
            && cand.Contains("else query.MarkEvaluatedFound(route.Key);")
            && cand.Contains("pending: !veinTaken")
            && exp.Contains("query.SettleEvaluated(leafKeys,")
            && exp.Contains("WayNotes.UntilSay(rec.Reason, float.PositiveInfinity)")
            && cycle.Contains("AIFieldChoices.GoalItemGathered(Goal.kind) && (_building?.Query?.HasPendingMainGoalTarget ?? false)")
            && stepScript.Contains("CraftScriptInCharge && Goal.kind == GoalKind.Cook"),
            "deferred route pending/priority/settle, stable excluded-goal text and cook after-build suppression are wired");
        Program.Check(exp.Contains("q.Excluded = key => s.NotedThisBuild.Contains(key) || q.Find(key) is ExpeditionTarget t && s.OutTiles.Contains((t.X, t.Y));") && exp.Contains("s.OutTiles = AIWayLayer.Memory.PlanNoneTiles(alsoTrip: true); s.NotedThisBuild.Clear();") && cand.Contains("AIExpedition.RouteResult(route.Key, says, why, route.Target.x, route.Target.y,") && cand.Contains("var says = AIWayLayer.Memory.PlanResult(route.Target, plan, route.Key, ref why);")
            && cand.Contains("query.SetGoal(GoalRoles());") && cand.Contains("!AIExpedition.PlanCached(r.Key)") && !cand.Contains("ForgetUnreachable"),
            "A + 검수 1·3: dead ends are remembered with where and with which damage they were planned, planned ways are cached; the goal is given to the query");
        Program.Check(cand.Contains("toolRed = MinRed(toolRed, AIExpedition.ExcludedToolRed(query));") && cand.Contains("string xn = AIExpedition.ExcludedGoalNote(query);"),
            "검수 4: a left-out goal way keeps its blocked fact and its tool-short reduction");
        string planner = File.ReadAllText(Path.Combine(scripts, "AIPlanner.cs")).Replace("\r\n", "\n");
        Program.Check(planner.Contains("AIExpedition.UpperAnswered(_reqReport);")
            && RoslynRules.HasCall(RoslynRules.FindMethod(RoslynRules.Parse("AIExpedition.cs"), "UpperAnswered", "AIExpedition"), "AIBaseWidenRun.UpperAnswered")
            && RoslynRules.HasCall(RoslynRules.FindMethod(RoslynRules.Parse("AIExpedition.cs"), "UpperAnswered", "AIExpedition"), "AIFirstRepair.Answered"),
            "upper answers still settle the base widening and the first repair station wait");
        Program.Check(cand.Contains("string label = t.goal ? $\"보이는 채집 대상 {t.what}\" : $\"보이는 벽 {t.what}\";") && cand.Contains("Goal = t.goal, Main = t.main, GoalWord = goalWord }") && cand.Contains("targetLabel = label, progress = route.Main });") && cand.Contains("digOre.Add((d, w.p, what, isMatch || extraMatch, isMatch, isOre));"),
            "재실기 고칠 것 2: only a goal item's wall is labelled and counted as a goal dig target");
        Program.Check(cand.Contains("bool extraObj = extraWall.Contains(obj.ToString());")
            && cand.Contains("bool extraOre = ore != ObjectID.None && extraWall.Contains(ore.ToString());")
            && cand.Contains("ObjectID what = AIFieldChoices.PickWallTarget(obj, ore, ore != ObjectID.None, objMatch, oreMatch, extraObj, extraOre, out bool isOre);")
            && cand.Contains("string goalWord = t.main ? $\"보이는 목표 {kindWord}\" : t.goal ? $\"보이는 보조 목표 {kindWord}\" : \"\";") && cand.Contains("Goal = t.goal, Main = t.main, GoalWord = goalWord }") && cand.Contains("targetLabel = label, progress = route.Main });"),
            "재실기 확인 G2: an unfilled secondary goal's wall is a goal dig target (its own words); progress stays the step's item; the header says ore or wall");
        string fzReport = File.ReadAllText(Path.Combine(scripts, "Core", "AIReportFourZone.cs")).Replace("\r\n", "\n");
        Program.Check(fzReport.Contains("r.SameAgain && r.By == EndBy.Replace && myDecisionReport > 0 && r.Answer == myDecisionReport && !r.CountChanged"), "재실기 확인 S2: SameAgain replacement is filtered only when replaced by the same decision without count change");
        Program.Check(fzReport.Contains("\\\"goal_now\\\":") && fzReport.Contains("step_end"), "재실기 작은 것: the 4-zone report carries state.work.goal_now and timeline step_end");
        Program.Check(brain.Contains("_needCall = false; _needReason = \"\"; _treeStepNext = false;") && goals.Contains("AIBrain.DropOwedCall(\"/ai goal 없음\");") && cmds.Contains("AIBrain.DropOwedCall(\"/ai stop\");"),
            "고칠 것 (#417): goal none and /ai stop drop the owed call");
    }
}
