// 상자분류정리 D-S1 (사용자 결정 C, 2026-11-16, work/2026-11/2026-11-15-상자분류정리/impl-ds1.md): a store with no where received outside
// every base is carried (the step ends at once, '미룸') and put into the role chests in the sorted main base, or at once when the bag is
// full. The Core rules (Core/AIChestSortDefer.cs) on made-up facts — the turn (규칙 1), the amounts (3), merging (3), the bag count and the
// puts (4), where the carried items join the deposit (5), the return when the bag is full (6), the file (3), the words (2 · 7) — and the
// wiring read from the sources: every game entry behind ChestSortActive and chestsort-defer.off (규칙 8: both off = the path before).
using System;
using System.Collections.Generic;
using System.IO;

public static class ChestSortDS1Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "SORT DS1 " + what);

    public static void Run()
    {
        Target();
        Amounts();
        Merge();
        Recount();
        F1Repro();
        Fails();
        DepositChoice();
        BagFull();
        SaveLoad();
        Words();
        Scene();
        Wiring();
        OffSame();
    }

    static DeferFacts F(string where = null, bool inBase = false, bool full = true, int bag = 5, bool on = true, bool deferOn = true, bool store = true, bool host = false)
        => new DeferFacts { On = on, DeferOn = deferOn, Store = store, Where = where, InAnyBase = inBase, MainFull = full, BagEmpty = bag, HostPlan = host };

    // ---- 규칙 1 · 6: only a marked store with no where ("" / "null"), the member in no base, the main base sorted
    static void Target()
    {
        Check(AIChestSortDefer.Pick(F()) == DeferPick.Defer, "규칙 1: no where, outside every base, the main base Full → carried");
        Check(AIChestSortDefer.Pick(F("")) == DeferPick.Defer && AIChestSortDefer.Pick(F("null")) == DeferPick.Defer, "규칙 1: where \"\" and \"null\" are no where");
        Check(AIChestSortDefer.Pick(F("chest:2,-2")) == DeferPick.AsBefore && AIChestSortDefer.Pick(F("base")) == DeferPick.AsBefore && AIChestSortDefer.Pick(F("base:area")) == DeferPick.AsBefore
              && AIChestSortDefer.Pick(F("area:0,0,8")) == DeferPick.AsBefore, "규칙 1: a store naming a chest, base, base:area or an area — as before");
        Check(AIChestSortDefer.Pick(F(inBase: true)) == DeferPick.AsBefore, "규칙 1: received inside a base (the main base or an outpost) — as before");
        Check(AIChestSortDefer.Pick(F(full: false)) == DeferPick.AsBefore, "규칙 1: the main base not sorted (not Full / none) — as before");
        Check(AIChestSortDefer.Pick(F(store: false)) == DeferPick.AsBefore, "규칙 1: a take, a code step, an unmarked store — as before");
        Check(AIChestSortDefer.Pick(F(on: false)) == DeferPick.AsBefore && AIChestSortDefer.Pick(F(deferOn: false)) == DeferPick.AsBefore, "규칙 8: chestsort off or chestsort-defer.off → as before (the A path)");
        Check(AIChestSortDefer.Pick(F(host: true)) == DeferPick.AsBefore && AIChestSortDefer.Pick(F(host: true, bag: 0)) == DeferPick.AsBefore, "review-ds1 C6: a plan answering the host's own words → as before (the A path, as /ai goal 보관)");
        Check(AIChestSortDefer.Pick(F(bag: 0)) == DeferPick.GoNow && AIChestSortDefer.Pick(F(bag: 0, inBase: true)) == DeferPick.AsBefore, "규칙 6: the bag with no empty slot → the role chests now (the A path); in a base it is not this rule's");
        Check(AIChestSortDefer.Pick(null) == DeferPick.AsBefore, "no facts → as before");
    }

    static StoreItem I(string item, int n, int slot) => new StoreItem { Item = item, N = n, Slot = slot, Stack = 999 };
    // ---- 규칙 3: what is carried — the step's item, else every storable; count / keep / slot as Expand's A
    static void Amounts()
    {
        var bag = new List<StoreItem> { I("CopperOre", 30, 10), I("Wood", 20, 11), I("CopperOre", 12, 12) };
        var all = AIChestSortDefer.Amounts(new StoreAsk(), bag);
        Check(all.Count == 2 && all[0] == ("CopperOre", 42) && all[1] == ("Wood", 20), $"규칙 3: no item → every storable, summed per item in the first slot's order ({AIChestSortDefer.ListText(all)})");
        var one = AIChestSortDefer.Amounts(new StoreAsk { Item = "Wood" }, bag);
        Check(one.Count == 1 && one[0] == ("Wood", 20), "규칙 3: an item named → that item only");
        Check(AIChestSortDefer.Amounts(new StoreAsk { Item = "CopperOre", Count = 10 }, bag)[0].n == 10, "count → no more than it");
        Check(AIChestSortDefer.Amounts(new StoreAsk { Item = "CopperOre", Keep = 5 }, bag)[0].n == 37, "keep → the bag less it");
        Check(AIChestSortDefer.Amounts(new StoreAsk { Item = "CopperOre", Count = 40, Keep = 5 }, bag)[0].n == 37 && AIChestSortDefer.Amounts(new StoreAsk { Item = "CopperOre", Count = 10, Keep = 5 }, bag)[0].n == 10, "count and keep → both hold");
        Check(AIChestSortDefer.Amounts(new StoreAsk { Item = "Wood", Keep = 25 }, bag).Count == 0, "keep above the bag → nothing (the old path's 넣을 것 없음)");
        var sl = AIChestSortDefer.Amounts(new StoreAsk { Slot = 12 }, bag);
        Check(sl.Count == 1 && sl[0] == ("CopperOre", 12), "slot named → that slot only");
        Check(AIChestSortDefer.Amounts(new StoreAsk(), new List<StoreItem>()).Count == 0 && AIChestSortDefer.Amounts(null, bag).Count == 0, "nothing in the bag / no ask → nothing carried");
        // Expand's A on the same rows (the same rule as the A path): the put amounts sum to the deferred amounts
        var rows = new List<SortChest> { ChestSortTests.C(ChestSortTests.K(1, 0), 1, 0), ChestSortTests.C(ChestSortTests.K(2, 0), 2, 0) };
        var t = new ChestRoleTable { Assigned = true }; t.Of(rows[0].Key).R[ChestGroup.Mineral] = 1; t.Of(rows[1].Key).R[ChestGroup.Block] = 1;
        var items = new List<StoreItem> { new StoreItem { Item = "CopperOre", N = 30, Stack = 999, Group = ChestGroup.Mineral, Slot = 10 }, new StoreItem { Item = "Wood", N = 20, Stack = 999, Group = ChestGroup.Block, Slot = 11 } };
        var ask = new StoreAsk { Count = 25 };
        var r = AIChestSort.Expand(ask, items, rows, t, true, 0, 0);
        int put = 0; foreach (var s in r.Steps) put += s.Count;
        int d = 0; foreach (var x in AIChestSortDefer.Amounts(ask, items)) d += x.n;
        Check(put == d && d == 45, $"규칙 3: the same A as Expand (count 25 per item: CopperOre 25 + Wood 20 = {d}, Expand put {put})");
    }

    // ---- 규칙 3: the same item carried again is merged; per member
    static void Merge()
    {
        var b = new DeferBook();
        b.Add("Claude", new[] { ("CopperOre", 12), ("Wood", 5) });
        b.Add("Claude", new[] { ("CopperOre", 8), ("Fiber", 3) });
        b.Add("Gemma", new[] { ("Wood", 7) });
        var l = b.Of("Claude");
        Check(l.Count == 3 && l[0] == ("CopperOre", 20) && l[1] == ("Wood", 5) && l[2] == ("Fiber", 3), $"규칙 3: merged ({AIChestSortDefer.ListText(l)})");
        Check(b.Count("Gemma", "Wood") == 7 && b.Count("Claude", "Wood") == 5 && !b.Has("Nobody"), "per member");
        b.Add("Claude", new[] { ("", 3), ("Stone", 0) });
        Check(b.Of("Claude").Count == 3, "an empty item / 0 is not added");
    }

    // ---- 규칙 4: min(carried, bag) — used, lost, put elsewhere: cut; 0: gone. A put into the main base takes its part (another's share first)
    static void Recount()
    {
        var b = new DeferBook();
        b.Add("Claude", new[] { ("CopperOre", 20), ("Wood", 5), ("Torch", 4) });
        var bag = new Dictionary<string, int> { ["CopperOre"] = 12, ["Wood"] = 9 };
        bool ch = b.Recount("Claude", it => bag.TryGetValue(it, out int n) ? n : 0);
        Check(ch && b.Count("Claude", "CopperOre") == 12 && b.Count("Claude", "Wood") == 5 && b.Count("Claude", "Torch") == 0 && b.Of("Claude").Count == 2, "규칙 4: cut to the bag (CopperOre 20 → 12), Wood stays 5 (the bag holds more), Torch gone (none left)");
        Check(!b.Recount("Claude", it => bag.TryGetValue(it, out int n) ? n : 0), "the same bag → no change");
        Check(b.Stored("Claude", "CopperOre", 7) == 7 && b.Count("Claude", "CopperOre") == 5, "a put into the main base takes it down");
        Check(b.Stored("Claude", "CopperOre", 99) == 5 && b.Count("Claude", "CopperOre") == 0 && b.Of("Claude").Count == 1, "more put than carried → gone, no less than 0");
        b.Recount("Claude", _ => 0);
        Check(!b.Has("Claude"), "everything gone → the member has no list");
        // review-ds1 F1: the deposit puts max(the ledger's share, the carried count) — never their sum
        Check(AIChestSortDefer.DepositSum(4, 4) == 4 && AIChestSortDefer.DepositSum(4, 3) == 4 && AIChestSortDefer.DepositSum(0, 10) == 10 && AIChestSortDefer.DepositSum(5, 0) == 5 && AIChestSortDefer.DepositSum(-1, -1) == 0,
            "F1: the deposit of a carried item is max(the ledger's share, the carried count)");
    }

    // ---- review-ds1 F1: the two repro shapes (bag CopperBar 10, surplus owed 4, outside, the main base Full) end as the A path's (853f8baf on)
    // the ledger is the real ShareRegistry (StoreConfirmed takes the ledger first); a deposit step puts min(sum, bag)
    static (int bag, int owed, int put) APath(StoreAsk ask)
    {
        var reg = new ShareRegistry(); int bag = 10, put = 0;
        reg.AddOwed("Claude", "CopperBar", 4, "", "", "test", 1);
        var a = AIChestSortDefer.Amounts(ask, new List<StoreItem> { I("CopperBar", bag, 10) });
        int n = a.Count == 0 ? 0 : a[0].n;   // the store puts its A now
        if (n > 0) { reg.StoreConfirmed("Claude", "CopperBar", n, "chest:1,0", true, 2); bag -= n; put += n; }
        int left = Math.Min(reg.OwedCount("Claude", "CopperBar"), bag);   // the deposit later puts what the ledger still holds
        if (left > 0) { reg.StoreConfirmed("Claude", "CopperBar", left, "chest:1,0", true, 3); bag -= left; put += left; }
        return (bag, reg.OwedCount("Claude", "CopperBar"), put);
    }
    static (int bag, int owed, int put, bool listed) DPath(StoreAsk ask)
    {
        var reg = new ShareRegistry(); var book = new DeferBook(); int bag = 10, put = 0;
        reg.AddOwed("Claude", "CopperBar", 4, "", "", "test", 1);
        book.Add("Claude", AIChestSortDefer.Amounts(ask, new List<StoreItem> { I("CopperBar", bag, 10) }));   // carried outside
        for (int round = 0; round < 2; round++)   // the main base's deposits (DepositSteps: the sum, the bag cut; NoteStored: the ledger, the list)
        {
            int sum = AIChestSortDefer.DepositSum(reg.OwedCount("Claude", "CopperBar"), book.Count("Claude", "CopperBar")), n = Math.Min(sum, bag);
            if (n <= 0) break;
            book.Stored("Claude", "CopperBar", n);
            reg.StoreConfirmed("Claude", "CopperBar", n, "chest:1,0", true, 2 + round); bag -= n; put += n;
            book.Recount("Claude", _ => bag);
        }
        return (bag, reg.OwedCount("Claude", "CopperBar"), put, book.Has("Claude"));
    }
    static void F1Repro()
    {
        var k = new StoreAsk { Item = "CopperBar", Keep = 6 };
        var (ab, ao, ap) = APath(k); var (db, dow, dp, dl) = DPath(k);
        Check(ab == 6 && ap == 4 && ao == 0 && db == ab && dp == ap && dow == ao && !dl, $"F1 repro keep=6: A puts {ap} (bag {ab}), D-S1 puts {dp} (bag {db}, was 8 and 2) — the same, keep 6 kept");
        var c = new StoreAsk { Item = "CopperBar", Count = 3 };
        (ab, ao, ap) = APath(c); (db, dow, dp, dl) = DPath(c);
        Check(ab == 6 && ap == 4 && ao == 0 && db == ab && dp == ap && dow == ao && !dl, $"F1 repro store 3: A puts {ap} in all (bag {ab}), D-S1 puts {dp} (bag {db}, was 7 and 3) — the same");
        var all = new StoreAsk { Item = "CopperBar" };
        (ab, ao, ap) = APath(all); (db, dow, dp, dl) = DPath(all);
        Check(ab == 0 && db == 0 && dp == ap && !dl, "F1: a store with no count / keep puts it all in both");
    }

    // ---- 규칙 5: the carried items join the deposit (DepositSteps → DepositChestIn by the roles) in the sorted main base only
    static void DepositChoice()
    {
        Check(AIChestSortDefer.DepositHere(true, true, true, true), "규칙 5: in the main base, sorted → into the deposit");
        Check(!AIChestSortDefer.DepositHere(true, true, false, true) && !AIChestSortDefer.DepositHere(true, true, true, false), "an outpost / a main base not sorted → carried on");
        Check(!AIChestSortDefer.DepositHere(false, true, true, true) && !AIChestSortDefer.DepositHere(true, false, true, true), "규칙 8: off → never");
        string share = Src("AIShare.Deposits.cs"), dep = Body(share, "public static List<PlanStep> DepositSteps(bool atBaseOnly, bool carried = false)");
        int first = dep.IndexOf("if ((owed.Count == 0 && !(carried && DeferAny())) || !m.Placed) return res;", StringComparison.Ordinal), dl = dep.IndexOf("var defer = atBaseOnly && carried ? DeferDeposits(m.Server, m.Player, dbase) : null;", StringComparison.Ordinal),
            empty = dep.IndexOf("if (owed.Count == 0 && defer == null) return res;", StringComparison.Ordinal), sum = dep.IndexOf("        if (defer != null) foreach (var (dit, dn) in defer) sum[dit] = AIChestSortDefer.DepositSum(sum.TryGetValue(dit, out int dv) ? dv : 0, dn);", StringComparison.Ordinal),
            only = dep.IndexOf("if (only != null) foreach", StringComparison.Ordinal), pick = dep.IndexOf("DepositChestInInternal(m.Server, m.Player, id, m.X, m.Y, dbase, materialPlans: mp)", StringComparison.Ordinal);
        Check(first > 0 && dl > first && empty > dl && sum > empty && only > sum && pick > only, "규칙 5: DepositSteps(true) — the carried items into the one sum per item, then the bag cut and DepositChestIn (by the roles) as for any owed item");
        Check(dep.Contains("int bag = AIInventory.Available(m.Server, m.Player, id), n = Math.Min(kv.Value, bag);"), "the bag cuts the deposit as before (min(carried, bag))");
        string d = Src("AIShare.ChestSortDefer.cs"), dd = Body(d, "internal static List<(string item, int n)> DeferDeposits(");
        Check(dd.Contains("AIChestSortDefer.DepositHere(true, true, !string.IsNullOrEmpty(main.Id) && dbase.Id == main.Id, ScopeOfBase(dbase) == ChestSortScope.Full)") && dd.Contains("DeferRecount(server, player, me, true);"), "DeferDeposits: the main base, Full, the list cut to the bag first");
        // the deposit's callers that reach it: the idle work's deposit, a new plan's front, before a step leaves the base (all DepositSteps(true))
        string ps = Src("AIPlanner.Share.cs");
        Check(Body(ps, "internal static List<PlanStep> IdleDeposits(").Contains("AIShare.DepositSteps(true, true)") && Body(ps, "private static PlanStep ShareBeforeStep(").Contains("var dep = AIShare.DepositSteps(true, true);"),
            "규칙 5 · review-ds1 C3: the idle deposit and the leave (T2) deposit put the carried items — no new deposit device");
        Check(Body(ps, "private static void ShareSetFront(").Contains("var dep = AIShare.DepositSteps(true);") && Body(ps, "internal static bool DepositFirstRecheck(").Contains("var dep = AIShare.DepositSteps(true);") && Count(ps, "DepositSteps(true, true)") == 2,
            "review-ds1 C3: a new plan's front and deposit first (B-2) leave the carried items in the bag (the ledger's share as before)");
        Check(!Body(ps, "private static void ShareAfterDone(").Contains("DepositSteps(true)"), "after a step only that step's owed (DepositSteps(false)): nothing carried there");
        // NoteStored: the carried list's line before the ledger takes its part
        string ns = Body(share, "public static void NoteStored(");
        int a = ns.IndexOf("DeferStored(x, y, item, n);", StringComparison.Ordinal), b = ns.IndexOf("Registry.StoreConfirmed(", StringComparison.Ordinal), e = ns.IndexOf("if (Registry.OwedCount(me, item.ToString()) <= 0) return;", StringComparison.Ordinal);
        Check(a > 0 && a < e && e < b, "규칙 4: a confirmed put notes the carried list before the ledger's early return and StoreConfirmed");
        string st = Body(d, "private static void DeferStored(");
        Check(st.Contains("|| b.Id != main.Id) return;") && st.Contains("int cut = _defer.Stored(me, it, n);") && !st.Contains("OwedAll"), "F1: only a put into the main base, its whole count off the list (put elsewhere: the bag count cuts it)");
        Check(st.Contains("_deferFails.Ok(me, it); _deferBackAt.Remove(me);"), "C4 · C5: a put ends the failures in a row and the return's rest");
        Check(st.Contains("            M.Deposits.Watch.Stored(it, cut);") && st.IndexOf("M.Deposits.Watch.Stored(it, cut);", StringComparison.Ordinal) > st.IndexOf("if (cut <= 0) return;", StringComparison.Ordinal), "R1: a put of a carried item tells B-1's watch (a plan deposit that put some is no failure)");
        Check(Body(share, "private static void DepositsPassed(").Contains("                DeferDepositFailed(it);   // 상자분류정리 D-S1"), "R3: a plan's deposit step passed with nothing stored counts as a carried failure (the line whole)");
        // review-ds1 C7: no deposit chest — a carried item only (no owed of it) is mine
        Check(AIChestSortDefer.NoChestWho(true) == "내가 기지에 넣기로 미룬" && AIChestSortDefer.NoChestWho(false) == "가방의 남의 몫·남는 것", "C7: the no-chest words' owner");
        Check(dep.Contains("AIPlanner.AddEventRecord(EventRecord.StorageDepositNoChest(DeferCarriedOnly(kv.Key, owed.Exists(o => o.Item == kv.Key)), kv.Key, n,") && d.Contains("internal static bool DeferCarriedOnly(string item, bool owedOf) => DeferActive && !owedOf && _defer.Count(AIAgent.Cur.Name, item) > 0;"),
            "C7: the no-chest event says '내가 기지에 넣기로 미룬' for a carried-only item; off / an owed item: the words as before");
    }

    // ---- review-ds1 C4: 3 failures in a row → let go (an event once); a put clears the count
    static void Fails()
    {
        var f = new DeferFails();
        Check(!f.Fail("Claude", "Wood") && !f.Fail("Claude", "Wood") && f.Of("Claude", "Wood") == 2 && f.Fail("Claude", "Wood") && f.Of("Claude", "Wood") == 0, "C4: the 3rd failure in a row lets it go");
        f.Fail("Claude", "Wood"); f.Fail("Claude", "Wood"); f.Ok("Claude", "Wood");
        Check(!f.Fail("Claude", "Wood") && f.Of("Gemma", "Wood") == 0, "C4: a put between them starts again; per member");
        var b = new DeferBook(); b.Add("Claude", new[] { ("Wood", 5), ("Fiber", 2) });
        Check(b.Remove("Claude", "Wood") && !b.Remove("Claude", "Wood") && b.Count("Claude", "Fiber") == 2 && AIChestSortDefer.FailMax == 3, "C4: let go → off the list, the rest stays");
        Check(AIChestSortDefer.LetGoText("Wood") == "넣을 용도 상자에 자리가 없거나 길이 없어 Wood을 그냥 들고 있음", "C4: the event words");
        string d = Src("AIShare.ChestSortDefer.cs"), df = Body(d, "internal static void DeferDepositFailed(");
        Check(Early(df, "DeferActive") && df.Contains("if (_defer.Count(me, item) <= 0) return;") && df.Contains("if (!_deferFails.Fail(me, item))") && df.Contains("_defer.Remove(me, item); _deferDirty = true; DeferSave();") && df.Contains("AIPlanner.AddEventRecord(EventRecord.StorageDeferLetGo(item), force: true);"),
            "C4: a carried item only; the 3rd → off the list, the file, one event");
        string share = Src("AIShare.Deposits.cs"), dp = Body(share, "private static void DepositsPassed(");
        Check(dp.IndexOf("DeferDepositFailed(it);", StringComparison.Ordinal) > 0 && dp.IndexOf("DeferDepositFailed(it);", StringComparison.Ordinal) < dp.IndexOf("Registry.DropSurplus(me, it)", StringComparison.Ordinal), "C4: a plan's deposit step passed with nothing stored (B-1's watch) counts");
        string cs = Src("AIBrain.CraftScript.cs");
        Check(Body(cs, "private static void IdlePick(").Contains("if (pick == null) { st.DepositEnded(false, now, P); AIShare.DeferDepositFailed(d.Item);") && Body(cs, "private static void IdleApply(").Contains("run.IdleDepositKey = c.key ?? \"\"; AIShare.DeferIdleTry(d.Item); }")
              && Body(cs, "private static void CraftScriptEnded(").Contains("AIPlanner.Idle.DepositEnded(ok, now, IdleWorkParams.Default);\n            AIShare.DeferIdleEnded(ok);") && Body(d, "internal static void DeferIdleEnded(").Contains("if (!ok) DeferDepositFailed(it);"),
            "C4: the idle deposit — no row, or its errand ended not done — counts");
        Check(Early(Body(d, "internal static void DeferIdleTry(")) || Body(d, "internal static void DeferIdleTry(").Contains("if (DeferActive)"), "C4: the idle hooks do nothing while off");
    }

    // ---- 규칙 6: the bag full while carrying, outside every base — the A path's role chest steps before the next LLM step / a new plan
    static void BagFull()
    {
        long now = 1_000_000;
        Check(AIChestSortDefer.ReturnDue(true, true, true, false, true, 0, false, null, now, 0), "규칙 6: carrying, outside, the main base sorted, no empty slot → the role chests now");
        Check(!AIChestSortDefer.ReturnDue(true, true, true, false, true, 1, false, null, now, 0), "an empty slot left → carried on");
        Check(!AIChestSortDefer.ReturnDue(true, true, false, false, true, 0, false, null, now, 0), "nothing carried → nothing");
        Check(!AIChestSortDefer.ReturnDue(true, true, true, true, true, 0, false, null, now, 0), "in a base → the deposit's own (규칙 5 / as before)");
        Check(!AIChestSortDefer.ReturnDue(true, true, true, false, true, 0, true, null, now, 0), "a plan answering the host's own words → not put in (as the deposit at a plan's front)");
        Check(!AIChestSortDefer.ReturnDue(true, true, true, false, true, 0, false, AIPlanCode.Deposit, now, 0) && !AIChestSortDefer.ReturnDue(true, true, true, false, true, 0, false, AIPlanCode.Route, now, 0), "before a code step (deposit / route / tidy) → not again");
        Check(!AIChestSortDefer.ReturnDue(true, true, true, false, true, 0, false, null, now, now - 300_000) && AIChestSortDefer.ReturnDue(true, true, true, false, true, 0, false, null, now, now - AIChestSortDefer.ReturnRestMs), "C5: tried less than 10 min ago → not again (5 min: no; 10 min: yes)");
        Check(AIChestSortDefer.ReturnRestMs == 600_000, "C5: the rest after a return that put nothing is 10 min");
        Check(!AIChestSortDefer.ReturnDue(false, true, true, false, true, 0, false, null, now, 0) && !AIChestSortDefer.ReturnDue(true, false, true, false, true, 0, false, null, now, 0), "규칙 8: off → never");
        // the wiring: the A path's expansion (StoreRouteExpand of a store with no where → the main base's role chests), as soft deposit steps
        string d = Src("AIShare.ChestSortDefer.cs"), rs = Body(d, "internal static List<PlanStep> DeferReturnSteps(");
        Check(rs.Contains("StoreRouteExpand(server, player, new PlanStep(\"store\", item, n), 0, out _)") && rs.Contains("AIStoreRoute.StepsOf(r)") && rs.Contains("_deferBackAt[me] = ms;"), "규칙 6: the same expansion as the A path, one store per carried item at its count; the try noted");
        string pr = Src("AIPlanner.StoreRoute.cs"), rb = Body(pr, "private static PlanStep DeferReturnBefore(");
        Check(rb.Contains("S.Plan.InsertBefore(S.Plan.IndexOf(st), ok, AIPlanShare.Deposit)") && rb.Contains("CheckGoal(") && rb.Contains("S.Plan.IsFirst(st)") && rb.Contains("AIPlanRules.IsHostTrigger(S.PlanTrigger)"),
            "규칙 6: put in front as deposit steps (soft: a failure passes over, the plan goes on), only those that can start, never before a step done first");
        string pl = Src("AIPlanner.cs");
        const string route = "share defer-deposit chest-return route-return owed-routed check-routed-dirty goal-routed";
        Check(PlannerStartScene.Run("next", "replace") == "advance " + route && PlannerStartScene.Run("moved", "replace") == route,
            "규칙 6: StartNextStep and StartMovedStep — after the leave deposit, before the chest and store gates");
        int sf = pl.IndexOf("            ShareSetFront(server, player);\n            DeferReturnFront(server, player);", StringComparison.Ordinal), rf = pl.IndexOf("if (StoreRouteFirst(server, player, now))", StringComparison.Ordinal);
        Check(sf > 0 && rf > sf, "규칙 6: a new plan — after the deposit at the front, before step 1's store check");
        // R5-가방가득 (the gather script): it stops the gather and asks the upper LLM — the return is put in only when a step starts or a plan comes, never inside the gather
        Check(!Src("Core/AIGatherScript.cs").Contains("AIChestSortDefer") && !Src("AIBrain.GatherScript.cs").Contains("DeferReturn"), "R5-가방가득 untouched: the gather script stops and asks; the return waits for the next step / the new plan");
    }

    // ---- 규칙 3: the world's file (K7 chest-sort-carry.txt's way)
    static void SaveLoad()
    {
        var b = new DeferBook();
        b.Add("Gemma", new[] { ("Wood", 7) });
        b.Add("Claude", new[] { ("CopperOre", 12), ("Wood", 5) });
        string text = b.Write();
        Check(text == "Claude\tCopperOre\t12\nClaude\tWood\t5\nGemma\tWood\t7\n", "규칙 3: one line a row, member \\t item \\t count, members in order");
        var c = new DeferBook(); c.Load(text);
        Check(c.Write() == text && c.Count("Claude", "CopperOre") == 12 && c.Count("Gemma", "Wood") == 7, "the file read back is the same list");
        var d = new DeferBook(); d.Load("Claude\tCopperOre\t12\r\nbad line\nClaude\t9Wood\t3\nClaude\tWood\t0\nClaude\tWood\t-2\nClaude\tFiber\tx\nClaude\tCopperOre\t3\n\n");
        Check(d.Of("Claude").Count == 1 && d.Count("Claude", "CopperOre") == 15, "a bad line is left out (no tabs, not an item, count not above 0); the same item twice is merged");
        var e = new DeferBook(); e.Load(""); Check(!e.Has("Claude") && e.Write() == "", "no file → nothing carried");
        Check(AIChestSortDefer.FileName == "chest-sort-defer.txt" && AIChestSortIdle.CarryFileName == "chest-sort-carry.txt", "its own file beside K7's carries");
        string d2 = Src("AIShare.ChestSortDefer.cs");
        Check(Body(d2, "private static void DeferLoad(").Contains("if (string.IsNullOrEmpty(w) || _deferWorld == w) return;") && Body(d2, "private static void DeferSave(").Contains("AIRecordWriter.Shared.Replace(DeferPath(_deferWorld), _defer.Write(), AIRecordWriter.Utf8, null, _ => _deferRetry = true)"),
            "규칙 3: read once a world, written off the main thread on every change (a failed write is tried again at the next tick)");
        Check(d2.Contains("System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, \"AIPlayers\", world, AIChestSortDefer.FileName)") && !Body(d2, "private static void DeferClear(").Contains("Replace("),
            "the file is AIPlayers/<world>/chest-sort-defer.txt; leaving the world clears memory only (the file stays and comes back)");
        Check(Body(Src("AIShare.ChestSort.cs"), "public static void ChestSortClear(").Contains("DeferClear();"), "the world left → DeferClear");
        // the members' scene: carried, the world left, read back, cut to the bag
        var w = new DeferBook(); w.Add("Claude", new[] { ("CopperOre", 20) }); string saved = w.Write();
        var back = new DeferBook(); back.Load(saved); back.Recount("Claude", _ => 14);
        Check(back.Count("Claude", "CopperOre") == 14, "되살림: the list comes back from the file and is cut to the bag (14 left of 20)");
    }

    // ---- 규칙 2 · 7: the words
    static void Words()
    {
        var l = new List<(string item, int n)> { ("CopperOre", 12), ("Wood", 30) };
        Check(AIChestSortDefer.DoneText(l) == "아직 안 넣음 — 기지에 들어가면 용도 상자에 넣음(들고 다님): CopperOre 12, Wood 30 — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨", "규칙 2 · C1 · C2: the step's end — 'not put yet' first, no store needed again");
        Check(AIChestSortDefer.BagText(l) == "기지에 들어가면 넣을 것: CopperOre 12, Wood 30 (써도 됨 — 쓰면 그만큼 덜 넣음)" && AIChestSortDefer.BagText(new List<(string item, int n)>()) == "", "규칙 7: me.bag_defer — usable, fewer to put; nothing carried → no field");
        var many = new List<(string item, int n)>(); for (int i = 0; i < 7; i++) many.Add(("Item" + i, i + 1));
        Check(AIChestSortDefer.ListText(many) == "Item0 1, Item1 2, Item2 3, Item3 4, Item4 5 외 2종", "a long list: the first 5 and 외 n종");
        string pr = Src("AIPlanner.StoreRoute.cs"), g = Body(pr, "private static bool StoreDeferGate(");
        Check(g.Contains("AddEventRecord(EventRecord.StorageStoreDeferDone(items, S.Plan.Source), force: true); S._planNext = true;") && g.Contains("OnGoalEnded(server, player, \"goal_done\", st.Text + \" (미룸)\", text, S.Plan.Source);"),
            "규칙 2: a step in the middle — one store: line and the next step; the last — goal_done with the words");
        Check(g.Contains("if (items == null) return false;"), "규칙 2: nothing to put → the old path (its 넣을 것 없음 words, as before)");
        Check(g.Contains("if (pick == DeferPick.GoNow) {") && Body(g, "if (pick == DeferPick.GoNow)").Contains("return false;"), "규칙 6: the bag full → on to the A path (StoreRouteExpand below)");
        string rep = Src("Core/AIReportFourZone.cs");
        string gear = Src("Core/AIReportGear.cs");
        Check(rep.Contains("AIReportGear.MeField(input.Me, input.Vitals, input.Gear, esc)") && gear.IndexOf("\\\"bag_defer\\\"", StringComparison.Ordinal) > gear.IndexOf("\\\"bag_sort\\\"", StringComparison.Ordinal) && gear.IndexOf("\\\"enemies_in_view\\\"", StringComparison.Ordinal) > gear.IndexOf("\\\"bag_defer\\\"", StringComparison.Ordinal), "규칙 7: me.bag_defer beside me.bag_sort");
        string dj = Body(Src("AIShare.ChestSortDefer.cs"), "internal static List<MeBagDeferEntry> CaptureDeferCarry(");
        Check(dj.Contains("if (raw == null || raw.Count == 0) return null;"), "nothing carried → no field (the report as before)");
    }

    // ---- the whole run on the Core parts: carried twice outside, some used, the bag full → the A path, the rest put in the main base
    static void Scene()
    {
        var b = new DeferBook(); string me = "Claude";
        var bag = new Dictionary<string, int> { ["CopperOre"] = 30, ["Wood"] = 20 };
        List<StoreItem> Bag() { var l = new List<StoreItem>(); int s = 10; foreach (var kv in bag) l.Add(I(kv.Key, kv.Value, s++)); return l; }
        Check(AIChestSortDefer.Pick(F(bag: 4)) == DeferPick.Defer, "scene 1: 'store' outside, 4 empty slots → carried");
        b.Add(me, AIChestSortDefer.Amounts(new StoreAsk(), Bag()));
        bag["CopperOre"] = 40;   // more mined
        Check(AIChestSortDefer.Pick(F(bag: 3)) == DeferPick.Defer, "scene 2: 'store CopperOre' again outside → carried");
        b.Add(me, AIChestSortDefer.Amounts(new StoreAsk { Item = "CopperOre" }, Bag()));
        Check(b.Count(me, "CopperOre") == 70, "scene 2: merged 30 + 40");
        b.Recount(me, it => bag[it]);
        Check(b.Count(me, "CopperOre") == 40 && b.Count(me, "Wood") == 20, "scene 3: cut to the bag (40)");
        bag["Wood"] = 6; b.Recount(me, it => bag[it]);   // a craft used Wood 14
        Check(b.Count(me, "Wood") == 6, "scene 4: Wood used — 6 left to put");
        Check(AIChestSortDefer.ReturnDue(true, true, b.Has(me), false, true, 0, false, null, 1_000_000, 0), "scene 5: the bag full outside → the A path's role chests now");
        // the deposit in the main base: another's share of CopperOre 5 in the ledger first, then the carried part
        int sum = AIChestSortDefer.DepositSum(5, b.Count(me, "CopperOre"));   // F1: another's share 5 inside the carried 40
        int cut = b.Stored(me, "CopperOre", Math.Min(sum, bag["CopperOre"]));
        Check(sum == 40 && cut == 40 && b.Count(me, "CopperOre") == 0, "scene 6 (F1): the deposit puts max(ledger 5, carried 40) = 40 — the whole put off the list");
        b.Stored(me, "Wood", 6);
        Check(!b.Has(me) && b.Write() == "", "scene 7: everything put — the list and its file are empty");
    }

    // ---- 규칙 8: every game entry first returns while chestsort is not active; the deferral, deposit, return and report also on chestsort-defer.off
    static void Wiring()
    {
        string d = Src("AIShare.ChestSortDefer.cs");
        var entries = new[] { "internal static DeferPick StoreDeferPick(", "internal static List<(string item, int n)> StoreDefer(", "internal static List<(string item, int n)> DeferDeposits(", "private static void DeferStored(",
            "internal static List<PlanStep> DeferReturnSteps(", "internal static List<MeBagDeferEntry> CaptureDeferCarry(", "internal static void DeferTick(" };
        var late = new List<string>(); foreach (var e in entries) { string body = Body(d, e); if (!(Early(body, "ChestSortActive") || Early(body, "DeferActive"))) late.Add(e); }
        Check(late.Count == 0, $"규칙 8: every D-S1 entry returns first when chestsort is not active ({entries.Length}; late: {string.Join(" ", late)})");
        var late2 = new List<string>(); foreach (var e in entries) { string body = Body(d, e); if (!(Early(body, "ChestSortDefer") || Early(body, "DeferActive"))) late2.Add(e); }
        Check(late2.Count == 0 && d.Contains("internal static bool DeferActive => AITestSwitches.ChestSortActive && AITestSwitches.ChestSortDefer;"), $"규칙 8: and when chestsort-defer.off is there ({string.Join(" ", late2)})");
        Check(Body(d, "internal static bool DeferAny(").Contains("DeferActive && _defer.Has(AIAgent.Cur.Name)"), "DepositSteps' first line: DeferAny is false while off (owed empty → returns as before)");
        string pr = Src("AIPlanner.StoreRoute.cs");
        string gate = Body(pr, "private static bool StoreRouteGate(");
        int ifirst = gate.IndexOf("if (S.Plan.IsFirst(st))", StringComparison.Ordinal), dg = gate.IndexOf("if (StoreDeferGate(server, player, st)) return true;", StringComparison.Ordinal), ex = gate.IndexOf("AIShare.StoreRouteExpand(server, player, st, 0, out var ask)", StringComparison.Ordinal);
        Check(Early(gate) && ifirst > 0 && dg > ifirst && ex > dg, "the step-start gate: after the marks and the step done first, before the A path's expansion (only a marked LLM store reaches it)");
        string first = Body(pr, "private static bool StoreRouteFirst(");
        Check(first.Contains("bool defer = AIShare.StoreDeferPick(server, player, c, AIPlanRules.IsHostTrigger(S.PlanTrigger)) == DeferPick.Defer;") && first.Contains("var r = defer ? null : AIShare.StoreRouteExpand(server, player, c, 0, out ask);")
              && first.IndexOf("bool ran = DeferReceivedFirstStep(", StringComparison.Ordinal) > first.IndexOf("bool defer", StringComparison.Ordinal), "step 1 carried: the goal that ran ends, the start helper ends it on the next tick (as done / blocked)");
        Check(Early(Body(pr, "private static PlanStep DeferReturnBefore(")) && Body(pr, "private static void DeferReturnFront(").Contains("AITestSwitches.ChestSortActive"), "규칙 6's hooks return first while off");
        string sw = Src("AIDecisions.cs");
        Check(sw.Contains("public static bool ChestSortDefer = true;") && sw.Contains("ChestSortDefer = !cdOff;") && sw.Contains("string cdSay = !ChestSortActive ? null :") && AIChestSortDefer.SwitchOffFile == "chestsort-defer.off",
            "규칙 8: chestsort-defer.off (기본 켬) — a SWITCH-FILE line only while chestsort is active (off: no line)");
        string share = Src("AIShare.cs");
        Check(share.Contains("        DeferTick(server, player);   // 상자분류정리 D-S1") && share.IndexOf("DeferTick(server, player);", StringComparison.Ordinal) > share.IndexOf("SortTick(server, player);", StringComparison.Ordinal), "the tick's line after K7's");
        Check(!d.Contains("ErrandRoute(") && !d.Contains("new InventorySkill") && !d.Contains("ChestRoom(") && !d.Contains("DepositChestIn("), "공통감사: no new walk / transfer / chest pick — the deposit's DepositChestIn and the A path's StoreRouteExpand only");
        Check(Count(d, "AIPlanner.AddEventRecord") == 1 && d.Contains("AIPlanner.AddEventRecord(EventRecord.StorageDeferLetGo(item), force: true);"), "one event from the game side: a carried item let go (C4); the step's end words are the planner's, the rest is me.bag_defer");
        Check(Body(pr, "private static bool StoreDeferGate(").Contains("var pick = AIShare.StoreDeferPick(server, player, st, AIPlanRules.IsHostTrigger(S.PlanTrigger));"), "C6: the gate passes whether the plan answers the host");
        // review-ds1 C8: the bones read whole (M4 · M5 · M9 · M19 · M6 · M7)
        string pk = Body(d, "internal static DeferPick StoreDeferPick(");
        Check(pk.Contains("InAnyBase = AIChestSortBase.BaseAt(p.x, p.z, out _),"), "C8 M4: the turn reads whether the member stands in a base");
        Check(pk.Contains("BagEmpty = AIBody.BagEmptySlots(server, player), HostPlan = hostPlan });"), "C8 M5: the turn reads the bag's empty slots (the bag full → GoNow)");
        Check(Body(Src("AIShare.Deposits.cs"), "public static List<PlanStep> DepositSteps(bool atBaseOnly, bool carried = false)").Contains("        if (defer != null) foreach (var (dit, dn) in defer) sum[dit] = AIChestSortDefer.DepositSum(sum.TryGetValue(dit, out int dv) ? dv : 0, dn);"), "C8 M9: the carried items' sum line whole");
        Check(Body(d, "internal static List<(string item, int n)> StoreDefer(").Contains("            _defer.Add(me, items); _deferDirty = true;"), "C8 M19: the deferral puts the items on the list");
        Check(Body(d, "internal static void DeferTick(").Contains("            DeferLoad();\n            DeferRecount(server, player, AIAgent.Cur.Name, false);"), "C8 M6: the tick reads the world's file (되살림)");
        Check(Body(d, "private static void DeferClear(").Contains("_defer.Clear(); _deferWorld = null;"), "C8 M7: leaving the world forgets the world read (the same world again reads its file, never overwrites it empty)");
    }

    // ---- 규칙 8: both off → the path of 853f8baf: the K5 gate's lines below the added one are as they were, the off branches add nothing
    static void OffSame()
    {
        string pr = Src("AIPlanner.StoreRoute.cs");
        // merge-bs: N3's line right below D-S1's, and the N3 Blocked line, between the expansion and its old lines
        Check(pr.Contains("            if (OwedStoreGate(server, player, st)) return true;   // basestock K5b N3") && pr.Contains("            var r = AIShare.StoreRouteExpand(server, player, st, 0, out var ask);\n            if (r != null && r.Next == ExpandNext.Blocked && AIShare.OwedStoreIsRouted(st)) return OwedRouteBlocked(server, player, st, r);   // merge-bs (HEAD 결정): N3's base chest step with no room by the table — held, not failed\n            if (r == null) { if (!S.Plan.RouteLater(st)) RouteFlush(); return false; }   // not the sorted base now: as named (F1: the waiting lines go)\n            return RouteAct(server, player, ref st, now, r, new StoreRouteOrigin { Step = st, Ask = ask, OriginNamed = originNamed, OriginUnused = originNamed && ask != null && ask.ForceUnused }, \"into role chests\");"),
            "규칙 8: the A path below the gate's added line is the K5 code as it was");
        // StoreRouteFirst while not deferred: r is the same StoreRouteExpand; the log words with defer false are the old ones
        string first = Body(pr, "private static bool StoreRouteFirst(");
        Check(first.Contains("{(defer ? \"no where, outside every base — carried until the main base (D-S1)\" : r.Why)}") && first.Contains("if (!defer && r == null) return false;"), "규칙 8: step 1 not carried → the same branches and words as before");
        // the report: "" when off or nothing carried — the bytes of the me line as before (SORT-K6 43 runs the report bytes)
        string dj = Body(Src("AIShare.ChestSortDefer.cs"), "internal static List<MeBagDeferEntry> CaptureDeferCarry(");
        Check(dj.Contains("if (!AITestSwitches.ChestSortActive || !AITestSwitches.ChestSortDefer) return null;"), "규칙 8: me.bag_defer omitted while either is off");
        // a fresh book (off from the start, nothing read) gives no words, no file text
        var b = new DeferBook();
        Check(AIChestSortDefer.BagText(b.Of("Claude")) == "" && b.Write() == "" && AIChestSortDefer.Pick(F(on: false)) == DeferPick.AsBefore && AIChestSortDefer.Pick(F(deferOn: false, bag: 0)) == DeferPick.AsBefore,
            "규칙 8: off — no words, no file, the turn as before (the bag full too: the A path)");
        // the off DepositSteps: the old early returns stand (owed empty → res; owed filtered empty → res) and the sum is the owed's only
        string dep = Body(Src("AIShare.Deposits.cs"), "public static List<PlanStep> DepositSteps(bool atBaseOnly, bool carried = false)");
        Check(dep.Contains("foreach (var o in owed) sum[o.Item] = (sum.TryGetValue(o.Item, out int n) ? n : 0) + o.Count;") && Count(dep, "DeferAny()") == 1 && Count(dep, "DeferDeposits(") == 1, "규칙 8: DepositSteps — the owed sum as before; the carried items only through DeferAny / DeferDeposits (false / null while off)");
    }

    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j >= 0 && j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }
    static int Count(string s, string w) { int n = 0, i = 0; while ((i = s.IndexOf(w, i, StringComparison.Ordinal)) >= 0) { n++; i += w.Length; } return n; }
    static bool Early(string body, string word = "ChestSortActive") { int i = body.IndexOf(word, StringComparison.Ordinal); return body.Length > 0 && i >= 0 && i < 300; }
}
