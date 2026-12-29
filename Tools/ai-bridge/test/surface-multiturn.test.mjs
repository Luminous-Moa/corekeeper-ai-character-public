import test from 'node:test';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

import {
  createSurfaceMultiturn,
  buildSurfaceSystemBrief,
  stripSurfaceLastingAuthoring,
  canonicalizeReportState,
  diffReportState,
  applyStateDelta,
  renderStateDeltaSection,
  settlePendingDecision,
  MOVE_GOAL_DOS,
  updateMoveTrack,
  renderSurfaceStrategyBlock,
} from '../surface-multiturn.mjs';
import { createLasting } from '../lasting.mjs';
import { createRoleCheck } from '../role-check.mjs';
import { splitBrief } from '../select-brief.mjs';
import { createPlan } from '../plan.mjs';
import { createSelector, readSideBundle } from '../select.mjs';
import { readStock } from '../stock.mjs';
import { createStrategy, tileToCellKey, allowedObjectsOf, freezeStrategyInput, renderStrategyBlock, renderStrategyCompactBlock } from '../strategy.mjs';
import { withQueryGuide, findGame } from '../memory.mjs';
import { createItemNames } from '../item-names.mjs';
import { assemble, applyOneShotStrategy } from '../assemble.mjs';
import { loadTree, rebuildScene } from '../../prompt-compare/rebuild.mjs';
import { resolveCliDir, resolveRuntimeCliDir } from '../llm/home.mjs';
import { readGoalFacts } from '../goalfacts.mjs';
import { createSceneRecord } from '../scene-record.mjs';
import { collectBridgeFiles } from '../../release/pack.mjs';
import { goalFrom } from './goal-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const BRIDGE_DIR = path.resolve(HERE, '..');
const REPORTS_1223_DIR = 'C:/Dev/.head/sessions/코어키퍼-AI-캐릭터/work/2026-12/2026-12-23-3층-구조-흉내시뮬/reports';
const WORLD_ID = 'e9c5e193243d3aa937c9c0b8864e2083';

const briefTpl = fs.readFileSync(path.join(BRIDGE_DIR, 'brief.md'), 'utf8');
const briefRaw = withQueryGuide(briefTpl);

function makeTmpEnv() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'ck-surf-mt-'));
  const aiPlayers = path.join(dir, 'AIPlayers');
  const logsDir = path.join(dir, 'logs');
  const home = path.join(dir, 'home');
  fs.mkdirSync(path.join(aiPlayers, WORLD_ID, 'claude'), { recursive: true });
  fs.mkdirSync(logsDir, { recursive: true });
  fs.mkdirSync(home, { recursive: true });
  return { dir, aiPlayers, logsDir, home, cleanup: () => fs.rmSync(dir, { recursive: true, force: true }) };
}

test('ON fixed system prompt puts full brief + slim + nobrief + multiturn guide with constant hash', () => {
  const raw = briefRaw;
  const split = splitBrief(raw);
  const sys1 = buildSurfaceSystemBrief(split, { name: 'Claude', sw: { cut: true, facts: true } });
  const sys2 = buildSurfaceSystemBrief(split, { name: 'Claude', sw: { cut: true, facts: true } });

  assert.equal(sys1, sys2);
  assert.ok(!sys1.includes('이번 보고에 맞춰 붙인 부분'), 'should not split conditional rules into varying turn header');
  assert.ok(sys1.includes('종류별 상세 사용법은 위 안내문에 있다.'), 'should include nobrief full-guide marker');
  assert.ok(sys1.includes('보고 줄이기(보고에 "wake": {"slim": true}가 있을 때):'), 'should always include slim rules for stable sys_hash');
  assert.ok(sys1.includes('멀티턴 세션 진행 방식:'), 'should include factual multiturn reading guide');
  // Check conditional sections from brief.md (farm, cook, maintain, recover_grave, coop) are all present in fixed system prompt
  assert.ok(sys1.includes('recover_grave'));
  assert.ok(sys1.includes('maintain'));
  assert.ok(sys1.includes('state.world.team.coop'));
});

test('12-23 117 real reports: Turn 1 + cumulative state deltas === exact current canonical state across all 117 turns', (t) => {
  if (!fs.existsSync(REPORTS_1223_DIR)) {
    t.skip('12-23 reports directory not present on this machine');
    return;
  }
  const files = fs.readdirSync(REPORTS_1223_DIR).filter((f) => f.endsWith('.json')).sort();
  assert.equal(files.length, 117);

  const reports = files.map((f) => JSON.parse(fs.readFileSync(path.join(REPORTS_1223_DIR, f), 'utf8')).report);
  let reconstructed = canonicalizeReportState(reports[0], { hostName: 'Luminous' }).canonical;

  let totalDeltaChars = 0;
  const renderedByIdx = new Map();

  for (let i = 1; i < reports.length; i++) {
    const currExt = canonicalizeReportState(reports[i], { hostName: 'Luminous' });
    const delta = diffReportState(reconstructed, currExt);
    const rendered = renderStateDeltaSection(delta);
    totalDeltaChars += rendered.length;
    renderedByIdx.set(i + 1, rendered);

    reconstructed = applyStateDelta(reconstructed, delta);
    assert.deepStrictEqual(
      reconstructed,
      currExt.canonical,
      `Canonical state mismatch after applying delta at report #${i + 1} (${files[i]})`,
    );
  }

  // Key real transitions verified by independent reviewers:
  // #02: per-item chest stock diff instead of 2,900-char line dump, and direct re-observation of IronOre@-235,-59
  const r2 = renderedByIdx.get(2);
  assert.ok(r2.includes('Wood: 1422 → 1412 (-10)'), `expected per-item Wood diff in #2, got:\n${r2}`);
  assert.ok(!r2.includes('AncientCoin 4·AncientGemstone 159'), 'unchanged chest items must not be re-dumped in #2');
  assert.ok(r2.includes('ore:IronOre@-235,-59') && r2.includes('[직접 재관측]'), 'old memory becoming freshly seen must be marked');

  // #59 & #77: grave recovery clears lost_on_down explicitly instead of leaving phantom grave under slim:true
  assert.ok(renderedByIdx.get(59).includes('state.body.lost_on_down: 없어짐(해제됨)'));
  assert.ok(renderedByIdx.get(77).includes('state.body.lost_on_down: 없어짐(해제됨)'));

  // #80: expired avoid zone explicitly cleared
  assert.ok(renderedByIdx.get(80).includes('state.work.avoid: 없어짐(해제됨)'));

  // #81, #82, #83: tidy_ask sent as full current u-number bundle while active, then cleared at #83
  assert.ok(renderedByIdx.get(81).includes('state.body.tidy_ask(이번 보고 번호 기준 전체):'));
  assert.ok(renderedByIdx.get(82).includes('state.body.tidy_ask(이번 보고 번호 기준 전체):'));
  assert.ok(renderedByIdx.get(83).includes('state.body.tidy_ask: 없어짐(해제됨)'));

  const avgFullStateChars = Math.round(reports.slice(1).reduce((s, r) => s + JSON.stringify(r.state).length, 0) / (reports.length - 1));
  const avgDeltaChars = Math.round(totalDeltaChars / (reports.length - 1));
  assert.ok(avgDeltaChars < avgFullStateChars * 0.35 && avgDeltaChars < 4200,
    `expected compact average state delta (<35% of full ${avgFullStateChars} chars), got ${avgDeltaChars}`);
});

test('clean full reset on Opus major goal change (s1 -> s2) and maxContextTokens compaction, while same-goal rev (s1:1 -> s1:2) keeps session', () => {
  const env = makeTmpEnv();
  try {
    const raw = briefRaw;
    const cfg = { surfaceMultiturn: { on: true, members: ['claude'], maxContextTokens: 80000 } };
    const table = { characters: { claude: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low' } } };
    const surface = createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg, table, briefRaw: raw });

    const mkBody = (id) => ({
      member: 'claude',
      world: WORLD_ID,
      report_id: id,
      goal_rev: id,
      report: {
        wake: { trigger: 'periodic', slim: true },
        timeline: id > 1 ? [{ kind: 'my_decision', report: id - 1, ago_s: 10, decision: 'hold', what: 'hold' }] : [],
        state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '190/190', tile: '0,0', bag: {} } }, world: {} },
        recent: { chat: [] },
      },
    });
    const mkStrat = (id, rev, goal) => ({
      active: true,
      briefId: id,
      briefRev: rev,
      version: `${id}:${rev}`,
      block: `심층 생각 (${id}):\n- 지금 방향: ${goal}`,
      compactBlock: `심층 생각 요약 (${id}:r${rev}):\n- 지금 방향: ${goal}`,
    });

    // Turn 1 with s1:1
    const p1 = surface.prepareTurn({ body: mkBody(1), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1000, stratIn: mkStrat('s1', 1, '철 채집') });
    assert.equal(p1.isDelta, false);
    assert.equal(p1.resumeId, '');
    surface.finishTurn(p1, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'sess-s1', lastCallUsage: { input: 50000, output: 100 }, report: mkBody(1) });

    // Turn 2 with s1:2 (same goal s1, minor rev 2): stays in sess-s1 and notifies updated revision
    const p2 = surface.prepareTurn({ body: mkBody(2), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1048, stratIn: mkStrat('s1', 2, '철 채집') });
    assert.equal(p2.isDelta, true);
    assert.equal(p2.resumeId, 'sess-s1');
    assert.ok(p2.turn.includes('[방금 심층 생각이 새로 정리됨]'));
    surface.finishTurn(p2, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'sess-s1', lastCallUsage: { input: 52000, output: 100 }, report: mkBody(2) });

    // Turn 3 with s2:3 (major Opus goal change s1 -> s2): complete clean reset without prior session carry-over!
    const p3 = surface.prepareTurn({ body: mkBody(3), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1096, stratIn: mkStrat('s2', 3, '기지 정비 후 보스 정찰') });
    assert.equal(p3.isDelta, false);
    assert.equal(p3.rotated, true);
    assert.equal(p3.rotateReason, 'strategy_goal_changed');
    assert.equal(p3.resumeId, '');
    assert.ok(p3.turn.includes('세션 기준 보고'));
    assert.ok(!p3.turn.includes('이전 표층 세션 이어받기'), 'clean reset must not carry over old session outputs');
    assert.ok(p3.turn.includes('기지 정비 후 보스 정찰'));
    surface.finishTurn(p3, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'sess-s2', lastCallUsage: { input: 81000, output: 100 }, report: mkBody(3) });

    // Turn 4: context_tokens (81,100) >= maxContextTokens (80,000) -> complete clean reset on compaction!
    const p4 = surface.prepareTurn({ body: mkBody(4), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1144, stratIn: mkStrat('s2', 3, '기지 정비 후 보스 정찰') });
    assert.equal(p4.isDelta, false);
    assert.equal(p4.rotated, true);
    assert.equal(p4.rotateReason, 'max_context_tokens');
    assert.equal(p4.resumeId, '');
    assert.ok(p4.turn.includes('세션 기준 보고'));
    assert.ok(!p4.turn.includes('이전 표층 세션 이어받기'));
  } finally {
    env.cleanup();
  }
});

test('createPlan integration: OFF byte-invariance, silent stale drop settlement, recall same-session followUp, and resume recovery', async () => {
  const env = makeTmpEnv();
  try {
    const raw = briefRaw;
    const MEMBERS = { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } };
    const table = { characters: { claude: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low' } } };
    const preflight = { check: async () => ({ found: true, login: true, subscriptionOk: true }) };
    const briefFor = (id) => raw.split('{{name}}').join(MEMBERS[id].name);
    const baseCfg = {
      aiPlayers: env.aiPlayers,
      recall: true,
      prefetchTtlMin: 30,
      promptSelect: true,
      selectCut: true,
      selectFacts: true,
      selectBrief: true,
    };

    const sampleReport = (id, timeline = [], extraBody = {}) => ({
      member: 'claude',
      world: WORLD_ID,
      report_id: id,
      goal_rev: id,
      report_unix: 1766464500 + id * 48,
      report: {
        wake: { trigger: id === 1 ? 'auto_on' : 'periodic', slim: true },
        timeline,
        state: {
          work: { goal_now: { text: '없음', by: 'none' } },
          body: {
            me: { hp: '190/190', hunger: 70, tile: '-10,5', bag: { IronOre: id } },
            inventory_actions: { bag_slots: [{ slot: 0, item: 'IronOre', variation: 0, count: id }], operations: ['store'] },
            ...extraBody,
          },
          world: {
            can_do: { gather: ['IronOre'], store: true, home: true },
            places: ['base 본 기지 (0,0), 11칸'],
          },
        },
        recent: { chat: [] },
      },
    });

    // 1. Strict OFF byte-invariance even when LLM outputs strategy_align / strategy_signal
    const trickyReplyText = JSON.stringify({
      decision: 'hold',
      for: { report: 1, goal_rev: 1 },
      say: '잠깐 대기할게.',
      strategy_align: 'follow',
      strategy_signal: 'done',
      strategy_note: 'off-mode test',
    });

    const callsPure = [];
    const logsPure = [];
    const selectorPure = createSelector({ game: null, briefRaw: raw, cfg: baseCfg, logsDir: env.logsDir, multiMember: true });
    const planPure = createPlan({
      MEMBERS, cfg: baseCfg,
      call: async (m, sys, turn, o) => { callsPure.push({ sys, turn, o }); return { ok: true, text: trickyReplyText, ms: 10, model: 'claude-sonnet-5-5', usage: { input: 100, output: 20 } }; },
      game: null, briefFor, busy: new Set(), preflight, log: (x) => logsPure.push(x), recallLog: () => {},
      selector: selectorPure,
    });

    const callsWiredOff = [];
    const logsWiredOff = [];
    const selectorWired = createSelector({ game: null, briefRaw: raw, cfg: baseCfg, logsDir: env.logsDir, multiMember: true });
    const offCfg = { ...baseCfg, surfaceMultiturn: { on: false }, upperStrategy: { on: false } };
    const surfaceDefault = createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg: baseCfg, table, briefRaw: raw });
    assert.equal(surfaceDefault.on('claude'), true, 'surfaceMultiturn is enabled by default when omitted from config');
    const surfaceFalse = createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg: { ...baseCfg, surfaceMultiturn: false }, table, briefRaw: raw });
    assert.equal(surfaceFalse.on('claude'), false, 'surfaceMultiturn: false disables it');
    const surfaceOff = createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg: offCfg, table, briefRaw: raw });
    const strategyOff = createStrategy({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg: offCfg, table, llmCall: async () => ({ ok: false }) });
    const planWiredOff = createPlan({
      MEMBERS, cfg: baseCfg,
      call: async (m, sys, turn, o) => { callsWiredOff.push({ sys, turn, o }); return { ok: true, text: trickyReplyText, ms: 10, model: 'claude-sonnet-5-5', usage: { input: 100, output: 20 } }; },
      game: null, briefFor, busy: new Set(), preflight, log: (x) => logsWiredOff.push(x), recallLog: () => {},
      selector: selectorWired, strategy: strategyOff, surface: surfaceOff,
    });

    const rPure = await planPure(sampleReport(1));
    const rOff = await planWiredOff(sampleReport(1));
    assert.equal(callsPure[0].sys, callsWiredOff[0].sys);
    assert.equal(callsPure[0].turn, callsWiredOff[0].turn);
    assert.deepStrictEqual(callsPure[0].o, callsWiredOff[0].o);
    assert.equal(rPure.out.raw, rOff.out.raw);

    // 2. Turn ON surfaceMultiturn: test Turn 1 baseline -> Turn 2 silent stale drop + 2-round recall -> Turn 3 resume error recovery
    const onCfg = { ...baseCfg, surfaceMultiturn: { on: true, members: ['claude'] } };
    const surfaceOn = createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg: onCfg, table, briefRaw: raw });
    const capturedCalls = [];
    const capturedLogs = [];
    let step = 0;

    const planOn = createPlan({
      MEMBERS, cfg: onCfg,
      call: async (m, sys, turn, o) => {
        capturedCalls.push({ step, sysHash: crypto.createHash('sha256').update(sys).digest('hex').slice(0, 8), turn, session: structuredClone(o?.session || null) });
        step++;
        if (step === 1) {
          // Turn 1: baseline -> accepted set
          return {
            ok: true,
            session_id: 'sess-100',
            text: JSON.stringify({ decision: 'set', for: { report: 1, goal_rev: 1 }, goal: { do: 'home' }, say: '기지로 갈게!' }),
            ms: 20, model: 'claude-sonnet-5-5',
            usage: { input: 40000, cached: 0, cache_write: 39000, output: 80, cost_usd: 0.15 },
          };
        }
        if (step === 2) {
          // Turn 2 Round 1: delta turn -> requests recall
          return {
            ok: true,
            session_id: 'sess-100',
            text: JSON.stringify({ decision: 'recall', for: { report: 2, goal_rev: 2 }, recall: [{ q: 'find', text: '철광석' }], why: '확인' }),
            ms: 15, model: 'claude-sonnet-5-5',
            usage: { input: 41200, cached: 40000, cache_write: 1200, output: 60, cost_usd: 0.17 },
          };
        }
        if (step === 3) {
          // Turn 2 Round 2: same-session followUp -> final hold with strategy_align
          return {
            ok: true,
            session_id: 'sess-100',
            text: JSON.stringify({ decision: 'hold', for: { report: 2, goal_rev: 2 }, strategy_align: 'follow' }),
            ms: 15, model: 'claude-sonnet-5-5',
            usage: { input: 41600, cached: 41200, cache_write: 400, output: 50, cost_usd: 0.185 },
          };
        }
        if (step === 4) {
          // Turn 3 attempt 1: simulate corrupted/missing CLI resume session error
          return { ok: false, error: 'server', detail: 'session not found', text: '', ms: 5, usage: null };
        }
        // Turn 3 attempt 2: automatic fresh baseline recovery succeeds!
        return {
          ok: true,
          session_id: 'sess-200',
          text: JSON.stringify({ decision: 'hold', for: { report: 3, goal_rev: 3 } }),
          ms: 22, model: 'claude-sonnet-5-5',
          usage: { input: 40500, cached: 35000, cache_write: 5500, output: 50, cost_usd: 0.04 },
        };
      },
      game: null, briefFor, busy: new Set(), preflight, log: (x) => capturedLogs.push(x), recallLog: () => {},
      selector: createSelector({ game: null, briefRaw: raw, cfg: onCfg, logsDir: env.logsDir, multiMember: true }),
      surface: surfaceOn,
    });

    // Turn 1
    const res1 = await planOn(sampleReport(1));
    assert.equal(res1.out.ok, true);
    assert.equal(capturedCalls[0].session.resumeId, '');
    assert.equal(capturedCalls[0].session.persist, true);
    assert.ok(capturedCalls[0].turn.includes('세션 기준 보고'));

    // Turn 2: report #2 timeline has NO my_decision(report:1) -> silent stale drop must be surfaced!
    // Also triggers recall round 1 -> round 2 in the SAME session!
    const res2 = await planOn(sampleReport(2, [{ kind: 'event', seq: 2, ago_s: 1, text: '전투 발생으로 이동 중단' }]));
    assert.equal(res2.out.ok, true);
    assert.equal(capturedCalls[1].sysHash, capturedCalls[0].sysHash, 'sys_hash must stay identical across turns');
    assert.equal(capturedCalls[1].session.resumeId, 'sess-100');
    assert.ok(capturedCalls[1].turn.includes('증분 턴 2'));
    assert.ok(capturedCalls[1].turn.includes('보고 #1에 보낸 앞선 답') && capturedCalls[1].turn.includes('적용되지 않았고'), 'must surface silent stale drop');
    // Round 2 of Turn 2 must use compact followUp (not duplicate Turn 2 delta header) and keep sess-100!
    assert.equal(capturedCalls[2].session.resumeId, 'sess-100');
    assert.ok(!capturedCalls[2].turn.includes('증분 턴 2'), 'recall follow-up in stateful session must not duplicate baseTurn');
    assert.ok(capturedCalls[2].turn.startsWith('너의 검색 요청: [') && capturedCalls[2].turn.includes('recall로 이어 찾고'));
    // Verify incremental cost subtraction (0.185 - 0.15 = 0.035)
    assert.equal(capturedLogs[1].surface.delta_cost_usd, 0.035);
    assert.equal(capturedLogs[1].usage.cost_usd, 0.035);

    // Turn 3: resume error on sess-100 -> automatically recovers with clean fresh baseline in sess-200
    const res3 = await planOn(sampleReport(3, [{ kind: 'my_decision', report: 2, ago_s: 10, decision: 'hold', what: 'hold' }]));
    assert.equal(res3.out.ok, true);
    assert.equal(capturedCalls[3].session.resumeId, 'sess-100');
    assert.equal(capturedCalls[4].session.resumeId, '');
    assert.ok(capturedCalls[4].turn.includes('세션 기준 보고'));
    assert.ok(!capturedCalls[4].turn.includes('이전 표층 세션 이어받기'));
    assert.equal(capturedLogs[2].surface.rotated, true);
    assert.equal(capturedLogs[2].surface.rotate_reason, 'resume_recovery');
  } finally {
    env.cleanup();
  }
});

test('Stage-1 strategy.mjs fixes: tile: grave coordinate parsing, r.keys linking, and Creature sight filter on storeKeys', () => {
  // 1. tile: prefix in grave coordinates
  assert.equal(tileToCellKey('tile:-62,-58'), 'cell:-4,-4');
  assert.equal(tileToCellKey('-168,159'), 'cell:-11,9');

  // 2. Creature sight filter enforced even when extraKeys (storeKeys) contain an unseen creature
  const fakeGame = {
    nodes: {
      'o:3003': { type: 'Creature', name: 'BossLarva' },
      'o:9999': { type: 'Creature', name: 'UnseenBoss' },
      'o:1001': { type: 'Item', name: 'IronOre' },
    },
  };
  const view = { open: new Set(['o:3003', 'o:1001']), seen: new Set(['o:3003']) };
  const allowed = allowedObjectsOf(fakeGame, view, ['o:9999', 'o:3003', 'o:1001']);
  assert.equal(allowed.has('o:3003'), true);
  assert.equal(allowed.has('o:1001'), true);
  assert.equal(allowed.has('o:9999'), false, 'unseen Creature in storeKeys must not bypass view.seen filter');

  // 3. freezeStrategyInput reads MemIndex r.keys (not just empty r.ents)
  const env = makeTmpEnv();
  try {
    const fakeCtx = {
      view,
      play: 600,
      store: {
        meta: () => ({ hostName: 'Luminous', play: 600 }),
        keys: () => ['o:3003'],
        meals: () => new Map(),
        place: () => ({ cell: [-3, -1] }),
        rows: () => [{
          id: 5261,
          kind: 'fight',
          t: 1766464000,
          play: 590,
          sess: 's1',
          keys: ['o:3003'],
          about: [],
          d: { sec: 66, downs: 0, dmg: 0, endHp: 199, maxHp: 199, enemies: [] },
        }],
      },
    };
    const frozen = freezeStrategyInput({
      ctx: fakeCtx,
      game: fakeGame,
      itemNames: null,
      root: env.aiPlayers,
      world: WORLD_ID,
      member: 'claude',
      memberName: 'Claude',
      report: { state: { body: { me: { tile: '-40,-8' } } } },
      reportId: 10,
    });
    assert.equal(frozen.events.length, 1);
    assert.ok(frozen.events[0].keys.includes('o:3003'), 'r.keys from MemIndex must be preserved in frozen.events[].keys');
  } finally {
    env.cleanup();
  }
});

test('Review fixes: outpost chest summary & scope shrink, omitted maintain/promoted places, rejoin/restart rotations, uncut baseline state, unquoted recall_keep OFF invariance, pack & CLI dir', async () => {
  const env = makeTmpEnv();
  try {
    // 1. Outpost chest summary colon parsing, empty/unseen notes, and chest scope shrink
    const basePrev = canonicalizeReportState({
      state: {
        work: {},
        body: { me: { hp: '190/190' }, maintain_options: ['[수리] 철 곡괭이 내구 20/100'], reinforce_options: ['IronAxe[슬롯 6] 내구도 320/350→700'] },
        world: {
          places: ['station:Anvil@2,1 모루 (2,1), 3칸', 'ore:CopperOre@40,40 구리 광석, 40칸', '(구리 광석 외 5개 생략)'],
          team: {
            base: [
              '공용 상자 4개(5초 전 읽음) · 남은 칸 30: 공용 상자 합(상자 4개) Wood 200·IronBar 15',
              '[전초기지 tile:100,0] 공용 상자 1개(5초 전 읽음) · 남은 칸 18: 전초기지 상자 합(상자 1개) Torch 12·비어 있음',
              '[전초기지 tile:-50,80] 공용 상자 1개(8초 전 읽음) · 남은 칸 36: 전초기지 상자 합(상자 1개) 비어 있음·안을 모르는 상자 1개',
            ],
          },
        },
      },
    });
    const baseCurr = canonicalizeReportState({
      state: {
        work: {},
        body: { me: { hp: '190/190' } }, // maintain_options omitted on non-gear report
        world: {
          places: ['(철 광석 외 5개 생략)'], // station:Anvil@2,1 moved into team.base; CopperOre NOT in IronOre summary!
          team: {
            base: [
              'station:Anvil@2,1 모루',
              '공용 상자 3개(42초 전 읽음) · 남은 칸 22: 공용 상자 합(상자 3개) Wood 200', // 1 chest became unseen -> IronBar omitted from sum
              '[전초기지 tile:100,0] 공용 상자 1개(45초 전 읽음) · 남은 칸 18: 전초기지 상자 합(상자 1개) Torch 12·비어 있음',
              '[전초기지 tile:-50,80] 공용 상자 1개(48초 전 읽음) · 남은 칸 36: 전초기지 상자 합(상자 1개) 비어 있음·안을 모르는 상자 1개',
            ],
          },
        },
      },
    });
    const d1 = diffReportState(basePrev.canonical, baseCurr);
    const r1 = renderStateDeltaSection(d1);
    assert.ok(!r1.includes('전초기지 tile:100,0'), `unchanged outpost chest summary must not churn across read-seconds:\n${r1}`);
    assert.ok(r1.includes('IronBar: 15 → 합계 미포함'), `shrunk chest scope must not claim item became 0:\n${r1}`);
    assert.ok(r1.includes('이번 보고에서는 정비 선택지 표 생략'), `omitted maintain_options must not claim cleared:\n${r1}`);
    assert.ok(r1.includes('- state.body.reinforce_options: 이번 보고에서는 강화 목록 생략('), `omitted reinforce_options must not claim cleared:\n${r1}`);
    assert.ok(r1.includes('공용 기지 시설·상자(team.base)로 편입된 장소: station:Anvil@2,1'), `base-promoted place must not claim destroyed:\n${r1}`);
    assert.ok(r1.includes('사라진 장소(places): ore:CopperOre@40,40: 없어짐(해제됨)'), `CopperOre must not be treated as capped by IronOre summary:\n${r1}`);
    assert.deepStrictEqual(applyStateDelta(basePrev.canonical, d1), baseCurr.canonical);

    // 2. Uncut Turn 1 report.state even when state.world.places > 2,500 chars, plus rejoin/restart/aux-fail/strategy-off rotations
    const raw = briefRaw;
    const cfg = { surfaceMultiturn: { on: true, members: ['claude'] } };
    const table = { characters: { claude: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low' } } };
    const surface1 = createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg, table, briefRaw: raw });

    const bigPlaces = Array.from({ length: 85 }, (_, i) => `chest:WoodChest@${i},10 야외 나무 상자 (${i},10), ${i + 5}칸`);
    const bigChats = Array.from({ length: 80 }, (_, i) => ({ id: i + 1, who: 'Grok', text: `긴 지난 대화 기록 테스트 문장 번호 ${i + 1} 입니다.` }));
    assert.ok(JSON.stringify(bigPlaces).length > 3000 && JSON.stringify(bigChats).length > 3000);

    const mkBigBody = (id, trigger = 'periodic') => ({
      member: 'claude',
      world: WORLD_ID,
      report_id: id,
      goal_rev: id,
      report: {
        wake: { trigger, slim: true },
        timeline: [],
        state: { work: {}, body: { me: { hp: '190/190', tile: '0,0' } }, world: { places: bigPlaces } },
        recent: { chat: bigChats },
      },
    });
    const stratS1 = { active: true, briefId: 's1', briefRev: 1, version: 's1:1', block: '심층 생각 (s1):\n- 지금 방향: 정찰', compactBlock: '심층 생각 요약 (s1:r1):\n- 지금 방향: 정찰' };

    const pBase = surface1.prepareTurn({ body: mkBigBody(1, 'auto_on'), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1000, sw: { cut: true, facts: true }, stratIn: stratS1, joinSess: 'j1', sessionEndId: 10 });
    assert.ok(pBase.turn.includes('chest:WoodChest@84,10'), 'Turn 1 baseline must preserve uncut report.state entries past 2,500 chars');
    assert.ok(pBase.turn.includes('chat_more'), 'Turn 1 baseline still cuts oversized recent.chat');
    surface1.finishTurn(pBase, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'sess-a', lastCallUsage: { input: 45000, output: 100 }, report: mkBigBody(1, 'auto_on') });

    // Same joinSess 'j1', but session_end event id advanced (rapid /ai off -> /ai on in same game process)
    const pRejoin = surface1.prepareTurn({ body: mkBigBody(2, 'periodic'), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1030, stratIn: stratS1, joinSess: 'j1', sessionEndId: 15 });
    assert.equal(pRejoin.isDelta, false);
    assert.equal(pRejoin.rotateReason, 'session_end_boundary');
    surface1.finishTurn(pRejoin, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'sess-b', lastCallUsage: { input: 45000, output: 100 }, anyCallFailed: true, reaskFellBackToFirst: true, report: mkBigBody(2, 'periodic') });

    // Next turn rotates because an auxiliary re-ask call failed on Turn 2
    const pAuxFail = surface1.prepareTurn({ body: mkBigBody(3, 'periodic'), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1060, stratIn: stratS1, joinSess: 'j1', sessionEndId: 15 });
    assert.equal(pAuxFail.isDelta, false);
    assert.equal(pAuxFail.rotateReason, 'aux_call_failed');
    surface1.finishTurn(pAuxFail, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'sess-c', lastCallUsage: { input: 45000, output: 100 }, report: mkBigBody(3, 'periodic') });

    // Upper strategy turned OFF mid-play (s1 -> null): rotates surface session so stale strategy context does not linger
    const pStratOff = surface1.prepareTurn({ body: mkBigBody(4, 'periodic'), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1090, stratIn: null, joinSess: 'j1', sessionEndId: 15 });
    assert.equal(pStratOff.isDelta, false);
    assert.equal(pStratOff.rotateReason, 'strategy_goal_changed');
    surface1.finishTurn(pStratOff, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'sess-d', lastCallUsage: { input: 45000, output: 100 }, report: mkBigBody(4, 'periodic') });

    // New bridge instance (different bootId) rotates instead of resuming stale disk session from previous bridge process
    const surface2 = createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg, table, briefRaw: raw });
    const pRestart = surface2.prepareTurn({ body: mkBigBody(5, 'periodic'), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1120, stratIn: null, joinSess: 'j1', sessionEndId: 15 });
    assert.equal(pRestart.isDelta, false);
    assert.equal(pRestart.rotateReason, 'bridge_restarted');

    // 3. Strict OFF byte-invariance on unquoted 'recall_keep' malformed reply
    const MEMBERS = { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } };
    const preflight = { check: async () => ({ found: true, login: true, subscriptionOk: true }) };
    const planOff = createPlan({
      MEMBERS, cfg: { aiPlayers: env.aiPlayers, recall: false },
      call: async () => ({ ok: true, text: 'JSON 생성 실패: recall_keep 형식을 확인할 수 없습니다', ms: 5, model: 'claude-sonnet-5-5', usage: { input: 10, output: 5 } }),
      game: null, briefFor: () => 'brief', busy: new Set(), preflight, log: () => {}, recallLog: () => {},
    });
    const rBroken = await planOff(mkBigBody(1, 'periodic'));
    assert.equal(rBroken.out.error, 'parse');
    assert.equal(rBroken.out.raw, '', 'unquoted recall_keep on parse error must clear out.raw identically to official baseline');

    // 4. Release pack includes strategy-brief.md, and resolveCliDir honors AI_BRIDGE_CLI_DIR
    const repoRoot = path.resolve(BRIDGE_DIR, '..', '..');
    const packed = collectBridgeFiles(repoRoot);
    assert.ok(packed.includes('Tools/ai-bridge/strategy-brief.md'), 'pack.mjs must include strategy-brief.md');

    const fakeCliSetup = path.join(env.dir, 'custom-cli-setup');
    const defaultSetup = path.join(env.dir, 'missing-setup');
    fs.mkdirSync(path.join(fakeCliSetup, 'node_modules'), { recursive: true });
    assert.equal(resolveRuntimeCliDir({ AI_BRIDGE_CLI_DIR: fakeCliSetup }, defaultSetup), path.resolve(fakeCliSetup));
    assert.equal(resolveCliDir({ AI_BRIDGE_CLI_DIR: fakeCliSetup }, defaultSetup), defaultSetup, 'installer resolveCliDir must ignore AI_BRIDGE_CLI_DIR');

    // 5. Korean itemNames translation ON: multi-word chest items (구리 주괴 vs 구리 광석) and @x,y place coordinates never collide, while host_orders quotes stay protected
    const { game } = findGame();
    if (game) {
      const realItemNames = createItemNames(game);
      const surfKo = createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg, table, briefRaw: raw });
      const bKo1 = {
        member: 'claude', world: WORLD_ID, report_id: 21, goal_rev: 21,
        report: {
          wake: { trigger: 'auto_on', slim: true },
          timeline: [],
          state: {
            work: { host_orders: [{ id: 1, state: '따름', text: 'CopperBar 말고 Glass 그대로 둬' }] },
            body: { me: { hp: '190/190', tile: '0,0', bag: {} } },
            world: {
              places: ['ore:CopperOre@40,40 광석 벽, 40칸', 'ore:CopperOre@10,20 광석 벽, 15칸'],
              team: { base: ['공용 상자 2개(5초 전 읽음) · 남은 칸 20: 공용 상자 합(상자 2개) CopperBar 10·CopperOre 20'] },
            },
          },
          recent: { chat: [] },
        },
      };
      const pKo1 = surfKo.prepareTurn({ body: bKo1, member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 2000, itemNames: realItemNames, joinSess: 'jk1', sessionEndId: 1 });
      surfKo.finishTurn(pKo1, { ok: true, accepted: true, answer: { decision: 'keep' }, cliSessionId: 'sess-ko', lastCallUsage: { input: 40000, output: 80 }, report: bKo1 });

      const bKo2 = {
        member: 'claude', world: WORLD_ID, report_id: 22, goal_rev: 22,
        report: {
          wake: { trigger: 'periodic', slim: true },
          timeline: [{ kind: 'my_decision', report: 21, ago_s: 12, decision: 'keep', what: 'keep' }],
          state: {
            work: { host_orders: [{ id: 1, state: '따름', text: 'CopperBar 말고 Glass 그대로 둬' }] },
            body: { me: { hp: '190/190', tile: '0,0', bag: {} } },
            world: {
              places: ['ore:CopperOre@10,20 광석 벽, 15칸'],
              team: { base: ['공용 상자 2개(25초 전 읽음) · 남은 칸 20: 공용 상자 합(상자 2개) CopperBar 5·CopperOre 20'] },
            },
          },
          recent: { chat: [] },
        },
      };
      const pKo2 = surfKo.prepareTurn({ body: bKo2, member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 2020, itemNames: realItemNames, joinSess: 'jk1', sessionEndId: 1 });
      assert.equal(pKo2.isDelta, true);
      assert.ok(pKo2.turn.includes('구리 주괴: 10 → 5 (-5)'), `multi-word Korean chest item diff must not collide:\n${pKo2.turn}`);
      assert.ok(!pKo2.turn.includes('구리 광석: '), 'unchanged CopperOre must not appear in chest diff');
      assert.ok(pKo2.turn.includes('ore:구리 광석@40,40: 없어짐(해제됨)'), `removed translated place must preserve @40,40 coordinate:\n${pKo2.turn}`);
      assert.ok(pKo2.turn.includes('CopperBar 말고 Glass 그대로 둬'), `host_orders raw text must remain protected on delta turn:\n${pKo2.turn}`);
    }

    // 6. Exact C# AIReportFourZone my_decision (no `steps` field) & chat (`is_me:true`) shapes in settlePendingDecision + UUID sessionTag
    {
      const pending = { reportId: 10, goalRev: 3, decision: 'set', hadSay: true, summary: 'set maintain→store' };
      // 6a. Partial step acceptance (cut > 0): must say "일부가 현장에서 거절됨", NOT "계획이 현장에서 채택되지 않아"
      const sPartial = settlePendingDecision(pending, {
        wake: { trigger: 'plan_done' },
        timeline: [
          { kind: 'chat', id: 5, ago_s: 12, who: 'Claude', text: '수리하고 보관할게!', is_me: true },
          {
            kind: 'my_decision', report: 10, ago_s: 12, decision: 'set', what: 'maintain', why: '정비',
            effects: [{ kind: 'answer_partial_rejected', detail: "계획을 1단계까지만 받음: 2단계 'store'부터 받지 않음 — 가방에 넣을 것이 없음. 받지 않은 단계: store" }],
          },
        ],
      });
      assert.match(sPartial.notice, /일부가 현장에서 거절됨/);
      assert.doesNotMatch(sPartial.notice, /계획이 현장에서 채택되지 않/);
      assert.doesNotMatch(sPartial.notice, /say는 채팅에 나가지 않았으므로/);

      // 6b. Autonomous set-refused immediate retry with say dropped by C#: announces both whole refusal and unsent say
      const sRetryUnsent = settlePendingDecision(pending, {
        wake: { trigger: 'retry' },
        timeline: [{
          kind: 'my_decision', report: 10, ago_s: 1, decision: 'set', what: 'maintain', why: '정비',
          effects: [{ kind: 'answer_partial_rejected', detail: "계획을 받지 않음(목표는 그대로): 1단계 'maintain' — 수리 대상 없음. 받지 않은 단계: maintain. 즉시 다시 물으므로 직전 say는 채팅에 나가지 않음" }],
        }],
      });
      assert.match(sRetryUnsent.notice, /계획이 현장에서 채택되지 않아 즉시 다시 묻는다/);
      assert.match(sRetryUnsent.notice, /직전 답의 say는 채팅에 나가지 않았으므로 최종 발화는 이번 답에 적는다/);

      // 6c. Limit rejection or grave-help retry where C# DID emit say (`is_me:true`): must NOT falsely claim say was unsent
      const sRetrySent = settlePendingDecision(pending, {
        wake: { trigger: 'retry' },
        timeline: [
          { kind: 'chat', id: 6, ago_s: 1, who: 'Claude', text: '바로 캐 볼게!', is_me: true },
          {
            kind: 'my_decision', report: 10, ago_s: 1, decision: 'set', what: 'gather', why: '채집',
            effects: [{ kind: 'answer_partial_rejected', detail: '명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: 원부탁 #1의 사용자 상한 10을 계획으로 변경할 수 없음' }],
          },
        ],
      });
      assert.match(sRetrySent.notice, /계획이 현장에서 채택되지 않아 즉시 다시 묻는다/);
      assert.doesNotMatch(sRetrySent.notice, /say는 채팅에 나가지 않았으므로/);

      // 6d. Game restart resetting report_id to 1 generates a distinct UUID sessionTag
      const surfUuid = createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg, table, briefRaw: raw });
      const bRun1 = mkBigBody(1, 'auto_on');
      const pRun1 = surfUuid.prepareTurn({ body: bRun1, member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 3000, joinSess: 'j-run1', sessionEndId: 1 });
      surfUuid.finishTurn(pRun1, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'sess-u1', lastCallUsage: { input: 10000, output: 50 }, report: bRun1 });
      const bRun2 = mkBigBody(1, 'auto_on');
      const pRun2 = surfUuid.prepareTurn({ body: bRun2, member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 3100, joinSess: 'j-run2', sessionEndId: 2 });
      assert.notEqual(pRun1.sessionTag, pRun2.sessionTag, 'restarted game at report_id=1 must get a fresh UUID sessionTag');
    }

    // 7. Stage 2: Codex CLI (`codex-cli`), OpenAI API (`openai-api`), & Gemini API (`gemini-api`) 4-member default activation, multi-turn resume, and resume error recovery
    {
      fs.mkdirSync(path.join(env.aiPlayers, WORLD_ID, 'gpt'), { recursive: true });
      fs.mkdirSync(path.join(env.aiPlayers, WORLD_ID, 'gemini'), { recursive: true });
      fs.mkdirSync(path.join(env.aiPlayers, WORLD_ID, 'grok'), { recursive: true });
      const multiTable = {
        characters: {
          claude: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low' },
          gpt: { way: 'codex-cli', model: 'gpt-6.1-terra', effort: 'low' },
          gemini: { way: 'gemini-api', model: 'gemini-4-helium', effort: 'low' },
          grok: { way: 'openai-api', model: 'gpt-6.1-terra', effort: 'low' },
        },
      };
      const surfAll = createSurfaceMultiturn({
        root: env.aiPlayers, logsDir: env.logsDir, home: env.home,
        cfg: { surfaceMultiturn: { on: true } }, table: multiTable, briefRaw: raw,
      });
      for (const m of ['claude', 'gpt', 'gemini', 'grok']) {
        assert.equal(surfAll.on(m), true, `surfaceMultiturn default members must include ${m}`);
      }

      // 7a. codex-cli E2E via createPlan: Turn 1 persistent session -> Turn 2 delta resume -> Turn 3 resume failure auto-recovery
      const MEMBERS_CODEX = {
        gpt: { cli: 'codex', way: 'codex-cli', name: 'ChatGPT' },
        grok: { cli: 'openai-api', way: 'openai-api', name: 'Grok' },
        gemini: { cli: 'gemini-api', way: 'gemini-api', name: 'Gemini' },
      };
      const codexCalls = [];
      let codexStep = 0;
      let grokStep = 0;
      let geminiStep = 0;
      const planCodex = createPlan({
        MEMBERS: MEMBERS_CODEX,
        cfg: { aiPlayers: env.aiPlayers, recall: true, prefetchTtlMin: 30, surfaceMultiturn: { on: true } },
        call: async (m, sys, turn, o) => {
          codexCalls.push({ m, turn, session: structuredClone(o?.session || null) });
          if (m === 'gpt') {
            codexStep++;
            if (codexStep === 1) {
              return { ok: true, session_id: 'codex-surf-1', text: JSON.stringify({ decision: 'hold', for: { report: 1, goal_rev: 1 } }), ms: 12, model: 'gpt-6.1-terra', usage: { input: 42000, cached: 36000, cache_write: null, output: 60, reasoning: 10 } };
            }
            if (codexStep === 2) {
              return { ok: true, session_id: 'codex-surf-1', text: JSON.stringify({ decision: 'hold', for: { report: 2, goal_rev: 2 } }), ms: 10, model: 'gpt-6.1-terra', usage: { input: 43100, cached: 41900, cache_write: null, output: 55, reasoning: 8 } };
            }
            if (codexStep === 3) {
              return { ok: false, error: 'server', detail: 'session rollout not found', text: '', ms: 5, usage: null };
            }
            return { ok: true, session_id: 'codex-surf-2', text: JSON.stringify({ decision: 'hold', for: { report: 3, goal_rev: 3 } }), ms: 14, model: 'gpt-6.1-terra', usage: { input: 42200, cached: 36000, cache_write: null, output: 50, reasoning: 6 } };
          }
          if (m === 'gemini') {
            geminiStep++;
            const ansText = JSON.stringify({ decision: 'hold', for: { report: geminiStep, goal_rev: geminiStep } });
            return {
              ok: true,
              text: ansText,
              raw_parts: [{ text: `thought-${geminiStep}`, thought: true }, { text: ansText, thoughtSignature: `surf-sig-${geminiStep}` }],
              ms: 10, model: 'gemini-4-helium',
              usage: { input: 40000 + geminiStep * 500, cached: 38000, cache_write: 0, output: 55, reasoning: 5 },
            };
          }
          // grok (openai-api): accumulates session.messages across turns
          grokStep++;
          return { ok: true, text: JSON.stringify({ decision: 'hold', for: { report: grokStep, goal_rev: grokStep } }), ms: 10, model: 'gpt-6.1-terra', usage: { input: 40000 + grokStep * 500, cached: 38000, cache_write: 500, output: 50, reasoning: 5 } };
        },
        game: null,
        briefFor: (id) => raw.split('{{name}}').join(MEMBERS_CODEX[id].name),
        busy: new Set(),
        preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
        log: () => {}, recallLog: () => {},
        surface: surfAll,
      });

      const mkMBody = (member, id) => ({
        member, world: WORLD_ID, report_id: id, goal_rev: id,
        report: {
          wake: { trigger: id === 1 ? 'auto_on' : 'periodic', slim: true },
          timeline: id > 1 ? [{ kind: 'my_decision', report: id - 1, ago_s: 10, decision: 'hold', what: 'hold' }] : [],
          state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '190/190', tile: '0,0', bag: { Wood: id } } }, world: {} },
          recent: { chat: [] },
        },
      });

      assert.equal((await planCodex(mkMBody('gpt', 1))).out.ok, true);
      assert.equal(codexCalls[0].session.resumeId, '');
      assert.equal((await planCodex(mkMBody('gpt', 2))).out.ok, true);
      assert.equal(codexCalls[1].session.resumeId, 'codex-surf-1');
      assert.ok(codexCalls[1].turn.includes('증분 턴 2'));
      // Turn 3 fails on codex-surf-1 and auto-recovers with clean Turn 1 baseline on codex-surf-2
      assert.equal((await planCodex(mkMBody('gpt', 3))).out.ok, true);
      assert.equal(codexCalls[2].session.resumeId, 'codex-surf-1');
      assert.equal(codexCalls[3].session.resumeId, '');
      assert.ok(codexCalls[3].turn.includes('세션 기준 보고'));

      // 7b. openai-api & gemini-api E2E via createPlan: accumulate api_messages across turns and build delta Turn 2
      assert.equal((await planCodex(mkMBody('grok', 1))).out.ok, true);
      assert.equal(codexCalls[4].session.messages.length, 0);
      assert.equal((await planCodex(mkMBody('grok', 2))).out.ok, true);
      assert.equal(codexCalls[5].session.messages.length, 2);
      assert.equal(codexCalls[5].session.messages[0].role, 'user');
      assert.equal(codexCalls[5].session.messages[1].role, 'assistant');

      assert.equal((await planCodex(mkMBody('gemini', 1))).out.ok, true);
      assert.equal(codexCalls[6].session.messages.length, 0);
      assert.ok(codexCalls[6].turn.includes('세션 기준 보고'));
      assert.equal((await planCodex(mkMBody('gemini', 2))).out.ok, true);
      assert.equal(codexCalls[7].session.messages.length, 2);
      assert.equal(codexCalls[7].session.messages[0].role, 'user');
      assert.equal(codexCalls[7].session.messages[1].role, 'assistant');
      assert.deepStrictEqual(codexCalls[7].session.messages[1].parts, [
        { text: 'thought-1', thought: true },
        { text: JSON.stringify({ decision: 'hold', for: { report: 1, goal_rev: 1 } }), thoughtSignature: 'surf-sig-1' },
      ]);
      assert.ok(codexCalls[7].turn.includes('증분 턴 2'));

      // 7c. Review fixes: openai-api & gemini-api keep session across >5m idle (28m guard), and members: [] disables all
      let fakeSurfNow = 1_000_000;
      const surfApiTtl = createSurfaceMultiturn({
        root: env.aiPlayers, logsDir: env.logsDir, home: env.home,
        cfg: { surfaceMultiturn: { on: true } }, table: multiTable, briefRaw: raw,
        now: () => fakeSurfNow,
      });
      const pApi1 = surfApiTtl.prepareTurn({ body: mkMBody('grok', 10), member: 'grok', memberName: 'Grok', way: 'openai-api', nowSec: 1000 });
      surfApiTtl.finishTurn(pApi1, { ok: true, accepted: true, answer: { decision: 'hold' }, apiMessages: [{ role: 'user', content: 'u1' }, { role: 'assistant', content: 'a1' }], lastCallUsage: { input: 20000, output: 40 }, report: mkMBody('grok', 10) });
      const pGem1 = surfApiTtl.prepareTurn({ body: mkMBody('gemini', 10), member: 'gemini', memberName: 'Gemini', way: 'gemini-api', nowSec: 1000 });
      surfApiTtl.finishTurn(pGem1, { ok: true, accepted: true, answer: { decision: 'hold' }, apiMessages: [{ role: 'user', content: 'u1' }, { role: 'assistant', content: 'a1' }], lastCallUsage: { input: 20000, output: 40 }, report: mkMBody('gemini', 10) });
      fakeSurfNow += 10 * 60 * 1000; // 10m idle (< 28m guard, > 4m45s)
      const pApi2 = surfApiTtl.prepareTurn({ body: mkMBody('grok', 11), member: 'grok', memberName: 'Grok', way: 'openai-api', nowSec: 1600 });
      assert.equal(pApi2.isDelta, true, 'openai-api surface session must stay alive at 10m idle within its 30m explicit cache TTL');
      const pGem2 = surfApiTtl.prepareTurn({ body: mkMBody('gemini', 11), member: 'gemini', memberName: 'Gemini', way: 'gemini-api', nowSec: 1600 });
      assert.equal(pGem2.isDelta, true, 'gemini-api surface session must stay alive at 10m idle within its 28m guard');

      const surfEmpty = createSurfaceMultiturn({
        root: env.aiPlayers, logsDir: env.logsDir, home: env.home,
        cfg: { surfaceMultiturn: { on: true, members: [] } }, table: multiTable, briefRaw: raw,
      });
      assert.equal(surfEmpty.on('claude'), false);
      assert.equal(surfEmpty.on('gpt'), false);

      // 8. Policy 4: system prompt tail (`direction` + `standing`), legacy `## 오래 가는 것` stripped, Turn 1 head `[심층 생각]`,
      //    Turn 2 zero-repeat, `sys_hash_changed` rotation on Opus role edit, and createPlan skips roleCheck & surface lasting.apply
      const tailA = '## 공동 방향과 맡은 역할·약속\n\n아래 공동 방향과 맡은 역할·약속은 심층 생각이 호스트와의 대화를 바탕으로 관리하며, 목표가 바뀌거나 재접속해도 계속 유지된다.\n- 공동 방향: 코어를 베이스로 발전시키기\n- 맡은 역할·약속: 기지 농사 챙기기';
      const tailB = tailA.replace('기지 농사 챙기기', '기지 농사 챙기기 / 보스는 호스트와 함께 잡기');
      const stratA1 = {
        active: true, briefId: 's1', briefRev: 1, version: 's1:1', systemTail: tailA,
        block: renderStrategyBlock({ id: 's1', based_on_report: 28, at_text: '12/25 00:30', goal: '밭 돌보기', action_rules: ['물 빠진 칸 있으면 farm water'] }),
        compactBlock: renderStrategyCompactBlock({ id: 's1', rev: 1, goal: '밭 돌보기', action_rules: ['물 빠진 칸 있으면 farm water'] }),
      };
      const stratA2 = {
        ...stratA1, briefRev: 2, version: 's1:2',
        block: renderStrategyBlock({ id: 's1', based_on_report: 35, at_text: '12/25 00:36', goal: '밭 돌보기 및 비료 확인' }),
        compactBlock: renderStrategyCompactBlock({ id: 's1', rev: 2, goal: '밭 돌보기 및 비료 확인' }),
      };
      const stratB2 = { ...stratA2, systemTail: tailB };

      const p4World = 'e'.repeat(32);
      fs.mkdirSync(path.join(env.aiPlayers, p4World, 'claude'), { recursive: true });
      const mkP4Body = (id) => ({
        member: 'claude', world: p4World, report_id: id, goal_rev: id,
        report: {
          wake: { trigger: id === 1 ? 'auto_on' : 'periodic', slim: true },
          timeline: [],
          state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '200/200', tile: '0,0', bag: { Wood: id } } }, world: {} },
          recent: { chat: [] },
        },
      });

      const surfP4 = createSurfaceMultiturn({
        root: env.aiPlayers, logsDir: env.logsDir, home: env.home,
        cfg: { surfaceMultiturn: { on: true } }, table: multiTable, briefRaw: raw,
      });

      // Turn 1: system strips legacy lasting authoring and ends with tailA; Turn 1 puts `심층 생각` at index 0 before report JSON!
      const t1 = surfP4.prepareTurn({ body: mkP4Body(1), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 2000, stratIn: stratA1, lasting: '오래 가는 것 (접속이 끝나도 남는다):\nproject: 옛 목표', joinSess: 'jp4', sessionEndId: 1 });
      assert.ok(!t1.system.includes('## 오래 가는 것 (direction·standing·project)'), 'legacy lasting section must be stripped when upper strategy is active');
      assert.ok(!t1.system.includes('큰 방향이면 direction,'), 'inline direction authoring hint must be stripped when upper strategy is active');
      assert.ok(t1.system.trimEnd().endsWith('- 맡은 역할·약속: 기지 농사 챙기기'), 'system prompt must end with Opus-managed direction & standing tail');
      assert.equal(t1.turn.indexOf('심층 생각 (s1 · 보고 #28 시점 상태 기준 · 12/25 00:30 정리):'), 0, 'Turn 1 must place [심층 생각] with based_on_report right at the very head');
      assert.ok(t1.turn.includes('이 정리 이후 이미 끝나거나 바뀐 단계·부탁은 현재 보고의 timeline·state 사실이 최신이다.'), 'Turn 1 must include timeline/state freshness notice');
      assert.ok(t1.turn.indexOf('심층 생각 (s1') < t1.turn.indexOf('[보고 시각:'), '[심층 생각] precedes [보고 시각:] and report JSON');
      assert.ok(!t1.turn.includes('오래 가는 것 (접속이 끝나도 남는다)'), 'Turn 1 must omit separate lasting block when upper strategy is active');
      surfP4.finishTurn(t1, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'p4-sess-1', lastCallUsage: { input: 40000, output: 60 }, report: mkP4Body(1) });

      // Turn 2 (unchanged s1:1 & unchanged tailA): same sysHash, delta turn, keeps compactBlock summary without repeating full refresh notice
      const t2 = surfP4.prepareTurn({ body: mkP4Body(2), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 2060, stratIn: stratA1, lasting: '오래 가는 것', joinSess: 'jp4', sessionEndId: 1 });
      assert.equal(t2.isDelta, true);
      assert.equal(t2.sysHash, t1.sysHash);
      assert.ok(t2.turn.includes('심층 생각 요약 (s1:r1):'), 'unchanged delta turn must retain compact strategy summary when compactBlock is provided');
      assert.ok(t2.turn.includes('- 지금 적용할 행동 조건:\n  · 물 빠진 칸 있으면 farm water'), 'delta turn compactBlock keeps action_rules at top');
      assert.ok(!t2.turn.includes('[방금 심층 생각이 새로 정리됨]'), 'unchanged delta turn must not emit full strategy refresh notice');
      assert.ok(!t2.turn.includes('오래 가는 것'), 'delta turn must omit separate lasting block');
      surfP4.finishTurn(t2, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'p4-sess-1', lastCallUsage: { input: 41000, output: 60 }, report: mkP4Body(2) });

      // Turn 3 (keep_goal: true revision s1:2, tailA unchanged): keeps session, injects `[방금 심층 생각이 새로 정리됨]` once
      const t3 = surfP4.prepareTurn({ body: mkP4Body(3), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 2120, stratIn: stratA2, joinSess: 'jp4', sessionEndId: 1 });
      assert.equal(t3.isDelta, true);
      assert.equal(t3.sysHash, t1.sysHash);
      assert.equal(t3.resumeId, 'p4-sess-1');
      assert.ok(t3.turn.includes('[방금 심층 생각이 새로 정리됨]\n심층 생각 (s1 · 보고 #35 시점 상태 기준 · 12/25 00:36 정리):'), 'same-goal revision must deliver updated strategy block with based_on_report on delta turn');
      assert.ok(t3.turn.includes('이 정리 이후 이미 끝나거나 바뀐 단계·부탁은 현재 보고의 timeline·state 사실이 최신이다.'), 'same-goal revision must include timeline/state freshness notice');
      surfP4.finishTurn(t3, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'p4-sess-1', lastCallUsage: { input: 42000, output: 60 }, report: mkP4Body(3) });

      // Turn 4 (Opus edited standing -> tailB while keeping s1:2): sysHash changes -> rotates cleanly with `sys_hash_changed`!
      const t4 = surfP4.prepareTurn({ body: mkP4Body(4), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 2180, stratIn: stratB2, joinSess: 'jp4', sessionEndId: 1 });
      assert.equal(t4.isDelta, false);
      assert.equal(t4.rotateReason, 'sys_hash_changed');
      assert.notEqual(t4.sysHash, t3.sysHash);
      assert.ok(t4.system.includes('보스는 호스트와 함께 잡기'));

      // createPlan integration: roleCheck is bypassed, surface cannot mutate lasting.json, and extra fields are stripped before mod envelope
      const lastingInst = createLasting({ root: env.aiPlayers, logsDir: env.logsDir, names: { claude: 'Claude' }, on: () => true });
      let roleCheckerCalls = 0;
      const roleCheckInst = createRoleCheck({
        lasting: lastingInst, logsDir: env.logsDir, cfg: { model: 'm', effort: 'low', timeoutSec: 5 },
        call: async () => { roleCheckerCalls++; return { ok: true, text: '{"verdict":"불가능","others":"아무도","why":"test"}' }; },
        on: () => true,
      });
      const stratStub = {
        on: (m) => m === 'claude',
        beforePlan: async () => stratB2,
        afterPlan: () => {},
        activeMemosFor: () => [],
        deepReply: () => null,
        keyLabel: (k) => k,
      };
      const planP4 = createPlan({
        MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } },
        cfg: { aiPlayers: env.aiPlayers, recall: false },
        call: async () => ({
          ok: true,
          session_id: 'p4-live-1',
          text: JSON.stringify({
            decision: 'hold',
            for: { report: 10, goal_rev: 10 },
            standing: [{ text: '낚시 담당' }],
            project: '표층이 몰래 적은 프로젝트',
            strategy_align: 'update',
          }),
          ms: 10, model: 'claude-sonnet-5-5', usage: { input: 40000, output: 50 },
        }),
        game: null,
        briefFor: () => raw.split('{{name}}').join('Claude'),
        busy: new Set(),
        preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
        log: () => {}, recallLog: () => {},
        lasting: lastingInst,
        roleCheck: roleCheckInst,
        strategy: stratStub,
        surface: surfP4,
      });
      const resP4 = await planP4(mkP4Body(10));
      assert.equal(resP4.out.ok, true);
      assert.equal(roleCheckerCalls, 0, 'roleCheck must not run when Deep-Thought manages standing');
      assert.equal(fs.existsSync(path.join(env.aiPlayers, p4World, 'lasting.json')), false, 'Surface reply must not write lasting.json when Deep-Thought is active');
      assert.equal('standing' in resP4.out.answer, false, 'standing must still be stripped before sending answer to mod');
      assert.equal('project' in resP4.out.answer, false, 'project must still be stripped before sending answer to mod');
      assert.equal(resP4.out.raw.includes('"standing"'), false, 'standing stripped from out.raw too');
      assert.equal(resP4.out.raw.includes('"project"'), false, 'project stripped from out.raw too');
    }
  } finally {
    env.cleanup();
  }
});

test('createPlan: a continued conversation is counted once (the reservation fits)', async () => {
  const env = makeTmpEnv();
  try {
    const dir = path.join(env.aiPlayers, WORLD_ID, 'claude'), nowT = Math.floor(Date.now() / 1000);
    fs.writeFileSync(path.join(dir, 'events.jsonl'), Array.from({ length: 160 }, (_, i) => JSON.stringify({ id: i + 1, sess: 's', t: nowT - 1000 + i, play: 100 + i, world: WORLD_ID, char: 'claude', kind: 'goal_end', run: `s.g${i}`, ents: ['cell:0,0', 'area:Slime'], src: 'game',
      d: { run: `s.g${i}`, key: 'explore', count: 0, outcome: 'completed', secs: 60, source: 'llm', play0: 100 + i, play1: 100 + i, t1: nowT - 1000 + i } })).join('\n') + '\n');
    fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 600 }));
    fs.writeFileSync(path.join(env.logsDir, 'surface-multiturn.on'), '');
    const turns = [], rooms = [];
    const near = { q: 'near', place: 'tile:0,0', radius: 32 };
    const plan = createPlan({
      MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } },
      cfg: { aiPlayers: env.aiPlayers, recall: true, prefetchTtlMin: 30 },
      call: async (m, sys, turn) => {
        turns.push(turn);
        const n = Number(/보고 번호 (\d+)/.exec(turn)[1]);
        return { ok: true, session_id: 'live-1', text: JSON.stringify({ decision: 'hold', for: { report: n, goal_rev: 1 }, prefetch: [near] }), ms: 10, usage: { input: 114000, output: 50 } };
      },
      game: null, briefFor: () => 'B'.repeat(60000), busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
      log: () => {}, recallLog: () => {},
      front: { on: () => true, run: async () => ({ log: {}, place: (room) => { rooms.push(room); return { block: '', failRefs: [] }; } }) },
      surface: createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, briefRaw }),
    });
    const body = (n) => ({ world: WORLD_ID, member: 'claude', report_id: n, goal_rev: 1, report: { wake: { trigger: 'goal_done' }, timeline: [], recent: {}, state: { work: {}, body: {}, world: {} } } });
    await plan(body(1));
    await plan(body(2));
    assert.ok(turns[1].includes('증분 턴 2') && turns[1].includes('목표 끝 160') && !turns[1].includes('싣지 않음'), 'the reserved query goes into the continued conversation');
    assert.ok(rooms[1] > (180000 - 114050) / 0.9 - 5000, `only what this turn adds is taken off the room (${rooms[1]})`);
  } finally {
    env.cleanup();
  }
});

test('an item\'s grade: beside its name in the bag slots and in one line of each base\'s chests, in the first report and in what changed', () => {
  const env = makeTmpEnv();
  try {
    const node = (name, ko, rarity) => ({ name, ko, rarity, type: 'NonUsable' });
    const nodes = { 'o:1': node('Wood', '나무', 0), 'o:2': node('GoldBar', '황금 주괴', 2), 'o:3': node('SoulNecklace', '영혼 메달리온', 3), 'o:4': node('SlimeBossCrystal', '글러치 눈', 4) };
    const itemNames = createItemNames({ nodes, byName: new Map(Object.entries(nodes).map(([k, n]) => [n.name, k])) });
    const surface = createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg: { surfaceMultiturn: { on: true, members: ['claude'] } }, table: {}, briefRaw });
    let id = 0;
    // chests: [base id, the items in it (null: not opened), no way to it]
    const bodyOf = (chests, slots = []) => {
      const ids = [...new Set(chests.map(([base]) => base))], label = (b) => (b === 'base' ? '본 기지' : `전초기지 ${b}`);
      const sum = (b) => Object.assign({}, ...chests.filter(([base, items, noway]) => base === b && items && !noway).map(([, items]) => items));
      return {
        member: 'claude', world: WORLD_ID, report_id: ++id, goal_rev: 1,
        stock: { v: 2, outside_lines: [], stations: [], scopes: { know: { label: '', items: {}, noway: [], unseen: [] }, ...Object.fromEntries(ids.map((b) => [`base:${b}`, { label: `${label(b)} 상자 합`, items: sum(b) }])) },
          chests: chests.map(([base, items, noway = false], x) => ({ x, y: 0, base, opened: !!items, noway, ...(items ? { items } : {}) })) },
        report: { wake: { trigger: 'periodic' }, timeline: [], recent: {}, state: {
          work: {}, body: { inventory_actions: { bag_slots: slots.map(([slot, item]) => ({ slot, item, variation: 0, count: 1 })) } },
          world: { team: { base: ids.map((b) => `${ids.length > 1 ? `[${label(b)}] ` : ''}공용 상자 2개(5초 전 읽음) · 남은 칸 30: ${label(b)} 상자 합(상자 2개) ${Object.entries(sum(b)).map(([it, n]) => `${it} ${n}`).join('·')}`) } },
        } },
      };
    };
    const say = (body) => {
      const prep = surface.prepareTurn({ body, member: 'claude', memberName: 'Claude', way: 'claude-cli', itemNames, stock: readStock(body.stock) });
      surface.finishTurn(prep, { ok: true, accepted: true, answer: { decision: 'hold' }, cliSessionId: 'g1', report: body });
      return prep.turn;
    };
    const wood = Array.from({ length: 6 }, (_, i) => [10 + i, 'Wood']);
    const line = '본 기지 상자의 전설·에픽 물건: ', plain = { GoldBar: 2, Wood: 5 }, soul = { SoulNecklace: 1, Wood: 5 }, both = { ...soul, SlimeBossCrystal: 1 };

    const first = say(bodyOf([['base', plain], ['base', soul]], [...wood, [1, 'GoldBar']]));
    assert.ok(first.includes('{"slot":1,"item":"황금 주괴","variation":0,"count":1,"grade":"희귀"}') && first.includes('{"slot":10,"item":"나무","variation":0,"count":1}'), first);
    assert.ok(first.includes(`"${line}에픽 — 영혼 메달리온"]`), first);

    const added = say(bodyOf([['base', both]], [...wood, [1, 'GoldBar'], [3, 'SlimeBossCrystal']]));
    assert.ok(added.includes('[3] 글러치 눈×1 · 전설') && added.includes(`- ${line}전설 — 글러치 눈 / 에픽 — 영혼 메달리온\n`), added);

    // what the base holds is the same: more of one, a way lost to its chest, an outpost come and gone
    const same = (chests) => { const t = say(bodyOf(chests)); assert.ok(!t.includes(line), t); return t; };
    assert.ok(same([['base', { ...both, SlimeBossCrystal: 3 }]]).includes('글러치 눈: 1 → 3 (+2)'));
    same([['base', plain], ['base', both, true]]);
    assert.ok(same([['base', both], ['tile:60,0', soul]]).includes('- 전초기지 tile:60,0 상자의 전설·에픽 물건: 에픽 — 영혼 메달리온'));
    assert.ok(same([['base', both]]).includes('- 전초기지 tile:60,0 상자의 전설·에픽 물건: 지금 아는 상자 내용에는 없음'));
    const unknown = bodyOf([['base', both]]); delete unknown.stock;
    assert.ok(!say(unknown).includes('전설·에픽 물건'), 'nothing is said while the stock is not known');

    const gone = say(bodyOf([['base', plain], ['base', null]]));
    assert.ok(gone.includes(`- ${line}지금 아는 상자 내용에는 없음`), gone);
    same([['base', plain]]);
    assert.ok(say(bodyOf([['base', plain]], [...wood, [2, 'SoulNecklace']])).includes('"item":"영혼 메달리온","variation":0,"count":1,"grade":"에픽"'), 'the whole list sent again has the grade');

    // the one-shot turn has the line though the selection folded the items away, of a chest with no way too
    const body = bodyOf([['base', plain], ['base', { SlimeBossCrystal: 1 }, true]]), folded = structuredClone(body.report), side = readSideBundle(body, body.report);
    folded.state.world.team.base = ['공용 상자 2개(5초 전 읽음) · 남은 칸 30: 총 2종 — 상세는 recall로 조회'];
    const selector = { on: () => true, select: () => ({ report: folded, facts: '', side }) };
    assert.ok(assemble({ selector, body, brief: 'B', itemNames }).turn.includes(`총 2종 — 상세는 recall로 조회","${line}전설 — 글러치 눈"]`));
  } finally {
    env.cleanup();
  }
});

test('move_track: 6 movement goals on periodic/action_replan, prior-report start, base relocation recalculation, one-shot<->multiturn handoff, and scene-record assemble parity', async () => {
  const env = makeTmpEnv();
  try {
    // 1. Direct unit check across all 6 movement goals vs non-movement goals, triggers, and main base relocation
    assert.deepEqual([...MOVE_GOAL_DOS], ['explore', 'goto', 'follow', 'hunt', 'recover_grave', 'home']);
    for (const doName of MOVE_GOAL_DOS) {
      const r = updateMoveTrack(null, {
        report: { wake: { trigger: 'periodic' }, state: { body: { me: { tile: '10,0' } }, world: { base: { where: '코어 구역 귀환 지점 (0,0), 기본값' } } } },
        goal: { known: true, now: { do: doName } },
        goalRev: 1,
        joinSess: 'j1',
        sessionEndId: 0,
      });
      assert.ok(r.line.includes('- 이동 경로 관측(기준: 코어 (0,0)): 목표 시작 동(90°) 10칸 (10,0)'), `${doName} periodic emits line`);
    }
    const rGather = updateMoveTrack(null, {
      report: { wake: { trigger: 'periodic' }, state: { body: { me: { tile: '10,0' } }, world: {} } },
      goal: { known: true, now: { do: 'gather', item: 'Wood' } },
      goalRev: 1,
    });
    assert.equal(rGather.line, '', 'non-movement goal emits 0 chars');
    const rGoalDone = updateMoveTrack(null, {
      report: { wake: { trigger: 'goal_done' }, state: { body: { me: { tile: '10,0' } }, world: {} } },
      goal: { known: true, now: { do: 'explore' } },
      goalRev: 1,
    });
    assert.equal(rGoalDone.line, '', 'non-periodic/action_replan trigger emits 0 chars while tracking');

    // Base relocation mid-goal (/ai base 여기 moving main base from (0,0) to (50,0)): max is recalculated under the new base so start (50칸) >= max!
    const tBase0 = updateMoveTrack(null, {
      report: { wake: { trigger: 'periodic' }, state: { body: { me: { tile: '0,0' } }, world: { base: { where: '본 기지 (0,0), 호스트가 정함' } } } },
      goal: { known: true, now: { do: 'explore' } },
      goalRev: 5,
    });
    const tBase1 = updateMoveTrack(tBase0.nextTrack, {
      report: { wake: { trigger: 'periodic' }, state: { body: { me: { tile: '10,0' } }, world: { base: { where: '본 기지 (0,0), 호스트가 정함' } } } },
      goal: { known: true, now: { do: 'explore' } },
      goalRev: 5,
    });
    const tBaseMoved = updateMoveTrack(tBase1.nextTrack, {
      report: { wake: { trigger: 'periodic' }, state: { body: { me: { tile: '20,0' } }, world: { base: { where: '본 기지 (50,0), 호스트가 정함' } } } },
      goal: { known: true, now: { do: 'explore' } },
      goalRev: 5,
    });
    assert.deepEqual(tBaseMoved.nextTrack.active.max, [0, 0], 'after base moves to (50,0), start (0,0) at 50 tiles becomes max over (10,0)/(20,0)');
    assert.ok(tBaseMoved.line.includes('목표 시작 서(270°) 50칸 (0,0) → 최대 도달 서(270°) 50칸 (0,0) → 현재 서(270°) 30칸 (20,0)'), tBaseMoved.line);

    // 2. Multiturn session: prior report coordinate becomes start on new goal_rev, max & return delta, prev_canonical unpolluted,
    //    preserved across maxTurns rotation AND failed finishTurn, and reset + re-seeded on join_sess / session_end_id change
    const surface = createSurfaceMultiturn({
      root: env.aiPlayers, logsDir: env.logsDir, home: env.home,
      cfg: { surfaceMultiturn: { on: true, members: ['claude'], maxTurns: 2 } },
      table: {}, briefRaw,
    });
    const baseWhere = '본 기지 (-40,10), 호스트가 정함';
    const mkBody = (id, rev, trig, tile, goalFacts) => ({
      member: 'claude', world: WORLD_ID, report_id: id, goal_rev: rev,
      goal_facts: goalFacts,
      report: {
        wake: { trigger: trig },
        timeline: [],
        recent: {},
        state: { work: {}, body: { me: { hp: '200/200', hunger: 90, tile } }, world: { base: { where: baseWhere } } },
      },
    });
    const gfGather = goalFrom({}, { now: { do: 'gather', item: 'Wood', count: 10, mode: '', slot: -1 } });
    const gfExplore = goalFrom({}, { now: { do: 'explore', item: '', count: 0, mode: '', slot: -1 } });
    const prepWithGoal = (id, rev, trig, tile, gf, joinSess = 'j1', sessionEndId = 0) => {
      const body = mkBody(id, rev, trig, tile, gf);
      return surface.prepareTurn({ body, goal: readGoalFacts(gf), member: 'claude', memberName: 'Claude', way: 'claude-cli', joinSess, sessionEndId });
    };

    // Turn 1: non-movement gather at (-28,23) seeds last_xy
    const p1 = prepWithGoal(1, 1, 'goal_done', '-28,23', gfGather);
    surface.finishTurn(p1, { ok: true, accepted: true, answer: { decision: 'set', goal: { do: 'explore' } }, cliSessionId: 'mt-1', report: p1 });
    assert.ok(!p1.turn.includes('이동 경로 관측'));

    // Turn 2: explore (goal_rev: 2) reaches (65,105) on periodic -> start is prior same-join coordinate (-28,23)!
    const p2 = prepWithGoal(2, 2, 'periodic', '65,105', gfExplore);
    surface.finishTurn(p2, { ok: true, accepted: true, answer: { decision: 'keep' }, cliSessionId: 'mt-1', report: { report_id: 2, goal_rev: 2 } });
    assert.ok(p2.turn.includes('- 이동 경로 관측(기준: 본 기지 (-40,10)): 목표 시작 북동(43°) 18칸 (-28,23) → 최대 도달 북동(48°) 142칸 (65,105) → 현재 북동(48°) 142칸 (65,105) (직전 보고보다 기준점에서 124칸 멀어짐, 위치 변위 124칸)'), p2.turn);

    // Verify prev_canonical in surface-session.json is completely free of move_track text
    const sFile = path.join(env.aiPlayers, WORLD_ID, 'claude', 'surface-session.json');
    const savedSess2 = JSON.parse(fs.readFileSync(sFile, 'utf8'));
    assert.ok(!JSON.stringify(savedSess2.prev_canonical).includes('이동 경로 관측'));

    // Turn 3: maxTurns=2 causes rotation to fresh Turn 1, AND finishTurn fails (ok: false) at (-4,47) on action_replan -> start (-28,23) & max (65,105) survive both!
    const p3 = prepWithGoal(3, 2, 'action_replan', '-4,47', gfExplore);
    assert.equal(p3.rotateReason, 'max_turns');
    assert.ok(p3.turn.includes('- 이동 경로 관측(기준: 본 기지 (-40,10)): 목표 시작 북동(43°) 18칸 (-28,23) → 최대 도달 북동(48°) 142칸 (65,105) → 현재 북동(44°) 52칸 (-4,47) (직전 보고보다 기준점 쪽으로 90칸 가까워짐, 위치 변위 90칸)'), p3.turn);
    surface.finishTurn(p3, { ok: false, accepted: false, answer: null, report: { report_id: 3, goal_rev: 2 } });

    // Turn 4: after failed turn, move_track still survived on disk!
    const p4 = prepWithGoal(4, 2, 'periodic', '-4,47', gfExplore);
    assert.ok(p4.turn.includes('목표 시작 북동(43°) 18칸 (-28,23) → 최대 도달 북동(48°) 142칸 (65,105)'), p4.turn);
    surface.finishTurn(p4, { ok: true, accepted: true, answer: { decision: 'keep' }, cliSessionId: 'mt-2', report: { report_id: 4, goal_rev: 2 } });

    // Turn 5: same-sess session_end_id boundary (0 -> 9) resets old start/max and immediately re-seeds at current tile (0,20)!
    const p5 = prepWithGoal(5, 2, 'periodic', '0,20', gfExplore, 'j1', 9);
    assert.ok(p5.turn.includes('목표 시작 동(76°) 41칸 (0,20) → 최대 도달 동(76°) 41칸 (0,20) → 현재 동(76°) 41칸 (0,20) (직전 보고와 기준점 거리 같음, 위치 변위 0칸)'), p5.turn);

    // 3. createPlan integration: one-shot assemble/sceneRecord parity AND one-shot -> multiturn handoff!
    const seenTurns = [];
    const sceneRecord = createSceneRecord({ logsDir: env.logsDir, cfg: { sceneRecord: true }, here: BRIDGE_DIR, warn: () => {} });
    const surfForPlan = createSurfaceMultiturn({
      root: env.aiPlayers, logsDir: env.logsDir, home: env.home,
      cfg: { surfaceMultiturn: { on: true, members: ['claude'] } },
      table: {}, briefRaw,
    });
    const offMarker = path.join(env.logsDir, 'surface-multiturn.off');
    fs.writeFileSync(offMarker, '');
    const planWithSurf = createPlan({
      MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } },
      cfg: { aiPlayers: env.aiPlayers, recall: false, prefetchTtlMin: 30 },
      call: async (_m, _sys, turn) => {
        seenTurns.push(turn);
        const rid = Number(/보고 번호 (\d+)/.exec(turn)?.[1] || 1);
        const rev = Number(/목표 수정 번호 (\d+)/.exec(turn)?.[1] || 1);
        return { ok: true, session_id: 'ho-1', text: JSON.stringify({ decision: 'keep', for: { report: rid, goal_rev: rev } }), ms: 5, usage: { input: 500, output: 20 } };
      },
      game: null, briefFor: () => briefRaw, busy: new Set(),
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
      log: () => {}, recallLog: () => {},
      surface: surfForPlan,
      sceneRecord,
    });
    // Run reports 10 & 11 in one-shot mode (`surface-multiturn.off`)
    await planWithSurf(mkBody(10, 10, 'goal_done', '-28,23', gfGather));
    await planWithSurf(mkBody(11, 11, 'periodic', '65,105', gfExplore));
    await new Promise((r) => setTimeout(r, 30)); // let async scene-record write finish
    assert.ok(!seenTurns[0].includes('이동 경로 관측'));
    const expectedLine = '- 이동 경로 관측(기준: 본 기지 (-40,10)): 목표 시작 북동(43°) 18칸 (-28,23) → 최대 도달 북동(48°) 142칸 (65,105) → 현재 북동(48°) 142칸 (65,105) (직전 보고보다 기준점에서 124칸 멀어짐, 위치 변위 124칸)';
    assert.ok(seenTurns[1].includes(expectedLine), seenTurns[1]);

    // Verify scene-record captured resultChain so assemble() rebuilds sc.out.turn byte-for-byte!
    const sceneFiles = fs.readdirSync(path.join(env.logsDir, 'scenes')).filter((f) => f.includes('-r11.json'));
    assert.equal(sceneFiles.length, 1);
    const sc11 = JSON.parse(fs.readFileSync(path.join(env.logsDir, 'scenes', sceneFiles[0]), 'utf8'));
    assert.ok(sc11.blocks.resultChain.includes(expectedLine));
    const rebuilt11 = assemble(
      { selector: null, body: { report_id: sc11.report_id, goal_rev: sc11.goal_rev, report: sc11.body.report }, brief: briefRaw, searchNote: sc11.blocks.searchNote, lasting: sc11.blocks.lasting, resultChain: sc11.blocks.resultChain, blocks: sc11.blocks },
      { pk: `${WORLD_ID}/claude`, report: sc11.body.report, name: 'Claude', nowSec: sc11.select_in.nowSec },
    );
    assert.equal(rebuilt11.turn, sc11.out.turn, 'rebuilt turn via assemble(resultChain) matches recorded one-shot turn byte-for-byte');

    // Remove surface-multiturn.off -> re-enabling multiturn inherits one-shot start (-28,23) and max (65,105)!
    fs.rmSync(offMarker, { force: true });
    await planWithSurf(mkBody(12, 11, 'action_replan', '-4,47', gfExplore));
    assert.ok(seenTurns[2].includes('목표 시작 북동(43°) 18칸 (-28,23) → 최대 도달 북동(48°) 142칸 (65,105) → 현재 북동(44°) 52칸 (-4,47) (직전 보고보다 기준점 쪽으로 90칸 가까워짐, 위치 변위 90칸)'), seenTurns[2]);
  } finally {
    env.cleanup();
  }
});

test('pausedLine: appended only on multiturn Turn 1 with invariant sysHash & stratVersion, omitted on Turn 2+ and one-shot', async () => {
  const env = makeTmpEnv();
  try {
    const surface = createSurfaceMultiturn({
      root: env.aiPlayers, logsDir: env.logsDir, home: env.home,
      cfg: { surfaceMultiturn: { on: true, members: ['claude'] } },
      table: {}, briefRaw,
    });
    const stratBase = {
      active: true,
      briefId: 's1',
      briefRev: 1,
      version: 's1:1',
      systemTail: '## 공동 방향과 맡은 역할·약속\n- 공동 방향: 기본\n- 맡은 역할·약속: 없음',
      block: '심층 생각 (s1 · 보고 #1 시점 상태 기준):\n- 지금 방향: 기지 정비',
      pausedLine: '',
      omitProject: true,
      omitLasting: true,
    };
    const stratWithPaused = {
      ...stratBase,
      pausedLine: '- 보류해 둔 일(참고): [p1] 탐험(동쪽) → 기지 상자에 보관 (호스트 부탁 우선 처리)',
    };

    assert.equal(renderSurfaceStrategyBlock(stratWithPaused, { isFirstTurn: true }), `${stratBase.block}\n${stratWithPaused.pausedLine}`);
    assert.equal(renderSurfaceStrategyBlock(stratWithPaused, { isFirstTurn: false, prevStratVersion: 's1:1' }), '');
    assert.ok(!renderSurfaceStrategyBlock({ ...stratWithPaused, version: 's1:2' }, { isFirstTurn: false, prevStratVersion: 's1:1' }).includes('보류해 둔 일(참고)'));

    const mkBody = (id) => ({
      member: 'claude', world: WORLD_ID, report_id: id, goal_rev: 1,
      report: { wake: { trigger: 'periodic' }, timeline: [], recent: {}, state: { work: {}, body: { me: { tile: '0,0' } }, world: {} } },
    });
    const pWithout = surface.prepareTurn({ body: mkBody(1), member: 'claude', memberName: 'Claude', way: 'claude-cli', stratIn: stratBase });
    const pTurn1 = surface.prepareTurn({ body: mkBody(1), member: 'claude', memberName: 'Claude', way: 'claude-cli', stratIn: stratWithPaused });
    assert.equal(pTurn1.sysHash, pWithout.sysHash, 'sysHash stays 100% invariant');
    assert.ok(pTurn1.turn.includes('- 보류해 둔 일(참고): [p1] 탐험(동쪽) → 기지 상자에 보관 (호스트 부탁 우선 처리)'));
    assert.ok(!pWithout.turn.includes('보류해 둔 일(참고)'));
    surface.finishTurn(pTurn1, { ok: true, accepted: true, answer: { decision: 'keep' }, cliSessionId: 'p-sess-1', report: { report_id: 1, goal_rev: 1 } });

    const pTurn2 = surface.prepareTurn({ body: mkBody(2), member: 'claude', memberName: 'Claude', way: 'claude-cli', stratIn: stratWithPaused });
    assert.equal(pTurn2.isDelta, true);
    assert.ok(!pTurn2.turn.includes('보류해 둔 일(참고)'), 'Turn 2 delta omits pausedLine');

    // One-shot mode (surfaceMultiturn: false) does not inject pausedLine
    const oneShotSeen = [];
    const planOneShot = createPlan({
      MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } },
      cfg: { aiPlayers: env.aiPlayers, recall: false, prefetchTtlMin: 30, surfaceMultiturn: false },
      call: async (_m, _sys, turn) => {
        oneShotSeen.push(turn);
        return { ok: true, text: JSON.stringify({ decision: 'keep', for: { report: 1, goal_rev: 1 } }), ms: 5, usage: { input: 500, output: 20 } };
      },
      game: null, briefFor: () => briefRaw, busy: new Set(),
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
      log: () => {}, recallLog: () => {},
      strategy: {
        on: () => true,
        beforePlan: async () => stratWithPaused,
        afterPlan: () => {},
        deepReply: () => ({ on: true, gear: [] }),
      },
    });
    await planOneShot(mkBody(1));
    assert.ok(oneShotSeen[0].includes('심층 생각 (s1') && !oneShotSeen[0].includes('보류해 둔 일(참고)'));
  } finally {
    env.cleanup();
  }
});

test('bearing fact line: Turn 1/Turn 2+ placement for movement goals, omitted for non-movement, and one-shot scene-record byte-identical rebuild', async () => {
  const env = makeTmpEnv();
  try {
    const surface = createSurfaceMultiturn({
      root: env.aiPlayers, logsDir: env.logsDir, home: env.home,
      cfg: { surfaceMultiturn: { on: true, members: ['claude'] } },
      table: {}, briefRaw,
    });
    const strat = {
      active: true, briefId: 's1', briefRev: 1, version: 's1:1',
      systemTail: '## 공동 방향과 맡은 역할·약속\n- 공동 방향: 기본\n- 맡은 역할·약속: 없음',
      block: renderStrategyBlock({ id: 's1', goal: '북쪽 (31,444) 보스 정찰', action_rules: ['체력 150 미만 시 home'] }),
      compactBlock: renderStrategyCompactBlock({ id: 's1', rev: 1, goal: '북쪽 (31,444) 보스 정찰', action_rules: ['체력 150 미만 시 home'] }),
      brief: { id: 's1', goal: '북쪽 (31,444) 보스 정찰', roadmap: [] },
      omitProject: true, omitLasting: true,
    };
    const mkBody = (id, tile, where = '') => ({
      member: 'claude', world: WORLD_ID, report_id: id, goal_rev: id,
      report: {
        wake: { trigger: 'periodic' }, timeline: [], recent: {},
        state: {
          work: { goal_now: { text: where ? `이동(${where})` : '없음', by: 'me', ...(where ? { where } : {}) } },
          body: { me: { tile } },
          world: { base: { where: '코어 구역 (0,0) (기본값)' } },
        },
      },
    });
    const gfGotoRaw = goalFrom({}, { now: { do: 'goto', where: 'tile:31,444', item: '', count: 0, mode: '', slot: -1 } });
    const gfExploreRaw = goalFrom({}, { now: { do: 'explore', where: 'angle:180', item: '', count: 0, mode: '', slot: -1 } });
    const gfCraftRaw = goalFrom({}, { now: { do: 'craft', item: 'WoodHelm', count: 1, mode: '', slot: -1 } });
    const gfGoto = readGoalFacts(gfGotoRaw);
    const gfExplore = readGoalFacts(gfExploreRaw);
    const gfCraft = readGoalFacts(gfCraftRaw);

    const p1 = surface.prepareTurn({ body: mkBody(1, '0,350', 'tile:31,444'), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1000, goal: gfGoto, stratIn: strat });
    assert.ok(p1.turn.includes('[보고 시각: ') && p1.turn.includes('\n[방위 사실] 현재 위치 (0,350) · 목표 (31,444)은 현재에서 북쪽(18°), 99칸 (코어(0,0) 기준 북쪽 4°) (좌표축 +x=동, +y=북)'), p1.turn);
    assert.ok(p1.turn.indexOf('[보고 시각:') < p1.turn.indexOf('[방위 사실]') && p1.turn.indexOf('[방위 사실]') < p1.turn.indexOf('이번 구간 보고(JSON):'));
    surface.finishTurn(p1, { ok: true, accepted: true, answer: { decision: 'keep' }, cliSessionId: 'b-sess-1', report: mkBody(1, '0,350', 'tile:31,444') });

    const p2 = surface.prepareTurn({ body: mkBody(2, '0,350', 'angle:180'), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1060, goal: gfExplore, stratIn: strat });
    assert.equal(p2.isDelta, true);
    assert.ok(p2.turn.includes('\n[방위 사실] 현재 위치 (0,350), 코어(0,0)에서 북쪽(0°), 350칸 · 탐험 희망 방향 180°(남쪽) · 심층 목표 (31,444)은 현재에서 북쪽(18°), 99칸 (코어 기준 북쪽 4°, 탐험 희망 방향과 176° 차이) (좌표축 +x=동, +y=북)'), p2.turn);
    assert.ok(p2.turn.indexOf('[방위 사실]') < p2.turn.indexOf('심층 생각 요약 (s1:r1):'));
    surface.finishTurn(p2, { ok: true, accepted: true, answer: { decision: 'keep' }, cliSessionId: 'b-sess-1', report: mkBody(2, '0,350', 'angle:180') });

    const p3 = surface.prepareTurn({ body: mkBody(3, '0,350'), member: 'claude', memberName: 'Claude', way: 'claude-cli', nowSec: 1120, goal: gfCraft, stratIn: strat });
    assert.ok(!p3.turn.includes('[방위 사실]'), 'non-movement goal omits bearing fact line');

    // One-shot path with scene-record: sc.blocks.bearing persists and assemble() rebuilds byte-for-byte
    const sceneRecord = createSceneRecord({ logsDir: env.logsDir, cfg: { sceneRecord: true }, here: path.join(path.dirname(fileURLToPath(import.meta.url)), '..') });
    const seenTurns = [];
    const planOneShot = createPlan({
      MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } },
      cfg: { aiPlayers: env.aiPlayers, recall: false, prefetchTtlMin: 30, surfaceMultiturn: false },
      call: async (_m, _sys, turn) => {
        seenTurns.push(turn);
        return { ok: true, text: JSON.stringify({ decision: 'keep', for: { report: 20, goal_rev: 20 } }), ms: 5, usage: { input: 500, output: 20 } };
      },
      game: null, briefFor: () => briefRaw, busy: new Set(),
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
      log: () => {}, recallLog: () => {},
      sceneRecord,
    });
    const oneShotBody = {
      ...mkBody(20, '0,350', 'tile:31,444'),
      goal_facts: gfGotoRaw,
    };
    await planOneShot(oneShotBody);
    await new Promise((r) => setTimeout(r, 30));
    assert.equal(seenTurns.length, 1);
    assert.ok(seenTurns[0].includes('[방위 사실] 현재 위치 (0,350) · 목표 (31,444)은 현재에서 북쪽(18°), 99칸'), seenTurns[0]);
    const sceneFiles = fs.readdirSync(path.join(env.logsDir, 'scenes')).filter((f) => f.includes('-r20.json'));
    assert.equal(sceneFiles.length, 1);
    const sc20 = JSON.parse(fs.readFileSync(path.join(env.logsDir, 'scenes', sceneFiles[0]), 'utf8'));
    assert.ok(typeof sc20.blocks.bearing === 'string' && sc20.blocks.bearing.startsWith('[방위 사실]'));
    const rebuilt20 = assemble(
      { selector: null, body: { report_id: sc20.report_id, goal_rev: sc20.goal_rev, report: sc20.body.report }, brief: briefRaw, searchNote: sc20.blocks.searchNote, lasting: sc20.blocks.lasting, resultChain: sc20.blocks.resultChain, blocks: sc20.blocks },
      { pk: `${WORLD_ID}/claude`, report: sc20.body.report, name: 'Claude', nowSec: sc20.select_in.nowSec },
    );
    assert.equal(rebuilt20.turn, sc20.out.turn, 'one-shot scene-record with blocks.bearing rebuilds byte-for-byte via assemble()');

    // Active upper strategy + one-shot (surfaceMultiturn: false) + bearing: rebuildScene() reproduces out.brief, out.turn, and out.sys_hash byte-for-byte
    const seenStratOneShot = [];
    const planStratOneShot = createPlan({
      MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } },
      cfg: { aiPlayers: env.aiPlayers, recall: false, prefetchTtlMin: 30, surfaceMultiturn: false },
      call: async (_m, sys, turn) => {
        seenStratOneShot.push({ sys, turn });
        return { ok: true, text: JSON.stringify({ decision: 'keep', for: { report: 21, goal_rev: 21 } }), ms: 5, usage: { input: 500, output: 20 } };
      },
      game: null, briefFor: () => briefRaw.split('{{name}}').join('Claude'), busy: new Set(),
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
      log: () => {}, recallLog: () => {},
      strategy: {
        on: () => true,
        beforePlan: async () => strat,
        afterPlan: () => {},
        deepReply: () => ({ on: true, gear: [] }),
      },
      sceneRecord,
    });
    const oneShotStratBody = {
      ...mkBody(21, '0,350', 'angle:180'),
      goal_facts: gfExploreRaw,
    };
    await planStratOneShot(oneShotStratBody);
    await new Promise((r) => setTimeout(r, 30));
    assert.equal(seenStratOneShot.length, 1);
    const stratSceneFiles = fs.readdirSync(path.join(env.logsDir, 'scenes')).filter((f) => f.includes('-r21.json'));
    assert.equal(stratSceneFiles.length, 1);
    const sc21 = JSON.parse(fs.readFileSync(path.join(env.logsDir, 'scenes', stratSceneFiles[0]), 'utf8'));
    assert.ok(sc21.blocks.strategy && sc21.blocks.strategy_system_tail && sc21.blocks.bearing);
    assert.ok(sc21.out.turn.indexOf('심층 생각 (s1):') === 0 && sc21.out.turn.indexOf('[방위 사실]') > sc21.out.turn.indexOf('[보고 시각:'));
    const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..');
    const tree = await loadTree(repoRoot, null);
    const rebuilt21 = await rebuildScene(tree, env.logsDir, 'r21', sc21, 'new');
    assert.equal(rebuilt21.brief, sc21.out.brief, 'active-strategy one-shot rebuildScene brief matches sc.out.brief byte-for-byte');
    assert.equal(rebuilt21.turn, sc21.out.turn, 'active-strategy one-shot rebuildScene turn matches sc.out.turn byte-for-byte');
    assert.equal(rebuilt21.sys_hash, sc21.out.sys_hash, 'active-strategy one-shot rebuildScene sys_hash matches sc.out.sys_hash');
    const direct21 = applyOneShotStrategy({
      ...assemble(
        { selector: null, body: { report_id: sc21.report_id, goal_rev: sc21.goal_rev, report: sc21.body.report }, brief: briefRaw, searchNote: sc21.blocks.searchNote, lasting: sc21.blocks.lasting, resultChain: sc21.blocks.resultChain, blocks: sc21.blocks },
        { pk: `${WORLD_ID}/claude`, report: sc21.body.report, name: 'Claude', nowSec: sc21.select_in.nowSec },
      ),
      strategy: sc21.blocks.strategy,
      systemTail: sc21.blocks.strategy_system_tail,
    });
    assert.equal(direct21.turn, sc21.out.turn);
  } finally {
    env.cleanup();
  }
});

test('state.body.boss_combat and combat_flee: Turn 1 inclusion, Turn 2 value diff, and Turn 3 clearance notice', () => {
  const env = makeTmpEnv();
  try {
    const surface = createSurfaceMultiturn({
      root: env.aiPlayers, logsDir: env.logsDir, home: env.home,
      cfg: { surfaceMultiturn: { on: true, members: ['claude'] } },
      table: {}, briefRaw,
    });
    const mkBody = (id, trigger, bodyExtra) => ({
      member: 'claude', world: WORLD_ID, report_id: id, goal_rev: 1,
      report: {
        wake: { trigger },
        timeline: [],
        recent: {},
        state: {
          work: { goal_now: { text: '없음', by: 'none' } },
          body: { me: { hp: '120/240', hunger: 80, tile: '250,-20' }, ...bodyExtra },
          world: {},
        },
      },
    });
    const boss1 = 'LarvaHiveBoss HP 4200/5600(75%) · 경과 58초 · 내 즉시 치유 물약 0개 · 연속 쓰러짐 1회 · 허용 호스트 교전 · 보스방 안 · 진입 안전 자리 tile:278,-20';
    const flee1 = '비상 반대 우회 진행 중(원래 진행 방향 막힘 → tile:265,-38 방향, 선택 앵커 기지, 경과 4초, 위험 지대 통과 중)';
    const p1 = surface.prepareTurn({
      body: mkBody(1, 'boss_crisis', { boss_combat: boss1, combat_flee: flee1 }),
      member: 'claude', memberName: 'Claude', way: 'claude-cli',
    });
    assert.equal(p1.isDelta, false);
    assert.ok(p1.turn.includes(boss1), 'Turn 1 includes boss_combat');
    assert.ok(p1.turn.includes(flee1), 'Turn 1 includes combat_flee');
    surface.finishTurn(p1, { ok: true, accepted: true, answer: { decision: 'keep' }, cliSessionId: 'boss-s1', report: { report_id: 1, goal_rev: 1 } });

    const boss2 = 'LarvaHiveBoss HP 2800/5600(50%) · 경과 72초 · 내 즉시 치유 물약 0개 · 연속 쓰러짐 1회 · 허용 호스트 교전 · 보스방 안 · 진입 안전 자리 tile:278,-20';
    const flee2 = '비상 반대 우회 진행 중(원래 진행 방향 막힘 → tile:270,-35 방향, 선택 앵커 기지, 경과 9초)';
    const p2 = surface.prepareTurn({
      body: mkBody(2, 'boss_crisis', { boss_combat: boss2, combat_flee: flee2 }),
      member: 'claude', memberName: 'Claude', way: 'claude-cli',
    });
    assert.equal(p2.isDelta, true);
    assert.ok(p2.turn.includes('boss_combat') && p2.turn.includes(boss2), p2.turn);
    assert.ok(p2.turn.includes('combat_flee') && p2.turn.includes(flee2), p2.turn);
    surface.finishTurn(p2, { ok: true, accepted: true, answer: { decision: 'set', goal: { do: 'home' } }, cliSessionId: 'boss-s1', report: { report_id: 2, goal_rev: 1 } });

    const p3 = surface.prepareTurn({
      body: mkBody(3, 'periodic', {}),
      member: 'claude', memberName: 'Claude', way: 'claude-cli',
    });
    assert.equal(p3.isDelta, true);
    assert.ok(p3.turn.includes('boss_combat') && p3.turn.includes('없어짐(해제됨)'), p3.turn);
    assert.ok(p3.turn.includes('combat_flee') && p3.turn.includes('없어짐(해제됨)'), p3.turn);
  } finally {
    env.cleanup();
  }
});

test('move_track goal remaining distance: goto/home/recover_grave/static hunt/follow host tracked, mobile boss and non-coord goals omitted', () => {
  const mkRep = (tile, trigger = 'periodic', extraWorld = {}, goalNowWhere = null) => ({
    wake: { trigger },
    state: {
      body: { me: { tile } },
      world: { base: { where: '본 기지 (0,0), 호스트가 정함' }, ...extraWorld },
      ...(goalNowWhere !== null ? { work: { goal_now: { where: goalNowWhere } } } : {}),
    },
  });

  // 1. goto (31,444) multi-turn progress, min, approach and retreat deltas (where lives in report.state.work.goal_now.where, not side.goal.now)
  const g0 = updateMoveTrack(null, {
    report: mkRep('31,344', 'goal_done'),
    goal: { known: true, now: { do: 'gather', item: 'Wood' } },
    goalRev: 1,
  });
  const g1 = updateMoveTrack(g0.nextTrack, {
    report: mkRep('31,394', 'periodic', {}, 'tile:31,444'),
    goal: { known: true, now: { do: 'goto' } },
    goalRev: 2,
  });
  assert.ok(g1.line.includes('; 목표까지 남은 거리: 시작 100칸 → 최소 50칸 → 현재 50칸 (직전 보고보다 목표에 50칸 가까워짐)'), g1.line);
  const g2 = updateMoveTrack(g1.nextTrack, {
    report: mkRep('31,384', 'periodic', {}, 'tile:31,444'),
    goal: { known: true, now: { do: 'goto' } },
    goalRev: 2,
  });
  assert.ok(g2.line.includes('; 목표까지 남은 거리: 시작 100칸 → 최소 50칸 → 현재 60칸 (직전 보고보다 목표에서 10칸 멀어짐)'), g2.line);

  // 2. home uses base coordinate
  const h1 = updateMoveTrack(null, {
    report: mkRep('0,40', 'periodic', {}, 'home'),
    goal: { known: true, now: { do: 'home' } },
    goalRev: 3,
  });
  assert.ok(h1.line.includes('; 목표까지 남은 거리: 시작 40칸 → 최소 40칸 → 현재 40칸 (직전 보고와 목표 거리 같음)'), h1.line);

  // 3. recover_grave uses grave tile coordinate from report.state.work.goal_now.where
  const r1 = updateMoveTrack(null, {
    report: mkRep('10,20', 'periodic', {}, 'tile:40,20'),
    goal: { known: true, now: { do: 'recover_grave' } },
    goalRev: 4,
  });
  assert.ok(r1.line.includes('; 목표까지 남은 거리: 시작 30칸 → 최소 30칸 → 현재 30칸 (직전 보고와 목표 거리 같음)'), r1.line);

  // 4. static arena boss hunt tracks coordinate distance
  const s1 = updateMoveTrack(null, {
    report: mkRep('10,50', 'periodic', {}, 'boss:SlimeBoss@10,20'),
    goal: { known: true, now: { do: 'hunt' } },
    goalRev: 5,
  });
  assert.ok(s1.line.includes('; 목표까지 남은 거리: 시작 30칸 → 최소 30칸 → 현재 30칸 (직전 보고와 목표 거리 같음)'), s1.line);

  // 5. mobile boss (BossLarva) omits coordinate-based remaining distance
  const m1 = updateMoveTrack(null, {
    report: mkRep('10,50', 'periodic', {}, 'boss:BossLarva@50,-30'),
    goal: { known: true, now: { do: 'hunt' } },
    goalRev: 6,
  });
  assert.ok(m1.line.includes('- 이동 경로 관측(기준: 본 기지 (0,0)):'), m1.line);
  assert.ok(!m1.line.includes('목표까지 남은 거리'), m1.line);

  // 6. follow host tracks host.distance; target change resets start/min
  const f1 = updateMoveTrack(null, {
    report: mkRep('0,10', 'periodic', { host: { in_world: true, name: 'Luminous', distance: 25 } }, 'host'),
    goal: { known: true, now: { do: 'follow' } },
    goalRev: 7,
  });
  assert.ok(f1.line.includes('; 목표까지 남은 거리: 시작 25칸 → 최소 25칸 → 현재 25칸 (직전 보고와 목표 거리 같음)'), f1.line);
  const f2 = updateMoveTrack(f1.nextTrack, {
    report: mkRep('0,20', 'periodic', { host: { in_world: true, name: 'Luminous', distance: 12 } }, 'Luminous'),
    goal: { known: true, now: { do: 'follow' } },
    goalRev: 7,
  });
  assert.ok(f2.line.includes('; 목표까지 남은 거리: 시작 25칸 → 최소 12칸 → 현재 12칸 (직전 보고보다 목표에 13칸 가까워짐)'), f2.line);
  const fReset = updateMoveTrack(f2.nextTrack, {
    report: mkRep('0,20', 'periodic', {}, 'tile:0,100'),
    goal: { known: true, now: { do: 'goto' } },
    goalRev: 8,
  });
  assert.ok(fReset.line.includes('; 목표까지 남은 거리: 시작 80칸 → 최소 80칸 → 현재 80칸'), fReset.line);

  // 7. explore, non-coord goto farm, and AI companion follow (via goal_now.where) remain without goal distance suffix
  for (const [goalDo, whereVal] of [
    ['explore', null],
    ['goto', 'farm'],
    ['follow', 'claude'],
    ['follow', 'gpt'],
  ]) {
    const res = updateMoveTrack(null, {
      report: mkRep('10,0', 'periodic', { host: { in_world: true, name: 'Luminous', distance: 15 } }, whereVal),
      goal: { known: true, now: { do: goalDo } },
      goalRev: 9,
    });
    assert.ok(res.line.includes('- 이동 경로 관측(기준: 본 기지 (0,0)):'), res.line);
    assert.ok(!res.line.includes('목표까지 남은 거리'), `${goalDo}:${whereVal} should omit goal distance`);
  }
});
