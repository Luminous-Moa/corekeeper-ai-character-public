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
        Program.Check(P.EatFitShare == 0.85f && P.EatHpStart == 0.35f && P.HotWaitSeconds == 0f && P.HealEatGapSeconds == 8f && P.DangerTiles == 8f,
            "HPE params: eat at 85 % of a food's heal, the emergency at 35 %, a heal over time only when none runs, 8 s between healing eats, 8 tiles");
        Trigger(); Choice(); Pending(); Emergency(); EnemyNear(); Gap(); PendingNumbers(); Craft(); ReviewFix(); EmergencyPotion();
    }

    // 검수 고침 (2026-11-25, the user): M1 no potion in R3 (fit or emergency), M2 no heal-over-time food while one runs in the
    // emergency either, M3 no food that lowers health
    static void ReviewFix()
    {
        GatherRow Potion(int heal) => new GatherRow { Kind = "eat", Key = "eat:HealingPotion", ExKey = "eat:HealingPotion", Heal = true, HealHp = heal, HungerAdd = 0, Medicine = true };
        var rows = new List<GatherRow> { Potion(90), Food("LarvaMeat", 58, true), Mine() };
        var p = new GatherScriptState(1).Decide(rows, new GatherFacts { Now = 0f, Hp = 210, MaxHp = 300, Hunger = 80, SeenCells = 100 }, P);
        Program.Check(K(rows, p) == "eat:LarvaMeat", "HPE M1: missing 90 of 300 — the potion (90, no waste) is not the step script's; the food (58) is eaten: " + K(rows, p));
        var potionOnly = new List<GatherRow> { Potion(30), Mine() };
        Program.Check(!Look(potionOnly, F(0, hp: 60)).Rule.StartsWith("R3", StringComparison.Ordinal), "HPE M1: a potion alone is not drunk by the fit rule");
        p = Look(potionOnly, F(0, hp: 10));
        Program.Check(p.Rule == StepHealRule.EmergencyPotionRule && K(potionOnly, p) == "eat:HealingPotion",
            "HPE M1 (1228-S13): at emergency low HP (10%) with no food and ready cooldown, instant healing potion is drunk: " + p.Rule + " " + K(potionOnly, p));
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
        Program.Check(p.Rule == StepHealRule.LowRule && K(rows, p) == "eat:Large" && p.Why.Contains("35% 이하라 위급") && p.Why.Contains("넘치는 25"),
            "HPE emergency: health 25, none fits (0.85 × 100 = 85 > 75) → eats anyway, the one that wastes less of the two that fill it: " + K(rows, p) + " / " + p.Why);
        p = Look(rows, F(0, hp: 36));
        Program.Check(p.Rule == "R6a-보이는대상", "HPE emergency: 36 % is no emergency and nothing fits → no eat");
        rows = new List<GatherRow> { Food("Small", 20), Food("Large", 100), Mine() };
        p = Look(rows, F(0, hp: 10));
        Program.Check(p.Rule == StepHealRule.LowRule && K(rows, p) == "eat:Large" && p.Why.Contains("음식 회복 100(넘치는 10)"),
            "HPE emergency: at 10 % the most useful heal (100 for the missing 90: 90 useful) — not the least waste (20 would fit wholly): " + p.Rule + " " + K(rows, p) + " / " + p.Why);
        p = Look(rows, F(0, hp: 36));
        Program.Check(p.Rule == StepHealRule.FitRule && K(rows, p) == "eat:Small", "HPE emergency: just above 35 % the fit rule decides — missing 64: 100 does not fit (85 > 64), 20 does → 20: " + K(rows, p));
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
        int eaten = 0; st = new GatherScriptState(1); int hp = 36;
        for (int i = 0; i < 20; i++) { p = st.Decide(rows, F(i * 2f, hp: hp), P); if (p.Rule == StepHealRule.FitRule) { eaten++; hp += 20; } }
        Program.Check(eaten == 3 && hp == 96, $"HPE gap: from 36 with a food of 20 every 8 s at most until missing < 17: {eaten} eaten, health {hp}");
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

    // 1228-S13: out-of-combat emergency instant healing potion, cooldown gates, rollback, and low_hp preservation.
    static void EmergencyPotion()
    {
        GatherRow Pot(string id, int heal, bool hot = false)
            => new GatherRow { Kind = "eat", Key = "eat:" + id, ExKey = "eat:" + id, Heal = true, HealHp = heal, HealsOverTime = hot, HungerAdd = 0, Medicine = true };
        var potOnly = new List<GatherRow> { Pot("SmallPotion", 30), Pot("BigPotion", 80), Mine() };

        // 1. Low-HP emergency (<=35%) picks max useful heal (tie-break least waste); cooldown blocks; HoT medicine excluded
        var pLow = Look(potOnly, new GatherFacts { Now = 0f, Hp = 30, MaxHp = 100, Hunger = 80, SeenCells = 100 });
        var pCool = Look(potOnly, new GatherFacts { Now = 0f, Hp = 20, MaxHp = 100, Hunger = 80, SeenCells = 100, PotionCooldownLeft = 4f });
        var hotMedOnly = new List<GatherRow> { Pot("HeartberrySoda", 40, hot: true), Mine() };
        var pHotMed = Look(hotMedOnly, new GatherFacts { Now = 0f, Hp = 20, MaxHp = 100, Hunger = 80, SeenCells = 100 });
        Program.Check(pLow.Rule == StepHealRule.EmergencyPotionRule && K(potOnly, pLow) == "eat:BigPotion"
            && !pCool.Rule.StartsWith("R3", StringComparison.Ordinal)
            && !pHotMed.Rule.StartsWith("R3", StringComparison.Ordinal),
            $"HPE S13 low-HP emergency: low={pLow.Rule}/{K(potOnly, pLow)}, coolBlocked={!pCool.Rule.StartsWith("R3", StringComparison.Ordinal)}, hotMedExcluded={!pHotMed.Rule.StartsWith("R3", StringComparison.Ordinal)}");

        // 2. Active DoT / recent hurt below PotionLine (0.8*100 - 30 = 50) drinks potion; above line or calm spares potion
        var singlePot = new List<GatherRow> { Pot("HealingPotion", 30), Mine() };
        var pDot = Look(singlePot, new GatherFacts { Now = 0f, Hp = 45, MaxHp = 100, Hunger = 80, SeenCells = 100, DotPending = 12 });
        var pHurt = Look(singlePot, new GatherFacts { Now = 0f, Hp = 45, MaxHp = 100, Hunger = 80, SeenCells = 100, HurtRecent = true });
        var pAboveLine = Look(singlePot, new GatherFacts { Now = 0f, Hp = 55, MaxHp = 100, Hunger = 80, SeenCells = 100, DotPending = 12 });
        var pCalm45 = Look(singlePot, new GatherFacts { Now = 0f, Hp = 45, MaxHp = 100, Hunger = 80, SeenCells = 100 });
        Program.Check(pDot.Rule == StepHealRule.EmergencyPotionRule && pHurt.Rule == StepHealRule.EmergencyPotionRule
            && !pAboveLine.Rule.StartsWith("R3", StringComparison.Ordinal) && !pCalm45.Rule.StartsWith("R3", StringComparison.Ordinal),
            $"HPE S13 DoT/hurt line: dot={pDot.Rule}, hurt={pHurt.Rule}, aboveLine={pAboveLine.Rule}, calm45={pCalm45.Rule}");

        // 3. hotBusy with only HoT food + instant potion -> bypasses blocked HoT food with instant emergency potion
        var hotAndPot = new List<GatherRow> { Food("LarvaMeat", 58, true), Pot("HealingPotion", 30), Mine() };
        var pHotBypass = Look(hotAndPot, new GatherFacts { Now = 0f, Hp = 20, MaxHp = 100, Hunger = 80, SeenCells = 100, HotPending = 30, HotLeft = 10f });
        Program.Check(pHotBypass.Rule == StepHealRule.EmergencyPotionRule && K(hotAndPot, pHotBypass) == "eat:HealingPotion",
            $"HPE S13 hotBusy bypass: {pHotBypass.Rule} {K(hotAndPot, pHotBypass)}");

        // 4. RollbackUnappliedEat restores LastHealEatAt/LastEatAt/LastEmergencyPotionAt and normal food gap does not block emergency potion
        var st = new GatherScriptState(2);
        var f1 = new GatherFacts { Now = 10f, Hp = 20, MaxHp = 100, Hunger = 80, SeenCells = 100 };
        var first = st.Decide(singlePot, f1, P);
        bool committed = first.Rule == StepHealRule.EmergencyPotionRule && st.LastHealEatAt == 10f && st.LastEatAt == 10f && st.LastEmergencyPotionAt == 10f;
        st.RollbackUnappliedEat("eat:OtherFood"); // mismatched key does not roll back
        bool mismatchIgnored = st.LastHealEatAt == 10f && st.LastEatAt == 10f && st.LastEmergencyPotionAt == 10f;
        st.RollbackUnappliedEat("eat:HealingPotion");
        bool rolledBack = st.LastHealEatAt < 0f && st.LastEatAt < 0f && st.LastEmergencyPotionAt < 0f;
        // Recent regular food eat (1s ago) does not block emergency potion
        st.LastHealEatAt = 10f; st.LastEatAt = 10f;
        var retry = st.Decide(singlePot, new GatherFacts { Now = 11f, Hp = 20, MaxHp = 100, Hunger = 80, SeenCells = 100 }, P);
        // Within EmergencyPotionGapSeconds (1.5s) another emergency potion is blocked
        var tooSoonPot = st.Decide(singlePot, new GatherFacts { Now = 11.8f, Hp = 20, MaxHp = 100, Hunger = 80, SeenCells = 100 }, P);
        // After a non-eat decision runs, _eatCommitted is cleared so a stale rollback cannot corrupt timestamps
        st.Decide(singlePot, new GatherFacts { Now = 12f, Hp = 80, MaxHp = 100, Hunger = 80, SeenCells = 100 }, P);
        st.RollbackUnappliedEat("eat:HealingPotion");
        bool nonEatClearsCommit = st.LastHealEatAt == 11f && st.LastEmergencyPotionAt == 11f;
        Program.Check(committed && mismatchIgnored && rolledBack && retry.Rule == StepHealRule.EmergencyPotionRule && tooSoonPot.Rule != StepHealRule.EmergencyPotionRule && nonEatClearsCommit,
            $"HPE S13 rollback & emergency potion gap: committed={committed}, mismatchIgnored={mismatchIgnored}, rolledBack={rolledBack}, afterFood={retry.Rule}, tooSoon={tooSoonPot.Rule}, nonEatClears={nonEatClearsCommit}");

        // 5. LowHpFoods still counts potion-only bag as 0 healing foods (pol.low-hp-llm-decides preserved)
        int foodCnt = LowHpFoods.Count(new[] { new CombatFood { Id = "HealingPotion", Heal = 30, Medicine = true } }, out int potCnt);
        Program.Check(foodCnt == 0 && potCnt == 1, $"HPE S13 LowHpFoods preserved: foods={foodCnt}, potions={potCnt}");

        // 5b. Cross-area non-combat recent eat settle guard (0.5s): blocks regular food right after another area's eat, still allows instant emergency potion
        {
            var freshFood = new GatherScriptState(51);
            var foodAndWait = new List<GatherRow> { new GatherRow { Kind = "eat", Key = "eat:Berry", ExKey = "eat:Berry", Heal = true, HealHp = 20, HungerAdd = 10 }, new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" } };
            var blockedR3 = freshFood.Decide(foodAndWait, new GatherFacts { Now = 10f, Hp = 75, MaxHp = 100, Hunger = 80, SeenCells = 100, LastAteAgo = 0.1f }, P);
            var blockedR4 = new GatherScriptState(52).Decide(foodAndWait, new GatherFacts { Now = 10f, Hp = 100, MaxHp = 100, Hunger = 15, SeenCells = 100, LastAteAgo = 0.1f }, P);
            var allowedPotAfterFood = new GatherScriptState(53).Decide(singlePot, new GatherFacts { Now = 10f, Hp = 20, MaxHp = 100, Hunger = 80, SeenCells = 100, LastAteAgo = 0.1f, LastInstantPotionAteAgo = -1f }, P);
            var blockedPotAfterPot = new GatherScriptState(54).Decide(singlePot, new GatherFacts { Now = 10f, Hp = 20, MaxHp = 100, Hunger = 80, SeenCells = 100, LastAteAgo = 0.1f, LastInstantPotionAteAgo = 0.1f }, P);
            Program.Check(blockedR3.Rule != StepHealRule.FitRule && blockedR4.Rule != "R4-배고파먹음"
                && allowedPotAfterFood.Rule == StepHealRule.EmergencyPotionRule && blockedPotAfterPot.Rule != StepHealRule.EmergencyPotionRule,
                $"HPE S13 cross-area eat settle guard: R3={blockedR3.Rule}, R4={blockedR4.Rule}, potAfterFood={allowedPotAfterFood.Rule}, potAfterPot={blockedPotAfterPot.Rule}");
        }

        // 6. Wiring checks for Kit, EatStale, EatSkill, Vitals delegation, StepFoodFill, ClearUnappliedCommit, DropHeld, StepPick, NoneScript, CraftScript, QuietEat
        string Read(string f) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f));
        string kit = Read("AICombatScriptSkill.Kit.cs");
        string act = Read("AIActions.cs");
        string cmb = Read("AICombat.cs");
        string vf = Read("AIVitals.Facts.cs");
        string stp = Read("AIBrain.StepScript.cs");
        string mot = Read("AIBrain.Loop.Motion.cs");
        string pk = Read("AIBrain.StepPick.cs");
        string ns = Read("AIBrain.NoneScript.cs");
        string cs = Read("AIBrain.CraftScript.cs");
        string cb = Read("AIBrain.CombatScript.cs");
        Program.Check(kit.Contains("AICombatArms.HealingPotionCooldownLeft(server, player) > 0f") && kit.Contains("list.RemoveAll(x => StepHealRule.IsMedicine(x.Id) && !x.HealsOverTime);")
            && vf.Contains("=> AICombatArms.HealingPotionCooldownLeft(server, player);")
            && act.Contains("AIVitals.IsInstantHealingPotionOnCooldown(server, player, c.itemId, c.itemVariation, out float cd)")
            && cmb.Contains("public bool FailedByCooldown { get; private set; }") && cmb.Contains("public bool Consumed => _ateAt > 0f;") && cmb.Contains("FailedByCooldown = true;")
            && cmb.Contains("AIVitals.ScheduleEatHealthCheck(_id, _hpBefore, _enemyNear, FoodHurts(server, _id, _variation), now);")
            && cmb.Contains("PumpDeferredEatHealth(server, player, h.health, now);")
            && vf.Contains("private static void PumpDeferredEatHealth(World server, Entity player, int curHp, float now)")
            && stp.Contains("AIVitals.MaxActiveDotValue(server.EntityManager, player)") && stp.Contains("RecentHurtNow(f.Now)") && stp.Contains("AIVitals.HealingPotionCooldownLeft(server, player)")
            && stp.Contains("f.LastAteAgo = AIVitals.LastAteAgo(f.Now);") && stp.Contains("f.LastInstantPotionAteAgo = AIVitals.LastInstantPotionAteAgo(f.Now);")
            && stp.Contains("if (pick?.kind == \"eat\") st.RollbackUnappliedEat(pick.key);")
            && mot.Contains("StepScriptRollbackHeldEat(_held);")
            && pk.Contains("if (c != null && c.kind == \"eat\") St.RollbackUnappliedEat(c.key);") && pk.Contains("stale.Contains(\"재사용 대기 중\")")
            && ns.Contains("if (!es.Consumed) run.St?.RollbackUnappliedEat(s.Key);")
            && cs.Contains("if (!rEs.Consumed) rrun.ReflexSt?.RollbackUnappliedEat(s.Key);")
            && cb.Contains("foods.RemoveAll(x => StepHealRule.IsMedicine(x.Id) && !x.HealsOverTime);"),
            "HPE S13 wiring: single-source cooldown delegation, BuildEatFacts/QuietEat/EatStale/EatSkill.Start guards, Consumed/held/reflex rollback without 45s FailRest");
    }
}
