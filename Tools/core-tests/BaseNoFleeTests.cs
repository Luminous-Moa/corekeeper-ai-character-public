// BaseNoFleeTests — unit tests for main-base non-boss no-flee, bare-hand combat, entity-level latch, and report wording.
using System;

public static class BaseNoFleeTests
{
    private static CombatGround OpenGround()
    {
        var g = new CombatGround(7);
        g.Build(0f, 0f, 1f, (x, y) => CombatGround.Open);
        return g;
    }

    public static void Run()
    {
        var P = CombatScriptParams.Default;

        // BNF-C1: EngageRule main-base priority, NoDamage exception, boss/weapon order, and non-base non-regression.
        {
            var baseOneHitNoWeapon = AICombatDecide.EngageRule(new CombatEngageFacts
            {
                HasWeapon = false,
                Boss = false,
                NoDamage = false,
                HitsICanTake = 1,
                MaxHpHitsICanTake = 1,
                HitsToKill = 10,
                Avoid = CombatAvoid.Unavoidable,
                RecoveryWait = true,
                BaseFight = true,
            }, P);
            var baseNoDamage = AICombatDecide.EngageRule(new CombatEngageFacts
            {
                HasWeapon = true,
                Boss = false,
                NoDamage = true,
                HitsICanTake = 10,
                HitsToKill = int.MaxValue,
                BaseFight = true,
            }, P);
            var bossNoWeapon = AICombatDecide.EngageRule(new CombatEngageFacts
            {
                HasWeapon = false,
                Boss = true,
                BossAllowed = false,
                BaseFight = false,
            }, P);
            var bossWithWeapon = AICombatDecide.EngageRule(new CombatEngageFacts
            {
                HasWeapon = true,
                Boss = true,
                BossAllowed = false,
                BaseFight = false,
            }, P);
            var outOneHit = AICombatDecide.EngageRule(new CombatEngageFacts
            {
                HasWeapon = true,
                HitsICanTake = 1,
                HitsToKill = 5,
                Avoid = CombatAvoid.Avoidable,
                BaseFight = false,
            }, P);
            var outNoWeapon = AICombatDecide.EngageRule(new CombatEngageFacts
            {
                HasWeapon = false,
                HitsICanTake = 5,
                BaseFight = false,
            }, P);
            var outRecovery = AICombatDecide.EngageRule(new CombatEngageFacts
            {
                HasWeapon = true,
                HitsICanTake = 2,
                MaxHpHitsICanTake = 4,
                HpRatio = 0.5f,
                RecoveryWait = true,
                BaseFight = false,
            }, P);
            Program.Check(
                baseOneHitNoWeapon.Decided && baseOneHitNoWeapon.Fight && baseOneHitNoWeapon.Rule == "base-fight"
                && baseNoDamage.Decided && !baseNoDamage.Fight && baseNoDamage.Rule == "no-damage"
                && bossNoWeapon.Decided && !bossNoWeapon.Fight && bossNoWeapon.Rule == "no-weapon"
                && bossWithWeapon.Decided && !bossWithWeapon.Fight && bossWithWeapon.Rule == "boss"
                && outOneHit.Decided && !outOneHit.Fight && outOneHit.Rule == "one-hit-down"
                && outNoWeapon.Decided && !outNoWeapon.Fight && outNoWeapon.Rule == "no-weapon"
                && outRecovery.Decided && !outRecovery.Fight && outRecovery.Rule == "recovery-wait-flee",
                $"BNF-C1 EngageRule: base={baseOneHitNoWeapon.Rule} noDmg={baseNoDamage.Rule} bossNoW={bossNoWeapon.Rule} bossW={bossWithWeapon.Rule} out={outOneHit.Rule}/{outNoWeapon.Rule}/{outRecovery.Rule}");
        }

        // BNF-C2: EscapeRule main-base suppression, NoDamage exception (Health=false), and non-base non-regression.
        {
            var baseSuppressed = AICombatDecide.EscapeRule(new CombatEscapeFacts
            {
                Threats = 2,
                WorstHitsICanTake = 1,
                TargetHitsToKill = 10,
                SumHitsToKill = 20,
                WeaponBroken = true,
                OverlapFatal = true,
                OverlapWhy = "겹침",
                ExitClosing = true,
                ExitClosingWhy = "닫힘",
                DangerReopened = true,
                NewFoeOneHitDown = true,
                HasEngageClock = true,
                EngageElapsed = 20f,
                BaseFight = true,
                NoDamage = false,
            }, P);
            var baseNoDamage = AICombatDecide.EscapeRule(new CombatEscapeFacts
            {
                Threats = 1,
                WorstHitsICanTake = 5,
                TargetHitsToKill = int.MaxValue,
                BaseFight = true,
                NoDamage = true,
            }, P);
            var outBroken = AICombatDecide.EscapeRule(new CombatEscapeFacts
            {
                Threats = 1,
                WeaponBroken = true,
                OtherWeapon = false,
                WorstHitsICanTake = 5,
                BaseFight = false,
            }, P);
            var outOneHit = AICombatDecide.EscapeRule(new CombatEscapeFacts
            {
                Threats = 1,
                WorstHitsICanTake = 1,
                TargetHitsToKill = 5,
                HasEngageClock = true,
                EngageElapsed = 1f,
                BaseFight = false,
            }, P);
            var outOverlap = AICombatDecide.EscapeRule(new CombatEscapeFacts
            {
                Threats = 2,
                WorstHitsICanTake = 3,
                OverlapFatal = true,
                OverlapWhy = "겹침",
                BaseFight = false,
            }, P);
            Program.Check(
                !baseSuppressed.Decided
                && baseNoDamage.Decided && !baseNoDamage.Fight && !baseNoDamage.Health && baseNoDamage.Rule == "no-damage"
                && outBroken.Decided && !outBroken.Fight && outBroken.Rule == "weapon-broken"
                && outOneHit.Decided && !outOneHit.Fight && outOneHit.Rule == "one-hit-down"
                && outOverlap.Decided && !outOverlap.Fight && outOverlap.Rule == "overlap-fatal",
                $"BNF-C2 EscapeRule: baseSuppressed={baseSuppressed.Decided} baseNoDmg={baseNoDamage.Rule}(health={baseNoDamage.Health}) out={outBroken.Rule}/{outOneHit.Rule}/{outOverlap.Rule}");
        }

        // BNF-C3: GuardRule and GuardHelpStop for main-base mate-guard fights.
        {
            var gBase = AICombatDecide.GuardRule(new CombatEngageFacts
            {
                OnlyOthers = true,
                HasWeapon = false,
                Boss = false,
                NoDamage = false,
                HitsICanTake = 1,
                MaxHpHitsICanTake = 1,
                RecoveryWait = true,
                BaseFight = true,
            }, P);
            var gBaseNoDmg = AICombatDecide.GuardRule(new CombatEngageFacts
            {
                OnlyOthers = true,
                HasWeapon = true,
                Boss = false,
                NoDamage = true,
                BaseFight = true,
            }, P);
            var gBaseBoss = AICombatDecide.GuardRule(new CombatEngageFacts
            {
                OnlyOthers = true,
                HasWeapon = true,
                Boss = true,
                BaseFight = true,
            }, P);
            bool stopBase = AICombatDecide.GuardHelpStop(1, 20f, P, rangedKiteOnly: false, baseFight: true);
            bool stopOut = AICombatDecide.GuardHelpStop(1, 20f, P, rangedKiteOnly: false, baseFight: false);
            Program.Check(
                gBase.Decided && gBase.Fight && gBase.Rule == "guard-help-base"
                && gBaseNoDmg.Decided && !gBaseNoDmg.Fight && gBaseNoDmg.Rule == "no-damage"
                && gBaseBoss.Decided && !gBaseBoss.Fight && gBaseBoss.Rule == "boss"
                && !stopBase && stopOut,
                $"BNF-C3 GuardRule/GuardHelpStop: base={gBase.Rule} noDmg={gBaseNoDmg.Rule} boss={gBaseBoss.Rule} stopBase={stopBase} stopOut={stopOut}");
        }

        // BNF-C4: Entity-level BaseFoes latch, IsSafeCombat/Stuck interaction, CancelBaseGeneralFlight, and BeginFight reset.
        {
            var st = new CombatScriptState(1);
            st.BeginFight(1, 0f);
            var bossKey = new CombatEntityKey(10, 1);
            var foeA = new CombatEntityKey(20, 1);
            var foeB = new CombatEntityKey(30, 1);
            st.NoteBaseFoe(bossKey, inBase: true, boss: true);
            st.NoteBaseFoe(foeA, inBase: true, boss: false);
            bool bossIgnored = !st.IsBaseFoe(bossKey) && st.IsBaseFoe(foeA);

            st.InCharge = true;
            st.TookAt = 0f;
            st.CannotFleeUntil = 100f;
            st.RangedKiteOnly = true;
            st.HitsICanTakeNow = 1;
            st.EngageStartedAt = 0f;
            st.SyncActiveBaseFight(new[] { foeA, foeB });
            bool latched = st.BaseFight && !st.RangedKiteOnly;
            bool safeOff = !st.IsSafeCombat(5f, P);
            st.Progress(20, 100, false, 0f);
            bool stuckActive = st.Stuck(P.StuckReleaseSeconds + 1f, P);

            // Once latched foeA dies and only outside foeB remains, BaseFight drops immediately.
            st.SyncActiveBaseFight(new[] { foeB });
            bool releasedOnDeath = !st.BaseFight;

            // CancelBaseGeneralFlight cancels general flights but preserves boss / no-damage / stuck exceptions.
            st.SyncActiveBaseFight(new[] { foeA });
            st.FleeOrder = true;
            st.FleeRetry = true;
            st.HoldNoStrike = true;
            st.RespawnEvacuate = true;
            st.CannotFleeUntil = 100f;
            bool canceledGeneral = st.CancelBaseGeneralFlight(10f)
                && !st.FleeOrder && !st.FleeRetry && !st.HoldNoStrike && !st.RespawnEvacuate && !st.CannotFlee(10f);

            st.FleeOrder = true; st.BossFlee = true;
            bool keptBoss = !st.CancelBaseGeneralFlight(11f) && st.FleeOrder;
            st.BossFlee = false;

            st.FleeOrder = true; st.FleeByBoss = true;
            bool keptBossRetreat = !st.CancelBaseGeneralFlight(11.5f) && st.FleeOrder;
            st.FleeByBoss = false;

            st.FleeOrder = true; st.BossAllowed = true;
            bool keptBossAllowed = !st.CancelBaseGeneralFlight(11.8f) && st.FleeOrder;
            st.BossAllowed = false;

            st.FleeOrder = true; st.FleeByNoDamage = true;
            bool keptNoDamage = !st.CancelBaseGeneralFlight(12f) && st.FleeOrder;
            st.FleeByNoDamage = false;

            st.FleeOrder = true; st.FleeByStuck = true;
            bool keptStuck = !st.CancelBaseGeneralFlight(13f) && st.FleeOrder;

            // GuardOnly under BaseFight still triggers the 15s Stuck safety valve, and dropping an outside-base foe's aggro releases BaseFight immediately.
            st.GuardOnly = true;
            st.Progress(20, 100, false, 14f);
            bool guardStuckActive = st.Stuck(14f + P.StuckReleaseSeconds + 1f, P);
            st.SyncActiveBaseFight(Array.Empty<CombatEntityKey>());
            bool releasedOnAggroDrop = !st.BaseFight;

            st.ClearFleeReasons();
            bool clearedReasons = !st.FleeByNoDamage && !st.FleeByStuck && !st.FleeByBoss;

            st.BareHand = true;
            st.FleeByBoss = true;
            st.BeginFight(2, 30f);
            bool resetClean = st.BaseFoes.Count == 0 && !st.BaseFight && !st.BareHand && !st.FleeByNoDamage && !st.FleeByStuck && !st.FleeByBoss;

            Program.Check(
                bossIgnored && latched && safeOff && stuckActive && releasedOnDeath
                && canceledGeneral && keptBoss && keptBossRetreat && keptBossAllowed && keptNoDamage && keptStuck
                && guardStuckActive && releasedOnAggroDrop && clearedReasons && resetClean,
                $"BNF-C4 BaseFoes lifecycle: bossIgn={bossIgnored} latched={latched} safeOff={safeOff} stuck={stuckActive}/{guardStuckActive} rel={releasedOnDeath}/{releasedOnAggroDrop} cancel={canceledGeneral} kept={keptBoss}/{keptBossRetreat}/{keptBossAllowed}/{keptNoDamage}/{keptStuck} clear={clearedReasons} reset={resetClean}");
        }

        // BNF-C5: Bare-hand PerSwing calculation and 3-body (melee/jump/commit) SwingReachOverride without mutating profiles.
        {
            var bareZeroRed = AICombatFacts.PerSwing(new CombatDealtIn { WeaponBase = 10, HasReduction = true, Reduction = 0 });
            var bareHighRed = AICombatFacts.PerSwing(new CombatDealtIn { WeaponBase = 10, HasReduction = true, Reduction = 15, MinPerHit = 0 });
            bool dmgOk = !bareZeroRed.NoDamage && bareZeroRed.PerSwingLow > 0 && bareHighRed.NoDamage;

            var g = OpenGround();
            float origBodyReach = P.SwingReach, origBodyMin = P.StrikeMinTiles;
            float origJumpReach = JumpProfile.Red.SwingReach, origCommitReach = CommitProfile.Brute.SwingReach;

            var bMemFar = new CombatBodyMemory();
            var bFar = AICombatBody.Step(new CombatBodyIn
            {
                Now = 1f, MeX = 0f, MeY = 0f, HasTarget = true, FoeX = 1.20f, FoeY = 0f,
                Zone = 0.8f, TargetsMe = false, SwingLeft = 0f, SwingLen = 0.4f, HandReady = true, Ground = g,
                Foe = new CombatFoeRead { Dist = 1.20f, CooldownLeft = 2f, Anticipation = 0.5f, CooldownMin = 1f, SinceTellEnd = -1f, HitMeAgo = -1f },
                SwingReachOverride = P.BareHandSwingReach, StrikeMinOverride = P.BareHandStrikeMinTiles,
            }, bMemFar, P);
            var bMemNear = new CombatBodyMemory();
            var bNear = AICombatBody.Step(new CombatBodyIn
            {
                Now = 1f, MeX = 0f, MeY = 0f, HasTarget = true, FoeX = 0.95f, FoeY = 0f,
                Zone = 0.8f, TargetsMe = false, SwingLeft = 0f, SwingLen = 0.4f, HandReady = true, Ground = g,
                Foe = new CombatFoeRead { Dist = 0.95f, CooldownLeft = 2f, Anticipation = 0.5f, CooldownMin = 1f, SinceTellEnd = -1f, HitMeAgo = -1f },
                SwingReachOverride = P.BareHandSwingReach, StrikeMinOverride = P.BareHandStrikeMinTiles,
            }, bMemNear, P);

            var jMemFar = new CombatJumpMemory();
            var jFar = AICombatJump.Step(new CombatJumpIn
            {
                Now = 1f, Me = new V2(0f, 0f), Foe = new V2(1.20f, 0f), HasTarget = true,
                Phase = CombatJumpPhase.Ready, Walk = P.Walk, Ground = g, HandReady = true,
                SwingReachOverride = P.BareHandSwingReach,
            }, jMemFar, JumpProfile.Red);
            var jMemNear = new CombatJumpMemory();
            var jNear = AICombatJump.Step(new CombatJumpIn
            {
                Now = 1f, Me = new V2(0f, 0f), Foe = new V2(0.95f, 0f), HasTarget = true,
                Phase = CombatJumpPhase.Ready, Walk = P.Walk, Ground = g, HandReady = true,
                SwingReachOverride = P.BareHandSwingReach,
            }, jMemNear, JumpProfile.Red);

            var cMemFar = new CommitBodyMemory();
            var cFar = AICombatCommit.Step(new CommitBodyIn
            {
                Now = 1f, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(1.20f, 0f),
                View = new ChargeView { phase = ChargePhase.Vulnerable, vulnLeft = 3.0f, capOff = true, pos = new V2(1.20f, 0f), dir = new V2(-1f, 0f) },
                CapOff = true, Ground = g, HandReady = true, Mode = CommitMode.Fight,
                SwingReachOverride = P.BareHandSwingReach,
            }, cMemFar, CommitProfile.Brute);
            var cMemNear = new CommitBodyMemory();
            var cNear = AICombatCommit.Step(new CommitBodyIn
            {
                Now = 1f, Me = new V2(0f, 0f), HasTarget = true, Foe = new V2(0.95f, 0f),
                View = new ChargeView { phase = ChargePhase.Vulnerable, vulnLeft = 3.0f, capOff = true, pos = new V2(0.95f, 0f), dir = new V2(-1f, 0f) },
                CapOff = true, Ground = g, HandReady = true, Mode = CommitMode.Fight,
                SwingReachOverride = P.BareHandSwingReach,
            }, cMemNear, CommitProfile.Brute);

            bool profilesUnchanged = P.SwingReach == origBodyReach && P.StrikeMinTiles == origBodyMin
                && JumpProfile.Red.SwingReach == origJumpReach && CommitProfile.Brute.SwingReach == origCommitReach;

            Program.Check(
                dmgOk && profilesUnchanged
                && bFar.State == CombatBodyState.Approach && bNear.State == CombatBodyState.Strike && bNear.Primary
                && jFar.State == CombatJumpState.Approach && jNear.State == CombatJumpState.Strike && jNear.Primary
                && cFar.State == CommitBodyState.Close && cNear.State == CommitBodyState.Punish && cNear.Primary,
                $"BNF-C5 bare-hand damage & 3-body reach: dmg={dmgOk} body={bFar.State}/{bNear.State} jump={jFar.State}/{jNear.State} commit={cFar.State}/{cNear.State} unmut={profilesUnchanged}");
        }

        // BNF-C6: CombatUnwinnableFled rendering in-base vs outside-base.
        {
            string baseNamed = AIReportEvents.RenderEvent(EventRecord.CombatUnwinnableFled("철갑적", 10, 20, inBase: true), 0, 0);
            string baseAnon = AIReportEvents.RenderEvent(EventRecord.CombatUnwinnableFled("", 10, 20, inBase: true), 0, 0);
            string exempt = AIReportEvents.RenderEvent(EventRecord.CombatUnwinnableFled("철갑적", 10, 20, inBase: false, noAvoid: true), 0, 0);
            Program.Check(exempt.Contains("철갑적") && !exempt.Contains("(120초 회피)"), "BNF exempt goal reports the flight without avoidance");
            string outNamed = AIReportEvents.RenderEvent(EventRecord.CombatUnwinnableFled("철갑적", 10, 20, inBase: false), 0, 0);
            Program.Check(
                baseNamed == "(10,20) 근처에서 감당 못 할 강적(철갑적)을 만나 물러남"
                && baseAnon == "(10,20) 근처에서 감당 못 할 강적을 만나 물러남"
                && outNamed == "(10,20) 근처에서 감당 못 할 강적(철갑적)을 만나 물러남(120초 회피)",
                $"BNF-C6 CombatUnwinnableFled render: '{baseNamed}' | '{baseAnon}' | '{outNamed}'");
        }

        // BNF-C7: Latched base-foe engagement outside base includes host/ally targeting (TargetsMate / TargetsMateAt within TargetHoldSeconds).
        {
            string senseSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AICombatSense.cs"));
            string brainSrc = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.CombatScript.cs"));
            bool senseTracksMate = senseSrc.Contains("f.TargetsMate = hasTarget && tgt != Entity.Null && tgt != player && em.Exists(tgt) && em.HasComponent<PlayerGhost>(tgt);")
                && senseSrc.Contains("if (f.TargetsMate) f.TargetsMateAt = now;");
            bool brainUsesMate = brainSrc.Contains("private static bool CombatScriptFoeAggroActive(")
                && brainSrc.Contains("|| f.TargetsMate")
                && brainSrc.Contains("|| (f.TargetsMateAt > -900f && now - f.TargetsMateAt <= P.TargetHoldSeconds)")
                && brainSrc.Contains("bool aggroOn = CombatScriptFoeAggroActive(bf, st, bkey, now, P);");
            Program.Check(senseTracksMate && brainUsesMate,
                $"BNF-C7 latched base foe mate-aggro wiring: sense={senseTracksMate} brain={brainUsesMate}");
        }
    }
}
