// BasePlanFarmWords — what a farm plan made of some seeds, in the words a member reads (Unity-free, Tools/core-tests FarmPlanTests).
using System;
using System.Collections.Generic;

public static class BasePlanFarmWords
{
    /// <summary>Each seed with what the plan made of it: "계획 작물" (a crop with tiles), "상자에 남길 씨앗" (keep_seeds), else
    /// "계획에 없음"; joined with ", ". The plan null: every seed "계획에 없음".</summary>
    public static string SeedsOnPlan(BasePlanFarm plan, IEnumerable<string> seeds)
    {
        var parts = new List<string>();
        if (seeds == null) return "";
        foreach (var seed in seeds)
        {
            if (string.IsNullOrEmpty(seed)) continue;
            bool crop = false;
            if (plan != null) foreach (var c in plan.Crops) if (c.Tiles > 0 && string.Equals(c.Seed, seed, StringComparison.Ordinal)) { crop = true; break; }
            string what = crop ? "계획 작물" : plan != null && plan.KeepSeeds.Contains(seed) ? "상자에 남길 씨앗" : "계획에 없음";
            parts.Add($"{seed}는 {what}");
        }
        return string.Join(", ", parts);
    }
}
