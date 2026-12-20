// base14 실기 L3b try1 (work/2026-11/2026-11-14-꺼내기이른끝/fix.md 결함 2): the ① rules' take block run on the live scene.
using System;
using System.Collections.Generic;

public static class TakeNoChestTests
{
    // base14 실기 L3b try1 (seg-k-sp-l3b t=1627.5 → 1628.7): Gemini's 'take CopperBar 6 chest:-80,37' — the chest held 2 (Claude had taken 6
    // of the 8 for its own plan, finished at 1606.2; no share cut); the step took the 2 (1627.9 'CopperBar 2/2개 꺼냄(가방 수령 확인)'), opened
    // the empty chest once more (1628.3) and the ① rules had nothing more: blocked '꺼낼 상자 없음(…)', and the upper LLM said '상자에 주괴가 없어'.
    public static void Run()
    {
        var P = CraftScriptParams.Default;
        CraftPick Decide(int moved, int count, string note)
        {
            var f = new CraftFacts { Step = GoalKind.Take, Now = 0f, StepKey = "take-l3b", Hp = 122, MaxHp = 122, Hunger = 80, TakeMoved = moved, TakeCount = count, ChestFailure = note == "" ? ChestBlock.Unknown() : new ChestBlock(StepWhy.ChestNoWay, note, true) };
            return new CraftScriptState(1).Decide(new List<CraftRow>(), f, P);
        }
        var l3b = Decide(2, 6, "");
        Program.Check(l3b.Blocked && l3b.BlockedKind == StepWhy.ChestUnknown && l3b.BlockedWhy == "이번 단계에 2/6개는 꺼내 가방에 있음, 나머지 4개: 상자 조작이 막힌 원인 미확인",
            $"TN L3b: a take that got 2 of 6 and finds no chest says the 2 are in the bag (still blocked: not done) — {l3b.BlockedWhy}");
        var none = Decide(0, 6, ""); var way = Decide(0, 6, "상자 (-32,30)에 Wood 4 있으나 길 없음");
        Program.Check(none.BlockedKind == StepWhy.ChestUnknown && way.BlockedKind == StepWhy.ChestNoWay && way.BlockedWhy == "상자 (-32,30)에 Wood 4 있으나 길 없음",
            "TN: nothing moved — a missing diagnosis and a known route failure remain distinct");
        var wayMoved = Decide(3, 0, "상자 (-32,30)에 Wood 4 있으나 길 없음");
        Program.Check(wayMoved.BlockedWhy == "이번 단계에 3개는 꺼내 가방에 있음, 나머지: 상자 (-32,30)에 Wood 4 있으나 길 없음",
            $"TN: no count, 3 moved, the rest only in a chest with no way — {wayMoved.BlockedWhy}");
    }
}
