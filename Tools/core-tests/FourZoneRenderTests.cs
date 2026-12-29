// FourZoneRenderTests — verifies 4-zone report rendering, 17 timeline kinds, cause-effect merging,
// state/recent boundaries, side-facts v6/v2/v5/stock-v2 parity, and temporary dual wiring.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

public static class FourZoneRenderTests
{
    private static void Check(bool cond, string msg) => Program.Check(cond, msg);
    private static string Esc(string s) => AIReportStock.Esc(s);
    private static string Src(string rel)
        => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        GoalGroundAtSend();
        TopLevelAndAll17TimelineKinds();
        HostStopIndependentGoalAndOrphanFallback();
        DownMergeDownGoalAndZeroIdFallback();
        ReplacementSuppressionAndCountChanged();
        WorkObservationsPlanStoppedAndHostOrders();
        ReinforceOptionsBesideMaintainOptions();
        SideFactsV6V2V5StockV2AndDualWiring();
        StepEndFinalizedMergeFalsePlanHeldK3AndAcceptedBy();
        FiveItemHaveNowAndRecentFirstParity();
        MultiDownGoalsAndSlimPreservesUnacceptedTimeline();
        MultiTurnDecisionOrderTransitionsDedupAndObsParity();
        ClosedHostOrderLifetimeTests();
        GoalBlockedEventDedupAndFoldTests();
    }

    private static void GoalGroundAtSend()
    {
        var plan = new AIPlanQueue();
        plan.Set("llm:claude#9", new List<PlanStep> {
            new PlanStep("goto", "", 1, "tile:1,2"), new PlanStep("goto", "", 1, "tile:3,4") });
        var draft = new GoalFacts { Real = true, By = "me", Source = plan.Source, Do = "goto", Plan = plan,
            Orders = new AIHostOrders(), Where = plan.Current.Where, Text = "goto " + plan.Current.Where };
        GoalGroundFacts Ground(string id) => AIReportGoalGround.Summarize(1, 0,
            new List<AIReportGoalGround.Tile> { new AIReportGoalGround.Tile { Ground = id } }, "goto", null);
        draft.GoalGround = Ground("GroundStoneBlock");
        var waiting = GoalFacts.CloneSnapshot(draft);
        Check(!ReferenceEquals(waiting.GoalGround, draft.GoalGround), "ground snapshot detached");
        draft.Where = plan.Advance().Where;
        draft.Text = "goto " + draft.Where;
        draft.GoalGround = Ground("GroundDirtBlock");
        var next = GoalFacts.CloneSnapshot(draft);
        draft.GoalGround = null;
        foreach (var g in new[] { waiting, next, GoalFacts.CloneSnapshot(draft) })
        {
            var result = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = 1770001000,
                NowT = 10, Goal = g, World = new ReportWorldFacts(), Stock = new ReportStockFacts(), Esc = Esc });
            using var doc = JsonDocument.Parse(result.ReportJson);
            var work = doc.RootElement.GetProperty("state").GetProperty("work");
            if (g.GoalGround == null)
            {
                Check(!work.TryGetProperty("goal_ground", out _), "no ground without a target snapshot");
                continue;
            }
            string where = g == waiting ? "tile:1,2" : "tile:3,4";
            var ground = work.GetProperty("goal_ground");
            Check(work.EnumerateObject().Take(2).Select(p => p.Name).SequenceEqual(new[] { "goal_now", "goal_ground" }) &&
                work.GetProperty("goal_now").GetProperty("where").GetString() == where && g.Plan.Current.Where == where &&
                ground.GetProperty("ground").GetString() == (g == waiting ? "GroundStoneBlock" : "GroundDirtBlock") &&
                !ground.TryGetProperty("where", out _) &&
                !AIReportGoal.BridgeJson(g, Esc, result.Exposure).Contains("goal_ground"), "same step and ground while delivery waits");
        }
    }

    private static void TopLevelAndAll17TimelineKinds()
    {
        long nowUnix = 1770001000L;
        float nowT = 200f;
        long cursor = 100L;

        // 1) my_decision (seq 101) with PartialRejects + absorbed plan_dropped + immediate order_changed + duplicate PlanCut/PolicyDrop
        var ord3 = new HostOrder { Id = 3, Text = "구리 캐 와", At = 150f, Unix = nowUnix - 50, State = "따름", NoteReport = 11, NoteWhy = "구리 먼저 진행" };
        var orders = new AIHostOrders();
        orders.Add(ord3, null);

        const string drops = "base의 note는 앞 120자만 유지했고 초과분은 잘림 / about[0] 1 뺌(글자가 아님)";
        var reply = AIPlanProtocol.Read(JsonSerializer.Serialize(new { shape_dropped = drops }));
        var decision = new DecisionFacts
        {
            Report = 11,
            Decision = "set",
            Order = "follow",
            Why = "구리 먼저 진행",
            Steps = new List<PlanStep> { new PlanStep("gather", "CopperOre", 5) },
            At = 160f,
            Unix = nowUnix - 40,
            AppliedSeq = 101L,
            PartialRejects = new List<string> { "계획을 1단계까지만 받음: 2단계 불가", AIPlanRules.RejectedStart(null, reply.ShapeDroppedRaw) },
        };

        // 2) answer_rejected (seq 102)
        var fullRejected = new RejectedAnswerFact
        {
            ReportId = 10,
            Unix = nowUnix - 39,
            TimelineSeq = 102L,
            Reason = "응답 JSON 형식 오류",
        };

        // 3) chat (old seq<=10 -> recent.chat, new seq>10 including is_me -> timeline[kind=chat])
        var chatLog = new AIChatLog();
        chatLog.Add(100f, "host", "Luminous", new List<string> { "claude" }, false, "이전 대화", unix: nowUnix - 100, timelineSeq: 50L);
        chatLog.Add(165f, "host", "Luminous", new List<string> { "claude" }, false, "구리 좀 캐 줘", unix: nowUnix - 35, timelineSeq: 103L);
        chatLog.Add(166f, "claude", "Claude", null, false, "알겠어!", unix: nowUnix - 34, timelineSeq: 104L);
        var chatFacts = chatLog.Capture(nowT, "claude", seenSeq: 1, slim: false);

        // 4) gear_alert (seq 105)
        var gearFacts = new ReportGearFacts
        {
            Inventory = new GearInventorySnapshot
            {
                Items = new List<GearItemFact>
                {
                    new GearItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, Amount = 10, Max = 100, Held = true },
                },
            },
            AlertEvents = new List<GearAlertEvent>
            {
                new GearAlertEvent
                {
                    Id = 1, Unix = nowUnix - 30, TimelineSeq = 105L, Trigger = "gear_worn",
                    Items = new List<GearAlertItemFact>
                    {
                        new GearAlertItemFact { Slot = 0, ItemId = "CopperMiningPick", Role = GearRole.Pick, AmountAtEvent = 10, MaxAtEvent = 100, HeldAtEvent = true },
                    },
                },
            },
            Maintenance = new MaintenanceStateSnapshot
            {
                Result = new MaintenanceResultFact
                {
                    Kind = MaintenanceResultKind.Outcome,
                    DetailKind = MaintenanceResultDetailKind.Text,
                    Text = "수리 완료: CopperMiningPick",
                    Unix = nowUnix - 12,
                    TimelineSeq = 114L,
                },
            },
        };

        // 5) smelt_alert (seq 106), find_alert (seq 107), smelt_overlap (seq 108)
        var findEv = FindAlertEvent.CreateSeen(10, "AncientGem", 12, -5, 1, 1, true, 0, 0, id: 1, unix: nowUnix - 25, timelineSeq: 107L);
        var worldFacts = new ReportWorldFacts
        {
            Unix = nowUnix,
            SmeltEvents = new SmeltEventFacts
            {
                Alerts = new[] { new SmeltAlertEvent { Id = 1, StationKey = "station:Furnace@3,0", Output = "CopperBar", Expected = 2, PutUnix = nowUnix - 80, AlertedAtUnix = nowUnix - 28, TimelineSeq = 106L } },
                Overlaps = new[] { new OverlapAlertEvent(1, nowUnix - 22, 1, "k1", "", nowUnix - 25, "", -1f, 90f, new OverlapFacts { Station = "station:Furnace@3,0", Output = "CopperBar", W = 90f }, timelineSeq: 108L) },
            },
            Finds = new FindEventFacts(new[] { new FindAlertBundle(new[] { findEv }) }),
            Host = new HostFacts { InWorld = true, Distance = 12, Name = "Luminous" },
            Food = new FoodFacts { Hunger = 70 },
        };

        // 6) fight (old seq 60 -> recent.fights; new seq 109 -> timeline[kind=fight])
        var vitalsFacts = new ReportVitalsFacts
        {
            Unix = nowUnix,
            NowT = nowT,
            FightsNowT = nowT,
            Hp = new HpFact { Hp = 90, MaxHp = 100, TileX = 4, TileY = 5 },
            Fights = new List<FightFact>
            {
                new FightFact { Id = 7, Unix = nowUnix - 150, TimelineSeq = 60L, At = 50f, Secs = 5f, TopEnemy = "Slime", Enemies = new Dictionary<string, int> { ["Slime"] = 1 }, Fell = new Dictionary<string, int> { ["Slime"] = 1 }, EndHp = 95, MaxHp = 100 },
                new FightFact { Id = 8, Unix = nowUnix - 20, TimelineSeq = 109L, At = 180f, Secs = 6f, TopEnemy = "Caveling", Enemies = new Dictionary<string, int> { ["Caveling"] = 1 }, Fell = new Dictionary<string, int> { ["Caveling"] = 1 }, Damage = 10, EndHp = 90, MaxHp = 100 },
            },
            Downs = new List<DownFact>
            {
                new DownFact { Id = 2, Unix = nowUnix - 300, TimelineSeq = 40L, WallText = "2026-12-14 01:00:00", HasSpot = true, X = 1, Z = 2, ReportLine = "5분 전 쓰러짐 (1,2)" },
                new DownFact { Id = 3, Unix = nowUnix - 18, TimelineSeq = 110L, WallText = "2026-12-14 01:04:42", HasSpot = true, X = 9, Z = -3, ReportLine = "18초 전 쓰러짐 (9,-3)" },
            },
        };

        // 7) failure_group (seq 111) + overflow timeless summary
        var failFacts = new ReportFailuresFacts(
            new[]
            {
                new FailureGroupFact("farm|rect|crystal", "farm", 2, "빈 칸 2칸은 Crystal", new[] { "(14,-6)", "(15,-6)" }, extraTargets: 1, goal: "farm HeartBerrySeed", firstAt: 180f, lastAt: 184f, lastSeq: 1, firstUnix: nowUnix - 20, lastUnix: nowUnix - 16, goalRev: 2, timelineSeq: 111L),
            },
            moreGroups: 2,
            moreCount: 5,
            nowT: nowT,
            nowUnix: nowUnix);

        // 8) goal_observation (seq 112), life_observation (seq 113), maintenance_result (seq 114), execution_observation (seq 115, ObsSeq=555)
        var obsFacts = new ReportObsFacts(
            ExpeditionObsFact.Empty,
            new LifeObsFact(new LifeResultFact("gather", "", true, 5, 5, 5, 5, 0, "done", LifeResultOutcome.Success), resultRun: 3, resultUnix: nowUnix - 14, resultGoalRev: 2, timelineSeq: 113L),
            new GoalObsFact(GoalCompletionFact.Domain("목표 조건 충족"), GoalBlockedFact.Empty, PlaceNoChoiceFact.Empty, completionTimelineSeq: 112L, completionUnix: nowUnix - 15),
            new ExecutionObsFact("광석 벽 도달 실패", "gather", "k", false, 2, "gather CopperOre 5", 4, nowUnix - 10, 2, 2, "gather CopperOre 5", 4, "gather", Array.Empty<ActiveObsEntry>(), DigExploreFact.Inactive, timelineSeq: 115L, obsSeq: 555L),
            CraftPrepFacts.Empty);

        // 9) step_end (seq 116, EndSeq=901) with basis prefix "근거: " and ended_counts + effects(plan_held, order_changed)
        var stepRes = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked,
            Step = "gather CopperOre 5",
            Source = "llm:claude#11",
            GoalDo = "gather",
            Detail = "주변에 구리 광석 없음",
            Basis = "근거: 반경 20칸 스캔 결과 0건",
            Where = "tile:14,-6",
            At = 192f,
            Unix = nowUnix - 8,
            InPlan = true,
            PlanAt = 1,
            PlanOf = 2,
            DoneN = 0,
            GroundCut = 2,
            HeldCut = -1,
            GoalOrders = new[] { 3 },
            Ended = new EndedGoal { Do = "gather", Item = "CopperOre", Where = "tile:14,-6" },
            TimelineSeq = 116L,
            EndSeq = 901L,
        });
        stepRes.PlanHeldApplied = true;
        stepRes.FailRefIds = new[] { 7001L };

        var endedRows = new List<AIGoalCount.EndedRow>
        {
            new AIGoalCount.EndedRow { Do = "gather", Item = "Wood", Count = 10, CountIs = "total", End = "completed", By = "llm", Got = 10, HaveThen = 10, At = 120f, Unix = nowUnix - 80, TimelineSeq = 70L, EndSeq = 801L },
            new AIGoalCount.EndedRow { Do = "gather", Item = "CopperOre", Count = 5, CountIs = "total", End = "blocked", By = "llm", Got = 0, HaveThen = 0, At = 192f, Unix = nowUnix - 8, TimelineSeq = 116L, EndSeq = 901L },
        };

        // 10) host_stop (seq 117) + general event (seq 118) + absorbed events (dropped, order_changed, plan_cut, dup ExecutionObserved ObsSeq=555, PlayerDown DownId=3)
        var evs = new List<EventRecord>
        {
            EventRecord.PlanDropped(AIPlanDropped.FromPlan, new[] { StepRefFact.Of(new PlanStep("gather", "Wood", 5)) }, -1, null, StepRefFact.None, "llm:claude#11", answerReport: 11, unix: nowUnix - 40),
            EventRecord.FromOrderChanged(ord3, "구리 먼저 진행", "llm:claude#11", unix: nowUnix - 40, goalRev: 2, causeSeq: 0, timelineSeq: 101L),
            EventRecord.PlanCut(1, answerReport: 11, unix: nowUnix - 40),
            EventRecord.CombatPlayerDown(new DownCauseFact("enemy", "Slime", "", "Slime 공격"), unix: nowUnix - 18, downId: 3, timelineSeq: 110L),
            EventRecord.ExecObserved("광석 벽 도달 실패", goalRev: 2, isGoalCondition: false, unix: nowUnix - 10, obsSeq: 555L, timelineSeq: 115L),
            EventRecord.FromOrderChanged(new HostOrder { Id = 3, State = "막힘" }, "따르던 단계 막힘", "llm:claude#11", unix: nowUnix - 8, goalRev: 2, causeSeq: 901L, timelineSeq: 116L),
            EventRecord.SessionHostStopped("/ai stop", new[] { 9 }, hadPlan: false, unix: nowUnix - 5, timelineSeq: 117L),
            new EventRecord(EventKind.StorageEvent, unix: nowUnix - 2, seq: 42, subKind: 0, obsText: "", timelineSeq: 118L),
            EventRecord.SessionJoinStarted(unix: nowUnix - 2, goalRev: 2).WithSeq(43).WithTiming(nowUnix - 2, 2, 118L),
        };
        var eventsFacts = new ReportEventsFacts(evs, latestResultEventSeq: 0, lastDecisionReport: 11, failures: failFacts);

        var goalFacts = new GoalFacts
        {
            NowT = nowT,
            Unix = nowUnix,
            Real = false,
            By = "none",
            LastDecision = decision,
            FullRejected = fullRejected,
            LastEnd = stepRes,
            DownGoal = "gather CopperOre 5",
            EndedInInterval = new[] { stepRes },
            Ended = endedRows,
            HaveNow = new Dictionary<string, int> { ["gather|Wood"] = 10, ["gather|CopperOre"] = 0 },
            Orders = orders,
        };

        var res = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "plan_step_failed",
            Slim = true,
            Unix = nowUnix,
            NowT = nowT,
            LastAnsweredTimelineSeq = cursor,
            Goal = goalFacts,
            Gear = gearFacts,
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            Vitals = vitalsFacts,
            World = worldFacts,
            Events = eventsFacts,
            Chat = chatFacts,
            Obs = obsFacts,
            Me = MeBodyFacts.Empty,
            ChatNameOf = id => id == "claude" ? "Claude" : id,
            Esc = Esc,
        });

        using (var doc = JsonDocument.Parse(res.ReportJson))
        {
            var root = doc.RootElement;
            var topKeys = root.EnumerateObject().Select(p => p.Name).ToArray();
            Check(topKeys.Length == 4 && topKeys[0] == "wake" && topKeys[1] == "timeline" && topKeys[2] == "state" && topKeys[3] == "recent",
                "FZ1-M2-1 top-level has exact 4 keys (wake, timeline, state, recent): " + string.Join(",", topKeys));

            var wake = root.GetProperty("wake");
            Check(wake.GetProperty("trigger").GetString() == "plan_step_failed" && wake.GetProperty("slim").GetBoolean(),
                "FZ1-M2-2 wake carries trigger and conditional slim:true");

            var tl = root.GetProperty("timeline").EnumerateArray().ToList();
            var kinds = tl.Select(x => x.GetProperty("kind").GetString()).ToList();
            var expectedOrder = new[]
            {
                "my_decision", "answer_rejected", "chat", "chat", "gear_alert", "smelt_alert", "find_alert",
                "smelt_overlap", "fight", "down", "failure_group", "failure_group", "goal_observation",
                "life_observation", "maintenance_result", "execution_observation", "step_end", "host_stop", "event",
            };
            Check(kinds.SequenceEqual(expectedOrder),
                "FZ1-M2-3 timeline contains all 17 kinds in strict TimelineSeq ascending order: " + string.Join(",", kinds));

            // Check failure_group real keys + timeless overflow placed right after last failure_group
            int fgIdx = kinds.IndexOf("failure_group");
            var fg = tl[fgIdx];
            var fgMore = tl[fgIdx + 1];
            Check(fg.GetProperty("skill").GetString() == "farm"
                && fg.GetProperty("count").GetInt32() == 2
                && fg.GetProperty("reason").GetString().Contains("Crystal")
                && fg.GetProperty("targets").GetArrayLength() == 2
                && fg.GetProperty("targets_more").GetInt32() == 1
                && fg.GetProperty("goal").GetString() == "farm HeartBerrySeed"
                && fg.TryGetProperty("ago_s", out _)
                && fgMore.GetProperty("kind").GetString() == "failure_group"
                && fgMore.GetProperty("more_groups").GetInt32() == 2
                && fgMore.GetProperty("more_count").GetInt32() == 5
                && !fgMore.TryGetProperty("ago_s", out _),
                "FZ1-M2-4 failure_group uses real keys + timeless overflow placed right after last failure_group");

            // Check my_decision effects (PartialRejects + plan_dropped + order_changed; PlanCut suppressed; coexists with FullRejected)
            var myDec = tl.First(x => x.GetProperty("kind").GetString() == "my_decision");
            var ansRej = tl.First(x => x.GetProperty("kind").GetString() == "answer_rejected");
            var decEffs = myDec.GetProperty("effects").EnumerateArray().Select(e => e.GetProperty("kind").GetString()).ToList();
            var partial = myDec.GetProperty("effects").EnumerateArray()
                .Where(e => e.GetProperty("kind").GetString() == "answer_partial_rejected")
                .Select(e => e.GetProperty("detail").GetString()).ToList();
            Check(partial.Count(x => x == AIPlanRules.ShapeDroppedHead + drops) == 1,
                "FZ1-M2 combined shape_dropped stays in one detail alongside a plan rejection");
            Check(decEffs.Contains("answer_partial_rejected") && decEffs.Contains("plan_dropped") && decEffs.Contains("order_changed")
                && ansRej.GetProperty("reason").GetString() == "응답 JSON 형식 오류"
                && !tl.Any(x => x.GetProperty("kind").GetString() == "event" && x.GetProperty("text").GetString().Contains("단계까지만")),
                "FZ1-M2-5 my_decision absorbs PartialRejects (coexisting with FullRejected), plan_dropped, immediate order_changed and suppresses duplicate PlanCut");

            // Check chat split (is_me in timeline without "(나)", no "new", old chat in recent.chat)
            var tlChats = tl.Where(x => x.GetProperty("kind").GetString() == "chat").ToList();
            var recChats = root.GetProperty("recent").GetProperty("chat").EnumerateArray().ToList();
            Check(tlChats.Count == 2 && recChats.Count == 1
                && tlChats[1].GetProperty("who").GetString() == "Claude"
                && tlChats[1].GetProperty("is_me").GetBoolean()
                && !tlChats[0].TryGetProperty("new", out _)
                && !tlChats[1].TryGetProperty("new", out _),
                "FZ1-M2-6 chat splits by Seq > SeenSeq including is_me, strips (나) suffix and omits new");

            // Check fight & down omit duplicate ago_s; down preserves DownGoal; execution_observation deduplicated by ObsSeq
            var tlFight = tl.First(x => x.GetProperty("kind").GetString() == "fight");
            var tlDown = tl.First(x => x.GetProperty("kind").GetString() == "down");
            var tlEvents = tl.Where(x => x.GetProperty("kind").GetString() == "event").ToList();
            Check(tlFight.GetProperty("id").GetInt64() == 8 && !tlFight.TryGetProperty("ago_s", out _)
                && tlDown.GetProperty("id").GetInt64() == 3 && !tlDown.TryGetProperty("ago_s", out _)
                && tlDown.GetProperty("goal").GetString() == "gather CopperOre 5"
                && tlEvents.Count == 1 && tlEvents[0].GetProperty("seq").GetInt64() == 43 && !tlEvents[0].TryGetProperty("event_kind", out _),
                "FZ1-M2-7 fight/down omit duplicate ago_s, down preserves DownGoal, ObsSeq deduplicates ExecutionObserved, event omits event_kind");

            // Check step_end strips "근거: " prefix, embeds ended_counts, carries plan_held+order_changed effects, and recent.ended excludes EndSeq 901
            var tlStep = tl.First(x => x.GetProperty("kind").GetString() == "step_end");
            var stepEffs = tlStep.GetProperty("effects").EnumerateArray().Select(e => e.GetProperty("kind").GetString()).ToList();
            var recEnded = root.GetProperty("recent").GetProperty("ended").EnumerateArray().ToList();
            Check(tlStep.GetProperty("basis").GetString() == "반경 20칸 스캔 결과 0건"
                && tlStep.GetProperty("ended_counts").GetProperty("item").GetString() == "CopperOre"
                && stepEffs.Contains("plan_held") && stepEffs.Contains("order_changed")
                && recEnded.Count == 1 && recEnded[0].GetProperty("item").GetString() == "Wood",
                "FZ1-M2-8 step_end strips 근거: prefix, embeds ended_counts, carries plan_held/order_changed, and recent.ended excludes timeline EndSeq");

            // Check zero forbidden flat-key/pointer strings in visible report text
            string raw = res.ReportJson;
            Check(!raw.Contains("까닭은 last_decision") && !raw.Contains("까닭은 why_ended")
                && !raw.Contains("까닭은 지시 #") && !raw.Contains("last_answer_rejected")
                && !raw.Contains("\"plan_max\"") && !raw.Contains("(나)"),
                "FZ1-M2-9 visible 4-zone JSON contains 0 flat-key/pointer phrases");
        }
    }

    private static void HostStopIndependentGoalAndOrphanFallback()
    {
        long nowUnix = 1770002000L;
        // Case A: independent goal cancelled with CauseSeq matching host_stop -> absorbed into host_stop.effects
        var cancelledWithCause = AIStepResult.Cleared("cancelled", EndBy.Host, "/ai stop", "gather Wood 10", "llm:claude#5", 100f, nowUnix - 3, new[] { 2 }, endSeq: 301L, timelineSeq: 201L, causeSeq: 200L);
        var hostStopEv = EventRecord.SessionHostStopped("/ai stop", new[] { 2 }, hadPlan: true, unix: nowUnix - 3, timelineSeq: 200L);
        var orderCloseEv = EventRecord.FromOrderChanged(new HostOrder { Id = 2, State = "멈춤" }, "/ai stop", "llm:claude#5", unix: nowUnix - 3, causeSeq: 200L, timelineSeq: 200L);

        // Case B: orphan cancelled StepResult (no matching host_stop) -> standalone step_end(cancelled)
        var orphanCancelled = AIStepResult.Cleared("cancelled", EndBy.Host, "/ai stop", "explore", "llm:claude#4", 90f, nowUnix - 10, null, endSeq: 300L, timelineSeq: 190L, causeSeq: 189L);

        var res = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix,
            NowT = 103f,
            LastAnsweredTimelineSeq = 150L,
            Goal = new GoalFacts
            {
                NowT = 103f, Unix = nowUnix, Real = false, By = "none",
                EndedInInterval = new[] { orphanCancelled, cancelledWithCause },
                LastEnd = cancelledWithCause,
            },
            Events = new ReportEventsFacts(new[] { hostStopEv, orderCloseEv }, 0, 0),
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            World = new ReportWorldFacts { Unix = nowUnix },
            Esc = Esc,
        });

        using (var doc = JsonDocument.Parse(res.ReportJson))
        {
            var tl = doc.RootElement.GetProperty("timeline").EnumerateArray().ToList();
            var hostStops = tl.Where(x => x.GetProperty("kind").GetString() == "host_stop").ToList();
            var stepEnds = tl.Where(x => x.GetProperty("kind").GetString() == "step_end").ToList();
            var hsEffs = hostStops[0].GetProperty("effects").EnumerateArray().Select(e => e.GetProperty("kind").GetString()).ToList();
            Check(hostStops.Count == 1
                && hsEffs.Contains("goal_cancelled") && hsEffs.Contains("plan_dropped") && hsEffs.Contains("order_changed")
                && stepEnds.Count == 1
                && stepEnds[0].GetProperty("step").GetString() == "explore"
                && stepEnds[0].GetProperty("outcome").GetString() == "cancelled",
                "FZ1-M2-10 host_stop absorbs CauseSeq-matched independent goal cancellation while orphan cancelled falls back to step_end(cancelled)");
        }
    }

    private static void DownMergeDownGoalAndZeroIdFallback()
    {
        long nowUnix = 1770003000L;
        var downZeroEv = EventRecord.CombatPlayerDown(new DownCauseFact("enemy", "Larva", "", "Larva 공격"), unix: nowUnix - 5, downId: 0, timelineSeq: 301L).WithSeq(77);
        var standaloneDown = new DownFact { Id = 12, Unix = nowUnix - 2, TimelineSeq = 302L, ReportLine = "2초 전 쓰러짐 (5,6)" };

        var res = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "back_up",
            Unix = nowUnix,
            NowT = 50f,
            LastAnsweredTimelineSeq = 250L,
            Goal = new GoalFacts { NowT = 50f, Unix = nowUnix, Real = false, By = "none", DownGoal = "gather TinOre 3" },
            Vitals = new ReportVitalsFacts { Unix = nowUnix, Downs = new List<DownFact> { standaloneDown } },
            Events = new ReportEventsFacts(new[] { downZeroEv }, 0, 0),
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            World = new ReportWorldFacts { Unix = nowUnix },
            Esc = Esc,
        });

        using (var doc = JsonDocument.Parse(res.ReportJson))
        {
            var tl = doc.RootElement.GetProperty("timeline").EnumerateArray().ToList();
            var evs = tl.Where(x => x.GetProperty("kind").GetString() == "event").ToList();
            var downs = tl.Where(x => x.GetProperty("kind").GetString() == "down").ToList();
            Check(evs.Count == 1 && evs[0].GetProperty("seq").GetInt64() == 77
                && downs.Count == 1 && downs[0].GetProperty("id").GetInt64() == 12
                && downs[0].GetProperty("goal").GetString() == "gather TinOre 3",
                "FZ1-M2-11 DownId==0 CombatPlayerDown falls back to event while standalone DownEntry emits down with DownGoal");
        }
    }

    private static void ReplacementSuppressionAndCountChanged()
    {
        long nowUnix = 1770004000L;
        var dec = new DecisionFacts { Report = 20, Decision = "set", Why = "계속 진행", At = 100f, Unix = nowUnix - 5, AppliedSeq = 401L };

        // Suppressed: SameAgain && By==Replace && Answer==20 && !CountChanged
        var suppressed = AIStepResult.Cleared("replaced", EndBy.Replace, "replaced", "gather Wood 5", "llm:claude#19", 100f, nowUnix - 5, null, endSeq: 501L, timelineSeq: 402L, countChanged: false);
        suppressed.SameAgain = true;
        suppressed.Answer = 20;

        // Allowed: SameAgain && By==Replace && Answer==20 && CountChanged==true
        var allowed = AIStepResult.Cleared("replaced", EndBy.Replace, "replaced", "gather CopperOre 10", "llm:claude#19", 100f, nowUnix - 4, null, endSeq: 502L, timelineSeq: 403L, countChanged: true);
        allowed.SameAgain = true;
        allowed.Answer = 20;

        var ended = new List<AIGoalCount.EndedRow>
        {
            new AIGoalCount.EndedRow { Do = "gather", Item = "Wood", Count = 5, CountIs = "total", End = "replaced", By = "llm", At = 100f, Unix = nowUnix - 5, TimelineSeq = 390L, EndSeq = 501L },
            new AIGoalCount.EndedRow { Do = "gather", Item = "CopperOre", Count = 10, CountIs = "total", End = "replaced", By = "llm", At = 101f, Unix = nowUnix - 4, TimelineSeq = 403L, EndSeq = 502L },
        };
        var expFacts = new ExpReportFacts
        {
            PlayNow = 3600,
            UnixNow = nowUnix,
            GoalRuns = 3,
            Recent = new List<ExpRun>
            {
                new ExpRun { run = "r-sup", key = "gather:Wood", kind = "gather", item = "Wood", count = 5, outcome = "replaced", play1 = 3595, t1 = nowUnix - 5, TimelineSeq = 390L, EndSeq = 501L },
                new ExpRun { run = "r-chg", key = "gather:CopperOre", kind = "gather", item = "CopperOre", count = 10, outcome = "replaced", play1 = 3596, t1 = nowUnix - 4, TimelineSeq = 403L, EndSeq = 502L },
                new ExpRun { run = "r-old", key = "gather:TinOre", kind = "gather", item = "TinOre", count = 3, outcome = "completed", play1 = 3500, t1 = nowUnix - 100, TimelineSeq = 300L, EndSeq = 499L },
            },
        };

        var res = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix,
            NowT = 105f,
            LastAnsweredTimelineSeq = 400L,
            Goal = new GoalFacts
            {
                NowT = 105f, Unix = nowUnix, Real = true, Do = "gather", Item = "Wood", Text = "gather Wood 5", By = "llm", Source = "llm:claude#20",
                LastDecision = dec,
                EndedInInterval = new[] { suppressed, allowed },
                Ended = ended,
            },
            World = new ReportWorldFacts { Unix = nowUnix, Experience = expFacts },
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            Esc = Esc,
        });

        // 2nd render after acceptance: cursor moved past 403 and SuppressedEndSeqs persisted on planner state.
        var res2 = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix + 25,
            NowT = 130f,
            LastAnsweredTimelineSeq = 410L,
            Goal = new GoalFacts
            {
                NowT = 130f, Unix = nowUnix + 25, Real = true, Do = "gather", Item = "Wood", Text = "gather Wood 5", By = "llm", Source = "llm:claude#20",
                Ended = ended,
                SuppressedEndSeqs = new List<long>(res.Exposure.SuppressedEndSeqs),
            },
            World = new ReportWorldFacts { Unix = nowUnix + 25, Experience = expFacts },
            Stock = new ReportStockFacts { AsOfUnix = nowUnix + 25 },
            Esc = Esc,
        });

        using (var doc = JsonDocument.Parse(res.ReportJson))
        using (var doc2 = JsonDocument.Parse(res2.ReportJson))
        {
            var tl = doc.RootElement.GetProperty("timeline").EnumerateArray().ToList();
            var steps = tl.Where(x => x.GetProperty("kind").GetString() == "step_end").ToList();
            var recent = doc.RootElement.GetProperty("recent");
            var expRec = recent.GetProperty("experience").GetProperty("recent").EnumerateArray().ToList();

            var recent2 = doc2.RootElement.GetProperty("recent");
            var ended2 = recent2.GetProperty("ended").EnumerateArray().Select(x => x.GetProperty("item").GetString()).ToList();
            var expRec2 = recent2.GetProperty("experience").GetProperty("recent").EnumerateArray().Select(x => x.GetString()).ToList();

            Check(steps.Count == 1 && steps[0].GetProperty("step").GetString() == "gather CopperOre 10"
                && !recent.TryGetProperty("ended", out _)
                && expRec.Count == 1 && expRec[0].GetString().Contains("TinOre")
                && res.Exposure.SuppressedEndSeqs.Contains(501L)
                && ended2.Count == 1 && ended2[0] == "CopperOre"
                && expRec2.Count == 2 && expRec2.Any(s => s.Contains("CopperOre")) && expRec2.Any(s => s.Contains("TinOre")) && !expRec2.Any(s => s.Contains("Wood")),
                "FZ1-M2-12 replacement suppression drops step_end/EndedRow/ExpRun across subsequent renders while CountChanged==true remains visible");
        }
    }

    private static void WorkObservationsPlanStoppedAndHostOrders()
    {
        long nowUnix = 1770005000L;
        var plan = new AIPlanQueue();
        plan.Set("llm:claude#30", new List<PlanStep> { new PlanStep("craft", "CopperPick", 1), new PlanStep("home", "", 0) });
        var heldRes = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked,
            Step = "craft CopperPick 1",
            Source = "llm:claude#30",
            GoalDo = "craft",
            Detail = "CopperBar 2개 부족",
            At = 100f,
            Unix = nowUnix - 10,
            InPlan = true,
            PlanAt = 1,
            PlanOf = 2,
            DoneN = -1,
            GroundCut = -1,
            HeldCut = -1,
            Ended = new EndedGoal { Do = "craft", Item = "CopperPick", Where = "station:CopperWorkbench@2,0" },
            TimelineSeq = 601L,
            EndSeq = 701L,
        });
        heldRes.FailRefIds = new[] { 9001L };
        plan.Hold(heldRes, 100f);

        var dropped = new PlanDroppedNote();
        dropped.Set(AIPlanDropped.FromPlan, 30, new List<PlanStep> { new PlanStep("gather", "Wood", 5) }, null, null, "llm:claude#30");

        var orders = new AIHostOrders();
        var o1 = new HostOrder { Id = 1, Text = "나무 캐 줘", At = 50f, Unix = nowUnix - 60, State = "미룸", NoteReport = 25, NoteWhy = "재료 부족으로 미룸" };
        var o2 = new HostOrder { Id = 2, Text = "집 정리해 줘", At = 80f, Unix = nowUnix - 30, State = "끝남", Note = "정리 완료" };
        orders.Add(o1, null);
        orders.Add(o2, null);

        var obs = new ReportObsFacts(
            new ExpeditionObsFact("(10,5)", nowUnix, new[] { new ExpeditionNearEntry("CopperOre", "ore", 12, 5, 2.0, true, false) }, Array.Empty<ExpeditionLimitFact>()),
            LifeObsFact.Empty,
            new GoalObsFact(GoalCompletionFact.Empty, GoalBlockedFact.Empty, new PlaceNoChoiceFact(false, PlaceNoChoiceKind.NoSpot, "빈 칸 없음")),
            new ExecutionObsFact("", "explore", "", false, 1, "", 0, 0, 1, 1, "explore", 1, "explore", new[] { new ActiveObsEntry("k1", "벽 파는 중") }, new DigExploreFact(true, 12, 8)),
            CraftPrepFacts.Empty);

        var gear = new ReportGearFacts
        {
            Maintenance = new MaintenanceStateSnapshot
            {
                Pending = new MaintenanceSlotFact { Mode = "repair", Where = "station:SalvageAndRepairStation@1,1", SourceSlot = 0, PutConfirmed = true, Observation = "수리 대기 중" },
            },
        };

        var expFacts = new ExpReportFacts
        {
            PlayNow = 7200,
            UnixNow = nowUnix,
            Open = new ExpRun { key = "craft:CopperPick", count = 1, source = "llm", play0 = 7100 },
        };

        // Interval 1: held cause step_end IS in timeline (cursor = 600 < 601) -> plan.stopped.why == "붙잡힘"
        var r1 = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "plan_step_failed",
            Unix = nowUnix,
            NowT = 110f,
            LastAnsweredTimelineSeq = 600L,
            Goal = new GoalFacts
            {
                NowT = 110f, Unix = nowUnix, Real = true, Do = "craft", Item = "CopperPick", Text = "craft CopperPick 1", By = "llm", Source = "llm:claude#30",
                Plan = plan, Dropped = dropped, Orders = orders, LastEnd = heldRes, HeldIsLastEnd = true, EndedInInterval = new[] { heldRes },
            },
            Gear = gear,
            Obs = obs,
            World = new ReportWorldFacts { Unix = nowUnix, Experience = expFacts, Host = new HostFacts { InWorld = false, Distance = 999 } },
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            Esc = Esc,
        });

        // Interval 2: held cause step_end is NOT in timeline (cursor = 650 >= 601) -> plan.stopped.why carries full reason once
        var r2 = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix + 20,
            NowT = 130f,
            LastAnsweredTimelineSeq = 650L,
            Goal = new GoalFacts
            {
                NowT = 130f, Unix = nowUnix + 20, Real = false, By = "none",
                Plan = plan, Dropped = dropped, Orders = orders, LastEnd = heldRes, HeldIsLastEnd = true,
            },
            Gear = gear,
            Obs = obs,
            World = new ReportWorldFacts { Unix = nowUnix + 20, Host = new HostFacts { InWorld = false, Distance = 999 } },
            Stock = new ReportStockFacts { AsOfUnix = nowUnix + 20 },
            Esc = Esc,
        });

        using (var d1 = JsonDocument.Parse(r1.ReportJson))
        using (var d2 = JsonDocument.Parse(r2.ReportJson))
        {
            var w1 = d1.RootElement.GetProperty("state").GetProperty("work");
            var w2 = d2.RootElement.GetProperty("state").GetProperty("work");
            var world1 = d1.RootElement.GetProperty("state").GetProperty("world");

            Check(w1.GetProperty("expedition").GetProperty("at").GetString() == "(10,5)"
                && w1.GetProperty("maintenance").GetString().Contains("진행 중 정비")
                && w1.GetProperty("execution").GetString().Contains("벽 파는 중")
                && w1.GetProperty("goal_status").GetString().Contains("빈 칸 없음")
                && w1.GetProperty("goal_now").GetProperty("running").GetString().Contains("craft:CopperPick"),
                "FZ1-M2-13 state.work carries expedition, maintenance, execution, goal_status and goal_now.running");

            Check(w1.GetProperty("plan").GetProperty("dropped").GetProperty("steps").GetArrayLength() == 1
                && w1.GetProperty("plan").GetProperty("stopped").GetProperty("why").GetString() == "붙잡힘"
                && !r1.Exposure.HeldStoppedWhyInFull
                && w2.GetProperty("plan").GetProperty("stopped").GetProperty("why").GetString().Contains("CopperBar 2개 부족")
                && !w2.GetProperty("plan").GetProperty("stopped").GetProperty("why").GetString().Contains("why_ended")
                && r2.Exposure.HeldStoppedWhyInFull
                && r2.Exposure.ShownFailRefs.Contains(9001L),
                "FZ1-M2-14 plan.dropped stays while owner lives; stopped.why is short when cause in timeline and full next interval with ShownFailRefs");

            var ho2 = w2.GetProperty("host_orders").EnumerateArray().ToList();
            Check(ho2.Count == 2
                && ho2[0].GetProperty("id").GetInt32() == 1 && ho2[0].GetProperty("active").GetBoolean()
                && ho2[0].GetProperty("answer_report").GetInt32() == 25
                && ho2[0].GetProperty("note").GetString() == "재료 부족으로 미룸"
                && ho2[1].GetProperty("id").GetInt32() == 2 && ho2[1].GetProperty("closed").GetBoolean()
                && world1.GetProperty("host").GetProperty("in_world").GetBoolean() == false
                && !world1.GetProperty("host").TryGetProperty("distance", out _),
                "FZ1-M2-15 host_orders merges open + previous closed latest with 1-time note; host.in_world==false omits distance");
        }
    }

    private static void ReinforceOptionsBesideMaintainOptions()
    {
        string Body(List<ReinforcePieceFact> pieces)
        {
            var gear = new ReportGearFacts { ReinforceOptions = pieces };
            gear.MaintainOptions.ShowFull = true;
            gear.MaintainOptions.Cases.Add(new GearCaseFact { ItemId = "CopperMiningPick", PlaceKind = "hand", Slot = 0, Amount = 0, Max = 90, RepairScrap = 3 });
            var r = AIReportFourZone.Render(new FourZoneInput
            {
                Trigger = "periodic", Unix = 1000, NowT = 10f,
                Goal = new GoalFacts { NowT = 10f, Unix = 1000, By = "none" },
                Gear = gear, World = new ReportWorldFacts { Unix = 1000 }, Stock = new ReportStockFacts { AsOfUnix = 1000 }, Esc = Esc,
            });
            using var doc = JsonDocument.Parse(r.ReportJson);
            return string.Join(",", doc.RootElement.GetProperty("state").GetProperty("body").EnumerateObject().Select(p => p.Name));
        }
        string with = Body(new List<ReinforcePieceFact> { new ReinforcePieceFact { ItemId = "IronAxe", Slot = 6, Amount = 350, Max = 350 } });
        Check(with.Contains("maintain_options,reinforce_options") && !Body(new List<ReinforcePieceFact>()).Contains("reinforce_options") && !Body(null).Contains("reinforce_options"),
            "FZ1-RF state.body.reinforce_options comes after maintain_options, and only with a piece to reinforce: " + with);
    }

    private static void SideFactsV6V2V5StockV2AndDualWiring()
    {
        long nowUnix = 1770006000L;

        // 1) goal_facts v6 (last.{where,outcome,in_timeline}, shown_fail_refs, no ptr_pre/ptr_post)
        var lastEnd = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked,
            Step = "farm HeartBerrySeed rect:14,-6,15,-6 mode=plant",
            Source = "llm:claude#40",
            GoalDo = "farm",
            Detail = "Crystal 땅",
            At = 100f,
            Unix = nowUnix - 4,
            DoneN = -1,
            GroundCut = -1,
            HeldCut = -1,
            Ended = new EndedGoal { Do = "farm", Item = "HeartBerrySeed", Mode = "plant", Where = "rect:14,-6,15,-6" },
            TimelineSeq = 801L,
            EndSeq = 951L,
        });
        lastEnd.FailRefIds = new[] { 4401L, 4402L };
        var gf = new GoalFacts { NowT = 104f, Unix = nowUnix, Real = false, LastEnd = lastEnd, EndedInInterval = new[] { lastEnd } };

        var chatLog = new AIChatLog();
        chatLog.Add(90f, "host", "Luminous", new List<string> { "claude" }, false, "안녕", unix: nowUnix - 14, timelineSeq: 700L);
        var cf = chatLog.Capture(104f, "claude", seenSeq: 0, slim: false);
        var ef = new ReportEventsFacts(new[] { EventRecord.PlanAllDone(2, "llm:claude#39", unix: nowUnix - 10) }, 0, 39);

        var exp = new ExpReportFacts
        {
            PlayNow = 1800,
            UnixNow = nowUnix,
            GoalRuns = 2,
            Recent = new List<ExpRun>
            {
                new ExpRun { run = "r-new", key = "farm:HeartBerrySeed", kind = "farm", item = "HeartBerrySeed", count = 2, outcome = "blocked", play1 = 1796, t1 = nowUnix - 4, TimelineSeq = 801L, EndSeq = 951L },
                new ExpRun { run = "r-prev", key = "gather:Wood", kind = "gather", item = "Wood", count = 8, outcome = "completed", play1 = 1700, t1 = nowUnix - 100, TimelineSeq = 500L, EndSeq = 850L },
            },
        };
        var wf = new ReportWorldFacts { Unix = nowUnix, Experience = exp };

        var rendered = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "goal_stalled",
            Unix = nowUnix,
            NowT = 104f,
            LastAnsweredTimelineSeq = 750L,
            Goal = gf,
            Events = ef,
            Chat = cf,
            World = wf,
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            Esc = Esc,
        });

        string goalV6 = AIReportGoal.BridgeJson(gf, Esc, rendered.Exposure);
        string eventsV2 = AIReportEvents.BridgeJson(ef, cf, Esc);
        string worldV5 = AIReportWorld.BridgeJson(wf, Esc, rendered.Exposure.FilteredExpRecentFacts);

        using (var dG6 = JsonDocument.Parse(goalV6))
        using (var dE2 = JsonDocument.Parse(eventsV2))
        using (var dW5 = JsonDocument.Parse(worldV5))
        {
            var g6 = dG6.RootElement;
            var g6Last = g6.GetProperty("last");
            var shownRefs = g6.GetProperty("shown_fail_refs").EnumerateArray().Select(x => x.GetProperty("id").GetInt64()).ToArray();
            Check(g6.GetProperty("v").GetInt32() == 6
                && g6Last.GetProperty("where").GetString() == "rect:14,-6,15,-6"
                && g6Last.GetProperty("outcome").GetString() == "blocked"
                && g6Last.GetProperty("in_timeline").GetBoolean()
                && !g6Last.TryGetProperty("ptr_pre", out _) && !g6Last.TryGetProperty("ptr_post", out _)
                && shownRefs.SequenceEqual(new[] { 4401L, 4402L }),
                "FZ1-M2-16 goal_facts v6 carries last.{where,outcome,in_timeline} and shown_fail_refs without ptr_pre/ptr_post");

            var e2 = dE2.RootElement;
            Check(e2.GetProperty("v").GetInt32() == 2
                && !e2.TryGetProperty("events", out _)
                && e2.GetProperty("chat").GetArrayLength() == 1
                && e2.GetProperty("chat")[0].GetProperty("id").GetInt32() == 1,
                "FZ1-M2-17 events_facts v2 is chat-only with id");

            var w5Rec = dW5.RootElement.GetProperty("experience").GetProperty("recent").EnumerateArray().ToList();
            Check(dW5.RootElement.GetProperty("v").GetInt32() == 5
                && w5Rec.Count == 1 && w5Rec[0].GetProperty("i").GetInt32() == 0 && w5Rec[0].GetProperty("item").GetString() == "Wood",
                "FZ1-M2-18 world_facts v5 indexes filtered recent.experience.recent 1:1");
        }

        // 2) stock v2: trigger real RenderTeam exception through AIReportFourZone.Render and check BridgeJson parity + 1-arg stock_old
        var cTeam = new StockChestRow
        {
            Key = "chest:InventoryChest@2,0", Id = "InventoryChest", X = 2, Y = 0, BaseId = "base",
            Opened = true, OpenedUnix = nowUnix - 5, Free = 10, Slots = 18, Dist = 2f, ShownInTeam = true,
            Way = new ChestWay(true, nowUnix - 3, false, 0, 0, "벽"),
        };
        var cOut = new StockChestRow
        {
            Key = "chest:CopperChest@20,5", Id = "CopperChest", X = 20, Y = 5, BaseId = "",
            Opened = true, OpenedUnix = nowUnix - 10, Free = 5, Slots = 12, Dist = 20f, InView = true, ShownInTeam = false,
            Way = new ChestWay(true, nowUnix - 2, false, 0, 0, "물"),
            Items = new Dictionary<string, int> { ["TinOre"] = 7 },
        };
        var baseRows = new[]
        {
            new TeamBaseRow
            {
                Kind = "chest",
                Chest = true,
                Table = true,
                NoWay = true,
                NowUnix = nowUnix,
                WayChest = new StockChest { X = 2, Y = 0, Way = cTeam.Way },
                Items = new List<TeamBaseItem> { new TeamBaseItem { Key = cTeam.Key, X = 2, Y = 0, Mine = true, Tag = "상자" } },
            },
        };
        var stockOk = new ReportStockFacts
        {
            AsOfUnix = nowUnix,
            Chests = new List<StockChestRow> { cTeam, cOut },
            OutsideLines = new List<StockOutsideLine> { new StockOutsideLine { X = 20, Y = 5, Line = 0, Items = new Dictionary<string, int> { ["TinOre"] = 7 } } },
            Team = new TeamFacts(keptBaseRows: baseRows),
        };
        var stockBrokenTeam = new ReportStockFacts
        {
            AsOfUnix = nowUnix,
            Chests = new List<StockChestRow> { cTeam, cOut },
            OutsideLines = new List<StockOutsideLine> { new StockOutsideLine { X = 20, Y = 5, Line = 0, Items = new Dictionary<string, int> { ["TinOre"] = 7 } } },
            Team = new TeamFacts(members: new BoardMember[] { null }, keptBaseRows: baseRows),
        };

        var renderTeamOk = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = nowUnix, NowT = 104f, Stock = stockOk, World = wf, Goal = gf, Esc = Esc });
        var renderTeamFail = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = nowUnix, NowT = 104f, Stock = stockBrokenTeam, World = wf, Goal = gf, Esc = Esc });
        string stockTeamOk = AIReportStock.BridgeJson(stockOk, !renderTeamOk.Team.Succeeded);
        string stockTeamFail = AIReportStock.BridgeJson(stockBrokenTeam, !renderTeamFail.Team.Succeeded);
        string stockOldLegacy = AIReportStock.BridgeJson(stockBrokenTeam);

        using (var dRenderOk = JsonDocument.Parse(renderTeamOk.ReportJson))
        using (var dRenderFail = JsonDocument.Parse(renderTeamFail.ReportJson))
        using (var dOk = JsonDocument.Parse(stockTeamOk))
        using (var dFail = JsonDocument.Parse(stockTeamFail))
        using (var dOld = JsonDocument.Parse(stockOldLegacy))
        {
            int renderedChestsOk = dRenderOk.RootElement.GetProperty("state").GetProperty("world").GetProperty("chests").GetArrayLength();
            int renderedChestsFail = dRenderFail.RootElement.GetProperty("state").GetProperty("world").GetProperty("chests").GetArrayLength();
            var olOk = dOk.RootElement.GetProperty("outside_lines");
            var nwOk = dOk.RootElement.GetProperty("noway_shown");
            var olFail = dFail.RootElement.GetProperty("outside_lines");
            var nwFail = dFail.RootElement.GetProperty("noway_shown");
            var olOld = dOld.RootElement.GetProperty("outside_lines");
            Check(renderTeamOk.Team.Succeeded && renderTeamOk.TeamError == null && renderedChestsOk == 1
                && !renderTeamFail.Team.Succeeded && renderTeamFail.TeamError != null && renderedChestsFail == 2
                && olOk.GetArrayLength() == 1 && olOk[0].GetProperty("line").GetInt32() == 0
                && nwOk.GetProperty("base").GetArrayLength() == 1 && nwOk.GetProperty("chests").GetArrayLength() == 1 && nwOk.GetProperty("chests")[0][2].GetInt32() == 0
                && olFail.GetArrayLength() == 1 && olFail[0].GetProperty("line").GetInt32() == 1
                && nwFail.GetProperty("base").GetArrayLength() == 0 && nwFail.GetProperty("chests").GetArrayLength() == 2
                && nwFail.GetProperty("chests")[0][2].GetInt32() == 0 && nwFail.GetProperty("chests")[1][2].GetInt32() == 1
                && olOld.GetArrayLength() == 1 && olOld[0].GetProperty("line").GetInt32() == 0,
                "FZ1-M2-19 real RenderTeam exception triggers fallback chests[] and stock v2 synchronization while 1-arg stock_old keeps legacy baseline");
        }

        // 3) Pure 4-zone payload serialization + removal of legacy dual/flat/old bridge paths
        string gearJson = AIReportGear.BridgeJson(new ReportGearFacts(), Esc);
        string vitalsJson = AIReportVitals.BridgeJson(new ReportVitalsFacts { Unix = nowUnix }, Esc);
        string obsJson = AIReportObs.BridgeJson(ReportObsFacts.Empty, Esc);
        string payload = "{"
            + "\"report\":" + rendered.ReportJson
            + ",\"report_unix\":" + nowUnix
            + ",\"stock\":" + stockTeamOk
            + ",\"goal_facts\":" + goalV6
            + ",\"events_facts\":" + eventsV2
            + ",\"gear_facts\":" + gearJson
            + ",\"vitals_facts\":" + vitalsJson
            + ",\"world_facts\":" + worldV5
            + ",\"obs_facts\":" + obsJson
            + "}";
        bool payloadJsonOk;
        using (var dPay = JsonDocument.Parse(payload))
        {
            var dr = dPay.RootElement;
            payloadJsonOk = dr.GetProperty("report_unix").GetInt64() == nowUnix
                && dr.GetProperty("goal_facts").GetProperty("v").GetInt32() == 6
                && dr.GetProperty("events_facts").GetProperty("v").GetInt32() == 2
                && dr.GetProperty("world_facts").GetProperty("v").GetInt32() == 5
                && dr.GetProperty("stock").GetProperty("v").GetInt32() == 2;
        }

        string fourZoneSrc = Src(Path.Combine("Core", "AIReportFourZone.cs"));
        string deliverySrc = Src("AIPlanner.Delivery.cs");
        string reportSrc = Src("AIPlanReport.cs");
        string decisionsSrc = Src("AIDecisions.cs");
        string goalSrc = Src(Path.Combine("Core", "AIReportGoal.cs"));
        string eventsSrc = Src(Path.Combine("Core", "AIReportEvents.cs"));
        string worldSrc = Src(Path.Combine("Core", "AIReportWorld.cs"));
        Check(payloadJsonOk
            && !fourZoneSrc.Contains("ReportFacts") && !fourZoneSrc.Contains("UnityEngine") && !fourZoneSrc.Contains("Unity.Entities")
            && !decisionsSrc.Contains("Dual" + "4Zone") && !decisionsSrc.Contains("dual-" + "4zone")
            && !reportSrc.Contains("RenderLegacy" + "Flat") && !reportSrc.Contains("Populate" + "Dual") && !reportSrc.Contains("Dual" + "4Zone")
            && !deliverySrc.Contains("dual" + "Tail") && !deliverySrc.Contains("report_" + "old")
            && !goalSrc.Contains("BridgeJson" + "V5") && !eventsSrc.Contains("BridgeJson" + "V1") && !worldSrc.Contains("BridgeJson" + "V4"),
            "FZ1-M2-20 pure 4-zone payload parses cleanly, legacy dual/flat/v5/v1/v4 paths are removed, and Core/AIReportFourZone stays pure Core");
    }

    private static void StepEndFinalizedMergeFalsePlanHeldK3AndAcceptedBy()
    {
        long nowUnix = 1770007000L;

        // 1) Finalized HoldNow copy wins over pre-HoldNow copy for same EndSeq; independent & CodeHandled never emit false plan_held.
        var preHold = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked,
            Step = "gather CopperOre 5",
            Source = "llm:claude#50",
            GoalDo = "gather",
            Detail = "광석 없음",
            At = 100f,
            Unix = nowUnix - 10,
            InPlan = true,
            PlanAt = 1,
            PlanOf = 2,
            TimelineSeq = 1001L,
            EndSeq = 2001L,
        });
        var postHold = StepResult.CopyOf(preHold);
        postHold.Nth = 2;
        postHold.Change = "땅이 지난 막힘 때와 같음";
        postHold.PlanHeldApplied = true;
        postHold.HeldTimelineSeq = 1002L;
        postHold.HeldUnix = nowUnix - 9;

        var indepBlocked = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked,
            Step = "gather Wood 5",
            Source = "llm:claude#50",
            GoalDo = "gather",
            Detail = "나무 없음",
            At = 102f,
            Unix = nowUnix - 8,
            InPlan = false,
            TimelineSeq = 1003L,
            EndSeq = 2002L,
        });
        indepBlocked.Holds = true;
        indepBlocked.PlanHeldApplied = false;

        var codeHandled = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked,
            Step = "craft CopperPick 1",
            Source = "llm:claude#50",
            GoalDo = "craft",
            Detail = "다른 상자 시도",
            At = 104f,
            Unix = nowUnix - 6,
            InPlan = true,
            PlanAt = 2,
            PlanOf = 2,
            TimelineSeq = 1004L,
            EndSeq = 2003L,
        });
        codeHandled.Handling = StepHandling.RetriedOtherChest;
        codeHandled.Holds = true;
        codeHandled.PlanHeldApplied = false;

        var r1 = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "plan_step_failed",
            Unix = nowUnix,
            NowT = 110f,
            LastAnsweredTimelineSeq = 1000L,
            Goal = new GoalFacts
            {
                NowT = 110f, Unix = nowUnix, Real = false, By = "none",
                EndedInInterval = new[] { preHold, indepBlocked, codeHandled },
                LastEnd = postHold,
            },
            Events = new ReportEventsFacts(new[] { EventRecord.FromStepResult(postHold) }, 0, 50),
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            World = new ReportWorldFacts { Unix = nowUnix },
            Esc = Esc,
        });

        using (var d1 = JsonDocument.Parse(r1.ReportJson))
        {
            var steps = d1.RootElement.GetProperty("timeline").EnumerateArray().Where(x => x.GetProperty("kind").GetString() == "step_end").ToList();
            var sPlan = steps.First(x => x.GetProperty("step").GetString() == "gather CopperOre 5");
            var sIndep = steps.First(x => x.GetProperty("step").GetString() == "gather Wood 5");
            var sCode = steps.First(x => x.GetProperty("step").GetString() == "craft CopperPick 1");
            bool planHeldOnPlan = sPlan.GetProperty("effects").EnumerateArray().Any(e => e.GetProperty("kind").GetString() == "plan_held" && e.GetProperty("detail").GetString().Contains("2번째 막힘"));
            bool indepNoHeld = !sIndep.TryGetProperty("effects", out _) || !sIndep.GetProperty("effects").EnumerateArray().Any(e => e.GetProperty("kind").GetString() == "plan_held");
            bool codeNoHeld = !sCode.TryGetProperty("effects", out _) || !sCode.GetProperty("effects").EnumerateArray().Any(e => e.GetProperty("kind").GetString() == "plan_held");
            Check(steps.Count == 3
                && sPlan.GetProperty("change").GetString() == "땅이 지난 막힘 때와 같음"
                && planHeldOnPlan && indepNoHeld && codeNoHeld,
                "FZ1-M2-21 finalized HoldNow copy wins over pre-HoldNow copy while independent and CodeHandled never emit false plan_held");
        }

        // 2) Already-exposed K3 delayed / orphan StepResult (TimelineSeq <= cursor) emits standalone plan_held event without re-emitting step_end.
        var plan = new AIPlanQueue();
        plan.Set("llm:claude#50", new List<PlanStep> { new PlanStep("gather", "CopperOre", 5), new PlanStep("home", "", 0) });
        postHold.FailRefIds = new[] { 8801L };
        plan.Hold(postHold, 101f);

        var r2K3 = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "plan_step_failed",
            Unix = nowUnix + 15,
            NowT = 125f,
            LastAnsweredTimelineSeq = 1005L,
            Goal = new GoalFacts
            {
                NowT = 125f, Unix = nowUnix + 15, Real = false, By = "none",
                Plan = plan, LastEnd = postHold, HeldIsLastEnd = true,
            },
            Events = new ReportEventsFacts(new[]
            {
                EventRecord.FromStepResult(postHold).WithTiming(nowUnix + 12, 2, 1008L),
            }, 0, 50),
            Stock = new ReportStockFacts { AsOfUnix = nowUnix + 15 },
            World = new ReportWorldFacts { Unix = nowUnix + 15 },
            Esc = Esc,
        });

        using (var d2 = JsonDocument.Parse(r2K3.ReportJson))
        {
            var tl = d2.RootElement.GetProperty("timeline").EnumerateArray().ToList();
            var steps = tl.Where(x => x.GetProperty("kind").GetString() == "step_end").ToList();
            var evs = tl.Where(x => x.GetProperty("kind").GetString() == "event").ToList();
            string stoppedWhy = d2.RootElement.GetProperty("state").GetProperty("work").GetProperty("plan").GetProperty("stopped").GetProperty("why").GetString();
            Check(steps.Count == 0
                && evs.Count == 1 && evs[0].GetProperty("text").GetString().Contains("붙잡힘") && evs[0].GetProperty("text").GetString().Contains("2번째")
                && !r2K3.Exposure.LastEndInTimeline
                && r2K3.Exposure.HeldStoppedWhyInFull
                && stoppedWhy.Contains("광석 없음"),
                "FZ1-M2-22 already-exposed K3/orphan StepResult emits standalone plan_held event without re-emitting step_end or polluting LastEndInTimeline");
        }

        // 3) AcceptedBy follow-up delivers once when AcceptedByTimelineSeq > cursor and disappears once cursor advances past it.
        var acceptedCopy = StepResult.CopyOf(postHold);
        acceptedCopy.AcceptedBy = 51;
        acceptedCopy.AcceptedByTimelineSeq = 1010L;

        var rAccepted = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix + 25,
            NowT = 135f,
            LastAnsweredTimelineSeq = 1005L,
            Goal = new GoalFacts
            {
                NowT = 135f, Unix = nowUnix + 25, Real = false, By = "none",
                EndedInInterval = new[] { acceptedCopy },
                LastEnd = acceptedCopy,
            },
            Stock = new ReportStockFacts { AsOfUnix = nowUnix + 25 },
            World = new ReportWorldFacts { Unix = nowUnix + 25 },
            Esc = Esc,
        });
        var rAfterAccepted = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix + 40,
            NowT = 150f,
            LastAnsweredTimelineSeq = 1015L,
            Goal = new GoalFacts
            {
                NowT = 150f, Unix = nowUnix + 40, Real = false, By = "none",
                EndedInInterval = new[] { acceptedCopy },
                LastEnd = acceptedCopy,
            },
            Stock = new ReportStockFacts { AsOfUnix = nowUnix + 40 },
            World = new ReportWorldFacts { Unix = nowUnix + 40 },
            Esc = Esc,
        });

        using (var dAcc = JsonDocument.Parse(rAccepted.ReportJson))
        using (var dAfter = JsonDocument.Parse(rAfterAccepted.ReportJson))
        {
            var sAcc = dAcc.RootElement.GetProperty("timeline").EnumerateArray().Where(x => x.GetProperty("kind").GetString() == "step_end").ToList();
            var sAfter = dAfter.RootElement.GetProperty("timeline").EnumerateArray().Where(x => x.GetProperty("kind").GetString() == "step_end").ToList();
            bool noSpuriousHeld = sAcc.Count == 1 && (!sAcc[0].TryGetProperty("effects", out _) || !sAcc[0].GetProperty("effects").EnumerateArray().Any(e => e.GetProperty("kind").GetString() == "plan_held"));
            Check(sAcc.Count == 1
                && sAcc[0].GetProperty("accepted_by").GetInt32() == 51
                && noSpuriousHeld
                && !rAccepted.Exposure.LastEndInTimeline
                && sAfter.Count == 0,
                "FZ1-M2-23 AcceptedBy follow-up delivers once at AcceptedByTimelineSeq without spurious plan_held and stops once cursor passes");
        }
    }

    private static void FiveItemHaveNowAndRecentFirstParity()
    {
        long nowUnix = 1770008000L;
        var items = new[] { "Wood", "DirtWall", "CopperOre", "TinOre", "IronOre" };
        var endedRows = new List<AIGoalCount.EndedRow>();
        var haveNow = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < items.Length; i++)
        {
            endedRows.Add(new AIGoalCount.EndedRow
            {
                Do = "gather",
                Item = items[i],
                Count = 5,
                CountIs = "total",
                End = "completed",
                By = "llm",
                Got = 5,
                HaveThen = 5,
                At = 50f + i * 10f,
                Unix = nowUnix - (50 - i * 10),
                TimelineSeq = 2001L + i,
                EndSeq = 3001L + i,
            });
            haveNow[GoalFacts.HaveKey("gather", items[i])] = 10 + i;
        }
        // IronOre (index 4, EndSeq 3005) ended in current interval -> timeline; Wood..TinOre (0..3) are in recent.ended (newest first: TinOre, CopperOre, DirtWall, Wood).
        var currentEnd = AIStepResult.Cleared("completed", EndBy.None, "done", "gather IronOre 5", "llm:claude#60", 90f, nowUnix - 10, null, endSeq: 3005L, timelineSeq: 2005L);
        var gf = new GoalFacts
        {
            NowT = 100f,
            Unix = nowUnix,
            Real = false,
            By = "none",
            EndedInInterval = new[] { currentEnd },
            LastEnd = currentEnd,
            Ended = endedRows,
            HaveNow = haveNow,
        };
        var rendered = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix,
            NowT = 100f,
            LastAnsweredTimelineSeq = 2004L,
            Goal = gf,
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            World = new ReportWorldFacts { Unix = nowUnix },
            Esc = Esc,
        });
        string goalV6 = AIReportGoal.BridgeJson(gf, Esc, rendered.Exposure);

        // Also check empty recent.ended -> goal_facts v6 recent_first is null.
        var gfOnlyCurrent = new GoalFacts
        {
            NowT = 100f,
            Unix = nowUnix,
            Real = false,
            By = "none",
            EndedInInterval = new[] { currentEnd },
            LastEnd = currentEnd,
            Ended = new List<AIGoalCount.EndedRow> { endedRows[4] },
            HaveNow = haveNow,
        };
        var renderedEmptyRecent = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix,
            NowT = 100f,
            LastAnsweredTimelineSeq = 2004L,
            Goal = gfOnlyCurrent,
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            World = new ReportWorldFacts { Unix = nowUnix },
            Esc = Esc,
        });
        string goalV6Empty = AIReportGoal.BridgeJson(gfOnlyCurrent, Esc, renderedEmptyRecent.Exposure);

        string gatherGoalSrc = Src("AIPlanner.GoalFacts.cs");

        using (var dRep = JsonDocument.Parse(rendered.ReportJson))
        using (var dG6 = JsonDocument.Parse(goalV6))
        using (var dG6Empty = JsonDocument.Parse(goalV6Empty))
        {
            var recEnded = dRep.RootElement.GetProperty("recent").GetProperty("ended").EnumerateArray().ToList();
            var recItems = recEnded.Select(x => x.GetProperty("item").GetString()).ToArray();
            int fifthHaveNow = recEnded.Last().GetProperty("have_now").GetInt32();
            var rf = dG6.RootElement.GetProperty("recent_first");
            var rfEmpty = dG6Empty.RootElement.GetProperty("recent_first");
            Check(recItems.SequenceEqual(new[] { "TinOre", "CopperOre", "DirtWall", "Wood" })
                && fifthHaveNow == 10
                && rf.ValueKind == JsonValueKind.Object && rf.GetProperty("item").GetString() == "TinOre"
                && rfEmpty.ValueKind == JsonValueKind.Null
                && !gatherGoalSrc.Contains("AIGoalCount.Recent(endedSrc"),
                "FZ1-M2-24 5th preserved ended item keeps real have_now and goal_facts v6 recent_first matches rendered recent.ended[0] (or null when empty)");
        }
    }

    private static void MultiDownGoalsAndSlimPreservesUnacceptedTimeline()
    {
        long nowUnix = 1770009000L;
        long cursor = 4000L;

        // 1) Two downs in the same interval carry distinct down-moment GoalText even after goal changes.
        var down1 = new DownFact { Id = 21, Unix = nowUnix - 20, TimelineSeq = 4001L, WallText = "2026-12-14 01:00:00", HasSpot = true, X = 3, Z = 4, GoalText = "gather CopperOre 5", ReportLine = "20초 전 쓰러짐 (3,4)" };
        var down2 = new DownFact { Id = 22, Unix = nowUnix - 8, TimelineSeq = 4002L, WallText = "2026-12-14 01:00:12", HasSpot = true, X = 9, Z = -2, GoalText = "craft Furnace 1", ReportLine = "8초 전 쓰러짐 (9,-2)" };
        var rMultiDown = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "back_up",
            Unix = nowUnix,
            NowT = 100f,
            LastAnsweredTimelineSeq = cursor,
            Goal = new GoalFacts { NowT = 100f, Unix = nowUnix, Real = false, By = "none", DownGoal = "home" },
            Vitals = new ReportVitalsFacts { Unix = nowUnix, Downs = new List<DownFact> { down1, down2 } },
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            World = new ReportWorldFacts { Unix = nowUnix },
            Esc = Esc,
        });

        bool multiDownOk;
        using (var d = JsonDocument.Parse(rMultiDown.ReportJson))
        {
            var tlDowns = d.RootElement.GetProperty("timeline").EnumerateArray().Where(x => x.GetProperty("kind").GetString() == "down").ToList();
            multiDownOk = tlDowns.Count == 2
                && tlDowns[0].GetProperty("id").GetInt64() == 21 && tlDowns[0].GetProperty("goal").GetString() == "gather CopperOre 5"
                && tlDowns[1].GetProperty("id").GetInt64() == 22 && tlDowns[1].GetProperty("goal").GetString() == "craft Furnace 1";
        }

        // 2) Slim cuts only previous-interval (TimelineSeq <= cursor) fights and downs while preserving all unaccepted timeline entries (> cursor).
        var fights = new List<FightRecord>();
        for (int i = 0; i < 8; i++)
            fights.Add(new FightRecord { Id = i + 1, At = 10f + i, Unix = nowUnix - 600 + i, TimelineSeq = 3900L + i, Enemies = new Dictionary<string, int> { ["Slime"] = 1 } });
        for (int i = 0; i < 7; i++)
            fights.Add(new FightRecord { Id = 100 + i, At = 100f + i, Unix = nowUnix - 500 + i, TimelineSeq = cursor + 1 + i, Enemies = new Dictionary<string, int> { ["Caveling"] = 1 } });
        var slicedFights = AIFightLog.Slice(fights, now: 1000f, slim: true, out int fightsMore, preserveAfterSeq: cursor);

        var downs = new List<DownEntry>();
        var oldBase = DateTimeOffset.FromUnixTimeSeconds(nowUnix - 7200);
        for (int i = 0; i < 8; i++)
        {
            var u = oldBase.AddMinutes(i);
            downs.Add(new DownEntry { Id = i + 1, Unix = u.ToUnixTimeSeconds(), HasExactUnix = true, WallText = u.ToString("yyyy-MM-dd HH:mm:ss"), HasWall = true, WallTime = u.LocalDateTime, HasSpot = true, X = 50 + i * 20, Z = 0, TimelineSeq = 3900L + i, RawLine = "old" + i });
        }
        for (int i = 0; i < 7; i++)
        {
            var u = oldBase.AddMinutes(20 + i);
            downs.Add(new DownEntry { Id = 100 + i, Unix = u.ToUnixTimeSeconds(), HasExactUnix = true, WallText = u.ToString("yyyy-MM-dd HH:mm:ss"), HasWall = true, WallTime = u.LocalDateTime, HasSpot = true, X = -50 - i * 20, Z = 0, TimelineSeq = cursor + 1 + i, RawLine = "new" + i });
        }
        var nowOffset = DateTimeOffset.FromUnixTimeSeconds(nowUnix);
        var slicedDowns = AIReportSlim.Downs(downs, nowOffset.LocalDateTime, nowOffset, out int downsMore, preserveAfterSeq: cursor);

        int keptTimelineFights = slicedFights.Count(f => f.TimelineSeq > cursor);
        int keptRecentFights = slicedFights.Count(f => f.TimelineSeq <= cursor);
        int keptTimelineDowns = slicedDowns.Count(d => d.TimelineSeq > cursor);
        int keptRecentDowns = slicedDowns.Count(d => d.TimelineSeq <= cursor);

        Check(multiDownOk
            && keptTimelineFights == 7 && keptRecentFights == AIFightLog.SlimLast && fightsMore == 8 - AIFightLog.SlimLast
            && keptTimelineDowns == 7 && keptRecentDowns < 8 && downsMore == 8 - keptRecentDowns,
            "FZ1-M2-25 per-down DownGoal is preserved per entry and slim trims only <= cursor recent fights/downs without dropping unaccepted timeline entries");
    }

    private static void MultiTurnDecisionOrderTransitionsDedupAndObsParity()
    {
        long nowUnix = 1770010000L;

        // 1) Multi-turn Accepted -> PartialLimitRejected -> Lost -> refusedAll + order transitions (follow/done/answered) + BaseGateRefused/StationIntentTaken dedup
        var dec = new DecisionFacts
        {
            Report = 70,
            Decision = "set",
            Order = "follow",
            Why = "기지 정리",
            Steps = new List<PlanStep> { new PlanStep("gather", "Wood", 5) },
            At = 100f,
            Unix = nowUnix - 20,
            AppliedSeq = 5001L,
            PartialRejects = new List<string> { "기지 설정 거부: 지시 #4에 기지 관련 말 없음", "제작대 선점: 'place Furnace 2'를 1개로" },
        };
        var fullRej = new RejectedAnswerFact { ReportId = 71, Unix = nowUnix - 10, TimelineSeq = 5005L, Reason = "모든 항목 거부" };

        var evs = new List<EventRecord>
        {
            EventRecord.FromOrderChanged(new HostOrder { Id = 4, State = "따름" }, "기지 정리", "llm:claude#70", unix: nowUnix - 20, goalRev: 3, causeSeq: 5001L, timelineSeq: 5001L),
            EventRecord.FromOrderChanged(new HostOrder { Id = 5, State = "끝남" }, "완료", "llm:claude#70", unix: nowUnix - 19, goalRev: 3, causeSeq: 5001L, timelineSeq: 5001L),
            EventRecord.FromOrderChanged(new HostOrder { Id = 6, State = "답함" }, "확인", "llm:claude#70", unix: nowUnix - 18, goalRev: 3, causeSeq: 5001L, timelineSeq: 5001L),
            EventRecord.PolicyBaseGateRefused(new BaseGate(BaseGateKind.NoBaseWord, 4, "나무 캐"), answerReport: 70, orderId: 4, unix: nowUnix - 20, goalRev: 3).WithTiming(nowUnix - 20, 3, 5001L),
            EventRecord.CraftStationIntentTaken(new SiEventSnap(false, new[] { new SiHitSnap(null, new[] { new SiReduced(StepRefFact.Of(new PlanStep("place", "Furnace", 2)), 1) }, false, new[] { "grok" }) }), answerReport: 70, unix: nowUnix - 20, goalRev: 3).WithTiming(nowUnix - 20, 3, 5001L),
            // Duplicate ExecutionObserved sharing obsSeq=5006 with goal_observation must be suppressed.
            EventRecord.ExecObserved("목표 조건 충족", goalRev: 3, isGoalCondition: true, unix: nowUnix - 5, obsSeq: 5006L, timelineSeq: 5006L),
        };

        var obsWithDedup = new ReportObsFacts(
            ExpeditionObsFact.Empty,
            LifeObsFact.Empty,
            new GoalObsFact(GoalCompletionFact.Domain("목표 조건 충족"), GoalBlockedFact.Empty, PlaceNoChoiceFact.Empty, completionTimelineSeq: 5006L, completionUnix: 0),
            new ExecutionObsFact("목표 조건 충족", "gather", "k", false, 3, "gather Wood 5", 5, nowUnix - 5, 3, 3, "gather Wood 5", 5, "gather", Array.Empty<ActiveObsEntry>(), DigExploreFact.Inactive, timelineSeq: 5006L, obsSeq: 5006L),
            CraftPrepFacts.Empty);

        var obsTimed = new ReportObsFacts(
            ExpeditionObsFact.Empty,
            LifeObsFact.Empty,
            new GoalObsFact(GoalCompletionFact.Domain("목표 조건 충족"), GoalBlockedFact.Empty, PlaceNoChoiceFact.Empty, completionTimelineSeq: 5006L, completionUnix: nowUnix - 12),
            ExecutionObsFact.Empty,
            CraftPrepFacts.Empty);

        var rDedup = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix,
            NowT = 120f,
            LastAnsweredTimelineSeq = 5000L,
            Goal = new GoalFacts { NowT = 120f, Unix = nowUnix, Real = false, By = "none", LastDecision = dec, FullRejected = fullRej },
            Events = new ReportEventsFacts(evs, 0, 70),
            Obs = obsWithDedup,
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            World = new ReportWorldFacts { Unix = nowUnix, CanDo = new CanDoCoreFacts() },
            Esc = Esc,
        });

        var rTimed = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix,
            NowT = 120f,
            LastAnsweredTimelineSeq = 5000L,
            Goal = new GoalFacts { NowT = 120f, Unix = nowUnix, Real = false, By = "none" },
            Obs = obsTimed,
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            World = new ReportWorldFacts { Unix = nowUnix, CanDo = new CanDoCoreFacts { Gather = new List<string> { "Wood" }, Hunt = new List<string> { "Slime" } } },
            Esc = Esc,
        });

        string plannerSrc = Src("AIPlanner.cs");
        bool orderTransitionsWired = plannerSrc.Contains("o.State == \"따름\" || o.State == \"끝남\" || o.State == \"답함\"");

        using (var dDedup = JsonDocument.Parse(rDedup.ReportJson))
        using (var dTimed = JsonDocument.Parse(rTimed.ReportJson))
        {
            var tl = dDedup.RootElement.GetProperty("timeline").EnumerateArray().ToList();
            var myDec = tl.First(x => x.GetProperty("kind").GetString() == "my_decision");
            var orderStates = myDec.GetProperty("effects").EnumerateArray()
                .Where(e => e.GetProperty("kind").GetString() == "order_changed")
                .Select(e => e.GetProperty("state").GetString())
                .ToList();
            var tlEvents = tl.Where(x => x.GetProperty("kind").GetString() == "event").ToList();
            var tlGoalObs = tl.Where(x => x.GetProperty("kind").GetString() == "goal_observation").ToList();
            var tlExecObs = tl.Where(x => x.GetProperty("kind").GetString() == "execution_observation").ToList();
            var canDoEmpty = dDedup.RootElement.GetProperty("state").GetProperty("world").GetProperty("can_do");
            var canDoFull = dTimed.RootElement.GetProperty("state").GetProperty("world").GetProperty("can_do");
            var timedGoalObs = dTimed.RootElement.GetProperty("timeline").EnumerateArray().First(x => x.GetProperty("kind").GetString() == "goal_observation");

            Check(orderTransitionsWired
                && orderStates.SequenceEqual(new[] { "따름", "끝남", "답함" })
                && tlEvents.Count == 0
                && tlGoalObs.Count == 1 && !tlGoalObs[0].TryGetProperty("ago_s", out _)
                && tlExecObs.Count == 0
                && timedGoalObs.GetProperty("ago_s").GetInt32() == 12
                && !canDoEmpty.TryGetProperty("gather", out _) && !canDoEmpty.TryGetProperty("hunt", out _)
                && canDoFull.GetProperty("gather").GetArrayLength() == 1 && canDoFull.GetProperty("hunt").GetArrayLength() == 1,
                "FZ1-M2-26 order follow/done/answered transitions emit, BaseGateRefused/StationIntentTaken dedup, empty gather/hunt omitted, and goal_observation handles real/absent ago_s without execution_observation duplicate");
        }
    }

    private static void ClosedHostOrderLifetimeTests()
    {
        long nowUnix = 1770012000L;
        var closedOrder = new HostOrder
        {
            Id = 9,
            Text = "각자 할 일 진행해 줘",
            At = 100f,
            ClosedAt = 200f,
            Unix = nowUnix - 100,
            State = "포기",
            NoteReport = 40,
            NoteWhy = "진행 불가로 포기",
        };
        var copied = HostOrder.CopyOf(closedOrder);
        Check(copied != null && copied.ClosedAt == 200f, "ClosedHostOrder: HostOrder.CopyOf preserves ClosedAt");

        var orders = new AIHostOrders();
        orders.Add(closedOrder, null);

        FourZoneRenderResult RenderAt(int decisionReport, float nowT, AIHostOrders ord)
        {
            var dec = decisionReport > 0
                ? new DecisionFacts { Report = decisionReport, Decision = "keep", Why = "계속", At = nowT - 10f, Unix = nowUnix, AppliedSeq = 6000L + decisionReport }
                : null;
            return AIReportFourZone.Render(new FourZoneInput
            {
                Trigger = "periodic",
                Unix = nowUnix,
                NowT = nowT,
                LastAnsweredTimelineSeq = decisionReport > 0 ? 6000L + decisionReport - 1 : 0L,
                Goal = new GoalFacts { NowT = nowT, Unix = nowUnix, Real = false, By = "none", Orders = ord, LastDecision = dec },
                World = new ReportWorldFacts { Unix = nowUnix },
                Stock = new ReportStockFacts { AsOfUnix = nowUnix },
                Esc = Esc,
            });
        }

        // Next turn after close (decisionReport == NoteReport + 1) and within 5 minutes -> shown once with closed:true
        var rKeep = RenderAt(41, 260f, orders);
        // Two turns after close (decisionReport > NoteReport + 1) within 5 minutes -> omitted
        var rTurnExpired = RenderAt(42, 320f, orders);
        // Next turn after close but over 5 minutes (nowT - ClosedAt > 300s) -> omitted
        var rTimeExpired = RenderAt(41, 200f + AIReportFourZone.ClosedOrderKeepSeconds + 1f, orders);

        // Fallback to At when ClosedAt == 0 and NoteReport == 0
        var fallbackOrders = new AIHostOrders();
        fallbackOrders.Add(new HostOrder { Id = 10, Text = "잠깐 멈춰", At = 100f, State = "멈춤", Note = "호스트가 멈춤" }, null);
        var rFallbackKeep = RenderAt(0, 100f + AIReportFourZone.ClosedOrderKeepSeconds, fallbackOrders);
        var rFallbackExpired = RenderAt(0, 100f + AIReportFourZone.ClosedOrderKeepSeconds + 1f, fallbackOrders);

        // At is >300s old, but ClosedAt is recent -> kept until ClosedAt + 300s
        var longOpenOrders = new AIHostOrders();
        longOpenOrders.Add(new HostOrder { Id = 11, Text = "오래 걸린 부탁", At = 10f, ClosedAt = 400f, State = "끝남", NoteReport = 50, NoteWhy = "완료" }, null);
        var rClosedAtKeep = RenderAt(51, 690f, longOpenOrders);
        var rClosedAtExpired = RenderAt(51, 701f, longOpenOrders);

        // Earlier open order #1 + closed latest #2: #1 carries earlier:true both before and after #2 expires, and closes via orders{"1":"done"}
        var mixedOrders = new AIHostOrders();
        mixedOrders.Add(new HostOrder { Id = 1, Text = "구리 20개 캐 와", At = 100f, State = "미룸", Note = "먼저 정리" }, null);
        mixedOrders.Add(new HostOrder { Id = 2, Text = "지금 어디야?", At = 150f, ClosedAt = 160f, State = "답함", NoteReport = 60, NoteWhy = "위치 답변" }, null);
        var rMixedBefore = RenderAt(61, 200f, mixedOrders);
        var rMixedAfter = RenderAt(62, 500f, mixedOrders);
        var mixedApplied = AIHostOrders.CloneOf(mixedOrders);
        var ord1Ref = mixedApplied.Find(1);
        mixedApplied.ApplyAnswer("done", null, "periodic", 62, false, OrderNoteValue.Of("singular"), "singular", null, null);
        bool singularIgnoredEarlier = ord1Ref.Open && mixedApplied.Find(2).State == "답함";
        mixedApplied.ApplyAnswer(null, new Dictionary<int, string> { [1] = "done" }, "periodic", 62, false, OrderNoteValue.Of("plural"), "plural", null, null);
        bool pluralClosedEarlier = !ord1Ref.Open && ord1Ref.State == "끝남" && mixedApplied.Find(1) == null;

        using (var dKeep = JsonDocument.Parse(rKeep.ReportJson))
        using (var dTurn = JsonDocument.Parse(rTurnExpired.ReportJson))
        using (var dTime = JsonDocument.Parse(rTimeExpired.ReportJson))
        using (var dFbKeep = JsonDocument.Parse(rFallbackKeep.ReportJson))
        using (var dFbExp = JsonDocument.Parse(rFallbackExpired.ReportJson))
        using (var dCaKeep = JsonDocument.Parse(rClosedAtKeep.ReportJson))
        using (var dCaExp = JsonDocument.Parse(rClosedAtExpired.ReportJson))
        using (var dMixBefore = JsonDocument.Parse(rMixedBefore.ReportJson))
        using (var dMixAfter = JsonDocument.Parse(rMixedAfter.ReportJson))
        {
            var wKeep = dKeep.RootElement.GetProperty("state").GetProperty("work");
            var wTurn = dTurn.RootElement.GetProperty("state").GetProperty("work");
            var wTime = dTime.RootElement.GetProperty("state").GetProperty("work");
            var wFbKeep = dFbKeep.RootElement.GetProperty("state").GetProperty("work");
            var wFbExp = dFbExp.RootElement.GetProperty("state").GetProperty("work");
            var wCaKeep = dCaKeep.RootElement.GetProperty("state").GetProperty("work");
            var wCaExp = dCaExp.RootElement.GetProperty("state").GetProperty("work");
            var wMixBefore = dMixBefore.RootElement.GetProperty("state").GetProperty("work");
            var wMixAfter = dMixAfter.RootElement.GetProperty("state").GetProperty("work");

            var hoKeep = wKeep.GetProperty("host_orders").EnumerateArray().ToList();
            var hoFbKeep = wFbKeep.GetProperty("host_orders").EnumerateArray().ToList();
            var hoCaKeep = wCaKeep.GetProperty("host_orders").EnumerateArray().ToList();
            var hoMixBefore = wMixBefore.GetProperty("host_orders").EnumerateArray().ToList();
            var hoMixAfter = wMixAfter.GetProperty("host_orders").EnumerateArray().ToList();
            string plannerSrc = Src("AIPlanner.cs");
            string goalFactsSrc = Src("AIPlanner.GoalFacts.cs");

            Check(hoKeep.Count == 1 && hoKeep[0].GetProperty("id").GetInt32() == 9 && hoKeep[0].GetProperty("closed").GetBoolean()
                && !wTurn.TryGetProperty("host_orders", out _)
                && !wTime.TryGetProperty("host_orders", out _)
                && hoFbKeep.Count == 1 && hoFbKeep[0].GetProperty("id").GetInt32() == 10 && hoFbKeep[0].GetProperty("closed").GetBoolean()
                && !wFbExp.TryGetProperty("host_orders", out _)
                && hoCaKeep.Count == 1 && hoCaKeep[0].GetProperty("id").GetInt32() == 11 && hoCaKeep[0].GetProperty("closed").GetBoolean()
                && !wCaExp.TryGetProperty("host_orders", out _)
                && hoMixBefore.Count == 2 && hoMixBefore[0].GetProperty("id").GetInt32() == 1 && hoMixBefore[0].GetProperty("active").GetBoolean() && hoMixBefore[0].GetProperty("earlier").GetBoolean()
                && hoMixAfter.Count == 1 && hoMixAfter[0].GetProperty("id").GetInt32() == 1 && hoMixAfter[0].GetProperty("active").GetBoolean() && hoMixAfter[0].GetProperty("earlier").GetBoolean()
                && singularIgnoredEarlier && pluralClosedEarlier
                && plannerSrc.Contains("if (!o.Open) o.ClosedAt = now;")
                && goalFactsSrc.Contains("if (!o.Open) o.ClosedAt = Time.realtimeSinceStartup;"),
                "ClosedHostOrder: closed latest appears for 1 turn within 5m, omitted past 2 turns or 5m, separates ClosedAt vs At, marks earlier open order with earlier:true for orders{}, and planner records ClosedAt");
        }
    }

    private static void GoalBlockedEventDedupAndFoldTests()
    {
        const long nowUnix = 1765001000L;
        const float nowT = 300f;

        FourZoneRenderResult RenderBlocked(List<EventRecord> evs, GoalObsFact goalObs)
        {
            return AIReportFourZone.Render(new FourZoneInput
            {
                Trigger = "periodic",
                Unix = nowUnix,
                NowT = nowT,
                LastAnsweredTimelineSeq = 10L,
                Goal = new GoalFacts { NowT = nowT, Unix = nowUnix, Real = true, Do = "goto", Where = "tile:31,444", Text = "goto tile:31,444", By = "llm" },
                Events = new ReportEventsFacts(evs, latestResultEventSeq: 0, lastDecisionReport: 9),
                Obs = new ReportObsFacts(ExpeditionObsFact.Empty, LifeObsFact.Empty, goalObs ?? GoalObsFact.Empty, ExecutionObsFact.Empty, CraftPrepFacts.Empty),
                World = new ReportWorldFacts { Unix = nowUnix },
                Stock = new ReportStockFacts { AsOfUnix = nowUnix },
                Esc = Esc,
            });
        }

        // FZ-DEDUP-1: 5 identical (GoalRev=3, FeatureStall) GoalBlockedEventPayload events fold into 1 latest entry with (×5).
        var evs1 = new List<EventRecord>();
        for (int i = 1; i <= 5; i++)
        {
            evs1.Add(EventRecord.ExecGoalBlocked(GoalBlockedKind.FeatureStall, $"칸 (31,444)(으)로 갈 길 없음({i})", goalRev: 3, unix: nowUnix - (60 - i * 10), obsSeq: 100L + i, timelineSeq: 100L + i).WithSeq(10L + i));
        }
        var res1 = RenderBlocked(evs1, GoalObsFact.Empty);
        using (var d1 = JsonDocument.Parse(res1.ReportJson))
        {
            var tl = d1.RootElement.GetProperty("timeline").EnumerateArray().ToList();
            var evItems = tl.Where(x => x.GetProperty("kind").GetString() == "event").ToList();
            Check(evItems.Count == 1
                && evItems[0].GetProperty("seq").GetInt64() == 15L
                && evItems[0].GetProperty("ago_s").GetInt64() == 10L
                && evItems[0].GetProperty("text").GetString().EndsWith(" (×5)", StringComparison.Ordinal),
                $"FZ-DEDUP-1: 5 same (GoalRev, Kind) blocked events fold to latest 1 with (×5): count={evItems.Count}");
        }

        // FZ-DEDUP-2: Section J emitted (GoalRev=3, FeatureStall) skips all Section N events with same (GoalRev=3, FeatureStall) regardless of text wording.
        var evs2 = new List<EventRecord>
        {
            EventRecord.ExecGoalBlocked(GoalBlockedKind.FeatureStall, "옛 문구 A", goalRev: 3, unix: nowUnix - 40, obsSeq: 201L, timelineSeq: 201L).WithSeq(21L),
            EventRecord.ExecGoalBlocked(GoalBlockedKind.FeatureStall, "옛 문구 B", goalRev: 3, unix: nowUnix - 20, obsSeq: 202L, timelineSeq: 202L).WithSeq(22L),
            EventRecord.ExecGoalBlocked(GoalBlockedKind.FeatureStall, "옛 문구 C", goalRev: 3, unix: nowUnix - 5, obsSeq: 203L, timelineSeq: 203L).WithSeq(23L),
        };
        var goalObs2 = new GoalObsFact(
            GoalCompletionFact.Empty,
            new GoalBlockedFact(GoalBlockedKind.FeatureStall, domainNote: "최신 막힘 문구"),
            PlaceNoChoiceFact.Empty,
            blockedTimelineSeq: 204L,
            blockedUnix: nowUnix - 2,
            blockedGoalRev: 3);
        var res2 = RenderBlocked(evs2, goalObs2);
        using (var d2 = JsonDocument.Parse(res2.ReportJson))
        {
            var tl = d2.RootElement.GetProperty("timeline").EnumerateArray().ToList();
            int goalObsCount = tl.Count(x => x.GetProperty("kind").GetString() == "goal_observation");
            int eventCount = tl.Count(x => x.GetProperty("kind").GetString() == "event");
            Check(goalObsCount == 1 && eventCount == 0,
                $"FZ-DEDUP-2: Section J (GoalRev=3, FeatureStall) skips Section N matching blocked events structurally: goalObs={goalObsCount} events={eventCount}");
        }

        // FZ-DEDUP-3: distinct GoalRev, distinct GoalBlockedKind, and plain ExecObserved stay separate; two renders are byte-identical.
        var evs3 = new List<EventRecord>
        {
            EventRecord.ExecGoalBlocked(GoalBlockedKind.FeatureStall, "목표 3 막힘", goalRev: 3, unix: nowUnix - 40, obsSeq: 301L, timelineSeq: 301L).WithSeq(31L),
            EventRecord.ExecGoalBlocked(GoalBlockedKind.FeatureStall, "목표 4 막힘", goalRev: 4, unix: nowUnix - 30, obsSeq: 302L, timelineSeq: 302L).WithSeq(32L),
            EventRecord.ExecGoalBlocked(GoalBlockedKind.Explore, "목표 3 탐험 막힘", goalRev: 3, unix: nowUnix - 20, obsSeq: 303L, timelineSeq: 303L).WithSeq(33L),
            EventRecord.ExecObserved("일반 관측", goalRev: 3, isGoalCondition: false, unix: nowUnix - 10, obsSeq: 304L, timelineSeq: 304L).WithSeq(34L),
        };
        var res3a = RenderBlocked(evs3, GoalObsFact.Empty);
        var res3b = RenderBlocked(evs3, GoalObsFact.Empty);
        using (var d3 = JsonDocument.Parse(res3a.ReportJson))
        {
            var evItems = d3.RootElement.GetProperty("timeline").EnumerateArray()
                .Where(x => x.GetProperty("kind").GetString() == "event").ToList();
            Check(evItems.Count == 4 && res3a.ReportJson == res3b.ReportJson,
                $"FZ-DEDUP-3: distinct GoalRev/Kind/plain ExecObserved preserved and deterministic: count={evItems.Count} det={res3a.ReportJson == res3b.ReportJson}");
        }

        // FZ-DEDUP-4: when GoalObs.Blocked cleared and Section M emits execution_observation matching a GoalBlocked event's ObsSeq,
        // Section N suppresses all earlier same (GoalRev, Kind) events while preserving other GoalRev/Kind events.
        var evs4 = new List<EventRecord>
        {
            EventRecord.ExecGoalBlocked(GoalBlockedKind.FeatureStall, "옛 막힘 A", goalRev: 3, unix: nowUnix - 40, obsSeq: 401L, timelineSeq: 401L).WithSeq(41L),
            EventRecord.ExecGoalBlocked(GoalBlockedKind.FeatureStall, "옛 막힘 B", goalRev: 3, unix: nowUnix - 20, obsSeq: 402L, timelineSeq: 402L).WithSeq(42L),
            EventRecord.ExecGoalBlocked(GoalBlockedKind.FeatureStall, "최신 막힘 C", goalRev: 3, unix: nowUnix - 5, obsSeq: 403L, timelineSeq: 403L).WithSeq(43L),
            EventRecord.ExecGoalBlocked(GoalBlockedKind.Explore, "다른 종류 막힘", goalRev: 3, unix: nowUnix - 3, obsSeq: 404L, timelineSeq: 404L).WithSeq(44L),
        };
        var execObs4 = new ExecutionObsFact(
            reason: "최신 막힘 C",
            skillName: "이동",
            key: "wait",
            isLifeResult: false,
            goalRev: 3,
            goalText: "goto tile:31,444",
            run: 1,
            unix: nowUnix - 5,
            currentGoalRev: 3,
            activeGoalRev: 0,
            activeGoalText: "",
            activeRun: 0,
            activeSkillName: "",
            activeObservations: null,
            digExplore: null,
            timelineSeq: 403L,
            obsSeq: 403L);
        var res4 = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix,
            NowT = nowT,
            LastAnsweredTimelineSeq = 10L,
            Goal = new GoalFacts { NowT = nowT, Unix = nowUnix, Real = true, Do = "goto", Where = "tile:31,444", Text = "goto tile:31,444", By = "llm" },
            Events = new ReportEventsFacts(evs4, latestResultEventSeq: 0, lastDecisionReport: 9),
            Obs = new ReportObsFacts(ExpeditionObsFact.Empty, LifeObsFact.Empty, GoalObsFact.Empty, execObs4, CraftPrepFacts.Empty),
            World = new ReportWorldFacts { Unix = nowUnix },
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            Esc = Esc,
        });
        using (var d4 = JsonDocument.Parse(res4.ReportJson))
        {
            var tl = d4.RootElement.GetProperty("timeline").EnumerateArray().ToList();
            int execObsCount = tl.Count(x => x.GetProperty("kind").GetString() == "execution_observation");
            var evItems = tl.Where(x => x.GetProperty("kind").GetString() == "event").ToList();
            Check(execObsCount == 1 && evItems.Count == 1 && evItems[0].GetProperty("seq").GetInt64() == 44L,
                $"FZ-DEDUP-4: Section M execution_observation matching GoalBlocked ObsSeq suppresses same (GoalRev, Kind) in Section N: execObs={execObsCount} events={evItems.Count}");
        }
    }
}
