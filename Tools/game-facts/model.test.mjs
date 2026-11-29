// The conversion rules of model.mjs, pinned on a small fixed input (gate game-facts-rules): `build.mjs --check` only
// says the generated file follows the rules — this says what the rules are. The expected lines are written by hand
// from the rules' description (README.md "Rules the data keeps"); "^" stands for the tab.
//   node Tools/game-facts/model.test.mjs
import { buildModel, bodyLines, encode, contentHash, liveAttackFacts, FORMAT } from './model.mjs';
import { isSkip, duplicateKeys } from './inputs.mjs';

let ok = 0, fail = 0;
const check = (cond, what) => { console.log(`  [${cond ? 'OK' : 'FAIL'}] ${what}`); if (cond) ok++; else fail++; };

const summary = (o) => ({ tell: null, active: null, hitAt: null, end: null, cooldown: [null, null], range: null, hitRadius: null, hits: 1, ...o });
const fixture = () => ({
  bundles: {
    attacks: {
      objects: [
        { id: 1, var: 0, type: 'Creature', enemy: true, flying: false, boss: true, attacks: [
          { class: 'MeleeAttackStateAuthoring', kind: 'melee', damage: 10, damageRule: 'level', summary: summary({ tell: 0.3, active: 0.4, hitAt: 0.05, cooldown: [1, 3], range: 1.5, hitRadius: 0.6 }), raw: {} },
          { class: 'RangeAttackStateAuthoring', kind: 'range', damage: 11, damageRule: 'level', summary: summary({ tell: 0.5, active: 0.2, end: 0, cooldown: [2, 3], range: [1, null], hits: 3 }), raw: { projectileID: 9, projectileVariation: 2, disabled: 1, speedMultiplier: 0.5, projectileFollowsTarget: 1, modifyBaseSpeedByTargetDistance: 0 } },
          { class: 'RangeAttackStateAuthoring', kind: 'range', damage: 12, damageRule: 'authored', summary: summary({ range: [0, 15] }), raw: { projectileID: 0, projectileVariation: 0, disabled: 0 } },
          { class: 'ChargeAttackStateAuthoring', kind: 'charge', damage: 13, damageRule: 'level', summary: summary({ tell: 1, active: 3, end: 0.8, cooldown: [1, 1], range: 0, hitRadius: 0.5, charge: { collideDuration: 1, vulnerabilityDuration: 2, endChargeAttackDuration: 0.8, moveSpeedMultiplier: 8 } }), raw: {} },
          { class: 'ChargeAttackStateAuthoring', kind: 'charge', damage: 14, damageRule: 'level', summary: summary({ range: 6, charge: { collideDuration: 0, vulnerabilityDuration: 0, endChargeAttackDuration: 0, moveSpeedMultiplier: 3 } }), raw: {} },
          { class: 'SnakeMovementStateAuthoring', kind: 'snake', damage: 15, damageRule: 'level', raw: { disableDamage: 1 } },
          { class: 'ShootMortarProjectileStateAuthoring', kind: 'mortar', damage: 16, damageRule: 'other', raw: { mortarProjectileID: 0 } },
          { class: 'BossAuthoring', kind: 'boss', damage: null, damageRule: 'unknown', raw: {} },
          { class: 'HydraBossAuthoring', kind: 'boss', damage: null, damageRule: 'unknown', raw: {} },
          { class: 'TouchAttackAuthoring', kind: 'touch', damage: null, damageRule: 'other', raw: {} },
          { class: 'RayAttackStateAuthoring', kind: 'ray', damage: 8, damageRule: 'level', raw: {} },
        ] },
        { id: 2, var: 3, type: 'Pet', enemy: false, flying: true, boss: false, attacks: [
          { class: 'JumpAttackStateAuthoring', kind: 'jump', damage: 20, damageRule: 'level', summary: summary({ tell: 0.55, range: 1.7321 }), raw: {} },
          { class: 'RangeAttackStateAuthoring', kind: 'range', damage: 23, damageRule: 'level', summary: summary({ range: [0, 8] }), raw: { projectileID: 10, projectileVariation: 0, disabled: 0, speedMultiplier: 1, projectileFollowsTarget: 0 } },
          { class: 'RangeAttackStateAuthoring', kind: 'range', damage: 24, damageRule: 'level', summary: summary({ range: [0, 8] }), raw: { projectileID: 11, projectileVariation: 0, disabled: 0, speedMultiplier: 1, projectileFollowsTarget: 0 } },
          { class: 'RangeAttackStateAuthoring', kind: 'range', damage: 25, damageRule: 'level', summary: summary({ range: [0, 8] }), raw: { projectileID: 12, projectileVariation: 0, disabled: 0, speedMultiplier: 2, projectileFollowsTarget: 0, modifyBaseSpeedByTargetDistance: 1 } },
          { class: 'ShootMortarProjectileStateAuthoring', kind: 'mortar', damage: 21, damageRule: 'other', raw: { mortarProjectileID: 77 } },
        ] },
      ],
      // projectiles: 9:2 a fixed speed; 10:0 a speed curve; 12:0 fixed itself but shot with a speed set by the target's
      // distance; 11:0 not found (no record); 9:0 another variation of 9 (must not be picked for 9:2)
      projectiles: [
        { id: 9, var: 2, speed: 12, lifetime: 10, raw: { damageRadius: 0.2, useSpeedCurve: 0, pingPongDuration: 0, zigZag: 0 } },
        { id: 9, var: 0, speed: 99, lifetime: 1, raw: { damageRadius: 9 } },
        { id: 10, var: 0, speed: 4, lifetime: 2.5, raw: { damageRadius: 0.3, useSpeedCurve: 1 } },
        { id: 12, var: 0, speed: 5, lifetime: 3, raw: { damageRadius: 0.5, useSpeedCurve: 0 } },
      ],
      unresolved: [{ id: 5, var: 1, class: '(object)', reason: 'duplicate_object_key', detail: 'objects.json에 5:1가 3개(…)' }],
    },
    special: {
      objects: [
        { id: 1, var: 0, type: 'Creature', duplicateKey: false, ref: { areaLevel: 3, enemy: true }, facts: {
          boss: { isMainStoryBoss: true },
          mortarShot: { damage: 16, tileDamage: 99, projectile: { id: 0, name: 'None', variation: 0, impactRadiusTiles: null }, anticipationSec: 0.4, impactAfterLaunchSec: 1.55, cooldownSec: [4, 5], shotsPerUse: [6, 10], targetDistanceTiles: [2, 20], onlyWhenHealthRatioAtMost: 0.9 },
          snake: { damage: 15, damageRule: 'level', damageDisabled: true, pushbackForce: 2 },
          continuous: { damage: 4, damageRule: 'level_x20', damageEffect: { v: 0, name: 'None' } },
          hydra: { damages: { beam: 9, iceShardMortar: 0 }, damageRule: 'level' },
          coreBoss: { whirlwindProjectileDamage: 27, orbCount: 3 },
          ray: { damage: 8, lengthTiles: 4 },
          newBoss: { slamDamage: 5 },
          touch: { damage: null, hitRadiusTiles: 1 },
          damageObject: { creatureDamage: 10, tileDamage: 500 },
          explosive: { damage: 60, damageBeforeEnemyX2: 30, tileDamage: 70, explosion: { id: 8, radiusTiles: 2 }, explosionDelaySec: 0.1 },
          explodeState: { damage: 40, tileDamage: 80, explosion: { id: 8, radiusTiles: 3 }, explosionDelaySec: 0.2, fuseSec: 2.5, triggerWithinTiles: 20, explodeOnDeath: true },
          enrage: { enterAtHealthRatio: 0.6, leaveAtHealthRatio: 0.8, stateSec: 2 },
          phase: { phase1AtHealthRatio: 0.5, transitionSec: 4, invulnerableSec: 3.5 },
          sequenceExplosive: { charges: [{ count: 2, damage: 999 }] },
        } },
        { id: 2, var: 3, type: 'Pet', duplicateKey: false, ref: { areaLevel: 1, enemy: false }, facts: {
          mortarShot: { damage: 21, projectile: { id: 77, name: 'Shell', variation: 1, impactRadiusTiles: 1.5 }, anticipationSec: 0, impactAfterLaunchSec: 1, cooldownSec: [1, 1], shotsPerUse: [1, 1], targetDistanceTiles: [0, 10], onlyWhenHealthRatioAtMost: 1 },
          snake: { damage: 22, damageDisabled: false },
          explosive: { damage: 30, damageBeforeEnemyX2: 30, explosion: { id: 8, radiusTiles: 2 }, explosionDelaySec: 0.1 },
        } },
        { id: 8, var: 0, type: 'NonUsable', duplicateKey: false, ref: { areaLevel: null, enemy: false }, facts: { explosion: { radiusTiles: 2, damageDefault: 50, tileDamageDefault: 60 } } },
        { id: 6, var: 0, type: 'Creature', duplicateKey: true, ref: { enemy: true }, facts: { continuous: { damage: 1 } } },
        { id: 6, var: 0, type: 'Creature', duplicateKey: true, ref: { enemy: true }, facts: { continuous: { damage: 2 } } },
      ],
      unresolved: [
        { id: 1, var: 0, class: 'AttackContinuouslyAuthoring', reason: 'damage_per_level_entity', detail: 'x' },
        { id: 1, var: 0, class: 'ShootMortarProjectileStateAuthoring', reason: 'runtime_override_by_boss_system', detail: 'x' },
        { id: 2, var: 3, class: 'ExplosiveAuthoring', reason: 'damage_per_level_entity', detail: 'x' },
        { id: 2, var: 3, class: 'ShootMortarProjectileStateAuthoring', reason: 'projectile_not_set_statically', detail: 'x' },
        { id: 6, var: 0, class: 'AttackContinuouslyAuthoring', reason: 'damage_per_level_entity', detail: 'x' },
        { id: 1, var: 0, class: 'TouchAttackAuthoring', reason: 'damage_source_runtime', detail: 'x' },
      ],
    },
    behaviour: {
      objects: [
        { id: 1, var: 0, type: 'Creature', creature: true, duplicateKey: false, facts: { isEnemy: true, immuneToPushBack: true, cantBeAttackedByNonPlayers: true, immuneToDamageDefault: { id: 1, name: 'Immune' },
          speedTilesPerSec: 5, wanderTilesPerSec: 2.5, chaseTilesPerSec: 6, chaseStartDistance: 8, chaseNeverGivesUp: false, chaseGiveUpAfterSec: [7, 10], chaseDisabled: true, maxDamagePerHit: 1 } },
        { id: 2, var: 3, type: 'Pet', creature: true, duplicateKey: false, facts: { isFlying: true, immuneToRangedDamage: true, nonHittable: true, speedTilesPerSec: 1, chaseNeverGivesUp: true, chaseGiveUpAfterSec: null, chaseDisabled: false, maxDamagePerHit: null } },
        { id: 3, var: 0, type: 'PlaceablePrefab', creature: false, duplicateKey: false, facts: { faction: { id: 2 } } },
        { id: 4, var: 0, type: 'Critter', creature: true, duplicateKey: false, facts: {} },
        { id: 8, var: 0, type: 'NonUsable', creature: false, duplicateKey: false, facts: {} },
      ],
      unresolved: [],
    },
    tiles: {
      objects: [
        { id: 50, var: 0, duplicateKey: false, facts: { tile: { tileType: { value: 132, name: 'groundSlime' }, tileset: { value: 6, name: 'LarvaHive' } }, stepEffects: [
          { condition: { id: 302, name: 'Slow' }, value: -500, valueNote: 'rule A', note: 'rule B', unlessHas: ['ImmuneA', 'ImmuneB'], exclude: 'shells' },
          { condition: { id: 17, name: 'Acid' }, value: 12, durationSec: 0, unlessHas: [], exclude: null },
        ] } },
        { id: 51, var: 0, duplicateKey: false, facts: { tile: { tileType: { value: 46, name: 'ground' }, tileset: { value: 0, name: 'Dirt' } }, stepEffects: [] } },
        { id: 52, var: 0, duplicateKey: false, facts: { tile: { tileType: { value: 46, name: 'ground' }, tileset: { value: 0, name: 'Dirt' } }, stepEffects: [] } },
        { id: 53, var: 0, duplicateKey: false, facts: { mineable: {} } },
        { id: 60, var: 0, duplicateKey: true, facts: { tile: { tileType: { value: 99, name: 'dupTile' }, tileset: { value: 1, name: 'Stone' } }, stepEffects: [{ condition: { id: 1, name: 'X' }, value: 1 }] } },
        { id: 60, var: 0, duplicateKey: true, facts: { tile: { tileType: { value: 99, name: 'dupTile' }, tileset: { value: 1, name: 'Stone' } }, stepEffects: [] } },
      ],
    },
    farming: { objects: [{ id: 7, var: 0, duplicateKey: false }, { id: 7, var: 0, duplicateKey: false }] },
    items: { objects: [] },
    base: { objects: [] },
    damage: {
      objects: [],
      conditions: [
        { id: 5, name: 'HealOverTime', ko: '1초마다 체력 {0}', unit: 'tenth_per_sec', flags: { showDecimal: true } },
        { id: 2, name: 'Slowed', ko: '', unit: 'unknown', flags: { showDecimal: false } },
        { id: 6, name: 'MaxHealth', ko: '최대 체력 {0}', unit: 'flat', flags: {} },
      ],
    },
  },
  dump: { objects: [{ id: 2, var: 3, ko: '펫' }, { id: 1, var: 0, ko: '보스' }, { id: 9, var: 0, ko: '' }, { id: 1, var: 1, ko: '보스 둘' }] },
});

const expected = [
  // names: the dump's, empty ones left out, by id then variation
  'N^1^0^보스', 'N^1^1^보스 둘', 'N^2^3^펫',
  // conditions: id, unit letter, shows decimal, name, Korean frame (empty = none)
  'C^2^U^0^Slowed^', 'C^5^T^1^HealOverTime^1초마다 체력 {0}', 'C^6^F^0^MaxHealth^최대 체력 {0}',
  // tiles by (type, set): two Tile objects with the same key and effects are one key; value note and note joined;
  // the tile of a duplicate-key object (60:0, tile 99/1) is left out
  'T^46^0^ground^Dirt',
  'T^132^6^groundSlime^LarvaHive', 'E^302^Slow^-500^^ImmuneA|ImmuneB^shells^rule A / rule B', 'E^17^Acid^12^0^^^',
  // duplicate keys: the unresolved one says 3, a flagged pair is 2, a repeated key without a flag is 2 — no M record for them
  'D^5^1^3', 'D^6^0^2', 'D^7^0^2', 'D^60^0^2',
  // 1:0 — enemy, boss; behaviour flags; chase; damage cap 1
  'M^1^0^Creature^1^0^1^1^0^1^0^Immune^5^2.5^6^8^0^7^10^1^1^1',
  'A^melee^10^level^0.3^0.4^0.05^^1^3^^1.5^0^0.6^1^^^^0^S',
  'A^range^11^level^0.5^0.2^^0^2^3^1^^1^^3^9^2^1^0^S',          // max null = unlimited; projectile 9 variation 2; switched off
  'J^6^0^10^0.2^1',                                              // its projectile 9:2 (not 9:0): 12 × the attack's speedMultiplier 0.5 tiles/s, lifetime, damage radius, homing
  'A^range^12^authored^^^^^^^0^15^0^^1^^^0^0^S',                // projectile 0 = none; not switched off
  'A^charge^13^level^1^3^^0.8^1^1^^^1^0.5^1^^^^0^S', 'H^8^1^2^0.8',   // charge range 0 = unlimited
  'A^charge^14^level^^^^^^^^6^0^^1^^^^0^S', 'H^3^0^0^0',
  'A^snake^15^level^^^^^^^^^^^^^^1^0^S',                         // disableDamage
  'A^mortar^16^other^^^^^^^^^^^^^^^1^S',                         // projectile 0 = none; rewritten by a boss system
  'A^touch^^other^^^^^^^^^^^^^^^0^F',                            // kind boss entries are not attacks; touch has no difficulty multiplier
  'A^ray^8^level^^^^^^^^^^^^^^^0^F',                             // the ray converter has no difficulty branch: fixed even on an enemy
  // pattern damages: path, damage, switched off, may differ at run time, difficulty
  'P^snake.damage^15^1^0^S', 'P^continuous.damage^4^^1^F', 'P^hydra.damages.beam^9^^0^S', 'P^hydra.damages.iceShardMortar^0^^0^S',
  'P^coreBoss.whirlwindProjectileDamage^27^^0^S', 'P^ray.damage^8^^0^F', 'P^newBoss.slamDamage^5^^0^',   // a damage field with no converter entry: unknown
  'P^touch.damage^^^0^F', 'P^damageObject.creatureDamage^10^^0^S',
  'O^16^1.55^^4^5^0.4^6^10^2^20^^^0.9^1^S',
  'X^explodeState^40^3^0.2^2.5^20^1^0^S', 'X^explosive^60^2^0.1^^^^0^E',   // rows in the order explodeState, explosive, explosion; an enemy's explosive: ×2 already in the value, difficulty on top (E)
  'G^0.6^0.8^2', 'F^0.5^4^3.5',
  // 2:3 — a pet (not an enemy): everything fixed; the cap component is there with no cap
  'M^2^3^Pet^0^1^0^0^1^0^1^^1^^^^1^^^0^1^',
  'A^jump^20^level^0.55^^^^^^^1.7321^0^^1^^^^0^F',
  'A^range^23^level^^^^^^^0^8^0^^1^10^0^0^0^F', 'J^^1^2.5^0.3^0',   // a speed curve: no single speed
  'A^range^24^level^^^^^^^0^8^0^^1^11^0^0^0^F',                       // a projectile the extraction does not have: no J line
  'A^range^25^level^^^^^^^0^8^0^^1^12^0^0^0^F', 'J^^1^3^0.5^0',     // shot with a speed set by the target's distance: no single speed
  'A^mortar^21^other^^^^^^^^^^^^77^0^^1^F',   // projectile_not_set_statically marks the mortar's values too
  'P^snake.damage^22^0^0^F',
  'O^21^1^1.5^1^1^0^1^1^0^10^77^1^1^1^F',
  'X^explosive^30^2^0.1^^^^1^F',
  // 4:0 — a creature only the behaviour bundle has: flags false, no values
  'M^4^0^Critter^0^0^^0^0^0^0^^^^^^^^^^^',
  // 8:0 — an explosion object: radius only (its default damage is overwritten by its maker); behaviour flags since it has a record
  'M^8^0^NonUsable^0^0^^0^0^0^0^^^^^^^^^^^', 'X^explosion^^2^^^^^0^F',
].map(s => s.replace(/\^/g, '\t'));

console.log('== game-facts rules');
const model = buildModel(fixture());
const got = bodyLines(model);
check(got.length === expected.length, `the fixture gives ${expected.length} body lines (got ${got.length})`);
for (let i = 0; i < Math.max(got.length, expected.length); i++) {
  const same = got[i] === expected[i];
  if (!same) check(false, `line ${i + 1}: expected ${JSON.stringify(expected[i])}, got ${JSON.stringify(got[i])}`);
}
check(got.join('\n') === expected.join('\n'), 'every body line is the expected one');
check(model.warnings.length === 0, `no cross-bundle warning on a consistent fixture (${model.warnings.join(' | ') || 'none'})`);
check(JSON.stringify(model.runtimeMarks) === JSON.stringify({ 'damage_per_level_entity / AttackContinuouslyAuthoring': 1, 'runtime_override_by_boss_system / ShootMortarProjectileStateAuthoring': 1, 'damage_per_level_entity / ExplosiveAuthoring': 1, 'projectile_not_set_statically / ShootMortarProjectileStateAuthoring': 1 }),
  `run-time marks counted per reason and class, a duplicate key's left out (${JSON.stringify(model.runtimeMarks)})`);

// the payload frame: header with format and hash, end line with the count of the lines before it
const hash = contentHash(model);
const text = encode(model, hash).split('\n');
check(text[0] === `#\t${FORMAT}\t${hash}` && text[text.length - 2] === `$\t${expected.length + 1}` && text[text.length - 1] === '' && /^[0-9a-f]{64}$/.test(hash), 'payload: header line, body, end line with the line count, final line break');

// the hash is over the content used: the same values again give the same hash, a used value moves it, an unused one does not
const again = fixture(); again.bundles.items.objects.push({ id: 900, var: 0, duplicateKey: false, facts: { anything: 1 } }); again.bundles.special.objects[0].facts.snake.pushbackForce = 77;
check(contentHash(buildModel(again)) === hash, 'input hash: a change in a part that is not carried does not move it');
const moved = fixture(); moved.bundles.attacks.objects[0].attacks[0].damage = 99;
check(contentHash(buildModel(moved)) !== hash, 'input hash: a carried value moves it');

// an unresolved "may differ" reason on a class with no mapped record stops the build
const unmapped = fixture(); unmapped.bundles.special.unresolved.push({ id: 1, var: 0, class: 'SomethingNewAuthoring', reason: 'damage_per_level_entity', detail: 'x' });
let threw = false; try { buildModel(unmapped); } catch { threw = true; }
check(threw, 'a "may differ" reason on a class with no mapped record stops the build');
const newUnit = fixture(); newUnit.bundles.damage.conditions[0].unit = 'something_new';
threw = false; try { buildModel(newUnit); } catch { threw = true; }
check(threw, 'a condition unit the lookup does not know stops the build');
const clash = fixture(); clash.bundles.tiles.objects[2].facts.stepEffects = [{ condition: { id: 1, name: 'X' }, value: 1 }];
threw = false; try { buildModel(clash); } catch { threw = true; }
check(threw, 'two Tile objects of one key with different step effects stop the build');

// cross-bundle disagreements are reported
const differs = fixture(); differs.bundles.special.objects[0].facts.mortarShot.damage = 17; differs.bundles.special.objects[0].facts.snake.damageDisabled = false;
const w = buildModel(differs).warnings.join(' | ');
check(/1:0 mortar damage differs/.test(w) && /1:0 snake differs/.test(w), `a mortar damage / snake switch that differs between two bundles is a warning (${w})`);

// which records count as attack facts for the coverage table: a switched-off attack alone does not
const live = k => liveAttackFacts(model.monsters.get(k));
check(live('1:0') && live('2:3') && live('8:0') && !live('4:0'), 'attack facts: 1:0, 2:3, 8:0 have them, 4:0 has none');
const offOnly = fixture(); offOnly.bundles.attacks.objects = [{ id: 30, var: 0, type: 'Creature', enemy: true, flying: false, boss: false, attacks: [{ class: 'SnakeMovementStateAuthoring', kind: 'snake', damage: 5, damageRule: 'level', raw: { disableDamage: 1 } }] }];
offOnly.bundles.special.objects = [{ id: 30, var: 0, type: 'Creature', duplicateKey: false, ref: { enemy: true }, facts: { snake: { damage: 5, damageDisabled: true } } }]; offOnly.bundles.special.unresolved = [];
check(!liveAttackFacts(buildModel(offOnly).monsters.get('30:0')), 'attack facts: an object whose only attack is switched off has none');

// duplicate keys and the skip rule
const dups = duplicateKeys(fixture().bundles);
check(dups.size === 4 && dups.get('5:1') === 3 && dups.get('6:0') === 2 && dups.get('7:0') === 2 && dups.get('60:0') === 2, 'duplicate keys: 5:1 ×3, 6:0 ×2, 7:0 ×2, 60:0 ×2');
check(!model.tiles.has('99:1') && model.tiles.size === 2, 'the tile of a duplicate-key object is not carried');
check(isSkip(false, false) && !isSkip(false, true) && !isSkip(true, false) && !isSkip(true, true), 'skip only when nothing was named and no default folder exists');

console.log(fail === 0 ? `ALL ${ok} CHECKS OK` : `FAILED ${fail} of ${ok + fail}`);
process.exit(fail);
