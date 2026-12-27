// gear-reckon.mjs and gear-calc.mjs: the formulas the mod has too (Tools/core-tests/fixtures/gear-reckon-table.json, the same rows as
// core-tests GearReckonTests), the attack interval, sets, reinforcement and levels, the outfits shown against every combination there is,
// and the pieces a question may use.
// Run: node test/gear-calc.test.mjs   (needs the game graph: KG_DATA or Tools/knowledge/data)
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { armorOf, createReckoner, reinforcedDamage, swingOf, takenOf, ticksOf } from '../gear-reckon.mjs';
import { findOutfits, gearAnswer, pickRows } from '../gear-calc.mjs';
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
  const broken = reckon.outfit([], reckon.brokenNow(reckon.piece('BattleAxe', 0, -1)), { always: [], pack: [], tool: null, foes: [] });
  ok(broken.swing === 10 && broken.ticks === 8 && broken.melee === 25, 'a broken weapon as it is now: 10 a hit at the bare 0.4 s, not its own 0.6 s', JSON.stringify([broken.swing, broken.ticks, broken.melee]));
  const aura = conditionNamed('AuraApplyDamageIncrease'), got = conditionNamed('AuraDamageIncrease');
  ok(reckon.sum([], [[aura, 250]]).effects.dmg === 250 && reckon.fromAura(got) && !reckon.fromAura(aura) && reckon.sum([reckon.piece('CrystalMeteorShardOffhand')]).effects.dmg > 0,
    "an aura that raises the damage of its wearer and the allies is in the wearer's own damage");
  ok(reckon.piece('CopperSword', 9).damage === 166 && reckon.piece('CopperSword', 9).conds.length === 0 && reckon.piece('CopperSword').damage === 50, 'a weapon with no effects by level still hits by its level');
}

const NOTHING = { base: 'base', mine: [], odd: [], tool: null, held: null, last: {}, timed: {}, sum: {}, foes: { Caveling: [102, 0], SlimeBoss: [44, 1] }, recent: ['Caveling'], sets: [], others: [] };
const ctxOf = (calc, { chests = [], recipes = [] } = {}) => {
  const made = recipes.map((item) => game.byName.get(item));
  return {
    calc: { ...NOTHING, ...calc }, stock: { has: true, chests: chests.map((items, i) => ({ key: `chest:${i}`, base: 'base', items })), know: { items: {}, noway: [], unseen: [] } }, bag: {}, game, itemNames,
    view: { open: new Set(), seen: new Set(), drops: [], recipes: new Set(made), stations: new Set(made.flatMap((k) => (game.out[k].crafted_at || []).map((e) => e[2]))) },
  };
};
const ask = (calc, q, more) => findOutfits({ q: 'gear', ...q }, ctxOf(calc, more), reckon);

console.log('GC3. the outfits shown are those every combination gives');
{
  let seed = 26;
  const rnd = (n) => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return Math.floor(seed / 0x80000000 * n); };
  const named = (part) => Object.values(game.nodes).filter((n) => n.name && reckon.partOf(n.name) === part && n.lv <= 14);
  const items = Object.fromEntries(['ring', 'head', 'chest', 'legs', 'necklace', 'offhand', 'weapon'].map((part) => [part, named(part).map((n) => n.name)]));
  const setsOf = (part) => items[part].filter((item) => reckon.piece(item).set);
  // four choices a part: armour and weapons of four, a necklace and an offhand of three (or none), rings of two kinds; many of a few sets
  function world() {
    const mine = [], sets = [0, 1].map(() => { const l = setsOf('head'); return reckon.piece(l[rnd(l.length)]).set; });
    for (const [part, n] of Object.entries({ head: 4, chest: 4, legs: 4, necklace: 3, offhand: 3, ring: 2, weapon: 4 })) {
      const chosen = new Set(items[part].filter((item) => sets.includes(reckon.piece(item).set)).slice(0, 2));
      while (chosen.size < n) chosen.add(items[part][rnd(items[part].length)]);
      for (const item of [...chosen].slice(0, n)) mine.push([item, rnd(3) ? 0 : 1 + rnd(16), rnd(4) ? 0 : 1, 'bag']);
    }
    const last = Object.fromEntries([['ArmorPercentageIncrease', 90], ['IncreasedMaxHealthPercentage', 12], ['AllDamageIncrease', 200], ['MiningPercentageIncrease', 20], ['MeleeAttackSpeedIncrease', 70], ['CritChance', 10], ['ArmorIncrease', 40]].map(([name, top]) => [conditionNamed(name), rnd(top)]));
    return { mine, last, tool: ['IronMiningPick', 0, 0] };
  }
  const ALL = ['melee', 'mine', 'tough', 'hp', 'speed', 'dodge'], EPS = 1e-9, inPoints = (v) => v === 'speed' || v === 'dodge';
  function everyOutfit(calc, me) {
    const of = (part) => calc.mine.filter(([item]) => reckon.partOf(item) === part).map((x) => reckon.piece(...x.slice(0, 3)));
    const [a, b] = of('ring'), outfits = [];
    for (const ring of [[], [a], [b], [a, b]]) for (const head of of('head')) for (const chest of of('chest')) for (const legs of of('legs'))
      for (const necklace of [null, ...of('necklace')]) for (const offhand of [null, ...of('offhand')]) for (const weapon of of('weapon'))
        outfits.push(reckon.outfit([...ring, head, chest, legs, necklace, offhand].filter(Boolean), weapon, me));
    return outfits;
  }
  // none of `list` matches or beats another in every value
  function best(list) {
    const kept = [];
    const covers = (x, y) => x.every((v, i) => v >= y[i] - EPS);
    for (const m of list) {
      if (kept.some((x) => covers(x, m))) continue;
      for (let i = kept.length - 1; i >= 0; i--) if (covers(m, kept[i])) kept.splice(i, 1);
      kept.push(m);
    }
    return kept;
  }
  const shown = (rows) => rows.map((r) => r.m.map((v) => v.toFixed(6)).join(' ')).join(' | ');
  const questions = [{ up: ['melee'] }, { up: ['tough'] }, { up: ['mine', 'speed'], foe: 'SlimeBoss' }, { up: ['melee', 'tough'], foe: 'SlimeBoss' }, { up: ['melee', 'mine', 'tough'] }, { up: ['hp'], keep: { melee: 'now', mine: 'now' } }];
  // the rule of the rows in its own words: each is clearly better than every one before it in some value — in one asked for, if any outfit
  // near the best is so — and fewer than four are shown only when no other one is
  const better = (x, than, v) => (inPoints(v) ? x[v] - than[v] >= 10 - EPS : x[v] >= than[v] * 1.1 - EPS);
  const stands = (x, rows, values) => rows.every((than) => values.some((v) => better(x, than, v)));
  const followsRule = (rows, near, up) => (rows.length === 4 || !near.some((o) => stands(o, rows, ALL)))
    && rows.every((x, i) => !i || stands(x, rows.slice(0, i), near.some((o) => stands(o, rows.slice(0, i), up)) ? up : ALL));
  const bad = [], unruly = [];
  for (let n = 0; n < 20; n++) {
    const calc = world(), outfits = new Map();
    for (const q of questions) {
      const found = await ask(calc, q), axes = [...new Set([...q.up, ...ALL])];
      if (!outfits.has(q.foe)) outfits.set(q.foe, everyOutfit(calc, found.me));
      const allowed = outfits.get(q.foe).filter((o) => Object.entries(found.floors).every(([v, low]) => o[v] >= low - EPS));
      const front = best(allowed.map((o) => q.up.map((v) => o[v])));
      const near = allowed.filter((o) => front.some((f) => q.up.every((v, i) => o[v] >= (inPoints(v) ? f[i] - 5 : f[i] * 0.95) - EPS)));
      if (!followsRule(found.rows.map((x) => x.is), near, q.up)) unruly.push(`${n} ${JSON.stringify(q)} ${shown(found.rows)}`);
      const rows = pickRows(best(near.map((o) => axes.map((v) => o[v]))).map((m) => ({ m })), axes, q.up, found.now);
      if (shown(rows) !== shown(found.rows) || !found.rows.every((r) => axes.every((v, i) => r.is[v] >= r.m[i] - EPS))) bad.push(`${n} ${JSON.stringify(q)}\n         every: ${shown(rows)}\n         shown: ${shown(found.rows)}`);
    }
  }
  ok(!bad.length, `20 made-up characters, ${questions.length} questions each: the same rows, and putting parts back to what is worn loses nothing`, bad.slice(0, 3).join('\n         '));
  ok(!unruly.length, 'each row is clearly better than every one before it in some value, and none that is so is left out', `${unruly.length}: ${unruly.slice(0, 3).join('\n         ')}`);
}

console.log('GC4. the pieces a question may use');
{
  const worn = (...items) => items.map((item) => [item, 0, 0, 'worn']), bag = (...items) => items.map((item) => [item, 0, 0, 'bag']);
  const has = ({ choices }, item) => Object.values(choices).flat().some((c) => c.copies.some((x) => x.piece.item === item));
  const helms = [...worn('IronHelm', 'IronBreastArmor', 'IronPantsArmor'), ...bag('CopperHelm', 'BattleAxe')];
  const sets = [{ name: '평소용', worn: true, want: { head: 'IronHelm' }, weapon: 'BattleAxe' }, { name: '전투용', worn: false, want: { head: 'BronzeHelm' }, weapon: 'BattleAxe' }];
  const up = ['tough'], chests = [{ BronzeHelm: 1, SnowmanHelm: 1 }];

  const other = await ask({ mine: helms, sets }, { up, set: '전투용' }, { chests }), none = await ask({ mine: helms, sets }, { up }, { chests });
  ok(!has(other, 'IronHelm') && has(other, 'BronzeHelm') && has(other, 'CopperHelm') && !has(none, 'IronHelm') && !has(none, 'BronzeHelm') && has(other, 'BattleAxe') && has(none, 'BattleAxe'),
    'the pieces of the other sets are out, those of the set asked about are in, a weapon is never taken by a set');
  const used = await ask({ mine: helms }, { up, used: ['IronHelm', 'BattleAxe'] }, { chests }), two = await ask({ mine: helms }, { up, used: ['BronzeHelm'] }, { chests: [{ BronzeHelm: 2 }] });
  ok(!has(used, 'IronHelm') && has(used, 'BattleAxe') && has(two, 'BronzeHelm'), 'used takes one piece a name, no weapon');
  const others = await ask({ mine: helms, others: ['BronzeHelm', 'CopperHelm'] }, { up }, { chests });
  ok(!has(others, 'BronzeHelm') && has(others, 'CopperHelm'), "what another member's set waits for is out of the chests, not out of this one's bag");
  const not = await ask({ mine: helms }, { up, not: ['IronHelm', 'BattleAxe'] }, { chests, recipes: ['IronHelm'] });
  ok(!has(not, 'IronHelm') && !has(not, 'BattleAxe') && has(not, 'SnowmanHelm'), 'not leaves an item out, to be made too, and a weapon');

  // the search picks any of the pieces that give nothing asked for; what is worn would come back but for the question
  const items = (r) => [...r.picks, r.weapon].flatMap((c) => c.copies.map((x) => x.piece.item));
  const rowsOf = async (calc, q) => (await ask({ mine: helms, ...calc }, q, { chests })).rows.map(items);
  const withRows = await rowsOf({}, { up: ['melee'], with: ['CopperHelm'] }), notRows = await rowsOf({}, { up: ['melee'], not: ['IronHelm'] }), setRows = await rowsOf({ sets }, { up: ['melee'], set: '전투용' });
  ok(withRows.length && withRows.every((r) => r.includes('CopperHelm')) && notRows.length && notRows.every((r) => !r.includes('IronHelm')) && setRows.length && setRows.every((r) => !r.includes('IronHelm')),
    'putting parts back to what is worn keeps with, not and the other sets', JSON.stringify([withRows, notRows, setRows]));
}

console.log('GC5. what is to be made, what is worn, what no value shows');
{
  const worn = (...items) => items.map((item) => [item, 0, 0, 'worn']);
  const armour = worn('IronHelm', 'IronBreastArmor', 'IronPantsArmor'), axe = ['BattleAxe', 0, 0, 'bag'];
  const items = (r) => [...r.picks, r.weapon].flatMap((c) => c.copies.map((x) => x.piece.item)).sort().join();
  const made = (r) => [...r.picks, r.weapon].flatMap((c) => c.copies).filter((x) => x.recipe).map((x) => x.piece.item).join();

  // no melee weapon but one to be made, and no wood: the row to be made and the best of what is there
  const bare = (await ask({ mine: armour }, { up: ['hp'] }, { recipes: ['WoodSword'] })).rows;
  const armed = await gearAnswer({ q: 'gear', up: ['melee'] }, ctxOf({ mine: armour }, { recipes: ['WoodSword'] }));
  ok(bare.length === 2 && made(bare[0]) === 'WoodSword' && made(bare[1]) === '' && armed.err === null && armed.hits === 1 && armed.text.includes('재료 모자람: Wood '),
    'with no weapon at hand the outfit to be made is shown with what it lacks', JSON.stringify([bare.map(items), armed.err, armed.hits]));

  // armour past what the foe can do: the necklace to be made is of no use, so nothing is short and nothing is said twice
  const sure = { mine: [...armour, axe], foes: { Caveling: [10, 0] } }, useless = (await ask(sure, { up: ['tough'] }, { recipes: ['IronChunkNecklace'] })).rows;
  ok(useless.length === 1 && made(useless[0]) === '', 'whether everything is short is judged once the useless pieces are back to what is worn', JSON.stringify(useless.map(items)));

  // the helm worn is another set's: the one of the row is another piece, said so, and never one to be made in its place
  const sets = [{ name: '평소용', worn: true, want: { head: 'IronHelm' }, weapon: '' }, { name: '전투용', worn: false, want: {}, weapon: '' }];
  const spare = await gearAnswer({ q: 'gear', up: ['tough'], set: '전투용' }, ctxOf({ mine: [...armour, axe, ['IronHelm', 0, 0, 'bag']], sets })), row = spare.text.split('\n').find((l) => l.startsWith('가. '));
  ok(row === '가. 머리 IronHelm', 'a part is as it is now only with the very piece worn', row);

  const quick = await gearAnswer({ q: 'gear', up: ['hp'] }, ctxOf({ mine: [...armour.slice(1), ['GingerbreadHoodHelm', 0, 0, 'worn']] }));
  ok(/글로만: [^\n]*공격 속도 \+3[^\n]*\[GingerbreadHoodHelm\]/.test(quick.text), 'with no weapon to reckon it by, an attack speed is said in words', quick.text);
}

console.log(fails === 0 ? `ALL ${checks} GEAR-CALC CHECKS OK` : `${fails}/${checks} FAILED`);
process.exit(fails ? 1 : 0);
