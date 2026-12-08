using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine.Networking;
// Real planner continuation, request scheduling and HTTP construction are extracted in run.ps1.
// Only game feasibility/report serialization and transport are offline boundaries.
public static partial class AIPlanner
{
    private static State S => Cur;
    private static UnityWebRequest _req;
    private static string _pendingTrigger { get => S.Inbox.HasPending ? S.Inbox.Pending.Kind : null; set { if (value == null) S.Inbox.Clear(); else S.Inbox.Put(new PlanTrigger(value)); } }
    private static string _reqTrigger, _rejected;
    private static long UnixNow => 0;   // the report's real now (AIPlanner.cs); the result times are not checked here
    private static StepResult LastEnd { get; set; }   // the last end (AIPlanner.GoalFacts.cs keeps it in the real State; the report's goal fields are core-tests RG)
    public static StepResult LastEndForTest => LastEnd;
    private static DecisionFacts LastAnswer => null;   // the last answer taken (AIPlanner.GoalFacts.cs: State.LastDecision; an end it made is core-tests RG-10)
    internal static void NoteChestHostEvent() { S.ChestHostEvent = true; S._chestHostGen++; }
    private static float _retryAt, _reqStart;
    private static int _reqReport, _reqRev, _reqDowns, Calls;
    private static bool Auto;
    private static bool Watching => AIPlanRules.Watching(Auto,AIGoals.Goal.IsReal,S._planNext,false);
    private const string BridgeUrl = "offline://planner";
    private static readonly System.Collections.Generic.List<string> _events = new System.Collections.Generic.List<string>();
    private static class Chat { public static int LastSeq; }
    public static int ChatLastSeq { get => Chat.LastSeq; set => Chat.LastSeq = value; }
    private static string Trim(string text, int n) => text == null || text.Length <= n ? text : text.Substring(0,n);
    private static string Esc(string text) { var json = System.Text.Json.JsonSerializer.Serialize(text ?? ""); return json.Substring(1,json.Length-2); }
    private static void OnOrderChanged(HostOrder order, string was, string why) { }
    public static int Applied;   // 재실기 N6: AIPlanner.ApplyHold counts the answers it took
    private static void SetOrder(HostOrder o, string st, string note, string why) => AIHostOrders.Change(o, st, note, why, OnOrderChanged);
    public static int AlertsSettledFalseCount, BagTidyRollbackCount, DisposedRequests;
    public static Action<string> TestSettleHook;
    private static void AlertsSettled(bool taken) { TestSettleHook?.Invoke("AlertsSettled"); if (!taken) AlertsSettledFalseCount++; }   // 실기 D8: gear/smelt alert bookkeeping is report-side game state, not in this harness
    private static void OwedSettle(string decision, bool talkOnly, float now) { }
    private static void OwedAfter(float now) { TestSettleHook?.Invoke("OwedAfter"); }
    public static Action<World, Entity, float, UnityWebRequest> TestAnswerHook;
    private static void Answer(World server, Entity player, float now, UnityWebRequest req) => TestAnswerHook?.Invoke(server, player, now, req);
    private static string CheckGoal(World w, Entity p, string d, string item, int count, string where, int keep, int slot, string mode, string second, int maxCount = -1, int maxOrder = -1) => null;
    public static Action<int> AfterBuildReportHook;
    private static BuiltReport BuildReport(World w, Entity p, string trigger, out int id)
    {
        id = Calls + 1; if (trigger == "action_replan") Replans++; else EndReports++;
        AIExpedition.Sent(id); Harness.Trace.Add("report " + trigger + " " + AIExpedition.Report());
        var built = new BuiltReport
        {
            ReportId = id,
            ReportJson = "{" + ReportFields() + "}",
            Unix = UnixNow,
            SentEvents = new List<string>(S.PendingEvents),
            SentChestHostGen = S._chestHostGen,
            Goal = new GoalFacts(),
        };
        AfterBuildReportHook?.Invoke(id);
        return built;
    }
    public static bool Pending => _pendingTrigger != null;
    public static string RejectedForTest => _rejected;
    public static string PendingTriggerForTest => _pendingTrigger;
    public static float RetryAtForTest { get => _retryAt; set => _retryAt = value; }
    public static bool HasInFlightForTest => _req != null;
    public static List<string> EventsSnapshotForTest() => new List<string>(_events);
    public static void ReportForTest(World w, Entity p, string trigger) => Report(w, p, trigger);
    public static void SendHeldForTest() => SendHeldRequest();
    public static void FinishAnswerForTest(World w, Entity p, float now, UnityWebRequest req = null) => FinishAnswer(w, p, now, req);
    public static void EndByStopForTest(World w, Entity p, float now, AIGoal g, int report) => EndByStop(w, p, now, g, report);
    public static bool CodeHandlesForTest(World w, Entity p, StepResult r, string trigger, float now) => CodeHandles(w, p, r, trigger, now);
    public static void CompleteTransport() { _req = null; }
    public static void ResetTransport()
    {
        _req = null; _pendingTrigger = null; _retryAt = 0; _rejected = null; Calls = 0; _events.Clear(); LastRequestBody = null; LastEnd = null; K3SideEndedCount = 0;
        Chat.LastSeq = 0; AlertsSettledFalseCount = 0; BagTidyRollbackCount = 0; DisposedRequests = 0;
        TestAnswerHook = null; AfterBuildReportHook = null; TestRouteBlockedHook = null; TestSettleHook = null; UnityWebRequest.OnSend = null;
    }
    public static string LastRequestBody;
    // The planner's feature hooks inside the extracted members: each feature (store routes, shares, craft K1/K3,
    // smelt overlap, bag tidy, idle work, slim report) has its own tests; here each does nothing, as with no such step or state.
    private static bool HostStoreGoOn(World server, Entity player, string trigger, string goalText, string source) => false;
    private static bool K3Blocked(World server, Entity player, StepResult r) => false;   // AIPlanner.CraftK3.cs: the K3 decision and its side gather (core-tests K3 / SRES)
    public static int K3SideEndedCount;
    internal static bool K3SideOwns(string source) => !string.IsNullOrEmpty(source) && source == S.HeldK3Source;
    internal static void K3SideEnded(World server, Entity player, bool done, string end, string why) { K3SideEndedCount++; }
    private static void K3SideStart(World server, Entity player, PlanStep g) { }
    private static void K3SideEnd(World server, Entity player, float now, string above) { }
    private static void K3SinceStep() { }
    private static void SoftSide(StepResult r) { }   // AIPlanner.Share.cs: a soft step passed over (its own tests)
    private static void BagTidyHeld() { }   // AIPlanner.BagTidy.cs: the T3 keep of a held plan (its own tests)
    private static void PublishShareWalk(World server, Entity player, PlanWorld w = null) { }   // AIPlanner.Share.cs: the share walk of a plan held right after Advance (core-tests SR-HS6)
    internal static void K3GoneNow(World server, Entity player, float now) { }
    private enum SiAt { Set, Refused, LimitAsk, OverlapKeep }   // 시설 계획 겹침: the game-side station board is not in this harness
    private static void StationIntentTaken(World server, Entity player, float now, SiAt at) { }
    private static void StationIntentTaken(World server, Entity player, float now, SiAt at, ref string note) { }
    private static void K1TakeDone(float now) { }
    private static bool K1PutBack(World server, Entity player, float now, string end, string why) => false;
    private static bool C5Fill(World server, Entity player, PlanStep st, string why) => false;
    private static void StartCurrentStep(World server, Entity player, float now) { }
    private static void OverlapPutDone(string source, string goalText) { }
    private static bool OverlapSendNow(World server, Entity player, float now) => true;
    private static void ShareAfterDone(World server, Entity player, string goalText, string source) { }
    private static PlanStep ShareBeforeStep(World server, Entity player, PlanStep st, bool doneFirst = false) => st;
    private static PlanStep DeferReturnBefore(World server, Entity player, PlanStep st) => st;
    private static void SoftSkip(World server, Entity player, PlanStep st, string kind, string why) { }
    private static void RouteDone(World server, Entity player, PlanStep st) { }
    public delegate bool RouteBlockedHandler(World server, Entity player, string trigger, string why, out bool retriedOtherChest);
    public static RouteBlockedHandler TestRouteBlockedHook;
    private static bool RouteBlocked(World server, Entity player, string trigger, string why, out bool retriedOtherChest)
    {
        retriedOtherChest = false;
        return TestRouteBlockedHook != null && TestRouteBlockedHook(server, player, trigger, why, out retriedOtherChest);
    }
    private static void RouteFlushIdle(bool replaced = false) { }
    private static bool CoveredTakeGate(World server, Entity player, PlanStep st) => false;   // AIPlanner.Materials.cs (a take the preparation filled; core-tests STK-cover runs it)
    private static bool ChestStepGate(World server, Entity player, PlanStep st) => false;
    private static bool StoreRouteGate(World server, Entity player, ref PlanStep st, float now) => false;
    private static bool OwedStoreGate(World server, Entity player, PlanStep st) => false;
    private static void BagTidyPlanDone(string source) { }
    private static void BagTidyAfterAnswer(World server, Entity player, float now, string decision, bool stopped) { }
    private static void BagTidyMissing(PlanStep st, string bad) { }
    private static void BagTidyAnswerEnd(int report) => BagTidyAnswerEnd(report, S._ansTaken);
    private static void BagTidyAnswerEnd(int report, bool taken) { TestSettleHook?.Invoke("BagTidyAnswerEnd"); if (!taken) BagTidyRollbackCount++; }
    private static void IdleStart(World server, Entity player, string why, bool afterDone = false, bool endReport = true) { }
    private static HashSet<string> SlimItems() => null;
}
public static partial class AIBrain
{
    public static int GoalRevision => AIGoals.GoalRevision;
    public static bool TryItemPublic(string s, out ObjectID id, out string name) => AIGoals.TryItemPublic(s,out id,out name);
}
namespace UnityEngine.Networking
{
    public class UploadHandlerRaw { public readonly byte[] Bytes; public UploadHandlerRaw(byte[] bytes) { Bytes=bytes; } }
    public class DownloadHandlerBuffer { }
    public class UnityWebRequest
    {
        public static Action OnSend;
        public object uploadHandler, downloadHandler; public int timeout;
        public UnityWebRequest(string url, string method) { if (!url.StartsWith("offline://")) throw new Exception("Live request forbidden in execution tests"); }
        public void SetRequestHeader(string key, string value) { }
        public void Dispose() { AIPlanner.DisposedRequests++; }   // ReportImpl drops a request that failed to go
        public void SendWebRequest() { OnSend?.Invoke(); AIPlanner.LastRequestBody=System.Text.Encoding.UTF8.GetString(((UploadHandlerRaw)uploadHandler).Bytes); Harness.Trace.Add("offline transport called"); }
    }
}
