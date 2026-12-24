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
  canonicalizeReportState,
  diffReportState,
  applyStateDelta,
  renderStateDeltaSection,
  settlePendingDecision,
} from '../surface-multiturn.mjs';
import { splitBrief } from '../select-brief.mjs';
import { createPlan } from '../plan.mjs';
import { createSelector } from '../select.mjs';
import { createStrategy, tileToCellKey, allowedObjectsOf, freezeStrategyInput } from '../strategy.mjs';
import { withTimeHelp, findGame } from '../memory.mjs';
import { createItemNames } from '../item-names.mjs';
import { resolveCliDir, resolveRuntimeCliDir } from '../llm/home.mjs';
import { collectBridgeFiles } from '../../release/pack.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const BRIDGE_DIR = path.resolve(HERE, '..');
const REPORTS_1223_DIR = 'C:/Dev/.head/sessions/코어키퍼-AI-캐릭터/work/2026-12/2026-12-23-3층-구조-흉내시뮬/reports';
const WORLD_ID = 'e9c5e193243d3aa937c9c0b8864e2083';

const briefTpl = fs.readFileSync(path.join(BRIDGE_DIR, 'brief.md'), 'utf8');
const resolveBriefRaw = (withIndex = true) => {
  const t = briefTpl
    .replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, withIndex ? '$1' : '')
    .replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, withIndex ? '' : '$1');
  return withTimeHelp(t, '- when ago_min:');
};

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
  const raw = resolveBriefRaw(true);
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
    const raw = resolveBriefRaw(false);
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
    const raw = resolveBriefRaw(false);
    const MEMBERS = { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } };
    const table = { characters: { claude: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low' } } };
    const preflight = { check: async () => ({ found: true, login: true, subscriptionOk: true }) };
    const briefFor = (id) => raw.split('{{name}}').join(MEMBERS[id].name);
    const baseCfg = {
      aiPlayers: env.aiPlayers,
      memoryIndex: false,
      recall: true,
      recallBudget: { claude: 2 },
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
      call: async (m, sys, turn, sec, o) => { callsPure.push({ sys, turn, o }); return { ok: true, text: trickyReplyText, ms: 10, model: 'claude-sonnet-5-5', usage: { input: 100, output: 20 } }; },
      game: null, briefFor, busy: new Set(), preflight, log: (x) => logsPure.push(x), recallLog: () => {},
      lat: { claude: [] }, p90Sec: () => 10, DEADLINE_SEC: 120, selector: selectorPure,
    });

    const callsWiredOff = [];
    const logsWiredOff = [];
    const selectorWired = createSelector({ game: null, briefRaw: raw, cfg: baseCfg, logsDir: env.logsDir, multiMember: true });
    const surfaceOff = createSurfaceMultiturn({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg: baseCfg, table, briefRaw: raw });
    const strategyOff = createStrategy({ root: env.aiPlayers, logsDir: env.logsDir, home: env.home, cfg: baseCfg, table, llmCall: async () => ({ ok: false }) });
    const planWiredOff = createPlan({
      MEMBERS, cfg: baseCfg,
      call: async (m, sys, turn, sec, o) => { callsWiredOff.push({ sys, turn, o }); return { ok: true, text: trickyReplyText, ms: 10, model: 'claude-sonnet-5-5', usage: { input: 100, output: 20 } }; },
      game: null, briefFor, busy: new Set(), preflight, log: (x) => logsWiredOff.push(x), recallLog: () => {},
      lat: { claude: [] }, p90Sec: () => 10, DEADLINE_SEC: 120, selector: selectorWired, strategy: strategyOff, surface: surfaceOff,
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
      call: async (m, sys, turn, sec, o) => {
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
      lat: { claude: [] }, p90Sec: () => 10, DEADLINE_SEC: 120,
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
    assert.ok(capturedCalls[2].turn.includes('너의 검색 요청 (1/2)') || capturedCalls[2].turn.includes('검색은 더 할 수 없다'));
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
        body: { me: { hp: '190/190' }, maintain_options: ['[수리] 철 곡괭이 내구 20/100'] },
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
    assert.ok(r1.includes('공용 기지 시설·상자(team.base)로 편입된 장소: station:Anvil@2,1'), `base-promoted place must not claim destroyed:\n${r1}`);
    assert.ok(r1.includes('사라진 장소(places): ore:CopperOre@40,40: 없어짐(해제됨)'), `CopperOre must not be treated as capped by IronOre summary:\n${r1}`);
    assert.deepStrictEqual(applyStateDelta(basePrev.canonical, d1), baseCurr.canonical);

    // 2. Uncut Turn 1 report.state even when state.world.places > 2,500 chars, plus rejoin/restart/aux-fail/strategy-off rotations
    const raw = resolveBriefRaw(false);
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
      MEMBERS, cfg: { aiPlayers: env.aiPlayers, memoryIndex: false, recall: false },
      call: async () => ({ ok: true, text: 'JSON 생성 실패: recall_keep 형식을 확인할 수 없습니다', ms: 5, model: 'claude-sonnet-5-5', usage: { input: 10, output: 5 } }),
      game: null, briefFor: () => 'brief', busy: new Set(), preflight, log: () => {}, recallLog: () => {},
      lat: { claude: [] }, p90Sec: () => 5, DEADLINE_SEC: 120,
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
  } finally {
    env.cleanup();
  }
});
