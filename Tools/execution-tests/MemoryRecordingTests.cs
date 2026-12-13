using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnityEngine;

internal static class MemoryRecordingTests
{
    private const string HarvestRequest = "원기베리 거둬 줘";
    private static readonly object Harvest = new { @do = "farm", mode = "harvest", count = 15, @where = "rect:14,-7,17,-4" };
    private static readonly object Store = new { @do = "store", item = "HeartBerry", count = 3 };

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
    }
}
