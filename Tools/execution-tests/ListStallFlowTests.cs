// 3차 실기 검수 반영 (2026-11-09 review.md 고칠 것 2·6·7): the gather/move list hold run through the production AIExpedition
// (Compose / Navigate via the real Apply / Choosing) and the real AIBrain.DropOwedCall (extracted by run.ps1).
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

public static class ListStallFlowTests
{
#if !BASELINE
    public static void Run(Action<bool, string> check)
    {
        Harness.Reset(); var w = Harness.World; var p = Harness.Player;
        AIBody.PosValue = new float3(); AIBrain.PlanDamage = 30; AIPlanner.IsWatching = true;
        AIInventoryMenu.Active = false; AIInventory.ChestOpen = false; AIInventoryMenu.ChestMode = false;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#1");
        var o = new AIObservation();
        var extra = new List<(string key, int x, int y, string label)>();
        bool deadOre = true;
        var direct = new List<AICandidate>();
        List<AICandidate> Build()
        {
            var q = AIExpedition.BeginBuild();
            q.Add("remember:43,42", "travel", "dig", 43, 42, "기억한 광석 CopperOre (43,42)");
            q.Add("frontier:-113,95", "travel", "dig", -113, 95, "서쪽 기억한 탐색 끝 (-113,95)");
            foreach (var e in extra) q.Add(e.key, "travel", "dig", e.x, e.y, e.label);
            q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
            q.Seal(128);
            // the runtime plans the nearest goal way: a dead end behind tool-short walls (from where the body is now)
            if (deadOre && !AIExpedition.PlanCached("remember:43,42"))
                AIExpedition.RouteResult("remember:43,42", false, "도구 부족 벽 43개(감소 54)", 43, 42, "기억한 광석 CopperOre (43,42)", 54);
            var choices = AIExpedition.Compose(w, p, o, new List<AICandidate>(direct), q);
            AIExpedition.ChoicesSent(choices);   // as the runtime does after the refinements (the stall report goes from here)
            return choices;
        }
        int Reports() => Harness.Trace.FindAll(x => x.Contains("; upper report: 채집·이동 목록을 몸 행동 없이")).Count;
        AICandidate Nav(List<AICandidate> c, string op) => c.Find(x => x.expeditionNav?.Op == op);
        float t = 1f;
        void Look()
        {
            var open = Nav(Build(), "open"); if (open == null) throw new Exception("no open");
            AIBrain.ApplyCandidate(open, t++);
            var close = Nav(Build(), "close"); AIBrain.ApplyCandidate(close, t++);
        }
        int before = AIPlanner.Replans;
        Look(); Look();
        check(Nav(Build(), "open") != null && Reports() == 0, "C: two empty looks keep the list open entry, no report");
        Look();
        var held = Build();
        check(Nav(held, "open") == null && Reports() == 1, "C: the third empty look holds the list 'open' and reports once");
        check(Harness.Trace.Exists(x => x.Contains("upper report: 채집·이동 목록을 몸 행동 없이 3번") && x.Contains("CopperOre(목표 품목): 바로 고를 수 있는 선택지 0개, 채집·이동 목록 안 0곳(길 없음으로 확인된 1곳 뺌)")), "C/고칠 것 5: the report states the goal item's own ways");
        var body = new AICandidate { kind = "mine", key = "dirt", itemId = ObjectID.WallDirtBlock, desc = "흙벽 캐기" };
        AIBrain.ApplyCandidate(body, t++);
        check(Nav(Build(), "open") == null && Reports() == 1, "고칠 것 2 (HEAD decision): a body action does not release the hold and nothing is reported again");
        // release: the body moved beyond HoldMoveTiles (the dead end is planned again from there and is still one)
        AIBody.PosValue = new float3 { x = 10 };
        var moved = Build();
        check(Nav(moved, "open") != null, "release: the body moved beyond HoldMoveTiles");
        Look(); Look(); Look();
        check(Nav(Build(), "open") == null && Reports() == 1, "고칠 것 2: the same facts (goal, goal ways, dead ends) are not reported again");
        // release: a new offerable goal way appears
        extra.Add(("visible:61,3", 61, 3, "보이는 채집 대상 CopperOre (61,3)"));
        var fresh = Build();
        check(Nav(fresh, "open") != null, "release: a new goal way not seen when the hold began");
        Look(); Look(); Look();
        check(Nav(Build(), "open") == null && Reports() == 2, "a hold over different goal ways is reported (once)");
        // release: the planned mining damage changed (a better pick)
        AIBrain.PlanDamage = 60;
        // a dead end planned with a lower damage is planned again when the damage rises (검수 작은 것 b / 고칠 것 1)
        check(!AIExpedition.PlanCached("remember:43,42"), "a remembered dead end does not hold once the damage rose above the one it was planned with");
        check(Nav(Build(), "open") != null, "release: the planned mining damage changed");
        // goal change: a new goal is a new list memory, no hold
        Look(); Look(); Look();
        check(Nav(Build(), "open") == null, "held again before the goal change");
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.TinOre, "주석", 5, "llm:gemini#2");
        check(Nav(Build(), "open") != null, "release: the goal changed");
        // no watched goal: the hold still applies, the upper LLM is not called
        AIPlanner.IsWatching = false; int r0 = Reports(); deadOre = false;
        Look(); Look(); Look();
        check(Nav(Build(), "open") == null && Reports() == r0, "작은 것 e: without a watched goal the hold applies but no report goes");
        AIPlanner.IsWatching = true;
        // 재확인 R1: a hold with no change in content ends HoldMaxSeconds after it began
        Time.realtimeSinceStartup += AIExpedition.HoldMaxSeconds + 1f;
        check(Nav(Build(), "open") != null && Harness.Trace.Exists(x => x.Contains("hold released (보류 91초 지남)")), "R1: the hold ends 90 s after it began");
        // 재확인 R1: the upper LLM's answer to the report sent after the hold ends it (any answer)
        Look(); Look(); Look();
        var heldAgain = Build(); int r1 = Reports();
        check(Nav(heldAgain, "open") == null && r1 == r0 + 1, "R1: held again and reported (a watched goal, new facts)");
        AIExpedition.Sent(77);   // the next report carries the stall request
        AIExpedition.UpperAnswered(76);
        check(Nav(Build(), "open") == null, "R1: an answer to an earlier report does not end the hold");
        AIExpedition.UpperAnswered(77);
        check(Nav(Build(), "open") != null && Harness.Trace.Exists(x => x.Contains("hold released (정체 보고에 상위 답 받음)")), "R1: the answer to the report that carried the stall ends the hold");
        // 재확인 R2: one of the hold's dead ends back after its memo expired is not called a new way
        check(AIExpedition.ListHoldRelease("a|b", "a", new HashSet<string> { "b" }, 0f, 30, 30, false, 0f) == "막힘 기억 만료(다시 계획 전) b"
            && AIExpedition.ListHoldRelease("a|c", "a", new HashSet<string> { "b" }, 0f, 30, 30, false, 0f) == "새 목표 길 c"
            && AIExpedition.ListHoldRelease("a", "a", null, 0f, 30, 30, false, 89f) == null, "R2: an expired dead end is said as such; a real new way as a new way; nothing changed: held");
        // 재확인 R3: the report counts the direct goal choices this build sends
        Harness.Reset(); AIBody.PosValue = new float3(); Time.realtimeSinceStartup = 0; deadOre = true;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#3");
        direct.Add(new AICandidate { kind = "mine", key = "ore-direct", itemId = ObjectID.CopperOre, progress = true, desc = "보이는 구리 캐기" });
        Look(); Look(); Look(); Build();
        check(Harness.Trace.Exists(x => x.Contains("; upper report: ") && x.Contains("CopperOre(목표 품목): 바로 고를 수 있는 선택지 1개")), "R3: the stall report counts this build's direct goal choice");
        direct.Clear();
        // 재확인 R4: a goal way planned in this build is said by its own blocked line, not again as a left-out way
        Harness.Reset(); AIBody.PosValue = new float3(); Time.realtimeSinceStartup = 200;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#4");
        var q4 = AIExpedition.BeginBuild(); q4.Add("remember:50,50", "travel", "dig", 50, 50, "기억한 광석 CopperOre (50,50)"); q4.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" }); q4.Seal(128);
        AIExpedition.RouteResult("remember:50,50", false, "도구 부족 벽 3개(감소 54)", 50, 50, "기억한 광석 CopperOre (50,50)", 54);
        string same = AIExpedition.ExcludedGoalNote(q4);
        Time.realtimeSinceStartup = 201;
        var q5 = AIExpedition.BeginBuild(); q5.Add("remember:50,50", "travel", "dig", 50, 50, "기억한 광석 CopperOre (50,50)"); q5.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" }); q5.Seal(128);
        string next = AIExpedition.ExcludedGoalNote(q5);
        check(same == "" && next.StartsWith("목록에서 뺀 목표 길 1곳(길 없음 확인): 기억한 광석 CopperOre (50,50): 도구 부족"), "R4: the left-out line starts with the next build: '" + same + "' / '" + next + "'");

        // 재실기 고칠 것 1: a direct goal choice is no list row; an empty step and walking without a leaf close the list
        Harness.Reset(); AIBody.PosValue = new float3(); Time.realtimeSinceStartup = 300;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#5");
        var directOre = new AICandidate { kind = "mine", key = "mine:1,1", itemId = ObjectID.CopperOre, progress = true, tile = new int2(1, 1), desc = "보이는 구리" };
        var sideWood = new AICandidate { kind = "mine", key = "mine:5,5", itemId = ObjectID.Wood, tile = new int2(5, 5), desc = "나무" };
        List<AICandidate> Build2(bool frontier)
        {
            var q = AIExpedition.BeginBuild();
            q.Add(directOre.key, "gather", "CopperOre", 1, 1, directOre.desc, directOre);
            q.Add(sideWood.key, "gather", "Wood", 5, 5, sideWood.desc, sideWood);
            if (frontier) q.Add("frontier:9,9", "travel", "dig", 9, 9, "북쪽 기억한 탐색 끝 (9,9)", new object());   // a deferred walk, not prepared
            q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
            q.Seal(128);
            var ch = AIExpedition.Compose(w, p, o, new List<AICandidate> { directOre, sideWood }, q);
            AIExpedition.ChoicesSent(ch); return ch;
        }
        AICandidate Pick(List<AICandidate> ch, string op, string value = null) => ch.Find(x => x.expeditionNav?.Op == op && (value == null || x.expeditionNav.Value == value));
        // the nearest goal target stays direct (goalDirect), so its row would open to nothing
        AIBrain.ApplyCandidate(Pick(Build2(false), "open"), 1);
        AIBrain.ApplyCandidate(Pick(Build2(false), "branch", "gather"), 2);
        var rows2 = Build2(false);
        check(Pick(rows2, "item", "CopperOre") == null && Pick(rows2, "item", "Wood") != null, "재실기 고칠 것 1: no 'CopperOre' row for the direct goal choice; the side leaf's row stays");
        AIBrain.ApplyCandidate(Pick(rows2, "close"), 3);
        // 재실기 확인 G1: a concrete target no longer among the candidates (spacing, a cap, repeated failures …) is no list row either
        var dropped = new AICandidate { kind = "mine", key = "mine:7,7", itemId = ObjectID.WallDirtBlock, tile = new int2(7, 7), desc = "흙벽" };
        {
            var q = AIExpedition.BeginBuild();
            q.Add(dropped.key, "gather", "WallDirtBlock", 7, 7, dropped.desc, dropped);   // registered with its candidate, then left out
            q.Add(sideWood.key, "gather", "Wood", 5, 5, sideWood.desc, sideWood);
            q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" }); q.Seal(128);
            var ch = AIExpedition.Compose(w, p, o, new List<AICandidate> { sideWood }, q); AIExpedition.ChoicesSent(ch);
            AIBrain.ApplyCandidate(Pick(ch, "open"), 3.5f);
        }
        {
            var q = AIExpedition.BeginBuild();
            q.Add(dropped.key, "gather", "WallDirtBlock", 7, 7, dropped.desc, dropped);
            q.Add(sideWood.key, "gather", "Wood", 5, 5, sideWood.desc, sideWood);
            q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" }); q.Seal(128);
            var ch = AIExpedition.Compose(w, p, o, new List<AICandidate> { sideWood }, q); AIExpedition.ChoicesSent(ch);
            AIBrain.ApplyCandidate(Pick(ch, "branch", "gather"), 3.6f);
            q = AIExpedition.BeginBuild();
            q.Add(dropped.key, "gather", "WallDirtBlock", 7, 7, dropped.desc, dropped);
            q.Add(sideWood.key, "gather", "Wood", 5, 5, sideWood.desc, sideWood);
            q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" }); q.Seal(128);
            ch = AIExpedition.Compose(w, p, o, new List<AICandidate> { sideWood }, q); AIExpedition.ChoicesSent(ch);
            check(Pick(ch, "item", "WallDirtBlock") == null && Pick(ch, "item", "Wood") != null, "재실기 확인 G1: a concrete target left out of the candidates is no list row; a leaf's row stays");
            AIBrain.ApplyCandidate(Pick(ch, "close"), 3.7f);
        }
        // a deferred walk not prepared yet opens to an empty step: leaving it counts, six navigations without a leaf close
        AIBrain.ApplyCandidate(Pick(Build2(true), "open"), 4);
        string[] path = { "travel", "dig", "root", "travel", "dig", "root", "travel", "dig" };
        foreach (var step in path)
        {
            var ch = Build2(true);
            var nav = step == "root" ? Pick(ch, "root") : step == "travel" ? Pick(ch, "branch", "travel") : Pick(ch, "item", "dig");
            if (nav == null) break;
            AIBrain.ApplyCandidate(nav, 5);
            if (!AIExpedition.Active) break;
        }
        check(!AIExpedition.Active && Harness.Trace.Exists(x => x.Contains("list closed after 6 navigations without choosing a leaf")), "재실기 고칠 것 1: six navigations without a leaf close the list");
        check(Pick(Build2(true), "open") == null, "재실기 고칠 것 1: the empty steps and the close count as empty looks (the hold follows)");

        // DropOwedCall (real, run.ps1 extracts it): the owed call, the tree step, the lists and an open chest
        Harness.Reset(); AIBody.PosValue = new float3();
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#1");
        AIBrain.ApplyCandidate(Nav(Build(), "open"), 1);
        AIInventory.ChestOpen = true; AIInventoryMenu.ChestMode = true; AIInventoryMenu.Active = true;
        AIBrain._needCall = true; AIBrain._needReason = "원정 목록 경로 변경"; AIBrain._treeStepNext = true;
        AIBrain.DropOwedCall("/ai stop");
        check(!AIBrain._needCall && AIBrain._needReason == "" && !AIBrain._treeStepNext, "#417: the owed call and the tree-step flag are dropped");
        check(!AIExpedition.Active && !AIInventory.ChestOpen && !AIInventoryMenu.Active && AIExpedition.LastLookText() == "",
            "#417 / 고칠 것 6 / 작은 것 c: the gather/move list, the chest and the bag menu close; the list close is no model look");
        check(AIInventoryMenu.LastReset == "목표 해제(/ai stop)로 상자를 닫음", "작은 것 h: the chest close says why in words: " + AIInventoryMenu.LastReset);
    }
#endif
}
