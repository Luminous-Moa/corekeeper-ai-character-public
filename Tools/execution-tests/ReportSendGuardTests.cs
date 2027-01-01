using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Networking;

public static class ReportSendGuardTests
{
    internal static AIRecordWriter StartBlockedWriter(out ManualResetEventSlim gate, out string tmpDir)
    {
        tmpDir = Path.Combine(Path.GetTempPath(), "ck-exec-held-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        var entered = new ManualResetEventSlim(false);
        var release = new ManualResetEventSlim(false);
        gate = release;
        var w = new AIRecordWriter(false)
        {
            BeforeWrite = (_, __) => { entered.Set(); release.Wait(5000); }
        };
        w.Append(Path.Combine(tmpDir, "events.jsonl"), "{}\n");
        entered.Wait(2000);
        return w;
    }

    internal static void StopWriter(AIRecordWriter w, ManualResetEventSlim gate, string tmpDir)
    {
        try { gate?.Set(); } catch { }
        try { w?.Stop(2000); } catch { }
        try { AIRecords.Writer = AIRecordWriter.Inline; } catch { }
        try { if (tmpDir != null && Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
    }

    internal static void QueueJson(string body, long code = 200, UnityWebRequest.Result res = UnityWebRequest.Result.Success, string err = "")
        => TestExecInputs.QueueJson(body, code, res, err);

    private static void QueueError(UnityWebRequest.Result res, long code, string err, string body = "")
        => TestExecInputs.QueueError(res, code, err, body);

    private static string AnswerJson(string decision, int report, int goalRev, string say = "", string why = "ok", string order = null, string extraFields = "")
        => TestExecInputs.AnswerJson(decision, report, goalRev, say, why, order, extraFields);

    internal static void QueueBusyThenKeep(int report, int goalRev)
    {
        QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
        QueueJson(AnswerJson("keep", report + 1, goalRev));
    }

    private static int AddHostChat(string text, float at = 1f)
    {
        var line = AIPlanner.Chat.Add(at, "host", "호스트", new List<string> { AIAgent.Cur.Id }, false, text, unix: AIPlanner.UnixNowForTest);
        return line.Seq;
    }

    internal static int HostSpeaks(string text, float now = 1f)
    {
        Time.realtimeSinceStartup = now;
        int seq = AddHostChat(text, now);
        AIPlanner.OnHostSaid(Harness.World, Harness.Player, text, seq, true);
        return seq;
    }

    private static bool RequestChatHasNew(string body, string textSub)
    {
        if (string.IsNullOrEmpty(body)) return false;
        using (var doc = JsonDocument.Parse(body))
        {
            var rep = doc.RootElement.GetProperty("report");
            foreach (var item in TestExecInputs.TimelineItems(rep, "chat"))
            {
                string t = item.GetProperty("text").GetString() ?? "";
                if (t.Contains(textSub)) return true;
            }
        }
        return false;
    }

    private static List<string> RequestEvents(string body)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(body)) return list;
        using (var doc = JsonDocument.Parse(body))
            list.AddRange(TestExecInputs.TimelineEventTexts(doc.RootElement.GetProperty("report")));
        return list;
    }

    private static bool RequestHasTidyAsk(string body)
    {
        if (string.IsNullOrEmpty(body)) return false;
        using (var doc = JsonDocument.Parse(body))
            return TestExecInputs.BodyOf(doc.RootElement.GetProperty("report")).TryGetProperty("tidy_ask", out var ask)
                && ask.EnumerateObject().Count() == 1 && ask.TryGetProperty("gear", out var gear) && gear.GetArrayLength() == 1;
    }

    private static string RequestTrigger(string body)
    {
        if (string.IsNullOrEmpty(body)) return null;
        using (var doc = JsonDocument.Parse(body))
            return TestExecInputs.TriggerOf(doc.RootElement.GetProperty("report"));
    }

    private static int RequestReportId(string body)
    {
        if (string.IsNullOrEmpty(body)) return -1;
        using (var doc = JsonDocument.Parse(body))
            return doc.RootElement.GetProperty("report_id").GetInt32();
    }

    private static object GetExpState()
    {
        AIExpedition.Observe(Harness.World, Harness.Player);
        return AIAgent.Cur.Slots[AISlot.Expedition];
    }

    private static ExpeditionLedger GetExpLedger()
    {
        var st = GetExpState();
        return (ExpeditionLedger)st.GetType().GetField("Ledger", BindingFlags.Instance | BindingFlags.Public).GetValue(st);
    }

    private static bool HasPendingReport(ExpeditionLedger ledger, int id)
    {
        var map = (Dictionary<int, List<string>>)typeof(ExpeditionLedger).GetField("reports", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ledger);
        return map != null && map.ContainsKey(id);
    }

    private static void SeedExpOpportunity(ObjectID item, int x, int y)
    {
        AIExpedition.Compose(Harness.World, Harness.Player, new AIObservation(), new List<AICandidate>
        {
            new AICandidate { kind = "mine", key = $"mine:{x},{y}", itemId = item,
                tile = new Unity.Mathematics.int2(x, y) }
        });
    }

    private static void SeedGearAlert(string trigger = "gear_worn")
    {
        AIPlanner.Cur.GearAlert.Add(new GearAlertEvent
        {
            Id = 1,
            Unix = AIPlanner.UnixNowForTest,
            Trigger = trigger,
            Items = new List<GearAlertItemFact> { new GearAlertItemFact { ItemId = "CopperPickaxe", Slot = 0, AmountAtEvent = 10, MaxAtEvent = 100 } }
        });
    }

    private static EventRecord MarkerEvent(string id)
        => EventRecord.CraftK1MovedAhead(60, StepRefFact.Of(new PlanStep(id, null, 0)));   // a step whose words are the id

    private static string MarkerText(string id)
        => AIReportEvents.RenderEvent(MarkerEvent(id), 0, 0);

    private static void QueueMarkerEvent(string id, bool force = true)
        => AIPlanner.AddEventRecord(MarkerEvent(id), force: force);

    public static void Run(Action<bool, string> check)
    {
        RunPathTableP01ToP18(check);
        RunLimitRetry(check);
        RunHardeningH2ToH5AndG2H8(check);
        RunLegacyGuardsP3P4AndRouteBlocked(check);
        RunSleepUseReceipt(check);
        RunPlanPrefMoveGuard(check);
        RunFarmRootConfirm(check);
        RunAskedAgainLifecycle(check);
        RunOneReportAFrame(check);
        RunOnePlannerTurnAFrame(check);
    }

    // A host line to every member: one report is built in a frame, the others' follow one a frame, none is lost
    private static void RunOneReportAFrame(Action<bool, string> check)
    {
        Harness.Reset();
        var w = Harness.World; var p = Harness.Player;
        var agents = new[] { "claude", "gpt", "gemini", "grok" }.Select(id => new AIAgent { Id = id, Name = id }).ToArray();
        var states = agents.Select(_ => new AIPlanner.State()).ToArray();
        void For(int i, Action act) { using (AIAgent.Enter(agents[i])) { AIPlanner.Cur = states[i]; act(); } }
        string Sent() { string s = ""; for (int i = 0; i < 4; i++) For(i, () => s += AIPlanner.HasInFlightForTest ? "1" : "0"); return s; }
        for (int i = 0; i < 4; i++) QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision));
        int calls = UnityWebRequest.SendCalls;
        Time.frameCount++;
        for (int i = 0; i < 4; i++) For(i, () => HostSpeaks("다들 모여줘", 50f));
        bool waits = true;
        for (int i = 1; i < 4; i++) For(i, () => waits &= AIPlanner.PendingTriggerForTest == "host_said" && AIPlanner.RetryAtForTest <= 50f && AIPlanner.Orders.OpenAll().Count == 1);
        check(Sent() == "1000" && waits && UnityWebRequest.SendCalls == calls + 1, "one report a frame: a line to four builds the first member's report, the others' wait with the host's words kept");
        For(2, () => AIPlanner.TickPending(w, p, 50f));
        check(Sent() == "1000", "one report a frame: a tick later in the same frame takes no waiting report out");
        string order = "";
        for (int f = 0; f < 3; f++)
        {
            Time.frameCount++;
            for (int i = 0; i < 4; i++) For(i, () => AIPlanner.TickPending(w, p, 50.01f + f * 0.01f));
            order += Sent() + " ";
        }
        bool none = true, host = true;
        for (int i = 0; i < 4; i++) For(i, () => { none &= AIPlanner.PendingTriggerForTest == null; host &= AIPlanner.Cur.Delivery?.Trigger == "host_said"; });
        check(order == "1100 1110 1111 " && none && host && UnityWebRequest.SendCalls == calls + 4, $"one report a frame: the waiting ones go one a frame, each once ({order.Trim()})");
        Harness.Reset();
    }

    private static void RunOnePlannerTurnAFrame(Action<bool, string> check)
    {
        Harness.Reset();
        var w = Harness.World;
        var p = Harness.Player;
        var agents = new[] { AIAgent.Cur, new AIAgent { Id = "claude", Name = "Claude" },
            new AIAgent { Id = "gpt", Name = "ChatGPT" } };
        void As(int index, Action action) { using (AIAgent.Enter(agents[index])) action(); }
        void Finish(int index) => As(index, () => AIPlanner.FinishAnswerForTest(w, p, 51f, advanceFrame: false));
        AIPlanner.State State(int i) => agents[i].Peek<AIPlanner.State>(AISlot.Planner);
        Time.realtimeSinceStartup = 50f;
        foreach (int index in new[] { 1, 2, 0 })
        {
            Time.frameCount++;
            As(index, () =>
            {
                AIPlanner.Auto = true;
                QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision));
                AIPlanner.ReportForTest(w, p, "periodic");
            });
        }
        Finish(1);
        check(UnityWebRequest.SendCalls == 3 && State(1).Delivery?.Req != null,
            "A build leaves another member's ready answer intact");
        Time.frameCount++;
        Finish(1);
        As(1, () => HostSpeaks("모여 줘", 51f));
        check(State(1).Delivery == null && State(1).LastAnsweredReportId == 1 && State(1).Inbox.Pending.Kind == "host_said",
            "An answer finishes next frame and defers the same member's host report");
        Time.frameCount++;
        Finish(0);
        HostSpeaks("다시 모여 줘", 52f);
        As(1, () => AIPlanner.TickPending(w, p, 51f));
        Finish(2);
        check(State(0).Delivery == null && State(1).Delivery == null && State(2).Delivery?.Req != null
            && AIPlanner.PendingTriggerForTest == "host_said" && UnityWebRequest.SendCalls == 3,
            "One answer defers both another answer and waiting builds");
        Time.frameCount++;
        AIPlanner.TickPending(w, p, 52f);
        check(State(0).Delivery?.Trigger == "host_said" && UnityWebRequest.SendCalls == 4,
            "The same member's host report dispatches once on the next frame");
        Time.frameCount++;
        As(1, () => AIPlanner.TickPending(w, p, 51f));
        Finish(2);
        check(State(1).Delivery?.Trigger == "host_said" && State(2).Delivery != null && UnityWebRequest.SendCalls == 5,
            "The deferred build takes the next turn");
        Time.frameCount++;
        Finish(2);
        check(State(2).LastAnsweredReportId == 1 && State(2).Delivery == null,
            "The remaining answer takes a separate turn");
        Harness.Reset();
    }

    private static void RunLimitRetry(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;
        const string stopText = "이 답은 명시 상한을 확정하지 못해 받지 않음(별도 즉시 재요청 없음).";
        void AddStationOverlap()
        {
            var hit = new SiHit { Kind = "Furnace", BaseId = "main", Keys = { "Furnace@2,3" }, NewAt = { "@2,3" } };
            hit.Removed.Add(StepRefFact.Of(new PlanStep("place", "Furnace", 1, "base")));
            AIPlanner.Cur.SI.Pending = new SiPending { Hits = { hit } };
        }
        string Limit(int report) => AnswerJson("set", report, AIBrain.GoalRevision, extraFields:
            "\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]");
        foreach (var path in new[] { "limit-limit", "parse-limit", "limit-keep-limit", "host-pending" })
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 10f;
            const string source = "llm:gemini#0";
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "구리 최대 10개", State = "따름", Source = source }, null);
            AIPlanner.Orders.Add(new HostOrder { Id = 2, Text = "나무도 모아줘", State = "따름", Source = source }, null);
            AIPlanner.Cur.Plan.Set(source, new List<PlanStep> { new PlanStep("explore", null, 1) });
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, source);
            string station = null;
            AIPlanner.TestStationIntentHook = at => station = at;
            bool parse = path == "parse-limit";
            QueueJson(parse ? "{\"error\":\"parse\",\"detail\":\"bad syntax\"}" : Limit(1));
            AIPlanner.ReportForTest(w, p, "periodic");
            if (path == "host-pending")
            {
                AIPlanner.SetPendingTriggerForTest("host_said");
                AIPlanner.RetryAtForTest = 20f;
                AddStationOverlap();
                int before = UnityWebRequest.SendCalls;
                AIPlanner.FinishAnswerForTest(w, p, 11f);
                AIPlanner.TickPending(w, p, 11f);
                check(station == "LimitStop" && AIPlanner.AskedAgainForTest &&
                    AIPlanner.PendingTriggerForTest == "host_said" && AIPlanner.RetryAtForTest == 20f &&
                    AIPlanner.Cur.SI.Keys.Contains("Furnace@2,3") && !AIPlanner.Cur.SI.CallQueued &&
                    AIPlanner.RejectedForTest?.Contains(stopText) == true &&
                    UnityWebRequest.SendCalls == before && !AIPlanner.HasInFlightForTest,
                    "first limit rejection with a station overlap preserves the host report without another send");
                continue;
            }
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            check(AIPlanner.AskedAgainForTest && AIPlanner.PendingTriggerForTest == "retry" &&
                AIPlanner.RetryAtForTest == 11f && (parse ? station == null : station == "LimitAsk"),
                path + ": first rejection queues one immediate retry");

            station = null;
            bool keep = path == "limit-keep-limit";
            QueueJson(keep ? AnswerJson("keep", 2, AIBrain.GoalRevision) : Limit(2));
            AIPlanner.TickPending(w, p, 11f);
            if (!keep) AddStationOverlap();
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            if (keep)
            {
                check(!AIPlanner.AskedAgainForTest && !AIPlanner.Pending && AIPlanner.Cur.LastDecision?.Decision == "keep",
                    path + ": an accepted answer resets the retry allowance");
                QueueJson(Limit(3));
                AIPlanner.ReportForTest(w, p, "periodic");
                AIPlanner.FinishAnswerForTest(w, p, 13f);
                check(station == "LimitAsk" && AIPlanner.AskedAgainForTest && AIPlanner.PendingTriggerForTest == "retry" &&
                    AIPlanner.RetryAtForTest == 13f, path + ": the next limit rejection can retry once");
                continue;
            }
            int sends = UnityWebRequest.SendCalls;
            AIPlanner.TickPending(w, p, 12f);
            check(station == "LimitStop" && AIPlanner.AskedAgainForTest && !AIPlanner.Pending &&
                AIPlanner.Cur.SI.Keys.Contains("Furnace@2,3") && !AIPlanner.Cur.SI.CallQueued &&
                AIPlanner.RejectedForTest?.Contains(stopText) == true &&
                UnityWebRequest.SendCalls == sends && !AIPlanner.HasInFlightForTest,
                path + ": a new station overlap is reported without a retry or station_taken call");
        }
    }

    // F4: _askedAgain clears on fresh non-reask reports (_tries == 0), stays latched across re-ask and backoff retries,
    // does not pollute a waiting host turn, and clears on Disable even when Auto is off and Delivery is null.
    private static void RunAskedAgainLifecycle(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;
        string RefusedSet(int report) => AnswerJson("set", report, AIBrain.GoalRevision, extraFields: "\"goal\":{\"do\":\"use\",\"item\":\"Potion9\"}");

        // (1) #1 periodic -> parse (immediate retry) -> #2 retry -> refusedAll (suppressed) -> #3 periodic (clears latch) -> refusedAll (immediate retry fires once)
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 10f;
            QueueJson("{\"error\":\"parse\",\"detail\":\"bad syntax\"}");
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool afterParse = AIPlanner.AskedAgainForTest && AIPlanner.PendingTriggerForTest == "retry" && AIPlanner.PendingIsReaskForTest;

            QueueJson(RefusedSet(2));
            AIPlanner.TickPending(w, p, 11f);
            bool duringRetry = AIPlanner.AskedAgainForTest && !AIPlanner.PendingIsReaskForTest;
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool afterRetryRefused = AIPlanner.AskedAgainForTest && !AIPlanner.Pending;

            QueueJson(RefusedSet(3));
            AIPlanner.ReportForTest(w, p, "periodic");
            bool clearedOnNewPeriodic = !AIPlanner.AskedAgainForTest;
            AIPlanner.FinishAnswerForTest(w, p, 132f);
            bool newPeriodicReasked = AIPlanner.AskedAgainForTest && AIPlanner.PendingTriggerForTest == "retry" && AIPlanner.PendingIsReaskForTest;

            check(afterParse && duringRetry && afterRetryRefused && clearedOnNewPeriodic && newPeriodicReasked,
                $"F4 askedAgain periodic reset: afterParse={afterParse}, duringRetry={duringRetry}, afterRetryRef={afterRetryRefused}, cleared={clearedOnNewPeriodic}, reasked={newPeriodicReasked}");
        }

        // (2) host-pending after LimitStop: dispatching waiting host_said clears _askedAgain so host turn is unpolluted
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 10f;
            const string source = "llm:gemini#0";
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "구리 최대 10개", State = "따름", Source = source }, null);
            AIPlanner.Orders.Add(new HostOrder { Id = 2, Text = "나무도 모아줘", State = "따름", Source = source }, null);
            AIPlanner.Cur.Plan.Set(source, new List<PlanStep> { new PlanStep("explore", null, 1) });
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, source);
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, extraFields: "\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.SetPendingTriggerForTest("host_said");
            AIPlanner.RetryAtForTest = 20f;
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool beforeHostSend = AIPlanner.AskedAgainForTest && AIPlanner.PendingTriggerForTest == "host_said" && !AIPlanner.PendingIsReaskForTest;
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision));
            AIPlanner.TickPending(w, p, 20f);
            bool clearedOnHostSend = !AIPlanner.AskedAgainForTest && AIPlanner.HasInFlightForTest;
            check(beforeHostSend && clearedOnHostSend,
                $"F4 host-pending unpolluted: before={beforeHostSend}, clearedOnHostSend={clearedOnHostSend}");
        }

        // (3) parse 1st -> retry parse 2nd (_tries=1, 30s backoff) -> not sent before expiry, actually sent at expiry, keeps _askedAgain latched (NU-C7)
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 10f;
            QueueJson("{\"error\":\"parse\",\"detail\":\"bad1\"}");
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            QueueJson("{\"error\":\"parse\",\"detail\":\"bad2\"}");
            AIPlanner.TickPending(w, p, 11f);
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool backoffQueued = AIPlanner.AskedAgainForTest && AIPlanner.TriesForTest == 1
                && AIPlanner.PendingIsBackoffForTest && AIPlanner.RetryAtForTest >= 41.9f;
            int callsBefore = AIPlanner.Calls;
            AIPlanner.TickPending(w, p, 41.9f);
            bool notSentEarly = !AIPlanner.HasInFlightForTest && AIPlanner.Calls == callsBefore && AIPlanner.Pending;
            QueueJson(AnswerJson("keep", 3, AIBrain.GoalRevision));
            AIPlanner.TickPending(w, p, 42f);
            bool sentAtExpiryAndLatched = AIPlanner.HasInFlightForTest && AIPlanner.Calls == callsBefore + 1
                && RequestReportId(AIPlanner.LastRequestBody) == 3
                && AIPlanner.AskedAgainForTest && AIPlanner.TriesForTest == 1;
            check(backoffQueued && notSentEarly && sentAtExpiryAndLatched,
                $"F4 parse backoff preserves askedAgain: queued={backoffQueued}, notEarly={notSentEarly}, sentLatched={sentAtExpiryAndLatched}");
        }

        // (4) Disable clears _askedAgain, _pendingIsReask, and _pendingIsBackoff even when !Auto && Delivery == null (R-3)
        {
            Harness.Reset();
            AIPlanner.Auto = false;
            AIPlanner.AskedAgainForTest = true;
            AIPlanner.PendingIsReaskForTest = true;
            AIPlanner.PendingIsBackoffForTest = true;
            AIPlanner.Disable("test-stop", w, p);
            check(!AIPlanner.AskedAgainForTest && !AIPlanner.PendingIsReaskForTest && !AIPlanner.PendingIsBackoffForTest,
                $"F4 Disable clears askedAgain/reask/backoff on early return: askedAgain={AIPlanner.AskedAgainForTest}, reask={AIPlanner.PendingIsReaskForTest}, backoff={AIPlanner.PendingIsBackoffForTest}");
        }

        // (5) NU-C4: HTTP 409 busy on immediate re-ask preserves IsReask across 5s retry so no extra immediate re-ask opens
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 10f;
            QueueJson("{\"error\":\"parse\",\"detail\":\"bad syntax\"}");
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            UnityWebRequest.ScriptedResponses.Enqueue(req =>
            {
                req.result = UnityWebRequest.Result.ProtocolError;
                req.responseCode = 409;
                req.downloadHandler.text = "{\"error\":\"busy\"}";
                req.isDone = true;
            });
            AIPlanner.TickPending(w, p, 11f);
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool after409 = AIPlanner.AskedAgainForTest && AIPlanner.PendingTriggerForTest == "retry"
                && AIPlanner.PendingIsReaskForTest && Math.Abs(AIPlanner.RetryAtForTest - 17f) < 0.01f;
            QueueJson(RefusedSet(3));
            int callsBefore = AIPlanner.Calls;
            AIPlanner.TickPending(w, p, 17f);
            bool resentKeptLatch = AIPlanner.HasInFlightForTest && AIPlanner.Calls == callsBefore + 1
                && AIPlanner.AskedAgainForTest;
            AIPlanner.FinishAnswerForTest(w, p, 18f);
            bool noExtraRetryAfter409 = AIPlanner.AskedAgainForTest && !AIPlanner.Pending;
            check(after409 && resentKeptLatch && noExtraRetryAfter409,
                $"F4 NU-C4 409 preserves IsReask: after409={after409}, resentKeptLatch={resentKeptLatch}, noExtra={noExtraRetryAfter409}");
        }

        // (6) NU-C5: New host_said arriving during _tries>=1 error backoff clears previous _askedAgain so host turn gets its 1x immediate re-ask
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 10f;
            QueueJson("{\"error\":\"parse\",\"detail\":\"bad1\"}");
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            QueueJson("{\"error\":\"parse\",\"detail\":\"bad2\"}");
            AIPlanner.TickPending(w, p, 11f);
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool inBackoff = AIPlanner.AskedAgainForTest && AIPlanner.TriesForTest == 1 && AIPlanner.PendingIsBackoffForTest;
            QueueJson(RefusedSet(3));
            HostSpeaks("@Gemini 나무 모아줘", 20f);
            bool hostClearedLatch = AIPlanner.HasInFlightForTest && !AIPlanner.AskedAgainForTest;
            AIPlanner.FinishAnswerForTest(w, p, 21f);
            bool hostGotReask = AIPlanner.AskedAgainForTest && AIPlanner.PendingTriggerForTest == "host_said" && AIPlanner.PendingIsReaskForTest;
            check(inBackoff && hostClearedLatch && hostGotReask,
                $"F4 NU-C5 host_said during backoff clears askedAgain: inBackoff={inBackoff}, cleared={hostClearedLatch}, hostReask={hostGotReask}");
        }
    }

    // sleep / use answers through the real reader, CheckReason and StepForm: taken goals keep their fields and words; a bad form or
    // an unknown item is refused in last_answer_rejected and leaves the goal before it; a later step is cut by the same form
    private static void RunSleepUseReceipt(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;
        foreach (var (goal, kind, item, slot, count, text) in new[]
        {
            ("{\"do\":\"sleep\"}", GoalKind.Sleep, ObjectID.None, -1, 0, "침대에서 자기"),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"slot\":3}", GoalKind.Use, ObjectID.HealingPotion, 3, 1, "HealingPotion 사용 1회 · 슬롯 3"),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"count\":1}", GoalKind.Use, ObjectID.HealingPotion, -1, 1, "HealingPotion 사용 1회"),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"count\":2}", GoalKind.Use, ObjectID.HealingPotion, -1, 2, "HealingPotion 사용 2회"),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"slot\":0}", GoalKind.Use, ObjectID.HealingPotion, 0, 1, "HealingPotion 사용 1회 · 슬롯 0"),
        })
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, extraFields: "\"goal\":" + goal));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 2f);
            var g = AIGoals.Goal;
            check(AIPlanner.Applied == 1 && g.IsReal && g.kind == kind && g.item == item && g.slot == slot && g.count == count
                && g.keep == -1 && g.where == "" && g.Text == text && string.IsNullOrEmpty(AIPlanner.RejectedForTest),
                $"sleep / use receipt: {goal} is taken as {kind} (item {g.item}, slot {g.slot}, count {g.count}) and shown '{g.Text}'");
        }
        foreach (var (goal, why) in new[]
        {
            ("{\"do\":\"sleep\",\"item\":\"Wood\"}", "잠자기는 인자를 받지 않음"),
            ("{\"do\":\"sleep\",\"slot\":\"1\"}", "잠자기는 인자를 받지 않음"),
            ("{\"do\":\"sleep\",\"all\":false}", "잠자기는 인자를 받지 않음"),
            ("{\"do\":\"use\",\"item\":\"None\"}", "모르는 품목 'None'"),
            ("{\"do\":\"use\",\"item\":\"Potion9\"}", "모르는 품목 'Potion9'"),
            ("{\"do\":\"use\",\"item\":5}", AIInventoryGoalForm.UseFormError),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"slot\":-1}", AIInventoryGoalForm.UseFormError),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"count\":0}", AIInventoryGoalForm.UseCountError),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"count\":-1}", AIInventoryGoalForm.UseCountError),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"where\":7}", AIInventoryGoalForm.UseFormError),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"slots\":[3]}", AIInventoryGoalForm.UseFormError),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"slots\":\"3\"}", AIInventoryGoalForm.UseFormError),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"all\":false}", AIInventoryGoalForm.UseFormError),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"all\":1}", AIInventoryGoalForm.UseFormError),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"mode\":\"drink\"}", "mode/second는 생활 목표에서만 사용"),
        })
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:gemini#0");
            var original = AIGoals.Goal;
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, extraFields: "\"goal\":" + goal));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 2f);
            check(ReferenceEquals(original, AIGoals.Goal) && AIPlanner.RejectedForTest?.Contains(why) == true,
                $"sleep / use refusal: {goal} is refused with '{why}' and the goal before it stays (rejected: {AIPlanner.RejectedForTest})");
        }
        foreach (var (step, why) in new[]
        {
            ("{\"do\":\"use\",\"item\":\"Potion9\"}", "모르는 품목 'Potion9'"),
            ("{\"do\":\"sleep\",\"count\":1}", "잠자기는 인자를 받지 않음"),
            ("{\"do\":\"use\",\"item\":\"HealingPotion\",\"keep\":1}", AIInventoryGoalForm.UseFormError),
        })
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, extraFields: "\"plan\":[{\"do\":\"use\",\"item\":\"HealingPotion\"}," + step + ",{\"do\":\"sleep\"}]"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 2f);
            var plan = AIPlanner.Cur.Plan;
            check(AIGoals.Goal.kind == GoalKind.Use && plan.Steps().Count == 1 && AIPlanner.RejectedForTest?.Contains(why) == true,
                $"sleep / use later step: plan[1] {step} is cut with '{why}', step 1 runs alone (steps {plan.Steps().Count}, rejected: {AIPlanner.RejectedForTest})");
        }
    }

    // Real ApplyPlanPref execution tests for main-base move guard between report and answer
    private static void RunPlanPrefMoveGuard(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;
        bool HasPrefEvent() => AIPlanner.PendingEventRecordsForTest().Exists(e => e.Kind == EventKind.PolicyChanged && e.SubKind == (int)PolicyEventKind.BasePlanPref);

        // (1) Report at A (0,0) -> external move to B (20,-10) -> rejected without ledger or event
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, order: "answered", extraFields: "\"plan_pref\":{\"add\":[\"북쪽에 밭 넓게\"]}"));
            HostSpeaks("@Gemini 북쪽에 밭 넓게 해줘", 1f);
            AIBase.TestMoveMain(20, -10);
            AIPlanner.FinishAnswerForTest(w, p, 2f);
            check(AIBasePlan.TestApplyPlanPrefCalls == 0
                && AIPlanner.PlanPrefAppliedCountForTest == 0
                && !HasPrefEvent()
                && AIPlanner.RejectedForTest?.Contains("보고 뒤 본 기지가 옮겨져") == true,
                "plan_pref move guard (1): external A->B move rejects without recording ledger or event");
        }

        // (2) Report at A (0,0) -> external round-trip A->B->A -> rejected via MainMoveVersion without ledger or event
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, order: "answered", extraFields: "\"plan_pref\":{\"add\":[\"북쪽에 밭 넓게\"]}"));
            HostSpeaks("@Gemini 북쪽에 밭 넓게 해줘", 1f);
            AIBase.TestMoveMain(20, -10);
            AIBase.TestMoveMain(0, 0, core: true);
            AIPlanner.FinishAnswerForTest(w, p, 2f);
            check(AIBasePlan.TestApplyPlanPrefCalls == 0
                && AIPlanner.PlanPrefAppliedCountForTest == 0
                && !HasPrefEvent()
                && AIPlanner.RejectedForTest?.Contains("보고 뒤 본 기지가 옮겨져") == true,
                "plan_pref move guard (2): external round-trip A->B->A rejects without recording ledger or event");
        }

        // (3) Report at A (0,0) -> same answer moves A->B -> allowed on new base B, ledger and event recorded
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIPlanner.TestApplyBaseHook = (acts, from) =>
            {
                var c = AIBase.TestMoveMain(20, -10);
                return AIWorldBaseRules.EffectiveMainMoved(c);
            };
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, order: "done", extraFields: "\"base\":[{\"do\":\"move_main\",\"at\":\"tile:20,-10\"}],\"plan_pref\":{\"add\":[\"북쪽에 밭 넓게\"]}"));
            HostSpeaks("@Gemini 여기 본 기지로 옮기고 북쪽에 밭 넓게 해줘", 1f);
            AIPlanner.FinishAnswerForTest(w, p, 2f);
            check(AIBasePlan.TestApplyPlanPrefCalls == 1
                && AIBasePlan.TestPlanSet.Prefs.Count == 1
                && AIBasePlan.TestPlanSet.HasPrefBase && AIBasePlan.TestPlanSet.PrefBaseX == 20 && AIBasePlan.TestPlanSet.PrefBaseY == -10
                && AIPlanner.PlanPrefAppliedCountForTest == 1
                && HasPrefEvent()
                && string.IsNullOrEmpty(AIPlanner.RejectedForTest),
                "plan_pref move guard (3): same-answer effective move A->B allows plan_pref on B and records ledger and event");
        }

        // (4) Report at A (0,0) -> external move to B -> same-answer move fails -> still rejected
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIPlanner.TestApplyBaseHook = (acts, from) => false;
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, order: "done", extraFields: "\"base\":[{\"do\":\"move_main\",\"at\":\"tile:20,-10\"}],\"plan_pref\":{\"add\":[\"북쪽에 밭 넓게\"]}"));
            HostSpeaks("@Gemini 본 기지 옮기고 북쪽에 밭 넓게 해줘", 1f);
            AIBase.TestMoveMain(20, -10);
            AIPlanner.FinishAnswerForTest(w, p, 2f);
            check(AIBasePlan.TestApplyPlanPrefCalls == 0
                && AIPlanner.PlanPrefAppliedCountForTest == 0
                && !HasPrefEvent()
                && AIPlanner.RejectedForTest?.Contains("보고 뒤 본 기지가 옮겨져") == true,
                "plan_pref move guard (4): failed same-answer move does not bypass external move rejection");
        }

        // (5) Report at A (0,0) unset -> same-answer non-move SetMain(0,0) -> allowed on same effective coord (0,0)
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIPlanner.TestApplyBaseHook = (acts, from) =>
            {
                var c = AIBase.TestMoveMain(0, 0, core: false);
                return AIWorldBaseRules.EffectiveMainMoved(c);
            };
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, order: "done", extraFields: "\"base\":[{\"do\":\"move_main\",\"at\":\"tile:0,0\"}],\"plan_pref\":{\"add\":[\"작업실 동쪽\"]}"));
            HostSpeaks("@Gemini 본 기지 코어 고정하고 작업실 동쪽으로", 1f);
            AIPlanner.FinishAnswerForTest(w, p, 2f);
            check(AIBasePlan.TestApplyPlanPrefCalls == 1
                && AIBasePlan.TestPlanSet.Prefs.Count == 1
                && AIBasePlan.TestPlanSet.HasPrefBase && AIBasePlan.TestPlanSet.PrefBaseX == 0 && AIBasePlan.TestPlanSet.PrefBaseY == 0
                && AIPlanner.PlanPrefAppliedCountForTest == 1
                && HasPrefEvent()
                && string.IsNullOrEmpty(AIPlanner.RejectedForTest),
                "plan_pref move guard (5): non-move SetMain(0,0) keeps same effective coordinate and allows plan_pref");
        }
    }

    // End-to-end AIPlanner.Apply execution tests for 1-time root-spreading seed planting confirmation
    private static void RunFarmRootConfirm(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;
        BasePlanFarm MakePlan(bool includeRootInCrops = false)
        {
            var f = new BasePlanFarm { Total = 16 };
            f.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 8 });
            if (includeRootInCrops) f.Crops.Add(new BasePlanCrop { Seed = "RootSeed", Tiles = 4 });
            else f.KeepSeeds.Add("RootSeed");
            return f;
        }

        // (1) First autonomous RootSeed plant holds before Say/SetGoal even when _askedAgain is true; reaffirming with adjusted where/count executes
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan();
            Time.realtimeSinceStartup = 50f;
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, say: "뿌리 심을게!",
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":4,\"where\":\"farm\"}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.AskedAgainForTest = true;
            int chatBefore = AIPlanner.Chat.LastSeq;
            AIPlanner.FinishAnswerForTest(w, p, 51f);
            bool heldCleanly = !AIGoals.Goal.IsReal
                && AIPlanner.Dropped == 1
                && AIPlanner.PendingTriggerForTest == "retry"
                && Math.Abs(AIPlanner.RetryAtForTest - 51f) < 0.01f
                && AIPlanner.Cur.RootPlantConfirm.HasWarned
                && AIPlanner.RejectedForTest?.Contains("큰 뿌리가 번식") == true
                && AIPlanner.RejectedForTest?.Contains("상자에 남길 씨앗") == true
                && AIPlanner.Chat.LastSeq == chatBefore;
            check(heldCleanly,
                "farm root confirm (1a): first autonomous RootSeed plant holds before Say/SetGoal with detailed reason and immediate retry regardless of _askedAgain");

            QueueJson(AnswerJson("set", 2, AIBrain.GoalRevision, say: "바깥 격리 구역에 심을게!",
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"rect:-14,-14,-12,-12\"}"));
            Time.realtimeSinceStartup = 52f;
            AIPlanner.TickPending(w, p, 52f);
            AIPlanner.FinishAnswerForTest(w, p, 53f);
            check(AIGoals.Goal.IsReal
                && AIGoals.Goal.kind == GoalKind.Farm
                && AIGoals.Goal.item == ObjectID.RootSeed
                && AIGoals.Goal.where == "rect:-14,-14,-12,-12"
                && AIGoals.Goal.count == 2
                && AIPlanner.Chat.LastSeq > chatBefore
                && !AIPlanner.Cur.RootPlantConfirm.HasWarned
                && string.IsNullOrEmpty(AIPlanner.RejectedForTest),
                "farm root confirm (1b): reaffirming RootSeed plant with adjusted where/count executes immediately and clears warning");
        }

        // (2) Mind-change (keep) after first hold clears gate so a later RootSeed plant holds again
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan();
            Time.realtimeSinceStartup = 100f;
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":3,\"where\":\"farm\"}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 101f);
            bool held1 = AIPlanner.Cur.RootPlantConfirm.HasWarned && !AIGoals.Goal.IsReal;

            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, why: "상자에 남겨 둘게"));
            AIPlanner.TickPending(w, p, 102f);
            AIPlanner.FinishAnswerForTest(w, p, 103f);
            bool clearedAfterKeep = !AIPlanner.Cur.RootPlantConfirm.HasWarned;

            QueueJson(AnswerJson("set", 3, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":3,\"where\":\"farm\"}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 105f);
            check(held1 && clearedAfterKeep && AIPlanner.Cur.RootPlantConfirm.HasWarned && !AIGoals.Goal.IsReal,
                "farm root confirm (2): switching to keep clears gate and re-arms 1-time hold for later RootSeed attempt");
        }

        // (3) Host chat request for RootSeed still holds once with host-request opt-in guidance and executes on turn 2 reaffirmation (no fragile text-scraping bypass)
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan();
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, order: "follow",
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"rect:-14,-14,-12,-12\"}"));
            HostSpeaks("@Gemini 저쪽 구역에 뿌리 씨앗 심어줘", 10f);
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool heldOnceWithHostGuidance = !AIGoals.Goal.IsReal
                && AIPlanner.Cur.RootPlantConfirm.HasWarned
                && AIPlanner.RejectedForTest?.Contains("호스트 요청") == true;

            QueueJson(AnswerJson("set", 2, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"rect:-14,-14,-12,-12\"}"));
            AIPlanner.TickPending(w, p, 12f);
            AIPlanner.FinishAnswerForTest(w, p, 13f);
            check(heldOnceWithHostGuidance
                && AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Farm && AIGoals.Goal.item == ObjectID.RootSeed
                && !AIPlanner.Cur.RootPlantConfirm.HasWarned,
                "farm root confirm (3): host chat request holds once with host-request guidance and executes unconditionally on turn 2 reaffirmation");
        }

        // (4) RootSeed already included in farm_plan.Crops bypasses hold on turn 1
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan(includeRootInCrops: true);
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"farm\"}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            check(AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Farm && AIGoals.Goal.item == ObjectID.RootSeed
                && !AIPlanner.Cur.RootPlantConfirm.HasWarned,
                "farm root confirm (4): RootSeed listed in farm_plan.Crops passes immediately without hold");
        }

        // (5) Disable (including early-return path when Auto == false && Delivery == null) clears confirmation state
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan();
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"farm\"}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool warnedBeforeStop = AIPlanner.Cur.RootPlantConfirm.HasWarned;
            AIPlanner.Auto = false;
            AIPlanner.Disable("host_stop");
            bool clearedAfterEarlyDisable = !AIPlanner.Cur.RootPlantConfirm.HasWarned;

            AIPlanner.Auto = true;
            QueueJson(AnswerJson("set", 2, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"farm\"}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 15f);
            check(warnedBeforeStop && clearedAfterEarlyDisable && !AIGoals.Goal.IsReal && AIPlanner.Cur.RootPlantConfirm.HasWarned,
                "farm root confirm (5): Disable clears confirmation even on early-return path so re-enabled RootSeed plant holds again");
        }

        // (6) refusedAll (cut == 0) consumes prior confirmation so a later RootSeed plant holds again
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan();
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"farm\"}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool warned1 = AIPlanner.Cur.RootPlantConfirm.HasWarned;

            AIPlanner.TestCheckGoalHook = (d, item, count) => "실행 불가";
            QueueJson(AnswerJson("set", 2, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":2}"));
            AIPlanner.TickPending(w, p, 12f);
            AIPlanner.FinishAnswerForTest(w, p, 13f);
            AIPlanner.TestCheckGoalHook = null;
            bool clearedAfterRefusedAll = !AIPlanner.Cur.RootPlantConfirm.HasWarned;

            QueueJson(AnswerJson("set", 3, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"farm\"}"));
            AIPlanner.TickPending(w, p, 14f);
            AIPlanner.FinishAnswerForTest(w, p, 15f);
            check(warned1 && clearedAfterRefusedAll && !AIGoals.Goal.IsReal && AIPlanner.Cur.RootPlantConfirm.HasWarned,
                "farm root confirm (6): refusedAll settles and clears pending root confirmation so next RootSeed plant holds again");
        }

        // (7) Negative or unrelated host orders containing '뿌리' ("뿌리는 심지 마", "밭에 물 뿌리고 와") still trigger 1-time hold even with order="follow"
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan();
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, order: "follow",
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"farm\"}"));
            HostSpeaks("@Gemini 뿌리는 심지 마", 10f);
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool negHeld = !AIGoals.Goal.IsReal && AIPlanner.Cur.RootPlantConfirm.HasWarned;

            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan();
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, order: "follow",
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"farm\"}"));
            HostSpeaks("@Gemini 밭에 물 뿌리고 와", 10f);
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool verbHeld = !AIGoals.Goal.IsReal && AIPlanner.Cur.RootPlantConfirm.HasWarned;
            check(negHeld && verbHeld,
                "farm root confirm (7): negative/verb host orders containing '뿌리' still hold once instead of falsely bypassing confirmation");
        }

        // (8) Lowercase 'rootseed' normalizes & holds; non-seed 'RootPlant' is not held by root-seed confirmation
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan();
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"rootseed\",\"count\":2,\"where\":\"farm\"}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool lowerHeld = !AIGoals.Goal.IsReal && AIPlanner.Cur.RootPlantConfirm.HasWarned
                && AIPlanner.RejectedForTest?.Contains("RootSeed(위치 farm, 2칸)") == true;

            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan();
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootPlant\",\"count\":2,\"where\":\"farm\"}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool nonSeedNotHeld = AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Farm && !AIPlanner.Cur.RootPlantConfirm.HasWarned;
            check(lowerHeld && nonSeedNotHeld,
                "farm root confirm (8): lowercase rootseed normalizes and holds, while non-seed RootPlant is not falsely held");
        }

        // (9) Alternating RootSeed -> CoralRootSeed -> RootSeed accumulates warned set and allows turn 3 without infinite loop
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan();
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"farm\"}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool h1 = !AIGoals.Goal.IsReal && AIPlanner.Cur.RootPlantConfirm.RoundReasks == 1;

            QueueJson(AnswerJson("set", 2, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"CoralRootSeed\",\"count\":2,\"where\":\"farm\"}"));
            AIPlanner.TickPending(w, p, 12f);
            AIPlanner.FinishAnswerForTest(w, p, 13f);
            bool h2 = !AIGoals.Goal.IsReal && AIPlanner.Cur.RootPlantConfirm.RoundReasks == 2;

            QueueJson(AnswerJson("set", 3, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"farm\"}"));
            AIPlanner.TickPending(w, p, 14f);
            AIPlanner.FinishAnswerForTest(w, p, 15f);
            check(h1 && h2 && AIGoals.Goal.IsReal && AIGoals.Goal.item == ObjectID.RootSeed && !AIPlanner.Cur.RootPlantConfirm.HasWarned,
                "farm root confirm (9): alternating RootSeed -> CoralRootSeed -> RootSeed executes on turn 3 without re-ask loop");
        }

        // (10) With gear the deep thought keeps in the same plan: each is asked about once, the gear first; the third answer runs
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIBasePlan.MainFarmPlanResult = MakePlan();
            KeptGear();
            const string plan = "\"plan\":[{\"do\":\"farm\",\"mode\":\"plant\",\"item\":\"RootSeed\",\"count\":2,\"where\":\"farm\"},{\"do\":\"drop\",\"item\":\"CopperSword\",\"count\":1}]";
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, extraFields: plan));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool gear = !AIGoals.Goal.IsReal && AIPlanner.RejectedForTest?.Contains("칸 4 CopperSword(g1)") == true && !AIPlanner.Cur.RootPlantConfirm.HasWarned && AIPlanner.PendingTriggerForTest == "retry";

            QueueJson(AnswerJson("set", 2, AIBrain.GoalRevision, extraFields: plan));
            AIPlanner.TickPending(w, p, 12f);
            AIPlanner.FinishAnswerForTest(w, p, 13f);
            bool seed = !AIGoals.Goal.IsReal && AIPlanner.RejectedForTest?.Contains("큰 뿌리가 번식") == true && AIPlanner.Cur.RootPlantConfirm.HasWarned;

            QueueJson(AnswerJson("set", 3, AIBrain.GoalRevision, extraFields: plan));
            AIPlanner.TickPending(w, p, 14f);
            AIPlanner.FinishAnswerForTest(w, p, 15f);
            check(gear && seed && AIGoals.Goal.IsReal && AIGoals.Goal.item == ObjectID.RootSeed && AIPlanner.Dropped == 2 && string.IsNullOrEmpty(AIPlanner.RejectedForTest),
                "kept gear confirm (1): a plan with a root seed and kept gear is asked about each once, then runs");
        }

        // (11) An answer dropped as stale was not asked about its kept gear: the next one is
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            KeptGear();
            const string goal = "\"goal\":{\"do\":\"drop\",\"item\":\"CopperSword\",\"count\":1}";
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, extraFields: goal));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIVitals.Downs++;
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool stale = !AIGoals.Goal.IsReal && AIPlanner.Dropped == 1 && AIPlanner.Cur.DeepAsked.Count == 0;

            QueueJson(AnswerJson("set", 2, AIBrain.GoalRevision, extraFields: goal));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 13f);
            check(stale && !AIGoals.Goal.IsReal && AIPlanner.Cur.DeepAsked.Count == 1 && AIPlanner.RejectedForTest?.Contains("CopperSword(g1)") == true,
                "kept gear confirm (2): a stale answer counts as not asked; the fresh one is held once");
            AIPlanner.TestDeepKeepHook = null;
        }

        // one CopperSword in bag slot 4 the deep thought keeps, asked about by the real rule for every plan that drops one
        void KeptGear()
        {
            var ledger = new GearJudged();
            var sword = new GearPiece { Item = "CopperSword", Kind = "MeleeWeapon", At = GearAt.Bag, Owner = "Gemini", Slot = 4, Amount = 90, Max = 100 };
            ledger.Look(new[] { sword }, "Gemini", null, 1);
            ledger.DeepPiece(1, "CopperSword", Judge.Use, "모아 둔다", "Gemini", 2);
            AIPlanner.TestDeepKeepHook = (steps, taken) => AIDeepGear.KeepAsk(steps.GetRange(0, taken).FindAll(s => s.Do == "drop").ConvertAll(s => sword.Key), ledger, AIPlanner.Cur.DeepAsked);
        }
    }

    private static void RunPathTableP01ToP18(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        {
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 10f;
            const string drops = "about 알 수 없는 품목 ‘미등록’. 보고·기억에 나온 이름을 그대로 씀 / base[0]의 note는 앞 120자만 유지했고 초과분은 잘림"
                + " / base[1]의 알 수 없는 칸 \"note\" 뺌(쓸 수 있는 칸: do·at) / about[6] \"n:G\" 뺌(최대 6개까지만 받음) / about[7] \"o:007\" 뺌(최대 6개까지만 받음)"
                + " / about[9] 1 뺌(글자가 아님) / about[10] 2 뺌(글자가 아님) / about[11] 3 뺌(글자가 아님) / 외 2개";
            string reply = AnswerJson("keep", 1, AIBrain.GoalRevision);
            QueueJson(reply.Insert(1, "\"shape_dropped\":" + JsonSerializer.Serialize(drops) + ","));
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.FinishAnswerForTest(w, p, 10f);

            Time.realtimeSinceStartup = 20f;
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision));
            AIPlanner.ReportForTest(w, p, "goal_done");
            using (var doc = JsonDocument.Parse(AIPlanner.LastRequestBody))
            {
                var details = TestExecInputs.TimelinePartialRejects(doc.RootElement.GetProperty("report"));
                check(details.Count == 1 && details[0] == AIPlanRules.ShapeDroppedHead + drops,
                    "RSG shape_dropped survives the reply reader and planner as one exact my_decision answer_partial_rejected detail");
            }
            AIPlanner.FinishAnswerForTest(w, p, 20f);
        }

        // RSG-P01: 409 busy -> Lost, events/chat/alerts/farm/firstRepair/maint/expedition rolled back, RestoreTrigger + now+5f, H4 PauseSettle resumes
        {
            Harness.Reset();
            AIPlanner.TestUnixNow = 10000;
            Time.realtimeSinceStartup = 10f;
            AIPlanner.Auto = true;
            QueueMarkerEvent("ev-p01");
            AddHostChat("호스트 말 p01", 9f);
            SeedGearAlert();
            AIBasePlan.AddFarmFixNoteForTest(AIAgent.Cur.Id, "farm-p01");
            AIMaintenance.PendingOptionsSig = "sig-p01";
            AIFirstRepair.CarryNextReport = true;
            SeedExpOpportunity(ObjectID.TinOre, 1, 1);
            AIPlanner.Cur.Plan.Set("llm:gemini#0", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 4, null, -1, -1, "take"), new PlanStep("follow", null, 0) });
            AIPlanner.Cur.Plan.Pause("paused-p01");
            AIPlanner.Cur._pausedAt = 10f;
            AIPlanner.Cur._pauseReport = 0;

            QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
            AIPlanner.ReportForTest(w, p, "goal_done");
            int rid1 = AIPlanner.Cur.Delivery.ReportId;
            bool markedPause = AIPlanner.Cur._pauseReport == rid1;
            AIPlanner.FinishAnswerForTest(w, p, 12f);

            var ledger = GetExpLedger();
            var pendingEv = AIPlanner.EventsSnapshotForTest();
            check(markedPause
                  && !AIPlanner.HasInFlightForTest
                  && pendingEv.Exists(x => x == MarkerText("ev-p01"))
                  && pendingEv.Exists(x => x.Contains("기다림 끝"))
                  && AIPlanner.Cur._chatSeen == 0
                  && AIPlanner.Cur.GearAlert.Pending.Count == 1
                  && AIBasePlan.PendingNotesForTest(AIAgent.Cur.Id).Count == 1
                  && AIMaintenance.CommittedSigs.Count == 0
                  && AIFirstRepair.State.WaitingCount == 0
                  && !HasPendingReport(ledger, rid1) && !ledger.Reviewed("TinOre@1,1")
                  && AIPlanner.PendingTriggerForTest == "goal_done" && Math.Abs(AIPlanner.RetryAtForTest - 17f) < 0.01f
                  && AIPlanner.Cur.Plan.Paused == null && AIPlanner.Cur._planNext && AIPlanner.Cur._pauseReport == 0,
                "RSG-P01: 409 settles Lost (restores events/chat/alerts/farm/firstRepair/maint/expedition), queues trigger at now+5f, and resumes paused plan after dispatch (H4)");
        }

        // RSG-P02: the bridge's error "timeout" -> Lost, 1st/2nd backoff (30s/60s) -> 3rd Down(300f)
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            QueueMarkerEvent("ev-p02");
            AddHostChat("호스트 말 p02", 1f);

            Time.realtimeSinceStartup = 10f;
            QueueJson("{\"error\":\"timeout\",\"detail\":\"timeout: claude\"}");
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            bool try1 = AIPlanner.TriesForTest == 1 && AIPlanner.Cur._down == null
                && Math.Abs(AIPlanner.RetryAtForTest - 40f) < 0.01f
                && AIPlanner.PendingTriggerForTest == "goal_done"
                && AIPlanner.EventsSnapshotForTest().Count == 1 && AIPlanner.Cur._chatSeen == 0;

            Time.realtimeSinceStartup = 40f;
            QueueJson("{\"error\":\"timeout\",\"detail\":\"timeout: claude\"}");
            AIPlanner.TickPending(w, p, 40f);
            AIPlanner.FinishAnswerForTest(w, p, 40f);
            bool try2 = AIPlanner.TriesForTest == 2 && AIPlanner.Cur._down == null
                && Math.Abs(AIPlanner.RetryAtForTest - 100f) < 0.01f
                && AIPlanner.PendingTriggerForTest == "goal_done";

            Time.realtimeSinceStartup = 100f;
            QueueJson("{\"error\":\"timeout\",\"detail\":\"timeout: claude\"}");
            AIPlanner.TickPending(w, p, 100f);
            AIPlanner.FinishAnswerForTest(w, p, 100f);
            bool try3 = AIPlanner.TriesForTest == 0 && AIPlanner.Cur._down != null && AIPlanner.Cur._down.Contains("timeout")
                && Math.Abs(AIPlanner.RetryAtForTest - 400f) < 0.01f
                && AIPlanner.PendingTriggerForTest == "goal_done"
                && AIPlanner.EventsSnapshotForTest().Count == 1 && AIPlanner.Cur._chatSeen == 0;

            check(try1 && try2 && try3 && AIExperience.PlanResultCalls.Count == 3 && AIExperience.PlanResultCalls[0].result == "failed",
                "RSG-P02: timeout settles Lost with 30s/60s backoff on tries 1-2 and Down(300s) on try 3");
        }

        // RSG-P03: connection failure (ConnectionError && code==0) -> Lost, Down(120f)
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            QueueMarkerEvent("ev-p03");
            Time.realtimeSinceStartup = 20f;
            QueueError(UnityWebRequest.Result.ConnectionError, 0, "Cannot connect to destination host");
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.FinishAnswerForTest(w, p, 20f);
            check(AIPlanner.Failed == 1 && AIPlanner.Cur._down != null
                  && Math.Abs(AIPlanner.RetryAtForTest - 140f) < 0.01f
                  && AIPlanner.PendingTriggerForTest == "goal_done"
                  && AIPlanner.EventsSnapshotForTest().Count == 1
                  && AIExperience.PlanResultCalls.Count == 0,
                "RSG-P03: connection failure settles Lost and sets Down(120s) with trigger restored");
        }

        // RSG-P04: limit (retry_after_s clamped 120..3600) + auth/login (600f Down)
        {
            bool CheckDownDelay(string errJson, float expectedDelay)
            {
                Harness.Reset();
                AIPlanner.Auto = true;
                QueueMarkerEvent("ev-p04");
                Time.realtimeSinceStartup = 50f;
                QueueJson(errJson, 429, UnityWebRequest.Result.ProtocolError);
                AIPlanner.ReportForTest(w, p, "goal_done");
                AIPlanner.FinishAnswerForTest(w, p, 50f);
                return AIPlanner.Cur._down != null
                    && Math.Abs(AIPlanner.RetryAtForTest - (50f + expectedDelay)) < 0.01f
                    && AIPlanner.EventsSnapshotForTest().Count == 1
                    && AIPlanner.PendingTriggerForTest == "goal_done";
            }
            bool loClamp = CheckDownDelay("{\"error\":\"limit\",\"detail\":\"quota\",\"retry_after_s\":30}", 120f);
            bool midVal = CheckDownDelay("{\"error\":\"limit\",\"detail\":\"quota\",\"retry_after_s\":450}", 450f);
            bool hiClamp = CheckDownDelay("{\"error\":\"limit\",\"detail\":\"quota\",\"retry_after_s\":9999}", 3600f);
            bool authDown = CheckDownDelay("{\"error\":\"auth\",\"detail\":\"invalid\"}", 600f);
            bool loginDown = CheckDownDelay("{\"error\":\"login\",\"detail\":\"expired\"}", 600f);
            check(loClamp && midVal && hiClamp && authDown && loginDown,
                "RSG-P04: limit clamps retry_after_s to [120,3600] and auth/login enter 600s Down with Lost settlement");
        }

        // RSG-P05: parse 1st immediate AskAgainNow / 2nd backoff -> 3rd Down + H7 non-stale validation reject (wrong for.report, unknown decision) + non-parse error
        {
            // Subcase A: parse 1st immediate, 2nd backoff
            Harness.Reset();
            AIPlanner.Auto = true;
            QueueMarkerEvent("ev-p05-parse");
            Time.realtimeSinceStartup = 10f;
            QueueJson("{\"error\":\"parse\",\"detail\":\"bad syntax\"}", 200);
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            bool parse1 = AIPlanner.AskedAgainForTest
                && AIPlanner.RejectedForTest != null && AIPlanner.RejectedForTest.Contains("답 형식 오류")
                && AIPlanner.PendingTriggerForTest == "retry"
                && Math.Abs(AIPlanner.RetryAtForTest - 10f) < 0.01f
                && AIPlanner.EventsSnapshotForTest().Count == 1;

            QueueJson("{\"error\":\"parse\",\"detail\":\"bad syntax 2\"}", 200);
            AIPlanner.TickPending(w, p, 10f);
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            bool parse2 = AIPlanner.TriesForTest == 1 && Math.Abs(AIPlanner.RetryAtForTest - 40f) < 0.01f;

            // Subcase B (H7): non-stale validation rejection — wrong for.report and unknown decision -> PlanResult("dropped") + first AskAgainNow
            Harness.Reset();
            AIPlanner.Auto = true;
            QueueMarkerEvent("ev-p05-for");
            Time.realtimeSinceStartup = 20f;
            QueueJson(AnswerJson("keep", 999, AIBrain.GoalRevision));
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.FinishAnswerForTest(w, p, 20f);
            bool wrongFor = AIPlanner.Dropped == 1
                && AIExperience.PlanResultCalls.Count == 1 && AIExperience.PlanResultCalls[0].result == "dropped"
                && AIPlanner.AskedAgainForTest && AIPlanner.PendingTriggerForTest == "retry" && Math.Abs(AIPlanner.RetryAtForTest - 20f) < 0.01f
                && AIPlanner.EventsSnapshotForTest().Count == 1;

            Harness.Reset();
            AIPlanner.Auto = true;
            QueueMarkerEvent("ev-p05-dec");
            Time.realtimeSinceStartup = 25f;
            QueueJson(AnswerJson("teleport", 1, AIBrain.GoalRevision));
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.FinishAnswerForTest(w, p, 25f);
            bool badDec1 = AIPlanner.Dropped == 1
                && AIExperience.PlanResultCalls.Count == 1 && AIExperience.PlanResultCalls[0].result == "dropped"
                && AIPlanner.AskedAgainForTest && AIPlanner.PendingTriggerForTest == "retry" && Math.Abs(AIPlanner.RetryAtForTest - 25f) < 0.01f;
            // Second validation reject while _askedAgain is already true does not re-ask again
            QueueJson(AnswerJson("teleport", 2, AIBrain.GoalRevision));
            AIPlanner.TickPending(w, p, 25f);
            AIPlanner.FinishAnswerForTest(w, p, 25f);
            bool badDec2 = AIPlanner.Dropped == 2 && AIPlanner.PendingTriggerForTest == null;

            // Subcase C (H7): generic non-parse error ("spawn") -> backoff, not immediate AskAgainNow
            Harness.Reset();
            AIPlanner.Auto = true;
            QueueMarkerEvent("ev-p05-spawn");
            Time.realtimeSinceStartup = 30f;
            QueueJson("{\"error\":\"spawn\",\"detail\":\"cli exit 1\"}", 500, UnityWebRequest.Result.ProtocolError);
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.FinishAnswerForTest(w, p, 30f);
            bool spawnErr = !AIPlanner.AskedAgainForTest && AIPlanner.TriesForTest == 1
                && Math.Abs(AIPlanner.RetryAtForTest - 60f) < 0.01f
                && AIPlanner.PendingTriggerForTest == "goal_done"
                && AIPlanner.EventsSnapshotForTest().Count == 1;

            check(parse1 && parse2 && wrongFor && badDec1 && badDec2 && spawnErr,
                "RSG-P05: parse 1st immediate/2nd backoff, H7 non-stale wrong for.report & unknown decision (dropped + 1st AskAgainNow), and generic spawn error backoff");
        }

        // RSG-P06: stale Drop (non-host stale) -> Lost + H6 AIExpedition.ReportLost clears the ledger copy without promoting to Reviewed
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            QueueMarkerEvent("ev-p06");
            AddHostChat("호스트 말 p06", 1f);
            Time.realtimeSinceStartup = 10f;
            SeedExpOpportunity(ObjectID.CopperOre, 9, 9);

            int sentRev = AIBrain.GoalRevision;
            QueueJson(AnswerJson("set", 1, sentRev, "", "go gather", null, "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            int rid = AIPlanner.Cur.Delivery.ReportId;
            bool pendingBefore = HasPendingReport(GetExpLedger(), rid);
            // Bump Downs while in flight to make answer stale (non-host -> StaleAction.Drop) without changing AIGoals.Goal
            AIVitals.Downs++;
            AIPlanner.FinishAnswerForTest(w, p, 12f);

            var ledger = GetExpLedger();
            SeedExpOpportunity(ObjectID.CopperOre, 9, 9);

            check(pendingBefore
                  && !HasPendingReport(ledger, rid) && !ledger.Reviewed("CopperOre@9,9")
                  && AIPlanner.EventsSnapshotForTest().Count == 1
                  && AIPlanner.Cur._chatSeen == 0
                  && AIPlanner.PendingTriggerForTest == "retry" && Math.Abs(AIPlanner.RetryAtForTest - 42f) < 0.01f,
                "RSG-P06: non-host stale Drop settles Lost, AIExpedition.ReportLost clears the ledger copy without Reviewed promotion (H6), and queues retry+30s");
        }

        // RSG-P07: stale AskAgain (host 1st stale set/hold) -> Lost, immediate re-ask with new:true + H7 host stale keep/ask applies
        {
            Harness.Reset();
            Time.realtimeSinceStartup = 10f;
            int sentRev = AIBrain.GoalRevision;
            QueueJson(AnswerJson("set", 1, sentRev, "알겠어요", "set copper", "follow", "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            HostSpeaks("구리 캐줘", 10f);
            // Make stale while in flight (non-host source so OnHostGoal does not enqueue host_goal over host_said)
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "other");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool askAgainOk = AIPlanner.Cur._hostAskedAgain
                && AIPlanner.PendingTriggerForTest == "host_said" && Math.Abs(AIPlanner.RetryAtForTest - 11f) < 0.01f
                && AIPlanner.Cur._chatSeen == 0;
            // Re-send report #2 and verify host line still carries new:true
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "계속할게요", "keep"));
            AIPlanner.TickPending(w, p, 11f);
            bool newPreserved = RequestChatHasNew(AIPlanner.LastRequestBody, "구리 캐줘");

            // H7 subcase: host stale keep / ask returns StaleAction.Apply and settles Accepted
            Harness.Reset();
            Time.realtimeSinceStartup = 20f;
            int revKeep = AIBrain.GoalRevision;
            QueueJson(AnswerJson("keep", 1, revKeep, "유지할게요", "keep on stale"));
            HostSpeaks("그대로 해줘", 20f);
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "other");
            AIPlanner.FinishAnswerForTest(w, p, 21f);
            bool staleKeepApplied = AIPlanner.Applied == 1 && AIPlanner.Cur.LastAnsweredReportId == 1 && AIPlanner.Cur._chatSeen > 0;

            Harness.Reset();
            Time.realtimeSinceStartup = 30f;
            int revAsk = AIBrain.GoalRevision;
            QueueJson(AnswerJson("ask", 1, revAsk, "어디로 갈까요?", "ask on stale"));
            HostSpeaks("저쪽 가줘", 30f);
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "other");
            AIPlanner.FinishAnswerForTest(w, p, 31f);
            bool staleAskApplied = AIPlanner.Applied == 1 && AIPlanner.Cur.LastAnsweredReportId == 1 && AIPlanner.Cur._chatSeen > 0;

            check(askAgainOk && newPreserved && staleKeepApplied && staleAskApplied,
                "RSG-P07: host 1st stale set triggers AskAgain (Lost + host new:true preserved) and H7 host stale keep/ask apply directly");
        }

        // RSG-P08: stale TalkOnly (host 2nd stale) -> Accepted, Say/OnOrder/LastDecision/boundary advance + H7 normal keep/ask/hold/set
        {
            Harness.Reset();
            AIPlanner.TestUnixNow = 20000;
            Time.realtimeSinceStartup = 10f;
            QueueMarkerEvent("ev-p08");
            int rev1 = AIBrain.GoalRevision;
            QueueJson(AnswerJson("set", 1, rev1, "첫 시도", "try1", "follow", "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            HostSpeaks("철 캐줘", 10f);
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.Wood, "나무", 3, "other");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            int rev2 = AIBrain.GoalRevision;
            QueueJson(AnswerJson("set", 2, rev2, "일단 미룰게요", "stale twice", "defer", "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            AIPlanner.TickPending(w, p, 11f);
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "other");
            var goalBefore = AIGoals.Goal;
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool talkOnlyOk = AIPlanner.Applied == 1 && !AIPlanner.Cur._hostAskedAgain
                && AIPlanner.Orders.Find(1).State == "미룸"
                && AIPlanner.Cur.LastDecision != null && AIPlanner.Cur.LastDecision.Report == 2
                && AIPlanner.Cur.LastAnsweredReportId == 2 && AIPlanner.Cur.LastAnsweredReportUnix == 20000 && AIPlanner.Cur.LastAnsweredEventSeq > 0
                && AIPlanner.Cur._chatSeen > 0
                && ReferenceEquals(AIGoals.Goal, goalBefore)
                && AIExperience.ChatSaidCalls.Exists(x => x.text == "일단 미룰게요");

            // H7 subcase: normal keep, ask, hold, set all through full HTTP Answer -> Apply -> SettleDelivery(Accepted)
            bool normalOk = true;
            foreach (var dec in new[] { "keep", "ask", "hold", "set" })
            {
                Harness.Reset();
                AIPlanner.TestUnixNow = 21000;
                Time.realtimeSinceStartup = 5f;
                AIPlanner.Auto = true;
                QueueMarkerEvent("ev-" + dec);
                AIMaintenance.PendingOptionsSig = "sig-" + dec;
                AIBasePlan.AddFarmFixNoteForTest(AIAgent.Cur.Id, "farm-" + dec);
                SeedExpOpportunity(ObjectID.TinOre, 3, 3);
                string extra = dec == "set" ? "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}" : "";
                QueueJson(AnswerJson(dec, 1, AIBrain.GoalRevision, "말 " + dec, "why " + dec, null, extra));
                AIPlanner.ReportForTest(w, p, "periodic");
                AIPlanner.FinishAnswerForTest(w, p, 6f);
                AIExpedition.Compose(w, p, new AIObservation(), new List<AICandidate>());
                normalOk &= AIPlanner.Applied == 1
                    && AIPlanner.Cur.LastAnsweredReportId == 1
                    && AIPlanner.Cur.LastAnsweredReportUnix == 21000
                    && AIPlanner.Cur.LastAnsweredEventSeq > 0
                    && AIPlanner.Cur.LastDecision != null && AIPlanner.Cur.LastDecision.Report == 1
                    && AIMaintenance.CommittedSigs.Count == 1
                    && AIBasePlan.PendingNotesForTest(AIAgent.Cur.Id).Count == 0
                    && GetExpLedger().Reviewed("TinOre@3,3")
                    && !HasPendingReport(GetExpLedger(), 1);
                if (dec == "set")
                    normalOk &= AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Gather
                        && AIGoals.Goal.item == ObjectID.CopperOre && AIGoals.Goal.count == 5 && AIGoals.GoalRevision == 1
                        && AIPlanner.Cur.Plan.Active && AIPlanner.Cur.Plan.Current.Do == "gather"
                        && AIGoals.Goal.source == AIPlanner.Cur.Plan.Source && AIPlanner.Cur._c5Used.Contains(AIPlanner.Cur.Plan.Current)
                        && AIPlanner.Orders.OpenAll().Count == 0 && AIGoals.Goal.hostOrders.Length == 0 && UnityWebRequest.SendCalls == 1;
            }
            check(talkOnlyOk && normalOk,
                "RSG-P08: host 2nd stale TalkOnly applies Say/Order/LastDecision & advances boundaries; H7 normal keep/ask/hold/set settle Accepted and review the opportunity");
        }

        // RSG-P09: refusedAll (host) -> H7 1st refusal rewinds ChatSeenTarget (new:true), 2nd refusal advances chatSeen (no new), 3rd immediate call == 0
        {
            Harness.Reset();
            Time.realtimeSinceStartup = 10f;
            AIPlanner.TestCheckGoalHook = (d, it, cnt) => "실행 불가 테스트";
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "시도1", "refused1", "follow", "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            HostSpeaks("구리 좀 캐와", 10f);
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool firstRefusal = AIPlanner.Cur._chatSeen == 0
                && AIPlanner.AskedAgainForTest
                && AIPlanner.PendingTriggerForTest == "host_said" && Math.Abs(AIPlanner.RetryAtForTest - 11f) < 0.01f;

            QueueJson(AnswerJson("set", 2, AIBrain.GoalRevision, "시도2", "refused2", "follow", "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            AIPlanner.TickPending(w, p, 11f);
            bool secondHasNew = RequestChatHasNew(AIPlanner.LastRequestBody, "구리 좀 캐와");
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool secondRefusal = AIPlanner.Cur._chatSeen > 0 && AIPlanner.PendingTriggerForTest == null;

            int callsAfterSecond = UnityWebRequest.SendCalls;
            AIPlanner.TickPending(w, p, 12.1f);
            bool noThirdImmediate = UnityWebRequest.SendCalls == callsAfterSecond;

            // Later report has no new:true on the original host line
            QueueJson(AnswerJson("keep", 3, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.ReportForTest(w, p, "periodic");
            bool thirdHasNoNew = !RequestChatHasNew(AIPlanner.LastRequestBody, "구리 좀 캐와");

            check(firstRefusal && secondHasNew && secondRefusal && noThirdImmediate && thirdHasNoNew,
                "RSG-P09: host refusedAll rewinds chatSeen only on 1st refusal (new:true kept), advances chatSeen on 2nd, and performs 0 immediate 3rd calls (H7)");
        }

        // RSG-P10: refusedAll (non-host) -> Accepted, chatSeen advances, retry once when nothing runs
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 10f;
            AddHostChat("비호스트 참고 말", 9f);
            AIPlanner.TestCheckGoalHook = (d, it, cnt) => "실행 불가";
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "못해요", "refused", null, "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool firstOk = AIPlanner.Cur._chatSeen > 0
                && AIPlanner.PendingTriggerForTest == "retry" && Math.Abs(AIPlanner.RetryAtForTest - 11f) < 0.01f
                && AIPlanner.AskedAgainForTest;

            QueueJson(AnswerJson("set", 2, AIBrain.GoalRevision, "또 못해요", "refused2", null, "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            AIPlanner.TickPending(w, p, 11f);
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool secondNoRetry = AIPlanner.PendingTriggerForTest == null;

            check(firstOk && secondNoRetry,
                "RSG-P10: non-host refusedAll settles Accepted with chatSeen advanced and queues at most one immediate retry");
        }

        // A missing unpinned item is a shortage. A missing specific source slot is an ordinary refusal.
        foreach (int slot in new[] { -1, 9 })
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:gemini#0");
            var original = AIGoals.Goal;
            var selected = new ProbeSkill("mine:2,0");
            AIBody.StartSkill(w, p, selected, 1f);
            string sourceSlot = slot < 0 ? "" : ",\"slot\":" + slot;
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, extraFields:
                "\"plan\":[{\"do\":\"drop\",\"item\":\"Wood\",\"count\":2" + sourceSlot + "},{\"do\":\"follow\"}]"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 2f);
            var plan = AIPlanner.Cur.Plan;
            if (slot < 0)
            {
                bool held = AIPlanner.Applied == 1 && !AIGoals.Goal.IsReal && selected.Status == SkillStatus.Cancelled
                    && !plan.Active && plan.IsHeld && plan.Held.Index == 0 && plan.HeldStep.Do == "drop"
                    && plan.Held.Steps.Count == 2 && plan.Held.Steps[1].Do == "follow"
                    && plan.Held.Result.Path == StepPath.CannotStart
                    && plan.Held.Result.What.Contains("가방에 없음")
                    && AIPlanner.Cur._c5Used.Contains(plan.HeldStep) && AIPlanner.Cur._lastShortRaw.Contains("Wood")
                    && AIPlanner.PendingTriggerForTest == "plan_step_failed" && UnityWebRequest.SendCalls == 1;
                check(held, $"Plan receipt: shortage holds step one and its successor after the material pass "
                    + $"(held={plan.IsHeld}, reason={plan.Held?.Result?.What}, trigger={AIPlanner.PendingTriggerForTest}, calls={UnityWebRequest.SendCalls})");
                AIPlanner.TickPending(w, p, 3f);
                AIPlanner.TickPending(w, p, 4f);
                using (var sent = JsonDocument.Parse(AIPlanner.LastRequestBody))
                {
                    var report = sent.RootElement.GetProperty("report");
                    var stepEnds = TestExecInputs.TimelineItems(report, "step_end");
                    bool hasCause = stepEnds.Exists(se => se.TryGetProperty("what", out var wEl) && (wEl.GetString() ?? "").Contains("가방에 없음"));
                    check(UnityWebRequest.SendCalls == 2 && AIPlanner.Cur.Delivery?.Trigger == "plan_step_failed"
                        && plan.Held?.FirstReport == 2 && hasCause,
                        "Plan receipt: the next tick sends the held step's failure once and puts the cause in timeline step_end.what");
                }
            }
            else
            {
                check(AIPlanner.Applied == 1 && ReferenceEquals(original, AIGoals.Goal)
                    && ReferenceEquals(AIBody.Current, selected) && selected.Status == SkillStatus.Running
                    && !plan.Keeps && AIPlanner.Cur._c5Used.Count == 0 && !AIPlanner.Pending
                    && AIPlanner.RejectedForTest?.Contains("가방에 없음") == true,
                    "Plan receipt: missing pinned slot refuses the plan and preserves the previous goal and running skill");
            }
        }

        // RSG-P11: BindPlanLimits rejection -> PartialLimitRejected: prior events consumed, new limitNote Pending, chatSeen advanced, alerts & expedition rolled back (H6), retry now
        {
            Harness.Reset();
            AIPlanner.TestUnixNow = 30000;
            Time.realtimeSinceStartup = 10f;
            AITestSwitches.ChestSortActive = true;
            AIPlanner.BagTidyTestHasGear = true;
            AIPlanner.BagTidyTestStanding = true;
            AIPlanner.Auto = true;

            var o1 = new HostOrder { Id = 1, Text = "구리 최대 10개", State = "따름", Source = "llm:gemini#0" };
            var o2 = new HostOrder { Id = 2, Text = "나무도 모아줘", State = "따름", Source = "llm:gemini#0" };
            AIPlanner.Orders.Add(o1, null);
            AIPlanner.Orders.Add(o2, null);
            AIPlanner.Cur.Plan.Set("llm:gemini#0", new List<PlanStep> { new PlanStep("explore", null, 1) });
            QueueMarkerEvent("ev-before-limit");
            AddHostChat("상한 부탁 말", 9f);
            SeedGearAlert();
            SeedExpOpportunity(ObjectID.TinOre, 7, 7);

            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "상한으로 진행할게요", "ambiguous limit", null,
                "\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]"));
            AIPlanner.ReportForTest(w, p, "periodic");
            int rid = AIPlanner.Cur.Delivery.ReportId;
            AIPlanner.FinishAnswerForTest(w, p, 11f);

            var pendingEv = AIPlanner.EventsSnapshotForTest();
            var ledger = GetExpLedger();
            var tinCand = new List<AICandidate> { new AICandidate { kind = "mine", key = "mine:7,7", itemId = ObjectID.TinOre, tile = new Unity.Mathematics.int2(7, 7) } };
            // H6(b): seeing the same ore again does not mark a rejected report as reviewed.
            AIExpedition.Compose(w, p, new AIObservation(), new List<AICandidate>(tinCand));
            bool partialOk = AIPlanner.Cur.LastDecision != null && AIPlanner.Cur.LastDecision.Report == rid
                && AIExperience.ChatSaidCalls.Exists(x => x.text == "상한으로 진행할게요")
                && AIPlanner.Cur.LastAnsweredReportId == rid && AIPlanner.Cur.LastAnsweredEventSeq > 0
                && pendingEv.Count == 0 && AIPlanner.RejectedForTest?.Contains("명시 상한의 원래 부탁") == true
                && AIPlanner.Cur._chatSeen > 0
                && AIPlanner.Cur.GearAlert.Pending.Count == 1
                && AIVitals.GraveHelpAnsweredLog.Count == 1 && !AIVitals.GraveHelpAnsweredLog[0]
                && AIPlanner.Cur.BagTidy.RetryOnce
                && !HasPendingReport(ledger, rid) && !ledger.Reviewed("TinOre@7,7")
                && AIPlanner.PendingTriggerForTest == "retry" && Math.Abs(AIPlanner.RetryAtForTest - 11f) < 0.01f;

            // H7 & H6(b) chained WITHOUT Reset: subsequent normal keep answer settles Accepted (alerts consumed, _ansPartial does not leak)
            // and marks the opportunity as reviewed.
            QueueJson(AnswerJson("keep", rid + 1, AIBrain.GoalRevision, "계속할게요", "ok"));
            AIPlanner.TickPending(w, p, 11f);
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            AIExpedition.Compose(w, p, new AIObservation(), new List<AICandidate>(tinCand));
            bool chainedFollowUpOk = AIPlanner.Cur.LastAnsweredReportId == rid + 1
                && AIPlanner.Cur.GearAlert.Pending.Count == 0
                && AIVitals.GraveHelpAnsweredLog.Count == 2 && AIVitals.GraveHelpAnsweredLog[1]
                && !HasPendingReport(ledger, rid + 1) && ledger.Reviewed("TinOre@7,7");

            check(partialOk && chainedFollowUpOk,
                "RSG-P11: BindPlanLimits rejection settles PartialLimitRejected (H6/H7), keeps the opportunity unreviewed, and subsequent keep without Reset settles Accepted (no _ansPartial leak) & promotes Reviewed");
        }

        // RSG-P11b: PartialLimitRejected restores SmeltAlert, FindAlert, and OverlapAlert (with hidden pending key) via Lost while accepting events
        {
            Harness.Reset();
            AIPlanner.TestUnixNow = 30100;
            Time.realtimeSinceStartup = 10f;
            AIPlanner.Auto = true;
            var o1 = new HostOrder { Id = 1, Text = "구리 최대 10개", State = "따름", Source = "llm:gemini#0" };
            var o2 = new HostOrder { Id = 2, Text = "나무도 모아줘", State = "따름", Source = "llm:gemini#0" };
            AIPlanner.Orders.Add(o1, null);
            AIPlanner.Orders.Add(o2, null);
            AIPlanner.Cur.Plan.Set("llm:gemini#0", new List<PlanStep> { new PlanStep("explore", null, 1) });
            QueueMarkerEvent("ev-before-limit-alerts");
            AIPlanner.Cur.SmeltAlert.Add(new SmeltAlertEvent { Id = 1, StationKey = "station:Furnace@3,0", Output = "CopperBar", Expected = 4, PutUnix = 30000, AlertedAtUnix = 30100 }, e => e.DedupKey);
            AIPlanner.Cur.FindAlert.World = "worldA";
            AIPlanner.Cur.FindAlert.Stage(FindAlertEvent.CreateSeen(5606, "AmberBoulder", -45, 23, 1, 1, false, 0, 0));
            AIPlanner.Cur.FindAlert.FlushStagedToPending();
            var ovA = new OverlapAlertEvent(1, 30100, 0, "kA", "headA ", 30090, "", -1f, 120f, new OverlapFacts { Station = "station:Furnace@3,0", Output = "CopperBar", W = 120f });
            var ovB = new OverlapAlertEvent(2, 30100, 0, "kB", "headB ", 30091, "", -1f, 130f, new OverlapFacts { Station = "station:Furnace@4,0", Output = "TinBar", W = 130f });
            AIPlanner.Cur.OverlapAlert.Add(ovA, 30090);
            AIPlanner.Cur.OverlapAlert.Add(ovB, 30091);
            AIPlanner.Cur.OverlapAlert.ReplacePendingVisible(new[] { ovA });

            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "진행", "ambiguous limit", null,
                "\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]"));
            AIPlanner.ReportForTest(w, p, "periodic");
            int rid = AIPlanner.Cur.Delivery.ReportId;
            AIPlanner.FinishAnswerForTest(w, p, 11f);

            var pendingEv = AIPlanner.EventsSnapshotForTest();
            bool restoredOnPartial = AIPlanner.Cur.LastAnsweredReportId == rid
                && pendingEv.Count == 0 && AIPlanner.RejectedForTest?.Contains("명시 상한의 원래 부탁") == true
                && AIPlanner.Cur.SmeltAlert.HasPending && !AIPlanner.Cur.SmeltAlert.HasInFlight
                && AIPlanner.Cur.FindAlert.HasPending && !AIPlanner.Cur.FindAlert.HasInFlight
                && AIPlanner.Cur.OverlapAlert.HasPending && !AIPlanner.Cur.OverlapAlert.HasInFlight
                && AIPlanner.Cur.OverlapAlert.ContainsPendingKey("kA")
                && AIPlanner.Cur.OverlapAlert.ContainsPendingKey("kB");

            QueueJson(AnswerJson("keep", rid + 1, AIBrain.GoalRevision, "계속", "ok"));
            AIPlanner.TickPending(w, p, 11f);
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool clearedOnAccepted = !AIPlanner.Cur.SmeltAlert.HasPending && !AIPlanner.Cur.SmeltAlert.HasInFlight
                && !AIPlanner.Cur.FindAlert.HasPending && !AIPlanner.Cur.FindAlert.HasInFlight
                && !AIPlanner.Cur.OverlapAlert.HasPending && !AIPlanner.Cur.OverlapAlert.HasInFlight
                && AIPlanner.Cur.OverlapAlert.PendingKeyCount == 0 && AIPlanner.Cur.OverlapAlert.InFlightKeyCount == 0;

            check(restoredOnPartial && clearedOnAccepted,
                "RSG-P11b: PartialLimitRejected accepts normal events while restoring SmeltAlert, FindAlert, and OverlapAlert (including hidden key kB) until Accepted");
        }

        // RSG-A09 (T7): All 3 PlanLimitRejected causes (AmbiguousOwner, UnknownItem, MaxChanged) -> next report JSON.
        // AmbiguousOwner & MaxChanged run end-to-end through ReportForTest -> FinishAnswerForTest -> TickPending;
        // UnknownItem (filtered earlier by StepForm on gather) runs through extracted ApplyPlanForTest -> TickPending.
        {
            var limitCases = new[]
            {
                (
                    label: "AmbiguousOwner",
                    kind: PlanLimitRejectKind.AmbiguousOwner,
                    twoOrders: true,
                    seedLimit: false,
                    planJson: "\"plan\":[{\"do\":\"gather\",\"item\":\"TinOre\",\"count\":4,\"max_count\":4,\"max_order\":1},{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]",
                    expectedItem: "CopperOre",
                    expectedOrderId: 0,
                    expectedExistingMax: 0,
                    expectedLine: "명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: 명시 max_count의 원부탁이 모호함. 따르는 원부탁의 max_order를 지정해야 하며, 원부탁 없이 임의 상한을 만들 수 없음"
                ),
                (
                    label: "MaxChanged",
                    kind: PlanLimitRejectKind.MaxChanged,
                    twoOrders: false,
                    seedLimit: true,
                    planJson: "\"plan\":[{\"do\":\"gather\",\"item\":\"TinOre\",\"count\":4,\"max_count\":4,\"max_order\":1},{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":12,\"max_count\":12,\"max_order\":1}]",
                    expectedItem: "CopperOre",
                    expectedOrderId: 1,
                    expectedExistingMax: 10,
                    expectedLine: "명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: 원부탁 #1의 사용자 상한 10을 계획으로 변경할 수 없음. 사용자의 명시 조건 변경을 먼저 반영해야 함"
                ),
            };

            foreach (var lc in limitCases)
            {
                Harness.Reset();
                AIPlanner.TestUnixNow = 30200;
                Time.realtimeSinceStartup = 10f;
                AIPlanner.Auto = true;
                var o1 = new HostOrder { Id = 1, Text = "구리 최대 10개", State = "따름", Source = "llm:gemini#0" };
                AIPlanner.Orders.Add(o1, null);
                if (lc.twoOrders)
                {
                    var o2 = new HostOrder { Id = 2, Text = "나무도 모아줘", State = "따름", Source = "llm:gemini#0" };
                    AIPlanner.Orders.Add(o2, null);
                }
                var o3 = new HostOrder { Id = 3, Text = "보류 부탁", State = "받음" };
                AIPlanner.Orders.Add(o3, null);
                AIPlanner.Cur.HostOrderSeq = 3;
                AIPlanner.Cur.Plan.Set("llm:gemini#0", new List<PlanStep> { new PlanStep("explore", null, 1) });
                AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "llm:gemini#0");
                if (lc.seedLimit)
                {
                    var seedRes = AIExpedition.BindPlanLimits(
                        new List<PlanStep> { new PlanStep("gather", "CopperOre", 10, null, -1, -1, null, null, 10, 1) },
                        new List<HostOrder> { o1 });
                    if (seedRes != null) throw new InvalidOperationException("seedLimit failed");
                }
                int limitsBefore = AIExpedition.ActiveLimits().Count;
                SeedGearAlert();
                string siAtCalled = null;
                AIPlanner.TestStationIntentHook = at => siAtCalled = at;

                QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "상한 확인 답 " + lc.label, "limit test " + lc.label, "defer", lc.planJson));
                AIPlanner.ReportForTest(w, p, "periodic");
                int rid = AIPlanner.Cur.Delivery.ReportId;
                int sendsBeforeFinish = UnityEngine.Networking.UnityWebRequest.SendCalls;
                int replansBeforeFinish = AIPlanner.Replans;
                AIPlanner.FinishAnswerForTest(w, p, 11f);

                bool noReplanCalled = AIPlanner.Replans == replansBeforeFinish
                    && UnityEngine.Networking.UnityWebRequest.SendCalls == sendsBeforeFinish;
                bool sayKept = AIExperience.ChatSaidCalls.Exists(x => x.text == "상한 확인 답 " + lc.label);
                bool orderKept = o3.State == "미룸";
                bool decKept = AIPlanner.Cur.LastDecision != null && AIPlanner.Cur.LastDecision.Report == rid;
                bool ansIdKept = AIPlanner.Cur.LastAnsweredReportId == rid;
                bool siOk = siAtCalled == "LimitAsk";
                bool retryOk = AIPlanner.PendingTriggerForTest == "retry" && Math.Abs(AIPlanner.RetryAtForTest - 11f) < 0.01f;
                bool alertOk = AIPlanner.Cur.GearAlert.Pending.Count == 1;
                bool limOk = AIExpedition.ActiveLimits().Count == limitsBefore;
                bool rejOk = AIPlanner.RejectedForTest == lc.expectedLine;
                bool keptSideEffects = sayKept && orderKept && decKept && ansIdKept && siOk && retryOk && alertOk && limOk && rejOk;

                var pendingRecs = AIPlanner.PendingEventRecordsForTest();
                var limitRec = pendingRecs.Find(e => e.Kind == EventKind.PlanState && e.SubKind == (int)PlanEventKind.LimitRejected);
                bool noDupLimitEvent = limitRec == null;

                // Next report carries the exact partial rejection in timeline my_decision.effects without duplicate event entry.
                QueueJson(AnswerJson("keep", rid + 1, AIBrain.GoalRevision, "다시 볼게요", "retry ok"));
                AIPlanner.TickPending(w, p, 11f);
                string nextBody = AIPlanner.LastRequestBody ?? "";
                bool nextReportExact = false;
                using (var doc = JsonDocument.Parse(nextBody))
                {
                    JsonElement root = doc.RootElement;
                    if (root.TryGetProperty("report", out var repEl))
                    {
                        if (repEl.ValueKind == JsonValueKind.Object) root = repEl;
                        else if (repEl.ValueKind == JsonValueKind.String) root = JsonDocument.Parse(repEl.GetString()).RootElement;
                    }
                    var partialRejs = TestExecInputs.TimelinePartialRejects(root);
                    var evList = TestExecInputs.TimelineEventTexts(root);
                    nextReportExact = partialRejs.Contains(lc.expectedLine) && !evList.Contains(lc.expectedLine);
                }

                check(noReplanCalled && keptSideEffects && noDupLimitEvent && nextReportExact,
                    $"RSG-A09 ({lc.label}): PlanLimitRejected keeps Say/OnOrder/LastDecision, skips RequestReplan, avoids partial additions, omits duplicate event, and renders exact partial reject in next report timeline (noReplan={noReplanCalled} say={sayKept} ord={orderKept}({o3.State}) dec={decKept} ansId={ansIdKept} si={siOk}({siAtCalled}) retry={retryOk} alert={alertOk} lim={limOk} rej={rejOk} noDup={noDupLimitEvent} next={nextReportExact})");
            }

            // UnknownItem branch via extracted production ApplyPlanForTest -> next report JSON
            {
                Harness.Reset();
                AIPlanner.TestUnixNow = 30250;
                Time.realtimeSinceStartup = 10f;
                AIPlanner.Auto = true;
                var o1 = new HostOrder { Id = 1, Text = "상한 부탁", State = "따름", Source = "llm:gemini#0" };
                AIPlanner.Orders.Add(o1, null);
                AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "llm:gemini#0");
                string siAtCalled = null;
                AIPlanner.TestStationIntentHook = at => siAtCalled = at;
                int sendsBefore = UnityEngine.Networking.UnityWebRequest.SendCalls;
                int replansBefore = AIPlanner.Replans;
                var badSteps = new List<PlanStep>
                {
                    new PlanStep("gather", "TinOre", 4, null, -1, -1, null, null, 4, 1),
                    new PlanStep("gather", "NoSuchOre", 5, null, -1, -1, null, null, 5, 1)
                };
                AIPlanner.ApplyPlanForTest(w, p, 11f, badSteps, new List<HostOrder> { o1 }, "llm:gemini#1");
                const string expectedUnknown = "명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: 명시 상한 품목을 확인하지 못함: NoSuchOre";
                var limitRec = AIPlanner.PendingEventRecordsForTest().Find(e => e.Kind == EventKind.PlanState && e.SubKind == (int)PlanEventKind.LimitRejected);
                bool branchOk = AIPlanner.Replans == replansBefore
                    && UnityEngine.Networking.UnityWebRequest.SendCalls == sendsBefore
                    && !AIPlanner.Cur._ansTaken && AIPlanner.Cur._ansPartial
                    && siAtCalled == "LimitAsk"
                    && AIPlanner.PendingTriggerForTest == "retry"
                    && AIExpedition.ActiveLimits().Count == 0
                    && AIPlanner.RejectedForTest == expectedUnknown
                    && limitRec == null;
                QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "다시 볼게요", "retry ok"));
                AIPlanner.TickPending(w, p, 11f);
                bool nextReportExact = false;
                using (var doc = JsonDocument.Parse(AIPlanner.LastRequestBody ?? "{}"))
                {
                    JsonElement root = doc.RootElement;
                    if (root.TryGetProperty("report", out var repEl) && repEl.ValueKind == JsonValueKind.Object) root = repEl;
                    var partialRejs = TestExecInputs.TimelinePartialRejects(root);
                    var evList = TestExecInputs.TimelineEventTexts(root);
                    nextReportExact = partialRejs.Contains(expectedUnknown) && !evList.Contains(expectedUnknown);
                }
                check(branchOk && nextReportExact,
                    $"RSG-A09 (UnknownItem): ApplyPlanForTest skips RequestReplan, sets _ansPartial, preserves limits, stores UnknownItem payload, and renders exact event + last_answer_rejected in next report (branch={branchOk} next={nextReportExact})");
            }
        }

        // RSG-P12: Apply & FinishAnswer exceptions (H7 & P5) -> before first effect (CheckGoal / DropSnapshot -> Lost),
        //          after Say (Accepted, sayCount==1), after LastDecision (Accepted), right after BindPlanLimits reject (PartialLimitRejected),
        //          and inside OwedAfter(now) (inner finally still clears _ansEnded/_ansOwed/_ansOwedHandled & settles Delivery)
        {
            // Point 1a: exception before first side effect (in CheckGoal) -> Lost
            Harness.Reset();
            QueueMarkerEvent("ev-ex1");
            AddHostChat("말 ex1", 1f);
            SeedGearAlert();
            AIPlanner.TestCheckGoalHook = (d, it, cnt) => throw new InvalidOperationException("boom-before-apply");
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "절대 안 나감", "why", null, "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            AIPlanner.ReportForTest(w, p, "goal_done");
            bool threw1 = false;
            try { AIPlanner.FinishAnswerForTest(w, p, 5f); } catch (InvalidOperationException) { threw1 = true; }
            bool pt1 = threw1 && !AIPlanner.Cur._inAnswer && !AIPlanner.HasInFlightForTest
                && AIExperience.ChatSaidCalls.Count == 0 && AIPlanner.Chat.Lines.Count(l => l.FromId == AIAgent.Cur.Id) == 0
                && AIPlanner.Cur.LastDecision == null
                && AIPlanner.EventsSnapshotForTest().Count == 1 && AIPlanner.Cur._chatSeen == 0
                && AIPlanner.Cur.GearAlert.Pending.Count == 1 && AIPlanner.Cur.LastAnsweredReportId == 0;

            // Point 1b (P5a): exception AFTER CheckReason passes but BEFORE first real apply (DropSnapshot when CraftScript=true) -> Lost
            Harness.Reset();
            QueueMarkerEvent("ev-p5a");
            AddHostChat("말 p5a", 1f);
            SeedGearAlert();
            AIPlanner.TestDropSnapshotHook = _ => throw new InvalidOperationException("boom-drop-snapshot");
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "절대 안 나감 p5a", "why", null, "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            AIPlanner.ReportForTest(w, p, "goal_done");
            bool threwP5a = false;
            try { AIPlanner.FinishAnswerForTest(w, p, 5f); } catch (InvalidOperationException) { threwP5a = true; }
            bool ptP5a = threwP5a && !AIPlanner.Cur._inAnswer && AIPlanner.Cur.Delivery == null
                && AIExperience.ChatSaidCalls.Count == 0 && AIPlanner.Chat.Lines.Count(l => l.FromId == AIAgent.Cur.Id) == 0
                && AIPlanner.Cur.LastDecision == null
                && AIPlanner.EventsSnapshotForTest().Contains(MarkerText("ev-p5a")) && AIPlanner.Cur._chatSeen == 0
                && AIPlanner.Cur.GearAlert.Pending.Count == 1 && AIPlanner.Cur.LastAnsweredReportId == 0;

            // Point 2 (H7): exception after Say, before LastDecision (in OnOrder -> AIExperience.Order) -> sayCount==1 & Accepted
            Harness.Reset();
            QueueMarkerEvent("ev-ex2");
            AddHostChat("말 ex2", 1f);
            SeedGearAlert();
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "부탁", State = "받음" }, null);
            AIPlanner.Cur.HostOrderSeq = 1;
            AIExperience.OnOrderHook = () => throw new InvalidOperationException("boom-after-say");
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "말은 이미 나감", "why", "defer"));
            AIPlanner.ReportForTest(w, p, "host_said");
            bool threw2 = false;
            try { AIPlanner.FinishAnswerForTest(w, p, 6f); } catch (InvalidOperationException) { threw2 = true; }
            var ev2 = AIPlanner.EventsSnapshotForTest();
            int sayCount2 = AIPlanner.Chat.Lines.Count(l => l.FromId == AIAgent.Cur.Id);
            bool pt2 = threw2 && !AIPlanner.Cur._inAnswer && !AIPlanner.HasInFlightForTest
                && AIExperience.ChatSaidCalls.Count == 1 && sayCount2 == 1 && AIPlanner.Cur.LastDecision == null
                && !ev2.Contains(MarkerText("ev-ex2")) && ev2.Count == 1 && ev2[0].Contains("호스트 지시 #1을 미룸")
                && AIPlanner.Cur._chatSeen > 0
                && AIPlanner.Cur.GearAlert.Pending.Count == 0 && AIPlanner.Cur.LastAnsweredReportId == 1;

            // Point 3: exception after LastDecision (in AIExperience.PlanResult) -> Accepted
            Harness.Reset();
            QueueMarkerEvent("ev-ex3");
            AddHostChat("말 ex3", 1f);
            SeedGearAlert();
            AIExperience.OnPlanResultHook = (r, d) => throw new InvalidOperationException("boom-after-decision");
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "결정 기록됨", "why"));
            AIPlanner.ReportForTest(w, p, "goal_done");
            bool threw3 = false;
            try { AIPlanner.FinishAnswerForTest(w, p, 7f); } catch (InvalidOperationException) { threw3 = true; }
            bool pt3 = threw3 && !AIPlanner.Cur._inAnswer && !AIPlanner.HasInFlightForTest
                && AIExperience.ChatSaidCalls.Count == 1 && AIPlanner.Chat.Lines.Count(l => l.FromId == AIAgent.Cur.Id) == 1
                && AIPlanner.Cur.LastDecision != null && AIPlanner.Cur.LastDecision.Report == 1
                && AIPlanner.EventsSnapshotForTest().Count == 0 && AIPlanner.Cur._chatSeen > 0
                && AIPlanner.Cur.GearAlert.Pending.Count == 0 && AIPlanner.Cur.LastAnsweredReportId == 1;

            // Point 4 (P5b): exception right after BindPlanLimits reject (in StationIntentTaken LimitAsk) -> PartialLimitRejected
            Harness.Reset();
            QueueMarkerEvent("ev-ex4-old");
            AddHostChat("말 ex4", 1f);
            SeedGearAlert();
            SeedExpOpportunity(ObjectID.TinOre, 4, 4);
            var o1 = new HostOrder { Id = 1, Text = "상한1", State = "따름", Source = "llm:gemini#0" };
            var o2 = new HostOrder { Id = 2, Text = "상한2", State = "따름", Source = "llm:gemini#0" };
            AIPlanner.Orders.Add(o1, null); AIPlanner.Orders.Add(o2, null);
            AIPlanner.Cur.Plan.Set("llm:gemini#0", new List<PlanStep> { new PlanStep("explore", null, 1) });
            AIPlanner.TestStationIntentHook = at => { if (at == "LimitAsk") throw new InvalidOperationException("boom-after-limit"); };
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "상한거절후예외", "why", null,
                "\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]"));
            AIPlanner.ReportForTest(w, p, "periodic");
            bool threw4 = false;
            try { AIPlanner.FinishAnswerForTest(w, p, 8f); } catch (InvalidOperationException) { threw4 = true; }
            var ev4 = AIPlanner.EventsSnapshotForTest();
            bool pt4 = threw4 && !AIPlanner.Cur._inAnswer && AIPlanner.Cur.Delivery == null
                && AIPlanner.Cur.LastDecision != null && AIPlanner.Cur.LastDecision.Report == 1
                && AIPlanner.Cur.LastAnsweredReportId == 1
                && !ev4.Contains(MarkerText("ev-ex4-old")) && ev4.Count == 0 && AIPlanner.RejectedForTest?.Contains("명시 상한의 원래 부탁") == true
                && AIPlanner.Cur._chatSeen > 0
                && AIPlanner.Cur.GearAlert.Pending.Count == 1
                && AIVitals.GraveHelpAnsweredLog.Count == 1 && !AIVitals.GraveHelpAnsweredLog[0]
                && !HasPendingReport(GetExpLedger(), 1);

            // Point 5 (P5c): exception inside OwedAfter(now) -> inner finally still clears _ansEnded/_ansOwed/_ansOwedHandled & settles Delivery cleanly
            Harness.Reset();
            Time.realtimeSinceStartup = 10f;
            AIPlanner.Auto = true;
            AIPlanner.Cur.Plan.Set("llm:gemini#p5c", new List<PlanStep> { new PlanStep("gather", "Wood", 3), new PlanStep("gather", "CopperOre", 5) });
            AIPlanner.Cur.Plan.Advance();
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:gemini#p5c");
            QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
            AIPlanner.ReportForTest(w, p, "periodic");
            AIBody.Bag[ObjectID.CopperOre] = 5;
            AIGoals.CheckDone(w, p, 11f);
            AIPlayerSpikeMod.OnLog = msg => { if (msg.Contains("owed ")) throw new InvalidOperationException("boom-owed-after"); };
            bool threwP5c = false;
            try { AIPlanner.FinishAnswerForTest(w, p, 12f); } catch (InvalidOperationException) { threwP5c = true; }
            AIPlayerSpikeMod.OnLog = null;
            bool p5cCleaned = threwP5c && !AIPlanner.Cur._inAnswer && AIPlanner.Cur.Delivery == null
                && AIPlanner.Cur._ansEnded == null && AIPlanner.Cur._ansOwed == null && !AIPlanner.Cur._ansOwedHandled
                && AIPlanner.PendingTriggerForTest == "plan_done";
            // Subsequent tick runs cleanly with zero NullReferenceException
            Time.realtimeSinceStartup = 20f;
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.TickPending(w, p, 20f);
            bool p5cHeldOk = !AIPlanner.TickHeldBranchForTest(20f);
            AIPlanner.FinishAnswerForTest(w, p, 21f);
            bool ptP5c = p5cCleaned && p5cHeldOk && AIPlanner.Applied == 1 && AIPlanner.Cur.Delivery == null && !AIPlanner.Cur._inAnswer;

            check(pt1 && ptP5a && pt2 && pt3 && pt4 && ptP5c,
                "RSG-P12: Apply/OwedAfter exceptions settle Lost (CheckGoal/DropSnapshot P5a), Accepted (Say sayCount=1 / LastDecision), PartialLimitRejected (P5b), and P5c OwedAfter inner finally cleanup");
        }

        // RSG-P13: Build exception (RollbackUnbuilt) + immediate SendWebRequest exception + max 1 send per capsule & post-send exception (H7)
        {
            // Subcase A: exception during BuildReport (AfterBuildReportHook throws after Gather side effects) -> RollbackUnbuilt
            Harness.Reset();
            QueueMarkerEvent("ev-p13a");
            SeedGearAlert();
            AIBasePlan.AddFarmFixNoteForTest(AIAgent.Cur.Id, "farm-p13a");
            AIFirstRepair.CarryNextReport = true;
            SeedExpOpportunity(ObjectID.CopperOre, 2, 2);
            AIPlanner.AfterBuildReportHook = _ => throw new InvalidOperationException("gather boom");
            bool threwBuild = false;
            try { AIPlanner.ReportForTest(w, p, "goal_done"); } catch (InvalidOperationException) { threwBuild = true; }
            bool buildRollback = threwBuild && !AIPlanner.HasInFlightForTest
                && AIPlanner.Calls == 0 && UnityWebRequest.SendCalls == 0
                && AIPlanner.PendingTriggerForTest == "goal_done"
                && AIPlanner.EventsSnapshotForTest().Count == 1
                && AIPlanner.Cur.GearAlert.Pending.Count == 1
                && AIBasePlan.PendingNotesForTest(AIAgent.Cur.Id).Count == 1
                && AIFirstRepair.State.WaitingCount == 0
                && !HasPendingReport(GetExpLedger(), 1);

            // Subcase B: Delivery created, immediate SendWebRequest throws -> Calls==0, SendCalls==0, req.Disposed, BagTidy & all state restored (T7)
            Harness.Reset();
            AITestSwitches.ChestSortActive = true;
            AIPlanner.BagTidyTestHasGear = true;
            AIPlanner.Cur.BagTidy.EndAsk = true;
            QueueMarkerEvent("ev-p13b");
            AIPlanner.NoteChestHostEvent();
            AddHostChat("말 p13b", 1f);
            AIPlanner.Cur.DownGoal = "gather Wood 5";
            SeedGearAlert();
            AIBasePlan.AddFarmFixNoteForTest(AIAgent.Cur.Id, "farm-p13b");
            AIFirstRepair.CarryNextReport = true;
            SeedExpOpportunity(ObjectID.CopperOre, 3, 3);
            UnityWebRequest.OnSend = () => throw new InvalidOperationException("transport down");
            bool threwSend = false;
            try { AIPlanner.ReportForTest(w, p, "goal_done"); } catch (InvalidOperationException) { threwSend = true; }
            var failedReq13b = UnityWebRequest.LastCreated;
            bool immSendRollback = threwSend && !AIPlanner.HasInFlightForTest
                && failedReq13b != null && failedReq13b.Disposed
                && AIPlanner.Calls == 0 && UnityWebRequest.SendCalls == 0 && AIPlanner.DisposedRequests == 1
                && AIPlanner.PendingTriggerForTest == "goal_done"
                && AIPlanner.Cur.BagTidy.AskReport == -1 && AIPlanner.Cur.BagTidy.RetryOnce && AIPlanner.Cur.BagTidy.RetryTrigger == "goal_done"
                && AIPlanner.EventsSnapshotForTest().Count == 1 && AIPlanner.EventsSnapshotForTest()[0] == MarkerText("ev-p13b")
                && AIPlanner.Cur.ChestHostEvent && AIPlanner.Cur._chatSeen == 0 && AIPlanner.Cur.DownGoal == "gather Wood 5"
                && AIPlanner.Cur.GearAlert.Pending.Count == 1
                && AIBasePlan.PendingNotesForTest(AIAgent.Cur.Id).Count == 1
                && AIFirstRepair.State.WaitingCount == 0
                && !HasPendingReport(GetExpLedger(), 1);
            // Next report after BagTidy rollback carries tidy_ask
            UnityWebRequest.OnSend = null;
            Time.frameCount++;
            AIPlanner.TickPending(w, p, Time.realtimeSinceStartup);
            immSendRollback &= UnityWebRequest.SendCalls == 1 && RequestHasTidyAsk(AIPlanner.LastRequestBody);

            // Subcase C (H7): post-send exception after SendWebRequest succeeded never rolls back or resends; DispatchDelivery sends at most once
            Harness.Reset();
            QueueMarkerEvent("ev-p13c");
            AIPlayerSpikeMod.OnLog = msg => { if (msg.StartsWith("PLANNER: report #")) throw new InvalidOperationException("post-send log boom"); };
            bool threwPost = false;
            try { AIPlanner.ReportForTest(w, p, "goal_done"); } catch (InvalidOperationException) { threwPost = true; }
            AIPlayerSpikeMod.OnLog = null;
            var cap = AIPlanner.Cur.Delivery;
            int sendsAfterThrow = UnityWebRequest.SendCalls;
            AIPlanner.DispatchDeliveryForTest(cap);
            bool postSendGuard = threwPost && cap != null && cap.Dispatched
                && sendsAfterThrow == 1 && UnityWebRequest.SendCalls == 1 && cap.Req.InstanceSendCalls == 1;

            check(buildRollback && immSendRollback && postSendGuard,
                "RSG-P13: RollbackUnbuilt on build exception, full rollback on immediate SendWebRequest throw (Calls=0), and max-1-send guard on post-send exception (H7)");
        }

        // RSG-P14: Held goal/down change (S1) -> RestoreTrigger before SettleDelivery(Lost), _retryAt = now, rebuilt id != discarded id
        {
            // RevStale while held
            Harness.Reset();
            AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
            bool revOk = false, downOk = false;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                Time.realtimeSinceStartup = 10f;
                QueueMarkerEvent("ev-p14-rev");
                AIPlanner.ReportForTest(w, p, "goal_done");
                int oldId = AIPlanner.Cur.Delivery.ReportId;
                AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.Wood, "나무", 5, "other");
                AIPlanner.TickHeldBranchForTest(11f);
                bool cancelled = !AIPlanner.HasInFlightForTest && UnityWebRequest.SendCalls == 0
                    && AIPlanner.PendingTriggerForTest == "goal_done" && Math.Abs(AIPlanner.RetryAtForTest - 11f) < 0.01f
                    && AIPlanner.EventsSnapshotForTest().Count == 1;
                gate.Set(); writer.Flush(2000);
                Time.frameCount++;
                AIPlanner.TickPending(w, p, 11f);
                int newId = AIPlanner.Cur.Delivery != null ? AIPlanner.Cur.Delivery.ReportId : -1;
                revOk = cancelled && newId > oldId && UnityWebRequest.SendCalls == 1;
            }
            finally { StopWriter(writer, gate, tmpDir); }

            // Downs != d.Downs while held
            Harness.Reset();
            writer = null; gate = null; tmpDir = null;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                Time.realtimeSinceStartup = 20f;
                QueueMarkerEvent("ev-p14-down");
                AIPlanner.ReportForTest(w, p, "periodic");
                AIVitals.Downs++;
                AIPlanner.TickHeldBranchForTest(21f);
                downOk = !AIPlanner.HasInFlightForTest && UnityWebRequest.SendCalls == 0
                    && AIPlanner.PendingTriggerForTest == "periodic" && Math.Abs(AIPlanner.RetryAtForTest - 21f) < 0.01f
                    && AIPlanner.EventsSnapshotForTest().Count == 1;
            }
            finally { StopWriter(writer, gate, tmpDir); }

            check(revOk && downOk,
                "RSG-P14: held report invalidated by goal_rev change or down (S1) restores trigger/events before Lost and rebuilds with new report_id");
        }

        // RSG-P15: Held /ai hold & ReturnHoldsReport (S2 + H9 both DropRequestForHold and TickHeldRequest)
        {
            // Command cancel DropRequestForHold
            Harness.Reset();
            QueueMarkerEvent("ev-p15-cmd");
            SeedGearAlert();
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.DropRequestForHold("/ai hold");
            bool cmdOk = AIPlanner.Dropped == 1 && !AIPlanner.HasInFlightForTest
                && AIPlanner.PendingTriggerForTest == "goal_done"
                && AIPlanner.EventsSnapshotForTest().Count == 1
                && AIPlanner.Cur.GearAlert.Pending.Count == 1;

            // TickHeldRequest under AITestControl.Held
            Harness.Reset();
            AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
            bool heldTickOk = false, returnTickOk = false;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                QueueMarkerEvent("ev-p15-held");
                AIPlanner.ReportForTest(w, p, "goal_done");
                AITestControl.Held = true;
                AIPlanner.TickHeldBranchForTest(5f);
                heldTickOk = !AIPlanner.HasInFlightForTest && UnityWebRequest.SendCalls == 0
                    && AIPlanner.PendingTriggerForTest == "goal_done"
                    && AIPlanner.EventsSnapshotForTest().Count == 1;
            }
            finally { StopWriter(writer, gate, tmpDir); }

            // TickHeldRequest under AITestControl.ReturnHoldsReport
            Harness.Reset();
            writer = null; gate = null; tmpDir = null;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                QueueMarkerEvent("ev-p15-ret");
                AIPlanner.ReportForTest(w, p, "back_up");
                AITestControl.ReturnHoldsReport = true;
                AIPlanner.TickHeldBranchForTest(6f);
                returnTickOk = !AIPlanner.HasInFlightForTest && UnityWebRequest.SendCalls == 0
                    && AIPlanner.PendingTriggerForTest == "back_up"
                    && AIPlanner.EventsSnapshotForTest().Count == 1;
            }
            finally { StopWriter(writer, gate, tmpDir); }

            check(cmdOk && heldTickOk && returnTickOk,
                "RSG-P15: /ai hold command (DropRequestForHold) and held-tick Held/ReturnHoldsReport (TickHeldRequest) cancel with Lost and restore trigger/events (S2/H9)");
        }

        // RSG-P16: Held send exception (S3 + T7) -> Calls==0, no sent log, req.Disposed & BagTidy rollback, 1st/2nd now+5f, 3rd Down(300f), recovery carries tidy_ask
        {
            Harness.Reset();
            AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                AIPlanner.Auto = true;
                AITestSwitches.ChestSortActive = true;
                AIPlanner.BagTidyTestHasGear = true;
                AIPlanner.Cur.BagTidy.EndAsk = true;
                QueueMarkerEvent("ev-p16");
                UnityWebRequest.OnSend = () => throw new InvalidOperationException("held socket fail");

                Time.realtimeSinceStartup = 10f;
                AIPlanner.ReportForTest(w, p, "goal_done");
                var req1 = UnityWebRequest.LastCreated;
                AIPlanner.SendHeldForTest(10f);
                bool h1 = req1 != null && req1.Disposed
                    && AIPlanner.Calls == 0 && UnityWebRequest.SendCalls == 0
                    && !Harness.Trace.Exists(x => x.StartsWith("PLANNER: report #"))
                    && AIPlanner.TriesForTest == 1 && AIPlanner.Cur._down == null
                    && AIPlanner.PendingTriggerForTest == "goal_done" && Math.Abs(AIPlanner.RetryAtForTest - 15f) < 0.01f
                    && AIPlanner.Cur.BagTidy.AskReport == -1 && AIPlanner.Cur.BagTidy.RetryOnce && AIPlanner.Cur.BagTidy.RetryTrigger == "goal_done"
                    && AIPlanner.EventsSnapshotForTest().Count == 1;

                Time.realtimeSinceStartup = 15f;
                Time.frameCount++;
                AIPlanner.TickPending(w, p, 15f);
                var req2 = UnityWebRequest.LastCreated;
                AIPlanner.SendHeldForTest(15f);
                bool h2 = req2 != null && req2.Disposed && !ReferenceEquals(req2, req1)
                    && AIPlanner.Calls == 0 && AIPlanner.TriesForTest == 2 && AIPlanner.Cur._down == null
                    && Math.Abs(AIPlanner.RetryAtForTest - 20f) < 0.01f
                    && AIPlanner.Cur.BagTidy.AskReport == -1 && AIPlanner.Cur.BagTidy.RetryOnce && AIPlanner.Cur.BagTidy.RetryTrigger == "goal_done";

                Time.realtimeSinceStartup = 20f;
                Time.frameCount++;
                AIPlanner.TickPending(w, p, 20f);
                var req3 = UnityWebRequest.LastCreated;
                AIPlanner.SendHeldForTest(20f);
                bool h3 = req3 != null && req3.Disposed && !ReferenceEquals(req3, req2)
                    && AIPlanner.Calls == 0 && UnityWebRequest.SendCalls == 0
                    && AIPlanner.TriesForTest == 0 && AIPlanner.Cur._down == "보류 송신 3회 실패"
                    && Math.Abs(AIPlanner.RetryAtForTest - 320f) < 0.01f
                    && AIPlanner.PendingTriggerForTest == "goal_done"
                    && AIPlanner.Cur.BagTidy.AskReport == -1 && AIPlanner.Cur.BagTidy.RetryOnce && AIPlanner.Cur.BagTidy.RetryTrigger == "goal_done"
                    && AIPlanner.EventsSnapshotForTest().Count == 1;

                // Next successful report after recovery carries tidy_ask (proving BagTidy rollback held across all 3 held failures)
                UnityWebRequest.OnSend = null;
                gate.Set(); writer.Flush(2000); AIRecords.Writer = AIRecordWriter.Inline;
                Time.realtimeSinceStartup = 320f;
                Time.frameCount++;
                AIPlanner.TickPending(w, p, 320f);
                bool recoveryTidy = UnityWebRequest.SendCalls == 1 && RequestHasTidyAsk(AIPlanner.LastRequestBody);

                check(h1 && h2 && h3 && recoveryTidy,
                    "RSG-P16: held SendWebRequest exceptions dispose req, roll back BagTidy (carried on recovery), keep Calls=0/sentLog=0, retry at now+5f on tries 1-2, and enter Down(300s) on try 3 (S3/T7)");
            }
            finally { StopWriter(writer, gate, tmpDir); }
        }

        // RSG-P17: /ai stop (real Disable) -> restores InFlight events alongside /ai stop event, clears pendingTrigger
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "구리 캐줘", State = "따름", Source = "llm:gemini#1" }, null);
            AIPlanner.Cur.Plan.Set("llm:gemini#1", new List<PlanStep> { new PlanStep("gather", "CopperOre", 5) });
            QueueMarkerEvent("ev-inflight-before-stop");
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.Disable("/ai stop", w, p);

            var pendingAfterStop = AIPlanner.EventsSnapshotForTest();
            bool hasInflight = pendingAfterStop.Exists(x => x == MarkerText("ev-inflight-before-stop"));
            bool hasStop = pendingAfterStop.Exists(x => x.Contains("멈춤") || x.Contains("/ai stop"));
            // Next report carries both restored in-flight event and /ai stop host_stop entry
            Time.frameCount++;
            AIPlanner.ReportForTest(w, p, "host_said");
            var sentEv = RequestEvents(AIPlanner.LastRequestBody);
            bool sentHostStop = false;
            using (var doc = JsonDocument.Parse(AIPlanner.LastRequestBody))
            {
                foreach (var hs in TestExecInputs.TimelineItems(doc.RootElement.GetProperty("report"), "host_stop"))
                {
                    if (!hs.TryGetProperty("effects", out var effs) || effs.ValueKind != JsonValueKind.Array) continue;
                    bool hasPlanDrop = false, hasOrderStop = false;
                    foreach (var ef in effs.EnumerateArray())
                    {
                        string ek = ef.TryGetProperty("kind", out var kEl) ? (kEl.GetString() ?? "") : "";
                        string detail = ef.TryGetProperty("detail", out var dEl) ? (dEl.GetString() ?? "") : "";
                        string to = ef.TryGetProperty("state", out var tEl) ? (tEl.GetString() ?? "") : "";
                        if (ek == "plan_dropped" && (detail.Contains("/ai stop") || detail.Contains("멈춤"))) hasPlanDrop = true;
                        if (ek == "order_changed" && to == "멈춤") hasOrderStop = true;
                    }
                    if (hasPlanDrop && hasOrderStop) { sentHostStop = true; break; }
                }
            }
            check(!AIPlanner.Auto && AIPlanner.Dropped == 1 && AIPlanner.PendingTriggerForTest == null
                  && AIPlanner.Orders.Find(1) != null && AIPlanner.Orders.Find(1).State == "멈춤" && AIPlanner.Orders.OpenAll().Count == 0
                  && hasInflight && hasStop
                  && sentEv.Exists(x => x == MarkerText("ev-inflight-before-stop"))
                  && sentHostStop,
                "RSG-P17: real Disable (/ai stop) restores in-flight events with /ai stop event for the next report and clears pendingTrigger");
        }

        // RSG-P18: DropRequestForUpperOff (both Delivery!=null and Delivery==null during 409 backoff), Reset (+ H2 pre/post records), TurnOn (active vs inactive)
        {
            // upper off with Delivery != null
            Harness.Reset();
            AddHostChat("말 off1", 1f);
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "안 받은 부탁", State = "받음" }, null);
            QueueMarkerEvent("ev-off1");
            AIFirstRepair.CarryNextReport = true;
            SeedExpOpportunity(ObjectID.TinOre, 8, 8);
            AIPlanner.ReportForTest(w, p, "host_said");
            bool droppedActive = AIPlanner.DropRequestForUpperOff();
            bool upperOffActiveOk = droppedActive && !AIPlanner.HasInFlightForTest
                && AIPlanner.PendingTriggerForTest == null
                && AIPlanner.EventsSnapshotForTest().Count == 0
                && AIPlanner.Orders.Find(1) == null
                && AIPlanner.Cur._chatSeen == AIPlanner.Chat.LastSeq
                && AIFirstRepair.State.WaitingCount == 0
                && !HasPendingReport(GetExpLedger(), 1);

            // upper off with Delivery == null (e.g. during 409 backoff) still clears pendingTrigger/events/chatSeen/received orders
            Harness.Reset();
            AIPlanner.Auto = true;
            AddHostChat("말 off2", 1f);
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "409 대기 부탁", State = "받음" }, null);
            QueueMarkerEvent("ev-off2");
            QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
            AIPlanner.ReportForTest(w, p, "host_said");
            AIPlanner.FinishAnswerForTest(w, p, 2f);
            bool droppedIdle = AIPlanner.DropRequestForUpperOff();
            bool upperOffIdleOk = !droppedIdle && !AIPlanner.HasInFlightForTest
                && AIPlanner.PendingTriggerForTest == null
                && AIPlanner.EventsSnapshotForTest().Count == 0
                && AIPlanner.Orders.Find(1) == null
                && AIPlanner.Cur._chatSeen == AIPlanner.Chat.LastSeq;

            // Reset + H2 before-Reset last record vs after-Reset first record
            Harness.Reset();
            AIPlanner.TestUnixNow = 40000;
            AIPlanner.Cur.Join.Set();
            QueueMarkerEvent("ev-reset");
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "ok"));
            HostSpeaks("리셋 전 부탁", 1f);
            int reportM = AIPlanner.Cur._reqReport;
            AIPlanner.FinishAnswerForTest(w, p, 2f);
            AIExperience.OrderCalls.Clear();
            AIPlanner.Reset("disconnect");
            bool resetBeforeRecord = AIExperience.OrderCalls.Count == 1
                && AIExperience.OrderCalls[0].report == reportM
                && AIExperience.OrderCalls[0].trigger == AIJoinEnd.Trigger;
            bool resetCleared = AIPlanner.Cur.Events.LastSeq == 0 && AIPlanner.Cur.Events.PendingCount == 0
                && AIPlanner.Cur.Delivery == null
                && AIPlanner.Cur.LastAnsweredReportId == 0 && AIPlanner.Cur.LastAnsweredReportUnix == 0 && AIPlanner.Cur.LastAnsweredEventSeq == 0
                && AIPlanner.Cur.DownGoalGen == 0
                && AIPlanner.Cur._reqReport == 0 && AIPlanner.Cur._reqTrigger == "" && AIPlanner.Cur._reqOrderSeq == 0 && AIPlanner.Cur._reqSentNeed == 0;
            var postOrder = new HostOrder { Id = 1, Text = "리셋 후 첫 부탁", State = "받음" };
            AIPlanner.Orders.Add(postOrder, null);
            AIExperience.OrderCalls.Clear();
            AIPlanner.SetOrderForTest(postOrder, "미룸", "note", "post-reset");
            bool resetAfterRecord = AIExperience.OrderCalls.Count == 1
                && AIExperience.OrderCalls[0].report == 0 && AIExperience.OrderCalls[0].trigger == "";

            // TurnOn preserves InFlight and Pending events, ChestHostEvent, PlanDrop, and _rejected (Disable clears PlanDrop/_rejected)
            Harness.Reset();
            QueueMarkerEvent("ev-inflight-turnon");
            AIPlanner.ReportForTest(w, p, "periodic");
            QueueMarkerEvent("ev-pending-turnon");
            AIPlanner.NoteChestHostEvent();
            AIPlanner.TurnOnForTest("active-delivery");
            bool turnOnActiveOk = AIPlanner.Cur.Events.PendingCount == 1 && AIPlanner.Cur.Events.InFlightCount == 1 && AIPlanner.Cur.ChestHostEvent;
            AIPlanner.DropRequestForHold("check-preserved");
            var afterLost = AIPlanner.EventsSnapshotForTest();
            turnOnActiveOk &= afterLost.Count == 2
                && afterLost[0] == MarkerText("ev-inflight-turnon")
                && afterLost[1] == MarkerText("ev-pending-turnon");

            QueueMarkerEvent("ev-idle-turnon");
            AIPlanner.TurnOnForTest("idle-delivery");
            bool turnOnIdleOk = AIPlanner.Cur.Events.PendingCount == 3 && AIPlanner.Cur.Events.InFlightCount == 0 && AIPlanner.Cur.ChestHostEvent;

            check(upperOffActiveOk && upperOffIdleOk && resetBeforeRecord && resetCleared && resetAfterRecord && turnOnActiveOk && turnOnIdleOk,
                "RSG-P18: DropRequestForUpperOff (active & 409-backoff), Reset (full zero + H2 pre/post records), and TurnOn (preserves InFlight, Pending, and ChestHostEvent)");
        }
    }

    private static void RunHardeningH2ToH5AndG2H8(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        // RSG-H2 (T1): M dispatched -> N built & held -> new order -> N cancelled before send -> outside-answer Order/Stop still log M (never N);
        //              and N2 built & held carrying #2 -> #3 arrives while N2 is held unsent -> barrier releases -> same N2 dispatches ->
        //              N2 answer with order:"follow" / orders:{"2":"follow"} changes #2 to "따름", leaves #3 "받음", and N2 body has #2 not #3.
        {
            Harness.Reset();
            AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
            bool outsideStillM = false, orderSeqGuarded = false;
            try
            {
                // Dispatch M (host_said, order #1) and accept it
                QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "accept M"));
                HostSpeaks("첫 부탁 M", 1f);
                int reportM = AIPlanner.Cur._reqReport;
                AIPlanner.FinishAnswerForTest(w, p, 2f);

                // Build & hold N (periodic) while writer is blocked
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                AIPlanner.ReportForTest(w, p, "periodic");
                int reportN = AIPlanner.Cur.Delivery.ReportId;

                // New host order #2 arrives while N is held, then cancel N before send
                AIPlanner.Cur.HostOrderSeq++;
                var o2 = new HostOrder { Id = 2, Text = "둘째 부탁", State = "받음" };
                AIPlanner.Orders.Add(o2, null);
                AITestControl.Held = true;
                AIPlanner.TickHeldBranchForTest(3f);
                AITestControl.Held = false;

                AIExperience.OrderCalls.Clear();
                AIPlanner.SetOrderForTest(o2, "미룸", "밖 변경", "outside-change");
                AIPlanner.Disable("/ai stop", w, p);
                outsideStillM = reportN != reportM
                    && AIPlanner.Cur._reqReport == reportM && AIPlanner.Cur._reqTrigger == "host_said"
                    && AIExperience.OrderCalls.Count >= 2
                    && AIExperience.OrderCalls.TrueForAll(x => x.report == reportM && x.trigger == "host_said")
                    && AIExperience.PlanResultCalls.Exists(x => x.report == reportM && x.result == "accepted");
            }
            finally { StopWriter(writer, gate, tmpDir); }

            // T1 exact N2 time-window sequence:
            //  1) Order #1 closed, then order #2 opens via OnHostSaid while writer barrier is active.
            //  2) N2 is built carrying #2 and held unsent (d.Held == true, d.Dispatched == false).
            //  3) While N2 is held unsent, host order #3 arrives via OnHostSaid.
            //  4) Barrier releases so the SAME N2 dispatches; accepted answer with order:"follow" + orders:{"2":"follow"} applies.
            //  5) N2 HTTP body contains #2 (not #3), #2 == "따름", #3 == "받음", and report number matches via OrderCalls/PlanResult/_reqReport/body report_id.
            Harness.Reset();
            AIRecordWriter writer2 = null; ManualResetEventSlim gate2 = null; string tmpDir2 = null;
            try
            {
                QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "accept #1", "answered"));
                HostSpeaks("첫 부탁 #1", 1f);
                AIPlanner.FinishAnswerForTest(w, p, 2f);

                writer2 = StartBlockedWriter(out gate2, out tmpDir2);
                AIRecords.Writer = writer2;
                int expectedN2 = AIPlanner.Cur._reportId + 1;

                // 1 & 2: Order #2 opens via OnHostSaid -> builds N2 carrying #2 and holds behind writer barrier
                HostSpeaks("N2 당시 부탁 #2", 3f);
                var dN2 = AIPlanner.Cur.Delivery;
                bool n2HeldBefore3 = dN2 != null && dN2.ReportId == expectedN2 && dN2.Held && !dN2.Dispatched && dN2.OrderSeq == 2
                    && AIPlanner.Orders.Find(2) != null && AIPlanner.Orders.Find(2).State == "받음";

                // 3: While N2 is held unsent, host order #3 arrives via OnHostSaid
                HostSpeaks("보류 중 새 부탁 #3", 4f);
                bool n2StillHeldWith3 = ReferenceEquals(AIPlanner.Cur.Delivery, dN2) && dN2.Held && !dN2.Dispatched
                    && AIPlanner.Orders.Find(3) != null && AIPlanner.Orders.Find(3).State == "받음";

                // 4: Release writer barrier so the SAME N2 dispatches, then deliver accepted answer with order:"follow"
                gate2.Set();
                writer2.Flush(2000);
                QueueJson(AnswerJson("set", expectedN2, AIBrain.GoalRevision, "", "follow order 2", "follow",
                    "\"orders\":{\"2\":\"follow\"},\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
                AIPlanner.TickHeldBranchForTest(5f);
                bool sameN2Dispatched = ReferenceEquals(AIPlanner.Cur.Delivery, dN2) && dN2.Dispatched && !dN2.Held;

                string n2Body = AIPlanner.LastRequestBody;
                bool bodyCarries2Not3 = false;
                if (!string.IsNullOrEmpty(n2Body))
                {
                    using (var doc = JsonDocument.Parse(n2Body))
                    {
                        int bodyRid = doc.RootElement.GetProperty("report_id").GetInt32();
                        var rep = doc.RootElement.GetProperty("report");
                        var orders = TestExecInputs.WorkOf(rep).GetProperty("host_orders");
                        int hoId = orders[0].GetProperty("id").GetInt32();
                        string hoText = orders[0].GetProperty("text").GetString() ?? "";
                        bodyCarries2Not3 = bodyRid == expectedN2 && orders.GetArrayLength() == 1 && hoId == 2 && hoText == "N2 당시 부탁 #2"
                            && !n2Body.Contains("보류 중 새 부탁 #3");
                    }
                }

                AIExperience.OrderCalls.Clear();
                AIExperience.PlanResultCalls.Clear();
                AIPlanner.FinishAnswerForTest(w, p, 6f);
                var o2Now = AIPlanner.Orders.Find(2);
                var o3Now = AIPlanner.Orders.Find(3);
                orderSeqGuarded = n2HeldBefore3 && n2StillHeldWith3 && sameN2Dispatched && bodyCarries2Not3
                    && AIPlanner.Cur._reqReport == expectedN2 && AIPlanner.Cur._reqOrderSeq == 2
                    && o2Now != null && o2Now.State == "따름"
                    && o3Now != null && o3Now.State == "받음"
                    && AIExperience.OrderCalls.Exists(x => x.report == expectedN2 && x.now == "따름" && x.instruction == "N2 당시 부탁 #2")
                    && AIExperience.PlanResultCalls.Exists(x => x.report == expectedN2 && x.result == "accepted");
            }
            finally { StopWriter(writer2, gate2, tmpDir2); }

            check(outsideStillM && orderSeqGuarded,
                "RSG-H2: B-group publishes only on dispatch (cancelled N never leaks into Order/Stop; held N2 carries #2 not #3 across #3 arrival, changes #2 to '따름', leaves #3 '받음')");
        }

        // RSG-H3: PlanEnd during FinishAnswer (keep + step.stop) vs PlanEnd while waiting for in-flight response
        {
            // Case 1: Plan ends DURING FinishAnswer via keep + step.stop -> HasWaitingRequest is false -> NOT owed, deferred goal_done, 1 next-tick send
            Harness.Reset();
            Time.realtimeSinceStartup = 10f;
            AIPlanner.Cur.Plan.Set("llm:gemini#10", new List<PlanStep> { new PlanStep("gather", "CopperOre", 5) });
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:gemini#10");
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "stop step", null, "\"step\":{\"stop\":true}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            int sendsBeforeAns = UnityWebRequest.SendCalls;
            Time.realtimeSinceStartup = 11f;
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            bool duringAnsOk = AIPlanner.Cur._owedPlanTrigger == null && AIPlanner.Cur._planEndedSource == null
                && AIPlanner.PendingTriggerForTest == "goal_done"
                && UnityWebRequest.SendCalls == sendsBeforeAns;
            AIPlanner.TickPending(w, p, 11.1f);
            bool duringNextSendOk = UnityWebRequest.SendCalls == sendsBeforeAns + 1 && !AIPlanner.Pending;

            // Case 2A: Plan ends WHILE WAITING for in-flight response -> owed plan_done -> keep answer dispatches it once
            Harness.Reset();
            Time.realtimeSinceStartup = 20f;
            AIPlanner.Cur.Plan.Set("llm:gemini#20", new List<PlanStep> { new PlanStep("gather", "Wood", 3), new PlanStep("gather", "CopperOre", 5) });
            AIPlanner.Cur.Plan.Advance(); // now on step 2/2
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:gemini#20");
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "keep"));
            AIPlanner.ReportForTest(w, p, "periodic");
            int sendsWhileWait = UnityWebRequest.SendCalls;
            AIBody.Bag[ObjectID.CopperOre] = 5;
            AIGoals.CheckDone(w, p, 21f);
            bool owedSet = AIPlanner.Cur._owedPlanTrigger == "plan_done"
                && AIPlanner.Cur._planEndedSource == "llm:gemini#20"
                && UnityWebRequest.SendCalls == sendsWhileWait;
            AIPlanner.FinishAnswerForTest(w, p, 22f);
            bool owedQueuedAfterKeep = AIPlanner.PendingTriggerForTest == "plan_done";
            AIPlanner.TickPending(w, p, 22.1f);
            bool owedDispatchedOnce = UnityWebRequest.SendCalls == sendsWhileWait + 1;

            // Case 2B: Same waiting PlanEnd, but answer is set -> OwedSettle consumes it with 0 extra sends
            Harness.Reset();
            Time.realtimeSinceStartup = 30f;
            AIPlanner.Cur.Plan.Set("llm:gemini#30", new List<PlanStep> { new PlanStep("gather", "Wood", 3), new PlanStep("gather", "CopperOre", 5) });
            AIPlanner.Cur.Plan.Advance();
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:gemini#30");
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "", "new plan", null, "\"goal\":{\"do\":\"explore\",\"count\":1}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            int sendsBeforeSet = UnityWebRequest.SendCalls;
            AIBody.Bag[ObjectID.CopperOre] = 5;
            AIGoals.CheckDone(w, p, 31f);
            AIPlanner.FinishAnswerForTest(w, p, 32f);
            AIPlanner.TickPending(w, p, 32.1f);
            bool setSuppressesOwed = !AIPlanner.Pending && UnityWebRequest.SendCalls == sendsBeforeSet;

            check(duringAnsOk && duringNextSendOk && owedSet && owedQueuedAfterKeep && owedDispatchedOnce && setSuppressesOwed,
                "RSG-H3: PlanEnd during FinishAnswer defers directly without owed flag; PlanEnd while waiting records owed trigger (sent on keep, dropped on set)");
        }

        // RSG-H4 & P2: _pauseReport and Held.FirstReport across (1) unsent discard -> M accepted, (2) dispatched 409 & stale Drop,
        //              (3) normal accepted & partial limit rejected, (4) 179f/180f independent timeout literals, and (5) P2 barrier tests (Pause & Hold)
        {
            // (1) Unsent discard leaves _pauseReport=0 and Held.FirstReport=0; subsequent M marks and resumes on accept
            Harness.Reset();
            AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
            bool r1Pause = false, r1Held = false;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                AIPlanner.Cur.Plan.Set("llm:gemini#40", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 4, null, -1, -1, "take"), new PlanStep("follow", null, 0) });
                AIPlanner.Cur.Plan.Pause("wait-h4");
                AIPlanner.Cur._pausedAt = 10f; AIPlanner.Cur._pauseReport = 0;
                AIPlanner.ReportForTest(w, p, AIPlanRules.PauseTrigger);
                int idN = AIPlanner.Cur.Delivery.ReportId;
                bool unmarkedWhileHeld = AIPlanner.Cur._pauseReport == 0;
                AITestControl.Held = true; AIPlanner.TickHeldBranchForTest(11f); AITestControl.Held = false;
                bool stillZeroAfterDiscard = AIPlanner.Cur._pauseReport == 0 && AIPlanner.Cur.Plan.Paused != null;
                gate.Set(); writer.Flush(2000); AIRecords.Writer = AIRecordWriter.Inline;
                int idM = idN + 1;
                QueueJson(AnswerJson("keep", idM, AIBrain.GoalRevision, "", "resume"));
                Time.frameCount++;
                AIPlanner.TickPending(w, p, 12f);
                bool markedM = AIPlanner.Cur._pauseReport == idM;
                AIPlanner.FinishAnswerForTest(w, p, 13f);
                r1Pause = unmarkedWhileHeld && stillZeroAfterDiscard && markedM && AIPlanner.Cur.Plan.Paused == null && AIPlanner.Cur._planNext;
            }
            finally { StopWriter(writer, gate, tmpDir); }

            // Held.FirstReport unsent discard vs dispatched M
            Harness.Reset();
            writer = null; gate = null; tmpDir = null;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                AIPlanner.Cur.Plan.Set("llm:gemini#41", new List<PlanStep> { new PlanStep("gather", "Wood", 5) });
                var blk = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather Wood 5", Source = "llm:gemini#41", InPlan = true, PlanAt = 1, PlanOf = 1 });
                AIPlanner.Cur.Plan.Hold(blk, 10f);
                AIPlanner.ReportForTest(w, p, "goal_stalled");
                int idN = AIPlanner.Cur.Delivery.ReportId;
                bool zeroWhileHeld = AIPlanner.Cur.Plan.Held.FirstReport == 0;
                AITestControl.Held = true; AIPlanner.TickHeldBranchForTest(11f); AITestControl.Held = false;
                bool zeroAfterDiscard = AIPlanner.Cur.Plan.Held.FirstReport == 0;
                gate.Set(); writer.Flush(2000); AIRecords.Writer = AIRecordWriter.Inline;
                Time.frameCount++;
                AIPlanner.TickPending(w, p, 12f);
                int idM = AIPlanner.Cur.Delivery.ReportId;
                r1Held = zeroWhileHeld && zeroAfterDiscard && idM != idN && AIPlanner.Cur.Plan.Held.FirstReport == idM;
            }
            finally { StopWriter(writer, gate, tmpDir); }

            // (2) Dispatched then stale Drop (Pause & Held) + 409 (Held) -> PauseSettle resumes immediately, Held.FirstReport stays 1
            Harness.Reset();
            AIPlanner.Cur.Plan.Set("llm:gemini#42", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 4, null, -1, -1, "take"), new PlanStep("follow", null, 0) });
            AIPlanner.Cur.Plan.Pause("wait-stale"); AIPlanner.Cur._pausedAt = 10f;
            int revStale = AIBrain.GoalRevision;
            QueueJson(AnswerJson("set", 1, revStale, "", "stale", null, "\"goal\":{\"do\":\"explore\",\"count\":1}"));
            AIPlanner.ReportForTest(w, p, AIPlanRules.PauseTrigger);
            AIVitals.Downs++;
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool r2StalePause = AIPlanner.Cur.Plan.Paused == null && AIPlanner.Cur._planNext;

            Harness.Reset();
            AIPlanner.Cur.Plan.Set("llm:gemini#42h", new List<PlanStep> { new PlanStep("gather", "Wood", 5) });
            AIPlanner.Cur.Plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather Wood 5", Source = "llm:gemini#42h", InPlan = true, PlanAt = 1, PlanOf = 1 }), 10f);
            int revHeldStale = AIBrain.GoalRevision;
            QueueJson(AnswerJson("set", 1, revHeldStale, "", "stale", null, "\"goal\":{\"do\":\"explore\",\"count\":1}"));
            AIPlanner.ReportForTest(w, p, "goal_stalled");
            AIVitals.Downs++;
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool r2HeldStaleDrop = AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.FirstReport == 1;

            Harness.Reset();
            AIPlanner.Cur.Plan.Set("llm:gemini#43", new List<PlanStep> { new PlanStep("gather", "Wood", 5) });
            AIPlanner.Cur.Plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather Wood 5", Source = "llm:gemini#43", InPlan = true, PlanAt = 1, PlanOf = 1 }), 10f);
            QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
            AIPlanner.ReportForTest(w, p, "goal_stalled");
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool r2Held409 = AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.FirstReport == 1;

            // (3a) Normal accepted on Held plan ("ask" keeps Held with FirstReport==1; subsequent report #2 keeps FirstReport==1 and "keep" resumes)
            Harness.Reset();
            AIPlanner.Cur.Plan.Set("llm:gemini#43n", new List<PlanStep> { new PlanStep("gather", "Wood", 5) });
            AIPlanner.Cur.Plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather Wood 5", Source = "llm:gemini#43n", InPlan = true, PlanAt = 1, PlanOf = 1 }), 10f);
            QueueJson(AnswerJson("ask", 1, AIBrain.GoalRevision, "어떻게 할까요?", "ask on held"));
            AIPlanner.ReportForTest(w, p, "goal_stalled");
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool r3HeldAsk = AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.FirstReport == 1;
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "resume held"));
            AIPlanner.ReportForTest(w, p, "periodic");
            bool r3HeldNoOverwrite = AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.FirstReport == 1;
            AIPlanner.FinishAnswerForTest(w, p, 13f);
            bool r3HeldNormal = r3HeldAsk && r3HeldNoOverwrite && !AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Active && AIPlanner.Cur._planNext;

            // (3b) PartialLimitRejected after dispatch resumes paused plan immediately AND keeps Held.FirstReport == 1 on held plan
            Harness.Reset();
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "a", State = "따름", Source = "llm:gemini#44" }, null);
            AIPlanner.Orders.Add(new HostOrder { Id = 2, Text = "b", State = "따름", Source = "llm:gemini#44" }, null);
            AIPlanner.Cur.Plan.Set("llm:gemini#44", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 4, null, -1, -1, "take"), new PlanStep("follow", null, 0) });
            AIPlanner.Cur.Plan.Pause("wait-partial"); AIPlanner.Cur._pausedAt = 10f;
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "", "limit", null, "\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]"));
            AIPlanner.ReportForTest(w, p, AIPlanRules.PauseTrigger);
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool r3PartialPause = AIPlanner.Cur.Plan.Paused == null && AIPlanner.Cur._planNext;

            Harness.Reset();
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "상한a", State = "받음" }, null);
            AIPlanner.Orders.Add(new HostOrder { Id = 2, Text = "상한b", State = "받음" }, null);
            AIPlanner.Cur.HostOrderSeq = 2;
            AIPlanner.Cur.Plan.Set("llm:gemini#44h", new List<PlanStep> { new PlanStep("gather", "Wood", 5) });
            AIPlanner.Cur.Plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather Wood 5", Source = "llm:gemini#44h", InPlan = true, PlanAt = 1, PlanOf = 1 }), 10f);
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "", "limit-held", "follow",
                "\"orders\":{\"1\":\"follow\"},\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]"));
            AIPlanner.ReportForTest(w, p, "goal_stalled");
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            bool r3HeldPartial = AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.FirstReport == 1 && AIPlanner.Cur.LastAnsweredReportId == 1;

            // (4) 180s elapsed (independent numeric literals 179f and 180f) resumes paused plan without answer; Held.FirstReport stays 1
            Harness.Reset();
            AIPlanner.Cur.Plan.Set("llm:gemini#45", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 4, null, -1, -1, "take"), new PlanStep("follow", null, 0) });
            AIPlanner.Cur.Plan.Pause("wait-180"); AIPlanner.Cur._pausedAt = 10f;
            AIPlanner.ReportForTest(w, p, AIPlanRules.PauseTrigger);
            AIPlanner.PauseSettle(-1, 10f + 179f);
            bool stillWait179 = AIPlanner.Cur.Plan.Paused != null && !AIPlanRules.PauseEnds(true, AIPlanner.Cur._pauseReport, -1, 179f);
            AIPlanner.PauseSettle(-1, 10f + 180f);
            bool resumed180 = AIPlanner.Cur.Plan.Paused == null && AIPlanner.Cur._planNext && AIPlanRules.PauseEnds(true, 1, -1, 180f);

            Harness.Reset();
            AIPlanner.Cur.Plan.Set("llm:gemini#45h", new List<PlanStep> { new PlanStep("gather", "Wood", 5) });
            AIPlanner.Cur.Plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather Wood 5", Source = "llm:gemini#45h", InPlan = true, PlanAt = 1, PlanOf = 1 }), 10f);
            AIPlanner.ReportForTest(w, p, "goal_stalled");
            AIPlanner.PauseSettle(-1, 10f + 179f);
            AIPlanner.PauseSettle(-1, 10f + 180f);
            bool r4Held180 = AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.FirstReport == 1;

            // (5a) P2 barrier test (Pause): N built while plan is active (NOT paused) and held in barrier -> plan pauses while N sits in barrier ->
            //      N dispatches & answers keep -> _pauseReport stays 0 & plan does NOT resume prematurely -> M built carrying pause -> M stamps & resumes!
            Harness.Reset();
            writer = null; gate = null; tmpDir = null;
            bool p2PauseOk = false;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                AIPlanner.Cur.Plan.Set("llm:gemini#p2p", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 4, null, -1, -1, "take"), new PlanStep("follow", null, 0) });
                AIPlanner.ReportForTest(w, p, "periodic");
                int idN = AIPlanner.Cur.Delivery.ReportId;
                bool nHeld = AIPlanner.Cur.Delivery.Held && !AIPlanner.Cur.Delivery.Dispatched;
                // Plan pauses AFTER N was built, while N sits in writer barrier
                AIPlanner.Cur.Plan.Pause("plan_step_unused");
                AIPlanner.Cur._pausedAt = 10f;
                AIPlanner.Cur._pauseReport = 0;
                gate.Set(); writer.Flush(2000); AIRecords.Writer = AIRecordWriter.Inline;
                QueueJson(AnswerJson("keep", idN, AIBrain.GoalRevision, "", "keep-N"));
                AIPlanner.TickHeldBranchForTest(11f);
                bool zeroOnNDispatch = AIPlanner.Cur._pauseReport == 0;
                AIPlanner.FinishAnswerForTest(w, p, 12f);
                bool notResumedByN = AIPlanner.Cur._pauseReport == 0 && AIPlanner.Cur.Plan.Paused != null && !AIPlanner.Cur._planNext;
                // Now build & dispatch M carrying the pause
                int idM = idN + 1;
                QueueJson(AnswerJson("keep", idM, AIBrain.GoalRevision, "", "keep-M"));
                AIPlanner.ReportForTest(w, p, AIPlanRules.PauseTrigger);
                bool stampedByM = AIPlanner.Cur._pauseReport == idM;
                AIPlanner.FinishAnswerForTest(w, p, 13f);
                p2PauseOk = nHeld && zeroOnNDispatch && notResumedByN && stampedByM
                    && AIPlanner.Cur.Plan.Paused == null && AIPlanner.Cur._planNext && AIPlanner.Cur._pauseReport == 0;
            }
            finally { StopWriter(writer, gate, tmpDir); }

            // (5b) P2 barrier test (Hold): N built while plan is active (NOT held) and held in barrier -> plan becomes Held while N sits in barrier ->
            //      N dispatches & answers keep -> Held.FirstReport stays 0 & held plan does NOT resume prematurely -> M built carrying hold -> M stamps & resumes!
            Harness.Reset();
            writer = null; gate = null; tmpDir = null;
            bool p2HeldOk = false;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                AIPlanner.Cur.Plan.Set("llm:gemini#p2h", new List<PlanStep> { new PlanStep("gather", "Wood", 5) });
                AIPlanner.ReportForTest(w, p, "periodic");
                int idN = AIPlanner.Cur.Delivery.ReportId;
                bool nHeld = AIPlanner.Cur.Delivery.Held && !AIPlanner.Cur.Delivery.Dispatched;
                // Plan becomes Held AFTER N was built, while N sits in writer barrier
                var blk = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather Wood 5", Source = "llm:gemini#p2h", InPlan = true, PlanAt = 1, PlanOf = 1 });
                AIPlanner.Cur.Plan.Hold(blk, 10f);
                gate.Set(); writer.Flush(2000); AIRecords.Writer = AIRecordWriter.Inline;
                QueueJson(AnswerJson("keep", idN, AIBrain.GoalRevision, "", "keep-N"));
                AIPlanner.TickHeldBranchForTest(11f);
                bool zeroOnNDispatch = AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.FirstReport == 0;
                AIPlanner.FinishAnswerForTest(w, p, 12f);
                bool notResumedByN = AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.FirstReport == 0 && !AIPlanner.Cur._planNext;
                // Now build & dispatch M carrying the hold
                int idM = idN + 1;
                QueueJson(AnswerJson("keep", idM, AIBrain.GoalRevision, "", "keep-M"));
                AIPlanner.ReportForTest(w, p, "goal_stalled");
                bool stampedByM = AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.FirstReport == idM;
                AIPlanner.FinishAnswerForTest(w, p, 13f);
                p2HeldOk = nHeld && zeroOnNDispatch && notResumedByN && stampedByM
                    && !AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Active && AIPlanner.Cur._planNext;
            }
            finally { StopWriter(writer, gate, tmpDir); }

            check(r1Pause && r1Held && r2StalePause && r2HeldStaleDrop && r2Held409
                  && r3HeldNormal && r3PartialPause && r3HeldPartial
                  && stillWait179 && resumed180 && r4Held180
                  && p2PauseOk && p2HeldOk,
                "RSG-H4/P2: _pauseReport & Held.FirstReport verified across stale Drop, normal accepted, partial reject, 179f/180f literals, and P2 barrier Pause/Hold non-premature resume");
        }

        // RSG-H6a (T3): send-fail (409) on report N carrying an opportunity -> still unreviewed -> M accepted -> Reviewed
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 10f;
            SeedExpOpportunity(ObjectID.CopperOre, 5, 5);
            QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
            AIPlanner.ReportForTest(w, p, "periodic");
            int ridN = AIPlanner.Cur.Delivery.ReportId;
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            var ledger = GetExpLedger();
            var cuCand = new List<AICandidate> { new AICandidate { kind = "mine", key = "mine:5,5", itemId = ObjectID.CopperOre, tile = new Unity.Mathematics.int2(5, 5) } };
            AIExpedition.Compose(w, p, new AIObservation(), new List<AICandidate>(cuCand));
            bool unreviewedAfterFail = !HasPendingReport(ledger, ridN) && !ledger.Reviewed("CopperOre@5,5");

            Time.realtimeSinceStartup = 16f;
            QueueJson(AnswerJson("keep", ridN + 1, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.TickPending(w, p, 16f);
            AIPlanner.FinishAnswerForTest(w, p, 17f);
            AIExpedition.Compose(w, p, new AIObservation(), new List<AICandidate>(cuCand));
            check(unreviewedAfterFail && !HasPendingReport(ledger, ridN + 1) && ledger.Reviewed("CopperOre@5,5"),
                "RSG-H6a: 409 discards the pending expedition copy and keeps the opportunity unreviewed until the next accepted report");
        }

        // RSG-P4 (T3): Plan P completes last step while N is held unsent -> TickHeldRequest revStale clears owed state & upgrades pending to plan_done ->
        //              next tick sends M (1st and only end report) -> M answers keep -> total end-report dispatches == 1, no duplicate plan_done
        {
            Harness.Reset();
            AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                Time.realtimeSinceStartup = 10f;
                const string planSrc = "llm:gemini#p4";
                AIPlanner.Cur.Plan.Set(planSrc, new List<PlanStep> { new PlanStep("gather", "Wood", 3), new PlanStep("gather", "CopperOre", 5) });
                AIPlanner.Cur.Plan.Advance();
                AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, planSrc);
                AIPlanner.ReportForTest(w, p, "periodic");
                bool nHeld = AIPlanner.Cur.Delivery != null && AIPlanner.Cur.Delivery.Held && !AIPlanner.Cur.Delivery.Dispatched
                    && AIPlanner.Cur.Delivery.PlanSource == planSrc;

                // Complete P's last step while N is held unsent
                AIBody.Bag[ObjectID.CopperOre] = 5;
                AIGoals.CheckDone(w, p, 11f);
                bool owedRecorded = AIPlanner.Cur._owedPlanTrigger == "plan_done" && AIPlanner.Cur._planEndedSource == planSrc
                    && !AIPlanner.Cur.Plan.Active && UnityWebRequest.SendCalls == 0;

                // TickHeldRequest discards N as revStale, transfers owed plan_done to _pendingTrigger and clears owed state
                AIPlanner.TickHeldBranchForTest(12f);
                bool owedClearedOnDiscard = !AIPlanner.HasInFlightForTest && UnityWebRequest.SendCalls == 0
                    && AIPlanner.Cur._owedPlanTrigger == null && AIPlanner.Cur._planEndedSource == null
                    && AIPlanner.PendingTriggerForTest == "plan_done";

                // Release barrier, send M (1st and only end report), answer keep, tick again -> total dispatches == 1, no duplicate
                gate.Set(); writer.Flush(2000); AIRecords.Writer = AIRecordWriter.Inline;
                QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "ok"));
                Time.frameCount++;
                AIPlanner.TickPending(w, p, 12f);
                bool mSentPlanDone = UnityWebRequest.SendCalls == 1 && RequestTrigger(AIPlanner.LastRequestBody) == "plan_done";
                AIPlanner.FinishAnswerForTest(w, p, 13f);
                AIPlanner.TickPending(w, p, 13.1f);
                check(nHeld && owedRecorded && owedClearedOnDiscard && mSentPlanDone
                      && UnityWebRequest.SendCalls == 1 && AIPlanner.PendingTriggerForTest == null
                      && AIPlanner.Cur._owedPlanTrigger == null && AIPlanner.Cur._planEndedSource == null,
                    "RSG-P4: PlanEnd during held N transfers owed plan_done once on revStale discard and dispatches exactly 1 end report with zero duplicate");
            }
            finally { StopWriter(writer, gate, tmpDir); }
        }

        // RSG-H5 (T2): HoldTrigger (>=) vs RestoreTrigger (>) across DropRequestForHold/TickHeldRequest S1&S2/SendHeldRequest<3,
        //              ALL 6 P1 direct-assignment competing-trigger paths (host_said vs host_goal -> next HTTP body trigger == "host_said"),
        //              and tidy_ask exact body placement
        {
            // Direction 1: HoldTrigger (>=) accepts newer equal-priority trigger during hold
            Harness.Reset();
            AITestControl.Held = true;
            AIPlanner.ReportForTest(w, p, "host_said");
            bool holdFirst = AIPlanner.PendingTriggerForTest == "host_said";
            AIPlanner.ReportForTest(w, p, "host_goal");
            bool holdNewerEqual = AIPlanner.PendingTriggerForTest == "host_goal";
            AIPlanner.ReportForTest(w, p, "goal_done");
            bool holdLowerIgnored = AIPlanner.PendingTriggerForTest == "host_goal";
            AITestControl.Held = false;

            // Direction 2: RestoreTrigger (>) on command-cancel / unsent-discard does NOT overwrite newer equal-priority host_goal,
            //              but DOES beat lower-priority goal_done
            Harness.Reset();
            AIPlanner.ReportForTest(w, p, "host_said");
            AIPlanner.ReportForTest(w, p, "host_goal");
            AIPlanner.DropRequestForHold("test-hold");
            bool restoreKeepsNewerEqual = AIPlanner.PendingTriggerForTest == "host_goal";

            Harness.Reset();
            AIPlanner.ReportForTest(w, p, "host_said");
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.DropRequestForHold("test-hold");
            bool restoreBeatsLower = AIPlanner.PendingTriggerForTest == "host_said";

            // RestoreTrigger (>) on TickHeldRequest S1 (revStale), TickHeldRequest S2 (Held), and SendHeldRequest (<3rd try)
            bool restoreS1Keeps = false, restoreS2Keeps = false, restoreHeldSendKeeps = false;
            {
                Harness.Reset();
                AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
                try
                {
                    writer = StartBlockedWriter(out gate, out tmpDir); AIRecords.Writer = writer;
                    AIPlanner.ReportForTest(w, p, "host_said");
                    AIPlanner.ReportForTest(w, p, "host_goal");
                    AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "other");
                    AIPlanner.TickHeldBranchForTest(5f);
                    restoreS1Keeps = AIPlanner.PendingTriggerForTest == "host_goal";
                }
                finally { StopWriter(writer, gate, tmpDir); }
            }
            {
                Harness.Reset();
                AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
                try
                {
                    writer = StartBlockedWriter(out gate, out tmpDir); AIRecords.Writer = writer;
                    AIPlanner.ReportForTest(w, p, "host_said");
                    AIPlanner.ReportForTest(w, p, "host_goal");
                    AITestControl.Held = true;
                    AIPlanner.TickHeldBranchForTest(5f);
                    AITestControl.Held = false;
                    restoreS2Keeps = AIPlanner.PendingTriggerForTest == "host_goal";
                }
                finally { StopWriter(writer, gate, tmpDir); }
            }
            {
                Harness.Reset();
                AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
                try
                {
                    writer = StartBlockedWriter(out gate, out tmpDir); AIRecords.Writer = writer;
                    UnityWebRequest.OnSend = () => throw new InvalidOperationException("held-send-fail");
                    AIPlanner.ReportForTest(w, p, "host_said");
                    AIPlanner.ReportForTest(w, p, "host_goal");
                    AIPlanner.SendHeldForTest(5f);
                    restoreHeldSendKeeps = AIPlanner.TriesForTest == 1 && AIPlanner.PendingTriggerForTest == "host_goal";
                }
                finally { StopWriter(writer, gate, tmpDir); }
            }

            // Direction 3 (T2): ALL 6 P1 direct-assignment competing-trigger paths (host_said sent -> host_goal arrives while waiting ->
            //                   response fails/re-asks -> retry sends -> actual HTTP request body "trigger" == "host_said")
            // 1) 409
            Harness.Reset(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 10f;
            QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
            AIPlanner.ReportForTest(w, p, "host_said");
            AIPlanner.ReportForTest(w, p, "host_goal");
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            Time.realtimeSinceStartup = 15f;
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.TickPending(w, p, 15f);
            bool p1Compete409 = RequestReportId(AIPlanner.LastRequestBody) == 2 && RequestTrigger(AIPlanner.LastRequestBody) == "host_said";

            // 2) the bridge's error "timeout"
            Harness.Reset(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 10f;
            QueueJson("{\"error\":\"timeout\",\"detail\":\"timeout: claude\"}");
            AIPlanner.ReportForTest(w, p, "host_said");
            AIPlanner.ReportForTest(w, p, "host_goal");
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            Time.realtimeSinceStartup = 40f;
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.TickPending(w, p, 40f);
            bool p1CompeteTimeout = RequestReportId(AIPlanner.LastRequestBody) == 2 && RequestTrigger(AIPlanner.LastRequestBody) == "host_said";

            // 3) connection failure (ConnectionError && code == 0)
            Harness.Reset(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 10f;
            QueueError(UnityWebRequest.Result.ConnectionError, 0, "Cannot connect to destination host");
            AIPlanner.ReportForTest(w, p, "host_said");
            AIPlanner.ReportForTest(w, p, "host_goal");
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            Time.realtimeSinceStartup = 130f;
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.TickPending(w, p, 130f);
            bool p1CompeteConnFail = RequestReportId(AIPlanner.LastRequestBody) == 2 && RequestTrigger(AIPlanner.LastRequestBody) == "host_said";

            // 4) parse (1st AskAgainNow)
            Harness.Reset(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 10f;
            QueueJson("{\"error\":\"parse\",\"detail\":\"bad syntax\"}", 200);
            AIPlanner.ReportForTest(w, p, "host_said");
            AIPlanner.ReportForTest(w, p, "host_goal");
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.TickPending(w, p, 10f);
            bool p1CompeteParse = RequestReportId(AIPlanner.LastRequestBody) == 2 && RequestTrigger(AIPlanner.LastRequestBody) == "host_said";

            // 5) host stale AskAgain
            Harness.Reset(); Time.realtimeSinceStartup = 10f;
            int revCompStale = AIBrain.GoalRevision;
            QueueJson(AnswerJson("set", 1, revCompStale, "알겠어요", "stale", "follow", "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            HostSpeaks("구리 캐줘", 10f);
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "other");
            AIPlanner.ReportForTest(w, p, "host_goal");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.TickPending(w, p, 11f);
            bool p1CompeteStaleAsk = RequestReportId(AIPlanner.LastRequestBody) == 2 && RequestTrigger(AIPlanner.LastRequestBody) == "host_said";

            // 6) first refusedAll (forHost && IsHostTrigger)
            Harness.Reset(); Time.realtimeSinceStartup = 10f;
            AIPlanner.TestCheckGoalHook = (d, it, cnt) => "실행 불가";
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "시도1", "refused", "follow", "\"goal\":{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":5}"));
            HostSpeaks("구리 좀 캐와", 10f);
            AIPlanner.ReportForTest(w, p, "host_goal");
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.TickPending(w, p, 11f);
            bool p1CompeteRefusedAll = RequestReportId(AIPlanner.LastRequestBody) == 2 && RequestTrigger(AIPlanner.LastRequestBody) == "host_said";

            // tidy_ask Case A: same trigger re-sent (goal_done -> 409 -> goal_done) carries tidy_ask ONCE on re-sent body, not on 3rd
            Harness.Reset();
            AITestSwitches.ChestSortActive = true;
            AIPlanner.BagTidyTestHasGear = true;
            AIPlanner.Cur.BagTidy.EndAsk = true;
            QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
            AIPlanner.ReportForTest(w, p, "goal_done");
            bool tidyBody1 = RequestHasTidyAsk(AIPlanner.LastRequestBody);
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.TickPending(w, p, 15f);
            bool tidyBody2Same = RequestHasTidyAsk(AIPlanner.LastRequestBody);
            AIPlanner.FinishAnswerForTest(w, p, 16f);
            QueueJson(AnswerJson("keep", 3, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.ReportForTest(w, p, "goal_done");
            bool tidyBody3None = !RequestHasTidyAsk(AIPlanner.LastRequestBody);

            // tidy_ask Case B: higher-priority trigger (host_said) wins over lost goal_done -> host_said body does NOT carry tidy_ask
            Harness.Reset();
            AITestSwitches.ChestSortActive = true;
            AIPlanner.BagTidyTestHasGear = true;
            AIPlanner.Cur.BagTidy.EndAsk = true;
            QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
            AIPlanner.ReportForTest(w, p, "goal_done");
            bool tidyB1 = RequestHasTidyAsk(AIPlanner.LastRequestBody);
            AIPlanner.ReportForTest(w, p, "host_said"); // higher priority arrives while goal_done is in flight
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.TickPending(w, p, 15f);
            bool tidyB2HostNoTidy = !RequestHasTidyAsk(AIPlanner.LastRequestBody);

            // tidy_ask Case C: parse 1st error queues "retry" -> retry body carries tidy_ask ONCE
            Harness.Reset();
            AITestSwitches.ChestSortActive = true;
            AIPlanner.BagTidyTestHasGear = true;
            AIPlanner.Cur.BagTidy.EndAsk = true;
            QueueJson("{\"error\":\"parse\",\"detail\":\"bad\"}", 200);
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.TickPending(w, p, 10f);
            bool tidyCRetry = RequestHasTidyAsk(AIPlanner.LastRequestBody);
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            QueueJson(AnswerJson("keep", 3, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.ReportForTest(w, p, "retry");
            bool tidyCNextNone = !RequestHasTidyAsk(AIPlanner.LastRequestBody);

            check(holdFirst && holdNewerEqual && holdLowerIgnored
                  && restoreKeepsNewerEqual && restoreBeatsLower
                  && restoreS1Keeps && restoreS2Keeps && restoreHeldSendKeeps
                  && p1Compete409 && p1CompeteTimeout && p1CompeteConnFail && p1CompeteParse && p1CompeteStaleAsk && p1CompeteRefusedAll
                  && tidyBody1 && tidyBody2Same && tidyBody3None
                  && tidyB1 && tidyB2HostNoTidy
                  && tidyCRetry && tidyCNextNone,
                "RSG-H5/T2: HoldTrigger (>=), RestoreTrigger (>) across hold/S1/S2/held-send, all 6 P1 competing-trigger paths emitting host_said in HTTP body, and tidy_ask placement");
        }

        // RSG-G2H8: C23 GoalCondition pair (progress obs removed by result R, never revives on Lost), local observation (notifyUpper:false -> 0 events), H8 max-Seq monotonic boundary
        {
            // Case 1 (C23 pair + #11 headless): GoalCondition InFlight + matching result R -> Lost -> next report has O 0, R 1; empty/General preserved
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:gemini#1");
            AIBrain.ObserveGoalCondition("구리 5/5 확보");
            AIBrain.ObserveExecution("구리 5/5 확보", null, notifyUpper: true); // General with same text must stay
            var beforeResultLines = AIPlanner.EventsSnapshotForTest();
            bool headlessProgress = beforeResultLines.Count == 2
                && beforeResultLines[0] == "실행 관측(목표 조건 관측: 구리 5/5 확보)"
                && !beforeResultLines[0].Contains("[현재 목표")
                && beforeResultLines[1] == "실행 관측(구리 5/5 확보)";
            QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
            AIPlanner.ReportForTest(w, p, "periodic");
            // While GoalCondition is InFlight, matching result R arrives (removes GoalCondition from InFlight, adds R to Pending)
            var res = AIStepResult.Decide(new StepEndIn { Path = StepPath.Finished, Step = "gather CopperOre 5", Source = "llm:gemini#1", Detail = "구리 5/5 확보", DoneN = -1, GroundCut = -1, HeldCut = -1 });
            AIPlanner.Settle(w, p, res, queue: true);
            AIPlanner.FinishAnswerForTest(w, p, 10f); // 409 -> Lost()
            var evAfterResult = AIPlanner.EventsSnapshotForTest();
            bool g2Result = headlessProgress
                && !evAfterResult.Exists(x => x.Contains("목표 조건 관측:"))
                && evAfterResult.Exists(x => x == "실행 관측(구리 5/5 확보)")
                && evAfterResult.Count == 2;

            // Case 2 (Whitelist boundary + C8 removed): default ObserveExecution stores the condition and wakes evaluation without an event
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:gemini#2");
            var probeSkill = new ProbeSkill("mine:1,1") { Name = "통로 탐색", Run = 9 };
            AIBrain.ObserveExecution("통로 탐색: 갈래길 확인", probeSkill);
            bool wlBlocked = AIPlanner.PendingEventRecordsForTest().Count == 0
                && AIBrain.RetainedExecutionReason == "통로 탐색: 갈래길 확인"
                && AIBrain.RetainedExecutionSkillName == "통로 탐색"
                && AIBrain.RetainedNeedSkillName == "통로 탐색"
                && AIBrain._needCall
                && AIBrain.ExecutionObservation.Contains("통로 탐색: 갈래길 확인");

            // Case 3 & 4 (H8): max-Seq GoalCondition removed while InFlight (leaving InFlightCount==0), then Accepted -> LastAnsweredEventSeq keeps pre-removal max; empty next report never rewinds
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:gemini#3");
            AIBrain.ObserveGoalCondition("sole-max-seq");
            long maxSeqBefore = AIPlanner.Cur.Events.LastSeq;
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.ReportForTest(w, p, "periodic");
            int removedSole = AIPlanner.Cur.Events.RemovePendingAndInFlight(ev =>
                ev != null && ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.GoalCondition && ev.ObsText == "sole-max-seq");
            bool emptyInFlight = !AIPlanner.Cur.Events.HasInFlight && AIPlanner.Cur.Events.InFlightCount == 0;
            AIPlanner.FinishAnswerForTest(w, p, 10f);
            long boundaryAfterSoleRemoved = AIPlanner.Cur.LastAnsweredEventSeq;

            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision, "", "empty ok"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 15f);
            bool h8Monotonic = removedSole == 1 && emptyInFlight
                && boundaryAfterSoleRemoved == maxSeqBefore && maxSeqBefore > 0
                && AIPlanner.Cur.LastAnsweredEventSeq == maxSeqBefore;

            check(g2Result && wlBlocked && h8Monotonic,
                "RSG-G2H8: C23 GoalCondition pair removes on result and keeps General, the skill observation wakes evaluation without adding an event, and max-Seq removal preserves LastAnsweredEventSeq");
        }
    }

    private static void RunLegacyGuardsP3P4AndRouteBlocked(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        // P3 (1B): Accepted removes pre-build events while preserving post-build events and newer ChestHostEvent generation
        {
            Harness.Reset();
            QueueMarkerEvent("ev-before-1b");
            AIPlanner.NoteChestHostEvent();
            AIPlanner.AfterBuildReportHook = _ =>
            {
                QueueMarkerEvent("ev-after-1b");
                AIPlanner.NoteChestHostEvent();
            };
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 5f);
            var rem1B = AIPlanner.EventsSnapshotForTest();
            check(rem1B.Count == 1 && rem1B[0] == MarkerText("ev-after-1b") && AIPlanner.Cur.ChestHostEvent,
                "P3 1B: Accepted settlement consumes pre-build events while preserving post-build events and newer ChestHostEvent generation");
        }

        // P3 (1C): Accepted clears ChestHostEvent when generation is unchanged after BuildReport while keeping post-build events
        {
            Harness.Reset();
            QueueMarkerEvent("ev-before-1c");
            AIPlanner.NoteChestHostEvent();
            AIPlanner.AfterBuildReportHook = _ => QueueMarkerEvent("ev-after-1c");
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 5f);
            var rem1C = AIPlanner.EventsSnapshotForTest();
            check(rem1C.Count == 1 && rem1C[0] == MarkerText("ev-after-1c") && !AIPlanner.Cur.ChestHostEvent,
                "P3 1C: Accepted settlement clears ChestHostEvent on unchanged generation while keeping post-build events");
        }

        // 2A & 2B & 2C & 2D: Held report lifecycle + S4 DownGoalGen + G2 cancel during hold + settlement on Accepted (not on Send!)
        {
            Harness.Reset();
            AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.TinOre, "주석", 5, "llm:a#1");
                AIBrain.ObserveGoalCondition("주석 5/5 확보");
                QueueMarkerEvent("ev-captured-2");
                AIPlanner.NoteChestHostEvent();
                AddHostChat("보류 전 말", 1f);
                AIPlanner.Cur.DownGoal = "gather TinOre 5";
                AIPlanner.Cur.DownGoalGen = 1;
                AIPlanner.ReportForTest(w, p, "periodic");

                bool heldState = AIPlanner.Cur.Delivery != null && AIPlanner.Cur.Delivery.Held && !AIPlanner.Cur.Delivery.Dispatched
                    && AIPlanner.Cur.Events.InFlightCount == 2 && AIPlanner.Cur.ChestHostEvent && AIPlanner.Cur._chatSeen == 0;

                int cancelled = AIPlanner.Cur.Events.RemovePendingAndInFlight(ev =>
                    ev != null && ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.GoalCondition && ev.ObsText == "주석 5/5 확보");
                QueueMarkerEvent("ev-added-during-hold");
                AIPlanner.NoteChestHostEvent();
                int seqDuringHold = AddHostChat("보류 중 새 말", 2f);
                QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "ok"));
                AIPlanner.SendHeldForTest(3f);
                // After Send (before Answer): chatSeen and DownGoal must NOT settle yet!
                bool notSettledOnSend = AIPlanner.Cur._chatSeen == 0 && AIPlanner.Cur.DownGoal == "gather TinOre 5";
                AIPlanner.FinishAnswerForTest(w, p, 4f);

                var rem = AIPlanner.EventsSnapshotForTest();
                check(heldState && notSettledOnSend && cancelled == 1
                      && rem.Count == 1 && rem[0] == MarkerText("ev-added-during-hold")
                      && AIPlanner.Cur.ChestHostEvent
                      && AIPlanner.Cur._chatSeen == seqDuringHold - 1
                      && AIPlanner.Cur.DownGoal == null,
                    "2A-2C: held report settles events/chat/DownGoal only on Accepted (not Gather or Send), respects front cancellation, and keeps newer hold-time state");
            }
            finally { StopWriter(writer, gate, tmpDir); }

            // 2D + S4: DownGoalGen bumped during in-flight preserves newer DownGoal on Accepted
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.Wood, "나무", 5, "llm:a#2");
            AIVitals.Downs = 1;
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.OnBackUp(w, p);
            // Newer down while report #1 is in flight bumps DownGoalGen
            AIPlanner.Cur.DownGoal = "gather CopperOre 9";
            AIPlanner.Cur.DownGoalGen++;
            AIPlanner.FinishAnswerForTest(w, p, 5f);
            check(AIPlanner.Cur.DownGoal == "gather CopperOre 9",
                "2D/S4: Accepted settlement preserves newer DownGoal when DownGoalGen advanced after Gather");
        }

        // P4 (2E): Tick held branch keeps waiting while writer is blocked, sends once after Flush, then falls through + source layout pin
        {
            Harness.Reset();
            AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
            try
            {
                writer = StartBlockedWriter(out gate, out tmpDir);
                AIRecords.Writer = writer;
                QueueMarkerEvent("ev-tick-held");
                AIPlanner.ReportForTest(w, p, "periodic");
                bool blockedReturned = AIPlanner.TickHeldBranchForTest(1f);
                check(blockedReturned && UnityWebRequest.SendCalls == 0 && AIPlanner.Cur.Delivery != null && AIPlanner.Cur.Delivery.Held,
                    "P4 2E: Tick held branch returns early without sending while record writer barrier is not done");

                gate.Set();
                bool flushed = AIRecords.Writer.Flush(2000);
                bool sentReturned = AIPlanner.TickHeldBranchForTest(2f);
                bool afterSentReturned = AIPlanner.TickHeldBranchForTest(3f);
                check(flushed && sentReturned && AIPlanner.Cur.Delivery != null && !AIPlanner.Cur.Delivery.Held && UnityWebRequest.SendCalls == 1 && !afterSentReturned,
                    "P4 2E: Tick held branch sends held report once after writer Flush and falls through on subsequent ticks");

                string plannerSrc = ReadPlannerSource();
                int heldIdx = plannerSrc.IndexOf("using (AIFrameProf.S(\"pl.held\"))\n        if (S.Delivery != null && S.Delivery.Held)\n", StringComparison.Ordinal);
                string heldBlock = heldIdx >= 0 ? plannerSrc.Substring(heldIdx, Math.Min(220, plannerSrc.Length - heldIdx)) : "";
                check(heldIdx >= 0 && heldBlock.Contains("TickHeldRequest(now);") && heldBlock.Contains("return;"),
                    "P4 2E: AIPlanner.Tick keeps pl.held newline layout with TickHeldRequest(now) call and early return");
            }
            finally { StopWriter(writer, gate, tmpDir); }
        }

        // 3A: Real FinishAnswer -> Answer -> Apply -> ApplyStep(stop) -> EndByStop defers goal_done until after FinishAnswer
        {
            Harness.Reset();
            Time.realtimeSinceStartup = 50f;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:a#1");
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "stop step", null, "\"step\":{\"stop\":true}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            int sendsBefore = UnityWebRequest.SendCalls;
            AIPlanner.FinishAnswerForTest(w, p, 50f);
            bool deferredOk = !AIPlanner.Cur._inAnswer && UnityWebRequest.SendCalls == sendsBefore
                && AIPlanner.PendingTriggerForTest == "goal_done" && Math.Abs(AIPlanner.RetryAtForTest - 50f) < 0.01f;
            AIPlanner.TickPending(w, p, 50.1f);
            check(deferredOk && UnityWebRequest.SendCalls == sendsBefore + 1 && !AIPlanner.Pending,
                "3A: real FinishAnswer defers synchronous EndByStop report and dispatches on next tick");
        }

        // 3B: Real FinishAnswer -> Answer -> Apply -> OnOrder -> ReportCompletionConflict defers action_replan until next tick
        {
            Harness.Reset();
            Time.realtimeSinceStartup = 60f;
            var order = new HostOrder { Id = 1, Text = "장비 세트를 전달해줘", State = "따름", Source = "old-plan" };
            AIPlanner.Orders.Add(order, null);
            AIPlanner.Cur.HostOrderSeq = 1;
            AIPlanner.Cur.Plan.Set("old-plan", new List<PlanStep> { new PlanStep("gather", "CopperOre", 5), new PlanStep("give", "CopperBreastArmor", 1) });
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "old-plan");
            AIPlanner.TestCheckGoalHook = (d, it, cnt) => "거절 테스트";
            QueueJson(AnswerJson("set", 1, AIBrain.GoalRevision, "", "완료 선언", "done", "\"goal\":{\"do\":\"gather\",\"item\":\"TinOre\",\"count\":5}"));
            AIPlanner.ReportForTest(w, p, "periodic");
            int sendsBefore = UnityWebRequest.SendCalls;
            AIPlanner.FinishAnswerForTest(w, p, 60f);
            bool conflictDeferred = !AIPlanner.Cur._inAnswer && UnityWebRequest.SendCalls == sendsBefore
                && AIPlanner.PendingTriggerForTest == "action_replan";
            AIPlanner.TickPending(w, p, 60.1f);
            check(conflictDeferred && UnityWebRequest.SendCalls == sendsBefore + 1 && !AIPlanner.Pending,
                "3B: real FinishAnswer defers synchronous ReportCompletionConflict report and dispatches on next tick");
        }

        // 3C + S9: Priority rules and _retryAt handling inside _inAnswer (not down -> clears stale future _retryAt to now; down -> preserves future _retryAt)
        {
            Harness.Reset();
            Time.realtimeSinceStartup = 70f;
            AIPlanner.RetryAtForTest = 190f;
            bool okInsideNormal = false;
            AIExperience.OnPlanResultHook = (r, d) =>
            {
                AIPlanner.ReportForTest(w, p, "goal_done");
                AIPlanner.ReportForTest(w, p, "action_replan");
                bool eqClearedRetry = AIPlanner.PendingTriggerForTest == "action_replan" && Math.Abs(AIPlanner.RetryAtForTest - 70f) < 0.01f;
                AIPlanner.ReportForTest(w, p, "fight_end");
                AIPlanner.ReportForTest(w, p, "goal_done");
                bool hiKept = AIPlanner.PendingTriggerForTest == "fight_end";
                AIPlanner.ReportForTest(w, p, "host_said");
                AIPlanner.ReportForTest(w, p, "host_goal");
                bool hiEqReplaced = AIPlanner.PendingTriggerForTest == "host_goal";
                okInsideNormal = eqClearedRetry && hiKept && hiEqReplaced;
            };
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision, "", "ok"));
            AIPlanner.ReportForTest(w, p, "periodic");
            int sendsBefore = UnityWebRequest.SendCalls;
            AIPlanner.FinishAnswerForTest(w, p, 70f);
            bool normalS9Ok = okInsideNormal && !AIPlanner.Cur._inAnswer && UnityWebRequest.SendCalls == sendsBefore;

            // S9 down branch: when S._down != null, future _retryAt is preserved inside _inAnswer
            Harness.Reset();
            Time.realtimeSinceStartup = 70f;
            bool okInsideDown = false;
            AIVitals.OnGraveHelpAnswered = _ =>
            {
                // On 409/limit Down, S._down is set and _retryAt is in the future; synchronous report inside settle must keep future _retryAt
                if (AIPlanner.Cur._down != null)
                {
                    float before = AIPlanner.RetryAtForTest;
                    AIPlanner.ReportForTest(w, p, "periodic");
                    okInsideDown = AIPlanner.Cur._inAnswer && Math.Abs(AIPlanner.RetryAtForTest - before) < 0.01f;
                }
            };
            AIPlanner.Auto = true;
            QueueJson("{\"error\":\"auth\",\"detail\":\"bad\"}", 401, UnityWebRequest.Result.ProtocolError);
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.FinishAnswerForTest(w, p, 70f);
            check(normalS9Ok && okInsideDown,
                "3C/S9: inside _inAnswer priority rules hold, stale future _retryAt clears to now when not down, and future _retryAt is preserved when down");
        }

        // 3E (T7): _inAnswer stays true across ALL 3 re-entry points (OwedAfter -> AlertsSettled -> BagTidyAnswerEnd) and defers synchronous reports until FinishAnswer exits
        {
            Harness.Reset();
            Time.realtimeSinceStartup = 90f;
            AITestSwitches.ChestSortActive = true;
            AIPlanner.Auto = true;
            AIPlanner.Cur.Plan.Set("llm:gemini#3e", new List<PlanStep> { new PlanStep("gather", "Wood", 3), new PlanStep("gather", "CopperOre", 5) });
            AIPlanner.Cur.Plan.Advance();
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:gemini#3e");
            var stages = new List<string>();
            bool allInAnswer = true;
            bool noSyncSend = true;
            bool owedHookFired = false;
            int sendsAtFinish = 0;

            QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
            AIPlanner.ReportForTest(w, p, "periodic");
            sendsAtFinish = UnityWebRequest.SendCalls;
            // Complete plan while report #1 is in flight so OwedAfter runs on 409 settlement
            AIBody.Bag[ObjectID.CopperOre] = 5;
            AIGoals.CheckDone(w, p, 90f);

            AIPlayerSpikeMod.OnLog = msg =>
            {
                if (owedHookFired || !msg.Contains("owed ")) return;
                owedHookFired = true;
                stages.Add("OwedAfter");
                if (!AIPlanner.Cur._inAnswer) allInAnswer = false;
                AIPlanner.ReportForTest(w, p, "fight_end");
                if (UnityWebRequest.SendCalls != sendsAtFinish) noSyncSend = false;
            };
            AIVitals.OnGraveHelpAnswered = _ =>
            {
                stages.Add("AlertsSettled");
                if (!AIPlanner.Cur._inAnswer) allInAnswer = false;
                AIPlanner.ReportForTest(w, p, "goal_done");
                if (UnityWebRequest.SendCalls != sendsAtFinish) noSyncSend = false;
            };
            AIPlanner.OnUnusedAnswerEnd = (rid, taken) =>
            {
                stages.Add("BagTidyAnswerEnd");
                if (!AIPlanner.Cur._inAnswer) allInAnswer = false;
                AIPlanner.ReportForTest(w, p, "host_said");
                if (UnityWebRequest.SendCalls != sendsAtFinish) noSyncSend = false;
            };

            AIPlanner.FinishAnswerForTest(w, p, 90f);
            AIPlayerSpikeMod.OnLog = null;
            bool deferredOk = stages.Count == 3
                && stages[0] == "OwedAfter" && stages[1] == "AlertsSettled" && stages[2] == "BagTidyAnswerEnd"
                && allInAnswer && noSyncSend && !AIPlanner.Cur._inAnswer
                && UnityWebRequest.SendCalls == sendsAtFinish
                && AIPlanner.PendingTriggerForTest == "host_said";
            // Deferred trigger dispatches only after FinishAnswer exits
            AIPlanner.TickPending(w, p, 90.1f);
            check(deferredOk && UnityWebRequest.SendCalls == sendsAtFinish + 1 && RequestTrigger(AIPlanner.LastRequestBody) == "host_said",
                "3E/T7: real FinishAnswer keeps _inAnswer true across all 3 re-entry points (OwedAfter -> AlertsSettled -> BagTidyAnswerEnd) and defers synchronous reports");
        }

        // 4. Real CodeHandles -> RouteBlocked -> RoutePass / OwedRouteStepHeld -> OwedStoreHeldEnd GoalRev and Handling behavior
        {
            StepResult MakeBlockedResult(int rev = 7) => AIStepResult.Decide(new StepEndIn
            {
                Path = StepPath.ExecBlocked, Step = "store CopperOre 10 chest:2,-2", Source = "llm:a#1",
                GoalDo = "store", Detail = "상자 가득", At = 10f, Unix = 1000, InPlan = true, PlanAt = 1, PlanOf = 1,
                DoneN = -1, GroundCut = -1, HeldCut = -1, GoalRev = rev,
            });

            PlanStep SetupRoutedPlan(out PlanStep originStep)
            {
                Harness.Reset();
                AITestSwitches.ChestSortActive = true;
                originStep = new PlanStep("store", "CopperOre", 10, "area:0,-4,8") { StoreRoute = true };
                AIPlanner.Cur.Plan.Set("llm:a#1", new List<PlanStep> { originStep });
                var routeStep = new PlanStep("store", "CopperOre", 10, "chest:2,-2");
                var origin = new StoreRouteOrigin { Step = originStep, Ask = new StoreAsk { Item = "CopperOre", Count = 10 } };
                AIPlanner.Cur.Plan.RouteReplace(0, new List<PlanStep> { routeStep }, origin);
                return routeStep;
            }

            // (a) Retry with another chest: real RouteBlocked replaces step and sets Handling='다른 상자로 다시'
            SetupRoutedPlan(out _);
            AIShare.TestStoreRouteExpandHook = (st, moved, skip) => new ExpandResult
            {
                Status = ExpandStatus.Ok,
                Steps = { new RouteStep { Item = "CopperOre", Count = 10, Keep = -1, Slot = -1, X = 4, Y = -2, Role = ChestRoleFact.Group(ChestGroup.Mineral), Rank = 1 } },
            };
            var rRetried = MakeBlockedResult(7);
            bool hRetried = AIPlanner.CodeHandlesForTest(w, p, rRetried, "goal_stalled", 10f);
            string whyRetried = AIStepResult.WhyEnded(rRetried, 1000);
            check(hRetried && rRetried.Handling == StepHandling.RetriedOtherChest && whyRetried.Contains("다른 상자로 다시") && AIShare.LastRouteAsked == "area:0,-4,8" && AIPlanner.RouteAskedWhere() == "area:0,-4,8",
                "4a: real CodeHandles -> RouteBlocked retries with another chest of the area the store named and sets Handling=RetriedOtherChest");

            // (b) Executed route step finishes with nothing left to put: real RouteBlocked -> RoutePass preserves origGoalRev
            SetupRoutedPlan(out _);
            AIShare.TestStoreRouteExpandHook = (st, moved, skip) => new ExpandResult { Status = ExpandStatus.NothingToStore };
            var rDone = MakeBlockedResult(7);
            bool hDone = AIPlanner.CodeHandlesForTest(w, p, rDone, "goal_stalled", 10f);
            string whyDone = AIStepResult.WhyEnded(rDone, 1000);
            bool donePreservedRev = AIPlanner.LastEndForTest != null && AIPlanner.LastEndForTest.GoalRev == 7;
            AIPlanner.CompleteTransport();
            check(hDone && rDone.Handling == StepHandling.None && !whyDone.Contains("다른 상자로 다시") && donePreservedRev,
                "4b: real CodeHandles -> RouteBlocked -> RoutePass preserves origGoalRev (7) and leaves Handling None");

            // (c) Executed owed route step held when no other chest fits: real RouteBlocked -> OwedRouteStepHeld -> OwedStoreHeldEnd preserves origGoalRev
            SetupRoutedPlan(out var owedOrigin);
            AIShare.TestStoreRouteExpandHook = (st, moved, skip) => new ExpandResult { Status = ExpandStatus.NoRoom };
            AIShare.TestOwedStoreIsRoutedHook = s => ReferenceEquals(s, owedOrigin);
            var rOwed = MakeBlockedResult(19);
            bool hOwed = AIPlanner.CodeHandlesForTest(w, p, rOwed, "goal_stalled", 10f);
            bool owedPreservedRev = AIPlanner.LastEndForTest != null && AIPlanner.LastEndForTest.GoalRev == 19;
            AIPlanner.CompleteTransport();
            check(hOwed && rOwed.Handling == StepHandling.None && owedPreservedRev,
                "4c: real CodeHandles -> RouteBlocked -> OwedRouteStepHeld -> OwedStoreHeldEnd preserves origGoalRev (19)");

            // (d) Non-owed route step with no chest left: real RouteBlocked returns false with Handling None
            SetupRoutedPlan(out _);
            AIShare.TestStoreRouteExpandHook = (st, moved, skip) => new ExpandResult { Status = ExpandStatus.NoRoom };
            AIShare.TestOwedStoreIsRoutedHook = _ => false;
            var rNone = MakeBlockedResult(7);
            bool hNone = AIPlanner.CodeHandlesForTest(w, p, rNone, "goal_stalled", 10f);
            check(!hNone && rNone.Handling == StepHandling.None,
                "4d: real CodeHandles -> RouteBlocked returns false with Handling None when block is unhandled");

            // (e) Unstarted (pre-execution) RoutePass and OwedStoreHeldEnd record GoalRev == 0
            Harness.Reset();
            var unstartedRoute = new PlanStep("store", "Wood", 5, "base");
            AIPlanner.Cur.Plan.Set("llm:a#9", new List<PlanStep> { unstartedRoute });
            AIPlanner.RoutePassForTest(w, p, unstartedRoute, "넣을 것 없음");
            bool routePassUnstartedZero = AIPlanner.LastEndForTest != null && AIPlanner.LastEndForTest.GoalRev == 0;
            AIPlanner.CompleteTransport();

            Harness.Reset();
            var unstartedOwed = new PlanStep("store", "CopperOre", 5, "base");
            AIPlanner.Cur.Plan.Set("llm:a#10", new List<PlanStep> { unstartedOwed });
            AIPlanner.OwedStoreHeldEndForTest(w, p, unstartedOwed);
            bool owedHeldUnstartedZero = AIPlanner.LastEndForTest != null && AIPlanner.LastEndForTest.GoalRev == 0;
            AIPlanner.CompleteTransport();
            check(routePassUnstartedZero && owedHeldUnstartedZero,
                "4e: unstarted RoutePass and OwedStoreHeldEnd record GoalRev == 0");
        }

        // 5. Watching/Unix/exec-obs log, real combat hand-back/Down observation cleanup, orphan/clear GoalRev, real AddResultEvent C23 dedup, whitelist, and delayed send snapshot parity
        {
            // Non-forced events respect Watching on/off; forced events always enter; exec-obs log records goalRev/run/cond/80-char head only when kept
            Harness.Reset();
            var obsLogs = new List<string>();
            AIPlayerSpikeMod.OnLog = msg => { if (msg.Contains("PLANNER: exec-obs")) obsLogs.Add(msg); };
            AIPlanner.Auto = false;
            AIBrain.ObserveExecution("목표 진척 후보 없음.", null, notifyUpper: true);
            AIBrain.ObserveGoalCondition("조건 충족");
            AIPlanner.AddInstantDoneEvent("dig:1,2", 1.5f);
            AIPlanner.OnHostGoal(w, p, new AIGoal()); // no real goal set yet -> Watching is false
            bool droppedWhenNotWatching = AIPlanner.PendingEventRecordsForTest().Count == 0
                && AIPlanner.InFlightEventRecordsForTest().Count == 0
                && obsLogs.Count == 0;
            AIPlanner.CompleteTransport();

            AIPlanner.RequestReplan(w, p, EventRecord.ReplanMoveScriptStall("강제 재계획", Array.Empty<string>())); // force:true -> kept even with Watching==false
            bool forcedWhenNotWatching = AIPlanner.InFlightEventRecordsForTest().Count == 1
                && AIPlanner.InFlightEventRecordsForTest()[0].Kind == EventKind.ReplanRequest
                && AIPlanner.InFlightEventRecordsForTest()[0].Unix > 0;
            AIPlanner.CompleteTransport();
            AIPlanner.Auto = true;
            string longObs = new string('가', 95);
            AIBrain.ObserveExecution(longObs, new ProbeSkill("probe:1") { Name = "채집", Run = 7 }, notifyUpper: true);
            AIBrain.ObserveGoalCondition("조건 충족");
            AIPlanner.AddInstantDoneEvent("dig:1,2", 1.5f);
            AIPlayerSpikeMod.OnLog = null;
            var keptRecs = AIPlanner.PendingEventRecordsForTest();
            bool obsLogOk = obsLogs.Count == 2
                && obsLogs[0].Contains("goalRev=") && obsLogs[0].Contains("run=7") && obsLogs[0].Contains("cond=0")
                && obsLogs[0].Contains("text='" + new string('가', 80) + "'")
                && obsLogs[1].Contains("goalRev=") && obsLogs[1].Contains("run=0") && obsLogs[1].Contains("cond=1") && obsLogs[1].Contains("text='조건 충족'");
            bool keptWhenWatching = keptRecs.Count == 3
                && keptRecs[0].Unix > 0 && keptRecs[1].Unix > 0 && keptRecs[2].Unix > 0
                && keptRecs[0].Kind == EventKind.ExecutionObserved && keptRecs[0].SubKind == (int)ExecEventKind.General
                && keptRecs[1].Kind == EventKind.ExecutionObserved && keptRecs[1].SubKind == (int)ExecEventKind.GoalCondition
                && keptRecs[2].Kind == EventKind.ExecutionObserved && keptRecs[2].SubKind == (int)ExecEventKind.InstantDone;
            check(droppedWhenNotWatching && forcedWhenNotWatching && keptWhenWatching && obsLogOk,
                "5a: non-forced events respect Watching on/off, forced events always enter with positive Unix, and exec-obs logs goalRev/run/cond/80-char head");

            // Real _needReason setter, real CombatScriptDropWalkObservations, and real HandBack / Down paths
            Harness.Reset();
            var cbSkill = new CombatScriptSkill("combat:1") { Run = 3 };
            var gatherSkill = new ProbeSkill("gather:1") { Name = "채집", Run = 4 };
            CombatScriptState NewFightState() => new CombatScriptState(1u) { FightN = 1, InCharge = true };

            // (a) Observe -> independent overwrite (HP drop + emergency flag) -> real HandBack (Released):
            //     HandBack clears _needEmergency, CombatScriptDropWalkObservations drops ExecutionReason only and preserves _needReason
            AIBrain.ObserveExecution("전투 스크립트: 길이 막힘", cbSkill);
            AIBrain._needReason = "체력 감소(100→60)";
            bool emgClearedBySetter = !AIBrain.RetainedNeedEmergency && !AIBrain.RetainedNeedBreach;
            AIBrain.RetainedNeedEmergency = true;
            string skillAfterOverwrite = AIBrain.RetainedNeedSkillName;
            cbSkill.SetEndForTest(SkillStatus.Done, selfEnd: CombatSelfEnd.Released, reason: "내려놓음");
            AIBrain.CombatScriptSkillEndForTest(cbSkill, NewFightState(), 10f);
            bool cbOverwriteHandBack = emgClearedBySetter
                && skillAfterOverwrite == ""
                && AIBrain._needReason == "체력 감소(100→60)"
                && !AIBrain.RetainedNeedEmergency
                && !AIBrain.RetainedNeedBreach
                && AIBrain.RetainedExecutionReason == ""
                && AIBrain.RetainedExecutionSkillName == "";

            // (b) Observe -> breach AppendNeedReason (_needCall==true) -> real HandBack (Released):
            //     preserves _needSkillName + exact AddReason bytes; HandBack replaces _needReason and clears both flags via real setter
            AIBrain.ObserveExecution("전투 스크립트: 길이 막힘", cbSkill);
            AIBrain.RetainedNeedEmergency = true;
            string obsBeforeBreach = AIBrain._needReason;
            AIBrain.AppendNeedReason("기지 둘레 부서짐(1칸)", useGuardJoin: true);
            bool emgClearedOnAppend = !AIBrain.RetainedNeedEmergency;
            AIBrain.RetainedNeedBreach = true;
            string appendedBreach = AIBrain._needReason;
            string skillAfterBreachAppend = AIBrain.RetainedNeedSkillName;
            cbSkill.SetEndForTest(SkillStatus.Done, selfEnd: CombatSelfEnd.Released, reason: "내려놓음");
            AIBrain.CombatScriptSkillEndForTest(cbSkill, NewFightState(), 11f);
            bool cbBreachHandBack = emgClearedOnAppend
                && appendedBreach == AIBaseGuard.AddReason(obsBeforeBreach, "기지 둘레 부서짐(1칸)")
                && skillAfterBreachAppend == "전투 스크립트"
                && AIBrain._needReason == "전투 스크립트가 싸움을 되돌려줌"
                && !AIBrain.RetainedNeedBreach
                && !AIBrain.RetainedNeedEmergency
                && AIBrain.RetainedNeedSkillName == "";

            // (c) AppendNeedReason with _needCall==false overwrites and clears _needSkillName and flags
            AIBrain.ObserveExecution("전투 스크립트: 길이 막힘", cbSkill);
            AIBrain.RetainedNeedEmergency = true;
            AIBrain.RetainedNeedBreach = true;
            AIBrain._needCall = false;
            AIBrain.AppendNeedReason("기지 둘레 부서짐(2칸)", useGuardJoin: true);
            bool cbOverwriteWhenFalse = AIBrain._needReason == "기지 둘레 부서짐(2칸)"
                && AIBrain.RetainedNeedSkillName == ""
                && !AIBrain.RetainedNeedEmergency
                && !AIBrain.RetainedNeedBreach;

            // (d) TravelWatch AppendNeedReason (_needCall==true) -> real Down path (fx.HandBack==false, cause==Down):
            //     CombatScriptDropWalkObservations still runs on Down, replaces _needReason, and real setter clears both flags
            AIBrain.ObserveExecution("전투 스크립트: 길이 막힘", cbSkill);
            string obsBeforeTravel = AIBrain._needReason;
            AIBrain.AppendNeedReason("이동 중 구리 발견");
            AIBrain.RetainedNeedBreach = true;
            string appendedTravel = AIBrain._needReason;
            bool skillKeptTravel = AIBrain.RetainedNeedSkillName == "전투 스크립트";
            cbSkill.SetEndForTest(SkillStatus.Cancelled, end: SkillEnd.Down, reason: "기절");
            AIBrain.CombatScriptSkillEndForTest(cbSkill, NewFightState(), 12f);
            bool cbTravelDown = appendedTravel == obsBeforeTravel + "; 이동 중 구리 발견"
                && skillKeptTravel
                && AIBrain._needReason == "전투 스크립트가 싸움을 되돌려줌"
                && !AIBrain.RetainedNeedBreach
                && !AIBrain.RetainedNeedEmergency
                && AIBrain.RetainedExecutionReason == ""
                && AIBrain.RetainedNeedSkillName == "";

            // (e) Down path after independent overwrite: fx.HandBack is false and _needSkillName=="", so _needReason and _needEmergency stay while ExecutionReason drops
            AIBrain.ObserveExecution("전투 스크립트: 길이 막힘", cbSkill);
            AIBrain._needReason = "체력 감소(100→60)";
            AIBrain.RetainedNeedEmergency = true;
            cbSkill.SetEndForTest(SkillStatus.Cancelled, end: SkillEnd.Down, reason: "기절");
            AIBrain.CombatScriptSkillEndForTest(cbSkill, NewFightState(), 13f);
            bool cbOverwriteDown = AIBrain._needReason == "체력 감소(100→60)"
                && AIBrain.RetainedNeedEmergency
                && !AIBrain.RetainedNeedBreach
                && AIBrain.RetainedExecutionReason == ""
                && AIBrain.RetainedExecutionSkillName == "";

            // (f) Re-observe by another skill & OnGoalObservationChanged clear ExecutionSkillName
            AIBrain.ObserveExecution("채집: 광맥 발견", gatherSkill);
            cbSkill.SetEndForTest(SkillStatus.Done, selfEnd: CombatSelfEnd.Released, reason: "내려놓음");
            AIBrain.CombatScriptSkillEndForTest(cbSkill, NewFightState(), 14f);
            bool cbOtherSkillKept = AIBrain.RetainedExecutionSkillName == "채집" && AIBrain.RetainedNeedSkillName == "채집";
            AIBrain.OnGoalObservationChanged();
            bool cbGoalCleared = AIBrain.RetainedExecutionSkillName == "" && AIBrain.RetainedExecutionReason == "";

            check(cbOverwriteHandBack && cbBreachHandBack && cbOverwriteWhenFalse && cbTravelDown && cbOverwriteDown && cbOtherSkillKept && cbGoalCleared,
                "5b: real _needReason setter, CombatScriptDropWalkObservations, HandBack, and Down preserve/drop reasons and flags accurately");

            // GoalRev preservation across SetGoal/ClearGoal and real Tick orphan -> DecideNow path (no borrowing prior G1 rev on G2 replacement)
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.Wood, "나무", 5, "llm:a#1");
            int rev1 = AIBrain.GoalRevision;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:a#1");
            int rev2 = AIBrain.GoalRevision;
            bool revSetReplaced = AIPlanner.LastEndForTest != null && AIPlanner.LastEndForTest.GoalRev == rev1 && rev2 == rev1 + 1;
            AIGoals.ClearGoal(new GoalEnd("외부 해제", "cancelled") { By = EndBy.Code });
            bool revCleared = AIGoals.LastCleared.GoalRev == rev2
                && AIGoals.LastCleared.Result != null && AIGoals.LastCleared.Result.GoalRev == rev2
                && AIBrain.GoalRevision == rev2 + 1;

            // Real Tick orphan -> DecideNow (A): G1 finishes, G2 starts then gets replaced by another source goal -> orphan MUST NOT borrow G1's rev (records 0)
            Harness.Reset();
            AIPlanner.Cur.Plan.Set("llm:a#p1", new List<PlanStep> { new PlanStep("gather", "Wood", 5), new PlanStep("gather", "CopperOre", 5) });
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.Wood, "나무", 5, "llm:a#p1");
            int g1Rev = AIBrain.GoalRevision;
            AIBody.Bag[ObjectID.Wood] = 5;
            AIGoals.CheckDone(w, p, 10f);
            AIPlanner.TickNextStep(w, p, 11f);
            int g2Rev = AIBrain.GoalRevision;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.TinOre, "주석", 3, "other");
            AIPlanner.TickOrphanBranchForTest(w, p);
            bool orphanDoesNotBorrowG1 = g2Rev > g1Rev
                && AIPlanner.LastEndForTest != null
                && AIPlanner.LastEndForTest.Path == StepPath.Orphaned
                && AIPlanner.LastEndForTest.GoalRev == 0
                && AIPlanner.LastEndForTest.GoalRev != g1Rev;
            AIPlanner.CompleteTransport();

            // Real Tick orphan -> DecideNow (B): G2 directly cleared outside plan (LastEnd == LastCleared.Result) -> orphan carries G2's rev
            Harness.Reset();
            AIPlanner.Cur.Plan.Set("llm:a#p2", new List<PlanStep> { new PlanStep("gather", "CopperOre", 5) });
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:a#p2");
            int directRev = AIBrain.GoalRevision;
            AIGoals.ClearGoal(new GoalEnd("외부 중단", "cancelled") { By = EndBy.Code });
            AIPlanner.TickOrphanBranchForTest(w, p);
            bool orphanTakesSameClearedRev = AIPlanner.LastEndForTest != null
                && AIPlanner.LastEndForTest.Path == StepPath.Orphaned
                && AIPlanner.LastEndForTest.GoalRev == directRev;
            AIPlanner.CompleteTransport();
            check(revSetReplaced && revCleared && orphanDoesNotBorrowG1 && orphanTakesSameClearedRev,
                "5c: SetGoal/ClearGoal capture pre-increment GoalRev; real Tick orphan -> DecideNow records 0 instead of borrowing G1 on G2 replacement and keeps G2 on direct ClearGoal");

            // Real AddResultEvent dedup + dropped log: Basis-only match drops exact GoalCondition; empty and suffix-partial stay
            Harness.Reset();
            AIPlanner.Auto = true;
            string basisStr = "범위 다 봄 — 빈 칸 3칸은 Crystal";
            var dropLogs = new List<string>();
            AIPlayerSpikeMod.OnLog = msg => { if (msg.Contains("PLANNER: dropped ")) dropLogs.Add(msg); };
            AIBrain.ObserveGoalCondition(basisStr);
            AIBrain.ObserveExecution(basisStr, null, notifyUpper: true);
            AIBrain.ObserveGoalCondition("");
            AIBrain.ObserveGoalCondition("접두 " + basisStr);

            // (1) Basis-only match (What differs) drops only the exact GoalCondition and emits dropped log
            AIPlanner.AddResultEventForTest(new StepResult { Shown = "farm Wood", What = "다른 사유", Basis = basisStr, GoalRev = 9, Unix = 1000 });
            var afterBasis = AIPlanner.PendingEventRecordsForTest();
            bool basisDropOk = dropLogs.Count == 1
                && dropLogs[0].Contains("dropped 1 goal-condition obs matching result")
                && !afterBasis.Exists(ev => ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.GoalCondition && ev.ObsText == basisStr)
                && afterBasis.Exists(ev => ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.General && ev.ObsText == basisStr)
                && afterBasis.Exists(ev => ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.GoalCondition && ev.ObsText == "")
                && afterBasis.Exists(ev => ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.GoalCondition && ev.ObsText == "접두 " + basisStr);

            // (2) Empty What/Basis keeps empty GoalCondition and logs nothing
            dropLogs.Clear();
            AIPlanner.AddResultEventForTest(new StepResult { Shown = "empty", What = "", Basis = "", GoalRev = 10, Unix = 1001 });
            bool emptyKeepOk = dropLogs.Count == 0
                && AIPlanner.PendingEventRecordsForTest().Exists(ev => ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.GoalCondition && ev.ObsText == "");

            // (3) Suffix partial match keeps prefixed GoalCondition and logs nothing
            dropLogs.Clear();
            AIPlanner.AddResultEventForTest(new StepResult { Shown = "partial", What = basisStr, Basis = "", GoalRev = 11, Unix = 1002 });
            AIPlayerSpikeMod.OnLog = null;
            bool partialKeepOk = dropLogs.Count == 0
                && AIPlanner.PendingEventRecordsForTest().Exists(ev => ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.GoalCondition && ev.ObsText == "접두 " + basisStr);
            check(basisDropOk && emptyKeepOk && partialKeepOk,
                "5d: real AddResultEvent drops exact Basis-only GoalCondition with log, while preserving General, empty, and suffix-partial observations");

            // Whitelist 6 allowed sites + 0 notifyUpper:true in blocked callers
            string ReadScript(string name)
            {
                string dir = AppContext.BaseDirectory;
                for (int i = 0; i < 10 && !string.IsNullOrEmpty(dir); i++)
                {
                    string candidate = Path.Combine(dir, "Assets", "AIPlayerSpike", "Scripts", name);
                    if (File.Exists(candidate)) return File.ReadAllText(candidate).Replace("\r\n", "\n");
                    dir = Path.GetDirectoryName(dir);
                }
                return "";
            }
            string goalsSrc = ReadScript("AIGoals.cs");
            string expSrc = ReadScript("AIExpedition.cs");
            string loopSrc = ReadScript("AIBrain.Loop.cs");
            int goalsTrueCount = System.Text.RegularExpressions.Regex.Matches(goalsSrc, @"AIBrain\.ObserveExecution\([^\n]*notifyUpper:\s*true").Count;
            bool wlSources = goalsSrc.Contains("AIBrain.ObserveGoalCondition(observed, obsSeq: compSeq);")
                && goalsTrueCount == 2
                && !goalsSrc.Contains("AIBrain.ObserveIncompleteCompletion(")
                && !loopSrc.Contains("ObserveIncompleteCompletion(")
                && System.Text.RegularExpressions.Regex.Matches(expSrc, @"AIBrain\.ObserveExecution\([^\n]*notifyUpper:\s*true").Count == 1
                && !ReadScript("AISkill.cs").Contains("notifyUpper")
                && !ReadScript("AILife.cs").Contains("notifyUpper")
                && !string.IsNullOrWhiteSpace(ReadScript("AIWalkStep.cs"))
                && !ReadScript("AIWalkStep.cs").Contains("notifyUpper")
                && !ReadScript("AIEdge.Guard.cs").Contains("notifyUpper");
            check(wlSources,
                "5e: all active whitelisted upper-observation call sites pass notifyUpper:true/ObserveGoalCondition and all blocked callers remain default false");

            // Delayed send snapshot parity: pre-build unique event and chat appear in both report and events_facts (non-empty), with 0 post-build leakage
            {
                Harness.Reset();
                ManualResetEventSlim d3Gate = null;
                string d3TmpDir = null;
                AIRecordWriter d3Writer = null;
                try
                {
                    d3Writer = StartBlockedWriter(out d3Gate, out d3TmpDir);
                    AIRecords.Writer = d3Writer;
                    QueueMarkerEvent("ev-before-d3", force: true);
                    AIPlanner.AddEventRecord(EventRecord.PlanAllDone(2, "llm:a#1", unix: 2000, goalRev: 1), force: true);
                    HostSpeaks("빌드 전 부탁", 10f);
                    var dHeld = AIPlanner.Cur.Delivery;
                    bool heldBeforeNew = dHeld != null && dHeld.Held && !dHeld.Dispatched;

                    // Add a new event and chat line AFTER BuildReport while the report is still held behind the barrier.
                    AIPlanner.AddEventRecord(EventRecord.PlanCut(3, answerReport: 99, unix: 2005, goalRev: 2), force: true);
                    AIPlanner.Chat.Add(11f, "gpt", "ChatGPT", null, false, "빌드 뒤 동료 말", unix: 2005);

                    d3Gate.Set();
                    d3Writer.Flush(2000);
                    QueueJson(AnswerJson("keep", dHeld.ReportId, AIBrain.GoalRevision, "", "d3 ok", "answered"));
                    AIPlanner.TickHeldBranchForTest(12f);

                    string body = AIPlanner.LastRequestBody;
                    bool snapOk = false;
                    if (!string.IsNullOrEmpty(body))
                    {
                        using (var doc = JsonDocument.Parse(body))
                        {
                            var root = doc.RootElement;
                            var rep = root.GetProperty("report");
                            var ef = root.GetProperty("events_facts");
                            var gf = root.GetProperty("goal_facts");
                            var repEv = TestExecInputs.TimelineEventTexts(rep);
                            var repChat = new List<JsonElement>(TestExecInputs.TimelineItems(rep, "chat"));
                            var rec = TestExecInputs.RecentOf(rep);
                            if (rec.TryGetProperty("chat", out var recChat) && recChat.ValueKind == JsonValueKind.Array)
                                foreach (var c in recChat.EnumerateArray()) repChat.Add(c);
                            var efChat = ef.GetProperty("chat");
                            bool hasPreBuildEvent = false;
                            bool noPostBuildEvent = true;
                            foreach (var s in repEv)
                            {
                                if (s == MarkerText("ev-before-d3")) hasPreBuildEvent = true;
                                if (s.Contains("3단계까지만")) noPostBuildEvent = false;
                            }
                            bool hasPreBuildRepChat = false;
                            bool noPostBuildRepChat = true;
                            foreach (var c in repChat)
                            {
                                string s = c.GetProperty("text").GetString() ?? "";
                                if (s.Contains("빌드 전 부탁")) hasPreBuildRepChat = true;
                                if (s.Contains("빌드 뒤 동료 말")) noPostBuildRepChat = false;
                            }
                            bool hasPreBuildEfChat = false;
                            bool noPostBuildEfChat = true;
                            bool efChatIdsOk = true;
                            foreach (var c in efChat.EnumerateArray())
                            {
                                if (!c.TryGetProperty("id", out var idEl) || idEl.GetInt32() <= 0) efChatIdsOk = false;
                                string s = c.GetProperty("text").GetString() ?? "";
                                if (s.Contains("빌드 전 부탁")) hasPreBuildEfChat = true;
                                if (s.Contains("빌드 뒤 동료 말")) noPostBuildEfChat = false;
                            }
                            snapOk = ef.GetProperty("v").GetInt32() == 2
                                && !ef.TryGetProperty("events", out _)
                                && gf.GetProperty("v").GetInt32() == 6
                                && repEv.Count >= 1
                                && repChat.Count >= 1 && repChat.Count == efChat.GetArrayLength()
                                && efChatIdsOk
                                && hasPreBuildEvent && noPostBuildEvent
                                && hasPreBuildRepChat && noPostBuildRepChat
                                && hasPreBuildEfChat && noPostBuildEfChat;
                        }
                    }
                    check(heldBeforeNew && snapOk,
                        "5f: delayed send keeps non-empty pre-build event/chat in both report and events_facts with 0 post-build leakage");
                }
                finally { StopWriter(d3Writer, d3Gate, d3TmpDir); }
            }
        }

        // 6. Stage 8c C1: K1 preserveGoalRev=true keeps 0 on 8b records while auto-filling 8c records; K4 Watching x force 4 combos for 4 new C1 kinds
        {
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "CopperOre", 5, "host");
            int curRev = AIBrain.GoalRevision;
            AIPlanner.Auto = true;
            AIPlanner.AddExecutionObservation("obs-zero", goalRev: 0, run: 1, isGoalCondition: false);
            AIPlanner.AddEventRecord(EventRecord.PlanAllDone(2, "llm:a#1", unix: 1000, goalRev: 0), force: true, preserveGoalRev: true);
            AIPlanner.AddEventRecord(EventRecord.FromStepResult(new StepResult { Step = "gather Wood 5", Outcome = "끝남", Path = StepPath.Finished, Unix = 1001, GoalRev = 0 }), force: true, preserveGoalRev: true);
            AIPlanner.AddEventRecord(EventRecord.StorageBaseWidenNoChest("DirtWall", 10), force: true);
            AIPlanner.AddEventRecord(EventRecord.CombatBossFled("Glurch"), force: false);
            var recs = AIPlanner.PendingEventRecordsForTest();
            bool k1Ok = curRev > 0 && recs.Count == 5
                && recs[0].Kind == EventKind.ExecutionObserved && recs[0].GoalRev == 0
                && recs[1].Kind == EventKind.PlanState && recs[1].GoalRev == 0
                && recs[2].Kind == EventKind.StepResult && recs[2].GoalRev == 0
                && recs[3].Kind == EventKind.StorageEvent && recs[3].GoalRev == curRev && recs[3].Unix > 0
                && recs[4].Kind == EventKind.CombatEvent && recs[4].GoalRev == curRev && recs[4].Unix > 0;
            check(k1Ok, "6a (K1): preserveGoalRev=true keeps GoalRev=0 for ExecObserved/PlanAllDone/StepResult while default AddEventRecord stamps current GoalRevision and Unix");

            EventRecord[] samples =
            {
                EventRecord.StorageLockRefused(1, new[] { new LockRefusal("Wood", LockRefuseKind.BadForm) }),
                EventRecord.CraftSmeltAllCredited(1, "llm:a#1"),
                EventRecord.BaseWorldDigFillNoBlock(1, 2, DigFillWhyKind.Other, "막힘"),
                EventRecord.CombatBossFled("Glurch"),
                EventRecord.ShareClaimsReleased(new ShareClaimsReleasedNote("Claude", "llm:a#1", 10, new[] { ("Wood", 5) }))
            };
            bool k4Ok = true;
            foreach (var sample in samples)
            {
                // (Watching=false, force=false) -> dropped
                Harness.Reset();
                AIPlanner.Auto = false;
                long s00 = AIPlanner.AddEventRecord(sample, force: false);
                k4Ok &= s00 == 0 && AIPlanner.PendingEventRecordsForTest().Count == 0;

                // (Watching=false, force=true) -> kept & non-empty render
                Harness.Reset();
                AIPlanner.Auto = false;
                long s01 = AIPlanner.AddEventRecord(sample, force: true);
                var r01 = AIPlanner.PendingEventRecordsForTest();
                k4Ok &= s01 > 0 && r01.Count == 1 && !string.IsNullOrEmpty(AIReportEvents.RenderEvent(r01[0], 0, 0));

                // (Watching=true, force=false) -> kept & non-empty render
                Harness.Reset();
                AIPlanner.Auto = true;
                long s10 = AIPlanner.AddEventRecord(sample, force: false);
                var r10 = AIPlanner.PendingEventRecordsForTest();
                k4Ok &= s10 > 0 && r10.Count == 1 && !string.IsNullOrEmpty(AIReportEvents.RenderEvent(r10[0], 0, 0));

                // (Watching=true, force=true) -> kept & non-empty render
                Harness.Reset();
                AIPlanner.Auto = true;
                long s11 = AIPlanner.AddEventRecord(sample, force: true);
                var r11 = AIPlanner.PendingEventRecordsForTest();
                k4Ok &= s11 > 0 && r11.Count == 1 && !string.IsNullOrEmpty(AIReportEvents.RenderEvent(r11[0], 0, 0));
            }
            check(k4Ok, "6b (K4/G8): Watching x force 4-combination matrix and non-empty rendering hold for all 5 new EventKinds (Storage, CraftSmelt, BaseWorld, Combat, ShareClaim)");

            // An unsuccessful assist suppresses only the wake caused by its own skill end.
            string[] gbFailures =
            {
                "동료 돕기 길 뚫기 2회 실패(대상 Caveling, 사유: 동료 돕기 문 미개방) — 30초 쿨다운",
                "동료 돕기 길 뚫기 2회 실패(대상 Caveling, 사유: 동료 돕기 접근 10초 초과) — 30초 쿨다운",
                "동료 돕기 길 뚫기 2회 실패(대상 Caveling, 사유: 벽 채굴 진척 없음/초과) — 30초 쿨다운",
            };
            CombatScriptSkill EndGuard(int id)
            {
                AIBrain._needCall = false;
                var failedFoe = new Entity { Index = id };
                w.EntityManager.Positions[failedFoe] = new Unity.Mathematics.float3(5f, 0f, 0f);
                AIBrain.VisibleEnemiesForTest.Add((failedFoe, ObjectID.YellowFirefly, 5f));
                var skill = new CombatScriptSkill("combat:guard") { Run = id };
                var state = new CombatScriptState(1u) { FightN = id, InCharge = true, GuardOnly = true };
                AICombatChoices.On = true;
                AIBrain.SetCombatForTest(true);
                AIBrain.SetCombatHeldForTest(failedFoe);
                skill.RunFailedGuardEndForTest(state, "동료 돕기 중단", failedFoe);
                AIBrain.CombatScriptSkillEndForTest(skill, state, 25f);
                return skill;
            }

            foreach (var msg in gbFailures)
            {
                Harness.Reset();
                AIBrain.ReportCombatUpper(w, p, msg, immediate: false);
                var skill = EndGuard(404);
                bool suppressionArmed = AIBrain.HasPendingGuardSuppressForTest;
                AIBrain.OnSkillEnded(skill, 25f);
                bool prepared = AIBrain.RunGuardWatchAndPrepareForTest(w, p, 25.5f, hpNow: 100);
                var queued = AIPlanner.PendingEventRecordsForTest();
                check(suppressionArmed && !AIBrain.HasPendingGuardSuppressForTest && !prepared
                    && AIBrain.PreparationsForTest == 0 && !AIBrain._needCall && !AIBrain._issuePending
                    && UnityWebRequest.SendCalls == 0 && AIPlanner.InFlightEventRecordsForTest().Count == 0
                    && queued.Count == 1 && queued[0].Kind == EventKind.ExecutionObserved && queued[0].ObsText == msg,
                    "6c GB-C4: failed foe is absorbed, exactly one fact waits for the next upper report: " + msg);
            }

            Harness.Reset();
            var skIssue = EndGuard(410);
            int beforeBreach = AIBrain.IssueForTest;
            AIBrain.NoteBreachForTest("기지 둘레 부서짐");
            AIBrain.OnSkillEnded(skIssue, 25f);
            check(AIBrain.RunGuardWatchAndPrepareForTest(w, p, 25.5f, hpNow: 100)
                && AIBrain.PreparationsForTest == 1 && AIBrain.IssueForTest == beforeBreach + 1
                && !AIBrain.HasPendingGuardSuppressForTest,
                "6c N2: a separate breach on the guard-end frame starts one preparation");

            Harness.Reset();
            var skHurt = EndGuard(411);
            AIBrain._hpAtLastCall = 100;
            AIBrain.OnSkillEnded(skHurt, 25f);
            check(AIBrain.RunGuardWatchAndPrepareForTest(w, p, 25.5f, hpNow: 60)
                && AIBrain.PreparationsForTest == 1 && AIBrain.IssueForTest == 1 && !AIBrain.HasPendingGuardSuppressForTest,
                "6c N2: the real idle watch detects a health drop while the failed foe is still visible");

            Harness.Reset();
            var skEmergency = EndGuard(415);
            AIBrain._needReason = "체력 감소(100→60)";
            AIBrain.RetainedNeedEmergency = true;
            AIBrain._needCall = true;
            AIBrain.OnSkillEnded(skEmergency, 25f);
            check(AIBrain.RunGuardWatchAndPrepareForTest(w, p, 25.5f, hpNow: 100)
                && AIBrain.PreparationsForTest == 1 && !AIBrain.HasPendingGuardSuppressForTest,
                "6c N2: a previously raised emergency survives the guard-end suppression");

            Harness.Reset();
            var skOther = EndGuard(412);
            var other = new Entity { Index = 413 };
            w.EntityManager.Positions[other] = new Unity.Mathematics.float3(6f, 0f, 0f);
            AIBrain.VisibleEnemiesForTest.Add((other, ObjectID.YellowFirefly, 6f));
            AIBrain.OnSkillEnded(skOther, 25f);
            check(AIBrain.RunGuardWatchAndPrepareForTest(w, p, 25.5f, hpNow: 100)
                && AIBrain.PreparationsForTest == 1 && AIBrain.IssueForTest == 1 && !AIBrain.HasPendingGuardSuppressForTest,
                "6c N2: only the other new enemy wakes preparation");

            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:gemini#1");
            var skEarly = EndGuard(414);
            bool armed = AIBrain.HasPendingGuardSuppressForTest;
            AIBrain.EndDuringApplyForTest(skEarly, 25f);
            bool earlyTokenCleared = armed && !AIBrain.HasPendingGuardSuppressForTest && !AIBrain._needCall;
            var normalAfterEarly = new CombatScriptSkill("combat:normal-after") { Run = 15 };
            normalAfterEarly.SetEndForTest(SkillStatus.Done, selfEnd: CombatSelfEnd.ModeEnded, reason: "전투 모드 끝");
            AIBrain.OnSkillEnded(normalAfterEarly, 26f);
            check(earlyTokenCleared && AIBrain.RunGuardWatchAndPrepareForTest(w, p, 26.5f, hpNow: 100)
                && AIBrain.PreparationsForTest == 1,
                "6c N2: ending during Apply consumes suppression and a later normal end starts preparation");
        }
    }

    private static string ReadPlannerSource()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 10 && !string.IsNullOrEmpty(dir); i++)
        {
            string candidate = Path.Combine(dir, "Assets", "AIPlayerSpike", "Scripts", "AIPlanner.cs");
            if (File.Exists(candidate)) return File.ReadAllText(candidate).Replace("\r\n", "\n");
            dir = Path.GetDirectoryName(dir);
        }
        return "";
    }
}
