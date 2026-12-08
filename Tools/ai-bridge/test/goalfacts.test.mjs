// goalfacts.test.mjs — body.goal_facts v2 (goalfacts.mjs readGoalFacts, sidefacts.mjs no-fallback rule):
// version check (v2), now.slot required, last required, missing/unusable -> known: false + warning with no text fallback
// (while wants() still parses host chat orders), and maintainGoal/currentShortages with gear_facts v1.
// Needs the game graph (KG_DATA).
// Run: node test/goalfacts.test.mjs
import { readGoalFacts, GOAL_FACTS_V } from '../goalfacts.mjs';
import { GEAR_FACTS_V } from '../gearfacts.mjs';
import { findGame } from '../memory.mjs';
import { wants, nameIndex, retrieve, viewForCall, loadTable, maintainGoal } from '../select-retrieve.mjs';
import { stockFrom } from './stock-fixture.mjs';
import { withAnswerWhy, decisionParts, situationState, situationText, codeQueries, decisionLine, GATE_DECISION_MAX, SIT_POINTER } from '../front.mjs';
import { createSelector } from '../select.mjs';
import { briefRawOf } from './assemble-drive.mjs';
import * as kg from '../../knowledge/kg.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const J = JSON.stringify;

// ---- readGoalFacts: v2, now.slot, last required, missing/unusable
const GF = (o = {}) => ({ v: GOAL_FACTS_V, now: null, last: null, plan: [], orders: [], ...o });
const GEAR = (o = {}) => ({
  v: GEAR_FACTS_V,
  hand: { item: '', slot: -1, wear: 'none', broken: false, worn: false },
  worn: [],
  usable_picks: 2,
  broken_bag_slots: [],
  has_damaged_gear: false,
  alert: { has: false, trigger: '', items: [] },
  repair_station: { known: false, x: 0, y: 0, in_bag: false, in_base: false },
  maintain_options: { shown: false, count: 0 },
  maintenance: { has_pending: false, pending_kind: '', has_salvage: false, has_repair: false },
  shortages: null,
  first_repair: { shown: false, field: '' },
  ...o,
});
{
  const r = readGoalFacts(GF({
    now: { do: 'craft', item: 'X', count: 2, count_is: 'total', mode: '', slot: -1 },
    plan: [
      { do: 'maintain', item: 'CopperMiningPick', count: 1, count_is: '', mode: 'repair', where: '', slot: 5, at: 'held' },
      { do: 'gather', item: 'Wood', count: 3, count_is: '', mode: '', where: '', slot: -1, at: 'next' },
    ],
    orders: [{ id: 4, state: '따름', goal: { do: 'craft', item: 'X', count: 2 } }, { id: 5, state: '받음', goal: null }],
  }));
  ok(r.known && r.warning === '' && r.now.item === 'X' && r.now.slot === -1
    && r.plan.length === 2 && r.plan[0].at === 'held' && r.plan[0].slot === 5 && r.plan[1].at === 'next' && r.plan[1].slot === -1
    && r.orders.get(4).goal.count === 2 && r.orders.get(5).goal === null,
    `v3 read: known, now (with slot), plan (with held & slot), orders by id (${J({ now: r.now, plan: r.plan })})`);
}
for (const [what, gf, warn] of [
  ['missing', undefined, 'body.goal_facts missing'],
  ['null', null, 'body.goal_facts missing'],
  ['v1 rejected', { v: 1, now: null, last: null, plan: [], orders: [] }, 'body.goal_facts v 1 (reads v 3)'],
  ['v2 rejected', GF({ v: 2 }), 'body.goal_facts v 2 (reads v 3)'],
  ['v4 rejected', GF({ v: 4 }), 'body.goal_facts v 4 (reads v 3)'],
  ['no last key', { v: GOAL_FACTS_V, now: null, plan: [], orders: [] }, 'body.goal_facts has no last'],
  ['no plan list', { v: GOAL_FACTS_V, now: null, last: null, orders: [] }, 'body.goal_facts has no plan list'],
  ['no orders list', { v: GOAL_FACTS_V, now: null, last: null, plan: [] }, 'body.goal_facts has no orders list'],
  ['plan step null element', GF({ plan: [null] }), 'body.goal_facts has invalid plan step slot'],
  ['plan step primitive element', GF({ plan: [7] }), 'body.goal_facts has invalid plan step slot'],
  ['plan step array element', GF({ plan: [[]] }), 'body.goal_facts has invalid plan step slot'],
  ['plan step missing slot', GF({ plan: [{ do: 'gather', item: 'Wood', count: 3, count_is: '', mode: '', where: '', at: 'next' }] }), 'body.goal_facts has invalid plan step slot'],
  ['plan step float slot', GF({ plan: [{ do: 'gather', item: 'Wood', count: 3, count_is: '', mode: '', where: '', slot: 1.5, at: 'next' }] }), 'body.goal_facts has invalid plan step slot'],
  ['plan step string slot', GF({ plan: [{ do: 'gather', item: 'Wood', count: 3, count_is: '', mode: '', where: '', slot: '1', at: 'next' }] }), 'body.goal_facts has invalid plan step slot'],
  ['plan step null slot', GF({ plan: [{ do: 'gather', item: 'Wood', count: 3, count_is: '', mode: '', where: '', slot: null, at: 'next' }] }), 'body.goal_facts has invalid plan step slot'],
  ['now missing slot', GF({ now: { do: 'craft', item: 'X', count: 1, count_is: '', mode: '' } }), 'body.goal_facts has no now'],
  ['a now that is not an object', GF({ now: 'craft X' }), 'body.goal_facts has no now'],
  ['no goal facts at all (v 0)', { v: 0 }, 'body.goal_facts v 0 (reads v 3)'],
]) {
  const r = readGoalFacts(gf);
  ok(!r.known && r.now === null && r.last === null && r.plan.length === 0 && r.orders.size === 0 && r.warning === warn + ': goal values not known',
    `${what}: not known and the warning "${r.warning}"`);
}

// ---- wants: value-based seeds from goal_facts v2 (no text fallback)
const { game } = findGame();
if (!game) { console.log('goalfacts: needs the game graph (KG_DATA)'); process.exit(2); }
const ni = nameIndex(game);
for (const n of ['CopperMiningPick', 'CopperBar', 'Wood', 'CopperOre']) if (!ni.en.get(n)) { console.log(`goalfacts: the game graph has no ${n}`); process.exit(2); }
const now = (d, item, count, mode = '', count_is = d === 'craft' || d === 'gather' ? 'total' : '', slot = -1) => ({ do: d, item, count, count_is, mode, slot });
const step = (at, d, item, count, o = {}) => ({ do: d, item, count, count_is: '', mode: '', where: '', slot: -1, at, ...o });
const base = { trigger: 'periodic', me: { bag: { Wood: 4, CopperOre: 5 } }, goal_now: { text: '없음', by: 'none' }, step: null, plan: null, host_order: null, host_orders_open: [], experience: { running: null } };
const R = (o) => ({ ...structuredClone(base), ...o });
const planSteps = (at) => [
  step(at, 'craft', 'CopperMiningPick', 1, { count_is: 'more' }),
  step(at, 'gather', 'Wood', 10),
  step(at, 'smelt', 'CopperBar', 3, { mode: 'put', where: 'station:Furnace@1,2' }),
  step(at, 'take', 'CopperBar', 2, { where: 'base' }),
  step(at, 'gather', 'CopperOre', 2),
  step(at, 'gather', 'CopperOre', 9, { mode: 'take', where: 'base' }),
  step(at, 'store', 'Wood', 0, { where: 'base' }),
  step(at, 'home', '', 0),
];
const CASES = [
  ['running craft goal with step.left', R({ step: { count_is: 'total', count: 2, have: 1, left: 1 } }), GF({ now: now('craft', 'CopperMiningPick', 2) }), '지금 목표:CopperMiningPick×1'],
  ['running gather goal without step', R({}), GF({ now: now('gather', 'Wood', 5) }), '지금 목표:Wood×5'],
  ['smelt put goal', R({}), GF({ now: now('smelt', 'CopperBar', 5, 'put') }), '지금 목표:CopperBar×5'],
  ['smelt take goal (nothing wanted)', R({}), GF({ now: now('smelt', 'CopperBar', 5, 'take') }), ''],
  ['give goal (nothing wanted)', R({}), GF({ now: now('give', 'CopperMiningPick', 1) }), ''],
  ['running plan next steps (count_is more, total-bag, take skipped)', R({ step: { left: 6 } }), GF({ now: now('gather', 'Wood', 10), plan: planSteps('next') }), '지금 목표:Wood×6, 계획 단계:CopperMiningPick×1, 계획 단계:CopperBar×3'],
  ['stopped plan left steps', R({}), GF({ plan: planSteps('left') }), '멈춘 계획의 남은 단계:CopperMiningPick×1, 멈춘 계획의 남은 단계:Wood×6, 멈춘 계획의 남은 단계:CopperBar×3'],
  ['host orders: /ai goal craft, /ai goal store, chat line, closed',
    R({ host_order: { id: 5, text: '/ai goal 구리 곡괭이(CopperMiningPick) 2개 만들기', ago_s: 3, state: '따름' },
      host_orders_open: [{ id: 3, text: '/ai goal 기지 상자에 Wood 보관', ago_s: 30, state: '받음' }, { id: 2, text: '@Claude 구리 광석 7개 캐 줘', ago_s: 60, state: '받음' }, { id: 1, text: '@Claude 구리 주괴 만들어', ago_s: 90, state: '끝남' }] }),
    GF({ orders: [{ id: 1, state: '끝남', goal: null }, { id: 2, state: '받음', goal: null }, { id: 3, state: '받음', goal: { do: 'store', item: 'Wood', count: 0 } }, { id: 5, state: '따름', goal: { do: 'craft', item: 'CopperMiningPick', count: 2 } }] }),
    '지시 5:CopperMiningPick×2, 지시 2:CopperOre×7'],
  ['running /ai goal gather + chat order',
    R({ host_order: { id: 6, text: '/ai goal 구리 광석(CopperOre) 4개 모으기', ago_s: 3, state: '따름' }, host_orders_open: [{ id: 4, text: '@Claude 나무 3개 더 모아 줘', ago_s: 20, state: '미룸' }] }),
    GF({ now: now('gather', 'CopperOre', 4), orders: [{ id: 4, state: '미룸', goal: null }, { id: 6, state: '따름', goal: { do: 'gather', item: 'CopperOre', count: 4 } }] }),
    '지금 목표:CopperOre×4, 지시 4:Wood×3'],
];
const fmt = (W) => W.list.map((x) => `${x.from}:${game.nodes[x.k]?.name}×${x.n}`).join(', ');
for (const [what, r, gf, want] of CASES) {
  const got = fmt(wants(r, game, null, gf));
  ok(got === want, `${what}: ${got || 'nothing'}`, `want ${want}\n         got  ${got}`);
}
// view filtering: Wood closed
{
  const noWood = { open: new Set([...ni.en.values()].filter((k) => k !== ni.en.get('Wood'))) };
  const w = wants(R({}), game, noWood, GF({ now: now('gather', 'Wood', 5) }));
  ok(w.list.length === 0 && w.closed === 1, 'view without Wood hides Wood seed and counts closed');
}
// no fallback when goal_facts missing/wrong version, while host chat orderWords still work
{
  const r = R({
    experience: { running: 'gather:Wood×10(LLM) 1초째' },
    goal_now: { text: '나무(Wood) 10개 모으기', by: 'me', count: 10 },
    plan: { step: 1, of: 2, now: 'gather Wood 10', next: ['craft CopperMiningPick 1'] },
    host_order: { id: 7, text: '@Claude 구리 주괴 2개 만들어 줘', ago_s: 3, state: '받음' },
  });
  const wMissing = wants(r, game, null, undefined);
  const wOldV = wants(r, game, null, { v: 1, now: null, last: null, plan: [], orders: [] });
  ok(fmt(wMissing) === '지시 7:CopperBar×2' && fmt(wOldV) === '지시 7:CopperBar×2' && wMissing.orders.length === 1,
    `missing or v1 goal_facts skips goal/plan text fallback while preserving host chat orderWords (${fmt(wMissing)})`);
}
// with goal_facts the values are read, ignoring contradictory text
{
  const r = R({ experience: { running: 'gather:Wood×10(LLM) 1초째' }, goal_now: { text: '나무(Wood) 10개 모으기', by: 'me', count: 10 }, plan: { step: 1, of: 2, now: 'gather Wood 10', next: ['gather Wood 3'] },
    host_order: { id: 7, text: '/ai goal 나무(Wood) 2개 모으기', ago_s: 3, state: '따름' } });
  const gf = GF({ now: now('craft', 'CopperMiningPick', 1), plan: [step('next', 'smelt', 'CopperBar', 4, { mode: 'put' })], orders: [{ id: 7, state: '따름', goal: { do: 'gather', item: 'CopperOre', count: 3 } }] });
  const got = fmt(wants(r, game, null, gf));
  ok(got === '지금 목표:CopperMiningPick×1, 계획 단계:CopperBar×4, 지시 7:CopperOre×3', `the values, not the words (${got})`);
}
// select(): logs goal_facts_warning only when goal_facts is missing/invalid
{
  const briefRaw = briefRawOf(), id = (n) => +game.byName.get(n).slice(2);
  const view = kg.openView(game, { seenId: ['CopperWorkbench', 'Furnace', 'CopperOre', 'Wood', 'InventoryChest'].map(id), heldId: ['WoodMiningPick'].map(id), tiles: [], dropSrc: [], dropItem: [] });
  const s1 = createSelector({ game, briefRaw, cfg: {}, logsDir: null }), s2 = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const a = s1.select({ report: CASES[0][1], view, name: 'Claude' });
  const b = s2.select({ report: CASES[0][1], view, name: 'Claude', goalFacts: CASES[0][2], gearFacts: GEAR() });
  ok(a.log.goal_facts_warning?.startsWith('body.goal_facts missing') && b.log.goal_facts_warning === undefined && b.facts.includes('CopperMiningPick') && !a.facts.includes('CopperMiningPick'),
    'select(): uses goal_facts v2 for fact lines with no fallback when absent; warns only when missing');
}

// ---- goal_facts.last + gear_facts.shortages: held plan's maintain step
{
  const r0 = readGoalFacts(GF({ last: { do: 'maintain', item: 'CopperMiningPick', mode: 'repair', slot: 14 } }));
  const r2 = readGoalFacts(GF({ last: null }));
  ok(r0.known && r0.last.slot === 14 && r0.last.mode === 'repair' && r2.known && r2.last === null,
    'last read: valid object or null in v2');
}
{
  const table = loadTable(), id = (n) => +game.byName.get(n).slice(2);
  const known = { seenId: ['WoodenWorkBench', 'Furnace', 'CopperOre', 'Wood', 'CopperBar'].map(id), heldId: ['WoodMiningPick'].map(id), tiles: [], dropSrc: [], dropItem: [] };
  const LACKING = '장비 정비: 자기 pending 없음. station:SalvageAndRepairStation@-40,15 장비 CopperMiningPick(변형 0, 닳음(내구도 60/400, 15%) — 곧 부서짐, 개수 1): 실제 비용 ScrapPart 1(main 0); ScrapPart 1개 부족(main 0/1). 상자 꺼내기/준비 또는 request_plan 필요';
  const slots = [{ slot: 0, item: 'CopperMiningPick', variation: 0, state: '새것(내구도 400/400)', count: 1 }, { slot: 5, item: 'WoodMiningPick', variation: 0, state: '부서짐(내구도 0/최대 200)', count: 1 },
    { slot: 7, item: 'WoodMiningPick', variation: 0, state: '쓸 만함(내구도 65/200, 32%)', count: 1 }, { slot: 14, item: 'CopperMiningPick', variation: 0, state: '닳음(내구도 60/400, 15%)', count: 1 }];
  const STEP = 'maintain CopperMiningPick station:SalvageAndRepairStation@-40,15 slot=14 mode=repair';
  const held = (o = {}) => R({ trigger: 'goal_stalled', maintenance_observation: LACKING, goal_now: { text: '없음', by: 'none' }, goal: { source: 'llm:gemini#3', text: STEP, ago_s: 4, orders: [] },
    plan: { stopped: { at: STEP, why: '붙잡힘 — 막힘, 까닭은 why_ended', left: ['home'] } }, why_ended: '막힘 · 방금 — ScrapPart 1개 부족(main 0/1)',
    me: { hp: '107/107', hunger: 60, hand: 'CopperMiningPick', tile: '-40,14', bag: { CopperMiningPick: 2, WoodMiningPick: 2, Wood: 4 }, gear: '' }, inventory_actions: { bag_slots: slots },
    places: ['base 기지 (-32,32), 20칸', 'station:SalvageAndRepairStation@-40,15 본 제작대, 1칸'], chests: ['InventoryChest (-32,30) 18칸, Gemini가 놓음: 2분 전에 열었을 때 빈 칸 2/18, 든 것 ScrapPart 11, Wood 31'], ...o });
  const last = (o) => GF({ last: { do: 'maintain', item: 'CopperMiningPick', mode: 'repair', slot: 14, ...o }, plan: [step('left', 'home', '', 0)] });
  const gearShort = (item = 'CopperMiningPick', slot = 14, mode = 'repair') => GEAR({
    broken_bag_slots: [5],
    shortages: { mode, item, slot, list: [{ item: 'ScrapPart', need: 1, have: 0, lack: 1 }] },
  });
  const run = (r, gf, gearf = gearShort()) => retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r), table, stock: stockFrom(r), goalFacts: gf, gearFacts: gearf });
  const cand = (R1) => R1.hostKnow.find((l) => l.startsWith('가방의 장비')) || '';
  const A = run(held(), last());
  ok(A.lack.join() === 'ScrapPart' && /^모드가 모자란다고 본 재료 폐품 조각\(ScrapPart\) \[o:\d+\]: 1개 부족/.test(A.hostKnow[0] || '') && /slot 5 WoodMiningPick/.test(cand(A)) && !/slot 14 /.test(cand(A)) && A.goals.has('maintain'),
    'held plan maintain step with goal_facts.last + gear_facts.shortages: lacking line, candidates without slot 14, maintain section', A.hostKnow.join('\n').slice(0, 300));
  const W = run(held(), undefined);
  ok(W.lack.length === 0 && !W.hostKnow.some((l) => /^(모드가 모자란다고 본 재료|가방의 장비)/.test(l)), 'without goal_facts: no text fallback, no line');
  const noGear = run(held(), last(), null);
  ok(noGear.lack.length === 0 && !noGear.hostKnow.some((l) => /^(모드가 모자란다고 본 재료|가방의 장비)/.test(l)), 'without gear_facts: no text fallback, no line');
  for (const [what, gf] of [['the last end is another kind (gather)', last({ do: 'gather', item: 'Wood', mode: '', slot: -1 })], ['a salvage maintain', last({ mode: 'salvage' })],
    ['no last end (null)', GF({ last: null })], ['a repair of another piece', last({ item: 'WoodSword', slot: 6 })]]) {
    const N = run(held(), gf);
    ok(N.lack.length === 0 && !N.hostKnow.some((l) => /^(모드가 모자란다고 본 재료|가방의 장비)/.test(l)), `goal_facts.last ${what}: no line`);
  }
  const up = run(held(), last({ item: 'WoodMiningPick', mode: 'upgrade', slot: 7 }), gearShort('WoodMiningPick', 7, 'upgrade'));
  ok(up.lack.join() === 'ScrapPart' && /slot 5 /.test(cand(up)) && !/slot 7 /.test(cand(up)), 'goal_facts.last upgrade of slot 7: lacking line, slot 7 excluded');
  const runs = run(held(), GF({ now: now('gather', 'Wood', 5), last: { do: 'maintain', item: 'CopperMiningPick', mode: 'repair', slot: 14 } }));
  ok(runs.lack.join() === 'ScrapPart' && !/slot 14 /.test(cand(runs)), 'non-maintain goal running now still finds maintain in goal_facts.last');
  const displaced = run(held(), GF({
    now: now('gather', 'Wood', 5),
    last: { do: 'store', item: 'Wood', mode: '', slot: -1 },
    plan: [step('held', 'maintain', 'CopperMiningPick', 1, { mode: 'repair', slot: 14 }), step('left', 'home', '', 0)],
  }));
  ok(displaced.lack.join() === 'ScrapPart' && /^모드가 모자란다고 본 재료 폐품 조각\(ScrapPart\)/.test(displaced.hostKnow[0] || '') && !/slot 14 /.test(cand(displaced)),
    'held maintain step displaced behind non-maintain now and last still yields shortage and salvage candidates');
  const mgNowOverLastHeld = maintainGoal(held(), GF({
    now: now('maintain', 'CopperMiningPick', 1, 'repair', '', 2),
    last: { do: 'maintain', item: 'WoodMiningPick', mode: 'upgrade', slot: 7 },
    plan: [step('held', 'maintain', 'CopperMiningPick', 1, { mode: 'repair', slot: 14 })],
  }));
  const mgLastOverHeld = maintainGoal(held(), GF({
    now: now('gather', 'Wood', 5),
    last: { do: 'maintain', item: 'WoodMiningPick', mode: 'upgrade', slot: 7 },
    plan: [step('held', 'maintain', 'CopperMiningPick', 1, { mode: 'repair', slot: 14 })],
  }));
  const mgHeldOnly = maintainGoal(held(), GF({
    now: now('gather', 'Wood', 5),
    last: { do: 'store', item: 'Wood', mode: '', slot: -1 },
    plan: [step('held', 'maintain', 'CopperMiningPick', 1, { mode: 'repair', slot: 14 })],
  }));
  ok(mgNowOverLastHeld?.slot === '2' && mgNowOverLastHeld?.mode === 'repair'
    && mgLastOverHeld?.slot === '7' && mgLastOverHeld?.mode === 'upgrade'
    && mgHeldOnly?.slot === '14' && mgHeldOnly?.mode === 'repair',
    'maintainGoal priority order is strictly now -> last -> held across distinct slots');
  const briefRaw = briefRawOf(), view = kg.openView(game, known);
  const fa = createSelector({ game, briefRaw, cfg: {}, logsDir: null }).select({ report: held(), view, name: 'Gemini', goalFacts: last(), gearFacts: gearShort() }).facts || '';
  const fb = createSelector({ game, briefRaw, cfg: {}, logsDir: null }).select({ report: held(), view, name: 'Gemini' }).facts || '';
  ok(/모드가 모자란다고 본 재료 폐품 조각/.test(fa) && /가방의 장비/.test(fa) && !/slot 14 /.test(fa.split('\n').find((l) => l.includes('가방의 장비')) || '') && !/모드가 모자란다고 본 재료/.test(fb),
    'select(): fact lines carry lacking + candidates with goal_facts v3 + gear_facts v2; not without', fa.slice(0, 300));
}

// ---- front.mjs pointer resolution
{
  const W = '체력이 낮고 구리가 모자라 기지에서 회복하고 구리 광석 위치를 다시 확인한 뒤 다시 가려 함', P = '까닭은 last_decision(보고 #12 답)';
  const r = { trigger: 'periodic', goal_now: { text: '없음' }, goal: { source: 'llm:gpt#4', text: 'gather Wood 10', ago_s: 3 }, why_ended: `내려놓음(hold) · 방금 — ${P}`,
    plan: { stopped: { at: 'gather Wood 10', why: `hold, ${P}`, left: ['home'] } }, events: [`호스트 지시 #5을 미룸(hold, ${P})`], last_decision: { ago_s: 2, what: `hold, 호스트 지시 defer — ${W}` } };
  const x = withAnswerWhy(r), st = situationState(r), tx = situationText(r, 'ChatGPT');
  const times = (s, w) => s.split(w).length - 1;
  ok(x.why_ended === `내려놓음(hold) · 방금 — ${W}` && x.plan.stopped.why === `hold, ${W}` && x.events[0] === `호스트 지시 #5을 미룸(hold, ${W})` && r.why_ended.includes(P)
     && !st.includes('last_decision') && !tx.includes('last_decision') && tx.includes(W),
    'front: the pointer read as last_decision\'s why (why_ended, plan.stopped.why, events; the report not changed); the situation texts carry no pointer', st);
  ok(st.includes(`끝난 까닭: 내려놓음(hold) · 방금 — ${SIT_POINTER}`) && st.includes(`계획: gather Wood 10 — hold, ${SIT_POINTER}`) && st.includes(`- 호스트 지시 #5을 미룸(hold, ${SIT_POINTER})`)
     && st.includes(`지난 판단: hold, 호스트 지시 defer — ${W}`) && times(st, W) === 1,
    `front [지금 상황]: the why once, in 지난 판단; why_ended, the plan's stop and the order event point to it (${times(st, W)})`, st);
  const MW = '출구가 막혀 구리 광석(CopperOre) 쪽으로 갈 수 없음 — 기지로 돌아가 길을 다시 찾음';
  const stalled = { trigger: 'goal_stalled', plan: { stopped: { at: 'gather Wood 10', why: `hold, ${P}`, left: [] } }, why_ended: `내려놓음(hold) · 방금 — ${P}`, events: [], last_decision: { what: `hold, 호스트 지시 defer — ${MW}` } };
  const cq = JSON.stringify(codeQueries(stalled, { game }));
  ok(cq.includes('{"q":"about","target":"CopperOre"}') && cq.includes('"q":"near"') && cq === JSON.stringify(codeQueries(withAnswerWhy(stalled), { game })),
    'codeQueries: the pointer read as last_decision\'s why (its names and its move words)', cq);
  const longSet = `set ${Array.from({ length: 12 }, (_, i) => `gather Wood ${i + 1}`).join(' → ')}`, dl = decisionLine({ last_decision: { what: `${longSet} — ${MW}` } });
  ok(dl.startsWith('출구가 막혀 구리 광석(CopperOre) 쪽으로') && dl.includes(` ← set gather Wood 1`) && dl.length <= GATE_DECISION_MAX,
    'decisionLine: the why (with its own " — ") first, the decision after', dl);
  const long = { ...r, last_decision: { what: `set ${Array.from({ length: 40 }, (_, i) => `gather Wood ${i + 1}`).join(' → ')} — ${W}` } };
  const d = decisionParts(long.last_decision), ls = situationState(long);
  ok(d.why === W && ls.includes(` — ${W}\n`) && decisionParts({ what: 'keep' }).why === '' && withAnswerWhy({ why_ended: `x — ${P}` }).why_ended === `x — ${P}`,
    'front: a long step list is cut, the why never; no last_decision why: the pointer as it is');
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
