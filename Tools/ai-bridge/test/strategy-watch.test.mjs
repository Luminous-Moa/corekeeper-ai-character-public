// strategy-watch.test.mjs — tests for Opus memo recall-conditions (`watch`), 0-token on-demand `lookup`,
// stock item-level diffing in `strategy.mjs`, 6m / 180k defaults, `stalled_streak` trigger, and `/v1/plan` same-session re-ask.
import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { findGame } from '../memstore.mjs';
import { createItemNames } from '../item-names.mjs';
import { makeTable } from '../llm/table.mjs';
import { createLasting } from '../lasting.mjs';
import { createStrategy, formatStateDelta, extractSnapshot } from '../strategy.mjs';
import { createSurfaceMultiturn } from '../surface-multiturn.mjs';
import { createPlan } from '../plan.mjs';
import {
  parseRawWatch, normalizeMemoWatch, isWatchActive, isWatchDropped, formatWatchTag, formatWatchRemaining, watchDedupKey,
  extractAnswerStepTargets, matchWatchMemos, buildWatchFollowUp, createStrategyWatch, isMemoCooledDown, WATCH_UNCHANGED_COOLDOWN_PLAY_SEC,
} from '../strategy-watch.mjs';
import { PENDING_FILE, mergeWatchEventBucket } from '../strategy-store.mjs';

const foundKg = findGame();
const { game } = foundKg.game ? foundKg : findGame('C:/Dev/CoreKeeperModSDK/Tools/knowledge/data');
const itemNames = createItemNames(game);

function makeReport(reportId, {
  trigger = 'periodic', goalRev = 1, tile = '0,0', places = [], timeline = [], stockLines = [],
} = {}) {
  return {
    wake: { trigger },
    timeline,
    state: {
      work: { goal_now: { text: '없음', by: 'none' }, host_orders: [] },
      body: {
        me: { hp: '192/192', hunger: 75, tile, core_dist: 2, gear: 'BattleAxe 무기 피해 191' },
        inventory_actions: { equipment: 'head=IronHelm', bag_slots: [] },
      },
      world: {
        places,
        can_do: { hunt: ['boss:BossLarva@-50,182'], gather: ['Mushroom', 'CopperOre'], craft: [], smelt: [] },
        team: { base: stockLines, members: [] },
        host: { in_world: true, distance: 4, name: 'Luminous' },
      },
    },
  };
}

test('Opus state delta diffs chest summary lines at item level instead of resending all 150 items', () => {
  const baseItems = Array.from({ length: 40 }, (_, i) => `Item${i} ${10 + i}`).join('·');
  const prevSnap = extractSnapshot(makeReport(1, {
    stockLines: [
      '본 기지 상자 23개: 414칸 중 327칸 참(79%) · 빈칸 87',
      `공용 상자 23개(1초 전 읽음) · 남은 칸 87: 본 기지 상자 합(상자 23개) Mushroom 326·ScrapPart 40·${baseItems}`,
    ],
  }));
  const currSnap = extractSnapshot(makeReport(2, {
    stockLines: [
      '본 기지 상자 23개: 414칸 중 327칸 참(79%) · 빈칸 87',
      `공용 상자 23개(5초 전 읽음) · 남은 칸 87: 본 기지 상자 합(상자 23개) Mushroom 320·RingOfStone 2·${baseItems}`,
    ],
  }));
  const delta = formatStateDelta(currSnap, prevSnap);
  assert.match(delta, /Mushroom: 326 → 320 \(-6\)/);
  assert.match(delta, /RingOfStone: 0 → 2/);
  assert.match(delta, /ScrapPart: 40 → 0/);
  assert.ok(!delta.includes('Item25 35'), 'unchanged chest items must not be re-emitted');
});

test('watch lifecycle: unbounded count, goal scope, ttl expiry, and spoiler target guard', () => {
  assert.ok(game, 'game knowledge graph available');
  const openBoss = game.byName.get('BossLarva');
  const openMush = game.byName.get('Mushroom');
  const unseenBoss = game.byName.get('HydraBossDesert') || 'o:999999';
  const allowed = new Set([openBoss, openMush].filter(Boolean));

  const linkFn = (arr) => arr.map((x) => {
    if (x === 'BossLarva') return openBoss;
    if (x === 'Mushroom') return openMush;
    if (x === 'tile:-128,80') return 'cell:-8,5';
    return null;
  }).filter((k) => k && (k.startsWith('cell:') || allowed.has(k)));

  // Spoiler explicit target drops cleanly rather than falling back to broad memo links
  const spoilerRaw = parseRawWatch({ do: ['hunt'], targets: ['HydraBossDesert'], scope: 'always' });
  const spoilerNorm = normalizeMemoWatch(spoilerRaw, linkFn, {}, { goalId: 's1', playSec: 100 });
  assert.equal(spoilerNorm, null);

  // Empty targets ([]) and omitted targets stay target-unrestricted without inheriting memo links
  const emptyTargetsNorm = normalizeMemoWatch(
    parseRawWatch({ do: ['hunt', 'explore'], targets: [], note: '출발 전 회복 음식 확인', scope: 'always' }),
    linkFn, {}, { goalId: 's1', playSec: 100 },
  );
  assert.deepEqual(emptyTargetsNorm, { do: ['hunt', 'explore'], note: '출발 전 회복 음식 확인', scope: 'always' });
  assert.equal('keys' in emptyTargetsNorm, false, 'targets:[] must stay keyless');

  const omittedTargetsNorm = normalizeMemoWatch(
    parseRawWatch({ do: ['explore'], scope: 'always' }),
    linkFn, {}, { goalId: 's1', playSec: 100 },
  );
  assert.deepEqual(omittedTargetsNorm, { do: ['explore'], scope: 'always' });
  assert.equal('keys' in omittedTargetsNorm, false, 'omitted targets must stay keyless');

  // Action-only watch (no keys) matches hunt/explore for any target, and does not match gather
  const broadMemo = { id: 'mBroad', text: '보스·탐험 전 물약 확인', links: [openMush], watch: emptyTargetsNorm };
  const huntAnySteps = extractAnswerStepTargets({ decision: 'set', goal: { do: 'hunt', item: 'BossLarva' } }, { game });
  const exploreAnySteps = extractAnswerStepTargets({ decision: 'set', goal: { do: 'explore', where: 'tile:320,320' } }, { game });
  const gatherAnySteps = extractAnswerStepTargets({ decision: 'set', goal: { do: 'gather', item: 'Mushroom', count: 5 } }, { game });
  assert.deepEqual(matchWatchMemos([broadMemo], huntAnySteps).map((m) => m.id), ['mBroad']);
  assert.deepEqual(matchWatchMemos([broadMemo], exploreAnySteps).map((m) => m.id), ['mBroad']);
  assert.deepEqual(matchWatchMemos([broadMemo], gatherAnySteps), []);

  // isWatchDropped / isWatchActive / formatWatchRemaining / formatWatchTag lifecycle formatting
  const droppedBroad = { ...broadMemo, watch_dropped_at_rev: 4 };
  assert.equal(isWatchDropped(broadMemo), false);
  assert.equal(isWatchDropped(droppedBroad), true);
  assert.equal(isWatchActive(droppedBroad, { currentGoalId: 's2', playSec: 500 }), false);
  assert.equal(formatWatchRemaining(broadMemo.watch, { dropped: true, playSec: 500 }), '알람 해제됨');
  assert.equal(formatWatchRemaining(broadMemo.watch, { playSec: 500 }), '무기한');
  assert.equal(formatWatchRemaining({ scope: 'always', expires_play_sec: 1000 }, { playSec: 400 }), '남은 10분');
  assert.equal(formatWatchRemaining({ scope: 'always', expires_play_sec: 7600 }, { playSec: 400 }), '남은 2시간');
  assert.equal(formatWatchRemaining({ scope: 'always', expires_play_sec: 9400 }, { playSec: 400 }), '남은 2시간 30분');
  assert.equal(formatWatchRemaining({ scope: 'always', expires_play_sec: 400 }, { playSec: 400 }), '시한 지남');
  assert.equal(formatWatchRemaining({ scope: 'always', expires_play_sec: 900 }, { playSec: null }), '시한 있음');
  assert.equal(formatWatchRemaining({ scope: 'goal', goal_id: 's1' }, { currentGoalId: 's2', playSec: 500 }), '목표 만료');
  assert.equal(formatWatchRemaining({ scope: 'goal', goal_id: 's1' }, { currentGoalId: 's1', playSec: 500 }), '');
  assert.equal(formatWatchRemaining({ scope: 'goal', goal_id: 's1' }, { currentGoalId: null, playSec: 500 }), '');

  const droppedTag = formatWatchTag({ do: ['hunt'], keys: [openBoss], expires_play_sec: 5000, note: '확인' }, (k) => k, { dropped: true, playSec: 100 });
  assert.match(droppedTag, /^알람 해제됨 \| 행동:hunt \|/);
  assert.ok(!droppedTag.includes('남은') && !droppedTag.includes('시한'), 'dropped watch tag omits remaining time slot');
  const activeGoalTag = formatWatchTag({ do: ['hunt'], scope: 'goal', goal_id: 's1', note: '확인' }, (k) => k, { active: true, playSec: 100, currentGoalId: 's1' });
  assert.ok(activeGoalTag.includes('s1 동안') && !activeGoalTag.includes('무기한') && !activeGoalTag.includes('목표 만료'));

  // watchDedupKey: ignores 1s elapsed expires_play_sec drift, distinguishes ttl_min changes, handles undefined arrays & ordering
  const kTtl60a = watchDedupKey({ do: ['goto', 'hunt'], keys: ['o:2', 'o:1'], note: 'n', scope: 'always', expires_play_sec: 4600 }, 1000);
  const kTtl60b = watchDedupKey({ do: ['hunt', 'goto'], keys: ['o:1', 'o:2'], note: 'n', scope: 'always', expires_play_sec: 4961 }, 1360);
  const kTtl2880 = watchDedupKey({ do: ['hunt', 'goto'], keys: ['o:1', 'o:2'], note: 'n', scope: 'always', expires_play_sec: 174160 }, 1360);
  assert.equal(kTtl60a, kTtl60b, 'watchDedupKey ignores elapsed playSec drift and array order');
  assert.notEqual(kTtl60a, kTtl2880, 'watchDedupKey distinguishes ttl_min 60 vs 2880');
  assert.notEqual(
    watchDedupKey({ do: ['hunt'], scope: 'goal', goal_id: 's1' }, 0),
    watchDedupKey({ do: ['hunt'], scope: 'goal', goal_id: 's2' }, 0),
    'watchDedupKey distinguishes goal_id',
  );
  assert.notEqual(
    watchDedupKey({ do: ['hunt'], scope: 'always' }, 0),
    watchDedupKey({ do: ['hunt'], scope: 'goal', goal_id: 's1' }, 0),
    'watchDedupKey distinguishes scope',
  );
  assert.equal(watchDedupKey(null), null);
  assert.doesNotThrow(() => watchDedupKey({ note: 'only-note', scope: 'always' }, 0));

  // buildWatchFollowUp: active goal-scoped watch never mislabels 목표 만료 or 무기한
  const goalFollow = buildWatchFollowUp(
    { decision: 'set', goal: { do: 'hunt', item: 'BossLarva' } },
    [{ id: 'mGoal', situation: '보스', text: '보스전 전 물약 확인', watch: { do: ['hunt'], scope: 'goal', goal_id: 's1', note: '물약' } }],
    7,
    { playSec: 500, currentGoalId: 's1' },
  );
  assert.match(goalFollow, /s1 동안/);
  assert.ok(!goalFollow.includes('목표 만료') && !goalFollow.includes('무기한'), 'active goal watch follow-up omits 목표 만료/무기한');

  // Create 25 watches (verifying no 20-slot cap) + goal-scoped + ttl-scoped watches
  const memos = [];
  for (let i = 1; i <= 25; i++) {
    memos.push({
      id: `m${i}`,
      text: `구역 주의 ${i}`,
      links: [`cell:${i},0`],
      watch: { do: ['gather'], keys: [`cell:${i},0`], scope: 'always' },
    });
  }
  memos.push({
    id: 'm26',
    text: '이번 목표 동안만 보스 보류',
    links: [openBoss],
    watch: normalizeMemoWatch(parseRawWatch({ do: ['hunt'], targets: ['BossLarva'], scope: 'goal' }), linkFn, {}, { goalId: 's1', playSec: 100 }),
  });
  memos.push({
    id: 'm27',
    text: '잠깐 위험 구역',
    links: ['cell:-8,5'],
    watch: normalizeMemoWatch(parseRawWatch({ do: ['explore'], targets: ['tile:-128,80'], ttl_min: 5 }), linkFn, {}, { goalId: 's1', playSec: 100 }),
  });

  assert.equal(isWatchActive(memos[24], { currentGoalId: 's2', playSec: 9999 }), true, '25th watch active without cap');
  assert.equal(isWatchActive(memos[25], { currentGoalId: 's1', playSec: 200 }), true, 'goal watch active on s1');
  assert.equal(isWatchActive(memos[25], { currentGoalId: 's2', playSec: 200 }), false, 'goal watch expires on s2');
  assert.equal(isWatchActive(memos[26], { currentGoalId: 's1', playSec: 350 }), true, 'ttl watch active before 400s');
  assert.equal(isWatchActive(memos[26], { currentGoalId: 's1', playSec: 401 }), false, 'ttl watch expires after 400s');

  const steps = extractAnswerStepTargets(
    { decision: 'set', plan: [{ do: 'gather', item: 'Mushroom', where: 'tile:384,5' }, { do: 'hunt', item: 'BossLarva' }] },
    { game },
  );
  // tile:384,5 -> cell:24,0 (matches m24) and hunt BossLarva (matches m26 on s1)
  const hitS1 = matchWatchMemos(memos, steps, { currentGoalId: 's1', playSec: 200 });
  assert.deepEqual(hitS1.map((m) => m.id), ['m24', 'm26']);
  const hitS2 = matchWatchMemos(memos, steps, { currentGoalId: 's2', playSec: 200 });
  assert.deepEqual(hitS2.map((m) => m.id), ['m24']);
});

test('E2E 2-tier multiturn: 0-token memo prompt, lookup("memos"), stalled_streak trigger, and watch followUp with first-say discard & session rotation reset', async () => {
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'ck-watch-'));
  const W = 'd'.repeat(32);
  const aiRoot = path.join(T, 'AIPlayers');
  const logsDir = path.join(T, 'logs');
  fs.mkdirSync(path.join(aiRoot, W, 'claude'), { recursive: true });
  fs.mkdirSync(logsDir, { recursive: true });
  fs.writeFileSync(path.join(logsDir, 'upper-strategy.on'), '');
  fs.writeFileSync(path.join(logsDir, 'surface-multiturn.on'), '');

  // Real memory.json uses oreId/oreXY for ores and GiantMushroom in findId/findXY, plus events.jsonl `area` for cell->biome!
  const giantMushKey = game.byName.get('GiantMushroom') || game.byName.get('Mushroom');
  const giantMushId = Number(String(giantMushKey).slice(2));
  const copperId = Number(String(game.byName.get('CopperOre')).slice(2));
  fs.writeFileSync(path.join(aiRoot, W, 'claude', 'memory.json'), JSON.stringify({
    findId: [giantMushId], findXY: [-125, 82], findWH: [1, 1], findFirst: [10], findSeen: [50],
    oreId: [copperId], oreXY: [-40, 12], oreSeen: [60],
  }));
  fs.writeFileSync(path.join(aiRoot, W, 'claude', 'events.jsonl'), [
    JSON.stringify({ id: 1, sess: 'j1', t: 1700000000, play: 100, world: W, char: 'claude', kind: 'act', ents: [`o:${giantMushId}`, 'cell:-8,5', 'area:Nature'], src: 'game', d: { tile: [-125, 82] } }),
    JSON.stringify({ id: 2, sess: 'j1', t: 1700000010, play: 110, world: W, char: 'claude', kind: 'act', ents: [`o:${copperId}`, 'cell:-3,0', 'area:Stone'], src: 'game', d: { tile: [-40, 12] } }),
  ].join('\n') + '\n');
  fs.writeFileSync(path.join(aiRoot, W, 'claude', 'exp_state.json'), JSON.stringify({ play: 200, hostName: 'Luminous' }));
  fs.writeFileSync(path.join(aiRoot, W, 'claude', 'known.json'), JSON.stringify({ seenId: [3003, giantMushId, copperId], heldId: [giantMushId, copperId] }));

  let fakeClock = Date.now();
  const opusTurns = [];
  let opusQueue = [
    // Initial sync s1: saves a watch memo protecting the mushroom forest at (-125, 82) [cell:-8,5] and BossLarva hunt
    () => ({
      roadmap: ['기지 정비'],
      goal: '기지에서 농사와 장비를 챙긴다',
      why: '화력 준비',
      done_when: '준비 완료',
      cautions: ['준비 전 보스 도전 보류'],
      free: '',
      memos: [
        {
          situation: '호스트약속',
          text: '호스트가 (-125,82) 거대 버섯 숲은 풍경이 예쁘니 그대로 두자고 말했다.',
          links: ['GiantMushroom', 'tile:-125,82', 'p:Luminous', 'e:1'],
          watch: { do: ['gather', 'explore'], targets: ['tile:-125,82'], note: '그 구역을 피할지(avoid) 살핀다', scope: 'always' },
        },
        {
          situation: '보스',
          text: '수리만으로는 화력이 오르지 않으니 반지·요리를 챙긴 뒤 도전한다.',
          links: ['BossLarva'],
          watch: { do: ['hunt'], targets: ['BossLarva'], note: '무기 강화나 요리를 챙겼는지 확인', scope: 'goal' },
        },
      ],
    }),
  ];

  const cfg = {
    aiPlayers: aiRoot, recall: true,
    prefetchTtlMin: 30, memSqlRead: 'off',
    upperStrategy: { on: true, members: ['claude'] }, // uses new defaults: 6m & 180k
  };
  const MEMBERS = { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } };
  const table = makeTable({});
  const lasting = createLasting({ root: aiRoot, logsDir, names: { claude: 'Claude' }, now: () => fakeClock });

  const strategy = createStrategy({
    root: aiRoot, logsDir, home: T, cfg, table, game, itemNames,
    now: () => fakeClock,
    llmCall: async (o) => {
      opusTurns.push(o.turn);
      const fn = opusQueue.shift() || (() => ({ keep_goal: true, goal: '기지에서 농사와 장비를 챙긴다' }));
      const ans = fn(o.turn);
      return {
        ok: true, text: JSON.stringify(ans), ms: 100, model: o.model, effort: o.effort, way: o.way,
        session_id: o.session?.resumeId || 'opus-sess-1',
        usage: { input: 10000, cached: 5000, cache_write: 5000, output: 300, cost_usd: 0.07 },
        error: null, detail: '', detail_raw: '',
      };
    },
  });

  const surface = createSurfaceMultiturn({ root: aiRoot, logsDir, home: T, cfg, table, itemNames, now: () => fakeClock });
  const sonnetCalls = [];
  let sonnetQueue = [];
  const planLogs = [];

  const plan = createPlan({
    MEMBERS, cfg, game, briefFor: () => '너는 Claude다.',
    busy: new Set(),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
    log: (e) => planLogs.push(e),
    recallLog: () => {},
    lasting,
    strategy,
    surface,
    call: async (_member, _sys, turn, _sec, opts) => {
      sonnetCalls.push({ turn, resumeId: opts?.session?.resumeId || '' });
      const fn = sonnetQueue.shift();
      const ans = fn(turn);
      return {
        ok: true, text: JSON.stringify(ans), ms: 100, model: 'claude-sonnet-5-5',
        session_id: opts?.session?.resumeId || `surf-sess-${sonnetCalls.length}`,
        usage: { input: 12000, cached: opts?.session?.resumeId ? 10000 : 0, cache_write: 2000, output: 100, cost_usd: 0.02 },
      };
    },
  });

  // Turn 1 (auto_on): zero sync wait for Surface, background Opus runs s1 -> no [기억 목차] or [연상된 기억] in Opus prompt!
  sonnetQueue.push(() => ({ decision: 'set', for: { report: 1, goal_rev: 1 }, goal: { do: 'home' }, say: '기지로 갈게!' }));
  const r1 = await plan({ member: 'claude', world: W, report_id: 1, goal_rev: 1, report: makeReport(1, { trigger: 'auto_on' }) }, fakeClock);
  assert.equal(r1.status, 200);
  await new Promise((r) => setTimeout(r, 60));
  assert.ok(!opusTurns[0].includes('[기억 목차]'), 'Opus turn has zero-token memo index');
  assert.ok(!opusTurns[0].includes('[연상된 기억]'), 'Opus turn has zero-token auto-recall');

  // Turn 2: From base (0,0), Sonnet picks `gather GiantMushroom` (no explicit tile!) with say "버섯 다 캐 올게!".
  // Watch m1 detects known GiantMushroom cell (-8,5) in spatial memory, re-asks once in same session, discards first say!
  fakeClock += 20_000;
  sonnetQueue.push(
    () => ({ decision: 'set', for: { report: 2, goal_rev: 2 }, goal: { do: 'gather', item: 'GiantMushroom', count: 2 }, say: '버섯 다 캐 올게!' }),
    (followUpTurn) => {
      assert.match(followUpTurn, /풍경이 예쁘니 그대로 두자/);
      return {
        decision: 'set',
        for: { report: 2, goal_rev: 2 },
        goal: { do: 'farm' },
        avoid: [{ at: 'tile:-125,82', r: 16, why: '호스트가 아끼는 버섯 숲' }],
        say: '아 맞다, 버섯 숲은 아껴 두기로 했지! 대신 기지 밭을 돌볼게.',
      };
    },
  );
  const r2 = await plan({ member: 'claude', world: W, report_id: 2, goal_rev: 2, report: makeReport(2, { trigger: 'goal_done' }) }, fakeClock);
  assert.equal(r2.out.answer.goal.do, 'farm');
  assert.equal(r2.out.answer.say, '아 맞다, 버섯 숲은 아껴 두기로 했지! 대신 기지 밭을 돌볼게.');
  assert.deepEqual(planLogs.at(-1).strategy_watch.matched, ['m1']);
  assert.equal(planLogs.at(-1).strategy_watch.reasked, true);
  assert.equal(planLogs.at(-1).strategy_watch.say_discarded, true);

  // Turn 3 (same surface session): if Sonnet chooses `gather GiantMushroom` again, m1 does NOT nag a second time in the same session!
  fakeClock += 20_000;
  sonnetQueue.push(() => ({ decision: 'set', for: { report: 3, goal_rev: 3 }, goal: { do: 'gather', item: 'GiantMushroom', count: 1 }, say: '다른 쪽만 볼게!' }));
  const r3 = await plan({ member: 'claude', world: W, report_id: 3, goal_rev: 3, report: makeReport(3, { trigger: 'goal_done' }) }, fakeClock);
  assert.equal(r3.out.answer.goal.do, 'gather');
  assert.equal(planLogs.at(-1).strategy_watch, undefined, 'already asked in this surface session -> no duplicate reask');

  // Turn 4 & Turn 5: two consecutive `goal_stalled` triggers immediately wake Opus (`stalled_streak`) even before 6m periodic!
  // Opus uses `lookup: ["memos"]` on round 1, then switches goal to s2 (`strategy_goal_changed` rotates Sonnet session!).
  let lookupResultSeen = '';
  opusQueue.push(
    () => ({ lookup: ['memos'] }),
    (turn2) => {
      lookupResultSeen = turn2;
      return {
        keep_goal: false,
        roadmap: ['광석 채굴'],
        goal: '구리 광석을 캐러 간다',
        why: '방향 전환',
        done_when: '채굴 완료',
        cautions: [],
      };
    },
  );
  fakeClock += 15_000;
  sonnetQueue.push(() => ({ decision: 'keep', for: { report: 4, goal_rev: 3 } }));
  await plan({ member: 'claude', world: W, report_id: 4, goal_rev: 3, report: makeReport(4, { trigger: 'goal_stalled' }) }, fakeClock);
  assert.equal(opusTurns.length, 1, '1st goal_stalled does not wake Opus yet');

  fakeClock += 15_000;
  sonnetQueue.push(() => ({ decision: 'keep', for: { report: 5, goal_rev: 3 } }));
  await plan({ member: 'claude', world: W, report_id: 5, goal_rev: 3, report: makeReport(5, { trigger: 'goal_stalled' }) }, fakeClock);
  // Wait for setImmediate background Opus refresh
  await new Promise((r) => setTimeout(r, 60));
  assert.equal(opusTurns.length, 3, '2nd consecutive goal_stalled triggered Opus + 1 lookup round');
  assert.match(lookupResultSeen, /남겨 둔 기억 목차/);
  assert.match(lookupResultSeen, /m1/);

  // Turn 6: Opus switched s1 -> s2, so surface session rotates cleanly to blank!
  // Goal-scoped m2 (BossLarva on s1) is now expired on s2, while always-scoped m1 re-activates in the fresh blank session!
  fakeClock += 20_000;
  sonnetQueue.push(() => ({ decision: 'set', for: { report: 6, goal_rev: 4 }, goal: { do: 'hunt', item: 'BossLarva' }, say: '보스 잡으러 가자!' }));
  const r6 = await plan({ member: 'claude', world: W, report_id: 6, goal_rev: 4, report: makeReport(6, { trigger: 'periodic' }) }, fakeClock);
  assert.equal(r6.out.answer.goal.do, 'hunt', 's1-scoped watch m2 expired automatically on s2');
  assert.equal(planLogs.at(-1).surface.rotate_reason, 'strategy_goal_changed');
  assert.equal(planLogs.at(-1).strategy_watch, undefined);

  // Turn 7: real C# `[goto tile:-125,82, explore]` (explore has no `where`!) triggers watch m1 via goto destination propagation!
  // Also tests re-ask `for.report` mismatch fallback: unvetted first `say` is discarded AND m1 is NOT burned, so Turn 8 still triggers m1!
  fakeClock += 20_000;
  sonnetQueue.push(
    () => ({ decision: 'set', for: { report: 7, goal_rev: 5 }, plan: [{ do: 'goto', where: 'tile:-125,82' }, { do: 'explore' }], say: '버섯 숲 다 파헤쳐 볼게!' }),
    () => ({ decision: 'set', for: { report: 999, goal_rev: 5 }, goal: { do: 'home' }, say: '잘못된 번호 답' }),
  );
  const r7 = await plan({ member: 'claude', world: W, report_id: 7, goal_rev: 5, report: makeReport(7, { trigger: 'goal_done' }) }, fakeClock);
  assert.equal(r7.out.answer.plan[1].do, 'explore');
  assert.equal(r7.out.answer.say, undefined, 'failed watch re-ask must discard premature first say');
  assert.equal(planLogs.at(-1).strategy_watch.reask_ok, false);
  assert.equal(planLogs.at(-1).strategy_watch.reask_error, 'for_mismatch');
  assert.equal(planLogs.at(-1).strategy_watch.say_discarded, true);

  // Turn 8 (still same surface session after s2): because Turn 7 re-ask failed (`for_mismatch`), m1 was NOT consumed and fires cleanly now!
  fakeClock += 20_000;
  sonnetQueue.push(
    () => ({ decision: 'set', for: { report: 8, goal_rev: 6 }, plan: [{ do: 'goto', where: 'tile:-125,82' }, { do: 'explore' }], say: '이쪽 파 볼게!' }),
    () => ({ decision: 'set', for: { report: 8, goal_rev: 6 }, goal: { do: 'home' }, say: '버섯 숲은 피해서 기지로 갈게!' }),
  );
  const r8 = await plan({ member: 'claude', world: W, report_id: 8, goal_rev: 6, report: makeReport(8, { trigger: 'goal_done' }) }, fakeClock);
  assert.equal(r8.out.answer.goal.do, 'home', 'unconsumed watch m1 fires and succeeds on Turn 8');
  assert.equal(r8.out.answer.say, '버섯 숲은 피해서 기지로 갈게!');
  // Turn 8b: host reply (`order: "answered"`) and 3-down help-grave fallback preserve `first.say` even when watch re-ask fails!
  fakeClock += 20_000;
  sonnetQueue.push(
    () => ({ decision: 'set', for: { report: 9, goal_rev: 6 }, plan: [{ do: 'goto', where: 'tile:-125,82' }, { do: 'explore' }], order: 'answered', say: '@Luminous 응, 구리는 상자에 넣어 뒀어!' }),
    () => ({ decision: 'set', for: { report: 999, goal_rev: 6 }, goal: { do: 'home' } }),
  );
  // Rotate surface session cleanly via auto_on so m1 is unasked, then test host reply (`order: "answered"`) fallback
  const r9 = await plan({ member: 'claude', world: W, report_id: 9, goal_rev: 6, report: makeReport(9, { trigger: 'auto_on' }) }, fakeClock);
  assert.equal(r9.out.answer.say, '@Luminous 응, 구리는 상자에 넣어 뒀어!', 'host reply order:answered must preserve say on failed watch re-ask');
  assert.equal(planLogs.at(-1).strategy_watch.reask_ok, false);
  assert.equal(planLogs.at(-1).strategy_watch.say_discarded, undefined);

  fakeClock += 20_000;
  const graveReport = makeReport(10, { trigger: 'periodic' });
  graveReport.state.body.lost_on_down = [{ grave: { at: 'tile:-125,82', seen_ago_s: 5, state: '남아 있음(마지막으로 본 때 기준)', recover_downs: 3 } }];
  sonnetQueue.push(
    () => ({ decision: 'set', for: { report: 10, goal_rev: 6 }, plan: [{ do: 'goto', where: 'tile:-125,82' }, { do: 'explore' }], say: '@Luminous 무덤 근처에서 세 번 쓰러졌어, 같이 가 줄래?' }),
    () => ({ decision: 'set', for: { report: 999, goal_rev: 6 }, goal: { do: 'home' } }),
  );
  const r10 = await plan({ member: 'claude', world: W, report_id: 10, goal_rev: 6, report: graveReport }, fakeClock);
  assert.equal(r10.out.answer.say, '@Luminous 무덤 근처에서 세 번 쓰러졌어, 같이 가 줄래?', '3-down help-grave situation preserves say even without help:"grave" field');
});

test('extractAnswerStepTargets: negative-X & +X ore:@, line/rect interior cells, bases.json main:null -> core (0,0), world.base.where, cell->area without base_set pollution, cook second, #vN, and follow host/member', () => {
  const fakeCtx = {
    tile: [-200, 100],
    store: {
      meta: () => ({ hostName: 'Luminous' }),
      base: () => ({ world: { main: null, outposts: [{ x: -200, y: 100 }] }, own: [-96, -96] }),
      rows: () => [
        { id: 1, cell: [0, 0], area: 'Slime' },
        { id: 2, cell: [0, 0], kind: 'base_set', area: 'Desert' }, // must NOT overwrite cell:0,0 with Desert!
        { id: 3, cell: [-3, 0], area: 'Stone' },
        { id: 4, cell: [-4, 11], area: 'Larva' },
      ],
      memPoints: () => [{ kind: 'ore', id: Number(String(game.byName.get('CopperOre')).slice(2)), x: -40, y: 12 }],
    },
  };
  // 1. Negative-X `ore:CopperOre@-40,12` -> cell:-3,0 (NOT cell:2,0) and area:Stone; +X `tile:+32,0` & `line:0,0,48,0` interior cells
  const stNeg = extractAnswerStepTargets(
    { decision: 'set', plan: [{ do: 'goto', where: 'ore:CopperOre@-40,12' }, { do: 'explore' }, { do: 'farm', where: 'line:0,0,+48,0' }] },
    { ctx: fakeCtx, game, hostName: 'Luminous', memberNames: { chatgpt: 'ChatGPT' } },
  );
  assert.ok(stNeg[0].keys.has('cell:-3,0') && !stNeg[0].keys.has('cell:2,0'), 'negative X after @ must stay negative');
  assert.ok(stNeg[0].keys.has('area:Stone'), 'cell:-3,0 maps to area:Stone from event history');
  assert.ok(stNeg[1].keys.has('cell:-3,0') && stNeg[1].keys.has('area:Stone'), 'explore inherits goto cell and area');
  assert.ok(stNeg[2].keys.has('cell:0,0') && stNeg[2].keys.has('cell:1,0') && stNeg[2].keys.has('cell:2,0') && stNeg[2].keys.has('cell:3,0'), 'line:0,0,+48,0 includes interior cells');
  assert.ok(stNeg[2].keys.has('area:Slime') && !stNeg[2].keys.has('area:Desert'), 'base_set does not pollute cell:0,0 area');

  // 2. `bases.json` `main: null` resolves `home` to Core (cell:0,0, NOT stale `own` cell:-6,-6), while `place where:"base"` at outpost uses outpost cell:-13,6!
  const stBase = extractAnswerStepTargets(
    { decision: 'set', plan: [{ do: 'place', item: 'Torch', where: 'base' }, { do: 'home' }, { do: 'explore' }] },
    { ctx: fakeCtx, game },
  );
  assert.ok(stBase[0].keys.has('cell:-13,6'), 'place where:base at outpost resolves to current outpost cell');
  assert.ok(stBase[1].keys.has('cell:0,0') && !stBase[1].keys.has('cell:-6,-6'), 'home with bases.json main:null resolves to core cell:0,0');
  assert.ok(stBase[2].keys.has('cell:0,0'), 'explore after home inherits core cell:0,0');

  // 3. `boss:SlimeBoss@-50,182` and `boss:BossLarva@-50,182` must NOT false-match area:Slime or PoisonSlimeBoss!
  const stBoss = extractAnswerStepTargets(
    { decision: 'set', plan: [{ do: 'hunt', where: 'boss:SlimeBoss@-50,182' }] },
    { report: { state: { world: { places: ['boss:PoisonSlimeBoss@160,160 보스'] } } }, ctx: fakeCtx, game },
  );
  assert.ok(!stBoss[0].keys.has('area:Slime') && !stBoss[0].keys.has('cell:10,10'), 'SlimeBoss explicit where neither matches area:Slime nor PoisonSlimeBoss cell');
  assert.ok(stBoss[0].keys.has('area:Larva'), 'boss tile (-50,182 -> cell:-4,11) maps to actual area:Larva');

  // 4. `cook` second ingredient, `#v2` suffix, and `follow` default/host/member IDs
  const heartKey = game.byName.get('HeartBerry');
  const mushKey = game.byName.get('Mushroom');
  const stMisc = extractAnswerStepTargets(
    {
      decision: 'set',
      plan: [
        { do: 'cook', mode: 'put', item: 'Mushroom#v2', second: 'HeartBerry' },
        { do: 'follow' },
        { do: 'follow', where: 'chatgpt' },
      ],
    },
    { ctx: fakeCtx, game, hostName: 'Luminous', memberNames: { chatgpt: 'ChatGPT' } },
  );
  assert.ok(stMisc[0].keys.has(mushKey) && stMisc[0].keys.has(heartKey), 'strips #v2 and extracts cook second ingredient');
  assert.ok(stMisc[1].keys.has('p:Luminous'), 'follow without where resolves to p:<hostName>');
  assert.ok(stMisc[2].keys.has('p:ChatGPT'), 'follow with member ID resolves to p:<memberDisplayName>');
});

test('S8-1~S8-3: strategy_watch 900s unchanged cooldown across session rotation, supersedes lineage, and lift conditions', async () => {
  assert.equal(WATCH_UNCHANGED_COOLDOWN_PLAY_SEC, 900);

  const W = 'e'.repeat(32);
  let bundle = { active: [], all: [] };
  const stratStub = {
    on: () => true,
    memoBundleFor: () => bundle,
    keyLabel: (k) => k,
  };
  const watch = createStrategyWatch({ strategy: stratStub, game });

  const runWatch = async ({ reportId, sessionTag, currentGoalId = 's1', playSec = 1000, changed = false, firstDo = 'explore' }) => {
    let chatCalls = 0;
    const first = { decision: 'set', for: { report: reportId, goal_rev: 1 }, goal: { do: firstDo }, say: '먼저 해 볼게' };
    const loop = { answer: first, raw: { ...first }, calls: [{ ok: true }], rounds: [] };
    const res = await watch.run({
      loop,
      chat: async () => {
        chatCalls++;
        const nextGoal = changed ? { do: 'home' } : { do: firstDo };
        return {
          ok: true, ms: 25,
          text: JSON.stringify({ decision: 'set', for: { report: reportId, goal_rev: 1 }, goal: nextGoal, say: '확인했어' }),
        };
      },
      itemNames, protectedNames: [], stripStrategy: true, baseTurn: 'T',
      aborted: () => false,
      world: W, member: 'claude', key: `${W}/claude`,
      ctx: playSec === null ? null : { play: playSec },
      report: makeReport(reportId), reportId, goalRev: 1, currentGoalId,
      sessionTag, memberNames: { claude: 'Claude' }, hostName: 'Luminous',
    });
    return { res, chatCalls };
  };

  // S8-1: unchanged pass puts m1 on 900s cooldown across surface session rotation and records cooldown_skipped
  const m1 = { id: 'm1', text: '탐험 전 회복약 확인', links: [], watch: { do: ['explore'], scope: 'always' } };
  bundle = { active: [m1], all: [m1] };
  const t1 = await runWatch({ reportId: 1, sessionTag: 'surf-1', playSec: 1000, changed: false });
  assert.equal(t1.chatCalls, 1);
  assert.equal(t1.res.log.reask_ok, true);
  assert.equal(t1.res.log.changed, false);

  const t2 = await runWatch({ reportId: 2, sessionTag: 'surf-2', playSec: 1500, changed: false });
  assert.equal(t2.chatCalls, 0, 'S8-1: session rotation within 900s must be suppressed');
  assert.deepEqual(t2.res.log.cooldown_skipped, ['m1']);
  assert.deepEqual(t2.res.log.matched, []);

  // S8-2: supersedes chain (m1 -> m2) suppressed; sibling branch (m1 -> m2 cooled, m1 -> m3 NOT cooled) non-interfering;
  // merge (m2 + m3 -> m4) fires once then cools down; cycle defense returns false without infinite recursion
  const m2 = { id: 'm2', supersedes: ['m1'], text: 'm1 개정판', links: [], watch: { do: ['explore'], scope: 'always' } };
  bundle = { active: [m2], all: [m1, m2] };
  const tChain = await runWatch({ reportId: 3, sessionTag: 'surf-3', playSec: 1550, changed: false });
  assert.equal(tChain.chatCalls, 0, 'S8-2: m2 superseding cooled-down m1 must be suppressed');
  assert.deepEqual(tChain.res.log.cooldown_skipped, ['m2']);

  // Merge m2 (cooled via m1) + m3 (not cooled) -> m4: must fire ONCE, then suppress on next rotation
  const m3 = { id: 'm3', text: '별개 주의 메모', links: [], watch: { do: ['explore'], scope: 'always' } };
  const m4 = { id: 'm4', supersedes: ['m2', 'm3'], text: 'm2+m3 통합', links: [], watch: { do: ['explore'], scope: 'always' } };
  bundle = { active: [m4], all: [m1, m2, m3, m4] };
  const tMerge1 = await runWatch({ reportId: 4, sessionTag: 'surf-4', playSec: 1600, changed: false });
  assert.equal(tMerge1.chatCalls, 1, 'S8-2: merge with uncooled parent m3 must fire once');
  assert.deepEqual(tMerge1.res.log.matched, ['m4']);
  const tMerge2 = await runWatch({ reportId: 5, sessionTag: 'surf-5', playSec: 1650, changed: false });
  assert.equal(tMerge2.chatCalls, 0, 'S8-2: after m4 passes unchanged, m4 is cooled down');
  assert.deepEqual(tMerge2.res.log.cooldown_skipped, ['m4']);

  // Sibling branch non-interference + diamond + cycle defense on isMemoCooledDown
  const sibById = new Map([
    ['m10', { id: 'm10' }],
    ['m11', { id: 'm11', supersedes: ['m10'] }],
    ['m12', { id: 'm12', supersedes: ['m10'] }],
    ['m13', { id: 'm13', supersedes: ['m11', 'm12'] }],
  ]);
  const cdSib = new Map([['m11', { goalId: 's1', playSec: 1000 }]]);
  assert.equal(isMemoCooledDown('m11', sibById, cdSib), true);
  assert.equal(isMemoCooledDown('m12', sibById, cdSib), false, 'S8-2: cooling sibling m11 must NOT suppress sibling m12');
  assert.equal(isMemoCooledDown('m13', sibById, cdSib), false, 'S8-2: diamond merge with uncooled sibling m12 must NOT be suppressed');
  const cdRoot = new Map([['m10', { goalId: 's1', playSec: 1000 }]]);
  assert.equal(isMemoCooledDown('m13', sibById, cdRoot), true, 'S8-2: diamond merge whose shared ancestor m10 is cooled down must be suppressed');

  const cycById = new Map([
    ['m20', { id: 'm20', supersedes: ['m21'] }],
    ['m21', { id: 'm21', supersedes: ['m20'] }],
  ]);
  const cdOther = new Map([['m99', { goalId: 's1', playSec: 1000 }]]);
  assert.equal(isMemoCooledDown('m20', cycById, cdOther), false, 'S8-2: supersedes cycle must terminate safely with false');

  // S8-3: cooldown lifts on >=900s elapsed, goal change, changed:true, playSec:null, and playSec regression
  // Reset to clean m30 for lift checks (using session rotation each time so sessionAsked never masks cooldown checks)
  const m30 = { id: 'm30', text: '해제 조건 테스트', links: [], watch: { do: ['explore'], scope: 'always' } };
  bundle = { active: [m30], all: [m30] };
  assert.equal((await runWatch({ reportId: 10, sessionTag: 'l-1', currentGoalId: 's1', playSec: 2000, changed: false })).chatCalls, 1);
  // 899s later: still cooled down
  assert.equal((await runWatch({ reportId: 11, sessionTag: 'l-2', currentGoalId: 's1', playSec: 2899, changed: false })).chatCalls, 0);
  // 900s later: lifted and re-fires!
  assert.equal((await runWatch({ reportId: 12, sessionTag: 'l-3', currentGoalId: 's1', playSec: 2900, changed: false })).chatCalls, 1);

  // Goal change (s1 -> s2) lifts immediately
  assert.equal((await runWatch({ reportId: 13, sessionTag: 'l-4', currentGoalId: 's2', playSec: 2950, changed: false })).chatCalls, 1);
  // playSec: null bypasses cooldown (within 900s on s2)
  assert.equal((await runWatch({ reportId: 14, sessionTag: 'l-5', currentGoalId: 's2', playSec: null, changed: false })).chatCalls, 1);
  // Still cooled when playSec returns to valid 3000 on s2
  assert.equal((await runWatch({ reportId: 15, sessionTag: 'l-6', currentGoalId: 's2', playSec: 3000, changed: false })).chatCalls, 0);
  // playSec regression (2500 < 2950) lifts cooldown and re-fires
  const tRegress = await runWatch({ reportId: 16, sessionTag: 'l-7', currentGoalId: 's2', playSec: 2500, changed: true });
  assert.equal(tRegress.chatCalls, 1, 'S8-3: playSec regression lifts cooldown');
  assert.equal(tRegress.res.log.changed, true);
  // Because previous run returned changed:true, cooldown was NOT set (and cleared) -> next session immediately re-fires
  assert.equal((await runWatch({ reportId: 17, sessionTag: 'l-8', currentGoalId: 's2', playSec: 2550, changed: false })).chatCalls, 1, 'S8-3: changed:true does not impose cooldown');

  // Verify plan.mjs records watchLog when only cooldown_skipped is present
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'ck-watch-cd-'));
  const Wp = 'f'.repeat(32);
  const aiRoot = path.join(T, 'AIPlayers');
  const logsDir = path.join(T, 'logs');
  fs.mkdirSync(path.join(aiRoot, Wp, 'claude'), { recursive: true });
  fs.mkdirSync(logsDir, { recursive: true });
  fs.writeFileSync(path.join(logsDir, 'upper-strategy.on'), '');
  fs.writeFileSync(path.join(logsDir, 'surface-multiturn.on'), '');
  fs.writeFileSync(path.join(aiRoot, Wp, 'claude', 'exp_state.json'), JSON.stringify({ play: 500, hostName: 'Luminous' }));
  fs.writeFileSync(path.join(aiRoot, Wp, 'claude', 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));

  let clk = Date.now();
  const planLogs = [];
  const cfg = { aiPlayers: aiRoot, recall: false, memSqlRead: 'off', upperStrategy: { on: true, members: ['claude'] } };
  const table = makeTable({});
  const lasting = createLasting({ root: aiRoot, logsDir, names: { claude: 'Claude' }, now: () => clk });
  const strategy = createStrategy({
    root: aiRoot, logsDir, home: T, cfg, table, game, itemNames, now: () => clk,
    llmCall: async (o) => ({
      ok: true, ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'cd-op-1',
      usage: { input: 1000, output: 100 },
      text: JSON.stringify({
        roadmap: ['탐험'], goal: '주변 탐험', why: '확인', done_when: '완료', cautions: [],
        memos: [{ situation: '탐험', text: '탐험 전 회복약 확인', links: [], watch: { do: ['explore'], targets: [], scope: 'always' } }],
      }),
    }),
  });
  const surface = createSurfaceMultiturn({ root: aiRoot, logsDir, home: T, cfg, table, itemNames, now: () => clk });
  const plan = createPlan({
    MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } },
    cfg, game, briefFor: () => '너는 Claude다.', busy: new Set(),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
    log: (e) => planLogs.push(e), recallLog: () => {},
    lasting, strategy, surface,
    call: async (_m, _s, _t, _sec, opts) => ({
      ok: true, ms: 10, model: 'claude-sonnet-5-5',
      session_id: opts?.session?.resumeId || `cd-surf-${clk}`,
      usage: { input: 1000, output: 50 },
      text: JSON.stringify({ decision: 'set', for: { report: lastReportId, goal_rev: 1 }, goal: { do: 'explore' } }),
    }),
  });
  let lastReportId = 1;
  await plan({ member: 'claude', world: Wp, report_id: 1, goal_rev: 1, report: makeReport(1, { trigger: 'auto_on' }) }, clk);
  await new Promise((r) => setTimeout(r, 60));
  clk += 10_000; lastReportId = 2;
  await plan({ member: 'claude', world: Wp, report_id: 2, goal_rev: 1, report: makeReport(2, { trigger: 'periodic' }) }, clk);
  assert.deepEqual(planLogs.at(-1).strategy_watch?.matched, ['m1']);
  assert.equal(planLogs.at(-1).strategy_watch?.changed, false);
  // Trigger session rotation via auto_on within 900s -> cooldown_skipped must be logged in planLogs
  clk += 10_000; lastReportId = 3;
  await plan({ member: 'claude', world: Wp, report_id: 3, goal_rev: 1, report: makeReport(3, { trigger: 'auto_on' }) }, clk);
  assert.deepEqual(planLogs.at(-1).strategy_watch?.cooldown_skipped, ['m1'], 'plan.mjs must log watchLog when cooldown_skipped is non-empty');
  fs.rmSync(T, { recursive: true, force: true });
});

test('1229-S8: createStrategyWatch prunes cooldown on drop_watches/drop_memos, sets reask_ok:false on abort, and plan.mjs persists watchEvents (changed/unchanged/failed/cooldown_skipped/!accepted + why/say)', async () => {
  // 1. Prune unchangedCooldown on watch_dropped_at_rev & dropped_at_rev + abort sets reask_ok:false
  const W = 'c'.repeat(32);
  let bundle = { active: [], all: [] };
  const watch = createStrategyWatch({
    strategy: { on: () => true, memoBundleFor: () => bundle, keyLabel: (k) => k },
    game,
  });
  const mDropWatch = { id: 'm1', text: '알람 해제 대상', links: [], watch: { do: ['explore'], scope: 'always' } };
  const mDropMemo = { id: 'm2', text: '메모 정리 대상', links: [], watch: { do: ['explore'], scope: 'always' } };
  bundle = { active: [mDropWatch, mDropMemo], all: [mDropWatch, mDropMemo] };

  const runOne = async ({ reportId, sessionTag, abortAfterChat = false, playSec = 1000 }) => {
    let isAborted = false;
    let calls = 0;
    const first = { decision: 'set', for: { report: reportId, goal_rev: 1 }, goal: { do: 'explore' }, say: '출발' };
    const loop = { answer: first, raw: { ...first }, calls: [{ ok: true }], rounds: [] };
    const res = await watch.run({
      loop,
      chat: async () => {
        calls++;
        if (abortAfterChat) isAborted = true;
        return {
          ok: true, ms: 40,
          text: JSON.stringify({ decision: 'set', for: { report: reportId, goal_rev: 1 }, goal: { do: 'explore' }, say: '유지' }),
        };
      },
      itemNames, protectedNames: [], stripStrategy: true, baseTurn: 'T',
      aborted: () => isAborted,
      world: W, member: 'claude', key: `${W}/claude`,
      ctx: { play: playSec }, report: makeReport(reportId), reportId, goalRev: 1,
      currentGoalId: 's1', sessionTag, memberNames: { claude: 'Claude' }, hostName: 'Luminous',
    });
    return { res, calls };
  };

  // Both m1 & m2 enter unchangedCooldown
  const rInit = await runOne({ reportId: 1, sessionTag: 'p-1', playSec: 1000 });
  assert.equal(rInit.calls, 1);
  assert.equal(rInit.res.log.changed, false);

  // Drop m1's watch and drop m2's memo -> early-return path still prunes both from unchangedCooldown
  const m1Dropped = { ...mDropWatch, watch_dropped_at_rev: 2 };
  const m2Dropped = { ...mDropMemo, dropped_at_rev: 2 };
  bundle = { active: [m1Dropped], all: [m1Dropped, m2Dropped] };
  const rPrune = await runOne({ reportId: 2, sessionTag: 'p-2', playSec: 1100 });
  assert.equal(rPrune.calls, 0);

  // Now if a new memo supersedes m1Dropped or m2Dropped, their pruned cooldown must NOT suppress the child
  const m1Child = { id: 'm3', supersedes: ['m1'], text: '새 알람', links: [], watch: { do: ['explore'], scope: 'always' } };
  const m2Child = { id: 'm4', supersedes: ['m2'], text: '새 메모', links: [], watch: { do: ['explore'], scope: 'always' } };
  bundle = { active: [m1Child, m2Child], all: [m1Dropped, m2Dropped, m1Child, m2Child] };
  const rChild = await runOne({ reportId: 3, sessionTag: 'p-3', playSec: 1150 });
  assert.equal(rChild.calls, 1, 'pruned watch_dropped_at_rev & dropped_at_rev parents must not cool down successors');
  assert.deepEqual(rChild.res.log.matched, ['m3', 'm4']);

  // aborted() during chat sets strict reask_ok: false and reask_error: 'aborted'
  const mAbort = { id: 'm5', text: '중단 시험', links: [], watch: { do: ['explore'], scope: 'always' } };
  bundle = { active: [mAbort], all: [mAbort] };
  const rAbort = await runOne({ reportId: 4, sessionTag: 'p-4', playSec: 1200, abortAfterChat: true });
  assert.equal(rAbort.res.log.reasked, true);
  assert.equal(rAbort.res.log.reask_ok, false);
  assert.equal(rAbort.res.log.reask_error, 'aborted');

  // 2. E2E plan.mjs -> strategy.afterPlan -> strategy-pending.json watchEvents (changed, unchanged, cooldown_skipped, failed, !accepted + why/say)
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'ck-watch-ev-'));
  try {
    const Wp = 'b'.repeat(32);
    const aiRoot = path.join(T, 'AIPlayers');
    const logsDir = path.join(T, 'logs');
    fs.mkdirSync(path.join(aiRoot, Wp, 'claude'), { recursive: true });
    fs.mkdirSync(logsDir, { recursive: true });
    fs.writeFileSync(path.join(logsDir, 'upper-strategy.on'), '');
    fs.writeFileSync(path.join(logsDir, 'surface-multiturn.on'), '');
    fs.writeFileSync(path.join(aiRoot, Wp, 'claude', 'exp_state.json'), JSON.stringify({ play: 600, hostName: 'Luminous' }));
    fs.writeFileSync(path.join(aiRoot, Wp, 'claude', 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));

    let clk = Date.now();
    const cfg = { aiPlayers: aiRoot, recall: false, memSqlRead: 'off', upperStrategy: { on: true, members: ['claude'] } };
    const table = makeTable({});
    const lasting = createLasting({ root: aiRoot, logsDir, names: { claude: 'Claude' }, now: () => clk });
    const strategy = createStrategy({
      root: aiRoot, logsDir, home: T, cfg, table, game, itemNames, now: () => clk,
      llmCall: async (o) => ({
        ok: true, ms: 5, model: o.model, effort: o.effort, way: o.way, session_id: 'ev-op-1',
        usage: { input: 1000, output: 100 },
        text: JSON.stringify({
          roadmap: ['탐험'], goal: '탐험과 기지 점검', why: '준비', done_when: '완료', cautions: [],
          memos: [
            { situation: '탐험', text: '탐험 시 물약 확인', links: [], watch: { do: ['explore'], targets: [], scope: 'always' } },
            { situation: '보스', text: '사냥 전 장비 점검', links: [], watch: { do: ['hunt'], targets: [], scope: 'always' } },
          ],
        }),
      }),
    });
    const surface = createSurfaceMultiturn({ root: aiRoot, logsDir, home: T, cfg, table, itemNames, now: () => clk });
    const sonnetQueue = [];
    const plan = createPlan({
      MEMBERS: { claude: { cli: 'claude', way: 'claude-cli', name: 'Claude' } },
      cfg, game, briefFor: () => '너는 Claude다.', busy: new Set(),
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
      log: () => {}, recallLog: () => {},
      lasting, strategy, surface,
      call: async (_m, _s, _t, _sec, opts) => {
        const next = sonnetQueue.shift();
        const reply = typeof next === 'function' ? next() : next;
        return {
          ok: reply.ok !== false, ms: reply.ms ?? 3500, model: 'claude-sonnet-5-5',
          session_id: opts?.session?.resumeId || `ev-surf-${clk}`,
          usage: { input: 1000, output: 50 },
          text: typeof reply.text === 'string' ? reply.text : JSON.stringify(reply.json),
          detail: reply.detail || '',
        };
      },
    });

    // Establish s1 with m1 (explore) and m2 (hunt)
    sonnetQueue.push({ json: { decision: 'hold', for: { report: 1, goal_rev: 1 } } });
    await plan({ member: 'claude', world: Wp, report_id: 1, goal_rev: 1, report: makeReport(1, { trigger: 'auto_on' }) }, clk);
    await new Promise((r) => setTimeout(r, 60));

    // Turn 2: m1 unchanged reask with explicit why & say
    clk += 10_000;
    sonnetQueue.push(
      { json: { decision: 'set', for: { report: 2, goal_rev: 1 }, goal: { do: 'explore' }, say: '먼저 출발' }, ms: 100 },
      { json: { decision: 'set', for: { report: 2, goal_rev: 1 }, goal: { do: 'explore' }, why: '물약 충분해 탐험 유지', say: '물약 챙겼으니 그대로 탐험할게' }, ms: 3400 },
    );
    await plan({ member: 'claude', world: Wp, report_id: 2, goal_rev: 1, report: makeReport(2, { trigger: 'periodic' }) }, clk);

    // Turn 3: rotate session via auto_on -> m1 cooldown_skipped
    clk += 10_000;
    sonnetQueue.push({ json: { decision: 'set', for: { report: 3, goal_rev: 1 }, goal: { do: 'explore' }, why: '쿨타임 통과 탐험' }, ms: 100 });
    await plan({ member: 'claude', world: Wp, report_id: 3, goal_rev: 1, report: makeReport(3, { trigger: 'auto_on' }) }, clk);

    // Turn 4: m2 changed reask (hunt -> home) with say only
    clk += 10_000;
    sonnetQueue.push(
      { json: { decision: 'set', for: { report: 4, goal_rev: 1 }, goal: { do: 'hunt', item: 'BossLarva' }, say: '사냥 가자' }, ms: 100 },
      { json: { decision: 'set', for: { report: 4, goal_rev: 1 }, goal: { do: 'home' }, say: '장비부터 챙기고 올게' }, ms: 2100 },
    );
    await plan({ member: 'claude', world: Wp, report_id: 4, goal_rev: 1, report: makeReport(4, { trigger: 'periodic' }) }, clk);

    // Turn 5: m2 failed reask on a !accepted turn (wrong goal_rev in first answer so accepted=false)
    clk += 10_000;
    sonnetQueue.push(
      { json: { decision: 'set', for: { report: 5, goal_rev: 99 }, goal: { do: 'hunt', item: 'BossLarva' } }, ms: 100 },
      { ok: false, text: '', detail: 'timeout', ms: 4200 },
    );
    await plan({ member: 'claude', world: Wp, report_id: 5, goal_rev: 1, report: makeReport(5, { trigger: 'auto_on' }) }, clk);

    const pend = JSON.parse(fs.readFileSync(path.join(aiRoot, Wp, 'claude', PENDING_FILE), 'utf8'));
    assert.equal(Array.isArray(pend.watchEvents), true);
    const evM1 = pend.watchEvents.find((e) => e.memoId === 'm1');
    const evM2 = pend.watchEvents.find((e) => e.memoId === 'm2');
    assert.ok(evM1 && evM2, 'both m1 and m2 watchEvents persisted to strategy-pending.json');
    assert.equal(evM1.unchanged, 1);
    assert.equal(evM1.cooldownSkipped, 1);
    assert.equal(evM1.minMs, 3400);
    assert.equal(evM1.lastAction, 'explore');
    assert.equal(evM1.lastWhy, '쿨타임 통과 탐험');
    assert.equal(evM1.lastSay, '');
    assert.equal(evM1.lastError, '');
    assert.equal(evM2.changed, 1);
    assert.equal(evM2.failed, 1, 'failed reask on !accepted turn still recorded');
    assert.equal(evM2.minMs, 2100);
    assert.equal(evM2.maxMs, 4200);
    assert.match(evM2.lastAction, /^hunt\b/);
    assert.equal(evM2.lastWhy, '');
    assert.equal(evM2.lastSay, '');
    assert.equal(evM2.lastError, 'timeout');
  } finally {
    fs.rmSync(T, { recursive: true, force: true });
  }
});

test('strategy-watch: key-order-independent plan diffing (stableJson) and atomic mergeWatchEventBucket updates', async () => {
  const W = 'd'.repeat(32);
  const memo = { id: 'm1', text: '기지 이동 확인', links: [], watch: { do: ['goto'], scope: 'always' } };
  const watch = createStrategyWatch({
    strategy: { on: () => true, memoBundleFor: () => ({ active: [memo], all: [memo] }), keyLabel: (k) => k },
    game,
  });

  // Same goal with different property key order -> changed: false
  const first1 = { decision: 'set', for: { report: 1, goal_rev: 1 }, goal: { do: 'goto', where: 'base' } };
  const loop1 = { answer: first1, raw: { ...first1 }, calls: [{ ok: true }], rounds: [] };
  const res1 = await watch.run({
    loop: loop1,
    chat: async () => ({
      ok: true, ms: 30,
      text: JSON.stringify({ decision: 'set', for: { report: 1, goal_rev: 1 }, goal: { where: 'base', do: 'goto' } }),
    }),
    itemNames, protectedNames: [], stripStrategy: true, baseTurn: 'T',
    aborted: () => false,
    world: W, member: 'claude', key: `${W}/claude`,
    ctx: { play: 100 }, report: makeReport(1), reportId: 1, goalRev: 1,
    currentGoalId: 's1', sessionTag: 'p-1', memberNames: { claude: 'Claude' }, hostName: 'Luminous',
  });
  assert.equal(res1.log.reask_ok, true);
  assert.equal(res1.log.changed, false);

  // Same multi-step plan with reordered object keys -> changed: false (use fresh goalId so cooldown does not skip)
  const first2 = {
    decision: 'set', for: { report: 2, goal_rev: 1 },
    plan: [{ do: 'goto', where: 'base' }, { count: 2, do: 'craft', item: 'Torch' }],
  };
  const loop2 = { answer: first2, raw: { ...first2 }, calls: [{ ok: true }], rounds: [] };
  const res2 = await watch.run({
    loop: loop2,
    chat: async () => ({
      ok: true, ms: 30,
      text: JSON.stringify({
        decision: 'set', for: { report: 2, goal_rev: 1 },
        plan: [{ where: 'base', do: 'goto' }, { do: 'craft', item: 'Torch', count: 2 }],
      }),
    }),
    itemNames, protectedNames: [], stripStrategy: true, baseTurn: 'T',
    aborted: () => false,
    world: W, member: 'claude', key: `${W}/claude`,
    ctx: { play: 200 }, report: makeReport(2), reportId: 2, goalRev: 1,
    currentGoalId: 's2', sessionTag: 'p-2', memberNames: { claude: 'Claude' }, hostName: 'Luminous',
  });
  assert.equal(res2.log.reask_ok, true);
  assert.equal(res2.log.changed, false);

  // Swapped plan step order -> changed: true
  const first3 = {
    decision: 'set', for: { report: 3, goal_rev: 1 },
    plan: [{ do: 'goto', where: 'base' }, { do: 'explore' }],
  };
  const loop3 = { answer: first3, raw: { ...first3 }, calls: [{ ok: true }], rounds: [] };
  const res3 = await watch.run({
    loop: loop3,
    chat: async () => ({
      ok: true, ms: 30,
      text: JSON.stringify({
        decision: 'set', for: { report: 3, goal_rev: 1 },
        plan: [{ do: 'explore' }, { do: 'goto', where: 'base' }],
      }),
    }),
    itemNames, protectedNames: [], stripStrategy: true, baseTurn: 'T',
    aborted: () => false,
    world: W, member: 'claude', key: `${W}/claude`,
    ctx: { play: 300 }, report: makeReport(3), reportId: 3, goalRev: 1,
    currentGoalId: 's3', sessionTag: 'p-3', memberNames: { claude: 'Claude' }, hostName: 'Luminous',
  });
  assert.equal(res3.log.reask_ok, true);
  assert.equal(res3.log.changed, true);

  // mergeWatchEventBucket: atomic 4-field response unit replacement
  const b = {
    seq: 1, memoId: 'm2', changed: 1, unchanged: 0, failed: 0, cooldownSkipped: 0,
    minMs: 1000, maxMs: 1000, lastAction: 'home', lastWhy: '이전 이유', lastSay: '장비부터 챙길게', lastError: '', lastAtSec: 10,
  };
  // Newer failed reask replaces all 4 fields atomically (clears prior say/why)
  mergeWatchEventBucket(b, {
    seq: 2, memoId: 'm2', changed: 0, unchanged: 0, failed: 1, cooldownSkipped: 0,
    minMs: 2000, maxMs: 2000, lastAction: 'hunt', lastWhy: '', lastSay: '', lastError: 'parse', lastAtSec: 20,
  });
  assert.equal(b.lastAction, 'hunt');
  assert.equal(b.lastWhy, '');
  assert.equal(b.lastSay, '');
  assert.equal(b.lastError, 'parse');

  // Pure cooldown_skipped without response fields preserves prior failed response unit
  mergeWatchEventBucket(b, {
    seq: 3, memoId: 'm2', changed: 0, unchanged: 0, failed: 0, cooldownSkipped: 1,
    minMs: null, maxMs: null, lastAction: '', lastWhy: '', lastSay: '', lastError: '', lastAtSec: 25,
  });
  assert.equal(b.lastAction, 'hunt');
  assert.equal(b.lastError, 'parse');

  // Pure cooldown_skipped with response fields replaces all 4 fields atomically and clears lastError
  mergeWatchEventBucket(b, {
    seq: 4, memoId: 'm2', changed: 0, unchanged: 0, failed: 0, cooldownSkipped: 1,
    minMs: null, maxMs: null, lastAction: 'explore', lastWhy: '쿨타임 통과', lastSay: '', lastError: '', lastAtSec: 30,
  });
  assert.equal(b.lastAction, 'explore');
  assert.equal(b.lastWhy, '쿨타임 통과');
  assert.equal(b.lastSay, '');
  assert.equal(b.lastError, '');

  // Older out-of-order event does not mix fields into a newer response unit
  mergeWatchEventBucket(b, {
    seq: 5, memoId: 'm2', changed: 0, unchanged: 0, failed: 1, cooldownSkipped: 0,
    minMs: 500, maxMs: 500, lastAction: 'old', lastWhy: '옛 이유', lastSay: '옛 말', lastError: 'old_err', lastAtSec: 5,
  });
  assert.equal(b.lastAction, 'explore');
  assert.equal(b.lastWhy, '쿨타임 통과');
  assert.equal(b.lastSay, '');
  assert.equal(b.lastError, '');
});
