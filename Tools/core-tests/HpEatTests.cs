// HPE: 체력 먹기 (2026-11-25, the user's decision) — the step scripts' R3 (Core/AIStepScript.cs StepHealRule, the frame's
// Interrupts): with no enemy within DangerTiles a healing food is eaten when the missing health (less the heal still coming
// from a running heal over time) is at least EatFitShare (85 %) of its full heal, the one that wastes least; at or below
// EatHpStart (30 %) the best one whatever it wastes; HealEatGapSeconds between healing eats. Unity-free.
using System;
using System.Collections.Generic;

public static class HpEatTests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;
    static GatherRow Mine() => new GatherRow { Kind = "mine", Key = "mine:2,0", ExKey = "mine:2,0", Progress = true, Dist = 2f, X = 2, HasPos = true };
    static GatherRow Food(string id, int heal, bool hot = false) => new GatherRow { Kind = "eat", Key = "eat:" + id, ExKey = "eat:" + id, Heal = true, HealHp = heal, HealsOverTime = hot };
    static GatherFacts F(float now, int hp, float enemy = -1f, int pending = 0, float hotLeft = 0f)
        => new GatherFacts { Now = now, Hp = hp, MaxHp = 100, Hunger = 80, EnemyDist = enemy, SeenCells = 100, HotPending = pending, HotLeft = hotLeft };
    static string K(List<GatherRow> rows, GatherPick p) => p.Index < 0 ? "none" : rows[p.Index].Key;
    static GatherPick Look(List<GatherRow> rows, GatherFacts f) => new GatherScriptState(1).Decide(rows, f, P);

    public static void Run()
    {
        Program.Check(P.EatFitShare == 0.85f && P.EatHpStart == 0.30f && P.HotWaitSeconds == 0f && P.HealEatGapSeconds == 8f && P.DangerTiles == 8f,
            "HPE params: eat at 85 % of a food's heal, the emergency at 30 %, a heal over time only when none runs, 8 s between healing eats, 8 tiles");
        Trigger(); Choice(); Pending(); Emergency(); EnemyNear(); Gap(); PendingNumbers(); Craft(); ReviewFix();
    }

    // 검수 고침 (2026-11-25, the user): M1 no potion in R3 (fit or emergency), M2 no heal-over-time food while one runs in the
    // emergency either, M3 no food that lowers health; the rest eat (StepRestEat)
    static void ReviewFix()
    {
        GatherRow Potion(int heal) => new GatherRow { Kind = "eat", Key = "eat:HealingPotion", ExKey = "eat:HealingPotion", Heal = true, HealHp = heal, HungerAdd = 0, Medicine = true };
        var rows = new List<GatherRow> { Potion(90), Food("LarvaMeat", 58, true), Mine() };
        var p = new GatherScriptState(1).Decide(rows, new GatherFacts { Now = 0f, Hp = 210, MaxHp = 300, Hunger = 80, SeenCells = 100 }, P);
        Program.Check(K(rows, p) == "eat:LarvaMeat", "HPE M1: missing 90 of 300 — the potion (90, no waste) is not the step script's; the food (58) is eaten: " + K(rows, p));
        var potionOnly = new List<GatherRow> { Potion(30), Mine() };
        Program.Check(!Look(potionOnly, F(0, hp: 60)).Rule.StartsWith("R3", StringComparison.Ordinal), "HPE M1: a potion alone is not drunk by the fit rule");
        p = Look(potionOnly, F(0, hp: 10));
        Program.Check(!p.Rule.StartsWith("R3", StringComparison.Ordinal), "HPE M1: … nor in the emergency (10 %): " + p.Rule);
        Program.Check(StepHealRule.IsMedicine("HealingPotion") && StepHealRule.IsMedicine("GreaterHealingPotion") && !StepHealRule.IsMedicine("HeartBerry") && !StepHealRule.IsMedicine(""),
            "HPE M1: a medicine is told by its name (Potion / Salve / Bandage, as the bag tidy's 회복약)");
        // M2: the emergency with a heal over time running and only heal-over-time foods → waits
        var hotOnly = new List<GatherRow> { Food("LarvaMeat", 58, true), Food("Mushroom", 42, true), Mine() };
        p = Look(hotOnly, F(0, hp: 12, pending: 40, hotLeft: 14f));
        Program.Check(!p.Rule.StartsWith("R3", StringComparison.Ordinal), "HPE M2: 12 %, a heal over time running, only heal-over-time foods → no eat (another would only replace the running one): " + p.Rule);
        p = Look(hotOnly, F(0, hp: 12));
        Program.Check(p.Rule == StepHealRule.LowRule && K(hotOnly, p) == "eat:LarvaMeat", "HPE M2: … once it has ended the emergency eats one: " + p.Rule + " " + K(hotOnly, p));
        var withInstant = new List<GatherRow> { Food("LarvaMeat", 58, true), Food("Dish", 30), Mine() };
        p = Look(withInstant, F(0, hp: 12, pending: 40, hotLeft: 14f));
        Program.Check(p.Rule == StepHealRule.LowRule && K(withInstant, p) == "eat:Dish", "HPE M2: … an instant food is eaten meanwhile: " + K(withInstant, p));
        // 재검수 N5: the emergency with a heal over time running, the known foods all waiting — a food of unknown heal waits too
        var unk = new List<GatherRow> { Food("LarvaMeat", 58, true), Food("Odd", 0), Mine() };
        p = Look(unk, F(0, hp: 12, pending: 40, hotLeft: 14f));
        Program.Check(!p.Rule.StartsWith("R3", StringComparison.Ordinal), "HPE 재검수 N5: 12 %, a heal over time running — the food of unknown heal is not eaten (it might heal over time): " + p.Rule);
        p = Look(new List<GatherRow> { Food("Odd", 0), Mine() }, F(0, hp: 12));
        Program.Check(p.Rule == StepHealRule.LowRule, "HPE 재검수 N5: … with none running it is eaten as before");
        // M3: a food that lowers health is never R3's
        var hurt = new List<GatherRow> { new GatherRow { Kind = "eat", Key = "eat:Odd", ExKey = "eat:Odd", Heal = true, HealHp = 40, Hurts = true }, Mine() };
        Program.Check(!Look(hurt, F(0, hp: 50)).Rule.StartsWith("R3", StringComparison.Ordinal) && !Look(hurt, F(0, hp: 10)).Rule.StartsWith("R3", StringComparison.Ordinal),
            "HPE M3: a food that lowers health is eaten neither by the fit rule nor in the emergency");
        // the rest eat's pick directly
        var foods = new List<(int row, int heal, bool hot)> { (0, 100, false), (1, 90, true), (2, 0, false) };
        Program.Check(StepRestEat.Pick(foods, 55, 0, 0f, 0f) == 1 && StepRestEat.Pick(foods, 55, 20, 6f, 0f) == -1 && StepRestEat.Pick(new List<(int, int, bool)> { (0, 0, false) }, 55, 0, 0f, 0f) == 0,
            "HPE rest: the least waste (90 for 55); waits while a heal over time runs; unknown heal only when none is known");
    }

    // the fit trigger: missing ≥ 85 % of the heal, at any health
    static void Trigger()
    {
        var rows = new List<GatherRow> { Food("LarvaMeat", 58, true), Mine() };
        var p = Look(rows, F(0, hp: 50));
        Program.Check(p.Rule == StepHealRule.FitRule && K(rows, p) == "eat:LarvaMeat",
            "HPE trigger: health 50/100 (missing 50 ≥ 0.85 × 58 = 49.3) → eats, though 8 is wasted: " + p.Rule + " " + K(rows, p));
        Program.Check(p.Why.Contains("잃은 체력 50") && p.Why.Contains("음식 회복 58의 85%") && p.Why.Contains("넘치는 8") && p.Why.Contains("8칸 안 적 없음"),
            "HPE reason: the missing health, the heal, the 85 % share, the waste and the 8 tiles are said: " + p.Why);
        p = Look(rows, F(0, hp: 51));
        Program.Check(p.Rule == "R6a-보이는대상", "HPE trigger: missing 49 < 49.3 → no eat, the work goes on: " + p.Rule);
        var exact = new List<GatherRow> { Food("Berry", 40), Mine() };
        Program.Check(Look(exact, F(0, hp: 66)).Rule == StepHealRule.FitRule, "HPE trigger: missing 34 = 0.85 × 40 exactly → eats");
        Program.Check(Look(exact, F(0, hp: 67)).Rule == "R6a-보이는대상", "HPE trigger: missing 33 < 34 → no eat");
        p = Look(exact, F(0, hp: 90));
        Program.Check(p.Rule == "R6a-보이는대상", "HPE trigger: no upper bound is needed — near full health nothing fits (missing 10 < 34)");
        var unknown = new List<GatherRow> { Food("Odd", 0), Mine() };
        Program.Check(Look(unknown, F(0, hp: 40)).Rule == "R6a-보이는대상", "HPE trigger: a food of unknown heal is never eaten by the fit rule (only by the emergency)");
    }

    // the choice: of the foods that fit, the one that wastes least; equal waste → the larger heal, then an instant one
    static void Choice()
    {
        var rows = new List<GatherRow> { Food("Small", 20), Food("Big", 58), Food("Mid", 45), Mine() };
        var p = Look(rows, F(0, hp: 50));
        Program.Check(K(rows, p) == "eat:Mid" && p.Why.Contains("낭비 없음"), "HPE choice: missing 50, heals 20 / 58 / 45 → 45 (no waste, the largest of those): " + K(rows, p) + " / " + p.Why);
        rows = new List<GatherRow> { Food("A", 58), Food("B", 55), Mine() };
        p = Look(rows, F(0, hp: 50));
        Program.Check(K(rows, p) == "eat:B" && p.Why.Contains("넘치는 5"), "HPE choice: missing 50, heals 58 (waste 8) / 55 (waste 5) → 55: " + K(rows, p));
        rows = new List<GatherRow> { Food("Slow", 45, true), Food("Quick", 45), Mine() };
        Program.Check(K(rows, Look(rows, F(0, hp: 50))) == "eat:Quick", "HPE choice: equal heal and waste → the instant one (it lands now)");
        rows = new List<GatherRow> { Food("Odd", 0), Food("Small", 20), Mine() };
        Program.Check(K(rows, Look(rows, F(0, hp: 50))) == "eat:Small", "HPE choice: a food of unknown heal is passed over when a known one fits");
        var plain = new List<GatherRow> { new GatherRow { Kind = "eat", Key = "eat:Bread", ExKey = "eat:Bread", Heal = false }, Mine() };
        Program.Check(Look(plain, F(0, hp: 50)).Rule == "R6a-보이는대상", "HPE choice: a food that does not heal is no R3 choice");
    }

    // the heal still coming from a running heal over time is not counted twice
    static void Pending()
    {
        var rows = new List<GatherRow> { Food("Instant", 45), Mine() };
        var p = Look(rows, F(0, hp: 50, pending: 20, hotLeft: 7f));
        Program.Check(p.Rule == "R6a-보이는대상", "HPE pending: missing 50 but 20 still coming (room 30 < 0.85 × 45) → no eat: " + p.Rule);
        rows = new List<GatherRow> { Food("Instant", 30), Mine() };
        p = Look(rows, F(0, hp: 50, pending: 20, hotLeft: 7f));
        Program.Check(p.Rule == StepHealRule.FitRule && p.Why.Contains("오는 지속 회복 20") && p.Why.Contains("빼면 30"),
            "HPE pending: an instant 30 fits the room 30 (the coming 20 subtracted, said): " + p.Why);
        rows = new List<GatherRow> { Food("Slow", 30, true), Mine() };
        Program.Check(Look(rows, F(0, hp: 50, pending: 20, hotLeft: 7f)).Rule == "R6a-보이는대상",
            "HPE pending: a heal-over-time food waits while one runs (eating it would replace the running one — game rule R18)");
        Program.Check(Look(rows, F(0, hp: 60)).Rule == StepHealRule.FitRule, "HPE pending: … and is eaten once none runs (missing 40 ≥ 0.85 × 30)");
    }

    // the emergency: at or below 30 % the best food whatever it wastes
    static void Emergency()
    {
        var rows = new List<GatherRow> { Food("Huge", 120), Food("Large", 100), Mine() };
        var p = Look(rows, F(0, hp: 25));
        Program.Check(p.Rule == StepHealRule.LowRule && K(rows, p) == "eat:Large" && p.Why.Contains("30% 이하라 위급") && p.Why.Contains("넘치는 25"),
            "HPE emergency: health 25, none fits (0.85 × 100 = 85 > 75) → eats anyway, the one that wastes less of the two that fill it: " + K(rows, p) + " / " + p.Why);
        p = Look(rows, F(0, hp: 31));
        Program.Check(p.Rule == "R6a-보이는대상", "HPE emergency: 31 % is no emergency and nothing fits → no eat");
        rows = new List<GatherRow> { Food("Small", 20), Food("Large", 100), Mine() };
        p = Look(rows, F(0, hp: 10));
        Program.Check(p.Rule == StepHealRule.LowRule && K(rows, p) == "eat:Large" && p.Why.Contains("음식 회복 100(넘치는 10)"),
            "HPE emergency: at 10 % the most useful heal (100 for the missing 90: 90 useful) — not the least waste (20 would fit wholly): " + p.Rule + " " + K(rows, p) + " / " + p.Why);
        p = Look(rows, F(0, hp: 31));
        Program.Check(p.Rule == StepHealRule.FitRule && K(rows, p) == "eat:Small", "HPE emergency: just above 30 % the fit rule decides — missing 69: 100 does not fit (85 > 69), 20 does → 20: " + K(rows, p));
        rows = new List<GatherRow> { Food("Slow", 40, true), Food("Quick", 40), Mine() };
        p = Look(rows, F(0, hp: 25, pending: 80, hotLeft: 15f));
        Program.Check(p.Rule == StepHealRule.LowRule && K(rows, p) == "eat:Quick", "HPE emergency: the coming heal covers the missing health — still eats (regardless of waste), the instant food rather than replacing the running heal: " + K(rows, p));
        var unknown = new List<GatherRow> { Food("Odd", 0), Mine() };
        p = Look(unknown, F(0, hp: 30));
        Program.Check(p.Rule == StepHealRule.LowRule && p.Why.Contains("음식 회복 모름"), "HPE emergency: a food of unknown heal is eaten at 30 % as before: " + p.Why);
    }

    // an enemy within DangerTiles: no R3 (fit or emergency)
    static void EnemyNear()
    {
        var rows = new List<GatherRow> { Food("Mid", 45), Mine() };
        var p = Look(rows, F(0, hp: 50, enemy: 6f));
        Program.Check(!p.Rule.StartsWith("R3", StringComparison.Ordinal) && K(rows, p) != "eat:Mid", "HPE enemy: an enemy 6 tiles away → no eat (the fight's own EatRule is the combat script's): " + p.Rule);
        p = Look(rows, F(0, hp: 20, enemy: 6f));
        Program.Check(!p.Rule.StartsWith("R3", StringComparison.Ordinal), "HPE enemy: … not at 20 % either (no retreat offered here: the next rule): " + p.Rule);
        p = Look(rows, F(0, hp: 50, enemy: 9f));
        Program.Check(p.Rule == StepHealRule.FitRule, "HPE enemy: an enemy beyond 8 tiles does not hold the eat back: " + p.Rule);
    }

    // HealEatGapSeconds between healing eats (the healing of a heal over time comes in over seconds)
    static void Gap()
    {
        var rows = new List<GatherRow> { Food("Mid", 20), Mine() };
        var st = new GatherScriptState(1);
        var p = st.Decide(rows, F(0, hp: 40), P);
        Program.Check(p.Rule == StepHealRule.FitRule, "HPE gap: the first eat (missing 60)");
        p = st.Decide(rows, F(5, hp: 60), P);
        Program.Check(!p.Rule.StartsWith("R3", StringComparison.Ordinal), $"HPE gap: 5 s later still missing 40 — waits for the {P.HealEatGapSeconds} s gap: " + p.Rule);
        p = st.Decide(rows, F(8, hp: 60), P);
        Program.Check(p.Rule == StepHealRule.FitRule, "HPE gap: at 8 s the next one (the condition still holds: it keeps eating): " + p.Rule);
        int eaten = 0; st = new GatherScriptState(1); int hp = 32;
        for (int i = 0; i < 20; i++) { p = st.Decide(rows, F(i * 2f, hp: hp), P); if (p.Rule == StepHealRule.FitRule) { eaten++; hp += 20; } }
        Program.Check(eaten == 3 && hp == 92, $"HPE gap: from 32 with a food of 20 every 8 s at most until missing < 17: {eaten} eaten, health {hp}");
    }

    // StepHealRule.PendingHeal on running conditions (game rule R20)
    static void PendingNumbers()
    {
        var run = new List<(string, int, float)> { ("HealOverTime", 28, 10.5f), ("MovementSpeedIncrease", 50, 30f) };
        int n = StepHealRule.PendingHeal(run, 100, 0f, out float left);
        Program.Check(n == 31 && Math.Abs(left - 10.5f) < 1e-4, $"HPE pending numbers: HealOverTime 28 with 10.5 s left → 2.8 × 11 ticks = 30.8 → 31 (other conditions not counted): {n}, {left}");
        n = StepHealRule.PendingHeal(new List<(string, int, float)> { ("HealOverTimePercentage", 20, 2f), ("HealOverTime", 10, 3f) }, 100, 50f, out left);
        Program.Check(n == 11 && left == 3f, $"HPE pending numbers: 100 × 20/1000 × 1.5 × 2 = 6 plus 1 × 1.5 × 3 = 4.5 → 11, the longest left 3 s: {n}, {left}");
        // 실기 결함 3 (2026-11-26: 73 → 77 in 40 s, nothing eaten): the steady regeneration of the condition effects, the timed heals taken off
        Program.Check(Math.Abs(StepHealRule.SteadyRegenPerSecond(1, 0, null, 121, 0f) - 0.1f) < 1e-4f, "HPE steady: an effect sum of 1 (an aura, gear …) heals 0.1 a second — 4 in 40 s as seen live");
        var runHot = new List<(string, int, float)> { ("HealOverTime", 28, 12f) };
        Program.Check(StepHealRule.SteadyRegenPerSecond(28, 0, runHot, 121, 0f) == 0f && Math.Abs(StepHealRule.SteadyRegenPerSecond(29, 0, runHot, 121, 0f) - 0.1f) < 1e-4f,
            "HPE steady: a food's timed heal over time (28, 12 s left) is not steady; what is left over is");
        Program.Check(Math.Abs(StepHealRule.SteadyRegenPerSecond(0, 5, null, 200, 50f) - 1.5f) < 1e-4f && StepHealRule.SteadyRegenPerSecond(0, 0, null, 200, 0f) == 0f,
            "HPE steady: a percentage effect (200 × 5/1000 × 1.5 = 1.5 a second); none → 0");
        var runPot = new List<(string, int, float)> { ("HealOverTimeFromPotion", 6, 15f), ("AuraHealingOverTime", 2, 3f) };
        Program.Check(StepHealRule.SteadyRegenPerSecond(8, 0, runPot, 121, 0f) == 0f && Math.Abs(StepHealRule.SteadyRegenPerSecond(9, 0, runPot, 121, 0f) - 0.1f) < 1e-4f,
            "HPE steady 재검수 3 S1: every timed heal-over-time condition is taken off (a potion's 114, a timed aura 147), not only HealOverTime");
        Program.Check(Math.Abs(StepHealRule.SteadyRegenPerSecond(4, 0, null, 121, 0f, poisoned: true) - 0.1f) < 1e-4f && StepHealRule.SteadyRegenPerSecond(1, 0, null, 121, 0f, poisoned: true) < StepHealRule.SteadyRegenSayFrom,
            "HPE steady 재검수 3 S3: poisoned × 0.25 (4 → 0.1 a second); 0.025 a second is under the line the note says it from (0.05)");
        n = StepHealRule.PendingHeal(new List<(string, int, float)>(), 100, 0f, out left);
        Program.Check(n == 0 && left == 0f, "HPE pending numbers: nothing runs → 0");
    }

    // the ① rules (craft area) use the same frame rule
    static void Craft()
    {
        var rows = new List<CraftRow> { new CraftRow { Kind = "x", Key = "craft:x", ExKey = "craft:x", Role = CraftRole.Exact },
            new CraftRow { Kind = "eat", Key = "eat:1", ExKey = "eat:1", Heal = true, HealHp = 40 } };
        var f = new CraftFacts { Step = GoalKind.Craft, Now = 0f, StepKey = "s1", Hp = 60, MaxHp = 100, Hunger = 80 };
        var p = new CraftScriptState(1).Decide(rows, f, CraftScriptParams.Default);
        Program.Check(p.Index == 1 && p.Rule == StepHealRule.FitRule, "HPE craft: the ① rules eat by the same rule (missing 40 ≥ 34): " + p.Rule);
        f.Hp = 70;
        p = new CraftScriptState(1).Decide(rows, f, CraftScriptParams.Default);
        Program.Check(p.Index != 1, "HPE craft: missing 30 < 34 → the craft goes on: " + p.Rule);
    }
}
