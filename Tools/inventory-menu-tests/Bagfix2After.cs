// checks of 실기결함 4·5·7 that use the menu calls added with the fixes
using Unity.Entities;
using Unity.Mathematics;
static partial class Program
{
    static void Bagfix2TreeAfter(World w, Entity p, DynamicBuffer<ContainedObjectsBuffer> b, AIObservation o)
    {
        // 5: the hold's upper report once; a body action does not release a hold already made, new contents do
        var stalls = AIInventoryMenu.TakeStallReports(); string stall = stalls.Count == 1 ? stalls[0] : null;
        Check(stall != null && stall.Contains("3번") && stall.Contains("가방 메뉴"), "실기결함 5: the hold says itself to the upper LLM once (" + stall + ")");
        Check(AIInventoryMenu.TakeStallReports().Count == 0, "실기결함 5: the report is taken once");
        UnityEngine.Time.realtimeSinceStartup += 1f;
        Check(Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter") == null, "실기결함 5: the hold stays while the contents are the same");
        b[20] = Item(ObjectID.Mushroom, 2);
        UnityEngine.Time.realtimeSinceStartup += 1f;
        Check(Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter") != null, "실기결함 5: new contents (a Mushroom picked up) release the hold");
        // a body action between looks starts the count over: three looks with an action after each are no repeat
        for (int i = 0; i < 3; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"));
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
            AIInventoryMenu.BodyAction();
        }
        UnityEngine.Time.realtimeSinceStartup += 31f;
        Check(Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter") != null, "실기결함 5: looks with a body action between them are no repeat");

        // 4: the place goal's chest says on its bag line that placing is a goal choice, and why there is none now
        AIInventoryMenu.NotePlaceChoice(false, "칸 (-40,10) 둘레 반경 3 안에 비어 있는 걸을 수 있는 칸이 없음");
        var ops = ItemOps(w, p, o, 8);
        AIInventoryMenu.Reset(); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"));
        AICandidate line = null;
        foreach (var cat in AIInventoryMenu.Candidates(w, p, o, "").ConvertAll(c => c.inventoryMenu?.action).FindAll(a => a != null && a.StartsWith("category:", System.StringComparison.Ordinal)))
        {
            AIInventoryMenu.Reset(); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), cat));
            line = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "item:8"); if (line != null) break;
        }
        Check(line != null && line.desc.Contains("놓기는 목표 선택지에서 고름(지금 없음 — 칸 (-40,10) 둘레"), "실기결함 4: the goal's chest says placing is a goal choice and why there is none now (" + line?.desc + ")");
        AIInventoryMenu.NotePlaceChoice(true, "");
        AIInventoryMenu.Reset(); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"));
        foreach (var cat in AIInventoryMenu.Candidates(w, p, o, "").ConvertAll(c => c.inventoryMenu?.action).FindAll(a => a != null && a.StartsWith("category:", System.StringComparison.Ordinal)))
        {
            AIInventoryMenu.Reset(); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), cat));
            line = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "item:8"); if (line != null) break;
        }
        Check(line != null && line.desc.Contains("놓기는 목표 선택지에서 고름(지금 있음)"), "실기결함 4: with the goal's place choice offered the line says so");

        // 7: a chest's sword is not offered to hold while the hand holds a working sword of the same kind
        (w, p, b) = Setup(); AIBase.ClearNeeds(); SetGoal(w, p, new AIGoal { kind = GoalKind.Other });
        b[3] = Item(ObjectID.CopperSword); w.EntityManager.Put(p, new EquippedObjectCD { equippedSlotIndex = 3, containedObject = b[3] });
        var spot = new int2(1, 0);
        TreeChest(w, 90, spot, (ObjectID.CopperSword, 1)); Remember(spot, true, 60, 35, (ObjectID.CopperSword, 1)); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        ops = OpenChestItem(w, p, o, spot, ObjectID.CopperSword);
        Check(ops.Count > 0 && !ops.Exists(c => c.inventoryMenu?.action == "chestop:errand_hold") && (ops.Exists(c => c.inventoryMenu?.action == "chestop:errand_take") || ops.Exists(c => c.inventoryMenu?.action == "quantity:1")),
            "실기결함 7: the chest's CopperSword offers no hold while the hand holds a CopperSword (only the take: its amount step comes at once) (" + string.Join(", ", ops.ConvertAll(c => c.inventoryMenu?.action)) + ")");
    }
}
