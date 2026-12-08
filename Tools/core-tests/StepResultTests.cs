// 막힘 결과 (2026-12-02 설계 3판): the step result decided in one place (Core/AIStepResult), the held plan (Core/AIPlanHold), the
// real-clock words (Core/AIClockWords), and how the planner applies them (AIPlanner.StepResult.cs, read as source).
using System;
using System.Collections.Generic;
using System.IO;

public static partial class StepResultTests
{
    static void Check(bool ok, string what) => Program.Check(ok, what);

    public static void Run()
    {
        Decide();
        Clock();
        Settle();
        Held();
        Exp();
        Words();
        Wiring();
        HeldWiring();
        Area();
        K3Side();
        HeldShares();
        HeldReport();
        LiveFix();
        LiveFix2();
    }

    static StepEndIn In(StepPath p, string step = "craft CopperBar 2", string d = "craft") => new StepEndIn
    {
        Path = p, Step = step, Source = "llm:a#4", GoalDo = d, InPlan = true, PlanAt = 2, PlanOf = 7, DoneN = -1, GroundCut = -1, HeldCut = -1, Unix = 0,
    };

    static void Decide()
    {
        var f = AIStepResult.Decide(In(StepPath.Finished));
        Check(f.Outcome == "completed" && f.Word == "완료" && f.Trigger == "goal_done" && f.GoesOn && !f.Holds, "SR-D1 Finished: completed, 완료, goal_done, goes on");

        var x = In(StepPath.AreaEnd, "farm HeartBerrySeed rect:3,3,5,5 mode=plant", "farm"); x.AreaStep = true; x.DoneN = 4; x.GroundCut = 0; x.HeldCut = 0;
        var a0 = AIStepResult.Decide(x);
        Check(a0.Outcome == "completed" && a0.DoneN == 4 && a0.DoneM == 4 && AIStepResult.Head(a0) == "완료(된 칸 4/4)" && a0.GoesOn, "SR-D2 AreaEnd nothing left: 완료(된 칸 4/4), goes on");
        x.DoneN = 0; x.GroundCut = 9;
        x.CutTiles = new List<(int, int, string)> { (3, 3, "Crystal"), (3, 4, "Crystal"), (3, 5, "Crystal"), (4, 3, "Crystal") };
        var a9 = AIStepResult.Decide(x);
        Check(a9.Outcome == "blocked" && a9.Word == "막힘" && a9.Trigger == "goal_stalled" && a9.Holds && a9.DoneN == 0 && a9.DoneM == 9 && a9.Cls == "ground_mismatch" && a9.PlaceBound,
            "SR-D2 AreaEnd 9 tiles of a ground that does not fit: 막힘(된 칸 0/9), goal_stalled, held, ground_mismatch, place-bound");
        Check(a9.Where == "안 된 칸 (3,3) (3,4) (3,5) 외 6칸" && a9.What == "", "SR-D2 the tiles not done in Where (3 and the rest counted), What empty");
        x.DoneN = 6; x.GroundCut = 3; x.CutTiles = null;
        Check(AIStepResult.Head(AIStepResult.Decide(x)) == "막힘(된 칸 6/9)", "SR-D3 6 done and 3 not done: 6/9");
        x.GroundCut = 0; x.HeldCut = 2; x.DoneN = 0;
        var h2 = AIStepResult.Decide(x);
        Check(h2.Cls == "held_tiles" && h2.DoneM == 2 && h2.Holds, "SR-D3 only held tiles: held_tiles");

        var eb = In(StepPath.ExecBlocked); eb.Why = StepWhy.MaterialShort; eb.Detail = "CopperBar 6 / 필요 8";
        var b = AIStepResult.Decide(eb);
        Check(b.Cls == "cannot_craft" && b.Trigger == "goal_stalled" && b.Holds && b.What == "CopperBar 6 / 필요 8", "SR-D4 ExecBlocked short of materials: cannot_craft, goal_stalled, held");
        eb.Soft = true;
        var s = AIStepResult.Decide(eb);
        Check(s.Path == StepPath.SoftFail && s.GoesOn && s.Trigger == null && s.Handling == "건너뜀", "SR-D4 soft: SoftFail, goes on, no call of its own, 건너뜀");

        var cs = In(StepPath.CannotStart, "store CopperBar 6 base", "store");
        var c = AIStepResult.Decide(cs);
        Check(c.Cls == "no_place" && c.Trigger == "plan_step_failed" && c.Holds, "SR-D5 CannotStart store: no_place, plan_step_failed, held");
        Check(AIStepResult.Decide(In(StepPath.CannotStart, "give Wood 3 host", "give")).Cls == "no_target", "SR-D5 CannotStart give: no_target");

        var o = In(StepPath.Orphaned); o.ClearedOutcome = "system";
        var or = AIStepResult.Decide(o);
        Check(or.Word == "실행 장애" && or.Trigger == "plan_step_failed" && or.Holds, "SR-D6 Orphaned (cleared as system): 실행 장애, plan_step_failed, held");

        var u = AIStepResult.Decide(In(StepPath.Unconfirmed));
        var e = AIStepResult.Decide(In(StepPath.EmptyPass));
        var df = AIStepResult.Decide(In(StepPath.Defer));
        Check(u.Word == "결과 모름" && u.Holds && e.Outcome == "empty" && e.GoesOn && e.Handling == "빈손 넘김" && df.Outcome == "cancelled" && df.Word == "코드가 바꿈" && df.GoesOn,
            "SR-D7 Unconfirmed: 결과 모름, held; EmptyPass: empty, goes on; Defer: cancelled 코드가 바꿈, goes on");

        // SR-D8: the why_ended form, no number or ground word twice
        long now = Local(2026, 12, 2, 12, 0, 0);
        a9.Unix = now - 3; a9.Basis = "범위 다 봄 — mode plant, rect:3,3,5,5 지금 할 칸 0(범위 안 밭 9칸 모두 보임), 빈 칸 9칸은 Crystal — HeartBerrySeed는 Dirt에서만 자람";
        string w = AIStepResult.WhyEnded(a9, now);
        Check(w == "막힘(된 칸 0/9) · 방금 — 안 된 칸 (3,3) (3,4) (3,5) 외 6칸 · 근거: " + a9.Basis, "SR-D8 why_ended: head n/m · time — where · basis");
        int crystal = 0, at = 0; while ((at = w.IndexOf("Crystal", at, StringComparison.Ordinal)) >= 0) { crystal++; at++; }
        Check(w.IndexOf("Crystal", StringComparison.Ordinal) > w.IndexOf("근거:", StringComparison.Ordinal) && crystal == 1, "SR-D8 the ground word only in the basis, once");
        a9.AcceptedBy = 42; a9.Unix = Local(2026, 12, 1, 23, 10, 0);
        Check(AIStepResult.WhyEnded(a9, now).StartsWith("막힘(된 칸 0/9) · 받아들임(보고 #42) · 어제 23:10 — "), "SR-D8 accepted and yesterday");

        // Handling appears right after Head(r) and before AcceptedBy, preserving whyWord prefix extraction across boundaries
        var codeHandled = a9.Copy();
        codeHandled.Handling = "제자리로 되돌림";
        string wHandled = AIStepResult.WhyEnded(codeHandled, now);
        Check(wHandled.StartsWith("막힘(된 칸 0/9) · 제자리로 되돌림 · 받아들임(보고 #42) · 어제 23:10 — "),
            "SR-D8 WhyEnded places Handling right after Head and before AcceptedBy: " + wHandled);
        var noTimeNoAcc = In(StepPath.ExecBlocked); noTimeNoAcc.Unix = 0; noTimeNoAcc.Detail = "길 막힘";
        var rNoTime = AIStepResult.Decide(noTimeNoAcc);
        rNoTime.Handling = "다른 상자로 다시";
        string wBoundary = AIStepResult.WhyEnded(rNoTime, now);
        Check(wBoundary == "막힘 · 다른 상자로 다시 — 길 막힘",
            "SR-D8 WhyEnded with Unix <= 0 and AcceptedBy == 0 still emits Handling cleanly: " + wBoundary);
        var rEmpty = AIStepResult.Decide(In(StepPath.EmptyPass));
        string wEmptyNoTime = AIStepResult.WhyEnded(rEmpty, now);
        rEmpty.Unix = now - 5;
        string wEmptyTimed = AIStepResult.WhyEnded(rEmpty, now);
        var whyHeadMatch = System.Text.RegularExpressions.Regex.Match(wEmptyTimed, @"^([^·—]+?) · ");
        string normalizedWhyWord = whyHeadMatch.Success
            ? System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(whyHeadMatch.Groups[1].Value, @"\s+\d+/\d+.*$", ""), @"\(.*$", "").Trim()
            : "";
        Check(wEmptyNoTime == "빈손 꺼내기(완료 아님) · 빈손 넘김"
              && wEmptyTimed == "빈손 꺼내기(완료 아님) · 빈손 넘김 · 방금"
              && normalizedWhyWord == "빈손 꺼내기",
            "SR-D8 EmptyPass WhyEnded includes Handling and normalizes to '빈손 꺼내기' for whyWord: " + wEmptyTimed);

        // SR-D9: the n-th block of the held line; the 30-minute repeat words only on the first
        b.AgainN = 2; b.AgainWords = "직전 계획과 같은 단계·같은 부족으로 2번째 막힘";
        Check(AIStepResult.WhyEnded(b, 0).Contains(b.AgainWords), "SR-D9 first block of the line: the BlockRepeat words are in why_ended");
        b.Nth = 2;
        Check(!AIStepResult.WhyEnded(b, 0).Contains(b.AgainWords), "SR-D9 Nth ≥ 2: the BlockRepeat words left out");
        Check(AIStepResult.StoppedWhy(b, true) == "붙잡힘 — 막힘, 까닭은 why_ended · 같은 단계 2번째 막힘", "SR-D9 StoppedWhy: '붙잡힘 — … 같은 단계 2번째 막힘'");
        Check(AIStepResult.DroppedWhy("hold", a9) == "버림(hold) — 막힘(된 칸 0/9)", "SR-D9 DroppedWhy: '버림(hold) — …'");
        Check(AIStepResult.EventLine(a9, false) == "계획 2/7단계 막힘: farm HeartBerrySeed rect:3,3,5,5 mode=plant (된 칸 0/9)", "SR-D9 the event line: the result word and n/m, no reason");
        Check(AIStepResult.OrderNote(c) == "store CopperBar 6 base 막힘(계획 2/7단계)", "SR-D9 host_order note: the step, the word, k/n");
        Check(AIStepResult.PlaceBoundCls("ground_mismatch") && AIStepResult.PlaceBoundCls("held_tiles") && !AIStepResult.PlaceBoundCls("cannot_craft"), "SR-D9 place-bound classes");
        Check(AIStepResult.OutcomeWord("cancelled", EndBy.Host) == "호스트가 취소" && AIStepResult.OutcomeWord("cancelled", EndBy.Hold) == "내려놓음(hold)"
            && AIStepResult.OutcomeWord("cancelled", EndBy.Code) == "코드가 바꿈" && AIStepResult.OutcomeWord("cancelled", EndBy.None) == "코드가 바꿈", "SR-D9 cancelled by EndBy value");
        var ge = b.ToGoalEnd();
        Check(ge.Result == b && ge.Outcome == "blocked" && ge.Cls == "cannot_craft", "SR-D9 ToGoalEnd carries the result, outcome and class");
    }

    // local time → unix (the clock words are by the local day)
    static long Local(int y, int mo, int d, int h, int mi, int s) => new DateTimeOffset(new DateTime(y, mo, d, h, mi, s, DateTimeKind.Local)).ToUnixTimeSeconds();

    static void Clock()
    {
        long now = Local(2026, 12, 2, 12, 0, 0);
        Check(AIClockWords.Rel(now - 89, now) == "방금" && AIClockWords.Rel(now - 90, now) == "2분 전" && AIClockWords.Rel(now - 5399, now) == "90분 전", "SR-C1 same day: 방금 under 90 s, N분 전 under 5400 s");
        Check(AIClockWords.Rel(now - 5400, now) == "2시간 전", "SR-C1 N시간 전");
        Check(AIClockWords.Rel(Local(2026, 12, 1, 23, 10, 0), now) == "어제 23:10", "SR-C2 the day before: 어제 HH:MM");
        Check(AIClockWords.Rel(Local(2026, 11, 14, 20, 5, 0), now) == "11/14 20:05", "SR-C2 before: M/D HH:MM");
        Check(AIClockWords.Rel(0, now) == "" && AIClockWords.Rel(-5, now) == "", "SR-C3 no time: empty");
    }

    static string Steps(List<SettleStep> l) => string.Join(">", l);

    static void Settle()
    {
        var blocked = AIStepResult.Decide(In(StepPath.ExecBlocked));
        Check(Steps(AIStepResult.SettleSteps(blocked, true, false, false, true)) == "RecordLast>K3Decide>Hold>TidyHeld>OrderNote>EventLine>Report>IdleOrK3Side",
            "SR-S0 blocked in a plan: record, K3, hold, T3 keep, order note, event, report, then the idle work or the K3 gather");
        Check(Steps(AIStepResult.SettleSteps(null, true, false, false, false, true)) == "K3SideEnd>EventLine>IdleStart", "SR-S0 the K3 gather beside a held plan ended: no report, the last result stays");
        Check(Steps(AIStepResult.SettleSteps(blocked, true, false, true, false)) == "RecordLast>CodeHandled", "SR-S0 a block the code handles: recorded, nothing else");
        string accept = Between(Between(Src("AIPlanner.StepResult.cs"), "private static HeldAnswerOutcome HeldAnswer(", "\n    }\n"), "var res = S.Plan.Held.Result;", "\n    }");
        string acceptLast = Between(accept, "if (!S.Plan.AcceptHeld())", "return HeldAnswerOutcome.AcceptedClosed;");
        Check(acceptLast.Contains("BagTidyPlanDone(src);") && acceptLast.Contains("IdleStart(server, player, ") && !accept.Contains("Report(") && !accept.Contains("= \"plan_done\"")
            && Between(accept, "return HeldAnswerOutcome.AcceptedClosed;\n        }", "return HeldAnswerOutcome.AcceptedNext;").Contains("S._planNext = true;"),
            "SR-S0 the accepted last step (HeldAnswer): the plan closes, its names end, the idle work, no report; with a next step: on at the next tick");
        var done = AIStepResult.Decide(In(StepPath.Finished));
        Check(Steps(AIStepResult.SettleSteps(done, true, false, false, false)) == "RecordLast>EventLine>Advance", "SR-S0 done with a next step: on, no report");
        Check(Steps(AIStepResult.SettleSteps(done, true, true, false, false)).EndsWith("PlanEnd>OrderNote>EventLine>IdleStart>Report"), "SR-S0 the last step done: the plan ends and reports");
        string sr = Src("AIPlanner.StepResult.cs");
        Check(sr.Contains("AddEvent($\"계획 {S.Plan.Count}단계를 모두 끝냄\", true);") && !sr.Contains("(마지막: {r.Step})") && AIStepResult.EventLine(done, false) == "계획 2/7단계 완료: craft CopperBar 2",
            "SR-S0 a plan's end: one line names the last step (its event line), the plan-end line only says the plan ended");
        Check(AIPlanHoldRules.LineEnds("craft X", "craft X", true) && !AIPlanHoldRules.LineEnds("craft X", "craft X", false) && !AIPlanHoldRules.LineEnds("craft X", "craft Y", true) && !AIPlanHoldRules.LineEnds(null, "craft X", true)
            && Between(sr, "if (inPlan)\n        {", "if (r.Path == StepPath.SoftFail)").Contains("if (AIPlanHoldRules.LineEnds(S.HoldLine.text, S.Plan.Current?.Text ?? r.Step, ended)) S.HoldLine = default;"),
            "SR-S0 the step of the held line done (or gone on): the line ends, a later block of the same text is the first again");
    }

    static ExpRun Run(string run, string key, string outcome, string cls, double play1, long t1 = 0, string cause = "")
        => new ExpRun { run = run, key = key, kind = "farm", item = "HeartBerrySeed", outcome = outcome, cls = cls, cause = cause, play0 = play1 - 40, play1 = play1, t1 = t1, secs = 40, source = "llm:a#4" };

    static void Exp()
    {
        var r = Run("s1.1", "farm:HeartBerrySeed", "blocked", "ground_mismatch", 1000); r.doneN = 0; r.doneM = 9;
        var back = ExpRun.From(ExpJson.Parse(r.ToJson()) as Dictionary<string, object>);
        var old = Run("s1.2", "farm:HeartBerrySeed", "completed", "", 1000);
        Check(back != null && back.doneN == 0 && back.doneM == 9 && r.ToJson().Contains("\"done_n\":0,\"done_m\":9") && !old.ToJson().Contains("done_n")
            && ExpRun.From(ExpJson.Parse(old.ToJson()) as Dictionary<string, object>).doneM == -1, "SR-X1 ExpRun done_n / done_m round trip; a run without them writes its line as before");

        var book = new ExpBook(); book.Add(r);
        long now = Local(2026, 12, 2, 12, 0, 0);
        string withT = ExpReport.Build(book, new ExpCond(), 1003, null, null, unixNow: now);
        string noUnix = ExpReport.Build(book, new ExpCond(), 1003, null, null);
        Check(noUnix.Contains("\"방금 farm:HeartBerrySeed(LLM) → 막힘(땅이 씨앗과 안 맞음) 0/9, 40초"), "SR-X2 the recent line: result word, class, n/m (no real now: the play time as before)");
        r.t1 = now - 7200;
        string real = ExpReport.Build(book, new ExpCond(), 1003, null, null, unixNow: now);
        Check(real.Contains("\"2시간 전 farm:HeartBerrySeed") && real.Contains("마지막 2시간 전 막힘"), "SR-X2 t1 known: the real-clock time (recent and by_goal 마지막), not the play time");
        r.t1 = 0;
        Check(ExpReport.Build(book, new ExpCond(), 1003, null, null, unixNow: now).Contains("\"방금 farm:HeartBerrySeed"), "SR-X2 t1 0: the play time as before");

        // SR-X3: a place-bound block is not judged; the same key's craft block is
        var pbBook = new ExpBook(); pbBook.Add(r);
        string pb = ExpReport.KeyPart(pbBook.ByKey["farm:HeartBerrySeed"], new ExpCond(), 1003, null, null);
        Check(pb.Contains("\"block\":\"없음\"") && pb.Contains("자리에 묶인 막힘 1번(땅이 씨앗과 안 맞음) — 그 자리만의 사실(판정 밖)") && ExpReport.BlocksSinceDone(pbBook.ByKey["farm:HeartBerrySeed"]).Count == 0,
            "SR-X3 ground_mismatch: block 없음, the note counts it as the place's fact");
        var ck = new ExpBook(); var c1 = Run("s1.3", "craft:CopperBar", "blocked", "cannot_craft", 1000); c1.kind = "craft"; c1.item = "CopperBar"; ck.Add(c1);
        Check(ExpReport.KeyPart(ck.ByKey["craft:CopperBar"], new ExpCond(), 1003, null, null).Contains("\"block\":\"풀리지 않음\""), "SR-X3 cannot_craft on its own: 풀리지 않음 (the verdict as before)");

        Check(ExpReport.OutcomeKo("cancelled", EndBy.Host) == "호스트가 취소" && ExpReport.OutcomeKo("cancelled", EndBy.Hold) == "내려놓음(hold)"
            && ExpReport.OutcomeKo("cancelled", EndBy.Code) == "코드가 바꿈" && ExpReport.OutcomeKo("cancelled", EndBy.None) == "코드가 바꿈"
            && ExpReport.OutcomeKo("", EndBy.None) == "결과 모름" && ExpReport.OutcomeKo("empty") == "빈손 꺼내기(완료 아님)",
            "SR-X4 OutcomeKo: cancelled by EndBy value (host / hold / code), unknown 결과 모름");
        // Legacy load conversion edge cases and explicit "by" precedence over cause
        ExpRun LoadRun(string json) => ExpRun.From(ExpJson.Parse(json) as Dictionary<string, object>);
        var legStop = LoadRun("{\"run\":\"l1\",\"key\":\"gather:Wood\",\"outcome\":\"cancelled\",\"cause\":\"/ai stop\"}");
        var legStopExtra = LoadRun("{\"run\":\"l2\",\"key\":\"gather:Wood\",\"outcome\":\"cancelled\",\"cause\":\"/ai stop x\"}");
        var legGoal = LoadRun("{\"run\":\"l3\",\"key\":\"gather:Wood\",\"outcome\":\"cancelled\",\"cause\":\"/ai goalXYZ\"}");
        var legHold = LoadRun($"{{\"run\":\"l4\",\"key\":\"gather:Wood\",\"outcome\":\"cancelled\",\"cause\":{ExpJson.S(ExpRun.UpperHoldWhy + "기다림")}}}");
        var legOther = LoadRun("{\"run\":\"l5\",\"key\":\"gather:Wood\",\"outcome\":\"cancelled\",\"cause\":\"꺼내기 미룸: x\"}");
        var explicitBy = LoadRun("{\"run\":\"l6\",\"key\":\"gather:Wood\",\"outcome\":\"cancelled\",\"by\":\"hold\",\"cause\":\"/ai stop\"}");
        Check(legStop.by == EndBy.Host && legStopExtra.by == EndBy.Code && legGoal.by == EndBy.Host && legHold.by == EndBy.Hold && legOther.by == EndBy.Code
              && explicitBy.by == EndBy.Hold && ExpReport.OutcomeKo(explicitBy.outcome, explicitBy.by) == "내려놓음(hold)",
            "SR-X4 ExpRun.From converts legacy cancelled records accurately and prefers stored by over cause");
        // End-to-end persistence parity: immediate, goals.jsonl reload, and events.jsonl rebuild (both explicit By and By=None)
        string tmpDir = Path.Combine(Path.GetTempPath(), "exp-by-" + Guid.NewGuid().ToString("N"));
        try
        {
            var rec = new ExpRecorder(tmpDir, "w", "c") { Clock = () => 1000 };
            rec.Load();
            var gHost = new object(); rec.GoalStart(gHost, null, "gather:Wood", "gather", "Wood", 5, "llm:a#1", new ExpCond());
            rec.GoalEnd(gHost, "/ai stop", "cancelled", null, 0, new ExpCond(), null, false, new ExpEndExtra { by = EndBy.Host });
            var gNone = new object(); rec.GoalStart(gNone, null, "gather:CopperOre", "gather", "CopperOre", 5, "llm:a#2", new ExpCond());
            rec.GoalEnd(gNone, "K3 곁 원료 캐기 끝: 위쪽 답", "cancelled", null, 0, new ExpCond(), null, false, new ExpEndExtra { by = EndBy.None });
            var gShort = new object(); rec.GoalStart(gShort, null, "follow", "follow", "", 0, "host", new ExpCond());
            rec.GoalEnd(gShort, "/ai stop", -1, new ExpCond());
            var gHoldOverride = new object(); rec.GoalStart(gHoldOverride, null, "gather:TinOre", "gather", "TinOre", 5, "llm:a#3", new ExpCond());
            rec.GoalEnd(gHoldOverride, "/ai stop", "cancelled", null, 0, new ExpCond(), null, false, new ExpEndExtra { by = EndBy.Hold });
            string goalsDisk = File.ReadAllText(Path.Combine(tmpDir, "goals.jsonl"));
            string WordsOf(ExpBook bk) => string.Join("|", bk.Rows.ConvertAll(x => $"{x.run}:{x.by}:{ExpReport.OutcomeKo(x.outcome, x.by)}"));
            string wNow = WordsOf(rec.Book);
            var recGoals = new ExpRecorder(tmpDir, "w", "c") { Clock = () => 1000 }; recGoals.Load();
            string wGoals = WordsOf(recGoals.Book);
            File.Delete(Path.Combine(tmpDir, "goals.jsonl"));
            var recEv = new ExpRecorder(tmpDir, "w", "c") { Clock = () => 1000 }; recEv.Load();
            string wEv = WordsOf(recEv.Book);
            Check(wNow == wGoals && wGoals == wEv && rec.Book.Rows.Count == 4 && goalsDisk.Contains("\"by\":\"hold\"")
                  && rec.Book.Rows[0].by == EndBy.Host && rec.Book.Rows[1].by == EndBy.Code && rec.Book.Rows[2].by == EndBy.Host && rec.Book.Rows[3].by == EndBy.Hold,
                $"SR-X4 persisted EndBy matches across immediate, goals.jsonl reload, and events.jsonl rebuild [{wNow}]");
        }
        finally { try { Directory.Delete(tmpDir, true); } catch { } }
        Check(ExpReport.ClsKo("ground_mismatch") == "땅이 씨앗과 안 맞음" && ExpReport.ClsKo("held_tiles") == "실패해 잠시 빼 둔 칸" && ExpReport.ClsKo("no_target") == "받는 사람 없음"
            && ExpReport.ClsKo("no_spot") == "놓을 칸 없음" && ExpReport.ClsKo("no_item") == "가방에 없음" && ExpReport.ClsKo("stalled") == "진척 없음", "SR-X4 the new class words");
    }

    // SR-W: the bridge's memrender.mjs words are the C# table's
    static void Words()
    {
        string src = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "memrender.mjs")).Replace("\r\n", "\n");
        Dictionary<string, string> Table(string name)
        {
            var d = new Dictionary<string, string>();
            int at = src.IndexOf("const " + name + " = {", StringComparison.Ordinal); if (at < 0) return d;
            int end = src.IndexOf("};", at, StringComparison.Ordinal);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(src.Substring(at, end - at), "(\\w+): '([^']*)'")) d[m.Groups[1].Value] = m.Groups[2].Value;
            return d;
        }
        var outKo = Table("OUT_KO"); var clsKo = Table("CLS_KO");
        bool same = true;
        foreach (var o in new[] { "completed", "blocked", "exhausted", "replaced", "system", "unknown", "empty" }) same &= outKo.TryGetValue(o, out var w) && w == AIStepResult.OutcomeWord(o, EndBy.None);
        Check(same, "SR-W OUT_KO = AIStepResult.OutcomeWord (every outcome but cancelled, which splits by who ended it)");
        Check(src.Contains("if (c === '/ai stop' || c.startsWith('/ai goal')) return '호스트가 취소';") && src.Contains("if (c.startsWith('" + ExpRun.UpperHoldWhy + "')) return '내려놓음(hold)';") && src.Contains("return '코드가 바꿈';")
            && AIStepResult.OutcomeWord("cancelled", EndBy.Host) == "호스트가 취소" && AIStepResult.OutcomeWord("cancelled", EndBy.Hold) == "내려놓음(hold)" && AIStepResult.OutcomeWord("cancelled", EndBy.Code) == "코드가 바꿈",
            "SR-W memrender outWord matches OutcomeWord cancelled wording across host / hold / code");
        bool cls = true;
        foreach (var c in new[] { "no_target", "no_spot", "no_item", "stalled", "ground_mismatch", "held_tiles", "wrong_where", "root_covered", "tool_weak", "no_source", "cannot_craft", "only_wait", "no_place" }) cls &= clsKo.TryGetValue(c, out var w) && w == ExpReport.ClsKo(c);
        Check(cls, "SR-W CLS_KO = ExpReport.ClsKo (the new words and the old ones they share)");
    }

    static List<PlanStep> Plan3() => new List<PlanStep> { new PlanStep("gather", "Wood", 5), new PlanStep("craft", "WoodPlank", 2), new PlanStep("give", "WoodPlank", 2, "host") };

    static void Held()
    {
        var q = new AIPlanQueue(); var steps = Plan3();
        q.Set("llm:a#4", steps); q.Advance();
        var code = new PlanStep("take", "Wood", 1); q.InsertBefore(q.Count, new List<PlanStep> { code });
        q.Pause("x");
        var r = AIStepResult.Decide(In(StepPath.ExecBlocked));
        q.Hold(r, 10f);
        Check(!q.Active && q.IsHeld && ReferenceEquals(q.HeldStep, steps[1]) && q.ByCode.Contains(code) && q.Paused == null, "SR-H1 Hold: not running, held at the step, code steps still marked, the pause gone");
        Check(q.Keeps && q.KeepsSource == "llm:a#4" && q.KeepsIndex == 1 && q.KeepsSteps().Count == 4, "SR-H1 Keeps*: the held plan's values");
        Check(q.HeldRest().Count == 2 && q.HeldDone().Count == 1, "SR-H1 the held plan's rest and done steps");

        Func<string, string> esc = t => t.Replace("\"", "\\\"");
        string j = q.ReportJson(esc);
        Check(j.StartsWith("{\"stopped\":{\"at\":\"craft WoodPlank 2\",\"why\":\"붙잡힘 — ") && j.Contains("\"left\":[\"give WoodPlank 2 host\""), "SR-H2 the held plan in the report: stopped at / why '붙잡힘 — …' / left");
        q.ForgetStopped();
        Check(q.ReportJson(esc).Contains("붙잡힘 — "), "SR-H2 still in the report after ForgetStopped (an answer does not forget a held plan)");

        q.ResumeHeld();
        Check(q.Active && !q.IsHeld && q.Index == 1 && ReferenceEquals(q.Current, steps[1]) && ReferenceEquals(q.RestartStep, steps[1]), "SR-H3 Resume: running, Current = the held step, marked to start again");
        var q0 = new AIPlanQueue(); var s0 = Plan3(); q0.Set("llm:a#5", s0); q0.Hold(r, 0f); q0.ResumeHeld();
        Check(q0.Index == 0 && ReferenceEquals(q0.Current, s0[0]) && ReferenceEquals(q0.RestartStep, s0[0]), "SR-H3 held at step 1 (index 0): Current is step 1, no index −1");
        var n1 = Plan3(); q0.Set("llm:a#6", n1);
        Check(q0.RestartStep == null && ReferenceEquals(q0.Current, n1[0]), "SR-H3 a set while the again waits for the lock: the mark goes (the new plan's step 1 is not started again)");
        q.Stop("x"); Check(q.RestartStep == null, "SR-H3 Stop clears the mark");

        var qa = new AIPlanQueue(); var sa = Plan3(); qa.Set("llm:a#7", sa); qa.Advance(); qa.Hold(r, 0f);
        Check(qa.AcceptHeld() && qa.Active && ReferenceEquals(qa.Current, sa[1]) && ReferenceEquals(qa.Advance(), sa[2]), "SR-H4 Accept: true, the next Advance is the next step");
        var ql = new AIPlanQueue(); var sl = Plan3(); ql.Set("llm:a#8", sl); ql.Advance(); ql.Advance(); ql.Hold(r, 0f);
        Check(!ql.AcceptHeld() && !ql.Active && !ql.IsHeld, "SR-H4 Accept of the last step: false, the plan cleared at once");

        var qr = new AIPlanQueue(); var sr = Plan3(); qr.Set("llm:a#9", sr); qr.Advance(); qr.Hold(r, 0f);
        qr.ReleaseHeld(AIStepResult.DroppedWhy("hold", r));
        Check(!qr.IsHeld && ReferenceEquals(qr.StoppedAt, sr[1]) && qr.StoppedWhy.StartsWith("버림(hold) — ") && qr.StoppedRest.Count == 1, "SR-H5 Release: the stopped record '버림(…) —'");
        qr.ForgetStopped();
        Check(qr.ReportJson(esc) == "null", "SR-H5 shown once (forgotten after the next answer)");
        var qs = new AIPlanQueue(); qs.Set("llm:a#10", Plan3()); qs.Hold(r, 0f); qs.Set("llm:a#11", Plan3());
        Check(!qs.IsHeld && qs.StoppedWhy == null, "SR-H5 Set empties the held plan and the stopped record");

        Check(AIPlanHoldRules.OnAnswer("keep", false, false, true) == AIPlanHoldRules.HeldAct.Resume
            && AIPlanHoldRules.OnAnswer("keep", true, true, true) == AIPlanHoldRules.HeldAct.Accept
            && AIPlanHoldRules.OnAnswer("keep", true, false, true) == AIPlanHoldRules.HeldAct.RejectCount
            && AIPlanHoldRules.OnAnswer("ask", false, false, true) == AIPlanHoldRules.HeldAct.Stay
            && AIPlanHoldRules.OnAnswer("ask", true, true, true) == AIPlanHoldRules.HeldAct.Accept
            && AIPlanHoldRules.OnAnswer("ask", true, false, true) == AIPlanHoldRules.HeldAct.RejectCount
            && AIPlanHoldRules.OnAnswer("keep", false, false, false) == AIPlanHoldRules.HeldAct.Stay,
            "SR-H6 the answer table: keep again / step.stop accept / step.count refused (ask too) / not seen: stay");
        Check(AIPlanHoldRules.Seen(12, 12) && !AIPlanHoldRules.Seen(11, 12) && !AIPlanHoldRules.Seen(12, 0), "SR-H6 seen: the report that first carried the held plan or later");
        Check(AIPlanHoldRules.SameLine(new PlanStep("craft", "WoodPlank", 2), new PlanStep("craft", "WoodPlank", 2)) && !AIPlanHoldRules.SameLine(new PlanStep("craft", "WoodPlank", 2), new PlanStep("craft", "WoodPlank", 3)),
            "SR-H7 SameLine: the held step's text");

        // SR-H8: the stale rule sees the held plan's key while no other real goal runs
        Check(AIPlanRules.Watching(false, false, false, false, false, true), "SR-H8 a held plan is watched");
        string src = "llm:a#4", side = src + "|k3";
        string reqKey = AIPlanRules.PlanKey(false, null, AIPlanRules.HeldView(true, false, null, null), src);
        Check(reqKey == src + "|붙잡힘", "SR-H8 the held report's key");
        Func<bool, bool, string, string, string> now = (held, goalReal, goalSrc, k3) =>
        {
            bool hv = AIPlanRules.HeldView(held, goalReal, goalSrc, k3);
            return AIPlanRules.PlanNow(false || hv, AIPlanRules.PlanKey(false, null, hv, src), null, goalReal);
        };
        Check(!AIPlanRules.RevStale(20, 21, reqKey, now(true, true, side, side)) && !AIPlanRules.RevStale(20, 22, reqKey, now(true, false, null, side)),
            "SR-H8 the K3 gather started (R+1) and ended (R+2) after the held report: its answer is not stale");
        Check(AIPlanRules.RevStale(20, 23, reqKey, AIPlanRules.PlanNow(true, AIPlanRules.PlanKey(true, src), null, true)), "SR-H8 again (keep): the plan runs, stale");
        Check(AIPlanRules.RevStale(20, 23, reqKey, now(false, false, null, null)), "SR-H8 released or set: stale");
        Check(AIPlanRules.RevStale(20, 21, reqKey, now(true, true, "host", side)), "SR-H8 another real goal while held: no held key, stale");
        Check(AIPlanRules.PlanKey(true, src) == src && AIPlanRules.PlanKey(false, src) == null, "SR-H8 the defaults keep the old keys");
    }

    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? s.Substring(i) : s.Substring(i, j - i); }

    // SR-S1~S6: every end path goes through Decide and the one Settle
    static void Wiring()
    {
        string goals = Src("AIGoals.cs"), pl = Src("AIPlanner.cs"), sr = Src("AIPlanner.StepResult.cs"), share = Src("AIPlanner.Share.cs"), route = Src("AIPlanner.StoreRoute.cs"), smelt = Src("AIPlanner.SmeltOverlap.cs"), cs = Src("AIBrain.CraftScript.cs");
        string endGoal = Between(goals, "public static void EndGoal(World server, Entity player, float now, StepEndIn x", "\n    }\n");
        int dec = endGoal.IndexOf("var r = AIPlanner.DecideNow(x);", StringComparison.Ordinal), clr = endGoal.IndexOf("ClearGoal(r.ToGoalEnd());", StringComparison.Ordinal), set = endGoal.IndexOf("AIPlanner.Settle(server, player, r);", StringComparison.Ordinal);
        Check(dec > 0 && clr > dec && set > clr, "SR-S1 EndGoal: Decide, then the goal cleared with the result, then Settle");
        Check(Between(goals, "public static bool CheckDone(", "\n    }\n").Contains("EndGoal(server, player, now, EndIn(StepPath.Finished, detail, ExpRun.ProgramCompletedWhy)")
            && Between(goals, "public static bool CheckDone(", "\n    }\n").Contains("EndIn(StepPath.Unconfirmed, unconfirmed,")
            && Between(goals, "public static void FinishChosen(", "\n    }\n").Contains("EndIn(StepPath.Finished, detail, ExpRun.ChosenCompletedWhy)")
            && Between(goals, "public static void EndBlocked(", "\n    }\n").Contains("EndIn(StepPath.ExecBlocked, why,")
            && cs.Contains("AIGoals.EndBlocked(server, player, now, why, d.BlockedKind, againN, again);") && cs.Contains("AIGoals.EndIn(StepPath.Finished, d.CompletedWhy, ExpRun.ProgramCompletedWhy)"),
            "SR-S1 CheckDone (completed / not confirmed), FinishChosen, EndBlocked (with the ① rules' kind and the repeat count) and the craft rules' completion go through EndGoal(StepEndIn)");
        string scs = Between(pl, "private static void StepCannotStart(", "\n    }\n");
        Check(scs.Contains("Path = StepPath.CannotStart") && scs.Contains("AIExperience.StepNotStarted(server, player, st, r);") && scs.Contains("Settle(server, player, r, queue);") && !scs.Contains("S.Plan.Stop("),
            "SR-S2 StepCannotStart: the CannotStart result, its experience line, Settle (queued inside Apply)");
        string tick = Between(pl, "public static void Tick(World server, Entity player, float now)", "TickGear(server, player, now);");
        Check(tick.Contains("Path = StepPath.Orphaned") && tick.Contains("ClearedOutcome = mine ? lc.Outcome : null") && !tick.Contains("S.Plan.Stop(") && goals.Contains("if (real) LastCleared = (Goal.source, e.Outcome, e.Cls, e.Why, e.By, ") && tick.Contains("ClearedBy = mine ? lc.By : EndBy.None"),
            "SR-S3 a goal cleared outside the plan: the Orphaned result with the end it was cleared with (AIGoals.LastCleared), through Settle");
        string soft = Between(share, "private static void SoftSkip(", "\n    }\n");
        Check(soft.Contains("Path = StepPath.SoftFail") && soft.Contains("Settle(server, player, r);") && !soft.Contains("AddEvent(") && !soft.Contains("OnGoalEnded("),
            "SR-S4 SoftSkip: the SoftFail result through Settle (no event of its own, no OnGoalEnded call back)");
        Check(share.Contains("AIGoals.EndGoal(server, player, now, AIGoals.EndIn(StepPath.EmptyPass,") && !share.Contains("ClearGoal(new GoalEnd(\"빈손 꺼내기")
            && smelt.Contains("AIGoals.EndIn(StepPath.Defer, \"꺼내기 미룸 — \" + why,")
            && Between(route, "case ExpandNext.Blocked:", "default:").Contains("StepCannotStart(server, player, now, st, line, false);") && !Between(route, "case ExpandNext.Blocked:", "default:").Contains("AddEvent(line"),
            "SR-S5 the empty take passed over (EmptyPass), the deferred take (Defer) and a store route that cannot start (its words the reason, not an event) go through the one place");
        string ended = Between(pl, "public static void OnGoalEnded(", "\n    }\n");
        Check(ended.Contains("Settle(server, player, DecideNow(new StepEndIn {") && !ended.Contains("S.Plan.Stop(") && !ended.Contains("Report("),
            "SR-S6 OnGoalEnded is a thin wrapper onto Decide and Settle");
        bool lastOnly = true;
        foreach (var path in Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories))
        {
            string t = File.ReadAllText(path);
            if (t.Contains("_lastWhy") || t.Contains("_lastGoalText") || t.Contains("_lastSource") || t.Contains("_lastGoalAt")) lastOnly = false;
            if (!path.EndsWith("AIPlanner.StepResult.cs") && System.Text.RegularExpressions.Regex.IsMatch(t, @"S\.Last\s*=\s*[^=]") && !t.Contains("S.Last = null;")) lastOnly = false;
        }
        Check(lastOnly && sr.Contains("        LastEnd = r;"), "SR-S6 no _lastWhy-like fields; the last result is set in AIPlanner.StepResult.cs only (Reset empties it)");
    }

    // SR-H9~H18: the held plan in the planner (source); SR-B: the brief says what the rules do
    static void HeldWiring()
    {
        string pl = Src("AIPlanner.cs"), sr = Src("AIPlanner.StepResult.cs"), bt = Src("AIPlanner.BagTidy.cs"), sbt = Src("AIShare.BagTidy.cs"), si = Src("AIPlanner.StationIntent.cs"),
            so = Src("AIPlanner.SmeltOverlap.cs"), un = Src("AIShare.Unused.cs"), route = Src("Core/AIStoreRoute.cs"), door = Src("AIBaseWidenDoorRun.cs"), widen = Src("AIBaseWidenRun.cs");
        string keepAsk = Between(pl, "if (a.decision == \"keep\" || a.decision == \"ask\")", "if (a.decision == \"hold\")");
        string held = Between(sr, "private static HeldAnswerOutcome HeldAnswer(", "\n    }\n");
        Check(keepAsk.Contains("var heldOutcome = S.Plan.IsHeld ? HeldAnswer(server, player, now, a.decision, an) : HeldAnswerOutcome.NotHandled;") && held.Contains("AIPlanHoldRules.OnAnswer(decision, an != null && an.HasStep, an != null && an.StepStop, AIPlanHoldRules.Seen(_reqReport, S.Plan.Held.FirstReport))")
            && !held.Contains("StartCurrentStep(") && !held.Contains("Report(") && held.Contains("S.Plan.ResumeHeld();") && held.Contains("S._planNext = true;"),
            "SR-H9 a keep / ask to a held plan: the answer table, again = Resume and the next tick (no start, no report inside Apply)");
        string next = Between(pl, "private static void StartNextStep(", "\n    }\n");
        Check(next.Contains("var restart = S.Plan.RestartStep; S.Plan.ClearRestart();") && next.Contains("var st = restart != null && ReferenceEquals(S.Plan.Current, restart) ? S.Plan.Current : S.Plan.Advance();")
            && next.IndexOf("AIDetonate.LockedFor(", StringComparison.Ordinal) < next.IndexOf("S.Plan.ClearRestart();", StringComparison.Ordinal),
            "SR-H10 StartNextStep starts the held step again without Advance only while it is still Current (the mark stays through the lock wait)");
        Check(pl.Contains("bool heldView = AIPlanRules.HeldView(S.Plan.IsHeld, AIBrain.Goal.IsReal, AIBrain.Goal.source, S.HeldK3Source);")
            && pl.Contains("AIPlanRules.PlanNow(S.Plan.Active || heldView, AIPlanRules.PlanKey(S.Plan.Active, S.Plan.Source, heldView, S.Plan.Held?.Source), S._ansEnded, AIBrain.Goal.IsReal)")
            && pl.Contains("S._reqPlanSource = AIPlanRules.PlanKey(S.Plan.Active, S.Plan.Source, heldView, S.Plan.Held?.Source);")
            && pl.Contains("if (S.Plan.IsHeld && S.Plan.Held.FirstReport == 0) S.Plan.Held.FirstReport = rid;"),
            "SR-H11 CheckReason and the report sent see the held key (heldView), the held plan's first report noted");
        Check(Between(pl, "public static void OnHostGoal(", "\n    }\n").Contains("else if (S.Plan.IsHeld) { S.Plan.ReleaseHeld(AIStepResult.DroppedWhy(\"호스트 /ai goal\", S.Plan.Held.Result)); S.HoldLine = default; }")
            && Between(pl, "private static void ApplyHold(", "\n    }\n").Contains("S.Plan.ReleaseHeld(AIStepResult.DroppedWhy(\"hold\", S.Plan.Held.Result)); S.HoldLine = default; }")
            && pl.Contains("S.Plan.Active || S.Plan.IsHeld || S._planNext || S.Idle.Active)"),
            "SR-H12 a host /ai goal and a stopping hold let a held plan go ('버림(…) —' once); a hold while held is a stop (work running)");
        Check(!Between(pl, "private static void IdleStart(", "\n    }\n").Contains("IdleGive") && !Src("Core/AIIdleWork.cs").Contains("class IdleGive") && bt.Contains("if (!S.Plan.IsHeld) AIShare.TidyIdleStart("),
            "SR-H13 the idle work gives nothing of a held plan and its T3 keep is filled when the plan is held, not again here");
        Check(held.Contains("if (!S.Plan.AcceptHeld())") && Between(held, "if (!S.Plan.AcceptHeld())", "return HeldAnswerOutcome.AcceptedClosed;").Contains("IdleStart(server, player, ") && !held.Contains("Report(") && held.Contains("plan closed by acceptance (no plan_done)"),
            "SR-H15 accepting the held last step closes the plan with no call: the idle work, no plan_done");
        Check(si.Contains("si.KeepCredit(S.Plan.KeepsSource);") && si.Contains("if (S.Plan.Keeps) { steps = S.Plan.KeepsSteps(); index = S.Plan.KeepsIndex; source = S.Plan.KeepsSource; }")
            && so.Contains("SmeltOverlap.TakeAheadKnown(S.Plan.KeepsSteps(), S.Plan.KeepsIndex,") && un.Contains("if (plan.HeldStep != null) left.Add(plan.HeldStep);")
            && route.Contains("if (Held != null) foreach (var s in Held.Steps) keep.Add(s);") && sbt.Contains("var rest = pl.Active ? pl.Rest() : pl.IsHeld ? pl.HeldRest() : Bag.T3Rest;"),
            "SR-H16 the places that keep what the plan keeps read the held plan too (station rows, smelt shares, gear use, store routes, tidy rest)");
        Check(held.Contains("AIPlanHoldRules.OtherGoalRefused(AIBrain.Goal.Text)") && held.Contains("AIBrain.Goal.IsReal && AIBrain.Goal.source != S.HeldK3Source"),
            "SR-H17 another real goal running: the held step is neither started again nor accepted (last_answer_rejected)");
        int carries = 0, at = 0; string all = bt + sbt; while ((at = all.IndexOf("Carry(", at, StringComparison.Ordinal)) >= 0) { carries++; at++; }
        Check(door.Contains("|| AIPlanner.PlanKeeps) return false;") && widen.Contains("&& !AIPlanner.PlanKeeps,") && pl.Contains("internal static bool PlanKeeps => S.Plan.Keeps;")
            && !all.Contains("Carry(S.Plan.Active ?") && !all.Contains("Carry(cp.Active ?") && !all.Contains("Carry(pl.Active ?") && carries == 5
            && sr.Contains("case SettleStep.TidyHeld: BagTidyHeld(); break;"),
            $"SR-H18 a held member is not an idle one for the base door craft; the five Carry calls keep the held plan's names ({carries}); T3 filled at the hold");
        // SR-B: the brief's sentences and the Core answers they describe
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
        var r = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "craft X", InPlan = true, PlanAt = 2, PlanOf = 3 });
        Check(brief.Contains("plan.stopped의 why가 '붙잡힘 —'") && AIStepResult.StoppedWhy(r, true).StartsWith("붙잡힘 — ") && brief.Contains("why가 '버림(…) —'이면") && AIStepResult.DroppedWhy("hold", r).StartsWith("버림(hold) — "),
            "SR-B the brief's '붙잡힘 —' / '버림(…) —' heads are StoppedWhy / DroppedWhy's");
        Check(brief.Contains("keep은 그 단계부터 다시 하고") && AIPlanHoldRules.OnAnswer("keep", false, false, true) == AIPlanHoldRules.HeldAct.Resume
            && brief.Contains("step.stop을 함께 쓰면 그 단계의 결과(막힘)를 받아들이고 다음 단계부터 잇는다") && AIPlanHoldRules.OnAnswer("keep", true, true, true) == AIPlanHoldRules.HeldAct.Accept
            && brief.Contains("그때 step.count는 쓰지 않는다") && AIPlanHoldRules.OnAnswer("keep", true, false, true) == AIPlanHoldRules.HeldAct.RejectCount
            && brief.Contains("붙잡힌 계획은 붙잡힌 채 둔다") && AIPlanHoldRules.OnAnswer("ask", false, false, true) == AIPlanHoldRules.HeldAct.Stay,
            "SR-B keep again / keep + step.stop accept / step.count refused / ask stays, as the brief says");
        Check(brief.Contains("붙잡힌 마지막 단계를 받아들인 것이면 묻지 않는다") && !Between(held, "if (!S.Plan.AcceptHeld())", "return HeldAnswerOutcome.AcceptedClosed;").Contains("Report(")
            && brief.Contains("계획은 그 단계에 붙잡힌 채 곧바로 묻는다") && AIStepResult.SettleSteps(r, true, false, false, false).Contains(SettleStep.Hold) && AIStepResult.SettleSteps(r, true, false, false, false).Contains(SettleStep.Report),
            "SR-B the last held step accepted asks nothing; a blocked step holds the plan and asks at once");
    }

    // SR-F1~F6: a count-less range farm step's verdict (Core/AIAreaVerdict) and its wiring (AIFarm.StepResult.cs, AIGoals.EndGoal)
    static void Area()
    {
        Func<int, int, bool> inRect = (x, y) => x >= 3 && x <= 5 && y >= 3 && y <= 5;
        var none = AIAreaVerdict.Of(4, new List<(int, int, string)>(), new List<(int, int)>(), inRect);
        Check(none.NotDone == 0 && none.DoneM == 4, "SR-F1 nothing left: m = n (완료 4/4)");
        var cut = AIAreaVerdict.Of(0, new List<(int, int, string)> { (3, 3, "Crystal"), (3, 4, "Crystal"), (9, 9, "Crystal") }, null, inRect);
        Check(cut.Ground.Count == 2 && cut.DoneM == 2, "SR-F2 a ground tile outside the range is not counted");
        var both = AIAreaVerdict.Of(6, new List<(int, int, string)> { (3, 3, "Crystal") }, new List<(int, int)> { (3, 3), (4, 4), (8, 1) }, inRect);
        Check(both.Ground.Count == 1 && both.Held.Count == 1 && both.DoneM == 8, "SR-F3 a held tile already counted as ground counts once; a held tile outside the range is not counted; m = n + not done");
        var x = new StepEndIn { Path = StepPath.AreaEnd, AreaStep = true, Step = "farm HeartBerrySeed rect:3,3,5,5 mode=plant", InPlan = true, PlanAt = 2, PlanOf = 7, DoneN = both.DoneN, GroundCut = both.Ground.Count, HeldCut = both.Held.Count, CutTiles = both.Ground, HeldTiles = both.Held };
        var r = AIStepResult.Decide(x);
        Check(AIStepResult.Head(r) == "막힘(된 칸 6/8)" && r.Cls == "ground_mismatch" && r.Holds && r.Where == "안 된 칸 (3,3) (4,4)", "SR-F4 the verdict as the step result: 막힘(된 칸 6/8), the ground first, then the held tiles");
        x.AreaGround = AIAreaVerdict.GroundSign(new List<(int, int, string)> { (3, 3, "Crystal"), (4, 4, "Dirt") }); r = AIStepResult.Decide(x);
        var h = AIStepResult.Decide(new StepEndIn { Path = StepPath.AreaEnd, AreaStep = true, DoneN = 0, GroundCut = 0, HeldCut = 2, AreaGround = AIAreaVerdict.GroundSign(new List<(int, int, string)> { (3, 3, "Dirt"), (4, 4, "Dirt") }) });
        Check(h.Cls == "held_tiles" && h.Holds && AIAreaVerdict.Sign(r) != AIAreaVerdict.Sign(h) && AIAreaVerdict.Sign(r) == AIAreaVerdict.Sign(AIStepResult.Decide(x)),
            "SR-F5 only held tiles: held_tiles; the ground signature tells the same ground from a changed one");
        string farm = Src("AIFarm.cs"), fsr = Src("AIFarm.StepResult.cs"), goals = Src("AIGoals.cs"), sr = Src("AIPlanner.StepResult.cs");
        string endGoal = Between(goals, "public static void EndGoal(World server, Entity player, float now, StepEndIn x", "\n    }\n");
        Check(farm.Contains("AreaVerdictNote(server, player, g, request, snap, area, held, rootLeft.ConvertAll(x => x.t), text);") && fsr.Contains("AIFarmSeedGround.Cut(server, player, seed, snap.bare.FindAll(t => area.Contains(t)), out _)")
            && fsr.Contains("AIAreaVerdict.Of(AILife.ConfirmedWork(g), cut,") && endGoal.IndexOf("if (x.Path == StepPath.Finished) AIFarm.AreaVerdictFor(Goal, ref x);", StringComparison.Ordinal) >= 0
            && endGoal.IndexOf("AIFarm.AreaVerdictFor(", StringComparison.Ordinal) < endGoal.IndexOf("AIPlanner.DecideNow(x)", StringComparison.Ordinal)
            && sr.Contains("r.Change = ground == S.HoldLine.ground ? \"땅이 지난 막힘 때와 같음\" : \"땅이 지난 막힘 때와 달라짐\";"),
            "SR-F6 wiring: AreaJudge notes the verdict (the same seed-ground cut as AreaAct, inside the range), every completion path's EndGoal reads it before Decide, a range blocked again says whether its ground changed");
    }

    // SR-K1~K5 (and SR-H14): K3 beside a held plan — the side gather's own source, the answers end it first, one report, its end no result
    static void K3Side()
    {
        var st = new K3State(); var q = new AIPlanQueue(); var craft = new PlanStep("craft", "CopperHelm", 1, "station:Anvil@1,0");
        q.Set("llm:a#4", new List<PlanStep> { craft, new PlanStep("give", "CopperHelm", 1, "host") });
        var g = K3Flow.Put(st, craft, new K3ShortRow { Item = "CopperBar", Missing = 3, Raw = "CopperOre", RawNeed = 3, Smelted = true }, "k", "llm:a#4", "기억 5,5", 0f, 0);
        q.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, InPlan = true }), 0f);
        Check(g != null && K3Flow.Ends(st, "llm:a#4|k3") && !K3Flow.Ends(st, "llm:a#4") && K3Flow.GoneNow(st, q) == null, "SR-K1 the side gather ends by its own source; while held nothing is gone");
        var q2 = new AIPlanQueue(); q2.Set("llm:a#4", new List<PlanStep> { craft }); q2.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, InPlan = true }), 0f);
        q2.ReleaseHeld("버림(hold) — 막힘");
        Check(K3Flow.GoneNow(st, q2) == "stop", "SR-K2 released (hold, /ai goal) → 'stop'; set → 'set' (CraftK3Tests)");
        string k3 = Src("AIPlanner.CraftK3.cs"), sr = Src("AIPlanner.StepResult.cs"), pl = Src("AIPlanner.cs"), goals = Src("AIGoals.cs");
        string sideEnd = Between(k3, "private static void K3SideEnd(", "\n    }\n"), held = Between(sr, "private static HeldAnswerOutcome HeldAnswer(", "\n    }\n");
        Check(sideEnd.Contains("AIGoals.ClearGoal(new GoalEnd(\"K3 곁 원료 캐기 끝: 위쪽 답\", \"cancelled\"));") && sideEnd.Contains("K3Ended(")
            && held.IndexOf("K3SideEnd(server, player, now,", StringComparison.Ordinal) >= 0 && held.IndexOf("K3SideEnd(", StringComparison.Ordinal) < held.IndexOf("S.Plan.ResumeHeld();", StringComparison.Ordinal)
            && pl.Contains("if (S.Plan.IsHeld) K3SideEnd(server, player, now, \"set\");") && pl.Contains("else if (S.Plan.IsHeld) { K3SideEnd(server, player, now, \"hold\");"),
            "SR-K3 / SR-H14 keep · accept · set · hold end the side goal first (its goal cleared and noted): nothing of it is left after again or accept");
        string finish = Between(k3, "private static void K3Finish(", "\n    }\n");
        Check(!k3.Contains("OnGoalEnded(") && finish.Contains("K3HoldThen(server, player, r, g);") && !finish.Contains("Report(") && !k3.Contains("InsertK3(") && !k3.Contains("ShareBeforeStep("),
            "SR-K4 a no and a yes both go to the one hold and its one report (K3HoldThen); no OnGoalEnded call back, the queue untouched");
        string endGoal = Between(goals, "public static void EndGoal(World server, Entity player, float now, StepEndIn x", "\n    }\n");
        Check(endGoal.IndexOf("if (AIPlanner.K3SideOwns(x.Source))", StringComparison.Ordinal) >= 0 && endGoal.IndexOf("AIPlanner.K3SideOwns(", StringComparison.Ordinal) < endGoal.IndexOf("AIPlanner.DecideNow(x)", StringComparison.Ordinal)
            && Between(endGoal, "if (AIPlanner.K3SideOwns(x.Source))", "if (x.Path == StepPath.Finished)").Contains("AIPlanner.K3SideEnded(server, player, done, null, x.Detail);")
            && sr.Contains("if (K3SideOwns(r.Source)) { K3SideEnded(") && k3.Contains("K3SideEnded(server, player, false, \"goal_lost\",")
            && Steps(AIStepResult.SettleSteps(null, true, false, false, false, true)) == "K3SideEnd>EventLine>IdleStart"
            && !Between(k3, "internal static void K3SideEnded(", "\n    }\n").Contains("Report(") && !Between(k3, "internal static void K3SideEnded(", "\n    }\n").Contains("S.Last"),
            "SR-K5 the side goal's end (CheckDone / FinishChosen → EndGoal, before Decide; Settle's guard; the tick for a lost goal): noted, the idle work, no report, the last result stays");
        Check(k3.Contains("goal.note = K3SideNote;") && k3.Contains("public const string K3SideNote = \"(코드: 막힌 단계를 기다리는 동안 원료 캐기)\";") && k3.Contains("끝나도 막힌 단계는 다시 하지 않고 답을 기다림"),
            "SR-K side note: goal_now.note says what the side goal is; 'not tried again' only in the event line");
    }

    // SR-HS: a held plan keeps its shared claims, its backed shares and its smelt order holds (the share publish reads Keeps*)
    static void HeldShares()
    {
        const string fur = "station:Furnace@-1,-3";
        var steps = new List<PlanStep> { new PlanStep("smelt", "CopperOre", 10, fur, mode: "put"), new PlanStep("craft", "CopperHelm", 1), new PlanStep("smelt", "CopperBar", 0, fur, mode: "take"), new PlanStep("take", "Wood", 4) };
        var q = new AIPlanQueue(); q.Set("llm:a#4", steps); q.Advance();
        var walk = new ShareWalk(); walk.Add(2, "CopperBar", 5, ShareDraw.Station, fur); walk.Add(3, "Wood", 4, ShareDraw.Chest, "chest:-2,1");
        walk.Stamp(q.Source, q.Steps(), q.Index);
        var backed = new List<ShareBacked> { new ShareBacked { Item = "CopperBar", Where = fur, Count = 5, Now = 2 } };
        var before = AIShareClaims.Derive("A", q.Source, walk, q.Steps(), q.Index, ClaimScopeKind.WholePlan, 3, backed);
        q.Hold(AIStepResult.Decide(In(StepPath.ExecBlocked, "craft CopperHelm 1")), 0f);
        Check(!q.Active && walk.Fits(q.KeepsSource, q.KeepsSteps(), q.KeepsIndex) && !walk.Fits(q.Active ? q.Source : "", new List<PlanStep>(), q.Index),
            "SR-HS1 the walk record made while the plan ran fits the held plan's Keeps* values (not the empty running ones)");
        var held = AIShareClaims.Derive("A", q.KeepsSource, walk, q.KeepsSteps(), q.KeepsIndex, ClaimScopeKind.WholePlan, 3, backed);
        Check(before.Count > 0 && held.Count == before.Count && held.TrueForAll(c => before.Exists(b => b.Item == c.Item && b.Count == c.Count)),
            "SR-HS1 the held plan's claims are those it had while running");
        var reg = new ShareRegistry();
        reg.Publish(new SharePublish { Member = "A", Index = 0, Source = q.KeepsSource, Claims = held, Backed = backed, DrawsKnown = true }, 1000);
        var e = reg.Get("A");
        Check(e != null && e.Claims.Count == held.Count && e.Backed.Count == 1 && e.Backed[0].Item == "CopperBar",
            "SR-HS2 published while held: the claims and the backed share (my put's bars my held plan still takes) stay");
        Check(reg.Count("B", "Wood", new ShareStock { ChestNow = 4 }, 1000).UsableNow == 0, "SR-HS2 another member does not see the held plan's claimed wood as free");

        string share = Src("AIShare.cs"), shares = Src("AIShare.Shares.cs"), order = Src("AIShare.SmeltOrder.cs"), dep = Src("AIShare.Deposits.cs"), psh = Src("AIPlanner.Share.cs"),
            pso = Src("AIPlanner.SmeltOrder.cs"), so = Src("AIPlanner.SmeltOverlap.cs");
        string tick = Between(share, "var backed = PutBacked(server, st, steps);", "Board.PutMember(");
        Check(share.Contains("bool keeps = st.Keeps; string source = keeps ? st.KeepsSource : \"\"; int index = st.KeepsIndex;") && share.Contains("var steps = keeps ? st.KeepsSteps() : new List<PlanStep>();")
            && tick.Contains("Source = source,") && tick.Contains("m.Walk.Fits(source, steps, index)") && tick.Contains("AIShareClaims.Derive(a.Name, source, m.Walk, steps, index,") && tick.Contains("p.DrawsKnown = !keeps || fits;")
            && !tick.Contains("st.Active") && !tick.Contains("st.Index"),
            "SR-HS3 the share publish reads the held plan (claims, Source, backed, draws) through Keeps*");
        Check(Between(shares, "private static bool PlanTakes(", "\n    }\n").Contains("if (st == null || !st.Keeps || steps == null) return false;") && Between(shares, "private static bool PlanTakes(", "\n    }\n").Contains("Math.Max(0, st.KeepsIndex)")
            && Between(shares, "private static List<ShareBacked> PutBacked(", "\n    }\n").Contains("if (!st.Keeps || steps.Count == 0) return res;"),
            "SR-HS3 PutBacked keeps my put results while my held plan still takes them");
        Check(order.Contains("var steps = st.Keeps ? st.KeepsSteps() : new List<PlanStep>();") && order.Contains("int from = st.Keeps ? st.KeepsIndex : 0;")
            && order.Contains("if (!st.Keeps || s == null) return false; int i = st.KeepsSteps().IndexOf(s); return i >= 0 && i >= st.KeepsIndex;")
            && Between(pso, "private static bool PlanTakesFromChest(", "\n    }\n").Contains("if (!S.Plan.Keeps) return false;")
            && Between(so, "private static bool PlanSmeltStep(", "\n    }\n").Contains("if (!S.Plan.Keeps) return false;") && so.Contains("PlanSmeltStep(station, output, \"take\", S.Plan.KeepsIndex, but)"),
            "SR-HS4 the smelt order's holds (signal, pickup links, OrderBacked) and the plan-takes tests read the held plan");
        string walkTick = Between(psh, "private static void ShareWalkTick(", "\n    }\n");
        Check(walkTick.IndexOf("if (S.Plan.IsHeld) return;", StringComparison.Ordinal) >= 0 && walkTick.IndexOf("if (S.Plan.IsHeld) return;", StringComparison.Ordinal) < walkTick.IndexOf("S._shareWalkSig = \"\"", StringComparison.Ordinal)
            && dep.Contains("st.Keeps ? st.KeepsIndex : int.MaxValue") && psh.Contains("w.Share = AIShare.Budget(names, S.Plan.KeepsSource);"),
            "SR-HS5 a held plan's walk record is not dropped; its deposit steps stay ahead; its walks keep its place in the order");

        // SR-HS6: the next step cannot start right after Advance and is held in the same tick — the walk record still names the step
        // before; HoldNow walks once before Hold, so the held plan's claims (take Wood @chest) stay and another member does not see them free
        const string chest = "chest:-2,1";
        var s6 = new List<PlanStep> { new PlanStep("gather", "CopperOre", 5), new PlanStep("craft", "CopperHelm", 1, "station:Workbench@0,2"), new PlanStep("take", "Wood", 4, chest), new PlanStep("craft", "WoodPlank", 4) };
        var q6 = new AIPlanQueue(); q6.Set("llm:a#6", s6);
        var old = new ShareWalk(); old.Add(2, "Wood", 4, ShareDraw.Chest, chest); old.Stamp(q6.Source, q6.Steps(), q6.Index);   // walked at step 1
        q6.Advance();   // step 2 (craft CopperHelm) cannot start
        Check(q6.Active && !q6.WalkFits(old), "SR-HS6 after Advance the walk record of the step before does not fit the plan (HoldNow walks again)");
        var again = new ShareWalk(); again.Add(2, "Wood", 4, ShareDraw.Chest, chest); again.Stamp(q6.Source, q6.Steps(), q6.Index);   // PublishShareWalk before Hold
        q6.Hold(AIStepResult.Decide(In(StepPath.CannotStart, "craft CopperHelm 1")), 0f);
        Check(!q6.Active && q6.IsHeld && q6.WalkFits(again) && !q6.WalkFits(old), "SR-HS6 the walk made before Hold fits the held plan's Keeps*; the stale one would not");
        var c6 = AIShareClaims.Derive("A", q6.KeepsSource, again, q6.KeepsSteps(), q6.KeepsIndex, ClaimScopeKind.WholePlan, 3, new List<ShareBacked>());
        var reg6 = new ShareRegistry();
        reg6.Publish(new SharePublish { Member = "A", Index = 0, Source = q6.KeepsSource, Claims = c6, DrawsKnown = true }, 1000);
        Check(c6.Exists(c => c.Item == "Wood" && c.Count == 4) && reg6.Get("A").Claims.Exists(c => c.Item == "Wood" && c.Count == 4)
            && reg6.Count("B", "Wood", new ShareStock { ChestNow = 4 }, 1000).UsableNow == 0,
            "SR-HS6 held right after Advance: the published claims keep take Wood 4 @chest, another member does not see that wood as free");
        var reg6s = new ShareRegistry();
        reg6s.Publish(new SharePublish { Member = "A", Index = 0, Source = q6.KeepsSource, Claims = new List<ShareClaim>(), DrawsKnown = false }, 1000);
        Check(reg6s.Count("B", "Wood", new ShareStock { ChestNow = 4 }, 1000).UsableNow == 4, "SR-HS6 (without the walk before Hold the claims were empty and the wood looked free)");
        var q6b = new AIPlanQueue(); q6b.Set("llm:a#6", s6); q6b.Advance();
        var run = new ShareWalk(); run.Stamp(q6b.Source, q6b.Steps(), q6b.Index);
        Check(q6b.WalkFits(run), "SR-HS6 a step blocked while running was walked at its start: the record fits, HoldNow does not walk again");
        string hold = Between(Src("AIPlanner.StepResult.cs"), "private static void HoldNow(", "\n    }\n");
        int walkAt = hold.IndexOf("if (!S.Plan.WalkFits(AIShare.MyWalk)) PublishShareWalk(server, player);", StringComparison.Ordinal), holdAt = hold.IndexOf("S.Plan.Hold(r, now);", StringComparison.Ordinal);
        Check(walkAt > 0 && holdAt > walkAt && Between(psh, "private static void PublishShareWalk(", "\n    }\n").Contains("if (!AITestSwitches.CraftScript || !S.Plan.Active) return;")
            && share.Contains("internal static ShareWalk MyWalk => M.Walk;"),
            "SR-HS6 HoldNow walks the plan once before Hold when the record does not fit (PublishShareWalk: craft script on, the plan still running)");

        // SR-HS7: the board's Wheres of a held plan (another member's idle sort leaves those chests): from the held step on
        var q7 = new AIPlanQueue(); q7.Set("llm:a#7", s6); q7.Advance();
        var runW = q7.KeepsWheresAhead();
        Check(runW.Count == 1 && runW[0] == chest, "SR-HS7 running at step 2: the places after it (its own goal holds its place)");
        q7.Hold(AIStepResult.Decide(In(StepPath.CannotStart, "craft CopperHelm 1")), 0f);
        var heldW = q7.KeepsWheresAhead();
        Check(heldW.Count == 2 && heldW.Contains("station:Workbench@0,2") && heldW.Contains(chest), "SR-HS7 held at step 2: the held step's place and the later ones");
        var sf = new SortSkipFacts { Rows = new List<SortChest> { new SortChest { Key = "c", X = -2, Y = 1 } }, OtherWheres = heldW };
        var skip = new HashSet<string>(); var why = new List<string>();
        AIChestSortIdle.Skips(sf, skip, new HashSet<string>(), why);
        Check(skip.Contains("c") && why.Exists(w => w.Contains("남의 계획")), "SR-HS7 another member's idle sort leaves the held plan's take chest");
        q7.ReleaseHeld("버림(hold) — 막힘");
        Check(q7.KeepsWheresAhead().Count == 0, "SR-HS7 a plan let go keeps no places");
        Check(Between(Src("AIShare.WorldBoard.cs"), "private static BoardMember MemberRow(", "\n    }\n").Contains("r.Wheres.AddRange(st.KeepsWheresAhead());")
            && !Src("AIShare.WorldBoard.cs").Contains("if (st.Active) for (int i = st.Index + 1;"),
            "SR-HS7 the board row's Wheres read the plan it keeps (KeepsWheresAhead)");
    }

    // SR-HD: plan_dropped stays while its owner plan is held (a set over a held plan, then that plan held too); SR-HP: the slim report's
    // pins and observed items take the held plan's steps
    static void HeldReport()
    {
        Func<string, string> esc = t => t;
        var blocked = AIStepResult.Decide(In(StepPath.ExecBlocked));
        var q = new AIPlanQueue(); q.Set("llm:a#4", Plan3()); q.Advance(); q.Hold(blocked, 0f);
        var drop = new PlanDroppedNote();
        drop.Set(AIPlanDropped.FromStopped, 7, new List<PlanStep> { new PlanStep("craft", "WoodPlank", 2), new PlanStep("give", "WoodPlank", 2, "host") }, null, null, "llm:a#7");   // the set that replaced the held plan
        q.Set("llm:a#7", new List<PlanStep> { new PlanStep("gather", "Wood", 9), new PlanStep("craft", "WoodPlank", 2) });
        Check(drop.OwnerLive(q) && drop.ForReport(8, esc, drop.OwnerLive(q)).Contains("\"from\":\"stopped_plan\"") && !drop.Settled(8, true), "SR-HD1 a set over a held plan: its plan_dropped (from the held plan) is carried while the new plan runs");
        q.Hold(blocked, 0f);
        string j = drop.ForReport(9, esc, drop.OwnerLive(q));
        Check(drop.OwnerLive(q) && j != null && !drop.Settled(9, true) && drop.Has, "SR-HD2 the new plan held at once: plan_dropped is still carried, not ended by the answer");
        q.ReleaseHeld("버림(hold) — 막힘");
        Check(!drop.OwnerLive(q) && drop.ForReport(10, esc, drop.OwnerLive(q)) != null && drop.Settled(10, true) && !drop.Has, "SR-HD3 the plan let go: shown once more, ended by that answer");
        Check(Src("AIPlanner.cs").Contains("S.PlanDrop.Mark(reportId, S.PlanDrop.OwnerLive(S.Plan));"), "SR-HD the report reads OwnerLive (Keeps / KeepsSource)");

        var qh = new AIPlanQueue(); qh.Set("llm:a#4", Plan3()); qh.Advance(); qh.Hold(blocked, 0f);
        var pins = new List<(string, string)>(); foreach (var s in qh.KeepsSteps()) pins.Add((s.Do, s.Item));
        Check(!qh.Active && pins.Count == 3 && AIReportSlim.PinKeys(pins, new List<string>()).Count > 0, "SR-HP the held plan's steps give the slim report its by_goal pins");
        string rep = Src("AIPlanReport.cs") + Src("AIReportGather.cs");
        string mfacts = Src("AIMaintenance.Facts.cs");
        Check(Between(rep, "internal static List<string> SlimPinKeys()", "\n    }\n").Contains("foreach (var st in S.Plan.KeepsSteps()) if (st != null) steps.Add((st.Do, st.Item));")
            && Between(rep, "private static HashSet<string> SlimItems()", "\n    }\n").Contains("foreach (var st in S.Plan.KeepsSteps()) if (!string.IsNullOrEmpty(st?.Item)) r.Add(st.Item);")
            && mfacts.Contains("foreach (var st in AIPlanner.Cur.Plan.KeepsSteps())") && !rep.Contains("if (S.Plan.Active) foreach (var st in S.Plan.Steps())"),
            "SR-HP the slim pins, the observed items and the maintain plan check read the held plan's steps (KeepsSteps)");

        // Held step progress preserved on PlanHeld.Done and deducted in held plan.short calculations
        var qTake = new AIPlanQueue();
        qTake.Set("llm:a#10", new List<PlanStep> { new PlanStep("take", "CopperBar", 2, "base") });
        var rTake = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "take CopperBar 2 base", Detail = "1/2개 꺼냄, 나머지 1개 없음", InPlan = true, PlanAt = 1, PlanOf = 1, Done = 1 });
        qTake.Hold(rTake, 10f);
        var takeRem = AIPlanShare.Remaining(qTake.HeldStep, qTake.Held.Done, false);
        var wEmpty = new PlanWorld { ChestRange = 10 };
        var takeShort = AIPlanMaterials.ShortText(AIPlanMaterials.Walk(new List<PlanStep> { takeRem }, wEmpty, 0));
        var wRestocked = new PlanWorld { ChestRange = 10 };
        wRestocked.Chests.Add(new PlanChest { Key = "chest:1,1", X = 1, Y = 1, Items = new Dictionary<string, int> { ["CopperBar"] = 1 } });
        var takeShortRestocked = AIPlanMaterials.ShortText(AIPlanMaterials.Walk(new List<PlanStep> { takeRem }, wRestocked, 0));
        var rCannot = AIStepResult.Decide(new StepEndIn { Path = StepPath.CannotStart, Step = "take CopperBar 2 base", InPlan = true, PlanAt = 1, PlanOf = 1, Done = 0 });
        var qCannot = new AIPlanQueue(); qCannot.Set("llm:a#11", new List<PlanStep> { new PlanStep("take", "CopperBar", 2, "base") }); qCannot.Hold(rCannot, 10f);
        Check(rTake.Done == 1 && qTake.Held.Done == 1 && takeRem.Count == 1
            && takeShort != null && takeShort.Contains("CopperBar 1 모자람") && !takeShort.Contains("CopperBar 2 모자람")
            && string.IsNullOrEmpty(takeShortRestocked)
            && AIStepResult.WhyEnded(rTake, 10).Contains("1/2개 꺼냄, 나머지 1개 없음")
            && qCannot.Held.Done == 0,
            "SR-HD4 Hold preserves Done on PlanHeld; take 1/2 held shortage is 1, clears when restocked while past why_ended stays, CannotStart stays 0");

        // Real production AIPlanner.PlanShortGather:
        //   - smelt put divides raw putUnits ONCE by recipe Per (5 ore / Per=5 = 1 bar done -> 2 bars left -> 10 CopperOre short;
        //     removing division would yield 0 left / no shortage, doubling division would yield 3 left / 15 CopperOre short)
        //   - smelt take uses output count directly without dividing by Per
        //   - gather more deducts held Done; gather total deducts 0
        //   - take deducts held Done and clears when restocked
        var psServer = new PlanShortScene.World();
        var psPlayer = new PlanShortScene.Entity();

        var smeltWorld = new PlanWorld
        {
            ChestRange = 10,
            Smelt = (output, where) => output == "CopperBar" ? new PlanSmeltCost { Station = "station:Furnace@1,1", Input = "CopperOre", Per = 5, Seconds = 20f } : null
        };
        PlanShortScene.AIPlanner.Reset(smeltWorld);
        PlanShortScene.AIPlanner.S.Plan.Set("llm:a#20", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 3, "station:Furnace@1,1", mode: "put") });
        PlanShortScene.AIPlanner.S.Plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "smelt put", InPlan = true, PlanAt = 1, PlanOf = 1, Done = 5 }), 10f);
        var fPut = new PlanShortScene.ReportFacts();
        string putShort = PlanShortScene.AIPlanner.PlanShortGather(psServer, psPlayer, fPut);

        var takeSmeltWorld = new PlanWorld
        {
            ChestRange = 10,
            Smelt = (output, where) => output == "CopperBar" ? new PlanSmeltCost { Station = "station:Furnace@1,1", Input = "CopperOre", Per = 5, Seconds = 20f } : null
        };
        PlanShortScene.AIPlanner.Reset(takeSmeltWorld);
        PlanShortScene.AIPlanner.S.Plan.Set("llm:a#21", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 2, "station:Furnace@1,1", mode: "take") });
        PlanShortScene.AIPlanner.S.Plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "smelt take", InPlan = true, PlanAt = 1, PlanOf = 1, Done = 1 }), 10f);
        string smeltTakeShort = PlanShortScene.AIPlanner.PlanShortGather(psServer, psPlayer, new PlanShortScene.ReportFacts());

        var moreWorld = new PlanWorld
        {
            ChestRange = 10,
            Craft = (item, where) => item == "WoodBridge" ? new PlanCraftCost { OutPerCall = 1, Costs = new List<(string, int)> { ("Wood", 5) } } : null
        };
        PlanShortScene.AIPlanner.Reset(moreWorld);
        PlanShortScene.AIPlanner.S.Plan.Set("llm:a#22", new List<PlanStep> { new PlanStep("gather", "Wood", 5) { CountIs = "more" }, new PlanStep("craft", "WoodBridge", 1) });
        PlanShortScene.AIPlanner.S.Plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather more", InPlan = true, PlanAt = 1, PlanOf = 2, Done = 2 }), 10f);
        string gatherMoreShort = PlanShortScene.AIPlanner.PlanShortGather(psServer, psPlayer, new PlanShortScene.ReportFacts());

        var totalWorld = new PlanWorld
        {
            ChestRange = 10,
            Craft = (item, where) => item == "WoodBridge" ? new PlanCraftCost { OutPerCall = 1, Costs = new List<(string, int)> { ("Wood", 5) } } : null
        };
        PlanShortScene.AIPlanner.Reset(totalWorld);
        PlanShortScene.AIPlanner.S.Plan.Set("llm:a#23", new List<PlanStep> { new PlanStep("gather", "Wood", 5) { CountIs = "total" }, new PlanStep("craft", "WoodBridge", 1) });
        PlanShortScene.AIPlanner.S.Plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather total", InPlan = true, PlanAt = 1, PlanOf = 2, Done = 2 }), 10f);
        string gatherTotalShort = PlanShortScene.AIPlanner.PlanShortGather(psServer, psPlayer, new PlanShortScene.ReportFacts());

        Check(putShort != null && putShort.Contains("CopperOre 10 모자람") && !putShort.Contains("CopperOre 15 모자람") && fPut.Goal.PlanShort == putShort
            && smeltTakeShort != null && smeltTakeShort.Contains("CopperBar 1 모자람") && !smeltTakeShort.Contains("CopperBar 2 모자람")
            && gatherMoreShort != null && gatherMoreShort.Contains("Wood 2 모자람")
            && string.IsNullOrEmpty(gatherTotalShort)
            && PlanShortScene.AIPlayerSpikeMod.Errors.Count == 0,
            $"SR-HD5 production PlanShortGather: smelt put ({putShort}), smelt take ({smeltTakeShort}), gather more ({gatherMoreShort}), gather total ({gatherTotalShort ?? "none"})");
    }
}
