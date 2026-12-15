// The base quick stack (the slot lock way) on the fake world and the real 공용 ledger (Core ShareRegistry):
//   the production buffer swap (AIQuickStack.SwapSlots, and the hand choice that calls it) takes a slot's lock along with its item
//   and leaves no lock on a slot that is empty after it;
//   two members at one base — both looks pass in one frame, only the first start is taken; one round at a time;
//   the deposits still to make come before a round (the real ledger, read only);
//   what the landing notes in the ledger is never more than the chest took; another chest skill or the host's own put during the
//   landing — in the very tick the press is read applied too — leaves the ledger alone;
//   where a round's locks are, read by the product (AIQuickStack.Locks.cs over the real carried slots): what the tick unlocks and
//   what a save writes, through a pouch taken off and the unlock's upper limit;
//   the 정리 전용 대기 ⑥ stays open through a round and is woken once after it.
using Unity.Entities;
static partial class Program
{
    static DynamicBuffer<LockedObjectsBuffer> Locks(World w, Entity p, int n = 70)
    {
        var l = new DynamicBuffer<LockedObjectsBuffer>(); for (int i = 0; i < n; i++) l.Add(default);
        w.EntityManager.PutBuffer(p, l); return l;
    }
    static QsChest QsBox(string id, bool approved, float x, float y) => new QsChest { Id = id, Where = "chest:Chest@" + id, Approved = approved, X = x, Y = y };

    static void QuickStackCases()
    {
        // ---- the one helper every direct bag swap goes through
        var (w, p, b) = Setup(); var locks = Locks(w, p);
        b[5] = Item(ObjectID.Wood, 0, 20); b[12] = Item(ObjectID.CopperSword);
        locks[12] = new LockedObjectsBuffer { Value = true };
        AIQuickStack.SwapSlots(w.EntityManager, p, b, 5, 12);
        Check(b[5].objectID == ObjectID.CopperSword && b[12].objectID == ObjectID.Wood && locks[5].Value && !locks[12].Value,
            "quick stack: a buffer swap takes the lock along with the locked item (slot 12 → 5)");
        locks[5] = default; locks[30] = new LockedObjectsBuffer { Value = true };
        b[30] = default;
        AIQuickStack.SwapSlots(w.EntityManager, p, b, 5, 30);
        Check(b[30].objectID == ObjectID.CopperSword && b[5].objectID == ObjectID.None && !locks[30].Value && !locks[5].Value,
            "quick stack: an item moved into a locked empty slot — the empty slot's lock does not go onto the item, and no lock is left on the slot that is empty now (as the game's own swap)");
        (w, p, b) = Setup(); locks = Locks(w, p);
        b[5] = default; b[12] = Item(ObjectID.CopperSword); locks[12] = new LockedObjectsBuffer { Value = true };
        AIQuickStack.SwapSlots(w.EntityManager, p, b, 5, 12);
        bool toEmpty = b[5].objectID == ObjectID.CopperSword && b[12].objectID == ObjectID.None && locks[5].Value && !locks[12].Value;
        b[12] = Item(ObjectID.Wood, 0, 20);
        AIQuickStack.SwapSlots(w.EntityManager, p, b, 5, 12);
        Check(toEmpty && b[12].objectID == ObjectID.CopperSword && b[5].objectID == ObjectID.Wood && locks[12].Value && !locks[5].Value,
            "quick stack: a locked item moved into an empty slot takes its lock and the slot it left is unlocked; exchanged with an unlocked item the two locks change places");
        (w, p, b) = Setup();
        b[5] = Item(ObjectID.Wood, 0, 20); b[12] = Item(ObjectID.CopperSword);
        AIQuickStack.SwapSlots(w.EntityManager, p, b, 5, 12);
        Check(b[5].objectID == ObjectID.CopperSword && b[12].objectID == ObjectID.Wood, "quick stack: an entity with no lock buffer: the items are exchanged as before");
        // the production hand choice (BodyHands: AIBody's own lines) — a locked bag weapon brought into the hotbar keeps its lock
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore }); locks = Locks(w, p, b.Length);
        b[20] = Item(ObjectID.CopperSword); locks[20] = new LockedObjectsBuffer { Value = true };
        int hot = BodyHands.WeaponSlotForAttack(w, p, out _, out string handSwap);
        Check(hot >= 0 && hot < 10 && b[hot].objectID == ObjectID.CopperSword && locks[hot].Value && !locks[20].Value,
            $"quick stack: the attack hand's bag weapon swapped into hotbar slot {hot} brings its lock; the bag slot it left is unlocked ('{handSwap}')");

        // ---- two members at one base. Both looks (Ready) pass in one frame; the starts (Begin) come a frame later, one after the
        //      other — each reads the others again right then, so only the first is taken
        var a = new QsState(); var bb = new QsState();
        bool Blocked(QsState other, bool chestSkill = false) => AIQuickStackRules.OthersBlock(new List<QsOther> { new QsOther { QuickStackBusy = other.Busy, ChestSkillRunning = chestSkill, InMainBase = true } }, 1f, 0f);
        QsStartFacts Look(QsState me, QsState other) => new QsStartFacts { SortActive = true, InMainBase = true, InCharge = true, TidyRows = 2, RoundDone = me.RoundDone, Busy = me.Busy, Owns = me.Owns, OthersBusy = Blocked(other) };
        string BeginOf(QsState me, QsState other) => AIQuickStackRules.BeginWhy(true, me.Busy, me.Owns, Blocked(other), 0);
        bool readyA = AIQuickStackRules.StartWhy(Look(a, bb)) == null, readyB = AIQuickStackRules.StartWhy(Look(bb, a)) == null;   // frame N: Ready(A), Ready(B)
        string beginA = BeginOf(a, bb); if (beginA == null) a.Begin(new[] { 3 }, 0f, 0f, 0f);                                     // frame N+1: Begin(A) …
        string beginB = BeginOf(bb, a); if (beginB == null) bb.Begin(new[] { 4 }, 1f, 0f, 0f);                                     // … then Begin(B)
        Check(readyA && readyB && beginA == null && a.Busy && a.Owns && beginB == AIQuickStackRules.OthersWhy && !bb.Busy && !bb.Owns,
            $"quick stack: Ready(A) → Ready(B) → Begin(A) → Begin(B): both looks pass, A starts and is busy at once, B's start is refused ('{beginB}') — no two rounds at one base");
        bool lockedSince = AIQuickStackRules.BeginWhy(true, false, false, false, 1) == AIQuickStackRules.LockedWhy && AIQuickStackRules.BeginWhy(false, false, false, false, 0) != null;
        bool held = AIQuickStackRules.StartWhy(Look(bb, a)) != null;
        // A: the lock, the press, the landing, the unlock — then B may start
        var s = a.Step(new QsTickFacts { Now = 0.1f }); a.Posted(s.Post, s.Slot, 0.1f);
        s = a.Step(new QsTickFacts { Now = 0.2f, InFlightConsumed = true, LockedNow = new List<int> { 3 } });
        bool pressed = s.Press; a.Posted(QsRequest.QuickStack, -1, 0.2f);
        s = a.Step(new QsTickFacts { Now = 0.3f, InFlightConsumed = true, LockedNow = new List<int> { 3 } });
        bool settling = s.Settle && s.Post == QsRequest.Unlock; a.Posted(s.Post, s.Slot, 0.3f); a.LandedNow();
        s = a.Step(new QsTickFacts { Now = 0.4f, InFlightConsumed = true });
        bool free = AIQuickStackRules.StartWhy(Look(bb, a)) == null && BeginOf(bb, a) == null;
        Check(lockedSince && held && pressed && settling && s.Ended && !a.Busy && !a.Owns && free && Blocked(a, chestSkill: true),
            "quick stack: B does not start while A's round runs; when it ended B may; a slot locked since the look, or A's running chest skill in the base, holds B's start again");

        // ---- the real ledger: the deposits still to make come before a round, another's share keeps its slot — both read only
        var reg = new ShareRegistry(); long ms = 1000;
        reg.AddOwed("A", "Wood", 40, "", "chest:1,0", "시험", ms);
        reg.AddOwed("B", "Wood", 30, "", "chest:1,0", "시험", ms);
        reg.AddOwed("A", "CopperBar", 4, "B", "chest:1,0", "시험", ms);
        int owedBefore = reg.OwedCount("A", "CopperBar"), forOthers = AIShareBoard.ReadOwedForOthers(reg, "A", "CopperBar");
        int rowsHere = AIQuickStackRules.OwedRows(reg.Owed("A").ConvertAll(o => (o.Item, o.Count, true)), it => it == "Wood" ? 40 : it == "CopperBar" ? 4 : 0);
        int rowsNotCarried = AIQuickStackRules.OwedRows(reg.Owed("A").ConvertAll(o => (o.Item, o.Count, true)), it => 0);
        int rowsElsewhere = AIQuickStackRules.OwedRows(reg.Owed("A").ConvertAll(o => (o.Item, o.Count, false)), it => 9);
        string owedWhy = AIQuickStackRules.StartWhy(new QsStartFacts { SortActive = true, InMainBase = true, InCharge = true, TidyRows = 2, OwedRows = rowsHere });
        Check(rowsHere == 2 && rowsNotCarried == 0 && rowsElsewhere == 0 && owedWhy == "남의 몫 맡기기가 남음"
            && reg.Owed("A").Count == 2 && reg.OwedCount("A", "Wood") == 40 && reg.OwedCount("A", "CopperBar") == owedBefore && reg.OwedCount("B", "Wood") == 30,
            $"quick stack: owed entries that deposit here and are in the bag ({rowsHere} items) hold the start ('{owedWhy}'); not carried, or another base's: none; the ledger is as it was");
        // another's share is read with nothing changed: that slot is kept and locked
        var keptSlot = new QsSlot { Slot = 12, Item = "CopperBar", Amount = 4, Main = true, Kind = ShareKind.Material, OwedOthers = forOthers > 0 };
        var box = QsBox("1,0", true, 1f, 0f); box.Slots.Add(new QsChestSlot { Item = "CopperBar", Amount = 1 }); box.Slots.Add(new QsChestSlot { Item = "Wood", Amount = 5 }); box.Slots.Add(new QsChestSlot());
        var classes = AIQuickStackRules.Classify(new List<QsSlot> { keptSlot, new QsSlot { Slot = 10, Item = "Wood", Amount = 40, Main = true, Kind = ShareKind.Material } }, new Dictionary<string, int> { ["Wood"] = 40, ["CopperBar"] = 4 }, new List<QsChest> { box });
        Check(forOthers == 4 && reg.OwedCount("A", "CopperBar") == owedBefore && classes.Class[12] == QsClass.Lock && classes.Class[10] == QsClass.Send,
            "quick stack: another's share (the real ledger, read only) keeps its slot locked while the plain surplus goes");

        // ---- the landing and the real ledger: what is noted is never more than the chest took
        int chestWood = 5;
        QsLandFacts LandOf(int before, int bagNow, int chestBefore, int chestNow, params string[] overlap) => new QsLandFacts
        {
            Sent = new List<QsSnapKey> { new QsSnapKey { Item = "Wood", Before = before } }, BagNow = (i, v) => bagNow, Chests = new List<QsChest> { box },
            ChestBefore = id => new Dictionary<(string, int), int> { [("Wood", 0)] = chestBefore }, ChestNow = id => new Dictionary<(string, int), int> { [("Wood", 0)] = chestNow },
            Overlap = new HashSet<string>(overlap),
        };
        int Note(string member, QsLanding l) { int n = 0; foreach (var r in l.Stored) n += reg.StoreConfirmed(member, r.item, r.n, r.where, true, ms); return n; }
        // one after the other (the serialization): each member's landing is read against the chest as it was at its own press
        var landA = AIQuickStackRules.Land(LandOf(40, 0, chestWood, chestWood + 40)); int notedA = Note("A", landA); chestWood += 40;
        var landB = AIQuickStackRules.Land(LandOf(30, 0, chestWood, chestWood + 30)); int notedB = Note("B", landB); chestWood += 30;
        Check(landA.Done && landB.Done && notedA == 40 && notedB == 30 && notedA + notedB <= chestWood - 5 && reg.OwedCount("A", "Wood") == 0 && reg.OwedCount("B", "Wood") == 0
            && landA.TidyPuts.Count == 1 && landA.TidyPuts[0].item == "Wood" && landA.TidyPuts[0].where == box.Where,
            "quick stack: A then B — the ledger takes 40 and 30, their sum no more than the chest's increase; the tidy's put note names the chest it was seen in");
        // both at once (what the serialization prevents): each sees more Wood grow than it sent — neither is noted, never twice
        reg.AddOwed("A", "Wood", 40, "", "chest:1,0", "시험", ms); reg.AddOwed("B", "Wood", 30, "", "chest:1,0", "시험", ms);
        var bothA = AIQuickStackRules.Land(LandOf(40, 0, 75, 145)); var bothB = AIQuickStackRules.Land(LandOf(30, 0, 75, 145));
        int notedBoth = Note("A", bothA) + Note("B", bothB);
        Check(bothA.Done && bothB.Done && notedBoth == 0 && notedBoth <= 70 && bothA.UnknownCount == 40 && bothB.UnknownCount == 30 && reg.OwedCount("A", "Wood") == 40 && reg.OwedCount("B", "Wood") == 30,
            "quick stack: two landings read over the same increase: nothing is noted for either (the sum of the ledger rows never passes what the chest took)");
        // the host put the same kind in during the landing; a chest skill (another member's, or my own new goal's) worked at the chest
        var host = AIQuickStackRules.Land(LandOf(40, 0, 145, 145 + 40 + 25));
        var touched = new HashSet<string>();
        AIQuickStackRules.NoteOverlap(touched, new List<QsChest> { box, QsBox("9,9", true, 9f, 9f) }, 2f, 0f);   // a chest skill running two tiles from the chest
        var mine = AIQuickStackRules.Land(LandOf(40, 0, 145, 185, new List<string>(touched).ToArray()));
        Check(host.Done && host.Stored.Count == 0 && host.UnknownCount == 40 && touched.Count == 1 && touched.Contains("1,0") && mine.Done && mine.Stored.Count == 0 && mine.UnknownKinds == 1
            && Note("A", host) + Note("A", mine) == 0 && reg.OwedCount("A", "Wood") == 40
            && AIQuickStackRules.EventText(mine.Kinds, mine.Count, mine.Chests, mine.UnknownKinds, mine.UnknownCount) == "tidy: 빠른 쌓기 1종 40개 → 기지 상자 1곳(1종 40개는 착지 확인 못 함)",
            "quick stack: the host's own put, or a chest skill at that chest during the landing: no ledger row — the event says what was not seen to land");

        // ---- the tick that reads the press applied reads the landing at once: a chest skill at a receiver in that very tick must
        //      be known by then. The product's order of one tick: the overlaps (while WatchOverlap), the step, the landing it asks for
        var land = new QsState(); land.Begin(new int[0], 0f, 0f, 0f);
        var lt = land.Step(new QsTickFacts { Now = 0.1f });                                   // nothing to lock: the press
        bool pressAsked = lt.Press; land.Posted(QsRequest.QuickStack, -1, 0.1f);
        var seenAt = new HashSet<string>(); var receivers = new List<QsChest> { box };
        bool watchedSincePost = AIQuickStackRules.WatchOverlap(land.Phase, land.InFlight, land.Pressed, land.Landed);
        bool stillPressing = land.Phase == QsPhase.Pressing;                                  // a watch that began only once the phase is SettleAndUnlock would begin after this tick's landing read
        if (AIQuickStackRules.WatchOverlap(land.Phase, land.InFlight, land.Pressed, land.Landed)) AIQuickStackRules.NoteOverlap(seenAt, receivers, 2f, 0f);   // B's store errand two tiles from the chest, this tick
        lt = land.Step(new QsTickFacts { Now = 0.2f, InFlightConsumed = true });             // the press read applied: the landing is read in this same tick
        var firstTick = AIQuickStackRules.Land(LandOf(40, 0, 5, 45, new List<string>(seenAt).ToArray()));
        var unwatched = AIQuickStackRules.Land(LandOf(40, 0, 5, 45));                         // the same landing with that tick's overlap not known: it would be noted
        Check(pressAsked && watchedSincePost && stillPressing && lt.Settle && land.Phase == QsPhase.SettleAndUnlock && seenAt.Contains("1,0")
            && firstTick.Done && firstTick.Stored.Count == 0 && firstTick.UnknownCount == 40 && Note("A", firstTick) == 0 && reg.OwedCount("A", "Wood") == 40
            && unwatched.Stored.Count == 1 && unwatched.Stored[0].n == 40,
            "quick stack: another member's chest skill at a receiver in the tick the press is read applied — the overlap is taken before the landing read of that tick, so no ledger row is noted (unwatched, the 40 would have been)");

        // ---- where a round's locks are, read by the product (AIQuickStack.Locks.cs: ShouldMaskCarriedLocks / the lock scope over
        //      the real AIInventory.CarriedSlots). saved(i): the value AICharacterStore writes for slot i
        (w, p, b) = RealLayout(); locks = Locks(w, p, b.Length);
        var invs = w.EntityManager.GetBuffer<InventoryBuffer>(p);
        void Pouch(int size) { var x = invs[1]; x.size = size; invs[1] = x; }
        void SetLock(int i, bool v) => locks[i] = new LockedObjectsBuffer { Value = v };
        bool Saved(int i) => locks[i].Value && !AIQuickStack.ShouldMaskCarriedLocks(w, p, i);
        string Scope(QsState st) => string.Join(",", AIQuickStack.LockedInForTest(w, p, st.PostedSlots));
        QsTickFacts Read(QsState st, float now, bool consumed) => new QsTickFacts { Now = now, InFlightConsumed = consumed, LockedNow = AIQuickStack.LockedInForTest(w, p, st.PostedSlots) };
        const int PouchSlot = RPouch1 + 1;                                                   // the first slot of the first pouch's own inventory
        Pouch(10);                                                                            // a pouch worn: its slots are carried
        AIQuickStack.ClearHoldersForTest();
        SetLock(RHead, true);                                                                 // a lock no round made, on a slot no round touches (worn gear)
        bool noRound = Saved(RHead) && !AIQuickStack.ShouldMaskCarriedLocks(w, p, 12) && AIInventory.CarriedSlots(w, p).Contains(PouchSlot) && AIQuickStack.LockedCarried(w, p).Count == 0;
        var hs = AIQuickStack.HolderForTest("A", p);
        hs.Begin(new[] { 12, PouchSlot }, 0f, 0f, 0f);
        var ht = hs.Step(Read(hs, 0.1f, false)); hs.Posted(ht.Post, ht.Slot, 0.1f); SetLock(12, true);                      // lock 12: posted, then applied
        ht = hs.Step(Read(hs, 0.2f, true)); hs.Posted(ht.Post, ht.Slot, 0.2f); SetLock(PouchSlot, true);                    // lock the pouch slot
        bool running = Scope(hs) == $"12,{PouchSlot}" && !Saved(12) && !Saved(PouchSlot) && Saved(RHead) && AIQuickStack.ShouldMaskCarriedLocks(w, p, 20) && !AIQuickStack.ShouldMaskCarriedLocks(w, p, RHead);
        Check(noRound && running,
            $"quick stack save: no round — every lock is written as it is; a round running — its own locks ({Scope(hs)}) are written unlocked, a lock on a slot outside its scope (worn gear {RHead}) is kept");
        Pouch(0);                                                                             // the pouch is taken off in the middle of the round: its slots are carried no more
        bool pouchOff = !AIInventory.CarriedSlots(w, p).Contains(PouchSlot) && string.Join(",", AIQuickStack.LockedCarried(w, p)) == "12" && Scope(hs) == $"12,{PouchSlot}" && !Saved(PouchSlot) && !Saved(12);
        ht = hs.Step(Read(hs, 0.3f, true));                                                   // both locks read on: the press is asked …
        bool pressNext = ht.Press; hs.ToUnlockOnly("시험: 누름 직전 확인 실패", 0.3f);          // … and its own check fails: the locks come off
        ht = hs.Step(Read(hs, 0.4f, false)); bool firstUnlock = ht.Post == QsRequest.Unlock && ht.Slot == 12; hs.Posted(ht.Post, ht.Slot, 0.4f);
        Check(pouchOff && pressNext && firstUnlock,
            $"quick stack: a pouch taken off in the middle of a round — its locked slot {PouchSlot} is carried no more but stays in the round's scope: still unlocked by the tick's read, still written unlocked by a save");
        // the unlock's upper limit with that unlock never applied: the wait is given back, the locks are still the round's
        ht = hs.Step(Read(hs, 31f, false));
        bool gaveBack = ht.Ended && ht.Timeout && !hs.Busy && hs.Owns && hs.InFlight == QsRequest.Unlock && !Saved(12) && !Saved(PouchSlot) && Saved(RHead);
        bool othersFree = AIQuickStackRules.BeginWhy(true, false, false, Blocked(hs), 0) == null && AIQuickStackRules.StartWhy(Look(hs, bb)) == AIQuickStackRules.OwnsWhy;
        ht = hs.Step(Read(hs, 32f, false)); bool waits = ht.Post == QsRequest.None && !ht.Released;                           // not applied yet: no new toggle over it
        SetLock(12, false); ht = hs.Step(Read(hs, 33f, true));                                                                // applied late: slot 12 is off, the pouch slot is next
        bool nextUnlock = ht.Post == QsRequest.Unlock && ht.Slot == PouchSlot && !Saved(PouchSlot); hs.Posted(ht.Post, ht.Slot, 33f);
        SetLock(PouchSlot, false); ht = hs.Step(Read(hs, 34f, true));
        Check(gaveBack && othersFree && waits && nextUnlock && ht.Released && !hs.Owns && !AIQuickStack.ShouldMaskCarriedLocks(w, p, 12) && Saved(RHead) && Scope(hs) == "",
            "quick stack: the unlock's upper limit gives back the wait (another member may start) but not the locks — a save right after it still writes them unlocked, the late toggle is waited for, the rest is unlocked, and only then is the round let go");
        AIQuickStack.ClearHoldersForTest();

        // ---- ⑥: open through the round, woken once after it; another reason still closes it and the round still ends
        var tw = new TidyWaitState(); tw.Open("keep", "시험", 100f, 2);
        string emptyOpen = AITidyWaitRules.CloseWhy(tw, 101f, AIQuickStackRules.KeepsWait(false, true), false, false, false, true, false, false, 2);
        string emptyDone = AITidyWaitRules.CloseWhy(tw, 101f, AIQuickStackRules.KeepsWait(false, false), false, false, false, true, false, false, 2);
        string fight = AITidyWaitRules.CloseWhy(tw, 101f, AIQuickStackRules.KeepsWait(false, true), false, false, false, true, true, false, 2);
        var round = new QsState(); round.Begin(new[] { 3 }, 0f, 0f, 0f);
        int wakes = 0; bool hasPut = true;
        for (int sec = 1; sec <= 5; sec++) if (AIQuickStackRules.WakeWait(hasPut, round.Busy, tw.Running, false, true)) wakes++;   // the planner's look every second
        int during = wakes;
        var e = round.Step(new QsTickFacts { Now = 0.1f, Abort = "시작 자리에서 벗어남", LockedNow = new List<int>() });   // the round ends by its own tick
        if (AIQuickStackRules.WakeWait(hasPut, round.Busy, tw.Running, false, true)) wakes++;
        Check(emptyOpen == null && emptyDone == "넣을 것 없음" && fight == "싸움" && during == 0 && e.Ended && !round.Busy && wakes == 1,
            "quick stack: ⑥ is not closed for 'nothing to put' while a round runs (a fight still closes it) and is not woken every second; when the round ended, the next look wakes it once");
    }
}

// the product's holders (AIQuickStack.Locks.cs), reached for the cases that read where a round's locks are
public static partial class AIQuickStack
{
    internal static QsState HolderForTest(string member, Entity player) { var h = new Holder { Player = player }; _runs[member] = h; return h.St; }
    internal static void ClearHoldersForTest() => _runs.Clear();
    internal static List<int> LockedInForTest(World server, Entity player, ICollection<int> posted) => LockedIn(server, player, posted);
}
