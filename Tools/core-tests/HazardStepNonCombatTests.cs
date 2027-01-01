// HazardStepNonCombatTests — non-combat damage-floor step-off and recovery regression tests.
using System;
using System.IO;
using System.Linq;
using Unity.Mathematics;

internal static class HazardStepNonCombatTests
{
    static readonly string ScriptsDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts"));
    static string Src(string name) => File.ReadAllText(Path.Combine(ScriptsDir, name));

    static CombatGuardScene.AICombatSense.Foe MakeOpenRangedFoe(int idx, float dist = 7f)
        => new CombatGuardScene.AICombatSense.Foe
        {
            E = new CombatGuardScene.Entity { Index = idx, Version = 1 },
            Id = CombatGuardScene.ObjectID.CavelingScholar,
            Name = "CavelingScholar",
            Pos = new float3(dist, 0f, 0f),
            Dist = dist,
            TargetsMe = true,
            Blocked = false,
            RangeStraight = true,
            RangeRead = true,
            Kind = new CombatGuardScene.AICombatSense.KindInfo
            {
                Known = true,
                Melee = true,
                Range = true,
                RangeP = new RangeProfile { Straight = true },
                RangeMax = 12f,
            },
        };

    static void SetupNonCombatScene(
        CombatGuardScene.World w,
        GoalKind goal,
        bool stepInCharge = false,
        bool idleInCharge = false,
        float hurtAt = 10f,
        int hp = 72,
        int maxHp = 100,
        Func<int, int, CombatGuardScene.TileCD[]> tiles = null)
    {
        CombatGuardScene.AIBrain.Reset(combatModeOn: false, inCombat: false);
        CombatGuardScene.AIBrain.Goal.kind = goal;
        CombatGuardScene.AIBrain.StepScriptInChargeResult = stepInCharge;
        CombatGuardScene.AIBrain.IdleInCharge = idleInCharge;
        CombatGuardScene.AIBrain.MaxHp = maxHp;
        w.EntityManager.PlayerHp = hp;
        CombatGuardScene.AICombatSense.Cur.Hp = hp;
        CombatGuardScene.AICombatSense.Cur.Me = float3.zero;
        CombatGuardScene.AICombatSense.Cur.HurtNow = false;
        CombatGuardScene.AICombatSense.Cur.LastHurtAt = hurtAt;
        CombatGuardScene.AIVitals.LastHurtAt = hurtAt;
        CombatGuardScene.AIBody.PlayerPos = float3.zero;
        CombatGuardScene.AITileReader.LayersFn = tiles;
    }

    static void TestPassiveProjectileHold(bool inTail)
    {
        var hold = new AIHazardStep.NonCombatDodgeOut
        {
            Kind = AIHazardStep.NonCombatDodgeKind.Projectile, Hold = true, InTail = inTail, TellId = -1, ProjCount = 1
        };
        var gw = new CombatGuardScene.World();
        var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
        SetupNonCombatScene(gw, GoalKind.Gather, hurtAt: -999f, hp: 200, maxHp: 300);
        CombatGuardScene.AIBrain.ImmediateDodgeFn = () => hold;
        var gather = new CombatGuardScene.AIGatherSkill();
        CombatGuardScene.AIBody.Current = gather;
        CombatGuardScene.AIMoveTacticClient.SetActiveBlockForTest(MoveTacticBlock.BreachFloor);
        Program.Check(!CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
            && CombatGuardScene.AIBody.Current == gather && CombatGuardScene.AIBody.StartSkillCalls == 0
            && CombatGuardScene.AIMoveTacticClient.ActiveBlock == MoveTacticBlock.BreachFloor,
            $"Passive hold must preserve gathering and safe breach_floor (tail={inTail})");

        CombatGuardScene.AIContinuousHazard.PointHazardFn = _ => true;
        bool started = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10.1f);
        var escape = CombatGuardScene.AIBody.Current as CombatGuardScene.HazardStepSkill;
        Program.Check(started && escape != null && escape.IsContHazardMode
            && CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10.2f)
            && CombatGuardScene.AIBody.Current == escape && CombatGuardScene.AIBody.StartSkillCalls == 1,
            $"Passive hold must allow continuous hazard escape to start and continue (tail={inTail})");
        CombatGuardScene.AIBrain.Reset();

        var hw = new HazardSkillScene.World();
        var hp = new HazardSkillScene.Entity { Index = 1 };
        HazardSkillScene.Scene.Reset();
        var emergency = hold;
        emergency.InTail = false;
        emergency.TellId = 0;
        foreach (var skill in new[] { HazardSkillScene.HazardStepSkill.ForProjectileDodge(), new HazardSkillScene.HazardStepSkill("foe") })
        {
            HazardSkillScene.AIBrain.ImmediateDodgeFn = () => emergency;
            skill.Start(hw, hp, 20f);
            var stop = skill.Tick(hw, hp, 20.05f);
            bool protectedStop = skill.Status == HazardSkillScene.SkillStatus.Running && math.lengthsq(stop.move) == 0f;
            HazardSkillScene.AIBrain.ImmediateDodgeFn = () => hold;
            skill.Tick(hw, hp, 20.1f);
            Program.Check(protectedStop && skill.Status == HazardSkillScene.SkillStatus.Done,
                $"{skill.Name} must finish on the first passive hold after an emergency stop (tail={inTail})");
        }

        HazardSkillScene.AIBrain.ImmediateDodgeFn = () => hold;
        HazardSkillScene.AIContinuousHazard.TileHazardFn = (x, y) => x == 0 && y == 0;
        var cont = HazardSkillScene.HazardStepSkill.ForContinuousHazard(new int2(2, 0));
        cont.Start(hw, hp, 21f);
        Program.Check(cont.Tick(hw, hp, 21.05f).move.x > 0f && cont.Status == HazardSkillScene.SkillStatus.Running,
            $"Passive hold must let the escape step leave hazardous ground (tail={inTail})");
        HazardSkillScene.AIBrain.ImmediateDodgeFn = null;
        var quiet = HazardSkillScene.HazardStepSkill.ForProjectileDodge();
        quiet.Start(hw, hp, 22f);
        quiet.Tick(hw, hp, 22.05f);
        bool waiting = quiet.Status == HazardSkillScene.SkillStatus.Running;
        quiet.Tick(hw, hp, 22.26f);
        Program.Check(waiting && quiet.Status == HazardSkillScene.SkillStatus.Done,
            "Loss of all threats must still allow the 0.20 second settling time");
        HazardSkillScene.Scene.Reset();
    }

    static void TestContinuousHazardProjectileDetour()
    {
        HazardSkillScene.Scene.Reset();
        var world = new HazardSkillScene.World();
        var player = new HazardSkillScene.Entity { Index = 1 };
        HazardSkillScene.CombatScriptSkill.RealWalk = true;
        HazardSkillScene.AIContinuousHazard.TileHazardFn = (x, y) => x == 0 && y == 0;
        var run = new HazardSkillScene.AIBrain.HoldRun { NonCombatProjHoldFrame = HazardSkillScene.Time.frameCount };
        HazardSkillScene.AIBrain._cbRuns[HazardSkillScene.AIAgent.Cur.Id] = run;
        var shots = run.NonCombatProjHoldProjs;
        shots.Add(new LiveProjectile { Y = -1.4f, DirX = 1f, Radius = 0.5f, SpeedRead = true });
        var p = CombatScriptParams.Default;
        int side = 0;
        bool active = AICombatRange.EvaluateLiveProjectiles(default, 0.3f, p.Walk, 0f, null, shots, ref side, out var live);
        var hold = AIHazardStep.PickNonCombatDodge(0f, 0f, 0.3f, p.Walk, null, shots, live, active, null, null, p);
        HazardSkillScene.AIBrain.ImmediateDodgeFn = () => hold;
        float2 Filter(float2 move) => HazardSkillScene.AIBrain.FilterNonCombatProjectileMove(world, player, move, 10.05f);

        var skill = HazardSkillScene.HazardStepSkill.ForContinuousHazard(new int2(-1, -1));
        skill.Start(world, player, 10f);
        var moveOut = Filter(skill.Tick(world, player, 10.05f).move);
        Program.Check(AIHazardStep.IsPassiveProjectileHold(hold) && math.lengthsq(Filter(new float2(-1f, -1f))) == 0f
            && skill.Status == HazardSkillScene.SkillStatus.Running && moveOut.x < -0.9f && math.abs(moveOut.y) < 1e-5f,
            "A shot south of the damage floor must divert the southwest escape west through the final movement filter");
        HazardSkillScene.Scene.Reset();
    }

    public static void Run()
    {
        TestContinuousHazardProjectileDetour();
        TestPassiveProjectileHold(inTail: false);
        TestPassiveProjectileHold(inTail: true);

        // ---- 1. NonCombatHazardTracker sliding 30s window, continuous damage latch, and quiet reset
        {
            var tr = default(NonCombatHazardTracker);
            float c1 = tr.NoteSuccessStart(0f, 5f, out bool r1);
            float c2 = tr.NoteSuccessStart(15f, 5f, out bool r2);
            float c3 = tr.NoteSuccessStart(30f, 5f, out bool r3);
            bool hit01530 = Math.Abs(c1 - 5f) < 1e-4f && !r1
                && Math.Abs(c2 - 5f) < 1e-4f && !r2
                && Math.Abs(c3 - 30f) < 1e-4f && r3 && tr.Reported && tr.WindowCount == 3;

            // Continuous damage during 30s cooldown keeps Reported latched -> 4th, 5th, 6th starts emit 0 extra reports
            tr.NoteHurt(45f);
            tr.NoteHurt(55f);
            float c4 = tr.NoteSuccessStart(61f, 5f, out bool r4);
            float c5 = tr.NoteSuccessStart(67f, 5f, out bool r5);
            float c6 = tr.NoteSuccessStart(73f, 5f, out bool r6);
            bool contNoReReport = !r4 && !r5 && !r6 && tr.Reported
                && Math.Abs(c4 - 5f) < 1e-4f && Math.Abs(c5 - 5f) < 1e-4f && Math.Abs(c6 - 30f) < 1e-4f;

            // Actual quiet gap (>30s without damage) resets Reported and allows a new incident to report once
            float c7 = tr.NoteSuccessStart(105f, 5f, out bool r7);
            bool quietReset = !tr.Reported && !r7 && tr.WindowCount == 1 && Math.Abs(c7 - 5f) < 1e-4f;
            tr.NoteSuccessStart(115f, 5f, out bool r8);
            float c9 = tr.NoteSuccessStart(125f, 5f, out bool r9);
            bool newIncidentReportsOnce = !r8 && r9 && tr.Reported && Math.Abs(c9 - 30f) < 1e-4f;

            // 0 / 20 / 40s spread (>30s window) must NOT trigger 30s cooldown or report
            var trSpread = default(NonCombatHazardTracker);
            float s1 = trSpread.NoteSuccessStart(0f, 5f, out bool sr1);
            float s2 = trSpread.NoteSuccessStart(20f, 5f, out bool sr2);
            float s3 = trSpread.NoteSuccessStart(40f, 5f, out bool sr3);
            bool spreadNoTrigger = Math.Abs(s1 - 5f) < 1e-4f && Math.Abs(s2 - 5f) < 1e-4f && Math.Abs(s3 - 5f) < 1e-4f
                && !sr1 && !sr2 && !sr3 && !trSpread.Reported && trSpread.WindowCount == 2;

            Program.Check(hit01530 && contNoReReport && quietReset && newIncidentReportsOnce && spreadNoTrigger,
                $"HSN tracker window: 0/15/30={hit01530}, contNoReReport={contNoReReport}, quietReset={quietReset}, newIncident={newIncidentReportsOnce}, 0/20/40={spreadNoTrigger}");
        }

        // ---- 2. 1A damage-floor tile-layer boundary via real production NonCombatHazardTick in CombatGuardScene
        {
            var gw = new CombatGuardScene.World();
            var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
            var acid = new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.groundSlime, tileset = 6 } };
            var burn = new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.groundSlime, tileset = 3 } };
            var slowOnly = new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.groundSlime, tileset = 0 } };
            var plainDirt = new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.ground, tileset = 0 } };

            // Own tile (0,0) acid -> starts
            SetupNonCombatScene(gw, GoalKind.None, tiles: (x, y) => x == 0 && y == 0 ? acid : null);
            bool ownTileStarts = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIBody.StartSkillCalls == 1
                && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill;

            // Diagonal 1 tile (1,1) ONLY burning -> starts
            SetupNonCombatScene(gw, GoalKind.None, tiles: (x, y) => x == 1 && y == 1 ? burn : null);
            bool diag1Starts = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIBody.StartSkillCalls == 1
                && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill;

            // 2 tiles away (2,0) & (2,2) ONLY acid -> does NOT start (0 moves)
            SetupNonCombatScene(gw, GoalKind.None, tiles: (x, y) => (x == 2 && y == 0) || (x == 2 && y == 2) ? acid : null);
            bool dist2NoStart = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIBody.StartSkillCalls == 0
                && CombatGuardScene.AIBody.Current == null;

            // Slow-only slime (132,0) on (0,0) -> does NOT start
            SetupNonCombatScene(gw, GoalKind.None, tiles: (x, y) => x == 0 && y == 0 ? slowOnly : null);
            bool slowOnlyNoStart = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIBody.StartSkillCalls == 0;

            // Plain dirt / no damage floor -> does NOT start
            SetupNonCombatScene(gw, GoalKind.None, tiles: (x, y) => x == 0 && y == 0 ? plainDirt : null);
            bool noFloorNoStart = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIBody.StartSkillCalls == 0;

            Program.Check(ownTileStarts && diag1Starts && dist2NoStart && slowOnlyNoStart && noFloorNoStart,
                $"HSN 1A tile boundary (real NonCombatHazardTick): own={ownTileStarts}, diag1={diag1Starts}, dist2NoStart={dist2NoStart}, slowOnlyNoStart={slowOnlyNoStart}, noFloorNoStart={noFloorNoStart}");
        }

        // ---- 3. 2A goal eligibility: None, StepScriptInCharge, IdleInCharge positive; Maintenance without script ownership remains untouched
        {
            var gw = new CombatGuardScene.World();
            var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
            var acid = new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.groundSlime, tileset = 6 } };
            Func<int, int, CombatGuardScene.TileCD[]> onAcid = (x, y) => x == 0 && y == 0 ? acid : null;

            SetupNonCombatScene(gw, GoalKind.None, tiles: onAcid);
            bool noneOk = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f) && CombatGuardScene.AIBody.StartSkillCalls == 1;

            SetupNonCombatScene(gw, GoalKind.Follow, stepInCharge: true, tiles: onAcid);
            CombatGuardScene.AIBrain.RunBeginPreparation(gw, gp, 9.9f, "follow", false, false);
            CombatGuardScene.AIBrain._held = new object();
            CombatGuardScene.AIBrain.PendingPick = true;
            bool stepOk = CombatGuardScene.AIBrain.S.Preparation != null
                && CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIBody.StartSkillCalls == 1 && CombatGuardScene.AIBrain.S.Preparation == null
                && CombatGuardScene.AIBrain.CancelPrepCalls == 1 && CombatGuardScene.AIBrain._held == null
                && !CombatGuardScene.AIBrain.PendingPick && !CombatGuardScene.AIBrain.S._reflexStart;

            SetupNonCombatScene(gw, GoalKind.None, idleInCharge: true, tiles: onAcid);
            bool idleOk = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f) && CombatGuardScene.AIBody.StartSkillCalls == 1;

            // Non-script-owned step (stepInCharge: false): NonCombatHazardTick == false, StartSkillCalls == 0, no preparation cancelled
            SetupNonCombatScene(gw, GoalKind.Maintenance, stepInCharge: false, idleInCharge: false, tiles: onAcid);
            CombatGuardScene.AIBrain.RunBeginPreparation(gw, gp, 9.9f, "maintenance", false, false);
            var existing = CombatGuardScene.AIBrain.S.Preparation;
            bool maintBlocked = existing != null && !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIBrain.S.Preparation == existing
                && CombatGuardScene.AIBody.StartSkillCalls == 0
                && CombatGuardScene.AIBrain.CancelPrepCalls == 0;

            // Detonate waiting blocks entry
            SetupNonCombatScene(gw, GoalKind.None, tiles: onAcid);
            CombatGuardScene.AIDetonate.Waiting = true;
            bool blastWaitBlocked = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f) && CombatGuardScene.AIBody.StartSkillCalls == 0;

            Program.Check(noneOk && stepOk && idleOk && maintBlocked && blastWaitBlocked,
                $"HSN 2A goal eligibility & guards: none={noneOk}, step={stepOk}, idle={idleOk}, maintBlocked={maintBlocked}, blastWait={blastWaitBlocked}");
        }

        // ---- 4. Start failure / exception does NOT count toward 3A repeat and arms 5s cooldown (0 next-frame restarts)
        {
            var gw = new CombatGuardScene.World();
            var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
            var acid = new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.groundSlime, tileset = 6 } };
            Func<int, int, CombatGuardScene.TileCD[]> onAcid = (x, y) => x == 0 && y == 0 ? acid : null;

            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 10f, tiles: onAcid);
            CombatGuardScene.AIBody.FailNextStart = true;
            bool failRet = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f);
            bool failNoCount = !failRet
                && CombatGuardScene.AIBody.StartSkillCalls == 1
                && CombatGuardScene.AIBrain.ActiveRun.NonCombatHazard.WindowCount == 0
                && CombatGuardScene.AIBrain.ActiveRun.NonCombatHazard.Streak == 0
                && CombatGuardScene.AIBrain.UpperReports.Count == 0
                && CombatGuardScene.AIBrain.CombatScriptNoThreatCooling(10.1f);
            // Next frame: still cooling -> 0 restarts
            bool failNextZero = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10.1f)
                && CombatGuardScene.AIBody.StartSkillCalls == 1;

            // Start exception also arms cooldown, skips repeat count, and prevents next-frame restart
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 20f, tiles: onAcid);
            CombatGuardScene.AIBody.ThrowNextStart = true;
            bool throwRet = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 20f);
            bool throwNextZero = !throwRet
                && CombatGuardScene.AIBody.StartSkillCalls == 1
                && CombatGuardScene.AIBrain.ActiveRun.NonCombatHazard.WindowCount == 0
                && CombatGuardScene.AIBrain.CombatScriptNoThreatCooling(20.1f)
                && !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 20.1f)
                && CombatGuardScene.AIBody.StartSkillCalls == 1;

            Program.Check(failNoCount && failNextZero && throwNextZero,
                $"HSN start failure & throw guard: failNoCount={failNoCount}, failNextZero={failNextZero}, throwNextZero={throwNextZero}");
        }

        // ---- 5. End-to-end 3A repeat via real NonCombatHazardTick: 0/15/30 reports once with hp/maxHp; continuous 4th/5th = 0; quiet -> re-reports; 0/20/40 = 0
        {
            var gw = new CombatGuardScene.World();
            var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
            var acid = new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.groundSlime, tileset = 6 } };
            Func<int, int, CombatGuardScene.TileCD[]> onAcid = (x, y) => x == 0 && y == 0 ? acid : null;

            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 0f, hp: 72, maxHp: 100, tiles: onAcid);
            bool s1 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 0f);
            CombatGuardScene.AIBody.Current = null; // skill completed
            CombatGuardScene.AICombatSense.Cur.LastHurtAt = 15f;
            CombatGuardScene.AIVitals.LastHurtAt = 15f;
            bool s2 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 15f);
            CombatGuardScene.AIBody.Current = null;
            CombatGuardScene.AICombatSense.Cur.LastHurtAt = 30f;
            CombatGuardScene.AIVitals.LastHurtAt = 30f;
            bool s3 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 30f);
            CombatGuardScene.AIBody.Current = null;

            bool thirdReportedOnce = s1 && s2 && s3
                && CombatGuardScene.AIBrain.UpperReports.Count == 1
                && !CombatGuardScene.AIBrain.UpperReports[0].immediate
                && CombatGuardScene.AIBrain.UpperReports[0].text.Contains("3회 반복")
                && CombatGuardScene.AIBrain.UpperReports[0].text.Contains("HP 72/100")
                && CombatGuardScene.AIBrain.CombatScriptNoThreatCooling(59.5f)
                && !CombatGuardScene.AIBrain.CombatScriptNoThreatCooling(60.1f);

            // During 30s cooldown: boxed (no safe tile) stays blocked with 0 reports, while underfoot floor with open safe tile steps off via priority-3 (0 extra reports)
            CombatGuardScene.HazardStepSkill.PickContHazardDestFn = () => null;
            CombatGuardScene.AICombatSense.Cur.LastHurtAt = 45f; CombatGuardScene.AIVitals.LastHurtAt = 45f;
            bool cool45Boxed = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 45f);
            CombatGuardScene.HazardStepSkill.PickContHazardDestFn = null;
            CombatGuardScene.AIBrain.ActiveRun.NonCombatContHazardRetryAt = -99f;
            CombatGuardScene.AICombatSense.Cur.LastHurtAt = 55f; CombatGuardScene.AIVitals.LastHurtAt = 55f;
            bool cool55OpenEscape = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 55f)
                && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill hsCool && hsCool.IsContHazardMode;
            CombatGuardScene.AIBody.Current = null;
            CombatGuardScene.AICombatSense.Cur.LastHurtAt = 61f; CombatGuardScene.AIVitals.LastHurtAt = 61f;
            bool s4 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 61f);
            CombatGuardScene.AIBody.Current = null;
            CombatGuardScene.AICombatSense.Cur.LastHurtAt = 67f; CombatGuardScene.AIVitals.LastHurtAt = 67f;
            bool s5 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 67f);
            CombatGuardScene.AIBody.Current = null;
            bool contZeroExtra = cool45Boxed && cool55OpenEscape && s4 && s5 && CombatGuardScene.AIBrain.UpperReports.Count == 1;

            // Quiet interval (>30s no damage: t=67 -> t=105), then new 3-hit burst (105, 115, 125) -> 2nd report
            CombatGuardScene.AICombatSense.Cur.LastHurtAt = 105f; CombatGuardScene.AIVitals.LastHurtAt = 105f;
            bool n1 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 105f);
            CombatGuardScene.AIBody.Current = null;
            CombatGuardScene.AICombatSense.Cur.LastHurtAt = 115f; CombatGuardScene.AIVitals.LastHurtAt = 115f;
            bool n2 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 115f);
            CombatGuardScene.AIBody.Current = null;
            CombatGuardScene.AICombatSense.Cur.LastHurtAt = 125f; CombatGuardScene.AIVitals.LastHurtAt = 125f;
            bool n3 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 125f);
            bool afterQuietReReports = n1 && n2 && n3 && CombatGuardScene.AIBrain.UpperReports.Count == 2;

            // 0 / 20 / 40s spread -> 0 reports, cooldown stays 5s
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 0f, tiles: onAcid);
            CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 0f);
            CombatGuardScene.AIBody.Current = null;
            CombatGuardScene.AICombatSense.Cur.LastHurtAt = 20f; CombatGuardScene.AIVitals.LastHurtAt = 20f;
            CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 20f);
            CombatGuardScene.AIBody.Current = null;
            CombatGuardScene.AICombatSense.Cur.LastHurtAt = 40f; CombatGuardScene.AIVitals.LastHurtAt = 40f;
            CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 40f);
            bool spreadZeroReports = CombatGuardScene.AIBrain.UpperReports.Count == 0
                && CombatGuardScene.AIBrain.CombatScriptNoThreatCooling(44.5f)
                && !CombatGuardScene.AIBrain.CombatScriptNoThreatCooling(45.5f);

            Program.Check(thirdReportedOnce && contZeroExtra && afterQuietReReports && spreadZeroReports,
                $"HSN 3A real scene: thirdOnce={thirdReportedOnce}, contZeroExtra={contZeroExtra}, afterQuiet={afterQuietReReports}, spreadZero={spreadZeroReports}");
        }

        // ---- 6. G14 threat boundary: open-line straight shooter blocks entry AND stops running HazardStepSkill immediately (0s delay)
        {
            var gw = new CombatGuardScene.World();
            var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
            var acid = new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.groundSlime, tileset = 6 } };
            Func<int, int, CombatGuardScene.TileCD[]> onAcid = (x, y) => x == 0 && y == 0 ? acid : null;

            // Open-line shooter present -> ObserveThreat=false, RangedOpenFoe=true -> blocks entry
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 10f, tiles: onAcid);
            CombatGuardScene.AIEdge.ObserveThreatFn = (e, d) => false;
            CombatGuardScene.AICombatSense.Cur.Foes.Add(MakeOpenRangedFoe(501));
            bool shooterBlocksEntry = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIBody.StartSkillCalls == 0;

            // Start cleanly with no threat, hold while running, then shooter appears -> immediate Stop + returns false
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 10f, tiles: onAcid);
            bool started = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill;
            bool heldNoThreat = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10.2f)
                && CombatGuardScene.AIBody.StopCalls == 0;
            CombatGuardScene.AICombatSense.Cur.Foes.Add(MakeOpenRangedFoe(502));
            bool stoppedOnShooter = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10.4f)
                && CombatGuardScene.AIBody.StopCalls == 1
                && CombatGuardScene.AIBody.LastStopWhy.Contains("위협 적 감지")
                && CombatGuardScene.AIBody.Current.Status == CombatGuardScene.SkillStatus.Cancelled;

            Program.Check(shooterBlocksEntry && started && heldNoThreat && stoppedOnShooter,
                $"HSN G14 open-line shooter: blocksEntry={shooterBlocksEntry}, started={started}, held={heldNoThreat}, stoppedImmediate={stoppedOnShooter}");

            // Lazy threat check on quiet frames (safe ground), proactive detection on underfoot acid, immediate stop on combat flags, and exception seal.
            int observeCalls = 0;
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: -999f, tiles: null);
            CombatGuardScene.AIEdge.ObserveThreatFn = (e, d) => { observeCalls++; return false; };
            CombatGuardScene.AICombatSense.Cur.Foes.Add(MakeOpenRangedFoe(503));
            bool quietZeroObserve = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f) && observeCalls == 0;

            int acidObserveCalls = 0;
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: -999f, tiles: onAcid);
            CombatGuardScene.AIEdge.ObserveThreatFn = (e, d) => { acidObserveCalls++; return false; };
            CombatGuardScene.AICombatSense.Cur.Foes.Add(MakeOpenRangedFoe(504));
            bool acidProactiveObserve = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f) && acidObserveCalls >= 1;

            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 10f, tiles: onAcid);
            CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f);
            CombatGuardScene.AICombatChoices.On = true;
            bool stopOnCombatChoices = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10.2f)
                && CombatGuardScene.AIBody.StopCalls == 1;

            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 10f, tiles: onAcid);
            CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f);
            CombatGuardScene.AIBrain._inCombat = true;
            bool stopOnInCombat = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10.2f)
                && CombatGuardScene.AIBody.StopCalls == 1;

            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 10f, tiles: (x, y) => throw new InvalidOperationException("tile boom"));
            bool exceptionSealed = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIPlayerSpikeMod.Logs.Any(l => l.Contains("ERR:noncombat hazard tick failed"));

            Program.Check(quietZeroObserve && acidProactiveObserve && stopOnCombatChoices && stopOnInCombat && exceptionSealed,
                $"HSN lazy threat & combat stop & exception seal: quietZero={quietZeroObserve}, acidProactive={acidProactiveObserve}, cbOn={stopOnCombatChoices}, inCb={stopOnInCombat}, sealed={exceptionSealed}");
        }

        // ---- 7. G11 cooldown boundary: safe-underfoot/boxed stays blocked; underfoot damage floor with open safe exit escapes via priority-3
        {
            var gw = new CombatGuardScene.World();
            var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
            var acid = new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.groundSlime, tileset = 6 } };
            // Safe underfoot (acid only at adjacent (1,1), residual DoT) -> stays blocked during cooldown
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 12f, hp: 70, maxHp: 100, tiles: (x, y) => x == 1 && y == 1 ? acid : null);
            CombatGuardScene.AIBrain.SetCombatNoThreatCooldown(15f);
            CombatGuardScene.AIBrain.SetCombatNoThreatSuppress(-99f);
            CombatGuardScene.AIBrain._hpAtLastCall = 70;
            CombatGuardScene.AIObservation.Next.health = 70;
            CombatGuardScene.AIObservation.Next.maxHealth = 100;

            bool adjHazardDuringCool = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 12f);
            bool sdDuringCool = CombatGuardScene.AIBrain.CallSelfDefence(gw, gp, 12f);
            CombatGuardScene.AIBrain.RunIdleWatchAndPrepare(gw, gp, 12f, hpNow: 70, running: false);
            bool safeFootBlocked = !adjHazardDuringCool && !sdDuringCool && !CombatGuardScene.AIBrain._sd
                && CombatGuardScene.AIBrain.StepPrepCalls == 0 && CombatGuardScene.AIBrain.S.Preparation == null
                && !CombatGuardScene.AIBrain._issuePending && CombatGuardScene.AIBody.StartSkillCalls == 0;

            // Underfoot (0,0) acid + open safe tile during 30s cooldown -> escapes via priority-3 without triggering upper reports or prep
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 12f, hp: 70, maxHp: 100, tiles: (x, y) => x == 0 && y == 0 ? acid : null);
            CombatGuardScene.AIBrain.SetCombatNoThreatCooldown(15f);
            CombatGuardScene.AIBrain.SetCombatNoThreatSuppress(-99f);
            bool footEscapesCool = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 12f)
                && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill hsG11 && hsG11.IsContHazardMode
                && CombatGuardScene.AIBrain.UpperReports.Count == 0;

            Program.Check(safeFootBlocked && footEscapesCool,
                $"HSN G11 cooldown hurt: safeFootBlocked={safeFootBlocked}, footEscapesCool={footEscapesCool}");
        }

        // ---- 8. K2 real production HazardStepSkill (HazardSkillScene): metadata, StepOff, EatOnce 3 exit paths (!eatActive / ateNow / GiveUp), Cleanup
        {
            var w = new HazardSkillScene.World();
            var p = new HazardSkillScene.Entity { Index = 1 };
            var acid = new[] { new HazardSkillScene.TileCD { tileType = HazardSkillScene.TileType.groundSlime, tileset = 6 } };

            // Path 1: !eatActive (no food) -> StepOff -> EatOnce -> Done
            HazardSkillScene.Scene.Reset();
            HazardSkillScene.AITileReader.LayersFn = (x, y) => x == 0 && y == 0 ? acid : null;
            HazardSkillScene.AICombatSense.Next.Me = float3.zero;
            HazardSkillScene.AICombatSense.Next.Hp = 80;
            HazardSkillScene.CombatScriptSkill.NextEatFacts = new CombatEatFacts { HasFood = false, Missing = 20, Gap = true, GapWhy = "대상 없음" };
            var sk1 = new HazardSkillScene.HazardStepSkill();
            bool metaOk = sk1.Key == "hazard_step" && sk1.Name == "위험 바닥 비킴" && !sk1.IsWalkSkill && sk1.SuppressFailureReport;
            bool start1 = sk1.Start(w, p, 10f);
            var bi1 = sk1.Tick(w, p, 10.1f); // StepOff moves toward safe tile
            bool walked1 = sk1.Status == HazardSkillScene.SkillStatus.Running && HazardSkillScene.CombatScriptSkill.WalkCalls == 1 && math.lengthsq(bi1.move) > 0.5f;
            // Reach safe tile (moved >= 1.2) -> EatOnce sees !c.Eat -> Done immediately
            HazardSkillScene.AICombatSense.Next.Me = new float3(2f, 0f, 0f);
            sk1.Tick(w, p, 10.3f);
            bool pathNoFoodDone = sk1.Status == HazardSkillScene.SkillStatus.Done
                && HazardSkillScene.AIBrain.NoteNoneReobserveCalls == 1
                && HazardSkillScene.AIPlayerSpikeMod.Logs.Any(l => l.Contains("HAZARD-STEP noncombat done") && l.Contains("ate=0"));

            // Path 2: ateNow (food eaten) -> EatOnce holds secondary -> count drops -> Done with ate=1
            HazardSkillScene.Scene.Reset();
            HazardSkillScene.AIBrain.Goal.kind = GoalKind.Follow; // non-None should not call NoteNoneReobserveAfterCombat
            HazardSkillScene.AITileReader.LayersFn = (x, y) => x == 0 && y == 0 ? acid : null;
            HazardSkillScene.AICombatSense.Next.Me = float3.zero;
            HazardSkillScene.AICombatSense.Next.Hp = 50;
            HazardSkillScene.AIBody.HeldSlot = 0;
            HazardSkillScene.AICombatArms.ToHotbarResult = 3;
            HazardSkillScene.CombatScriptSkill.NextEatId = HazardSkillScene.ObjectID.HeartBerry;
            HazardSkillScene.CombatScriptSkill.NextEatSlot = 3;
            HazardSkillScene.CombatScriptSkill.ItemCount = 5;
            HazardSkillScene.CombatScriptSkill.NextEatFacts = new CombatEatFacts
            {
                HasFood = true, Missing = 50, FoodHeal = 40, SmallestHeal = 40,
                FoodHot = false, BuffLeft = 0f, Attached = false, Gap = true, GapWhy = "대상 없음",
            };
            var sk2 = new HazardSkillScene.HazardStepSkill();
            sk2.Start(w, p, 20f);
            HazardSkillScene.AICombatSense.Next.Me = new float3(2f, 0f, 0f);
            var biEat1 = sk2.Tick(w, p, 20.2f); // StepOff finishes -> EatOnce starts -> selects slot 3
            bool eatAskSlot = sk2.Status == HazardSkillScene.SkillStatus.Running && biEat1.slot == 3 && !biEat1.secondary;
            HazardSkillScene.AIBody.HeldSlot = 3;
            var biEat2 = sk2.Tick(w, p, 20.3f); // in hand -> secondary held
            bool eatHoldSec = sk2.Status == HazardSkillScene.SkillStatus.Running && biEat2.slot == 3 && biEat2.secondary;
            HazardSkillScene.CombatScriptSkill.ItemCount = 4; // consumed
            var biEat3 = sk2.Tick(w, p, 20.4f); // ateNow -> Done
            bool pathAteDone = sk2.Status == HazardSkillScene.SkillStatus.Done
                && biEat3.slot == 0
                && HazardSkillScene.AIVitals.NoteAteCalls == 1
                && HazardSkillScene.AIExperience.AteCalls == 1
                && HazardSkillScene.AIBrain.NoteNoneReobserveCalls == 0
                && HazardSkillScene.AIPlayerSpikeMod.Logs.Any(l => l.Contains("HAZARD-STEP noncombat done") && l.Contains("ate=1"));

            // Path 3: GiveUp (count never drops past EatGiveUpSeconds) -> Done (never hangs)
            HazardSkillScene.Scene.Reset();
            HazardSkillScene.AITileReader.LayersFn = (x, y) => x == 0 && y == 0 ? acid : null;
            HazardSkillScene.AICombatSense.Next.Me = float3.zero;
            HazardSkillScene.AICombatSense.Next.Hp = 50;
            HazardSkillScene.AIBody.HeldSlot = 0;
            HazardSkillScene.AICombatArms.ToHotbarResult = 4;
            HazardSkillScene.CombatScriptSkill.NextEatId = HazardSkillScene.ObjectID.HeartBerry;
            HazardSkillScene.CombatScriptSkill.NextEatSlot = 4;
            HazardSkillScene.CombatScriptSkill.ItemCount = 5;
            HazardSkillScene.CombatScriptSkill.NextEatFacts = new CombatEatFacts
            {
                HasFood = true, Missing = 50, FoodHeal = 40, SmallestHeal = 40,
                FoodHot = false, BuffLeft = 0f, Attached = false, Gap = true, GapWhy = "대상 없음",
            };
            var sk3 = new HazardSkillScene.HazardStepSkill();
            sk3.Start(w, p, 30f);
            HazardSkillScene.AICombatSense.Next.Me = new float3(2f, 0f, 0f);
            sk3.Tick(w, p, 30.2f); // enters EatOnce
            bool stillEating = sk3.Status == HazardSkillScene.SkillStatus.Running;
            sk3.Tick(w, p, 30.2f + CombatScriptParams.Default.EatGiveUpSeconds + 0.1f); // GiveUp -> Done
            bool pathGiveUpDone = stillEating && sk3.Status == HazardSkillScene.SkillStatus.Done
                && HazardSkillScene.AIVitals.NoteAteCalls == 0
                && HazardSkillScene.AIPlayerSpikeMod.Logs.Any(l => l.Contains("HAZARD-STEP noncombat done") && l.Contains("ate=0"));
            sk3.Cleanup(w);

            Program.Check(metaOk && start1 && walked1 && pathNoFoodDone && eatAskSlot && eatHoldSec && pathAteDone && pathGiveUpDone,
                $"HSN K2 HazardStepSkill: meta={metaOk}, walked={walked1}, noFood={pathNoFoodDone}, eatAsk={eatAskSlot}, eatSec={eatHoldSec}, ate={pathAteDone}, giveUp={pathGiveUpDone}");

            // Path 4: Sleep & Use goals skip EatOnce (both after StepOff and when no safe tile exists) without preparing/eating food
            HazardSkillScene.Scene.Reset();
            HazardSkillScene.AIBrain.Goal.kind = GoalKind.Sleep;
            HazardSkillScene.AITileReader.LayersFn = (x, y) => x == 0 && y == 0 ? acid : null;
            HazardSkillScene.AICombatSense.Next.Me = float3.zero;
            HazardSkillScene.AICombatSense.Next.Hp = 50;
            HazardSkillScene.AIBody.HeldSlot = 0;
            HazardSkillScene.AICombatArms.ToHotbarResult = 3;
            HazardSkillScene.CombatScriptSkill.NextEatId = HazardSkillScene.ObjectID.HeartBerry;
            HazardSkillScene.CombatScriptSkill.NextEatSlot = 3;
            HazardSkillScene.CombatScriptSkill.ItemCount = 5;
            HazardSkillScene.CombatScriptSkill.NextEatFacts = new CombatEatFacts { HasFood = true, Missing = 50, FoodHeal = 40, SmallestHeal = 40, Gap = true, GapWhy = "대상 없음" };
            var skSleep = new HazardSkillScene.HazardStepSkill();
            skSleep.Start(w, p, 40f);
            var biSleepStep = skSleep.Tick(w, p, 40.1f);
            bool sleepWalked = skSleep.Status == HazardSkillScene.SkillStatus.Running && math.lengthsq(biSleepStep.move) > 0.5f;
            HazardSkillScene.AICombatSense.Next.Me = new float3(2f, 0f, 0f);
            var biSleepDone = skSleep.Tick(w, p, 40.2f);
            bool sleepSkippedEat = sleepWalked && skSleep.Status == HazardSkillScene.SkillStatus.Done
                && !biSleepDone.secondary && biSleepDone.slot == -1
                && HazardSkillScene.AIVitals.NoteAteCalls == 0 && HazardSkillScene.AIExperience.AteCalls == 0
                && HazardSkillScene.AIPlayerSpikeMod.Logs.Any(l => l.Contains("HAZARD-STEP noncombat done") && l.Contains("ate=0"));

            HazardSkillScene.Scene.Reset();
            HazardSkillScene.AIBrain.Goal.kind = GoalKind.Use;
            HazardSkillScene.AITileReader.LayersFn = (x, y) => x == 0 && y == 0 ? acid : null;
            var walled = new CombatGround(7);
            walled.Build(0f, 0f, 50f, (x, y) => (x == 0 && y == 0) ? CombatGround.Open : CombatGround.Tile);
            HazardSkillScene.AICombatSense.NextGround = walled; // no reachable safe tile -> starts immediately in EatOnce
            HazardSkillScene.AICombatSense.Next.Me = float3.zero;
            HazardSkillScene.AICombatSense.Next.Hp = 50;
            HazardSkillScene.CombatScriptSkill.NextEatId = HazardSkillScene.ObjectID.HeartBerry;
            HazardSkillScene.CombatScriptSkill.NextEatSlot = 3;
            HazardSkillScene.CombatScriptSkill.ItemCount = 5;
            HazardSkillScene.CombatScriptSkill.NextEatFacts = new CombatEatFacts { HasFood = true, Missing = 50, FoodHeal = 40, SmallestHeal = 40, Gap = true, GapWhy = "대상 없음" };
            var skUse = new HazardSkillScene.HazardStepSkill();
            skUse.Start(w, p, 50f);
            var biUseDone = skUse.Tick(w, p, 50.1f);
            bool useNoSafeSkippedEat = skUse.Status == HazardSkillScene.SkillStatus.Done
                && !biUseDone.secondary && biUseDone.slot == -1
                && HazardSkillScene.AIVitals.NoteAteCalls == 0 && HazardSkillScene.AIExperience.AteCalls == 0
                && HazardSkillScene.AIPlayerSpikeMod.Logs.Any(l => l.Contains("HAZARD-STEP noncombat done") && l.Contains("ate=0"));
            Program.Check(sleepSkippedEat && useNoSafeSkippedEat,
                $"HSN sleep/use skip EatOnce: sleepAfterStepOff={sleepSkippedEat}, useNoSafeTile={useNoSafeSkippedEat}");
        }

        // ---- 9. Wiring checks: Loop.cs 1-line hook, Motion.cs SelfDefence guard, AIHazardStepSkill.cs + .meta
        {
            string loop = Src("AIBrain.Loop.cs");
            string motion = Src("AIBrain.Loop.Motion.cs");
            int cbIdx = loop.IndexOf("if (CombatScriptTick(server, player, now)) return;", StringComparison.Ordinal);
            int ncIdx = loop.IndexOf("if (NonCombatHazardTick(server, player, now)) return;", StringComparison.Ordinal);
            bool loopOrder = cbIdx > 0 && ncIdx > cbIdx && ncIdx - cbIdx < 80;
            bool sdGuard = motion.Contains("if (near == null && !_sd) hurt = false;");
            bool metaExists = File.Exists(Path.Combine(ScriptsDir, "AIHazardStepSkill.cs.meta"));

            Program.Check(loopOrder && sdGuard && metaExists,
                $"HSN wiring: loopOrder={loopOrder}, sdGuard={sdGuard}, metaExists={metaExists}");
        }

        // ---- 10. Integer tile-center target (matching AIBody.TileOf math.round): 1x1 hazard tile (-43,28) steps cleanly onto safe diagonal (-44,27)
        {
            var w = new HazardSkillScene.World();
            var p = new HazardSkillScene.Entity { Index = 1 };
            var acid = new[] { new HazardSkillScene.TileCD { tileType = HazardSkillScene.TileType.groundSlime, tileset = 6 } };

            HazardSkillScene.Scene.Reset();
            HazardSkillScene.AITileReader.LayersFn = (x, y) => x == -43 && y == 28 ? acid : null;
            HazardSkillScene.AICombatSense.Next.Me = new float3(-43f, 0f, 28f);
            HazardSkillScene.AICombatSense.Next.Hp = 80;
            HazardSkillScene.CombatScriptSkill.NextEatFacts = new CombatEatFacts { HasFood = false, Missing = 20, Gap = true, GapWhy = "대상 없음" };
            var sk = new HazardSkillScene.HazardStepSkill();
            sk.Start(w, p, 50f);

            float t = 50f;
            int ticks = 0;
            while (sk.Status == HazardSkillScene.SkillStatus.Running && ticks < 20)
            {
                t += 0.05f;
                var bi = sk.Tick(w, p, t);
                if (sk.Status == HazardSkillScene.SkillStatus.Running && math.lengthsq(bi.move) > 1e-6f)
                {
                    var dir = math.normalize(bi.move);
                    var cur = HazardSkillScene.AICombatSense.Next.Me;
                    HazardSkillScene.AICombatSense.Next.Me = new float3(cur.x + dir.x * 0.25f, 0f, cur.z + dir.y * 0.25f);
                }
                ticks++;
            }
            var endPos = HazardSkillScene.AICombatSense.Next.Me;
            int endTx = (int)math.round(endPos.x), endTz = (int)math.round(endPos.z);
            bool exitedHazardTile = sk.Status == HazardSkillScene.SkillStatus.Done && !(endTx == -43 && endTz == 28) && endTx == -44 && endTz == 27;

            string hzSrc = Src("AIHazardStepSkill.cs");
            string cbSrc = Src("AICombatScriptSkill.cs");
            bool noHalfOffset = !hzSrc.Contains("dest.x + 0.5f") && !hzSrc.Contains("dest.y + 0.5f")
                && !cbSrc.Contains("dest.x + 0.5f") && !cbSrc.Contains("dest.y + 0.5f");

            Program.Check(exitedHazardTile && noHalfOffset,
                $"HSN tile-center target: done={sk.Status == HazardSkillScene.SkillStatus.Done}, end=({endPos.x:F2},{endPos.z:F2})->tile=({endTx},{endTz}), noHalfOffset={noHalfOffset}");
        }

        // ---- 11. Proactive continuous hazard step-off (CombatGuardScene + HazardSkillScene)
        {
            var gw = new CombatGuardScene.World();
            var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };

            // Starts proactively without hurtRecent even during Follow goal or EatSkill
            SetupNonCombatScene(gw, GoalKind.Follow, hurtAt: -999f);
            CombatGuardScene.AIBody.Current = new CombatGuardScene.EatSkill { Status = CombatGuardScene.SkillStatus.Running };
            CombatGuardScene.AIContinuousHazard.PointHazardFn = pt => math.lengthsq(pt) <= 2.25f;
            bool contStartsNoHurt = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill hsCont && hsCont.IsContHazardMode;

            // Running continuous hazard yields to immediate projectile dodge and boss pass-by
            CombatGuardScene.AIBrain.ImmediateDodgeFn = () => new AIHazardStep.NonCombatDodgeOut { Kind = AIHazardStep.NonCombatDodgeKind.Projectile, MoveX = 0f, MoveY = 1f, ProjCount = 1 };
            bool contYieldsToProj = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10.1f)
                && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill hsP && hsP.IsProjDodgeMode;
            CombatGuardScene.AIBrain.ImmediateDodgeFn = null;

            // Running ranged-clear yields to priority 3 continuous hazard
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: -999f);
            CombatGuardScene.AIBody.Current = CombatGuardScene.HazardStepSkill.ForRangedClear("Shaman");
            CombatGuardScene.AIBody.Current.Status = CombatGuardScene.SkillStatus.Running;
            CombatGuardScene.AIContinuousHazard.PointHazardFn = pt => math.lengthsq(pt) <= 2.25f;
            bool rcYieldsToCont = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 11f)
                && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill hsRc2 && hsRc2.IsContHazardMode;

            // Running legacy floor mode yields to priority 3 continuous hazard
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: -999f);
            CombatGuardScene.AIBody.Current = new CombatGuardScene.HazardStepSkill { Status = CombatGuardScene.SkillStatus.Running };
            CombatGuardScene.AIContinuousHazard.PointHazardFn = pt => math.lengthsq(pt) <= 2.25f;
            bool floorYieldsToCont = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 12f)
                && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill hsFl2 && hsFl2.IsContHazardMode;

            // Boxed in CombatGuardScene (TryPickContHazardDest == false): arms 1.5s retry WITHOUT interrupting active walk
            SetupNonCombatScene(gw, GoalKind.Follow, hurtAt: -999f);
            var activeWalk = new CombatGuardScene.TravelSkill { Status = CombatGuardScene.SkillStatus.Running };
            CombatGuardScene.AIBody.Current = activeWalk;
            CombatGuardScene.AIContinuousHazard.PointHazardFn = pt => math.lengthsq(pt) <= 2.25f;
            CombatGuardScene.HazardStepSkill.PickContHazardDestFn = () => null;
            bool boxedNoInterrupt = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 13f)
                && CombatGuardScene.AIBody.Current == activeWalk
                && CombatGuardScene.AIBody.StartSkillCalls == 0
                && Math.Abs(CombatGuardScene.AIBrain.ActiveRun.NonCombatContHazardRetryAt - (13f + AIHazardStep.ContHazardBoxedRetrySeconds)) < 1e-3f;

            // Corridor repeat-passage backoff: 3rd attempt within 8s & 4 tiles arms 6s cooldown without interrupting walk
            SetupNonCombatScene(gw, GoalKind.Follow, hurtAt: -999f);
            CombatGuardScene.AIContinuousHazard.PointHazardFn = pt => math.lengthsq(pt) <= 2.25f;
            bool rep1 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 40f);
            CombatGuardScene.AIBody.Current = null;
            CombatGuardScene.AIBrain.ActiveRun.NonCombatContHazardRetryAt = -99f;
            bool rep2 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 41f);
            CombatGuardScene.AIBody.Current = activeWalk;
            CombatGuardScene.AIBrain.ActiveRun.NonCombatContHazardRetryAt = -99f;
            bool rep3BackedOff = rep1 && rep2 && !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 42f)
                && CombatGuardScene.AIBody.Current == activeWalk
                && Math.Abs(CombatGuardScene.AIBrain.ActiveRun.NonCombatContHazardRetryAt - 48f) < 1e-3f;

            // HazardSkillScene: TryPickContHazardDest + ForContinuousHazard avoids second trap with alts=1, sets 0.6s retry on clear; boxed TryPick returns false
            var hw = new HazardSkillScene.World();
            var hp = new HazardSkillScene.Entity { Index = 1 };
            HazardSkillScene.Scene.Reset();
            HazardSkillScene.AICombatSense.Next.Me = float3.zero;
            HazardSkillScene.AIContinuousHazard.PointHazardFn = pt => math.distance(pt, float2.zero) < 1.1f || math.distance(pt, new float2(1f, 0f)) < 0.6f;
            HazardSkillScene.AIContinuousHazard.TileHazardFn = (x, y) => (x == 0 && y == 0) || (x == 1 && y == 0);
            var hTr = new HazardSkillScene.AITileReader(hw);
            bool pickedSafe = HazardSkillScene.HazardStepSkill.TryPickContHazardDest(hw, hp, HazardSkillScene.AICombatSense.Next, hTr, 20f, out int2 contDest);
            var skCont = HazardSkillScene.HazardStepSkill.ForContinuousHazard(contDest);
            bool contStarted = pickedSafe && skCont.Start(hw, hp, 20f);
            var biCont = skCont.Tick(hw, hp, 20.05f);
            int nextTx = (int)math.round(biCont.move.x), nextTy = (int)math.round(biCont.move.y);
            bool avoidsSecondTrap = contStarted && skCont.Status == HazardSkillScene.SkillStatus.Running
                && HazardSkillScene.CombatScriptSkill.LastAlts == 1
                && math.lengthsq(biCont.move) > 0.5f && !(nextTx == 1 && nextTy == 0);
            // Move outside hazard and hold clear for ContHazardClearHoldSeconds -> Done + 0.6s retry
            HazardSkillScene.AICombatSense.Next.Me = new float3(0f, 0f, 4f);
            skCont.Tick(hw, hp, 20.1f);
            bool holdsClearBeforeDelay = skCont.Status == HazardSkillScene.SkillStatus.Running;
            skCont.Tick(hw, hp, 20.3f);
            bool contClearedRetry = holdsClearBeforeDelay && skCont.Status == HazardSkillScene.SkillStatus.Done
                && Math.Abs(HazardSkillScene.AIBrain.LastContHazardRetryAt - (20.3f + AIHazardStep.ContHazardRetrySeconds)) < 1e-3f;

            // Boxed (all tiles hazardous) -> TryPickContHazardDest returns false without starting skill
            HazardSkillScene.Scene.Reset();
            HazardSkillScene.AICombatSense.Next.Me = float3.zero;
            HazardSkillScene.AIContinuousHazard.TileHazardFn = (x, y) => true;
            bool boxedPickFalse = !HazardSkillScene.HazardStepSkill.TryPickContHazardDest(hw, hp, HazardSkillScene.AICombatSense.Next, hTr, 30f, out _);

            Program.Check(contStartsNoHurt && contYieldsToProj && rcYieldsToCont && floorYieldsToCont
                && boxedNoInterrupt && rep3BackedOff && avoidsSecondTrap && contClearedRetry && boxedPickFalse,
                $"HSN proactive continuous hazard: startNoHurt={contStartsNoHurt}, yieldProj={contYieldsToProj}, yieldRc={rcYieldsToCont}, yieldFloor={floorYieldsToCont}, boxedNoInt={boxedNoInterrupt}, repBackoff={rep3BackedOff}, avoidTrap2={avoidsSecondTrap}, clearRetry={contClearedRetry}, boxedPick={boxedPickFalse}");
        }

        // ---- 10. Bundle 1 Item B: standing damage-floor proactive step-off, cooldown repeat escape without corridor backoff, walking non-interference, and auto bag tidy guard
        {
            var gw = new CombatGuardScene.World();
            var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
            var acid = new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.groundSlime, tileset = 6 } };
            Func<int, int, CombatGuardScene.TileCD[]> onAcid = (x, y) => x == 0 && y == 0 ? acid : null;

            bool StandingStarts(CombatGuardScene.SkillStub cur)
            {
                SetupNonCombatScene(gw, GoalKind.None, hurtAt: -999f, tiles: onAcid);
                CombatGuardScene.AIBody.Current = cur;
                return CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                    && CombatGuardScene.AIBody.Current is CombatGuardScene.HazardStepSkill hs && hs.IsContHazardMode;
            }
            bool standingAll = StandingStarts(null)
                && StandingStarts(new CombatGuardScene.WaitSkill())
                && StandingStarts(new CombatGuardScene.HostWatchSkill())
                && StandingStarts(new CombatGuardScene.EatSkill())
                && StandingStarts(new CombatGuardScene.TravelSkill { Moving = false });

            // Moving TravelSkill and FollowSkill must NOT trigger standing damage-floor step-off
            bool movingTravelBlocked = !StandingStarts(new CombatGuardScene.TravelSkill { Moving = true });
            bool followBlocked = !StandingStarts(new CombatGuardScene.FollowSkill());

            // 3+ consecutive escapes from underfoot damage floor during 30s cooldown are NOT throttled by corridor repeat backoff
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 20f, tiles: onAcid);
            CombatGuardScene.AIBrain.SetCombatNoThreatCooldown(50f);
            bool esc1 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 20f);
            CombatGuardScene.AIBody.Current = null;
            bool esc2 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 21f);
            CombatGuardScene.AIBody.Current = null;
            bool esc3 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 22f);
            CombatGuardScene.AIBody.Current = null;
            bool esc4 = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 23f);
            bool cooldownRepeatsUnthrottled = esc1 && esc2 && esc3 && esc4;

            // Boxed during 30s cooldown stays blocked with boxed retry backoff
            SetupNonCombatScene(gw, GoalKind.None, hurtAt: 20f, tiles: onAcid);
            CombatGuardScene.AIBrain.SetCombatNoThreatCooldown(50f);
            CombatGuardScene.HazardStepSkill.PickContHazardDestFn = () => null;
            bool boxedCooldownBlocked = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 20f)
                && CombatGuardScene.AIBody.StartSkillCalls == 0
                && Math.Abs(CombatGuardScene.AIBrain.ActiveRun.NonCombatContHazardRetryAt - (20f + AIHazardStep.ContHazardBoxedRetrySeconds)) < 1e-3f;

            // Auto bag tidy blocks on static damage floor
            string loopSrc = Src("AIBrain.Loop.cs");
            bool tidyGuarded = loopSrc.Contains("AIContinuousHazard.IsTileDamageFloor(tidyTr, meTile.x, meTile.y)");

            Program.Check(standingAll && movingTravelBlocked && followBlocked && cooldownRepeatsUnthrottled && boxedCooldownBlocked && tidyGuarded,
                $"HSN B1-B standing floor hazard: standingAll={standingAll}, movingTravelBlocked={movingTravelBlocked}, followBlocked={followBlocked}, cooldownRepeats={cooldownRepeatsUnthrottled}, boxedBlocked={boxedCooldownBlocked}, tidyGuarded={tidyGuarded}");
        }

        // ---- 11. breach_floor safety gate before early returns & SetCombatNoThreatSuppress on deferred floor hurt
        {
            var gw = new CombatGuardScene.World();
            var gp = new CombatGuardScene.Entity { Index = 1, Version = 1 };
            var acid = new[] { new CombatGuardScene.TileCD { tileType = CombatGuardScene.TileType.groundSlime, tileset = 6 } };
            Func<int, int, CombatGuardScene.TileCD[]> onAcid = (x, y) => x == 0 && y == 0 ? acid : null;

            // Safe breach_floor defers standing & hurt damage-floor step-off and refreshes SetCombatNoThreatSuppress
            SetupNonCombatScene(gw, GoalKind.Explore, stepInCharge: true, hurtAt: 10f, hp: 200, maxHp: 300, tiles: onAcid);
            CombatGuardScene.AIMoveTacticClient.SetActiveBlockForTest(MoveTacticBlock.BreachFloor);
            bool deferredHurt = !CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIBody.StartSkillCalls == 0
                && CombatGuardScene.AIMoveTacticClient.ActiveBlock == MoveTacticBlock.BreachFloor
                && CombatGuardScene.AIBrain.ActiveRun.NoThreatSuppressUntil >= 10f + AIBaseGuard.HurtSeconds - 0.01f;

            // Low HP cancels breach_floor immediately before any early return
            SetupNonCombatScene(gw, GoalKind.Explore, stepInCharge: true, hurtAt: 10f, hp: 60, maxHp: 300, tiles: onAcid);
            CombatGuardScene.AIMoveTacticClient.SetActiveBlockForTest(MoveTacticBlock.BreachFloor);
            bool lowHpCancelled = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 10f)
                && CombatGuardScene.AIMoveTacticClient.ActiveBlock == MoveTacticBlock.None;

            // Continuous point hazard cancels breach_floor even while NonCombatContHazardRetryAt cooldown is active
            SetupNonCombatScene(gw, GoalKind.Explore, stepInCharge: true, hurtAt: -999f, hp: 200, maxHp: 300, tiles: onAcid);
            CombatGuardScene.AIMoveTacticClient.SetActiveBlockForTest(MoveTacticBlock.BreachFloor);
            CombatGuardScene.AIBrain.SetNonCombatContHazardRetry(50f);
            CombatGuardScene.AIContinuousHazard.PointHazardFn = pt => math.lengthsq(pt) <= 2.25f;
            CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 20f);
            bool contCancelledDuringCd = CombatGuardScene.AIMoveTacticClient.ActiveBlock == MoveTacticBlock.None;

            // Projectile / immediate dodge cancels breach_floor immediately
            SetupNonCombatScene(gw, GoalKind.Explore, stepInCharge: true, hurtAt: -999f, hp: 200, maxHp: 300, tiles: onAcid);
            CombatGuardScene.AIMoveTacticClient.SetActiveBlockForTest(MoveTacticBlock.BreachFloor);
            CombatGuardScene.AIBrain.ImmediateDodgeFn = () => new AIHazardStep.NonCombatDodgeOut { Kind = AIHazardStep.NonCombatDodgeKind.Projectile, MoveX = 0f, MoveY = 1f, ProjCount = 1 };
            bool projCancelled = CombatGuardScene.AIBrain.CallNonCombatHazardTick(gw, gp, 30f)
                && CombatGuardScene.AIMoveTacticClient.ActiveBlock == MoveTacticBlock.None;
            CombatGuardScene.AIBrain.ImmediateDodgeFn = null;

            Program.Check(deferredHurt && lowHpCancelled && contCancelledDuringCd && projCancelled,
                $"HSN breach_floor safety gate: deferredHurt={deferredHurt}, lowHpCancelled={lowHpCancelled}, contDuringCd={contCancelledDuringCd}, projCancelled={projCancelled}");
        }
    }
}
