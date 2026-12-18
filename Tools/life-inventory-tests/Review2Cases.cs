// 검수 2 (2026-11-10, work/2026-11/2026-11-10-가방상자-결함수정/review-2.md): N-B1 the errand reaches a chest just outside
// the hand's reach (2.0 tiles) — the known-way walk ends at a stand tile (1.2 tiles) and its Start is false (Status Done)
// when that stand is already reached; N-F1 the wear / hold errand's progress words.
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
static partial class Program
{
    static AICandidate ErrandTakeLeaf(World w, Entity p, int2 tile)
    {
        var (chest, box) = Chest(w); w.EntityManager.Put(chest, new LocalTransform { Position = new float3(tile.x, 0, tile.y) });
        AIBase.Memories.Clear(); AIBase.Memories.Add(new() { id = ObjectID.Chest, tile = tile, slots = 8, free = 7, openedUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(), items = new() { [ObjectID.Wood] = 5 } });
        box[0] = Item(ObjectID.Wood, 0, 5);
        string where = $"chest:{tile.x},{tile.y}";
        Goal(w, p, new() { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = where });
        var sel = new LifeSelection { Branch = "inventory", Mode = "take", Where = where, RequestedCount = 2, MatchesGoal = true, Goal = AIGoals.Goal };
        return AIInventory.LifeErrands(w, p, Observe(w, p), "", sel, ChestMemory(where), out _).Find(c => c.inventory.mode == "errand_take");
    }
    static void ErrandStubsReset()
    {
        TunnelSkill.TestStartAtStand = false;
        TunnelSkill.TestFastState = WalkStatus.Arrived;
        TunnelSkill.TestFastHoldsDoor = false;
        TunnelSkill.TestFastFailReason = "blocked";
        TunnelSkill.TestFastFailCode = SkillEnd.NoPath;
        AIApproach.TestWalls = 0;
        AIWalkStep.TestState = WalkStatus.Arrived;
        AIBase.TestOutOfView = false;
        AITravel.BlockedTiles.Clear();
    }
    static void Review2Cases()
    {
        // N-B1 ①: chest at (2,0), AI at (0,-1) — √5 ≈ 2.24 tiles, out of reach; open visible way uses TunnelSkill.FastWalk (0 planned tunnels, 0 _walk starts) and emits walk input on the same tick.
        ErrandStubsReset();
        var (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        var leaf = ErrandTakeLeaf(w, p, new int2(2, 0));
        int plans = TunnelSkill.PlanStarted, fasts = TunnelSkill.FastStarted, navs = AIWalkStep.Started;
        TunnelSkill.TestFastState = WalkStatus.Moving;
        var skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); var in0 = skill.Tick(w, p, 0);
        Check(skill.Status == SkillStatus.Running
            && TunnelSkill.PlanStarted == plans
            && TunnelSkill.FastStarted == fasts + 1
            && !TunnelSkill.LastAllowBlockedTarget
            && !TunnelSkill.LastWithNavTail
            && AIWalkStep.Started == navs
            && math.lengthsq(in0.move) > 0f
            && skill.ResultStage.Contains("보이는 상자까지 2.2칸"),
            "N-B1 ①: open visible chest starts FastWalk to open stand (0 planned, 0 _walk) and returns first move input on the same tick (" + skill.Status + " " + skill.Reason + ")");
        w.EntityManager.Put(p, new LocalTransform { Position = new float3(1, 0, -1) }); int asked = AICraft.Requests.Count; skill.Tick(w, p, 1);
        Check(skill.Status == SkillStatus.Running && AIInventory.ChestIsOpen && AICraft.Requests.Count == asked + 1,
            "N-B1 ①: in reach the errand opens the chest on the same tick and moves (one request)");
        skill.Cleanup(w);

        // Same blocked chest tile: default FastWalk rejects (Start==false, End=None, Walk=null), while InventorySkill.ErrandTick starts and emits first move input on the same tick.
        ErrandStubsReset();
        var blockedTile = new int2(2, 0);
        AITravel.BlockedTiles.Add(blockedTile);
        (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        leaf = ErrandTakeLeaf(w, p, blockedTile);
        var defaultFast = TunnelSkill.FastWalk(blockedTile, "좌표");
        bool defaultStarted = defaultFast.Start(w, p, 0);
        fasts = TunnelSkill.FastStarted;
        TunnelSkill.TestFastState = WalkStatus.Moving;
        var blockedSkill = new InventorySkill(leaf.inventory); blockedSkill.Start(w, p, 0); var inBlocked = blockedSkill.Tick(w, p, 0);
        Check(!defaultStarted && defaultFast.Status == SkillStatus.Failed && defaultFast.End == SkillEnd.None && defaultFast.Walk == null
            && blockedSkill.Status == SkillStatus.Running && TunnelSkill.FastStarted == fasts + 1
            && !TunnelSkill.LastAllowBlockedTarget && math.all(TunnelSkill.LastTarget == new int2(1, 0)) && math.lengthsq(inBlocked.move) > 0f,
            "W3B-4/N6: blocked chest tile rejects default FastWalk (End=None, Walk=null), while InventorySkill.ErrandTick walks to open neighbor stand with same-tick move input");
        blockedSkill.Cleanup(w);
        AITravel.BlockedTiles.Clear();

        // N-B1 ①': way has a wall, planned TunnelSkill.Start returns false with Status=Done (stand already reached) -> transitions to FastWalk on the same tick.
        ErrandStubsReset(); AIApproach.TestWalls = 1; TunnelSkill.TestStartAtStand = true; TunnelSkill.TestFastState = WalkStatus.Moving;
        (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        leaf = ErrandTakeLeaf(w, p, new int2(2, 0));
        plans = TunnelSkill.PlanStarted; fasts = TunnelSkill.FastStarted; navs = AIWalkStep.Started;
        skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); var in1 = skill.Tick(w, p, 0);
        Check(skill.Status == SkillStatus.Running
            && TunnelSkill.PlanStarted == plans + 1
            && TunnelSkill.FastStarted == fasts + 1
            && AIWalkStep.Started == navs
            && math.lengthsq(in1.move) > 0f
            && !(skill.Reason ?? "").Contains("가지 못함"),
            "N-B1 ①': planned Start false with Status Done transitions to FastWalk on the same tick (" + skill.Status + " " + skill.Reason + ")");
        w.EntityManager.Put(p, new LocalTransform { Position = new float3(1, 0, -1) }); skill.Tick(w, p, 1);
        Check(skill.Status == SkillStatus.Running && AIInventory.ChestIsOpen, "N-B1 ①': after that short walk the chest is opened");
        skill.Cleanup(w);

        // N-B1 ②: planned tunnel (walls on way) finishes out of reach (2.8 tiles) -> transitions to FastWalk on the same tick with first move input.
        ErrandStubsReset(); AIApproach.TestWalls = 1; TunnelSkill.TestFastState = WalkStatus.Moving;
        (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        leaf = ErrandTakeLeaf(w, p, new int2(2, 1));
        plans = TunnelSkill.PlanStarted; fasts = TunnelSkill.FastStarted; navs = AIWalkStep.Started;
        skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); var in2 = skill.Tick(w, p, 0);
        Check(skill.Status == SkillStatus.Running
            && TunnelSkill.PlanStarted == plans + 1
            && TunnelSkill.FastStarted == fasts + 1
            && AIWalkStep.Started == navs
            && math.lengthsq(in2.move) > 0f,
            "N-B1 ②: after planned walk ends out of reach, FastWalk starts and emits first input on the same tick (" + skill.Status + " " + skill.Reason + ")");
        skill.Cleanup(w);

        // FastWalk stops (Arrived) while still out of reach: reports exact distance failure, chest stays closed.
        TunnelSkill.TestFastState = WalkStatus.Arrived;
        (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        leaf = ErrandTakeLeaf(w, p, new int2(2, 1)); skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0);
        Check(skill.Status == SkillStatus.Failed && skill.Reason.Contains("손 닿는 거리(2칸) 안에 들지 못함(지금 2.8칸)") && !AIInventory.ChestIsOpen,
            "N-B1 ②: FastWalk arriving out of reach reports reach failure (" + skill.Reason + ")");

        // FastWalk fails on open visible chest: preserves two-part prefix, no nav tail, WalkBlocked/FailCode on the same tick.
        ErrandStubsReset(); TunnelSkill.TestFastState = WalkStatus.Failed; TunnelSkill.TestFastFailReason = "길 막힘"; TunnelSkill.TestFastFailCode = SkillEnd.NoPath;
        (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        leaf = ErrandTakeLeaf(w, p, new int2(2, 0));
        plans = TunnelSkill.PlanStarted; fasts = TunnelSkill.FastStarted;
        skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0);
        Check(skill.Status == SkillStatus.Failed
            && TunnelSkill.PlanStarted == plans
            && TunnelSkill.FastStarted == fasts + 1
            && skill.Reason == "기억한 상자 chest:2,0로 가지 못함: 보이는 상자까지 걷지 못함: 길 막힘"
            && !skill.Reason.Contains(" (길찾기 ")
            && skill.End == SkillEnd.NoPath
            && skill.Walk != null && skill.Walk.NavFail == NavFail.NoWay,
            "B1: FastWalk failure finishes immediately with two-part prefix, zero nav tail, and preserved FailCode/NavFail (" + skill.Reason + ")");

        // Out of view from the start: planned walk runs; not seen on arrival reports missing chest.
        ErrandStubsReset(); AIBase.TestOutOfView = true;
        (w, p, b) = Setup(); leaf = ErrandTakeLeaf(w, p, new int2(6, 0));
        plans = TunnelSkill.PlanStarted; fasts = TunnelSkill.FastStarted;
        skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0);
        Check(TunnelSkill.PlanStarted == plans + 1 && TunnelSkill.FastStarted == fasts && skill.Status == SkillStatus.Failed && skill.Reason.Contains("옆에 왔지만 손 닿는 곳에 상자가 보이지 않음"),
            "N-B1: out-of-view chest uses planned walk only; not seen on arrival is reported");

        // View loss while FastWalk is running (not holding door) -> hands over to planned walk on next tick.
        ErrandStubsReset(); TunnelSkill.TestFastState = WalkStatus.Moving;
        (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        leaf = ErrandTakeLeaf(w, p, new int2(2, 0));
        plans = TunnelSkill.PlanStarted; fasts = TunnelSkill.FastStarted;
        skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0);
        AIBase.TestOutOfView = true; skill.Tick(w, p, 1);
        Check(skill.Status == SkillStatus.Running && TunnelSkill.FastStarted == fasts + 1 && TunnelSkill.PlanStarted == plans && skill.ResultStage.Contains("화면 밖으로 나감 — 아는 길로 감"),
            "r1: chest leaving view during FastWalk yields known-way transition (" + skill.Status + " " + skill.Reason + ")");
        skill.Tick(w, p, 2);
        Check(TunnelSkill.PlanStarted == plans + 1 && skill.Status == SkillStatus.Failed && skill.Reason.Contains("옆에 왔지만 손 닿는 곳에 상자가 보이지 않음"),
            "r1: planned walk takes over on next tick");

        // View loss while FastWalk is holding a door: keeps holding until door closes, then transitions to known-way.
        ErrandStubsReset(); TunnelSkill.TestFastState = WalkStatus.Moving; TunnelSkill.TestFastHoldsDoor = true;
        (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        leaf = ErrandTakeLeaf(w, p, new int2(2, 0));
        plans = TunnelSkill.PlanStarted;
        skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0);
        AIBase.TestOutOfView = true; var holdIn = skill.Tick(w, p, 1);
        Check(skill.Status == SkillStatus.Running && math.lengthsq(holdIn.move) > 0f && !skill.ResultStage.Contains("화면 밖으로 나감"),
            "B2: view loss while HoldsDoor stays on FastWalk until door closes");
        TunnelSkill.TestFastHoldsDoor = false; TunnelSkill.TestFastState = WalkStatus.Arrived;
        skill.Tick(w, p, 2);
        Check(skill.Status == SkillStatus.Running && TunnelSkill.PlanStarted == plans && skill.ResultStage.Contains("화면 밖으로 나감 — 아는 길로 감"),
            "B2: once door closes after view loss, FastWalk exits to known-way transition");
        skill.Cleanup(w);

        // Non-errand InventorySkill.Cleanup preserves an already-open chest.
        ErrandStubsReset();
        (w, p, b) = Setup(); var (openBox, _) = Chest(w); AIInventory.Opened(openBox);
        var swapMove = new AIInventoryMove { mode = "swap", key = "inv:swap", label = "swap", fromEntity = p, toEntity = p, from = 0, to = 1 };
        var swapSkill = new InventorySkill(swapMove);
        swapSkill.Cleanup(w);
        Check(AIInventory.ChestIsOpen, "B2: non-errand InventorySkill.Cleanup does not close an open chest");
        AIInventory.CloseChest();

        ErrandStubsReset();
        ChosenHandAfterMoveCases();
    }
    static void ChosenHandAfterMoveCases()
    {
        var (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[5] = Item(ObjectID.IronSword); Held(w, p, 5, b[5]); HoldDone(w, p, 5);   // the chosen weapon (bag-menu hold)
        b[20] = b[5]; b[5] = Item(ObjectID.Wood, 0, 3);                            // ... moved to the bag
        b[3] = Item(ObjectID.CopperSword); Held(w, p, 3, b[3]);                    // a working sword in the hand
        Check(!AIInventory.TryChosenHand(w, p, false, out _, out _, out string why) && why.Contains("바뀜")
            && BodyHands.ChooseSlot(w, p, false, out string tool) == 3 && tool == "CopperSword",
            "N-F5: after the selected item moved, the working tool in hand is used");
        b[3] = Item(ObjectID.Wood, 0, 3); Held(w, p, 3, b[3]);
        int empty = BodyHands.ChooseSlot(w, p, false, out tool);
        Check(empty >= 0 && b[empty].objectID == ObjectID.None && tool == "맨손"
            && !AIInventory.TryChosenHand(w, p, false, out _, out _, out _),
            "N-F5: moving a different item into the hand leaves no selected weapon");
    }
}
