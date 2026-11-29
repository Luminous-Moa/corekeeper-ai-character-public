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
        return AIInventory.LifeEntries(w, p, Observe(w, p), "", sel).Find(e => e.Candidate?.inventory.mode == "errand_take")?.Candidate;
    }
    static void ErrandStubsReset() { TunnelSkill.TestStartAtStand = false; AIApproach.TestWalls = 0; AINavigator.TestState = NavStatus.Arrived; AIBase.TestOutOfView = false; }
    static void Review2Cases()
    {
        // N-B1 ①: chest at (2,0), the AI at (0,-1) — √5 ≈ 2.24 tiles, out of reach; the stand (1,-1) is 1 tile away.
        // An open way to a chest in view: the navigator walks to the chest (no TunnelSkill), then it opens.
        ErrandStubsReset();
        var (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        var leaf = ErrandTakeLeaf(w, p, new int2(2, 0));
        int walks = TunnelSkill.Started, navs = AINavigator.Started; AINavigator.TestState = NavStatus.Running;
        var skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0);
        Check(skill.Status == SkillStatus.Running && TunnelSkill.Started == walks && AINavigator.Started == navs + 1 && skill.ResultStage.Contains("보이는 상자까지 2.2칸"), "검수 2 N-B1: a chest in view just out of reach on an open way is walked to (navigator to the chest), not failed at the stand (" + skill.Status + " " + skill.Reason + ")");
        w.EntityManager.Put(p, new LocalTransform { Position = new float3(1, 0, -1) }); int asked = AICraft.Requests.Count; skill.Tick(w, p, 1);
        Check(skill.Status == SkillStatus.Running && AIInventory.ChestIsOpen && AICraft.Requests.Count == asked + 1, "검수 2 N-B1: in reach the errand opens the chest and moves (one request)");
        skill.Cleanup(w);

        // N-B1 ①': the way has a wall, and the walk's Start finds the stand already reached (false, Status Done) — an arrival
        ErrandStubsReset(); AIApproach.TestWalls = 1; TunnelSkill.TestStartAtStand = true; AINavigator.TestState = NavStatus.Running;
        (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        leaf = ErrandTakeLeaf(w, p, new int2(2, 0)); walks = TunnelSkill.Started;
        skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0);
        Check(skill.Status == SkillStatus.Running && TunnelSkill.Started == walks + 1 && !(skill.Reason ?? "").Contains("가지 못함"), "검수 2 N-B1: the walk's Start false with Status Done (stand reached) is no failure; the short walk to the chest goes on (" + skill.Status + " " + skill.Reason + ")");
        w.EntityManager.Put(p, new LocalTransform { Position = new float3(1, 0, -1) }); skill.Tick(w, p, 1);
        Check(skill.Status == SkillStatus.Running && AIInventory.ChestIsOpen, "검수 2 N-B1: after that short walk the chest is opened");
        skill.Cleanup(w);

        // N-B1 ②: the walk (walls on the way) ends at the stand 2.6 tiles from the chest; the chest in view is walked to
        ErrandStubsReset(); AIApproach.TestWalls = 1; AINavigator.TestState = NavStatus.Running;
        (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        leaf = ErrandTakeLeaf(w, p, new int2(2, 1)); walks = TunnelSkill.Started; navs = AINavigator.Started;
        skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0);
        Check(skill.Status == SkillStatus.Running && TunnelSkill.Started == walks + 1 && AINavigator.Started == navs + 1, "검수 2 N-B1: after the wall-breaking walk ends out of reach, the chest in view is walked to, not failed as 'not seen' (" + skill.Status + " " + skill.Reason + ")");
        skill.Cleanup(w);
        // the navigator stops and the chest is still out of reach: that fact, not "the chest is not seen"
        AINavigator.TestState = NavStatus.Arrived;
        (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        leaf = ErrandTakeLeaf(w, p, new int2(2, 1)); skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0);
        Check(skill.Status == SkillStatus.Failed && skill.Reason.Contains("손 닿는 거리(2칸) 안에 들지 못함(지금 2.8칸)") && !AIInventory.ChestIsOpen, "검수 2 N-B1: a short walk that stops out of reach says so (" + skill.Reason + ")");
        // out of view after the walk: the old arrival fact stays
        ErrandStubsReset(); AIBase.TestOutOfView = true;
        (w, p, b) = Setup(); leaf = ErrandTakeLeaf(w, p, new int2(6, 0)); walks = TunnelSkill.Started;
        skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0);
        Check(TunnelSkill.Started == walks + 1 && skill.Status == SkillStatus.Failed && skill.Reason.Contains("옆에 왔지만 손 닿는 곳에 상자가 보이지 않음"), "검수 2 N-B1: a chest out of view is walked to by the known way; not seen on arrival is told");
        // 검수 3 r1: walking to a chest in view, the chest leaves the view (a way round) — no failure; the known way takes over
        ErrandStubsReset(); AINavigator.TestState = NavStatus.Running;
        (w, p, b) = Setup(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(0, 0, -1) });
        leaf = ErrandTakeLeaf(w, p, new int2(2, 0)); walks = TunnelSkill.Started;
        skill = new InventorySkill(leaf.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0);
        AIBase.TestOutOfView = true; skill.Tick(w, p, 1);
        Check(skill.Status == SkillStatus.Running && skill.ResultStage.Contains("화면 밖으로 나감 — 아는 길로 감"), "검수 3 r1: a chest leaving the view on the way is no failure (" + skill.Status + " " + skill.Reason + ")");
        skill.Tick(w, p, 2);
        Check(TunnelSkill.Started == walks + 1 && skill.Status == SkillStatus.Failed && skill.Reason.Contains("옆에 왔지만 손 닿는 곳에 상자가 보이지 않음"), "검수 3 r1: the known-way walk takes over; still not seen at its end is told");
        ErrandStubsReset();
        FightAdoptCases();
    }
    // N-F5: the combat build's AdoptHand (verbatim from AIFightSkill.cs, FightSourceSlices.cs). V6 makes TryChosenHand forget a
    // stale record itself and give false; the second pass must still take the working weapon in the hand.
    static void FightAdoptCases()
    {
        var (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Other });
        b[5] = Item(ObjectID.IronSword); Held(w, p, 5, b[5]); HoldDone(w, p, 5);   // the chosen weapon (bag-menu hold)
        b[20] = b[5]; b[5] = Item(ObjectID.Wood, 0, 3);                            // ... moved to the bag
        b[3] = Item(ObjectID.CopperSword); Held(w, p, 3, b[3]);                    // a working sword in the hand
        AIInventory.SetCombat(true);
        FightHeld.AdoptHand(w, p, out var hand, out int useSlot, out var kind);
        Check(hand == ObjectID.CopperSword && useSlot == 3 && kind == AICombatMode.HandKind.Melee && AIInventory.TryChosenHand(w, p, false, out int chosen, out _, out _) && chosen == 3,
            "검수 2 N-F5: the chosen weapon moved and a working weapon is in the hand — the same build takes the hand weapon (" + useSlot + " " + kind + ")");
        // no chosen weapon ever and nothing in the hand: none (the early return stays)
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Other }); b[3] = Item(ObjectID.Wood, 0, 3); Held(w, p, 3, b[3]);
        FightHeld.AdoptHand(w, p, out _, out useSlot, out kind);
        Check(useSlot == -1 && kind == AICombatMode.HandKind.Other, "검수 2 N-F5: no chosen weapon and no weapon in the hand: no weapon");
        AIInventory.SetCombat(false);
    }
}
