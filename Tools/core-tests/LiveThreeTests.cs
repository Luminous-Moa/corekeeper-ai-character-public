// 3차 실기 (2026-11-09, live3-20261109 8b928fd1) fixes: the gather/move list loop at t1415-1479 (A list structure, B F1
// fit, C repeat guard, D re-plan facts), the owed call after "goal none" (#417, runtime: execution-tests / source), the
// older-results cut with nested parentheses (#313), the short move's planned tiles. Analysis:
// work/2026-11/2026-11-09-선택지정비-3차실기/analysis.md.
using System;
using System.Collections.Generic;
using System.IO;

public static class LiveThreeTests
{
    static ExpeditionCursor Open(string branch = "", string item = "")
    {
        var c = new ExpeditionCursor();
        c.Apply(new ExpeditionNav { Op = "open" });
        if (branch != "") c.Apply(new ExpeditionNav { Op = "branch", Value = branch });
        if (item != "") c.Apply(new ExpeditionNav { Op = "item", Value = item });
        return c;
    }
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
        // A: known dead ends are left out before the split; a list of only dead ends shows no range
        {
            var q = new ExpeditionQuery(Open("travel", "dig")); Fill(q, 300);
            q.Seal(128);
            int ranges = 0; foreach (var e in q.Entries) if (e.Op == "range") ranges++;
            Program.Check(ranges == 2, "A: 303 dig targets split into two ranges");
            Program.Check(q.Entries[0].Text.Contains("그 안: ") && q.Entries[0].Text.Contains("탐색 끝"), "A: a range says what it holds (kinds by count): " + q.Entries[0].Text);
            var dead = new HashSet<string>(); foreach (var t in q.Targets) if (t.Key.StartsWith("frontier:")) dead.Add(t.Key);
            var q2 = new ExpeditionQuery(Open("travel", "dig")); Fill(q2, 300); q2.Excluded = k => dead.Contains(k);
            q2.Seal(128);
            int leaves = 0, r2 = 0; foreach (var e in q2.Entries) { if (e.Target != null) leaves++; if (e.Op == "range") r2++; }
            Program.Check(r2 == 0 && leaves == 3, $"A: with the 300 dead ends known only the 3 others are leaves (leaves {leaves}, ranges {r2})");
            Program.Check(q2.OfferableCount == 3 + 5 + 1 && q.OfferableCount == q.Count, "A: offerable count leaves out the dead ends");
        }
        // A: the goal row at the front of the travel branch, counting only offerable goal targets
        {
            var q = new ExpeditionQuery(Open("travel")); Fill(q, 50); q.SetGoal(Goal());
            q.Excluded = k => k == "remember:43,42";
            q.Seal(128);
            var first = q.Entries.Count > 0 ? q.Entries[0] : null;
            Program.Check(first != null && first.Op == "item" && first.Value == ExpeditionQuery.GoalRowPrefix + "CopperOre"
                && first.Text.StartsWith("목표 품목 CopperOre 쪽으로 가는 길 2곳 살펴보기") && first.Text.Contains("기억한 광석 CopperOre 1") && first.Text.Contains("보이는 대상 CopperOre 1"),
                "A: the travel branch starts with the goal row of its offerable goal targets: " + first?.Text);
            var g = new ExpeditionQuery(Open("travel", ExpeditionQuery.GoalRowPrefix + "CopperOre")); Fill(g, 50); g.SetGoal(Goal());
            g.Excluded = k => k == "remember:43,42";
            g.Seal(128);
            var keys = new List<string>(); foreach (var e in g.Entries) if (e.Target != null) keys.Add(e.Target.Key);
            Program.Check(keys.Count == 2 && keys.Contains("remember:44,43") && keys.Contains("visible:61,3"), "A: the goal row opens to the goal targets only: " + string.Join(",", keys));
            var ways = q.GoalWays("travel");
            Program.Check(ways.TryGetValue("CopperOre", out int n) && n == 2 && q.GoalWays("gather").Count == 0, "A/B: goal ways per branch (travel 2, gather 0)");
            var none = new ExpeditionQuery(Open("travel")); Fill(none, 50); none.SetGoal(Goal());
            none.Excluded = k => k.StartsWith("remember:") || k.StartsWith("visible:");
            none.Seal(128);
            Program.Check(!new List<ExpeditionBrowseEntry>(none.Entries).Exists(e => e.Value != null && e.Value.StartsWith(ExpeditionQuery.GoalRowPrefix)) && none.GoalWays("travel").Count == 0,
                "A: no goal row when every goal target is a known dead end");
            Program.Check(ExpeditionQuery.LabelItem("보이는 채집 대상 CopperOre (61,3)") == "CopperOre" && ExpeditionQuery.LabelItem("서쪽 기억한 탐색 끝 (1,2)") == null,
                "A: the item a walk / dig label names");
        }
        // B, C: the look memory
        {
            var m = new ExpeditionBrowseMemory();
            m.Opened(0f, "sig"); m.NoteGoalWays("visible:61,3"); m.SawGoal(); m.Closed(1f);
            Program.Check(m.GoalLookedAndLeft("visible:61,3") && !m.GoalLookedAndLeft("remember:44,43|visible:61,3"),
                "B: a look that showed the goal way and closed empty is 'left' until the goal ways change");
            var m2 = new ExpeditionBrowseMemory();
            m2.Opened(0f, "sig"); m2.NoteGoalWays("visible:61,3"); m2.Closed(1f);
            Program.Check(!m2.GoalLookedAndLeft("visible:61,3"), "B: a look that never reached the goal way does not count as left");
            var r = new ExpeditionBrowseMemory();
            for (int i = 0; i < 2; i++) { r.Opened(i, "s"); r.Closed(i + 0.5f); }
            Program.Check(!r.Repeated && r.EmptyCloses == 2, "C: two empty looks are not yet a repeat");
            r.Opened(3, "s"); r.Closed(3.5f);
            Program.Check(r.Repeated, "C: the third empty look in a row with no body action is a repeat");
            r.BodyAction();
            Program.Check(!r.Repeated && r.EmptyCloses == 0, "C: a chosen action starts the count over");
            r.Opened(4, "s"); r.Used(); r.Closed(5);
            Program.Check(r.EmptyCloses == 0, "C: a look in which something was chosen is no empty look");
            r.Opened(6, "s"); r.Saw("통로·목적지 갈래(목표 CopperOre 쪽으로 가는 길·벽을 캐며 가는 길)"); r.Closed(7);
            Program.Check(r.LastLook(10f).Contains("고른 것 없이 닫음") && r.LastLook(10f).StartsWith("3초 전"), "C/D: the last look in words: " + r.LastLook(10f));
        }
        // D: the re-plan reason is never empty (보고 #22~#25 "행동 판단기가 재계획 요청:  /  / ")
        {
            string ways = AIStallText.GoalWays(new List<(string, string, int, int, int)> { ("CopperOre", "목표 품목", 0, 0, 3) });
            string t = AIStallText.Replan(" /  / ", ways, "기억한 광석 (43,42): 도구 부족 벽 43개", "3초 전 통로·목적지 갈래 — 고른 것 없이 닫음");
            Program.Check(t.StartsWith("행동 판단기가 재계획 요청: 목표 길 CopperOre(목표 품목): 바로 고를 수 있는 선택지 0개, 채집·이동 목록 안 0곳(길 없음으로 확인된 3곳 뺌)")
                && t.Contains("갈 수 없는 대상: 기억한 광석") && !t.Contains("장비:") && t.Contains("최근 채집·이동 목록 살펴보기: ") && !t.Contains(" /  / "),
                "D: a blank observation gives way to the facts, the gear is left to me.gear: " + t);
            Program.Check(AIStallText.Replan("", "", "", "") == "행동 판단기가 재계획 요청: 목표 대상 정보 없음", "D: even with nothing known the reason says so");
            Program.Check(AIStallText.Replan("완료 조건 미충족 / 막힘 X / ", AIStallText.NoGoalItems, "", "").Contains("완료 조건 미충족 / 막힘 X"), "D: a real observation stays first");
            string stall = AIStallText.ListStall(3, ways, "", "1초 전 채집 갈래 — 고른 것 없이 닫음");
            Program.Check(stall.StartsWith("채집·이동 목록을 몸 행동 없이 3번 열고 고른 것 없이 닫음(같은 목표). 목록 내용이 바뀔 때까지(새 목표 길, 6칸 넘게 이동, 장비·채굴 피해 변화, 목표 변경)") && stall.Contains("목록 안 0곳") && !stall.Contains("장비:"), "C: the stall report's facts (no gear line): " + stall);
            Program.Check(AIStallText.GoalWays(null) == "이 목표에는 모을 품목이 없음(채집 목표가 아님)" && AIStallText.Replan("", AIStallText.GoalWays(new List<(string, string, int, int, int)>()), "", "").EndsWith("이 목표에는 모을 품목이 없음(채집 목표가 아님)"),
                "보고 글: a goal with no item to gather says it is no gather goal");
            // 검수 고칠 것 5: each goal item under its own name and word
            string two = AIStallText.GoalWays(new List<(string, string, int, int, int)> { ("CopperOre", "목표 품목", 0, 0, 0), ("TinOre", "보조 목표", 1, 5, 0) });
            Program.Check(two == "목표 길 CopperOre(목표 품목): 바로 고를 수 있는 선택지 0개, 채집·이동 목록 안 0곳; TinOre(보조 목표): 바로 고를 수 있는 선택지 1개, 채집·이동 목록 안 5곳",
                "고칠 것 5: a secondary goal's ways are not counted under the goal item: " + two);
            // 검수 작은 것 d: blank parts dropped, the blocked facts not twice, a bounded length
            Program.Check(AIStallText.Clean("X /  / ") == "X" && AIStallText.Clean(" /  / ") == "", "작은 것 d: the observation's blank parts are dropped");
            string dup = AIStallText.Replan("목표 진척 후보 없음: 기억한 광석 (43,42): 도구 부족", AIStallText.NoGoalItems, "기억한 광석 (43,42): 도구 부족", "");
            Program.Check(!dup.Contains("갈 수 없는 대상:"), "작은 것 d: blocked facts already in the observation are not repeated");
            Program.Check(AIStallText.Replan(new string('가', 3000), AIStallText.NoGoalItems, "", "").Length <= "행동 판단기가 재계획 요청: ".Length + AIStallText.MaxChars + 1, "작은 것 d: the reason is bounded");
        }
        // A: the list-open facts state one fact across the branches (#338 c5)
        {
            var inside = new List<(string, int)> { ("WallDirtBlock", 23), ("WallTurfBlock", 33) };
            Program.Check(AIChoiceTails.ListPeek(inside, "CopperOre") == " 목록 안(마지막 현장 관측): WallDirtBlock 23곳, WallTurfBlock 33곳 (목표 CopperOre 없음).",
                "A: no goal target in any branch: '없음'");
            Program.Check(AIChoiceTails.ListPeek(inside, "CopperOre", 2) == " 목록 안(마지막 현장 관측): WallDirtBlock 23곳, WallTurfBlock 33곳 (목표 CopperOre: 채집 갈래 0곳, 통로 갈래에서 캐며 가는 길 2곳).",
                "A: goal ways in the travel branch are counted with the gather branch");
            Program.Check(AIChoiceTails.ListPeek(new List<(string, int)>(), "CopperOre", 1).Contains("채집 대상 없음 (목표 CopperOre: 채집 갈래 0곳, 통로 갈래에서 캐며 가는 길 1곳)"),
                "A: travel goal ways are said also when the gather branch is empty");
            Program.Check(AIChoiceTails.ListPeek(new List<(string, int)>(), "CopperOre", 0) == "", "A: nothing to say: no tail");
        }
        // 고칠 것: the older-results part with nested parentheses (#313)
        {
            string line = "최근 결과: (그 앞 167건: 기다리기(호스트 곁) 40, 캐기 3) / 캐기 성공, 기다리기";
            Program.Check(AIChoiceTails.DropOlderResults(line) == "최근 결과: 캐기 성공, 기다리기", "고칠 것: the older results end at their matching parenthesis: " + AIChoiceTails.DropOlderResults(line));
            string cut = AIChoiceTails.Cut("목표: CopperOre(…) 20개\n" + line + "\n다른 줄");
            Program.Check(cut == "목표: CopperOre(…) 20개\n최근 결과: 캐기 성공, 기다리기\n다른 줄", "고칠 것: T_cut leaves no older-results part");
            Program.Check(AIChoiceTails.DropOlderResults("최근 결과: 캐기 성공") == "최근 결과: 캐기 성공" && AIChoiceTails.DropOlderResults("최근 결과: (그 앞 2건: 끝 안 남") == "최근 결과: (그 앞 2건: 끝 안 남",
                "고칠 것: lines without the part, or unbalanced, stay as they are");
        }
        // 작은 것: the short move's tiles at the choice vs from the place it started
        {
            Program.Check(AIStepReach.PlannedLabel("적 기준 왼쪽 2칸", 7.32f) == "적 기준 왼쪽 2칸(고를 때 자리 기준; 고른 뒤 몸이 움직여 출발 자리에서는 도착지까지 7.3칸)",
                "작은 것: a short move that starts away from its choice place says both distances");
            Program.Check(AIStepReach.PlannedLabel("적 기준 왼쪽 2칸", 2.19f) == "적 기준 왼쪽 2칸", "작은 것: within half a tile the label stays");
        }
        // 검수 작은 것 f, i
        {
            var q = new ExpeditionQuery(Open("travel", "dig")); Fill(q, 130);
            q.Seal(128);
            bool split1 = new List<ExpeditionBrowseEntry>(q.Entries).TrueForAll(e => e.Op == "range");
            var dead = new HashSet<string> { "frontier:-120,-16", "frontier:-119,-16", "frontier:-118,-16", "frontier:-117,-16", "frontier:-116,-16", "frontier:-115,-16" };
            q.Excluded = k => dead.Contains(k);
            q.Seal(128);
            Program.Check(split1 && new List<ExpeditionBrowseEntry>(q.Entries).TrueForAll(e => e.Op == "range"), "작은 것 f: a level split in the first seal stays split when dead ends bring it under the limit");
            var g = new ExpeditionQuery(Open("gather")); g.SetGoal(new Dictionary<string, string> { ["WallDirtBlock"] = "목표 품목" });
            for (int i = 0; i < 200; i++) g.Add("it:" + i, "gather", "Item" + (i % 150), i, 0, "x");
            for (int i = 0; i < 7; i++) g.Add("dirt:" + i, "gather", "WallDirtBlock", 300 + i, 0, "흙");
            g.Seal(100);
            var first = new List<ExpeditionBrowseEntry>(g.Entries).Find(e => e.Op == "range");
            Program.Check(first != null && first.Text.Contains("목표 대상 7개") && first.Text.Contains("WallDirtBlock 7"), "작은 것 i: an item-row range counts the targets of its rows: " + first?.Text);
        }
        // 재실기 고칠 것 1: rows count what the leaf step would show; empty steps and walking without a leaf
        {
            var q = new ExpeditionQuery(Open("gather")); q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
            q.Add("ore:1", "gather", "CopperOre", 1, 1, "구리", null); q.Add("ore:2", "gather", "CopperOre", 2, 1, "구리", null);
            q.Add("wood:1", "gather", "Wood", 5, 5, "나무", null);
            q.NotLeaf = k => k.StartsWith("ore:");   // the two CopperOre targets are direct choices now
            q.Seal(128);
            var rows = new List<ExpeditionBrowseEntry>(q.Entries);
            Program.Check(!rows.Exists(e => e.Value == "CopperOre") && rows.Exists(e => e.Value == "Wood") && q.BranchCount("gather") == 1 && q.BranchCount("travel") == 0,
                "고칠 것 1: an item row whose targets the leaf step would not show is not offered; branch counts use the same rule");
            Program.Check(q.GoalWays("gather").Count == 0, "고칠 것 1: hidden targets are no goal ways");
            var m = new ExpeditionBrowseMemory(); m.Opened(0f, "s");
            bool closeNow = false;
            closeNow |= m.Navigated("travel", true); closeNow |= m.Navigated("dig", true);
            for (int i = 0; i < 6; i++) closeNow |= m.Navigated("r" + i, true);
            Program.Check(!closeNow && m.NavsWithoutLeaf == 0, "고칠 것 1: eight first steps down into new levels do not count (a large list)");
            m.SawEmptyStep();
            bool c1 = m.Navigated("root", false);
            Program.Check(!c1 && m.EmptyCloses == 1 && m.NavsWithoutLeaf == 1, "고칠 것 1: leaving an empty step counts as an empty look");
            bool closeAt6 = false; int n = 1;
            while (!closeAt6 && n < 10) { closeAt6 = m.Navigated(n % 2 == 0 ? "root" : "travel", n % 2 == 1); n++; }
            Program.Check(closeAt6 && n == ListBrowseMemory.MaxNavsWithoutLeaf, "고칠 것 1: the sixth navigation without a leaf (root, down into a seen level) asks to close: " + n);
            m.Used();
            Program.Check(m.NavsWithoutLeaf == 0, "고칠 것 1: choosing a leaf starts the count over");
        }
        // 재실기 고칠 것 2: a wall that is not a goal item is never a goal way
        {
            var q = new ExpeditionQuery(Open("travel")); q.SetGoal(new Dictionary<string, string> { ["Wood"] = "목표 품목" });
            q.Add("dig:60,-22", "travel", "dig", 60, -22, "보이는 벽 WallDirtBlock (60,-22)");
            q.Add("dig:61,3", "travel", "dig", 61, 3, "보이는 채집 대상 Wood (61,3)");
            q.Seal(128);
            Program.Check(ExpeditionQuery.LabelItem("보이는 벽 WallDirtBlock (60,-22)") == null && q.GoalWays("travel")["Wood"] == 1
                && ExpeditionQuery.KindOf(q.Find("dig:60,-22")) == "보이는 벽(목표 품목 아님)", "고칠 것 2: a non-goal wall has its own kind and no goal way");
        }
        // the loop replayed offline (t1415-1479): a model that always takes the first navigation option. Before the fix the
        // list was opened, walked down by first halves to a range of dead ends and closed again for 64 s; now a reached
        // range of dead ends leaves the list, the goal row disappears once its targets are known dead ends, and the third
        // empty look in a row holds the list.
        LoopReplay();
        // runtime wiring (source checks; behaviour of the runtime parts: execution-tests)
        string scripts = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts");
        string exp = File.ReadAllText(Path.Combine(scripts, "AIExpedition.cs")).Replace("\r\n", "\n");
        string cand = Repo.Read(Path.Combine(scripts, "AIBrain.Candidates.cs")).Replace("\r\n", "\n");
        string loop = Repo.Read(Path.Combine(scripts, "AIBrain.Loop.cs")).Replace("\r\n", "\n");
        string brain = File.ReadAllText(Path.Combine(scripts, "AIBrain.cs")).Replace("\r\n", "\n");
        string goals = File.ReadAllText(Path.Combine(scripts, "AIGoals.cs")).Replace("\r\n", "\n");
        string cmds = File.ReadAllText(Path.Combine(scripts, "AIBody.Commands.cs")).Replace("\r\n", "\n");
        Program.Check(exp.Contains("q.Excluded = key => s.NotedThisBuild.Contains(key) || q.Find(key) is ExpeditionTarget t && s.OutTiles.Contains((t.X, t.Y));") && exp.Contains("s.OutTiles = AIWayLayer.Memory.PlanNoneTiles(alsoTrip: true); s.NotedThisBuild.Clear();") && cand.Contains("AIExpedition.RouteResult(route.Key, says, why, route.Target.x, route.Target.y,") && cand.Contains("var says = AIWayLayer.Memory.PlanResult(route.Target, plan, route.Key, ref why);")
            && cand.Contains("query.SetGoal(GoalRoles());") && cand.Contains("!AIExpedition.PlanCached(r.Key)") && !cand.Contains("ForgetUnreachable"),
            "A + 검수 1·3: dead ends are remembered with where and with which damage they were planned, planned ways are cached; the goal is given to the query");
        Program.Check(cand.Contains("toolRed = MinRed(toolRed, AIExpedition.ExcludedToolRed(query));") && cand.Contains("string xn = AIExpedition.ExcludedGoalNote(query);"),
            "검수 4: a left-out goal way keeps its blocked fact and its tool-short reduction");
        Program.Check(exp.Contains("string release = ListHoldRelease(") && exp.Contains("AIGoals.Goal.IsReal && AIPlanner.IsWatching && s.Ledger.ShouldReport(\"list-stall:\""),
            "C + 검수 2: the hold is released by content, the report once per facts while a goal is watched (behaviour: execution-tests ListStallFlowTests)");
        string planner = File.ReadAllText(Path.Combine(scripts, "AIPlanner.cs")).Replace("\r\n", "\n");
        Program.Check(planner.Contains("PlanReply reply, float secs)\n    {\n        AIExpedition.UpperAnswered(_reqReport);") && exp.Contains("if (heldFor >= HoldMaxSeconds) return"),
            "재확인 R1: any upper answer to the report carrying the stall, or 90 s, ends the hold (behaviour: execution-tests)");
        Program.Check(cand.Contains("string label = t.goal ? $\"보이는 채집 대상 {t.what}\" : $\"보이는 벽 {t.what}\";") && cand.Contains("progress = t.main,") && cand.Contains("isMatch || extraMatch, isMatch, ore != ObjectID.None));"),
            "재실기 고칠 것 2: only a goal item's wall is labelled and counted as a goal dig target");
        Program.Check(cand.Contains("bool extraMatch = extraWall.Contains(obj.ToString()) || ore != ObjectID.None && extraWall.Contains(ore.ToString());")
            && cand.Contains("digOre.Add((d, w.p, ore != ObjectID.None ? ore : obj, isMatch || extraMatch, isMatch, ore != ObjectID.None));")
            && cand.Contains("string goalWord = t.main ? $\"보이는 목표 {kindWord}\" : t.goal ? $\"보이는 보조 목표 {kindWord}\" : \"\";") && cand.Contains("progress = t.main,"),
            "재실기 확인 G2: an unfilled secondary goal's wall is a goal dig target (its own words); progress stays the step's item; the header says ore or wall");
        string report = File.ReadAllText(Path.Combine(scripts, "Core", "AIReportGoal.cs")).Replace("\r\n", "\n");   // 프롬프트 구조 2단계: goal / last_ended drawn by Core/AIReportGoal.Head
        Program.Check(report.Contains("!(last.SameAgain && last.Source == g.Source && last.At >= g.StartTime)"), "재실기 확인 S2: last_ended also when the same goal was set again after it ended (프롬프트 구조 2단계 S2b: hidden only for the same goal received again by the same source in its frame — values, not the words)");
        Program.Check(report.Contains("\\\"now\\\":true") && report.Contains("\\\"last_ended\\\":"), "재실기 작은 것: the report's goal carries the running goal, the last ended one is last_ended");
        Program.Check(loop.Contains("reason = AIStallText.Replan(AIGoals.Observation, AIExpedition.GoalWaysText(), _blockNote, AIExpedition.LastLookText());") && !loop.Contains("AIStallText.Replan(AIGoals.Observation, AIExpedition.GoalWaysText(), _blockNote, AIPlanReport.GearLine"),
            "D: request_plan sends the facts (the gear only in me.gear)");
        Program.Check(brain.Contains("_needCall = false; _needReason = \"\"; _treeStepNext = false;") && goals.Contains("AIBrain.DropOwedCall(\"/ai goal 없음\");") && cmds.Contains("AIBrain.DropOwedCall(\"/ai stop\");"),
            "고칠 것 (#417): goal none and /ai stop drop the owed call and close the lists");
    }

    static void LoopReplay()
    {
        var dead = new Dictionary<string, bool>();   // key -> planned and found missing (the runtime's Unreachable)
        var memory = new ExpeditionBrowseMemory();
        var cursor = new ExpeditionCursor();
        int opens = 0, closes = 0, deepest = 0, held = 0;
        bool goalRowSeen = false, goalRowAfter = false;
        ExpeditionQuery Build()
        {
            var q = new ExpeditionQuery(cursor); Fill(q, 7849); q.SetGoal(Goal());
            q.Excluded = k => dead.ContainsKey(k);
            q.Seal(128);
            // the runtime plans the leaves shown and the nearest goal ways: here every one is a dead end (tool-short walls)
            foreach (var e in q.Entries) if (e.Target != null && e.Target.Branch == "travel") dead[e.Target.Key] = true;
            foreach (var t in q.Targets) if (q.GoalItemOf(t) != null && t.Branch == "travel") dead[t.Key] = true;
            return q;
        }
        for (int step = 0; step < 120; step++)
        {
            if (!cursor.Open)
            {
                if (memory.Repeated) { held++; break; }   // the runtime offers no "open" (and reports to the upper LLM)
                cursor.Apply(new ExpeditionNav { Op = "open" }); memory.Opened(step, "sig"); opens++; continue;
            }
            if (cursor.Branch == "") { cursor.Apply(new ExpeditionNav { Op = "branch", Value = "travel" }); continue; }
            var q = Build();
            var nav = new List<ExpeditionBrowseEntry>(q.Entries).Find(e => e.Op == "item" || e.Op == "range");
            if (cursor.Item == "" && nav != null && nav.Value.StartsWith(ExpeditionQuery.GoalRowPrefix)) { if (opens == 1) goalRowSeen = true; else goalRowAfter = true; }
            // a bottom whose leaves were all just planned and found missing (or an emptied level): the model closes (#323 → #324)
            if (nav == null) { cursor.Apply(new ExpeditionNav { Op = "close" }); memory.Closed(step); closes++; continue; }
            if (nav.Op == "item") cursor.Apply(new ExpeditionNav { Op = "item", Value = nav.Value });
            else cursor.Apply(new ExpeditionNav { Op = "range", Lower = nav.Lower, Upper = nav.Upper });
            deepest = Math.Max(deepest, cursor.Ranges.Count);
        }
        Program.Check(goalRowSeen, "loop replay: the first look shows the goal row at the front of the travel branch");
        Program.Check(!goalRowAfter, "loop replay: once the goal ways are planned and found missing the goal row is gone");
        Program.Check(held == 1 && closes == ListBrowseMemory.RepeatLimit && opens == ListBrowseMemory.RepeatLimit,
            $"loop replay: the list is held after {ListBrowseMemory.RepeatLimit} empty looks (opens {opens}, closes {closes}, held {held}, deepest range level {deepest})");
    }
}
