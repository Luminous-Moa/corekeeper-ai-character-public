using System;
using System.Collections.Generic;

public static class ItemReceivedNoticeTests
{
    public static void Run()
    {
        TestCoalescerWindowAndBuckets();
        TestFormatAndEventRender();
        TestInboxPriorityAndObservedOtherIntercept();
    }

    static void TestCoalescerWindowAndBuckets()
    {
        var c = new ItemReceivedCoalescer();
        c.Add("claude", "Claude", "Wood", 5, 10.0f);
        c.Add("claude", "Claude", "Wood", 3, 10.5f);
        c.Add("claude", "Claude", "CopperOre", 2, 11.0f);
        bool waitBefore18 = c.DrainReady(12.7f).Count == 0 && c.HasPending;
        var ready = c.DrainReady(12.8f);
        bool mergedOne = ready.Count == 1
            && ready[0].SenderKey == "claude" && ready[0].SenderName == "Claude"
            && !ready[0].Intercepted && ready[0].IntendedName == ""
            && ready[0].Items["Wood"] == 8 && ready[0].Items["CopperOre"] == 2
            && !c.HasPending;

        // 3.0s max window cap even with repeated additions
        c.Add("claude", "Claude", "TinOre", 1, 20.0f);
        c.Add("claude", "Claude", "TinOre", 1, 21.0f);
        c.Add("claude", "Claude", "TinOre", 1, 22.0f);
        c.Add("claude", "Claude", "TinOre", 1, 22.5f);
        bool capWait = c.DrainReady(22.9f).Count == 0;
        var capReady = c.DrainReady(23.0f);
        bool capFlush = capReady.Count == 1 && capReady[0].Items["TinOre"] == 4;

        // Normal receipt vs third-party intercept vs different intended recipient stay in separate buckets
        c.Add("claude", "Claude", "Wood", 2, 30.0f, intercepted: false);
        c.Add("claude", "Claude", "CopperBar", 3, 30.2f, intercepted: true, intendedName: "ChatGPT");
        c.Add("claude", "Claude", "TinBar", 4, 30.4f, intercepted: true, intendedName: "Grok");
        var sep = c.DrainReady(33.0f);
        bool sepOk = sep.Count == 3
            && !sep[0].Intercepted && sep[0].Items["Wood"] == 2
            && sep[1].Intercepted && sep[1].IntendedName == "ChatGPT" && sep[1].Items["CopperBar"] == 3
            && sep[2].Intercepted && sep[2].IntendedName == "Grok" && sep[2].Items["TinBar"] == 4;

        Program.Check(waitBefore18 && mergedOne && capWait && capFlush && sepOk,
            $"IR-1 coalescer window & buckets: wait={waitBefore18} merge={mergedOne} capWait={capWait} capFlush={capFlush} sep={sepOk}");
    }

    static void TestFormatAndEventRender()
    {
        var one = new Dictionary<string, int> { ["Wood"] = 5 };
        string norm1 = AIItemReceivedNotice.FormatEventText("Claude", false, "", one);
        bool norm1Ok = norm1 == "Claude에게서 Wood 5개 건네받음";

        var multi = new Dictionary<string, int> { ["TinOre"] = 3, ["Wood"] = 10, ["CopperOre"] = 7 };
        string normMulti = AIItemReceivedNotice.FormatEventText("Claude", false, "", multi);
        bool normMultiOk = normMulti == "Claude에게서 물건 3종 건네받음: Wood 10, CopperOre 7, TinOre 3";

        var intOne = new Dictionary<string, int> { ["CopperBar"] = 3 };
        string int1 = AIItemReceivedNotice.FormatEventText("Claude", true, "ChatGPT", intOne);
        bool int1Ok = int1 == "Claude이(가) ChatGPT에게 건넨 CopperBar 3개를 내가 대신 주움";

        string intMulti = AIItemReceivedNotice.FormatEventText("Claude", true, "ChatGPT", multi);
        bool intMultiOk = intMulti == "Claude이(가) ChatGPT에게 건넨 물건 3종을 내가 대신 주움: Wood 10, CopperOre 7, TinOre 3";

        var items14 = new Dictionary<string, int>();
        for (int i = 1; i <= 14; i++) items14[$"Item{i:D2}"] = i;
        string norm14 = AIItemReceivedNotice.FormatEventText("Gemini", false, "", items14);
        bool norm14Ok = norm14.StartsWith("Gemini에게서 물건 14종 건네받음: Item14 14, Item13 13", StringComparison.Ordinal)
            && norm14.EndsWith(" 외 2종", StringComparison.Ordinal)
            && !norm14.Contains("Item02") && !norm14.Contains("Item01");

        var evNorm = EventRecord.BaseWorldItemReceived("Claude", false, "", one, unix: 1000, goalRev: 1);
        var evInt = EventRecord.BaseWorldItemReceived("Claude", true, "ChatGPT", intOne, unix: 1001, goalRev: 1);
        bool renderOk = evNorm.Kind == EventKind.BaseWorldEvent
            && evNorm.SubKind == (int)BaseWorldEventKind.ItemReceived
            && AIReportEvents.RenderEvent(evNorm, 0, 0) == norm1
            && AIReportEvents.RenderEvent(evInt, 0, 0) == int1;

        Program.Check(norm1Ok && normMultiOk && int1Ok && intMultiOk && norm14Ok && renderOk,
            $"IR-2 format & BaseWorldItemReceived render: n1={norm1Ok} nm={normMultiOk} i1={int1Ok} im={intMultiOk} n14={norm14Ok} render={renderOk}");
    }

    static void TestInboxPriorityAndObservedOtherIntercept()
    {
        bool prioOk = PlanInbox.Priority("item_received") == 1 && PlanInbox.Priority("chat_wake") == 1;
        var inbox = new PlanInbox();
        inbox.Put(new PlanTrigger("item_received"));
        inbox.Put(new PlanTrigger("goal_done"));
        bool higherBeats = inbox.Pending.Kind == "goal_done";
        inbox.Put(new PlanTrigger("chat_wake"));
        bool lowerIgnored = inbox.Pending.Kind == "goal_done";

        bool noReceiptZero = AIInventoryRules.ObservedOtherIntercept(false, 3, 3, 3) == 0;
        bool noFloorDropZero = AIInventoryRules.ObservedOtherIntercept(true, 0, 3, 3) == 0;
        bool noBagGainZero = AIInventoryRules.ObservedOtherIntercept(true, 3, 0, 3) == 0;
        bool partialMin = AIInventoryRules.ObservedOtherIntercept(true, 3, 2, 3) == 2
            && AIInventoryRules.ObservedOtherIntercept(true, 2, 5, 3) == 2;
        bool fullCount = AIInventoryRules.ObservedOtherIntercept(true, 3, 3, 3) == 3
            && AIInventoryRules.ObservedOtherIntercept(true, 4, 4, 3) == 0;

        Program.Check(prioOk && higherBeats && lowerIgnored && noReceiptZero && noFloorDropZero && noBagGainZero && partialMin && fullCount,
            $"IR-3 inbox priority & ObservedOtherIntercept: prio={prioOk} hi={higherBeats} lo={lowerIgnored} noRec={noReceiptZero} noFl={noFloorDropZero} noGain={noBagGainZero} part={partialMin} full={fullCount}");
    }
}
