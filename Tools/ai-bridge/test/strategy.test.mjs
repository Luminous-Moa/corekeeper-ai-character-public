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
import { findGame, linksFollow, queryGuide } from '../memory.mjs';
import { createItemNames } from '../item-names.mjs';
import { createLasting } from '../lasting.mjs';
import { createPlan } from '../plan.mjs';
import {
  BRIEF_TPL, STATE_FILE, SESSION_FILE, HISTORY_FILE, MEMOS_FILE, PENDING_FILE, LOG_FILE, MARK_ON, MARK_OFF,
  tileToCellKey, allowedObjectsOf, normalizeMemoLinks, activeMemos,
  extractSnapshot, formatStateDelta, formatEventDigest, buildRecoveryPrefix, parseStrategyJson,
  renderStrategyBlock, renderStrategyCompactBlock, renderSurfaceSystemTail, applyStrategyLasting, freezeStrategyInput, createStrategy,
  estimateStrategyCostUsd, resolveLookupRound, renderGearBlock, unseenGear, normalizeAreaInQueryString, extractBlockedSurfaceRecalls,
} from '../strategy.mjs';
import { gearFacts, makePlanBody } from './report-fixture.mjs';
import { readGearFacts } from '../gearfacts.mjs';
import { readObsFacts } from '../obsfacts.mjs';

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

// ---- 1. Prompt style: descriptive, free of prohibitions and bossy imperatives; renderStrategyBlock report/time header
{
  const sampleBlock = renderStrategyBlock({
    id: 's2', based_on_report: 28, at_text: '12/25 14:46', at_ms: Date.now() - 120_000,
    roadmap: ['기지 방패 보강', '서쪽 경계 정찰'],
    goal: '철 주괴로 방패를 만들고 서쪽 통로를 살핀다',
    why: '방패 칸이 비어 있어 원정 준비가 먼저다',
    done_when: '방패 착용 후 서쪽 경계 확인',
    action_rules: ['출발 전 본 기지 상자에 암석 피부 물약이 있으면 2개 take'],
    cautions: ['주술사 화상 피해 유의'],
    free: '제련 대기 중 가방 정리를 곁들여도 좋다',
  });
  const sampleCompact = renderStrategyCompactBlock({
    id: 's2', rev: 2,
    goal: '철 주괴로 방패를 만들고 서쪽 통로를 살핀다',
    done_when: '방패 착용 후 서쪽 경계 확인',
    action_rules: ['출발 전 본 기지 상자에 암석 피부 물약이 있으면 2개 take'],
    cautions: ['주술사 화상 피해 유의'],
  });
  const blockNoReport = renderStrategyBlock({ id: 's2', at_text: '12/25 14:46', goal: '정찰' });
  const combined = `${BRIEF_TPL}\n${sampleBlock}\n${sampleCompact}`;
  ok(!/하지\s*마|금지|절대\s|반드시\s|무조건\s|해라\b/.test(combined), 'prompts use descriptive phrasing without prohibitions or imperatives');
  ok(sampleBlock.startsWith('심층 생각 (s2 · 보고 #28 시점 상태 기준 · 12/25 14:46 정리):')
    && sampleBlock.includes('이 정리 이후 이미 끝나거나 바뀐 단계·부탁은 현재 보고의 timeline·state 사실이 최신이다.')
    && blockNoReport.startsWith('심층 생각 (s2 · 12/25 14:46 정리):') && !blockNoReport.includes('보고 #'),
    'renderStrategyBlock includes based_on_report header and freshness notice when present, and preserves old header without based_on_report',
    sampleBlock.split('\n')[0]);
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
  const llm = createLlm({ table: makeTable({}), secrets: {}, home: T, bins });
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
  const s1 = extractSnapshot({ state: { body: { me: { hp: '200/200', hunger: 80, tile: '0,0', bag: { IronOre: 5, HeartBerry: 10 }, bag_free: '28/30' } }, world: { places: ['ore:IronOre@-10,20'] } } });
  const s2 = extractSnapshot({ state: { body: { me: { hp: '150/200', hunger: 75, tile: '-10,20', bag: { IronOre: 20, HeartBerry: 8 }, bag_free: '26/30' } }, world: { places: ['ore:IronOre@-10,20', 'boss:HiveMother@-90,10'] } } });
  const s3 = extractSnapshot({ state: { body: { me: { hp: '150/200', hunger: 75, tile: '-10,20', bag: { IronOre: 20, HeartBerry: 8 }, bag_free: '26/30' } }, world: { places: ['ore:IronOre@-10,20', 'boss:HiveMother@-90,10'] } } });
  const sNoBagFree = extractSnapshot({ state: { body: { me: { hp: '150/200', hunger: 75, tile: '-10,20', bag: { IronOre: 20, HeartBerry: 8 } } }, world: {} } });
  const fullText = formatStateDelta(s1, null);
  const fullNoBagFree = formatStateDelta(sNoBagFree, null);
  const deltaText = formatStateDelta(s2, s1);
  const deltaSameBagFree = formatStateDelta(s3, s2);
  const deltaClearedBagFree = formatStateDelta(sNoBagFree, s2);
  ok(s1.bagFree === '28/30' && sNoBagFree.bagFree === null
    && fullText.includes('착용 장비:') && fullText.includes('가방(빈칸 28/30): ')
    && fullNoBagFree.includes('\n가방: ') && !fullNoBagFree.includes('가방(빈칸')
    && deltaText.includes('IronOre: 20(+15)') && deltaText.includes('HeartBerry: 8(-2)') && deltaText.includes('가방 빈칸 변경: 26/30')
    && deltaText.includes('boss:HiveMother@-90,10') && !deltaText.includes('ore:IronOre@-10,20')
    && !deltaSameBagFree.includes('가방 빈칸 변경:')
    && deltaClearedBagFree.includes('가방 빈칸 변경: 없음'),
    'formatStateDelta: Turn 1 shows full state with bag_free when present, Turn 2+ shows latest values and bag_free changes only');

  const reinforceBody = { me: { hp: '200/200', gear: ['IronAxe 320/350'] }, inventory_actions: { equipment: ['[51] IronHelm'] } };
  ok(JSON.stringify(extractSnapshot({ state: { body: { ...reinforceBody, reinforce_options: ['IronAxe[슬롯 6] 내구도 320/350→700'] }, world: {} } }))
    === JSON.stringify(extractSnapshot({ state: { body: reinforceBody, world: {} } })), 'reinforce_options is not in the strategy snapshot');

  const memos = [
    { id: 'm1', at_text: '12/24 14:08', situation: 'down', text: '서쪽 주술사 화상 위험', links: ['cell:-16,-3', 'e:142'] },
    { id: 'm2', at_text: '12/24 15:10', situation: 'combat', text: '방어구 강화 후 주술사 안전 처치 가능', links: ['cell:-16,-3'], supersedes: 'm1' },
  ];
  const act = activeMemos(memos);
  const memoLook = resolveLookupRound(['memos', 'm2'], { memos, game }).text;
  ok(act.length === 1 && act[0].id === 'm2' && memoLook.split('당시 내 기록, 관찰 사실 아님').length === 3,
    'activeMemos: superseded m1 folds away; the memo index and a memo\'s own words both say they are no observation');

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
    aiPlayers: aiRoot, recall: true,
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

  // 5a. Default ON when omitted; explicit false / { on: false } disables cleanly (zero calls, zero files, no strategy field)
  const stratDefault = createStrategy({ root: aiRoot, logsDir, home: T, cfg: { aiPlayers: aiRoot }, table: makeTable({}), game, itemNames, llmCall: async () => ({ ok: false }) });
  const stratFalse = createStrategy({ root: aiRoot, logsDir, home: T, cfg: { aiPlayers: aiRoot, upperStrategy: false }, table: makeTable({}), game, itemNames, llmCall: async () => ({ ok: false }) });
  ok(['claude', 'gpt', 'gemini', 'grok'].every((m) => stratDefault.on(m)) && ['claude', 'gpt', 'gemini', 'grok'].every((m) => !stratFalse.on(m)),
    'upperStrategy defaults ON for all 4 members when omitted, and OFF when set to false');
  await plan(bodyOf('claude', 1, 'auto_on'), fakeClock);
  ok(stratCalls.length === 0 && !fs.existsSync(path.join(aiRoot, W, 'claude', SESSION_FILE)) && !fs.existsSync(path.join(aiRoot, W, 'claude', STATE_FILE)) && !('strategy' in planLogs[0]),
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
  ok(stratCalls.length === 1 && fs.existsSync(path.join(aiRoot, W, 'claude', SESSION_FILE)) && fs.existsSync(path.join(aiRoot, W, 'claude', STATE_FILE)) && fs.existsSync(path.join(aiRoot, W, 'claude', MEMOS_FILE)),
    'background Opus refresh ran after host_said and saved session + memos');

  // 5d. Fresh world2: initial `auto_on` NEVER blocks Sonnet synchronously (0ms wait), while background Opus runs s1 with full lookup enabled!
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
      return { lookup: ['memos'] };
    }
    return { keep_goal: false, roadmap: ['서쪽 우회 정찰'], goal: 'm1을 참고해 서쪽을 남쪽으로 우회 정찰한다', why: '주술사 회피', done_when: '새 구역 진입', cautions: ['주술사 회피'], free: '' };
  };

  const w2Body1 = makePlanBody({
    member: 'claude', world: W2, report_id: 10, goal_rev: 1,
    report: { wake: { trigger: 'auto_on' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
  });
  const tBeforeW2 = fakeClock;
  const callsBeforeW2 = stratCalls.length;
  const resW2 = await plan(w2Body1, fakeClock);
  const lastSonnetTurn = planCalls.at(-1).turn;
  ok(resW2.out.ok && fakeClock === tBeforeW2 && stratCalls.length === callsBeforeW2 && resW2.out.searches === 1
    && !lastSonnetTurn.includes('project: 없음')
    && !('strategy_signal' in resW2.out.answer) && !resW2.out.raw.includes('strategy_signal'),
    'initial auto_on: zero sync block on Sonnet, omits duplicate lasting.project, preserves Sonnet recall, and strips strategy_signal from answer & raw');

  // Background refresh triggered by `no_brief` on initial `auto_on` executes lookup from Turn 1 and saves s1!
  await new Promise((r) => setTimeout(r, 80));
  const sessW2 = JSON.parse(fs.readFileSync(path.join(aiRoot, W2, 'claude', SESSION_FILE), 'utf8'));
  const stateW2 = JSON.parse(fs.readFileSync(path.join(aiRoot, W2, 'claude', STATE_FILE), 'utf8'));
  const w2FollowRes = await plan({ ...w2Body1, report_id: 101, report: { ...w2Body1.report, wake: { trigger: 'periodic' } } }, fakeClock + 10_000);
  ok(stateW2.latest_brief?.goal.includes('남쪽으로 우회') && sessW2.turn_count === 2
    && stratCalls.at(-1).session?.resumeId === sessW2.cli_session_id
    && planCalls.at(-1).turn.includes('심층 생각 (s1') && w2FollowRes.out.ok,
    'background initial refresh: runs multi-round lookup on s1, persists session, and injects s1 on next Surface turn');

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
  //     in-flight stale clean discard + queueing without 300k event flood, and lookupOnly rejection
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

    // formatEventDigest always caps backlog even when afterId === 0 and initialTail === 0, while protecting host chat & rejected plans after afterId > 0
    const fakeDigestEvents = Array.from({ length: 150 }, (_, i) => ({ id: i + 1, kind: 'act', line: `[e:${i + 1}] 12/24 12:00 서로 다른 작업 ${i + 1} 완료 (${String.fromCharCode(65 + (i % 26))})` }));
    const cappedDigest = formatEventDigest(fakeDigestEvents, 0, { initialTail: 0, maxEvents: 60 });
    const protectedEvents = [
      { id: 11, kind: 'chat', isHostChat: true, line: '[e:11] 12:01 말 Luminous(호스트): "앞으로 농사는 네가 맡아줘"' },
      { id: 12, kind: 'plan_result', isRejectedPlan: true, line: '[e:12] 12:02 판단 accepted: set-refused maintain — "..." (버린 까닭: 정비 시설 UpgradeForge 없음)' },
      ...Array.from({ length: 80 }, (_, i) => ({ id: 20 + i, kind: 'act', line: `[e:${20 + i}] 12:05 일반 작업 ${i} 완료 (${String.fromCharCode(65 + (i % 26))})` })),
    ];
    const protDigest = formatEventDigest(protectedEvents, 10, { maxEvents: 60 });
    ok(cappedDigest.includes('앞선 일반 사건 90건은 생략됨') && cappedDigest.split('\n').length <= 62
      && protDigest.includes('앞으로 농사는 네가 맡아줘') && protDigest.includes('UpgradeForge 없음'),
      'formatEventDigest: caps general event backlogs to maxEvents while exempting host chat & rejected plans from 60-cap truncation');

    // Huge event range e:1~MAX_SAFE_INTEGER resolves in O(|eventIds|) without looping over non-existent IDs
    const tRange0 = Date.now();
    const hugeRangeLinks = normalizeMemoLinks(['e:1~9007199254740991'], { eventIds: new Set([1, 42, 77]) });
    ok(Date.now() - tRange0 < 50 && JSON.stringify(hugeRangeLinks) === JSON.stringify(['e:1', 'e:42', 'e:77']),
      'normalizeMemoLinks: huge e:a~b range resolves over eventIds set without unbounded loop');

    // Initial auto_on establishes s1 in background without blocking Surface
    const beforeCalls = stratCalls.length;
    nextStratReply = () => ({
      keep_goal: false,
      roadmap: ['철 장비 준비', '서쪽 탐사'],
      goal: '철 광석을 모아 철 방패를 만들고 소형 등불과 등불도 챙긴다',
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
    await new Promise((r) => setTimeout(r, 60));
    const s3Init = JSON.parse(fs.readFileSync(path.join(aiRoot, W3, 'claude', STATE_FILE), 'utf8'));
    ok(stratCalls.length === beforeCalls + 1 && s3Init.latest_brief.id === 's1' && s3Init.latest_brief.rev === 1
      && s3Init.latest_brief.based_on_report === 1
      && s3Init.latest_brief.goal.includes('소형 등불과 등불도 챙긴다') && !s3Init.latest_brief.goal.includes('미확인 대상'),
      'W3 initial auto_on establishes s1:r1 with based_on_report=1 and preserves natural text (소형 등불/등불) verbatim without masking');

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
    const s3Kept = JSON.parse(fs.readFileSync(path.join(aiRoot, W3, 'claude', STATE_FILE), 'utf8'));
    const h3Rows = fs.readFileSync(path.join(aiRoot, W3, 'claude', HISTORY_FILE), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
    ok(s3Kept.latest_brief.id === 's1' && s3Kept.latest_brief.rev === 2 && s3Kept.latest_brief.turns_kept === 2
      && s3Kept.latest_brief.based_on_report === 4
      && s3Kept.latest_brief.cautions.length === 0 && h3Rows.length === 1 && h3Rows[0].goal.includes('제련된 철 주괴') && h3Rows[0].based_on_report === 4,
      'keep_goal: true preserves s1 ID, increments rev & turns_kept, updates based_on_report & history in place, and clears empty cautions');

    // Periodic refresh with keep_goal: true and NO surface field changes keeps previous based_on_report AND at_text synchronized
    const atTextBeforeNoop = s3Kept.latest_brief.at_text;
    const reportBeforeNoop = s3Kept.latest_brief.based_on_report;
    fakeClock += 11 * 60_000;
    nextStratReply = () => ({ keep_goal: true });
    await plan(makePlanBody({
      member: 'claude', world: W3, report_id: 41, goal_rev: 1,
      report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
    }), fakeClock);
    await new Promise((r) => setTimeout(r, 60));
    const s3Noop = JSON.parse(fs.readFileSync(path.join(aiRoot, W3, 'claude', STATE_FILE), 'utf8'));
    ok(s3Noop.latest_brief.id === 's1' && s3Noop.latest_brief.brief_rev === 2
      && s3Noop.latest_brief.based_on_report === reportBeforeNoop && s3Noop.latest_brief.at_text === atTextBeforeNoop,
      'keep_goal: true without surface field changes preserves based_on_report and at_text in sync',
      JSON.stringify({ reportBeforeNoop, gotReport: s3Noop.latest_brief.based_on_report, atTextBeforeNoop, gotAt: s3Noop.latest_brief.at_text }));

    // lookupOnly intermediate reply: when lookup keeps repeating identical query, duplicate-query guard asks once for final JSON and rejects if still lookupOnly
    fakeClock += 11 * 60_000;
    nextStratReply = () => ({ lookup: ['m999'] });
    await plan(makePlanBody({
      member: 'claude', world: W3, report_id: 5, goal_rev: 1,
      report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
    }), fakeClock);
    await new Promise((r) => setTimeout(r, 80));
    const s3AfterBadLookup = JSON.parse(fs.readFileSync(path.join(aiRoot, W3, 'claude', STATE_FILE), 'utf8'));
    ok(s3AfterBadLookup.latest_brief.id === 's1' && s3AfterBadLookup.latest_brief.goal.includes('제련된 철 주괴'),
      'lookupOnly reply is rejected without overwriting existing strategy brief');

    // In-flight Opus concurrency: host chat arriving mid-search does NOT discard the running Opus search (Surface handles live chat in multi-turn),
    // and buffered host speech is delivered cleanly on the next periodic/signal Opus check!
    fakeClock += 11 * 60_000; // clear 30s backoff and trigger periodic
    let releaseFirstOpus;
    const firstOpusGate = new Promise((res) => { releaseFirstOpus = res; });
    let concurrentCallIdx = 0;
    const slowSeenTurns = [];
    const slowStrategy = createStrategy({
      root: aiRoot, logsDir, home: T, cfg, table: makeTable({}), game, itemNames,
      now: () => fakeClock,
      llmCall: async (o) => {
        concurrentCallIdx++;
        slowSeenTurns.push(o.turn);
        if (concurrentCallIdx === 1) {
          await firstOpusGate;
          return {
            ok: true,
            text: JSON.stringify({ keep_goal: false, roadmap: ['조사 완료 방향'], goal: '깊은 조사 완료 목표', why: '이전', done_when: '이전', cautions: [] }),
            ms: 100, model: o.model, effort: o.effort, way: o.way, session_id: 'sess-kept',
            usage: { input: 5000, output: 100, cost_usd: 0.05 },
          };
        }
        return {
          ok: true,
          text: JSON.stringify({ keep_goal: false, roadmap: ['호스트 부탁 정리'], goal: '호스트가 맡긴 농사 역할을 정리한다', why: '정기 점검', done_when: '완료', cautions: [], standing: ['기지 농사 맡기'] }),
          ms: 100, model: o.model, effort: o.effort, way: o.way, session_id: 'sess-kept',
          usage: { input: 5200, output: 100, cost_usd: 0.06 },
        };
      },
    });
    const planSlow = createPlan({
      MEMBERS, cfg, game, briefFor: (id) => `너는 ${MEMBERS[id].name}다.`,
      busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
      log: () => {}, recallLog: () => {},
      lasting, strategy: slowStrategy,
      call: async (_member, _brief, turn) => {
        const rid = +(turn.match(/보고 번호 (\d+)/) || [])[1];
        const hasTask = turn.includes('구리 광석 20개');
        const ans = hasTask
          ? { decision: 'set', for: { report: rid, goal_rev: 1 }, goal: { do: 'gather', item: '구리 광석', count: 20 }, order: 'answered', say: '내가 챙길게!' }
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

    // While Opus #1 is in-flight, host chats a request -> Surface responds immediately; Opus #1 is NOT discarded!
    await planSlow(makePlanBody({
      member: 'claude', world: W3, report_id: 7, goal_rev: 1,
      report: {
        wake: { trigger: 'host_said' },
        timeline: [{ kind: 'chat', id: 701, host: true, text: '구리 광석 20개 캐줘, 그리고 앞으로 농사도 맡아줘' }],
        state: { work: { host_orders: [{ id: 99, active: true, state: '받음', text: '구리 광석 20개 캐줘, 그리고 앞으로 농사도 맡아줘' }] }, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} },
        recent: {},
      },
    }), fakeClock);

    releaseFirstOpus();
    await new Promise((r) => setTimeout(r, 60));
    const s3AfterFirst = JSON.parse(fs.readFileSync(path.join(aiRoot, W3, 'claude', STATE_FILE), 'utf8'));
    // Now advance past W3's refreshMin (11 minutes) to the next periodic check -> buffered host speech from report #7 is delivered to Opus #2!
    fakeClock += 11 * 60_000;
    await planSlow(makePlanBody({
      member: 'claude', world: W3, report_id: 8, goal_rev: 1,
      report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', hunger: 90, tile: '0,0' } }, world: {} }, recent: {} },
    }), fakeClock);
    await new Promise((r) => setTimeout(r, 60));
    const s3Final = JSON.parse(fs.readFileSync(path.join(aiRoot, W3, 'claude', STATE_FILE), 'utf8'));
    ok(s3AfterFirst.latest_brief.goal === '깊은 조사 완료 목표'
      && concurrentCallIdx === 2
      && slowSeenTurns[1].includes('구리 광석 20개 캐줘, 그리고 앞으로 농사도 맡아줘')
      && s3Final.latest_brief.goal.includes('농사 역할'),
      'mid-search host chat does not discard in-flight Opus research, and buffered host speech is consolidated on the next periodic check');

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

    // Stage 2: Codex teammates (gpt/gemini/grok) default 4-member activation, gpt-6.2-sol medium routing, reasoning usage sum, and activeCliSessionIds()
    {
      const W5 = 'f'.repeat(32);
      fs.mkdirSync(path.join(aiRoot, W5, 'gpt'), { recursive: true });
      fs.mkdirSync(path.join(aiRoot, W5, 'gemini'), { recursive: true });
      const defaultTable = makeTable({
        characters: {
          claude: { way: 'claude-cli', model: 'claude-sonnet-5-5', effort: 'low' },
          gpt: { way: 'codex-cli', model: 'gpt-6.1-terra', effort: 'low' },
          gemini: { way: 'gemini-api', model: 'gemini-4-helium', effort: 'low' },
          grok: { way: 'openai-api', model: 'gpt-6.1-terra', effort: 'low' },
        },
      });
      const stratAll = createStrategy({
        root: aiRoot, logsDir, home: T,
        cfg: { aiPlayers: aiRoot, upperStrategy: { on: true } },
        table: defaultTable, game, itemNames,
        now: () => fakeClock,
        llmCall: async (o) => {
          const isLookup = !o.turn.includes('[조회 결과]');
          return {
            ok: true,
            text: JSON.stringify(isLookup
              ? { lookup: ['memos'] }
              : { keep_goal: false, roadmap: ['기지 확장'], goal: '북쪽 광맥 정찰', why: '자원 확보', done_when: '광맥 발견', cautions: [] }),
            ms: 30, model: o.model, effort: o.effort, way: o.way,
            session_id: o.session?.resumeId || 'codex-strat-tid-1',
            usage: { input: 12000, cached: o.session?.resumeId ? 10500 : 8000, cache_write: null, output: 180, reasoning: 95 },
          };
        },
      });
      ok(['claude', 'gpt', 'gemini', 'grok'].every((m) => stratAll.on(m)),
        'upperStrategy.on enables all 4 members by default when members list is omitted');
      ok(JSON.stringify(stratAll.settings('claude')) === JSON.stringify({ way: 'claude-cli', model: 'claude-opus-5-6', effort: 'medium' })
        && JSON.stringify(stratAll.settings('gpt')) === JSON.stringify({ way: 'codex-cli', model: 'gpt-6.2-sol', effort: 'medium' })
        && JSON.stringify(stratAll.settings('gemini')) === JSON.stringify({ way: 'gemini-api', model: 'gemini-4-neon', effort: 'medium' })
        && JSON.stringify(stratAll.settings('grok')) === JSON.stringify({ way: 'openai-api', model: 'gpt-6.2-sol', effort: 'medium' }),
        'modelEntryFor routes Claude -> claude-opus-5-6, Codex/OpenAI -> gpt-6.2-sol, Gemini API -> gemini-4-neon (all medium)',
        JSON.stringify({ claude: stratAll.settings('claude'), gpt: stratAll.settings('gpt'), gemini: stratAll.settings('gemini'), grok: stratAll.settings('grok') }));

      // Gemini API multi-turn deep-thought lookup + raw_parts preservation + cleanStr parts stripping + 28m TTL rotation + wayReady guard + failure detail_raw
      const gemSeen = [];
      let gemStep = 0;
      let gemReadyFlag = false;
      const stratGem = createStrategy({
        root: aiRoot, logsDir, home: T,
        cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, geminiEffort: 'high' } },
        table: defaultTable, game, itemNames,
        wayReady: (w) => (w === 'gemini-api' ? { way: w, ready: gemReadyFlag, error: gemReadyFlag ? null : 'login', detail: gemReadyFlag ? '' : 'not logged in' } : { way: w, ready: true, error: null, detail: '' }),
        now: () => fakeClock,
        llmCall: async (o) => {
          gemStep++;
          gemSeen.push({ way: o.way, model: o.model, effort: o.effort, turn: o.turn, messages: structuredClone(o.session?.messages || []), msgLen: o.session?.messages?.length ?? -1, hasLookupRes: o.turn.includes('[조회 결과]') });
          if (gemStep === 1) {
            const t = JSON.stringify({ lookup: ['memos'] });
            return {
              ok: true, text: t, raw_parts: [{ text: 'think-lookup', thought: true }, { text: t, thoughtSignature: 'gem-sig-1' }],
              ms: 25, model: o.model, effort: o.effort, way: o.way,
              usage: { input: 11000, cached: 9000, cache_write: 0, output: 140, reasoning: 60 },
            };
          }
          if (gemStep === 2) {
            const t = JSON.stringify({ keep_goal: false, roadmap: ['구리 제련'], goal: '광석 채굴', why: '장비 준비', done_when: '주괴 20개', cautions: [] });
            return {
              ok: true, text: t, raw_parts: [{ text: 'think-final', thought: true }, { text: t, thoughtSignature: 'gem-sig-2' }],
              ms: 25, model: o.model, effort: o.effort, way: o.way,
              usage: { input: 11500, cached: 10000, cache_write: 0, output: 140, reasoning: 60 },
            };
          }
          if (gemStep === 3) {
            // Natural output text and raw_parts/thoughtSignature are preserved verbatim without mechanical string scrubbing
            const t = JSON.stringify({ keep_goal: false, roadmap: ['정찰'], goal: '소형 등불을 들고 등불 주변 어둠을 살핀다', why: '확인', done_when: '완료', cautions: [] });
            return {
              ok: true, text: t, raw_parts: [{ text: 'lantern thought', thought: true }, { text: t, thoughtSignature: 'gem-sig-3' }],
              ms: 25, model: o.model, effort: o.effort, way: o.way,
              usage: { input: 12000, cached: 10500, cache_write: 0, output: 140, reasoning: 60 },
            };
          }
          if (gemStep === 4) {
            // 29m later (> 28m THIRTY_MIN_MS): session rotates cleanly!
            const t = JSON.stringify({ keep_goal: true, goal: '광석 채굴' });
            return {
              ok: true, text: t, raw_parts: [{ text: t, thoughtSignature: 'gem-sig-4' }],
              ms: 25, model: o.model, effort: o.effort, way: o.way,
              usage: { input: 9000, cached: 7000, cache_write: 0, output: 80, reasoning: 20 },
            };
          }
          return { ok: false, error: 'server', detail: 'server error: Gemini API 오류(500 INTERNAL)', detail_raw: 'HTTP 500 INTERNAL: backend boom', text: '', ms: 10, usage: null };
        },
      });
      const bpUnready = await stratGem.beforePlan({ body: { world: W5, report_id: 1, report: { wake: { trigger: 'auto_on' }, state: { work: {} } } }, ctx: null, member: 'gemini' });
      gemReadyFlag = true;
      const bpReady = await stratGem.beforePlan({ body: { world: W5, report_id: 1, report: { wake: { trigger: 'auto_on' }, state: { work: {} } } }, ctx: null, member: 'gemini' });
      ok(bpUnready.active === false && bpReady.active === true, 'wayReady guard keeps beforePlan inactive when strategy way is not ready and no brief exists', JSON.stringify({ bpUnready: bpUnready.active, bpReady: bpReady.active }));

      const frozenGem1 = freezeStrategyInput({
        ctx: null, game, itemNames, root: aiRoot, world: W5, member: 'gemini', memberName: 'Gemini',
        report: { state: { body: { me: { hp: '200/200', tile: '0,0' } } } }, reportId: 1, recvAt: fakeClock, reasons: ['initial'],
      });
      const rGem1 = await stratGem.runOnce(frozenGem1, { sync: false, allowLookup: true });
      fakeClock += 60 * 1000;
      const frozenGem2 = freezeStrategyInput({
        ctx: null, game, itemNames, root: aiRoot, world: W5, member: 'gemini', memberName: 'Gemini',
        report: { state: { body: { me: { hp: '195/200', tile: '2,0' } } } }, reportId: 2, recvAt: fakeClock, reasons: ['periodic'],
      });
      const rGem2 = await stratGem.runOnce(frozenGem2, { sync: false, allowLookup: false });
      const gemSessAfterClean = JSON.parse(fs.readFileSync(path.join(aiRoot, W5, 'gemini', SESSION_FILE), 'utf8'));
      // Advance 29 minutes (> 28m THIRTY_MIN_MS, < 58m ONE_HOUR_MS): gemini-api must rotate to fresh recovery session
      fakeClock += 29 * 60 * 1000;
      const frozenGem3 = freezeStrategyInput({
        ctx: null, game, itemNames, root: aiRoot, world: W5, member: 'gemini', memberName: 'Gemini',
        report: { state: { body: { me: { hp: '190/200', tile: '4,0' } } } }, reportId: 3, recvAt: fakeClock, reasons: ['periodic'],
      });
      const rGem3 = await stratGem.runOnce(frozenGem3, { sync: false, allowLookup: false });
      // Trigger failure to confirm detail_raw is logged in strategy.jsonl
      fakeClock += 60 * 1000;
      const rGemFail = await stratGem.runOnce(frozenGem3, { sync: false, allowLookup: false });
      const stratLogLines = fs.readFileSync(path.join(logsDir, LOG_FILE), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
      const failLogRow = stratLogLines.at(-1);
      ok(rGem1.ok && rGem1.lookupUsed && rGem2.ok && rGem3.ok && !rGemFail.ok
        && gemSeen.length === 5
        && gemSeen[0].way === 'gemini-api' && gemSeen[0].model === 'gemini-4-neon' && gemSeen[0].effort === 'high' && gemSeen[0].msgLen === 0
        && gemSeen[1].msgLen === 2 && gemSeen[1].hasLookupRes && gemSeen[1].messages[1].parts?.[1]?.thoughtSignature === 'gem-sig-1'
        && gemSeen[2].msgLen === 4 && gemSeen[2].messages[3].parts?.[1]?.thoughtSignature === 'gem-sig-2'
        && gemSessAfterClean.turns.at(-1).content.includes('소형 등불을 들고 등불 주변')
        && gemSessAfterClean.turns.at(-1).parts?.[1]?.thoughtSignature === 'gem-sig-3'
        && gemSeen[3].msgLen === 0 && gemSeen[3].turn.includes('[세션 복원 기준점]')
        && failLogRow.ok === false && failLogRow.detail_raw === 'HTTP 500 INTERNAL: backend boom',
        'Gemini API strategy preserves raw_parts/thoughtSignature and verbatim text (등불), rotates after 28m TTL, and logs detail_raw on failure',
        JSON.stringify({ rGem1: rGem1.ok, rGem2: rGem2.ok, rGem3: rGem3.ok, lastTurnKeys: Object.keys(gemSessAfterClean.turns.at(-1) || {}), msgLens: gemSeen.map((g) => g.msgLen), failLogRow }));

      // Delta-review fixes:
      // (1) Unready wayReady disables beforePlan/afterPlan/runOnce even when latest_brief already exists on disk
      gemReadyFlag = false;
      const callsBeforeUnreadyBrief = gemSeen.length;
      const bpUnreadyWithBrief = await stratGem.beforePlan({ body: { world: W5, report_id: 4, report: { wake: { trigger: 'periodic' }, state: { work: {} } } }, ctx: null, member: 'gemini' });
      fakeClock += 15 * 60 * 1000;
      stratGem.afterPlan({
        body: { world: W5, report_id: 4, report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '190/200', tile: '4,0' } } } } },
        ctx: null, member: 'gemini', memberName: 'Gemini', recvAt: fakeClock, accepted: true, answer: { decision: 'keep' },
      });
      await new Promise((r) => setTimeout(r, 30));
      const rUnreadyRunOnce = await stratGem.runOnce(frozenGem3, { sync: false, allowLookup: false });
      ok(bpUnreadyWithBrief.active === false && rUnreadyRunOnce.ok === false && rUnreadyRunOnce.error === 'not_ready' && gemSeen.length === callsBeforeUnreadyBrief,
        'unready wayReady keeps beforePlan inactive, skips afterPlan refresh, and blocks runOnce with not_ready even when latest_brief exists',
        JSON.stringify({ bpActive: bpUnreadyWithBrief.active, rUnreadyRunOnce, callsDelta: gemSeen.length - callsBeforeUnreadyBrief }));

      // (2) Unsupported effort (geminiEffort: 'max') makes isEntryReady false even when wayReady reports ready
      let badEffortCalls = 0;
      const stratBadEffort = createStrategy({
        root: aiRoot, logsDir, home: T,
        cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, geminiEffort: 'max' } },
        table: defaultTable, game, itemNames,
        wayReady: (w) => ({ way: w, ready: true, error: null, detail: '' }),
        now: () => fakeClock,
        llmCall: async () => { badEffortCalls++; return { ok: true, text: '{}' }; },
      });
      const bpBadEffort = await stratBadEffort.beforePlan({ body: { world: W5, report_id: 5, report: { wake: { trigger: 'periodic' }, state: { work: {} } } }, ctx: null, member: 'gemini' });
      stratBadEffort.afterPlan({
        body: { world: W5, report_id: 5, report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '190/200', tile: '4,0' } } } } },
        ctx: null, member: 'gemini', memberName: 'Gemini', recvAt: fakeClock, accepted: true, answer: { decision: 'keep' },
      });
      await new Promise((r) => setTimeout(r, 30));
      const rBadEffort = await stratBadEffort.runOnce(frozenGem3, { sync: false, allowLookup: false });
      ok(bpBadEffort.active === false && rBadEffort.ok === false && rBadEffort.error === 'not_ready' && badEffortCalls === 0,
        'unsupported geminiEffort:max makes isEntryReady false across beforePlan/afterPlan/runOnce even when wayReady is ready',
        JSON.stringify({ bpActive: bpBadEffort.active, rBadEffort, badEffortCalls }));

      // (3) KG_DATA-independent inline game test: Gemini raw_parts & thoughtSignature stay intact on intermediate lookup and final turns (including abbreviated item words like "소형 등불"/"등불")
      const WGemSan = '9'.repeat(32);
      fs.mkdirSync(path.join(aiRoot, WGemSan, 'gemini'), { recursive: true });
      const inlineSanGame = {
        nodes: {
          'o:5000': { id: 5000, type: 'Creature', name: 'Azeos', ko: '하늘 거인 아제오스', alias: ['아제오스'], role: ['creature'] },
          'o:5001': { id: 5001, type: 'Item', name: 'Lantern', ko: '등불', role: ['item'] },
          'o:1500': { id: 1500, type: 'Item', name: 'SmallLantern', ko: '소형 등불', role: ['item'] },
        },
        byName: new Map([['Azeos', 'o:5000'], ['Lantern', 'o:5001'], ['SmallLantern', 'o:1500']]),
      };
      const inlineSanNames = createItemNames(inlineSanGame);
      let sanStep = 0;
      const stratGemSan = createStrategy({
        root: aiRoot, logsDir, home: T,
        cfg: { aiPlayers: aiRoot, upperStrategy: { on: true } },
        table: defaultTable, game: inlineSanGame, itemNames: inlineSanNames,
        now: () => fakeClock,
        llmCall: async (o) => {
          sanStep++;
          if (sanStep === 1) {
            const t = JSON.stringify({ lookup: ['memos'] });
            return {
              ok: true, text: t,
              raw_parts: [{ text: '중간 추론: 소형 등불과 등불 비교', thought: true }, { text: t, thoughtSignature: 'sig-mid' }],
              ms: 10, model: o.model, effort: o.effort, way: o.way, usage: { input: 1000, cached: 0, cache_write: 0, output: 50, reasoning: 20 },
            };
          }
          if (sanStep === 2) {
            const t = JSON.stringify({ keep_goal: false, roadmap: ['등불 확인'], goal: '소형 등불(등불)을 착용하고 탐험한다', why: '시야 확보', done_when: '완료', cautions: [] });
            return {
              ok: true, text: t,
              raw_parts: [{ text: '최종 추론: 등불 착용 우선', thought: true }, { text: t, thoughtSignature: 'sig-fin' }],
              ms: 10, model: o.model, effort: o.effort, way: o.way, usage: { input: 1200, cached: 800, cache_write: 0, output: 60, reasoning: 20 },
            };
          }
          const t = JSON.stringify({ keep_goal: true, goal: '소형 등불(등불)을 착용하고 탐험한다' });
          return {
            ok: true, text: t,
            raw_parts: [{ text: '\n등불 점검\n', thought: true }, { text: t, thoughtSignature: 'sig-clean' }],
            ms: 10, model: o.model, effort: o.effort, way: o.way, usage: { input: 1300, cached: 1000, cache_write: 0, output: 40, reasoning: 10 },
          };
        },
      });
      const inlineSanCtx = { view: { open: new Set(['o:1500']), seen: new Set() } };
      const frozenSan1 = freezeStrategyInput({
        ctx: inlineSanCtx, game: inlineSanGame, itemNames: inlineSanNames, root: aiRoot, world: WGemSan, member: 'gemini', memberName: 'Gemini',
        report: { state: { body: { me: { hp: '200/200', tile: '0,0', bag: { SmallLantern: 1 } } } } }, reportId: 1, recvAt: fakeClock, reasons: ['initial'],
      });
      const rSan1 = await stratGemSan.runOnce(frozenSan1, { sync: false, allowLookup: true });
      const sanSess1 = JSON.parse(fs.readFileSync(path.join(aiRoot, WGemSan, 'gemini', SESSION_FILE), 'utf8'));
      const sanState1 = JSON.parse(fs.readFileSync(path.join(aiRoot, WGemSan, 'gemini', STATE_FILE), 'utf8'));
      fakeClock += 60 * 1000;
      const frozenSan2 = freezeStrategyInput({
        ctx: inlineSanCtx, game: inlineSanGame, itemNames: inlineSanNames, root: aiRoot, world: WGemSan, member: 'gemini', memberName: 'Gemini',
        report: { state: { body: { me: { hp: '200/200', tile: '1,0', bag: { SmallLantern: 1 } } } } }, reportId: 2, recvAt: fakeClock, reasons: ['periodic'],
      });
      const rSan2 = await stratGemSan.runOnce(frozenSan2, { sync: false, allowLookup: false });
      const sanSess2 = JSON.parse(fs.readFileSync(path.join(aiRoot, WGemSan, 'gemini', SESSION_FILE), 'utf8'));
      ok(rSan1.ok && rSan2.ok && sanSess1.turns.length === 4
        && sanState1.latest_brief.goal === '소형 등불(등불)을 착용하고 탐험한다'
        && sanSess1.turns[1].parts?.[1]?.thoughtSignature === 'sig-mid'
        && sanSess1.turns[3].parts?.[1]?.thoughtSignature === 'sig-fin'
        && sanSess2.turns.at(-1).parts?.[1]?.thoughtSignature === 'sig-clean',
        'Gemini raw_parts/thoughtSignature and abbreviated item names (소형 등불/등불) are preserved intact across lookup and final turns',
        JSON.stringify({ goal: sanState1.latest_brief?.goal, midSig: sanSess1.turns[1]?.parts?.[1]?.thoughtSignature, finSig: sanSess1.turns[3]?.parts?.[1]?.thoughtSignature, cleanSig: sanSess2.turns.at(-1)?.parts?.[1]?.thoughtSignature }));

      const frozenGpt = freezeStrategyInput({
        ctx: null, game, itemNames, root: aiRoot, world: W5, member: 'gpt', memberName: 'ChatGPT',
        report: { state: { body: { me: { hp: '200/200', tile: '0,0' } } } }, reportId: 1, recvAt: fakeClock, reasons: ['initial'],
      });
      const rGpt1 = await stratAll.runOnce(frozenGpt, { sync: false, allowLookup: true });
      ok(rGpt1.ok && rGpt1.lookupUsed && rGpt1.usage?.reasoning === 190 && rGpt1.usage?.cache_write === null
        && stratAll.activeCliSessionIds().includes('codex-strat-tid-1'),
        'Codex strategy 2-round lookup preserves reasoning token sum, keeps cache_write null, and exposes cli_session_id in activeCliSessionIds()',
        JSON.stringify({ usage: rGpt1.usage, ids: stratAll.activeCliSessionIds() }));

      // Review fixes:
      // (a) Empty members: [] enables 0 members; mixed/typo upperStrategy config does not silently cross-bill or leak wrong-family model
      const stratEmpty = createStrategy({ root: aiRoot, logsDir, home: T, cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, members: [] } }, table: defaultTable, game, itemNames, llmCall: async () => ({ ok: false }) });
      const stratMixed = createStrategy({
        root: aiRoot, logsDir, home: T,
        cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, way: 'codex-cli', model: 'gpt-6.2-sol', byMember: { claude: { way: 'claude-cli' }, gemini: { way: 'gemini-api' }, gpt: { way: 'codex_typo' } } } },
        table: defaultTable, game, itemNames, llmCall: async () => ({ ok: false }),
      });
      ok(!stratEmpty.on('claude') && !stratEmpty.on('gpt')
        && stratMixed.settings('claude').model === 'claude-opus-5-6'
        && stratMixed.settings('gemini').model === 'gemini-4-neon'
        && stratMixed.settings('gpt').way === 'codex_typo',
        'strategy settings: members:[] disables all, cross-family u.model never leaks into overridden claude/gemini ways, and way typos pass through to entryProblem',
        JSON.stringify({ claude: stratMixed.settings('claude'), gemini: stratMixed.settings('gemini'), gpt: stratMixed.settings('gpt') }));

      // (b) Stale mid-lookup abort (on world rejoin / joinSess change) skips extra lookup calls, avoids 30s backoff, persists force_fresh_next to disk, and drops dirty session from activeCliSessionIds()
      let staleLookupCalls = 0;
      const stratStale = createStrategy({
        root: aiRoot, logsDir, home: T,
        cfg: { aiPlayers: aiRoot, upperStrategy: { on: true } },
        table: defaultTable, game, itemNames,
        now: () => fakeClock,
        llmCall: async (o) => {
          staleLookupCalls++;
          // Simulate character rejoining world (`joinSess` changing from j_old -> j_new) while Round 1 of resumed strategy turn is running!
          await stratStale.beforePlan({
            body: { world: W5, report_id: 99, report: { wake: { trigger: 'auto_on' }, state: { work: {} } } },
            ctx: { store: { rows: () => [{ id: 1, sess: 'j_new' }] } }, member: 'gpt', memberName: 'ChatGPT', recvAt: fakeClock,
          });
          return {
            ok: true,
            text: JSON.stringify({ lookup: ['memos'] }),
            ms: 20, model: o.model, effort: o.effort, way: o.way,
            session_id: 'codex-strat-tid-1',
            usage: { input: 13000, cached: 11000, cache_write: null, output: 50, reasoning: 20 },
          };
        },
      });
      const frozenGptWithJoin = { ...frozenGpt, joinSess: 'j_old' };
      const rStale = await stratStale.runOnce(frozenGptWithJoin, { sync: false, allowLookup: true });
      const diskAfterStale = JSON.parse(fs.readFileSync(path.join(aiRoot, W5, 'gpt', SESSION_FILE), 'utf8'));
      ok(rStale.ok && rStale.stale && staleLookupCalls === 1 && diskAfterStale.force_fresh_next === true
        && !stratStale.activeCliSessionIds().includes('codex-strat-tid-1'),
        'stale mid-lookup stops before Round 2 without incomplete_lookup backoff, persists force_fresh_next on disk, and unprotects dirty thread',
        JSON.stringify({ rStale, staleLookupCalls, forceFresh: diskAfterStale.force_fresh_next, activeIds: stratStale.activeCliSessionIds() }));

      // (c) 2nd-round review fixes: pre-resume guard is on disk while CLI runs, and a lookup failure after rejoin discards as stale WITHOUT 30s backoff
      const W6 = 'a'.repeat(32);
      fs.mkdirSync(path.join(aiRoot, W6, 'gpt'), { recursive: true });
      let sawDiskForceFreshDuringResume = false;
      let stepW6 = 0;
      const stratW6 = createStrategy({
        root: aiRoot, logsDir, home: T,
        cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, way: 'codex-cli', effort: 'low', byMember: { gpt: { way: 'openai-api' }, claude: { way: '' } } } },
        table: defaultTable, game, itemNames,
        now: () => fakeClock,
        llmCall: async () => ({ ok: false }),
      });
      ok(stratW6.settings('gpt').effort === 'low' && stratW6.settings('claude').way === '',
        'shared effort inherits across ways and empty-string explicit way passes through to entryProblem',
        JSON.stringify({ gpt: stratW6.settings('gpt'), claude: stratW6.settings('claude') }));

      const stratW6Cli = createStrategy({
        root: aiRoot, logsDir, home: T,
        cfg: { aiPlayers: aiRoot, upperStrategy: { on: true } },
        table: defaultTable, game, itemNames,
        now: () => fakeClock,
        llmCall: async (o) => {
          const n = ++stepW6;
          if (n === 2) {
            const midDisk = JSON.parse(fs.readFileSync(path.join(aiRoot, W6, 'gpt', SESSION_FILE), 'utf8'));
            sawDiskForceFreshDuringResume = midDisk.force_fresh_next === true;
            return { ok: true, text: JSON.stringify({ lookup: ['memos'] }), ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'tid-w6', usage: null };
          }
          if (n === 3) {
            await stratW6Cli.beforePlan({
              body: { world: W6, report_id: 50, report: { wake: { trigger: 'auto_on' }, state: { work: {} } } },
              ctx: { store: { rows: () => [{ id: 1, sess: 'j_rejoin' }] } }, member: 'gpt', memberName: 'ChatGPT', recvAt: fakeClock,
            });
            return { ok: false, error: 'server', detail: 'transient lookup err', text: '', ms: 5, usage: null };
          }
          return {
            ok: true,
            text: JSON.stringify({ keep_goal: false, roadmap: ['채집'], goal: '광석 채집', why: '지시 수행', done_when: '완료', cautions: [] }),
            ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'tid-w6',
            usage: { input: 14100, cached: 9000, cache_write: null, output: 100, reasoning: 20 },
          };
        },
      });
      stepW6 = 0;
      const hashOrderRep = { state: { work: { host_orders: [{ id: 7, state: '따름', text: '광석##모아' }] }, body: { me: { hp: '200/200', tile: '0,0' } } } };
      await stratW6Cli.beforePlan({ body: { world: W6, report_id: 1, report: { wake: { trigger: 'periodic' }, ...hashOrderRep } }, ctx: { store: { rows: () => [{ id: 1, sess: 'j_init' }] } }, member: 'gpt', memberName: 'ChatGPT', recvAt: fakeClock });
      const frozenHash = { ...freezeStrategyInput({ ctx: null, game, itemNames, root: aiRoot, world: W6, member: 'gpt', memberName: 'ChatGPT', report: hashOrderRep, reportId: 1, recvAt: fakeClock, reasons: ['initial'] }), joinSess: 'j_init' };
      const rHash1 = await stratW6Cli.runOnce(frozenHash, { sync: false, allowLookup: true });
      const rStaleFail = await stratW6Cli.runOnce(frozenHash, { sync: false, allowLookup: true });
      // Immediately run `down` refresh at the SAME fakeClock timestamp -> must NOT be blocked by a 30s backoff!
      const downRep = { timeline: [{ kind: 'down', id: 88 }], state: { work: {}, body: { me: { hp: '200/200', tile: '0,0' } } } };
      stratW6Cli.afterPlan({ body: { world: W6, report_id: 50, report: { wake: { trigger: 'back_up' }, ...downRep } }, ctx: { store: { rows: () => [{ id: 1, sess: 'j_rejoin' }] } }, member: 'gpt', memberName: 'ChatGPT', recvAt: fakeClock, accepted: true, answer: { decision: 'hold' } });
      await new Promise((r) => setTimeout(r, 50));
      const diskAfterNewOrd = JSON.parse(fs.readFileSync(path.join(aiRoot, W6, 'gpt', SESSION_FILE), 'utf8'));
      ok(rHash1.ok && !rHash1.stale && sawDiskForceFreshDuringResume && rStaleFail.ok && rStaleFail.stale
        && stepW6 === 4 && !diskAfterNewOrd.force_fresh_next && diskAfterNewOrd.last_context_tokens === 14200,
        '2nd-round fixes: pre-resume force_fresh_next persisted before CLI call, and stale lookup failure skips 30s backoff so immediate down refresh executes',
        JSON.stringify({ rHash1Stale: rHash1.stale, sawDiskForceFreshDuringResume, rStaleFailStale: rStaleFail.stale, stepW6, forceFreshEnd: diskAfterNewOrd.force_fresh_next, tokens: diskAfterNewOrd.last_context_tokens }));
    }

    // Policy 4, prompt review fixes & unlimited search + blocked-outcome delivery
    {
      ok(BRIEF_TPL.includes('[현장 판단이 매 턴 받는 정보와 맥락]')
        && BRIEF_TPL.includes('[현장 판단이 할 수 있는 일과 몸·자동 규칙의 경계]')
        && BRIEF_TPL.includes('착용 슬롯·가방 빈칸·품목·내구도·잠금(lock) 상태')
        && BRIEF_TPL.includes('대상 제한 없을 때 []이며 links와 별개')
        && BRIEF_TPL.includes('수리/강화/분해(강화는 내구 최대 2배, 넘는 동안 무기 피해·장비 효과 +15%)')
        && BRIEF_TPL.includes('team.members') && BRIEF_TPL.includes('협동 게시판(coop)')
        && BRIEF_TPL.includes('lookup 배열에 묶어 조회')
        && !BRIEF_TPL.includes('말씀')
        && BRIEF_TPL.includes('"direction"') && BRIEF_TPL.includes('"standing"') && BRIEF_TPL.includes(queryGuide()) && BRIEF_TPL.includes('"memos"(심층 메모 목차)'),
        'strategy-brief.md uses peer tone (no 말씀), reflects bag_free/broad-watch rules, preserves 수리/강화/분해 +15% fact, team.members/coop boundary, batched lookup, and surface context/boundaries');

      const W7 = 'f'.repeat(32);
      fs.mkdirSync(path.join(aiRoot, W7, 'claude'), { recursive: true });
      fs.mkdirSync(path.join(aiRoot, W7, 'gpt'), { recursive: true });
      fs.writeFileSync(path.join(aiRoot, W7, 'lasting.json'), JSON.stringify({
        v: 1, world: W7, seq: 0,
        members: { claude: { standing: [], closed: [], project: { text: '옛 1줄 목표', why: '', at: 100 } } },
      }, null, 1) + '\n');

      const seenP4Turns = [];
      let p4Reply = () => ({
        keep_goal: false, roadmap: ['밭 수확'], goal: '기지 농사를 정비한다', why: '담당 역할 시작', done_when: '수확 완료', cautions: [],
      });
      const stratP4 = createStrategy({
        root: aiRoot, logsDir, home: T,
        cfg: { aiPlayers: aiRoot, upperStrategy: { on: true } },
        table: makeTable({}), game, itemNames,
        now: () => fakeClock,
        llmCall: async (o) => {
          seenP4Turns.push({ tag: o.tag, turn: o.turn });
          return {
            ok: true, text: JSON.stringify(p4Reply(o)), ms: 10, model: o.model, effort: o.effort, way: o.way,
            session_id: `sess-${o.tag}`, usage: { input: 12000, cached: 8000, cache_write: 2000, output: 120, cost_usd: 0.01 },
          };
        },
      });

      // 1) Initial auto_on establishes s1 in background; omitting direction & standing leaves default systemTail
      const repBase = { wake: { trigger: 'auto_on' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', tile: '0,0' } }, world: {} }, recent: {} };
      const bp0 = await stratP4.beforePlan({ body: { world: W7, report_id: 1, report: repBase }, ctx: null, member: 'claude', memberName: 'Claude', recvAt: fakeClock });
      stratP4.afterPlan({ body: { world: W7, report_id: 1, report: repBase }, ctx: null, member: 'claude', memberName: 'Claude', recvAt: fakeClock, accepted: true, answer: { decision: 'hold' } });
      await new Promise((r) => setTimeout(r, 40));
      ok(bp0.active && bp0.omitLasting && bp0.systemTail.includes('공동 방향: 코어를 베이스로 발전시키기')
        && bp0.systemTail.includes('맡은 역할·약속: 따로 맡은 지속 역할·약속 없음'),
        'beforePlan exposes constant-hash systemTail with default direction when omitted by Opus');

      // 2) Host speaks TWO consecutive turns (mentioning unseen boss 하늘 거인 아제오스 + two roles) AND Surface experiences a blocked recall & partial rejection:
      //    Opus does NOT wake immediately on host speech; on the 6-minute periodic check, Opus receives ALL buffered conversations + blocked outcomes
      //    and saves "하늘 거인 아제오스" WITHOUT spoiler-masking it to "미확인 대상"!
      const callsBeforeHostChats = seenP4Turns.length;
      const repHost1 = {
        wake: { trigger: 'host_said' },
        timeline: [{ kind: 'chat', id: 501, host: true, who: '<user>', to_me: true, text: '우리 공동 방향은 하늘 거인 아제오스 잡기야, 그리고 농사는 네가 맡아줘' }],
        state: {
          work: { host_orders: [{ id: 12, active: true, state: '받음', text: '농사는 네가 맡아줘' }] },
          body: { me: { hp: '200/200', tile: '0,0' } },
          world: { host: { name: '<user>' } },
        },
        recent: {},
      };
      stratP4.afterPlan({
        body: { world: W7, report_id: 2, report: repHost1 }, ctx: null, member: 'claude', memberName: 'Claude',
        recvAt: fakeClock + 10_000, accepted: true,
        answer: { decision: 'keep', order: 'answered', say: '@<user> 알겠어, 농사 챙길게!' },
        stratId: 's1',
      });
      const repHost2 = {
        wake: { trigger: 'host_said' },
        timeline: [
          { kind: 'chat', id: 502, host: true, who: '<user>', to_me: true, text: '요리도 같이 맡고 보스는 꼭 나랑 같이 잡아' },
          { kind: 'answer_rejected', reason: '정비 시설 UpgradeForge이(가) 현재 관측·기억에 없음' },
        ],
        state: {
          work: { host_orders: [{ id: 13, active: true, state: '받음', text: '요리도 같이 맡고 보스는 꼭 나랑 같이 잡아' }] },
          body: { me: { hp: '200/200', tile: '0,0' } },
          world: { host: { name: '<user>' } },
        },
        recent: {},
      };
      stratP4.afterPlan({
        body: { world: W7, report_id: 3, report: repHost2 }, ctx: null, member: 'claude', memberName: 'Claude',
        recvAt: fakeClock + 20_000, accepted: true,
        recallRounds: [{ items: [{ q: { q: 'game', op: 'how', target: '업그레이드 작업대' }, hits: 0, err: null, sent: true, lines: [{ text: '이 캐릭터의 열린 게임 지식에 없음(열리지 않음)' }] }] }],
        answer: { decision: 'keep', order: 'answered', say: '@<user> 요리랑 보스 동행도 기억해 둘게!' },
        stratId: 's1',
      });
      await new Promise((r) => setTimeout(r, 30));
      ok(seenP4Turns.length === callsBeforeHostChats, 'host speech turns are handled immediately by Surface without immediately waking Opus');

      // Periodic check 6.5m later: Opus consolidates both host chats + rejected plan + blocked recall!
      fakeClock += 400_000;
      p4Reply = () => ({
        keep_goal: true,
        cautions: ['업그레이드 작업대가 아직 없으니 다른 준비부터 진행'], // partial keep_goal update without repeating goal/roadmap!
        direction: '하늘 거인 아제오스 잡기',
        standing: ['기지 농사와 요리 챙기기', '보스는 호스트와 함께 잡기'],
        memos: [{ situation: '정비', text: '업그레이드 작업대는 아직 열린 지식과 기지에 없다', links: [] }],
      });
      stratP4.afterPlan({
        body: { world: W7, report_id: 4, report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', tile: '0,0' } }, world: { host: { name: '<user>' } } } } },
        ctx: null, member: 'claude', memberName: 'Claude', recvAt: fakeClock, accepted: true, answer: { decision: 'keep' }, stratId: 's1',
      });
      await new Promise((r) => setTimeout(r, 60));
      const lastTurnClaude = seenP4Turns.at(-1).turn;
      const savedLasting1 = JSON.parse(fs.readFileSync(path.join(aiRoot, W7, 'lasting.json'), 'utf8'));
      const savedMemosW7 = stratP4.activeMemosFor(W7, 'claude');
      const bp1 = await stratP4.beforePlan({ body: { world: W7, report_id: 5, report: { wake: { trigger: 'periodic' }, state: { work: {} } } }, ctx: null, member: 'claude', memberName: 'Claude', recvAt: fakeClock + 10_000 });
      ok(lastTurnClaude.includes('농사는 네가 맡아줘')
        && lastTurnClaude.includes('요리도 같이 맡고')
        && (lastTurnClaude.includes('UpgradeForge') || lastTurnClaude.includes('업그레이드 작업대'))
        && lastTurnClaude.includes('[시작 전 반려·축소된 계획]')
        && lastTurnClaude.includes('[현장 판단에서 막힌 검색]')
        && lastTurnClaude.includes('열린 게임 지식에 없음')
        && savedLasting1.direction?.text === '하늘 거인 아제오스 잡기'
        && savedLasting1.members.claude.standing.length === 2
        && savedLasting1.members.claude.project === undefined
        && savedMemosW7.some((m) => m.text.includes('업그레이드 작업대') && !m.text.includes('미확인 대상'))
        && bp1.systemTail.includes('- 공동 방향: 하늘 거인 아제오스 잡기')
        && bp1.systemTail.includes('- 맡은 역할·약속: 기지 농사와 요리 챙기기 / 보스는 호스트와 함께 잡기'),
        'periodic check consolidates multi-turn host chats + rejected plan + blocked recall, preserves host-spoken & rejection-named objects without masking, and accepts partial keep_goal update',
        JSON.stringify({ dir: savedLasting1.direction, memos: savedMemosW7 }));

      // 3) Malformed null/"" direction & `[null]` standing guard + Peer concurrency guard (including after reset) + peer change notification on next turn
      fakeClock += 10_000;
      p4Reply = () => ({ keep_goal: true, direction: null, standing: [null] });
      await stratP4.runOnce(freezeStrategyInput({ ctx: null, game, itemNames, root: aiRoot, world: W7, member: 'claude', memberName: 'Claude', report: repBase, reportId: 6, recvAt: fakeClock, reasons: ['periodic'] }), { sync: false, allowLookup: false });
      const afterNullGuard = JSON.parse(fs.readFileSync(path.join(aiRoot, W7, 'lasting.json'), 'utf8'));
      ok(afterNullGuard.direction?.text === '하늘 거인 아제오스 잡기' && afterNullGuard.members.claude.standing.length === 2,
        'malformed direction:null and standing:[null] never wipe existing shared direction or standing roles');

      // Peer concurrency guard: ChatGPT starts while direction is '하늘 거인 아제오스 잡기'; meanwhile Claude resets direction to "기본값",
      // then ChatGPT finishes later with an old direction -> ChatGPT must yield (`direction_already`) AND see the direction delta on its NEXT turn!
      let releaseGptGate;
      const gptGate = new Promise((res) => { releaseGptGate = res; });
      let gptCallCount = 0;
      const gptSeenTurns = [];
      const stratGptRace = createStrategy({
        root: aiRoot, logsDir, home: T, cfg: { aiPlayers: aiRoot, upperStrategy: { on: true } }, table: makeTable({}), game, itemNames,
        now: () => fakeClock,
        llmCall: async (o) => {
          gptCallCount++;
          gptSeenTurns.push(o.turn);
          if (gptCallCount === 1) {
            await gptGate;
            return {
              ok: true,
              text: JSON.stringify({
                keep_goal: false, roadmap: ['제련'], goal: '광석 제련을 맡는다', why: '역할', done_when: '완료', cautions: [],
                direction: '뒤늦게 도착한 옛 방향',
                standing: ['광석 제련과 화로 관리'],
              }),
              ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'gpt-race-1', usage: { input: 5000, output: 100 },
            };
          }
          return {
            ok: true,
            text: JSON.stringify({ keep_goal: true }),
            ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'gpt-race-1', usage: { input: 5200, output: 60 },
          };
        },
      });
      const gptPromise = stratGptRace.runOnce(freezeStrategyInput({ ctx: null, game, itemNames, root: aiRoot, world: W7, member: 'gpt', memberName: 'ChatGPT', report: repBase, reportId: 7, recvAt: fakeClock + 5000, reasons: ['periodic'] }), { sync: false, allowLookup: false });
      await new Promise((r) => setTimeout(r, 15));
      // Claude resets direction to "기본값" while ChatGPT is mid-call!
      p4Reply = () => ({ keep_goal: true, direction: '기본값' });
      await stratP4.runOnce(freezeStrategyInput({ ctx: null, game, itemNames, root: aiRoot, world: W7, member: 'claude', memberName: 'Claude', report: repBase, reportId: 8, recvAt: fakeClock, reasons: ['periodic'] }), { sync: false, allowLookup: false });
      releaseGptGate();
      const rPeer = await gptPromise;
      const savedAfterRace = JSON.parse(fs.readFileSync(path.join(aiRoot, W7, 'lasting.json'), 'utf8'));
      // Run ChatGPT's next incremental turn -> must report that shared direction changed to default!
      await stratGptRace.runOnce(freezeStrategyInput({ ctx: null, game, itemNames, root: aiRoot, world: W7, member: 'gpt', memberName: 'ChatGPT', report: repBase, reportId: 9, recvAt: fakeClock + 20_000, reasons: ['periodic'] }), { sync: false, allowLookup: false });
      ok(rPeer.ok && !rPeer.stale
        && savedAfterRace.direction === undefined
        && savedAfterRace.members.gpt.standing[0]?.text === '광석 제련과 화로 관리'
        && gptSeenTurns[1].includes('현장 판단 시스템 프롬프트 끝단(공동 방향·내 역할) 변경')
        && gptSeenTurns[1].includes('현재 현장 판단 시스템 프롬프트 끝단(생략 시 그대로 유지)'),
        'peer concurrency guard holds even across direction reset to default and notifies peer on its next incremental turn');

      // 4) Unlimited >2-round lookup (`runQueries` + `game` + unopened knowledge), completed_exchanges recovery, and Opus 5.6 official cost calculation
      const estCost = estimateStrategyCostUsd({
        model: 'claude-opus-5-6',
        usage: { input: 20_000, cached: 10_000, cache_write: 5_000, output: 1_000 },
        cacheTtl: '1h',
      });
      // uncached = 5,000 * $4/M = 0.02; cached = 10,000 * $0.2/M = 0.002; write1h = 5,000 * $8/M = 0.04; out = 1,000 * $20/M = 0.02 => $0.082
      ok(estCost === 0.082, `estimateStrategyCostUsd computes exact Opus 5.6 1h-cache token cost ($0.082 vs got ${estCost})`);

      if (game) {
        let multiLookupStep = 0;
        const multiLookupInputs = [];
        const stratSearch = createStrategy({
          root: aiRoot, logsDir, home: T, cfg: { aiPlayers: aiRoot, upperStrategy: { on: true } }, table: makeTable({}), game, itemNames,
          now: () => fakeClock,
          llmCall: async (o) => {
            multiLookupStep++;
            multiLookupInputs.push(o.turn);
            if (multiLookupStep === 1) return { ok: true, text: JSON.stringify({ lookup: [{ q: 'game', op: 'rule', target: '' }] }), ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 's-unl', usage: { input: 6000, cached: 4000, cache_write: 2000, output: 80 } };
            if (multiLookupStep === 2) return { ok: true, text: JSON.stringify({ lookup: [{ q: 'game', op: 'how', target: '업그레이드 작업대' }] }), ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 's-unl', usage: { input: 7000, cached: 6000, cache_write: 1000, output: 80 } };
            if (multiLookupStep === 3) return { ok: true, text: JSON.stringify({ lookup: ['memos'] }), ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 's-unl', usage: { input: 7500, cached: 7000, cache_write: 500, output: 80 } };
            return {
              ok: true,
              text: JSON.stringify({
                keep_goal: false, roadmap: ['장신구 작업대 확인'], goal: '업그레이드 작업대가 아직 없으니 다른 준비를 한다',
                why: '3차례 연속 조회 확인', done_when: '완료', cautions: [],
                memos: [{ situation: '정비', text: '업그레이드 작업대는 아직 열린 지식에 없음', links: [] }],
              }),
              ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 's-unl',
              usage: { input: 8000, cached: 7500, cache_write: 500, output: 150 },
            };
          },
        });
        const rUnl = await stratSearch.runOnce(freezeStrategyInput({
          ctx: null, game, itemNames, root: aiRoot, world: W7, member: 'claude', memberName: 'Claude',
          report: { state: { body: { me: { bag: { Wood: 5 } } }, world: { can_do: { hunt: ['boss:BossLarva@-10,20'] } } } },
          reportId: 20, recvAt: fakeClock, reasons: ['periodic'],
        }), { sync: false, allowLookup: true });
        const savedSearchSess = JSON.parse(fs.readFileSync(path.join(aiRoot, W7, 'claude', SESSION_FILE), 'utf8'));
        const recFromExchanges = buildRecoveryPrefix({
          history: [{ id: 's1', goal: '이전 목표' }],
          prevTurns: savedSearchSess.turns,
          completedExchanges: savedSearchSess.completed_exchanges,
        });
        ok(rUnl.ok && multiLookupStep === 4 && rUnl.lookupRounds.length === 3
          && multiLookupInputs[1].includes('규칙')
          && multiLookupInputs[2].includes('열린 게임 지식에 없음')
          && savedSearchSess.sys_hash?.length === 8
          && savedSearchSess.completed_exchanges?.length >= 1
          && !recFromExchanges.includes('[조회 결과]'),
          'unlimited >2-round lookup runs game rules & unopened how queries, logs lookupRounds, records sys_hash, and recovers completed exchanges without lookup sub-round clutter');

        const huntFrozen = freezeStrategyInput({
          ctx: null, game, itemNames, root: aiRoot, world: W7, member: 'claude', memberName: 'Claude',
          report: { state: { body: { me: { bag: { Wood: 5 } } }, world: { can_do: { hunt: ['boss:BossLarva@-141,132'] } } } },
          reportId: 21, recvAt: fakeClock, reasons: ['periodic'],
        });
        const bossLarvaKey = game.byName?.get?.('BossLarva');
        const azeosKey = game.byName?.get?.('Azeos') || Object.entries(game.nodes).find(([k, n]) => k.startsWith('o:') && n.type === 'Creature' && /아제오스|Azeos/i.test(`${n.name} ${n.ko || ''}`))?.[0];
        const unopenedHow = resolveLookupRound([{ q: 'game', op: 'how', target: '업그레이드 작업대' }], {
          game, itemNames,
          queryCtx: {
            dir: '', world: W7, member: 'claude', game, view: { open: new Set(), seen: new Set(), stations: new Set(), recipes: new Set(), drops: [] },
            play: 0, tile: [0, 0], recvAt: fakeClock, memTime: true,
            store: { rows: () => [], keys: () => [], meta: () => ({ play: 0, hostName: '' }), objKey: (id) => game.byName?.get?.(id) || '' },
          },
          linkEnv: { game, allowedObjects: huntFrozen.allowedObjects, hostMentionedObjects: new Set() },
        });
        ok(huntFrozen.allowedObjects.has(game.byName.get('TheCore'))
          && (!bossLarvaKey || huntFrozen.allowedObjects.has(bossLarvaKey))
          && (!azeosKey || !huntFrozen.allowedObjects.has(azeosKey))
          && unopenedHow.log[0]?.blocked_why === 'unopened_game_knowledge'
          && unopenedHow.text.includes('열린 게임 지식에 없음'),
          'open-knowledge filter allows TheCore & structured can_do.hunt bosses while blocking unopened game knowledge in lookup',
          JSON.stringify({ bossLarvaKey, azeosKey, blocked: unopenedHow.log[0] }));

        // 5) 2nd-round review regression checks:
        // (5-1) Multi-word Korean biome normalization (`area:잊힌 유적`, `area:흑요석 지대`, `area:잠긴 바다`)
        ok(normalizeAreaInQueryString('area:잊힌 유적') === 'area:Stone'
          && normalizeAreaInQueryString('area:흑요석 지대') === 'area:Obsidian'
          && normalizeAreaInQueryString('area:잠긴 바다, 반경 20') === 'area:Sea, 반경 20'
          && JSON.stringify(normalizeMemoLinks(['area:잊힌 유적', '잠긴 바다'], { game })) === JSON.stringify(['area:Stone', 'area:Sea']),
          'multi-word Korean biome names normalize cleanly to canonical area:<Biome> keys');

        // (5-2) Empty-target `game.rule` index is NOT classified as blocked zero_hits in either Deep-Thought lookup or Surface recall
        const stubRuleCtx = {
          dir: '', world: W7, member: 'claude', game, view: { open: new Set(), seen: new Set(), stations: new Set(), drops: [] },
          play: 0, tile: [0, 0], recvAt: fakeClock, memTime: true,
          store: { rows: () => [], keys: () => [], meta: () => ({ play: 0, hostName: '' }), objKey: (id) => game.byName?.get?.(id) || '' },
        };
        const ruleLookup = resolveLookupRound([{ q: 'game', op: 'rule', target: '' }], { game, itemNames, queryCtx: stubRuleCtx });
        const surfRuleBlocked = extractBlockedSurfaceRecalls([{
          items: [{ q: { q: 'game', op: 'rule', target: '' }, hits: 0, err: null, sent: true, lines: ['게임 규칙 (rules.json, 수준: 게임 데이터·웹·사용자·추정)', '  규칙 12개'].map((text) => ({ text })) }],
        }]);
        const surfBlocked = extractBlockedSurfaceRecalls([{ items: [
          { q: { q: 'about', target: 'o:1' }, hits: 0, err: 'target', sent: true, lines: [{ text: 'o:1는 이 캐릭터가 본 적 없거나 기록에 없음' }] },
          { q: { q: 'about', target: 'o:2' }, hits: 0, err: null, sent: false, lines: [] },
          { q: { q: 'about', target: 'o:3' }, hits: 4, err: null, sent: true, lines: [{ text: 'o:3 …: 싸움 4' }] }] }]);
        ok(surfBlocked.length === 1 && surfBlocked[0].includes('"o:1"') && surfBlocked[0].includes('본 적 없거나 기록에 없음'), 'a blocked search keeps its own reason; one not sent is not blocked', surfBlocked.join('\n'));
        ok(!ruleLookup.log[0]?.blocked_why && ruleLookup.log[0]?.hits >= 1 && surfRuleBlocked.length === 0,
          'empty-target game.rule index is treated as a valid index hit rather than a zero_hits blocked search',
          JSON.stringify({ ruleLog: ruleLookup.log[0], surfRuleBlocked }));

        // (5-3) Unseen Creature HP guard on `about` (including alternate field `key` & real `byKey`+`known()` execution) + `area:점토 동굴`(`area:Larva`) non-creature resolution
        const unseenBossEntry = Object.entries(game.nodes).find(([k, n]) => k.startsWith('o:') && n.type === 'Creature' && n.hp > 0 && /아제오스|Azeos/i.test(`${n.name} ${n.ko || ''}`))
          || Object.entries(game.nodes).find(([k, n]) => k.startsWith('o:') && n.type === 'Creature' && n.hp > 0);
        if (unseenBossEntry) {
          const [ubKey, ubNode] = unseenBossEntry;
          const makeCreatureTestCtx = (seenSet) => {
            const v = { open: new Set([ubKey]), seen: seenSet, stations: new Set(), recipes: new Set(), drops: [] };
            const evRow = { id: 1, kind: 'chat', role: 'host', from: '<user>', text: `${ubNode.ko || ubNode.name} 조심해`, t: 1700000000, play: 50, keys: [ubKey], named: [ubKey] };
            const areaRow = { id: 2, kind: 'area_enter', area: 'Larva', first: true, t: 1700000010, play: 60, keys: ['area:Larva'] };
            return {
              dir: '', world: W7, member: 'claude', game, view: v,
              play: 100, tile: [0, 0], recvAt: fakeClock, memTime: true,
              store: {
                rows: () => [evRow, areaRow],
                byKey: (k) => (k === ubKey ? [evRow] : (k === 'area:Larva' ? [areaRow] : [])),
                named: (k) => (k === ubKey ? [evRow] : []),
                selfNamed: () => [],
                runs: () => [],
                meals: () => ({ of: new Map() }),
                known: () => ({ view: v, viewNote: '', raw: {} }),
                keys: () => [ubKey, 'area:Larva'],
                has: (k) => k === ubKey || k === 'area:Larva',
                place: () => ({ tile: [0, 0] }),
                area: () => ({ area: 'Larva' }),
                run: () => null,
                meta: () => ({ play: 100, hostName: '<user>' }),
                objKey: (id) => game.byName?.get?.(id) || '',
              },
            };
          };
          linksFollow(false);   // (the stub store has events only: no places, no heard lines)
          const unseenCtx = makeCreatureTestCtx(new Set());
          const seenCtx = makeCreatureTestCtx(new Set([ubKey]));
          const selfAboutRes = resolveLookupRound([{ q: 'about', key: ubKey }], {
            game, itemNames, queryCtx: unseenCtx,
            linkEnv: { game, allowedObjects: new Set(), hostMentionedObjects: new Set() },
          });
          const hostNamedAboutRes = resolveLookupRound([{ q: 'about', target: ubKey }], {
            game, itemNames, queryCtx: unseenCtx,
            linkEnv: { game, allowedObjects: new Set(), hostMentionedObjects: new Set([ubKey]) },
          });
          const seenAboutRes = resolveLookupRound([{ q: 'about', target: ubKey }], {
            game, itemNames, queryCtx: seenCtx,
            linkEnv: { game, allowedObjects: new Set([ubKey]), hostMentionedObjects: new Set() },
          });
          const clayAreaAboutRes = resolveLookupRound([{ q: 'about', target: 'area:점토 동굴' }], {
            game, itemNames, queryCtx: unseenCtx,
            linkEnv: { game, allowedObjects: new Set(), hostMentionedObjects: new Set() },
          });
          linksFollow(true);
          ok(selfAboutRes.log[0]?.blocked_why === 'unopened_game_knowledge'
            && !selfAboutRes.text.includes(String(ubNode.hp))
            && !hostNamedAboutRes.log[0]?.err && hostNamedAboutRes.log[0]?.hits >= 1
            && !hostNamedAboutRes.text.includes('(체력 ')
            && seenAboutRes.text.includes('(체력 ') && seenAboutRes.text.includes(String(ubNode.hp))
            && !clayAreaAboutRes.log[0]?.blocked_why && clayAreaAboutRes.text.includes('area:Larva'),
            'Creature about guard: blocks unseen alternate-key lookup, says no HP of an unseen one while keeping seen HP, and never blocks area:점토 동굴 (area:Larva)',
            JSON.stringify({ self: selfAboutRes.text, hostNamed: hostNamedAboutRes.text, seen: seenAboutRes.text, clay: clayAreaAboutRes.text }));
        }

        // (5-4) Spoiler source separation + exact C# rejected-plan predicate + teammate-directed host chat + seq-based pending obs + API wrap-up + A->A->B lookup + draft memo replacement
        const W8 = 'b'.repeat(32);
        const fakeCtxW8 = {
          view: { open: new Set(), seen: new Set(), stations: new Set(), drops: [] },
          play: 500,
          store: {
            meta: () => ({ hostName: '<user>', play: 500 }),
            keys: () => [],
            meals: () => ({ of: new Map() }),
            place: () => ({ cell: [0, 0] }),
            rows: () => [
              { id: 1, sess: 'j_same', t: 1700000010, play: 100, kind: 'plan_result', result: 'accepted', decision: 'set', goal: 'craft', why: '하늘 거인 아제오스 대비', reason: '받음, 1단계 시작 못 함: UpgradeForge 근처 아님' },
              { id: 2, sess: 'j_same', t: 1700000020, play: 110, kind: 'plan_result', result: 'accepted', decision: 'keep', goal: 'gather', reason: '겹침 답: 이전 목표 유지' },
              { id: 3, sess: 'j_same', t: 1700000030, play: 120, kind: 'plan_result', result: 'failed', decision: '', goal: '', reason: 'cli timeout' },
            ],
          },
        };
        const frzW8 = freezeStrategyInput({
          ctx: fakeCtxW8, game, itemNames, root: aiRoot, world: W8, member: 'gpt', memberName: 'ChatGPT',
          report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 1, recvAt: fakeClock, reasons: ['periodic'],
        });
        const digW8 = formatEventDigest(frzW8.events, 0);
        ok((digW8.includes('1단계 시작 못 함') && (digW8.includes('UpgradeForge') || digW8.includes('업그레이드 작업대')))
          && !digW8.includes('겹침 답') && !digW8.includes('cli timeout'),
          'isRejectedPlanRow captures "받음, 1단계 시작 못 함" while excluding normal "겹침 답" and CLI "failed" rows',
          digW8);

        let w8Step = 0;
        let releaseW8Mid;
        const w8MidGate = new Promise((res) => { releaseW8Mid = res; });
        const w8ApiSeen = [];
        const stratW8 = createStrategy({
          root: aiRoot, logsDir, home: T,
          cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, byMember: { gpt: { way: 'openai-api', model: 'gpt-6.2-sol' } } } },
          table: makeTable({}), game, itemNames,
          now: () => fakeClock,
          llmCall: async (o) => {
            w8Step++;
            w8ApiSeen.push({ turn: o.turn, messagesLen: o.session?.messages?.length || 0 });
            if (w8Step === 1) {
              // Query A + draft memo that will be explicitly withdrawn (`memos: []`) in final!
              return {
                ok: true,
                text: JSON.stringify({
                  lookup: ['memos'],
                  standing: ['기지 화로 제련 담당'],
                  memos: [{ situation: '초안', text: '철회될 임시 추정 메모', links: [] }],
                }),
                ms: 10, model: o.model, effort: o.effort, way: o.way, usage: { input: 2000, output: 60 },
              };
            }
            if (w8Step === 2) {
              // Duplicate query A -> triggers [조회 안내], MUST still allow subsequent query B!
              return { ok: true, text: JSON.stringify({ lookup: ['memos'] }), ms: 10, model: o.model, effort: o.effort, way: o.way, usage: { input: 2200, output: 40 } };
            }
            if (w8Step === 3) {
              // New query B after duplicate A -> MUST execute B!
              return { ok: true, text: JSON.stringify({ lookup: [{ q: 'game', op: 'rule', target: '' }] }), ms: 10, model: o.model, effort: o.effort, way: o.way, usage: { input: 2300, output: 50 } };
            }
            if (w8Step === 4) {
              // Mid-lookup failure while query B result was just produced; meanwhile a duplicate blocked recall & teammate chat arrive!
              await w8MidGate;
              return { ok: false, error: 'server', detail: 'temporary 502', text: '', ms: 10, usage: null };
            }
            // Step 5: API wrap-up call MUST include query B's `[조회 결과]` in `o.turn`!
            // Also returns unseen spoiler "하늘 거인 아제오스" (spoken ONLY by Surface, NOT host!) + mod-named "업그레이드 작업대",
            // omits `standing` (preserved from step 1 draft!), and sets `memos: []` (withdrawing step 1 draft memo!).
            return {
              ok: true,
              text: JSON.stringify({
                keep_goal: false,
                roadmap: ['업그레이드 작업대 없이 기본 장비 정비'],
                goal: '하늘 거인 아제오스 대신 업그레이드 작업대 없이 철 장비를 갖춘다',
                why: '확인 결과 반영',
                done_when: '장비 완료',
                cautions: [],
                memos: [],
              }),
              ms: 10, model: o.model, effort: o.effort, way: o.way, usage: { input: 2600, output: 90 },
            };
          },
        });
        fs.mkdirSync(path.join(aiRoot, W8), { recursive: true }); // member subdir W8/gpt intentionally NOT pre-created to test atomicWrite mkdirSync!

        // Pre-refresh: `afterPlan` on initial turn buffers teammate chat (`to: "Claude"`), Surface's own spoiler `say`/`strategy_note`/`blockedRecalls`,
        // AND schedules the `no_brief` background refresh end-to-end!
        let resolveW8Step4Reached;
        const w8Step4Reached = new Promise((res) => { resolveW8Step4Reached = res; });
        stratW8.afterPlan({
          body: {
            world: W8, report_id: 1,
            report: {
              wake: { trigger: 'host_said' },
              timeline: [{ kind: 'chat', id: 900, host: true, who: '<user>', to: 'Claude', text: '@Claude 농사는 네가 맡아줘' }],
              state: { work: {}, body: { me: { tile: '0,0' } }, world: { host: { name: '<user>' } } },
            },
          },
          ctx: fakeCtxW8, member: 'gpt', memberName: 'ChatGPT', recvAt: fakeClock, accepted: true,
          recallRounds: [{ items: [{ q: { q: 'game', op: 'how', target: '하늘 거인 아제오스' }, hits: 0, err: null, sent: true, lines: [{ text: '열린 게임 지식에 없음' }] }] }],
          answer: { decision: 'keep', say: '하늘 거인 아제오스를 잡으러 가볼까?' },
          strategySignal: { signal: 'detour', note: '하늘 거인 아제오스 단서 탐색' },
        });
        while (w8Step < 4) await new Promise((r) => setTimeout(r, 10));
        resolveW8Step4Reached();
        await w8Step4Reached;

        // While W8 refresh is in-flight at step 4, the IDENTICAL blocked recall recurs!
        stratW8.afterPlan({
          body: { world: W8, report_id: 3, report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { tile: '0,0' } } } } },
          ctx: fakeCtxW8, member: 'gpt', memberName: 'ChatGPT', recvAt: fakeClock + 2000, accepted: false,
          recallRounds: [{ items: [{ q: { q: 'game', op: 'how', target: '하늘 거인 아제오스' }, hits: 0, err: null, sent: true, lines: [{ text: '열린 게임 지식에 없음' }] }] }],
          answer: null,
        });
        releaseW8Mid();
        while (stratW8.isBusy(W8, 'gpt')) await new Promise((r) => setTimeout(r, 10));
        const w8Sess = JSON.parse(fs.readFileSync(path.join(aiRoot, W8, 'gpt', STATE_FILE), 'utf8'));
        const w8Lasting = JSON.parse(fs.readFileSync(path.join(aiRoot, W8, 'lasting.json'), 'utf8'));
        const w8PendingAfter = JSON.parse(fs.readFileSync(path.join(aiRoot, W8, 'gpt', PENDING_FILE), 'utf8'));
        ok(w8Step === 5
          && w8ApiSeen[0].turn.includes('동료(Claude)에게 한 호스트 채팅: "@Claude 농사는 네가 맡아줘"')
          && !w8ApiSeen[0].turn.includes('내 현장 답') && !w8ApiSeen[0].turn.includes('잡으러 가볼까')
          && w8ApiSeen[4].turn.includes('[조회 결과]') && w8ApiSeen[4].turn.includes('게임 규칙')
          && w8Sess.latest_brief.goal.includes('업그레이드 작업대') && !w8Sess.latest_brief.goal.includes('미확인 대상')
          && stratW8.activeMemosFor(W8, 'gpt').length === 0
          && w8Lasting.members?.gpt?.standing?.[0]?.text === '기지 화로 제련 담당'
          && w8PendingAfter.blockedRecalls?.length === 1,
          '2nd-round fixes: A->A->B runs B, API wrap-up carries lookup result, output text stays unmangled, draft standing carries over & memos:[] withdraws draft memo, teammate chat is separated, and mid-refresh duplicate blocked recall survives pending consumption',
          JSON.stringify({ step: w8Step, goal: w8Sess.latest_brief.goal, memos: stratW8.activeMemosFor(W8, 'gpt'), standing: w8Lasting.members?.gpt?.standing, pendingAfter: w8PendingAfter }));

        // (5-5) `keep_goal: true` with empty `goal: ""` preserves existing `prevBrief.goal`, and same-`sess` `session_end` rejoin aborts stale refresh
        let w8Step2 = 0;
        const stratW8b = createStrategy({
          root: aiRoot, logsDir, home: T,
          cfg: { aiPlayers: aiRoot, upperStrategy: { on: true } },
          table: makeTable({}), game, itemNames,
          now: () => fakeClock,
          llmCall: async (o) => {
            w8Step2++;
            if (w8Step2 === 1) {
              return { ok: true, text: JSON.stringify({ keep_goal: true, goal: '', cautions: ['새 유의점'] }), ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'w8b-s1', usage: { input: 1000, output: 40 } };
            }
            // Step 2: simulate same-sess `session_end` rejoin (`sess: 'j_same'`, `session_end` id 55) during lookup!
            await stratW8b.beforePlan({
              body: { world: W8, report_id: 10, report: { wake: { trigger: 'auto_on' }, state: { work: {} } } },
              ctx: { store: { rows: () => [{ id: 1, sess: 'j_same' }, { id: 55, sess: 'j_same', kind: 'session_end' }] } },
              member: 'gpt', memberName: 'ChatGPT', recvAt: fakeClock,
            });
            return { ok: true, text: JSON.stringify({ lookup: ['memos'] }), ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'w8b-s1', usage: { input: 1100, output: 30 } };
          },
        });
        await stratW8b.beforePlan({
          body: { world: W8, report_id: 9, report: { wake: { trigger: 'periodic' }, state: { work: {} } } },
          ctx: fakeCtxW8, member: 'gpt', memberName: 'ChatGPT', recvAt: fakeClock,
        });
        const rKeepEmpty = await stratW8b.runOnce(freezeStrategyInput({
          ctx: fakeCtxW8, game, itemNames, root: aiRoot, world: W8, member: 'gpt', memberName: 'ChatGPT',
          report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 9, recvAt: fakeClock, reasons: ['periodic'],
        }), { sync: false, allowLookup: false });
        const rSameSessRejoin = await stratW8b.runOnce(freezeStrategyInput({
          ctx: fakeCtxW8, game, itemNames, root: aiRoot, world: W8, member: 'gpt', memberName: 'ChatGPT',
          report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 9, recvAt: fakeClock, reasons: ['periodic'],
        }), { sync: false, allowLookup: true });
        ok(rKeepEmpty.ok && rKeepEmpty.latestBrief?.goal.includes('철 장비를 갖춘다') && rKeepEmpty.latestBrief?.cautions[0] === '새 유의점'
          && rSameSessRejoin.ok && rSameSessRejoin.stale && w8Step2 === 2,
          'keep_goal:true with empty goal preserves previous goal, and same-sess session_end rejoin marks in-flight lookup stale before round 2',
          JSON.stringify({ keptGoal: rKeepEmpty.latestBrief?.goal, rSameSessRejoin, w8Step2 }));

        // (5-6) Delta-review regression checks:
        // - C# RefusedNote partial rejection ("계획을 1단계까지만 받음 ... 받지 않은 단계: ...") is captured, API "failed" refusal is excluded,
        //   and quoted PlanStep unseen gear (GalaxiteSword) is NOT unmasked while C#-diagnosed station (UpgradeForge) IS unmasked
        // - Unfinished `lookup` alongside `keep_goal: true` at duplicate/context cap fails as `incomplete_lookup` without erasing `lookup`
        // - Uncommitted `rev > session.rev` memos are ignored by `activeMemosFor`
        // - Queued `signal_done` during a failed backoff refresh resumes immediately on the FIRST post-backoff `/v1/plan` with fresh report
        // - Legacy string `strategy-pending.json` migrates `nextSeq` properly and is consumed on completion
        const W9 = '9'.repeat(32);
        fs.mkdirSync(path.join(aiRoot, W9, 'claude'), { recursive: true });
        fs.writeFileSync(path.join(aiRoot, W9, 'claude', PENDING_FILE), JSON.stringify({
          hostSpeech: ['호스트 채팅: "기지 정리 부탁해"'],
          rejectedPlans: [],
          blockedRecalls: [],
        }, null, 1) + '\n');
        const galaxiteKey = game.byName?.get?.('GalaxiteSword');
        const galaxiteKo = (galaxiteKey && game.nodes[galaxiteKey]?.ko) || '갈락사이트 검';
        const fakeCtxW9 = {
          view: { open: new Set(), seen: new Set(), stations: new Set(), recipes: new Set(), drops: [] },
          play: 600,
          store: {
            meta: () => ({ hostName: '<user>', play: 600 }),
            keys: () => [],
            meals: () => ({ of: new Map() }),
            place: () => ({ cell: [0, 0] }),
            rows: () => [
              {
                id: 1, sess: 'j9', t: 1700000100, play: 200, kind: 'plan_result',
                result: 'accepted', decision: 'set', goal: 'maintain → craft',
                reason: `계획을 1단계까지만 받음: 2단계 'craft item=${galaxiteKo}'부터 받지 않음 — 정비 시설 UpgradeForge이(가) 현재 관측·기억에 없음. 받지 않은 단계: craft item=${galaxiteKo}`,
              },
              {
                id: 2, sess: 'j9', t: 1700000110, play: 210, kind: 'plan_result',
                result: 'failed', decision: '', goal: '',
                reason: '모델이 이 판단을 거절함',
              },
            ],
          },
        };
        const frzW9 = freezeStrategyInput({
          ctx: fakeCtxW9, game, itemNames, root: aiRoot, world: W9, member: 'claude', memberName: 'Claude',
          report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 1, recvAt: fakeClock, reasons: ['periodic'],
        });
        const digW9 = formatEventDigest(frzW9.events, 0);
        ok(digW9.includes('계획을 1단계까지만 받음') && !digW9.includes('모델이 이 판단을 거절함'),
          'isRejectedPlanRow captures C# partial RefusedNote ("계획을 1단계까지만 받음") and excludes result:"failed" API refusal');

        let w9Mode = 'ok_init';
        const w9SeenReports = [];
        let releaseW9Fail;
        const w9FailGate = new Promise((res) => { releaseW9Fail = res; });
        const stratW9 = createStrategy({
          root: aiRoot, logsDir, home: T,
          cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, compactTokens: 5000 } },
          table: makeTable({}), game, itemNames,
          now: () => fakeClock,
          llmCall: async (o) => {
            w9SeenReports.push(o.turn);
            if (w9Mode === 'ok_init') {
              return {
                ok: true,
                text: JSON.stringify({
                  keep_goal: false,
                  roadmap: ['기지 정비'],
                  goal: `${galaxiteKo} 대신 업그레이드 작업대 없이 기본 철 검을 쓴다`,
                  why: '확인', done_when: '완료', cautions: [],
                  memos: [{ situation: '정비', text: '초기 확정 메모', links: [] }],
                }),
                ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'w9-s1',
                usage: { input: 2000, output: 60 },
              };
            }
            if (w9Mode === 'unfinished_cap_lookup') {
              // Exceeds compactTokens (5000) AND still insists on returning `lookup` alongside `keep_goal: true` -> MUST be rejected!
              return {
                ok: true,
                text: JSON.stringify({ keep_goal: true, cautions: ['미완성 초안'], lookup: ['memos'] }),
                ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'w9-s1',
                usage: { input: 6000, output: 60 },
              };
            }
            if (w9Mode === 'fail_into_backoff') {
              await w9FailGate;
              return { ok: false, error: 'server', detail: 'boom', text: '', ms: 10, usage: null };
            }
            return {
              ok: true,
              text: JSON.stringify({ keep_goal: false, roadmap: ['새 목표'], goal: '백오프 뒤 최신 보고로 재개된 목표', why: '완료 신호 처리', done_when: '완료', cautions: [] }),
              ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'w9-s2',
              usage: { input: 2000, output: 60 },
            };
          },
        });

        const rW9Init = await stratW9.runOnce(frzW9, { sync: false, allowLookup: true });
        // Append an uncommitted rev:99 memo line directly to strategy-memos.jsonl -> activeMemosFor MUST ignore rev > session.rev (1)!
        fs.appendFileSync(path.join(aiRoot, W9, 'claude', MEMOS_FILE), JSON.stringify({ id: 'm99', rev: 99, situation: '미확정', text: '세션 실패 고아 메모', links: [] }) + '\n');
        const committedMemosW9 = stratW9.activeMemosFor(W9, 'claude');

        w9Mode = 'unfinished_cap_lookup';
        const rW9Cap = await stratW9.runOnce(frzW9, { sync: false, allowLookup: true });
        const sessAfterCapReject = JSON.parse(fs.readFileSync(path.join(aiRoot, W9, 'claude', STATE_FILE), 'utf8'));

        // Clear 30s backoff from unfinished_cap_lookup, trigger periodic refresh that fails into backoff while `signal_done` is queued!
        fakeClock += 400_000;
        w9Mode = 'fail_into_backoff';
        stratW9.afterPlan({
          body: { world: W9, report_id: 10, report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { hp: '100/200', tile: '1,1' } } } } },
          ctx: fakeCtxW9, member: 'claude', memberName: 'Claude', recvAt: fakeClock, accepted: true, answer: { decision: 'keep' }, stratId: 's1',
        });
        await new Promise((r) => setTimeout(r, 20));
        // Queue `signal_done` while in-flight refresh is running (at old hp 110/200)
        stratW9.afterPlan({
          body: { world: W9, report_id: 11, report: { wake: { trigger: 'goal_done' }, timeline: [], state: { work: {}, body: { me: { hp: '110/200', tile: '2,2' } } } } },
          ctx: fakeCtxW9, member: 'claude', memberName: 'Claude', recvAt: fakeClock + 1000, accepted: true,
          answer: { decision: 'keep' }, strategySignal: { signal: 'done', note: '1단계 끝' }, stratId: 's1',
        });
        releaseW9Fail();
        while (stratW9.isBusy(W9, 'claude')) await new Promise((r) => setTimeout(r, 10));

        // Streak is 2 (`rW9Cap` + `fail_into_backoff` -> 120s backoff, < 6m periodic): at +35s it is still in 2m backoff,
        // and at +125s (>120s backoff, still well below 360s periodic!) a normal `/v1/plan` immediately resumes `signal_done` with fresh hp 199/200!
        fakeClock += 35_000;
        w9Mode = 'resume_after_backoff';
        stratW9.afterPlan({
          body: { world: W9, report_id: 12, report: { wake: { trigger: 'goal_done' }, timeline: [], state: { work: {}, body: { me: { hp: '150/200', tile: '5,5' } } } } },
          ctx: fakeCtxW9, member: 'claude', memberName: 'Claude', recvAt: fakeClock, accepted: true, answer: { decision: 'keep' }, stratId: 's1',
        });
        await new Promise((r) => setTimeout(r, 15));
        const reportsDuring2mBackoff = w9SeenReports.length;

        fakeClock += 90_000; // total +125s (>120s streak-2 backoff, <360s periodic)
        stratW9.afterPlan({
          body: { world: W9, report_id: 13, report: { wake: { trigger: 'goal_done' }, timeline: [], state: { work: {}, body: { me: { hp: '199/200', tile: '9,9' } } } } },
          ctx: fakeCtxW9, member: 'claude', memberName: 'Claude', recvAt: fakeClock, accepted: true, answer: { decision: 'keep' }, stratId: 's1',
        });
        await new Promise((r) => setTimeout(r, 15));
        while (stratW9.isBusy(W9, 'claude')) await new Promise((r) => setTimeout(r, 10));
        const sessAfterBackoffResume = JSON.parse(fs.readFileSync(path.join(aiRoot, W9, 'claude', STATE_FILE), 'utf8'));

        ok(rW9Init.ok
          && !fs.existsSync(path.join(aiRoot, W9, 'claude', PENDING_FILE)) // legacy string pending file migrated & consumed!
          && rW9Init.latestBrief.goal.includes('업그레이드 작업대') && !rW9Init.latestBrief.goal.includes('미확인 대상')
          && committedMemosW9.length === 1 && committedMemosW9[0].id === 'm1'
          && !rW9Cap.ok && rW9Cap.error === 'incomplete_lookup'
          && !sessAfterCapReject.latest_brief.cautions.includes('미완성 초안')
          && w9SeenReports.length === reportsDuring2mBackoff + 1
          && sessAfterBackoffResume.latest_brief.goal === '백오프 뒤 최신 보고로 재개된 목표'
          && w9SeenReports.at(-1).includes('signal_done') && w9SeenReports.at(-1).includes('199/200'),
          'delta-review fixes: output text stays verbatim without mechanical masking, legacy pending consumes, uncommitted rev>session.rev memos ignored, unfinished cap lookup rejected, 30s->2m escalating backoff holds, and post-backoff queued signal resumes immediately with fresh report',
          JSON.stringify({ initGoal: rW9Init.latestBrief?.goal, committedMemosW9, rW9Cap, resumedGoal: sessAfterBackoffResume.latest_brief?.goal, lastTurnHead: w9SeenReports.at(-1)?.slice(0, 220) }));

        // (5-7) Astra review fixes:
        // - Deep-Thought authored direction/standing with unseen creature name does NOT leak into host_mentioned_keys (cannot bypass about/watch guard)
        // - reportUnix (asOfSec) aligns latestBrief.at_text & at_utc to the report's creation timestamp rather than delayed recvAt
        const WAstra = '8'.repeat(32);
        fs.mkdirSync(path.join(aiRoot, WAstra, 'claude'), { recursive: true });
        const azeosNodeEntry = Object.entries(game.nodes).find(([k, n]) => k.startsWith('o:') && n.type === 'Creature' && /아제오스|Azeos/i.test(`${n.name} ${n.ko || ''}`));
        if (azeosNodeEntry) {
          const [azKey, azNode] = azeosNodeEntry;
          const azKo = azNode.ko || '하늘 거인 아제오스';
          fs.writeFileSync(path.join(aiRoot, WAstra, 'lasting.json'), JSON.stringify({
            v: 1, world: WAstra, seq: 1,
            direction: { text: `${azKo} 정벌`, by: 'claude', at: 100 },
            members: { claude: { standing: [{ id: 's1', kind: 'role', text: `${azKo} 준비` }], closed: [] } },
          }, null, 1) + '\n');
          const reportUnixSample = 1766620800; // fixed report creation unix sec
          const delayedRecvAt = (reportUnixSample + 1800) * 1000; // 30m later recvAt
          const frzAstra = freezeStrategyInput({
            ctx: null, game, itemNames, root: aiRoot, world: WAstra, member: 'claude', memberName: 'Claude',
            report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 77, reportUnix: reportUnixSample, recvAt: delayedRecvAt, reasons: ['periodic'],
          });
          const stratAstra = createStrategy({
            root: aiRoot, logsDir, home: T, cfg: { aiPlayers: aiRoot, upperStrategy: { on: true } }, table: makeTable({}), game, itemNames,
            now: () => delayedRecvAt,
            llmCall: async (o) => ({
              ok: true,
              text: JSON.stringify({
                keep_goal: false, roadmap: ['준비'], goal: '기지 정비', why: '점검', done_when: '완료', cautions: [],
                memos: [{ situation: '경험', text: '미목격 보스 메모', links: [azKo], watch: { do: ['hunt'], targets: [azKo], note: '주의' } }],
              }),
              ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'astra-1', usage: { input: 1000, output: 50 },
            }),
          });
          const rAstra = await stratAstra.runOnce(frzAstra, { sync: false, allowLookup: false });
          const astraSess = JSON.parse(fs.readFileSync(path.join(aiRoot, WAstra, 'claude', STATE_FILE), 'utf8'));
          const astraMemos = stratAstra.activeMemosFor(WAstra, 'claude');
          ok(rAstra.ok
            && !frzAstra.hostMentionedObjects.has(azKey)
            && !(astraSess.host_mentioned_keys || []).includes(azKey)
            && astraMemos.length === 1 && !astraMemos[0].watch && !(astraMemos[0].links || []).includes(azKey)
            && astraSess.latest_brief.based_on_report === 77
            && astraSess.latest_brief.at_ms === reportUnixSample * 1000
            && astraSess.latest_brief.at_utc === new Date(reportUnixSample * 1000).toISOString(),
            'Astra fixes: Deep-Thought direction/standing never pollutes host_mentioned_keys (unseen watch/link blocked) and reportUnix aligns latestBrief timestamp',
            JSON.stringify({ hostKeys: astraSess.host_mentioned_keys, memo: astraMemos[0], brief: { r: astraSess.latest_brief.based_on_report, at_ms: astraSess.latest_brief.at_ms, at_text: astraSess.latest_brief.at_text } }));
        }
      }
    }
  }
}

// ---- 6. Gear judgments: the lists in the turn and the lookup, the batch kept until the mod applied it, the reply's `deep`
{
  const W = '9'.repeat(32), aiRoot = path.join(T, 'gear', 'AIPlayers'), logsDir = path.join(T, 'gear', 'logs');
  fs.mkdirSync(path.join(aiRoot, W, 'claude'), { recursive: true });
  fs.mkdirSync(logsDir, { recursive: true });
  const line = (n, item, tail) => ({ id: `g${n}`, item, text: `g${n} ${item} ${tail}` });
  const deepOf = (over = {}) => ({
    at: 1000, next: 456, applied: 0,
    new: [line(412, 'SoaringPantsArmor', '방어 +0 · 가방 · 아직 안 정함\n  지금 쓰는 것: 없음')],
    bag: { line: '', items: [line(412, 'SoaringPantsArmor', '방어 +0'), line(398, 'SoaringHelm', '방어 +0')] }, ...over,
  });
  let clock = 1_798_178_490_000, reply = () => ({}), failSave = false;
  const turns = [], sessFile = path.join(aiRoot, W, 'claude', SESSION_FILE), stateFile = path.join(aiRoot, W, 'claude', STATE_FILE);
  const cfg = { aiPlayers: aiRoot, recall: false, upperStrategy: { on: true, members: ['claude'] } };
  const strategy = createStrategy({
    root: aiRoot, logsDir, home: T, cfg, table: makeTable({}), game, itemNames, now: () => clock,
    llmCall: async (o) => {
      turns.push(o.turn);
      return { ok: true, text: JSON.stringify(reply(o.turn)), ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'gear-1', usage: { input: 1000, output: 50 } };
    },
  });
  const run = async (deep, answer) => {
    reply = answer; clock += 60_000;
    const side = { gear: readGearFacts(gearFacts(deep ? { deep } : {})) };
    const frozen = freezeStrategyInput({ ctx: null, side, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
      report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 1, recvAt: clock, reasons: ['periodic'] });
    const rename = fs.renameSync;
    if (failSave) fs.renameSync = (a, b) => { if (String(b).endsWith(SESSION_FILE)) throw new Error('disk full'); return rename(a, b); };
    try { return await strategy.runOnce(frozen, { sync: false, allowLookup: true }); } finally { fs.renameSync = rename; }
  };
  const deepReply = (applied = 0) => strategy.deepReply({ world: W, member: 'claude', applied });
  const keep412 = { id: 'g412', do: 'keep', why: '상승 세트를 모으는 중' };

  ok(renderGearBlock(null) === '' && renderGearBlock(deepOf({ new: [] })) === ''
    && renderGearBlock(deepOf({ new: [], bag: { line: '가방 30칸 중 빈칸 1', items: [] } })) === '가방 30칸 중 빈칸 1'
    && /^새로 얻었거나 .*\n- g412 SoaringPantsArmor .*\n  지금 쓰는 것: 없음$/.test(renderGearBlock(deepOf()))
    && /^가방 장비 전부 — .*\n- g412 /.test(renderGearBlock(deepOf({ first: true })))
    && renderGearBlock(deepOf({ new: [], bag: { line: '가방', items: [] }, stock: { line: '기지 상자 자리 부족', pieces: 1, items: [] } })) === '가방\n기지 상자 자리 부족',
    'the gear block: the pieces to judge (the first time: said to be the whole bag), the full-bag line, the full-chests line; nothing when there is none');

  // a list made before the mod heard what this session saw last
  {
    const deep = deepOf({ seen: 0, first: true, at: 1005, next: 458, new: [line(412, 'A', '1'), { ...line(413, 'B', '현장: 안 씀'), judged: 1003 }, { ...line(414, 'C', '현장: 안 씀'), judged: 990 }, line(457, 'D', '1')], stock: { line: '상자', pieces: 1, items: [line(88, 'E', '×1')] } });
    const sess = { gear_seen: { at: 1000, next: 456 }, gear_out: [{ at: 50, pieces: [], stock: { at: 1000, keep: [] } }] };
    const u = unseenGear(deep, sess), heard = unseenGear({ ...deep, seen: 1000, applied: 50 }, sess);
    ok(u.new.map((g) => g.id).join() === 'g413,g457' && !u.first && !u.stock && u.bag === deep.bag && u.at === 1005 && heard.new.length === 4 && heard.stock && unseenGear(deep, null).first && unseenGear(null, sess) === null,
      'what this session saw already is not shown again (what the surface judged since is), nor the chests while numbers for them wait; once the mod heard, its list is shown as made', JSON.stringify(u));
  }

  // a gear-only answer: taken once there is a strategy, not before
  const rNone = await run(deepOf(), () => ({ gear: [keep412] }));
  ok(!rNone.ok && rNone.error === 'incomplete_lookup' && !fs.existsSync(sessFile) && !fs.existsSync(stateFile) && deepReply().gear.length === 0 && !('seen' in deepReply()),
    'gear alone on the first turn (no strategy yet) is not taken', JSON.stringify(rNone));
  clock += 600_000;
  const rFirst = await run(deepOf({ bag: { line: '가방 30칸 중 빈칸 1 · 장비 2개. 목록은 lookup "gear:bag"', items: deepOf().bag.items } }),
    () => ({ keep_goal: false, goal: '기지 정비', roadmap: ['정비'], why: '점검', done_when: '끝', cautions: [] }));
  const first = turns.at(-1), stateAt = first.indexOf('[상태]'), gearAt = first.indexOf('[장비]');
  ok(rFirst.ok && stateAt > 0 && gearAt > stateAt && first.includes('g412 ') && first.includes('가방 30칸 중 빈칸 1')
    && deepReply().gear.length === 0 && JSON.stringify(deepReply().seen) === '{"at":1000,"next":456}',
    'the gear block follows the state; a turn with no judgment still tells which list was seen');
  const rOnly = await run(deepOf({ at: 1100, next: 460 }), () => ({ gear: [keep412, { id: 'g999', do: 'unused' }, { id: 'g398', do: 'melt' }, { id: '398', do: 'keep' }] }));
  const only = deepReply(), log = fs.readFileSync(path.join(logsDir, LOG_FILE), 'utf8').trim().split('\n').map((l) => JSON.parse(l)).at(-1);
  ok(rOnly.ok && rOnly.latestBrief.goal === '기지 정비' && only.on && only.seen.at === 1100 && only.gear.length === 1
    && JSON.stringify(only.gear[0].pieces) === JSON.stringify([{ id: 'g412', item: 'SoaringPantsArmor', do: 'keep', why: '상승 세트를 모으는 중' }])
    && log.gear_saved === 1 && JSON.stringify(log.gear_dropped) === '["g999"]',
    'gear alone with a strategy there: saved with the item it was shown as; a number in no list and a bad form are left out', JSON.stringify(only));

  // sent again until applied; batches are never merged; a turn without the lists keeps what is there
  const a1 = only.gear[0].at;
  await run(null, () => ({ keep_goal: true }));
  const still = deepReply();
  await run(deepOf({ at: 1200, new: [] }), () => ({ keep_goal: true, gear: [{ id: 'g398', do: 'unused' }] }));
  const two = deepReply(), a2 = two.gear.at(-1).at;
  await run(deepOf({ at: 1300, applied: a1 }), () => ({ keep_goal: true }));
  const later = deepReply(a1), kept = JSON.parse(fs.readFileSync(stateFile, 'utf8')).gear_out;
  ok(still.gear.length === 1 && still.seen.at === 1100 && two.gear.length === 2 && a2 > a1 && two.gear[1].pieces[0].item === 'SoaringHelm'
    && deepReply(a1).gear.length === 1 && deepReply(a2).gear.length === 0 && later.gear.length === 1 && kept.length === 1 && kept[0].at === a2,
    'a batch goes with every reply until the mod says it was applied, then leaves the session; two turns are two batches', JSON.stringify(two));

  // a judgment made on a lookup turn stays to the final answer; the lookup itself
  const rLook = await run(deepOf({ at: 1400, applied: a2 }), (turn) => (turn.includes('[조회 결과]') ? { keep_goal: true } : { lookup: ['gear:bag'], gear: [keep412] }));
  ok(rLook.ok && rLook.lookupUsed && turns.at(-1).includes('[가방 장비 2개]') && turns.at(-1).includes('g398 ')
    && deepReply(a2).gear.length === 1 && deepReply(a2).gear[0].pieces[0].id === 'g412',
    'gear written on a lookup turn is carried to the final answer; gear:bag gives the whole bag');
  const noList = resolveLookupRound(['gear:bag', 'memos'], { game, itemNames });
  ok(noList.log.length === 2 && noList.log[0].blocked_why === 'zero_hits' && noList.text.includes('이번에는 가방 장비 목록이 없음'), 'gear:bag with no list this turn says so, one block and one log line');

  // the base's chests: how many of an item stay, only of the list this turn carried
  const stock = { line: '기지 상자 자리 부족: 378칸 중 빈칸 27', pieces: 15, items: [line(88, 'SnowmanHelm', '×13 방어 +12'), line(93, 'IronHelm', '×2 방어 +10')] };
  const a3 = deepReply(a2).gear[0].at;
  const rStock = await run(deepOf({ at: 1410, applied: a3, new: [], stock }), (turn) => (turn.includes('[조회 결과]')
    ? { gear_stock: { g88: 2, g93: 0, g999: 1, 88: 1, g94: -1, g95: '2' } } : { lookup: ['gear:chest'] }));
  const kept4 = deepReply(a3), log4 = fs.readFileSync(path.join(logsDir, LOG_FILE), 'utf8').trim().split('\n').map((l) => JSON.parse(l)).at(-1);
  ok(rStock.ok && turns.at(-2).includes('[장비]\n기지 상자 자리 부족: 378칸 중 빈칸 27') && turns.at(-1).includes('[상자 장비 15개 · 품목 2가지]\ng88 ') && kept4.gear.length === 1
    && JSON.stringify(kept4.gear[0].stock) === JSON.stringify({ at: 1410, keep: [{ id: 'g88', item: 'SnowmanHelm', n: 2 }, { id: 'g93', item: 'IronHelm', n: 0 }] })
    && kept4.gear[0].pieces.length === 0 && log4.gear_stock_saved === 2 && JSON.stringify(log4.gear_dropped) === '["g999"]',
    'gear_stock alone is saved with the items and the time of the list; a number in no list and a bad form are left out; gear:chest gives the list', JSON.stringify(kept4));
  const a4 = kept4.gear[0].at;
  const rDraft = await run(deepOf({ at: 1420, applied: a4, new: [], stock }), (turn) => (turn.includes('[조회 결과]') ? { keep_goal: true, gear_stock: {} } : { lookup: ['gear:chest'], gear_stock: { g88: 1 } }));
  const drafted = deepReply(a4), a5 = drafted.gear[0]?.at;
  const rNoStock = await run(deepOf({ at: 1430, applied: a5, new: [] }), () => ({ keep_goal: true, gear_stock: { g88: 0 } }));
  const noChest = resolveLookupRound(['gear:chest'], { game, itemNames, gearDeep: deepOf() });
  ok(rDraft.ok && drafted.gear.length === 1 && drafted.gear[0].stock.keep[0].n === 1 && rNoStock.ok && deepReply(a5).gear.length === 0
    && noChest.log[0].blocked_why === 'zero_hits' && noChest.text.includes('이번에는 상자 장비 목록이 없음(기지 상자 장비를 정하라는 줄이 있을 때만 실림)'),
    'gear_stock written on a lookup turn stays to the final answer, an empty one there changes nothing; a turn with no chest list sends none and its lookup says so', JSON.stringify(drafted));
  await run(deepOf({ at: 1440, applied: a5 }), () => ({ keep_goal: true, gear: [keep412] }));

  await run(deepOf({ at: 1445, seen: 0, first: true, applied: a5 }), () => ({ keep_goal: true }));
  ok(!turns.at(-1).includes('[장비]'), 'a queued turn whose report was made before the mod heard: the list shown last turn is not in it');

  // the session not saved: nothing of that turn goes out
  const before = JSON.stringify(deepReply(a2)); failSave = true;
  const rFail = await run(deepOf({ at: 1500, applied: a2 }), () => ({ keep_goal: true, gear: [{ id: 'g398', do: 'share' }] })); failSave = false;
  ok(!rFail.ok && rFail.error === 'session_write' && JSON.stringify(deepReply(a2)) === before, 'a session not saved: its gear judgments and its list are not sent', JSON.stringify(rFail));

  // in the reply of /v1/plan: beside an error too, only the batches after `applied`; off: {on:false}
  const planOf = () => createPlan({
    MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } }, cfg, game, briefFor: () => '너는 Claude다.', busy: new Set(),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) }, log: () => {}, recallLog: () => {}, lat: { claude: [] }, p90Sec: () => 5, ANSWER_BY_SEC: 120, strategy,
    call: async () => ({ ok: true, text: '말이 안 되는 답', ms: 10, model: 'm', effort: 'low', usage: { input: 10, output: 5 } }),
  });
  const body = (applied) => makePlanBody({ member: 'claude', world: W, report_id: 7, goal_rev: 1, gear_facts: gearFacts({ deep: deepOf({ applied }) }),
    report: { wake: { trigger: 'goal_done' }, timeline: [], state: { work: {}, body: { me: { hp: '200/200', tile: '0,0' } }, world: {} }, recent: {} } });
  const err = (await planOf()(body(a2), Date.now())).out, done = (await planOf()(body(deepReply(a2).gear[0].at), Date.now())).out;
  cfg.upperStrategy.on = false;
  const off = (await planOf()(body(a2), Date.now())).out;
  ok(err.error === 'parse' && err.answer === null && err.deep?.on === true && err.deep.gear.length === 1 && Object.keys(err).slice(-2).join() === 'deep,recall_summary'
    && done.deep.gear.length === 0 && JSON.stringify(off.deep) === '{"on":false}',
    'the reply carries deep beside a surface error, only what was not applied; the deep thought off: on false', JSON.stringify({ err: err.deep, off: off.deep, error: err.error }));

  // the gear sets: an answer without them sends none, [] sends an empty list; their items by the game's own names
  cfg.upperStrategy.on = true; clock += 600_000;
  const sets = { lines: [], book: { version: 1, sets: [] }, refused: [] };
  const lastOut = () => deepReply().gear.at(-1), turnWith = (applied, answer) => run(deepOf({ at: 1600, applied, new: [], sets }), answer);
  const was = lastOut().at;
  const rSilent = await turnWith(was, () => ({ keep_goal: true })), silent = deepReply(was).gear.length;
  const rClear = await turnWith(was, () => ({ gear_sets: [] })), clear = lastOut();
  ok(rSilent.ok && silent === 0 && rClear.ok && clear.at > was && clear.pieces.length === 0 && clear.sets === '{"sets":[]}',
    'an answer without gear_sets sends no list, an empty list is sent as one', JSON.stringify(clear));
  const parts = { head: 'IronHelm', chest: 'IronBreastArmor', legs: 'IronPantsArmor', necklace: '비움', ring1: '없는 반지', ring2: '비움', offhand: '비움' };
  const setOf = (name) => ({ name: '전투용', default: true, parts: Object.fromEntries(Object.entries(parts).map(([p, x]) => [p, name(x)])), weapon: name('IronSword'), when: [{ fight: { foe: name('Caveling') } }] });
  const rNamed = await turnWith(clear.at, () => ({ keep_goal: true, gear_sets: [setOf(itemNames.displayOf)] })), named = lastOut();
  ok(rNamed.ok && (!game || itemNames.displayOf('IronHelm') !== 'IronHelm') && JSON.stringify(JSON.parse(named.sets).sets) === JSON.stringify([setOf((x) => x)]),
    'the names in gear_sets become the game\'s own; one that is not known goes as written', JSON.stringify(named));
  // a report made before the mod took the list: gear:sets gives the list sent last, not the one the report holds
  await turnWith(clear.at, () => ({ keep_goal: true, gear_sets: [{ ...setOf(itemNames.displayOf), name: '사냥용' }] }));
  const rAgain = await turnWith(clear.at, (turn) => (turn.includes('[조회 결과]')
    ? { keep_goal: true, gear_sets: JSON.parse(/^\[\{.*\]$/m.exec(turn)[0]) } : { lookup: ['gear:sets'] }));
  ok(rAgain.ok && deepReply(clear.at).gear.length === 3 && JSON.stringify(JSON.parse(lastOut().sets).sets) === JSON.stringify([{ ...setOf((x) => x), name: '사냥용' }]),
    'gear:sets gives the list sent last while the mod has not taken it; sent back as given it is the same list', turns.at(-1));
}

// ---- 7. explore_angle: written, kept, cleared, a wrong one told once; with the reply and to the question of which way to explore
{
  const W = '7'.repeat(32), aiRoot = path.join(T, 'angle', 'AIPlayers'), logsDir = path.join(T, 'angle', 'logs'), sessFile = path.join(aiRoot, W, 'claude', STATE_FILE);
  fs.mkdirSync(path.join(aiRoot, W, 'claude'), { recursive: true });
  fs.mkdirSync(logsDir, { recursive: true });
  const FAR = { base: { main: true, x: 0, y: 0 }, at: 1_798_178_480, from: [1, 2], dirs: [[388, 22, 239], null, null, null, null, null, null, null], exp: [], events: [], mates: [] };
  const cfg = { aiPlayers: aiRoot, upperStrategy: { on: true, members: ['claude'] } }, turns = [], systems = [];
  let clock = 1_798_178_490_000, ready = true, reply = null;
  const strategy = createStrategy({
    root: aiRoot, logsDir, home: T, cfg, table: makeTable({}), game, itemNames, now: () => clock,
    wayReady: (way) => (ready ? { way, ready, error: null, detail: '' } : { way, ready, error: 'limit', detail: 'usage limit' }),
    llmCall: async (o) => {
      turns.push(o.turn); systems.push(o.system);
      return { ok: true, text: JSON.stringify(reply(o.turn)), ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'angle-1', usage: { input: 1000, output: 50 } };
    },
  });
  const run = async (answer, far = FAR) => {
    reply = typeof answer === 'function' ? answer : () => answer; clock += 60_000;
    const side = { obs: readObsFacts({ v: 1, suppressed_craft_items: [], ...(far ? { far_explore: far } : {}) }) };
    const frozen = freezeStrategyInput({ ctx: null, side, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
      report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 1, recvAt: clock, reasons: ['periodic'] });
    const from = turns.length, r = await strategy.runOnce(frozen, { sync: false, allowLookup: true });
    return { ...r, turn: turns[from] };
  };
  const sess = () => JSON.parse(fs.readFileSync(sessFile, 'utf8')), deep = () => strategy.deepReply({ world: W, member: 'claude' }), hint = () => strategy.exploreHint({ world: W, member: 'claude' });
  const notice = (raw) => `직전 답의 explore_angle ${raw}은 0~359 정수나 null이 아니어서 쓰지 않았다. 앞의 값이 이어진다.`;

  const alone = await run({ explore_angle: 90 });
  ok(!alone.ok && alone.error === 'incomplete_lookup' && !fs.existsSync(sessFile) && !('explore_angle' in deep()), 'an angle alone on the first turn (no strategy yet) is not taken');
  clock += 600_000;
  const first = await run({ keep_goal: false, goal: '동쪽을 넓힌다', roadmap: ['탐험'], why: '철이 줄었다', done_when: '끝', cautions: [] }, null);
  ok(first.ok && !/탐험 방향|explore_angle/.test(first.turn) && !('explore_angle' in sess()) && !('explore_angle' in deep()) && JSON.stringify(hint()) === '{"on":true,"angle":null,"goal":"동쪽을 넓힌다","why":"철이 줄었다"}',
    'no far facts: neither the block nor how to write the angle is in the turn; no angle: none in the reply', first.turn);
  const set = await run({ explore_angle: 90 }), at = sess().explore_angle.at;
  ok(set.ok && set.latestBrief.goal === '동쪽을 넓힌다' && sess().explore_angle.v === 90 && at === clock && typeof sess().explore_angle.at_text === 'string'
    && JSON.stringify(deep().explore_angle) === JSON.stringify({ v: 90, at }) && hint().angle.v === 90 && set.turn.includes('\n\n[탐험 방향]\n') && set.turn.indexOf('[탐험 방향]') > set.turn.indexOf('[상태]'),
    'an angle alone with a strategy there: saved, sent with the reply; the block follows the state', JSON.stringify(sess().explore_angle));
  const kept = await run({ keep_goal: true });
  ok(kept.turn.includes('\n지금 정한 각도: 90(동), ') && sess().explore_angle.v === 90 && sess().explore_angle.at === at, 'left out: the angle and its time stay, and the next turn shows it');
  for (const [bad, raw] of [['동쪽', '"동쪽"'], [90.5, '90.5'], [360, '360'], ['90', '"90"']]) {
    const wrote = await run({ explore_angle: bad }), told = await run({ keep_goal: true }, null), after = await run({ keep_goal: true });
    ok(wrote.ok && deep().explore_angle.v === 90 && told.turn.endsWith(`\n\n${notice(raw)}`) && !after.turn.includes('쓰지 않았다') && !('explore_angle_bad' in sess()),
      `${raw} is not taken: the angle stays, the next turn says so once (here without the block)`, told.turn.slice(-200));
  }
  await run((turn) => (turn.includes('[조회 결과]') ? { keep_goal: true } : { lookup: ['memos'], explore_angle: 180 }));
  ok(deep().explore_angle.v === 180, 'written on a lookup turn: carried to the final answer');
  await run((turn) => (turn.includes('[조회 결과]') ? { keep_goal: true, explore_angle: 'x' } : { lookup: ['memos'], explore_angle: 200 }));
  ok(deep().explore_angle.v === 200 && sess().explore_angle_bad === '"x"', 'a wrong one in the final answer leaves the one of the lookup turn');
  clock += 2 * 3600_000;
  const fresh = await run({ keep_goal: true });
  ok(fresh.compacted && fresh.turn.includes(`${notice('"x"')}\n[탐험 방향]\n`) && fresh.turn.includes('지금 정한 각도: 200(남), ') && deep().explore_angle.v === 200, 'a session opened anew keeps the angle; the notice stands before the block');
  ready = false;
  const notReady = deep(), asked = hint();
  ready = true; cfg.upperStrategy.on = false;
  ok(notReady.on === false && notReady.explore_angle.v === 200 && asked.on && asked.angle.v === 200 && JSON.stringify(deep()) === '{"on":false}' && JSON.stringify(hint()) === '{"on":false}',
    'on but not to be called now: on false with the angle; turned off: no angle', JSON.stringify(notReady));
  cfg.upperStrategy.on = true;
  await run({ explore_angle: null });
  const cleared = await run({ keep_goal: true });
  ok(deep().explore_angle.v === null && hint().angle.v === null && cleared.turn.includes('지금 정한 각도: 없음(떠날 때마다 상황을 보고 고른다)') && new Set(systems).size === 1, 'null: back to none; the system prompt never changed');
}

// ---- R5 shared wayRecheck: deep-thought-only way recovers after login without bridge restart
{
  const { createPreflight } = await import('../preflight.mjs');
  const W = '8'.repeat(32);
  let wayChecks = 0;
  let gemWay = { way: 'gemini-api', ready: false, error: 'login', detail: 'not logged in' };
  const mockLlm = {
    status: () => ({ way: 'claude-cli', model: 'm', effort: 'low', ready: true, error: null, detail: '' }),
    wayStatus: (w) => (w === 'gemini-api' ? gemWay : { way: w, ready: true, error: null, detail: '' }),
    check: async (ws) => {
      if (ws?.includes('gemini-api')) {
        wayChecks++;
        if (wayChecks >= 2) gemWay = { way: 'gemini-api', ready: true, error: null, detail: '' };
      }
    },
  };
  const pf = createPreflight({ MEMBERS: { claude: { cli: 'claude', way: 'claude-cli' } }, llm: mockLlm, retryMs: 50 });
  pf.markChecked();
  const stratRecheck = createStrategy({
    root: path.join(T, 'r5-root'), logsDir: path.join(T, 'r5-logs'), home: T,
    cfg: { aiPlayers: path.join(T, 'r5-root'), upperStrategy: { byMember: { claude: { way: 'gemini-api' } } } },
    table: makeTable({}), game, itemNames,
    llmCall: async () => ({ ok: true, text: '{}', ms: 1, model: 'gemini-4-neon', effort: 'medium', way: 'gemini-api' }),
    wayReady: (w) => mockLlm.wayStatus(w),
    wayRecheck: (w) => pf.recheckWay(w),
  });
  const body = { world: W, report: { wake: { trigger: 'periodic' }, state: { work: {}, body: { me: {} }, world: {} } } };
  const b1 = await stratRecheck.beforePlan({ body, ctx: null, member: 'claude' });
  const bCool = await stratRecheck.beforePlan({ body, ctx: null, member: 'claude' });
  const checksDuringCool = wayChecks;
  await new Promise((r) => setTimeout(r, 60));
  const bHealed = await stratRecheck.beforePlan({ body, ctx: null, member: 'claude' });
  ok(!b1.active && !bCool.active && checksDuringCool === 1 && wayChecks === 2 && bHealed.active,
    'R5 shared recheckWay: deep-thought-only way enforces cooldown and auto-heals after login without bridge restart',
    JSON.stringify({ b1: b1.active, bCool: bCool.active, checksDuringCool, wayChecks, bHealed: bHealed.active }));
}

// ---- 8. Durable state separation, crash-safe ledger mutations, rollback boundaries, and mid-refresh disk join abort
{
  const W = 'a1'.repeat(16);
  const aiRoot = path.join(T, 'durable-store', 'AIPlayers');
  const logsDir = path.join(T, 'durable-store', 'logs');
  const mDir = path.join(aiRoot, W, 'claude');
  fs.mkdirSync(mDir, { recursive: true });
  fs.mkdirSync(logsDir, { recursive: true });

  let clock = 1_800_000_000_000;
  // Legacy strategy-session.json without strategy-state.json migrates atomically on first read/guard
  const legacySess = {
    v: 1,
    rev: 4,
    way: 'claude-cli',
    model: 'claude-opus-5-6',
    cli_session_id: 'leg-cli-1',
    last_call_ms: clock - 120_000,
    turn_count: 2,
    turns: [{ role: 'user', content: 'u1' }, { role: 'assistant', content: '{"goal":"구버전 목표"}' }],
    latest_brief: { id: 's2', rev: 4, brief_rev: 4, at_ms: clock - 120_000, at_text: '12/27 12:00', based_on_report: 9, roadmap: ['1단계 정비'], goal: '구버전 목표', why: '이관 확인', done_when: '완료', cautions: ['함정 주의'], free: '' },
    gear_seen: { at: 500, next: 12 },
    gear_out: [{ at: 600, pieces: [{ id: 'g10', item: 'IronSword', do: 'keep', why: '주무기' }] }],
    explore_angle: { v: 135, at: clock - 120_000, at_text: '12/27 12:00' },
    host_mentioned_keys: ['o:3050'],
    last_event_id: 25,
    join_sess: 'j_leg',
    order_sig: '',
  };
  fs.writeFileSync(path.join(mDir, SESSION_FILE), `${JSON.stringify(legacySess, null, 1)}\n`);
  fs.writeFileSync(path.join(mDir, HISTORY_FILE), `${JSON.stringify({ id: 's1', rev: 1, goal: '출발 목표', roadmap: [], cautions: [] })}\n${JSON.stringify({ id: 's2', rev: 4, goal: '구버전 목표', roadmap: ['1단계 정비'], why: '이관 확인', done_when: '완료', cautions: ['함정 주의'] })}\n`);
  fs.writeFileSync(path.join(mDir, MEMOS_FILE), `${JSON.stringify({ id: 'm1', rev: 2, situation: '정비', text: '이관 메모', links: [] })}\n`);

  const seenTurns = [];
  let stratReply = () => ({ keep_goal: true, goal: '세션 삭제 뒤 복원 목표' });
  const strat = createStrategy({
    root: aiRoot, logsDir, home: T,
    cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, members: ['claude'], refreshMin: 6 } },
    table: makeTable({}), game, itemNames,
    now: () => clock,
    llmCall: async (o) => {
      seenTurns.push(o);
      return { ok: true, text: JSON.stringify(stratReply(o)), ms: 10, model: o.model, effort: o.effort, way: o.way, session_id: 'fresh-cli-2', usage: { input: 1200, output: 60 } };
    },
  });

  const deepBeforeDel = strat.deepReply({ world: W, member: 'claude', applied: 0 });
  const migratedState = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8'));
  ok(fs.existsSync(path.join(mDir, STATE_FILE))
    && migratedState.rev === 4 && migratedState.last_refresh_ms === legacySess.last_call_ms
    && deepBeforeDel.explore_angle?.v === 135 && deepBeforeDel.gear?.length === 1 && deepBeforeDel.seen?.next === 12,
    'durable state migration: ensureDurableState atomically migrates legacy SESSION_FILE durable fields (including last_call_ms -> last_refresh_ms) to STATE_FILE');

  // Deleting SESSION_FILE keeps deepReply, exploreHint, beforePlan, and last_refresh_ms periodic clock + buildRecoveryPrefix
  fs.rmSync(path.join(mDir, SESSION_FILE), { force: true });
  const deepAfterDel = strat.deepReply({ world: W, member: 'claude', applied: 0 });
  const hintAfterDel = strat.exploreHint({ world: W, member: 'claude' });
  const bpAfterDel = await strat.beforePlan({ body: { world: W, report_id: 10, report: { wake: { trigger: 'periodic' }, state: { work: {}, body: { me: { tile: '0,0' } }, world: {} } } }, ctx: null, member: 'claude' });

  // Only 2m elapsed since last_refresh_ms (< 6m refreshMin): afterPlan must NOT prematurely fire periodic or no_brief!
  strat.afterPlan({
    body: { world: W, report_id: 10, report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { tile: '0,0' } }, world: {} } } },
    ctx: null, member: 'claude', memberName: 'Claude', recvAt: clock, accepted: true, answer: { decision: 'keep' }, stratId: 's2',
  });
  await new Promise((r) => setTimeout(r, 25));
  const callsAt2m = seenTurns.length;

  // Advance to > 6m since last_refresh_ms -> periodic fires and opens a fresh session with [세션 복원 기준점]!
  clock += 5 * 60_000;
  strat.afterPlan({
    body: { world: W, report_id: 11, report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: {}, body: { me: { tile: '0,0' } }, world: {} } } },
    ctx: null, member: 'claude', memberName: 'Claude', recvAt: clock, accepted: true, answer: { decision: 'keep' }, stratId: 's2',
  });
  await new Promise((r) => setTimeout(r, 40));
  while (strat.isBusy(W, 'claude')) await new Promise((r) => setTimeout(r, 10));
  const stateAfterRec = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8'));
  const sessAfterRec = JSON.parse(fs.readFileSync(path.join(mDir, SESSION_FILE), 'utf8'));
  const histAfterKeep = fs.readFileSync(path.join(mDir, HISTORY_FILE), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  ok(deepAfterDel.explore_angle?.v === 135 && deepAfterDel.gear?.length === 1
    && hintAfterDel.angle?.v === 135 && hintAfterDel.goal === '구버전 목표'
    && bpAfterDel.active && bpAfterDel.block.includes('구버전 목표')
    && callsAt2m === 0 && seenTurns.length === 1
    && seenTurns[0].session?.resumeId === ''
    && seenTurns[0].turn.includes('[세션 복원 기준점]') && seenTurns[0].turn.includes('출발 목표')
    && stateAfterRec.rev === 5 && sessAfterRec.rev === 5
    && histAfterKeep[1].rev === 4 && histAfterKeep[1].updated_rev === 5
    && stateAfterRec.latest_brief.goal === '세션 삭제 뒤 복원 목표',
    'SESSION_FILE deletion: preserves deepReply/exploreHint/beforePlan, honors last_refresh_ms periodic clock, preserves initial history rev with updated_rev, and mirrors rev in SESSION_FILE');

  // Deleting BOTH STATE_FILE and SESSION_FILE recovers committedRev from diskMaxRev without resetting rev to 1
  fs.appendFileSync(path.join(mDir, MEMOS_FILE), `${JSON.stringify({ id: 'm2', rev: 6, dropped_at_rev: 7, situation: '탐험', text: '정리된 기록', links: [] })}\n`);
  fs.rmSync(path.join(mDir, STATE_FILE), { force: true });
  fs.rmSync(path.join(mDir, SESSION_FILE), { force: true });
  clock += 10 * 60_000;
  stratReply = () => ({ keep_goal: false, roadmap: ['복구 단계'], goal: '완전 유실 복구 목표', why: '단조 rev', done_when: '완료', cautions: [] });
  const rDiskMax = await strat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 12, recvAt: clock, reasons: ['no_brief'],
  }), { sync: false, allowLookup: false });
  const stateDiskMax = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8'));
  ok(rDiskMax.ok && rDiskMax.rev === 8 && stateDiskMax.rev === 8 && seenTurns.at(-1).turn.includes('[세션 복원 기준점]'),
    'full ENOENT recovery: missing STATE_FILE + SESSION_FILE recovers committedRev from diskMaxRev (7 -> 8)',
    JSON.stringify({ rDiskMaxRev: rDiskMax.rev, stateRev: stateDiskMax.rev }));

  // Pre-first-commit auto-bookmark writes explicit rev:0 (and corrupt legacy SESSION_FILE does not promote uncommitted memos)
  const WPre0 = 'a3'.repeat(16);
  const pre0Dir = path.join(aiRoot, WPre0, 'claude');
  fs.mkdirSync(pre0Dir, { recursive: true });
  fs.writeFileSync(path.join(pre0Dir, MEMOS_FILE), `${JSON.stringify({ id: 'm1', rev: 1, situation: '미확정', text: '크래시 미커밋 메모', links: [], watch: { do: ['explore'], keys: [] } })}\n`);
  const bodyPre0 = {
    world: WPre0, report_id: 1, goal_rev: 1,
    report: { wake: { trigger: 'host_said' }, timeline: [], state: { work: { goal_now: { by: 'me', text: '탐험(서쪽)', running: 'explore', max_order: null }, host_orders: [{ id: 1, active: true, state: '받음', text: '멈춰' }] }, body: { me: { tile: '10,10' } }, world: {} } },
  };
  await strat.beforePlan({ body: bodyPre0, ctx: null, side: { goal: { known: true, now: { do: 'explore' } } }, member: 'claude', memberName: 'Claude' });
  strat.afterPlan({ body: bodyPre0, ctx: null, side: { goal: { known: true, now: { do: 'explore' } } }, member: 'claude', memberName: 'Claude', recvAt: clock, accepted: true, answer: { decision: 'hold', order: 'follow' } });
  const pre0State = JSON.parse(fs.readFileSync(path.join(pre0Dir, STATE_FILE), 'utf8'));
  const pre0Memos = strat.activeMemosFor(WPre0, 'claude');

  const WCorruptNoState = 'a4'.repeat(16);
  const cnsDir = path.join(aiRoot, WCorruptNoState, 'claude');
  fs.mkdirSync(cnsDir, { recursive: true });
  fs.writeFileSync(path.join(cnsDir, SESSION_FILE), '{corrupt_legacy_sess');
  fs.writeFileSync(path.join(cnsDir, MEMOS_FILE), `${JSON.stringify({ id: 'm1', rev: 2, situation: '미확정', text: '손상 세션 중 미커밋 메모', links: [] })}\n`);
  const cnsMemos = strat.activeMemosFor(WCorruptNoState, 'claude');
  ok(pre0State.rev === 0 && pre0Memos.length === 0 && cnsMemos.length === 0,
    'uncommitted memo guard: pre-first-commit auto-bookmark initializes rev:0 and corrupt SESSION_FILE never promotes uncommitted memos via diskMaxRev');

  // Crash-safe in-place ledger mutations (updated_rev, stale_cleared_at_rev, based_on_added) + lasting.json rollback on STATE_FILE EBUSY + writePreResumeGuard lock skip + unreadable PENDING_FILE protection
  const WCrash = 'a5'.repeat(16);
  const crDir = path.join(aiRoot, WCrash, 'claude');
  fs.mkdirSync(crDir, { recursive: true });
  fs.writeFileSync(path.join(crDir, STATE_FILE), `${JSON.stringify({
    v: 1, rev: 2, last_refresh_ms: clock - 600_000,
    latest_brief: { id: 's1', rev: 2, brief_rev: 2, goal: '원래 목표', roadmap: ['1단계'], why: '이유', done_when: '완료', cautions: [] },
    host_mentioned_keys: [], last_event_id: 0, join_sess: 'j1', order_sig: '', paused_seq: 0, paused_work: [],
  }, null, 1)}\n`);
  // Simulate pre-STATE_FILE crash residue at rev 3 on existing history s1 (rev 1) and existing memo m1 (rev 2, had stale at rev 2)
  fs.writeFileSync(path.join(crDir, HISTORY_FILE), `${JSON.stringify({
    id: 's1', rev: 1, updated_rev: 3, goal: '미커밋 변경 목표', roadmap: ['미커밋'],
    prev_entry: { id: 's1', rev: 1, goal: '원래 목표', roadmap: ['1단계'], why: '이유', done_when: '완료', cautions: [] },
  })}\n`);
  fs.writeFileSync(path.join(crDir, MEMOS_FILE), [
    JSON.stringify({ id: 'm0', rev: 1, situation: '기초', text: '기초 메모', links: [] }),
    JSON.stringify({
      id: 'm1', rev: 2, situation: '채굴', text: '기존 재검토 메모', links: [],
      stale: { at_rev: 2, changes: [{ from: 'm0', kind: 'superseded', by: 'm0' }] },
      stale_cleared_at_rev: 3,
      based_on_added: [{ id: 'm0', rev: 3 }],
    }),
  ].join('\n') + '\n');
  fs.writeFileSync(path.join(crDir, SESSION_FILE), `${JSON.stringify({
    v: 1, rev: 2, way: 'claude-cli', model: 'claude-opus-5-6', sys_hash: '', cli_session_id: 'cr-cli-1',
    last_call_ms: clock - 60_000, turn_count: 1, turns: [{ role: 'user', content: 'u' }, { role: 'assistant', content: '{}' }],
  }, null, 1)}\n`);

  const restoredMemosBeforeCommit = strat.activeMemosFor(WCrash, 'claude');
  const m1Restored = restoredMemosBeforeCommit.find((m) => m.id === 'm1');
  ok(Boolean(m1Restored?.stale) && !m1Restored?.based_on,
    'crash-safe memo mutations: uncommitted stale_cleared_at_rev and based_on_added > state.rev revert cleanly on read');

  // Corrupt strategy-pending.json is NOT overwritten by afterPlan appendPendingObs and blocks refresh non-destructively
  fs.writeFileSync(path.join(crDir, PENDING_FILE), '{corrupt_pending_do_not_wipe');
  strat.afterPlan({
    body: { world: WCrash, report_id: 2, report: { wake: { trigger: 'host_said' }, timeline: [{ kind: 'chat', host: true, text: '새 호스트 말' }], state: { work: {}, body: { me: { tile: '0,0' } }, world: {} } } },
    ctx: null, member: 'claude', memberName: 'Claude', recvAt: clock, accepted: true, answer: { decision: 'hold' },
  });
  const rPendingBlocked = await strat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: WCrash, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 2, recvAt: clock, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });
  const pendingStillIntact = fs.readFileSync(path.join(crDir, PENDING_FILE), 'utf8');
  fs.rmSync(path.join(crDir, PENDING_FILE), { force: true });
  ok(!rPendingBlocked.ok && rPendingBlocked.error === 'store_read' && pendingStillIntact === '{corrupt_pending_do_not_wipe',
    'pending observations file protection: unreadable/corrupt strategy-pending.json is never overwritten with empty state');

  // Pre-resume guard write failure skips refresh with 0 paid LLM calls
  // First set valid sys_hash on SESSION_FILE so resume path is entered
  const crSessDoc = JSON.parse(fs.readFileSync(path.join(crDir, SESSION_FILE), 'utf8'));
  const cryptoMod = await import('node:crypto');
  const { strategyBriefFor } = await import('../strategy.mjs');
  crSessDoc.sys_hash = cryptoMod.default.createHash('sha256').update(strategyBriefFor('Claude')).digest('hex').slice(0, 8);
  fs.writeFileSync(path.join(crDir, SESSION_FILE), `${JSON.stringify(crSessDoc, null, 1)}\n`);

  let guardSkipLlmCalls = 0;
  const stratGuardLock = createStrategy({
    root: aiRoot, logsDir, home: T,
    cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, members: ['claude'] } },
    table: makeTable({}), game, itemNames,
    now: () => clock,
    llmCall: async (o) => {
      guardSkipLlmCalls++;
      return { ok: true, text: JSON.stringify({ keep_goal: true, direction: '절대 남으면 안 되는 공동 방향' }), ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'cr-cli-1', usage: { input: 500, output: 20 } };
    },
  });
  const origRename = fs.renameSync;
  fs.renameSync = (a, b) => {
    if (String(b).endsWith(SESSION_FILE)) {
      const err = new Error('locked session');
      err.code = 'EBUSY';
      throw err;
    }
    return origRename(a, b);
  };
  let rGuardLocked;
  try {
    rGuardLocked = await stratGuardLock.runOnce(freezeStrategyInput({
      ctx: null, game, itemNames, root: aiRoot, world: WCrash, member: 'claude', memberName: 'Claude',
      report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 3, recvAt: clock, reasons: ['periodic'],
    }), { sync: false, allowLookup: false });
  } finally {
    fs.renameSync = origRename;
  }
  ok(!rGuardLocked.ok && rGuardLocked.error === 'session_write' && guardSkipLlmCalls === 0,
    'pre-resume guard lock skip: writePreResumeGuard failure skips refresh with 0 paid LLM calls');

  // lasting.json rolls back even when STATE_FILE read fails with EBUSY inside commitTurn
  fs.writeFileSync(path.join(aiRoot, WCrash, 'lasting.json'), `${JSON.stringify({ v: 1, world: WCrash, seq: 1, direction: { text: '원래 공동 방향', by: 'host', at: 10 }, direction_rev: 1, members: {} }, null, 1)}\n`);
  const origReadFs = fs.readFileSync;
  let stateReads = 0;
  fs.readFileSync = (p, ...rest) => {
    if (String(p).endsWith(STATE_FILE)) {
      stateReads++;
      // Allow freezeStrategyInput (1) and loadForRefresh (2), then fail inside commitTurn (3)!
      if (stateReads >= 3) {
        const err = new Error('state busy during commit');
        err.code = 'EBUSY';
        throw err;
      }
    }
    return origReadFs(p, ...rest);
  };
  let rLastingRollback;
  try {
    rLastingRollback = await stratGuardLock.runOnce(freezeStrategyInput({
      ctx: null, game, itemNames, root: aiRoot, world: WCrash, member: 'claude', memberName: 'Claude',
      report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 4, recvAt: clock, reasons: ['periodic'],
    }), { sync: false, allowLookup: false });
  } finally {
    fs.readFileSync = origReadFs;
  }
  const lastingAfterRollback = JSON.parse(fs.readFileSync(path.join(aiRoot, WCrash, 'lasting.json'), 'utf8'));
  ok(!rLastingRollback.ok && lastingAfterRollback.direction?.text === '원래 공동 방향',
    'commit rollback boundary: lasting.json reverts when STATE_FILE read fails with EBUSY at commit time');

  // Corrupt SESSION_FILE + half-line MEMOS_FILE auto-recovers with .corrupt backups, whereas corrupt/locked STATE_FILE skips non-destructively
  fs.writeFileSync(path.join(mDir, SESSION_FILE), '{corrupt session json');
  fs.appendFileSync(path.join(mDir, MEMOS_FILE), '{"id":"m_half","rev":9');
  clock += 10 * 60_000;
  stratReply = () => ({ keep_goal: true });
  const rCorruptSess = await strat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 13, recvAt: clock, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });
  const cleanMemosLines = fs.readFileSync(path.join(mDir, MEMOS_FILE), 'utf8').trim().split('\n');
  const allValidJsonl = cleanMemosLines.every((l) => { try { return Boolean(JSON.parse(l).id); } catch { return false; } });

  const goodStateRaw = fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8');
  fs.writeFileSync(path.join(mDir, STATE_FILE), '{corrupt_state_do_not_overwrite');
  const callsBeforeCorruptState = seenTurns.length;
  const rCorruptState = await strat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 14, recvAt: clock, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });
  const untouchedCorruptState = fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8');
  fs.writeFileSync(path.join(mDir, STATE_FILE), goodStateRaw);

  const origReadFileSync = fs.readFileSync;
  let rLockedState;
  fs.readFileSync = (p, ...rest) => {
    if (String(p).endsWith(STATE_FILE)) {
      const err = new Error('resource busy');
      err.code = 'EBUSY';
      throw err;
    }
    return origReadFileSync(p, ...rest);
  };
  try {
    rLockedState = await strat.runOnce(freezeStrategyInput({
      ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
      report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 15, recvAt: clock, reasons: ['periodic'],
    }), { sync: false, allowLookup: false });
  } finally {
    fs.readFileSync = origReadFileSync;
  }

  ok(rCorruptSess.ok
    && fs.existsSync(`${path.join(mDir, SESSION_FILE)}.corrupt`)
    && fs.existsSync(`${path.join(mDir, MEMOS_FILE)}.corrupt`)
    && allValidJsonl
    && !rCorruptState.ok && rCorruptState.error === 'store_read'
    && untouchedCorruptState === '{corrupt_state_do_not_overwrite'
    && seenTurns.length === callsBeforeCorruptState
    && !rLockedState.ok && rLockedState.error === 'store_read',
    'error separation: corrupt SESSION_FILE & JSONL half-line back up to .corrupt and recover, while corrupt or EBUSY STATE_FILE skips non-destructively');

  // Disk events.jsonl tail:
  // (1) >16KB truncated tail without session_end returns sessionEndId:null and does NOT falsely abort against older historical session_end!
  // (2) Round 1 returns {"lookup":[{"q":"gear",...}]} cleanly, and session_end written DURING gearAnswer aborts BEFORE Round 2 LLM call (1 call total)!
  // (3) fallbackCtx (no events.jsonl at freeze time) detects newly created events.jsonl with session_end!
  // (4) cliDirty wrap-up preserves force_fresh_next:true on SESSION_FILE.
  const WMid = 'a2'.repeat(16);
  const midDir = path.join(aiRoot, WMid, 'claude');
  fs.mkdirSync(midDir, { recursive: true });
  const evPathMid = path.join(midDir, 'events.jsonl');
  const fillerLines = [
    JSON.stringify({ id: 1, sess: 'j_old', t: 1799990000, play: 5, kind: 'session_start' }),
    JSON.stringify({ id: 2, sess: 'j_old', t: 1799990010, play: 8, kind: 'session_end', closed: 0 }),
    JSON.stringify({ id: 3, sess: 'j_mid', t: 1800000000, play: 10, kind: 'session_start' }),
    ...Array.from({ length: 160 }, (_, idx) => JSON.stringify({ id: 4 + idx, sess: 'j_mid', t: 1800000010 + idx, play: 11 + idx, kind: 'act', d: { pad: 'x'.repeat(110) } })),
  ];
  fs.writeFileSync(evPathMid, `${fillerLines.join('\n')}\n`);

  let midCalls = 0;
  let midMode = 'seed';
  const stratMid = createStrategy({
    root: aiRoot, logsDir, home: T,
    cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, members: ['claude'] } },
    table: makeTable({}), game, itemNames,
    now: () => clock,
    llmCall: async (o) => {
      midCalls++;
      if (midMode === 'seed') {
        return { ok: true, text: JSON.stringify({ keep_goal: false, roadmap: ['초기'], goal: '초기 방향', why: '시드', done_when: '완료', cautions: [] }), ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'mid-cli-1', usage: { input: 500, output: 30 } };
      }
      if (midMode === 'gear_abort') {
        // Round 1 returns normally BEFORE any session_end is written; gearAnswer getter will append session_end!
        return { ok: true, text: JSON.stringify({ lookup: [{ q: 'gear', up: ['melee'] }, 'memos'] }), ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'mid-cli-1', usage: { input: 600, output: 30 } };
      }
      if (midMode === 'fallback_created_abort') {
        return { ok: true, text: JSON.stringify({ lookup: ['memos'] }), ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'mid-cli-fb', usage: { input: 500, output: 20 } };
      }
      if (midCalls === 1) return { ok: true, text: JSON.stringify({ lookup: ['memos'] }), ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'mid-cli-2', usage: { input: 500, output: 20 } };
      if (midCalls === 2) return { ok: false, error: 'server', detail: 'mid lookup boom', text: '', ms: 5, usage: null };
      return { ok: true, text: JSON.stringify({ keep_goal: true, cautions: ['마무리 반영'] }), ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'mid-cli-2', usage: { input: 700, output: 30 } };
    },
  });

  // >16KB truncated tail with ctx:null has sessionEndId === null, and runOnce succeeds without false stale abort against historical id:2!
  const frzSeed = freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: WMid, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 1, recvAt: clock, reasons: ['no_brief'],
  });
  const rSeedTrunc = await stratMid.runOnce(frzSeed, { sync: false, allowLookup: true });

  // Now test session_end written specifically INSIDE gearAnswer (after Round 1 returned!) -> 0 second-round LLM calls!
  midCalls = 0;
  midMode = 'gear_abort';
  let gearCalcEntered = false;
  const sideGearHook = {
    gear: {
      get calc() {
        gearCalcEntered = true;
        fs.appendFileSync(evPathMid, `${JSON.stringify({ id: 999, sess: 'j_mid', t: 1800000900, play: 500, kind: 'session_end', closed: 0 })}\n`);
        return null;
      },
    },
  };
  const frzBeforeDiskEnd = freezeStrategyInput({
    ctx: null, side: sideGearHook, game, itemNames, root: aiRoot, world: WMid, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 2, recvAt: clock + 60_000, reasons: ['periodic'],
  });
  const rGearAbort = await stratMid.runOnce(frzBeforeDiskEnd, { sync: false, allowLookup: true });
  const gearAbortCalls = midCalls;
  const midLogLast = fs.readFileSync(path.join(logsDir, LOG_FILE), 'utf8').trim().split('\n').map((l) => JSON.parse(l)).at(-1);
  const midSessAfterAbort = JSON.parse(fs.readFileSync(path.join(midDir, SESSION_FILE), 'utf8'));

  // Test fallbackCtx (no events.jsonl on disk at freeze time) detecting newly created events.jsonl with session_end during lookup!
  const WFb = 'a6'.repeat(16);
  const fbDir = path.join(aiRoot, WFb, 'claude');
  fs.mkdirSync(fbDir, { recursive: true });
  midCalls = 0;
  midMode = 'fallback_created_abort';
  const stubCtxNoDisk = {
    dir: fbDir,
    view: { open: new Set(), seen: new Set() },
    store: {
      rows: () => [{ id: 1, sess: 'j_fb', kind: 'session_start' }],
      keys: () => [],
      meta: () => ({ play: 10, hostName: '' }),
      place: () => null,
      meals: () => ({ of: new Map() }),
    },
  };
  const frzFb = freezeStrategyInput({
    ctx: stubCtxNoDisk, game, itemNames, root: aiRoot, world: WFb, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 1, recvAt: clock, reasons: ['no_brief'],
  });
  fs.writeFileSync(path.join(fbDir, 'events.jsonl'), `${JSON.stringify({ id: 2, sess: 'j_fb', t: 1800000950, play: 20, kind: 'session_end', closed: 0 })}\n`);
  const rFbAbort = await stratMid.runOnce(frzFb, { sync: false, allowLookup: true });
  const fbAbortCalls = midCalls;

  // Next join starts on WMid -> wrap-up recovery commits with cliDirty -> force_fresh_next stays true on SESSION_FILE
  fs.appendFileSync(evPathMid, `${JSON.stringify({ id: 1000, sess: 'j_mid_b', t: 1800001000, play: 510, kind: 'session_start' })}\n`);
  midCalls = 0;
  midMode = 'wrap_dirty';
  const frzWrap = freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: WMid, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 3, recvAt: clock + 120_000, reasons: ['periodic'],
  });
  const rMidWrap = await stratMid.runOnce(frzWrap, { sync: false, allowLookup: true });
  const midSessAfterWrap = JSON.parse(fs.readFileSync(path.join(midDir, SESSION_FILE), 'utf8'));

  ok(frzSeed.joinSess === 'j_mid' && frzSeed.sessionEndId === null
    && rSeedTrunc.ok && !rSeedTrunc.stale
    && gearCalcEntered === true && rGearAbort.ok && rGearAbort.stale === true && gearAbortCalls === 1
    && midLogLast.stale_dropped === true && midSessAfterAbort.force_fresh_next === true
    && Boolean(frzFb.fallbackCtx) && rFbAbort.ok && rFbAbort.stale === true && fbAbortCalls === 0
    && rMidWrap.ok && !rMidWrap.stale && midCalls === 3 && midSessAfterWrap.force_fresh_next === true,
    'disk tail abort & cliDirty: >16KB tail uses sessionEndId:null without false abort, gearAnswer post-check aborts with 0 Round-2 LLM calls, fallbackCtx detects newly created events.jsonl session_end, and cliDirty preserves force_fresh_next',
    JSON.stringify({ seedSessionEnd: frzSeed.sessionEndId, rSeedTrunc: rSeedTrunc.stale, gearCalcEntered, gearAbortCalls, fbAbortCalls, wrapCalls: midCalls }));
}

// ---- 9. Memo based_on graph, 1-hop stale propagation, 1-time exposure, recovery stripping, keep_memos / drop_memos & watch deactivation
{
  const { createStrategyWatch } = await import('../strategy-watch.mjs');
  const W = 'b1'.repeat(16);
  const aiRoot = path.join(T, 'memo-graph', 'AIPlayers');
  const logsDir = path.join(T, 'memo-graph', 'logs');
  fs.mkdirSync(path.join(aiRoot, W, 'claude'), { recursive: true });
  fs.mkdirSync(logsDir, { recursive: true });

  let clock = 1_800_100_000_000;
  let replyFn = () => ({});
  const turns = [];
  const strat = createStrategy({
    root: aiRoot, logsDir, home: T,
    cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, members: ['claude'] } },
    table: makeTable({}), game, itemNames,
    now: () => clock,
    llmCall: async (o) => {
      turns.push(o.turn);
      return { ok: true, text: JSON.stringify(replyFn(o.turn)), ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'mg-1', usage: { input: 900, output: 50 } };
    },
  });
  const runTurn = async (fn) => {
    replyFn = fn;
    clock += 60_000;
    const frz = freezeStrategyInput({
      ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
      report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 1, recvAt: clock, reasons: ['periodic'],
    });
    return strat.runOnce(frz, { sync: false, allowLookup: true });
  };

  // Turn 1: create m1, m2 (based_on m1, with watch on explore), m3 (based_on m2), plus a duplicate of m3 adding based_on m1 (edge merge!)
  const r1 = await runTurn(() => ({
    keep_goal: false, roadmap: ['동쪽 정찰'], goal: '동쪽 통로를 정찰한다', why: '광맥 탐색', done_when: '완료', cautions: [],
    memos: [
      { situation: '정찰', text: '동쪽 유적 입구에 주술사 무리 확인', links: ['tile:64,16'] },
      { situation: '채굴', text: '주술사 화상 대비 회복약 챙겨 진입', links: ['tile:64,16'], based_on: ['m1'], watch: { do: ['explore'], targets: [], note: '회복약 확인', scope: 'always' } },
      { situation: '장비', text: '동쪽 채굴 시 방어 세팅 고정', links: [], based_on: ['m2'] },
      { situation: '장비', text: '동쪽 채굴 시 방어 세팅 고정', links: [], based_on: ['m1', 'm2'] },
    ],
  }));
  const active1 = strat.activeMemosFor(W, 'claude');
  const m3Merged = active1.find((m) => m.id === 'm3');
  ok(r1.ok && active1.length === 3
    && JSON.stringify(active1.find((m) => m.id === 'm2')?.based_on) === '["m1"]'
    && JSON.stringify(m3Merged?.based_on) === '["m2","m1"]',
    'memo creation & dedup merge: m1->m2->m3 created and duplicate active memo merges new based_on edge without creating m4',
    JSON.stringify(active1.map((m) => ({ id: m.id, based_on: m.based_on }))));

  // Turn 1b: rewrite m3 cleanly to based_on ONLY ["m2"] via supersedes:"m3" (verifying supersedes ID is excluded from based_on & zero self-stale!)
  const r1b = await runTurn(() => ({
    keep_goal: true,
    memos: [{ situation: '장비', text: '동쪽 채굴 방어 세팅 유지', links: [], supersedes: 'm3', based_on: ['m2', 'm3'] }],
  }));
  const m4Clean = strat.activeMemosFor(W, 'claude').find((m) => m.id === 'm4');
  ok(r1b.ok && JSON.stringify(m4Clean?.based_on) === '["m2"]' && !m4Clean?.stale,
    'memo supersedes exclusion & zero self-stale: new memo excludes its own supersedes ID from based_on and never marks itself stale');

  // Turn 2: supersede m1 -> m5 (with based_on:["m1"] self-excluded). Only m2 (1-hop) becomes stale; m4 (based_on m2, 2-hop) and new m5 are NOT stale!
  const r2 = await runTurn(() => ({
    keep_goal: true,
    memos: [{ situation: '정찰', text: '동쪽 유적 입구 주술사 소탕 완료', links: ['tile:64,16'], supersedes: 'm1', based_on: ['m1'] }],
  }));
  const activeAfterM1Replaced = strat.activeMemosFor(W, 'claude');
  const m2Stale = activeAfterM1Replaced.find((m) => m.id === 'm2');
  const m4TwoHop = activeAfterM1Replaced.find((m) => m.id === 'm4');
  const m5New = activeAfterM1Replaced.find((m) => m.id === 'm5');
  const allRowsAfterT2 = fs.readFileSync(path.join(aiRoot, W, 'claude', MEMOS_FILE), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  const lookT2 = resolveLookupRound(['memos', 'm2', 'm1~m5'], { memos: allRowsAfterT2, game, itemNames });
  ok(r2.ok && Boolean(m2Stale?.stale) && !m4TwoHop?.stale && !m5New?.stale
    && lookT2.text.includes('근거:m1') && lookT2.text.includes('재검토 필요') && lookT2.text.includes('바뀐 근거: m1 → m5') && lookT2.text.includes('· 대체됨'),
    '1-hop stale & lookup: replacing m1->m5 marks only 1-hop child m2 stale (excluding 2-hop m4 & newly created m5) and surfaces tags in lookup');

  // Turn 3: m2 is shown ONCE in [근거가 바뀌어 다시 볼 내 메모]; replying keep_goal:true without touching m2 clears stale so Turn 4 (even after fresh session recovery!) has 0 chars!
  const t3StartIdx = turns.length;
  await runTurn(() => ({ keep_goal: true }));
  const turn3Prompt = turns[t3StartIdx];
  // Force session recovery on Turn 4 to verify completed_exchanges stripped [근거가 바뀌어 다시 볼 내 메모]!
  const sessBeforeT4 = JSON.parse(fs.readFileSync(path.join(aiRoot, W, 'claude', SESSION_FILE), 'utf8'));
  sessBeforeT4.force_fresh_next = true;
  fs.writeFileSync(path.join(aiRoot, W, 'claude', SESSION_FILE), `${JSON.stringify(sessBeforeT4, null, 1)}\n`);
  const t4StartIdx = turns.length;
  const rDrop = await runTurn(() => ({ drop_memos: ['m2'] }));
  const turn4Prompt = turns[t4StartIdx];
  ok(turn3Prompt.includes('[근거가 바뀌어 다시 볼 내 메모]')
    && turn3Prompt.includes('m1("동쪽 유적 입구에 주술사 무리 확인") → m5("동쪽 유적 입구 주술사 소탕 완료")')
    && turn3Prompt.includes('이 메모를 근거로 삼는 활성 하위 메모: m4(')
    && turn4Prompt.includes('[세션 복원 기준점]')
    && !turn4Prompt.includes('[근거가 바뀌어 다시 볼 내 메모]')
    && rDrop.ok && JSON.stringify(rDrop.droppedMemos) === '["m2"]',
    '1-time exposure, recovery stripping & standalone drop_memos: stale review block appears once, is stripped from completed_exchanges on recovery, and standalone drop_memos commits');

  // Verify watch on dropped m2 does NOT fire on a fresh surface session choosing explore, and m4 (based_on m2) now gets 1-hop stale once and clears via lookup-draft keep_memos!
  const watchRunner = createStrategyWatch({ strategy: strat, game });
  let watchChatCalls = 0;
  const watchRes = await watchRunner.run({
    loop: { answer: { decision: 'set', for: { report: 50, goal_rev: 1 }, goal: { do: 'explore' } }, calls: [{ ok: true }], rounds: [] },
    chat: async () => { watchChatCalls++; return { ok: true, text: '{}' }; },
    itemNames, protectedNames: [], stripStrategy: true, baseTurn: 'T', aborted: () => false,
    world: W, member: 'claude', key: `${W}/claude`, ctx: null,
    report: { state: { body: { me: { tile: '0,0' } }, world: {} } }, reportId: 50, goalRev: 1,
    currentGoalId: 's1', sessionTag: 'surface:fresh-after-drop', memberNames: { claude: 'Claude' }, hostName: '',
  });
  const t5StartIdx = turns.length;
  const rKeep = await runTurn((t) => (t.includes('[조회 결과]') ? { keep_goal: true } : { lookup: ['m4'], keep_memos: ['m4'] }));
  const turn5Prompt = turns[t5StartIdx];
  const m4AfterKeep = strat.activeMemosFor(W, 'claude').find((m) => m.id === 'm4');
  const allRowsAfterKeep = fs.readFileSync(path.join(aiRoot, W, 'claude', MEMOS_FILE), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  const lookDropped = resolveLookupRound(['m2'], { memos: allRowsAfterKeep, game, itemNames });
  ok(!watchRes?.log?.reasked && watchChatCalls === 0
    && turn5Prompt.includes('[근거가 바뀌어 다시 볼 내 메모]') && turn5Prompt.includes('m2("주술사 화상 대비 회복약 챙겨 진입") → 정리됨')
    && rKeep.ok && m4AfterKeep && !m4AfterKeep.stale
    && lookDropped.text.includes('· 정리됨'),
    'drop_memos watch deactivation & keep_memos: dropped watch never fires on fresh surface session, propagates 1-hop stale to m4, and keep_memos clears it');
}

// ---- 10. Paused-work 4-slot notebook, auto-bookmark settlement (prev_snapshot across commit, talk-only/auto_on/host_goal/acquired/mode), and concurrency/manual guards
{
  const W = 'c1'.repeat(16);
  const aiRoot = path.join(T, 'paused-work', 'AIPlayers');
  const logsDir = path.join(T, 'paused-work', 'logs');
  const mDir = path.join(aiRoot, W, 'claude');
  fs.mkdirSync(mDir, { recursive: true });
  fs.mkdirSync(logsDir, { recursive: true });

  let clock = 1_800_200_000_000;
  let stratReply = () => ({ keep_goal: false, roadmap: ['동쪽 채굴'], goal: '동쪽 철 광맥을 채굴한다', why: '철 확보', done_when: '철 20개', cautions: [], memos: [{ situation: '광맥', text: '동쪽 철 광맥 좌표 확인', links: ['tile:48,12'] }] });
  const seenStratTurns = [];
  const strat = createStrategy({
    root: aiRoot, logsDir, home: T,
    cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, members: ['claude'], refreshMin: 60 } },
    table: makeTable({}), game, itemNames,
    now: () => clock,
    llmCall: async (o) => {
      seenStratTurns.push(o.turn);
      return { ok: true, text: JSON.stringify(stratReply(o.turn)), ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'pw-1', usage: { input: 900, output: 50 } };
    },
  });

  // Seed s1 + m1
  await strat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 1, recvAt: clock, reasons: ['no_brief'],
  }), { sync: false, allowLookup: true });

  const autoWorkState = {
    goal_now: { by: 'me', text: '탐험(동쪽)', running: 'explore', max_order: null },
    plan: { step: 1, of: 2, now: 'explore', next: ['기지 상자에 보관'] },
    step: { acquired: 8, count: 20 }, // count_is: "more" uses acquired!
  };
  const sideAuto = { goal: { known: true, now: { do: 'explore' } } };

  // Greetings / non-follow order replies do NOT create auto-bookmarks
  const bodyGreet = {
    world: W, report_id: 10, goal_rev: 2,
    report: { wake: { trigger: 'host_said' }, timeline: [], state: { work: { ...autoWorkState, host_orders: [{ id: 1, active: true, state: '받음', text: '안녕!' }] }, body: { me: { tile: '32,10' } }, world: {} } },
  };
  await strat.beforePlan({ body: bodyGreet, ctx: null, side: sideAuto, member: 'claude', memberName: 'Claude' });
  strat.afterPlan({ body: bodyGreet, ctx: null, side: sideAuto, member: 'claude', memberName: 'Claude', recvAt: clock, accepted: true, answer: { decision: 'hold', order: 'answered', say: '안녕!' } });
  const stateAfterGreet = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8'));
  ok((stateAfterGreet.paused_work || []).length === 0, 'bookmark filter: greeting order:"answered" does not write auto-bookmark');

  // Seed a manual p1 ('탐험(동쪽)', progress '수동 기록'), overwrite it with pending auto-bookmark on report 11,
  // run an intervening Deep-Thought commitTurn, and THEN send same-join auto_on with answer_rejected -> manual p1 is 100% restored!
  stratReply = () => ({ paused_work: [{ do: 'pause', id: 'p1', title: '탐험(동쪽)', progress: '수동 기록' }] });
  await strat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 10, recvAt: clock + 5_000, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });

  const bodyHoldFollow = {
    world: W, report_id: 11, goal_rev: 2,
    report: { wake: { trigger: 'host_said' }, timeline: [], state: { work: { ...autoWorkState, host_orders: [{ id: 2, active: true, state: '받음', text: '잠깐 거기 멈춰 봐' }] }, body: { me: { tile: '32,10' } }, world: {} } },
  };
  await strat.beforePlan({ body: bodyHoldFollow, ctx: null, side: sideAuto, member: 'claude', memberName: 'Claude' });
  strat.afterPlan({ body: bodyHoldFollow, ctx: null, side: sideAuto, member: 'claude', memberName: 'Claude', recvAt: clock + 10_000, accepted: true, answer: { decision: 'hold', order: 'follow', say: '잠깐 멈출게!' } });
  const statePendingHold = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8'));

  // Intervening Deep-Thought commit BEFORE report 12 arrives!
  stratReply = () => ({ keep_goal: true });
  await strat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '32,10' } } } }, reportId: 11, recvAt: clock + 20_000, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });

  // Report 12 arrives with same-join auto_on (`/ai goal 알아서`) + answer_rejected for report 11 -> must NOT confirm on auto_on; restores manual p1!
  const bpAfterReject = await strat.beforePlan({
    body: {
      world: W, report_id: 12, goal_rev: 2,
      report: { wake: { trigger: 'auto_on' }, timeline: [{ kind: 'answer_rejected', id: 501, report: 11, reason: '거절됨' }], state: { work: autoWorkState, body: { me: { tile: '32,10' } }, world: {} } },
    },
    ctx: null, side: sideAuto, member: 'claude', memberName: 'Claude',
  });
  const stateAfterRollback = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8'));
  ok(statePendingHold.paused_work?.[0]?.progress.includes('8/20')
    && stateAfterRollback.paused_work.length === 1
    && stateAfterRollback.paused_work[0].auto === false
    && stateAfterRollback.paused_work[0].progress === '수동 기록'
    && bpAfterReject.pausedLine.includes('(수동 기록)'),
    'pending prev_snapshot & same-join auto_on: acquired count is captured, intervening commit preserves prev_snapshot, and same-join auto_on rolls back rejected pending bookmark to prior manual slot');

  // C# talk-only downgrade (my_decision present in timeline, but ctx.store plan_result is talk-only) rolls back instead of confirming!
  await strat.beforePlan({ body: bodyHoldFollow, ctx: null, side: sideAuto, member: 'claude', memberName: 'Claude' });
  strat.afterPlan({ body: { ...bodyHoldFollow, report_id: 121 }, ctx: null, side: sideAuto, member: 'claude', memberName: 'Claude', recvAt: clock + 25_000, accepted: true, answer: { decision: 'set', order: 'follow', goal: { do: 'gather', item: '나무', count: 5 } } });
  const fakeTalkOnlyCtx = {
    store: {
      rows: () => [
        { id: 1, sess: '0', kind: 'session_start' },
        { id: 2, sess: '0', kind: 'plan_result', report: 121, result: 'accepted', decision: 'talk-only' },
      ],
    },
  };
  await strat.beforePlan({
    body: {
      world: W, report_id: 122, goal_rev: 2,
      report: { wake: { trigger: 'periodic' }, timeline: [{ kind: 'my_decision', id: 5020, report: 121, what: 'talk-only' }], state: { work: autoWorkState, body: { me: { tile: '32,10' } }, world: {} } },
    },
    ctx: fakeTalkOnlyCtx, side: sideAuto, member: 'claude', memberName: 'Claude',
  });
  const stateAfterTalkOnly = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8'));
  ok(stateAfterTalkOnly.paused_work.length === 1 && stateAfterTalkOnly.paused_work[0].auto === false && stateAfterTalkOnly.paused_work[0].progress === '수동 기록',
    'talk-only rollback: plan_result decision:"talk-only" rolls back pending auto-bookmark even when my_decision is in timeline');

  // settleAutoBookmark write failure still returns settled state (preserving briefId without nulling state) and flushes on next read/write!
  const bodySetFollow = {
    world: W, report_id: 13, goal_rev: 2,
    report: { wake: { trigger: 'host_said' }, timeline: [], state: { work: { ...autoWorkState, host_orders: [{ id: 3, active: true, state: '받음', text: '나무 10개 모아줘' }] }, body: { me: { tile: '40,12' } }, world: {} } },
  };
  await strat.beforePlan({ body: bodySetFollow, ctx: null, side: sideAuto, member: 'claude', memberName: 'Claude' });
  strat.afterPlan({
    body: bodySetFollow, ctx: null, side: sideAuto, member: 'claude', memberName: 'Claude', recvAt: clock, accepted: true,
    answer: { decision: 'set', orders: { 3: 'follow' }, goal: { do: 'gather', item: '나무', count: 10 } },
  });
  const origRenSettle = fs.renameSync;
  fs.renameSync = (a, b) => {
    if (String(b).endsWith(STATE_FILE)) throw Object.assign(new Error('settle write busy'), { code: 'EBUSY' });
    return origRenSettle(a, b);
  };
  let bpSettleWriteErr;
  try {
    bpSettleWriteErr = await strat.beforePlan({
      body: {
        world: W, report_id: 14, goal_rev: 3,
        report: { wake: { trigger: 'goal_done' }, timeline: [{ kind: 'my_decision', id: 502, report: 13 }], state: { work: { goal_now: { by: 'me', text: '채집(철 광석)', running: 'gather:IronOre', max_order: null } }, body: { me: { tile: '48,12' } }, world: {} } },
      },
      ctx: null, side: { goal: { known: true, now: { do: 'gather', item: 'IronOre' } } }, member: 'claude', memberName: 'Claude',
    });
  } finally {
    fs.renameSync = origRenSettle;
  }
  // Next beforePlan (without my_decision(13) in timeline!) flushes the cached settlement instead of treating report 13 as dropped_stale!
  const bpConfirmed = await strat.beforePlan({
    body: {
      world: W, report_id: 141, goal_rev: 3,
      report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: { goal_now: { by: 'me', text: '채집(철 광석)', running: 'gather:IronOre', max_order: null } }, body: { me: { tile: '48,12' } }, world: {} } },
    },
    ctx: null, side: { goal: { known: true, now: { do: 'gather', item: 'IronOre' } } }, member: 'claude', memberName: 'Claude',
  });
  ok(bpSettleWriteErr.briefId === 's1' && bpConfirmed.pausedLine.includes('[p1] 탐험(동쪽)'),
    'settleAutoBookmark write failure resilience: preserves briefId on write error and flushes confirmed settlement on next turn');

  // host_goal: (a) if timeline has my_decision showing Surface already switched away from '채집(철 광석)' on report 141, skip stale snapshot!
  const bodyHostGoalSkipped = {
    world: W, report_id: 142, goal_rev: 4,
    report: { wake: { trigger: 'host_goal' }, timeline: [{ kind: 'my_decision', id: 5021, report: 141, decision: 'set', what: 'explore' }], state: { work: { goal_now: { by: 'host', text: '귀환(기지)', max_order: 4 } }, body: { me: { tile: '48,12' } }, world: {} } },
  };
  await strat.beforePlan({ body: bodyHostGoalSkipped, ctx: null, side: { goal: { known: true, now: { do: 'home' } } }, member: 'claude', memberName: 'Claude' });
  strat.afterPlan({ body: bodyHostGoalSkipped, ctx: null, side: { goal: { known: true, now: { do: 'home' } } }, member: 'claude', memberName: 'Claude', recvAt: clock, accepted: true, answer: { decision: 'set', order: 'follow', goal: { do: 'home' } } });
  const stateAfterSelfSwitchedHostGoal = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8'));

  // (b) Re-seed autonomous '채집(철 광석)', then host_goal arrives WITH answer having order:'follow' (and no self-switch in timeline) -> bookmarks '채집(철 광석)'!
  await strat.beforePlan({
    body: {
      world: W, report_id: 143, goal_rev: 5,
      report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: { goal_now: { by: 'me', text: '채집(철 광석)', running: 'gather:IronOre', max_order: null } }, body: { me: { tile: '48,12' } }, world: {} } },
    },
    ctx: null, side: { goal: { known: true, now: { do: 'gather', item: 'IronOre' } } }, member: 'claude', memberName: 'Claude',
  });
  const bodyHostGoalWithFollow = {
    world: W, report_id: 15, goal_rev: 6,
    report: { wake: { trigger: 'host_goal' }, timeline: [], state: { work: { goal_now: { by: 'host', text: '귀환(기지)', max_order: 5 } }, body: { me: { tile: '48,12' } }, world: {} } },
  };
  await strat.beforePlan({ body: bodyHostGoalWithFollow, ctx: null, side: { goal: { known: true, now: { do: 'home' } } }, member: 'claude', memberName: 'Claude' });
  strat.afterPlan({
    body: bodyHostGoalWithFollow, ctx: null, side: { goal: { known: true, now: { do: 'home' } } }, member: 'claude', memberName: 'Claude', recvAt: clock, accepted: true,
    answer: { decision: 'set', order: 'follow', goal: { do: 'home' } },
  });

  // Same-do different-mode farm switch (farm water -> farm harvest) + peer coop accept -> records bookmark!
  const bodyCoop = {
    world: W, report_id: 16, goal_rev: 7,
    report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: { goal_now: { by: 'me', text: '농사(물 주기)', running: 'farm', max_order: null } }, body: { me: { tile: '2,3' } }, world: {} } },
  };
  await strat.beforePlan({ body: bodyCoop, ctx: null, side: { goal: { known: true, now: { do: 'farm', mode: 'water' } } }, member: 'claude', memberName: 'Claude' });
  strat.afterPlan({
    body: bodyCoop, ctx: null, side: { goal: { known: true, now: { do: 'farm', mode: 'water' } } }, member: 'claude', memberName: 'Claude', recvAt: clock, accepted: true,
    answer: { decision: 'set', coop: [{ op: 'accept', id: 'c7' }], goal: { do: 'farm', mode: 'harvest' } },
  });
  const bpSettleCoop = await strat.beforePlan({
    body: { world: W, report_id: 17, goal_rev: 8, report: { wake: { trigger: 'periodic' }, timeline: [{ kind: 'my_decision', id: 503, report: 16 }], state: { work: {}, body: { me: { tile: '2,3' } }, world: {} } } },
    ctx: null, member: 'claude', memberName: 'Claude',
  });
  const stateThree = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8'));
  ok(stateAfterSelfSwitchedHostGoal.paused_work.length === 1
    && stateThree.paused_work.length === 3
    && !('pending_report' in stateThree.paused_work[0])
    && stateThree.paused_work[1].title.includes('철 광석')
    && stateThree.paused_work[2].why === '동료 협동 수락'
    && bpSettleCoop.pausedLine.includes('[p3]'),
    'auto-bookmarks: skips self-switched host_goal snapshot, prioritizes host_goal+order:follow over chat branch, and distinguishes farm mode changes',
    JSON.stringify(stateThree.paused_work));

  // Concurrency guard (updated_seq > snapshotPausedSeq on BOTH drop AND pause) + connected memo status tags + 4-manual-slot cap in both Surface and Deep-Thought + recovery stripping
  let releaseMid;
  const midGate = new Promise((r) => { releaseMid = r; });
  let hitMid = null;
  const midReached = new Promise((r) => { hitMid = r; });
  const stratConc = createStrategy({
    root: aiRoot, logsDir, home: T,
    cfg: { aiPlayers: aiRoot, upperStrategy: { on: true, members: ['claude'] } },
    table: makeTable({}), game, itemNames,
    now: () => clock,
    llmCall: async (o) => {
      seenStratTurns.push(o.turn);
      hitMid?.();
      await midGate;
      // Tries to overwrite/drop p1 (which Surface updates mid-flight!) while pausing manual p2..p4 linked to m1 and superseding m1->m2
      return {
        ok: true,
        text: JSON.stringify({
          keep_goal: true,
          memos: [{ situation: '광맥', text: '동쪽 철 광맥 채굴 절반 진행', links: ['tile:48,12'], supersedes: 'm1' }],
          paused_work: [
            { do: 'pause', id: 'p1', title: '탐험(동쪽)', progress: '구버전 진행 1/20' },
            { do: 'pause', id: 'p2', title: '수동 보류 2', based_on: ['m1'] },
            { do: 'pause', id: 'p3', title: '수동 보류 3' },
            { do: 'pause', id: 'p4', title: '수동 보류 4' },
          ],
        }),
        ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'pw-2', usage: { input: 950, output: 60 },
      };
    },
  });

  const concPromise = stratConc.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 18, recvAt: clock + 60_000, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });
  await midReached;

  // While Deep-Thought is in-flight, Surface updates p1 ('탐험(동쪽)') with fresh progress 19/20 (updated_seq bumps past snapshotPausedSeq!)
  const bodyMidUpdate = {
    world: W, report_id: 19, goal_rev: 9,
    report: { wake: { trigger: 'host_said' }, timeline: [], state: { work: { ...autoWorkState, step: { acquired: 19, count: 20 }, host_orders: [{ id: 9, active: true, state: '받음', text: '잠깐 이리 와' }] }, body: { me: { tile: '55,10' } }, world: {} } },
  };
  await stratConc.beforePlan({ body: bodyMidUpdate, ctx: null, side: sideAuto, member: 'claude', memberName: 'Claude' });
  stratConc.afterPlan({
    body: bodyMidUpdate, ctx: null, side: sideAuto, member: 'claude', memberName: 'Claude', recvAt: clock + 61_000, accepted: true,
    answer: { decision: 'set', order: 'follow', goal: { do: 'follow', where: 'host' } },
  });
  await stratConc.beforePlan({
    body: { world: W, report_id: 20, goal_rev: 10, report: { wake: { trigger: 'periodic' }, timeline: [{ kind: 'my_decision', id: 504, report: 19 }], state: { work: {}, body: { me: { tile: '55,10' } }, world: {} } } },
    ctx: null, member: 'claude', memberName: 'Claude',
  });

  releaseMid();
  const rConc = await concPromise;
  const stateAfterConc = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8'));
  const p1Survived = stateAfterConc.paused_work.find((x) => x.id === 'p1');

  // Next Deep-Thought turn sees [보류해 둔 내 일] with (연결 메모 m1→m2 변경됨), converts p1 to manual (4 manual slots full), AND tries to add a 5th manual item without dropping -> 4 existing manual items are protected!
  clock += 120_000;
  const promptBeforeManualFullIdx = seenStratTurns.length;
  stratReply = () => ({
    paused_work: [
      { do: 'pause', id: 'p1', title: '수동 보류 1' },
      { do: 'pause', title: '초과 수동 보류 5' },
    ],
  });
  const rManual4 = await strat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 21, recvAt: clock, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });
  const promptWithPausedTag = seenStratTurns[promptBeforeManualFullIdx];

  // Attempt Surface auto-bookmark when all 4 slots are manual (!item.auto) -> all 4 manual slots remain untouched!
  const bodyManualGuard = {
    world: W, report_id: 22, goal_rev: 11,
    report: { wake: { trigger: 'host_said' }, timeline: [], state: { work: { goal_now: { by: 'me', text: '채집(구리 광석)', running: 'gather', max_order: null }, host_orders: [{ id: 10, active: true, state: '받음', text: '도와줘' }] }, body: { me: { tile: '1,1' } }, world: {} } },
  };
  await strat.beforePlan({ body: bodyManualGuard, ctx: null, side: { goal: { known: true, now: { do: 'gather' } } }, member: 'claude', memberName: 'Claude' });
  strat.afterPlan({
    body: bodyManualGuard, ctx: null, side: { goal: { known: true, now: { do: 'gather' } } }, member: 'claude', memberName: 'Claude', recvAt: clock, accepted: true,
    answer: { decision: 'set', order: 'follow', goal: { do: 'follow', where: 'host' } },
  });
  const stateManualProtected = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE), 'utf8'));

  // Resume/drop all 4 slots, then force session recovery -> next turn has 0 chars of [보류해 둔 내 일] even in recovery prefix, and pausedLine === ''
  clock += 120_000;
  stratReply = () => ({
    paused_work: [
      { do: 'resume', id: 'p1' },
      { do: 'drop', id: 'p2' },
      { do: 'drop', id: 'p3' },
      { do: 'drop', id: 'p4' },
    ],
  });
  await strat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 23, recvAt: clock, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });
  const sessToRecover = JSON.parse(fs.readFileSync(path.join(mDir, STATE_FILE).replace(STATE_FILE, SESSION_FILE), 'utf8'));
  sessToRecover.force_fresh_next = true;
  fs.writeFileSync(path.join(mDir, SESSION_FILE), `${JSON.stringify(sessToRecover, null, 1)}\n`);

  const emptyPromptIdx = seenStratTurns.length;
  stratReply = () => ({ keep_goal: true });
  await strat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: aiRoot, world: W, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 24, recvAt: clock + 60_000, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });
  const bpEmpty = await strat.beforePlan({
    body: { world: W, report_id: 25, report: { wake: { trigger: 'periodic' }, state: { work: {}, body: { me: { tile: '0,0' } }, world: {} } } },
    ctx: null, member: 'claude', memberName: 'Claude',
  });

  ok(rConc.ok && Boolean(p1Survived) && p1Survived.progress.includes('19/20')
    && promptWithPausedTag.includes('[보류해 둔 내 일] (4칸 중 4칸)')
    && promptWithPausedTag.includes('(연결 메모 m1→m2 변경됨)')
    && rManual4.ok && stateManualProtected.paused_work.length === 4
    && stateManualProtected.paused_work.every((x) => x.auto === false && !x.title.includes('초과'))
    && seenStratTurns[emptyPromptIdx].includes('[세션 복원 기준점]')
    && !seenStratTurns[emptyPromptIdx].includes('[보류해 둔 내 일]') && bpEmpty.pausedLine === '',
    'concurrency, manual 4-slot cap & recovery cleanup: updated_seq > snapshotPausedSeq protects fresh p1 from stale pause overwrite, 4 manual slots block overflow in both layers, and recovery strips emptied notebook',
    JSON.stringify({ p1Survived, manualTitles: stateManualProtected.paused_work.map((x) => x.title), emptyPausedLine: bpEmpty.pausedLine }));
}

// ---- action_rules: parse cap/dedup/standalone guard, sameGoal inherit/rev bump/clear, recovery prefix, legacy state compat, render order
{
  const longRule = `출발 전 본 기지 상자에 암석 피부 물약과 수호자의 물약이 있으면 각각 2개씩 take하고 이미 외출 중이면 ${'가방 여유와 체력을 살피며 안전하게 복귀해 준비한다 '.repeat(6).trim()}`;
  const parsedFull = parseStrategyJson(JSON.stringify({
    goal: '보스 준비',
    action_rules: [
      `  ${longRule}  `,
      longRule.toLowerCase(),
      null,
      123,
      '   ',
      '보스 구역 진입 직전 가방의 암석 피부 물약을 use',
      '교전 중 체력 150 미만이면 안전지대로 goto 또는 home',
      '네 번째 항목은 제외됨',
    ],
  }));
  ok(parsedFull && parsedFull.hasExplicitActionRules
    && parsedFull.action_rules.length === 3
    && parsedFull.action_rules[0] === longRule && longRule.length > 180
    && !parsedFull.action_rules.some((r) => r.includes('네 번째')),
    'parseStrategyJson: deduplicates, drops non-strings/blanks, caps action_rules at 3 without arbitrary char truncation');

  const standaloneRules = parseStrategyJson(JSON.stringify({ action_rules: ['체력 150 미만이면 home'] }));
  ok(standaloneRules === null, 'parseStrategyJson: standalone action_rules without keep_goal or strategy fields returns null');

  const keepWithRules = parseStrategyJson(JSON.stringify({ keep_goal: true, action_rules: ['체력 150 미만이면 home'] }));
  ok(keepWithRules && keepWithRules.keepGoal && keepWithRules.hasExplicitActionRules && keepWithRules.action_rules.length === 1,
    'parseStrategyJson: keep_goal:true with action_rules parses cleanly');

  const recText = buildRecoveryPrefix({
    history: [{ id: 's3', goal: '보스 공략 준비', done_when: '물약 확보', action_rules: ['출발 전 암석 피부 물약 2개 take', '체력 150 미만 시 home'] }],
    latestBrief: null,
    prevTurns: [],
  });
  ok(recText.includes('- 직전 행동 조건(s3): 출발 전 암석 피부 물약 2개 take / 체력 150 미만 시 home'),
    'buildRecoveryPrefix includes active action_rules line', recText);

  const renderedFull = renderStrategyBlock({
    id: 's4', goal: '보스 공략', action_rules: ['규칙 A', '규칙 B'], cautions: ['유의 1', '유의 2'],
  });
  const renderedCompact = renderStrategyCompactBlock({
    id: 's4', rev: 3, goal: '보스 공략', done_when: '보스 처치', action_rules: ['규칙 A', '규칙 B'], cautions: ['유의 1', '유의 2'],
  });
  ok(renderedFull.indexOf('- 지금 적용할 행동 조건:') < renderedFull.indexOf('- 지금 방향:')
    && renderedFull.includes('  · 규칙 A\n  · 규칙 B')
    && renderedFull.includes('- 경험 유의점:\n  · 유의 1\n  · 유의 2')
    && renderedCompact.indexOf('- 지금 적용할 행동 조건:') < renderedCompact.indexOf('- 지금 방향:')
    && renderedCompact.includes('  · 규칙 A\n  · 규칙 B')
    && renderedCompact.includes('- 경험 유의점:\n  · 유의 1\n  · 유의 2'),
    'renderStrategyBlock and renderStrategyCompactBlock place action_rules bullets first and render cautions as bullets');

  // Legacy strategy-state.json (without action_rules key) loads cleanly; sameGoal inherits, updates brief_rev on change, clears on []
  const arRoot = path.join(T, 'action-rules-e2e');
  const arLogs = path.join(T, 'action-rules-logs');
  const arHome = path.join(T, 'action-rules-home');
  const arWorld = 'd'.repeat(32);
  const arDir = path.join(arRoot, arWorld, 'claude');
  fs.mkdirSync(arDir, { recursive: true });
  fs.writeFileSync(path.join(arDir, STATE_FILE), JSON.stringify({
    v: 1, rev: 1,
    latest_brief: { id: 's1', rev: 1, brief_rev: 1, at_utc: '2026-12-28T00:00:00Z', at_ms: 1000, at_text: '12/28 00:00', turns_kept: 1, roadmap: ['북쪽 (31,444) 정찰'], goal: '북쪽 보스 준비', why: '준비', done_when: '완료', cautions: ['기존 유의'], free: '' },
  }));
  let arReply = () => ({ keep_goal: true });
  const arStrat = createStrategy({
    root: arRoot, logsDir: arLogs, home: arHome, game, itemNames,
    cfg: { upperStrategy: { on: true, members: ['claude'] } },
    table: makeTable({}),
    llmCall: async (o) => ({ ok: true, text: JSON.stringify(arReply()), ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'ar-1', usage: { input: 500, output: 50 } }),
    now: () => 2000,
  });

  // Legacy load beforePlan works with empty action_rules and populates compactBlock & brief meta (goal + roadmap only)
  const bpLegacy = await arStrat.beforePlan({
    body: { world: arWorld, report_id: 1, report: { wake: { trigger: 'periodic' }, state: { work: {}, body: { me: { tile: '0,0' } }, world: {} } } },
    ctx: null, member: 'claude', memberName: 'Claude',
  });
  ok(bpLegacy.active && bpLegacy.compactBlock.includes('심층 생각 요약 (s1:r1):')
    && bpLegacy.brief?.goal === '북쪽 보스 준비' && bpLegacy.brief?.roadmap?.[0] === '북쪽 (31,444) 정찰'
    && !('action_rules' in bpLegacy.brief),
    'legacy state without action_rules loads cleanly and beforePlan exposes compactBlock + goal/roadmap brief meta');

  // Set action_rules with keep_goal: true -> brief_rev bumps to 2
  arReply = () => ({ keep_goal: true, action_rules: ['출발 전 암석 피부 물약 2개 take', '교전 중 체력 150 미만 시 home'] });
  await arStrat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: arRoot, world: arWorld, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 2, recvAt: 3000, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });
  const stAfterSet = JSON.parse(fs.readFileSync(path.join(arDir, STATE_FILE), 'utf8'));

  // keep_goal: true omitting action_rules -> inherits previous and keeps brief_rev unchanged!
  arReply = () => ({ keep_goal: true });
  await arStrat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: arRoot, world: arWorld, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 3, recvAt: 4000, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });
  const stAfterInherit = JSON.parse(fs.readFileSync(path.join(arDir, STATE_FILE), 'utf8'));

  // keep_goal: true with explicit action_rules: [] -> clears and bumps brief_rev!
  arReply = () => ({ keep_goal: true, action_rules: [] });
  await arStrat.runOnce(freezeStrategyInput({
    ctx: null, game, itemNames, root: arRoot, world: arWorld, member: 'claude', memberName: 'Claude',
    report: { state: { body: { me: { tile: '0,0' } } } }, reportId: 4, recvAt: 5000, reasons: ['periodic'],
  }), { sync: false, allowLookup: false });
  const stAfterClear = JSON.parse(fs.readFileSync(path.join(arDir, STATE_FILE), 'utf8'));

  ok(stAfterSet.latest_brief.brief_rev === 2 && stAfterSet.latest_brief.action_rules.length === 2
    && stAfterInherit.latest_brief.brief_rev === 2 && stAfterInherit.latest_brief.action_rules.length === 2
    && stAfterClear.latest_brief.brief_rev === 4 && stAfterClear.latest_brief.action_rules.length === 0,
    'sameGoal action_rules lifecycle: updates brief_rev on change, inherits with invariant brief_rev when omitted, clears on explicit []',
    JSON.stringify({ set: stAfterSet.latest_brief, inh: stAfterInherit.latest_brief, clr: stAfterClear.latest_brief }));
}

console.log(fails ? `${fails}/${checks} FAILED` : `STRATEGY: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
