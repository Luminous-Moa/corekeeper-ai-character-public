using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

static partial class Program
{
    static void WalkStage5aMenuChecks()
    {
        // 1) Store non-stackable item (IronSword) into confirmed full chest that remembers the same non-stackable item -> 0 walk & probe Eligible==false!
        //    Contrast: stale table (!tableFresh) -> allowed on 2nd pass; stackable Wood with remembered Wood -> allowed even when tableFresh && free==0.
        {
            var (w, p, b) = Setup();
            b[10] = Item(ObjectID.IronSword, 1);
            var memConfirmedFull = new AIBase.ChestMem
            {
                id = ObjectID.Chest, tile = new int2(12, 0), openedUnix = 100, fromTable = true, tableFresh = true, slots = 36, free = 0,
                items = new Dictionary<ObjectID, int> { [ObjectID.IronSword] = 1 },
            };
            AIBase.Memories.Add(memConfirmedFull);
            var gStoreNonStack = new AIGoal { kind = GoalKind.Store, item = ObjectID.IronSword, count = 1, where = "" };
            SetGoal(w, p, gStoreNonStack);
            var o = new AIObservation { pos = AIBody.Pos(w, p) };

            var candFull = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
            var probeFull = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStoreNonStack, "", false, null, null);
            Check(candFull == null && !probeFull.Eligible,
                $"W5a-inv-1a: confirmed full chest with non-stackable IronSword emits 0 store walk and probe Eligible==false (cand={candFull == null} probe={probeFull.Eligible})");

            // Stale table (!tableFresh): allowed on pass 2 (allowStaleOutOfViewFull).
            memConfirmedFull.tableFresh = false;
            var candStale = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
            var probeStale = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStoreNonStack, "", false, null, null);
            Check(candStale != null && candStale.inventory.errandTile.x == 12 && probeStale.Eligible,
                "W5a-inv-1b: stale full chest (!tableFresh) remains eligible for store walk and probe");

            // Stackable Wood with confirmed full chest holding Wood: mergeable, so allowed even with tableFresh==true && free==0.
            memConfirmedFull.tableFresh = true;
            memConfirmedFull.items[ObjectID.Wood] = 5;
            b[11] = Item(ObjectID.Wood, 10);
            var gStoreStack = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10, where = "" };
            SetGoal(w, p, gStoreStack);
            var candStack = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
            var probeStack = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStoreStack, "", false, null, null);
            Check(candStack != null && probeStack.Eligible,
                "W5a-inv-1c: stackable Wood merges into confirmed full chest that already holds Wood");
        }

        // 2) Take room check uses CarriedSlots (pouch + matching variation stack on visible chest), not just main inventory variation 0.
        {
            // (a) Main 40 slots completely full with non-stackable IronSword, room ONLY in pouch inventory (slots 50..53).
            var (w, p, b) = Setup();
            for (int i = 0; i < 40; i++) b[i] = Item(ObjectID.IronSword, 1);
            var iv = w.EntityManager.GetBuffer<InventoryBuffer>(p);
            iv.Add(new InventoryBuffer { startIndex = 50, size = 4, sizeX = 4, sizeY = 1, maxSize = 4, extraInventorySizeSlot = 49 });
            AIBase.Memories.Add(new AIBase.ChestMem
            {
                id = ObjectID.Chest, tile = new int2(15, 0), openedUnix = 100, slots = 36, free = 20,
                items = new Dictionary<ObjectID, int> { [ObjectID.Wood] = 8 },
            });
            var gTakePouch = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "" };
            SetGoal(w, p, gTakePouch);
            var o = new AIObservation { pos = AIBody.Pos(w, p) };
            bool hasPouchRoom = AIInventoryMenu.CarriedHasRoomForTake(w, p, ObjectID.Wood, Entity.Null);
            var candPouch = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
            var probePouch = AIInventoryMenu.ProbeTakeApproach(w, p, o, gTakePouch, "", null, null);
            Check(hasPouchRoom && candPouch != null && probePouch.Eligible,
                $"W5a-inv-2a: take with room only in pouch (CarriedSlots) succeeds (room={hasPouchRoom} cand={candPouch != null} probe={probePouch.Eligible})");

            // (b) No pouch, main 40 slots full: slot 0 holds Wood variation=7; visible chest holds Wood variation=7 -> room==true;
            //     chest holding Wood variation=9 -> room==false!
            var (w2, p2, b2) = Setup();
            for (int i = 0; i < 40; i++) b2[i] = Item(ObjectID.IronSword, 1);
            b2[0] = new ContainedObjectsBuffer { objectData = new ObjectDataCD { objectID = ObjectID.Wood, amount = 5, variation = 7 } };
            var chestMatch = new Entity { Index = 81 };
            var cbMatch = new DynamicBuffer<ContainedObjectsBuffer>();
            for (int i = 0; i < 10; i++) cbMatch.Add(default);
            cbMatch[0] = new ContainedObjectsBuffer { objectData = new ObjectDataCD { objectID = ObjectID.Wood, amount = 4, variation = 7 } };
            w2.EntityManager.PutBuffer(chestMatch, cbMatch);
            w2.EntityManager.PutBuffer(chestMatch, new DynamicBuffer<InventoryBuffer> { new InventoryBuffer { startIndex = 0, size = 10, maxSize = 10 } });
            w2.EntityManager.Put(chestMatch, new LocalTransform { Position = new float3(1, 0, 0) });

            var chestDiff = new Entity { Index = 82 };
            var cbDiff = new DynamicBuffer<ContainedObjectsBuffer>();
            for (int i = 0; i < 10; i++) cbDiff.Add(default);
            cbDiff[0] = new ContainedObjectsBuffer { objectData = new ObjectDataCD { objectID = ObjectID.Wood, amount = 4, variation = 9 } };
            w2.EntityManager.PutBuffer(chestDiff, cbDiff);
            w2.EntityManager.PutBuffer(chestDiff, new DynamicBuffer<InventoryBuffer> { new InventoryBuffer { startIndex = 0, size = 10, maxSize = 10 } });
            w2.EntityManager.Put(chestDiff, new LocalTransform { Position = new float3(1, 0, 0) });

            bool matchVarRoom = AIInventoryMenu.CarriedHasRoomForTake(w2, p2, ObjectID.Wood, chestMatch);
            bool diffVarNoRoom = !AIInventoryMenu.CarriedHasRoomForTake(w2, p2, ObjectID.Wood, chestDiff);
            Check(matchVarRoom && diffVarNoRoom,
                $"W5a-inv-2b: visible chest variation room check allows matching variation stack and rejects mismatched variation (match={matchVarRoom} diffRejected={diffVarNoRoom})");
        }

        // 3) Non-named Take with unopened offscreen base chest (openedUnix == 0) -> both real ScriptChestErrand and real ProbeTakeApproach accept it!
        {
            var (w, p, b) = Setup();
            AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(15, 0), openedUnix = 0, slots = 36, free = 0 });
            var gTakeUnopened = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "" };
            SetGoal(w, p, gTakeUnopened);
            var o = new AIObservation { pos = AIBody.Pos(w, p) };
            var candUnopened = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
            var probeUnopened = AIInventoryMenu.ProbeTakeApproach(w, p, o, gTakeUnopened, "", null, null);
            Check(candUnopened != null && candUnopened.inventory.errandTile.x == 15
                && probeUnopened.Eligible && probeUnopened.TargetKey == "chest:15,0",
                "W5a-inv-3: non-named take with unopened offscreen base chest offers errand walk and eligible probe");
        }

        // 4) Preferred-tile pinning (SetNextPreferredChest): even when closer chest B(3,0) sorts before A(20,0),
        //    pinned A(20,0) is picked first by ScriptChestErrand for both Take and Store!
        {
            var (w, p, b) = Setup();
            b[10] = Item(ObjectID.Wood, 5);
            AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(3, 0), openedUnix = 100, slots = 36, free = 20, items = new Dictionary<ObjectID, int> { [ObjectID.Wood] = 5 } });
            AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(20, 0), openedUnix = 100, slots = 36, free = 20, items = new Dictionary<ObjectID, int> { [ObjectID.Wood] = 5 } });
            var o = new AIObservation { pos = AIBody.Pos(w, p) };

            var gTakePin = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "" };
            SetGoal(w, p, gTakePin);
            AIInventoryMenu.SetNextPreferredChest(new int2(20, 0));
            var takePinned = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
            var takeNextDefault = AIInventoryMenu.ScriptChestErrand(w, p, o, "");

            var gStorePin = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "" };
            SetGoal(w, p, gStorePin);
            AIInventoryMenu.SetNextPreferredChest(new int2(20, 0));
            var storePinned = AIInventoryMenu.ScriptChestErrand(w, p, o, "");

            Check(takePinned != null && takePinned.inventory.errandTile.x == 20
                && takeNextDefault != null && takeNextDefault.inventory.errandTile.x == 3
                && storePinned != null && storePinned.inventory.errandTile.x == 20,
                "W5a-inv-4: SetNextPreferredChest pins farther A(20,0) ahead of closer B(3,0) for one build then returns to distance order");
        }

        // 4b) T5a: a store naming an area — the errand and the approach probe take the same chest inside it; none there takes the item → neither
        {
            var (w, p, b) = Setup();
            b[10] = Item(ObjectID.Wood, 5);
            var a = new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(3, 0), openedUnix = 100, slots = 36, free = 20 };
            var inside = new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(20, 0), openedUnix = 100, slots = 36, free = 20 };
            AIBase.Memories.Add(a); AIBase.Memories.Add(inside);
            var o = new AIObservation { pos = AIBody.Pos(w, p) };
            var g = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "area:16,0,8" };
            SetGoal(w, p, g);
            bool room = true;
            AIShare.TestRoledFor = where => where != "area:16,0,8" ? new() { (a, ObjectID.Wood) } : room ? new() { (inside, ObjectID.Wood) } : new();
            try
            {
                var errand = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
                var probe = AIInventoryMenu.ProbeStoreApproach(w, p, o, g, "", false, null, null);
                room = false;
                var noErrand = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
                var noProbe = AIInventoryMenu.ProbeStoreApproach(w, p, o, g, "", false, null, null);
                Check(errand != null && errand.inventory.errandTile.x == 20 && probe.Eligible && probe.TargetKey == "chest:20,0" && noErrand == null && !noProbe.Eligible,
                    "W5a-inv-4b: a store naming an area takes the chest inside it in the errand and the probe, and no other when none there has room");
            }
            finally { AIShare.TestRoledFor = null; }
        }

        // 5) Read-only probe side-effect check: ErrandRoute(recordFound: false) / ProbeStoreApproach / ProbeTakeApproach record 0 Found/PlanFound
        //    (contrast: default out-of-view ErrandRoute calls AIChestWay.PlanFound, keeping FoundAt untouched).
        {
            var (w, p, b) = Setup();
            b[10] = Item(ObjectID.Wood, 5);
            var mem = new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(14, 0), openedUnix = 100, slots = 36, free = 20, items = new Dictionary<ObjectID, int> { [ObjectID.Wood] = 5 } };
            AIBase.Memories.Add(mem);
            var o = new AIObservation { pos = AIBody.Pos(w, p) };
            AIChestWay.FoundAt.Clear();
            AIChestWay.PlanFoundAt.Clear();
            AIBase.TestOutOfView = true;
            try
            {
                AIInventory.ErrandRoute(w, p, mem, out int roSteps, recordFound: false);
                var gStore = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "" };
                SetGoal(w, p, gStore);
                _ = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStore, "", false, null, null);
                var gTake = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "" };
                SetGoal(w, p, gTake);
                _ = AIInventoryMenu.ProbeTakeApproach(w, p, o, gTake, "", null, null);
                int foundAfterProbes = AIChestWay.FoundAt.Count + AIChestWay.PlanFoundAt.Count;

                AIInventory.ErrandRoute(w, p, mem, out int rwSteps);
                int foundAfterWrite = AIChestWay.FoundAt.Count;
                int planFoundAfterWrite = AIChestWay.PlanFoundAt.Count;
                Check(roSteps >= 0 && foundAfterProbes == 0 && rwSteps >= 0 && foundAfterWrite == 0 && planFoundAfterWrite == 1,
                    $"W5a-inv-5: ErrandRoute(recordFound:false) and Store/Take probes cause 0 way side effects; default out-of-view ErrandRoute calls PlanFound (probes={foundAfterProbes} found={foundAfterWrite} planFound={planFoundAfterWrite})");
            }
            finally
            {
                AIBase.TestOutOfView = false;
            }
        }

        // 6) Delta-1 N4: IdleStoreRow distinguishes stale full memory (!ConfirmedTable -> row emitted) from confirmed full table (non-stackable -> null).
        {
            var (w, p, b) = Setup();
            b[10] = Item(ObjectID.IronSword, 1);
            var mem = new AIBase.ChestMem
            {
                id = ObjectID.Chest, tile = new int2(18, 0), openedUnix = 100, fromTable = true, tableFresh = false, slots = 36, free = 0,
                items = new Dictionary<ObjectID, int> { [ObjectID.IronSword] = 1 },
            };
            AIBase.Memories.Add(mem);
            var o = new AIObservation { pos = AIBody.Pos(w, p) };
            AIBase.TestOutOfView = true;
            try
            {
                var staleRow = AIInventoryMenu.IdleStoreRow(w, p, o, ObjectID.IronSword, 1, "chest:18,0", "");
                mem.tableFresh = true;
                var confirmedRow = AIInventoryMenu.IdleStoreRow(w, p, o, ObjectID.IronSword, 1, "chest:18,0", "");
                Check(staleRow != null && staleRow.inventory.errandTile.x == 18 && confirmedRow == null,
                    $"W5a-N4: IdleStoreRow allows stale full memory (!ConfirmedTable) and filters confirmed full table (stale={staleRow != null} confirmedNull={confirmedRow == null})");
            }
            finally { AIBase.TestOutOfView = false; }
        }

        // 7) Delta-1 N5: Verbatim AIBase.HasStorePrepAlternative (ReviewBase) checks offscreen stored-chest take without calling AIChestWay.Found!
        {
            var (w, p, b) = Setup();
            b[10] = Item(ObjectID.Wood, 10);
            var storedChestHolder = new AIBase.ChestMem
            {
                id = ObjectID.Chest, tile = new int2(22, 0), openedUnix = 100, slots = 36, free = 10,
                items = new Dictionary<ObjectID, int> { [ObjectID.Chest] = 1 },
            };
            AIBase.Memories.Add(storedChestHolder);
            var gStore = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10, where = "" };
            SetGoal(w, p, gStore);
            var o = new AIObservation { pos = AIBody.Pos(w, p) };
            AIChestWay.FoundAt.Clear();
            AIChestWay.PlanFoundAt.Clear();
            AITestSwitches.ChestSortActive = true;
            ReviewBase.TestStoredChestKnown = true;
            AIBase.TestOutOfView = true;
            try
            {
                bool hasAlt = ReviewBase.HasStorePrepAlternative(w, p, o, gStore);
                int foundAfterAlt = AIChestWay.FoundAt.Count + AIChestWay.PlanFoundAt.Count;
                Check(hasAlt && foundAfterAlt == 0,
                    $"W5a-N5: real HasStorePrepAlternative returns true with 0 AIChestWay.Found/PlanFound mutations on unselected chest (hasAlt={hasAlt} found={foundAfterAlt})");
            }
            finally
            {
                AITestSwitches.ChestSortActive = false;
                ReviewBase.TestStoredChestKnown = false;
                AIBase.TestOutOfView = false;
            }
        }

        // 8) Delta-1 C8: Named variation take checks real visible-chest auxDataIndex (same aux ok, different aux rejected);
        //    offscreen unknown-variation chest preserves empty pouch slot with variation-dependent tag restriction!
        {
            // (a) Visible chest auxDataIndex matching vs mismatching on named variation=7.
            var (w, p, b) = Setup();
            for (int i = 0; i < 40; i++) b[i] = Item(ObjectID.IronSword, 1);
            b[0] = new ContainedObjectsBuffer { objectData = new ObjectDataCD { objectID = ObjectID.Wood, amount = 5, variation = 7 }, auxDataIndex = 42 };

            var chestSameAux = new Entity { Index = 91 };
            var cbSame = new DynamicBuffer<ContainedObjectsBuffer>();
            for (int i = 0; i < 8; i++) cbSame.Add(default);
            cbSame[0] = new ContainedObjectsBuffer { objectData = new ObjectDataCD { objectID = ObjectID.Wood, amount = 3, variation = 7 }, auxDataIndex = 42 };
            w.EntityManager.PutBuffer(chestSameAux, cbSame);
            w.EntityManager.PutBuffer(chestSameAux, new DynamicBuffer<InventoryBuffer> { new InventoryBuffer { startIndex = 0, size = 8, maxSize = 8 } });
            w.EntityManager.Put(chestSameAux, new LocalTransform { Position = new float3(1, 0, 0) });

            var chestDiffAux = new Entity { Index = 92 };
            var cbDiff = new DynamicBuffer<ContainedObjectsBuffer>();
            for (int i = 0; i < 8; i++) cbDiff.Add(default);
            cbDiff[0] = new ContainedObjectsBuffer { objectData = new ObjectDataCD { objectID = ObjectID.Wood, amount = 3, variation = 7 }, auxDataIndex = 99 };
            w.EntityManager.PutBuffer(chestDiffAux, cbDiff);
            w.EntityManager.PutBuffer(chestDiffAux, new DynamicBuffer<InventoryBuffer> { new InventoryBuffer { startIndex = 0, size = 8, maxSize = 8 } });
            w.EntityManager.Put(chestDiffAux, new LocalTransform { Position = new float3(1, 0, 0) });

            bool sameAuxOk = AIInventory.CarriedHasRoomForTake(w, p, ObjectID.Wood, chestSameAux, variation: 7, chestSlot: 0);
            bool diffAuxRejected = !AIInventory.CarriedHasRoomForTake(w, p, ObjectID.Wood, chestDiffAux, variation: 7, chestSlot: 0);

            // (b) Offscreen unknown-variation chest: main 40 full, pouch slot 50 empty with variation-dependent tag requirement only.
            var (w2, p2, b2) = Setup();
            for (int i = 0; i < 40; i++) b2[i] = Item(ObjectID.IronSword, 1);
            var iv2 = w2.EntityManager.GetBuffer<InventoryBuffer>(p2);
            iv2.Add(new InventoryBuffer { startIndex = 50, size = 4, sizeX = 4, sizeY = 1, maxSize = 4, extraInventorySizeSlot = 49 });
            var reqs = new DynamicBuffer<InventorySlotRequirementBuffer>();
            reqs.Add(new InventorySlotRequirementBuffer { inventoryIndex = 1, slotIndex = 0, requirementAppliesToAllSlots = true, acceptsObjectsWithTags = 1UL, acceptsObjectIds = Array.Empty<ObjectID>() });
            w2.EntityManager.PutBuffer(p2, reqs);
            AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(16, 0), openedUnix = 100, slots = 36, free = 20, items = new Dictionary<ObjectID, int> { [ObjectID.Wood] = 5 } });
            var gTakeOffscreen = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "" };
            SetGoal(w2, p2, gTakeOffscreen);
            var o2 = new AIObservation { pos = AIBody.Pos(w2, p2) };
            AIBase.TestOutOfView = true;
            try
            {
                bool knownVar0Rejected = !AIInventory.CarriedHasRoomForTake(w2, p2, ObjectID.Wood, Entity.Null, variation: 0, chestSlot: -1);
                bool unknownVarAllowed = AIInventory.CarriedHasRoomForTake(w2, p2, ObjectID.Wood, Entity.Null);
                var probeUnknownVar = AIInventoryMenu.ProbeTakeApproach(w2, p2, o2, gTakeOffscreen, "", null, null);
                Check(sameAuxOk && diffAuxRejected && knownVar0Rejected && unknownVarAllowed && probeUnknownVar.Eligible,
                    $"W5a-C8 menu: visible auxDataIndex match={sameAuxOk}/diffReject={diffAuxRejected}, offscreen unknown-var tag slot preserved (var0Reject={knownVar0Rejected} unknownRoom={unknownVarAllowed} probe={probeUnknownVar.Eligible})");
            }
            finally { AIBase.TestOutOfView = false; }
        }

        // 9) Delta-1 C11 (menu probe sticky A): when both closer B(3,0) and sticky A(20,0) are routable one build later,
        //    ProbeTakeApproach & ProbeStoreApproach preserve sticky A(20,0) instead of letting closer B steal the pin!
        {
            var (w, p, b) = Setup();
            b[10] = Item(ObjectID.Wood, 5);
            AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(3, 0), openedUnix = 100, slots = 36, free = 20, items = new Dictionary<ObjectID, int> { [ObjectID.Wood] = 5 } });
            AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(20, 0), openedUnix = 100, slots = 36, free = 20, items = new Dictionary<ObjectID, int> { [ObjectID.Wood] = 5 } });
            var o = new AIObservation { pos = AIBody.Pos(w, p) };
            AIBase.TestOutOfView = true;
            try
            {
                var gTake = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "" };
                SetGoal(w, p, gTake);
                var pTakeStickyA = AIInventoryMenu.ProbeTakeApproach(w, p, o, gTake, "chest:20,0", null, null);
                var pTakeNormalB = AIInventoryMenu.ProbeTakeApproach(w, p, o, gTake, "", null, null);

                var gStore = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "" };
                SetGoal(w, p, gStore);
                var pStoreStickyA = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStore, "chest:20,0", false, null, null);
                var pStoreNormalB = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStore, "", false, null, null);

                Check(pTakeStickyA.Eligible && pTakeStickyA.RouteSteps >= 0 && pTakeStickyA.TargetKey == "chest:20,0"
                    && pTakeNormalB.Eligible && pTakeNormalB.TargetKey == "chest:3,0"
                    && pStoreStickyA.Eligible && pStoreStickyA.RouteSteps >= 0 && pStoreStickyA.TargetKey == "chest:20,0"
                    && pStoreNormalB.Eligible && pStoreNormalB.TargetKey == "chest:3,0",
                    $"W5a-C11 menu: sticky routable A(20,0) beats closer B(3,0) on handback for take ({pTakeStickyA.TargetKey}) and store ({pStoreStickyA.TargetKey}); normal picks B");
            }
            finally { AIBase.TestOutOfView = false; }
        }

        // 10) Same confirmed full chest, with a matching Wood stack and no route.
        {
            var (w, p, b) = Setup();
            b[10] = Item(ObjectID.Wood, 10);
            b[11] = Item(ObjectID.IronSword, 1);
            var memMergeable = new AIBase.ChestMem
            {
                id = ObjectID.Chest, tile = new int2(16, 0), openedUnix = 100, fromTable = true, tableFresh = true, slots = 36, free = 0,
                items = new Dictionary<ObjectID, int> { [ObjectID.Wood] = 5, [ObjectID.IronSword] = 1 },
            };
            AIBase.Memories.Add(memMergeable);
            AIBase.TestOutOfView = true;
            AIApproach.TestNoRoute = true;
            try
            {
                var o = new AIObservation { pos = AIBody.Pos(w, p) };
                var wood = AIInventoryMenu.IdleStoreRow(w, p, o, ObjectID.Wood, 1, "chest:16,0", "", out var blockWood);
                var sword = AIInventoryMenu.IdleStoreRow(w, p, o, ObjectID.IronSword, 1, "chest:16,0", "", out var blockSword);
                Check(wood == null && blockWood?.Kind == StepWhy.ChestNoWay && blockWood.MoveBlocked
                    && sword == null && blockSword?.Kind == StepWhy.NoChestRoom && !blockSword.MoveBlocked,
                    $"W5a-C12: a matching Wood stack reaches the route check and a sword stops at the room check (wood={blockWood?.Kind} sword={blockSword?.Kind})");
                AIApproach.TestNoRoute = false;
                AIShare.TestQuota = 2;
                var goal = new AIGoal();
                SetGoal(w, p, goal);
                var idle = AIInventoryMenu.IdleTakeRow(w, p, o, ObjectID.Wood, 5, "chest:16,0", "", out var refused);
                Check(idle != null && refused == null && idle.inventory.mode == "errand_take" && idle.inventory.count == 2
                    && !idle.progress && ReferenceEquals(AIGoals.Goal, goal), "idle take uses only its quota and leaves the goal unchanged");
            }
            finally
            {
                AIShare.TestQuota = int.MaxValue;
                AIBase.TestOutOfView = false;
                AIApproach.TestNoRoute = false;
            }
        }

        // 11) Migrated from core-tests ApproachScene: non-named take with 2 unopened offscreen base chests and no route
        //     preserves stickyTargetKey ("chest:18,0") instead of jumping back to closer (14,0);
        //     also verifies byCode == true rejects both ProbeStoreApproach and ProbeTakeApproach on real AIInventoryMenu.
        {
            var (w, p, b) = Setup();
            b[10] = Item(ObjectID.Wood, 5);
            AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(14, 0), openedUnix = 0, slots = 36, free = 5 });
            AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(18, 0), openedUnix = 0, slots = 36, free = 5 });
            var o = new AIObservation { pos = AIBody.Pos(w, p) };
            AIBase.TestOutOfView = true;
            AIApproach.TestNoRoute = true;
            try
            {
                var gTakeUnopened = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "" };
                SetGoal(w, p, gTakeUnopened);
                var pTakeUnopened = AIInventoryMenu.ProbeTakeApproach(w, p, o, gTakeUnopened, "", null, null);
                var pTakeSticky = AIInventoryMenu.ProbeTakeApproach(w, p, o, gTakeUnopened, "chest:18,0", null, null);
                Check(pTakeUnopened.Eligible && !pTakeUnopened.DirectNamed && !pTakeUnopened.HasAlternative
                    && pTakeUnopened.RouteSteps < 0 && pTakeUnopened.TargetKey == "chest:14,0"
                    && pTakeSticky.Eligible && pTakeSticky.RouteSteps < 0 && pTakeSticky.TargetKey == "chest:18,0",
                    $"W5a-S6-sticky: non-named take with 2 unopened no-route base chests preserves sticky chest:18,0 (default={pTakeUnopened.TargetKey} sticky={pTakeSticky.TargetKey})");

                var gStoreByCode = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "", byCode = true };
                SetGoal(w, p, gStoreByCode);
                var pStoreByCode = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStoreByCode, "", false, null, null);
                var gStoreReal = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "", byCode = false };
                SetGoal(w, p, gStoreReal);
                var pStoreReal = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStoreReal, "", false, null, null);

                var gTakeByCode = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "", byCode = true };
                SetGoal(w, p, gTakeByCode);
                var pTakeByCode = AIInventoryMenu.ProbeTakeApproach(w, p, o, gTakeByCode, "", null, null);
                var gTakeReal = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "", byCode = false };
                SetGoal(w, p, gTakeReal);
                var pTakeReal = AIInventoryMenu.ProbeTakeApproach(w, p, o, gTakeReal, "", null, null);

                Check(!pStoreByCode.Eligible && pStoreReal.Eligible && !pTakeByCode.Eligible && pTakeReal.Eligible,
                    $"W5a-S6-byCode: real ProbeStoreApproach/ProbeTakeApproach reject byCode=true and accept byCode=false (store={pStoreByCode.Eligible}/{pStoreReal.Eligible} take={pTakeByCode.Eligible}/{pTakeReal.Eligible})");
            }
            finally
            {
                AIBase.TestOutOfView = false;
                AIApproach.TestNoRoute = false;
            }
        }

        // 12) Store (named & non-named) and Take (named & non-named) probes run real ChestApproachRoute across all 6 plan kinds
        //     with expected RouteSteps, RouteWhy, and 0 memory writes (FoundAt / PlanResultCalls).
        {
            TunnelPlan MakePlan(bool partial, bool shutLeg, bool noCloser, bool frontAtEdge, bool nearFront, string words = "앞길 막힘")
            {
                var tp = new TunnelPlan
                {
                    partial = partial,
                    ShutLeg = shutLeg,
                    noCloser = noCloser,
                    FrontAtEdge = frontAtEdge,
                    nearFront = nearFront,
                    frontWords = words,
                };
                for (int i = 0; i < 6; i++) tp.path.Add(new int2(i, 0));
                return tp;
            }

            var cases = new[]
            {
                (name: "full", plan: MakePlan(false, false, false, false, false), usable: true, expectEnclosed: false),
                (name: "edge-clean", plan: MakePlan(true, false, false, true, false), usable: true, expectEnclosed: false),
                (name: "ShutLeg", plan: MakePlan(true, true, false, true, false, "막다른 구역"), usable: false, expectEnclosed: true),
                (name: "noCloser", plan: MakePlan(true, false, true, true, false, "물 막힘"), usable: false, expectEnclosed: true),
                (name: "!FrontAtEdge", plan: MakePlan(true, false, false, false, false, "창 안 끝"), usable: false, expectEnclosed: false),
                (name: "nearFront", plan: MakePlan(true, false, false, true, true, "앞길 미관측"), usable: false, expectEnclosed: false),
            };

            bool allSixOk = true;
            string failDetail = "";
            foreach (var tc in cases)
            {
                var (w, p, b) = Setup();
                b[10] = Item(ObjectID.Wood, 5);
                var ct = new int2(20, 0);
                AIBase.Memories.Add(new AIBase.ChestMem
                {
                    id = ObjectID.Chest, tile = ct, openedUnix = 100, slots = 36, free = 20,
                    items = new Dictionary<ObjectID, int> { [ObjectID.Wood] = 5 },
                });
                var o = new AIObservation { pos = AIBody.Pos(w, p) };
                AIChestWay.FoundAt.Clear();
                AIChestWay.PlanFoundAt.Clear();
                AIWayLayer.Memory.PlanResultCalls = 0;
                AIBase.TestOutOfView = true;
                AIApproach.TestPlanForStand = _ => tc.plan;
                try
                {
                    var gStoreNamed = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "chest:20,0" };
                    SetGoal(w, p, gStoreNamed);
                    var psNamed = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStoreNamed, "", false, null, null);

                    var gStoreNon = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "" };
                    SetGoal(w, p, gStoreNon);
                    var psNon = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStoreNon, "", false, null, null);

                    var gTakeNamed = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "chest:20,0" };
                    SetGoal(w, p, gTakeNamed);
                    var ptNamed = AIInventoryMenu.ProbeTakeApproach(w, p, o, gTakeNamed, "", null, null);

                    var gTakeNon = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "" };
                    SetGoal(w, p, gTakeNon);
                    var ptNon = AIInventoryMenu.ProbeTakeApproach(w, p, o, gTakeNon, "", null, null);

                    bool CheckProbe(DestApproachProbe pr)
                    {
                        if (!pr.Eligible) return false;
                        if (tc.usable) return pr.RouteSteps == 6 && pr.RouteWhy == "";
                        if (pr.RouteSteps != -1 || string.IsNullOrEmpty(pr.RouteWhy)) return false;
                        return tc.expectEnclosed
                            ? pr.RouteWhy.Contains(AIWayMemory.EnclosedWords(tc.plan.frontWords))
                            : pr.RouteWhy.Contains(tc.plan.frontWords);
                    }

                    bool memZero = AIChestWay.FoundAt.Count == 0 && AIChestWay.PlanFoundAt.Count == 0 && AIWayLayer.Memory.PlanResultCalls == 0;
                    if (!CheckProbe(psNamed) || !CheckProbe(psNon) || !CheckProbe(ptNamed) || !CheckProbe(ptNon) || !memZero)
                    {
                        allSixOk = false;
                        failDetail = $"{tc.name}: sn=({psNamed.RouteSteps},'{psNamed.RouteWhy}') s=({psNon.RouteSteps},'{psNon.RouteWhy}') tn=({ptNamed.RouteSteps},'{ptNamed.RouteWhy}') t=({ptNon.RouteSteps},'{ptNon.RouteWhy}') found={AIChestWay.FoundAt.Count} pr={AIWayLayer.Memory.PlanResultCalls}";
                        break;
                    }
                }
                finally
                {
                    AIBase.TestOutOfView = false;
                    AIApproach.TestPlanForStand = null;
                }
            }
            Check(allSixOk, $"W5a-inv-6kinds: Store/Take (named & non-named) run real ChestApproachRoute across 6 plan kinds with 0 memory writes ({(allSixOk ? "ok" : failDetail)})");
        }

        // 13) Rejected closer chest A (nearFront / !FrontAtEdge / noCloser / ShutLeg) + usable farther chest B:
        //     ProbeStoreApproach sets HasAlternative=true AND real ScriptChestErrand skips A and selects B;
        //     multi-stand chest skips rejected stand 1 and selects usable stand 2;
        //     ReviewBase.HasStorePrepAlternative rejects unusable partial plans on away-from-base and stored-chest paths.
        {
            TunnelPlan MakePlan(bool partial, bool shutLeg, bool noCloser, bool frontAtEdge, bool nearFront)
            {
                var tp = new TunnelPlan { partial = partial, ShutLeg = shutLeg, noCloser = noCloser, FrontAtEdge = frontAtEdge, nearFront = nearFront, frontWords = "막힘" };
                for (int i = 0; i < 4; i++) tp.path.Add(new int2(i, 0));
                return tp;
            }
            var badSet = new[]
            {
                MakePlan(true, false, false, true, true),  // nearFront
                MakePlan(true, false, false, false, false), // !FrontAtEdge
                MakePlan(true, false, true, true, false),  // noCloser
                MakePlan(true, true, false, true, false),  // ShutLeg
            };
            bool abChoiceOk = true;
            foreach (var bad in badSet)
            {
                var (w, p, b) = Setup();
                b[10] = Item(ObjectID.Wood, 5);
                var chestA = new int2(10, 0);
                var chestB = new int2(25, 0);
                AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = chestA, openedUnix = 100, slots = 36, free = 20 });
                AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = chestB, openedUnix = 100, slots = 36, free = 20 });
                var gStore = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "" };
                SetGoal(w, p, gStore);
                var o = new AIObservation { pos = AIBody.Pos(w, p) };
                AIBase.TestOutOfView = true;
                AIApproach.TestPlanForStand = st => st.Equals(chestA) ? bad : MakePlan(false, false, false, false, false);
                try
                {
                    var probe = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStore, "", false, null, null);
                    var cand = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
                    if (!probe.Eligible || !probe.HasAlternative || cand == null || !cand.inventory.errandTile.Equals(chestB))
                        abChoiceOk = false;
                }
                finally
                {
                    AIBase.TestOutOfView = false;
                    AIApproach.TestPlanForStand = null;
                }
            }

            // Multi-stand chest: stand 1 rejected (nearFront), stand 2 usable (edge-clean) -> routable.
            bool multiStandOk;
            {
                var (w, p, b) = Setup();
                b[10] = Item(ObjectID.Wood, 5);
                var ct = new int2(20, 0);
                AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = ct, openedUnix = 100, slots = 36, free = 20 });
                var gStore = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "chest:20,0" };
                SetGoal(w, p, gStore);
                var o = new AIObservation { pos = AIBody.Pos(w, p) };
                AIBase.TestOutOfView = true;
                AICraft.TestStandsFor = _ => new List<int2> { new int2(19, 0), new int2(21, 0) };
                AIApproach.TestPlanForStand = st => st.x == 19 ? MakePlan(true, false, false, true, true) : MakePlan(true, false, false, true, false);
                try
                {
                    var probe = AIInventoryMenu.ProbeStoreApproach(w, p, o, gStore, "", false, null, null);
                    multiStandOk = probe.Eligible && probe.RouteSteps == 4;
                }
                finally
                {
                    AIBase.TestOutOfView = false;
                    AICraft.TestStandsFor = null;
                    AIApproach.TestPlanForStand = null;
                }
            }

            // ReviewBase.HasStorePrepAlternative applies CanUseApproachPlan on both away-from-base and offscreen stored-chest paths.
            bool prepAltOk;
            {
                var (w, p, b) = Setup();
                b[10] = Item(ObjectID.Wood, 10);
                var holder = new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(22, 0), openedUnix = 100, slots = 36, free = 10, items = new Dictionary<ObjectID, int> { [ObjectID.Chest] = 1 } };
                AIBase.Memories.Add(holder);
                var gStore = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10, where = "" };
                SetGoal(w, p, gStore);
                var o = new AIObservation { pos = AIBody.Pos(w, p) };
                AIBase.TestOutOfView = true;
                try
                {
                    ReviewBase.TestStoreAwayFromBase = true;
                    ReviewBase.TestPlanC = _ => MakePlan(true, false, true, true, false); // noCloser rejected
                    bool awayBad = !ReviewBase.HasStorePrepAlternative(w, p, o, gStore);
                    ReviewBase.TestPlanC = _ => MakePlan(false, false, false, false, false);
                    bool awayGood = ReviewBase.HasStorePrepAlternative(w, p, o, gStore);
                    ReviewBase.TestStoreAwayFromBase = false;
                    ReviewBase.TestPlanC = null;

                    AITestSwitches.ChestSortActive = true;
                    ReviewBase.TestStoredChestKnown = true;
                    AIApproach.TestPlanForStand = _ => MakePlan(true, false, false, true, true); // nearFront rejected
                    bool storedBad = !ReviewBase.HasStorePrepAlternative(w, p, o, gStore);
                    AIApproach.TestPlanForStand = _ => MakePlan(true, false, false, true, false); // edge-clean usable
                    bool storedGood = ReviewBase.HasStorePrepAlternative(w, p, o, gStore);
                    prepAltOk = awayBad && awayGood && storedBad && storedGood;
                }
                finally
                {
                    ReviewBase.TestStoreAwayFromBase = false;
                    ReviewBase.TestPlanC = null;
                    AITestSwitches.ChestSortActive = false;
                    ReviewBase.TestStoredChestKnown = false;
                    AIApproach.TestPlanForStand = null;
                    AIBase.TestOutOfView = false;
                }
            }
            Check(abChoiceOk && multiStandOk && prepAltOk,
                $"W5a-inv-consistency: Store skips rejected A to pick B ({abChoiceOk}), multi-stand skips bad stand 1 ({multiStandOk}), HasStorePrepAlternative applies CanUseApproachPlan ({prepAltOk})");
        }

        // 14) CR-D2: omitted-where take excludes far inactive outside chest; explicit chest:/area:, JustLookedAt, and in-view reach it.
        {
            var (w, p, b) = Setup();
            var farTile = new int2(50, 0);
            AIBase.Memories.Add(new AIBase.ChestMem
            {
                id = ObjectID.Chest, tile = farTile, openedUnix = 100, slots = 36, free = 20,
                items = new Dictionary<ObjectID, int> { [ObjectID.Wood] = 8 },
            });
            var o = new AIObservation { pos = AIBody.Pos(w, p) };
            AIBase.TestOutOfView = true;
            try
            {
                var gEmpty = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "" };
                SetGoal(w, p, gEmpty);
                var candEmpty = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
                var probeEmpty = AIInventoryMenu.ProbeTakeApproach(w, p, o, gEmpty, "", null, null);

                var gNull = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "null" };
                SetGoal(w, p, gNull);
                var candNull = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
                var probeNull = AIInventoryMenu.ProbeTakeApproach(w, p, o, gNull, "", null, null);

                var gNamed = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "chest:50,0" };
                SetGoal(w, p, gNamed);
                var candNamed = AIInventoryMenu.GoalChestFirst(w, p, o, "");
                var probeNamed = AIInventoryMenu.ProbeTakeApproach(w, p, o, gNamed, "", null, null);

                var gArea = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = "area:32,0,32" };
                SetGoal(w, p, gArea);
                var candArea = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
                var probeArea = AIInventoryMenu.ProbeTakeApproach(w, p, o, gArea, "", null, null);

                AIInventory.JustLookedAt = (unix, t) => math.all(t == farTile);
                SetGoal(w, p, gEmpty);
                var candLooked = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
                var probeLooked = AIInventoryMenu.ProbeTakeApproach(w, p, o, gEmpty, "", null, null);
                AIInventory.JustLookedAt = null;

                // In-view entity at (50,0) with TestOutOfView=false makes omitted-where take active
                AIBase.TestOutOfView = false;
                var visChest = new Entity { Index = 150 };
                var visBuf = new DynamicBuffer<ContainedObjectsBuffer>();
                for (int i = 0; i < 10; i++) visBuf.Add(default);
                visBuf[0] = Item(ObjectID.Wood, 8);
                w.EntityManager.PutBuffer(visChest, visBuf);
                w.EntityManager.PutBuffer(visChest, new DynamicBuffer<InventoryBuffer> { new InventoryBuffer { startIndex = 0, size = 10, maxSize = 10 } });
                w.EntityManager.Put(visChest, new ObjectDataCD { objectID = ObjectID.Chest });
                w.EntityManager.Put(visChest, new InventoryAutoTransferEnabledCD());
                w.EntityManager.Put(visChest, new LocalTransform { Position = new float3(50, 0, 0) });
                SetGoal(w, p, gEmpty);
                var candVisible = AIInventoryMenu.ScriptChestErrand(w, p, o, "");

                Check(candEmpty == null && !probeEmpty.Eligible
                    && candNull == null && !probeNull.Eligible
                    && candNamed != null && candNamed.inventory.errandTile.x == 50 && probeNamed.Eligible
                    && candArea != null && candArea.inventory.errandTile.x == 50 && probeArea.Eligible
                    && candLooked != null && candLooked.inventory.errandTile.x == 50 && probeLooked.Eligible
                    && candVisible != null && candVisible.inventory.errandTile.x == 50,
                    $"CR-D2: omitted-where take excludes far inactive chest (empty={candEmpty == null}/{!probeEmpty.Eligible} null={candNull == null}/{!probeNull.Eligible} named={candNamed != null}/{probeNamed.Eligible} area={candArea != null}/{probeArea.Eligible} looked={candLooked != null}/{probeLooked.Eligible} vis={candVisible != null})");
            }
            finally
            {
                AIInventory.JustLookedAt = null;
                AIBase.TestOutOfView = false;
            }
        }
    }
}
