// HEO: 배고픔 먹기 순서 (2026-11-25, the user's decision; 검수 고침 — by the effects only) — the step scripts' R4
// (Core/AIStepScript.cs StepFeedRule, the frame's Interrupts): hungry (≤ 25 until 30) it eats ① a food with no effect but
// hunger (the least hunger first), ② every other food by its effect size, the smallest first (Σ seconds of its buffs + 10 per heal
// point — 2차 결정: the heal is an effect too); a food that fills no hunger (a potion) and a food that lowers health are never
// eaten for hunger. Unity-free.
using System;
using System.Collections.Generic;

public static class HungerEatOrderTests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;
    static GatherRow Mine() => new GatherRow { Kind = "mine", Key = "mine:2,0", ExKey = "mine:2,0", Progress = true, Dist = 2f, X = 2, HasPos = true };
    static GatherRow Food(string id, int hunger, int effSec = 0, int effSum = 0, bool heal = false, int healHp = 0, bool hurts = false)
        => new GatherRow { Kind = "eat", Key = "eat:" + id, ExKey = "eat:" + id, HungerAdd = hunger, EffectSeconds = effSec, EffectSum = effSum, Heal = heal, HealHp = healHp, Hurts = hurts };
    static GatherFacts F(float now, int hunger, int hp = 100) => new GatherFacts { Now = now, Hp = hp, MaxHp = 100, Hunger = hunger, SeenCells = 100 };
    static string K(List<GatherRow> rows, GatherPick p) => p.Index < 0 ? "none" : rows[p.Index].Key;
    static GatherPick Look(List<GatherRow> rows, int hunger = 20, int hp = 100) => new GatherScriptState(1).Decide(rows, F(0, hunger, hp), P);

    public static void Run()
    {
        Effects();
        // ① ② ③ in one bag: the build's order has the healing food and the buffed dish first (AIFood.InBag sorts by hunger, most first)
        var bag = new List<GatherRow> { Food("Dish", 40, effSec: 1200, effSum: 30), Food("HealBerry", 8, heal: true, healHp: 20), Food("Glow", 6, effSec: 60, effSum: 4), Food("Ration", 15), Food("Bread", 9), Mine() };
        var p = Look(bag);
        Program.Check(p.Rule == "R4-배고파먹음" && K(bag, p) == "eat:Bread", "HEO ①: a food with no effect but hunger first, the one that fills less (9 before 15) — before a 60 s glow, a buffed dish, a healing food: " + K(bag, p));
        Program.Check(p.Why.Contains("고른 것 배고픔 외 효과 없는 음식(배고픔 +9)") && p.Why.Contains("배고픔 외 효과 없는 것(배고픔 적게 차는 것부터) → 효과가 작은 것부터(버프 지속 초 + 회복 1당 10초") && p.Why.Contains("먹기 시작 25 이하"),
            "HEO reason: the kind, the hunger and the order are said with the thresholds: " + p.Why);
        var buffs = new List<GatherRow> { Food("Dish", 20, effSec: 1200, effSum: 30), Food("Glow", 30, effSec: 60, effSum: 4), Food("HealBerry", 5, heal: true, healHp: 20), Mine() };
        p = Look(buffs);
        Program.Check(K(buffs, p) == "eat:Glow" && p.Why.Contains("고른 것 효과 60초어치 음식(버프 60초"), "HEO ②: no plain food → the smallest effect (60 s glow) before the dish's 1200 s of buffs, though it fills more: " + K(buffs, p));
        var sameSec = new List<GatherRow> { Food("A", 10, effSec: 600, effSum: 40), Food("B", 10, effSec: 600, effSum: 12), Mine() };
        Program.Check(K(sameSec, Look(sameSec)) == "eat:B", "HEO ②: equal seconds → the smaller summed value");
        var perm = new List<GatherRow> { Food("Giant", 10, effSec: StepFeedRule.PermanentSeconds + 600, effSum: 5), Food("Dish", 30, effSec: 1800, effSum: 60), Mine() };
        Program.Check(K(perm, Look(perm)) == "eat:Dish", "HEO ②: a permanent effect (max health for good) counts as ten hours — kept after any timed buff");
        var healOnly = new List<GatherRow> { Food("BigHeal", 6, heal: true, healHp: 60), Food("SmallHeal", 20, heal: true, healHp: 20), Mine() };
        p = Look(healOnly);
        Program.Check(K(healOnly, p) == "eat:SmallHeal" && p.Why.Contains("고른 것 효과 200초어치 음식(회복 20×10"), "HEO heal: only healing foods → eaten all the same (out of the band under 25), the smaller heal (200 s against 600 s) first: " + K(healOnly, p));
        // 2차 결정: the heal is an effect too, one line — a common raw healing crop before a good dish
        Program.Check(StepFeedRule.HealSecondsPerHp == 10, "HEO heal size: one heal point counts as 10 s of a buff");
        var crop = new List<GatherRow> { Food("GoodDish", 20, effSec: 1200, effSum: 30, heal: true, healHp: 88), Food("HeartBerry", 9, effSec: 1, effSum: 1, heal: true, healHp: 58), Mine() };
        p = Look(crop);
        Program.Check(K(crop, p) == "eat:HeartBerry" && p.Why.Contains("효과 581초어치"), "HEO heal size: HeartBerry (heal 58 → 580 s + 1) is eaten before a dish with two 600 s buffs and heal 88 (2080 s): " + K(crop, p) + " / " + p.Why);
        var fish = new List<GatherRow> { Food("BuffFish", 10, effSec: 600, effSum: 8, heal: true, healHp: 100), Food("Pewpaya", 10, heal: true, healHp: 100), Mine() };
        Program.Check(K(fish, Look(fish)) == "eat:Pewpaya", "HEO heal size: a plain heal of 100 (1000 s) before a fish with the same heal and a 600 s buff (1600 s)");
        var mix = new List<GatherRow> { Food("Buff600", 10, effSec: 600, effSum: 8), Food("Heal50", 10, heal: true, healHp: 50), Mine() };
        Program.Check(K(mix, Look(mix)) == "eat:Heal50", "HEO heal size: a heal of 50 (500 s) before a food with a 600 s buff — one line, no tier for healing any more");
        // a food that lowers health is never eaten for hunger (검수 M3), even when it is the only one
        var hurt = new List<GatherRow> { Food("GlowingMushroom", 10, effSec: 60, hurts: true), Food("Puffungi", 5, hurts: true), Food("HealBerry", 8, heal: true, healHp: 20), Mine() };
        Program.Check(K(hurt, Look(hurt)) == "eat:HealBerry", "HEO hurts: Glowing Mushroom / Puffungi (health −18 / −23) are passed over — the healing food is eaten instead");
        var hurtOnly = new List<GatherRow> { Food("RotFish", 11, hurts: true), Mine() };
        p = Look(hurtOnly);
        Program.Check(p.Rule != "R4-배고파먹음", "HEO hurts: only a food that lowers health → not eaten (hungry with nothing to eat): " + p.Rule);
        // a potion (fills no hunger) is not eaten for hunger, whatever else
        var potion = new List<GatherRow> { new GatherRow { Kind = "eat", Key = "eat:HealingPotion", ExKey = "eat:HealingPotion", Heal = true, HealHp = 50, HungerAdd = 0, Medicine = true, EffectSeconds = 0 }, Mine() };
        p = Look(potion);
        Program.Check(p.Rule != "R4-배고파먹음", "HEO: a potion (hunger 0) is never eaten for hunger: " + p.Rule);
        // the facts unknown (-1): the build's order, a plain food before a healing one (as before)
        var unknown = new List<GatherRow> { new GatherRow { Kind = "eat", Key = "eat:A", ExKey = "eat:A", Heal = true }, new GatherRow { Kind = "eat", Key = "eat:B", ExKey = "eat:B" }, Mine() };
        Program.Check(K(unknown, Look(unknown)) == "eat:B", "HEO: without the facts the order is the old one (a plain food before a healing one)");
        var mixed = new List<GatherRow> { new GatherRow { Kind = "eat", Key = "eat:U", ExKey = "eat:U" }, Food("K", 30), Mine() };
        Program.Check(K(mixed, Look(mixed)) == "eat:K", "HEO: inside a tier a known value comes before an unknown one");
        // the run: from 20 the plain food while it lasts out of the band, the healing food untouched
        var st = new GatherScriptState(1); int hunger = 20, plain = 0, heals = 0;
        var run = new List<GatherRow> { Food("HealBerry", 8, heal: true, healHp: 20), Food("Kelp", 5), Mine() };
        for (int i = 0; i < 6; i++)
        {
            p = st.Decide(run, F(i * 3f, hunger), P);
            if (p.Rule == "R4-배고파먹음") { if (K(run, p) == "eat:Kelp") plain++; else heals++; hunger += 5; }
        }
        Program.Check(plain == 2 && heals == 0 && hunger == 30, $"HEO run: hunger 20 → 30 by two plain foods, the healing food kept ({plain} plain, {heals} healing)");
        // the craft area uses the same order
        var crows = new List<CraftRow> { new CraftRow { Kind = "x", Key = "craft:x", ExKey = "craft:x", Role = CraftRole.Exact },
            new CraftRow { Kind = "eat", Key = "eat:Dish", ExKey = "eat:Dish", HungerAdd = 40, EffectSeconds = 1200, EffectSum = 30 },
            new CraftRow { Kind = "eat", Key = "eat:Kelp", ExKey = "eat:Kelp", HungerAdd = 6, EffectSeconds = 0 } };
        var cp = new CraftScriptState(1).Decide(crows, new CraftFacts { Step = GoalKind.Craft, Now = 0f, StepKey = "s1", Hp = 100, MaxHp = 100, Hunger = 20 }, CraftScriptParams.Default);
        Program.Check(cp.Rule == "R4-배고파먹음" && cp.Index == 2, "HEO craft: the ① rules eat the plain kelp before the buffed dish: " + cp.Rule + " " + cp.Index);
        var list = new List<(int row, bool heal, int healHp, int effSec, int effSum, int hunger)> { (0, true, 10, 0, 0, 5), (1, false, 0, 60, 4, 5), (2, false, 0, 0, 0, 30), (3, false, 0, 0, 0, 9) };
        Program.Check(StepFeedRule.Pick(list) == 3 && StepFeedRule.Tier(true, 10, 0) == 1 && StepFeedRule.Tier(false, 0, 60) == 1 && StepFeedRule.Tier(false, 0, 0) == 0 && StepFeedRule.Size(true, 10, 60) == 160 && StepFeedRule.Size(true, 0, 60) == -1 && StepFeedRule.Pick(new List<(int, bool, int, int, int, int)>()) == -1,
            "HEO rule: plain (least hunger) first, then the effect size (buff seconds + 10 per heal point; a heal not known → unknown); none → -1");
    }

    // StepFeedRule.Effects on the game's condition lists (knowledge data: 아이템-사용 consumeEffects)
    static void Effects()
    {
        StepFeedRule.Effects(new List<(string, int, float)> { ("HungerAddition", 10, 0f), ("VoidGlow", 4, 60f), ("HealthReduction", -18, 0f) }, out int sec, out int sum, out bool heals, out bool hurts);
        Program.Check(hurts && !heals && sec == 60 && sum == 4, $"HEO effects: Glowing Mushroom — hunger not counted, the glow 60 s, HealthReduction −18 lowers health: {sec} s, {sum}, hurts {hurts}");
        StepFeedRule.Effects(new List<(string, int, float)> { ("HungerAddition", 11, 0f), ("HealOverTime", 28, 20f) }, out sec, out sum, out heals, out hurts);
        Program.Check(heals && !hurts && sec == 0, "HEO effects: Larva Meat — a heal over time heals, no other effect");
        StepFeedRule.Effects(new List<(string, int, float)> { ("HungerAddition", 20, 0f), ("ArmorIncrease", 7, 600f), ("MiningIncrease", 12, 600f), ("IncreasedMaxHealthPermanent", 5, 0f) }, out sec, out sum, out heals, out hurts);
        Program.Check(sec == 1200 + StepFeedRule.PermanentSeconds && sum == 24 && !heals && !hurts, $"HEO effects: two 600 s buffs and a permanent max health: {sec} s, {sum}");
        // 재검수 N3: a permanent condition by the conditions table (GiantMushroomBuff: isPermanent, duration 0) — not 1 s
        var giant2 = new List<(string, int, float)> { ("HungerAddition", 15, 0f), ("GiantMushroomBuff", 30, 0f) };
        StepFeedRule.Effects(giant2, out sec, out sum, out heals, out hurts, id => id == "GiantMushroomBuff");
        int withTable = sec;
        StepFeedRule.Effects(giant2, out sec, out sum, out heals, out hurts);
        Program.Check(withTable == StepFeedRule.PermanentSeconds && sec == 1, $"HEO 재검수 N3: GiantMushroom2's GiantMushroomBuff is permanent by the table ({withTable} s; by the name only {sec} s)");
        StepFeedRule.Effects(new List<(string, int, float)> { ("HungerAddition", 9, 0f) }, out sec, out sum, out heals, out hurts);
        Program.Check(sec == 0 && sum == 0 && !heals && !hurts, "HEO effects: hunger only → no effect");
        StepFeedRule.Effects(new List<(string, int, float)> { ("HealthAddition", -5, 0f), ("ManaAdditionPercentage", 30, 0f) }, out sec, out sum, out heals, out hurts);
        Program.Check(hurts && !heals && sec == 1, "HEO effects: a health effect below 0 lowers health; an instant other effect counts 1 s");
    }
}
