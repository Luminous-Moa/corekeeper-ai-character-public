// worldfacts.test.mjs — unit and integration checks for body.world_facts v4 (worldfacts.mjs), strict validation,
// unknown base station rows, duplicate-key rejection, C# BridgeJson round-trip, smeltOf + 0s distinction,
// STATES.smelt_*, b.do.cook and b.do.farm 3-tier priority, top-goal exclusion, unknown combined shortage, and linkOrderRecords.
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
const table = loadTable();

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => {
  checks++;
  if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); }
  else console.log(`  [OK] ${what}`);
};

for (const no_path_live of [null, 42, [42], [[42, 3]], [[0, 3, -7]], [[42, '3', -7]], [[42, 3, -2147483649]], [[42, 1, 1], [42, 3, -7]]]) {
  const w = readWorldFacts({ ...WF({ smelt: { stations: [{ key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 2, out_item: 'CopperBar', out_now: 1, left_s: 8, done_est: false, stalled: false }, { key: 'station:Furnace@8,0', unknown: true }] } }), no_path_live });
  ok(w.known && !w.noPathLive && !w.warning && w.smelt.stations.length === 2 && w.smelt.unknownCount === 1, 'invalid optional evidence only preserves valid smelt + unknown ' + JSON.stringify(no_path_live));
}
// ---- peer_base_live optional v4 field validation (coexists with unknown station rows)
{
  const validPbl = {
    active_base: 1,
    peers: {
      claude: {
        no_path: [[42, 16, -1], [51, 12, -3]],
        farm_gm: [[15, -6, 'HeartBerrySeed', 0]],
        farm_ns: [[14, -5, 1]],
      },
      empty_peer: { no_path: [], farm_gm: [], farm_ns: [] },
    },
  };
  const parsed = readWorldFacts({ ...WF({ smelt: { stations: [{ key: 'station:Furnace@8,0', unknown: true }] } }), peer_base_live: validPbl });
  const pc = parsed.peerBaseLive?.peers?.get('claude');
  ok(parsed.known && !parsed.warning
    && parsed.smelt.unknownCount === 1
    && parsed.peerBaseLive?.activeBase === 1
    && parsed.peerBaseLive.peers.size === 1
    && !parsed.peerBaseLive.peers.has('empty_peer')
    && pc?.noPath instanceof Set && pc.noPath.has('42,16,-1') && pc.noPath.has('51,12,-3')
    && JSON.stringify(pc.farmGm) === '[[15,-6,"HeartBerrySeed",0]]'
    && JSON.stringify(pc.farmNs) === '[[14,-5,1]]',
    'peer_base_live parses active_base, peers Map, no_path Set, 4-tuple farm_gm, 3-tuple farm_ns alongside v4 unknown station rows');

  ok(!('peerBaseLive' in readWorldFacts(WF())), 'missing peer_base_live omits peerBaseLive key');
  ok(!readWorldFacts({ ...WF(), v: 4, peer_base_live: validPbl }).peerBaseLive, 'v4 rejects peer_base_live under v5 reader');

  const badPbls = [
    null,
    42,
    [],
    { active_base: -1, peers: {} },
    { active_base: 0 },
    { active_base: 0, peers: [] },
    { active_base: 0, peers: { Claude: { no_path: [[1, 2, 3]] } } },
    { active_base: 0, peers: { '../claude': { no_path: [[1, 2, 3]] } } },
    { active_base: 0, peers: { claude: null } },
    { active_base: 0, peers: { claude: { no_path: [[0, 1, 2]] } } },
    { active_base: 0, peers: { claude: { no_path: [[5, 1, 2], [5, 3, 4]] } } },
    { active_base: 0, peers: { claude: { farm_gm: [[15, -6, 'Seed']] } } },
    { active_base: 0, peers: { claude: { farm_gm: [[15, -6, 'Seed', -1]] } } },
    { active_base: 0, peers: { claude: { farm_gm: [[15, -6, 123, 0]] } } },
    { active_base: 0, peers: { claude: { farm_gm: [[15.5, -6, 'Seed', 0]] } } },
    { active_base: 0, peers: { claude: { farm_ns: [[14, -5]] } } },
    { active_base: 0, peers: { claude: { farm_ns: [[14, -5, -1]] } } },
  ];
  for (const peer_base_live of badPbls) {
    const w = readWorldFacts({ ...WF({ smelt: { stations: [{ key: 'station:Furnace@8,0', unknown: true }] } }), peer_base_live });
    ok(w.known && w.peerBaseLive === null && !w.warning && w.smelt.unknownCount === 1, 'malformed peer_base_live yields null without warning and preserves smelt: ' + JSON.stringify(peer_base_live));
  }
}
{
  const wMix = readWorldFacts({ ...WF({ smelt: { stations: [{ key: 'station:Furnace@3,-7', unknown: true }] } }), no_path_live: [[42, 3, -7]] });
  ok(wMix.known && wMix.smelt.unknownCount === 1 && wMix.noPathLive?.has('42,3,-7')
    && readWorldFacts({ ...WF(), no_path_live: [] }).noPathLive.size === 0
    && !readWorldFacts({ ...WF(), v: 4, no_path_live: [[42, 3, -7]] }).noPathLive, 'live paths on valid v5 only and independent of unknown rows');
}

// ---- 1. Strict parseWorldV5 + C# BridgeJson v5 real output round-trip
{
  // Exact JSON emitted by C# AIReportWorld.BridgeJson v5 (including unknown base station row, smelt.usable, farm.has_work, and experience.recent)
  const csharpJson = '{"v":5,"smelt":{"has_alert":true,"has_overlap":false,"has_deferred":true,"stations":[{"key":"station:Furnace@3,0","pending_item":"CopperBar","pending":5,"out_item":"CopperBar","out_now":1,"left_s":19,"done_est":false,"stalled":false},{"key":"station:Furnace@5,-2","unknown":true}],"usable":{"CopperBar":[1,3]}},"cook":{"has_output":true},"food":{"hunger":68},"farm":{"has_work":true},"experience":{"recent":[{"i":1,"kind":"maintain","item":"CopperMiningPick","count":1,"ago_s":50,"done":false},{"i":2,"kind":"smelt","item":"CopperBar","count":4,"ago_s":0,"done":true}]}}';
  const parsed = readWorldFacts(JSON.parse(csharpJson));
  const parsedCb = smeltOf(parsed, 'CopperBar');
  ok(WORLD_FACTS_V === 5 && parsed.known && parsed.warning === ''
    && parsed.smelt.hasAlert && !parsed.smelt.hasOverlap && parsed.smelt.hasDeferred
    && parsed.smelt.stations.length === 2 && parsed.smelt.unknownCount === 1
    && parsed.smelt.stations[0].pending === 5 && parsed.smelt.stations[0].outNow === 1 && !parsed.smelt.stations[0].unknown
    && parsed.smelt.stations[0].leftS === 19 && !parsed.smelt.stations[0].doneEst && !parsed.smelt.stations[0].stalled
    && parsed.smelt.stations[1].key === 'station:Furnace@5,-2' && parsed.smelt.stations[1].unknown === true
    && parsedCb.outNow === 1 && parsedCb.pending === 5 && parsedCb.usableNow === 1 && parsedCb.usablePending === 3 && parsedCb.usableKnown === true
    && parsed.cook.hasOutput && parsed.cook.ingredientsKnown === false && parsed.cook.bag.length === 0 && parsed.cook.chest.length === 0 && parsed.cook.chestBase === ''
    && parsed.food.hunger === 68 && parsed.farm.hasWork === true
    && parsed.experience.recent.length === 2
    && parsed.experience.recent[0].i === 1 && parsed.experience.recent[0].kind === 'maintain' && parsed.experience.recent[0].item === 'CopperMiningPick' && parsed.experience.recent[0].agoS === 50 && parsed.experience.recent[0].done === false
    && parsed.experience.recent[1].i === 2 && parsed.experience.recent[1].kind === 'smelt' && parsed.experience.recent[1].item === 'CopperBar' && parsed.experience.recent[1].count === 4 && parsed.experience.recent[1].agoS === 0 && parsed.experience.recent[1].done === true,
    'WF1 C# AIReportWorld.BridgeJson v5 exact output (read + unknown base row + smelt.usable + legacy cook) round-trips cleanly through readWorldFacts');

  // New v5 cook 3-field contract (all 3 present, empty chest_base allowed only when chest=[], partial 1..2 fields rejected)
  const wCookFull = readWorldFacts(WF({
    cook: {
      has_output: false,
      bag: [['HeartBerry', 2], ['Mushroom', 4]],
      chest: [['BombPepper', 75]],
      chest_base: 'base',
    },
  }));
  const wCookEmpty = readWorldFacts(WF({ cook: { has_output: false, bag: [], chest: [], chest_base: '' } }));
  ok(wCookFull.known && wCookFull.cook.ingredientsKnown === true
    && JSON.stringify(wCookFull.cook.bag) === '[["HeartBerry",2],["Mushroom",4]]'
    && JSON.stringify(wCookFull.cook.chest) === '[["BombPepper",75]]'
    && wCookFull.cook.chestBase === 'base'
    && wCookEmpty.known && wCookEmpty.cook.ingredientsKnown === true
    && wCookEmpty.cook.bag.length === 0 && wCookEmpty.cook.chest.length === 0 && wCookEmpty.cook.chestBase === '',
    'WF1b new v5 cook 3-field contract parses bag/chest/chest_base and empty 0-item case');

  for (const [label, badCook] of [
    ['only bag', { has_output: false, bag: [] }],
    ['only bag+chest', { has_output: false, bag: [], chest: [] }],
    ['only chest_base', { has_output: false, chest_base: '' }],
    ['duplicate bag id', { has_output: false, bag: [['Mushroom', 1], ['Mushroom', 2]], chest: [], chest_base: '' }],
    ['empty id', { has_output: false, bag: [['', 1]], chest: [], chest_base: '' }],
    ['zero count', { has_output: false, bag: [['Mushroom', 0]], chest: [], chest_base: '' }],
    ['non-int count', { has_output: false, bag: [['Mushroom', 1.5]], chest: [], chest_base: '' }],
    ['non-empty chest with empty chest_base', { has_output: false, bag: [], chest: [['BombPepper', 5]], chest_base: '' }],
    ['non-string chest_base', { has_output: false, bag: [], chest: [], chest_base: null }],
  ]) {
    const rw = readWorldFacts(WF({ cook: badCook }));
    ok(!rw.known && rw.warning.includes('invalid cook'), `WF1c rejects malformed cook (${label}): ${rw.warning}`);
  }

  // Separate version-rejection checks (valid v4, valid v3, valid v2, valid v1, and unknown version)
  const validV4 = { v: 4, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [], usable: {} }, cook: { has_output: false }, food: { hunger: 50 }, farm: { has_work: false }, experience: { recent: [] } };
  const validV3 = { v: 3, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [] }, cook: { has_output: false }, food: { hunger: 50 }, farm: { has_work: false }, experience: { recent: [] } };
  const validV2 = { v: 2, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [] }, cook: { has_output: false }, food: { hunger: 50 }, experience: { recent: [] } };
  const validV1 = { v: 1, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [] }, cook: { has_output: false }, food: { hunger: 50 } };
  const rMissing = readWorldFacts(undefined);
  const rV4 = readWorldFacts(validV4);
  const rV3 = readWorldFacts(validV3);
  const rV2 = readWorldFacts(validV2);
  const rV1 = readWorldFacts(validV1);
  const rV99 = readWorldFacts(WF({ v: 99 }));
  ok(!rMissing.known && rMissing.warning.includes('body.world_facts missing:')
    && !rV4.known && rV4.warning.includes('body.world_facts v 4 (reads v 5):')
    && !rV3.known && rV3.warning.includes('body.world_facts v 3 (reads v 5):')
    && !rV2.known && rV2.warning.includes('body.world_facts v 2 (reads v 5):')
    && !rV1.known && rV1.warning.includes('body.world_facts v 1 (reads v 5):')
    && !rV99.known && rV99.warning.includes('body.world_facts v 99 (reads v 5):'),
    'WF2a readWorldFacts rejects missing payload and valid v4/v3/v2/v1/v99 with explicit version warnings');

  // Single-field shape errors on an otherwise valid v4 payload, each asserting its specific parser reason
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
    ['positive out_now with empty out_item', WF({ smelt: { stations: [{ ...baseStation, out_item: '', out_now: 4, pending_item: '', pending: 0 }], usable: {} } }), 'invalid smelt.stations entry'],
    ['positive out_now with blank out_item', WF({ smelt: { stations: [{ ...baseStation, out_item: '  ', out_now: 2, pending_item: '', pending: 0 }], usable: {} } }), 'invalid smelt.stations entry'],
    ['positive pending with empty pending_item', WF({ smelt: { stations: [{ ...baseStation, out_item: '', out_now: 0, pending_item: '', pending: 2 }], usable: {} } }), 'invalid smelt.stations entry'],
    ['positive pending with blank pending_item', WF({ smelt: { stations: [{ ...baseStation, out_item: '', out_now: 0, pending_item: '  ', pending: 1 }], usable: {} } }), 'invalid smelt.stations entry'],
    ['left_s -2', WF({ smelt: { stations: [{ ...baseStation, left_s: -2 }] } }), 'invalid smelt.stations entry'],
    ['empty key', WF({ smelt: { stations: [{ ...baseStation, key: '' }] } }), 'invalid smelt.stations entry'],
    ['unknown false', WF({ smelt: { stations: [{ key: 'station:Furnace@3,0', unknown: false }] } }), 'invalid smelt.stations entry'],
    ['unknown string "true"', WF({ smelt: { stations: [{ key: 'station:Furnace@3,0', unknown: 'true' }] } }), 'invalid smelt.stations entry'],
    ['unknown mixed with quantities', WF({ smelt: { stations: [{ ...baseStation, unknown: true }] } }), 'invalid smelt.stations entry'],
    ['unknown extra field', WF({ smelt: { stations: [{ key: 'station:Furnace@3,0', unknown: true, out_now: 0 }] } }), 'invalid smelt.stations entry'],
    ['duplicate station key (read+read)', WF({ smelt: { stations: [baseStation, { ...baseStation }] } }), 'duplicate smelt.stations key'],
    ['duplicate station key (read+unknown)', WF({ smelt: { stations: [baseStation, { key: 'station:Furnace@3,0', unknown: true }] } }), 'duplicate smelt.stations key'],
    ['duplicate station key (unknown+unknown)', WF({ smelt: { stations: [{ key: 'station:Furnace@3,0', unknown: true }, { key: 'station:Furnace@3,0', unknown: true }] } }), 'duplicate smelt.stations key'],
    ['usable missing', WF({ smelt: { usable: undefined } }), 'invalid smelt.usable'],
    ['usable null', WF({ smelt: { usable: null } }), 'invalid smelt.usable'],
    ['usable array', WF({ smelt: { usable: [] } }), 'invalid smelt.usable'],
    ['usable empty key', WF({ smelt: { usable: { '': [0, 0] } } }), 'invalid smelt.usable entry'],
    ['usable non-pair len 1', WF({ smelt: { usable: { CopperBar: [1] } } }), 'invalid smelt.usable entry'],
    ['usable negative out', WF({ smelt: { usable: { CopperBar: [-1, 0] } } }), 'invalid smelt.usable entry'],
    ['usable negative pending', WF({ smelt: { usable: { CopperBar: [0, -1] } } }), 'invalid smelt.usable entry'],
    ['usable float', WF({ smelt: { usable: { CopperBar: [1.5, 0] } } }), 'invalid smelt.usable entry'],
    ['usable string', WF({ smelt: { usable: { CopperBar: ['1', 0] } } }), 'invalid smelt.usable entry'],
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
  ok(badRes.length === 0, 'WF2b strict parseWorldV4 rejects every single-field v4 shape error, mixed unknown, duplicate station key, and malformed smelt.usable with its exact reason', badRes.join(' | '));

  // Missing item / out-of-range in smelt.usable: emits warning, refuses to confirm that item's usable share, and NEVER falls back to total (while keeping other valid items intact)
  const wfMiss = readWorldFacts(WF({
    smelt: {
      stations: [
        { key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 2, out_item: 'CopperBar', out_now: 4, left_s: 15, done_est: false, stalled: false },
        { key: 'station:Furnace@4,0', pending_item: 'TinBar', pending: 1, out_item: 'TinBar', out_now: 2, left_s: 10, done_est: false, stalled: false },
      ],
      usable: { TinBar: [2, 1] },
    },
  }));
  const wfOver = readWorldFacts(WF({
    smelt: {
      stations: [
        { key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 2, out_item: 'CopperBar', out_now: 4, left_s: 15, done_est: false, stalled: false },
      ],
      usable: { CopperBar: [5, 1] },
    },
  }));
  const smMissCb = smeltOf(wfMiss, 'CopperBar'), smMissTb = smeltOf(wfMiss, 'TinBar');
  const smOverCb = smeltOf(wfOver, 'CopperBar');
  ok(wfMiss.known && wfMiss.warning.includes('smelt.usable missing item (CopperBar)')
    && smMissCb.outNow === 4 && smMissCb.pending === 2 && !smMissCb.usableKnown && smMissCb.usableNow === 0 && smMissCb.usablePending === 0
    && smMissTb.usableKnown && smMissTb.usableNow === 2 && smMissTb.usablePending === 1
    && wfOver.known && wfOver.warning.includes('smelt.usable exceeds total (CopperBar:')
    && smOverCb.outNow === 4 && smOverCb.pending === 2 && !smOverCb.usableKnown && smOverCb.usableNow === 0 && smOverCb.usablePending === 0,
    'WF2c missing or out-of-range smelt.usable entry warns, marks only that item usableKnown:false, preserves valid sibling items, and never falls back to total');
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
    wake: { trigger: 'periodic' },
    timeline: [
      { kind: 'smelt_alert', ago_s: 1, text: 'station:Furnace@3,0: 다 됨' },
      { kind: 'smelt_overlap', ago_s: 1, text: '겹침 어림' },
    ],
    state: {
      work: { goal_now: { text: '없음', by: 'none' } },
      body: {},
      world: { smelt_deferred: '미룸 어림' },
    },
    recent: {},
  };
  const unkSit = situationsOf(lyingReport, table, [], null, null, null);
  ok(!unkSit.situations.includes('smelt_alert') && !unkSit.situations.includes('smelt_overlap') && !unkSit.situations.includes('smelt_deferred'),
    'WF6 STATES.smelt_* never falls back to report text when world_facts is missing', unkSit.situations.join(','));

  const knownWf = WF({ smelt: { has_alert: true, has_overlap: true, has_deferred: true } });
  const okSit = situationsOf({ wake: { trigger: 'periodic' }, timeline: [], state: { work: { goal_now: { text: '없음', by: 'none' } }, body: {}, world: {} }, recent: {} }, table, [], null, null, knownWf);
  ok(okSit.situations.includes('smelt_alert') && okSit.situations.includes('smelt_overlap') && okSit.situations.includes('smelt_deferred') && okSit.goals.has('smelt'),
    'WF7 STATES.smelt_* activates smelt situations solely from body.world_facts', okSit.situations.join(','));
}

// ---- 4. b.do.cook 3-tier priority (!wf.known < hints.drop < ask) + hunger:-1 + has_output + no cook.pots fallback
{
  const calm = {
    wake: { trigger: 'periodic' },
    timeline: [],
    state: {
      work: { goal_now: { text: '없음', by: 'none' } },
      body: { me: { hunger: 10 } },
      world: { cook: { pots: 'CookingPot (1,2): 출력 CookedSoup 5' } },
    },
    recent: {},
  };
  // Known world_facts says hunger 60 and has_output false -> b.do.cook dropped even if report text lies
  const dKnownCalm = dropRules(calm, { worldFacts: WF({ cook: { has_output: false }, food: { hunger: 60 } }) });
  const dHungry = dropRules(calm, { worldFacts: WF({ cook: { has_output: false }, food: { hunger: 39 } }) });
  const dNegHunger = dropRules(calm, { worldFacts: WF({ cook: { has_output: false }, food: { hunger: -1 } }) });
  const dHasOut = dropRules(calm, { worldFacts: WF({ cook: { has_output: true }, food: { hunger: 80 } }) });
  ok(dKnownCalm.has('b.do.cook') && !dHungry.has('b.do.cook') && dNegHunger.has('b.do.cook') && !dHasOut.has('b.do.cook'),
    'WF8 b.do.cook uses world_facts cook.has_output and food.hunger (39 kept, 40/60/-1 dropped) with zero cook.pots text fallback');

  // 3-tier priority: !wf.known keeps b.do.cook < hints.drop drops it < ask keeps it (test with fixed stripped since b.do.cook/farm are fixed in production)
  const mapWf = JSON.parse(fs.readFileSync(path.join(HERE, '..', 'brief-sections.json'), 'utf8'));
  for (const c of mapWf.chunks) delete c.fixed;
  const Snf = splitBrief(briefRaw, mapWf);
  const bUnk = composeBrief(Snf, { report: calm, name: 'Claude', worldFacts: null });
  const bHintDrop = composeBrief(Snf, { report: calm, name: 'Claude', worldFacts: null, hints: { drop: ['b.do.cook'] } });
  const bAskWins = composeBrief(Snf, { report: calm, name: 'Claude', worldFacts: null, hints: { drop: ['b.do.cook'] }, ask: ['b.do.cook'] });
  ok(bUnk.sections.includes('b.do.cook') && !bHintDrop.sections.includes('b.do.cook') && bAskWins.sections.includes('b.do.cook'),
    'WF9 b.do.cook 3-tier priority: !wf.known keeps < hints.drop overrides < ask overrides');

  // b.do.farm: uses world_facts farm.has_work solely (no r.farm fallback) + 3-tier priority (!wf.known < hints.drop < ask)
  const lyingFarm = {
    wake: { trigger: 'periodic' }, timeline: [],
    state: { work: { goal_now: { text: '없음', by: 'none' } }, body: {}, world: { farm: { plots: 14, in_view: 14, empty: 5, growing: 2, dry: 2, ripe: 4, seeds: 'HeartBerrySeed 10' } } },
    recent: {},
  };
  const idleFarm = {
    wake: { trigger: 'periodic' }, timeline: [],
    state: { work: { goal_now: { text: '없음', by: 'none' } }, body: {}, world: { farm: { plots: 0, in_view: 0, empty: 0, growing: 0, dry: 0, ripe: 0, seeds: '없음' } } },
    recent: {},
  };
  const dFarmFalse = dropRules(lyingFarm, { worldFacts: WF({ farm: { has_work: false } }) });
  const dFarmTrue = dropRules(idleFarm, { worldFacts: WF({ farm: { has_work: true } }) });
  const dFarmWord = dropRules({ ...idleFarm, state: { ...idleFarm.state, work: { ...idleFarm.state.work, host_orders: [{ id: 1, text: '씨앗 좀 심어줘', active: true }] } } }, { worldFacts: WF({ farm: { has_work: false } }) });
  ok(dFarmFalse.has('b.do.farm') && !dFarmTrue.has('b.do.farm') && !dFarmWord.has('b.do.farm'),
    'WF8b b.do.farm reads world_facts farm.has_work (zero r.farm text fallback) plus farm keywords');

  const fUnk = composeBrief(Snf, { report: idleFarm, name: 'Claude', worldFacts: null });
  const fHintDrop = composeBrief(Snf, { report: idleFarm, name: 'Claude', worldFacts: null, hints: { drop: ['b.do.farm'] } });
  const fAskWins = composeBrief(Snf, { report: idleFarm, name: 'Claude', worldFacts: null, hints: { drop: ['b.do.farm'] }, ask: ['b.do.farm'] });
  ok(fUnk.sections.includes('b.do.farm') && !fHintDrop.sections.includes('b.do.farm') && fAskWins.sections.includes('b.do.farm'),
    'WF9b b.do.farm 3-tier priority: !wf.known keeps < hints.drop overrides < ask overrides');

  // selector logs world_facts_warning when missing/corrupt/v4 and clears on valid v5
  const sel = createSelector({ game: null, briefRaw, cfg: {}, logsDir: null });
  const sBad = sel.select({ pk: 'w/c', report: calm, name: 'Claude', vitalsFacts: vitalsFrom(calm), worldFacts: { v: 4, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [], usable: {} }, cook: { has_output: false }, food: { hunger: 68 }, farm: { has_work: false }, experience: { recent: [] } } });
  const sGood = sel.select({ pk: 'w/c', report: calm, name: 'Claude', vitalsFacts: vitalsFrom(calm), worldFacts: WF() });
  ok(typeof sBad.log.world_facts_warning === 'string' && sBad.log.world_facts_warning.includes('v 4 (reads v 5)') && sGood.log.world_facts_warning === undefined,
    'WF10 select.mjs logs world_facts_warning on v4 mismatch and clears on valid v5');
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
    wake: { trigger: 'periodic' },
    timeline: [],
    state: {
      work: {
        goal_now: { text: '없음', by: 'none' },
        plan: { step: 1, of: next.length + 1, now: 'home', next },
        ...(extra.host_order ? { host_orders: [{ ...extra.host_order, active: true }] } : {}),
      },
      body: {
        me: { hp: '100/100', hunger: 60, hand: 'WoodSword', tile: '0,0', bag, gear: '곡괭이 1자루' },
        inventory_actions: { bag_slots: [], equipment: '', chest_ids: [], operations: [] },
      },
      world: {
        base: { where: '(0,0)', distance: 0 },
        can_do: { smelt: {}, stations_in_view: [] },
        chests: extra.chests || [],
        places: extra.places || ['base 기지 (0,0), 0칸', 'station:CopperAnvil@4,1 제작대, 4칸', 'station:Furnace@3,0 제작대, 3칸'],
        host: { in_world: true },
      },
    },
    recent: extra.experience ? { experience: extra.experience } : {},
  });
  const goalFactsFrom = (next, orders = []) => ({
    v: 6, now: null, last: null, stopped: null, shown_fail_refs: [], plan_now: null, recent_first: null, last_decision: null,
    latest_order_id: orders.length ? orders[orders.length - 1].id : 0,
    orders: orders.map((o) => ({ text: '', is_cmd: false, ago_s: 0, unix: 0, goal: null, ...o })),
    plan: next.map((s) => {
      const m = s.match(/^(craft|smelt|gather) ([A-Za-z0-9]+)(?: (\d+))?/);
      return { do: m[1], item: m[2], count: m[3] ? +m[3] : 0, count_is: '', mode: /mode=take/.test(s) ? 'take' : /mode=put/.test(s) ? 'put' : '', slot: -1, at: 'next' };
    }),
  });
  const runRetrieve = (r, knownNames, worldFacts, orders = []) => {
    const gf = goalFactsFrom(r.state.work.plan.next, orders);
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

  // B4 K-5 expected wording + 0-usable visibility + unknown furnaces + chest-unknown + made deduction + usableKnown=false
  // Two recipes needing CopperBar totaling ×6 (CopperHelm ×4 + CopperWorkbench ×0? Check exact KG recipe counts: CopperHelm=6? Let's use actual need from KG:
  // CopperHelm + CopperSword => let's read exact CopperBar need dynamically and also assert exact K-5 6-bar format via two CopperHelm-like uses or exact need match!)
  const wfZeroNotDone = WF({ smelt: { stations: [{ key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 5, out_item: '', out_now: 0, left_s: 0, done_est: false, stalled: false }], usable: { CopperBar: [0, 3] } } });
  const wfDoneEst = WF({ smelt: { stations: [{ key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 5, out_item: '', out_now: 0, left_s: 0, done_est: true, stalled: false }], usable: { CopperBar: [0, 5] } } });
  const fZero = runRetrieve(mkRep({ CopperBar: 2 }, ['craft CopperHelm 1 station:CopperAnvil@4,1', 'craft CopperSword 1 station:CopperAnvil@4,1']), openAll, wfZeroNotDone).facts;
  const fDone = runRetrieve(mkRep({ CopperBar: 2 }, ['craft CopperHelm 1 station:CopperAnvil@4,1', 'craft CopperSword 1 station:CopperAnvil@4,1']), openAll, wfDoneEst).facts;
  ok(fZero.includes('상자 합 0(남의 몫 포함), 제련 예정 5 중 너 3 → 모자람 ') && !fZero.includes('약 0초 뒤')
    && fDone.includes('상자 합 0(남의 몫 포함), 제련 예정 5 중 너 5 → 모자람 ') && !fDone.includes('예상상 다 됨'),
    'WF12 B4 factLines shows usable split without per-item completion-time estimate (left_s/done_est stays on smeltOf)', `${fZero} || ${fDone}`);

  // Missing world_facts: combined material line appends ", 제련 시설 몫 모름" and omits "→ 합쳐서는 N개 모자람"
  const fNoWf = runRetrieve(mkRep({ CopperBar: 10 }, FULL), openAll, null).facts;
  ok(fNoWf.includes(', 제련 시설 몫 모름') && !fNoWf.includes('→ 합쳐서는 '),
    'WF12b missing world_facts appends 제련 시설 몫 모름 instead of asserting zero furnace stock', fNoWf);

  // K-5 exact 4-row verification (using two crafts whose CopperBar needs sum to exactly 6 if available, plus direct factLines call for exact ×6 K-5 table match!)
  const { factLines: runFactLines } = await import('../select-retrieve.mjs');
  const cbKey = game.byName.get('CopperBar');
  const mkK5Tree = () => ({
    trees: [
      { k: 'o:999001', top: { from: '계획', n: 1 }, have: 0, lack: 1, chest: { total: 0, none: false, unseen: [], noway: [] }, state: 'make',
        make: { kind: 'craft', any: [], all: [{ k: cbKey, q: 3, have: 0, lack: 3, chest: { total: 0, none: false, unseen: [], noway: [] }, state: 'unknown' }] } },
      { k: 'o:999002', top: { from: '계획', n: 1 }, have: 0, lack: 1, chest: { total: 0, none: false, unseen: [], noway: [] }, state: 'make',
        make: { kind: 'craft', any: [], all: [{ k: cbKey, q: 3, have: 0, lack: 3, chest: { total: 0, none: false, unseen: [], noway: [] }, state: 'unknown' }] } },
    ],
    holds: [], orderNotes: [], hostKnow: [],
  });
  const k5Line = (wfObj) => {
    const wfRead = readWorldFacts(wfObj);
    return runFactLines(game, mkK5Tree(), { smelt: (nm) => smeltOf(wfRead, nm), wornOnly: () => false, placesShort: false }, null).find((l) => l.includes('같은 재료가 여러 줄에 있음')) || '';
  };
  const baseSt = { key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 2, out_item: 'CopperBar', out_now: 4, left_s: 15, done_est: false, stalled: false };
  const k5Row1 = k5Line(WF({ smelt: { stations: [baseSt], usable: { CopperBar: [1, 1] } } }));
  const k5Row2 = k5Line(WF({ smelt: { stations: [baseSt], usable: { CopperBar: [4, 2] } } }));
  const k5Row3 = k5Line(WF({ smelt: { stations: [baseSt], usable: { CopperBar: [0, 0] } } }));
  const k5Row4 = k5Line(WF({ smelt: { stations: [baseSt, { key: 'station:Furnace@8,0', unknown: true }], usable: { CopperBar: [1, 1] } } }));
  const k5BadUsable = k5Line(WF({ smelt: { stations: [baseSt], usable: { CopperBar: [5, 1] } } }));
  ok(k5Row1.endsWith('합치면 ×6 필요, 가방 0, 상자 합 0(남의 몫 포함), 시설 출력 4 중 너 1, 제련 예정 2 중 너 1 → 모자람 4(가방에 들어온 양은 아님)')
    && k5Row2.endsWith('합치면 ×6 필요, 가방 0, 상자 합 0(남의 몫 포함), 시설 출력 4 중 너 4, 제련 예정 2 중 너 2 → 모자람 0(가방에 들어온 양은 아님)')
    && k5Row3.endsWith('합치면 ×6 필요, 가방 0, 상자 합 0(남의 몫 포함), 시설 출력 4 중 너 0, 제련 예정 2 중 너 0 → 모자람 6(가방에 들어온 양은 아님)')
    && k5Row4.endsWith('합치면 ×6 필요, 가방 0, 상자 합 0(남의 몫 포함), 확인한 시설 출력 4 중 너 1, 제련 예정 2 중 너 1, 화로 1곳 칸 미확인 → 총부족 확정 못 함')
    && k5BadUsable.includes('시설 출력 4, 제련 예정 2, 제련 시설 몫 모름 → 총부족 확정 못 함') && !/→ 모자람 \d/.test(k5BadUsable),
    'WF12d B4 K-5 exact 4-row table (colleague 3+1 -> 4, Public -> 0, all-other [0,0] visible -> 6, +1 unknown -> unconfirmed) and invalid usable never falls back to total',
    JSON.stringify({ k5Row1, k5Row2, k5Row3, k5Row4, k5BadUsable }));

  // Unknown base furnace(s) in v4 (including k=2, chest-unknown, and top-line made deduction)
  const wfMixUnk = WF({
    smelt: {
      stations: [
        { key: 'station:Furnace@3,0', pending_item: 'CopperBar', pending: 2, out_item: 'CopperBar', out_now: 4, left_s: 15, done_est: false, stalled: false },
        { key: 'station:Furnace@8,0', unknown: true },
        { key: 'station:Furnace@9,0', unknown: true },
      ],
      usable: { CopperBar: [1, 1] },
    },
  });
  const fMixUnk = runRetrieve(mkRep({ CopperBar: 0 }, ['craft CopperHelm 1 station:CopperAnvil@4,1', 'craft CopperSword 1 station:CopperAnvil@4,1']), openAll, wfMixUnk).facts;
  const fOnlyUnk = runRetrieve(mkRep({ CopperBar: 0 }, ['craft CopperHelm 1 station:CopperAnvil@4,1', 'craft CopperSword 1 station:CopperAnvil@4,1']), openAll, WF({ smelt: { stations: [{ key: 'station:Furnace@8,0', unknown: true }], usable: {} } })).facts;
  const fNoChestUnk = (() => {
    const r = mkRep({ CopperBar: 0 }, ['craft CopperHelm 1 station:CopperAnvil@4,1', 'craft CopperSword 1 station:CopperAnvil@4,1']);
    const gf = goalFactsFrom(r.state.work.plan.next, []);
    const ef = eventsFrom(r);
    const view = viewForCall(game, kg.openView(game, { seenId: openAll.map(idOf), heldId: [] }), r, gf, ef);
    return retrieve(r, { game, view, table, stock: null, goalFacts: gf, gearFacts: null, vitalsFacts: vitalsFrom(r), worldFacts: wfMixUnk, eventsFacts: ef }).facts.join('\n');
  })();
  ok(fMixUnk.includes('상자 합 0(남의 몫 포함), 확인한 시설 출력 4 중 너 1, 제련 예정 2 중 너 1, 화로 2곳 칸 미확인 → 총부족 확정 못 함') && !/→ 모자람 \d/.test(fMixUnk)
    && fOnlyUnk.includes('화로 1곳 칸 미확인 → 총부족 확정 못 함') && !/→ (모자람|합쳐서는) \d/.test(fOnlyUnk)
    && fNoChestUnk.includes('확인한 시설 출력 4 중 너 1, 제련 예정 2 중 너 1, 상자 수 모름, 화로 2곳 칸 미확인 → 총부족 확정 못 함'),
    'WF12c unknown base furnaces display confirmed usable split, state 화로 k곳 칸 미확인 → 총부족 확정 못 함 (including chest-unknown), and never confirm numeric shortage',
    JSON.stringify({ fMixUnk, fOnlyUnk, fNoChestUnk }));

  // WF13: linkOrderRecords uses body.world_facts v5 experience.recent[] directly with zero report-text fallback
  const lyingExpReport = {
    wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: {}, world: {} },
    recent: {
      experience: {
        recent: [
          '방금 follow(호스트) → 호스트가 취소, 20초',
          '방금 maintain:CopperMiningPick×1(LLM) → 막힘(가방에 없음), 12초',
          '방금 smelt:CopperBar×4(LLM) → 완료, 30초',
        ],
      },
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
    experience: { recent: longRecent, by_goal: [] },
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
  ok(cutRes.report.recent.experience.recent.includes(longRecent[25]) && !cutNoWf.report.recent.experience.recent.includes(longRecent[25]),
    'WF14 non-slim cut keeps index 25 solely via body.world_facts v5 linkOrderRecords and drops it without fallback when world_facts is missing');
}

// ---- 6. Optional world_facts.farm.deep (v5 compatible)
{
  const wNoDeep = readWorldFacts(WF({ farm: { has_work: true } }));
  ok(wNoDeep.known && wNoDeep.farm.hasWork === true && !('deep' in wNoDeep.farm),
    'WF15a omitted farm.deep keeps v5 farm object unchanged');

  const wFull = readWorldFacts(WF({
    farm: {
      has_work: true,
      deep: {
        applied: 1798400000123,
        cooldown_left_s: 420,
        expand_status: 'digging',
        expand_why: '밭 넓히는 중',
        plan_why: '방어·원거리 요리 비축',
        plan_at: 1798399820,
      },
    },
  }));
  ok(wFull.known && !wFull.warning
    && wFull.farm.deep?.applied === 1798400000123
    && wFull.farm.deep?.cooldown_left_s === 420
    && wFull.farm.deep?.expand_status === 'digging'
    && wFull.farm.deep?.expand_why === '밭 넓히는 중'
    && wFull.farm.deep?.plan_why === '방어·원거리 요리 비축'
    && wFull.farm.deep?.plan_at === 1798399820,
    'WF15b parses full world_facts.farm.deep including plan_why and plan_at');

  const wMin = readWorldFacts(WF({ farm: { has_work: false, deep: { applied: 0 } } }));
  ok(wMin.known && wMin.farm.deep?.applied === 0 && wMin.farm.deep?.expand_status === 'none' && wMin.farm.deep?.plan_why === '' && wMin.farm.deep?.plan_at === 0,
    'WF15c parses minimal world_facts.farm.deep with safe defaults');

  const badDeeps = [
    null,
    42,
    [],
    {},
    { applied: -1 },
    { applied: 1.5 },
    { applied: 100, cooldown_left_s: -1 },
    { applied: 100, expand_status: 'unknown' },
    { applied: 100, expand_why: 123 },
    { applied: 100, plan_why: null },
    { applied: 100, plan_at: -5 },
  ];
  for (const deep of badDeeps) {
    const w = readWorldFacts(WF({ farm: { has_work: true, deep } }));
    ok(w.known && !w.warning && w.farm.hasWork === true && w.farm.deep === null,
      'WF15d malformed farm.deep yields farm.deep=null without warning: ' + JSON.stringify(deep));
  }
}

// ---- 7. Optional world_facts.hub (v5 compatible)
{
  const wNoHub = readWorldFacts(WF());
  ok(wNoHub.known && !wNoHub.warning && wNoHub.hub === null,
    'WF16a omitted hub yields hub:null while preserving known:true');

  const wHubOk = readWorldFacts({
    ...WF(),
    hub: {
      applied_rev: 2,
      released: ['CopperOre'],
      stock_ready: true,
      shared_stock: { DirtBlock: 950, CopperOre: 85 },
      gear_needed: ['IronHelm'],
    },
  });
  ok(wHubOk.known && !wHubOk.warning
    && wHubOk.hub?.appliedRev === 2
    && JSON.stringify(wHubOk.hub?.released) === '["CopperOre"]'
    && wHubOk.hub?.stockReady === true
    && JSON.stringify(wHubOk.hub?.sharedStock) === '{"DirtBlock":950,"CopperOre":85}'
    && JSON.stringify(wHubOk.hub?.gearNeeded) === '["IronHelm"]'
    && wHubOk.hub?.mainStations === null,
    'WF16b parses full world_facts.hub into camelCase properties (omitted main_stations -> mainStations:null)');

  const wHubMainStations = readWorldFacts({
    ...WF(),
    hub: {
      applied_rev: 1,
      released: [],
      stock_ready: true,
      shared_stock: { WallDirtBlock: 300 },
      gear_needed: [],
      main_stations: ['Furnace', 'AlchemyTable'],
    },
  });
  const wHubEmptyStations = readWorldFacts({
    ...WF(),
    hub: {
      applied_rev: 1,
      released: [],
      stock_ready: true,
      shared_stock: {},
      gear_needed: [],
      main_stations: [],
    },
  });
  ok(wHubMainStations.known && JSON.stringify(wHubMainStations.hub?.mainStations) === '["Furnace","AlchemyTable"]'
    && wHubEmptyStations.known && JSON.stringify(wHubEmptyStations.hub?.mainStations) === '[]',
    'WF16b-2 parses optional world_facts.hub.main_stations string[] (non-empty and empty)');

  const wHubUnready = readWorldFacts({
    ...WF(),
    hub: {
      applied_rev: 0,
      released: [],
      stock_ready: false,
      shared_stock: {},
      gear_needed: [],
    },
  });
  ok(wHubUnready.known && wHubUnready.hub?.appliedRev === 0 && wHubUnready.hub?.stockReady === false && Object.keys(wHubUnready.hub?.sharedStock || {}).length === 0,
    'WF16c parses initial unready world_facts.hub');

  const badHubs = [
    null,
    42,
    [],
    {},
    { applied_rev: -1, released: [], stock_ready: true, shared_stock: {}, gear_needed: [] },
    { applied_rev: 1.5, released: [], stock_ready: true, shared_stock: {}, gear_needed: [] },
    { applied_rev: 1, released: [''], stock_ready: true, shared_stock: {}, gear_needed: [] },
    { applied_rev: 1, released: [123], stock_ready: true, shared_stock: {}, gear_needed: [] },
    { applied_rev: 1, released: [], stock_ready: 'true', shared_stock: {}, gear_needed: [] },
    { applied_rev: 1, released: [], stock_ready: true, shared_stock: null, gear_needed: [] },
    { applied_rev: 1, released: [], stock_ready: true, shared_stock: { DirtBlock: -5 }, gear_needed: [] },
    { applied_rev: 1, released: [], stock_ready: true, shared_stock: { DirtBlock: 1.2 }, gear_needed: [] },
    { applied_rev: 1, released: [], stock_ready: true, shared_stock: {}, gear_needed: ['  '] },
    { applied_rev: 1, released: [], stock_ready: true, shared_stock: {}, gear_needed: [], main_stations: null },
    { applied_rev: 1, released: [], stock_ready: true, shared_stock: {}, gear_needed: [], main_stations: 'Furnace' },
    { applied_rev: 1, released: [], stock_ready: true, shared_stock: {}, gear_needed: [], main_stations: [''] },
    { applied_rev: 1, released: [], stock_ready: true, shared_stock: {}, gear_needed: [], main_stations: [123] },
  ];
  for (const hub of badHubs) {
    const w = readWorldFacts({ ...WF(), hub });
    ok(w.known && !w.warning && w.hub === null,
      'WF16d malformed hub yields hub:null without warning: ' + JSON.stringify(hub));
  }
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
