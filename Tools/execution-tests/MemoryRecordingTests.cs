using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Unity.Mathematics;
using UnityEngine;

internal static class MemoryRecordingTests
{
    private sealed class MaintUpgradeSkill : ProbeSkill, ILifeResult
    {
        public int ConfirmedWork { get; set; }
        public int ConfirmedReceived { get; set; }
        public int RequestedWork { get; set; } = 1;
        public string ResultStage { get; set; } = "완료";
        public MaintUpgradeSkill(string key) : base(key) { }
    }
    private const string HarvestRequest = "원기베리 거둬 줘";
    private static readonly object Harvest = new { @do = "farm", mode = "harvest", count = 15, @where = "rect:14,-7,17,-4" };
    private static readonly object Store = new { @do = "store", item = "HeartBerry", count = 3 };

    private static string BridgeRendered(GoalFacts gf)
        => AIReportGoal.BridgeJson(gf, s => s, AIReportFourZone.Render(new FourZoneInput { Goal = gf, NowT = gf.NowT, Unix = gf.Unix, Esc = s => s }).Exposure);

    private static void SetAnswer(int report, object goal, string instruction = null) =>
        Answer(report, "set", "follow", goal, instruction);

    private static void Answer(int report, string decision, string order, object goal = null,
        string instruction = null, Dictionary<int, string> orders = null)
    {
        Time.realtimeSinceStartup = report;
        AIPlanner.Cur._reportId = report - 1;
        ReportSendGuardTests.QueueJson(JsonSerializer.Serialize(new
        {
            answer = new { decision, @for = new { report, goal_rev = AIBrain.GoalRevision }, order, orders, why = "B6", goal }
        }));
        if (instruction == null) AIPlanner.ReportForTest(Harness.World, Harness.Player, "goal_stalled");
        else AIPlanner.OnHostSaid(Harness.World, Harness.Player, instruction);
        AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, report + 0.5f);
    }

    private static AIGoal Farm()
    {
        SetAnswer(3, Harvest, HarvestRequest);
        return AIGoals.Goal;
    }

    private static IEnumerable<JsonElement> Events(ExpRecorder rec) =>
        File.ReadLines(rec.EventsPath).Select(line => JsonSerializer.Deserialize<JsonElement>(line));

    private static JsonElement[] Read(ExpRecorder rec, string kind) =>
        Events(rec).Where(e => e.GetProperty("kind").GetString() == kind).Select(e => e.GetProperty("d")).ToArray();

    private static bool Orders(JsonElement row, string atSet, string atEnd)
    {
        string Value(string key) => row.TryGetProperty(key, out var value) ? value.GetRawText() : null;
        return Value("orders_set") == atSet && Value("orders_end") == atEnd;
    }

    private static bool Changed(JsonElement row, int id, string was, string now) =>
        row.EnumerateObject().Count(p => p.NameEquals("id")) == 1 && row.GetProperty("id").GetInt32() == id &&
        row.GetProperty("was").GetString() == was && row.GetProperty("now").GetString() == now;

    private static void CheckSnapshot(Action<bool, string> check, AIGoal previous, ExpRecorder rec)
    {
        var field = typeof(AIGoal).GetField(nameof(AIGoal.ordersBeforeTransfer), BindingFlags.Instance | BindingFlags.NonPublic);
        check(field != null && field.IsAssembly && field.IsDefined(typeof(NonSerializedAttribute), false) &&
            previous.ordersBeforeTransfer?.SequenceEqual(new[] { 7 }) == true &&
            AIPlanner.CarriedIds(previous.source).Length == 0 && AIPlanner.Orders.Find(7)?.Source == "llm:gemini#5",
            "B6 captures the previous goal's live order before ownership moves, in a nonserialized internal field");
        var direct = AIWText.Of(previous);
        var frozen = AIWText.Of(AIWText.Freeze(previous));
        var restored = JsonSerializer.Deserialize<AIGoal>(frozen,
            new JsonSerializerOptions { IncludeFields = true, Converters = { new JsonStringEnumConverter() } });
        check(!direct.Contains(nameof(AIGoal.ordersBeforeTransfer)) && direct == frozen &&
            restored.kind == GoalKind.Farm && restored.hostOrders.SequenceEqual(new[] { 7 }) && restored.ordersBeforeTransfer == null,
            "B6 direct and frozen scene records retain hostOrders but omit the in-flight transfer on round trip");
        var state = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(rec.StatePath));
        check(Orders(state.GetProperty("open"), null, null) && !state.GetRawText().Contains(nameof(AIGoal.ordersBeforeTransfer)),
            "B6 an open run has no persisted transfer or end-only order arrays");
    }

    public static void Run(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        void Scenario(string name, Action<ExpRecorder> exercise)
        {
            Harness.Reset();
            AIPlanner.Cur.HostOrderSeq = 6;
            var dir = Directory.CreateTempSubdirectory("ck-execution-memory-");
            try
            {
                var rec = new ExpRecorder(dir.FullName, AIPlayerSpikeMod.WorldId, AIAgent.Cur.Id);
                rec.Load();
                RecordedExperience.Attach(rec);
                exercise(rec);
                var ends = Read(rec, "goal_end");
                check(AIPlayerSpikeMod.ErrorCount == 0 && ends.Length > 0 &&
                    ends.Select(row => row.GetRawText()).SequenceEqual(File.ReadLines(rec.GoalsPath)) &&
                    ends.Select(row => row.GetProperty("run").GetString()).Distinct().Count() == ends.Length,
                    $"B6 {name}: each run ends once with identical event and summary payloads");
            }
            finally
            {
                RecordedExperience.Attach(null);
                dir.Delete(true);
            }
        }

        const string bench = "station:CopperWorkbench@25,-4";
        foreach (string gate in new[] { "done", "deposit", "empty", "insert", "other", "blocked" })
        Scenario("facility recheck " + gate, rec =>
        {
            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Torch, "Torch", 2, "llm:" + AIAgent.Cur.Id + "#1", where: bench);
            if (gate == "done") AIBody.Bag[ObjectID.Torch] = 2;
            AIPlanner.DepositFirstRecheckResult = gate == "deposit";
            AIPlanner.EmptyTakeRecheckResult = gate == "empty";
            AIPlanner.BlockedRecheckResult = gate == "insert";
            AIBrain.CraftScriptBlockFromApproach(w, p, 53f, new DestApproachBlock {
                AreaId = "craft", Cause = DestApproachCause.Nothing, Why = "제작대 접근: 길 없음",
                TargetKey = gate == "other" ? "station:Other@25,-4" : bench, X = 25, Y = -4, WorkWay = (42, 25, -4)
            });
            var choice = AIBrain.LastCraftDecisionForTest;
            check(choice != null && choice.FacilityAccess == (gate != "other") && choice.WorkWay == (42, 25, -4)
                && (AIPlanner.LastEndForTest?.Outcome == "blocked") == (gate == "blocked" || gate == "other"),
                "named target and final blocked gate: " + gate);
            check(Read(rec, "act").Length == (gate == "blocked" ? 1 : 0),
                "access act only after all rechecks: " + gate);
            if (AIGoals.Goal.IsReal) AIGoals.ClearGoal(new GoalEnd("rechecked", "replaced"));
        });

        Scenario("facility identity and sums", rec =>
        {
            AIActLog.ResetBook();
            const string where = "station:WoodenWorkBench@25,-4";
            AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Torch, "Torch", 2, "llm:" + AIAgent.Cur.Id + "#1", where: where);
            var goal = AIGoals.Goal;
            AITestSwitches.ActLog = false;
            try
            {
                AIExperience.FacilityOk(goal, "", "Torch", where);
                AIActLog.FacilityBlocked(w, p, goal, "off", default);
            }
            finally { AITestSwitches.ActLog = true; }
            AIExperience.FacilityOk(new AIGoal { kind = GoalKind.Craft, item = ObjectID.Torch }, "", "Torch", where);
            check(rec.Open.acts.Count == 0 && Read(rec, "act").Length == 0, "disabled and wrong token leave the open run untouched");
            AIExperience.FacilityOk(goal, "", "Torch", where);
            AIExperience.FacilityOk(goal, "", "Torch", where);
            AIPlanner.DepositFirstRecheckResult = true;
            var block = new DestApproachBlock { AreaId = "craft", Cause = DestApproachCause.Nothing, Why = "제작대 접근: 길 없음",
                TargetKey = where, X = 25, Y = -4, WorkWay = (42, 25, -4) };
            AIBrain.CraftScriptBlockFromApproach(w, p, 51f, block);
            check(Read(rec, "act").Length == 0 && rec.Open != null, "preparation wins over access failure");
            AIPlanner.DepositFirstRecheckResult = false;
            AIBrain.CraftScriptBlockFromApproach(w, p, 52f, block);
            var act = Read(rec, "act").Single();
            var sum = Read(rec, "goal_end").Single().GetProperty("acts")[0];
            check(act.GetProperty("why").GetString() == AIPlanner.LastEndForTest.What && act.GetProperty("tile").GetRawText() == "[25,-4]"
                && act.GetProperty("state").GetProperty("way_id").GetInt32() == 42 && act.GetProperty("state").GetProperty("way_at").GetRawText() == "[25,-4]"
                && sum.GetProperty("ok").GetInt32() == 1 && sum.GetProperty("fail").GetInt32() == 1, "final access, same cause, one successful tile");
        });

        Scenario("host goal", rec =>
        {
            AIBrain.HandleGoalCommand(w, p, new[] { "/ai", "goal", "Wood", "5" });
            check(AIGoals.Goal.kind == GoalKind.Gather && AIGoals.Goal.hostOrders.SequenceEqual(new[] { 7 }) &&
                AIPlanner.Orders.Find(7)?.IsCmd == true, "B6 /ai goal saves the order created by OnHostGoal");
            AIGoals.ClearGoal(new GoalEnd("no wood", "blocked"));
            var end = Read(rec, "goal_end").Single();
            check(Orders(end, "[7]", "[7]") && end.GetProperty("start").GetInt32() == 0 && end.GetProperty("got").GetInt32() == 0,
                "B6 a real gather blocked immediately has a known zero gain and a known host instruction");
        });

        Scenario("inherited order", rec =>
        {
            var farm = Farm();
            check(farm.kind == GoalKind.Farm && farm.source == "llm:gemini#3" && farm.hostOrders.SequenceEqual(new[] { 7 }),
                "B6 report 3 binds order 7 before setting its farm goal");
            bool inspected = false;
            // Apply checks the lock after ReceiveFill and before the first-step recheck.
            AIDetonate.LockedForTest = () => { CheckSnapshot(check, farm, rec); inspected = true; return false; };
            SetAnswer(5, Store);
            var store = AIGoals.Goal;
            var orders = Read(rec, "order");
            var plans = Read(rec, "plan_result");
            check(inspected && farm.ordersBeforeTransfer == null && store.ordersBeforeTransfer == null &&
                store.kind == GoalKind.Store && store.source == "llm:gemini#5" && store.hostOrders.SequenceEqual(new[] { 7 }) &&
                orders.Length == 1 && Changed(orders[0], 7, "받음", "따름") &&
                plans.Select(row => row.GetProperty("report").GetInt32()).SequenceEqual(new[] { 3, 5 }) &&
                plans.All(row => row.GetProperty("result").GetString() == "accepted"),
                "B6 report 5 inherits order 7 without a second order change or a surviving transfer");
            AIPlanner.SetOrderForTest(AIPlanner.Orders.Find(7), "끝남", "보관함", "done");
            AIGoals.ClearGoal(new GoalEnd("stored", "completed"));
            var ends = Read(rec, "goal_end");
            check(ends.Length == 2 && ends[0].GetProperty("outcome").GetString() == "replaced" &&
                Orders(ends[0], "[7]", "[7]") && Orders(ends[1], "[7]", "[]"),
                "B6 farm records its pre-transfer [7], store reads the live empty set at its own end");
        });

        Scenario("silent keep binding", rec =>
        {
            Answer(1, "keep", "defer", instruction: HarvestRequest);
            Answer(2, "hold", "follow", instruction: "기다려 줘");
            Answer(3, "set", "answered", Harvest, "지금 뭐 해?", new Dictionary<int, string> { [7] = "follow" });
            var farm = AIGoals.Goal;
            var waiting = AIPlanner.Orders.Find(8);
            check(farm.kind == GoalKind.Farm && farm.hostOrders.SequenceEqual(new[] { 7 }) &&
                waiting?.State == "따름" && string.IsNullOrEmpty(waiting.Source),
                "C5 order 8 is already followed without a source when only order 7 starts the farm");
            int callbacks = AIExperience.OrderCalls.Count;
            int events = Read(rec, "order").Length;
            Answer(4, "keep", null, orders: new Dictionary<int, string> { [8] = "follow" });
            var keep = Read(rec, "plan_result").Last();
            check(waiting?.Source == farm.source && AIPlanner.CarriedIds(farm.source).SequenceEqual(new[] { 7, 8 }) &&
                AIExperience.OrderCalls.Count == callbacks && Read(rec, "order").Length == events &&
                keep.GetProperty("report").GetInt32() == 4 && keep.GetProperty("decision").GetString() == "keep" &&
                !keep.TryGetProperty("orders", out _),
                "C5 keep binds 8 in memory without a change callback or recorded binding");
            Answer(5, "keep", null, orders: new Dictionary<int, string> { [8] = "done" });
            AIGoals.ClearGoal(new GoalEnd("harvested", "completed"));
            var changes = Read(rec, "order").Where(row => row.GetProperty("id").GetInt32() == 8).ToArray();
            check(changes.Length == 2 && Changed(changes[0], 8, "받음", "따름") && Changed(changes[1], 8, "따름", "끝남") &&
                Orders(Read(rec, "goal_end").Single(), "[7]", "[7]"),
                "C5 after 8 leaves, the recorded [7] endpoints alone cannot establish exclusive ownership");
        });

        Scenario("order done before hold", rec =>
        {
            Farm();
            string run = rec.Open.run;
            Answer(4, "hold", "done");
            var tail = Events(rec).TakeLast(3).ToArray();
            check(tail.Select(e => e.GetProperty("kind").GetString()).SequenceEqual(new[] { "order", "plan_result", "goal_end" }) &&
                tail.All(e => e.GetProperty("run").GetString() == run) && Changed(tail[0].GetProperty("d"), 7, "따름", "끝남") &&
                tail[1].GetProperty("d").GetProperty("decision").GetString() == "hold" &&
                tail[2].GetProperty("d").GetProperty("by").GetString() == "hold" &&
                Orders(tail[2].GetProperty("d"), "[7]", "[]"),
                "B2 order 7 closes before the accepted hold and the same run ends with a known empty set");
        });

        Scenario("repeated instruction", rec =>
        {
            Farm();
            SetAnswer(5, Store, HarvestRequest);
            AIGoals.ClearGoal(new GoalEnd("stored", "completed"));
            var orders = Read(rec, "order");
            var ends = Read(rec, "goal_end");
            check(orders.Length == 2 && Changed(orders[1], 7, "따름", "밀려남") && ends.Length == 2 &&
                Orders(ends[0], "[7]", "[8]") && Orders(ends[1], "[8]", "[8]"),
                "B6 a repeated instruction changes the live owner to 8 before transfer, distinct from the original set [7]");
        });

        Scenario("inserted first step", rec =>
        {
            var farm = Farm();
            AIDetonate.LockedForTest = () =>
            {
                AIPlanner.Cur.Plan.InsertBefore(0, new List<PlanStep> { new PlanStep("gather", "Wood", 2) });
                return false;
            };
            SetAnswer(5, Store, "나무도 챙겨 줘");
            var prep = AIGoals.Goal;
            AIGoals.ClearGoal(new GoalEnd("prep done", "completed"));
            var ends = Read(rec, "goal_end");
            check(ends.Length == 2 && prep.kind == GoalKind.Gather && prep.byCode && farm.ordersBeforeTransfer == null &&
                Orders(ends[0], "[7]", "[7]") && Orders(ends[1], "[7,8]", "[7,8]"),
                "B6 the inserted-step SetGoalFrom branch keeps new order 8 out of the previous goal's end");
        });

        Scenario("same key", rec =>
        {
            var farm = Farm();
            SetAnswer(5, Harvest, "한 번 더 거둬 줘");
            var latest = AIGoals.Goal;
            AIGoals.ClearGoal(new GoalEnd("harvest done", "completed"));
            var end = Read(rec, "goal_end").Single();
            check(!ReferenceEquals(farm, latest) && farm.ordersBeforeTransfer == null && latest.ordersBeforeTransfer == null &&
                Read(rec, "goal_start").Length == 1 && Read(rec, "goal_continue").Length == 1 &&
                end.GetProperty("resets").GetInt32() == 1 && Orders(end, "[7,8]", "[7,8]"),
                "B6 same-key continuation uses the latest goal's order set and writes a single end");
        });

        foreach (var action in new[] { "gather", "craft", "smelt", "take" })
        foreach (int bag in new[] { 0, 4 })
        {
            Scenario($"cannot start {action}, bag {bag}", rec =>
            {
                var farm = Farm();
                AIBody.Bag[ObjectID.CopperBar] = bag;
                int savedUnits = AISmelt.ReceivedUnits;
                AISmelt.ReceivedUnits = 2;
                const string reason = "missing materials";
                AIPlanner.TestCheckGoalHook = (d, item, count) => { AIStepShort.Mark(); return reason; };
                try { SetAnswer(5, new { @do = action, item = "CopperBar", count = 5 }); }
                finally { AISmelt.ReceivedUnits = savedUnits; }
                var ends = Read(rec, "goal_end");
                check(ends.Length == 2 && farm.ordersBeforeTransfer == null && Orders(ends[0], "[7]", "[7]") &&
                    ends[0].GetProperty("outcome").GetString() == "cancelled" && AIPlanner.PendingTriggerForTest == "plan_step_failed",
                    $"B6 ReceiveFailed ends the old farm before recording a refused {action} and queues its report");
                check(ends.Length == 2 && ends[1].GetProperty("kind").GetString() == action &&
                    ends[1].GetProperty("start").GetInt32() == -1 && ends[1].GetProperty("got").GetInt32() == -1 &&
                    ends[1].GetProperty("outcome").GetString() == "blocked" && ends[1].GetProperty("cause").GetString().Contains(reason) &&
                    !ends[1].TryGetProperty("took", out _) && !ends[1].TryGetProperty("moved", out _) && Orders(ends[1], null, null),
                    $"B6 unstarted {action} with bag {bag} has no order, gain, withdrawal or transfer evidence");
            });
        }

        // a received plan's step 1 that was only short is checked again after the fill with its own Count (not what a cover leaves of it)
        Scenario("received first step recheck count", rec =>
        {
            Farm();
            var checkedCounts = new List<int>();
            AIPlanner.TestCheckGoalHook = (d, item, count) =>
            {
                checkedCounts.Add(count);
                if (checkedCounts.Count > 1) return null;
                AIStepShort.Mark();
                return "missing materials";
            };
            AIDetonate.LockedForTest = () =>
            {
                var cur = AIPlanner.Cur.Plan.Current;
                if (cur != null && cur.Do == "take") cur.Covered = 4;
                return false;
            };
            try { SetAnswer(5, new { @do = "take", item = "CopperBar", count = 6, @where = "chest:3,5" }); }
            finally { AIDetonate.LockedForTest = null; AIPlanner.TestCheckGoalHook = null; }
            var first = AIPlanner.Cur.Plan.Current;
            check(first != null && first.Do == "take" && first.Covered == 4 && first.GoalCount == 2 &&
                checkedCounts.SequenceEqual(new[] { 6, 6 }) && AIGoals.Goal.kind == GoalKind.Take && AIGoals.Goal.count == 6,
                $"B6 a short step 1 is rechecked and started with its Count (checked=[{string.Join(",", checkedCounts)}], goal={AIGoals.Goal.kind}/{AIGoals.Goal.count})");
        });

        Scenario("deferred first step", rec =>
        {
            var farm = Farm();
            AITestSwitches.ChestSortActive = true;
            AIDetonate.LockedForTest = () => { AIPlanner.Cur.Plan.Current.ChestSkip = ChestSkipNote.Silent; return false; };
            SetAnswer(5, Store);
            check(AIPlanner.Cur._startCurrent && !AIGoals.Goal.IsReal && farm.ordersBeforeTransfer == null &&
                Orders(Read(rec, "goal_end").Single(), "[7]", "[7]") && Read(rec, "goal_start").Length == 1,
                "B6 deferring a skipped first step ends only the previous goal with its captured order");
        });

        foreach (bool fail in new[] { false, true })
        {
            Scenario(fail ? "exception" : "retained goal", rec =>
            {
                var farm = Farm();
                bool observed = false, interrupted = false;
                AIDetonate.LockedForTest = () =>
                {
                    observed = farm.ordersBeforeTransfer?.SequenceEqual(new[] { 7 }) == true;
                    if (fail) throw new InvalidOperationException("B6 interrupt transfer");
                    return true;
                };
                try { SetAnswer(5, Store); }
                catch (InvalidOperationException e) when (e.Message == "B6 interrupt transfer") { interrupted = true; }
                finally { AIDetonate.LockedForTest = null; }
                check(observed && interrupted == fail && (fail || AIPlanner.Cur._startCurrent) &&
                    ReferenceEquals(farm, AIGoals.Goal) && farm.ordersBeforeTransfer == null && Read(rec, "goal_end").Length == 0,
                    $"B6 a transfer without replacement clears the temporary value on {(fail ? "exception" : "early return")}");
                AIGoals.ClearGoal(new GoalEnd("later", "cancelled"));
                check(Orders(Read(rec, "goal_end").Single(), "[7]", "[]"),
                    "B6 the retained goal's later end reads the actual empty set after the transfer");
            });
        }

        foreach (bool carried in new[] { true, false })
        {
            Scenario($"stop carried={carried}", rec =>
            {
                Farm();
                if (!carried) AIPlanner.SetOrderForTest(AIPlanner.Orders.Find(7), "끝남", "완료함", "done");
                AIBody.StopCommandForTest(w, p);
                var end = Read(rec, "goal_end").Single();
                var orders = Read(rec, "order");
                check(!AIGoals.Goal.IsReal && AIPlanner.Orders.OpenAll().Count == 0 &&
                    end.GetProperty("by").GetString() == "host" && Orders(end, "[7]", carried ? "[7]" : "[]") &&
                    orders.Length == 2 && Changed(orders[0], 7, "받음", "따름") && Changed(orders[1], 7, "따름", carried ? "멈춤" : "끝남"),
                    $"B6 /ai stop captures {(carried ? "[7]" : "[]")} before Disable and writes each changed order id once");
            });
        }

        Scenario("no instruction", rec =>
        {
            SetAnswer(3, Harvest);
            AIBody.StopCommandForTest(w, p);
            check(Read(rec, "order").Length == 0 && Orders(Read(rec, "goal_end").Single(), "[]", "[]"),
                "B6 an autonomous goal has confirmed empty sets at both start and stop");
        });

        Scenario("join end", rec =>
        {
            AIPlanner.Cur.Join.Set();
            Farm();
            AIPlanner.Reset("leave");
            AIPlanner.Reset("reset");
            var orders = Read(rec, "order");
            check(orders.Length == 2 && Changed(orders[1], 7, "따름", "접속끝") && Read(rec, "session_end").Length == 1 &&
                Orders(Read(rec, "goal_end").Single(), null, null),
                "B6 repeated reset closes the instruction once, leaving both order sets unknown on the interrupted run");
        });

        Scenario("load recovery", rec =>
        {
            Farm();
            var reloaded = new ExpRecorder(rec.Dir, rec.World, rec.Char);
            reloaded.Load();
            var end = Read(reloaded, "goal_end").Single();
            check(reloaded.Open == null && end.GetProperty("outcome").GetString() == "unknown" && Orders(end, null, null),
                "B6 load recovery cannot recreate order ids from an interrupted open goal");
        });

        Scenario("chest and maintenance in-view WorkWay guard", rec =>
        {
            AIActLog.ResetBook();
            string src = "llm:" + AIAgent.Cur.Id + "#10";
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.None, "", 0, src, "chest:42,10");
            AIVision.CanSeeHook = (pos, tile) => true;
            AIActLog.FacilityBlocked(w, p, AIGoals.Goal, "상자 화면 안 막힘", (51, 42, 10));
            AIGoals.ClearGoal(new GoalEnd("blocked", "blocked"));

            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Take, ObjectID.CopperOre, "CopperOre", 5, src, "chest:42,10");
            AIVision.CanSeeHook = (pos, tile) => false;
            AIActLog.FacilityBlocked(w, p, AIGoals.Goal, "상자 화면 밖 막힘", (52, 42, 10));
            AIGoals.ClearGoal(new GoalEnd("blocked", "blocked"));

            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, src, "station:SalvageAndRepairStation@-7,-3", -1, -1, "repair", all: true);
            AIVision.CanSeeHook = (pos, tile) => true;
            AIActLog.FacilityBlocked(w, p, AIGoals.Goal, "정비 화면 안 막힘", (63, -7, -3));
            AIGoals.ClearGoal(new GoalEnd("blocked", "blocked"));

            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, src, "station:SalvageAndRepairStation@-7,-3", -1, -1, "repair", all: true);
            AIVision.CanSeeHook = (pos, tile) => false;
            AIActLog.FacilityBlocked(w, p, AIGoals.Goal, "정비 화면 밖 막힘", (64, -7, -3));
            AIGoals.ClearGoal(new GoalEnd("blocked", "blocked"));

            var acts = Read(rec, "act");
            check(acts.Length == 4
                && acts[0].GetProperty("why_code").GetString() == "approach" && !acts[0].GetProperty("state").TryGetProperty("way_id", out _)
                && acts[1].GetProperty("why_code").GetString() == "approach_no_path"
                && acts[1].GetProperty("state").GetProperty("way_id").GetInt32() == 52
                && acts[2].GetProperty("why_code").GetString() == "approach" && !acts[2].GetProperty("state").TryGetProperty("way_id", out _)
                && acts[3].GetProperty("why_code").GetString() == "approach_no_path"
                && acts[3].GetProperty("state").GetProperty("way_id").GetInt32() == 64,
                "in-view chest/maintenance WorkWay downgrades to approach while out-of-view retains approach_no_path");
        });

        Scenario("CraftScriptBlockFromApproach chest integer matching and guards", rec =>
        {
            string src = "llm:" + AIAgent.Cur.Id + "#11";
            AIVision.CanSeeHook = (pos, tile) => false;

            // Matching chest with leading + and 0 coordinates: SetGoal normalizes where via AIInventoryRules.ChestWhere
            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Take, ObjectID.CopperOre, "CopperOre", 5, src, "chest:+042,010");
            check(AIGoals.Goal.where == "chest:42,10", "SetGoal normalizes chest:+042,010 to chest:42,10");
            AIBrain.CraftScriptBlockFromApproach(w, p, 60f, new DestApproachBlock
            {
                AreaId = "craft", Cause = DestApproachCause.Nothing, Why = "지목 상자 접근: 길 없음",
                TargetKey = "chest:42,10", X = 42, Y = 10, WorkWay = (71, 42, 10)
            });

            // byCode = true -> ignored
            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, src, "chest:42,10");
            AIGoals.Goal.byCode = true;
            AIBrain.CraftScriptBlockFromApproach(w, p, 61f, new DestApproachBlock
            {
                AreaId = "craft", Cause = DestApproachCause.Nothing, Why = "지목 상자 접근: 길 없음",
                TargetKey = "chest:42,10", X = 42, Y = 10, WorkWay = (72, 42, 10)
            });

            // explicitWhere = false -> ignored
            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, src, "chest:42,10", -1, -1, explicitWhere: false);
            AIBrain.CraftScriptBlockFromApproach(w, p, 62f, new DestApproachBlock
            {
                AreaId = "craft", Cause = DestApproachCause.Nothing, Why = "지목 상자 접근: 길 없음",
                TargetKey = "chest:42,10", X = 42, Y = 10, WorkWay = (73, 42, 10)
            });

            // WorkWay tile mismatch -> ignored
            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, src, "chest:42,10");
            AIBrain.CraftScriptBlockFromApproach(w, p, 63f, new DestApproachBlock
            {
                AreaId = "craft", Cause = DestApproachCause.Nothing, Why = "지목 상자 접근: 길 없음",
                TargetKey = "chest:42,10", X = 42, Y = 10, WorkWay = (74, 99, 99)
            });

            var acts = Read(rec, "act");
            check(acts.Length == 1
                && acts[0].GetProperty("act").GetString() == "take"
                && acts[0].GetProperty("target").GetProperty("where").GetString() == "chest:42,10"
                && acts[0].GetProperty("state").GetProperty("way_id").GetInt32() == 71,
                "CraftScriptBlockFromApproach records only explicit named chest with matching integer coords and WorkWay");
        });

        Scenario("MaintenanceScriptBlockFromApproach named station and exclusions", rec =>
        {
            string src = "llm:" + AIAgent.Cur.Id + "#12";
            const string repairAt = "station:SalvageAndRepairStation@-7,-3";
            AIVision.CanSeeHook = (pos, tile) => false;

            // Matching named repair station
            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, src, repairAt, -1, -1, "repair", all: true);
            AIBrain.MaintenanceScriptBlockFromApproach(w, p, 70f, new DestApproachBlock
            {
                AreaId = "maintenance", Cause = DestApproachCause.Nothing, Why = "정비 시설 접근: 길 없음",
                TargetKey = repairAt, X = -7, Y = -3, StationId = "SalvageAndRepairStation", WorkWay = (81, -7, -3)
            });

            // Salvage stage-2 where original Goal.where was omitted (not explicit) -> excluded
            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperMiningPick, "CopperMiningPick", 1, src, null, -1, 4, "salvage");
            AIBrain.MaintenanceScriptBlockFromApproach(w, p, 71f, new DestApproachBlock
            {
                AreaId = "maintenance", Cause = DestApproachCause.Nothing, Why = "정비 시설 접근: 길 없음",
                TargetKey = repairAt, X = -7, Y = -3, StationId = "SalvageAndRepairStation", WorkWay = (82, -7, -3)
            });

            // Recover mode -> excluded
            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperSword, "CopperSword", 1, src, "station:UpgradeForge@3,4", -1, 0, "recover");
            AIBrain.MaintenanceScriptBlockFromApproach(w, p, 72f, new DestApproachBlock
            {
                AreaId = "maintenance", Cause = DestApproachCause.Nothing, Why = "정비 시설 접근: 길 없음",
                TargetKey = "station:UpgradeForge@3,4", X = 3, Y = 4, StationId = "UpgradeForge", WorkWay = (83, 3, 4)
            });

            var acts = Read(rec, "act");
            check(acts.Length == 1
                && acts[0].GetProperty("act").GetString() == "maintain.repair"
                && acts[0].GetProperty("item").GetString() == ""
                && acts[0].GetProperty("target").GetProperty("where").GetString() == repairAt
                && acts[0].GetProperty("state").GetProperty("way_id").GetInt32() == 81,
                "MaintenanceScriptBlockFromApproach records named station only and excludes unpinned salvage/recover");
        });

        Scenario("ChestOk run binding and late confirmation isolation", rec =>
        {
            string src = "llm:" + AIAgent.Cur.Id + "#13";
            // No open run -> CurrentOpenRunId is empty, ChestOk is a no-op
            check(AIExperience.CurrentOpenRunId() == "", "no open run yields empty run id");
            AIExperience.ChestOk("", "take", "CopperOre", new int2(42, 10));

            // Normal run + goal_continue keeps same run id
            AIGoals.SetGoal(w, p, GoalKind.Take, ObjectID.CopperOre, "CopperOre", 5, src, "chest:42,10");
            string run1 = AIExperience.CurrentOpenRunId();
            AIExperience.ChestOk(run1, "take", "CopperOre", new int2(42, 10));
            // Same key goal_continue keeps open run id
            AIGoals.SetGoal(w, p, GoalKind.Take, ObjectID.CopperOre, "CopperOre", 3, "llm:" + AIAgent.Cur.Id + "#14", "chest:10,20");
            string run1Cont = AIExperience.CurrentOpenRunId();
            AIExperience.ChestOk(run1Cont, "take", "CopperOre", new int2(10, 20));
            // Switching to a different goal opens a new run; late ChestOk from run1 must NOT leak into run2
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, "llm:" + AIAgent.Cur.Id + "#15", "chest:99,99");
            string run2 = AIExperience.CurrentOpenRunId();
            AIExperience.ChestOk(run1, "take", "CopperOre", new int2(42, 10));
            AITestSwitches.ActLog = false;
            try { AIExperience.ChestOk(run2, "store", "Wood", new int2(99, 99)); }
            finally { AITestSwitches.ActLog = true; }
            AIGoals.ClearGoal(new GoalEnd("done", "completed"));

            var ends = Read(rec, "goal_end");
            check(run1 != "" && run1 == run1Cont && run2 != "" && run2 != run1
                && ends.Length == 2
                && ends[0].GetProperty("acts").GetArrayLength() == 2
                && !ends[1].TryGetProperty("acts", out _),
                "ChestOk binds to posted run across goal_continue and blocks late attribution into a new run");
        });

        Scenario("maintenance single confirmation points via ObservePending/ObserveSalvage (repair, salvage, upgrade, recover)", rec =>
        {
            string src = "llm:" + AIAgent.Cur.Id + "#16";
            const string repWhere = "station:SalvageAndRepairStation@-7,-3";
            const string upgWhere = "station:UpgradeForge@3,4";

            // 1. Repair via real ObservePending -> ConfirmRepair -> RecordRepairConfirmed (queue wait -> 0, ready -> 1, duplicate -> 0)
            AIExperience.FacilityOkCallCount = 0;
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.IronPick, "IronPick", 1, src, repWhere, -1, 4, "repair");
            int repRev = AIGoals.GoalRevision;
            AIMaintenance.SeedRepairGoalForTest(w, p, repRev);
            var repReq = new MaintenanceRequest
            {
                Mode = "repair", Where = repWhere, SourceSlot = 4,
                BeforeItem = new ContainedObjectsBuffer { objectID = ObjectID.IronPick, amount = 50, maxDurability = 100 },
                ExpectedAmount = 100
            };
            var repPending = new AIMaintenance.Pending { Run = 101, Posted = true, PostedKind = "craft", PostedRev = repRev, Request = repReq, Current = repReq.BeforeItem };
            AIInventory.TestSlots[(p, 4)] = new ContainedObjectsBuffer { objectID = ObjectID.IronPick, amount = 100, maxDurability = 100 };
            AIMaintenance.SeedRepairForTest(w, p, repPending);
            AIMaintenance.QueueReadyResult = "wait";
            AIMaintenance.RunObservePendingForTest(w, p);
            bool repairHeldWhileQueued = AIExperience.FacilityOkCallCount == 0 && AIMaintenance.HasRepairForTest;
            AIMaintenance.QueueReadyResult = null;
            AIMaintenance.RunObservePendingForTest(w, p);
            bool repairSettledOnce = AIExperience.FacilityOkCallCount == 1 && !AIMaintenance.HasRepairForTest;
            // Duplicate ConfirmRepair (e.g. skill/observer race on same run) must not emit a second FacilityOk
            AIMaintenance.RunConfirmRepairForTest(w, p, repPending, out _);
            bool repairNoDup = AIExperience.FacilityOkCallCount == 1;
            AIGoals.ClearGoal(new GoalEnd("repaired", "completed"));

            // 2. Salvage via real ObservePending -> ObserveSalvage -> SettleSalvage (running skill skipped, interrupted -> 1, second observe -> 0)
            AIExperience.FacilityOkCallCount = 0;
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperMiningPick, "CopperMiningPick", 1, src, repWhere, -1, 5, "salvage");
            var salvGoal = AIGoals.Goal;
            var salvReq = new MaintenanceRequest { Mode = "salvage", Where = repWhere, SourceSlot = 5, InputSlot = 0, BeforeItem = new ContainedObjectsBuffer { objectID = ObjectID.CopperMiningPick, amount = 10 } };
            var salvPending = new AIMaintenance.Pending { Run = 201, Posted = true, PostedKind = "salvage", PostedRev = AIGoals.GoalRevision, Request = salvReq, Current = salvReq.BeforeItem };
            AIMaintenance.ConfirmSalvageDoneResult = true;
            AIMaintenance.QueueReadyResult = null;
            AIMaintenance.SeedSalvageForTest(w, p, salvPending);
            AIMaintenance.SeedSalvageEndedForTest(w, p, salvGoal, 0);
            AIBody.Current = new SalvageSkill { Status = SkillStatus.Running, PendingRun = 201 };
            AIMaintenance.RunObservePendingForTest(w, p);
            bool salvageSkippedWhileRunning = AIExperience.FacilityOkCallCount == 0 && AIMaintenance.HasSalvageForTest;
            AIBody.Current = null; // skill interrupted -> late observer settles once
            AIMaintenance.RunObservePendingForTest(w, p);
            bool salvageSettledOnce = AIExperience.FacilityOkCallCount == 1 && !AIMaintenance.HasSalvageForTest;
            AIMaintenance.RunObservePendingForTest(w, p); // second tick -> no duplicate
            bool salvageNoDup = AIExperience.FacilityOkCallCount == 1;
            AIGoals.ClearGoal(new GoalEnd("salvaged", "completed"));

            // Late salvage after goal changed -> ObservePending -> ObserveSalvage settles old record with 0 acts on new goal
            AIExperience.FacilityOkCallCount = 0;
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperMiningPick, "CopperMiningPick", 1, src, repWhere, -1, 6, "salvage");
            var lateSalvPending = new AIMaintenance.Pending { Run = 202, Posted = true, PostedKind = "salvage", PostedRev = AIGoals.GoalRevision - 1, Request = salvReq, Current = salvReq.BeforeItem };
            AIMaintenance.SeedSalvageForTest(w, p, lateSalvPending);
            AIMaintenance.SeedSalvageEndedForTest(w, p, salvGoal, 0); // old goal
            AIMaintenance.RunObservePendingForTest(w, p);
            bool lateGoalChangeZero = AIExperience.FacilityOkCallCount == 0 && !AIMaintenance.HasSalvageForTest;
            // Unconfirmed salvage on current goal -> 0 acts
            var unconfSalvPending = new AIMaintenance.Pending { Run = 203, Posted = true, PostedKind = "salvage", PostedRev = AIGoals.GoalRevision, Request = salvReq, Current = salvReq.BeforeItem };
            AIMaintenance.ConfirmSalvageDoneResult = false;
            AIMaintenance.SeedSalvageForTest(w, p, unconfSalvPending);
            AIMaintenance.SeedSalvageEndedForTest(w, p, AIGoals.Goal, 0);
            AIMaintenance.RunObservePendingForTest(w, p);
            AIMaintenance.ConfirmSalvageDoneResult = true;
            bool unconfZero = AIExperience.FacilityOkCallCount == 0;
            AIGoals.ClearGoal(new GoalEnd("done", "completed"));

            // 3. Upgrade via real AILife.ForGoal -> Starting -> Ended (Branch == "maintenance")
            AIExperience.FacilityOkCallCount = 0;
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperSword, "CopperSword", 1, src, upgWhere, -1, 2, "upgrade");
            var upgSel = AILife.ForGoal(AIGoals.Goal);
            check(upgSel.Branch == "maintenance" && upgSel.Mode == "upgrade" && upgSel.Where == upgWhere, "AILife.ForGoal binds maintenance branch");
            var upgSkill = new MaintUpgradeSkill("maintain:upgrade:1") { Run = 1, Status = SkillStatus.Done, ConfirmedWork = 1 };
            AILife.Starting(new AICandidate { life = upgSel, itemId = ObjectID.CopperSword }, upgSkill);
            AILife.Ended(upgSkill);
            bool upgradeOnce = AIExperience.FacilityOkCallCount == 1;
            AIGoals.ClearGoal(new GoalEnd("upgraded", "completed"));

            // 4. Recover via real AILife.ForGoal -> Starting -> Ended -> excluded (0 acts)
            AIExperience.FacilityOkCallCount = 0;
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperSword, "CopperSword", 1, src, upgWhere, -1, 2, "recover");
            var recSel = AILife.ForGoal(AIGoals.Goal);
            var recSkill = new MaintUpgradeSkill("maintain:recover:1") { Run = 2, Status = SkillStatus.Done, ConfirmedWork = 1 };
            AILife.Starting(new AICandidate { life = recSel, itemId = ObjectID.CopperSword }, recSkill);
            AILife.Ended(recSkill);
            bool recoverZero = AIExperience.FacilityOkCallCount == 0;
            AIGoals.ClearGoal(new GoalEnd("recovered", "completed"));

            var ends = Read(rec, "goal_end");
            check(repairHeldWhileQueued && repairSettledOnce && repairNoDup
                && salvageSkippedWhileRunning && salvageSettledOnce && salvageNoDup
                && lateGoalChangeZero && unconfZero && upgradeOnce && recoverZero
                && ends.Length == 5
                && ends[0].GetProperty("acts")[0].GetProperty("act").GetString() == "maintain.repair"
                && ends[0].GetProperty("acts")[0].GetProperty("ok").GetInt32() == 1
                && ends[1].GetProperty("acts")[0].GetProperty("act").GetString() == "maintain.salvage"
                && ends[1].GetProperty("acts")[0].GetProperty("ok").GetInt32() == 1
                && !ends[2].TryGetProperty("acts", out _)
                && ends[3].GetProperty("acts")[0].GetProperty("act").GetString() == "maintain.upgrade"
                && ends[3].GetProperty("acts")[0].GetProperty("where").GetString() == upgWhere
                && ends[3].GetProperty("acts")[0].GetProperty("ok").GetInt32() == 1
                && !ends[4].TryGetProperty("acts", out _),
                "maintenance observers & single confirmation points record FacilityOk exactly once for repair/salvage/upgrade and 0 for queued/running/duplicate/late/unconfirmed/recover");
        });

        Scenario("a reinforcement interrupted after its request ends its goal through the real pin and completion", rec =>
        {
            const string where = "station:SalvageAndRepairStation@-7,-3";
            var me = new Unity.Entities.Entity { Index = 9 };   // OnGoalSet takes no null entity, which Harness.Player is
            ContainedObjectsBuffer Sword(int amount) => new ContainedObjectsBuffer { objectID = ObjectID.CopperSword, amount = amount, maxDurability = 100 };
            AIMaintenance.Pending Posted(long run, int before)
                => new AIMaintenance.Pending
                {
                    Run = run, Posted = true, PostedKind = "craft", PostedRev = AIGoals.GoalRevision, Current = Sword(before),
                    Request = new MaintenanceRequest { Mode = "reinforce", Where = where, SourceSlot = 4, BeforeItem = Sword(before), ExpectedAmount = 200 },
                };
            AIExperience.FacilityOkCallCount = 0; AIBase.ButtonChestNotes = 0; AIBody.Current = null;
            AIInventory.TestSlots[(me, 4)] = Sword(100);
            AIGoals.SetGoal(w, me, GoalKind.Maintenance, ObjectID.CopperSword, "CopperSword", 1, "llm:" + AIAgent.Cur.Id + "#17", where, -1, 4, "reinforce");
            AIMaintenance.ProductionOnGoalSet(w, me, AIGoals.Goal);
            bool openAtStart = !AIMaintenance.ProductionGoalDone(w, me, out _);

            // no skill runs: the posted request is waited for, then seen by the observer — a little worn already, paid partly from a chest
            var fromChest = Posted(401, 100);
            fromChest.NearBefore[ObjectID.CopperBar] = 6;
            AIMaintenance.SeedRepairForTest(w, me, fromChest);
            AIMaintenance.QueueReadyResult = "wait";
            AIMaintenance.RunObservePendingForTest(w, me);
            bool heldWhileQueued = AIMaintenance.HasRepairForTest && !AIMaintenance.ProductionGoalDone(w, me, out _) && AIBase.ButtonChestNotes == 0;
            AIInventory.TestSlots[(me, 4)] = Sword(188);
            AIMaintenance.QueueReadyResult = null;
            AIMaintenance.RunObservePendingForTest(w, me);
            bool done = AIMaintenance.ProductionGoalDone(w, me, out var fact) && fact.Kind == MaintenanceDoneKind.SingleRepairDone;
            check(openAtStart && heldWhileQueued && done && !AIMaintenance.HasRepairForTest && AIBase.ButtonChestNotes == 1 && AIExperience.FacilityOkCallCount == 1
                && AIMaintenance.LastResultFactForTest?.Reinforce == true && AIMaintenance.LastResultFactForTest.Confirmed,
                "an interrupted reinforcement is confirmed by the observer and completes its goal; the chests it drew from are read again");
            AIGoals.ClearGoal(new GoalEnd("reinforced", "completed"));

            // the request was processed without effect: the goal stays open, and a bag-paid request reads no chest again
            AIInventory.TestSlots[(me, 4)] = Sword(100);
            AIGoals.SetGoal(w, me, GoalKind.Maintenance, ObjectID.CopperSword, "CopperSword", 1, "llm:" + AIAgent.Cur.Id + "#18", where, -1, 4, "reinforce");
            AIMaintenance.ProductionOnGoalSet(w, me, AIGoals.Goal);
            AIMaintenance.SeedRepairForTest(w, me, Posted(402, 100));
            AIMaintenance.RunObservePendingForTest(w, me);
            check(!AIMaintenance.ProductionGoalDone(w, me, out _) && !AIMaintenance.HasRepairForTest && AIBase.ButtonChestNotes == 1 && AIExperience.FacilityOkCallCount == 1,
                "a reinforcement whose durability did not rise leaves its goal open");
            AIGoals.ClearGoal(new GoalEnd("stopped", "cancelled"));

            var ends = Read(rec, "goal_end");
            check(ends.Length == 2 && ends[0].GetProperty("acts")[0].GetProperty("act").GetString() == "maintain.reinforce"
                && ends[0].GetProperty("acts")[0].GetProperty("ok").GetInt32() == 1 && !ends[1].TryGetProperty("acts", out _),
                "the reinforcement is remembered as its own act, once");
        });

        Scenario("a repair or a reinforcement is confirmed at the slot its piece is in now", rec =>
        {
            var me = new Unity.Entities.Entity { Index = 9 };
            ContainedObjectsBuffer Sword(int amount) => new ContainedObjectsBuffer { objectID = ObjectID.CopperSword, amount = amount, maxDurability = 100 };
            AIBody.Current = null; AIMaintenance.QueueReadyResult = null;
            long run = 501;
            bool Confirmed(string mode, int now, bool pinned)
            {
                AIInventory.TestSlots.Clear();
                AIInventory.TestSlots[(me, 14)] = Sword(40);
                AIGoals.SetGoal(w, me, GoalKind.Maintenance, ObjectID.CopperSword, "CopperSword", 1, "llm:" + AIAgent.Cur.Id + "#" + run, "station:SalvageAndRepairStation@-7,-3", -1, 14, mode);
                AIMaintenance.ProductionOnGoalSet(w, me, AIGoals.Goal);
                var pin = new SlotPin(14, "CopperSword", 0, (int)ObjectID.CopperSword);
                AIMaintenance.SeedRepairForTest(w, me, new AIMaintenance.Pending
                {
                    Run = run++, Posted = true, PostedKind = "craft", PostedRev = AIGoals.GoalRevision, Current = Sword(40),
                    Request = new MaintenanceRequest { Mode = mode, Where = "station:SalvageAndRepairStation@-7,-3", SourceSlot = 14, Pin = pinned ? pin : null, BeforeItem = Sword(40), ExpectedAmount = AIMaintenanceRules.TargetAmount(mode, 100) },
                });
                // the piece goes to the hotbar in a fight before the observer looks; another item comes to its slot
                AIInventory.TestSlots[(me, 2)] = Sword(now); AIInventory.TestSlots[(me, 14)] = new ContainedObjectsBuffer { objectID = ObjectID.IronPick, amount = 100, maxDurability = 100 };
                pin.Back(2);
                AIMaintenance.RunObservePendingForTest(w, me);
                bool done = AIMaintenance.LastResultFactForTest?.Confirmed == true && AIMaintenance.ProductionGoalDone(w, me, out _);
                AIGoals.ClearGoal(new GoalEnd("looked", "completed"));
                return done;
            }
            check(Confirmed("reinforce", 200, true) && Confirmed("repair", 100, true) && !Confirmed("reinforce", 200, false),
                "the late confirmation reads the slot the pin followed the piece to; with no pin, the slot of the request");
        });

        Scenario("batch salvage SettleSalvage 2-slot continuation and unconfirmed partial close", rec =>
        {
            const string repWhere = "station:SalvageAndRepairStation@3,4";
            string src = "llm:" + AIAgent.Cur.Id + "#89";
            AIExperience.FacilityOkCallCount = 0;
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, src, repWhere, -1, -1, "salvage", slots: new[] { 10, 11 });
            var batchGoal = AIGoals.Goal;
            int batchRev = AIGoals.GoalRevision;
            var batchSg = new GoalSalvageState { GoalRev = batchRev, FromUnused = false, TargetCount = 2 };
            batchSg.Queue.Add(new SalvageBatchPin(10, "CopperMiningPick", new InventoryStamp(1, 0, 10, 10, 1, false)));
            batchSg.Queue.Add(new SalvageBatchPin(11, "CopperSword", new InventoryStamp(2, 0, 11, 10, 1, false)));
            AIMaintenance.SeedSalvageGoalForTest(w, p, batchSg);
            var batchReq1 = new MaintenanceRequest { Mode = "salvage", Where = repWhere, SourceSlot = 10, InputSlot = 0, BeforeItem = new ContainedObjectsBuffer { objectID = ObjectID.CopperMiningPick, amount = 10 } };
            var batchPend1 = new AIMaintenance.Pending { Run = 301, Posted = true, PostedKind = "salvage", PostedRev = batchRev, Request = batchReq1, Current = batchReq1.BeforeItem };
            AIMaintenance.ConfirmSalvageDoneResult = true;
            bool b1Done = AIMaintenance.RunSettleSalvageForTest(w, p, batchPend1, batchGoal, out _, 301);
            bool b1Continues = b1Done && !batchSg.IsCompleted && batchSg.Cursor == 1 && AIMaintenance.SalvageEndedStageForTest(w, p) == -1 && AIExperience.FacilityOkCallCount == 1;
            var batchReq2 = new MaintenanceRequest { Mode = "salvage", Where = repWhere, SourceSlot = 11, InputSlot = 0, BeforeItem = new ContainedObjectsBuffer { objectID = ObjectID.CopperSword, amount = 10 } };
            var batchPend2 = new AIMaintenance.Pending { Run = 302, Posted = true, PostedKind = "salvage", PostedRev = batchRev, Request = batchReq2, Current = batchReq2.BeforeItem };
            bool b2Done = AIMaintenance.RunSettleSalvageForTest(w, p, batchPend2, batchGoal, out _, 302);
            bool b2Completes = b2Done && batchSg.IsCompleted && AIMaintenance.SalvageEndedStageForTest(w, p) == 1 && AIExperience.FacilityOkCallCount == 2;
            var batchSg2 = new GoalSalvageState { GoalRev = batchRev, FromUnused = false, TargetCount = 2 };
            batchSg2.Queue.Add(new SalvageBatchPin(10, "CopperMiningPick", new InventoryStamp(1, 0, 10, 10, 1, false)));
            batchSg2.Queue.Add(new SalvageBatchPin(11, "CopperSword", new InventoryStamp(2, 0, 11, 10, 1, false)));
            AIMaintenance.SeedSalvageGoalForTest(w, p, batchSg2);
            AIMaintenance.RunSettleSalvageForTest(w, p, new AIMaintenance.Pending { Run = 303, Posted = true, PostedKind = "salvage", PostedRev = batchRev, Request = batchReq1, Current = batchReq1.BeforeItem }, batchGoal, out _, 303);
            AIMaintenance.ConfirmSalvageDoneResult = false;
            bool b2Unconf = !AIMaintenance.RunSettleSalvageForTest(w, p, new AIMaintenance.Pending { Run = 304, Posted = true, PostedKind = "salvage", PostedRev = batchRev, Request = batchReq2, Current = batchReq2.BeforeItem }, batchGoal, out _, 304);
            AIMaintenance.ConfirmSalvageDoneResult = true;
            bool b2UnconfCloses = b2Unconf && !batchSg2.IsCompleted && AIMaintenance.SalvageEndedStageForTest(w, p) == 2 && AIMaintenance.SalvageEndedFactForTest(w, p).Contains("1개 분해 완료");
            check(b1Continues && b2Completes && b2UnconfCloses, "batch salvage SettleSalvage: 1st confirmed continues (SalvageEnded cleared), 2nd confirmed completes (Stage==1), unconfirmed closes (Stage==2) with partial summary");
            AIMaintenance.SeedSalvageGoalForTest(w, p, null);
            AIGoals.ClearGoal(new GoalEnd("done", "completed"));
        });

        Scenario("B1 Q1 first NoPath and live follow-up", rec =>
        {
            AIActLog.ResetBook();
            const string furnace = "station:Furnace@3,-7";
            AIReportGather.LiveNoPathsForTest = new List<(int id, int x, int y)> { (42, 3, -7) };
            // 1) First NoPath
            AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#10", furnace, -1, -1, mode: "put");
            AIBrain.CraftScriptBlockFromApproach(w, p, 60f, new DestApproachBlock
            {
                AreaId = "smelt", Cause = DestApproachCause.Nothing,
                Why = "가공 시설 접근: 아는 길 없음. " + AIFacilityNoPath.JudgedLine,
                TargetKey = furnace, X = 3, Y = -7, WorkWay = (42, 3, -7), NoPathJudged = true,
            });
            var acts1 = Events(rec).Where(e => e.GetProperty("kind").GetString() == "act").ToArray();
            long firstId = acts1.Single().GetProperty("id").GetInt64();
            var firstEnd = AIPlanner.LastEndForTest;
            var snap1 = AIExperience.SnapshotFailRefs(AIReportGather.LiveNoPathsForTest);
            var gf1 = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 61f, Unix = 1000, Real = false, By = "none", LastEnd = firstEnd }, snap1);
            string b1 = BridgeRendered(gf1);
            check(firstId > 0 && acts1[0].GetProperty("d").GetProperty("why_code").GetString() == "approach_no_path"
                && firstEnd.DirectFailActId == firstId && b1.Contains($"\"fail_refs\":[{{\"id\":{firstId}}}]"),
                "B1 Q1 first NoPath attributes positive act id into last.fail_refs");

            // 2) Follow-up direct walk / ordinary approach (WorkWay=default, NoPathJudged=false)
            AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#11", furnace, -1, -1, mode: "put");
            AIBrain.CraftScriptBlockFromApproach(w, p, 65f, new DestApproachBlock
            {
                AreaId = "smelt", Cause = DestApproachCause.Nothing,
                Why = "선택한 시설로 가지 못함",
                TargetKey = furnace, X = 3, Y = -7, WorkWay = default, NoPathJudged = false,
            });
            var acts2 = Events(rec).Where(e => e.GetProperty("kind").GetString() == "act").ToArray();
            var followEnd = AIPlanner.LastEndForTest;
            var gfFollowLive = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 66f, Unix = 1005, Real = false, By = "none", LastEnd = followEnd }, snap1);
            string whyLive = AIStepResult.WhyEnded(gfFollowLive.LastEnd, 1005);
            string bFollowLive = BridgeRendered(gfFollowLive);
            var gfFollowRel = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 66f, Unix = 1005, Real = false, By = "none", LastEnd = followEnd },
                AIExperience.SnapshotFailRefs(new List<(int id, int x, int y)>()));
            string whyRel = AIStepResult.WhyEnded(gfFollowRel.LastEnd, 1005);
            string bFollowRel = BridgeRendered(gfFollowRel);
            check(acts2.Length == 2 && acts2[1].GetProperty("d").GetProperty("why_code").GetString() == "approach"
                && whyLive.Contains("선택한 시설로 가지 못함") && whyLive.Contains(AIFacilityNoPath.StillLiveLine)
                && bFollowLive.Contains($"\"fail_refs\":[{{\"id\":{firstId}}}]")
                && !whyRel.Contains(AIFacilityNoPath.StillLiveLine) && !bFollowRel.Contains("\"fail_refs\""),
                "B1 Q1 follow-up keeps ordinary approach, appends StillLiveLine + original NoPath fail_refs when live, omits both when released");

            // 3) FacilityOk clears live NoPath link
            AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#12", furnace, -1, -1, mode: "take");
            AIExperience.FacilityOk(AIGoals.Goal, "take", "CopperBar", furnace);
            AIGoals.ClearGoal(new GoalEnd("ok", "completed"));
            AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#13", furnace, -1, -1, mode: "put");
            AIBrain.CraftScriptBlockFromApproach(w, p, 70f, new DestApproachBlock
            {
                AreaId = "smelt", Cause = DestApproachCause.Nothing, Why = "선택한 시설로 가지 못함",
                TargetKey = furnace, X = 3, Y = -7, WorkWay = default, NoPathJudged = false,
            });
            var gfAfterOk = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 71f, Unix = 1010, Real = false, By = "none", LastEnd = AIPlanner.LastEndForTest }, snap1);
            check(!AIStepResult.WhyEnded(gfAfterOk.LastEnd, 1010).Contains(AIFacilityNoPath.StillLiveLine)
                && !BridgeRendered(gfAfterOk).Contains("\"fail_refs\""),
                "B1 Q1 FacilityOk at same where clears live NoPath link");
        });

        Scenario("B1 N12' actlog off and act -1 cap", rec =>
        {
            AIActLog.ResetBook();
            const string furnace = "station:Furnace@6,-7";
            AIReportGather.LiveNoPathsForTest = new List<(int id, int x, int y)> { (42, 6, -7), (43, 6, -7) };
            // Branch A: AITestSwitches.ActLog = false
            AITestSwitches.ActLog = false;
            try
            {
                AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#20", furnace, -1, -1, mode: "put");
                AIBrain.CraftScriptBlockFromApproach(w, p, 80f, new DestApproachBlock
                {
                    AreaId = "smelt", Cause = DestApproachCause.Nothing, Why = "길 없음. " + AIFacilityNoPath.JudgedLine,
                    TargetKey = furnace, X = 6, Y = -7, WorkWay = (42, 6, -7), NoPathJudged = true,
                });
                AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#21", furnace, -1, -1, mode: "put");
                AIBrain.CraftScriptBlockFromApproach(w, p, 82f, new DestApproachBlock
                {
                    AreaId = "smelt", Cause = DestApproachCause.Nothing, Why = "선택한 시설로 가지 못함",
                    TargetKey = furnace, X = 6, Y = -7, WorkWay = default, NoPathJudged = false,
                });
                var snap = AIExperience.SnapshotFailRefs(AIReportGather.LiveNoPathsForTest);
                var gf = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 83f, Unix = 1020, Real = false, By = "none", LastEnd = AIPlanner.LastEndForTest }, snap);
                bool offShowsReasonNoRef = Read(rec, "act").Length == 0
                    && AIStepResult.WhyEnded(gf.LastEnd, 1020).Contains(AIFacilityNoPath.StillLiveLine)
                    && !BridgeRendered(gf).Contains("\"fail_refs\"");
                // FacilityOk while ActLog=false still clears live link
                AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#22", furnace, -1, -1, mode: "take");
                AIExperience.FacilityOk(AIGoals.Goal, "take", "CopperBar", furnace);
                AIGoals.ClearGoal(new GoalEnd("ok", "completed"));
                AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#23", furnace, -1, -1, mode: "put");
                AIBrain.CraftScriptBlockFromApproach(w, p, 85f, new DestApproachBlock
                {
                    AreaId = "smelt", Cause = DestApproachCause.Nothing, Why = "선택한 시설로 가지 못함",
                    TargetKey = furnace, X = 6, Y = -7, WorkWay = default, NoPathJudged = false,
                });
                var gfAfterOffOk = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 86f, Unix = 1025, Real = false, By = "none", LastEnd = AIPlanner.LastEndForTest }, snap);
                check(offShowsReasonNoRef && !AIStepResult.WhyEnded(gfAfterOffOk.LastEnd, 1025).Contains(AIFacilityNoPath.StillLiveLine),
                    "B1 N12' branch A (ActLog=false): follow-up still renders StillLiveLine without fail_refs, and FacilityOk clears it");
            }
            finally { AITestSwitches.ActLog = true; }

            // Branch B: ActLog=true but Act() returns -1 because MaxActs cap is exceeded
            AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#24", furnace, -1, -1, mode: "put");
            string openRun = rec.Open.run;
            for (int i = 0; i < AIActFact.MaxActs; i++)
                AIExperience.Act(w, p, openRun, new AIActFact { Act = "farm.plant", Item = "SeedA", Where = "farm", TargetType = "tile", WhyCode = "no_change" });
            AIBrain.CraftScriptBlockFromApproach(w, p, 90f, new DestApproachBlock
            {
                AreaId = "smelt", Cause = DestApproachCause.Nothing, Why = "길 없음. " + AIFacilityNoPath.JudgedLine,
                TargetKey = furnace, X = 6, Y = -7, WorkWay = (43, 6, -7), NoPathJudged = true,
            });
            AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#25", furnace, -1, -1, mode: "put");
            AIBrain.CraftScriptBlockFromApproach(w, p, 92f, new DestApproachBlock
            {
                AreaId = "smelt", Cause = DestApproachCause.Nothing, Why = "선택한 시설로 가지 못함",
                TargetKey = furnace, X = 6, Y = -7, WorkWay = default, NoPathJudged = false,
            });
            var snapCap = AIExperience.SnapshotFailRefs(AIReportGather.LiveNoPathsForTest);
            var gfCap = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 93f, Unix = 1030, Real = false, By = "none", LastEnd = AIPlanner.LastEndForTest }, snapCap);
            check(AIStepResult.WhyEnded(gfCap.LastEnd, 1030).Contains(AIFacilityNoPath.StillLiveLine)
                && !BridgeRendered(gfCap).Contains("\"fail_refs\""),
                "B1 N12' branch B (Act()=-1 cap exceeded): follow-up still renders StillLiveLine without fail_refs");
        });

        Scenario("B1 Q1 OnReset same-world rejoin keeps live facilityNoPaths", rec =>
        {
            AIActLog.ResetBook();
            const string furnace = "station:Furnace@8,-7";
            AIReportGather.LiveNoPathsForTest = new List<(int id, int x, int y)> { (88, 8, -7) };
            AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#28", furnace, -1, -1, mode: "put");
            AIBrain.CraftScriptBlockFromApproach(w, p, 86f, new DestApproachBlock
            {
                AreaId = "smelt", Cause = DestApproachCause.Nothing, Why = "길 없음. " + AIFacilityNoPath.JudgedLine,
                TargetKey = furnace, X = 8, Y = -7, WorkWay = (88, 8, -7), NoPathJudged = true,
            });
            var acts = Events(rec).Where(e => e.GetProperty("kind").GetString() == "act").ToArray();
            long origId = acts.Length == 1 ? acts[0].GetProperty("id").GetInt64() : -1;
            // Same-process OnReset (e.g. /ai off -> /ai on or reconnect to same world) preserves facilityNoPaths
            AIExperience.OnReset("reset", 1, null, true);
            string prevWorld = AIPlayerSpikeMod.WorldId;
            // Transient empty WorldId during disconnect must not wipe tracked world
            AIPlayerSpikeMod.WorldId = "";
            AIExperience.SnapshotFailRefs(AIReportGather.LiveNoPathsForTest);
            AIPlayerSpikeMod.WorldId = prevWorld;
            AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "CopperBar", 1, "llm:" + AIAgent.Cur.Id + "#29", furnace, -1, -1, mode: "put");
            AIBrain.CraftScriptBlockFromApproach(w, p, 88f, new DestApproachBlock
            {
                AreaId = "smelt", Cause = DestApproachCause.Nothing, Why = "선택한 시설로 가지 못함",
                TargetKey = furnace, X = 8, Y = -7, WorkWay = default, NoPathJudged = false,
            });
            var snapSame = AIExperience.SnapshotFailRefs(AIReportGather.LiveNoPathsForTest);
            var gfSame = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 89f, Unix = 1035, Real = false, By = "none", LastEnd = AIPlanner.LastEndForTest }, snapSame);
            bool keptOnRejoin = origId > 0
                && AIStepResult.WhyEnded(gfSame.LastEnd, 1035).Contains(AIFacilityNoPath.StillLiveLine)
                && BridgeRendered(gfSame).Contains($"\"fail_refs\":[{{\"id\":{origId}}}]");
            // Switching to another world clears the previous world's facilityNoPaths
            AIPlayerSpikeMod.WorldId = "other-world-rejoin";
            bool clearedOnOtherWorld = !AIExperience.TryFindLiveFacilityNoPath(AIGoals.Goal, w, p, 90f, out _);
            AIPlayerSpikeMod.WorldId = prevWorld;
            check(keptOnRejoin && clearedOnOtherWorld,
                "B1 Q1 OnReset->same-world rejoin keeps live facilityNoPaths reason and act id; world change clears it");
        });

        Scenario("B1 farm real Hold -> FlushRunning attribution and ExecBlocked negative", rec =>
        {
            AIActLog.ResetBook();
            var fakeSkill = new ProbeSkill("FarmTest");
            // 1. Negative: held tile failure (3,4) flushed during ClearGoal/GoalEnding when EndBlocked ends for an unrelated reason ("씨앗 부족")
            AIGoals.SetGoal(w, p, GoalKind.Farm, ObjectID.HeartBerrySeed, "HeartBerrySeed", 5, "llm:" + AIAgent.Cur.Id + "#30", "farm", -1, -1, mode: "plant");
            AIActLog.Hold(w, p, fakeSkill, new AIActFact
            {
                Act = "farm.plant", Item = "HeartBerrySeed", StepItem = "HeartBerrySeed",
                TargetType = "tile", Where = "farm", HasTile = true, X = 3, Y = 4,
                Why = "땅이 맞지 않아 못 심음", WhyCode = "ground_mismatch",
            });
            // EndBlocked captures FailToken -> ClearGoal -> GoalEnding -> real AIActLog.FlushRunning writes held tile act
            AIGoals.EndBlocked(w, p, 95f, "씨앗 부족");
            var acts1 = Events(rec).Where(e => e.GetProperty("kind").GetString() == "act").ToArray();
            long flushedTileId = acts1.Length == 1 ? acts1[0].GetProperty("id").GetInt64() : -1;
            var end1 = AIPlanner.LastEndForTest;
            var snap1 = AIExperience.SnapshotFailRefs(null);
            var gf1 = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 96f, Unix = 1040, Real = false, By = "none", LastEnd = end1 }, snap1);
            string bridge1 = BridgeRendered(gf1);
            bool unrelatedExcludesTile = flushedTileId > 0 && end1 != null && end1.FailToken > 0 && !bridge1.Contains("\"fail_refs\"");

            // 2. Positive: real Hold -> FlushRunning on AreaEnd attributes only shown tile (3,4), excludes truncated tile (3,7), and includes matching area act
            AIActLog.ResetBook();
            AIGoals.SetGoal(w, p, GoalKind.Farm, ObjectID.HeartBerrySeed, "HeartBerrySeed", 0, "llm:" + AIAgent.Cur.Id + "#31", "rect:3,4,3,7", -1, -1, mode: "plant");
            AIActLog.Hold(w, p, fakeSkill, new AIActFact
            {
                Act = "farm.plant", Item = "HeartBerrySeed", StepItem = "HeartBerrySeed",
                TargetType = "tile", Where = "rect:3,4,3,7", HasTile = true, X = 3, Y = 4,
                Why = "땅이 맞지 않아 못 심음", WhyCode = "ground_mismatch",
            });
            AIActLog.Hold(w, p, fakeSkill, new AIActFact
            {
                Act = "farm.plant", Item = "HeartBerrySeed", StepItem = "HeartBerrySeed",
                TargetType = "tile", Where = "rect:3,4,3,7", HasTile = true, X = 3, Y = 7,
                Why = "땅이 맞지 않아 못 심음", WhyCode = "ground_mismatch",
            });
            AIActLog.WriteNowId(w, p, new AIActFact
            {
                Act = "farm.plant", Item = "HeartBerrySeed", StepItem = "HeartBerrySeed",
                TargetType = "area", Where = "rect:3,4,3,7", HasTile = true, X = 3, Y = 4,
                Why = "땅이 맞지 않아 못 심음", WhyCode = "area_done",
            }, once: true, out long areaId);
            var areaIn = AIGoals.EndIn(StepPath.AreaEnd, "", "");
            areaIn.AreaStep = true; areaIn.DoneN = 0; areaIn.GroundCut = 4; areaIn.HeldCut = 0; areaIn.RootCut = 0;
            areaIn.CutTiles = new List<(int x, int y, string ground)> { (3, 4, "Crystal"), (3, 5, "Crystal"), (3, 6, "Crystal"), (3, 7, "Crystal") };
            areaIn.Basis = "땅이 맞지 않아 못 심음";
            AIGoals.EndGoal(w, p, 98f, areaIn, EndOrder.ClearStopReport, "area blocked");
            var acts2 = Events(rec).Where(e => e.GetProperty("kind").GetString() == "act").ToArray();
            long shownTileId = -1, truncTileId = -1;
            foreach (var a in acts2)
            {
                if (!a.TryGetProperty("d", out var d)) continue;
                if (d.TryGetProperty("target", out var tgt) && tgt.TryGetProperty("type", out var ttype) && ttype.GetString() == "tile"
                    && d.TryGetProperty("tile", out var tile) && tile.GetArrayLength() == 2)
                {
                    int ty = tile[1].GetInt32();
                    if (ty == 4) shownTileId = a.GetProperty("id").GetInt64();
                    else if (ty == 7) truncTileId = a.GetProperty("id").GetInt64();
                }
            }
            var snap2 = AIExperience.SnapshotFailRefs(null);
            var gf2 = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 99f, Unix = 1045, Real = false, By = "none", LastEnd = AIPlanner.LastEndForTest }, snap2);
            string bridge2 = BridgeRendered(gf2);
            bool areaMatchesOnlyShown = areaId > 0 && shownTileId > 0 && truncTileId > 0
                && bridge2.Contains($"{{\"id\":{areaId}}}")
                && bridge2.Contains($"{{\"id\":{shownTileId}}}")
                && !bridge2.Contains($"{{\"id\":{truncTileId}}}");

            check(unrelatedExcludesTile && areaMatchesOnlyShown,
                "B1 real Hold->FlushRunning excludes held tile on unrelated ExecBlocked and includes only shown tiles + matching area act on AreaEnd");
        });

        Scenario("M1 chest and maintenance Q1 NoPath fail_refs and in-view WorkWay guard", rec =>
        {
            AIActLog.ResetBook();
            const string chest = "chest:42,10";
            const string maint = "station:SalvageAndRepairStation@-7,-3";
            AIReportGather.LiveNoPathsForTest = new List<(int id, int x, int y)> { (51, 42, 10), (63, -7, -3) };

            // 1) First chest NoPath (take) -> records approach_no_path and attributes fail_refs
            AIVision.CanSeeHook = (pos, tile) => false;
            AIGoals.SetGoal(w, p, GoalKind.Take, ObjectID.CopperOre, "CopperOre", 5, "llm:" + AIAgent.Cur.Id + "#40", chest, -1, -1);
            AIBrain.CraftScriptBlockFromApproach(w, p, 100f, new DestApproachBlock
            {
                TargetKey = chest, X = 42, Y = 10, WorkWay = (51, 42, 10), NoPathJudged = true,
                Why = "지목 상자 접근: 아는 길 없음 " + AIFacilityNoPath.JudgedLine,
            });
            var acts1 = Events(rec).Where(e => e.GetProperty("kind").GetString() == "act").ToArray();
            long chestId = acts1.Length == 1 ? acts1[0].GetProperty("id").GetInt64() : -1;
            var end1 = AIPlanner.LastEndForTest;
            var gf1 = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 101f, Unix = 1100, Real = false, By = "none", LastEnd = end1 }, AIExperience.SnapshotFailRefs(AIReportGather.LiveNoPathsForTest));
            string b1 = BridgeRendered(gf1);

            // 2) Cross-operation follow-up (store at same chest) without WorkWay -> Q1 StillLiveLine + original chestId in fail_refs
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.None, "", 0, "llm:" + AIAgent.Cur.Id + "#41", "chest:InventoryChest@42,10", -1, -1);
            AIBrain.CraftScriptBlockFromApproach(w, p, 102f, new DestApproachBlock
            {
                TargetKey = chest, X = 42, Y = 10, WorkWay = default, NoPathJudged = false,
                Why = "지목 상자 접근: 막힘",
            });
            var end2 = AIPlanner.LastEndForTest;
            var gf2 = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 103f, Unix = 1102, Real = false, By = "none", LastEnd = end2 }, AIExperience.SnapshotFailRefs(AIReportGather.LiveNoPathsForTest));
            string b2 = BridgeRendered(gf2);
            string why2 = AIStepResult.WhyEnded(gf2.LastEnd, 1102);

            // 3) ChestOk clears Q1 so a subsequent block no longer emits StillLiveLine or old chestId
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 1, "llm:" + AIAgent.Cur.Id + "#42", chest, -1, -1);
            AIExperience.ChestOk(AIExperience.CurrentOpenRunId(), "store", "Wood", new int2(42, 10));
            AIGoals.ClearGoal(new GoalEnd("ok", "completed"));
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.None, "", 0, "llm:" + AIAgent.Cur.Id + "#43", chest, -1, -1);
            AIBrain.CraftScriptBlockFromApproach(w, p, 105f, new DestApproachBlock
            {
                TargetKey = chest, X = 42, Y = 10, WorkWay = default, NoPathJudged = false,
                Why = "지목 상자 접근: 막힘",
            });
            var gf3 = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 106f, Unix = 1105, Real = false, By = "none", LastEnd = AIPlanner.LastEndForTest }, AIExperience.SnapshotFailRefs(AIReportGather.LiveNoPathsForTest));
            string b3 = BridgeRendered(gf3);

            // 4) In-view chest WorkWay guard: must downgrade to approach and NOT emit fail_refs or note Q1
            AIVision.CanSeeHook = (pos, tile) => true;
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 1, "llm:" + AIAgent.Cur.Id + "#44", chest, -1, -1);
            AIBrain.CraftScriptBlockFromApproach(w, p, 107f, new DestApproachBlock
            {
                TargetKey = chest, X = 42, Y = 10, WorkWay = (51, 42, 10), NoPathJudged = true,
                Why = "지목 상자 접근: 화면 안 막힘",
            });
            var gf4 = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 108f, Unix = 1107, Real = false, By = "none", LastEnd = AIPlanner.LastEndForTest }, AIExperience.SnapshotFailRefs(AIReportGather.LiveNoPathsForTest));
            string b4 = BridgeRendered(gf4);

            // 5) Maintenance first NoPath (repair) + cross-mode follow-up (salvage) -> Q1 StillLiveLine + original maintId
            AIVision.CanSeeHook = (pos, tile) => false;
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 0, "llm:" + AIAgent.Cur.Id + "#45", maint, -1, -1, mode: "repair");
            AIBrain.MaintenanceScriptBlockFromApproach(w, p, 110f, new DestApproachBlock
            {
                TargetKey = maint, X = -7, Y = -3, WorkWay = (63, -7, -3), NoPathJudged = true,
                Why = "정비 시설 접근: 아는 길 없음 " + AIFacilityNoPath.JudgedLine,
            });
            var mActs = Events(rec).Where(e => e.GetProperty("kind").GetString() == "act" && e.GetProperty("d").GetProperty("act").GetString() == "maintain.repair").ToArray();
            long maintId = mActs.Length == 1 ? mActs[0].GetProperty("id").GetInt64() : -1;
            var gf5 = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 111f, Unix = 1110, Real = false, By = "none", LastEnd = AIPlanner.LastEndForTest }, AIExperience.SnapshotFailRefs(AIReportGather.LiveNoPathsForTest));
            string b5 = BridgeRendered(gf5);

            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperMiningPick, "CopperMiningPick", 1, "llm:" + AIAgent.Cur.Id + "#46", maint, -1, -1, mode: "salvage");
            AIBrain.MaintenanceScriptBlockFromApproach(w, p, 112f, new DestApproachBlock
            {
                TargetKey = maint, X = -7, Y = -3, WorkWay = default, NoPathJudged = false,
                Why = "정비 시설 접근: 막힘",
            });
            var gf6 = GoalFacts.CloneSnapshot(new GoalFacts { NowT = 113f, Unix = 1112, Real = false, By = "none", LastEnd = AIPlanner.LastEndForTest }, AIExperience.SnapshotFailRefs(AIReportGather.LiveNoPathsForTest));
            string b6 = BridgeRendered(gf6);
            string why6 = AIStepResult.WhyEnded(gf6.LastEnd, 1112);

            check(chestId > 0 && b1.Contains($"\"fail_refs\":[{{\"id\":{chestId}}}]")
                && b2.Contains($"\"fail_refs\":[{{\"id\":{chestId}}}]") && why2.Contains(AIFacilityNoPath.StillLiveLine)
                && !b3.Contains("\"fail_refs\"") && !b4.Contains("\"fail_refs\"")
                && maintId > 0 && b5.Contains($"\"fail_refs\":[{{\"id\":{maintId}}}]")
                && b6.Contains($"\"fail_refs\":[{{\"id\":{maintId}}}]") && why6.Contains(AIFacilityNoPath.StillLiveLine),
                "M1 chest & maintain Q1 first/cross-op follow-up NoPath fail_refs, ChestOk clearing, and in-view WorkWay guard");
        });
    }
}
