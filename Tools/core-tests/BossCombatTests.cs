// Offline unit tests for Core/AICombatBoss.cs, boss combat handoff/hook/ObserveTail wiring,
// kill confirmation, stall exit, fled-spot clearing, recovery unification, and zero-allocation stepping.
using System;
using System.Collections.Generic;

public static class BossCombatTests
{
    static CombatGround OpenGround(float cx, float cy, Func<int, int, bool> slow = null)
    {
        var g = new CombatGround(7);
        g.Build(cx, cy, 0f, (x, y) => CombatGround.Open, slow);
        return g;
    }

    static CombatGround WalledBoxGround(float cx, float cy)
    {
        int mx = CombatGround.TileOf(cx), my = CombatGround.TileOf(cy);
        var g = new CombatGround(7);
        g.Build(cx, cy, 0f, (x, y) => (x == mx && y == my) ? CombatGround.Open : CombatGround.Tile);
        return g;
    }

    static float Dist(float ax, float ay, float bx, float by)
    {
        float dx = ax - bx, dy = ay - by;
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }

    static float Len(float x, float y) => (float)Math.Sqrt(x * x + y * y);

    public static void Run()
    {
        var P = CombatScriptParams.Default;

        // 1. Supported 8 early bosses with independent literal IDs, names, and capability flags
        const BossCapabilities slimeCaps = BossCapabilities.JumpLandingBox;
        const BossCapabilities hiveCaps = BossCapabilities.MortarBlocksMelee;
        const BossCapabilities malugazCaps = BossCapabilities.EvadesMeleeWindup | BossCapabilities.DetectPositionJumpTeleport;
        const BossCapabilities ghormCaps = BossCapabilities.MobileSingle | BossCapabilities.MultiSegment | BossCapabilities.PatrolToEnrage | BossCapabilities.OrbitalIntercept;
        var expectedBosses = new (int id, string name, BossCapabilities caps)[]
        {
            (3020, "SlimeBoss", slimeCaps),
            (3023, "PoisonSlimeBoss", slimeCaps),
            (3024, "SlipperySlimeBoss", slimeCaps),
            (3025, "KingSlime", slimeCaps),
            (3028, "LavaSlimeBoss", slimeCaps),
            (3005, "LarvaHiveBoss", hiveCaps),
            (3058, "ShamanBoss", malugazCaps),
            (3003, "BossLarva", ghormCaps),
        };
        bool all8Ok = true;
        foreach (var b in expectedBosses)
            if (!AICombatBoss.IsSupported(b.id)
                || !AICombatBoss.IsSupportedName(b.name)
                || !AICombatBoss.TryGetSpec(b.id, out var sp)
                || sp.ObjectId != b.id
                || sp.Name != b.name
                || sp.Caps != b.caps)
                all8Ok = false;
        Program.Check(all8Ok, "BOS1a. all 8 early bosses match independent literal IDs, names, and capability flags");

        Program.Check(!AICombatBoss.IsSupported(3110) && !AICombatBoss.IsSupported(3131) && !AICombatBoss.IsSupported(0)
            && !AICombatBoss.TryGetSpec(3110, out _) && !AICombatBoss.IsSupportedName("OctopusBoss")
            && !AICombatBoss.IsSupportedName("ScarabBoss") && !AICombatBoss.IsSupportedName(""),
            "BOS1b. unsupported mid/late bosses (OctopusBoss 3110, ScarabBoss 3131, empty) rejected");

        // 2. Arena radii and capability parameters by boss spec
        AICombatBoss.TryGetSpec(3020, out var slimeSpec);
        AICombatBoss.TryGetSpec(3005, out var hiveSpec);
        AICombatBoss.TryGetSpec(3058, out var malugazSpec);
        AICombatBoss.TryGetSpec(3003, out var ghormSpec);
        Program.Check(slimeSpec.HasJumpLandingBox && Math.Abs(slimeSpec.ResetRadius - 25f) < 0.01f && Math.Abs(slimeSpec.SafeRadius - 20f) < 0.01f
            && Math.Abs(slimeSpec.SenseRange - 22f) < 0.01f && Math.Abs(AICombatBoss.MinionPriorityDist - 5.0f) < 0.01f
            && slimeSpec.PatrolMinionPriorityDist == 0f && hiveSpec.PatrolMinionPriorityDist == 0f && malugazSpec.PatrolMinionPriorityDist == 0f
            && hiveSpec.MortarBlocksMelee && Math.Abs(hiveSpec.ResetRadius - 20f) < 0.01f && Math.Abs(hiveSpec.SafeRadius - 16f) < 0.01f
            && Math.Abs(hiveSpec.SenseRange - 22f) < 0.01f
            && malugazSpec.EvadesMeleeWindup && malugazSpec.DetectPositionJumpTeleport
            && Math.Abs(malugazSpec.ResetRadius - 9.2f) < 0.01f && Math.Abs(malugazSpec.SafeRadius - 7.5f) < 0.01f
            && Math.Abs(malugazSpec.MeleeEvadeDist - 5.2f) < 0.01f && Math.Abs(malugazSpec.TeleportEvadeDist - 3.0f) < 0.01f && Math.Abs(malugazSpec.TeleportJumpSq - 6.25f) < 0.01f
            && ghormSpec.IsMobileSingle && ghormSpec.HasMultiSegments && ghormSpec.HasPatrolToEnrage && ghormSpec.SupportsOrbitalIntercept
            && Math.Abs(ghormSpec.ResetRadius - 30f) < 0.01f && Math.Abs(ghormSpec.SafeRadius - 26f) < 0.01f
            && Math.Abs(ghormSpec.RangedMin - 6.5f) < 0.01f && Math.Abs(ghormSpec.RangedMax - 11.5f) < 0.01f
            && Math.Abs(ghormSpec.MeleeMin - 3.1f) < 0.01f && Math.Abs(ghormSpec.MeleeMax - 3.6f) < 0.01f
            && Math.Abs(ghormSpec.BodyRadius - 3.0f) < 0.01f
            && Math.Abs(ghormSpec.SenseRange - 26f) < 0.01f && Math.Abs(ghormSpec.SegmentHeadSlack - 18f) < 0.01f
            && Math.Abs(ghormSpec.MinRangedShootMax - 16f) < 0.01f && Math.Abs(ghormSpec.PatrolMinionPriorityDist - 2.5f) < 0.01f
            && Math.Abs(ghormSpec.AmbushWaitSeconds - 260f) < 0.01f && ghormSpec.PatrolPassLimit == 2
            && Math.Abs(ghormSpec.PassOutDist - 26f) < 0.01f && Math.Abs(ghormSpec.PassReengageDist - 22f) < 0.01f,
            "BOS2. boss specs match reset/safe radii and capability parameters (Slime 25/20, HiveMother 20/16, Malugaz 9.2/7.5, Ghorm 30/26)");

        // 3. Host engagement, recent host-hit continuity, and walk-by rejection
        Program.Check(AICombatBoss.HostEngaged(new BossHostSignal { HasHost = true, HostWasLastAttacker = true }),
            "BOS3a. HostEngaged true when host was last attacker");
        Program.Check(AICombatBoss.HostEngaged(new BossHostSignal { HasHost = true, BossInCombat = true, BossDamaged = true, BossTargetsHost = true, BossIsReseting = false }),
            "BOS3b. HostEngaged true when boss in combat, damaged, targeting host, not resetting");
        Program.Check(AICombatBoss.HostEngaged(new BossHostSignal { HasHost = true, BossInCombat = true, BossDamaged = true, HostInArena = true, HostHitRecently = true, BossIsReseting = false }),
            "BOS3c. HostEngaged stays true when host hit recently and stays in arena even after AI overwrote LastAttacker");
        Program.Check(!AICombatBoss.HostEngaged(new BossHostSignal { HasHost = true, BossInCombat = true, BossDamaged = false, BossTargetsHost = true, HostInArena = true, HostWasLastAttacker = false }),
            "BOS3d. passive walk-by on full-HP boss returns HostEngaged=false");
        Program.Check(!AICombatBoss.HostEngaged(new BossHostSignal { HasHost = true, BossInCombat = true, BossDamaged = true, BossTargetsHost = true, BossIsReseting = true }),
            "BOS3e. resetting slime boss returns HostEngaged=false");
        Program.Check(!AICombatBoss.HostEngaged(new BossHostSignal { HasHost = false, HostWasLastAttacker = true }),
            "BOS3f. no host present returns HostEngaged=false");
        Program.Check(!AICombatBoss.HostEngaged(new BossHostSignal { HasHost = true, BossInCombat = true, BossDamaged = true, HostInArena = true, HostWasLastAttacker = false, HostHitRecently = false, BossTargetsHost = false, BossIsReseting = false }),
            "BOS3g. host walking past another teammate's damaged boss (no host hit, not targeted) returns HostEngaged=false");
        Program.Check(
            AICombatBoss.HostEngaged(new BossHostSignal { HasHost = true, BossInCombat = true, BossDamaged = true, HostInRecognitionRange = true })
            && !AICombatBoss.HostEngaged(new BossHostSignal { HasHost = true, BossInCombat = true, BossDamaged = false, HostInRecognitionRange = true, HostEngagedLatched = false })
            && AICombatBoss.HostEngaged(new BossHostSignal { HasHost = true, BossInCombat = true, BossDamaged = false, HostInRecognitionRange = true, HostEngagedLatched = true })
            && !AICombatBoss.HostEngaged(new BossHostSignal { HasHost = true, BossInCombat = true, BossDamaged = false, HostInRecognitionRange = false, HostEngagedLatched = true }),
            "BOS3h. HostEngaged honors HostInRecognitionRange and HostEngagedLatched while still rejecting untouched full-HP walk-by and range exit");

        // 4. BossAllowed & AllBossesAllowed
        Program.Check(AICombatBoss.BossAllowed(3020, true, false)
            && AICombatBoss.BossAllowed(3058, false, true)
            && AICombatBoss.BossAllowed(3003, true, false)
            && AICombatBoss.BossAllowed(3003, false, true)
            && !AICombatBoss.BossAllowed(3020, false, false)
            && !AICombatBoss.BossAllowed(3003, false, false)
            && !AICombatBoss.BossAllowed(3131, true, true),
            "BOS4a. BossAllowed requires supported boss (including BossLarva 3003) AND (hostEngaged or isHuntTarget)");

        var allowedBossThreat = new CombatThreatInfo { Name = "SlimeBoss", ObjectId = 3020, Boss = true, BossAllowed = true };
        var disallowedBossThreat = new CombatThreatInfo { Name = "BossLarva", ObjectId = 3003, Boss = true, BossAllowed = false };
        var minionThreat = new CombatThreatInfo { Name = "Larva", ObjectId = 3001, Boss = false, Known = true, Melee = true, Facts = GameFactsHit.Found };
        Program.Check(AICombatBoss.AllBossesAllowed(new[] { allowedBossThreat })
            && AICombatBoss.AllBossesAllowed(new[] { allowedBossThreat, minionThreat })
            && !AICombatBoss.AllBossesAllowed(new[] { allowedBossThreat, disallowedBossThreat })
            && !AICombatBoss.AllBossesAllowed(new[] { minionThreat }),
            "BOS4b. AllBossesAllowed passes only when at least one boss exists and none is disallowed");

        // 5. Arena boundary clamping for all 3 boss families (non-zero move + inward/tangent clamp)
        {
            var m = new BossMemory();
            var g = OpenGround(19.6f, 0f);
            var f = new BossFrameIn
            {
                Now = 1f, Spec = slimeSpec, MeX = 19.6f, MeY = 0f, BossX = 10f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            float mlen = Len(o.MoveX, o.MoveY);
            float nextDist = Dist(f.MeX + o.MoveX * 2f, f.MeY + o.MoveY * 2f, 0f, 0f);
            Program.Check(mlen > 0.5f && nextDist <= 20.05f && o.MoveX <= 0.1f,
                $"BOS5a. Slime boundary clamp moves actively inside SafeRadius=20 (len={mlen:F2}, nextDist={nextDist:F2})");
        }
        {
            var m = new BossMemory();
            var g = OpenGround(15.6f, 0f);
            var f = new BossFrameIn
            {
                Now = 1f, Spec = hiveSpec, MeX = 15.6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 12f,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            float mlen = Len(o.MoveX, o.MoveY);
            float nextDist = Dist(f.MeX + o.MoveX * 2f, f.MeY + o.MoveY * 2f, 0f, 0f);
            Program.Check(mlen > 0.5f && nextDist <= 16.05f && o.MoveX <= 0.1f,
                $"BOS5b. HiveMother boundary clamp moves actively inside SafeRadius=16 (len={mlen:F2}, nextDist={nextDist:F2})");
        }
        {
            var m = new BossMemory();
            var g = OpenGround(7.2f, 0f);
            var f = new BossFrameIn
            {
                Now = 1f, Spec = malugazSpec, MeX = 7.2f, MeY = 0f, BossX = 2f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            float mlen = Len(o.MoveX, o.MoveY);
            float nextDist = Dist(f.MeX + o.MoveX * 2f, f.MeY + o.MoveY * 2f, 0f, 0f);
            Program.Check(mlen > 0.5f && nextDist <= 7.55f && o.MoveX <= 0.1f,
                $"BOS5c. Malugaz boundary clamp moves actively inside SafeRadius=7.5 (len={mlen:F2}, nextDist={nextDist:F2})");
        }

        // 6. Hazard evasion: slime landing box, mortar circle, fire trap, straight projectile, Malugaz slash, teleport, and boundary+slow+overlap
        {
            var m = new BossMemory();
            var haz = new[] { BossHazard.Box(8f, 0f, AICombatBoss.SlimeLandingHalfW, AICombatBoss.SlimeLandingHalfH) };
            var g = OpenGround(8f, 0f);
            var f = new BossFrameIn
            {
                Now = 2f, Spec = slimeSpec, MeX = 8f, MeY = 0f, BossX = 4f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, SlimePhase = BossSlimePhase.InAir,
                Hazards = haz, HazardCount = 1,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            bool leavesBox = !AICombatBoss.PointInHazard(f.MeX + o.MoveX * 3.5f, f.MeY + o.MoveY * 3.5f, haz[0]);
            Program.Check(o.Action == BossAction.EvadeHazard && Len(o.MoveX, o.MoveY) > 0.5f && leavesBox && !o.WantAttack,
                $"BOS6a. Slime landing box triggers EvadeHazard and actively exits box (move=({o.MoveX:F2},{o.MoveY:F2}))");
        }
        {
            var m = new BossMemory();
            var haz = new[] { BossHazard.Circle(6f, 0f, AICombatBoss.MortarDangerRadius) };
            var g = OpenGround(6f, 0f);
            var f = new BossFrameIn
            {
                Now = 2f, Spec = hiveSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, Hazards = haz, HazardCount = 1,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            bool leavesCircle = !AICombatBoss.PointInHazard(f.MeX + o.MoveX * 2.5f, f.MeY + o.MoveY * 2.5f, haz[0]);
            Program.Check(o.Action == BossAction.EvadeHazard && Len(o.MoveX, o.MoveY) > 0.5f && leavesCircle,
                "BOS6b. Mortar circle triggers EvadeHazard and actively exits danger radius");
        }
        {
            var m = new BossMemory();
            var haz = new[] { BossHazard.Circle(4f, 1f, AICombatBoss.MinContinuousHazardRadius) };
            var g = OpenGround(4f, 1f);
            var f = new BossFrameIn
            {
                Now = 2f, Spec = malugazSpec, MeX = 4f, MeY = 1f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, Hazards = haz, HazardCount = 1,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            bool leavesTrap = !AICombatBoss.PointInHazard(f.MeX + o.MoveX * 2.0f, f.MeY + o.MoveY * 2.0f, haz[0]);
            Program.Check(o.Action == BossAction.EvadeHazard && Len(o.MoveX, o.MoveY) > 0.5f && leavesTrap,
                "BOS6c. continuous hazard circle triggers EvadeHazard and actively exits danger radius");
        }
        {
            var m = new BossMemory();
            var haz = new[] { BossHazard.Line(0f, 0f, 1f, 0f, 1.1f, 12f) };
            var g = OpenGround(5f, 0f);
            var f = new BossFrameIn
            {
                Now = 2f, Spec = malugazSpec, MeX = 5f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, Hazards = haz, HazardCount = 1,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            bool offLine = !AICombatBoss.PointInHazard(f.MeX + o.MoveX * 2.0f, f.MeY + o.MoveY * 2.0f, haz[0]);
            Program.Check(o.Action == BossAction.EvadeHazard && Len(o.MoveX, o.MoveY) > 0.5f && offLine && Math.Abs(o.MoveY) > 0.5f,
                $"BOS6d. straight projectile triggers perpendicular EvadeHazard (move=({o.MoveX:F2},{o.MoveY:F2}))");
        }
        {
            var m = new BossMemory();
            var g = OpenGround(4f, 0f);
            var f = new BossFrameIn
            {
                Now = 2f, Spec = malugazSpec, MeX = 4f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossMeleeWinding = true, BossFaceX = 1f, BossFaceY = 0f,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            float forwardAlign = Math.Abs(o.MoveX * 1f + o.MoveY * 0f);
            Program.Check(o.Action == BossAction.EvadeHazard && o.Why == "보스 근접 측면 회피"
                && Len(o.MoveX, o.MoveY) > 0.5f && Math.Abs(o.MoveY) > 0.5f && forwardAlign < 0.5f,
                $"BOS6e. melee windup evades laterally with neutral reason (move=({o.MoveX:F2},{o.MoveY:F2}), align={forwardAlign:F2}, why='{o.Why}')");
        }
        {
            var m = new BossMemory();
            var g = OpenGround(2f, 0f);
            var f = new BossFrameIn
            {
                Now = 2f, Spec = malugazSpec, MeX = 2f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossJustTeleported = true,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            float nextBossDist = Dist(f.MeX + o.MoveX * 2f, f.MeY + o.MoveY * 2f, 0f, 0f);
            Program.Check(o.Action == BossAction.EvadeHazard && Len(o.MoveX, o.MoveY) > 0.5f && nextBossDist > 2.5f,
                $"BOS6f. Malugaz post-teleport within 3 tiles evades away (nextDist={nextBossDist:F2})");
        }
        {
            // Boundary + slow floor inward + overlapping hazards: must NOT cross Malugaz ResetRadius=9.2
            var m = new BossMemory();
            var g = OpenGround(8.2f, 0f, (tx, ty) => tx <= 8);
            var haz = new[]
            {
                BossHazard.Circle(8.2f, 0f, 2.2f),
                BossHazard.Circle(8.2f, 1.5f, 2.0f),
            };
            var f = new BossFrameIn
            {
                Now = 2f, Spec = malugazSpec, MeX = 8.2f, MeY = 0f, BossX = 3f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, Hazards = haz, HazardCount = 2,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            float nextArenaDist = Dist(f.MeX + o.MoveX * 2.5f, f.MeY + o.MoveY * 2.5f, 0f, 0f);
            Program.Check(o.Action == BossAction.EvadeHazard && Len(o.MoveX, o.MoveY) > 0.5f && nextArenaDist <= 9.1f,
                $"BOS6g. EvadeHazard at boundary + slow floor + overlapping hazards stays inside ResetRadius=9.2 (nextArenaDist={nextArenaDist:F2})");
        }

        // 7. Unified recovery (EatRule) and phase transition invulnerability (no potion-only deadlock)
        {
            var m = new BossMemory();
            var g = OpenGround(6f, 0f);
            var f = new BossFrameIn
            {
                Now = 3f, Spec = slimeSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.50f, WantEatNow = true, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            Program.Check(o.Action == BossAction.EvadeAndHeal && Len(o.MoveX, o.MoveY) > 0.5f && !o.WantAttack,
                "BOS7a. WantEatNow=true switches to EvadeAndHeal without attacking");

            f.HpFrac = 0.90f; f.WantEatNow = false; f.PhaseInvulnerable = true; f.Spec = malugazSpec; f.MeX = 5f;
            var o2 = AICombatBoss.Step(f, OpenGround(5f, 0f), m, P);
            Program.Check(o2.Action == BossAction.EvadeAndHeal && Len(o2.MoveX, o2.MoveY) > 0.5f && !o2.WantAttack,
                "BOS7b. Malugaz PhaseTransition invulnerability stops attacking and orbits safely");

            // Potion-only carried: 40% potion (line=40% HP). At 50% HP EatRule saves potion -> keeps attacking (no orbit deadlock).
            // At 35% HP EatRule drinks potion -> EvadeAndHeal. At 25% HP potion is usable -> HasEmergencyRecovery=true.
            var potionOnly = new[] { new CombatFood { Slot = 5, Id = "GreaterHealingPotion", Heal = 40, Medicine = true } };
            int pickAt50 = AICombatDecide.PickFoodOrPotion(potionOnly, 50, 100, 50, P, out _);
            int pickAt35 = AICombatDecide.PickFoodOrPotion(potionOnly, 35, 100, 65, P, out _);
            bool emergOk = AICombatBoss.HasReadyInstantPotionAtHp(potionOnly, 35, 100, P, 0f);

            var f50 = new BossFrameIn
            {
                Now = 3.5f, Spec = slimeSpec, MeX = 8f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.50f, WantEatNow = pickAt50 >= 0, HasEmergencyRecovery = emergOk, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
            };
            var o50 = AICombatBoss.Step(f50, OpenGround(8f, 0f), m, P);
            var f35 = f50; f35.HpFrac = 0.35f; f35.WantEatNow = pickAt35 >= 0;
            var o35 = AICombatBoss.Step(f35, OpenGround(8f, 0f), m, P);
            Program.Check(pickAt50 < 0 && pickAt35 >= 0 && emergOk
                && o50.Action == BossAction.OrbitAttack && o50.WantAttack
                && o35.Action == BossAction.EvadeAndHeal && !o35.WantAttack,
                "BOS7c. potion-only at 50% HP keeps attacking (no EvadeAndHeal deadlock) and enters EvadeAndHeal once below potion line");
        }

        // 8. Priority target: Igneous healing orb
        {
            var m = new BossMemory();
            var g = OpenGround(8f, 0f);
            var f = new BossFrameIn
            {
                Now = 4f, Spec = slimeSpec, MeX = 8f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
                HasPriority = true,
                Priority = new BossPriorityTarget { X = 8f, Y = 5f, Dist = 5f, IsHealingOrb = true, LineOpen = true },
            };
            var o = AICombatBoss.Step(f, g, m, P);
            Program.Check(o.Action == BossAction.AttackPriority && o.TargetPriority && o.WantAttack && o.UseRanged && o.FaceY > 0.9f && Len(o.MoveX, o.MoveY) > 0.5f,
                "BOS8a. Igneous healing orb (9240) takes priority over boss and aims at orb");
        }

        // 9. Melee safe window vs jump wait
        {
            var m = new BossMemory();
            var g = OpenGround(3f, 0f);
            var f = new BossFrameIn
            {
                Now = 5f, Spec = slimeSpec, MeX = 3f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = false, HasMelee = true, SlimePhase = BossSlimePhase.IdleAfterLanding,
            };
            var oStrike = AICombatBoss.Step(f, g, m, P);
            f.SlimePhase = BossSlimePhase.InAir;
            var oWait = AICombatBoss.Step(f, g, m, P);
            Program.Check(oStrike.Action == BossAction.OrbitAttack && oStrike.WantAttack && !oStrike.UseRanged
                && oWait.Action == BossAction.OrbitAttack && !oWait.WantAttack && Len(oWait.MoveX, oWait.MoveY) > 0.5f,
                "BOS9. melee-only strikes SlimeBoss in IdleAfterLanding and orbits without striking during jump");
        }

        // 10. Give-up criteria
        {
            Program.Check(AICombatBoss.ShouldGiveUp(false, 0.35f, 0)
                && !AICombatBoss.ShouldGiveUp(true, 0.20f, 0)
                && AICombatBoss.ShouldGiveUp(true, 1.0f, 2)
                && !AICombatBoss.ShouldGiveUp(false, 0.40f, 1),
                "BOS10a. ShouldGiveUp triggers only on (!hasEmergencyRecovery && hpFrac <= 0.35) or consecutiveDowns >= 2");

            var m = new BossMemory();
            var f = new BossFrameIn
            {
                Now = 6f, Spec = slimeSpec, MeX = 8f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.20f, HasEmergencyRecovery = false, HasRanged = true,
            };
            var o1 = AICombatBoss.Step(f, OpenGround(8f, 0f), m, P);
            f.HpFrac = 0.9f; f.HasEmergencyRecovery = true; f.ConsecutiveDowns = 2;
            var o2 = AICombatBoss.Step(f, OpenGround(8f, 0f), m, P);
            Program.Check(o1.Action == BossAction.Retreat && Len(o1.MoveX, o1.MoveY) > 0.5f
                && o2.Action == BossAction.Retreat && Len(o2.MoveX, o2.MoveY) > 0.5f,
                "BOS10b. Step returns BossAction.Retreat with non-zero escape vector for both give-up conditions");
        }

        // 11. Slow tile avoidance in 2-pass orbit (non-zero move + direction away from slow half)
        {
            var m = new BossMemory();
            var g = OpenGround(9f, 0f, (tx, ty) => ty >= 0);
            var f = new BossFrameIn
            {
                Now = 7f, Spec = slimeSpec, MeX = 9f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true,
            };
            var o = AICombatBoss.Step(f, g, m, P);
            Program.Check(Len(o.MoveX, o.MoveY) > 0.5f && o.MoveY < -0.1f && !g.IsSlowAt(f.MeX + o.MoveX * 2f, f.MeY + o.MoveY * 2f),
                $"BOS11. 2-pass orbit actively chooses non-slow side (move=({o.MoveX:F2},{o.MoveY:F2}))");
        }

        // 12. Solo boss flee, real ObserveTail allowed/disallowed path, and Hook 5s grace window
        {
            Program.Check(!AICombatHandoff.ScriptTakes(CombatFightCategory.Boss)
                && !AICombatHandoff.ScriptTakes(CombatFightCategory.SlimeBoss)
                && !AICombatHandoff.HasBody(CombatFightCategory.Boss)
                && !AICombatHandoff.HasBody(CombatFightCategory.SlimeBoss)
                && AICombatHandoff.CannotFleeAnswer(CombatFightCategory.Boss, true, true) == CombatHandAnswer.FleeRetry,
                "BOS12a. Handoff defaults unchanged for solo bosses with no dead bossAllowed overloads");

            var soloBoss = new CombatThreatInfo { Name = "SlimeBoss", ObjectId = 3020, Boss = true, BossAllowed = false, Known = true, Facts = GameFactsHit.Found };
            var okBoss = new CombatThreatInfo { Name = "SlimeBoss", ObjectId = 3020, Boss = true, BossAllowed = true, Known = true, Facts = GameFactsHit.Found };
            Program.Check(AICombatScript.Safety(new[] { soloBoss }, 0, true, P, out _) == CombatSafety.Unsupported
                && AICombatScript.Safety(new[] { okBoss }, 0, true, P, out _) == CombatSafety.Ok
                && AICombatScript.Safety(new[] { okBoss, minionThreat }, 0, true, P, out _) == CombatSafety.Ok,
                "BOS12b. Safety rejects solo boss and accepts allowed boss (even with minions)");

            var soloEngage = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, Boss = true, BossAllowed = false, HitsICanTake = 10, HitsToKill = 10 }, P);
            var allowEngage = AICombatDecide.EngageRule(new CombatEngageFacts { HasWeapon = true, Boss = true, BossAllowed = true, HitsICanTake = 1, HitsToKill = 50 }, P);
            Program.Check(soloEngage.Decided && !soloEngage.Fight && soloEngage.Rule == "boss"
                && allowEngage.Decided && allowEngage.Fight && allowEngage.Rule == "boss-allowed",
                "BOS12c. EngageRule leaves solo boss and fights allowed boss without one-hit-down leave");

            // Real ObserveTail path for allowed vs disallowed boss
            {
                var w = new CombatCloseoutScene.World();
                var p = new CombatCloseoutScene.Entity { Index = 1, Version = 1 };
                var bossE = new CombatCloseoutScene.Entity { Index = 20, Version = 1 };
                var noGuard = new List<(CombatCloseoutScene.Entity e, CombatCloseoutScene.ObjectID id, Unity.Mathematics.float3 pos, float dist)>();

                var runAllow = new CombatCloseoutScene.CombatScriptRun();
                runAllow.St.BeginFight(1, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runAllow);
                CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 1);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 1, meleeSlot: 0);
                runAllow.Threats.Add(bossE);
                runAllow.Mine.Add(okBoss);
                runAllow.MineEntity = bossE;
                runAllow.MineFoes.Add(bossE);
                var foeB = new CombatCloseoutScene.AICombatSense.Foe { E = bossE, Id = CombatCloseoutScene.ObjectID.SlimeBoss, Name = "SlimeBoss", Dist = 12f, TargetsMe = true, Hp = 1000, Kind = new CombatCloseoutScene.AICombatSense.KindInfo { Boss = true } };
                CombatCloseoutScene.AICombatSense.Cur.Foes.Add(foeB);
                CombatCloseoutScene.AICombatSense.Cur.By[bossE] = foeB;
                var obsAllow = CombatCloseoutScene.AIBrain.ObserveTail(w, p, 1f, runAllow, taking: true, noGuard);

                var runSolo = new CombatCloseoutScene.CombatScriptRun();
                runSolo.St.BeginFight(2, 0f);
                CombatCloseoutScene.AIBrain.ResetBrain(runSolo);
                CombatCloseoutScene.AICombatChoices.Reset(on: true, n: 2);
                CombatCloseoutScene.AICombatArms.Reset(rangedSlot: 1, meleeSlot: 0);
                runSolo.Threats.Add(bossE);
                runSolo.Mine.Add(soloBoss);
                runSolo.MineEntity = bossE;
                runSolo.MineFoes.Add(bossE);
                CombatCloseoutScene.AICombatSense.Cur.Foes.Add(foeB);
                CombatCloseoutScene.AICombatSense.Cur.By[bossE] = foeB;
                var obsSolo = CombatCloseoutScene.AIBrain.ObserveTail(w, p, 1f, runSolo, taking: true, noGuard);

                Program.Check(obsAllow.BossAllowed && !obsAllow.LeaveNow && obsAllow.Safety == CombatSafety.Ok
                    && runAllow.St.BossAllowed && runAllow.St.Ranged && runAllow.St.RangedSlot == 1
                    && !obsSolo.BossAllowed && obsSolo.LeaveNow && obsSolo.LeaveBoss && obsSolo.LeaveAnswer == CombatHandAnswer.Flee,
                    "BOS12d. real ObserveTail takes allowed boss with ranged slot and flees disallowed solo boss");
            }

            var stAllow = new CombatScriptState(1);
            var hoAllow = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stAllow, P,
                _ => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.SlimeBoss, BossAllowed = true },
                () => true, () => false);
            var stSolo = new CombatScriptState(2);
            var hoSolo = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stSolo, P,
                _ => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.SlimeBoss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false },
                () => true, () => false);
            Program.Check(hoAllow.Start && stAllow.BossAllowed && !stAllow.BossFlee && !stAllow.FleeOrder
                && hoSolo.Start && hoSolo.LeaveTake && stSolo.BossFlee && stSolo.FleeOrder && !stSolo.BossAllowed,
                "BOS12e. Hook enters boss combat when BossAllowed=true and preserves BossFlee when BossAllowed=false");

            // Transient false observation sample (true -> false -> true) within 5s grace must NOT drop to BossFlee or normal body
            var stGrace = new CombatScriptState(3);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stGrace, P,
                _ => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.SlimeBoss, BossAllowed = true },
                () => true, () => false);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = true, Event = true, LightThreat = true, Now = 3f },
                stGrace, P,
                _ => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.SlimeBoss, BossAllowed = false },
                () => true, () => false);
            bool keptAfterOkFalse = stGrace.BossAllowed && !stGrace.BossFlee;
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = true, Event = true, LightThreat = true, Now = 3.5f },
                stGrace, P,
                _ => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.SlimeBoss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false },
                () => true, () => false);
            bool keptAfterLeaveFalse = stGrace.BossAllowed && !stGrace.BossFlee && !stGrace.FleeOrder;
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = true, Event = true, LightThreat = true, Now = 4f },
                stGrace, P,
                _ => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.SlimeBoss, BossAllowed = true },
                () => true, () => false);
            bool refreshedAt4 = stGrace.BossAllowed && !stGrace.BossFlee;
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = true, Event = true, LightThreat = true, Now = 10f },
                stGrace, P,
                _ => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.SlimeBoss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false },
                () => true, () => false);
            bool expiredAt10 = !stGrace.BossAllowed && stGrace.BossFlee && stGrace.FleeOrder;
            Program.Check(keptAfterOkFalse && keptAfterLeaveFalse && refreshedAt4 && expiredAt10,
                "BOS12f. Hook 5s allow grace survives transient true->false->true samples and expires after grace window");
        }

        // 13. boss: place format, GoalKind.Hunt metadata, and designated hunt movement
        {
            bool parsed = AIPlaces.Parse("boss:SlimeBoss@120,-45", out var pr, out string perr);
            Program.Check(parsed && perr == null && pr != null && pr.Kind == "boss" && pr.Item == "SlimeBoss" && pr.X == 120 && pr.Y == -45
                && pr.HasTile && AIPlaces.Format(pr) == "boss:SlimeBoss@120,-45",
                "BOS13a. AIPlaces round-trips boss:<ObjectID>@x,y with HasTile=true");

            Program.Check(AIGoalKinds.TryWire("hunt", out var hk) && hk == GoalKind.Hunt
                && AIGoalKinds.IsHostWord(GoalKind.Hunt, "사냥")
                && AIGoalKinds.ExperienceKey(GoalKind.Hunt, "SlimeBoss", true) == "hunt:SlimeBoss"
                && MoveStepRules.It.Owns(GoalKind.Hunt),
                "BOS13b. GoalKind.Hunt wire/host-word/experience-key/move-rules registration matches");
        }

        // 14. Stall detection (16-direction wall block, outside-arena approach stall, 8s no-progress wall block)
        {
            var m = new BossMemory();
            var walled = WalledBoxGround(5f, 5f);
            var f = new BossFrameIn
            {
                Now = 10f, Spec = malugazSpec, MeX = 5f, MeY = 5f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = false,
            };
            var o = AICombatBoss.Step(f, walled, m, P);
            bool s0 = AICombatBoss.CheckStall(10f, 7f, malugazSpec.SafeRadius, o.AllWaysBlocked, false, false, true, false, m, out var kind0, out _);
            bool s3 = AICombatBoss.CheckStall(13.2f, 7f, malugazSpec.SafeRadius, o.AllWaysBlocked, false, false, true, false, m, out var kindBlocked, out string whyBlocked);
            Program.Check(o.AllWaysBlocked && !s0 && kind0 == BossStallKind.None && s3 && kindBlocked == BossStallKind.AllWaysBlocked && !string.IsNullOrEmpty(whyBlocked),
                $"BOS14a. 16-direction walled box sets AllWaysBlocked=true and opens CheckStall exit (kind={kindBlocked}, why='{whyBlocked}')");

            var mOut = new BossMemory();
            bool out0 = AICombatBoss.CheckStall(20f, 18f, malugazSpec.SafeRadius, false, false, false, true, false, mOut, out _, out _);
            bool out4 = AICombatBoss.CheckStall(24.5f, 18f, malugazSpec.SafeRadius, false, false, false, true, false, mOut, out var kindOut, out string whyOut);
            Program.Check(!out0 && out4 && kindOut == BossStallKind.OutsideApproach && !string.IsNullOrEmpty(whyOut),
                $"BOS14b. outside-arena approach stall triggers OutsideApproach exit after 4s without closing distance (kind={kindOut}, why='{whyOut}')");

            var mProg = new BossMemory();
            bool p0 = AICombatBoss.CheckStall(30f, 5f, malugazSpec.SafeRadius, false, false, false, true, false, mProg, out _, out _);
            bool pHeal = AICombatBoss.CheckStall(39f, 5f, malugazSpec.SafeRadius, false, false, true, true, false, mProg, out _, out _);
            bool pStart = AICombatBoss.CheckStall(40f, 5f, malugazSpec.SafeRadius, false, false, false, true, false, mProg, out _, out _);
            bool p8 = AICombatBoss.CheckStall(48.5f, 5f, malugazSpec.SafeRadius, false, false, false, true, false, mProg, out var kindProg, out string whyProg);
            Program.Check(!p0 && !pHeal && !pStart && p8 && kindProg == BossStallKind.InsideNoProgress && !string.IsNullOrEmpty(whyProg),
                $"BOS14c. wall-blocked no-progress triggers InsideNoProgress exit after 8s and pauses during heal/invulnerable (kind={kindProg}, why='{whyProg}')");
        }

        // 15. Confirmed boss kill gate (rejects despawn, chunk unload, down+respawn, unrelated boss)
        {
            Program.Check(
                AICombatBoss.IsConfirmedBossKill(true, true, false, true, 10f, 0.5f, false, true, entityDestroyed: false, wasLowHpOrRecentCombat: true)
                && AICombatBoss.IsConfirmedBossKill(true, true, false, true, 12f, 1.0f, false, true, entityDestroyed: true, wasLowHpOrRecentCombat: true)
                && !AICombatBoss.IsConfirmedBossKill(true, true, true, true, 10f, 0.5f, false, true, entityDestroyed: false, wasLowHpOrRecentCombat: true)
                && !AICombatBoss.IsConfirmedBossKill(true, true, false, true, 12f, 1.0f, false, true, entityDestroyed: true, wasLowHpOrRecentCombat: false)
                && !AICombatBoss.IsConfirmedBossKill(true, true, false, true, 30f, 1.0f, false, true, entityDestroyed: true, wasLowHpOrRecentCombat: true)
                && !AICombatBoss.IsConfirmedBossKill(true, true, false, true, 10f, 1.0f, true, true, entityDestroyed: true, wasLowHpOrRecentCombat: true)
                && !AICombatBoss.IsConfirmedBossKill(true, true, false, true, 10f, 1.0f, false, false, entityDestroyed: false, wasLowHpOrRecentCombat: true)
                && !AICombatBoss.IsConfirmedBossKill(true, true, false, false, 10f, 0.5f, false, true, entityDestroyed: false, wasLowHpOrRecentCombat: false),
                "BOS15. IsConfirmedBossKill accepts real kills and rejects DontDropLoot despawn, 30-tile unload, down+respawn, and unrelated boss");
        }

        // 16. ClearBossFledNear clears nearby boss fled spot while preserving normal-mob and distant boss spots
        {
            var wm = new AIWayMemory();
            var fp = FightSpotParams.Default;
            wm.NoteFlight(10f, 10f, CombatFleeCause.Boss, 100f, fp);
            wm.NoteFlight(25f, 10f, CombatFleeCause.Health, 101f, fp);
            wm.NoteFlight(120f, 120f, CombatFleeCause.Boss, 102f, fp);
            int cleared = wm.ClearBossFledNear(12f, 10f, 35f, 110f);
            bool hasNormal = false, hasFarBoss = false, hasNearBoss = false;
            foreach (var sp in wm.FledSpots)
            {
                if (sp.Ev.Fled.Kind == CombatFleeCause.Health) hasNormal = true;
                else if (sp.Ev.Fled.Kind == CombatFleeCause.Boss && sp.Ev.Fled.X > 50f) hasFarBoss = true;
                else if (sp.Ev.Fled.Kind == CombatFleeCause.Boss && sp.Ev.Fled.X <= 50f) hasNearBoss = true;
            }
            Program.Check(cleared == 1 && !hasNearBoss && hasNormal && hasFarBoss,
                $"BOS16. ClearBossFledNear clears only nearby boss fled spot (cleared={cleared}, nearBoss={hasNearBoss}, normal={hasNormal}, farBoss={hasFarBoss})");
        }

        // 17. Zero-allocation Step verification
        {
            var m = new BossMemory();
            var g = OpenGround(6f, 0f);
            var haz = new[]
            {
                BossHazard.Circle(6f, 0f, 2.2f),
                BossHazard.Box(2f, 2f, 3.4f, 2.4f),
                BossHazard.Line(0f, 0f, 1f, 0f, 1.1f, 12f),
            };
            var fOrbit = new BossFrameIn
            {
                Now = 1f, Spec = malugazSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.8f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
            };
            var fEvade = fOrbit; fEvade.Hazards = haz; fEvade.HazardCount = 3;
            var fHeal = fOrbit; fHeal.WantEatNow = true;
            var fPrio = fOrbit; fPrio.HasPriority = true; fPrio.Priority = new BossPriorityTarget { X = 6f, Y = 4f, Dist = 4f, IsHealingOrb = true, LineOpen = true };
            var fRetreat = fOrbit; fRetreat.HpFrac = 0.2f; fRetreat.HasEmergencyRecovery = false;
            var ghormHaz = new[]
            {
                BossHazard.Circle(0f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Circle(-3f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Circle(-6f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Circle(-9f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Circle(-12f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Circle(-15f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Line(0f, 0f, 1f, 0f, AICombatBoss.GhormLineHalfW, AICombatBoss.GhormCombatLineLen),
            };
            var fGhorm = new BossFrameIn
            {
                Now = 1f, Spec = ghormSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossEnraged = true,
                HasAimPoint = true, AimX = 0f, AimY = 0f, AimLineOpen = true,
                Hazards = ghormHaz, HazardCount = ghormHaz.Length, ShootMax = 10f,
            };
            var gPillar = new CombatGround(7);
            gPillar.Build(6f, 0f, 0f, (x, y) => (x == 5 && y >= -2 && y <= 2) ? CombatGround.Tile : CombatGround.Open,
                lineShut: (x, y) => x == 5 && y >= -2 && y <= 2);
            var fDetour = fOrbit; fDetour.BossLineOpen = false;
            var fHybridMelee = new BossFrameIn
            {
                Now = 10f, Spec = slimeSpec, MeX = 4f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                SlimePhase = BossSlimePhase.IdleAfterLanding, MeleeEffDps = 220f, RangedEffDps = 100f,
                FrameDamageFrac = 0.12f, FrameHitCount = 1,
            };
            var fHybridAir = fHybridMelee; fHybridAir.Now = 10.2f; fHybridAir.SlimePhase = BossSlimePhase.InAir;
            var fPrioExploder = fHybridMelee; fPrioExploder.Now = 10.4f; fPrioExploder.HasPriority = true;
            fPrioExploder.Priority = new BossPriorityTarget { X = 4f, Y = 5f, Dist = 5f, LineOpen = false, Kind = BossPriorityKind.Exploder, EntityIndex = 77 };
            var fPrioEgg = fHybridMelee; fPrioEgg.Now = 10.6f; fPrioEgg.HasPriority = true;
            fPrioEgg.Priority = new BossPriorityTarget { X = 4f, Y = 4f, Dist = 4f, LineOpen = true, Kind = BossPriorityKind.SummonEgg, Hp = 1000, MaxHp = 4019, RemainingHatchSec = 5f, DistToBoss = 4f, EntityIndex = 88 };

            // Warmup JIT and static initializers
            AICombatBoss.Step(fOrbit, g, m, P);
            AICombatBoss.Step(fEvade, g, m, P);
            AICombatBoss.Step(fHeal, g, m, P);
            AICombatBoss.Step(fPrio, g, m, P);
            AICombatBoss.Step(fRetreat, g, m, P);
            AICombatBoss.Step(fGhorm, g, m, P);
            AICombatBoss.Step(fDetour, gPillar, m, P);
            AICombatBoss.Step(fHybridMelee, g, m, P);
            AICombatBoss.Step(fHybridAir, g, m, P);
            AICombatBoss.Step(fPrioExploder, g, m, P);
            AICombatBoss.Step(fPrioEgg, g, m, P);
            m.Reset();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 20; k++)
            {
                AICombatBoss.Step(fOrbit, g, m, P);
                AICombatBoss.Step(fEvade, g, m, P);
                AICombatBoss.Step(fHeal, g, m, P);
                AICombatBoss.Step(fPrio, g, m, P);
                AICombatBoss.Step(fRetreat, g, m, P);
                AICombatBoss.Step(fGhorm, g, m, P);
                AICombatBoss.Step(fDetour, gPillar, m, P);
                AICombatBoss.Step(fHybridMelee, g, m, P);
                AICombatBoss.Step(fHybridAir, g, m, P);
                AICombatBoss.Step(fPrioExploder, g, m, P);
                AICombatBoss.Step(fPrioEgg, g, m, P);
            }
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            Program.Check(allocAfter - allocBefore == 0,
                $"BOS17. AICombatBoss.Step allocates 0 bytes across all action paths including hybrid, burst buckets, priority stall, Ghorm, and BFS detour (alloc={allocAfter - allocBefore}B)");
        }

        // 18. PatrolToEnrage HostEngaged: rejects passive PATROL pass-by, allows host hit or enraged COMBAT engagement
        {
            Program.Check(!AICombatBoss.HostEngaged(new BossHostSignal
            {
                HasHost = true, BossInCombat = true, BossDamaged = true, BossTargetsHost = true, HostInArena = true,
                HostWasLastAttacker = false, HostHitRecently = false, BossEnraged = false,
            }, ghormSpec.Caps),
                "BOS18a. PatrolToEnrage HostEngaged rejects passive PATROL pass-by without host hit");

            Program.Check(AICombatBoss.HostEngaged(new BossHostSignal
            {
                HasHost = true, HostWasLastAttacker = true, BossEnraged = false,
            }, ghormSpec.Caps)
            && AICombatBoss.HostEngaged(new BossHostSignal
            {
                HasHost = true, HostHitRecently = true, BossEnraged = false,
            }, ghormSpec.Caps),
                "BOS18b. PatrolToEnrage HostEngaged allows PATROL engagement after direct or recent host hit");

            Program.Check(AICombatBoss.HostEngaged(new BossHostSignal
            {
                HasHost = true, BossEnraged = true, BossTargetsHost = true,
            }, ghormSpec.Caps)
            && AICombatBoss.HostEngaged(new BossHostSignal
            {
                HasHost = true, BossEnraged = true, HostInArena = true,
            }, ghormSpec.Caps)
            && !AICombatBoss.HostEngaged(new BossHostSignal
            {
                HasHost = true, BossEnraged = true, BossTargetsHost = false, HostInArena = false,
                HostWasLastAttacker = false, HostHitRecently = false,
            }, ghormSpec.Caps)
            && !AICombatBoss.HostEngaged(new BossHostSignal
            {
                HasHost = false, HostWasLastAttacker = true, BossEnraged = true,
            }, ghormSpec.Caps)
            && !AICombatBoss.HostEngaged(new BossHostSignal
            {
                HasHost = true, HostWasLastAttacker = true, BossEnraged = true, BossIsReseting = true,
            }, ghormSpec.Caps),
                "BOS18c. PatrolToEnrage HostEngaged allows enraged COMBAT when targeting host or host in arena, rejects absent/resetting/distant host");
        }

        // 19. Ghorm 6-segment circle evasion, enraged charge-line lateral evasion, and phase2Position 26-tile boundary
        {
            var segHaz = new[]
            {
                BossHazard.Circle(0f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Circle(-3f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Circle(-6f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Circle(-9f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Circle(-12f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Circle(-15f, 0f, AICombatBoss.GhormSegmentHazardRadius),
            };
            var mSeg = new BossMemory();
            var fSeg = new BossFrameIn
            {
                Now = 10f, Spec = ghormSpec, MeX = -6f, MeY = 2.5f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossEnraged = true,
                HasAimPoint = true, AimX = -6f, AimY = 0f, AimLineOpen = true,
                Hazards = segHaz, HazardCount = segHaz.Length, ShootMax = 10f,
            };
            var oSeg = AICombatBoss.Step(fSeg, OpenGround(-6f, 2.5f), mSeg, P);
            int remHaz = AICombatBoss.CountHazardsAt(fSeg.MeX + oSeg.MoveX * 2.5f, fSeg.MeY + oSeg.MoveY * 2.5f, segHaz, segHaz.Length);
            Program.Check(oSeg.Action == BossAction.EvadeHazard && oSeg.MoveY > 0.5f && remHaz == 0,
                $"BOS19a. Ghorm 6-segment circle hazard triggers EvadeHazard and clears all segments (move=({oSeg.MoveX:F2},{oSeg.MoveY:F2}), remHaz={remHaz})");

            var lineHaz = new[] { BossHazard.Line(0f, 0f, 1f, 0f, AICombatBoss.GhormLineHalfW, AICombatBoss.GhormCombatLineLen) };
            var mLine = new BossMemory();
            var fLine = new BossFrameIn
            {
                Now = 11f, Spec = ghormSpec, MeX = 8f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossEnraged = true,
                BossFaceX = 1f, BossFaceY = 0f,
                HasAimPoint = true, AimX = 0f, AimY = 0f, AimLineOpen = true,
                Hazards = lineHaz, HazardCount = 1, ShootMax = 10f,
            };
            var oLine = AICombatBoss.Step(fLine, OpenGround(8f, 0f), mLine, P);
            float clearDist = AICombatBoss.GhormLineHalfW + 0.5f;
            bool clearsLine = !AICombatBoss.PointInHazard(fLine.MeX + oLine.MoveX * clearDist, fLine.MeY + oLine.MoveY * clearDist, lineHaz[0]);
            Program.Check(oLine.Action == BossAction.EvadeHazard && Math.Abs(oLine.MoveY) > 0.7f && Math.Abs(oLine.MoveX) < 0.5f && clearsLine,
                $"BOS19b. Ghorm enraged charge line triggers perpendicular lateral EvadeHazard (move=({oLine.MoveX:F2},{oLine.MoveY:F2}))");

            var patrolEarlyHaz = new[] { BossHazard.Line(0f, 0f, 1f, 0f, AICombatBoss.GhormLineHalfW, AICombatBoss.GhormPatrolLineLen) };
            var fPatrolEarly = new BossFrameIn
            {
                Now = 11.5f, Spec = ghormSpec, MeX = 15f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossEnraged = false, ArenaUnbound = true,
                BossFaceX = 1f, BossFaceY = 0f, HasAimPoint = true, AimX = 0f, AimY = 0f, AimLineOpen = true,
                Hazards = patrolEarlyHaz, HazardCount = 1, ShootMax = 10f,
            };
            var oPatrolEarly = AICombatBoss.Step(fPatrolEarly, OpenGround(15f, 0f), new BossMemory(), P);
            Program.Check(oPatrolEarly.Action == BossAction.EvadeHazard && Math.Abs(oPatrolEarly.MoveY) > 0.7f,
                $"BOS19d. Ghorm PATROL charge line triggers early lateral EvadeHazard at 15 tiles (move=({oPatrolEarly.MoveX:F2},{oPatrolEarly.MoveY:F2}))");

            var edgeHaz = new[]
            {
                BossHazard.Circle(23f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Line(20f, 0f, 1f, 0f, AICombatBoss.GhormLineHalfW, AICombatBoss.GhormCombatLineLen),
            };
            var mEdge = new BossMemory();
            var fEdge = new BossFrameIn
            {
                Now = 12f, Spec = ghormSpec, MeX = 25.5f, MeY = 0f, BossX = 20f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossEnraged = true,
                BossFaceX = 1f, BossFaceY = 0f,
                HasAimPoint = true, AimX = 23f, AimY = 0f, AimLineOpen = true,
                Hazards = edgeHaz, HazardCount = edgeHaz.Length, ShootMax = 10f,
            };
            var oEdge = AICombatBoss.Step(fEdge, OpenGround(25.5f, 0f), mEdge, P);
            float nextEdgeDist = Dist(fEdge.MeX + oEdge.MoveX * 2.5f, fEdge.MeY + oEdge.MoveY * 2.5f, 0f, 0f);
            Program.Check(oEdge.Action == BossAction.EvadeHazard && Len(oEdge.MoveX, oEdge.MoveY) > 0.5f && nextEdgeDist <= 26.5f,
                $"BOS19c. Ghorm COMBAT evasion near phase2Position edge stays inside SafeRadius=26 (move=({oEdge.MoveX:F2},{oEdge.MoveY:F2}), nextDist={nextEdgeDist:F2})");
        }

        // 20. Ghorm PATROL unclamped pursuit, HasAimPoint segment aiming, and melee-only strike window
        {
            var mPatrol = new BossMemory();
            var fPatrol = new BossFrameIn
            {
                Now = 15f, Spec = ghormSpec, MeX = 40f, MeY = 0f, BossX = 60f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossEnraged = false, ArenaUnbound = true,
                HasAimPoint = true, AimX = 56f, AimY = 0f, AimLineOpen = true, ShootMax = 10f,
            };
            var oChase = AICombatBoss.Step(fPatrol, OpenGround(40f, 0f), mPatrol, P);
            var fPatrolBound = fPatrol; fPatrolBound.ArenaUnbound = false;
            var oPatrolBound = AICombatBoss.Step(fPatrolBound, OpenGround(40f, 0f), new BossMemory(), P);
            Program.Check(!AICombatBoss.IsArenaBound(in fPatrol) && oChase.Action == BossAction.OrbitAttack && oChase.MoveX > 0.5f
                && AICombatBoss.IsArenaBound(in fPatrolBound) && oPatrolBound.Action == BossAction.OrbitAttack && oPatrolBound.MoveX < -0.5f,
                $"BOS20a. IsArenaBound and Step agree: ArenaUnbound=true pursues (+X) while ArenaUnbound=false clamps toward Arena=(0,0) (unbound=({oChase.MoveX:F2},{oChase.MoveY:F2}), bound=({oPatrolBound.MoveX:F2},{oPatrolBound.MoveY:F2}))");

            var fAim = new BossFrameIn
            {
                Now = 16f, Spec = ghormSpec, MeX = 45f, MeY = 0f, BossX = 55f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossEnraged = false, ArenaUnbound = true,
                BossLineOpen = false, HasAimPoint = true, AimX = 52f, AimY = 2f, AimLineOpen = true, ShootMax = 10f,
            };
            var oAim = AICombatBoss.Step(fAim, OpenGround(45f, 0f), new BossMemory(), P);
            Program.Check(oAim.Action == BossAction.OrbitAttack && oAim.WantAttack && oAim.UseRanged && oAim.FaceY > 0.2f,
                $"BOS20b. Ghorm aims at open segment (HasAimPoint) even when head BossLineOpen=false (face=({oAim.FaceX:F2},{oAim.FaceY:F2}))");

            var meleeHaz = new[]
            {
                BossHazard.Circle(0f, 0f, AICombatBoss.GhormMeleeSegmentHazardRadius),
                BossHazard.Circle(10f, 0f, AICombatBoss.GhormSegmentHazardRadius),
                BossHazard.Line(10f, 0f, 1f, 0f, AICombatBoss.GhormLineHalfW, AICombatBoss.GhormCombatLineLen),
            };
            var fMeleeIn = new BossFrameIn
            {
                Now = 17f, Spec = ghormSpec, MeX = 0f, MeY = 3.3f, BossX = 10f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = false, HasMelee = true, BossEnraged = true,
                HasAimPoint = true, AimX = 0f, AimY = 0f, AimLineOpen = true,
                Hazards = meleeHaz, HazardCount = meleeHaz.Length,
            };
            var oMeleeStrike = AICombatBoss.Step(fMeleeIn, OpenGround(0f, 3.3f), new BossMemory(), P);
            var fMeleeClose = fMeleeIn; fMeleeClose.MeY = 4.2f;
            var oMeleeClose = AICombatBoss.Step(fMeleeClose, OpenGround(0f, 4.2f), new BossMemory(), P);
            var fMeleeFar = fMeleeIn; fMeleeFar.MeY = 8.0f;
            var oMeleeFar = AICombatBoss.Step(fMeleeFar, OpenGround(0f, 8.0f), new BossMemory(), P);
            var fMeleeHeadLine = fMeleeIn; fMeleeHeadLine.MeX = 14f; fMeleeHeadLine.MeY = 1.0f;
            var oMeleeHeadLine = AICombatBoss.Step(fMeleeHeadLine, OpenGround(14f, 1.0f), new BossMemory(), P);
            Program.Check(oMeleeStrike.Action == BossAction.OrbitAttack && oMeleeStrike.WantAttack && !oMeleeStrike.UseRanged
                && oMeleeClose.Action == BossAction.OrbitAttack && !oMeleeClose.WantAttack && oMeleeClose.MoveY < -0.5f
                && oMeleeFar.Action == BossAction.OrbitAttack && !oMeleeFar.WantAttack && oMeleeFar.MoveY < -0.5f
                && oMeleeHeadLine.Action == BossAction.EvadeHazard && oMeleeHeadLine.MoveY > 0.5f,
                "BOS20c. Ghorm melee-only strikes safe side segment at d=3.3, closes in at d=4.2/8.0, and still evades head charge line");

            // PATROL parallel pacing: player on flank (y=+8) while Ghorm moves +X — must pace +X even when default orbit sign would go -X
            var mPace = new BossMemory { OrbitSign = 1 };
            var fPace = new BossFrameIn
            {
                Now = 18f, Spec = ghormSpec, MeX = 0f, MeY = 8f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossEnraged = false, ArenaUnbound = true,
                BossFaceX = 1f, BossFaceY = 0f, HasAimPoint = true, AimX = 0f, AimY = 0f, AimLineOpen = true, ShootMax = 12f,
            };
            var oPace = AICombatBoss.Step(fPace, OpenGround(0f, 8f), mPace, P);
            var fFarShot = fPace; fFarShot.BossEnraged = true; fFarShot.ArenaUnbound = false; fFarShot.MeX = 0f; fFarShot.MeY = 14f; fFarShot.ShootMax = ghormSpec.MinRangedShootMax;
            var oFarShot = AICombatBoss.Step(fFarShot, OpenGround(0f, 14f), new BossMemory(), P);
            Program.Check(oPace.Action == BossAction.OrbitAttack && oPace.WantAttack && oPace.MoveX > 0.5f
                && oFarShot.Action == BossAction.OrbitAttack && oFarShot.WantAttack && oFarShot.UseRanged,
                $"BOS20d. Ghorm PATROL paces parallel along BossFace (+X) and ranged fires up to MinRangedShootMax=16 (move=({oPace.MoveX:F2},{oPace.MoveY:F2}))");
        }

        // 21. PredictOrbitalIntercept circular orbit prediction & ShouldUpdateIntercept hysteresis
        {
            bool okShortDt = AICombatBoss.PredictOrbitalIntercept(0f, 0f, 200f, 0f, 200f, 5f, 0.2f, 4.5f, 8f, 90f, out float sx, out float sy);
            bool okStill = AICombatBoss.PredictOrbitalIntercept(0f, 0f, 200f, 0f, 200.2f, 0.3f, 2.0f, 4.5f, 8f, 90f, out float stx, out float sty);
            bool okSmallR = AICombatBoss.PredictOrbitalIntercept(0f, 0f, 10f, 0f, 10f, 5f, 2.0f, 4.5f, 8f, 90f, out float srx, out float sry);
            Program.Check(!okShortDt && Math.Abs(sx - 200f) < 0.01f && Math.Abs(sy - 5f) < 0.01f
                && !okStill && Math.Abs(stx - 200.2f) < 0.01f && Math.Abs(sty - 0.3f) < 0.01f
                && !okSmallR && Math.Abs(srx - 10f) < 0.01f && Math.Abs(sry - 5f) < 0.01f,
                "BOS21a. PredictOrbitalIntercept returns false with p1 fallback on short dt, stationary boss, or small radius");

            float p1x = (float)(200.0 * Math.Cos(0.06));
            float p1y = (float)(200.0 * Math.Sin(0.06));
            bool okCcw = AICombatBoss.PredictOrbitalIntercept(0f, 0f, 200f, 0f, p1x, p1y, 2.0f, 4.5f, 8f, 90f, out float ccwX, out float ccwY);
            float ccwR = Len(ccwX, ccwY);
            bool okCw = AICombatBoss.PredictOrbitalIntercept(0f, 0f, 200f, 0f, p1x, -p1y, 2.0f, 4.5f, 8f, 90f, out float cwX, out float cwY);
            float cwR = Len(cwX, cwY);
            Program.Check(okCcw && Math.Abs(ccwR - 200f) < 1f && ccwY > 100f
                && okCw && Math.Abs(cwR - 200f) < 1f && cwY < -100f,
                $"BOS21b. PredictOrbitalIntercept predicts CCW ({ccwX:F1},{ccwY:F1}) and CW ({cwX:F1},{cwY:F1}) ring intercepts on R=200");

            bool okWrap = AICombatBoss.PredictOrbitalIntercept(0f, 0f, -p1x, p1y, -p1x, -p1y, 4.0f, 4.5f, 8f, 90f, out float wrX, out float wrY);
            float wrR = Len(wrX, wrY);
            Program.Check(okWrap && Math.Abs(wrR - 200f) < 1f && wrY < -100f,
                $"BOS21c. PredictOrbitalIntercept handles +/-PI angle wraparound cleanly ({wrX:F1},{wrY:F1})");

            Program.Check(
                !AICombatBoss.ShouldUpdateIntercept(100f, 0f, 108f, 0f, 80f, 0f, 6f, 0f)
                && AICombatBoss.ShouldUpdateIntercept(100f, 0f, 116f, 0f, 80f, 0f, 6f, 0f)
                && AICombatBoss.ShouldUpdateIntercept(100f, 0f, 102f, 0f, 115f, 0f, 6f, 0f)
                && !AICombatBoss.ShouldUpdateIntercept(100f, 0f, 102f, 0f, 105f, 0f, 6f, 0f),
                "BOS21d. ShouldUpdateIntercept applies 15-tile hysteresis and passed-target override (proj < -12 && dist > 12)");
        }

        // 22. BossPatrolPassTracker multi-tick hysteresis, de-enrage re-counting, and hunt-target isolation
        {
            float reengage = ghormSpec.PassReengageDist;
            float passOut = ghormSpec.PassOutDist;
            int passLimit = ghormSpec.PatrolPassLimit;

            var tr = new BossPatrolPassTracker();
            tr.NoteEngage(enraged: false, dist: 21f, reengageDist: reengage);
            bool g23 = tr.TryNotePassOut(isSameHuntTarget: true, enraged: false, dist: 23f, passOutDist: passOut, passLimit: passLimit, out int f23);
            tr.NoteEngage(enraged: false, dist: 21f, reengageDist: reengage);
            bool g27a = tr.TryNotePassOut(isSameHuntTarget: true, enraged: false, dist: 27f, passOutDist: passOut, passLimit: passLimit, out int f27a);
            bool g27dup = tr.TryNotePassOut(isSameHuntTarget: true, enraged: false, dist: 28f, passOutDist: passOut, passLimit: passLimit, out int f27dup);
            tr.NoteEngage(enraged: false, dist: 24f, reengageDist: reengage); // Still outside 22-tile reengage hysteresis
            bool g27bounce = tr.TryNotePassOut(isSameHuntTarget: true, enraged: false, dist: 27f, passOutDist: passOut, passLimit: passLimit, out int f27bounce);
            Program.Check(!g23 && f23 == 0 && !g27a && f27a == 1 && !g27dup && f27dup == 1 && !g27bounce && f27bounce == 1,
                $"BOS22a. BossPatrolPassTracker counts 21->23->21->27 once and rejects duplicate/24->27 hysteresis bounce (f={f27bounce})");

            tr.NoteEngage(enraged: false, dist: 21f, reengageDist: reengage);
            bool g27b = tr.TryNotePassOut(isSameHuntTarget: true, enraged: false, dist: 27f, passOutDist: passOut, passLimit: passLimit, out int f27b);
            Program.Check(g27b && f27b == 2,
                $"BOS22b. BossPatrolPassTracker triggers GaveUp on second distinct pass after <=22 reapproach (f={f27b})");

            var trEnr = new BossPatrolPassTracker();
            trEnr.NoteEngage(enraged: false, dist: 18f, reengageDist: reengage);
            trEnr.TryNotePassOut(isSameHuntTarget: true, enraged: false, dist: 27f, passOutDist: passOut, passLimit: passLimit, out int fBeforeEnr);
            trEnr.NoteEngage(enraged: true, dist: 15f, reengageDist: reengage);
            bool duringEnr = trEnr.TryNotePassOut(isSameHuntTarget: true, enraged: true, dist: 28f, passOutDist: passOut, passLimit: passLimit, out int fDuringEnr);
            trEnr.NoteEngage(enraged: false, dist: 20f, reengageDist: reengage);
            bool afterDeEnr1 = trEnr.TryNotePassOut(isSameHuntTarget: true, enraged: false, dist: 27f, passOutDist: passOut, passLimit: passLimit, out int fDeEnr1);
            trEnr.NoteEngage(enraged: false, dist: 20f, reengageDist: reengage);
            bool afterDeEnr2 = trEnr.TryNotePassOut(isSameHuntTarget: true, enraged: false, dist: 27f, passOutDist: passOut, passLimit: passLimit, out int fDeEnr2);
            Program.Check(fBeforeEnr == 1 && !duringEnr && fDuringEnr == 0 && !afterDeEnr1 && fDeEnr1 == 1 && afterDeEnr2 && fDeEnr2 == 2,
                $"BOS22c. BossPatrolPassTracker resets on COMBAT enrage and re-counts 2 passes after de-enrage to PATROL (f={fDeEnr1}->{fDeEnr2})");

            var trOther = new BossPatrolPassTracker();
            trOther.NoteEngage(enraged: false, dist: 18f, reengageDist: reengage);
            bool wrongHunt = trOther.TryNotePassOut(isSameHuntTarget: false, enraged: false, dist: 29f, passOutDist: passOut, passLimit: passLimit, out int fWrong);
            trOther.Reset();
            bool afterReset = trOther.TryNotePassOut(isSameHuntTarget: true, enraged: false, dist: 29f, passOutDist: passOut, passLimit: passLimit, out int fReset);
            Program.Check(!wrongHunt && fWrong == 0 && !afterReset && fReset == 0,
                "BOS22d. BossPatrolPassTracker ignores non-matching hunt target and clears state on Reset");
        }

        // 23. PredictOrbitalIntercept approaching vs just-passed phases, stale dt/NaN guards, and half-orbit ShouldUpdateIntercept
        {
            // Approaching phase: player at (0, 200), boss moving CCW at theta ~ 0.5 rad
            float ap0x = (float)(200.0 * Math.Cos(0.44)), ap0y = (float)(200.0 * Math.Sin(0.44));
            float ap1x = (float)(200.0 * Math.Cos(0.50)), ap1y = (float)(200.0 * Math.Sin(0.50));
            bool okApproach = AICombatBoss.PredictOrbitalIntercept(0f, 200f, ap0x, ap0y, ap1x, ap1y, 2.0f, 4.5f, 8f, 90f, out float ax, out float ay);
            float approachTravel = Dist(0f, 200f, ax, ay);
            Program.Check(okApproach && Math.Abs(Len(ax, ay) - 200f) < 1f && approachTravel <= 45.1f && ay > 150f,
                $"BOS23a. PredictOrbitalIntercept returns true with bounded forward ring intercept when approaching (travel={approachTravel:F1})");

            // Just-passed phase: player at (200, 0), boss just passed 20 tiles CCW — must NOT cross core to 394-tile opposite side
            float jp0x = (float)(200.0 * Math.Cos(0.04)), jp0y = (float)(200.0 * Math.Sin(0.04));
            float jp1x = (float)(200.0 * Math.Cos(0.10)), jp1y = (float)(200.0 * Math.Sin(0.10));
            bool okPassedOnRing = AICombatBoss.PredictOrbitalIntercept(200f, 0f, jp0x, jp0y, jp1x, jp1y, 2.0f, 4.5f, 8f, 90f, out float px1, out float py1);
            bool okPassedOffRing = AICombatBoss.PredictOrbitalIntercept(140f, 0f, jp0x, jp0y, jp1x, jp1y, 2.0f, 4.5f, 8f, 90f, out float px2, out float py2);
            Program.Check(!okPassedOnRing && Dist(200f, 0f, px1, py1) < 1f
                && !okPassedOffRing && Dist(200f, 0f, px2, py2) < 1f,
                $"BOS23b. PredictOrbitalIntercept returns false with nearest orbit point when just passed (on=({px1:F1},{py1:F1}), off=({px2:F1},{py2:F1}))");

            bool okStale = AICombatBoss.PredictOrbitalIntercept(0f, 200f, ap0x, ap0y, ap1x, ap1y, 15.0f, 4.5f, 8f, 90f, out float slx, out float sly);
            bool okBadR0 = AICombatBoss.PredictOrbitalIntercept(0f, 200f, 5f, 0f, ap1x, ap1y, 2.0f, 4.5f, 8f, 90f, out float brx, out float bry);
            bool okNaN = AICombatBoss.PredictOrbitalIntercept(float.NaN, 0f, ap0x, ap0y, ap1x, ap1y, 2.0f, 4.5f, 8f, 90f, out float nx, out float ny);
            bool okAllNaN = AICombatBoss.PredictOrbitalIntercept(float.NaN, float.PositiveInfinity, float.NaN, 0f, float.NaN, 0f, 2.0f, 4.5f, 8f, 90f, out float anx, out float any);
            Program.Check(!okStale && Dist(ap1x, ap1y, slx, sly) < 0.01f
                && !okBadR0 && Dist(ap1x, ap1y, brx, bry) < 0.01f
                && !okNaN && !float.IsNaN(nx) && !float.IsNaN(ny)
                && !okAllNaN && !float.IsNaN(anx) && !float.IsNaN(any),
                "BOS23c. PredictOrbitalIntercept rejects dt > 10s stale sample, small r0, and non-finite inputs safely");

            // Half-orbit / 270deg ahead protection in ShouldUpdateIntercept (CCW and CW) + +/-PI wraparound
            bool ccw270 = AICombatBoss.ShouldUpdateIntercept(0f, -200f, 0f, -195f, 200f, 0f, 0f, 6f);
            bool ccw210 = AICombatBoss.ShouldUpdateIntercept(-173.2f, -100f, -170f, -100f, 200f, 0f, 0f, 6f);
            bool cw210 = AICombatBoss.ShouldUpdateIntercept(-173.2f, 100f, -170f, 100f, 200f, 0f, 0f, -6f);
            bool ccwLocalPassed = AICombatBoss.ShouldUpdateIntercept(199f, -20f, 199f, -15f, 200f, 0f, 0f, 6f);
            bool ccwLocalAhead = AICombatBoss.ShouldUpdateIntercept(199f, 20f, 199f, 25f, 200f, 0f, 0f, 6f);
            bool piWrapPassed = AICombatBoss.ShouldUpdateIntercept(-199f, 20f, -199f, 15f, -199f, -20f, 0.6f, -6f);
            bool nanGuard = AICombatBoss.ShouldUpdateIntercept(float.NaN, 0f, 100f, 0f, 200f, 0f, 0f, 6f);
            Program.Check(!ccw270 && !ccw210 && !cw210 && ccwLocalPassed && !ccwLocalAhead && piWrapPassed && !nanGuard,
                $"BOS23d. ShouldUpdateIntercept blocks >1.5rad half-orbit confusion (ccw270={ccw270}, ccw210={ccw210}, cw210={cw210}) while keeping local passed & +/-PI wrap");
        }

        // 24. PickEvadeDir all-around hazard fallback respects ResetRadius + non-finite hazard guard
        {
            var gCorner = new CombatGround(7);
            int mxC = CombatGround.TileOf(29.0f), myC = CombatGround.TileOf(0f);
            // Block north/south/west adjacent tiles so only outward east is open while surrounded by hazards
            gCorner.Build(29.0f, 0f, 0f, (x, y) => (x <= mxC && !(x == mxC && y == myC)) ? CombatGround.Tile : CombatGround.Open);
            var surroundHaz = new[]
            {
                BossHazard.Circle(29.0f, 0f, 4.0f),
                BossHazard.Circle(26.5f, 0f, 4.0f),
                BossHazard.Circle(29.0f, 3.0f, 4.0f),
                BossHazard.Circle(29.0f, -3.0f, 4.0f),
            };
            var fCorner = new BossFrameIn
            {
                Now = 20f, Spec = ghormSpec, MeX = 29.0f, MeY = 0f, BossX = 20f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossEnraged = true,
                Hazards = surroundHaz, HazardCount = surroundHaz.Length, ShootMax = 10f,
            };
            var oCorner = AICombatBoss.Step(fCorner, gCorner, new BossMemory(), P);
            float nextCornerDist = Dist(fCorner.MeX + oCorner.MoveX * 2.5f, fCorner.MeY + oCorner.MoveY * 2.5f, 0f, 0f);
            Program.Check(oCorner.Action == BossAction.EvadeHazard && Len(oCorner.MoveX, oCorner.MoveY) > 0.5f && nextCornerDist <= ghormSpec.ResetRadius - 0.45f,
                $"BOS24a. PickEvadeDir all-around hazard fallback never exits ResetRadius={ghormSpec.ResetRadius} (move=({oCorner.MoveX:F2},{oCorner.MoveY:F2}), nextDist={nextCornerDist:F2})");

            var nanHaz = new[]
            {
                BossHazard.Circle(float.NaN, 0f, 4.0f),
                BossHazard.Line(0f, 0f, float.PositiveInfinity, 0f, 3.8f, 16f),
            };
            var fNan = new BossFrameIn
            {
                Now = 21f, Spec = ghormSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossEnraged = true,
                HasAimPoint = true, AimX = float.NaN, AimY = 0f, AimLineOpen = true,
                Hazards = nanHaz, HazardCount = nanHaz.Length, ShootMax = 10f,
            };
            var oNan = AICombatBoss.Step(fNan, OpenGround(6f, 0f), new BossMemory(), P);
            Program.Check(!AICombatBoss.PointInHazard(6f, 0f, nanHaz[0]) && !AICombatBoss.PointInHazard(6f, 0f, nanHaz[1])
                && !float.IsNaN(oNan.MoveX) && !float.IsNaN(oNan.MoveY) && !float.IsNaN(oNan.FaceX) && !float.IsNaN(oNan.FaceY),
                "BOS24b. Non-finite hazard and aim coordinates do not poison PointInHazard or Step outputs");
        }

        // 25. AttemptMatches excludes origin (0,0) BossLarva record from ObjectID.None spatial queries near the Core
        {
            bool noneNearCoreMatchesGhorm = AICombatBoss.AttemptMatches(0, 10, 10, AICombatBoss.BossLarvaId, 0, 0, 25f, out _);
            bool noneAtOriginMatchesGhorm = AICombatBoss.AttemptMatches(0, 0, 0, AICombatBoss.BossLarvaId, 0, 0, 25f, out _);
            bool slimeMatchesGhorm = AICombatBoss.AttemptMatches(AICombatBoss.SlimeBossId, 5, 5, AICombatBoss.BossLarvaId, 0, 0, 25f, out _);
            bool ghormMatchesGhormFar = AICombatBoss.AttemptMatches(AICombatBoss.BossLarvaId, -200, 150, AICombatBoss.BossLarvaId, 0, 0, 25f, out float ghormDist);
            bool noneMatchesSlime = AICombatBoss.AttemptMatches(0, 15, 10, AICombatBoss.SlimeBossId, 10, 10, 25f, out float slimeDist);
            bool kingMatchesSlime = AICombatBoss.AttemptMatches(AICombatBoss.KingSlimeId, 15, 10, AICombatBoss.SlimeBossId, 10, 10, 25f, out _);
            bool slimeFar = AICombatBoss.AttemptMatches(AICombatBoss.SlimeBossId, 60, 10, AICombatBoss.SlimeBossId, 10, 10, 25f, out _);
            Program.Check(!noneNearCoreMatchesGhorm && !noneAtOriginMatchesGhorm && !slimeMatchesGhorm
                && ghormMatchesGhormFar && ghormDist == 0f
                && noneMatchesSlime && Math.Abs(slimeDist - 5f) < 0.01f
                && !kingMatchesSlime && !slimeFar,
                "BOS25. AttemptMatches isolates origin (0,0) BossLarva record from ObjectID.None core-area hunts while matching BossLarva by ID and static bosses spatially");
        }

        // 26. Single-source static metadata helpers and AIBossMemRules delegation
        {
            const string expectedNames = "SlimeBoss·PoisonSlimeBoss·SlipperySlimeBoss·KingSlime·LavaSlimeBoss·LarvaHiveBoss·ShamanBoss·BossLarva";
            Program.Check(AICombatBoss.SupportedCount == 8
                && AICombatBoss.SupportedNamesJoined("·") == expectedNames
                && AICombatBoss.SupportedNamesJoined() == expectedNames
                && AICombatBoss.SupportedNamesJoined(", ").Contains("SlimeBoss, PoisonSlimeBoss")
                && Math.Abs(AICombatBoss.MaxBossScanRange - 44f) < 0.01f
                && Math.Abs(AICombatBoss.MinContinuousHazardRadius - 1.3f) < 0.01f
                && Math.Abs(AICombatBoss.ContinuousHazardPad - 0.5f) < 0.01f,
                $"BOS26a. static metadata reports SupportedCount={AICombatBoss.SupportedCount}, MaxBossScanRange={AICombatBoss.MaxBossScanRange:F1}, and joined names");

            bool mobileMatch = AICombatBoss.IsMobileSingle(3003)
                && AIBossMemRules.IsMobileSingleBoss(3003)
                && !AICombatBoss.IsMobileSingle(0)
                && !AIBossMemRules.IsMobileSingleBoss(0)
                && !AICombatBoss.IsMobileSingle(9999)
                && !AIBossMemRules.IsMobileSingleBoss(9999);
            foreach (var b in expectedBosses)
            {
                bool expectMobile = b.id == 3003;
                if (AICombatBoss.IsMobileSingle(b.id) != expectMobile
                    || AIBossMemRules.IsMobileSingleBoss(b.id) != expectMobile)
                    mobileMatch = false;
            }
            bool capMatch = AICombatBoss.HasCap(3058, BossCapabilities.EvadesMeleeWindup)
                && AICombatBoss.HasCap(3058, BossCapabilities.EvadesMeleeWindup | BossCapabilities.DetectPositionJumpTeleport)
                && !AICombatBoss.HasCap(3058, BossCapabilities.JumpLandingBox)
                && !AICombatBoss.HasCap(3058, BossCapabilities.EvadesMeleeWindup | BossCapabilities.JumpLandingBox)
                && !AICombatBoss.HasCap(3058, BossCapabilities.None)
                && !AICombatBoss.HasCap(3020, BossCapabilities.JumpLandingBox | BossCapabilities.MobileSingle)
                && !AICombatBoss.HasCap(3003, BossCapabilities.MobileSingle | BossCapabilities.JumpLandingBox)
                && !AICombatBoss.HasCap(3003, BossCapabilities.None)
                && !AICombatBoss.HasCap(9999, BossCapabilities.MobileSingle);
            Program.Check(mobileMatch && capMatch,
                "BOS26b. IsMobileSingle, HasCap (including partial-bit and None negatives), and AIBossMemRules.IsMobileSingleBoss agree on single-source boss capabilities");
        }

        // 27. Compositional custom BossSpec driven purely by BossCapabilities flags
        {
            var hybridArenaSpec = new BossSpec
            {
                ObjectId = 9999,
                Name = "SyntheticHybridBoss",
                Caps = BossCapabilities.JumpLandingBox | BossCapabilities.EvadesMeleeWindup | BossCapabilities.MortarBlocksMelee,
                ResetRadius = 22f,
                SafeRadius = 18f,
                RangedMin = 6f,
                RangedMax = 10f,
                MeleeMin = 3f,
                MeleeMax = 5f,
                BodyRadius = 1.5f,
                SenseRange = 22f,
                MeleeEvadeDist = 6.5f,
            };

            var fBase = new BossFrameIn
            {
                Now = 30f, Spec = hybridArenaSpec, MeX = 3f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = false, HasMelee = true,
                SlimePhase = BossSlimePhase.IdleAfterLanding,
            };
            bool winIdle = AICombatBoss.IsMeleeWindow(fBase, 3f);
            var fInAir = fBase; fInAir.SlimePhase = BossSlimePhase.InAir;
            bool winAir = AICombatBoss.IsMeleeWindow(fInAir, 3f);
            var fMortar = fBase; fMortar.BossMortarActive = true;
            bool winMortar = AICombatBoss.IsMeleeWindow(fMortar, 3f);
            var fWind = fBase; fWind.BossMeleeWinding = true;
            bool winWind = AICombatBoss.IsMeleeWindow(fWind, 3f);

            var oStrike = AICombatBoss.Step(fBase, OpenGround(3f, 0f), new BossMemory(), P);
            var oHoldAir = AICombatBoss.Step(fInAir, OpenGround(3f, 0f), new BossMemory(), P);
            var oHoldMortar = AICombatBoss.Step(fMortar, OpenGround(3f, 0f), new BossMemory(), P);

            var fCustomEvade = new BossFrameIn
            {
                Now = 31f, Spec = hybridArenaSpec, MeX = 6.0f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true,
                BossMeleeWinding = true, BossFaceX = 1f, BossFaceY = 0f,
            };
            var oCustomEvade = AICombatBoss.Step(fCustomEvade, OpenGround(6.0f, 0f), new BossMemory(), P);
            Program.Check(winIdle && !winAir && !winMortar && !winWind
                && oStrike.Action == BossAction.OrbitAttack && oStrike.WantAttack && !oStrike.UseRanged
                && oHoldAir.Action == BossAction.OrbitAttack && !oHoldAir.WantAttack
                && oHoldMortar.Action == BossAction.OrbitAttack && !oHoldMortar.WantAttack
                && oCustomEvade.Action == BossAction.EvadeHazard && oCustomEvade.Why == "보스 근접 측면 회피" && Math.Abs(oCustomEvade.MoveY) > 0.5f,
                "BOS27a. Compositional custom spec (JumpLandingBox|EvadesMeleeWindup|MortarBlocksMelee, MeleeEvadeDist=6.5) drives IsMeleeWindow and Step via flags");

            var customPatrolSegSpec = new BossSpec
            {
                ObjectId = 9998,
                Name = "SyntheticPatrolWorm",
                Caps = BossCapabilities.MultiSegment | BossCapabilities.PatrolToEnrage,
                ResetRadius = 28f,
                SafeRadius = 24f,
                RangedMin = 6f,
                RangedMax = 11f,
                MeleeMin = 3.1f,
                MeleeMax = 3.6f,
                BodyRadius = 2.5f,
                SenseRange = 24f,
                SegmentHeadSlack = 12f,
            };
            bool hostPassive = AICombatBoss.HostEngaged(new BossHostSignal
            {
                HasHost = true, BossInCombat = true, BossDamaged = true, BossTargetsHost = true, HostInArena = true, BossEnraged = false,
            }, customPatrolSegSpec.Caps);
            bool hostHit = AICombatBoss.HostEngaged(new BossHostSignal
            {
                HasHost = true, HostHitRecently = true, BossEnraged = false,
            }, customPatrolSegSpec.Caps);
            bool hostEnr = AICombatBoss.HostEngaged(new BossHostSignal
            {
                HasHost = true, BossEnraged = true, BossTargetsHost = true,
            }, customPatrolSegSpec.Caps);

            var fUnbound = new BossFrameIn
            {
                Now = 32f, Spec = customPatrolSegSpec, MeX = 40f, MeY = 0f, BossX = 55f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossEnraged = true, ArenaUnbound = true,
                HasAimPoint = true, AimX = 52f, AimY = 0f, AimLineOpen = true, ShootMax = 10f,
            };
            var oUnbound = AICombatBoss.Step(fUnbound, OpenGround(40f, 0f), new BossMemory(), P);
            var fBound = fUnbound; fBound.ArenaUnbound = false;
            var oBound = AICombatBoss.Step(fBound, OpenGround(40f, 0f), new BossMemory(), P);
            var fNanArena = fBound; fNanArena.ArenaX = float.NaN;
            var oNanArena = AICombatBoss.Step(fNanArena, OpenGround(40f, 0f), new BossMemory(), P);
            var fSegMelee = new BossFrameIn
            {
                Now = 33f, Spec = customPatrolSegSpec, MeX = 0f, MeY = 3.4f, BossX = 8f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = false, HasMelee = true, BossEnraged = true,
                HasAimPoint = true, AimX = 0f, AimY = 0f, AimLineOpen = true,
            };
            var fSegClosed = fSegMelee; fSegClosed.AimLineOpen = false;
            Program.Check(!hostPassive && hostHit && hostEnr
                && !AICombatBoss.IsArenaBound(in fUnbound) && oUnbound.Action == BossAction.OrbitAttack && oUnbound.MoveX > 0.5f
                && AICombatBoss.IsArenaBound(in fBound) && oBound.Action == BossAction.OrbitAttack && oBound.MoveX < -0.5f
                && !AICombatBoss.IsArenaBound(in fNanArena) && oNanArena.Action == BossAction.OrbitAttack && oNanArena.MoveX > 0.5f
                && AICombatBoss.IsMeleeWindow(fSegMelee, 3.4f) && !AICombatBoss.IsMeleeWindow(fSegClosed, 3.4f),
                "BOS27b. Compositional custom spec (MultiSegment|PatrolToEnrage) and IsArenaBound/ArenaUnbound match in Step (Core rules)");
        }

        // 28. BossPatrolPassTracker parameterized thresholds and independent invalid-config guards
        {
            var tr = new BossPatrolPassTracker();
            tr.NoteEngage(enraged: false, dist: 14f, reengageDist: 15f);
            bool p1 = tr.TryNotePassOut(true, false, dist: 21f, passOutDist: 20f, passLimit: 3, out int c1);
            tr.NoteEngage(enraged: false, dist: 16f, reengageDist: 15f);
            bool pBounce = tr.TryNotePassOut(true, false, dist: 21f, passOutDist: 20f, passLimit: 3, out int cBounce);
            tr.NoteEngage(enraged: false, dist: 14f, reengageDist: 15f);
            bool p2 = tr.TryNotePassOut(true, false, dist: 21f, passOutDist: 20f, passLimit: 3, out int c2);

            // Invalid reengageDist <= 0 must not re-arm patrol tracking.
            tr.NoteEngage(enraged: false, dist: 14f, reengageDist: 0f);
            bool pBadReengage = tr.TryNotePassOut(true, false, dist: 21f, passOutDist: 20f, passLimit: 3, out int cBadReengage);

            // Valid re-arm followed by independent passOutDist <= 0 and passLimit <= 0 guards.
            tr.NoteEngage(enraged: false, dist: 14f, reengageDist: 15f);
            bool pBadOutZero = tr.TryNotePassOut(true, false, dist: 21f, passOutDist: 0f, passLimit: 3, out int cBadOutZero);
            bool pBadOutNeg = tr.TryNotePassOut(true, false, dist: 21f, passOutDist: -5f, passLimit: 3, out int cBadOutNeg);
            bool pBadLimitZero = tr.TryNotePassOut(true, false, dist: 21f, passOutDist: 20f, passLimit: 0, out int cBadLimitZero);
            bool pBadLimitNeg = tr.TryNotePassOut(true, false, dist: 21f, passOutDist: 20f, passLimit: -1, out int cBadLimitNeg);
            bool p3 = tr.TryNotePassOut(true, false, dist: 21f, passOutDist: 20f, passLimit: 3, out int c3);
            Program.Check(!p1 && c1 == 1 && !pBounce && cBounce == 1 && !p2 && c2 == 2
                && !pBadReengage && cBadReengage == 2
                && !pBadOutZero && cBadOutZero == 2 && !pBadOutNeg && cBadOutNeg == 2
                && !pBadLimitZero && cBadLimitZero == 2 && !pBadLimitNeg && cBadLimitNeg == 2
                && p3 && c3 == 3,
                $"BOS28. BossPatrolPassTracker respects custom thresholds and rejects reengageDist<=0, passOutDist<=0, passLimit<=0 independently (c={c1}->{c2}->{c3})");
        }

        // 29. SupportedSpecs completeness invariants and zero-parameter no-fallback verification
        {
            bool specsValid = AICombatBoss.SupportedCount == expectedBosses.Length
                && !AICombatBoss.TryGetSpecAt(-1, out _)
                && !AICombatBoss.TryGetSpecAt(AICombatBoss.SupportedCount, out _);
            for (int i = 0; i < AICombatBoss.SupportedCount; i++)
            {
                if (!AICombatBoss.TryGetSpecAt(i, out var sp)
                    || !AICombatBoss.TryGetSpec(sp.ObjectId, out var byId)
                    || byId.ObjectId != sp.ObjectId
                    || byId.Name != sp.Name
                    || sp.ObjectId <= 0
                    || string.IsNullOrEmpty(sp.Name)
                    || sp.SenseRange <= 0f
                    || sp.ResetRadius <= 0f
                    || sp.SafeRadius <= 0f
                    || sp.SafeRadius > sp.ResetRadius
                    || sp.BodyRadius <= 0f)
                {
                    specsValid = false;
                    break;
                }
                if (sp.HasPatrolToEnrage && (sp.PassOutDist <= 0f || sp.PassReengageDist <= 0f || sp.PatrolPassLimit <= 0 || !sp.IsMobileSingle))
                {
                    specsValid = false;
                    break;
                }
                if (sp.IsMobileSingle && sp.AmbushWaitSeconds <= 0f)
                {
                    specsValid = false;
                    break;
                }
                if (sp.EvadesMeleeWindup && sp.MeleeEvadeDist <= 0f)
                {
                    specsValid = false;
                    break;
                }
                if (sp.DetectPositionJumpTeleport && (sp.TeleportEvadeDist <= 0f || sp.TeleportJumpSq <= 0f))
                {
                    specsValid = false;
                    break;
                }
            }
            Program.Check(specsValid,
                $"BOS29a. All {AICombatBoss.SupportedCount} SupportedSpecs satisfy radius, capability, and patrol/evade/teleport completeness invariants");

            var zeroParamSpec = new BossSpec
            {
                ObjectId = 9997,
                Name = "SyntheticZeroParamBoss",
                Caps = BossCapabilities.EvadesMeleeWindup | BossCapabilities.DetectPositionJumpTeleport,
                ResetRadius = 15f,
                SafeRadius = 12f,
                RangedMin = 5f,
                RangedMax = 9f,
                MeleeMin = 2.5f,
                MeleeMax = 4.5f,
                BodyRadius = 1.0f,
                SenseRange = 22f,
                MeleeEvadeDist = 0f,
                TeleportEvadeDist = 0f,
            };
            var fZeroMelee = new BossFrameIn
            {
                Now = 40f, Spec = zeroParamSpec, MeX = 2.0f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 1f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
                BossMeleeWinding = true, BossFaceX = 1f, BossFaceY = 0f,
            };
            var oZeroMelee = AICombatBoss.Step(fZeroMelee, OpenGround(2.0f, 0f), new BossMemory(), P);
            var fZeroTp = fZeroMelee; fZeroTp.BossMeleeWinding = false; fZeroTp.BossJustTeleported = true;
            var oZeroTp = AICombatBoss.Step(fZeroTp, OpenGround(2.0f, 0f), new BossMemory(), P);
            Program.Check(oZeroMelee.Action == BossAction.OrbitAttack && oZeroTp.Action == BossAction.OrbitAttack,
                "BOS29b. Step uses spec evade distances directly with no hidden fallback when MeleeEvadeDist or TeleportEvadeDist is 0");
        }

        // 30. Ally hunt assist allow source, no-grace policy, and target matching
        {
            var srcSelf = AICombatBoss.EvaluateBossAllow(3020, false, true, false);
            var srcHost = AICombatBoss.EvaluateBossAllow(3020, true, false, false);
            var srcAlly = AICombatBoss.EvaluateBossAllow(3020, false, false, true);
            var srcNone = AICombatBoss.EvaluateBossAllow(3020, false, false, false);
            var srcUnsup = AICombatBoss.EvaluateBossAllow(3131, true, true, true);
            Program.Check(srcSelf == BossAllowSource.SelfHunt && !AICombatBoss.BossAllowUsesGrace(srcSelf)
                && srcHost == BossAllowSource.HostEngaged && AICombatBoss.BossAllowUsesGrace(srcHost)
                && srcAlly == BossAllowSource.AllyHunt && !AICombatBoss.BossAllowUsesGrace(srcAlly)
                && srcNone == BossAllowSource.None && srcUnsup == BossAllowSource.None
                && AICombatBoss.BossAllowed(3020, false, false, allyHunting: true)
                && AICombatBoss.BossAllowed(3003, false, false, allyHunting: true)
                && !AICombatBoss.BossAllowed(3131, false, false, allyHunting: true),
                "BOS30a. EvaluateBossAllow/BossAllowed supports allyHunting and restricts 5s grace to HostEngaged");

            Program.Check(
                AICombatBoss.MatchesAllyHuntBoss(3020, 105f, 100f, true, 3020, true, 100, 100, 35f)
                && !AICombatBoss.MatchesAllyHuntBoss(3020, 200f, 100f, true, 3020, true, 100, 100, 35f)
                && AICombatBoss.MatchesAllyHuntBoss(3003, -200f, 50f, true, 3003, true, 200, 0, 35f)
                && !AICombatBoss.MatchesAllyHuntBoss(3003, 100f, 100f, true, 0, true, 100, 100, 35f)
                && AICombatBoss.MatchesAllyHuntBoss(3020, 105f, 100f, true, 0, true, 100, 100, 35f)
                && !AICombatBoss.MatchesAllyHuntBoss(3020, 105f, 100f, false, 3020, true, 100, 100, 35f)
                && !AICombatBoss.MatchesAllyHuntBoss(3131, 100f, 100f, true, 3131, true, 100, 100, 35f),
                "BOS30b. MatchesAllyHuntBoss validates active state, boss ID, mobile ID match, and stationary radius");

            var allyBossThreat = new CombatThreatInfo { Name = "BossLarva", ObjectId = 3003, Boss = true, BossAllowed = true, BossAllowNoGrace = true };
            var hostBossThreat = new CombatThreatInfo { Name = "SlimeBoss", ObjectId = 3020, Boss = true, BossAllowed = true, BossAllowNoGrace = false };
            var nonBossThreat = new CombatThreatInfo { Name = "Slime", ObjectId = 3001, Boss = false, BossAllowed = false, BossAllowNoGrace = false };
            Program.Check(AICombatBoss.AllBossesNoGrace(new[] { allyBossThreat, nonBossThreat })
                && !AICombatBoss.AllBossesNoGrace(new[] { hostBossThreat })
                && !AICombatBoss.AllBossesNoGrace(new[] { allyBossThreat, hostBossThreat }),
                "BOS30c. AllBossesNoGrace is true only when every allowed boss has BossAllowNoGrace=true");
        }

        // 31. Hook no-grace immediate release when ally hunt ends (no 5s grace, BossAssistEnded suppresses solo boss-flee report)
        {
            var stAlly = new CombatScriptState(31);
            var hTake = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 1, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stAlly, P,
                _ => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = true },
                () => true, () => false);
            bool takenNoGrace = hTake.Start && stAlly.BossAllowed && stAlly.BossAllowNoGrace && stAlly.BossAllowGraceUntil < 0f;

            // Leader hunt ends 0.5s later while boss still targets companion -> immediate drop, no 5s grace, BossAssistEnded=true
            var hEnd = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 1, SkillMine = true, Event = true, LightThreat = true, Now = 1.5f },
                stAlly, P,
                _ => new CombatObserved { FightOn = true, FightN = 1, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false, BossAllowNoGrace = true },
                () => true, () => false);
            bool droppedImmediate = !stAlly.BossAllowed && !stAlly.BossAllowNoGrace && stAlly.BossAllowGraceUntil < 0f
                && hEnd.LeaveTake && hEnd.BossAssistEnded && stAlly.FleeOrder;

            // Solo accidental boss encounter still sets BossAssistEnded=false so solo boss-flee report fires normally
            var stSolo2 = new CombatScriptState(32);
            var hSolo2 = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 2, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stSolo2, P,
                _ => new CombatObserved { FightOn = true, FightN = 2, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false, BossAllowNoGrace = false },
                () => true, () => false);
            bool soloReportPreserved = hSolo2.LeaveTake && stSolo2.BossFlee && !hSolo2.BossAssistEnded;

            // Safety.Ok observation dropping BossAllowed with no-grace clears BossAllowed immediately
            var stOkDrop = new CombatScriptState(33);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 3, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stOkDrop, P,
                _ => new CombatObserved { FightOn = true, FightN = 3, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = true },
                () => true, () => false);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 3, SkillMine = true, Event = true, LightThreat = true, Now = 1.5f },
                stOkDrop, P,
                _ => new CombatObserved { FightOn = true, FightN = 3, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = false, BossAllowNoGrace = true },
                () => true, () => false);
            bool okDroppedImmediate = !stOkDrop.BossAllowed && !stOkDrop.BossAllowNoGrace && stOkDrop.BossAllowGraceUntil < 0f;

            Program.Check(takenNoGrace && droppedImmediate && soloReportPreserved && okDroppedImmediate,
                $"BOS31. Hook ally-hunt no-grace drops immediately without 5s grace and flags BossAssistEnded while preserving solo boss flee (take={takenNoGrace}, drop={droppedImmediate}, solo={soloReportPreserved}, okDrop={okDroppedImmediate})");
        }

        // 32. Companion mobile-boss flanking stand geometry (off orbital centerline, consistent leader/anchor bounds, multi-candidate fallback, no-assist escape, travel gate)
        {
            bool tooClose = AICombatBoss.IsCompanionMobileHuntTooClose(201f, 1f, 200f, 0f, true, 200f, 0f);
            bool notSafeClose = !AICombatBoss.IsCompanionMobileHuntSafeStand(201f, 1f, 200f, 0f, true, 200f, 0f);
            bool safeFlank = AICombatBoss.IsCompanionMobileHuntSafeStand(207f, 0f, 200f, 0f, true, 200f, 0f);
            bool notSafeFar = !AICombatBoss.IsCompanionMobileHuntSafeStand(215f, 0f, 200f, 0f, true, 200f, 0f);
            // Orbital centerline tangent (200, 7) is 7 tiles away along the orbit (radial offset ~0.12 < 5.0): MUST be rejected
            bool tangentRejected = !AICombatBoss.IsCompanionMobileHuntSafeStand(200f, 7f, 200f, 0f, true, 200f, 0f)
                && AICombatBoss.NeedsCompanionMobileHuntStandMove(200f, 7f, 200f, 0f, true, 200f, 0f);
            // Former 5.0..5.5 dead zone (205.2, 0) now triggers stand move cleanly
            bool deadZoneGone = !AICombatBoss.IsCompanionMobileHuntSafeStand(205.2f, 0f, 200f, 0f, true, 200f, 0f)
                && AICombatBoss.NeedsCompanionMobileHuntStandMove(205.2f, 0f, 200f, 0f, true, 200f, 0f);
            // Open map around orbital point (200,0): orbital tangent is +/-Y, radial off-corridor axis is +/-X
            bool pickedOpen = AICombatBoss.TryPickCompanionBossStandTile(201f, 0f, 200f, 0f, true, 200f, 0f, (x, y) => true, out int sx, out int sy);
            float dOpen = Dist(sx, sy, 200f, 0f);
            bool radialOffCorridor = Math.Abs(sx - 200) >= 5;
            // Wall blocks +X side (x > 202): must pick -X inward radial side
            bool pickedWall = AICombatBoss.TryPickCompanionBossStandTile(201f, 0f, 200f, 0f, true, 200f, 0f, (x, y) => x <= 202, out int wx, out int wy);
            float dWall = Dist(wx, wy, 200f, 0f);

            // Leader/target separation: target (200,0), leader (192.5,0), companion (190,0) -> every candidate must pass IsCompanionMobileHuntSafeStand
            var sepCands = new (int x, int y)[4];
            int sepCount = AICombatBoss.TryPickCompanionBossStandCandidates(190f, 0f, 192.5f, 0f, true, 200f, 0f, (x, y) => true, sepCands, 4);
            bool sepAllSafe = sepCount >= 2;
            for (int i = 0; i < sepCount; i++)
            {
                if (!AICombatBoss.IsCompanionMobileHuntSafeStand(sepCands[i].x, sepCands[i].y, 192.5f, 0f, true, 200f, 0f))
                    sepAllSafe = false;
            }
            // Multi-candidate opposite-side fallback: candidate 0 on +X and candidate 1 on -X (or vice versa) so water-cut side falls back cleanly
            var multiCands = new (int x, int y)[4];
            int multiCount = AICombatBoss.TryPickCompanionBossStandCandidates(201f, 0f, 200f, 0f, true, 200f, 0f, (x, y) => true, multiCands, 4);
            bool hasBothSides = multiCount >= 2 && ((multiCands[0].x > 200 && multiCands[1].x < 200) || (multiCands[0].x < 200 && multiCands[1].x > 200));

            // Travel gate: leader still far from target and not waiting -> stand positioning inactive
            bool travelOff = !AICombatBoss.ShouldUseCompanionMobileHuntStand(false, true, 170f, 0f, 200f, 0f);
            bool nearOn = AICombatBoss.ShouldUseCompanionMobileHuntStand(false, true, 192f, 0f, 200f, 0f);
            bool waitOn = AICombatBoss.ShouldUseCompanionMobileHuntStand(true, true, 170f, 0f, 200f, 0f);

            // No-assist safety check and escape candidates
            bool noAssistCloseUnsafe = !AICombatBoss.IsCompanionNoAssistSafe(202f, 0f, 200f, 0f, true, true, 200f, 0f);
            bool noAssistTangentUnsafe = !AICombatBoss.IsCompanionNoAssistSafe(200f, 11f, 200f, 0f, true, true, 200f, 0f);
            bool noAssistFlankSafe = AICombatBoss.IsCompanionNoAssistSafe(211f, 0f, 200f, 0f, true, true, 200f, 0f);
            bool noAssistFarBaseSafe = AICombatBoss.IsCompanionNoAssistSafe(0f, 0f, 200f, 0f, true, true, 200f, 0f);
            var escCands = new (int x, int y)[4];
            int escCount = AICombatBoss.TryPickCompanionNoAssistSafeCandidates(202f, 0f, 200f, 0f, true, true, 200f, 0f, (x, y) => true, escCands, 4);
            bool escAllSafe = escCount >= 2;
            for (int i = 0; i < escCount; i++)
            {
                if (!AICombatBoss.IsCompanionNoAssistSafe(escCands[i].x, escCands[i].y, 200f, 0f, true, true, 200f, 0f))
                    escAllSafe = false;
            }

            Program.Check(tooClose && notSafeClose && safeFlank && notSafeFar && tangentRejected && deadZoneGone
                && pickedOpen && dOpen >= 5.75f && dOpen <= 10.25f && radialOffCorridor
                && pickedWall && wx < 196 && dWall >= 5.75f && dWall <= 10.25f
                && sepAllSafe && hasBothSides && travelOff && nearOn && waitOn
                && noAssistCloseUnsafe && noAssistTangentUnsafe && noAssistFlankSafe && noAssistFarBaseSafe && escAllSafe,
                $"BOS32. Companion mobile-boss stand rejects orbital tangent, enforces identical safe-stand predicate on leader/target split, offers opposite-side fallback, gates travel, and escapes no-assist danger (open=({sx},{sy}), sep={sepCount}, multi={multiCount}, esc={escCount})");
        }

        // 33. Disallowed boss guard, host 5s grace preservation on ally overlap, one-shot assist-end suppression, boss entity mismatch, and BossFlee -> BossAllowed transition
        {
            // Disallowed boss combat guard (Astra 1-1)
            bool guardEnd = AICombatScript.DisallowedBossAction(true, false, false, false, false) == AICombatScript.DisallowedBossGuardAction.EndMode;
            bool guardFleeTarget = AICombatScript.DisallowedBossAction(true, false, false, true, false) == AICombatScript.DisallowedBossGuardAction.Flee;
            bool guardFleeHurt = AICombatScript.DisallowedBossAction(true, false, false, false, true) == AICombatScript.DisallowedBossGuardAction.Flee;
            bool guardAllowedOk = AICombatScript.DisallowedBossAction(true, true, false, true, true) == AICombatScript.DisallowedBossGuardAction.None;
            bool guardNonBossOk = AICombatScript.DisallowedBossAction(false, false, false, true, true) == AICombatScript.DisallowedBossGuardAction.None;

            // Host 5s grace preserved when ally hunt overlaps then ends (Astra 1-6)
            var stOverlap = new CombatScriptState(34);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 10, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stOverlap, P,
                _ => new CombatObserved { FightOn = true, FightN = 10, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = false, HasBossEntityId = true, BossEntityId = 50 },
                () => true, () => false);
            bool hostGraceSet = stOverlap.BossAllowed && !stOverlap.BossAllowNoGrace && Math.Abs(stOverlap.BossAllowGraceUntil - 6f) < 0.01f;
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 10, SkillMine = true, Event = true, LightThreat = true, Now = 2f },
                stOverlap, P,
                _ => new CombatObserved { FightOn = true, FightN = 10, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = true, HasBossEntityId = true, BossEntityId = 50 },
                () => true, () => false);
            bool graceKeptOnAlly = stOverlap.BossAllowed && !stOverlap.BossAllowNoGrace && Math.Abs(stOverlap.BossAllowGraceUntil - 6f) < 0.01f;
            var hOverlapEnd = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 10, SkillMine = true, Event = true, LightThreat = true, Now = 3f },
                stOverlap, P,
                _ => new CombatObserved { FightOn = true, FightN = 10, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false, BossAllowNoGrace = true, HasBossEntityId = true, BossEntityId = 50 },
                () => true, () => false);
            bool stillAllowedInGrace = stOverlap.BossAllowed && !stOverlap.BossFlee && !hOverlapEnd.LeaveTake;
            var hOverlapExpired = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 10, SkillMine = true, Event = true, LightThreat = true, Now = 6.5f },
                stOverlap, P,
                _ => new CombatObserved { FightOn = true, FightN = 10, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false, BossAllowNoGrace = false, HasBossEntityId = true, BossEntityId = 50 },
                () => true, () => false);
            bool droppedAfterGrace = !stOverlap.BossAllowed && stOverlap.BossFlee && hOverlapExpired.LeaveTake;

            // Different boss encountered during ally assist must NOT suppress solo boss-flee report (Astra 1-8)
            var stOtherBoss = new CombatScriptState(35);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 11, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stOtherBoss, P,
                _ => new CombatObserved { FightOn = true, FightN = 11, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = true, HasBossEntityId = true, BossEntityId = 50 },
                () => true, () => false);
            var hOtherBoss = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 11, SkillMine = true, Event = true, LightThreat = true, Now = 1.5f },
                stOtherBoss, P,
                _ => new CombatObserved { FightOn = true, FightN = 11, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false, BossAllowNoGrace = true, HasBossEntityId = true, BossEntityId = 99 },
                () => true, () => false);
            bool diffBossNotSuppressed = hOtherBoss.LeaveTake && stOtherBoss.BossFlee && !hOtherBoss.BossAssistEnded;

            // One-shot assist-end suppression only consumes once for the same boss entity and resets on EscapeEnd/BeginFight
            var stSup = new CombatScriptState(36);
            stSup.SuppressAssistEndFleeForBoss(50);
            bool supWrongBoss = !stSup.ConsumeAssistEndFleeSuppression(99);
            bool supOnce = stSup.ConsumeAssistEndFleeSuppression(50) && !stSup.ConsumeAssistEndFleeSuppression(50);
            stSup.SuppressAssistEndFleeForBoss(50);
            stSup.EscapeEnd(5f);
            bool supClearedOnEscape = !stSup.ConsumeAssistEndFleeSuppression(50);

            // Plain BossFlee transitions into boss assist when ob.BossAllowed turns true; health/unwinnable flee stays fleeing (Astra 2-3)
            var stResume = new CombatScriptState(37);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 12, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stResume, P,
                _ => new CombatObserved { FightOn = true, FightN = 12, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false, HasBossEntityId = true, BossEntityId = 77 },
                () => true, () => false);
            bool startedBossFlee = stResume.BossFlee && stResume.FleeOrder && !stResume.FleeHealth;
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 12, SkillMine = true, Event = true, LightThreat = true, Now = 1.5f },
                stResume, P,
                _ => new CombatObserved { FightOn = true, FightN = 12, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = true, HasBossEntityId = true, BossEntityId = 77 },
                () => true, () => false);
            bool switchedToAssist = !stResume.BossFlee && !stResume.FleeOrder && !stResume.FleeRetry && !stResume.LeaveTaken && stResume.BossAllowed && stResume.BossAllowedId == 77;

            var stHealthFlee = new CombatScriptState(38);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 13, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stHealthFlee, P,
                _ => new CombatObserved { FightOn = true, FightN = 13, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false },
                () => true, () => false);
            stHealthFlee.FleeHealth = true;
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 13, SkillMine = true, Event = true, LightThreat = true, Now = 1.5f },
                stHealthFlee, P,
                _ => new CombatObserved { FightOn = true, FightN = 13, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = true },
                () => true, () => false);
            bool healthFleeKept = stHealthFlee.BossFlee && stHealthFlee.FleeOrder && !stHealthFlee.BossAllowed;

            // Gear upgrade unlocks give-up attempt while grave recovery (equal stats) or unrecovered state keeps it blocked (Opus 1-2/2-2, Astra 1-5)
            var preDown = new ExpCond { weaponLv = 7, armorLv = 5, hpMax = 250 };
            var postGraveDrop = new ExpCond { weaponLv = 3, armorLv = 5, hpMax = 250 };
            var mergedSnap = AICombatBoss.MaxCombatCond(preDown, postGraveDrop);
            bool graveRecoveryBlocked = !AICombatBoss.ShouldReleaseAttemptGiveUpOnUpgrade(mergedSnap, new ExpCond { weaponLv = 7, armorLv = 5, hpMax = 250 }, aliveAndRecovered: true);
            bool realUpgradeUnlocks = AICombatBoss.ShouldReleaseAttemptGiveUpOnUpgrade(mergedSnap, new ExpCond { weaponLv = 8, armorLv = 5, hpMax = 250 }, aliveAndRecovered: true);
            bool deadUpgradeBlocked = !AICombatBoss.ShouldReleaseAttemptGiveUpOnUpgrade(mergedSnap, new ExpCond { weaponLv = 8, armorLv = 5, hpMax = 250 }, aliveAndRecovered: false);

            Program.Check(guardEnd && guardFleeTarget && guardFleeHurt && guardAllowedOk && guardNonBossOk
                && hostGraceSet && graceKeptOnAlly && stillAllowedInGrace && droppedAfterGrace
                && diffBossNotSuppressed && supWrongBoss && supOnce && supClearedOnEscape
                && startedBossFlee && switchedToAssist && healthFleeKept
                && graveRecoveryBlocked && realUpgradeUnlocks && deadUpgradeBlocked,
                $"BOS33. Disallowed boss guard, host grace preservation, one-shot suppression, diff-boss solo report, BossFlee->assist switch, and upgrade unlock (guard={guardEnd && guardFleeTarget}, grace={stillAllowedInGrace && droppedAfterGrace}, diff={diffBossNotSuppressed}, switch={switchedToAssist && healthFleeKept}, upg={graveRecoveryBlocked && realUpgradeUnlocks})");
        }

        // 34. Survival flee preservation across boss join, boss-flee cancel episode reset, host grace non-extension on ally overlap, multi-boss disallowed selection, and 25f orbital/distant no-assist guards
        {
            // 1) Health/early-health flee -> disallowed boss joins -> leader starts hunt: survival flee flags preserved and assist switch blocked
            var stSurv = new CombatScriptState(39);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 14, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stSurv, P,
                _ => new CombatObserved { FightOn = true, FightN = 14, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Melee1, Pass = true, Flee = true, FleeHealth = true, FleeEarlyHealth = true },
                () => true, () => false);
            stSurv.Fleeing = true;
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 14, SkillMine = true, Event = true, LightThreat = true, Now = 2f },
                stSurv, P,
                _ => new CombatObserved { FightOn = true, FightN = 14, Threats = 2, Mine = 2, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false, HasBossEntityId = true, BossEntityId = 80 },
                () => true, () => false);
            bool survPreservedOnBossJoin = stSurv.BossFlee && !stSurv.FleeHealth && stSurv.FleePriorSurvival && stSurv.FleeOrder;
            var hSurvAssist = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 14, SkillMine = true, Event = true, LightThreat = true, Now = 3f },
                stSurv, P,
                _ => new CombatObserved { FightOn = true, FightN = 14, Threats = 2, Mine = 2, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = true, HasBossEntityId = true, BossEntityId = 80 },
                () => true, () => false);
            bool survRefusedAssist = stSurv.BossFlee && stSurv.FleePriorSurvival && stSurv.FleeOrder && !stSurv.BossAllowed && !hSurvAssist.CancelBossFleeToAssist;

            // Unwinnable flee -> disallowed boss joins -> leader starts hunt: unwinnable flee preserved
            var stUnw = new CombatScriptState(40);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 15, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stUnw, P,
                _ => new CombatObserved { FightOn = true, FightN = 15, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Melee1, Pass = true, Flee = true, FleeHealth = true, FleeUnwinnable = true, FleeFoeName = "CavelingBrute" },
                () => true, () => false);
            stUnw.Fleeing = true;
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 15, SkillMine = true, Event = true, LightThreat = true, Now = 2f },
                stUnw, P,
                _ => new CombatObserved { FightOn = true, FightN = 15, Threats = 2, Mine = 2, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false, HasBossEntityId = true, BossEntityId = 81 },
                () => true, () => false);
            var hUnwAssist = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 15, SkillMine = true, Event = true, LightThreat = true, Now = 3f },
                stUnw, P,
                _ => new CombatObserved { FightOn = true, FightN = 15, Threats = 2, Mine = 2, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = true, HasBossEntityId = true, BossEntityId = 81 },
                () => true, () => false);
            bool unwRefusedAssist = stUnw.BossFlee && stUnw.FleePriorSurvival && !stUnw.BossAllowed && !hUnwAssist.CancelBossFleeToAssist;

            // 2) Plain boss flee -> leader starts hunt sets CancelBossFleeToAssist and episode flight closes cleanly for next flight/kill
            var stPlainBoss = new CombatScriptState(41);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 16, Event = true, Candidate = true, LightThreat = true, Now = 0f },
                stPlainBoss, P,
                _ => new CombatObserved { FightOn = true, FightN = 16, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false, HasBossEntityId = true, BossEntityId = 82 },
                () => true, () => false);
            stPlainBoss.Fleeing = true;
            var hPlainCancel = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 16, SkillMine = true, Event = true, LightThreat = true, Now = 2f },
                stPlainBoss, P,
                _ => new CombatObserved { FightOn = true, FightN = 16, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = true, HasBossEntityId = true, BossEntityId = 82 },
                () => true, () => false);
            var epAssist = new CombatEpisode();
            epAssist.Take(16, 82, 0f, 0f, 0f);
            bool f1Started = epAssist.BeginFlight(0f, 0f, 0f, CombatFleeCause.Boss, "SlimeBoss");
            bool f1Ended = epAssist.EndFlight(CombatFlightEnd.FoughtOn);
            bool killAfterCancel = AICombatFlee.EndEvent(CombatEndCause.ModeEnded, false, epAssist.Escaped, epAssist.Fleeing, allKilled: true, out var relAfterCancel)
                && relAfterCancel == CombatReleaseWhy.AllKilled;
            bool f2Fresh = epAssist.BeginFlight(32f, 5f, 0f, CombatFleeCause.Health, "SlimeBoss") && Math.Abs(epAssist.FlightAt - 32f) < 0.01f;
            bool cancelAssistOk = hPlainCancel.CancelBossFleeToAssist && !stPlainBoss.BossFlee && !stPlainBoss.FleeOrder && !stPlainBoss.Fleeing && stPlainBoss.BossAllowed
                && f1Started && f1Ended && killAfterCancel && f2Fresh;

            // 3) Host 5s grace (1s->6s) overlapped by ally hunt at 5.5s must NOT re-extend grace to 10.5s
            var stNoExt = new CombatScriptState(42);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 17, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stNoExt, P,
                _ => new CombatObserved { FightOn = true, FightN = 17, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = false, BossAllowHostGrace = true, BossAllowHostGraceUntil = 6f, HasBossEntityId = true, BossEntityId = 60 },
                () => true, () => false);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 17, SkillMine = true, Event = true, LightThreat = true, Now = 5.5f },
                stNoExt, P,
                _ => new CombatObserved { FightOn = true, FightN = 17, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = false, BossAllowHostGrace = true, BossAllowHostGraceUntil = 6f, HasBossEntityId = true, BossEntityId = 60 },
                () => true, () => false);
            bool graceNotExtended = stNoExt.BossAllowed && !stNoExt.BossAllowNoGrace && Math.Abs(stNoExt.BossAllowGraceUntil - 6f) < 0.01f;
            var hGraceDone = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 17, SkillMine = true, Event = true, LightThreat = true, Now = 6.1f },
                stNoExt, P,
                _ => new CombatObserved { FightOn = true, FightN = 17, Threats = 1, Mine = 1, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false, HasBossEntityId = true, BossEntityId = 60 },
                () => true, () => false);
            bool graceExpiredAt5 = !stNoExt.BossAllowed && stNoExt.BossFlee && hGraceDone.LeaveTake;

            // 4) Allowed boss A (index 0) + disallowed boss B (index 1) in mine: FirstDisallowedBossIndex picks B and A's grace does not shield B
            var dualMine = new List<CombatThreatInfo>
            {
                new CombatThreatInfo { Name = "SlimeBoss", Boss = true, BossAllowed = true, BossAllowNoGrace = false, BossAllowHostGrace = true, BossAllowHostGraceUntil = 6f, ObjectId = AICombatBoss.SlimeBossId },
                new CombatThreatInfo { Name = "LarvaHiveBoss", Boss = true, BossAllowed = false, ObjectId = AICombatBoss.LarvaHiveBossId },
            };
            bool firstDisallowedIsB = AICombatBoss.FirstDisallowedBossIndex(dualMine) == 1 && !AICombatBoss.AllBossesAllowed(dualMine);
            var stDual = new CombatScriptState(43);
            AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 18, Event = true, Candidate = true, LightThreat = true, Now = 1f },
                stDual, P,
                _ => new CombatObserved { FightOn = true, FightN = 18, Threats = 1, Mine = 1, Safety = CombatSafety.Ok, Category = CombatFightCategory.Boss, BossAllowed = true, BossAllowNoGrace = false, BossAllowHostGrace = true, BossAllowHostGraceUntil = 6f, HasBossEntityId = true, BossEntityId = 50 },
                () => true, () => false);
            var hDualB = AICombatScript.Hook(
                new CombatHookIn { Supported = true, FightOn = true, FightN = 18, SkillMine = true, Event = true, LightThreat = true, Now = 2f },
                stDual, P,
                _ => new CombatObserved { FightOn = true, FightN = 18, Threats = 2, Mine = 2, Safety = CombatSafety.Unsupported, Category = CombatFightCategory.Boss, LeaveNow = true, LeaveBoss = true, LeaveAnswer = CombatHandAnswer.Flee, BossAllowed = false, HasBossEntityId = true, BossEntityId = 99 },
                () => true, () => false);
            bool dualBNotMasked = firstDisallowedIsB && hDualB.LeaveTake && stDual.BossFlee && !hDualB.BossAssistEnded;

            // 5) Mobile boss IsCompanionNoAssistSafe rejects (200,26) on orbital centerline and allows (208,26); distant traveling leader skips far target search
            bool orbit26Rejected = !AICombatBoss.IsCompanionNoAssistSafe(200f, 26f, 200f, 0f, true, true, 200f, 0f);
            bool orbit26FlankAllowed = AICombatBoss.IsCompanionNoAssistSafe(208f, 26f, 200f, 0f, true, true, 200f, 0f);
            bool farStatSkip = !AICombatBoss.ShouldSearchCompanionNoAssistEscape(52f, 0f, 50f, 0f, false, true, 200f, 0f, out _, out _, out _);
            bool farMobOffTrackSkip = !AICombatBoss.ShouldSearchCompanionNoAssistEscape(52f, 0f, 50f, 0f, true, true, 200f, 0f, out _, out _, out _);
            bool farMobOnTrackLocal = AICombatBoss.ShouldSearchCompanionNoAssistEscape(0f, 200f, 0f, 198f, true, true, 200f, 0f, out bool useLocal, out float locAx, out float locAy)
                && useLocal && Math.Abs(locAx) < 0.01f && Math.Abs(locAy - 200f) < 0.01f;
            var localEsc = new (int x, int y)[4];
            int localEscN = AICombatBoss.TryPickCompanionNoAssistSafeCandidates(0f, 200f, 0f, 198f, true, true, 200f, 0f, (x, y) => true, localEsc, 4, locAx, locAy);
            bool localEscNearby = localEscN >= 2 && Math.Abs(localEsc[0].x) <= 20 && Math.Abs(localEsc[0].y - 200) <= 20;

            // 6) Run-level assist-end suppression survives ModeEnded -> immediate follow-up flee against same boss without masking other bosses or expired encounters
            int runSupId = 50;
            float runSupUntil = 10f + AICombatScript.AssistEndSuppressSeconds;
            bool runSupWrongBoss = !AICombatScript.TryConsumeAssistEndRunSuppression(ref runSupId, ref runSupUntil, 99, 12f) && runSupId == 50;
            bool runSupSameBossOnce = AICombatScript.TryConsumeAssistEndRunSuppression(ref runSupId, ref runSupUntil, 50, 12f)
                && runSupId == -1
                && !AICombatScript.TryConsumeAssistEndRunSuppression(ref runSupId, ref runSupUntil, 50, 12.5f);
            int runSupExpId = 50;
            float runSupExpUntil = 10f + AICombatScript.AssistEndSuppressSeconds;
            bool runSupExpired = !AICombatScript.TryConsumeAssistEndRunSuppression(ref runSupExpId, ref runSupExpUntil, 50, 25f) && runSupExpId == -1;
            bool runSupOk = runSupWrongBoss && runSupSameBossOnce && runSupExpired;

            Program.Check(survPreservedOnBossJoin && survRefusedAssist && unwRefusedAssist
                && cancelAssistOk && graceNotExtended && graceExpiredAt5
                && dualBNotMasked && orbit26Rejected && orbit26FlankAllowed
                && farStatSkip && farMobOffTrackSkip && farMobOnTrackLocal && localEscNearby && runSupOk,
                $"BOS34. Survival flee preserved on boss join, assist-cancel episode reset, non-extended host grace, multi-boss disallowed pick, 25f orbital corridor guard, distant no-assist search gate, and cross-fight assist-end suppression (surv={survPreservedOnBossJoin && survRefusedAssist && unwRefusedAssist}, cancel={cancelAssistOk}, grace={graceNotExtended && graceExpiredAt5}, dual={dualBNotMasked}, orbit26={orbit26Rejected && orbit26FlankAllowed}, far={farStatSkip && farMobOffTrackSkip && farMobOnTrackLocal && localEscNearby}, runSup={runSupOk})");
        }

        // 35. Local BFS detour (LOS & outside-arena approach), PickEvadeDir wall-run & outside-in-hazard guards, boss-first hazard priority, IsBossMinion removed
        {
            // 35a. Indoor wall pillar blocking LOS -> FindLocalBossDetour routes around wall edge
            var gLos = new CombatGround(7);
            gLos.Build(6f, 0f, 0f, (x, y) => (x == 5 && y >= -2 && y <= 2) ? CombatGround.Tile : CombatGround.Open,
                lineShut: (x, y) => x == 5 && y >= -2 && y <= 2);
            var mLos = new BossMemory();
            var fLos = new BossFrameIn
            {
                Now = 10f, Spec = malugazSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = false, ShootMax = 10f,
            };
            var oLos = AICombatBoss.Step(fLos, gLos, mLos, P);
            bool losDetourOk = oLos.IsLocalDetour && Math.Abs(oLos.MoveY) > 0.35f && !oLos.WantAttack;

            // 35b. Outside-arena approach blocked by wall -> BFS detours laterally around doorway instead of pushing wall
            var gDoor = new CombatGround(7);
            gDoor.Build(12f, 0f, 0f, (x, y) => (x == 11 && y >= -2 && y <= 2) ? CombatGround.Tile : CombatGround.Open,
                lineShut: (x, y) => x == 11 && y >= -2 && y <= 2);
            var mDoor = new BossMemory();
            var fDoor = new BossFrameIn
            {
                Now = 10f, Spec = malugazSpec, MeX = 12f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = false, ShootMax = 10f,
            };
            var oDoor = AICombatBoss.Step(fDoor, gDoor, mDoor, P);
            bool approachDetourOk = oDoor.IsLocalDetour && Math.Abs(oDoor.MoveY) > 0.35f;

            // 35c. PickEvadeDir with wall directly east (run < 1.0) does NOT pick east for behind-wall clear bonus
            var gWallEast = new CombatGround(7);
            gWallEast.Build(0f, 0f, 0f, (x, y) => (x == 1 && y >= -1 && y <= 1) ? CombatGround.Tile : CombatGround.Open);
            var hazWall = new[] { BossHazard.Circle(0f, 0f, 1.8f) };
            var mWall = new BossMemory();
            var fWall = new BossFrameIn
            {
                Now = 10f, Spec = slimeSpec, MeX = 0f, MeY = 0f, BossX = -8f, BossY = 0f, ArenaX = -8f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
                Hazards = hazWall, HazardCount = 1,
            };
            var oWall = AICombatBoss.Step(fWall, gWallEast, mWall, P);
            bool wallNotPicked = oWall.Action == BossAction.EvadeHazard && oWall.MoveX <= 0.25f;

            // 35d. Outside arena in hazard escapes outward when inward is covered; inside arena stays inside ResetRadius
            var gOpenOut = OpenGround(10.5f, 0f);
            var hazOut = new[] { BossHazard.Circle(8.5f, 0f, 3.0f) };
            var mOutHaz = new BossMemory();
            var fOutHaz = new BossFrameIn
            {
                Now = 10f, Spec = malugazSpec, MeX = 10.5f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
                Hazards = hazOut, HazardCount = 1,
            };
            var oOutHaz = AICombatBoss.Step(fOutHaz, gOpenOut, mOutHaz, P);
            bool outsideEscapesOutward = oOutHaz.Action == BossAction.EvadeHazard && oOutHaz.MoveX > 0.3f;

            var gOpenIn = OpenGround(8.4f, 0f);
            var hazIn = new[] { BossHazard.Circle(7.0f, 0f, 2.2f) };
            var mInHaz = new BossMemory();
            var fInHaz = new BossFrameIn
            {
                Now = 10f, Spec = malugazSpec, MeX = 8.4f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
                Hazards = hazIn, HazardCount = 1,
            };
            var oInHaz = AICombatBoss.Step(fInHaz, gOpenIn, mInHaz, P);
            bool insideKeepsBound = oInHaz.Action == BossAction.EvadeHazard && oInHaz.MoveX <= 0.2f;

            // 35e. Lexicographic boss-first hazard evasion:
            // (a) PickEvadeDir: 1 near boss hazard in away-from-boss direction (East) vs 0 boss hazards + 3 add tells in opposite direction (West) -> picks West
            var gCorridor = new CombatGround(7);
            gCorridor.Build(0f, 0f, 0f, (x, y) => y == 0 ? CombatGround.Open : CombatGround.Tile);
            var hazBossFirst = new[]
            {
                BossHazard.Circle(0.6f, 0f, 0.7f, isNonBossTell: false),
                BossHazard.Circle(-2.0f, 0f, 1.8f, isNonBossTell: true),
                BossHazard.Circle(-2.0f, 0.1f, 1.8f, isNonBossTell: true),
                BossHazard.Circle(-2.0f, -0.1f, 1.8f, isNonBossTell: true),
            };
            var mBf = new BossMemory();
            var fBf = new BossFrameIn
            {
                Now = 10f, Spec = slimeSpec, MeX = 0f, MeY = 0f, BossX = -6f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
                Hazards = hazBossFirst, HazardCount = hazBossFirst.Length,
            };
            var oBf = AICombatBoss.Step(fBf, gCorridor, mBf, P);
            bool bossFirstEvadeOk = oBf.Action == BossAction.EvadeHazard && oBf.MoveX < -0.3f;

            // (b) PickOrbitDir: 1 boss hazard on inward orbit (West) vs 0 boss hazards + 2 add tells on outward orbit (East), both inside SafeRadius -> picks East
            var gOrbitCorr = new CombatGround(7);
            gOrbitCorr.Build(8f, 0f, 0f, (x, y) => y == 0 ? CombatGround.Open : CombatGround.Tile);
            var hazOrbitBossFirst = new[]
            {
                BossHazard.Circle(6.5f, 0f, 0.9f, isNonBossTell: false),
                BossHazard.Circle(9.5f, 0.05f, 0.9f, isNonBossTell: true),
                BossHazard.Circle(9.5f, -0.05f, 0.9f, isNonBossTell: true),
            };
            var mObf = new BossMemory();
            var fObf = new BossFrameIn
            {
                Now = 10f, Spec = slimeSpec, MeX = 8f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
                Hazards = hazOrbitBossFirst, HazardCount = hazOrbitBossFirst.Length,
            };
            var oObf = AICombatBoss.Step(fObf, gOrbitCorr, mObf, P);
            bool bossFirstOrbitOk = oObf.Action == BossAction.OrbitAttack && oObf.MoveX > 0.3f;

            // Non-boss tell alone still triggers EvadeHazard
            var gOpen0 = OpenGround(0f, 0f);
            var hazAddOnly = new[] { BossHazard.Circle(0f, 0f, 2.0f, isNonBossTell: true) };
            var mAo = new BossMemory();
            var fAo = fBf; fAo.Hazards = hazAddOnly; fAo.HazardCount = 1;
            var oAo = AICombatBoss.Step(fAo, gOpen0, mAo, P);
            bool addTellStillEvades = oAo.Action == BossAction.EvadeHazard;

            Program.Check(losDetourOk && approachDetourOk && wallNotPicked && outsideEscapesOutward && insideKeepsBound
                && bossFirstEvadeOk && bossFirstOrbitOk && addTellStillEvades,
                $"BOS35. BFS detour (los={losDetourOk}, approach={approachDetourOk}), wall-run guard ({wallNotPicked}), outside/inside hazard bound ({outsideEscapesOutward}/{insideKeepsBound}), lexicographic boss-first (evade={bossFirstEvadeOk}, orbit={bossFirstOrbitOk}, addOnly={addTellStillEvades})");
        }

        // 36. Instant-heal potion only HasEmergencyRecovery, stack counting, and cooldown gate
        {
            var mushroom = new CombatFood { Slot = 0, Id = "Mushroom", Heal = 25, HealsOverTime = true, Medicine = false, Amount = 5 };
            var heartberry = new CombatFood { Slot = 1, Id = "HeartBerry", Heal = 30, HealsOverTime = false, Medicine = false, Amount = 5 };
            var soda = new CombatFood { Slot = 2, Id = "HeartberrySoda", Heal = 40, HealsOverTime = true, Medicine = true, Amount = 3 };
            var nonInstant = new[] { mushroom, heartberry, soda };
            bool nonInstantOk = !AICombatBoss.HasReadyInstantPotionAtHp(nonInstant, 35, 100, P, 0f)
                && AICombatBoss.CountInstantHealPotions(nonInstant) == 0;

            var potSmall = new CombatFood { Slot = 3, Id = "HealingPotion", Heal = 30, HealsOverTime = false, Medicine = true, Amount = 3 };
            var potLarge = new CombatFood { Slot = 4, Id = "GreaterHealingPotion", Heal = 40, HealsOverTime = false, Medicine = true, Amount = 2 };
            var withPotions = new[] { mushroom, potSmall, potLarge };
            bool countOk = AICombatBoss.CountInstantHealPotions(withPotions) == 5;
            bool cd0Ok = AICombatBoss.HasReadyInstantPotionAtHp(withPotions, 35, 100, P, 0f, out int pickedIdx) && pickedIdx == 1;
            bool cd15Ok = AICombatBoss.HasReadyInstantPotionAtHp(withPotions, 35, 100, P, 1.5f);
            bool cd16Block = !AICombatBoss.HasReadyInstantPotionAtHp(withPotions, 35, 100, P, 1.6f);
            bool cd12Block = !AICombatBoss.HasReadyInstantPotionAtHp(withPotions, 35, 100, P, 12f);
            bool zeroHpBlock = !AICombatBoss.HasReadyInstantPotionAtHp(withPotions, 0, 100, P, 0f);

            Program.Check(nonInstantOk && countOk && cd0Ok && cd15Ok && cd16Block && cd12Block && zeroHpBlock,
                $"BOS36. instant-heal HasReadyInstantPotionAtHp & cooldown (nonInstant={nonInstantOk}, count={countOk}, cd0={cd0Ok}, cd1.5={cd15Ok}, cd1.6={cd16Block}, cd12={cd12Block}, zeroHp={zeroHpBlock})");
        }

        // 37. Explicit retreat release rule (arena exit latch, hold window, goal, recovery, boss death)
        {
            bool leftArena = false;
            float markedAt = 100f;
            float resetR = 20f;
            bool stayInside = !AICombatBoss.UpdateAndCheckExplicitRetreatReleased(ref leftArena, markedAt, 115f, 15f, resetR, false, false, true)
                && !leftArena;
            bool latchTooSoon = !AICombatBoss.UpdateAndCheckExplicitRetreatReleased(ref leftArena, markedAt, 104f, 31f, resetR, false, false, true)
                && leftArena;
            bool holdGoal = !AICombatBoss.UpdateAndCheckExplicitRetreatReleased(ref leftArena, markedAt, 112f, 10f, resetR, true, false, true);
            bool holdUnrecovered = !AICombatBoss.UpdateAndCheckExplicitRetreatReleased(ref leftArena, markedAt, 112f, 10f, resetR, false, false, false);
            bool releasedOk = AICombatBoss.UpdateAndCheckExplicitRetreatReleased(ref leftArena, markedAt, 112f, 10f, resetR, false, false, true);
            bool deadLeft = false;
            bool deadReleaseOk = AICombatBoss.UpdateAndCheckExplicitRetreatReleased(ref deadLeft, markedAt, 100.1f, 5f, resetR, true, true, false);

            Program.Check(stayInside && latchTooSoon && holdGoal && holdUnrecovered && releasedOk && deadReleaseOk,
                $"BOS37. explicit retreat release (inside={stayInside}, soon={latchTooSoon}, goal={holdGoal}, unrec={holdUnrecovered}, rel={releasedOk}, dead={deadReleaseOk})");
        }

        // 38. PickBossEntryTile 4-tier priority, jump-gap cutoff, and 60s age cutoff
        {
            int ax = 301, ay = -22;
            float safeR = 16f, resetR = 20f;
            var trail1 = new[]
            {
                new BossWalkSample { X = 278, Y = -20, At = 90f },
                new BossWalkSample { X = 285, Y = -20, At = 94f },
                new BossWalkSample { X = 290, Y = -20, At = 98f },
            };
            bool p1Ok = AICombatBoss.PickBossEntryTile(trail1, 100f, ax, ay, safeR, resetR, false, 0, 0, out int e1x, out int e1y)
                && e1x == 278 && e1y == -20;

            var trail2 = new[]
            {
                new BossWalkSample { X = 284, Y = -20, At = 92f },
                new BossWalkSample { X = 290, Y = -20, At = 98f },
            };
            bool p2Ok = AICombatBoss.PickBossEntryTile(trail2, 100f, ax, ay, safeR, resetR, false, 0, 0, out int e2x, out int e2y)
                && e2x == 284 && e2y == -20;

            var trail3 = new[]
            {
                new BossWalkSample { X = 287, Y = -20, At = 92f },
                new BossWalkSample { X = 291, Y = -20, At = 95f },
                new BossWalkSample { X = 295, Y = -20, At = 98f },
            };
            bool p3Ok = AICombatBoss.PickBossEntryTile(trail3, 100f, ax, ay, safeR, resetR, false, 0, 0, out int e3x, out int e3y)
                && e3x == 287 && e3y == -20;

            var trailJump = new[]
            {
                new BossWalkSample { X = 0, Y = 0, At = 90f },
                new BossWalkSample { X = 287, Y = -20, At = 95f },
                new BossWalkSample { X = 291, Y = -20, At = 98f },
            };
            bool jumpCutOk = AICombatBoss.PickBossEntryTile(trailJump, 100f, ax, ay, safeR, resetR, false, 0, 0, out int ejx, out int ejy)
                && ejx == 287 && ejy == -20;

            var trailOld = new[] { new BossWalkSample { X = 275, Y = -20, At = 39f } };
            bool oldFallbackOk = AICombatBoss.PickBossEntryTile(trailOld, 100.5f, ax, ay, safeR, resetR, true, 292, -20, out int efx, out int efy)
                && efx == 292 && efy == -20;
            bool oldNoneOk = !AICombatBoss.PickBossEntryTile(trailOld, 100.5f, ax, ay, safeR, resetR, false, 0, 0, out _, out _);

            Program.Check(p1Ok && p2Ok && p3Ok && jumpCutOk && oldFallbackOk && oldNoneOk,
                $"BOS38. PickBossEntryTile (p1={p1Ok}, p2={p2Ok}, p3={p3Ok}, jumpCut={jumpCutOk}, oldFb={oldFallbackOk}, oldNone={oldNoneOk})");
        }

        // 39. CombatGround damage floor layer and single-pass CellReader
        {
            Func<int, int, byte> cellFn = (tx, ty) =>
                (tx == 2 && ty == 0) ? CombatGround.Tile
                : (tx == 3 && ty == 0) ? CombatGround.Object
                : (tx == 4 && ty == 0) ? CombatGround.Door
                : CombatGround.Open;
            Func<int, int, bool> slowFn = (tx, ty) => tx == 1 && ty == 0;
            Func<int, int, bool> dmgFn = (tx, ty) => ty == 0 && tx >= 0 && tx <= 4;

            var g1 = new CombatGround(7);
            g1.Build(0f, 0f, 1f, cellFn, slowFn, null, dmgFn);
            var g2 = new CombatGround(7);
            g2.Build(0f, 0f, 1f, (int tx, int ty, out byte c, out bool s, out bool sh, out bool d) =>
            {
                c = cellFn(tx, ty);
                s = slowFn(tx, ty);
                sh = c != CombatGround.Open;
                d = dmgFn(tx, ty);
            });

            bool countMatch = g1.DamageFloorCount == 2 && g2.DamageFloorCount == 2
                && g1.SlowCount == 1 && g2.SlowCount == 1;
            bool openMatch = g1.IsDamageFloor(0, 0) && g1.IsDamageFloorAt(1.1f, 0.1f)
                && g2.IsDamageFloor(0, 0) && g2.IsDamageFloorAt(1.1f, 0.1f);
            bool nonOpenFalse = !g1.IsDamageFloor(2, 0) && !g1.IsDamageFloor(3, 0) && !g1.IsDamageFloor(4, 0)
                && !g2.IsDamageFloor(2, 0) && !g2.IsDamageFloor(3, 0) && !g2.IsDamageFloor(4, 0);

            bool threw = false;
            try
            {
                g2.Build(0f, 0f, 2f, (int tx, int ty, out byte c, out bool s, out bool sh, out bool d) =>
                {
                    if (tx == 0 && ty == 0) throw new InvalidOperationException("sim");
                    c = CombatGround.Open; s = false; sh = false; d = false;
                });
            }
            catch (InvalidOperationException) { threw = true; }
            bool preserved = threw && g2.DamageFloorCount == 2 && g2.IsDamageFloor(0, 0);

            Program.Check(countMatch && openMatch && nonOpenFalse && preserved,
                $"BOS39. CombatGround damage floor & CellReader (count={countMatch}, open={openMatch}, nonOpen={nonOpenFalse}, preserved={preserved})");
        }

        // 40. Boss combat damage floor avoidance, real groundSlime (slow+dmg), mortar priority, wall guard, BFS detour
        {
            // (a) Standing on acid floor with clean open tiles to the North -> EvadeHazard ("피해 바닥 회피") North
            var gAcidA = new CombatGround(7);
            gAcidA.Build(0f, 8f, 0f, (tx, ty) => CombatGround.Open, (tx, ty) => ty <= 8, null, (tx, ty) => ty <= 8);
            var mA = new BossMemory();
            var fA = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 0f, MeY = 8f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 12f,
            };
            var oA = AICombatBoss.Step(fA, gAcidA, mA, P);
            bool aOk = oA.Action == BossAction.EvadeHazard && oA.Why == "피해 바닥 회피" && oA.MoveY > 0.3f;

            // (b) Real groundSlime (slow=true && damageFloor=true) West vs clean East covered by mortar -> picks West (mortar absolute priority)
            var gAcidB = new CombatGround(7);
            gAcidB.Build(0f, 0f, 0f,
                (tx, ty) => ty == 0 ? CombatGround.Open : CombatGround.Tile,
                (tx, ty) => ty == 0 && tx <= -1,
                null,
                (tx, ty) => ty == 0 && tx <= -1);
            var hazB = new[] { BossHazard.Circle(1.5f, 0f, 1.8f) };
            var mB = new BossMemory();
            var fB = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 0f, MeY = 0f, BossX = 0f, BossY = -8f, ArenaX = 0f, ArenaY = -8f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 12f,
                Hazards = hazB, HazardCount = 1,
            };
            var oB = AICombatBoss.Step(fB, gAcidB, mB, P);
            bool bOk = oB.Action == BossAction.EvadeHazard && oB.MoveX < -0.3f;

            // (c) Wall-not-clean guard: all open tiles are acid, walls surround -> no fake clean escape (stays OrbitAttack with WantAttack=true); with mortar -> EvadeHazard picks 0-mortar fallback
            var gAcidC = new CombatGround(7);
            gAcidC.Build(0f, 0f, 0f,
                (tx, ty) => (ty == 0 && tx >= -3 && tx <= 3) ? CombatGround.Open : CombatGround.Tile,
                (tx, ty) => ty == 0,
                null,
                (tx, ty) => ty == 0);
            var mC1 = new BossMemory();
            var fC1 = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 0f, MeY = 0f, BossX = 0f, BossY = -8f, ArenaX = 0f, ArenaY = -8f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 12f,
            };
            var oC1 = AICombatBoss.Step(fC1, gAcidC, mC1, P);
            bool cNoFakeEvade = oC1.Action == BossAction.OrbitAttack && oC1.WantAttack;

            var hazC = new[] { BossHazard.Circle(1.2f, 0f, 1.8f) };
            var mC2 = new BossMemory();
            var fC2 = fC1; fC2.Hazards = hazC; fC2.HazardCount = 1;
            var oC2 = AICombatBoss.Step(fC2, gAcidC, mC2, P);
            bool cMortarFallback = oC2.Action == BossAction.EvadeHazard && oC2.MoveX < -0.3f;

            // (d) PickOrbitDir avoids acid slime (slow=true && damageFloor=true) to the North and orbits South
            var gAcidD = new CombatGround(7);
            gAcidD.Build(9f, 0f, 0f,
                (tx, ty) => CombatGround.Open,
                (tx, ty) => ty > 0,
                null,
                (tx, ty) => ty > 0);
            var mD = new BossMemory { OrbitSign = 1, OrbitSignAt = 0f };
            var fD = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 9f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = true, ShootMax = 12f,
            };
            var oD = AICombatBoss.Step(fD, gAcidD, mD, P);
            bool dOk = oD.Action == BossAction.OrbitAttack && oD.MoveY < -0.1f;

            // (e) ComputeWeightedBossPath RangedLos avoids acid when dry path exists, falls back through acid when only path
            var gDet1 = new CombatGround(7);
            gDet1.Build(0f, 6f, 0f,
                (tx, ty) => (ty == 4 && tx >= -1 && tx <= 1) ? CombatGround.Tile : CombatGround.Open,
                (tx, ty) => tx >= 1,
                null,
                (tx, ty) => tx >= 1);
            var mDet1 = new BossMemory();
            var fDet = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 0f, MeY = 6f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, BossLineOpen = false, ShootMax = 12f,
            };
            var pDet1 = AICombatBoss.ComputeWeightedBossPath(in fDet, gDet1, mDet1, 0, BossPathGoal.RangedLos, 0f, 0f, 12f, skipDamageFloor: false);
            bool detPass1Ok = pDet1.Found && pDet1.FirstMoveX < -0.5f && pDet1.MinDamageTiles == 0;
            var oDet1 = AICombatBoss.Step(fDet, gDet1, new BossMemory(), P);
            bool stepDet1Ok = oDet1.IsLocalDetour && !oDet1.AllowDamageFloorStep && oDet1.MoveX < -0.5f;

            var gDet2 = new CombatGround(7);
            gDet2.Build(0f, 6f, 0f,
                (tx, ty) => (tx < 0 || (ty == 4 && tx >= -1 && tx <= 1)) ? CombatGround.Tile : CombatGround.Open,
                (tx, ty) => tx >= 1,
                null,
                (tx, ty) => tx >= 1);
            var mDet2 = new BossMemory();
            var pDet2 = AICombatBoss.ComputeWeightedBossPath(in fDet, gDet2, mDet2, 0, BossPathGoal.RangedLos, 0f, 0f, 12f, skipDamageFloor: false);
            bool detPass2Ok = pDet2.Found && pDet2.FirstMoveX > 0.5f && pDet2.MinDamageTiles > 0;
            var oDet2 = AICombatBoss.Step(fDet, gDet2, new BossMemory(), P);
            bool stepDet2Ok = oDet2.IsLocalDetour && oDet2.AllowDamageFloorStep && oDet2.MoveX > 0.5f;

            Program.Check(aOk && bOk && cNoFakeEvade && cMortarFallback && dOk && detPass1Ok && stepDet1Ok && detPass2Ok && stepDet2Ok,
                $"BOS40. damage floor evasion (a={aOk}, b={bOk}, cGuard={cNoFakeEvade}, cFb={cMortarFallback}, d={dOk}, det1={detPass1Ok}/{stepDet1Ok}, det2={detPass2Ok}/{stepDet2Ok})");
        }

        // BOS41 (T-BC-01): IsBossRetreatGoal accepts Home and Goto strictly outside ResetRadius, rejects inside/on boundary and unresolved targets.
        {
            bool homeOk = AICombatBoss.IsBossRetreatGoal(isHome: true, hasDestTile: false, destX: 0, destY: 0, arenaX: 100, arenaY: 100, resetRadius: 20f);
            bool outsideOk = AICombatBoss.IsBossRetreatGoal(isHome: false, hasDestTile: true, destX: 121, destY: 100, arenaX: 100, arenaY: 100, resetRadius: 20f);
            bool boundaryFalse = !AICombatBoss.IsBossRetreatGoal(isHome: false, hasDestTile: true, destX: 120, destY: 100, arenaX: 100, arenaY: 100, resetRadius: 20f);
            bool insideFalse = !AICombatBoss.IsBossRetreatGoal(isHome: false, hasDestTile: true, destX: 105, destY: 105, arenaX: 100, arenaY: 100, resetRadius: 20f);
            bool noDestFalse = !AICombatBoss.IsBossRetreatGoal(isHome: false, hasDestTile: false, destX: 200, destY: 200, arenaX: 100, arenaY: 100, resetRadius: 20f);
            Program.Check(homeOk && outsideOk && boundaryFalse && insideFalse && noDestFalse,
                $"BOS41. IsBossRetreatGoal (home={homeOk}, out={outsideOk}, bound={boundaryFalse}, in={insideFalse}, noDest={noDestFalse})");
        }

        // BOS42 (T-BC-02): BossCrisisRules potion-0 + HP<=50% gate and 15s peer crisis cooldown.
        {
            bool trig50 = BossCrisisRules.ShouldTriggerPotionLowHpCrisis(true, 100, 200, 0, false);
            bool no51 = !BossCrisisRules.ShouldTriggerPotionLowHpCrisis(true, 102, 200, 0, false);
            bool noPotion = !BossCrisisRules.ShouldTriggerPotionLowHpCrisis(true, 80, 200, 1, false);
            bool noLatched = !BossCrisisRules.ShouldTriggerPotionLowHpCrisis(true, 80, 200, 0, true);
            bool noDisallowed = !BossCrisisRules.ShouldTriggerPotionLowHpCrisis(false, 80, 200, 0, false);
            bool cdBlocked = !BossCrisisRules.ShouldAllowPeerCrisisWake(14.9f, 0f);
            bool cdAllowed = BossCrisisRules.ShouldAllowPeerCrisisWake(15.0f, 0f);
            Program.Check(trig50 && no51 && noPotion && noLatched && noDisallowed && cdBlocked && cdAllowed,
                $"BOS42. BossCrisisRules (50%={trig50}, 51%={no51}, pot={noPotion}, latch={noLatched}, disallow={noDisallowed}, cd={cdBlocked}/{cdAllowed})");
        }

        // BOS43 (T-BC-03): BossCombatLine, CombatFleeLine, and FourZone RenderBody optional key emission and safe-entry margin boundary.
        {
            var emptyVitals = new ReportVitalsFacts();
            string emptyBossLine = AIReportVitals.BossCombatLine(emptyVitals);
            string emptyFleeLine = AIReportVitals.CombatFleeLine(emptyVitals);
            string baseJson = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", Vitals = emptyVitals, Esc = s => s }).ReportJson;
            bool inactiveOk = emptyBossLine == null && emptyFleeLine == null
                && !baseJson.Contains("\"boss_combat\"") && !baseJson.Contains("\"combat_flee\"");

            var vActive = new ReportVitalsFacts
            {
                HasBossCombat = true,
                BossCombat = new BossCombatFact
                {
                    BossName = "LarvaHiveBoss",
                    Hp = 4200,
                    MaxHp = 5600,
                    HpPct = 0.75f,
                    ElapsedSec = 58,
                    InstantHealPotionsLeft = 0,
                    ConsecutiveDowns = 1,
                    AllowSource = BossAllowSource.HostEngaged,
                    InArena = true,
                    ArenaX = 250,
                    ArenaY = -20,
                    HasEntryTile = true,
                    EntryX = 281,
                    EntryY = -20,
                    ResetRadius = 20f,
                },
                HasCombatFlee = true,
                CombatFlee = new CombatFleeFact
                {
                    Active = true,
                    EmergencyOppositeDetour = true,
                    AnchorLabel = "기지",
                    DestX = 265,
                    DestY = -38,
                    ThroughHazard = true,
                    ElapsedSec = 4,
                },
            };
            string boss75 = AIReportVitals.BossCombatLine(vActive);
            string fleeLine = AIReportVitals.CombatFleeLine(vActive);
            string activeJson = AIReportFourZone.Render(new FourZoneInput { Trigger = "boss_crisis", Vitals = vActive, Esc = s => s }).ReportJson;
            bool activeOk = boss75 == "LarvaHiveBoss HP 4200/5600(75%) · 경과 58초 · 내 즉시 치유 물약 0개 · 연속 쓰러짐 1회 · 허용 호스트 교전 · 보스방 안 · 진입 안전 자리 tile:281,-20"
                && fleeLine == "비상 반대 우회 진행 중(원래 진행 방향 막힘 → tile:265,-38 방향, 선택 앵커 기지, 경과 4초, 위험 지대 통과 중)"
                && activeJson.Contains("\"boss_combat\":\"LarvaHiveBoss HP 4200/5600(75%)")
                && activeJson.Contains("\"combat_flee\":\"비상 반대 우회 진행 중(");

            var vMarginPlus5 = new ReportVitalsFacts
            {
                HasBossCombat = true,
                BossCombat = new BossCombatFact
                {
                    BossName = "LarvaHiveBoss",
                    Hp = 4200,
                    MaxHp = 5600,
                    HpPct = 0.75f,
                    ElapsedSec = 58,
                    InstantHealPotionsLeft = 0,
                    ConsecutiveDowns = 1,
                    AllowSource = BossAllowSource.HostEngaged,
                    InArena = true,
                    ArenaX = 250,
                    ArenaY = -20,
                    HasEntryTile = true,
                    EntryX = 275,
                    EntryY = -20,
                    ResetRadius = 20f,
                },
            };
            var vMarginPlus11 = new ReportVitalsFacts
            {
                HasBossCombat = true,
                BossCombat = new BossCombatFact
                {
                    BossName = "LarvaHiveBoss",
                    Hp = 4200,
                    MaxHp = 5600,
                    HpPct = 0.75f,
                    ElapsedSec = 58,
                    InstantHealPotionsLeft = 0,
                    ConsecutiveDowns = 1,
                    AllowSource = BossAllowSource.HostEngaged,
                    InArena = true,
                    ArenaX = 250,
                    ArenaY = -20,
                    HasEntryTile = true,
                    EntryX = 281,
                    EntryY = -20,
                    ResetRadius = 20f,
                },
            };
            string linePlus5 = AIReportVitals.BossCombatLine(vMarginPlus5);
            string linePlus11 = AIReportVitals.BossCombatLine(vMarginPlus11);
            bool marginBoundaryOk = linePlus5 != null && !linePlus5.Contains("진입 안전 자리")
                && linePlus11 != null && linePlus11.Contains("진입 안전 자리 tile:281,-20");

            var vLowAllyInside = new ReportVitalsFacts
            {
                HasBossCombat = true,
                BossCombat = new BossCombatFact
                {
                    BossName = "SlimeBoss",
                    Hp = 280,
                    MaxHp = 5600,
                    HpPct = 0.05f,
                    ElapsedSec = 12,
                    InstantHealPotionsLeft = 3,
                    ConsecutiveDowns = 0,
                    AllowSource = BossAllowSource.AllyHunt,
                    InArena = false,
                    ArenaX = 100,
                    ArenaY = 100,
                    HasEntryTile = true,
                    EntryX = 110,
                    EntryY = 100,
                    ResetRadius = 25f,
                },
                HasCombatFlee = true,
                CombatFlee = new CombatFleeFact
                {
                    Active = true,
                    EmergencyOppositeDetour = false,
                    AnchorLabel = "기지",
                    DestX = 0,
                    DestY = 0,
                    ElapsedSec = 2,
                },
            };
            string boss05 = AIReportVitals.BossCombatLine(vLowAllyInside);
            string nonDetourFlee = AIReportVitals.CombatFleeLine(vLowAllyInside);
            bool filterOk = boss05 != null
                && boss05.Contains("(5%)")
                && boss05.Contains("허용 동료 사냥 가세")
                && boss05.Contains("보스방 밖")
                && !boss05.Contains("진입 안전 자리")
                && nonDetourFlee == null;

            Program.Check(inactiveOk && activeOk && marginBoundaryOk && filterOk,
                $"BOS43. BossCombatLine & CombatFleeLine (inactive={inactiveOk}, active={activeOk}, margin={marginBoundaryOk}, filter={filterOk})");
        }

        // BOS44 (T-BC-04): PlanInbox boss_crisis priority=3, existing priorities unchanged, and CombatBossCrisis event rendering.
        {
            bool prioOk = PlanInbox.Priority("boss_crisis") == 3
                && PlanInbox.Priority("host_said") == 4
                && PlanInbox.Priority("host_goal") == 4
                && PlanInbox.Priority("fight_end") == 3
                && PlanInbox.Priority("low_hp") == 3
                && PlanInbox.Priority("low_hunger") == 3
                && PlanInbox.Priority("coop_update") == 1
                && PlanInbox.Priority("periodic") == 1;
            var ib = new PlanInbox();
            ib.Put(new PlanTrigger("periodic"));
            ib.Put(new PlanTrigger("boss_crisis"));
            bool promoted = ib.HasPending && ib.Pending.Kind == "boss_crisis";
            ib.Put(new PlanTrigger("host_said"));
            ib.Put(new PlanTrigger("boss_crisis"));
            bool hostProtected = ib.HasPending && ib.Pending.Kind == "host_said";
            var ev = EventRecord.CombatBossCrisis("Claude이(가) LarvaHiveBoss 보스전에서 쓰러짐", unix: 1000, goalRev: 2);
            string evText = AIReportEvents.RenderEvent(ev, 0, 0);
            bool evOk = ev.Kind == EventKind.CombatEvent && ev.SubKind == (int)CombatEventKind.BossCrisis
                && evText == "Claude이(가) LarvaHiveBoss 보스전에서 쓰러짐";
            Program.Check(prioOk && promoted && hostProtected && evOk,
                $"BOS44. boss_crisis priority & event render (prio={prioOk}, promoted={promoted}, host={hostProtected}, ev={evOk})");
        }

        // 41. Single-source effective DPS formula (damage%, speed%, miningSpeed, boss%, R(ToEven), floor 0, reinforcement x1.15, Dealt R11, Read=false)
        {
            var me = new CombatMyEffects
            {
                Read = true,
                AllDamage = 200,
                MeleeDamagePhysical = 300,
                MeleeDamage = 500,
                RangeDamagePhysical = 200,
                RangeDamage = 100,
                MeleeAttackSpeed = 250,
                RangeAttackSpeed = 500,
                AttackSpeed = 250,
                MiningSpeed = 1000,
                BossDamagePct = 50,
            };
            // Melee vs boss: 100 * (1 + 1000/1000) * (1 + 50/100) = 300; cd = 0.6 / 1.5 = 0.4 -> 750 DPS
            int mBossHit = AICombatFacts.PerHitDamage(100, ranged: false, isBoss: true, in me, false, 0, 0, 0);
            float mBossCd = AICombatFacts.EffectiveCooldown(0.6f, ranged: false, isMiningTool: false, in me);
            float mBossDps = AICombatFacts.EffectiveDps(100, 0.6f, ranged: false, isMiningTool: false, isBoss: true, in me, false, 0, 0, 0);
            // Ranged non-boss: 100 * (1 + 500/1000) = 150; cd = 0.7 / 1.75 = 0.4 -> 375 DPS
            int rMobHit = AICombatFacts.PerHitDamage(100, ranged: true, isBoss: false, in me, false, 0, 0, 0);
            float rMobCd = AICombatFacts.EffectiveCooldown(0.7f, ranged: true, isMiningTool: false, in me);
            float rMobDps = AICombatFacts.EffectiveDps(100, 0.7f, ranged: true, isMiningTool: false, isBoss: false, in me, false, 0, 0, 0);
            // Mining tool uses MiningSpeed (+1000) only (no AttackSpeed[65]) = x2.0 -> 0.45 / 2.0 = 0.225
            float pickCd = AICombatFacts.EffectiveCooldown(0.45f, ranged: false, isMiningTool: true, in me);
            // R(ToEven): 3 * 1.5 = 4.5 -> 4, 5 * 1.5 = 7.5 -> 8
            var meHalf = new CombatMyEffects { Read = true, AllDamage = 500 };
            int evenDown = AICombatFacts.PerHitDamage(3, ranged: false, isBoss: false, in meHalf, false, 0, 0, 0);
            int evenUp = AICombatFacts.PerHitDamage(5, ranged: false, isBoss: false, in meHalf, false, 0, 0, 0);
            // Floor 0 on large negative modifier
            var meNeg = new CombatMyEffects { Read = true, AllDamage = -2000 };
            int floorZero = AICombatFacts.PerHitDamage(100, ranged: false, isBoss: false, in meNeg, false, 0, 0, 0);
            // Reinforcement x1.15 + Dealt R11
            var unread = default(CombatMyEffects);
            int reinf = AIGearWear.WeaponDamage(100, 200, 150);
            int dealtCap = AICombatFacts.PerHitDamage(reinf, ranged: false, isBoss: true, in me, true, 30, 100, 5);
            int dealtMin = AICombatFacts.PerHitDamage(10, ranged: false, isBoss: false, in unread, true, 50, 0, 5);
            // Default cooldowns, min clamp, and Read=false positive base DPS
            float defRangedCd = AICombatFacts.EffectiveCooldown(0f, ranged: true, isMiningTool: false, in unread);
            float defMeleeCd = AICombatFacts.EffectiveCooldown(0f, ranged: false, isMiningTool: false, in unread);
            float minCd = AICombatFacts.EffectiveCooldown(0.05f, ranged: true, isMiningTool: false, in unread);
            float unreadDps = AICombatFacts.EffectiveDps(100, 0.5f, ranged: false, isMiningTool: false, isBoss: true, in unread, false, 0, 0, 0);

            bool ok = mBossHit == 300 && Math.Abs(mBossCd - 0.4f) < 1e-4f && Math.Abs(mBossDps - 750f) < 1e-2f
                && rMobHit == 150 && Math.Abs(rMobCd - 0.4f) < 1e-4f && Math.Abs(rMobDps - 375f) < 1e-2f
                && Math.Abs(pickCd - 0.225f) < 1e-4f
                && evenDown == 4 && evenUp == 8 && floorZero == 0
                && reinf == 115 && dealtCap == 100 && dealtMin == 5
                && Math.Abs(defRangedCd - 0.7f) < 1e-4f && Math.Abs(defMeleeCd - 0.4f) < 1e-4f
                && Math.Abs(minCd - 0.1f) < 1e-4f && Math.Abs(unreadDps - 200f) < 1e-2f;
            Program.Check(ok,
                $"BOS41. EffectiveDps single source (mBoss={mBossHit}/{mBossCd:F2}={mBossDps:F1}, rMob={rMobHit}/{rMobCd:F2}={rMobDps:F1}, pickCd={pickCd:F2}, even={evenDown}/{evenUp}, floor={floorZero}, reinf={reinf}, dealt={dealtCap}/{dealtMin}, unread={unreadDps:F1})");
        }

        // 42. Melee primary 1.25x boundary and multi-segment boss explicit ranged primary
        {
            var g = OpenGround(6f, 0f);
            var f125 = new BossFrameIn
            {
                Now = 10f, Spec = slimeSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                SlimePhase = BossSlimePhase.IdleAfterLanding, MeleeEffDps = 125f, RangedEffDps = 100f,
            };
            var o125 = AICombatBoss.Step(f125, g, new BossMemory(), P);

            var f124 = f125; f124.MeleeEffDps = 124f;
            var o124 = AICombatBoss.Step(f124, g, new BossMemory(), P);

            var fGhormRanged = new BossFrameIn
            {
                Now = 10f, Spec = ghormSpec, MeX = 8f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossEnraged = true,
                HasAimPoint = true, AimX = 0f, AimY = 0f, AimLineOpen = true, ShootMax = 14f,
                MeleeEffDps = 300f, RangedEffDps = 100f,
            };
            var oGhormRanged = AICombatBoss.Step(fGhormRanged, OpenGround(8f, 0f), new BossMemory(), P);

            var fGhormMeleeOnly = new BossFrameIn
            {
                Now = 10f, Spec = ghormSpec, MeX = 3.2f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = false, HasMelee = true, BossEnraged = true,
                HasAimPoint = true, AimX = 0f, AimY = 0f, AimLineOpen = true,
                MeleeEffDps = 300f, RangedEffDps = 0f,
            };
            var oGhormMeleeOnly = AICombatBoss.Step(fGhormMeleeOnly, OpenGround(3.2f, 0f), new BossMemory(), P);

            Program.Check(o125.Action == BossAction.OrbitAttack && !o125.UseRanged
                && o124.Action == BossAction.OrbitAttack && o124.UseRanged
                && oGhormRanged.Action == BossAction.OrbitAttack && oGhormRanged.UseRanged
                && oGhormMeleeOnly.Action == BossAction.OrbitAttack && !oGhormMeleeOnly.UseRanged && oGhormMeleeOnly.WantAttack,
                $"BOS42. 1.25x boundary and multi-segment ranged primary (125={!o125.UseRanged}, 124={o124.UseRanged}, ghormBoth={oGhormRanged.UseRanged}, ghormMeleeOnly={!oGhormMeleeOnly.UseRanged}/{oGhormMeleeOnly.WantAttack})");
        }

        // 43. Hybrid immediate switch (InAir / Mortar / damage floor surround) and preserve weapon mode during EvadeHazard/EvadeAndHeal
        {
            // (1) Slime InAir -> immediate ranged hybrid shot
            var fAir = new BossFrameIn
            {
                Now = 10f, Spec = slimeSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                SlimePhase = BossSlimePhase.InAir, MeleeEffDps = 200f, RangedEffDps = 100f,
            };
            var oAir = AICombatBoss.Step(fAir, OpenGround(6f, 0f), new BossMemory(), P);

            // (2) HiveMother MortarActive -> immediate ranged hybrid shot
            var fMortar = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 7f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 12f,
                BossMortarActive = true, MeleeEffDps = 200f, RangedEffDps = 100f,
            };
            var oMortar = AICombatBoss.Step(fMortar, OpenGround(7f, 0f), new BossMemory(), P);

            // (3) Damage floor surrounding boss while AI stands clean -> immediate ranged hybrid shot
            var gSurround = new CombatGround(7);
            gSurround.Build(6f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx <= 4);
            var fFloor = fMortar; fFloor.MeX = 6f; fFloor.BossMortarActive = false;
            var oFloor = AICombatBoss.Step(fFloor, gSurround, new BossMemory(), P);

            // (4) EvadeHazard / EvadeAndHeal preserves LastWeaponRanged (both ranged and melee cases)
            var mKeepR = new BossMemory();
            AICombatBoss.Step(fAir, OpenGround(6f, 0f), mKeepR, P); // sets LastWeaponRanged = true
            var fEvR = fAir; fEvR.Now = 10.1f; fEvR.Hazards = new[] { BossHazard.Circle(6f, 0f, 2f) }; fEvR.HazardCount = 1;
            var oEvR = AICombatBoss.Step(fEvR, OpenGround(6f, 0f), mKeepR, P);
            var fHealR = fAir; fHealR.Now = 10.2f; fHealR.WantEatNow = true;
            var oHealR = AICombatBoss.Step(fHealR, OpenGround(6f, 0f), mKeepR, P);

            var mKeepM = new BossMemory();
            var fSafeM = fAir; fSafeM.SlimePhase = BossSlimePhase.IdleAfterLanding;
            AICombatBoss.Step(fSafeM, OpenGround(6f, 0f), mKeepM, P); // sets LastWeaponRanged = false
            var fEvM = fSafeM; fEvM.Now = 10.1f; fEvM.Hazards = new[] { BossHazard.Circle(6f, 0f, 2f) }; fEvM.HazardCount = 1;
            var oEvM = AICombatBoss.Step(fEvM, OpenGround(6f, 0f), mKeepM, P);
            var fHealM = fSafeM; fHealM.Now = 10.2f; fHealM.WantEatNow = true;
            var oHealM = AICombatBoss.Step(fHealM, OpenGround(6f, 0f), mKeepM, P);

            Program.Check(oAir.Action == BossAction.OrbitAttack && oAir.UseRanged && oAir.WantAttack
                && oMortar.Action == BossAction.OrbitAttack && oMortar.UseRanged && oMortar.WantAttack
                && oFloor.Action == BossAction.OrbitAttack && oFloor.UseRanged && oFloor.WantAttack
                && oEvR.Action == BossAction.EvadeHazard && oEvR.UseRanged
                && oHealR.Action == BossAction.EvadeAndHeal && oHealR.UseRanged
                && oEvM.Action == BossAction.EvadeHazard && !oEvM.UseRanged
                && oHealM.Action == BossAction.EvadeAndHeal && !oHealM.UseRanged,
                $"BOS43. hybrid switch and evade/heal mode preserve (air={oAir.UseRanged}/{oAir.WantAttack}, mortar={oMortar.UseRanged}/{oMortar.WantAttack}, floor={oFloor.UseRanged}/{oFloor.WantAttack}, evR={oEvR.UseRanged}, healR={oHealR.UseRanged}, evM={!oEvM.UseRanged}, healM={!oHealM.UseRanged})");
        }

        // 44. Weapon mode hysteresis (1.2s non-urgent hold) and urgent bypass (0.1s)
        {
            var g = OpenGround(6f, 0f);
            var m = new BossMemory();
            var f = new BossFrameIn
            {
                Now = 10.0f, Spec = slimeSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                SlimePhase = BossSlimePhase.IdleAfterLanding, MeleeEffDps = 200f, RangedEffDps = 100f,
            };
            var o0 = AICombatBoss.Step(f, g, m, P); // melee
            f.Now = 10.1f; f.SlimePhase = BossSlimePhase.InAir;
            var oUrgAir = AICombatBoss.Step(f, g, m, P); // urgent -> ranged after 0.1s
            f.Now = 10.6f; f.SlimePhase = BossSlimePhase.IdleAfterLanding;
            var oHold = AICombatBoss.Step(f, g, m, P); // non-urgent (<1.2s) -> holds ranged
            f.Now = 11.4f;
            var oBack = AICombatBoss.Step(f, g, m, P); // >=1.2s -> returns to melee

            // Damage floor transition is non-urgent: holds melee at dt=0.1s and switches to ranged at dt=1.3s
            var gAcid = new CombatGround(7);
            gAcid.Build(6f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx <= 4);
            f.Now = 11.5f;
            var oFloorHold = AICombatBoss.Step(f, gAcid, m, P);
            f.Now = 12.7f;
            var oFloorSwitch = AICombatBoss.Step(f, gAcid, m, P);

            // Exploder urgent bypass after 0.1s
            var mExp = new BossMemory();
            var fExp = f; fExp.Now = 20.0f;
            AICombatBoss.Step(fExp, g, mExp, P); // melee
            fExp.Now = 20.1f; fExp.HasPriority = true;
            fExp.Priority = new BossPriorityTarget { X = 6f, Y = 4f, Dist = 4f, LineOpen = true, Kind = BossPriorityKind.Exploder, EntityIndex = 9 };
            var oUrgExp = AICombatBoss.Step(fExp, g, mExp, P);

            // Burst fallback urgent bypass after 0.1s
            var mFb = new BossMemory();
            var fFb = f; fFb.Now = 30.0f;
            AICombatBoss.Step(fFb, g, mFb, P); // melee
            fFb.Now = 30.1f; fFb.FrameDamageFrac = 0.40f; fFb.FrameHitCount = 1;
            var oUrgFb = AICombatBoss.Step(fFb, g, mFb, P);

            Program.Check(!o0.UseRanged && oUrgAir.UseRanged && oHold.UseRanged && !oBack.UseRanged
                && !oFloorHold.UseRanged && oFloorSwitch.UseRanged && oUrgExp.UseRanged && oUrgFb.UseRanged,
                $"BOS44. hysteresis 1.2s bidirectional hold (floor) and 0.1s urgent bypass (o0={!o0.UseRanged}, air={oUrgAir.UseRanged}, hold={oHold.UseRanged}, back={!oBack.UseRanged}, floor01={!oFloorHold.UseRanged}, floor13={oFloorSwitch.UseRanged}, exp={oUrgExp.UseRanged}, fb={oUrgFb.UseRanged})");
        }

        // 45. Melee burst 16-bucket tracker (0.25s x 16 = 4.0s) -> 10s ranged fallback, multi-hit frame, ranged ignore, expiry, Reset
        {
            var g = OpenGround(4f, 0f);
            var baseF = new BossFrameIn
            {
                Now = 10.0f, Spec = slimeSpec, MeX = 4f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                SlimePhase = BossSlimePhase.IdleAfterLanding, MeleeEffDps = 200f, RangedEffDps = 100f,
            };

            // (1) Two melee hits summing 0.36 >= 0.35 within 4s -> 10s fallback
            var m1 = new BossMemory();
            var oStart = AICombatBoss.Step(baseF, g, m1, P);
            var fHit1 = baseF; fHit1.Now = 10.5f; fHit1.FrameDamageFrac = 0.20f; fHit1.FrameHitCount = 1;
            var oHit1 = AICombatBoss.Step(fHit1, g, m1, P);
            var fHit2 = baseF; fHit2.Now = 11.0f; fHit2.FrameDamageFrac = 0.16f; fHit2.FrameHitCount = 1;
            var oHit2 = AICombatBoss.Step(fHit2, g, m1, P);
            var fStill = baseF; fStill.Now = 20.9f;
            var oStill = AICombatBoss.Step(fStill, g, m1, P);
            var fExpired = baseF; fExpired.Now = 21.1f;
            var oExpired = AICombatBoss.Step(fExpired, g, m1, P);

            // (2) Single-frame multi-hit (FrameHitCount=3, 0.26 >= 0.25) -> fallback
            var m2 = new BossMemory();
            AICombatBoss.Step(baseF, g, m2, P);
            var fMulti = baseF; fMulti.Now = 10.3f; fMulti.FrameDamageFrac = 0.26f; fMulti.FrameHitCount = 3;
            var oMulti = AICombatBoss.Step(fMulti, g, m2, P);

            // (3) Damage while in ranged mode (after 0.6s grace) does not trigger melee fallback
            var m3 = new BossMemory();
            var fRanged = baseF; fRanged.Now = 10.0f; fRanged.SlimePhase = BossSlimePhase.InAir;
            AICombatBoss.Step(fRanged, g, m3, P);
            fRanged.Now = 11.0f; fRanged.FrameDamageFrac = 0.40f; fRanged.FrameHitCount = 3;
            AICombatBoss.Step(fRanged, g, m3, P);
            bool rangedNoFb = m3.MeleeFallbackUntil < 0f;

            // (4) Reset clears active fallback
            m2.Reset();
            bool resetClears = !AICombatBoss.RecordMeleeDamageAndCheckFallback(m2, 15.0f, 0f, 0);

            Program.Check(!oStart.UseRanged && !oHit1.UseRanged && oHit2.UseRanged && oStill.UseRanged && !oExpired.UseRanged
                && oMulti.UseRanged && rangedNoFb && resetClears,
                $"BOS45. melee burst 16-bucket 10s fallback (hit1={!oHit1.UseRanged}, hit2={oHit2.UseRanged}, still={oStill.UseRanged}, exp={!oExpired.UseRanged}, multi={oMulti.UseRanged}, rangedNoFb={rangedNoFb}, reset={resetClears})");
        }

        // 46. 4-tier priority order, Exploder ranged intercept, no melee rush on blocked priority, 2.5s stall skip, EvadeHazard supremacy
        {
            var pOrb = new BossPriorityTarget { Kind = BossPriorityKind.HealingOrb, IsHealingOrb = true, Dist = 12f, EntityIndex = 5 };
            var pExp = new BossPriorityTarget { Kind = BossPriorityKind.Exploder, Dist = 10f, EntityIndex = 4 };
            var pEgg = new BossPriorityTarget { Kind = BossPriorityKind.SummonEgg, Hp = 500, MaxHp = 500, RemainingHatchSec = 5f, DistToBoss = 4f, Dist = 8f, EntityIndex = 3 };
            var pAddMe = new BossPriorityTarget { Kind = BossPriorityKind.Add, Dist = 6f, TargetsMeOrContact = true, EntityIndex = 2 };
            var pAddFar = new BossPriorityTarget { Kind = BossPriorityKind.Add, Dist = 3f, TargetsMeOrContact = false, EntityIndex = 1 };
            bool tierOk = AICombatBoss.ComparePriorityCandidate(in pOrb, in pExp) < 0
                && AICombatBoss.ComparePriorityCandidate(in pExp, in pEgg) < 0
                && AICombatBoss.ComparePriorityCandidate(in pEgg, in pAddMe) < 0
                && AICombatBoss.ComparePriorityCandidate(in pAddMe, in pAddFar) < 0;

            var g = OpenGround(6f, 0f);
            // (1) Exploder uses ranged even when melee primary & close
            var fExp = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 12f,
                MeleeEffDps = 220f, RangedEffDps = 100f, HasPriority = true,
                Priority = new BossPriorityTarget { X = 6f, Y = 4f, Dist = 4f, LineOpen = true, Kind = BossPriorityKind.Exploder, EntityIndex = 11 },
            };
            var oExp = AICombatBoss.Step(fExp, g, new BossMemory(), P);

            // (2) No melee rush on LineOpen=false priority target; within shootMax orbits to open LOS with non-zero movement
            var mNoRush = new BossMemory();
            var fNoRush = fExp; fNoRush.MeleeEffDps = 100f; fNoRush.RangedEffDps = 100f;
            fNoRush.Priority = new BossPriorityTarget { X = 6f, Y = 5f, Dist = 5.0f, LineOpen = false, Kind = BossPriorityKind.Add, EntityIndex = 42 };
            var oNoRush = AICombatBoss.Step(fNoRush, g, mNoRush, P);
            bool inRangeStrafeOk = oNoRush.Action == BossAction.AttackPriority && oNoRush.UseRanged && !oNoRush.WantAttack && Len(oNoRush.MoveX, oNoRush.MoveY) > 0.1f;

            // (3) 4-slot priority stall tracking via actualAttack: two blocked targets (42 & 43) skipped simultaneously for 4.0s without overwriting
            AICombatBoss.UpdatePriorityStall(mNoRush, 42, 5.0f, actualAttack: false, 10.0f);
            AICombatBoss.UpdatePriorityStall(mNoRush, 42, 5.0f, actualAttack: false, 12.0f);
            bool notYetSkip = !AICombatBoss.IsPrioritySkipped(mNoRush, 42, 12.0f);
            bool trig42 = AICombatBoss.UpdatePriorityStall(mNoRush, 42, 5.0f, actualAttack: false, 12.6f);
            AICombatBoss.UpdatePriorityStall(mNoRush, 43, 6.0f, actualAttack: false, 13.0f);
            bool trig43 = AICombatBoss.UpdatePriorityStall(mNoRush, 43, 6.0f, actualAttack: false, 15.6f);
            bool bothSkipped = trig42 && trig43
                && AICombatBoss.IsPrioritySkipped(mNoRush, 42, 16.0f)
                && AICombatBoss.IsPrioritySkipped(mNoRush, 43, 16.0f)
                && !AICombatBoss.IsPrioritySkipped(mNoRush, 42, 16.7f)
                && AICombatBoss.IsPrioritySkipped(mNoRush, 43, 16.7f);

            // (4) EvadeHazard beats HealingOrb priority
            var fEvadeOrb = fExp;
            fEvadeOrb.Priority = new BossPriorityTarget { X = 6f, Y = 4f, Dist = 4f, IsHealingOrb = true, LineOpen = true, Kind = BossPriorityKind.HealingOrb, EntityIndex = 12 };
            fEvadeOrb.Hazards = new[] { BossHazard.Circle(6f, 0f, 2f) }; fEvadeOrb.HazardCount = 1;
            var oEvadeOrb = AICombatBoss.Step(fEvadeOrb, g, new BossMemory(), P);

            Program.Check(tierOk
                && oExp.Action == BossAction.AttackPriority && oExp.UseRanged && oExp.WantAttack
                && inRangeStrafeOk
                && notYetSkip && bothSkipped
                && oEvadeOrb.Action == BossAction.EvadeHazard,
                $"BOS46. 4-tier priority, exploder ranged, in-range LOS strafe, 4-slot stall skip, evade supremacy (tier={tierOk}, exp={oExp.UseRanged}/{oExp.WantAttack}, strafe={inRangeStrafeOk} len={Len(oNoRush.MoveX, oNoRush.MoveY):F2}, skip={notYetSkip}/{bothSkipped}, evade={oEvadeOrb.Action})");
        }

        // 47. Larva egg state 7 invulnerability block, cocoon 3s/empty shell rules, and exploder state 2 filter
        {
            float e0 = AICombatBoss.ComputeLarvaEggRemainingSeconds(0, 0f, 0.3f);
            float e1 = AICombatBoss.ComputeLarvaEggRemainingSeconds(1, 0.2f, 0.3f);
            float e2 = AICombatBoss.ComputeLarvaEggRemainingSeconds(2, 1.5f, 0.3f);
            float e3 = AICombatBoss.ComputeLarvaEggRemainingSeconds(3, 0.2f, 0.3f);
            float e4 = AICombatBoss.ComputeLarvaEggRemainingSeconds(4, 1.5f, 0.3f);
            float e5 = AICombatBoss.ComputeLarvaEggRemainingSeconds(5, 0.2f, 0.3f);
            float e6 = AICombatBoss.ComputeLarvaEggRemainingSeconds(6, 1.5f, 0.3f);
            float e7 = AICombatBoss.ComputeLarvaEggRemainingSeconds(7, 0.5f, 0.3f);
            float e8 = AICombatBoss.ComputeLarvaEggRemainingSeconds(8, 0.5f, 0.3f);
            bool eggOk = Math.Abs(e0 - 6.9f) < 1e-4f
                && e0 > e1 && e1 > e2 && e2 > e3 && e3 > e4 && e4 > e5 && e5 > e6 && e6 > 0f
                && e7 < 0f && e8 < 0f && AICombatBoss.ComputeLarvaEggRemainingSeconds(-1, 0f, 0.3f) < 0f;

            bool cocoonStateOk = AICombatBoss.IsActiveCocoonSummon(0, 0)
                && AICombatBoss.IsActiveCocoonSummon(1, 0)
                && !AICombatBoss.IsActiveCocoonSummon(2, 0)
                && !AICombatBoss.IsActiveCocoonSummon(3, 0)
                && !AICombatBoss.IsActiveCocoonSummon(0, 100)
                && !AICombatBoss.IsActiveCocoonSummon(1, 100);

            bool dormantFast = AICombatBoss.CanDestroySummonBeforeHatch(BossPriorityKind.SummonCocoon, 500, -1f, 250f, 1, 5f, false, 10f, 2.5f);
            bool dormantSlow = !AICombatBoss.CanDestroySummonBeforeHatch(BossPriorityKind.SummonCocoon, 500, -1f, 150f, 1, 5f, false, 10f, 2.5f);

            bool expOk = AICombatBoss.IsActiveExploder(true, false, 0)
                && AICombatBoss.IsActiveExploder(false, true, 0)
                && AICombatBoss.IsActiveExploder(false, true, 1)
                && !AICombatBoss.IsActiveExploder(false, true, 2)
                && !AICombatBoss.IsActiveExploder(false, false, 0);

            Program.Check(eggOk && cocoonStateOk && dormantFast && dormantSlow && expOk,
                $"BOS47. egg state 7 block, cocoon rules, exploder state 2 (egg={eggOk} e0={e0:F2} e7={e7:F1}, cocoon={cocoonStateOk}, dormant={dormantFast}/{dormantSlow}, exp={expOk})");
        }

        // 48. Two-stage cooperative focus fire and 6.9s firepower gate on 5-player 4,019 HP egg
        {
            bool soloSkip = !AICombatBoss.CanDestroySummonBeforeHatch(BossPriorityKind.SummonEgg, 4019, 6.9f, 60f, 1, 6f, false, 10f, 2.5f);
            bool partyBreak = AICombatBoss.CanDestroySummonBeforeHatch(BossPriorityKind.SummonEgg, 4019, 6.9f, 250f, 5, 6f, false, 10f, 2.5f);

            // AI-1 and AI-2 see opposite personal distances but converge on the exact same Stage-1 summon target
            var ai1EggA = new BossPriorityTarget { Kind = BossPriorityKind.SummonEgg, Hp = 3000, MaxHp = 4019, RemainingHatchSec = 6.5f, DistToBoss = 8f, Dist = 12f, EntityIndex = 30 };
            var ai1EggB = new BossPriorityTarget { Kind = BossPriorityKind.SummonEgg, Hp = 4019, MaxHp = 4019, RemainingHatchSec = 3.0f, DistToBoss = 2f, Dist = 3f, EntityIndex = 10 };
            var ai1EggC = new BossPriorityTarget { Kind = BossPriorityKind.SummonEgg, Hp = 4019, MaxHp = 4019, RemainingHatchSec = 3.0f, DistToBoss = 2f, Dist = 4f, EntityIndex = 20 };

            var ai2EggA = ai1EggA; ai2EggA.Dist = 4f;
            var ai2EggB = ai1EggB; ai2EggB.Dist = 12f;
            var ai2EggC = ai1EggC; ai2EggC.Dist = 2f;

            bool focusSame = AICombatBoss.CompareSummonFocusOrder(in ai1EggA, in ai1EggB) < 0
                && AICombatBoss.CompareSummonFocusOrder(in ai2EggA, in ai2EggB) < 0
                && AICombatBoss.CompareSummonFocusOrder(in ai1EggB, in ai1EggC) < 0
                && AICombatBoss.CompareSummonFocusOrder(in ai2EggB, in ai2EggC) < 0;

            bool ai1Pass = AICombatBoss.CanDestroySummonBeforeHatch(ai1EggA.Kind, ai1EggA.Hp, ai1EggA.RemainingHatchSec, 250f, 5, ai1EggA.Dist, false, 12f, 2.5f);
            bool weakAiSkip = !AICombatBoss.CanDestroySummonBeforeHatch(ai2EggA.Kind, ai2EggA.Hp, ai2EggA.RemainingHatchSec, 40f, 1, ai2EggA.Dist, false, 12f, 2.5f);

            Program.Check(soloSkip && partyBreak && focusSame && ai1Pass && weakAiSkip,
                $"BOS48. two-stage cooperative focus and 6.9s firepower gate (soloSkip={soloSkip}, partyBreak={partyBreak}, focusSame={focusSame}, ai1={ai1Pass}, weakSkip={weakAiSkip})");
        }

        // 49. Melee-primary summon melee destruction on clean floor vs ranged fallback on blocked floor or >7 tiles
        {
            var gClean = OpenGround(0f, 0f);
            var fEgg4 = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 0f, MeY = 0f, BossX = -8f, BossY = 0f, ArenaX = -8f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 12f,
                MeleeEffDps = 220f, RangedEffDps = 100f, HasPriority = true,
                Priority = new BossPriorityTarget { X = 4f, Y = 0f, Dist = 4f, LineOpen = true, Kind = BossPriorityKind.SummonEgg, Hp = 1000, MaxHp = 1000, RemainingHatchSec = 6f, DistToBoss = 12f, EntityIndex = 51 },
            };
            var oClean = AICombatBoss.Step(fEgg4, gClean, new BossMemory(), P);

            var gBlocked = new CombatGround(7);
            gBlocked.Build(0f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx >= 1);
            var oBlocked = AICombatBoss.Step(fEgg4, gBlocked, new BossMemory(), P);

            var fEgg9 = fEgg4;
            fEgg9.Priority.X = 9f; fEgg9.Priority.Dist = 9f;
            var oFar = AICombatBoss.Step(fEgg9, gClean, new BossMemory(), P);

            Program.Check(oClean.Action == BossAction.AttackPriority && !oClean.UseRanged
                && oBlocked.Action == BossAction.AttackPriority && oBlocked.UseRanged && oBlocked.WantAttack
                && oFar.Action == BossAction.AttackPriority && oFar.UseRanged && oFar.WantAttack,
                $"BOS49. melee-primary summon clean/blocked/far (clean={!oClean.UseRanged}, blocked={oBlocked.UseRanged}/{oBlocked.WantAttack}, far={oFar.UseRanged}/{oFar.WantAttack})");
        }

        // 50. Zero-allocation check across hybrid switching, 16-bucket damage tracking, priority stall, and summon helpers
        {
            var m50 = new BossMemory();
            var g50 = new CombatGround(7);
            g50.Build(6f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx <= 2);
            var fM = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 12f,
                MeleeEffDps = 220f, RangedEffDps = 100f, FrameDamageFrac = 0.05f, FrameHitCount = 2,
            };
            var fH = fM; fH.Now = 10.2f; fH.BossMortarActive = true;
            var fP = fM; fP.Now = 10.4f; fP.HasPriority = true;
            fP.Priority = new BossPriorityTarget { X = 6f, Y = 8f, Dist = 8f, LineOpen = false, Kind = BossPriorityKind.Exploder, EntityIndex = 99 };
            var sA = new BossPriorityTarget { Kind = BossPriorityKind.SummonEgg, Hp = 2000, MaxHp = 4019, RemainingHatchSec = 5f, DistToBoss = 4f, EntityIndex = 10 };
            var sB = new BossPriorityTarget { Kind = BossPriorityKind.SummonCocoon, Hp = 4019, MaxHp = 4019, RemainingHatchSec = 2f, DistToBoss = 3f, EntityIndex = 11 };

            // Warmup
            AICombatBoss.Step(in fM, g50, m50, P);
            AICombatBoss.Step(in fH, g50, m50, P);
            AICombatBoss.Step(in fP, g50, m50, P);
            AICombatBoss.CompareSummonFocusOrder(in sA, in sB);
            AICombatBoss.ComparePriorityCandidate(in sA, in sB);
            AICombatBoss.CanDestroySummonBeforeHatch(sA.Kind, sA.Hp, sA.RemainingHatchSec, 250f, 5, 6f, false, 12f, 2.5f);
            AICombatBoss.IsMeleeApproachBlockedByDamageFloor(in fM, g50, 0f, 0f, 3.5f);
            AICombatBoss.ComputeWeightedBossPath(in fM, g50, m50, 0, BossPathGoal.MeleeTarget, 0f, 0f, 3.5f, false);
            AICombatBoss.CheckStall(10.5f, 6f, hiveSpec.SafeRadius, false, false, false, false, false, m50, out _, out _);
            AICombatBoss.UpdateOwnAttackProgress(m50, 10.5f, 0.25f, 6f, false);
            AICombatBoss.EvaluateTacticTrigger(m50, 10.5f, 6f, hiveSpec.SafeRadius, 6f, 12f);
            AICombatBoss.UpdatePriorityStall(m50, 99, 8f, false, 10.4f);
            AICombatBoss.AddPrioritySkip(m50, 99, 14.4f);
            AICombatBoss.IsPrioritySkipped(m50, 99, 10.4f);
            AICombatBoss.ClearPriorityStall(m50);
            m50.Reset();

            long b0 = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 20; k++)
            {
                fM.Now = 10f + k * 0.25f;
                fH.Now = fM.Now + 0.1f;
                fP.Now = fM.Now + 0.2f;
                AICombatBoss.Step(in fM, g50, m50, P);
                AICombatBoss.Step(in fH, g50, m50, P);
                AICombatBoss.Step(in fP, g50, m50, P);
                AICombatBoss.CompareSummonFocusOrder(in sA, in sB);
                AICombatBoss.ComparePriorityCandidate(in sA, in sB);
                AICombatBoss.CanDestroySummonBeforeHatch(sA.Kind, sA.Hp, sA.RemainingHatchSec, 250f, 5, 6f, false, 12f, 2.5f);
                AICombatBoss.IsMeleeApproachBlockedByDamageFloor(in fM, g50, 0f, 0f, 3.5f);
                var p50 = AICombatBoss.ComputeWeightedBossPath(in fM, g50, m50, 0, BossPathGoal.MeleeTarget, 0f, 0f, 3.5f, false);
                AICombatBoss.CheckStall(fM.Now, 6f, hiveSpec.SafeRadius, false, false, false, false, false, m50, out _, out _);
                AICombatBoss.UpdateOwnAttackProgress(m50, fM.Now, 0.25f, 6f, false);
                AICombatBoss.EvaluateTacticTrigger(m50, fM.Now, 6f, hiveSpec.SafeRadius, 6f, 12f);
                AICombatBossTactic.PickFallbackBlock(BossTacticTrigger.CombatStall, 0x3F, BossPriorityKind.None, 0, true, 6f, 12f, true, in p50, false);
                AICombatBoss.UpdatePriorityStall(m50, 99, 8f, false, fP.Now);
                AICombatBoss.IsPrioritySkipped(m50, 99, fP.Now);
            }
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            Program.Check(b1 - b0 == 0,
                $"BOS50. weighted Dijkstra, hybrid, burst buckets, stall, tactic helpers allocate 0 bytes (alloc={b1 - b0}B)");
        }

        // 51. Single-pass weighted Dijkstra: dry 4-tile detour vs 1-tile acid, 7-tile detour -> acid breach, boss hazard block, out-of-range boss & priority entry
        {
            // (1) Dry 4-tile extra detour (6 dry steps = cost 6) beats 1-tile acid straight (cost 7)
            var gDetour4 = new CombatGround(7);
            gDetour4.Build(0f, 0f, 0f,
                (tx, ty) =>
                {
                    if ((tx == 0 && ty == 0) || (tx == -1 && ty == 0) || (tx == -2 && ty == 0)) return CombatGround.Open;
                    if ((tx == 0 && (ty == 1 || ty == 2)) || (tx == -1 && ty == 2) || (tx == -2 && (ty == 1 || ty == 2))) return CombatGround.Open;
                    return CombatGround.Tile;
                },
                null, null,
                (tx, ty) => tx == -1 && ty == 0);
            var f51 = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 0f, MeY = 0f, BossX = -2f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasMelee = true, HasRanged = false, BossLineOpen = true, ShootMax = 10f,
            };
            var pDry4 = AICombatBoss.ComputeWeightedBossPath(in f51, gDetour4, new BossMemory(), 0, BossPathGoal.MeleeTarget, -2f, 0f, 0.5f, false);
            bool dry4Ok = pDry4.Found && pDry4.MinDamageTiles == 0 && pDry4.FirstMoveY > 0.5f && !pDry4.NextStepDamage;

            // (2) Dry 7-tile extra detour (10 dry steps = cost 10) loses to 1-tile acid straight (cost 7) -> breach with AllowDamageFloorStep=true
            var gDetour7 = new CombatGround(7);
            gDetour7.Build(0f, 0f, 0f,
                (tx, ty) =>
                {
                    if ((tx == 0 && ty == 0) || (tx == -1 && ty == 0) || (tx == -2 && ty == 0)) return CombatGround.Open;
                    if ((tx == 0 && ty >= 1 && ty <= 4) || (tx == -1 && ty == 4) || (tx == -2 && ty >= 1 && ty <= 4)) return CombatGround.Open;
                    return CombatGround.Tile;
                },
                null, null,
                (tx, ty) => tx == -1 && ty == 0);
            var pAcid7 = AICombatBoss.ComputeWeightedBossPath(in f51, gDetour7, new BossMemory(), 0, BossPathGoal.MeleeTarget, -2f, 0f, 0.5f, false);
            var f51Step = f51;
            f51Step.BossX = -5f;
            var gStepAcid = new CombatGround(7);
            gStepAcid.Build(0f, 0f, 0f,
                (tx, ty) =>
                {
                    if (ty == 0 && tx <= 0 && tx >= -5) return CombatGround.Open;
                    if ((tx == 0 && ty >= 1 && ty <= 5) || (ty == 5 && tx <= 0 && tx >= -2) || (tx == -2 && ty >= 1 && ty <= 5)) return CombatGround.Open;
                    return CombatGround.Tile;
                },
                null, null,
                (tx, ty) => tx == -1 && ty == 0);
            var oAcidStep = AICombatBoss.Step(f51Step, gStepAcid, new BossMemory(), P);
            bool acid7Ok = pAcid7.Found && pAcid7.MinDamageTiles == 1 && pAcid7.FirstMoveX < -0.5f && pAcid7.NextStepDamage
                && oAcidStep.AllowDamageFloorStep && oAcidStep.MoveX < -0.5f;

            // (3) Boss lethal hazard at integer tile (-1, 0) is completely avoided
            var gOpen0 = OpenGround(0f, 0f);
            var hazLethal = new[] { BossHazard.Circle(-1f, 0f, 0.8f, isNonBossTell: false) };
            var fHaz51 = f51; fHaz51.Hazards = hazLethal; fHaz51.HazardCount = 1;
            var pHaz = AICombatBoss.ComputeWeightedBossPath(in fHaz51, gOpen0, new BossMemory(), 1, BossPathGoal.MeleeTarget, -3f, 0f, 0.5f, false);
            bool hazAvoidOk = pHaz.Found && Math.Abs(pHaz.FirstMoveY) > 0.35f;

            // (4) Out-of-range ranged boss (even with BossLineOpen=true) and out-of-range priority target use weighted Dijkstra around wall
            var gOutWall = new CombatGround(7);
            gOutWall.Build(13f, 0f, 0f, (tx, ty) => (tx == 12 && ty >= -1 && ty <= 1) ? CombatGround.Tile : CombatGround.Open);
            var fOutBoss = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 13f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = false, BossLineOpen = true, ShootMax = 10f,
            };
            var oOutBoss = AICombatBoss.Step(fOutBoss, gOutWall, new BossMemory(), P);
            var fOutPrio = fOutBoss;
            fOutPrio.HasPriority = true;
            fOutPrio.Priority = new BossPriorityTarget { X = 0f, Y = 0f, Dist = 13f, LineOpen = true, Kind = BossPriorityKind.Add, EntityIndex = 77 };
            var oOutPrio = AICombatBoss.Step(fOutPrio, gOutWall, new BossMemory(), P);
            bool outRangeOk = oOutBoss.IsLocalDetour && Math.Abs(oOutBoss.MoveY) > 0.35f
                && oOutPrio.Action == BossAction.AttackPriority && oOutPrio.IsLocalDetour && Math.Abs(oOutPrio.MoveY) > 0.35f;

            Program.Check(dry4Ok && acid7Ok && hazAvoidOk && outRangeOk,
                $"BOS51. weighted Dijkstra dry4/acid7/hazard/out-of-range (dry4={dry4Ok}, acid7={acid7Ok}, haz={hazAvoidOk}, outRange={outRangeOk})");
        }

        // 52. 1228-S4 root fix: out-of-grid +-7 no collapse, ShouldUseMeleeForPriority 6.5/7.5 hysteresis, first-tick EvadeHazard melee mode
        {
            // (1) Target at d=14 (outside +-7 CombatGround and shootMax=10) does NOT collapse IsMeleeApproachBlockedByDamageFloor
            var gFar = new CombatGround(7);
            gFar.Build(14f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx <= 12);
            var fFar = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 14f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                MeleeEffDps = 220f, RangedEffDps = 100f,
            };
            bool outOfGridNotBlocked = !AICombatBoss.IsMeleeApproachBlockedByDamageFloor(in fFar, gFar, 0f, 0f, 3.65f);
            var oFarStep = AICombatBoss.Step(fFar, gFar, new BossMemory(), P);
            bool farStepKeepsMelee = !oFarStep.UseRanged;

            // (2) ShouldUseMeleeForPriority 6.5 / 7.5 distance hysteresis
            var gOpen = OpenGround(0f, 0f);
            var fPrioH = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 0f, MeY = 0f, BossX = -8f, BossY = 0f, ArenaX = -8f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                MeleeEffDps = 220f, RangedEffDps = 100f,
            };
            var mRanged = new BossMemory { HasLastWeaponMode = true, LastWeaponRanged = true, LastWeaponSwitchAt = 5f };
            bool r70False = !AICombatBoss.ShouldUseMeleeForPriority(in fPrioH, gOpen, mRanged, 0, 7.0f, 0f, 7.0f, 1.65f, true, false, false, 10f, out _);
            bool r62True = AICombatBoss.ShouldUseMeleeForPriority(in fPrioH, gOpen, mRanged, 0, 6.2f, 0f, 6.2f, 1.65f, true, false, false, 10f, out _);
            var mMelee = new BossMemory { HasLastWeaponMode = true, LastWeaponRanged = false, LastWeaponSwitchAt = 5f };
            bool m72True = AICombatBoss.ShouldUseMeleeForPriority(in fPrioH, gOpen, mMelee, 0, 7.2f, 0f, 7.2f, 1.65f, true, false, false, 10f, out _);
            bool m78False = !AICombatBoss.ShouldUseMeleeForPriority(in fPrioH, gOpen, mMelee, 0, 7.8f, 0f, 7.8f, 1.65f, true, false, false, 10f, out _);
            var fPrioUnsafe = fPrioH; fPrioUnsafe.ActiveBlock = BossTacticBlock.MeleePath;
            bool unsafeMeleePrioFalse = !AICombatBoss.ShouldUseMeleeForPriority(in fPrioUnsafe, gOpen, mMelee, 0, 4.0f, 0f, 4.0f, 1.65f, true, false, false, 10f, out _, safeMeleeWindow: false);

            // (3) First tick EvadeHazard records melee primary initial mode (UseRanged == false)
            var mFirst = new BossMemory();
            var fFirstEv = fPrioH;
            fFirstEv.Hazards = new[] { BossHazard.Circle(0f, 0f, 2f) };
            fFirstEv.HazardCount = 1;
            var oFirstEv = AICombatBoss.Step(fFirstEv, gOpen, mFirst, P);
            bool firstTickMeleeOk = oFirstEv.Action == BossAction.EvadeHazard && !oFirstEv.UseRanged && mFirst.HasLastWeaponMode && !mFirst.LastWeaponRanged;

            Program.Check(outOfGridNotBlocked && farStepKeepsMelee && r70False && r62True && m72True && m78False && unsafeMeleePrioFalse && firstTickMeleeOk,
                $"BOS52. out-of-grid fix, 6.5/7.5 priority hysteresis, safeMeleeWindow guard, first-tick melee mode (outGrid={outOfGridNotBlocked}/{farStepKeepsMelee}, hys={r70False}/{r62True}/{m72True}/{m78False}, unsafePrio={unsafeMeleePrioFalse}, firstEv={firstTickMeleeOk})");
        }

        // 53. Hard vs soft hazard separation, 1.2s damage floor stay cap, 0.45s exit cooldown 2x cost, hard evade yields without clearing block
        {
            var gAcidHalf = new CombatGround(7);
            gAcidHalf.Build(0f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx <= 0);
            var m53 = new BossMemory { DamageFloorTraverseUntil = 15.0f };
            var f53 = new BossFrameIn
            {
                Now = 10.0f, Spec = hiveSpec, MeX = 0f, MeY = 0f, BossX = -6f, BossY = 0f, ArenaX = -6f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                MeleeEffDps = 220f, RangedEffDps = 100f,
            };
            // (1) Standing on acid during traverse grace: at 0.0s and 0.5s (<1.2s) does NOT trigger soft EvadeHazard
            var oAt0 = AICombatBoss.Step(f53, gAcidHalf, m53, P);
            f53.Now = 10.5f;
            var oAt05 = AICombatBoss.Step(f53, gAcidHalf, m53, P);
            bool stayUnderCapOk = oAt0.Action != BossAction.EvadeHazard && oAt05.Action != BossAction.EvadeHazard;

            // (2) Continuous stay 1.3s (>=1.2s) forces soft EvadeHazard (IsHardHazardEvade == false); 4 consecutive soft-evade ticks count as 1 entry
            f53.Now = 11.3f;
            var oAt13 = AICombatBoss.Step(f53, gAcidHalf, m53, P);
            f53.Now = 11.4f; AICombatBoss.Step(f53, gAcidHalf, m53, P);
            f53.Now = 11.5f; AICombatBoss.Step(f53, gAcidHalf, m53, P);
            f53.Now = 11.6f; AICombatBoss.Step(f53, gAcidHalf, m53, P);
            bool forcedSoftEvadeOk = oAt13.Action == BossAction.EvadeHazard && !oAt13.IsHardHazardEvade
                && m53.DamageFloorExitCooldownUntil > 12.0f && AICombatBoss.CountRecentDmgEvades(m53, 11.6f) == 1;
            // True->false damage-floor exit transition after breach arms 0.45s exit cooldown
            var mExit = new BossMemory { DamageFloorTraverseUntil = 25f };
            var fExitOn = f53; fExitOn.Now = 20.0f; fExitOn.MeX = 0f;
            AICombatBoss.Step(fExitOn, gAcidHalf, mExit, P);
            var fExitOff = f53; fExitOff.Now = 20.2f; fExitOff.MeX = 1.2f;
            AICombatBoss.Step(fExitOff, gAcidHalf, mExit, P);
            bool exitTransitionCdOk = mExit.DamageFloorExitCooldownUntil >= 20.6f;
            var gCd = new CombatGround(7);
            gCd.Build(0f, 0f, 0f,
                (tx, ty) =>
                {
                    if ((tx == 0 && ty == 0) || (tx == -1 && ty == 0) || (tx == -2 && ty == 0)) return CombatGround.Open;
                    if ((tx == 0 && ty >= 1 && ty <= 4) || (tx == -1 && ty == 4) || (tx == -2 && ty >= 1 && ty <= 4)) return CombatGround.Open;
                    return CombatGround.Tile;
                },
                null, null,
                (tx, ty) => tx == -1 && ty == 0);
            var fCd = f53; fCd.Now = 11.8f; // inside 0.45s cooldown: acid cost=12 > 10 dry steps!
            var pCd = AICombatBoss.ComputeWeightedBossPath(in fCd, gCd, m53, 0, BossPathGoal.MeleeTarget, -2f, 0f, 0.5f, false);
            bool cooldownCost2xOk = pCd.Found && pCd.MinDamageTiles == 0 && pCd.FirstMoveY > 0.5f && exitTransitionCdOk;

            // (3) Add tell triggers EvadeHazard with IsHardHazardEvade == false
            var gOpen = OpenGround(0f, 0f);
            var fAdd = f53; fAdd.Now = 20f; fAdd.Hazards = new[] { BossHazard.Circle(0f, 0f, 2f, isNonBossTell: true) }; fAdd.HazardCount = 1;
            var oAdd = AICombatBoss.Step(fAdd, gOpen, new BossMemory(), P);
            bool addSoftOk = oAdd.Action == BossAction.EvadeHazard && !oAdd.IsHardHazardEvade;

            // (4) Boss lethal hazard immediately triggers IsHardHazardEvade == true even during active BreachFloor block, without clearing ActiveTactic
            var mHard = new BossMemory
            {
                ActiveTactic = new BossTacticOverride { Block = BossTacticBlock.BreachFloor, StartedAt = 19f, Until = 25f, FromBridge = true, AskId = 3 },
            };
            var fHard = f53; fHard.Now = 20f; fHard.ActiveBlock = BossTacticBlock.BreachFloor;
            fHard.Hazards = new[] { BossHazard.Circle(0f, 0f, 2f, isNonBossTell: false) }; fHard.HazardCount = 1;
            var oHard = AICombatBoss.Step(fHard, gOpen, mHard, P);
            bool hardBossOk = oHard.Action == BossAction.EvadeHazard && oHard.IsHardHazardEvade
                && mHard.ActiveTactic.Block == BossTacticBlock.BreachFloor && mHard.ActiveTactic.IsActive(20f);

            Program.Check(stayUnderCapOk && forcedSoftEvadeOk && cooldownCost2xOk && addSoftOk && hardBossOk,
                $"BOS53. hard/soft hazard split, 1.2s cap, 0.45s 2x cooldown, hard yield keeps block (underCap={stayUnderCapOk}, softEv={forcedSoftEvadeOk}, cd2x={cooldownCost2xOk}, addSoft={addSoftOk}, hardBoss={hardBossOk})");
        }

        // 54. ComputeProactiveEnterRadius (Slime=11, Hive=11, Malugaz=8), CheckStall pauseTimers, OwnNoAttackElapsed independent triggers
        {
            float rSlime = AICombatBoss.ComputeProactiveEnterRadius(in slimeSpec, 10f);
            float rHive = AICombatBoss.ComputeProactiveEnterRadius(in hiveSpec, 10f);
            float rMalugaz = AICombatBoss.ComputeProactiveEnterRadius(in malugazSpec, 10f);
            bool radiusOk = Math.Abs(rSlime - 11.0f) < 1e-4f && Math.Abs(rHive - 11.0f) < 1e-4f && Math.Abs(rMalugaz - 8.0f) < 1e-4f;

            // pauseTimers pauses OutsideApproach & InsideNoProgress while AllWaysBlocked still fires
            var mPause = new BossMemory();
            AICombatBoss.CheckStall(10f, 18f, malugazSpec.SafeRadius, false, false, false, true, false, mPause, out _, out _);
            bool outAt12 = AICombatBoss.CheckStall(12f, 18f, malugazSpec.SafeRadius, false, false, false, true, false, mPause, out _, out _);
            bool outPausedAt20 = AICombatBoss.CheckStall(20f, 18f, malugazSpec.SafeRadius, false, false, false, true, true, mPause, out _, out _);
            bool outAt225 = AICombatBoss.CheckStall(22.5f, 18f, malugazSpec.SafeRadius, false, false, false, true, false, mPause, out var kOutP, out _);

            var mAllBlk = new BossMemory();
            AICombatBoss.CheckStall(10f, 5f, malugazSpec.SafeRadius, true, false, false, true, true, mAllBlk, out _, out _);
            bool blkEvenPaused = AICombatBoss.CheckStall(13.2f, 5f, malugazSpec.SafeRadius, true, false, false, true, true, mAllBlk, out var kBlkP, out _);

            // Fallback blocks NEVER pause CheckStall -> 8s InsideNoProgress still fires; remote pause applies at most once per no-attack streak
            var mCap = new BossMemory();
            mCap.ActiveTactic = new BossTacticOverride { Block = BossTacticBlock.BreachFloor, StartedAt = 10f, Until = 20f, FromBridge = false, AskId = 0 };
            bool fbNoPause = !AICombatBoss.ShouldPauseStallTimers(mCap, false, 0, 12f);
            AICombatBoss.CheckStall(10f, 5f, hiveSpec.SafeRadius, false, false, false, true, AICombatBoss.ShouldPauseStallTimers(mCap, false, 0, 10f), mCap, out _, out _);
            bool inside8sUnderFb = AICombatBoss.CheckStall(18.5f, 5f, hiveSpec.SafeRadius, false, false, false, true, AICombatBoss.ShouldPauseStallTimers(mCap, false, 0, 18.5f), mCap, out var kCapFb, out _)
                && kCapFb == BossStallKind.InsideNoProgress;
            var mOnce = new BossMemory();
            bool r1Pending = AICombatBoss.ShouldPauseStallTimers(mOnce, true, 1, 10f);
            mOnce.ActiveTactic = new BossTacticOverride { Block = BossTacticBlock.BreachFloor, StartedAt = 11f, Until = 17f, FromBridge = true, AskId = 1 };
            bool r1Block = AICombatBoss.ShouldPauseStallTimers(mOnce, false, 0, 12f);
            mOnce.ActiveTactic = default;
            bool r2Blocked = !AICombatBoss.ShouldPauseStallTimers(mOnce, true, 2, 23f);
            mOnce.LastOwnAttackAt = 25f;
            bool r3AfterAtk = AICombatBoss.ShouldPauseStallTimers(mOnce, true, 3, 28f);
            bool stallCapOk = fbNoPause && inside8sUnderFb && r1Pending && r1Block && r2Blocked && r3AfterAtk;

            // Existing InsideNoProgress still resets on hpProgress=true, while OwnNoAttackElapsed tracks personal attack absence independently
            var mOwn = new BossMemory();
            AICombatBoss.UpdateOwnAttackProgress(mOwn, 10f, 0f, 14f, false);
            AICombatBoss.UpdateOwnAttackProgress(mOwn, 12.6f, 2.6f, 14f, false);
            var trigOuter = AICombatBoss.EvaluateTacticTrigger(mOwn, 12.6f, 18f, hiveSpec.SafeRadius, 14f, 10f, rHive, true);
            // Pure melee inside proactive enterR (9 <= 11): NOT outer_stall and GlobalApproach disallowed
            bool meleeInsideNotOuter = !AICombatBoss.IsOutsideProactiveRange(true, 9f, hiveSpec.SafeRadius, rHive, 9f, 3.35f)
                && AICombatBoss.EvaluateTacticTrigger(mOwn, 12.6f, 9f, hiveSpec.SafeRadius, 9f, 3.35f, rHive, true) == BossTacticTrigger.None
                && !AICombatBossTactic.HasBlock(AICombatBossTactic.ComputeAllowedMask(false, false, false, default, false, true, false, true, false, false, false, 0), BossTacticBlock.GlobalApproach);
            // pauseNoAttack stops OwnNoAttackElapsed during !safeMeleeWindow and re-anchors OwnBestGoalDist
            AICombatBoss.UpdateOwnAttackProgress(mOwn, 13.6f, 1.0f, 12f, false, pauseNoAttack: true);
            bool pauseNoAtkOk = Math.Abs(mOwn.OwnNoAttackElapsed - 2.6f) < 1e-3f && Math.Abs(mOwn.OwnBestGoalDist - 12f) < 1e-3f;
            AICombatBoss.UpdateOwnAttackProgress(mOwn, 14.6f, 2.0f, 8f, false); // closed >1.0 tile -> resets OwnNoAttackElapsed!
            var trigReset = AICombatBoss.EvaluateTacticTrigger(mOwn, 14.6f, 8f, hiveSpec.SafeRadius, 8f, 10f, rHive, true);
            AICombatBoss.UpdateOwnAttackProgress(mOwn, 19.2f, 4.6f, 8f, false);
            var trigCombat = AICombatBoss.EvaluateTacticTrigger(mOwn, 19.2f, 8f, hiveSpec.SafeRadius, 8f, 10f, rHive, true);

            // ModeFlap requires >=3s since fight start (or last attack) so first-3s evades never false-fire
            var mEarlyFlap = new BossMemory { FightStartedAt = 10.0f };
            for (int k = 0; k < 4; k++) AICombatBoss.RecordDmgEvade(mEarlyFlap, 10.5f + k * 0.2f);
            bool earlyFlapBlocked = AICombatBoss.EvaluateTacticTrigger(mEarlyFlap, 12.0f, 6f, hiveSpec.SafeRadius, 6f, 10f) == BossTacticTrigger.None;

            var mFlap = new BossMemory { LastOwnAttackAt = 5.0f };
            AICombatBoss.RecordWeaponFlip(mFlap, 9.0f);
            AICombatBoss.RecordWeaponFlip(mFlap, 9.5f);
            AICombatBoss.RecordWeaponFlip(mFlap, 10.0f);
            var trigFlap = AICombatBoss.EvaluateTacticTrigger(mFlap, 10.1f, 6f, hiveSpec.SafeRadius, 6f, 10f);

            Program.Check(radiusOk && !outAt12 && !outPausedAt20 && outAt225 && kOutP == BossStallKind.OutsideApproach
                && blkEvenPaused && kBlkP == BossStallKind.AllWaysBlocked && stallCapOk
                && trigOuter == BossTacticTrigger.OuterStall && meleeInsideNotOuter && pauseNoAtkOk && trigReset == BossTacticTrigger.None
                && trigCombat == BossTacticTrigger.CombatStall && earlyFlapBlocked && trigFlap == BossTacticTrigger.ModeFlap,
                $"BOS54. proactive enter radius, stall pause cap, melee-inside guard, independent triggers (r={rSlime:F1}/{rHive:F1}/{rMalugaz:F1}, cap={stallCapOk}, inMelee={meleeInsideNotOuter}, pauseNoAtk={pauseNoAtkOk}, earlyFlap={earlyFlapBlocked}, trig={trigOuter}/{trigReset}/{trigCombat}/{trigFlap})");
        }

        // 55. 6-block execution: BreachFloor, MeleePath hysteresis compliance, RangedLock dry-floor lock, Retreat, ShouldGiveUp supremacy
        {
            // (1) BreachFloor allows soft damage floor step for melee primary; ranged primary in-range+open-LOS respects RangedMin (no boss-body rush)
            var gAcidRing = new CombatGround(7);
            gAcidRing.Build(0f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx <= -1 && tx >= -2);
            var fBreach = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 0f, MeY = 0f, BossX = -5f, BossY = 0f, ArenaX = -5f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasMelee = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
                MeleeEffDps = 220f, RangedEffDps = 100f, ActiveBlock = BossTacticBlock.BreachFloor,
            };
            var oBreach = AICombatBoss.Step(fBreach, gAcidRing, new BossMemory(), P);
            var fBreachRanged = fBreach;
            fBreachRanged.MeleeEffDps = 80f; fBreachRanged.RangedEffDps = 180f; // aimDist=5 < RangedMin=7.5 -> should step away (+X), NOT rush boss (-X)
            var oBreachRanged = AICombatBoss.Step(fBreachRanged, OpenGround(0f, 0f), new BossMemory(), P);
            bool breachOk = oBreach.Action == BossAction.OrbitAttack && oBreach.AllowDamageFloorStep && oBreach.MoveX < -0.5f
                && oBreachRanged.Action == BossAction.OrbitAttack && oBreachRanged.UseRanged && oBreachRanged.WantAttack
                && !oBreachRanged.IsLocalDetour && oBreachRanged.MoveX > 0.2f;

            // (2) MeleePath obeys 1.2s bidirectional hysteresis (no immediate 0s flip from ranged)
            var mMp = new BossMemory { HasLastWeaponMode = true, LastWeaponRanged = true, LastWeaponSwitchAt = 10.0f };
            var fMp = fBreach; fMp.ActiveBlock = BossTacticBlock.MeleePath; fMp.Now = 10.2f;
            var oMpHold = AICombatBoss.Step(fMp, OpenGround(0f, 0f), mMp, P);
            fMp.Now = 11.4f;
            var oMpSwitch = AICombatBoss.Step(fMp, OpenGround(0f, 0f), mMp, P);
            bool meleePathHysOk = oMpHold.UseRanged && !oMpSwitch.UseRanged;

            // (3) RangedLock stays on dry floor even when surrounded by acid (boss, out-of-range priority, and residual melee hysteresis frame)
            var gSurroundAcid = new CombatGround(7);
            gSurroundAcid.Build(6f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => !(tx == 6 && ty == 0));
            var fRlock = new BossFrameIn
            {
                Now = 10f, Spec = hiveSpec, MeX = 6f, MeY = 0f, BossX = 0f, BossY = 0f, ArenaX = 0f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasMelee = true, HasRanged = true, BossLineOpen = true, ShootMax = 10f,
                MeleeEffDps = 220f, RangedEffDps = 100f, ActiveBlock = BossTacticBlock.RangedLock,
            };
            var oRlock = AICombatBoss.Step(fRlock, gSurroundAcid, new BossMemory(), P);
            var fRlockPrio = fRlock;
            fRlockPrio.HasPriority = true;
            fRlockPrio.Priority = new BossPriorityTarget { X = -6f, Y = 0f, Dist = 12f, LineOpen = true, Kind = BossPriorityKind.Add, EntityIndex = 88 };
            var oRlockPrio = AICombatBoss.Step(fRlockPrio, gSurroundAcid, new BossMemory(), P);
            var mRlockHys = new BossMemory { HasLastWeaponMode = true, LastWeaponRanged = false, LastWeaponSwitchAt = 9.8f };
            var oRlockHys = AICombatBoss.Step(fRlock, gSurroundAcid, mRlockHys, P);
            bool rangedLockDryOk = oRlock.Action == BossAction.OrbitAttack && oRlock.UseRanged && oRlock.WantAttack
                && !oRlock.AllowDamageFloorStep && oRlock.MoveX == 0f && oRlock.MoveY == 0f
                && !oRlockPrio.AllowDamageFloorStep && oRlockPrio.MoveX == 0f && oRlockPrio.MoveY == 0f
                && !oRlockHys.AllowDamageFloorStep && oRlockHys.MoveX == 0f && oRlockHys.MoveY == 0f;

            // (4) RevalidateReplyBlock Retreat contract + ShouldGiveUp supremacy over active blocks
            byte retMask = AICombatBossTactic.Bit(BossTacticBlock.Retreat);
            bool retRevalOk = AICombatBossTactic.RevalidateReplyBlock(BossTacticBlock.Retreat, BossTacticTrigger.CombatStall, retMask, 20f, 15f)
                && !AICombatBossTactic.RevalidateReplyBlock(BossTacticBlock.Retreat, BossTacticTrigger.CombatStall, retMask, 20f, 19.2f);
            var fGiveUp = fBreach; fGiveUp.ConsecutiveDowns = 2;
            var oGiveUp = AICombatBoss.Step(fGiveUp, OpenGround(0f, 0f), new BossMemory(), P);
            bool retreatAndGiveUpOk = retRevalOk && oGiveUp.Action == BossAction.Retreat;

            Program.Check(breachOk && meleePathHysOk && rangedLockDryOk && retreatAndGiveUpOk,
                $"BOS55. 6-block execution (breach={breachOk}, meleeHys={meleePathHysOk}, rlockDry={rangedLockDryOk}, ret/giveUp={retreatAndGiveUpOk})");
        }

        // 56. BossTacticBook, BossTacticJson (downed_allies:null & hold_sec clamp), PickFallbackBlock (no survival Retreat)
        {
            var snapNull = new BossTacticSnapshot
            {
                Member = "claude", World = "0123456789abcdef0123456789abcdef", AskId = 7, FightN = 2, LimitMs = 6000,
                Trigger = BossTacticTrigger.OuterStall, BossName = "LarvaHiveBoss", BossDist = 14.2f, ArenaDist = 15.1f, SafeR = 16f, BossHpPct = 88,
                MeHpPct = 94, Potions = 5, HasMelee = true, HasRanged = true, UsingRanged = true, MeleeDps = 180, RangedDps = 110, ShootMax = 10f,
                Path = new BossPathSummary { Found = true, BestSteps = 6, BestCost = 16, MinDamageTiles = 2, GoalInGrid = false },
                Allies = 4, DownedAlliesObserved = false, DownedAllies = -1, Adds = 3, PrioKind = BossPriorityKind.SummonEgg, PrioDist = 8.4f,
                NoAttackSec = 2.7f, AllowedMask = (byte)(AICombatBossTactic.Bit(BossTacticBlock.GlobalApproach) | AICombatBossTactic.Bit(BossTacticBlock.Retreat)),
            };
            string jsonNull = BossTacticJson.SerializeRequest(in snapNull);
            var snapObs = snapNull; snapObs.DownedAlliesObserved = true; snapObs.DownedAllies = 2;
            string jsonObs = BossTacticJson.SerializeRequest(in snapObs);
            bool jsonReqOk = jsonNull.Contains("\"downed_allies\":null") && jsonNull.Contains("\"allowed_blocks\":[\"global_approach\",\"retreat\"]")
                && jsonObs.Contains("\"downed_allies\":2");

            var repLow = BossTacticJson.ParseReply("{\"ok\":true,\"ask_id\":7,\"fight_n\":2,\"block\":\"breach_floor\",\"hold_sec\":2,\"why\":\"ok\",\"decision\":false}");
            var repHigh = BossTacticJson.ParseReply("{\"ok\":true,\"ask_id\":7,\"fight_n\":2,\"block\":\"ranged_lock\",\"hold_sec\":15,\"why\":\"ok\",\"decision\":true}");
            var repLegacy = BossTacticJson.ParseReply("{\"ok\":true,\"ask_id\":7,\"fight_n\":2,\"block\":\"melee_path\",\"hold_sec\":6,\"why\":\"legacy\"}");
            var repBad = BossTacticJson.ParseReply("{\"ok\":true,\"ask_id\":7,\"fight_n\":2,\"block\":\"unknown_blk\",\"hold_sec\":6}");
            bool jsonRepOk = repLow != null && repLow.Ok && repLow.Block == BossTacticBlock.BreachFloor && repLow.HoldSec == 4 && !repLow.IsDecision
                && repHigh != null && repHigh.Ok && repHigh.Block == BossTacticBlock.RangedLock && repHigh.HoldSec == 8 && repHigh.IsDecision
                && repLegacy != null && repLegacy.Ok && repLegacy.Block == BossTacticBlock.MeleePath && !repLegacy.IsDecision
                && repBad != null && !repBad.Ok && repBad.Error == "parse" && !repBad.IsDecision;

            // Book: 12s send-time cooldown for non-decision (Haiku), 0s cooldown on Accepted decision reply, stale/fail keep cooldown, 6s strict timeout, 409 busy no-backoff, 2 fails -> 60s backoff
            var book = new BossTacticBook();
            byte maskAll = 0x3F;
            int id1 = book.BeginRequest(10f, 1, 100, BossTacticTrigger.CombatStall, maskAll);
            bool cdImmediate = !book.CanAskBridge(10.1f) && !book.CanAskBridge(21.9f);
            var outStale = book.CompleteReply(new BossTacticReply { Ok = true, AskId = id1 + 9, FightN = 1, Block = BossTacticBlock.RangedLock, HoldSec = 6 }, 1, 100, maskAll, 11f, out _, out _, out _);
            // Live currentAllowedMask rejects block no longer allowed without blaming bridge (and keeps cooldown even if IsDecision=true)
            byte maskNoGlobal = (byte)(maskAll & ~AICombatBossTactic.Bit(BossTacticBlock.GlobalApproach));
            var outStaleMask = book.CompleteReply(new BossTacticReply { Ok = true, AskId = id1, FightN = 1, Block = BossTacticBlock.GlobalApproach, HoldSec = 6, IsDecision = true }, 1, 100, maskNoGlobal, 11.2f, out _, out _, out string staleMaskWhy);
            bool liveMaskOk = outStaleMask == BossTacticBook.ReplyOutcome.IgnoredStale && staleMaskWhy == "stale-mask" && book.ConsecutiveFails == 0 && !book.CanAskBridge(11.3f);
            // Accepted decision reply clears cooldown immediately (0s) and permits immediate next request, while non-decision reply preserves 12s cooldown
            bool decisionCooldownOk;
            {
                var bookDec = new BossTacticBook();
                int idD = bookDec.BeginRequest(10f, 1, 100, BossTacticTrigger.CombatStall, maskAll);
                bool pendingBlocked = !bookDec.CanAskBridge(10.1f);
                var od = bookDec.CompleteReply(new BossTacticReply { Ok = true, AskId = idD, FightN = 1, Block = BossTacticBlock.RangedLock, HoldSec = 6, IsDecision = true }, 1, 100, maskAll, 10.3f, out var decBlk, out int decHold, out _);
                bool clearedNow = od == BossTacticBook.ReplyOutcome.Accepted && decBlk == BossTacticBlock.RangedLock && decHold == 6 && bookDec.CanAskBridge(10.3f);
                int idD2 = bookDec.BeginRequest(10.3f, 1, 100, BossTacticTrigger.ModeFlap, maskAll);
                bool secondReqOk = idD2 == idD + 1 && bookDec.HasPending && !bookDec.CanAskBridge(10.4f);

                var bookLlm = new BossTacticBook();
                int idL = bookLlm.BeginRequest(10f, 1, 100, BossTacticTrigger.CombatStall, maskAll);
                var ol = bookLlm.CompleteReply(new BossTacticReply { Ok = true, AskId = idL, FightN = 1, Block = BossTacticBlock.RangedLock, HoldSec = 6, IsDecision = false }, 1, 100, maskAll, 11.0f, out _, out _, out _);
                bool llmKeptCd = ol == BossTacticBook.ReplyOutcome.Accepted && !bookLlm.CanAskBridge(11.0f) && !bookLlm.CanAskBridge(21.9f) && bookLlm.CanAskBridge(22.0f);

                var memFlap = new BossMemory { FightStartedAt = 0f, LastOwnAttackAt = 5f };
                AICombatBoss.RecordWeaponFlip(memFlap, 9.0f);
                AICombatBoss.RecordWeaponFlip(memFlap, 9.5f);
                AICombatBoss.RecordWeaponFlip(memFlap, 9.9f);
                bool flapBefore = AICombatBoss.EvaluateTacticTrigger(memFlap, 10.0f, 6f, 12f, 5f, 10f) == BossTacticTrigger.ModeFlap;
                memFlap.ClearFlapHistory();
                bool flapCleared = AICombatBoss.EvaluateTacticTrigger(memFlap, 10.1f, 6f, 12f, 5f, 10f) == BossTacticTrigger.None;
                decisionCooldownOk = pendingBlocked && clearedNow && secondReqOk && llmKeptCd && flapBefore && flapCleared;
            }
            // Strict 6s timeout overrides late Ok reply (even when IsDecision=true) and preserves cooldown
            var bookLate = new BossTacticBook();
            int idLate = bookLate.BeginRequest(10f, 1, 100, BossTacticTrigger.CombatStall, maskAll);
            var outLate = bookLate.CompleteReply(new BossTacticReply { Ok = true, AskId = idLate, FightN = 1, Block = BossTacticBlock.RangedLock, HoldSec = 6, IsDecision = true }, 1, 100, maskAll, 16.1f, out _, out _, out string lateWhy);
            bool lateTimeoutOk = outLate == BossTacticBook.ReplyOutcome.FailedFallback && lateWhy == "timeout" && bookLate.ConsecutiveFails == 1 && !bookLate.CanAskBridge(16.2f);
            bool busyNoBackoff;
            {
                var bookBusy = new BossTacticBook();
                int idB = bookBusy.BeginRequest(10f, 1, 100, BossTacticTrigger.CombatStall, maskAll);
                var ob = bookBusy.CompleteReply(new BossTacticReply { Ok = false, AskId = idB, FightN = 1, HttpStatus = 409, Error = "busy" }, 1, 100, maskAll, 10.5f, out _, out _, out _);
                busyNoBackoff = ob == BossTacticBook.ReplyOutcome.IgnoredBusy && bookBusy.ConsecutiveFails == 0 && !bookBusy.InBackoff(10.5f);
            }
            var bookFail = new BossTacticBook();
            bookFail.BeginRequest(10f, 1, 100, BossTacticTrigger.CombatStall, maskAll);
            bookFail.CompleteTimeout(16f);
            bool fail1NoBackoff = bookFail.ConsecutiveFails == 1 && !bookFail.InBackoff(16f);
            bookFail.BeginRequest(23f, 1, 100, BossTacticTrigger.CombatStall, maskAll);
            bookFail.CompleteTimeout(29f);
            bool fail2Backoff60 = bookFail.ConsecutiveFails == 2 && bookFail.InBackoff(88f) && !bookFail.InBackoff(90f);

            // PickFallbackBlock 5-step priority and NEVER returns Retreat (even when only Retreat is in mask)
            var pClean = new BossPathSummary { Found = true, BestSteps = 3, BestCost = 3, MinDamageTiles = 0 };
            var pAcid2 = new BossPathSummary { Found = true, BestSteps = 4, BestCost = 14, MinDamageTiles = 2 };
            var fb1 = AICombatBossTactic.PickFallbackBlock(BossTacticTrigger.OuterStall, maskAll, BossPriorityKind.None, 0, false, 15f, 10f, true, in pAcid2, true);
            var fb2 = AICombatBossTactic.PickFallbackBlock(BossTacticTrigger.CombatStall, maskAll, BossPriorityKind.Exploder, 1, true, 8f, 10f, true, in pClean, false);
            var fb3 = AICombatBossTactic.PickFallbackBlock(BossTacticTrigger.CombatStall, maskAll, BossPriorityKind.None, 0, true, 8f, 10f, true, in pAcid2, false);
            var fb4 = AICombatBossTactic.PickFallbackBlock(BossTacticTrigger.CombatStall, maskAll, BossPriorityKind.None, 0, true, 8f, 10f, true, in pClean, false);
            var fb5 = AICombatBossTactic.PickFallbackBlock(BossTacticTrigger.CombatStall,
                (byte)(AICombatBossTactic.Bit(BossTacticBlock.BreachFloor) | AICombatBossTactic.Bit(BossTacticBlock.Retreat)),
                BossPriorityKind.None, 0, false, 8f, 10f, true, in pAcid2, false);
            var fbRetOnly = AICombatBossTactic.PickFallbackBlock(BossTacticTrigger.CombatStall,
                AICombatBossTactic.Bit(BossTacticBlock.Retreat),
                BossPriorityKind.None, 0, false, 8f, 10f, false, in pAcid2, false);
            bool fbOk = fb1 == BossTacticBlock.GlobalApproach && fb2 == BossTacticBlock.PriorityClear
                && fb3 == BossTacticBlock.RangedLock && fb4 == BossTacticBlock.MeleePath
                && fb5 == BossTacticBlock.BreachFloor && fbRetOnly == BossTacticBlock.None;

            Program.Check(jsonReqOk && jsonRepOk && cdImmediate && outStale == BossTacticBook.ReplyOutcome.IgnoredStale
                && liveMaskOk && decisionCooldownOk && lateTimeoutOk && busyNoBackoff && fail1NoBackoff && fail2Backoff60 && fbOk,
                $"BOS56. BossTacticJson/Book/PickFallbackBlock (req={jsonReqOk}, rep={jsonRepOk}, cd={cdImmediate}, stale={outStale}, liveMask={liveMaskOk}, decCd={decisionCooldownOk}, lateTo={lateTimeoutOk}, busy={busyNoBackoff}, bo={fail1NoBackoff}/{fail2Backoff60}, fb={fbOk})");
        }

        // 51. 1229-S1 deadzone fix, 1229-S7(a) ShouldGiveUp 6-way reason branching, AllyDownTracker 4-path reset, and strategy-brief prompt alignment
        {
            var pot30 = new[] { new CombatFood { Slot = 5, Id = "HealingPotion", Heal = 30, Medicine = true, HealsOverTime = false, Amount = 3 } };
            var pHp64 = CombatScriptParams.Default.CloneWithRetreat(new CombatRetreatPolicy(true, 64, 2, null, 0, 0));
            bool abovePotLine = !AICombatBoss.HasReadyInstantPotionAtHp(pot30, 60, 100, pHp64, 0f, out int idx60) && idx60 == -1;
            bool belowPotLine = AICombatBoss.HasReadyInstantPotionAtHp(pot30, 45, 100, pHp64, 0f, out int idx45) && idx45 == 0;
            Program.Check(abovePotLine && belowPotLine,
                $"BOS51a. 1229-S1 hp_pct=64 + default potion_pct: HP 60% has no ready potion (retreats immediately), HP 45% has ready potion (drinks first)");

            // ShouldGiveUp priority order (1:ConsecutiveDowns -> 2:AllyDown -> 3:MinPotions -> 4:HpPct) & 6 exact hp_pct reasons
            var pAll = CombatScriptParams.Default.CloneWithRetreat(new CombatRetreatPolicy(true, 64, 2, null, 2, 1));
            var fPrio = new BossFrameIn { ConsecutiveDowns = 2, DownedAllies = 1, HasPotionCount = true, InstantPotionsLeft = 0, HpFrac = 0.2f, HasEmergencyRecovery = false };
            bool r1 = AICombatBoss.ShouldGiveUp(in fPrio, pAll, out string w1) && w1 == "연속 2회 쓰러짐";
            fPrio.ConsecutiveDowns = 0;
            bool r2 = AICombatBoss.ShouldGiveUp(in fPrio, pAll, out string w2) && w2 == "아군 쓰러짐 기준 도달 — 함께 철수";
            fPrio.DownedAllies = 0;
            bool r3 = AICombatBoss.ShouldGiveUp(in fPrio, pAll, out string w3) && w3 == "즉시 치유 물약 부족 — 선제 철수";

            var fBase = new BossFrameIn { HpFrac = 0.60f, HasEmergencyRecovery = false, HasPotionCount = true, InstantPotionsLeft = 3 };
            var fZero = fBase; fZero.InstantPotionsLeft = 0;
            bool bZero = AICombatBoss.ShouldGiveUp(in fZero, pHp64, out string wZero) && wZero == "즉시 치유 물약 소진·체력 부족";
            var pPotOff = CombatScriptParams.Default.CloneWithRetreat(new CombatRetreatPolicy(true, 64, 2, 0, 0, 0));
            bool bOff = AICombatBoss.ShouldGiveUp(in fBase, pPotOff, out string wOff) && wOff == "치유 물약 미사용 설정·체력 부족";
            var fCd = fBase; fCd.PotionCooldownLeft = 5.0f;
            bool bCd = AICombatBoss.ShouldGiveUp(in fCd, pHp64, out string wCd) && wCd == "치유 물약 쿨다운 중·체력 부족";
            var fHot = fBase; fHot.EmergencyBlock = BossEmergencyBlockKind.HotbarFull;
            bool bHot = AICombatBoss.ShouldGiveUp(in fHot, pHp64, out string wHot) && wHot == "체력 후퇴 기준 도달(물약 사용 불가·핫바 공간 부족)";
            var fRetry = fBase; fRetry.EmergencyBlock = BossEmergencyBlockKind.EatRetryCooling;
            bool bRetry = AICombatBoss.ShouldGiveUp(in fRetry, pHp64, out string wRetry) && wRetry == "체력 후퇴 기준 도달(물약 복용 재시도 대기)";
            bool bLine = AICombatBoss.ShouldGiveUp(in fBase, pHp64, out string wLine) && wLine == "체력 후퇴 기준 도달";
            Program.Check(r1 && r2 && r3 && bZero && bOff && bCd && bHot && bRetry && bLine,
                $"BOS51b. 1229-S7(a) ShouldGiveUp priority & 6 reasons (r1={r1},r2={r2},r3={r3},zero={bZero},off={bOff},cd={bCd},hot={bHot},retry={bRetry},line={bLine})");

            // AllyDownTracker reset across attemptSeq & 4-path wiring in AICombatBossRead.cs + Boss.cs
            var tracker = new CombatAllyDownTracker();
            int a1 = tracker.Observe(1, 10f, new[] { (101, true) }, new[] { (101, true) });
            int a1Down = tracker.Observe(1, 11f, new[] { (101, false) }, new[] { (101, true) });
            int a2Fresh = tracker.Observe(2, 20f, new[] { (101, true) }, new[] { (101, true) });
            int a2Down = tracker.Observe(2, 21f, new[] { (101, false) }, new[] { (101, true) });
            string bossRead = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AICombatBossRead.cs"));
            string bossSkill = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AICombatScriptSkill.Boss.cs"));
            int resetCount = System.Text.RegularExpressions.Regex.Matches(bossRead, @"rec\.AllyDownTracker\.Reset\(\);\s*rec\.AttemptSeq\+\+;").Count;
            Program.Check(a1 == 0 && a1Down == 1 && a2Fresh == 0 && a2Down == 1
                && resetCount == 4
                && bossRead.Contains("internal static CombatAllyDownTracker BossAllyDownTrackerFor(ObjectID bossId, int2 arenaTile, Entity bossEntity, out int attemptSeq)")
                && bossSkill.Contains("var bossTracker = AICombatBossRead.BossAllyDownTrackerFor(boss.Id, arenaTile, boss.E, out int attemptSeq);")
                && bossSkill.Contains("bossDownedAllies = SampleDownedAllies(server, player, boss.Pos, allyRadius, bossTracker, attemptSeq, now);")
                && bossSkill.Contains("AIBrain.CombatScriptClearHeldIfBoss(boss.E);"),
                $"BOS51c. AllyDownTracker attemptSeq reset & 4-path wiring (a1={a1}/{a1Down}, a2={a2Fresh}/{a2Down}, resets={resetCount})");

            // Prompt static guard: strategy-brief.md 47 lines + exact phrase, brief.md 159 lines untouched
            string[] stratLines = System.IO.File.ReadAllLines(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "strategy-brief.md"));
            string[] briefLines = System.IO.File.ReadAllLines(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
            Program.Check(stratLines.Length == 47
                && stratLines[40].Contains("명시 시 보스(즉시 물약 불가 시)·일반전 체력 % 후퇴선")
                && briefLines.Length == 160,
                $"BOS51d. prompt alignment & line guards (strategy-brief={stratLines.Length}, brief={briefLines.Length})");
        }

        // 57. Dry edge outside damage floor + exit cooldown prevents near-floor re-entry bounce across AttackPriority and boss OrbitAttack, pauses on surrounded dry island, and preserves RangedLock/on-acid escape
        {
            var gEdge = new CombatGround(7);
            gEdge.Build(0.55f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx <= 0);

            // (1) Ranged AttackPriority with LOS blocked at MeX=0.55f (0.05 tiles off acid tx<=0) during exit cooldown: never re-enters acid across 8 ticks (0 bounces)
            var mSim = new BossMemory { DamageFloorExitCooldownUntil = 10.45f };
            float simX = 0.55f, simY = 0f;
            int bounces = 0;
            bool rangedEdgeOk = true;
            for (int k = 0; k < 8; k++)
            {
                var gSim = new CombatGround(7);
                gSim.Build(simX, simY, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx <= 0);
                var fSim = new BossFrameIn
                {
                    Now = 10.0f + k * 0.05f, Spec = hiveSpec, MeX = simX, MeY = simY, BossX = -6f, BossY = 0f, ArenaX = -6f, ArenaY = 0f,
                    HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                    MeleeEffDps = 100f, RangedEffDps = 180f, HasPriority = true,
                    Priority = new BossPriorityTarget { X = -2.5f, Y = 0f, Dist = Dist(simX, simY, -2.5f, 0f), LineOpen = false, Kind = BossPriorityKind.Add, EntityIndex = 701 },
                };
                var oSim = AICombatBoss.Step(fSim, gSim, mSim, P);
                if (oSim.Action == BossAction.EvadeHazard) bounces++;
                if (oSim.Action != BossAction.AttackPriority || !oSim.UseRanged || oSim.AllowDamageFloorStep
                    || gSim.IsDamageFloorAt(simX + oSim.MoveX * 0.2f, simY + oSim.MoveY * 0.2f))
                    rangedEdgeOk = false;
                simX += oSim.MoveX * 5.7f * 0.05f;
                simY += oSim.MoveY * 5.7f * 0.05f;
                if (gSim.IsDamageFloorAt(simX, simY)) bounces++;
            }

            // (2) Melee AttackPriority at MeX=0.55f during exit cooldown: does not step back onto acid tx<=0
            var mMeleeEdge = new BossMemory { DamageFloorExitCooldownUntil = 10.45f };
            var fMeleeEdge = new BossFrameIn
            {
                Now = 10.0f, Spec = hiveSpec, MeX = 0.55f, MeY = 0f, BossX = -6f, BossY = 0f, ArenaX = -6f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = false, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                MeleeEffDps = 220f, RangedEffDps = 0f, HasPriority = true,
                Priority = new BossPriorityTarget { X = -2.0f, Y = 0f, Dist = 2.55f, LineOpen = false, Kind = BossPriorityKind.Add, EntityIndex = 702 },
            };
            var oMeleeEdge = AICombatBoss.Step(fMeleeEdge, gEdge, mMeleeEdge, P);
            bool meleeEdgeOk = oMeleeEdge.Action == BossAction.AttackPriority && !oMeleeEdge.UseRanged
                && !oMeleeEdge.AllowDamageFloorStep
                && !gEdge.IsDamageFloorAt(fMeleeEdge.MeX + oMeleeEdge.MoveX * 0.2f, fMeleeEdge.MeY + oMeleeEdge.MoveY * 0.2f);

            // (3) Boss-body OrbitAttack (melee approach & ranged LOS detour) also respects dryExitCooldown without re-entering acid
            var fBossMeleeEdge = fMeleeEdge; fBossMeleeEdge.HasPriority = false;
            var oBossMeleeEdge = AICombatBoss.Step(fBossMeleeEdge, gEdge, new BossMemory { DamageFloorExitCooldownUntil = 10.45f }, P);
            var fBossLosEdge = new BossFrameIn
            {
                Now = 10.0f, Spec = hiveSpec, MeX = 0.55f, MeY = 0f, BossX = -6f, BossY = 0f, ArenaX = -6f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = false, BossLineOpen = false, ShootMax = 10f,
            };
            var oBossLosEdge = AICombatBoss.Step(fBossLosEdge, gEdge, new BossMemory { DamageFloorExitCooldownUntil = 10.45f }, P);
            bool bossBodyEdgeOk = oBossMeleeEdge.Action == BossAction.OrbitAttack && !oBossMeleeEdge.AllowDamageFloorStep
                && !gEdge.IsDamageFloorAt(fBossMeleeEdge.MeX + oBossMeleeEdge.MoveX * 0.2f, fBossMeleeEdge.MeY + oBossMeleeEdge.MoveY * 0.2f)
                && oBossLosEdge.Action == BossAction.OrbitAttack && !oBossLosEdge.AllowDamageFloorStep
                && !gEdge.IsDamageFloorAt(fBossLosEdge.MeX + oBossLosEdge.MoveX * 0.2f, fBossLosEdge.MeY + oBossLosEdge.MoveY * 0.2f);

            // (4) An isolated dry tile allows escape during ordinary exit cooldown. Standing on acid still allows escape.
            var gIsland = new CombatGround(7);
            gIsland.Build(0.55f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => !(tx == 1 && ty == 0));
            var fIslR = new BossFrameIn
            {
                Now = 10.0f, Spec = hiveSpec, MeX = 0.55f, MeY = 0f, BossX = -6f, BossY = 0f, ArenaX = -6f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = false, BossLineOpen = true, ShootMax = 10f,
                HasPriority = true,
                Priority = new BossPriorityTarget { X = -2.5f, Y = 0f, Dist = 3.05f, LineOpen = false, Kind = BossPriorityKind.Add, EntityIndex = 703 },
            };
            var oIslR = AICombatBoss.Step(fIslR, gIsland, new BossMemory { DamageFloorExitCooldownUntil = 10.45f }, P);
            var oIslM = AICombatBoss.Step(fMeleeEdge, gIsland, new BossMemory { DamageFloorExitCooldownUntil = 10.45f }, P);
            var fOnAcid = fMeleeEdge; fOnAcid.MeX = 0f; fOnAcid.MeY = 0f; fOnAcid.Priority.Dist = 2.0f;
            var gOnAcid = new CombatGround(7);
            gOnAcid.Build(0f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx <= 0);
            var oOnAcid = AICombatBoss.Step(fOnAcid, gOnAcid, new BossMemory { DamageFloorTraverseUntil = 15f, DamageFloorExitCooldownUntil = 10.45f }, P);
            var fRlockOnAcid = new BossFrameIn
            {
                Now = 10.0f, Spec = hiveSpec, MeX = 0f, MeY = 0f, BossX = -6f, BossY = 0f, ArenaX = -6f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                ActiveBlock = BossTacticBlock.RangedLock,
            };
            var oRlockOnAcid = AICombatBoss.Step(fRlockOnAcid, gOnAcid, new BossMemory(), P);
            bool islandAndAcidOk = Len(oIslR.MoveX, oIslR.MoveY) > 0.5f
                && Len(oIslM.MoveX, oIslM.MoveY) > 0.5f
                && Len(oOnAcid.MoveX, oOnAcid.MoveY) > 0.5f
                && oRlockOnAcid.Action == BossAction.EvadeHazard && !oRlockOnAcid.IsHardHazardEvade && oRlockOnAcid.MoveX > 0.5f;

            Program.Check(rangedEdgeOk && bounces == 0 && meleeEdgeOk && bossBodyEdgeOk && islandAndAcidOk,
                $"BOS57. dry-edge exit-cooldown no-bounce (ranged={rangedEdgeOk}, bounces={bounces}, melee={meleeEdgeOk}, bossBody={bossBodyEdgeOk}, island/onAcid={islandAndAcidOk})");
        }

        // 58. BreachFloor 2.0s stay cap, AttackPriority MinDamageTiles>=2 exemption for melee-primary only, ranged-primary stays ranged, and AllowDamageFloorStep=true
        {
            var gAcidHalf = new CombatGround(7);
            gAcidHalf.Build(0f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx <= 0);
            var mBr = new BossMemory();
            var fBr = new BossFrameIn
            {
                Now = 10.0f, Spec = hiveSpec, MeX = 0f, MeY = 0f, BossX = -6f, BossY = 0f, ArenaX = -6f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 10f,
                MeleeEffDps = 220f, RangedEffDps = 100f, ActiveBlock = BossTacticBlock.BreachFloor,
            };
            var oBr0 = AICombatBoss.Step(fBr, gAcidHalf, mBr, P);
            fBr.Now = 11.5f; // 1.5s < BreachFloorMaxStaySeconds (2.0s), above normal 1.2s cap
            var oBr15 = AICombatBoss.Step(fBr, gAcidHalf, mBr, P);
            fBr.Now = 12.1f; // 2.1s >= 2.0s -> forced soft safety evade
            var oBr21 = AICombatBoss.Step(fBr, gAcidHalf, mBr, P);
            bool stayCap2sOk = AICombatBoss.BreachFloorMaxStaySeconds == 2.0f
                && oBr0.Action != BossAction.EvadeHazard
                && oBr15.Action != BossAction.EvadeHazard
                && oBr21.Action == BossAction.EvadeHazard && !oBr21.IsHardHazardEvade;

            // AttackPriority: BreachFloor exempts MinDamageTiles>=2 for melee-primary, preserves ranged for ranged-primary, sets AllowDamageFloorStep=true, and still rejects !prioPath.Found
            var gBlocked = new CombatGround(7);
            gBlocked.Build(0f, 0f, 0f, (tx, ty) => CombatGround.Open, null, null, (tx, ty) => tx >= 1);
            var fPrioBr = new BossFrameIn
            {
                Now = 10.0f, Spec = hiveSpec, MeX = 0f, MeY = 0f, BossX = -8f, BossY = 0f, ArenaX = -8f, ArenaY = 0f,
                HpFrac = 0.9f, HasEmergencyRecovery = true, HasRanged = true, HasMelee = true, BossLineOpen = true, ShootMax = 12f,
                MeleeEffDps = 220f, RangedEffDps = 100f, HasPriority = true, ActiveBlock = BossTacticBlock.BreachFloor,
                Priority = new BossPriorityTarget { X = 4f, Y = 0f, Dist = 4f, LineOpen = true, Kind = BossPriorityKind.SummonEgg, Hp = 1000, MaxHp = 1000, RemainingHatchSec = 6f, DistToBoss = 12f, EntityIndex = 801 },
            };
            var oPrioMelee = AICombatBoss.Step(fPrioBr, gBlocked, new BossMemory(), P);
            var fPrioRangedPrimary = fPrioBr;
            fPrioRangedPrimary.MeleeEffDps = 80f;
            fPrioRangedPrimary.RangedEffDps = 200f;
            var oPrioRangedPrimary = AICombatBoss.Step(fPrioRangedPrimary, gBlocked, new BossMemory(), P);
            var gWall = new CombatGround(7);
            gWall.Build(0f, 0f, 0f, (tx, ty) => tx == 1 ? CombatGround.Tile : CombatGround.Open);
            bool wallStillRejected = !AICombatBoss.ShouldUseMeleeForPriority(in fPrioBr, gWall, new BossMemory(), 0, 4f, 0f, 4f, 1.65f, true, false, false, 12f, out _);
            var fPrioRanged = fPrioBr;
            fPrioRanged.Priority.Kind = BossPriorityKind.Exploder;
            fPrioRanged.Priority.LineOpen = false;
            var oPrioRanged = AICombatBoss.Step(fPrioRanged, gBlocked, new BossMemory(), P);
            bool prioBreachOk = oPrioMelee.Action == BossAction.AttackPriority && !oPrioMelee.UseRanged
                && oPrioMelee.AllowDamageFloorStep && oPrioMelee.MoveX > 0.5f
                && oPrioRangedPrimary.Action == BossAction.AttackPriority && oPrioRangedPrimary.UseRanged && oPrioRangedPrimary.WantAttack
                && wallStillRejected
                && oPrioRanged.Action == BossAction.AttackPriority && oPrioRanged.UseRanged
                && oPrioRanged.AllowDamageFloorStep;

            Program.Check(stayCap2sOk && prioBreachOk,
                $"BOS58. BreachFloor 2s cap, melee-primary priority MinDamageTiles>=2 exemption, ranged-primary preservation & AllowDamageFloorStep (cap2s={stayCap2sOk}, prio={prioBreachOk})");
        }

        // 59. StripDownByPrefix and IsBossAttackObjectId for boss-exclusive attacks (excluding player/pet and shared mob attacks)
        {
            bool stripOk = AICombatBoss.StripDownByPrefix("LarvaHiveBossMortarProjectile") == "LarvaHiveBossMortarProjectile"
                && AICombatBoss.StripDownByPrefix("projectile:LavaSlimeBossProjectile") == "LavaSlimeBossProjectile"
                && AICombatBoss.StripDownByPrefix("explosion:SandExplosion") == "SandExplosion"
                && AICombatBoss.StripDownByPrefix("other:WallBossHead") == "WallBossHead"
                && AICombatBoss.StripDownByPrefix("dot:Poisoned") == "dot:Poisoned"
                && AICombatBoss.StripDownByPrefix("") == ""
                && AICombatBoss.StripDownByPrefix(null) == "";

            bool bossAttackTrue = AICombatBoss.IsBossAttackObjectId(9300)  // LarvaHiveBossMortarProjectile
                && AICombatBoss.IsBossAttackObjectId(9240)                 // LavaSlimeBossProjectile
                && AICombatBoss.IsBossAttackObjectId(9303)                 // SandExplosion
                && AICombatBoss.IsBossAttackObjectId(3170)                 // WallBossHead
                && AICombatBoss.IsBossAttackObjectId(9301)                 // PoisonSlimeBossMortarProjectile
                && AICombatBoss.IsBossAttackObjectId(9302)                 // ShamanBossMortarProjectile
                && AICombatBoss.IsBossAttackObjectId(9235)                 // OctopusBossProjectile
                && AICombatBoss.IsBossAttackObjectId(9239)                 // ScarabBossProjectile
                && AICombatBoss.IsBossAttackObjectId(3158)                 // CoreBossBeam
                && AICombatBoss.IsBossAttackObjectId(9313)                 // HydraBossBeamMortarProjectile
                && AICombatBoss.IsBossAttackObjectId(9332);                // RobotBossVoidMortarProjectile

            bool nonBossAttackFalse = !AICombatBoss.IsBossAttackObjectId(9236)  // OctopusBossPlayerProjectile
                && !AICombatBoss.IsBossAttackObjectId(9241)                     // ScarabBossPlayerProjectile
                && !AICombatBoss.IsBossAttackObjectId(9287)                     // BirdBossPetProjectile
                && !AICombatBoss.IsBossAttackObjectId(3092)                     // BirdBossBeam (shared with player soul effect)
                && !AICombatBoss.IsBossAttackObjectId(9322)                     // CicadaBossBuzzMortarProjectile (shared with regular cicada mobs)
                && !AICombatBoss.IsBossAttackObjectId(9201)                     // FireballProjectile
                && !AICombatBoss.IsBossAttackObjectId(9224)                     // BubbleProjectile
                && !AICombatBoss.IsBossAttackObjectId(9280)                     // BulletHellProjectile
                && !AICombatBoss.IsBossAttackObjectId(9243)                     // ScarabMortarProjectile (player weapon)
                && !AICombatBoss.IsBossAttackObjectId(18802)                    // AcidBeam (player magic beam)
                && !AICombatBoss.IsBossAttackObjectId(3002)                     // BigLarva
                && !AICombatBoss.IsBossAttackObjectId(0);

            Program.Check(stripOk && bossAttackTrue && nonBossAttackFalse,
                $"BOS59. boss attack downBy attribution (strip={stripOk}, true={bossAttackTrue}, false={nonBossAttackFalse})");
        }
        CheckBossStability(hiveSpec, P);
    }

    private static void CheckBossStability(BossSpec hive, CombatScriptParams P)
    {
        var start = new BossFrameIn
        {
            Now = 10f, Spec = hive, MeX = 0f, MeY = 0f, BossX = -6f, ArenaX = -6f,
            HpFrac = 0.9f, HasMelee = true, HasRanged = true, ShootMax = 10f, BossLineOpen = true,
            MeleeEffDps = 220f, RangedEffDps = 100f,
        };
        var acid = new CombatGround(7);
        acid.Build(0f, 0f, 10f, (x, y) => CombatGround.Open, damageFloor: (x, y) => x == 0 && y == 0);
        var island = new CombatGround(7);
        island.Build(0f, 0f, 10f, (x, y) => CombatGround.Open, damageFloor: (x, y) => x != 0 || y != 0);
        var open = OpenGround(0f, 0f);
        {
            var m = new BossMemory();
            var f = start;
            var first = AICombatBoss.Step(f, acid, m, P);
            f.MeX = 0.52f; f.Now = 10.05f;
            var edge = AICombatBoss.Step(f, acid, m, P);
            f.MeX = 0.80f; f.Now = 10.10f;
            var clear = AICombatBoss.Step(f, acid, m, P);
            bool margin = first.Action == BossAction.EvadeHazard && !first.IsHardHazardEvade
                && edge.Action == BossAction.EvadeHazard && !edge.IsHardHazardEvade
                && clear.Action != BossAction.EvadeHazard && m.SoftDmgEvadeExitSince < 0f;
            f.MeX = 0.52f;
            m.LastTickSoftDmgEvade = true;
            var still = AICombatBoss.Step(f, acid, m, P);
            f.Now += 0.36f;
            var cap = AICombatBoss.Step(f, acid, m, P);
            m.LastTickSoftDmgEvade = true;
            f.Hazards = new[] { BossHazard.Circle(f.MeX, 0f, 2f) }; f.HazardCount = 1;
            var hard = AICombatBoss.Step(f, acid, m, P);
            var dry = new CombatGround(7);
            dry.Build(0f, 0f, 10f, (x, y) => CombatGround.Open, (x, y) => x > 0,
                damageFloor: (x, y) => x < 0 || (x == 0 && y != 0));
            var slowDry = AICombatBoss.Step(start, dry, new BossMemory { DamageFloorExitCooldownUntil = 10.45f }, P);
            var exit = AICombatBoss.Step(start, island, new BossMemory { DamageFloorExitCooldownUntil = 10.45f }, P);
            var locked = start; locked.ActiveBlock = BossTacticBlock.RangedLock;
            var stay = AICombatBoss.Step(locked, island, new BossMemory(), P);
            var corridor = new CombatGround(7);
            corridor.Build(0.60f, 0f, 10f, (x, y) => y == 0 && x <= 1 ? CombatGround.Open : CombatGround.Tile,
                damageFloor: (x, y) => x <= 0);
            locked.MeX = 0.60f;
            var justExited = new BossMemory { LastTickSoftDmgEvade = true, LastTickInDamageFloor = true };
            var isolated = AICombatBoss.Step(locked, corridor, justExited, P);
            bool dryLock = isolated.Action == BossAction.OrbitAttack && isolated.UseRanged
                && Len(isolated.MoveX, isolated.MoveY) == 0f && !justExited.LastTickSoftDmgEvade
                && justExited.SoftDmgEvadeExitSince < 0f;
            corridor.Build(0.60f, 0f, 10f, (x, y) => y == 0 ? CombatGround.Open : CombatGround.Tile,
                damageFloor: (x, y) => x <= 0);
            var dryExit = AICombatBoss.Step(locked, corridor, new BossMemory { LastTickSoftDmgEvade = true }, P);
            dryLock &= dryExit.Action == BossAction.EvadeHazard && dryExit.MoveX > 0.5f;
            Program.Check(margin && still.Action == BossAction.EvadeHazard && cap.Action != BossAction.EvadeHazard
                && hard.IsHardHazardEvade && slowDry.MoveX > 0.5f && !slowDry.AllowDamageFloorStep
                && dryLock && Len(exit.MoveX, exit.MoveY) > 0.5f && Len(stay.MoveX, stay.MoveY) == 0f,
                $"BOS60. Soft floor exit margin={margin}, cap={cap.Action}, hard={hard.IsHardHazardEvade}, slowDry={slowDry.MoveX}, dryLock={dryLock}");
        }
        {
            var wall = new CombatGround(7);
            wall.Build(0f, 0f, 10f, (x, y) => CombatGround.Open, damageFloor: (x, y) => x == -1 || x == -2);
            var m = new BossMemory { HasLastWeaponMode = true, LastWeaponRanged = false,
                LastWeaponSwitchAt = 5f, DamageFloorExitCooldownUntil = 10.45f };
            var body = AICombatBoss.Step(start, wall, m, P);
            var f = start;
            f.HasPriority = true;
            f.Priority = new BossPriorityTarget { Kind = BossPriorityKind.Add, X = -5f, Dist = 5f, LineOpen = true };
            var add = AICombatBoss.Step(f, wall, m, P);
            f.Now = 11f; f.BossMortarActive = true;
            f.Priority.X = -2f; f.Priority.Dist = 2f;
            m.LastWeaponSwitchAt = 10.7f;
            var close = AICombatBoss.Step(f, open, m, P);
            bool split = AICombatBoss.IsMeleeWindowForPriority(in f, 6f) && !AICombatBoss.IsMeleeWindow(in f, 6f);
            f.HasPriority = false;
            var boss = AICombatBoss.Step(f, open, m, P);
            f.HasPriority = true; f.Hazards = new[] { BossHazard.Circle(0f, 0f, 2f) }; f.HazardCount = 1;
            var impact = AICombatBoss.Step(f, open, m, P);
            var summon = start;
            summon.HasPriority = true;
            summon.Priority = new BossPriorityTarget { Kind = BossPriorityKind.SummonEgg, X = 8f, Dist = 8f, LineOpen = true };
            var mode = new BossMemory { HasLastWeaponMode = true, LastWeaponRanged = false,
                LastWeaponSwitchAt = 5f, DamageFloorExitCooldownUntil = 10.45f };
            bool predicted = AICombatBoss.ResolvePriorityWeaponRanged(in summon, open, mode, 0,
                8f, 0f, 8f, P.SwingReach + 0.35f, true, false, false, true, 10f, out _, out bool urgent);
            var executed = AICombatBoss.Step(summon, open, mode, P);
            Program.Check(!body.UseRanged && !body.AllowDamageFloorStep && !add.UseRanged && !add.AllowDamageFloorStep
                && !predicted && !urgent && executed.UseRanged == predicted
                && split && close.Action == BossAction.AttackPriority && !close.UseRanged
                && boss.Action == BossAction.OrbitAttack && boss.UseRanged && impact.IsHardHazardEvade,
                $"BOS61. Hold melee on dry exit, mortar add={close.UseRanged}, boss={boss.UseRanged}, impact={impact.IsHardHazardEvade}");
        }
        {
            var p50 = P.CloneWithRetreat(new CombatRetreatPolicy(true, 50, 2, null, 0, 0));
            var f = start;
            f.HpFrac = 0.489f; f.HasPotionCount = true; f.InstantPotionsLeft = 2;
            f.HasStageableInstantPotionForCooldown = true; f.PotionCooldownLeft = 4.2f; f.EstimatedOneHitFrac = 0.15f;
            var m = new BossMemory();
            var potions = new[] { new CombatFood { Slot = 12, Id = "HealingPotion", Medicine = true, Heal = 30, Amount = 2 } };
            bool crossedLine = !AICombatBoss.HasReadyInstantPotionAtHp(potions, 55, 100, p50, 0f)
                && AICombatBoss.HasReadyInstantPotionAtHp(potions, 33, 100, p50, 0f, out int picked) && picked == 0;
            var hit = f; hit.HpFrac = 0.33f;
            var waitAfterHit = AICombatBoss.Step(hit, open, new BossMemory(), p50);
            hit.PotionCooldownLeft = 0f;
            hit.HasEmergencyRecovery = true;
            hit.WantEatNow = true;
            var drinkAfterHit = AICombatBoss.Step(hit, open, new BossMemory(), p50);
            Program.Check(crossedLine && waitAfterHit.IsPotionCooldownHold
                && drinkAfterHit.Action == BossAction.EvadeAndHeal && !drinkAfterHit.IsPotionCooldownHold,
                "BOS62. Crossing the potion line on one hit permits waiting or immediate consumption");
            bool hold = !AICombatBoss.ShouldGiveUp(in f, p50, out _) && AICombatBoss.CanHoldForPotionCooldown(in f, p50, 0f, false);
            var early = AICombatBoss.Step(f, open, m, p50);
            var hazard = AICombatBoss.Step(f, acid, m, p50);
            var last = f;
            last.Now += 3.4f; last.PotionCooldownLeft = 0.8f; last.HasEmergencyRecovery = true;
            var late = AICombatBoss.Step(last, open, m, p50);
            hold &= early.Action == BossAction.EvadeAndHeal && early.IsPotionCooldownHold && early.Why == "치유 물약 쿨다운 대기 회피"
                && hazard.Action == BossAction.EvadeHazard && hazard.IsPotionCooldownHold
                && late.Action == BossAction.EvadeAndHeal && late.IsPotionCooldownHold && m.PotionCdHoldSince == f.Now;
            var ready = last; ready.PotionCooldownLeft = 0f;
            hold &= !AICombatBoss.Step(ready, open, m, p50).IsPotionCooldownHold && m.PotionCdHoldSince < 0f;
            bool critical = true;
            foreach (var pending in new[] { f, last })
            {
                var low = pending; low.HpFrac = 0.19f;
                var burst = pending; burst.HpFrac = 0.32f; burst.EstimatedOneHitFrac = 0.30f;
                var trapped = pending; trapped.ActiveBlock = BossTacticBlock.RangedLock;
                var blocked = AICombatBoss.Step(trapped, island, new BossMemory(), p50);
                var timed = AICombatBoss.Step(pending, open, new BossMemory { PotionCdHoldSince = pending.Now - 8.1f }, p50);
                critical &= AICombatBoss.Step(low, open, new BossMemory(), p50).Action == BossAction.Retreat
                    && AICombatBoss.Step(burst, open, new BossMemory(), p50).Action == BossAction.Retreat
                    && blocked.Action == BossAction.Retreat && blocked.Why == "치유 물약 쿨다운 중·회피 불가"
                    && timed.Action == BossAction.Retreat && timed.Why == "치유 물약 쿨다운 대기 시간 초과"
                    && AICombatBoss.Step(pending, WalledBoxGround(0f, 0f), new BossMemory(), p50).Action == BossAction.Retreat;
            }
            var empty = f; empty.InstantPotionsLeft = 0; empty.HasStageableInstantPotionForCooldown = false;
            var full = f; full.HasStageableInstantPotionForCooldown = false;
            var ally = f; ally.DownedAllies = 1;
            var off = P.CloneWithRetreat(new CombatRetreatPolicy(true, 50, 2, 0, 0, 0));
            var minimum = P.CloneWithRetreat(new CombatRetreatPolicy(true, 50, 2, null, 3, 0));
            var allies = P.CloneWithRetreat(new CombatRetreatPolicy(true, 50, 2, null, 0, 1));
            bool policy = AICombatBoss.ShouldGiveUp(in empty, p50, out _) && AICombatBoss.ShouldGiveUp(in f, off, out _)
                && AICombatBoss.ShouldGiveUp(in full, p50, out _) && AICombatBoss.ShouldGiveUp(in f, minimum, out _)
                && AICombatBoss.ShouldGiveUp(in ally, allies, out _);
            Program.Check(hold && critical && policy, $"BOS62. Continuous potion wait={hold}, emergency exits={critical}, policy={policy}");
        }
        {
            bool lifecycle = true;
            foreach (bool hurt in new[] { false, true })
            {
                var st = new CombatScriptState(1);
                st.BeginFight(1, 0f); st.TakeOver(0f); st.BossFlee = true; st.EscapeEnd(10f);
                var input = new CombatHookIn { FightOn = true, Supported = true, FightN = 1, Now = 10.1f, HurtNow = hurt };
                var o = AICombatScript.Hook(input, st, P, _ => new CombatObserved
                    { FightOn = true, FightN = 1, Safety = CombatSafety.NotYet }, () => true, () => false);
                lifecycle &= st.EscapedByBossRetreat && o.CloseModeNoThreat && !o.Start
                    && !AICombatScript.QuietAfterFight(st, false, 10.1f, P);
                st.TakeOver(11f);
                lifecycle &= !st.EscapedByBossRetreat;
                st.FleeHealth = true; st.EscapeEnd(12f);
                lifecycle &= !st.EscapedByBossRetreat && AICombatScript.QuietAfterFight(st, false, 16.9f, P)
                    && !AICombatScript.QuietAfterFight(st, false, 17f, P);
                st.FleeByBoss = true; st.EscapeEnd(18f);
                lifecycle &= st.EscapedByBossRetreat && st.BeginFight(2, 19f) && !st.EscapedByBossRetreat;
            }
            bool Zone(float x, float y, float now) => AICombatBoss.IsInBossRetreatDisengageZone(
                x, y, now, 18f, 326.8f, -51.8f, true, 299f, -32f, 20f);
            bool zone = Zone(334.6f, -51.8f, 10.7f) && Zone(299f, -2f, 17.99f)
                && !Zone(326.8f, -51.8f, 18.1f) && !Zone(346.8f, -51.8f, 10.7f);
            var ef = new CombatEngageFacts { HasWeapon = true, HitsToKill = 1, HitsICanTake = 5, BossRetreatDisengage = true };
            var engage = AICombatDecide.EngageRule(ef, P);
            var guard = AICombatDecide.GuardRule(ef, P);
            bool rules = !engage.Fight && engage.Rule == "boss-retreat-disengage" && !guard.Fight && guard.Rule == engage.Rule;
            var hitsOff = P.CloneWithRetreat(new CombatRetreatPolicy(true, 50, 0, null, 0, 0));
            var rechecked = AICombatDecide.GuardRule(ef, hitsOff);
            rules &= !rechecked.Fight && rechecked.Rule == "boss-retreat-disengage";
            ef.CannotFlee = true; rules &= AICombatDecide.EngageRule(ef, P).Fight;
            ef.CannotFlee = false; ef.Pursued = true; rules &= AICombatDecide.EngageRule(ef, P).Fight;
            ef.Pursued = false; ef.BaseFight = true; rules &= AICombatDecide.EngageRule(ef, P).Fight && AICombatDecide.GuardRule(ef, P).Fight;
            Program.Check(lifecycle && zone && rules, $"BOS63. Boss retreat close={lifecycle}, union={zone}, engagement exceptions={rules}");
        }
    }
}
