// node test/departure.test.mjs (KG_DATA or Tools/knowledge/data, no CLI)
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { openView, potionFlag } from '../../knowledge/kg.mjs';
import { assemble } from '../assemble.mjs';
import { createItemNames } from '../item-names.mjs';
import { findGame } from '../memstore.mjs';
import { createSelector, readSideBundle } from '../select.mjs';
import { readVitalsFacts } from '../vitalsfacts.mjs';
import { makeReport, makeSideBundle, stockFacts, vitalsFacts } from './report-fixture.mjs';

const { game } = findGame();
assert.ok(game, 'Set KG_DATA to the built game graph');
const brief = readFileSync(new URL('../brief.md', import.meta.url), 'utf8');
const selector = createSelector({ game, briefRaw: brief });
const itemNames = createItemNames(game);
const viewOf = (...items) => openView(game, { heldId: items.map((item) => game.nodes[game.byName.get(item)].id) });
const opened = viewOf('HeartBerry', 'HealingPotion', 'StoneskinPotion', 'WinterCookies', 'CookedPudding');
const closed = viewOf();
const nowSec = 1797643000;
const berry = { item: 'HeartBerry', total: 4, available: 0, food: true, variation: 0 };
const potion = { item: 'HealingPotion', total: 3, available: 1, food: false, opened_unix: nowSec - 75 };
const supply = { base: 'base', bag: [berry], bag_complete: true, chests: [potion], chests_complete: false };

function run({ slim = false, vf = vitalsFacts({ supply }), standing = 'base', view = opened, ...options } = {}) {
  const report = makeReport({ wake: { trigger: 'periodic', slim } });
  const stock = { ...stockFacts({ items: { StoneskinPotion: 4, WinterCookies: 2 } }), standing };
  const body = { report, report_id: 7, goal_rev: 1, ...makeSideBundle(report, { vitals_facts: vf, stock }) };
  return assemble({ body, brief, ...options }, { report, name: 'Claude', mem: { game }, view, side: readSideBundle(body), nowSec });
}
const facts = (patch) => run({ vf: vitalsFacts({ supply: { ...supply, ...patch } }) }).facts;

assert.equal(potionFlag(game, game.byName.get('StoneskinPotion'), opened), true);
assert.equal(potionFlag(game, game.byName.get('WinterCookies'), opened), false);
assert.equal(potionFlag(game, game.byName.get('HealingPotion'), closed), null);
assert.equal(potionFlag(game, game.byName.get('HealingPotion'), null), null);
const failure = new Error('selector failure');
for (const mode of [{}, { selector }, { selector, slim: true }, { selector: { on: () => true, select() { throw failure; } } }]) {
  const a = run(mode);
  assert.equal(a.error, mode.selector && mode.selector !== selector ? failure : null);
  assert.equal(!!a.sel, mode.selector === selector);
  assert.equal(!!a.sel?.log.slim, !!mode.slim);
  assert.match(a.turn, /가방 — 회복 음식 \[HeartBerry\(확인 4, 가용 0\)\] \/ 치유 물약 \[0개\]/);
  assert.match(a.turn, /현재 기지 base 상자\(부분 확인, 가장 오래된 열람 75초 전\) — 회복 음식 \[미확인\] \/ 치유 물약 \[HealingPotion\(확인 3, 가용 1\)\]/);
  assert.doesNotMatch(a.facts, /StoneskinPotion|WinterCookies|치유 물약 한 개도 take|이번 보급 확인량은|조리식의 재료별 회복 효과/);
}
assert.match(run({ itemNames }).turn, /치유 물약 \[치유 물약\(확인 3, 가용 1\)\]/);
const foodChest = { ...berry, opened_unix: potion.opened_unix };
assert.equal(facts({ chests: [foodChest, potion] }).split('75초 전').length, 2);
assert.match(facts({ chests: [{ ...foodChest, opened_unix: nowSec - 9 }, potion] }), /HeartBerry\(.*9초 전.*HealingPotion\(.*75초 전/);
assert.match(facts({ chests: [{ ...potion, available: 0 }] }), /HealingPotion\(확인 3, 가용 0\)/);
assert.match(facts({ bag: [{ ...berry, available: 3 }, { ...potion, available: 1, variation: 0 }] }),
  /회복 음식 \[HeartBerry\(확인 4, 가용 3\)\] \/ 치유 물약 \[HealingPotion\(확인 3, 가용 1\)\]/);
assert.match(facts({ bag: [-7, 185].map((variation) => ({ ...berry, item: 'CookedPudding', variation, available: null })) }),
  /CookedPudding\(확인 4, 가용 미확인, 변형 -7\), CookedPudding\(확인 4, 가용 미확인, 변형 185\)/);
assert.equal(facts({ bag: [{ ...berry, item: 'CookedPudding', variation: 185 }] }).split('\n').length, 2);
assert.match(facts({ bag: [] }), /가방 — 회복 음식 \[0개\] \/ 치유 물약 \[0개\]/);
assert.match(facts({ bag: undefined, chests: [] }), /가방\(부분 확인\) — 회복 음식 \[미확인\] \/ 치유 물약 \[미확인\]/);
assert.match(facts({ bag: [berry, berry] }), /가방\(부분 확인\) — 회복 음식 \[미확인\]/);
assert.doesNotMatch(run({ view: closed }).facts, /HeartBerry|HealingPotion|0개/);
assert.equal(run({ view: null }).facts, '');
assert.equal(run({ standing: 'tile:-5,11' }).facts, '');
assert.equal(run({ vf: vitalsFacts() }).facts, '');
assert.equal(run({ vf: vitalsFacts({ v: 2, supply }) }).facts, '');
for (const malformed of [null, [], 'bad', { ...supply, base: 'bad' }, { base: 'base', bag: 1 }]) {
  const vf = vitalsFacts({ supply: malformed });
  assert.deepEqual(readVitalsFacts(vf), readVitalsFacts(vitalsFacts()));
  assert.equal(run({ vf }).facts, '');
}
for (const change of [{ total: -1 }, { available: -1 }, { available: 4 }, { available: '1' }, { available: 0.1 },
  { opened_unix: 0 }, { opened_unix: nowSec + 1 }, { food: 0 }, { item: 'Unopened' }]) {
  assert.match(facts({ chests: [{ ...potion, ...change }], chests_complete: true }), /상자\(부분 확인\) — 회복 음식 \[미확인\] \/ 치유 물약 \[미확인\]/);
}
const blocks = { pf: 'p', front: 'f', recentGame: 'r', lastjoin: 'j', failCarried: 'c' };
assert.equal(run({ blocks }).prefetched, 'p\n\nf\n\nr\n\nj\n\nc');
let flag;
run({ blocks: { recentGame: 'r' }, selector: { on: () => true, select(s) { flag = s.prefetched; return selector.select(s); } } });
assert.equal(flag, false);
console.log('OK departure: full, selected, slim, fallback, supply facts only, recentGame order');
