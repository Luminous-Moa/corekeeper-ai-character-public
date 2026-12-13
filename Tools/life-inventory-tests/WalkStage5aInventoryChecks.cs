using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

static partial class Program
{
    // Delta-1 C8 (ErrandStale auxDataIndex), C14(b) (real InventorySkill.ErrandTick 4-observed vs 1-unseen cardinal neighbor -> UF-4),
    // and C15 (FastWalk NoWay & arrival reach failure ERRAND-WALK-FAILED single log matching stored unseen & chest key).
    static void WalkStage5aInventoryChecks()
    {
        // 1) Delta-1 C8: Real AIInventory.Stale -> ErrandStale on named-variation take against visible chest checks real auxDataIndex!
        {
            var (w, p, b) = Setup();
            for (int i = 0; i < 40; i++) b[i] = Item(ObjectID.IronSword, 0, 1);
            b[0] = Item(ObjectID.Wood, variation: 7, state: 5, aux: 42);
            var (chest, box) = Chest(w);
            var gTake = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:1,0" };
            Goal(w, p, gTake);

            var move = new AIInventoryMove
            {
                mode = "errand_take",
                errandChest = ObjectID.Chest,
                errandTile = new int2(1, 0),
                errandItem = ObjectID.Wood,
                errandVariation = 7,
                errandSlot = 0,
                count = 2,
                goal = gTake,
            };

            box[0] = Item(ObjectID.Wood, variation: 7, state: 3, aux: 42);
            string staleSameAux = AIInventory.Stale(w, p, move);

            box[0] = Item(ObjectID.Wood, variation: 7, state: 3, aux: 99);
            string staleDiffAux = AIInventory.Stale(w, p, move);

            Check(staleSameAux == null && staleDiffAux != null,
                $"W5a-C8 inv: real ErrandStale allows matching auxDataIndex (stale='{staleSameAux}') and rejects mismatched auxDataIndex (stale='{staleDiffAux}')");
        }

        // 2) Delta-1 C14(b): Real InventorySkill.ErrandTick no-stand path:
        //    (a) all 4 cardinal neighbors observed -> unseen=false, ERRAND-WALK-FAILED unseen=0, UF-4 does NOT release FailRest;
        //    (b) 1 cardinal neighbor unseen (neither AITravel.Known nor AIVision.CanSee) -> unseen=true, ERRAND-WALK-FAILED unseen=1, UF-4 releases FailRest!
        {
            var tileA = new int2(20, 4);
            const string keyA = "inventory:errand_store:20,4:1:0:0:5";
            bool RunNoStandCase(bool hideOneNeighbor, out bool unseenRecorded, out int logCount, out bool releasedFailRest)
            {
                var (w, p, b) = Setup();
                b[0] = Item(ObjectID.Wood, 0, 5);
                AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = tileA, openedUnix = 100, slots = 8, free = 4 });
                var gStore = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "" };
                Goal(w, p, gStore);

                var cs = new CraftScriptState(1);
                cs.Decide(new[] { new CraftRow { Kind = "inventory", Key = keyA, ExKey = keyA, Role = CraftRole.Chest } },
                    new CraftFacts { Now = 10f, Step = GoalKind.Store, StepKey = "uf4", Hp = 100, MaxHp = 100 }, CraftScriptParams.Default);
                cs.NoteEnd(keyA, 1, "길 막힘", false, 12f, CraftScriptParams.Default);

                AIPlayerSpikeMod.Lines.Clear();
                AIBase.ErrandEndCount = 0;
                AIBase.LastErrandEnd = default;
                AIBase.TestOutOfView = true;
                AICraft.TestNoStands = true;
                AITravel.UnknownTiles.Clear();
                AIVision.HiddenTiles.Clear();
                if (hideOneNeighbor)
                {
                    var east = new int2(tileA.x + 1, tileA.y);
                    AITravel.UnknownTiles.Add(east);
                    AIVision.HiddenTiles.Add(east);
                }
                try
                {
                    var m = new AIInventoryMove
                    {
                        mode = "errand_store",
                        errandChest = ObjectID.Chest,
                        errandTile = tileA,
                        from = 0,
                        beforeFrom = b[0],
                        count = 5,
                        key = keyA,
                        goal = gStore,
                    };
                    var sk = new InventorySkill(m);
                    sk.Key = keyA;
                    bool started = sk.Start(w, p, 10f);
                    sk.Tick(w, p, 10.1f);
                    unseenRecorded = AIBase.LastErrandEnd.unseen;
                    string wantTag = $"ERRAND-WALK-FAILED where=chest:{tileA.x},{tileA.y} unseen={(unseenRecorded ? 1 : 0)}";
                    logCount = AIPlayerSpikeMod.Lines.Count(l => l.Contains(wantTag));

                    // UF-4 release gate: only unseen WalkBlocked failure releases FailRest on CraftScriptState.
                    bool eligibleUf4 = AIBase.LastErrandEnd.failed
                        && AIBase.LastErrandEnd.kind == ErrandFailKind.WalkBlocked
                        && AIBase.LastErrandEnd.unseen;
                    releasedFailRest = eligibleUf4 && cs.ReleaseFailRest(AIBase.LastErrandEnd.errandKey) && !cs.Excluded(keyA, 13f);
                    return started && sk.Status == SkillStatus.Failed && AIBase.ErrandEndCount == 1;
                }
                finally
                {
                    AIBase.TestOutOfView = false;
                    AICraft.TestNoStands = false;
                    AITravel.UnknownTiles.Clear();
                    AIVision.HiddenTiles.Clear();
                }
            }

            bool okAllObs = RunNoStandCase(false, out bool uObs, out int logObs, out bool relObs);
            bool okOneUnseen = RunNoStandCase(true, out bool uOne, out int logOne, out bool relOne);
            Check(okAllObs && !uObs && logObs == 1 && !relObs
                && okOneUnseen && uOne && logOne == 1 && relOne,
                $"W5a-C14b inv: real InventorySkill.ErrandTick 4-observed (unseen={uObs} rel={relObs} logs={logObs}) vs 1-unseen (unseen={uOne} rel={relOne} logs={logOne})");
        }

        // 3) Delta-1 C15: Visible chest FastWalk NoWay failure (unseen=1 and unseen=0) AND arrival out-of-reach (d > ChestReach)
        //    all emit ERRAND-WALK-FAILED exactly once with matching unseen and chest key!
        {
            var chestTile = new int2(4, 0); // dist=4.0 > ChestReach=2.0
            bool RunFastWalkCase(WalkStatus fastState, NoWayFacts noWay, bool expectUnseen)
            {
                var (w, p, b) = Setup();
                b[0] = Item(ObjectID.Wood, 0, 5);
                var chestEnt = new Entity { Index = 55 };
                var cbuf = new DynamicBuffer<ContainedObjectsBuffer>();
                for (int i = 0; i < 8; i++) cbuf.Add(default);
                w.EntityManager.PutBuffer(chestEnt, cbuf);
                w.EntityManager.PutBuffer(chestEnt, new DynamicBuffer<InventoryBuffer> { new InventoryBuffer { size = 8, sizeX = 8, sizeY = 1, maxSize = 8, extraInventorySizeSlot = -1 } });
                w.EntityManager.Put(chestEnt, new LocalTransform { Position = new float3(chestTile.x, 0f, chestTile.y) });
                w.EntityManager.Put(chestEnt, new ObjectDataCD { objectID = ObjectID.Chest });
                w.EntityManager.Put(chestEnt, new InventoryAutoTransferEnabledCD());
                AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = chestTile, openedUnix = 100, slots = 8, free = 8 });
                var gStore = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = $"chest:{chestTile.x},{chestTile.y}" };
                Goal(w, p, gStore);

                AIPlayerSpikeMod.Lines.Clear();
                AIBase.ErrandEndCount = 0;
                AIBase.LastErrandEnd = default;
                TunnelSkill.TestFastState = fastState;
                TunnelSkill.TestFastNoWay = noWay;
                TunnelSkill.TestFastFailReason = "길 없음";
                TunnelSkill.TestFastFailCode = SkillEnd.NoPath;
                try
                {
                    var m = new AIInventoryMove
                    {
                        mode = "errand_store",
                        errandChest = ObjectID.Chest,
                        errandTile = chestTile,
                        from = 0,
                        beforeFrom = b[0],
                        count = 5,
                        key = $"inventory:errand_store:{chestTile.x},{chestTile.y}:1:0:0:5",
                        goal = gStore,
                    };
                    var sk = new InventorySkill(m);
                    sk.Key = m.key;
                    bool started = sk.Start(w, p, 20f);
                    sk.Tick(w, p, 20.1f);
                    string wantPrefix = $"ERRAND-WALK-FAILED where=chest:{chestTile.x},{chestTile.y} unseen={(expectUnseen ? 1 : 0)}";
                    int exactLogs = AIPlayerSpikeMod.Lines.Count(l => l.Contains(wantPrefix));
                    int anyErrandWalkLogs = AIPlayerSpikeMod.Lines.Count(l => l.Contains("ERRAND-WALK-FAILED"));
                    return started && sk.Status == SkillStatus.Failed
                        && AIBase.ErrandEndCount == 1
                        && AIBase.LastErrandEnd.kind == ErrandFailKind.WalkBlocked
                        && AIBase.LastErrandEnd.unseen == expectUnseen
                        && exactLogs == 1 && anyErrandWalkLogs == 1;
                }
                finally
                {
                    TunnelSkill.TestFastState = WalkStatus.Arrived;
                    TunnelSkill.TestFastNoWay = null;
                }
            }

            var nwUnseen = new NoWayFacts();
            nwUnseen.Blocks.Add((NoWayBlock.Unseen, "미관측", "", new List<(int, int)> { (3, 0) }));
            var nwWall = new NoWayFacts();
            nwWall.Blocks.Add((NoWayBlock.Wall, "벽", "", new List<(int, int)> { (3, 0) }));

            bool fastUnseen1 = RunFastWalkCase(WalkStatus.Failed, nwUnseen, expectUnseen: true);
            bool fastUnseen0 = RunFastWalkCase(WalkStatus.Failed, nwWall, expectUnseen: false);
            bool reachShort = RunFastWalkCase(WalkStatus.Arrived, null, expectUnseen: false);
            Check(fastUnseen1 && fastUnseen0 && reachShort,
                $"W5a-C15 inv: FastWalk NoWay (unseen1={fastUnseen1}, unseen0={fastUnseen0}) & reach-short ({reachShort}) log ERRAND-WALK-FAILED once with matching unseen & chest key");
        }

        // P-108: all seven pending paths carry a single observable fact.
        {
            string[] banned = { "재판단", "다시 판단", "다음 행동" };
            bool CleanUpper(string s) => !string.IsNullOrEmpty(s) && !banned.Any(b => s.Contains(b));
            bool CheckObs(InventorySkill sk, string keyPrefix, string expected)
            {
                var found = sk.Observations.FindAll(o => o.Key == keyPrefix || (keyPrefix.EndsWith(":") && o.Key.StartsWith(keyPrefix)));
                if (found.Count == 0) return false;
                var o = found[0];
                return CleanUpper(o.Reason) && !o.LowerOnly && (expected != null ? o.Reason == expected
                    : o.Reason.StartsWith("내려놓기 요청 1회 전송") && o.Reason.EndsWith("재전송 없음"));
            }

            // (1) inventory-hand-pending: Hold swap completes but EquippedObjectCD does not match after >3s
            {
                var (w, p, b) = Setup();
                b[12] = Item(ObjectID.CopperSword);
                b[5] = Item(ObjectID.Wood, 0, 20);
                Goal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.CopperSword, slot = 12, where = "hotbar:5", count = 1 });
                var m = AIInventory.Candidates(w, p, Observe(w, p), "")[0].inventory;
                var sk = Start(w, p, m);
                Swap(w, m);
                sk.Tick(w, p, 4f);
                Check(CheckObs(sk, "inventory-hand-pending",
                    "핫바 이동 후 실제 손 장비를 아직 확인하지 못함"),
                    "P-108 inv-1: inventory-hand-pending records the pending fact");
            }

            // (2) inventory-swap-pending: Swap does not complete after >3s
            {
                var (w, p, b) = Setup();
                b[12] = Item(ObjectID.CopperHelm, 1);
                Goal(w, p, new AIGoal { kind = GoalKind.Equip, item = ObjectID.CopperHelm, slot = 12, where = "head", count = 1 });
                var m = AIInventory.Candidates(w, p, Observe(w, p), "")[0].inventory;
                var sk = Start(w, p, m);
                sk.Tick(w, p, 4f);
                Check(CheckObs(sk, "inventory-swap-pending",
                    "교환 요청 후 양 슬롯 변화를 아직 확인하지 못함"),
                    "P-108 inv-2: inventory-swap-pending records the pending fact");
            }

            // (3) inventory-use-pending: Use input held >4s with unchanged item count
            {
                var (w, p, b) = Setup();
                b[3] = Item(ObjectID.Mushroom, 0, 5);
                var m = AIInventory.MenuMoves(w, p, p, 3, "use", default, default, "", 1).First(x => x.to == 3);
                var sk = Start(w, p, m);
                sk.Tick(w, p, 5f);
                Check(CheckObs(sk, "inventory-use-pending",
                    "사용 입력 후 수량 감소를 아직 확인하지 못함"),
                    "P-108 inv-3: inventory-use-pending records the pending fact");
            }

            // (4) inventory-bulk-pending: Sort request >3s with unchanged slots
            {
                var (w, p, b) = Setup();
                b[12] = Item(ObjectID.Wood, 0, 20);
                b[13] = Item(ObjectID.CopperSword);
                var m = AIInventoryBulk.Moves(w, p, "bag", default).First(x => x.mode == "sort_bag");
                var sk = Start(w, p, m);
                sk.Tick(w, p, 4f);
                Check(CheckObs(sk, "inventory-bulk-pending",
                    "정리 요청 후 칸 변화를 아직 확인하지 못함"),
                    "P-108 inv-4: inventory-bulk-pending records the pending fact");
            }

            // (5) inventory-transfer-pending: Store transfer >3s with unchanged slots
            {
                var (w, p, b) = Setup();
                b[0] = Item(ObjectID.Wood, 0, 30);
                var (chest, _) = Chest(w);
                AIInventory.Opened(chest);
                Goal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, keep = 10 });
                var m = AIInventory.Candidates(w, p, Observe(w, p), "").Find(x => x.inventory?.mode == "store").inventory;
                var sk = Start(w, p, m);
                sk.Tick(w, p, 4f);
                Check(CheckObs(sk, "inventory-transfer-pending",
                    "이동 요청 후 출발 감소와 목적 증가를 같은 수량으로 아직 확인하지 못함"),
                    "P-108 inv-5: inventory-transfer-pending records the pending fact");
            }

            // (6) inventory-recipient-approach: Give approach >30s without reaching recipient
            {
                var (w, p, b) = Setup();
                b[0] = Item(ObjectID.Wood, 0, 10);
                var receiver = new Entity { Index = 3 };
                var rb = new DynamicBuffer<ContainedObjectsBuffer>();
                rb.Add(default);
                w.EntityManager.PutBuffer(receiver, rb);
                w.EntityManager.Put(receiver, new LocalTransform { Position = new float3(8f, 0f, 0f) });
                AITeammates.Seen.Add(new() { entity = receiver, name = "Friend", pos = new float3(8f, 0f, 0f) });
                Goal(w, p, new AIGoal { kind = GoalKind.Give, item = ObjectID.Wood, count = 3, where = "Friend" });
                var m = AIInventory.Candidates(w, p, Observe(w, p), "")[0].inventory;
                var sk = Start(w, p, m);
                sk.Tick(w, p, 31f);
                Check(CheckObs(sk, "inventory-recipient-approach",
                    "수령자 접근 30초 경과, 아직 내려놓지 않음"),
                    "P-108 inv-6: inventory-recipient-approach records the pending fact");
            }

            // (7) inventory-drop-pending: Give drop queued >6s with unconfirmed receipt
            {
                var (w, p, b) = Setup();
                b[0] = Item(ObjectID.Wood, 0, 10);
                var receiver = new Entity { Index = 3 };
                var rb = new DynamicBuffer<ContainedObjectsBuffer>();
                rb.Add(default);
                w.EntityManager.PutBuffer(receiver, rb);
                w.EntityManager.Put(receiver, new LocalTransform { Position = new float3(0.5f, 0f, 0f) });
                AITeammates.Seen.Add(new() { entity = receiver, name = "Friend", pos = new float3(0.5f, 0f, 0f) });
                Goal(w, p, new AIGoal { kind = GoalKind.Give, item = ObjectID.Wood, count = 3, where = "Friend" });
                var m = AIInventory.Candidates(w, p, Observe(w, p), "")[0].inventory;
                var sk = Start(w, p, m);
                sk.Tick(w, p, 7f);
                Check(CheckObs(sk, "inventory-drop-pending:", null),
                    "P-108 inv-7: inventory-drop-pending records the delivery observation");
            }
        }
    }
}
