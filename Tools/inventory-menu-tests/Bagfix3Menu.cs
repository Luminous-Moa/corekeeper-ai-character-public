// 가방상자 실기2 [4·6] (2026-11-10, live t386.3-396.3): goal "hold LaserDrillTool" (a BeamWeapon: the bag menu's '무기'
// category), CopperMiningPick in the '도구' category. The judge went 인벤토리 → 도구 → 전체 취소 three times, the repeat stop
// took the bag menu entry away — the goal's only way — and the entry never said which category held the goal's item.
using Unity.Entities;
using Unity.Mathematics;
static partial class Program
{
    static void Bagfix3Menu()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[0] = Item(ObjectID.LaserDrillTool); b[1] = Item(ObjectID.MiningPick);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.LaserDrillTool });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIInventoryMenu.Reset();
        UnityEngine.Time.realtimeSinceStartup = 386f;
        var enter = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(enter != null && enter.desc.Contains("현재 목표 'Hold'의 갈래(무기 분류)가 이 목록에 있음"),
            "실기2 [4]: the bag menu entry says the goal's category is in it, as the life list's entry does (" + enter?.desc + ")");
        for (int i = 0; i < 3; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"));
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "category:도구"));
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
        }
        UnityEngine.Time.realtimeSinceStartup += 1f;
        enter = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(enter != null && enter.heldOpen && !enter.listFitsGoal && enter.desc.Contains("3번") && enter.desc.Contains("도구") && enter.desc.Contains("갈래(무기 분류)"),
            "실기2 [6]: three empty looks on the goal's way keep the entry (marked held: the build drops it only beside another goal progress choice) and say why it was held and which category fits (" + enter?.desc + ")");
        var stalls = AIInventoryMenu.TakeStallReports(); string stall = stalls.Count == 1 ? stalls[0] : null;
        Check(stall != null && stall.Contains("3번"), "실기2 [6]: the upper LLM still hears the repeat once (" + stall + ")");
        // a goal the menu holds no way to: the hold takes the entry away as before
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[1] = Item(ObjectID.MiningPick);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Other }); o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIInventoryMenu.Reset();
        for (int i = 0; i < 3; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"));
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
        }
        UnityEngine.Time.realtimeSinceStartup += 1f;
        Check(Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter") == null, "실기2 [6]: without a bag goal the repeat hold still takes the entry away");
        AIInventoryMenu.TakeStallReports();
        UnityEngine.Time.realtimeSinceStartup = 0;
    }
}
