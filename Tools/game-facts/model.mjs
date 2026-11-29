// The data layer's content, built from the extraction bundles by class-level rules only (no per-species handling,
// no value typed by hand): build.mjs packs it into AIGameFactsData.cs, coverage.mjs reads it for the coverage table.
// A value the extraction does not have stays absent (null) — never 0 or a guess.
// The rules here are pinned by model.test.mjs (gate game-facts-rules): --check only says the file matches these rules.
import crypto from 'node:crypto';
import { key, duplicateKeys } from './inputs.mjs';

const UNIT_CODE = {   // 피해-계산 conditions[].unit → one letter (AIGameFacts.GameFactsUnit)
  as_shown: 'S', permille: 'M', percent: 'P', tenth_per_sec: 'T', flat: 'F', flag: 'B', game_text_shows_value_div_10: 'D', unknown: 'U',
};
const num = v => (typeof v === 'number' && Number.isFinite(v) ? v : null);
const pair = v => (Array.isArray(v) ? [num(v[0]), num(v[1])] : [null, null]);
const objId = v => { const n = num(v); return n === null || n === 0 ? null : n; };   // object number 0 = None: no object

// ---- difficulty (does hard ×2 / casual ×0.5 apply to this value?) — read from the game's converter of each damage field ----
//   S  scaled: the converter multiplies this field by the difficulty when the object has EnemyAuthoring, and it has
//   F  fixed: no difficulty multiplier (the converter has no such branch for this field, or the object is not an enemy)
//   E  an enemy's Explosive: the normal-difficulty value already holds an enemy ×2, and the difficulty multiplier
//      (hard ×2, casual ×0.5) applies on top of it (ExplosiveConverter.cs:16-27)
//   '' unknown: the field's converter was not read, or it is not known whether the object is an enemy
// The evidence is the converter code itself (the UseHardModeSettings / UseCasualModeSettings branch inside
// `if (EnemyAuthoring)`), one entry per damage field; the file:line table is in README.md. A field that is not listed
// stays unknown.
const SCALED_KINDS = new Set(['melee', 'jump', 'range', 'charge', 'explode', 'mortar', 'beam', 'damageObject', 'snake', 'bossJump']);
const FIXED_KINDS = new Set(['touch', 'ray']);
const SCALED_PATTERNS = new Set(['slimeJump.damage', 'snake.damage', 'damageObject.creatureDamage', 'explodeOnImpact.damage', 'bossLarva.damage',
  'scarabBoss.chargeDamage', 'giantCicada.armSlamDamage', 'coreBoss.whirlwindProjectileDamage', 'coreBoss.homingTriangleProjectileDamage',
  'hydra.damages.buriedAppear', 'hydra.damages.beam', 'hydra.damages.stalactiteMortar', 'hydra.damages.shockwave', 'hydra.damages.iceShardMortar', 'hydra.damages.lavaMortar', 'hydra.damages.nilipedeMortar']);
const FIXED_PATTERNS = new Set(['continuous.damage', 'touch.damage', 'ray.damage']);
const scaled = enemy => (enemy === true ? 'S' : enemy === false ? 'F' : '');
const difficultyOfKind = (kind, enemy) => (SCALED_KINDS.has(kind) ? scaled(enemy) : FIXED_KINDS.has(kind) ? 'F' : '');
const difficultyOfPattern = (path, enemy) => (SCALED_PATTERNS.has(path) ? scaled(enemy) : FIXED_PATTERNS.has(path) ? 'F' : '');

// ---- "the static value may not be what the game uses" (the value is kept, with this mark) ----
// unresolved reasons of that nature, and which record a reason's class marks. A reason / class pair not listed here
// stops the build, so a new one is looked at instead of dropped.
// projectile_not_set_statically: the projectile itself is absent (null), but the system that sets it while the game
// runs also rewrites the same shot's damage / times (class-notes 박격포 "실행 중 덮어쓰기"), so the mortar's other
// values are marked too.
export const RUNTIME_REASONS = new Set(['damage_per_level_entity', 'runtime_override_by_boss_system', 'projectile_not_set_statically']);
const RUNTIME_TARGET = { AttackContinuouslyAuthoring: 'continuous', ExplosiveAuthoring: 'explosive', ShootMortarProjectileStateAuthoring: 'mortar' };

// 특수공격 facts: every numeric (or null) leaf named damage / …Damage / under "damages" is a pattern's damage; tile
// damage, the pre-difficulty value and an Explosion object's overwritten default are not damage to a creature.
// A group that says damageDisabled marks its damage as off (snake: SnakePostPositionUpdateSystem.cs:240).
const NOT_PATTERN = new Set(['tileDamage', 'tileDamageDefault', 'damageBeforeEnemyX2', 'damageDefault']);
const TYPED_GROUPS = new Set(['mortarShot', 'explodeState', 'explosive', 'explosion']);   // carried as mortar / explosion records
function patternDamages(facts, enemy) {
  const out = [];
  const walk = (v, p, group) => {
    if (Array.isArray(v)) return;
    if (v && typeof v === 'object') { for (const k of Object.keys(v)) walk(v[k], p.concat(k), group); return; }
    const leaf = p[p.length - 1], up = p[p.length - 2];
    if (NOT_PATTERN.has(leaf)) return;
    if (!(leaf === 'damage' || /Damage$/.test(leaf) || up === 'damages')) return;
    if (v !== null && typeof v !== 'number') return;
    const g = facts[group];
    out.push({ path: p.join('.'), damage: num(v), disabled: typeof g.damageDisabled === 'boolean' ? g.damageDisabled : null, runtime: false, diff: difficultyOfPattern(p.join('.'), enemy) });
  };
  for (const g of Object.keys(facts)) if (!TYPED_GROUPS.has(g)) walk(facts[g], [g], g);
  return out;
}

// A range attack's projectile (monster-attacks.json `projectiles`, the projectile object's ProjectileAuthoring /
// MovementSpeedAuthoring / DestroyTimerAuthoring). The game code it follows:
//   damage: the shooter's rangeDamage is put on the projectile (RangeAttackStateSystem.cs:383 → EntityUtility.cs:2331-
//     2345 ProjectileSetupCD.damage), so the projectile carries no damage of its own — the attack's damage is the hit.
//   speed: position += direction × speed × deltaTime (ProjectileMovementSystem.cs:580-588), speed = MovementSpeedCD.speed
//     (= MovementSpeedAuthoring.speed, MovementSpeedConverter.cs) × MovementSpeedModifierCD (ProjectileAspect.cs:339),
//     the modifier being the attack's speedMultiplier (RangeAttackStateSystem.cs:374 → EntityUtility.cs:2341-2344):
//     world units (tiles) per second. It changes during the flight with a speed curve (ProjectileConverter.cs:75-87,
//     ProjectileAspect.cs:386-393), a ping-pong (ProjectileAspect.cs:379-385), a zig-zag (ProjectileConverter.cs:39), or
//     with the shooter's modifyBaseSpeedByTargetDistance (RangeAttackStateSystem.cs:375-381): then no single speed is
//     given (null) and `varies` says so.
//   lifetime: DestroyTimerAuthoring.lifetime of this platform (DestroyTimerConverter.cs:11), seconds.
//   damage radius: ProjectileCD.damageRadius (ProjectileConverter.cs:19) is the server's hit sphere (ProjectileSystem.cs:340, 461).
//   homing: the attack's projectileFollowsTarget adds HomingProjectileCD (RangeAttackStateSystem.cs:367, EntityUtility.cs:2361-2367).
function projectileOf(p, raw) {
  const pr = p.raw || {};
  const varies = !!pr.useSpeedCurve || num(pr.pingPongDuration) > 0 || !!pr.zigZag || !!raw.modifyBaseSpeedByTargetDistance;
  const base = num(p.speed), mul = num(raw.speedMultiplier);
  const speed = varies || base === null || mul === null ? null : Math.round(base * mul * 1e6) / 1e6;
  return { speed, varies, lifetime: num(p.lifetime), radius: num(pr.damageRadius), homing: typeof raw.projectileFollowsTarget === 'number' || typeof raw.projectileFollowsTarget === 'boolean' ? !!raw.projectileFollowsTarget : null };
}

function attackOf(a, enemy, projectiles) {
  const s = a.summary || {};
  const r = { kind: a.kind, cls: a.class, damage: num(a.damage), rule: a.damageRule || '', tell: num(s.tell), active: num(s.active), hitAt: num(s.hitAt), end: num(s.end),
    cdMin: null, cdMax: null, rangeMin: null, rangeMax: null, unlimited: null, hitRadius: num(s.hitRadius), hits: num(s.hits), projId: null, projVar: null,
    disabled: null, runtime: false, diff: difficultyOfKind(a.kind, enemy), charge: null, proj: null };
  if (a.summary) {
    [r.cdMin, r.cdMax] = pair(s.cooldown);
    if (a.kind === 'range') {               // [min, max]; max null = no limit (추출지침 7-1)
      [r.rangeMin, r.rangeMax] = pair(s.range); r.unlimited = r.rangeMax === null;
    } else if (a.kind === 'charge') {       // 0 / null = no distance limit (class-notes ChargeAttackState, ChargeAttackStateRequest.cs:69-70)
      const v = num(s.range); r.unlimited = v === null || v === 0; r.rangeMax = r.unlimited ? null : v;
    } else { r.rangeMax = num(s.range); r.unlimited = false; }
    if (s.charge) r.charge = { speedMul: num(s.charge.moveSpeedMultiplier), collide: num(s.charge.collideDuration), vulnerable: num(s.charge.vulnerabilityDuration), endAttack: num(s.charge.endChargeAttackDuration) };
  }
  const raw = a.raw || {};
  // the "off" field of a kind (class notes): range `disabled` (RangeAttackStateRequest.cs:25: never starts), snake
  // `disableDamage` (no contact damage). The other attack classes have no such field in the notes.
  if (a.kind === 'range') {
    const id = objId(raw.projectileID);
    if (id !== null) {
      r.projId = id; r.projVar = num(raw.projectileVariation) ?? 0;
      const p = projectiles.get(key(r.projId, r.projVar));
      if (p) r.proj = projectileOf(p, raw);   // a projectile the extraction did not find stays absent (its unresolved entry says why)
    }
    if ('disabled' in raw) r.disabled = !!raw.disabled;
  } else if (a.kind === 'snake') {
    if ('disableDamage' in raw) r.disabled = !!raw.disableDamage;
  } else if (a.kind === 'mortar') {
    const id = objId(raw.mortarProjectileID);
    if (id !== null) { r.projId = id; r.projVar = 0; }
  }
  return r;
}

export function buildModel({ bundles, dump }) {
  const warnings = [];
  const dups = duplicateKeys(bundles);
  const monsters = new Map();
  const get = o => {
    const k = key(o.id, o.var);
    if (dups.has(k)) return null;
    if (!monsters.has(k)) monsters.set(k, { id: o.id, var: o.var, type: '', inAttacks: false, inSpecial: false, inBehaviour: false,
      enemy: null, flying: null, boss: null, immunePush: null, immuneRanged: null, playerOnly: null, nonHittable: null, immuneDefault: null,
      walk: null, wander: null, chase: null, chaseStart: null, chaseNever: null, giveUp: [null, null], chaseDisabled: null, capKnown: null, cap: null,
      attacks: [], patterns: [], mortar: null, explosions: [], enrage: null, phase: null });
    const m = monsters.get(k);
    if (o.type && !m.type) m.type = o.type;
    return m;
  };

  // 1) monster attacks (duplicate keys are already left out of its objects)
  const projectiles = new Map((bundles.attacks.projectiles || []).map(p => [key(p.id, p.var), p]));
  for (const o of bundles.attacks.objects) {
    const m = get(o); if (!m) continue;
    m.inAttacks = true;
    m.enemy = !!o.enemy; m.flying = !!o.flying; m.boss = !!o.boss;
    // kind boss = a boss component with no attack value of its own (추출지침 7-1); its pattern damages come from 몬스터-특수공격
    for (const a of o.attacks) if (a.kind !== 'boss') m.attacks.push(attackOf(a, m.enemy, projectiles));
  }

  // 2) special attacks
  for (const o of bundles.special.objects) {
    const m = get(o); if (!m) continue;
    m.inSpecial = true;
    const f = o.facts || {};
    const enemy = o.ref && typeof o.ref.enemy === 'boolean' ? o.ref.enemy : m.enemy;   // ref.enemy: EnemyAuthoring on the object (class-notes 0절)
    if (m.inAttacks && typeof enemy === 'boolean' && enemy !== m.enemy) warnings.push(`${key(o.id, o.var)} enemy differs: monster-attacks ${m.enemy}, 몬스터-특수공격 ref ${enemy}`);
    if (f.boss) m.boss = true;
    if (f.mortarShot) {
      const s = f.mortarShot, cd = pair(s.cooldownSec), shots = pair(s.shotsPerUse), dist = pair(s.targetDistanceTiles);
      const projId = objId(s.projectile && s.projectile.id);
      m.mortar = { damage: num(s.damage), impactSec: num(s.impactAfterLaunchSec), radius: num(s.projectile && s.projectile.impactRadiusTiles), cd, tell: num(s.anticipationSec), shots, dist,
        projId, projVar: projId === null ? null : num(s.projectile.variation), healthAtMost: num(s.onlyWhenHealthRatioAtMost), runtime: false, diff: difficultyOfKind('mortar', enemy) };
    }
    const ex = (src, s, more) => ({ src, damage: null, radius: null, delay: null, fuse: null, trigger: null, onDeath: null, runtime: false, diff: '', ...more });
    if (f.explodeState) { const s = f.explodeState; m.explosions.push(ex('explodeState', s, { damage: num(s.damage), radius: num(s.explosion && s.explosion.radiusTiles), delay: num(s.explosionDelaySec), fuse: num(s.fuseSec), trigger: num(s.triggerWithinTiles), onDeath: typeof s.explodeOnDeath === 'boolean' ? s.explodeOnDeath : null, diff: difficultyOfKind('explode', enemy) })); }
    if (f.explosive) { const s = f.explosive; m.explosions.push(ex('explosive', s, { damage: num(s.damage), radius: num(s.explosion && s.explosion.radiusTiles), delay: num(s.explosionDelaySec), diff: enemy === true ? 'E' : enemy === false ? 'F' : '' })); }
    if (f.explosion) { const s = f.explosion; m.explosions.push(ex('explosion', s, { radius: num(s.radiusTiles), diff: 'F' })); }   // damageDefault is overwritten by its maker (class-notes): not a value
    if (f.enrage) m.enrage = { enter: num(f.enrage.enterAtHealthRatio), leave: num(f.enrage.leaveAtHealthRatio), sec: num(f.enrage.stateSec) };
    if (f.phase) m.phase = { at: num(f.phase.phase1AtHealthRatio), sec: num(f.phase.transitionSec), invulnerable: num(f.phase.invulnerableSec) };
    m.patterns.push(...patternDamages(f, enemy));
  }

  // 2b) values the extraction marked as possibly replaced while the game runs
  const runtimeMarks = {};
  for (const [name, j] of [['monster-attacks', bundles.attacks], ['몬스터-특수공격', bundles.special], ['몬스터-행동', bundles.behaviour]]) {
    for (const u of j.unresolved || []) {
      if (!RUNTIME_REASONS.has(u.reason)) continue;
      const target = RUNTIME_TARGET[u.class];
      if (!target) throw Error(`${name} unresolved ${u.reason} on ${u.class} (${key(u.id, u.var)}): no record is mapped to this class — add it to RUNTIME_TARGET`);
      const m = monsters.get(key(u.id, u.var));
      if (!m) continue;   // a duplicate key: no record
      let hit = 0;
      if (target === 'continuous') for (const p of m.patterns) if (p.path.startsWith('continuous.')) { p.runtime = true; hit++; }
      if (target === 'explosive') for (const x of m.explosions) if (x.src === 'explosive') { x.runtime = true; hit++; }
      if (target === 'mortar') { if (m.mortar) { m.mortar.runtime = true; hit++; } for (const a of m.attacks) if (a.kind === 'mortar') { a.runtime = true; hit++; } }
      if (!hit) warnings.push(`${key(u.id, u.var)} ${u.reason} on ${u.class}: no record to mark`);
      const tag = `${u.reason} / ${u.class}`; runtimeMarks[tag] = (runtimeMarks[tag] || 0) + 1;
    }
  }

  // 3) behaviour: creatures, and any object another bundle already made a record for
  for (const o of bundles.behaviour.objects) {
    if (!o.creature && !monsters.has(key(o.id, o.var))) continue;
    const m = get(o); if (!m) continue;
    m.inBehaviour = true;
    const f = o.facts || {};
    const flag = (k) => f[k] === true;   // marker components: in this bundle and absent = the component is not there
    if (m.inAttacks && m.enemy !== flag('isEnemy')) warnings.push(`${key(o.id, o.var)} enemy differs: monster-attacks ${m.enemy}, 몬스터-행동 ${flag('isEnemy')}`);
    if (m.inAttacks && m.flying !== flag('isFlying')) warnings.push(`${key(o.id, o.var)} flying differs: monster-attacks ${m.flying}, 몬스터-행동 ${flag('isFlying')}`);
    m.enemy = flag('isEnemy'); m.flying = flag('isFlying');
    m.immunePush = flag('immuneToPushBack'); m.immuneRanged = flag('immuneToRangedDamage'); m.playerOnly = flag('cantBeAttackedByNonPlayers'); m.nonHittable = flag('nonHittable');
    if (f.immuneToDamageDefault && typeof f.immuneToDamageDefault.name === 'string') m.immuneDefault = f.immuneToDamageDefault.name;
    m.walk = num(f.speedTilesPerSec); m.wander = num(f.wanderTilesPerSec); m.chase = num(f.chaseTilesPerSec); m.chaseStart = num(f.chaseStartDistance);
    if (typeof f.chaseNeverGivesUp === 'boolean') m.chaseNever = f.chaseNeverGivesUp;
    if (typeof f.chaseDisabled === 'boolean') m.chaseDisabled = f.chaseDisabled;
    m.giveUp = pair(f.chaseGiveUpAfterSec);
    if ('maxDamagePerHit' in f) { m.capKnown = true; m.cap = num(f.maxDamagePerHit); }   // null = the component is there with no cap
  }

  // cross-check: the same value in two bundles
  for (const m of monsters.values()) {
    const a = m.attacks.find(x => x.kind === 'mortar');
    if (a && m.mortar && a.damage !== m.mortar.damage) warnings.push(`${key(m.id, m.var)} mortar damage differs: monster-attacks ${a.damage}, 몬스터-특수공격 ${m.mortar.damage}`);
    if (a && m.mortar && a.projId !== m.mortar.projId) warnings.push(`${key(m.id, m.var)} mortar projectile differs: monster-attacks ${a.projId}, 몬스터-특수공격 ${m.mortar.projId}`);
    const e = m.attacks.find(x => x.kind === 'explode'), es = m.explosions.find(x => x.src === 'explodeState');
    if (e && es && e.damage !== es.damage) warnings.push(`${key(m.id, m.var)} explode damage differs: monster-attacks ${e.damage}, 몬스터-특수공격 ${es.damage}`);
    const sn = m.attacks.find(x => x.kind === 'snake'), sp = m.patterns.find(x => x.path === 'snake.damage');
    if (sn && sp && (sn.disabled !== sp.disabled || sn.damage !== sp.damage)) warnings.push(`${key(m.id, m.var)} snake differs: monster-attacks ${sn.damage}/${sn.disabled}, 몬스터-특수공격 ${sp.damage}/${sp.disabled}`);
  }

  // conditions (피해-계산)
  const conditions = bundles.damage.conditions.map(c => {
    const code = UNIT_CODE[c.unit];
    if (!code) throw Error(`condition ${c.id}: unit "${c.unit}" is new — add it to UNIT_CODE and GameFactsUnit`);
    return { id: c.id, name: c.name || '', ko: c.ko || '', unit: code, dec: !!(c.flags && c.flags.showDecimal) };
  });

  // step effects per (tileType, tileset) (환경-타일): every Tile object's key, effect list possibly empty
  const tiles = new Map();
  for (const o of bundles.tiles.objects) {
    const f = o.facts || {};
    if (!f.tile || !Array.isArray(f.stepEffects)) continue;
    if (dups.has(key(o.id, o.var))) continue;
    const k = key(f.tile.tileType.value, f.tile.tileset.value);
    const effects = f.stepEffects.map(e => ({ cond: e.condition.id, name: e.condition.name || '', value: num(e.value), dur: num(e.durationSec), unless: (e.unlessHas || []).join('|'), exclude: e.exclude || '', note: [e.valueNote, e.note].filter(Boolean).join(' / ') }));
    const sig = JSON.stringify(effects);
    if (tiles.has(k)) { if (tiles.get(k).sig !== sig) throw Error(`tile ${k}: two Tile objects give different step effects`); continue; }
    tiles.set(k, { tileType: f.tile.tileType.value, tileset: f.tile.tileset.value, typeName: f.tile.tileType.name || '', setName: f.tile.tileset.name || '', effects, sig });
  }

  // Korean names (dump only; an empty name stays absent)
  const names = dump.objects.filter(o => o.ko).map(o => ({ id: o.id, var: o.var, ko: o.ko }));

  return { monsters, dups, conditions, tiles, names, warnings, runtimeMarks };
}

/** An attack / pattern / mortar / explosion that can hurt: it has a record and is not marked off. */
export const liveAttackFacts = m => m.attacks.some(a => a.disabled !== true) || m.patterns.some(p => p.disabled !== true) || !!m.mortar || m.explosions.length > 0;

// ---- payload: lines of tab-separated fields; an empty field = no value; 1 / 0 = true / false ----
// first line "#", last line "$" with the number of lines before it (a cut payload is an error in AIGameFacts)
export const FORMAT = 3;   // 3: J line (a range attack's projectile)
const F = v => (v === null || v === undefined ? '' : typeof v === 'boolean' ? (v ? '1' : '0') : String(v));
function line(...f) {
  const s = f.map(F);
  for (const x of s) if (/[\t\n\r]/.test(x)) throw Error(`field with a tab or line break: ${JSON.stringify(x)}`);
  return s.join('\t');
}
const byKey = (a, b) => a.id - b.id || a.var - b.var;

/** The body lines (everything the lookup reads, no header / end line): what the input hash is taken over. */
export function bodyLines(model) {
  const L = [];
  for (const n of [...model.names].sort(byKey)) L.push(line('N', n.id, n.var, n.ko));
  for (const c of [...model.conditions].sort((a, b) => a.id - b.id)) L.push(line('C', c.id, c.unit, c.dec, c.name, c.ko));
  for (const t of [...model.tiles.values()].sort((a, b) => a.tileType - b.tileType || a.tileset - b.tileset)) {
    L.push(line('T', t.tileType, t.tileset, t.typeName, t.setName));
    for (const e of t.effects) L.push(line('E', e.cond, e.name, e.value, e.dur, e.unless, e.exclude, e.note));
  }
  for (const [k, n] of [...model.dups].sort((a, b) => { const [ai, av] = a[0].split(':').map(Number), [bi, bv] = b[0].split(':').map(Number); return ai - bi || av - bv; })) L.push(line('D', ...k.split(':'), n));
  for (const m of [...model.monsters.values()].sort(byKey)) {
    L.push(line('M', m.id, m.var, m.type, m.enemy, m.flying, m.boss, m.immunePush, m.immuneRanged, m.playerOnly, m.nonHittable, m.immuneDefault,
      m.walk, m.wander, m.chase, m.chaseStart, m.chaseNever, m.giveUp[0], m.giveUp[1], m.chaseDisabled, m.capKnown, m.cap));
    for (const a of m.attacks) {
      L.push(line('A', a.kind, a.damage, a.rule, a.tell, a.active, a.hitAt, a.end, a.cdMin, a.cdMax, a.rangeMin, a.rangeMax, a.unlimited, a.hitRadius, a.hits, a.projId, a.projVar, a.disabled, a.runtime, a.diff));
      if (a.charge) L.push(line('H', a.charge.speedMul, a.charge.collide, a.charge.vulnerable, a.charge.endAttack));
      if (a.proj) L.push(line('J', a.proj.speed, a.proj.varies, a.proj.lifetime, a.proj.radius, a.proj.homing));
    }
    for (const p of m.patterns) L.push(line('P', p.path, p.damage, p.disabled, p.runtime, p.diff));
    if (m.mortar) { const o = m.mortar; L.push(line('O', o.damage, o.impactSec, o.radius, o.cd[0], o.cd[1], o.tell, o.shots[0], o.shots[1], o.dist[0], o.dist[1], o.projId, o.projVar, o.healthAtMost, o.runtime, o.diff)); }
    for (const x of m.explosions) L.push(line('X', x.src, x.damage, x.radius, x.delay, x.fuse, x.trigger, x.onDeath, x.runtime, x.diff));
    if (m.enrage) L.push(line('G', m.enrage.enter, m.enrage.leave, m.enrage.sec));
    if (m.phase) L.push(line('F', m.phase.at, m.phase.sec, m.phase.invulnerable));
  }
  return L;
}

/**
 * The input hash: SHA256 over the body lines, i.e. over the content the data layer uses — not over the input files'
 * bytes, so saving a bundle again with the same values, or a change in a part that is not carried, does not move it.
 */
export const contentHash = model => crypto.createHash('sha256').update(bodyLines(model).join('\n'), 'utf8').digest('hex');

export function encode(model, inputHash) {
  const L = [line('#', FORMAT, inputHash), ...bodyLines(model)];
  L.push(line('$', L.length));
  return L.join('\n') + '\n';
}
