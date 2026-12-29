// RP — unit & static-guard tests for combat/non-combat retreat & potion parameters, 2-layer policy store, and protocol parsing.
using System;
using System.Collections.Generic;
using System.IO;

public static class RetreatPolicyTests
{
    public static void Run()
    {
        RP1_ResolveMergeDefaultAndReportFormat();
        RP2_HpPctZeroExplicitAndNonRegression();
        RP3_HitsMatrix();
        RP4_PotionPctZeroAndExplicit();
        RP5_MinPotionsAndHeldLeaveSafety();
        RP6_AllyDownAndTracker();
        RP7_FixedInvariantsUnderZeroFlee();
        RP8_StoreStateMachineProtocolAndReport();
        RP9_StaticGuards();
    }

    static CombatScriptParams ParamsOf(CombatRetreatPolicy pol)
        => CombatScriptParams.Default.CloneWithRetreat(in pol);

    static void RP1_ResolveMergeDefaultAndReportFormat()
    {
        var deep = new CombatRetreatPatch { HpPct = 55, Hits = 3, PotionPct = 50, MinPotions = 1 };
        var surf = new CombatRetreatPatch { HpPct = 30, Hits = 2, MinPotions = 0 };
        var eff = CombatRetreatPolicy.Resolve(in deep, in surf);
        Program.Check(eff.HasExplicitHpPct && eff.HpPct == 30 && eff.Hits == 2 && eff.PotionPct == 50 && eff.MinPotions == 0 && eff.AllyDown == 0,
            "RP-1 Resolve: surface overrides specified keys while unspecified deep keys carry through");

        var defEmpty = CombatRetreatPolicy.Resolve(default(CombatRetreatPatch), default(CombatRetreatPatch));
        var defNorm = CombatRetreatPolicy.Resolve(new CombatRetreatPatch { Hits = 2, MinPotions = 0, AllyDown = 0 }, default(CombatRetreatPatch));
        var explicit35 = CombatRetreatPolicy.Resolve(new CombatRetreatPatch { HpPct = 35 }, default(CombatRetreatPatch));
        Program.Check(defEmpty.IsEffectivelyDefault && defNorm.IsEffectivelyDefault && !explicit35.IsEffectivelyDefault,
            "RP-1 IsEffectivelyDefault: empty/default-equivalent patches are default, while explicit hp_pct=35 is non-default");

        var store = new RetreatPolicyStore();
        Program.Check(ReferenceEquals(store.CombatParams, CombatScriptParams.Default)
            && ReferenceEquals(store.ApplyToParams(CombatScriptParams.Orbit), CombatScriptParams.Orbit)
            && ReferenceEquals(store.StepParams, RetreatPolicyStore.DefaultStepParamsShared)
            && ReferenceEquals(store.FightSpotParams, FightSpotParams.Default)
            && store.ReportLine == "",
            "RP-1 Store default identity: returns canonical Default/Orbit/Step/FightSpot references and empty report line");

        var deepOnlyEff = CombatRetreatPolicy.Resolve(in deep, default(CombatRetreatPatch));
        string lineDeep = AICombatRetreatPolicy.FormatReportLine(in deep, default(CombatRetreatPatch), in deepOnlyEff);
        string lineSurfOnly = AICombatRetreatPolicy.FormatReportLine(default(CombatRetreatPatch), new CombatRetreatPatch { HpPct = 55, PotionPct = 50 },
            CombatRetreatPolicy.Resolve(default(CombatRetreatPatch), new CombatRetreatPatch { HpPct = 55, PotionPct = 50 }));
        string lineBoth = AICombatRetreatPolicy.FormatReportLine(in deep, in surf, in eff);
        string lineDefault = AICombatRetreatPolicy.FormatReportLine(default(CombatRetreatPatch), default(CombatRetreatPatch), in defEmpty);

        Program.Check(lineDefault == ""
            && lineDeep.StartsWith("hp_pct=55, hits=3, potion_pct=50, min_potions=1 (심층 고정", StringComparison.Ordinal)
            && lineSurfOnly.StartsWith("hp_pct=55, potion_pct=50 (목표 임시", StringComparison.Ordinal)
            && lineBoth.Contains("심층 고정 hp_pct=55, hits=3, potion_pct=50, min_potions=1")
            && lineBoth.Contains("목표 임시 hp_pct=30, hits=2, min_potions=0"),
            "RP-1 FormatReportLine: empty on default and exact 3 non-default formats (deep, surface, deep+surface)");
    }

    static void RP2_HpPctZeroExplicitAndNonRegression()
    {
        // hp_pct = 0
        var pol0 = new CombatRetreatPolicy(true, 0, 2, null, 0, 0);
        var p0 = ParamsOf(pol0);
        var bossLow = new BossFrameIn { HpFrac = 0.05f, HasEmergencyRecovery = false, ConsecutiveDowns = 0 };
        var bossDowns = new BossFrameIn { HpFrac = 0.80f, HasEmergencyRecovery = true, ConsecutiveDowns = AICombatBoss.GiveUpDowns };
        Program.Check(!AICombatBoss.ShouldGiveUp(in bossLow, p0, out _) && AICombatBoss.ShouldGiveUp(in bossDowns, p0, out _),
            "RP-2 hp_pct=0: disables boss HP give-up while preserving consecutive-downs give-up");

        var gp0 = new GatherScriptParams();
        pol0.ApplyToStepParams(gp0);
        var gs0 = new GatherScriptState(1u);
        var rows0 = new List<GatherRow>
        {
            new GatherRow { Kind = "retreat", Key = "retreat:0,0", ExKey = "retreat:0,0", Dist = 5f },
            new GatherRow { Kind = "mine", Key = "mine:2,0", ExKey = "mine:2,0", Progress = true, Dist = 2f, X = 2, HasPos = true, Walk = 2 },
        };
        var f0 = new GatherFacts { Now = 10f, Hp = 10, MaxHp = 100, EnemyDist = 5f, EnemyDistWay = 5f, OneHitNear = false };
        var pick0 = gs0.Decide(rows0, f0, gp0);
        Program.Check(!gs0.Careful && !StepScriptState.IsRetreatRule(pick0.Rule) && !gp0.HitsFleeOff,
            "RP-2 hp_pct=0: disables non-combat R1 Careful retreat while keeping HitsFleeOff=false when hits=2");

        var pol00 = new CombatRetreatPolicy(true, 0, 0, null, 0, 0);
        var sp00 = new StepScriptParams();
        pol00.ApplyToStepParams(sp00);
        Program.Check(sp00.FleeHpStart < 0f && sp00.HitsFleeOff,
            "RP-2 hp_pct=0 & hits=0: sets both FleeHpStart<0 and HitsFleeOff=true for OneHitNear suppression");

        var genLow0 = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 4, HitsToKill = 4, HasHpFrac = true, HpFrac = 0.05f }, p0);
        Program.Check(!genLow0.Decided, "RP-2 hp_pct=0: general combat does not trigger hp-pct-flee");

        // hp_pct omitted (default non-regression) vs hp_pct = 55
        var genOmitted = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 4, HitsToKill = 4, HasHpFrac = true, HpFrac = 0.20f }, CombatScriptParams.Default);
        var pol55 = new CombatRetreatPolicy(true, 55, 2, null, 0, 0);
        var p55 = ParamsOf(pol55);
        var gen55Flee = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 4, HitsToKill = 4, HasHpFrac = true, HpFrac = 0.50f, HasReadyInstantPotion = false }, p55);
        var gen55HasPot = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 4, HitsToKill = 4, HasHpFrac = true, HpFrac = 0.50f, HasReadyInstantPotion = true }, p55);
        var gen55Settle = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 4, HitsToKill = 4, HasHpFrac = true, HpFrac = 0.50f, InPotionSettle = true }, p55);
        var esc55Flee = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 4, WorstHitsICanTake = 4, SumHitsToKill = 4, HasHpFrac = true, HpFrac = 0.54f }, p55);
        var boss55Flee = new BossFrameIn { HpFrac = 0.50f, HasEmergencyRecovery = false };
        var boss55Hold = new BossFrameIn { HpFrac = 0.50f, HasEmergencyRecovery = true };
        var boss55Above = new BossFrameIn { HpFrac = 0.60f, HasEmergencyRecovery = false };
        Program.Check(!genOmitted.Decided
            && gen55Flee.Decided && !gen55Flee.Fight && gen55Flee.Rule == "hp-pct-flee"
            && !gen55HasPot.Decided && !gen55Settle.Decided
            && esc55Flee.Decided && !esc55Flee.Fight && esc55Flee.Rule == "hp-pct-flee"
            && AICombatBoss.ShouldGiveUp(in boss55Flee, p55, out _)
            && !AICombatBoss.ShouldGiveUp(in boss55Hold, p55, out _)
            && !AICombatBoss.ShouldGiveUp(in boss55Above, p55, out _),
            "RP-2 hp_pct=55 vs omitted: general HP% flee triggers only on explicit hp_pct without ready potion/settle; boss threshold follows 55%");

        // hp_pct = 55 & 95 R1 + FightSpotParams + AIWayMemory.EvalGate
        var sp55 = new StepScriptParams();
        var fp55 = new FightSpotParams();
        pol55.ApplyToStepParams(sp55);
        pol55.ApplyToFightSpotParams(fp55);
        bool gate55Low = AIWayMemory.EvalGate(65, 100, 0f, false, false, sp55, fp55);
        bool gate55High = AIWayMemory.EvalGate(85, 100, 0f, false, false, sp55, fp55);

        var pol95 = new CombatRetreatPolicy(true, 95, 2, null, 0, 0);
        var sp95 = new StepScriptParams();
        var fp95 = new FightSpotParams();
        pol95.ApplyToStepParams(sp95);
        pol95.ApplyToFightSpotParams(fp95);
        bool gate95Low = AIWayMemory.EvalGate(96, 100, 0f, false, false, sp95, fp95);
        bool gate95Full = AIWayMemory.EvalGate(100, 100, 0f, false, false, sp95, fp95);
        Program.Check(Math.Abs(sp55.FleeHpStart - 0.55f) < 1e-4f && Math.Abs(sp55.FleeHpEnd - 0.70f) < 1e-4f
            && Math.Abs(fp55.GateHpLow - 0.70f) < 1e-4f && Math.Abs(fp55.GateHp - 0.80f) < 1e-4f
            && !gate55Low && gate55High
            && Math.Abs(sp95.FleeHpStart - 0.95f) < 1e-4f && Math.Abs(sp95.FleeHpEnd - 0.99f) < 1e-4f
            && Math.Abs(fp95.GateHpLow - 0.99f) < 1e-4f && Math.Abs(fp95.GateHp - 0.99f) < 1e-4f
            && !gate95Low && gate95Full,
            "RP-2 R1 & FightSpotParams: hp_pct=55/95 update FleeHpStart/FleeHpEnd (capped at 0.99 for 4%p gap) and EvalGate");
    }

    static void RP3_HitsMatrix()
    {
        // hits = 0
        var p0 = ParamsOf(new CombatRetreatPolicy(false, 35, 0, null, 0, 0));
        var eOneHit0 = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, HitsToKill = 6, Avoid = CombatAvoid.Avoidable }, p0);
        var eRec0 = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 2, MaxHpHitsICanTake = 4, HpRatio = 0.5f, RecoveryWait = true }, p0);
        var eGuard0 = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, OnlyOthers = true, HitsICanTake = 1, Avoid = CombatAvoid.Avoidable }, p0);
        var iUnav0 = AICombatDecide.InterimRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, Avoid = CombatAvoid.Unavoidable }, p0);
        var escNewFoe0 = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 5, WorstHitsICanTake = 1, SumHitsToKill = 5, HasEngageClock = true, EngageElapsed = 1f, NewFoeOneHitDown = true }, p0);
        var escOne0 = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 5, WorstHitsICanTake = 1, SumHitsToKill = 5 }, p0);
        var escOverlap0 = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 2, OthersIn = true, TargetHitsToKill = 5, WorstHitsICanTake = 2, SumHitsToKill = 8, OverlapFatal = true }, p0);
        var escExit0 = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 2, OthersIn = true, TargetHitsToKill = 5, WorstHitsICanTake = 2, SumHitsToKill = 8, ExitClosing = true }, p0);
        var escReopen0 = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 5, WorstHitsICanTake = 2, SumHitsToKill = 5, DangerReopened = true }, p0);
        var escLow0 = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 5, WorstHitsICanTake = 2, SumHitsToKill = 5, HasEngageClock = true, EngageElapsed = 15f }, p0);
        var held0 = AICombatDecide.HeldLeave(1, 5, p0);
        Program.Check(p0.Retreat.HitsFleeOff
            && AICombatDecide.RecoveryAllows(1, 1, 0.1f, p0)
            && !AICombatDecide.IsUnwinnableFlee(1, false, p0)
            && !AICombatDecide.GuardHelpStop(1, 20f, p0)
            && !eOneHit0.Decided && !eRec0.Decided && (eGuard0.Fight || !eGuard0.Decided)
            && iUnav0.Fight
            && !escNewFoe0.Decided && !escOne0.Decided && !escOverlap0.Decided && !escExit0.Decided && !escReopen0.Decided && !escLow0.Decided
            && !held0.Decided,
            "RP-3 hits=0: disables all hits/damage flee rules, RecoveryAllows=true, IsUnwinnableFlee=false, GuardHelpStop=false");

        // hits = 1
        var p1 = ParamsOf(new CombatRetreatPolicy(false, 35, 1, null, 0, 0));
        var esc2At15s = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 5, WorstHitsICanTake = 2, SumHitsToKill = 5, HasEngageClock = true, EngageElapsed = 15f }, p1);
        var esc1At1s = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 5, WorstHitsICanTake = 1, SumHitsToKill = 5, HasEngageClock = true, EngageElapsed = 1f }, p1);
        var escOverlap1 = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 2, OthersIn = true, TargetHitsToKill = 5, WorstHitsICanTake = 2, SumHitsToKill = 8, OverlapFatal = true }, p1);
        Program.Check(p1.EscapeMaxHitsToLeave == 1 && p1.UnavoidableLeaveMaxHitsICanTake == 1
            && !esc2At15s.Decided
            && esc1At1s.Decided && !esc1At1s.Fight && esc1At1s.Rule == "one-hit-down"
            && escOverlap1.Decided && !escOverlap1.Fight && escOverlap1.Rule == "overlap-fatal",
            "RP-3 hits=1: disables 2-hit 10s escape while keeping 1-hit-down and overlap-fatal");

        // hits = 2 matches Default
        var p2 = ParamsOf(new CombatRetreatPolicy(false, 35, 2, null, 0, 0));
        var def = CombatScriptParams.Default;
        Program.Check(p2.EscapeMaxHitsToLeave == def.EscapeMaxHitsToLeave
            && Math.Abs(p2.MinEngageSeconds - def.MinEngageSeconds) < 1e-4f
            && p2.RecoveryMinHitsICanTake == def.RecoveryMinHitsICanTake
            && p2.GuardMinHitsICanTake == def.GuardMinHitsICanTake
            && p2.UnavoidableLeaveMaxHitsICanTake == def.UnavoidableLeaveMaxHitsICanTake,
            "RP-3 hits=2: identical numeric thresholds to CombatScriptParams.Default");

        // hits = 3 & hits = 4
        var p3 = ParamsOf(new CombatRetreatPolicy(false, 35, 3, null, 0, 0));
        var p4 = ParamsOf(new CombatRetreatPolicy(false, 35, 4, null, 0, 0));
        var esc3At3s = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 5, WorstHitsICanTake = 3, SumHitsToKill = 5, HasEngageClock = true, EngageElapsed = 3.1f }, p3);
        var esc4At3s = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 5, WorstHitsICanTake = 4, SumHitsToKill = 5, HasEngageClock = true, EngageElapsed = 3.1f }, p4);
        Program.Check(p3.EscapeMaxHitsToLeave == 3 && Math.Abs(p3.MinEngageSeconds - 3.0f) < 1e-4f && p3.RecoveryMinHitsICanTake == 4 && p3.GuardMinHitsICanTake == 4 && p3.UnavoidableLeaveMaxHitsICanTake == 4
            && p4.EscapeMaxHitsToLeave == 4 && Math.Abs(p4.MinEngageSeconds - 3.0f) < 1e-4f && p4.RecoveryMinHitsICanTake == 5 && p4.GuardMinHitsICanTake == 5 && p4.UnavoidableLeaveMaxHitsICanTake == 5
            && esc3At3s.Decided && !esc3At3s.Fight && esc3At3s.Rule == "low-hits-escape"
            && esc4At3s.Decided && !esc4At3s.Fight && esc4At3s.Rule == "low-hits-escape",
            "RP-3 hits=3/4: sets EscapeMaxHits=3/4, MinEngage=3s, RecoveryMinHits=4/5, GuardMinHits=4/5, Unavoidable=4/5 and triggers low-hits-escape");
    }

    static void RP4_PotionPctZeroAndExplicit()
    {
        var foodsPotionOnly = new List<CombatFood>
        {
            new CombatFood { Slot = 0, Id = "HealingPotion", Heal = 80, Medicine = true, HealsOverTime = false, Amount = 3 },
        };
        var foodsMixed = new List<CombatFood>
        {
            new CombatFood { Slot = 0, Id = "GreaterHealingPotion", Heal = 150, Medicine = true, HealsOverTime = false, Amount = 2 },
            new CombatFood { Slot = 1, Id = "HealingPotion", Heal = 80, Medicine = true, HealsOverTime = false, Amount = 3 },
            new CombatFood { Slot = 2, Id = "HeartBerry", Heal = 30, Medicine = false, HealsOverTime = true, Amount = 5 },
        };

        // potion_pct = 0 blocks normal potion, rescue potion, non-combat emergency potion, and boss HasEmergencyRecovery
        var pOff = ParamsOf(new CombatRetreatPolicy(false, 35, 2, 0, 0, 0));
        int combatNormalOff = AICombatDecide.PickFoodOrPotion(foodsPotionOnly, 50, 200, 150, pOff, out string whyOff, null, oneHit: 80, dotPending: 60);
        int combatFoodStillWorks = AICombatDecide.PickFoodOrPotion(foodsMixed, 100, 200, 100, pOff, out _, null, oneHit: 30, dotPending: 0);
        var stepRows = new List<StepRow>
        {
            new StepRow { Kind = "eat", Key = "eat:0", Heal = true, HealHp = 80, Medicine = true, HealsOverTime = false },
        };
        int stepEmergOff = StepHealRule.PickEmergencyPotion(stepRows, _ => true, 30, 200, 0.15f, 40, true, 0f, 0.30f, out _, out _, potionPct: 0);
        bool bossRecOff = AICombatBoss.HasReadyInstantPotionAtHp(foodsPotionOnly, 70, 200, pOff, 0f);
        Program.Check(combatNormalOff == -1 && whyOff.Contains("potion_pct=0")
            && combatFoodStillWorks == 2
            && stepEmergOff == -1
            && !bossRecOff,
            "RP-4 potion_pct=0: blocks combat normal/rescue potion, StepHealRule.PickEmergencyPotion, and boss HasReadyInstantPotionAtHp while keeping normal food");

        // potion_pct = 75 relaxes waste cap and picks min-waste instant potion; explicit potion_pct blocks rescue above threshold; HoT drink unaffected by potion_pct=0
        var p75 = ParamsOf(new CombatRetreatPolicy(false, 35, 2, 75, 0, 0));
        int defNoDrink = AICombatDecide.PickFoodOrPotion(foodsMixed, 140, 200, 60, CombatScriptParams.Default, out _);
        int pct75Drink = AICombatDecide.PickFoodOrPotion(foodsMixed, 140, 200, 60, p75, out string why75);
        int pct75Above = AICombatDecide.PickFoodOrPotion(foodsPotionOnly, 160, 200, 40, p75, out _);
        var p40 = ParamsOf(new CombatRetreatPolicy(false, 35, 2, 40, 0, 0));
        int pct40RescueBlocked = AICombatDecide.PickFoodOrPotion(foodsPotionOnly, 100, 200, 100, p40, out _, null, oneHit: 120, dotPending: 0);
        var foodsHotDrink = new List<CombatFood>
        {
            new CombatFood { Slot = 0, Id = "HeartberrySoda", Heal = 60, Medicine = true, HealsOverTime = true, Amount = 2 },
        };
        int hotDrinkUnderPot0 = AICombatDecide.PickFoodOrPotion(foodsHotDrink, 80, 200, 120, pOff, out _);
        var pHp55NoPotPct = ParamsOf(new CombatRetreatPolicy(true, 55, 2, null, 0, 0));
        bool readyAt110 = AICombatBoss.HasReadyInstantPotionAtHp(foodsPotionOnly, 110, 200, pHp55NoPotPct, 0f);
        bool readyAt190 = AICombatBoss.HasReadyInstantPotionAtHp(foodsPotionOnly, 190, 200, pHp55NoPotPct, 0f);
        bool readyAt70 = AICombatBoss.HasReadyInstantPotionAtHp(foodsPotionOnly, 70, 200, pHp55NoPotPct, 0f);
        Program.Check(defNoDrink == 2
            && pct75Drink == 1 && why75.Contains("75%")
            && pct75Above == -1
            && pct40RescueBlocked == -1
            && hotDrinkUnderPot0 == 0
            && !readyAt110 && !readyAt190 && readyAt70,
            "RP-4 potion_pct=75/40/0: explicit pct blocks rescue above line, HoT drink ignores potion_pct=0, HasReadyInstantPotionAtHp eliminates hp_pct/potion_pct deadzone");

        // Settle split (boss 0.5s vs min_potions 1.5s) + BeginFight reset + NoneScriptParams.For propagation
        var stSettle = new CombatScriptState(1u);
        stSettle.InstantPotionEating = true;
        stSettle.LastInstantPotionAteAt = 10.0f;
        bool bothAt102 = stSettle.IsInBossPotionSettle(10.2f, 0.5f) && stSettle.IsInPotionSettle(10.2f);
        stSettle.InstantPotionEating = false;
        bool splitAt108 = !stSettle.IsInBossPotionSettle(10.8f, 0.5f) && stSettle.IsInPotionSettle(10.8f);
        stSettle.InstantPotionEating = true;
        stSettle.BeginFight(2, 12.0f);
        bool clearedOnBegin = !stSettle.InstantPotionEating && !stSettle.IsInPotionSettle(12.0f);
        var stepOff = new StepScriptParams();
        new CombatRetreatPolicy(true, 0, 0, 0, 0, 0).ApplyToStepParams(stepOff);
        var noneP = NoneScriptParams.For(stepOff);
        Program.Check(bothAt102 && splitAt108 && clearedOnBegin
            && noneP.FleeHpStart < 0f && noneP.HitsFleeOff && noneP.PotionPct == 0,
            "RP-4 settle & NoneScript: boss settle 0.5s vs min_potions 1.5s split, BeginFight clears InstantPotionEating, NoneScriptParams.For propagates retreat params");
    }

    static void RP5_MinPotionsAndHeldLeaveSafety()
    {
        var pMin2 = ParamsOf(new CombatRetreatPolicy(false, 35, 2, null, 2, 0));

        // Preemptive retreat at 1 potion (< 2)
        var bossShort = new BossFrameIn { HpFrac = 0.90f, HasEmergencyRecovery = true, HasPotionCount = true, InstantPotionsLeft = 1, InPotionSettle = false };
        var bossSettle = bossShort; bossSettle.InPotionSettle = true;
        var bossOk = bossShort; bossOk.InstantPotionsLeft = 2;

        var engShort = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 5, HitsToKill = 4, HasPotionCount = true, InstantPotionsLeft = 1 }, pMin2);
        var escShort = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 4, WorstHitsICanTake = 5, SumHitsToKill = 4, HasPotionCount = true, InstantPotionsLeft = 1 }, pMin2);
        var ghShort = AICombatDecide.GuardHelpStop(new GuardHelpStopFacts { WorstHitsICanTake = 5, HasPotionCount = true, InstantPotionsLeft = 1 }, pMin2, out _);

        // Suppressions: InPotionSettle, BaseFight, 1-swing finish, CannotFlee, Pursued
        var engSettle = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 5, HitsToKill = 4, HasPotionCount = true, InstantPotionsLeft = 1, InPotionSettle = true }, pMin2);
        var escSettle = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 4, WorstHitsICanTake = 5, SumHitsToKill = 4, HasPotionCount = true, InstantPotionsLeft = 1, InPotionSettle = true }, pMin2);
        var ghSettle = AICombatDecide.GuardHelpStop(new GuardHelpStopFacts { WorstHitsICanTake = 5, HasPotionCount = true, InstantPotionsLeft = 1, InPotionSettle = true }, pMin2, out _);
        var engBase = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, BaseFight = true, HitsICanTake = 5, HitsToKill = 4, HasPotionCount = true, InstantPotionsLeft = 0 }, pMin2);
        var escBase = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, BaseFight = true, TargetHitsToKill = 4, WorstHitsICanTake = 5, SumHitsToKill = 4, HasPotionCount = true, InstantPotionsLeft = 0 }, pMin2);
        var ghBase = AICombatDecide.GuardHelpStop(new GuardHelpStopFacts { WorstHitsICanTake = 5, BaseFight = true, HasPotionCount = true, InstantPotionsLeft = 0 }, pMin2, out _);
        var engOneSwing = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 5, HitsToKill = 1, HasPotionCount = true, InstantPotionsLeft = 0 }, pMin2);
        var escOneSwing = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 1, WorstHitsICanTake = 5, SumHitsToKill = 1, HasPotionCount = true, InstantPotionsLeft = 0 }, pMin2);
        var engCannot = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, CannotFlee = true, HitsICanTake = 5, HitsToKill = 4, HasPotionCount = true, InstantPotionsLeft = 0 }, pMin2);
        var escPursued = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, Pursued = true, TargetHitsToKill = 4, WorstHitsICanTake = 5, SumHitsToKill = 4, HasPotionCount = true, InstantPotionsLeft = 0 }, pMin2);

        // HeldLeave must NOT allow min_potions to hijack one-hit-down
        var heldOneHit = AICombatDecide.HeldLeave(1, 5, pMin2);
        var heldSafe = AICombatDecide.HeldLeave(5, 5, pMin2);

        Program.Check(AICombatBoss.ShouldGiveUp(in bossShort, pMin2, out _)
            && !AICombatBoss.ShouldGiveUp(in bossSettle, pMin2, out _)
            && !AICombatBoss.ShouldGiveUp(in bossOk, pMin2, out _)
            && engShort.Decided && !engShort.Fight && engShort.Rule == "min-potions-flee"
            && escShort.Decided && !escShort.Fight && escShort.Rule == "min-potions-flee"
            && ghShort
            && !engSettle.Decided && !escSettle.Decided && !ghSettle
            && engBase.Fight && !escBase.Decided && !ghBase
            && engOneSwing.Fight && escOneSwing.Fight
            && engCannot.Fight && escPursued.Fight
            && heldOneHit.Decided && !heldOneHit.Fight && heldOneHit.Rule == "one-hit-down"
            && !heldSafe.Decided,
            "RP-5 min_potions=2: preemptive retreat in boss/general/GuardOnly, suppressed by settle/base/1-swing/cannot-flee/pursued, never hijacks HeldLeave");
    }

    static void RP6_AllyDownAndTracker()
    {
        var tracker = new CombatAllyDownTracker();
        int c0 = tracker.Observe(1, 10.0f, new[] { (10, false), (11, true), (12, true), (13, true) });
        int c1 = tracker.Observe(1, 10.5f, new[] { (10, false), (11, false), (12, true), (13, true) });
        int c1Revived = tracker.Observe(1, 11.0f, new[] { (10, false), (11, true), (12, true), (13, true) });
        int c3 = tracker.Observe(1, 11.5f, new[] { (10, false), (11, true), (12, false), (13, false) });
        int cNewFight = tracker.Observe(2, 12.0f, new[] { (10, true), (11, true), (12, true), (13, true) });
        Program.Check(c0 == 0 && c1 == 1 && c1Revived == 1 && c3 == 3 && cNewFight == 0,
            "RP-6 CombatAllyDownTracker: excludes pre-dead allies, accumulates mid-fight downs through revive, resets on new fight");

        var pAlly1 = ParamsOf(new CombatRetreatPolicy(false, 35, 2, null, 0, 1));
        var pAlly3 = ParamsOf(new CombatRetreatPolicy(false, 35, 2, null, 0, 3));

        var bossD1 = new BossFrameIn { HpFrac = 0.90f, HasEmergencyRecovery = true, DownedAllies = 1 };
        var bossD2 = new BossFrameIn { HpFrac = 0.90f, HasEmergencyRecovery = true, DownedAllies = 2 };
        var bossD3 = new BossFrameIn { HpFrac = 0.90f, HasEmergencyRecovery = true, DownedAllies = 3 };

        var engA1 = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 5, HitsToKill = 4, DownedAllies = 1 }, pAlly1);
        var escA3Low = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 4, WorstHitsICanTake = 5, SumHitsToKill = 4, DownedAllies = 2 }, pAlly3);
        var escA3Hit = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 4, WorstHitsICanTake = 5, SumHitsToKill = 4, DownedAllies = 3 }, pAlly3);
        bool ghA1 = AICombatDecide.GuardHelpStop(new GuardHelpStopFacts { WorstHitsICanTake = 5, DownedAllies = 1 }, pAlly1, out _);
        bool ghA3Low = AICombatDecide.GuardHelpStop(new GuardHelpStopFacts { WorstHitsICanTake = 5, DownedAllies = 2 }, pAlly3, out _);
        bool ghA3Hit = AICombatDecide.GuardHelpStop(new GuardHelpStopFacts { WorstHitsICanTake = 5, DownedAllies = 3 }, pAlly3, out _);

        Program.Check(AICombatBoss.ShouldGiveUp(in bossD1, pAlly1, out _)
            && !AICombatBoss.ShouldGiveUp(in bossD2, pAlly3, out _)
            && AICombatBoss.ShouldGiveUp(in bossD3, pAlly3, out _)
            && engA1.Decided && !engA1.Fight && engA1.Rule == "ally-down-retreat"
            && !escA3Low.Decided
            && escA3Hit.Decided && !escA3Hit.Fight && escA3Hit.Rule == "ally-down-retreat"
            && ghA1 && !ghA3Low && ghA3Hit,
            "RP-6 ally_down=1 & ally_down=3: dynamic count with no hardcoded cap across boss/general/GuardOnly");
    }

    static void RP7_FixedInvariantsUnderZeroFlee()
    {
        var pZero = ParamsOf(new CombatRetreatPolicy(true, 0, 0, 0, 0, 0));

        var baseEng = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = false, BaseFight = true, HitsICanTake = 1, HitsToKill = 5 }, pZero);
        var baseEsc = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, BaseFight = true, WorstHitsICanTake = 1, TargetHitsToKill = 5, SumHitsToKill = 5 }, pZero);
        var noWeap = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = false, OtherArms = false, HitsICanTake = 5, HitsToKill = 4 }, pZero);
        var broken = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, WeaponBroken = true, OtherWeapon = false, TargetHitsToKill = 4, WorstHitsICanTake = 5, SumHitsToKill = 4 }, pZero);
        var noDmgEng = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, NoDamage = true, HitsICanTake = 5, HitsToKill = 4 }, pZero);
        var noDmgBaseEsc = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, BaseFight = true, NoDamage = true, TargetHitsToKill = 4, WorstHitsICanTake = 5, SumHitsToKill = 4 }, pZero);
        var bossDisallow = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, Boss = true, BossAllowed = false, HitsICanTake = 5, HitsToKill = 4 }, pZero);
        var cannotEng = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, CannotFlee = true, HitsICanTake = 1, HitsToKill = 4 }, pZero);
        var cannotEsc = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, CannotFlee = true, TargetHitsToKill = 4, WorstHitsICanTake = 1, SumHitsToKill = 4 }, pZero);

        Program.Check(baseEng.Fight && baseEng.Rule == "base-fight" && !baseEsc.Decided
            && noWeap.Decided && !noWeap.Fight && noWeap.Rule == "no-weapon"
            && broken.Decided && !broken.Fight && broken.Rule == "weapon-broken"
            && noDmgEng.Decided && !noDmgEng.Fight && noDmgEng.Rule == "no-damage"
            && noDmgBaseEsc.Decided && !noDmgBaseEsc.Fight && noDmgBaseEsc.Rule == "no-damage"
            && bossDisallow.Decided && !bossDisallow.Fight && bossDisallow.Rule == "boss"
            && cannotEng.Fight && cannotEng.Rule == "cannot-flee"
            && cannotEsc.Fight && cannotEsc.Rule == "cannot-flee",
            "RP-7 fixed invariants under hp_pct=0, hits=0: BaseFight, no-weapon/weapon-broken, no-damage, !BossAllowed, CannotFlee preserved");
    }

    static void RP8_StoreStateMachineProtocolAndReport()
    {
        // Protocol parsing: answer.retreat + deep.retreat (with scene_at) + invalid key drop + clear + {hits:null} no-op + uncapped counts
        string json1 = "{\"answer\":{\"decision\":\"set\",\"why\":\"go\",\"retreat\":{\"hp_pct\":55,\"ally_down\":5,\"min_potions\":1200,\"bad_key\":1,\"hits\":9}},\"deep\":{\"on\":true,\"retreat\":{\"at\":1000,\"scene_at\":950,\"patch\":{\"hp_pct\":0,\"hits\":0,\"potion_pct\":0,\"min_potions\":2}}}}";
        var rep1 = AIPlanProtocol.Read(json1);
        string jsonNullKey = "{\"answer\":{\"decision\":\"keep\",\"why\":\"noop\",\"retreat\":{\"hits\":null}}}";
        var repNullKey = AIPlanProtocol.Read(jsonNullKey);
        Program.Check(rep1.Parsed && rep1.Answer != null && rep1.Answer.HasRetreat && !rep1.Answer.RetreatClear
            && rep1.Answer.Retreat.HpPct == 55 && rep1.Answer.Retreat.AllyDown == 5 && rep1.Answer.Retreat.MinPotions == 1200 && !rep1.Answer.Retreat.Hits.HasValue
            && rep1.Deep != null && rep1.Deep.HasRetreat && rep1.Deep.RetreatAt == 1000 && rep1.Deep.RetreatSceneAt == 950 && !rep1.Deep.RetreatClear
            && rep1.Deep.Retreat.HpPct == 0 && rep1.Deep.Retreat.Hits == 0 && rep1.Deep.Retreat.PotionPct == 0 && rep1.Deep.Retreat.MinPotions == 2
            && repNullKey.Answer != null && !repNullKey.Answer.HasRetreat && !repNullKey.Answer.RetreatClear,
            "RP-8 AIPlanProtocol.Read: parses surface/deep retreat patches (with scene_at), drops bad keys, treats {hits:null} as no-op, accepts uncapped counts");

        string jsonClear = "{\"answer\":{\"decision\":\"keep\",\"why\":\"clear\",\"retreat\":null},\"deep\":{\"on\":true,\"retreat\":{\"at\":2000,\"patch\":null}}}";
        var repClear = AIPlanProtocol.Read(jsonClear);
        Program.Check(repClear.Answer != null && repClear.Answer.HasRetreat && repClear.Answer.RetreatClear
            && repClear.Deep != null && repClear.Deep.HasRetreat && repClear.Deep.RetreatClear && repClear.Deep.RetreatAt == 2000,
            "RP-8 AIPlanProtocol.Read: null surface and null deep patch parse as explicit clear");

        // Store state machine
        var store = new RetreatPolicyStore();
        // 1) Monotonic DeepAt
        bool d1 = store.TakeDeep(1000, false, in rep1.Deep.Retreat, out _);
        bool dDup = store.TakeDeep(1000, false, new CombatRetreatPatch { HpPct = 50 }, out _);
        bool dOld = store.TakeDeep(900, false, new CombatRetreatPatch { HpPct = 50 }, out _);
        Program.Check(d1 && !dDup && !dOld && store.DeepAt == 1000 && store.Effective.HpFleeOff && store.Effective.HitsFleeOff && store.Effective.PotionOff,
            "RP-8 Store monotonic DeepAt: applies first deep patch and rejects equal/older timestamps");

        // 2) Multi-step plan internal transition keeps surface, PlanEnd clears
        var surfPatch = new CombatRetreatPatch { HpPct = 60 };
        store.ApplySurfaceOnSet(true, false, in surfPatch, "llm:plan#1", inBase: true, downSeqAtGather: 0);
        bool clearedInternal = store.OnGoalCleared("llm:plan#1", ownedByPlan: true);
        bool setInternal = store.OnGoalSet("llm:plan#1", ownedByPlan: true);
        bool stillHeld = store.Surface.HpPct == 60 && store.SurfaceOwnerSource == "llm:plan#1";
        bool clearedOnPlanEnd = store.OnPlanEnded("llm:plan#1");
        Program.Check(!clearedInternal && !setInternal && stillHeld && clearedOnPlanEnd && store.Surface.IsEmpty,
            "RP-8 Store multi-step plan: retains surface across plan-owned goal transitions and clears on OnPlanEnded");

        // 3) keep initial binding + base-return latch
        var keepPatch = new CombatRetreatPatch { MinPotions = 3 };
        bool kBound = store.ApplySurfaceOnKeep(true, false, in keepPatch, "llm:goal#2", inBase: true, downSeqAtGather: 0);
        bool latchInBaseBeforeLeave = store.TickBaseLatch(inBase: true);
        bool latchLeave = store.TickBaseLatch(inBase: false);
        bool latchReturn = store.TickBaseLatch(inBase: true);
        Program.Check(kBound && !latchInBaseBeforeLeave && !latchLeave && latchReturn && store.Surface.IsEmpty,
            "RP-8 Store keep binding & base latch: binds source on keep, stays while in base, clears upon leaving and returning to base");

        // 4) Death Plan A: clears surface + deep hp_pct=0 & hits=0, keeps potion_pct=0 & min_potions=2, blocks late surface reply via DownSeq, blocks same DeepAt, resets zero-clear on newer DeepAt
        int seqBeforeDown = store.DownSeq;
        store.ApplySurfaceOnSet(true, false, new CombatRetreatPatch { HpPct = 70 }, "llm:goal#3", inBase: false, downSeqAtGather: seqBeforeDown);
        bool hadZeroCleared = store.OnPlayerDown(1500, out var clearedKeys);
        bool deepPreservedAfterDown = !store.Deep.HpPct.HasValue && !store.Deep.Hits.HasValue
            && store.Deep.PotionPct == 0 && store.Deep.MinPotions == 2;
        bool lateBlocked = store.ApplySurfaceOnSet(true, false, new CombatRetreatPatch { HpPct = 70 }, "llm:goal#4", inBase: false, downSeqAtGather: seqBeforeDown);
        bool replayBlocked = store.TakeDeep(1000, 950, false, new CombatRetreatPatch { HpPct = 0, Hits = 0 }, out _);
        var factsAfterDown = CombatRetreatDeepFacts.SnapshotOf(store);
        // Late pre-death deep commit (at=1600 > 1500, but sceneAt=1400 <= 1500): strips hp_pct=0/hits=0, keeps non-zero keys & DeathClearedZeroAt
        bool staleSceneApplied = store.TakeDeep(1600, 1400, false, new CombatRetreatPatch { HpPct = 0, Hits = 0, PotionPct = 60, MinPotions = 3 }, out bool staleClearedZero);
        bool staleStrippedZero = staleSceneApplied && !staleClearedZero && !store.Deep.HpPct.HasValue && !store.Deep.Hits.HasValue
            && store.Deep.PotionPct == 60 && store.Deep.MinPotions == 3 && store.DeathClearedZeroAt == 1500;
        bool newerDeep = store.TakeDeep(2000, 1900, false, new CombatRetreatPatch { HpPct = 50 }, out bool clearedPersistedZero);
        // Reconnect simulation: RestorePersistedZeroClear keeps DeepAt=0 so bridge re-delivers non-zero deep values, while stripping 0-keys from ClearedDeepAt
        var recon = new RetreatPolicyStore();
        recon.RestorePersistedZeroClear(1000, 1500, new[] { "hp_pct", "hits" });
        var reconSnap = CombatRetreatDeepFacts.SnapshotOf(recon);
        bool reconApplied = recon.TakeDeep(1000, 950, false, new CombatRetreatPatch { HpPct = 0, PotionPct = 65, MinPotions = 1 }, out bool reconClearedZero);
        Program.Check(hadZeroCleared && clearedKeys.Length == 2 && store.Surface.IsEmpty
            && deepPreservedAfterDown
            && store.DownSeq == seqBeforeDown + 1
            && !lateBlocked && store.Surface.IsEmpty
            && !replayBlocked
            && factsAfterDown != null && factsAfterDown.Applied == 1000 && factsAfterDown.ZeroClearedAt == 1500 && factsAfterDown.ClearedKeys.Length == 2
            && staleStrippedZero
            && newerDeep && clearedPersistedZero && store.DeathClearedZeroAt == 0 && store.Effective.HpPct == 50
            && reconSnap != null && reconSnap.Applied == 0 && reconSnap.ZeroClearedAt == 1500
            && reconApplied && !reconClearedZero && !recon.Deep.HpPct.HasValue && recon.Deep.PotionPct == 65 && recon.Deep.MinPotions == 1,
            "RP-8 Store death Plan A, scene_at race guard & reconnect: strips stale 0-keys while preserving non-zero deep values across reconnect and late pre-death commits");

        // 5) AIReportGoal.BridgeJson optional retreat_deep & PolicyRetreatDeathCleared event rendering
        Func<string, string> esc = s => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        var exp = new FourZoneExposure();
        var gNoRetreat = new GoalFacts { Text = "없음" };
        string jNo = AIReportGoal.BridgeJson(gNoRetreat, esc, exp);
        var gWithRetreat = new GoalFacts { Text = "없음", RetreatDeep = factsAfterDown };
        string jWith = AIReportGoal.BridgeJson(gWithRetreat, esc, exp);
        string evText = AIReportEvents.RenderEvent(EventRecord.PolicyRetreatDeathCleared("hp_pct=0, hits=0 해제(기본값 복귀)", 100), 0, 0);
        Program.Check(!jNo.Contains("\"retreat_deep\"")
            && jWith.Contains("\"retreat_deep\":{\"applied\":1000,\"zero_cleared_at\":1500,\"cleared_keys\":[\"hp_pct\",\"hits\"]}")
            && evText.Contains("쓰러짐으로 심층 도주 끔 설정 자동 해제"),
            "RP-8 Report serialization: omits retreat_deep when absent, serializes when present, renders PolicyRetreatDeathCleared event");
    }

    static void RP9_StaticGuards()
    {
        string scriptsDir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string[] combatLines = File.ReadAllLines(Path.Combine(scriptsDir, "AICombat.cs"));
        string retreatSrc = File.ReadAllText(Path.Combine(scriptsDir, "AIPlanner.Retreat.cs"));
        Program.Check(combatLines.Length <= 2250, $"RP-9 AICombat.cs line guard: {combatLines.Length} <= 2250");
        Program.Check(!retreatSrc.Contains("InMainBase")
            && !retreatSrc.Contains("AICombatArms")
            && !retreatSrc.Contains("GetComponentData")
            && !retreatSrc.Contains("HasComponent")
            && !retreatSrc.Contains("CreateEntityQuery")
            && !retreatSrc.Contains("EntityManager")
            && !retreatSrc.Contains("AIBody.")
            && !retreatSrc.Contains("AITeammates.")
            && !retreatSrc.Contains("AIVitals.")
            && !retreatSrc.Contains("AIGoals."),
            "RP-9 AIPlanner.Retreat.cs guard: no InMainBase, no AICombatArms, no direct ECS reads, no helper calls");
    }
}
