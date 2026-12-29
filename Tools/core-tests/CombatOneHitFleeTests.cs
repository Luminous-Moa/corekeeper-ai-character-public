// COHF — unit & wiring verification for ranged one-hit kiting (D1), min-hold <=1 & recovery gate (D2),
// location-invariant door escape / unified danger-zone gate / respawn grace (D3), and base retreat / potion / many-dodge fixes (D4).
using System;
using System.Collections.Generic;
using Unity.Mathematics;

public static class CombatOneHitFleeTests
{
    static readonly CombatScriptParams CP = CombatScriptParams.Default;
    static readonly FightSpotParams FP = FightSpotParams.Default;
    static readonly StepScriptParams SP = new StepScriptParams();

    public static void Run()
    {
        TestD1_RangedOneHitKite();
        TestD2_MinHoldAndRecoveryGate();
        TestD3_DangerZoneAndRespawnWiring();
        TestD4_BaseRetreatPotionAndManyDodge();
    }

    static void TestD1_RangedOneHitKite()
    {
        // RangedOneHitCanStart positive & negative gates
        bool okMelee = AICombatDecide.RangedOneHitCanStart(
            hasRangedArm: true, rangedNoDamage: false, boss: false, foeRanged: false, avoid: CombatAvoid.Avoidable,
            lineOpen: true, dist: 5f, shootMax: 10f, zone: 2.2f, isCharger: false,
            threatsTargetingMe: 1, recoveryWait: false, CP);
        bool okCharger = AICombatDecide.RangedOneHitCanStart(
            true, false, false, false, CombatAvoid.Avoidable, true, 3.0f, 10f, 2.0f, true, 1, false, CP);
        bool badChargerClose = AICombatDecide.RangedOneHitCanStart(
            true, false, false, false, CombatAvoid.Avoidable, true, 2.2f, 10f, 2.0f, true, 1, false, CP);
        bool badFoeRanged = AICombatDecide.RangedOneHitCanStart(
            true, false, false, true, CombatAvoid.Avoidable, true, 6f, 10f, 2.0f, false, 1, false, CP);
        bool badUnavoidable = AICombatDecide.RangedOneHitCanStart(
            true, false, false, false, CombatAvoid.Unavoidable, true, 6f, 10f, 2.0f, false, 1, false, CP);
        bool badLineShut = AICombatDecide.RangedOneHitCanStart(
            true, false, false, false, CombatAvoid.Avoidable, false, 6f, 10f, 2.0f, false, 1, false, CP);
        bool badNoDamage = AICombatDecide.RangedOneHitCanStart(
            true, true, false, false, CombatAvoid.Avoidable, true, 6f, 10f, 2.0f, false, 1, false, CP);
        bool badTooClose = AICombatDecide.RangedOneHitCanStart(
            true, false, false, false, CombatAvoid.Avoidable, true, 3.0f, 10f, 2.2f, false, 1, false, CP);
        bool badMulti = AICombatDecide.RangedOneHitCanStart(
            true, false, false, false, CombatAvoid.Avoidable, true, 6f, 10f, 2.0f, false, 2, false, CP);
        bool badRecovery = AICombatDecide.RangedOneHitCanStart(
            true, false, false, false, CombatAvoid.Avoidable, true, 6f, 10f, 2.0f, false, 1, true, CP);
        Program.Check(okMelee && okCharger && !badChargerClose && !badFoeRanged && !badUnavoidable
            && !badLineShut && !badNoDamage && !badTooClose && !badMulti && !badRecovery,
            "COHF D1 RangedOneHitCanStart: allows avoidable non-ranged single threat with distance pad; rejects charger<2.5, ranged foe, unavoidable, shut line, zero damage, close melee, multi-threat, recoveryWait");

        // EngageRule enters ranged-one-hit-kite when RangedKiteOk, else one-hit-down
        var efOk = new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, HitsToKill = 8, Avoid = CombatAvoid.Avoidable, RangedKiteOk = true };
        var efNo = efOk; efNo.RangedKiteOk = false;
        var cOk = AICombatDecide.EngageRule(efOk, CP);
        var cNo = AICombatDecide.EngageRule(efNo, CP);
        Program.Check(cOk.Decided && cOk.Fight && cOk.Rule == "ranged-one-hit-kite"
            && cNo.Decided && !cNo.Fight && cNo.Rule == "one-hit-down",
            "COHF D1 EngageRule: RangedKiteOk enters ranged-one-hit-kite; otherwise leaves via one-hit-down");

        // RangedOneHitCanKeep: charger vulnerable 1.4 tiles stays safe, charger ready 1.4 tiles breaks, line shut >= 2.5s breaks, 2 threats break
        bool keepMelee = AICombatDecide.RangedOneHitCanKeep(1, false, false, false, 3.0f, 2.2f, 1.0f, CP);
        bool breakClose = AICombatDecide.RangedOneHitCanKeep(1, false, false, false, 2.1f, 2.2f, 0f, CP);
        bool breakLine = AICombatDecide.RangedOneHitCanKeep(1, false, false, false, 5.0f, 2.2f, 2.5f, CP);
        bool breakMulti = AICombatDecide.RangedOneHitCanKeep(2, false, false, false, 5.0f, 2.2f, 0f, CP);
        bool keepChargerVuln = AICombatDecide.RangedOneHitCanKeep(1, false, true, true, 1.4f, 2.0f, 0f, CP);
        bool breakChargerReady = AICombatDecide.RangedOneHitCanKeep(1, false, true, false, 1.4f, 2.0f, 0f, CP);
        Program.Check(keepMelee && !breakClose && !breakLine && !breakMulti && keepChargerVuln && !breakChargerReady,
            "COHF D1 RangedOneHitCanKeep: keeps safe kite and charger Vulnerable/Recover at 1.4 tiles; breaks on zone entry, 2.5s shut line, multi-threat, or charger Ready<1.5");

        // EscapeRule: RangedKiteSafe suppresses BOTH one-hit-down AND low-hits-escape past 10s
        var escSafe15s = AICombatDecide.EscapeRule(new CombatEscapeFacts
        {
            Threats = 1, TargetHitsToKill = 6, WorstHitsICanTake = 1, SumHitsToKill = 6,
            HasEngageClock = true, EngageElapsed = 15f, RangedKiteSafe = true,
        }, CP);
        var escBroken5s = AICombatDecide.EscapeRule(new CombatEscapeFacts
        {
            Threats = 1, TargetHitsToKill = 6, WorstHitsICanTake = 1, SumHitsToKill = 6,
            HasEngageClock = true, EngageElapsed = 5f, RangedKiteSafe = false,
        }, CP);
        Program.Check(!escSafe15s.Decided && escBroken5s.Decided && !escBroken5s.Fight && escBroken5s.Rule == "one-hit-down",
            "COHF D1 EscapeRule: RangedKiteSafe keeps safe kiting past 10s (no low-hits-escape); breakdown immediately triggers one-hit-down");

        // COH-C1: AvoidableForKind reads real CommitProfile and JumpProfile for non-melee kinds (unread stays Unknown)
        var avCharge = AICombatFacts.AvoidableForKind(false, 0f, 0f, -1f, -1f, CP.SwingSeconds, null, CommitProfile.Brute, CP, out _);
        var avJump = AICombatFacts.AvoidableForKind(false, 0f, 0f, -1f, -1f, CP.SwingSeconds, JumpProfile.Red, null, CP, out _);
        var avUnread = AICombatFacts.AvoidableForKind(false, 0f, 0f, -1f, -1f, CP.SwingSeconds, null, null, CP, out _);
        Program.Check(avCharge == CombatAvoid.Avoidable && avJump == CombatAvoid.Avoidable && avUnread == CombatAvoid.Unknown,
            $"COHF D1 AvoidableForKind: pure charger ({avCharge}) and pure jumper ({avJump}) are Avoidable; unread stays {avUnread}");

        // COH-C2: Production TryKiteBreakLeave + CannotFleeAnswer (via CombatCloseoutScene SrcCut)
        {
            var stK = new CombatScriptState(1u) { Category = CombatFightCategory.Melee1, MeleeSlot = 1, RangedSlot = 2, Ranged = true, RangedKiteOnly = true };
            stK.LatchCannotFlee("test", 10f, CP);
            var skK = new CombatCloseoutScene.CombatScriptSkill(stK);
            var wK = new CombatCloseoutScene.World();
            var pK = new CombatCloseoutScene.Entity { Index = 1 };
            var senseK = new CombatCloseoutScene.AICombatSense.Reads();
            // Still holding usable hotbar ranged arm while CannotFlee -> returns false (keeps running ranged body, no Idle freeze)
            bool kept = skK.RunTryKiteBreakLeave(wK, pK, senseK, null, "line-shut", weaponLost: false, 11f, out _);
            // Weapon lost / unequippable while CannotFlee with MeleeSlot=1 -> clears ranged, keeps RangedKiteOnly, enters Hold (never melee FightOn)
            bool held = skK.RunTryKiteBreakLeave(wK, pK, senseK, null, "bag-no-room", weaponLost: true, 12f, out _);
            Program.Check(!kept && held && !stK.Ranged && stK.RangedSlot == -1 && stK.RangedKiteOnly && stK.HoldNoStrike && stK.Answers == 1,
                $"COHF D1 TryKiteBreakLeave (SrcCut): valid arm under CannotFlee keeps running ({!kept}); lost/unequippable arm enters Hold without melee fallback and increments Answers (held={held}, holdNoStrike={stK.HoldNoStrike}, answers={stK.Answers})");
        }

        // Wiring checks for D1
        string shootSrc = NoProgressTests.Src("AICombatScriptSkill.Shoot.cs");
        string skillSrc = NoProgressTests.Src("AICombatScriptSkill.cs");
        string scriptCoreSrc = NoProgressTests.Src("Core/AICombatScript.cs");
        string rulesSrc = NoProgressTests.Src("AICombatRules.cs");
        Program.Check(shootSrc.Contains("if (_st.RangedKiteOnly) return false;")
            && skillSrc.Contains("TryKiteBreakLeave(")
            && scriptCoreSrc.Contains("public bool HasArm => RangedKiteOnly ? (Ranged && RangedSlot >= 0) : (Ranged ? RangedSlot >= 0 : MeleeSlot >= 0);")
            && rulesSrc.Contains("cv.phase == ChargePhase.Charging || cv.phase == ChargePhase.Vulnerable || cv.phase == ChargePhase.Recover")
            && rulesSrc.Contains("AICombatFacts.AvoidableForKind(")
            && rulesSrc.Contains("if (!st.RangedKiteOnly && other >= 0"),
            "COHF D1 wiring: ToMelee blocked in RangedKiteOnly, HasArm blocks melee fallback, Charging is chargeSafe, AvoidableForKind wired, Of ignores melee other");
    }

    static void TestD2_MinHoldAndRecoveryGate()
    {
        // EscapeRule: <=1 escapes immediately under 10s; ==2 held under 10s and escapes at >=10s
        var esc1At5 = AICombatDecide.EscapeRule(new CombatEscapeFacts
        {
            Threats = 1, TargetHitsToKill = 5, WorstHitsICanTake = 1, SumHitsToKill = 5,
            HasEngageClock = true, EngageElapsed = 5f,
        }, CP);
        var esc2At5 = AICombatDecide.EscapeRule(new CombatEscapeFacts
        {
            Threats = 1, TargetHitsToKill = 5, WorstHitsICanTake = 2, SumHitsToKill = 5,
            HasEngageClock = true, EngageElapsed = 5f,
        }, CP);
        var esc2At10 = AICombatDecide.EscapeRule(new CombatEscapeFacts
        {
            Threats = 1, TargetHitsToKill = 5, WorstHitsICanTake = 2, SumHitsToKill = 5,
            HasEngageClock = true, EngageElapsed = 10f,
        }, CP);
        Program.Check(esc1At5.Decided && !esc1At5.Fight && esc1At5.Rule == "one-hit-down"
            && !esc2At5.Decided
            && esc2At10.Decided && !esc2At10.Fight && esc2At10.Rule == "low-hits-escape",
            "COHF D2 EscapeRule: <=1 escapes at 5s, ==2 stays held at 5s and escapes at 10s");

        // GuardHelpStop: <=1 stops immediately at 3s, ==2 waits until 10s
        Program.Check(AICombatDecide.GuardHelpStop(1, 3f, CP)
            && !AICombatDecide.GuardHelpStop(2, 3f, CP)
            && AICombatDecide.GuardHelpStop(2, 10f, CP)
            && !AICombatDecide.GuardHelpStop(3, 15f, CP),
            "COHF D2 GuardHelpStop: <=1 stops immediately at 3s; ==2 holds until 10s");

        // GateOpen: HoT active closes gate even at 85%; RecoveryWait && hasHealFood closes gate; foodless RecoveryWait opens at >=50%
        Program.Check(!AIWayMemory.GateOpen(0.85f, false, hotRunning: true, recoveryWait: false, hasHealFood: true, FP)
            && !AIWayMemory.GateOpen(0.85f, false, hotRunning: false, recoveryWait: true, hasHealFood: true, FP)
            && AIWayMemory.GateOpen(0.55f, true, hotRunning: false, recoveryWait: true, hasHealFood: false, FP)
            && !AIWayMemory.GateOpen(0.45f, true, hotRunning: false, recoveryWait: true, hasHealFood: false, FP),
            "COHF D2 GateOpen: HoT closes at 85%; RecoveryWait closes when food available; foodless RecoveryWait opens at >=50% (no permanent lock)");

        // Gate uses real HP (not hpWith) and does not treat hotBusy as noFitFood
        var mem = new AIWayMemory();
        var eatRows = new List<StepRow> { new StepRow { Kind = "eat", Key = "eat:berry", Heal = true, HealHp = 58, HealsOverTime = true } };
        bool gateHot = mem.Gate(eatRows, _ => true, hp: 40, maxHp: 100, hotPending: 50, hotLeft: 12f, SP, partial: false, FP, recoveryWait: false, hasHealFood: true);
        bool gateDone = mem.Gate(eatRows, _ => true, hp: 90, maxHp: 100, hotPending: 0, hotLeft: 0f, SP, partial: false, FP, recoveryWait: false, hasHealFood: true);
        Program.Check(!gateHot && gateDone,
            "COHF D2 Gate: real HP=40 with HoT=50 running keeps gate closed (no hotBusy->noFitFood bug); opens at 90% when HoT ends");

        // EvalGate fresh per-tick (no stale LastGate) and R3 food-fit parity with Way.Gate (72% HP + large unfit food)
        var largeFoodRows = new List<StepRow> { new StepRow { Kind = "eat", Key = "eat:feast", Heal = true, HealHp = 100, HealsOverTime = false } };
        bool wayGate72 = mem.Gate(largeFoodRows, _ => true, hp: 72, maxHp: 100, hotPending: 0, hotLeft: 0f, SP, partial: false, FP, recoveryWait: false, hasHealFood: true);
        bool evalGate72 = AIWayMemory.EvalGate(largeFoodRows, hp: 72, maxHp: 100, hotPending: 0, hotLeft: 0f, recoveryWait: false, hasHealFood: true, SP, FP);
        Program.Check(AIWayMemory.EvalGate(100, 100, 0f, false, true, SP, FP)
            && !AIWayMemory.EvalGate(85, 100, 5f, false, true, SP, FP)
            && !AIWayMemory.EvalGate(85, 100, 0f, true, true, SP, FP)
            && AIWayMemory.EvalGate(60, 100, 0f, true, false, SP, FP)
            && wayGate72 && evalGate72,
            $"COHF D2 EvalGate: fresh evaluation and 72% HP + unfit large food parity with Way.Gate (way={wayGate72}, eval={evalGate72})");

        // Full-HP bypass (>= 95%): opens gate even while HoT or RecoveryWait with heal food is active; 94% stays closed
        Program.Check(AIWayMemory.GateOpen(0.95f, false, hotRunning: true, recoveryWait: false, hasHealFood: true, FP)
            && AIWayMemory.GateOpen(0.95f, false, hotRunning: false, recoveryWait: true, hasHealFood: true, FP)
            && !AIWayMemory.GateOpen(0.94f, false, hotRunning: true, recoveryWait: false, hasHealFood: true, FP)
            && !AIWayMemory.GateOpen(0.94f, false, hotRunning: false, recoveryWait: true, hasHealFood: true, FP)
            && AIWayMemory.EvalGate(95, 100, hotLeft: 5f, recoveryWait: false, hasHealFood: true, SP, FP)
            && AIWayMemory.EvalGate(95, 100, hotLeft: 0f, recoveryWait: true, hasHealFood: true, SP, FP)
            && !AIWayMemory.EvalGate(94, 100, hotLeft: 5f, recoveryWait: false, hasHealFood: true, SP, FP),
            "COHF D2 GateFullHp: 95% HP opens gate despite HoT or RecoveryWait+healFood; 94% stays closed");

        // COH-C3: Hook propagates FleeEarlyHealth on Engage/LeaveNow health flights (not Boss)
        {
            var stH = new CombatScriptState(2u);
            stH.BeginFight(1, 10f);
            AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Now = 10f }, stH, CP,
                _ => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Pass = true, Flee = true, FleeHealth = true, FleeEarlyHealth = true, Category = CombatFightCategory.Melee1 },
                null, null);
            var stL = new CombatScriptState(3u);
            stL.BeginFight(2, 20f);
            AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 2, Now = 20f }, stL, CP,
                _ => new CombatObserved { FightOn = true, FightN = 2, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, LeaveNow = true, LeaveAnswer = CombatHandAnswer.Flee, FleeEarlyHealth = true, Category = CombatFightCategory.Melee1 },
                null, null);
            var stB = new CombatScriptState(4u);
            stB.BeginFight(3, 30f);
            AICombatScript.Hook(new CombatHookIn { Supported = true, FightOn = true, FightN = 3, Now = 30f }, stB, CP,
                _ => new CombatObserved { FightOn = true, FightN = 3, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, FleeEarlyHealth = true, Category = CombatFightCategory.Boss },
                null, null);
            Program.Check(stH.FleeEarlyHealth && stL.FleeEarlyHealth && !stB.FleeEarlyHealth,
                "COHF D2 Hook FleeEarlyHealth: propagates on Engage/LeaveNow health flights and clears on Boss");
        }

        // EarlyHealth 60s defer + Boss kind preserved against overwrite
        var mEarly = new AIWayMemory();
        var sEarly = mEarly.NoteFlight(10f, 10f, CombatFleeCause.EarlyHealth, 100f, FP);
        Program.Check(sEarly.Ev.Fled.Flights == 1 && Math.Abs(sEarly.Ev.Fled.DeferUntil - 160f) < 1e-3f
            && AIWayMemory.OutWhy(sEarly, 120f, true).StartsWith("미룸")
            && AIWayMemory.OutWhy(sEarly, 161f, true) == "",
            "COHF D2 EarlyHealth: 1st flight defers 60s even when gate open, then releases at 61s");

        var mBoss = new AIWayMemory();
        var sBoss = mBoss.NoteFlight(50f, 50f, CombatFleeCause.Boss, 10f, FP);
        mBoss.NoteFlight(51f, 50f, CombatFleeCause.EarlyHealth, 20f, FP);
        Program.Check(sBoss.Ev.Fled.Kind == CombatFleeCause.Boss && mBoss.ClearBossFledNear(50f, 50f, 10f, 25f) == 1,
            "COHF D2 R-5: subsequent EarlyHealth/Health flight does not overwrite Boss kind (ClearBossFledNear still clears)");

        // R3 full-recovery eat during RecoveryWait at 85% HP (when normal StepHealRule would skip due to waste)
        var craftSt = new CraftScriptState(11);
        var cRows = new List<CraftRow>
        {
            new CraftRow { Kind = "eat", Key = "eat:ration", ExKey = "eat:ration", Heal = true, HealHp = 58, HealsOverTime = true },
            new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        var cFacts = new CraftFacts { Step = GoalKind.Store, Now = 50f, Hp = 85, MaxHp = 100, Hunger = 80, RecoveryWait = true, HasHealFood = true };
        var cPick = craftSt.Decide(cRows, cFacts, new CraftScriptParams());
        Program.Check(cPick.Index == 0 && cPick.Rule == "R3-회복대기완충",
            $"COHF D2 R3 RecoveryWait full-heal eat: eats minimal-waste food at 85% HP (idx={cPick.Index}, rule={cPick.Rule})");
    }

    static void TestD3_DangerZoneAndRespawnWiring()
    {
        // NoteFled: Fled && Down does not double-record; Down does not increment Flights and sets 120s defer; RespawnEvacuate does not record; AllKilled clears without GateWasOpen
        var m = new AIWayMemory();
        m.NoteFled(new CombatReleased { Member = "g", At = 10f, Why = CombatReleaseWhy.Down, Fled = true, X = 0f, Y = 0f, FlightX = 0f, FlightY = 0f, FlightKind = CombatFleeCause.Health }, FP);
        Program.Check(m.FledSpots.Count == 1 && m.FledSpots[0].Ev.Fled.Flights == 0
            && Math.Abs(m.FledSpots[0].Ev.Fled.DeferUntil - 130f) < 1e-3f && !m.HasSay,
            "COHF D3 NoteFled Fled&&Down: single NoteDown record with Flights=0, DeferUntil=+120s, no repeat say");

        m.NoteFled(new CombatReleased { Member = "g", At = 15f, Why = CombatReleaseWhy.Escaped, Fled = true, X = 12f, Y = 0f, FlightX = 0f, FlightY = 0f, FlightKind = CombatFleeCause.RespawnEvacuate }, FP);
        Program.Check(m.FledSpots.Count == 1 && m.FledSpots[0].Ev.Fled.Flights == 0,
            "COHF D3 NoteFled RespawnEvacuate: does not increment Flights or create spot");

        m.NoteFled(new CombatReleased { Member = "g", At = 20f, Why = CombatReleaseWhy.AllKilled, Fled = true, X = 1f, Y = 0f, FlightX = 1f, FlightY = 0f, FlightKind = CombatFleeCause.Health }, FP);
        Program.Check(m.FledSpots.Count == 0,
            "COHF D3 NoteFled AllKilled: clears Down/active danger spot even when Fled=true and without requiring GateWasOpen");

        // SpotCrossed with blockInsideStay: inside-zone stay blocked, pure exit outside F.Tiles allowed
        var ms = new AIWayMemory();
        var sp = ms.NoteDown(0f, 0f, 10f, FP);
        bool stayInside = AIWayMemory.SpotCrossed(sp, 1f, 0f, 5f, 0f, FP, null, blockInsideStay: true);
        bool exitOut = AIWayMemory.SpotCrossed(sp, 1f, 0f, 12f, 0f, FP, null, blockInsideStay: true);
        Program.Check(stayInside && !exitOut,
            "COHF D3 SpotCrossed blockInsideStay: blocks staying inside zone (1->5), allows pure exit outside radius (1->12)");

        // H-위험구역대기 does NOT collide with IsRetreatRule
        Program.Check(!StepScriptState.IsRetreatRule(StepScriptState.RuleDangerWait),
            "COHF D3 IsRetreatRule: H-위험구역대기 is not treated as R1 retreat rule");

        // R1 retreat inside hot zone falls back to away, never picks hot retreat when away is absent, and breaks R1-물러남유지 when running retreat turns hot
        var stR1 = new CraftScriptState(21);
        var r1Rows = new List<CraftRow>
        {
            new CraftRow { Kind = "retreat", Key = "retreat:0,0", ExKey = "retreat:0,0", InHotZone = true, HotZoneWhy = "미룸 100초" },
            new CraftRow { Kind = "away", Key = "away:near", ExKey = "away:near", InHotZone = false },
        };
        var r1Facts = new CraftFacts { Step = GoalKind.Store, Now = 20f, Hp = 20, MaxHp = 100, Hunger = 80, EnemyDist = 4f };
        var r1Pick = stR1.Decide(r1Rows, r1Facts, new CraftScriptParams());
        var stR1NoAway = new CraftScriptState(211);
        var r1NoAwayRows = new List<CraftRow>
        {
            new CraftRow { Kind = "retreat", Key = "retreat:0,0", ExKey = "retreat:0,0", InHotZone = true, HotZoneWhy = "미룸 100초" },
            new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        var r1NoAwayPick = stR1NoAway.Decide(r1NoAwayRows, r1Facts, new CraftScriptParams());
        var stR1Cont = new CraftScriptState(212) { CommitKey = "retreat:0,0", CommitRunKey = "retreat:0,0", CommitCat = StepScriptState.CatRetreat, CommitAt = 19f };
        var r1ContRows = new List<CraftRow>
        {
            new CraftRow { Kind = "continue", Key = "retreat:0,0", ExKey = "retreat:0,0", InHotZone = true, HotZoneWhy = "미룸 100초" },
            new CraftRow { Kind = "away", Key = "away:near", ExKey = "away:near", InHotZone = false },
        };
        var r1ContPick = stR1Cont.Decide(r1ContRows, new CraftFacts { Step = GoalKind.Store, Now = 20f, Hp = 20, MaxHp = 100, Hunger = 80, EnemyDist = 4f, RunningKey = "retreat:0,0" }, new CraftScriptParams());
        Program.Check(r1Pick.Index == 1 && r1Pick.Rule == "R1-위급물러남"
            && r1NoAwayPick.Index != 0 && r1NoAwayPick.Rule != "R1-위급물러남"
            && r1ContPick.Index == 1 && r1ContPick.Rule == "R1-위급물러남",
            $"COHF D3 R1 hot retreat: switches to away ({r1Pick.Index}), refuses hot retreat without away ({r1NoAwayPick.Index}/{r1NoAwayPick.Rule}), breaks running retreat hold ({r1ContPick.Index}/{r1ContPick.Rule})");

        // NoneScript in hot zone defers without clearing issue and tracks LastRule + LastDangerSpotId
        var stNone = new NoneIssueState(26);
        var noneRows = new List<NoneRow>
        {
            new NoneRow { Kind = "grave", Key = "grave:0,0", ExKey = "grave:0,0", OwnGrave = true, InHotZone = true, HotZoneWhy = "미룸 80초", HotZoneSpotId = 7 },
        };
        var nonePick = stNone.DecideReflex(noneRows, new NoneFacts { Now = 40f, Hp = 100, MaxHp = 100, Hunger = 80 }, new NoneScriptParams());
        Program.Check(nonePick != null && nonePick.Rule == StepScriptState.RuleDangerWait && nonePick.DeferSeconds > 0f && !nonePick.ClearIssue
            && stNone.LastRule == StepScriptState.RuleDangerWait && stNone.LastDangerSpotId == 7,
            $"COHF D3 NoneScript hot zone: defers without clearing issue (rule={nonePick?.Rule}, defer={nonePick?.DeferSeconds}, spot={stNone.LastDangerSpotId})");

        // Craft running continue inside hot zone aborts and waits via H-위험구역대기; Give in hot zone blocks immediately
        var stC = new CraftScriptState(22);
        var cContRows = new List<CraftRow>
        {
            new CraftRow { Kind = "continue", Key = "store:chest", ExKey = "store:chest", InHotZone = true, HotZoneWhy = "미룸 110초" },
            new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        stC.CommitKey = "store:chest"; stC.CommitRunKey = "store:chest"; stC.CommitCat = CraftScriptState.CatStep;
        var cContPick = stC.Decide(cContRows, new CraftFacts { Step = GoalKind.Store, Now = 30f, Hp = 100, MaxHp = 100, Hunger = 80, RunningKey = "store:chest" }, new CraftScriptParams());
        Program.Check(cContPick.Rule == StepScriptState.RuleDangerWait && cContPick.Index != 0,
            $"COHF D3 Craft continue in hot zone aborts into H-위험구역대기 (idx={cContPick.Index}, rule={cContPick.Rule})");

        var stGive = new CraftScriptState(23);
        var giveRows = new List<CraftRow>
        {
            new CraftRow { Kind = "give", Key = "give:host", ExKey = "give:host", Role = CraftRole.Give, InHotZone = true, HotZoneWhy = "미룸 100초" },
        };
        var givePick = stGive.Decide(giveRows, new CraftFacts { Step = GoalKind.Give, Now = 30f, Hp = 100, MaxHp = 100, Hunger = 80, InBag = true, RecipientVisible = true }, new CraftScriptParams());
        Program.Check(givePick.Blocked && givePick.BlockedKind == StepWhy.NoRecipient,
            $"COHF D3 Give in hot zone blocks immediately instead of waiting (blocked={givePick.Blocked}, kind={givePick.BlockedKind})");

        // Farm & Maintenance hot-zone wait
        var stFarm = new FarmScriptState(24);
        var fRows = new List<FarmRow>
        {
            new FarmRow { Kind = "farm", Key = "harvest:0,0", ExKey = "harvest:0,0", Role = FarmRole.Harvest, InHotZone = true, HotZoneWhy = "미룸 90초" },
        };
        var fPick = stFarm.Decide(fRows, new FarmScriptFacts { Mode = "harvest", Now = 40f, Hp = 100, MaxHp = 100, Hunger = 80 }, new FarmScriptParams());
        Program.Check(fPick.Kind == FarmPickKind.StandRetry && fPick.Rule == StepScriptState.RuleDangerWait,
            $"COHF D3 Farm in hot zone returns StandRetry H-위험구역대기 (kind={fPick.Kind}, rule={fPick.Rule})");

        var stMaint = new MaintenanceScriptState(25);
        var mtRows = new List<MaintRow>
        {
            new MaintRow { Kind = "repair", Key = "repair:0,0", ExKey = "repair:0,0", Role = MaintRole.Repair, InHotZone = true, HotZoneWhy = "미룸 90초" },
        };
        var mtPick = stMaint.Decide(mtRows, new MaintScriptFacts { Mode = "repair", Now = 40f, Hp = 100, MaxHp = 100, Hunger = 80 }, new MaintenanceScriptParams());
        Program.Check(mtPick.Kind == MaintPickKind.StandRetry && mtPick.Rule == StepScriptState.RuleDangerWait,
            $"COHF D3 Maintenance in hot zone returns StandRetry H-위험구역대기 (kind={mtPick.Kind}, rule={mtPick.Rule})");

        // Wiring checks for D3 (door escape, respawn isolation, 0-foe danger evac, retreat exclusion, all 5 optional-engage sites)
        string fleeSrc = NoProgressTests.Src("AICombatScriptSkill.Flee.cs");
        string tidySrc = NoProgressTests.Src("AIBaseTidyRun.cs");
        string brainCb = NoProgressTests.Src("AIBrain.CombatScript.cs");
        string edgeReach = NoProgressTests.Src("AIEdge.Reach.cs");
        string approachSrc = NoProgressTests.Src("AIApproachRules.cs");
        string guardApp = NoProgressTests.Src("AICombatScriptSkill.GuardApproach.cs");
        string candCb = NoProgressTests.Src("AIBrain.Candidates.Combat.cs");
        string wayMem = NoProgressTests.Src("AIWayLayer.Memory.cs");
        int appGraceSites = 0;
        for (int p = 0; (p = approachSrc.IndexOf("AIWayLayer.Memory.InRespawnGrace(now)", p, StringComparison.Ordinal)) >= 0; p += 10) appGraceSites++;
        Program.Check(fleeSrc.Contains("AIEdge.WalkDoorTilesNow(")
            && fleeSrc.Contains("ConfigureDoorOptions(mustPassDoor:")
            && fleeSrc.Contains("if (r.BackIdx >= k) r.BackIdx = k - 1;")
            && fleeSrc.Contains("var ep = _st.RespawnEvacuate ? null : AIBrain.CombatScriptEpisode;")
            && fleeSrc.Contains("if (!_st.RespawnEvacuate && AICombatRules.CannotFleeNow(sense, _st, now))")
            && fleeSrc.Contains("if (foes.Count == 0 && hasAvoidSpot)")
            && tidySrc.Contains("AIBrain.HasActiveDangerAtLive(")
            && candCb.Contains("!HasActiveDangerAtLive(server, player, spawn.x, spawn.y,")
            && wayMem.Contains("StartsWith(\"wait:host\", StringComparison.Ordinal)")
            && brainCb.Contains("CombatScriptRespawnEvacuate(")
            && brainCb.Contains("if (s != null && s.Why == \"respawn-evacuate\")")
            && brainCb.Contains("now >= run.RespawnGraceUntil")
            && edgeReach.Contains("AIWayLayer.Memory.InRespawnGrace(now)")
            && appGraceSites >= 2
            && guardApp.Contains("AIWayLayer.Memory.InRespawnGrace(now)"),
            $"COHF D3 wiring: door escape + respawn episode isolation + 0-foe evac + hot retreat exclusion + all 5 RespawnGrace sites (approachSites={appGraceSites})");
    }

    static void TestD4_BaseRetreatPotionAndManyDodge()
    {
        // AIBaseRetreat.Pick: Outside && !inWin drops stale Last and returns BySeed[0] (matching Far)
        var shape = new BaseShape();
        for (int x = -5; x <= 5; x++)
            for (int y = -5; y <= 5; y++)
                shape.inside.Add(EdgeGrid.Key(x, y));
        var farPt = AIBaseRetreat.Far(shape, (0, 0), () => AIBaseRetreat.BySeed(shape, (0, 0)), _ => true, _ => true);
        // Member far away at (120, 0) with stale Last at (-5, 5) outside ReachMap window
        var grid = GuardGrid.Make(100, -20, 41, GuardCell.Open);
        var rm = AIBaseGuard.Reach(grid, (120, 0));
        var picked = AIBaseRetreat.Pick(new RetreatInput
        {
            Shape = shape, BasePoint = (0, 0), Stand = _ => true, RingStand = _ => true,
            M = rm, Me = (120, 0), BySeed = () => AIBaseRetreat.BySeed(shape, (0, 0)),
            Last = (-5, 5), LastMode = RetreatMode.Outside,
        }, out _, out _, out var mode);
        Program.Check(mode == RetreatMode.Outside && picked == farPt,
            $"COHF D4 AIBaseRetreat.Pick Outside && !inWin drops stale Last (-5,5) and returns Far {farPt}, got {picked}");

        // PickFoodOrPotion: instant potion <= line does NOT call hotLeft; HoT active prefers instant food; one-hit danger uses kept instant potion only when it reaches >=2 hits
        bool read1 = false;
        var list1 = new List<CombatFood> { new CombatFood { Slot = 0, Id = "HealthPotion", Heal = 50, Medicine = true, HealsOverTime = false } };
        int p1 = AICombatDecide.PickFoodOrPotion(list1, hp: 30, maxHp: 100, missing: 70, CP, out _, () => { read1 = true; return 10f; }, oneHit: 40);
        Program.Check(p1 == 0 && !read1, "COHF D4 PickFoodOrPotion: instant potion <= line returns immediately without calling hotLeft");

        var list2 = new List<CombatFood>
        {
            new CombatFood { Slot = 0, Id = "BerryHot", Heal = 50, Medicine = false, HealsOverTime = true },
            new CombatFood { Slot = 1, Id = "InstantSnack", Heal = 25, Medicine = false, HealsOverTime = false },
        };
        int p2 = AICombatDecide.PickFoodOrPotion(list2, hp: 40, maxHp: 100, missing: 60, CP, out _, () => 12f, oneHit: 30);
        Program.Check(p2 == 1, $"COHF D4 PickFoodOrPotion: active HoT prefers instant food over larger HoT food (got {p2})");

        var list3 = new List<CombatFood>
        {
            new CombatFood { Slot = 0, Id = "BerryHot", Heal = 50, Medicine = false, HealsOverTime = true },
            new CombatFood { Slot = 1, Id = "SmallPotion", Heal = 25, Medicine = true, HealsOverTime = false },
            new CombatFood { Slot = 2, Id = "BigPotion", Heal = 40, Medicine = true, HealsOverTime = false },
        };
        // hp=65, max=100, missing=35 -> BigPotion(40) doesn't fit missing(35); SmallPotion(25): line=80-25=55 (<65, kept normally).
        // With oneHit=80: hp=65 -> 1 hit; hp+25=90 -> 2 hits (>=2)! Rescue exception drinks SmallPotion.
        int p3 = AICombatDecide.PickFoodOrPotion(list3, hp: 65, maxHp: 100, missing: 35, CP, out _, () => 12f, oneHit: 80);
        // With oneHit=100: hp=65 -> 1 hit; hp+25=90 -> still 1 hit (<2) -> do NOT waste SmallPotion (and BerryHot 50 > missing 35 -> -1).
        int p4 = AICombatDecide.PickFoodOrPotion(list3, hp: 65, maxHp: 100, missing: 35, CP, out _, () => 12f, oneHit: 100);
        Program.Check(p3 == 1 && p4 == -1,
            $"COHF D4 PickFoodOrPotion: 1-hit danger drinks kept instant potion when it lifts hitsICanTake>=2 (p3={p3}), skips when still 1-hit (p4={p4})");

        // AICombatMany.Frame (COH-C7): continuous surrounded dodge switches at ManyCornerSeconds (0.3s, not before), handles shortWay, respects stuck reach guard, and ManyFight preserves dodge input
        var gShort = new CombatGround(7);
        gShort.Build(0f, 0f, 0f, (x, y) => x == 0 && y >= 0 && y <= 1 ? CombatGround.Open : CombatGround.Tile);
        var mm = new ManyMemory();
        float switchAt = -1f;
        bool dodgeKept = false;
        string cWhy = "";
        for (int step = 0; step <= 10; step++)
        {
            float tNow = step * 0.05f;
            bool flip = step >= 1;
            var threats = new List<ManyThreat>
            {
                new ManyThreat { Id = 1, Name = "FoeA", Kind = ManyKind.Melee, X = 1.1f, Y = 0f, Dist = 1.1f, Zone = 1.5f, Band = 2.5f, Hazard = true, HitIn = flip ? 0.3f : 0.2f, LineOpen = true },
                new ManyThreat { Id = 2, Name = "FoeB", Kind = ManyKind.Melee, X = -1.1f, Y = 0f, Dist = 1.1f, Zone = 1.5f, Band = 2.5f, Hazard = true, HitIn = flip ? 0.2f : 0.3f, LineOpen = true },
            };
            var fin = new ManyFrameIn
            {
                Now = tNow, MeX = 0f, MeY = 0f, WalkEff = CP.Walk, T = threats, G = gShort,
                CanShoot = true, ShootMax = 10f, InMelee = false, HasMelee = true, ArmOk = true,
            };
            var o = AICombatMany.Frame(fin, mm, CP);
            if (o.ToMelee) { switchAt = tNow; dodgeKept = o.Dodging; cWhy = o.CornerWhy; break; }
        }
        // Stuck with enemies beyond sword reach (2.2 tiles > SwingReach - ApproachInside) -> must NOT switch to melee
        var mmFar = new ManyMemory { Stuck = true, StuckAt = 0f, WalkSince = 0f, LastMoved = true };
        var threatsFar = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Name = "FoeA", Kind = ManyKind.Melee, X = 2.2f, Y = 0f, Dist = 2.2f, Zone = 2.5f, Band = 3.0f, Hazard = true, HitIn = 0.2f, LineOpen = true },
            new ManyThreat { Id = 2, Name = "FoeB", Kind = ManyKind.Melee, X = -2.2f, Y = 0f, Dist = 2.2f, Zone = 2.5f, Band = 3.0f, Hazard = true, HitIn = 0.3f, LineOpen = true },
        };
        bool switchedFar = false;
        for (int step = 0; step <= 10; step++)
        {
            var fin = new ManyFrameIn
            {
                Now = step * 0.05f, MeX = 0f, MeY = 0f, WalkEff = CP.Walk, T = threatsFar, G = gShort,
                CanShoot = true, ShootMax = 10f, InMelee = false, HasMelee = true, ArmOk = true,
            };
            if (AICombatMany.Frame(fin, mmFar, CP).ToMelee) { switchedFar = true; break; }
        }
        string manySrc = NoProgressTests.Src("AICombatScriptSkill.Many.cs");
        Program.Check(switchAt >= CP.ManyCornerSeconds - 1e-4f && switchAt <= CP.ManyCornerSeconds + 0.11f
            && dodgeKept && cWhy == "dodgeTrap" && !switchedFar
            && manySrc.Contains("if (!o.Dodging) return BodyInput.Idle;"),
            $"COHF D4 AICombatMany.Frame: shortWay dodgeTrap switches at {switchAt:F2}s (ManyCornerSeconds={CP.ManyCornerSeconds:F2}s, dodgeKept={dodgeKept}, why={cWhy}), stuck-far blocked ({!switchedFar})");

        RunWave2();
    }

    static void RunWave2()
    {
        // ---- E1.1 ApplyRangeDodgeThreat (Waits vs moving dodge) + FilterClearMove + Many.Frame integration
        {
            var gOpen = new CombatGround(7);
            gOpen.Build(0f, 0f, 0f, (x, y) => CombatGround.Open);
            var waitT = new ManyThreat { Id = 1, Name = "CavelingSkirmisher", Kind = ManyKind.Shooter, X = 7f, Y = 0f, Dist = 7f, Zone = 1.5f, Band = 2.5f, Hazard = false, HitIn = 99f, LineOpen = true, ShotGateOk = true, MeleeQuiet = true };
            AICombatMany.ApplyRangeDodgeThreat(ref waitT, rangeDodgeActive: true, isShooter: true, waits: true, moveX: 0f, moveY: 0f);
            var moveT = new ManyThreat { Id = 1, Name = "CavelingSkirmisher", Kind = ManyKind.Shooter, X = 7f, Y = 0f, Dist = 7f, Zone = 1.5f, Band = 2.5f, Hazard = false, HitIn = 99f, LineOpen = true, ShotGateOk = true, MeleeQuiet = true };
            AICombatMany.ApplyRangeDodgeThreat(ref moveT, rangeDodgeActive: true, isShooter: true, waits: false, moveX: 0f, moveY: 1f);
            var oWaitMelee = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = CP.Walk, T = new List<ManyThreat> { waitT }, G = gOpen, CanShoot = false, InMelee = true, HasMelee = true, ArmOk = true }, new ManyMemory(), CP);
            var oWaitShoot = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = CP.Walk, T = new List<ManyThreat> { waitT }, G = gOpen, CanShoot = true, ShootMax = 12f, InMelee = false, HasMelee = true, ArmOk = true }, new ManyMemory(), CP);
            var oMove = AICombatMany.Frame(new ManyFrameIn { Now = 1f, MeX = 0f, MeY = 0f, WalkEff = CP.Walk, T = new List<ManyThreat> { moveT }, G = gOpen, CanShoot = false, InMelee = true, HasMelee = true, ArmOk = true }, new ManyMemory(), CP);
            float fx = 1f, fy = 0f;
            bool stoppedUnsafe = AICombatMany.FilterClearMove(dodging: false, keepsClear: false, ref fx, ref fy);
            float kx = 1f, ky = 0f;
            bool keptSafe = !AICombatMany.FilterClearMove(dodging: false, keepsClear: true, ref kx, ref ky);
            float dx = 1f, dy = 0f;
            bool keptDodge = !AICombatMany.FilterClearMove(dodging: true, keepsClear: false, ref dx, ref dy);
            Program.Check(!waitT.Hazard && waitT.ShotGateOk && moveT.Hazard && !moveT.ShotGateOk
                && oWaitMelee.Mode == ManyMode.Melee && !oWaitMelee.Dodging
                && oWaitShoot.Shoot && !oWaitShoot.Dodging
                && oMove.Dodging && oMove.MoveY > 0.5f
                && stoppedUnsafe && fx == 0f && fy == 0f && keptSafe && kx == 1f && keptDodge && dx == 1f,
                $"COHF E1.1 ApplyRangeDodgeThreat + FilterClearMove: Waits preserves approach/shotGate (haz={waitT.Hazard}, shoot={oWaitShoot.Shoot}), moving dodge steps sideways (my={oMove.MoveY:F2}), lane-entry stopped ({stoppedUnsafe})");
        }

        // ---- E1.2 cannotflee ④ ranged-pursuit 1v1 close scope + PursuitHolds release
        {
            var shot = new RangeProfile { Tell = 0.5f, CooldownMin = 2.0f, CooldownMax = 3.0f };
            var cClose1 = AICombatFlee.RangedPursuitCost(AICombatFlee.PursuitIn(5.0f, CP.Walk, 5.0f, 15f, 10f, false, shot, 40, threats: 1), CP);
            var cFar1 = AICombatFlee.RangedPursuitCost(AICombatFlee.PursuitIn(8.0f, CP.Walk, 5.0f, 15f, 10f, false, shot, 40, threats: 1), CP);
            var cFar2 = AICombatFlee.RangedPursuitCost(AICombatFlee.PursuitIn(8.5f, CP.Walk, 5.0f, 15f, 10f, false, shot, 40, threats: 1), CP);
            var cMany = AICombatFlee.RangedPursuitCost(AICombatFlee.PursuitIn(2.0f, CP.Walk, 5.0f, 15f, 10f, false, shot, 40, threats: 2), CP);
            bool hClose = AICombatFlee.PursuitHolds(true, true, true, 5.0f, CP.Walk, CP, dist: 5.0f, threats: 1);
            bool hFar = AICombatFlee.PursuitHolds(true, true, true, 5.0f, CP.Walk, CP, dist: 8.0f, threats: 1);
            bool hMany = AICombatFlee.PursuitHolds(true, true, true, 5.0f, CP.Walk, CP, dist: 2.0f, threats: 2);
            Program.Check(AICombatFlee.Pursued(cClose1, 60) && !AICombatFlee.Pursued(cFar1, 60) && !AICombatFlee.Pursued(cFar2, 60) && !AICombatFlee.Pursued(cMany, 60)
                && hClose && !hFar && !hMany,
                $"COHF E1.2 ranged-pursuit: 1v1 close blocked (dmg={cClose1.Damage:F0}), dist>=8 allowed ({cFar1.Damage:F0}/{cFar2.Damage:F0}), multi-foe allowed ({cMany.Damage:F0}), PursuitHolds releases on dist/threats");
        }

        // ---- E1.3 one-sided no-damage stuck + RestartProgressClock + CannotFlee/measure guards
        {
            var st = new CombatScriptState(21);
            st.BeginFight(1, 0f);
            st.TakeOver(10f);
            st.Progress(-2, 0, false, 10f);
            st.Progress(-2, 0, true, 15f);
            bool before12 = st.Stuck(21.9f, CP);
            bool at12 = st.Stuck(22.0f, CP) && st.StuckIsOneSided(22.0f, CP);
            bool inMeasure = st.Stuck(22.0f, CP, -1f, measure: true);
            st.Progress(-2, 30, false, 22f); // dealt damage in ManyFight
            st.Progress(-2, 30, true, 25f);
            bool afterDealt = st.Stuck(33.9f, CP);
            bool at34 = st.Stuck(34.0f, CP) && st.StuckIsOneSided(34.0f, CP);
            st.LatchCannotFlee("①", 34f, CP);
            bool blockedByLatch = st.StuckIsOneSided(34.5f, CP);
            st.CannotFleeUntil = -1f;
            st.RestartProgressClock(35f);
            bool afterRestart = st.Stuck(36f, CP);
            // Switching targetId (e.g. 1:1 -> ManyFight -2) does not advance LastDealtAt
            var sw = new CombatScriptState(22);
            sw.BeginFight(1, 0f);
            sw.TakeOver(0f);
            sw.Progress(10, 100, false, 0f);
            sw.Progress(-2, 0, true, 6f);
            bool switchNoFakeDealt = sw.Stuck(12.1f, CP) && sw.StuckIsOneSided(12.1f, CP);
            Program.Check(!before12 && at12 && !inMeasure && !afterDealt && at34 && !blockedByLatch && !afterRestart && switchNoFakeDealt,
                "COHF E1.3 one-sided stuck: 12s hurt-without-dealing triggers escape, dealt damage resets clock, measure/CannotFlee/RestartProgressClock guard it, targetId switch does not fake dealt damage");
        }

        // ---- E1.4 multi-foe one-swing-left (OthersIn distinguishes 1v1 with ally threats vs merged multi-foe) + E1.5 RetreatRecord
        {
            var single1 = new CombatEscapeFacts { Threats = 1, TargetHitsToKill = 1, WorstHitsICanTake = 1, SumHitsToKill = 1, HasEngageClock = true, EngageElapsed = 1f };
            var singleWithAllyThreats = new CombatEscapeFacts { Threats = 3, TargetHitsToKill = 1, WorstHitsICanTake = 1, SumHitsToKill = 1, HasEngageClock = true, EngageElapsed = 1f, OthersIn = false };
            var two1Each = AICombatDecide.ManyEscape(single1, 1, 1, 1);
            var fiveFoes = AICombatDecide.ManyEscape(single1, 1, 15, 4);
            var othersDead = AICombatDecide.ManyEscape(single1, 1, 0, 1);
            var cSingle = AICombatDecide.EscapeRule(single1, CP);
            var cSingleAlly = AICombatDecide.EscapeRule(singleWithAllyThreats, CP);
            var cTwo = AICombatDecide.EscapeRule(two1Each, CP);
            var cFive = AICombatDecide.EscapeRule(fiveFoes, CP);
            var cLast = AICombatDecide.EscapeRule(othersDead, CP);
            Program.Check(cSingle.Fight && cSingle.Rule == "one-swing-left"
                && cSingleAlly.Fight && cSingleAlly.Rule == "one-swing-left"
                && two1Each.OthersIn && !cTwo.Fight && cTwo.Rule == "one-hit-down"
                && fiveFoes.OthersIn && !cFive.Fight && cFive.Rule == "one-hit-down"
                && cLast.Fight && cLast.Rule == "one-swing-left",
                $"COHF E1.4 multi-foe one-swing-left: 1v1={cSingle.Rule}, 1v1+allyThreats={cSingleAlly.Rule}, 2x1swing={cTwo.Rule}, 5foes={cFive.Rule}, othersDead={cLast.Rule}");

            int said = -1;
            var stayA = new CombatCall { Decided = true, Fight = true, Rule = "one-swing-left" };
            var stayB = new CombatCall { Decided = true, Fight = true, Rule = "ranged-pursuit" };
            bool r1 = AICombatDecide.RetreatRecord(ref said, "", stayA, false, out bool a1);
            bool r2 = AICombatDecide.RetreatRecord(ref said, "one-swing-left:fight", stayB, false, out bool a2);
            bool r3 = AICombatDecide.RetreatRecord(ref said, "ranged-pursuit:fight", stayB, false, out _);
            Program.Check(r1 && !a1 && r2 && !a2 && !r3,
                "COHF E1.5 RetreatRecord: stay->stay rule transition records once and suppresses duplicate same-rule stay");
        }

        // ---- E2 PickFoodOrPotion & StepHealRule active burn DotNow handling
        {
            // Kept instant potion rescue under lethal burn (hp=50 <= dot=52, potion line=35 < 50 -> keptQuick)
            var rescueList = new List<CombatFood>
            {
                new CombatFood { Id = "SlowSoup", Heal = 45, HealsOverTime = true, Medicine = false },
                new CombatFood { Id = "RescuePotion", Heal = 45, HealsOverTime = false, Medicine = true },
            };
            int kBurn = AICombatDecide.PickFoodOrPotion(rescueList, hp: 50, maxHp: 100, missing: 50, CP, out _, () => 0f, oneHit: 0, dotPending: 52);
            int kNoBurn = AICombatDecide.PickFoodOrPotion(rescueList, hp: 50, maxHp: 100, missing: 50, CP, out _, () => 0f, oneHit: 0, dotPending: 0);
            // Non-lethal high burn waste relaxation: hp=60, maxHp=180, missing=120, bigFood=150 (>120); with dot=52 -> hp-dot=8 <= 63 -> effMissing=172 -> picks bigFood
            var bigFood = new List<CombatFood> { new CombatFood { Id = "BigMeal", Heal = 150, HealsOverTime = true, Medicine = false } };
            int kRelax = AICombatDecide.PickFoodOrPotion(bigFood, hp: 60, maxHp: 180, missing: 120, CP, out _, () => 0f, oneHit: 0, dotPending: 52);
            int kStrict = AICombatDecide.PickFoodOrPotion(bigFood, hp: 60, maxHp: 180, missing: 120, CP, out _, () => 0f, oneHit: 0, dotPending: 0);
            Program.Check(kBurn == 1 && kNoBurn == 0 && kRelax == 0 && kStrict == -1,
                $"COHF E2 PickFoodOrPotion dotPending: lethal burn rescues with instant potion over slow HoT ({kBurn}/{kNoBurn}), high burn relaxes waste ({kRelax}/{kStrict})");

            // StepHealRule: hp=80/180 (44% > 35%), food=150 (missing=100 < 0.8*150=120 -> -1 without burn); dotPending=52 -> hp-dot=28<=63 -> picks food (LowRule), HoT pending remains separate
            var stepFoods = new List<(int row, int heal, bool hot)> { (0, 150, false) };
            int sNoBurn = StepHealRule.Pick(stepFoods, 80, 180, 80f / 180f, 0, 0f, 0.35f, 0.8f, 2f, out _, out _, dotPending: 0);
            int sBurn = StepHealRule.Pick(stepFoods, 80, 180, 80f / 180f, 0, 0f, 0.35f, 0.8f, 2f, out string sRule, out _, dotPending: 52);
            Program.Check(sNoBurn == -1 && sBurn == 0 && sRule == StepHealRule.LowRule,
                $"COHF E2 StepHealRule dotPending: skips waste without burn ({sNoBurn}), triggers emergency eat under active burn ({sBurn}, {sRule})");
        }

        // ---- E3.1 AICombatFire.LineShut Grok #23 corner wall blocked + #24 open contrast
        {
            Func<int, int, FireCell> wallAt119 = (x, y) => (x == 119 && y == -55) ? FireCell.Wall : FireCell.Clear;
            bool shut23 = AICombatFire.LineShut(117.50f, -55.09f, 122.9f, -52.1f,
                AICombatFire.CellOf(117.50f), AICombatFire.CellOf(-55.09f),
                AICombatFire.CellOf(122.9f), AICombatFire.CellOf(-52.1f),
                wallAt119, out int hx, out int hy, out var why23);
            bool shut24 = AICombatFire.LineShut(117.50f, -53.0f, 122.9f, -52.1f,
                AICombatFire.CellOf(117.50f), AICombatFire.CellOf(-53.0f),
                AICombatFire.CellOf(122.9f), AICombatFire.CellOf(-52.1f),
                wallAt119, out _, out _, out _);
            Program.Check(shut23 && hx == 119 && hy == -55 && why23 == FireCell.Wall && !shut24,
                $"COHF E3.1 LineShut DDA: Grok #23 corner wall (119,-55) detected ({shut23} at {hx},{hy}), open contrast clear ({!shut24})");
        }

        // ---- E3.2 RangedQuietState 2x in 30s -> 15s pass + immediate release on hit / open RangedAttackingMe
        {
            var rq = default(AICombatScript.RangedQuietState);
            bool s1 = AICombatScript.NoteRangedQuietEnd(ref rq, 10f, CP);
            bool active1 = AICombatScript.RangedQuietActive(rq, 10.5f);
            bool s2 = AICombatScript.NoteRangedQuietEnd(ref rq, 25f, CP);
            bool active2 = AICombatScript.RangedQuietActive(rq, 39.9f);
            bool expired = !AICombatScript.RangedQuietActive(rq, 40.0f);
            bool relHit = AICombatScript.RangedQuietShouldRelease(rq, hitMeAt: 26f, rangedAttackingMe: false, blocked: true);
            bool relOldHit = AICombatScript.RangedQuietShouldRelease(rq, hitMeAt: 24f, rangedAttackingMe: false, blocked: true);
            bool relOpenShot = AICombatScript.RangedQuietShouldRelease(rq, hitMeAt: -999f, rangedAttackingMe: true, blocked: false);
            bool relBlockedShot = AICombatScript.RangedQuietShouldRelease(rq, hitMeAt: -999f, rangedAttackingMe: true, blocked: true);
            var rqWin = default(AICombatScript.RangedQuietState);
            AICombatScript.NoteRangedQuietEnd(ref rqWin, 10f, CP);
            bool sLate = AICombatScript.NoteRangedQuietEnd(ref rqWin, 45f, CP); // > 30s window resets count to 1
            Program.Check(!s1 && !active1 && s2 && active2 && expired && relHit && !relOldHit && relOpenShot && !relBlockedShot && !sLate && rqWin.Count == 1,
                "COHF E3.2 RangedQuietState: 1st end keeps open, 2nd within 30s suppresses 15s, hit/open-shot releases, blocked-shot holds, >30s resets window");
        }

        // ---- E4 BlocksMove segment closest-point grazing + safe tangential detour
        {
            var wall = new List<(int x, int y)> { (0, 0) };
            // Both endpoints outside 3.75, interior of [0, 0.5] grazes < 3.75 (20Hz 1-tick overshoot counterexamples)
            bool graze1 = AIDetonateRules.BlocksMove(-0.375f, 3.74839f, 1f, 0f, wall, 3.75f, AIDetonateRules.FilterMinStep);
            bool graze2 = AIDetonateRules.BlocksMove(-0.25f, 3.745f, 1f, 0f, wall, 3.75f, AIDetonateRules.FilterMinStep);
            // Safe tangential detour staying >= 3.75 everywhere along [0, 0.5]
            bool tangentOut = AIDetonateRules.BlocksMove(-0.25f, 3.80f, 1f, 0f, wall, 3.75f, AIDetonateRules.FilterMinStep);
            bool away = AIDetonateRules.BlocksMove(0f, 3.80f, 1f, 0f, wall, 3.75f, AIDetonateRules.FilterMinStep);
            Program.Check(graze1 && graze2 && !tangentOut && !away
                && Math.Abs(AIDetonateRules.DodgeExitPad - 0.6f) < 1e-4f
                && Math.Abs(AIDetonateRules.FilterMinStep - 0.5f) < 1e-4f,
                $"COHF E4 BlocksMove segment: grazing counterexamples blocked ({graze1}/{graze2}), safe outer tangent/away allowed ({!tangentOut}/{!away})");
        }
    }
}
