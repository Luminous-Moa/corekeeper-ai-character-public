// CBH — unit, scene, and contract tests for combat behavior judgment bundles (1-8), unified 1-hit/2-hits-left boundary (0ad1b),
// and independent code review delta regressions (CB-C1..CB-C10, CB-S1).
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;

public static class CombatBehaviorTests
{
    static readonly CombatScriptParams P = CombatScriptParams.Default;
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        Test0ad1b_UnifiedOneHitBoundary();
        TestBundle1_ManyFightOnRangedStuck();
        TestBundle2_CannotFleeLifecycleAndPending();
        TestBundle3_LocalDetourAndGuardApproachHold();
        TestBundle4_GenericJumpSoftTrade();
        TestBundle5_NonTargetPassByBossDodge();
        TestBundle6_WeaponAttributionAndRangedShotPer();
        TestBundle7_MultiThreatShortWindow();
        TestBundle8_Grok103WallCornerAndPoisonBurn();
        TestLive1220_Bundle1_LiveProjectiles();
        TestLive1220_Bundle2_BossLarvaPassBy();
        TestLive1220_Bundle3_TellSidestepAndRangedGuard();
        TestLive1220_Bundle4_JumpSlowGround();
        TestLive1220_Bundle5_QuietLethalBurnLog();
        TestLive1220_Bundle6_EmergencyGapEscape();
    }

    static CombatGround MakeGround(float cx, float cy, Func<int, int, byte> cellAt, Func<int, int, bool> slowAt = null)
    {
        var g = new CombatGround(7);
        g.Build(cx, cy, 0f, cellAt, slowAt);
        return g;
    }

    static void Test0ad1b_UnifiedOneHitBoundary()
    {
        // EngageRule, EscapeRule, and HeldLeave all leave via one-hit-down when HitsICanTake <= 1 and HitsToKill >= 2.
        var eng2 = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, HitsToKill = 2, Avoid = CombatAvoid.Avoidable }, P);
        var esc2 = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, WorstHitsICanTake = 1, TargetHitsToKill = 2, SumHitsToKill = 2, HasEngageClock = true, EngageElapsed = 2f }, P);
        var hl2 = AICombatDecide.HeldLeave(1, 2, P);
        Program.Check(eng2.Decided && !eng2.Fight && eng2.Rule == "one-hit-down"
            && esc2.Decided && !esc2.Fight && esc2.Rule == "one-hit-down"
            && hl2.Decided && !hl2.Fight && hl2.Rule == "one-hit-down",
            "CBH 0ad1b: EngageRule, EscapeRule, and HeldLeave uniformly leave via one-hit-down at HitsICanTake=1, HitsToKill=2");

        // 4 exceptions preserved; one-swing blocked by OtherThreats or ImminentHit.
        var eng1Solo = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, HitsToKill = 1 }, P);
        var eng1Other = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, HitsToKill = 1, OtherThreats = true }, P);
        var eng1Imm = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, HitsToKill = 1, ImminentHit = true }, P);
        var engCF = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, HitsToKill = 3, CannotFlee = true }, P);
        var engPurs = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, HitsToKill = 3, Pursued = true }, P);
        var engKite = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, HitsToKill = 3, RangedKiteOk = true }, P);
        Program.Check(eng1Solo.Fight && eng1Solo.Rule == "one-swing"
            && !eng1Other.Fight && eng1Other.Rule == "one-hit-down"
            && !eng1Imm.Fight && eng1Imm.Rule == "one-hit-down"
            && engCF.Fight && engCF.Rule == "cannot-flee"
            && engPurs.Fight && engPurs.Rule == "ranged-pursuit"
            && engKite.Fight && engKite.Rule == "ranged-one-hit-kite",
            "CBH 0ad1b: EngageRule keeps 4 exceptions and gates one-swing on !OtherThreats && !ImminentHit");

        var esc1Imm = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, WorstHitsICanTake = 1, TargetHitsToKill = 1, SumHitsToKill = 1, ImminentHit = true }, P);
        Program.Check(esc1Imm.Decided && !esc1Imm.Fight && esc1Imm.Rule == "one-hit-down",
            "CBH 0ad1b: EscapeRule blocks one-swing-left when ImminentHit is true");

        // CB-C5: HeldLeave passes true sumHitsToKill, imminentHit, and rangedKiteSafe so multi-threat 1-swing target leaves.
        var hlMulti1 = AICombatDecide.HeldLeave(1, 1, threats: 2, othersIn: true, sumHitsToKill: 5, imminentHit: false, rangedKiteSafe: false, P);
        var hlSoloImm = AICombatDecide.HeldLeave(1, 1, threats: 1, othersIn: false, sumHitsToKill: 1, imminentHit: true, rangedKiteSafe: false, P);
        var hlSoloKite = AICombatDecide.HeldLeave(1, 5, threats: 1, othersIn: false, sumHitsToKill: 5, imminentHit: false, rangedKiteSafe: true, P);
        var hlSolo1Safe = AICombatDecide.HeldLeave(1, 1, threats: 1, othersIn: false, sumHitsToKill: 1, imminentHit: false, rangedKiteSafe: false, P);
        Program.Check(hlMulti1.Decided && !hlMulti1.Fight && hlMulti1.Rule == "one-hit-down"
            && hlSoloImm.Decided && !hlSoloImm.Fight && hlSoloImm.Rule == "one-hit-down"
            && !hlSoloKite.Decided && !hlSolo1Safe.Decided,
            "CBH CB-C5 HeldLeave: multi-threat 1-swing target leaves (sum=5), solo imminentHit leaves, safe ranged kite and safe solo 1-swing stay");

        // ManyEscape never drops a live 1-swing lethal threat; only targetGone drops it.
        var baseOne = new CombatEscapeFacts { Threats = 2, TargetHitsToKill = 1, WorstHitsICanTake = 1, SumHitsToKill = 1 };
        var mergedAlive = AICombatDecide.ManyEscape(baseOne, 4, 3, 1, targetGone: false);
        var mergedGone = AICombatDecide.ManyEscape(baseOne, 4, 3, 1, targetGone: true);
        Program.Check(!AICombatDecide.TargetDone(1, false) && AICombatDecide.TargetDone(1, true)
            && mergedAlive.WorstHitsICanTake == 1 && mergedAlive.SumHitsToKill == 4
            && mergedGone.WorstHitsICanTake == 4 && mergedGone.SumHitsToKill == 3,
            "CBH 0ad1b: ManyEscape preserves live 1-swing lethal target and drops only targetGone");
    }

    static void TestBundle1_ManyFightOnRangedStuck()
    {
        var mm = new ManyMemory();
        mm.NoteShots(0, 10f);
        mm.NoteShots(1, 10.5f);
        bool stuckAt8 = mm.RangedStuck(18.6f, false, P);
        mm.ResetRangedStuck(1);
        bool clearedImmediately = !mm.RangedStuck(18.65f, false, P) && !mm.RangedStuck(30f, false, P);
        mm.NoteShots(2, 20f);
        bool notYet = !mm.RangedStuck(27.5f, false, P);
        bool stuckAgain = mm.RangedStuck(28.1f, false, P);
        Program.Check(stuckAt8 && clearedImmediately && notYet && stuckAgain,
            "CBH B1: ManyMemory.ResetRangedStuck consumes stuck stretch until a new shot fires and another 8s elapses");

        string many = Src("AICombatScriptSkill.Many.cs"), flee = Src("AICombatScriptSkill.Flee.cs"), skill = Src("AICombatScriptSkill.cs");
        Program.Check(many.Contains("if (_st.CannotFlee(now) && _st.HasArm)") && many.Contains("ResetFightOnClocks(now);")
            && flee.Contains("ResetFightOnClocks(now);")
            && skill.Contains("_mm.ResetRangedStuck(_st.Shots);"),
            "CBH B1 wiring: ManyFight, Leave, CannotFleeAnswer, and FleeCannot share ResetFightOnClocks without Idle loops");
    }

    static void TestBundle2_CannotFleeLifecycleAndPending()
    {
        var st = new CombatScriptState(1);
        st.BeginFight(10, 5f);
        st.LatchFleePending("① pending", 10f, P);
        bool pendingIsolated = st.FleePending(10.1f) && !st.CannotFlee(10.1f) && !st.FleePending(10.3f);

        st.LatchCannotFlee("① no way", 12f, P, 0f, 0f);
        bool noProbeClose = !st.CanProbeCannotFleeReopen(1.5f, 0f, 14f, P);
        bool noProbeSoon = !st.CanProbeCannotFleeReopen(3.0f, 0f, 13f, P);
        bool canProbe = st.CanProbeCannotFleeReopen(2.5f, 0f, 13.6f, P);
        st.NoteCannotFleeProbe(13.6f);
        bool throttled = !st.CanProbeCannotFleeReopen(3.5f, 0f, 14.2f, P);

        st.BeginFight(11, 15f);
        bool clearedNewFight = !st.CannotFlee(15.1f) && !st.FleePending(15.1f) && st.CannotFleeFightN == -1;
        Program.Check(pendingIsolated && noProbeClose && noProbeSoon && canProbe && throttled && clearedNewFight,
            "CBH B2: FleePending separated from CannotFlee, reopen probe requires >=2 tiles & >=1.5s, BeginFight clears general CannotFlee");

        // CB-C1, CB-C2, CB-C3 contracts:
        // - Leave FleePending resets fightOn clocks so next tick does not re-trigger Stuck() into false 2-repeat mode end
        // - Per-agent AIBodyPlans.Ticket.FightN replaces process-global _fleePlanFightN and logs st.FleePendingWhy
        // - All 5 combat bodies enforce !_st.FleePending(now) attack block
        string skill = Src("AICombatScriptSkill.cs"), rules = Src("AICombatRules.cs"), flee = Src("AICombatScriptSkill.Flee.cs"),
            many = Src("AICombatScriptSkill.Many.cs"), jump = Src("AICombatScriptSkill.Jump.cs"),
            commit = Src("AICombatScriptSkill.Commit.cs"), shoot = Src("AICombatScriptSkill.Shoot.cs"),
            plans = Src("AIBodyPlans.cs");
        int iPending = skill.IndexOf("if (_st.FleePending(now))", StringComparison.Ordinal);
        int iPendingReset = iPending > 0 ? skill.IndexOf("if (fightOn) ResetFightOnClocks(now);", iPending, StringComparison.Ordinal) : -1;
        int iCannot = skill.IndexOf("if (!_st.HasArm && _st.CannotFlee(now)", StringComparison.Ordinal);
        Program.Check(iPending > 0 && iPendingReset > iPending && iPendingReset < iCannot && rules.Contains("TryReopenCannotFlee(")
            && !flee.Contains("_fleePlanFightN") && plans.Contains("public int FightN = -1;") && flee.Contains("ft.FightN != fightN") && flee.Contains("why='{st.FleePendingWhy}'")
            && many.Contains("!_st.FleePending(now)") && jump.Contains("bool fleePending = _st.FleePending(now);") && jump.Contains("&& !fleePending")
            && commit.Contains("bool fleePending = _st.FleePending(now);") && commit.Contains("!fleePending && o.Primary")
            && shoot.Contains("NoStrike = _st.FleeRetry || _st.FleePending(now)"),
            "CBH CB-C1/C2/C3: Leave FleePending resets fightOn clocks, per-agent Ticket.FightN & FleePendingWhy log, and all 5 bodies block attacks during FleePending");
    }

    static void TestBundle3_LocalDetourAndGuardApproachHold()
    {
        // Workbench/object blocking direct step at (1,0), open corridor around north (0,1)->(1,1)->(2,1)
        var g = MakeGround(0f, 0f, (x, y) => (x == 1 && y == 0) || (x == 1 && y == -1) ? CombatGround.Object : CombatGround.Open);
        var scratch = new AICombatBody.LocalAttackPathScratch();
        var path = new List<(int x, int y)>();
        bool ok = AICombatBody.FindLocalAttackPath(g, 0f, 0f, 2f, 0f, P.SwingReach, null, path, scratch);
        bool noBlocked = ok && path.Count > 0;
        if (noBlocked)
        {
            for (int i = 0; i < path.Count; i++)
                if (!g.IsOpen(path[i].x, path[i].y)) noBlocked = false;
        }
        // Excluding first step (0,1) forces alternate route around south
        var excl = new HashSet<(int x, int y)> { path[0] };
        var altPath = new List<(int x, int y)>();
        bool altOk = AICombatBody.FindLocalAttackPath(g, 0f, 0f, 2f, 0f, P.SwingReach, excl, altPath, scratch);
        // CB-C7: excludeOriginGoal forces relocation to a different open attack tile than the current standing tile
        var open = MakeGround(0f, 0f, (x, y) => CombatGround.Open);
        var reposPath = new List<(int x, int y)>();
        bool reposOk = AICombatBody.FindLocalAttackPath(open, 0f, 0f, 1.0f, 0f, P.SwingReach, null, reposPath, scratch, excludeOriginGoal: true);
        bool reposMoved = reposOk && (reposPath[reposPath.Count - 1].x != 0 || reposPath[reposPath.Count - 1].y != 0);
        Program.Check(noBlocked && altOk && altPath[0] != path[0] && reposMoved,
            $"CBH B3/C7 local detour: finds open cardinal path ({path.Count} steps), alternate on exclusion ({altPath.Count} steps), and distinct goal on excludeOriginGoal ({reposPath.Count} steps)");

        // Voluntary guard approach hold (15s per foe, isolated, cleared on ClearFoe)
        var cd = new GuardBreachCooldowns();
        var foeA = new CombatEntityKey(101, 1);
        var foeB = new CombatEntityKey(102, 1);
        cd.NoteApproachHold(foeA, 10f, P.GuardApproachHoldSeconds);
        bool heldA = cd.IsApproachHeld(foeA, 24.5f) && !cd.IsApproachHeld(foeA, 25.1f);
        bool notHeldB = !cd.IsApproachHeld(foeB, 12f);
        cd.NoteApproachHold(foeA, 30f, P.GuardApproachHoldSeconds);
        cd.ClearFoe(foeA);
        bool cleared = !cd.IsApproachHeld(foeA, 31f);
        Program.Check(heldA && notHeldB && cleared,
            "CBH B3 GuardBreachCooldowns: 15s per-foe voluntary ApproachHold expires cleanly, isolates other foes, and clears on ClearFoe");

        // CB-C6 & CB-C7: single-attempt per-foe guard alt detour cap, Many/Commit skip alt detour, replan does not fake progress, miss repositioning blocks strike
        string reach = Src("AIEdge.Reach.cs"), skill = Src("AICombatScriptSkill.cs"), many = Src("AICombatScriptSkill.Many.cs"), commit = Src("AICombatScriptSkill.Commit.cs");
        Program.Check(reach.Contains("IsApproachHeld(")
            && skill.Contains("_guardAltFoe != key")
            && skill.Contains("_detourLastDist = math.distance(sense.Me.xz, new float2(_detourPath[0].x, _detourPath[0].y));")
            && !skill.Contains("if (_detourLastDist < 0f ||")
            && skill.Contains("bool missRepos = _st.MeleeMissRepositioning")
            && skill.Contains("_st.MeleeMissHoldUntil = now + 2.0f;")
            && skill.Contains("_st.JumpApproachSlowFails = 0;")
            && many.Contains("allowAltDetour: false")
            && commit.Contains("allowAltDetour: false"),
            "CBH CB-C6/C7: detour replan does not reset 15s clock, 1-shot guard alt cap, Many/Commit immediate guard hold, miss reposition moves off origin & holds under CannotFlee");
    }

    static void TestBundle4_GenericJumpSoftTrade()
    {
        // Exact boundary checks for generic JumpKind soft-trade (no monster name hardcoding).
        // CB-S1: rejectAfter uses (104, 200, 0, 5) where 5 <= 5.20 (passes 5% check) and 104 - 5 = 99 < 100 (fails 50% check).
        bool allow = AICombatJump.CanAllowSoftTrade(false, false, true, false, 200, 200, 0, 10, 2, 3, P);
        bool allowAfterExact = AICombatJump.CanAllowSoftTrade(false, false, true, false, 105, 200, 0, 5, 2, 3, P);
        bool rejectPct = AICombatJump.CanAllowSoftTrade(false, false, true, false, 200, 200, 0, 11, 2, 3, P);
        bool rejectAfter = AICombatJump.CanAllowSoftTrade(false, false, true, false, 104, 200, 0, 5, 2, 3, P);
        bool rejectHits = AICombatJump.CanAllowSoftTrade(false, false, true, false, 200, 200, 0, 5, 3, 3, P);
        bool rejectFails = AICombatJump.CanAllowSoftTrade(false, false, true, false, 200, 200, 0, 5, 2, 2, P);
        bool rejectGuard = AICombatJump.CanAllowSoftTrade(true, false, true, false, 200, 200, 0, 5, 2, 3, P);
        bool rejectUsed = AICombatJump.CanAllowSoftTrade(false, true, true, false, 200, 200, 0, 5, 2, 3, P);
        bool rejectMulti = AICombatJump.CanAllowSoftTrade(false, false, false, false, 200, 200, 0, 5, 2, 3, P);
        bool rejectDot = AICombatJump.CanAllowSoftTrade(false, false, true, true, 200, 200, 0, 5, 2, 3, P);
        bool rejectEffDot = AICombatJump.CanAllowSoftTrade(false, false, true, false, 200, 200, 50, 8, 2, 3, P); // 8 > 5% of (200-50)=7.5
        Program.Check(allow && allowAfterExact && !rejectPct && !rejectAfter && !rejectHits && !rejectFails && !rejectGuard && !rejectUsed && !rejectMulti && !rejectDot && !rejectEffDot,
            "CBH B4/S1 CanAllowSoftTrade: 105-5=100 passes 50% & 5%; 104-5=99 passes 5% but fails 50%; enforces <=2 hits, >=3 fails, solo, non-guard, one-shot");

        // Slow floor step: normal retreats via KeepAway/Relocate; AllowSoftTrade approaches/strikes while Air still dodges
        var gSlow = MakeGround(0f, 0f, (x, y) => CombatGround.Open, (x, y) => true);
        var J = JumpProfile.Red;
        var mNorm = new CombatJumpMemory();
        var oNorm = AICombatJump.Step(new CombatJumpIn { Now = 1f, Me = new V2(0f, 0f), Foe = new V2(1.0f, 0f), HasTarget = true, Phase = CombatJumpPhase.Ready, Walk = P.Walk, Ground = gSlow, HandReady = true, AllowSoftTrade = false }, mNorm, J);
        var mSoft = new CombatJumpMemory();
        var oSoft = AICombatJump.Step(new CombatJumpIn { Now = 1f, Me = new V2(0f, 0f), Foe = new V2(1.0f, 0f), HasTarget = true, Phase = CombatJumpPhase.Ready, Walk = P.Walk, Ground = gSlow, HandReady = true, AllowSoftTrade = true }, mSoft, J);
        var oAir = AICombatJump.Step(new CombatJumpIn { Now = 1.1f, Me = new V2(0f, 0f), Foe = new V2(1.0f, 0f), HasTarget = true, Phase = CombatJumpPhase.Air, HasLand = true, Land = new V2(0f, 0f), Walk = P.Walk, Ground = gSlow, HandReady = true, AllowSoftTrade = true }, mSoft, J);
        Program.Check((oNorm.State == CombatJumpState.KeepAway || oNorm.State == CombatJumpState.Relocate)
            && oSoft.State == CombatJumpState.Strike && oSoft.Primary
            && oAir.State == CombatJumpState.Dodge && oAir.Dodging,
            "CBH B4 Jump.Step: slow floor without soft-trade retreats; with AllowSoftTrade strikes, while Air still dodges");

        string jumpCore = Src("Core/AICombatJump.cs"), jumpSkill = Src("AICombatScriptSkill.Jump.cs");
        Program.Check(!jumpCore.Contains("SlimeBlob") && !jumpCore.Contains("AggressiveSlimeBlob")
            && !jumpSkill.Contains("SlimeBlob") && !jumpSkill.Contains("AggressiveSlimeBlob")
            && jumpSkill.Contains("sense.DotUncertain") && jumpSkill.Contains("_jSoftRefusedFails"),
            "CBH B4/R3 no hardcoding: JumpKind soft-trade has zero mob-name hardcoding, uses DotUncertain, and caches refused fails");
    }

    sealed class PassBySuppressSkillStub : GuardApproachScene.AISkill
    {
        public override bool SuppressEndDeciderCall => true;
    }

    static void TestBundle5_NonTargetPassByBossDodge()
    {
        var open = MakeGround(0f, 0f, (x, y) => CombatGround.Open);
        var segHit = new[] { new AICombatBoss.PassBySegment { X = -4f, Y = 0f, PrevX = -5f, PrevY = 0f, Radius = 2.0f } };
        bool hit = AICombatBoss.EvaluateNonTargetPassBy(0f, 0f, -4f, 0f, 1f, 0f, true, 12f, 2.5f, segHit, open, out float dx, out float dy);
        var segAway = new[] { new AICombatBoss.PassBySegment { X = 5f, Y = 0f, PrevX = 4f, PrevY = 0f, Radius = 2.0f } };
        bool away = AICombatBoss.EvaluateNonTargetPassBy(0f, 0f, 5f, 0f, 1f, 0f, true, 12f, 2.5f, segAway, open, out _, out _);
        var northWall = MakeGround(0f, 0f, (x, y) => y >= 1 ? CombatGround.Tile : CombatGround.Open);
        bool sidePick = AICombatBoss.EvaluateNonTargetPassBy(0f, 0f, -4f, 0f, 1f, 0f, true, 12f, 2.5f, segHit, northWall, out float sdx, out float sdy);
        Program.Check(hit && Math.Abs(dy) > 0.7f && !away && sidePick && sdy < -0.7f,
            $"CBH B5 EvaluateNonTargetPassBy: triggers lateral dodge ({dx:F2},{dy:F2}), ignores moving-away boss, avoids north wall ({sdx:F2},{sdy:F2})");

        // CB-C9 execution test via SrcCut AIBrain.OnSkillEnded: SuppressEndDeciderCall=true suppresses _needCall
        GuardApproachScene.AIBrain.ResetAll();
        var normalSkill = new GuardApproachScene.AISkill { Name = "일반", Status = GuardApproachScene.SkillStatus.Done };
        GuardApproachScene.AIBrain.OnSkillEnded(normalSkill, 10f);
        bool normalWoke = GuardApproachScene.AIBrain._needCall;
        GuardApproachScene.AIBrain._needCall = false;
        var passBySkill = new PassBySuppressSkillStub { Name = "보스 통과 횡회피", Status = GuardApproachScene.SkillStatus.Done };
        GuardApproachScene.AIBrain.OnSkillEnded(passBySkill, 11f);
        bool passBySilent = !GuardApproachScene.AIBrain._needCall;
        Program.Check(normalWoke && passBySilent,
            "CBH CB-C9 OnSkillEnded (SrcCut): normal skill wakes decider (_needCall=true); pass-by boss dodge suppresses _needCall");

        string body = Src("AIBody.cs"), brain = Src("AIBrain.CombatScript.cs"), haz = Src("AIHazardStepSkill.cs"),
            skill = Src("AICombatScriptSkill.cs"), many = Src("AICombatScriptSkill.Many.cs"), bossRead = Src("AICombatBossRead.cs");
        Program.Check(!body.Contains("EvaluateNonTargetPassBy") && !body.Contains("TryReadNonTargetPassByDodge")
            && brain.Contains("TryReadNonTargetPassByDodge(") && brain.Contains("new HazardStepSkill(")
            && haz.Contains("public override bool SuppressEndDeciderCall => _passByMode || _tellStepMode;")
            && bossRead.Contains("if (tr.LastFrame == frame) return tr.PrevPos;")
            && skill.Contains("TryPassByBossDodge(") && many.Contains("TryPassByBossDodge("),
            "CBH B5/C9 wiring: frame-isolated _passByTrack, SuppressEndDeciderCall on pass-by HazardStepSkill, both combat & non-combat paths without AIBody hijack");
    }

    static void TestBundle6_WeaponAttributionAndRangedShotPer()
    {
        string arms = Src("AICombatArms.cs"), rules = Src("AICombatRules.cs"), skill = Src("AICombatScriptSkill.cs"), many = Src("AICombatScriptSkill.Many.cs");
        Program.Check(arms.Contains("a.Current = true;") && arms.Contains("string.Equals(st.MyHitWeaponId, a.Id, StringComparison.Ordinal)") && arms.Contains("st.MyHitWeaponVar == it.variation")
            && rules.Contains("bool useMeleeSeen = !st.Ranged && ws >= 0 && ws == st.MeleeSlot") && rules.Contains("st.MyHitTarget == AIBrain.EntityKey(foe.E)")
            && skill.Contains("catch { return true; }") && skill.Contains("_st.MyHitTarget != tKey")
            && many.Contains("EstimateSlotPerHit(server, player, _st.RangedSlot, now)") && !many.Contains("if (shotPer <= 0 && _st.PerSwingSeen > 0)"),
            "CBH B6/C4/R4: Of gates MyHitSum/MyHitN on melee+weapon+var+target, HasOtherPlayerNear fails closed, Current separated from SeenN, ManyThreats removes PerSwingSeen fallback");
    }

    static void TestBundle7_MultiThreatShortWindow()
    {
        var open = MakeGround(0f, 0f, (x, y) => CombatGround.Open);
        var boxed = MakeGround(0f, 0f, (x, y) => Math.Abs(x) >= 1 || Math.Abs(y) >= 1 ? CombatGround.Tile : CombatGround.Open);
        var threats = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Kind = ManyKind.Melee, X = 1.2f, Y = 0f, Dist = 1.2f, Zone = 2f, AreaX = 1.2f, AreaY = 0f, AreaR = 2.0f, Chase = 4.5f, TargetsMe = true, Hazard = true, HitIn = 0.25f, HitInConfirmed = true, LineOpen = true },
            new ManyThreat { Id = 2, Kind = ManyKind.Melee, X = -1.2f, Y = 0f, Dist = 1.2f, Zone = 2f, AreaX = -1.2f, AreaY = 0f, AreaR = 2.0f, Chase = 4.5f, TargetsMe = true, Hazard = true, HitIn = 0.30f, HitInConfirmed = true, LineOpen = true },
        };
        var dmgs = new List<int> { 60, 50 };
        var mem1 = new ManyMemory();
        AICombatMany.EvaluateShortWindow(0f, 0f, P.Walk, open, threats, dmgs, 100, 0, 0.40f, mem1, P, out bool ovOpen, out _, out int ovDmgOpen, out int openExits);
        var mem2 = new ManyMemory();
        AICombatMany.EvaluateShortWindow(0f, 0f, P.Walk, boxed, threats, dmgs, 100, 0, 0.40f, mem2, P, out bool ovBoxed, out _, out int ovDmgBoxed, out int boxExits);

        // CB-C8: fallback/unconfirmed timing (HitInConfirmed=false even with HitIn=0.2f) and sentinel HitIn=99f and unknown damage (0) NEVER fabricate overlapFatal
        var fallbackT = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Kind = ManyKind.Jump, X = 1.2f, Y = 0f, Dist = 1.2f, Zone = 2f, AreaX = 1.2f, AreaY = 0f, AreaR = 2.0f, TargetsMe = true, Hazard = true, HitIn = 0.2f, HitInConfirmed = false, LineOpen = true },
            new ManyThreat { Id = 2, Kind = ManyKind.Shooter, X = -1.2f, Y = 0f, Dist = 1.2f, Zone = 2f, AreaX = -1.2f, AreaY = 0f, AreaR = 2.0f, TargetsMe = true, Hazard = true, HitIn = 0.2f, HitInConfirmed = false, LineOpen = true },
        };
        AICombatMany.EvaluateShortWindow(0f, 0f, P.Walk, boxed, fallbackT, dmgs, 100, 0, 0.40f, new ManyMemory(), P, out bool ovFallback, out _, out _, out _);
        AICombatMany.EvaluateShortWindow(0f, 0f, P.Walk, boxed, threats, new List<int> { 0, 0 }, 100, 0, 0.40f, new ManyMemory(), P, out bool ovZeroDmg, out _, out _, out _);

        // Exit-closing: 2+ open exits previously, now 1 open exit whose next-window clearance drops to 0
        var oneExitGrid = MakeGround(0f, 0f, (x, y) => (y == 0 && x >= 0) ? CombatGround.Open : CombatGround.Tile);
        var closingMem = new ManyMemory { PrevOpenExits = 3, PrevOpenExitX = 0f, PrevOpenExitY = 0f };
        var closingT = new List<ManyThreat>
        {
            new ManyThreat { Id = 1, Kind = ManyKind.Melee, X = 4.5f, Y = 0f, Dist = 4.5f, Zone = 2f, AreaX = 4.5f, AreaY = 0f, AreaR = 1.8f, Chase = 5.0f, TargetsMe = true, Hazard = false, HitIn = 99f, LineOpen = true },
            new ManyThreat { Id = 2, Kind = ManyKind.Melee, X = -3f, Y = 0f, Dist = 3f, Zone = 2f, AreaX = -3f, AreaY = 0f, AreaR = 1.8f, Chase = 4.0f, TargetsMe = true, Hazard = false, HitIn = 99f, LineOpen = true },
        };
        AICombatMany.EvaluateShortWindow(0f, 0f, P.Walk, oneExitGrid, closingT, new List<int> { 30, 30 }, 100, 0, 0.50f, closingMem, P, out _, out bool exitClosing, out _, out int exitsNow);

        Program.Check(!ovOpen && ovDmgOpen == 110 && openExits >= 2
            && ovBoxed && ovDmgBoxed == 110 && boxExits == 0
            && !ovFallback && !ovZeroDmg
            && exitClosing && exitsNow == 1,
            $"CBH B7/C8 EvaluateShortWindow: open sidestep survives (ov={ovOpen}), boxed confirmed overlap fatal (ov={ovBoxed}), unconfirmed 0.2s/0-dmg ignored (ovFallback={ovFallback}), exitClosing={exitClosing}");

        // EscapeRule: 1v1 preserves 10s min-hold even if flags set; multi-threat exits immediately before 10s
        var soloHold = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 1, OthersIn = false, WorstHitsICanTake = 2, TargetHitsToKill = 4, SumHitsToKill = 4, HasEngageClock = true, EngageElapsed = 2f, OverlapFatal = true, ExitClosing = true }, P);
        var multiOv = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 2, OthersIn = true, WorstHitsICanTake = 2, TargetHitsToKill = 4, SumHitsToKill = 8, HasEngageClock = true, EngageElapsed = 2f, OverlapFatal = true }, P);
        var multiEx = AICombatDecide.EscapeRule(new CombatEscapeFacts { Threats = 2, OthersIn = true, WorstHitsICanTake = 2, TargetHitsToKill = 4, SumHitsToKill = 8, HasEngageClock = true, EngageElapsed = 2f, ExitClosing = true }, P);
        string manySrc = Src("AICombatScriptSkill.Many.cs");
        Program.Check(!soloHold.Decided
            && multiOv.Decided && !multiOv.Fight && multiOv.Rule == "overlap-fatal"
            && multiEx.Decided && !multiEx.Fight && multiEx.Rule == "exit-closing"
            && manySrc.Contains("fo.Taken.OneHit - Math.Max(0, fo.Taken.Dot)")
            && manySrc.Contains("sense.DotPerTick"),
            "CBH B7/C8 EscapeRule: 1v1 preserves 10s min-hold; multi-threat triggers overlap-fatal/exit-closing with direct hit + single burn tick (no double-count)");
    }

    static void TestBundle8_Grok103WallCornerAndPoisonBurn()
    {
        // Exact Grok #103 geometry: player at (-103.15, 5.70), MushroomEnemy at (-103.9, 5.1), walls at (-104,6) and (-103,5), open east corridor
        var g = MakeGround(-103.15f, 5.70f, (x, y) =>
            (x == -104 && y == 6) || (x == -103 && y == 5) ? CombatGround.Tile : CombatGround.Open);

        bool lineClear = AICombatBody.MeleeLineClear(g, -103.15f, 5.70f, -103.9f, 5.1f);
        var bm = new CombatBodyMemory();
        var bo = AICombatBody.Step(new CombatBodyIn
        {
            Now = 1f, MeX = -103.15f, MeY = 5.70f, HasTarget = true, FoeX = -103.9f, FoeY = 5.1f,
            Foe = new CombatFoeRead { Phase = 0, CooldownLeft = 2f, Anticipation = 0.4f, CooldownMin = 1f, Range = 1.5f, Dist = 0.96f },
            Zone = 2.0f, TargetsMe = true, SwingLen = 0.4f, HandReady = true, Ground = g,
        }, bm, P);

        var cm = new CommitBodyMemory();
        var co = AICombatCommit.Step(new CommitBodyIn
        {
            Now = 1f, Me = new V2(-103.15f, 5.70f), HasTarget = true, Foe = new V2(-103.9f, 5.1f),
            View = new ChargeView { phase = ChargePhase.Vulnerable, pos = new V2(-103.9f, 5.1f), dir = new V2(1f, 0f), capKnown = true, capOff = true, vulnLeft = 3f },
            ChargeN = 1, CapOff = true, Ground = g, HandReady = true, Mode = CommitMode.Fight,
        }, cm, CommitProfile.Brute);

        var jm = new CombatJumpMemory();
        var jo = AICombatJump.Step(new CombatJumpIn
        {
            Now = 1f, Me = new V2(-103.15f, 5.70f), Foe = new V2(-103.9f, 5.1f), HasTarget = true,
            Phase = CombatJumpPhase.Ready, Walk = P.Walk, Ground = g, HandReady = true,
        }, jm, JumpProfile.Red);

        var detour = new List<(int x, int y)>();
        bool foundDetour = AICombatBody.FindLocalAttackPath(g, -103.15f, 5.70f, -103.9f, 5.1f, P.SwingReach, null, detour);
        bool endClear = foundDetour && AICombatBody.MeleeLineClear(g, detour[detour.Count - 1].x, detour[detour.Count - 1].y, -103.9f, 5.1f);
        Program.Check(!lineClear && !bo.Primary && bo.State == CombatBodyState.Approach
            && !co.Primary && co.State == CommitBodyState.Close
            && !jo.Primary && jo.State == CombatJumpState.Approach
            && foundDetour && endClear,
            $"CBH B8 Grok #103 wall-corner pinch: MeleeLineClear=false, all 3 melee bodies refuse whiffing (Primary=false), BFS finds {detour.Count}-step detour to clear attack tile");

        // CB-C10: Poison 0.25x applies to BOTH instant healing (max(round(v*0.25),1)) AND HoT healing
        int instNorm = AICombatDecide.FoodHeal(new[] { ("HealthAddition", 40, 0f) }, 200, 0f, 1, poisoned: false);
        int instPois = AICombatDecide.FoodHeal(new[] { ("HealthAddition", 40, 0f) }, 200, 0f, 1, poisoned: true);
        int instMin1 = AICombatDecide.FoodHeal(new[] { ("HealthAddition", 2, 0f) }, 200, 0f, 1, poisoned: true);
        int pctPois = AICombatDecide.FoodHeal(new[] { ("HealthAdditionPercentage", 25, 0f) }, 200, 0f, 1, poisoned: true); // 50 -> 12
        int hotNorm = AICombatDecide.FoodHeal(new[] { ("HealOverTime", 28, 20f) }, 200, 0f, 1, poisoned: false); // 58
        int hotPois = AICombatDecide.FoodHeal(new[] { ("HealOverTime", 28, 20f) }, 200, 0f, 1, poisoned: true);  // 14
        string arms = Src("AICombatArms.cs"), kit = Src("AICombatScriptSkill.Kit.cs"), sense = Src("AICombatSense.cs");
        Program.Check(instNorm == 40 && instPois == 10 && instMin1 == 1 && pctPois == 12 && hotNorm == 58 && hotPois == 14
            && arms.Contains("IsPoisonedHealingReduced(server, player)")
            && kit.Contains("AICombatSense.RefreshBurnNow(server, player, sense);")
            && sense.Contains("st.DotUncertain = true;"),
            $"CBH B8/C10 poison & burn: instant 40->{instPois}, min1->{instMin1}, pct50->{pctPois}, HoT {hotNorm}->{hotPois}; BurnRead preserves DotNow on exception");
    }

    static void TestLive1220_Bundle1_LiveProjectiles()
    {
        var open = MakeGround(0f, 0f, (x, y) => CombatGround.Open);
        var projs = new List<LiveProjectile>
        {
            new LiveProjectile { X = 4f, Y = 0f, DirX = -1f, DirY = 0f, Speed = 10f, Radius = 0.35f, OwnerId = 101 }
        };
        int side = 0;
        bool threat1 = AICombatRange.EvaluateLiveProjectiles(new V2(0f, 0f), 0.35f, P.Walk, 0f, open, projs, ref side, out var o1);
        Program.Check(threat1 && o1.Active && o1.Dodging && !o1.Hold && Math.Abs(o1.MoveY) > 0.8f && o1.Count == 1,
            $"CBH L1220-B1 single live projectile: threat={threat1} dodging={o1.Dodging} hold={o1.Hold} move=({o1.MoveX:F2},{o1.MoveY:F2})");

        // Once already clear laterally (y=1.4 > Need=0.95 and within ReactPad=1.95), Hold=true until projectile actually passes behind me
        bool threatHold = AICombatRange.EvaluateLiveProjectiles(new V2(0f, 1.4f), 0.35f, P.Walk, 0f, open, projs, ref side, out var oHold);
        bool keepsOut = AICombatRange.LiveKeepsClear(new V2(0f, 1.4f), new V2(0f, 1f), P.Walk, 0.35f, projs);
        bool stepsBackIn = AICombatRange.LiveKeepsClear(new V2(0f, 1.3f), new V2(0f, -1f), P.Walk, 0.35f, projs);
        Program.Check(threatHold && oHold.Dodging && oHold.Hold && keepsOut && !stepsBackIn,
            $"CBH L1220-B1 hold clear & LiveKeepsClear: hold={oHold.Hold} keepsOut={keepsOut} stepsBackIn={stepsBackIn}");

        // Passed behind me -> no longer active; off-target shot from same owner (gap=5.0 > Need+ReactPad) also ignored by HasLiveProjectileForOwner
        var passed = new List<LiveProjectile>
        {
            new LiveProjectile { X = -2f, Y = 0f, DirX = -1f, DirY = 0f, Speed = 10f, Radius = 0.35f, OwnerId = 101 }
        };
        var offTargetSameOwner = new List<LiveProjectile>
        {
            new LiveProjectile { X = 4f, Y = 5f, DirX = -1f, DirY = 0f, Speed = 10f, Radius = 0.35f, OwnerId = 101 }
        };
        bool threatPassed = AICombatRange.EvaluateLiveProjectiles(new V2(0f, 0f), 0.35f, P.Walk, 0f, open, passed, ref side, out var oPassed);
        bool ownerStill = AICombatRange.HasLiveProjectileForOwner(new V2(0f, 0f), 0.35f, projs, 101);
        bool ownerGone = AICombatRange.HasLiveProjectileForOwner(new V2(0f, 0f), 0.35f, passed, 101);
        bool ownerOffLine = AICombatRange.HasLiveProjectileForOwner(new V2(0f, 0f), 0.35f, offTargetSameOwner, 101);
        Program.Check(!threatPassed && !oPassed.Active && ownerStill && !ownerGone && !ownerOffLine,
            $"CBH L1220-B1 pass release & HasLiveProjectileForOwner lateral bound: passed={threatPassed} ownerStill={ownerStill} ownerGone={ownerGone} ownerOffLine={ownerOffLine}");

        // Multi-shot transit crossing: primary shot from east along y=0; secondary shot flying along y=+0.7 will cross me if I step north (+y),
        // so transit sampling steers south (-y) instead of stepping through the secondary projectile mid-move.
        var transit = new List<LiveProjectile>
        {
            new LiveProjectile { X = 3f, Y = 0f, DirX = -1f, DirY = 0f, Speed = 10f, Radius = 0.35f, OwnerId = 101 },
            new LiveProjectile { X = 1.6f, Y = 0.7f, DirX = -1f, DirY = 0f, Speed = 10f, Radius = 0.45f, OwnerId = 102 },
        };
        int sideT = 1; // biased +y, must still pick -y to avoid crossing y=+0.7 mid-step
        bool threatT = AICombatRange.EvaluateLiveProjectiles(new V2(0f, 0f), 0.35f, P.Walk, 0f, open, transit, ref sideT, out var oT);
        Program.Check(threatT && oT.Dodging && !oT.Hold && oT.Count == 2 && oT.MoveY < -0.5f,
            $"CBH L1220-B1 multi-shot transit avoidance: count={oT.Count} move=({oT.MoveX:F2},{oT.MoveY:F2})");

        string range = Src("AICombatScriptSkill.Range.cs"), many = Src("AICombatScriptSkill.Many.cs");
        Program.Check(range.Contains("_rLiveReadOk = AICombatBossRead.CollectEnemyProjectiles(server,")
            && range.Contains("if (_rLastLive)")
            && range.Contains("AICombatRange.HasLiveProjectileForOwner(")
            && many.Contains("if (_mLiveRangeDodge && math.lengthsq(_mLiveRangeMove) > 1e-6f"),
            "CBH L1220-B1 call-site wiring: CollectEnemyProjectiles read-ok, _rLastLive arbitration guard, HasLiveProjectileForOwner, Many live dodge");
    }

    static void TestLive1220_Bundle2_BossLarvaPassBy()
    {
        // Wall immediately north (y >= 2), open south (y < 2): Ghorm heading east along y=0 must send player SOUTH, not north into the wall.
        var northWall = MakeGround(0f, 0f, (x, y) => y >= 2 ? CombatGround.Tile : CombatGround.Open);
        var segs = new List<AICombatBoss.PassBySegment>
        {
            new AICombatBoss.PassBySegment { X = 0f, Y = 0f, PrevX = -1f, PrevY = 0f, Radius = 2.5f },
            new AICombatBoss.PassBySegment { X = -4f, Y = 0f, PrevX = -5f, PrevY = 0f, Radius = 2.5f },
            new AICombatBoss.PassBySegment { X = -8f, Y = 0f, PrevX = -9f, PrevY = 0f, Radius = 2.5f },
        };
        bool actWall = AICombatBoss.EvaluateNonTargetPassBy(
            0f, 0.5f, -1f, 0f, 1f, 0f, true, 14f, 4.5f, segs, northWall, out float mx, out float my);
        Program.Check(actWall && my < -0.5f,
            $"CBH L1220-B2 wall avoidance: chooses wide open south side (move=({mx:F2},{my:F2})) instead of north wall");

        // Curved tail polyline + local tail normal (CB6-C3 & CB6-S1):
        // Head at (10,0) heading EAST (1,0); tail bends SOUTH along x=4 from (4,0) to (4,-6) with Radius=2.0 and stationary prev=cur.
        // Player at (5.4, -3.0) is distance 3.31 (> 2.0) from EVERY individual segment center (4,0) & (4,-6),
        // so ONLY the inter-segment polyline (4,0)..(4,-6) (dist 1.4 <= 2.0) detects it — AND local tail normal dodges EAST (tmx > 0.7), not north/south!
        var openCurved = MakeGround(5.4f, -3.0f, (x, y) => CombatGround.Open);
        var curvedSegs = new List<AICombatBoss.PassBySegment>
        {
            new AICombatBoss.PassBySegment { X = 10f, Y = 0f, PrevX = 10f, PrevY = 0f, Radius = 2.0f },
            new AICombatBoss.PassBySegment { X = 4f, Y = 0f, PrevX = 4f, PrevY = 0f, Radius = 2.0f },
            new AICombatBoss.PassBySegment { X = 4f, Y = -6f, PrevX = 4f, PrevY = -6f, Radius = 2.0f },
            new AICombatBoss.PassBySegment { X = 4f, Y = -12f, PrevX = 4f, PrevY = -12f, Radius = 2.0f },
        };
        bool actTail = AICombatBoss.EvaluateNonTargetPassBy(
            5.4f, -3.0f, 10f, 0f, 1f, 0f, true, 14f, 2.2f, curvedSegs, openCurved, out float tmx, out float tmy);
        // Fallback 18-tile back corridor when multi-segment boss reports <2 segments: head 12 tiles past player still keeps pass-by active
        var openBack = MakeGround(-2f, 1.5f, (x, y) => CombatGround.Open);
        bool actBack = AICombatBoss.EvaluateNonTargetPassBy(
            -2f, 1.5f, 10f, 0f, 1f, 0f, true, 14f, 4.5f, null, openBack, out _, out float bmy, backCorridorLen: 18f);
        // Far behind (>20 tiles past head): clear
        bool actPast = AICombatBoss.EvaluateNonTargetPassBy(
            -12f, 1.5f, 10f, 0f, 1f, 0f, true, 14f, 4.5f, null, openBack, out _, out _, backCorridorLen: 18f);
        string haz = Src("AIHazardStepSkill.cs");
        Program.Check(actTail && tmx > 0.7f && Math.Abs(tmy) < 0.5f && actBack && Math.Abs(bmy) > 0.5f && !actPast
            && haz.Contains("0.55f"),
            $"CBH L1220-B2 curved tail polyline & local normal: tail={actTail} move=({tmx:F2},{tmy:F2}) back18={actBack} past22={actPast}");
    }

    static void TestLive1220_Bundle3_TellSidestepAndRangedGuard()
    {
        // Non-combat nearby enemy attack-tell sidestep: melee AoE circle + charge lane (IsLane=true)
        var open = MakeGround(0f, 0f, (x, y) => CombatGround.Open);
        var meleeThreats = new List<AIHazardStep.NonCombatTellThreat>
        {
            new AIHazardStep.NonCombatTellThreat { EntityId = 42, X = 1.5f, Y = 0f, Radius = 3.3f }
        };
        bool stepIn = AIHazardStep.EvaluateNonCombatTellSidestep(0f, 0f, meleeThreats, open, out float tx, out float ty, out int tId);
        bool stepOut = AIHazardStep.EvaluateNonCombatTellSidestep(-3.0f, 0f, meleeThreats, open, out _, out _, out _);
        var westWall = MakeGround(0f, 0f, (x, y) => x <= -1 ? CombatGround.Tile : CombatGround.Open);
        bool stepWall = AIHazardStep.EvaluateNonCombatTellSidestep(0f, 0f, meleeThreats, westWall, out float wx, out float wy, out _);
        // Charge lane (CB6-C4): charger at (-3,0) charging east (+1,0) along y=0 -> perpendicular north/south sidestep
        var chargeThreats = new List<AIHazardStep.NonCombatTellThreat>
        {
            new AIHazardStep.NonCombatTellThreat { EntityId = 77, X = -3f, Y = 0f, IsLane = true, DirX = 1f, DirY = 0f, LaneLen = 9f, LaneHalfW = 2.1f }
        };
        bool stepCharge = AIHazardStep.EvaluateNonCombatTellSidestep(0f, 0.2f, chargeThreats, open, out float cx, out float cy, out int cId);
        Program.Check(stepIn && tx < -0.5f && tId == 42 && !stepOut && stepWall && Math.Abs(wy) > 0.5f
            && stepCharge && cId == 77 && Math.Abs(cy) > 0.7f,
            $"CBH L1220-B3 tell sidestep (melee+charge): meleeDir=({tx:F2},{ty:F2}) wallDir=({wx:F2},{wy:F2}) chargeDir=({cx:F2},{cy:F2})");

        // GuardRule (CB6-C5): 1-hit foe allowed via guard-help-ranged when RangedKiteOk=true;
        // 2-hit and unknown (int.MaxValue) MUST stay guard-avoid (no silent weakening of 3-hit contract);
        // GuardHelpStop exempts ONLY 1-hit under rangedKiteOnly while still stopping 2-hit after 10s.
        var gMelee = AICombatDecide.GuardRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, MaxHpHitsICanTake = 1, HpRatio = 1f, RangedKiteOk = false }, P);
        var gRanged1 = AICombatDecide.GuardRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, MaxHpHitsICanTake = 1, HpRatio = 1f, RangedKiteOk = true }, P);
        var gRanged2 = AICombatDecide.GuardRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 2, MaxHpHitsICanTake = 2, HpRatio = 1f, RangedKiteOk = true }, P);
        var gRangedUnk = AICombatDecide.GuardRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = int.MaxValue, MaxHpHitsICanTake = int.MaxValue, HpRatio = 1f, RangedKiteOk = true }, P);
        var gRec = AICombatDecide.GuardRule(new CombatEngageFacts { HasWeapon = true, HitsICanTake = 1, MaxHpHitsICanTake = 1, HpRatio = 0.5f, RangedKiteOk = true, RecoveryWait = true }, P);
        bool stopMelee1 = AICombatDecide.GuardHelpStop(1, 5f, P, rangedKiteOnly: false);
        bool stopRanged1 = AICombatDecide.GuardHelpStop(1, 15f, P, rangedKiteOnly: true);
        bool stopRanged2 = AICombatDecide.GuardHelpStop(2, 15f, P, rangedKiteOnly: true);
        string brain = Src("AIBrain.CombatScript.cs"), craft = Src("AIBrain.CraftScript.cs"), rules = Src("AICombatRules.cs"), skill = Src("AICombatScriptSkill.cs");
        Program.Check(!gMelee.Fight && gRanged1.Fight && gRanged1.Rule == "guard-help-ranged"
            && !gRanged2.Fight && !gRangedUnk.Fight && !gRec.Fight
            && stopMelee1 && !stopRanged1 && stopRanged2
            && brain.Contains("if (TryReadNonCombatTellSidestep(server,")
            && brain.Contains("bool useAirLand = f.JumpPhase == CombatJumpPhase.Air && f.JumpHasLand;")
            && brain.Contains("chargeView.phase == ChargePhase.Anticipation || chargeView.phase == ChargePhase.Charging")
            && craft.Contains("yielded for reflex — preserving goal")
            && brain.Contains("run.St.RangedKiteOnly = eval.RangedKiteOnly;")
            && rules.Contains("threatsTargetingMe: activeThreats")
            && skill.Contains("threats: threatsNow")
            && skill.Contains("_shLastWeaponLost = rangedWeaponLost;")
            && skill.Contains("HandleGuardApproachFail(server, player, sense, target, \"동료 돕기 원거리 안전 거리 이탈\", now, allowAltDetour: false)"),
            $"CBH L1220-B3 guard-help-ranged (1-hit only) & tell+charge+reflex wiring: r1={gRanged1.Rule} r2={gRanged2.Rule} rUnk={gRangedUnk.Rule}");
    }

    static void TestLive1220_Bundle4_JumpSlowGround()
    {
        // Weak jump mob: immediateOnSlow=true allows soft-trade at approachSlowFails=0 (no 3-fail wait); tough/guard/multi still blocked
        bool weakImm = AICombatJump.CanAllowSoftTrade(false, false, true, false, 200, 200, 0, 8, 2, 0, P, immediateOnSlow: true);
        bool weakNoSlow = AICombatJump.CanAllowSoftTrade(false, false, true, false, 200, 200, 0, 8, 2, 0, P, immediateOnSlow: false);
        bool toughImm = AICombatJump.CanAllowSoftTrade(false, false, true, false, 200, 200, 0, 35, 2, 0, P, immediateOnSlow: true);
        bool guardImm = AICombatJump.CanAllowSoftTrade(true, false, true, false, 200, 200, 0, 8, 2, 0, P, immediateOnSlow: true);
        bool multiImm = AICombatJump.CanAllowSoftTrade(false, false, false, false, 200, 200, 0, 8, 2, 0, P, immediateOnSlow: true);
        Program.Check(weakImm && !weakNoSlow && !toughImm && !guardImm && !multiImm,
            $"CBH L1220-B4 immediateOnSlow weak soft-trade: weakImm={weakImm} noSlow={weakNoSlow} tough={toughImm} guard={guardImm} multi={multiImm}");

        // Tough jump mob with narrow slow patch directly ahead (x==1,y==0 slow; flanks at y=±1 dry): Step chooses dry flank Approach without stepping onto (1,0)
        var patch = MakeGround(0f, 0f, (x, y) => CombatGround.Open, (x, y) => x == 1 && y == 0);
        var jmFlank = new CombatJumpMemory();
        var oFlank = AICombatJump.Step(new CombatJumpIn
        {
            Now = 1f, Me = new V2(0f, 0f), Foe = new V2(2.6f, 0f), HasTarget = true,
            Phase = CombatJumpPhase.Ready, Walk = P.Walk, Ground = patch, HandReady = true, AllowSoftTrade = false,
        }, jmFlank, JumpProfile.Red);
        Program.Check(oFlank.State == CombatJumpState.Approach && !oFlank.DryBlocked && Math.Abs(oFlank.MoveY) > 0.35f,
            $"CBH L1220-B4 dry flank around slow patch: state={oFlank.State} dryBlocked={oFlank.DryBlocked} move=({oFlank.MoveX:F2},{oFlank.MoveY:F2})");

        // Tough jump mob completely surrounded by slow ground ahead (x >= 1 all slow): holds on dry edge (DryBlocked=true, KeepAway, does NOT step onto x >= 1)
        var slowWall = MakeGround(0f, 0f, (x, y) => CombatGround.Open, (x, y) => x >= 1);
        var jmHold = new CombatJumpMemory();
        var oHold = AICombatJump.Step(new CombatJumpIn
        {
            Now = 1f, Me = new V2(0f, 0f), Foe = new V2(3.5f, 0f), HasTarget = true,
            Phase = CombatJumpPhase.Ready, Walk = P.Walk, Ground = slowWall, HandReady = true, AllowSoftTrade = false,
        }, jmHold, JumpProfile.Red);
        Program.Check(oHold.DryBlocked && oHold.State == CombatJumpState.KeepAway && oHold.MoveX <= 0.05f,
            $"CBH L1220-B4 dry edge bait (no oscillation): state={oHold.State} dryBlocked={oHold.DryBlocked} move=({oHold.MoveX:F2},{oHold.MoveY:F2})");

        string jumpSrc = Src("AICombatScriptSkill.Jump.cs"), shootSrc = Src("AICombatScriptSkill.Shoot.cs");
        Program.Check(jumpSrc.Contains("immediateOnSlow: slowAffected") && jumpSrc.Contains("why=jump-dry")
            && jumpSrc.Contains("_jDryNoRanged = true;") && jumpSrc.Contains("_st.JumpKeepingAway = false;")
            && jumpSrc.Contains("AICombatFire.BackOk(") && shootSrc.Contains("_st.SwitchBacks++;")
            && jumpSrc.Contains("_jKeepClearSince"),
            "CBH L1220-B4 Jump wiring (CB6-C6): immediateOnSlow, _jDryNoRanged cap, BackOk/SwitchBacks, JumpKeepingAway reset, flicker-resistant _jKeepSince");
    }

    static void TestLive1220_Bundle5_QuietLethalBurnLog()
    {
        // 5a (CB6-C7): ManyFight foes=0 3s quiet exit checks LiveProjectileReadOk and suppresses Stuck/RangedStuck while _mEmptySince >= 0
        string manySrc = Src("AICombatScriptSkill.Many.cs");
        Program.Check(manySrc.Contains("LiveProjectileReadOk && !HasLiveEnemyProjectile")
            && manySrc.Contains("AICombatMode.QuietSeconds")
            && manySrc.Contains("&& _mEmptySince < 0f && _st.Stuck(now, P)")
            && manySrc.Contains("&& _mEmptySince < 0f && _mm.RangedStuck(now, _shots.Count > 0, P)"),
            "CBH L1220-B5a/CB6-C7 ManyFight foes=0 3s quiet exit: LiveProjectileReadOk gate & Stuck/RangedStuck suppressed during 3s wait");

        // 5b: Multi-hit simultaneous fatal drop must not overwrite single-enemy lethal memory
        var evSingle = new HurtEvidence
        {
            DamageTick = 1000, PrevDamageTick = 950, ServerTick = 1001,
            Attackers = new List<RecentAttacker> { new RecentAttacker { Tick = 1000, Kind = "enemy", Name = "CavelingShaman", Dist = 5f } }
        };
        var evMulti = new HurtEvidence
        {
            DamageTick = 1000, PrevDamageTick = 950, ServerTick = 1001,
            Attackers = new List<RecentAttacker>
            {
                new RecentAttacker { Tick = 1000, Kind = "enemy", Name = "CavelingShaman", Dist = 5f },
                new RecentAttacker { Tick = 999, Kind = "enemy", Name = "CavelingShaman", Dist = 6f },
            }
        };
        var hSingle = AIDownCause.Classify(evSingle, 1f, 150, 150, 0);
        var hMulti = AIDownCause.Classify(evMulti, 1f, 150, 150, 0);
        string combatSrc = Src("AICombat.cs");
        Program.Check(hSingle.SameTickAttackers == 1 && AIDownCause.LethalMayRecord(hSingle, 1)
            && hMulti.SameTickAttackers == 2 && !AIDownCause.LethalMayRecord(hMulti, 0)
            && !AIDownCause.LethalMayRecord(hSingle, 2)
            && combatSrc.Contains("AIDownCause.LethalMayRecord(hit, near.Count)"),
            $"CBH L1220-B5b multi-hit lethal guard: single={hSingle.SameTickAttackers} multi={hMulti.SameTickAttackers}");

        // 5c: EatRule burning missing text clearly displays base missing + burn = total
        var eatBurn = AICombatDecide.EatRule(new CombatEatFacts { DotNow = 50, Missing = 80, HasFood = true, FoodHeal = 90, SmallestHeal = 90, Gap = true }, P);
        var eatNoBurn = AICombatDecide.EatRule(new CombatEatFacts { DotNow = 0, Missing = 80, HasFood = true, FoodHeal = 90, SmallestHeal = 90, Gap = true }, P);
        string kitSrc = Src("AICombatScriptSkill.Kit.cs");
        Program.Check(eatBurn.Eat && eatBurn.Why.Contains("잃은 체력 80(+화상 50=130)")
            && eatNoBurn.Eat && eatNoBurn.Why.Contains("잃은 체력 80") && !eatNoBurn.Why.Contains("+화상")
            && kitSrc.Contains("DotNow = dotNow"),
            $"CBH L1220-B5c burn eat log: '{eatBurn.Why}'");
    }

    static void TestLive1220_Bundle6_EmergencyGapEscape()
    {
        // CB6-C1: PathTo cycle guard returns null instead of looping forever.
        var cyclicParent = new Dictionary<(int x, int y), (int x, int y)> { [(1, 0)] = (2, 0), [(2, 0)] = (1, 0) };
        Program.Check(AIKeepAwayPick.PathTo((0, 0), (1, 0), cyclicParent) == null,
            "CBH L1220-B6/CB6-C1 PathTo cycle guard returns null cleanly");

        // Cornered at (0,0) with ONLY an east gap at y=0, x=1..3 opening to a wide arena (x >= 4, y in -3..3).
        var map = new HashSet<(int x, int y)> { (0, 0), (1, 0), (2, 0), (3, 0) };
        for (int x = 4; x <= 7; x++) for (int y = -3; y <= 3; y++) map.Add((x, y));
        Func<int, int, bool> pass = (x, y) => map.Contains((x, y));
        var foesOpenGap = new List<KeepAwayFoe>
        {
            new KeepAwayFoe(2f, 2.2f, 2.8f, false),
            new KeepAwayFoe(2f, -2.2f, 2.8f, false),
        };
        var gapPlan = AICombatFlee.PlanFlight(new CombatFlightIn { Start = (0, 0), MeX = 0f, MeY = 0f, Foes = foesOpenGap, Open = pass }, P);
        // ValidateEmergencyWay passes on the static plan, and FAILS if a flanking foe starts attacking dynamically.
        var foesDynAttack = new List<KeepAwayFoe>
        {
            new KeepAwayFoe(2f, 2.2f, 2.8f, true),
            new KeepAwayFoe(2f, -2.2f, 2.8f, false),
        };
        Program.Check(gapPlan.Ok && gapPlan.Kind == CombatFlightKind.Away && gapPlan.FollowWay && gapPlan.BackIdx == 0
            && gapPlan.Label == "비상 틈새 탈출로" && gapPlan.Dest.x >= 4
            && AICombatFlee.ValidateEmergencyWay(gapPlan.Way, 1, foesOpenGap)
            && !AICombatFlee.ValidateEmergencyWay(gapPlan.Way, 1, foesDynAttack),
            $"CBH L1220-B6 emergency gap & FollowWay/ValidateEmergencyWay: ok={gapPlan.Ok} followWay={gapPlan.FollowWay} dest=({gapPlan.Dest.x},{gapPlan.Dest.y})");

        // Safety bound 1 (CB6-S1 fixed): foes at (1.5, ±1.35) with zone=2.0 -> only 2 steps ((1,0),(2,0)) are in-zone (<=4 streak!),
        // and (3,0) exits zone cleanly — so ONLY the 1.5f body-clear bound (dist from (1,0) to (1.5,1.35) = 1.44 < 1.5) rejects it!
        var foesTooTight = new List<KeepAwayFoe>
        {
            new KeepAwayFoe(1.5f, 1.35f, 2.0f, false),
            new KeepAwayFoe(1.5f, -1.35f, 2.0f, false),
        };
        var tightPlan = AICombatFlee.PlanFlight(new CombatFlightIn { Start = (0, 0), MeX = 0f, MeY = 0f, Foes = foesTooTight, Open = pass }, P);
        // Control: widen y from 1.35 -> 1.55 (dist from (1,0) = 1.63 >= 1.5, same zone=2.0) -> succeeds!
        var foesJustClear = new List<KeepAwayFoe>
        {
            new KeepAwayFoe(1.5f, 1.55f, 2.0f, false),
            new KeepAwayFoe(1.5f, -1.55f, 2.0f, false),
        };
        var clearPlan = AICombatFlee.PlanFlight(new CombatFlightIn { Start = (0, 0), MeX = 0f, MeY = 0f, Foes = foesJustClear, Open = pass }, P);
        Program.Check(!tightPlan.Ok && clearPlan.Ok && clearPlan.FollowWay,
            $"CBH L1220-B6 1.5f body-clear bound (tight=1.44 rejected, clear=1.63 accepted): tight={tightPlan.Ok} clear={clearPlan.Ok}");

        // Safety bound 2: enemy guarding the gap is actively attacking -> MUST be rejected
        var atkPlan = AICombatFlee.PlanFlight(new CombatFlightIn { Start = (0, 0), MeX = 0f, MeY = 0f, Foes = foesDynAttack, Open = pass }, P);
        Program.Check(!atkPlan.Ok,
            $"CBH L1220-B6 rejects entering attacking foe zone: ok={atkPlan.Ok} kind={atkPlan.Kind}");

        // Safety bound 3: 1-exit dead-end pocket beyond gap -> MUST be rejected
        var pocket = new HashSet<(int x, int y)> { (0, 0), (1, 0), (2, 0), (3, 0), (4, 0), (5, 0) };
        var pocketPlan = AICombatFlee.PlanFlight(new CombatFlightIn { Start = (0, 0), MeX = 0f, MeY = 0f, Foes = foesOpenGap, Open = (x, y) => pocket.Contains((x, y)) }, P);
        Program.Check(!pocketPlan.Ok,
            $"CBH L1220-B6 rejects dead-end 1-exit pocket: ok={pocketPlan.Ok} kind={pocketPlan.Kind}");

        // Safety bound 4 (CB6-S1 fixed): BOTH north gap (width 1.65, zone=2.2) and east gap (width 2.2, zone=2.5) are valid <=3-step
        // exits outside all zones at step 4; verify north-only succeeds on its own, AND when both exist, wider east gap wins!
        var northOnlyMap = new HashSet<(int x, int y)> { (0, 0), (0, 1), (0, 2), (0, 3) };
        for (int x = -2; x <= 2; x++) for (int y = 4; y <= 6; y++) northOnlyMap.Add((x, y));
        var twoGaps = new HashSet<(int x, int y)>(northOnlyMap) { (1, 0), (2, 0), (3, 0) };
        for (int x = 4; x <= 6; x++) for (int y = -2; y <= 2; y++) twoGaps.Add((x, y));
        var foesTwo = new List<KeepAwayFoe>
        {
            new KeepAwayFoe(2f, 2.2f, 2.5f, false),
            new KeepAwayFoe(2f, -2.2f, 2.5f, false),
            new KeepAwayFoe(1.65f, 2f, 2.2f, false),
            new KeepAwayFoe(-1.65f, 2f, 2.2f, false),
        };
        var northValid = AICombatFlee.PlanFlight(new CombatFlightIn { Start = (0, 0), MeX = 0f, MeY = 0f, Foes = foesTwo, Open = (x, y) => northOnlyMap.Contains((x, y)) }, P);
        var widePlan = AICombatFlee.PlanFlight(new CombatFlightIn { Start = (0, 0), MeX = 0f, MeY = 0f, Foes = foesTwo, Open = (x, y) => twoGaps.Contains((x, y)) }, P);
        string fleeSrc = Src("AICombatScriptSkill.Flee.cs");
        Program.Check(northValid.Ok && northValid.Dest.y >= 4
            && widePlan.Ok && widePlan.FollowWay && widePlan.Dest.x >= 4
            && fleeSrc.Contains("if (_fFollowWay)") && fleeSrc.Contains("AICombatFlee.ValidateEmergencyWay(_fPath, _fWayIdx, liveFoes)"),
            $"CBH L1220-B6 wider gap wins over valid narrower gap & FollowWay/dynamic recheck wired: northValid={northValid.Ok}({northValid.Dest.x},{northValid.Dest.y}) wide={widePlan.Ok}({widePlan.Dest.x},{widePlan.Dest.y})");
    }
}
