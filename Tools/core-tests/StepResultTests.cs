// 막힘 결과 (2026-12-02 설계 3판): the step result decided in one place (Core/AIStepResult), the held plan (Core/AIPlanHold), the
// real-clock words (Core/AIClockWords), and how the planner applies them (AIPlanner.StepResult.cs, read as source).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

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
        Check(s.Path == StepPath.SoftFail && s.GoesOn && s.Trigger == null && s.Handling == StepHandling.SoftSkipped, "SR-D4 soft: SoftFail, goes on, no call of its own, 건너뜀");

        var cs = In(StepPath.CannotStart, "store CopperBar 6 base", "store");
        cs.Carried = new[] { 7 };
        var c = AIStepResult.Decide(cs);
        Check(c.Cls == "no_place" && c.Trigger == "plan_step_failed" && c.Holds, "SR-D5 CannotStart store: no_place, plan_step_failed, held");
        var unstarted = c.ToGoalEnd();
        Check(c.Orders.SequenceEqual(new[] { 7 }) && unstarted.Orders == null && unstarted.Result == c && unstarted.Outcome == "blocked" && unstarted.Cls == "no_place",
            "SR-D5 an unstarted step keeps the report's ids and refusal without a stop snapshot");
        Check(AIStepResult.Decide(In(StepPath.CannotStart, "give Wood 3 host", "give")).Cls == "no_target", "SR-D5 CannotStart give: no_target");

        var o = In(StepPath.Orphaned); o.ClearedOutcome = "system";
        var or = AIStepResult.Decide(o);
        Check(or.Word == "실행 장애" && or.Trigger == "plan_step_failed" && or.Holds, "SR-D6 Orphaned (cleared as system): 실행 장애, plan_step_failed, held");

        var u = AIStepResult.Decide(In(StepPath.Unconfirmed));
        var e = AIStepResult.Decide(In(StepPath.EmptyPass));
        var df = AIStepResult.Decide(In(StepPath.Defer));
        Check(u.Word == "결과 모름" && u.Holds && e.Outcome == "empty" && e.GoesOn && e.Handling == StepHandling.EmptyPassed && df.Outcome == "cancelled" && df.Word == "코드가 바꿈" && df.GoesOn,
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
        codeHandled.Handling = StepHandling.K1PutBack;
        string wHandled = AIStepResult.WhyEnded(codeHandled, now);
        Check(wHandled.StartsWith("막힘(된 칸 0/9) · 제자리로 되돌림 · 받아들임(보고 #42) · 어제 23:10 — "),
            "SR-D8 WhyEnded places Handling right after Head and before AcceptedBy: " + wHandled);
        var noTimeNoAcc = In(StepPath.ExecBlocked); noTimeNoAcc.Unix = 0; noTimeNoAcc.Detail = "길 막힘";
        var rNoTime = AIStepResult.Decide(noTimeNoAcc);
        rNoTime.Handling = StepHandling.RetriedOtherChest;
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
        var qHeldB = new AIPlanQueue(); qHeldB.Set("llm:a#1", new List<PlanStep> { new PlanStep("craft", "WoodPlank", 2) }); qHeldB.Hold(b, 0f);
        string heldBJson = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = 0, Goal = new GoalFacts { Unix = 0, Plan = qHeldB }, Esc = s => s }).ReportJson;
        Check(heldBJson.Contains("붙잡힘 — 막힘") && heldBJson.Contains("같은 단계 2번째 막힘"), "SR-D9 held plan stopped.why: '붙잡힘 — … 같은 단계 2번째 막힘'");
        // TCD1-3 (합의 1-8④): while a keep waits, the held plan's why says when the step starts again
        {
            var b3 = AIStepResult.Decide(In(StepPath.ExecBlocked)); b3.Nth = 3;
            var qWait = new AIPlanQueue(); qWait.Set("llm:a#3", new List<PlanStep> { new PlanStep("craft", "WoodPlank", 2) }); qWait.Hold(b3, 100f);
            bool waits = qWait.KeepWaits(104f);
            string waitJson = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = 0, NowT = 110f, Goal = new GoalFacts { Unix = 0, Plan = AIPlanQueue.CloneOf(qWait) }, Esc = s => s }).ReportJson;
            string noWaitJson = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = 0, NowT = 110f, Goal = new GoalFacts { Unix = 0, Plan = qHeldB }, Esc = s => s }).ReportJson;
            Check(waits && waitJson.Contains("같은 단계 3번째 막힘 · keep 받음 — 같은 단계 3번째 이상 막힘이라 마지막 막힘 30초 뒤(약 20초 뒤) 다시 시작, 그동안 대기 일")
                && !noWaitJson.Contains("keep 받음"),
                "SR-D9 (TCD1-3) a keep waiting on the 3rd block: stopped.why says it starts again 30 s after the last block (about 20 s from now); none without a wait");
        }
        var uRep = AIStepResult.Decide(In(StepPath.Unconfirmed, "use Guitar 1", "use"));
        uRep.Nth = 2;
        var qHeldU = new AIPlanQueue(); qHeldU.Set("llm:a#2", new List<PlanStep> { new PlanStep("use", "Guitar", 1) }); qHeldU.Hold(uRep, 0f);
        string heldUJson = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = 0, Goal = new GoalFacts { Unix = 0, Plan = qHeldU }, Esc = s => s }).ReportJson;
        Check(heldUJson.Contains("붙잡힘 — 결과 모름") && !heldUJson.Contains("번째 막힘"),
            "JD6-3 held plan stopped.why: Unconfirmed never appends '같은 단계 N번째 막힘'");
        Check(AIStepResult.DroppedWhy("hold", a9) == "버림(hold) — 막힘(된 칸 0/9)", "SR-D9 DroppedWhy: '버림(hold) — …'");
        Check(AIStepResult.EventLine(a9, false) == "계획 2/7단계 막힘: farm HeartBerrySeed rect:3,3,5,5 mode=plant (된 칸 0/9)", "SR-D9 the event line: the result word and n/m, no reason");
        Check(AIStepResult.OrderNote(c) == "store CopperBar 6 base 막힘(계획 2/7단계)", "SR-D9 host_order note: the step, the word, k/n");
        Check(AIStepResult.PlaceBoundCls("ground_mismatch") && AIStepResult.PlaceBoundCls("held_tiles") && !AIStepResult.PlaceBoundCls("cannot_craft"), "SR-D9 place-bound classes");
        Check(AIStepResult.OutcomeWord("cancelled", EndBy.Host) == "호스트가 취소" && AIStepResult.OutcomeWord("cancelled", EndBy.Hold) == "내려놓음(hold)"
            && AIStepResult.OutcomeWord("cancelled", EndBy.Code) == "코드가 바꿈" && AIStepResult.OutcomeWord("cancelled", EndBy.None) == "코드가 바꿈", "SR-D9 cancelled by EndBy value");
        var ge = b.ToGoalEnd();
        Check(ge.Result == b && ge.Outcome == "blocked" && ge.Cls == "cannot_craft", "SR-D9 ToGoalEnd carries the result, outcome and class");
        Check(AIStepResult.DefaultEndWhy(a9) == "밭 범위 막힘(된 칸 0/9)", "SR-D9 AreaEnd DefaultEndWhy omits legacy 'stalled: ' prefix");
        var metaIn = In(StepPath.UpperStop);
        metaIn.GoalRev = 7; metaIn.AnswerReport = 42;
        metaIn.GoalOrders = new[] { 3, 5 };
        metaIn.Ended = new EndedGoal { Do = "craft", Item = "CopperBar", Mode = "", Slot = 1 };
        var metaRes = AIStepResult.Decide(metaIn);
        metaRes.CutTiles = new List<(int x, int y, string ground)> { (1, 2, "Crystal") };
        var metaCopy = metaRes.Copy();
        metaRes.Orders[0] = 99; metaRes.Ended.Item = "Changed"; metaRes.CutTiles.Add((3, 4, "Dirt"));
        Check(metaCopy.GoalRev == 7 && metaCopy.Answer == 0 && metaCopy.StopAnswerReport == 42
            && metaCopy.Orders.Length == 2 && metaCopy.Orders[0] == 3
            && metaCopy.Ended != null && metaCopy.Ended.Item == "CopperBar"
            && metaCopy.CutTiles != null && metaCopy.CutTiles.Count == 1,
            "SR-D9 StepResult carries GoalRev/StopAnswerReport from StepEndIn and Copy() deep-copies Orders, Ended, and CutTiles");

        // SR-D10: store failing with no_place (chest room shortage) annotates Basis when remaining steps also store to the same base
        {
            Func<string, string> baseOf = w => w == "base:tile:100,200" ? "outpost1" : "main";
            var stFull = In(StepPath.ExecBlocked, "store Wood 10 base", "store");
            stFull.Why = StepWhy.NoChestRoom; stFull.Basis = "상자 가득 참"; stFull.BasisCore = "상자 가득 참";
            var rFull = AIStepResult.Decide(stFull);
            var restSame = new List<(string Do, string Where)> { ("store", "base:main") };
            AIStepResult.NoteRemainingStoreBlocked(rFull, restSame, baseOf, "chest:-5,-1");
            bool appendedOnce = rFull.ChestRoomShort && rFull.Basis == "상자 가득 참 · " + AIStepResult.RemainingStoreBlockedNote
                && rFull.Basis.StartsWith(rFull.BasisCore, StringComparison.Ordinal);
            AIStepResult.NoteRemainingStoreBlocked(rFull, restSame, baseOf, "chest:-5,-1");
            bool idempotent = rFull.Basis == "상자 가득 참 · " + AIStepResult.RemainingStoreBlockedNote;

            var stEmptyBasis = In(StepPath.CannotStart, "store Wood 10 base", "store");
            stEmptyBasis.Why = StepWhy.NoChestRoom;
            var rEmptyBasis = AIStepResult.Decide(stEmptyBasis);
            AIStepResult.NoteRemainingStoreBlocked(rEmptyBasis, new List<(string Do, string Where)> { ("store", null) }, null, "base");
            bool fallbackSameBase = rEmptyBasis.Basis == AIStepResult.RemainingStoreBlockedNote;

            var rDiffBase = AIStepResult.Decide(stFull);
            AIStepResult.NoteRemainingStoreBlocked(rDiffBase, new List<(string Do, string Where)> { ("store", "base:tile:100,200") }, baseOf, "base:main");
            bool diffBaseUntouched = rDiffBase.Basis == "상자 가득 참";

            var rIntervening = AIStepResult.Decide(stFull);
            AIStepResult.NoteRemainingStoreBlocked(rIntervening, new List<(string Do, string Where)> { ("place", "base:main"), ("store", "base:main") }, baseOf, "base:main");
            bool interveningBlocksNote = rIntervening.Basis == "상자 가득 참";

            var rInterveningTake = AIStepResult.Decide(stFull);
            AIStepResult.NoteRemainingStoreBlocked(rInterveningTake, new List<(string Do, string Where)> { ("take", "base:main"), ("store", "base:main") }, baseOf, "base:main");
            bool interveningTakeBlocksNote = rInterveningTake.Basis == "상자 가득 참";

            var stNoBagItem = In(StepPath.CannotStart, "store Wood 10 base", "store");
            var rNoBagItem = AIStepResult.Decide(stNoBagItem);
            AIStepResult.NoteRemainingStoreBlocked(rNoBagItem, restSame, baseOf, "base");
            bool nonChestFullUntouched = !rNoBagItem.ChestRoomShort && rNoBagItem.Basis == "";

            var rCopy = rFull.Copy();
            Check(appendedOnce && idempotent && fallbackSameBase && diffBaseUntouched && interveningBlocksNote && interveningTakeBlocksNote && nonChestFullUntouched && rCopy.ChestRoomShort,
                "SR-D10 NoteRemainingStoreBlocked appends remaining-store notice only on chest-room-short store no_place with consecutive same-base store");
        }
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
        Check(Steps(AIStepResult.SettleSteps(blocked, true, false, false)) == "RecordLast>Hold>OrderNote>EventLine>Report>IdleStart",
            "SR-S0 blocked in a plan: record, hold, order note, event, report, then idle work");
        Check(Steps(AIStepResult.SettleSteps(blocked, true, false, true)) == "RecordLast>CodeHandled", "SR-S0 a block the code handles: recorded, nothing else");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var heldM = RoslynRules.FindMethod(sr, "HeldAnswer");
        var acceptIf = heldM.DescendantNodes().OfType<IfStatementSyntax>().FirstOrDefault(i => RoslynRules.HasCall(i.Condition, "S.Plan.AcceptHeld"));
        Check(acceptIf != null && RoslynRules.HasCall(acceptIf.Statement, "BagTidyPlanDone") && RoslynRules.HasCall(acceptIf.Statement, "IdleStart")
            && !RoslynRules.HasCall(heldM, "Report") && !RoslynRules.HasStringLiteral(heldM, "plan_done", false)
            && RoslynRules.HasAssignmentTo(heldM, "S._planNext"),
            "SR-S0 the accepted last step (HeldAnswer): the plan closes, its names end, the idle work, no report; with a next step: on at the next tick");
        var done = AIStepResult.Decide(In(StepPath.Finished));
        Check(Steps(AIStepResult.SettleSteps(done, true, false, false)) == "RecordLast>EventLine>Advance", "SR-S0 done with a next step: on, no report");
        Check(Steps(AIStepResult.SettleSteps(done, true, true, false)).EndsWith("PlanEnd>OrderNote>EventLine>IdleStart>Report"), "SR-S0 the last step done: the plan ends and reports");
        var evCore = RoslynRules.Parse("Core/AIReportEvents.cs");
        var planEndEv = EventRecord.PlanAllDone(7, "llm:a#1", 100, 1);
        Check(RoslynRules.HasCall(sr, "EventRecord.PlanAllDone") && RoslynRules.HasStringLiteral(evCore, "단계를 모두 끝냄") && !RoslynRules.HasStringLiteral(sr, "(마지막:") && !RoslynRules.HasStringLiteral(evCore, "(마지막:")
            && AIReportEvents.RenderEvent(planEndEv, 0, 0) == "계획 7단계를 모두 끝냄"
            && AIStepResult.EventLine(done, false) == "계획 2/7단계 완료: craft CopperBar 2",
            "SR-S0 a plan's end: one line names the last step (its event line), the plan-end line only says the plan ended");
        var settleM = RoslynRules.FindMethod(sr, "Settle");
        Check(AIPlanHoldRules.LineEnds("craft X", "craft X", true) && !AIPlanHoldRules.LineEnds("craft X", "craft X", false) && !AIPlanHoldRules.LineEnds("craft X", "craft Y", true) && !AIPlanHoldRules.LineEnds(null, "craft X", true)
            && RoslynRules.HasCall(settleM, "AIPlanHoldRules.LineEnds") && RoslynRules.HasAssignmentTo(settleM, "S.HoldLine"),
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
            rec.GoalEnd(gHost, "/ai stop", "cancelled", "", 0, new ExpCond(), null, new ExpEndExtra { by = EndBy.Host });
            var gNone = new object(); rec.GoalStart(gNone, null, "gather:CopperOre", "gather", "CopperOre", 5, "llm:a#2", new ExpCond());
            rec.GoalEnd(gNone, "K3 곁 원료 캐기 끝: 위쪽 답", "cancelled", "", 0, new ExpCond(), null, new ExpEndExtra { by = EndBy.None });
            var gShort = new object(); rec.GoalStart(gShort, null, "follow", "follow", "", 0, "host", new ExpCond());
            rec.GoalEnd(gShort, "/ai stop", "cancelled", "", -1, new ExpCond(), null, new ExpEndExtra { by = EndBy.Host });
            var gHoldOverride = new object(); rec.GoalStart(gHoldOverride, null, "gather:TinOre", "gather", "TinOre", 5, "llm:a#3", new ExpCond());
            rec.GoalEnd(gHoldOverride, "/ai stop", "cancelled", "", 0, new ExpCond(), null, new ExpEndExtra { by = EndBy.Hold });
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

        // SR-BOSS: boss hunt failure classes (ClsOf -> ClsKo -> ExpResolve.Judge -> KeyPart) and unclassified fallback
        Check(AIStepResult.ClsOf(StepWhy.BossFirepower) == "boss_firepower"
            && AIStepResult.ClsOf(StepWhy.BossDefeat) == "boss_defeat"
            && AIStepResult.ClsOf(StepWhy.BossMissing) == "boss_missing"
            && AIStepResult.ClsOf(StepWhy.BossUnsupported) == "boss_unsupported"
            && ExpReport.ClsKo("boss_firepower") == "보스전 화력 부족"
            && ExpReport.ClsKo("boss_defeat") == "보스전 패배"
            && ExpReport.ClsKo("boss_missing") == "보스 못 찾음"
            && ExpReport.ClsKo("boss_unsupported") == "미지원 보스",
            "SR-BOSS1 ClsOf and ClsKo map all 4 boss hunt failure classes");

        var baseFight = new ExpCond { weaponLv = 5, armorLv = 4, hpMax = 200, seen = 100, seenUnit = 1 };
        var sameFight = new ExpCond { weaponLv = 5, armorLv = 4, hpMax = 200, seen = 100, seenUnit = 1 };
        var downgradedFight = new ExpCond { weaponLv = 3, armorLv = 2, hpMax = 150, seen = 500, seenUnit = 1 };
        var upgradedWpn = new ExpCond { weaponLv = 7, armorLv = 4, hpMax = 200, seen = 100, seenUnit = 1 };
        var upgradedHp = new ExpCond { weaponLv = 5, armorLv = 4, hpMax = 230, seen = 100, seenUnit = 1 };
        var moreLandBoss = new ExpCond { weaponLv = 5, armorLv = 4, hpMax = 200, seen = 100 + ExpResolve.SeenStep, seenUnit = 1 };

        var fpRun = new List<ExpRun> { new ExpRun { key = "hunt:BossLarva", outcome = "blocked", cls = "boss_firepower", play1 = 100, c1 = baseFight } };
        var fpSameV = ExpResolve.Judge(fpRun, sameFight, 200, -1, -1, -1, out string fpSameWhy, out _);
        var fpDownV = ExpResolve.Judge(fpRun, downgradedFight, 200, -1, -1, -1, out _, out _);
        var fpUpV = ExpResolve.Judge(fpRun, upgradedWpn, 200, -1, -1, -1, out string fpUpWhy, out _);

        var defRun = new List<ExpRun> { new ExpRun { key = "hunt:SlimeBoss", outcome = "blocked", cls = "boss_defeat", play1 = 100, c1 = baseFight } };
        var defDownV = ExpResolve.Judge(defRun, downgradedFight, 200, -1, -1, -1, out _, out _);
        var defUpV = ExpResolve.Judge(defRun, upgradedHp, 200, -1, -1, -1, out string defUpWhy, out _);

        var missRun = new List<ExpRun> { new ExpRun { key = "hunt:BossLarva", outcome = "blocked", cls = "boss_missing", play1 = 100, c1 = baseFight } };
        var missSameV = ExpResolve.Judge(missRun, sameFight, 200, -1, -1, -1, out string missSameWhy, out _);
        var missFoundV = ExpResolve.Judge(missRun, moreLandBoss, 200, -1, -1, -1, out _, out _);

        var unsupRun = new List<ExpRun> { new ExpRun { key = "hunt:OctopusBoss", item = "OctopusBoss", outcome = "blocked", cls = "boss_unsupported", play1 = 100, c1 = baseFight } };
        var unsupLaterV = ExpResolve.Judge(unsupRun, new ExpCond { weaponLv = 15, armorLv = 15, hpMax = 900, seen = 5000, seenUnit = 1 }, 50000, -1, -1, -1, out string unsupWhy, out _);

        // Coordinate-only hunt (no item / key=="hunt") with boss_unsupported must NOT permanently block other coordinates (Astra 2-5)
        var coordUnsupRun = new List<ExpRun> { new ExpRun { key = "hunt", item = "", outcome = "blocked", cls = "boss_unsupported", play1 = 100, c1 = baseFight } };
        var coordUnsupStaleV = ExpResolve.Judge(coordUnsupRun, sameFight, 50000, -1, -1, -1, out _, out _);

        // boss_defeat uses cDown ahead of EndCond so recovering a grave (bag slots 10+) is NOT mistaken for a gear upgrade (Opus 2-2)
        var downBeforeGrave = new ExpCond { weaponLv = 7, armorLv = 5, hpMax = 250, seen = 100, seenUnit = 1 };
        var endAfterGraveDrop = new ExpCond { weaponLv = 3, armorLv = 5, hpMax = 250, seen = 100, seenUnit = 1 };
        var graveDefRun = new List<ExpRun> { new ExpRun { key = "hunt:SlimeBoss", item = "SlimeBoss", outcome = "blocked", cls = "boss_defeat", play1 = 100, c1 = endAfterGraveDrop, cDown = downBeforeGrave } };
        var graveRecoverV = ExpResolve.Judge(graveDefRun, new ExpCond { weaponLv = 7, armorLv = 5, hpMax = 250, seen = 100, seenUnit = 1 }, 200, -1, -1, -1, out _, out _);
        var graveRealUpgradeV = ExpResolve.Judge(graveDefRun, new ExpCond { weaponLv = 9, armorLv = 5, hpMax = 250, seen = 100, seenUnit = 1 }, 200, -1, -1, -1, out string graveUpWhy, out _);

        // hunt CannotStart maps to boss_missing by default and preserves explicit boss_unsupported (Astra 1-7)
        AIStepRefusal.Clear();
        AIStepRefusal.WhyWords("미지원 보스", StepWhy.BossUnsupported);
        var takenRefusal = AIStepRefusal.Take();
        var afterTakeRefusal = AIStepRefusal.Take();
        var huntStartMissing = AIStepResult.Decide(new StepEndIn { Path = StepPath.CannotStart, GoalDo = "hunt", Why = StepWhy.None, Step = "hunt SlimeBoss", Detail = "위치 모름" });
        var huntStartUnsup = AIStepResult.Decide(new StepEndIn { Path = StepPath.CannotStart, GoalDo = "hunt", Why = StepWhy.BossUnsupported, Step = "hunt OctopusBoss", Detail = "미지원" });

        var emptyClsRun = new List<ExpRun> { new ExpRun { key = "hunt:Unknown", outcome = "blocked", cls = "", play1 = 100, c1 = baseFight } };
        string emptyClsJson = ExpReport.KeyPart(emptyClsRun, sameFight, 200, null, null);

        Check(fpSameV == ExpVerdict.Standing && fpSameWhy.Contains("무기·방어구·체력 그대로")
            && fpDownV == ExpVerdict.Standing
            && fpUpV == ExpVerdict.Changed && fpUpWhy.Contains("무기 레벨 5→7")
            && defDownV == ExpVerdict.Standing
            && defUpV == ExpVerdict.Changed && defUpWhy.Contains("최대 체력 200→230")
            && missSameV == ExpVerdict.Standing && missSameWhy.Contains("그 뒤 새로 본 땅 없음")
            && missFoundV == ExpVerdict.Changed
            && unsupLaterV == ExpVerdict.Standing && unsupWhy == "아직 지원하지 않는 보스"
            && coordUnsupStaleV == ExpVerdict.Stale
            && graveRecoverV == ExpVerdict.Standing
            && graveRealUpgradeV == ExpVerdict.Changed && graveUpWhy.Contains("무기 레벨 7→9")
            && AIStepResult.ClsOfDo("hunt") == "boss_missing"
            && takenRefusal.Kind == StepWhy.BossUnsupported && afterTakeRefusal.Kind == StepWhy.None
            && huntStartMissing.Cls == "boss_missing" && huntStartUnsup.Cls == "boss_unsupported"
            && emptyClsJson.Contains("막힘(원인 미분류: 이전 상태 그대로")
            && !emptyClsJson.Contains("막힘(: "),
            $"SR-BOSS2 boss block resolve verdicts (upgrade=Changed, downgrade=Standing, unsupported=Standing, coord-unsupported=Stale, cDown grave guard, hunt CannotStart) & unclassified fallback ({emptyClsJson})");

        // Consecutive 2 downs (1st wpn=7 -> 2nd grave-dropped wpn=3) keeps max combat spec (7) in Open.cDown so recovering 1st grave stays Standing
        string tmpBossDown = Path.Combine(Path.GetTempPath(), "exp-bossdown-" + Guid.NewGuid().ToString("N"));
        try
        {
            var rec2 = new ExpRecorder(tmpBossDown, "w", "c") { Clock = () => 2000 };
            rec2.Load();
            var tok = new object();
            rec2.GoalStart(tok, null, "hunt:SlimeBoss", "hunt", "SlimeBoss", 0, "llm:b#1",
                new ExpCond { weaponLv = 7, armorLv = 5, hpMax = 250, seen = 100, seenUnit = 1 });
            rec2.Down(new[] { "SlimeBoss" }, "1st down", new ExpCond { weaponLv = 7, armorLv = 5, hpMax = 250, seen = 100, seenUnit = 1 });
            rec2.Down(new[] { "SlimeBoss" }, "2nd down after grave drop", new ExpCond { weaponLv = 3, armorLv = 5, hpMax = 250, seen = 105, seenUnit = 1 });
            bool maxKeptInOpen = rec2.Open != null && rec2.Open.cDown != null && rec2.Open.cDown.weaponLv == 7 && rec2.Open.cDown.seen == 105;
            rec2.GoalEnd(tok, "연속 2회 쓰러짐", "blocked", "boss_defeat", 0,
                new ExpCond { weaponLv = 3, armorLv = 5, hpMax = 250, seen = 105, seenUnit = 1 }, null, null);
            var vRecover1stGrave = ExpResolve.Judge(rec2.Book.Rows, new ExpCond { weaponLv = 7, armorLv = 5, hpMax = 250, seen = 105, seenUnit = 1 }, 100, -1, -1, -1, out _, out _);
            var vRealUpgrade2 = ExpResolve.Judge(rec2.Book.Rows, new ExpCond { weaponLv = 8, armorLv = 5, hpMax = 250, seen = 105, seenUnit = 1 }, 100, -1, -1, -1, out string up2Why, out _);
            Check(maxKeptInOpen && vRecover1stGrave == ExpVerdict.Standing && vRealUpgrade2 == ExpVerdict.Changed && up2Why.Contains("무기 레벨 7→8"),
                $"SR-BOSS3 consecutive 2-down Open.cDown preserves max combat spec (openMax={maxKeptInOpen}, recover={vRecover1stGrave}, up={vRealUpgrade2})");
        }
        finally { try { Directory.Delete(tmpBossDown, true); } catch { } }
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
        var cancelByKo = Table("CANCEL_BY_KO");
        Check(cancelByKo.TryGetValue("host", out var ch) && ch == AIStepResult.OutcomeWord("cancelled", EndBy.Host)
            && cancelByKo.TryGetValue("hold", out var cl) && cl == AIStepResult.OutcomeWord("cancelled", EndBy.Hold)
            && cancelByKo.TryGetValue("code", out var cc) && cc == AIStepResult.OutcomeWord("cancelled", EndBy.Code)
            && cancelByKo.TryGetValue("upper", out var cu) && cu == AIStepResult.OutcomeWord("cancelled", EndBy.Upper)
            && cancelByKo.TryGetValue("replace", out var cr) && cr == AIStepResult.OutcomeWord("cancelled", EndBy.Replace)
            && src.Contains("if (by !== undefined) return CANCEL_BY_KO[by] || CANCEL_BY_KO.code;")
            && AIStepResult.OutcomeWord("cancelled", EndBy.Host) == "호스트가 취소" && AIStepResult.OutcomeWord("cancelled", EndBy.Hold) == "내려놓음(hold)" && AIStepResult.OutcomeWord("cancelled", EndBy.Code) == "코드가 바꿈",
            "SR-W memrender outWord matches OutcomeWord cancelled wording across host / hold / code");
        var clsFromWhy = new HashSet<string>(StringComparer.Ordinal);
        foreach (StepWhy sw in Enum.GetValues(typeof(StepWhy)))
        {
            string mapped = AIStepResult.ClsOf(sw);
            if (!string.IsNullOrEmpty(mapped)) clsFromWhy.Add(mapped);
        }
        bool cls = clsFromWhy.SetEquals(clsKo.Keys)
            && outKo.TryGetValue("exhausted", out var exhaustedW) && exhaustedW == ExpReport.ClsKo("exhausted");
        foreach (var kv in clsKo) cls &= !string.IsNullOrEmpty(kv.Value) && ExpReport.ClsKo(kv.Key) == kv.Value;
        Check(cls, $"SR-W CLS_KO = ExpReport.ClsKo = AIStepResult.ClsOf ({clsKo.Count} block classes + exhausted 1:1 parity)");
        foreach (string cause in new[] { "bag_no_room", "share_short", "chest_no_way", "chest_unknown" })
        {
            var runs = new List<ExpRun> { new ExpRun { key = "take:Wood", outcome = "blocked", cls = cause,
                c1 = new ExpCond { seen = 1, ore = 1 }, craftMissing = 2, craftStation = 0 } };
            var later = new ExpCond { seen = 1000, ore = 100 };
            string keyJson = ExpReport.KeyPart(runs, later, 1, _ => 100, _ => (0, 2));
            Check(AIStepResult.TransientStateCls(cause) && !AIStepResult.PlaceBoundCls(cause)
                && ExpReport.BlocksSinceDone(runs).Count == 0
                && ExpReport.TransientState(runs).Count == 1
                && ExpReport.BlockState(runs, later, 1, _ => 100, _ => (0, 2)) == ExpVerdict.None
                && keyJson.Contains("\"block\":\"없음\"") && keyJson.Contains(ExpReport.ClsKo(cause)) && keyJson.Contains("판정 밖"),
                $"SR-W {cause} is excluded from by_goal standing verdict and noted as transient state");
        }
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

        // SR-H19 (TCD1 1-8②): a keep on a step blocked again and again — from the 3rd block of its line it starts again 30 s after
        // that block; the idle work goes on meanwhile (the plan stays held). TCD1 R5t: 23 blocks 0.1~0.6 s apart.
        {
            StepResult Nth(int n) { var b = AIStepResult.Decide(In(StepPath.ExecBlocked)); b.Nth = n; return b; }
            var k2 = new AIPlanQueue(); var ks2 = Plan3(); k2.Set("llm:k#1", ks2); k2.Hold(Nth(2), 100f);
            bool second = !k2.KeepWaits(100.1f) && k2.Held.ResumeAt < 0f && !k2.HeldResumeDue(100.1f);
            k2.ResumeHeld();
            Check(second && k2.Active && ReferenceEquals(k2.RestartStep, ks2[0]), "SR-H19 the 2nd block: a keep starts the held step again at once");
            var k3 = new AIPlanQueue(); var ks3 = Plan3(); k3.Set("llm:k#2", ks3); k3.Advance(); k3.Hold(Nth(3), 100f);
            bool waits = k3.KeepWaits(100.4f);
            Check(waits && k3.IsHeld && !k3.Active && Math.Abs(k3.Held.ResumeAt - 130f) < 1e-4f && !k3.HeldResumeDue(129.9f) && k3.HeldResumeDue(130f),
                "SR-H19 the 3rd block: the keep waits held (the idle work's state) until 30 s after the last block");
            Check(k3.KeepWaits(110f) && Math.Abs(k3.Held.ResumeAt - 130f) < 1e-4f, "SR-H19 another keep meanwhile keeps the same time (30 s from the last block, not from the answer)");
            var kc = AIPlanQueue.CloneOf(k3);
            Check(kc.IsHeld && Math.Abs(kc.Held.ResumeAt - 130f) < 1e-4f, "SR-H19 the report's copy of the queue keeps the wait");
            k3.ResumeHeld();
            Check(k3.Active && ReferenceEquals(k3.RestartStep, ks3[1]) && !k3.HeldResumeDue(200f), "SR-H19 at its time: the held step starts again as a keep does");
            var k23 = new AIPlanQueue(); k23.Set("llm:k#3", Plan3()); k23.Hold(Nth(23), 50f);
            Check(k23.KeepWaits(140f) == false, "SR-H19 a keep 30 s or more after the last block starts again at once");
            var kset = new AIPlanQueue(); kset.Set("llm:k#4", Plan3()); kset.Hold(Nth(5), 100f); kset.KeepWaits(101f); kset.Set("llm:k#5", Plan3());
            Check(!kset.IsHeld && !kset.HeldResumeDue(200f), "SR-H19 a new set while it waits: the wait goes with the held plan");
            var kacc = new AIPlanQueue(); var ka = Plan3(); kacc.Set("llm:k#6", ka); kacc.Hold(Nth(4), 100f); kacc.KeepWaits(101f);
            Check(kacc.AcceptHeld() && kacc.Active && !kacc.HeldResumeDue(200f), "SR-H19 another answer (step.stop accept) while it waits: taken as before");
            var ku = new AIPlanQueue(); ku.Set("llm:k#7", Plan3()); var uc = AIStepResult.Decide(In(StepPath.ExecBlocked)); uc.Nth = 0; ku.Hold(uc, 100f);
            Check(!ku.KeepWaits(100.1f), "SR-H19 a result-unknown hold (n 0) is not a repeated block");
            Check(AIPlanHoldRules.ResumeAt(2, 100f, 101f) == 101f && AIPlanHoldRules.ResumeAt(3, 100f, 101f) == 130f && AIPlanHoldRules.ResumeAt(3, 100f, 135f) == 135f,
                "SR-H19 the rule: n < 3 now; n ≥ 3 the last block + 30 s (now when that has passed)");
        }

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
        string src = "llm:a#4";
        string reqKey = AIPlanRules.PlanKey(false, null, AIPlanRules.HeldView(true, false), src);
        Check(reqKey == src + "|붙잡힘", "SR-H8 the held report's key");
        Func<bool, bool, string> now = (held, goalReal) =>
        {
            bool hv = AIPlanRules.HeldView(held, goalReal);
            return AIPlanRules.PlanNow(false || hv, AIPlanRules.PlanKey(false, null, hv, src), null, goalReal);
        };
        Check(!AIPlanRules.RevStale(20, 22, reqKey, now(true, false)),
            "SR-H8 while held with no real goal: its answer is not stale");
        Check(AIPlanRules.RevStale(20, 23, reqKey, AIPlanRules.PlanNow(true, AIPlanRules.PlanKey(true, src), null, true)), "SR-H8 again (keep): the plan runs, stale");
        Check(AIPlanRules.RevStale(20, 23, reqKey, now(false, false)), "SR-H8 released or set: stale");
        Check(AIPlanRules.RevStale(20, 21, reqKey, now(true, true)), "SR-H8 another real goal while held: no held key, stale");
        Check(AIPlanRules.PlanKey(true, src) == src && AIPlanRules.PlanKey(false, src) == null, "SR-H8 the defaults keep the old keys");
    }

    // SR-S1~S6: every end path goes through Decide and the one Settle
    static void Wiring()
    {
        var goals = RoslynRules.Parse("AIGoals.cs");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var share = RoslynRules.Parse("AIPlanner.Share.cs");
        var route = RoslynRules.Parse("AIPlanner.StoreRoute.cs");
        var smelt = RoslynRules.Parse("AIPlanner.SmeltOverlap.cs");
        var cs = RoslynRules.Parse("AIBrain.CraftScript.cs");

        var endGoal = RoslynRules.FindMethod(goals, "EndGoal");
        Check(RoslynRules.OrderOk(endGoal,
                n => RoslynRules.CallSpan(n, "AIPlanner.DecideNow"),
                n =>
                {
                    var inv = n.DescendantNodes().OfType<InvocationExpressionSyntax>()
                        .FirstOrDefault(i => RoslynRules.MatchesCall(i, "ClearGoal") && RoslynRules.HasCall(i.ArgumentList, "r.ToGoalEnd"));
                    return inv == null ? -1 : inv.SpanStart;
                },
                n => RoslynRules.CallSpan(n, "AIPlanner.Settle")),
            "SR-S1 EndGoal: Decide, then the goal cleared with the result, then Settle");
        var checkDone = RoslynRules.FindMethod(goals, "CheckDone");
        var endBlocked = RoslynRules.FindMethod(goals, "EndBlocked");
        Check(RoslynRules.HasCall(checkDone, "EndGoal") && RoslynRules.HasMemberAccess(checkDone, "StepPath.Finished")
            && RoslynRules.HasMemberAccess(checkDone, "StepPath.Unconfirmed")
            && RoslynRules.HasMemberAccess(endBlocked, "StepPath.ExecBlocked")
            && RoslynRules.HasCall(cs, "AIGoals.EndBlocked") && RoslynRules.HasCall(cs, "AIGoals.EndIn"),
            "SR-S1 CheckDone (completed / not confirmed), EndBlocked (with the ① rules' kind and the repeat count) and the craft rules' completion go through EndGoal(StepEndIn)");
        var scs = RoslynRules.FindMethod(pl, "StepCannotStart");
        Check(RoslynRules.HasMemberAccess(scs, "StepPath.CannotStart") && RoslynRules.HasCall(scs, "AIExperience.StepNotStarted")
            && RoslynRules.HasCall(scs, "Settle") && !RoslynRules.HasCall(scs, "S.Plan.Stop"),
            "SR-S2 StepCannotStart: the CannotStart result, its experience line, Settle (queued inside Apply)");
        var tick = RoslynRules.FindMethod(pl, "Tick");
        Check(RoslynRules.HasMemberAccess(tick, "StepPath.Orphaned") && RoslynRules.HasAssignmentTo(tick, "ClearedOutcome")
            && RoslynRules.HasAssignmentTo(tick, "ClearedBy") && !RoslynRules.HasCall(tick, "S.Plan.Stop")
            && RoslynRules.HasAssignmentTo(goals, "LastCleared"),
            "SR-S3 a goal cleared outside the plan: the Orphaned result with the end it was cleared with (AIGoals.LastCleared), through Settle");
        var soft = RoslynRules.FindMethod(share, "SoftSkip");
        Check(RoslynRules.HasMemberAccess(soft, "StepPath.SoftFail") && RoslynRules.HasCall(soft, "Settle")
            && !RoslynRules.HasCall(soft, "AddEventRecord") && !RoslynRules.HasCall(soft, "OnGoalEnded"),
            "SR-S4 SoftSkip: the SoftFail result through Settle (no event of its own, no OnGoalEnded call back)");
        var blockedSec = route.DescendantNodes().OfType<SwitchSectionSyntax>()
            .FirstOrDefault(s => s.Labels.Any(l => RoslynRules.HasMemberAccess(l, "ExpandNext.Blocked")));
        bool shareEmptyClearGoal = share.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "ClearGoal") && RoslynRules.HasStringLiteral(inv.ArgumentList, "빈손 꺼내기"));
        Check(RoslynRules.HasMemberAccess(share, "StepPath.EmptyPass") && !shareEmptyClearGoal
            && RoslynRules.HasMemberAccess(smelt, "StepPath.Defer")
            && blockedSec != null && RoslynRules.HasCall(blockedSec, "StepCannotStart") && !RoslynRules.HasCall(blockedSec, "AddEventRecord"),
            "SR-S5 the empty take passed over (EmptyPass), the deferred take (Defer) and a store route that cannot start (its words the reason, not an event) go through the one place");
        var ended = RoslynRules.FindMethod(pl, "OnGoalEnded");
        Check(RoslynRules.HasCall(ended, "Settle") && RoslynRules.HasCall(ended, "DecideNow")
            && !RoslynRules.HasCall(ended, "S.Plan.Stop") && !RoslynRules.HasCall(ended, "Report"),
            "SR-S6 OnGoalEnded is a thin wrapper onto Decide and Settle");
        bool lastOnly = true;
        foreach (var path in Directory.GetFiles(RoslynScene.ScriptsRoot, "*.cs", SearchOption.AllDirectories))
        {
            var r = RoslynRules.ParseFullPath(path);
            if (RoslynRules.HasIdentifier(r, "_lastWhy") || RoslynRules.HasIdentifier(r, "_lastGoalText")
                || RoslynRules.HasIdentifier(r, "_lastSource") || RoslynRules.HasIdentifier(r, "_lastGoalAt")) lastOnly = false;
            if (!path.EndsWith("AIPlanner.StepResult.cs", StringComparison.OrdinalIgnoreCase))
            {
                bool nonNullLast = r.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(a =>
                    RoslynRules.Compact(a.Left) == "S.Last" && a.Right.ToString() != "null");
                if (nonNullLast) lastOnly = false;
            }
        }
        Check(lastOnly && RoslynRules.HasAssignmentTo(sr, "LastEnd"), "SR-S6 no _lastWhy-like fields; the last result is set in AIPlanner.StepResult.cs only (Reset empties it)");
    }

    // SR-H9~H18: the held plan in the planner (AST); SR-B: the brief says what the rules do
    static void HeldWiring()
    {
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var plDel = RoslynRules.Parse("AIPlanner.Delivery.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var bt = RoslynRules.Parse("AIPlanner.BagTidy.cs");
        var sbt = RoslynRules.Parse("AIShare.BagTidy.cs");
        var si = RoslynRules.Parse("AIPlanner.StationIntent.cs");
        var so = RoslynRules.Parse("AIPlanner.SmeltOverlap.cs");
        var un = RoslynRules.Parse("AIPlanner.Unused.cs");
        var route = RoslynRules.Parse("Core/AIStoreRoute.cs");
        var door = RoslynRules.Parse("AIBaseWidenDoorRun.cs");
        var widen = RoslynRules.Parse("AIBaseWidenRun.cs");
        var idleWork = RoslynRules.Parse("Core/AIIdleWork.cs");

        var held = RoslynRules.FindMethod(sr, "HeldAnswer");
        var resumeNow = RoslynRules.FindMethod(sr, "ResumeHeldNow");
        Check(RoslynRules.HasCall(pl, "HeldAnswer") && RoslynRules.HasCall(held, "AIPlanHoldRules.OnAnswer")
            && RoslynRules.HasCall(held, "AIPlanHoldRules.Seen")
            && !RoslynRules.HasCall(held, "StartCurrentStep") && !RoslynRules.HasCall(held, "Report")
            && RoslynRules.HasCall(held, "ResumeHeldNow") && RoslynRules.HasCall(resumeNow, "S.Plan.ResumeHeld") && RoslynRules.HasAssignmentTo(resumeNow, "S._planNext")
            && !RoslynRules.HasCall(resumeNow, "StartCurrentStep") && !RoslynRules.HasCall(resumeNow, "Report"),
            "SR-H9 a keep / ask to a held plan: the answer table, again = Resume and the next tick (no start, no report inside Apply)");
        var resumeTick = RoslynRules.FindMethod(sr, "HeldResumeTick");
        var plTick = RoslynRules.FindMethod(pl, "Tick");
        Check(RoslynRules.OrderOk(held, n => RoslynRules.CallSpan(n, "S.Plan.KeepWaits"), n => RoslynRules.CallSpan(n, "ResumeHeldNow"))
            && RoslynRules.CountCalls(held, "ResumeHeldNow") == 1 && RoslynRules.CountCalls(sr, "S.Plan.ResumeHeld") == 1
            && RoslynRules.OrderOk(resumeTick, n => RoslynRules.CallSpan(n, "S.Plan.HeldResumeDue"), n => RoslynRules.CallSpan(n, "ResumeHeldNow"))
            && RoslynRules.OrderOk(plTick, n => RoslynRules.CallSpan(n, "HeldResumeTick"), n => RoslynRules.CallSpan(n, "StartNextStep")),
            "SR-H19 (TCD1 1-8②) one place: a keep asks KeepWaits before starting again; a waiting keep starts again from the planner tick when its time has come (HeldResumeDue), through the same ResumeHeldNow");
        Check(RoslynRules.OrderOk(resumeTick, n => RoslynRules.CallSpan(n, "S.Plan.HeldResumeDue"), n => RoslynRules.MemberAccessSpan(n, "S.Delivery.Req.isDone"), n => RoslynRules.CallSpan(n, "ResumeHeldNow"))
            && RoslynRules.OrderOk(plTick, n => RoslynRules.CallSpan(n, "HeldResumeTick"), n => RoslynRules.CallSpan(n, "FinishAnswer"))
            && pl.ToString().Contains("if (S.Plan.Keeps) foreach (var o in S.Orders.Carried(S.Plan.KeepsSource)) if (!carry.Contains(o)) carry.Add(o);")
            && pl.ToString().Contains("heldOutcome == HeldAnswerOutcome.Resumed || heldOutcome == HeldAnswerOutcome.AcceptedNext ? S.Plan.KeepsSource"),
            "SR-H19 (TCD1-1) at the wait's end an answer that has arrived goes first (FinishAnswer later in the tick; a keep there starts at once); a set while it waits carries the held plan's instructions, a keep binds follow to it");
        var next = RoslynRules.FindMethod(pl, "StartNextStep");
        Check(RoslynRules.HasMemberAccess(next, "S.Plan.RestartStep") && RoslynRules.HasCall(next, "S.Plan.Advance")
            && RoslynRules.OrderOk(next,
                n => RoslynRules.CallSpan(n, "AIDetonate.LockedFor"),
                n => RoslynRules.CallSpan(n, "S.Plan.ClearRestart")),
            "SR-H10 StartNextStep starts the held step again without Advance only while it is still Current (the mark stays through the lock wait)");
        Check(RoslynRules.HasCall(pl, "AIPlanRules.HeldView") && RoslynRules.HasCall(pl, "AIPlanRules.PlanNow")
            && RoslynRules.HasCall(plDel, "AIPlanRules.PlanKey")
            && RoslynRules.HasMemberAccess(plDel, "d.BuiltHeld") && RoslynRules.HasAssignmentTo(plDel, "S.Plan.Held.FirstReport"),
            "SR-H11 CheckReason and the report sent see the held key (heldView), the held plan's first report noted on dispatch");
        var onHost = RoslynRules.FindMethod(pl, "OnHostGoal");
        var applyHold = RoslynRules.FindMethod(pl, "ApplyHold");
        Check(RoslynRules.HasCall(onHost, "S.Plan.ReleaseHeld") && RoslynRules.HasCall(onHost, "AIStepResult.DroppedWhy")
            && RoslynRules.HasCall(applyHold, "S.Plan.ReleaseHeld") && RoslynRules.HasMemberAccess(pl, "S.Plan.IsHeld"),
            "SR-H12 a host /ai goal and a stopping hold let a held plan go ('버림(…) —' once); a hold while held is a stop (work running)");
        var idleStart = RoslynRules.FindMethod(pl, "IdleStart");
        Check(!RoslynRules.HasIdentifier(idleStart, "IdleGive") && !RoslynRules.HasIdentifier(idleWork, "IdleGive")
            && !RoslynRules.HasCall(bt, "AIShare.TidyIdleStart"),
            "SR-H13 idle never gives or tidies the held plan's items");
        var acceptIf = held.DescendantNodes().OfType<IfStatementSyntax>().FirstOrDefault(i => RoslynRules.HasCall(i.Condition, "S.Plan.AcceptHeld"));
        Check(acceptIf != null && RoslynRules.HasCall(acceptIf.Statement, "IdleStart") && !RoslynRules.HasCall(held, "Report")
            && RoslynRules.HasStringLiteral(held, "plan closed by acceptance (no plan_done)"),
            "SR-H15 accepting the held last step closes the plan with no call: the idle work, no plan_done");
        Check(RoslynRules.HasCall(si, "si.KeepCredit") && RoslynRules.HasMemberAccess(si, "S.Plan.Keeps")
            && RoslynRules.HasCall(so, "SmeltOverlap.TakeAheadKnown") && RoslynRules.HasCall(so, "S.Plan.KeepsSteps")
            && RoslynRules.HasMemberAccess(un, "plan.HeldStep")
            && RoslynRules.HasMemberAccess(route, "Held.Steps")
            && !RoslynRules.HasCall(sbt, "pl.HeldRest"),
            "SR-H16 the places that keep what the plan keeps read the held plan too (station rows, smelt shares, gear use, store routes)");
        Check(RoslynRules.HasCall(held, "AIPlanHoldRules.OtherGoalRefused"),
            "SR-H17 another real goal running: the held step is neither started again nor accepted (last_answer_rejected)");
        Check(RoslynRules.HasMemberAccess(door, "AIPlanner.PlanKeeps") && RoslynRules.HasMemberAccess(widen, "AIPlanner.PlanKeeps")
            && pl.DescendantNodes().OfType<PropertyDeclarationSyntax>().Any(p => p.Identifier.ValueText == "PlanKeeps" && RoslynRules.HasMemberAccess(p, "S.Plan.Keeps"))
            && !RoslynRules.HasCall(sr, "BagTidyHeld"),
            "SR-H18 a held plan keeps its names without preparing storage");
        // SR-B: the brief's sentences and the Core answers they describe
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
        var r = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "craft X", InPlan = true, PlanAt = 2, PlanOf = 3, Detail = "재료 부족" });
        var ru = AIStepResult.Decide(new StepEndIn { Path = StepPath.Unconfirmed, Step = "use HealthPotion", InPlan = true, PlanAt = 2, PlanOf = 3, Detail = "사용 입력 뒤 미확인" });
        var qBriefR = new AIPlanQueue(); qBriefR.Set("llm:a#1", new List<PlanStep> { new PlanStep("craft", "X", 1) }); qBriefR.Hold(r, 0f);
        var qBriefRu = new AIPlanQueue(); qBriefRu.Set("llm:a#2", new List<PlanStep> { new PlanStep("use", "HealthPotion", 1) }); qBriefRu.Hold(ru, 0f);
        string briefRJson = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = 0, Goal = new GoalFacts { Unix = 0, Plan = qBriefR }, Esc = s => s }).ReportJson;
        string briefRuJson = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = 0, Goal = new GoalFacts { Unix = 0, Plan = qBriefRu }, Esc = s => s }).ReportJson;
        Check(brief.Contains("state.work.plan.stopped.why '붙잡힘' 또는 '붙잡힘 —'") && briefRJson.Contains("\"why\":\"붙잡힘 — 막힘") && briefRuJson.Contains("\"why\":\"붙잡힘 — 결과 모름")
            && brief.Contains("'버림(…) —'인 계획은 keep으로 다시 시작되지 않는다.") && AIStepResult.DroppedWhy("hold", r).StartsWith("버림(hold) — 막힘") && AIStepResult.DroppedWhy("hold", ru).StartsWith("버림(hold) — 결과 모름"),
            "SR-B the brief's '붙잡힘' / '버림(…) —' heads match 4-zone held why / DroppedWhy for both ExecBlocked and Unconfirmed");
        Check(brief.Contains("stopped.why가 '붙잡힘'/'붙잡힘 —'이면 그 단계부터 재시도") && AIPlanHoldRules.OnAnswer("keep", false, false, true) == AIPlanHoldRules.HeldAct.Resume
            && brief.Contains("step.stop 병기 시 결과 수용 후 다음 단계로") && AIPlanHoldRules.OnAnswer("keep", true, true, true) == AIPlanHoldRules.HeldAct.Accept
            && brief.Contains("그때 step.count는 쓰지 않는다") && AIPlanHoldRules.OnAnswer("keep", true, false, true) == AIPlanHoldRules.HeldAct.RejectCount
            && brief.Contains("현 목표·붙잡힘 유지") && AIPlanHoldRules.OnAnswer("ask", false, false, true) == AIPlanHoldRules.HeldAct.Stay
            && brief.Contains("- goal_stalled는 목표가 막혔거나 실행 결과를 확인하지 못해 끝났다는 뜻이다. timeline step_end에서 결과·까닭("),
            "SR-B keep again / keep + step.stop accept / step.count refused / ask stays and goal_stalled brief wording");
        Check(brief.Contains("붙잡힌 마지막 단계는 재질문 없음") && acceptIf != null && !RoslynRules.HasCall(acceptIf.Statement, "Report")
            && brief.Contains("그 단계에 붙잡힌 채 즉시 묻는다")
            && AIStepResult.SettleSteps(r, true, false, false).Contains(SettleStep.Hold) && AIStepResult.SettleSteps(r, true, false, false).Contains(SettleStep.Report)
            && AIStepResult.SettleSteps(ru, true, false, false).Contains(SettleStep.Hold) && AIStepResult.SettleSteps(ru, true, false, false).Contains(SettleStep.Report),
            "SR-B the last held step accepted asks nothing; both ExecBlocked and Unconfirmed hold the plan and ask at once");
        foreach (var (res, wantOutcome, wantWord) in new[] { (r, "blocked", "막힘"), (ru, "unknown", "결과 모름") })
        {
            var s0 = new PlanStep("use", "HealthPotion", 1);
            var s1 = new PlanStep("home", "", 0);
            var qHold = new AIPlanQueue(); qHold.Set("llm:a#1", new List<PlanStep> { s0, s1 }); qHold.Hold(res, 10f);
            bool heldOk = qHold.IsHeld && qHold.Held.Result.Outcome == wantOutcome && qHold.Held.Result.Word == wantWord && res.Holds && res.Trigger == "goal_stalled";
            qHold.ResumeHeld();
            bool retryOk = qHold.Active && !qHold.IsHeld && qHold.RestartStep == s0 && qHold.Current == s0;

            var qAcc = new AIPlanQueue(); qAcc.Set("llm:a#2", new List<PlanStep> { s0, s1 }); qAcc.Hold(res, 10f);
            var kept = qAcc.Held.Result;
            bool hasNext = qAcc.AcceptHeld();
            kept.AcceptedBy = 7;
            string accWhy = AIStepResult.WhyEnded(kept, 10);
            bool acceptNextOk = hasNext && qAcc.Active && qAcc.HasNext && kept.Outcome == wantOutcome && kept.Word == wantWord && accWhy.StartsWith(wantWord + " · 받아들임(보고 #7)");

            var qLast = new AIPlanQueue(); qLast.Set("llm:a#3", new List<PlanStep> { s0 }); qLast.Hold(res, 10f);
            bool acceptLastOk = !qLast.AcceptHeld() && !qLast.Active && !qLast.IsHeld;

            Check(heldOk && retryOk && acceptNextOk && acceptLastOk,
                $"SR-B {res.Path} hold, retry, accept-next, accept-last, and original result preservation ({wantOutcome}/{wantWord})");
        }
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
        var farm = RoslynRules.Parse("AIFarm.cs");
        var fsr = RoslynRules.Parse("AIFarm.StepResult.cs");
        var goals = RoslynRules.Parse("AIGoals.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var endGoal = RoslynRules.FindMethod(goals, "EndGoal");
        Check(RoslynRules.HasCall(farm, "AreaVerdictNote") && RoslynRules.HasCall(fsr, "AIFarmSeedGround.Cut")
            && RoslynRules.HasCall(fsr, "AIAreaVerdict.Of") && RoslynRules.HasCall(fsr, "AILife.ConfirmedWork")
            && RoslynRules.OrderOk(endGoal,
                n => RoslynRules.CallSpan(n, "AIFarm.AreaVerdictFor"),
                n => RoslynRules.CallSpan(n, "AIPlanner.DecideNow"))
            && RoslynRules.HasAssignmentTo(sr, "r.Change") && RoslynRules.HasStringLiteral(sr, "땅이 지난 막힘 때와 같음", false),
            "SR-F6 wiring: AreaJudge notes the verdict (the same seed-ground cut as AreaAct, inside the range), every completion path's EndGoal reads it before Decide, a range blocked again says whether its ground changed");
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

        var share = RoslynRules.Parse("AIShare.cs");
        var shares = RoslynRules.Parse("AIShare.Shares.cs");
        var order = RoslynRules.Parse("AIShare.SmeltOrder.cs");
        var dep = RoslynRules.Parse("AIShare.Deposits.cs");
        var psh = RoslynRules.Parse("AIPlanner.Share.cs");
        var pso = RoslynRules.Parse("AIPlanner.SmeltOrder.cs");
        var so = RoslynRules.Parse("AIPlanner.SmeltOverlap.cs");
        var tickM = share.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => RoslynRules.HasCall(m, "AIShareClaims.Derive"));
        int pubStart = RoslynRules.CallSpan(tickM, "PutBacked"), pubEnd = RoslynRules.CallSpan(tickM, "Board.PutMember");
        bool pubUsesActiveOrIndex = tickM.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
            .Where(ma => ma.SpanStart > pubStart && ma.SpanStart < pubEnd)
            .Any(ma => RoslynRules.MatchesMemberAccess(ma, "st.Active") || RoslynRules.MatchesMemberAccess(ma, "st.Index"));
        Check(pubStart >= 0 && pubEnd > pubStart
            && RoslynRules.HasMemberAccess(tickM, "st.Keeps") && RoslynRules.HasMemberAccess(tickM, "st.KeepsSource")
            && RoslynRules.HasMemberAccess(tickM, "st.KeepsIndex") && RoslynRules.HasCall(tickM, "st.KeepsSteps")
            && RoslynRules.HasCall(tickM, "m.Walk.Fits") && RoslynRules.HasAssignmentTo(tickM, "p.DrawsKnown")
            && !pubUsesActiveOrIndex,
            "SR-HS3 the share publish reads the held plan (claims, Source, backed, draws) through Keeps*");
        var planTakes = RoslynRules.FindMethod(shares, "PlanTakes");
        var putBacked = RoslynRules.FindMethod(shares, "PutBacked");
        Check(RoslynRules.HasMemberAccess(planTakes, "st.Keeps") && RoslynRules.HasMemberAccess(planTakes, "st.KeepsIndex")
            && RoslynRules.HasMemberAccess(putBacked, "st.Keeps"),
            "SR-HS3 PutBacked keeps my put results while my held plan still takes them");
        var planTakesChest = RoslynRules.FindMethod(pso, "PlanTakesFromChest");
        var planSmeltStep = RoslynRules.FindMethod(so, "PlanSmeltStep");
        Check(RoslynRules.HasCall(order, "st.KeepsSteps") && RoslynRules.HasMemberAccess(order, "st.KeepsIndex")
            && RoslynRules.HasMemberAccess(planTakesChest, "S.Plan.Keeps")
            && RoslynRules.HasMemberAccess(planSmeltStep, "S.Plan.Keeps") && RoslynRules.HasMemberAccess(so, "S.Plan.KeepsIndex"),
            "SR-HS4 the smelt order's holds (signal, pickup links, OrderBacked) and the plan-takes tests read the held plan");
        var walkTick = RoslynRules.FindMethod(psh, "ShareWalkTick");
        bool walkTickOrder = RoslynRules.OrderOk(walkTick,
            n => RoslynRules.MemberAccessSpan(n, "S.Plan.IsHeld"),
            n =>
            {
                var a = n.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .FirstOrDefault(x => RoslynRules.Compact(x.Left) == "S._shareWalkSig");
                return a == null ? -1 : a.SpanStart;
            });
        Check(walkTickOrder && RoslynRules.HasMemberAccess(dep, "st.KeepsIndex") && RoslynRules.HasMemberAccess(psh, "S.Plan.KeepsSource"),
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
        var holdNow = RoslynRules.FindMethod(RoslynRules.Parse("AIPlanner.StepResult.cs"), "HoldNow");
        var pubWalk = RoslynRules.FindMethod(psh, "PublishShareWalk");
        Check(RoslynRules.OrderOk(holdNow,
                n => RoslynRules.CallSpan(n, "PublishShareWalk"),
                n => RoslynRules.CallSpan(n, "S.Plan.Hold"))
            && RoslynRules.HasCall(holdNow, "S.Plan.WalkFits")
            && RoslynRules.HasMemberAccess(pubWalk, "S.Plan.Active")
            && share.DescendantNodes().OfType<PropertyDeclarationSyntax>().Any(p => p.Identifier.ValueText == "MyWalk" && RoslynRules.HasMemberAccess(p, "M.Walk")),
            "SR-HS6 HoldNow walks the plan once before Hold when the record does not fit (PublishShareWalk: craft script on, the plan still running)");

        // SR-HS7: the board's Wheres of a held plan (another member's idle take of marked gear leaves those chests): from the held step on
        var q7 = new AIPlanQueue(); q7.Set("llm:a#7", s6); q7.Advance();
        var runW = q7.KeepsWheresAhead();
        Check(runW.Count == 1 && runW[0] == chest, "SR-HS7 running at step 2: the places after it (its own goal holds its place)");
        q7.Hold(AIStepResult.Decide(In(StepPath.CannotStart, "craft CopperHelm 1")), 0f);
        var heldW = q7.KeepsWheresAhead();
        Check(heldW.Count == 2 && heldW.Contains("station:Workbench@0,2") && heldW.Contains(chest), "SR-HS7 held at step 2: the held step's place and the later ones");
        var sf = new UnusedSkipFacts { Rows = new List<SortChest> { new SortChest { Key = "c", X = -2, Y = 1 } }, OtherWheres = heldW };
        var skip = new HashSet<string>(); var why = new List<string>();
        AIUnusedMove.UnusedSkips(sf, skip, new HashSet<string>(), why);
        Check(skip.Contains("c") && why.Exists(w => w.Contains("남의 계획")), "SR-HS7 another member's idle take of marked gear leaves the held plan's take chest");
        q7.ReleaseHeld("버림(hold) — 막힘");
        Check(q7.KeepsWheresAhead().Count == 0, "SR-HS7 a plan let go keeps no places");
        var wb = RoslynRules.Parse("AIShare.WorldBoard.cs");
        var memberRow = RoslynRules.FindMethod(wb, "MemberRow");
        Check(RoslynRules.HasCall(memberRow, "st.KeepsWheresAhead")
            && !memberRow.DescendantNodes().OfType<ForStatementSyntax>().Any(fs => RoslynRules.HasMemberAccess(fs, "st.Index")),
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
        var pl = RoslynRules.Parse("AIPlanner.cs");
        Check(RoslynRules.HasCall(pl, "S.PlanDrop.Mark") && RoslynRules.HasCall(pl, "S.PlanDrop.OwnerLive"),
            "SR-HD the report reads OwnerLive (Keeps / KeepsSource)");

        var qh = new AIPlanQueue(); qh.Set("llm:a#4", Plan3()); qh.Advance(); qh.Hold(blocked, 0f);
        var pins = new List<(string, string)>(); foreach (var s in qh.KeepsSteps()) pins.Add((s.Do, s.Item));
        Check(!qh.Active && pins.Count == 3 && AIReportSlim.PinKeys(pins, new List<string>()).Count > 0, "SR-HP the held plan's steps give the slim report its by_goal pins");
        var rp = RoslynRules.Parse("AIPlanReport.cs");
        var rg = RoslynRules.Parse("AIReportGather.cs");
        var ps = RoslynRules.Parse("AIPlanner.PlanShort.cs");
        var mfacts = RoslynRules.Parse("AIMaintenance.Facts.cs");
        var slimPins = rp.DescendantNodes().OfType<MethodDeclarationSyntax>().Concat(rg.DescendantNodes().OfType<MethodDeclarationSyntax>())
            .Single(m => m.Identifier.ValueText == "SlimPinKeys");
        var peekPlan = ps.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "PeekPlanAndExtraItems");
        Check(RoslynRules.HasCall(slimPins, "S.Plan.KeepsSteps")
            && RoslynRules.HasCall(peekPlan, "AIReportGoal.ActiveStepsOf") && RoslynRules.HasCall(peekPlan, "AIReportGoal.HeldStepsOf")
            && RoslynRules.HasCall(mfacts, "AIPlanner.Cur.Plan.KeepsSteps")
            && !RoslynRules.HasCall(slimPins, "S.Plan.Steps") && !RoslynRules.HasCall(peekPlan, "S.Plan.Steps"),
            "SR-HP the slim pins, the observed plan items and the maintain plan check read the held plan's steps");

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

        Check(putShort != null && putShort.Contains("CopperOre 10 모자람") && !putShort.Contains("CopperOre 15 모자람")
            && fPut.Goal.PlanShort != null && AIPlanMaterials.FormatShort(fPut.Goal.PlanShort) == putShort
            && smeltTakeShort != null && smeltTakeShort.Contains("CopperBar 1 모자람") && !smeltTakeShort.Contains("CopperBar 2 모자람")
            && gatherMoreShort != null && gatherMoreShort.Contains("Wood 2 모자람")
            && string.IsNullOrEmpty(gatherTotalShort)
            && PlanShortScene.AIPlayerSpikeMod.Errors.Count == 0,
            $"SR-HD5 production PlanShortGather: smelt put ({putShort}), smelt take ({smeltTakeShort}), gather more ({gatherMoreShort}), gather total ({gatherTotalShort ?? "none"})");

        // a place step running: what it put down is not short any more (its chest's contents are being picked up then)
        string PlaceShort(int down, string where)
        {
            PlanShortScene.AIPlanner.Reset(new PlanWorld());
            PlanShortScene.AIPlanner.S.Plan.Set("llm:a#24", new List<PlanStep> { new PlanStep("place", "InventoryChest", 1, where) });
            PlanShortScene.AIGoals.Goal = new PlanShortScene.AIGoal { IsReal = true, kind = GoalKind.Place, source = "llm:a#24", item = "InventoryChest" };
            PlanShortScene.AIPlaceGoal.Placed = down;
            return PlanShortScene.AIPlanner.PlanShortGather(psServer, psPlayer, new PlanShortScene.ReportFacts()) ?? "";
        }
        string before = PlaceShort(0, "tile:1,1"), after = PlaceShort(1, "tile:1,1"), shape = PlaceShort(1, "rect:1,1,3,1");
        Program.Check(before.Contains("InventoryChest") && after == "" && shape.Contains("InventoryChest"), $"2-4 plan short of a place step: none for the one it put down; a shape is counted by its tiles as before ({before} / {after} / {shape})");

        var gotoLostIn = new StepEndIn
        {
            Path = StepPath.ExecBlocked,
            Why = StepWhy.WrongWhere,
            GoalDo = "goto",
            Step = "goto ore:TinOre@159,47",
            Detail = "ore:TinOre@159,47 — 지금 보이는 칸에 그 광석이 없음",
            InPlan = true,
            PlanAt = 1,
            PlanOf = 2,
            RelatedItems = new List<string> { "TinOre" },
        };
        var gotoLost = AIStepResult.Decide(gotoLostIn);
        var gotoBook = new ExpBook();
        gotoBook.Add(new ExpRun { run = "g1", key = "goto", kind = "goto", outcome = gotoLost.Outcome, cls = gotoLost.Cls, cause = gotoLost.What, play0 = 980, play1 = 1000, secs = 20, source = "llm:a#1" });
        int gotoBlocks = ExpReport.BlocksSinceDone(gotoBook.ByKey["goto"]).Count;
        Check(gotoLost.Outcome == "blocked" && gotoLost.Cls == "wrong_where" && !gotoLost.MoveBlocked
            && gotoLost.Trigger == "goal_stalled" && gotoLost.Holds
            && AIStepResult.PlaceBoundCls(gotoLost.Cls) && gotoBlocks == 0,
            $"SR-GOTO-LOST. goto target loss settles as blocked/wrong_where without MoveBlocked and is excluded from BlocksSinceDone (outcome={gotoLost.Outcome}, cls={gotoLost.Cls}, move={gotoLost.MoveBlocked}, trigger={gotoLost.Trigger}, holds={gotoLost.Holds}, blocks={gotoBlocks})");
    }
}
