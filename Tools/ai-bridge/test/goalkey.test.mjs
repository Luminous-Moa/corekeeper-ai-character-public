// 기억고침묶음 6 (사용자 결정 2026-11-25; work/2026-11/2026-11-25-goal질의-0개-원인.md 4절 안 1·안 2): a goal key with nothing under
// it is read as the key it plainly meant when exactly one has a record, said in "(목표 키를 고쳐 읽음: g:A→g:B)"; else the
// same item's other verb keys, a verb that is not one, the near keys are listed. The nine (a) queries of 1.4 as scenes;
// the table GOAL_VERBS = Core/AIGoalKinds.cs; a key with records = the bytes of before (its text has no note).
// Run: KG_DATA=<Tools/knowledge/data> node test/goalkey.test.mjs (needs the game graph: the smelting and seed swaps). Writes
// only under the OS temp folder.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import * as M from '../memgraph.mjs';
import * as Q from '../memquery.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${String(extra).slice(0, 1500)}` : ''}`); } else console.log(`  [OK] ${what}`); };
const game = M.loadGame(process.env.KG_DATA || M.DEFAULT_KG);
if (!game) { console.log('needs the game graph (KG_DATA)'); process.exit(1); }

// ---------------------------------------------------------------- 1. the verb table = the mod's (AIGoalKinds.cs)
console.log('1. GOAL_VERBS = Core/AIGoalKinds.cs');
const cs = fs.readFileSync(path.join(HERE, '..', '..', '..', 'Assets', 'AIPlayerSpike', 'Scripts', 'Core', 'AIGoalKinds.cs'), 'utf8');
const rows = [...cs.matchAll(/new AIGoalKindInfo\(GoalKind\.\w+, "([a-z_]+)", GoalItemMode\.\w+, [^,]+, GoalCompletion\.\w+, GoalFeature\.\w+, (?:true|false), GoalExperienceItem\.(\w+)((?:, "[^"]*")*)\)/g)]
  .map((m) => [m[1], { Always: 'always', WhenPresent: 'when', None: 'none' }[m[2]], [...m[3].matchAll(/"([^"]*)"/g)].map((x) => x[1])]);
const js = Object.entries(Q.GOAL_VERBS).map(([w, [mode, words]]) => [w, mode, words]);
ok(rows.length === 26 && JSON.stringify(rows) === JSON.stringify(js) && Q.GOAL_VERBS.pickup?.[0] === 'none' && Q.GOAL_ITEMLESS.includes('pickup') && Q.GOAL_VERBS.clear_floor?.[0] === 'when' && !Q.GOAL_ITEMLESS.includes('clear_floor'), `the table: wire names, key item rule (ExperienceItem) and HostWords as the C# table (${rows.length} verbs)`, `${JSON.stringify(rows)}\n${JSON.stringify(js)}`);
// 2차 검수 반영: the verbs whose goal takes no item = GoalItemMode.None in the C# table (only those take a verb word's bare key)
const itemless = [...cs.matchAll(/new AIGoalKindInfo\(GoalKind\.\w+, "([a-z_]+)", GoalItemMode\.None,/g)].map((m) => m[1]);
ok(JSON.stringify([...itemless].sort()) === JSON.stringify([...Q.GOAL_ITEMLESS].sort()) && !Q.GOAL_ITEMLESS.includes('store'), `GOAL_ITEMLESS = the C# GoalItemMode.None verbs (${itemless.join(', ')}); store is not one`);
ok(Object.entries(Q.GOAL_VERB_ALIAS).every(([w, v]) => Q.GOAL_VERBS[v] && !Q.GOAL_VERBS[w]) && JSON.stringify(Q.GOAL_VERB_ALIAS) === '{"hoe":"farm","stash":"store","mine":"gather"}', 'the verb words: hoe → farm, stash → store, mine → gather (not wire names themselves)');

// ---------------------------------------------------------------- the made-up world: the keys of 1.4 (a)
const ROOT = fs.mkdtempSync(path.join(os.tmpdir(), 'goalkey-test-'));
const W = 'c'.repeat(32), dir = path.join(ROOT, W, 'claude');
fs.mkdirSync(dir, { recursive: true });
let nid = 0, play = 0, run = 0;
const ev = [{ id: ++nid, sess: 's1', t: 1763000000, play: 0, world: W, char: 'claude', kind: 'session_start', run: null, ents: [], src: 'game', d: {} }];
const attempt = (key, item = null, outcome = 'completed') => {
  const r = `s1.${++run}`; play += 120;
  ev.push({ id: ++nid, sess: 's1', t: 1763000000 + play, play, world: W, char: 'claude', kind: 'goal_start', run: r, ents: item ? [`item:${item}`] : [], src: 'llm', d: { key, count: 1, source: 'llm' } });
  play += 60;
  ev.push({ id: ++nid, sess: 's1', t: 1763000000 + play, play, world: W, char: 'claude', kind: 'goal_end', run: r, ents: item ? [`item:${item}`] : [], src: 'game', d: { run: r, key, item: item || '', count: 1, outcome, got: 1, secs: 60, play0: play - 60, play1: play } });
};
for (let i = 0; i < 7; i++) attempt('explore');
attempt('smelt:CopperBar', 'CopperBar');
for (let i = 0; i < 3; i++) attempt('farm');
attempt('farm:HeartBerrySeed', 'HeartBerrySeed');
for (let i = 0; i < 3; i++) attempt('store:CopperSword', 'CopperSword');
attempt('store:BombPepperSeed', 'BombPepperSeed');
attempt('store');
attempt('gather:CopperOre', 'CopperOre');
attempt('smelt:ChristmasPresent', 'ChristmasPresent');   // (made at Santa's helper, not a furnace)
attempt('farm:BombPepperPlant', 'BombPepperPlant'); attempt('farm:BombPepperSeed', 'BombPepperSeed');
attempt('smelt:Plank', 'Plank');   // (a table saw's output: not smelting)
for (let i = 0; i < 4; i++) attempt('store');   // bare store: '모두 넣기' (5 in all)
for (let i = 0; i < 2; i++) attempt('sleep');   // sleep: the experience key without an item (AIGoalKinds.ExperienceKey)
attempt('use:HealingPotion', 'HealingPotion');   // use: the experience key with the item
fs.writeFileSync(path.join(dir, 'events.jsonl'), ev.map((e) => JSON.stringify(e)).join('\n') + '\n');
fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: play + 60 }));
fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ version: 1, seenId: [], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
const ctx = M.context({ root: ROOT, world: W, member: 'claude', game, tile: [0, 0] });
const q = (key) => M.runQuery(ctx, { q: 'goal', key });
const first = (r) => r.text.split('\n')[0];

// ---------------------------------------------------------------- 2. the nine (a) of 1.4
console.log('2. the nine (a) queries');
const scenes = [
  ['#46·#47·#54', 'g:explore:160,31', 'g:explore'],   // a verb that takes no item, a value after it
  ['#5', 'g:craft:CopperBar', 'g:smelt:CopperBar'],   // a furnace's output under craft
  ['#24', 'g:hoe:CopperHoe', 'g:farm'],   // a verb word (hoe → farm); farm:CopperHoe has no record, the verb alone
  ['#53', 'g:stash:BombPepperSeed', 'g:store:BombPepperSeed'],   // stash → store, the item kept (bare store has records too)
  ['#18', 'g:smelt:CopperOre', 'g:smelt:CopperBar'],   // the material put in → what comes out
  ['#28', 'g:farm:HeartBerryPlant', 'g:farm:HeartBerrySeed'],   // the plant → its seed
];
for (const [n, a, b] of scenes) {
  const r = q(a), want = q(b);
  ok(r.text === `(목표 키를 고쳐 읽음: ${a}→${b})\n${want.text}` && r.hits === want.hits && r.hits > 0 && !r.err, `${n} ${a}: read as ${b} (one key with a record), said in the first line; the rest = the ${b} result`, r.text.split('\n').slice(0, 2).join(' / '));
}
const give = q('g:give:CopperSword');
ok(give.hits === 0 && give.text === 'g:give:CopperSword: 기록 없음. 같은 물건의 목표 키: g:store:CopperSword(시도 3)', '#35 g:give:CopperSword: give and store mean other things — not read; the same item\'s store key listed with its attempts', give.text);

// ---------------------------------------------------------------- 3. the other notes; records = as before
console.log('3. notes, as before');
const dig = q('g:dig:expand');
ok(dig.hits === 0 && dig.text === `g:dig:expand: 기록 없음. dig는 목표 동사가 아님 — 있는 동사: ${Object.keys(Q.GOAL_VERBS).join('·')}`, 'a verb the mod does not have (#45 dig): said, with the verbs there are', dig.text);
const two = q('g:hoe:BombPepperPlant');
ok(two.hits === 0 && !two.text.startsWith('(목표 키') && two.text.includes('뜻이 가까운 목표 키(하나로 정하지 않음): g:farm:BombPepperPlant(시도 1), g:farm:BombPepperSeed(시도 1)'), 'two keys with a record: none chosen, both listed', two.text);

// ---------------------------------------------------------------- 4. review-2: the bare verb only for an item-less goal, the swaps narrowed
console.log('4. review-2');
const noBare = ['g:stash:Furnace', 'g:보관:InventoryChest', 'g:stash:Wood', 'g:stash:WoodenWorkBench', 'g:보관:CopperOre'].map((k) => [k, q(k)]);
ok(noBare.every(([, r]) => !r.text.startsWith('(목표 키') && r.hits === 0), 'review-2 중요-1 (224 of the sweep): stash:<item> / 보관:<item> with no store:<item> record is never read as g:store (모두 넣기, another goal)', noBare.map(([k, r]) => `${k}: ${first(r)}`).join('\n'));
ok(q('g:hoe:CopperHoe').text.startsWith('(목표 키를 고쳐 읽음: g:hoe:CopperHoe→g:farm)') && q('g:밭:Wood').text.startsWith('(목표 키를 고쳐 읽음: g:밭:Wood→g:farm)'), 'hoe:<item> / 밭:<item> → g:farm still (farm takes no item in the mod)');
ok(q('g:store:all').text.startsWith('(목표 키를 고쳐 읽음: g:store:all→g:store)'), 'a value that is not an item (store:all) still drops it (rule 1, not the bare guess)');
const seedOther = ['g:take:HeartBerryPlant', 'g:store:HeartBerryPlant', 'g:stash:HeartBerryPlant'].map((k) => q(k));
ok(seedOther.every((r) => !r.text.startsWith('(목표 키를 고쳐 읽음') || !r.text.includes('Seed)')), 'review-2 사소-1: a plant → its seed under farm only (take / store / stash of a plant are not read as the seed)', seedOther.map(first).join('\n'));
const plank = q('g:craft:Plank'), xmas = q('g:craft:ChristmasPresent');
ok(first(plank) === '(목표 키를 고쳐 읽음: g:craft:Plank→g:smelt:Plank)' && first(xmas) === '(목표 키를 고쳐 읽음: g:craft:ChristmasPresent→g:smelt:ChristmasPresent)', "review-3: craft → smelt through every ProcessResources station's recipes (the mod's smelt goal runs at all seven: a table saw's Plank, Santa's helper's present too)", `${first(plank)} | ${first(xmas)}`);
// the sweep (review-2 2.2) on this world: every item × every verb word — a bare reading lands only on an item-less verb
const items = ['Wood', 'CopperOre', 'CopperBar', 'CopperSword', 'BombPepperSeed', 'Furnace', 'InventoryChest', 'HeartBerrySeed', 'Plank'];
const words = ['hoe', 'stash', 'mine', '보관', '밭', '탐험', '기지로', '요리', '가기', 'give', 'take', 'craft', 'smelt', 'place'];
const bareTo = [];
for (const it of items) for (const w of words) { const r = q(`g:${w}:${it}`), m = /^\(목표 키를 고쳐 읽음: g:[^→]+→g:([a-z_]+)\)$/.exec(first(r)); if (m) bareTo.push(m[1]); }
ok(bareTo.length > 0 && bareTo.every((v) => Q.GOAL_ITEMLESS.includes(v)), `sweep ${items.length} items × ${words.length} verb words: every bare-key reading goes to an item-less verb (${[...new Set(bareTo)].join(', ')}; ${bareTo.length} readings)`);
const none = q('g:craft:CopperHelm');
ok(none.text === 'g:craft:CopperHelm: 기록 없음' && none.hits === 0, '(b) a right key never done (craft:CopperHelm): as before, nothing added');
const keys = ['g:explore', 'g:smelt:CopperBar', 'g:farm', 'g:store:CopperSword', 'g:gather:CopperOre', 'g:store'];
ok(keys.every((k) => { const r = q(k); return r.hits > 0 && !r.text.startsWith('(목표 키') && !/같은 물건의 목표 키|목표 동사가 아님|뜻이 가까운/.test(r.text); }), 'a key with records: no note, its result as before (the off compare holds the bytes)');
const near = q('g:gather:IronOre');
ok(near.text === 'g:gather:IronOre: 기록 없음. 있는 목표 키: g:gather:CopperOre', 'the same verb\'s keys (as before) and nothing more when nothing else fits', near.text);
const rq = M.runQueries(ctx, [{ q: 'goal', key: 'g:explore:160,31' }]);
ok(rq.log[0].hits === 7 && !rq.log[0].err && rq.text.includes('(목표 키를 고쳐 읽음: g:explore:160,31→g:explore)'), 'runQueries: the read key answers (hits 7)');
// K1 (dig-explore): g:explore:dig is intentionally separate from g:explore — never rewritten to g:explore when it has no records
const digExp = q('g:explore:dig');
const digExpUpper = q('g:explore:DIG');
ok(digExp.hits === 0 && !digExp.text.startsWith('(목표 키를 고쳐 읽음') && digExp.text.startsWith('g:explore:dig: 기록 없음')
  && digExpUpper.hits === 0 && !digExpUpper.text.startsWith('(목표 키를 고쳐 읽음'),
  'K1: g:explore:dig with no records is never rewritten to g:explore', `${digExp.text} | ${digExpUpper.text}`);

// ---------------------------------------------------------------- 5. sleep / use: the keys the mod records (g:sleep, g:use:<item>)
console.log('5. sleep / use');
const sleepQ = q('g:sleep'), useQ = q('g:use:HealingPotion');
ok(sleepQ.hits === 2 && useQ.hits === 1 && ![sleepQ, useQ].some((r) => /^\(목표 키|같은 물건의 목표 키|목표 동사가 아님|뜻이 가까운/.test(r.text)), 'g:sleep and g:use:HealingPotion read the runs recorded under sleep / use:HealingPotion, no note', `${first(sleepQ)} | ${first(useQ)}`);
ok(first(q('g:sleep:Bed')) === '(목표 키를 고쳐 읽음: g:sleep:Bed→g:sleep)', 'sleep takes no item: a value after it is dropped (g:sleep:Bed → g:sleep)', first(q('g:sleep:Bed')));
const useOther = q('g:use:Wood');
ok(useOther.hits === 0 && !useOther.text.startsWith('(목표 키'), 'use keeps its item: g:use:Wood is not read as another use key', useOther.text);

fs.rmSync(ROOT, { recursive: true, force: true });
console.log(fails ? `\n${fails} of ${checks} CHECKS FAILED` : `\nGOALKEY CHECKS OK (${checks})`);
process.exit(fails ? 1 : 0);
