// 정보추출 2026-11-10 (연결-설계.md 3.3, 작업 묶음 C): the game facts data layer — AIGameFacts over the generated
// AIGameFactsData (Tools/game-facts/build.mjs; gates.sh game-facts runs its --check against the extraction). The
// expected values are the extraction's (monster-attacks.md 5종 예시, 몬스터-특수공격 / 몬스터-행동 / 환경-타일 / 피해-계산).
using System;
using System.Collections.Generic;

public static class GameFactsTests
{
    static GameFactsAttack Attack(int id, string kind)
    {
        if (AIGameFacts.Monster(id, 0, out var m) != GameFactsHit.Found) return null;
        return m.attacks.Find(a => a.kind == kind);
    }
    static bool Near(float? v, float want) => v.HasValue && Math.Abs(v.Value - want) < 0.0005f;

    // A check whose condition or message throws (a record that is not there) is a reported failure, and the group goes on.
    static void Check(Func<bool> ok, Func<string> what)
    {
        bool r = false; string thrown = null, w;
        try { r = ok(); } catch (Exception ex) { thrown = ex.GetType().Name; }
        try { w = what(); } catch (Exception ex) { w = "GF?. a check whose message could not be built (" + ex.GetType().Name + ")"; r = false; }
        Program.Check(r, thrown == null ? w : w + " [threw " + thrown + "]");
    }

    public static void Run()
    {
        Check(() => AIGameFacts.LoadError == null, () => $"GF0. the generated data unpacks ({AIGameFacts.LoadError ?? "ok"})");
        Check(() => AIGameFacts.InputHash == AIGameFactsData.InputHash && AIGameFacts.InputHash.Length == 64, () => "GF0b. the payload carries the input hash of its header");
        Check(() => AIGameFacts.MonsterCount > 300 && AIGameFacts.ConditionCount == 375 && AIGameFacts.TileKeyCount > 300 && AIGameFacts.NameCount > 1900,
            () => $"GF0c. tables are filled (monsters {AIGameFacts.MonsterCount}, conditions {AIGameFacts.ConditionCount}, tile keys {AIGameFacts.TileKeyCount}, names {AIGameFacts.NameCount})");

        // ---- the five examples (추출지침 5절): 주황 슬라임 점프 19, 버섯인간 돌진 26, 동굴인 근접 102, 척후병 원거리 48, 버섯인간 야수 돌진 58
        var slime = Attack(3000, "jump");
        Check(() => slime != null && slime.damage == 19 && Near(slime.tell, 0.55f) && Near(slime.active, 0.45f) && Near(slime.rangeMax, 1.7321f) && slime.rangeUnlimited == false && slime.hitAt == null && slime.hits == 1,
            () => $"GF1. Orange Slime 3000 jump: damage 19, tell 0.55, active 0.45, range 1.7321, no hit time in the data (damage {slime?.damage}, tell {slime?.tell}, range {slime?.rangeMax})");
        var shroom = Attack(3009, "charge");
        Check(() => shroom != null && shroom.damage == 26 && Near(shroom.tell, 1f) && Near(shroom.active, 3f) && shroom.rangeUnlimited == true && shroom.rangeMax == null && Near(shroom.hitRadius, 0.5f) && Near(shroom.chargeSpeedMultiplier, 8f),
            () => $"GF2. Shrooman 3009 charge: damage 26, tell 1, length 3, no distance limit (range null, not 0), speed ×8 (damage {shroom?.damage}, unlimited {shroom?.rangeUnlimited}, range {shroom?.rangeMax?.ToString() ?? "null"})");
        var cav = Attack(3050, "melee");
        Check(() => cav != null && cav.damage == 102 && Near(cav.tell, 0.35f) && Near(cav.active, 0.35f) && Near(cav.hitAt, 0.05f) && Near(cav.cooldownMin, 1f) && Near(cav.cooldownMax, 3f) && Near(cav.rangeMax, 1.5f) && Near(cav.hitRadius, 0.6f) && cav.hits == 1 && cav.projectileId == null,
            () => $"GF3. Caveling 3050 melee: damage 102, tell 0.35, hit at 0.05, cooldown 1-3, range 1.5, radius 0.6, 1 hit (damage {cav?.damage}, cooldown {cav?.cooldownMin}-{cav?.cooldownMax})");
        var scout = Attack(3061, "range");
        Check(() => scout != null && scout.damage == 48 && Near(scout.tell, 0.5f) && Near(scout.rangeMin, 0f) && Near(scout.rangeMax, 15f) && scout.rangeUnlimited == false && Near(scout.cooldownMin, 2f) && Near(scout.cooldownMax, 3f) && scout.projectileId == 9242 && scout.projectileVariation == 0 && scout.disabled == false,
            () => $"GF4. Caveling Skirmisher 3061 range: damage 48, tell 0.5, range 0-15, cooldown 2-3, projectile 9242 (damage {scout?.damage}, projectile {scout?.projectileId})");
        var brute = Attack(3180, "charge");
        Check(() => brute != null && brute.damage == 58 && Near(brute.tell, 0.5f) && Near(brute.end, 0.8f) && brute.rangeUnlimited == true && Near(brute.hitRadius, 0.75f) && Near(brute.chargeSpeedMultiplier, 12f) && Near(brute.chargeVulnerableSec, 2f),
            () => $"GF5. Shrooman Brute 3180 charge: damage 58, tell 0.5, no distance limit, radius 0.75, speed ×12, vulnerable 2 s (damage {brute?.damage})");

        // ---- nothing is made up
        Check(() => AIGameFacts.Monster(987654, 0, out var none, out int n0) == GameFactsHit.None && none == null && n0 == 0, () => "GF6. a number the data does not have: None, no record");
        Check(() => AIGameFacts.Monster(3050, 7, out var noVar) == GameFactsHit.None && noVar == null, () => "GF6b. a variation the data does not have is not answered with variation 0");
        int n1 = 0, n2 = 0;
        IReadOnlyList<GameFactsStepEffect> acid = null, lava = null;
        Check(() => AIGameFacts.Monster(3001, 1, out var dup, out n1) == GameFactsHit.Ambiguous && dup == null && n1 == 4, () => $"GF7. 3001:1 has four source objects: Ambiguous, no values (sources {n1})");
        Check(() => AIGameFacts.Monster(3003, 0, out var dup2, out n2) == GameFactsHit.Ambiguous && dup2 == null && n2 == 2, () => $"GF7b. 3003:0 has two source objects: Ambiguous, no values (sources {n2})");
        Check(() => AIGameFacts.Monster(3001, 0, out var larva) == GameFactsHit.Found && larva.attacks.Count > 0, () => "GF7c. the same number's other variation (3001:0) is still answered");
        var touch = Attack(1352, "touch");
        Check(() => touch != null && touch.damage == null && touch.tell == null && touch.rangeUnlimited == null, () => "GF8. a contact attack whose damage is set while the game runs: damage null, not 0");

        // ---- behaviour
        AIGameFacts.Monster(3050, 0, out var c);
        Check(() => c != null && c.dumpType == "Creature" && c.isEnemy == true && c.isFlying == false && c.isBoss == false && Near(c.walkTilesPerSec, 5f) && Near(c.chaseTilesPerSec, 5f) && Near(c.chaseStartDistance, 8f)
            && c.chaseNeverGivesUp == false && Near(c.chaseGiveUpMinSec, 7f) && Near(c.chaseGiveUpMaxSec, 10f) && c.chaseDisabled == false && c.hasDamageCap == null && c.maxDamagePerHit == null && c.immuneToPushBack == false,
            () => $"GF9. Caveling behaviour: enemy, walks 5 and chases 5 tiles/s from 8 tiles, gives up after 7-10 s, no damage cap data (chase {c?.chaseTilesPerSec}, start {c?.chaseStartDistance})");
        AIGameFacts.Monster(3180, 0, out var b);
        Check(() => b != null && b.hasDamageCap == true && b.maxDamagePerHit == 1 && b.chaseTilesPerSec == null && b.chaseStartDistance == null, () => "GF10. Shrooman Brute: damage per hit capped at 1; no chase state in the data (null, not 0)");
        AIGameFacts.Monster(1247, 0, out var pet);
        Check(() => pet != null && pet.dumpType == "Pet" && pet.isFlying == true && pet.isEnemy == false, () => "GF11. a flying pet (1247): isFlying, not an enemy");

        // ---- boss / mortar / explosion
        AIGameFacts.Monster(3005, 0, out var hive);
        Check(() => hive != null && hive.isBoss == true && hive.immuneToPushBack == true && hive.mortar != null && hive.mortar.damage == 120 && Near(hive.mortar.impactAfterLaunchSec, 1.55f) && Near(hive.mortar.impactRadius, 1f)
            && Near(hive.mortar.cooldownMin, 4f) && Near(hive.mortar.cooldownMax, 5f) && hive.mortar.projectileId == 9300 && hive.enrage != null && Near(hive.enrage.enterAtHealthRatio, 0.6f) && Near(hive.enrage.leaveAtHealthRatio, 0.8f) && hive.phase == null,
            () => $"GF12. boss 3005: mortar damage 120, lands 1.55 s after launch in radius 1, cooldown 4-5; enrages at 60 % health (mortar {hive?.mortar?.damage}, enrage {hive?.enrage?.enterAtHealthRatio})");
        Check(() => hive != null && !hive.attacks.Exists(a => a.kind == "boss"), () => "GF12b. the boss marker components are not listed as attacks");
        AIGameFacts.Monster(3145, 0, out var hydra);
        var beam = hydra?.patternDamages.Find(p => p.pattern == "hydra.damages.beam");
        var appear = hydra?.patternDamages.Find(p => p.pattern == "hydra.damages.buriedAppear");
        Check(() => beam != null && beam.damage == 381 && appear != null && appear.damage == 88 && hydra.patternDamages.Count == 7, () => $"GF13. boss 3145 pattern damages: beam 381, buried appear 88, seven patterns (count {hydra?.patternDamages.Count})");
        AIGameFacts.Monster(355, 0, out var wall);
        var ex = wall?.explosions.Find(x => x.source == "explodeState");
        Check(() => ex != null && ex.damage == 101 && Near(ex.radius, 2f) && Near(ex.fuseSec, 2.5f) && Near(ex.delaySec, 0.2f) && Near(ex.triggerWithin, 20f) && ex.explodeOnDeath == true && wall.dumpType == "PlaceablePrefab",
            () => $"GF14. Explosives Deposit 355: explosion damage 101, radius 2, fuse 2.5 s + 0.2 s (damage {ex?.damage}, radius {ex?.radius})");

        // ---- conditions: name, Korean text frame, unit
        Check(() => AIGameFacts.Condition(2, out var slow) && slow.name == "SlowedBySlime" && slow.ko == "슬라임으로 인해 이동 속도 {0}%" && slow.unit == GameFactsUnit.Permille && slow.showsDecimal, () => "GF15. condition 2 SlowedBySlime: permille, shown with a decimal, Korean frame");
        Check(() => AIGameFacts.Condition(5, out var heal) && heal.name == "HealOverTime" && heal.unit == GameFactsUnit.TenthPerSec, () => "GF16. condition 5 HealOverTime: a tenth per second");
        Check(() => AIGameFacts.Condition(6, out var hp) && hp.unit == GameFactsUnit.Flat && AIGameFacts.Condition(23, out var harvest) && harvest.unit == GameFactsUnit.ShownDiv10 && AIGameFacts.Condition(1, out var glow) && glow.unit == GameFactsUnit.AsShown,
            () => "GF17. units: 6 flat, 23 shown ÷10, 1 as shown");
        Check(() => AIGameFacts.Condition(187, out var login) && login.name == "ImmuneToDamageAfterLogin" && login.ko == null && login.unit == GameFactsUnit.Unknown, () => "GF18. a condition with no game text and no established unit: ko null, unit Unknown");
        Check(() => !AIGameFacts.Condition(99999, out var noCond) && noCond == null && !AIGameFacts.Condition(0, out _), () => "GF19. a condition number the data does not have: false");

        // ---- step effects
        Check(() => AIGameFacts.StepEffects(132, 6, out acid) && acid.Count == 2 && acid[0].conditionId == 302 && acid[0].value == -500f && acid[0].unlessHas.Length == 1 && acid[0].unlessHas[0] == "ImmuneToSlimeSlow"
            && acid[1].conditionId == 17 && acid[1].conditionName == "AcidDamage" && acid[1].value == 12f && acid[1].durationSec == null,
            () => $"GF20. acid slime ground (groundSlime 132, LarvaHive 6): slow −500 and AcidDamage 12 (effects {acid.Count})");
        Check(() => AIGameFacts.StepEffects(132, 3, out lava) && lava.Count == 2 && lava[1].conditionId == 29 && lava[1].value == 40f && Near(lava[1].durationSec, 8.4f), () => "GF21. lava slime ground (132, Lava 3): Burning 40 for 8.4 s");
        Check(() => AIGameFacts.StepEffects(46, 0, out var dirt) && dirt.Count == 0, () => "GF22. plain dirt ground (46, 0): known, no effect");
        Check(() => !AIGameFacts.StepEffects(9999, 0, out var noTile) && noTile.Count == 0, () => "GF23. a tile the data does not have: false (the empty list says nothing)");

        // ---- names
        Check(() => AIGameFacts.Name(3050, 0, out string cavName) && cavName == "동굴인" && AIGameFacts.Name(3061, 0, out string scoutName) && scoutName == "동굴인 척후병", () => "GF24. Korean names from the dump: 3050 동굴인, 3061 동굴인 척후병");
        Check(() => !AIGameFacts.Name(987654, 0, out string noName) && noName == null, () => "GF25. no name in the dump: false, not a made-up one");

        // ================= review round 2 (2026-11-10): every column of the lookup, the marks, a cut payload =================
        // ---- attack columns that a swap would move
        AIGameFacts.Monster(3157, 0, out var core);
        var coreRange = core?.attacks.Find(a => a.kind == "range");
        Check(() => coreRange != null && coreRange.disabled == true && coreRange.projectileId == 9259 && coreRange.projectileVariation == 0 && coreRange.damage == 338 && Near(coreRange.rangeMin, 1f) && Near(coreRange.rangeMax, 30f) && Near(coreRange.end, 2f),
            () => $"GF30. the range attack of 3157 is switched off in the game data: disabled true, projectile 9259 variation 0 (disabled {coreRange?.disabled}, variation {coreRange?.projectileVariation})");
        Check(() => shroom != null && Near(shroom.chargeCollideSec, 1f) && Near(shroom.chargeEndAttackSec, 0f) && Near(shroom.chargeVulnerableSec, 0f) && Near(brute.chargeCollideSec, 0.8f) && Near(brute.chargeEndAttackSec, 0.8f),
            () => $"GF31. charge extras: Shrooman collide 1 / end attack 0 / vulnerable 0, Brute collide 0.8 / end attack 0.8 (collide {shroom?.chargeCollideSec}, end {shroom?.chargeEndAttackSec})");
        Check(() => scout != null && scout.hitAt == null && scout.end == 0f && scout.hitRadius == null && cav.end == null && Near(scout.active, 0.2f), () => "GF32. columns stay apart: the scout has end 0 and no hit time / radius, the Caveling has end null");

        // ---- flags, each on its own object
        AIGameFacts.Monster(3092, 0, out var beamObj);
        Check(() => beamObj != null && beamObj.cantBeAttackedByNonPlayers == true && beamObj.immuneToPushBack == false && beamObj.immuneToRangedDamage == false && beamObj.nonHittable == false && beamObj.isBoss == null && beamObj.isEnemy == false,
            () => "GF33. 3092: only cantBeAttackedByNonPlayers is set; isBoss is not covered (null)");
        Check(() => hive != null && hive.immuneToPushBack == true && hive.immuneToRangedDamage == false && hive.cantBeAttackedByNonPlayers == false && hive.nonHittable == false && hive.immuneToDamageDefault == null,
            () => "GF34. boss 3005: only immuneToPushBack is set, no ImmuneToDamage component");
        AIGameFacts.Monster(3131, 0, out var scarab);
        Check(() => scarab != null && scarab.immuneToPushBack == true && scarab.immuneToRangedDamage == false && scarab.cantBeAttackedByNonPlayers == true && scarab.nonHittable == false, () => "GF35. boss 3131: immuneToPushBack and cantBeAttackedByNonPlayers, not the other two");
        AIGameFacts.Monster(3183, 0, out var cicada);
        Check(() => cicada != null && cicada.immuneToDamageDefault == "Immune" && c.immuneToDamageDefault == null, () => "GF36. 3183 starts immune to damage (immuneToDamageDefault Immune); the Caveling has no such component");
        Check(() => pet != null && Near(pet.walkTilesPerSec, 5f) && Near(pet.wanderTilesPerSec, 2.5f) && pet.chaseTilesPerSec == null && pet.isBoss == null, () => $"GF37. pet 1247 walks 5 and wanders 2.5 tiles/s (walk {pet?.walkTilesPerSec}, wander {pet?.wanderTilesPerSec})");
        AIGameFacts.Monster(1270, 0, out var pet2);
        Check(() => pet2 != null && pet2.chaseNeverGivesUp == true && pet2.chaseDisabled == false && pet2.chaseGiveUpMinSec == null && pet2.chaseGiveUpMaxSec == null && Near(pet2.chaseStartDistance, 8f),
            () => "GF38. pet 1270 never gives up the chase, chase not disabled, no give-up time");
        Check(() => core != null && core.chaseNeverGivesUp == false && core.chaseDisabled == true && Near(core.chaseGiveUpMinSec, 7f) && Near(core.chaseGiveUpMaxSec, 10f) && Near(core.chaseStartDistance, 20f) && Near(core.walkTilesPerSec, 4f) && core.wanderTilesPerSec == null,
            () => "GF39. boss 3157: chase disabled, gives up after 7-10 s, starts at 20 tiles, no wander speed");
        Check(() => b != null && b.hasDamageCap == true && Near(b.walkTilesPerSec, 0.5f) && Near(b.wanderTilesPerSec, 0.5f), () => "GF39b. Shrooman Brute walks / wanders 0.5 tiles/s");

        // ---- mortar: every field
        AIGameFacts.Monster(3058, 0, out var shaman);
        var sm = shaman?.mortar;
        Check(() => sm != null && sm.damage == 60 && Near(sm.impactAfterLaunchSec, 2.85f) && Near(sm.impactRadius, 1f) && Near(sm.cooldownMin, 8f) && Near(sm.cooldownMax, 8f) && Near(sm.tell, 0.1f) && sm.shotsMin == 12 && sm.shotsMax == 12
            && Near(sm.targetDistanceMin, 0f) && Near(sm.targetDistanceMax, 15f) && sm.projectileId == 9302 && sm.projectileVariation == 0 && Near(sm.onlyWhenHealthRatioAtMost, 0.99f) && !sm.runtimeMayDiffer && sm.difficulty == GameFactsDifficulty.Scaled,
            () => $"GF40. boss 3058 mortar: 60, lands 2.85 s, radius 1, cooldown 8, tell 0.1, 12 shots, target 0-15, projectile 9302, below 99 % health (tell {sm?.tell}, shots {sm?.shotsMin}, health {sm?.onlyWhenHealthRatioAtMost})");
        AIGameFacts.Monster(3023, 0, out var slimeBoss);
        var bm = slimeBoss?.mortar;
        Check(() => bm != null && bm.damage == 80 && Near(bm.cooldownMin, 10f) && Near(bm.cooldownMax, 20f) && bm.shotsMin == 12 && bm.shotsMax == 14 && Near(bm.onlyWhenHealthRatioAtMost, 0.9f) && Near(bm.tell, 0.1f) && Near(bm.targetDistanceMax, 15f),
            () => $"GF41. boss 3023 mortar: cooldown 10-20, 12-14 shots, below 90 % health (shots {bm?.shotsMin}-{bm?.shotsMax})");
        Check(() => hive != null && Near(hive.mortar.tell, 0.4f) && hive.mortar.shotsMin == 1 && hive.mortar.shotsMax == 1 && Near(hive.mortar.targetDistanceMin, 0f) && Near(hive.mortar.targetDistanceMax, 15f) && Near(hive.mortar.onlyWhenHealthRatioAtMost, 1f) && hive.mortar.projectileVariation == 0,
            () => "GF42. boss 3005 mortar: tell 0.4, 1 shot, target 0-15, always (health ratio 1)");
        AIGameFacts.Monster(3192, 0, out var robot);
        var robotShot = robot?.attacks.Find(a => a.kind == "mortar");
        Check(() => robot != null && robot.mortar != null && robot.mortar.projectileId == null && robot.mortar.projectileVariation == null && robot.mortar.impactRadius == null && robot.mortar.damage == 192 && robot.mortar.shotsMin == 0
            && robotShot != null && robotShot.projectileId == null && robotShot.projectileVariation == null && robot.mortar.runtimeMayDiffer && robotShot.runtimeMayDiffer,
            () => $"GF43. the mortar of 3192 has no static projectile: null in the mortar record and on the attack, not 0, and its damage / times may differ while the game runs (record {robot?.mortar?.projectileId?.ToString() ?? "null"})");

        // ---- phase / enrage
        Check(() => shaman != null && shaman.phase != null && Near(shaman.phase.phase1AtHealthRatio, 0.5f) && Near(shaman.phase.transitionSec, 4f) && Near(shaman.phase.invulnerableSec, 3.5f) && shaman.enrage == null,
            () => $"GF44. boss 3058 phase: at 50 % health, transition 4 s, invulnerable 3.5 s; no enrage (phase {(shaman?.phase == null ? "null" : "read")})");
        Check(() => core != null && core.phase != null && Near(core.phase.transitionSec, 10f) && Near(core.phase.invulnerableSec, 10f), () => "GF44b. boss 3157 phase: transition 10 s, invulnerable 10 s");
        Check(() => hive != null && Near(hive.enrage.stateSec, 2f) && slimeBoss != null && Near(slimeBoss.enrage.enterAtHealthRatio, 0.3f) && Near(slimeBoss.enrage.leaveAtHealthRatio, 0.5f) && Near(slimeBoss.enrage.stateSec, 2f), () => "GF45. enrage: 3005 state 2 s; 3023 enters at 30 %, leaves at 50 %, state 2 s");
        AIGameFacts.Monster(3190, 0, out var robotBoss);
        Check(() => robotBoss != null && Near(robotBoss.enrage.enterAtHealthRatio, 0.5f) && Near(robotBoss.enrage.leaveAtHealthRatio, 0.7f) && Near(robotBoss.enrage.stateSec, 0.5f), () => "GF45b. boss 3190 enrage: 50 % / 70 %, state 0.5 s");

        // ---- pattern damages and explosion rows
        AIGameFacts.Monster(1352, 0, out var minion);
        var touchPattern = minion?.patternDamages.Find(p => p.pattern == "touch.damage");
        Check(() => touchPattern != null && touchPattern.damage == null && touchPattern.difficulty == GameFactsDifficulty.Fixed, () => "GF46. the pattern damage set while the game runs (1352 touch.damage) is null, not 0");
        var minionBomb = minion?.explosions.Find(x => x.source == "explosive");
        Check(() => minion != null && minion.explosions.Count == 1 && minionBomb != null && minionBomb.damage == 289 && Near(minionBomb.radius, 2f) && Near(minionBomb.delaySec, 0.1f) && minionBomb.fuseSec == null && minionBomb.triggerWithin == null && minionBomb.explodeOnDeath == null,
            () => $"GF47. the explosive row of 1352: damage 289, radius 2, delay 0.1 s, no fuse (rows {minion?.explosions.Count})");
        AIGameFacts.Monster(2210, 0, out var boom);
        Check(() => boom != null && boom.explosions.Count == 1 && boom.explosions[0].source == "explosion" && boom.explosions[0].damage == null && Near(boom.explosions[0].radius, 2f) && boom.explosions[0].delaySec == null && boom.dumpType == "NonUsable",
            () => "GF48. the explosion object 2210: an explosion row with radius 2 and no damage of its own");
        Check(() => ex != null && ex.source == "explodeState" && wall.explosions.Count == 1 && wall.attacks.Count == 1 && wall.attacks[0].kind == "explode" && wall.attacks[0].damage == 101, () => "GF48b. 355: one explodeState row beside its explode attack");

        // ---- marks: switched off, may differ while the game runs, difficulty
        AIGameFacts.Monster(3154, 0, out var seg);
        var segAttack = seg?.attacks.Find(a => a.kind == "snake"); var segPattern = seg?.patternDamages.Find(p => p.pattern == "snake.damage");
        Check(() => segAttack != null && segAttack.disabled == true && segAttack.damage == 189 && segPattern != null && segPattern.disabled == true && segPattern.damage == 189, () => "GF49. the snake contact damage of 3154 is switched off (disableDamage): disabled on the attack and on the pattern, the value kept");
        AIGameFacts.Monster(3181, 0, out var cic);
        var cicSnake = cic?.patternDamages.Find(p => p.pattern == "snake.damage"); var cicCharge = cic?.attacks.Find(a => a.kind == "charge");
        Check(() => cicSnake != null && cicSnake.disabled == true && cicCharge != null && cicCharge.disabled == null && cicCharge.damage == 226, () => "GF49b. 3181: the snake damage is off, its charge has no off switch (null)");
        Check(() => cav.disabled == null && scout.disabled == false && beam.disabled == null, () => "GF49c. off switch: melee has none (null), a live range attack is false, a hydra pattern has none (null)");
        AIGameFacts.Monster(3080, 0, out var plant);
        var plantHit = plant?.patternDamages.Find(p => p.pattern == "continuous.damage");
        Check(() => plantHit != null && plantHit.damage == 32 && plantHit.runtimeMayDiffer && plantHit.difficulty == GameFactsDifficulty.Fixed && plant.isEnemy == true,
            () => "GF50. 3080 continuous damage 32: may differ while the game runs (per-level entity), and no difficulty multiplier although it is an enemy");
        AIGameFacts.Monster(6612, 1, out var worm);
        var wormHit = worm?.patternDamages.Find(p => p.pattern == "continuous.damage");
        Check(() => wormHit != null && wormHit.damage == 224 && wormHit.runtimeMayDiffer && wormHit.difficulty == GameFactsDifficulty.Fixed, () => "GF50b. 6612:1 continuous damage 224: the same marks");
        var scarabShot = scarab?.attacks.Find(a => a.kind == "mortar"); var scarabRange = scarab?.attacks.Find(a => a.kind == "range");
        Check(() => scarab != null && scarab.mortar.runtimeMayDiffer && scarabShot != null && scarabShot.runtimeMayDiffer && scarabRange != null && !scarabRange.runtimeMayDiffer && !hive.mortar.runtimeMayDiffer && !hive.attacks.Find(a => a.kind == "mortar").runtimeMayDiffer,
            () => "GF51. the mortar of boss 3131 is rewritten by its boss system (may differ) on the record and the attack; its range attack and the mortar of boss 3005 are not marked");
        AIGameFacts.Monster(9016, 0, out var shell);
        Check(() => shell != null && shell.explosions.Count == 1 && shell.explosions[0].runtimeMayDiffer && shell.explosions[0].damage == 288 && Near(shell.explosions[0].radius, 1.5f) && !minionBomb.runtimeMayDiffer && !ex.runtimeMayDiffer,
            () => "GF52. the projectile explosive 9016 (288, radius 1.5) may differ while the game runs; those of 1352 and 355 are not marked");
        Check(() => cav.difficulty == GameFactsDifficulty.Scaled && slime.difficulty == GameFactsDifficulty.Scaled && scout.difficulty == GameFactsDifficulty.Scaled && brute.difficulty == GameFactsDifficulty.Scaled && hive.mortar.difficulty == GameFactsDifficulty.Scaled,
            () => "GF53. difficulty: the melee / jump / range / charge / mortar damage of an enemy is scaled");
        var petShot = pet2?.attacks.Find(a => a.kind == "range");
        Check(() => petShot != null && petShot.damage == 184 && petShot.difficulty == GameFactsDifficulty.Fixed && petShot.rangeUnlimited == true && petShot.rangeMax == null && touch.difficulty == GameFactsDifficulty.Fixed
            && ex.difficulty == GameFactsDifficulty.Fixed && minionBomb.difficulty == GameFactsDifficulty.Fixed && boom.explosions[0].difficulty == GameFactsDifficulty.Fixed,
            () => "GF54. difficulty: the range attack of a pet (not an enemy), contact damage, the explosions of a non-enemy are fixed");
        Check(() => beam.difficulty == GameFactsDifficulty.Scaled && appear.difficulty == GameFactsDifficulty.Scaled && cicada.patternDamages.Find(p => p.pattern == "giantCicada.armSlamDamage").difficulty == GameFactsDifficulty.Scaled && !beam.runtimeMayDiffer && segPattern.difficulty == GameFactsDifficulty.Fixed && cicSnake.difficulty == GameFactsDifficulty.Scaled,
            () => "GF55. difficulty: a boss converter scales its own pattern damages on an enemy (hydra beam / buried appear, giant cicada arm slam); a snake damage follows the object (3154 not an enemy: fixed, 3181 enemy: scaled)");

        // ---- step effects: who is left out, the rule of the value
        Check(() => acid[0].exclude == "투사체·박격포탄" && acid[0].note == "×(1 − ReducedImpactOfSlowedBySlime/100), 반올림" && acid[1].exclude == "펫·소환수" && acid[1].note == "" && acid[0].conditionName == "SlowedByGroundSlime" && acid[0].durationSec == null,
            () => $"GF56. acid slime ground: the slow leaves out 투사체·박격포탄 and carries its value rule, the acid leaves out 펫·소환수 (exclude {acid[0].exclude}, note {acid[0].note})");
        Check(() => lava[1].note == "현재 Burning 값이 40 미만일 때만 새로 건다" && lava[1].unlessHas.Length == 1 && lava[1].unlessHas[0] == "ImmuneToBurning" && lava[1].exclude == "펫·소환수", () => "GF57. lava slime ground: the note of Burning and its immunity");
        Check(() => AIGameFacts.StepEffects(46, 9, out var mold) && mold.Count == 1 && mold[0].conditionId == 35 && mold[0].value == -70f && mold[0].durationSec == 0f && mold[0].exclude == "", () => "GF58. mold ground (46, Mold 9): InfectedWithMold −70, duration 0 (until removed), no one left out");

        // ---- names: the exact variation only
        Check(() => !AIGameFacts.Name(3050, 7, out string wrongVar) && wrongVar == null && !AIGameFacts.Name(3061, 1, out _), () => "GF59. a name is not answered for another variation (3050:7, 3061:1)");

        // ---- a payload that does not read is an error, not an empty table
        string whole = Unpack(AIGameFactsData.Packed);
        Check(() => AIGameFacts.TryLoad(AIGameFactsData.Packed, out int all) == null && all == AIGameFacts.MonsterCount && whole.EndsWith("\n") && whole.StartsWith("#\t3\t"), () => "GF60. the real payload reads without an error");
        string cut = whole.Substring(0, whole.LastIndexOf("\nM\t") + 1);
        string errCut = AIGameFacts.TryLoad(Pack(cut), out int nCut);
        Check(() => errCut != null && nCut == 0, () => $"GF61. a payload cut at a line boundary (no end line) is an error with no records ({errCut ?? "no error"}, records {nCut})");
        string errEmpty = AIGameFacts.TryLoad(Pack(""), out int nEmpty);
        Check(() => errEmpty != null && nEmpty == 0, () => $"GF62. an empty payload is an error ({errEmpty ?? "no error"})");
        int drop = whole.IndexOf("\nN\t");
        string errShort = AIGameFacts.TryLoad(Pack(whole.Substring(0, drop + 1) + whole.Substring(whole.IndexOf('\n', drop + 1) + 1)), out int nShort);
        Check(() => errShort != null && nShort == 0, () => $"GF63. a payload with one line missing does not match the count of its end line ({errShort ?? "no error"})");
        Check(() => AIGameFacts.TryLoad("not base64 !!", out int nBad) != null && nBad == 0 && AIGameFacts.TryLoad(Convert.ToBase64String(new byte[] { 1, 2, 3, 4 }), out _) != null, () => "GF64. a payload that does not unpack (not base64, not gzip) is an error");
        Check(() => AIGameFacts.TryLoad(Pack(whole.Replace("#\t3\t", "#\t9\t")), out _) != null && AIGameFacts.TryLoad(Pack(whole.Substring(whole.IndexOf('\n') + 1)), out _) != null, () => "GF65. another payload version, or no header line, is an error");

        // ================= review round 3 (2026-11-10): a hand-made payload — codes and frame the real data does not exercise =================
        // (the record lines are those of Tools/game-facts/model.test.mjs, object 1:0)
        string[] hand =
        {
            "M\t1\t0\tCreature\t1\t0\t1\t1\t0\t1\t0\tImmune\t5\t2.5\t6\t8\t0\t7\t10\t1\t1\t1",
            "A\tray\t8\tlevel\t\t\t\t\t\t\t\t\t\t\t\t\t\t\t0\tF",
            "P\tnewBoss.slamDamage\t5\t\t0\t",
            "X\texplodeState\t40\t3\t0.2\t2.5\t20\t1\t0\tS",
            "X\texplosive\t60\t2\t0.1\t\t\t\t0\tE",
        };
        string body = string.Join("\n", hand) + "\n";
        string good = "#\t3\thandmade\n" + body + "$\t" + (hand.Length + 1) + "\n";
        var hm = AIGameFacts.TryLoadMonster(Pack(good), 1, 0);
        Check(() => AIGameFacts.TryLoad(Pack(good), out int nHand) == null && nHand == 1 && hm != null, () => "GF70. a hand-made payload (header, five record lines, end line) reads");
        Check(() => hm.explosions.Count == 2 && hm.explosions[1].source == "explosive" && hm.explosions[1].difficulty == GameFactsDifficulty.EnemyDoubled && hm.explosions[1].damage == 60
            && hm.explosions[0].difficulty == GameFactsDifficulty.Scaled && hm.explosions[0].explodeOnDeath == true,
            () => $"GF71. code E is EnemyDoubled (the explosive of an enemy), not Scaled ({(hm == null || hm.explosions.Count < 2 ? "no row" : hm.explosions[1].difficulty.ToString())})");
        Check(() => hm.attacks.Count == 1 && hm.attacks[0].kind == "ray" && hm.attacks[0].difficulty == GameFactsDifficulty.Fixed && hm.patternDamages.Count == 1 && hm.patternDamages[0].difficulty == GameFactsDifficulty.Unknown && hm.patternDamages[0].damage == 5,
            () => "GF72. code F is Fixed (a ray on an enemy), an empty code is Unknown");
        Check(() => hm.immuneToDamageDefault == "Immune" && hm.hasDamageCap == true && hm.maxDamagePerHit == 1 && hm.chaseDisabled == true && hm.chaseNeverGivesUp == false && hm.isBoss == true && hm.cantBeAttackedByNonPlayers == true && hm.immuneToRangedDamage == false,
            () => "GF73. the hand-made record line reads as written");
        string noHeader = body + "$\t" + hand.Length + "\n";
        string errNoHeader = AIGameFacts.TryLoad(Pack(noHeader), out int nNoHeader);
        Check(() => errNoHeader != null && nNoHeader == 0, () => $"GF74. no header line, the end line's count right: still an error ({errNoHeader ?? "no error"})");
        string errAfter = AIGameFacts.TryLoad(Pack(good + "N\t1\t0\tx\n"), out int nAfter);
        Check(() => errAfter != null && nAfter == 0, () => $"GF75. a line after the end line is an error ({errAfter ?? "no error"})");
        string errAfterReal = AIGameFacts.TryLoad(Pack(whole + "N\t1\t0\tx\n"), out _);
        Check(() => errAfterReal != null, () => "GF75b. the real payload with a line after its end line is an error");
        Check(() => AIGameFacts.TryLoad(Pack(good.Replace("#\t3\t", "#\t2\t")), out _) != null, () => "GF75c. a payload of the old format 2 (no projectile line) is an error, not read as 3");

        // ================= 2026-11-13 전투스크립트-조사: a range attack's projectile (J line) =================
        // speed = the projectile's MovementSpeed × the attack's speedMultiplier, tiles/s; null when it changes in flight
        Check(() => scout != null && scout.hasProjectile && Near(scout.projectileTilesPerSec, 12f) && !scout.projectileSpeedVaries && Near(scout.projectileLifetimeSec, 10f) && Near(scout.projectileHitRadius, 0.2f) && scout.projectileHoming == false,
            () => $"GF80. Caveling Skirmisher 3061: its spear (9242) flies 12 tiles/s for 10 s, hit radius 0.2, not homing (speed {scout?.projectileTilesPerSec}, lifetime {scout?.projectileLifetimeSec})");
        Check(() => cav != null && !cav.hasProjectile && cav.projectileTilesPerSec == null && cav.projectileLifetimeSec == null && cav.projectileHoming == null, () => "GF81. a melee attack has no projectile record (all null)");
        AIGameFacts.Monster(3159, 0, out var slowShooter);
        var slowShot = slowShooter?.attacks.Find(a => a.kind == "range");
        Check(() => slowShot != null && slowShot.hasProjectile && Near(slowShot.projectileTilesPerSec, 1.95f) && Near(slowShot.projectileLifetimeSec, 3f) && slowShot.hits == 5,
            () => $"GF82. 3159: projectile speed 13 × speedMultiplier 0.15 = 1.95 tiles/s, lifetime 3 s, 5 shots (speed {slowShot?.projectileTilesPerSec})");
        AIGameFacts.Monster(3105, 0, out var crab);
        var crabShot = crab?.attacks.Find(a => a.kind == "range");
        Check(() => crabShot != null && crabShot.hasProjectile && crabShot.projectileTilesPerSec == null && crabShot.projectileSpeedVaries && Near(crabShot.projectileLifetimeSec, 10f) && Near(crabShot.projectileHitRadius, 0.3f),
            () => $"GF83. Bubble Crab 3105: its bubble (9224) has a speed curve: no single speed (null), varies, lifetime 10, radius 0.3 (speed {crabShot?.projectileTilesPerSec?.ToString() ?? "null"})");
        Check(() => coreRange != null && coreRange.hasProjectile && coreRange.projectileHoming == true && coreRange.projectileSpeedVaries, () => "GF84. boss 3157: its projectile follows the target (homing) and has a speed curve");
    }

    static string Unpack(string packed)
    {
        using (var bytes = new System.IO.MemoryStream(Convert.FromBase64String(packed)))
        using (var zip = new System.IO.Compression.GZipStream(bytes, System.IO.Compression.CompressionMode.Decompress))
        using (var reader = new System.IO.StreamReader(zip, System.Text.Encoding.UTF8))
            return reader.ReadToEnd();
    }
    static string Pack(string text)
    {
        using (var bytes = new System.IO.MemoryStream())
        {
            using (var zip = new System.IO.Compression.GZipStream(bytes, System.IO.Compression.CompressionMode.Compress, true))
            {
                byte[] raw = new System.Text.UTF8Encoding(false).GetBytes(text);
                zip.Write(raw, 0, raw.Length);
            }
            return Convert.ToBase64String(bytes.ToArray());
        }
    }
}
