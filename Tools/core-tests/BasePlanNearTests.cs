// BASEPLANNEAR (3판 2026-11-22: the near fill removed — only the pairs table is left): 기지 설계 ②단계 N2 (design.md 2026-11-16-기지설계-2단계 2.1~2.3 · 2.7 · 2.8 N1 · N2 · N8; Core/AIBasePlanNear.cs, the
// near fill in AIBasePlanRules.Filler, the use order in AIBasePlanSlots.Ordered): the pairs table, a kept station's chest beside it
// (one stand touching both, reached), SideGap 0 / 1, one row one chest, cook from the farm's side and smelt from the store's, the
// farm's food chest, N2's 10 tiles (asked once more, then a warning), the N8 line, the slot order by use and for_move — and the near
// fill off = ①'s fill (no use, no pair, no for_move).
using System;
using System.Collections.Generic;
using System.Linq;

public static class BasePlanNearTests
{
    // 3판 4.3: the near fill is gone (its tests with it); the names of the uses and chest groups stay
    public static void Run() { Table(); }

    static void Table()
    {
        Program.Check(AIBasePlanNear.DefaultUse("Furnace") == "smelt" && AIBasePlanNear.DefaultUse("CopperSmelter") == "smelt" && AIBasePlanNear.DefaultUse("CookingPot") == "cook"
                      && AIBasePlanNear.DefaultUse("WoodenWorkBench") == "make" && AIBasePlanNear.DefaultUse(null) == "make",
            "BASEPLANNEAR pairs: a station's use by its name — furnace / smelter smelt, cooking pot cook, the rest make");
        Program.Check(AIBasePlanNear.GroupOf("smelt") == "광물" && AIBasePlanNear.GroupOf("cook") == "음식" && AIBasePlanNear.GroupOf("farm") == "음식" && AIBasePlanNear.GroupOf("make", "블록") == "블록"
                      && AIBasePlanNear.GroupOf("make") == "재료" && AIBasePlanNear.GroupOf("make", "아무거나") == "재료",
            "BASEPLANNEAR pairs: smelt → 광물, cook · farm → 음식 (씨앗, Q3-2), make → its recipe's group (Q3-1), none or not a group → 재료");
        Program.Check(AIBasePlanNear.MakeGroup(new[] { "블록", "블록", "광물" }) == "블록" && AIBasePlanNear.MakeGroup(new[] { "광물", "재료" }) == "재료" && AIBasePlanNear.MakeGroup(new[] { "광물", "블록" }) == "블록"
                      && AIBasePlanNear.MakeGroup(new[] { "음식", "장비" }) == "음식" && AIBasePlanNear.MakeGroup(new string[0]) == "재료" && AIBasePlanNear.MakeGroup(null) == "재료" && AIBasePlanNear.MakeGroup(new[] { "x" }) == "재료",
            "BASEPLANNEAR pairs: make — the group most of the recipe is in; a tie 블록 → 재료 → 광물 (else the first met); none → 재료");
    }

}
