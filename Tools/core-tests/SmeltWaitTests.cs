// SW: 실행층 정비 ① 커밋 8 — the time a plan stands beside a smelting station, as facts (design 5-7, Core/AIPlanSmeltWait.cs):
// can_do.smelt's time until all of the most is out, the received plan's event, the take step's one call, and the wiring.
using System;
using System.Collections.Generic;
using System.IO;

public static class SmeltWaitTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static PlanStep S(string d, string item, int n = 0, string where = null, string mode = null) => new PlanStep(d, item, n, where, mode: mode);
    const string F = "station:Furnace@2,-1";
    static List<SmeltWait> W(List<PlanStep> steps, float sec = 7f, float left = 0f, int coming = 0, int outNow = 0, Func<PlanStep, int> fill = null)
        => AIPlanSmeltWait.Waits(steps, (s, o) => sec, (s, o) => (left, coming), (s, o) => outNow, fill ?? (st => -1));

    public static void Run()
    {
        // r#15 (user play 2, 4438: expected out in 189s): [home → smelt put CopperBar 27 → smelt take → craft …]
        var r15 = new List<PlanStep> { S("home", null), S("smelt", "CopperBar", 27, F, "put"), S("smelt", "CopperBar", 0, F, "take"), S("craft", "CopperHelm", 1, "station:Anvil@1,0") };
        var w = W(r15);
        string ev = AIPlanSmeltWait.EventText(w[0], "가방 CopperBar 10 — craft CopperHelm 1 가능(CopperBar 6)");
        Program.Check(w.Count == 1 && w[0].W == 189f && w[0].TakeIndex == 2 && ev == "받은 계획: 3단계 'smelt take CopperBar'에서 약 189초 시설 곁에서 기다리게 됨(CopperBar 27개, 1개 7초). 지금 할 수 있는 일: 가방 CopperBar 10 — craft CopperHelm 1 가능(CopperBar 6).",
            "r#15: 27 × 7 s = 189 s at the take, told when the plan is received (the plan stays as it is): " + ev);
        // r#5: [put 11 → gather Wood 15 → take] — the gather between is not counted
        var r5 = new List<PlanStep> { S("smelt", "CopperBar", 11, F, "put"), S("gather", "Wood", 15), S("smelt", "CopperBar", 0, F, "take") };
        w = W(r5);
        Program.Check(w[0].W < 0f && w[0].NotCounted == "gather Wood 15" && AIPlanSmeltWait.EventText(w[0], "") == null, "r#5: a gather between → not counted, no event");
        w = W(r5, fill: st => 0);
        Program.Check(w[0].W == 77f, "a gather between with nothing to add (NeedToAdd 0) counts 0 s: 11 × 7 = 77");
        var withCraft = new List<PlanStep> { S("smelt", "CopperBar", 20, F, "put"), S("craft", "CopperHelm", 1, "station:Anvil@1,0"), S("give", "CopperHelm", 1, "host"), S("smelt", "CopperBar", 0, F, "take") };
        Program.Check(W(withCraft)[0].W == 140f, "short steps between (craft, give) count 0 s (the careful side)");
        Program.Check(AIPlanSmeltWait.EventText(W(new List<PlanStep> { S("smelt", "CopperBar", 8, F, "put"), S("smelt", "CopperBar", 0, F, "take") })[0], "") == null, "56 s: under 60 s, no event");
        // the take's count, the output already there, what was in the input before
        w = W(new List<PlanStep> { S("smelt", "CopperBar", 20, F, "put"), S("smelt", "CopperBar", 5, F, "take") });
        Program.Check(w[0].Count == 5 && w[0].W == 35f, "the take's count: only that many are waited for");
        w = W(new List<PlanStep> { S("smelt", "CopperBar", 20, F, "put"), S("smelt", "CopperBar", 5, F, "take") }, outNow: 3);
        Program.Check(w[0].Count == 2 && w[0].W == 14f, "what is in the output already is counted off");
        w = W(new List<PlanStep> { S("smelt", "CopperBar", 10, F, "put"), S("smelt", "CopperBar", 0, F, "take") }, left: 30f, coming: 5);
        Program.Check(w[0].Count == 15 && w[0].W == 30f + 10 * 7f, "what was in the input first (its time left, out of view by its last observation), then the put's results");
        // another station / result is not this put's take; a recipe not supported (no seconds) is not counted
        Program.Check(W(new List<PlanStep> { S("smelt", "CopperBar", 10, F, "put"), S("smelt", "TinBar", 0, F, "take") }).Count == 0
            && W(new List<PlanStep> { S("smelt", "CopperBar", 10, F, "put"), S("smelt", "CopperBar", 0, F, "take") }, sec: 0f)[0].W < 0f,
            "the take of the same station and result only; no seconds known → not counted");
        // can_do.smelt (5-7 1)
        var r = new SmeltRecipe("CopperBar", "CopperOre", 1, 7f);
        string t = AISmeltRules.RecipeText(r, 27, 0, "시설 근처 상자", 999, 0f), t0 = AISmeltRules.RecipeText(r, 27, 0, "시설 근처 상자", 999);
        Program.Check(t.EndsWith(", 최대로 넣으면 다 나오기까지 약 189초(지금 그 시설 남은 시간 포함)") && AISmeltRules.RecipeText(r, 27, 0, "시설 근처 상자", 999, 20f).Contains("약 209초") && !t0.Contains("다 나오기까지"),
            "can_do.smelt: the time until the most that can be put now is all out, the station's time left included: " + t);
        // the take's key: once per station + result + put batch (제작 Celeris K1 keys its questions by it; the upper LLM call TakeText is gone — K1C)
        Program.Check(AIPlanSmeltWait.TakeKey(F, "CopperBar", 100) == AIPlanSmeltWait.TakeKey(F, "CopperBar", 100) && AIPlanSmeltWait.TakeKey(F, "CopperBar", 100) != AIPlanSmeltWait.TakeKey(F, "CopperBar", 160),
            "take: its key (a take written again for the same put batch is the same; a new put is another)");

        // wiring
        string pl = Src("AIPlanner.cs"), sm = Src("AISmelt.cs");
        Program.Check(pl.IndexOf("            SmeltWaitNote(server, player, S.Plan.Steps());") > pl.IndexOf("if (drop != null) DropNote(drop, cut, src);") && pl.IndexOf("if (drop != null) DropNote(drop, cut, src);") > pl.IndexOf("var limitReject = AIExpedition.BindPlanLimits(steps, carry);"),
            "received: the event after BindPlanLimits passed and the plan is set (지킬 것 3), behind the switch; the plan is not cut (지킬 것 15)");
        Program.Check(pl.Contains("        TickSmeltWait(server, player, now);") && !pl.Contains("_smeltWaitTold"),
            "take: the 2 s look at the take's wait is enabled for craft steps; its once-per-put upper LLM call is replaced by K1 (제작 Celeris, K1C)");
        Program.Check(Src("AISmelt.Facts.cs").Contains("leftNow = AISmeltRules.RemainingNow(k.view, r, Now);") && Src("AISmelt.Facts.cs").Contains("room = -1;") && Src(Path.Combine("Core", "AIReportWorld.cs")).Contains("AISmeltRules.RecipeText(r.Recipe, r.Bag, r.Chests, AIStockScope.NearLabel(r.ChestScope), r.InputRoom, r.LeftNow, AIStockScope.UnseenWords(r.Unseen))"),
            "can_do.smelt: the time is a fact and unknown stations stay unknown (지킬 것 15, N11')");
    }
}
