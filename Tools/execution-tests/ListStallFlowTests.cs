// 3차 실기 검수 반영 (2026-11-09 review.md 고칠 것 2·6·7): the goal ways a build leaves out as dead ends and lets back, the
// direct surface and the resume target, run through the production AIExpedition (Compose via the real Apply / Choosing) and
// the real AIBrain.DropOwedCall (extracted by run.ps1).
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

public static class ListStallFlowTests
{
    public static void Run(Action<bool, string> check)
    {
        Harness.Reset(); var w = Harness.World; var p = Harness.Player;
        AIBody.PosValue = new float3(); AIBrain.PlanDamage = 30; AIPlanner.IsWatching = true;
        AIInventory.ChestOpen = false;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#1");
        var o = new AIObservation();
        bool deadOre = true;
        var direct = new List<AICandidate>();
        ExpeditionQuery last = null; int planned = 0;
        List<AICandidate> Build()
        {
            var q = AIExpedition.BeginBuild();
            q.Add("remember:43,42", "travel", "dig", 43, 42, "기억한 광석 CopperOre (43,42)");
            q.Add("frontier:-113,95", "travel", "dig", -113, 95, "서쪽 기억한 탐색 끝 (-113,95)");
            q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
            // the runtime plans the nearest goal way unless planned a moment ago: a dead end behind tool-short walls
            if (deadOre && !AIExpedition.PlanCached("remember:43,42"))
            {
                AIExpedition.RouteResult("remember:43,42", WayPlanSays.None, "도구 부족 벽 43개(감소 54)", 43, 42, "기억한 광석 CopperOre (43,42)", 54);
                planned++;
            }
            var choices = AIExpedition.Compose(w, p, o, new List<AICandidate>(direct), q);
            AIExpedition.ChoicesSent();
            last = q;
            return choices;
        }
        bool NoListReport() => AIPlanner.Replans == 0 && AIPlanner.EndReports == 0 && !AIPlanner.Pending
            && AIPlanner.PendingEventRecordsForTest().Count == 0 && AIPlanner.InFlightEventRecordsForTest().Count == 0;
        bool NoNav(List<AICandidate> c) => !c.Exists(x => x.kind == "expedition_nav");
        var first = Build();
        check(last.IsExcluded("remember:43,42") && !last.IsExcluded("frontier:-113,95") && AIExpedition.PlanCached("remember:43,42") && planned == 1
            && first.Count == 0 && NoNav(first) && NoListReport(),
            "the nearest goal way found dead leaves this build at once and is cached; the surface has no list entry; no upper event");
        for (int i = 0; i < 4; i++) { var again = Build(); if (!NoNav(again) || again.Count != 0) planned = -100; }
        check(planned == 1 && last.IsExcluded("remember:43,42") && NoListReport(),
            "고칠 것 2: builds with nothing new plan the same dead end no more, keep it out and choose nothing again (no upper event)");
        var body = new AICandidate { kind = "mine", key = "dirt", itemId = ObjectID.WallDirtBlock };
        AIBrain.ApplyCandidate(body, 1);
        Build();
        check(planned == 1 && last.IsExcluded("remember:43,42") && NoListReport(), "a body action does not bring the dead end back and reports nothing");
        // back: the body moved past the plan's distance rule — the target is offered again in the next build until planned there again
        AIBody.PosValue = new float3 { x = 20 }; deadOre = false;
        Build();
        check(!last.IsExcluded("remember:43,42") && !AIExpedition.PlanCached("remember:43,42") && NoListReport(),
            "back: moved past the distance rule, the same goal way is not left out (it is planned again from here)");
        deadOre = true; Build();
        check(planned == 2 && last.IsExcluded("remember:43,42"), "planned again from the new place and found dead again: out of that build");
        // back: the planned mining damage rose (a better pick) — a dead end planned with a lower damage is planned again
        AIBrain.PlanDamage = 60;
        check(!AIExpedition.PlanCached("remember:43,42"), "a remembered dead end does not hold once the damage rose above the one it was planned with");
        Build();
        check(planned == 3 && NoListReport(), "with the higher damage the way is planned again (once)");
        AIBrain.PlanDamage = 30;
        // A dead goal way left out must not hide the actual direct work row.
        Harness.Reset(); AIBody.PosValue = new float3(); Time.realtimeSinceStartup = 0; deadOre = true;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#3");
        direct.Add(new AICandidate { kind = "mine", key = "ore-direct", itemId = ObjectID.CopperOre, progress = true });
        Build(); Build();
        var withDirect = Build();
        check(last.IsExcluded("remember:43,42") && withDirect.Exists(c => c.key == "ore-direct" && c.progress) && NoNav(withDirect)
            && NoListReport(), "R3: a dead goal way left out leaves the direct goal choice available without a replan");
        direct.Clear();
        // 재확인 R4: a goal way planned in this build is said by its own blocked line, not again as a left-out way
        Harness.Reset(); AIBody.PosValue = new float3(); Time.realtimeSinceStartup = 200;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#4");
        var q4 = AIExpedition.BeginBuild(); q4.Add("remember:50,50", "travel", "dig", 50, 50, "기억한 광석 CopperOre (50,50)"); q4.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
        AIExpedition.RouteResult("remember:50,50", WayPlanSays.None, "도구 부족 벽 3개(감소 54)", 50, 50, "기억한 광석 CopperOre (50,50)", 54);
        string same = AIExpedition.ExcludedGoalNote(q4); int sameCells = AIExpedition.LeftOutGoalCells(q4).Count;
        Time.realtimeSinceStartup = 201;
        var q5 = AIExpedition.BeginBuild(); q5.Add("remember:50,50", "travel", "dig", 50, 50, "기억한 광석 CopperOre (50,50)"); q5.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
        string next = AIExpedition.ExcludedGoalNote(q5);
        check(same == "" && next.StartsWith("제외한 목표 길 1곳(길 없음 확인): 기억한 광석 CopperOre (50,50): 도구 부족"), "R4: the left-out line starts with the next build: '" + same + "' / '" + next + "'");
        // a goal way left out as dead for a wall of reduction 40 counts as the build's tool-short reduction only while the planned damage
        // does not pass it (as a visible wall's est <= red): planned at 62 (a pick then repaired), not; at 35, it does
        {
            float t0 = Time.realtimeSinceStartup; int dmg0 = AIBrain.PlanDamage;
            Time.realtimeSinceStartup = 210; AIBrain.PlanDamage = 62;
            ExpeditionQuery QRed() { var q = AIExpedition.BeginBuild(); q.Add("remember:95,50", "travel", "dig", 95, 50, "기억한 광석 CopperOre (95,50)"); q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" }); return q; }
            QRed(); AIExpedition.RouteResult("remember:95,50", WayPlanSays.None, "도구 부족 벽 1개(감소 40)", 95, 50, "기억한 광석 CopperOre (95,50)", 40);
            Time.realtimeSinceStartup = 211;
            var qr = QRed();
            int at62 = AIExpedition.ExcludedToolRed(qr);
            AIBrain.PlanDamage = 35; int at35 = AIExpedition.ExcludedToolRed(qr);
            check(at62 == 0 && at35 == 40, $"ExcludedToolRed: a dead goal way's reduction 40 is tool-short at damage 35 ({at35}), not at damage 62 ({at62})");
            AIBrain.PlanDamage = dmg0; Time.realtimeSinceStartup = t0;
        }
        // the gather script's '잠시 뺀 것' takes the targets of the line the build said (their key and cell, kept on the query), and its
        // request's "갈 수 없는 대상" keeps that line only for the targets '잠시 뺀 것' does not count, made again from the build's parts
        var cells5 = AIExpedition.LeftOutGoalCells(q5);
        string w5 = "보이는 목표 품목 벽 X: 도구 부족 / " + next + " / 놓을 자리 없음";
        var said5 = new HashSet<string> { "remember:50,50" };
        bool whole = AIExpedition.BlockNoteWithout(w5, q5, said5) == "보이는 목표 품목 벽 X: 도구 부족 / 놓을 자리 없음" && AIExpedition.BlockNoteWithout(next, q5, said5) == ""
            && AIExpedition.BlockNoteWithout("A / " + next, q5, said5) == "A" && AIExpedition.BlockNoteWithout(next + " / B", q5, said5) == "B"
            && AIExpedition.BlockNoteWithout("A / B", q5, said5) == "A / B" && AIExpedition.BlockNoteWithout(w5, q5, new HashSet<string> { "other" }) == w5
            && AIExpedition.BlockNoteWithout(w5, q5, new HashSet<string>()) == w5;
        // two ways left out, one counted by '잠시 뺀 것': the line says the other one only
        AIExpedition.RouteResult("remember:52,50", WayPlanSays.None, "가는 길 없음", 52, 50, "기억한 광석 CopperOre (52,50)", 0);
        Time.realtimeSinceStartup = 202;
        var q6 = AIExpedition.BeginBuild();
        q6.Add("remember:50,50", "travel", "dig", 50, 50, "기억한 광석 CopperOre (50,50)"); q6.Add("remember:52,50", "travel", "dig", 52, 50, "기억한 광석 CopperOre (52,50)");
        q6.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
        string line6 = AIExpedition.ExcludedGoalNote(q6), part6 = AIExpedition.BlockNoteWithout("A / " + line6, q6, said5);
        bool some = line6.StartsWith("제외한 목표 길 2곳") && part6.StartsWith("A / 제외한 목표 길 1곳(길 없음 확인): 기억한 광석 CopperOre (52,50): 가는 길 없음") && !part6.Contains("(50,50)");
        int none0 = AIExpedition.LeftOutGoalCells(AIExpedition.BeginBuild()).Count;   // a build that said no line: none
        check(sameCells == 0 && cells5.Count == 1 && cells5[0] == ("remember:50,50", 50, 50) && none0 == 0 && whole && some,
            $"B11: the left-out goal targets as key and cell (this build's: none {sameCells}; the next: {cells5.Count}; no line said: {none0}), the line gone with its join when all are counted ({whole}), kept for the others ('{part6}')");
        // four ways left out with long words — the line is never cut, the parts that share
        // the same 'what lets it go' say it once, three said and the rest counted
        Time.realtimeSinceStartup = 203;
        string Long(int x) => $"기억한 광석 CopperOre ({x},50) 둘레가 넓은 동굴 안쪽 깊은 곳의 매우 단단한 광맥";
        var q7a = AIExpedition.BeginBuild();
        for (int x = 60; x < 63; x++) q7a.Add($"remember:{x},50", "travel", "dig", x, 50, Long(x));
        q7a.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
        for (int x = 60; x < 63; x++) AIExpedition.RouteResult($"remember:{x},50", WayPlanSays.None, "도구 부족 벽 3개(감소 54) — 둘레의 단단한 벽과 물이 막음", x, 50, Long(x), 54);
        Time.realtimeSinceStartup = 204;
        var q7 = AIExpedition.BeginBuild();
        q7.Add("remember:52,50", "travel", "dig", 52, 50, "기억한 광석 CopperOre (52,50)");
        for (int x = 60; x < 63; x++) q7.Add($"remember:{x},50", "travel", "dig", x, 50, Long(x));
        q7.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
        string line7 = AIExpedition.ExcludedGoalNote(q7);
        int untilSaid = line7.Split(new[] { "다시 재 보고 길이 나오면 다시 고름" }, StringSplitOptions.None).Length - 1;
        check(line7.StartsWith("제외한 목표 길 4곳(길 없음 확인): ") && line7.Length > 300 && !line7.Contains("…") && line7.EndsWith(" 외 1곳") && untilSaid >= 1 && untilSaid < 3,
            $"B12: the left-out line is whole ({line7.Length} chars, no '…'), the same 'what lets it go' said {untilSaid} time(s) for three parts: {line7}");

        // 이동 재구축 3b (B4): the list's dead ends are the member's failure memory's (PlanNone · TripStop)
        Harness.Reset(); AIBody.PosValue = new float3(); Time.realtimeSinceStartup = 250; AIBrain.PlanDamage = 30;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#4b");
        ExpeditionQuery Q(string key, int x, int y) { var q = AIExpedition.BeginBuild(); q.Add(key, "travel", "dig", x, y, $"기억한 광석 CopperOre ({x},{y})"); q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" }); return q; }
        // (1) found dead in this build: out of this build's list at once
        var b1 = Q("remember:60,0", 60, 0); bool before1 = b1.IsExcluded("remember:60,0");
        AIExpedition.RouteResult("remember:60,0", WayPlanSays.None, "가는 길 없음", 60, 0, "기억한 광석 CopperOre (60,0)", 0);
        bool now1 = b1.IsExcluded("remember:60,0");
        // (2) the body moved past the distance rule: not out at the next build; noted dead again from there at the same time — out in that build and the next
        AIBody.PosValue = new float3 { x = 20 }; var b2 = Q("remember:60,0", 60, 0); bool moved2 = !b2.IsExcluded("remember:60,0");
        AIExpedition.RouteResult("remember:60,0", WayPlanSays.None, "가는 길 없음", 60, 0, "기억한 광석 CopperOre (60,0)", 0);
        bool again2 = b2.IsExcluded("remember:60,0"); bool next2 = Q("remember:60,0", 60, 0).IsExcluded("remember:60,0");
        // (3) a target with no route memo: another's way not found or a far walk's stop at its cell leaves it out; the stop back after 600 s
        AIWayLayer.Memory.NotePlanNone(new int2(70, 0), "도구 부족", "dig:70,0", true);
        bool other3 = Q("frontier:70,0", 70, 0).IsExcluded("frontier:70,0");
        AIWayLayer.Memory.NoteTripStop(new int2(90, 0), (30, 0));
        bool trip3 = Q("frontier:90,0", 90, 0).IsExcluded("frontier:90,0");
        Time.realtimeSinceStartup = 250 + 601; bool back3 = !Q("frontier:90,0", 90, 0).IsExcluded("frontier:90,0");
        check(!before1 && now1 && moved2 && again2 && next2 && other3 && trip3 && back3,
            $"3b: a dead end found in this build leaves this build's list ({before1} → {now1}); moved past the rule it is planned again, found dead again it leaves that build and the next ({moved2} {again2} {next2}); a way not found noted elsewhere and a far walk's stop leave a target out, the stop for 600 s ({other3} {trip3} {back3})");

        // LS-P: what the plan said — a first leg (Leg) is a way known for the memo but no proof: it neither lets a way not found go nor
        // notes one; a whole way (Found) lets it go; no way (None, a pocket's first leg too) leaves this build's list
        Harness.Reset(); AIBody.PosValue = new float3(); Time.realtimeSinceStartup = 260; AIBrain.PlanDamage = 30;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#4c");
        var l0 = Q("remember:80,0", 80, 0);
        AIExpedition.RouteResult("remember:80,0", WayPlanSays.None, AIWayMemory.EnclosedWords("도구 부족 벽 28개"), 80, 0, "기억한 광석 CopperOre (80,0)", 54);
        bool noneOut = l0.IsExcluded("remember:80,0");
        Time.realtimeSinceStartup = 261;
        AIExpedition.RouteResult("remember:80,0", WayPlanSays.Leg, "", 80, 0, "기억한 광석 CopperOre (80,0)", 0);
        bool legHolds = Q("remember:80,0", 80, 0).IsExcluded("remember:80,0");
        AIExpedition.RouteResult("remember:80,0", WayPlanSays.Found, "", 80, 0, "기억한 광석 CopperOre (80,0)", 0);
        bool foundLets = !Q("remember:80,0", 80, 0).IsExcluded("remember:80,0");
        AIExpedition.RouteResult("remember:90,0", WayPlanSays.Leg, "", 90, 0, "기억한 광석 CopperOre (90,0)", 0);
        bool legNotes = !Q("remember:90,0", 90, 0).IsExcluded("remember:90,0") && AIExpedition.PlanCached("remember:90,0");
        check(noneOut && legHolds && foundLets && legNotes,
            $"LS-P the list's goal way by what its plan said: no way out of this build ({noneOut}); a first leg keeps the way not found ({legHolds}); a whole way lets it go ({foundLets}); a first leg alone notes no way, kept as a way found a moment ago ({legNotes})");

        // 재실기 고칠 것 1 / 확인 G1: the nearest goal target stays a direct choice, a side target leaves the direct surface (an
        // observed target outside it), a concrete target no longer among the candidates is hidden; the resume target is the work
        // the side work suspended, and a new main work makes it stale
        Harness.Reset(); AIBody.PosValue = new float3(); Time.realtimeSinceStartup = 300;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#5");
        var directOre = new AICandidate { kind = "mine", key = "mine:1,1", itemId = ObjectID.CopperOre, progress = true, tile = new int2(1, 1) };
        var sideWood = new AICandidate { kind = "mine", key = "mine:5,5", itemId = ObjectID.Wood, tile = new int2(5, 5) };
        var dropped = new AICandidate { kind = "mine", key = "mine:7,7", itemId = ObjectID.WallDirtBlock, tile = new int2(7, 7) };
        ExpeditionQuery q2 = null;
        List<AICandidate> Build2()
        {
            var q = AIExpedition.BeginBuild();
            q.Add(directOre.key, "gather", "CopperOre", 1, 1, AIExpedition.TargetLabelOf(directOre), directOre);
            q.Add(sideWood.key, "gather", "Wood", 5, 5, AIExpedition.TargetLabelOf(sideWood), sideWood);
            q.Add(dropped.key, "gather", "WallDirtBlock", 7, 7, AIExpedition.TargetLabelOf(dropped), dropped);   // registered with its candidate, then left out
            q.Add("frontier:9,9", "travel", "dig", 9, 9, "북쪽 기억한 탐색 끝 (9,9)", new object());   // a deferred walk, not prepared
            q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
            var ch = AIExpedition.Compose(w, p, o, new List<AICandidate> { directOre, sideWood }, q);
            AIExpedition.ChoicesSent(); q2 = q; return ch;
        }
        var rows2 = Build2();
        var hidden = new HashSet<string>(AIExpedition.HiddenVisibleItems);
        check(rows2.Contains(directOre) && !rows2.Contains(sideWood) && NoNav(rows2)
            && q2.IsHidden(directOre.key) && !q2.IsHidden(sideWood.key) && q2.IsHidden(dropped.key) && !q2.IsHidden("frontier:9,9")
            && hidden.Contains("Wood") && !hidden.Contains("CopperOre") && !hidden.Contains("WallDirtBlock"),
            "재실기 고칠 것 1 / 확인 G1: the direct goal choice stays; the side target is an observed target outside the surface; a dropped candidate and the direct one are hidden");
        AIBrain.ApplyCandidate(directOre, 1); var mainSkill = AIBody.Current;
        AIBrain.ApplyCandidate(sideWood, 2);
        var rows3 = Build2();
        var resume = rows3.Find(c => c.kind == "expedition_resume");
        check(resume != null && ReferenceEquals(resume.resume, directOre) && AIActions.Stale(w, p, resume) == null && AIBody.Current != mainSkill,
            "the resume target is the main work the side work suspended (the side work runs)");
        var directOre2 = new AICandidate { kind = "mine", key = "mine:2,1", itemId = ObjectID.CopperOre, progress = true, tile = new int2(2, 1) };
        AIBrain.ApplyCandidate(directOre2, 3);
        check(AIActions.Stale(w, p, resume) == "재개할 원작업이 바뀜" && !Build2().Exists(c => c.kind == "expedition_resume"),
            "a new main work replaces the suspended one: the old resume is stale and no resume is offered");

        // DropOwedCall (real, run.ps1 extracts it): the owed call, the tree step and an open chest
        Harness.Reset(); AIBody.PosValue = new float3();
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#1");
        Build();
        AIInventory.ChestOpen = true;
        AIBrain._needCall = true; AIBrain._needReason = "실행 전 조건 변경"; AIBrain._treeStepNext = true;
        AIBrain.DropOwedCall("/ai stop");
        check(!AIBrain._needCall && AIBrain._needReason == "" && !AIBrain._treeStepNext, "#417: the owed call and the tree-step flag are dropped");
        check(!AIInventory.ChestOpen && NoListReport() && Harness.Trace.Exists(x => x.Contains("owed call dropped (/ai stop)") && x.EndsWith("; chest closed")),
            "#417 / 고칠 것 6: the open chest closes; host cancellation is no report");
    }
}
