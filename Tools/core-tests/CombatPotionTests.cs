// CPO: 전투 물약 (2026-11-25, the user's decisions) — the combat script's eat pick with the potions kept
// (Core/AICombatDecide.PickFoodOrPotion, CombatScriptParams.PotionAfterHpShare): a potion of heal h has its line, health ≤
// 0.8 × max − h (a 30 % potion at 50 %, a 40 % potion at 40 %); at or under it the potion is drunk at once whatever food is on
// hand ("천천히 회복되는 종류랑 별개로 회복 물약은 기준 체력에서 바로"), over it the food rule (no waste) as before and the potion
// is kept. A drink that heals and fills no hunger counts as a potion. The escape rows still come first (not touched). Unity-free.
using System;
using System.Collections.Generic;

public static class CombatPotionTests
{
    static readonly CombatScriptParams P = CombatScriptParams.Default;
    static CombatFood Food(string id, int heal, int slot, bool hot = true) => new CombatFood { Id = id, Heal = heal, Slot = slot, HealsOverTime = hot };
    static CombatFood Pot(string id, int heal, int slot) => new CombatFood { Id = id, Heal = heal, Slot = slot, Medicine = true };
    static string Pick(List<CombatFood> foods, int hp, int max, out string why) { int k = AICombatDecide.PickFoodOrPotion(foods, hp, max, max - hp, P, out why); return k < 0 ? "none" : foods[k].Id; }

    public static void Run()
    {
        Program.Check(P.PotionAfterHpShare == 0.80f && AICombatDecide.PotionLine(30, 100, P) == 50 && AICombatDecide.PotionLine(40, 100, P) == 40 && AICombatDecide.PotionLine(120, 400, P) == 200,
            "CPO line: a potion of heal h is drunk at health ≤ 0.8 × max − h — 30 % at 50 %, 40 % at 40 %, any other by the same line (120 of 400 at 200)");
        string w;
        // over the line: food (no waste) and the potion kept
        var bag = new List<CombatFood> { Pot("HealingPotion", 30, 0), Pot("GreaterHealingPotion", 40, 1), Food("LarvaMeat", 58, 12), Food("HeartBerry", 20, 13, hot: false) };
        Program.Check(Pick(bag, 65, 100, out w) == "HeartBerry" && w.Contains("아낌"), "CPO over the line → food: health 65 (missing 35) — the 30 potion fits but is kept (65 > 50); HeartBerry 20 is eaten: " + w);
        var noFood = new List<CombatFood> { Pot("HealingPotion", 30, 0), Food("LarvaMeat", 58, 12) };
        Program.Check(Pick(noFood, 60, 100, out w) == "none" && w.Contains("아낌"), "CPO over the line, no food fits (58 > 40) → nothing, the potion kept: " + w);
        var call = AICombatDecide.EatRule(new CombatEatFacts { HasFood = true, Missing = 40, FoodHeal = 0, SmallestHeal = 30, PotionWhy = w, Gap = true, GapWhy = "" }, P);
        Program.Check(!call.Eat && call.Rule == "potion-save" && call.Why.Contains("맞는 음식 없음"), "CPO over the line: the eat rows say potion-save (the record tells why): " + call.Why);
        // at or under the line: the potion at once, whatever food is on hand
        Program.Check(Pick(noFood, 50, 100, out w) == "HealingPotion" && w.Contains("바로 마심"), "CPO at the line (50), no food → the potion: " + w);
        var both = new List<CombatFood> { Pot("HealingPotion", 30, 0), Food("HeartBerry", 20, 13, hot: false), Food("Instant50", 50, 14, hot: false) };
        Program.Check(Pick(both, 50, 100, out w) == "HealingPotion", "CPO under the line with food that fits (an instant 50 too) → the potion at once, not the food: " + w);
        var larva = new List<CombatFood> { Pot("GreaterHealingPotion", 40, 1), Food("LarvaMeat", 58, 12) };
        Program.Check(Pick(larva, 30, 100, out w) == "GreaterHealingPotion", "CPO under the line with a heal-over-time food → the potion: " + w);
        // a heal over time running (the food would be blocked by 'buff') makes no difference: under the line the potion
        var f = new CombatEatFacts { HasFood = true, Missing = 70, FoodHeal = 40, SmallestHeal = 40, BuffLeft = 0f, Attached = false, Gap = true, GapWhy = "" };
        int k = AICombatDecide.PickFoodOrPotion(larva, 30, 100, 70, P, out f.PotionWhy);
        var c = AICombatDecide.EatRule(f, P);
        Program.Check(k == 0 && c.Eat && c.Why.Contains("바로 마심"), "CPO under the line while a heal over time runs: the potion (its buff read is 0 — an instant heal) → eat: " + c.Why);
        // 재검수 N1 example 2: max 250, a potion of 75 (line 125), Pewpaya 132 over time — before: the potion was never drunk while it was carried
        var pew = new List<CombatFood> { Pot("HealingPotion", 75, 0), Food("Pewpaya", 132, 12) };
        Program.Check(Pick(pew, 110, 250, out w) == "HealingPotion" && Pick(pew, 125, 250, out w) == "HealingPotion" && Pick(pew, 126, 250, out w) == "none",
            "CPO: max 250, potion 75 (line 125), Pewpaya 132 → at 110 and 125 the potion, at 126 not (the food does not fit 124 either)");
        Program.Check(Pick(pew, 100, 250, out w) == "HealingPotion", "CPO: … at 100 (Pewpaya fits 150) still the potion");
        // the bigger potion is kept lower
        var two = new List<CombatFood> { Pot("HealingPotion", 30, 0), Pot("GreaterHealingPotion", 40, 1) };
        Program.Check(Pick(two, 45, 100, out w) == "HealingPotion", "CPO the bigger potion is kept lower: at 45 the 30 potion (line 50) may be drunk, the 40 one (line 40) not: " + w);
        Program.Check(Pick(two, 40, 100, out w) == "GreaterHealingPotion", "CPO … at 40 both may: the larger that fits (no waste) as before: " + w);
        Program.Check(Pick(two, 85, 100, out w) == "none" && w == "", "CPO a potion that does not fit the missing health is no question (no words)");
        var big = new List<CombatFood> { Pot("HealingPotion", 120, 0) };
        Program.Check(Pick(big, 210, 400, out w) == "none" && Pick(big, 200, 400, out w) == "HealingPotion", "CPO by the share: max 400, a potion of 120 (30 %) kept at 210, drunk at 200 (50 %)");
        var foodsOnly = new List<CombatFood> { Food("LarvaMeat", 58, 12), Food("HeartBerry", 20, 13) };
        Program.Check(Pick(foodsOnly, 40, 100, out w) == "LarvaMeat" && w == "" && AICombatDecide.PickFood(foodsOnly, 60, P) == 0, "CPO no potion: the no-waste pick as before (the largest that fits)");
        // 재검수 2 P1 · P2: max 400, health 140 — HeartberrySoda (heal over time 169, line 151) and HealingPotion (120, line 200), both
        // under their lines. The eat rows see the chosen one's buff as HealBuffLeft gives it (0 for an instant heal, the running
        // heal over time's seconds for a heal-over-time drink) and the pick reads the running heal through hotLeft.
        var drinks = new List<CombatFood> { new CombatFood { Id = "HeartberrySoda", Heal = 169, Slot = 0, HealsOverTime = true, Medicine = true }, Pot("HealingPotion", 120, 1), Food("LarvaMeat", 58, 12) };
        foreach (float running in new[] { 12f, 0f })
        {
            bool read = false;
            var ef = new CombatEatFacts { HasFood = true, Missing = 260, SmallestHeal = 58, Attached = false, Gap = true, GapWhy = "" };
            int ki = AICombatDecide.PickFoodOrPotion(drinks, 140, 400, 260, P, out ef.PotionWhy, () => { read = true; return running; });
            ef.FoodHeal = ki >= 0 ? drinks[ki].Heal : 0;
            ef.BuffLeft = ki >= 0 && drinks[ki].HealsOverTime ? running : 0f;   // = AICombatArms.HealBuffLeft for the chosen one
            var ec = AICombatDecide.EatRule(ef, P);
            Program.Check(ki == 1 && ec.Eat && !read, $"CPO 재검수 2 P1: max 400, health 140, a heal over time {(running > 0f ? "running 12 s" : "not running")} — the instant HealingPotion before the soda, eaten (not 'buff'); the running heal not even read: {ec.Rule} / {ec.Why}");
        }
        var sodaOnly = new List<CombatFood> { new CombatFood { Id = "HeartberrySoda", Heal = 169, Slot = 0, HealsOverTime = true, Medicine = true }, Food("Instant50", 50, 12, hot: false) };
        int ks = AICombatDecide.PickFoodOrPotion(sodaOnly, 140, 400, 260, P, out w, () => 12f);
        Program.Check(ks == 1 && w.Contains("못 마심"), "CPO 재검수 2 P1: only the soda under its line while a heal over time runs 12 s → it is no candidate; the food (instant 50) is eaten and the record says why: " + w);
        ks = AICombatDecide.PickFoodOrPotion(sodaOnly, 140, 400, 260, P, out w, () => 1f);
        Program.Check(ks == 0, "CPO 재검수 2 P1: … with the running heal at 1 s (≤ EatBuffSeconds 2) the soda is drunk: " + w);
        // 재검수 N2: a drink that heals and fills no hunger is a potion
        Program.Check(StepHealRule.IsMedicine("HeartberrySoda", true, 0) && StepHealRule.IsMedicine("DistilledSlime", true, 0) && !StepHealRule.IsMedicine("HeartBerry", true, 9) && !StepHealRule.IsMedicine("CavelingCoffee", false, 0) && StepHealRule.IsMedicine("HealingPotion", true, 0),
            "CPO 재검수 N2: HeartberrySoda / DistilledSlime (heal, hunger 0) are potions; HeartBerry (hunger 9) and a drink that does not heal are not");
        var soda = new List<CombatFood> { new CombatFood { Id = "HeartberrySoda", Heal = 169, Slot = 0, HealsOverTime = true, Medicine = true }, Food("LarvaMeat", 58, 12) };
        Program.Check(Pick(soda, 250, 500, out w) == "LarvaMeat" && Pick(soda, 231, 500, out w) == "HeartberrySoda", "CPO 재검수 N2: the soda (169) is kept to its line (0.8 × 500 − 169 = 231), the food eaten over it");
    }
}
