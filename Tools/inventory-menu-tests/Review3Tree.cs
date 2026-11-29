// 검수 3 (2026-11-10, work/2026-11/2026-11-10-가방상자-결함수정/review-3.md) on the actual chest tree:
//   R3-F1 the entry's goal entry is filtered by the goal's rule only, a need entry by its need only (the reviewer's probe,
//         Probe3: a store goal's Wood that is also a craft material; a take goal from chest:5,3 whose kind is also a material);
//   r3    a give goal needs the rest of its count from chests; a worn item is no carried one for a wear goal.
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
static partial class Program
{
    static void Review3Tree()
    {
        // R3-F1 ①: "Wood 20개 chest:9,9에 보관" and a craft short of Wood — the entry keeps the material's words
        var (w, p, b) = Setup(); AIBase.ClearNeeds(); b[13] = Item(ObjectID.Wood, 20);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 20, where = "chest:9,9" });
        TreeChest(w, 80, new int2(5, 3), (ObjectID.Wood, 31)); Remember(new int2(5, 3), true, 60, 35, (ObjectID.Wood, 31));
        TreeChest(w, 81, new int2(9, 9)); Remember(new int2(9, 9), true, 60, 36);
        AIBase.NoteNeed(new[] { ObjectID.Wood }, 4, "WoodMiningPick 만들 재료 4개 모자람", "material:Wood"); AIBase.SealNeeds(); var o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIInventoryMenu.Reset(); var entry = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(entry.desc.Contains("필요한 Wood(WoodMiningPick 만들 재료 4개 모자람)가 기억한 상자 1곳에 있음") && !entry.desc.Contains("현재 목표 품목"),
            "검수 3 R3-F1: a store goal's item that is also a craft material keeps the material's words on the entry (" + entry.desc + ")");
        // R3-F1 ②: "CopperOre 7개 chest:5,3에서 꺼내기" and CopperOre short for a smelt — the goal counts only chest:5,3
        (w, p, b) = Setup(); AIBase.ClearNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.CopperOre, count = 7, where = "chest:5,3" });
        TreeChest(w, 82, new int2(2, 0), (ObjectID.CopperOre, 10)); Remember(new int2(2, 0), true, 60, 35, (ObjectID.CopperOre, 10));
        TreeChest(w, 83, new int2(5, 3), (ObjectID.CopperOre, 30)); Remember(new int2(5, 3), true, 60, 35, (ObjectID.CopperOre, 30));
        AIBase.NoteNeed(new[] { ObjectID.CopperOre }, 5, "CopperBar 제련 재료 5개 모자람", "material:CopperOre"); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIInventoryMenu.Reset(); entry = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(entry.desc.Contains("필요한 CopperOre(현재 목표 품목)가 기억한 상자 1곳에 있음") && !entry.desc.Contains("상자 2곳"),
            "검수 3 R3-F1: a take goal's entry counts only the chest its where names, also when the kind is a material (" + entry.desc + ")");

        // r3: "Wood 10개 Friend에게 주기" with 3 in the bag — the chests' Wood is a need (the rest of the count)
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[13] = Item(ObjectID.Wood, 3);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Give, item = ObjectID.Wood, count = 10, where = "Friend" });
        TreeChest(w, 84, new int2(5, 3), (ObjectID.Wood, 31)); Remember(new int2(5, 3), true, 60, 35, (ObjectID.Wood, 31)); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIInventoryMenu.Reset(); entry = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(entry.desc.Contains("필요한 Wood(현재 목표 품목)가 기억한 상자 1곳에 있음"), "검수 3 r3: a give goal short in the bag (3 of 10) shows the chests' Wood as needed");
        b[13] = Item(ObjectID.Wood, 12); AIInventoryMenu.Reset(); entry = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(!entry.desc.Contains("필요한 Wood"), "검수 3 r3: with the whole count in the bag the chests' Wood is no need");
        // r3: "Ring 착용 ring2" with the same ring worn on ring1 — the worn one is not a carried one: the chest's ring is needed
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[44] = Item(ObjectID.Ring);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Equip, item = ObjectID.Ring, count = 1, where = "ring2" });
        TreeChest(w, 85, new int2(5, 3), (ObjectID.Ring, 1)); Remember(new int2(5, 3), true, 60, 35, (ObjectID.Ring, 1)); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIInventoryMenu.Reset(); entry = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(entry.desc.Contains("필요한 Ring(현재 목표 품목)가 기억한 상자 1곳에 있음"), "검수 3 r3: a ring worn on ring1 does not hide the chest's ring for a ring2 wear goal");
    }
}
