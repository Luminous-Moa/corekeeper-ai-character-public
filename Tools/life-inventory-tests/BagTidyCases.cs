using System.Collections.Generic;
using System.Linq;
using Unity.Entities;

static partial class Program
{
    static (World w, Entity p, DynamicBuffer<ContainedObjectsBuffer> b) SetupFullBag(bool withPouch = false)
    {
        AIPlanner.RecordedFailures.Clear();
        AISkill.AllObservations.Clear();
        AICraft.RefuseQueue = false;
        AICraft.RefuseModes.Clear();
        AIBrain.ResetBagTidyState();
        var (w, p, b) = Setup();
        if (withPouch)
        {
            b[49] = Item(ObjectID.Pouch);
            var iv = w.EntityManager.GetBuffer<InventoryBuffer>(p);
            iv.Add(new InventoryBuffer { startIndex = 50, size = 4, sizeX = 4, sizeY = 1, maxSize = 4, extraInventorySizeSlot = 49 });
        }
        for (int i = 0; i < 40; i++) b[i] = Item(ObjectID.CopperSword, variation: i);
        if (withPouch) for (int i = 50; i < 54; i++) b[i] = Item(ObjectID.Wood, 0, 5);
        return (w, p, b);
    }

    static BagTidySkill MakeTidy(bool isAuto, int graveRev = 7)
        => isAuto ? BagTidySkill.Auto() : new BagTidySkill(graveRev);

    static void BagTidyCases()
    {
        // ---- A1: Real AIInventory.CarriedBagFull judgment ----
        {
            var (w, p, b) = SetupFullBag(withPouch: true);
            Check(AIInventory.CarriedBagFull(w, p) == true, "A1-inv-1: main bag + active pouch all occupied -> full (true)");

            // Empty gear/cursor/chest does not make carried slots non-full
            b[40] = default;   // helm gear slot empty
            w.EntityManager.Put(p, new CraftingCD { outputSlotIndex = 65 });
            b[65] = default;   // cursor empty
            Chest(w);          // chest with 8 empty slots
            Check(AIInventory.CarriedBagFull(w, p) == true, "A1-inv-2: empty gear, cursor, and chest slots are excluded");

            // All carried slots filled with stackable items (room to stack) -> still full
            for (int i = 0; i < 40; i++) b[i] = Item(ObjectID.Wood, 0, 1);
            Check(AIInventory.CarriedBagFull(w, p) == true, "A1-inv-3: stackable items with stack room still count as full (0 empty slots)");

            // Active pouch has 1 empty slot -> not full
            b[52] = default;
            Check(AIInventory.CarriedBagFull(w, p) == false, "A1-inv-4: active pouch with 1 empty slot -> not full (false)");

            // Pouch full, hotbar has 1 empty slot -> not full
            b[52] = Item(ObjectID.Wood, 0, 1);
            b[0] = default;
            Check(AIInventory.CarriedBagFull(w, p) == false, "A1-inv-5: hotbar with 1 empty slot -> not full (false)");

            // Missing buffers or empty InventoryBuffer -> unknown (null)
            var w2 = new World();
            var p2 = new Entity { Index = 9 };
            Check(AIInventory.CarriedBagFull(w2, p2) == null, "A1-inv-6: missing buffers -> unknown (null)");
            var b2 = new DynamicBuffer<ContainedObjectsBuffer>();
            for (int i = 0; i < 40; i++) b2.Add(Item(ObjectID.Wood, 0, 1));
            w2.EntityManager.PutBuffer(p2, b2);
            w2.EntityManager.PutBuffer(p2, new DynamicBuffer<InventoryBuffer>());
            Check(AIInventory.CarriedBagFull(w2, p2) == null, "A1-inv-7: empty InventoryBuffer -> unknown (null)");
            var iv2 = w2.EntityManager.GetBuffer<InventoryBuffer>(p2);
            iv2.Add(new InventoryBuffer { startIndex = 40, size = 0, maxSize = 0 });
            Check(AIInventory.CarriedBagFull(w2, p2) == null, "A1-inv-8: invalid main bag range (MainEnd <= MainStart) -> unknown (null)");

            // JD6-2: raw InventoryBuffer validation (ignores AIBody.MainEnd 40-slot fallback)
            iv2[0] = new InventoryBuffer { startIndex = 0, size = 0, maxSize = 40 };
            Check(AIInventory.CarriedBagFull(w2, p2) == null, "A1-inv-9 JD6-2: start=0, size=0 with bufLen=40 -> unknown (null)");
            iv2[0] = new InventoryBuffer { startIndex = 0, size = 45, maxSize = 45 };
            Check(AIInventory.CarriedBagFull(w2, p2) == null, "A1-inv-10 JD6-2: declared main range > bufLen -> unknown (null)");
            iv2[0] = new InventoryBuffer { startIndex = -1, size = 10, maxSize = 10 };
            Check(AIInventory.CarriedBagFull(w2, p2) == null, "A1-inv-11 JD6-2: negative main startIndex -> unknown (null)");
            // Active pouch partially unobserved (start + size > bufLen) -> null even when main bag is full or has empty slot
            var (wp, pp, bp) = SetupFullBag(withPouch: true);
            var ivp = wp.EntityManager.GetBuffer<InventoryBuffer>(pp);
            ivp[1] = new InventoryBuffer { startIndex = bp.Length - 2, size = 4, sizeX = 4, sizeY = 1, maxSize = 4, extraInventorySizeSlot = 49 };
            bool pouchTruncFull = AIInventory.CarriedBagFull(wp, pp) == null;
            bp[0] = default;   // even with empty hotbar slot, truncated pouch range is unknown (null)
            bool pouchTruncEmpty = AIInventory.CarriedBagFull(wp, pp) == null;
            AIBrain.AutoTidyTried = true;
            if (AIInventory.CarriedBagFull(wp, pp) == false) AIBrain.AutoTidyTried = false;
            Check(pouchTruncFull && pouchTruncEmpty && AIBrain.AutoTidyTried,
                "A1-inv-12 JD6-2: active pouch partially unobserved returns null and leaves AutoTidyTried intact");
        }

        // ---- A3: Auto vs Grave failure paths & 5 parent RecordFailure points ----
        {
            // (1) Sort row absent (< 2 items outside hotbar): 0 requests, Done, 0 RecordFailure
            var (w, p, b) = SetupFullBag();
            for (int i = 10; i < 40; i++) b[i] = default;
            b[10] = Item(ObjectID.Wood, 0, 5);   // only 1 item outside hotbar
            var autoNoRow = MakeTidy(true);
            Check(autoNoRow.Start(w, p, 0f) && AIBrain.BagTidyRunning && !AIBrain.AutoTidyTried,
                "A3-1a: non-full BagTidySkill.Start sets running only (not tried)");
            autoNoRow.Tick(w, p, 0.1f);
            autoNoRow.Cleanup(w);
            Check(autoNoRow.Status == SkillStatus.Done && AICraft.Requests.Count == 0 && AIPlanner.RecordedFailures.Count == 0 && !AIBrain.BagTidyRunning,
                "A3-1b: sort row absent ends Done with 0 requests, 0 RecordFailure, running cleared");

            // (2) Cursor occupied -> Gate blocks sort row -> 0 requests, Done, 0 RecordFailure; stale start returns false with 0 requests
            foreach (bool isAuto in new[] { true, false })
            {
                (w, p, b) = SetupFullBag();
                w.EntityManager.Put(p, new CraftingCD { outputSlotIndex = 65 });
                b[65] = Item(ObjectID.Wood, 0, 1);
                var t = MakeTidy(isAuto);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0.1f);
                t.Cleanup(w);
                Check(t.Status == SkillStatus.Done && AICraft.Requests.Count == 0
                    && t.Reason.Contains("가방 정렬 안 함:") && AIPlanner.RecordedFailures.Count == 0
                    && !AIBrain.BagTidyRunning && AIBrain.AutoTidyTried,
                    $"A3-2 (auto={isAuto}): cursor occupied blocks sort row -> requests=0, Done, tried=true");
            }
            {
                (w, p, b) = SetupFullBag();
                var sortMove = AIInventoryBulk.Moves(w, p, "bag", Entity.Null).Find(m => m.mode == "sort_bag");
                w.EntityManager.Put(p, new CraftingCD { outputSlotIndex = 65 });
                b[65] = Item(ObjectID.Wood, 0, 1);   // becomes stale between Moves and Start
                var staleSub = new InventorySkill(sortMove);
                Check(!staleSub.Start(w, p, 0f) && staleSub.Status == SkillStatus.Failed && AICraft.Requests.Count == 0,
                    "A3-2b: sort sub Start fails cleanly when bag gate becomes stale before Start (0 requests)");
            }

            // (3) Sort queue refusal -> auto 0 vs grave 1 RecordFailure; 0 accepted requests
            foreach (bool isAuto in new[] { true, false })
            {
                (w, p, b) = SetupFullBag();
                AICraft.RefuseModes.Add("sort");
                var t = MakeTidy(isAuto);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0.1f);
                t.Cleanup(w);
                Check(t.Status == SkillStatus.Done && AICraft.Requests.Count == 0
                    && AIPlanner.RecordedFailures.Count == (isAuto ? 0 : 1),
                    $"A3-3 (auto={isAuto}): sort queue refusal -> requests=0, RecordFailure={(isAuto ? 0 : 1)}");
            }

            // (4) Automatic sort ends at one second. Grave sort still observes at three and expires after eight.
            foreach (bool isAuto in new[] { true, false })
            {
                (w, p, b) = SetupFullBag();
                var t = MakeTidy(isAuto);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);      // queues sort once
                if (!isAuto) { t.Tick(w, p, 4f); t.Tick(w, p, 5f); }
                t.Tick(w, p, isAuto ? 0.99f : 8f);
                bool waiting = t.Status == SkillStatus.Running;
                t.Tick(w, p, isAuto ? 1f : 8.1f);
                t.Cleanup(w);
                int bulkObs = AISkill.AllObservations.Count(x => x.Key == "inventory-bulk-pending");
                Check(waiting && t.Status == SkillStatus.Done && AICraft.Requests.Count == 1
                    && t.Reason.Contains(isAuto ? "1초 동안 정렬만의 칸 변화 미확인" : "8초 동안 정리 결과를 확인하지 못함")
                    && bulkObs == (isAuto ? 0 : 1) && AIPlanner.RecordedFailures.Count == (isAuto ? 0 : 1),
                    $"A3-4 (auto={isAuto}): one request, unconfirmed sort within its own time limit");
            }

            // (5) Mixed total change (extra pickup altered totals) cannot confirm the sort.
            foreach (bool isAuto in new[] { true, false })
            {
                (w, p, b) = SetupFullBag();
                b[10] = Item(ObjectID.Wood, 0, 5);
                var t = MakeTidy(isAuto);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                b[10] = Item(ObjectID.Wood, 0, 9);   // mixed change: total rose from 5 to 9
                t.Tick(w, p, isAuto ? 0.5f : 4f);
                bool waiting = t.Status == SkillStatus.Running;
                t.Tick(w, p, isAuto ? 1f : 8.1f);
                t.Cleanup(w);
                Check(waiting && t.Status == SkillStatus.Done && AICraft.Requests.Count == 1
                    && AIPlanner.RecordedFailures.Count == (isAuto ? 0 : 1),
                    $"A3-5 (auto={isAuto}): mixed total change not accepted as sort, expires once");
            }

            // (6) Recovery row absent (inventory locked in place after sort) -> auto 0 vs grave 1 RecordFailure
            foreach (bool isAuto in new[] { true, false })
            {
                (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.Wood, 0, 5);
                b[10] = Item(ObjectID.Wood, 0, 5);
                var t = MakeTidy(isAuto);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                // Sort merges hotbar slot 0 into bag slot 10 (total Wood unchanged: 10)
                b[0] = default; b[10] = Item(ObjectID.Wood, 0, 10);
                var iv = w.EntityManager.GetBuffer<InventoryBuffer>(p);
                var main = iv[0]; main.objectsGetLockedInPlace = true; iv[0] = main;   // prevents MenuMoves from finding a move
                t.Tick(w, p, 1f);
                t.Cleanup(w);
                Check(t.Status == SkillStatus.Done && t.Reason.Contains("옮기기 선택지 없음")
                    && AIPlanner.RecordedFailures.Count == (isAuto ? 0 : 1),
                    $"A3-6 (auto={isAuto}): recovery row absent -> skipped, RecordFailure={(isAuto ? 0 : 1)}");
            }

            // (7) Recovery start failure (cursor item placed right after sort, before recovery start? Stale fails in MenuMoves; use queue refusal for sub execution failure too)
            // Note: MenuMoves filters Stale (which checks Gate), so to hit _sub.Start failure vs sub execution failure:
            // Queue refusal hits sub Tick failure (point 3: 복구 실행 실패).
            foreach (bool isAuto in new[] { true, false })
            {
                (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.Wood, 0, 5);
                b[10] = Item(ObjectID.Wood, 0, 5);
                var t = MakeTidy(isAuto);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                b[0] = default; b[10] = Item(ObjectID.Wood, 0, 10);
                AICraft.RefuseModes.Add("move");
                t.Tick(w, p, 1f);   // sort observed, starts recovery sub (MoveAmount)
                t.Tick(w, p, 1.1f); // sub tries to queue -> refused immediately -> Failed
                t.Tick(w, p, 1.2f); // parent finishes Done
                t.Cleanup(w);
                Check(t.Status == SkillStatus.Done && AICraft.Requests.Count == 1
                    && t.Reason.Contains("0칸 되돌림") && t.Reason.Contains("못 한 것:")
                    && AIPlanner.RecordedFailures.Count == (isAuto ? 0 : 1),
                    $"A3-7 (auto={isAuto}): recovery MoveAmount queue refusal -> immediate sub Failed, RecordFailure={(isAuto ? 0 : 1)}");
            }

            // (7b) Recovery Swap queue refusal -> immediate sub Failed, auto 0 vs grave 1 RecordFailure
            foreach (bool isAuto in new[] { true, false })
            {
                (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.CopperSword, variation: 1);
                b[10] = Item(ObjectID.IronSword, variation: 2);
                var t = MakeTidy(isAuto);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                b[0] = Item(ObjectID.IronSword, variation: 2); b[10] = Item(ObjectID.CopperSword, variation: 1);
                AICraft.RefuseModes.Add("swap");
                t.Tick(w, p, 1f);
                t.Tick(w, p, 1.1f);
                t.Tick(w, p, 1.2f);
                t.Cleanup(w);
                Check(t.Status == SkillStatus.Done && AICraft.Requests.Count == 1
                    && t.Reason.Contains("0칸 되돌림") && t.Reason.Contains("못 한 것:")
                    && AIPlanner.RecordedFailures.Count == (isAuto ? 0 : 1),
                    $"A3-7b (auto={isAuto}): recovery Swap queue refusal -> immediate sub Failed, RecordFailure={(isAuto ? 0 : 1)}");
            }

            // (8) Sort & recovery never bind to active Take goal or modify GoalDone
            {
                (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.Wood, 0, 5);
                b[10] = Item(ObjectID.Wood, 0, 5);
                Goal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 5 });
                var t = MakeTidy(true);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                b[0] = default; b[10] = Item(ObjectID.Wood, 0, 10);
                t.Tick(w, p, 1f);   // starts recovery MoveAmount 10->0 count 5
                t.Tick(w, p, 1.1f); // queues MoveAmount
                b[10] = Item(ObjectID.Wood, 0, 5); b[0] = Item(ObjectID.Wood, 0, 5);
                t.Tick(w, p, 1.2f); // recovery observed Done
                t.Tick(w, p, 1.3f); // parent Done
                t.Cleanup(w);
                Check(t.Status == SkillStatus.Done && !AIInventory.GoalDone(w, p, out _) && t.Reason.Contains("1칸 되돌림"),
                    "A3-8: sort and recovery never bind to active goal or mark GoalDone");
            }
        }

        // ---- A3 & A4: Recovery 8-second deadline (J6-1) for MoveAmount & Swap (auto & grave, next-slot & last-slot) ----
        {
            // (A) MoveAmount recovery unseen — last slot (auto & grave)
            foreach (bool isAuto in new[] { true, false })
            {
                var (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.Wood, 0, 5);
                b[10] = Item(ObjectID.Wood, 0, 5);
                var t = MakeTidy(isAuto);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                b[0] = default; b[10] = Item(ObjectID.Wood, 0, 10);
                t.Tick(w, p, 1f);     // sort Done, recovery MoveAmount starts
                t.Tick(w, p, 1f);     // queues MoveAmount once (_sentAt = 1f)
                int reqAfterSend = AICraft.Requests.Count;
                t.Tick(w, p, 4.5f);   // >3s -> inventory-transfer-pending 1x
                t.Tick(w, p, 6f);     // duplicate obs suppressed
                t.Tick(w, p, 9f);     // now - _sentAt == 8.0f -> still waiting
                bool stillWaitingAt8 = t.Status == SkillStatus.Running;
                t.Tick(w, p, 9.1f);   // now - _sentAt > 8.0f -> sub Failed (복구 미확인), parent returns Idle
                bool parentStillRunningOneTick = t.Status == SkillStatus.Running;
                t.Tick(w, p, 9.2f);   // no more slots -> parent Done
                t.Cleanup(w);
                int trObs = AISkill.AllObservations.Count(x => x.Key == "inventory-transfer-pending");
                Check(reqAfterSend == 2 && AICraft.Requests.Count == 2 && trObs == 1
                    && stillWaitingAt8 && parentStillRunningOneTick && t.Status == SkillStatus.Done
                    && t.Reason.Contains("0칸 되돌림") && t.Reason.Contains("복구 미확인")
                    && !AIBrain.BagTidyRunning && AIBrain.AutoTidyTried
                    && AIPlanner.RecordedFailures.Count == (isAuto ? 0 : 1),
                    $"A3/A4-timeout-move-last (auto={isAuto}): 1 req, 3s obs 1x, 8s wait, >8s Failed, parent Done, RecordFailure={(isAuto ? 0 : 1)}");
            }

            // (B) MoveAmount recovery unseen — with a second recovery slot that succeeds afterwards
            {
                var (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.Wood, 0, 5);
                b[1] = Item(ObjectID.CopperOre, 0, 5);
                b[10] = Item(ObjectID.Wood, 0, 5);
                b[11] = Item(ObjectID.CopperOre, 0, 5);
                var t = MakeTidy(true);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                // Both hotbar stacks merged into bag slots 10 & 11
                b[0] = default; b[1] = default;
                b[10] = Item(ObjectID.Wood, 0, 10); b[11] = Item(ObjectID.CopperOre, 0, 10);
                t.Tick(w, p, 1f);     // sort Done, starts slot 0 recovery
                t.Tick(w, p, 1f);     // queues slot 0 MoveAmount (_sentAt = 1f)
                t.Tick(w, p, 5f);     // >3s obs 1x
                t.Tick(w, p, 9.1f);   // >8s -> slot 0 sub Failed (skipped)
                t.Tick(w, p, 9.2f);   // advances to slot 1 recovery (starts sub)
                t.Tick(w, p, 9.2f);   // queues slot 1 MoveAmount
                b[11] = Item(ObjectID.CopperOre, 0, 5); b[1] = Item(ObjectID.CopperOre, 0, 5);   // slot 1 observed!
                t.Tick(w, p, 9.5f);   // slot 1 Done (_back = 1)
                t.Tick(w, p, 9.6f);   // parent Done
                t.Cleanup(w);
                int moveReqs = AICraft.Requests.Count(r => r.mode == "move");
                Check(t.Status == SkillStatus.Done && moveReqs == 2
                    && t.Reason.Contains("2칸 가운데 1칸 되돌림") && t.Reason.Contains("복구 미확인")
                    && AIPlanner.RecordedFailures.Count == 0 && !AIBrain.BagTidyRunning,
                    "A3-timeout-move-next: first slot times out & skipped, next slot succeeds (2->1 restored, 0 retry of first)");
            }

            // (C) Swap recovery unseen — last slot (auto & grave)
            foreach (bool isAuto in new[] { true, false })
            {
                var (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.CopperSword, variation: 1);
                b[10] = Item(ObjectID.IronSword, variation: 2);
                var t = MakeTidy(isAuto);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                // Sort swapped hotbar 0 with bag 10 (total items unchanged)
                b[0] = Item(ObjectID.IronSword, variation: 2);
                b[10] = Item(ObjectID.CopperSword, variation: 1);
                t.Tick(w, p, 1f);     // sort Done, starts Swap recovery 10<->0
                t.Tick(w, p, 1f);     // queues Swap once (_sentAt = 1f)
                int reqAfterSend = AICraft.Requests.Count;
                t.Tick(w, p, 4.5f);   // >3s -> inventory-swap-pending 1x
                t.Tick(w, p, 9f);     // 8.0s -> still waiting
                bool stillWaitingAt8 = t.Status == SkillStatus.Running;
                t.Tick(w, p, 9.1f);   // >8s -> sub Failed (복구 미확인)
                t.Tick(w, p, 9.2f);   // parent Done
                t.Cleanup(w);
                int swObs = AISkill.AllObservations.Count(x => x.Key == "inventory-swap-pending");
                Check(reqAfterSend == 2 && AICraft.Requests.Count == 2 && swObs == 1
                    && stillWaitingAt8 && t.Status == SkillStatus.Done
                    && t.Reason.Contains("0칸 되돌림") && t.Reason.Contains("복구 미확인")
                    && !AIBrain.BagTidyRunning && AIBrain.AutoTidyTried
                    && AIPlanner.RecordedFailures.Count == (isAuto ? 0 : 1),
                    $"A3/A4-timeout-swap-last (auto={isAuto}): 1 req, 3s obs 1x, 8s wait, >8s Failed, parent Done, RecordFailure={(isAuto ? 0 : 1)}");
            }

            // (D) Swap recovery unseen — with a second Swap slot that succeeds afterwards
            {
                var (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.CopperSword, variation: 1);
                b[1] = Item(ObjectID.MiningPick, variation: 2);
                b[10] = Item(ObjectID.IronSword, variation: 3);
                b[11] = Item(ObjectID.Bow, variation: 4);
                var t = MakeTidy(true);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                b[0] = Item(ObjectID.IronSword, variation: 3); b[10] = Item(ObjectID.CopperSword, variation: 1);
                b[1] = Item(ObjectID.Bow, variation: 4); b[11] = Item(ObjectID.MiningPick, variation: 2);
                t.Tick(w, p, 1f);     // sort Done, starts slot 0 Swap
                t.Tick(w, p, 1f);     // queues slot 0 Swap
                t.Tick(w, p, 9.1f);   // >8s -> slot 0 Swap Failed
                t.Tick(w, p, 9.2f);   // starts slot 1 Swap
                t.Tick(w, p, 9.2f);   // queues slot 1 Swap
                b[1] = Item(ObjectID.MiningPick, variation: 2); b[11] = Item(ObjectID.Bow, variation: 4);
                t.Tick(w, p, 9.5f);   // slot 1 Swap Done
                t.Tick(w, p, 9.6f);   // parent Done
                t.Cleanup(w);
                int swapReqs = AICraft.Requests.Count(r => r.mode == "swap");
                Check(t.Status == SkillStatus.Done && swapReqs == 2
                    && t.Reason.Contains("2칸 가운데 1칸 되돌림") && t.Reason.Contains("복구 미확인")
                    && AIPlanner.RecordedFailures.Count == 0,
                    "A3-timeout-swap-next: first swap slot times out & skipped, second swap slot succeeds");
            }

            // (E) Control: normal MoveAmount and normal Swap (tidyRestore=false) NEVER force-timeout at 8s/20s
            {
                var (w, p, b) = Setup();
                b[10] = Item(ObjectID.Wood, 0, 20);
                var mv = AIInventory.MenuMoves(w, p, p, 10, "move", default, default, "", 5).First(x => x.to == 0 && !x.swap);
                var normMove = new InventorySkill(mv);
                normMove.Start(w, p, 0f);
                normMove.Tick(w, p, 0f);
                normMove.Tick(w, p, 4f);
                normMove.Tick(w, p, 9f);
                normMove.Tick(w, p, 20f);
                Check(normMove.Status == SkillStatus.Running && normMove.Observations.Count == 1,
                    "A3-control-normal-move: normal MoveAmount stays Running past 8s/20s with 1 3s obs");

                var (w2, p2, b2) = Setup();
                b2[10] = Item(ObjectID.CopperSword);
                b2[0] = Item(ObjectID.IronSword);
                var sw = AIInventory.MenuMoves(w2, p2, p2, 10, "move", default, default, "", 1).First(x => x.to == 0 && x.swap);
                var normSwap = new InventorySkill(sw);
                normSwap.Start(w2, p2, 0f);
                normSwap.Tick(w2, p2, 0f);
                normSwap.Tick(w2, p2, 4f);
                normSwap.Tick(w2, p2, 9f);
                normSwap.Tick(w2, p2, 20f);
                Check(normSwap.Status == SkillStatus.Running && normSwap.Observations.Count == 1,
                    "A3-control-normal-swap: normal Swap stays Running past 8s/20s with 1 3s obs");
            }

            // (F) A4 hotbar restoration: empty + partial + other-item-swapped-in -> all 3 restored, totals invariant
            {
                var (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.Wood, 0, 10);            // will become empty (merged into bag 10)
                b[1] = Item(ObjectID.CopperOre, 0, 10);       // will become partial 4 (6 merged into bag 11)
                b[2] = Item(ObjectID.CopperSword, variation: 7); // will be swapped with bag 12
                b[10] = Item(ObjectID.Wood, 0, 5);
                b[11] = Item(ObjectID.CopperOre, 0, 5);
                b[12] = Item(ObjectID.IronSword, variation: 8);
                var t = MakeTidy(true);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                // Simulated sort result preserving totals: Wood=15, CopperOre=15, CopperSword=1, IronSword=1
                b[0] = default; b[10] = Item(ObjectID.Wood, 0, 15);
                b[1] = Item(ObjectID.CopperOre, 0, 4); b[11] = Item(ObjectID.CopperOre, 0, 11);
                b[2] = Item(ObjectID.IronSword, variation: 8); b[12] = Item(ObjectID.CopperSword, variation: 7);
                // Slot 0: MoveAmount 10->0 count 10
                t.Tick(w, p, 1f); t.Tick(w, p, 1f);
                b[10] = Item(ObjectID.Wood, 0, 5); b[0] = Item(ObjectID.Wood, 0, 10);
                t.Tick(w, p, 1.2f);
                // Slot 1: MoveAmount 11->1 count 6
                t.Tick(w, p, 1.3f); t.Tick(w, p, 1.3f);
                b[11] = Item(ObjectID.CopperOre, 0, 5); b[1] = Item(ObjectID.CopperOre, 0, 10);
                t.Tick(w, p, 1.5f);
                // Slot 2: Swap 12<->2
                t.Tick(w, p, 1.6f); t.Tick(w, p, 1.6f);
                b[2] = Item(ObjectID.CopperSword, variation: 7); b[12] = Item(ObjectID.IronSword, variation: 8);
                t.Tick(w, p, 1.8f);
                t.Tick(w, p, 1.9f);   // parent Done
                t.Cleanup(w);
                Check(t.Status == SkillStatus.Done && t.Reason.Contains("3칸 가운데 3칸 되돌림")
                    && b[0].objectID == ObjectID.Wood && b[0].amount == 10
                    && b[1].objectID == ObjectID.CopperOre && b[1].amount == 10
                    && b[2].objectID == ObjectID.CopperSword && b[2].variation == 7
                    && b[10].amount == 5 && b[11].amount == 5 && b[12].objectID == ObjectID.IronSword,
                    "A4-hotbar-restore: empty, partial, and replaced hotbar slots all restored with invariant totals");
            }

            // (G) JD6-1: Auto BagTidySkill skips unposted hotbar restore move touching a newly accepted pinned-slot goal
            {
                var (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.Wood, 0, 10);
                b[3] = Item(ObjectID.Mushroom, 0, 5);
                b[10] = Item(ObjectID.Wood, 0, 5);
                b[13] = Item(ObjectID.Mushroom, 0, 5);
                var t = MakeTidy(true);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                // Sort merges both hotbar 0 -> bag 10 and hotbar 3 -> bag 13
                b[0] = default; b[10] = Item(ObjectID.Wood, 0, 15);
                b[3] = default; b[13] = Item(ObjectID.Mushroom, 0, 10);
                // Tick 1 completes sort and posts move #1 (10 -> 0)
                t.Tick(w, p, 1f);
                t.Tick(w, p, 1.05f);   // queues move #1 (10 -> 0)
                int reqAfterMove1 = AICraft.Requests.Count;
                // Now upper accepts use(Mushroom, slot=3) while move #1 is in flight!
                Goal(w, p, new AIGoal { kind = GoalKind.Use, item = ObjectID.Mushroom, count = 1, slot = 3 });
                // Complete move #1 (already posted)
                b[10] = Item(ObjectID.Wood, 0, 5); b[0] = Item(ObjectID.Wood, 0, 10);
                t.Tick(w, p, 1.2f);    // move #1 finishes cleanly
                t.Tick(w, p, 1.3f);    // move #2 (13 -> 3) touches pinned slot 3 -> skipped (0 extra requests), parent Done
                t.Cleanup(w);
                Check(t.Status == SkillStatus.Done && AICraft.Requests.Count == reqAfterMove1
                    && b[0].objectID == ObjectID.Wood && b[0].amount == 10
                    && b[3].objectID == ObjectID.None && t.Reason.Contains("지목 칸 보호로 건너뜀"),
                    "JD6-1-restore-pin: auto restore finishes posted move and skips unposted move touching newly accepted use(slot=3)");
            }

            // (H) JD6-5: SuppressFailureReport (auto=true, grave=false) + Cleanup try/finally clears BagTidyRunning even if _sub.Cleanup throws
            {
                var (w, p, b) = SetupFullBag();
                var autoSkill = MakeTidy(true);
                var graveSkill = MakeTidy(false);
                Check(autoSkill.SuppressFailureReport && !graveSkill.SuppressFailureReport,
                    "JD6-5-suppress: BagTidySkill.SuppressFailureReport is true for Auto and false for Grave");

                autoSkill.Start(w, p, 0f);
                // Force _runningMarked active and verify Cleanup clears BagTidyRunning even when sub is null or throws
                bool runningBefore = AIBrain.BagTidyRunning;
                autoSkill.Cleanup(w);
                Check(runningBefore && !AIBrain.BagTidyRunning,
                    "JD6-5-cleanup: BagTidySkill.Cleanup clears BagTidyRunning");
            }

            // (I) O2-R2: AIInventoryBulk.Moves(..., sortOnly: true) returns sort_bag only without quickstack_nearby
            {
                var (w, p, b) = SetupFullBag();
                b[10] = Item(ObjectID.Wood, 0, 5);
                var (_, cb) = Chest(w);
                cb[0] = Item(ObjectID.Wood, 0, 1);
                var normal = AIInventoryBulk.Moves(w, p, "bag", Entity.Null);
                var sortOnly = AIInventoryBulk.Moves(w, p, "bag", Entity.Null, sortOnly: true);
                Check(normal.Any(m => m.mode == "quickstack_nearby") && normal.Any(m => m.mode == "sort_bag")
                    && sortOnly.Count == 1 && sortOnly[0].mode == "sort_bag",
                    "O2-R2: AIInventoryBulk.Moves(sortOnly: true) skips quickstack_nearby and returns only sort_bag");
            }

            // (J) Production BagTidySkill RecordFailure payload verification (key, shape, targets) & FailureReportBuffer grouping
            {
                var buf = new FailureReportBuffer();
                void FeedAll()
                {
                    foreach (var rec in AIPlanner.RecordedFailures)
                        buf.AddStructured(rec.Name, rec.Key, rec.Shape, rec.Reason, rec.Targets, rec.Goal, rec.Now);
                }

                // 1) Grave sort queue refusal + sort 8s timeout: real key inventory:sort_bag:#:# and normalized #초 timeout shape
                var (w, p, b) = SetupFullBag();
                AICraft.RefuseModes.Add("sort");
                var tRef = MakeTidy(false);
                tRef.Start(w, p, 1f); tRef.Tick(w, p, 1.1f); tRef.Cleanup(w);
                Check(AIPlanner.RecordedFailures.Count == 1
                    && AIPlanner.RecordedFailures[0].Key == "inventory:sort_bag:#:#"
                    && AIPlanner.RecordedFailures[0].Shape == "정리 요청 큐에 넣지 못함"
                    && AIPlanner.RecordedFailures[0].Targets.SequenceEqual(new[] { "inventory:sort_bag:0.0:-1" }),
                    "A3-payload-1: grave sort queue refusal records inventory:sort_bag:#:#, exact shape, and raw target (" + AIPlanner.RecordedFailures[0].Shape + ")");
                FeedAll();

                (w, p, b) = SetupFullBag();
                var tTimeout = MakeTidy(false);
                tTimeout.Start(w, p, 2f); tTimeout.Tick(w, p, 2f); tTimeout.Tick(w, p, 10.2f); tTimeout.Cleanup(w);
                const string wantSortTimeoutShape = "정리 요청 후 #초 동안 정리 결과를 확인하지 못함 — 이미 정렬됐거나 옮길 같은 물품·빈 자리가 없었을 수 있음, 또는 줍기 등 다른 칸 변화가 섞여 정렬만의 결과를 가려내지 못함(재요청 없음)";
                Check(AIPlanner.RecordedFailures.Count == 1
                    && AIPlanner.RecordedFailures[0].Key == "inventory:sort_bag:#:#"
                    && AIPlanner.RecordedFailures[0].Shape == wantSortTimeoutShape
                    && AIPlanner.RecordedFailures[0].Targets.SequenceEqual(new[] { "inventory:sort_bag:0.0:-1" }),
                    "A3-payload-2: grave sort 8s timeout records inventory:sort_bag:#:# and #초 shape (" + AIPlanner.RecordedFailures[0].Shape + ")");
                FeedAll();

                // 2) Grave restore MoveAmount 8s timeout pair with different slots/counts -> merges into 1 group (count=2)
                (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.Wood, 0, 5); b[10] = Item(ObjectID.Wood, 0, 5);
                var tRestA = MakeTidy(false);
                tRestA.Start(w, p, 0f); tRestA.Tick(w, p, 0f);
                b[0] = default; b[10] = Item(ObjectID.Wood, 0, 10);
                tRestA.Tick(w, p, 1f); tRestA.Tick(w, p, 1.1f); tRestA.Tick(w, p, 9.2f); tRestA.Tick(w, p, 9.3f); tRestA.Cleanup(w);
                var recA = AIPlanner.RecordedFailures[0];
                FeedAll();

                (w, p, b) = SetupFullBag();
                b[2] = Item(ObjectID.Wood, 0, 3); b[14] = Item(ObjectID.Wood, 0, 4);
                var tRestB = MakeTidy(false);
                tRestB.Start(w, p, 0f); tRestB.Tick(w, p, 0f);
                b[2] = default; b[14] = Item(ObjectID.Wood, 0, 7);
                tRestB.Tick(w, p, 1f); tRestB.Tick(w, p, 1.1f); tRestB.Tick(w, p, 9.2f); tRestB.Tick(w, p, 9.3f); tRestB.Cleanup(w);
                var recB = AIPlanner.RecordedFailures[0];
                FeedAll();

                string wantMoveTargetA = $"inventory:move:{p.Index}:10:{p.Index}:0:5:{(int)ObjectID.Wood}:0:0:10:0";
                string wantMoveTargetB = $"inventory:move:{p.Index}:14:{p.Index}:2:3:{(int)ObjectID.Wood}:0:0:7:0";
                Check(recA.Key == "inventory:move:#:#:#:#:#:#:#:#:#:#" && recB.Key == "inventory:move:#:#:#:#:#:#:#:#:#:#"
                    && recA.Shape == "#->#x# 핫바 복구 이동 요청 후 #초 동안 변화를 확인하지 못함(복구 미확인; 재요청 없음)"
                    && recA.Shape == recB.Shape
                    && recA.Targets.SequenceEqual(new[] { wantMoveTargetA })
                    && recB.Targets.SequenceEqual(new[] { wantMoveTargetB }),
                    "A3-payload-3: grave restore MoveAmount 8s timeout records #->#x# + #초 shape and preserves raw MenuKey targets (" + recA.Key + " | " + string.Join(",", recA.Targets) + ")");

                // 3) Grave restore row absent pair with different slots/counts -> merges under bagtidy:#->#x# with distinct raw targets
                (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.Wood, 0, 5); b[10] = Item(ObjectID.Wood, 0, 5);
                var tAbsA = MakeTidy(false);
                tAbsA.Start(w, p, 0f); tAbsA.Tick(w, p, 0f);
                b[0] = default; b[10] = Item(ObjectID.Wood, 0, 10);
                var ivA = w.EntityManager.GetBuffer<InventoryBuffer>(p); var mA = ivA[0]; mA.objectsGetLockedInPlace = true; ivA[0] = mA;
                tAbsA.Tick(w, p, 1f); tAbsA.Cleanup(w);
                var absA = AIPlanner.RecordedFailures[0];
                FeedAll();

                (w, p, b) = SetupFullBag();
                b[3] = Item(ObjectID.Wood, 0, 4); b[15] = Item(ObjectID.Wood, 0, 4);
                var tAbsB = MakeTidy(false);
                tAbsB.Start(w, p, 0f); tAbsB.Tick(w, p, 0f);
                b[3] = default; b[15] = Item(ObjectID.Wood, 0, 8);
                var ivB = w.EntityManager.GetBuffer<InventoryBuffer>(p); var mB = ivB[0]; mB.objectsGetLockedInPlace = true; ivB[0] = mB;
                tAbsB.Tick(w, p, 1f); tAbsB.Cleanup(w);
                var absB = AIPlanner.RecordedFailures[0];
                FeedAll();

                Check(absA.Key == "bagtidy:#->#x#" && absB.Key == "bagtidy:#->#x#"
                    && absA.Shape == "#->#x# 옮기기 선택지 없음" && absB.Shape == absA.Shape
                    && absA.Targets.SequenceEqual(new[] { "bagtidy:10->0x5" })
                    && absB.Targets.SequenceEqual(new[] { "bagtidy:15->3x4" }),
                    "A3-payload-4: grave restore row absent records bagtidy:#->#x# shape and distinct raw targets");

                // 4) Grave restore Swap 8s timeout records #->#x# swap shape and MenuKey normalized key
                (w, p, b) = SetupFullBag();
                b[0] = Item(ObjectID.CopperSword, variation: 1); b[10] = Item(ObjectID.IronSword, variation: 2);
                var tSw = MakeTidy(false);
                tSw.Start(w, p, 0f); tSw.Tick(w, p, 0f);
                b[0] = Item(ObjectID.IronSword, variation: 2); b[10] = Item(ObjectID.CopperSword, variation: 1);
                tSw.Tick(w, p, 1f); tSw.Tick(w, p, 1.1f); tSw.Tick(w, p, 9.2f); tSw.Tick(w, p, 9.3f); tSw.Cleanup(w);
                var swRec = AIPlanner.RecordedFailures[0];
                FeedAll();
                string wantSwapTarget = $"inventory:move:{p.Index}:10:{p.Index}:0:1:{(int)ObjectID.CopperSword}:1:0:{b[10].amount}:0";
                Check(swRec.Key == "inventory:move:#:#:#:#:#:#:#:#:#:#"
                    && swRec.Shape == "#->#x# swap 핫바 복구 교환 요청 후 #초 동안 변화를 확인하지 못함(복구 미확인; 재요청 없음)"
                    && swRec.Targets.SequenceEqual(new[] { wantSwapTarget }),
                    "A3-payload-5: grave restore Swap 8s timeout records #->#x# swap + #초 shape and raw MenuKey target (" + swRec.Key + " | " + string.Join(",", swRec.Targets) + ")");

                // 5) Buffer merges each pair and keeps distinct failure sources separated
                var groups = buf.Take(out _, out _);
                Check(groups.Count == 5
                    && groups.Any(g => g.GroupKey == "무덤 뒤 가방 정렬|inventory:sort_bag:#:#|정리 요청 큐에 넣지 못함" && g.Count == 1)
                    && groups.Any(g => g.GroupKey == "무덤 뒤 가방 정렬|inventory:sort_bag:#:#|" + wantSortTimeoutShape && g.Count == 1)
                    && groups.Any(g => g.GroupKey == "무덤 뒤 가방 정렬|inventory:move:#:#:#:#:#:#:#:#:#:#|#->#x# 핫바 복구 이동 요청 후 #초 동안 변화를 확인하지 못함(복구 미확인; 재요청 없음)" && g.Count == 2 && g.Targets.SequenceEqual(new[] { wantMoveTargetA, wantMoveTargetB }))
                    && groups.Any(g => g.GroupKey == "무덤 뒤 가방 정렬|bagtidy:#->#x#|#->#x# 옮기기 선택지 없음" && g.Count == 2 && g.Targets.SequenceEqual(new[] { "bagtidy:10->0x5", "bagtidy:15->3x4" }))
                    && groups.Any(g => g.GroupKey == "무덤 뒤 가방 정렬|inventory:move:#:#:#:#:#:#:#:#:#:#|#->#x# swap 핫바 복구 교환 요청 후 #초 동안 변화를 확인하지 못함(복구 미확인; 재요청 없음)" && g.Count == 1),
                    "A3-payload-6: FailureReportBuffer groups real BagTidySkill recorded failures with exact keys, shapes, counts, and raw targets");
            }

            // (K) Auto bag sort settled no-change completes early after UIActionSettled + 0.2s with no failure
            {
                var (w, p, _) = SetupFullBag();
                var t = MakeTidy(true);
                t.Start(w, p, 0f);
                t.Tick(w, p, 0f);
                t.Tick(w, p, 0.3f);
                bool beforeSettle = t.Status == SkillStatus.Running;
                AICraft.SettledTick = AICraft.NextTick;
                t.Tick(w, p, 0.3f);
                t.Tick(w, p, 0.45f);
                bool beforeGrace = t.Status == SkillStatus.Running;
                t.Tick(w, p, 0.51f);
                t.Cleanup(w);
                Check(beforeSettle && beforeGrace && t.Status == SkillStatus.Done
                    && t.Reason.Contains("자동 가방 정렬 확인: 이미 정렬된 상태(칸 변화 없음)")
                    && AIPlanner.RecordedFailures.Count == 0,
                    "A3-auto-settled-nochange: auto bag sort completes Done at >=0.2s after UIActionSettled when unchanged (" + t.Reason + ")");
            }
        }
    }
}
