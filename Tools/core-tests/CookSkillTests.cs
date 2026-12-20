using System;

public static class CookSkillTests
{
    public static void Run()
    {
        // 1. Condition value conversions match Core Keeper's /1000f and /100f scaling.
        Program.Check(Math.Abs(AICookSkillRules.ExtraFoodChance(0) - 0f) < 1e-6f, "extra food chance 0 -> 0");
        Program.Check(Math.Abs(AICookSkillRules.ExtraFoodChance(-5) - 0f) < 1e-6f, "extra food chance negative -> 0");
        Program.Check(Math.Abs(AICookSkillRules.ExtraFoodChance(2) - 0.002f) < 1e-6f, "Lv.1 cooking passive effect 2 -> 0.2%");
        Program.Check(Math.Abs(AICookSkillRules.ExtraFoodChance(200) - 0.2f) < 1e-6f, "Lv.100 cooking passive effect 200 -> 20%");
        Program.Check(Math.Abs(AICookSkillRules.RareFoodChance(0) - 0f) < 1e-6f, "rare food chance 0 -> 0");
        Program.Check(Math.Abs(AICookSkillRules.RareFoodChance(-10) - 0f) < 1e-6f, "rare food chance negative -> 0");
        Program.Check(Math.Abs(AICookSkillRules.RareFoodChance(25) - 0.25f) < 1e-6f, "rare food chance 25 -> 25%");

        // 2. Upgraded ingredient rule: rare flower (FlowerCD + Rare) or Legendary on either slot.
        Program.Check(!AICookSkillRules.IsUpgradedIngredient(false, true, false, false, true, false), "non-flower Rare ingredient does not upgrade");
        Program.Check(!AICookSkillRules.IsUpgradedIngredient(true, false, false, true, false, false), "common flower does not upgrade");
        Program.Check(AICookSkillRules.IsUpgradedIngredient(true, true, false, false, false, false), "primary rare flower upgrades");
        Program.Check(AICookSkillRules.IsUpgradedIngredient(false, false, false, true, true, false), "secondary rare flower upgrades");
        Program.Check(AICookSkillRules.IsUpgradedIngredient(false, false, true, false, false, false), "primary legendary ingredient upgrades");
        Program.Check(AICookSkillRules.IsUpgradedIngredient(false, false, false, false, false, true), "secondary legendary ingredient upgrades");

        // 3. RollExtraFood guard conditions.
        Program.Check(AICookSkillRules.RollExtraFood(0, 1f, 1f, true, () => 0f).Total == 0, "amount 0 yields 0 bonus");
        Program.Check(AICookSkillRules.RollExtraFood(5, 0f, 1f, true, () => 0f).Total == 0, "extraChance 0 yields 0 bonus");
        Program.Check(AICookSkillRules.RollExtraFood(5, 1f, 1f, true, null).Total == 0, "null RNG yields 0 bonus");

        // 4. Deterministic roll matrix (exact Core Keeper two-roll sequence per dish).
        // Sequence: [extraHit, rareMiss, extraMiss, extraHit, rareHit]
        var seq1 = new[] { 0.10f, 0.90f, 0.50f, 0.15f, 0.05f };
        int i1 = 0;
        var plain = AICookSkillRules.RollExtraFood(3, 0.20f, 0.25f, upgradedIngredient: false, () => seq1[i1++]);
        Program.Check(plain.Normal == 1 && plain.Rare == 1 && plain.Epic == 0 && i1 == seq1.Length,
            $"plain ingredients: 1 normal + 1 rare, consumed exact rolls ({plain.Normal}/{plain.Rare}/{plain.Epic}, idx={i1})");

        int i2 = 0;
        var upg = AICookSkillRules.RollExtraFood(3, 0.20f, 0.25f, upgradedIngredient: true, () => seq1[i2++]);
        Program.Check(upg.Normal == 0 && upg.Rare == 1 && upg.Epic == 1 && i2 == seq1.Length,
            $"upgraded ingredients: rare-miss becomes rare, rare-hit becomes epic ({upg.Normal}/{upg.Rare}/{upg.Epic}, idx={i2})");

        // 5. Boundary: roll == chance does NOT trigger (strict < match to game).
        var eq = AICookSkillRules.RollExtraFood(4, 0.20f, 0.25f, false, () => 0.20f);
        Program.Check(eq.Total == 0, "strict less-than boundary: roll == extraChance does not trigger");

        int i3 = 0;
        var seq3 = new[] { 0.10f, 0.25f }; // hits extra (<0.20), misses rare (==0.25)
        var eqRare = AICookSkillRules.RollExtraFood(1, 0.20f, 0.25f, false, () => seq3[i3++]);
        Program.Check(eqRare.Normal == 1 && eqRare.Rare == 0 && eqRare.Epic == 0, "strict less-than boundary: roll == rareChance stays normal");
    }
}
