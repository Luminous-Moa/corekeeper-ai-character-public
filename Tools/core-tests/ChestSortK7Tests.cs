// 기지 공용 상자 분류 정리 K7 (2026-11-16, work/2026-11/2026-11-15-상자분류정리/design.md 5장 · 8-1 31 ~ 38 · 8-3 16 ~ 19): the sort (다시 정리) —
// the Core rules on made-up rows and the 18-chest base: Plan's slot count (review-k12 B4) and no gear near an enemy, the ledger's sort carry
// (8-1 36: ForMember "", mine only, the others' counts after the move as before — 8-3 17), the idle work's order (37: deposit → give → sort →
// wait, a trip before the deposits, gear deposited first), the stops (5-7), what is left alone (5-4: another's plan / take / open chest,
// the host's change, a share tied to a chest — 8-3 18), the lease, ping-pong and the LLM's sorting kept (5-5), review-k5 L1 (two groups
// into one spare) and 2-3's bundle split fixed by the sort; and the wiring read from the sources (every game entry behind ChestSortActive,
// the idle work's lines, /ai sort now|plan|off as a host command, no report line of the sort's progress).
using System;
using System.Collections.Generic;
using System.IO;

public static class ChestSortK7Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "SORT K7 " + what);
    static readonly Func<string, int> G = ChestSortTests.GroupOf, St = ChestSortTests.StackOf;
    static string K(int x, int y) => ChestSortTests.K(x, y);
    static SortChest C(int x, int y, params (string item, int n)[] items) => ChestSortTests.C(K(x, y), x, y, items);

    public static void Run()
    {
        PlanSlots();
        Ledger();
        Decide();
        Gate();
        Skips();
        LeaseAndPingPong();
        FixedBySort();
        Review7();
        Review7b();
        Wiring();
    }

    // ---- review-k12 B4: Plan's slot count — a stack-1 item takes a slot each, a stack already there only its last stack's room; no gear near an enemy
    static void PlanSlots()
    {
        // [장비] 1,0 with 3 free slots; spare 2,0 holds CopperHelm 2 and TinPickaxe 2 (stack 1)
        var gear = C(1, 0, ("TinSword", 15)); gear.Free = 3;
        var spare = C(2, 0, ("CopperHelm", 2), ("TinPickaxe", 2));
        var other = C(3, 0, ("CopperOre", 10));
        var rows = new List<SortChest> { gear, spare, other };
        var t = new ChestRoleTable { Assigned = true }; t.Of(gear.Key).R[ChestGroup.Gear] = 1; t.Of(other.Key).R[ChestGroup.Mineral] = 1;
        var m = AIChestSort.Plan(new SortPlanFacts { Chests = rows, Roles = t, GroupOf = G, StackOf = St, BagFree = 20 });
        int units = 0; foreach (var x in m.Takes) if (x.To == gear.Key) units += x.N;
        Check(m.From == spare.Key && units == 3, $"B4 probe P3: 4 stack-1 gear into a chest with 3 free slots → {units} taken (was 4)");
        // the target holds CopperHelm 1 already and has 2 free slots: a stack-1 item takes a slot each (was 4: 'Has → no new slot')
        var gear2 = C(1, 0, ("CopperHelm", 1)); gear2.Free = 2;
        var rows2 = new List<SortChest> { gear2, C(2, 0, ("CopperHelm", 2), ("TinPickaxe", 2)), C(3, 0, ("CopperOre", 10)) };
        var t2 = new ChestRoleTable { Assigned = true }; t2.Of(gear2.Key).R[ChestGroup.Gear] = 1; t2.Of(K(3, 0)).R[ChestGroup.Mineral] = 1;
        var m2 = AIChestSort.Plan(new SortPlanFacts { Chests = rows2, Roles = t2, GroupOf = G, StackOf = St, BagFree = 20 });
        int u2 = 0; foreach (var x in m2.Takes) u2 += x.N;
        Check(u2 == 2, $"B4 probe P3b: the target has CopperHelm 1 and 2 free slots → {u2} taken");
        // a stackable item fits the room of a stack already there with no free slot; a chest not seen is no target
        var ore = C(1, 0, ("CopperOre", 30)); ore.Free = 0;
        var mixed = C(2, 0, ("CopperOre", 5), ("Wood", 4));
        var blind = C(4, 0); blind.Opened = false; blind.Free = 0;
        var t3 = new ChestRoleTable { Assigned = true }; t3.Of(ore.Key).R[ChestGroup.Mineral] = 1; t3.Of(blind.Key).R[ChestGroup.Block] = 1;
        var m3 = AIChestSort.Plan(new SortPlanFacts { Chests = new List<SortChest> { ore, mixed, blind }, Roles = t3, GroupOf = G, StackOf = St, BagFree = 20 });
        Check(m3.Takes.Exists(x => x.Item == "CopperOre" && x.N == 5 && x.To == ore.Key) && !m3.Takes.Exists(x => x.To == blind.Key),
            "B4: CopperOre into its stack with no free slot; a chest not seen ([블록] 4,0) is never a target (Wood stays)");
        // two takes into one target: the second sees the slot the first took
        var mat = C(1, 0); mat.Free = 1;
        var t4 = new ChestRoleTable { Assigned = true }; t4.Of(mat.Key).R[ChestGroup.Material] = 1;
        var m4 = AIChestSort.Plan(new SortPlanFacts { Chests = new List<SortChest> { mat, C(2, 0, ("Fiber", 3), ("Slime", 3)) }, Roles = t4, GroupOf = G, StackOf = St, BagFree = 20 });
        Check(m4.Takes.Count == 1, $"B4: one free slot, two materials → one take ({m4.Takes.Count})");
        // 검수 B10: an enemy near → no gear taken
        var m5 = AIChestSort.Plan(new SortPlanFacts { Chests = rows, Roles = t, GroupOf = G, StackOf = St, BagFree = 20, NoGear = true });
        Check(!m5.Takes.Exists(x => x.Group == ChestGroup.Gear), "B10: NoGear (an enemy near / a fight) → no gear is taken");
        // the 18 chests: still the same first trip as K1 (31)
        var b = ChestSortTests.Base18(); var tb = AIChestSort.Assign(b, true, null, G, St);
        var m6 = AIChestSort.Plan(new SortPlanFacts { Chests = b, Roles = tb, GroupOf = G, StackOf = St, BagFree = 20, Memo = new SortMemo() });
        Check(m6.From == K(-2, 0) && m6.Takes.Count == 6, $"B4: the 18 chests' first trip as before (-2,0, 6 stacks) → {m6.From} {m6.Takes.Count}");
    }

    // ---- 8-1 36 · 8-3 17 (검수 A4): the sort carry in the 공용 ledger
    static ShareStock Stock(int a, int b)
    {
        var s = new ShareStock { ChestNow = a + b, ChestsKnown = true };
        s.InChest["chest:InventoryChest@-2,0"] = a; s.InChest["chest:InventoryChest@2,-2"] = b;
        return s;
    }
    static void Ledger()
    {
        var reg = new ShareRegistry();
        reg.Publish(new SharePublish { Member = "Claude", Index = 0 }, 0);
        reg.Publish(new SharePublish { Member = "Gemini", Index = 2 }, 0);
        var before = reg.Count("Claude", "CopperBar", Stock(20, 0), 1000);
        // Gemini takes CopperBar 20 out of the spare -2,0 (confirmed): a sort carry, ForMember "", for [광물] 2,-2
        reg.AddOwed("Gemini", "CopperBar", 20, "", "chest:2,-2", "정리 운반", 1000, sort: true);
        var during = reg.Count("Claude", "CopperBar", Stock(0, 0), 2000);
        Check(during.Coming == 20 && during.UsableWithComing == before.UsableWithComing && during.OthersBacked == 0,
            $"36: the carry is coming to the others (Coming {during.Coming}), their count with it as before ({before.UsableWithComing} → {during.UsableWithComing}), no one's backed share");
        Check(during.UsableNow == 0 && before.UsableNow == 20, "36: what is there now drops while carried (5-4's accepted risk; ShareInFlight is not used)");
        Check(reg.OwedForOthers("Gemini", "CopperBar") == 20 && reg.OwedCount("Gemini", "CopperBar") == 20, "36: the carrier's own plan does not use it (OwedForOthers counts it)");
        Check(reg.OwedSummed("Gemini").Count == 0, "36 (6장): the carry is not in the owed words (the sort's progress is not reported)");
        // B'11: a plain surplus row of the same item stays apart
        reg.AddOwed("Gemini", "CopperBar", 3, "", "", "남는 것", 1500);
        Check(reg.Owed("Gemini").Count == 2 && reg.SortOwed("Gemini", "CopperBar") == 20 && reg.OwedForOthers("Gemini", "CopperBar") == 20,
            "36 (재검수 B'11): a sort row and a surplus row of one item are not merged (the surplus stays mine to use)");
        // the deposit that failed lets the surplus go, never the carry
        int let = reg.DropSurplus("Gemini", "CopperBar");
        Check(let == 3 && reg.SortOwed("Gemini", "CopperBar") == 20, $"36: a deposit passed with nothing stored lets the surplus go ({let}), not the carry (검수 impl-2 B-1 not for Sort)");
        // the store confirmed into the [광물] chest: no deposit-for, nothing owed; the others' counts as before the move (8-3 17)
        int done = reg.StoreConfirmed("Gemini", "CopperBar", 20, "chest:InventoryChest@2,-2", true, 3000);
        var after = reg.Count("Claude", "CopperBar", Stock(0, 20), 3000);
        Check(done == 20 && reg.DepositFor("Claude").Count == 0 && reg.DepositFor("Gemini").Count == 0 && reg.DepositFor("").Count == 0 && reg.Owed("Gemini").Count == 0,
            "36: StoreConfirmed empties the carry and makes no DepositFor (ForMember \"\")");
        Check(after.UsableNow == before.UsableNow && after.UsableWithComing == before.UsableWithComing && after.Coming == before.Coming && after.StockNow == before.StockNow,
            $"8-3 17: after the move the others' CopperBar counts are as before (now {after.UsableNow}/{before.UsableNow}, with coming {after.UsableWithComing}/{before.UsableWithComing})");
        // another's claim stays covered: Claude claims 15 of the 20; the sorter takes only what it may (ShareTakeCap, the game side) — the counts
        reg.Publish(new SharePublish { Member = "Claude", Index = 0, Claims = new List<ShareClaim> { new ShareClaim { Item = "Wood", Count = 15 } } }, 4000);
        var cl0 = reg.Count("Claude", "Wood", new ShareStock { ChestNow = 20 }, 4000);
        reg.AddOwed("Gemini", "Wood", 5, "", "chest:-4,1", "정리 운반", 4000, sort: true);   // 5 = 20 − Claude's 15 (what Gemini may take)
        var cl1 = reg.Count("Claude", "Wood", new ShareStock { ChestNow = 15 }, 4000);
        Check(cl1.UsableNow >= 15 && cl0.UsableWithComing == cl1.UsableWithComing, $"36: a carry within what the sorter may take leaves the claimant its 15 (now {cl1.UsableNow})");
        // chestsort off (재검수 B'12): the marks go — plain surplus rows, merged with one of the same key
        reg.AddOwed("Gemini", "Wood", 2, "", "", "남는 것", 4100);
        int cleared = reg.ClearSort();
        Check(cleared == 1 && !reg.HasSort && reg.Owed("Gemini").Count == 1 && reg.OwedCount("Gemini", "Wood") == 7 && reg.OwedForOthers("Gemini", "Wood") == 0,
            "36 (재검수 B'12): off → the sort marks go, the rows merge into one surplus row (mine to use again)");
        // the bag shrank (used / dropped): the carry no higher than the bag
        reg.AddOwed("Gemini", "Fiber", 6, "", "", "정리 운반", 5000, sort: true);
        int cut = reg.CapOwed("Gemini", "Fiber", 4);
        Check(cut == 2 && reg.SortOwed("Gemini", "Fiber") == 4, "36: a carry no higher than the bag (CapOwed)");
        // the reads the sort uses
        reg.NoteSent("Claude", "CopperOre", "station:Furnace@2,-1", 3, 5000);
        reg.NoteChestTake("Claude", "Wood", "chest:InventoryChest@-4,1", 4, 20, 5000);
        var busy = reg.BusyWheres("Gemini", 5001);
        Check(busy.Contains("station:Furnace@2,-1") && busy.Contains("chest:InventoryChest@-4,1") && reg.BusyWheres("Claude", 5001).Count == 0, "5-4: another member's takes under way (InFlight · ChestTake), not my own");
    }

    // ---- 8-1 37: the idle work's order — deposit → give → sort → wait; a trip goes on before the deposits; asked only in its turn
    static IdleFacts F(bool inBase = true)
    {
        var f = new IdleFacts { Now = 10f, InBase = inBase, WaitRow = 7 };
        f.InBag = it => it == "CopperBar" || it == "Wood" ? 5 : 0;
        return f;
    }
    static IdleWorkState Idle() { var st = new IdleWorkState(); st.Start("막힘", 0f); return st; }
    static void Decide()
    {
        var P = IdleWorkParams.Default; int asked = 0;
        Func<IdleSortPick> pick = () => { asked++; return new IdleSortPick { Item = "CopperOre", Count = 3, From = "chest:-2,0", To = "chest:2,-2" }; };
        var f1 = F(); f1.Deposits.Add(("CopperBar", 5, "chest:2,-2")); f1.SortTake = pick;
        var d1 = AIIdleWork.Decide(Idle(), f1, P);
        Check(d1.Action == "deposit" && asked == 0, "37: a deposit first; the sort is not even asked (its plan is made only in its turn)");
        var f3 = F(); f3.SortTake = pick;
        var d3 = AIIdleWork.Decide(Idle(), f3, P);
        Check(d3.Action == "sort" && d3.Sort?.Item == "CopperOre" && d3.Item == "CopperOre" && asked == 1 && d3.Line.Contains("action=sort CopperOre"), $"37: nothing before it → sort ({d3.Line})");
        var f4 = F(); f4.SortTake = () => null;
        Check(AIIdleWork.Decide(Idle(), f4, P).Action == "wait", "37: the sort says not now → wait");
        var f5 = F(); f5.Deposits.Add(("CopperBar", 5, "chest:2,-2")); f5.SortTake = pick; f5.SortTripOn = true;
        Check(AIIdleWork.Decide(Idle(), f5, P).Action == "sort", "37: a trip with takes left (no gear carried) takes its next item before the deposits");
        var f6 = F(); f6.Deposits.Add(("TinSword", 1, "chest:-5,-1")); f6.InBag = _ => 1; f6.SortTake = pick; f6.SortTripOn = false;
        Check(AIIdleWork.Decide(Idle(), f6, P).Action == "deposit", "37 (검수 B10): a carried gear (the trip not on) goes into its chest at the next look");
        var f7 = F(false); f7.SortTake = pick; int before = asked;
        Check(AIIdleWork.Decide(Idle(), f7, P).Action != "sort" && asked == before, "37: outside the base no sort");
        var f8 = F(); f8.SortTake = null;
        Check(AIIdleWork.Decide(Idle(), f8, P).Action == "wait", "42: no sort (off) → the idle work as before");
        var st = Idle(); st.DepositRunning = true; var f9 = F(); f9.SortTake = pick;
        Check(AIIdleWork.Decide(st, f9, P).Action != "sort", "37: a deposit in flight → no sort take beside it");
        var st2 = Idle(); var d10 = AIIdleWork.Decide(st2, f3, P); st2.Note(d10);
        Check(st2.NowText() == "정리", $"6장: team.members.now says only '대기 작업: 정리' ({AIShareBoard.NowText(-1, 0, "", st2.NowText())})");
    }

    // ---- 5-7 the stops, 5-3 the caps
    static SortGateFacts GF() => new SortGateFacts { On = true, InBase = true, Me = "Gemini", BagFree = 10, TableLive = true, TableAgeMs = 2000 };
    static void Gate()
    {
        var r = new SortIdleRun();
        Check(r.Gate(GF(), 0f) == null, "5-7: on, in the base, bag room, a fresh table, no lease → the sort may go");
        var g = GF(); g.On = false; Check(r.Gate(g, 0f) != null, "5-7: not the sorted base (off / outpost / table not Live / no roles) → no");
        g = GF(); g.InBase = false; Check(r.Gate(g, 0f) == "기지 밖", "5-7: outside the base → no");
        g = GF(); g.Carrying = true; Check(r.Gate(g, 0f).StartsWith("운반 중"), "5-7: a carry in the bag → it goes into its chest first");
        g = GF(); g.BagFree = 2; Check(r.Gate(g, 0f).StartsWith("가방 빈 칸"), "5-7: bag free < 3 → no");
        g = GF(); g.TableAgeMs = 11_000; Check(r.Gate(g, 0f).StartsWith("상자 표가 오래됨"), "5-7: the table read more than 10 s ago → no");
        g = GF(); g.TableLive = false; Check(r.Gate(g, 0f) != null, "5-7: the table Stale → no");
        g = GF(); g.LeaseHolder = "Claude"; Check(r.Gate(g, 0f).StartsWith("다른 멤버가 정리 중"), "5-7: another holds the lease → no");
        g = GF(); g.LeaseHolder = "Gemini"; Check(r.Gate(g, 0f) == null, "5-4: my own lease → yes");
        var off = new SortIdleRun { Off = true }; Check(off.Gate(GF(), 0f).Contains("/ai sort off"), "5-2: /ai sort off → no until now");
        // 5-3: 10 trips in one idle work → 5 min rest; after it, again
        var c = new SortIdleRun(); c.IdleSeen(1f);
        for (int i = 0; i < AIChestSort.TripsPerIdle; i++) { Check0(c.Gate(GF(), 10f + i) == null); c.TripBegin(new SortMove(), "main", 10f + i); c.Trip = null; }
        string cap = c.Gate(GF(), 30f);
        Check(cap != null && cap.Contains("한 대기 상한") && c.Gate(GF(), 31f).StartsWith("쉼") && c.Gate(GF(), 30f + 300f) == null, $"5-3: 10 trips → '{cap}', 5 min rest, then again");
        // 3 minutes in one idle work → rest
        var c2 = new SortIdleRun(); c2.IdleSeen(1f); c2.TripBegin(new SortMove(), "main", 0f); c2.Trip = null;
        Check(c2.Gate(GF(), 179f) == null && c2.Gate(GF(), 181f).Contains("한 대기 상한"), "5-3: 3 minutes of one idle work → 5 min rest");
        // a new idle work starts the counts over (not the rest)
        var c3 = new SortIdleRun(); c3.IdleSeen(1f); for (int i = 0; i < 9; i++) { c3.TripBegin(new SortMove(), "main", i); c3.Trip = null; }
        c3.IdleSeen(50f);
        Check(c3.Trips == 0 && c3.Gate(GF(), 60f) == null, "5-3: another idle work → its own 10 trips");
        // two failures in a row → 120 s rest (a success between starts over)
        var f = new SortIdleRun(); var m = new SortMove(); m.Takes.Add(new SortTake { Item = "A" }); m.Takes.Add(new SortTake { Item = "B" }); m.Takes.Add(new SortTake { Item = "C" });
        f.TripBegin(m, "main", 0f); f.TakeStarted(m.Takes[0], "chest:-2,0"); f.TakeEnded(false, 1f);
        Check(f.TripOn && f.Next == 1 && f.Gate(GF(), 2f) == null, "5-7: one failure → the trip goes on with its next take");
        f.TakeSkipped(3f);
        Check(!f.TripOn && f.Gate(GF(), 4f).StartsWith("연속 실패") && f.Gate(GF(), 3f + 121f) == null, "5-7: two failures in a row → 120 s rest, the trip ends");
        var s = new SortIdleRun(); s.TripBegin(m, "main", 0f); s.TakeStarted(m.Takes[0], ""); s.TakeEnded(false, 1f); s.TakeStarted(m.Takes[1], ""); s.TakeEnded(true, 2f); s.TakeStarted(m.Takes[2], ""); s.TakeEnded(false, 3f);
        Check(s.FailRestUntil < 0f && !s.TripOn, "5-7: failure, success, failure → no rest (not in a row); the trip ends after its last take");
        // a trip in flight goes on past the caps (counted when it began); a carry while the trip is on → its next take
        var t = new SortIdleRun(); t.IdleSeen(1f); t.RestUntil = 500f; var m2 = new SortMove(); m2.Takes.Add(new SortTake { Item = "A" }); m2.Takes.Add(new SortTake { Item = "B" });
        t.Trip = m2; t.Next = 1; var gc = GF(); gc.Carrying = true;
        Check(t.Gate(gc, 100f) == null, "5-3: a trip begun goes on (rest / caps are counted when a trip begins), with its carry in the bag");
        // /ai sort now: rest and caps once; a fail rest too; off goes
        var n = new SortIdleRun { Off = true, RestUntil = 500f, FailRestUntil = 500f }; n.Now();
        Check(n.Gate(GF(), 100f) == null, "5-2: /ai sort now → the next look sorts (rest, caps, off lifted once)");
        n.TripBegin(new SortMove(), "main", 100f); n.Trip = null; n.RestUntil = 600f;
        Check(n.Gate(GF(), 101f) != null, "5-2: now is used by the trip it began (the rest holds again)");
    }
    static void Check0(bool ok) { if (!ok) Check(false, "5-3: a trip within the caps"); }

    // ---- 5-4 · 8-3 18: what the sort leaves alone
    static void Skips()
    {
        var b = ChestSortTests.Base18(); var t = AIChestSort.Assign(b, true, null, G, St);
        long now = 1_000_000;
        // the host changed -2,0 5 s ago and no member's put / take explains it
        ChestSortTests.At(b, -2, 0).ChangedMs = now - 5000;
        var sf = new SortSkipFacts { Rows = b, NowMs = now, MemberTouch = (x, y) => 0 };
        var chests = new HashSet<string>(); var pairs = new HashSet<string>(); var why = new List<string>();
        AIChestSortIdle.Skips(sf, chests, pairs, why);
        Check(chests.Contains(K(-2, 0)) && why.Exists(w => w.Contains("호스트")), "8-3 18 (5-4): the host is using -2,0 (a change 5 s ago, no member's put / take) → left alone");
        var pf = new SortPlanFacts { Chests = b, Roles = t, GroupOf = G, StackOf = St, BagFree = 20, SkipChests = chests, SkipPairs = pairs, NowMs = now };
        var m = AIChestSort.Plan(pf);
        Check(m.From != K(-2, 0) && !m.Takes.Exists(x => x.To == K(-2, 0)), $"8-3 18: the sort takes nothing out of / puts nothing into the host's chest (next {m.From})");
        // a member's take explains it; 30 s later it is free again
        Check(!AIChestSort.HostTouching(now - 5000, now - 7000, now) && AIChestSort.HostTouching(now - 5000, now - 12_000, now) && !AIChestSort.HostTouching(now - 31_000, 0, now) && !AIChestSort.HostTouching(0, 0, now),
            "5-4: a member's put / take just before the change explains it; one long before does not; a change 30 s ago or none → free");
        // another member's plan uses 2,-2 (a later step's where), its goal is at 4,1, its take at 5,0 is under way, it has 3,1 open; a deposit-for at 5,3
        b = ChestSortTests.Base18(); t = AIChestSort.Assign(b, true, null, G, St);   // no host change this time
        var sf2 = new SortSkipFacts { Rows = b, NowMs = now, OtherWheres = new List<string> { "chest:2,-2", "base", "chest:4,1" }, Busy = new List<string> { "chest:InventoryChest@5,0" }, OpenByOthers = new List<(int, int)> { (3, 1) }, Shares = new List<(string, string)> { ("chest:InventoryChest@-2,0", "CopperOre") } };
        var c2 = new HashSet<string>(); var p2 = new HashSet<string>();
        AIChestSortIdle.Skips(sf2, c2, p2, null);
        Check(c2.Contains(K(2, -2)) && c2.Contains(K(4, 1)) && c2.Contains(K(5, 0)) && c2.Contains(K(3, 1)) && c2.Count == 4 && p2.Contains(K(-2, 0) + "|CopperOre"),
            "8-3 18 (5-4): another's plan where / goal where, its take under way, its open chest → left alone ('base' names no chest); a share tied to a chest → that pair");
        var m2 = AIChestSort.Plan(new SortPlanFacts { Chests = b, Roles = t, GroupOf = G, StackOf = St, BagFree = 20, SkipChests = c2, SkipPairs = p2 });
        Check(m2.From == K(-2, 0) && !m2.Takes.Exists(x => x.Item == "CopperOre") && !m2.Takes.Exists(x => c2.Contains(x.To)),
            "8-3 18: the trip leaves CopperOre (deposited for someone) and every chest another member works at alone — the Fiber's [재료] 4,1 too");
        // 검수 B14: a claim alone does not keep an item from the sort (only the take count is capped, ShareTakeCap — the game side)
        Check(m2.Takes.Exists(x => x.Item == "Wood"), "검수 B14: another's claim on Wood does not keep it (the count is capped by ShareTakeCap)");
        // the pick's wheres
        var p = AIChestSortIdle.PickOf(new SortTake { Item = "TinSword", N = 1, Group = ChestGroup.Gear, To = K(-5, -1) }, b, K(4, 0));
        Check(p != null && p.From == "chest:4,0" && p.To == "chest:-5,-1" && p.Gear && p.Count == 1, "the pick: chest wheres the errand reads, gear marked");
    }

    // ---- 5-4 the lease · 5-3 / 5-5 ping-pong and the LLM's sorting kept
    static void LeaseAndPingPong()
    {
        var lease = new SortLease();
        Check(lease.Try("main", "Gemini", 0) && !lease.Try("main", "Grok", 1000), "35: two members at once — one sorts");
        var g = GF(); g.Me = "Grok"; g.LeaseHolder = lease.Holder("main", 1000);
        Check(new SortIdleRun().Gate(g, 1f).Contains("Gemini"), "35 · 5-7: the other member's gate says who sorts");
        Check(lease.Try("main", "Gemini", 50_000) && lease.Holder("main", 100_000) == "Gemini" && lease.Try("main", "Grok", 50_000 + AIChestSort.LeaseMs), "35: renewed at each take; free 60 s after the last");
        lease.Clear(); Check(lease.Holder("main", 0) == null, "35: the world left → no lease");
        // ping-pong: trips over the 18 chests as the game does them (the memo notes the source and the target); then a roles change by the host
        var b = ChestSortTests.Base18(); var t = AIChestSort.Assign(b, true, null, G, St);
        var memo = new SortMemo(); var moves = new List<(string item, string from, string to)>(); long now = 0;
        for (int i = 0; i < 20; i++)
        {
            var m = AIChestSort.Plan(new SortPlanFacts { Chests = b, Roles = t, GroupOf = G, StackOf = St, BagFree = 20, Memo = memo, NowMs = now });
            if (m.Takes.Count == 0) break;
            var src = b.Find(c => c.Key == m.From);
            foreach (var x in m.Takes)
            {
                src.Items[x.Item] = src.Has(x.Item) - x.N; if (src.Items[x.Item] <= 0) src.Items.Remove(x.Item);
                var dst = b.Find(c => c.Key == x.To); dst.Items[x.Item] = dst.Has(x.Item) + x.N;
                memo.Note(x.Item, m.From, now); memo.Note(x.Item, x.To, now); moves.Add((x.Item, m.From, x.To));
            }
            now += 20_000;
        }
        bool back = moves.Exists(a => moves.Exists(z => z.item == a.item && z.from == a.to && z.to == a.from));
        var audit = AIChestSort.Audit(b, t, G, St);
        Check(!back && audit.Misplaced == 0 && moves.Count > 0, $"33 · 5-5: the 18 chests sorted in {moves.Count} moves, none moved back (misplaced {audit.Misplaced})");
        Check(AIChestSort.Plan(new SortPlanFacts { Chests = b, Roles = t, GroupOf = G, StackOf = St, BagFree = 20, Memo = memo, NowMs = now }).Takes.Count == 0, "5-5: sorted → nothing more is taken (it never takes a chest's own group)");
        // the host sets [광물] 2,-2 to [블록]: what the trips put there (CopperOre) is misplaced now — not taken back out within 10 min (the memo)
        var t2 = AIChestRoles.HostSet(t, K(2, -2), ChestGroup.Block, 0);
        var m3 = AIChestSort.Plan(new SortPlanFacts { Chests = b, Roles = t2, GroupOf = G, StackOf = St, BagFree = 20, Memo = memo, NowMs = now });
        Check(!m3.Takes.Exists(x => moves.Exists(z => z.item == x.Item && z.to == m3.From)), $"33 (핑퐁): after a roles change, what a trip put in a chest is not taken out again within 10 min (next {m3.From} {m3.Takes.Count})");
        // overflow: an item in its pair chest moves only when its own chest has room
        var full = C(1, 0, ("CopperOre", 10)); full.Free = 0; var pair = C(2, 0, ("WallDirt", 10), ("TinBar", 4));
        var tp = new ChestRoleTable { Assigned = true }; tp.Of(full.Key).R[ChestGroup.Mineral] = 1; tp.Of(pair.Key).R[ChestGroup.Block] = 1;
        var mp = AIChestSort.Plan(new SortPlanFacts { Chests = new List<SortChest> { full, pair }, Roles = tp, GroupOf = G, StackOf = St, BagFree = 20 });
        full.Free = 1; var mq = AIChestSort.Plan(new SortPlanFacts { Chests = new List<SortChest> { full, pair }, Roles = tp, GroupOf = G, StackOf = St, BagFree = 20 });
        Check(mp.Takes.Count == 0 && mp.Why == "용도 상자에 자리 없음" && mq.Takes.Exists(x => x.Item == "TinBar" && x.To == full.Key), "33: TinBar in the [블록] pair chest moves only when [광물] has room");
    }

    // ---- review-k5 L1 (P1) and 2-3's bundle split: the sort fixes them
    static void FixedBySort()
    {
        // L1: CopperOre and Wood went into the same empty spare 5,1 in one deposit; CopperOre made it [광물2] — the Wood is misplaced there
        var ore = C(2, -2, ("CopperOre", 40)); ore.Free = 0; var block = C(-4, 1, ("WallDirt", 100)); block.Free = 0;
        var spare = C(5, 1, ("CopperOre", 12), ("Wood", 30));
        var t = new ChestRoleTable { Assigned = true }; t.Of(ore.Key).R[ChestGroup.Mineral] = 1; t.Of(block.Key).R[ChestGroup.Block] = 1;
        AIChestSort.TakeSpare(t, spare.Key, ChestGroup.Mineral);
        var rows = new List<SortChest> { ore, block, spare };
        Check(AIChestSort.Plan(new SortPlanFacts { Chests = rows, Roles = t, GroupOf = G, StackOf = St, BagFree = 20 }).Takes.Count == 0, "review-k5 L1: Wood mixed into [광물2] waits while [블록] is full");
        block.Free = 3;
        var m = AIChestSort.Plan(new SortPlanFacts { Chests = rows, Roles = t, GroupOf = G, StackOf = St, BagFree = 20 });
        Check(m.From == spare.Key && m.Takes.Count == 1 && m.Takes[0].Item == "Wood" && m.Takes[0].To == block.Key, "review-k5 L1: [블록] has room → the sort takes the Wood out of [광물2] 5,1 into it (CopperOre stays)");
        // 2-3 (HEAD 결정): k = 3 bundles; a new chest takes the bundle group with the fewest slots (블록) — its items left in the old chest move
        var a = C(1, 0, ("CopperOre", 5), ("TinOre", 5), ("Wood", 8), ("Fiber", 3), ("Slime", 3)); var bb = C(2, 0, ("Mushroom", 5)); var cc = C(3, 0, ("Torch", 5), ("TinSword", 1));
        var rows3 = new List<SortChest> { a, bb, cc };
        var t3 = AIChestSort.Assign(rows3, true, null, G, St);
        var d = C(4, 0); rows3.Add(d);
        t3 = AIChestSort.OnAdded(t3, rows3, d.Key, -1, G, St);
        var m3 = AIChestSort.Plan(new SortPlanFacts { Chests = rows3, Roles = t3, GroupOf = G, StackOf = St, BagFree = 20 });
        Check(t3.Rank(d.Key, ChestGroup.Block) == 1 && t3.Rank(a.Key, ChestGroup.Block) == 0 && m3.From == a.Key && m3.Takes.Count == 1 && m3.Takes[0].Item == "Wood" && m3.Takes[0].To == d.Key,
            $"2-3: the bundle split gives [블록] to the new chest; the Wood left in the old [광물·재료] chest is taken there ({t3.Label(a.Key)} → {t3.Label(d.Key)})");
        // the audit after: nothing misplaced once moved
        a.Items.Remove("Wood"); d.Items["Wood"] = 8;
        Check(AIChestSort.Audit(rows3, t3, G, St).Misplaced == 0, "38: SORT-AUDIT misplaced 0 after the move");
    }

    // ---- 독립 검수 review-k7 F1 · F2 · L1 · L2 · L3
    static void Review7()
    {
        // F1: a gear kind of my own (the member holds its CopperSword) is never taken; another gear kind is
        var gear = C(1, 0); var spare = C(2, 0, ("CopperSword", 1), ("TinSword", 1)); var ore = C(3, 0, ("CopperOre", 5));
        var t = new ChestRoleTable { Assigned = true }; t.Of(gear.Key).R[ChestGroup.Gear] = 1; t.Of(ore.Key).R[ChestGroup.Mineral] = 1;
        var pf = new SortPlanFacts { Chests = new List<SortChest> { gear, spare, ore }, Roles = t, GroupOf = G, StackOf = St, BagFree = 20 };
        pf.MineGear.Add("CopperSword");
        var m = AIChestSort.Plan(pf);
        Check(m.Takes.Exists(x => x.Item == "TinSword") && !m.Takes.Exists(x => x.Item == "CopperSword"), "review-k7 F1: Plan never takes a gear kind I own (CopperSword in my hand) — TinSword it takes");
        // F1 safety net: a slot is passed over as a carry only while the bag holds no more of the kind than the carry
        Check(AIChestSortIdle.OnlyCarry(1, 1) && AIChestSortIdle.OnlyCarry(0, 1) && !AIChestSortIdle.OnlyCarry(2, 1) && !AIChestSortIdle.OnlyCarry(1, 0) && AIChestSortIdle.OnlyCarry(30, 30) && !AIChestSortIdle.OnlyCarry(31, 30),
            "review-k7 F1: a carry of 1 with my own of the kind beside it (bag 2) → nothing of the kind is passed over");
        string sort = Src("AIShare.ChestSortIdle.cs"), body = Src("AIBody.cs"), arms = Src("AICombatArms.cs"), maint = Src("AIMaintenance.cs"), maintSalvage = Src("AIMaintenance.Salvage.cs");
        string sc = Body(sort, "internal static bool SortCarried(DynamicBuffer<ContainedObjectsBuffer> buf, ObjectID id, int end = -1)");
        Check(sc.Contains("have += AIInventory.Quantity(buf[i])") && sc.Contains("AIChestSortIdle.OnlyCarry(have, carry)") && Body(sort, "private static SortPlanFacts SortPlanFactsOf(").Contains("SortMineGear(server, player, AIAgent.Cur.Name, pf.GroupOf, pf.MineGear)")
              && Body(sort, "private static void SortMineGear(").Contains("kv.Value > Registry.SortOwed(me, kv.Key)"),
            "review-k7 F1: SortCarried compares the slots' count with the carry; Plan gets my own gear kinds (the carry left out)");
        // F2: every weapon / tool pick passes over a carry — AIBody (ChooseSlot held + hotbar, WeaponSlotForAttack, FindWeapon, BagTool),
        // the combat script's arms (Read, IsArm), the salvage (options, the step's check)
        Check(Body(body, "private static int BagTool(").Contains("AIShare.SortCarried(buf, buf[i].objectID)")
              && Body(arms, "public static List<CombatArm> Read(").Contains("AIShare.SortCarried(buf, it.objectID)") && Body(arms, "public static bool IsArm(").Contains("AIShare.SortCarried(buf, buf[slot].objectID)")
              && Body(maint, "private static List<SalvageOption> SalvageOptions(").Contains("AIShare.SortCarried(world, player, x.objectID)") && Body(maintSalvage, "private static string SalvageSlot(").Contains("AIShare.SortCarried(world, player, item.objectID)")
              && Count(body, "AIShare.SortCarried(") == 9 && Body(body, "private static bool TryReadMiningCandidate(").Contains("AIShare.SortCarried(buf, item.objectID)") && Body(body, "private static bool TryMeleeObjectSlot(").Contains("AIShare.SortCarried(buf, id)") && Body(body, "private static bool TryAttackNonMelee(").Contains("AIShare.SortCarried(buf, buf[i].objectID)")
              && Count(arms, "AIShare.SortCarried(") == 4 && Body(arms, "public static List<CombatRangedArm> ReadRanged(").Contains("AIShare.SortCarried(buf, it.objectID)") && Body(arms, "internal static bool PeekPick(").Contains("AIShare.SortCarried(buf, it.objectID)") &&
              Count(maint, "AIShare.SortCarried(") + Count(maintSalvage, "AIShare.SortCarried(") == 2,
            "review-k7 F2: the bag tool fetch (BagTool), the combat script's arms and the salvage pass over a carry");
        // L1: the carry file — written and read back, a member's rows come back no more than its bag holds
        var rows = new Dictionary<string, List<(string item, int n, string to, string dur)>> { ["Gemini"] = new List<(string, int, string, string)> { ("TinSword", 1, "chest:-5,-1", "180"), ("Wood", 30, "chest:-4,1", "") }, ["Grok"] = new List<(string, int, string, string)> { ("CopperOre", 3, "chest:2,-2", "") } };
        string text = AIChestSortIdle.CarryWrite(rows); var back = AIChestSortIdle.CarryParse(text);
        Check(back.Count == 2 && AIChestSortIdle.CarrySame(back["Gemini"], rows["Gemini"]) && AIChestSortIdle.CarrySame(back["Grok"], rows["Grok"]) && AIChestSortIdle.CarryWrite(back) == text && AIChestSortIdle.CarryParse("bad\nx\ty\tz\n").Count == 0 && AIChestSortIdle.CarryParse("").Count == 0,
            "review-k7 L1: the carry file reads back the same rows (bad lines left out)");
        Check(AIChestSortIdle.CarryBack(30, 50) == 30 && AIChestSortIdle.CarryBack(30, 12) == 12 && AIChestSortIdle.CarryBack(1, 0) == 0, "review-k7 L1: a kept carry comes back no more than the bag holds (used / dropped since: less)");
        // the scene: Gemini takes TinSword out of a spare, the world is left before its deposit; the ledger is gone (Registry.Clear) — the file
        // brings it back as a sort carry: it is not Gemini's own (OwedForOthers), and the deposit puts it
        var reg = new ShareRegistry(); reg.AddOwed("Gemini", "TinSword", 1, "", "chest:-5,-1", "정리 운반", 0, sort: true);
        int sig0 = reg.SortSig("Gemini");
        var saved = new Dictionary<string, List<(string item, int n, string to, string dur)>>(); var l = new List<(string, int, string, string)>(); foreach (var r in reg.SortRows("Gemini")) l.Add((r.Item, r.Count, r.ToChest, "")); saved["Gemini"] = l;
        string file = AIChestSortIdle.CarryWrite(saved);
        reg.Clear();
        var reg2 = new ShareRegistry(); var kept = AIChestSortIdle.CarryParse(file);
        foreach (var (item, n, to, _) in kept["Gemini"]) reg2.AddOwed("Gemini", item, AIChestSortIdle.CarryBack(n, 1), "", to, "정리 운반", 1, sort: true);
        Check(reg2.SortOwed("Gemini", "TinSword") == 1 && reg2.OwedForOthers("Gemini", "TinSword") == 1 && reg2.SortRows("Gemini")[0].ToChest == "chest:-5,-1" && reg2.SortSig("Gemini") == sig0,
            "review-k7 L1: left before its deposit → back in the next session as a sort carry for its role chest (not the member's own gear)");
        reg2.StoreConfirmed("Gemini", "TinSword", 1, "chest:InventoryChest@-5,-1", true, 2);
        Check(reg2.SortSig("Gemini") != sig0 && reg2.SortRows("Gemini").Count == 0, "review-k7 L1: the deposit changes the mark (the file is written again, without the row)");
        string keep = Body(sort, "private static void SortCarryKeep(");
        Check(keep.Contains("_sortRestored.Add(me)") && keep.Contains("int bag = AIInventory.Available(server, player, id);") && keep.Contains("AIChestSortIdle.CarryBack(n, bag) - Registry.SortOwed(me, item)") && keep.Contains("sort: true")
              && keep.Contains("if (sig == run.CarrySig && !retry) return;") && keep.Contains("AIRecordWriter.Shared.Replace(SortCarryPath(w), AIChestSortIdle.CarryWrite(_sortSaved), AIRecordWriter.Utf8, null, _ => _sortCarryRetry = true)")
              && Body(sort, "internal static void SortTick(").Contains("SortCarryOff();") && Src("AIShare.cs").Contains("        SortWithdrawn(member);")
              && !Body(sort, "private static void SortClear(").Contains("Replace("),
            "review-k7 L1: read once a world, a member's rows back at its first active tick (no more than its bag), written off the main thread at each change; off clears it; leaving the world keeps the file; a member that left gets its rows back");
        // L2: another idle work forgets a take that never started; a confirmed take is the sort's only while its own errand runs
        var run = new SortIdleRun(); run.IdleSeen(1f); var mv = new SortMove(); mv.Takes.Add(new SortTake { Item = "CopperBar" }); run.TripBegin(mv, "main", 1f);
        run.TakeStarted(mv.Takes[0], "chest:-2,0", "errand:take:CopperBar");
        run.IdleSeen(100f);
        Check(run.Taking == null && run.TakingKey == "" && run.TakingFrom == "", "review-k7 L2 (probe P5): another idle work → the take is forgotten (an LLM plan's take later is no carry)");
        string note = Body(sort, "private static void SortTakenNote(");
        Check(note.IndexOf("if (!SortTakeRunning(run)) return;", StringComparison.Ordinal) > 0 && note.IndexOf("SortTakeRunning", StringComparison.Ordinal) < note.IndexOf("Registry.AddOwed(", StringComparison.Ordinal)
              && sort.Contains("AIBody.Current.Key == run.TakingKey") && Body(sort, "internal static void SortTick(").Contains("if (run.Taking != null && !AIPlanner.Idle.Active && !SortTakeRunning(run)) run.TakeForget();"),
            "review-k7 L2: the carry only at the sort's own errand (its skill key); the idle work ended with the take never run → forgotten");
        // L3: the '10 s nothing' cache before any fact is gathered
        string next = Body(sort, "private static IdleSortPick SortNext(");
        int cache = next.IndexOf("_sortNone.TryGetValue(", StringComparison.Ordinal), facts = next.IndexOf("SortPlanFactsOf(", StringComparison.Ordinal);
        Check(cache > 0 && facts > cache, "review-k7 L3: nothing to move within 10 s → back before the facts (others' wheres, the shares, open chests) are gathered");
    }

    // ---- 재검수 review-k7b N1 · N2 · N3 · M1 · M2 · M3
    static void Review7b()
    {
        string sort = Src("AIShare.ChestSortIdle.cs");
        // N1 probe P1b: [블록] holds a CopperSword, the sorter has one only in its bag (not in hand): it is sorted now; held in hand: left for
        // another member, with its own words (not '용도 상자에 자리 없음')
        var gear = C(1, 0); var block = C(2, 0, ("WallDirt", 10), ("CopperSword", 1)); var t = new ChestRoleTable { Assigned = true };
        t.Of(gear.Key).R[ChestGroup.Gear] = 1; t.Of(block.Key).R[ChestGroup.Block] = 1;
        var rows = new List<SortChest> { gear, block };
        var bagOnly = new SortPlanFacts { Chests = rows, Roles = t, GroupOf = G, StackOf = St, BagFree = 20 };
        var m1 = AIChestSort.Plan(bagOnly);
        Check(m1.Takes.Exists(x => x.Item == "CopperSword"), "review-k7b N1 (probe P1b): the sorter's CopperSword only in its bag → the misplaced one is sorted (no member holds the kind back)");
        var inHand = new SortPlanFacts { Chests = rows, Roles = t, GroupOf = G, StackOf = St, BagFree = 20 }; inHand.MineGear.Add("CopperSword");
        var m2 = AIChestSort.Plan(inHand);
        Check(m2.Takes.Count == 0 && m2.MineSkipped == 1 && m2.Why.Contains("손에 든 장비 종류 1칸") && !m2.Why.Contains("자리 없음"), $"review-k7b N1: held in hand → left for another member, said so ('{m2.Why}')");
        var near = new SortPlanFacts { Chests = rows, Roles = t, GroupOf = G, StackOf = St, BagFree = 20, NoGear = true };
        var m3 = AIChestSort.Plan(near);
        Check(m3.Takes.Count == 0 && m3.NearSkipped == 1 && m3.Why.Contains("적이 가까워") && !m3.Why.Contains("자리 없음"), $"review-k7b N1: an enemy near → its own words ('{m3.Why}')");
        gear.Free = 0; var m4 = AIChestSort.Plan(new SortPlanFacts { Chests = rows, Roles = t, GroupOf = G, StackOf = St, BagFree = 20 });
        Check(m4.Why == "용도 상자에 자리 없음", $"review-k7b N1: no room is still '{m4.Why}'");
        // the slots that make a kind mine: a hand gear (weapon 500s, tool 600s, can 1200, seeder 1250) only in the hand; armor (100s) anywhere in
        // the main inventory (worn slots are not passed in)
        Check(AIChestSortIdle.HandGear(500) && AIChestSortIdle.HandGear(601) && AIChestSortIdle.HandGear(1200) && AIChestSortIdle.HandGear(1250) && !AIChestSortIdle.HandGear(100) && !AIChestSortIdle.HandGear(0)
              && !AIChestSortIdle.MineSlot(500, false) && AIChestSortIdle.MineSlot(500, true) && AIChestSortIdle.MineSlot(101, false),
            "review-k7b N1: a weapon / tool makes its kind mine only in my hand or chosen hand; armor in my bag does");
        string mine = Body(sort, "private static void SortMineGear(");
        Check(mine.Contains("AIBody.HeldHotbarSlot(em, player)") && mine.Contains("AIInventory.TryChosenHand(server, player, false, out int w") && mine.Contains("AIInventory.TryChosenHand(server, player, true, out int pk")
              && mine.Contains("int end = Math.Min(buf.Length, AIInventory.MainEnd(server, player));") && mine.Contains("for (int i = 0; i < end; i++)") && mine.Contains("AIChestSortIdle.MineSlot((int)info.objectType, hand.Contains(i))"),
            "review-k7b N1: my gear kinds — the main inventory only (no worn slot), a weapon / tool only in my hand / chosen hand");
        // N1 safety net agrees: a held weapon of mine with a carry of its kind → bag 2 > carry 1 → not passed over; the carry alone → passed over
        string sc = Body(sort, "internal static bool SortCarried(World server, Entity player, ObjectID id)");
        Check(!AIChestSortIdle.OnlyCarry(2, 1) && AIChestSortIdle.OnlyCarry(1, 1) && sc.Contains("AIInventory.MainEnd(server, player)"),
            "review-k7b N1: the carry check stays 'my slots ≤ the carry' (a held weapon of mine is never passed over); the gear checks count the main inventory (a worn helmet does not hide a carried one)");
        // N2: the farm tools
        string farm = Src("AIFarm.cs");
        Check(Body(farm, "public static ObjectID Hoe(").Contains("AIShare.SortCarried(buf, buf[i].objectID)") && Body(farm, "public static bool WaterCan(").Contains("AIShare.SortCarried(buf, buf[i].objectID)")
              && Body(farm, "private static List<SeedSlot> SeederSlots(").Contains("AIShare.SortCarried(w, p, x.objectID)") && Count(farm, "AIShare.SortCarried(") == 3,
            "review-k7b N2: AIFarm.Hoe, WaterCan and the seeder slots pass over a sort carry");
        // N3: a gear row keeps the state of its slots; it comes back only for slots of the same id in the same state
        var rr = new Dictionary<string, List<(string item, int n, string to, string dur)>> { ["Gemini"] = new List<(string, int, string, string)> { ("TinSword", 2, "chest:-5,-1", AIChestSortIdle.DurText(new List<int> { 87, 120 })) } };
        var back = AIChestSortIdle.CarryParse(AIChestSortIdle.CarryWrite(rr));
        Check(back["Gemini"][0].dur == "87,120" && AIChestSortIdle.CarrySame(back["Gemini"], rr["Gemini"]), "review-k7b N3: the slots' states are kept with a gear row");
        Check(AIChestSortIdle.DurMatch("87,120", new List<int> { 120, 87 }) == 2 && AIChestSortIdle.DurMatch("87,120", new List<int> { 200 }) == 0 && AIChestSortIdle.DurMatch("87,120", new List<int> { 87, 200 }) == 1
              && AIChestSortIdle.DurMatch("120,120", new List<int> { 120 }) == 1 && AIChestSortIdle.DurMatch("", new List<int> { 1 }) == 0,
            "review-k7b N3: a new TinSword of my own (another state) is not taken for the kept carry; each slot matches once");
        string keep = Body(sort, "private static void SortCarryKeep(");
        Check(keep.Contains("bag = SortSlotStates(server, player, id, all, bagOnly) ? Math.Min(bag, AIChestSortIdle.DurMatch(dur, all)) : 0;") && keep.Contains("if (!string.IsNullOrEmpty(dur))")
              && keep.Contains("dur = AIChestSortIdle.DurText(") && Body(sort, "private static bool SortSlotStates(").Contains("if (info == null || info.isStackable) return false;"),
            "review-k7b N3: saved with the carried slots' states; back only for the same state; a stacking item counts as before");
        // M1 · M2 · M3
        Check(keep.Contains("_ => _sortCarryRetry = true") && keep.Contains("bool retry = _sortCarryRetry;") && keep.Contains("_sortCarryRetry = false;"), "review-k7b M1: a failed write is written again at the next tick");
        Check(AIChestSortIdle.CarryParse("Grok\t5\t2\n").Count == 0 && AIChestSortIdle.CarryParse("Grok\tWood\t2\n").Count == 1, "review-k7b M2: an item that is a number is not read");
        Check(Body(sort, "internal static void SortTick(").Contains("if (!_sortEver) { if (_sortSaved != null && _sortSaved.Count > 0) SortCarryOff(); return; }"), "review-k7b M3: turned off with only kept rows of members never back → the file is cleared too (off from the start: nothing read)");
    }

    // ---- the wiring (8-1 37 · 42, 5-1 · 5-2 · 6장)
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
    static void Wiring()
    {
        string sort = Src("AIShare.ChestSortIdle.cs"), cs = Src("AIBrain.CraftScript.cs"), share = Src("AIShare.cs"), chat = Src("AIPlayerSpikeMod.Chat.cs"), menu = Src("AIInventoryMenu.cs"),
            body = Src("AIBody.cs"), report = Src("Core/AIReportFourZone.cs"), route = Src("AIShare.StoreRoute.cs"), cssort = Src("AIShare.ChestSort.cs"), facts = Src("AIChestSortFacts.cs");
        // 42: every game entry returns first while off
        var entries = new[] { "internal static void SortIdleFacts(", "internal static AICandidate SortRow(", "internal static void SortApplied(", "internal static void SortEnded(", "private static void SortTakenNote(", "internal static bool SortCarried(", "internal static List<MeBagSortEntry> CaptureSortCarry(", "internal static bool SortHostWord(" };
        var late = new List<string>(); foreach (var e in entries) if (!Early(Body(sort, e))) late.Add(e);
        Check(late.Count == 0, $"42: every K7 entry returns first when chestsort is not active ({entries.Length}; late: {string.Join(" ", late)})");
        string tick = Body(sort, "internal static void SortTick(");
        Check(Early(tick) && tick.IndexOf("if (!_sortEver) return;", StringComparison.Ordinal) < tick.IndexOf("Registry.ClearSort()", StringComparison.Ordinal) && tick.Contains("_sortEver = false;"), "42 · 재검수 B'12: SortTick off — nothing unless a carry was ever made; then the marks go once");
        Check(!sort.Contains("AIPlanner.AddEvent") && !sort.Contains("AIPlanner.Chat"), "6장: the sort's progress is never reported (no event, no chat words) — only SORT logs and '대기 작업: 정리'");
        // the idle work's lines (AIBrain.CraftScript)
        string pick = Body(cs, "private static void IdlePick("), apply = Body(cs, "private static void IdleApply("), ended = Body(cs, "private static void CraftScriptEnded(");
        int dep = pick.IndexOf("AIPlanner.IdleDeposits(server, player)", StringComparison.Ordinal), sf = pick.IndexOf("AIShare.SortIdleFacts(server, player, o, st, now, f);", StringComparison.Ordinal), dec = pick.IndexOf("AIIdleWork.Decide(st, f, P)", StringComparison.Ordinal);
        Check(dep >= 0 && sf > dep && dec > sf && pick.Contains("else if (d.Action == \"sort\")") && pick.Contains("AIShare.SortRow(server, player, o, d, AIBody.Current?.Key ?? \"\", now)"), "37: IdlePick — the deposits, then the sort's facts, then Decide; a sort pick becomes the take row (none: wait)");
        Check(apply.Contains("if (d.Action == \"sort\") { run.IdleSortKey = c.key ?? \"\"; AIShare.SortApplied(d.Sort, c.key ?? \"\"); }") && ended.Contains("srun.IdleSortKey != \"\" && s.Key == srun.IdleSortKey") && ended.Contains("AIShare.SortEnded("),
            "5-1: the take errand started (its key) and ended (SortEnded) — the idle work's own skill");
        // 5-1: the carry is made at the confirmed take (NoteTaken), every put / take notes the chest (5-4)
        string nt = Body(Src("AIShare.Deposits.cs"), "public static void NoteTaken(");
        Check(nt.IndexOf("SortTakenNote(key, item, n);", StringComparison.Ordinal) > 0 && nt.IndexOf("SortTakenNote(", StringComparison.Ordinal) < nt.IndexOf("Registry.TakeConfirmed(", StringComparison.Ordinal), "5-1: NoteTaken's added line makes the sort carry (ForMember \"\", Sort) at the confirmed take");
        Check(Body(sort, "private static void SortTakenNote(").Contains("Registry.AddOwed(me, item.ToString(), n, \"\", to, ") && Body(sort, "private static void SortTakenNote(").Contains("sort: true"), "36: the carry row — ForMember \"\", sort");
        string sr = Body(route, "private static void ChestStoredRole(");
        Check(sr.Contains("SortTouch(x, y);") && sr.IndexOf("SortTouch", StringComparison.Ordinal) > sr.IndexOf("ChestSortActive", StringComparison.Ordinal), "5-4: every confirmed put notes the chest (a member's change, not the host's)");
        Check(share.Contains("        SortTick(server, player);   // 상자분류정리 K7") && Body(cssort, "public static void ChestSortClear(").Contains("SortClear();"), "the tick's line; the world left clears the sort's statics");
        // 5-1: the take errand — no goal, IdleStoreRow's take form, ShareTakeCap; the errand places' KnownChests as they were (BSTC-menu 5)
        string take = Body(menu, "internal static AICandidate IdleTakeRow(");
        Check(take.Contains("AIInventory.ShareTakeCap(memory.tile, item, seen, math.min(want, seen))") && take.Contains("ErrandLeaf(world, player, frame, \"errand_take\", item, count)") && !take.Contains("AIGoals.SetGoal") && Count(menu, "AIBase.KnownChests()") == 5,
            "5-1: IdleTakeRow — a take errand with no goal, the count through ShareTakeCap (others' plan shares stay), the errand places' KnownChests count as it was");
        // review-k12 B6: /ai sort now|plan|off is a host command (before the test-command gate), facts stays a test command
        string disp = Body(chat, "private static void Dispatch(");
        int hw = disp.IndexOf("if (arg == \"sort\" && AIShare.SortHostWord(parts))", StringComparison.Ordinal), gate = disp.IndexOf("if (AIBody.IsTestCommand(arg) && !AIBody.TestCommandsOn", StringComparison.Ordinal);
        Check(hw > 0 && hw < gate && Early(Body(sort, "internal static bool SortHostWord(")) && Body(Src("AIBody.cs"), "public static readonly string[] TestCommands").Contains("\"sort\","),
            "review-k12 B6: /ai <member> sort now|plan|off goes before the test-command gate (active only); 'sort facts' stays behind testcmds.on");
        Check(facts.Contains("AITestSwitches.ChestSortActive ? \"[시험용] /ai sort facts [물건] — 상자 분류(6갈래)에 쓰는 게임 사실. 다시 정리: /ai <멤버> sort now|plan|off\" : \"[시험용] /ai sort facts [물건] — 상자 분류(6갈래)에 쓰는 게임 사실. 정리 동작(now·plan·off)은 아직 없음\""),
            "42: the facts command's usage words as before while off");
        // 검수 B10: a carried item is no weapon / tool of mine (the three hand picks), the report's bag says '정리 운반 중'
        Check(Count(body, "AIShare.SortCarried(") == 9 && Body(body, "internal static ObjectID FindWeapon(World server, Entity player, out bool broken)").Contains("AIShare.SortCarried(buf, buf[i].objectID)")
              && Body(body, "internal static int WeaponSlotForAttack(").Contains("AIShare.SortCarried(buf, buf[i].objectID)") && Body(body, "internal static int ChooseSlot(").Contains("!AIShare.SortCarried(buf, buf[held].objectID)"),
            "검수 B10: FindWeapon, WeaponSlotForAttack's bag and ChooseSlot (held and hotbar) pass over a sort carry");
        string gear = Src("Core/AIReportGear.cs");
        Check(report.Contains("AIReportGear.MeField(input.Me, input.Vitals, input.Gear, esc)") && gear.IndexOf("\\\"bag_sort\\\"", StringComparison.Ordinal) > gear.IndexOf("\\\"bag_outside\\\"", StringComparison.Ordinal) && gear.IndexOf("\\\"bag_defer\\\"", StringComparison.Ordinal) > gear.IndexOf("\\\"bag_sort\\\"", StringComparison.Ordinal) && gear.IndexOf("\\\"enemies_in_view\\\"", StringComparison.Ordinal) > gear.IndexOf("\\\"bag_defer\\\"", StringComparison.Ordinal), "5-1: me.bag_sort beside me.bag (D-S1: me.bag_defer after it) ('정리 운반 중'; omitted while off or nothing carried)");
        string cj = Body(sort, "internal static List<MeBagSortEntry> CaptureSortCarry(");
        Check(cj.Contains("return list.Count == 0 ? null : list;") && gear.Contains("정리 운반 중"), "42: no carry → no field (the report as before)");
        // 5-6: the plan only in its turn and not again on the same table; PERF names
        string next = Body(sort, "private static IdleSortPick SortNext(");
        Check(next.Contains("using (AIFrameProf.S(\"chestsort.plan\")) m = AIChestSort.Plan(pf);") && next.Contains("ms - none >= 0 && ms - none < SortNoneMs") && cssort.Contains("using var prof = AIFrameProf.S(\"chestsort.place\");"),
            "5-6: Plan timed (chestsort.plan) and not made again within 10 s when nothing was to move; the place check timed (chestsort.place)");
        Check(Body(sort, "internal static void SortIdleFacts(").Contains("if (!asked) { asked = true; res = SortNext("), "5-6: the sort asked once a look at most");
        // the deposit after a take: the 공용 ledger's own path (DepositSteps → DepositChestIn by the roles), its planned chest first
        Check(Body(sort, "private static void SortDepositWheres(").Contains("AIChestSortIdle.Skips(") && Body(sort, "private static void SortDepositWheres(").Contains("Math.Min(count, room)"), "5-1 · 5-4: a carry goes into its trip's chest when it still has room and nobody works there");
        // no new walk or transfer (공통감사 '이미 공유'): the take is an InventorySkill errand, the deposit the idle deposit
        Check(!sort.Contains("new InventorySkill") && !sort.Contains("ErrandRoute(") && !sort.Contains("ChestRoom("), "공통감사: no new transfer / way / room code — the errand, DepositChestIn and the table's Room");
    }
}
