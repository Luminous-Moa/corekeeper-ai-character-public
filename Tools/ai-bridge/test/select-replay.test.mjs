// select-replay.test.mjs — A25 (F1-49) verification for Tools/ai-bridge/select-replay.mjs:
//   1. replayNowSec matches select.mjs asOfSec priority (report_unix > body.report_unix > c.now > c.recvAt/1000 > --now > null)
//   2. replaySelectInput feeds stored side facts (top-level or c.body) through readSideBundle identically to live select
//   3. Legacy calls without side facts run cleanly via CLI, emit warnings, stay unknown, and never restore from report text
// Run: node test/select-replay.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { replayNowSec, replaySelectInput } from '../select-replay.mjs';
import { sceneOf } from '../scene-record.mjs';
import { createSelector, asOfSec } from '../select.mjs';
import { findGame } from '../memgraph.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { gearFacts, vitalsFacts, worldFacts, obsFacts, makeOrderReport, makeSideBundle } from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

const { game } = findGame();
if (!game) { console.log('ALL 0 CHECKS OK — WARNING: SKIPPED (no KG data: set KG_DATA)'); process.exit(0); }
const briefTpl = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8');
const briefRaw = briefTpl.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, '');
const id = (n) => +game.byName.get(n).slice(2);
const view = kg.openView(game, { seenId: ['WoodenWorkBench', 'Wood', 'CopperOre'].map(id), heldId: [] });

// ---------------------------------------------------------------- 1. replayNowSec priority (= select.mjs asOfSec)
console.log('1. replayNowSec priority matches select.mjs asOfSec');
{
  ok(replayNowSec({ report_unix: 1700000100, now: 1700000050, recvAt: 1700000000000 }, 1700000001) === 1700000100,
    'positive finite report_unix wins over c.now, c.recvAt, and --now');
  ok(replayNowSec({ report_unix: 0, body: { report_unix: 1700000200 }, now: 1700000050 }, 1700000001) === 1700000200,
    'non-positive top-level report_unix falls through to positive body.report_unix');
  ok(replayNowSec({ report_unix: -5, now: 1700000050, recvAt: 1700000000000 }, 1700000001) === 1700000050,
    'invalid report_unix falls back to c.now');
  ok(replayNowSec({ recvAt: 1700000300000 }, 1700000001) === 1700000300,
    'missing report_unix and c.now falls back to c.recvAt / 1000');
  ok(replayNowSec({}, 1700000400) === 1700000400,
    'falls back to --now when call carries no timestamp');
  ok(replayNowSec({}, null) === null,
    'returns null when no timestamp is available');
  const body = { report_unix: 1700000999 };
  ok(replayNowSec(body, 1700000001) === asOfSec(body, 1700000500000),
    'matches select.mjs asOfSec when report_unix is positive');
  const bodyNoUnix = { recvAt: 1700000500000 };
  ok(replayNowSec(bodyNoUnix, null) === asOfSec(bodyNoUnix, bodyNoUnix.recvAt),
    'matches select.mjs asOfSec when report_unix is absent');
}

// ---------------------------------------------------------------- 2. replaySelectInput + CLI on legacy & modern calls
console.log('2. replaySelectInput and CLI on legacy vs modern calls');
{
  const report = makeOrderReport('@Gemini 구리 작업대 만들어 줘', {
    state: {
      body: { me: { hp: '100/100', hunger: 60, hand: 'WoodMiningPick', tile: '0,0', bag: { Wood: 5 }, gear: '' } },
      world: { chests: ['InventoryChest (3,4) 든 것 CopperBar 10, Wood 20'] },
    },
  }, { orderId: 9, agoS: 2 });
  const sides = makeSideBundle(report, {
    gear_facts: gearFacts({ hand: { item: 'WoodMiningPick', slot: 0, wear: 'usable', broken: false, worn: false }, usable_picks: 1 }),
    vitals_facts: vitalsFacts({ tile: [0, 0] }),
    world_facts: worldFacts({ food: { hunger: 60 } }),
    obs_facts: obsFacts({ suppressed_craft_items: ['CopperBar'] }),
  });

  const selector = createSelector({ game, briefRaw });
  const direct = selector.select({
    report, view, name: 'Gemini', nowSec: 1700000123,
    stock: sides.stock, goalFacts: sides.goal_facts, eventsFacts: sides.events_facts,
    gearFacts: sides.gear_facts, vitalsFacts: sides.vitals_facts, worldFacts: sides.world_facts, obsFacts: sides.obs_facts,
  });

  // Top-level side facts
  const topIn = replaySelectInput({ id: 'c1', report, report_unix: 1700000123, ...sides }, { view, name: 'Gemini', nowFallback: 1700000001 });
  const topSel = selector.select(topIn);
  ok(topIn.nowSec === 1700000123 && topSel.facts === direct.facts && topSel.brief === direct.brief && topSel.varying === direct.varying
    && !topSel.log.stock_warning && !topSel.log.goal_facts_warning && !topSel.log.events_facts_warning
    && !topSel.log.gear_facts_warning && !topSel.log.vitals_facts_warning && !topSel.log.world_facts_warning && !topSel.log.obs_facts_warning,
    'replaySelectInput with top-level side facts matches direct selector.select with 0 warnings');

  // Wrapped under c.body
  const bodyIn = replaySelectInput({ id: 'c2', body: { report, report_unix: 1700000123, ...sides } }, { view, name: 'Gemini', nowFallback: 1700000001 });
  const bodySel = selector.select(bodyIn);
  ok(bodyIn.nowSec === 1700000123 && bodySel.facts === direct.facts && bodySel.brief === direct.brief && bodySel.varying === direct.varying,
    'replaySelectInput with c.body side facts matches direct selector.select identically');

  // Legacy call (no side facts) -> unknown + warnings, never reconstructs chest stock or host order from report text
  const legacyIn = replaySelectInput({ id: 'c0', report }, { view, name: 'Gemini', nowFallback: 1700000001 });
  const legacySel = selector.select(legacyIn);
  ok(legacyIn.nowSec === 1700000001
    && !!legacySel.log.stock_warning && !!legacySel.log.goal_facts_warning && !!legacySel.log.events_facts_warning
    && !!legacySel.log.gear_facts_warning && !!legacySel.log.vitals_facts_warning && !!legacySel.log.world_facts_warning && !!legacySel.log.obs_facts_warning
    && legacySel.facts === '',
    'legacy call without side facts stays unknown with all 7 warnings and never restores stock/goal from report text');

  // CLI end-to-end check with both a legacy call and a modern call
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'select-replay-test-'));
  const callsPath = path.join(T, 'calls.jsonl');
  const outPath = path.join(T, 'out.json');
  const knownPath = path.join(T, 'known.json');
  fs.writeFileSync(knownPath, JSON.stringify({ seenId: ['WoodenWorkBench', 'Wood', 'CopperOre'].map(id), heldId: [] }));
  fs.writeFileSync(callsPath, [
    JSON.stringify({ id: 'legacy1', member: 'Gemini', report_id: 1, rev: 1, report, index: '' }),
    JSON.stringify({ id: 'modern1', member: 'Gemini', report_id: 2, rev: 1, report, index: '', report_unix: 1700000123, ...sides }),
  ].join('\n') + '\n');
  execFileSync(process.execPath, [
    path.join(HERE, '..', 'select-replay.mjs'),
    '--calls', callsPath,
    '--known', knownPath,
    '--out', outPath,
    '--now', '1700000001',
  ], { env: { ...process.env }, stdio: 'pipe' });
  const out = JSON.parse(fs.readFileSync(outPath, 'utf8'));
  const rowLegacy = out.rows.find((r) => r.id === 'legacy1');
  const rowModern = out.rows.find((r) => r.id === 'modern1');
  ok(out.sum.calls === 2 && rowLegacy && rowModern, 'CLI processes both legacy and modern call lines');
  ok(rowLegacy.side_warnings && Object.keys(rowLegacy.side_warnings).length === 7 && rowLegacy.facts === 0,
    `CLI legacy call records all 7 side_warnings and emits 0 reconstructed facts (${JSON.stringify(rowLegacy?.side_warnings)})`);
  ok(!rowModern.side_warnings && rowModern.facts > 0,
    `CLI modern call records 0 side_warnings and emits facts (${rowModern?.facts} lines)`);

  // sceneOf records canRecall independently of recall; replaySelectInput forwards stored canRecall and preserves legacy default
  const scRecorded = sceneOf({
    body: { world: 'w', report_id: 7, goal_rev: 1, report, ...sides },
    recvAt: 1700000123000,
    member: 'gemini',
    name: 'Gemini',
    ctx: null,
    joinEnd: false,
    memTime: true,
    memoryIndex: true,
    select: { on: true, error: undefined, switches: { cut: true, facts: true, brief: true }, recall: true, canRecall: false, hostName: '', log: null },
    blocks: { index: 'idx', pf: '', front: '', lastjoin: '', failCarried: '', searchNote: '', lasting: '', resultChain: '' },
    out: { brief: 'b', turn: 't', sys_hash: 'h' },
  }, { commit: null });
  const scLegacy = sceneOf({
    body: { world: 'w', report_id: 8, goal_rev: 1, report, ...sides },
    recvAt: 1700000123000,
    member: 'gemini',
    name: 'Gemini',
    ctx: null,
    joinEnd: false,
    memTime: true,
    memoryIndex: true,
    select: { on: true, error: undefined, switches: { cut: true, facts: true, brief: true }, recall: true, hostName: '', log: null },
    blocks: { index: 'idx', pf: '', front: '', lastjoin: '', failCarried: '', searchNote: '', lasting: '', resultChain: '' },
    out: { brief: 'b', turn: 't', sys_hash: 'h' },
  }, { commit: null });
  const replayFromScene = replaySelectInput(scRecorded, { view, name: 'Gemini', nowFallback: 1700000001 });
  const replayWithoutCanRecall = replaySelectInput({ id: 'old', report, ...sides }, { view, name: 'Gemini', nowFallback: 1700000001 });
  ok(scRecorded.select_in.recall === true && scRecorded.select_in.canRecall === false
    && scLegacy.select_in.canRecall === true
    && replayFromScene.canRecall === false
    && !('canRecall' in replayWithoutCanRecall),
    'sceneOf records canRecall distinct from recall and replaySelectInput forwards it while preserving legacy default');

  try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* ignore */ }
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
