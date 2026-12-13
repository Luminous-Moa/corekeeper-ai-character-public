// worldfacts.test.mjs — unit and integration checks for body.world_facts v3 (worldfacts.mjs), strict validation,
// C# BridgeJson round-trip, smeltOf + 0s distinction, STATES.smelt_*, b.do.cook and b.do.farm 3-tier priority,
// top-goal exclusion, and structured linkOrderRecords without report-text fallback.
// Run: node test/worldfacts.test.mjs
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { WORLD_FACTS_V, readWorldFacts, smeltOf } from '../worldfacts.mjs';
import { splitBrief, dropRules, composeBrief } from '../select-brief.mjs';
import { STATES, situationsOf, retrieve, viewForCall, loadTable, linkOrderRecords } from '../select-retrieve.mjs';
import { createSelector } from '../select.mjs';
import { DEFAULT_KG, loadGame } from '../memgraph.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { stockFrom, vitalsFrom, goalFrom, eventsFrom, worldFacts as WF } from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const briefRaw = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8');
const S = splitBrief(briefRaw);
const table = loadTable();

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => {
  checks++;
  if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); }
  else console.log(`  [OK] ${what}`);
};

for (const no_path_live of [null, 42, [42], [[42, 3]], [[0, 3, -7]], [[42, '3', -7]], [[42, 3, -2147483649]], [[42, 1, 1], [42, 3, -7]]]) {
  const w = readWorldFacts({ ...WF(), no_path_live });
  ok(w.known && !w.noPathLive && !w.warning, 'invalid optional evidence only ' + JSON.stringify(no_path_live));
}
ok(readWorldFacts({ ...WF(), no_path_live: [[42, 3, -7]] }).noPathLive.has('42,3,-7') &&
  readWorldFacts({ ...WF(), no_path_live: [] }).noPathLive.size === 0 &&
  !readWorldFacts({ ...WF(), v: 2, no_path_live: [[42, 3, -7]] }).noPathLive, 'live paths on valid v3 only');

// ---- 1. Strict parseWorldV3 + C# BridgeJson v3 real output round-trip
{
  // Exact JSON emitted by C# AIReportWorld.BridgeJson v3 (including farm.has_work, index 1 blocked maintain:CopperMiningPick, index 2 future-clamped smelt:CopperBar)
  const csharpJson = '{"v":3,"smelt":{"has_alert":true,"has_overlap":false,"has_deferred":true,"stations":[{"key":"station:Furnace@3,0","pending_item":"CopperBar","pending":5,"out_item":"CopperBar","out_now":1,"left_s":19,"done_est":false,"stalled":false}]},"cook":{"has_output":true},"food":{"hunger":68},"farm":{"has_work":true},"experience":{"recent":[{"i":1,"kind":"maintain","item":"CopperMiningPick","count":1,"ago_s":50,"done":false},{"i":2,"kind":"smelt","item":"CopperBar","count":4,"ago_s":0,"done":true}]}}';
  const parsed = readWorldFacts(JSON.parse(csharpJson));
  ok(WORLD_FACTS_V === 3 && parsed.known && parsed.warning === ''
    && parsed.smelt.hasAlert && !parsed.smelt.hasOverlap && parsed.smelt.hasDeferred
    && parsed.smelt.stations.length === 1 && parsed.smelt.stations[0].pending === 5 && parsed.smelt.stations[0].outNow === 1
    && parsed.smelt.stations[0].leftS === 19 && !parsed.smelt.stations[0].doneEst && !parsed.smelt.stations[0].stalled
    && parsed.cook.hasOutput && parsed.food.hunger === 68 && parsed.farm.hasWork === true
    && parsed.experience.recent.length === 2
    && parsed.experience.recent[0].i === 1 && parsed.experience.recent[0].kind === 'maintain' && parsed.experience.recent[0].item === 'CopperMiningPick' && parsed.experience.recent[0].agoS === 50 && parsed.experience.recent[0].done === false
    && parsed.experience.recent[1].i === 2 && parsed.experience.recent[1].kind === 'smelt' && parsed.experience.recent[1].item === 'CopperBar' && parsed.experience.recent[1].count === 4 && parsed.experience.recent[1].agoS === 0 && parsed.experience.recent[1].done === true,
    'WF1 C# AIReportWorld.BridgeJson v3 exact output round-trips cleanly through readWorldFacts');

  // Separate version-rejection checks (valid v2, valid v1, and unknown version)
  const validV2 = { v: 2, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [] }, cook: { has_output: false }, food: { hunger: 50 }, experience: { recent: [] } };
  const validV1 = { v: 1, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [] }, cook: { has_output: false }, food: { hunger: 50 } };
  const rMissing = readWorldFacts(undefined);
  const rV2 = readWorldFacts(validV2);
  const rV1 = readWorldFacts(validV1);
  const rV99 = readWorldFacts(WF({ v: 99 }));
  ok(!rMissing.known && rMissing.warning.includes('body.world_facts missing:')
    && !rV2.known && rV2.warning.includes('body.world_facts v 2 (reads v 3):')
    && !rV1.known && rV1.warning.includes('body.world_facts v 1 (reads v 3):')
    && !rV99.known && rV99.warning.includes('body.world_facts v 99 (reads v 3):'),
    'WF2a readWorldFacts rejects missing payload and valid v2/v1/v99 with explicit version warnings');

  // Single-field shape errors on an otherwise valid v3 payload, each asserting its specific parser reason
  const baseStation = { key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 5, out_item: 'CopperBar', out_now: 1, left_s: 19, done_est: false, stalled: false };
  const baseRec = { i: 0, kind: 'smelt', item: 'CopperBar', count: 4, ago_s: 12, done: true };
  const withoutKey = (key) => { const o = WF(); delete o[key]; return o; };
  const badCases = [
    ['smelt array', { ...WF(), smelt: [] }, 'invalid smelt'],
    ['cook null', { ...WF(), cook: null }, 'invalid cook'],
    ['food array', { ...WF(), food: [] }, 'invalid food'],
    ['farm missing', withoutKey('farm'), 'invalid farm'],
    ['farm null', { ...WF(), farm: null }, 'invalid farm'],
    ['farm array', { ...WF(), farm: [] }, 'invalid farm'],
    ['farm.has_work "true"', WF({ farm: { has_work: 'true' } }), 'invalid farm'],
    ['farm.has_work 1', WF({ farm: { has_work: 1 } }), 'invalid farm'],
    ['experience missing', withoutKey('experience'), 'invalid experience.recent'],
    ['experience.recent not array', { ...WF(), experience: { recent: {} } }, 'invalid experience.recent'],
    ['experience.recent [null]', WF({ experience: { recent: [null] } }), 'invalid experience.recent entry'],
    ['experience.recent negative i', WF({ experience: { recent: [{ ...baseRec, i: -1 }] } }), 'invalid experience.recent entry'],
    ['experience.recent empty kind', WF({ experience: { recent: [{ ...baseRec, kind: '' }] } }), 'invalid experience.recent entry'],
    ['experience.recent empty item', WF({ experience: { recent: [{ ...baseRec, item: '' }] } }), 'invalid experience.recent entry'],
    ['experience.recent negative count', WF({ experience: { recent: [{ ...baseRec, count: -1 }] } }), 'invalid experience.recent entry'],
    ['experience.recent ago_s -2', WF({ experience: { recent: [{ ...baseRec, ago_s: -2 }] } }), 'invalid experience.recent entry'],
    ['experience.recent done "true"', WF({ experience: { recent: [{ ...baseRec, done: 'true' }] } }), 'invalid experience.recent entry'],
    ['station [null]', WF({ smelt: { stations: [null] } }), 'invalid smelt.stations entry'],
    ['string bool "false"', WF({ smelt: { has_alert: 'false' } }), 'invalid smelt flags'],
    ['station done_est "false"', WF({ smelt: { stations: [{ ...baseStation, done_est: 'false' }] } }), 'invalid smelt.stations entry'],
    ['station left_s "19"', WF({ smelt: { stations: [{ ...baseStation, left_s: '19' }] } }), 'invalid smelt.stations entry'],
    ['negative pending', WF({ smelt: { stations: [{ ...baseStation, pending: -1 }] } }), 'invalid smelt.stations entry'],
    ['negative out_now', WF({ smelt: { stations: [{ ...baseStation, out_now: -1 }] } }), 'invalid smelt.stations entry'],
    ['left_s -2', WF({ smelt: { stations: [{ ...baseStation, left_s: -2 }] } }), 'invalid smelt.stations entry'],
    ['empty key', WF({ smelt: { stations: [{ ...baseStation, key: '' }] } }), 'invalid smelt.stations entry'],
    ['hunger -2', WF({ food: { hunger: -2 } }), 'invalid food'],
    ['cook.has_output "true"', WF({ cook: { has_output: 'true' } }), 'invalid cook'],
  ];
  const badRes = badCases.map(([name, val, why]) => {
    let r;
    try { r = readWorldFacts(val); } catch (e) { return `${name}: threw ${e.message}`; }
    if (r.known) return `${name}: accepted`;
    if (!r.warning.includes(why)) return `${name}: expected "${why}" in "${r.warning}"`;
    return null;
  }).filter(Boolean);
  ok(badRes.length === 0, 'WF2b strict parseWorldV3 rejects every single-field v3 shape error with its exact reason without throwing', badRes.join(' | '));
}

// ---- 2. smeltOf (normal, done_est, left_s===0 && !done_est, stalled, mixed slot, multi-station sum, !known)
{
  const wf = readWorldFacts(WF({
    smelt: {
      stations: [
        { key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 5, out_item: 'CopperBar', out_now: 1, left_s: 19, done_est: false, stalled: false },
        { key: 'station:Furnace@8,0', pending_item: 'CopperBar', pending: 3, out_item: 'CopperBar', out_now: 2, left_s: 45, done_est: false, stalled: false },
        { key: 'station:Furnace@9,0', pending_item: 'TinBar', pending: 4, out_item: 'CopperBar', out_now: 3, left_s: -1, done_est: false, stalled: true },
      ],
    },
  }));
  const cb = smeltOf(wf, 'CopperBar');
  const tb = smeltOf(wf, 'TinBar');
  ok(cb.pending === 8 && cb.out === 6 && cb.secs === 45 && !cb.stalled && !cb.doneEst
    && tb.pending === 4 && tb.out === 0 && tb.secs === null && tb.stalled,
    'WF3 smeltOf sums across multiple stations (including mixed output slots and team stations)');

  const wfDone = readWorldFacts(WF({ smelt: { stations: [{ key: 'station:Furnace@1,0', pending_item: 'CopperBar', pending: 2, out_item: '', out_now: 0, left_s: 0, done_est: true, stalled: false }] } }));
  const wfSubHalf = readWorldFacts(WF({ smelt: { stations: [{ key: 'station:Furnace@1,0', pending_item: 'CopperBar', pending: 2, out_item: '', out_now: 0, left_s: 0, done_est: false, stalled: false }] } }));
  const smDone = smeltOf(wfDone, 'CopperBar');
  const smSub = smeltOf(wfSubHalf, 'CopperBar');
  ok(smDone.doneEst === true && smDone.secs === null
    && smSub.doneEst === false && smSub.secs === 0 && !smSub.stalled,
    'WF4 smeltOf distinguishes done_est:true (secs null, doneEst true) from left_s===0 && done_est:false (secs 0, doneEst false)');

  const smUnk = smeltOf(readWorldFacts(null), 'CopperBar');
  ok(cb.known === true && smUnk.known === false && smUnk.pending === 0 && smUnk.out === 0 && smUnk.secs === null && !smUnk.stalled && !smUnk.doneEst,
    'WF5 smeltOf sets known flag and returns empty counts when world_facts is unknown');
}

// ---- 3. STATES.smelt_* no-fallback to report text
{
  const lyingReport = {
    trigger: 'periodic',
    smelt_alert: 'station:Furnace@3,0: 다 됨',
    smelt_overlap: '겹침 어림',
    smelt_deferred: '미룸 어림',
    goal: { text: '' },
  };
  const unkSit = situationsOf(lyingReport, table, [], null, null, null);
  ok(!unkSit.situations.includes('smelt_alert') && !unkSit.situations.includes('smelt_overlap') && !unkSit.situations.includes('smelt_deferred'),
    'WF6 STATES.smelt_* never falls back to report text when world_facts is missing', unkSit.situations.join(','));

  const knownWf = WF({ smelt: { has_alert: true, has_overlap: true, has_deferred: true } });
  const okSit = situationsOf({ trigger: 'periodic', goal: { text: '' } }, table, [], null, null, knownWf);
  ok(okSit.situations.includes('smelt_alert') && okSit.situations.includes('smelt_overlap') && okSit.situations.includes('smelt_deferred') && okSit.goals.has('smelt'),
    'WF7 STATES.smelt_* activates smelt situations solely from body.world_facts', okSit.situations.join(','));
}

// ---- 4. b.do.cook 3-tier priority (!wf.known < hints.drop < ask) + hunger:-1 + has_output + no cook.pots fallback
{
  const calm = { trigger: 'periodic', me: { hunger: 10 }, cook: { pots: 'CookingPot (1,2): 출력 CookedSoup 5' }, host_order: null, host_orders_open: [], goal_now: { text: '없음' } };
  // Known world_facts says hunger 60 and has_output false -> b.do.cook dropped even if report text lies
  const dKnownCalm = dropRules(calm, { worldFacts: WF({ cook: { has_output: false }, food: { hunger: 60 } }) });
  const dHungry = dropRules(calm, { worldFacts: WF({ cook: { has_output: false }, food: { hunger: 39 } }) });
  const dNegHunger = dropRules(calm, { worldFacts: WF({ cook: { has_output: false }, food: { hunger: -1 } }) });
  const dHasOut = dropRules(calm, { worldFacts: WF({ cook: { has_output: true }, food: { hunger: 80 } }) });
  ok(dKnownCalm.has('b.do.cook') && !dHungry.has('b.do.cook') && dNegHunger.has('b.do.cook') && !dHasOut.has('b.do.cook'),
    'WF8 b.do.cook uses world_facts cook.has_output and food.hunger (39 kept, 40/60/-1 dropped) with zero cook.pots text fallback');

  // 3-tier priority: !wf.known keeps b.do.cook < hints.drop drops it < ask keeps it
  const bUnk = composeBrief(S, { report: calm, name: 'Claude', worldFacts: null });
  const bHintDrop = composeBrief(S, { report: calm, name: 'Claude', worldFacts: null, hints: { drop: ['b.do.cook'] } });
  const bAskWins = composeBrief(S, { report: calm, name: 'Claude', worldFacts: null, hints: { drop: ['b.do.cook'] }, ask: ['b.do.cook'] });
  ok(bUnk.sections.includes('b.do.cook') && !bHintDrop.sections.includes('b.do.cook') && bAskWins.sections.includes('b.do.cook'),
    'WF9 b.do.cook 3-tier priority: !wf.known keeps < hints.drop overrides < ask overrides');

  // b.do.farm: uses world_facts farm.has_work solely (no r.farm fallback) + 3-tier priority (!wf.known < hints.drop < ask)
  const lyingFarm = { trigger: 'periodic', farm: { plots: 14, in_view: 14, empty: 5, growing: 2, dry: 2, ripe: 4, seeds: 'HeartBerrySeed 10' }, host_order: null, host_orders_open: [], goal_now: { text: '없음' } };
  const idleFarm = { trigger: 'periodic', farm: { plots: 0, in_view: 0, empty: 0, growing: 0, dry: 0, ripe: 0, seeds: '없음' }, host_order: null, host_orders_open: [], goal_now: { text: '없음' } };
  const dFarmFalse = dropRules(lyingFarm, { worldFacts: WF({ farm: { has_work: false } }) });
  const dFarmTrue = dropRules(idleFarm, { worldFacts: WF({ farm: { has_work: true } }) });
  const dFarmWord = dropRules({ ...idleFarm, host_order: { id: 1, text: '씨앗 좀 심어줘' } }, { worldFacts: WF({ farm: { has_work: false } }) });
  ok(dFarmFalse.has('b.do.farm') && !dFarmTrue.has('b.do.farm') && !dFarmWord.has('b.do.farm'),
    'WF8b b.do.farm reads world_facts farm.has_work (zero r.farm text fallback) plus farm keywords');

  const fUnk = composeBrief(S, { report: idleFarm, name: 'Claude', worldFacts: null });
  const fHintDrop = composeBrief(S, { report: idleFarm, name: 'Claude', worldFacts: null, hints: { drop: ['b.do.farm'] } });
  const fAskWins = composeBrief(S, { report: idleFarm, name: 'Claude', worldFacts: null, hints: { drop: ['b.do.farm'] }, ask: ['b.do.farm'] });
  ok(fUnk.sections.includes('b.do.farm') && !fHintDrop.sections.includes('b.do.farm') && fAskWins.sections.includes('b.do.farm'),
    'WF9b b.do.farm 3-tier priority: !wf.known keeps < hints.drop overrides < ask overrides');

  // selector logs world_facts_warning when missing/corrupt/v2 and clears on valid v3
  const sel = createSelector({ game: null, briefRaw, cfg: {}, logsDir: null });
  const sBad = sel.select({ pk: 'w/c', report: calm, name: 'Claude', vitalsFacts: vitalsFrom(calm), worldFacts: { v: 2, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [] }, cook: { has_output: false }, food: { hunger: 68 }, experience: { recent: [] } } });
  const sGood = sel.select({ pk: 'w/c', report: calm, name: 'Claude', vitalsFacts: vitalsFrom(calm), worldFacts: WF() });
  ok(typeof sBad.log.world_facts_warning === 'string' && sBad.log.world_facts_warning.includes('v 2 (reads v 3)') && sGood.log.world_facts_warning === undefined,
    'WF10 select.mjs logs world_facts_warning on v2 mismatch and clears on valid v3');
}

// ---- 5. KG-backed factLines: top-goal exclusion (6 scenarios) + 0s vs done_est display + linkOrderRecords
const requireKg = process.argv.includes('--require-kg');
const kgDir = process.env.KG_DATA || DEFAULT_KG;
const kgPresent = fs.existsSync(path.join(kgDir, 'current.txt'));
const game = kgPresent ? loadGame(kgDir) : null;
if (!game) {
  if (requireKg || kgPresent) {
    ok(false, 'WF11-WF14 KG load failed while KG is required/present', `kgDir=${kgDir}`);
  } else {
    console.log('  [SKIP] WF11-WF14 KG checks skipped (no KG data)');
  }
} else {
  const idOf = (n) => +game.byName.get(n).slice(2);
  const FULL = ['craft CopperHelm 1 station:CopperAnvil@4,1', 'craft CopperBreastArmor 1 station:CopperAnvil@4,1', 'craft CopperPantsArmor 1 station:CopperAnvil@4,1', 'craft CopperSword 1 station:CopperAnvil@4,1'];
  const mkRep = (bag, next, extra = {}) => ({
    trigger: 'periodic', goal: null, goal_now: { text: '없음', by: 'none' }, step: null, extra: [],
    plan: { step: 1, of: next.length + 1, now: 'home', next },
    host_order: null, host_orders_open: [], chat: [], last_decision: null, last_answer_rejected: null, craft_needed: '', events: [],
    me: { hp: '100/100', hunger: 60, hand: 'WoodSword', tile: '0,0', bag, gear: '곡괭이 1자루' },
    recent_downs: [], lost_on_down: [], avoid: [], can_do: { smelt: {}, stations_in_view: [] }, smelt_stations: [],
    chests: [], places: ['base 기지 (0,0), 0칸', 'station:CopperAnvil@4,1 제작대, 4칸', 'station:Furnace@3,0 제작대, 3칸'],
    places_more: {}, experience: { running: null, recent: [], by_goal: [] }, host: { in_world: true }, ...extra,
  });
  const goalFactsFrom = (next, orders = []) => ({
    v: 5, now: null, last: null, stopped: null, plan_now: null, recent_first: null, last_decision: null,
    latest_order_id: orders.length ? orders[orders.length - 1].id : 0,
    orders: orders.map((o) => ({ text: '', is_cmd: false, ago_s: 0, unix: 0, goal: null, ...o })),
    plan: next.map((s) => {
      const m = s.match(/^(craft|smelt|gather) ([A-Za-z0-9]+)(?: (\d+))?/);
      return { do: m[1], item: m[2], count: m[3] ? +m[3] : 0, count_is: '', mode: /mode=take/.test(s) ? 'take' : /mode=put/.test(s) ? 'put' : '', slot: -1, at: 'next' };
    }),
  });
  const runRetrieve = (r, knownNames, worldFacts, orders = []) => {
    const gf = goalFactsFrom(r.plan.next, orders);
    const ef = eventsFrom(r);
    const view = viewForCall(game, kg.openView(game, { seenId: knownNames.map(idOf), heldId: [] }), r, gf, ef);
    const R = retrieve(r, { game, view, table, stock: stockFrom(r), goalFacts: gf, gearFacts: null, vitalsFacts: vitalsFrom(r), worldFacts, eventsFacts: ef });
    return { R, facts: R.facts.join('\n') };
  };
  const topState = (R, itemName) => R.trees.find((t) => game.nodes[t.k]?.name === itemName)?.state ?? null;

  // Top-goal exclusion across all 6 scenarios (make, unknown+4, unknown+1, met+4, chest+4, no-top+2):
  const openAll = ['CopperAnvil', 'Furnace', 'CopperOre', 'CopperBar', 'CopperHelm', 'CopperBreastArmor', 'CopperPantsArmor', 'CopperSword', 'Wood', 'WoodMiningPick', 'InventoryChest'];
  // 1) make: CopperBar 27 + 4 pieces (26) -> top state 'make', ×26, bag short 16
  const r1 = runRetrieve(mkRep({ CopperBar: 10, CopperOre: 27 }, ['smelt CopperBar 27 station:Furnace@3,0 mode=put', ...FULL]), openAll, WF());
  ok(topState(r1.R, 'CopperBar') === 'make'
    && /합치면 ×26 필요, 가방 10 → 합치면 가방만으로는 16개 모자람/.test(r1.facts) && !/×53/.test(r1.facts),
    'WF11a top-goal exclusion (make): CopperBar top node state=make excluded from combined 4-piece need (×26)', r1.facts);

  // 2) unknown + 4 uses: CopperBar recipe closed -> top state 'unknown', ×26 (not ×53)
  const closedBar = ['CopperAnvil', 'CopperBar', 'CopperHelm', 'CopperBreastArmor', 'CopperPantsArmor', 'CopperSword'];
  const r2 = runRetrieve(mkRep({ CopperBar: 10 }, ['smelt CopperBar 27 station:Furnace@3,0 mode=put', ...FULL], { places: ['station:CopperAnvil@4,1 제작대, 4칸'] }), closedBar, WF());
  ok(topState(r2.R, 'CopperBar') === 'unknown'
    && /합치면 ×26 필요, 가방 10 → 합쳐서는 16개 모자람/.test(r2.facts) && !/×53/.test(r2.facts),
    'WF11b top-goal exclusion (unknown+4): CopperBar top node state=unknown excluded from combined 4-piece need (×26)', r2.facts);

  // 3) unknown + 1 use (with active furnace stock): CopperBar 27 + CopperHelm 1 (6) -> top state 'unknown', no combined line (ns=1 < 2)
  const wfActiveSmelt = WF({ smelt: { stations: [{ key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 2, out_item: '', out_now: 0, left_s: 8, done_est: false, stalled: false }] } });
  const r3 = runRetrieve(mkRep({ CopperBar: 2 }, ['smelt CopperBar 27 station:Furnace@3,0 mode=put', 'craft CopperHelm 1 station:CopperAnvil@4,1'], { places: ['station:CopperAnvil@4,1 제작대, 4칸'] }), closedBar, wfActiveSmelt);
  ok(topState(r3.R, 'CopperBar') === 'unknown'
    && !/같은 재료가 여러 줄에 있음/.test(r3.facts) && !/×33/.test(r3.facts),
    'WF11c top-goal exclusion (unknown+1): CopperBar top node state=unknown excluded so 1 material use emits no combined line', r3.facts);

  // 4) met top goal (open host order CopperBar 5 met by bag 10) + 4 pieces (26) -> top state 'met', ×26 (not ×31)
  const metOrder = { id: 7, state: '받음', text: '구리 주괴 5개 만들어줘' };
  const r4 = runRetrieve(mkRep({ CopperBar: 10 }, FULL, { host_order: metOrder }), openAll, WF(), [{ id: 7, state: '받음', text: metOrder.text, goal: { do: 'craft', item: 'CopperBar', count: 5 } }]);
  ok(topState(r4.R, 'CopperBar') === 'met'
    && /합치면 ×26 필요, 가방 10 → 합쳐서는 16개 모자람/.test(r4.facts) && !/×31/.test(r4.facts),
    'WF11d top-goal exclusion (met+4): CopperBar top node state=met excluded from combined 4-piece need (×26)', r4.facts);

  // 5) chest top goal (open host order CopperBar 5 met by bag 2 + chest 4) + 4 pieces (26) -> top state 'chest', ×26 (not ×31)
  const chestOrder = { id: 8, state: '받음', text: '구리 주괴 5개 만들어줘' };
  const r5 = runRetrieve(mkRep({ CopperBar: 2 }, FULL, { host_order: chestOrder, chests: ['InventoryChest (1,1), 2칸, 든 것 CopperBar 4'] }), openAll, WF(), [{ id: 8, state: '받음', text: chestOrder.text, goal: { do: 'craft', item: 'CopperBar', count: 5 } }]);
  ok(topState(r5.R, 'CopperBar') === 'chest'
    && /합치면 ×26 필요, 가방 2, 상자 합 4 → 합쳐서는 20개 모자람/.test(r5.facts) && !/×31/.test(r5.facts),
    'WF11e top-goal exclusion (chest+4): CopperBar top node state=chest excluded from combined 4-piece need (×26)', r5.facts);

  // 6) no top goal + 2 material uses (Wood 4 + 5 = 9) -> ×9
  const r6 = runRetrieve(mkRep({ Wood: 6 }, ['craft WoodMiningPick 1', 'craft InventoryChest 1']), openAll, WF());
  ok(topState(r6.R, 'Wood') === null
    && /합치면 ×9 필요, 가방 6 → 합쳐서는 3개 모자람/.test(r6.facts),
    'WF11f top-goal exclusion (no-top+2): Wood with no top node sums both material uses (×9)', r6.facts);

  // 0s (left_s===0 && !done_est) vs done_est:true in factLines
  const wfZeroNotDone = WF({ smelt: { stations: [{ key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 5, out_item: '', out_now: 0, left_s: 0, done_est: false, stalled: false }] } });
  const wfDoneEst = WF({ smelt: { stations: [{ key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 5, out_item: '', out_now: 0, left_s: 0, done_est: true, stalled: false }] } });
  const fZero = runRetrieve(mkRep({ CopperBar: 2 }, ['craft CopperHelm 1 station:CopperAnvil@4,1', 'craft CopperSword 1 station:CopperAnvil@4,1']), openAll, wfZeroNotDone).facts;
  const fDone = runRetrieve(mkRep({ CopperBar: 2 }, ['craft CopperHelm 1 station:CopperAnvil@4,1', 'craft CopperSword 1 station:CopperAnvil@4,1']), openAll, wfDoneEst).facts;
  ok(fZero.includes('제련 중 5(약 0초 뒤)') && !fZero.includes('예상상 다 됨')
    && fDone.includes('제련 중 5(예상상 다 됨)'),
    'WF12 factLines distinguishes left_s===0 && !done_est ("약 0초 뒤") from done_est:true ("예상상 다 됨")', `${fZero} || ${fDone}`);

  // Missing world_facts: combined material line appends ", 제련 시설 몫 모름" and omits "→ 합쳐서는 N개 모자람"
  const fNoWf = runRetrieve(mkRep({ CopperBar: 10 }, FULL), openAll, null).facts;
  ok(fNoWf.includes(', 제련 시설 몫 모름') && !fNoWf.includes('→ 합쳐서는 '),
    'WF12b missing world_facts appends 제련 시설 몫 모름 instead of asserting zero furnace stock', fNoWf);

  // WF13: linkOrderRecords uses body.world_facts v2 experience.recent[] directly with zero report-text fallback
  const lyingExpReport = {
    experience: {
      recent: [
        '방금 follow(호스트) → 호스트가 취소, 20초',
        '방금 maintain:CopperMiningPick×1(LLM) → 막힘(가방에 없음), 12초',
        '방금 smelt:CopperBar×4(LLM) → 완료, 30초',
      ],
    },
  };
  const orderPick = { id: 11, state: '받음', ago_s: 60, text: '구리 곡괭이 1개 수리해 줘' };
  const orderBar = { id: 12, state: '받음', ago_s: 60, text: '구리 주괴 4개 구워 줘' };
  const orderOld = { id: 13, state: '받음', ago_s: 30, text: '구리 주괴 4개 구워 줘' };
  const wfExp = WF({
    experience: {
      recent: [
        { i: 1, kind: 'maintain', item: 'CopperMiningPick', count: 1, ago_s: 50, done: false },
        { i: 2, kind: 'smelt', item: 'CopperBar', count: 4, ago_s: 0, done: true },
        { i: 25, kind: 'smelt', item: 'CopperBar', count: 4, ago_s: 180, done: true },
      ],
    },
  });
  const linked = linkOrderRecords(lyingExpReport, game, [orderPick, orderBar, orderOld], wfExp);
  const noFallback = linkOrderRecords(lyingExpReport, game, [orderPick, orderBar], null);
  const pickHit = linked.find((l) => l.order === 11);
  const barHits = linked.filter((l) => l.order === 12);
  const oldHits = linked.filter((l) => l.order === 13);
  ok(pickHit && pickHit.i === 1 && pickHit.key === 'maintain:CopperMiningPick×1' && pickHit.numHit && pickHit.done === false
    && barHits.some((l) => l.i === 2 && l.key === 'smelt:CopperBar×4' && l.numHit && l.done === true)
    && !barHits.some((l) => l.i === 25)
    && oldHits.length === 1 && oldHits[0].i === 2
    && noFallback.length === 0,
    'WF13 linkOrderRecords matches wire kind maintain:Item, preserves index i=1 / done=false, enforces ago_s <= o.ago_s + 90, and never falls back to report text when !known',
    JSON.stringify({ linked, noFallback }));

  // Non-slim cut (> BIG_CHARS) preserves linked record line at index 25 solely via world_facts experience.recent[]
  const longRecent = Array.from({ length: 70 }, (_, i) => `10분 전 gather:Wood×5(LLM) → 완료, 10초, Dirt에서 #${i}`);
  longRecent[25] = '방금 (구조값 연결 대상 #25)';
  const nonSlimRep = mkRep({}, [], {
    host_order: orderBar,
    experience: { running: null, recent: longRecent, by_goal: [] },
  });
  const selCut = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const cutRes = selCut.select({
    pk: 'w/c', report: nonSlimRep, view: kg.openView(game, { seenId: openAll.map(idOf), heldId: [] }),
    name: 'Claude', goalFacts: goalFrom(nonSlimRep), eventsFacts: eventsFrom(nonSlimRep), vitalsFacts: vitalsFrom(nonSlimRep),
    worldFacts: WF({ experience: { recent: [{ i: 25, kind: 'smelt', item: 'CopperBar', count: 4, ago_s: 20, done: true }] } }),
  });
  const cutNoWf = selCut.select({
    pk: 'w/c', report: nonSlimRep, view: kg.openView(game, { seenId: openAll.map(idOf), heldId: [] }),
    name: 'Claude', goalFacts: goalFrom(nonSlimRep), eventsFacts: eventsFrom(nonSlimRep), vitalsFacts: vitalsFrom(nonSlimRep), worldFacts: null,
  });
  ok(cutRes.report.experience.recent.includes(longRecent[25]) && !cutNoWf.report.experience.recent.includes(longRecent[25]),
    'WF14 non-slim cut keeps index 25 solely via body.world_facts v2 linkOrderRecords and drops it without fallback when world_facts is missing');
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
