// 재실기 2026-11-09 (fix-merge 54e4e4c5) N6 / N7: the upper plan path, against the production planner code run.ps1
// extracts (AIPlanner.ApplyHold, OnGoalEnded, the order application) and the linked AIGoals / AIHostOrders / AIPlanRules.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public static class UpperPlanTests
{
    // t1406.9: the follow step of the plan answered for request #8 runs ('호스트 따라가기'); the host asks something new
    // (#11, 받음); the upper LLM answers hold + order defer (no copper ore to put). The answer's order is applied first
    // (as Apply does), then the hold.
    private static (HostOrder carried, HostOrder asked) FollowWhileAsked(string newState = "받음")
    {
        Harness.Reset();
        var carried = new HostOrder { Id = 8, Text = "@Gemini 용광로(39,-13)에 구리 광석 20개를 넣어 둔 뒤 나한테 돌아와. 다 제련되면 나중에 꺼내 줘.", State = "따름", Source = "llm:gemini#30" };
        AIPlanner.Orders.Add(carried, null);
        AIPlanner.Cur.Plan.Set("llm:gemini#30", new List<PlanStep> { new PlanStep("follow", null, 0) });
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Follow, ObjectID.None, "", 0, "llm:gemini#30");
        AIBody.StartSkill(Harness.World, Harness.Player, new ProbeSkill("follow-run"), 0);
        var asked = new HostOrder { Id = 11, Text = "@Gemini 나를 따라오면서 용광로에 구리 광석 5개를 지금 바로 넣어 줘. 광석은 캐지 말아 줘.", State = newState };
        AIPlanner.Orders.Add(asked, null);
        AIPlanner.OrderReportForTest(11);
        return (carried, asked);
    }

    public static void Run(Action<bool, string> check)
    {
        // ---- N6: a hold that declines the new request keeps the follow (t1406.9: it went and 131 s had no goal)
        var (carried, asked) = FollowWhileAsked();
        var goal = AIGoals.Goal; var body = AIBody.Current;
        var refuse = new PlanAnswerJ { decision = "hold", order = "defer", say = "가방과 근처 상자에 구리 광석이 없어요! 광석을 캐지 않고는 용광로에 넣을 수 없어요.", why = "가방과 주변 상자에 구리 광석이 전혀 없어 지시를 미루고 안내" };
        var meaning = AIPlanner.HoldForTest(refuse);
        check(meaning == HoldMeaning.Refuse && asked.State == "미룸", "N6 t1406.9: hold + defer of the new request #11 is a refusal; #11 is put off");
        check(ReferenceEquals(AIGoals.Goal, goal) && AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Follow && AIBody.Current == body && body.Status == SkillStatus.Running,
            "N6 t1406.9: the follow that ran before the request goes on (same goal, same body run, no stop)");
        check(AIPlanner.Cur.Plan.Active && AIPlanner.Cur.Plan.Source == "llm:gemini#30" && carried.State == "따름" && carried.Source == "llm:gemini#30",
            "N6 t1406.9: the plan and the earlier request #8 it carries stay as they were (not put off)");
        check(AIPlanner.Cur.HeldWatch && !Harness.Trace.Exists(t => t.StartsWith("experience end")),
            "N6 t1406.9: still watched (the put-off request comes back), and no goal run was ended");

        // drop is a refusal too
        (carried, asked) = FollowWhileAsked();
        meaning = AIPlanner.HoldForTest(new PlanAnswerJ { decision = "hold", order = "drop", why = "할 수 없음" });
        check(meaning == HoldMeaning.Refuse && asked.State == "포기" && AIGoals.Goal.kind == GoalKind.Follow && carried.State == "따름",
            "N6: hold + drop of the new request also only drops the request");

        // the host asked to wait (order follow): the hold stops the follow and stands (검수 B1, 실게임2 N2)
        (carried, asked) = FollowWhileAsked();
        body = AIBody.Current;
        meaning = AIPlanner.HoldForTest(new PlanAnswerJ { decision = "hold", order = "follow", why = "호스트가 여기서 기다리라고 함" });
        check(meaning == HoldMeaning.Stop && !AIGoals.Goal.IsReal && !AIPlanner.Cur.Plan.Active && asked.State == "따름" && carried.State == "미룸" && body.Status != SkillStatus.Running,
            "N6: hold + follow (the host said wait) stops: goal and plan down, the body stops, the plan's request #8 put off, #11 followed");
        check(Harness.Trace.Exists(t => t == "experience end cancelled"), "N6: the stopped goal run ends as cancelled");

        // a hold with no new request (low health on a periodic look, no order): stop as before
        (carried, asked) = FollowWhileAsked("미룸");
        meaning = AIPlanner.HoldForTest(new PlanAnswerJ { decision = "hold", why = "체력이 낮아 서서 기다림" });
        check(meaning == HoldMeaning.Stop && !AIGoals.Goal.IsReal && carried.State == "미룸",
            "N6: a hold without a new request (no order) still stops and stands");

        // declining the request the running work follows is putting that work down: stop
        (carried, asked) = FollowWhileAsked();
        AIPlanner.OrderReportForTest(8);
        AIPlanner.Orders = new AIHostOrders(); AIPlanner.Orders.Add(carried, null);
        meaning = AIPlanner.HoldForTest(new PlanAnswerJ { decision = "hold", order = "defer", why = "준비가 먼저" });
        check(meaning == HoldMeaning.Stop && !AIGoals.Goal.IsReal && carried.State == "미룸",
            "N6: hold + defer of the request the running plan follows (#8, 따름) puts that plan down");

        // nothing runs: a refusal and a stop look the same (stand), and the member stays watched
        Harness.Reset();
        asked = new HostOrder { Id = 3, Text = "@Gemini 철 갑옷 만들어 줘", State = "받음" };
        AIPlanner.Orders.Add(asked, null); AIPlanner.OrderReportForTest(3);
        meaning = AIPlanner.HoldForTest(new PlanAnswerJ { decision = "hold", order = "defer", why = "재료 없음" });
        check(meaning == HoldMeaning.Stop && asked.State == "미룸" && AIPlanner.Cur.HeldWatch && !AIGoals.Goal.IsReal,
            "N6: with nothing running a declining hold stands as before and stays watched");

        RunPause(check);
        RunDropEnds(check);
        RunHeldProgress(check);
        RunKeepAskFollow(check);
        FinalTidy(check);
        RunLocks(check);
        RunRefusedRetrySay(check);
    }

    // Autonomous set-refused immediate retry discards first say, while second refusal (no retry), host replies, and grave-help keep immediate say.
    private static void RunRefusedRetrySay(Action<bool, string> check)
    {
        var w = Harness.World; var p = Harness.Player;
        try
        {
            // 1. Autonomous periodic set-refused with immediate retry: first say suppressed, retry answer's say goes out once
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 1f;
            AIPlanner.TestCheckGoalHook = (d, it, cnt) => d == "maintain" ? "수리 대상 없음" : null;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision, "남은 장비도 마저 수리할게!", "수리 시도", null, "\"goal\":{\"do\":\"maintain\",\"mode\":\"repair\",\"all\":true}"));
            AIPlanner.ReportForTest(w, p, "plan_done");
            AIPlanner.FinishAnswerForTest(w, p, 1f);
            bool firstSayDropped = !Harness.Trace.Contains("[Gemini] 남은 장비도 마저 수리할게!")
                && AIPlanner.Chat.LastSeq == 0;

            Time.realtimeSinceStartup = 2f;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 2, AIBrain.GoalRevision, "수리는 끝났으니 잠깐 쉴게!", "대기"));
            AIPlanner.TickPending(w, p, 2f);
            bool retryReportSaysUnsent = AIPlanner.LastRequestBody.Contains("즉시 다시 물으므로 직전 say는 채팅에 나가지 않음");
            AIPlanner.FinishAnswerForTest(w, p, 3f);
            bool retrySaySpoken = Harness.Trace.Contains("[Gemini] 수리는 끝났으니 잠깐 쉴게!");
            check(firstSayDropped && retryReportSaysUnsent && retrySaySpoken,
                "RETRY-SAY-1: autonomous set-refused with immediate retry discards premature first say, notes unsent say in retry report, and speaks only the settled retry say");

            // 2. Host trigger set-refused: immediate say is preserved even when re-asking
            Harness.Reset();
            AIPlanner.TestCheckGoalHook = (d, it, cnt) => "수리 대상 없음";
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision, "지금 바로 확인해 볼게요!", "호스트 응답", "follow", "\"goal\":{\"do\":\"maintain\",\"mode\":\"repair\",\"all\":true}"));
            ReportSendGuardTests.HostSpeaks("장비 수리해 줘", 10f);
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            check(Harness.Trace.Contains("[Gemini] 지금 바로 확인해 볼게요!"),
                "RETRY-SAY-2: host request set-refused keeps immediate say");

            // 3. Grave-help active: autonomous set-refused still speaks immediately
            Harness.Reset();
            AIVitals.HelpGraveForTest = true;
            AIPlanner.TestCheckGoalHook = (d, it, cnt) => "수리 대상 없음";
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision, "무덤 회수 도와주세요!", "무덤 도움", null, "\"goal\":{\"do\":\"maintain\",\"mode\":\"repair\",\"all\":true}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 1f);
            check(Harness.Trace.Contains("[Gemini] 무덤 회수 도와주세요!"),
                "RETRY-SAY-3: active help-grave situation keeps immediate say even on autonomous set-refused");

            // 4. Plan ends while periodic report is in flight (_owedPlanTrigger == plan_done): OwedSettle promotes plan_done so retry is NOT queued -> first say is preserved!
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 20f;
            AIPlanner.TestCheckGoalHook = (d, it, cnt) => d == "maintain" ? "수리 대상 없음" : null;
            AIPlanner.Cur.Plan.Set("llm:gemini#20", new List<PlanStep> { new PlanStep("gather", "Wood", 3), new PlanStep("gather", "CopperOre", 5) });
            AIPlanner.Cur.Plan.Advance(); // running final step 2/2
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:gemini#20");
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision, "구리 다 캤으니 수리도 해 볼게!", "수리 전환", null, "\"goal\":{\"do\":\"maintain\",\"mode\":\"repair\",\"all\":true}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIBody.Bag[ObjectID.CopperOre] = 5;
            AIGoals.CheckDone(w, p, 21f); // completes plan while waiting -> _owedPlanTrigger = "plan_done"
            AIPlanner.FinishAnswerForTest(w, p, 22f);
            bool owedKeptAndSpoken = AIPlanner.PendingTriggerForTest == "plan_done"
                && Harness.Trace.Contains("[Gemini] 구리 다 캤으니 수리도 해 볼게!")
                && AIPlanner.Chat.LastSeq > 0;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 2, AIBrain.GoalRevision, "", "대기"));
            AIPlanner.TickPending(w, p, 22.1f);
            bool owedReportSaysApplied = AIPlanner.LastRequestBody.Contains("say와 order는 적용됨")
                && !AIPlanner.LastRequestBody.Contains("직전 say는 채팅에 나가지 않음");
            check(owedKeptAndSpoken && owedReportSaysApplied,
                "RETRY-SAY-4: when owed plan_done blocks immediate retry, autonomous set-refused preserves say and notes say applied");
        }
        finally
        {
            AIPlanner.TestCheckGoalHook = null;
            AIVitals.HelpGraveForTest = false;
        }
    }

    // The answer's lock through the whole answer path (report, HTTP answer, Apply), the world's file and the next step of a store of the bag.
    private static void RunLocks(Action<bool, string> check)
    {
        var w = Harness.World; var p = Harness.Player;
        const string None = "잠근 품목 없음", Two = "HeartBerry 전부 남김 · WallDirtBlock 100개 남김", TwoField = "\"lock\":{\"HeartBerry\":true,\"WallDirtBlock\":100}";
        const string Plan = "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5},";
        string dir = Path.Combine(Path.GetTempPath(), "ck-exec-lock-" + Guid.NewGuid().ToString("N"));
        string FileOf(string world) => Path.Combine(dir, world, BagLockStore.FileName);
        void Fresh() { if (Directory.Exists(dir)) Directory.Delete(dir, true); Harness.Reset(); }
        void Answer(string decision, string fields)
        {
            float now = Time.realtimeSinceStartup;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson(decision, AIPlanner.Cur._reportId + 1, AIBrain.GoalRevision, "", "ok", null, fields));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, now + 1f);
        }
        List<string> Refusals() => AIPlanner.EventsSnapshotForTest().FindAll(e => e.StartsWith("lock:", StringComparison.Ordinal));
        AIPlanner.LockPath = () => FileOf(AIPlayerSpikeMod.WorldId);
        try
        {
            // a plan not taken: its lock is
            Fresh();
            AIPlanner.TestCheckGoalHook = (d, it, cnt) => "실행 불가";
            bool noneFirst = AIPlanner.BagLockText() == None && !File.Exists(FileOf("test"));
            Answer("set", Plan + "\"lock\":{\"HeartBerry\":true,\"WallDirtBlock\":100,\"CopperBreastArmor\":1,\"NoSuchItem\":2,\"Wood\":\"x\"}");
            var told = Refusals();
            check(noneFirst && !AIPlanner.Cur.Plan.Active && AIPlanner.BagLockText() == Two && AIPlanner.LockKeep("HeartBerry") == AIBagLock.All && AIPlanner.LockKeep("Wood") == 0
                && File.Exists(FileOf("test")) && told.Count == 1
                && told[0] == "lock: Wood 적용 안 됨(값은 남길 수·true·false), CopperBreastArmor 적용 안 됨(장비는 gear로 정함), NoSuchItem 적용 안 됨(모르는 품목)"
                && Harness.Trace.Contains("defer-lock HeartBerry") && Harness.Trace.Contains("defer-lock WallDirtBlock"),
                "LOCK-1: nothing locked at first; a refused plan's lock is applied and saved, the entries it cannot take are told once: " + string.Join(" | ", told));

            // the planner's reset keeps it (nothing read again), the same answer writes nothing, the next report shows it
            AITestSwitches.ChestSortActive = true;
            AIPlanner.Reset("test");
            AITestSwitches.ChestSortActive = false;
            File.Delete(FileOf("test"));
            bool kept = AIPlanner.BagLockText() == Two;
            Harness.Trace.Clear();
            Answer("keep", TwoField);
            bool sameQuiet = AIPlanner.BagLockText() == Two && !File.Exists(FileOf("test")) && !Harness.Trace.Exists(t => t.StartsWith("defer-lock")) && AIPlanner.LastRequestBody.Contains(Two);
            Answer("keep", "\"lock\":{\"HeartBerry\":false,\"WallDirtBlock\":20}");
            check(kept && sameQuiet && AIPlanner.BagLockText() == "WallDirtBlock 20개 남김" && File.Exists(FileOf("test")) && !Harness.Trace.Contains("defer-lock HeartBerry") && Harness.Trace.Contains("defer-lock WallDirtBlock"),
                "LOCK-2: a reset keeps the locks; the same answer again changes and writes nothing; a changed value is saved, an unlock cuts no carried list");

            // another world has its own; a torn file reads as none and is written anew by the next lock
            AIPlayerSpikeMod.WorldId = "other";
            bool memoryOnly = AIPlanner.BagLockText() == "WallDirtBlock 20개 남김";
            AIPlanner.LockSync();   // as the planner's tick
            bool otherNone = AIPlanner.BagLockText() == None;
            Answer("keep", "\"lock\":{\"Wood\":5}");
            bool otherOwn = AIPlanner.BagLockText() == "Wood 5개 남김";
            AIPlayerSpikeMod.WorldId = "test"; AIPlanner.LockSync();
            bool back = AIPlanner.BagLockText() == "WallDirtBlock 20개 남김";
            AIPlayerSpikeMod.WorldId = "other"; AIPlanner.LockSync();
            File.WriteAllText(FileOf("test"), "{\"version\":1,\"lock\":{");
            AIPlayerSpikeMod.WorldId = "test"; Harness.Trace.Clear(); AIPlanner.LockSync(); AIPlanner.LockSync();
            bool torn = AIPlanner.BagLockText() == None && Harness.Trace.FindAll(t => t.Contains("bag-lock file unreadable")).Count == 1;
            Answer("keep", TwoField);
            check(memoryOnly && otherNone && otherOwn && back && torn && BagLockStore.TryRead(File.ReadAllText(FileOf("test")), out var saved) && saved.Count == 2,
                "LOCK-3: each world's locks are read by the tick's LockSync when the world changes, never by the report's text; a torn file is no lock, one log line, and the next lock writes it anew");

            // an answer stale twice: its lock is applied, its goal is not
            Fresh();
            Time.realtimeSinceStartup = 10f;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision, "첫 시도", "try1", "follow", "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            ReportSendGuardTests.HostSpeaks("철 캐줘", 10f);
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.Wood, "나무", 3, "other");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 2, AIBrain.GoalRevision, "일단 미룰게요", "stale twice", "defer", Plan + TwoField));
            AIPlanner.TickPending(w, p, 11f);
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "other");
            var goalBefore = AIGoals.Goal;
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            check(ReferenceEquals(AIGoals.Goal, goalBefore) && AIPlanner.Cur.LastDecision?.Report == 2 && AIPlanner.BagLockText() == Two, "LOCK-4: a stale answer's lock is applied though its goal is not");

            // a store of the bag made into its item steps: an answer while the first errand runs, then the next step starts
            (AIGoal next, bool firstKept) Store(int built, string lockField)
            {
                Fresh();
                AIBody.Bag[ObjectID.Wood] = 5; AIBody.Bag[ObjectID.HeartBerry] = 7;
                var plan = AIPlanner.Cur.Plan; var request = new PlanStep("store", null, -1);
                plan.Set("llm:gemini#90", new[] { request, new PlanStep("home", null, -1) });
                plan.ReplaceTidy(request, new[] { new PlanStep("store", "Wood", 0, "chest:1,1", keep: 0), new PlanStep("store", "HeartBerry", 0, "chest:1,1", keep: built) { KeepLock = built } });
                AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 0, plan.Source, "chest:1,1", 0, -1);
                var running = AIGoals.Goal;
                Answer("keep", lockField);
                bool same = ReferenceEquals(AIGoals.Goal, running) && running.IsReal && running.keep == 0;
                AIGoals.ClearGoal(new GoalEnd("test", "cancelled") { By = EndBy.Upper, ByAnswer = true });
                AIPlanner.Cur._planNext = true;
                AIPlanner.TickNextStep(w, p, 3f);
                if (!AIGoals.Goal.IsReal) AIPlanner.TickNextStep(w, p, 3.1f);
                return (AIGoals.Goal, same);
            }
            var all = Store(0, "\"lock\":{\"HeartBerry\":true,\"Wood\":true}");
            var some = Store(0, "\"lock\":{\"HeartBerry\":3}");
            var freed = Store(3, "\"lock\":{\"HeartBerry\":false}");
            check(all.firstKept && some.firstKept && freed.firstKept && all.next.kind == GoalKind.Home
                && some.next.kind == GoalKind.Store && some.next.item == ObjectID.HeartBerry && some.next.keep == 3
                && freed.next.kind == GoalKind.Store && freed.next.item == ObjectID.HeartBerry && freed.next.keep == 0,
                $"LOCK-5: a lock answered after the store was made into steps: the running errand goes on, a step with nothing left is passed ({all.next.kind}), one keeps more ({some.next.keep}) or less ({freed.next.keep})");
        }
        finally
        {
            AIPlanner.LockPath = () => null;
            Harness.Reset();
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    private enum TidyEnd { Confirmed, Blocked, Stopped, NoWay, NoRoom, Decided, RoleChanged }

    private static void FinalTidy(Action<bool, string> check)
    {
        void Finish(TidyEnd end, Judge mark = Judge.Unused, bool host = false, bool hasGear = true)
        {
            Harness.Reset();
            AITestSwitches.ChestSortActive = true;
            var state = AIPlanner.Cur;
            state._inAnswer = true;  // keep the end report queued while inspecting its gear question and events
            state.PlanTrigger = host ? "host_said" : "periodic";
            var request = new PlanStep("store", null, -1);
            state.Plan.Set("llm:gemini#90", new[] { new PlanStep("home", null, -1), request });
            state.Plan.Advance();
            var piece = new GearPiece { At = GearAt.Bag, Owner = "Gemini", Item = "CopperBreastArmor", Kind = "BreastArmor", Slot = 4 };
            var row = new PlanStep("store", piece.Item, 1, "chest:1,2", slot: piece.Slot);
            if (!state.Plan.ReplaceTidy(request, new[] { row })) throw new InvalidOperationException("Failed to expand the final tidy");
            var ledger = AIPlanner.MarkTidyGearForTest(row, piece, mark);
            bool moved = end == TidyEnd.Confirmed;
            if (end == TidyEnd.NoWay)
            {
                AIUnusedGearFacts.Bag = new GearFacts { Me = piece.Owner, Pieces = { piece } };
                AIChestSortBase.UnusedChest = new SortChest { Key = row.Where, Opened = true, Free = 1 };
                AIWayLayer.Memory.ChestRankForTest = 1;
                check(!AIPlanner.UnusedStepGate(Harness.World, Harness.Player, row, out bool keep) && keep,
                    "pol.upper-ask-no-refuse: past ChestRank does not pre-defer the explicit tidy unused gear row at its start gate");
                state._inAnswer = false;
                return;
            }
            if (end == TidyEnd.Decided)
            {
                AIUnusedGearFacts.Bag = new GearFacts { Me = piece.Owner, Pieces = { piece } };
                AIChestSortBase.UnusedChest = new SortChest { Key = row.Where, Opened = true, Free = 1 };
                AIWayLayer.Memory.ChestRankForTest = 0;
                ledger.DeepPiece(ledger.Get(piece.Key).N, piece.Item, Judge.Use, "", piece.Owner, 1);
                check(AIPlanner.UnusedStepGate(Harness.World, Harness.Player, row, out bool keep) && keep && ledger.Get(piece.Key)?.Value == Judge.Use
                    && AIPlanner.PendingEventRecordsForTest().Exists(e => e.Payload is GearStepSkippedPayload skipped && skipped.StepWhy == AIUnusedMove.StepWhy.Decided),
                    "the deep thought keeps the piece after its tidy step was made: the step is passed over at its start gate");
                state._inAnswer = false;
                return;
            }
            if (end == TidyEnd.RoleChanged)
            {
                AIUnusedGearFacts.Bag = new GearFacts { Me = piece.Owner, Pieces = { piece } };
                AIChestSortBase.UnusedChest = new SortChest { Key = row.Where, X = 1, Y = 2, Opened = true, Free = 1 };
                var roles = AIShare.UnusedRoles = new ChestRoleTable { Assigned = true };
                roles.Of(row.Where).R[ChestGroup.Gear] = 1;
                bool goes = !AIPlanner.UnusedStepGate(Harness.World, Harness.Player, row, out _);
                AIShare.UnusedRoles = AIChestRoles.SetUnused(roles, new List<SortChest> { AIChestSortBase.UnusedChest }, row.Where, true, 1);
                check(goes && AIPlanner.UnusedStepGate(Harness.World, Harness.Player, row, out _) && ledger.Get(piece.Key)?.Value == mark
                    && AIPlanner.PendingEventRecordsForTest().Exists(e => e.Payload is GearStepSkippedPayload skipped && skipped.StepWhy == AIUnusedMove.StepWhy.RoleChanged),
                    "the chest of a 나눔 step became [안 씀] after the step was made: the step is passed over at its start gate, the mark stays");
                state._inAnswer = false;
                return;
            }
            if (end == TidyEnd.NoRoom)
            {
                AIUnusedGearFacts.Bag = new GearFacts { Me = piece.Owner, Pieces = { piece } };
                AIChestSortBase.UnusedChest = new SortChest { Key = row.Where, Opened = true, Free = 0 };
                AIWayLayer.Memory.ChestRankForTest = 0;
                check(AIPlanner.UnusedStepGate(Harness.World, Harness.Player, row, out bool keep) && keep,
                    $"BAG-F1: {end} defers the last unused gear row at its actual start gate");
            }
            else
            {
                AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Store, ObjectID.CopperBreastArmor, piece.Item,
                    row.Count, state.Plan.Source, row.Where, row.Keep, row.Slot);
                var goal = AIGoals.Goal;
                AIInventory.MovedForGoalFn = g => moved && ReferenceEquals(goal, g) && ReferenceEquals(AIGoals.Goal, g) ? 1 : 0;
                if (end == TidyEnd.Stopped)
                    check(AIPlanner.ApplyStep(Harness.World, Harness.Player, 2f, -1, true, goal, true) == "stopped",
                        "BAG-F1: step.stop ends the active store before any movement");
                else if (end == TidyEnd.Blocked)
                    AIGoals.EndGoal(Harness.World, Harness.Player, 2f, AIGoals.EndIn(StepPath.ExecBlocked, "no room", "no room"),
                        EndOrder.ClearStopReport, "blocked");
                else
                {
                    AIInventory.Observed = true;
                    check(AIGoals.CheckDone(Harness.World, Harness.Player, 2f), "BAG-F1: observed store goes through goal completion");
                }
                AIInventory.MovedForGoalFn = null;
            }
            state._inAnswer = false;
            var result = AIPlanner.LastEndForTest;
            var tidy = state.BagTidy;
            bool record = AIPlanner.PendingEventRecordsForTest().Exists(e => e.Kind == EventKind.StorageEvent && e.SubKind == (int)StorageEventKind.GearMoved);
            var path = end == TidyEnd.Blocked ? StepPath.SoftFail : end == TidyEnd.Stopped ? StepPath.UpperStop : StepPath.Finished;
            check(!state.Plan.Active && AIPlanner.PendingTriggerForTest == "plan_done"
                && result?.Path == path && result.Done == (moved ? 1 : 0)
                && ledger.Get(piece.Key)?.Value == mark
                && Harness.Trace.Contains("tidy-failed " + piece.Item) == (end == TidyEnd.Blocked)
                && record == moved && tidy.Puts.ContainsKey(piece.Item) == moved,
                $"BAG-F1/BAG-C3 final {mark} {end}: only confirmed movement records a put and emits GearMoved; the mark itself moves with the confirmed store");
            bool endAsk = tidy.EndAsk;
            AIPlanner.BagTidyTestHasGear = hasGear;
            bool asked = AIPlanner.BagTidyGatherForTest("plan_done", 91);
            check(endAsk == !host && asked == (!host && hasGear) && !tidy.EndAsk
                && tidy.AskReport == (asked ? 91 : -1) && !AIPlanner.BagTidyGatherForTest("plan_done", 92),
                $"BAG-C2 final tidy {end}, host={host}, candidates={hasGear}: one end question with its report number");
        }
        bool unusedWas = ChestRoleTable.UnusedOn; ChestRoleTable.UnusedOn = true;
        try
        {
            Finish(TidyEnd.Confirmed);
            Finish(TidyEnd.Blocked);
            Finish(TidyEnd.Blocked, Judge.Share);
            Finish(TidyEnd.Confirmed, host: true);
            Finish(TidyEnd.Confirmed, hasGear: false);
            Finish(TidyEnd.Stopped);
            Finish(TidyEnd.NoWay);
            Finish(TidyEnd.NoRoom);
            Finish(TidyEnd.Decided);
            Finish(TidyEnd.RoleChanged, Judge.Share);
        }
        finally
        {
            ChestRoleTable.UnusedOn = unusedWas;
            AIShare.UnusedRoles = null;
            AIInventory.MovedForGoalFn = null;
            AIInventory.Observed = false;
            AIUnusedGearFacts.Bag = null;
            AIChestSortBase.UnusedChest = null;
            AIWayLayer.Memory.ChestRankForTest = 0;
            Harness.Reset();
        }
    }

    // t1283.8: plan [smelt take CopperBar 16 → follow] (answer #30); the take finishes with 16 bars in the bag that the
    // follow does not use. Before: 'next follow without a call' in the same frame, the upper LLM never decided.
    private static void TakeThenFollow()
    {
        Harness.Reset();
        AIPlanner.Cur.Plan.Set("llm:gemini#30", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 16, "station:Furnace@39,-13", -1, -1, "take"), new PlanStep("follow", null, 0) });
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Smelt, ObjectID.None, "CopperBar", 16, "llm:gemini#30", "station:Furnace@39,-13", -1, -1, "take");
        AIBody.StartSkill(Harness.World, Harness.Player, new ProbeSkill("smelt-take"), 0);
    }
    private static bool EndTake(float now)
    {
        AISmelt.Unused = "CopperBar 16개"; AIGoalFeatures.Done = true; Time.realtimeSinceStartup = now;
        bool ended = AIGoals.CheckDone(Harness.World, Harness.Player, now);
        AIGoalFeatures.Done = false;
        AIPlanner.TickNextStep(Harness.World, Harness.Player, now + 0.05f);   // production would start the next step here
        return ended;
    }

    private static void RunPause(Action<bool, string> check)
    {
        // ---- N7: the plan waits for one call; keep starts the next step as it was
        TakeThenFollow();
        bool ended = EndTake(1);
        var plan = AIPlanner.Cur.Plan;
        check(ended && !AIGoals.Goal.IsReal && plan.Active && plan.Paused != null && plan.Index == 0 && Harness.Trace.Exists(t => t.StartsWith("report " + AIPlanRules.PauseTrigger)),
            "N7 t1283.8: the take ended with bars no later step uses: the follow does not start by itself, the upper LLM is called (plan_step_unused)");
        string pj = plan.ReportJson(x => x);
        check(pj.Contains("\"paused\":") && pj.Contains("CopperBar 16개") && pj.Contains("쓰이지 않음") && pj.Contains("\"next\":[\"follow\"]"),
            "N7: the report's plan shows the taken item and count, that the rest does not use it, and the remaining steps: " + pj);
        AIPlanner.AnswerForTest(null);   // keep: nothing replaces the plan
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 2);
        check(plan.Paused == null && AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Follow && AIGoals.Goal.source == "llm:gemini#30" && plan.Index == 1,
            "N7: keep (or a failed / dropped answer) ends the wait: the next step 'follow' starts as planned");

        // set: the upper LLM stores the bars first; the new plan replaces the waiting one
        TakeThenFollow(); EndTake(1);
        AIPlanner.AnswerForTest(() => AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 2,
            new List<PlanStep> { new PlanStep("store", "CopperBar", -1), new PlanStep("follow", null, 0) }, new List<HostOrder>(), "llm:gemini#32"));
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 2.05f);
        check(AIGoals.Goal.kind == GoalKind.Store && AIPlanner.Cur.Plan.Source == "llm:gemini#32" && AIPlanner.Cur.Plan.Paused == null,
            "N7: set [store CopperBar → follow] replaces the waiting plan; its first step runs");

        // the scene as it was: another report (#31, fight_end) was on the way when the take ended
        TakeThenFollow();
        AIPlanner.RequestReplan(Harness.World, Harness.Player, EventRecord.ReplanMoveScriptStall("fight_end fixture", Array.Empty<string>()));
        int first = AIPlanner.ReqReportForTest;
        EndTake(1);
        check(AIPlanner.Cur.Plan.Paused != null && AIPlanner.Pending && AIPlanner.Cur._pauseReport == 0,
            "N7: with a report on the way the call waits behind it; the plan waits too");
        AIPlanner.AnswerForTest(null);   // the earlier report's keep says nothing about the bars
        check(AIPlanner.Cur.Plan.Paused != null && !AIGoals.Goal.IsReal, "N7: the answer to the earlier report does not end the wait");
        AIPlanner.TickPending(Harness.World, Harness.Player, 3);
        check(AIPlanner.Cur._pauseReport > first && Harness.Trace.Exists(t => t.StartsWith("report " + AIPlanRules.PauseTrigger)),
            "N7: plan_step_unused goes next; its answer is the one the plan waits for");
        AIPlanner.AnswerForTest(null);
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 4);
        check(AIGoals.Goal.kind == GoalKind.Follow && AIPlanner.Cur.Plan.Paused == null, "N7: its answer (keep) starts the follow");

        // no answer in time: the plan goes on, the member does not stand waiting
        TakeThenFollow(); EndTake(1);
        AIPlanner.PauseTickForTest(1 + AIPlanRules.PauseMaxSeconds - 1);
        check(AIPlanner.Cur.Plan.Paused != null, "N7: still waiting before the time limit");
        AIPlanner.PauseTickForTest(1 + AIPlanRules.PauseMaxSeconds);
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 200);
        check(AIGoals.Goal.kind == GoalKind.Follow && AIPlanner.Cur.Plan.Paused == null, "N7: no answer within the stale limit: the next step starts");

        // the upper LLM cannot be asked now (limit / bridge down): no wait at all, the plan goes on as before
        TakeThenFollow(); AIPlanner.HoldOrderRetryForTest(1000);
        EndTake(1);
        check(AIGoals.Goal.kind == GoalKind.Follow && AIPlanner.Cur.Plan.Paused == null && !Harness.Trace.Exists(t => t.StartsWith("report " + AIPlanRules.PauseTrigger)),
            "N7: with the upper LLM unavailable the plan does not wait (the next step starts)");

        // every taken result used later (Unused null): unchanged, no call
        TakeThenFollow(); AISmelt.Unused = null; AIGoalFeatures.Done = true;
        AIGoals.CheckDone(Harness.World, Harness.Player, 1); AIGoalFeatures.Done = false;
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 1.05f);
        check(AIGoals.Goal.kind == GoalKind.Follow && !Harness.Trace.Exists(t => t.StartsWith("report ")), "N7: results the rest uses: the next step starts without a call, as before");
    }

    private sealed class PendingDrop : ProbeSkill
    {
        private readonly InventoryDropProgress _drop;
        public PendingDrop(InventoryDropProgress drop) : base("inventory:drop") { _drop = drop; }
        public override void Cleanup(Unity.Entities.World server) => _drop.Interrupt(true, "Friend", false);
    }

    private static void RunDropEnds(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;
        InventoryDropProgress Start()
        {
            Harness.Reset();
            var step = new PlanStep("drop", "Wood", 5);
            AIPlanner.Cur.Plan.Set("llm:gemini#38", new List<PlanStep> { step, new PlanStep("follow", null, 0) });
            AIGoals.SetGoal(w, p, GoalKind.Drop, ObjectID.Wood, "Wood", 5, "llm:gemini#38");
            return AIInventory.DropProgress = new InventoryDropProgress(step, 5);
        }

        foreach (string decision in new[] { "keep", "ask" })
        {
            var drop = Start();
            Time.realtimeSinceStartup = 10f;
            drop.Sent(5, 7, 9f);
            var skill = new PendingDrop(drop);
            AIBody.StartSkill(w, p, skill, 9f);
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson(decision, 1, AIBrain.GoalRevision, "중단", "확인 중단", null, "\"step\":{\"stop\":true}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            var result = AIPlanner.LastEndForTest;
            check(skill.Status == SkillStatus.Cancelled && drop.Unconfirmed && !drop.CanSend(1)
                && result?.Path == StepPath.Unconfirmed && result.Outcome == "unknown" && result.Trigger == "goal_stalled"
                && result.StopAnswerReport == 1 && result.What == drop.Summary() && result.EndWhy == result.What
                && result.What.Contains("Friend 습득 시도 관측") && AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.Index == 0,
                $"drop: {decision} + step.stop interrupts the request before settlement, preserving observed pickup and holding the same step");
        }
        foreach (string state in new[] { "unsent", "completed", "unknown" })
        {
            var drop = Start();
            if (state != "unsent")
            {
                drop.Sent(5, 5, 1f);
                drop.Observe(state == "completed" ? 0 : -1, 7f, false, null, false);
            }
            AIPlanner.ApplyStep(w, p, 8f, -1, true, AIGoals.Goal, true);
            check(AIPlanner.LastEndForTest?.Path == (state == "unknown" ? StepPath.Unconfirmed : StepPath.UpperStop),
                $"drop: step.stop preserves {state} handling");
        }

        var partial = Start();
        partial.Sent(2, 2, 1f);
        var pendingSnapshot = AIWText.Freeze(partial);
        partial.Observe(0, 2f, true, "Friend", true);
        var snapshot = AIWText.Of(AIWText.Freeze(partial));
        check(AIWText.Of(pendingSnapshot).Contains("\"_pending\":2") && snapshot == AIWText.Of(partial)
            && snapshot.Contains("\"_pending\":0") && snapshot.Contains("Friend") && snapshot.Contains("Confirmed"),
            "drop: W snapshot isolates pending count, confirmed count and pickup evidence");
        AIInventory.MovedForGoalFn = g => partial.Confirmed;
        try
        {
            var rules = AIBrain.EnsureCraftStateForTest(AIGoals.GoalRevision);
            var pick = rules.Decide(Array.Empty<CraftRow>(), new CraftFacts
            {
                Step = GoalKind.Drop, Now = 3f, StepKey = "drop Wood 5", InBag = false, Hp = 100, MaxHp = 100
            }, CraftScriptParams.Default);
            AIBrain.QueueAndApplyCraftDecisionForTest(w, p, 3f, pick);
            var result = AIPlanner.LastEndForTest;
            check(result?.Path == StepPath.ExecBlocked && result.Cls == "no_item" && result.Done == 2
                && result.What == partial.Summary() + " · " + pick.BlockedWhy
                && result.EndWhy == result.What
                && !result.What.Contains(AIGoals.BlockedWhy)
                && !result.EndWhy.Contains(AIGoals.BlockedWhy)
                && AIPlanner.Cur.Plan.Held?.Done == 2,
                "drop: blocked after two of five preserves the no-item reason and pickup evidence cleanly in report and cause");
        }
        finally { AIInventory.MovedForGoalFn = null; }
    }

    private static void RunHeldProgress(Action<bool, string> check)
    {
        try
        {
            Harness.Reset();
            var step = new PlanStep("drop", "Wood", 4);
            AIPlanner.Cur.Plan.Set("llm:gemini#39", new List<PlanStep> { step });
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Drop, ObjectID.Wood, "Wood", 4, "llm:gemini#39");
            var drop = AIInventory.DropProgress = new InventoryDropProgress(step, 4);
            drop.Sent(4, 7, 1f);
            drop.Observe(6, 7f, false, null, false);
            check(AIGoals.CheckDone(Harness.World, Harness.Player, 7f) && AIPlanner.Cur.Plan.IsHeld
                && AIPlanner.LastEndForTest?.Path == StepPath.Unconfirmed && AIPlanner.LastEndForTest.Outcome == "unknown"
                && AIPlanner.LastEndForTest.Trigger == "goal_stalled" && AIPlanner.LastEndForTest.What == drop.Summary()
                && AIPlanner.LastEndForTest.EndWhy == drop.Summary(), "drop: timeout closes unknown with the same observation for the report and memory");

            // Blocked take captures moved progress before ClearGoal and preserves it on PlanHeld.Done
            Harness.Reset();
            AIInventory.MovedForGoalFn = g => 1;
            AIPlanner.Cur.Plan.Set("llm:gemini#40", new List<PlanStep> { new PlanStep("take", "CopperBar", 2, "base"), new PlanStep("follow", null, 0) });
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Take, ObjectID.None, "CopperBar", 2, "llm:gemini#40", "base");
            AIGoals.EndGoal(Harness.World, Harness.Player, 10f, AIGoals.EndIn(StepPath.ExecBlocked, "1/2개 꺼냄, 나머지 1개 없음", "1/2개 꺼냄"), EndOrder.ClearStopReport, "blocked");
            check(AIPlanner.Cur.Plan.Held != null && AIPlanner.Cur.Plan.Held.Done == 1,
                "held progress: blocked take captures MovedForGoal before ClearGoal onto PlanHeld.Done");

            // Actual separate inventory store goal end (OwnsGoal == true) reads MovedForGoal == 7 on its own end without overwriting PlanHeld.Done
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Store, ObjectID.Wood, "Wood", 5, "separate-store", "base");
            var storeGoal = AIGoals.Goal;
            AIInventory.MovedForGoalFn = g => ReferenceEquals(g, storeGoal) ? 7 : 0;
            AIGoals.EndGoal(Harness.World, Harness.Player, 12f, AIGoals.EndIn(StepPath.Finished, "", "done"), EndOrder.ClearStopReport, "completed");
            check(AIInventory.OwnsGoal(storeGoal) && AIPlanner.LastEndForTest != null && AIPlanner.LastEndForTest.Done == 7
                && AIPlanner.Cur.Plan.Held != null && AIPlanner.Cur.Plan.Held.Done == 1,
                "held progress: separate inventory store goal captures moved=7 on its own StepResult without overwriting PlanHeld.Done");

            // Blocked smelt put records raw putUnits; blocked smelt take records receivedUnits
            Harness.Reset();
            AISmelt.PutUnits = 6; AISmelt.ReceivedUnits = 0;
            AIPlanner.Cur.Plan.Set("llm:gemini#41", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 4, "station:Furnace@1,1", -1, -1, "put") });
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Smelt, ObjectID.None, "CopperBar", 4, "llm:gemini#41", "station:Furnace@1,1", -1, -1, "put");
            AIGoals.EndGoal(Harness.World, Harness.Player, 20f, AIGoals.EndIn(StepPath.ExecBlocked, "광석 부족", "광석 부족"), EndOrder.ClearStopReport, "blocked");
            check(AIPlanner.Cur.Plan.Held != null && AIPlanner.Cur.Plan.Held.Done == 6,
                "held progress: blocked smelt put captures raw putUnits onto PlanHeld.Done");

            Harness.Reset();
            AISmelt.PutUnits = 0; AISmelt.ReceivedUnits = 3;
            AIPlanner.Cur.Plan.Set("llm:gemini#42", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 5, "station:Furnace@1,1", -1, -1, "take") });
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Smelt, ObjectID.None, "CopperBar", 5, "llm:gemini#42", "station:Furnace@1,1", -1, -1, "take");
            AIGoals.EndGoal(Harness.World, Harness.Player, 30f, AIGoals.EndIn(StepPath.ExecBlocked, "꺼낼 주괴 없음", "꺼낼 주괴 없음"), EndOrder.ClearStopReport, "blocked");
            check(AIPlanner.Cur.Plan.Held != null && AIPlanner.Cur.Plan.Held.Done == 3,
                "held progress: blocked smelt take captures receivedUnits onto PlanHeld.Done");

            // Blocked gather more captures acquired count (bag delta) onto PlanHeld.Done; gather total records 0
            Harness.Reset();
            AIBody.Bag[ObjectID.Wood] = 2;
            AIPlanner.Cur.Plan.Set("llm:gemini#43", new List<PlanStep> { new PlanStep("gather", "Wood", 5) { CountIs = "more" } });
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.Wood, "Wood", 5, "llm:gemini#43", "", -1, -1, countIs: "more");
            AIBody.Bag[ObjectID.Wood] = 5;   // acquired 3 more during this goal
            AIGoals.EndGoal(Harness.World, Harness.Player, 40f, AIGoals.EndIn(StepPath.ExecBlocked, "근처 나무 없음", "근처 나무 없음"), EndOrder.ClearStopReport, "blocked");
            check(AIPlanner.Cur.Plan.Held != null && AIPlanner.Cur.Plan.Held.Done == 3,
                "held progress: blocked gather more captures acquired count (3) before ClearGoal onto PlanHeld.Done");

            Harness.Reset();
            AIBody.Bag[ObjectID.Wood] = 2;
            AIPlanner.Cur.Plan.Set("llm:gemini#44", new List<PlanStep> { new PlanStep("gather", "Wood", 5) { CountIs = "total" } });
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.Wood, "Wood", 5, "llm:gemini#44", "", -1, -1, countIs: "total");
            AIBody.Bag[ObjectID.Wood] = 4;
            AIGoals.EndGoal(Harness.World, Harness.Player, 50f, AIGoals.EndIn(StepPath.ExecBlocked, "근처 나무 없음", "근처 나무 없음"), EndOrder.ClearStopReport, "blocked");
            check(AIPlanner.Cur.Plan.Held != null && AIPlanner.Cur.Plan.Held.Done == 0,
                "held progress: blocked gather total records Done=0 onto PlanHeld.Done");
        }
        finally
        {
            AIInventory.MovedForGoalFn = null;
            AISmelt.PutUnits = 0;
            AISmelt.ReceivedUnits = 0;
        }
    }

    // Production keep/ask + follow execution path (OnOrder -> HeldAnswer -> bindSrc -> BindKeepFollow -> StartNextStep -> SetGoal -> EndGoal)
    // across all five outcomes: Resumed, AcceptedNext, AcceptedLast (AcceptedClosed), NoCarry, and Declined (Rejected).
    private static void RunKeepAskFollow(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        void HoldPlan(string src, List<PlanStep> steps, int firstReport)
        {
            AIPlanner.Cur.Plan.Set(src, steps);
            var blocked = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = steps[0].Text, Source = src, InPlan = true, PlanAt = 1, PlanOf = steps.Count });
            AIPlanner.Cur.Plan.Hold(blocked, 1f);
            AIPlanner.Cur.Plan.Held.FirstReport = firstReport;
        }

        // 1) Resumed: keep + follow resumes held step 0, binds order to resumed plan source, and next SetGoal carries order ID
        Harness.Reset();
        var oOther1 = new HostOrder { Id = 99, Text = "다른 계획 지시", State = "따름", Source = "llm:other#1" };
        var oResumed = new HostOrder { Id = 10, Text = "나무 10개 모으기", State = "막힘", Source = "" };
        AIPlanner.Orders.Add(oOther1, null);
        AIPlanner.Orders.Add(oResumed, null);
        AIPlanner.OrderReportForTest(10);
        HoldPlan("llm:gemini#50", new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("follow", null, 0) }, firstReport: 50);
        AIPlanner.ApplyKeepAskForTest(w, p, 10f,
            new PlanAnswerJ { decision = "keep", order = "follow", why = "다시 시도" },
            new PlanAnswer { Decision = "keep" },
            reqReport: 51);
        AIPlanner.TickNextStep(w, p, 10.1f);
        check(AIPlanner.Cur.Plan.Active && !AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Index == 0
            && oResumed.State == "따름" && oResumed.Source == "llm:gemini#50"
            && oOther1.Source == "llm:other#1"
            && AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Gather
            && Array.IndexOf(AIGoals.Goal.hostOrders ?? new int[0], 10) >= 0,
            "keep/ask follow (Resumed): binds explicit follow to resumed plan source and passes order ID to resumed SetGoal");

        // 1b) TCD1-1: keep + follow on the 3rd block of the line waits held (30 s after the block), binds the order to the held plan's
        //     source; a set while it waits carries that order to the new plan
        Harness.Reset();
        var oWait = new HostOrder { Id = 12, Text = "나무 10개 모으기", State = "막힘", Source = "" };
        AIPlanner.Orders.Add(oWait, null);
        AIPlanner.OrderReportForTest(12);
        var waitSteps = new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("follow", null, 0) };
        AIPlanner.Cur.Plan.Set("llm:gemini#70", waitSteps);
        var third = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = waitSteps[0].Text, Source = "llm:gemini#70", InPlan = true, PlanAt = 1, PlanOf = 2 });
        third.Nth = 3;
        AIPlanner.Cur.Plan.Hold(third, 1f);
        AIPlanner.Cur.Plan.Held.FirstReport = 70;
        AIPlanner.ApplyKeepAskForTest(w, p, 10f, new PlanAnswerJ { decision = "keep", order = "follow", why = "다시 시도" }, new PlanAnswer { Decision = "keep" }, reqReport: 71);
        AIPlanner.TickNextStep(w, p, 10.1f);
        bool keepWaits = AIPlanner.Cur.Plan.IsHeld && !AIPlanner.Cur.Plan.Active && Math.Abs(AIPlanner.Cur.Plan.Held.ResumeAt - 31f) < 1e-3f
            && oWait.State == "따름" && oWait.Source == "llm:gemini#70";
        AIPlanner.ApplyPlanForTest(w, p, 12f, new List<PlanStep> { new PlanStep("gather", "Stone", 5) }, new List<HostOrder>(), "llm:gemini#72");
        check(keepWaits && AIPlanner.Cur.Plan.Active && AIPlanner.Cur.Plan.Source == "llm:gemini#72" && oWait.State == "따름" && oWait.Source == "llm:gemini#72",
            $"keep/ask follow (TCD1-1): a keep on the 3rd block waits held and binds follow to the held plan; a set meanwhile carries it (waits={keepWaits}, order {oWait.State} {oWait.Source})");

        // 2) AcceptedNext: keep + step.stop + follow accepts held step 0, advances to step 1 (follow), binds order to plan source,
        //    next SetGoal receives order ID, and failing that next step transitions the host order to 막힘
        Harness.Reset();
        var oOther2 = new HostOrder { Id = 98, Text = "다른 계획 지시", State = "따름", Source = "llm:other#2" };
        var oNext = new HostOrder { Id = 11, Text = "나무 포기하고 따라와", State = "막힘", Source = "" };
        AIPlanner.Orders.Add(oOther2, null);
        AIPlanner.Orders.Add(oNext, null);
        AIPlanner.OrderReportForTest(11);
        HoldPlan("llm:gemini#60", new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("follow", null, 0) }, firstReport: 60);
        AIPlanner.ApplyKeepAskForTest(w, p, 20f,
            new PlanAnswerJ { decision = "keep", order = "follow", why = "앞 단계 받아들이고 따라가기 진행" },
            new PlanAnswer { Decision = "keep", HasStep = true, StepStop = true },
            reqReport: 61);
        AIPlanner.TickNextStep(w, p, 20.1f);
        bool nextGoalBound = AIPlanner.Cur.Plan.Active && !AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Index == 1
            && oNext.State == "따름" && oNext.Source == "llm:gemini#60"
            && oOther2.Source == "llm:other#2"
            && AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Follow && AIGoals.Goal.source == "llm:gemini#60"
            && Array.IndexOf(AIGoals.Goal.hostOrders ?? new int[0], 11) >= 0;
        // Failing the accepted next step transitions the bound host order to 막힘 through production EndGoal -> Settle
        AIGoals.EndGoal(w, p, 21f, AIGoals.EndIn(StepPath.ExecBlocked, "호스트 못 찾음", "호스트 못 찾음"), EndOrder.ClearStopReport, "blocked");
        check(nextGoalBound && oNext.State == "막힘",
            $"keep/ask follow (AcceptedNext): binds order #11 to resumed plan, next SetGoal carries #11 ({nextGoalBound}), and failing next step sets order to 막힘 ({oNext.State})");

        // 3) AcceptedLast (AcceptedClosed): accepting the last held step closes the plan and reverts newly-followed empty-source order to 미룸
        Harness.Reset();
        var oLast = new HostOrder { Id = 12, Text = "단일 단계 지시", State = "막힘", Source = "" };
        AIPlanner.Orders.Add(oLast, null);
        AIPlanner.OrderReportForTest(12);
        HoldPlan("llm:gemini#70", new List<PlanStep> { new PlanStep("gather", "Wood", 10) }, firstReport: 70);
        AIPlanner.ApplyKeepAskForTest(w, p, 30f,
            new PlanAnswerJ { decision = "keep", order = "follow", why = "마지막 단계 받아들임" },
            new PlanAnswer { Decision = "keep", HasStep = true, StepStop = true },
            reqReport: 71);
        check(!AIPlanner.Cur.Plan.Active && !AIPlanner.Cur.Plan.IsHeld
            && oLast.State == "미룸" && oLast.Source == null && !string.IsNullOrEmpty(AIPlanner.RejectedForTest),
            "keep/ask follow (AcceptedLast): closing the last held step reverts newly-followed order to 미룸 with no orphan");

        // 4) NoCarry: ask/keep + follow with no active plan, no held plan, and no real goal reverts newly-followed order to 미룸;
        //    omitting follow leaves an existing followed order untouched
        Harness.Reset();
        var oNoCarry = new HostOrder { Id = 13, Text = "대상 없는 지시", State = "받음", Source = "" };
        AIPlanner.Orders.Add(oNoCarry, null);
        AIPlanner.OrderReportForTest(13);
        AIPlanner.ApplyKeepAskForTest(w, p, 40f,
            new PlanAnswerJ { decision = "ask", order = "follow", say = "어느 쪽으로 갈까요?", why = "되묻기" },
            new PlanAnswer { Decision = "ask" },
            reqReport: 81);
        bool noCarryOk = oNoCarry.State == "미룸" && oNoCarry.Source == null && !string.IsNullOrEmpty(AIPlanner.RejectedForTest);

        Harness.Reset();
        var oKeepUntouched = new HostOrder { Id = 15, Text = "기존 고아", State = "따름", Source = "" };
        AIPlanner.Orders.Add(oKeepUntouched, null);
        AIPlanner.OrderReportForTest(15);
        AIPlanner.ApplyKeepAskForTest(w, p, 41f,
            new PlanAnswerJ { decision = "keep", order = null, why = "유지" },
            new PlanAnswer { Decision = "keep" },
            reqReport: 82);
        check(noCarryOk && oKeepUntouched.State == "따름" && oKeepUntouched.Source == "",
            "keep/ask follow (NoCarry & follow omitted): explicit follow with nothing to carry reverts to 미룸; omitted follow leaves existing orders untouched");

        // 5) Declined (Rejected): rejected held answer (step.count on held plan, or unrelated real goal running) never binds to held source
        //    and reverts newly-followed order to 미룸 while preserving existing other-plan ownership
        Harness.Reset();
        var oOther3 = new HostOrder { Id = 97, Text = "다른 계획 지시", State = "따름", Source = "llm:other#3" };
        var oDeclined = new HostOrder { Id = 14, Text = "거절된 재개 지시", State = "막힘", Source = "" };
        AIPlanner.Orders.Add(oOther3, null);
        AIPlanner.Orders.Add(oDeclined, null);
        AIPlanner.OrderReportForTest(14);
        HoldPlan("llm:gemini#90", new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("follow", null, 0) }, firstReport: 90);
        AIPlanner.ApplyKeepAskForTest(w, p, 50f,
            new PlanAnswerJ { decision = "keep", order = "follow", why = "수량만 바꿈" },
            new PlanAnswer { Decision = "keep", HasStep = true, StepStop = false, StepCount = 5 },
            reqReport: 91);
        bool declinedCountOk = AIPlanner.Cur.Plan.IsHeld && !AIPlanner.Cur.Plan.Active
            && oDeclined.State == "미룸" && oDeclined.Source == null
            && oOther3.State == "따름" && oOther3.Source == "llm:other#3"
            && !string.IsNullOrEmpty(AIPlanner.RejectedForTest);

        Harness.Reset();
        var oDeclinedGoal = new HostOrder { Id = 16, Text = "다른 목표 중 재개", State = "막힘", Source = "" };
        AIPlanner.Orders.Add(oDeclinedGoal, null);
        AIPlanner.OrderReportForTest(16);
        HoldPlan("llm:gemini#92", new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("follow", null, 0) }, firstReport: 92);
        AIGoals.SetGoal(w, p, GoalKind.Follow, ObjectID.None, "", 0, "other-goal");
        AIPlanner.ApplyKeepAskForTest(w, p, 52f,
            new PlanAnswerJ { decision = "keep", order = "follow", why = "재개 시도" },
            new PlanAnswer { Decision = "keep" },
            reqReport: 93);
        check(declinedCountOk && AIPlanner.Cur.Plan.IsHeld && oDeclinedGoal.State == "미룸" && oDeclinedGoal.Source == null,
            "keep/ask follow (Declined): rejected held answers (RejectCount and OtherGoalRefused) keep plan held, never bind to held source, and revert newly-followed order to 미룸");
    }
}

public static partial class AIPlanner
{
    // Apply's hold path in its order: the meaning is read, the answer's order is applied, then the hold.
    public static HoldMeaning HoldForTest(PlanAnswerJ a)
    {
        var meaning = HoldMeaningNow(a.order);
        ApplyOrderBoundaryForTest(Harness.World, Harness.Player, Time.realtimeSinceStartup, a, -1, null);
        ApplyHold(Harness.World, Harness.Player, Time.realtimeSinceStartup, a, meaning, S.Orders.Latest, 1f, null);
        return meaning;
    }

    // Tick's answer handling around the answer (apply: what the answer does): the report on the way is done, then the
    // wait after a step is settled with that report's id (Tick's finally).
    public static void AnswerForTest(Action apply)
    {
        int answered = _reqReport;
        CompleteTransport();
        apply?.Invoke();
        PauseSettle(answered, Time.realtimeSinceStartup);
    }
    public static void PauseTickForTest(float now) => PauseSettle(-1, now);
    public static int ReqReportForTest => _reqReport;
}
