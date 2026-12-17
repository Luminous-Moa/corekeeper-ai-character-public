// sidefacts-boundary.test.mjs — T9 verification of the single-validation side-fact boundary:
//   1. Each raw side-fact kind is validated exactly once per decision/call boundary (plan, select, front)
//   2. Wire `known` is never trusted: spoofed `known:true` fails closed; valid v1 obs_facts with `known:false` or `known:true` matches plain v1
//   3. events_facts length validation happens pre-cut and cutReport aligns slices via cut.idx
//   4. Validated world_facts.noPathLive is shared with failRecheck.run without re-reading body.world_facts
//   5. Raw POST body stays untouched for sceneRecord.write
//   6. Zero cache leakage across consecutive reports (valid -> missing/invalid/spoofed)
// Run: node test/sidefacts-boundary.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { createSelector, readSideBundle } from '../select.mjs';
import { readEventsFacts, sliceEventsFacts } from '../eventsfacts.mjs';
import { cutReport } from '../select-report.mjs';
import { retrieve, viewForCall, reportKeys, hostTexts, linkOrderRecords, loadTable } from '../select-retrieve.mjs';
import { dropRules } from '../select-brief.mjs';
import { createFront, goalKeyOf, chatLines, decisionLine, hostUtterance, codeQueries, fallbackQueries } from '../front.mjs';
import { readVitalsFacts, tileOf } from '../vitalsfacts.mjs';
import { createPlan } from '../plan.mjs';
import { findGame } from '../memgraph.mjs';
import * as kg from '../../knowledge/kg.mjs';
import {
  stockFrom, goalFrom, eventsFrom, gearFacts, vitalsFacts, worldFacts, obsFacts,
  makeOrderReport, makeSideBundle,
} from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

const { game } = findGame();
if (!game) { console.log('ALL 0 CHECKS OK — WARNING: SKIPPED (no KG data: set KG_DATA)'); process.exit(0); }
const briefTpl = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8');
const briefRaw = briefTpl.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, '');
const table = loadTable();
const key = (n) => game.byName.get(n);
const id = (n) => +key(n).slice(2);

const countReads = (obj) => {
  const counts = { v: 0 };
  const raw = { ...obj };
  const wrapped = {};
  for (const [k, val] of Object.entries(raw)) {
    if (k === 'v') {
      Object.defineProperty(wrapped, 'v', {
        enumerable: true,
        get() { counts.v++; return val; },
      });
    } else {
      wrapped[k] = val;
    }
  }
  return { wrapped, counts };
};

const mkReport = (patch = {}) => makeOrderReport('@Gemini 구리 작업대 만들어 줘', {
  timeline: patch.timeline ?? [
    { kind: 'my_decision', report: 5, ago_s: 10, what: 'hold', why: '대기' },
    { kind: 'event', seq: 1, ago_s: 5, text: '이동 시작' },
    { kind: 'chat', id: 1, who: 'Luminous', to: 'Gemini', to_me: true, ago_s: 3, host: true, text: '@Gemini 구리 작업대 만들어 줘' },
  ],
  state: {
    work: {
      plan: { now: 'craft TinWorkbench 1', short: '계획 재료 부족 예상: CopperBar 2 모자람' },
      ...(patch.state?.work || {}),
    },
    body: {
      me: { hp: '100/100', hunger: 60, hand: 'WoodMiningPick', tile: '3,-4', bag: { Wood: 5 }, gear: '' },
      ...(patch.state?.body || {}),
    },
    world: {
      places: ['base 기지 (0,0), 5칸'],
      ...(patch.state?.world || {}),
    },
  },
  ...(patch.wake ? { wake: patch.wake } : {}),
  ...(patch.recent ? { recent: patch.recent } : {}),
}, { orderId: 7, agoS: 3 });

const mkValidSides = (report, overrides = {}) => makeSideBundle(report, {
  goal_facts: goalFrom(report, {
    now: { do: 'gather', item: 'Wood', count: 10, mode: '', slot: -1 },
    last_decision: { report: 5, head: 'hold', why: '대기' },
  }),
  gear_facts: gearFacts({ hand: { item: 'WoodMiningPick', slot: 0, wear: 'usable', broken: false, worn: false }, usable_picks: 1 }),
  vitals_facts: vitalsFacts({ hp: { now: 100, max: 100, tile: [3, -4] } }),
  world_facts: worldFacts({ food: { hunger: 60 }, no_path_live: [[101, 3, -7]] }),
  obs_facts: obsFacts({ suppressed_craft_items: ['CopperBar'] }),
  ...overrides,
});

// ---------------------------------------------------------------- 1. Wire known never trusted on all 5 formerly guessing paths
console.log('1. wire known spoofing fails closed across all formerly guessing paths');
{
  const rep = mkReport();
  const bare = { seenId: ['Wood'].map(id), heldId: [], tiles: [], dropSrc: [], dropItem: [] };
  const COPPER_BAR = key('CopperBar');

  // 1a. select-retrieve: hostTexts (formerly sideOrdersOf), reportKeys, viewForCall, linkOrderRecords
  const spoofGoal = { known: true, orders: [{ id: 9, text: '@Gemini CopperBar 만들어 줘', state: '받음', is_cmd: false, ago_s: 0, unix: 100 }], open_orders: [{ id: 9, text: '@Gemini CopperBar 만들어 줘', state: '받음', is_cmd: false, ago_s: 0, unix: 100 }], now: { do: 'gather', item: 'CopperBar', count: 5 } };
  const spoofEvents = { known: true, chat: [{ from: 'Luminous', to: 'Gemini', to_me: true, host: true, ago_s: 0, is_new: true, text: '@Gemini CopperBar 있어?', is_cmd: false, is_party: false, is_mate: false }], events: [], has_mates_chat: true, has_party_chat: false };
  const spoofObs = { known: true, suppressedCraftItems: ['CopperBar'], suppressed_craft_items: ['CopperBar'] };

  ok(hostTexts(rep, spoofGoal, spoofEvents).length === 0, 'hostTexts rejects spoofed known:true goal_facts and events_facts');
  const kSpoof = reportKeys(game, rep, spoofGoal, spoofEvents, spoofObs);
  const vSpoof = viewForCall(game, kg.openView(game, bare), rep, spoofGoal, spoofEvents, spoofObs);
  ok(!kSpoof.named.includes(COPPER_BAR) && !vSpoof.open.has(COPPER_BAR), 'reportKeys and viewForCall reject spoofed known:true obs/goal/events');
  const spoofWorld = { known: true, noPathLive: new Set(['101,3,-7']), experience: { recent: [{ i: 0, kind: 'gather', item: 'CopperBar', count: 5, agoS: 1, done: false }] }, smelt: { hasAlert: true, stations: [] } };
  const linkedSpoof = linkOrderRecords(rep, game, [{ id: 9, text: '@Gemini CopperBar 만들어 줘', state: '받음', ago_s: 3 }], spoofWorld);
  ok(Array.isArray(linkedSpoof) && linkedSpoof.length === 0, 'linkOrderRecords rejects spoofed known:true world_facts');

  // 1b. front: goalKeyOf, chatLines, decisionLine, hostUtterance, codeQueries, fallbackQueries (spoofed vs valid controls)
  const spoofGoalStep = {
    known: true,
    now: { do: 'gather', item: 'CopperOre', count: 10, mode: '', slot: -1 },
    plan_now: { do: 'gather', item: 'CopperOre', count: 10 },
    stopped: { at_do: 'gather', at_item: 'CopperOre', move_blocked: true, items: ['Wood'] },
    latest_order_id: 9,
    orders: new Map([[9, { id: 9, text: '@Gemini CopperBar 만들어 줘', state: '받음', is_cmd: false, ago_s: 0, unix: 100 }]]),
    last_decision: { report: 5, head: 'set', why: 'spoofed' },
  };
  const spoofGear = { known: true, hand: { item: 'WoodMiningPick', worn: true, broken: true }, alert: { has: true, items: ['WoodMiningPick'] } };
  const spoofVitals = { known: true, hp: { now: 10, max: 100 }, fights: [{ top_enemy: 'Slime' }], losses: [{ fell: [1, 2] }], downs: [{ killer: 'Slime' }], open_requests: [{ text: 'help' }] };
  const validGoal = goalFrom(rep, {
    plan_now: { do: 'gather', item: 'CopperOre' },
    stopped: { at_do: 'gather', at_item: 'CopperOre', answer_report: 0, move_blocked: true, items: ['Wood'] },
    last_decision: { report: 5, head: 'set', why: '구리 캐기' },
  });
  const validEvents = eventsFrom(rep);
  const validGear = gearFacts({ hand: { item: 'WoodMiningPick', slot: 0, wear: 'worn', broken: false, worn: true }, alert: { has: true, trigger: 'gear_worn', items: ['WoodMiningPick'] } });
  const validVitals = vitalsFacts({ hp: { now: 10, max: 100, tile: [3, -4] }, fights: [{ top_enemy: 'Slime' }], losses: [{ fell: [1, 2], down: 1, ago_s: 5, items_count: 1, grave: { found: false, gone: false, state: '', at: null } }], downs: [{ killer: 'Slime' }] });

  ok(goalKeyOf(spoofGoalStep) === '' && goalKeyOf(validGoal) === 'g:gather:CopperOre',
    'front.goalKeyOf rejects spoofed known:true goal_facts while accepting valid goal_facts');
  ok(chatLines(spoofEvents).length === 0 && chatLines(validEvents, '').length === 1,
    'front.chatLines rejects spoofed known:true events_facts while accepting valid events_facts');
  ok(decisionLine(spoofGoalStep) === '' && decisionLine(validGoal) === 'set — 구리 캐기',
    'front.decisionLine rejects spoofed known:true goal_facts while accepting valid goal_facts');

  // hostUtterance(report, member, members, opts): pass spoofed opts in 4th arg + valid controls (order and chat fallback)
  ok(hostUtterance(rep, 'gemini', undefined, { goalFacts: spoofGoalStep, eventsFacts: spoofEvents }) === '',
    'front.hostUtterance rejects spoofed known:true goalFacts and eventsFacts in opts');
  ok(hostUtterance(rep, 'gemini', undefined, { goalFacts: validGoal, eventsFacts: validEvents }) === '@Gemini 구리 작업대 만들어 줘',
    'front.hostUtterance returns host order text with valid goalFacts');
  const noOrderGoal = { ...validGoal, latest_order_id: 0, orders: [] };
  ok(hostUtterance(rep, 'gemini', undefined, { goalFacts: noOrderGoal, eventsFacts: spoofEvents }) === ''
    && hostUtterance(rep, 'gemini', undefined, { goalFacts: noOrderGoal, eventsFacts: validEvents }) === '@Gemini 구리 작업대 만들어 줘',
    'front.hostUtterance chat fallback rejects spoofed eventsFacts and accepts valid eventsFacts');

  // codeQueries(report, opts): exercise actual CODE_TRIGGERS (goal_stalled, action_replan, back_up) + valid controls
  const repStalled = mkReport({ wake: { trigger: 'goal_stalled' } });
  const cqStalledSpoof = codeQueries(repStalled, { game, goalFacts: spoofGoalStep });
  const cqStalledValid = codeQueries(repStalled, { game, goalFacts: validGoal });
  ok(cqStalledSpoof.length === 0
    && cqStalledValid.some((q) => q.q === 'goal' && q.key === 'g:gather:CopperOre')
    && cqStalledValid.some((q) => q.q === 'near' && q.place === 'here'),
    `front.codeQueries(goal_stalled) rejects spoofed goalFacts (${cqStalledSpoof.length}) and emits goal+near for valid (${cqStalledValid.length})`);

  const repReplan = mkReport({ wake: { trigger: 'action_replan' } });
  const cqReplanSpoof = codeQueries(repReplan, { game, goalFacts: spoofGoalStep, gearFacts: spoofGear });
  const cqReplanValid = codeQueries(repReplan, { game, goalFacts: validGoal, gearFacts: validGear });
  ok(cqReplanSpoof.length === 0
    && cqReplanValid.some((q) => q.q === 'about' && q.target === 'SalvageAndRepairStation')
    && cqReplanValid.some((q) => q.q === 'game' && q.target === 'CopperOre'),
    `front.codeQueries(action_replan) rejects spoofed goal/gear (${cqReplanSpoof.length}) and emits gear+game queries for valid (${cqReplanValid.length})`);

  const repBackUp = mkReport({ wake: { trigger: 'back_up' } });
  const cqBackUpSpoof = codeQueries(repBackUp, { game, goalFacts: spoofGoalStep, vitalsFacts: spoofVitals });
  const cqBackUpValid = codeQueries(repBackUp, { game, goalFacts: validGoal, vitalsFacts: validVitals });
  const cqBackUpGoalValid = codeQueries(repBackUp, { game, goalFacts: validGoal, vitalsFacts: vitalsFacts({ hp: { now: 10, max: 100, tile: [3, -4] } }) });
  ok(cqBackUpSpoof.every((q) => q.place !== 'tile:1,2' && q.target !== 'Slime' && q.q !== 'goal')
    && cqBackUpValid.some((q) => q.q === 'near' && q.place === 'tile:1,2')
    && cqBackUpValid.some((q) => q.q === 'about' && q.target === 'Slime')
    && cqBackUpGoalValid.some((q) => q.q === 'goal' && q.key === 'g:gather:CopperOre'),
    'front.codeQueries(back_up) ignores spoofed vitals/goal and uses tile:1,2, Slime, and goal key for valid');

  // fallbackQueries(report, opts): pass opts as 2nd arg across periodic, fight_end, gear_worn + valid controls
  const repPeriodic = mkReport({ wake: { trigger: 'periodic' } });
  const fqPeriodicSpoof = fallbackQueries(repPeriodic, { host: 'Luminous', goalFacts: spoofGoalStep, vitalsFacts: spoofVitals, gearFacts: spoofGear });
  const fqPeriodicValid = fallbackQueries(repPeriodic, { host: 'Luminous', goalFacts: validGoal });
  ok(fqPeriodicSpoof.length === 0
    && fqPeriodicValid.some((q) => q.q === 'goal' && q.key === 'g:gather:CopperOre')
    && fqPeriodicValid.some((q) => q.q === 'about' && q.target === 'p:Luminous'),
    `front.fallbackQueries(periodic) rejects spoofed goalFacts (${fqPeriodicSpoof.length}) and emits goal+host for valid (${fqPeriodicValid.length})`);

  const repFight = mkReport({ wake: { trigger: 'fight_end' } });
  const fqFightSpoof = fallbackQueries(repFight, { goalFacts: spoofGoalStep, vitalsFacts: spoofVitals });
  const fqFightValid = fallbackQueries(repFight, { goalFacts: validGoal, vitalsFacts: validVitals });
  ok(fqFightSpoof.length === 0
    && fqFightValid.some((q) => q.q === 'about' && q.target === 'Slime'),
    `front.fallbackQueries(fight_end) rejects spoofed vitals (${fqFightSpoof.length}) and emits enemy query for valid (${fqFightValid.length})`);

  const repGearWorn = mkReport({ wake: { trigger: 'gear_worn' } });
  const fqGearSpoof = fallbackQueries(repGearWorn, { gearFacts: spoofGear });
  const fqGearValid = fallbackQueries(repGearWorn, { gearFacts: validGear });
  ok(!fqGearSpoof.some((q) => q.q === 'game' || q.q === 'goal')
    && fqGearValid.some((q) => q.q === 'goal' && q.key === 'g:craft:WoodMiningPick')
    && fqGearValid.some((q) => q.q === 'game' && q.target === 'WoodMiningPick'),
    'front.fallbackQueries(gear_worn) ignores spoofed gearFacts and emits craft/how queries for valid gearFacts');

  // 1b-tile. vitals_facts missing hp.tile with top-level tile only keeps tile unknown (null)
  const vitalsNoHpTile = { v: 1, hp: { now: 100, max: 100 }, tile: [3, -4], can_recover_grave: false, fights: [], downs: [], losses: [], open_requests: [] };
  const vfNoHpTile = readVitalsFacts(vitalsNoHpTile);
  const vfWithHpTile = readVitalsFacts(vitalsFacts({ hp: { now: 100, max: 100, tile: [3, -4] } }));
  ok(vfNoHpTile.known && vfNoHpTile.tile === null && tileOf(vfNoHpTile) === null
    && vfWithHpTile.known && JSON.stringify(tileOf(vfWithHpTile)) === '[3,-4]',
    'vitals_facts without hp.tile leaves tile unknown even when top-level tile is present');

  // 1c. readSideBundle: valid payloads with wire known:false or known:true still validate by schema; spoofed known:true stays unknown
  const validWithWireKnownFalse = mkValidSides(rep, {
    obs_facts: { v: 1, known: false, suppressed_craft_items: ['CopperBar'] },
    goal_facts: { ...mkValidSides(rep).goal_facts, known: false },
    world_facts: { ...mkValidSides(rep).world_facts, known: false },
  });
  const bFalse = readSideBundle(validWithWireKnownFalse, rep);
  ok(bFalse.obs.known && !bFalse.obs.warning && JSON.stringify(bFalse.obs.suppressedCraftItems) === '["CopperBar"]'
    && bFalse.goal.known && !bFalse.goal.warning
    && bFalse.world.known && !bFalse.world.warning && bFalse.world.noPathLive.has('101,3,-7'),
    'readSideBundle ignores wire known:false on valid v1/v3/v4 payloads and validates by version+schema');

  const validWithWireKnownTrue = mkValidSides(rep, {
    obs_facts: { v: 1, known: true, suppressed_craft_items: ['CopperBar'] },
  });
  const bTrue = readSideBundle(validWithWireKnownTrue, rep);
  ok(bTrue.obs.known && !bTrue.obs.warning && JSON.stringify(bTrue.obs.suppressedCraftItems) === '["CopperBar"]',
    'readSideBundle accepts valid v1 obs_facts with wire known:true with no warning');

  const bSpoof = readSideBundle({ stock: { known: true, has: true }, goal_facts: spoofGoal, events_facts: spoofEvents, gear_facts: spoofGear, vitals_facts: spoofVitals, world_facts: spoofWorld, obs_facts: spoofObs }, rep);
  ok(!bSpoof.stock.has && !!bSpoof.stock.warning
    && !bSpoof.goal.known && !!bSpoof.goal.warning
    && !bSpoof.events.known && !!bSpoof.events.warning
    && !bSpoof.gear.known && !!bSpoof.gear.warning
    && !bSpoof.vitals.known && !!bSpoof.vitals.warning
    && !bSpoof.world.known && !!bSpoof.world.warning
    && !bSpoof.obs.known && !!bSpoof.obs.warning,
    'readSideBundle rejects all 7 spoofed known:true payloads with unknown state and warnings');
}

// ---------------------------------------------------------------- 2. events_facts pre-cut id validation + cutReport sync
console.log('2. events_facts pre-cut id validation and cutReport sync');
{
  // Build an oversized recent.chat (>2500 chars) where an old mate line is dropped by cutReport and only recent host lines survive.
  const filler = '가'.repeat(300);
  const recentChat = [
    { id: 1, who: 'Solar', to: 'Gemini', to_me: true, ago_s: 900, host: false, text: `@Gemini 옛 동료 말 ${filler}` },
    ...Array.from({ length: 12 }, (_, i) => ({
      id: 2 + i, who: 'Luminous', to: 'Gemini', to_me: true, ago_s: 500 - i * 10, host: true, text: `@Gemini 호스트 안내 ${i} ${filler}`,
    })),
  ];
  const tlChat = [{ kind: 'chat', id: 20, who: 'Luminous', to: 'Gemini', to_me: true, ago_s: 1, host: true, text: '@Gemini 최신 호스트 말' }];
  const bigRep = mkReport({ timeline: tlChat, recent: { chat: recentChat } });
  const bigEF = eventsFrom(bigRep);

  // 2a. Valid pre-cut events_facts through selector.select (strip fixed so b.r.mates drop rule is exercised)
  const { splitBrief: splitBriefSB } = await import('../select-brief.mjs');
  const mapSB = JSON.parse(fs.readFileSync(path.join(HERE, '..', 'brief-sections.json'), 'utf8'));
  for (const c of mapSB.chunks) delete c.fixed;
  const selector = createSelector({ game, briefRaw, split: splitBriefSB(briefRaw, mapSB) });
  const selCut = selector.select({
    report: bigRep,
    view: kg.openView(game, { seenId: ['Wood'].map(id), heldId: [], tiles: [], dropSrc: [], dropItem: [] }),
    name: 'Gemini',
    ...{ stock: stockFrom(bigRep), goalFacts: goalFrom(bigRep), eventsFacts: bigEF, gearFacts: mkValidSides(bigRep).gear_facts, vitalsFacts: mkValidSides(bigRep).vitals_facts, worldFacts: mkValidSides(bigRep).world_facts, obsFacts: { v: 1, suppressed_craft_items: [] } },
  });
  ok(!selCut.log.events_facts_warning && selCut.cuts.some((c) => c.id === 'chat'),
    'selector.select validates pre-cut events_facts with no warning while cutting oversized recent.chat');
  ok(selCut.log.dropped && selCut.log.dropped.includes('b.r.mates'),
    'post-cut events_facts synced by surviving chat ids drops b.r.mates when old mate chat line was cut away');

  // 2b. Pre-cut chat id mismatch -> unknown + warning, sliceEventsFacts stays unknown
  const badLenEF = { ...bigEF, chat: bigEF.chat.slice(0, 2) };
  const cutBad = cutReport(bigRep, {});
  const badParsedEf = readEventsFacts(badLenEF, bigRep);
  const badSlicedEf = sliceEventsFacts(badParsedEf, cutBad.report);
  ok(!badParsedEf.known && !badSlicedEf.known, 'sliceEventsFacts preserves unknown state on pre-cut chat id mismatch');
  const selBad = selector.select({
    report: bigRep,
    view: kg.openView(game, { seenId: ['Wood'].map(id), heldId: [], tiles: [], dropSrc: [], dropItem: [] }),
    name: 'Gemini',
    stock: stockFrom(bigRep),
    goalFacts: goalFrom(bigRep),
    eventsFacts: badLenEF,
    gearFacts: mkValidSides(bigRep).gear_facts,
    vitalsFacts: mkValidSides(bigRep).vitals_facts,
    worldFacts: mkValidSides(bigRep).world_facts,
    obsFacts: { v: 1, suppressed_craft_items: [] },
  });
  ok(selBad.log.events_facts_warning && selBad.log.events_facts_warning.includes('chat id mismatch'),
    `pre-cut events_facts chat id mismatch emits warning (${selBad.log.events_facts_warning})`);
  ok(selBad.log.dropped && selBad.log.dropped.includes('b.r.mates'),
    'selector.select drops b.r.mates on pre-cut events_facts mismatch');
  const dropBad = dropRules(cutBad.report, { eventsFacts: null });
  ok(dropBad.has('b.r.mates'), 'unknown eventsFacts keeps b.r.mates dropped in dropRules');

  // 2c. front fails closed on events_facts chat id mismatch
  const frontRepMismatch = mkReport({
    timeline: [{ kind: 'chat', id: 2, who: 'Luminous', to: 'Gemini', to_me: true, ago_s: 1, host: true, text: '@Gemini 둘째 줄' }],
    state: { work: { host_orders: [] } },
    recent: { chat: [{ id: 1, who: 'Luminous', to: 'Gemini', to_me: true, ago_s: 2, host: true, text: '@Gemini 첫 줄' }] },
  });
  const efShort = eventsFrom(frontRepMismatch);
  efShort.chat = efShort.chat.slice(0, 1);
  ok(hostUtterance(frontRepMismatch, 'gemini', undefined, { goalFacts: goalFrom(frontRepMismatch), eventsFacts: efShort }) === ''
    && hostUtterance(frontRepMismatch, 'gemini', undefined, { goalFacts: goalFrom(frontRepMismatch), eventsFacts: eventsFrom(frontRepMismatch) }) === '@Gemini 둘째 줄',
    'front host speech fails closed on events_facts/report chat id mismatch');
}

// ---------------------------------------------------------------- 3. Single validation per raw kind + raw body preserved + noPathLive sharing + 0 leakage
console.log('3. single validation per raw kind across plan, select, front; raw body preserved; noPathLive shared; 0 leakage');
{
  const rep = mkReport();
  const rawSides = mkValidSides(rep);

  // 3a. Standalone selector.select validates each of the 7 raw kinds exactly ONCE
  {
    const wrapped = {};
    const reads = {};
    for (const k of Object.keys(rawSides)) {
      const c = countReads(rawSides[k]);
      wrapped[k] = c.wrapped;
      reads[k] = c.counts;
    }
    const selector = createSelector({ game, briefRaw });
    selector.select({
      report: rep,
      view: kg.openView(game, { seenId: ['Wood'].map(id), heldId: [], tiles: [], dropSrc: [], dropItem: [] }),
      name: 'Gemini',
      stock: wrapped.stock,
      goalFacts: wrapped.goal_facts,
      eventsFacts: wrapped.events_facts,
      gearFacts: wrapped.gear_facts,
      vitalsFacts: wrapped.vitals_facts,
      worldFacts: wrapped.world_facts,
      obsFacts: wrapped.obs_facts,
    });
    const bad = Object.entries(reads).filter(([, c]) => c.v !== 1);
    ok(!bad.length, `standalone selector.select validates all 7 raw kinds exactly once (${JSON.stringify(reads)})`, JSON.stringify(bad));
  }

  // 3b. Standalone front.run validates each passed raw kind once
  {
    const T = fs.mkdtempSync(path.join(os.tmpdir(), 'sf-front-'));
    const dir = path.join(T, 'w'.repeat(32), 'gemini');
    fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(path.join(dir, 'events.jsonl'), '');
    fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 10 }));
    fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));
    const front = createFront({
      cfg: { memFront: true, memFrontCode: true },
      logsDir: path.join(T, 'logs'),
      call: async () => ({ ok: true, ms: 1, text: '{"need":false}' }),
    });
    const wrapped = {};
    const reads = {};
    for (const k of ['goal_facts', 'events_facts', 'gear_facts', 'vitals_facts']) {
      const c = countReads(rawSides[k]);
      wrapped[k] = c.wrapped;
      reads[k] = c.counts;
    }
    const { createMemoryOpener } = await import('../memory.mjs');
    const openMemory = createMemoryOpener();
    const ctx = openMemory({ root: T, world: 'w'.repeat(32), member: 'gemini', game, report: rep, includeReportView: false });
    await front.run({
      ctx,
      report: rep,
      goalFacts: wrapped.goal_facts,
      eventsFacts: wrapped.events_facts,
      gearFacts: wrapped.gear_facts,
      vitalsFacts: wrapped.vitals_facts,
      member: 'gemini',
      world: 'w'.repeat(32),
      reportId: 1,
    });
    const bad = Object.entries(reads).filter(([, c]) => c.v !== 1);
    ok(!bad.length, `standalone front.run validates all 4 front side kinds once (${JSON.stringify(reads)})`, JSON.stringify(bad));
    try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* ignore */ }
  }

  // 3c. Full createPlan decision: 1 validation per raw kind, noPathLive shared to failRecheck.run, raw body untouched for sceneRecord, 0 leakage across consecutive reports
  {
    const T = fs.mkdtempSync(path.join(os.tmpdir(), 'sf-plan-'));
    const W = 'a'.repeat(32), dir = path.join(T, W, 'gemini');
    fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(path.join(dir, 'events.jsonl'), '');
    fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 100 }));
    fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: ['Wood'].map(id), heldId: [] }));

    const wrapped = {};
    const reads = {};
    for (const k of Object.keys(rawSides)) {
      const c = countReads(rawSides[k]);
      wrapped[k] = c.wrapped;
      reads[k] = c.counts;
    }
    const seenNoPath = [];
    const seenWarns = [];
    const seenTurns = [];
    let recordedBody = null;
    const fakeFailRecheck = {
      on: () => true,
      takeCarried: () => ({ text: '', refs: [] }),
      resultChain: () => '',
      run: async ({ noPathLive }) => { seenNoPath.push(noPathLive); return null; },
    };
    const fakeFront = createFront({
      cfg: { memFront: true, memFrontCode: true },
      logsDir: path.join(T, 'logs'),
      call: async () => ({ ok: true, ms: 1, text: '{"need":false}' }),
    });
    const selector = createSelector({ game, briefRaw });
    const plan = createPlan({
      MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } },
      cfg: { prefetchTtlMin: 30, aiPlayers: T, memoryIndex: true, recall: true, recallBudget: {} },
      call: async (m, brief, turn) => {
        seenTurns.push(turn);
        if (turn.includes('검색 결과:')) return { ok: true, ms: 1, detail: '', text: '{"decision":"set","goal":{"do":"smelt","mode":"put","item":"CopperBar","count":1,"where":"station:Furnace@3,-7"},"why":"w"}' };
        return { ok: true, ms: 1, detail: '', text: JSON.stringify({ decision: 'recall', recall: [{ q: 'game', op: 'how', target: 'CopperBar' }] }) };
      },
      game,
      briefFor: () => 'brief',
      busy: new Set(),
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) },
      log: () => {},
      recallLog: () => {},
      lat: { gemini: [] },
      p90Sec: () => 10,
      DEADLINE_SEC: 1e9,
      selector,
      front: fakeFront,
      failRecheck: fakeFailRecheck,
      onSideWarnings: (w) => seenWarns.push(w),
    });

    // Report #1: valid side facts (without sceneRecord so counts reflect pure validation reads)
    await plan({
      member: 'gemini',
      world: W,
      report_id: 101,
      goal_rev: 1,
      report: rep,
      ...wrapped,
    });
    const bad = Object.entries(reads).filter(([, c]) => c.v !== 1);
    ok(!bad.length, `full createPlan validates all 7 raw kinds exactly once across memory/front/select/failRecheck (${JSON.stringify(reads)})`, JSON.stringify(bad));
    ok(seenNoPath.length === 1 && seenNoPath[0] instanceof Set && seenNoPath[0].has('101,3,-7'),
      'createPlan passes validated world_facts.noPathLive to failRecheck.run without re-reading body.world_facts');
    const w1 = seenWarns[0] || {};
    ok(seenWarns.length === 1 && Object.values(w1).every((x) => !x), `valid report #1 emits 0 side warnings (got ${JSON.stringify(w1)})`);
    ok(seenTurns.length === 2 && /o:\d+ 구리 주괴 \(how, 이 캐릭터가 본 범위\)/.test(seenTurns[1]),
      'report #1 opens CopperBar from validated obs_facts during recall');

    // Report #2 on the SAME plan + selector + front instance: missing/invalid/spoofed side facts -> 0 leakage from report #1
    seenTurns.length = 0;
    seenNoPath.length = 0;
    seenWarns.length = 0;
    const rep2 = mkReport({ timeline: [], state: { work: { host_orders: [], plan: { now: 'craft TinWorkbench 1', short: '계획 재료 부족 예상: CopperBar 2 모자람' } } } });
    await plan({
      member: 'gemini',
      world: W,
      report_id: 102,
      goal_rev: 1,
      report: rep2,
      stock: { v: 1, scopes: { know: {} } },
      goal_facts: { known: true, orders: [{ id: 9, text: '@Gemini CopperBar 만들어 줘' }] },
      events_facts: { v: 1, chat: [{ from: 'x' }], events: [] },
      gear_facts: { v: 99 },
      vitals_facts: null,
      world_facts: { known: true, no_path_live: ['station:Furnace@3,-7'] },
      obs_facts: { known: true, suppressed_craft_items: ['CopperBar'] },
    });
    ok(seenTurns.length === 2 && seenTurns[1].includes("'구리 주괴'를 하나로 정하지 못함 (열린 것 가운데 없음)"),
      'report #2 after valid report #1 has 0 cache leakage: CopperBar is closed again');
    ok(seenNoPath.length === 1 && seenNoPath[0] === undefined,
      'report #2 with spoofed world_facts passes noPathLive=undefined (0 leakage from report #1)');
    const w2 = seenWarns[0] || {};
    ok(w2.stock && w2.goal_facts && w2.events_facts && w2.gear_facts && w2.vitals_facts && w2.world_facts && w2.obs_facts,
      `report #2 emits all 7 side warnings (${JSON.stringify(w2)})`);

    // 3d. Raw POST body stays untouched for sceneRecord.write
    const rawBody = {
      member: 'gemini',
      world: W,
      report_id: 103,
      goal_rev: 1,
      report: rep,
      ...mkValidSides(rep, { obs_facts: { v: 1, known: false, suppressed_craft_items: ['CopperBar'], extra_wire: 'keep' } }),
    };
    const rawSnapshot = JSON.stringify(rawBody);
    const planRec = createPlan({
      MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } },
      cfg: { prefetchTtlMin: 30, aiPlayers: T, memoryIndex: true, recall: false, recallBudget: {} },
      call: async () => ({ ok: true, ms: 1, detail: '', text: '{"decision":"hold","why":"w"}' }),
      game,
      briefFor: () => 'brief',
      busy: new Set(),
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) },
      log: () => {},
      recallLog: () => {},
      lat: { gemini: [] },
      p90Sec: () => 10,
      DEADLINE_SEC: 1e9,
      selector,
      sceneRecord: { on: () => true, write: ({ body }) => { recordedBody = body; } },
    });
    await planRec(rawBody);
    ok(recordedBody === rawBody && JSON.stringify(recordedBody) === rawSnapshot
      && recordedBody.obs_facts.known === false && recordedBody.obs_facts.extra_wire === 'keep',
      'sceneRecord.write receives the raw POST body untouched');

    try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* ignore */ }
  }
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
