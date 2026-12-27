using System;
using System.Collections.Generic;
using UnityEngine;

public static class Program
{
    private static int _checks, _failures;
    private static void Check(bool condition, string what)
    {
        _checks++;
        if (!condition) _failures++;
        Console.WriteLine((condition ? "  [OK] " : "  [FAIL] ") + what);   // as core-tests: the gates show the [FAIL] lines
    }
    private static ProbeSkill BeginGather()
    {
        Harness.Reset();
        AIPlanner.Orders.Add(new HostOrder { Id = 2, Text = "구리 갑옷 만들어줘", State = "따름", Source = "llm:gemini#2" }, null);
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "llm:gemini#2");
        var selected = new ProbeSkill("dig:-11,24");
        AIBody.StartSkill(Harness.World, Harness.Player, selected, 0);
        return selected;
    }
    public static int Main()
    {
        var selected = BeginGather();
        AIBody.Bag[ObjectID.CopperOre] = 10;
        int revision = AIBrain.Revision;
        bool ended = AIGoals.CheckDone(Harness.World, Harness.Player, 56.3f);
        // 2026-11-08 user decision: a measured step is completed by the program when its condition is observed
        Check(ended && !AIGoals.Goal.IsReal && AIBrain.Revision != revision, "10/10 is completed by the program (the tick stops there)");
        Check(AIBody.Current == null && selected.Status == SkillStatus.Cancelled, "the program's step completion stops the selected mining like a chosen completion");
        Check(AIPlanner.Orders.Latest.State == "따름" && AIPlanner.EndReports == 1, "ore-step completion reports goal_done and leaves the armour instruction open");
        int observations = AIBrain.RetainedExecutionRevision;
        Check(!AIGoals.CheckDone(Harness.World, Harness.Player, 58) && AIBrain.RetainedExecutionRevision == observations, "with the step done there is nothing more to complete or report");

        selected = BeginGather();
        AIPlanner.RequestReplan(Harness.World, Harness.Player,
            EventRecord.ReplanGatherScriptStall("광맥으로 가는 길 없음", Array.Empty<string>(), "구리 광맥"));
        Check(AIPlanner.Replans == 1 && AIBody.Current == selected && AIGoals.Goal.IsReal,
            "a gather replan leaves the selected body and goal running");
        AIBrain.ApplyChosen(Harness.World, Harness.Player, 60, "stop_action");
        Check(AIBody.Current == null && selected.Status == SkillStatus.Cancelled && AIGoals.Goal.IsReal, "actual Apply stop_action stops only the body");
        Check(AIPlanner.Orders.Latest.Open, "explicit action stop preserves original instruction");
        AIBrain.ApplyChosen(Harness.World, Harness.Player, 61, "mine", "mine:-11,25");
        Check(AIBody.Current != null && AIBody.Current.Key == "mine:-11,25", "actual Apply accepts a new chosen body action after stop");
        AIBody.Bag[ObjectID.CopperOre] = 10;
        AIGoals.CheckDone(Harness.World, Harness.Player, 62);
        Check(!AIGoals.Goal.IsReal && AIBody.Current == null && AIPlanner.Pending, "program step completion clears current step and queues report behind pending upper response");
        Check(AIPlanner.Orders.Latest.State == "따름", "ore-step completion leaves armour instruction open");
        AIPlanner.Orders.ApplyAnswer("done", null, "goal_done", 2, false, OrderNoteValue.Of("갑옷 전달 완료"), "upper chose done", null, null);
        Check(AIPlanner.Orders.Latest.State == "끝남", "actual host-order answer done closes original instruction");

        selected = BeginGather();
        int beforeBlocked = AIBrain.RetainedExecutionRevision;
        AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 5, new GoalBuildFacts { GatherFacts = "no source", BlockedTargets = new List<string> { "route unavailable" } });
        Check(AIGoals.Goal.IsReal && AIBody.Current == selected && AIBrain.RetainedExecutionRevision == beforeBlocked + 1, "no-progress build reports facts without cancelling a valid running choice");
        AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 6, new GoalBuildFacts { GatherFacts = "no source", BlockedTargets = new List<string> { "route unavailable" } });
        Check(AIBrain.RetainedExecutionRevision == beforeBlocked + 1, "same GoalBlockedFact values in a fresh object do not emit a duplicate notification");
        selected.Observe("progress", "6 seconds without damage");
        selected.Observe("progress", "6 seconds without damage");
        Check(selected.Status == SkillStatus.Running && selected.Facts.Count == 1 && AIBrain.RetainedExecutionRevision == beforeBlocked + 2, "actual AISkill ObserveOnce wakes once without finishing body");
        AIBrain._needReason = "준비 다시 시도";
        Check(selected.ExecutionObservations.Count == 1 && selected.ExecutionObservations[0] == "6 seconds without damage", "actual skill retains execution conditions after transient retry reason changes");
        Check(AIBrain.RetainedExecutionReason.Contains("6 seconds without damage") && AIBrain.RetainedExecutionRevision == beforeBlocked + 2, "actual ObserveExecution retains fact and revision independently of transient call reason");
        AIGoals.HandleGoalCommand(Harness.World, Harness.Player, new[] { "/ai", "goal", "none" });
        Check(!AIGoals.Goal.IsReal && AIBody.Current == null, "direct host goal clear still stops execution");

        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Home, ObjectID.None, "", 1, "llm:gemini#3");
        selected = new ProbeSkill("goto:base"); AIBody.StartSkill(Harness.World, Harness.Player, selected, 0);
        AIGoalFeatures.Done = true;
        AIGoals.CheckDone(Harness.World, Harness.Player, 1);
        Check(!AIGoals.Goal.IsReal && AIBody.Current == null && selected.Status == SkillStatus.Cancelled && AIPlanner.EndReports == 1, "feature completion (arrival) is also completed by the program");

        Harness.Reset();
        AIPlanner.Orders.Add(new HostOrder { Id = 3, Text = "갑옷 입고 보급해줘", State = "따름", Source = "llm:gemini#3" }, null);
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Equip, ObjectID.CopperBreastArmor, "구리 흉갑", 1, "llm:gemini#3", "chest", -1, 12);
        AIGoalFeatures.Done = true; AIInventory.Observed = true;
        AIGoals.CheckDone(Harness.World, Harness.Player, 2);
        Check(!AIGoals.Goal.IsReal && AIPlanner.EndReports == 1, "an observed equipment receipt is completed by the program (common completion path)");
        AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 3, new GoalBuildFacts { HasProgress = false });
        Check(!AIGoals.Observation.Contains("no current inventory choice") && AIPlanner.EndReports == 1, "a completed equipment step is not reclassified as stalled afterwards");
        Check(AIPlanner.Orders.Latest.Open, "equipment step completion preserves the original equip-and-supply request");
        Harness.Reset(); AIBody.SlotObjects[12] = ObjectID.CopperBreastArmor;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Store, ObjectID.None, "", 1, "llm:gemini#4", null, -1, 12);
        Check(AIGoals.Goal.item == ObjectID.CopperBreastArmor && AIGoals.Goal.slot == 12, "slot-only store binds the same actual item for existing chest preparation and exact movement");

        selected = BeginGather();
        selected.Run = 41;
        var stop = new AICandidate { kind = "stop_action", run = 41 };
        Check(AIActions.Stale(Harness.World, Harness.Player, stop) == null, "actual stop stale check accepts the same observed running execution");
        selected.Run = 42;
        Check(AIActions.Stale(Harness.World, Harness.Player, stop) != null, "actual stop stale check rejects late stop of run 41 after run 42 began");
        stop.run = 0;
        Check(AIActions.Stale(Harness.World, Harness.Player, stop) != null, "stop observed while idle cannot cancel a newly started run");
        AIBody.Current = null;
        Check(AIActions.Stale(Harness.World, Harness.Player, stop) == null, "idle stop remains valid while still idle");

        selected = BeginGather();
        AIBrain._needCall = false;
        selected.Status = SkillStatus.Done;
        AIBrain.OnSkillEnded(selected, 10);
        Check(AIBrain._needCall && !AIBrain.HasPendingChoices && AIGoals.Goal.IsReal,
            "ordinary completion requests another observation with no stale choice");
        selected = BeginGather();
        AIBody.BeginTail();
        AIBrain.SeedPending();
        AIBrain.ApplyChosen(Harness.World, Harness.Player, 10, "stop_action");
        Check(AIBody.Current == null && !AIBody.TailRunning && AIEdge.TailAborts == 1, "actual Apply and Body.Stop cut an active closing tail for explicit AI stop");
        Check(selected.Reason.Contains("문이 열린 채일 수 있음"), "actual EndSkill reports the cut tail and possibly open door");
        Check(!AIBrain.HasPendingChoices, "explicit stop releases the held choice");
        Check(AIGoals.Goal.IsReal && AIPlanner.Orders.Latest.Open && AIEdge.TailStartCalls == 0, "explicit AI stop preserves request and starts no replacement tail");

        selected = BeginGather();
        AIBody.BeginTail();
        AIBody.Bag[ObjectID.CopperOre] = 10;
        AIGoals.CheckDone(Harness.World, Harness.Player, 10);
        Check(AIBody.Current == null && AIEdge.TailAborts == 1 && !AIGoals.Goal.IsReal && AIPlanner.Orders.Latest.Open, "program step completion also cuts tail while preserving original instruction");

        selected = BeginGather();
        AIBody.BeginTail();
        AIGoals.HandleGoalCommand(Harness.World, Harness.Player, new[] { "/ai", "goal", "none" });
        Check(AIBody.Current == null && AIEdge.TailAborts == 1, "direct host goal clear cuts an active tail immediately");

        // N2: same-frame cancelled skill's door press input is dropped before Emit (S.use.asked stays 0), while KeepTail preserves tail input.
        {
            selected = BeginGather();
            int asked0 = AIBody.UseAsked;
            var ranSkill = AIBody.Current;
            bool ranTail = AIBody.TailOn;
            var bi = new BodyInput { usePress = AIBody.NextUseId, slot = -1 };
            AIBody.Stop(Harness.World, Harness.Player, 20f, "공용 맡기기", hard: true);
            if (AIWalkStepRules.ShouldDropFrameInput(ranSkill != null, ReferenceEquals(AIBody.Current, ranSkill), AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running, ranTail, AIBody.TailOn))
                bi = BodyInput.Idle;
            AIBody.AskUseForTest(bi, 20f);
            bool droppedOnHardStop = AIBody.UseAsked == asked0 && bi.usePress == 0;

            // Soft stop on a running closing tail (KeepTail) preserves the tail's press input.
            selected = BeginGather();
            AIBody.BeginTail();
            int askedTail0 = AIBody.UseAsked;
            var tailSkill = AIBody.Current;
            bool tailBefore = AIBody.TailOn;
            var tailBi = new BodyInput { usePress = AIBody.NextUseId, slot = -1 };
            AIBody.Stop(Harness.World, Harness.Player, 21f, "목표 끝", hard: false);
            if (AIWalkStepRules.ShouldDropFrameInput(tailSkill != null, ReferenceEquals(AIBody.Current, tailSkill), AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running, tailBefore, AIBody.TailOn))
                tailBi = BodyInput.Idle;
            AIBody.AskUseForTest(tailBi, 21f);
            bool keptOnKeepTail = AIBody.UseAsked == askedTail0 + 1 && AIBody.TailRunning;
            Check(droppedOnHardStop && keptOnKeepTail, "N2: same-frame hard Stop drops stale usePress before Emit (asked unchanged) while KeepTail preserves tail press");
        }

        selected = BeginGather();
        AIGoals.Goal = new AIGoal(); AIBrain._sd = true;
        AIBody.BeginTail(); AIBrain.SeedPending();
        AIGoals.HandleGoalCommand(Harness.World, Harness.Player, new[] { "/ai", "goal", "none" });
        Check(AIBody.Current == null && !AIBrain.HasPendingChoices && !AIBrain._sd, "host clear without a real goal clears self-defence tail and old waiting choices");

        // The inventory rows of the real choice surface: the flat store / take / inventory rows are left out (a life-bound row
        // and the stored chest's take stay), the first supply adds the goal's chest errand marked, led after the combat options,
        // and the running body, goal and order are not touched.
        selected = BeginGather();
        var goalBefore = AIGoals.Goal;
        var observation = new AIObservation();
        var ordinary = new List<AICandidate>();
        for (int i = 0; i < 30; i++) ordinary.Add(new AICandidate { kind = "mine", key = "world-" + i });
        ordinary.Add(new AICandidate { kind = "store", key = "legacy-store" });
        ordinary.Add(new AICandidate { kind = "take", key = "legacy-take" });
        ordinary.Add(new AICandidate { kind = "inventory", key = "legacy-flat" });
        ordinary.Add(new AICandidate { kind = "inventory", key = "life-bound", life = new LifeSelection() });
        ordinary.Add(new AICandidate { kind = "take", key = "stored-take", targetLabel = AIChestSort.StoredChestTakeLabel });
        var surfaced = AIBrain.Surface(Harness.World, Harness.Player, observation, ordinary);
        var rootKeys = new HashSet<string>(surfaced.ConvertAll(c => c.key), StringComparer.Ordinal);
        bool allWorld = true;
        for (int i = 0; i < 30; i++) allWorld &= rootKeys.Contains("world-" + i);
        Check(surfaced.Count == 32 && allWorld && rootKeys.Contains("life-bound") && rootKeys.Contains("stored-take") && !surfaced.Exists(c => c.key.StartsWith("legacy"))
            && !surfaced.Exists(c => c.goalChestDirect),
            "the choice surface keeps every world row, a life-bound row and the stored chest's take, and leaves out the flat store, take and inventory rows");
        AIInventoryMenu.ChestErrandHook = (_, __, ___, ____) => new AICandidate { kind = "inventory", key = "inventory:errand_store:3,0:5:0:9:1", inventory = new AIInventoryMove { mode = "errand_store" } };
        ordinary = new List<AICandidate> {
            new AICandidate { kind = "away", key = "away:5" }, new AICandidate { kind = "continue", key = "current-run" },
            new AICandidate { kind = "mine", key = "unrelated-world" }, new AICandidate { kind = "store", key = "legacy-store" }
        };
        surfaced = AIBrain.Surface(Harness.World, Harness.Player, observation, ordinary);
        var lead = surfaced.Count > 1 ? surfaced[1] : null;
        Check(surfaced.Count == 4 && surfaced[0].key == "away:5" && lead != null && lead.key == "inventory:errand_store:3,0:5:0:9:1" && lead.goalChestDirect
            && AIInventoryMenu.IsGoalChestDirect(lead) && surfaced.FindAll(c => c.goalChestDirect).Count == 1 && !surfaced.Exists(c => c.key == "legacy-store"),
            "the first supply's chest errand is marked, added once and led right after the combat options");
        AIInventoryMenu.ReadableForTest = false;
        surfaced = AIBrain.Surface(Harness.World, Harness.Player, observation, new List<AICandidate> { new AICandidate { kind = "mine", key = "unrelated-world" } });
        Check(surfaced.Count == 1 && !surfaced.Exists(c => c.goalChestDirect), "an unreadable bag gives no first supply");
        AIInventoryMenu.ResetForTest();
        Check(AIBody.Current == selected && selected.Status == SkillStatus.Running && AIBody.Stops == 0
            && ReferenceEquals(AIGoals.Goal, goalBefore) && AIPlanner.Orders.Latest.Open && AIPlanner.EndReports == 0,
            "the choice surface keeps the running task, goal and order");
        ScriptExecutionTests.Run(Check);
        SleepUseExecutionTests.Run(Check);
        ChestPointExecutionTests.Run(Check);
        AutoBagTidyTests.Run(Check);
        AIBrain.K6Probe(Check);   // a combat takeover drops the held move choice and its commit
        JoinStartTests.Run(Check);
        ExpeditionFlowTests.Run(Check);
        ListStallFlowTests.Run(Check);
        GoalCompletionTests.Run(Check);
        ObservationReviewTests.Run(Check);
        OrderCompletionTests.Run(Check);
        UpperPlanTests.Run(Check);   // 재실기 N6 / N7
        CombatTrimTests.Run(Check);   // 전투 판단지연 ① 검수 B1
        ChoiceMemoryTests.Run(Check);   // the candidate's place, the failure memory's reads of a plan
        ReportSendGuardTests.Run(Check);
        Check(new AIGoal { kind = GoalKind.Explore, mode = "" }.Text == "탐험"
            && new AIGoal { kind = GoalKind.Explore, mode = "dig" }.Text == "채굴 탐험",
            "AIGoal.Text renders Explore as 탐험 and Explore(mode=dig) as 채굴 탐험");
        // the goal's words drawn from its values (AIGoal.Ref → Core/AIGoalText): the words of 52f08deb6 for each kind, item and no item
        var goalWords = new (AIGoal g, string want)[]
        {
            (new AIGoal { kind = GoalKind.Gather, item = ObjectID.Wood, itemName = "나무", count = 10, maxCount = 12, maxOrder = 3 }, "나무(Wood) 10개 모으기 · 명시 확보 상한 12개(원부탁#3)"),
            (new AIGoal { kind = GoalKind.Craft, item = ObjectID.CopperWorkbench, itemName = "구리 작업대", count = 1, mode = "auto", where = "station:Anvil@1,0" }, "구리 작업대(CopperWorkbench) 1개 만들기 · mode=auto · where=station:Anvil@1,0"),
            (new AIGoal { kind = GoalKind.Smelt, item = ObjectID.CopperBar, count = 5, mode = "put", where = "station:Furnace@1,2" }, "자동 가공 넣기 — station:Furnace@1,2에 CopperBar 5개분 재료 넣기(가공은 시설이 함; 꺼내기는 따로)"),
            (new AIGoal { kind = GoalKind.Smelt, mode = "take", where = "station:Furnace@1,2" }, "자동 가공 꺼내기 — station:Furnace@1,2에서 결과물 나온 것과 가공 중인 것 전부 꺼내기(기지 공용; 덜 됐으면 곁에서 기다림)"),
            (new AIGoal { kind = GoalKind.Maintenance, mode = "repair", slots = new[] { 3, 1 }, item = ObjectID.IronPick, slot = 2, where = "station:SalvageAndRepairStation@0,0" }, "장비 정비 repair 2개 · slots=3,1 · item=IronPick · slot=2 · where=station:SalvageAndRepairStation@0,0"),
            (new AIGoal { kind = GoalKind.Maintenance, mode = "salvage", all = true }, "장비 정비 salvage 전체"),
            (new AIGoal { kind = GoalKind.Store, keep = 2, count = 4, where = "chest:1,2" }, "기지 상자에 보관 4개(가방에 2개 남김) chest:1,2"),
            (new AIGoal { kind = GoalKind.Store, item = ObjectID.CopperOre }, "기지 상자에 CopperOre 보관"),
            (new AIGoal { kind = GoalKind.Take, item = ObjectID.Torch, count = 3, where = "chest:4,5", slot = 7 }, "상자에서 꺼내기 Torch 3개 · chest:4,5 · 물품 칸 7"),
            (new AIGoal { kind = GoalKind.Equip }, "착용·교체"),
            (new AIGoal { kind = GoalKind.Place, count = 2, where = "base:main" }, "None을(를) base:main에 놓기 2개"),
            (new AIGoal { kind = GoalKind.Farm, item = ObjectID.HeartBerrySeed, count = 4, mode = "plant", second = "water" }, "밭 가꾸기(일구기·심기·물 주기·거두기) · mode=plant · item=HeartBerrySeed · second=water · count=4"),
            (new AIGoal { kind = GoalKind.Grave, groundVisit = true, where = "tile:3,4" }, "바닥에 남은 내 물건 줍기 — tile:3,4(그 칸에 가서 서서 자동 줍기를 기다림; 다 주웠거나 더 들어오지 않으면 끝 — 남은 것은 lost_on_down의 missing)"),
            (new AIGoal { kind = GoalKind.Goto, where = "base:main" }, "base:main(으)로 가기"),
            (new AIGoal(), "없음"),
        };
        var goalBad = new List<string>();
        foreach (var (g, want) in goalWords) if (g.Text != want) goalBad.Add($"{g.kind}: '{g.Text}'");
        var goalSlots = new AIGoal { kind = GoalKind.Maintenance, mode = "repair", slots = new[] { 3, 1 } };
        var goalRef = StepRefFact.Of(goalSlots.Ref);
        goalSlots.slots[0] = 9; goalSlots.mode = "salvage";
        Check(goalBad.Count == 0 && goalRef.Text == "장비 정비 repair 2개 · slots=3,1",
            "9b-A12 AIGoal.Text drawn from AIGoal.Ref gives the words of before for every kind; a goal reference keeps the goal as it was: " + string.Join(" | ", goalBad));

        // 9b-A22 P-124 T5 regression: GoalBlockedFact preserves DomainNote (FeatureStall), GatherFacts & PrepNote (Inventory),
        // and ExploreFrontier (Explore), suppresses duplicates via ValueEquals, and keeps Goal.note equal to the rendered observation body.
        {
            // 1) FeatureStall (DomainNote) on inventory-owned goal: Goal.note equality + ValueEquals dedup + update on change
            Harness.Reset();
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Take, ObjectID.CopperOre, "구리", 5, "llm:claude#20", "chest:1,2");
            AIGoalFeatures.StallNoteText = "상자 접근 경로 없음";
            int rev0 = AIBrain.RetainedExecutionRevision;
            AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 10f, new GoalBuildFacts { HasProgress = false });
            var obs1 = AIGoals.PeekObs();
            string body1 = AIReportObs.RenderGoalBlocked(obs1.Blocked);
            bool fsFirst = obs1.Blocked.Kind == GoalBlockedKind.FeatureStall
                && obs1.Blocked.DomainNote == "상자 접근 경로 없음"
                && body1 == "상자 접근 경로 없음"
                && AIGoals.Goal.note == body1
                && AIBrain.RetainedExecutionRevision == rev0 + 1;
            AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 11f, new GoalBuildFacts { HasProgress = false });
            bool fsDupSuppressed = AIBrain.RetainedExecutionRevision == rev0 + 1 && AIGoals.Goal.note == body1;
            AIGoalFeatures.StallNoteText = "상자가 비어 있음";
            AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 12f, new GoalBuildFacts { HasProgress = false });
            var obs2 = AIGoals.PeekObs();
            string body2 = AIReportObs.RenderGoalBlocked(obs2.Blocked);
            bool fsChanged = obs2.Blocked.DomainNote == "상자가 비어 있음"
                && body2 == "상자가 비어 있음"
                && AIGoals.Goal.note == body2
                && AIBrain.RetainedExecutionRevision == rev0 + 2;
            Check(fsFirst && fsDupSuppressed && fsChanged,
                "9b-A22 P-124 T5-1. FeatureStall(DomainNote) emits once, suppresses duplicate via ValueEquals, updates on change, and keeps Goal.note equal to rendered observation");

            // 2) Inventory (GatherFacts + PrepNote): ValueEquals dedup + change in either field re-emits
            Harness.Reset();
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 8, "llm:claude#21");
            int invRev0 = AIBrain.RetainedExecutionRevision;
            AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 20f, new GoalBuildFacts { GatherFacts = "광맥 0곳", PrepNote = "곡괭이 없음" });
            var invObs1 = AIGoals.PeekObs();
            bool invFirst = invObs1.Blocked.Kind == GoalBlockedKind.Inventory
                && invObs1.Blocked.GatherFacts == "광맥 0곳"
                && invObs1.Blocked.PrepNote == "곡괭이 없음"
                && AIReportObs.RenderGoalBlocked(invObs1.Blocked).Contains("광맥 0곳")
                && AIReportObs.RenderGoalBlocked(invObs1.Blocked).Contains("곡괭이 없음")
                && AIBrain.RetainedExecutionRevision == invRev0 + 1;
            AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 21f, new GoalBuildFacts { GatherFacts = "광맥 0곳", PrepNote = "곡괭이 없음" });
            bool invDup = AIBrain.RetainedExecutionRevision == invRev0 + 1;
            AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 22f, new GoalBuildFacts { GatherFacts = "광맥 0곳", PrepNote = "구리 곡괭이 필요" });
            bool invPrepChanged = AIBrain.RetainedExecutionRevision == invRev0 + 2 && AIGoals.PeekObs().Blocked.PrepNote == "구리 곡괭이 필요";
            AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 23f, new GoalBuildFacts { GatherFacts = "벽 2칸 막힘", PrepNote = "구리 곡괭이 필요" });
            bool invGatherChanged = AIBrain.RetainedExecutionRevision == invRev0 + 3 && AIGoals.PeekObs().Blocked.GatherFacts == "벽 2칸 막힘";
            Check(invFirst && invDup && invPrepChanged && invGatherChanged,
                "9b-A22 P-124 T5-2. Inventory(GatherFacts, PrepNote) preserves both fields, suppresses duplicate via ValueEquals, and emits when either changes");

            // 3) Explore (ExploreFrontier): ValueEquals dedup + change re-emits
            Harness.Reset();
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "탐험", 1, "llm:claude#22");
            int expRev0 = AIBrain.RetainedExecutionRevision;
            AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 30f, new GoalBuildFacts { ExploreOptions = 0, ExploreFrontierNote = "미탐험 끝 0곳" });
            var expObs1 = AIGoals.PeekObs();
            bool expFirst = expObs1.Blocked.Kind == GoalBlockedKind.Explore
                && expObs1.Blocked.ExploreFrontier == "미탐험 끝 0곳"
                && AIReportObs.RenderGoalBlocked(expObs1.Blocked) == "새 탐색 후보 없음. 미탐험 끝 0곳"
                && AIBrain.RetainedExecutionRevision == expRev0 + 1;
            AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 31f, new GoalBuildFacts { ExploreOptions = 0, ExploreFrontierNote = "미탐험 끝 0곳" });
            bool expDup = AIBrain.RetainedExecutionRevision == expRev0 + 1;
            AIGoals.CheckAfterBuild(Harness.World, Harness.Player, 32f, new GoalBuildFacts { ExploreOptions = 0, ExploreFrontierNote = "미탐험 끝 1곳(도구 부족)" });
            bool expChanged = AIBrain.RetainedExecutionRevision == expRev0 + 2 && AIGoals.PeekObs().Blocked.ExploreFrontier == "미탐험 끝 1곳(도구 부족)";
            Check(expFirst && expDup && expChanged,
                "9b-A22 P-124 T5-3. Explore(ExploreFrontier) preserves frontier field, suppresses duplicate via ValueEquals, and emits on change");
        }
        ObsBoundary7bTests.Run(Check);
        FarmBoundaryTests.Run(Check);
        MaintenanceBoundaryTests.Run(Check);
        MaintTakeScene.MaintenanceTakeTests.Run(Check);
        Stage9aC1ExecutionTests.Run(Check);
        MemoryRecordingTests.Run(Check);
        WalkStage5aExecutionTests.Run(Check);
        CoopExecutionTests.Run(Check);
        CoopProgressExecutionTests.Run(Check);
        foreach (string line in Harness.Trace) Console.WriteLine("TRACE " + line);
        Console.WriteLine($"{_checks - _failures}/{_checks} checks passed");
        Console.WriteLine(_failures == 0 ? $"EXECUTION CHECKS OK ({_checks})" : $"FAILED {_failures} of {_checks}");   // the gates read this line
        return _failures == 0 ? 0 : 1;
    }
}
