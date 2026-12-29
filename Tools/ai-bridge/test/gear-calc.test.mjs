// gear-reckon.mjs and gear-calc.mjs: the formulas the mod has too (Tools/core-tests/fixtures/gear-reckon-table.json, the same rows as
// core-tests GearReckonTests), the attack interval, sets, reinforcement and levels, the best outfit against every combination there
// is, and the pieces a question may use.
// Run: node test/gear-calc.test.mjs   (needs the game graph: KG_DATA or Tools/knowledge/data)
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { armorOf, createReckoner, reinforcedDamage, shotOf, swingOf, takenOf, ticksOf } from '../gear-reckon.mjs';
import { attacksMet } from '../gear-attacks.mjs';
import { findOutfits, gearAnswer } from '../gear-calc.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { createItemNames } from '../item-names.mjs';
import { findGame } from '../memstore.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const { game } = findGame();
if (!game) { console.log('gear-calc: needs the game graph (KG_DATA)'); process.exit(2); }
const reckon = createReckoner(game), itemNames = createItemNames(game);

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const effects = (more) => ({ ...reckon.sum([]).effects, ...more });
const conditionNamed = (name) => Number(Object.keys(game.nodes).find((k) => k.startsWith('c:') && game.nodes[k].name === name).slice(2));

console.log('GC1. the formulas both sides have');
{
  const t = JSON.parse(fs.readFileSync(path.join(HERE, '..', '..', 'core-tests', 'fixtures', 'gear-reckon-table.json'), 'utf8'));
  const run = {
    armor: ({ value, ...e }) => armorOf(effects(e)),
    taken: (r) => takenOf(effects({ takenPct: r.takenPct, lessBoss: r.lessBoss }), { hit: r.hit, boss: r.isBoss }, r.armorValue),
    reinforced: (r) => reinforcedDamage(r.damage),
    swing: ({ weapon, value, ...e }) => swingOf(effects(e), weapon),
  };
  for (const [kind, of] of Object.entries(run)) {
    const bad = t[kind].rows.filter((r) => of(r) !== r.value).map((r) => ({ ...r, got: of(r) }));
    ok(t[kind].rows.length >= 4 && !bad.length, `every ${kind} row of gear-reckon-table.json (${t[kind].rows.length})`, JSON.stringify(bad));
  }
  ok(armorOf(effects({ armor: 30, armorPct: 50 })) === 31, 'multiplied in single precision as the game does: 30 armour with +5 % is 31, not 32');
}

console.log('GC2. the attack interval, sets, reinforcement, levels');
{
  const ticks = [47, 54, 67].map((meleeSpd) => ticksOf(effects({ meleeSpd }), 0.4));
  ok(ticks.join() === '8,8,7', 'a 0.4 s weapon: 8 ticks at +4.7 % and +5.4 % (both seen in play), 7 from +6.7 %', ticks.join());

  const bow = reckon.piece('IronBow'), musket = reckon.piece('FlintlockMusket', 0, 1);
  ok(shotOf(effects({ dmg: 205, physRange: 359 }), bow.damage) === 174 && shotOf(effects({ dmg: 205, physRange: 240 }), musket.damage) === 381, 'one shot, both seen in play: an iron bow 174, a reinforced flintlock musket 381');

  const lit = (...items) => reckon.setsOn(items.map(([item, state = 0]) => reckon.brokenNow(reckon.piece(item, 0, state)))).length;
  ok(lit(['RingOfRock'], ['RingOfStone']) === 1 && lit(['RingOfRock'], ['RingOfRock']) === 0 && lit(['IronHelm'], ['IronBreastArmor'], ['IronPantsArmor']) === 1
    && lit(['IronHelm', -1], ['IronBreastArmor'], ['IronPantsArmor']) === 0, 'a set counts different items: two of the same ring are one, a broken piece is none');

  // an item with the values asked for, on the real conditions
  const valuesOf = (conds, state) => {
    const nodes = { ...game.nodes, 'o:gear-calc': { name: 'TestHelm', slot: 'Equipment_Helm', lv: 1, eqLv: [[], conds] } };
    return createReckoner({ ...game, nodes, byName: new Map([...game.byName, ['TestHelm', 'o:gear-calc']]) }).piece('TestHelm', 0, state).conds.map(([, v]) => v);
  };
  const some = (is) => Number(Object.keys(game.nodes).find((k) => k.startsWith('c:') && is(game.nodes[k])).slice(2));
  const armor = conditionNamed('ArmorIncrease'), neg = some((n) => n.neg && !n.uniq), uniq = some((n) => n.uniq), minions = conditionNamed('IncreasedMaxMinions');
  const conds = [[armor, 10], [armor, 1], [armor, -20], [neg, -20], [uniq, 100], [minions, 2]];
  ok(valuesOf(conds, 1).join() === '11,2,-23,-17,100,2' && valuesOf(conds, 0).join() === '10,1,-20,-20,100,2',
    'reinforced: 10 → 11, 1 → 2, a value below 0 lower but for a harmful condition, a unique one and the number of minions as they are', valuesOf(conds, 1).join());
  const broken = reckon.outfit({ worn: [], weapon: reckon.brokenNow(reckon.piece('BattleAxe', 0, -1)), bow: null, tool: null }, { always: [], pack: [], attacks: [] });
  ok(broken.swing === 10 && broken.ticks === 8 && broken.melee === 25, 'a broken weapon as it is now: 10 a hit at the bare 0.4 s, not its own 0.6 s', JSON.stringify([broken.swing, broken.ticks, broken.melee]));
  const aura = conditionNamed('AuraApplyDamageIncrease'), got = conditionNamed('AuraDamageIncrease');
  ok(reckon.sum([], [[aura, 250]]).effects.dmg === 250 && reckon.fromAura(got) && !reckon.fromAura(aura) && reckon.sum([reckon.piece('CrystalMeteorShardOffhand')]).effects.dmg > 0,
    "an aura that raises the damage of its wearer and the allies is in the wearer's own damage");
  ok(reckon.piece('CopperSword', 9).damage === 166 && reckon.piece('CopperSword', 9).conds.length === 0 && reckon.piece('CopperSword').damage === 50, 'a weapon with no effects by level still hits by its level');
}

console.log('GC2b. what a character is hit by');
{
  const idOf = (name) => game.nodes[game.byName.get(name)].id;
  const viewExp = (foughtNames = [], pats = [], vars = []) => kg.openView(game, {
    seenId: foughtNames.map(idOf),
    foughtId: foughtNames.map(idOf),
    patterns: pats.map(([n, p]) => `${idOf(n)}:${p}`),
    variants: vars.map(([n, v, m = 0]) => `${idOf(n)}:${v}:${m}`),
    heldId: [], tiles: [], dropSrc: [], dropItem: [],
  });
  const hits = (v) => attacksMet(v, game).map((a) => `${a.foe} ${a.hit}${a.strong ? ' strong' : ''}`).join();
  ok(hits(viewExp(['BigLarva'], [['BigLarva', 'melee']])) === 'BigLarva 74'
    && hits(viewExp(['BigLarva'], [['BigLarva', 'melee']], [['BigLarva', 0, 74], ['BigLarva', 1, 110]])) === 'BigLarva 110 strong'
    && hits(viewExp(['AcidLarva'], [['AcidLarva', 'explodeOnImpact']], [['AcidLarva', 1, 0]])) === 'AcidLarva 102 strong',
    'a stronger variant counts once it was met: by the melee damage read, or by the game data');
  ok(hits(viewExp(['ShamanBoss'], [['ShamanBoss', 'melee'], ['ShamanBoss', 'range:9201'], ['ShamanBoss', 'mortar:9302']])) === 'ShamanBoss 92,ShamanBoss 92,ShamanBoss 60'
    && hits(viewExp(['BirdBoss'])) === ''
    && hits(viewExp(['Cow'])) === '',
    "a boss's marks are no attacks; a boss with 0 experienced patterns yields no attack entry");
  // Staged experience checks: seen-only excluded, unexperienced pattern excluded, runtime projectiles/mortars mapped.
  const seenOnly = kg.openView(game, { seenId: [idOf('Caveling'), idOf('LarvaHiveBoss')], heldId: [], tiles: [], dropSrc: [], dropItem: [] });
  ok(attacksMet(seenOnly, game).length === 0, 'seen-only foes yield 0 attacks');
  ok(attacksMet(viewExp(['Caveling']), game).length === 0, 'fought foe with 0 experienced patterns yields 0 attacks');
  ok(hits(viewExp(['HydraBossVoid'], [['HydraBossVoid', 'mortar:6613']])) === 'HydraBossVoid 338'
    && hits(viewExp(['HydraBossVoid'], [['HydraBossVoid', 'mortar:9318']])) === '',
    'HydraBossVoid maps nilipedeMortar to mortar:6613 (not Nature mortar:9318)');
  ok(hits(viewExp(['LavaSlimeBoss'], [['LavaSlimeBoss', 'range:9201']])) === 'LavaSlimeBoss 497'
    && hits(viewExp(['RobotBoss'], [['RobotBoss', 'range:9284']])) === 'RobotBoss 315',
    'runtime range projectiles o:3028:9201 and o:3190:9284 open ranged attack damage');
  ok(hits(viewExp(['LarvaHiveBoss'], [['LarvaHiveBoss', 'mortar:9300']])) === 'LarvaHiveBoss 120',
    'LarvaHiveBoss mortar:9300 opens mortar damage 120 without leaking unexperienced attacks');
  // GA-1: witnessed attack pattern without fought opens attack damage; non-attack patterns stay 0.
  const patOnlyView = (seenNames = [], pats = []) => kg.openView(game, {
    seenId: seenNames.map(idOf),
    foughtId: [],
    patterns: pats.map(([n, p]) => `${idOf(n)}:${p}`),
    variants: [],
    heldId: [], tiles: [], dropSrc: [], dropItem: [],
  });
  ok(hits(patOnlyView(['LarvaHiveBoss'], [['LarvaHiveBoss', 'mortar:9300']])) === 'LarvaHiveBoss 120',
    'GA-1: !fought + LarvaHiveBoss:mortar:9300 opens LarvaHiveBoss 120');
  ok(hits(patOnlyView(['LarvaHiveBoss'], [['LarvaHiveBoss', 'enrage']])) === '',
    'GA-1: !fought + non-attack enrage pattern yields 0 attacks');
}

const DEFAULT_EXP = { fought: ['Caveling'], patterns: [['Caveling', 'melee']], variants: [['Caveling', 0, 102]] };
const NOTHING = { base: 'base', mine: [], odd: [], tool: null, held: null, last: {}, timed: {}, sum: {}, bow: null, shoots: [], sets: [], others: [] };
const ctxOf = (calc, { chests = [], recipes = [], carried = {}, exp = DEFAULT_EXP } = {}) => {
  const made = recipes.map((item) => game.byName.get(item));
  const idOf = (name) => game.nodes[game.byName.get(name)].id;
  const e = exp ?? DEFAULT_EXP;
  const vExp = kg.openView(game, {
    seenId: (e.fought || []).map(idOf),
    foughtId: (e.fought || []).map(idOf),
    patterns: (e.patterns || []).map(([n, p]) => `${idOf(n)}:${p}`),
    variants: (e.variants || []).map(([n, vr, m = 0]) => `${idOf(n)}:${vr}:${m}`),
    heldId: [], tiles: [], dropSrc: [], dropItem: [],
  });
  return {
    calc: { ...NOTHING, ...calc }, stock: { has: true, chests: chests.map((items, i) => ({ key: `chest:${i}`, base: 'base', items })), know: { items: {}, noway: [], unseen: [] } }, bag: carried, game, itemNames,
    view: {
      open: new Set([...vExp.open]),
      seen: vExp.seen,
      fought: vExp.fought,
      patterns: vExp.patterns,
      variants: vExp.variants,
      drops: [],
      recipes: new Set(made),
      stations: new Set(made.flatMap((k) => (game.out[k].crafted_at || []).map((e2) => e2[2]))),
    },
  };
};
const ask = (calc, q, more) => findOutfits({ q: 'gear', ...q }, ctxOf(calc, more), reckon);

console.log('GC3. the first row is the best there is');
{
  let seed = 26;
  const rnd = (n) => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return Math.floor(seed / 0x80000000 * n); };
  const PARTS = ['ring', 'head', 'chest', 'legs', 'necklace', 'offhand', 'weapon', 'bow'], SHOOTS = ['IronBow', 'WoodBow', 'Slingshot', 'FlintlockMusket', 'WoodCrossbow'];
  const items = Object.fromEntries(PARTS.map((part) => [part, part === 'bow' ? SHOOTS : Object.values(game.nodes).filter((n) => n.name && reckon.partOf(n.name) === part && n.lv <= 14).map((n) => n.name)]));
  // a whole outfit worn, and in the bag two more of each part (one of the lesser ones) and two weapons of each kind
  function world() {
    const mine = [], add = (part, n, place) => {
      const chosen = new Set();
      while (chosen.size < n) chosen.add(items[part][rnd(items[part].length)]);
      for (const item of chosen) if (!mine.some((x) => x[0] === item)) mine.push([item, rnd(3) ? 0 : 1 + rnd(14), rnd(3) ? 0 : 1, place]);
    };
    for (const [part, n] of Object.entries({ head: 1, chest: 1, legs: 1, ring: 2, necklace: 1, offhand: 1 })) add(part, n, 'worn');
    for (const [part, n] of Object.entries({ head: 2, chest: 2, legs: 2, ring: 1, necklace: 1, offhand: 1, weapon: 2, bow: 2 })) add(part, n, 'bag');
    const last = Object.fromEntries([['ArmorIncrease', 40], ['AllDamageIncrease', 200], ['IncreasedMaxHealthPercentage', 15], ['CritChance', 10], ['MeleeAttackSpeedIncrease', 70]].map(([name, top]) => [conditionNamed(name), rnd(top)]));
    return { mine, last, tool: ['IronMiningPick', 0, 0], shoots: SHOOTS, bow: mine.find(([item]) => reckon.partOf(item) === 'bow').slice(0, 3) };
  }
  const WORLD_EXP = {
    fought: ['Caveling', 'CavelingBrute', 'BigLarva', 'SlimeBlob', 'ShamanBoss', 'LarvaHiveBoss'],
    patterns: [
      ['Caveling', 'melee'], ['CavelingBrute', 'melee'], ['BigLarva', 'melee'], ['SlimeBlob', 'jump'],
      ['ShamanBoss', 'melee'], ['ShamanBoss', 'range:9201'], ['ShamanBoss', 'mortar:9302'], ['LarvaHiveBoss', 'mortar:9300'],
    ],
    variants: [['BigLarva', 1, 110]],
  };
  function everyOutfit(calc, me) {
    const of = (part) => calc.mine.filter(([item]) => reckon.partOf(item) === part).map((x) => reckon.full(reckon.piece(...x.slice(0, 3))));
    const rings = of('ring'), pairs = [[], ...rings.map((a) => [a]), ...rings.flatMap((a, i) => rings.slice(i + 1).map((b) => [a, b]))], outfits = [];
    for (const ring of pairs) for (const head of of('head')) for (const chest of of('chest')) for (const legs of of('legs'))
      for (const necklace of [null, ...of('necklace')]) for (const offhand of [null, ...of('offhand')]) for (const weapon of of('weapon')) for (const bow of of('bow'))
        outfits.push(reckon.outfit({ worn: [...ring, head, chest, legs, necklace, offhand].filter(Boolean), weapon, bow, tool: reckon.full(me.tool) }, me));
    return outfits;
  }
  const share = (x, now, v) => (v === 'speed' ? (100 + x[v]) / (100 + now[v]) : x[v] / now[v]);
  // what is left of the fight values not asked for: part of the score of a question for a fight, in any other only between equal scores
  const left = (x, now, up) => ['melee', 'ranged', 'tough'].filter((v) => !up.includes(v)).reduce((n, v) => n * Math.min(1, share(x, now, v)), 1);
  const forFight = (up) => up.some((v) => ['melee', 'ranged', 'tough', 'hp'].includes(v));
  const scoreOf = (x, now, up) => up.reduce((n, v) => n * share(x, now, v), 1) * (forFight(up) ? left(x, now, up) : 1);
  const questions = [{ up: ['melee', 'tough'] }, { up: ['ranged'] }, { up: ['mine'] }, { up: ['mine', 'speed'], keep: { tough: 'now' } }, { up: ['tough'], keep: { melee: 'now' } }], bad = [], spared = [];
  let none = 0;
  for (let n = 0; n < 16; n++) {
    const calc = world();
    let every = null;
    for (const q of questions) {
      const found = await ask(calc, q, { exp: WORLD_EXP }), now = found.now.full;
      every ??= everyOutfit(calc, found.me);
      const allowed = every.filter((o) => Object.keys(q.keep || {}).every((v) => o[v] >= now[v] - 1e-9)), top = Math.max(...allowed.map((o) => scoreOf(o, now, q.up)));
      const scores = found.rows.map((r) => scoreOf(r.full, now, q.up));
      if (top < 1.02) none++;
      if (top < 1.02 ? scores.length : Math.abs(scores[0] - top) > 1e-6 || scores.some((s) => s < Math.max(1.02, top * 0.9) - 1e-6)) bad.push(`${n} ${JSON.stringify(q)}: best ${top.toFixed(4)}, shown ${scores.map((s) => s.toFixed(4)).join(' ')}`);
      if (scores.length && !forFight(q.up)) {
        const most = Math.max(...allowed.filter((o) => scoreOf(o, now, q.up) > top - 1e-6).map((o) => left(o, now, q.up))), is = left(found.rows[0].full, now, q.up);
        if (is < most - 1e-6) spared.push(`${n} ${JSON.stringify(q)}: most ${most.toFixed(4)}, shown ${is.toFixed(4)}`);
      }
    }
  }
  ok(!bad.length && none > 0 && none < 40, `16 made-up characters, ${questions.length} questions each: the first row scores as high as any combination, none scores under 0.9 of it, and with nothing 1.02 times as good there is no row (${none})`, bad.slice(0, 5).join('\n         '));
  ok(!spared.length, 'asked for mining or speed alone, the first row is of the best ones the one that loses the least for a fight', spared.slice(0, 5).join('\n         '));
}

console.log('GC4. the pieces a question may use');
{
  const worn = (...items) => items.map((item) => [item, 0, 0, 'worn']), bag = (...items) => items.map((item) => [item, 0, 0, 'bag']);
  const has = ({ choices }, item) => Object.values(choices).flat().some((c) => c.copies.some((x) => x.piece.item === item));
  const helms = [...worn('IronHelm', 'IronBreastArmor', 'IronPantsArmor'), ...bag('CopperHelm', 'BattleAxe')];
  const sets = [{ name: '평소용', worn: true, want: { head: 'IronHelm' }, weapon: 'BattleAxe' }, { name: '전투용', worn: false, want: { head: 'BronzeHelm' }, weapon: 'BattleAxe' }];
  const up = ['tough'], chests = [{ BronzeHelm: 1, SnowmanHelm: 1 }];

  const other = await ask({ mine: helms, sets }, { up, set: '전투용' }, { chests }), unnamed = await ask({ mine: helms, sets }, { up }, { chests });
  ok(!has(other, 'IronHelm') && has(other, 'BronzeHelm') && has(other, 'CopperHelm') && has(unnamed, 'IronHelm') && !has(unnamed, 'BronzeHelm') && has(other, 'BattleAxe') && has(unnamed, 'BattleAxe'),
    'the pieces of the other sets are out, those of the set asked about (none named: the one worn) are in, a weapon is never taken by a set');
  const fresh = await ask({ mine: [...helms, ['BronzeHelm', 0, 0, 'set:전투용']], sets }, { up: ['mine'], set: '채광용' }, { chests: [{ SnowmanHelm: 1 }] });
  ok(!has(fresh, 'IronHelm') && !has(fresh, 'BronzeHelm') && has(fresh, 'SnowmanHelm') && has(fresh, 'BattleAxe') && fresh.now.fresh === '채광용' && fresh.now.pieces.some((p) => p.item === 'IronHelm') && fresh.now.weapon.item === 'BattleAxe',
    'a name no set has is a set to be made: out of the pieces of no set, compared with what is worn');
  const bows = await ask({ mine: helms, shoots: ['IronBow'] }, { up }, { chests: [{ IronBow: 1, HandMortar: 1 }] });
  ok(has(bows, 'IronBow') && !has(bows, 'HandMortar'), 'of the ranged weapons only those the body shoots');
  const used = await ask({ mine: helms }, { up, used: ['IronHelm', 'BattleAxe'] }, { chests }), two = await ask({ mine: helms }, { up, used: ['BronzeHelm'] }, { chests: [{ BronzeHelm: 2 }] });
  ok(!has(used, 'IronHelm') && has(used, 'BattleAxe') && has(two, 'BronzeHelm'), 'used takes one piece a name, no weapon');
  const others = await ask({ mine: helms, others: ['BronzeHelm', 'CopperHelm'] }, { up }, { chests });
  ok(!has(others, 'BronzeHelm') && has(others, 'CopperHelm'), "what another member's set waits for is out of the chests, not out of this one's bag");
  const not = await ask({ mine: helms }, { up, not: ['IronHelm', 'BattleAxe'] }, { chests, recipes: ['IronHelm'] });
  ok(!has(not, 'IronHelm') && !has(not, 'BattleAxe') && has(not, 'SnowmanHelm'), 'not leaves an item out, to be made too, and a weapon');

  // the iron helm is the best of the three
  const items = (r) => [...r.picks, r.weapon].flatMap((c) => c.copies.map((x) => x.piece.item));
  const three = [...worn('CopperHelm', 'IronBreastArmor', 'IronPantsArmor'), ...bag('IronHelm', 'BronzeHelm', 'BattleAxe')];
  const rowsOf = async (calc, q) => (await ask({ mine: three, ...calc }, { up, ...q })).rows.map(items);
  const plainRows = await rowsOf({}, {}), withRows = await rowsOf({}, { with: ['BronzeHelm'] }), notRows = await rowsOf({}, { not: ['IronHelm'] }), setRows = await rowsOf({ sets: [{ name: '평소용', worn: true, want: {}, weapon: '' }, { name: '전투용', worn: false, want: { head: 'IronHelm' }, weapon: '' }] }, {});
  ok(plainRows.length && plainRows.every((r) => r.includes('IronHelm')) && [withRows, notRows, setRows].every((rows) => rows.length && rows.every((r) => r.includes('BronzeHelm'))),
    'the rows keep to with, not and the other sets', JSON.stringify([plainRows, withRows, notRows, setRows]));
}

console.log('GC5. what is to be made, what is compared with, what cannot be reckoned');
{
  const worn = (...items) => items.map((item) => [item, 0, 0, 'worn']);
  const armour = worn('IronHelm', 'IronBreastArmor', 'IronPantsArmor'), axe = ['BattleAxe', 0, 0, 'bag'];
  const items = (r) => [...r.picks, r.weapon].flatMap((c) => c.copies.map((x) => x.piece.item)).sort().join();
  const made = (r) => [...r.picks, r.weapon].flatMap((c) => c.copies).filter((x) => x.recipe).map((x) => x.piece.item).join();
  const answer = (calc, q, more) => gearAnswer({ q: 'gear', ...q }, ctxOf(calc, more));

  // no wood, no bars: only the row to be made when nothing at hand is better, else the best at hand after it
  const armed = await answer({ mine: armour }, { up: ['melee'] }, { recipes: ['WoodSword'] });
  ok(armed.err === null && armed.hits === 1 && armed.text.includes('재료 모자람: Wood ') && armed.text.includes('지금 가진 것과 재료로 나은 조합은 없음'), 'with no weapon at hand the outfit to be made is shown with what it lacks', armed.text);
  const both = (await ask({ mine: [...worn('CopperHelm', 'CopperBreastArmor'), axe] }, { up: ['tough'] }, { chests: [{ BronzeHelm: 1 }], recipes: ['IronHelm', 'IronBreastArmor'] })).rows;
  ok(both.length >= 2 && made(both[0]) && made(both.at(-1)) === '' && items(both.at(-1)).includes('BronzeHelm'), 'when every row lacks materials the best of what is there is the last one', JSON.stringify(both.map(items)));

  // the materials of the iron helm alone are there: it is made, not left out with the breast armour
  const helm = { recipes: ['IronHelm'] }, carried = Object.fromEntries(kg.recipeOf(game, game.byName.get('IronHelm'), ctxOf({}, helm).view).mats.map(({ k, n }) => [game.nodes[k].name, n]));
  const one = (await ask({ mine: [...worn('CopperHelm', 'CopperBreastArmor'), axe] }, { up: ['tough'] }, { chests: [{ BronzeHelm: 1 }], recipes: ['IronHelm', 'IronBreastArmor'], carried })).rows;
  ok(one.length >= 2 && made(one.at(-1)) === 'IronHelm', 'when every row lacks materials the last one may be made of those that are there', JSON.stringify(one.map(made)));

  // two rings to make share their materials, there for one: one is made, and the pair does not hide it
  const ring = { recipes: ['SwiftRing'] }, mats = (item, more, n) => Object.fromEntries(kg.recipeOf(game, game.byName.get(item), ctxOf({}, more).view).mats.map((m) => [game.nodes[m.k].name, m.n * n]));
  const fast = async (n) => (await ask({ mine: [...armour, axe] }, { up: ['speed'] }, { ...ring, carried: mats('SwiftRing', ring, n) })).rows;
  const [none, single, pair] = [await fast(0), await fast(1), await fast(2)].map((rows) => rows.map(made));
  ok(none.length === 1 && single.at(-1) === 'SwiftRing' && single[0] === 'SwiftRing,SwiftRing' && pair.length === 1, 'what can be made is judged by the materials of the whole row', JSON.stringify([none, single, pair]));

  // a necklace that does nothing here is no change: nothing is short for it
  const idle = Object.values(game.nodes).find((n) => n.name && reckon.partOf(n.name) === 'necklace' && !Object.keys(reckon.piece(n.name).effects).length && !reckon.piece(n.name).set && (game.out[game.byName.get(n.name)]?.crafted_at || []).length).name;
  const useless = (await ask({ mine: [...worn('CopperHelm', 'IronBreastArmor', 'IronPantsArmor'), axe] }, { up: ['tough'] }, { chests: [{ IronHelm: 1 }], recipes: [idle] })).rows;
  ok(useless.length === 1 && made(useless[0]) === '' && items(useless[0]).includes('IronHelm'), `a change that gives nothing is put back (${idle})`, JSON.stringify(useless.map(items)));

  // a set that is not worn: against what it has now, its own pieces are no change; the same helm from elsewhere is one
  const sets = [{ name: '평소용', worn: true, want: { head: 'IronHelm' }, weapon: '' }, { name: '전투용', worn: false, want: { chest: 'IronBreastArmor' }, weapon: '' }];
  const spare = await answer({ mine: [armour[0], ['IronBreastArmor', 0, 0, 'set:전투용'], axe, ['IronHelm', 0, 0, 'bag']], sets }, { up: ['tough'], set: '전투용' }), row = spare.text.split('\n').find((l) => l.startsWith('가. '));
  ok(row === '가. 머리 IronHelm' && spare.text.includes("\n세팅 '전투용'에 지금 든 것: IronBreastArmor "), 'a set that is not worn is compared with what it has now', row);

  const quick = await answer({ mine: [...armour.slice(1), ['GingerbreadHoodHelm', 0, 0, 'worn']] }, { up: ['hp'] });
  ok(/글로만: [^\n]*공격 속도 \+3[^\n]*\[GingerbreadHoodHelm\]/.test(quick.text), 'with no weapon to reckon it by, an attack speed is said in words', quick.text);

  // a weapon given up is a loss, not a value less to compare
  const arms = { mine: [...worn('CopperHelm', 'IronBreastArmor', 'IronPantsArmor'), axe, ['IronBow', 0, 0, 'bag']], bow: ['IronBow', 0, 0], shoots: ['IronBow'] }, spot = { chests: [{ IronHelm: 1, RingOfStone: 1 }] };
  const kept = await ask(arms, { up: ['tough'] }, spot), noBow = await ask(arms, { up: ['tough'], not: ['IronBow'] }, spot), dig = await ask({ ...arms, tool: ['IronMiningPick', 0, 0] }, { up: ['mine'], not: ['IronBow'] }, spot);
  ok(kept.rows.length && !noBow.rows.length && !noBow.fits && dig.rows.length && dig.rows[0].full.ranged === 0 && dig.axes.includes('ranged'), 'an outfit without the bow is worth nothing in a fight, and has 0 ranged damage when mining');

  // a set holds a piece on each armour part
  const wornSet = [{ name: '평소용', worn: true, want: { head: 'IronHelm', chest: 'IronBreastArmor', legs: 'IronPantsArmor' }, weapon: '' }], more = { chests: [{ BronzeHelm: 1, GingerbreadBreastArmor: 1, RingOfStone: 1 }] };
  const noLegs = await ask({ mine: [...armour, axe], sets: wornSet }, { up: ['mine'], set: '채광용' }, more), taken = await ask({ mine: [...armour, axe] }, { up: ['mine'], not: ['IronPantsArmor'] }, more), bald = await ask({ mine: [...armour.slice(1), axe] }, { up: ['mine'] }, { chests: [{ RingOfStone: 1 }] });
  ok(!noLegs.rows.length && noLegs.bare.join() === 'legs' && !taken.rows.length && taken.bare.join() === 'legs' && bald.rows.length, 'no row takes off armour or makes a set without some; a part that is empty now may stay so', JSON.stringify([noLegs.bare, taken.bare, bald.rows.length]));

  // the tool is reinforced as the clothes are
  const pick = (await ask({ mine: [...armour, axe], tool: ['ScarletMiningPick', 0, 0] }, { up: ['mine'] })).now, { conds } = reckon.piece('ScarletMiningPick', 0, 1);
  ok(pick.full.mine > pick.is.mine && pick.full.mine - pick.is.mine === reckon.addConds({}, conds).mining - reckon.piece('ScarletMiningPick').effects.mining, 'mining is reckoned with the tool as it is and reinforced', JSON.stringify([pick.is.mine, pick.full.mine]));

  // no outfit left keeps the health of now
  const lost = await ask({ mine: [...armour, axe] }, { up: ['melee'], keep: { hp: 'now' }, not: ['IronHelm'] }, { chests: [{ CopperHelm: 1, RitualDagger: 1 }] });
  ok(!lost.rows.length && lost.tops.hp < lost.now.full.hp && !lost.fits, 'keep "now" that nothing left can keep is said with the most there is', JSON.stringify(lost.tops));

  // what cannot be reckoned is said, the rest is reckoned
  const better = { chests: [{ IronHelm: 1, BronzeHelm: 1 }] }, low = { mine: [...worn('CopperHelm', 'IronBreastArmor', 'IronPantsArmor'), axe] };
  const odd = await answer(low, { up: ['tough', 'ranged', 'luck'], keep: { hp: 'now', luck: 3 }, with: ['IronHelm', 'BronzeHelm', 'NoSuchItem'], foe: 'Caveling' }, better), said = odd.text.split('\n')[1];
  ok(odd.err === null && odd.hits > 0 && ['foe', 'luck', 'NoSuchItem', '원거리', '한 벌에'].every((w) => said.includes(w)), 'a field, a value, an item that is not known, a weapon that is not there and pieces that do not go together are said and left out', said);
  // the caveling helm hits harder than the iron one and has no armour
  const iron = { mine: [...armour, axe] }, noFight = (chests, exp = { fought: [], patterns: [], variants: [] }) => ask(iron, { up: ['melee', 'tough'] }, { chests: [chests], exp });
  const bareHead = await noFight({ CavelingHelm: 1 }), sword = await noFight({ CavelingHelm: 1, RitualDagger: 1 });
  const foughtNoPat = await noFight({ CavelingHelm: 1 }, { fought: ['Caveling'], patterns: [], variants: [] });
  ok(bareHead.ask.up.join() === 'melee' && !bareHead.rows.length && sword.rows.length && !items(sword.rows[0]).includes('CavelingHelm') && foughtNoPat.ask.up.join() === 'melee' && !foughtNoPat.rows.length, 'with nobody fought or 0 experienced patterns the armour and the health get no lower', JSON.stringify([bareHead.rows.map(items), sword.rows.map(items), foughtNoPat.rows.map(items)]));
  const noCalc = await gearAnswer({ q: 'gear', up: ['tough'] }, { ...ctxOf({}), calc: null });
  ok(noCalc.hits === 0 && noCalc.err.includes('실려 오지 않음'), 'values that did not come are the whole answer', JSON.stringify(noCalc));
  // GA-1: witnessed-only attack pattern feeds into tough calculation and names that foe.
  const witnessedOnly = await answer({ mine: [...armour, axe] }, { up: ['tough'] }, { exp: { fought: [], patterns: [['LarvaHiveBoss', 'mortar:9300']], variants: [] } });
  ok(witnessedOnly.err === null && witnessedOnly.text.includes(itemNames.displayOf('LarvaHiveBoss')) && !witnessedOnly.text.includes('버티기는 셈하지 못함'),
    'GA-1: witnessed-only attack pattern is included in tough gearAnswer output',
    witnessedOnly.text.slice(0, 260));
}

console.log(fails === 0 ? `ALL ${checks} GEAR-CALC CHECKS OK` : `${fails}/${checks} FAILED`);
process.exit(fails ? 1 : 0);
