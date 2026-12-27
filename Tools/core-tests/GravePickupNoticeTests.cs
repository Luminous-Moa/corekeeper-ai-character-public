using System;
using System.Collections.Generic;

public static class GravePickupNoticeTests
{
    public static void Run()
    {
        TestCoalescingWindowAndBuckets();
        TestEventFormatAndRendering();
        TestLightweightWakeAndInboxPriority();
        TestDownLossPickedByAndGroundBalance();
        TestBagMatchPartialPickup();
    }

    static void TestCoalescingWindowAndBuckets()
    {
        var c = new GravePickupCoalescer();
        c.Add("gpt", "ChatGPT", -282, 4, new Dictionary<string, int> { ["CopperOre"] = 5 }, 10.0f);
        c.Add("gpt", "ChatGPT", -282, 4, new Dictionary<string, int> { ["CopperOre"] = 7, ["TinOre"] = 3 }, 10.5f);
        c.Add("gpt", "ChatGPT", -282, 4, new Dictionary<string, int> { ["Wood"] = 30 }, 11.0f);
        bool notReadyYet = c.DrainReady(12.7f).Count == 0 && c.HasPending;
        var ready = c.DrainReady(12.8f);
        bool mergedOne = ready.Count == 1
            && ready[0].OwnerKey == "gpt" && ready[0].OwnerName == "ChatGPT"
            && ready[0].GraveX == -282 && ready[0].GraveY == 4
            && ready[0].Items["CopperOre"] == 12 && ready[0].Items["TinOre"] == 3 && ready[0].Items["Wood"] == 30
            && !c.HasPending;

        // Max window cap: repeated adds every 1.0s must flush at FirstAt + 3.0s even if latest add + 1.8s is later.
        c.Add("gpt", "ChatGPT", 1, 2, new Dictionary<string, int> { ["Wood"] = 1 }, 20.0f);
        c.Add("gpt", "ChatGPT", 1, 2, new Dictionary<string, int> { ["Wood"] = 1 }, 21.0f);
        c.Add("gpt", "ChatGPT", 1, 2, new Dictionary<string, int> { ["Wood"] = 1 }, 22.0f);
        c.Add("gpt", "ChatGPT", 1, 2, new Dictionary<string, int> { ["Wood"] = 1 }, 22.5f);
        bool capNotEarly = c.DrainReady(22.9f).Count == 0;
        var capReady = c.DrainReady(23.0f);
        bool capFlushed = capReady.Count == 1 && capReady[0].Items["Wood"] == 4;

        // Distinct owners or grave tiles remain separate buckets, ordered by FirstAt.
        c.Add("gpt", "ChatGPT", 10, 20, new Dictionary<string, int> { ["Wood"] = 2 }, 30.0f);
        c.Add("host", "Luminous", 10, 20, new Dictionary<string, int> { ["TinOre"] = 4 }, 30.2f);
        c.Add("gpt", "ChatGPT", 15, 20, new Dictionary<string, int> { ["CopperOre"] = 6 }, 30.4f);
        var sep = c.DrainReady(33.0f);
        bool separateOk = sep.Count == 3
            && sep[0].OwnerKey == "gpt" && sep[0].GraveX == 10
            && sep[1].OwnerKey == "host" && sep[1].GraveX == 10
            && sep[2].OwnerKey == "gpt" && sep[2].GraveX == 15;

        Program.Check(notReadyYet && mergedOne && capNotEarly && capFlushed && separateOk,
            $"GP-1 coalescing window & buckets: wait={notReadyYet} merge={mergedOne} capWait={capNotEarly} capFlush={capFlushed} sep={separateOk}");
    }

    static void TestEventFormatAndRendering()
    {
        var items3 = new Dictionary<string, int> { ["TinOre"] = 7, ["Wood"] = 30, ["CopperOre"] = 12 };
        string txt3 = AIGravePickupNotice.FormatEventText("ChatGPT", -282, 4, items3);
        bool format3Ok = txt3 == "ChatGPT 무덤(-282,4)에서 떨어진 물건 3종을 주움: Wood 30, CopperOre 12, TinOre 7";

        var items14 = new Dictionary<string, int>();
        for (int i = 1; i <= 14; i++) items14[$"Item{i:D2}"] = i;
        string txt14 = AIGravePickupNotice.FormatEventText("Gemini", 5, -6, items14);
        bool format14Ok = txt14.StartsWith("Gemini 무덤(5,-6)에서 떨어진 물건 14종을 주움: Item14 14, Item13 13", StringComparison.Ordinal)
            && txt14.EndsWith(" 외 2종", StringComparison.Ordinal)
            && !txt14.Contains("Item02") && !txt14.Contains("Item01");

        var ev = EventRecord.BaseWorldGravePicked("ChatGPT", -282, 4, items3, unix: 1000, goalRev: 2);
        string rendered = AIReportEvents.RenderEvent(ev, 0, 0);
        bool renderOk = ev.Kind == EventKind.BaseWorldEvent
            && ev.SubKind == (int)BaseWorldEventKind.OtherGravePicked
            && rendered == txt3;

        Program.Check(format3Ok && format14Ok && renderOk,
            $"GP-2 format & BaseWorldGravePicked render: f3={format3Ok} f14={format14Ok} render={renderOk}");
    }

    static void TestLightweightWakeAndInboxPriority()
    {
        bool wakeOk = AIGravePickupNotice.ShouldLightweightWake(true, false, false, true, false, false, false)
            && !AIGravePickupNotice.ShouldLightweightWake(false, false, false, true, false, false, false)
            && !AIGravePickupNotice.ShouldLightweightWake(true, true, false, true, false, false, false)
            && !AIGravePickupNotice.ShouldLightweightWake(true, false, true, true, false, false, false)
            && !AIGravePickupNotice.ShouldLightweightWake(true, false, false, false, false, false, false)
            && !AIGravePickupNotice.ShouldLightweightWake(true, false, false, true, true, false, false)
            && !AIGravePickupNotice.ShouldLightweightWake(true, false, false, true, false, true, false)
            && !AIGravePickupNotice.ShouldLightweightWake(true, false, false, true, false, false, true);

        bool prio1 = PlanInbox.Priority("grave_pickup") == 1;
        var inbox = new PlanInbox();
        inbox.Put(new PlanTrigger("grave_pickup"));
        inbox.Put(new PlanTrigger("goal_done"));
        bool higherBeats = inbox.Pending.Kind == "goal_done";
        inbox.Put(new PlanTrigger("grave_pickup"));
        bool lowerIgnored = inbox.Pending.Kind == "goal_done";

        Program.Check(wakeOk && prio1 && higherBeats && lowerIgnored,
            $"GP-3 lightweight wake & inbox priority: wake={wakeOk} prio1={prio1} higher={higherBeats} ignored={lowerIgnored}");
    }

    static void TestDownLossPickedByAndGroundBalance()
    {
        // Case A: peer picks up ALL missing items -> RemainingOnGround empty, GroundLeft false, no ground notice, 300s prune.
        var lAll = new DownLoss
        {
            Down = 2, At = 10f, Unix = 100, X = -282, Z = 4,
            Items = new Dictionary<string, int> { ["CopperOre"] = 12, ["TinOre"] = 7, ["Wood"] = 30 },
            GraveFound = true, GraveX = -282, GraveZ = 4, GraveSeen = 50f, Gone = true, GoneAt = 50f,
        };
        AIDownLossRules.NoteOpened(lAll,
            new Dictionary<string, int> { ["Wood"] = 30 },
            new Dictionary<string, int> { ["CopperOre"] = 12, ["TinOre"] = 7 },
            "tile:-282,4", AIGraveRules.BagFullWhy);
        AIDownLossRules.NotePickedBy(lAll, "Claude", new Dictionary<string, int> { ["CopperOre"] = 12, ["TinOre"] = 7 });

        bool allRemEmpty = AIDownLossRules.RemainingOnGround(lAll).Count == 0 && !AIDownLossRules.GroundLeft(lAll);
        string jAll = AIDownLossRules.Json(new[] { lAll }, 55f, s => s);
        string recAll = AIDownLossRules.RecoveryText(lAll);
        var factsAll = DownLossFact.CaptureAll(new[] { lAll }, 55f, 145);
        string jFactAll = AIDownLossRules.Json(factsAll, 55f, s => s);
        bool allJsonOk = jAll.Contains("\"picked_by\":[{\"who\":\"Claude\",\"items\":{\"CopperOre\":12,\"TinOre\":7}}]")
            && !jAll.Contains("missing_on_ground_near") && !jAll.Contains("missing_why")
            && !recAll.Contains("바닥") && !recAll.Contains("Claude")
            && jFactAll.Contains("\"picked_by\":[{\"who\":\"Claude\",\"items\":{\"CopperOre\":12,\"TinOre\":7}}]")
            && !jFactAll.Contains("missing_on_ground_near") && !factsAll[0].HasMissingFullNear;

        var pruneAll = new List<DownLoss> { lAll };
        AIDownLossRules.Prune(pruneAll, 50f + 299f);
        bool keptUnder300 = pruneAll.Count == 1;
        AIDownLossRules.Prune(pruneAll, 50f + 301f);
        bool droppedOver300 = pruneAll.Count == 0;

        // Case B: peer picks up CopperOre 12, TinOre 7 stays on ground -> RemainingOnGround={TinOre:7}, GroundLeft true, 600s prune, GroundPickup capped at ground balance.
        var lPart = new DownLoss
        {
            Down = 3, At = 20f, Unix = 200, X = 10, Z = 20,
            Items = new Dictionary<string, int> { ["CopperOre"] = 12, ["TinOre"] = 7 },
            GraveFound = true, GraveX = 10, GraveZ = 20, GraveSeen = 60f, Gone = true, GoneAt = 60f,
        };
        AIDownLossRules.NoteOpened(lPart,
            new Dictionary<string, int>(),
            new Dictionary<string, int> { ["CopperOre"] = 12, ["TinOre"] = 7 },
            "tile:10,20", AIGraveRules.BagFullWhy);
        AIDownLossRules.NotePickedBy(lPart, "Claude", new Dictionary<string, int> { ["CopperOre"] = 12 });

        var remPart = AIDownLossRules.RemainingOnGround(lPart);
        bool partRemOk = remPart.Count == 1 && remPart["TinOre"] == 7 && AIDownLossRules.GroundLeft(lPart);
        string jPart = AIDownLossRules.Json(new[] { lPart }, 70f, s => s);
        string recPart = AIDownLossRules.RecoveryText(lPart);
        bool partJsonOk = jPart.Contains("\"missing_on_ground_near\":\"tile:10,20\"")
            && jPart.Contains("\"picked_by\":[{\"who\":\"Claude\",\"items\":{\"CopperOre\":12}}]")
            && recPart.Contains("(바닥 tile:10,20 근처)") && !recPart.Contains("Claude");

        // GroundPickup must NOT consume Claude's CopperOre 12 even if owner gains CopperOre elsewhere near the grave.
        var gain = new Dictionary<string, int> { ["CopperOre"] = 5, ["TinOre"] = 7 };
        var moved = AIDownLossRules.GroundPickup(lPart, gain);
        bool groundCapOk = !moved.ContainsKey("CopperOre") && moved["TinOre"] == 7
            && lPart.Missing["CopperOre"] == 12 && !lPart.Missing.ContainsKey("TinOre")
            && !AIDownLossRules.GroundLeft(lPart);

        // ReturnFromPicker settles partial then full return without double-counting.
        var listRet = new List<DownLoss> { lPart };
        var ret1 = AIDownLossRules.ReturnFromPicker(listRet, "Claude", "CopperOre", 5);
        bool retPartOk = ret1["CopperOre"] == 5 && lPart.PickedBy["Claude"]["CopperOre"] == 7
            && lPart.Missing["CopperOre"] == 7 && lPart.Recovered["CopperOre"] == 5;
        var ret2 = AIDownLossRules.ReturnFromPicker(listRet, "Claude", "CopperOre", 7);
        bool retFullOk = ret2["CopperOre"] == 7 && lPart.PickedBy == null
            && lPart.Missing.Count == 0 && lPart.Recovered["CopperOre"] == 12
            && lPart.MissingFullNear == null && lPart.MissingWhy == null;

        // 600s prune while ground remains
        var lGround600 = new DownLoss
        {
            Down = 4, At = 10f, X = 0, Z = 0,
            Items = new Dictionary<string, int> { ["TinOre"] = 3 },
            GraveFound = true, GraveX = 0, GraveZ = 0, Gone = true, GoneAt = 100f,
        };
        AIDownLossRules.NoteOpened(lGround600, new Dictionary<string, int>(), new Dictionary<string, int> { ["TinOre"] = 3 }, "tile:0,0");
        var p600 = new List<DownLoss> { lGround600 };
        AIDownLossRules.Prune(p600, 100f + 599f);
        bool kept600 = p600.Count == 1;
        AIDownLossRules.Prune(p600, 100f + 601f);
        bool drop600 = p600.Count == 0;

        Program.Check(allRemEmpty && allJsonOk && keptUnder300 && droppedOver300
            && partRemOk && partJsonOk && groundCapOk && retPartOk && retFullOk && kept600 && drop600,
            $"GP-4 DownLoss PickedBy & ground balance: allRem={allRemEmpty} allJson={allJsonOk} p300={keptUnder300 && droppedOver300} partRem={partRemOk} partJson={partJsonOk} cap={groundCapOk} ret={retPartOk && retFullOk} p600={kept600 && drop600}");

        // Ground revisit pool: AIGroundPool.Missing tracks real owner Missing, while RemainingOnGround tracks floor balance.
        var lRev = new DownLoss
        {
            Down = 5, At = 20f, X = 10, Z = 5,
            Items = new Dictionary<string, int> { ["CopperOre"] = 12 },
            GraveFound = true, GraveX = 10, GraveZ = 5, Gone = true, GoneAt = 30f,
        };
        AIDownLossRules.NoteOpened(lRev, new Dictionary<string, int>(), new Dictionary<string, int> { ["CopperOre"] = 12 }, "tile:10,5");
        var pool = new List<DownLoss> { lRev };
        var startMiss = AIGroundPool.Missing(pool);
        // Peer picks up 6 of 12 -> owner Missing stays 12 (visit = 0, no 2s quiet early finish!), floor balance drops to 6.
        AIDownLossRules.NotePickedBy(lRev, "Claude", new Dictionary<string, int> { ["CopperOre"] = 6 });
        var curAfterPart = AIGroundPool.Missing(pool);
        var remAfterPart = AIGroundPool.RemainingOnGround(pool);
        var visitAfterPart = new Dictionary<string, int>();
        foreach (var kv in startMiss) { int left = curAfterPart.TryGetValue(kv.Key, out int c) ? c : 0; if (kv.Value > left) visitAfterPart[kv.Key] = kv.Value - left; }
        bool partNoEarlyFinish = visitAfterPart.Count == 0 && remAfterPart["CopperOre"] == 6
            && AIGraveRules.PickupNext(startMiss, visitAfterPart, true, true, 2.5f, 2.5f, out _) == AIGraveRules.PickupStep.Wait;

        // Owner picks up 4, peer picks up remaining 2 -> visit = 4, curMiss = 8, rem = empty -> partial text (not '다 돌아옴').
        AIDownLossRules.GroundPickup(lRev, new Dictionary<string, int> { ["CopperOre"] = 4 });
        AIDownLossRules.NotePickedBy(lRev, "Claude", new Dictionary<string, int> { ["CopperOre"] = 2 });
        var curAfterMix = AIGroundPool.Missing(pool);
        var remAfterMix = AIGroundPool.RemainingOnGround(pool);
        var visitAfterMix = new Dictionary<string, int>();
        foreach (var kv in startMiss) { int left = curAfterMix.TryGetValue(kv.Key, out int c) ? c : 0; if (kv.Value > left) visitAfterMix[kv.Key] = kv.Value - left; }
        string mixText = AIGraveRules.GroundDoneText(10, 5, visitAfterMix, curAfterMix, "바닥에 남은 물건 없음", remAfterMix);
        bool mixTextOk = visitAfterMix["CopperOre"] == 4 && curAfterMix["CopperOre"] == 8 && remAfterMix.Count == 0
            && !mixText.Contains("다 돌아옴") && mixText.Contains("일부만 돌아옴") && mixText.Contains("이번에 주운 것: CopperOre 4") && mixText.Contains("바닥에 남은 것 없음, 아직 미회수: CopperOre 8");

        // Peer picks up all 12 while owner picked 0 -> visit = 0, text says '하나도 못 들어옴' (never '다 돌아옴(이번에 주운 것: CopperOre 12)').
        var lAllPeer = new DownLoss
        {
            Down = 6, At = 25f, X = 10, Z = 5,
            Items = new Dictionary<string, int> { ["CopperOre"] = 12 },
            GraveFound = true, GraveX = 10, GraveZ = 5, Gone = true, GoneAt = 35f,
        };
        AIDownLossRules.NoteOpened(lAllPeer, new Dictionary<string, int>(), new Dictionary<string, int> { ["CopperOre"] = 12 }, "tile:10,5");
        var poolAll = new List<DownLoss> { lAllPeer };
        var startAll = AIGroundPool.Missing(poolAll);
        AIDownLossRules.NotePickedBy(lAllPeer, "Claude", new Dictionary<string, int> { ["CopperOre"] = 12 });
        var curAll = AIGroundPool.Missing(poolAll);
        var remAll = AIGroundPool.RemainingOnGround(poolAll);
        var visitAll = new Dictionary<string, int>();
        foreach (var kv in startAll) { int left = curAll.TryGetValue(kv.Key, out int c) ? c : 0; if (kv.Value > left) visitAll[kv.Key] = kv.Value - left; }
        string allPeerText = AIGraveRules.GroundDoneText(10, 5, visitAll, curAll, "바닥에 남은 물건 없음", remAll);
        bool allPeerOk = visitAll.Count == 0 && curAll["CopperOre"] == 12 && remAll.Count == 0
            && !allPeerText.Contains("다 돌아옴") && allPeerText.Contains("하나도 못 들어옴") && allPeerText.Contains("바닥에 남은 것 없음, 아직 미회수: CopperOre 12");

        Program.Check(partNoEarlyFinish && mixTextOk && allPeerOk,
            $"GP-4b ground revisit peer pickup accounting: partWait={partNoEarlyFinish} mix={mixTextOk} allPeer={allPeerOk}");
    }

    static void TestBagMatchPartialPickup()
    {
        var bag = new AIBagMatch.Side();
        bag.Before[(100, 0)] = 0;
        bag.After[(100, 0)] = 1; // gained 1 of 2

        var h0 = new AIBagMatch.Side();
        h0.Before[(100, 0)] = 2;
        h0.After[(100, 0)] = 0; // lost 2 (e.g. partial pickup or split)

        var rows = AIBagMatch.Settle(bag, new[] { h0 });
        bool initiallyNull = rows.Count == 1 && rows[0].Gave == null && rows[0].Lost != null && rows[0].Out == 2 && rows[0].In == 1;
        AIBagMatch.PartIn(rows[0], (i, j) => true);
        var gave = AIBagMatch.GaveOf(rows, 0);
        bool partInOk = rows[0].Gave != null && gave.TryGetValue((100, 0), out int n) && n == 1;

        // Mixed origins: 2 holders lose 1 each, bag gains 1, same(0, 1) == false -> must stay unattributed (Gave == null).
        var h1 = new AIBagMatch.Side();
        h1.Before[(100, 0)] = 1; h1.After[(100, 0)] = 0;
        var h2 = new AIBagMatch.Side();
        h2.Before[(100, 0)] = 1; h2.After[(100, 0)] = 0;
        var rowsMix = AIBagMatch.Settle(bag, new[] { h1, h2 });
        AIBagMatch.PartIn(rowsMix[0], (i, j) => i == j);
        bool mixedRefused = rowsMix[0].Gave == null;

        Program.Check(initiallyNull && partInOk && mixedRefused,
            $"GP-5 AIBagMatch.PartIn partial pickup: initNull={initiallyNull} partIn={partInOk} mixedRefused={mixedRefused}");
    }
}
