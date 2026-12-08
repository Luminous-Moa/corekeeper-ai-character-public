// 막힘 결과 실기(2026-12-02) 결함 고침: the scenes the live run found, as the rules and the planner's source say them.
using System;
using System.Collections.Generic;

public static partial class StepResultTests
{
    static void LiveFix()
    {
        MetStep();
        ObservedOnce();
        GroundSame();
        WhereBound();
        AcceptIdleLine();
    }

    // SR-L5: the plan closed by accepting its held last step sends no end report (L:6816) — its IDLE line no longer says 'the end report first' (L:6817)
    static void AcceptIdleLine()
    {
        string pl = Src("AIPlanner.cs"), sr = Src("AIPlanner.StepResult.cs");
        string idle = Between(pl, "private static void IdleStart(World server, Entity player, string why, bool afterDone = false, bool endReport = true)", "\n    }\n");
        string acceptLast = Between(Between(sr, "private static HeldAnswerOutcome HeldAnswer(", "\n    }\n"), "if (!S.Plan.AcceptHeld())", "return HeldAnswerOutcome.AcceptedClosed;");
        Check(acceptLast.Contains("IdleStart(server, player, $\"{held?.Text}: 받아들임\", true, endReport: false);") && !acceptLast.Contains("Report(")
            && idle.Contains(": endReport ? $\"IDLE {AIAgent.Cur.Name}: ended well with auto off — the idle work goes on, watched (the end report first, then the periodic look)\"")
            && idle.Contains("the plan closed by the answer that accepted its last step — the idle work goes on, watched (no end report: the periodic look)"),
            "SR-L5 the accepted last step's IDLE line says no end report goes; a plan that ended well with its end report keeps 'the end report first'");
        Check(sr.Contains("IdleStart(server, player, $\"{r.Step}: 끝남\", true);"), "SR-L5 Settle's idle start after a good end is the one with its end report (endReport left true)");
    }

    // SR-L4: a plan step that cannot start because its where is wrong (L:905 farm rect:11,-10,13,-8 outside the farm room) is a
    // place-bound block: by_goal of the seed does not stand as '풀리지 않음' (r2 did)
    static void WhereBound()
    {
        AIStepRefusal.Clear();
        Check(AIStepRefusal.WhereWords(null) == null && !AIStepRefusal.WhereBound, "SR-L4 no refusal: no mark");
        string room = "밭은 기지 안 밭 계획 자리에서만 일굼 — rect:11,-10,13,-8는 밭 계획 자리(밭 구역 (14,-7)~(17,-4)) 밖이라 밭으로 삼지 않음";
        Check(AIStepRefusal.WhereWords(room) == room && AIStepRefusal.WhereBound && !AIStepRefusal.Met, "SR-L4 a where refusal marks WhereBound");
        AIStepRefusal.Clear();
        Check(!AIStepRefusal.WhereBound, "SR-L4 cleared with the met mark");

        var x = In(StepPath.CannotStart, "farm HeartBerrySeed rect:11,-10,13,-8 mode=plant", "farm"); x.Why = StepWhy.WrongWhere; x.Detail = room;
        var r = AIStepResult.Decide(x);
        Check(r.Cls == "wrong_where" && r.PlaceBound && r.Holds && r.Trigger == "plan_step_failed" && AIStepResult.PlaceBoundCls("wrong_where"),
            "SR-L4 CannotStart with its where the cause: wrong_where, place-bound, still held and asked (plan_step_failed)");
        var store = In(StepPath.CannotStart, "store CopperBar 6 base", "store"); store.Why = StepWhy.None;
        var rs = AIStepResult.Decide(store);
        Check(rs.Cls == "no_place" && !rs.PlaceBound, "SR-L4 a store with no chest room is no_place, judged (not place-bound) as before");
        Check(ExpReport.ClsKo("wrong_where") == "where 자리가 맞지 않음", "SR-L4 its class words");

        var book = new ExpBook();
        var bad = Run("s2.1", "farm:HeartBerrySeed", "blocked", "wrong_where", 1000); bad.secs = 0; book.Add(bad);
        string kp = ExpReport.KeyPart(book.ByKey["farm:HeartBerrySeed"], new ExpCond(), 1003, null, null);
        Check(kp.Contains("\"block\":\"없음\"") && kp.Contains("자리에 묶인 막힘 1번(where 자리가 맞지 않음) — 그 자리만의 사실(판정 밖)")
            && ExpReport.BlocksSinceDone(book.ByKey["farm:HeartBerrySeed"]).Count == 0,
            "SR-L4 by_goal: one wrong where does not make the seed's planting '풀리지 않음' (block 없음, the note counts it)");

        string pl = Src("AIPlanner.cs"), places = Src("AIPlaces.cs");
        string scs = Between(pl, "private static void StepCannotStart(", "\n    }\n");
        string go = Between(places, "public static string CheckGoto(", "\n    }\n"), put = Between(places, "public static string CheckPlace(", "if (r.IsShape)");
        Check(pl.Contains("OutsideFarmRoom(where, mode) is string room) return AIStepRefusal.WhereWords(room);")
            && go.Contains("if (form != null) return AIStepRefusal.WhereWords(form);") && go.Contains("if (err != null) return AIStepRefusal.WhereWords(err);")
            && put.Contains("if (form != null) return AIStepRefusal.WhereWords(form);") && put.Contains("if (err != null) return AIStepRefusal.WhereWords(err);")
            && scs.Contains("Why = mark.WhereBound ? StepWhy.WrongWhere : StepWhy.None"),
            "SR-L4 the where refusals mark it (farm room, goto / place where form and place), StepCannotStart passes it to Decide");
        string brief = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Check(brief.Contains("자리에 묶인 막힘(땅이 씨앗과 안 맞음·실패해 잠시 빼 둔 칸·where 자리가 맞지 않음"), "SR-L4 the brief names it among the place-bound blocks");
    }

    // SR-L3: G1 0/7 → G2 0/5 with the ground untouched (big roots grew over two empty Crystal plots, leaving the empty plots) said
    // '땅이 지난 막힘 때와 달라짐': the held step's ground signature is the range's ground, not the tiles not done
    static void GroundSame()
    {
        var range = new List<(int, int, string)>();
        for (int y = -6; y <= -4; y++) for (int x = 15; x <= 17; x++) range.Add((x, y, "Crystal"));
        StepResult Blocked(List<(int, int, string)> ground, params (int, int)[] cut)
        {
            var c = new List<(int, int, string)>(); foreach (var t in cut) c.Add((t.Item1, t.Item2, "Crystal"));
            return AIStepResult.Decide(new StepEndIn { Path = StepPath.AreaEnd, AreaStep = true, DoneN = 0, GroundCut = c.Count, HeldCut = 0, CutTiles = c, AreaGround = AIAreaVerdict.GroundSign(ground) });
        }
        var g1 = Blocked(range, (15, -6), (15, -5), (15, -4), (16, -4), (16, -5), (17, -5), (17, -4));
        var g2 = Blocked(range, (15, -5), (15, -4), (16, -5), (16, -4), (17, -4));
        Check(g1.DoneM == 7 && g2.DoneM == 5 && AIAreaVerdict.Sign(g1) == AIAreaVerdict.Sign(g2) && AIAreaVerdict.Sign(g1) != "",
            "SR-L3 fewer tiles not done on the same ground (0/7 → 0/5): the same ground signature (땅이 지난 막힘 때와 같음)");
        var dirt = new List<(int, int, string)>(range); dirt[3] = (15, -5, "Dirt");
        var g3 = Blocked(dirt, (15, -4), (16, -5), (16, -4), (17, -4));
        Check(AIAreaVerdict.Sign(g3) != AIAreaVerdict.Sign(g2), "SR-L3 a range tile's ground changed (Crystal → Dirt): another signature (달라짐)");
        var shuffled = new List<(int, int, string)>(range); shuffled.Reverse();
        Check(AIAreaVerdict.GroundSign(shuffled) == AIAreaVerdict.GroundSign(range) && AIAreaVerdict.Sign(null) == "", "SR-L3 the signature does not depend on the tile order");

        string fsr = Src("AIFarm.StepResult.cs"), sr = Src("AIPlanner.StepResult.cs");
        Check(fsr.Contains("Ground = AIAreaVerdict.GroundSign(RangeGround(server, area))") && fsr.Contains("x.AreaGround = v.Ground;")
            && Between(fsr, "static List<(int x, int y, string ground)> RangeGround(", "\n    }\n").Contains("TileType.dugUpGround")
            && Between(fsr, "static List<(int x, int y, string ground)> RangeGround(", "\n    }\n").Contains("TileType.ground")
            && !Between(fsr, "static List<(int x, int y, string ground)> RangeGround(", "\n    }\n").Contains("Top(")
            && sr.Contains("ground = AIAreaVerdict.Sign(r);"),
            "SR-L3 wiring: AreaJudge notes every range tile's ground (its tilled or ground layer, not the top: a root over it is not ground), the held step compares that");
    }

    // SR-L2: the goal's completion observation is not an event line beside why_ended (r5·r7 events[0] repeated why_ended's 근거, r15·r26
    // '실행 관측(… 칸 (4,-9) 도착)' beside '계획 1/2단계 완료: … — 칸 (4,-9) 도착')
    static void ObservedOnce()
    {
        string basis = "범위 다 봄 — mode plant, rect:15,-6,17,-4 지금 할 칸 0(범위 안 밭 9칸 모두 보임), 빈 칸 7칸은 Crystal — HeartBerrySeed는 Dirt에서만 자람";
        string head = "[현재 목표 밭 가꾸기 · mode=plant, 목표 세대 5, 실행 0] ";
        var ev = new List<string>
        {
            AIPlanRules.ExecutionObservation("[현재 목표 밭 가꾸기 · mode=harvest, 목표 세대 3, 실행 79] 농사 · 거두기 결과(거둔 칸과 가방에 받은 것으로 셈): 이번 실행이 시도한 6칸"),
            AIPlanRules.ExecutionObservation(head + AIPlanRules.GoalObservedHead + "범위 다 봄 — mode harvest, rect:15,-6,17,-4 지금 할 칸 0(범위 안 밭 9칸 모두 보임)"),
            "계획 1/3단계 완료: 밭 가꾸기 · mode=harvest (된 칸 7/7)",
            AIPlanRules.ExecutionObservation(head + AIPlanRules.GoalObservedHead + basis),
        };
        int n = AIPlanRules.DropResultObservation(ev, basis);
        Check(n == 1 && ev.Count == 3 && !ev.Exists(e => e.Contains("빈 칸 7칸은 Crystal")) && ev[0].Contains("농사 · 거두기 결과") && ev[1].Contains("mode harvest"),
            "SR-L2 the observation with the result's words goes; another goal's observation and the run's own observations stay");
        Check(AIPlanRules.DropResultObservation(ev, "") == 0 && AIPlanRules.DropResultObservation(null, basis) == 0 && AIPlanRules.DropResultObservation(ev, "칸 (4,-9) 도착") == 0,
            "SR-L2 no words (or other words): nothing dropped");
        var go = new List<string> { AIPlanRules.ExecutionObservation("[현재 목표 tile:4,-9(으)로 가기, 목표 세대 75, 실행 0] " + AIPlanRules.GoalObservedHead + "칸 (4,-9) 도착(0.4칸)") };
        Check(AIPlanRules.DropResultObservation(go, "칸 (4,-9) 도착(0.4칸)") == 1 && go.Count == 0, "SR-L2 a goto's arrival observation goes once its completion carries it");

        string sr = Src("AIPlanner.StepResult.cs"), goals = Src("AIGoals.cs");
        string add = Between(sr, "private static void AddResultEvent(", "\n    }\n");
        Check(add.Contains("AIPlanRules.DropResultObservation(_events, r.What);") && add.Contains("AIPlanRules.DropResultObservation(_events, r.Basis);")
            && add.IndexOf("DropResultObservation", StringComparison.Ordinal) < add.IndexOf("AddEvent(line, true);", StringComparison.Ordinal)
            && goals.Contains("AIBrain.ObserveExecution(AIPlanRules.GoalObservedHead + observed);") && !goals.Contains("\"목표 조건 관측: \""),
            "SR-L2 the result's event line drops that observation (its completion words, its basis); the observation is made with the same head");
    }

    // SR-L1: a goto / home step already where it stands (L:7932 'goto tile:4,-9' cannot start: 이미 칸 (4,-9)에 있음) is done, not a block
    static void MetStep()
    {
        AIStepRefusal.Clear();
        string w = AIStepRefusal.MetWords("이미 칸 (4,-9)에 있음(0.4칸)");
        Check(AIStepRefusal.Met && w == "이미 칸 (4,-9)에 있음(0.4칸)", "SR-L1 the met mark: set with the check's words, the words as they were");
        AIStepRefusal.Clear();
        Check(!AIStepRefusal.Met, "SR-L1 cleared before a step's check");

        var x = In(StepPath.Finished, "goto tile:4,-9", "goto"); x.PlanAt = 4; x.PlanOf = 4; x.Detail = w;
        var r = AIStepResult.Decide(x);
        long now = Local(2026, 12, 2, 12, 0, 0); r.Unix = now;
        Check(r.Outcome == "completed" && !r.Holds && r.Trigger == "goal_done" && AIStepResult.WhyEnded(r, now) == "완료 · 방금 — 이미 칸 (4,-9)에 있음(0.4칸)",
            "SR-L1 the met step's result: completed (not held), why_ended '완료 · 방금 — 이미 칸 …에 있음'");
        var last = AIStepResult.SettleSteps(r, true, true, false, false);
        var mid = AIStepResult.SettleSteps(r, true, false, false, false);
        Check(last.Contains(SettleStep.PlanEnd) && !last.Contains(SettleStep.Hold) && last.FindAll(s => s == SettleStep.Report).Count == 1
            && mid.Contains(SettleStep.Advance) && !mid.Contains(SettleStep.Report) && !mid.Contains(SettleStep.Hold),
            "SR-L1 a met last step ends the plan (one plan_done), a met middle step goes on without a call — never held");

        string pl = Src("AIPlanner.cs"), sr = Src("AIPlanner.StepResult.cs"), places = Src("AIPlaces.cs");
        string scs = Between(pl, "private static void StepCannotStart(", "\n    }\n"), met = Between(sr, "private static void StepMet(", "\n    }\n");
        string prep = Between(pl, "private static (StepStart outcome, string reason) PreparePlannedStep(", "\n    }\n");
        Check(places.Contains("if (r.Kind == \"here\") return AIStepRefusal.MetWords(\"goto here — 이미 지금 자리\");")
            && places.Contains("if (Arrived(server, player, t, out float d)) return AIStepRefusal.MetWords($\"이미 {t.Label}에 있음({d:F1}칸)\");")
            && pl.Contains("AIBase.HomeArrive ? null : AIStepRefusal.MetWords(\"이미 기지에 있음\");"),
            "SR-L1 the checks that refuse a step whose aim already holds mark it (goto here, goto arrived, home at the base)");
        Check(scs.IndexOf("if (mark.Met) { StepMet(server, player, st, bad, queue); return; }", StringComparison.Ordinal) >= 0
            && scs.IndexOf("mark.Met", StringComparison.Ordinal) < scs.IndexOf("Path = StepPath.CannotStart", StringComparison.Ordinal)
            && met.Contains("Path = StepPath.Finished") && met.Contains("Detail = words") && met.Contains("Settle(server, player, DecideNow(") && !met.Contains("Report(") && !met.Contains("Hold"),
            "SR-L1 StepCannotStart passes a met step over as done (Finished through Settle), before the CannotStart result");
        Check(prep.IndexOf("AIStepRefusal.Clear();", StringComparison.Ordinal) >= 0 && prep.IndexOf("AIStepRefusal.Clear();", StringComparison.Ordinal) < prep.IndexOf("StoreRouteGate(", StringComparison.Ordinal)
            && pl.Contains("AIStepRefusal.Clear(); recheck = CheckGoal(server, player, c0.Do,"),
            "SR-L1 the mark is the step's own check's: cleared before a plan step's gates and before a received step 1's recheck");
    }
}
