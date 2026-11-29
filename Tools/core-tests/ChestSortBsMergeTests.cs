// 상자분류 ce1bd1ed × basestock 66d2b7b0 merge (2026-11-16, work/2026-11/2026-11-15-상자분류정리/merge-bs.md): the order ① D-S1 → ② N3 → ③ the
// path now (K5 role chests), the overlap of a carried item that holds another's share, the three switch sets, N3's base chest with no room
// by K5's table held (HEAD 결정), the split keeping the K5 mark — Core rules on the merged pieces and the wiring read from the sources.
using System;
using System.Collections.Generic;
using System.IO;

public static class ChestSortBsMergeTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "SORT BS " + what);
    enum Way { Defer, N3Chest, N3Held, AsBefore, GoNowA }
    // the plan gate's order on one marked LLM store with no where (StoreRouteGate: D-S1 → N3 → K5; chestsort off: the outer N3 line only)
    static Way Turn(bool chestsort, bool defer, bool inBase, int bagEmpty, int owedOthers, bool baseChest)
    {
        if (chestsort)
        {
            var d = AIChestSortDefer.Pick(new DeferFacts { On = true, DeferOn = defer, Store = true, Where = null, InAnyBase = inBase, MainFull = true, BagEmpty = bagEmpty });
            if (d == DeferPick.Defer) return Way.Defer;
        }
        var n = AIOwedStore.Pick(new OwedStoreFacts { On = true, Do = "store", CodeStep = false, Where = null, Item = "CopperBar", Bag = 6, OwedOthers = owedOthers, BaseChest = baseChest, Rested = false });
        if (n == OwedStorePick.ToBaseChest) return Way.N3Chest;
        if (n == OwedStorePick.Held) return Way.N3Held;
        return chestsort && !inBase && bagEmpty <= 0 && defer ? Way.GoNowA : Way.AsBefore;
    }

    public static void Run()
    {
        Overlap();
        Switches();
        Blocked();
        Review();
        Wiring();
    }

    // ---- outside every base + an item holding another's share: D-S1 carries it first; in the main base the deposit puts max(owed, carried) once
    static void Overlap()
    {
        Check(Turn(true, true, false, 3, 4, true) == Way.Defer, "overlap: outside, CopperBar with Claude's 4 — D-S1 carries it first (N3 never sees it)");
        var reg = new ShareRegistry(); var book = new DeferBook(); int bag = 6;
        reg.AddOwed("Grok", "CopperBar", 4, "Claude", "", "test", 1);
        book.Add("Grok", AIChestSortDefer.Amounts(new StoreAsk { Item = "CopperBar" }, new List<StoreItem> { new StoreItem { Item = "CopperBar", N = bag, Slot = 10, Stack = 999 } }));
        int deposits = 0, put = 0;
        for (int round = 0; round < 3; round++)   // the main base's deposits (DepositSteps(true, carried): the sum, the bag cut; NoteStored: the ledger, the list)
        {
            int sum = AIChestSortDefer.DepositSum(reg.OwedCount("Grok", "CopperBar"), book.Count("Grok", "CopperBar")), n = Math.Min(sum, bag);
            if (n <= 0) break;
            deposits++; put += n;
            book.Stored("Grok", "CopperBar", n);
            reg.StoreConfirmed("Grok", "CopperBar", n, "chest:InventoryChest@1,0", true, 2 + round); bag -= n;
        }
        int forClaude = 0; foreach (var d in reg.DepositFor("Claude")) forClaude += d.Count;
        Check(deposits == 1 && put == 6 && bag == 0 && reg.OwedCount("Grok", "CopperBar") == 0 && !book.Has("Grok") && forClaude == 4,
            $"overlap: one deposit of max(owed 4, carried 6) = {put} ({deposits} deposit(s)) — Claude's 4 deposited for Claude, the list and the owed empty");
        // carried less than the owed (store CopperBar 2): the owed decides
        var reg2 = new ShareRegistry(); var b2 = new DeferBook(); reg2.AddOwed("Grok", "CopperBar", 4, "Claude", "", "test", 1);
        b2.Add("Grok", new[] { ("CopperBar", 2) });
        Check(AIChestSortDefer.DepositSum(reg2.OwedCount("Grok", "CopperBar"), b2.Count("Grok", "CopperBar")) == 4, "overlap: carried 2 under the owed 4 → the deposit puts 4 (another's share never left in the bag)");
    }

    // ---- the three switch sets
    static void Switches()
    {
        // chestsort off: N3 only (the outer line) — a base chest or held, never D-S1
        Check(Turn(false, true, false, 3, 4, true) == Way.N3Chest && Turn(false, true, false, 3, 4, false) == Way.N3Held && Turn(false, true, false, 3, 0, true) == Way.AsBefore,
            "chestsort off: N3 only — another's share → the base chest / held; my own → as before");
        // chestsort-defer.off: the A path + N3 — N3 first, else K5 (A)
        Check(Turn(true, false, false, 3, 4, true) == Way.N3Chest && Turn(true, false, false, 3, 4, false) == Way.N3Held && Turn(true, false, false, 3, 0, true) == Way.AsBefore,
            "chestsort-defer.off: no carrying — N3 for another's share, else the K5 A path");
        // both on: D-S1 first outside; inside every base N3 then K5
        Check(Turn(true, true, false, 3, 4, true) == Way.Defer && Turn(true, true, false, 3, 0, true) == Way.Defer && Turn(true, true, true, 3, 4, true) == Way.N3Chest && Turn(true, true, true, 3, 0, true) == Way.AsBefore,
            "both on: outside → D-S1 carries (owed or not); in a base → N3 for another's share, else K5");
        Check(Turn(true, true, false, 0, 4, true) == Way.N3Chest && Turn(true, true, false, 0, 0, true) == Way.GoNowA, "both on, the bag full outside: not carried — N3 for another's share, else the A path now");
    }

    // ---- HEAD 결정 (합칠 때 할 일 8): N3's base chest with no room by K5's table → held, the item rests 10 min, the owed stays
    static void Blocked()
    {
        var book = new OwedStoreBook(); var st = new PlanStep("store", "CopperBar", 0, "chest:-76,38");
        book.Routed("Grok", st, "CopperBar");
        Check(book.IsRouted("Grok", st) && !book.IsRouted("Claude", st) && !book.IsRouted("Grok", new PlanStep("store", "CopperBar", 0)), "IsRouted: the step N3 sent, its member only");
        Check(book.Ended("Grok", st, false, 1000) == "CopperBar" && book.Rested("Grok", "CopperBar", 1000 + AIOwedStore.RestMs - 1) && !book.IsRouted("Grok", st) && book.Ended("Grok", st, true, 2000) == null,
            "blocked → Ended(not done): the item rests 10 min, the watch ends (the later goal_done end finds nothing)");
        var b2 = new OwedStoreBook(); b2.Rest("Grok", "TinBar", 5000);
        Check(b2.Rested("Grok", "TinBar", 5000 + AIOwedStore.RestMs - 1) && !b2.Rested("Grok", "TinBar", 5000 + AIOwedStore.RestMs) && !b2.Rested("Claude", "TinBar", 5000), "host blocked → Rest: the item rests 10 min with no step watched");
        string po = Src("AIPlanner.OwedStore.cs"), ob = Body(po, "private static bool OwedRouteBlocked(");
        Check(ob.Contains("AIShare.OwedStoreEnded(st, false);") && ob.Contains("OwedStoreHeldEnd(server, player, st, AIShare.OwedStoreHeld(server, player, st, true, null));") && ob.Contains("return true;") && !ob.Contains("StepCannotStart") && !ob.Contains("Registry."),
            "OwedRouteBlocked: rest, held end (no StepCannotStart, no failure), the ledger untouched");
        string sr = Src("AIShare.StoreRoute.cs"), hr = Body(sr, "public static bool HostStoreRoute(");
        Check(hr.Contains("if (next == ExpandNext.Blocked && owedRouted) { AIPlayerSpikeMod.Reply(\"보관: \" + OwedHostBlocked(server, player, item, n, keep, slot)); return false; }")
              && hr.IndexOf("&& owedRouted)", StringComparison.Ordinal) < hr.IndexOf("string why = StoreNoRoomText(", StringComparison.Ordinal)
              && Src("AIGoals.cs").Contains("string named = destination;") && Body(Src("AIShare.OwedStore.cs"), "internal static string OwedHostBlocked(").Contains("_owedBook.Rest(me, item.ToString(), NowMs);"),
            "host: N3 set the where (named != destination) and K5 finds no room → '보관: 아직 안 넣음 — …' (held, rests), not '넣을 상자 없음'");
    }

    // ---- review-bs Q2: a K5 route step of N3's step blocked on the walk (expanded again until none) → N3 held, the plan not stopped;
    // Q3: Apply's step 1 split while chestsort is active → the start helper takes it (StoreRouteGate: K5 for my own items too)
    static void Review()
    {
        string pr = Src("AIPlanner.StoreRoute.cs"), rb = Body(pr, "private static bool RouteBlocked(");
        int tell = rb.IndexOf("S.Plan.RouteTell(o); RouteFlush();", StringComparison.Ordinal), q2 = rb.IndexOf("if (AIShare.OwedStoreIsRouted(o.Step)) return OwedRouteStepHeld(server, player, st, o.Step);", StringComparison.Ordinal),
            stop = rb.IndexOf("return false;", Math.Max(0, q2), StringComparison.Ordinal);
        Check(tell > 0 && q2 > tell && stop > q2, "Q2: RouteBlocked's stop branch — N3's step (watched) is held instead of stopping (after the tell / flush, before 'return false')");
        string po = Src("AIPlanner.OwedStore.cs"), sh = Body(po, "private static bool OwedRouteStepHeld(");
        Check(sh.Contains("AIShare.OwedStoreEnded(origin, false);") && sh.Contains("OwedStoreHeldEnd(server, player, cur, AIShare.OwedStoreHeld(server, player, origin, true, null));") && sh.Contains("return true;") && !sh.Contains("StepCannotStart") && !sh.Contains("Registry."),
            "Q2: OwedRouteStepHeld — the item of N3's step rests 10 min, the running route step ends held (no stop, the ledger untouched)");
        // the book: N3's step stays watched while its route steps run (the route steps are other objects)
        var book = new OwedStoreBook(); var origin = new PlanStep("store", "CopperBar", 0, "chest:-76,38"); var route = new PlanStep("store", "CopperBar", 4, "chest:-81,26");
        book.Routed("Grok", origin, "CopperBar");
        Check(book.Ended("Grok", route, false, 1000) == null && book.IsRouted("Grok", origin) && book.Ended("Grok", origin, false, 1000) == "CopperBar" && book.Rested("Grok", "CopperBar", 1001),
            "Q2: a route step's own end finds no watch (as before); the held end on N3's step rests the item");
        string first = Body(po, "private static bool OwedStoreFirst(");
        int g = first.IndexOf("bool held = AIOwedStore.Gate(", StringComparison.Ordinal), q3 = first.IndexOf("if (!held && pick == OwedStorePick.Split && AITestSwitches.ChestSortActive && c.StoreRoute) { OwedStoreFirstLater(server, player, c, now); return true; }", StringComparison.Ordinal);
        Check(first.Contains("_owedFirstSplit = false;") && g > 0 && q3 > g, "Q3: step 1 split (chestsort active, marked) → OwedStoreFirstLater (true: Apply returns, no SetGoalFrom)");
        string later = Body(po, "private static void OwedStoreFirstLater(");
        Check(later.Contains("_owedFirstSplit = true;") && later.Contains("DeferReceivedFirstStep(")
              && PlannerStartScene.Run("current", "replace") == "chest-store route-store owed-routed check-routed-clean goal-routed",
            "Q3: the start helper takes it next tick (StartCurrentStep → StoreRouteGate: D-S1 → N3 → K5), the goal that ran ended");
        Check(Src("AIPlanner.cs").Contains("AIPlayerSpikeMod.Reply(_owedFirstSplit ? \"AI 계획(위쪽 LLM) 받음, 1단계 보관은 품목별로 나눠 다음 틱에 용도 상자로 정함\" :"), "Q3: Apply's words say the split, not 'held'");
    }

    static void Wiring()
    {
        string pr = Src("AIPlanner.StoreRoute.cs"), gate = Body(pr, "private static bool StoreRouteGate("), first = Body(pr, "private static bool StoreRouteFirst(");
        int dg = gate.IndexOf("if (StoreDeferGate(server, player, st)) return true;", StringComparison.Ordinal), og = gate.IndexOf("if (OwedStoreGate(server, player, st)) return true;", StringComparison.Ordinal),
            ex = gate.IndexOf("var r = AIShare.StoreRouteExpand(server, player, st, 0, out var ask);", StringComparison.Ordinal), bl = gate.IndexOf("AIShare.OwedStoreIsRouted(st)) return OwedRouteBlocked(server, player, st);", StringComparison.Ordinal);
        Check(dg > 0 && og > dg && ex > og && bl > ex, "StoreRouteGate: D-S1 → N3 → K5 expansion → N3's Blocked held");
        int fd = first.IndexOf("bool defer = AIShare.StoreDeferPick(", StringComparison.Ordinal), fo = first.IndexOf("if (!defer && AIShare.OwedStoreTurn(server, player, c, S.Plan.KindOf(c), out _, out _, out _) != OwedStorePick.AsBefore) return false;", StringComparison.Ordinal),
            fe = first.IndexOf("AIShare.StoreRouteExpand(server, player, c, 0, out ask)", StringComparison.Ordinal);
        Check(fd > 0 && fo > fd && fe > fo, "StoreRouteFirst: D-S1, then N3 hands step 1 to OwedStoreFirst before the K5 expansion (ToBaseChest · Split · Held)");
        string split = Body(Src("AIPlanner.OwedStore.cs"), "private static void OwedStoreSplit(");
        Check(split.IndexOf("foreach (var x in rest) x.StoreRoute = st.StoreRoute;", StringComparison.Ordinal) > 0 && split.IndexOf("x.StoreRoute = st.StoreRoute", StringComparison.Ordinal) < split.IndexOf("S.Plan.InsertAfterAsOwn(st, rest);", StringComparison.Ordinal),
            "OwedStoreSplit: the new steps keep the K5 mark (합칠 때 할 일 6)");
        // the deposit after: carried only from the idle and the leave deposits (C3), the sum by max (F1) — N3 adds nothing to the carried list
        string sh = Src("AIShare.Deposits.cs"), os = Src("AIShare.OwedStore.cs");
        Check(sh.Contains("sum[dit] = AIChestSortDefer.DepositSum(") && !os.Contains("_defer.") && !os.Contains("DeferBook"), "N3 never writes the D-S1 list (chest-sort-defer.txt); the deposit sums by max");
    }

    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j >= 0 && j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }
}
