// goalfacts.test.mjs — body.goal_facts v6 + body.events_facts v2 verification:
// version & field validation (v6; v0..v5/v7 and missing/corrupt fields rejected, last.{where,outcome,in_timeline}, shown_fail_refs),
// no text fallback, maintainGoal/currentShortages, decisionLine parity on 4-zone reports,
// order/chat source & mention cross-matrix,
// and front.run() local fake-transporter full-payload capture (0 external calls).
// Needs the game graph (KG_DATA).
// Run: node test/goalfacts.test.mjs
import { readGoalFacts, GOAL_FACTS_V } from '../goalfacts.mjs';
import { findGame } from '../memory.mjs';
import { MemIndex } from '../memstore.mjs';
import { wants, nameIndex, retrieve, viewForCall, loadTable, maintainGoal, orderInGraph, hostKnowledge, stateOf } from '../select-retrieve.mjs';
import { stockFrom, goalFrom, goalFacts as GF, eventsFacts as EF, orderFact as ORD, gearFacts as GEAR, makeReport } from './report-fixture.mjs';
import {
  decisionLine, hostUtterance, createFront, gateQuestions, nameList, FRONT_SYSTEM, GATE_DECISION_MAX,
} from '../front.mjs';
import { createSelector } from '../select.mjs';
import { briefRawOf } from './assemble-drive.mjs';
import * as kg from '../../knowledge/kg.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const J = JSON.stringify;

const lastV6 = (o = {}) => ({
  do: '', item: '', mode: '', where: '', slot: -1,
  outcome: 'blocked', in_timeline: true, answer_report: 0,
  move_blocked: false, items: [],
  ...o,
});
const stopV6 = (o = {}) => ({
  at_do: 'gather', at_item: 'Wood', answer_report: 0, move_blocked: false, items: [],
  ...o,
});

// ---- 1. readGoalFacts: v6 schema & strict corruption rejections
{
  const srcLastItems = ['CopperOre', 'Furnace'];
  const srcStopItems = ['Wood'];
  const r = readGoalFacts(GF({
    now: { do: 'craft', item: 'X', count: 2, mode: '', slot: -1 },
    last: lastV6({ do: 'smelt', item: 'CopperBar', mode: 'put', where: 'station:Furnace@3,0', slot: -1, outcome: 'blocked', in_timeline: true, answer_report: 12, move_blocked: true, items: srcLastItems }),
    stopped: stopV6({ at_do: 'gather', at_item: 'Wood', answer_report: 12, move_blocked: false, items: srcStopItems }),
    shown_fail_refs: [{ id: 10 }, { id: 10 }, { id: 25 }],
    plan_now: { do: 'gather', item: 'Wood' },
    recent_first: { do: 'gather', item: 'Wood' },
    last_decision: { report: 12, head: 'hold, 호스트 지시 defer', why: '원문 why' },
    plan: [
      { do: 'maintain', item: 'CopperMiningPick', count: 1, count_is: '', mode: 'repair', slot: 5, at: 'held' },
      { do: 'gather', item: 'Wood', count: 3, count_is: '', mode: '', slot: -1, at: 'next' },
      { do: 'home', item: '', count: 0, count_is: '', mode: '', slot: -1, at: 'left' },
    ],
    latest_order_id: 5,
    orders: [
      ORD(4, '따름', '/ai goal craft X 2', { is_cmd: true, ago_s: 20, unix: 1733500020, goal: { do: 'craft', item: 'X', count: 2 } }),
      ORD(5, '받음', '@Claude 나무 캐 줘', { is_cmd: false, ago_s: 3, unix: 1733500037, goal: null, line: 'chat#42' }),
    ],
  }));
  srcLastItems.push('Mutated');
  srcStopItems.push('Mutated');
  ok(GOAL_FACTS_V === 6 && r.known && r.warning === '' && r.now.item === 'X' && r.now.slot === -1
    && !('slots' in r.now) && !('all' in r.now) && !('repair_slots' in r.now)
    && !('slots' in r.last) && !('all' in r.last) && !('slots' in r.plan[0]) && !('all' in r.plan[0])
    && r.last.where === 'station:Furnace@3,0' && r.last.outcome === 'blocked' && r.last.in_timeline === true
    && r.last.answer_report === 12 && r.last.move_blocked === true && J(r.last.items) === '["CopperOre","Furnace"]'
    && !('ptr_pre' in r.last) && !('ptr_post' in r.last)
    && r.stopped.at_do === 'gather' && r.stopped.at_item === 'Wood'
    && r.stopped.move_blocked === false && J(r.stopped.items) === '["Wood"]'
    && !('ptr_pre' in r.stopped) && !('ptr_post' in r.stopped)
    && J(r.shown_fail_refs) === '[{"id":10},{"id":25}]'
    && r.plan_now.do === 'gather' && r.plan_now.item === 'Wood'
    && r.recent_first.do === 'gather' && r.recent_first.item === 'Wood'
    && r.last_decision.report === 12 && r.last_decision.head === 'hold, 호스트 지시 defer' && r.last_decision.why === '원문 why'
    && r.plan.length === 3 && r.plan[0].at === 'held' && r.plan[0].slot === 5 && r.plan[1].at === 'next' && r.plan[2].at === 'left'
    && r.latest_order_id === 5 && r.orders.get(4).is_cmd === true && r.orders.get(4).goal.count === 2 && r.orders.get(4).line === '' && r.orders.get(5).unix === 1733500037 && r.orders.get(5).line === 'chat#42',
    `v6 read: known, all v6 fields parsed with defensive items copy (${J({ now: r.now, last: r.last, stopped: r.stopped, shown: r.shown_fail_refs })})`);

  const srcSlots = [4, 51];
  const srcRepairSlots = [51];
  const rBatch = readGoalFacts(GF({
    now: { do: 'maintain', item: '', count: 1, mode: 'repair', slot: -1, slots: srcSlots, all: false, repair_slots: srcRepairSlots },
    last: lastV6({ do: 'maintain', item: '', mode: 'repair', slot: -1, slots: [4, 51], all: true }),
    plan: [{ do: 'maintain', item: '', count: 1, count_is: '', mode: 'repair', slot: -1, slots: [9, 10], all: false, at: 'next' }],
  }));
  srcSlots.push(99);
  srcRepairSlots.push(88);
  ok(rBatch.known && J(rBatch.now.slots) === '[4,51]' && rBatch.now.all === false && J(rBatch.now.repair_slots) === '[51]'
    && J(rBatch.last.slots) === '[4,51]' && rBatch.last.all === true
    && J(rBatch.plan[0].slots) === '[9,10]' && rBatch.plan[0].all === false
    && !('from' in rBatch.now) && !('from' in rBatch.last) && !('from' in rBatch.plan[0]),
    'v6 read: optional slots / all / repair_slots parsed and defensively copied');
  const rSalvageFrom = readGoalFacts(GF({
    now: { do: 'maintain', item: '', count: -1, mode: 'salvage', slot: -1, from: 'unused' },
    last: lastV6({ do: 'maintain', item: 'CopperSword', mode: 'salvage', slot: -1, from: 'unused' }),
    plan: [{ do: 'maintain', item: '', count: 5, count_is: '', mode: 'salvage', slot: -1, from: 'unused', at: 'next' }],
  }));
  ok(rSalvageFrom.known && rSalvageFrom.now.from === 'unused' && rSalvageFrom.last.from === 'unused' && rSalvageFrom.plan[0].from === 'unused',
    'v6 read: optional from:"unused" parsed on now / last / plan');

  const rCookSec = readGoalFacts(GF({
    now: { do: 'cook', item: 'BombPepper', second: 'GlowingTulipFlower', count: 2, mode: 'put', slot: -1 },
    plan_now: { do: 'cook', item: 'BombPepper', second: 'GlowingTulipFlower' },
    plan: [
      { do: 'cook', item: 'Carrock', second: 'HeartBerry', count: 1, count_is: '', mode: 'put', slot: -1, at: 'next' },
      { do: 'cook', item: 'Mushroom', count: 1, count_is: '', mode: 'put', slot: -1, at: 'left' },
    ],
  }));
  ok(rCookSec.known && rCookSec.now.second === 'GlowingTulipFlower'
    && rCookSec.plan_now.second === 'GlowingTulipFlower'
    && rCookSec.plan[0].second === 'HeartBerry'
    && rCookSec.plan[1].second === ''
    && r.now.second === '' && (r.plan_now === null || r.plan_now.second === '') && r.plan[0].second === '',
    'v6 read: optional second preserved on now/plan_now/plan[] and defaults to empty string when omitted');
  const srcClearedKeys = ['hp_pct', 'hits'];
  const rRetreatDeep = readGoalFacts(GF({
    retreat_deep: { applied: 1766931600000, zero_cleared_at: 1766931750000, cleared_keys: srcClearedKeys },
  }));
  srcClearedKeys.push('mutated');
  ok(rRetreatDeep.known && rRetreatDeep.retreat_deep.applied === 1766931600000
    && rRetreatDeep.retreat_deep.zero_cleared_at === 1766931750000
    && J(rRetreatDeep.retreat_deep.cleared_keys) === '["hp_pct","hits"]'
    && r.retreat_deep === null,
    'v6 read: optional retreat_deep parsed and defensively copied, defaults to null when omitted');
  for (const [whatBad, gfBad, warnBad] of [
    ['retreat_deep non-object', GF({ retreat_deep: 'bad' }), 'body.goal_facts has invalid retreat_deep'],
    ['retreat_deep negative applied', GF({ retreat_deep: { applied: -1, zero_cleared_at: 0 } }), 'body.goal_facts has invalid retreat_deep'],
    ['retreat_deep bad cleared_keys', GF({ retreat_deep: { applied: 1, zero_cleared_at: 2, cleared_keys: [''] } }), 'body.goal_facts has invalid retreat_deep'],
    ['now negative slots', GF({ now: { do: 'maintain', item: '', count: 1, mode: 'repair', slot: -1, slots: [-1] } }), 'body.goal_facts has no now'],
    ['now non-bool all', GF({ now: { do: 'maintain', item: '', count: 1, mode: 'repair', slot: -1, all: 'true' } }), 'body.goal_facts has no now'],
    ['now float repair_slots', GF({ now: { do: 'maintain', item: '', count: 1, mode: 'repair', slot: -1, repair_slots: [1.5] } }), 'body.goal_facts has no now'],
    ['now empty from', GF({ now: { do: 'maintain', item: '', count: -1, mode: 'salvage', slot: -1, from: '' } }), 'body.goal_facts has no now'],
    ['now non-string from', GF({ now: { do: 'maintain', item: '', count: -1, mode: 'salvage', slot: -1, from: 123 } }), 'body.goal_facts has no now'],
    ['now null from', GF({ now: { do: 'maintain', item: '', count: -1, mode: 'salvage', slot: -1, from: null } }), 'body.goal_facts has no now'],
    ['now non-string second', GF({ now: { do: 'cook', item: 'BombPepper', second: 123, count: 1, mode: 'put', slot: -1 } }), 'body.goal_facts has no now'],
    ['plan_now non-string second', GF({ plan_now: { do: 'cook', item: 'BombPepper', second: 456 } }), 'body.goal_facts has invalid plan_now'],
    ['last bad slots', GF({ last: lastV6({ do: 'maintain', item: '', mode: 'repair', slot: -1, slots: '4' }) }), 'body.goal_facts has no last'],
    ['last empty from', GF({ last: lastV6({ do: 'maintain', item: '', mode: 'salvage', slot: -1, from: '' }) }), 'body.goal_facts has no last'],
    ['plan bad all', GF({ plan: [{ do: 'maintain', item: '', count: 1, count_is: '', mode: 'repair', slot: -1, all: 1, at: 'next' }] }), 'body.goal_facts has invalid plan step'],
    ['plan non-string from', GF({ plan: [{ do: 'maintain', item: '', count: 3, count_is: '', mode: 'salvage', slot: -1, from: true, at: 'next' }] }), 'body.goal_facts has invalid plan step'],
    ['plan non-string second', GF({ plan: [{ do: 'cook', item: 'BombPepper', second: null, count: 1, count_is: '', mode: 'put', slot: -1, at: 'next' }] }), 'body.goal_facts has invalid plan step'],
  ]) {
    const rb = readGoalFacts(gfBad);
    ok(!rb.known && rb.warning === warnBad + ': goal values not known', `v6 optional field rejection (${whatBad}): ${rb.warning}`);
  }
}

const omit = (obj, key) => { const c = { ...obj }; delete c[key]; return c; };
for (const [what, gf, warn] of [
  ['missing', undefined, 'body.goal_facts missing'],
  ['null', null, 'body.goal_facts missing'],
  ['v1 rejected', { v: 1, now: null, last: null, plan: [], orders: [] }, 'body.goal_facts v 1 (reads v 6)'],
  ['v2 rejected', GF({ v: 2 }), 'body.goal_facts v 2 (reads v 6)'],
  ['v3 rejected', GF({ v: 3 }), 'body.goal_facts v 3 (reads v 6)'],
  ['v4 rejected', GF({ v: 4 }), 'body.goal_facts v 4 (reads v 6)'],
  ['v5 rejected', GF({ v: 5 }), 'body.goal_facts v 5 (reads v 6)'],
  ['v7 rejected', GF({ v: 7 }), 'body.goal_facts v 7 (reads v 6)'],
  ['missing now key', omit(GF(), 'now'), 'body.goal_facts has no now'],
  ['now empty object', GF({ now: {} }), 'body.goal_facts has no now'],
  ['now missing slot', GF({ now: { do: 'craft', item: 'X', count: 1, mode: '' } }), 'body.goal_facts has no now'],
  ['now non-object', GF({ now: 'craft X' }), 'body.goal_facts has no now'],
  ['missing last key', omit(GF(), 'last'), 'body.goal_facts has no last'],
  ['last empty object', GF({ last: {} }), 'body.goal_facts has no last'],
  ['last missing where', GF({ last: omit(lastV6(), 'where') }), 'body.goal_facts has no last'],
  ['last missing outcome', GF({ last: omit(lastV6(), 'outcome') }), 'body.goal_facts has no last'],
  ['last missing in_timeline', GF({ last: omit(lastV6(), 'in_timeline') }), 'body.goal_facts has no last'],
  ['last non-bool in_timeline', GF({ last: lastV6({ in_timeline: 1 }) }), 'body.goal_facts has no last'],
  ['last missing move_blocked', GF({ last: omit(lastV6(), 'move_blocked') }), 'body.goal_facts has no last'],
  ['last non-bool move_blocked', GF({ last: lastV6({ move_blocked: 1 }) }), 'body.goal_facts has no last'],
  ['last missing items', GF({ last: omit(lastV6(), 'items') }), 'body.goal_facts has no last'],
  ['last empty-string item', GF({ last: lastV6({ items: [''] }) }), 'body.goal_facts has no last'],
  ['last non-string item', GF({ last: lastV6({ items: [123] }) }), 'body.goal_facts has no last'],
  ['missing stopped key', omit(GF(), 'stopped'), 'body.goal_facts has invalid stopped'],
  ['stopped empty object', GF({ stopped: {} }), 'body.goal_facts has invalid stopped'],
  ['stopped missing move_blocked', GF({ stopped: omit(stopV6(), 'move_blocked') }), 'body.goal_facts has invalid stopped'],
  ['stopped non-bool move_blocked', GF({ stopped: stopV6({ move_blocked: 'true' }) }), 'body.goal_facts has invalid stopped'],
  ['stopped invalid items', GF({ stopped: stopV6({ items: ['Wood', ''] }) }), 'body.goal_facts has invalid stopped'],
  ['invalid stopped', GF({ stopped: 'bad' }), 'body.goal_facts has invalid stopped'],
  ['missing shown_fail_refs', omit(GF(), 'shown_fail_refs'), 'body.goal_facts has invalid shown_fail_refs'],
  ['shown_fail_refs bad entry', GF({ shown_fail_refs: [{ id: 0 }] }), 'body.goal_facts has invalid shown_fail_refs'],
  ['shown_fail_refs non-array', GF({ shown_fail_refs: 'bad' }), 'body.goal_facts has invalid shown_fail_refs'],
  ['missing plan_now key', omit(GF(), 'plan_now'), 'body.goal_facts has invalid plan_now'],
  ['plan_now empty object', GF({ plan_now: {} }), 'body.goal_facts has invalid plan_now'],
  ['missing recent_first key', omit(GF(), 'recent_first'), 'body.goal_facts has invalid recent_first'],
  ['recent_first empty object', GF({ recent_first: {} }), 'body.goal_facts has invalid recent_first'],
  ['invalid recent_first', GF({ recent_first: [] }), 'body.goal_facts has invalid recent_first'],
  ['missing last_decision key', omit(GF(), 'last_decision'), 'body.goal_facts has invalid last_decision'],
  ['last_decision empty object', GF({ last_decision: {} }), 'body.goal_facts has invalid last_decision'],
  ['invalid last_decision', GF({ last_decision: 12 }), 'body.goal_facts has invalid last_decision'],
  ['no plan list', omit(GF(), 'plan'), 'body.goal_facts has no plan list'],
  ['missing latest_order_id', omit(GF(), 'latest_order_id'), 'body.goal_facts has invalid latest_order_id'],
  ['invalid latest_order_id', GF({ latest_order_id: '5' }), 'body.goal_facts has invalid latest_order_id'],
  ['no orders list', omit(GF(), 'orders'), 'body.goal_facts has no orders list'],
  ['plan step null element', GF({ plan: [null] }), 'body.goal_facts has invalid plan step'],
  ['plan step empty object', GF({ plan: [{}] }), 'body.goal_facts has invalid plan step'],
  ['plan step primitive element', GF({ plan: [7] }), 'body.goal_facts has invalid plan step'],
  ['plan step array element', GF({ plan: [[]] }), 'body.goal_facts has invalid plan step'],
  ['plan step missing slot', GF({ plan: [{ do: 'gather', item: 'Wood', count: 3, count_is: '', mode: '', at: 'next' }] }), 'body.goal_facts has invalid plan step'],
  ['plan step float slot', GF({ plan: [{ do: 'gather', item: 'Wood', count: 3, count_is: '', mode: '', slot: 1.5, at: 'next' }] }), 'body.goal_facts has invalid plan step'],
  ['plan step string slot', GF({ plan: [{ do: 'gather', item: 'Wood', count: 3, count_is: '', mode: '', slot: '1', at: 'next' }] }), 'body.goal_facts has invalid plan step'],
  ['plan step at:"now" rejected', GF({ plan: [{ do: 'gather', item: 'Wood', count: 3, count_is: '', mode: '', slot: -1, at: 'now' }] }), 'body.goal_facts has invalid plan step'],
  ['order empty object', GF({ orders: [{}] }), 'body.goal_facts has invalid order entry'],
  ['order missing is_cmd', GF({ orders: [{ id: 1, state: '받음', text: 'hi', ago_s: 0, unix: 0, goal: null }] }), 'body.goal_facts has invalid order entry'],
  ['order malformed goal', GF({ orders: [ORD(1, '따름', '/ai goal', { is_cmd: true, goal: {} })] }), 'body.goal_facts has invalid order entry'],
  ['order non-string line', GF({ orders: [ORD(1, '받음', 'hi', { line: 123 })] }), 'body.goal_facts has invalid order entry'],
  ['no goal facts at all (v 0)', { v: 0 }, 'body.goal_facts v 0 (reads v 6)'],
]) {
  const r = readGoalFacts(gf);
  ok(!r.known && r.now === null && r.last === null && r.plan_now === null && r.plan.length === 0 && r.orders.size === 0 && r.shown_fail_refs.length === 0 && r.warning === warn + ': goal values not known',
    `${what}: not known and the warning "${r.warning}"`);
}

// ---- 2. wants: value-based seeds from goal_facts v6 (no text fallback)
const { game } = findGame();
if (!game) { console.log('goalfacts: needs the game graph (KG_DATA)'); process.exit(2); }
const ni = nameIndex(game);
for (const n of ['CopperMiningPick', 'CopperBar', 'Wood', 'CopperOre']) if (!ni.en.get(n)) { console.log(`goalfacts: the game graph has no ${n}`); process.exit(2); }
const now = (d, item, count, mode = '', slot = -1) => ({ do: d, item, count, mode, slot });
const step = (at, d, item, count, o = {}) => ({ do: d, item, count, count_is: '', mode: '', slot: -1, at, ...o });
const R = (patch = {}) => makeReport({
  wake: { trigger: 'periodic' },
  state: { body: { me: { bag: { Wood: 4, CopperOre: 5 } } } },
  ...patch,
});
const planSteps = (at) => [
  step(at, 'craft', 'CopperMiningPick', 1, { count_is: 'more' }),
  step(at, 'gather', 'Wood', 10),
  step(at, 'smelt', 'CopperBar', 3, { mode: 'put' }),
  step(at, 'take', 'CopperBar', 2),
  step(at, 'gather', 'CopperOre', 2),
  step(at, 'gather', 'CopperOre', 9, { mode: 'take' }),
  step(at, 'store', 'Wood', 0),
  step(at, 'home', '', 0),
];
const CASES = [
  ['running craft goal with step.left', R({ state: { work: { step: { count_is: 'total', count: 2, have: 1, left: 1 } }, body: { me: { bag: { Wood: 4, CopperOre: 5 } } } } }), GF({ now: now('craft', 'CopperMiningPick', 2) }), '지금 목표:CopperMiningPick×1'],
  ['running gather goal without step', R(), GF({ now: now('gather', 'Wood', 5) }), '지금 목표:Wood×5'],
  ['smelt put goal', R(), GF({ now: now('smelt', 'CopperBar', 5, 'put') }), '지금 목표:CopperBar×5'],
  ['smelt take goal (nothing wanted)', R(), GF({ now: now('smelt', 'CopperBar', 5, 'take') }), ''],
  ['give goal (nothing wanted)', R(), GF({ now: now('give', 'CopperMiningPick', 1) }), ''],
  ['running plan next steps (count_is more, total-bag, take skipped)', R({ state: { work: { step: { left: 6 } }, body: { me: { bag: { Wood: 4, CopperOre: 5 } } } } }), GF({ now: now('gather', 'Wood', 10), plan_now: { do: 'gather', item: 'Wood' }, plan: planSteps('next') }), '지금 목표:Wood×6, 계획 단계:CopperMiningPick×1, 계획 단계:CopperBar×3'],
  ['stopped plan left steps', R(), GF({ plan: planSteps('left') }), '멈춘 계획의 남은 단계:CopperMiningPick×1, 멈춘 계획의 남은 단계:Wood×6, 멈춘 계획의 남은 단계:CopperBar×3'],
  ['host orders: /ai goal craft, /ai goal store, chat line, closed',
    R(),
    GF({
      latest_order_id: 5,
      orders: [
        ORD(1, '끝남', '@Claude 구리 주괴 만들어', { ago_s: 90 }),
        ORD(2, '받음', '@Claude 구리 광석 7개 캐 줘', { ago_s: 60 }),
        ORD(3, '받음', '/ai goal 기지 상자에 Wood 보관', { is_cmd: true, ago_s: 30, goal: { do: 'store', item: 'Wood', count: 0 } }),
        ORD(5, '따름', '/ai goal 구리 곡괭이(CopperMiningPick) 2개 만들기', { is_cmd: true, ago_s: 3, goal: { do: 'craft', item: 'CopperMiningPick', count: 2 } }),
      ],
    }),
    '지시 5:CopperMiningPick×2, 지시 2:CopperOre×7'],
  ['running /ai goal gather + chat order',
    R(),
    GF({
      now: now('gather', 'CopperOre', 4),
      latest_order_id: 6,
      orders: [
        ORD(4, '미룸', '@Claude 나무 3개 더 모아 줘', { ago_s: 20 }),
        ORD(6, '따름', '/ai goal 구리 광석(CopperOre) 4개 모으기', { is_cmd: true, ago_s: 3, goal: { do: 'gather', item: 'CopperOre', count: 4 } }),
      ],
    }),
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
  const w = wants(R(), game, noWood, GF({ now: now('gather', 'Wood', 5) }));
  ok(w.list.length === 0 && w.closed === 1, 'view without Wood hides Wood seed and counts closed');
}
// strict no-fallback when goal_facts is missing or old version (including orders)
{
  const r = R({
    state: {
      work: {
        goal_now: { text: '나무(Wood) 10개 모으기', by: 'me', count: 10, running: 'gather:Wood×10(LLM) 1초째' },
        plan: { step: 1, of: 2, now: 'gather Wood 10', next: ['craft CopperMiningPick 1'] },
        host_orders: [{ id: 7, text: '@Claude 구리 주괴 2개 만들어 줘', active: true, ago_s: 3, state: '받음' }],
      },
      body: { me: { bag: { Wood: 4, CopperOre: 5 } } },
    },
  });
  const wMissing = wants(r, game, null, undefined);
  const wOldV = wants(r, game, null, { v: 5, now: null, last: null, stopped: null, plan_now: null, recent_first: null, last_decision: null, plan: [], latest_order_id: 0, orders: [] });
  ok(wMissing.list.length === 0 && wMissing.orders.length === 0 && wOldV.list.length === 0 && wOldV.orders.length === 0,
    'missing or v5 goal_facts skips all goal/plan/order text fallback');
}
// with goal_facts v6 the values are read, ignoring contradictory report text
{
  const r = R({
    state: {
      work: {
        goal_now: { text: '나무(Wood) 10개 모으기', by: 'me', count: 10, running: 'gather:Wood×10(LLM) 1초째' },
        plan: { step: 1, of: 2, now: 'gather Wood 10', next: ['gather Wood 3'] },
        host_orders: [{ id: 7, text: '/ai goal 나무(Wood) 2개 모으기', active: true, ago_s: 3, state: '따름' }],
      },
      body: { me: { bag: { Wood: 4, CopperOre: 5 } } },
    },
  });
  const gf = GF({
    now: now('craft', 'CopperMiningPick', 1),
    plan: [step('next', 'smelt', 'CopperBar', 4, { mode: 'put' })],
    latest_order_id: 7,
    orders: [ORD(7, '따름', '/ai goal 구리 광석 3개 모으기', { is_cmd: true, goal: { do: 'gather', item: 'CopperOre', count: 3 } })],
  });
  const got = fmt(wants(r, game, null, gf));
  ok(got === '지금 목표:CopperMiningPick×1, 계획 단계:CopperBar×4, 지시 7:CopperOre×3', `the values, not the words (${got})`);
}
// select(): logs goal_facts_warning only when goal_facts is missing/invalid
{
  const briefRaw = briefRawOf(), id = (n) => +game.byName.get(n).slice(2);
  const view = kg.openView(game, { seenId: ['CopperWorkbench', 'Furnace', 'CopperOre', 'Wood', 'InventoryChest'].map(id), heldId: ['WoodMiningPick'].map(id), tiles: [], dropSrc: [], dropItem: [] });
  const s1 = createSelector({ game, briefRaw, cfg: {}, logsDir: null }), s2 = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const a = s1.select({ report: CASES[0][1], view, name: 'Claude' });
  const b = s2.select({ report: CASES[0][1], view, name: 'Claude', goalFacts: CASES[0][2], eventsFacts: EF(), gearFacts: GEAR() });
  ok(a.log.goal_facts_warning?.startsWith('body.goal_facts missing') && b.log.goal_facts_warning === undefined && b.log.events_facts_warning === undefined && b.facts.includes('CopperMiningPick') && !a.facts.includes('CopperMiningPick'),
    'select(): uses goal_facts v6 + events_facts v2 for fact lines with no fallback when absent; warns only when missing');
}

// ---- 3. goal_facts.last + gear_facts.shortages: held plan maintain step
{
  const table = loadTable(), id = (n) => +game.byName.get(n).slice(2);
  const known = { seenId: ['WoodenWorkBench', 'Furnace', 'CopperOre', 'Wood', 'CopperBar'].map(id), heldId: ['WoodMiningPick'].map(id), tiles: [], dropSrc: [], dropItem: [] };
  const LACKING = '장비 정비: 자기 pending 없음. station:SalvageAndRepairStation@-40,15 장비 CopperMiningPick(변형 0, 닳음(내구도 60/400, 15%) — 곧 부서짐, 개수 1): 실제 비용 ScrapPart 1(main 0); ScrapPart 1개 부족(main 0/1). 상자 꺼내기/준비 필요';
  const slots = [{ slot: 0, item: 'CopperMiningPick', variation: 0, state: '새것(내구도 400/400)', count: 1 }, { slot: 5, item: 'WoodMiningPick', variation: 0, state: '부서짐(내구도 0/최대 200)', count: 1 },
    { slot: 7, item: 'WoodMiningPick', variation: 0, state: '쓸 만함(내구도 65/200, 32%)', count: 1 }, { slot: 14, item: 'CopperMiningPick', variation: 0, state: '닳음(내구도 60/400, 15%)', count: 1 }];
  const STEP = 'maintain CopperMiningPick station:SalvageAndRepairStation@-40,15 slot=14 mode=repair';
  const held = (o = {}) => makeReport({
    wake: { trigger: 'goal_stalled' },
    timeline: [
      { kind: 'maintenance_result', ago_s: 4, text: LACKING },
      { kind: 'step_end', ago_s: 4, step: STEP, source: 'llm:gemini#3', outcome: 'blocked', basis: 'ScrapPart 1개 부족(main 0/1)' },
    ],
    state: {
      work: {
        goal_now: { text: '없음', by: 'none' },
        plan: { stopped: { at: STEP, why: '붙잡힘', left: ['home'] } },
      },
      body: {
        me: { hp: '107/107', hunger: 60, hand: 'CopperMiningPick', tile: '-40,14', bag: { CopperMiningPick: 2, WoodMiningPick: 2, Wood: 4 }, gear: '' },
        inventory_actions: { bag_slots: slots },
      },
      world: {
        places: ['base 기지 (-32,32), 20칸', 'station:SalvageAndRepairStation@-40,15 본 제작대, 1칸'],
        chests: ['InventoryChest (-32,30) 18칸, Gemini가 놓음: 2분 전에 열었을 때 빈 칸 2/18, 든 것 ScrapPart 11, Wood 31'],
      },
    },
    ...o,
  });
  const last = (o) => GF({ last: lastV6({ do: 'maintain', item: 'CopperMiningPick', mode: 'repair', slot: 14, ...o }), plan: [step('left', 'home', '', 0)] });
  const gearShort = (item = 'CopperMiningPick', slot = 14, mode = 'repair') => GEAR({
    broken_bag_slots: [5],
    shortages: { mode, item, slot, list: [{ item: 'ScrapPart', need: 1, have: 0, lack: 1 }] },
  });
  const run = (r, gf, gearf = gearShort()) => retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r, gf, EF()), table, stock: stockFrom(r), goalFacts: gf, eventsFacts: EF(), gearFacts: gearf });
  const cand = (R1) => R1.hostKnow.find((l) => l.startsWith('가방의 장비')) || '';
  const A = run(held(), last());
  ok(A.lack.join() === 'ScrapPart' && /^모드가 모자란다고 본 재료 폐품 조각\(ScrapPart\) \[o:\d+\]: 1개 부족/.test(A.hostKnow[0] || '') && /slot 5 WoodMiningPick/.test(cand(A)) && !/slot 14 /.test(cand(A)) && A.goals.has('maintain'),
    'held plan maintain step with goal_facts v6 + gear_facts.shortages: lacking line, candidates without slot 14, maintain section');
  const displaced = run(held(), GF({
    now: now('gather', 'Wood', 5),
    last: lastV6({ do: 'store', item: 'Wood', mode: '', slot: -1 }),
    plan: [step('held', 'maintain', 'CopperMiningPick', 1, { mode: 'repair', slot: 14 }), step('left', 'home', '', 0)],
  }));
  ok(displaced.lack.join() === 'ScrapPart' && !/slot 14 /.test(cand(displaced)),
    'held maintain step displaced behind non-maintain now and last still yields shortage and salvage candidates');
  const mgNow = maintainGoal(held(), GF({
    now: now('maintain', 'CopperMiningPick', 1, 'repair', 2),
    last: lastV6({ do: 'maintain', item: 'WoodMiningPick', mode: 'upgrade', slot: 7 }),
    plan: [step('held', 'maintain', 'CopperMiningPick', 1, { mode: 'repair', slot: 14 })],
  }));
  ok(mgNow?.slot === '2' && mgNow?.mode === 'repair', 'maintainGoal priority now -> last -> held preserved in v6');
}

// ---- 4. An older version is not read, decisionLine parity (no pointer text)
{
  const MW = '출구가 막혀 구리 광석(CopperOre) 쪽으로 갈 수 없음 — 기지로 돌아가 길을 다시 찾음';
  // Unknown (v5 legacy) vs valid false/[]: v5 warns
  const gfV5Old = { v: 5, now: null, last: { do: 'gather', item: 'Wood', mode: '', slot: -1, answer_report: 0, ptr_pre: '', ptr_post: '', move_blocked: true, items: ['CopperOre'] }, stopped: null, plan_now: null, recent_first: null, last_decision: null, plan: [], latest_order_id: 0, orders: [] };
  const parsedV5 = readGoalFacts(gfV5Old);
  ok(!parsedV5.known && parsedV5.warning.includes('v 5 (reads v 6)'),
    'v5 legacy goal_facts: unknown with warning', parsedV5.warning);

  // Baseline parity for decisionLine
  const clipRef = (s, n) => { s = String(s ?? '').replace(/\s+/g, ' ').trim(); return s.length > n ? s.slice(0, n - 1) + '…' : s; };
  const legacyDecisionParts = (what) => { const w = String(what ?? ''), i = w.indexOf(' — '); return i < 0 ? { head: w, why: '' } : { head: w.slice(0, i), why: w.slice(i + 3) }; };
  const legacyDecisionLine = (what) => {
    const w = String(what ?? '').replace(/\s+/g, ' ').trim();
    if (!w) return '';
    const { head, why: w0 } = legacyDecisionParts(w);
    if (!w0 || w.length <= GATE_DECISION_MAX) return clipRef(w, GATE_DECISION_MAX);
    const why = clipRef(w0, 100), room = GATE_DECISION_MAX - why.length - 3;
    return room >= 20 ? `${why} ← ${clipRef(head, room)}` : why;
  };
  const headFor = (dec, steps, order = '') => `${dec}${steps != null ? ' ' + steps.join(' → ') : ''}${order ? `, 호스트 지시 ${order}` : ''}`;
  const makeLenCase = (totalLen) => {
    const why = '짧은 까닭이다';
    const headLen = totalLen - 3 - why.length;
    const head = 'set ' + 'a'.repeat(headLen - 4);
    return { head, why };
  };
  const c159 = makeLenCase(159), c160 = makeLenCase(160), c161 = makeLenCase(161);
  const longHead = `set ${Array.from({ length: 12 }, (_, i) => `gather Wood ${i + 1}`).join(' → ')}`;
  const decisionCases = [
    ['empty why (steps=null)', headFor('keep', null), ''],
    ['empty why (steps=[])', headFor('set', []), ''],
    ['short with steps=null', headFor('keep', null), '짧은 까닭'],
    ['short with steps=[]', headFor('set', [], 'follow'), '짧은 까닭'],
    ['159-char boundary', c159.head, c159.why],
    ['160-char boundary', c160.head, c160.why],
    ['161-char boundary', c161.head, c161.why],
    ['why with internal " — " (short)', headFor('hold', null, 'defer'), '앞부분 — 뒷부분'],
    ['why with internal " — " (long head)', longHead, MW],
  ];
  for (const [label, head, why] of decisionCases) {
    const csWhat = `${head} — ${why}`;
    const gfCase = GF({ last_decision: { report: 12, head, why } });
    const gotGate = decisionLine(gfCase);
    const wantGate = legacyDecisionLine(csWhat);
    ok(gotGate === wantGate, `decisionLine exact parity (${label}): gate=${J(gotGate)}`, J({ gotGate, wantGate }));
  }
  ok(decisionLine(GF({ last_decision: { report: 12, head: 'keep', why: '' } })) === 'keep —',
    'empty why decisionLine returns "keep —"');
}

// ---- 5. goal-fixture keeps the raw names of a plan step as C# does
{
  const gf = goalFrom({ wake: { trigger: 'periodic' }, timeline: [], state: { work: { plan: { now: 'gather wood 3', stopped: { at: 'gather 나무 3', why: 'x', left: [] } } }, body: {}, world: {} }, recent: {} });
  ok(gf.plan_now?.item === 'wood' && gf.stopped?.at_item === '나무', 'goal-fixture preserves raw lowercase/Korean item like C#');
}

// ---- 6. Order/chat source & mention cross-matrix (command, same-text chat, other member, @모두, ago_s, unix)
{
  const id = (n) => +game.byName.get(n).slice(2);
  const viewAll = kg.openView(game, { seenId: ['CopperWorkbench', 'CopperOre', 'Wood', 'CopperBar', 'CopperMiningPick'].map(id), heldId: [], tiles: [], dropSrc: [], dropItem: [] });
  const emptyRep = makeReport({ wake: { trigger: 'host_said' } });
  const S = stateOf(emptyRep, game, null, GEAR(), null);

  const cmdText = '/ai goal 구리 곡괭이(CopperMiningPick) 1개 만들기';
  const efChatAll = EF({
    chat: [
      { id: 1, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '@모두 구리 광석 좀 봐' },
      { id: 2, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: false, text: '@Claude 수리해 줘' },
    ],
  });
  const gfCmd = GF({ latest_order_id: 2, orders: [ORD(2, '따름', cmdText, { is_cmd: true, ago_s: 0, goal: { do: 'craft', item: 'CopperMiningPick', count: 1 } })] });
  const gfChatOrd = GF({ latest_order_id: 3, orders: [ORD(3, '받음', '@Grok 구리 곡괭이 만들어 줘', { is_cmd: false, ago_s: 0, unix: 1733500100 })] });
  const efSameTextChat = EF({
    chat: [
      { id: 1, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: cmdText },
    ],
  });
  const efOtherOnly = EF({
    chat: [
      { id: 1, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: false, text: '@Claude 구리 곡괭이 만들어 줘' },
    ],
  });
  const repHostSaid = (ids) => makeReport({
    wake: { trigger: 'host_said' },
    timeline: ids.map((cid) => ({ kind: 'chat', id: cid, who: 'Luminous', host: true, ago_s: 0, text: 'x' })),
  });
  ok(hostUtterance(repHostSaid([1, 2]), 'grok', undefined, { goalFacts: gfCmd, eventsFacts: efChatAll }) === '@모두 구리 광석 좀 봐'
    && hostUtterance(repHostSaid([1, 2]), 'grok', undefined, { goalFacts: gfChatOrd, eventsFacts: efChatAll }) === '@Grok 구리 곡괭이 만들어 줘'
    && hostUtterance(repHostSaid([1]), 'grok', undefined, { goalFacts: GF(), eventsFacts: efSameTextChat }) === cmdText
    && hostUtterance(repHostSaid([1]), 'grok', undefined, { goalFacts: GF(), eventsFacts: efOtherOnly }) === '@Claude 구리 곡괭이 만들어 줘',
    'hostUtterance cross-matrix: /ai cmd falls through to to_me (@모두), chat order wins, same-text chat & other-member match baseline');

  const hkCmd = hostKnowledge(emptyRep, game, viewAll, S, {}, gfCmd, GEAR(), EF());
  const hkSameTextChat = hostKnowledge(repHostSaid([1]), game, viewAll, S, {}, GF(), GEAR(), efSameTextChat);
  const hkNormalChat = hostKnowledge(repHostSaid([1]), game, viewAll, S, {}, GF(), GEAR(), EF({
    chat: [{ id: 1, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: '@모두 구리 곡괭이는 어때?' }],
  }));
  ok(hkCmd.length === 0 && hkSameTextChat.length === 0 && hkNormalChat.some((l) => l.includes('CopperMiningPick')),
    'hostKnowledge cross-matrix: /ai goal command and same-text chat both excluded; normal @모두 chat emits knowledge line',
    J({ hkCmd, hkSameTextChat, hkNormalChat }));

  const store = new MemIndex('', null);
  store.add({ id: 1, sess: 's1', t: 1733500102, play: 100, kind: 'order', d: { text: '/ai goal 구리 캐기', was: '따름', now: '끝남', report: 5, why: 'done' } });
  store.add({ id: 2, sess: 's1', t: 1733500202, play: 110, kind: 'order', d: { text: '@Grok 구리 캐 줘', was: '받음', now: '따름', report: 6, why: 'ok' } });
  const ctxOrd = { idx: store, play: 120, game: null };
  const ogCmd = orderInGraph({ id: 9, text: '/ai goal 구리 캐기', state: '끝남', is_cmd: true, ago_s: 999, unix: 1733500100 }, ctxOrd, 1733509999);
  const ogCmdWrongFlag = orderInGraph({ id: 9, text: '/ai goal 구리 캐기', state: '끝남', is_cmd: false, ago_s: 0, unix: 1733500100 }, ctxOrd, 1733500100);
  const ogChat = orderInGraph({ id: 10, text: '@Grok 구리 캐 줘', state: '따름', is_cmd: false, ago_s: 0, unix: 1733500200 }, ctxOrd, 1733500200);
  const ogChatWrongFlag = orderInGraph({ id: 10, text: '@Grok 구리 캐 줘', state: '따름', is_cmd: true, ago_s: 0, unix: 1733500200 }, ctxOrd, 1733500200);
  ok(ogCmd !== null && ogCmd.events.length === 1 && ogCmdWrongFlag === null && ogChat !== null && ogChat.events.length === 1 && ogChatWrongFlag === null,
    'orderInGraph: uses o.unix and distinguishes command (was=따름) vs chat order (was=받음)',
    J({ ogCmd, ogCmdWrongFlag, ogChat, ogChatWrongFlag }));
}

// ---- 7. front.run() local fake-transporter exact full-object & full-text capture (0 external calls)
{
  const gateCaptures = [];
  const queryCaptures = [];
  const store = new MemIndex('', game);
  store.seeHost('Luminous');
  const ctx = { idx: store, play: 300, game, view: kg.openView(game, { seenId: [], heldId: [], tiles: [], dropSrc: [], dropItem: [] }), tile: [0, 0] };
  const front = createFront({
    logsDir: null,
    env: { MEM_FRONT: '1', MEM_FRONT_GATE_N: '2', MEM_FRONT_GATE_DECISION: '1' },
    readKey: false,
    gate: async (req) => {
      gateCaptures.push(req);
      return { ok: true, pPast: 0.85, pGame: 0.2, ps: { past: 0.85, now: 0.15 } };
    },
    open: (member, world, system) => ({ say: async (turn) => {
      queryCaptures.push({ system, turn });
      return { ok: true, text: '{"decision":"answer"}', ms: 1 };
    } }),
  });

  // (a) Speech turn capture: host_said with decisionLine + chatLines(is_me -> (나))
  const uttSpeech = '@Claude 아까 그 구리 어디 뒀어?';
  const gfSpeech = GF({
    last_decision: { report: 9, head: 'keep', why: '주석 3개 더 캐려 함' },
    latest_order_id: 4,
    orders: [ORD(4, '받음', uttSpeech, { is_cmd: false, ago_s: 0, unix: 1733500200 })],
  });
  const efSpeech = EF({
    chat: [
      { id: 1, from: 'Claude', from_real: true, host: false, is_me: true, to_me: false, text: '구리 다 캤어!' },
      { id: 2, from: 'Luminous', from_real: true, host: true, is_me: false, to_me: true, text: uttSpeech },
    ],
  });
  const repSpeech = {
    wake: { trigger: 'host_said' },
    timeline: [{ kind: 'chat', id: 2, who: 'Luminous', host: true, to_me: true, ago_s: 0, text: uttSpeech }],
    state: { work: { goal_now: { text: '없음', by: 'none' } }, body: {}, world: {} },
    recent: { chat: [{ id: 1, who: 'Claude', is_me: true, ago_s: 10, text: '구리 다 캤어!' }] },
  };
  const resSpeech = await front.run({
    member: 'claude', name: 'Claude', world: 'w'.repeat(32), reportId: 10, ctx,
    report: repSpeech,
    goalFacts: gfSpeech, eventsFacts: efSpeech,
  });

  const expectedSpeechGate = {
    input: `Core Keeper 게임 속 AI 캐릭터 claude에게 Luminous(호스트)가 방금 이렇게 말했다: "${uttSpeech}"\nclaude의 바로 앞 판단(목표와 까닭): keep — 주석 3개 더 캐려 함`,
    questions: gateQuestions('claude'),
  };
  const names = nameList(ctx), at = new Date(), hm = `${at.getMonth() + 1}/${at.getDate()}`;
  const turnSpeech = queryCaptures[0]?.turn || '';
  ok(resSpeech.log?.need === true && gateCaptures.length === 2 && queryCaptures.length === 1
    && gateCaptures.every((g) => J(g) === J(expectedSpeechGate)) && queryCaptures[0].system === FRONT_SYSTEM
    && turnSpeech.startsWith(`캐릭터: Claude\n지금 시각: ${hm}(`)
    && turnSpeech.endsWith(`\n${names ? `[게임 물건 이름] 이 캐릭터가 본 것\n${names}\n` : ''}[바로 앞 대화] 오래된 것부터\nClaude(나): 구리 다 캤어!\nLuminous(호스트): ${uttSpeech}`),
    'front.run() local fake transporter captures the exact gate request objects and the first turn (0 external calls)',
    J({ g0Eq: J(gateCaptures[0]) === J(expectedSpeechGate), turnSpeech: turnSpeech.slice(-600) }));

  // Optional fail_refs on last & stopped + shown_fail_refs deduplication
  const gfRefs = readGoalFacts(GF({
    last: lastV6({ do: 'smelt', item: 'CopperBar', mode: 'put', move_blocked: true,
      fail_refs: [{ id: 100 }, { id: 100 }, { id: 0 }, { id: -5 }, { id: '200' }, null, { id: 205 }] }),
    stopped: stopV6({ at_do: 'smelt', at_item: 'CopperBar', move_blocked: true,
      fail_refs: [{ id: 100 }, { id: 1.5 }] }),
    shown_fail_refs: [{ id: 100 }, { id: 100 }, { id: 205 }],
  }));
  const gfNoRefs = readGoalFacts(GF({
    last: lastV6({ do: 'smelt', item: 'CopperBar', mode: 'put' }),
  }));
  ok(gfRefs.known && J(gfRefs.last.fail_refs) === J([{ id: 100 }, { id: 205 }]) && J(gfRefs.stopped.fail_refs) === J([{ id: 100 }])
    && J(gfRefs.shown_fail_refs) === J([{ id: 100 }, { id: 205 }])
    && gfNoRefs.known && gfNoRefs.last.fail_refs === undefined,
    'goal_facts v6 parses optional fail_refs on last/stopped and deduplicates shown_fail_refs');
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
