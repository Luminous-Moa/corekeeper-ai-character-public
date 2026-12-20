// Run with KG_DATA pointing at the built game graph. Gate and query generation stay local.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { openView, ruleKeys } from '../../knowledge/kg.mjs';
import { currentGameResult } from '../memquery.mjs';
import { createFront, fallbackQueries, gateRequest, nameList, queryParts, splitParts, splitQueries, wantTilesFor } from '../front.mjs';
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
const ask = (queries, cfg = {}) => createFront({
  cfg: { memFront: true, memFrontGateN: 1, ...cfg }, env: {},
  gate: async () => ({ ok: true, pPast: 1, pGame: 0 }),
  call: async () => ({ ok: true, text: JSON.stringify({ recall: queries }) }),
});
const run = (front, ctx, report, extra = {}) => front.run({
  world, member, name: 'Claude', reportId: 7, ctx, report, goalFacts: goalFrom(report), ...extra,
});

function farmScene(total = 32, harvest = true) {
  const ctx = open();
  const add = (id, key, src, act, item = '') => {
    const run = 's.' + id;
    ctx.idx.add({ id, kind: 'goal_end', run, sess: 's', t: 1700000000 + id, play: id, d: {
      run, key, source: 'llm', source_raw: 'llm:claude#' + src, item, tile: [0, 0], outcome: 'completed',
      acts: act ? [{ act: 'farm.' + act, item, where: 'farm', ok: 1, fail: 0, tiles: [[1, 2]] }] : [],
    } });
  };
  add(1, 'farm', 1, harvest ? 'harvest' : 'water');
  add(2, 'farm:HeartBerrySeed', 1, 'plant', 'HeartBerrySeed');
  add(3, 'farm:HeartBerryPlant', 1, 'water', 'HeartBerryPlant');
  add(4, 'store:HeartBerrySeed', 2, null, 'HeartBerrySeed');
  add(5, 'store:Wood', 1, null, 'Wood');
  for (let id = 6; id <= total; id++) add(id, 'smelt:IronBar', 3, null, 'IronBar');
  return ctx;
}

async function checkReplantQueryTurn() {
  const ctx = open(), host = 'Luminous', utt = '@Claude 네가 캤던 곳에 다시 심어 봐.';
  ctx.idx.add({ id: 1, kind: 'chat', sess: 's', t: 1700000000, play: 1, d: { role: 'host', from: host, text: '먼저 수확해 줘' } });
  const rep = { ...say(utt), timeline: [{ kind: 'chat', id: 1, ago_s: 5, who: 'Claude', is_me: true, text: '거뒀어' }, { kind: 'chat', id: 2, ago_s: 0, who: host, host: true, text: utt, to_me: true }] };
  const side = { eventsFacts: eventsFrom(rep) };
  const note = '[농사 위치] 지난 수확지는 {"q":"goal","key":"g:farm"}으로 먼저 확인한다. 성공한 칸은 농사 실행 기록에 있다.';
  const selected = [{ q: 'find', text: '캤' }, { q: 'about', target: 'p:Luminous' }];
  const gates = [], calls = [];
  let fail = false;
  const front = createFront({
    cfg: { memFront: true, memFrontAll: true, memFrontGateN: 1 }, env: {},
    gate: async req => { gates.push(req); return { ok: true, pPast: 1, pGame: 0 }; },
    call: async (system, turn) => {
      calls.push({ system, turn });
      return fail ? { ok: false, err: 'timeout' } : { ok: true, text: JSON.stringify({ recall: selected }) };
    },
  });
  const result = await run(front, ctx, rep, side);
  const base = queryParts(ctx, 'Claude', utt, { all: true, chat: ['Claude(나): 거뒀어'] });
  const last = '\n\nLuminous(호스트): ' + utt;
  assert.ok(base.turn.endsWith(last));
  assert.deepEqual(gates, [gateRequest({ member, host, utt })]);
  assert.deepEqual(calls, [{ system: base.system, turn: base.turn.slice(0, -last.length) + '\n\n' + note + last }]);
  assert.equal(result.log.utt, utt);
  assert.deepEqual(result.log.queries, selected);
  assert.ok(result.block && !result.block.includes(note));
  const again = await run(front, ctx, rep, { ...side, reportId: 8 });
  assert.equal(again.log.reuse.report_id, 7);
  assert.deepEqual(again.log.queries, selected);
  assert.equal(gates.length, 1);
  assert.equal(calls.length, 1);
  await run(front, ctx, say('@Grok 캤던 곳에 다시 심어 봐'));
  await run(front, ctx, say('수확한 곳에 심어'), { signal: AbortSignal.abort() });
  assert.equal(calls.length, 1);
  for (const text of ['@모두 캤던 곳에 다시 심어 봐', '@Claude @Grok 캤던 곳에 심어', '거둔 곳에는 심지 마',
    '수확 위치는 됐어. 수량만 알려 줘', '어디에 심었어?', '기지에서 한 일 전부 알려줘']) {
    await run(front, ctx, say(text));
    assert.deepEqual(calls.at(-1), queryParts(ctx, 'Claude', text, { all: true }));
  }
  const overheard = { wake: { trigger: 'host_said' }, timeline: [{ kind: 'chat', id: 3, ago_s: 0, who: host, host: true, text: '캤던 곳에 심어 봐', to_me: false }] };
  await run(front, ctx, overheard, { eventsFacts: eventsFrom(overheard) });
  assert.deepEqual(calls.at(-1), queryParts(ctx, 'Claude', overheard.timeline[0].text, { all: true }));
  await run(front, ctx, { wake: { trigger: 'periodic' }, timeline: [] });
  assert.match(calls.at(-1).turn, /\[지금 상황\]/);
  assert.ok(!calls.at(-1).turn.includes(note));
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
    const r = await run(front, c, request, side);
    assert.equal(calls.length, before + 1);
    assert.deepEqual(r.log.queries, selected);
    assert.deepEqual(calls.at(-1).turn.split('\n').filter(l => l.startsWith('[농사 위치]')), [expected]);
  };
  add(ctx, 536, '');
  await expectHint(ctx, note); // the current TPC's one farm key
  add(ctx, 542, 'HeartBerrySeed');
  add(ctx, 551, 'HeartBerryPlant');
  await expectHint(ctx, recent + 'g:farm:HeartBerryPlant, g:farm:HeartBerrySeed, g:farm');
  add(ctx, 552, 'BombPepperSeed', { outcome: 'blocked' });
  add(ctx, 553, 'HeartBerrySeed', { outcome: 'replaced' });
  await expectHint(ctx, recent + 'g:farm:HeartBerrySeed, g:farm:BombPepperSeed, g:farm:HeartBerryPlant');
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
  const fallback = await run(front, ctx, retry);
  assert.ok(calls.at(-1).turn.includes(recent));
  assert.equal(fallback.log.fallback, true);
  assert.deepEqual(fallback.log.queries, fallbackQueries(retry, { host, speech: true, utt: retry.state.work.host_orders[0].text, game, goalFacts: goalFrom(retry) }));
}

function planCase({ enabled = true, recall = true, budget = 1 } = {}) {
  const q = { q: 'goal', key: 'g:farm' }, turns = [];
  let pending, line, reportId = 0;
  const decide = createPlan({
    MEMBERS: { claude: { name: 'Claude', cli: 'claude' }, grok: { name: 'Grok', cli: 'grok' } },
    cfg: { aiPlayers: root, memoryIndex: false, prefetchTtlMin: 30, recall, recallBudget: { claude: budget } },
    game, front: ask([q], { memFront: enabled, memFrontAll: enabled }),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) },
    busy: new Set(), lat: { claude: [] }, p90Sec: () => 10, DEADLINE_SEC: 120,
    briefFor: () => 'BRIEF', log: entry => { line = entry; }, recallLog: () => {},
    call: async (who, brief, turn) => {
      turns.push(turn);
      const answer = pending-- > 0 ? { decision: 'recall', recall: [q] } : { decision: 'hold' };
      return { ok: true, text: JSON.stringify(answer), ms: 1, detail: '' };
    },
  });
  return async (report, requests = 0, signal = null) => {
    pending = requests;
    turns.length = 0;
    line = null;
    const body = makePlanBody({ member, world, report_id: ++reportId, goal_rev: 1, report, sides: makeSideBundle(report, {}, { include: ['goal_facts', 'events_facts'] }) });
    await decide(body, Date.now(), () => false, signal);
    return { ...line, turns: turns.slice() };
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
  const a1 = { autoSpeech: true };
  const line = '이 낱말에 맞는 공개 규칙 없음';
  const direct = runQuery(ctx, miss);
  assert.equal(direct.hits, 0);
  assert.match(direct.text, /^게임 규칙 '심기' 0건\..*목차.*target.*비워.*$/);
  assert.doesNotMatch(direct.text, /직전|\n/);
  assert.match(runQuery(ctx, { ...miss, target: '' }).text, /규칙 \d+개/);
  assert.deepEqual(runQuery(ctx, miss, a1), { text: line, hits: 0 });
  assert.deepEqual(runQuery(ctx, { ...miss, autoSpeech: true, compactMiss: true }), direct);
  assert.match(runQuery(ctx, { q: 'game', op: 'rule', item: '심기' }, a1).text, /칸 이름을 고쳐 읽음.*\n이 낱말에 맞는 공개 규칙 없음$/);
  const key = ruleKeys(game, ctx.view)[0].slice(2);
  for (const target of [undefined, '', '   ', key, '스폰']) {
    const q = { ...miss, target };
    assert.deepEqual(runQuery(ctx, q, a1), runQuery(ctx, q));
    assert.notEqual(runQuery(ctx, q, a1).text, line);
  }
  const hiddenOnly = { ...ctx, game: { nodes: { 'r:dev': { facts: 'farm', text: 'secret' } } } };
  assert.match(runQuery(hiddenOnly, miss, a1).text, /규칙 자료 없음/);
  assert.deepEqual(runQuery(hiddenOnly, miss), runQuery(hiddenOnly, miss, a1));
  assert.equal(runQuery({ ...ctx, game: null }, miss).err, 'nodata');
  assert.equal(runQuery({ ...ctx, game: null }, miss, a1).err, 'nodata');
  assert.equal(runQuery(ctx, { ...miss, op: '?' }, a1).err, 'arg');
  const front = ask([miss], { memFrontAll: true });
  const automatic = await run(front, ctx, say('@Claude 거둔 곳에 심어 봐'), { recallOk: false });
  assert.ok(automatic.block.endsWith('\n' + line), automatic.log?.error);
  assert.doesNotMatch(automatic.block, /recall|규칙 \d+개/);
  assert.equal(automatic.log.results[0].err, null);
  assert.equal(automatic.log.results[0].chars, line.length);
  assert.ok((await run(front, ctx, { wake: { trigger: 'periodic' }, timeline: [] })).block.endsWith(direct.text));
  assert.ok(runQueries(ctx, [miss]).text.endsWith(direct.text));
  console.log('A1 OK: automatic miss %d chars, direct miss %d chars, explicit index preserved', line.length, direct.text.length);

  const rules = { ...ctx, game: { nodes: {
    'r:private': { facts: 'farm', title: '비공개', topics: ['작물'], text: 'secret' },
    'r:first': { facts: 'farm', open: true, title: '생장 조건', topics: ['작물'], pub: '공개 사실', text: 'secret' },
    'r:second': { facts: 'farm', open: true, title: '다른 규칙', topics: ['작물'], pub: '두 번째' },
    'r:plain': { topics: ['손질'], text: '제목이 없는 규칙' },
  } } };
  const crop = { ...miss, target: '작물' }, plain = { ...miss, target: '손질' };
  const found = [], opts = { ruleHistory: {}, onGameResult: r => found.push(r) };
  const orderedRules = splitParts(runQueries(rules, [miss, crop, miss], opts).text).parts;
  assert.ok(orderedRules[0].endsWith(direct.text));
  assert.match(orderedRules[2], /직전 성공 '작물'.*생장 조건/);
  assert.doesNotMatch(orderedRules[2], /비공개|secret|다른 규칙|공개 사실/);
  runQueries(rules, [plain, miss], { ...opts, autoSpeech: true });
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
  assert.deepEqual(results.map(r => r.target), ['o:4009', 'o:1030', 'o:4009', 'o:1610']);
  assert.match(results[0].summary, /테이블톱.*널빤지/);
  assert.match(results[1].summary, /만드는 곳: 테이블톱.*재료: 나무.*×1/);
  assert.ok(results.every(r => currentGameResult(afterSaw, r)));
  console.log('Game recall OK: ordered public rule hits and misses, single targets, discovery and changed facts');

  await checkReplantQueryTurn();
  const farm = farmScene();
  const goal = { q: 'goal', key: 'g:farm:HeartBerrySeed' };
  const about = { q: 'about', target: goal.key };
  const near = { q: 'near', place: 'here', radius: 24, show: ['farm', 'goal', 'talk'] };
  const follow = { q: 'follow', id: 'r:s.2' };
  const narrow = { autoSpeech: true, foldFarmGoals: true };
  const ordered = [near, goal, miss];
  const report = say('@Claude 크리스탈 블록에서는 못 심어. 캤던 곳에 심어봐');
  const first = ask(ordered);
  const nearPart = (r) => splitParts(r.block ?? r.text).parts.find((p) => p.includes('"q":"near"'));
  const ids = (r) => [...nearPart(r).matchAll(/^\[e:(\d+)\]/gm)].map((m) => m[1]);
  const full = runQueries(farm, ordered, a1);
  const applied = await run(first, farm, report);
  const short = nearPart(applied);
  assert.equal(applied.log.results[0].hits, full.log[0].hits);
  assert.match(short, /27개는 종류만 셈: 목표 끝 27\)/);
  assert.doesNotMatch(short, /IronBar/);
  for (let i = 1; i <= 5; i++) assert.ok(short.includes('[e:' + i + ']'));
  assert.equal(nearPart(await run(first, farm, report)), short);
  assert.match(nearPart(await run(first, farm, say('네가 거둔 자리에 다시 심어 줘!'))), /종류만 셈: 목표 끝 27/);
  for (const text of ['심지 마. 캤던 곳에 심어봐', '심지 마', '구리 캤던 곳에 심어', '심었던 곳을 다시 확인해 줘',
    '거둔 곳에 심고 제련도 알려 줘', '기지에서 한 일 전부 알려 줘', '@모두 캤던 곳에 심어 봐', '@Claude @Grok 캤던 곳에 심어 봐']) {
    assert.deepEqual(ids(await run(first, farm, say(text))), ids(full), text);
  }
  for (const to_me of [true, false]) {
    const chat = { wake: { trigger: 'host_said' }, timeline: [{ kind: 'chat', id: 1, ago_s: 0, who: 'Host', host: true, text: '수확했던 곳에 심어줘', to_me }] };
    const r = await run(first, farm, chat, { eventsFacts: eventsFrom(chat) });
    assert.deepEqual(ids(r), ids(to_me ? applied : full));
  }
  assert.equal((await run(first, farm, say('@Grok 캤던 곳에 심어봐'))).block, '');
  assert.equal((await run(first, farm, report, { signal: AbortSignal.abort() })).block, '');
  assert.deepEqual(ids(runQueries(farm, [near, about], narrow)), ids(applied));
  assert.equal(nearPart(runQueries(farm, [near, goal], { foldFarmGoals: true })), nearPart(full));
  assert.match(runQueries(farm, [{ ...near, foldFarmGoals: true }, goal]).text, /IronBar/);
  const unchanged = (c, qs) => assert.deepEqual(runQueries(c, qs, narrow), runQueries(c, qs, a1), JSON.stringify(qs));
  for (const alt of [undefined, ['farm'], ['farm', 'talk'], ['goal', 'events'], ['goal', '???']]) unchanged(farm, [{ ...near, show: alt }, goal]);
  for (const alt of [{ radius: -1 }, { radius: 'x' }, { place: '?' }, { place: 'tile:100,100' }]) unchanged(farm, [{ ...near, ...alt }, goal]);
  for (const other of [{ ...goal, before: 0 }, { ...goal, key: 'g:hoe' }, { ...goal, key: 'g:farm:Unknown' },
    { ...goal, key: 'g:store:Wood' }, { q: 'goal' }, { ...about, t: ['11/12'] }, follow]) unchanged(farm, [near, other]);
  unchanged(farm, [near, goal, { ...goal, key: 'g:farm' }]);
  unchanged(farm, [near, goal, { ...near, radius: 12 }]);
  unchanged(farmScene(25), [near, goal]);
  unchanged(farmScene(30, false), [near, goal]);
  assert.match(nearPart(runQueries(farmScene(26), [near, goal], narrow)), /종류만 셈/);
  const crowded = farmScene();
  crowded.idx.add({ id: 33, kind: 'fight', t: 1700000033, play: 1, d: { tile: [0, 0], enemies: {} } });
  for (let id = 34; id <= 145; id++) crowded.idx.add({ id, kind: 'chat', play: id, t: 1700000000 + id, d: { role: 'host', tile: [0, 0], text: '말 ' + id } });
  const mixed = { ...near, show: ['goal', 'talk', 'fight'] };
  const protectedRows = nearPart(await run(ask([mixed, goal]), crowded, report));
  assert.match(protectedRows, /\[e:33\][^\n]*\n\[e:[123]\]/);
  assert.match(protectedRows, /\[e:1\]/);
  assert.match(protectedRows, /그 밖 1개는 줄임/);
  const gameQueries = ['심기', '수확', '농사', '밭'].map(target => ({ ...miss, target }));
  const combined = [goal, near, about, follow].flatMap((q, i) => [q, gameQueries[i]]);
  const both = splitQueries({ recall: combined });
  assert.deepEqual(both.mq, [goal, near, about]);
  assert.deepEqual(both.kq, gameQueries.slice(0, 3));
  const six = await run(ask(combined), farm, report);
  assert.deepEqual(six.log.queries, [...both.mq, ...both.kq]);
  assert.deepEqual(six.log.results.map(r => r.err), Array(6).fill(null));
  for (const memTime of [false, true]) {
    farm.memTime = memTime;
    const checkParts = (qs) => {
      const result = runQueries(farm, qs, narrow);
      const { parts } = splitParts(result.text);
      const expected = qs.slice(0, 3);
      assert.deepEqual(result.log.map(r => [r.q, r.err]), expected.map(q => [q.q, null]));
      assert.equal(parts.length, expected.length);
      for (const [i, q] of expected.entries()) {
        const [head, ...body] = parts[i].split('\n');
        assert.equal(head, '(' + (i + 1) + ') ' + JSON.stringify(q));
        const event = body.find(row => row.includes('[r:s.2]'));
        assert.ok(event, head + ' missing [r:s.2]');
        assert.match(event, /farm:HeartBerrySeed → 완료 · 심기 1칸/);
        if (q === near || q === follow) assert.match(event, /^\[e:2\]/);
        else assert.match(body[0], /^g:farm:HeartBerrySeed: 시도 1/);
      }
      assert.equal(result.text.includes('질의 4개 가운데 앞의 3개만 함'), qs.length === 4);
    };
    const four = [goal, near, about, follow];
    for (let i = 0; i < 4; i++) {
      const three = four.slice(0, 3);
      assert.deepEqual(splitQueries({ recall: four }).mq, three);
      checkParts(four);
      for (let j = 0; j < 3; j++) {
        checkParts(three);
        checkParts([...three].reverse());
        three.push(three.shift());
      }
      four.push(four.shift());
    }
    const dropped = runQueries(farm, [near, { q: 'about', target: 'p:Host' }, follow, goal], narrow);
    assert.match(nearPart(dropped), /IronBar/);
    assert.equal(dropped.log.length, 3);
    assert.match(nearPart(runQueries(farm, [near, goal], { ...narrow, maxQ: 1 })), /IronBar/);
    assert.doesNotMatch(nearPart(runQueries(farm, [near, goal, about, { ...goal, key: 'g:store:Wood' }], narrow)), /IronBar/);
  }
  console.log('A2 OK: addressee, intent, exact keys, 25/100 caps, query order and limits');

  // C3/K7: allow a long record to cross the real ENTRY_MAX only when a location is requested.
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
    assert.doesNotMatch(turns[0], /x=|이 항목 \d+자 줄임/);
  }
  const clipped = /x=10000000[^\n]+이 항목 \d+자 줄임/;
  assert.match((await enabled(avoid)).turns[0], clipped);
  const exhausted = await enabled(location, 3);
  assert.equal(exhausted.error, 'parse');
  assert.equal(exhausted.turns.length, 3);
  assert.equal(exhausted.rounds, 1); // the two requests after the one allowed search never run
  assert.match(exhausted.turns[0], /follow나 recall로 봄/);
  const noSearch = async (plan, rep, required) => {
    const r = await plan(rep, 1);
    assert.equal(r.error, null);
    assert.equal(r.turns.length, 2);
    assert.equal(r.rounds, 0);
    assert.match(r.turns[0], required);
    assert.doesNotMatch(r.turns[0], /follow나 recall로 봄|더 보려면 recall|모자라면 recall/);
  };
  await noSearch(enabled, location, clipped); // capHitLast, even without a retry marker
  await noSearch(planCase({ recall: false }), location, clipped);
  await noSearch(planCase({ budget: 0 }), location, clipped);
  await noSearch(enabled, { wake: { trigger: 'retry' }, timeline: [{ kind: 'answer_rejected', ago_s: 1, reason: '검색은 한 판단에 1번까지다.' }] }, /수확 64칸/);
  await noSearch(enabled, { wake: { trigger: 'smelt_overlap' }, timeline: [] }, /제련 겹침 판단/);
  assert.match((await enabled(location)).turns[0], /follow나 recall로 봄/);
} finally {
  fs.rmSync(root, { recursive: true, force: true });
}
console.log('FRONT RECALL CHECKS OK');
