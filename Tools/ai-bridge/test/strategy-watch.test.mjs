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
  parseRawWatch, normalizeMemoWatch, isWatchActive, renderRelatedWatches, extractAnswerStepTargets, matchWatchMemos,
} from '../strategy-watch.mjs';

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

  // renderRelatedWatches exposes active target-unrestricted watches even with empty or disjoint seedKeys, and hides expired ones
  const expiredBroadTtl = {
    id: 'mBroadExpiredTtl',
    text: '시한 지난 광역 조건',
    links: [],
    watch: normalizeMemoWatch(parseRawWatch({ do: ['explore'], targets: [], ttl_min: 5 }), linkFn, {}, { goalId: 's1', playSec: 100 }),
  };
  const expiredBroadGoal = {
    id: 'mBroadExpiredGoal',
    text: '지난 목표 광역 조건',
    links: [],
    watch: normalizeMemoWatch(parseRawWatch({ do: ['hunt'], targets: [], scope: 'goal' }), linkFn, {}, { goalId: 's1', playSec: 100 }),
  };
  const renderedEmptySeed = renderRelatedWatches([broadMemo, expiredBroadTtl, expiredBroadGoal], new Set(), { currentGoalId: 's2', playSec: 500 });
  assert.match(renderedEmptySeed, /mBroad\b/, 'active broad watch rendered when seedKeys is empty');
  assert.ok(!renderedEmptySeed.includes('mBroadExpiredTtl'), 'expired ttl broad watch excluded');
  assert.ok(!renderedEmptySeed.includes('mBroadExpiredGoal'), 'expired goal broad watch excluded');
  const renderedDisjointSeed = renderRelatedWatches([broadMemo, expiredBroadTtl], new Set(['cell:99,99']), { currentGoalId: 's2', playSec: 500 });
  assert.match(renderedDisjointSeed, /mBroad\b/, 'active broad watch rendered when seedKeys has no overlap');
  assert.ok(!renderedDisjointSeed.includes('mBroadExpiredTtl'));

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
