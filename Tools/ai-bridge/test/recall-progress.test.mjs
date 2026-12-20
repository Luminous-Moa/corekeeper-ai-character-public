// B: the same captured rows projected by the file and database readers, with no game or model.
import assert from 'node:assert/strict';
import { FileStore, MemIndex, runActsOf } from '../memstore.mjs';
import { DbIndex } from '../memstore-db.mjs';
import { cellOf, measuredGot, planGoalKeys } from '../memderive.mjs';
import { runQuery, runQueries } from '../memquery.mjs';
import { runLine } from '../memrender.mjs';

const berry = 'o:1';
const game = { byName: new Map([['HeartBerry', berry], ['HeartBerrySeed', 'o:2']]),
  nodes: { [berry]: { name: 'HeartBerry', ko: '원기 베리' }, 'o:2': { name: 'HeartBerrySeed', ko: '원기 베리 씨앗' } } };
const sess = 'ed000002', member = 'claude', world = 'mem-check', run = sess + '.4';
const H = [[14, -5], [14, -4], [15, -4], [15, -5], [15, -6], [15, -7], [16, -6], [16, -5], [16, -4], [17, -4], [17, -5], [17, -6]];
const harvest = { act: 'farm.harvest', item: '', where: 'farm', ok: 12, fail: 0, tiles: H };
const first = { id: 7, text: '@Claude 밭에서 원기베리 15칸을 수확해 줘.', host: 'Luminous', was: '받음', now: '따름', report: 14 };
const planned = { decision: 'set', result: 'accepted', report: 14, goal: 'farm farm mode=harvest count=15' };
const start = { source: 'llm:claude#14', key: 'farm', mode: 'harvest', where: 'farm', count: 15, start: 0 };
const end = { ...start, sess, run, source: 'llm', source_raw: start.source, item: '', resets: 0, outcome: 'blocked',
  cls: 'only_wait', orders_set: [7], orders_end: [7], acts: [harvest] };
const e = (kind, d, r = null) => ({ kind, d, run: r });
const rows = (patch = {}, mid = []) => [e('session_start', {}), e('chat', { from: 'Luminous', text: first.text, role: 'host' }),
  e('order', first), e('goal_start', start, run), e('plan_result', planned, run), ...mid, e('goal_end', { ...end, ...patch }, run)];
const goal = { q: 'goal', key: 'g:farm' }, host = { q: 'about', target: 'p:Luminous' }, follow = { q: 'follow', id: 'r:' + run };
function query(ctx, q = goal, wantTiles = false) {
  const result = runQuery(ctx, q, { wantTiles });
  assert.ok(!result.err, result.text);
  return result.text;
}
function context(list, db = false) {
  const Index = db ? DbIndex : MemIndex;
  const ix = new Index('', game, { joinEnd: true });
  for (let i = 0; i < list.length; i++) {
    const r = { sess, id: i + 1, t: 100 + i, play: i + 1, ents: [], src: 'game', ...list[i] };
    if (!db) ix.add(JSON.parse(JSON.stringify(r)));
    else ix.addDb({ ...r, sid: r.id, seq: r.id, payload: JSON.stringify(r.d), schema: 'exp.d/1',
      about: [], place: r.d.tile && { x: r.d.tile[0], y: r.d.tile[1], cx: cellOf(...r.d.tile)[0], cy: cellOf(...r.d.tile)[1] }, plan: planGoalKeys(r.d.goal) });
  }
  return { store: new FileStore(ix, { member }), member, world, game, view: { open: new Set([berry, 'o:2']) }, play: 100, tile: [0, 0] };
}

// No coercion for ids or measurements. The older fail-recheck consumer still sees the same normalised values.
for (const [ids, expected] of [[[8, 7, 8], [7, 8]], [[], []], [undefined, undefined], [[7, '8'], null], [[0], null], [[2147483648], null]]) {
  const list = rows({ orders_set: ids, orders_end: ids, moved: 0, took: 2 });
  const file = context(list), db = context(list, true);
  for (const ctx of [file, db]) {
    const u = ctx.store.run(run);
    assert.equal(ctx.store.row(3).oid, 7);
    assert.deepEqual(u.ordersSet, expected);
    assert.deepEqual(u.ordersEnd, expected);
    assert.deepEqual([u.resets, u.start, u.moved, u.took], [0, 0, 0, 2]);
  }
  assert.deepEqual(file.store.run(run), db.store.run(run));
}
const bad = [[null, -5], ['', -4], [true, -3], [14.5, -6], [2147483648, 1]];
const [invalid] = runActsOf({ acts: [{ ...harvest, ok: '5', tiles: bad }] }).acts;
assert.deepEqual(invalid.invalidTiles, [0, 1, 2, 3, 4]);
assert.equal(invalid.okUnknown, true);
assert.deepEqual(invalid.tiles.slice(0, 3), [[0, -5], [0, -4], [1, -3]]);
for (const start of [-1, undefined, 0]) for (const got of [0, 1, -1, undefined, '1', 1.5]) {
  const key = 'gather:CopperOre';
  assert.equal(measuredGot({ key, start, got }), start === 0 && (got === 0 || got === 1) ? got : null);
}
console.log('B file/db input validation OK');

// B1/B3. A query field cannot opt into location disclosure. Reading it through
// the actual client option preserves counts, status and the current time window.
const base = context(rows());
const threeAreas = '과거 성공 위치 12곳 (3구역, 재작업은 구역별로 farm 단계를 나눠 이 안의 가능한 칸만. 합치면 다른 칸 포함) where1: x=14 y=-5…-4 / where2: x=15 y=-7…-4 / where3: x=16…17 y=-6…-4';
const renderBoth = (list, q, want = false) => {
  const fromFile = query(context(list), q, want), fromDb = query(context(list, true), q, want);
  assert.equal(fromFile, fromDb);
  return fromFile;
};
for (const q of [goal, host, follow, { q: 'about', target: goal.key }, { q: 'follow', id: 'e:6' },
  { q: 'when', play: [0, 100], kind: 'goal_end' }, { q: 'find', text: 'farm' }]) {
  const t = renderBoth(rows(), q, true);
  assert.match(t, /수확 목표 12\/15칸, 목표 기준 3칸 남음/);
  assert.ok(t.includes(threeAreas), t);
  assert.doesNotMatch(query(base, { ...q, wantTiles: true }), /x=14|구역별로 farm|where1:/);
}
assert.doesNotMatch(runLine(base, base.store.run(run)), /수확|목표 기준/);
for (const [cls, text] of Object.entries({
  bag_no_room: '가방·파우치 공간 부족', share_short: '내 몫 부족',
  chest_no_way: '상자에 가는 길 막힘', chest_unknown: '상자 조작 원인 미확인',
})) {
  for (const db of [false, true]) {
    const ctx = context(rows({ key: 'take:Wood', item: 'Wood', cls, acts: [] }), db);
    assert.ok(runLine(ctx, ctx.store.run(run)).includes(text), cls);
  }
}
assert.doesNotMatch(query(base, { ...follow, rel: 'goal_start' }, true), /수확 목표|x=14/);
assert.doesNotMatch(query(base, { ...goal, before: 5 }, true), /목표 기준|x=14/);
assert.doesNotMatch(runQueries(base, [goal], { maxQ: 0, wantTiles: true }).text, /목표 기준|x=14/);
const noCount = rows();
noCount[2].d = { ...first, text: '@Claude 밭에서 원기베리 수확해 줘.' };
noCount[1].d.text = noCount[2].d.text;
assert.doesNotMatch(renderBoth(noCount, host), /15칸을 수확/);
assert.match(renderBoth(noCount, goal), /목표 12\/15칸, 목표 기준 3칸 남음/);
assert.match(renderBoth(rows({ acts: [{ ...harvest, ok: 0, tiles: [] }] }), goal), /수확 목표 0\/15칸/);
assert.match(renderBoth(rows({ acts: undefined }), goal), /동작 기록 미상/);
assert.match(renderBoth(rows({ acts: [{ ...harvest, ok: undefined }] }), goal), /수확 성공 수 미상/);
assert.doesNotMatch(renderBoth(rows({ acts: [{ ...harvest, ok: undefined }] }), goal, true), /0\/15|x=14/);
const less = rows({ done_n: 12, done_m: 13 });
assert.match(query(context(less)), /12\/13/);
assert.doesNotMatch(query(context(less)), /목표 기준/);
for (const [d, value] of [[less, /12\/13.*수확 12칸.*목표 15칸·범위 판정·실적 불일치/],
  [rows({ done_n: 11, done_m: 15 }), /11\/15.*수확 12칸.*불일치/],
  [rows({ done_n: 13, done_m: 12 }), /범위 값 오류 13\/12.*수확 12칸/],
  [rows({ done_n: 12 }), /범위 값 오류 12\/\?.*수확 12칸/],
  [rows({ done_n: 12, done_m: '15' }), /범위 값 오류 12\/\?.*수확 12칸/],
  [rows({ acts: [{ ...harvest, ok: 16, tiles: undefined }] }), /수확 16칸.*목표 15칸 초과/]]) {
  const t = renderBoth(d, goal);
  assert.match(t, value);
  assert.doesNotMatch(t, /목표 기준|칸 남음/);
}
assert.match(renderBoth(rows({ done_n: 12, done_m: 15 }), goal), /12\/15.*목표 12\/15칸, 목표 기준 3칸 남음/);
const facility = { act: 'smelt.put', where: 'station:Furnace@88,-11', item: 'CopperBar', ok: 1, fail: 2, tiles: [[88, -11]] };
assert.equal(renderBoth(rows({ acts: [harvest, facility] }), goal, true), renderBoth(rows({ acts: [harvest] }), goal, true));
assert.doesNotMatch(renderBoth(rows({ key: 'smelt:CopperBar', item: 'CopperBar', acts: [facility] }), follow, true), /smelt.put|x=88|실패 기록 2건/);
const dup = renderBoth(rows({ acts: [harvest, harvest] }), goal);
assert.equal(dup.match(/수확 목표/g)?.length, 1);
assert.match(renderBoth(rows({ acts: [harvest, { ...harvest, ok: 9 }] }), goal, true), /기록 충돌.*성공 12칸.*성공 9칸/);
assert.doesNotMatch(renderBoth(rows({ acts: [harvest, { ...harvest, ok: 9 }] }), goal, true), /목표 기준|x=14/);

// B2. The crop is in the original order, not the itemless execution.
const legacy = rows({ orders_set: undefined, orders_end: undefined, outcome: 'cancelled', by: 'hold', cls: '' }, [
  e('order', { ...first, id: undefined, was: '따름', now: '끝남', report: 16 }, run),
  e('plan_result', { report: 16, result: 'accepted', decision: 'hold' }, run)
]);
legacy[2].d = { ...first, id: undefined };
const crop = { q: 'goal', key: 'g:farm:HeartBerry' };
const ref = runQuery(context(legacy), crop, { wantTiles: true });
assert.equal(ref.hits, 0);
assert.match(ref.text, /관련 실행.*실행 품목 미기록/);
assert.match(ref.text, /지시 e:3 따름 → 끝남 e:6.*hold e:7.*끝 e:8.*내려놓음\(hold\).*12\/15칸.*x=14/);
assert.equal(ref.text, query(context(legacy, true), crop, true));
const unstated = structuredClone(legacy);
for (const r of unstated.filter(r => r.kind === 'order')) { r.d.text = '거둬줘'; r.d.about = ['n:HeartBerry']; }
assert.doesNotMatch(query(context(unstated), crop, true), /관련 실행/);
const unseen = context(legacy);
unseen.view.open.delete(berry);
assert.doesNotMatch(query(unseen, crop, true), /관련 실행/);
assert.doesNotMatch(query(context(legacy), { ...crop, before: 5 }, true), /관련 실행/);
assert.doesNotMatch(query(context(legacy), { ...crop, key: 'g:farm:HeartBerrySeed' }, true), /관련 실행/);
console.log('B1–3 query paths, crop evidence and counts OK');

// B4. The old hit was an inventory delta against -1. Do not use it even in
// the total for consecutive attempts. The selection-only runLine stays as it was.
function gathered(before, got) {
  const d = { ...end, key: 'gather:CopperOre', item: 'CopperOre', start: before, got, acts: undefined, mode: '', where: '', count: 5, secs: 0 };
  return [e('goal_start', { ...start, key: d.key, count: 5, start: before }, run), e('goal_end', d, run)];
}
for (const before of [-1, undefined, 0]) {
  for (const got of [0, 1, -1, undefined]) {
    const list = gathered(before, got), ctx = context(list);
    const t = renderBoth(list, { q: 'goal', key: 'g:gather:CopperOre' });
    assert.match(t, /막힘/);
    assert.equal(t.includes(got + '/5'), before === 0 && got >= 0);
    if (got === 1) assert.match(runLine(ctx, ctx.store.run(run)), /1\/5/);
  }
}
const second = gathered(0, 2);
second[0].run = second[1].run = second[1].d.run = sess + '.9';
const total = (before) => query(context([...gathered(before, 1), ...second]), { q: 'goal', key: 'g:gather:CopperOre' });
assert.match(total(0), /얻은 수 합 3/);
for (const invalid of [-1, undefined]) assert.doesNotMatch(total(invalid), /얻은 수 합/);
for (const key of ['smelt:CopperBar', 'give:CopperBar', 'take:CopperBar', 'drop:CopperBar']) {
  const d = { key, item: 'CopperBar', start: -1, moved: 10, took: 3, acts: undefined };
  assert.doesNotMatch(renderBoth(rows(d), follow), /옮긴 수|꺼낸 수/);
  assert.match(renderBoth(rows({ ...d, start: 0 }), follow), key.startsWith('smelt:') ? /꺼낸 수 3/ : /옮긴 수 10/);
}
{
  const cause = '내려놓기 관측 · 요청 3개, 인벤토리 감소 확인 3개, 바닥 생성 관측 3개, Friend 습득 요청 관측 3개';
  const d = { key: 'drop:Wood', item: 'Wood', count: 3, start: 5, moved: 3, outcome: 'completed', cls: '', acts: undefined, cause };
  const text = renderBoth(rows(d), follow);
  assert.ok(text.includes(cause) && text.includes('옮긴 수 3') && !text.includes('수령 확인'));
  assert.ok(runLine(base, d).includes(cause));
  assert.ok(!runLine(base, { ...d, key: 'give:Wood' }).includes(cause));
  assert.ok(!runLine(base, { ...d, cause: '' }).includes(' · 내려놓기'));
  assert.ok(!runLine(base, { ...d, outcome: 'cancelled', by: 'host', cause: '/ai stop' }).includes('/ai stop'));
  assert.ok(runLine(base, { ...d, cause: 'custom drop observation' }).includes(' · custom drop observation'));
  const unknown = '내려놓기 관측 · 요청 3개, 인벤토리 감소 확인 0개 (6초 내 감소 미확인, 재전송 없음), 바닥 귀속 미확인 3개';
  assert.ok(renderBoth(rows({ ...d, cause: unknown, outcome: 'unknown', moved: 0 }), follow).includes(unknown));
  const partial = '내려놓기 관측 · 요청 5개, 인벤토리 감소 확인 2개, 바닥 생성 관측 2개, Friend 습득 요청 관측 2개 · 가방에 그 물품이 없음';
  const blocked = renderBoth(rows({ ...d, cause: partial, outcome: 'blocked', cls: 'no_item', count: 5, moved: 2 }), follow);
  assert.ok(blocked.includes('옮긴 수 2') && blocked.includes(partial));
  const zeroBlocked = renderBoth(rows({ ...d, cause: '실행기 막힘: 가방에 그 물품이 없음', outcome: 'blocked', cls: 'no_item', count: 5, moved: 0 }), follow);
  assert.ok(zeroBlocked.includes('막힘(가방에 없음)') && !zeroBlocked.includes('실행기 막힘') && !zeroBlocked.includes('가방에 그 물품이 없음'));
  assert.ok(!runLine(base, { ...d, cause: '실행기 막힘: 가방에 그 물품이 없음', outcome: 'blocked', cls: 'no_item', count: 5, moved: -1 }).includes('실행기 막힘'));
}
const mixed = [{ ...harvest, ok: 2, fail: 2, tiles: H.slice(0, 2) },
  { ...harvest, act: 'farm.plant', item: 'HeartBerrySeed', ok: 10, tiles: H.slice(0, 10) },
  { ...harvest, act: 'farm.plant', item: 'RootSeed', ok: 2, tiles: H.slice(-2) },
  { ...harvest, act: 'farm.fill', ok: 1, tiles: [[0, -30]] }];
const several = renderBoth(rows({ count: 0, acts: mixed }), goal, true);
assert.match(several, /수확 2칸, 실패 기록 2건.*심기 HeartBerrySeed 10칸.*심기 RootSeed 2칸.*물 채운 위치 1곳/);
assert.doesNotMatch(several, /목표 기준|수확 4칸|채우기 1회/);
assert.match(query(context(rows({ outcome: 'unknown', count: 0, acts: [{ ...harvest, ok: 1 }] }))), /결과 모름.*수확 1칸/);
assert.match(query(context(rows({ count: 0, acts: [{ ...harvest, act: 'farm.plant', ok: 11, fail: 1 }] }))), /심기 11칸, 실패 기록 1건/);

// B5. A later accepted plan can continue the same instruction without a new
// state change. The old open interval alone only makes it a candidate.
const carried = rows();
carried[2].d = { ...first, report: 3 };
for (const q of [host, goal, follow]) {
  const t = renderBoth(carried, q);
  assert.match(t, /수확 목표 12\/15칸/);
  if (q === goal) assert.match(t, /지시\(따르던 중 이어 세운 목표\) \[e:3\]/);
  if (q === follow) assert.match(t, /이 시도를 세운 판단/);
}
const combined = rows({}, [e('order', { ...first, id: 8, text: '같이 도와줘', report: 15 }, run),
  e('plan_result', { report: 15, result: 'accepted', decision: 'keep' }, run),
  e('order', { ...first, id: 8, text: '같이 도와줘', report: 16, was: '따름', now: '끝남' }, run)]);
for (const list of [combined, rows({ orders_set: [7, 8], orders_end: [8] }), rows({ orders_end: [] }),
  rows({ orders_set: [7, 'xx'] }), rows({ resets: 1 }), rows({}, [e('goal_continue', { ...start, count: 3 }, run)])]) {
  const t = renderBoth(list, goal);
  assert.match(t, /수확 12칸/);
  assert.doesNotMatch(t, /· 지시(?: |\()|목표 기준/);
  assert.doesNotMatch(query(context(list), host), /· 결과: \[r:/);
}
for (const edit of [
  list => { list.splice(3, 1); },
  list => { list.splice(4, 1); },
  list => { list[4].d.result = 'dropped'; },
  list => { list[4].d.decision = 'set-refused'; },
  list => { list[4].d.goal = 'store Wood 3'; },
  list => { list[4].d.goal = 'farm farm mode=harvest count=14'; },
  list => { list[4].d.goal += ' → ' + list[4].d.goal; },
  list => { list[3].d.source = list[5].d.source_raw = 'llm:x#14'; },
  list => { list[3].d.source = 'llm'; list[5].d.source_raw = 'llm:x#14'; },
  list => { list[5].sess = 'reloaded'; },
  list => { list[5].id = 10; },
  list => { list.splice(3, 0, e('session_end', {}), e('session_start', {})); }
]) {
  const list = structuredClone(rows());
  edit(list);
  const t = renderBoth(list, goal);
  assert.match(t, /막힘.*수확/);
  assert.doesNotMatch(t, /· 지시 /);
  assert.doesNotMatch(query(context(list), host), /· 결과: \[r:/);
  assert.doesNotMatch(query(context(list), crop), /관련 실행/);
}
const again = rows();
again.push(e('order', { ...first, now: '밀려남', was: '따름', report: 18 }), e('order', { ...first, id: 8, report: 19 }));
assert.match(renderBoth(again, host), /부탁받은 일 2/);
console.log('B4–5 measured quantities and instruction boundaries OK');

// C1/C5. The same end event remains available under each candidate order,
// without becoming a confirmed result or contributing to an order total.
function expectCandidate(list, q = goal, id = run) {
  const about = renderBoth(list, host);
  assert.match(about, /확정된 시도 없음 · 후보 1\(귀속 미확정/);
  assert.ok(about.includes('[r:' + id + ']'), about);
  assert.doesNotMatch(about, /· 결과: \[r:|따르는 동안 이어 세운 목표/);
  const detail = renderBoth(list, q);
  assert.match(detail, /귀속 미확정/);
  assert.doesNotMatch(detail, /· 지시(?: |\()|목표 기준/);
  const events = renderBoth(list, { q: 'follow', id: 'r:' + id });
  assert.match(events, /귀속 미확정/);
  assert.doesNotMatch(events, /이 시도의 지시|목표 기준/);
  return about;
}
for (const list of [rows({ orders_end: [] }), rows({ orders_set: [7, 8], orders_end: [8] }),
  rows({ orders_set: [7, 'x'] }), rows({ resets: 1 })]) {
  assert.doesNotMatch(expectCandidate(list), /이 지시로 시작한 목표 기록 없음/);
}
const extraOrder = { ...first, id: 8, text: '이것도 거둬 줘', report: 8 };
const both = rows({ orders_set: [7, 8], orders_end: [8] });
both.splice(3, 0, e('order', extraOrder));
const shown = expectCandidate(both);
assert.equal(shown.match(/확정된 시도 없음 · 후보 1/g)?.length, 2);
assert.equal(shown.match(/\[r:ed000002\.4\]/g)?.length, 2);
assert.doesNotMatch(shown, /이 지시로 시작한 목표 기록 없음/);
const unnumbered = rows({ orders_set: undefined, orders_end: undefined });
unnumbered[2].d = { ...first, id: undefined };
unnumbered.splice(2, 0, e('order', { ...extraOrder, id: undefined }));
expectCandidate(unnumbered);
for (const decision of ['keep', 'ask', 'set']) {
  const silent = rows({}, [e('plan_result', { report: 15, result: 'accepted', decision }, run)]);
  silent.splice(2, 0, e('order', extraOrder));   // already followed; no callback inside the attempt
  expectCandidate(silent);
}
const smelt = { ...start, key: 'smelt:CopperBar', count: 3, mode: '', where: '' };
const furnace = [e('order', first), e('goal_start', smelt, run),
  e('plan_result', { ...planned, goal: 'smelt CopperBar 3 mode=put → smelt CopperBar 3 mode=take' }, run),
  e('goal_end', { ...smelt, run, source: 'llm', source_raw: smelt.source, item: 'CopperBar', took: 0,
    orders_set: [7], orders_end: [7], outcome: 'completed' }, run)];
assert.match(expectCandidate(furnace, { ...goal, key: 'g:smelt:CopperBar' }), /꺼낸 수 0/);
const notStarted = structuredClone(furnace);
notStarted[2].d.goal = 'smelt CopperBar 3 mode=take';
notStarted[3].d.start = -1;
notStarted[3].d.took = 10;
notStarted[3].d.outcome = 'blocked';
const failed = expectCandidate(notStarted, { ...goal, key: 'g:smelt:CopperBar' });
assert.match(failed, /막힘 · 시작량 미확인/);
assert.doesNotMatch(failed, /꺼낸 수|획득/);
const cutStart = rows();
cutStart.splice(3, 1);
expectCandidate(cutStart);
assert.doesNotMatch(renderBoth(cutStart, follow), /이 시도를 세운 판단/);

// A numbered host command must be the right command in time as well as name.
const hostCmd = { ...first, text: '/ai goal 나무(Wood) 5개' };
const cmdStep = { source: 'host', key: 'gather:Wood', count: 5, start: 0 };
const wood = { q: 'goal', key: 'g:gather:Wood' };
const command = [e('order', hostCmd), e('goal_start', cmdStep, run),
  e('goal_end', { ...cmdStep, run, source_raw: 'host', item: 'Wood', got: 5, play0: 2, play1: 3,
    orders_set: [7], orders_end: [7], outcome: 'completed' }, run)];
assert.match(renderBoth(command, wood), /· 지시 \[e:1\]/);
assert.match(renderBoth(command, follow), /이 시도의 지시/);
assert.match(renderBoth(command, host), /· 결과: \[r:.*완료 5\/5/);
const closed = structuredClone(command);
closed[0].d.text = '/ai goal 나무(Wood) 1개';
closed.splice(1, 0, e('order', { ...closed[0].d, was: '따름', now: '끝남' }));
expectCandidate(closed, wood);
const lateCmd = structuredClone(command);
lateCmd[1].play = lateCmd[2].d.play0 = 42;
lateCmd[2].play = lateCmd[2].d.play1 = 50;
expectCandidate(lateCmd, wood);

// 7b-10. The old command's first record was the close immediately after
// replacement, on the next cook run. The time and item make it a clue only.
const next = 'ed000002.5';
const switched = [command[1], e('order', { ...hostCmd, id: undefined, text: '/ai goal 요리하기', was: '따름', now: '미룸' }, run),
  { ...e('goal_end', { ...command[2].d, outcome: 'replaced', orders_set: undefined, orders_end: undefined, play0: 1, play1: 90 }, run), play: 90 },
  { ...e('goal_start', { key: 'cook', source: 'host', count: 0 }, next), play: 90 },
  { ...e('order', { ...hostCmd, id: undefined, was: '따름', now: '멈춤' }, next), play: 90 }];
const clue = renderBoth(switched, wood);
assert.match(clue, /교체 때 닫힌 명령\(귀속 미확정\) \[e:5\].*Wood.*따름→멈춤/);
assert.doesNotMatch(clue, /· 지시 /);
const unrelated = structuredClone(switched);
unrelated[4].play = 120;
assert.doesNotMatch(renderBoth(unrelated, wood), /교체 때 닫힌 명령|· 지시 /);

// K1. An in-run close explains the missing end number. Neither absence nor
// a close recorded after the end can supply that explanation.
const close = { ...first, was: '따름', now: '끝남', report: 16 };
const hold = e('plan_result', { report: 16, result: 'accepted', decision: 'hold' }, run);
for (const now of ['끝남', '멈춤']) {
  const released = rows({ orders_end: [], outcome: 'cancelled', by: 'hold' }, [e('order', { ...close, now }, run), hold]);
  expectCandidate(released);
  const related = renderBoth(released, crop, true);
  assert.match(related, /관련 실행.*실행 품목 미기록/);
  assert.match(related, /실적 귀속 미확정/);
  assert.ok(related.includes('따름 → ' + now + ' e:6'), related);
  assert.match(related, /hold e:7.*끝 e:8.*수확 12칸.*x=14/);
}
for (const mid of [[], [e('order', { ...close, now: '미룸' }, run)], [e('order', { ...close, id: 8 }, run)],
  [e('order', close, run), e('plan_result', { report: 17, result: 'accepted', decision: 'keep' }, run)],
  [e('order', close, run), e('order', { ...first, was: '끝남' }, run)],
  [e('order', close, run), e('session_end', {}), e('session_start', {})]]) {
  const possible = rows({ orders_end: [] }, mid);
  assert.doesNotMatch(renderBoth(possible, crop, true), /관련 실행/);
}
const post = rows();
post.push(e('order', close));
assert.match(renderBoth(post, crop), /관련 실행/);
assert.doesNotMatch(renderBoth(post, crop), /→ 끝남 e:7/);
console.log('Instruction candidates, command boundaries and in-run closes OK');

// B7. A non-rectangular selection is never widened; bad coordinates are
// independent from the stored success count and never become candidates.
for (const [n, tiles] of [[5, bad], [0, H], [1, H], [undefined, H], [13, H]]) {
  const list = rows({ acts: [{ ...harvest, ok: n, tiles }] });
  const t = renderBoth(list, goal, true);
  assert.match(t, /위치 미확정/);
  if (tiles === H) assert.match(t, /기록 좌표 12곳/);
  assert.match(t, /수량 대조 불가/);
  assert.doesNotMatch(t, /x=-?\d|과거 성공 위치|목표 기준|구역별로 farm|where1:/);
  const brief = renderBoth(list, goal);
  assert.doesNotMatch(brief, /x=-?\d|과거 성공 위치|목표 기준/);
  if (n !== undefined) assert.match(brief, /실적·기록 좌표 수 불일치/);
}
const noTiles = rows({ acts: [{ ...harvest, tiles: undefined }] });
assert.match(renderBoth(noTiles, goal, true), /수확 목표 12\/15칸, 목표 기준 3칸 남음.*위치 미확정.*좌표 기록 없음/);
assert.doesNotMatch(renderBoth(noTiles, goal), /위치 미확정|좌표 수 불일치/);
const repeated = renderBoth(rows({ acts: [{ ...harvest, tiles: [...H, H[0], ...bad] }] }), goal, true);
assert.match(repeated, /무효 5·중복 1.*x=14 y=-5…-4/);
assert.ok(repeated.includes(threeAreas.slice(threeAreas.indexOf('(3구역'))));
assert.doesNotMatch(repeated, /x=0 |x=1 |14\.5/);
const limited = renderBoth(rows({ acts: [{ ...harvest, ok: 65, tiles_more: 1, tiles: Array.from({ length: 64 }, (_, i) => [5, i]) }] }), goal, true);
assert.match(limited, /수확 65칸.*64곳.*기록 초과 1칸.*x=5 y=0…63/);
assert.doesNotMatch(limited, /0…64/);
assert.doesNotMatch(limited, /구역별로 farm|where1:/);
for (const [tiles, expected] of [[[H[0]], '1곳 x=14 y=-5'], [H.slice(6), '6곳 x=16…17 y=-6…-4']]) {
  const single = renderBoth(rows({ acts: [{ ...harvest, ok: tiles.length, tiles }] }), goal, true);
  assert.ok(single.includes('과거 성공 위치 ' + expected), single);
  assert.doesNotMatch(single, /구역별로 farm|where1:/);
}
const distinct = renderBoth(rows({ acts: [{ ...harvest, ok: 3, tiles: [H[0], H[7]], tiles_more: 1 }] }), goal, true);
assert.ok(distinct.includes('과거 성공 위치 2곳 (기록 초과 1칸) (2구역, 재작업은 구역별로 farm 단계를 나눠 이 안의 가능한 칸만. 합치면 다른 칸 포함) where1: x=14 y=-5 / where2: x=16 y=-5'), distinct);
assert.doesNotMatch(distinct, /where3:|x=14…16/);
const shared = '구역마다 farm 단계와 where를 나눠 그 안의 가능한 칸만';
const farm = (acts, locate = true) => renderBoth(rows({ acts, count: 0 }), goal, locate);
const pair = { ...harvest, ok: 2, tiles: [H[0], H[7]] };
const secondPair = { ...pair, act: 'farm.plant', item: 'RootSeed' };
const compact = farm([pair, secondPair]);
assert.equal(compact.split(shared).length - 1, 1);
assert.equal(compact.split('1. x=14 y=-5 / 2. x=16 y=-5').length - 1, 2);
assert.doesNotMatch(compact, /where1:|합치면 다른 칸/);
assert.doesNotMatch(farm([pair, secondPair], false), /구역마다|where1:|x=14/);
const singles = farm([{ ...pair, ok: 1, tiles: [H[0]] }, { ...secondPair, ok: 1, tiles: [H[7]] }]);
assert.match(singles, /위치 1곳 x=14 y=-5.*위치 1곳 x=16 y=-5/);
assert.doesNotMatch(singles, /구역마다|where1:/);
assert.ok(farm([harvest, harvest]).includes(threeAreas));
assert.doesNotMatch(farm([pair, { ...pair, ok: 3 }]), /구역마다|where1:|x=14/);
assert.doesNotMatch(farm([{ ...pair, ok: undefined }, { ...secondPair, ok: 3 }]), /구역마다|where1:|x=14/);
const spaced = n => ({ ...harvest, ok: n, tiles: Array.from({ length: n }, (_, i) => [14 + 2 * i, -7]) });
assert.match(farm([spaced(9)]), /9구역, .*where9: x=30 y=-7/);
assert.match(farm([spaced(10)]), /10곳 1\. x=14 y=-7 .*10\. x=32 y=-7 · 구역마다/);
const sparse = farm([spaced(64)]);
assert.equal(sparse.split(shared).length - 1, 1);
assert.doesNotMatch(sparse, /where\d+:/);
assert.deepEqual([...sparse.matchAll(/(\d+)\. x=(\d+) y=-7/g)].map(m => [+m[1], +m[2]]),
  Array.from({ length: 64 }, (_, i) => [i + 1, 14 + 2 * i]));
assert.ok(sparse.split('\n').find(l => l.includes('64곳')).length < 1500);
console.log('B7 exact locations OK');

// Previous positive fixtures lacked source or execution evidence. Their original
// incomplete forms must not recover ownership from an open interval alone.
const prior = [e('order', { text: '구리 풀세트 만들어줘', was: '받음', now: '따름', host: 'Luminous', report: 1 }),
  e('plan_result', { goal: 'gather Wood 3', decision: 'set', result: 'accepted', report: 1 }),
  e('goal_start', { key: 'gather:Wood', count: 3, source: 'llm:claude#1' }, 'ed000002.3'),
  e('goal_end', { key: 'gather:Wood', item: 'Wood', run: 'ed000002.3', start: 0, count: 3, got: 3, outcome: 'completed',
    source: 'llm', source_raw: 'llm:claude#1', play0: 3, play1: 4 }, 'ed000002.3')];
const later = [e('plan_result', { goal: 'craft CopperHelm 1', decision: 'set', result: 'accepted', report: 2 }),
  e('goal_start', { key: 'craft:CopperHelm', count: 1, source: 'llm:claude#2' }, run),
  e('goal_end', { key: 'craft:CopperHelm', item: 'CopperHelm', run, count: 1, start: 0, got: 1, outcome: 'completed',
    source: 'llm', source_raw: 'llm:claude#2', play0: 6, play1: 7 }, run)];
const helm = { q: 'goal', key: 'g:craft:CopperHelm' };
const old = context([...prior, ...later]);
assert.match(query(old, helm), /당시 열린 부탁\(귀속 미확정\)/);
assert.match(query(old, host), /후보\(귀속 미확정.*craft:CopperHelm 완료 1\/1/);
assert.doesNotMatch(query(old, helm), /· 지시/);
assert.doesNotMatch(query(context([...prior, ...later.slice(1)]), helm), /· 지시|· 판단/);
assert.doesNotMatch(query(context([...prior, later[0], later[2]]), follow), /이 시도를 세운 판단/);
const other = structuredClone(later);
other[1].d.source = 'llm';
other[2].d.source_raw = 'llm:x#2';
assert.doesNotMatch(query(context([...prior, ...other]), follow), /이 시도를 세운 판단/);
const newJoin = [...prior, e('session_end', {}), e('session_start', {}), ...later];
assert.doesNotMatch(query(context(newJoin), helm), /당시 열린 부탁|· 지시/);
const reset = rows({ resets: 1 }, [e('goal_continue', { ...start, count: 3 }, run)]);
assert.doesNotMatch(renderBoth(reset, follow), /이 시도를 세운 판단|이 시도의 지시/);
assert.match(renderBoth(carried, follow), /이 시도의 지시.*e:3/);
assert.doesNotMatch(renderBoth(combined, follow), /이 시도의 지시/);
console.log('Historical incomplete and foreign execution fixtures OK');

// A confirmed item cannot be borrowed by an extra goal from the same report.
const sword = { ...start, key: 'store:WoodSword', count: 0, mode: '', where: '' };
const dirt = { ...sword, key: 'store:WallDirtBlock' };
const stores = [e('order', { ...first, text: 'WoodSword 보관해 줘' }), e('goal_start', sword, run),
  e('plan_result', { ...planned, goal: 'store WoodSword base keep=0' }, run),
  e('goal_end', { ...sword, item: 'WoodSword', source: 'llm', source_raw: sword.source, run, outcome: 'completed' }, run),
  e('goal_start', dirt, 'ed000002.5'),
  e('goal_end', { ...dirt, item: 'WallDirtBlock', source: 'llm', source_raw: dirt.source, run: 'ed000002.5', outcome: 'completed' }, 'ed000002.5')];
assert.match(renderBoth(stores, { ...goal, key: 'g:store:WoodSword' }), /· 지시 \[e:1\]/);
assert.doesNotMatch(renderBoth(stores, { ...goal, key: 'g:store:WallDirtBlock' }), /· 지시 \[e:1\]/);
assert.doesNotMatch(renderBoth(stores, { q: 'follow', id: 'r:ed000002.5' }), /이 시도를 세운 판단|이 시도의 지시/);

// 9a e636. The request was to store everything. Completion reports neither
// the actual quantity moved nor how much is still in the bag.
const stored = structuredClone(stores);
stored[0].d.text = '가방의 WoodSword 전부 기지 상자에 보관해줘.';
stored[3].d.got = -1;
const storeGoal = { q: 'goal', key: 'g:store:WoodSword' };
const limit = '단계 기준, 전량·현재 잔량 미확인';
const storeCtx = context(stored);
for (const q of [storeGoal, host, follow, { q: 'follow', id: 'e:4' }]) {
  const text = renderBoth(stored, q);
  assert.ok(text.includes('store:WoodSword → 완료 (' + limit + ')'), text);
  assert.equal(text.split(limit).length - 1, 1);
}
const batch = runQueries(storeCtx, [host, storeGoal, follow]);
assert.equal(batch.text.split(limit).length - 1, 3);   // once in each independently capped result
assert.ok(batch.text.includes(stored[0].d.text));
assert.ok(runQueries(storeCtx, [storeGoal]).text.includes(limit));   // subsequent call on the same context
assert.ok(runQueries(storeCtx, [{ ...storeGoal, before: 2 }, follow]).text.includes(limit));
assert.ok(!runLine(storeCtx, storeCtx.store.run(run)).includes(limit));
const blockedStore = structuredClone(stored.slice(0, 4));
blockedStore[3].d.outcome = 'blocked';
const wordsOnly = [e('chat', { role: 'host', from: 'Luminous', text: 'store:WoodSword → 완료' }), stored[0], stored[2]];
for (const text of [renderBoth(blockedStore, storeGoal), renderBoth(wordsOnly, host), renderBoth(wordsOnly, storeGoal),
  renderBoth(rows({ outcome: 'completed' }), goal), query(storeCtx, { ...follow, rel: 'goal_start' }),
  query(storeCtx, { ...storeGoal, before: 2 }), runQueries(storeCtx, [goal, storeGoal], { maxQ: 1 }).text]) {
  assert.ok(!text.includes(limit), text);
}
// The chain only shows 12 keys and the final run. A hidden key must not
// add a note to a result that shows no store completion.
function chain(items) {
  const list = [stored[0]];
  for (const [i, item] of items.entries()) {
    const report = 14 + i, src = 'llm:claude#' + report, rid = sess + '.' + (2 + i * 3);
    const action = item === 'WoodSword' ? 'store' : 'gather';
    const step = { key: action + ':' + item, count: 0, source: src };
    list.push(e('goal_start', step, rid), e('plan_result', { ...planned, report, goal: action + ' ' + item }, rid),
      e('goal_end', { ...step, source: 'llm', source_raw: src, run: rid, item, start: 0, got: -1,
        orders_set: [7], orders_end: [7], outcome: 'completed' }, rid));
  }
  return list;
}
const grouped = renderBoth(chain(['WoodSword', 'WoodSword', 'CopperOre']), host);
assert.ok(grouped.includes('store:WoodSword 2번(완료 2) (' + limit + ')'), grouped);
const hidden = chain([...Array.from({ length: 12 }, (_, i) => 'Item' + i), 'WoodSword', 'CopperOre']);
const clippedChain = renderBoth(hidden, host);
assert.match(clippedChain, /목표별:.*외 2 · 마지막: .*gather:CopperOre/);
assert.ok(!clippedChain.includes(limit));
assert.ok(runQueries(context(hidden), [host, storeGoal]).text.includes('store:WoodSword → 완료 (' + limit + ')'));
console.log('Store completion limits OK');
// C2. Opening the start by event, run or place cannot disclose the end. Only
// goal_end includes the observation; its denominator also needs the accepted step.
const atTile = rows({ tile: [2, 0] });
for (const id of ['e:4', 'e:6', 'r:' + run, 'tile:2,0']) {
  const byRel = rel => renderBoth(atTile, { q: 'follow', id, rel }, true);
  assert.doesNotMatch(byRel('goal_start'), /수확 12|수확 목표|x=14|실패 기록/);
  const observed = byRel('goal_end');
  assert.match(observed, /수확 12칸.*x=14/);
  assert.doesNotMatch(observed, /목표 기준|12\/15칸/);
  assert.match(byRel('goal_start|plan_result|goal_end'), /목표 기준 3칸 남음/);
}
const late = rows();
late.push({ ...late.splice(4, 1)[0], play: 45 });
assert.match(renderBoth(late, goal, true), /목표 기준 3칸 남음/);
for (const restricted of [{ ...goal, before: 1 }, { q: 'when', play: [0, 40] }]) {
  const past = renderBoth(late, restricted, true);
  assert.match(past, /수확 12칸.*x=14/);
  assert.doesNotMatch(past, /목표 기준|12\/15칸|accepted/);
}
// C7. Valid wall-clock seconds, with the order still in view when the run is outside.
const t = 1796107901;
const clipped = context(carried.map((row, i) => ({ ...row, t: t + i })));
clipped.memTime = true;
clipped.recvAt = (t + 120) * 1000;
const early = query(clipped, { ...host, t: [t, t + 4] }, true);
assert.match(early, /구간.*\n.*부탁받은 일 1/);
assert.doesNotMatch(early, /x=14|이어 세운 목표|수확 목표/);
const full = query(clipped, { ...host, t: [t, t + 5] }, true);
assert.match(full, /이어 세운 목표 1개.*목표 기준 3칸 남음.*x=14/);
assert.doesNotMatch(query(clipped, { ...goal, before: 2 }, true), /x=14/);
assert.match(query(clipped, { ...goal, before: 1 }, true), /x=14/);

// An instruction changes state inside a join. Scope each order by its own
// timestamp, not the final update of the whole group, and retain no filtered state.
const changes = rows().map((r, i) => ({ ...r, id: i + 1, t: t + i, play: i + 1 }));
changes[2].d = { ...first, why: '초기 계획' };
changes.push({ ...changes[2], id: 7, t: t + 6, play: 7, d: { ...first, was: '따름', now: '끝남', why: '정리 끝' } });
for (const db of [false, true]) {
  const timed = context(changes, db);
  timed.memTime = true;
  timed.recvAt = (t + 120) * 1000;
  const history = query(timed, host, true);
  const opening = query(timed, { ...host, t: [t, t + 4] }, true);
  assert.match(opening, /받음→따름.*초기 계획.*세운 목표.*이 구간에 확정된 시도 없음.*사건 e:3/);
  assert.doesNotMatch(opening, /끝남|정리 끝|e:7|x=14|이 지시로 시작한 목표 기록 없음/);
  const closing = query(timed, { ...host, t: [t + 6, t + 6] }, true);
  assert.match(closing, /따름→끝남.*정리 끝.*이 구간에 확정된 시도 없음.*사건 e:7/);
  assert.doesNotMatch(closing, /받음|초기 계획|e:3|세운 목표|x=14|이 지시로 시작한 목표 기록 없음/);
  const active = query(timed, { ...host, t: [t, t + 5] }, true);
  assert.match(active, /초기 계획.*수확 목표 12\/15칸.*x=14.*사건 e:3/);
  assert.doesNotMatch(active, /끝남|정리 끝|e:7/);
  assert.match(history, /받음→따름→끝남.*초기 계획.*수확 목표 12\/15칸.*사건 e:3,e:7/);
  assert.equal(query(timed, host, true), history);
}
const renamed = structuredClone(changes);
renamed[6].d.text = '이제 마쳐 줘.';
const newText = context(renamed);
newText.memTime = true;
newText.recvAt = (t + 120) * 1000;
const visible = query(newText, { ...host, t: [t + 6, t + 6] });
assert.match(visible, /이제 마쳐 줘.*사건 e:7/);
assert.doesNotMatch(visible, /원기베리|초기 계획|e:3/);
console.log('Order transition time windows OK');

// A single accepted decision can give the same item to two different people.
// An observed recipient wins. Otherwise the actual step must be unique.
const gemini = { ...host, target: 'p:Gemini' };
function delivery(n, to, firstCount = 3) {
  const d = { key: 'give:Wood', item: 'Wood', count: n, start: 0, mode: '', where: '' };
  const list = rows({ ...d, to, outcome: 'completed', cls: '', moved: n, acts: undefined });
  list[2].ents = ['player:Luminous', 'player:Gemini'];
  list[3].d = { ...start, ...d };
  list[4].d = { ...planned, goal: 'give Wood ' + firstCount + ' Luminous → give Wood 5 Gemini' };
  return list;
}
for (const [list, who] of [[delivery(5), 'Gemini'], [delivery(3), 'Luminous'], [delivery(5, undefined, 5), ''],
  [delivery(5, 'Gemini', 5), 'Gemini'], [delivery(5, 'Luminous'), 'Luminous']]) {
  for (const q of [host, gemini]) {
    const result = renderBoth(list, q);
    if (who && q.target === 'p:' + who) {
      assert.match(result, /\[주고받은 것 1\]/);
      assert.ok(result.includes(who + '에게 건넴: [r:' + run + '] give:Wood×' + list[5].d.count), result);
    } else {
      assert.match(result, /\[주고받은 것 0\]/);
      assert.doesNotMatch(result, /에게 건넴:/);
    }
  }
}
for (const db of [false, true]) for (const to of [undefined, 'Gemini']) {
  const ctx = context(delivery(5, to).map((r, i) => ({ ...r, t: t + i })), db);
  ctx.memTime = true;
  ctx.recvAt = (t + 120) * 1000;
  const viewed = query(ctx, { ...gemini, t: [t + 5, t + 5] });
  assert.equal(viewed.includes('Gemini에게 건넴:'), !!to);
}
console.log('Observed and step-specific recipients OK');

// A missing row splits the chain. The visible close in the end's own
// section is a numbered candidate, never evidence for the earlier section.
const gap = [e('order', first), e('goal_start', start, run), e('order', close),
  e('plan_result', planned, run), e('goal_end', { ...end, orders_end: [] }, run)]
  .map((r, i) => ({ ...r, id: [1, 2, 4, 5, 6][i], play: i + 1, t: t + i }));
const gapText = expectCandidate(gap);
assert.match(gapText, /따름→끝남.*후보 1.*수확 12칸.*사건 e:4/);
assert.doesNotMatch(gapText, /받음→따름.*후보.*사건 e:1/);
for (const db of [false, true]) {
  const ctx = context(gap, db);
  ctx.memTime = true;
  ctx.recvAt = (t + 120) * 1000;
  const earlier = query(ctx, { ...host, t: [t, t + 1] });
  assert.match(earlier, /사건 e:1/);
  assert.doesNotMatch(earlier, /후보|수확 12칸|사건 e:4/);
  const recent = query(ctx, { ...host, t: [t + 2, t + 4] });
  assert.match(recent, /이 구간에 확정된 시도 없음.*후보 1.*수확 12칸.*사건 e:4/);
  assert.doesNotMatch(recent, /사건 e:1|목표 기준/);
}
for (const separator of [e('session_end', {}), e('session_start', {}), { ...e('chat', {}), sess: 'someone-else' }]) {
  const acrossJoin = [...gap.slice(0, 2), { ...separator, id: 3 }, ...gap.slice(2)];
  assert.doesNotMatch(renderBoth(acrossJoin, host), /후보 1|수확 12칸/);
}
const foreign = structuredClone(gap);
foreign[1].d.source = foreign[4].d.source_raw = 'llm:gemini#14';
assert.doesNotMatch(renderBoth(foreign, host), /후보 1|수확 12칸/);
console.log('Numbered candidate after a visible gap OK');

// A repeat replaces the old order. Its successor inherits "따름" without
// an order event; a later keep can bind that successor without a callback.
const repeat = { ...extraOrder, id: undefined, text: '다른 부탁' };
const displaced = { ...repeat, was: '따름', now: '밀려남', why: '호스트가 같은 말을 #9로 다시 함' };
const pending = rows({ orders_set: undefined, orders_end: undefined },
  [e('plan_result', { decision: 'keep', report: 15, result: 'accepted' }, run)]);
pending[2].d = { ...first, id: undefined };
pending.splice(2, 0, e('order', repeat), e('order', displaced));
expectCandidate(pending);
const resolved = [...pending.slice(0, 4), e('order', { ...repeat, was: '따름', now: '끝남' }), ...pending.slice(4)];
assert.match(renderBoth(resolved, goal), /· 지시 \[e:6\]/);
const certain = [...pending.slice(0, 4), ...carried.slice(2)];
assert.match(renderBoth(certain, goal), /지시\(따르던 중 이어 세운 목표\)/);
console.log('Unrecorded repeat and keep binding OK');

// C8. A group names each missing kind once. A direct open still names the missing measurement.
const mixedHistory = [undefined, undefined, [{ ...harvest, ok: undefined, fail: 2 }], [{ ...harvest, ok: undefined }], [harvest]]
  .map((acts, i) => e('goal_end', { ...end, acts, run: sess + '.' + (i + 1) }, sess + '.' + (i + 1)));
const summary = renderBoth(mixedHistory, goal);
assert.match(summary, /동작 기록 미상 2건.*성공 수 미상 2건/);
assert.equal(summary.match(/성공 수 미상/g)?.length, 1);
assert.match(summary, /수확 실패 기록 2건/);
assert.match(renderBoth(mixedHistory, follow), /수확 성공 수 미상/);
const conflict = mixedHistory.map(r => ({ ...r, d: { ...r.d, acts: [{ ...harvest, ok: undefined, fail: 3 }, harvest] } }));
const warnings = renderBoth(conflict, goal);
assert.equal(warnings.match(/성공(?: 수)? 미상/g)?.length, 1);
assert.match(warnings, /성공 수 미상 5건/);
assert.match(warnings, /기록 충돌.*실패 3건.*성공 12칸, 실패 0건/);
assert.match(renderBoth(conflict, follow), /기록 충돌.*성공 미상, 실패 3건.*성공 12칸, 실패 0건/);
assert.match(renderBoth(rows({ count: 0 }), goal), /목표 수 미지정, 잔여 계산 불가/);
for (const value of [0, 3]) {
  const list = gathered(0, value);
  list[0].d.count = list[1].d.count = 0;
  assert.match(renderBoth(list, follow), new RegExp('가방 기준 획득 ' + value + '개'));
}

// Farm query isolation: chest/maintenance acts in goal_end.acts never skew multiFarm missing/unknown or farmFold.
{
  const takeOnlyRun = e('goal_end', { ...end, acts: [{ act: 'take', item: 'HeartBerrySeed', where: 'chest:42,10', ok: 1, tiles: [[42, 10]] }], run: sess + '.91' }, sess + '.91');
  const takeUnkRun = e('goal_end', { ...end, acts: [{ act: 'take', item: 'HeartBerrySeed', where: 'chest:42,10', tiles: [[42, 10]] }, harvest], run: sess + '.92' }, sess + '.92');
  const farmWithTake = [takeOnlyRun, takeUnkRun];
  const farmSum = renderBoth(farmWithTake, goal);
  assert.match(farmSum, /동작 기록 미상 1건/);
  assert.doesNotMatch(farmSum, /성공 수 미상/);

  const farmWithSeedTake = e('goal_end', {
    ...end, key: 'farm:HeartBerry', item: 'HeartBerry', tile: [14, -5], run: sess + '.93',
    acts: [harvest, { act: 'take', item: 'Wood', where: 'chest:42,10', ok: 1, tiles: [[42, 10]] }],
  }, sess + '.93');
  const filler = Array.from({ length: 26 }, (_, i) => e('goal_end', {
    key: 'gather:Wood', kind: 'gather', item: 'Wood', count: 5, got: 5, outcome: 'completed',
    source: 'llm', source_raw: `llm:claude#${100 + i}`, tile: [14, -5], run: `${sess}.${200 + i}`,
    acts: [{ act: 'store', item: 'HeartBerry', where: 'chest:42,10', ok: 1, tiles: [[42, 10]] }],
  }, `${sess}.${200 + i}`));
  const nearList = [farmWithSeedTake, ...filler];
  const foldedOut = runQuery(context(nearList), { q: 'near', place: 'tile:14,-5', radius: 10, show: 'goal' }, { nearFarmKey: 'farm:HeartBerry' }).text;
  assert.match(foldedOut, /r:ed000002\.93/);
  assert.match(foldedOut, /목표 끝 26/);
  assert.doesNotMatch(foldedOut, /r:ed000002\.200/);
}
console.log('RECALL PROGRESS CHECKS OK');
