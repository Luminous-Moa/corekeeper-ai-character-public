using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Unity.Mathematics;

public static class Stage9aC2Tests
{
    private static void Check(bool ok, string what) => Program.Check(ok, what);

    private static string Src(string rel)
        => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        AlertQueueLifecycle();
        SmeltAlertPinning();
        FindAlertBundlesAndKeys();
        OverlapAlertQueueRules();
        SmeltDeferredPrecisionAndHolds();
        SmeltStallFactParity();
        BaseBoundaryAndHostFacts();
        StructuralGuards();
    }

    private static void AlertQueueLifecycle()
    {
        var q = new AlertEventQueue<SmeltAlertEvent>();
        var a = new SmeltAlertEvent { Id = 1, StationKey = "station:Furnace@1,0", Output = "CopperBar", Expected = 3, PutUnix = 100, AlertedAtUnix = 120 };
        var aDup = new SmeltAlertEvent { Id = 98, StationKey = "station:Furnace@1,0", Output = "CopperBar", Expected = 3, PutUnix = 100, AlertedAtUnix = 120 };
        var aLater = new SmeltAlertEvent { Id = 99, StationKey = "station:Furnace@1,0", Output = "CopperBar", Expected = 3, PutUnix = 100, AlertedAtUnix = 130 };
        var b = new SmeltAlertEvent { Id = 2, StationKey = "station:Furnace@2,0", Output = "TinBar", Expected = 4, PutUnix = 105, AlertedAtUnix = 125 };

        // Identical rendered smelt alerts deduplicate to 1.
        q.Add(a, e => e.DedupKey);
        q.Add(aDup, e => e.DedupKey);
        const string expectedA20 = "station:Furnace@1,0: 내가 넣어 둔 CopperBar 3개분 가공이 예상상 다 됐음(넣은 지 20초; 출력은 기지 공용)";
        const string expectedA30 = "station:Furnace@1,0: 내가 넣어 둔 CopperBar 3개분 가공이 예상상 다 됐음(넣은 지 30초; 출력은 기지 공용)";
        Check(q.Pending.Count == 1 && q.Pending[0].Id == 1 && AIReportWorld.RenderSmeltAlert(q.Pending) == expectedA20,
            "S9A-C2 AlertEventQueue deduplicates identical smelt alert display text");

        // Same (StationKey, Output, PutUnix) with different elapsed display text keeps both joined by ' / '.
        var qDiff = new AlertEventQueue<SmeltAlertEvent>();
        qDiff.Add(a, e => e.DedupKey);
        qDiff.Add(aLater, e => e.DedupKey);
        string diffJoined = AIReportWorld.RenderSmeltAlert(qDiff.Pending);
        Check(qDiff.Pending.Count == 2 && diffJoined == expectedA20 + " / " + expectedA30,
            "S9A-C2 SmeltAlert preserves both 20s and 30s texts for same station/output/putUnix: " + diffJoined);

        // Lost between 20s InFlight and 30s Pending preserves both in order.
        var qLostDiff = new AlertEventQueue<SmeltAlertEvent>();
        qLostDiff.Add(a, e => e.DedupKey);
        qLostDiff.Take(e => e.Clone(), e => e.DedupKey);
        qLostDiff.Add(aLater, e => e.DedupKey);
        qLostDiff.Lost(e => e.DedupKey);
        string lostDiffJoined = AIReportWorld.RenderSmeltAlert(qLostDiff.Pending);
        Check(qLostDiff.Pending.Count == 2 && lostDiffJoined == expectedA20 + " / " + expectedA30,
            "S9A-C2 SmeltAlert Lost preserves both 20s and 30s texts: " + lostDiffJoined);

        // Lost order parity (InFlight A, Pending [B, A] -> Join("A", "B / A") = "B / A") on both Lost and unsettled Take.
        const string expectedB = "station:Furnace@2,0: 내가 넣어 둔 TinBar 4개분 가공이 예상상 다 됐음(넣은 지 20초; 출력은 기지 공용)";
        var qOrderLost = new AlertEventQueue<SmeltAlertEvent>();
        qOrderLost.Add(a, e => e.DedupKey);
        qOrderLost.Take(e => e.Clone(), e => e.DedupKey);
        qOrderLost.Add(b, e => e.DedupKey);
        qOrderLost.Add(aDup, e => e.DedupKey);
        qOrderLost.Lost(e => e.DedupKey);
        string smeltOrderLost = AIReportWorld.RenderSmeltAlert(qOrderLost.Pending);
        var qOrderRetake = new AlertEventQueue<SmeltAlertEvent>();
        qOrderRetake.Add(a, e => e.DedupKey);
        qOrderRetake.Take(e => e.Clone(), e => e.DedupKey);
        qOrderRetake.Add(b, e => e.DedupKey);
        qOrderRetake.Add(aDup, e => e.DedupKey);
        var smeltRetakeSnap = qOrderRetake.Take(e => e.Clone(), e => e.DedupKey);
        string smeltOrderRetake = AIReportWorld.RenderSmeltAlert(smeltRetakeSnap);
        Check(smeltOrderLost == expectedB + " / " + expectedA20 && smeltOrderRetake == expectedB + " / " + expectedA20,
            "S9A-C2 SmeltAlert InFlight A + Pending [B, A] preserves B / A on Lost and unsettled Take");

        var snap1 = q.Take(e => e.Clone(), e => e.DedupKey);
        snap1[0].Expected = 999;
        Check(q.HasInFlight && !q.HasPending && q.InFlight[0].Expected == 3,
            "S9A-C2 AlertEventQueue Take returns cloned snapshot isolated from caller mutation");

        q.Add(b, e => e.DedupKey);
        q.Lost(e => e.DedupKey);
        q.Lost(e => e.DedupKey);
        Check(!q.HasInFlight && q.Pending.Count == 2 && q.Pending[0].Id == 1 && q.Pending[1].Id == 2,
            "S9A-C2 AlertEventQueue Lost restores InFlight ahead of Pending idempotently");

        var snap2 = q.Take(e => e.Clone(), e => e.DedupKey);
        var snap3 = q.Take(e => e.Clone(), e => e.DedupKey);
        Check(snap2.Count == 2 && snap3.Count == 2 && snap3[0].Id == 1 && snap3[1].Id == 2,
            "S9A-C2 AlertEventQueue unsettled Take preserves prior InFlight");

        q.Add(new SmeltAlertEvent { Id = 3, StationKey = "station:Furnace@3,0", Output = "IronBar", Expected = 2, PutUnix = 110, AlertedAtUnix = 130 }, e => e.DedupKey);
        q.ReplacePending(new[] { b });
        Check(q.Pending.Count == 1 && q.Pending[0].Id == 2 && q.InFlight.Count == 2,
            "S9A-C2 AlertEventQueue ReplacePending updates only Pending and keeps InFlight intact");

        q.Answered();
        Check(!q.HasInFlight && q.Pending.Count == 1 && q.Pending[0].Id == 2,
            "S9A-C2 AlertEventQueue Answered clears only InFlight");

        q.Clear();
        Check(!q.HasPending && !q.HasInFlight, "S9A-C2 AlertEventQueue Clear empties Pending and InFlight");
    }

    private static void SmeltAlertPinning()
    {
        var evPlain = new SmeltAlertEvent
        {
            Id = 1,
            Unix = 1045,
            AlertedAtUnix = 1045,
            GoalRev = 4,
            StationKey = "station:Furnace@3,0",
            Output = "CopperBar",
            Expected = 5,
            PutUnix = 1000,
        };
        var evFull = new SmeltAlertEvent
        {
            Id = 2,
            Unix = 1045,
            AlertedAtUnix = 1045,
            GoalRev = 4,
            StationKey = "station:Furnace@3,0",
            Output = "CopperBar",
            Expected = 5,
            PutUnix = 1000,
            BackKnown = true,
            BackWaitSec = 12.4f,
            OrderLeft = 3,
            OrderMoved = 2,
        };

        const string expectedPlainField = "\"smelt_alert\":\"station:Furnace@3,0: 내가 넣어 둔 CopperBar 5개분 가공이 예상상 다 됐음(넣은 지 45초; 출력은 기지 공용)\",";
        const string expectedFullText = "station:Furnace@3,0: 내가 넣어 둔 CopperBar 5개분 가공이 예상상 다 됐음(넣은 지 45초; 출력은 기지 공용) — 지금 돌아가면 약 12초 더 섬 — 넣은 순서 장부: 시설에 남은 내 몫 3개, 남이 공용 상자로 옮겨 둔 내 몫 2개(예약)";

        var q = new AlertEventQueue<SmeltAlertEvent>();
        q.Add(evPlain, e => e.DedupKey);
        var taken1 = q.Take(e => e.Clone(), e => e.DedupKey);
        q.Lost(e => e.DedupKey);
        var taken2 = q.Take(e => e.Clone(), e => e.DedupKey);

        var wEarly = new ReportWorldFacts { Unix = 1045, SmeltEvents = new SmeltEventFacts { Alerts = taken1 } };
        var wLate = new ReportWorldFacts { Unix = 9999, SmeltEvents = new SmeltEventFacts { Alerts = taken2 } };
        string fieldEarly = AIReportWorld.SmeltAlertField(wEarly, s => s);
        string fieldLate = AIReportWorld.SmeltAlertField(wLate, s => s);

        using var bridgeDoc = JsonDocument.Parse(AIReportWorld.BridgeJson(wLate, s => s));
        using var emptyBridgeDoc = JsonDocument.Parse(AIReportWorld.BridgeJson(new ReportWorldFacts { Unix = 100 }, s => s));

        Check(fieldEarly == expectedPlainField
            && fieldLate == expectedPlainField
            && AIReportWorld.FormatSmeltAlertEvent(evFull) == expectedFullText
            && bridgeDoc.RootElement.GetProperty("smelt").GetProperty("has_alert").GetBoolean()
            && !emptyBridgeDoc.RootElement.GetProperty("smelt").GetProperty("has_alert").GetBoolean(),
            "S9A-C2 SmeltAlertEvent pins occurrence clock, S2 wait, and order counts byte-identically across Lost/delay");
    }

    private static void FindAlertBundlesAndKeys()
    {
        bool rejectedEmptyKey = false;
        try { FindAlertEvent.CreateSeen(5606, "", 1, 2, 1, 1, false, 0, 0); }
        catch (ArgumentException) { rejectedEmptyKey = true; }
        Check(rejectedEmptyKey, "S9A-C2 FindAlertEvent rejects empty ObjectKey to preserve ObjectId/ObjectKey pairing");

        // Exact fixed literal outputs for Seen (1x1 core, 2x2 base) and Got (ordered gains, decrease-only, droppedNear)
        var seenCore = FindAlertEvent.CreateSeen(5606, "AmberBoulder", -45, 23, 1, 1, false, 0, 0);
        var seenBase = FindAlertEvent.CreateSeen(5501, "GiantMushroom", -35, 27, 2, 2, true, -30, 20);
        var gotGains = FindAlertEvent.CreateGot(5606, "AmberBoulder", -45, 23,
            new[] { new FindGainFact("AmberLarva2", 2, "호박 애벌레"), new FindGainFact("Torch", 1, "") }, droppedNear: false);
        var gotDecreaseOnly = FindAlertEvent.CreateGot(5606, "AmberBoulder", -45, 23, new FindGainFact[0], droppedNear: false);
        var gotDroppedNear = FindAlertEvent.CreateGot(5606, "AmberBoulder", -45, 23, new FindGainFact[0], droppedNear: true);

        Check(AIRareFinds.FormatEventFact(seenCore) == "호박 애벌레 바위 o:5606 tile:-45,23, 코어에서 북서쪽 51칸 — 처음 봄"
            && AIRareFinds.FormatEventFact(seenBase) == "거대 버섯 o:5501 tile:-35,27 2x2, 기지(-30,20)에서 북서쪽 9칸 — 처음 봄"
            && AIRareFinds.FormatEventFact(gotGains) == "길을 뚫다가 호박 애벌레 바위 o:5606 tile:-45,23 부숨 — 얻은 것: 호박 애벌레 2개, Torch 1개"
            && AIRareFinds.FormatEventFact(gotDecreaseOnly) == "길을 뚫다가 호박 애벌레 바위 o:5606 tile:-45,23 부숨 — 가방 변화 없음"
            && AIRareFinds.FormatEventFact(gotDroppedNear) == "길을 뚫다가 호박 애벌레 바위 o:5606 tile:-45,23 부숨 — 가방 변화 없음, 그 자리 근처 바닥에 새로 떨어진 것이 있음(가방이 가득 찼을 수 있음)",
            "S9A-C2 FindAlertEvent renders exact baseline Seen and Got literals including decrease-only and DroppedNear");

        // Single 6-item bundle (5 + 외 1건) vs two 3-item bundles (all 6 shown)
        var six = new List<FindAlertEvent>();
        for (int i = 0; i < 6; i++)
            six.Add(FindAlertEvent.CreateSeen(2203, "GoldOreBoulder", 10 + i * 20, 0, 1, 1, false, 0, 0));
        string single6 = AIReportWorld.RenderFindAlert(new FindEventFacts(new[] { new FindAlertBundle(six) }));
        string split33 = AIReportWorld.RenderFindAlert(new FindEventFacts(new[]
        {
            new FindAlertBundle(six.GetRange(0, 3)),
            new FindAlertBundle(six.GetRange(3, 3)),
        }));
        const string expectedSingle6 =
            "금광석 바위 o:2203 tile:10,0, 코어에서 동쪽 10칸 — 처음 봄 / " +
            "금광석 바위 o:2203 tile:30,0, 코어에서 동쪽 30칸 — 처음 봄 / " +
            "금광석 바위 o:2203 tile:50,0, 코어에서 동쪽 50칸 — 처음 봄 / " +
            "금광석 바위 o:2203 tile:70,0, 코어에서 동쪽 70칸 — 처음 봄 / " +
            "금광석 바위 o:2203 tile:90,0, 코어에서 동쪽 90칸 — 처음 봄 / 외 1건";
        const string expectedSplit33 =
            "금광석 바위 o:2203 tile:10,0, 코어에서 동쪽 10칸 — 처음 봄 / " +
            "금광석 바위 o:2203 tile:30,0, 코어에서 동쪽 30칸 — 처음 봄 / " +
            "금광석 바위 o:2203 tile:50,0, 코어에서 동쪽 50칸 — 처음 봄 / " +
            "금광석 바위 o:2203 tile:70,0, 코어에서 동쪽 70칸 — 처음 봄 / " +
            "금광석 바위 o:2203 tile:90,0, 코어에서 동쪽 90칸 — 처음 봄 / " +
            "금광석 바위 o:2203 tile:110,0, 코어에서 동쪽 110칸 — 처음 봄";
        Check(single6 == expectedSingle6 && split33 == expectedSplit33,
            "S9A-C2 FindAlertBundle preserves per-tick BundleMax=5 boundary (single 6 -> 5+외 1건; 3+3 -> all 6)");

        // Bidirectional Contains display dedup: [A,B] then [B] -> A / B; reverse [B] then [A,B] -> A / B
        var bAB = new FindAlertBundle(new[] { seenCore, gotGains });
        var bB = new FindAlertBundle(new[] { gotGains });
        const string expectedAB = "호박 애벌레 바위 o:5606 tile:-45,23, 코어에서 북서쪽 51칸 — 처음 봄 / 길을 뚫다가 호박 애벌레 바위 o:5606 tile:-45,23 부숨 — 얻은 것: 호박 애벌레 2개, Torch 1개";
        string fwd = AIReportWorld.RenderFindAlert(new FindEventFacts(new[] { bAB, bB }));
        string rev = AIReportWorld.RenderFindAlert(new FindEventFacts(new[] { bB, bAB }));
        Check(fwd == expectedAB && rev == expectedAB,
            "S9A-C2 FindAlertField matches bidirectional Contains deduplication ([A,B]+[B] and [B]+[A,B] -> A / B)");

        // Same tile/object Got with different gains or DroppedNear are NOT deduplicated
        const string expectedDiffGot = "길을 뚫다가 호박 애벌레 바위 o:5606 tile:-45,23 부숨 — 얻은 것: 호박 애벌레 2개, Torch 1개 / 길을 뚫다가 호박 애벌레 바위 o:5606 tile:-45,23 부숨 — 가방 변화 없음, 그 자리 근처 바닥에 새로 떨어진 것이 있음(가방이 가득 찼을 수 있음)";
        string diffGot = AIReportWorld.RenderFindAlert(new FindEventFacts(new[]
        {
            new FindAlertBundle(new[] { gotGains }),
            new FindAlertBundle(new[] { gotDroppedNear }),
        }));
        Check(diffGot == expectedDiffGot,
            "S9A-C2 Got alerts at same tile with different gains or DroppedNear remain distinct");

        // Lost and unsettled re-Take order: InFlight=[A], Pending=[B, A] -> 'B / A' with all keys preserved.
        const string expectedBA = "거대 버섯 o:5501 tile:-35,27 2x2, 기지(-30,20)에서 북서쪽 9칸 — 처음 봄 / 길을 뚫다가 호박 애벌레 바위 o:5606 tile:-45,23 부숨 — 얻은 것: 호박 애벌레 2개, Torch 1개";
        var qLostOrder = new FindAlertQueue { World = "worldA" };
        qLostOrder.Stage(gotGains);
        qLostOrder.FlushStagedToPending();
        qLostOrder.Take();
        qLostOrder.Stage(seenBase);
        qLostOrder.FlushStagedToPending();
        qLostOrder.Stage(gotGains);
        qLostOrder.FlushStagedToPending();
        qLostOrder.Lost();
        var takenAfterLost = qLostOrder.Take();
        string renderedAfterLost = AIReportWorld.RenderFindAlert(new FindEventFacts(takenAfterLost));
        var keysAfterLost = qLostOrder.Answered();

        var qRetakeOrder = new FindAlertQueue { World = "worldA" };
        qRetakeOrder.Stage(gotGains);
        qRetakeOrder.FlushStagedToPending();
        qRetakeOrder.Take();
        qRetakeOrder.Stage(seenBase);
        qRetakeOrder.FlushStagedToPending();
        qRetakeOrder.Stage(gotGains);
        qRetakeOrder.FlushStagedToPending();
        var takenUnsettled = qRetakeOrder.Take();
        string renderedUnsettled = AIReportWorld.RenderFindAlert(new FindEventFacts(takenUnsettled));
        var keysUnsettled = qRetakeOrder.Answered();

        Check(renderedAfterLost == expectedBA
            && renderedUnsettled == expectedBA
            && keysAfterLost.Count == 1 && keysAfterLost[0] == (5501, -35, 27)
            && keysUnsettled.Count == 1 && keysUnsettled[0] == (5501, -35, 27),
            "S9A-C2 FindAlertQueue Lost and unsettled re-Take preserve 'B / A' order and Seen keys: " + renderedAfterLost);

        // Hidden 6th Seen key separation: two bundles share first 5 items, differ only in 6th Seen key
        var qHidden = new FindAlertQueue { World = "worldA" };
        var sixthA = FindAlertEvent.CreateSeen(2203, "GoldOreBoulder", 200, 0, 1, 1, false, 0, 0);
        var sixthB = FindAlertEvent.CreateSeen(2204, "ScarletOreBoulder", 220, 0, 1, 1, false, 0, 0);
        for (int i = 0; i < 5; i++) qHidden.Stage(six[i]);
        qHidden.Stage(sixthA);
        qHidden.FlushStagedToPending();
        for (int i = 0; i < 5; i++) qHidden.Stage(six[i]);
        qHidden.Stage(sixthB);
        qHidden.FlushStagedToPending();
        var takenHidden = qHidden.Take();
        string hiddenRendered = AIReportWorld.RenderFindAlert(new FindEventFacts(takenHidden));
        var confirmedKeys = qHidden.Answered();
        Check(hiddenRendered == expectedSingle6
            && confirmedKeys.Contains((2203, 200, 0))
            && confirmedKeys.Contains((2204, 220, 0))
            && confirmedKeys.Count == 12,
            "S9A-C2 FindAlertQueue deduplicates identical rendered bundles while preserving both hidden 6th Seen keys for Answered");

        // TellStep.Say (UpperOff) confirms only staged keys, leaving Pending and InFlight untouched
        var qSay = new FindAlertQueue { World = "worldA" };
        qSay.Stage(FindAlertEvent.CreateSeen(5606, "AmberBoulder", 10, 10, 1, 1, false, 0, 0));
        qSay.FlushStagedToPending();
        qSay.Take();
        qSay.Stage(FindAlertEvent.CreateSeen(5501, "GiantMushroom", 20, 20, 1, 1, false, 0, 0));
        qSay.FlushStagedToPending();
        qSay.Stage(FindAlertEvent.CreateGot(5501, "GiantMushroom", -35, 27, new[] { new FindGainFact("GiantMushroom2", 1, "거대 버섯") }, false));
        qSay.Stage(FindAlertEvent.CreateSeen(2203, "GoldOreBoulder", 51, -28, 1, 1, false, 0, 0));
        var sayKeys = qSay.FlushStagedForSay(out var sayBundle);
        string sayLine = AIRareFinds.FormatBundleSay(sayBundle);
        Check(sayKeys.Count == 1 && sayKeys[0] == (2203, 51, -28)
            && sayLine == "길 뚫다가 거대 버섯을 부숴 거대 버섯 1개를 얻었어 (-35,27). / 금광석 바위 봤어 (51,-28), 코어에서 남동쪽 58칸."
            && qSay.HasPending && qSay.HasInFlight && qSay.StagedCount == 0,
            "S9A-C2 UpperOff FlushStagedForSay confirms only staged keys and leaves Pending/InFlight intact");

        // 60s HoldRelease: Got-only Pending does NOT trigger; Seen+Got Pending drops both while preserving InFlight
        var qHold = new FindAlertQueue { World = "worldA" };
        qHold.Stage(gotGains);
        qHold.FlushStagedToPending();
        bool gotOnlyHasSeen = qHold.HasPendingSeenKeys;
        qHold.Stage(FindAlertEvent.CreateSeen(5606, "AmberBoulder", 30, 30, 1, 1, false, 0, 0));
        qHold.FlushStagedToPending();
        qHold.Take(); // now in flight
        qHold.Stage(gotGains);
        qHold.Stage(FindAlertEvent.CreateSeen(2203, "GoldOreBoulder", 40, 40, 1, 1, false, 0, 0));
        qHold.FlushStagedToPending();
        bool mixedHasSeen = qHold.HasPendingSeenKeys;
        var released = qHold.DropPendingOnHoldRelease();
        Check(!gotOnlyHasSeen && mixedHasSeen
            && released.Count == 1 && released[0] == (2203, 40, 40)
            && !qHold.HasPending && qHold.HasInFlight,
            "S9A-C2 60s HoldRelease triggers only when Pending has Seen keys, drops co-waiting Got, and keeps InFlight");

        // World swap A -> B: drops all Staged + Pending + InFlight keys into World A's AIFindTold and clears World
        var toldA = new AIFindTold();
        var kInf = new int2(10, 0);
        var kPen = new int2(40, 0);
        var kStg = new int2(70, 0);
        toldA.Begin(5606, kInf);
        toldA.Begin(5606, kPen);
        toldA.Begin(5606, kStg);
        var qSwap = new FindAlertQueue { World = "worldA" };
        qSwap.Stage(FindAlertEvent.CreateSeen(5606, "AmberBoulder", kInf.x, kInf.y, 1, 1, false, 0, 0));
        qSwap.FlushStagedToPending();
        qSwap.Take();
        qSwap.Stage(FindAlertEvent.CreateSeen(5606, "AmberBoulder", kPen.x, kPen.y, 1, 1, false, 0, 0));
        qSwap.FlushStagedToPending();
        qSwap.Stage(FindAlertEvent.CreateSeen(5606, "AmberBoulder", kStg.x, kStg.y, 1, 1, false, 0, 0));
        var swapKeys = qSwap.ReleaseAll(out string prevWorld);
        toldA.Drop(swapKeys);
        Check(prevWorld == "worldA" && qSwap.World == null && qSwap.TotalKeyCount == 0
            && !qSwap.HasPending && !qSwap.HasInFlight && qSwap.StagedCount == 0
            && !toldA.Telling(5606, kInf) && toldA.Owed(5606, kInf)
            && !toldA.Telling(5606, kPen) && toldA.Owed(5606, kPen)
            && !toldA.Telling(5606, kStg) && toldA.Owed(5606, kStg),
            "S9A-C2 World swap releases Staged+Pending+InFlight keys back to World A AIFindTold without stuck Telling");
    }

    private static void OverlapAlertQueueRules()
    {
        OverlapAlertEvent MakeEv(long id, string key, string head, float w, double queuedAt)
        {
            var line = new List<SmeltPut> { new SmeltPut { Who = "Gemini", At = 1000, N = 10, Done = true, Start = 1000, End = 1100 } };
            var facts = new OverlapFacts
            {
                Head = head,
                Me = "Claude",
                TakeNo = 2,
                PlanCount = 3,
                TakeCount = 0,
                TakeText = "smelt take CopperBar",
                Station = "station:Furnace@-3,0",
                Output = "CopperBar",
                Model = SmeltOverlap.QueueEnd,
                W = w,
                Per = 7f,
                Now = 1000,
                Line = line,
                Unknown = new List<string>(),
                Other = new List<string>(),
                Between = "",
                After = "",
                OtherStations = "",
            };
            var ev = new OverlapAlertEvent(id, 1000, 1, key, head, queuedAt, "", -1f, w, facts);
            // Mutate caller's OverlapFacts and lists to verify defensive copy isolation
            facts.W = 999f;
            line[0].N = 999;
            facts.Unknown.Add("mutated");
            return ev;
        }

        var q = new OverlapAlertQueue();
        var evA = MakeEv(1, "kA", "headA ", 120f, 100);
        var evB = MakeEv(2, "kB", "headB ", 130f, 105);
        q.Add(evA, 100);
        q.Add(evB, 105);
        Check(q.QueuedAt == 100 && q.Pending.Count == 2 && q.ContainsPendingKey("kA") && q.ContainsPendingKey("kB"),
            "S9A-C2 OverlapAlertQueue keeps first QueuedAt and both keys");

        // Partial recount: A passes threshold, B drops under -> ReplacePendingVisible keeps hidden key B!
        var evA2 = MakeEv(3, "kA", "headA ", 110f, 100);
        q.ReplacePendingVisible(new[] { evA2 });
        Check(q.Pending.Count == 1 && q.Pending[0].BatchKey == "kA"
            && q.ContainsPendingKey("kA") && q.ContainsPendingKey("kB") && q.QueuedAt == 100,
            "S9A-C2 OverlapAlertQueue ReplacePendingVisible preserves hidden pending key B until Drop()");

        // Take moves A2 + keys {kA, kB} into flight
        var taken = q.Take(115);
        Check(taken.Count == 1 && taken[0].BatchKey == "kA" && q.HasInFlight
            && q.ContainsInFlightKey("kA") && q.ContainsInFlightKey("kB") && !q.HasPending && q.QueuedAt < 0,
            "S9A-C2 OverlapAlertQueue Take moves visible events and all keys (including hidden) to InFlight");

        // New Pending for kA with newHead at t=200 -> Lost(300) prefers new Pending's head & keeps QueuedAt=200,
        // while keeping both InFlight(110s) and Pending(180s) visible texts joined by ' / '.
        var evANew = MakeEv(4, "kA", "newHeadA ", 180f, 200);
        q.Add(evANew, 200);
        q.Lost(300);
        const string expectedA110 = "headA 계획 2/3단계 'smelt take CopperBar'(station:Furnace@-3,0)에서 약 110초 서서 기다리게 될 것 같음(코드 어림. 단계 시간을 어림하고, 아직 계획에 없는 넣기는 몰라서 실제보다 짧게 나오는 편). 같은 시설 줄(1개 7초): 지금 시설에 든 Gemini의 CopperBar 10개분(약 100초 남음). 네 꺼내기는 수가 없어 네 몫이 다 나올 때까지 이어짐. 지금 규칙에서는 같은 곁에 선 멤버가 나오는 것을 나눠 가져 줄 끝까지 갈 수 있음. 넣기와 꺼내기 사이 단계: 없음. 꺼내기 뒤 단계: 없음(꺼내기가 마지막 단계). 다른 시설: 아는 것 없음.";
        const string expectedA120 = "headA 계획 2/3단계 'smelt take CopperBar'(station:Furnace@-3,0)에서 약 120초 서서 기다리게 될 것 같음(코드 어림. 단계 시간을 어림하고, 아직 계획에 없는 넣기는 몰라서 실제보다 짧게 나오는 편). 같은 시설 줄(1개 7초): 지금 시설에 든 Gemini의 CopperBar 10개분(약 100초 남음). 네 꺼내기는 수가 없어 네 몫이 다 나올 때까지 이어짐. 지금 규칙에서는 같은 곁에 선 멤버가 나오는 것을 나눠 가져 줄 끝까지 갈 수 있음. 넣기와 꺼내기 사이 단계: 없음. 꺼내기 뒤 단계: 없음(꺼내기가 마지막 단계). 다른 시설: 아는 것 없음.";
        const string expectedA180 = "newHeadA 계획 2/3단계 'smelt take CopperBar'(station:Furnace@-3,0)에서 약 180초 서서 기다리게 될 것 같음(코드 어림. 단계 시간을 어림하고, 아직 계획에 없는 넣기는 몰라서 실제보다 짧게 나오는 편). 같은 시설 줄(1개 7초): 지금 시설에 든 Gemini의 CopperBar 10개분(약 100초 남음). 네 꺼내기는 수가 없어 네 몫이 다 나올 때까지 이어짐. 지금 규칙에서는 같은 곁에 선 멤버가 나오는 것을 나눠 가져 줄 끝까지 갈 수 있음. 넣기와 꺼내기 사이 단계: 없음. 꺼내기 뒤 단계: 없음(꺼내기가 마지막 단계). 다른 시설: 아는 것 없음.";
        string lostOverlapField = AIReportWorld.SmeltOverlapField(new ReportWorldFacts { Unix = 1000, SmeltEvents = new SmeltEventFacts { Overlaps = q.Pending } }, s => s);
        Check(!q.HasInFlight && q.QueuedAt == 200
            && q.TryGetPendingHead("kA", out string hA) && hA == "newHeadA "
            && q.TryGetPendingHead("kB", out string hB) && hB == "headB "
            && q.Pending.Count == 2 && q.Pending[0].Id == 3 && q.Pending[1].Id == 4
            && lostOverlapField == $"\"smelt_overlap\":\"{expectedA110} / {expectedA180}\",",
            "S9A-C2 OverlapAlertQueue Lost keeps newer Pending head/QueuedAt while preserving both 110s and 180s texts: " + lostOverlapField);

        // Same BatchKey added twice to Pending with different wait texts (120s and 180s) preserves both texts and newer head;
        // identical text added twice deduplicates to one rendered segment.
        var qSameKey = new OverlapAlertQueue();
        qSameKey.Add(evA, 100);
        qSameKey.Add(evANew, 120);
        string sameKeyDiff = AIReportWorld.RenderOverlapAlert(qSameKey.Pending);
        var qSameText = new OverlapAlertQueue();
        qSameText.Add(evA, 100);
        qSameText.Add(MakeEv(9, "kA", "headA ", 120f, 110), 110);
        string sameKeyDup = AIReportWorld.RenderOverlapAlert(qSameText.Pending);
        Check(qSameKey.TryGetPendingHead("kA", out string latestHead) && latestHead == "newHeadA "
            && sameKeyDiff == expectedA120 + " / " + expectedA180
            && sameKeyDup == expectedA120,
            "S9A-C2 OverlapAlertQueue Add joins different texts for same BatchKey and deduplicates identical text");

        // Overlap Lost order parity: InFlight A + Pending [B, A] -> B / A on both Lost and unsettled Take, keeping heads and ReplacePendingVisible.
        const string expectedB130 = "headB 계획 2/3단계 'smelt take CopperBar'(station:Furnace@-3,0)에서 약 130초 서서 기다리게 될 것 같음(코드 어림. 단계 시간을 어림하고, 아직 계획에 없는 넣기는 몰라서 실제보다 짧게 나오는 편). 같은 시설 줄(1개 7초): 지금 시설에 든 Gemini의 CopperBar 10개분(약 100초 남음). 네 꺼내기는 수가 없어 네 몫이 다 나올 때까지 이어짐. 지금 규칙에서는 같은 곁에 선 멤버가 나오는 것을 나눠 가져 줄 끝까지 갈 수 있음. 넣기와 꺼내기 사이 단계: 없음. 꺼내기 뒤 단계: 없음(꺼내기가 마지막 단계). 다른 시설: 아는 것 없음.";
        var qOvOrder = new OverlapAlertQueue();
        qOvOrder.Add(MakeEv(21, "kA", "headA ", 120f, 100), 100);
        qOvOrder.Take(105);
        qOvOrder.Add(MakeEv(22, "kB", "headB ", 130f, 110), 110);
        qOvOrder.Add(MakeEv(23, "kA", "headA ", 120f, 115), 115);
        qOvOrder.Lost(120);
        string ovOrderLost = AIReportWorld.RenderOverlapAlert(qOvOrder.Pending);
        var qOvRetake = new OverlapAlertQueue();
        qOvRetake.Add(MakeEv(24, "kA", "headA ", 120f, 100), 100);
        qOvRetake.Take(105);
        qOvRetake.Add(MakeEv(25, "kB", "headB ", 130f, 110), 110);
        qOvRetake.Add(MakeEv(26, "kA", "headA ", 120f, 115), 115);
        var ovRetakeSnap = qOvRetake.Take(120);
        string ovOrderRetake = AIReportWorld.RenderOverlapAlert(ovRetakeSnap);
        Check(ovOrderLost == expectedB130 + " / " + expectedA120
            && ovOrderRetake == expectedB130 + " / " + expectedA120
            && qOvOrder.TryGetPendingHead("kA", out string hOrdA) && hOrdA == "headA "
            && qOvOrder.TryGetPendingHead("kB", out string hOrdB) && hOrdB == "headB ",
            "S9A-C2 OverlapAlertQueue InFlight A + Pending [B, A] preserves B / A on Lost and unsettled Take");

        // Lost when QueuedAt < 0 records recovery timestamp
        q.Take(310);
        q.Lost(350);
        Check(q.QueuedAt == 350 && q.ContainsPendingKey("kA") && q.ContainsPendingKey("kB"),
            "S9A-C2 OverlapAlertQueue Lost records recovery timestamp only when QueuedAt < 0");

        // Full drop clears Pending and all pending keys, leaving InFlight untouched
        q.Take(360);
        q.Add(MakeEv(5, "kC", "", 95f, 365), 365);
        q.Drop();
        Check(!q.HasPending && q.PendingKeyCount == 0 && q.QueuedAt < 0 && q.HasInFlight && q.ContainsInFlightKey("kA"),
            "S9A-C2 OverlapAlertQueue Drop clears pending events and keys without touching InFlight");

        // Pure render and BridgeJson check (plus immutability verified against caller's 999 mutation)
        var w = new ReportWorldFacts { Unix = 1000, SmeltEvents = new SmeltEventFacts { Overlaps = new[] { evA } } };
        string field = AIReportWorld.SmeltOverlapField(w, s => s);
        using var bridgeDoc = JsonDocument.Parse(AIReportWorld.BridgeJson(w, s => s));
        Check(field == $"\"smelt_overlap\":\"{expectedA120}\","
            && bridgeDoc.RootElement.GetProperty("smelt").GetProperty("has_overlap").GetBoolean(),
            "S9A-C2 OverlapAlertEvent defensive clone isolates caller mutation and renders exact smelt_overlap + has_overlap");
    }

    private static void SmeltDeferredPrecisionAndHolds()
    {
        // Millisecond boundary: 100.900 -> 160.100 = 59.2s (NO 1-min tail); 160.900 = 60.0s (1-min tail); 220.899 -> 1분; 220.900 -> 2분
        var under60 = new SmeltDeferredRowFact { StationKey = "station:Furnace@3,0", Output = "CopperBar", MineCount = 5, WaitKnown = true, WaitSec = 90f, WaitModel = SmeltOverlap.QueueEnd, SeenUnixMs = 100_900, NowUnixMs = 160_100 };
        var exact60 = new SmeltDeferredRowFact { StationKey = "station:Furnace@3,0", Output = "CopperBar", MineCount = 5, WaitKnown = true, WaitSec = 90f, WaitModel = SmeltOverlap.QueueEnd, SeenUnixMs = 100_900, NowUnixMs = 160_900 };
        var under120 = new SmeltDeferredRowFact { StationKey = "station:Furnace@3,0", Output = "CopperBar", MineCount = 5, SeenUnixMs = 100_900, NowUnixMs = 220_899 };
        var exact120 = new SmeltDeferredRowFact { StationKey = "station:Furnace@3,0", Output = "CopperBar", MineCount = 5, SeenUnixMs = 100_900, NowUnixMs = 220_900 };

        Check(AIReportWorld.FormatSmeltDeferredRow(under60) == "station:Furnace@3,0 CopperBar 꺼내기 미룸 — 내 몫 약 5개, 지금 돌아가면 약 90초 섬"
            && AIReportWorld.FormatSmeltDeferredRow(exact60) == "station:Furnace@3,0 CopperBar 꺼내기 미룸 — 내 몫 약 5개, 지금 돌아가면 약 90초 섬, 시설을 마지막으로 본 지 1분"
            && AIReportWorld.FormatSmeltDeferredRow(under120) == "station:Furnace@3,0 CopperBar 꺼내기 미룸 — 내 몫 약 5개, 시설을 마지막으로 본 지 1분"
            && AIReportWorld.FormatSmeltDeferredRow(exact120) == "station:Furnace@3,0 CopperBar 꺼내기 미룸 — 내 몫 약 5개, 시설을 마지막으로 본 지 2분",
            "S9A-C2 SmeltDeferredRowFact preserves millisecond precision at 60s and 120s boundaries");

        // Order hold rows: reserved share vs unreserved (unknown whereabouts)
        var holdReserved = new SmeltDeferredRowFact
        {
            StationKey = "station:Furnace@3,0",
            Output = "CopperBar",
            MineCount = 5,
            IsOrderHold = true,
            OrderLeft = 2,
            OrderMoved = 3,
            OrderReserved = 2,
        };
        var holdLost = new SmeltDeferredRowFact
        {
            StationKey = "station:Furnace@4,0",
            Output = "TinBar",
            MineCount = 2,
            IsOrderHold = true,
            OrderLeft = 0,
            OrderMoved = 2,
            OrderReserved = 0,
        };
        const string expectedReserved = "station:Furnace@3,0 CopperBar 꺼내기 미룸 — 내 몫 약 5개 (넣은 순서 장부: 시설에 2개, 남이 상자로 옮겨 둔 2개 — smelt take나 그 몫이 든 상자에서 take로 꺼내기로 답하면 그 단계가 끝날 때까지 내 예약, 꺼내지 않기로 하면 공용)";
        const string expectedLost = "station:Furnace@4,0 TinBar 꺼내기 미룸 — 내 몫 약 2개 (넣은 순서 장부: 시설에 0개, 옮겨진 2개는 행방 모름(예약 없음))";

        var w = new ReportWorldFacts { Unix = 1000, Smelt = new SmeltStateFacts { Deferred = new[] { holdReserved, holdLost } } };
        string field = AIReportWorld.SmeltDeferredField(w, s => s);
        using var bridgeHas = JsonDocument.Parse(AIReportWorld.BridgeJson(w, s => s));
        using var bridgeEmpty = JsonDocument.Parse(AIReportWorld.BridgeJson(new ReportWorldFacts { Unix = 1000 }, s => s));

        string orderSrc = Src("AIPlanner.SmeltOrder.cs");
        int idxTold = orderSrc.IndexOf("h.Told = true;", StringComparison.Ordinal);
        int idxSkip = orderSrc.IndexOf("listedKeys.Contains((h.Station, h.Output))", StringComparison.Ordinal);

        Check(AIReportWorld.FormatSmeltDeferredRow(holdReserved) == expectedReserved
            && AIReportWorld.FormatSmeltDeferredRow(holdLost) == expectedLost
            && field == $"\"smelt_deferred\":\"{expectedReserved} / {expectedLost}\","
            && bridgeHas.RootElement.GetProperty("smelt").GetProperty("has_deferred").GetBoolean()
            && !bridgeEmpty.RootElement.GetProperty("smelt").GetProperty("has_deferred").GetBoolean()
            && idxTold > 0 && idxSkip > idxTold,
            "S9A-C2 SmeltDeferred order-hold formatting, BridgeJson has_deferred from SmeltStateFacts, and h.Told=true ordering");
    }

    private static void SmeltStallFactParity()
    {
        var hidden = new SmeltStallFact("station:Furnace@3,0", "CopperOre", 25, "CopperBar", 5, 10, 4f, -1f);
        var frozen = new SmeltStallFact("station:Furnace@3,0", "CopperOre", 25, "CopperBar", 5, 12, 4f, 3.5f);
        var evHidden = EventRecord.ReplanSmeltTakeStall(hidden);
        var evFrozen = EventRecord.ReplanSmeltTakeStall(frozen);
        string rHidden = AIReportEvents.RenderEvents(new ReportEventsFacts(new[] { evHidden }, 0, 0))[0];
        string rFrozen = AIReportEvents.RenderEvents(new ReportEventsFacts(new[] { evFrozen }, 0, 0))[0];

        Check(rHidden == "자동 가공 꺼내기 정체(기다리기는 진척으로 세지 않음): station:Furnace@3,0이(가) 멈췄을 수 있음 — 전기·자동화 조건 확인(입력 CopperOre 25개(CopperBar 5개분)가 10초째 그대로, 1개 약 4초; 가공 타이머가 보이지 않음). 곁에서 기다려도 나오지 않을 수 있음 — 다른 단계로 바꾸거나 시설 상태를 확인"
            && rFrozen == "자동 가공 꺼내기 정체(기다리기는 진척으로 세지 않음): station:Furnace@3,0이(가) 멈췄을 수 있음 — 전기·자동화 조건 확인(입력 CopperOre 25개(CopperBar 5개분)가 12초째 그대로, 1개 약 4초; 가공 타이머가 4초에서 멈춤). 곁에서 기다려도 나오지 않을 수 있음 — 다른 단계로 바꾸거나 시설 상태를 확인",
            "S9A-C2 SmeltStallFact renders exact baseline hidden and frozen timer stall events");
    }

    private static void BaseBoundaryAndHostFacts()
    {
        // null omits base_boundary; LastSealId null vs empty string preserved
        Check(AIReportWorld.BaseBoundaryField(new ReportWorldFacts { BaseBoundary = null }, s => s) == ""
            && AIReportWorld.BaseBoundaryField(new ReportWorldFacts { BaseBoundary = new BaseBoundaryFacts(hasPlan: false, lastSealId: null) }, s => s) == "\"base_boundary\":\"본 기지 둘레 계획 없음\","
            && AIReportWorld.BaseBoundaryField(new ReportWorldFacts { BaseBoundary = new BaseBoundaryFacts(hasPlan: false, lastSealId: "") }, s => s) == "\"base_boundary\":\"본 기지 둘레 계획 없음, 최근 넓히기 봉쇄  완료\",",
            "S9A-C2 BaseBoundaryFacts preserves null-omit vs LastSealId null vs empty string");

        // 5 unsorted coordinates in Targets, SealTargets, LeftOpen: (y, x) sort, max 4, exact ellipsis, mutation isolation
        var targets = new List<(int, int)> { (5, 2), (1, 1), (3, 1), (0, 2), (-1, 0) };
        var seals = new List<(int, int)> { (9, 3), (4, 1), (2, 1), (8, 0), (1, 0) };
        var open = new List<(int, int, string)> { (6, 2, "문"), (2, 0, "입구"), (1, 0, "길"), (4, 1, "통로"), (5, 1, "다리") };
        var bf = new BaseBoundaryFacts(targets, seals, open, hasPlan: true, widening: true, unseen: 3, uncountedSeals: 2, lastSealWalls: 7, lastSealId: "w1");
        targets.Clear();
        seals.Clear();
        open.Clear();

        const string expectedBoundary = "\"base_boundary\":\"둘레 막을 틈 5칸 ((-1,0) (1,1) (3,1) (0,2) …), 확인 전 3칸, 넓히기 봉쇄 대상 5칸 ((1,0) (8,0) (2,1) (4,1) …)(계산 전 일감 2개), 최근 넓히기 봉쇄 w1 완료(7칸 막음), 열린 채 둔 곳 5칸 ((1,0) 길, (2,0) 입구, (4,1) 통로, (5,1) 다리, …)\",";
        string actualBoundary = AIReportWorld.BaseBoundaryField(new ReportWorldFacts { BaseBoundary = bf }, s => s);
        Check(actualBoundary == expectedBoundary,
            "S9A-C2 BaseBoundaryFacts sorts by (y,x), samples max 4 with exact suffixes, and isolates source list mutation");

        // HostFacts: null world DTO and null Host keep in_world:true, distance:0; explicit false preserved
        Check(AIReportWorld.HostField(null) == "\"host\":{\"in_world\":true,\"distance\":0},"
            && AIReportWorld.HostField(new ReportWorldFacts { Host = null }) == "\"host\":{\"in_world\":true,\"distance\":0},"
            && AIReportWorld.HostField(new ReportWorldFacts { Host = new HostFacts { InWorld = true, Distance = 14 } }) == "\"host\":{\"in_world\":true,\"distance\":14},"
            && AIReportWorld.HostField(new ReportWorldFacts { Host = new HostFacts { InWorld = false, Distance = 0 } }) == "\"host\":{\"in_world\":false,\"distance\":0},",
            "S9A-C2 HostFacts preserves null-DTO (true, 0) contract and explicit InWorld/Distance values");
    }

    private static void StructuralGuards()
    {
        string planRules = Src(Path.Combine("Core", "AIPlanRules.cs"));
        string rareFinds = Src(Path.Combine("Core", "AIRareFinds.cs"));
        string smeltOverlap = Src(Path.Combine("Core", "AISmeltOverlap.cs"));
        string smeltSrc = Src("AISmelt.cs");
        string breakSrc = Src("AIBreakSkills.cs");
        string deliverySrc = Src("AIPlanner.Delivery.cs");

        int smeltLf = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AISmelt.cs")).Split('\n').Length - 1;

        Check(!planRules.Contains("class ReportAlert")
            && !rareFinds.Contains("class AIFindTellKeys")
            && !smeltOverlap.Contains("class OverlapQueue")
            && !smeltSrc.Contains("string CanDoJson(")
            && !smeltSrc.Contains("string StationsJson(")
            && smeltLf <= 1968
            && breakSrc.Contains("foreach (var kv in after)")
            && breakSrc.Contains("if (kv.Value > prev) gains.Add((kv.Key, kv.Value - prev));")
            && breakSrc.Contains("_clock != null && _dropMineSeen && diff == \"변화 없음\"")
            && deliverySrc.Contains("bool eventsAccepted = mode == SettleMode.Accepted || mode == SettleMode.PartialLimitRejected;")
            && deliverySrc.Contains("bool alertsAccepted = mode == SettleMode.Accepted;")
            && deliverySrc.Contains("AlertsSettled(rid, alertsAccepted);"),
            $"S9A-C2 structural guards pass (ReportAlert/AIFindTellKeys/OverlapQueue removed, AISmelt.cs LF={smeltLf}<=1968, BreakSkills direct gains, PartialLimitRejected alerts Lost)");
    }
}
