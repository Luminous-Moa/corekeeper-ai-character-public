// gearfacts.test.mjs — tests body.gear_facts (v1), sidefacts no-fallback rules, wants() host-speech preservation,
// R2/R7/R13/R14 value switches in select-retrieve.mjs, b.do.maintain + hints in select-brief.mjs, and R21/R24 in front.mjs.
// Run: node test/gearfacts.test.mjs   (needs KG_DATA or Tools/knowledge/data)
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { readGearFacts } from '../gearfacts.mjs';
const HERE = path.dirname(fileURLToPath(import.meta.url));
import { findGame } from '../memory.mjs';
import { stateOf, STATES, wants, maintainGoal, currentShortages, salvageable, hostKnowledge, retrieve, viewForCall, loadTable } from '../select-retrieve.mjs';
import { dropRules, splitBrief, composeBrief } from '../select-brief.mjs';
import { fallbackQueries, codeQueries } from '../front.mjs';
import { createSelector } from '../select.mjs';
import { briefRawOf } from './assemble-drive.mjs';
import { gearFacts as GF, goalFacts as GL } from './report-fixture.mjs';
import * as kg from '../../knowledge/kg.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

// 1. readGearFacts v1 parsing and missing/bad version -> known: false + warning (no fallback)
{
  const g = readGearFacts(GF({
    hand: { item: 'CopperMiningPick', slot: 0, wear: 'worn', broken: false, worn: true },
    worn: ['CopperHelm', 'TinLantern', 'WoodRing'],
    usable_picks: 1,
    broken_bag_slots: [4, 12],
    has_damaged_gear: true,
    alert: { has: true, trigger: 'gear_worn', items: ['CopperMiningPick'] },
    repair_station: { known: true, x: -80, y: 33, in_bag: false, in_base: true },
    maintain_options: { shown: true, count: 2 },
    maintenance: { has_pending: false, pending_kind: '', has_salvage: true, has_repair: false },
    shortages: { mode: 'repair', item: 'CopperMiningPick', slot: 0, list: [{ item: 'ScrapPart', need: 5, have: 2, lack: 3 }] },
    first_repair: { shown: true, field: 'first_repair_station' },
  }));
  const gNull = readGearFacts(GF({ has_damaged_gear: null }));
  ok(g.known && g.warning === '' && g.hand.item === 'CopperMiningPick' && g.hand.worn && !g.hand.broken
    && g.worn.length === 3 && g.usablePicks === 1 && g.brokenSlots.has(4) && g.brokenSlots.has(12) && g.hasDamagedGear === true
    && g.alert.has && g.alert.items[0] === 'CopperMiningPick'
    && g.repairStation.known && g.repairStation.x === -80 && g.maintainOptions.shown && g.maintainOptions.count === 2
    && g.maintenance.hasSalvage && g.shortages.list[0].lack === 3 && g.firstRepair.shown
    && gNull.known && gNull.hasDamagedGear === null,
    'readGearFacts reads all v2 fields cleanly including has_damaged_gear bool|null');

  for (const [label, val, prefix] of [
    ['missing', undefined, 'body.gear_facts missing'],
    ['null', null, 'body.gear_facts missing'],
    ['v0', { v: 0 }, 'body.gear_facts v 0 (reads v 2)'],
    ['v1', GF({ v: 1 }), 'body.gear_facts v 1 (reads v 2)'],
    ['v3', GF({ v: 3 }), 'body.gear_facts v 3 (reads v 2)'],
    ['no hand', { ...GF(), hand: null }, 'body.gear_facts has no hand'],
    ['no worn', { ...GF(), worn: 'CopperHelm' }, 'body.gear_facts has no worn list'],
    ['bad usable_picks', { ...GF(), usable_picks: '1' }, 'body.gear_facts has no usable_picks'],
    ['bad has_damaged_gear', { ...GF(), has_damaged_gear: 'yes' }, 'body.gear_facts has invalid has_damaged_gear'],
    ['missing has_damaged_gear', (() => { const x = GF(); delete x.has_damaged_gear; return x; })(), 'body.gear_facts has invalid has_damaged_gear'],
    ['bad shortages', { ...GF(), shortages: { mode: 'repair' } }, 'body.gear_facts has invalid shortages'],
  ]) {
    const r = readGearFacts(val);
    ok(!r.known && r.warning.startsWith(prefix + ': gear values not known') && r.brokenSlots.size === 0 && r.shortages === null,
      `readGearFacts ${label}: known=false + warning (${r.warning})`);
  }
}

const { game } = findGame();
if (!game) { console.log('gearfacts: needs the game graph (KG_DATA)'); process.exit(2); }
const table = loadTable();
const briefRaw = briefRawOf();

// 2. wants() with unknown goal_facts does not fall back to report text; v6 goal_facts reads host chat orders while skipping /ai goal without structured goal
{
  const r = {
    wake: { trigger: 'periodic' },
    timeline: [],
    state: {
      work: {
        goal_now: { text: '구리 곡괭이(CopperMiningPick) 2개 만들기', by: 'host', count: 2, running: 'craft:CopperMiningPick×2(호스트) 1초째' },
        plan: { step: 1, of: 2, now: 'home', next: ['gather Wood 10'] },
        host_orders: [
          { id: 5, text: '@Claude 구리 주괴 3개 만들어 줘', active: true, ago_s: 2, state: '받음' },
          { id: 4, text: '/ai goal 나무(Wood) 5개 모으기', ago_s: 10, state: '따름' },
        ],
      },
      body: { me: { bag: {} } },
      world: {},
    },
    recent: {},
  };
  const wNo = wants(r, game, null, undefined);
  ok(wNo.list.length === 0 && wNo.orders.length === 0,
    `wants() !F.known has zero report-text fallback (${wNo.list.length}, ${wNo.orders.length})`);
  const gfV6 = GL({
    latest_order_id: 5,
    orders: [
      { id: 4, state: '따름', text: '/ai goal 나무(Wood) 5개 모으기', is_cmd: true, ago_s: 10, unix: 0, goal: null },
      { id: 5, state: '받음', text: '@Claude 구리 주괴 3개 만들어 줘', is_cmd: false, ago_s: 2, unix: 0, goal: null },
    ],
  });
  const w = wants(r, game, null, gfV6);
  const names = w.list.map((x) => `${x.from}:${game.nodes[x.k].name}×${x.n}`);
  ok(names.length === 1 && names[0] === '지시 5:CopperBar×3' && w.orders.length === 2,
    `wants() v6 goal_facts reads host chat orderWords & orders, skips /ai goal with null goal (${names.join(', ')})`);
}

// 3. stateOf reads hand + all worn GearSlots from gear_facts (no text fallback)
{
  const r = { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { bag: {}, hand: 'CopperMiningPick — 새것' }, inventory_actions: { equipment: '착용: head[51]=CopperHelm' } }, world: {} }, recent: {} };
  const sKnown = stateOf(r, game, null, GF({ hand: { item: 'CopperMiningPick', slot: 0, wear: 'full', broken: false, worn: false }, worn: ['CopperHelm', 'SmallLantern'] }));
  const sUnknown = stateOf(r, game, null, null);
  ok(sKnown.have('CopperMiningPick') === 1 && sKnown.wornOnly('CopperMiningPick') && sKnown.have('CopperHelm') === 1 && sKnown.wornOnly('CopperHelm') && sKnown.have('SmallLantern') === 1,
    'stateOf reads hand and all worn slots from body.gear_facts');
  ok(sUnknown.have('CopperMiningPick') === 0 && sUnknown.have('CopperHelm') === 0,
    'stateOf does not fall back to me.hand/inventory_actions.equipment text when gear_facts is absent');
}

// 4. STATES.tools_scarce reads gf.usablePicks <= 1 (no me.gear text regex)
{
  const rTextOnly = { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { gear: '쓸 수 있는 곡괭이 없음 — 1자루가 부서짐' } }, world: {} }, recent: {} };
  ok(STATES.tools_scarce(rTextOnly, readGearFacts(GF({ usable_picks: 0 }))) === true
    && STATES.tools_scarce(rTextOnly, readGearFacts(GF({ usable_picks: 1 }))) === true
    && STATES.tools_scarce(rTextOnly, readGearFacts(GF({ usable_picks: 2 }))) === false
    && STATES.tools_scarce(rTextOnly, readGearFacts(null)) === false,
    'STATES.tools_scarce uses gf.usablePicks <= 1 only');
  const rAlertOnly = { wake: { trigger: 'periodic' }, timeline: [{ kind: 'gear_alert', ago_s: 1, text: '곡괭이 CopperMiningPick[슬롯 0] 0% 부서짐' }], state: { work: {}, body: {}, world: {} }, recent: {} };
  ok(STATES.gear_alert(rAlertOnly, readGearFacts(GF({ alert: { has: true, trigger: 'gear_broken', items: ['CopperMiningPick'] } }))) === true
    && STATES.gear_alert(rAlertOnly, readGearFacts(GF())) === false
    && STATES.gear_alert(rAlertOnly, readGearFacts(null)) === false,
    'STATES.gear_alert uses gf.alert.has only with no gear_alert text fallback');
  const rMod = {
    wake: { trigger: 'periodic' },
    timeline: [],
    state: {
      work: {},
      body: {
        maintain_options: ['CopperMiningPick[슬롯 0]: ①수리 폐품 조각 3'],
        me: { bag: { ScrapPart: 0 } },
        inventory_actions: { bag_slots: [{ slot: 4, item: 'WoodSword', state: '새것(내구도 88/88)', count: 1 }] },
      },
      world: {},
    },
    recent: {},
  };
  const gfShort = GF({ maintain_options: { shown: false, count: 0 }, shortages: { mode: 'repair', item: 'CopperMiningPick', slot: 0, list: [{ item: 'ScrapPart', need: 3, have: 0, lack: 3 }] } });
  const gfShown = GF({ maintain_options: { shown: true, count: 1 }, shortages: { mode: 'repair', item: 'CopperMiningPick', slot: 0, list: [{ item: 'ScrapPart', need: 3, have: 0, lack: 3 }] } });
  const glMaint = GL({ now: { do: 'maintain', item: 'CopperMiningPick', count: 1, mode: 'repair', slot: 0 } });
  const vAll = { open: new Set(Object.keys(game.nodes)) };
  const sMod = stateOf(rMod, game, null, gfShort);
  const hkFalse = hostKnowledge(rMod, game, vAll, sMod, {}, glMaint, gfShort);
  const hkTrue = hostKnowledge(rMod, game, vAll, sMod, {}, glMaint, gfShown);
  const hkNone = hostKnowledge(rMod, game, vAll, sMod, {}, glMaint, null);
  ok(!hkFalse.some((l) => l.includes('maintain_options ②'))
    && hkTrue.some((l) => l.includes('maintain_options ②'))
    && hkNone.length === 0,
    'hostKnowledge modList reads gf.maintainOptions.shown with no maintain_options text fallback');
}

// 5. maintainGoal (now.slot & last), currentShortages (gf.shortages), salvageable (gf.brokenSlots)
{
  const r = {
    wake: { trigger: 'periodic' },
    timeline: [{ kind: 'maintenance_result', ago_s: 1, text: '장비 정비: 자기 pending 없음. ScrapPart 9개 부족(main 0/9)' }],
    state: {
      work: { goal_now: { text: '없음', by: 'none' } },
      body: {
        me: { bag: { ScrapPart: 1 } },
        inventory_actions: {
          bag_slots: [
            { slot: 4, item: 'WoodSword', state: '새것(내구도 88/88)', count: 1 },
            { slot: 5, item: 'WoodMiningPick', state: '부서짐(내구도 0/최대 200)', count: 1 },
            { slot: 14, item: 'CopperMiningPick', state: '닳음(내구도 60/400)', count: 1 },
          ],
        },
      },
      world: {},
    },
    recent: {},
  };
  const glNow = GL({ now: { do: 'maintain', item: 'CopperMiningPick', count: 1, mode: 'repair', slot: 14 } });
  const glLast = GL({ last: { do: 'maintain', item: 'CopperMiningPick', mode: 'repair', where: '', slot: 14, outcome: 'blocked', in_timeline: true, answer_report: 0, move_blocked: false, items: [] } });
  const gfShort = GF({
    broken_bag_slots: [4],
    shortages: { mode: 'repair', item: 'CopperMiningPick', slot: 14, list: [{ item: 'ScrapPart', need: 5, have: 1, lack: 4 }] },
  });
  ok(maintainGoal(r, glNow)?.slot === '14' && maintainGoal(r, glLast)?.slot === '14' && maintainGoal(r, null) === null,
    'maintainGoal reads goal_facts.now.slot and goal_facts.last with no text fallback');
  const cs = currentShortages(game, r, glNow, gfShort);
  const csNone = currentShortages(game, r, glNow, null);
  ok(cs.list.length === 1 && cs.list[0].name === 'ScrapPart' && cs.list[0].lack === 4 && cs.list[0].bagNow === 1 && csNone.list.length === 0,
    'currentShortages reads gear_facts.shortages with no text regex fallback');
  const salv = salvageable(game, r, glNow, gfShort);
  ok(salv.map((s) => s.slot).join(',') === '4,5',
    `salvageable sorts by gear_facts.broken_bag_slots (slot 4 before slot 5 despite text) and excludes target slot 14: ${salv.map((s) => s.slot).join(',')}`);
  const glRepairSlots = GL({ now: { do: 'maintain', item: '', count: 1, mode: 'repair', slot: -1, all: true, repair_slots: [4, 14] } });
  const salvRepairSlots = salvageable(game, r, glRepairSlots, gfShort);
  ok(salvRepairSlots.map((s) => s.slot).join(',') === '5',
    `salvageable excludes goal_facts.now.repair_slots [4,14] for all:true repair without JS 60% recalculation: ${salvRepairSlots.map((s) => s.slot).join(',')}`);
  const glBatchSlots = GL({ now: { do: 'maintain', item: '', count: 1, mode: 'repair', slot: -1, slots: [5, 14] } });
  const salvBatchSlots = salvageable(game, r, glBatchSlots, gfShort);
  ok(salvBatchSlots.map((s) => s.slot).join(',') === '4',
    `salvageable falls back to goal_facts.now.slots [5,14] when repair_slots is absent: ${salvBatchSlots.map((s) => s.slot).join(',')}`);
}

// 6. select-brief.mjs dropRules b.do.maintain (gear_facts + goal_facts + hostSpeech + hints)
{
  const base = {
    wake: { trigger: 'periodic' },
    timeline: [
      { kind: 'my_decision', report: 1, ago_s: 5, what: 'hold', why: '곡괭이 수리 얘기' },
      { kind: 'maintenance_result', ago_s: 2, text: '정비 pending 있음 분해 run3' },
    ],
    state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '100/100' } }, world: {} },
    recent: {},
  };
  ok(dropRules(base, { gearFacts: GF(), goalFacts: GL() }).has('b.do.maintain'),
    'b.do.maintain drops when only report self-text (my_decision/maintenance_result) has maintain words');
  for (const [label, opts] of [
    ['alert.has', { gearFacts: GF({ alert: { has: true, trigger: 'gear_worn', items: ['CopperMiningPick'] } }) }],
    ['hasPending', { gearFacts: GF({ maintenance: { has_pending: true, pending_kind: 'upgrade', has_salvage: false, has_repair: false } }) }],
    ['hasSalvage', { gearFacts: GF({ maintenance: { has_pending: false, pending_kind: '', has_salvage: true, has_repair: false } }) }],
    ['hasRepair', { gearFacts: GF({ maintenance: { has_pending: false, pending_kind: '', has_salvage: false, has_repair: true } }) }],
    ['maintainOptions.shown', { gearFacts: GF({ maintain_options: { shown: true, count: 1 } }) }],
    ['shortages', { gearFacts: GF({ shortages: { mode: 'repair', item: 'CopperMiningPick', slot: 0, list: [{ item: 'ScrapPart', need: 2, have: 0, lack: 2 }] } }) }],
    ['firstRepair.shown', { gearFacts: GF({ first_repair: { shown: true, field: 'first_repair_station' } }) }],
    ['hand.worn', { gearFacts: GF({ hand: { item: 'WoodHoe', slot: 0, wear: 'worn', broken: false, worn: true } }) }],
    ['hand.broken', { gearFacts: GF({ hand: { item: 'WoodHoe', slot: 0, wear: 'broken', broken: true, worn: false } }) }],
    ['has_damaged_gear true', { gearFacts: GF({ has_damaged_gear: true }) }],
    ['has_damaged_gear null (read failure)', { gearFacts: GF({ has_damaged_gear: null }) }],
    ['goal_facts maintain', { goalFacts: GL({ now: { do: 'maintain', item: 'CopperMiningPick', count: 1, count_is: '', mode: 'repair', slot: 0 } }) }],
    ['goal_facts SalvageAndRepairStation plan', { goalFacts: GL({ plan: [{ do: 'craft', item: 'SalvageAndRepairStation', count: 1, count_is: '', mode: '', where: '', slot: -1, at: 'next' }] }) }],
    ['goal_facts held maintain step', { goalFacts: GL({ plan: [{ do: 'maintain', item: 'CopperMiningPick', count: 1, count_is: '', mode: 'repair', where: '', slot: 5, at: 'held' }] }) }],
  ]) {
    ok(!dropRules(base, opts).has('b.do.maintain'), `b.do.maintain kept by ${label}`);
  }
  ok(!dropRules({ ...base, state: { ...base.state, work: { ...base.state.work, host_orders: [{ id: 1, text: '@Claude 곡괭이 수리해 줘', active: true, state: '받음' }] } } }, { gearFacts: GF(), goalFacts: GL() }).has('b.do.maintain'),
    'b.do.maintain kept by host speech words in host_orders active entry');
  ok(!dropRules({ ...base, state: { ...base.state, work: { ...base.state.work, host_orders: [{ id: 2, text: '@Claude 장비 분해해 줘', state: '받음' }] } } }, { gearFacts: GF(), goalFacts: GL() }).has('b.do.maintain'),
    'b.do.maintain kept by host speech words in host_orders secondary entry');

  // hints = null default identical; hints.keep / hints.drop override drop set
  const dNull = [...dropRules(base, { gearFacts: GF(), goalFacts: GL(), hints: null })].sort().join(',');
  const dOmit = [...dropRules(base, { gearFacts: GF(), goalFacts: GL() })].sort().join(',');
  const dKeep = dropRules(base, { gearFacts: GF(), goalFacts: GL(), hints: { keep: ['b.do.maintain'] } });
  const dDrop = dropRules({ ...base, wake: { trigger: 'gear_broken' } }, { gearFacts: GF(), goalFacts: GL(), hints: { drop: ['b.do.maintain'] } });
  ok(dNull === dOmit && !dKeep.has('b.do.maintain') && dDrop.has('b.do.maintain'),
    'dropRules hints = null matches default; hints.keep/drop hook works');

  // composeBrief forwards hints (test with fixed stripped since b.do.maintain is fixed in production)
  const mapNf = JSON.parse(fs.readFileSync(path.join(HERE, '..', 'brief-sections.json'), 'utf8'));
  for (const c of mapNf.chunks) delete c.fixed;
  const S = splitBrief(briefRaw, mapNf);
  const c1 = composeBrief(S, { report: base, name: 'Claude', gearFacts: GF(), goalFacts: GL() });
  const c2 = composeBrief(S, { report: base, name: 'Claude', gearFacts: GF(), goalFacts: GL(), hints: { keep: ['b.do.maintain'] } });
  ok(c1.dropped.includes('b.do.maintain') && c2.sections.includes('b.do.maintain'),
    'composeBrief forwards gearFacts/goalFacts/hints to dropRules');

  // mismatched version / unreadable side facts keep b.do.maintain conservatively
  ok(!dropRules(base, { gearFacts: { v: 99 }, goalFacts: GL() }).has('b.do.maintain')
    && !dropRules(base, { gearFacts: GF(), goalFacts: { v: 99 } }).has('b.do.maintain'),
    'mismatched gear_facts or goal_facts version keeps b.do.maintain conservatively');
}

// 7. front.mjs value switches
{
  const rGear = { wake: { trigger: 'gear_worn' }, timeline: [{ kind: 'gear_alert', ago_s: 1, text: 'WoodMiningPick[슬롯 0] 0% 부서짐' }], state: { work: {}, body: { me: { hand: 'WoodSword — 닳음' } }, world: {} }, recent: {} };
  const fqKnown = fallbackQueries(rGear, { gearFacts: GF({ alert: { has: true, trigger: 'gear_worn', items: ['CopperMiningPick'] } }) });
  const fqHand = fallbackQueries(rGear, { gearFacts: GF({ hand: { item: 'IronMiningPick', slot: 0, wear: 'worn', broken: false, worn: true } }) });
  const fqUnknown = fallbackQueries(rGear, { gearFacts: null });
  ok(fqKnown.some((q) => q.q === 'game' && q.target === 'CopperMiningPick')
    && fqHand.some((q) => q.q === 'game' && q.target === 'IronMiningPick')
    && !fqUnknown.some((q) => q.q === 'game'),
    'front.fallbackQueries reads gear_facts alert.items[0] || hand.item with no text fallback');

  const rReplan = { wake: { trigger: 'action_replan' }, timeline: [{ kind: 'gear_alert', ago_s: 1, text: 'x' }], state: { work: { plan: { now: 'gather CopperOre 5' } }, body: { me: { hand: 'CopperMiningPick — 닳음' } }, world: {} }, recent: {} };
  const cqWorn = codeQueries(rReplan, { game, gearFacts: GF({ hand: { item: 'CopperMiningPick', slot: 0, wear: 'worn', broken: false, worn: true } }) });
  const cqAlert = codeQueries(rReplan, { game, gearFacts: GF({ alert: { has: true, trigger: 'gear_broken', items: ['CopperMiningPick'] } }) });
  const cqOk = codeQueries(rReplan, { game, gearFacts: GF() });
  const cqUnknown = codeQueries(rReplan, { game, gearFacts: null });
  ok(cqWorn.some((q) => q.target === 'SalvageAndRepairStation')
    && cqAlert.some((q) => q.target === 'SalvageAndRepairStation')
    && !cqOk.some((q) => q.target === 'SalvageAndRepairStation')
    && !cqUnknown.some((q) => q.target === 'SalvageAndRepairStation'),
    'front.codeQueries reads gear_facts hand.worn || hand.broken || alert.has with no text fallback');
}

// 8. select.mjs logs gear_facts_warning
{
  const sel = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const r = { wake: { trigger: 'periodic' }, timeline: [], state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '100/100', bag: {} } }, world: {} }, recent: {} };
  const sBad = sel.select({ report: r, name: 'Claude', goalFacts: GL() });
  const sGood = sel.select({ report: r, name: 'Claude', goalFacts: GL(), gearFacts: GF() });
  ok(sBad.log.gear_facts_warning?.startsWith('body.gear_facts missing') && sGood.log.gear_facts_warning === undefined,
    'select.mjs logs gear_facts_warning when missing and omits it when valid');
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
