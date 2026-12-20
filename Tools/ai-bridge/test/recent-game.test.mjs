// Fake CLI, local public game graph, temporary empty memory folders. No live bridge or model.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { openView } from '../../knowledge/kg.mjs';
import { loadTree, rebuildScene } from '../../prompt-compare/rebuild.mjs';
import { findGame } from '../memory.mjs';
import { runQuery } from '../memquery.mjs';
import { createPlan } from '../plan.mjs';
import { RecentGameStore, LIFE, LIMIT } from '../recent-game.mjs';
import { answerFields, PrefetchStore } from '../recall-loop.mjs';
import { sceneOf } from '../scene-record.mjs';
import { makePlanBody } from './report-fixture.mjs';

const { game } = findGame();
assert.ok(game, 'set KG_DATA to the local game graph');
const world = 'a'.repeat(32), other = 'b'.repeat(32);
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'recent-game-'));
const rule = target => ({ q: 'game', op: 'rule', target });
const spawn = rule('스폰'), wall = rule('벽'), miss = rule('심기');
const ask = (...queries) => ({ decision: 'recall', recall: queries });
const hold = { decision: 'hold' };
const failed = { ok: false, detail: 'no CLI' };
const reserve = { ...hold, prefetch: [spawn] };
const rows = result => result.block.split('\n').filter(x => x.startsWith('[g'));
const firstId = result => /^\[(g\d+)\]/.exec(rows(result)[0])[1];

function rig() {
  let turns, scene, log, replies;
  const run = createPlan({
    MEMBERS: { claude: { name: 'Claude', cli: 'claude' }, grok: { name: 'Grok', cli: 'grok' } },
    cfg: { aiPlayers: root, memoryIndex: false, prefetchTtlMin: 30, recall: true, recallBudget: { claude: 3 } },
    game, busy: new Set(), lat: { claude: [], grok: [] }, p90Sec: () => 10, DEADLINE_SEC: 120,
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
    briefFor: () => 'BRIEF', log: entry => { log = entry; }, recallLog: () => {},
    sceneRecord: { on: () => true, write: o => { scene = sceneOf(o, {}); } },
    call: async (who, brief, turn) => {
      turns.push(turn);
      const reply = replies.shift();
      assert.ok(reply, 'unexpected CLI call');
      return reply.ok === false ? reply : { ok: true, ms: 1, text: typeof reply === 'string' ? reply : JSON.stringify(reply) };
    },
  });
  return async (report_id, script = [hold], { abort = false, late = false, ...fields } = {}) => {
    turns = [];
    scene = null;
    const body = makePlanBody({ world, report_id, ...fields });
    replies = script.map(r => r?.decision === 'hold' ? { for: { report: report_id, goal_rev: body.goal_rev }, ...r } : r);
    const { out } = await run(body, Date.now() - (late ? 121000 : 0), () => abort && !!turns.length);
    return { out, turns, scene, block: scene.blocks.recentGame, log };
  };
}

try {
  // Only delivered rounds count. A failed CLI and a repeated decision never advance the countdown.
  {
    const run = rig();
    await run(1, [ask(spawn), failed]);
    assert.equal((await run(2)).block, '');
    await run(3, [ask(spawn), ask(wall), failed]);
    const first = await run(10, [failed]);
    assert.equal(rows(first).length, 1);
    assert.match(first.block, /rule 스폰 .*보고 3, \d{4}-\d\d-\d\d \d\d:\d\d UTC, 이번 포함 3회/);
    assert.equal((await run(11, [ask(miss), hold])).block, first.block);
    const repeated = await run(11, [ask(wall), reserve]);
    assert.equal(repeated.block, first.block);
    const next = await run(12, ['not json']);
    assert.equal(next.out.error, 'parse');
    assert.equal(next.out.prefetch_used, false);
    assert.equal(rows(next).length, 1);
    assert.match(next.block, /이번 포함 2회/);
    const last = await run(13);
    assert.match(last.block, /이번 포함 1회/);
    assert.equal((await run(13)).block, last.block);
    assert.equal((await run(14)).block, '');
  }
  // The last visible ID may be renewed. No original time change, no model-only field on the wire.
  {
    const run = rig();
    await run(1, [ask(spawn), hold]);
    const first = await run(2), id = firstId(first);
    await run(3);
    const renewed = await run(4, [{ ...hold, prefetch: [wall], recall_keep: [id, id, 4, 'g9999'] }]);
    assert.doesNotMatch(JSON.stringify(renewed.out), /recall_keep|g9999/);
    assert.deepEqual(renewed.log.item_names.raw, { ...hold, for: { report: 4, goal_rev: 1 } });
    assert.equal((await run(4)).block, renewed.block);
    assert.equal((await run(5, [hold], { member: 'grok' })).block, '');
    assert.equal((await run(5, [hold], { world: other })).block, '');
    const disabled = await run(5, [reserve], { report: { wake: { trigger: 'smelt_overlap' } } });
    assert.equal(disabled.block, '');
    assert.equal(disabled.out.prefetch_used, false);
    assert.equal((await run(6, [], { late: true })).out.calls, 0);
    const pf = await run(7, [ask(miss), hold]);
    assert.equal(pf.block, first.block);
    assert.equal(pf.out.prefetch_used, true);
    assert.match(pf.turns[1], /직전 성공 '벽'/);
    const after = await run(8, [ask(miss), hold]);
    assert.doesNotMatch(after.turns[1], /직전 성공/);
    assert.equal(after.out.prefetch_used, false);
    assert.match(after.block, /rule 벽 .*보고 7, .*이번 포함 3회/);
    assert.match(after.block, /rule 스폰 .*보고 1, .*이번 포함 2회/);
    assert.equal((await run(1)).block, '');
  }
  // A no-search answer may schedule the next eligible decision. A retry never spends that reservation.
  {
    const run = rig();
    const overlap = { report: { wake: { trigger: 'smelt_overlap' } } };
    await run(1, [reserve], overlap);
    assert.equal((await run(1)).out.prefetch_used, false);
    assert.equal((await run(2)).out.prefetch_used, true);
    assert.equal((await run(3)).out.prefetch_used, false);
    let now = 0;
    const store = new PrefetchStore(100, () => now);
    store.put('m', [spawn]);
    now = 80;
    store.put('m', [wall]);
    const p = store.take('m');
    assert.deepEqual(p, { queries: [spawn], atMs: 0 });
    store.giveBack('m', p);
    now = 101;
    assert.equal(store.take('m'), null);
  }
  // New delivered results supersede the old item and a simultaneous keep request.
  {
    const run = rig();
    await run(1, [ask(spawn), reserve]);
    const same = await run(2);
    assert.equal(same.block, '');
    assert.equal(same.out.prefetch_used, true);
    const first = await run(3);
    assert.match(first.block, /보고 2,/);
    const keep = { ...hold, recall_keep: [firstId(first)] };
    await run(4, [ask(spawn), keep]);
    const next = await run(5, [{ ...reserve, recall_keep: [firstId(first)] }]);
    assert.equal(rows(next).length, 1);
    assert.match(next.block, /보고 4, .*이번 포함 3회/);
    assert.notEqual(firstId(next), firstId(first));
    await run(6, [failed]);
    const retry = await run(7);
    assert.equal(retry.out.prefetch_used, false);
    assert.match(retry.block, /보고 4, .*이번 포함 2회/);
    const foreign = { ...reserve, recall_keep: [firstId(next)], for: { report: 8, goal_rev: 9 } };
    await run(8, [foreign]);
    const after = await run(9);
    assert.equal(after.block, '');
    assert.equal(after.out.prefetch_used, false);
    const aborted = await run(10, [{ ...reserve, recall_keep: ['g4'] }], { abort: true });
    assert.equal(aborted.out.error, 'aborted');
    assert.doesNotMatch(aborted.out.raw, /recall_keep/);
    assert.equal((await run(11)).out.prefetch_used, false);
  }
  // Missing or malformed decision numbers cannot renew or schedule a query.
  for (const ref of [undefined, null, '4', { report: 4 }, { goal_rev: 1 }, { report: 3, goal_rev: 1 }]) {
    const run = rig();
    await run(1, [ask(spawn), hold]);
    const id = firstId(await run(2));
    await run(3);
    await run(4, [{ ...reserve, recall_keep: [id], for: ref }]);
    const next = await run(5);
    assert.equal(next.block, '');
    assert.equal(next.out.prefetch_used, false);
  }
  // Only the replacement answer controls extensions on recheck.
  {
    const first = answerFields({ ...reserve, recall_keep: ['g1', 3] }, {}, [{}]);
    assert.deepEqual(first.recallKeep, ['g1']);
    Object.assign(first, answerFields(hold, {}, [{}, {}]));
    assert.equal(first.recallKeep, null);
    assert.equal(first.prefetch, null);
    assert.deepEqual(first.raw, hold);
    assert.deepEqual(first.answer, hold);
  }
  // Real query conversion and revalidation in a changing character view. A new station requires a new query.
  {
    const store = new RecentGameStore();
    const view = names => openView(game, { seenId: names.map(n => Number(game.byName.get(n).slice(2))) });
    const ctx = { game, view: view(['Wood', 'Plank']) };
    const turn = (report_id, queries = []) => {
      const d = store.begin('W/M', { report_id, goal_rev: 1 }, ctx);
      const block = d.display();
      for (const q of queries) runQuery(ctx, q, d.queryOptions);
      d.delivered();
      d.finish([]);
      return block;
    };
    const how = { q: 'game', op: 'how', target: 'Plank,Wood' };
    turn(1, [how, { ...how, op: 'uses', target: 'Wood' }, miss, rule('')]);
    const before = turn(2);
    assert.match(before, /아직 본 적 없는 제작대/);
    assert.doesNotMatch(before, /남은 횟수가 끝나면 사라진다/);
    assert.equal(rows({ block: before }).length, 3);
    const briefText = fs.readFileSync(path.resolve(import.meta.dirname, '../brief.md'), 'utf8');
    assert.ok(briefText.includes(`다음 ${LIFE}번의 판단`) && briefText.includes(`다음부터 ${LIFE}번`) && briefText.includes('"recall_keep"'),
      'brief.md recall_keep rule matches recent-game.mjs LIFE constant');
    assert.equal(LIMIT, 6);
    ctx.view = view(['Wood', 'Plank', 'TableSaw']);
    const changed = turn(3, [how]);
    assert.doesNotMatch(changed, /널빤지.*만드는 곳/);
    assert.match(turn(4), /테이블톱.*재료/);
    turn(5, ['스폰', '벽', '기지', '강화', '땅', '적'].map(rule));
    const limited = turn(6);
    assert.equal(rows({ block: limited }).length, 6);
    assert.doesNotMatch(limited, /널빤지/);
  }
  // Replay the recorded input through the same assembler. A recent-only block never sets prefetchedFlag.
  {
    const run = rig();
    await run(1, [ask(spawn), hold]);
    const { scene, turns } = await run(2);
    assert.equal(scene.select_in.prefetchedFlag, false);
    const tree = await loadTree(path.resolve(import.meta.dirname, '../../..'), process.env.KG_DATA);
    const rebuilt = await rebuildScene(tree, root, 'test', scene);
    assert.equal(rebuilt.turn, turns[0]);
    delete scene.blocks.recentGame;
    assert.doesNotMatch((await rebuildScene(tree, root, 'old', scene)).turn, /최근 게임 조회/);
  }
  console.log('recent-game OK');
} finally {
  fs.rmSync(root, { recursive: true, force: true });
}
