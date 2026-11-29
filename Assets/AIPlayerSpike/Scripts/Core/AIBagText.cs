// AIBagText — the words of "the bag" in the decision input and the upper report (N8, 재실기 2026-11-09: the input's 가방
// counted the whole slot buffer, while store / take / craft use the main inventory only (AIInventory MainStart..MainEnd);
// the test command give put an item into slot 30, the input said it was in the bag and the store moved 0).
// Unity-free (Tools/core-tests ReliveFixTests N8).
// - "가방" counts the main inventory (hotbar + bag) only;
// - things in other carried slots that are not worn gear (said in the 착용 line) and not pouches (their own count) are
//   said apart, with their slot, because no bag action uses them.
using System.Collections.Generic;

public static class AIBagText
{
    // "가방: Wood 5, TinOre 3." (or "비어 있음")
    public static string BagLine(IList<(string item, int count)> main)
    {
        var parts = new List<string>();
        if (main != null) foreach (var x in main) parts.Add($"{x.item} {x.count}");
        return $"가방: {(parts.Count == 0 ? "비어 있음" : string.Join(", ", parts))}.";
    }

    // "본 가방 밖 칸: PlayerGrave 1(30번 칸). 꺼내 쓰기·보관·제작·먹기는 본 가방(0~29번 칸)만 씀." or "" when none
    public static string OutsideLine(IList<(string item, int count, int slot)> outside, int mainStart, int mainEnd)
    {
        if (outside == null || outside.Count == 0) return "";
        var parts = new List<string>();
        foreach (var x in outside) parts.Add($"{x.item} {x.count}({x.slot}번 칸)");
        return $"본 가방 밖 칸: {string.Join(", ", parts)}. 꺼내 쓰기·보관·제작·먹기는 본 가방({mainStart}~{mainEnd - 1}번 칸)만 씀.";
    }

    // S2 (독립 검수 2026-11-09): a gather goal counts the whole carried buffer on purpose (worn gear counts toward it), while
    // the 가방 line counts the main inventory. When the two differ for the goal item the goal line says so (a fact only):
    // " (목표 수량은 착용·본 가방 밖 칸 포함, 본 가방에는 3)"; "" when they agree.
    // 목표 수 규칙 (검수 1 S8): the goal count leaves worn gear, broken things and the cursor out now; it still counts the
    // slots outside the main inventory (pouches and the rest)
    public static string GoalCountNote(int counted, int main)
        => counted == main ? "" : $" (목표 수량은 본 가방 밖 칸(주머니 등) 포함, 본 가방에는 {main})";
}

// 사실 수정 2026-11-09 (coordinator: 0 of 625 decisions said that an eaten food's effect was still running; replay of 162
// post-eat decisions: Celeris ate again 153/162 without it, 1/162 with it on both the eat option and the 내 상태 line). The
// game holds each timed condition on the player (ConditionsBuffer: conditionID, value, removeTick); a food's own consumed
// conditions (GivesConditionsWhenConsumedBuffer) name which food gives it. Facts only: what runs and how long it has left.
public static class AIFoodEffectText
{
    public static string Name(string conditionId, int value)
        => conditionId == "HealOverTime" ? $"체력 회복(값 {value})" : conditionId == "HealthAddition" ? $"체력 {(value >= 0 ? "+" : "")}{value}" : $"{conditionId}(값 {value})";
    // the eat option's tail: the food's timed effect is running now (ateAgo < 0: this AI did not see itself eat it)
    public static string OptionTail(string food, string effect, float leftSec, float ateAgo)
        => ateAgo >= 0
            ? $" 방금({ateAgo:F0}초 전) {food} 먹음 — 그 효과 {effect} 진행 중(남은 약 {leftSec:F0}초)."
            : $" {food}가 주는 효과 {effect}가 지금 진행 중(남은 약 {leftSec:F0}초).";
    // 검수 고칠 것-2: "health went down after eating it" is kept only when no enemy was within HarmEnemyRange while
    // eating (else a hit taken while eating read as the food's effect) or the food's own data lowers health, and is said
    // for HarmMaxAgeSeconds after that eating
    public const float HarmEnemyRange = 8f;
    public const float HarmMaxAgeSeconds = 120f;
    public static bool HarmKept(int before, int after, bool enemyNear, bool foodHurts) => after < before && (!enemyNear || foodHurts);
    public static string HarmText(string food, int before, int after, float ageSec)
        => after < before && ageSec >= 0f && ageSec <= HarmMaxAgeSeconds ? $" 지난번({ageSec:F0}초 전) {food}를 먹은 1초 뒤 체력 {before}→{after}(줄었음)." : "";
    // the 내 상태 line's part: "" when none runs
    public static string StateLine(IEnumerable<(string food, string effect, float left)> running)
    {
        var parts = new List<string>();
        foreach (var r in running) parts.Add($"{r.food}의 {r.effect} 남은 약 {r.left:F0}초");
        return parts.Count == 0 ? "" : $" 먹은 효과 진행 중: {string.Join(", ", parts)}.";
    }
}
