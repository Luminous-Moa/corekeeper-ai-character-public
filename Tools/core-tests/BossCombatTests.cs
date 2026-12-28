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
            bool emergOk = AICombatBoss.HasEmergencyRecovery(potionOnly, 100, P);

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
            bool s0 = AICombatBoss.CheckStall(10f, 7f, malugazSpec.SafeRadius, o.AllWaysBlocked, false, false, true, m, out var kind0, out _);
            bool s3 = AICombatBoss.CheckStall(13.2f, 7f, malugazSpec.SafeRadius, o.AllWaysBlocked, false, false, true, m, out var kindBlocked, out string whyBlocked);
            Program.Check(o.AllWaysBlocked && !s0 && kind0 == BossStallKind.None && s3 && kindBlocked == BossStallKind.AllWaysBlocked && !string.IsNullOrEmpty(whyBlocked),
                $"BOS14a. 16-direction walled box sets AllWaysBlocked=true and opens CheckStall exit (kind={kindBlocked}, why='{whyBlocked}')");

            var mOut = new BossMemory();
            bool out0 = AICombatBoss.CheckStall(20f, 18f, malugazSpec.SafeRadius, false, false, false, true, mOut, out _, out _);
            bool out4 = AICombatBoss.CheckStall(24.5f, 18f, malugazSpec.SafeRadius, false, false, false, true, mOut, out var kindOut, out string whyOut);
            Program.Check(!out0 && out4 && kindOut == BossStallKind.OutsideApproach && !string.IsNullOrEmpty(whyOut),
                $"BOS14b. outside-arena approach stall triggers OutsideApproach exit after 4s without closing distance (kind={kindOut}, why='{whyOut}')");

            var mProg = new BossMemory();
            bool p0 = AICombatBoss.CheckStall(30f, 5f, malugazSpec.SafeRadius, false, false, false, true, mProg, out _, out _);
            bool pHeal = AICombatBoss.CheckStall(39f, 5f, malugazSpec.SafeRadius, false, false, true, true, mProg, out _, out _);
            bool pStart = AICombatBoss.CheckStall(40f, 5f, malugazSpec.SafeRadius, false, false, false, true, mProg, out _, out _);
            bool p8 = AICombatBoss.CheckStall(48.5f, 5f, malugazSpec.SafeRadius, false, false, false, true, mProg, out var kindProg, out string whyProg);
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

            // Warmup JIT and static initializers
            AICombatBoss.Step(fOrbit, g, m, P);
            AICombatBoss.Step(fEvade, g, m, P);
            AICombatBoss.Step(fHeal, g, m, P);
            AICombatBoss.Step(fPrio, g, m, P);
            AICombatBoss.Step(fRetreat, g, m, P);
            AICombatBoss.Step(fGhorm, g, m, P);
            AICombatBoss.Step(fDetour, gPillar, m, P);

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
            }
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            Program.Check(allocAfter - allocBefore == 0,
                $"BOS17. AICombatBoss.Step allocates 0 bytes across all action paths including Ghorm and BFS detour (alloc={allocAfter - allocBefore}B)");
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
            bool nonInstantOk = !AICombatBoss.HasEmergencyRecovery(nonInstant, 100, P)
                && AICombatBoss.CountInstantHealPotions(nonInstant) == 0;

            var potSmall = new CombatFood { Slot = 3, Id = "HealingPotion", Heal = 30, HealsOverTime = false, Medicine = true, Amount = 3 };
            var potLarge = new CombatFood { Slot = 4, Id = "GreaterHealingPotion", Heal = 40, HealsOverTime = false, Medicine = true, Amount = 2 };
            var withPotions = new[] { mushroom, potSmall, potLarge };
            bool countOk = AICombatBoss.CountInstantHealPotions(withPotions) == 5;
            bool cd0Ok = AICombatBoss.HasEmergencyRecovery(withPotions, 100, P, 0f);
            bool cd15Ok = AICombatBoss.HasEmergencyRecovery(withPotions, 100, P, 1.5f);
            bool cd16Block = !AICombatBoss.HasEmergencyRecovery(withPotions, 100, P, 1.6f);
            bool cd12Block = !AICombatBoss.HasEmergencyRecovery(withPotions, 100, P, 12f);

            Program.Check(nonInstantOk && countOk && cd0Ok && cd15Ok && cd16Block && cd12Block,
                $"BOS36. instant-heal HasEmergencyRecovery & cooldown (nonInstant={nonInstantOk}, count={countOk}, cd0={cd0Ok}, cd1.5={cd15Ok}, cd1.6={cd16Block}, cd12={cd12Block})");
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

            // (e) FindLocalBossDetour Pass 1 avoids acid, Pass 2 falls back when acid is the only path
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
            bool detPass1Ok = AICombatBoss.FindLocalBossDetour(in fDet, gDet1, mDet1, 0, false, 0f, 0f, 12f, 9.5f, out float d1x, out _, out bool fb1)
                && d1x < -0.5f && !fb1;
            var oDet1 = AICombatBoss.Step(fDet, gDet1, new BossMemory(), P);
            bool stepDet1Ok = oDet1.IsLocalDetour && !oDet1.AllowDamageFloorStep && oDet1.MoveX < -0.5f;

            var gDet2 = new CombatGround(7);
            gDet2.Build(0f, 6f, 0f,
                (tx, ty) => (tx < 0 || (ty == 4 && tx >= -1 && tx <= 1)) ? CombatGround.Tile : CombatGround.Open,
                (tx, ty) => tx >= 1,
                null,
                (tx, ty) => tx >= 1);
            var mDet2 = new BossMemory();
            bool detPass2Ok = AICombatBoss.FindLocalBossDetour(in fDet, gDet2, mDet2, 0, false, 0f, 0f, 12f, 9.5f, out float d2x, out _, out bool fb2)
                && d2x > 0.5f && fb2;
            var oDet2 = AICombatBoss.Step(fDet, gDet2, new BossMemory(), P);
            bool stepDet2Ok = oDet2.IsLocalDetour && oDet2.AllowDamageFloorStep && oDet2.MoveX > 0.5f;

            Program.Check(aOk && bOk && cNoFakeEvade && cMortarFallback && dOk && detPass1Ok && stepDet1Ok && detPass2Ok && stepDet2Ok,
                $"BOS40. damage floor evasion (a={aOk}, b={bOk}, cGuard={cNoFakeEvade}, cFb={cMortarFallback}, d={dOk}, det1={detPass1Ok}/{stepDet1Ok}, det2={detPass2Ok}/{stepDet2Ok})");
        }
    }
}
