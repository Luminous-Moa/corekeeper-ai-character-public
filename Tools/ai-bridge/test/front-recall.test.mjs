// The farm words of the host (which of them ask for the tiles), the farm hint of the front's first turn, and what the game
// queries say. Run with KG_DATA pointing at the built game graph. The gate and the front's model stay local.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { openView } from '../../knowledge/kg.mjs';
import { currentGameResult } from '../memquery.mjs';
import { createFront, gateRequest, nameList, wantTilesFor } from '../front.mjs';
import { context, findGame, runQuery, runQueries } from '../memgraph.mjs';
import { createPlan } from '../plan.mjs';
import { goalFrom, eventsFrom, makePlanBody, makeSideBundle } from './report-fixture.mjs';

const { game } = findGame(process.env.KG_DATA || undefined);
assert.ok(game, 'Set KG_DATA to the game graph directory');
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'front-recall-'));
const world = 'a'.repeat(32), member = 'claude';
const dir = path.join(root, world, member);
fs.mkdirSync(dir, { recursive: true });
const open = () => context({ root, world, member, game, tile: [0, 0] });
const say = (text) => ({ wake: { trigger: 'host_said' }, timeline: [], state: { work: { host_orders: [{ id: 7, text, state: '받음', active: true }] } } });
const run = async (front, ctx, report, extra = {}) => {
  const r = await front.run({ world, member, name: 'Claude', reportId: 7, ctx, report, goalFacts: goalFrom(report), ...extra });
  return { log: r.log, ...r.place() };
};
// a front that asks these queries once and answers with the lines picked; turns: what it was sent
const ask = (queries, { lines = ['1.1'], turns = [], ...cfg } = {}) => createFront({
  cfg: { memFront: true, memFrontGateN: 1, ...cfg }, env: {}, gate: async () => ({ ok: true, pPast: 1, pGame: 0 }),
  open: () => { let n = 0; return { say: async (turn) => { turns.push(turn); return { ok: true, ms: 1, text: JSON.stringify(n++ ? { decision: 'answer', found: 'x', lines } : { decision: 'recall', recall: queries }) }; } }; },
});

// The grade stands after a seen item's name and on its about line; an item not seen is not told of.
function checkGrades() {
  const ctx = open(), eye = 'SlimeBossCrystal', key = game.byName.get(eye);
  assert.equal(key, 'o:2501');
  assert.ok(!nameList(ctx).includes(eye) && !runQuery(ctx, { q: 'about', target: eye }).text.includes('전설'));
  // named in its own answer, never seen: found, with no grade
  ctx.idx.add({ id: 9, kind: 'chat', sess: 's', t: 1700000000, play: 1, d: { role: 'self', text: 'x', about: ['n:' + eye] } });
  assert.match(runQuery(ctx, { q: 'about', target: eye }).text, /^o:2501 글러치 눈\(SlimeBossCrystal\): /m);
  ctx.idx.add({ id: 1, kind: 'item_first', sess: 's', t: 1700000000, play: 1, ents: ['item:' + eye], d: { item: eye, count: 1 } });
  ctx.view = { ...ctx.view, open: new Set([key, game.byName.get('Wood'), game.byName.get('CavelingBrute')]) };
  const lines = nameList(ctx).split('\n');
  assert.ok(lines.includes('o:2501 글러치 눈(SlimeBossCrystal) / Glurch Eye (전설)'), lines.join('\n'));
  assert.equal(lines.filter(l => /\((?:희귀|에픽|전설)\)$/.test(l)).length, 1);
  assert.match(runQuery(ctx, { q: 'about', target: 'o:2501 글러치 눈(SlimeBossCrystal) / Glurch Eye (전설)' }).text, /^o:2501 글러치 눈\(SlimeBossCrystal\) \(전설\): /m);
}

async function checkReplantQueryTurn() {
  const ctx = open(), host = 'Luminous', utt = '@Claude 네가 캤던 곳에 다시 심어 봐.';
  ctx.idx.add({ id: 1, kind: 'chat', sess: 's', t: 1700000000, play: 1, d: { role: 'host', from: host, text: '먼저 수확해 줘' } });
  const rep = { ...say(utt), timeline: [{ kind: 'chat', id: 1, ago_s: 5, who: 'Claude', is_me: true, text: '거뒀어' }, { kind: 'chat', id: 2, ago_s: 0, who: host, host: true, text: utt, to_me: true }] };
  const side = { eventsFacts: eventsFrom(rep) };
  const note = '[농사 위치] 지난 수확지는 {"q":"goal","key":"g:farm"}으로 먼저 확인한다. 성공한 칸은 농사 실행 기록에 있다.';
  const gates = [], calls = [];
  let fail = false;
  const front = createFront({
    cfg: { memFront: true, memFrontGateN: 1 }, env: {},
    gate: async req => { gates.push(req); return { ok: true, pPast: 1, pGame: 0 }; },
    open: () => ({ say: async (turn) => { calls.push(turn); return fail ? { ok: false, detail: 'timeout' } : { ok: true, ms: 1, text: '{"decision":"answer"}' }; } }),
  });
  const hintOf = (turn) => turn.split('\n').filter(l => l.startsWith('[농사 위치]'));
  const result = await run(front, ctx, rep, side);
  assert.deepEqual(gates, [gateRequest({ member, host, utt })]);
  assert.equal(calls.length, 1);
  assert.ok(calls[0].endsWith('\nClaude(나): 거뒀어\n' + note + '\nLuminous(호스트): ' + utt), calls[0].slice(-400));
  assert.equal(result.log.utt, utt);
  await run(front, ctx, say('@Grok 캤던 곳에 다시 심어 봐'));
  await run(front, ctx, say('수확한 곳에 심어'), { signal: AbortSignal.abort() });
  assert.equal(calls.length, 1);
  for (const text of ['@모두 캤던 곳에 다시 심어 봐', '@Claude @Grok 캤던 곳에 심어', '거둔 곳에는 심지 마',
    '수확 위치는 됐어. 수량만 알려 줘', '어디에 심었어?', '기지에서 한 일 전부 알려줘']) {
    await run(front, ctx, say(text));
    assert.ok(calls.at(-1).endsWith(text) && !hintOf(calls.at(-1)).length, text);
  }
  const overheard = { wake: { trigger: 'host_said' }, timeline: [{ kind: 'chat', id: 3, ago_s: 0, who: host, host: true, text: '캤던 곳에 심어 봐', to_me: false }] };
  await run(front, ctx, overheard, { eventsFacts: eventsFrom(overheard) });
  assert.deepEqual(hintOf(calls.at(-1)), []);
  const spoken = calls.length;
  assert.equal((await run(front, ctx, { wake: { trigger: 'periodic' }, timeline: [] })).log, null); // only the host's words
  assert.equal(calls.length, spoken);
  const recent = '[농사 위치] 수확과 그 뒤의 심기가 서로 다른 실행일 수 있다. 최근 농사 목표를 각각 {"q":"goal","key":"목표 키"}로 확인한다. ';
  const add = (c, id, item, { key = item ? 'farm:' + item : 'farm', seen = true, outcome = 'completed', kind = 'goal_end' } = {}) => {
    const run = 's.' + id;
    c.idx.add({ id, kind, run, sess: 's', t: 1700000000 + id, play: id, ents: seen && item ? ['item:' + item] : [],
      d: { key, item, run, outcome } });
  };
  let orderId = 7;
  const expectHint = async (c, expected) => {
    const request = { ...rep, state: { work: { host_orders: [{ ...rep.state.work.host_orders[0], id: ++orderId }] } } };
    const before = calls.length;
    await run(front, c, request, side);
    assert.equal(calls.length, before + 1);
    assert.deepEqual(hintOf(calls.at(-1)), [expected]);
  };
  add(ctx, 536, '');
  await expectHint(ctx, note); // the current TPC's one farm key
  add(ctx, 542, 'HeartBerrySeed');
  add(ctx, 551, 'HeartBerryPlant');
  await expectHint(ctx, recent + 'g:farm:HeartBerryPlant, g:farm:HeartBerrySeed, g:farm');
  add(ctx, 552, 'BombPepperSeed', { outcome: 'blocked' });
  add(ctx, 553, 'HeartBerrySeed', { outcome: 'replaced' });
  await expectHint(ctx, recent + 'g:farm:HeartBerrySeed, g:farm:BombPepperSeed, g:farm:HeartBerryPlant, g:farm');
  const single = open();
  add(single, 1, 'HeartBerrySeed');
  add(single, 2, 'CarrockSeed', { seen: false });
  add(single, 3, 'NoSuchSeed');
  add(single, 4, 'HeartBerrySeed', { key: 'farm:HeartBerrySeed\nextra' });
  add(single, 5, 'HeartBerryPlant', { kind: 'goal_start' });
  add(single, 6, 'HeartBerryPlant', { key: 'store:HeartBerryPlant' });
  add(single, 7, 'HeartBerrySeed', { key: 'farm:HeartBerryPlant' });
  await expectHint(single, recent + 'g:farm:HeartBerrySeed');
  single.view = { ...single.view, open: new Set([game.byName.get('CarrockSeed')]) };
  await expectHint(single, recent + 'g:farm:CarrockSeed, g:farm:HeartBerrySeed');
  // Even if both item ids appear in memory and the view, exclude the player id and player type independently.
  const tainted = open(), plant = game.byName.get('HeartBerryPlant');
  add(tainted, 1, 'Player');
  add(tainted, 2, 'HeartBerryPlant');
  tainted.view = { ...tainted.view, open: new Set(['o:6000', plant]) };
  tainted.game = { ...game, nodes: { ...game.nodes,
    'o:6000': { ...game.nodes['o:6000'], type: 'NonUsable' }, [plant]: { ...game.nodes[plant], type: 'PlayerType' } } };
  assert.equal(nameList(tainted), '');
  await expectHint(tainted, note);
  fail = true;
  const retry = say('크리스탈에서는 못 심어. 캤던 곳에 심어봐');
  const failed = await run(front, ctx, retry);
  assert.ok(calls.at(-1).includes(recent));
  assert.equal(failed.log.end, 'failed');
}

function planCase({ enabled = true, recall = true } = {}) {
  const q = { q: 'goal', key: 'g:farm' }, turns = [], frontTurns = [];
  let pending, line, reportId = 0;
  const decide = createPlan({
    MEMBERS: { claude: { name: 'Claude', cli: 'claude' }, grok: { name: 'Grok', cli: 'grok' } },
    cfg: { aiPlayers: root, prefetchTtlMin: 30, recall },
    game, front: ask([q], { memFront: enabled, lines: ['1.1-1.9'], turns: frontTurns }),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
    busy: new Set(),
    briefFor: () => 'BRIEF', log: entry => { line = entry; }, recallLog: () => {},
    call: async (who, brief, turn) => {
      turns.push(turn);
      const answer = pending-- > 0 ? { decision: 'recall', recall: [q] } : { decision: 'hold' };
      return { ok: true, text: JSON.stringify(answer), ms: 1, detail: '' };
    },
  });
  return async (report, requests = 0, signal = null) => {
    pending = requests;
    turns.length = frontTurns.length = 0;
    line = null;
    const body = makePlanBody({ member, world, report_id: ++reportId, goal_rev: 1, report, sides: makeSideBundle(report, {}, { include: ['goal_facts', 'events_facts'] }) });
    await decide(body, Date.now(), () => false, signal);
    return { ...line, turns: turns.slice(), frontTurns: frontTurns.slice() };
  };
}

try {
  const ctx = open();
  const wants = (text, signal, graph = game) => {
    const report = say(text);
    return wantTilesFor(report, member, undefined, { goalFacts: goalFrom(report), signal, game: graph });
  };
  const synthetic = { nodes: { 'o:9999': { role: ['ore'], ko: '별 빛+ 광석' } } };
  assert.equal(wants('응. 별빛+을 캤던 곳에 심어', undefined, synthetic), false);
  assert.equal(wants('별빛을 캤던 곳에 심어', undefined, synthetic), true);
  for (const graph of [null, { nodes: {} }]) {
    for (const term of ['광석', '돌', '옥타린']) assert.equal(wants(term + ' 캤던 곳에 심어', undefined, graph), false);
    assert.equal(wants('원기베리 캤던 곳에 심어봐', undefined, graph), true);
  }
  for (const text of ['거둔 곳에 심어 봐', '수확했던 칸을 보여 줘', '농사한 밭이 어디야?', '심었던 위치는?', '그 자리에 다시 심자',
    '어디에 심었고 어디에 보관했어?', '보관한 씨앗 어디에 심었어?', '씨앗은 보관했어? 수확 위치 알려줘',
    '어디에 심었어?', '몇 칸 심었고 어디에 심었어?', '몇 칸 말고 어디에 심었어?', '거둔 곳에는 심지 마', '그곳에 심지 마', '캤던 곳에는 심지 마',
    '어느 밭을 일군 거야?', '물 준 자리에 심을 거야', '그곳에 물을 줘', '크리스탈에서는 못 심어. 캤던 곳에 심어봐',
    '@Claude 크리스탈 블록에서는 못 심어. 네가 원기베리 캤던 곳에 심어봐.']) assert.equal(wants(text), true, text);
  for (const text of ['', '@Grok 거둔 곳에 심어 줘', '구리 캤던 곳에 심어', '다 했어?', '수확한 칸 수 알려 줘', '그 자리에 보관해',
    '옥타린 캤던 곳에 심어 봐', '팔색석을 캤던 자리에 심어', '태양석 캤던 곳에 심자', '수확한 좌표는 보여 줄 필요가 없어',
    '수확 위치는 안 알려줘도 돼. 몇 칸 거뒀어?', '수확한 위치는 안 알려 줘도 돼. 수량만 알려 줘.',
    '수확한 좌표는 말해 주지 마', '어디에 심었는지는 필요 없어', '어디에 심었는지 묻지 않을게', '여기에 심지 마',
    '원기베리 수확량 어디까지 했어?', '거둔 곳은 됐고 수확한 양만 알려줘', '수확한 칸은 어디까지 했어?',
    '수확한 위치는 말하지 마', '거둔 곳 말고 개수만', '캤던 곳이 어디야?', '몇 칸 심었어?', '어디? 수확은 끝났어?']) assert.equal(wants(text), false, text);
  assert.equal(wants('거둔 곳에 심어 봐', AbortSignal.abort()), false);
  assert.equal(wantTilesFor({ wake: { trigger: 'periodic' }, timeline: [] }, member, undefined, { game, goalFacts: goalFrom(say('거둔 곳은?')) }), false);
  const miss = { q: 'game', op: 'rule', target: '심기' };
  const direct = runQuery(ctx, miss);
  assert.equal(direct.hits, 0);
  assert.match(direct.text, /^게임 규칙 '심기' 0건\..*목차.*target.*비워.*$/);
  assert.doesNotMatch(direct.text, /직전|\n/);
  assert.match(runQuery(ctx, { ...miss, target: '' }).text, /규칙 \d+개/);
  const hiddenOnly = { ...ctx, game: { nodes: { 'r:dev': { facts: 'farm', text: 'secret' } } } };
  assert.match(runQuery(hiddenOnly, miss).text, /규칙 자료 없음/);
  assert.equal(runQuery({ ...ctx, game: null }, miss).err, 'nodata');
  assert.equal(runQuery(ctx, { ...miss, op: '?' }).err, 'arg');
  assert.ok(runQueries(ctx, [miss]).text.endsWith(direct.text));

  const rules = { ...ctx, game: { nodes: {
    'r:private': { facts: 'farm', title: '비공개', topics: ['작물'], text: 'secret' },
    'r:first': { facts: 'farm', open: true, title: '생장 조건', topics: ['작물'], pub: '공개 사실', text: 'secret' },
    'r:second': { facts: 'farm', open: true, title: '다른 규칙', topics: ['작물'], pub: '두 번째' },
    'r:plain': { topics: ['손질'], text: '제목이 없는 규칙' },
  } } };
  const crop = { ...miss, target: '작물' }, plain = { ...miss, target: '손질' };
  const found = [], opts = { ruleHistory: {}, onGameResult: r => found.push(r) };
  const orderedRules = runQueries(rules, [miss, crop, miss], opts).items.map((x) => x.lines.map((l) => l.text).join('\n'));
  assert.ok(orderedRules[0].endsWith(direct.text));
  assert.match(orderedRules[2], /직전 성공 '작물'.*생장 조건/);
  assert.doesNotMatch(orderedRules[2], /비공개|secret|다른 규칙|공개 사실/);
  runQueries(rules, [{ ...miss, target: '' }], opts);
  assert.ok(runQueries(rules, [miss], opts).text.endsWith(orderedRules[2].split('\n').at(-1)));
  const untitled = runQueries(rules, [plain, miss], opts).text.split('\n').at(-1);
  assert.match(untitled, /직전 성공 '손질'/);
  assert.doesNotMatch(untitled, /생장 조건|제목/);
  assert.ok(runQueries(rules, [miss]).text.endsWith(direct.text));
  const mixedRules = runQueries(rules, [{ ...crop, target: '작물 r:private' }, miss], opts);
  assert.ok(mixedRules.log[0].hits > 0 && mixedRules.text.endsWith(direct.text));
  assert.deepEqual(found.map(r => r.target), ['작물', '손질']);
  assert.match(found[0].summary, /2건.*생장 조건/);
  assert.doesNotMatch(JSON.stringify(found), /secret|비공개|공개 사실|private/);
  assert.ok(currentGameResult(rules, found[0]));
  const changed = { ...rules.game.nodes, 'r:second': { ...rules.game.nodes['r:second'], pub: '수정됨' } };
  assert.equal(currentGameResult({ ...rules, game: { nodes: changed } }, found[0]), false);
  assert.equal(currentGameResult(hiddenOnly, found[0]), false);

  const beforeSaw = { ...ctx, view: openView(game, { seenId: [1030] }) };
  const afterSaw = { ...ctx, view: openView(game, { seenId: [1030, 4009] }) };
  const how = { q: 'game', op: 'how', target: '널빤지, Plank, 테이블톱, 나무' };
  const uses = { q: 'game', op: 'uses', item: 'Plank' };
  const find = { q: 'game', op: 'find', target: '나무, 널빤지' };
  const station = { q: 'game', op: 'station', target: '테이블톱' };
  const results = [], collect = { onGameResult: r => results.push(r) };
  const queries = [how, uses, find, station];
  assert.deepEqual(runQueries(beforeSaw, queries, collect), runQueries(beforeSaw, queries));
  assert.deepEqual(results.map(r => [r.op, r.target]), [['how', 'o:1030'], ['how', 'o:1610'], ['uses', 'o:1030'], ['find', find.target]]);
  assert.match(results[0].summary, /널빤지.*아직 본 적 없는 제작대/);
  assert.match(results[3].summary, /건.*나무/);
  assert.doesNotMatch(JSON.stringify(results), /테이블톱|4009|TableSaw/);
  assert.ok(results.every(r => !r.summary.includes('\n') && currentGameResult(beforeSaw, r)));
  assert.equal(currentGameResult(ctx, results[0]), false);
  assert.equal(currentGameResult(afterSaw, results[0]), false);
  assert.equal(currentGameResult(afterSaw, results[3]), false);
  assert.equal(currentGameResult({ ...beforeSaw, view: null }, results[0]), false);
  results.length = 0;
  const mixedFind = runQueries(beforeSaw, [{ ...find, target: '나무,o:4009' }], collect);
  assert.ok(mixedFind.log[0].hits > 0 && results.length === 0);
  runQueries(afterSaw, [station, how, { ...how, target: '1,2,3,4,5,6,널빤지' }], collect);
  assert.deepEqual(results.map(r => r.target), ['o:4009', 'o:1030', 'o:4009', 'o:1610', 'o:1030']);
  assert.match(results[0].summary, /테이블톱.*널빤지/);
  assert.match(results[1].summary, /만드는 곳: 테이블톱.*재료: 나무.*×1/);
  assert.ok(results.every(r => currentGameResult(afterSaw, r)));
  console.log('Game recall OK: ordered public rule hits and misses, single targets, discovery and changed facts');

  checkGrades();
  await checkReplantQueryTurn();
  // the tiles of a harvest are given only when the words ask for them, and then all of them
  const tiles = Array.from({ length: 64 }, (_, i) => [10000000 + i, -10000000 - i]);
  const event = { id: 1, kind: 'goal_end', run: 's.1', sess: 's', t: 1700000000, play: 1, world, char: member,
    d: { run: 's.1', key: 'farm', mode: 'harvest', outcome: 'completed', item: '', where: 'farm',
      acts: [{ act: 'farm.harvest', item: '', where: 'farm', ok: tiles.length, fail: 0, tiles }] } };
  fs.writeFileSync(path.join(dir, 'events.jsonl'), JSON.stringify(event) + '\n');
  const location = say('수확한 위치를 알려 줘');
  const withoutTiles = ['수확한 위치는 안 알려 줘도 돼. 몇 칸 거뒀어?', '수확한 위치는 필요하지 않아. 몇 칸 거뒀어?',
    '어디에 심었는지 알려 줄 필요는 없어', '수확 위치는 됐어. 수량만 알려 줘',
    '씨앗을 어디에 보관했어?', '수확한 씨앗을 어디에 넣었어?', '수확하고 어디에 보관했어?'].map(say);
  const ore = say('옥타린 캤던 곳에 심어 봐');
  const avoid = say('거둔 곳에는 심지 마');
  const directPlan = planCase({ enabled: false });
  for (const [rep, expected, signal] of [[location, true], [avoid, true], ...withoutTiles.map(rep => [rep, false]), [ore, false],
    [{ ...location, wake: { trigger: 'periodic' } }, false], [say('@Grok 거둔 곳에 심어 봐'), false], [location, false, AbortSignal.abort()]]) {
    const r = await directPlan(rep, 1, signal);
    assert.equal(r.error, null);
    assert.equal(r.front, undefined);
    assert.equal(r.rounds, 1);
    assert.equal(r.recall[0].queries[0].err, null);
    assert.match(r.turns[1], /수확 64칸/);
    assert.equal(r.turns[1].includes('x='), expected, JSON.stringify(rep));
  }
  const enabled = planCase();
  for (const rep of [...withoutTiles, ore, say('수확량 어디까지 했어?')]) {
    const { turns } = await enabled(rep);
    assert.match(turns[0], /수확 64칸/);
    assert.doesNotMatch(turns[0], /x=/);
  }
  const every = /x=10000000 [^\n]+x=10000063 /;
  assert.match((await enabled(avoid)).turns[0], every);
  const exhausted = await enabled(location, 4);
  assert.equal(exhausted.error, 'parse');
  assert.equal(exhausted.turns.length, 4);
  assert.deepEqual(exhausted.recall.map((r) => r.queries.length), [1, 0, 0]); // the same query again never runs
  assert.equal(exhausted.recall_end, 'repeat');
  assert.match(exhausted.turns[0], /recall로 이어 찾는다/);
  const noSearch = async (plan, rep, required) => {
    const r = await plan(rep, 1);
    assert.equal(r.error, null);
    assert.equal(r.turns.length, 2);
    assert.equal(r.rounds, 0);
    assert.match(r.turns[0], required);
    assert.doesNotMatch(r.turns[0], /recall로 이어 찾는다/);
  };
  await noSearch(planCase({ recall: false }), location, every);
  assert.equal((await enabled({ wake: { trigger: 'smelt_overlap' }, timeline: [] }, 1)).recall[0].queries[0].err, null); // a smelt overlap may search too
} finally {
  fs.rmSync(root, { recursive: true, force: true });
}
console.log('FRONT RECALL CHECKS OK');
