// hub.test.mjs — unit and integration tests for Base Hub (hub.mjs, hub-store.mjs, hub-brief.md)
// and its wiring with strategy.mjs, plan.mjs, and protocol.mjs.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';
import { DEFAULT_KG, loadGame } from '../memstore.mjs';
import { createItemNames } from '../item-names.mjs';
import { makeTable } from '../llm/table.mjs';
import {
  HUB_INBOX_COOLDOWN_MS,
  HUB_PERIODIC_MS,
  MARK_OFF,
  checkHubConfig,
  createHub,
  loadHubBrief,
  resolveHubEntry,
} from '../hub.mjs';
import { HUB_LOG_FILE, HUB_SESSION_FILE, HUB_STATE_FILE, makeHostToken, shortHostHash } from '../hub-store.mjs';
import { createStrategy, freezeStrategyInput } from '../strategy.mjs';
import { createPlan } from '../plan.mjs';
import { makePlanBody, orderFact, goalFacts, worldFacts } from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const FALLBACK_KG = path.resolve(HERE, '..', '..', '..', '..', 'CoreKeeperModSDK', 'Tools', 'knowledge', 'data');
const KG_DIR = process.env.KG_DATA
  || (fs.existsSync(path.join(DEFAULT_KG, 'current.txt')) ? DEFAULT_KG : FALLBACK_KG);
const game = fs.existsSync(path.join(KG_DIR, 'current.txt')) ? loadGame(KG_DIR) : null;
assert.ok(game, `KG_DATA graph.json required (tried ${KG_DIR})`);
const itemNames = createItemNames(game);
const idOf = (name) => Number(game.byName.get(name).slice(2));

const W = 'a'.repeat(32);

test('1. resolveHubEntry, checkHubConfig & hub-brief.md policy checks', () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'hub-cfg-'));
  try {
    const table = makeTable({});

    // Default inherits claude upperStrategy entry with 1h cache backend and 50m periodic cadence
    const defEntry = resolveHubEntry({}, table, { logsDir: tmp });
    assert.equal(defEntry.on, true);
    assert.equal(defEntry.baseMember, 'claude');
    assert.equal(defEntry.way, 'claude-cli');
    assert.equal(defEntry.model, 'claude-opus-5-6');
    assert.equal(defEntry.effort, 'medium');
    assert.equal(defEntry.timeoutSec, 240);
    assert.equal(defEntry.periodicMs, HUB_PERIODIC_MS);

    // Switching only hub.way auto-resolves that backend's default model without modelWarning mismatch
    const openAiEntry = resolveHubEntry({ hub: { way: 'openai-api' } }, table, { logsDir: tmp });
    assert.equal(openAiEntry.way, 'openai-api');
    assert.equal(openAiEntry.model, 'gpt-6.2-sol');
    assert.equal(openAiEntry.periodicMs, 50 * 60_000, '30m cache backend still keeps 50m periodic cadence');
    assert.doesNotThrow(() => checkHubConfig({ hub: { way: 'openai-api' } }, table, { logsDir: tmp }));

    const geminiEntry = resolveHubEntry({ hub: { way: 'gemini-api', effort: 'high', timeoutSec: 180 } }, table, { logsDir: tmp });
    assert.equal(geminiEntry.way, 'gemini-api');
    assert.equal(geminiEntry.model, 'gemini-4-neon');
    assert.equal(geminiEntry.effort, 'high');
    assert.equal(geminiEntry.timeoutSec, 180);
    assert.equal(geminiEntry.periodicMs, 50 * 60_000);
    assert.doesNotThrow(() => checkHubConfig({ hub: { way: 'gemini-api', effort: 'high', timeoutSec: 180 } }, table, { logsDir: tmp }));

    // When claude is inactive, falls back to active 1h-cache priority (claude-cli > anthropic-api > codex-cli)
    const fallbackCfg = {
      upperStrategy: {
        on: true,
        members: ['gpt', 'gemini', 'grok'],
        byMember: {
          gpt: { way: 'openai-api', model: 'gpt-6.2-sol' },
          gemini: { way: 'anthropic-api', model: 'claude-opus-5-6', effort: 'high' },
          grok: { way: 'codex-cli', model: 'gpt-6.2-sol' },
        },
      },
    };
    const fbEntry = resolveHubEntry(fallbackCfg, table, { logsDir: tmp });
    assert.equal(fbEntry.on, true);
    assert.equal(fbEntry.baseMember, 'gemini');
    assert.equal(fbEntry.way, 'anthropic-api');
    assert.equal(fbEntry.model, 'claude-opus-5-6');
    assert.equal(fbEntry.effort, 'high');

    // Auto-disables when upperStrategy is off, active members == 0, or upper-strategy.off exists (unless cfg.hub.on === true)
    assert.equal(resolveHubEntry({ upperStrategy: false }, table, { logsDir: tmp }).on, false);
    assert.equal(resolveHubEntry({ upperStrategy: { on: false } }, table, { logsDir: tmp }).on, false);
    assert.equal(resolveHubEntry({ upperStrategy: { on: true, members: [] } }, table, { logsDir: tmp }).on, false);
    assert.equal(resolveHubEntry({ upperStrategy: false, hub: { on: true } }, table, { logsDir: tmp }).on, true);

    const stratOffPath = path.join(tmp, 'upper-strategy.off');
    fs.writeFileSync(stratOffPath, '');
    assert.equal(resolveHubEntry({}, table, { logsDir: tmp }).on, false);
    assert.equal(resolveHubEntry({ hub: { on: true } }, table, { logsDir: tmp }).on, true);
    const hubOffPath = path.join(tmp, MARK_OFF);
    fs.writeFileSync(hubOffPath, '');
    assert.equal(resolveHubEntry({ hub: { on: true } }, table, { logsDir: tmp }).on, false);
    fs.rmSync(hubOffPath, { force: true });
    fs.rmSync(stratOffPath, { force: true });

    // checkHubConfig rejects invalid shapes, unknown keys, bad timeoutSec, bad way, modelWarning mismatch, and bad effort
    assert.doesNotThrow(() => checkHubConfig({}, table));
    assert.doesNotThrow(() => checkHubConfig({ hub: false }, table));
    assert.doesNotThrow(() => checkHubConfig({ hub: { on: false } }, table));
    assert.throws(() => checkHubConfig({ hub: true }, table), /설정 hub: 객체가 아님/);
    assert.throws(() => checkHubConfig({ hub: { extraKey: 1 } }, table), /모르는 칸 extraKey/);
    assert.throws(() => checkHubConfig({ hub: { on: 'yes' } }, table), /설정 hub\.on: 불리언/);
    assert.throws(() => checkHubConfig({ hub: { timeoutSec: 20 } }, table), /30 이상의 정수/);
    assert.throws(() => checkHubConfig({ hub: { way: 'liquid-decision' } }, table), /모르는 방식/);
    assert.throws(() => checkHubConfig({ hub: { way: 'openai-api', model: 'claude-opus-5-6' } }, table), /모델 이름 같지 않음/);
    assert.throws(() => checkHubConfig({ hub: { way: 'claude-cli', effort: 'none' } }, table), /없는 강도/);

    // hub-brief.md factual tone check
    const brief = loadHubBrief();
    assert.ok(brief.length > 200);
    assert.ok(brief.includes('"tool": "game"') && brief.includes('"skip"') && brief.includes('"keep_skip"') && brief.includes('"review_at"') && brief.includes('"farm_request"') && brief.includes('"summary"'));
    assert.equal(brief.includes('말씀'), false);
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});

test('2. 3-tier scheduler: stock_ready guard at rev==0, 50m fixed cadence on 30m cache model, review_at persistence, minFoldSeq, and hub_out crash redrain', async () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'hub-sched-'));
  try {
    const aiRoot = path.join(tmp, 'AIPlayers');
    const logsDir = path.join(tmp, 'logs');
    fs.mkdirSync(logsDir, { recursive: true });
    let clock = 1_800_000_000_000;
    const table = makeTable({});
    // Configure 30m cache backend (openai-api) to also verify 50m periodic cadence stays 50m while session rotates after 28m TTL
    const cfg = {
      upperStrategy: { on: true, members: ['claude', 'gpt'], way: 'anthropic-api', model: 'claude-opus-5-6', effort: 'medium' },
      hub: { on: true, way: 'openai-api', effort: 'medium', timeoutSec: 120 },
    };

    const hubCalls = [];
    let nextHubReply = {
      skip: [{ item: '진흙 블록', resume_below: 200, why: '창고 900개' }],
      review_at: [{ item: '점토 블록', at: 400 }],
      summary: '원정 제외: 진흙 블록(<200)',
    };

    // Blocking gate for testing minFoldSeq during an active Hub LLM call
    let holdHubCall = null;
    const makeHub = () => createHub({
      root: aiRoot,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      now: () => clock,
      urgentDebounceMs: 45_000,
      wayReady: () => ({ ready: true }),
      llmCall: async (opts) => {
        hubCalls.push(opts);
        if (holdHubCall) await holdHubCall();
        return { ok: true, text: JSON.stringify(nextHubReply), usage: { input: 100, output: 30 } };
      },
    });

    let hub = makeHub();
    const obsSide = (stockReady, sharedStock = { WallDirtBlock: 900, WallClayBlock: 100 }, appliedRev = 0, released = []) => ({
      world: {
        known: true,
        farm: { hasWork: false },
        hub: { appliedRev, released, stockReady, sharedStock, gearNeeded: [] },
      },
    });

    // While rev === 0 and stock_ready === false, urgent + general inbox + afterPlan all wait (0 LLM calls)
    hub.submitRequest({ world: W, member: 'claude', at: 101, why: '과잉 블록 정리 건의', host_directed: true, host_unix: 1800000010, host_token: '1800000010:aa11bb22' });
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: obsSide(false) });
    clock += 60 * 60_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: obsSide(false) });
    assert.equal(hubCalls.length, 0, 'must not call Hub LLM before first stock_ready === true');

    // First stock_ready === true triggers initial rev=1 immediately and bundles waiting inbox item
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: obsSide(true) });
    const rInit = await hub.waitForIdle(W);
    assert.equal(rInit?.ok, true);
    assert.equal(rInit.rev, 1);
    assert.equal(hubCalls.length, 1);
    assert.ok(hubCalls[0].turn.includes('과잉 블록 정리 건의'));
    assert.equal(hub.store.readState(W).state.inbox.length, 0);

    // 30m cache model (openai-api): at +35m (> 28m TTL, < 50m periodic) with empty inbox -> NO periodic call!
    clock += 35 * 60_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: obsSide(true, { WallDirtBlock: 900, WallClayBlock: 100 }, 1) });
    await hub.waitForIdle(W);
    assert.equal(hubCalls.length, 1, '30m cache backend must NOT run periodic check at 35m (periodic cadence is fixed at 50m)');

    // At +50m total elapsed -> periodic_50m fires once (and rotates session cleanly since >28m TTL)
    clock += 15 * 60_000;
    nextHubReply = { keep_skip: true, summary: '원정 제외 유지: 진흙 블록(<200)' };
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: obsSide(true, { WallDirtBlock: 900, WallClayBlock: 100 }, 1) });
    const r50 = await hub.waitForIdle(W);
    assert.equal(r50?.ok, true);
    assert.equal(r50.rev, 2);
    assert.equal(hubCalls.length, 2);
    assert.ok(hubCalls[1].turn.includes('[직전 확정 중추 방침 복구]'));

    // review_at threshold reached (WallClayBlock 450 >= 400): persisted into disk inbox as member:'stock' & survives hub restart
    clock += 2 * 60_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: obsSide(true, { WallDirtBlock: 900, WallClayBlock: 450 }, 2) });
    const stAfterReviewHit = hub.store.readState(W).state;
    assert.equal(stAfterReviewHit.inbox.length, 1);
    assert.equal(stAfterReviewHit.inbox[0].member, 'stock');
    assert.ok(stAfterReviewHit.inbox[0].why.includes('점토 블록'));
    assert.equal(stAfterReviewHit.review_fired.WallClayBlock, 400);
    assert.equal(hubCalls.length, 2, '12m inbox cooldown not elapsed yet (only 2m since rev 2)');

    // Simulate bridge restart on same disk root: member:'stock' inbox item is still on disk and fires at +12m
    hub = makeHub();
    clock += 10 * 60_000; // total 12m since rev 2
    nextHubReply = {
      skip: [
        { item: '진흙 블록', resume_below: 200 },
        { item: '점토 블록', resume_below: 150 },
      ],
      summary: '진흙·점토 블록 제외',
    };
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: obsSide(true, { WallDirtBlock: 900, WallClayBlock: 450 }, 2) });
    const rReview = await hub.waitForIdle(W);
    assert.equal(rReview?.ok, true);
    assert.equal(rReview.rev, 3);
    assert.equal(hubCalls.length, 3);
    assert.ok(hubCalls[2].turn.includes('점토 블록'));

    // minFoldSeq protection: while Hub is running, a new request from the SAME member ('claude') must NOT overwrite taken seq
    hub.submitRequest({ world: W, member: 'claude', at: 201, why: '1차 안건(스냅샷 소비 대상)', host_directed: false, host_unix: 0 });
    const firstSeq = hub.store.readState(W).state.inbox[0].seq;
    clock += HUB_INBOX_COOLDOWN_MS;

    let releaseHold;
    const enteredCall = new Promise((resolve) => {
      holdHubCall = () => new Promise((rel) => {
        releaseHold = rel;
        resolve();
      });
    });

    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: obsSide(true, { WallDirtBlock: 900, WallClayBlock: 450 }, 3) });
    await enteredCall;

    // While Hub LLM is mid-flight, claude submits a 2nd request -> must allocate seq > firstSeq and remain in inbox after commit!
    const midEnq = hub.submitRequest({ world: W, member: 'claude', at: 202, why: '2차 안건(실행 중 도착 — 보존 필수)', host_directed: false, host_unix: 0 });
    assert.equal(midEnq.ok, true);
    assert.equal(midEnq.state.inbox.length, 2);
    assert.equal(midEnq.state.inbox[0].seq, firstSeq);
    assert.equal(midEnq.state.inbox[0].why, '1차 안건(스냅샷 소비 대상)');
    assert.ok(midEnq.state.inbox[1].seq > firstSeq);

    holdHubCall = null;
    releaseHold();
    const rMid = await hub.waitForIdle(W);
    assert.equal(rMid?.ok, true);
    const stAfterMid = hub.store.readState(W).state;
    assert.equal(stAfterMid.inbox.length, 1);
    assert.equal(stAfterMid.inbox[0].why, '2차 안건(실행 중 도착 — 보존 필수)');

    // Crash recovery redrain of strategy-state.json hub_out: zero loss and zero duplicate via drained_req_at
    fs.mkdirSync(path.join(aiRoot, W, 'gpt'), { recursive: true });
    fs.writeFileSync(path.join(aiRoot, W, 'gpt', 'strategy-state.json'), JSON.stringify({
      v: 1,
      rev: 1,
      latest_brief: { id: 's1', rev: 1, goal: '채굴', roadmap: [], why: '', done_when: '', cautions: [], free: '' },
      hub_out: { at: 999001, why: '크래시 직전 커밋된 미전달 건의', host_directed: false, host_unix: 0 },
    }, null, 1));

    const strategy = createStrategy({
      root: aiRoot,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      hub,
      llmCall: async () => ({ ok: true, text: '{"keep_goal":true}', usage: { input: 10, output: 5 } }),
      wayReady: () => ({ ready: true }),
      lastingOn: () => false,
    });
    const gptStateAfterBoot = JSON.parse(fs.readFileSync(path.join(aiRoot, W, 'gpt', 'strategy-state.json'), 'utf8'));
    assert.equal(gptStateAfterBoot.hub_out, null, 'startup setHub/createStrategy redrains leftover hub_out and clears it to null');
    const stAfterCrashDrain = hub.store.readState(W).state;
    assert.equal(stAfterCrashDrain.drained_req_at.gpt, 999001);
    assert.ok(stAfterCrashDrain.inbox.some((x) => x.member === 'gpt' && x.why === '크래시 직전 커밋된 미전달 건의'));

    // Re-submitting the exact same (member, at) is idempotent (duplicate: true, inbox count unchanged)
    const beforeCount = stAfterCrashDrain.inbox.length;
    const dupRes = hub.submitRequest({ world: W, member: 'gpt', at: 999001, why: '크래시 직전 커밋된 미전달 건의', host_directed: false, host_unix: 0 });
    assert.equal(dupRes.ok, true);
    assert.equal(dupRes.duplicate, true);
    assert.equal(hub.store.readState(W).state.inbox.length, beforeCount);
    void strategy;
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});

test('3. host speech watermark: 4-member staggered requests (before/during/after run) fire 45s urgent call once, restart & later identical speech work', async () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'hub-host-wm-'));
  try {
    const aiRoot = path.join(tmp, 'AIPlayers');
    const logsDir = path.join(tmp, 'logs');
    fs.mkdirSync(logsDir, { recursive: true });
    let clock = 1_810_000_000_000;
    const table = makeTable({});
    const cfg = {
      upperStrategy: { on: true, members: ['claude', 'gpt', 'gemini', 'grok'], way: 'anthropic-api', model: 'claude-opus-5-6', effort: 'medium' },
    };

    const hubCalls = [];
    let holdHub = null;
    const hub = createHub({
      root: aiRoot,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      now: () => clock,
      urgentDebounceMs: 45_000,
      wayReady: () => ({ ready: true }),
      llmCall: async (opts) => {
        hubCalls.push({ turn: opts.turn, at: clock });
        if (holdHub) await holdHub();
        return {
          ok: true,
          text: JSON.stringify({
            skip: [{ item: '구리 광석', resume_below: 100, why: '호스트 지시 반영' }],
            summary: '원정 제외: 구리 광석(<100)',
          }),
          usage: { input: 80, output: 20 },
        };
      },
    });

    const strategy = createStrategy({
      root: aiRoot,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      hub,
      now: () => clock,
      wayReady: () => ({ ready: true }),
      lastingOn: () => false,
      llmCall: async () => ({
        ok: true,
        text: JSON.stringify({
          keep_goal: false,
          goal: '탐험',
          roadmap: [],
          hub_request: { why: '호스트가 구리 광석 그만 주우라고 지시함', host_directed: true },
        }),
        usage: { input: 40, output: 15 },
      }),
    });

    const sideReady = (rev = 0) => ({
      world: {
        known: true,
        farm: { hasWork: false },
        hub: { appliedRev: rev, released: [], stockReady: true, sharedStock: { CopperOre: 500 }, gearNeeded: [] },
      },
    });

    // Initial run -> rev 1
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady(0) });
    await hub.waitForIdle(W);
    assert.equal(hubCalls.length, 1);

    // False alarm check: member sets host_directed:true WITHOUT any new host chat/order -> downgraded to host_verified:false (12m inbox)
    clock += 60_000;
    const frozenFalseAlarm = freezeStrategyInput({
      ctx: null,
      side: sideReady(1),
      game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
      report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '100/100', tile: '0,0' } }, world: {} } },
      reportId: 2,
      reportUnix: Math.floor(clock / 1000),
      recvAt: clock,
      reasons: ['periodic'],
      lastingEnabled: false,
    });
    await strategy.runOnce(frozenFalseAlarm, { sync: true });
    assert.equal(hub.store.readState(W).state.inbox[0].host_verified, false, 'no fresh host speech -> must be downgraded to general inbox');
    clock += 50_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady(1) });
    assert.equal(hubCalls.length, 1, 'unverified request must not trigger 45s urgent call');

    // Host speaks at unix = 1810000500: "구리 광석은 이제 그만 주워"
    const hostUnix1 = 1810000500;
    const hostSpeech1 = '구리 광석은 이제 그만 주워';
    const tok1 = makeHostToken(hostUnix1, shortHostHash(hostSpeech1));

    const runMemberForHost = async (member, memberName) => {
      const frozen = freezeStrategyInput({
        ctx: null,
        side: {
          ...sideReady(1),
          goal: {
            known: true,
            orders: new Map([[1, { id: 1, state: '받음', text: hostSpeech1, is_cmd: false, ago_s: 2, unix: hostUnix1, goal: null }]]),
          },
        },
        game, itemNames, root: aiRoot, world: W, member, memberName,
        report: {
          wake: { trigger: 'host_said' },
          timeline: [{ id: 10, kind: 'chat', host: true, ago_s: 2, text: hostSpeech1 }],
          state: { work: {}, body: { me: { hp: '100/100', tile: '0,0' } }, world: {} },
        },
        reportId: 3,
        reportUnix: hostUnix1 + 2,
        recvAt: clock,
        reasons: ['periodic'],
        lastingEnabled: false,
      });
      return strategy.runOnce(frozen, { sync: true });
    };

    // 1) Claude submits at T+0 -> host_verified: true, 45s debounce starts (no immediate call yet!)
    await runMemberForHost('claude', 'Claude');
    assert.equal(hub.store.readState(W).state.inbox.find((x) => x.member === 'claude')?.host_verified, true);
    assert.equal(hubCalls.length, 1);

    // 2) GPT submits 15s later (T+15s, inside 45s debounce) -> merged into the same upcoming 45s run
    clock += 15_000;
    await runMemberForHost('gpt', 'ChatGPT');
    assert.equal(hubCalls.length, 1);

    // 3) At T+45s, urgent call starts! Hold it mid-flight while Gemini submits for the SAME hostUnix1
    clock += 30_000;
    let releaseUrgent;
    const urgentStarted = new Promise((resolve) => {
      holdHub = () => new Promise((rel) => {
        releaseUrgent = rel;
        resolve();
      });
    });
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady(1) });
    await urgentStarted;
    assert.equal(hubCalls.length, 2, '45s debounce fired urgent call #1');
    assert.ok(hubCalls[1].turn.includes('Claude') && hubCalls[1].turn.includes('ChatGPT'));

    // Gemini arrives DURING Hub execution with the exact same hostUnix1 -> preserved via minFoldSeq, downgraded to host_verified: false!
    clock += 5_000;
    await runMemberForHost('gemini', 'Gemini');
    const stMid = hub.store.readState(W).state;
    const gemItem = stMid.inbox.find((x) => x.member === 'gemini');
    assert.ok(gemItem, 'Gemini mid-flight request must be preserved in inbox');
    assert.equal(gemItem.host_verified, false, 'same host speech as activeSnapHostUnix must be downgraded immediately');

    holdHub = null;
    releaseUrgent();
    await hub.waitForIdle(W);

    // 4) Grok arrives 2 minutes AFTER commit for the SAME hostUnix1 -> downgraded to host_verified: false, NO 2nd urgent call!
    clock += 120_000;
    await runMemberForHost('grok', 'Grok');
    const stAfterGrok = hub.store.readState(W).state;
    assert.equal(stAfterGrok.last_host_unix, hostUnix1);
    assert.ok(stAfterGrok.last_host_tokens.includes(tok1));
    assert.equal(stAfterGrok.inbox.every((x) => x.host_verified === false), true);
    clock += 60_000;
    hub.afterPlan({ world: W, member: 'grok', report: { state: { world: {} } }, side: sideReady(2) });
    await hub.waitForIdle(W);
    assert.equal(hubCalls.length, 2, 'same host speech across 4 staggered peers must trigger urgent call EXACTLY ONCE');

    // 5) Same-second DIFFERENT host utterance (hostUnix1, different text/token) -> recognized as host_verified: true!
    const diffSameSecEnq = hub.submitRequest({
      world: W,
      member: 'claude',
      at: clock + 1,
      why: '같은 초 다른 호스트 발화',
      host_directed: true,
      host_unix: hostUnix1,
      host_token: makeHostToken(hostUnix1, shortHostHash('점토 블록도 빼줘')),
    });
    assert.equal(diffSameSecEnq.hostVerified, true, 'distinct token in same second must be verified');
    clock += 45_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady(2) });
    await hub.waitForIdle(W);
    assert.equal(hubCalls.length, 3);

    // 6) Game restart (small chat/event ID = 1) + LATER timestamp with IDENTICAL sentence ("구리 광석은 이제 그만 주워") -> verified again!
    const hostUnixLater = hostUnix1 + 600;
    const laterSameWords = hub.submitRequest({
      world: W,
      member: 'claude',
      at: clock + 10,
      why: '재접속 뒤 같은 문장 재지시',
      host_directed: true,
      host_unix: hostUnixLater,
      host_token: makeHostToken(hostUnixLater, shortHostHash(hostSpeech1)),
    });
    assert.equal(laterSameWords.hostVerified, true, 'same wording at a newer unix timestamp after restart must be verified');
    clock += 45_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady(3) });
    await hub.waitForIdle(W);
    assert.equal(hubCalls.length, 4);
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});

test('4. 35-turn unbounded game tool loop, repeat guard, wrapReserveMs deadline, snapshot fields (explore_angle, merged open_orders, shared_stock, gear_needed), keep_skip released latch & codex session protection', async () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'hub-tools-'));
  try {
    const aiRoot = path.join(tmp, 'AIPlayers');
    const logsDir = path.join(tmp, 'logs');
    fs.mkdirSync(logsDir, { recursive: true });
    let clock = 1_820_000_000_000;
    const table = makeTable({});
    const cfg = {
      upperStrategy: { on: true, members: ['claude', 'gpt', 'gemini', 'grok'], way: 'codex-cli', model: 'gpt-6.2-sol', effort: 'medium' },
      hub: { on: true, way: 'codex-cli', model: 'gpt-6.2-sol', effort: 'medium', timeoutSec: 240 },
    };

    // Prepare 4-member disk files: known.json, strategy-state.json (explore_angle + disk open_orders), gear-sets.json, bases.json, base-plan.json, lasting.json
    const openItems = ['WallDirtBlock', 'WallClayBlock', 'WallStoneBlock', 'CopperOre', 'CopperBar', 'TinOre', 'IronOre', 'IronBar', 'IronHelm', 'CopperAnvil', 'Furnace', 'AlchemyTable', 'HeartBerrySeed', 'HeartBerry', 'CarrockSeed', 'Carrock', 'Wood', 'Fiber', 'Torch', 'HealingPotion'];
    for (const m of ['claude', 'gpt', 'gemini', 'grok']) {
      fs.mkdirSync(path.join(aiRoot, W, m), { recursive: true });
      fs.writeFileSync(path.join(aiRoot, W, m, 'known.json'), JSON.stringify({
        seenId: openItems.map(idOf),
        heldId: openItems.map(idOf),
      }));
    }
    // gpt has not sent /v1/plan since boot: its open_orders & explore_angle live on disk in strategy-state.json
    fs.writeFileSync(path.join(aiRoot, W, 'gpt', 'strategy-state.json'), JSON.stringify({
      v: 1,
      rev: 2,
      latest_brief: { id: 's2', rev: 2, goal: '북동쪽 철 광맥 개척', roadmap: ['철 광석 40개 채굴', '철 주괴 제련'] },
      explore_angle: { v: 45, at: clock - 10_000, at_text: '12:00' },
      open_orders: [
        { id: 7, state: '받음', text: '철 투구 재료는 꼭 챙겨 와', unix: 1820000010, line: 'shared-line-7' },
        { id: 8, state: '따름', text: '북동쪽 통로 정찰해 줘', unix: 1820000020, line: 'gpt-only-8' },
      ],
    }, null, 1));
    fs.writeFileSync(path.join(aiRoot, W, 'claude', 'gear-sets.json'), JSON.stringify({
      version: 1,
      sets: [{ name: '원정전투', preset: 0, default: true, parts: { head: 'IronHelm', chest: 'IronBreastArmor', legs: 'IronPantsArmor' }, weapon: 'IronSword' }],
    }));
    fs.writeFileSync(path.join(aiRoot, W, 'bases.json'), JSON.stringify({
      version: 1,
      main: { x: 12, y: -8, set: 1820000000, by: '호스트' },
      outposts: [],
    }));
    fs.writeFileSync(path.join(aiRoot, W, 'base-plan.json'), JSON.stringify({
      v: 1,
      bases: [],
      pref_seq: 1,
      pref_base: { x: 12, y: -8 },
      prefs: [{ id: 'p1', text: '밭에는 HeartBerrySeed와 CarrockSeed 위주로 심어 줘' }],
    }));
    fs.writeFileSync(path.join(aiRoot, W, 'lasting.json'), JSON.stringify({
      v: 1,
      world: W,
      seq: 1,
      direction: { text: '철 장비 세트를 맞추며 북동쪽 탐험 확장', by: 'claude', at: 1820000000 },
      members: { claude: { standing: [{ id: 's1', text: '기지 제련과 연금술 보급 담당' }] } },
    }));

    // Build 35 distinct game tool queries (> 32 turns!) to prove zero arbitrary MAX_HUB_TOOL_TURNS cap
    const distinctQueries = [
      ...openItems.map((id) => ({ op: 'uses', target: itemNames.displayOf(id) })),
      ...openItems.slice(0, 12).map((id) => ({ op: 'how', target: itemNames.displayOf(id) })),
      { op: 'station', target: itemNames.displayOf('CopperAnvil') },
      { op: 'find', target: '방어' },
      { op: 'rule', target: '농사' },
    ];
    assert.equal(distinctQueries.length, 35);

    let turnIdx = 0;
    const seenTurns = [];
    let sawPreResumeForceFresh = false;
    let mode = '35_turns';

    const hub = createHub({
      root: aiRoot,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      now: () => clock,
      wrapReserveMs: 35_000,
      wayReady: () => ({ ready: true }),
      llmCall: async (opts) => {
        seenTurns.push(opts);
        const sessPath = path.join(aiRoot, W, HUB_SESSION_FILE);
        if (opts.session?.resumeId && fs.existsSync(sessPath)) {
          const onDiskSess = JSON.parse(fs.readFileSync(sessPath, 'utf8'));
          if (onDiskSess.force_fresh_next === true) sawPreResumeForceFresh = true;
        }
        if (mode === '35_turns') {
          if (turnIdx < distinctQueries.length) {
            const q = distinctQueries[turnIdx++];
            // Alternate between queries array, calls array, and single tool object schemas
            const payload = turnIdx % 3 === 0
              ? { tool: 'game', op: q.op, target: q.target }
              : (turnIdx % 2 === 0 ? { tool: 'game', calls: [q] } : { tool: 'game', queries: [q] });
            return { ok: true, session_id: 'codex-thread-hub-1', text: JSON.stringify(payload), usage: { input: 200, cached: 150, output: 20 } };
          }
          return {
            ok: true,
            session_id: 'codex-thread-hub-1',
            text: JSON.stringify({
              skip: [
                { item: '진흙 블록', resume_below: 300, why: '창고 950개' },
                { item: '구리 광석', resume_below: 100, why: '창고 500개' },
              ],
              summary: '원정 제외: 진흙 블록(<300)·구리 광석(<100)',
            }),
            usage: { input: 250, cached: 180, output: 40 },
          };
        }
        if (mode === 'keep_skip_delta') {
          return {
            ok: true,
            session_id: 'codex-thread-hub-1',
            text: JSON.stringify({
              keep_skip: true,
              summary: '원정 제외 유지(구리 광석 자동 해제 유지)',
            }),
            usage: { input: 180, cached: 160, output: 25 },
          };
        }
        if (mode === 'repeat_guard') {
          if (opts.turn.includes('[조회 반복 종료]')) {
            return { ok: true, session_id: 'codex-thread-hub-1', text: JSON.stringify({ keep_skip: true }), usage: { input: 100, output: 15 } };
          }
          return {
            ok: true,
            session_id: 'codex-thread-hub-1',
            text: JSON.stringify({ tool: 'game', queries: [{ op: 'uses', target: '구리 광석' }] }),
            usage: { input: 100, output: 15 },
          };
        }
        if (mode === 'deadline_wrap') {
          if (opts.turn.includes('[마감 안내]')) {
            return { ok: true, session_id: 'codex-thread-hub-1', text: JSON.stringify({ skip: [] }), usage: { input: 100, output: 15 } };
          }
          clock += 210_000; // leave <= 35_000ms (wrapReserveMs) before 240s deadline
          return {
            ok: true,
            session_id: 'codex-thread-hub-1',
            text: JSON.stringify({ tool: 'game', op: 'how', target: '구리 주괴' }),
            usage: { input: 100, output: 15 },
          };
        }
        return { ok: true, text: JSON.stringify({ keep_skip: true }) };
      },
    });

    // Claude sends live /v1/plan observation sharing line 'shared-line-7' with disk-only GPT
    const claudeOrders = new Map([
      [1, { id: 1, state: '받음', text: '철 투구 재료는 꼭 챙겨 와', is_cmd: false, ago_s: 5, unix: 1820000010, line: 'shared-line-7', goal: null }],
    ]);
    hub.afterPlan({
      world: W,
      member: 'claude',
      report: {
        state: {
          world: {
            places: ['station:AlchemyTable@13,-8 제작대, 1칸'],
            farm: { plots: 16, ripe: 4, growing: 10, empty: 2, water_can: true, plan: 'HeartBerrySeed 16칸', seeds: 'HeartBerrySeed 3', seeds_in_chests: 'CarrockSeed 5', dry: 0 },
          },
        },
      },
      side: {
        goal: { known: true, orders: claudeOrders },
        world: {
          known: true,
          farm: { hasWork: true, deep: { applied: 0, plan_why: '체력 회복 확보', plan_at: 1819999900, expand_status: 'none', expand_why: '' } },
          hub: {
            appliedRev: 0,
            released: [],
            stockReady: true,
            sharedStock: { WallDirtBlock: 950, CopperOre: 500 },
            gearNeeded: ['IronHelm'],
          },
        },
      },
    });

    const r35 = await hub.waitForIdle(W);
    assert.equal(r35?.ok, true);
    assert.equal(r35.rev, 1);
    assert.equal(r35.toolCalls, 35);
    assert.equal(r35.rounds, 36);

    // Verify all 8 snapshot sections in Turn 1 prompt (Korean names, st.explore_angle, merged open_orders, shared_stock, gear_needed, prefs)
    const firstPrompt = seenTurns[0].turn;
    assert.ok(firstPrompt.includes('북동(45°)'), 'must include st.explore_angle from strategy-state.json');
    assert.ok(firstPrompt.includes('[Claude:받음, ChatGPT:받음] "철 투구 재료는 꼭 챙겨 와"'), 'must merge live + disk open_orders grouped by line');
    assert.ok(firstPrompt.includes('[ChatGPT:따름] "북동쪽 통로 정찰해 줘"'), 'must include disk-only member open_orders on first Hub call');
    assert.ok(firstPrompt.includes(`${itemNames.displayOf('WallDirtBlock')} ×950`));
    assert.ok(firstPrompt.includes(itemNames.displayOf('IronHelm')), 'must include world_facts.hub.gear_needed & gear-sets.json in Korean');
    assert.ok(firstPrompt.includes(itemNames.displayOf('HeartBerrySeed')), 'must translate base-plan.json prefs');
    assert.equal(seenTurns[0].session?.cacheTtl, '1h');
    assert.deepEqual(hub.activeCliSessionIds(), ['codex-thread-hub-1'], 'activeCliSessionIds protects codex-cli hub thread');
    const sessAfter1 = JSON.parse(fs.readFileSync(path.join(aiRoot, W, HUB_SESSION_FILE), 'utf8'));
    assert.equal(Boolean(sessAfter1.force_fresh_next), false);

    // Mod reports auto-release of CopperOre (stock dropped 500 -> 85 < 100); summaryForMember immediately shows 자동 해제됨
    clock += 10 * 60_000;
    hub.afterPlan({
      world: W,
      member: 'claude',
      report: { state: { world: {} } },
      side: {
        goal: { known: true, orders: claudeOrders },
        world: {
          known: true,
          farm: { hasWork: false },
          hub: {
            appliedRev: 1,
            released: ['CopperOre'],
            stockReady: true,
            sharedStock: { WallDirtBlock: 960, CopperOre: 85 },
            gearNeeded: ['IronHelm'],
          },
        },
      },
    });
    const sumLine = hub.summaryForMember(W, 'claude');
    assert.ok(sumLine.includes('자동 해제됨') && sumLine.includes(itemNames.displayOf('CopperOre')));

    // Turn 2 (periodic_50m within 58m 1h cache TTL): incremental delta prompt + CLI resume pre-guard + keep_skip:true preserves released!
    clock += 40 * 60_000; // total 50m since rev 1 (< 58m TTL)
    mode = 'keep_skip_delta';
    const prevCallsLen = seenTurns.length;
    hub.afterPlan({
      world: W,
      member: 'claude',
      report: { state: { world: {} } },
      side: {
        goal: { known: true, orders: claudeOrders },
        world: {
          known: true,
          farm: { hasWork: false },
          hub: {
            appliedRev: 1,
            released: ['CopperOre'],
            stockReady: true,
            sharedStock: { WallDirtBlock: 960, CopperOre: 85 },
            gearNeeded: ['IronHelm'],
          },
        },
      },
    });
    const rKeep = await hub.waitForIdle(W);
    assert.equal(rKeep?.ok, true);
    assert.equal(rKeep.rev, 2);
    assert.equal(sawPreResumeForceFresh, true, 'writePreResumeGuard must persist force_fresh_next:true on disk before resuming CLI');
    const deltaTurn = seenTurns[prevCallsLen].turn;
    assert.equal(seenTurns[prevCallsLen].session?.resumeId, 'codex-thread-hub-1');
    assert.ok(deltaTurn.includes('창고 재고 변경분:'), 'Turn 2 within TTL sends incremental stock delta');
    assert.ok(deltaTurn.includes('자동 해제됨'), 'Turn 2 delta reflects mod auto-released CopperOre');

    const stRev2 = hub.store.readState(W).state;
    assert.equal(stRev2.keep_skip, true);
    assert.deepEqual(stRev2.released, ['CopperOre'], 'keep_skip:true must preserve mod auto-released latch');
    const replyRev2 = hub.hubReply({ world: W, appliedRev: 1, farmApplied: 0 });
    assert.equal(replyRev2.rev, 2);
    assert.equal(replyRev2.keep_skip, true);
    assert.equal(replyRev2.skip.length, 2);

    // Repeat guard check (1st repeat warning -> 2nd repeat wrap turn -> final JSON)
    mode = 'repeat_guard';
    const rRep = await hub.runOnce(W, 'manual_repeat_test');
    assert.equal(rRep?.ok, true);
    assert.equal(rRep.toolCalls, 1);
    assert.equal(rRep.rounds, 4);

    // wrapReserveMs deadline check (remaining <= 35s switches to wrapped final turn)
    mode = 'deadline_wrap';
    const rWrap = await hub.runOnce(W, 'manual_wrap_test');
    assert.equal(rWrap?.ok, true);
    assert.equal(rWrap.rev, 4);
    assert.deepEqual(hub.store.readState(W).state.skip, []);
    assert.deepEqual(hub.store.readState(W).state.released, [], 'new skip array resets released latch');

    // Verify hub.jsonl audit log lines
    const logLines = fs.readFileSync(path.join(aiRoot, W, HUB_LOG_FILE), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
    assert.equal(logLines.length, 4);
    assert.equal(logLines[0].tool_calls, 35);
    assert.equal(logLines[1].is_delta, true);
    assert.equal(fs.existsSync(path.join(aiRoot, W, HUB_STATE_FILE)), true);

    // Verify plan.mjs envelope includes hub alongside surface parse error and keeps recall_summary last
    const planFn = createPlan({
      MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } },
      cfg: { aiPlayers: aiRoot, recall: false },
      game,
      briefFor: () => '너는 Claude다.',
      busy: new Set(),
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
      log: () => {},
      recallLog: () => {},
      hub,
      call: async () => ({ ok: true, text: 'not-valid-json', ms: 5, model: 'm', effort: 'low', usage: { input: 10, output: 5 } }),
    });
    const pBody = makePlanBody({
      member: 'claude',
      world: W,
      report_id: 99,
      goal_rev: 1,
      world_facts: {
        ...worldFacts(),
        hub: { applied_rev: 3, released: [], stock_ready: true, shared_stock: { WallDirtBlock: 960 }, gear_needed: [] },
      },
      goal_facts: goalFacts({ orders: [orderFact(1, '받음', '테스트')] }),
    });
    const pRes = await planFn(pBody, clock);
    assert.equal(pRes.status, 200);
    assert.equal(pRes.out.error, 'parse');
    assert.equal(pRes.out.hub?.on, true);
    assert.equal(pRes.out.hub?.rev, 4);
    assert.deepEqual(pRes.out.hub?.skip, []);
    assert.equal(Object.keys(pRes.out).slice(-2).join(','), 'hub,recall_summary');
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});

test('5. validation retry on unknown item names & failure backoff (30s -> 120s -> 300s, 10m login) preserve rev/inbox without loss', async () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'hub-err-'));
  try {
    const aiRoot = path.join(tmp, 'AIPlayers');
    const logsDir = path.join(tmp, 'logs');
    fs.mkdirSync(logsDir, { recursive: true });
    let clock = 1_830_000_000_000;
    const table = makeTable({});
    const cfg = { upperStrategy: { on: true, members: ['claude'], way: 'anthropic-api', model: 'claude-opus-5-6', effort: 'medium' } };

    let scenario = 'fail_parse';
    let callCount = 0;
    const hub = createHub({
      root: aiRoot,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      now: () => clock,
      wayReady: () => ({ ready: true }),
      llmCall: async ({ turn }) => {
        callCount++;
        if (scenario === 'fail_parse') {
          return { ok: true, text: 'not json at all', usage: { input: 20, output: 5 } };
        }
        if (scenario === 'fail_login') {
          return { ok: false, error: 'login', detail: 'Not logged in' };
        }
        if (scenario === 'retry_item') {
          if (!turn.includes('[품목·형식 오류]')) {
            return { ok: true, text: JSON.stringify({ skip: [{ item: 'BogusUnknownItem', resume_below: 10 }] }), usage: { input: 30, output: 10 } };
          }
          return { ok: true, text: JSON.stringify({ skip: [{ item: '진흙 블록', resume_below: 250 }] }), usage: { input: 30, output: 10 } };
        }
        return { ok: true, text: JSON.stringify({ keep_skip: true }) };
      },
    });

    const sideReady = () => ({
      world: {
        known: true,
        farm: { hasWork: false },
        hub: { appliedRev: 0, released: [], stockReady: true, sharedStock: { WallDirtBlock: 800 }, gearNeeded: [] },
      },
    });

    // Submit an inbox item and fail 1st time -> rev stays 0, inbox preserved, 30s backoff set
    hub.submitRequest({ world: W, member: 'claude', at: 1, why: '건의 보존 확인', host_directed: false, host_unix: 0 });
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady() });
    const f1 = await hub.waitForIdle(W);
    assert.equal(f1?.ok, false);
    assert.equal(callCount, 2, '1st parse error triggers 1 format retry before failing');
    assert.equal(hub.store.readState(W).state.rev, 0);
    assert.equal(hub.store.readState(W).state.inbox.length, 1);

    // At +20s (< 30s backoff): no call
    clock += 20_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady() });
    assert.equal(callCount, 2);

    // At +30s: 2nd failure -> 120s backoff
    clock += 10_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady() });
    const f2 = await hub.waitForIdle(W);
    assert.equal(f2?.ok, false);
    assert.equal(callCount, 4);

    clock += 110_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady() });
    assert.equal(callCount, 4, 'still inside 120s backoff');

    // At +120s: login error -> 10m backoff
    clock += 10_000;
    scenario = 'fail_login';
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady() });
    const fLogin = await hub.waitForIdle(W);
    assert.equal(fLogin?.ok, false);
    assert.equal(fLogin?.error, 'login');
    assert.equal(callCount, 5);

    clock += 9 * 60_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady() });
    assert.equal(callCount, 5, 'still inside 10m login backoff');

    // After 10m: validation retry recovers BogusUnknownItem -> 진흙 블록 (WallDirtBlock) and consumes inbox!
    clock += 60_000;
    scenario = 'retry_item';
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: sideReady() });
    const rOk = await hub.waitForIdle(W);
    assert.equal(rOk?.ok, true);
    assert.equal(rOk.rev, 1);
    assert.equal(rOk.rounds, 2);
    assert.deepEqual(hub.store.readState(W).state.skip, [{ item: 'WallDirtBlock', resume_below: 250 }]);
    assert.equal(hub.store.readState(W).state.inbox.length, 0);
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});

test('6. not_ready (spawn/login) & early store/guard failure backoff prevent microtask spin while keeping /v1/plan responsive & hubReply on:true', async () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'hub-notready-'));
  try {
    const aiRoot = path.join(tmp, 'AIPlayers');
    const logsDir = path.join(tmp, 'logs');
    fs.mkdirSync(logsDir, { recursive: true });
    let clock = 1_840_000_000_000;
    const table = makeTable({});
    const cfg = { upperStrategy: { on: true, members: ['claude'], way: 'claude-cli', model: 'claude-opus-5-6', effort: 'medium' } };

    let wayState = { ready: false, reason: 'spawn' };
    let wayReadyCalls = 0;
    let recheckCalls = 0;
    let llmCalls = 0;

    const hub = createHub({
      root: aiRoot,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      now: () => clock,
      wayReady: () => {
        wayReadyCalls++;
        return wayState;
      },
      wayRecheck: async () => {
        recheckCalls++;
      },
      llmCall: async () => {
        llmCalls++;
        return {
          ok: true,
          session_id: 'cli-sess-nr-1',
          text: JSON.stringify({
            skip: [{ item: '진흙 블록', resume_below: 300, why: '과잉' }],
            farm_request: { why: '원기 베리 빈칸 파종 요청' },
            summary: '원정 중 진흙 블록은 줍지 않음(하한 미만이면 자동 해제)',
          }),
          usage: { input: 40, output: 20 },
        };
      },
    });

    const planFn = createPlan({
      MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } },
      cfg: { aiPlayers: aiRoot, recall: false },
      game,
      briefFor: () => '너는 Claude다.',
      busy: new Set(),
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
      log: () => {},
      recallLog: () => {},
      hub,
      call: async () => ({
        ok: true,
        text: JSON.stringify({ decision: 'hold', for: { report: 1, goal_rev: 1 }, why: '대기' }),
        ms: 5,
        model: 'm',
        effort: 'low',
        usage: { input: 10, output: 5 },
      }),
    });

    const mkBody = (reportId, appliedRev = 0) => makePlanBody({
      member: 'claude',
      world: W,
      report_id: reportId,
      goal_rev: 1,
      world_facts: {
        ...worldFacts(),
        hub: { applied_rev: appliedRev, released: [], stock_ready: true, shared_stock: { WallDirtBlock: 900 }, gear_needed: [] },
      },
      goal_facts: goalFacts(),
    });

    // (a) wayReady returns { ready: false, reason: 'spawn' }: 1 attempt -> 10m backoff, 0 rechecks, /v1/plan returns immediately with hub.on === true!
    const pSpawn = await planFn(mkBody(1), clock);
    const idleSpawn = await hub.waitForIdle(W);
    assert.equal(pSpawn.status, 200);
    assert.equal(pSpawn.out.ok, true);
    assert.deepEqual(pSpawn.out.hub, { on: true, rev: 0 });
    assert.equal(idleSpawn === null || idleSpawn?.error === 'not_ready', true);
    assert.equal(recheckCalls, 0, 'spawn not_ready must not call wayRecheck');
    assert.equal(llmCalls, 0);
    const callsAfterSpawn = wayReadyCalls;
    clock += 60_000; // still inside 10m spawn backoff
    const pSpawn2 = await planFn(mkBody(1), clock);
    assert.equal(pSpawn2.status, 200);
    assert.equal(wayReadyCalls, callsAfterSpawn, 'backoff prevents re-entering executeHubRefresh during spawn backoff');

    // (b) After 10m backoff, wayReady returns { ready: false, reason: 'login' }: 1 recheck attempt -> 10m backoff, no spin!
    clock += 10 * 60_000;
    wayState = { ready: false, reason: 'login' };
    const pLogin = await planFn(mkBody(1), clock);
    await hub.waitForIdle(W);
    assert.equal(pLogin.status, 200);
    assert.equal(recheckCalls, 1, 'login not_ready rechecks once and stops in backoff');
    assert.equal(llmCalls, 0);
    clock += 5 * 60_000;
    await planFn(mkBody(1), clock);
    assert.equal(recheckCalls, 1, 'still inside 10m login backoff');

    // (c) Backend becomes ready -> commits rev 1 with skip + farm_request
    clock += 6 * 60_000;
    wayState = { ready: true };
    await planFn(mkBody(1), clock);
    const rCommitted = await hub.waitForIdle(W);
    assert.equal(rCommitted?.ok, true);
    assert.equal(rCommitted?.rev, 1);
    assert.equal(llmCalls, 1);

    // (d) Backend temporarily loses readiness ({ ready: false, reason: 'login' }): hubReply MUST keep { on: true, rev: 1, skip, farm_request }!
    wayState = { ready: false, reason: 'login' };
    const replyWhileNotReady = hub.hubReply({ world: W, appliedRev: 0, farmApplied: 0 });
    assert.equal(replyWhileNotReady.on, true, 'temporary !isEntryReady() must NOT emit on:false');
    assert.equal(replyWhileNotReady.rev, 1);
    assert.deepEqual(replyWhileNotReady.skip, [{ item: 'WallDirtBlock', resume_below: 300 }]);
    assert.equal(replyWhileNotReady.farm_request?.why, '원기 베리 빈칸 파종 요청');

    // Only explicit hub off (hub.off file or config off) emits { on: false }
    const offFile = path.join(logsDir, MARK_OFF);
    fs.writeFileSync(offFile, '');
    assert.deepEqual(hub.hubReply({ world: W, appliedRev: 0, farmApplied: 0 }), { on: false });
    fs.rmSync(offFile, { force: true });
    assert.equal(hub.hubReply({ world: W, appliedRev: 1, farmApplied: 0 }).on, true);

    // (e) Early session read IO error (hub-session.json replaced by a directory) sets 30s backoff instead of spinning
    wayState = { ready: true };
    const sessPath = path.join(aiRoot, W, HUB_SESSION_FILE);
    fs.rmSync(sessPath, { force: true });
    fs.mkdirSync(sessPath, { recursive: true });
    clock += 60 * 60_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: { world: { known: true, farm: { hasWork: false }, hub: { appliedRev: 1, released: [], stockReady: true, sharedStock: { WallDirtBlock: 900 }, gearNeeded: [] } } } });
    const fSessIo = await hub.waitForIdle(W);
    assert.equal(fSessIo?.ok, false);
    assert.equal(fSessIo?.error, 'store_read');
    assert.equal(llmCalls, 1, 'session read IO error backs off after 1 attempt without spinning');
    fs.rmSync(sessPath, { recursive: true, force: true });
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});

test('7. stock_ready:false at rev>0 holds empty periodic check, preserves prevSnap.sharedStock on urgent/inbox runs without false 0(-N) delta, and recovers cleanly', async () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'hub-unready-stock-'));
  try {
    const aiRoot = path.join(tmp, 'AIPlayers');
    const logsDir = path.join(tmp, 'logs');
    fs.mkdirSync(logsDir, { recursive: true });
    let clock = 1_850_000_000_000;
    const table = makeTable({});
    const cfg = { upperStrategy: { on: true, members: ['claude'], way: 'claude-cli', model: 'claude-opus-5-6', effort: 'medium' } };

    const prompts = [];
    const hub = createHub({
      root: aiRoot,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      now: () => clock,
      urgentDebounceMs: 45_000,
      wayReady: () => ({ ready: true }),
      llmCall: async ({ turn }) => {
        prompts.push(turn);
        return {
          ok: true,
          session_id: 'cli-stock-preserve-1',
          text: JSON.stringify({
            skip: [{ item: '진흙 블록', resume_below: 300, why: '창고 950개' }],
            summary: '원정 제외: 진흙 블록(<300)',
          }),
          usage: { input: 100, output: 25 },
        };
      },
    });

    const mkSide = (stockReady, sharedStock, appliedRev = 1) => ({
      world: {
        known: true,
        farm: { hasWork: false },
        hub: { appliedRev, released: [], stockReady, sharedStock, gearNeeded: [] },
      },
    });

    // Turn 1: initial confirmed stock (WallDirtBlock: 950, CopperOre: 120)
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: mkSide(true, { WallDirtBlock: 950, CopperOre: 120 }, 0) });
    const r1 = await hub.waitForIdle(W);
    assert.equal(r1?.rev, 1);
    assert.equal(prompts.length, 1);

    // 55m elapsed (> 50m periodic), reconnect far from base -> stock_ready: false, shared_stock: {}, empty inbox -> periodic check HELD!
    clock += 55 * 60_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: mkSide(false, {}, 1) });
    await hub.waitForIdle(W);
    assert.equal(prompts.length, 1, 'periodic_50m with empty inbox must wait when stock_ready is false');

    // Urgent host request arrives while still stock_ready: false (within 58m 1h cache TTL -> incremental delta turn!)
    hub.submitRequest({
      world: W,
      member: 'claude',
      at: 501,
      why: '호스트가 슬라임 제외 여부 확인 지시',
      host_directed: true,
      host_unix: 1850003300,
      host_token: makeHostToken(1850003300, shortHostHash('슬라임도 빼줘')),
    });
    clock += 46_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: mkSide(false, {}, 1) });
    const r2 = await hub.waitForIdle(W);
    assert.equal(r2?.rev, 2);
    assert.equal(prompts.length, 2);

    const turn2 = prompts[1];
    assert.ok(turn2.includes('상자 판독 상태: 미판독(본 기지 상자 미로드 — 직전 확인 재고 참고)'));
    assert.equal(turn2.includes('0(-950)'), false, 'must NOT emit bogus 0(-950) stock wipeout');
    assert.equal(turn2.includes('0(-120)'), false, 'must NOT emit bogus 0(-120) stock wipeout');
    assert.equal(turn2.includes('비어 있음'), false, 'must NOT claim shared warehouse is empty');
    assert.deepEqual(
      hub.store.readState(W).state.last_snapshot.sharedStock,
      { WallDirtBlock: 950, CopperOre: 120 },
      'last_snapshot.sharedStock must preserve previous confirmed stock',
    );

    // Turn 3: player returns to base -> stock_ready: true with WallDirtBlock: 940 (-10 from 950, NOT +940 from 0!)
    hub.submitRequest({
      world: W,
      member: 'claude',
      at: 502,
      why: '기지 복귀 후 호스트 재확인 지시',
      host_directed: true,
      host_unix: 1850003400,
      host_token: makeHostToken(1850003400, shortHostHash('기지 상자 다시 봐줘')),
    });
    clock += 46_000;
    hub.afterPlan({ world: W, member: 'claude', report: { state: { world: {} } }, side: mkSide(true, { WallDirtBlock: 940, CopperOre: 120 }, 2) });
    const r3 = await hub.waitForIdle(W);
    assert.equal(r3?.rev, 3);
    const turn3 = prompts[2];
    assert.ok(turn3.includes('상자 판독 상태: 완료'));
    assert.ok(turn3.includes(`${itemNames.displayOf('WallDirtBlock')}: 940(-10)`), `expected accurate -10 delta against preserved stock, got:\n${turn3}`);
    assert.equal(turn3.includes('(+940)'), false);
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});

test('8. out-of-order 4-member /v1/plan completion (reqSeq), T1 vs T1+1 host speech skew + goal_facts.orders[].line, and multi-item hub_out queue on drain failure', async () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'hub-race-skew-'));
  try {
    const aiRoot = path.join(tmp, 'AIPlayers');
    const logsDir = path.join(tmp, 'logs');
    fs.mkdirSync(logsDir, { recursive: true });
    let clock = 1_860_000_000_000;
    const table = makeTable({});
    const cfg = { upperStrategy: { on: true, members: ['claude', 'gpt', 'gemini', 'grok'], way: 'anthropic-api', model: 'claude-opus-5-6', effort: 'medium' } };

    const hubCalls = [];
    const hub = createHub({
      root: aiRoot,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      now: () => clock,
      urgentDebounceMs: 45_000,
      wayReady: () => ({ ready: true }),
      llmCall: async ({ turn }) => {
        hubCalls.push(turn);
        return {
          ok: true,
          text: JSON.stringify({
            skip: [{ item: '진흙 블록', resume_below: 300, why: '과잉' }],
            review_at: [{ item: '구리 광석', at: 300 }],
            summary: '원정 제외: 진흙 블록(<300)',
          }),
          usage: { input: 60, output: 20 },
        };
      },
    });

    // Initial rev 1 with review_at: CopperOre >= 300
    hub.afterPlan({
      world: W,
      member: 'claude',
      reqSeq: 1,
      report: { state: { world: {} } },
      side: { world: { known: true, farm: { hasWork: false }, hub: { appliedRev: 0, released: [], stockReady: true, sharedStock: { WallDirtBlock: 900, CopperOre: 100 }, gearNeeded: [] } } },
    });
    await hub.waitForIdle(W);
    assert.equal(hubCalls.length, 1);

    // (a) Out-of-order /v1/plan completion via createPlan:
    // Claude starts FIRST (reqSeq 1 in createPlan) with older world_facts (CopperOre: 100, released: []) and stalls in Surface LLM.
    // GPT starts SECOND (reqSeq 2 in createPlan) with newer world_facts (CopperOre: 350 >= 300, released: ['WallDirtBlock']) and finishes FIRST!
    let releaseClaudeSurface;
    const claudeSurfaceEntered = new Promise((resolve) => {
      releaseClaudeSurface = resolve;
    });
    let unblockClaude;
    const claudeGate = new Promise((resolve) => { unblockClaude = resolve; });

    const planFn = createPlan({
      MEMBERS: {
        claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' },
        gpt: { cli: 'codex', way: 'codex-cli', name: 'ChatGPT' },
      },
      cfg: { aiPlayers: aiRoot, recall: false },
      game,
      briefFor: (m) => `너는 ${m}다.`,
      busy: new Set(),
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
      log: () => {},
      recallLog: () => {},
      hub,
      call: async (member) => {
        if (member === 'claude') {
          releaseClaudeSurface();
          await claudeGate;
        }
        return {
          ok: true,
          text: JSON.stringify({ decision: 'hold', for: { report: 10, goal_rev: 1 }, why: '유지' }),
          ms: 5,
          model: 'm',
          effort: 'low',
          usage: { input: 10, output: 5 },
        };
      },
    });

    const pClaudePromise = planFn(makePlanBody({
      member: 'claude',
      world: W,
      report_id: 10,
      goal_rev: 1,
      world_facts: {
        ...worldFacts(),
        hub: { applied_rev: 1, released: [], stock_ready: true, shared_stock: { WallDirtBlock: 250, CopperOre: 100 }, gear_needed: [] },
      },
      goal_facts: goalFacts({ orders: [orderFact(1, '받음', '구리 챙겨', { line: 'chat#77', unix: 1860000100 })] }),
    }), clock);
    await claudeSurfaceEntered;

    // GPT starts after Claude and finishes immediately
    const pGptRes = await planFn(makePlanBody({
      member: 'gpt',
      world: W,
      report_id: 10,
      goal_rev: 1,
      world_facts: {
        ...worldFacts(),
        hub: { applied_rev: 1, released: ['WallDirtBlock'], stock_ready: true, shared_stock: { WallDirtBlock: 250, CopperOre: 350 }, gear_needed: [] },
      },
      goal_facts: goalFacts(),
    }), clock + 100);
    assert.equal(pGptRes.status, 200);
    assert.equal(hub.store.readState(W).state.review_fired.CopperOre, 300, 'newer GPT report fires review_at for CopperOre');
    assert.deepEqual(hub.store.readState(W).state.released, ['WallDirtBlock']);

    // Now older Claude /v1/plan finishes late -> MUST NOT clear review_fired.CopperOre or roll back latestWorldHub!
    unblockClaude();
    const pClaudeRes = await pClaudePromise;
    assert.equal(pClaudeRes.status, 200);
    const stAfterLateClaude = hub.store.readState(W).state;
    assert.equal(stAfterLateClaude.review_fired.CopperOre, 300, 'stale out-of-order completion must NOT delete review_fired');
    assert.deepEqual(stAfterLateClaude.released, ['WallDirtBlock']);

    // (b) T1 vs T1 + 1 second-boundary skew & shared goal_facts.orders[].line ("chat#901") across 4 peers:
    let failSubmit = false;
    const hubProxy = {
      ...hub,
      submitRequest: (req) => (failSubmit ? { ok: false, error: 'store_write', detail: 'simulated disk lock' } : hub.submitRequest(req)),
    };
    let stratReply = {
      keep_goal: false,
      goal: '탐험',
      roadmap: [],
      hub_request: { why: '호스트가 모래 블록 다시 주우라고 지시함', host_directed: true },
    };
    const strategy = createStrategy({
      root: aiRoot,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      hub: hubProxy,
      now: () => clock,
      wayReady: () => ({ ready: true }),
      lastingOn: () => false,
      llmCall: async () => ({ ok: true, text: JSON.stringify(stratReply), usage: { input: 30, output: 10 } }),
    });

    const T1 = 1860000500;
    const speech = '모래 블록은 다시 주워와';
    const runPeer = async (member, memberName, ordUnix, line = 'chat#901') => {
      const gfParsed = goalFacts({
        latest_order_id: 1,
        orders: [orderFact(1, '받음', speech, { unix: ordUnix, ago_s: 1, line })],
      });
      const planBody = makePlanBody({ member, world: W, report_id: 20, goal_rev: 1, goal_facts: gfParsed, world_facts: worldFacts() });
      const { readSideBundle } = await import('../select.mjs');
      const side = readSideBundle(planBody, planBody.report);
      assert.equal(side.goal.orders.get(1)?.line, line, 'goalfacts.mjs must preserve orders[].line through readSideBundle');
      const frozen = freezeStrategyInput({
        ctx: null,
        side,
        game,
        itemNames,
        root: aiRoot,
        world: W,
        member,
        memberName,
        report: {
          wake: { trigger: 'host_said' },
          timeline: [{ id: 50, kind: 'chat', host: true, ago_s: 1, text: speech }],
          state: { work: {}, body: { me: { hp: '100/100', tile: '0,0' } }, world: {} },
        },
        reportId: 20,
        reportUnix: ordUnix + 1,
        recvAt: clock,
        reasons: ['periodic'],
        lastingEnabled: false,
      });
      return strategy.runOnce(frozen, { sync: true });
    };

    // Claude hears at T1 -> urgent 45s run fires and commits watermark T1
    clock += 60_000;
    await runPeer('claude', 'Claude', T1, 'chat#901');
    clock += 46_000;
    hub.afterPlan({
      world: W,
      member: 'claude',
      report: { state: { world: {} } },
      side: { world: { known: true, farm: { hasWork: false }, hub: { appliedRev: 1, released: ['WallDirtBlock'], stockReady: true, sharedStock: { WallDirtBlock: 250, CopperOre: 350 }, gearNeeded: [] } } },
    });
    await hub.waitForIdle(W);
    const callsAfterClaudeT1 = hubCalls.length;
    assert.equal(callsAfterClaudeT1, 2);

    // GPT hears the SAME utterance across a second boundary at T1 + 1 (and Gemini at T1 + 2): MUST be downgraded to host_verified:false!
    clock += 20_000;
    await runPeer('gpt', 'ChatGPT', T1 + 1, 'chat#901');
    await runPeer('gemini', 'Gemini', T1 + 2, '');
    const stAfterSkewPeers = hub.store.readState(W).state;
    assert.equal(stAfterSkewPeers.inbox.find((x) => x.member === 'gpt')?.host_verified, false, 'T1+1 same speech must be downgraded');
    assert.equal(stAfterSkewPeers.inbox.find((x) => x.member === 'gemini')?.host_verified, false, 'T1+2 same textHash must be downgraded');
    clock += 50_000;
    hub.afterPlan({
      world: W,
      member: 'gpt',
      report: { state: { world: {} } },
      side: { world: { known: true, farm: { hasWork: false }, hub: { appliedRev: 2, released: [], stockReady: true, sharedStock: { WallDirtBlock: 250, CopperOre: 350 }, gearNeeded: [] } } },
    });
    await hub.waitForIdle(W);
    assert.equal(hubCalls.length, callsAfterClaudeT1, 'T1+1 / T1+2 staggered peers must NOT fire a 2nd 45s urgent call');

    // > 3 seconds later (T1 + 5): user types the exact same sentence again -> recognized as NEW host speech!
    clock += 10_000;
    await runPeer('claude', 'Claude', T1 + 5, 'chat#905');
    assert.equal(hub.store.readState(W).state.inbox.find((x) => x.member === 'claude')?.host_verified, true, 'same wording >3s later is verified as a new utterance');
    clock += 46_000;
    hub.afterPlan({
      world: W,
      member: 'claude',
      report: { state: { world: {} } },
      side: { world: { known: true, farm: { hasWork: false }, hub: { appliedRev: 2, released: [], stockReady: true, sharedStock: { WallDirtBlock: 250, CopperOre: 350 }, gearNeeded: [] } } },
    });
    await hub.waitForIdle(W);
    assert.equal(hubCalls.length, callsAfterClaudeT1 + 1);

    // (c) Multi-item hub_out queue when submitRequest fails across two Deep-Thought commits:
    failSubmit = true;
    clock += 10_000;
    const T_FAIL = T1 + 100;
    stratReply = { keep_goal: true, hub_request: { why: '1차 호스트 지시 건의(드레인 실패 중)', host_directed: true } };
    await runPeer('grok', 'Grok', T_FAIL, 'chat#999');

    clock += 5_000;
    stratReply = { keep_goal: true, hub_request: { why: '2차 일반 보충 건의(드레인 실패 중)', host_directed: false } };
    const frozenGrok2 = freezeStrategyInput({
      ctx: null,
      side: { world: { known: true, farm: { hasWork: false } } },
      game,
      itemNames,
      root: aiRoot,
      world: W,
      member: 'grok',
      memberName: 'Grok',
      report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '100/100', tile: '0,0' } }, world: {} } },
      reportId: 21,
      reportUnix: T_FAIL + 6,
      recvAt: clock,
      reasons: ['periodic'],
      lastingEnabled: false,
    });
    await strategy.runOnce(frozenGrok2, { sync: true });

    const grokDiskDuringFail = JSON.parse(fs.readFileSync(path.join(aiRoot, W, 'grok', 'strategy-state.json'), 'utf8'));
    assert.equal(Array.isArray(grokDiskDuringFail.hub_out), true);
    assert.equal(grokDiskDuringFail.hub_out.length, 2, 'both undrained hub_out items must be queued without overwriting item 1');
    assert.equal(grokDiskDuringFail.hub_out[0].host_directed, true);
    assert.equal(grokDiskDuringFail.hub_out[0].host_unix, T_FAIL);

    // Recover hub store and drain -> both suggestions and verified host status survive in hub inbox, hub_out cleared to null!
    failSubmit = false;
    assert.equal(strategy.drainHubOut(W, 'grok'), true);
    const grokDiskAfterDrain = JSON.parse(fs.readFileSync(path.join(aiRoot, W, 'grok', 'strategy-state.json'), 'utf8'));
    assert.equal(grokDiskAfterDrain.hub_out, null);
    const grokInbox = hub.store.readState(W).state.inbox.find((x) => x.member === 'grok');
    assert.ok(grokInbox);
    assert.equal(grokInbox.host_verified, true, '1st queued item host_verified status must survive 2nd non-host commit');
    assert.ok(grokInbox.why.includes('1차 호스트 지시 건의') && grokInbox.why.includes('2차 일반 보충 건의'), `both reasons must survive: ${grokInbox.why}`);
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});

test('9. main_stations single source (no world.places pollution), structured [중추 방침] active/released summary, Korean boundary (water_can & retry errors), and dead-code cleanup', async () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'hub-ko-stations-'));
  try {
    const aiRoot = path.join(tmp, 'AIPlayers');
    const logsDir = path.join(tmp, 'logs');
    fs.mkdirSync(logsDir, { recursive: true });
    let clock = 1_870_000_000_000;
    const table = makeTable({});
    const cfg = { upperStrategy: { on: true, members: ['claude'], way: 'anthropic-api', model: 'claude-opus-5-6', effort: 'medium' } };

    // Dead code removal checks (#8)
    const hub = createHub({
      root: aiRoot,
      logsDir,
      home: tmp,
      cfg,
      table,
      game,
      itemNames,
      now: () => clock,
      wayReady: () => ({ ready: true }),
      llmCall: async ({ turn }) => {
        seenTurns.push(turn);
        if (seenTurns.length === 1) {
          // Trigger resume_below / review_at integer format retry to verify Korean display names in error prompt!
          return {
            ok: true,
            text: JSON.stringify({
              skip: [{ item: '진흙 블록', resume_below: 0 }],
              review_at: [{ item: '구리 광석', at: -5 }],
            }),
            usage: { input: 40, output: 15 },
          };
        }
        return {
          ok: true,
          text: JSON.stringify({
            skip: [
              { item: '진흙 블록', resume_below: 300, why: '과잉' },
              { item: '구리 광석', resume_below: 100, why: '과잉' },
            ],
            // Real Opus summary phrasing from live E2E §6 (mentions both item names and general '자동 해제' rule!)
            summary: '원정 중 진흙 블록·구리 광석은 줍지 않음(창고 재고가 하한 미만이면 자동 해제). 철광석은 계속 수거하고 밭은 현 계획 유지.',
          }),
          usage: { input: 50, output: 20 },
        };
      },
    });

    assert.equal('syncModFeedback' in hub.store, false);
    assert.equal('ackFarmOut' in hub.store, false);
    assert.equal('getActiveRun' in hub.store, false);
    const bridgeSrc = fs.readFileSync(path.resolve(HERE, '..', 'bridge.mjs'), 'utf8');
    assert.equal(bridgeSrc.includes('AI_BRIDGE_FAKE_HUB'), false);

    const seenTurns = [];
    // Pass remote station in report.state.world.places (ScarletAnvil@0,0 / AlchemyTable@99,99) while world_facts.hub.main_stations only has ['Furnace', 'CopperAnvil'],
    // and pass water_can with raw ObjectID ('WaterCan 15/20')
    hub.afterPlan({
      world: W,
      member: 'claude',
      report: {
        state: {
          world: {
            places: [
              'station:AlchemyTable@99,99 제작대, 80칸',
              'station:AutomationTable@0,0 제작대, 10칸',
            ],
            farm: { plots: 12, ripe: 2, growing: 8, empty: 2, water_can: 'WaterCan 15/20', plan: 'HeartBerrySeed 12칸', seeds: '', seeds_in_chests: '', dry: 0 },
          },
        },
      },
      side: {
        world: {
          known: true,
          farm: { hasWork: false },
          hub: {
            appliedRev: 0,
            released: [],
            stockReady: true,
            sharedStock: { WallDirtBlock: 800, CopperOre: 400 },
            gearNeeded: [],
            mainStations: ['Furnace', 'CopperAnvil'],
          },
        },
      },
    });

    const r1 = await hub.waitForIdle(W);
    assert.equal(r1?.ok, true);
    assert.equal(seenTurns.length, 2);

    // 1) Turn 1 prompt checks: main_stations only (no AlchemyTable / AutomationTable from world.places), water_can translated to Korean
    const p1 = seenTurns[0];
    assert.ok(p1.includes(itemNames.displayOf('Furnace')) && p1.includes(itemNames.displayOf('CopperAnvil')));
    assert.equal(p1.includes(itemNames.displayOf('AlchemyTable')), false, 'remote world.places station must NOT pollute main base stations');
    assert.equal(p1.includes(itemNames.displayOf('AutomationTable')), false, '(0,0) world.places station must NOT pollute main base stations');
    assert.ok(p1.includes(`물뿌리개 ${itemNames.displayOf('WaterCan')} 15/20`), `water_can ObjectID must be translated to Korean, got:\n${p1}`);
    assert.equal(p1.includes('WaterCan'), false, 'raw English WaterCan ID must not leak into prompt');

    // 2) Format retry prompt checks: Korean display names only (no WallDirtBlock / CopperOre leak!)
    const retryPrompt = seenTurns[1];
    assert.ok(retryPrompt.includes(`(${itemNames.displayOf('WallDirtBlock')})`));
    assert.ok(retryPrompt.includes(`(${itemNames.displayOf('CopperOre')})`));
    assert.equal(retryPrompt.includes('WallDirtBlock'), false, 'retry error must not leak English WallDirtBlock');
    assert.equal(retryPrompt.includes('CopperOre'), false, 'retry error must not leak English CopperOre');

    // 3) [중추 방침] summaryForMember after WallDirtBlock is auto-released under real Opus summary wording:
    hub.afterPlan({
      world: W,
      member: 'claude',
      report: { state: { world: {} } },
      side: {
        world: {
          known: true,
          farm: { hasWork: false },
          hub: {
            appliedRev: 1,
            released: ['WallDirtBlock'],
            stockReady: true,
            sharedStock: { WallDirtBlock: 250, CopperOre: 400 },
            gearNeeded: [],
            mainStations: ['Furnace', 'CopperAnvil'],
          },
        },
      },
    });
    const sum = hub.summaryForMember(W, 'claude');
    const dirtKo = itemNames.displayOf('WallDirtBlock');
    const copperKo = itemNames.displayOf('CopperOre');
    const clauses = sum.split(' | ');
    const activeClause = clauses.find((c) => c.startsWith('원정 제외:')) || '';
    const releasedClause = clauses.find((c) => c.startsWith('현재 자동 해제됨:')) || '';
    assert.equal(activeClause, `원정 제외: ${copperKo}(<100)`, `released item must be removed from active skip clause, got: ${sum}`);
    assert.equal(activeClause.includes(dirtKo), false);
    assert.equal(releasedClause, `현재 자동 해제됨: ${dirtKo}`, `released item must appear under 현재 자동 해제됨 even when Opus summary mentioned 자동 해제, got: ${sum}`);
    assert.ok(sum.includes('철광석은 계속 수거하고 밭은 현 계획 유지.'), `non-skip memo/farm summary tail must be preserved, got: ${sum}`);
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});
