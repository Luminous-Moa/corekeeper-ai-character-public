// The main base's quick stack while waiting (the slot lock way; Core/AIQuickStackRules.cs): the entities the press sends to in the
// game's own order, the slot classes, the game's send repeated with its own room arithmetic, the gain, the start (at the look and again
// right before it), the lock → press → unlock states with the upper limit that gives back only the wait, the landing and its ledger
// rows, the idle work's and ⑥'s order, the event line, and the wiring of the game side (read from the sources).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class QuickStackTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "QSTACK " + what);
    static string Src(string f) => BagTidyTests.Src(f);
    static string Tool(params string[] rel) => File.ReadAllText(Path.Combine(new[] { Repo.Root, "Tools" }.Concat(rel).ToArray())).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int a = src.IndexOf(head, StringComparison.Ordinal); if (a < 0) return "";
        int b = src.IndexOf("\n    }\n", a, StringComparison.Ordinal); return b < 0 ? src.Substring(a) : src.Substring(a, b - a);
    }
    static int At(string s, string w) => s.IndexOf(w, StringComparison.Ordinal);
    static int Count(string s, string w) { int n = 0, i = 0; while ((i = s.IndexOf(w, i, StringComparison.Ordinal)) >= 0) { n++; i += w.Length; } return n; }

    static QsSlot S(int slot, string item, int amount, ShareKind kind = ShareKind.Material, bool main = true, int variation = 0, bool stack = true,
        bool owed = false, bool carry = false, bool hand = false, bool foretold = false, bool locked = false)
        => new QsSlot { Slot = slot, Item = item, Amount = amount, Kind = kind, Main = main, Variation = variation, Stackable = stack, OwedOthers = owed, UnusedCarry = carry, Hand = hand, Foretold = foretold, Locked = locked };
    static QsChest C(string id, bool approved, params (string item, int amount)[] slots)
    {
        var c = new QsChest { Id = id, Where = "chest:Chest@" + id, Approved = approved };
        foreach (var s in slots) c.Slots.Add(new QsChestSlot { Item = s.item, Amount = s.amount });
        return c;
    }
    static Dictionary<string, int> Put(params (string item, int n)[] rows) { var d = new Dictionary<string, int>(StringComparer.Ordinal); foreach (var r in rows) d[r.item] = r.n; return d; }
    static List<(string item, int count)> Tidy(params (string item, int n)[] rows) { var l = new List<(string item, int count)>(); foreach (var r in rows) l.Add((r.item, r.n)); return l; }
    static string Cls(QsPlan p, int slot) => p.Class.TryGetValue(slot, out var c) ? c.ToString() : "-";
    static QsTickFacts F(float now, bool consumed, string abort, params int[] locked) => new QsTickFacts { Now = now, InFlightConsumed = consumed, Abort = abort, LockedNow = new List<int>(locked) };
    static QsHit H(int key, float d, float x, float z) => new QsHit { Key = key, Distance = d, X = x, Z = z };
    static List<int> First(List<QsHit> hits, out bool ok) { var l = new List<int>(); ok = AIQuickStackRules.FirstHits(hits, AIQuickStackRules.MaxChests, l); return l; }
    static string Keys(List<QsHit> hits, List<int> idx) => string.Join(",", idx.Select(i => hits[i].Key));

    public static void Run()
    {
        Receivers();
        Classes();
        SendAndGain();
        Start();
        States();
        Landing();
        IdleOrder();
        EventLine();
        Wiring();
    }

    // ---- the entities the press sends to: the game's order of what its query found, the first 20
    static void Receivers()
    {
        // R1. the game's comparison of two hits (InventoryUtility.EntityDistance.CompareTo)
        Check(AIQuickStackRules.CompareHits(H(1, 5f, 3f, 0f), H(2, 5f, 2f, 0f)) > 0 && AIQuickStackRules.CompareHits(H(1, 5f, 2f, 4f), H(2, 5f, 2f, 1f)) > 0
            && AIQuickStackRules.CompareHits(H(1, 5f, 2f, 1f), H(1, 5f, 2f, 1f)) == 0
            && AIQuickStackRules.CompareHits(H(1, 5.049f, 2f, 0f), H(2, 5f, 3f, 0f)) < 0 && AIQuickStackRules.CompareHits(H(1, 5.051f, 2f, 0f), H(2, 5f, 3f, 0f)) > 0
            && AIQuickStackRules.DistanceMargin == 0.05f,
            "R1. two hits: the same distance — the smaller x first, then the smaller z; 0.049 apart — still by x (the farther one first when its x is smaller); 0.051 apart — the nearer first");

        // R2. 19 / 20 / 21 entities at distances well apart, handed over farthest first: the nearest 20 in order, whatever their x
        List<QsHit> Ring(int n) { var l = new List<QsHit>(); for (int i = n - 1; i >= 0; i--) l.Add(H(i, 1f + i * 0.2f, 100 - i, 0f)); return l; }
        string Upto(int n) => string.Join(",", Enumerable.Range(0, n));
        var r19 = Ring(19); var f19 = First(r19, out bool ok19); var r20 = Ring(20); var f20 = First(r20, out bool ok20); var r21 = Ring(21); var f21 = First(r21, out bool ok21);
        var none = First(new List<QsHit>(), out bool okNone);
        Check(ok19 && Keys(r19, f19) == Upto(19) && ok20 && Keys(r20, f20) == Upto(20) && ok21 && f21.Count == 20 && Keys(r21, f21) == Upto(20) && okNone && none.Count == 0
            && !AIQuickStackRules.FirstHits(null, 20, new List<int>()) && AIQuickStackRules.MaxChests == 20,
            $"R2. 19 found: all 19; 20: all 20; 21: the nearest 20 — the 21st is left out ({Keys(r21, f21)}); none found: none");

        // R3. the 20th place between two entities: the nearer one with the larger x, the other farther by d with the smaller x
        List<QsHit> Edge(float d) { var l = Ring(19); l.Add(H(100, 6f, 8f, 0f)); l.Add(H(200, 6f + d, 7f, 0f)); return l; }
        string Last(float d) { var h = Edge(d); var f = First(h, out bool ok); return ok && f.Count == 20 ? h[f[19]].Key.ToString() : "?"; }
        Check(Last(0f) == "200" && Last(0.049f) == "200" && Last(0.051f) == "100",
            $"R3. the 20th of 21: the same distance or 0.049 apart — the one with the smaller x takes it though it is farther ({Last(0f)}, {Last(0.049f)}); 0.051 apart — the nearer one ({Last(0.051f)})");

        // R4. that 20th entity is one that is not approved (it holds Wood); the nearer one is an approved chest (it holds Stone). The
        //     slots are classed by the 20 the game sends to — a slot the unapproved 20th could take is locked, not left to fly
        QsPlan EdgePlan(float d)
        {
            var hits = Edge(d); var first = First(hits, out _);
            var chests = first.Select(i => hits[i].Key == 200 ? C("u200", false, ("Wood", 5), ("", 0)) : hits[i].Key == 100 ? C("a100", true, ("Stone", 5), ("", 0)) : C("c" + hits[i].Key, true, ("", 0))).ToList();
            return AIQuickStackRules.Plan(new List<QsSlot> { S(10, "Wood", 40), S(11, "Stone", 20) }, Put(("Wood", 40), ("Stone", 20)), chests, Tidy(("Wood", 40), ("Stone", 20)));
        }
        var within = EdgePlan(0.049f); var past = EdgePlan(0.051f);
        Check(Cls(within, 10) == "Lock" && Cls(within, 11) == "Leave" && within.Sends.Count == 0 && Cls(past, 10) == "Leave" && Cls(past, 11) == "Send",
            $"R4. the unapproved entity is the game's 20th (0.049 apart): Wood is locked ({Cls(within, 10)}), Stone has no taker in the 20 ({Cls(within, 11)}); 0.051 apart the approved chest is the 20th: Stone goes, Wood has no taker ({Cls(past, 10)}, {Cls(past, 11)})");

        // R5. the comparison is not transitive: distances each within the margin of the next, the x running against them — no order
        //     any sort gives alike, so none is given; the same chain with the x running along is one order; two hits of one entity
        //     may stand either way; two entities on one spot at one distance cannot be told apart
        var cycle = new List<QsHit> { H(1, 5.00f, 3f, 0f), H(2, 5.04f, 2f, 0f), H(3, 5.08f, 1f, 0f) };
        var chain = new List<QsHit> { H(3, 5.08f, 3f, 0f), H(1, 5.00f, 1f, 0f), H(2, 5.04f, 2f, 0f) };
        var twice = new List<QsHit> { H(7, 5.00f, 1f, 2f), H(8, 6f, 0f, 0f), H(7, 5.03f, 1f, 2f) };
        var spot = new List<QsHit> { H(7, 5.00f, 1f, 2f), H(9, 5.03f, 1f, 2f) };
        var fCycle = First(cycle, out bool okCycle); var fChain = First(chain, out bool okChain); var fTwice = First(twice, out bool okTwice); First(spot, out bool okSpot);
        Check(!okCycle && fCycle.Count == 0 && okChain && Keys(chain, fChain) == "1,2,3" && okTwice && fTwice.Count == 3 && twice[fTwice[2]].Key == 8 && !okSpot,
            "R5. a chain of near-equal distances whose x runs against them has no one order: not given (the round is given up); the same chain with x running along: 1,2,3; one entity hit twice: taken");
    }

    // ---- the slot classes
    static void Classes()
    {
        // 1. the slots kept whatever the tidy's count says
        Check(AIQuickStackRules.FixedWhy(S(45, "Wood", 10, main: false)) != null && AIQuickStackRules.FixedWhy(S(11, "Wood", 10, variation: 3)) != null
            && AIQuickStackRules.FixedWhy(S(1, "Mushroom", 5, ShareKind.Food)) != null && AIQuickStackRules.FixedWhy(S(2, "HealingPotion", 2, ShareKind.Healing)) != null
            && AIQuickStackRules.FixedWhy(S(12, "Furnace", 1, ShareKind.Station)) != null && AIQuickStackRules.FixedWhy(S(13, "CopperBar", 4, owed: true)) != null
            && AIQuickStackRules.FixedWhy(S(14, "CopperBar", 4, carry: true)) != null && AIQuickStackRules.FixedWhy(S(0, "Wood", 4, hand: true)) != null
            && AIQuickStackRules.FixedWhy(S(15, "CopperSword", 300, ShareKind.Weapon, stack: false)) != null
            && AIQuickStackRules.FixedWhy(S(3, "Torch", 20, ShareKind.Torch)) != null && AIQuickStackRules.FixedWhy(S(3, "Torch", 20, ShareKind.Torch, foretold: true)) == null
            && AIQuickStackRules.FixedWhy(S(16, "Wood", 10)) == null,
            "1. fixed: a pouch slot, a variation, food, a healing item, a station, another's share, a marked carry, the hand, what does not stack, a torch not foretold; a foretold torch and a plain material are not");

        // 2. the tidy's count over the main bag only: hotbar first, then the bag, the slot the count ends in whole; a pouch slot never stands in
        var wood = new List<QsSlot> { S(15, "Wood", 50), S(12, "Wood", 100), S(3, "Wood", 30), S(45, "Wood", 999, main: false) };
        var k50 = AIQuickStackRules.Kept(wood, Put(("Wood", 130)));   // 180 in the main bag, 130 put → 50 stay
        var kAll = AIQuickStackRules.Kept(wood, Put());
        var kNone = AIQuickStackRules.Kept(wood, Put(("Wood", 180)));
        Check(k50.ContainsKey(3) && k50.ContainsKey(12) && !k50.ContainsKey(15) && k50.ContainsKey(45)
            && kAll.ContainsKey(3) && kAll.ContainsKey(12) && kAll.ContainsKey(15) && !kNone.ContainsKey(3) && !kNone.ContainsKey(12) && !kNone.ContainsKey(15) && kNone.ContainsKey(45),
            "2. Wood 30 + 100 + 50 with 130 put: the hotbar 30 and the whole 100 stay, the 50 goes; nothing put: all stay; all put: none stays; the pouch slot stays either way");

        // 3. the classes by the keys the entities in reach hold
        var slots = new List<QsSlot>
        {
            S(1, "Mushroom", 5, ShareKind.Food), S(2, "HeartBerry", 3, ShareKind.Food),
            S(10, "CopperOre", 40), S(11, "TinOre", 20), S(12, "Stone", 60), S(13, "Fiber", 9), S(14, "Wood", 100), S(3, "Wood", 30),
            S(4, "Torch", 20, ShareKind.Torch), S(5, "Torch", 8, ShareKind.Torch, foretold: true),
        };
        var put = Put(("Mushroom", 5), ("CopperOre", 40), ("TinOre", 20), ("Stone", 60), ("Fiber", 9), ("Wood", 100), ("Torch", 28));
        var chests = new List<QsChest>
        {
            C("1,0", true, ("CopperOre", 10), ("Wood", 5), ("Torch", 1), ("", 0), ("", 0), ("", 0)),
            C("2,0", true, ("TinOre", 10), ("Stone", 1), ("", 0)),
            C("pot", false, ("Mushroom", 2), ("Stone", 3), ("", 0)),
        };
        var p = AIQuickStackRules.Classify(slots, put, chests);
        Check(Cls(p, 1) == "Lock" && Cls(p, 2) == "Leave", "3a. food is kept even with stash 0: locked when any entity holds its key (the pot), left alone when none does");
        Check(Cls(p, 10) == "Send" && Cls(p, 11) == "Send" && Cls(p, 13) == "Leave", "3b. a surplus slot whose key only approved chests hold goes; one whose key nobody holds stays unlocked");
        Check(Cls(p, 12) == "Lock", "3c. a surplus slot whose key an unapproved entity holds too (Stone: a role chest and the pot) is locked");
        Check(Cls(p, 3) == "Lock" && Cls(p, 14) == "Send", "3d. Wood 130 with 100 put: the hotbar 30 is kept and locked, the bag's 100 goes");
        Check(Cls(p, 4) == "Lock" && Cls(p, 5) == "Send", "3e. a torch not foretold is locked; the foretold one is the tidy's surplus and goes");
    }

    // ---- the game's send and the gain
    static void SendAndGain()
    {
        // 4. the game adds a new stack's room whole and does not take off what went into it: the next slot of the same item is sent as if
        //    that room were still there
        var slots = new List<QsSlot> { S(10, "Wood", 5000), S(11, "Wood", 9000) };
        var chests = new List<QsChest> { C("1,0", true, ("Wood", 9990), ("", 0)) };
        var spill = new HashSet<int>();
        var sends = AIQuickStackRules.Simulate(slots, new HashSet<int>(), chests, spill);
        Check(sends.Count == 2 && sends[0].Slot == 10 && sends[0].Amount == 5000 && sends[1].Slot == 11 && sends[1].Amount == 9000 && spill.Count == 1 && spill.Contains(11),
            $"4a. Wood 5000 then 9000 into a chest with room 9 and one free slot: the game sends both whole ({string.Join(",", sends.Select(x => x.Amount))}); the second does not fit the chest's real room");
        var plan = AIQuickStackRules.Plan(slots, Put(("Wood", 14000)), chests, Tidy(("Wood", 14000)));
        Check(Cls(plan, 11) == "Lock" && plan.RoomLocked.Contains(11) && plan.Sends.Count == 1 && plan.Sends[0].Amount == 5000 && plan.LockSlots.SequenceEqual(new[] { 11 }) && plan.Gain == 0,
            "4b. the slot that would overflow is locked too; what is left of the row is not emptied whole (gain 0)");
        // a locked slot is passed over; what does not stack takes a free slot each; slots go in the game's order (the main bag, ascending)
        var order = AIQuickStackRules.Simulate(new List<QsSlot> { S(12, "Stone", 5), S(10, "Stone", 7), S(11, "Stone", 9, locked: true) }, new HashSet<int> { 11 }, new List<QsChest> { C("1,0", true, ("Stone", 1)) });
        Check(order.Count == 2 && order[0].Slot == 10 && order[1].Slot == 12, "4c. the send goes slot by slot ascending and passes over a locked slot");
        var two = AIQuickStackRules.Simulate(new List<QsSlot> { S(10, "Stone", 9998) }, new HashSet<int>(), new List<QsChest> { C("1,0", true, ("Stone", 9990)), C("2,0", true, ("Stone", 1)) });
        Check(two.Count == 2 && two[0].Chest == 0 && two[0].Amount == 9 && two[1].Chest == 1 && two[1].Amount == 9989, "4d. a chest with no free slot takes what its stack holds; the rest goes on to the next chest");

        // 5. the gain: the tidy's rows the press empties whole (the main bag's rows; two or more to start)
        var bag = new List<QsSlot> { S(10, "CopperOre", 40), S(11, "TinOre", 20), S(12, "Wood", 100), S(3, "Wood", 30) };
        var role = new List<QsChest> { C("1,0", true, ("CopperOre", 1), ("TinOre", 1), ("Wood", 1), ("", 0)) };
        var g2 = AIQuickStackRules.Plan(bag, Put(("CopperOre", 40), ("TinOre", 20), ("Wood", 100)), role, Tidy(("CopperOre", 40), ("TinOre", 20), ("Wood", 100)));
        var g1 = AIQuickStackRules.Plan(bag, Put(("CopperOre", 40), ("TinOre", 10), ("Wood", 50)), role, Tidy(("CopperOre", 40), ("TinOre", 10), ("Wood", 50)));
        Check(g2.Gain == 3 && g1.Gain == 1 && AIQuickStackRules.MinGain == 2,
            $"5. every row emptied: gain {g2.Gain}; rows whose count ends inside a slot keep that slot (TinOre 20 with 10 put, Wood with 50 put): gain {g1.Gain} — under two, no round");

        // 6. right before the press: a slot classed Lock that reads unlocked stops the press; a kept slot nobody could take is no alarm
        var before = new List<QsSlot> { S(1, "Mushroom", 5, ShareKind.Food), S(2, "HeartBerry", 3, ShareKind.Food), S(10, "CopperOre", 40) };
        var pot = new List<QsChest> { C("pot", false, ("Mushroom", 2)), C("1,0", true, ("CopperOre", 1)) };
        var p6 = AIQuickStackRules.Classify(before, Put(("CopperOre", 40)), pot);
        bool missing = AIQuickStackRules.LockMissing(p6, before);
        before[0].Locked = true;
        Check(missing && !AIQuickStackRules.LockMissing(p6, before), "6. Mushroom unlocked with the pot holding it: no press; once it is locked the unlocked HeartBerry (no entity holds it) does not stop the press");
    }

    // ---- the start
    static void Start()
    {
        QsStartFacts Ok() => new QsStartFacts { SortActive = true, InMainBase = true, InCharge = true, TidyRows = 2 };
        var cases = new (string name, Action<QsStartFacts> set)[]
        {
            ("off", f => f.SortActive = false), ("busy", f => f.Busy = true), ("owns", f => f.Owns = true), ("round done", f => f.RoundDone = true), ("outside", f => f.InMainBase = false), ("not waiting", f => f.InCharge = false),
            ("fight", f => f.Combat = true), ("enemy", f => f.Enemies = 1), ("report", f => f.ReportBusy = true), ("tidy errand", f => f.TidyBusy = true), ("deposit", f => f.DepositRunning = true),
            ("wait errand", f => f.TidyWaitRunning = true), ("a skill", f => f.SkillRunning = true), ("owed rows", f => f.OwedRows = 1), ("one row", f => f.TidyRows = 1),
            ("locked", f => f.LockedSlots = 1), ("others", f => f.OthersBusy = true),
        };
        var bad = new List<string>();
        foreach (var c in cases) { var f = Ok(); c.set(f); if (AIQuickStackRules.StartWhy(f) == null) bad.Add(c.name); }
        var locked = Ok(); locked.LockedSlots = 2;
        var owning = Ok(); owning.Owns = true; owning.RoundDone = true;
        Check(AIQuickStackRules.StartWhy(Ok()) == null && bad.Count == 0 && AIQuickStackRules.StartWhy(locked) == AIQuickStackRules.LockedWhy && AIQuickStackRules.StartWhy(owning) == AIQuickStackRules.OwnsWhy,
            $"7. the start: every condition alone stops it ({cases.Length}{(bad.Count > 0 ? "; passed: " + string.Join(", ", bad) : "")}); a slot already locked gives its own reason (logged once a wait); locks a round before still owns stop it too");
        // right before the round starts, a frame after its look: read again — another member's start, a slot locked meanwhile
        Check(AIQuickStackRules.BeginWhy(true, false, false, false, 0) == null && AIQuickStackRules.BeginWhy(false, false, false, false, 0) != null
            && AIQuickStackRules.BeginWhy(true, true, false, false, 0) != null && AIQuickStackRules.BeginWhy(true, false, true, false, 0) == AIQuickStackRules.OwnsWhy
            && AIQuickStackRules.BeginWhy(true, false, false, true, 0) == AIQuickStackRules.OthersWhy && AIQuickStackRules.BeginWhy(true, false, false, false, 1) == AIQuickStackRules.LockedWhy,
            "7b. the start itself: nothing found, a round of mine running or still owning locks, another member busy since the look, a slot locked since the look — each refuses it");
        // the deposits still to make at this base come first: owed items that go into a chest here and are in the bag, each once
        var owed = new List<(string item, int count, bool here)> { ("CopperBar", 4, true), ("CopperBar", 2, true), ("TinBar", 3, false), ("Wood", 0, true), ("Glass", 5, true) };
        Check(AIQuickStackRules.OwedRows(owed, it => it == "Glass" ? 0 : 9) == 1 && AIQuickStackRules.OwedRows(owed, it => 9) == 2 && AIQuickStackRules.OwedRows(null, it => 9) == 0 && AIQuickStackRules.OwedRows(owed, null) == 0,
            "7c. owed rows: CopperBar once (two entries), not TinBar (another base's chest), not Wood (nothing owed), not Glass while it is not in the bag");
        // the other members: a round of theirs, a chest skill of theirs in the main base or within the press's reach of me
        var others = new List<QsOther> { new QsOther { X = 100, Y = 100 } };
        bool none = AIQuickStackRules.OthersBlock(others, 0, 0);
        others[0].QuickStackBusy = true; bool round = AIQuickStackRules.OthersBlock(others, 0, 0);
        others[0].QuickStackBusy = false; others[0].ChestSkillRunning = true; bool far = AIQuickStackRules.OthersBlock(others, 0, 0);
        others[0].InMainBase = true; bool inBase = AIQuickStackRules.OthersBlock(others, 0, 0);
        others[0].InMainBase = false; others[0].X = 9; others[0].Y = 0; bool near = AIQuickStackRules.OthersBlock(others, 0, 0);
        Check(!none && round && !far && inBase && near, "8. another member's round, or its running chest skill in the main base or near the chests in reach, holds the start; a chest skill far away does not");
        Check(AIQuickStackRules.AbortWhy(false, 0, false, false, true, false, false, false) == null && AIQuickStackRules.AbortWhy(true, 0, false, false, true, false, false, false) != null
            && AIQuickStackRules.AbortWhy(false, 1, false, false, true, false, false, false) != null && AIQuickStackRules.AbortWhy(false, 0, true, false, true, false, false, false) != null
            && AIQuickStackRules.AbortWhy(false, 0, false, true, true, false, false, false) != null && AIQuickStackRules.AbortWhy(false, 0, false, false, false, false, false, false) != null
            && AIQuickStackRules.AbortWhy(false, 0, false, false, true, true, false, false) != null && AIQuickStackRules.AbortWhy(false, 0, false, false, true, false, true, false) != null
            && AIQuickStackRules.AbortWhy(false, 0, false, false, true, false, false, true) != null
            && !AIQuickStackRules.MovedAway(0.3f, 0f, 0f, 0f) && AIQuickStackRules.MovedAway(0.5f, 0f, 0f, 0f),
            "9. while locking: a fight, an enemy in view, a goal or plan, the host's stop, leaving the base, a report on the way, a skill, half a tile off the start — each takes the locks off without a press");
    }

    // ---- the states
    static void States()
    {
        // 10. lock one slot at a time, each only after the server applied the one before; then the press, the landing, the unlock
        var st = new QsState();
        st.Begin(new[] { 3, 12 }, 0f, 0f, 0f);
        var o1 = st.Step(F(0.1f, false, null));
        st.Posted(o1.Post, o1.Slot, 0.1f);
        var o2 = st.Step(F(0.2f, false, null));
        var o3 = st.Step(F(0.3f, true, null, 3));
        st.Posted(o3.Post, o3.Slot, 0.3f);
        var o4 = st.Step(F(0.4f, true, null, 3, 12));
        Check(st.RoundDone && o1.Post == QsRequest.Lock && o1.Slot == 3 && o2.Post == QsRequest.None && !o2.Press && o3.Post == QsRequest.Lock && o3.Slot == 12
            && o4.Press && o4.Post == QsRequest.None && st.Phase == QsPhase.Pressing && st.HoldsReflex && st.Busy && st.Owns && st.PostedSlots.SetEquals(new[] { 3, 12 }),
            "10a. locking: one toggle in flight at a time, the next slot only after the first is applied; every slot locked → the press, the same tick; the slots toggled are kept");
        st.Posted(QsRequest.QuickStack, -1, 0.4f);
        var o5 = st.Step(F(0.5f, false, null, 3, 12));
        var o6 = st.Step(F(0.6f, true, null, 3, 12));
        Check(o5.Post == QsRequest.None && !o5.Settle && st.Pressed && st.Phase == QsPhase.SettleAndUnlock && !st.HoldsReflex && o6.Settle && o6.Post == QsRequest.Unlock && o6.Slot == 3,
            "10b. the press in flight: nothing is unlocked; once applied the landing is read and the first locked slot is unlocked");
        st.Posted(o6.Post, o6.Slot, 0.6f);
        var o7 = st.Step(F(0.7f, true, null, 12));
        st.Posted(o7.Post, o7.Slot, 0.7f);
        var o8 = st.Step(F(0.8f, true, null));
        bool busyAt8 = st.Busy;
        st.LandedNow();
        var o9 = st.Step(F(0.9f, false, null));
        Check(o7.Post == QsRequest.Unlock && o7.Slot == 12 && o8.Settle && !o8.Ended && busyAt8 && o9.Ended && !o9.Timeout && st.Phase == QsPhase.None && !st.Busy && !st.Owns && st.PostedSlots.Count == 0 && st.RoundDone,
            "10c. every lock off and the landing not read yet: the round goes on; landed: it ends and owns nothing (this wait has had its round)");

        // 11. a stop right after a toggle was posted: nothing is judged or ended before the server applied it — then it is unlocked
        var ab = new QsState();
        ab.Begin(new[] { 3 }, 0f, 0f, 0f);
        var a1 = ab.Step(F(0.1f, false, null)); ab.Posted(a1.Post, a1.Slot, 0.1f);
        var a2 = ab.Step(F(0.2f, false, "전투"));               // the toggle not applied yet: the slot still reads unlocked
        var a3 = ab.Step(F(0.3f, false, null));
        var a4 = ab.Step(F(0.4f, true, null, 3));               // applied: the slot is locked now
        ab.Posted(a4.Post, a4.Slot, 0.4f);
        var a5 = ab.Step(F(0.5f, true, null));
        Check(ab.Phase == QsPhase.None && a2.Post == QsRequest.None && !a2.Ended && !a2.Press && a3.Post == QsRequest.None && !a3.Ended && a4.Post == QsRequest.Unlock && a4.Slot == 3 && !a4.Press && a5.Ended && ab.EndWhy == "전투",
            "11. a fight right after a lock toggle was posted: no press, no end while it is in flight; when it lands the slot is unlocked, then the round ends");

        // 12. the time to lock grows with the slots; past it the locks come off without a press
        var slow = new QsState(); var many = Enumerable.Range(10, 20).ToArray();
        slow.Begin(many, 0f, 0f, 0f);
        var s1 = slow.Step(F(4.9f, false, null));
        var s2 = slow.Step(F(5.1f, false, null, 10));
        Check(AIQuickStackRules.LockSeconds(0) == 2f && Math.Abs(AIQuickStackRules.LockSeconds(20) - 5f) < 0.001f && s1.Post == QsRequest.Lock && slow.Phase == QsPhase.UnlockOnly && s2.Post == QsRequest.Unlock && s2.Slot == 10 && !s2.Press,
            "12. 20 slots: 5 seconds to lock; past it the round takes the locks off and does not press");

        // 13. the check before the press failed: the locks come off, nothing is pressed
        var re = new QsState();
        re.Begin(new[] { 3 }, 0f, 0f, 0f);
        var r1 = re.Step(F(0.1f, false, null, 3));
        re.ToUnlockOnly("잠가야 할 칸이 풀려 있음", 0.1f);
        var r2 = re.Step(F(0.2f, false, null, 3));
        Check(r1.Press && re.Phase == QsPhase.UnlockOnly && !re.Pressed && r2.Post == QsRequest.Unlock && !r2.Press && !r2.Settle, "13. the press's own re-read failed: unlock only, no press, no landing");

        // 14. the unlock's upper limit gives back only the wait: the request in flight, the slots toggled and the ownership of the
        //     locks stay — a save still masks them, the unlock goes on in the background and never posts over a request not applied
        var up = new QsState();
        up.Begin(new[] { 3 }, 0f, 0f, 0f);
        up.Step(F(0.1f, false, null, 3)); up.ToUnlockOnly("x", 10f);
        var u1 = up.Step(F(39f, false, null, 3)); up.Posted(u1.Post, u1.Slot, 39f);
        var u2 = up.Step(F(40.5f, false, null, 3));                     // past the limit with the unlock still in flight
        bool gaveBack = u1.Post == QsRequest.Unlock && u2.Ended && u2.Timeout && u2.Post == QsRequest.None && up.Phase == QsPhase.None && !up.Busy
            && up.Owns && up.InFlight == QsRequest.Unlock && up.PostedSlots.Contains(3) && AIQuickStackRules.MasksSave(up.Busy, up.Owns);
        var u3 = up.Step(F(41f, false, null, 3));                       // still not applied: nothing is posted over it
        bool ownsAt3 = up.Owns;
        var u4 = up.Step(F(42f, true, null));                           // applied: the slot reads unlocked — only now is the round let go
        Check(gaveBack && u3.Post == QsRequest.None && !u3.Released && ownsAt3 && u4.Released && !u4.Ended && u4.Post == QsRequest.None && !up.Owns && up.InFlight == QsRequest.None
            && up.PostedSlots.Count == 0 && !AIQuickStackRules.MasksSave(up.Busy, up.Owns) && AIQuickStackRules.UnlockMaxSeconds == 30f,
            "14. 30 seconds of unlocking without an end: the wait and the other members are given back (busy false), the locks are not (owns true, a save still masks them); the unlock in flight is waited for, and the round is let go only when the locks read off");

        // 14b. a lock toggle that the server applies only after the upper limit: the slot it locks late is still the round's — it is
        //      unlocked then, and until then a save masks it
        var late = new QsState();
        late.Begin(new[] { 3 }, 0f, 0f, 0f);
        var l1 = late.Step(F(0.1f, false, null)); late.Posted(l1.Post, l1.Slot, 0.1f);     // lock 3 posted, not applied
        var l2 = late.Step(F(2.2f, false, null)); var phase2 = late.Phase;                 // the time to lock is over: unlock only — and nothing is judged over the toggle in flight
        var l3 = late.Step(F(32.3f, false, null));                                         // the upper limit with that toggle still in flight
        bool keeps = l1.Post == QsRequest.Lock && phase2 == QsPhase.UnlockOnly && l2.Post == QsRequest.None && !l2.Ended && l3.Timeout && !late.Busy && late.Owns && late.InFlight == QsRequest.Lock
            && AIQuickStackRules.MasksSave(late.Busy, late.Owns) && AIQuickStackRules.InLockScope(3, new List<int>(), late.PostedSlots);
        var l4 = late.Step(F(33f, false, null));                                           // the slot still reads unlocked: not taken as done
        bool ownsAt4 = late.Owns;
        var l5 = late.Step(F(34f, true, null, 3)); late.Posted(l5.Post, l5.Slot, 34f);     // the lock lands now: the slot is locked — its unlock is posted
        var l6 = late.Step(F(35f, false, null, 3));
        var l7 = late.Step(F(36f, true, null));
        Check(keeps && l4.Post == QsRequest.None && !l4.Released && ownsAt4 && l5.Post == QsRequest.Unlock && l5.Slot == 3 && l6.Post == QsRequest.None && !l6.Released && l7.Released && !late.Owns,
            "14b. a lock toggle applied after the upper limit: the round still owns it (a save in between masks slot 3 though it reads unlocked then locked), unlocks it when it lands, and is let go after that");

        // 14c. a pouch taken off in the middle of a round: its locked slot is carried no more, but it is a slot the round toggled —
        //      still in the scope the unlock and the save read
        var pouch = new QsState();
        pouch.Begin(new[] { 3, 45 }, 0f, 0f, 0f);
        var q1 = pouch.Step(F(0.1f, false, null)); pouch.Posted(q1.Post, q1.Slot, 0.1f);
        var q2 = pouch.Step(F(0.2f, true, null, 3)); pouch.Posted(q2.Post, q2.Slot, 0.2f);
        var carried = new List<int> { 0, 1, 2, 3, 10, 11 };                                // the bag without the pouch's slots
        bool scope = AIQuickStackRules.InLockScope(45, carried, pouch.PostedSlots) && AIQuickStackRules.InLockScope(3, carried, pouch.PostedSlots) && AIQuickStackRules.InLockScope(10, carried, pouch.PostedSlots)
            && !AIQuickStackRules.InLockScope(46, carried, pouch.PostedSlots) && !AIQuickStackRules.InLockScope(45, carried, null) && !AIQuickStackRules.InLockScope(45, null, null);
        var q3 = pouch.Step(F(0.3f, true, "다른 행동이 시작됨", 3, 45)); pouch.Posted(q3.Post, q3.Slot, 0.3f);
        var q4 = pouch.Step(F(0.4f, true, null, 45)); pouch.Posted(q4.Post, q4.Slot, 0.4f);
        var q5 = pouch.Step(F(0.5f, true, null));
        Check(q2.Post == QsRequest.Lock && q2.Slot == 45 && scope && q3.Post == QsRequest.Unlock && q3.Slot == 3 && !q3.Press && q4.Post == QsRequest.Unlock && q4.Slot == 45 && q5.Ended && !pouch.Owns,
            "14c. a pouch slot the round locked stays in its lock scope after the pouch is taken off (the carried slots no longer hold it): it is unlocked like the others before the round ends");

        // 15. a press not applied within its time: the locks stay on until it is
        var pr = new QsState();
        pr.Begin(new int[0], 0f, 0f, 0f);
        var p1 = pr.Step(F(0.1f, false, null)); pr.Posted(QsRequest.QuickStack, -1, 0.1f);
        var p2 = pr.Step(F(6.2f, false, null, 3));
        var p3 = pr.Step(F(6.3f, false, null, 3));
        var p4 = pr.Step(F(6.4f, true, null, 3));
        Check(p1.Press && pr.Phase == QsPhase.SettleAndUnlock && p2.Post == QsRequest.None && p3.Post == QsRequest.None && !p3.Settle && p4.Settle && p4.Post == QsRequest.Unlock && pr.Pressed && AIQuickStackRules.PressSeconds == 6f,
            "15. the press still in flight after 6 seconds: nothing is unlocked or read until the server applied it");

        // 16. 'a round holds the wait' (busy: a phase) and 'a round owns locks' (from its start until they read off) are two things;
        //     a save masks while either holds; a slot someone else locked outside a round is neither, and is never unlocked
        var idle = new QsState();
        var i1 = idle.Step(F(1f, false, null, 5));
        var begun = new QsState(); begun.Begin(new[] { 3 }, 0f, 0f, 0f);
        Check(!idle.Busy && !idle.Owns && i1.Post == QsRequest.None && !i1.Released && !i1.Ended && begun.Busy && begun.Owns
            && AIQuickStackRules.MasksSave(true, true) && AIQuickStackRules.MasksSave(true, false) && AIQuickStackRules.MasksSave(false, true) && !AIQuickStackRules.MasksSave(false, false),
            "16. busy is a phase, owning is the locks: together from the start, apart only after the upper limit; a save masks while either holds; a slot locked outside any round (slot 5) is left alone");
        // 16b. right before the press: a request that changes the bag and is not applied yet holds it (asked again each tick, the
        //      reflexes still held) until its time is over; the overlaps are watched from the press's posting to the landing read
        var hold = new QsState(); hold.Begin(new int[0], 0f, 0f, 0f);
        var h1 = hold.Step(F(0.1f, false, null)); var h2 = hold.Step(F(0.2f, false, null));
        Check(AIQuickStackRules.PressGate(false, 1f, 6f) == QsPressGate.Go && AIQuickStackRules.PressGate(true, 1f, 6f) == QsPressGate.Hold && AIQuickStackRules.PressGate(true, 6f, 6f) == QsPressGate.Hold
            && AIQuickStackRules.PressGate(true, 6.1f, 6f) == QsPressGate.GiveUp && h1.Press && h2.Press && hold.Phase == QsPhase.Pressing && hold.HoldsReflex && hold.PhaseDeadline > 6f,
            "16b. a bag request not applied yet: the press waits and is asked again the next tick (no reflex meanwhile); past the press's time it is given up");
        Check(AIQuickStackRules.WatchOverlap(QsPhase.Pressing, QsRequest.QuickStack, false, false) && !AIQuickStackRules.WatchOverlap(QsPhase.Pressing, QsRequest.None, false, false)
            && !AIQuickStackRules.WatchOverlap(QsPhase.Locking, QsRequest.Lock, false, false) && AIQuickStackRules.WatchOverlap(QsPhase.SettleAndUnlock, QsRequest.None, true, false)
            && AIQuickStackRules.WatchOverlap(QsPhase.SettleAndUnlock, QsRequest.QuickStack, false, false) && !AIQuickStackRules.WatchOverlap(QsPhase.SettleAndUnlock, QsRequest.None, true, true)
            && !AIQuickStackRules.WatchOverlap(QsPhase.UnlockOnly, QsRequest.Unlock, false, false) && !AIQuickStackRules.WatchOverlap(QsPhase.None, QsRequest.None, false, false),
            "16c. the overlaps are watched while the press is posted and not applied, and on until the landing is read — not while locking, not when nothing was pressed, not after the landing");
        // ⑥ stays open through a round and its every-second wake waits for the round's end
        Check(AIQuickStackRules.KeepsWait(false, true) && AIQuickStackRules.KeepsWait(true, false) && !AIQuickStackRules.KeepsWait(false, false)
            && !AIQuickStackRules.WakeWait(true, true, false, false, true) && AIQuickStackRules.WakeWait(true, false, false, false, true) && !AIQuickStackRules.WakeWait(false, false, false, false, true)
            && !AIQuickStackRules.WakeWait(true, false, true, false, true) && !AIQuickStackRules.WakeWait(true, false, false, true, true) && !AIQuickStackRules.WakeWait(true, false, false, false, false),
            "17. ⑥: a round keeps it open with nothing left to put; no wake while the round runs; after it, the wake as before (something to put, nothing running, no report, in charge)");
    }

    // ---- the landing
    static void Landing()
    {
        var a = C("a", true); var b = C("b", true);
        QsLandFacts Facts(Dictionary<(string, int), int> bagNow, Dictionary<string, Dictionary<(string, int), int>> now, bool timedOut = false, params string[] overlap)
        {
            var before = new Dictionary<string, Dictionary<(string, int), int>> { ["a"] = new Dictionary<(string, int), int> { [("Wood", 0)] = 5 }, ["b"] = new Dictionary<(string, int), int> { [("CopperOre", 0)] = 1 } };
            return new QsLandFacts
            {
                Sent = new List<QsSnapKey> { new QsSnapKey { Item = "Wood", Before = 100 }, new QsSnapKey { Item = "CopperOre", Before = 40 } },
                BagNow = (i, v) => bagNow.TryGetValue((i, v), out int n) ? n : 0, Chests = new List<QsChest> { a, b },
                ChestBefore = id => before.TryGetValue(id, out var d) ? d : null, ChestNow = id => now.TryGetValue(id, out var d) ? d : null,
                Overlap = new HashSet<string>(overlap), TimedOut = timedOut,
            };
        }
        Dictionary<(string, int), int> Bag(int wood, int ore) => new Dictionary<(string, int), int> { [("Wood", 0)] = wood, [("CopperOre", 0)] = ore };
        Dictionary<string, Dictionary<(string, int), int>> Now(int woodA, int oreB, int stoneA = 0, int oreA = 0)
        {
            var d = new Dictionary<string, Dictionary<(string, int), int>> { ["a"] = new Dictionary<(string, int), int> { [("Wood", 0)] = woodA }, ["b"] = new Dictionary<(string, int), int> { [("CopperOre", 0)] = oreB } };
            if (stoneA > 0) d["a"][("Stone", 0)] = stoneA;
            if (oreA > 0) d["a"][("CopperOre", 0)] = oreA;
            return d;
        }
        string Rows(QsLanding r) => string.Join(",", r.Stored.Select(x => $"{x.item} {x.n}@{x.chest}"));

        var none = AIQuickStackRules.Land(Facts(Bag(100, 40), Now(5, 1)));
        Check(none.Done && !none.Any && none.Stored.Count == 0, "18. nothing left the bag: done, no ledger row, no event");
        // every kind must be seen landed: another kind's increase does not stand in for one still in the air
        var partly = AIQuickStackRules.Land(Facts(Bag(60, 28), Now(45, 1 + 10)));
        var hidden = AIQuickStackRules.Land(Facts(Bag(60, 40 - 0), Now(5, 1)));
        var sumOnly = AIQuickStackRules.Land(new QsLandFacts
        {
            Sent = new List<QsSnapKey> { new QsSnapKey { Item = "Wood", Before = 100 }, new QsSnapKey { Item = "CopperOre", Before = 40 } },
            BagNow = (i, v) => i == "Wood" ? 60 : 30, Chests = new List<QsChest> { a, b },
            ChestBefore = id => new Dictionary<(string, int), int>(), ChestNow = id => id == "b" ? new Dictionary<(string, int), int> { [("CopperOre", 0)] = 50 } : new Dictionary<(string, int), int>(),
        });
        Check(!partly.Done && !hidden.Done && !sumOnly.Done,
            "19. Wood 40 landed but CopperOre 10 of 12 only: not landed yet; Wood 40 gone and CopperOre grown by 50 in a chest (the sum is enough, Wood's own is 0): not landed");
        var all = AIQuickStackRules.Land(Facts(Bag(60, 28), Now(45, 13)));
        Check(all.Done && all.Any && Rows(all) == "Wood 40@a,CopperOre 12@b" && all.Kinds == 2 && all.Count == 52 && all.Chests == 2 && all.UnknownCount == 0
            && all.TidyPuts.Count == 2 && all.TidyPuts[0].item == "CopperOre" && all.TidyPuts[0].where == b.Where && all.TidyPuts[1].where == a.Where,
            $"20. every kind landed: the ledger rows are each chest's own increase ({Rows(all)}); the tidy's put note names the chest it was seen in");
        var late = AIQuickStackRules.Land(Facts(Bag(60, 28), Now(45, 11), timedOut: true));
        Check(late.Done && Rows(late) == "Wood 40@a,CopperOre 10@b" && late.UnknownKinds == 1 && late.UnknownCount == 2 && late.Count == 52,
            "21. 6 seconds on: what was seen is settled (CopperOre 10 of 12), the rest is said as not seen to land");
        var over = AIQuickStackRules.Land(Facts(Bag(60, 28), Now(45, 13), false, "a"));
        Check(over.Done && Rows(over) == "CopperOre 12@b" && over.UnknownKinds == 1 && over.UnknownCount == 40 && over.Chests == 2,
            "22. a chest skill (another member's, or my own new goal's) worked at chest a meanwhile: no ledger row for a, its 40 said as not seen to land");
        var foreign = AIQuickStackRules.Land(Facts(Bag(60, 28), Now(45, 13, stoneA: 7)));
        var more = AIQuickStackRules.Land(Facts(Bag(60, 28), Now(45 + 20, 13)));
        Check(Rows(foreign) == "CopperOre 12@b" && Rows(more) == "CopperOre 12@b" && more.UnknownCount == 40,
            "23. the host put something in meanwhile — a kind I did not send grew in the chest, or more Wood grew than I sent: that chest's / kind's ledger row is left out");
        var split = AIQuickStackRules.Land(Facts(Bag(100, 28), Now(5, 1 + 5, oreA: 7)));
        int total = split.Stored.Sum(x => x.n);
        Check(split.Done && total == 12 && split.Stored.All(x => x.n <= 7) && split.TidyPuts.Count == 1 && split.TidyPuts[0].where == a.Where,
            $"24. one kind into two chests: each row is no more than that chest's increase, their sum what I sent ({Rows(split)}); the put note names the chest that took the most");
        var unapproved = C("pot", false);
        var stray = AIQuickStackRules.Land(new QsLandFacts
        {
            Sent = new List<QsSnapKey> { new QsSnapKey { Item = "Wood", Before = 10 } }, BagNow = (i, v) => 0, Chests = new List<QsChest> { unapproved },
            ChestBefore = id => new Dictionary<(string, int), int>(), ChestNow = id => new Dictionary<(string, int), int> { [("Wood", 0)] = 10 },
        });
        Check(stray.Done && stray.Stored.Count == 0 && stray.UnknownCount == 10, "25. an increase in an entity that is not an approved chest is never a ledger row");
    }

    // ---- the idle work's and ⑥'s order
    static void IdleOrder()
    {
        var P = IdleWorkParams.Default;
        IdleWorkState On() { var s = new IdleWorkState(); s.Start("시험", 0f); return s; }
        int asked = 0;
        IdleFacts Facts(bool ready)
        {
            var f = new IdleFacts { InBase = true, InBag = i => 5, QuickStackReady = () => { asked++; return ready; } };
            f.Tidy.Add(("Wood", 5, "chest:1,0")); f.Tidy.Add(("Stone", 5, "chest:2,0"));
            return f;
        }
        // a round that runs stands before the sort trip, the deposit and the tidy
        var busy = Facts(false); busy.QuickStackBusy = true; busy.SortTripOn = true; busy.SortTake = () => new IdleSortPick { Item = "Wood", From = "chest:3,0", To = "chest:1,0", Count = 1 };
        busy.Deposits.Add(("CopperBar", 2, "chest:4,0"));
        var dBusy = AIIdleWork.Decide(On(), busy, P);
        Check(dBusy.Action == "quickstack" && dBusy.Row == -1 && dBusy.Line == "IDLE inbase=y by=base action=quickstack" && asked == 0,
            "26. a running round comes first in the base — before a sort trip, the owed deposit and the tidy; nothing new is asked");
        // not running: the deposit first; then the quick stack is asked, before the tidy's walk
        var dep = Facts(true); dep.Deposits.Add(("CopperBar", 2, "chest:4,0"));
        string a1 = AIIdleWork.Decide(On(), dep, P).Action; int askedDep = asked;
        var rest = On(); rest.DepositEnded(false, 0f, P);                 // the deposit failed and rests: its row is still in the bag
        var resting = Facts(true); resting.Now = 1f; resting.Deposits.Add(("CopperBar", 2, "chest:4,0"));
        string a2 = AIIdleWork.Decide(rest, resting, P).Action; int askedRest = asked;
        string a3 = AIIdleWork.Decide(On(), Facts(true), P).Action;
        string a4 = AIIdleWork.Decide(On(), Facts(false), P).Action;
        Check(a1 == "deposit" && askedDep == 0 && a2 == "tidy" && askedRest == 0 && a3 == "quickstack" && a4 == "tidy",
            $"27. deposit → quick stack → tidy: with another's share still in the bag the quick stack is not asked ({a1}, resting: {a2}); else it starts when ready ({a3}) and the tidy walks when not ({a4})");
        asked = 0;
        var one = Facts(true); one.Tidy.RemoveAt(1);
        var tb = Facts(true); tb.TidyBusy = true;
        string a5 = AIIdleWork.Decide(On(), one, P).Action, a6 = AIIdleWork.Decide(On(), tb, P).Action;
        Check(a5 == "tidy" && a6 == "wait" && asked == 0, "28. one tidy row, or a report on the way: the quick stack's check is not run at all");
        // ⑥: the same two lines before its tidy row
        var tw = new TidyWaitState(); tw.Open("keep", "시험", 0f, 0);
        var wBusy = Facts(false); wBusy.QuickStackBusy = true;
        string w1 = AIIdleWork.DecideTidyOnly(tw, wBusy, P).Action, w2 = AIIdleWork.DecideTidyOnly(tw, Facts(true), P).Action, w3 = AIIdleWork.DecideTidyOnly(tw, Facts(false), P).Action;
        Check(w1 == "quickstack" && w2 == "quickstack" && w3 == "tidy", $"29. ⑥: a running round, then a new one, before the tidy row ({w1}, {w2}, {w3})");
        var words = On(); words.Note(new IdleDecision { InBase = true, Action = "quickstack" });
        Check(words.NowText() == "근처 기지 상자에 빠른 쌓기 중" && AIQuickStackRules.DoingText == "근처 기지 상자에 빠른 쌓기 중", "30. the team board's and me.bag_tidy's words while a round runs");
    }

    // ---- the event
    static void EventLine()
    {
        string plain = AIReportEvents.RenderEvent(EventRecord.StorageTidyQuickStack(9, 412, 4, 0, 0), 0, 0);
        string unknown = AIReportEvents.RenderEvent(EventRecord.StorageTidyQuickStack(9, 412, 4, 2, 80), 0, 0);
        Check((int)StorageEventKind.TidyQuickStack == 35 && plain == "tidy: 빠른 쌓기 9종 412개 → 기지 상자 4곳" && unknown == "tidy: 빠른 쌓기 9종 412개 → 기지 상자 4곳(2종 80개는 착지 확인 못 함)",
            $"31. one event a round ('{plain}' / '{unknown}')");
    }

    // ---- the wiring (read from the sources)
    static void Wiring()
    {
        // the stash as the tidy reads it, with nothing carried or written
        var led = new AIBagStash();
        led.Set("plan-a", new Dictionary<string, int> { ["Wood"] = 50 }, "set #1", 0f);
        int bound = led.KeepFor("Wood", "", 10f), carried = led.KeepForCarried("Wood", "", "", 10f), still = led.KeepFor("Wood", "", 10f);
        led.Carry("", 10f);
        Check(bound == AIBagStash.NoStash && carried == 50 && still == AIBagStash.NoStash && led.KeepFor("Wood", "", 10f) == 50 && led.KeepForCarried("Wood", "plan-a", "plan-a", 10f) == 50 && led.KeepForCarried("Stone", "", "", 10f) == AIBagStash.NoStash,
            "32. the stash read for the quick stack is what the tidy reads after carrying an ended plan's names, and it writes nothing");

        string share = Src("AIShare.QuickStack.cs"), qs = Src("AIQuickStack.cs"), put = Body(share, "internal static Dictionary<string, int> QuickStackPut("), ready = Body(qs, "internal static bool Ready("), press = Body(qs, "private static void Press(");
        var writes = new[] { "TidyIdleRows(", "UnusedCarrySlot(", " StashOn(", "TidyChest(", "RoledDepositIn(", "RoledFacts(", "RoledOn(", "SaveRoles(", ".Carry(", "AddEventRecord(", "NoteStored(", "TidyPut(", "TryChosenHand(", "DepositChestIn(", "EnsureWorld(", "DepositSteps(" };
        string tidySrc = Src("AIShare.Tidy.cs"), readOnly = Body(tidySrc, "private static List<TidyItem> ReadTidyItemsReadOnly("), readTidy = Body(tidySrc, "private static List<TidyItem> ReadTidyItems(");
        Check(put.Contains("TidyIdleNeeds(wait, out string src)") && put.Contains("ReadTidyItemsReadOnly(w, p, needs)") && put.Contains("StashOnReadOnly(items, src);") && put.Contains("AIShareRules.TidyPlan(") && put.Contains("AIShareRules.TidyAt.Idle")
            && share.Contains("OwedForOthersReadOnly(it) > 0") && share.Contains("AIPlanner.UnusedCarryHas(it)") && share.Contains("AIInventory.ChosenSlots(out int mining, out int weapon)")
            && writes.All(w => !share.Contains(w)) && writes.All(w => !ready.Contains(w)) && writes.All(w => !press.Contains(w)) && writes.All(w => !readOnly.Contains(w)),
            "33. the judgement only reads: the tidy's count by the read-only item rows + the read-only stash + TidyPlan(Idle); no tidy rows, carry slot, stash carry, chest pick, role read, ledger, event, deposit step or debt book load in the facts, the start check or the press's re-read");
        // the refill debts are read as they are: the same row maker as the tidy's own read, the debt book asked only whether it is
        // loaded, the member's book peeked at — and both of those change nothing (the real debt book of the debt book scene)
        var storeBefore = DebtBookScene.AIDigFillDebtBook.StoreForTest;
        bool notLoaded = !DebtBookScene.AIDigFillDebtBook.LoadedNow("qs-world-never-loaded") && !DebtBookScene.AIDigFillDebtBook.LoadedNow("") && !DebtBookScene.AIDigFillDebtBook.LoadedNow(null);
        int booksBefore = DigFillDebt.CaptureAll().Count;
        bool peeked = DigFillDebt.Peek("qs-member-with-no-book") == null && DigFillDebt.Peek(null) == null && DigFillDebt.Peek("qs-member-with-no-book") == null && DigFillDebt.CaptureAll().Count == booksBefore;
        Check(readOnly.Contains("AIDigFillDebtBook.LoadedNow(AIPlayerSpikeMod.WorldIdNow)") && readOnly.Contains("DigFillDebt.Peek(AIAgent.Cur?.Id ?? \"\")") && !readOnly.Contains("DigFillDebt.Of(")
            && readOnly.Contains("TidyRowOf(w, kv, me, needs, true, true, false, null, held, ref widen, ref fill)") && readTidy.Contains("TidyRowOf(w, kv, me, needs, on, keepCarried, keepWiden, kept, debtKeep, ref widenLeft, ref fillLeft)")
            && readTidy.Contains("AIDigFillDebtBook.EnsureWorld(widNow, UnityEngine.Time.realtimeSinceStartup)")
            && Src("AIDigFillDebtBook.cs").Contains("=> !string.IsNullOrEmpty(worldIdNow) && _store != null && _activeWorld == worldIdNow && _store.IsWritable(worldIdNow);")
            && notLoaded && ReferenceEquals(storeBefore, DebtBookScene.AIDigFillDebtBook.StoreForTest) && peeked,
            "33b. the refill debts for the judgement: the rows are made by the tidy's own row maker; the debt book is only asked whether this world's book is loaded (asking makes no store and loads nothing) and the member's book is peeked at (no book is made); the tidy's own read still loads it");
        Check(share.Contains("_roledAt.TryGetValue(main.Id ?? \"\", out var kept) ? kept.roles : null") && share.Contains("roles.Assigned && roles.Roled") && share.Contains("view.Fresh && view.Live && !view.Stale && view.Row.Opened")
            && share.Contains("views.TryGetValue((tx, ty), out var view) && view.Row.Key == key &&")
            && share.Contains("!roles.Keep(view.Row.Key) && !roles.IsUnused(view.Row.Key)") && share.Contains("AIChestSort.MisplacedSlots(live, roles") && share.Contains("!em.HasBuffer<CanCraftObjectsBuffer>(ent)") && share.Contains("cantAddObjectsToInventory"),
            "34. an approved chest: a fresh, opened, live row of the main base's table whose key is this very entity's (a chest put in another's place does not take its row), not left out and not [안 씀], the roles made (the kept ones, not read again), nothing misplaced in what it holds now; a station, a chest that takes nothing, an entity off the table are not");
        string phys = Src("AIQuickStack.Physics.cs");
        Check(phys.Contains("ComponentType.ReadOnly<PhysicsWorldSingleton>()") && phys.Contains("BelongsTo = uint.MaxValue, CollidesWith = 1u") && phys.Contains("world.OverlapSphere(pos, AIQuickStackRules.Radius, ref hits, filter)")
            && phys.Contains("HasComponent<InventoryAutoTransferEnabledCD>(e)") && AIQuickStackRules.Radius == 10f && AIQuickStackRules.MaxChests == 20
            && phys.Contains("rows.Add(new QsHit { Key = e.Index, Distance = hits[i].Distance, X = at.x, Z = at.z });")
            && phys.Contains("if (!AIQuickStackRules.FirstHits(rows, AIQuickStackRules.MaxChests, first))") && phys.Contains("foreach (int i in first) if (found[i] != player) into.Add(found[i]);")
            && !phys.Contains(".Sort(") && phys.Contains("if (q.CalculateEntityCount() != 1) { why = \"충돌 세계를 읽지 못함\"; return false; }")
            && ready.Contains("if (!Receivers(server, player, pos, ents, out string unread))") && press.Contains("else if (!Receivers(server, player, pos, ents, out unread)) why = unread;"),
            "35. the receivers are the game's own query (the collision world, sphere 10) put in the game's own order by the rule under test and cut at 20, the player left out after the cut; not read, or no one order: the round is given up, no wider guess");

        // the body's tick runs the round whatever else runs; the save masks; the world's end clears
        string body = Src("AIBody.cs"), tick = Body(body, "public static ClientInput Tick("), held = Body(body, "private static ClientInput HeldTick(");
        Check(At(tick, "try { using (AIFrameProf.S(\"quickstack\")) AIQuickStack.Tick(server, player, now); } catch") > 0 && At(tick, "AIQuickStack.Tick(server, player, now)") < At(tick, "AIPlanner.Tick(server, player, now)")
            && held.Contains("try { using (AIFrameProf.S(\"quickstack\")) AIQuickStack.Tick(server, player, now); } catch"),
            "36. AIQuickStack.Tick runs every body tick in its own try and its own frame section, before the planner's tick (and under the test hold)");
        string store = Src("AICharacterStore.cs"), lockSrc = Src("AIQuickStack.Locks.cs"), probe = Src("AIQuickStack.Probe.cs");
        Check(store.Contains("for (int i = 0; i < locked.Length; i++) cd.lockedObjects.Add(locked[i].Value && !AIQuickStack.ShouldMaskCarriedLocks(server, player, i));")
            && !store.Contains("AIQuickStackProbe") && !probe.Contains("MaskLocksOnSave") && !probe.Contains("masksave") && !Src("Core/AIWFields.cs").Contains("MaskLocksOnSave")
            && lockSrc.Contains("if (r.Player == player && AIQuickStackRules.MasksSave(r.St.Busy, r.St.Owns))")
            && lockSrc.Contains("return AIQuickStackRules.InLockScope(slot, AIInventory.CarriedSlots(server, player), r.St.PostedSlots);")
            && lockSrc.Contains("if (locks[i].Value && AIQuickStackRules.InLockScope(i, carried, posted)) l.Add(i);")
            && Body(Src("AIPlayerSpikeMod.cs"), "internal static void DisposeAll(").Contains("AIQuickStack.Clear();") && qs.Contains("joined with locked slots"),
            "37. a save writes a slot unlocked while a round holds the wait or still owns locks and the slot is in its lock scope (carried, or toggled by it) — by the product's own rule, no test switch; the rounds go with the world; a member that joins with locked slots is only logged");
        // the start read again in Begin; the facts of the look; the tick's order; the press's order
        string begin = Body(qs, "internal static bool Begin("), qtick = Body(qs, "internal static void Tick(");
        Check(At(begin, "AIQuickStackRules.BeginWhy(p != null, run.St.Busy, run.St.Owns, OthersBlock(server, pos), LockedCarried(server, player).Count)") > 0
            && At(begin, "AIQuickStackRules.BeginWhy(") < At(begin, "run.St.Begin(p.Plan.LockSlots, pos.x, pos.z, now);")
            && ready.Contains("OwedRows = AIShare.QuickStackOwedRows(server, player), OthersBusy = OthersBlock(server, pos),") && ready.Contains("Busy = st.Busy, Owns = st.Owns,")
            && !ready.Contains("if (OthersBlock(server, pos)) return false;") && share.Contains("return AIQuickStackRules.OwedRows(owed,") && share.Contains("AIShareBases.DepositsHere(bases, o, here)"),
            "37b. Begin reads the other members and the locks again right before the round starts (a frame after the look); the look's facts carry the owed deposits of this base and the other members — one start rule for the idle work and ⑥");
        Check(qtick.Contains("if (!st.Busy && !st.Owns) return;") && qtick.Contains("LockedNow = LockedIn(server, player, st.PostedSlots)")
            && Count(qtick, "if (AIQuickStackRules.WatchOverlap(st.Phase, st.InFlight, st.Pressed, st.Landed)) NoteOverlap(server, run);") == 2
            && At(qtick, "if (AIQuickStackRules.WatchOverlap(") < At(qtick, "var o = st.Step(f);") && At(qtick, "Press(server, player, now, run);") < At(qtick, "if (o.Settle) Settle(server, player, now, run);")
            && qtick.Contains("if (o.Released)"),
            "37c. the tick goes on while a round owns locks (after the wait was given back); the overlaps are taken before the step that may read the landing, and again in the tick the press is posted");
        Check(At(press, "AIQuickStackRules.PressGate(BagRequestPending(server, player), now, st.PhaseDeadline)") > 0 && At(press, "AIQuickStackRules.PressGate(") < At(press, "Receivers(")
            && press.Contains("if (gate == QsPressGate.Hold)") && press.Contains("AbortNow(st, pos, EnemiesNow(server, player))")
            && At(press, "run.Sent.Add(") > 0 && At(press, "run.Sent.Add(") < At(press, "AICraft.QueueInventoryChange(server, player, change, out var tick, out string refused)")
            && At(press, "run.Before[chests[i].Id] = AIQuickStackRules.Counts(chests[i]);") < At(press, "AICraft.QueueInventoryChange(")
            && press.Contains("st.Posted(QsRequest.QuickStack, -1, now); run.PostedTick = tick; run.Change = change;")
            && qs.Contains("if (now - run.EnemiesAt >= AIQuickStackRules.EnemyLookSeconds) { run.EnemiesAt = now; run.Enemies = EnemiesNow(server, player); }") && Count(qs, "AIObservation.Take(") == 1
            && qs.Contains("return s is StoreSkill || s is TakeSkill || s is InventorySkill inv && inv.WorksAtChest;")
            && qs.Contains("internal bool WorksAtChest => _move != null && (AIInventory.Errand(_move.mode) || _move.IsChestTransfer || _move.chest != Entity.Null || _move.mode == \"quickstack_nearby\");"),
            "37d. the press: held while another bag request is not applied, everything read again (the abort rule with a fresh look at the enemies), the landing's snapshots made before the post, the post noted at once; while locking the enemies are looked at every quarter second; a bag-only inventory skill is no chest skill");

        // the idle work and ⑥: the round's branch before the 'no row' return; no reflex from the first lock to the press
        string cs = Src("AIBrain.CraftScript.cs"), ia = Body(cs, "private static void IdleApply("), ta = Body(cs, "private static void TidyWaitApply("), aq = Body(cs, "private static void ApplyQuickStack(");
        Check(At(ia, "if (d?.Action == \"quickstack\") { ApplyQuickStack(server, player, now, run); return; }") > 0 && At(ia, "if (d?.Action == \"quickstack\")") < At(ia, "if (c == null)")
            && At(ta, "if (d?.Action == \"quickstack\")") > 0 && At(ta, "if (d?.Action == \"quickstack\")") < At(ta, "if (d?.Action == \"none\")") && At(ta, "if (d?.Action == \"quickstack\")") < At(ta, "if (c == null || d == null) return;")
            && aq.Contains("if (AIQuickStack.BusyNow) return;") && aq.Contains("AIQuickStack.Begin(server, player, now)")
            && Body(cs, "private static void IdlePick(").Contains("f.QuickStackBusy = AIQuickStack.BusyNow;") && Body(cs, "private static void IdlePick(").Contains("AIQuickStack.Ready(server, player, o, f.Tidy, false, now)")
            && Body(cs, "private static void TidyWaitPick(").Contains("f.QuickStackBusy = AIQuickStack.BusyNow; f.QuickStackReady = () => AIQuickStack.Ready(server, player, o, f.Tidy, true, now);"),
            "38. IdleApply and TidyWaitApply start the round before their 'no row' returns; the looks hand over the one busy flag and ask Ready lazily");
        string reflex = Body(Src("AIBrain.NoneScript.cs"), "private static bool TryBuildIdleReflex(");
        Check(At(reflex, "if (AIQuickStack.HoldsReflex) return false;") > 0 && At(reflex, "if (AIQuickStack.HoldsReflex) return false;") < At(reflex, "DecideReflex("),
            "39. from the first lock to the press no idle reflex (eat, repair, grave) is built");
        string pl = Src("AIPlanner.BagTidy.cs"), bt = Body(pl, "private static void BagTidyTick(");
        Check(bt.Contains("AIQuickStackRules.KeepsWait(hasPut, quickStack)") && bt.Contains("if (AIQuickStackRules.WakeWait(hasPut, quickStack, tw.Running, ReportBusy, AIBrain.TidyWaitInCharge)) AIBrain.TidyWaitWake();")
            && Body(pl, "private static void BagTidyIdleStart(").Contains("AIQuickStack.NewRound();") && Body(pl, "private static void BagTidyAfterAnswer(").Contains("AIQuickStack.NewRound();")
            && Body(qs, "private static void Ended(").Contains("AIQuickStackRules.WakeWait(hasPut, false, AIPlanner.Cur.TidyWait.Running, AIPlanner.ReportBusy, true)") && Count(Body(qs, "private static void Ended("), "AIBrain.TidyWaitWake();") == 1
            && Body(Src("AIShare.BagTidy.cs"), "internal static string CaptureBagTidyDoing(").Contains("if (AIQuickStack.BusyNow) return AIQuickStackRules.DoingText;"),
            "40. ⑥ stays open through a round and is not woken every second meanwhile; the round's end wakes it once when something is left; a new wait may run its round");

        // the toggles and the press: the observed queue only, one in flight, the game's ledger hook, nothing of the errands
        Check(Count(qs, "AICraft.QueueInventoryChange(server, player, change, out var tick, out string") == 2 && !qs.Contains("QueueInventoryChange(server, player, change)")
            && qs.Contains("Create.ToggleLock(player, slot)") && qs.Contains("Create.QuickStackToNearbyChests(player)") && qs.Contains("!postedTick.IsNewerThan(appliedTick) && !pending")
            && Body(qs, "private static void Settle(").Contains("AIShare.NoteStored(server, ent, id, s.n)") && Body(qs, "private static void Settle(").Contains("AIShare.TidyPut(t.item, t.where)")
            && Body(qs, "private static void Settle(").Contains("EventRecord.StorageTidyQuickStack(res.Kinds, res.Count, res.Chests, res.UnknownKinds, res.UnknownCount)")
            && new[] { "postedRun", "ChestOk(", "ErrandEnded(", "FacilityBlocked(", "new InventorySkill(", "em.GetBuffer<LockedObjectsBuffer>(player)" }.All(w => !qs.Contains(w)),
            "41. the lock toggles and the press go through the observed UI queue and are judged applied the maintenance way; the landing writes the ledger, the put note and one event; no errand, no errand record, no lock written into the buffer");

        // the three-argument queues share the free tick of the observed one
        string craft = Src("AICraft.cs"), free = Body(craft, "private static Unity.NetCode.NetworkTick FreeUIActionTick(");
        Check(Body(craft, "public static bool QueueCraft(").Contains("FreeUIActionTick(em, player, q.GetSingleton<Unity.NetCode.NetworkTime>().ServerTick, out var buffer)")
            && Body(craft, "public static bool QueueInventoryChange(World server, Entity player, InventoryChangeData change)\n").Contains("FreeUIActionTick(em, player, q.GetSingleton<Unity.NetCode.NetworkTime>().ServerTick, out var buffer)")
            && Body(craft, "private static bool QueueObservedUIAction(").Contains("var tick = FreeUIActionTick(em, player, current, out var buffer);")
            && Count(craft, "em.GetBuffer<UIActionBuffer>(player)") == 1 && free.Contains("buffer = em.GetBuffer<UIActionBuffer>(player);")
            && free.Contains("existing.IsNewerThan(last)) && existing == tick") && Count(craft, "tick.Add(1u)") == 3 && Count(free, "tick.Add(1u)") == 3,
            "42. QueueCraft and the three-argument QueueInventoryChange post at the same free tick as the observed queue: no two not yet applied actions share a tick");

        // every bag slot the mod exchanges in the buffer itself takes the locks along
        var swaps = new (string file, string head)[]
        {
            ("AICombat.cs", "public static int ToHotbar(World server, Entity player, ObjectID id, int variation, out string swap)"), ("AICombatArms.cs", "public static int ToHotbar(World server, Entity player, int from, int keep, int prefer, out string swap, int keep2 = -1)"),
            ("AIBody.cs", "private static int DefaultHandSlot("), ("AIBody.cs", "private static int FreeHand("), ("AIBody.cs", "internal static int WeaponSlotForAttack("), ("AIBody.cs", "private static bool TryMeleeObjectSlot("),
            ("AICraft.cs", "public static int HotbarSlotFor("), ("AIFarm.Skills.cs", "private int SelectedHotbar("),
        };
        var noSwap = swaps.Where(s => !Body(Src(s.file), s.head).Contains("AIQuickStack.SwapSlots(")).Select(s => s.file + " " + s.head).ToList();
        int notes = new[] { "AICombat.cs", "AICombatArms.cs", "AIBody.cs", "AICraft.cs", "AIFarm.Skills.cs" }.Sum(f => Count(Src(f), "AIMaintenance.NoteSwap("));
        string swap = Src("AIQuickStack.Swap.cs");
        Check(noSwap.Count == 0 && notes == 7 && swap.Contains("var item = buf[a]; buf[a] = buf[b]; buf[b] = item;") && swap.Contains("var locks = em.GetBuffer<LockedObjectsBuffer>(player);")
            && swap.Contains("bool toA = lb.Value && buf[a].objectID != ObjectID.None, toB = la.Value && buf[b].objectID != ObjectID.None;") && swap.Contains("locks[a] = la; locks[b] = lb;"),
            $"43. the hand swaps (the six noted ones and the empty-hand move) go through the one helper that moves the locks with the items and leaves none on a slot that is empty after it{(noSwap.Count > 0 ? " — not: " + string.Join("; ", noSwap) : "")}");

        // the menu's quick stacks stay off in the sorted base; the unused tile form is gone
        string sr = Src("AIShare.StoreRoute.cs"), inv = Src("AIInventory.cs");
        Check(sr.Contains("public static bool QuickStackOff(World world, IList<Entity> chests)") && !sr.Contains("QuickStackOffAt") && Count(inv, "AIShare.QuickStackOff(") == 2
            && !Tool("life-inventory-tests", "Stubs.cs").Contains("QuickStackOffAt") && !Tool("life-craft-tests", "GameBoundary.cs").Contains("QuickStackOffAt"),
            "44. AIShare.QuickStackOff and its two callers (the menu's nearby and opened-chest quick stacks) are as they were; QuickStackOffAt is gone, the test boundaries with it");
    }
}
