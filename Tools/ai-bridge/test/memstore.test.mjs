// FileStore's contract on a synthetic member, including legacy file layouts.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { openMemory, createMemoryOpener } from '../memctx.mjs';
import { createMemoryOpener as createDecisionOpener } from '../memory.mjs';
import { NEAR_SHOW, runQuery } from '../memquery.mjs';
import * as graph from '../memgraph.mjs';
import { querySystemAll } from '../front.mjs';
import { DbIndex } from '../memstore-db.mjs';
import { actOf, asStore, kgCandidates, DEFAULT_KG } from '../memstore.mjs';
import { outWord, runLine } from '../memrender.mjs';
import { vitalsFrom } from './vitals-fixture.mjs';

const potFail = actOf({ act: 'cook.put', second: 'BombPepper', state: { way_id: 42, way_at: [3, -7] } });
assert.equal(potFail.second, 'BombPepper');
assert.equal(potFail.state.wayId, 42);
assert.deepEqual(potFail.state.wayAt, [3, -7]);
assert.equal(actOf({ state: { way_id: 42 } }).state.wayId, undefined);
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'memstore-'));
const oldHome = process.env.AI_BRIDGE_HOME, oldKg = process.env.KG_DATA;
try {
  process.env.AI_BRIDGE_HOME = root;
  const homeKg = path.join(root, 'knowledge');
  process.env.KG_DATA = 'env-kg';
  assert.deepEqual(kgCandidates('extra'), ['extra', 'env-kg', homeKg, DEFAULT_KG]);
  assert.deepEqual(kgCandidates('env-kg'), ['env-kg', homeKg, DEFAULT_KG]);
  delete process.env.KG_DATA;
  assert.deepEqual(kgCandidates(), [homeKg, DEFAULT_KG]);
} finally {
  if (oldHome === undefined) delete process.env.AI_BRIDGE_HOME; else process.env.AI_BRIDGE_HOME = oldHome;
  if (oldKg === undefined) delete process.env.KG_DATA; else process.env.KG_DATA = oldKg;
}
const world = 'w', member = 'one', dir = path.join(root, world, member);
const game = {
  nodes: { 'o:3': { id: 3, name: 'Workbench', ko: '작업대' }, 'o:7': { id: 7, name: 'ScrapPart', ko: '폐품 조각' } },
  out: {}, in: {}, byName: new Map([['Workbench', 'o:3'], ['ScrapPart', 'o:7']]),
};
const run = 's.1', key = 'place:Workbench';
const event = (id, kind, d, ents = []) => ({ id, t: id * 100, play: id * 10, sess: 's', run, kind, d, ents });
const write = (file, data) => fs.writeFileSync(path.join(dir, file), JSON.stringify(data));
const request = { root, world, member, game, tile: [0, 0] };
try {
  fs.mkdirSync(dir, { recursive: true });
  const events = [
    event(1, 'chat', { role: 'host', from: 'Host', text: '작업대' }),
    event(2, 'goal_start', { key, tile: [0, 0] }, ['item:Workbench', 'area:Slime']),
    event(3, 'eat', { item: 'Berry' }),
    event(4, 'goal_end', { run, key, item: 'Workbench', outcome: 'completed', tile: [0, 0] }, ['item:Workbench'])
  ];
  fs.writeFileSync(path.join(dir, 'events.jsonl'), events.map(e => JSON.stringify(e)).join('\n') + '\n');
  write('exp_state.json', { play: 50 });
  write('known.json', { seenId: [3], seenAt: [11], heldId: [3], heldAt: [12] });
  const memory = { stationId: [3], stationXY: [0, 0], baseSet: 1, baseXY: [11, 12] };
  write('memory.json', memory);
  const ctx = openMemory(request), store = ctx.store;
  assert.deepEqual(store.meta(), { count: 4, maxPlay: 40, lastCond: null, firstId: 1, lastId: 4, play: 50, hostName: 'Host' });
  const internal = createDecisionOpener()(request);
  for (const field of ['idx', 'mem', 'bases', 'known']) assert(!Object.hasOwn(internal, field));
  assert.equal(ctx.idx, store.index);
  const { store: omitted, ...legacy } = ctx;
  for (const [method, ...args] of [
    ['header'], ['knownNote', 'o:3'], ['playerRelations', 'Host'], ['memoryIndex'],
    ['resolveTarget', 'o:3'], ['runQuery', { q: 'near', place: 'base' }],
    ['runQueries', [{ q: 'about', target: 'o:3' }]], ['spatial'],
    ['objName', 'o:3'], ['memName', 'o:3'], ['runLine', store.run(run)],
  ]) {
    assert.deepEqual(graph[method](legacy, ...args), graph[method](ctx, ...args), method);
  }
  const minimal = { idx: new graph.MemIndex('', null), play: 0, cond: null, game: null, member: 'gemini' };
  assert.match(graph.header(minimal), /기록 0개/);
  assert.match(graph.memoryIndex(minimal), /적 0\/전체 0종/);
  assert.deepEqual(graph.playerRelations(minimal, 'Host').ask, []);
  assert.match(graph.runQuery(minimal, { q: 'near', place: 'base' }).text, /기지가 정해지지 않음/);
  const ids = rows => rows.map(r => r.id);
  assert.deepEqual(ids(store.rows({ kinds: ['eat', 'goal_end'], playFrom: 20, playTo: 40, utcFrom: 100, utcTo: 399 })), [3]);
  assert.deepEqual(ids(store.rows()), [1, 2, 3, 4]);
  assert.equal(store.row(5), null);
  assert.deepEqual(ids(store.byKey('o:3')), [2, 4]);
  assert.equal(store.byKey('o:3')[0], store.row(2));
  assert.deepEqual(store.keys('area:'), ['area:Slime']);
  assert.equal(store.has('o:3'), true);
  assert.equal(store.count('o:3'), 2);
  assert.equal(store.count('unknown'), 0);
  assert.deepEqual(ids(store.named('o:3')), [1]);
  assert.deepEqual(ids(store.byRun(run)), [1, 2, 3, 4]);
  assert.deepEqual([...store.runs()], [store.run(run)]);
  assert.deepEqual(store.runsByKey(key), [store.run(run)]);
  assert.deepEqual([...store.runKeys()], [key]);
  assert.deepEqual(store.place(store.row(2)), { cell: [0, 0], tile: [0, 0], area: 'Slime', est: false });
  assert.deepEqual(store.area(store.row(1)), { area: 'Slime', est: true });
  assert.equal(store.objKey('Workbench'), 'o:3');
  assert.deepEqual(store.known().seen, new Map([[3, 11]]));
  assert.deepEqual(store.known().held, new Map([[3, 12]]));
  assert.deepEqual(store.known().input.seenId, [3]);
  assert.equal(store.known().view, ctx.view);
  assert.deepEqual(store.mem(), memory);
  assert.equal(store.bases(), null);
  assert.deepEqual(store.memPoints().map(p => [p.kind, p.id, p.x, p.y]), [['station', 3, 0, 0]]);
  assert.equal(store.meals().of.get(store.row(3)).n, 1);
  // Approved ordering exception: legacy near lines and equidistant placements
  // use kind, numeric ObjectID, x, y; a pot-only memory is outside the old station line.
  write('memory.json', {
    ...memory, oreId: [9, 5, 9], oreXY: [1, 0, 0, 1, 1, 1],
    stationId: [4, 3, 3], stationXY: [5, 0, 1, 0, -1, 0], potId: [8], potXY: [0, 0],
  });
  const ordered = openMemory(request);
  const near = runQuery(ordered, { q: 'near', place: 'here' }).text;
  assert.match(near, /기억한 광석: o:5\(이름 없는 물체\) 1곳, o:9\(이름 없는 물체\) 2곳/);
  assert.match(near, /기억한 제작대: 작업대\(Workbench\) 타일 -1,0, 작업대\(Workbench\) 타일 1,0, o:4\(이름 없는 물체\) 타일 5,0/);
  assert(!near.includes('o:8'));
  assert.match(runQuery(ordered, { q: 'goal', key: 'g:' + key }).text, /놓은 자리\(기억한 작업대\) 타일 -1,0/);

  write('memory.json', { baseSet: 1, baseXY: [], stationId: [3], stationXY: [999, 999] });
  const emptyBase = runQuery(openMemory(request), { q: 'near', place: 'base', radius: 0 });
  assert.equal(emptyBase.hits, 0);
  assert(!emptyBase.text.includes('999,999'));
  const baseOf = ctx => runQuery(ctx, { q: 'near', place: 'base' }).text;
  const second = path.join(root, world, 'two');
  fs.mkdirSync(second);
  fs.writeFileSync(path.join(second, 'memory.json'), JSON.stringify({ baseSet: 1, baseXY: [-2, 4] }));
  write('travel-memory.json', { exitKeys: ['g:10,11:E'], exitOutcomes: ['고른 출구가 막힘'] });
  write('avoid-zones.json', { zones: [{ x: 12, y: 13, r: 4 }] });
  fs.writeFileSync(path.join(second, 'travel-memory.json'), JSON.stringify({ exitKeys: ['g:-1,-1:E'], exitOutcomes: ['고른 출구가 막힘'] }));
  fs.writeFileSync(path.join(second, 'avoid-zones.json'), JSON.stringify({ zones: [{ x: -1, y: -1, r: 1 }] }));
  const separateIndex = new graph.MemIndex(second, game);
  const injected = graph.context({ ...request, index: separateIndex });
  assert.equal(injected.dir, dir);
  assert.equal(injected.idx, separateIndex);
  assert.equal(injected.store.meta().count, 0);
  for (const source of [injected, { dir, idx: separateIndex, mem: memory, game }]) {
    const space = graph.spatial(source);
    assert.deepEqual(space.blocked.map(e => [e.x, e.y]), [[10, 11]]);
    assert.deepEqual(space.avoid.map(z => [z.x, z.y]), [[12, 13]]);
  }
  const current = { dir, idx: separateIndex, mem: memory, game };
  const next = { ...current }, other = { ...current, dir: second };
  const snapshot = graph.spatial(current);
  write('avoid-zones.json', { zones: [{ x: 23, y: 13 }] });
  assert.equal(graph.spatial(current), snapshot);
  assert.equal(current._sp, snapshot);
  assert.equal(snapshot.avoid[0].x, 12);
  assert.equal(graph.spatial(other).avoid[0].x, -1);
  assert.equal(graph.spatial(next).avoid[0].x, 23);
  assert(!Object.hasOwn(current, 'store'));

  const placing = { ...legacy, _memPts: undefined };
  const placeGoal = () => graph.runQuery(placing, { q: 'goal', key: 'g:' + key }).text;
  assert.match(placeGoal(), /놓은 자리\(기억한 작업대\) 타일 0,0/);
  const savedPoints = placing._memPts;
  placing.mem = { stationId: [3], stationXY: [7, 7] };
  assert.match(placeGoal(), /놓은 자리\(기억한 작업대\) 타일 0,0/);
  assert.equal(placing._memPts, savedPoints);
  assert.deepEqual(savedPoints, [{ id: 3, x: 0, y: 0, kind: 'station' }]);
  assert.match(baseOf(ctx), /기지 타일 11,12/);
  assert.match(baseOf(openMemory({ ...request, member: 'two' })), /기지 타일 -2,4/);
  assert.match(baseOf(openMemory({ ...request, member: 'three' })), /기지가 정해지지 않음/);
  fs.writeFileSync(path.join(root, world, 'bases.json'), JSON.stringify({ version: 1, main: null }));
  assert.match(baseOf(openMemory(request)), /본 기지\(코어\) 타일 0,0/);
  const call = { ...request, tile: undefined, report: { state: { body: { me: { tile: '-4,6', bag: { ScrapPart: 1 } } } } }, vitalsFacts: vitalsFrom({ state: { body: { me: { tile: '-4,6' } } } }), recvAt: 12345 };
  const called = openMemory(call);
  assert.deepEqual(called.tile, [-4, 6]);
  assert.equal(openMemory({ ...call, tile: null }).tile, null);
  assert.equal(openMemory({ ...call, vitalsFacts: null }).tile, null);
  assert.equal(called.recvAt, 12345);
  assert(called.view.open.has('o:7'));
  const defaultOpen = createMemoryOpener();
  assert(defaultOpen(call).view.open.has('o:7'));
  assert(!defaultOpen({ ...call, includeReportView: false }).view.open.has('o:7'));
  assert(!called.store.known().view.open.has('o:7'));
  assert(!openMemory({ ...call, includeReportView: false }).view.open.has('o:7'));
  for (const match of querySystemAll('one').matchAll(/"show"\s*:\s*(\[[^\]]*\])/g)) {
    assert(JSON.parse(match[1]).every(name => NEAR_SHOW.includes(name)));
  }
  // B7a (기억 SQLite design-v3 3.1): the LINKS sections read the store's lists — spatial(), heard(), base() — never the
  // files' own shapes, so another store can give the same lists
  const w2 = 'w2', d2 = path.join(root, w2, 'b7a');
  fs.mkdirSync(d2, { recursive: true });
  fs.writeFileSync(path.join(d2, 'events.jsonl'), events.map(e => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d2, 'memory.json'), JSON.stringify({ stationId: [3], stationXY: [1, 1], stationSeen: [5], potId: [3], potXY: [1, 1], potSeen: [500],
    chestId: [7], chestXY: [2, 2], chestOpened: [300], chestSlots: [9, 4], chestItems: [0, 3, 2], waterXY: [5, 5], waterSeen: [100], seen: [99, 99], visited: [88, 88], baseSet: 1, baseXY: [4, 4] }));
  fs.writeFileSync(path.join(d2, 'travel-memory.json'), JSON.stringify({ version: 5, xy: [0, 0, 5, 5, 9, 9], walk: [true, false], exitKeys: ['g:3,3:N'], exitOutcomes: ['고른 출구가 막힘'], exitVisits: [2], exitSteps: [5], exitSeq: [1] }));
  fs.writeFileSync(path.join(d2, 'avoid-zones.json'), JSON.stringify({ zones: [{ x: 6, y: 6, r: 2, why: 'w', set: 9 }, { x: 'a' }] }));
  const b7a = { root, world: w2, member: 'b7a', game, tile: [0, 0] }, s2 = openMemory(b7a).store, sp = s2.spatial();
  assert.deepEqual(Object.keys(sp), ['stations', 'ores', 'chests', 'farm', 'water', 'seen', 'exits', 'avoid', 'finds', 'findsKept', 'noDamage']);
  assert.deepEqual([sp.finds, sp.findsKept, sp.noDamage], [[], false, []]);   // 희귀 자연 채집물: an older memory file keeps no find places
  assert.deepEqual(sp.farm, []);   // the field is the world's farm-plots.json: none here yet
  assert.deepEqual(sp.stations.map(p => [p.kind, p.id, p.key, p.x, p.y, p.seen, p.placed]), [['station', 3, 'o:3', 1, 1, 500, false]]);
  assert.deepEqual(sp.chests.map(c => [c.id, c.x, c.y, c.opened, c.slots, c.free, c.items]), [[7, 2, 2, 300, 9, 4, [{ key: 'o:3', n: 2 }]]]);
  assert.deepEqual(sp.water, [{ x: 5, y: 5, t: 100 }]);
  assert.deepEqual([...sp.seen], ['0,0', '5,5']);
  assert.equal('visited' in sp, false);
  // Deleting travel-memory.json clears cached travel state and savedAt returns 0
  const trFile = path.join(d2, 'travel-memory.json');
  const trRaw = fs.readFileSync(trFile, 'utf8');
  assert(s2.savedAt('travel-memory.json') > 0);
  fs.unlinkSync(trFile);
  assert.equal(s2.savedAt('travel-memory.json'), 0);
  assert.deepEqual([...s2.spatial().seen], []);
  assert.deepEqual(s2.exits(), []);
  fs.writeFileSync(trFile, trRaw);
  assert.deepEqual(sp.exits, [{ key: 'g:3,3:N', x: 3, y: 3, dir: 'N', outcome: '고른 출구가 막힘', steps: 5, visits: 2, seq: 1 }]);
  assert.deepEqual(sp.avoid, [{ x: 6, y: 6, r: 2, why: 'w', set: 9 }]);
  assert.deepEqual(s2.base(), { world: null, own: [4, 4] });
  assert.equal(s2.heard(), null);   // no world talk file
  // the lines it was there for (its time line: play 20 at t 200, so about 70 at t 250), its own words too (heardOf drops
  // them); a line while it was away is not given; the game / command notices apart
  const line = (id, t, o) => JSON.stringify({ v: 2, id, t, clock: '', play: -1, play_of: '', plays: {}, from_id: 'gemini', from: 'Gemini', role: 'member', to: [], to_names: [], to_all: false, tile: null, ...o });
  fs.writeFileSync(path.join(root, w2, 'chat.jsonl'), [line('c.1', 250, { plays: { b7a: 70 }, text: '작업대 저기' }), line('c.2', 255, { plays: { b7a: 900 }, text: '없던 때' }),
    line('c.3', 260, { plays: { b7a: 80 }, from_id: 'b7a', from: 'B', text: '내 말' }), line('c.4', 270, { plays: { b7a: 90 }, role: 'notice', notice_kind: 'game', text: '얻음' })].join('\n') + '\n');
  const heard = openMemory(b7a).store.heard();
  assert.deepEqual(heard.lines.map(l => [l.h.id, l.n, l.play]), [['c.1', 0, 70], ['c.3', 2, 80]]);
  assert.deepEqual([heard.lastT, heard.extraCount, heard.extraFrom(), heard.lost()], [260, 1, 270, 0]);
  assert.deepEqual(heard.extra().map(l => [l.h.id, l.n, l.play]), [['c.4', 0, 90]]);
  graph.LINKS.heard = true;
  try { assert.deepEqual(openMemory(b7a).heard.list.map(x => x.h.id), ['c.1']); } finally { graph.LINKS.heard = false; }
  fs.writeFileSync(path.join(root, w2, 'bases.json'), JSON.stringify({ version: 1, main: { x: 1, y: 2 }, outposts: [{ x: 3, y: 4 }] }));
  assert.deepEqual(openMemory(b7a).store.base(), { world: { main: { x: 1, y: 2 }, outposts: [{ x: 3, y: 4 }] }, own: [4, 4] });
  // B7a D4 (the second ordering exception, with memPoints'): the lists by (kind, ObjectID number, x, y), (x, y), exits
  // (x, y, dir), avoid (x, y, r, set, why) — not the files' order; the ore kinds line of near follows
  fs.writeFileSync(path.join(d2, 'memory.json'), JSON.stringify({ oreId: [9, 5, 9], oreXY: [1, 0, 0, 1, 0, 0], oreSeen: [1, 2, 3], waterXY: [3, 3, 1, 1], farmXY: [9, 9] }));
  fs.writeFileSync(path.join(root, w2, 'farm-plots.json'), JSON.stringify({ v: 1, plots: [[2, 0, 7], [1, 0, 8]] }));   // the world's field; an old memory.json farmXY stays unread
  fs.writeFileSync(path.join(d2, 'travel-memory.json'), JSON.stringify({ exitKeys: ['g:3,3:S', 'g:3,3:E', 'g:1,1:N'], exitOutcomes: ['고른 출구가 막힘', '고른 출구가 막힘', '고른 출구가 막힘'] }));
  fs.writeFileSync(path.join(d2, 'avoid-zones.json'), JSON.stringify({ zones: [{ x: 6, y: 6, r: 3, why: 'b', set: 9 }, { x: 6, y: 6, r: 3, why: 'a', set: 9 }, { x: 6, y: 6, r: 2, set: 9 }] }));
  const sorted = openMemory(b7a).store.spatial();
  assert.deepEqual(sorted.ores.map(p => [p.id, p.x, p.y]), [[5, 0, 1], [9, 0, 0], [9, 1, 0]]);
  assert.deepEqual([sorted.water.map(w => [w.x, w.y]), sorted.farm], [[[1, 1], [3, 3]], [{ x: 1, y: 0, t: 8 }, { x: 2, y: 0, t: 7 }]]);
  fs.writeFileSync(path.join(root, w2, 'farm-plots.json'), '{"v":1,"plots":[');   // a broken file: no field
  assert.deepEqual(openMemory(b7a).store.spatial().farm, []);
  fs.rmSync(path.join(root, w2, 'farm-plots.json'));
  assert.deepEqual(sorted.exits.map(e => e.key), ['g:1,1:N', 'g:3,3:E', 'g:3,3:S']);
  assert.deepEqual(sorted.avoid.map(z => [z.r, z.why]), [[2, ''], [3, 'a'], [3, 'b']]);
  graph.LINKS.spatial = true;
  try { assert.match(runQuery(openMemory(b7a), { q: 'near', place: 'tile:0,0', radius: 4, show: ['ore'] }).text, /광석을 마지막으로 본 때 2종\]\n- o:5\(이름 없는 물체\)[^\n]*\n- o:9/); } finally { graph.LINKS.spatial = false; }
  // 희귀 자연 채집물 (2026-11-23): the finds as stations (kind, ObjectID number, x, y), size and both times; the file keeps them
  fs.writeFileSync(path.join(d2, 'memory.json'), JSON.stringify({ findId: [5837, 2203, 2203], findXY: [3, -1, 9, 9, -4, 2], findWH: [1, 1, 2, 2], findFirst: [30, 20, 10], findSeen: [31, 21, 11], noDmgId: [2203], noDmgXY: [9, 9], noDmgSeen: [40] }));
  const fsp = openMemory(b7a).store.spatial();
  assert.deepEqual(fsp.finds.map(p => [p.kind, p.key, p.x, p.y, p.w, p.h, p.first, p.seen]), [['find', 'o:2203', -4, 2, 1, 1, 10, 11], ['find', 'o:2203', 9, 9, 2, 2, 20, 21], ['find', 'o:5837', 3, -1, 1, 1, 30, 31]]);
  assert.deepEqual([fsp.findsKept, fsp.noDamage], [true, [{ id: 2203, x: 9, y: 9, t: 40 }]]);
  fs.writeFileSync(path.join(d2, 'memory.json'), JSON.stringify({ findId: [], findXY: [], findWH: [], findFirst: [], findSeen: [] }));
  assert.deepEqual([openMemory(b7a).store.spatial().finds, openMemory(b7a).store.spatial().findsKept], [[], true]);   // every find forgotten: still kept
  for (const name of ['memquery', 'memrender', 'memderive', 'memory']) {
    const src = fs.readFileSync(new URL('../' + name + '.mjs', import.meta.url), 'utf8');
    assert.doesNotMatch(src, /store\.(?:mem|exits|avoidZones|bases)\(\)/, name);
    assert.doesNotMatch(src, /\b(?:readChat|extraOf)\b/, name);
  }
  for (const name of ['memquery', 'memrender', 'memderive', 'front', 'select-retrieve', 'nonspeech-observe']) {
    const src = fs.readFileSync(new URL('../' + name + '.mjs', import.meta.url), 'utf8');
    assert.doesNotMatch(src, name.startsWith('mem') ? /\bidx\./ : /\b(?!dn\b)[A-Za-z_$][\w$]*\.idx\./);
    if (name.startsWith('mem')) assert.doesNotMatch(src, /from ['"](?:node:)?(?:fs|sqlite)['"]/);
  }
  // F1-41: goal_end.by overrides cause on both file (MemIndex) and SQLite (DbIndex) paths; legacy rows without by fall back to cause.
  {
    const cases = [
      // Mismatched by vs cause: by always wins
      { run: 'f41.1', by: 'hold', cause: '/ai stop', wantBy: 'hold', wantWord: '내려놓음(hold)' },
      { run: 'f41.2', by: 'host', cause: 'upper LLM hold: W', wantBy: 'host', wantWord: '호스트가 취소' },
      { run: 'f41.3', by: 'code', cause: '/ai stop', wantBy: 'code', wantWord: '코드가 바꿈' },
      { run: 'f41.4', by: 'upper', cause: '/ai stop', wantBy: 'upper', wantWord: '코드가 바꿈' },
      { run: 'f41.5', by: 'replace', cause: '/ai stop', wantBy: 'replace', wantWord: '코드가 바꿈' },
      // Empty string by (key present): C# symmetry -> EndBy.None -> 코드가 바꿈 (never re-parses cause)
      { run: 'f41.6', by: '', cause: '/ai stop', wantBy: '', wantWord: '코드가 바꿈' },
      // Legacy rows without by key: fallback to legacyCancelledWord(cause)
      { run: 'f41.7', cause: '/ai stop', wantBy: undefined, wantWord: '호스트가 취소' },
      { run: 'f41.8', cause: '/ai goal gather Wood 5', wantBy: undefined, wantWord: '호스트가 취소' },
      { run: 'f41.9', cause: 'upper LLM hold: 기다림', wantBy: undefined, wantWord: '내려놓음(hold)' },
      { run: 'f41.10', cause: '내부 재시작', wantBy: undefined, wantWord: '코드가 바꿈' },
    ];
    const wf = 'w-f41', mf = 'f41', df = path.join(root, wf, mf);
    fs.mkdirSync(df, { recursive: true });
    const fileLines = [];
    const dbIdx = new DbIndex(df, game);
    cases.forEach((tc, i) => {
      const payloadObj = {
        run: tc.run,
        key: 'gather:Wood',
        item: 'Wood',
        outcome: 'cancelled',
        cause: tc.cause,
        got: 0,
        count: 5,
        secs: 60,
        downs: 0,
        down_by: [],
        ...(Object.hasOwn(tc, 'by') ? { by: tc.by } : {}),
      };
      const id = i + 1;
      fileLines.push(JSON.stringify({ id, sess: 's41', t: 1000 + id, play: 100 + id, kind: 'goal_end', run: tc.run, d: payloadObj, ents: [] }));
      dbIdx.addDb({
        sid: id, seq: id, sess: 's41', t: 1000 + id, play: 100 + id,
        kind: 'goal_end', run: tc.run, src: 'game', schema: 'goal_end/1',
        payload: JSON.stringify(payloadObj), ents: [], about: [], plan: [], place: null,
      });
    });
    fs.writeFileSync(path.join(df, 'events.jsonl'), `${fileLines.join('\n')}\n`);
    const fileCtx = openMemory({ root, world: wf, member: mf, game, tile: [0, 0] });
    const dbStore = asStore(dbIdx);
    const dbCtx = { store: dbStore, game, member: mf, play: 200, cond: null };
    for (const tc of cases) {
      const uFile = fileCtx.store.run(tc.run);
      const uDb = dbStore.run(tc.run);
      assert.equal(uFile.by, tc.wantBy, `file store.run(${tc.run}).by`);
      assert.equal(uDb.by, tc.wantBy, `sqlite store.run(${tc.run}).by`);
      assert.equal(outWord(uFile.outcome, uFile.cause, uFile.by), tc.wantWord, `file outWord(${tc.run})`);
      assert.equal(outWord(uDb.outcome, uDb.cause, uDb.by), tc.wantWord, `sqlite outWord(${tc.run})`);
      const lFile = runLine(fileCtx, uFile);
      const lDb = runLine(dbCtx, uDb);
      assert.ok(lFile.includes(`→ ${tc.wantWord}`), `file runLine(${tc.run}): ${lFile}`);
      assert.equal(lDb, lFile, `file and sqlite runLine(${tc.run}) match byte-for-byte`);
    }
  }
  console.log('MEMSTORE CHECKS OK');
} finally {
  fs.rmSync(root, { recursive: true, force: true });
}
