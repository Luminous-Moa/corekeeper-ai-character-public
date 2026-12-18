// ReportEventsTests — stage 8a Core unit checks (EV-1..EV-6, EV-8):
//  EV-1: EventQueue lifecycle + G2 RemovePendingAndInFlight 3 scenes + G6 no duplicate overwrite + H8 _inFlightMaxSeq boundary
//  EV-2: EventKind.StepResult detailed transition on pushback + GoalRev + StepEndIn.AnswerReport (immediate/delayed step.stop)
//  EV-3: S11 pointer vs full rendering + H10 golden-8d54d826b.json byte-exact parity (ev_pointer, ev_full, sr_short, sr_detailed)
//  EV-4: P-012 Core renderers (AIReportFourZone, AIReportGoal.BridgeJson, AIReportEvents.BridgeJson/ChatJson) 2x determinism
//        and post-mutation invariance across all live objects and nested mutable elements
//  EV-5: G11 ChatLine.Unix / AIChatFile.Put t / Wrote DB unix single-clock parity + v1/v2 t replay + N/N+1 full & slim 3 scenes
//        + H10 golden-8d54d826b.json byte-exact parity (chat_full, chat_slim, chat_slim_more) + G4 raw IDs in ChatLineSnapshot
//  EV-6: G5 ExpRecorder.GoalEnd all 6 legacy Classify branches + goals.jsonl direct load vs events*.jsonl rebuild parity
//        (by/cls/cause/count/BlockState) + direct source scan verifying 0 ExpRun.Classify declarations and calls
//  EV-8: last_decision.report + H10 golden-8d54d826b.json byte-exact parity (bridge_v3, goal_tail_before + 1 field)
//        + H6 ExpeditionLedger.Lost + S15 FirstRepairState.Lost
using System;
using System.Collections.Generic;
using SR = TestStepRefs;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ReportEventsTests
{
    static void Check(bool cond, string msg) => Program.Check(cond, msg);

    static string Esc(string s) => TestReportInputs.Esc(s);

    static List<string> RenderLines(ReportEventsFacts f)
    {
        var lines = new List<string>();
        if (f?.Events == null) return lines;
        for (int i = 0; i < f.Events.Count; i++)
        {
            var ev = f.Events[i];
            if (ev != null) lines.Add(AIReportEvents.RenderEvent(ev, f.LatestResultEventSeq, f.LastDecisionReport));
        }
        return lines;
    }

    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    sealed class GoldenFixture
    {
        public string SourceCommitFull;
        public string[] EvPointer;
        public string[] EvFull;
        public string SrShort;
        public string SrDetailed;
        public string ChatFull;
        public string ChatSlim;
        public int ChatSlimMore;
        public string BridgeV3;
        public string GoalTailBefore;
        public float ChatNow;
        public int ChatSeen;
        public int[] ChatPinSeqs;
        public long GoalUnix;
        public int LastDecisionReport;
        public long LastDecisionUnix;
    }

    static GoldenFixture LoadGolden()
    {
        string path = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "stage8a-golden-8d54d826b.json");
        using (var doc = JsonDocument.Parse(File.ReadAllText(path)))
        {
            var root = doc.RootElement;
            var outputs = root.GetProperty("outputs");
            var inputs = root.GetProperty("fixed_inputs");
            var chatIn = inputs.GetProperty("chat");
            var goalIn = inputs.GetProperty("goal");
            var ldIn = goalIn.GetProperty("last_decision");

            string[] ReadStrArray(JsonElement el)
            {
                var arr = new string[el.GetArrayLength()];
                int idx = 0;
                foreach (var item in el.EnumerateArray()) arr[idx++] = item.GetString();
                return arr;
            }
            int[] ReadIntArray(JsonElement el)
            {
                var arr = new int[el.GetArrayLength()];
                int idx = 0;
                foreach (var item in el.EnumerateArray()) arr[idx++] = item.GetInt32();
                return arr;
            }

            return new GoldenFixture
            {
                SourceCommitFull = root.GetProperty("source_commit_full").GetString(),
                EvPointer = ReadStrArray(outputs.GetProperty("ev_pointer")),
                EvFull = ReadStrArray(outputs.GetProperty("ev_full")),
                SrShort = outputs.GetProperty("sr_short").GetString(),
                SrDetailed = outputs.GetProperty("sr_detailed").GetString(),
                ChatFull = outputs.GetProperty("chat_full").GetString(),
                ChatSlim = outputs.GetProperty("chat_slim").GetString(),
                ChatSlimMore = outputs.GetProperty("chat_slim_more").GetInt32(),
                BridgeV3 = outputs.GetProperty("bridge_v3").GetString(),
                GoalTailBefore = outputs.GetProperty("goal_tail_before").GetString(),
                ChatNow = chatIn.GetProperty("now").GetSingle(),
                ChatSeen = chatIn.GetProperty("seen").GetInt32(),
                ChatPinSeqs = ReadIntArray(chatIn.GetProperty("pinSeqs")),
                GoalUnix = goalIn.GetProperty("unix").GetInt64(),
                LastDecisionReport = ldIn.GetProperty("report").GetInt32(),
                LastDecisionUnix = ldIn.GetProperty("unix").GetInt64(),
            };
        }
    }

    static bool IsComment(SyntaxTrivia tr)
    {
        var k = tr.Kind();
        return k == SyntaxKind.SingleLineCommentTrivia
            || k == SyntaxKind.MultiLineCommentTrivia
            || k == SyntaxKind.SingleLineDocumentationCommentTrivia
            || k == SyntaxKind.MultiLineDocumentationCommentTrivia;
    }

    static string StripComments(SyntaxNode node)
    {
        var sb = new StringBuilder();
        foreach (var tok in node.DescendantTokens())
        {
            foreach (var tr in tok.LeadingTrivia)
                if (!IsComment(tr)) sb.Append(tr.ToFullString());
            sb.Append(tok.Text);
            foreach (var tr in tok.TrailingTrivia)
                if (!IsComment(tr)) sb.Append(tr.ToFullString());
        }
        return sb.ToString();
    }

    static string StripComments(string src)
        => StripComments(CSharpSyntaxTree.ParseText(src).GetRoot());

    static string ExtractMethodBody(string src, string methodName)
    {
        var root = CSharpSyntaxTree.ParseText(src).GetRoot();
        var method = root.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.ValueText == methodName);
        if (method == null) return "";
        return method.Body != null ? StripComments(method.Body)
            : method.ExpressionBody != null ? StripComments(method.ExpressionBody) : "";
    }

    static void DirectPayloads()
    {
        void Verify<T>(Func<T, EventRecord> make, T fallback) where T : class, IEventPayload
        {
            var empty = make(null);
            var normal = make(fallback);
            Check(ReferenceEquals(normal.Payload, fallback) && empty.Payload is T
                && AIReportEvents.RenderEvent(empty, 0, 0) == AIReportEvents.RenderEvent(normal, 0, 0),
                "EV direct payload and null fallback: " + typeof(T).Name);
        }
        Verify(x => EventRecord.CraftSmeltOverlapAdjusted(x), new SmeltOverlapAdjustEntry(SmeltOverlapAdjustKind.MovedAfterTake, StepRefFact.None, StepRefFact.None, "", 0, 0));
        Verify(x => EventRecord.CraftSmeltOverlapAfterSet(x), new SmeltOverlapAfterSetEntry(SmeltOverlapAfterSetKind.ExtraPutBetween, 0, 0, 0, StepRefFact.None));
        Verify(x => EventRecord.CraftStationIntentTaken(x), new SiEventSnap(false, null));
        Verify(x => EventRecord.StorageChestPlace(x), ChestSkipNote.Silent);
        Verify(x => EventRecord.StorageOwedStoreHeld(x), OwedStoreHeldFact.Error);
        Verify(x => EventRecord.StorageGearMarkCleared(x), new GearMarkClearedNote(GearClearReason.Gone, "", false, -1));
        Verify(x => EventRecord.StorageGearMoveDeferred(x), new GearMoveDeferredNote(GearDeferKind.ShareNoRoom, "", -1));
        Verify(x => EventRecord.StorageStoreNoRoom(x), new StoreNoRoomSnap(false, null, 0, ChestTableAge.None, StoreFullChests.None));
        Verify(x => EventRecord.BaseWorldFarmAskDone(x), new BasePlanFarmAskDone(false, null, null));
        Verify(x => EventRecord.CombatSelfDefence(x), new SelfDefenceFact(false, 0, "", 0f));
        Verify(x => EventRecord.ShareClaimsReleased(x), new ShareClaimsReleasedNote("", "", 0, null));
    }

    public static void Run()
    {
        DirectPayloads();
        var golden = LoadGolden();
        Check(golden.SourceCommitFull == "8d54d826b2160efae6eb970582d5209da9a88aee",
            "H10 fixture stage8a-golden-8d54d826b.json pins source_commit_full 8d54d826b2160efae6eb970582d5209da9a88aee");
        Ev1();
        Ev2(golden);
        Ev3(golden);
        Ev4();
        Ev5(golden);
        Ev6();
        Ev8(golden);
        Ev9_Stage8b();
        Ev10_BridgeV1AndPointerSplit();
        Ev11_Stage8cC1();
        Ev12_Stage8cC2();
        Ev13_Stage9bStepRefs();
        Ev14_Stage9bGrounds();
        Ev15_Stage9bStorageValues();
        Ev16_Stage9bB1FailRefs();
        Ev17_BasePlanPref();
        WiringGuard();
    }

    // ---- EV-1: EventQueue lifecycle, G2 3 scenes, G6 no overwrite, H8 _inFlightMaxSeq boundary
    static void Ev1()
    {
        // Basic lifecycle: Add -> Take -> Lost (merges ahead of newer Pending in Seq order) -> Take -> Answered -> Clear / ClearPending
        var q = new EventQueue();
        long s1 = q.Add(EventRecord.CraftK3GatherEnded(SR.Ref("step-A"), true, unix: 100));
        long s2 = q.Add(EventRecord.CraftK3GatherEnded(SR.Ref("step-B"), true, unix: 101));
        Check(s1 == 1 && s2 == 2 && q.LastSeq == 2 && q.PendingCount == 2 && !q.HasInFlight,
            "EV-1 Add assigns monotonic Seq and keeps items in Pending");

        var t1 = q.Take();
        long s3 = q.Add(EventRecord.CraftK3GatherEnded(SR.Ref("step-C"), true, unix: 102));
        Check(t1.Count == 2 && t1[0].Seq == 1 && t1[1].Seq == 2 && q.InFlightCount == 2 && q.PendingCount == 1 && s3 == 3,
            "EV-1 Take moves Pending to InFlight and freezes snapshot while new events go to Pending");

        q.Lost();
        Check(!q.HasInFlight && q.PendingCount == 3, "EV-1 Lost returns InFlight to Pending");
        var t2 = q.Take();
        Check(t2.Count == 3 && t2[0].Seq == 1 && t2[1].Seq == 2 && t2[2].Seq == 3
              && AIReportEvents.RenderEvent(t2[0], 0, 0).Contains("step-A")
              && AIReportEvents.RenderEvent(t2[1], 0, 0).Contains("step-B")
              && AIReportEvents.RenderEvent(t2[2], 0, 0).Contains("step-C"),
            "EV-1 Lost merges InFlight ahead of Pending in ascending Seq order");

        long ans = q.Answered();
        Check(ans == 3 && !q.HasInFlight && q.PendingCount == 0 && q.Take().Count == 0,
            "EV-1 Answered returns max Seq and empties InFlight");

        // ClearPending preserves InFlight and _inFlightMaxSeq; Clear(false) keeps _seq; Clear(true) resets _seq
        long s4 = q.Add(EventRecord.CraftK3GatherEnded(SR.Ref("step-D"), true, unix: 103));
        q.Take();
        q.Add(EventRecord.CraftK3GatherEnded(SR.Ref("step-E"), true, unix: 104));
        q.ClearPending();
        Check(q.PendingCount == 0 && q.InFlightCount == 1 && q.Answered() == s4,
            "EV-1 ClearPending clears only Pending and leaves InFlight and _inFlightMaxSeq intact");

        q.Add(EventRecord.CraftK3GatherEnded(SR.Ref("step-F"), true, unix: 105));
        q.Clear(resetSeq: false);
        long sAfterKeep = q.Add(EventRecord.CraftK3GatherEnded(SR.Ref("step-G"), true, unix: 106));
        Check(sAfterKeep > s4 && q.LatestResultSeq == 0, "EV-1 Clear(false) preserves monotonic Seq");
        q.Clear(resetSeq: true);
        Check(q.LastSeq == 0 && q.PendingCount == 0 && q.InFlightCount == 0 && q.Add(EventRecord.CraftK3GatherEnded(SR.Ref("step-H"), true, unix: 107)) == 1,
            "EV-1 Clear(true) resets Seq to 0");

        // G6: two structured events with identical rendered text are both preserved with distinct Seq
        var g6 = new EventQueue();
        long d1 = g6.Add(EventRecord.CraftK3GatherEnded(SR.Ref("gather CopperOre 5"), true, unix: 200));
        long d2 = g6.Add(EventRecord.CraftK3GatherEnded(SR.Ref("gather CopperOre 5"), true, unix: 201));
        var dTake = g6.Take();
        string dText0 = AIReportEvents.RenderEvent(dTake[0], 0, 0);
        string dText1 = AIReportEvents.RenderEvent(dTake[1], 0, 0);
        Check(d1 != d2 && dTake.Count == 2 && dText0 == dText1 && dText0.Contains("gather CopperOre 5"),
            "EV-1 G6 identical rendered structured events are both preserved with distinct Seq");

        // G2 scene 1: GoalCondition InFlight -> same-words result R added + RemovePendingAndInFlight(O) -> Lost -> Take => O 0, R 1
        var g2a = new EventQueue();
        g2a.Add(EventRecord.ExecObserved("요청 수량 확보", goalRev: 1, isGoalCondition: true, unix: 300));
        var snap2a = g2a.Take();
        var r2a = AIStepResult.Decide(new StepEndIn { Path = StepPath.Finished, Step = "gather Wood 10", Source = "llm:c#1", GoalDo = "gather", Detail = "요청 수량 확보", DoneN = -1, GroundCut = -1, HeldCut = -1, Unix = 301 });
        g2a.RemovePendingAndInFlight(ev => ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.GoalCondition && !string.IsNullOrEmpty(ev.ObsText) && ev.ObsText == r2a.What);
        g2a.Add(EventRecord.FromStepResult(r2a));
        Check(snap2a.Count == 1 && snap2a[0].Kind == EventKind.ExecutionObserved && snap2a[0].ObsText == "요청 수량 확보",
            "EV-1 G2 scene 1 keeps taken snapshot immutable");
        g2a.Lost();
        var retry2a = g2a.Take();
        Check(retry2a.Count == 1 && retry2a[0].Kind == EventKind.StepResult && retry2a[0].StepResult.What == "요청 수량 확보",
            "EV-1 G2 scene 1 (GoalCondition InFlight -> result R + remove O -> Lost -> Take): O 0, R 1");

        // G2 scene 2: GoalCondition InFlight -> removed -> Lost -> Take => O 0; General observation with same text preserved
        var g2b = new EventQueue();
        g2b.Add(EventRecord.ExecObserved("조건 충족", goalRev: 2, isGoalCondition: true, unix: 310));
        g2b.Add(EventRecord.ExecObserved("조건 충족", goalRev: 2, isGoalCondition: false, unix: 311));
        g2b.Take();
        int removedCond = g2b.RemovePendingAndInFlight(ev => ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.GoalCondition && ev.ObsText == "조건 충족");
        g2b.Lost();
        var retry2b = g2b.Take();
        Check(removedCond == 1 && retry2b.Count == 1 && retry2b[0].SubKind == (int)ExecEventKind.General,
            "EV-1 G2 scene 2 (GoalCondition InFlight -> removed -> Lost -> Take): GoalCondition dropped, General preserved");

        // G2 scene 3: O InFlight -> Answered -> Take => O 0
        var g2c = new EventQueue();
        g2c.Add(EventRecord.ExecObserved("요청 수량 확보", goalRev: 1, isGoalCondition: true, unix: 320));
        g2c.Take();
        long ans2c = g2c.Answered();
        Check(ans2c == 1 && g2c.Take().Count == 0,
            "EV-1 G2 scene 3 (O InFlight -> Answered -> Take): O 0");

        // H8: removing the max-Seq GoalCondition from InFlight (even until HasInFlight == false) keeps _inFlightMaxSeq;
        //     unrelated observations stay; empty subsequent report does not roll boundary back to 0.
        var h8 = new EventQueue();
        long seqOther = h8.Add(EventRecord.ExecObserved("목표 진척 후보 없음", goalRev: 3, isGoalCondition: false, unix: 400));
        long seqMax = h8.Add(EventRecord.ExecObserved("목표 달성", goalRev: 3, isGoalCondition: true, unix: 401));
        h8.Take();
        int remGoal = h8.RemovePendingAndInFlight(ev => ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.GoalCondition && ev.ObsText == "목표 달성");
        Check(remGoal == 1 && h8.InFlightCount == 1 && h8.HasInFlight,
            "EV-1 H8 removing GoalCondition observation preserves General observation");
        int remGen = h8.RemovePendingAndInFlight(ev => ev.Kind == EventKind.ExecutionObserved && ev.SubKind == (int)ExecEventKind.General);
        Check(remGen == 1 && !h8.HasInFlight && h8.InFlightCount == 0,
            "EV-1 H8 after removing all InFlight observations HasInFlight is false");
        long lastAnsweredEventSeq = 0;
        long ansH8 = h8.Answered();
        if (ansH8 > 0) lastAnsweredEventSeq = Math.Max(lastAnsweredEventSeq, ansH8);
        Check(seqOther == 1 && seqMax == 2 && ansH8 == seqMax && lastAnsweredEventSeq == seqMax,
            "EV-1 H8 Answered() still returns pre-deletion max Seq (" + ansH8 + ") even when HasInFlight == false");
        var emptyTake = h8.Take();
        long emptyAns = h8.Answered();
        if (emptyAns > 0) lastAnsweredEventSeq = Math.Max(lastAnsweredEventSeq, emptyAns);
        Check(emptyTake.Count == 0 && emptyAns == 0 && lastAnsweredEventSeq == seqMax,
            "EV-1 H8 empty next report Answered() == 0 never retreats LastAnsweredEventSeq");

        // P7: structured GoalCondition matching removes across Pending and InFlight while preserving empty and General entries
        var p7 = new EventQueue();
        p7.Add(EventRecord.ExecObserved("칸 (1,2) 도착", goalRev: 4, isGoalCondition: true, unix: 500));
        p7.Add(EventRecord.ExecObserved("칸 (1,2) 도착", goalRev: 4, isGoalCondition: false, unix: 501));
        p7.Add(EventRecord.ExecObserved("", goalRev: 4, isGoalCondition: true, unix: 502));
        p7.Take();
        p7.Add(EventRecord.ExecObserved("칸 (1,2) 도착", goalRev: 4, isGoalCondition: true, unix: 503));
        p7.Add(EventRecord.ExecObserved("다른 조건", goalRev: 4, isGoalCondition: true, unix: 504));
        int p7Removed = p7.RemovePendingAndInFlight(ev =>
            ev.Kind == EventKind.ExecutionObserved
            && ev.SubKind == (int)ExecEventKind.GoalCondition
            && !string.IsNullOrEmpty(ev.ObsText)
            && ev.ObsText == "칸 (1,2) 도착");
        bool p7Counts = p7Removed == 2 && p7.InFlightCount == 2 && p7.PendingCount == 1;
        p7.Lost();
        var p7Left = p7.Take();
        Check(p7Counts && p7Left.Count == 3 && p7Left[0].SubKind == (int)ExecEventKind.General && p7Left[1].ObsText == "" && p7Left[2].ObsText == "다른 조건",
            "EV-1 P7 structured GoalCondition removal drops exact non-empty matches from Pending and InFlight while keeping General, empty, and non-matching entries");

        // P8: EventQueue.Take() and ReportEventsFacts deep-copy StepResult so mutating taken or eventsFacts never mutates queued/recovered records.
        var p8 = new EventQueue();
        var p8Sr = AIStepResult.Decide(new StepEndIn { Path = StepPath.Finished, Step = "gather Wood 5", Source = "llm:claude#8", GoalDo = "gather", Detail = "원본 사유", DoneN = -1, GroundCut = -1, HeldCut = -1, Unix = 600 });
        p8.Add(EventRecord.FromStepResult(p8Sr));
        var p8Taken = p8.Take();
        var p8Facts = new ReportEventsFacts(p8Taken, p8.LatestResultSeq, 0);
        p8Taken[0].StepResult.What = "MUTATED_TAKEN";
        bool factsIsolatedFromTaken = p8Facts.Events[0].StepResult.What == "원본 사유";
        p8Facts.Events[0].StepResult.What = "MUTATED_FACTS";
        p8.Lost();
        var p8Recovered = p8.Take();
        Check(factsIsolatedFromTaken && p8Recovered.Count == 1 && p8Recovered[0].StepResult.What == "원본 사유",
            "EV-1 P8 mutating EventQueue.Take() and ReportEventsFacts StepResult leaves queued/recovered EventQueue records unchanged");
    }

    // ---- EV-2: StepResult detailed transition on pushback + GoalRev + StepEndIn.AnswerReport (P6)
    static void Ev2(GoldenFixture golden)
    {
        var q = new EventQueue();
        var r1 = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.Finished, Step = "gather Wood 10", Source = "llm:claude#5", GoalDo = "gather",
            Detail = "요청 수량 확보 \"10/10\"", InPlan = true, PlanAt = 1, PlanOf = 2,
            DoneN = -1, GroundCut = -1, HeldCut = -1, GoalRev = 10, At = 100f, Unix = 1794320000,
        });
        var r2 = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.UpperStop, Step = "explore", Source = "llm:claude#5", GoalDo = "explore",
            Detail = "위쪽 LLM이 이 단계를 끝냄(step.stop)", InPlan = true, PlanAt = 2, PlanOf = 2,
            DoneN = -1, GroundCut = -1, HeldCut = -1, GoalRev = 11, AnswerReport = 27, At = 120f, Unix = 1794320020,
        });
        long seq1 = q.Add(EventRecord.FromStepResult(r1));
        long seq2 = q.Add(EventRecord.FromStepResult(r2));
        var taken = q.Take();
        Check(q.LatestResultSeq == seq2 && taken.Count == 2
              && taken[0].CauseId == "llm:claude#5" && taken[1].CauseId == "llm:claude#5"
              && taken[0].GoalRev == 10 && taken[1].GoalRev == 11
              && taken[1].AnswerReport == 27 && r2.Answer == 0 && r2.StopAnswerReport == 27 && r2.GoalRev == 11,
            "EV-2 GoalRev distinguishes two runs under same Source and StepEndIn.AnswerReport populates StepResult.StopAnswerReport / EventRecord.AnswerReport without setting StepResult.Answer");

        var facts = new ReportEventsFacts(taken, q.LatestResultSeq, 27);
        var rendered = RenderLines(facts);
        Check(rendered.Count == 2
              && rendered[0] == golden.SrDetailed
              && rendered[1] == "계획 2/2단계 완료(위쪽이 끝냄): explore",
            "EV-2 pushed-back StepResult renders detailed line while latest StepResult renders short line");

        // P6: UpperStop with AnswerReport=27 keeps Answer==0 (StopAnswerReport==27) and WhyEnded renders cleanly.
        string whyPlain27 = AIStepResult.WhyEnded(r2, 1794320020);
        var p6Orders = new AIHostOrders();
        p6Orders.Add(new HostOrder { Id = 1, Text = "탐험 멈춰줘", At = 100f, State = "미룸", NoteReport = 27, NoteWhy = "장비 먼저 정비" }, null);
        string fzP6 = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic", NowT = 120f, Unix = 1794320020,
            Goal = new GoalFacts { NowT = 120f, Unix = 1794320020, LastEnd = r2, Orders = p6Orders },
            Esc = Esc,
        }).ReportJson;
        Check(r2.Answer == 0 && r2.StopAnswerReport == 27 && EventRecord.FromStepResult(r2).AnswerReport == 27
              && !whyPlain27.Contains("까닭은 last_decision")
              && fzP6.Contains("\"answer_report\":27") && fzP6.Contains("\"note\":\"장비 먼저 정비\""),
            "EV-2 P6 UpperStop keeps Answer==0 (StopAnswerReport==27) and 4-zone host_orders preserves answer_report and note");

        // Verify EndByStop sets endIn.AnswerReport = report (covers both immediate and delayed combat stop)
        string plannerSrc = Src("AIPlanner.cs");
        int stopIdx = plannerSrc.IndexOf("private static void EndByStop(", StringComparison.Ordinal);
        int stopEnd = stopIdx < 0 ? -1 : plannerSrc.IndexOf("\n    }", stopIdx, StringComparison.Ordinal);
        string stopBody = stopIdx > 0 && stopEnd > stopIdx ? plannerSrc.Substring(stopIdx, stopEnd - stopIdx) : "";
        Check(stopBody.Contains("endIn.AnswerReport = report;") && plannerSrc.Contains("S._pendingStopReport = _reqReport;"),
            "EV-2 AIPlanner.EndByStop forwards report into StepEndIn.AnswerReport for immediate and combat-delayed step.stop");
    }

    // ---- EV-3: structured OrderState pointer vs full rendering from production inputs + StepResult golden parity
    static void Ev3(GoldenFixture golden)
    {
        var q = new EventQueue();
        var order5 = new HostOrder { Id = 5, Text = "나무 좀", At = 10f, State = "따름", Source = "llm:claude#1" };
        EventRecord changedRec = null;
        AIHostOrders.Change(order5, "미룸", OrderNoteValue.OfAnswer(12, "장비 먼저 수리"), "hold: 장비 먼저 수리",
            (o, was, why, ws) => changedRec = EventRecord.FromOrderChanged(o, why, ws, unix: 1000, goalRev: 2));
        q.Add(changedRec);
        q.Add(EventRecord.ReplanMoveScriptStall("평범한 사건 줄", Array.Empty<string>(), unix: 1001));
        var taken = q.Take();

        var lines12 = RenderLines(new ReportEventsFacts(taken, 0, 12));
        var lines13 = RenderLines(new ReportEventsFacts(taken, 0, 13));
        Check(lines12.Count == 2 && lines13.Count == 2
              && lines12[0] == "호스트 지시 #5을 미룸(hold: 장비 먼저 수리)"
              && lines13[0] == "호스트 지시 #5을 미룸(hold: 장비 먼저 수리)"
              && lines12[1] == "평범한 사건 줄",
            "EV-3 structured OrderState/Changed renders full production reason without legacy pointer splitting");

        var sr = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.Finished, Step = "gather Wood 10", Source = "llm:claude#1", GoalDo = "gather",
            Detail = "요청 수량 확보 \"10/10\"", InPlan = true, PlanAt = 1, PlanOf = 2,
            DoneN = -1, GroundCut = -1, HeldCut = -1, At = 100f, Unix = 1794320000,
        });
        var srQueue = new EventQueue();
        long s1 = srQueue.Add(EventRecord.FromStepResult(sr));
        var srSnap = srQueue.Take();
        var shortRendered = RenderLines(new ReportEventsFacts(srSnap, s1, 0));
        var detailedRendered = RenderLines(new ReportEventsFacts(srSnap, s1 + 1, 0));
        Check(shortRendered.Count == 1 && shortRendered[0] == golden.SrShort,
            "EV-3 H10 sr_short matches 8d54d826b GOLDEN fixture byte-for-byte");
        Check(detailedRendered.Count == 1 && detailedRendered[0] == golden.SrDetailed,
            "EV-3 H10 sr_detailed matches 8d54d826b GOLDEN fixture byte-for-byte");
    }

    // ---- EV-4 (P-012): Core 3 renderers 2x determinism + post-mutation invariance via real GoalFacts.CloneSnapshot
    static void Ev4()
    {
        const float NowT = 500f;
        const long Unix = 1794320000;

        // Live mutable objects simulating Gather inputs
        var liveCutTiles = new List<(int x, int y, string ground)> { (3, 4, "Dirt") };
        var liveLastEnd = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.AreaEnd, Step = "farm Wood 5", Source = "llm:claude#4", GoalDo = "farm",
            InPlan = true, PlanAt = 1, PlanOf = 2, DoneN = 2, GroundCut = 1, HeldCut = 0, RootCut = 0,
            CutTiles = liveCutTiles, GoalOrders = new[] { 5 }, Ended = new EndedGoal { Do = "farm", Item = "Wood", Mode = "plant", Slot = 2 },
            At = 480f, Unix = Unix - 20, GoalRev = 7,
        });
        var livePlan = new AIPlanQueue();
        var step0 = new PlanStep("farm", "Wood", 5, "rect:1,1,3,3", mode: "plant");
        var step1 = new PlanStep("store", "Wood", 0, "base");
        var codeStep = new PlanStep("store", "Stone", 0, "base");
        livePlan.Set("llm:claude#4", new List<PlanStep> { step0, step1 });
        livePlan.InsertBefore(1, new List<PlanStep> { codeStep }, AIPlanCode.Deposit);
        livePlan.Hold(liveLastEnd, 480f);

        var liveDropRun = new PlanStep("take", "CopperOre", 6, "base");
        var liveDropped = new PlanDroppedNote();
        liveDropped.Set("plan", 3, new List<PlanStep> { liveDropRun, new PlanStep("home", null, 0) }, liveDropRun, "3개 꺼냄", "llm:claude#4");

        var liveOrderGoal = new OrderGoal { Do = "gather", Item = "Wood", Count = 10 };
        var liveOrderNoteResult = liveLastEnd.Copy();
        var liveOrders = new AIHostOrders();
        var liveOrder1 = new HostOrder { Id = 5, Text = "/ai goal gather Wood 10", At = 420f, Unix = Unix - 80, State = "따름", Source = "llm:claude#4", Goal = liveOrderGoal, NoteResult = liveOrderNoteResult };
        liveOrders.Add(liveOrder1, null);

        var liveDecisionSteps = new List<PlanStep> { new PlanStep("farm", "Wood", 5), new PlanStep("store", "Wood", 0, "base") };
        var liveDecision = new DecisionFacts { Decision = "set", Steps = liveDecisionSteps, Order = "follow", Why = "밭 작업", Report = 12, At = 450f, Unix = Unix - 50 };
        var liveEndedList = new List<AIGoalCount.EndedRow>
        {
            new AIGoalCount.EndedRow { Do = "gather", Item = "Wood", CountIs = "total", End = "completed", Count = 10, HaveThen = 10, Got = 10, Orders = new List<int> { 5 }, At = 470f, Unix = Unix - 30 },
        };
        var liveHaveDict = new Dictionary<string, int> { [GoalFacts.HaveKey("gather", "Wood")] = 12 };
        var liveStepHave = new AIGoalCount.HaveResult
        {
            Total = 7, Bag = 5, Chests = 2, ChestsOn = true, Broken = 1,
            ByChest = new List<AIGoalCount.ChestCount> { new AIGoalCount.ChestCount { Tile = "1,2", Amount = 2, Live = true } },
        };

        // Call the exact production GoalFacts.CloneSnapshot(raw) method used by AIPlanner.GoalFactsGather
        var raw = new GoalFacts
        {
            NowT = NowT, Unix = Unix, Real = true, Source = "llm:claude#4", Text = "나무 10개", Do = "gather", Item = "Wood",
            Count = 10, CountIs = "total", By = "me", StartTime = 460f,
            LastEnd = liveLastEnd,
            StepOk = true, StepHave = liveStepHave, StepGot = 3, StepBag = 5,
            Ended = liveEndedList,
            HaveNow = liveHaveDict,
            Plan = livePlan, Dropped = liveDropped, Orders = liveOrders,
            LastDecision = liveDecision,
        };
        var goalFacts = GoalFacts.CloneSnapshot(raw);

        var liveEventQueue = new EventQueue();
        long rSeq = liveEventQueue.Add(EventRecord.FromStepResult(liveLastEnd));
        var ord = new HostOrder { Id = 5, State = "미룸", NoteReport = 12, NoteWhy = "장비 먼저 수리" };
        liveEventQueue.Add(EventRecord.FromOrderChanged(ord, "hold: 장비 먼저 수리", "llm:claude#12", unix: Unix - 10));
        var takenEvents = liveEventQueue.Take();
        var eventsFacts = new ReportEventsFacts(takenEvents, liveEventQueue.LatestResultSeq, 12);

        var liveChat = new AIChatLog();
        var liveTo = new List<string> { "claude" };
        liveChat.Add(400f, "host", "Host", liveTo, false, "나무 모아 와", unix: Unix - 100);
        liveChat.Add(450f, "claude", "Claude", null, false, "알겠어", unix: Unix - 50);
        var chatFacts = liveChat.Capture(NowT, "claude", 0, false, null);

        Func<string, string> nameOf = id => id == "claude" ? "Claude" : id;
        string RenderAll()
        {
            var fz = AIReportFourZone.Render(new FourZoneInput
            {
                Trigger = "periodic", NowT = goalFacts.NowT, Unix = goalFacts.Unix,
                Goal = goalFacts, Events = eventsFacts, Chat = chatFacts, ChatNameOf = nameOf, Esc = Esc,
            });
            return fz.ReportJson
                + "|" + AIReportGoal.BridgeJson(goalFacts, Esc, fz.Exposure)
                + "|" + AIReportEvents.BridgeJson(eventsFacts, chatFacts, Esc)
                + "|" + AIReportEvents.ChatJson(chatFacts, nameOf, Esc);
        }

        string pass1 = RenderAll();
        string pass2 = RenderAll();
        Check(pass1 == pass2 && pass1.Contains("붙잡힘 — 막힘(된 칸 2/3)") && pass1.Contains("(코드: 맡기기)"),
            "EV-4 Core 4-zone renderers are byte-identical on repeated renders and preserve HeldIsLastEnd + CodeKind marks on GoalFacts.CloneSnapshot");

        // Mutate EVERY live object, raw draft, taken event snapshot, and EVERY nested mutable element!
        liveCutTiles.Add((99, 99, "Lava"));
        liveLastEnd.Orders[0] = 999;
        liveLastEnd.Ended.Item = "MUTATED";
        liveLastEnd.What = "MUTATED";
        liveLastEnd.Word = "MUTATED";
        livePlan.Held.Steps[0].Count = 999;
        livePlan.Held.Steps[0].Item = "MUTATED";
        livePlan.Held.Result.What = "MUTATED";
        livePlan.Held.Result.Orders[0] = 888;
        livePlan.Clear();
        liveDropRun.Count = 999;
        liveDropped.Clear();
        liveOrderGoal.Count = 999;
        liveOrderGoal.Item = "MUTATED";
        liveOrderNoteResult.Word = "MUTATED";
        liveOrder1.Text = "MUTATED";
        liveOrder1.State = "포기";
        liveOrders.Clear();
        liveDecision.Why = "MUTATED";
        liveDecisionSteps[0].Count = 999;
        liveDecisionSteps[0].Item = "MUTATED";
        liveDecisionSteps.Add(new PlanStep("home", null, 0));
        liveEndedList[0].Orders.Add(777);
        liveEndedList[0].Item = "MUTATED";
        liveEndedList.Clear();
        liveHaveDict[GoalFacts.HaveKey("gather", "Wood")] = 999;
        liveStepHave.Total = 999;
        liveStepHave.Bag = 999;
        liveStepHave.Chests = 999;
        liveStepHave.ByChest[0] = new AIGoalCount.ChestCount { Tile = "8,8", Amount = 88, Live = false };
        liveStepHave.ByChest.Add(new AIGoalCount.ChestCount { Tile = "9,9", Amount = 99 });
        raw.LastEnd = null;
        raw.Plan = null;
        raw.StepHave = null;
        takenEvents[0].StepResult.What = "MUTATED_TAKEN";
        liveEventQueue.Add(EventRecord.CraftK3GatherEnded(SR.Ref("EXTRA_AFTER_TAKE"), true, unix: Unix));
        liveEventQueue.Clear(true);
        liveTo.Add("gpt");
        liveChat.Lines[0].Text = "MUTATED";
        liveChat.Add(499f, "gpt", "GPT", new List<string> { "claude" }, false, "EXTRA_CHAT", unix: Unix - 1);
        liveChat.Clear();

        string pass3 = RenderAll();
        bool stepHaveCloned = goalFacts.StepHave != null
            && goalFacts.StepHave.Total == 7 && goalFacts.StepHave.Bag == 5 && goalFacts.StepHave.Chests == 2
            && goalFacts.StepHave.ByChest.Count == 1 && goalFacts.StepHave.ByChest[0].Tile == "1,2" && goalFacts.StepHave.ByChest[0].Amount == 2;
        Check(rSeq == 1 && pass3 == pass1 && stepHaveCloned,
            "EV-4 P-012 GoalFacts.CloneSnapshot + ReportEventsFacts + ChatFacts remain byte-identical after mutating all live objects (including StepHave.ByChest & taken events)");

        // Source wiring guard: AIPlanner.GoalFacts.cs GoalFactsGather delegates to GoalFacts.CloneSnapshot(
        string gatherBody = ExtractMethodBody(Src("AIPlanner.GoalFacts.cs"), "GoalFactsGather");
        Check(gatherBody.Contains("return GoalFacts.CloneSnapshot("),
            "EV-4 AIPlanner.GoalFacts.cs GoalFactsGather delegates directly to GoalFacts.CloneSnapshot(");
    }

    // ---- EV-5: G11 Unix single clock + v1/v2 t replay + N/N+1 full & slim 3 scenes + H10 chat GOLDEN + G4 raw IDs
    static void Ev5(GoldenFixture golden)
    {
        // G11: single clock read across ChatLine.Unix, chat.jsonl t, and Wrote unix even with an advancing clock
        long clockTick = 1800000100;
        long wroteUnix = -1;
        string wroteJson = null;
        string appendedLine = null;
        var chatFile = new AIChatFile
        {
            WorldDir = () => "C:\\dummy-world",
            WorldId = () => "w1",
            Clock = () => ++clockTick,
            ClockText = () => "2027-01-15T17:21:41.000+09:00",
            NewSess = () => "abcd1234",
            Append = (p, text) => appendedLine = text,
            NameOf = id => id == "claude" ? "Claude" : id,
            Wrote = (id, role, nk, l, x, u, json) => { wroteUnix = u; wroteJson = json; },
        };
        var clockLog = new AIChatLog { File = chatFile };
        var added = clockLog.Add(10f, "host", "Host", new List<string> { "claude" }, false, "@Claude 안녕");
        var parsed = ExpJson.Parse((appendedLine ?? "").Trim()) as Dictionary<string, object>;
        long fileT = parsed != null ? ExpJson.GetL(parsed, "t") : -1;
        Check(added.Unix == 1800000101 && fileT == 1800000101 && wroteUnix == 1800000101 && clockTick == 1800000101 && wroteJson == (appendedLine ?? "").Trim(),
            "EV-5 G11 ChatLine.Unix, chat.jsonl t, and Wrote DB unix match on single Clock() read across second boundary");

        // Explicit unix parameter takes precedence without calling Clock()
        var explicitLine = clockLog.Add(11f, "claude", "Claude", null, false, "네!", unix: 1800000999);
        var parsedExp = ExpJson.Parse((appendedLine ?? "").Trim()) as Dictionary<string, object>;
        Check(explicitLine.Unix == 1800000999 && ExpJson.GetL(parsedExp, "t") == 1800000999 && wroteUnix == 1800000999 && clockTick == 1800000101,
            "EV-5 G11 explicit unix parameter propagates identically to ChatLine.Unix, file t, and Wrote unix");

        // Legacy v1 and v2 chat.jsonl lines replay with their original t preserved
        string v1Line = "{\"v\":1,\"id\":\"s1.1\",\"sess\":\"s1\",\"seq\":1,\"t\":1760000111,\"clock\":\"2026-11-15T10:00:00.000+09:00\",\"play\":10,\"play_of\":\"claude\",\"plays\":{\"claude\":10},\"world\":\"w1\",\"from_id\":\"host\",\"from\":\"Host\",\"to\":[\"claude\"],\"to_names\":[\"Claude\"],\"to_all\":false,\"text\":\"구버전 v1\",\"tile\":null}";
        string v2Line = "{\"v\":2,\"id\":\"s1.2\",\"sess\":\"s1\",\"seq\":2,\"t\":1760000222,\"clock\":\"2026-11-15T10:01:00.000+09:00\",\"play\":121,\"play_of\":\"claude\",\"plays\":{\"claude\":121},\"world\":\"w1\",\"from_id\":\"claude\",\"from\":\"Claude\",\"role\":\"member\",\"in_talk\":true,\"to\":[],\"to_names\":[],\"to_all\":false,\"text\":\"버전 v2\",\"tile\":null}";
        var u1 = AIChatReplay.FromFileLine(v1Line, m => m == "claude", _ => new List<(double, double)> { (1760000101, 0) }, out _);
        var u2 = AIChatReplay.FromFileLine(v2Line, m => m == "claude", _ => new List<(double, double)> { (1760000101, 0) }, out _);
        Check(u1 != null && u1.AtUtc == 1760000111 && u1.Role == "host"
              && u2 != null && u2.AtUtc == 1760000222 && u2.Role == "member",
            "EV-5 G11 legacy v1 and v2 chat.jsonl rows replay with original t timestamps preserved");

        // G11 boundary N / N+1 across full & slim (3 scenes: current body excludes N+1, after Accept N+1 is new:true, after Lost <=N stays new:true)
        foreach (bool slim in new[] { false, true })
        {
            var present = new List<string> { "claude", "gpt" };
            var bLog = new AIChatLog { PresentNow = () => new List<string>(present) };
            bLog.Add(100f, "host", "Host", new List<string> { "claude" }, false, "이전 호스트 말", unix: 1000);       // seq 1 (heard)
            bLog.Add(110f, "gpt", "GPT", new List<string> { "claude" }, false, "이전 동료 말", unix: 1010);          // seq 2 (heard)
            present = new List<string> { "gpt" };
            bLog.Add(120f, "host", "Host", new List<string> { "gpt" }, false, "못 들은 말", unix: 1020);             // seq 3 (NOT heard by claude, N=3)
            int N = bLog.LastSeq;

            var snapN = bLog.Capture(200f, "claude", seenSeq: 0, slim: slim, pinSeqs: null);
            Check(snapN.MaxSeq == N, $"EV-5 G11 ({(slim ? "slim" : "full")}) Capture fixes MaxSeq = LastSeq ({N}) even when line N was unheard");

            // Line N+1 arrives while snapN is in flight
            present = new List<string> { "claude", "gpt" };
            bLog.Add(205f, "gpt", "GPT", new List<string> { "claude" }, false, "경계 뒤 말 N+1", unix: 1105);
            int nPlus1 = N + 1;

            // Scene (a): current snapshot body does NOT contain N+1
            string bodyN = AIReportEvents.ChatJson(snapN, id => id, Esc);
            Check(!bodyN.Contains("경계 뒤 말 N+1"), $"EV-5 G11 ({(slim ? "slim" : "full")}) scene A: captured body excludes N+1");

            // Scene (b): accepted -> seenSeq advances to snapN.MaxSeq (N) -> N+1 is new:true, <= N is not new
            var afterAccept = bLog.Capture(210f, "claude", seenSeq: snapN.MaxSeq, slim: slim, pinSeqs: null);
            Check(afterAccept.Lines.Any(l => l.Seq == nPlus1 && l.IsNew)
                  && afterAccept.Lines.Where(l => l.Seq <= N).All(l => !l.IsNew),
                $"EV-5 G11 ({(slim ? "slim" : "full")}) scene B: after Accept (seenSeq=N), N+1 is new:true and <=N is not new");

            // Scene (c): lost -> seenSeq stays 0 -> other-speaker lines <= N stay new:true
            var afterLost = bLog.Capture(210f, "claude", seenSeq: 0, slim: slim, pinSeqs: null);
            Check(afterLost.Lines.Any(l => l.Seq == 1 && l.IsNew)
                  && afterLost.Lines.Any(l => l.Seq == 2 && l.IsNew)
                  && afterLost.Lines.Any(l => l.Seq == nPlus1 && l.IsNew),
                $"EV-5 G11 ({(slim ? "slim" : "full")}) scene C: after Lost (seenSeq=0), other lines <=N keep new:true");
        }

        // H10 GOLDEN byte-exact comparison (chat_full, chat_slim, chat_slim_more) + G4 raw IDs in ChatLineSnapshot
        float chatNow = golden.ChatNow;
        var gLog = new AIChatLog();
        gLog.Add(chatNow - 2000f, "claude", "Claude", null, false, "오래된 내 말(2000초 전)", unix: 1794318000);
        gLog.Add(chatNow - 1000f, "claude", "Claude", null, false, "최근 내 말(1000초 전)", unix: 1794319000);
        gLog.Add(chatNow - 500f, "host", "Host", new List<string> { "claude" }, false, "호스트 지시(열림 핀)", unix: 1794319500);
        for (int i = 1; i <= 11; i++)
            gLog.Add(chatNow - (410 - 10 * i), "gpt", "GPT", new List<string> { "claude" }, false, $"동료 말 {i}", unix: 1794319590 + 10 * i);

        Func<string, string> mapName = id => id == "claude" ? "Claude" : id == "gpt" ? "GPT" : id;
        var fullFacts = gLog.Capture(chatNow, "claude", seenSeq: golden.ChatSeen, slim: false, pinSeqs: null);
        var slimFacts = gLog.Capture(chatNow, "claude", seenSeq: golden.ChatSeen, slim: true, pinSeqs: new HashSet<int>(golden.ChatPinSeqs));

        string fullJson = AIReportEvents.ChatJson(fullFacts, mapName, Esc);
        string slimJson = AIReportEvents.ChatJson(slimFacts, mapName, Esc);
        string slim4Zone = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Slim = true, NowT = chatNow, Unix = 1794320000L, Chat = slimFacts, ChatNameOf = mapName, Esc = Esc }).ReportJson;

        Check(fullJson == golden.ChatFull, "EV-5 H10 chat_full matches 8d54d826b GOLDEN fixture byte-for-byte");
        Check(slimJson == golden.ChatSlim && slimFacts.More == golden.ChatSlimMore,
            "EV-5 H10 chat_slim and chat_slim_more (2) match 8d54d826b GOLDEN fixture byte-for-byte (including F1-23 self say <= 1800s)");
        Check(slim4Zone.Contains($"\"chat_more\":{golden.ChatSlimMore}"),
            "EV-5 4-zone recent carries chat_more when slim trims older chat");
        // G4 Principle 4: ChatLineSnapshot holds raw speaker name (no "(나)") and raw recipient IDs
        Check(fullFacts.Lines[0].IsMe && fullFacts.Lines[0].From == "Claude" && !fullFacts.Lines[0].From.Contains("(나)")
              && fullFacts.Lines[2].ToIds.Count == 1 && fullFacts.Lines[2].ToIds[0] == "claude" && !fullFacts.Lines[2].ToAll,
            "EV-5 G4 ChatLineSnapshot stores raw From (no '(나)') and raw ToIds without display formatting");
    }

    // ---- EV-6: ExpRecorder.GoalEnd all 6 legacy branches + goals.jsonl vs events*.jsonl rebuild + 0 ExpRun.Classify scan
    static void Ev6()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "reportevents-ev6-" + Guid.NewGuid().ToString("N"));
        string dirLive = Path.Combine(tmp, "live");
        string dirRebuild = Path.Combine(tmp, "rebuild");
        string dirLegacyDirect = Path.Combine(tmp, "legacy-direct");
        string dirLegacyRebuild = Path.Combine(tmp, "legacy-rebuild");
        Directory.CreateDirectory(dirLive);
        Directory.CreateDirectory(dirRebuild);
        Directory.CreateDirectory(dirLegacyDirect);
        Directory.CreateDirectory(dirLegacyRebuild);

        try
        {
            long clk = 1800001000;
            var cond = new ExpCond { toolLv = 1, weaponLv = 1, armorLv = 0, hpMax = 100, area = "Dirt" };
            var rec = new ExpRecorder(dirLive, "w1", "claude") { Clock = () => clk += 10 };
            rec.Load();

            // All 6 legacy Classify branches via explicit value-based GoalEnd:
            // 1. completed -> cause ""
            var t1 = new object();
            rec.Play = 10;
            rec.GoalStart(t1, null, "gather:Wood", "gather", "Wood", 10, "llm:claude#1", cond);
            rec.Play = 20;
            rec.GoalEnd(t1, ExpRun.ProgramCompletedWhy, "completed", "", 10, cond, "base");

            // 2. blocked (place-bound + non-place-bound) -> explicit cls & why preserved
            var t2 = new object();
            rec.Play = 30;
            rec.GoalStart(t2, null, "store:Wood", "store", "Wood", 10, "llm:claude#2", cond);
            rec.Play = 40;
            rec.GoalEnd(t2, "넣을 상자 빈 칸 없음", "blocked", "no_place", 0, cond, "base");

            var t2b = new object();
            rec.Play = 45;
            rec.GoalStart(t2b, null, "farm:Wood", "farm", "Wood", 5, "llm:claude#2b", cond);
            rec.Play = 50;
            rec.GoalEnd(t2b, "밭 범위 막힘(된 칸 1/4)", "blocked", "ground_mismatch", 1, cond, "base");

            // 3. exhausted -> cause ""
            var t3 = new object();
            rec.Play = 60;
            rec.GoalStart(t3, null, "explore", "explore", "", 0, "llm:claude#3", cond);
            rec.Play = 70;
            rec.GoalEnd(t3, "nothing left to explore", "exhausted", "", 0, cond);

            // 4. cancelled: explicit EndBy.Host, EndBy.Hold, and EndBy.None -> Code fallback
            var t4a = new object();
            rec.Play = 80;
            rec.GoalStart(t4a, null, "gather:CopperOre", "gather", "CopperOre", 5, "host", cond);
            rec.Play = 85;
            rec.GoalEnd(t4a, "/ai stop", "cancelled", "", 0, cond, extra: new ExpEndExtra { by = EndBy.Host });

            var t4b = new object();
            rec.Play = 90;
            rec.GoalStart(t4b, null, "gather:CopperOre", "gather", "CopperOre", 5, "llm:claude#4", cond);
            rec.Play = 95;
            rec.GoalEnd(t4b, ExpRun.UpperHoldWhy + "잠시 대기", "cancelled", "", 0, cond, extra: new ExpEndExtra { by = EndBy.Hold });

            var t4c = new object();
            rec.Play = 100;
            rec.GoalStart(t4c, null, "gather:CopperOre", "gather", "CopperOre", 5, "llm:claude#5", cond);
            rec.Play = 105;
            rec.GoalEnd(t4c, "K3 곁 원료 캐기 끝: 위쪽 답", "cancelled", "", 0, cond, extra: new ExpEndExtra { by = EndBy.None });

            // 5. system
            var t5 = new object();
            rec.Play = 110;
            rec.GoalStart(t5, null, "gather:TinOre", "gather", "TinOre", 5, "llm:claude#6", cond);
            rec.Play = 115;
            rec.GoalEnd(t5, "cost cap", "system", "", 0, cond);

            // 6. unknown (empty outcome defaults to "unknown")
            var t6 = new object();
            rec.Play = 120;
            rec.GoalStart(t6, null, "gather:IronOre", "gather", "IronOre", 5, "llm:claude#7", cond);
            rec.Play = 125;
            rec.GoalEnd(t6, "unexpected end", "", "", 0, cond);

            var rows = rec.Book.Rows;
            Check(rows.Count == 9
                  && rows[0].outcome == "completed" && rows[0].cls == "" && rows[0].cause == ""
                  && rows[1].outcome == "blocked" && rows[1].cls == "no_place" && rows[1].cause == "넣을 상자 빈 칸 없음"
                  && rows[2].outcome == "blocked" && rows[2].cls == "ground_mismatch" && rows[2].cause == "밭 범위 막힘(된 칸 1/4)"
                  && rows[3].outcome == "exhausted" && rows[3].cls == "" && rows[3].cause == ""
                  && rows[4].outcome == "cancelled" && rows[4].by == EndBy.Host && rows[4].cause == "/ai stop"
                  && rows[5].outcome == "cancelled" && rows[5].by == EndBy.Hold && rows[5].cause == ExpRun.UpperHoldWhy + "잠시 대기"
                  && rows[6].outcome == "cancelled" && rows[6].by == EndBy.Code && rows[6].cause == "K3 곁 원료 캐기 끝: 위쪽 답"
                  && rows[7].outcome == "system" && rows[7].cls == "" && rows[7].cause == "cost cap"
                  && rows[8].outcome == "unknown" && rows[8].cls == "" && rows[8].cause == "unexpected end",
                "EV-6 ExpRecorder.GoalEnd preserves exact (outcome, cls, cause, by) across all 6 legacy Classify branches");

            // Copy only events*.jsonl into dirRebuild (no goals.jsonl) to verify direct goals.jsonl load vs events*.jsonl rebuild parity
            foreach (var f in Directory.GetFiles(dirLive, "events*.jsonl"))
                File.Copy(f, Path.Combine(dirRebuild, Path.GetFileName(f)));
            var directRec = new ExpRecorder(dirLive, "w1", "claude") { Clock = () => clk += 10 };
            directRec.Load();
            var rebuiltRec = new ExpRecorder(dirRebuild, "w1", "claude") { Clock = () => clk += 10 };
            rebuiltRec.Load();

            bool sameRuns = directRec.Book.Rows.Count == rebuiltRec.Book.Rows.Count;
            for (int i = 0; sameRuns && i < directRec.Book.Rows.Count; i++)
            {
                var a = directRec.Book.Rows[i];
                var b = rebuiltRec.Book.Rows[i];
                if (a.run != b.run || a.key != b.key || a.outcome != b.outcome || a.cls != b.cls || a.cause != b.cause || a.by != b.by || a.count != b.count || a.got != b.got)
                    sameRuns = false;
            }
            var bsDirect = ExpReport.BlockState(directRec.Book.ByKey["store:Wood"], cond, 150, null, null);
            var bsRebuilt = ExpReport.BlockState(rebuiltRec.Book.ByKey["store:Wood"], cond, 150, null, null);
            var bsFarmDirect = ExpReport.BlockState(directRec.Book.ByKey["farm:Wood"], cond, 150, null, null);
            var bsFarmRebuilt = ExpReport.BlockState(rebuiltRec.Book.ByKey["farm:Wood"], cond, 150, null, null);
            Check(sameRuns && bsDirect == bsRebuilt && bsFarmDirect == bsFarmRebuilt && bsDirect == ExpVerdict.Standing,
                "EV-6 direct goals.jsonl load and events*.jsonl rebuild produce identical rows (by/cls/cause/count) and BlockState");

            // Legacy goals.jsonl (without "by" field) direct load vs events.jsonl rebuild parity via LegacyCancelledBy
            string cj = cond.ToJson();
            string legacyGoal1 = "{\"run\":\"leg1\",\"key\":\"gather:Wood\",\"kind\":\"gather\",\"item\":\"Wood\",\"count\":5,\"source\":\"host\",\"t0\":1700000000,\"t1\":1700000010,\"play0\":10,\"play1\":20,\"secs\":10,\"outcome\":\"cancelled\",\"cls\":\"\",\"cause\":\"/ai stop\",\"got\":0,\"ev0\":1,\"ev1\":2,\"c0\":" + cj + ",\"c1\":" + cj + "}";
            string legacyGoal2 = "{\"run\":\"leg2\",\"key\":\"gather:Wood\",\"kind\":\"gather\",\"item\":\"Wood\",\"count\":5,\"source\":\"llm\",\"t0\":1700000020,\"t1\":1700000030,\"play0\":30,\"play1\":40,\"secs\":10,\"outcome\":\"cancelled\",\"cls\":\"\",\"cause\":" + ExpJson.S(ExpRun.UpperHoldWhy + "대기") + ",\"got\":0,\"ev0\":3,\"ev1\":4,\"c0\":" + cj + ",\"c1\":" + cj + "}";
            string legacyGoal3 = "{\"run\":\"leg3\",\"key\":\"store:Wood\",\"kind\":\"store\",\"item\":\"Wood\",\"count\":5,\"source\":\"llm\",\"t0\":1700000040,\"t1\":1700000050,\"play0\":50,\"play1\":60,\"secs\":10,\"outcome\":\"blocked\",\"cls\":\"no_place\",\"cause\":\"상자 자리 없음\",\"got\":0,\"ev0\":5,\"ev1\":6,\"c0\":" + cj + ",\"c1\":" + cj + "}";
            string legacyEvs =
                "{\"id\":2,\"t\":1700000010,\"play\":20,\"sess\":\"s0\",\"kind\":\"goal_end\",\"run\":\"leg1\",\"d\":" + legacyGoal1 + "}\n" +
                "{\"id\":4,\"t\":1700000030,\"play\":40,\"sess\":\"s0\",\"kind\":\"goal_end\",\"run\":\"leg2\",\"d\":" + legacyGoal2 + "}\n" +
                "{\"id\":6,\"t\":1700000050,\"play\":60,\"sess\":\"s0\",\"kind\":\"goal_end\",\"run\":\"leg3\",\"d\":" + legacyGoal3 + "}\n";
            File.WriteAllText(Path.Combine(dirLegacyDirect, "goals.jsonl"), legacyGoal1 + "\n" + legacyGoal2 + "\n" + legacyGoal3 + "\n");
            File.WriteAllText(Path.Combine(dirLegacyRebuild, "events.jsonl"), legacyEvs);

            var legDirect = new ExpRecorder(dirLegacyDirect, "w1", "claude") { Clock = () => 1800002000 };
            legDirect.Load();
            var legRebuilt = new ExpRecorder(dirLegacyRebuild, "w1", "claude") { Clock = () => 1800002000 };
            legRebuilt.Load();
            bool legSame = legDirect.Book.Rows.Count == 3 && legRebuilt.Book.Rows.Count == 3
                && legDirect.Book.Rows[0].by == EndBy.Host && legRebuilt.Book.Rows[0].by == EndBy.Host
                && legDirect.Book.Rows[1].by == EndBy.Hold && legRebuilt.Book.Rows[1].by == EndBy.Hold
                && legDirect.Book.Rows[2].cls == "no_place" && legRebuilt.Book.Rows[2].cls == "no_place"
                && legDirect.Book.Rows[2].cause == "상자 자리 없음" && legRebuilt.Book.Rows[2].cause == "상자 자리 없음"
                && ExpReport.BlockState(legDirect.Book.ByKey["store:Wood"], cond, 70, null, null)
                   == ExpReport.BlockState(legRebuilt.Book.ByKey["store:Wood"], cond, 70, null, null);
            for (int i = 0; legSame && i < legDirect.Book.Rows.Count; i++)
            {
                var a = legDirect.Book.Rows[i];
                var b = legRebuilt.Book.Rows[i];
                if (a.run != b.run || a.key != b.key || a.outcome != b.outcome || a.cls != b.cls || a.cause != b.cause || a.by != b.by || a.count != b.count || a.got != b.got)
                    legSame = false;
            }
            Check(legSame, "EV-6 legacy goals.jsonl direct load and events*.jsonl rebuild match on by/cls/cause/count/got/BlockState");

            // Direct source scan: 0 declarations and 0 calls to ExpRun.Classify across Scripts and Tools (G5)
            var callRx = new Regex(@"\bExpRun\." + @"Classify\s*\(", RegexOptions.CultureInvariant);
            var declRx = new Regex(@"static\s+\([^)]+\)\s+" + @"Classify\s*\(", RegexOptions.CultureInvariant);
            var hits = new List<string>();
            foreach (var rootDir in new[] { Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), Path.Combine(Repo.Root, "Tools") })
            {
                if (!Directory.Exists(rootDir)) continue;
                foreach (var file in Directory.GetFiles(rootDir, "*.cs", SearchOption.AllDirectories))
                {
                    if (file.IndexOf(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0
                        || file.IndexOf(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    string text = File.ReadAllText(file);
                    if (callRx.IsMatch(text) || declRx.IsMatch(text))
                        hits.Add(Path.GetRelativePath(Repo.Root, file));
                }
            }
            Check(hits.Count == 0, "EV-6 G5 direct source scan confirms 0 ExpRun.Classify declarations or calls" + (hits.Count > 0 ? " — found in: " + string.Join(", ", hits) : ""));
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
        }
    }

    // ---- EV-8: last_decision.report + H10 bridge_v3 / goal_tail_before GOLDEN + H6 ExpeditionLedger.Lost + S15 FirstRepairState.Lost
    static void Ev8(GoldenFixture golden)
    {
        long unix = golden.GoalUnix;
        var plan = new AIPlanQueue();
        plan.Set("llm:claude#12", new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("craft", "WoodChest", 1) });
        var orders = new AIHostOrders();
        orders.Add(new HostOrder { Id = 5, Text = "/ai goal gather Wood 10", At = 100f, Unix = unix - 60, State = "따름", Goal = new OrderGoal { Do = "gather", Item = "Wood", Count = 10 } }, null);
        var lastEnd = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.Finished, Step = "gather Wood 10", Source = "llm:claude#1", GoalDo = "gather",
            Detail = "요청 수량 확보 \"10/10\"", InPlan = true, PlanAt = 1, PlanOf = 2,
            DoneN = -1, GroundCut = -1, HeldCut = -1, At = 100f, Unix = unix, TimelineSeq = 1L,
        });
        var g = new GoalFacts
        {
            NowT = 100f, Unix = unix, Real = true, Do = "gather", Item = "Wood", Count = 10, CountIs = "", Mode = "", Slot = -1,
            LastEnd = lastEnd,
            Plan = plan, Orders = orders,
            Steps = AIReportGoal.StepsOf(plan),
            SideOrders = AIReportGoal.OrdersOf(orders, 100f),
            LastDecision = new DecisionFacts { Report = golden.LastDecisionReport, Decision = "set", Why = "나무 확보 후 상자 제작", Unix = golden.LastDecisionUnix },
        };

        string bridgeV6 = AIReportGoal.BridgeJson(g, Esc, AIReportFourZone.Render(new FourZoneInput { Goal = g, NowT = g.NowT, Unix = g.Unix, Esc = Esc }).Exposure);
        string expectedV6 =
            "{\"v\":6"
            + ",\"now\":{\"do\":\"gather\",\"item\":\"Wood\",\"count\":10,\"mode\":\"\",\"slot\":-1}"
            + ",\"last\":{\"do\":\"gather\",\"item\":\"\",\"mode\":\"\",\"where\":\"\",\"slot\":-1,\"outcome\":\"completed\",\"in_timeline\":true,\"answer_report\":0,\"move_blocked\":false,\"items\":[]}"
            + ",\"stopped\":null"
            + ",\"shown_fail_refs\":[]"
            + ",\"plan_now\":{\"do\":\"gather\",\"item\":\"Wood\"}"
            + ",\"recent_first\":null"
            + ",\"last_decision\":{\"report\":12,\"head\":\"set\",\"why\":\"나무 확보 후 상자 제작\"}"
            + ",\"plan\":[{\"do\":\"craft\",\"item\":\"WoodChest\",\"count\":1,\"count_is\":\"\",\"mode\":\"\",\"slot\":-1,\"at\":\"next\"}]"
            + ",\"latest_order_id\":5"
            + ",\"orders\":[{\"id\":5,\"state\":\"따름\",\"text\":\"/ai goal gather Wood 10\",\"is_cmd\":true,\"ago_s\":0,\"unix\":1794319940,\"goal\":{\"do\":\"gather\",\"item\":\"Wood\",\"count\":10}}]}";
        Check(bridgeV6 == expectedV6,
            "EV-8 BridgeJson v6 matches full-string golden exactly");

        // H6: ExpeditionLedger Sent / Lost / Accepted
        var ledger = new ExpeditionLedger();
        string opp = "CopperOre@10,20";
        ledger.Sent(10, new[] { opp });
        Check(!ledger.Reviewed(opp),
            "EV-8 H6 Sent(10) records pending report copy without marking Reviewed");
        ledger.Lost(10);
        ledger.Accepted(10);
        Check(!ledger.Reviewed(opp),
            "EV-8 H6 Lost(10) drops pending report copy so a subsequent Accepted(10) does not promote opportunities to Reviewed");
        ledger.Sent(11, new[] { opp });
        ledger.Accepted(11);
        Check(ledger.Reviewed(opp),
            "EV-8 H6 Accepted(11) promotes opportunities to Reviewed");

        // S15: FirstRepairState.Lost releases wait only when report matches
        var fr = new FirstRepairState();
        fr.Sync("w1");
        fr.Sent("claude", 10, 100f, carried: true);
        Check(fr.WaitingCount == 1 && fr.OtherWaiting("gpt", 110f, null),
            "EV-8 S15 FirstRepairState.Sent sets waiting lock");
        fr.Lost("claude", 9);
        Check(fr.WaitingCount == 1 && fr.OtherWaiting("gpt", 110f, null),
            "EV-8 S15 FirstRepairState.Lost ignores mismatched report id");
        fr.Lost("claude", 10);
        Check(fr.WaitingCount == 0 && !fr.OtherWaiting("gpt", 110f, null),
            "EV-8 S15 FirstRepairState.Lost releases wait when report id matches");
        var snapCarry = new FirstRepairSnapshot { Form = 'F' };
        var snapNote = new FirstRepairSnapshot { Form = 'N' };
        Check(snapCarry.Carry && !snapNote.Carry,
            "EV-8 S15 FirstRepairSnapshot.Carry is true for F/b/c and false for N/none");
    }

    // ---- EV-9: 29 structured event value goldens from production inputs, defensive snapshot copies, order pointer matrix, GoalRev preservation, and dead-code scan
    static void Ev9_Stage8b()
    {
        string R(EventRecord rec, int ld = 0) => AIReportEvents.RenderEvent(rec, 0, ld);

        // 1..3 Extra policy events
        var extras = new List<ExtraGoal>
        {
            new ExtraGoal { Item = "Wood", Count = 10, Filled = false },
            new ExtraGoal { Item = "Stone", Count = 5, Filled = true },
        };
        var extraChanged = EventRecord.PolicyExtraChanged(extras, answerReport: 4, unix: 100, goalRev: 2);
        var extraEmpty = EventRecord.PolicyExtraChanged(new List<ExtraGoal>(), answerReport: 4, unix: 101, goalRev: 2);
        // Mutate caller list after snapshot creation to verify defensive copy
        extras[0].Item = "MUTATED";
        extras[0].Count = 999;
        extras.Add(new ExtraGoal { Item = "IronOre", Count = 1, Filled = false });
        var extraDrops = new List<ExtraDrop> { new ExtraDrop("BadItem", ExtraDropKind.UnknownItem, 3) };
        var extraAllBad = EventRecord.PolicyExtraDropped(true, extraDrops, 4, 100, 2);
        extraDrops.Add(new ExtraDrop("Late", ExtraDropKind.BadCount, 0));
        Check(R(extraAllBad) == "보조 목표 변경 안 함(모든 항목 잘못됨): BadItem"
              && R(extraChanged) == "보조 목표: Wood 10, Stone 5(채움)"
              && R(extraEmpty) == "보조 목표: 없음"
              && R(EventRecord.PolicyExtraDropped(false, new List<ExtraDrop> { new ExtraDrop("Dup", ExtraDropKind.Duplicate, 2), new ExtraDrop(null, ExtraDropKind.NoItem, 1) }, 4, 102, 2)) == "보조 목표에서 뺀 항목: Dup(중복), ?",
            "EV-9 #1-#3 Extra policy events render identically and defensively copy ExtraItems");

        // 4..6 Avoid policy events
        var zones = new List<AvoidZone>
        {
            new AvoidZone { At = "tile:10,20", R = 6, Why = "강한 적" },
            new AvoidZone { At = "core", R = 4, Why = "" },
        };
        var avoidChanged = EventRecord.PolicyAvoidChanged(zones, answerReport: 5, unix: 103, goalRev: 2);
        var avoidEmpty = EventRecord.PolicyAvoidChanged(new List<AvoidZone>(), answerReport: 5, unix: 104, goalRev: 2);
        zones[0].At = "MUTATED";
        zones[0].Why = "MUTATED";
        zones.Clear();
        AIPlaces.Read("tile:a,b", out _, out PlaceError badTile);
        Check(R(EventRecord.PolicyAvoidDropped(true, new List<AvoidDrop> { new AvoidDrop("bad", AvoidDropKind.BadRadius, 0) }, 5, 103, 2)) == "피할 곳 변경 안 함(모든 항목 잘못됨): bad(r은 양의 정수)"
              && R(avoidChanged) == "피할 곳: tile:10,20 r6 (강한 적), core r4"
              && R(avoidEmpty) == "피할 곳: 없음"
              && R(EventRecord.PolicyAvoidDropped(false, new List<AvoidDrop> { new AvoidDrop("x", AvoidDropKind.Duplicate, 2), new AvoidDrop("tile:a,b", AvoidDropKind.Place, 2, badTile), new AvoidDrop(null, AvoidDropKind.NoAt, 0) }, 5, 105, 2))
                 == "피할 곳에서 뺀 항목: x(중복), tile:a,b('tile:a,b' — tile:x,y 꼴이 아님), ?(at 없음)",
            "EV-9 #4-#6 Avoid policy events render identically and defensively copy AvoidZones");

        // 7..10 Base policy events (all 6 area variants + gate + unchanged + changed)
        var longOrder = new HostOrder { Id = 3, Text = "@Gemini " + new string('가', 70) };
        var baseSet = new AIWorldBaseSet();
        var moved = AIWorldBaseRules.Apply(baseSet, "move_main", 1, 2, false, 1, "호스트", float.MaxValue);
        var sameAt = AIWorldBaseRules.Apply(baseSet, "move_main", 1, 2, false, 2, "호스트", float.MaxValue);
        var changedEv = EventRecord.PolicyBaseChanged(3, moved, 6, 109, 2);
        AIWorldBaseRules.Apply(baseSet, "add_outpost", 40, 2, false, 3, "호스트", float.MaxValue);   // a later change: the earlier event keeps its bases
        Check(R(EventRecord.PolicyBaseGateRefused(new BaseGate(BaseGateKind.NoBaseWord, 3, longOrder.Text), 6, orderId: 3, unix: 106, goalRev: 2))
                 == "기지 안 바꿈: 따르는 호스트 지시 #3 '@Gemini " + new string('가', 52) + "…'에 기지 말(기지·전초·거점·본진·범위·인식)이 없음 — 기지 행동은 기지를 정하라는 호스트 지시에만 적용해 바꾸지 않음"
              && R(EventRecord.PolicyBaseArea(PolicyEventKind.BaseAreaStop, 3, new BaseAreaReply(AIBaseAreaStop.Stop, BaseAreaReplyKind.Stopped, true, 2, 30), 6, 107, 2)) == "기지 범위 인식 멈춤(호스트 지시 #3)"
              && R(EventRecord.PolicyBaseArea(PolicyEventKind.BaseAreaStop, 3, new BaseAreaReply(AIBaseAreaStop.Stop, BaseAreaReplyKind.AlreadyStopped, false, 2, 30), 6, 107, 2)) == "기지 범위 인식 멈춤 안 바뀜: " + AIBaseAreaStop.StoppedLines(2, 30, true)[0]
              && R(EventRecord.PolicyBaseArea(PolicyEventKind.BaseAreaRedo, 3, new BaseAreaReply(AIBaseAreaStop.Redo, BaseAreaReplyKind.Judged, true, trig: JudgeTrig.Queued), 6, 107, 2)) == "기지 범위 다시 봄(호스트 지시 #3)"
              && R(EventRecord.PolicyBaseArea(PolicyEventKind.BaseAreaRedo, 3, new BaseAreaReply(AIBaseAreaStop.Redo, BaseAreaReplyKind.Judged, false, trig: JudgeTrig.Refused), 6, 107, 2)) == "기지 범위 다시 보기 안 함: 기지 범위: 판단을 받지 못함"
              && R(EventRecord.PolicyBaseArea(PolicyEventKind.BaseAreaStart, 3, new BaseAreaReply(AIBaseAreaStop.Start, BaseAreaReplyKind.Started, true), 6, 107, 2)) == "기지 범위 인식 다시 켬(호스트 지시 #3)"
              && R(EventRecord.PolicyBaseArea(PolicyEventKind.BaseAreaStart, 3, new BaseAreaReply(AIBaseAreaStop.Start, BaseAreaReplyKind.AlreadyOn, false), 6, 107, 2)) == "기지 범위 인식 켜기 안 바뀜: 기지 범위 인식은 이미 켜져 있어."
              && R(EventRecord.PolicyBaseArea(PolicyEventKind.BaseAreaStart, 3, new BaseAreaReply(AIBaseAreaStop.Start, BaseAreaReplyKind.NotRead, false), 6, 107, 2)) == "기지 범위 인식 켜기 안 바뀜: 기지 범위를 아직 읽지 못해 지금은 켤 수 없어(조금 뒤 다시)."
              && R(EventRecord.PolicyBaseUnchanged("move_main", new BaseAtFact(BaseAtKind.HostNow, 1, 2), 3, sameAt, 6, 108, 2)) == "기지 그대로(move_main, 호스트 자리 (1,2, 지시 때 자리 기록 없음)): 본 기지가 이미 (1,2)"
              && R(EventRecord.PolicyBaseUnchanged("move_main", new BaseAtFact(BaseAtKind.HostAtOrder, 1, 2, 3), 3, sameAt, 6, 108, 2)) == "기지 그대로(move_main, 호스트가 지시 #3를 말할 때 선 자리 (1,2)): 본 기지가 이미 (1,2)"
              && R(changedEv) == "기지 바꿈(호스트 지시 #3): 본 기지를 (1,2)로 옮김 — 본 기지 (1,2), 호스트가 정함 · 전초기지 없음",
            "EV-9 #7-#10 Base policy events (gate, 6 area variants, unchanged, changed) render identically");

        // 11 ExecutionObserved (General + GoalCondition, without goal prefix)
        Check(R(EventRecord.ExecObserved("목표 진척 후보 없음.", goalRev: 7, isGoalCondition: false, unix: 110)) == "실행 관측(목표 진척 후보 없음.)"
              && R(EventRecord.ExecObserved("가방 합계 (5/5)", goalRev: 7, isGoalCondition: true, unix: 111)) == "실행 관측(목표 조건 관측: 가방 합계 (5/5))",
            "EV-9 #11 ExecutionObserved renders without [현재 목표 ...] prefix for both General and GoalCondition");

        // 12 SessionHostStopped (defensive copy on OrderIds)
        var stopIds = new List<int> { 2, 5 };
        var stopRec = EventRecord.SessionHostStopped("/ai stop", stopIds, hadPlan: true, unix: 112, goalRev: 7);
        stopIds.Clear();
        Check(R(stopRec) == "호스트가 멈춤(/ai stop, 열린 지시 2개 닫음: #2 #5, 계획 버림)"
              && R(EventRecord.SessionHostStopped("/ai stop", new int[0], hadPlan: true, unix: 113, goalRev: 7)) == "호스트가 멈춤(/ai stop, 계획 버림)"
              && R(EventRecord.SessionHostStopped("/ai stop", new[] { 4 }, hadPlan: false, unix: 114, goalRev: 7)) == "호스트가 멈춤(/ai stop, 열린 지시 1개 닫음: #4)",
            "EV-9 #12 SessionHostStopped renders identically and defensively copies OrderIds");

        // 13..22 Plan & Order events: the steps and goals as values (plan step copies, goal values); a later change of the source
        // plan step or list does not change the event
        var smelt5 = new PlanStep("smelt", "CopperBar", 5);
        var droppedSteps = new List<StepRefFact> { StepRefFact.Of(smelt5), StepRefFact.Of(new PlanStep("home", null, 0)) };
        var droppedPlan = EventRecord.PlanDropped(AIPlanDropped.FromPlan, droppedSteps, 0, "2개 꺼냄", StepRefFact.None, "llm:a#9", 9, 120, 7);
        var woodGoal = SR.GoalRef(GoalKind.Gather, "Wood", 10, "나무");
        var droppedHost = EventRecord.PlanDropped(AIPlanDropped.FromHostGoal, new[] { StepRefFact.Of(new PlanStep("gather", "Wood", 10)) }, -1, null, woodGoal, "llm:a#9", 9, 121, 7);
        droppedSteps.Clear(); smelt5.Count = 9; smelt5.Item = "TinBar";
        var explore = SR.GoalRef(GoalKind.Explore);
        Check(R(EventRecord.OrderHostGoalSet(4, woodGoal, 115, 7)) == "호스트가 목표를 줌(나무(Wood) 10개 모으기)"
              && R(EventRecord.PlanPauseEnd(1, 3, SR.Ref("home"), false, "llm:a#8", 116, 7)) == "계획 1/3단계 뒤 기다림 끝: 다음 단계 'home' 시작"
              && R(EventRecord.PlanPauseEnd(1, 3, SR.Ref("home"), true, "llm:a#8", 117, 7)) == "계획 1/3단계 뒤 기다림 끝: 다음 단계 'home' 시작(답이 오지 않음)"
              && R(EventRecord.PlanStepStopPending(explore, "llm:a#8", 8, 118, 7)) == "위쪽 LLM의 단계 끝냄은 근접전이 끝나면 적용: 탐험"
              && R(EventRecord.PlanStepCountChanged(SR.GoalRef(GoalKind.Gather, "Wood", 20, "나무"), 10, 20, 4, "llm:a#8", 8, 119, 7)) == "위쪽 LLM이 단계 수량을 바꿈: 10 → 20 (나무(Wood) 20개 모으기, 확보 4)"
              && R(EventRecord.PlanStepStopped(explore, "llm:a#8", 8, 119, 7)) == "위쪽 LLM이 단계를 끝냄: 탐험"
              && R(droppedPlan) == "이 답으로 원래 계획에서 빠진 단계 2개: smelt CopperBar 5 (빠질 때 2개 꺼냄) → home"
              && R(droppedHost) == "호스트가 건 목표 '나무(Wood) 10개 모으기'가 이 답에 없음"
              && R(EventRecord.PlanCut(2, 9, 122, 7)) == "계획을 2단계까지만 받음(그 뒤 단계는 last_answer_rejected)"
              && R(EventRecord.PlanLimitRejected(PlanLimitRejection.AmbiguousOwner("CopperOre"), 9, 123, 7))
                   == "명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: 명시 max_count의 원부탁이 모호함. 따르는 원부탁의 max_order를 지정해야 하며, 원부탁 없이 임의 상한을 만들 수 없음"
              && R(EventRecord.PlanLimitRejected(PlanLimitRejection.UnknownItem("NoSuchOre"), 9, 123, 7))
                   == "명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: 명시 상한 품목을 확인하지 못함: NoSuchOre"
              && R(EventRecord.PlanLimitRejected(PlanLimitRejection.MaxChanged(7, 10, "CopperOre"), 9, 123, 7))
                   == "명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: 원부탁 #7의 사용자 상한 10을 계획으로 변경할 수 없음. 사용자의 명시 조건 변경을 먼저 반영해야 함"
              && R(EventRecord.PlanLimitRejected(null, 9, 123, 7))
                   == "명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: "
              && R(EventRecord.PlanAllDone(3, "llm:a#9", 124, 7)) == "계획 3단계를 모두 끝냄",
            "EV-9 #13-#17, #19-#22 Plan/Order events render identically and defensively copy StepRefs");

        // 18 OrderHoldRefused (3 running kinds x pointer/full + null order)
        var lo5 = new HostOrder { Id = 5, State = "미룸" };
        var hrGoal = EventRecord.OrderHoldRefused(lo5, 12, "지금 바쁨", HoldRunningKind.Goal, stepRef: SR.GoalRef(GoalKind.Gather, "CopperOre", 5, "구리"), unix: 125, goalRev: 7);
        var hrPlan = EventRecord.OrderHoldRefused(lo5, 12, "지금 바쁨", HoldRunningKind.Plan, planAt: 2, planOf: 4, unix: 126, goalRev: 7);
        var hrOther = EventRecord.OrderHoldRefused(null, 12, "지금 바쁨", HoldRunningKind.Other, unix: 127, goalRev: 7);
        Check(R(hrGoal, 12) == "호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold: 지금 바쁨). 하던 '구리(CopperOre) 5개 모으기'은(는) 그대로 계속함"
              && R(hrGoal, 13) == "호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold: 지금 바쁨). 하던 '구리(CopperOre) 5개 모으기'은(는) 그대로 계속함"
              && R(hrPlan, 12) == "호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold: 지금 바쁨). 하던 계획 2/4단계은(는) 그대로 계속함"
              && R(hrOther, 12) == "호스트 부탁 #을(를) 지금 하지 않음(, hold: 지금 바쁨). 하던 하던 일은(는) 그대로 계속함",
            "EV-9 #18 OrderHoldRefused renders all 3 running kinds and null-order edge cleanly");

        // 23 OrderState/Changed 4-path + wasSource capture
        const int K = 12;
        const string W = "장비 먼저 수리";
        var oa = new HostOrder { Id = 5, State = "따름", Source = "llm:a#1" };
        EventRecord ra = null;
        AIHostOrders.Change(oa, "미룸", OrderNoteValue.OfAnswer(K, W), W, (o, _, why, ws) => ra = EventRecord.FromOrderChanged(o, why, ws, 130, 7));
        var ob = new HostOrder { Id = 5, State = "따름", Source = "llm:a#2" };
        EventRecord rb = null;
        AIHostOrders.Change(ob, "미룸", OrderNoteValue.OfAnswer(K, W), "hold: " + W, (o, _, why, ws) => rb = EventRecord.FromOrderChanged(o, why, ws, 131, 7));
        var oc = new HostOrder { Id = 5, State = "따름", Source = "llm:a#3" };
        EventRecord rc = null;
        AIHostOrders.Change(oc, "미룸", OrderNoteValue.OfAnswer(K, W), "hold", (o, _, why, ws) => rc = EventRecord.FromOrderChanged(o, why, ws, 132, 7));
        var od = new HostOrder { Id = 5, State = "따름", Source = "llm:a#4" };
        EventRecord rd = null;
        AIHostOrders.Change(od, "취소", OrderNoteValue.Of("호스트 멈춤"), "호스트 멈춤", (o, _, why, ws) => rd = EventRecord.FromOrderChanged(o, why, ws, 133, 7));
        Check(ra.CauseId == "llm:a#1" && oa.Source == null && rb.CauseId == "llm:a#2" && rc.CauseId == "llm:a#3" && rd.CauseId == "llm:a#4"
              && R(ra, K) == $"호스트 지시 #5을 미룸({W})" && R(ra, K + 1) == $"호스트 지시 #5을 미룸({W})"
              && R(rb, K) == $"호스트 지시 #5을 미룸(hold: {W})" && R(rb, K + 1) == $"호스트 지시 #5을 미룸(hold: {W})"
              && !rc.Subject.Flag && rc.AnswerReport == K && R(rc, K) == "호스트 지시 #5을 미룸(hold)" && R(rc, K + 1) == "호스트 지시 #5을 미룸(hold)"
              && !rd.Subject.Flag && rd.AnswerReport == 0 && R(rd, K) == "호스트 지시 #5을 취소(호스트 멈춤)" && R(rd, K + 1) == "호스트 지시 #5을 취소(호스트 멈춤)",
            "EV-9 #23 OrderState/Changed passes all 4 pointer-eligibility paths x (same/different answer) 8 byte combinations and preserves pre-clear CauseId");

        var retry = EventRecord.SessionBuildFallback(3, "NullReferenceException", "", 139, 7);
        var retryWithFrame = EventRecord.SessionBuildFallback(3, "NullReferenceException", "AIBrain.Candidates.cs:1231", 140, 7);
        var retryQueue = new EventQueue();
        retryQueue.Add(retry.WithReplanContext("llm:a#9", true));
        retryQueue.Add(retryWithFrame.WithReplanContext("llm:a#9", true));
        var sentRetries = retryQueue.Take();
        var sentRetry = sentRetries[0];
        var sentRetryWithFrame = sentRetries[1];
        var sentPayload = sentRetry.Payload as BuildFallbackPayload;
        var sentFramePayload = sentRetryWithFrame.Payload as BuildFallbackPayload;
        const string retryText = "선택지 준비 3번 연속 실패(NullReferenceException). 잠시 뒤 다시 준비합니다.";
        const string retryFrameText = "선택지 준비 3번 연속 실패(NullReferenceException at AIBrain.Candidates.cs:1231). 잠시 뒤 다시 준비합니다.";
        Check(R(EventRecord.ReplanMoveScriptStall("이동 경로 없음", Array.Empty<string>(), "llm:a#9", 134, 7)) == "이동 경로 없음"
              && R(EventRecord.SessionJoinStarted(135, 7)) == AIJoinStart.Event
              && R(EventRecord.PolicyFarmPlanAsk(new FarmAskReply(FarmAskReplyKind.Asked, trig: JudgeTrig.Later, leftSec: 40), 9, 136, 7)) == "밭 계획 다시: 요청함 — 방금 판단해서 40초 뒤 정함"
              && R(EventRecord.PolicyFarmPlanAsk(new FarmAskReply(FarmAskReplyKind.Same, 3, new List<FarmSeedPlace> { new FarmSeedPlace("CarrockSeed", FarmSeedRole.Crop), new FarmSeedPlace("HeartBerrySeed", FarmSeedRole.Keep), new FarmSeedPlace("BombPepperSeed", FarmSeedRole.None) }), 9, 136, 7))
                 == "밭 계획 다시: 안 함 — 3분 전 다시 정한 계획이 이미 이 씨앗들을 보고 정했음: CarrockSeed는 계획 작물, HeartBerrySeed는 상자에 남길 씨앗, BombPepperSeed는 계획에 없음"
              && R(EventRecord.ExecInstantDone("dig:3,4", 2.5f, 138, 7)) == InstantDoneMemory.Fact("dig:3,4", 2.5f)
              && R(retry) == retryText && R(sentRetry) == retryText
              && R(retryWithFrame) == retryFrameText && R(sentRetryWithFrame) == retryFrameText
              && sentRetry.ObsText == "" && sentRetryWithFrame.ObsText == ""
              && sentPayload != null && sentPayload.ErrorType == "NullReferenceException" && sentPayload.ModFrame == ""
              && sentFramePayload != null && sentFramePayload.ErrorType == "NullReferenceException" && sentFramePayload.ModFrame == "AIBrain.Candidates.cs:1231"
              && sentRetry.Subject.Count == 3 && sentRetry.Subject.Flag && sentRetry.GoalRev == 7
              && sentRetry.CauseId == "llm:a#9" && sentRetry.Unix == 139,
            "EV-9 MoveScriptStall, JoinStart, FarmPlanAsk and InstantDone render correctly, build retries keep count, type/frame payload and cause through replan delivery");

        // GoalRev: Cleared carries goalRev and TakeCleared copies it without loss; consecutive same-source runs stay distinct
        var clr5 = AIStepResult.Cleared("cancelled", EndBy.Host, "/ai stop", "gather Wood 10", "llm:a#1", 10f, 200, new[] { 1 }, goalRev: 5);
        var orph = AIStepResult.Decide(new StepEndIn { Path = StepPath.Orphaned, Step = "gather Wood 10", Source = "llm:a#1", GoalDo = "gather", DoneN = -1, GroundCut = -1, HeldCut = -1, GoalRev = 0 });
        AIStepResult.TakeCleared(orph, clr5);
        var clr6 = AIStepResult.Cleared("replaced", EndBy.Replace, "새 목표", "gather Wood 10", "llm:a#1", 20f, 210, new[] { 1 }, goalRev: 6);
        Check(clr5.GoalRev == 5 && orph.GoalRev == 5 && clr6.GoalRev == 6 && EventRecord.FromStepResult(orph).GoalRev == 5 && EventRecord.FromStepResult(clr6).GoalRev == 6,
            "EV-9 Cleared and TakeCleared preserve GoalRev and keep consecutive same-source runs distinct");

        // Dead-code scan: removed symbols must not exist anywhere in Assets/AIPlayerSpike/Scripts
        string[] forbidden =
        {
            "LegacyFullText", "AIOrderEvents", "AIHostOrders.EventWhy", "EventWhy(",
            "CancelPendingSkillObservations", "MatchesSkillObservation", "CancelSkillObservations",
            "MatchesResultObservation", "DropResultObservation", "SkillName"
        };
        var found = new List<string>();
        foreach (var file in Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(Repo.Root, file).Replace('\\', '/');
            string clean = StripComments(File.ReadAllText(file));
            foreach (var sym in forbidden)
            {
                if (sym == "SkillName" && !rel.EndsWith("AIReportEvents.cs", StringComparison.Ordinal)) continue;
                if (sym == "EventWhy(" && !rel.EndsWith("AIHostOrders.cs", StringComparison.Ordinal)) continue;
                if (clean.Contains(sym)) found.Add(rel + ":" + sym);
            }
        }
        Check(found.Count == 0, "EV-9 removed symbols absent from Assets/AIPlayerSpike/Scripts" + (found.Count > 0 ? " — found: " + string.Join(", ", found) : ""));
    }

    // ---- T4: Real product capture & forwarding wiring guard (AIReportGather, AIPlanReport, AIPlanner.Delivery, AIPlanner.CraftK3)
    static void WiringGuard()
    {
        // 1. AIReportGather.cs (Run body)
        string gatherSrc = Src("AIReportGather.cs");
        string gatherClean = StripComments(gatherSrc);
        string runBody = ExtractMethodBody(gatherSrc, "Run");
        int iSnap = runBody.IndexOf("SnapshotGearSlotHistory()", StringComparison.Ordinal);
        int iMaint = runBody.IndexOf("F.MaintChanged = AIMaintenance.PeekOptionsSigChanged(server, player, F.GearItems, out F.MaintOptSigNext);", StringComparison.Ordinal);
        int iDrop = runBody.IndexOf("DroppedMark(F.ReportId)", StringComparison.Ordinal);
        Check(iSnap >= 0 && iMaint > iSnap && iDrop > iMaint && !gatherClean.Contains("CommitOptionsSig"),
            "T4 AIReportGather.Run calls PeekOptionsSigChanged between SnapshotGearSlotHistory and DroppedMark and never calls CommitOptionsSig");

        int iChestGen = runBody.IndexOf("F.SentChestHostGen = S._chestHostGen;", StringComparison.Ordinal);
        int iChestPrep = runBody.IndexOf("AIShare.ChestSortTeamPrep(server, S.ChestHostEvent);", StringComparison.Ordinal);
        Check(iChestGen >= 0 && iChestPrep > iChestGen,
            "T4 AIReportGather.Run captures SentChestHostGen strictly before AIShare.ChestSortTeamPrep");

        int iFarmTake = runBody.IndexOf("F.FarmFixNotes = AIBasePlan.FarmFixNotesTake(meId);", StringComparison.Ordinal);
        int iFarmTaken = runBody.IndexOf("F.FarmFixNotesTaken = F.FarmFixNotes != null && F.FarmFixNotes.Count > 0;", StringComparison.Ordinal);
        int iFarmText = runBody.IndexOf("F.FarmPlanText = AIBasePlan.FarmReportText();", StringComparison.Ordinal);
        Check(iFarmTake >= 0 && iFarmTaken > iFarmTake && iFarmText > iFarmTaken,
            "T4 AIReportGather.Run orders FarmFixNotesTake -> FarmFixNotesTaken -> FarmReportText strictly");

        int iDownGen = runBody.IndexOf("F.DownGoalGenSnapshot = S.DownGoalGen;", StringComparison.Ordinal);
        int iBuiltHeld = runBody.IndexOf("F.BuiltHeld = ", StringComparison.Ordinal);
        int iBuiltPaused = runBody.IndexOf("F.BuiltPaused = ", StringComparison.Ordinal);
        int iGoalGather = runBody.IndexOf("F.Goal = AIPlanner.GoalFactsGather(server, player, F);", StringComparison.Ordinal);
        Check(iDownGen >= 0 && iBuiltHeld >= 0 && iBuiltPaused >= 0
              && iGoalGather > iDownGen && iGoalGather > iBuiltHeld && iGoalGather > iBuiltPaused,
            "T4 AIReportGather.Run captures DownGoalGenSnapshot, BuiltHeld, and BuiltPaused strictly before GoalFactsGather");

        // 2. AIPlanReport.cs (BuildReport body)
        string buildBody = ExtractMethodBody(Src("AIPlanReport.cs"), "BuildReport");
        string[] buildFields =
        {
            "SentChestHostGen = f.SentChestHostGen",
            "DownGoalGenSnapshot = f.DownGoalGenSnapshot",
            "MaintOptSigNext = f.MaintOptSigNext",
            "FarmFixNotesTaken = f.FarmFixNotesTaken",
            "FirstRepairCarried = f.FirstRepair != null && f.FirstRepair.Carry",
            "BuiltHeld = f.BuiltHeld",
            "BuiltHeldSource = f.BuiltHeldSource",
            "BuiltHeldAt = f.BuiltHeldAt",
            "BuiltPaused = f.BuiltPaused",
            "BuiltPauseSource = f.BuiltPauseSource",
            "BuiltPauseIndex = f.BuiltPauseIndex",
            "BuiltPausedAt = f.BuiltPausedAt",
        };
        bool buildAll = !string.IsNullOrEmpty(buildBody) && buildFields.All(f => buildBody.Contains(f));
        Check(buildAll, "T4 AIPlanReport.BuildReport forwards all settlement and P2 hold/pause snapshot fields onto BuiltReport");

        // 3. AIPlanner.Delivery.cs (ReportImpl body)
        string reportImplBody = ExtractMethodBody(Src("AIPlanner.Delivery.cs"), "ReportImpl");
        string[] deliveryFields =
        {
            "ChestHostGenSnapshot = built.SentChestHostGen",
            "DownGoalGenSnapshot = built.DownGoalGenSnapshot",
            "MaintOptSigNext = built.MaintOptSigNext",
            "FarmFixNotesTaken = built.FarmFixNotesTaken",
            "FirstRepairCarried = built.FirstRepairCarried",
            "BuiltHeld = built.BuiltHeld",
            "BuiltHeldSource = built.BuiltHeldSource",
            "BuiltHeldAt = built.BuiltHeldAt",
            "BuiltPaused = built.BuiltPaused",
            "BuiltPauseSource = built.BuiltPauseSource",
            "BuiltPauseIndex = built.BuiltPauseIndex",
            "BuiltPausedAt = built.BuiltPausedAt",
        };
        bool deliveryAll = !string.IsNullOrEmpty(reportImplBody) && deliveryFields.All(f => reportImplBody.Contains(f));
        Check(deliveryAll, "T4 AIPlanner.Delivery.ReportImpl forwards all settlement and P2 hold/pause snapshot fields onto InFlightReport");

        // 4. AIPlanner.CraftK3.cs P3 wiring + K3SinceRule.Credit unit check (dispatched N vs discarded N -> M2)
        string k3SrcCode = Src("AIPlanner.CraftK3.cs");
        string k3Clean = StripComments(k3SrcCode);
        string k3FinishBody = ExtractMethodBody(k3SrcCode, "K3Finish");
        string k3SinceStepBody = ExtractMethodBody(k3SrcCode, "K3SinceStep");
        bool k3Wired = k3Clean.Contains("K3BuiltReportId => S.Delivery != null ? S.Delivery.ReportId : _reqReport;")
            && k3FinishBody.Contains("S.K3.Since = new K3Since")
            && k3FinishBody.Contains("Report = K3BuiltReportId")
            && k3SinceStepBody.Contains("s.Put(")
            && k3SinceStepBody.Contains("K3BuiltReportId");
        Check(k3Wired, "T4 P3 AIPlanner.CraftK3 uses K3BuiltReportId in S.K3.Since = new K3Since and s.Put(");

        const string k3Src = "llm:claude#5";
        var k3Steps = new List<PlanStep>
        {
            new PlanStep("gather", "CopperOre", 5),
            new PlanStep("smelt", "CopperBar", 2, "station:Furnace@1,1", mode: "put"),
            new PlanStep("craft", "CopperPickaxe", 1),
        };
        var k3Since = new K3Since { Source = k3Src, Key = "K3|unit", Raw = "CopperOre", Report = 5, BagAt = 0, Gathered = 5 };
        k3Since.Put("station:Furnace@1,1", "CopperBar", 2, 5);
        var creditDispatched = K3SinceRule.Credit(k3Since, k3Steps, report: 5, planSource: k3Src, bagNow: 5);
        k3Since.Report = 0;
        k3Since.Puts[0].LastSent = 0;
        var creditAfterDiscard = K3SinceRule.Credit(k3Since, k3Steps, report: 6, planSource: k3Src, bagNow: 5);
        Check(creditDispatched.Any && creditDispatched.Skip == 2 && !creditAfterDiscard.Any && creditAfterDiscard.Skip == 0 && creditAfterDiscard.Reduced == null,
            "T4 P3 K3SinceRule.Credit credits dispatched report N (Report==N>=N) and gives 0 double-credit after discarded N reset (Report==0 < M2)");
    }

    static void Ev10_BridgeV1AndPointerSplit()
    {
        Check(AIReportEvents.BridgeJson(null, null, Esc) == "{\"v\":0}",
            "EV-10 AIReportEvents.BridgeJson(null, null) emits {\"v\":0}");

        var ord = new HostOrder { Id = 5, Text = "@Claude 구리 캐 줘", State = "미룸", NoteReport = 10, NoteWhy = "W10" };
        var evChanged = EventRecord.FromOrderChanged(ord, "hold: W10", "llm:claude#9", unix: 1000, goalRev: 1);
        var evRefused = EventRecord.OrderHoldRefused(ord, answerReport: 10, why: "W10", HoldRunningKind.Plan, planAt: 2, planOf: 4, unix: 1001, goalRev: 1);
        var evDone = EventRecord.PlanAllDone(4, "llm:claude#9", unix: 1002, goalRev: 1);
        // Interleave null entries to verify null-skipping parity in BridgeJson v2 and ChatJson.
        var rawEvents = new List<EventRecord> { null, evChanged, null, evDone, evRefused, null };
        var efSame = new ReportEventsFacts(rawEvents, 0, lastDecisionReport: 10);

        var chat = new AIChatLog();
        chat.Add(10f, "host", "Luminous", new List<string> { "claude" }, false, "@Claude 시작", unix: 1000);
        chat.Add(11f, "host", "호스트", new List<string> { "claude" }, false, "@Claude 이름 미확인", unix: 1001);
        chat.Add(12f, "claude", "Claude", null, false, "내 말", unix: 1002);
        chat.Add(13f, "gpt", "ChatGPT", null, false, "동료 말", unix: 1003);
        var cf = chat.Capture(20f, "claude", seenSeq: 0, slim: false);
        var cfWithNull = new ReportChatFacts(new List<ChatLineSnapshot> { null, cf.Lines[0], cf.Lines[1], null, cf.Lines[2], cf.Lines[3] }, 0, cf.MaxSeq, cf.NowT);

        string bridgeV2 = AIReportEvents.BridgeJson(efSame, cfWithNull, Esc);
        using (var doc = JsonDocument.Parse(bridgeV2))
        {
            var root = doc.RootElement;
            var chatArr = root.GetProperty("chat");
            using (var chatDoc = JsonDocument.Parse(AIReportEvents.ChatJson(cfWithNull, id => id, Esc)))
            {
                bool chatLen = chatArr.GetArrayLength() == chatDoc.RootElement.GetArrayLength() && chatArr.GetArrayLength() == 4;
                bool chatFields = chatArr[0].GetProperty("id").GetInt32() == cf.Lines[0].Seq
                    && chatArr[0].GetProperty("from").GetString() == "Luminous" && chatArr[0].GetProperty("from_real").GetBoolean() && chatArr[0].GetProperty("host").GetBoolean() && !chatArr[0].GetProperty("is_me").GetBoolean() && chatArr[0].GetProperty("to_me").GetBoolean()
                    && chatArr[1].GetProperty("id").GetInt32() == cf.Lines[1].Seq
                    && chatArr[1].GetProperty("from").GetString() == "호스트" && !chatArr[1].GetProperty("from_real").GetBoolean() && chatArr[1].GetProperty("host").GetBoolean()
                    && chatArr[2].GetProperty("id").GetInt32() == cf.Lines[2].Seq
                    && chatArr[2].GetProperty("from").GetString() == "Claude" && chatArr[2].GetProperty("is_me").GetBoolean() && !chatArr[2].GetProperty("to_me").GetBoolean()
                    && chatArr[3].GetProperty("id").GetInt32() == cf.Lines[3].Seq
                    && chatArr[3].GetProperty("from").GetString() == "ChatGPT" && !chatArr[3].GetProperty("host").GetBoolean() && !chatArr[3].GetProperty("is_me").GetBoolean();
                Check(AIReportEvents.SideV == 2 && root.GetProperty("v").GetInt32() == 2 && !root.TryGetProperty("events", out _) && chatLen && chatFields,
                    "EV-10 BridgeJson v2 is chat-only (no events key), skips null lines, and carries id/from/from_real/host/is_me/to_me/text");
            }
        }

        string rpSrc = Src("AIPlanReport.cs");
        string delSrc = Src("AIPlanner.Delivery.cs");
        Check(rpSrc.Contains("public ReportEventsFacts EventsFacts;")
              && rpSrc.Contains("EventsFacts = f.EventsFacts")
              && delSrc.Contains("AIReportEvents.BridgeJson(built.EventsFacts, built.ChatFacts"),
            "EV-10 BuiltReport captures EventsFacts snapshot and AIPlanner.Delivery serializes built.EventsFacts/ChatFacts");
    }

    static void Ev11_Stage8cC1()
    {
        string Render(EventRecord ev) => AIReportEvents.RenderEvent(ev, 0, 0);

        // 1. StorageEvent (34 SubKinds) golden byte-exact checks from 15724823a + approved prefix removals
        Check(Render(EventRecord.StorageBaseWidenNoChest("DirtWall", 10))
              == "캔 블록 DirtWall 10개를 넣을 상자가 없어 가방에 둠",
            "8c-C1 Storage #2 BaseWidenStoreNoChest golden (basewiden_store: removed)");
        Check(Render(EventRecord.StorageDepositWaitFailed("길 없음"))
              == "대기 중 맡기기 못 함 — 길 없음(가방의 남의 몫은 그대로, 다음 기회에 맡김)",
            "8c-C1 Storage #6 DepositWaitFailed golden (share_deposit: removed)");

        var emptyCoords = new List<(int X, int Y)> { (-12, -5), (3, 4), (5, 6) };
        var skipEmpty = new ChestSkipNote(ChestPlaceEventKind.Skipped, ChestPlaceWho.Llm, isCraft: false, item: "InventoryChest",
            skipKind: ChestSkipKind.HasEmpty, emptyTotal: 5, emptyCoords: emptyCoords, emptyMore: true, placingCount: 1);
        var skipHostRep = new ChestSkipNote(ChestPlaceEventKind.Skipped, ChestPlaceWho.Host, isCraft: true, item: "InventoryChest",
            skipKind: ChestSkipKind.HasEmpty, emptyTotal: 2, emptyCoords: new[] { (0, 1) }).WithRepeat(4);
        var skipTestUnknown = new ChestSkipNote(ChestPlaceEventKind.Skipped, ChestPlaceWho.Test, isCraft: false, item: "InventoryChest",
            skipKind: ChestSkipKind.Unknown, unknownCount: 3);
        var skipNoWant = new ChestSkipNote(ChestPlaceEventKind.Skipped, ChestPlaceWho.Llm, isCraft: false, item: "InventoryChest",
            skipKind: ChestSkipKind.NoWant);
        var skipHasRoom = new ChestSkipNote(ChestPlaceEventKind.Skipped, ChestPlaceWho.Llm, isCraft: false, item: "InventoryChest",
            skipKind: ChestSkipKind.HasRoom, roomRole: ChestRoleFact.Group(ChestGroup.Mineral), roomX: 2, roomY: 3, roomFree: 4, roomItem: "CopperOre");
        var allowUnused0 = new ChestSkipNote(ChestPlaceEventKind.Allowed, ChestPlaceWho.Llm, isCraft: false, item: "InventoryChest",
            count: 1, allowKind: ChestAllowKind.UnusedWait, group: AIUnusedMove.PlacedMark, unusedWaiting: 3, roledEmpty: 0);
        var allowUnusedRoled = new ChestSkipNote(ChestPlaceEventKind.Allowed, ChestPlaceWho.Host, isCraft: true, item: "InventoryChest",
            count: 1, allowKind: ChestAllowKind.UnusedWait, group: AIUnusedMove.PlacedMark, unusedWaiting: 2, roledEmpty: 1);
        var allowGroup = new ChestSkipNote(ChestPlaceEventKind.Allowed, ChestPlaceWho.Host, isCraft: true, item: "InventoryChest",
            count: 1, allowKind: ChestAllowKind.GroupFull, group: ChestGroup.Mineral);
        var allowAll = new ChestSkipNote(ChestPlaceEventKind.Allowed, ChestPlaceWho.Llm, isCraft: false, item: "InventoryChest",
            count: 1, allowKind: ChestAllowKind.AllFull, fullItem: "Wood");
        var placingLostHost = new ChestSkipNote(ChestPlaceEventKind.PlacingLost, ChestPlaceWho.Host, item: "InventoryChest");

        Check(Render(EventRecord.StorageChestPlace(skipEmpty, "llm:a#1"))
              == "place InventoryChest 건너뜀 — 기지에 빈 상자 5개(-12,-5·3,4·5,6·…, 다른 멤버가 놓는 중 1). 정리는 물건 옮기기라 상자를 더 놓지 않음. 가방의 InventoryChest는 그대로 둠"
              && Render(EventRecord.StorageChestPlace(skipHostRep, "host"))
              == "호스트 요청 — craft InventoryChest 건너뜀(이 기지에서 30분 안 4번째) — 기지에 빈 상자 2개(0,1). 정리는 물건 옮기기라 상자를 더 놓지 않음. 재료를 쓰지 않음. 뒤의 place InventoryChest도 건너뜀"
              && Render(EventRecord.StorageChestPlace(skipTestUnknown))
              == "시험 명령 — place InventoryChest 건너뜀 — 못 본 상자 3개 — 먼저 열어 봄. 가방의 InventoryChest는 그대로 둠"
              && Render(EventRecord.StorageChestPlace(skipNoWant))
              == "place InventoryChest 건너뜀 — 넣을 것 없음. 가방의 InventoryChest는 그대로 둠"
              && Render(EventRecord.StorageChestPlace(skipHasRoom))
              == "place InventoryChest 건너뜀 — [광물] 상자 2,3에 빈 칸 4(CopperOre). 그쪽에 넣음. 가방의 InventoryChest는 그대로 둠"
              && Render(EventRecord.StorageChestPlace(allowUnused0))
              == "InventoryChest 1개 놓음 — 빈 상자 없고 [안 씀] 상자에 자리 없음(안 쓰는 장비 3개 기다림). 새 상자는 [안 씀]"
              && Render(EventRecord.StorageChestPlace(allowUnusedRoled))
              == "호스트 요청 — InventoryChest 1개 만듦 — 빈 여분 없고(용도 있는 빈 상자 1개는 [안 씀]이 받지 않음) [안 씀] 상자에 자리 없음(안 쓰는 장비 2개 기다림). 새 상자는 [안 씀]"
              && Render(EventRecord.StorageChestPlace(allowGroup, "host"))
              == "호스트 요청 — InventoryChest 1개 만듦 — 빈 상자 없고 [광물]·여분·[블록] 상자가 모두 가득. 새 상자는 [광물]"
              && Render(EventRecord.StorageChestPlace(allowAll))
              == "InventoryChest 1개 놓음 — 빈 상자 없고 기지 상자가 모두 가득(Wood)"
              && Render(EventRecord.StorageChestPlace(placingLostHost, "host"))
              == "호스트 요청 — place InventoryChest 건너뜀 — 다른 멤버가 이 기지에 상자를 놓는 중. 가방의 InventoryChest는 그대로 둠",
            "8c-C1 Storage #10~15/#19~20 ChestPlace all Who x Skip/Allow/PlacingLost branches match golden without share_place:/share_craft:");

        var idleStations = new List<(string Kind, int X, int Y)> { ("Furnace", 2, 3) };
        var evStationRed = EventRecord.StorageStationPlaceReduced("Furnace", 2, 1, 14, idleStations, "llm:a#14");
        Check(evStationRed.AnswerReport == 14
              && Render(evStationRed) == "place Furnace 2개 중 1개 줄임 — 정한 보고 #14 뒤 Furnace@2,3이(가) 생겨 비어 있음; 1개만 놓음",
            "8c-C1 Storage #16 StationPlaceReduced golden (share_place: removed, AnswerReport=14)");

        var evStashRef = EventRecord.StorageStashPlanRefused(7);
        Check(evStashRef.AnswerReport == 7 && Render(evStashRef) == "stash: 계획이 거절되어 지정도 받지 않음",
            "8c-C1 Storage #17 StashPlanRefused golden (stash: kept)");

        var stashTaken = new List<(string, int)> { ("Wood", 0), ("Torch", AIBagStash.AllStay), ("CopperOre", 5) };
        var stashRef = new List<StashRefusal> { new StashRefusal("CopperPickaxe", StashRefuseKind.Gear) };
        var evStashApp = EventRecord.StorageStashApplied(8, stashTaken, stashRef);
        Check(evStashApp.AnswerReport == 8
              && Render(evStashApp) == "stash: Wood 전부·Torch 넣지 않음(계획이 끝나도 60분)·CopperOre 5개 남김 받음 / CopperPickaxe 거절(장비는 gear로)",
            "8c-C1 Storage #18 StashApplied golden (order, keep=0/-1/+n, refused)");

        var owedSingle = new OwedStoreHeldFact(OwedStoreHeldKind.SingleNoChest, "CopperBar", 4, 2, tried: OwedTriedChests.Of("CopperBar", 1_000, null, 0));
        var owedFull = new OwedStoreHeldFact(OwedStoreHeldKind.SingleTableFull, "CopperBar", 4, 0, tableAge: new ChestTableAge(true, 50_000, 230_000),
            fullAt: new StoreFullChests(new[] { (1, 2, ChestRoleFact.Group(ChestGroup.Mineral)) }, 1));
        var owedRoute = new OwedStoreHeldFact(OwedStoreHeldKind.SingleRouteFail, "CopperBar", 3, 1);
        var owedList = new OwedStoreHeldFact(OwedStoreHeldKind.ListNoChest, list: new[] { ("CopperBar", 4, 1), ("TinBar", 2, 0) });
        Check(Render(EventRecord.StorageOwedStoreHeld(owedSingle, "llm:a#1"))
              == "store: 아직 안 넣음 — 넣을 수 있는 기지 상자(길과 자리가 있는 것)가 없어 들고 있음 — 빈 칸 있다고 본 기지 상자 없음, 닿으면 넣음: CopperBar 4(가방의 남의 몫), 내 몫 2은 가방에 둠 — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨"
              && Render(EventRecord.StorageOwedStoreHeld(owedFull, "llm:a#1"))
              == "store: 아직 안 넣음 — 기지 상자 모두 빈 칸 없다고 봄(상자 표는 미룸 3분 전 읽음): (1,2)[광물] — 빈 칸이 생기거나 상자를 더 놓으면 넣을 수 있음, 들고 있음, 닿으면 넣음: CopperBar 4(가방의 남의 몫) — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨"
              && Render(EventRecord.StorageOwedStoreHeld(owedRoute, "llm:a#1"))
              == "store: 아직 안 넣음 — 넣으러 간 기지 상자에 넣지 못했고 지금 그 기지에 다른 상자가 없어 들고 있음 — 길이 열리거나 빈 칸이 생기면 넣을 수 있음, 닿으면 넣음: CopperBar 3(가방의 남의 몫), 내 몫 1은 가방에 둠 — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨"
              && Render(EventRecord.StorageOwedStoreHeld(owedList, "llm:a#1"))
              == "store: 아직 안 넣음 — 넣을 수 있는 기지 상자(길과 자리가 있는 것)가 없어 들고 있음, 닿으면 넣음: CopperBar 4(가방의 남의 몫), 내 몫 1은 가방에 둠; TinBar 2(가방의 남의 몫) — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨"
              && Render(EventRecord.StorageOwedStoreHeld(OwedStoreHeldFact.Error, "llm:a#1"))
              == "store: 아직 안 넣음 — 남의 몫이 든 보관을 판단하다 오류가 나서 들고 있음, 기지 상자에 닿으면 넣음 — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨",
            "8c-C1 Storage #34 OwedStoreHeld all 5 branches match 15724823a full golden literals");

        var splitHeld = new List<(string, int, int)> { ("CopperBar", 4, 2), ("Wood", 3, 0) };
        Check(Render(EventRecord.StorageOwedStoreSplitHeld(splitHeld, "llm:a#2"))
              == "store: 아직 안 넣음 — 넣을 수 있는 기지 상자(길과 자리가 있는 것)가 없어 들고 있음, 닿으면 넣음: CopperBar 4(가방의 남의 몫), 내 몫 2은 가방에 둠; Wood 3(가방의 남의 몫) — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨",
            "8c-C1 Storage #35 OwedStoreSplitHeld golden");

        var batchParts0 = new List<OwedPartSnap> { new OwedPartSnap("Claude", 3, true, false), new OwedPartSnap("Grok", 2, false, false), new OwedPartSnap("", 1, false, true) };
        var batchParts1 = new List<OwedPartSnap> { new OwedPartSnap("Gemini", 2, false, false) };
        var batches = new List<OwedBatchSnap>
        {
            new OwedBatchSnap("CopperBar", 6, batchParts0),
            new OwedBatchSnap("TinBar", 2, batchParts1)
        };
        Check(Render(EventRecord.StorageDepositOwedPending(batches, atBase: true, causeId: "llm:a#3"))
              == "이번 단계에서 꺼낸 것 중 내 몫이 아닌 것 CopperBar 6(Claude 3(옮김)·Grok 2·남는 것 1), TinBar 2(Gemini 2) — 기지 공용 상자에 맡김(코드 단계)"
              && Render(EventRecord.StorageDepositOwedPending(batches, atBase: false, causeId: "llm:a#3"))
              == "이번 단계에서 꺼낸 것 중 내 몫이 아닌 것 CopperBar 6(Claude 3(옮김)·Grok 2·남는 것 1), TinBar 2(Gemini 2) — 가방에 두었다가 기지에 돌아가면 공용 상자에 맡김",
            "8c-C1 Storage #36 DepositOwedPending golden (multi-batch, moved, surplus, atBase true/false, share_deposit: removed)");

        var refillTakes = new List<BlockRefillTakeEntry>
        {
            new BlockRefillTakeEntry("WallDirtBlock", 50, 100, 1, 2),
            new BlockRefillTakeEntry("WallStoneBlock", 150, 50, 3, 4)
        };
        Check(Render(EventRecord.StorageBlockRefillNone(40))
              == "메우기 블록 가방 40개, 기지 상자에 꺼낼 메우기 블록 없음(일부러 캐러 가지 않음)"
              && Render(EventRecord.StorageBlockRefillTaken(refillTakes))
              == "메우기 블록 50→150 채움(WallDirtBlock 100개, 상자 1,2); 메우기 블록 150→200 채움(WallStoneBlock 50개, 상자 3,4)",
            "8c-C1 Storage #37/#38 BlockRefillNone & BlockRefillTaken golden (blockkeep: removed)");

        var expList = new List<ExpandResult>
        {
            new ExpandResult
            {
                Named = "chest:1,1", NamedKey = "chest:InventoryChest@1,1", NamedRole = ChestRoleFact.Group(ChestGroup.Block),
                Steps = new List<RouteStep>
                {
                    new RouteStep { Item = "CopperOre", Count = 4, Keep = 5, Chest = "chest:InventoryChest@2,2", X = 2, Y = 2, Rank = 3, Group = ChestGroup.Mineral, Role = ChestRoleFact.Group(ChestGroup.Mineral) }
                },
                Left = new Dictionary<string, int> { ["Wood"] = 10 },
                Over = new List<string> { "Stone" }
            }
        };
        var routeSnap = AIChestSort.StoreRouteSnap.From(expList);
        var expShort = new List<ExpandResult>
        {
            new ExpandResult
            {
                Named = "chest:1,1", NamedKey = "chest:InventoryChest@1,1", NamedRole = ChestRoleFact.Group(ChestGroup.Block),
                Steps = new List<RouteStep>
                {
                    new RouteStep { Item = "CopperOre", Count = 4, Keep = 5, Chest = "chest:InventoryChest@2,2", X = 2, Y = 2, Rank = 3, Group = ChestGroup.Mineral, Role = ChestRoleFact.Group(ChestGroup.Mineral) }
                },
            }
        };
        var routeSnapShort = AIChestSort.StoreRouteSnap.From(expShort);
        Check(Render(EventRecord.StorageStoreRouted(false, routeSnap, "llm:a#4"))
              == "store: 지목 chest:1,1([블록]) 대신 용도 상자에 넣음 — 1종; 넣을 곳 없어 가방에 둠 Wood 10; 외 1종은 이번에 넣지 않음"
              && Render(EventRecord.StorageStoreRouted(true, routeSnap, "host"))
              == "store: 호스트 요청 — 지목 chest:1,1([블록]) 대신 용도 상자에 넣음 — 1종; 넣을 곳 없어 가방에 둠 Wood 10; 외 1종은 이번에 넣지 않음"
              && Render(EventRecord.StorageStoreRouted(false, routeSnapShort, "llm:a#4"))
              == "store: 지목 chest:1,1([블록]) 대신 용도 상자에 넣음 — CopperOre 4(keep 5)→[광물] 2,2(넘침)",
            "8c-C1 Storage #47/#71 StoreRouted matches 15724823a full golden literals (collapsed + expanded)");

        var deferItems = new List<(string, int)> { ("CopperOre", 12), ("Wood", 30) };
        Check(Render(EventRecord.StorageStoreDeferDone(deferItems, "llm:a#5")) == "store: " + AIChestSortDefer.DoneText(deferItems),
            "8c-C1 Storage #48 StoreDeferDone matches AIChestSortDefer.DoneText single source");

        Check(Render(EventRecord.StorageGearMarkCleared(new GearMarkClearedNote(GearClearReason.Gone, "CopperSword", true, 3)))
              == "gear: CopperSword 가방 칸 3 표시 지움 — 그 칸에도 다른 칸에도 없음(다음 보고에서 다시 물음)"
              && Render(EventRecord.StorageGearMarkCleared(new GearMarkClearedNote(GearClearReason.OtherPiece, "CopperSword", false, 7)))
              == "gear: CopperSword 상자 칸 7 표시 지움 — 다른 조각"
              && Render(EventRecord.StorageGearMarkCleared(new GearMarkClearedNote(GearClearReason.UsedSinceMark, "CopperPick", true, 1)))
              == "gear: CopperPick 가방 칸 1 표시 뒤 씀 — 옮기지 않음"
              && Render(EventRecord.StorageGearMarkCleared(new GearMarkClearedNote(GearClearReason.Guarded, "CopperPick", true, 0)))
              == "gear: CopperPick 가방 칸 0 표시 지움 — 손·고른 손·하나뿐인 도구·정리 운반이라 옮기지 않음",
            "8c-C1 Storage #49/#54/#57 GearMarkCleared all 4 reasons golden");

        var gearTaken = new List<(string, Judge, string)>
        {
            ("u1", Judge.Unused, "unused"),
            ("u2", Judge.Share, "share"),
            ("u3", Judge.Use, "keep"),
            ("u4", Judge.Use, "share")
        };
        var gearRef = new List<GearRefusal> { new GearRefusal("u9", GearRefuseKind.NotThisReport) };
        var evGearAns = EventRecord.StorageGearAnswerApplied(12, gearTaken, gearRef);
        Check(evGearAns.AnswerReport == 12
              && Render(evGearAns) == "gear: u1 안 씀·u2 나눔 받음(옮김 기다림), u3 씀, u4 나눔 = 그대로 둠 / u9 거절(이 보고 번호 아님)",
            "8c-C1 Storage #50 GearAnswerApplied golden (unused/share/keep/share=as-is/refused)");

        Check(Render(EventRecord.StorageUnusedChestGone("CopperHelm", 4))
              == "unused: CopperHelm 상자 칸 4 표시 지움 — 그 칸에도 같은 상자 다른 칸에도 없음"
              && Render(EventRecord.StorageUnusedCarryChanged("CopperHelm"))
              == "unused: CopperHelm 운반 중 바뀜 — 넣지 못함(표시 지움, 정리 운반 끝)"
              && Render(EventRecord.StorageUnusedCarryStored("CopperHelm", "1,2", "chest:1,2", true))
              == "unused: CopperHelm → [안 씀] 1,2 옮김(상자 장비 판단대로)"
              && Render(EventRecord.StorageUnusedCarryStored("CopperHelm", "chest:raw", "chest:1,2", false))
              == "unused: CopperHelm → chest:raw 넣음([안 씀] chest:1,2 아님 — 그 상자에 자리가 없었음)"
              && Render(EventRecord.StorageGearMoveDeferred(new GearMoveDeferredNote(GearDeferKind.PlanUse, "CopperPick", 2, GearPlanUse.Step("give", "CopperPick"))))
              == "gear: CopperPick 가방 칸 2 옮김 미룸 — 남은 단계 give CopperPick(그 계획이 끝난 뒤 옮김)"
              && Render(EventRecord.StorageGearMoveDeferred(new GearMoveDeferredNote(GearDeferKind.ShareNoRoom, "CopperSword", 5)))
              == "gear: CopperSword 가방 칸 5 나눔 — 장비 상자 자리 없음, 가방에 둠"
              && Render(EventRecord.StorageUnusedNoRoom(2))
              == "unused: 안 쓰는 장비 상자에 자리 없음(빈 상자 없음) — 2개 옮기지 못함, 상자 1개 놓기 허용"
              && Render(EventRecord.StorageGearStepSkipped("CopperSword", 3, AIUnusedMove.StepWhy.UnusedFull, true))
              == "gear: CopperSword 가방 칸 3 넣지 않음 — [안 씀] 상자에 자리 없음(표시 남김, 다음 정리 때 다시)"
              && Render(EventRecord.StorageGearStepSkipped("CopperSword", 3, AIUnusedMove.StepWhy.Gone, true))
              == "gear: CopperSword 가방 칸 3 넣지 않음 — 그 칸에 그 조각이 없음"
              && Render(EventRecord.StorageGearStepSkipped("CopperSword", 3, AIUnusedMove.StepWhy.Gone, false))
              == "gear: CopperSword 가방 칸 3 넣지 않음 — 그 칸에 그 조각이 없음(표시 남김, 다음 정리 때 다시)"
              && Render(EventRecord.StorageGearMoved("CopperSword", 2, "4,5", false))
              == "gear: CopperSword 가방 칸 2 → [안 씀] 4,5 넣음"
              && Render(EventRecord.StorageGearMoved("CopperSword", 2, "chest:raw", true))
              == "gear: CopperSword 가방 칸 2 나눔 → 장비 상자 chest:raw 넣음(씀(나눔))",
            "8c-C1 Storage #51~60/#74 Unused & Gear move events golden (including raw key fallback and StepWhy enum)");

        var noRoomExp = new ExpandResult
        {
            Status = ExpandStatus.NoRoom,
            Left = new Dictionary<string, int> { ["CopperOre"] = 12, ["TinOre"] = 5 },
            FullAt = new List<(int x, int y, ChestRoleFact role)> { (2, -12, ChestRoleFact.Group(ChestGroup.Mineral)), (5, -12, ChestRoleFact.Spare) },
            FullAtAll = 4
        };
        var noRoomSnap = StoreNoRoomSnap.From(noRoomExp, _ => ChestGroup.Mineral, true, new ChestTableAge(true, 50_000, 230_000));
        Check(Render(EventRecord.StorageTidyMoved("Wood", 20, ChestRoleFact.Group(ChestGroup.Block), "1,2")) == "tidy: Wood 20 → [블록] 1,2"
              && Render(EventRecord.StorageTidyMoved("Wood", 20, ChestRoleFact.None, "chest:raw")) == "tidy: Wood 20 → chest:raw"
              && Render(EventRecord.StorageTidyFailed("Wood", TidyFailKind.SkillFailed, "가득")) == "tidy: Wood 넣기 못 함 — 가득(이번 대기에서는 다시 넣지 않음)"
              && Render(EventRecord.StorageTidyFailed("Wood", TidyFailKind.NoChestRoute)) == "tidy: Wood 넣기 못 함 — 넣을 상자 줄을 만들지 못함(길·자리)(이번 대기에서는 다시 넣지 않음)"
              && Render(EventRecord.StorageTidySpecialMissing("CaveGuardianKey")) == "tidy: 상자에 넣었던 CaveGuardianKey이(가) 본 기지 상자에서 안 보임 — 넣은 귀한 물건 목록에서 뺌"
              && Render(EventRecord.StorageStashPlanKept("Furnace", 1)) == "stash: Furnace 1 남김 — 남은 단계가 씀"
              && Render(EventRecord.StorageDeferLetGo("Wood")) == "넣을 용도 상자에 자리가 없거나 길이 없어 Wood을 그냥 들고 있음"
              && Render(EventRecord.StorageDepositNoChest(true, "Wood", 10, new ShareBaseWord(true, new ShareBase("base", true, 0, 0)))) == "내가 기지에 넣기로 미룬 Wood 10개를 넣을 공용 상자가 없음(내 기억에 있고 길을 알며 자리가 있는 본 기지 상자 없음) — 가방에 둠"
              && Render(EventRecord.StorageDepositNoChest(false, "CopperBar", 4, new ShareBaseWord(false, new ShareBase("base", true, 0, 0)))) == "가방의 남의 몫·남는 것 CopperBar 4개를 넣을 공용 상자가 없음(내 기억에 있고 길을 알며 자리가 있는 기지 상자 없음) — 가방에 둠"
              && Render(EventRecord.StorageDepositOverflow(ChestGroup.Mineral, "CopperBar", -4, 1, ChestRoleFact.Group(ChestGroup.Block))) == "[광물] 상자 가득 — CopperBar는 chest:-4,1([블록] 상자)에 넣음"
              && Render(EventRecord.StorageStoreNoRoom(noRoomSnap, "host"))
              == "store: 호스트 요청 — CopperOre 12 외 1종 넣을 상자 없음 — [광물]·여분·[블록]·나머지 기지 상자 모두 가득(표는 막힘 3분 전 읽음): (2,-12)[광물] · (5,-12)여분 · 외 2곳. 이 가운데 하나에 빈 칸이 생기거나 상자를 더 놓으면 넣을 수 있음 — 가방에 둠"
              && Render(EventRecord.StorageTidyNoChest("Wood", 15, new ShareBaseWord(true, new ShareBase("base", true, 0, 0)))) == "tidy: 정리할 공용 상자 없음 — Wood 15개는 가방에 둠(내 기억에 있고 길을 아는 본 기지 상자 없음)"
              && Render(EventRecord.StorageUnusedChestAssigned(3, -4, ChestRoleFact.UnusedAt(1))) == "unused: 빈 상자 3,-4을(를) [안 씀] 상자로 정함(안 쓰는 장비 모음, 누구나 꺼내 씀)",
            "8c-C1 Storage #61~65/#67/#69~73 Tidy/Deposit/StoreNoRoom/UnusedChestAssigned golden");

        // 2. BaseWorldEvent (4 SubKinds), CombatEvent (3 SubKinds), ShareClaimEvent (1 SubKind) golden checks
        var farmHeart = FarmPlanLine.Of(TestFarmPlans.Plan(10, ("HeartBerrySeed", 10, 0, -1, false)));
        var farmCarrock = FarmPlanLine.Of(TestFarmPlans.Plan(10, ("CarrockSeed", 10, 0, -1, false)));
        var farmRej = new BasePlanFarmAskDone(false, farmHeart, farmHeart);
        var farmSame = new BasePlanFarmAskDone(true, farmHeart, FarmPlanLine.Of(TestFarmPlans.Plan(10, ("HeartBerrySeed", 10, 0, -1, false))));
        var farmChg = new BasePlanFarmAskDone(true, farmHeart, farmCarrock);
        Check(Render(EventRecord.BaseWorldFarmAskDone(farmRej)) == "밭 계획 다시 끝: 판단이 계획을 내지 못해 계획 그대로"
              && Render(EventRecord.BaseWorldFarmAskDone(farmSame)) == "밭 계획 다시 끝: 계획 그대로(밭 계획 10칸: HeartBerrySeed 10칸)"
              && Render(EventRecord.BaseWorldFarmAskDone(farmChg)) == "밭 계획 다시 끝: 합계 10칸 → 10칸, 밭 계획 10칸: CarrockSeed 10칸"
              && Render(EventRecord.BaseWorldFarmAskDone(farmChg)) == AIBasePlanFlow.FormatFarmAskDone(farmChg),
            "8c-C1 BaseWorld #1 FarmAskDone 3 branches (including same-total changed summary) + single source parity");

        Check(Render(EventRecord.BaseWorldDigFillNoBlock(3, 4, DigFillWhyKind.Other, "막힘")) == DigFillDebt.NoBlockEvent(3, 4, "막힘")
              && Render(EventRecord.BaseWorldDigFillDropped(3, 4, DigFillDropKind.TriesFailed, tries: 3, detail: "거리")) == DigFillDebt.DropEvent(3, 4, "3번 놓지 못함(거리)")
              && Render(EventRecord.BaseWorldDigFillDropped(5, 6, DigFillDropKind.PlaceFailed, detail: "물")) == DigFillDebt.DropEvent(5, 6, "놓을 수 없음(물)"),
            "8c-C1 BaseWorld #3/#4/#76 DigFillNoBlock & DigFillDropped (including place fail wrapper) golden");

        Check(Render(EventRecord.BaseWorldHostDoorLeftOpen(new HostDoorLeftOpenPayload(1, 2, HostDoorOpenWhyKind.ReplacedOwn, otherX: 3, otherY: 4)))
              == "남의 문 (1,2)를 열어 둔 채 남김(자기 문 (3,4)을 지나며 닫기 빚이 바뀜)"
              && Render(EventRecord.BaseWorldHostDoorLeftOpen(new HostDoorLeftOpenPayload(1, 2, HostDoorOpenWhyKind.ReplacedHost, otherX: 5, otherY: 6)))
              == "남의 문 (1,2)를 열어 둔 채 남김(다른 남의 문 (5,6)을 지나며 닫기 빚이 바뀜)"
              && Render(EventRecord.BaseWorldHostDoorLeftOpen(new HostDoorLeftOpenPayload(1, 2, HostDoorOpenWhyKind.Down)))
              == "남의 문 (1,2)를 열어 둔 채 남김(쓰러짐)"
              && Render(EventRecord.BaseWorldHostDoorLeftOpen(new HostDoorLeftOpenPayload(1, 2, HostDoorOpenWhyKind.TooFar, dist: 12.34f)))
              == "남의 문 (1,2)를 열어 둔 채 남김(끊긴 뒤 문에서 12.3칸 떨어짐)",
            "8c-C1 BaseWorld #9 HostDoorLeftOpen all 4 active branches golden");

        var sdHurt = new SelfDefenceFact(true, -15, "", 0f);
        var sdEnemy = new SelfDefenceFact(false, 0, "Caveling", 4.56f);
        Check(Render(EventRecord.CombatBossFled("Glurch")) == "보스 Glurch: 맞서지 않고 물러남"
              && Render(EventRecord.CombatSelfDefence(sdHurt)) == "자기 방어(체력이 줄어듦(-15))"
              && Render(EventRecord.CombatSelfDefence(sdEnemy)) == "자기 방어(적 Caveling이(가) 4.6칸 안으로 옴)"
              && Render(EventRecord.CombatSelfDefence(sdEnemy)) == $"자기 방어({AIReportEvents.FormatSelfDefence(sdEnemy)})"
              && Render(EventRecord.CombatPlayerDown(new DownCauseFact("enemy", "Caveling", "", "Caveling에게 맞음"))) == "쓰러짐(Caveling에게 맞음)",
            "8c-C1 Combat #5/#7/#8 BossFled (no why=boss-flee), SelfDefence (hurt/enemy + single source), PlayerDown golden");

        var claimsList = new List<(string, int)> { ("CopperOre", 10), ("Wood", 5) };
        var claimsNote = new ShareClaimsReleasedNote("Claude", "llm:claude#9", 10, claimsList);
        var evClaims = EventRecord.ShareClaimsReleased(claimsNote);
        Check(evClaims.CauseId == "llm:claude#9"
              && Render(evClaims) == "Claude 계획 몫 풀림: 10분 진척 없음(CopperOre 10, Wood 5)"
              && Render(evClaims) == ShareRegistry.FormatClaimsReleased(claimsNote),
            "8c-C1 ShareClaim #66 ClaimsReleased golden + CauseId + single source parity");

        // 3. Deep defensive copy: Take -> capture all 11 full lines & seqs -> mutate outer & inner sources -> Lost -> Take
        var q = new EventQueue();
        q.Add(EventRecord.StorageChestPlace(skipEmpty));
        q.Add(EventRecord.StorageStationPlaceReduced("Furnace", 2, 1, 14, idleStations));
        q.Add(EventRecord.StorageStashApplied(8, stashTaken, stashRef));
        q.Add(EventRecord.StorageOwedStoreSplitHeld(splitHeld));
        q.Add(EventRecord.StorageDepositOwedPending(batches, true));
        q.Add(EventRecord.StorageBlockRefillTaken(refillTakes));
        q.Add(EventRecord.StorageStoreRouted(false, routeSnap));
        q.Add(EventRecord.StorageStoreDeferDone(deferItems));
        q.Add(EventRecord.StorageGearAnswerApplied(12, gearTaken, gearRef));
        q.Add(EventRecord.StorageStoreNoRoom(noRoomSnap));
        q.Add(evClaims);

        string[] expected11 =
        {
            "place InventoryChest 건너뜀 — 기지에 빈 상자 5개(-12,-5·3,4·5,6·…, 다른 멤버가 놓는 중 1). 정리는 물건 옮기기라 상자를 더 놓지 않음. 가방의 InventoryChest는 그대로 둠",
            "place Furnace 2개 중 1개 줄임 — 정한 보고 #14 뒤 Furnace@2,3이(가) 생겨 비어 있음; 1개만 놓음",
            "stash: Wood 전부·Torch 넣지 않음(계획이 끝나도 60분)·CopperOre 5개 남김 받음 / CopperPickaxe 거절(장비는 gear로)",
            "store: 아직 안 넣음 — 넣을 수 있는 기지 상자(길과 자리가 있는 것)가 없어 들고 있음, 닿으면 넣음: CopperBar 4(가방의 남의 몫), 내 몫 2은 가방에 둠; Wood 3(가방의 남의 몫) — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨",
            "이번 단계에서 꺼낸 것 중 내 몫이 아닌 것 CopperBar 6(Claude 3(옮김)·Grok 2·남는 것 1), TinBar 2(Gemini 2) — 기지 공용 상자에 맡김(코드 단계)",
            "메우기 블록 50→150 채움(WallDirtBlock 100개, 상자 1,2); 메우기 블록 150→200 채움(WallStoneBlock 50개, 상자 3,4)",
            "store: 지목 chest:1,1([블록]) 대신 용도 상자에 넣음 — 1종; 넣을 곳 없어 가방에 둠 Wood 10; 외 1종은 이번에 넣지 않음",
            "store: 아직 안 넣음 — 기지에 들어가면 용도 상자에 넣음(들고 다님): CopperOre 12, Wood 30 — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨",
            "gear: u1 안 씀·u2 나눔 받음(옮김 기다림), u3 씀, u4 나눔 = 그대로 둠 / u9 거절(이 보고 번호 아님)",
            "store: 호스트 요청 — CopperOre 12 외 1종 넣을 상자 없음 — [광물]·여분·[블록]·나머지 기지 상자 모두 가득(표는 막힘 3분 전 읽음): (2,-12)[광물] · (5,-12)여분 · 외 2곳. 이 가운데 하나에 빈 칸이 생기거나 상자를 더 놓으면 넣을 수 있음 — 가방에 둠",
            "Claude 계획 몫 풀림: 10분 진척 없음(CopperOre 10, Wood 5)"
        };

        var taken1 = q.Take();
        var firstSeqs = taken1.Select(e => e.Seq).ToList();
        var snap1 = new ReportEventsFacts(taken1, q.LatestResultSeq, 0);
        var firstLines = RenderLines(snap1);
        string bridge1 = AIReportEvents.BridgeJson(snap1, null, Esc);

        // Mutate every outer and nested source collection after the first Take
        emptyCoords.Clear(); emptyCoords.Add((99, 99));
        idleStations.Clear(); idleStations.Add(("Anvil", 9, 9));
        stashTaken.Clear(); stashTaken.Add(("Stone", 99)); stashRef.Clear();
        splitHeld.Clear(); splitHeld.Add(("Stone", 9, 9));
        batchParts0.Clear(); batchParts0.Add(new OwedPartSnap("Mutated", 99, false, false));
        batchParts1.Clear();
        batches.Clear();
        refillTakes.Clear(); refillTakes.Add(new BlockRefillTakeEntry("Mutated", 0, 1, 9, 9));
        expList[0].Steps.Clear(); expList[0].Left.Clear(); expList[0].Over.Clear(); expList.Clear();
        deferItems.Clear(); deferItems.Add(("Mutated", 99));
        gearTaken.Clear(); gearRef.Clear();
        noRoomExp.Left.Clear(); noRoomExp.FullAt.Clear();
        claimsList.Clear(); claimsList.Add(("Mutated", 99));

        q.Lost();
        var taken2 = q.Take();
        var secondSeqs = taken2.Select(e => e.Seq).ToList();
        var snap2 = new ReportEventsFacts(taken2, q.LatestResultSeq, 0);
        var secondLines = RenderLines(snap2);
        string bridge2 = AIReportEvents.BridgeJson(snap2, null, Esc);
        Check(firstLines.Count == 11 && firstLines.SequenceEqual(expected11)
              && secondLines.Count == 11 && secondLines.SequenceEqual(firstLines)
              && secondSeqs.SequenceEqual(firstSeqs) && bridge1 == bridge2,
            "8c-C1 deep defensive copy preserves all 11 full lines, order, and Seq across Take -> Mutate(outer+inner) -> Lost -> Take");

        // 4. K4 non-empty render for all 4 new C1 EventKinds + K1 preserveGoalRev / D5 Bare & WithRepeat deletion wiring
        EventRecord[] fourKinds =
        {
            EventRecord.StorageStashPlanRefused(1),
            EventRecord.BaseWorldDigFillNoBlock(1, 2, DigFillWhyKind.Other, "x"),
            EventRecord.CombatBossFled("Glurch"),
            evClaims
        };
        Check(fourKinds.All(e => !string.IsNullOrEmpty(Render(e)))
              && fourKinds.Select(e => e.Kind).Distinct().Count() == 4,
            "8c-C1 K4 all 4 new C1 EventKinds (Storage, BaseWorld, Combat, ShareClaim) render non-empty");

        string evSrc = Src("AIPlanner.Events.cs");
        string srSrc = Src("AIPlanner.StepResult.cs");
        string cspSrc = Src("Core/AIChestSortPlan.cs");
        Check(evSrc.Contains("EventRecord.ExecObserved(text, goalRev, isGoalCondition, UnixNow, obsSeq: obsSeq, timelineSeq: obsSeq), force: false, preserveGoalRev: true")
              && srSrc.Contains("EventRecord.PlanAllDone(S.Plan.Count, S.Plan.Source, r.Unix, r.GoalRev, causeSeq: r.TimelineSeq), force: true, preserveGoalRev: true")
              && srSrc.Contains("EventRecord.FromStepResult(r), force: true, preserveGoalRev: true")
              && !cspSrc.Contains("Bare(") && !cspSrc.Contains("WithRepeat("),
            "8c-C1 K1 preserveGoalRev:true on all 3 8b call sites + D5 AIChestSortPlan.Bare and WithRepeat deleted");
    }

    // ---- 9b A13: a member-asked farm plan's end, a P2 insert's grounds, a no-way chest and a cut station step are values taken
    // then; the words are drawn from them (N2: per seed tiles, cut and its cause, the seeds kept, in order)
    static void Ev14_Stage9bGrounds()
    {
        string Render(EventRecord ev) => AIReportEvents.RenderEvent(ev, 0, 0);
        string Told(BasePlanFarmAskDone d) => Render(EventRecord.BaseWorldFarmAskDone(d));
        // the rule before these values: the plan's line before and after compared as words
        bool OldChanged(bool accepted, BasePlanFarm before, BasePlanFarm after)
            => accepted && !(before != null && AIFarmPlanFacts.Report(before) == (AIFarmPlanFacts.Report(after) ?? ""));

        var keep = new[] { "BombPepperSeed" };
        var base8 = TestFarmPlans.Plan(8, keep, ("CarrockSeed", 5, 0, -1, true), ("HeartBerrySeed", 3, 0, -1, true));
        var cases = new List<(string name, bool accepted, BasePlanFarm before, BasePlanFarm after, bool changed, string told)>
        {
            ("8→8 assignment only", true, base8, TestFarmPlans.Plan(8, keep, ("CarrockSeed", 3, 0, -1, true), ("HeartBerrySeed", 5, 0, -1, true)), true,
                "밭 계획 다시 끝: 합계 8칸 → 8칸, 밭 계획 8칸: CarrockSeed 3칸, HeartBerrySeed 5칸 · 상자에 남길 씨앗 BombPepperSeed"),
            ("8→8 order only", true, base8, TestFarmPlans.Plan(8, keep, ("HeartBerrySeed", 3, 0, -1, true), ("CarrockSeed", 5, 0, -1, true)), true,
                "밭 계획 다시 끝: 합계 8칸 → 8칸, 밭 계획 8칸: HeartBerrySeed 3칸, CarrockSeed 5칸 · 상자에 남길 씨앗 BombPepperSeed"),
            ("8→8 kept seeds only", true, base8, TestFarmPlans.Plan(8, new[] { "GlowingTulipSeed" }, ("CarrockSeed", 5, 0, -1, true), ("HeartBerrySeed", 3, 0, -1, true)), true,
                "밭 계획 다시 끝: 합계 8칸 → 8칸, 밭 계획 8칸: CarrockSeed 5칸, HeartBerrySeed 3칸 · 상자에 남길 씨앗 GlowingTulipSeed"),
            ("8→8 kept seeds' order only", true, TestFarmPlans.Plan(8, new[] { "A", "B" }, ("CarrockSeed", 8, 0, -1, true)), TestFarmPlans.Plan(8, new[] { "B", "A" }, ("CarrockSeed", 8, 0, -1, true)), true,
                "밭 계획 다시 끝: 합계 8칸 → 8칸, 밭 계획 8칸: CarrockSeed 8칸 · 상자에 남길 씨앗 B, A"),
            ("8→8 cut cause only (blocks → room)", true, TestFarmPlans.Plan(8, ("CarrockSeed", 8, 2, 3, true)), TestFarmPlans.Plan(8, ("CarrockSeed", 8, 2, -1, true)), true,
                "밭 계획 다시 끝: 합계 8칸 → 8칸, 밭 계획 8칸: CarrockSeed 8칸(심을 칸이 모자라 2칸 줄임)"),
            ("8→8 cut cause only (ground → blocks)", true, TestFarmPlans.Plan(8, ("CarrockSeed", 8, 2, -1, false)), TestFarmPlans.Plan(8, ("CarrockSeed", 8, 2, 0, false)), true,
                "밭 계획 다시 끝: 합계 8칸 → 8칸, 밭 계획 8칸: CarrockSeed 8칸(바닥 블록이 없어 2칸 줄임)"),
            ("8→8 cut count only", true, TestFarmPlans.Plan(8, ("CarrockSeed", 8, 2, -1, false)), TestFarmPlans.Plan(8, ("CarrockSeed", 8, 3, -1, false)), true,
                "밭 계획 다시 끝: 합계 8칸 → 8칸, 밭 계획 8칸: CarrockSeed 8칸(일굴 바닥이 없어 3칸 줄임)"),
            ("8→8 values the line does not show (an uncut crop's ground and blocks)", true, base8,
                TestFarmPlans.Plan(8, keep, ("CarrockSeed", 5, 0, 7, false), ("HeartBerrySeed", 3, 0, -1, true)), false,
                "밭 계획 다시 끝: 계획 그대로(밭 계획 8칸: CarrockSeed 5칸, HeartBerrySeed 3칸 · 상자에 남길 씨앗 BombPepperSeed)"),
            ("not accepted", false, base8, base8, false, "밭 계획 다시 끝: 판단이 계획을 내지 못해 계획 그대로"),
            ("accepted with no plan before", true, null, base8, true,
                "밭 계획 다시 끝: 합계 0칸 → 8칸, 밭 계획 8칸: CarrockSeed 5칸, HeartBerrySeed 3칸 · 상자에 남길 씨앗 BombPepperSeed"),
            ("no plan before, a 0-tile plan after", true, null, TestFarmPlans.Plan(0), true, "밭 계획 다시 끝: 합계 0칸 → 0칸, 밭 계획 0칸: 없음"),
            ("a 0-tile plan both", true, TestFarmPlans.Plan(0), TestFarmPlans.Plan(0), false, "밭 계획 다시 끝: 계획 그대로(밭 계획 0칸: 없음)"),
            ("a plan before, none after", true, base8, null, true, "밭 계획 다시 끝: 합계 8칸 → 0칸, "),
        };
        foreach (var c in cases)
        {
            var d = BasePlanFarmAskDone.Judged(c.accepted, c.before, c.after);
            Check(d.Changed == c.changed && d.Changed == OldChanged(c.accepted, c.before, c.after) && Told(d) == c.told && Told(d) == AIBasePlanFlow.FormatFarmAskDone(d)
                  && d.BeforeTotal == (c.before?.Total ?? 0) && d.AfterTotal == (c.after?.Total ?? 0),
                $"9b-A13 FarmAskDone {c.name}: Changed {d.Changed} (the words rule {OldChanged(c.accepted, c.before, c.after)}) — '{Told(d)}'");
        }
        // taken then: the plans changed after the judgement do not change what is told
        var before0 = TestFarmPlans.Plan(8, keep, ("CarrockSeed", 5, 0, -1, true));
        var after0 = TestFarmPlans.Plan(8, keep, ("CarrockSeed", 3, 2, 1, true));
        var taken = BasePlanFarmAskDone.Judged(true, before0, after0);
        string told0 = Told(taken);
        after0.Crops[0].Tiles = 1; after0.Crops[0].Short = 0; after0.Total = 1; after0.KeepSeeds.Clear(); after0.Crops.Clear(); before0.Total = 3;
        Check(told0 == "밭 계획 다시 끝: 합계 8칸 → 8칸, 밭 계획 8칸: CarrockSeed 3칸(바닥 블록이 없어 2칸 줄임) · 상자에 남길 씨앗 BombPepperSeed" && Told(taken) == told0,
            $"9b-A13 FarmAskDone: the plans changed after the judgement leave the event's words ('{Told(taken)}')");
        string flow = Src("Core/AIBasePlanFlow.cs");
        Check(flow.Contains("var done = BasePlanFarmAskDone.Judged(accepted, before, after);") && !flow.Contains("AfterSummary"),
            "9b-A13 MemberAskEnded takes the plans' values (BasePlanFarmAskDone.Judged), no summary words kept");

        // P2 insert grounds: each kind's words, the parts in order, an insert with none left out
        var inStation = PlanInsertWhyPart.InStation(5, 14.2f);
        var smelt = PlanInsertWhyPart.Smelt("CopperOre", 9, "station:Furnace@0,-2", 21f);
        var chest = PlanInsertWhyPart.Chest("5,0", 4);
        var both = new PlanInsertWhy(new[] { inStation, smelt, chest });
        Check(inStation.Text == "시설 안 5개, 약 14초 뒤 다 나옴" && PlanInsertWhyPart.InStation(5, 0f).Text == "시설 안 5개"
              && smelt.Text == "CopperOre 9개로, station:Furnace@0,-2, 굽는 데 약 21초" && chest.Text == "상자 chest:5,0에서 4개"
              && both.Text == "시설 안 5개, 약 14초 뒤 다 나옴; CopperOre 9개로, station:Furnace@0,-2, 굽는 데 약 21초; 상자 chest:5,0에서 4개"
              && AIPlanMaterials.FormatInserted(SR.Refs("take Wood 4 chest:5,0"), new[] { PlanInsertWhy.Empty, null, new PlanInsertWhy(new[] { chest }) })
                 == "계획에 준비 단계 1개를 넣음: take Wood 4 chest:5,0 (상자 chest:5,0에서 4개)",
            "9b-A13 P2 insert grounds: in-station count and seconds, smelt material · count · station · seconds, chest key · count; joined in order");
        // a real Fill: the grounds it keeps are values (kind, counts, station, chest)
        var w = new PlanWorld();
        w.Smelt = (item, st) => item == "CopperBar" ? new PlanSmeltCost { Station = "station:Furnace@0,-2", Input = "CopperOre", Per = 1, Seconds = 7f } : null;
        w.Craft = (item, st) => item == "CopperSword" ? new PlanCraftCost { Costs = { ("CopperBar", 6) } } : null;
        w.BagMaterial["CopperOre"] = 2; w.BagTotal["CopperOre"] = 2; w.StationShare["station:Furnace@0,-2|CopperBar"] = 1; w.StationLeft["station:Furnace@0,-2|CopperBar"] = 9f;
        w.Chests.Add(new PlanChest { Key = "40,40", X = 40, Y = 40, Items = { ["CopperBar"] = 9 } });
        w.ChestRange = 10;
        var fill = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("craft", "CopperSword", 1, "station:Anvil@0,0") }, w);
        var parts = fill.Inserts.Count == 1 ? fill.Inserts[0].why.Parts : new List<PlanInsertWhyPart>();
        Check(parts.Count == 3 && parts[0].Kind == PlanInsertWhyKind.InStation && parts[0].Count == 1 && parts[0].Seconds == 9f
              && parts[1].Kind == PlanInsertWhyKind.Smelt && parts[1].Item == "CopperOre" && parts[1].Count == 2 && parts[1].Place == "station:Furnace@0,-2" && parts[1].Seconds == 14f
              && parts[2].Kind == PlanInsertWhyKind.Chest && parts[2].Place == "40,40" && parts[2].Count == 3
              && AIPlanMaterials.InsertText(fill).EndsWith(" (시설 안 1개, 약 9초 뒤 다 나옴; CopperOre 2개로, station:Furnace@0,-2, 굽는 데 약 14초; 상자 chest:40,40에서 3개)", StringComparison.Ordinal),
            $"9b-A13 Fill keeps its grounds as values: {AIPlanMaterials.InsertText(fill)}");

        // a no-way chest: tile, item, count
        var nw = new PlanNoWayChest(-32, 30, "Wood", 4);
        Check(nw.Text == "가는 길 없는 상자 (-32,30)에 Wood 4" && PlanNoWayChest.Join(new[] { nw, null, new PlanNoWayChest(1, 2, "CopperBar", 5) }) == "가는 길 없는 상자 (-32,30)에 Wood 4; ; 가는 길 없는 상자 (1,2)에 CopperBar 5",
            "9b-A13 no-way chest words from its tile · item · count, joined in order");

        // a cut station step: the step then and the count it was cut to; the step changed after does not change it
        var cutStep = new PlanStep("place", "Furnace", 2, "base");
        var cut = new SiReduced(StepRefFact.Of(cutStep), 1);
        cutStep.Count = 1;
        Check(cut.Text == "'place Furnace 2 base'를 1개로" && cut.To == 1 && cut.Step.Step.Count == 2,
            $"9b-A13 a cut station step keeps the step as it was and the count it was cut to ('{cut.Text}')");
    }

    // ---- 9b A14: the chest roles, destinations, table ages and refusals a storage event names are values taken then
    static void Ev15_Stage9bStorageValues()
    {
        string Render(EventRecord ev) => AIReportEvents.RenderEvent(ev, 0, 0);
        // the words before these values, each written out as the old code made them
        string OldLabel(ChestRoleTable t, string key)
        {
            var r = t.Get(key);
            if (r == null || r.Spare) return "여분";
            if (r.Keep) { if (!t.IsUnused(key)) return "[뺌]"; int n = t.UnusedKeys().IndexOf(key) + 1; return n <= 1 ? "[안 씀]" : $"[안 씀{n}]"; }
            var parts = new List<string>(); int rank = 1;
            for (int g = 1; g <= ChestGroup.Count; g++) if (r.R[g] > 0) { parts.Add(ChestGroup.Name(g)); rank = r.R[g]; }
            return "[" + string.Join("·", parts) + (parts.Count == 1 && rank > 1 ? rank.ToString() : "") + "]";
        }
        string OldTag(ChestRoleTable t, string key) { if (t.Get(key) == null) return ""; string l = OldLabel(t, key); return l == "여분" ? "" : l; }
        string OldAge(bool read, long readMs, long nowMs) { if (!read) return ""; long s = Math.Max(0, (nowMs - readMs) / 1000); return s < 60 ? $"{s}초 전" : $"{s / 60}분 전"; }

        bool unusedWas = ChestRoleTable.UnusedOn;
        try
        {
            ChestRoleTable.UnusedOn = true;
            var t = new ChestRoleTable { Assigned = true };
            t.Of("min").R[ChestGroup.Mineral] = 1;
            t.Of("min2").R[ChestGroup.Mineral] = 2;
            var bundle = t.Of("bundle"); bundle.R[ChestGroup.Mineral] = 1; bundle.R[ChestGroup.Block] = 2; bundle.R[ChestGroup.Material] = 1;
            t.Of("keep").Keep = true;
            var u1 = t.Of("u-a"); u1.Keep = true; u1.Unused = true;
            var u2 = t.Of("u-b"); u2.Keep = true; u2.Unused = true;
            t.Of("spare");
            var keys = new[] { "min", "min2", "bundle", "keep", "u-a", "u-b", "spare", "unknown" };
            var want = new[] { "[광물]", "[광물2]", "[광물·블록·재료]", "[뺌]", "[안 씀]", "[안 씀2]", "여분", "여분" };
            bool same = true; var got = new List<string>();
            for (int i = 0; i < keys.Length; i++)
            {
                string l = t.RoleOf(keys[i]).Text; got.Add(l);
                same &= l == want[i] && l == OldLabel(t, keys[i]) && t.Label(keys[i]) == l && AIChestReport.Tag(t, keys[i]) == OldTag(t, keys[i]);
            }
            Check(same && AIChestReport.TagRole(t, "spare").Kind == ChestRoleKind.None && AIChestReport.TagRole(t, "unknown").Kind == ChestRoleKind.None && ChestRoleFact.None.Text == "",
                $"9b-A14 chest role values render as the old label and tag in every kind: {string.Join(" ", got)}");

            // the role is the one the table gave then: the table changed after leaves the events' words
            var routeRole = t.RoleOf("min2"); var namedRole = t.RoleOf("bundle"); var overRole = t.RoleOf("min"); var assignRole = t.RoleOf("u-b");
            var exp = new List<ExpandResult> { new ExpandResult { Named = "chest:1,1", NamedKey = "bundle", NamedRole = namedRole,
                Steps = new List<RouteStep> { new RouteStep { Item = "CopperOre", Count = 4, Chest = "min2", X = 2, Y = 2, Rank = 1, Group = ChestGroup.Mineral, Role = routeRole } } } };
            var evRoute = EventRecord.StorageStoreRouted(false, AIChestSort.StoreRouteSnap.From(exp));
            var evOver = EventRecord.StorageDepositOverflow(ChestGroup.Block, "Stone", -4, 1, overRole);
            var evAssign = EventRecord.StorageUnusedChestAssigned(3, -4, assignRole);
            var evTidy = EventRecord.StorageTidyMoved("Wood", 20, AIChestReport.TagRole(t, "bundle"), "1,2");
            var noRoomExp = new ExpandResult { Status = ExpandStatus.NoRoom, Left = new Dictionary<string, int> { ["CopperOre"] = 12 }, FullAt = { (2, -12, t.RoleOf("min")), (5, -12, t.RoleOf("spare")) }, FullAtAll = 2 };
            var evNoRoom = EventRecord.StorageStoreNoRoom(StoreNoRoomSnap.From(noRoomExp, _ => ChestGroup.Mineral, false, new ChestTableAge(true, 1_000, 61_000)));
            string[] before = { Render(evRoute), Render(evOver), Render(evAssign), Render(evTidy), Render(evNoRoom) };
            t.Of("min2").R[ChestGroup.Mineral] = 0; t.Of("min2").R[ChestGroup.Food] = 1; t.Of("bundle").Keep = true; t.Of("min").R[ChestGroup.Mineral] = 3; t.Map.Remove("u-a");
            exp[0].Steps.Clear(); noRoomExp.FullAt.Clear();
            string[] after = { Render(evRoute), Render(evOver), Render(evAssign), Render(evTidy), Render(evNoRoom) };
            Check(before.SequenceEqual(after)
                  && before[0] == "store: 지목 chest:1,1([광물·블록·재료]) 대신 용도 상자에 넣음 — CopperOre 4→[광물2] 2,2"
                  && before[1] == "[블록] 상자 가득 — Stone는 chest:-4,1([광물] 상자)에 넣음"
                  && before[2] == "unused: 빈 상자 3,-4을(를) [안 씀2] 상자로 정함(안 쓰는 장비 모음, 누구나 꺼내 씀)"
                  && before[3] == "tidy: Wood 20 → [광물·블록·재료] 1,2"
                  && before[4] == "store: CopperOre 12 넣을 상자 없음 — [광물]·여분·[블록]·나머지 기지 상자 모두 가득(표는 막힘 1분 전 읽음): (2,-12)[광물] · (5,-12)여분. 이 가운데 하나에 빈 칸이 생기거나 상자를 더 놓으면 넣을 수 있음 — 가방에 둠"
                  && t.Label("min2") == "[음식]" && t.Label("u-b") == "[안 씀]",
                $"9b-A14 route · overflow · [안 씀] · tidy · no-room events keep the roles the table gave then (table changed after): {string.Join(" | ", before)}");

            // a real place check: legacy HasRoom keeps role snapshot, and new UnclassifiedRoom renders roled / plain / repeated
            t.Of("min").R[ChestGroup.Mineral] = 1;
            var legacyNote = new ChestSkipNote(ChestPlaceEventKind.Skipped, isCraft: false, item: "InventoryChest", skipKind: ChestSkipKind.HasRoom, roomRole: t.RoleOf("min"), roomX: 2, roomY: 3, roomFree: 4, roomItem: "CopperOre");
            var legacyPlain = new ChestSkipNote(ChestPlaceEventKind.Skipped, isCraft: false, item: "InventoryChest", skipKind: ChestSkipKind.HasRoom, roomRole: ChestRoleFact.None, roomX: 2, roomY: 3, roomFree: 4, roomItem: "CopperOre");
            var evRoom = EventRecord.StorageChestPlace(legacyNote);
            string roomBefore = Render(evRoom);
            t.Of("min").R[ChestGroup.Mineral] = 2;
            var spareRows = new List<SortChest> { new SortChest { Key = "sp", X = 2, Y = 3, Opened = true, Free = 9, Slots = 18, Items = { ["Stone"] = 5 } } };
            ChestPlaceFacts Facts(ChestRoleTable roles) => new ChestPlaceFacts
            {
                IsChest = true, InBase = true, TableLive = true, Count = 1, Item = "InventoryChest", BaseId = "base", Chests = spareRows, Roles = roles,
            };
            var roledNote = AIChestSort.PlaceAllowed(Facts(t)).Fact; var plainNote = AIChestSort.PlaceAllowed(Facts(null)).Fact;
            var slotOpenRedesign = Render(EventRecord.BaseWorldPlanSlotOpen("TinWorkbench", true));
            var slotOpenPlain = Render(EventRecord.BaseWorldPlanSlotOpen("TinWorkbench", false));
            Check(legacyNote.SkipKind == ChestSkipKind.HasRoom && legacyNote.RoomRole.Text == "[광물]" && legacyNote.RoomX == 2 && legacyNote.RoomY == 3
                  && roomBefore == "place InventoryChest 건너뜀 — [광물] 상자 2,3에 빈 칸 4(CopperOre). 그쪽에 넣음. 가방의 InventoryChest는 그대로 둠" && Render(evRoom) == roomBefore
                  && legacyPlain.RoomRole.Kind == ChestRoleKind.None
                  && Render(EventRecord.StorageChestPlace(legacyPlain)) == "place InventoryChest 건너뜀 — 기지 상자 2,3에 빈 칸 4(CopperOre). 그쪽에 넣음. 가방의 InventoryChest는 그대로 둠"
                  && Render(EventRecord.StorageChestPlace(legacyNote.WithRepeat(3))).Contains("(이 기지에서 30분 안 3번째) — [광물] 상자 2,3에")
                  && roledNote.SkipKind == ChestSkipKind.UnclassifiedRoom && roledNote.RoledBase && roledNote.FillPercent == 50
                  && Render(EventRecord.StorageChestPlace(roledNote)).Contains("여분(분류 없는) 상자 2,3에 여유 있음(채움 50%, 빈 칸 9, 기준 70% 미만)")
                  && plainNote.SkipKind == ChestSkipKind.UnclassifiedRoom && !plainNote.RoledBase
                  && Render(EventRecord.StorageChestPlace(plainNote)).Contains("이 기지 상자 2,3에 여유 있음(채움 50%, 빈 칸 9, 기준 70% 미만)")
                  && slotOpenRedesign == "기지 재설계로 TinWorkbench 놓을 자리가 생김" && slotOpenPlain == "기지 설계에 TinWorkbench 놓을 자리가 비었음",
                $"9b-A14 the place check keeps room/unclassified chest facts and base slot-open events render cleanly: '{roomBefore}'");
        }
        finally { ChestRoleTable.UnusedOn = unusedWas; }

        // base words: an outpost listed then, the base's id and whether it is the main one
        var mainB = new ShareBase("base", true, -80, 30); var outB = new ShareBase("tile:100,0", false, 100, 0);
        var lone = new List<ShareBase> { mainB }; var both = new List<ShareBase> { mainB, outB };
        string OldWord(IList<ShareBase> l, ShareBase b) => AIShareBases.HasOutposts(l) ? b.Label : "기지";
        var wMain = AIShareBases.WordOf(both, mainB); var wOut = AIShareBases.WordOf(both, outB); var wLone = AIShareBases.WordOf(lone, mainB);
        both.RemoveAt(1);
        Check(wMain.Text == OldWord(new[] { mainB, outB }, mainB) && wMain.Text == "본 기지" && wOut.Text == "전초기지 tile:100,0" && wOut.X == 100 && !wOut.Main && wLone.Text == "기지" && wLone.Text == OldWord(lone, mainB)
              && Render(EventRecord.StorageDepositNoChest(false, "Wood", 3, wOut)) == "가방의 남의 몫·남는 것 Wood 3개를 넣을 공용 상자가 없음(내 기억에 있고 길을 알며 자리가 있는 전초기지 tile:100,0 상자 없음) — 가방에 둠"
              && Render(EventRecord.StorageTidyNoChest("Wood", 3, wLone)) == "tidy: 정리할 공용 상자 없음 — Wood 3개는 가방에 둠(내 기억에 있고 길을 아는 기지 상자 없음)"
              && Render(EventRecord.StorageTidyNoChest("Wood", 3, null)) == "tidy: 정리할 공용 상자 없음 — Wood 3개는 가방에 둠(내 기억에 있고 길을 아는  상자 없음)",
            "9b-A14 base words keep the base and whether an outpost was listed then (the list changed after leaves them)");

        // table ages: the read time and the time asked
        var ages = new[] { (true, 10_000L, 10_000L), (true, 10_000L, 69_999L), (true, 10_000L, 70_000L), (true, 10_000L, 9_000L), (true, 0L, 3_600_000L), (false, 0L, 99_000L) };
        bool agesSame = true; var ageWords = new List<string>();
        foreach (var (read, rm, nm) in ages) { string a = new ChestTableAge(read, rm, nm).Text; ageWords.Add(a); agesSame &= a == OldAge(read, rm, nm); }
        Check(agesSame && string.Join(",", ageWords) == "0초 전,59초 전,1분 전,0초 전,60분 전," && ChestTableAge.None.Text == "",
            $"9b-A14 table ages render as before (seconds under a minute, minutes after, not read empty): {string.Join(",", ageWords)}");

        // the chests a held store would try: what memory saw then, in order, and how many more were not measured
        long now = 1_000_000;
        var tried = new List<OwedTriedChest> { new OwedTriedChest(2, -12, true, true, now - 300, 3, 0), new OwedTriedChest(5, -12, false), new OwedTriedChest(8, -4, true, false) };
        var oldList = new List<(int x, int y, string seen)> { (2, -12, AIStockWords.SeenWords(true, now - 300, true, 3, "CopperBar", 0, now, "미룸")), (5, -12, ""), (8, -4, AIStockWords.SeenWords(false, 0, true, 0, "CopperBar", 0, now, "미룸")) };
        string oldTried = " — " + AIStockWords.OtherChestsWords(oldList, "길을 못 찾은 기지 상자") + " · 그 밖에 길을 재 보지 않은 기지 상자 2곳";
        var tf = OwedTriedChests.Of("CopperBar", now, tried, 2);
        tried.Clear();
        var held = new OwedStoreHeldFact(OwedStoreHeldKind.SingleNoChest, "CopperBar", 4, 0, tried: tf);
        Check(tf.Text == oldTried && tf.Chests.Count == 3 && OwedTriedChests.Of("CopperBar", now, null, 0).Text == " — 빈 칸 있다고 본 기지 상자 없음" && OwedTriedChests.None.Text == ""
              && Render(EventRecord.StorageOwedStoreHeld(held)).StartsWith("store: 아직 안 넣음 — 넣을 수 있는 기지 상자(길과 자리가 있는 것)가 없어 들고 있음" + oldTried + ", 닿으면 넣음: CopperBar 4", StringComparison.Ordinal)
              && new StoreFullChests(null, 3).Text == "" && StoreFullChests.Of(null).Text == "" && AIOwedStore.TableFullWords(null, null) == AIOwedStore.TableFullWords(ChestTableAge.None, StoreFullChests.None),
            $"9b-A14 tried chests render as before from what memory saw then (source list changed after): '{tf.Text}'");

        // refusals: kind and limit (and the plan's use) render the old words; the source list changed after leaves the event
        var stashRef = new List<StashRefusal> { new StashRefusal("Bad", StashRefuseKind.BadForm), new StashRefusal("X31", StashRefuseKind.OverAnswerMax, 30), new StashRefusal("CopperSword", StashRefuseKind.Gear), new StashRefusal("Y", StashRefuseKind.OverLedgerMax, 40) };
        var evStash = EventRecord.StorageStashApplied(5, new List<(string, int)> { ("Wood", 0) }, stashRef);
        stashRef.Clear();
        var gearRef = new List<GearRefusal>
        {
            new GearRefusal("x1", GearRefuseKind.BadForm), new GearRefusal("u21", GearRefuseKind.OverMax, limit: 20), new GearRefusal("u9", GearRefuseKind.NotThisReport),
            new GearRefusal("u2", GearRefuseKind.NotThere), new GearRefusal("u3", GearRefuseKind.OtherPiece), new GearRefusal("u4", GearRefuseKind.Guarded),
            new GearRefusal("u5", GearRefuseKind.PlanUse, planUse: GearPlanUse.Step("give", "CopperSword")), new GearRefusal("u6", GearRefuseKind.PlanUse, planUse: GearPlanUse.Taken("WoodMiningPick"))
        };
        var evGear = EventRecord.StorageGearAnswerApplied(6, null, gearRef);
        gearRef.Clear();
        Check(Render(evStash) == "stash: Wood 전부 받음 / Bad 거절(이름·값 꼴이 아님), X31 거절(30개 넘음), CopperSword 거절(장비는 gear로), Y 거절(40개 넘음)"
              && Render(evGear) == "gear: x1 거절(꼴이 아님(u번호: keep|share|unused)), u21 거절(20개 넘음), u9 거절(이 보고 번호 아님), u2 거절(그 칸에 없음), u3 거절(다른 조각(내구도가 실을 때보다 높음)), u4 거절(손·고른 손·하나뿐인 도구·정리 운반 — keep만), u5 거절(남은 단계 give CopperSword가 씀 — keep만), u6 거절(이번 계획 take가 꺼낸 WoodMiningPick가 씀 — keep만)"
              && Render(EventRecord.StorageStashApplied(5, null, null)) == "" && Render(EventRecord.StorageGearAnswerApplied(6, null, null)) == ""
              && Render(EventRecord.StorageGearMoveDeferred(new GearMoveDeferredNote(GearDeferKind.PlanUse, "CopperPick", 2, GearPlanUse.Taken("CopperPick")))) == "gear: CopperPick 가방 칸 2 옮김 미룸 — 이번 계획 take가 꺼낸 CopperPick(그 계획이 끝난 뒤 옮김)"
              && GearPlanUse.None.Text == "" && !GearPlanUse.None.Any,
            "9b-A14 stash and gear refusals render the old words from kind · limit · plan use; empty and null lists give no line");

        // the producers hand the values over
        string dep = Src("AIShare.Deposits.cs"), tid = Src("AIShare.Tidy.cs"), bt = Src("AIShare.BagTidy.cs"), un = Src("AIShare.Unused.cs"), sr = Src("AIShare.StoreRoute.cs"), os = Src("AIShare.OwedStore.cs"), pb = Src("AIPlanner.BagTidy.cs");
        Check(dep.Contains("AIShareBases.WordOf(SharedBases(), dbase)") && tid.Contains("AIShareBases.WordOf(SharedBases(), main)")
              && bt.Contains("EventRecord.StorageTidyMoved(item, n, RoleFactAt(where), Tile(where))") && un.Contains("EventRecord.StorageUnusedChestAssigned(c.X, c.Y, t.RoleOf(c.Key))")
              && sr.Contains("var role = row == null ? ChestRoleFact.None : roles.RoleOf(row.Key);") && sr.Contains("EventRecord.StorageDepositOverflow(g, name, pick.X, pick.Y, role)")
              && sr.Contains("internal static ChestTableAge StoreTableAge(") && os.Contains("static OwedTriedChests TriedBaseChests(") && os.Contains("StoreFullChests.Of(r)")
              && pb.Contains("var refused = new List<StashRefusal>();") && !pb.Contains("개 넘음") && !Src("Core/AIUnusedAsk.cs").Contains("r.Refused.Add((")
              && !Regex.IsMatch(dep + tid + bt + un + sr, @"Storage(TidyMoved|DepositNoChest|TidyNoChest|DepositOverflow|UnusedChestAssigned)\([^;]*\.Label\("),
            "9b-A14 the storage producers pass role · base · age · tried · refusal values (no label words)");
    }

    // ---- 9b A12: the steps an event names are values taken then (StepRefFact): a plan step copy or the goal's values
    static void Ev13_Stage9bStepRefs()
    {
        string Render(EventRecord ev) => AIReportEvents.RenderEvent(ev, 0, 0);

        // P-121: PlanStep.CopyOf copies every field (a field added to PlanStep and not to CopyOf fails here), the arrays and Of deep
        var src = new PlanStep("maintain", "CopperMiningPick", 3, "station:Anvil@1,0", keep: 2, slot: 4, mode: "repair", second: "Wood", maxCount: 9, maxOrder: 5)
        {
            Slots = new[] { 3, 1 }, All = true, SlotsInvalid = true, AllInvalid = true, AllGiven = true, CountGiven = true, CountIs = "more", OtherField = true,
            MaxSeconds = 40, By = "craft-K3", FromAbove = true, ChestSkip = ChestSkipNote.Silent, StoreRoute = true, WhereByCode = true, Covered = 2,
            Of = new PlanStep("take", "CopperBar", 6, "base:main") { Covered = 1 },
        };
        var copy = PlanStep.CopyOf(src);
        var missing = new List<string>();
        foreach (var fi in typeof(PlanStep).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            object a = fi.GetValue(src), b = fi.GetValue(copy);
            bool same = fi.FieldType == typeof(int[]) ? ((int[])a).SequenceEqual((int[])b) && !ReferenceEquals(a, b)
                : fi.FieldType == typeof(PlanStep) ? ((PlanStep)a).Text == ((PlanStep)b).Text && ((PlanStep)a).Covered == ((PlanStep)b).Covered && !ReferenceEquals(a, b)
                : Equals(a, b);
            if (!same) missing.Add(fi.Name);
        }
        object def = null;
        var fresh = new PlanStep("gather", "Wood", 1);
        foreach (var fi in typeof(PlanStep).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            if (Equals(fi.GetValue(src), fi.GetValue(fresh)) && fi.Name != "Do") { def = fi.Name; break; }
        Check(missing.Count == 0 && def == null && copy.Text == src.Text,
            $"9b-A12 P-121 CopyOf copies every PlanStep field (missing: {string.Join(",", missing)}; source left at a default: {def})");

        // a plan step reference: the copy taken then; the source changed afterwards and the copy read out changed do not move it
        var take = new PlanStep("smelt", "CopperBar", 6, "station:Furnace@1,2", mode: "take");
        var r = StepRefFact.Of(take);
        string before = r.Text;
        take.Count = 1; take.Where = "station:Furnace@9,9"; take.Mode = "put";
        var readOut = r.Step; readOut.Count = 99;
        Check(before == "smelt CopperBar 6 station:Furnace@1,2 mode=take" && r.Text == before && r.Kind == StepRefKind.Plan && r.Step.Count == 6
              && StepRefFact.Of((PlanStep)null).IsNone && StepRefFact.None.Text == "",
            "9b-A12 a plan step reference keeps the step as it was (source and read-out copy changed afterwards): " + r.Text);

        // a goal reference: the goal's values then; the display drawn from them (the slots copied in and out)
        var slots = new[] { 2, 5 };
        var g = SR.Goal(GoalKind.Maintenance, "CopperMiningPick", 1, mode: "repair", slots: slots);
        slots[0] = 9; g.slots[1] = 7;
        Check(StepRefFact.Of(g).Text == "장비 정비 repair 2개 · slots=2,5 · item=CopperMiningPick" && StepRefFact.Of(g).Kind == StepRefKind.Goal
              && SR.GoalRef(GoalKind.Smelt, null, 0, mode: "take", where: "station:Furnace@1,2").Text == "자동 가공 꺼내기 — station:Furnace@1,2에서 결과물 나온 것과 가공 중인 것 전부 꺼내기(기지 공용; 덜 됐으면 곁에서 기다림)"
              && SR.GoalRef(GoalKind.Place, null, 2, where: "base:main").Text == "None을(를) base:main에 놓기 2개",
            "9b-A12 a goal reference draws the goal's words from the values kept (slots copied, no item: None as before)");

        // events made from plan steps: the steps changed or the plan reordered after the event leave its line as it was
        var gatherA = new PlanStep("gather", "CopperOre", 10);
        var reduced = new PlanStep("gather", "CopperOre", 7);
        var put = new PlanStep("smelt", "CopperBar", 3, "station:Furnace@1,2", mode: "put");
        var k3 = EventRecord.CraftK3Credited(9, new List<K3CreditEntry>
        {
            new K3CreditEntry(K3CreditKind.GatherReduce, StepRefFact.Of(gatherA), StepRefFact.Of(reduced), "CopperOre", 3, "", false),
            new K3CreditEntry(K3CreditKind.PutSkip, StepRefFact.Of(put), StepRefFact.None, "CopperBar", 3, "station:Furnace@1,2", false),
        }, "llm:a#4");
        var moved = new PlanStep("craft", "CopperWorkbench", 1);
        var takeB = new PlanStep("smelt", "CopperBar", 6, "station:Furnace@1,2", mode: "take");
        var adj = EventRecord.CraftSmeltOverlapAdjusted(new SmeltOverlapAdjustEntry(SmeltOverlapAdjustKind.MovedAfterTake, StepRefFact.Of(moved), StepRefFact.Of(takeB), "", 0, 0), 20);
        var plan = new List<PlanStep> { put, new PlanStep("store", "CopperBar", 0) };
        var pick = EventRecord.CraftSharePickupInserted("station:Furnace@1,2", "CopperBar", StepRefFact.List(plan), "llm:a#8");
        var defer = EventRecord.CraftSmeltDefer("station:Furnace@1,2", "CopperBar", 90f, SmeltDeferWhyKind.OnlyStores, StepRefFact.List(new[] { plan[1] }), StepRefFact.List(plan), false, -1f, null, "llm:a#9");
        var siHit = new SiHit { Kind = "Furnace", BaseId = "main" };
        var station = new PlanStep("craft", "Furnace", 1);
        siHit.Removed.Add(StepRefFact.Of(station)); siHit.ClaimMembers.Add("Grok");
        var siP = new SiPending(); siP.Hits.Add(siHit);
        var si = EventRecord.CraftStationIntentTaken(SiEventSnap.From(siP), 22);
        var lines = new[] { Render(k3), Render(adj), Render(pick), Render(defer), Render(si) };
        gatherA.Count = 1; reduced.Count = 0; put.Count = 30; moved.Item = "Torch"; takeB.Count = 2; plan.Reverse(); plan[0].Item = "TinBar"; station.Item = "Anvil";
        siHit.Removed.Clear();
        var again = new[] { Render(k3), Render(adj), Render(pick), Render(defer), Render(si) };
        Check(lines.SequenceEqual(again)
              && lines[0] == "위쪽 답(보고 #9)의 앞 단계 중 그 보고 뒤에 코드가 이미 한 것은 건너뜀: gather CopperOre 10 → gather CopperOre 7(기다리는 중 채집으로 캔 것 중 아직 쓸 수 있는 3개를 뺌); smelt CopperBar 3 station:Furnace@1,2 mode=put(코드가 이미 station:Furnace@1,2에 CopperBar 3개분을 넣음)"
              && lines[1] == "답의 'craft CopperWorkbench 1'는 'smelt CopperBar 6 station:Furnace@1,2 mode=take'의 결과물을 쓰는데 지금 모자라 꺼내기 바로 뒤로 옮김"
              && lines[2] == "station:Furnace@1,2의 내 CopperBar 몫은 남이 공용 상자로 옮겨 둠 — 상자에서 꺼내는 단계를 넣음(smelt CopperBar 3 station:Furnace@1,2 mode=put, store CopperBar)"
              && lines[4] == "시설 단계 뺌: craft Furnace 1(Grok 먼저 맡음)",
            "9b-A12 events from plan steps (K3 credit, overlap move, share pickup, defer, station intent) keep their lines after the steps change: " + string.Join(" | ", again));

        // goal events: the goal changed after the event (count, item) leaves the line as it was
        var gatherGoal = SR.Goal(GoalKind.Gather, "Wood", 20, "나무");
        var cc = EventRecord.PlanStepCountChanged(StepRefFact.Of(gatherGoal), 10, 20, 4, "llm:a#8", 8, 119, 7);
        var hostSet = EventRecord.OrderHostGoalSet(4, StepRefFact.Of(SR.Goal(GoalKind.Craft, "CopperHelm", 1, "구리 투구")), 115, 7);
        Check(Render(cc) == "위쪽 LLM이 단계 수량을 바꿈: 10 → 20 (나무(Wood) 20개 모으기, 확보 4)" && Render(hostSet) == "호스트가 목표를 줌(구리 투구(CopperHelm) 1개 만들기)"
              && cc.Subject.StepRef.Kind == StepRefKind.Goal && cc.Subject.StepRef.Goal.count == 20,
            "9b-A12 goal events keep the goal's values (kind, item, count) and draw the words from them");
    }

    static void Ev12_Stage8cC2()
    {
        string Render(EventRecord ev) => AIReportEvents.RenderEvent(ev, 0, 0);

        // 1. All 21 CraftSmeltEventKind golden checks (including F1/F3/F4 V1, 3 prefix removals, multi-branch, surrogate-safe trim)
        string longWhy = new string('가', 59) + "\uD83D\uDD25끝";
        Check(Render(EventRecord.CraftK1PutBack(new CraftK1PutBackPayload(SR.Ref("gather Wood 10"), K1PutBackKind.BudgetExceeded, elapsedSec: 94.6d, leftAtStartSec: 29.5d), "llm:a#1"))
              == "먼저 하던 뒤 단계 'gather Wood 10'가 오래 걸려(95초째 진행 중(시작 때 남은 가공 30초)) 원래 차례로 되돌리고 꺼내기로 돌아옴"
              && Render(EventRecord.CraftK1PutBack(new CraftK1PutBackPayload(SR.Ref("gather Wood 10"), K1PutBackKind.StepEnded, detail: longWhy, orphaned: true), "llm:a#1"))
              == $"먼저 하던 뒤 단계 'gather Wood 10'가 막혀({new string('가', 59)}…) 원래 차례로 되돌리고 꺼내기로 돌아옴",
            "8c-C2 Craft #21 CraftK1PutBack budget/blocked + 60-char surrogate-safe truncation golden");

        Check(Render(EventRecord.CraftK1MovedAhead(85, SR.Ref("gather Wood 10"), "llm:a#1"))
              == "제련(남은 약 85초)을 기다리는 동안 뒤 단계 'gather Wood 10'를 먼저 함(코드 판단). 끝나면 꺼내기로 돌아감",
            "8c-C2 Craft #22 CraftK1MovedAhead golden");

        Check(Render(EventRecord.CraftK3StartGather(2, 4, SR.Ref("craft CopperHelm 1"), "CopperOre", 6, true, 10, -5, 240, "llm:a#2"))
              == "계획 2/4단계 'craft CopperHelm 1'이(가) 재료가 모자라 막힘. 위쪽 답을 기다리는 동안 모자란 원료 CopperOre 6개를 직접 캐러 감(기다리는 중 채집: 보이는 CopperOre (10,-5), 최대 240초). 끝나도 막힌 단계는 다시 하지 않고 답을 기다림"
              && Render(EventRecord.CraftK3StartGather(2, 4, SR.Ref("craft CopperHelm 1"), "CopperOre", 6, false, 10, -5, 240, "llm:a#2"))
              == "계획 2/4단계 'craft CopperHelm 1'이(가) 재료가 모자라 막힘. 위쪽 답을 기다리는 동안 모자란 원료 CopperOre 6개를 직접 캐러 감(기다리는 중 채집: 기억한 CopperOre (10,-5), 최대 240초). 끝나도 막힌 단계는 다시 하지 않고 답을 기다림",
            "8c-C2 Craft #23 CraftK3StartGather F3 seen/remembered branches golden");

        Check(Render(EventRecord.CraftK3GatherEnded(SR.Ref("gather CopperOre 6"), true, "llm:a#2"))
              == "막힌 동안 원료 캐기 'gather CopperOre 6' 끝(끝냄): 막힌 단계는 다시 하지 않고 답을 기다림"
              && Render(EventRecord.CraftK3GatherEnded(SR.Ref("gather CopperOre 6"), false, "llm:a#2"))
              == "막힌 동안 원료 캐기 'gather CopperOre 6' 끝(끝내지 못함): 막힌 단계는 다시 하지 않고 답을 기다림",
            "8c-C2 Craft #24 CraftK3GatherEnded done/not-done golden");

        var k3Entries = new List<K3CreditEntry>
        {
            new K3CreditEntry(K3CreditKind.GatherSkip, SR.Ref("gather CopperOre 3"), StepRefFact.None, "CopperOre", 3, "", false),
            new K3CreditEntry(K3CreditKind.GatherSkip, SR.Ref("gather CopperOre 3"), StepRefFact.None, "CopperOre", 3, "", true),
            new K3CreditEntry(K3CreditKind.GatherReduce, SR.Ref("gather CopperOre 10"), SR.Ref("gather CopperOre 7"), "CopperOre", 3, "", false),
            new K3CreditEntry(K3CreditKind.PutSkip, SR.Ref("smelt CopperBar 3 mode=put"), StepRefFact.None, "CopperBar", 3, "station:Furnace@1,2", false)
        };
        var evK3Cred = EventRecord.CraftK3Credited(9, k3Entries, "llm:a#4");
        string expectedK3 = "위쪽 답(보고 #9)의 앞 단계 중 그 보고 뒤에 코드가 이미 한 것은 건너뜀: "
            + "gather CopperOre 3(기다리는 중 채집으로 이미 CopperOre 3개를 캠); "
            + "gather CopperOre 3(기다리는 중 채집으로 이미 CopperOre 3개를 캠, 넣는 중인 코드 넣기가 이어짐); "
            + "gather CopperOre 10 → gather CopperOre 7(기다리는 중 채집으로 캔 것 중 아직 쓸 수 있는 3개를 뺌); "
            + "smelt CopperBar 3 mode=put(코드가 이미 station:Furnace@1,2에 CopperBar 3개분을 넣음)";
        Check(evK3Cred.AnswerReport == 9 && evK3Cred.CauseId == "llm:a#4"
              && Render(evK3Cred) == expectedK3
              && Render(evK3Cred) == K3SinceRule.EventText(9, k3Entries),
            "8c-C2 Craft #25 CraftK3Credited F4 V1 GatherSkip/inflight/GatherReduce(usable)/PutSkip golden + single source");

        // F4 real K3SinceRule.Credit with distinct gathered=5 vs usable=3 (BagAt=10, bagNow=13 => usable=3)
        var k3SinceSkip = new K3Since { Source = "llm:a#4", Report = 9, Raw = "CopperOre", Gathered = 5, BagAt = 10 };
        var k3CreditSkip = K3SinceRule.Credit(k3SinceSkip, new List<PlanStep> { new PlanStep("gather", "CopperOre", 3) { CountIs = "more" }, new PlanStep("craft", "CopperHelm", 1) }, 9, "llm:a#4", bagNow: 13);
        var k3SinceRed = new K3Since { Source = "llm:a#4", Report = 9, Raw = "CopperOre", Gathered = 5, BagAt = 10 };
        var k3CreditRed = K3SinceRule.Credit(k3SinceRed, new List<PlanStep> { new PlanStep("gather", "CopperOre", 10) { CountIs = "more" }, new PlanStep("craft", "CopperHelm", 1) }, 9, "llm:a#4", bagNow: 13);
        Check(k3CreditSkip.Skip == 1 && k3CreditSkip.Entries.Count == 1
              && Render(EventRecord.CraftK3Credited(9, k3CreditSkip.Entries, "llm:a#4"))
              == "위쪽 답(보고 #9)의 앞 단계 중 그 보고 뒤에 코드가 이미 한 것은 건너뜀: gather CopperOre 3 count_is=more(기다리는 중 채집으로 이미 CopperOre 5개를 캠)"
              && k3CreditRed.Skip == 0 && k3CreditRed.Reduced != null && k3CreditRed.Reduced.Count == 7 && k3CreditRed.Entries.Count == 1
              && Render(EventRecord.CraftK3Credited(9, k3CreditRed.Entries, "llm:a#4"))
              == "위쪽 답(보고 #9)의 앞 단계 중 그 보고 뒤에 코드가 이미 한 것은 건너뜀: gather CopperOre 10 count_is=more → gather CopperOre 7 count_is=more(기다리는 중 채집으로 캔 것 중 아직 쓸 수 있는 3개를 뺌)",
            "8c-C2 Craft #25 F4 real K3SinceRule.Credit distinguishes gathered=5 (GatherSkip) vs usable=3 (GatherReduce)");

        var canDoCosts = new List<(string, int)> { ("CopperBar", 6), ("Wood", 2) };
        var canDoList = new List<SmeltWaitCanDoItem> { new SmeltWaitCanDoItem("craft", "CopperHelm", 1, canDoCosts) };
        var evWaitFail = EventRecord.CraftSmeltWaitInfo(1, "CopperBar", 70f, 10, 7f, 0, false, null, 11);
        var evWaitZero = EventRecord.CraftSmeltWaitInfo(1, "CopperBar", 70f, 10, 7f, 4, true, new List<SmeltWaitCanDoItem>(), 11);
        var evWaitOk = EventRecord.CraftSmeltWaitInfo(1, "CopperBar", 70f, 10, 7f, 10, true, canDoList, 11);
        Check(evWaitFail.AnswerReport == 11
              && Render(evWaitFail) == "받은 계획: 2단계 'smelt take CopperBar'에서 약 70초 시설 곁에서 기다리게 됨(CopperBar 10개, 1개 7초)."
              && Render(evWaitZero) == "받은 계획: 2단계 'smelt take CopperBar'에서 약 70초 시설 곁에서 기다리게 됨(CopperBar 10개, 1개 7초). 지금 할 수 있는 일: 가방 CopperBar 4 — 뒤 단계 가운데 지금 할 수 있는 것 없음."
              && Render(evWaitOk) == "받은 계획: 2단계 'smelt take CopperBar'에서 약 70초 시설 곁에서 기다리게 됨(CopperBar 10개, 1개 7초). 지금 할 수 있는 일: 가방 CopperBar 10 — 앞 단계부터 차례로 한 가방에서 셈: craft CopperHelm 1 가능(CopperBar 6, Wood 2).",
            "8c-C2 Craft #26 SmeltWaitInfo CanDoReadOk=false vs 0 doable vs sequential deduction golden");

        var evAllCred = EventRecord.CraftSmeltAllCredited(15, "llm:a#5");
        Check(evAllCred.AnswerReport == 15 && evAllCred.CauseId == "llm:a#5"
              && Render(evAllCred) == SmeltOverlap.AllCreditedEvent,
            "8c-C2 Craft #27 SmeltAllCredited golden + single source");

        var insSteps = SR.Refs("take CopperOre 6 chest:1,2", "smelt CopperBar 6 mode=put");
        var insWhys = new List<PlanInsertWhy> { new PlanInsertWhy(new[] { PlanInsertWhyPart.Chest("1,2", 6) }), new PlanInsertWhy(new[] { PlanInsertWhyPart.Smelt("CopperOre", 6, "station:Furnace@1,2", 30f) }) };
        Check(Render(EventRecord.CraftMaterialsInserted(insSteps, insWhys, 16, "llm:a#6"))
              == "계획에 준비 단계 2개를 넣음: take CopperOre 6 chest:1,2 → smelt CopperBar 6 mode=put (상자 chest:1,2에서 6개; CopperOre 6개로, station:Furnace@1,2, 굽는 데 약 30초)"
              && Render(EventRecord.CraftMaterialsInserted(insSteps, null, 0, "llm:a#6"))
              == "계획에 준비 단계 2개를 넣음: take CopperOre 6 chest:1,2 → smelt CopperBar 6 mode=put",
            "8c-C2 Craft #28/#31 MaterialsInserted with/without whys golden");

        var noRouteList = new List<PlanNoWayChest> { new PlanNoWayChest(31, 16, "CopperBar", 5) };
        Check(Render(EventRecord.CraftMaterialsNoRoute(false, noRouteList, StepRefFact.None, 16, "llm:a#6"))
              == $"{AIStockScope.NoWayMark}에서도 꺼내러 감(길 있는 상자 뒤): {AIStockScope.NoWayMark} (31,16)에 CopperBar 5."
              && Render(EventRecord.CraftMaterialsNoRoute(true, noRouteList, SR.Ref("craft CopperHelm 1"), 0, "llm:a#6"))
              == $"재료를 {AIStockScope.NoWayMark}에서도 꺼내러 감 — 길 있는 상자 뒤: {AIStockScope.NoWayMark} (31,16)에 CopperBar 5(craft CopperHelm 1)",
            "8c-C2 Craft #29/#30 MaterialsNoRoute InC5 false/true golden");

        var coveredStep = new PlanStep("take", "CopperBar", 6, "base:main") { Covered = 4 };
        var coveredFullStep = new PlanStep("take", "CopperBar", 6, "base:main") { Covered = 6 };
        Check(Render(EventRecord.CraftMaterialsCoveredRest(2, 4, StepRefFact.Of(coveredStep), 4, 2, "llm:a#6"))
              == AIPlanMaterials.CoveredRestText(2, 4, coveredStep)
              && Render(EventRecord.CraftMaterialsCoveredPass(2, 4, StepRefFact.Of(coveredFullStep), "CopperBar", 6, 8, "llm:a#6"))
              == AIPlanMaterials.CoveredPassText(2, 4, coveredFullStep, 8),
            "8c-C2 Craft #32/#33 MaterialsCoveredRest & CoveredPass single-source parity");

        Check(Render(EventRecord.CraftSmeltTakeEmpty(SR.Ref("smelt take CopperBar"), false, null, null, "llm:a#7"))
              == $"smelt take CopperBar 빈손 꺼내기 — 완료 아님. 뒤 단계 재료는 가방·{AIStockScope.NearCraftLabel}로 충분해 넘어감"
              && Render(EventRecord.CraftSmeltTakeEmpty(SR.Ref("smelt take CopperBar"), true, insSteps, insWhys, "llm:a#7"))
              == "smelt take CopperBar 빈손 꺼내기 — 완료 아님. 계획에 준비 단계 2개를 넣음: take CopperOre 6 chest:1,2 → smelt CopperBar 6 mode=put (상자 chest:1,2에서 6개; CopperOre 6개로, station:Furnace@1,2, 굽는 데 약 30초)(그 결과물을 쓰는 단계 앞)",
            "8c-C2 Craft #39 SmeltTakeEmpty Enough/Inserted golden (smelt_take_empty: removed)");

        var pickupSteps = SR.Refs("take CopperBar 4 chest:1,2", "take CopperBar 2 chest:3,4");
        Check(Render(EventRecord.CraftSharePickupInserted("station:Furnace@1,2", "CopperBar", pickupSteps, "llm:a#8"))
              == "station:Furnace@1,2의 내 CopperBar 몫은 남이 공용 상자로 옮겨 둠 — 상자에서 꺼내는 단계를 넣음(take CopperBar 4 chest:1,2, take CopperBar 2 chest:3,4)",
            "8c-C2 Craft #40 SharePickupInserted golden (share_pickup: removed)");

        var deferUsers = SR.Refs("store CopperBar");
        var deferSteps = SR.Refs("smelt take CopperBar", "store CopperBar");
        var aheadList = new List<(string Member, int Count)> { ("Grok", 10), ("Gemini", 4) };
        var evDeferNo = EventRecord.CraftSmeltDefer("station:Furnace@1,2", "CopperBar", 90f, SmeltDeferWhyKind.NoUsers, null, SR.Refs("smelt take CopperBar"), false, -1f, null, "llm:a#9");
        var evDeferStore = EventRecord.CraftSmeltDefer("station:Furnace@1,2", "CopperBar", 90f, SmeltDeferWhyKind.OnlyStores, deferUsers, deferSteps, true, 120f, aheadList, "llm:a#9");
        Check(Render(evDeferNo) == DeferRule.EventText("station:Furnace@1,2", "CopperBar", 90f, "뒤 단계가 결과물을 쓰지 않음", "smelt take CopperBar", new SmeltWaitEst { W = -1f, Model = SmeltOverlap.Unknown }, "")
              && Render(evDeferStore) == DeferRule.EventText("station:Furnace@1,2", "CopperBar", 90f, "뒤 단계는 'store CopperBar'뿐이라 결과물을 쓰지 않음", "smelt take CopperBar → store CopperBar", new SmeltWaitEst { W = 120f, Model = SmeltOverlap.QueueEnd }, "같은 시설에 Grok 10개분·Gemini 4개분이 더 들어올 계획"),
            "8c-C2 Craft #41 SmeltDefer NoUsers/OnlyStores + BackKnown + Ahead golden & DeferRule.EventText single source");

        Check(Render(EventRecord.CraftSmeltOverlapLimit("station:Furnace@-3,0", "CopperBar", aheadList, 265f, "llm:a#9"))
              == SmeltOverlap.LimitEvent("station:Furnace@-3,0", "CopperBar", "같은 시설에 Grok 10개분·Gemini 4개분이 더 들어올 계획", 265f)
              && Render(EventRecord.CraftSmeltOverlapLimit("station:Furnace@-3,0", "CopperBar", null, 265f, "llm:a#9"))
              == SmeltOverlap.LimitEvent("station:Furnace@-3,0", "CopperBar", "", 265f)
              && Render(EventRecord.CraftSmeltOverlapAtTake(3, "station:Furnace@-3,0", "CopperBar", 110f, "llm:a#9"))
              == SmeltOverlap.AtTakeEvent(3, "station:Furnace@-3,0", "CopperBar", 110f),
            "8c-C2 Craft #42/#43 SmeltOverlapLimit & AtTake golden");

        var adjMove = new SmeltOverlapAdjustEntry(SmeltOverlapAdjustKind.MovedAfterTake, SR.Ref("craft CopperWorkbench 1"), SR.Ref("smelt take CopperBar"), "", 0, 0);
        var adjSkip = new SmeltOverlapAdjustEntry(SmeltOverlapAdjustKind.PutSkipped, SR.Ref("smelt CopperBar 12 mode=put"), StepRefFact.None, "CopperBar", 12, 0);
        var adjRed = new SmeltOverlapAdjustEntry(SmeltOverlapAdjustKind.PutReduced, SR.Ref("smelt CopperBar 18 mode=put"), StepRefFact.None, "CopperBar", 12, 6);
        Check(Render(EventRecord.CraftSmeltOverlapAdjusted(adjMove, 20))
              == "답의 'craft CopperWorkbench 1'는 'smelt take CopperBar'의 결과물을 쓰는데 지금 모자라 꺼내기 바로 뒤로 옮김"
              && Render(EventRecord.CraftSmeltOverlapAdjusted(adjSkip, 20))
              == "답의 'smelt CopperBar 12 mode=put'는 이 계획이 이미 넣은 CopperBar 12개분이라 건너뜀"
              && Render(EventRecord.CraftSmeltOverlapAdjusted(adjRed, 20))
              == "답의 'smelt CopperBar 18 mode=put'에서 이 계획이 이미 넣은 CopperBar 12개분을 빼 6개분으로 줄임",
            "8c-C2 Craft #44 SmeltOverlapAdjusted all 3 branches match 15724823a full golden literals");

        var afterG3 = new SmeltOverlapAfterSetEntry(SmeltOverlapAfterSetKind.ExtraPutBetween, 2, 1, 5, SR.Ref("smelt CopperBar 5 mode=put"));
        var afterG4 = new SmeltOverlapAfterSetEntry(SmeltOverlapAfterSetKind.UnboundedBeforeTake, 3, 1, 5, SR.Ref("explore"));
        Check(Render(EventRecord.CraftSmeltOverlapAfterSet(afterG3, 21))
              == "계획 2단계 'smelt CopperBar 5 mode=put'가 1단계 넣기와 5단계 꺼내기 사이에 같은 시설 넣기로 또 있어 꺼내기 기다림이 늘 수 있음(기다림이 늘면 다시 알림)"
              && Render(EventRecord.CraftSmeltOverlapAfterSet(afterG4, 21))
              == "계획 5단계 꺼내기 앞에 끝이 정해지지 않은 단계 'explore'가 있어 돌아오는 때는 네가 정함(step.stop/set). 다 구워지면 smelt_ready가 옴",
            "8c-C2 Craft #45 SmeltOverlapAfterSet G3 F1 + G4 unchanged golden");

        var siPending = new SiPending { AllDropped = true };
        var siHit = new SiHit { Kind = "Furnace", BaseId = "main" };
        siHit.Removed.Add(SR.Ref("craft Furnace 1"));
        siHit.Reduced.Add(new SiReduced(SR.Ref("place Furnace 2"), 1));
        siHit.NewAt.Add("@1,2");
        siHit.ClaimMembers.Add("Grok");
        siPending.Hits.Add(siHit);
        var siSnap = SiEventSnap.From(siPending);
        Check(Render(EventRecord.CraftStationIntentTaken(siSnap, 22)) == StationIntentRules.EventText(siPending)
              && Render(EventRecord.CraftStationIntentTaken(siSnap, 22)) == "시설 단계 뺌: craft Furnace 1·'place Furnace 2'를 1개로(보고 뒤 기지에 생김, Grok 먼저 맡음) — 계획 받지 않음",
            "8c-C2 Craft #46 StationIntentTaken golden + single source");

        Check(Render(EventRecord.CraftSharePickupShort("CopperBar", 5, 2))
              == SmeltOrderBack.PickupShortText("CopperBar", 5, 2)
              && Render(EventRecord.CraftSharePickupShort("CopperBar", 5, 2))
              == "상자에서 내 몫 CopperBar 5개 중 2개만 있었음(나머지는 공용으로 풂)",
            "8c-C2 Craft #68 SharePickupShort golden (share_pickup: removed) + single source");

        var evDepLeft = EventRecord.CraftSmeltShareDepositLeft("station:Furnace@1,2", "CopperBar", 4, 2, "llm:a#10");
        Check(evDepLeft.CauseId == "llm:a#10"
              && Render(evDepLeft) == "station:Furnace@1,2의 CopperBar 4개(남의 계획 몫·남는 것)는 넣을 공용 상자가 없어 시설에 둠(내 몫 2개만 꺼냄)",
            "8c-C2 Craft #75 SmeltShareDepositLeft golden (share_deposit: removed)");

        // 2. Deep defensive copy: Take -> capture all 9 full lines & seqs -> mutate outer & inner sources -> Lost -> Take
        var q = new EventQueue();
        q.Add(evK3Cred);
        q.Add(evWaitOk);
        q.Add(EventRecord.CraftMaterialsInserted(insSteps, insWhys, 16, "llm:a#6"));
        q.Add(EventRecord.CraftMaterialsNoRoute(true, noRouteList, SR.Ref("craft CopperHelm 1"), 0, "llm:a#6"));
        q.Add(EventRecord.CraftSmeltTakeEmpty(SR.Ref("smelt take CopperBar"), true, insSteps, insWhys, "llm:a#7"));
        q.Add(EventRecord.CraftSharePickupInserted("station:Furnace@1,2", "CopperBar", pickupSteps, "llm:a#8"));
        q.Add(evDeferStore);
        q.Add(EventRecord.CraftSmeltOverlapLimit("station:Furnace@-3,0", "CopperBar", aheadList, 265f, "llm:a#9"));
        q.Add(EventRecord.CraftStationIntentTaken(siSnap, 22));

        string[] expected9 =
        {
            expectedK3,
            "받은 계획: 2단계 'smelt take CopperBar'에서 약 70초 시설 곁에서 기다리게 됨(CopperBar 10개, 1개 7초). 지금 할 수 있는 일: 가방 CopperBar 10 — 앞 단계부터 차례로 한 가방에서 셈: craft CopperHelm 1 가능(CopperBar 6, Wood 2).",
            "계획에 준비 단계 2개를 넣음: take CopperOre 6 chest:1,2 → smelt CopperBar 6 mode=put (상자 chest:1,2에서 6개; CopperOre 6개로, station:Furnace@1,2, 굽는 데 약 30초)",
            $"재료를 {AIStockScope.NoWayMark}에서도 꺼내러 감 — 길 있는 상자 뒤: {AIStockScope.NoWayMark} (31,16)에 CopperBar 5(craft CopperHelm 1)",
            "smelt take CopperBar 빈손 꺼내기 — 완료 아님. 계획에 준비 단계 2개를 넣음: take CopperOre 6 chest:1,2 → smelt CopperBar 6 mode=put (상자 chest:1,2에서 6개; CopperOre 6개로, station:Furnace@1,2, 굽는 데 약 30초)(그 결과물을 쓰는 단계 앞)",
            "station:Furnace@1,2의 내 CopperBar 몫은 남이 공용 상자로 옮겨 둠 — 상자에서 꺼내는 단계를 넣음(take CopperBar 4 chest:1,2, take CopperBar 2 chest:3,4)",
            "station:Furnace@1,2 CopperBar 꺼내기를 미룸(약 90초 남음, 뒤 단계는 'store CopperBar'뿐이라 결과물을 쓰지 않음). 미룬 단계: smelt take CopperBar → store CopperBar. 지금 다시 꺼내러 가면 곁에서 약 120초 섬(같은 시설에 Grok 10개분·Gemini 4개분이 더 들어올 계획). 다 구워지면 smelt_ready로 알림. 바로 꺼내려면 set에 smelt take를 다시 넣음",
            "station:Furnace@-3,0 CopperBar: 같은 시설에 Grok 10개분·Gemini 4개분이 더 들어올 계획 — 예상 기다림 약 265초(코드 어림; 다시 묻는 한도라 따로 묻지 않음)",
            "시설 단계 뺌: craft Furnace 1·'place Furnace 2'를 1개로(보고 뒤 기지에 생김, Grok 먼저 맡음) — 계획 받지 않음"
        };

        var taken1 = q.Take();
        var firstSeqs = taken1.Select(e => e.Seq).ToList();
        var snap1 = new ReportEventsFacts(taken1, q.LatestResultSeq, 0);
        var firstLines = RenderLines(snap1);
        string bridge1 = AIReportEvents.BridgeJson(snap1, null, Esc);

        // Mutate every outer and nested source collection after the first Take
        k3Entries.Clear();
        canDoCosts.Clear();
        canDoList.Clear();
        insSteps.Clear();
        insWhys.Clear();
        noRouteList.Clear();
        pickupSteps.Clear();
        deferUsers.Clear();
        deferSteps.Clear();
        aheadList.Clear();
        siHit.Removed.Clear();
        siHit.Reduced.Clear();
        siHit.ClaimMembers.Clear();
        siPending.Hits.Clear();

        q.Lost();
        var taken2 = q.Take();
        var secondSeqs = taken2.Select(e => e.Seq).ToList();
        var snap2 = new ReportEventsFacts(taken2, q.LatestResultSeq, 0);
        var secondLines = RenderLines(snap2);
        string bridge2 = AIReportEvents.BridgeJson(snap2, null, Esc);
        Check(firstLines.Count == 9 && firstLines.SequenceEqual(expected9)
              && secondLines.Count == 9 && secondLines.SequenceEqual(firstLines)
              && secondSeqs.SequenceEqual(firstSeqs) && bridge1 == bridge2,
            "8c-C2 deep defensive copy preserves all 9 Craft full lines, order, and Seq across Take -> Mutate(outer+inner) -> Lost -> Take");

        // 3. K4 / G8: CraftSmeltEvent + all 5 new EventKinds non-empty render, final EventKind count == 12, Watching x force 4 combinations
        EventRecord[] fiveNewKinds =
        {
            EventRecord.StorageStashPlanRefused(1),
            EventRecord.CraftSmeltAllCredited(1, "llm:a#1"),
            EventRecord.BaseWorldDigFillNoBlock(1, 2, DigFillWhyKind.Other, "x"),
            EventRecord.CombatBossFled("Glurch"),
            EventRecord.ShareClaimsReleased(new ShareClaimsReleasedNote("Claude", "llm:a#1", 10, new[] { ("Wood", 5) }))
        };
        Check(fiveNewKinds.All(e => !string.IsNullOrEmpty(Render(e)))
              && fiveNewKinds.Select(e => e.Kind).Distinct().Count() == 5
              && Enum.GetValues(typeof(EventKind)).Length == 12
              && AIPlanRules.EventKept(true, true)
              && AIPlanRules.EventKept(true, false)
              && AIPlanRules.EventKept(false, true)
              && !AIPlanRules.EventKept(false, false),
            "8c-C2 K4/G8 all 5 new EventKinds render non-empty, EventKind count is 12 (no LegacyNote), and Watching x force 4 combinations hold");

        // 4. Legacy adapter removal, empty-take prefix omission in CraftScript, and #75 force:false wiring check
        string evSrc = Src("AIPlanner.Events.cs");
        string smeltSrc = Src("AISmelt.cs");
        string craftScriptSrc = Src("AIBrain.CraftScript.cs");
        Check(!evSrc.Contains("AddEvent(")
              && smeltSrc.Contains("EventRecord.CraftSmeltShareDepositLeft(k.key, output, t.Split.Deposit, t.Split.Mine, g.source), force: false")
              && !craftScriptSrc.Contains("AISmeltRules.TakeEmptyHead")
              && craftScriptSrc.Contains("why += \" · \" + emptyText;"),
            "8c-C2 AIPlanner.AddEvent deleted, AISmelt #75 passes force:false, and AIBrain.CraftScript appends emptyText without TakeEmptyHead");
    }

    static void Ev16_Stage9bB1FailRefs()
    {
        const string furnace = "station:Furnace@3,-7";
        string wk = AIFacilityNoPath.WorkKey("smelt.put", "CopperBar", "", furnace);
        var liveWork = new Dictionary<string, FacilityNoPathRef>(StringComparer.Ordinal)
        {
            [wk] = new FacilityNoPathRef { WorkKey = wk, Where = furnace, Way = (42, 3, -7), ActId = 301 }
        };
        var liveSnap = new ReportFailRefSnapshot(null, liveWork, new List<(int id, int x, int y)> { (42, 3, -7) });
        var releasedSnap = new ReportFailRefSnapshot(null, liveWork, new List<(int id, int x, int y)>());

        StepResult MakeBlocked(long actId, bool liveFollowUp, string step) => AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Step = step, Source = "llm:claude#1", GoalDo = "smelt",
            Detail = liveFollowUp ? "선택한 시설로 가지 못함" : "가공 시설 접근: 길 없음",
            At = 100f, Unix = 1000, DoneN = -1, GroundCut = -1, HeldCut = -1,
            HasFacilityAccessBlock = true,
            DirectFailActId = liveFollowUp ? 0 : actId,
            LiveNoPath = liveFollowUp ? new FacilityNoPathRef { WorkKey = wk, Where = furnace, Way = (42, 3, -7), ActId = actId } : default,
        });

        var q = new EventQueue();
        var rLive = MakeBlocked(301, true, "smelt CopperBar 1 station:Furnace@3,-7 mode=put"); rLive.TimelineSeq = 1;
        var rSecond = MakeBlocked(302, false, "smelt CopperBar 1 station:Furnace@3,-7 mode=put"); rSecond.TimelineSeq = 2;
        q.Add(EventRecord.FromStepResult(rLive));
        q.Add(EventRecord.FromStepResult(rSecond));
        var taken = q.Take();
        // First event is pushed back (detailed=true -> EventLine(true)); second is latestResultEventSeq (detailed=false -> EventLine(false))
        var snapLive = new ReportEventsFacts(taken, q.LatestResultSeq, 0, null, liveSnap);
        var renderedLive = RenderLines(snapLive);
        var fzLive = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = 1005, NowT = 105f, Events = snapLive, Goal = new GoalFacts { Unix = 1005, NowT = 105f }, Esc = Esc });
        var docGoalLive = JsonDocument.Parse(AIReportGoal.BridgeJson(new GoalFacts { Unix = 1005, NowT = 105f }, Esc, fzLive.Exposure)).RootElement;
        var shownRefsLive = docGoalLive.GetProperty("shown_fail_refs").EnumerateArray().Select(x => x.GetProperty("id").GetInt64()).ToArray();

        var snapRel = new ReportEventsFacts(taken, q.LatestResultSeq, 0, null, releasedSnap);
        var renderedRel = RenderLines(snapRel);
        var fzRel = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = 1005, NowT = 105f, Events = snapRel, Goal = new GoalFacts { Unix = 1005, NowT = 105f }, Esc = Esc });
        var docGoalRel = JsonDocument.Parse(AIReportGoal.BridgeJson(new GoalFacts { Unix = 1005, NowT = 105f }, Esc, fzRel.Exposure)).RootElement;
        var shownRefsRel = docGoalRel.GetProperty("shown_fail_refs").EnumerateArray().Select(x => x.GetProperty("id").GetInt64()).ToArray();

        Check(AIReportEvents.BridgeJson(snapLive, null, Esc) == "{\"v\":2,\"chat\":[]}"
            && renderedLive[0].Contains(AIFacilityNoPath.StillLiveLine) && !renderedLive[1].Contains("가공 시설 접근")
            && !renderedRel[0].Contains(AIFacilityNoPath.StillLiveLine)
            && shownRefsLive.Contains(301L) && !shownRefsRel.Contains(301L),
            "9b-B1 events 1. BridgeJson v2 is chat-only; 4-zone exposure emits StillLiveLine + shown_fail_refs when live and omits both when released");

        // P9B2-2: AreaEnd EventLine with coordinates only omits Basis; goal_facts shown_fail_refs enforces JS safe integer range [1, 2^53-1]
        var q2 = new EventQueue();
        var areaRes = AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.AreaEnd, AreaStep = true, Step = "farm HeartBerrySeed rect:3,3,3,4 mode=plant", Source = "llm:claude#2",
            GoalDo = "farm", DoneN = 0, GroundCut = 2, HeldCut = 0, RootCut = 0, Basis = "땅이 맞지 않아 못 심음",
            CutTiles = new List<(int x, int y, string ground)> { (3, 3, "Crystal"), (3, 4, "Crystal") },
            At = 110f, Unix = 1010, DirectFailActId = 401, TimelineSeq = 1,
        });
        var boundsRes = MakeBlocked(0, false, "smelt CopperBar 1 station:Furnace@3,-7 mode=put");
        boundsRes.TimelineSeq = 2;
        boundsRes.FailRefIds = new[] { -1L, 0L, 9007199254740991L, 9007199254740992L };
        var latestRes = MakeBlocked(402, false, "smelt CopperBar 1 station:Furnace@3,-7 mode=put");
        latestRes.TimelineSeq = 3;
        q2.Add(EventRecord.FromStepResult(areaRes));
        q2.Add(EventRecord.FromStepResult(boundsRes));
        q2.Add(EventRecord.FromStepResult(latestRes));
        var snap2 = new ReportEventsFacts(q2.Take(), q2.LatestResultSeq, 0, null, null);
        var rendered2 = RenderLines(snap2);
        var fz2 = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Unix = 1020, NowT = 120f, Events = snap2, Goal = new GoalFacts { Unix = 1020, NowT = 120f }, Esc = Esc });
        var docGoal2 = JsonDocument.Parse(AIReportGoal.BridgeJson(new GoalFacts { Unix = 1020, NowT = 120f }, Esc, fz2.Exposure)).RootElement;
        var shownRefs2 = docGoal2.GetProperty("shown_fail_refs").EnumerateArray().Select(x => x.GetProperty("id").GetInt64()).ToArray();
        bool areaEventOmitsBasis = rendered2[0].Contains("안 된 칸 (3,3) (3,4)") && !rendered2[0].Contains("땅이 맞지");
        bool boundsExact = shownRefs2.Contains(9007199254740991L) && !shownRefs2.Contains(9007199254740992L) && !shownRefs2.Contains(0L) && !shownRefs2.Contains(-1L);
        Check(areaEventOmitsBasis && boundsExact,
            "9b-B1 events 2. AreaEnd EventLine with coordinates only omits Basis; 4-zone shown_fail_refs enforces [1, 2^53-1]");
    }

    static void Ev17_BasePlanPref()
    {
        var evWithOrder = EventRecord.PolicyBasePlanPref(12, "추가 p1(북쪽 밭 넓게) · 기지 설계 다시 요청함", 7, 1000, 3);
        var evNoOrder = EventRecord.PolicyBasePlanPref(0, "전체 비움(2건)", 8, 1005, 3);
        string line1 = AIReportEvents.RenderEvent(evWithOrder, 0, 0);
        string line2 = AIReportEvents.RenderEvent(evNoOrder, 0, 0);
        Check(evWithOrder.Kind == EventKind.PolicyChanged && evWithOrder.SubKind == (int)PolicyEventKind.BasePlanPref
            && line1 == "기지·밭 설계 선호 반영(호스트 지시 #12): 추가 p1(북쪽 밭 넓게) · 기지 설계 다시 요청함"
            && line2 == "기지·밭 설계 선호 반영: 전체 비움(2건)",
            $"EV-17 RenderPolicyChanged renders BasePlanPref with and without orderId ({line1} | {line2})");
    }
}
