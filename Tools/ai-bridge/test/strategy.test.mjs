// strategy.test.mjs — offline unit & integration tests for upper multi-turn strategy, game-ID memory graph,
// HEAD-Core deterministic recovery, and /v1/plan non-blocking integration (no real CLI, no C# build).
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import * as C from '../llm/claude-cli.mjs';
import * as A from '../llm/anthropic-api.mjs';
import { createLlm } from '../llm/index.mjs';
import { makeTable } from '../llm/table.mjs';
import { findGame } from '../memory.mjs';
import { createItemNames } from '../item-names.mjs';
import { createLasting } from '../lasting.mjs';
import { createPlan } from '../plan.mjs';
import {
  BRIEF_TPL, SESSION_FILE, HISTORY_FILE, MEMOS_FILE, LOG_FILE, MARK_ON, MARK_OFF,
  tileToCellKey, allowedObjectsOf, sanitizeUnseenText, normalizeMemoLinks, activeMemos,
  extractSnapshot, formatStateDelta, formatEventDigest, recallMemosAndEvents, buildRecoveryPrefix,
  renderStrategyBlock, freezeStrategyInput, createStrategy,
} from '../strategy.mjs';
import { makePlanBody } from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'strategy-test-'));
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => {
  checks++;
  if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); }
  else console.log(`  [OK] ${what}`);
};

const { game } = findGame();
const itemNames = createItemNames(game);

// ---- 1. Prompt style: descriptive, free of prohibitions and bossy imperatives
{
  const sampleBlock = renderStrategyBlock({
    id: 's1', at_ms: Date.now() - 120_000,
    roadmap: ['기지 방패 보강', '서쪽 경계 정찰'],
    goal: '철 주괴로 방패를 만들고 서쪽 통로를 살핀다',
    why: '방패 칸이 비어 있어 원정 준비가 먼저다',
    done_when: '방패 착용 후 서쪽 경계 확인',
    cautions: ['주술사 화상 피해 유의'],
    free: '제련 대기 중 가방 정리를 곁들여도 좋다',
  });
  const combined = `${BRIEF_TPL}\n${sampleBlock}`;
  ok(!/하지\s*마|금지|절대\s|반드시\s|무조건\s|해라\b/.test(combined), 'prompts use descriptive phrasing without prohibitions or imperatives');
}

// ---- 2. LLM multi-turn arguments, 1h cache TTL isolation, and persistent strategy folder outside <home>/work
{
  const defaultArgs = C.claudeArgs({ model: 'M', effort: 'E', sysFile: 'S' });
  const persistArgs = C.claudeArgs({ model: 'M', effort: 'E', sysFile: 'S', persist: true });
  const resumeArgs = C.claudeArgs({ model: 'M', effort: 'E', sysFile: 'S', sessionId: 'sess-42' });
  ok(defaultArgs.includes('--no-session-persistence')
    && !persistArgs.includes('--no-session-persistence') && !persistArgs.includes('--resume')
    && !resumeArgs.includes('--no-session-persistence') && resumeArgs.includes('--resume') && resumeArgs[resumeArgs.indexOf('--resume') + 1] === 'sess-42',
    'claudeArgs: default stateless, persist omits --no-session-persistence, resume passes --resume <id>');

  ok(C.claudeEnv({ home: T }).CLAUDE_CODE_PROMPT_CACHE_TTL === '5m'
    && C.claudeEnv({ home: T, cacheTtl: '1h' }).CLAUDE_CODE_PROMPT_CACHE_TTL === '1h',
    'claudeEnv: 5m default preserved, 1h opt-in for strategy child');

  const apiBody = A.body({
    model: 'claude-opus-5-6', effort: 'medium', system: 'SYS', turn: 'TURN2',
    session: { cacheTtl: '1h', messages: [{ role: 'user', content: 'TURN1' }, { role: 'assistant', content: '{"goal":"g1"}' }] },
  });
  ok(apiBody.system[0].cache_control?.ttl === '1h'
    && apiBody.messages.length === 3
    && apiBody.messages[1].content[0].cache_control?.ttl === '1h'
    && apiBody.messages[2].content === 'TURN2',
    'anthropic-api body: multi-turn messages array with 1h cache breakpoint on system and last prior turn');

  const bins = { claude: [process.execPath, path.join(HERE, 'fake-cli', 'claude.mjs')], codex: [process.execPath, path.join(HERE, 'fake-cli', 'codex.mjs')] };
  const llm = createLlm({ table: makeTable({}), secrets: { claude_token: { value: 'sk-ant-oat01-FAKE_strategy_token_1234567890' } }, home: T, bins });
  const stratDir = path.join(T, 'strategy-work', 'w1-claude');
  const rPersist = await llm.call({
    tag: 'strategy:w1:claude', way: 'claude-cli', model: 'claude-opus-5-6', effort: 'medium',
    system: 'SYS', turn: 'T1', session: { dir: stratDir, persist: true, cacheTtl: '1h' }, timeoutMs: 10000,
  });
  const got1 = JSON.parse(rPersist.text);
  ok(rPersist.ok && rPersist.session_id === 'fake-sess-1' && got1.TTL === '1h' && fs.existsSync(stratDir) && !fs.existsSync(path.join(T, 'work')),
    'llm.call with session: returns session_id, uses 1h TTL, keeps strategy-work dir without creating <home>/work folders');
}

// ---- 3. Key normalization, negative cell math, and open-knowledge (ctx.view) spoiler protection
{
  ok(tileToCellKey('-245,-48') === 'cell:-16,-3' && tileToCellKey('0,15') === 'cell:0,0' && tileToCellKey('-1,-1') === 'cell:-1,-1',
    'tileToCellKey: floor division handles negative coordinates accurately');

  const allNodes = Object.entries(game?.nodes || {});
  const seenCreature = allNodes.find(([k, n]) => k.startsWith('o:') && n.type === 'Creature' && n.ko);
  const unseenCreature = allNodes.find(([k, n]) => k.startsWith('o:') && n.type === 'Creature' && n.ko && k !== seenCreature?.[0]);
  const openItem = allNodes.find(([k, n]) => k.startsWith('o:') && n.type !== 'Creature' && n.name === 'IronOre');

  if (seenCreature && unseenCreature && openItem) {
    const view = {
      open: new Set([seenCreature[0], unseenCreature[0], openItem[0]]),
      seen: new Set([seenCreature[0]]),   // unseenCreature was NEVER directly seen!
    };
    const allowed = allowedObjectsOf(game, view);
    const links = normalizeMemoLinks(
      [seenCreature[1].ko, unseenCreature[1].ko, unseenCreature[0], '철 광석', 'area:사막', 'tile:-245,-48', 'e:142', 'e:9999', 'p:반짝'],
      { game, allowedObjects: allowed, eventIds: new Set([142]), memoIds: new Set(), historyIds: new Set(), knownPeople: new Set(['반짝']), knownBiomes: new Set(['area:Desert']) },
    );
    ok(links.includes(seenCreature[0]) && !links.includes(unseenCreature[0])
      && links.includes(openItem[0]) && links.includes('area:Desert') && links.includes('cell:-16,-3')
      && links.includes('e:142') && !links.includes('e:9999') && links.includes('p:반짝'),
      'normalizeMemoLinks: normalizes Korean names/biomes/cells/events and blocks unseen spoiler creatures & missing event IDs',
      JSON.stringify(links));
  }
}

// ---- 4. Delta calculation, 1-hop recall + supersedes, and HEAD-Core deterministic recovery
{
  const s1 = extractSnapshot({ state: { body: { me: { hp: '200/200', hunger: 80, tile: '0,0', bag: { IronOre: 5, HeartBerry: 10 } } }, world: { places: ['ore:IronOre@-10,20'] } } });
  const s2 = extractSnapshot({ state: { body: { me: { hp: '150/200', hunger: 75, tile: '-10,20', bag: { IronOre: 20, HeartBerry: 8 } } }, world: { places: ['ore:IronOre@-10,20', 'boss:HiveMother@-90,10'] } } });
  const fullText = formatStateDelta(s1, null);
  const deltaText = formatStateDelta(s2, s1);
  ok(fullText.includes('착용 장비:') && deltaText.includes('IronOre: 20(+15)') && deltaText.includes('HeartBerry: 8(-2)') && deltaText.includes('boss:HiveMother@-90,10') && !deltaText.includes('ore:IronOre@-10,20'),
    'formatStateDelta: Turn 1 shows full state, Turn 2+ shows latest values of changed items only');

  const memos = [
    { id: 'm1', at_text: '12/24 14:08', situation: 'down', text: '서쪽 주술사 화상 위험', links: ['cell:-16,-3', 'e:142'] },
    { id: 'm2', at_text: '12/24 15:10', situation: 'combat', text: '방어구 강화 후 주술사 안전 처치 가능', links: ['cell:-16,-3'], supersedes: 'm1' },
  ];
  const act = activeMemos(memos);
  const rec = recallMemosAndEvents({
    memos,
    events: [{ id: 142, kind: 'down', keys: ['cell:-16,-3'], line: '[e:142] 12/24 14:08 쓰러짐 타일 -245,-48' }],
    seedKeys: new Set(['cell:-16,-3']),
    game,
  });
  ok(act.length === 1 && act[0].id === 'm2' && rec.recalledMemos.includes('m2') && !rec.recalledMemos.includes('m1') && rec.text.includes('당시 내 기록, 관찰 사실 아님'),
    'activeMemos & 1-hop recall: superseded m1 folds away, m2 and nearby down event surface with non-fact disclaimer');

  const recPrefix = buildRecoveryPrefix({
    history: [
      { id: 's1', at_text: '12/24 14:00', turns_kept: 1, goal: '기지 방패 제작', why: '빈칸 보강' },
      { id: 's2', at_text: '12/24 14:20', turns_kept: 3, goal: '서쪽 정찰', why: '철광석 너머 확인', done_when: '경계 확인' },
    ],
    memos,
    prevTurns: [
      { role: 'user', content: 'TURN_A_INPUT' }, { role: 'assistant', content: '{"goal":"기지 방패 제작"}' },
      { role: 'user', content: 'TURN_B_INPUT' }, { role: 'assistant', content: '{"goal":"서쪽 정찰"}' },
    ],
    game,
  });
  ok(recPrefix.includes('출발 기록(s1)') && recPrefix.includes('3차례 이어짐') && !recPrefix.includes('남겨 둔 기억 목차') && recPrefix.includes('TURN_B_INPUT'),
    'buildRecoveryPrefix: HEAD-Core deterministic recovery builds anchor + folded map + verbatim recent turns (0-token on-demand memo lookup)');
}

// ---- 5. End-to-end /v1/plan integration: OFF invariance, host_said zero-wait, sync auto_on + searchStartAt, lookup, compact, stale drop
{
  const W = 'c'.repeat(32);
  const aiRoot = path.join(T, 'AIPlayers');
  const logsDir = path.join(T, 'logs');
  fs.mkdirSync(path.join(aiRoot, W, 'claude'), { recursive: true });
  fs.mkdirSync(path.join(aiRoot, W, 'gpt'), { recursive: true });
  fs.mkdirSync(logsDir, { recursive: true });
  fs.writeFileSync(path.join(aiRoot, W, 'claude', 'events.jsonl'), JSON.stringify({ id: 1, sess: 'j1', t: 1700000000, play: 100, world: W, char: 'claude', kind: 'down', ents: ['cell:-16,-3', 'area:Dirt'], src: 'game', d: { enemies: [], c: { hp: 200, tlv: 4, wlv: 7, alv: 7 } } }) + '\n');
  fs.writeFileSync(path.join(aiRoot, W, 'claude', 'exp_state.json'), JSON.stringify({ play: 200, hostName: '반짝' }));
  fs.writeFileSync(path.join(aiRoot, W, 'claude', 'known.json'), JSON.stringify({ seenId: [3050], heldId: [1302] }));

  let stratCalls = [];
  let planCalls = [];
  let fakeClock = Date.now();
  let compactNow = false;
  let nextStratReply = () => ({
    roadmap: ['방패 보강', '서쪽 정찰'],
    goal: '철 방패를 만들어 착용하고 서쪽을 살핀다',
    why: '방패 칸이 비어 있다',
    done_when: '방패 착용 완료',
    cautions: ['(-245,-48) 부근 유의'],
    free: '대기 중 주변 정리 가능',
    memos: [{ situation: 'down', text: '서쪽 (-245,-48) 쓰러짐 유의', links: ['tile:-245,-48', 'e:1'] }],
  });

  const cfg = {
    aiPlayers: aiRoot, memoryIndex: false, recall: true, recallBudget: { claude: 2, gpt: 2 },
    prefetchTtlMin: 30, memSqlRead: 'off',
    upperStrategy: { on: false, members: ['claude'], compactTokens: 55000, refreshMin: 10 },
  };
  const MEMBERS = { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' }, gpt: { cli: 'codex', way: 'codex-cli', name: 'ChatGPT' } };
  const lasting = createLasting({ root: aiRoot, logsDir, names: { claude: 'Claude', gpt: 'ChatGPT' }, now: () => fakeClock });

  const strategy = createStrategy({
    root: aiRoot, logsDir, home: T, cfg, table: makeTable({}), game, itemNames,
    now: () => fakeClock,
    llmCall: async (o) => {
      stratCalls.push(o);
      fakeClock += 25_000;   // simulate 25s Opus latency!
      const ans = nextStratReply(o, stratCalls.length);
      const tok = compactNow ? 56000 : 8000;
      return {
        ok: true, text: JSON.stringify(ans), ms: 25000, model: o.model, effort: o.effort, way: o.way,
        session_id: o.session?.resumeId || `sess-${stratCalls.length}`,
        usage: { input: tok, cached: o.session?.resumeId ? 5000 : 0, cache_write: 3000, output: 300, cost_usd: 0.08 * stratCalls.length },
        error: null, detail: '', detail_raw: '',
      };
    },
  });

  let nextSonnetReply = (rid) => ({ decision: 'set', for: { report: rid, goal_rev: 1 }, goal: { do: 'craft', item: '철 방패', count: 1 } });
  const planLogs = [];
  const plan = createPlan({
    MEMBERS, cfg, game, briefFor: (id) => `너는 ${MEMBERS[id].name}다.`,
    busy: new Set(),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
    log: (o) => planLogs.push(o),
    recallLog: () => {},
    lat: { claude: [], gpt: [] },
    p90Sec: () => 5,
    DEADLINE_SEC: 120,
    lasting, strategy,
    call: async (member, brief, turn) => {
      planCalls.push({ member, brief, turn });
      const rid = +(turn.match(/보고 번호 (\d+)/) || [])[1];
      const ans = nextSonnetReply(rid, turn);
      return { ok: true, text: JSON.stringify(ans), ms: 100, model: 'claude-sonnet-5-5', effort: 'low', usage: { input: 1000, cached: 500, cache_write: 500, output: 50 } };
    },
  });

  const bodyOf = (member, rid, trigger, extra = {}) => makePlanBody({
    member, world: W, report_id: rid, goal_rev: 1,
    report: {
      wake: { trigger },
      timeline: extra.timeline || [],
      state: {
        work: { ...(extra.work || {}) },
        body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } },
        world: { host: { name: '반짝' } },
      },
      recent: {},
    },
  });

  // 5a. Switch OFF: zero strategy calls, zero strategy files, no strategy field in plan.jsonl
  await plan(bodyOf('claude', 1, 'auto_on'), fakeClock);
  ok(stratCalls.length === 0 && !fs.existsSync(path.join(aiRoot, W, 'claude', SESSION_FILE)) && !('strategy' in planLogs[0]),
    'switch OFF: zero strategy calls, zero files written, plan.jsonl has no strategy field');

  // Turn ON for claude only
  cfg.upperStrategy.on = true;

  // 5b. Non-enabled member (gpt) remains 100% untouched even when upperStrategy.on is true
  await plan(bodyOf('gpt', 2, 'auto_on'), fakeClock);
  ok(stratCalls.length === 0 && !('strategy' in planLogs[1]), 'enabled for claude only: gpt remains untouched');

  // 5c. Host speaks first on join (`host_said` before `auto_on`): 0ms sync block, background Opus runs afterward
  const tBeforeHost = fakeClock;
  const hostRes = await plan(bodyOf('claude', 3, 'host_said', { work: { host_orders: [{ id: 1, state: '받음', text: '안녕!' }] } }), fakeClock);
  ok(hostRes.out.ok && fakeClock === tBeforeHost && stratCalls.length === 0, 'host_said first on join: zero sync wait before Sonnet replies');
  // Let setImmediate background refresh finish
  await new Promise((r) => setTimeout(r, 50));
  ok(stratCalls.length === 1 && fs.existsSync(path.join(aiRoot, W, 'claude', SESSION_FILE)) && fs.existsSync(path.join(aiRoot, W, 'claude', MEMOS_FILE)),
    'background Opus refresh ran after host_said and saved session + memos');

  // 5d. Fresh world2: initial `auto_on` runs synchronously AND preserves Sonnet's 30s recall window even after 25s sync Opus!
  const W2 = 'd'.repeat(32);
  fs.mkdirSync(path.join(aiRoot, W2, 'claude'), { recursive: true });
  fs.writeFileSync(path.join(aiRoot, W2, 'claude', 'events.jsonl'), JSON.stringify({ id: 1, sess: 'j2', t: 1700000000, play: 50, world: W2, char: 'claude', kind: 'down', ents: ['cell:-16,-3'], src: 'game', d: { enemies: [] } }) + '\n');
  fs.writeFileSync(path.join(aiRoot, W2, 'claude', 'exp_state.json'), JSON.stringify({ play: 60, hostName: '반짝' }));
  fs.writeFileSync(path.join(aiRoot, W2, 'claude', 'known.json'), JSON.stringify({ seenId: [3050], heldId: [] }));

  let recalledOnce = false;
  nextSonnetReply = (rid, turn) => {
    if (!recalledOnce && !turn.includes('검색 결과:')) {
      recalledOnce = true;
      return { decision: 'recall', for: { report: rid, goal_rev: 1 }, recall: [{ q: 'about', target: 'o:3050' }] };
    }
    return { decision: 'set', for: { report: rid, goal_rev: 1 }, goal: { do: 'home' }, strategy_signal: 'done', strategy_note: '방패 착용 완료' };
  };
  nextStratReply = (o) => {
    if (!o.turn.includes('[조회 결과]')) {
      return { roadmap: ['서쪽 정찰'], goal: '서쪽 확인', why: '기억 확인', done_when: '도착', cautions: [], free: '', lookup: ['m1'] };
    }
    return { roadmap: ['서쪽 우회 정찰'], goal: 'm1을 참고해 서쪽을 남쪽으로 우회 정찰한다', why: '주술사 회피', done_when: '새 구역 진입', cautions: ['주술사 회피'], free: '' };
  };

  const w2Body1 = makePlanBody({
    member: 'claude', world: W2, report_id: 10, goal_rev: 1,
    report: { wake: { trigger: 'auto_on' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
  });
  const resW2 = await plan(w2Body1, fakeClock);
  const lastSonnetTurn = planCalls.at(-1).turn;
  ok(resW2.out.ok && resW2.out.searches === 1 && lastSonnetTurn.includes('심층 생각 (s1') && !lastSonnetTurn.includes('project: 없음')
    && !('strategy_signal' in resW2.out.answer) && !resW2.out.raw.includes('strategy_signal'),
    'initial auto_on: sync Opus injects strategy block, omits duplicate lasting.project, preserves Sonnet recall after 25s Opus, and strips strategy_signal from answer & raw');

  // Background refresh triggered by `strategy_signal: "done"` should execute 1-round `lookup: ["m1"]` and resume session!
  await new Promise((r) => setTimeout(r, 80));
  const sessW2 = JSON.parse(fs.readFileSync(path.join(aiRoot, W2, 'claude', SESSION_FILE), 'utf8'));
  ok(sessW2.latest_brief?.goal.includes('남쪽으로 우회') && sessW2.turn_count === 3 && stratCalls.at(-1).session?.resumeId === sessW2.cli_session_id,
    'background refresh: resumed CLI session, executed 1-round lookup on m1, and committed updated brief');

  // 5e. Compaction trigger (last_context_tokens >= 55000): next refresh starts a fresh session with HEAD-Core recovery prefix (0 extra LLM summary calls!)
  compactNow = true;
  const callsBeforeCompact = stratCalls.length;
  fakeClock += 11 * 60_000;   // >10m periodic trigger
  nextStratReply = () => ({ roadmap: ['다음 단계'], goal: '보스전 준비', why: '정찰 완료', done_when: '보스 처치', cautions: [], free: '' });
  nextSonnetReply = (rid) => ({ decision: 'keep', for: { report: rid, goal_rev: 1 } });
  const w2Body2 = { ...w2Body1, report_id: 11, report: { ...w2Body1.report, wake: { trigger: 'periodic' } } };
  await plan(w2Body2, fakeClock);
  await new Promise((r) => setTimeout(r, 60));

  // Now last_context_tokens is 56,300 (>= 55,000). Trigger one more refresh and verify resumeId === '' and recovery prefix is used in a single LLM call!
  compactNow = false;
  const callsBeforeRecovery = stratCalls.length;
  fakeClock += 11 * 60_000;
  const w2Body3 = { ...w2Body1, report_id: 12, report: { ...w2Body1.report, wake: { trigger: 'periodic' } } };
  await plan(w2Body3, fakeClock);
  await new Promise((r) => setTimeout(r, 60));
  const recCall = stratCalls.at(-1);
  ok(stratCalls.length === callsBeforeRecovery + 1 && recCall.session.resumeId === '' && recCall.turn.includes('[세션 복원 기준점]') && recCall.turn.includes('심층 생각 흐름 지도'),
    'HEAD-Core compaction: 0 extra summary LLM calls, fresh session opened with deterministic flow map & recent verbatim turns');

  // 5f. .off marker file overrides config.upperStrategy.on = true
  fs.writeFileSync(path.join(logsDir, MARK_OFF), '');
  ok(strategy.on('claude') === false, 'upper-strategy.off overrides config upperStrategy.on');
  fs.rmSync(path.join(logsDir, MARK_OFF), { force: true });

  // 5g. Review fixes: keep_goal ID preservation + history update, greeting (order: answered) non-wake,
  //     in-flight stale clean discard + queueing without 300k event flood, lookupOnly rejection, and sanitizeUnseenText
  {
    const W3 = 'e'.repeat(32);
    fs.mkdirSync(path.join(aiRoot, W3, 'claude'), { recursive: true });
    const manyEvents = Array.from({ length: 120 }, (_, i) => JSON.stringify({
      id: i + 1, sess: 'j3', t: 1700000000 + i * 10, play: 100 + i * 10, world: W3, char: 'claude',
      kind: 'act', ents: [], src: 'game', d: { goal: `gather Wood #${i + 1}`, result: 'done' },
    })).join('\n') + '\n';
    fs.writeFileSync(path.join(aiRoot, W3, 'claude', 'events.jsonl'), manyEvents);
    fs.writeFileSync(path.join(aiRoot, W3, 'claude', 'exp_state.json'), JSON.stringify({ play: 1500, hostName: '반짝' }));
    const openTestIds = Object.values(game?.nodes || {})
      .filter((n) => ['Wood', 'CopperOre', 'IronOre', 'IronBar', 'IronShield', 'Anvil', 'IronAnvil', 'Furnace'].includes(n?.name) && Number.isInteger(n?.id))
      .map((n) => n.id);
    fs.writeFileSync(path.join(aiRoot, W3, 'claude', 'known.json'), JSON.stringify({ seenId: [3050], heldId: [1302, ...openTestIds] }));

    // formatEventDigest always caps backlog even when afterId === 0 and initialTail === 0
    const fakeDigestEvents = Array.from({ length: 150 }, (_, i) => ({ id: i + 1, kind: 'act', line: `[e:${i + 1}] 12/24 12:00 서로 다른 작업 ${i + 1} 완료 (${String.fromCharCode(65 + (i % 26))})` }));
    const cappedDigest = formatEventDigest(fakeDigestEvents, 0, { initialTail: 0, maxEvents: 60 });
    ok(cappedDigest.includes('앞선 누적 사건 90건은 생략됨') && cappedDigest.split('\n').length <= 62,
      'formatEventDigest: caps large event backlogs to maxEvents even when afterId is 0');

    // Huge event range e:1~MAX_SAFE_INTEGER resolves in O(|eventIds|) without looping over non-existent IDs
    const tRange0 = Date.now();
    const hugeRangeLinks = normalizeMemoLinks(['e:1~9007199254740991'], { eventIds: new Set([1, 42, 77]) });
    ok(Date.now() - tRange0 < 50 && JSON.stringify(hugeRangeLinks) === JSON.stringify(['e:1', 'e:42', 'e:77']),
      'normalizeMemoLinks: huge e:a~b range resolves over eventIds set without unbounded loop');

    // sanitizeUnseenText masks unseen creatures/items (including compound Korean josa like "와의") while preserving shared-name open objects and Korean substrings
    const fakeSanGame = {
      nodes: {
        'o:100': { id: 100, type: 'Object', name: 'WoodChest', ko: '나무 상자', role: ['object'] },
        'o:999': { id: 999, type: 'Object', name: 'DungeonWoodChest', ko: '나무 상자', role: ['object'] }, // closed duplicate name!
        'o:5000': { id: 5000, type: 'Creature', name: 'Azeos', ko: '하늘 거인 아제오스', alias: ['아제오스'], role: ['creature'] },
        'o:5001': { id: 5001, type: 'Item', name: 'Painting', ko: '그림', role: ['item'] },
      },
    };
    const sanOut = sanitizeUnseenText('기지의 나무 상자를 정리하고 그림자를 피해 하늘 거인 아제오스와의 전투를 준비한다', fakeSanGame, new Set(['o:100']));
    ok(sanOut.includes('나무 상자를') && sanOut.includes('그림자를') && !sanOut.includes('아제오스') && sanOut.includes('미확인 대상와의'),
      `sanitizeUnseenText: preserves duplicate-named open object & Korean word substrings while masking compound-josa unseen spoiler (${sanOut})`);

    // Initial auto_on establishes s1
    const beforeCalls = stratCalls.length;
    nextStratReply = () => ({
      keep_goal: false,
      roadmap: ['철 장비 준비', '서쪽 탐사'],
      goal: '철 광석을 모아 철 방패를 만든다',
      why: '방어 보강',
      done_when: '철 방패 착용',
      cautions: ['동굴인 조심'],
      free: '',
    });
    nextSonnetReply = (rid) => ({ decision: 'hold', for: { report: rid, goal_rev: 1 } });
    const w3Auto = makePlanBody({
      member: 'claude', world: W3, report_id: 1, goal_rev: 1,
      report: { wake: { trigger: 'auto_on' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
    });
    await plan(w3Auto, fakeClock);
    const s3Init = JSON.parse(fs.readFileSync(path.join(aiRoot, W3, 'claude', SESSION_FILE), 'utf8'));
    ok(stratCalls.length === beforeCalls + 1 && s3Init.latest_brief.id === 's1' && s3Init.latest_brief.rev === 1,
      'W3 initial auto_on establishes s1:r1');

    // Host greeting ("안녕!") answered by Sonnet with order: "answered" -> must NOT wake Opus across 받음 -> 답함 -> omitted!
    const callsBeforeGreet = stratCalls.length;
    nextSonnetReply = (rid) => ({ decision: 'hold', for: { report: rid, goal_rev: 1 }, say: '반가워!', order: 'answered' });
    await plan(makePlanBody({
      member: 'claude', world: W3, report_id: 2, goal_rev: 1,
      report: { wake: { trigger: 'host_said' }, timeline: [], state: { work: { host_orders: [{ id: 7, active: true, state: '받음', text: '안녕!' }] }, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
    }), fakeClock);
    nextSonnetReply = (rid) => ({ decision: 'hold', for: { report: rid, goal_rev: 1 } });
    await plan(makePlanBody({
      member: 'claude', world: W3, report_id: 3, goal_rev: 1,
      report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: { host_orders: [{ id: 7, closed: true, state: '답함', text: '안녕!' }] }, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
    }), fakeClock);
    await new Promise((r) => setTimeout(r, 50));
    ok(stratCalls.length === callsBeforeGreet, 'host greeting answered by Sonnet does not wake Opus across 받음 -> 답함(closed)');

    // Periodic refresh with keep_goal: true preserves id 's1', increments rev to 2, and clears cautions: [] in history
    fakeClock += 11 * 60_000;
    nextStratReply = () => ({
      keep_goal: true,
      roadmap: ['철 장비 준비(주괴 제련 중)', '서쪽 탐사'],
      goal: '제련된 철 주괴로 철 방패를 마무리한다',
      why: '광석 채집은 끝났다',
      done_when: '철 방패 착용 완료',
      cautions: [],
      free: '제련 대기 중 농장 물주기',
    });
    await plan(makePlanBody({
      member: 'claude', world: W3, report_id: 4, goal_rev: 1,
      report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
    }), fakeClock);
    await new Promise((r) => setTimeout(r, 60));
    const s3Kept = JSON.parse(fs.readFileSync(path.join(aiRoot, W3, 'claude', SESSION_FILE), 'utf8'));
    const h3Rows = fs.readFileSync(path.join(aiRoot, W3, 'claude', HISTORY_FILE), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
    ok(s3Kept.latest_brief.id === 's1' && s3Kept.latest_brief.rev === 2 && s3Kept.latest_brief.turns_kept === 2
      && s3Kept.latest_brief.cautions.length === 0 && h3Rows.length === 1 && h3Rows[0].goal.includes('제련된 철 주괴'),
      'keep_goal: true preserves s1 ID, increments rev & turns_kept, updates history in place, and clears empty cautions');

    // lookupOnly intermediate reply (e.g. lookup failed or returned only lookup) is rejected instead of overwriting brief with empty goal
    fakeClock += 11 * 60_000;
    nextStratReply = () => ({ lookup: ['m999'] });
    await plan(makePlanBody({
      member: 'claude', world: W3, report_id: 5, goal_rev: 1,
      report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
    }), fakeClock);
    await new Promise((r) => setTimeout(r, 60));
    const s3AfterBadLookup = JSON.parse(fs.readFileSync(path.join(aiRoot, W3, 'claude', SESSION_FILE), 'utf8'));
    ok(s3AfterBadLookup.latest_brief.id === 's1' && s3AfterBadLookup.latest_brief.goal.includes('제련된 철 주괴'),
      'lookupOnly reply is rejected without overwriting existing strategy brief');

    // In-flight Opus concurrency: new real host order arriving while Opus is running marks stale (no session overwrite) AND queues immediate re-run!
    fakeClock += 11 * 60_000; // clear 30s backoff and trigger periodic
    let releaseFirstOpus;
    const firstOpusGate = new Promise((res) => { releaseFirstOpus = res; });
    let concurrentCallIdx = 0;
    const slowStrategy = createStrategy({
      root: aiRoot, logsDir, home: T, cfg, table: makeTable({}), game, itemNames,
      now: () => fakeClock,
      llmCall: async (o) => {
        concurrentCallIdx++;
        if (concurrentCallIdx === 1) {
          await firstOpusGate;
          return {
            ok: true,
            text: JSON.stringify({ keep_goal: false, roadmap: ['낡은 방향'], goal: '지시 전 낡은 목표', why: '이전', done_when: '이전', cautions: [] }),
            ms: 100, model: o.model, effort: o.effort, way: o.way, session_id: 'sess-stale',
            usage: { input: 5000, output: 100, cost_usd: 0.05 },
          };
        }
        return {
          ok: true,
          text: JSON.stringify({ keep_goal: false, roadmap: ['호스트 부탁 수행'], goal: '호스트가 부탁한 구리 광석 20개를 캔다', why: '새 부탁', done_when: '구리 20개 전달', cautions: [] }),
          ms: 100, model: o.model, effort: o.effort, way: o.way, session_id: 'sess-fresh-order',
          usage: { input: 5200, output: 100, cost_usd: 0.06 },
        };
      },
    });
    const planSlow = createPlan({
      MEMBERS, cfg, game, briefFor: (id) => `너는 ${MEMBERS[id].name}다.`,
      busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
      log: () => {}, recallLog: () => {}, lat: { claude: [], gpt: [] }, p90Sec: () => 5, DEADLINE_SEC: 120,
      lasting, strategy: slowStrategy,
      call: async (member, brief, turn) => {
        const rid = +(turn.match(/보고 번호 (\d+)/) || [])[1];
        const hasTask = turn.includes('구리 광석 20개');
        const ans = hasTask
          ? { decision: 'set', for: { report: rid, goal_rev: 1 }, goal: { do: 'gather', item: '구리 광석', count: 20 }, order: 'doing' }
          : { decision: 'hold', for: { report: rid, goal_rev: 1 } };
        return { ok: true, text: JSON.stringify(ans), ms: 10, model: 'claude-sonnet-5-5', effort: 'low', usage: { input: 500, output: 30 } };
      },
    });

    // Kick off periodic background Opus #1
    await planSlow(makePlanBody({
      member: 'claude', world: W3, report_id: 6, goal_rev: 1,
      report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
    }), fakeClock);
    await new Promise((r) => setTimeout(r, 20)); // Opus #1 is now in-flight awaiting firstOpusGate

    // While Opus #1 is in-flight, a real host task arrives!
    await planSlow(makePlanBody({
      member: 'claude', world: W3, report_id: 7, goal_rev: 1,
      report: { wake: { trigger: 'host_said' }, timeline: [], state: { work: { host_orders: [{ id: 99, active: true, state: '받음', text: '구리 광석 20개 캐줘' }] }, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
    }), fakeClock);

    // Release Opus #1: it must detect staleness, NOT write 'sess-stale', and immediately run queued Opus #2 with fresh recovery (resumeId === '')!
    const slowCalls = [];
    releaseFirstOpus();
    await new Promise((r) => setTimeout(r, 80));
    const s3Final = JSON.parse(fs.readFileSync(path.join(aiRoot, W3, 'claude', SESSION_FILE), 'utf8'));
    ok(concurrentCallIdx === 2 && s3Final.cli_session_id === 'sess-fresh-order' && s3Final.latest_brief.goal.includes('구리 광석 20개') && s3Final.compacted !== false,
      'in-flight Opus discards stale run without contaminating session and immediately executes queued order refresh');

    // Closed order (order: 'done') is excluded from extractSnapshot.hostOrders sent to Opus
    const closedSnap = extractSnapshot(
      { state: { work: { host_orders: [{ id: 99, active: true, state: '따름', text: '구리 광석 20개 캐줘' }] } } },
      { member: 'claude', answeredIds: new Set([99]) },
    );
    ok(closedSnap.hostOrders.length === 0, 'extractSnapshot excludes orders closed in the current reply via answeredIds');

    // Same-text `supersedes` watch update/removal, multi-ID `supersedes`, saved memo ID echo, >60 memos full lookup + 2-round lookup, and `r.named` lookup
    {
      const W4 = 'c'.repeat(32);
      fs.mkdirSync(path.join(aiRoot, W4, 'claude'), { recursive: true });
      const testGame = game || {
        nodes: {
          'o:1501': { type: 'Item', name: 'IronBar', ko: '철 주괴' },
          'o:1500': { type: 'Item', name: 'CopperOre', ko: '구리 광석' },
        },
        byName: new Map([['IronBar', 'o:1501'], ['CopperOre', 'o:1500']]),
      };
      const testItemNames = game ? itemNames : createItemNames(testGame);
      const ironBarKey = testGame.byName.get('IronBar');
      const copperOreKey = testGame.byName.get('CopperOre');
      const seedMemos = [];
      for (let i = 1; i <= 65; i++) {
        seedMemos.push({
          id: `m${i}`, rev: 1, at_utc: '2026-12-24T00:00:00Z', at_text: '12/24 09:00', play_sec: 100,
          situation: '기록', text: `과거 메모 ${i}번 본문`, links: [copperOreKey],
          ...(i <= 2 ? { watch: { do: ['gather'], keys: [copperOreKey], scope: 'always' } } : {}),
        });
      }
      fs.writeFileSync(path.join(aiRoot, W4, 'claude', MEMOS_FILE), seedMemos.map((m) => JSON.stringify(m)).join('\n') + '\n');

      const seenTurns = [];
      const queue4 = [
        // Round 1: lookup all 65 memos (verifies m1..m65 all visible without 60-item cutoff!)
        () => ({ lookup: ['memos'] }),
        // Round 2: 2nd lookup round in the same refresh for m1 + IronBar (host-spoken `r.named` event!)
        (t) => {
          ok(t.includes('m1 ') && t.includes('m65 '), 'lookup(["memos"]) returns all 65 active memos without 60-item cutoff');
          return { lookup: ['m1', 'IronBar'] };
        },
        // Final JSON: merges m1 & m2 via array supersedes while keeping m1's exact text and removing its watch!
        (t) => {
          ok(t.includes('철 주괴 아껴 쓰자'), 'lookup finds host chat via r.named without polluting allowedObjects');
          return {
            keep_goal: false, roadmap: ['정비'], goal: '기지 정비', why: '갱신 확인', done_when: '완료', cautions: [],
            memos: [{
              situation: '기록',
              text: '과거 메모 1번 본문', // identical text to m1!
              links: ['CopperOre'],
              supersedes: ['m1', 'm2'],  // array multi-ID supersedes, watch omitted (cleared)!
            }],
          };
        },
        // Next refresh turn: receives `[직전 점검에서 저장된 내 메모 ID] m66(기록)` once!
        () => ({ keep_goal: true, goal: '기지 정비' }),
      ];

      const strat4 = createStrategy({
        root: aiRoot, logsDir, home: T, cfg, table: makeTable({}), game: testGame, itemNames: testItemNames,
        now: () => fakeClock,
        llmCall: async (o) => {
          seenTurns.push(o.turn);
          const ans = queue4.shift()(o.turn);
          return {
            ok: true, text: JSON.stringify(ans), ms: 20, model: o.model, effort: o.effort, way: o.way,
            session_id: o.session?.resumeId || 'sess-w4',
            usage: { input: 6000, cached: 4000, cache_write: 2000, output: 120, cost_usd: 0.04 },
          };
        },
      });

      const fakeCtx4 = {
        view: { open: new Set([ironBarKey, copperOreKey]), seen: new Set() },
        play: 300,
        store: {
          meta: () => ({ hostName: 'Luminous', play: 300 }),
          keys: () => [ironBarKey, copperOreKey],
          meals: () => new Map(),
          place: () => ({ cell: [0, 0] }),
          rows: () => [{
            id: 10, sess: 'j1', kind: 'chat', role: 'host', from: 'Luminous', text: '철 주괴 아껴 쓰자',
            t: 1766500000, play: 290, keys: ['p:Luminous'], about: [], named: [ironBarKey],
          }],
        },
      };
      const frozen4a = freezeStrategyInput({
        ctx: fakeCtx4, game: testGame, itemNames: testItemNames, root: aiRoot, world: W4, member: 'claude', memberName: 'Claude',
        report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 1, recvAt: fakeClock, reasons: ['periodic'],
      });
      const res4a = await strat4.runOnce(frozen4a, { sync: false, allowLookup: true });
      const active4 = strat4.activeMemosFor(W4, 'claude');
      const m66 = active4.find((m) => m.id === 'm66');
      ok(res4a.ok && res4a.lookupUsed
        && !active4.some((m) => m.id === 'm1' || m.id === 'm2')
        && Boolean(m66 && !m66.watch && Array.isArray(m66.supersedes) && m66.supersedes.length === 2),
        '2-round lookup succeeds and same-text multi-ID supersedes replaces m1 & m2 while clearing old watch');

      fakeClock += 7 * 60_000;
      const frozen4b = freezeStrategyInput({
        ctx: fakeCtx4, game: testGame, itemNames: testItemNames, root: aiRoot, world: W4, member: 'claude', memberName: 'Claude',
        report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 2, recvAt: fakeClock, reasons: ['periodic'],
      });
      await strat4.runOnce(frozen4b, { sync: false, allowLookup: true });
      ok(seenTurns.at(-1).includes('[직전 점검에서 저장된 내 메모 ID] m66(기록)'),
        'saved memo ID is echoed once on the next Opus turn so Opus knows exact mN IDs');
    }
  }
}

console.log(fails ? `${fails}/${checks} FAILED` : `STRATEGY: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
