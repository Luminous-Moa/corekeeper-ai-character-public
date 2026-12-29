// memdb-fast.test.mjs — 기억DB 빠르게 (2026-11-26; work/2026-11/2026-11-26-기억DB-확장성-조사.md 4.1, 5 권고 1): the database reads
// that read only what is new (memstore-db.mjs: heard by rowid and a talk part's lines put in again from what was read, the
// chest / station / tile mark projections and the cells / goal runs kept and read on, the exits after the last travel snapshot by
// id) give, read for read, what the reads of b0846289 gave (memdb-fast.mjs: the same parts, OLD / NEW with their caches, OLDF /
// NEWF afresh). The E1 made-up world replayed into a database (memdb-equal.mjs), then grown batch by batch as the writer writes
// (AIMemApply's own upserts): new looks of chests and stations (contents, another instance on a tile, absences), placing
// events, instance links added late, an object kind given its number late (KindNumber), tile marks made / gone / back / of
// another kind, cells out of order, goal runs started and ended with the people near, travel snapshots and exits, world talk
// written live, the attach's talk part (core-tests --memdb-talk-snapshot) numbering them, the notices past the kept count; then
// the cache's rules — a new generation at the same path, a copy of the same generation with the caches dropped, a missing file.
// Over the stores: the memory_index and queries of a DbStore of each, LINKS on. And chatApply(chatClass) = chatTake.
import fs from 'node:fs';
import path from 'node:path';
import { makeWorld, replayWorld, stripNew, talkSnapshot, tmpDir } from './memdb-equal.mjs';
import { chatSplitSame, compareStep, readChatLines, sides, writer } from './memdb-fast.mjs';
import * as memstore from '../memstore.mjs';
import { FileStore, MemIndex } from '../memstore.mjs';
import { contextOf, findGame, memoryIndex, runQueries } from '../memory.mjs';
import { LINKS } from '../memderive.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const game = findGame().game;
if (!game) { console.log('memdb-fast: needs the game graph (KG_DATA)'); process.exit(2); }
if (process.env.AI_MEMGRAPH_LINKS) { console.log('memdb-fast: unset AI_MEMGRAPH_LINKS'); process.exit(2); }

const T = tmpDir('memdb-fast-'), root = path.join(T, 'AIPlayers'), world = 'f'.repeat(32), W = path.join(root, world), file = path.join(W, 'memory.sqlite');
makeWorld(root, world, game, { clean: true });
// the field is read from the world's farm-plots.json (memstore.mjs readFarmPlots), which the reads of b0846289 do not know:
// these reads are compared over the database alone
fs.rmSync(path.join(W, 'farm-plots.json'), { force: true });
ok(/REPLAY OK/.test(replayWorld(W, file)), 'the made-up world replayed');
const S = await sides();
const args = { file, world, game, joinEnd: true };
const members = ['claude', 'gpt', 'grok'];

// the stores over each side's read, as the read switch makes them (the files' state of the member), LINKS on
const saved = { ...LINKS };
function storesSame(tag) {
  LINKS.spatial = LINKS.text = LINKS.heard = true;
  try {
    for (const member of members) {
      const fs0 = FileStore.open({ root, world, member, game, index: new MemIndex(path.join(W, member), game, { joinEnd: true }) });
      const ra = S.OLD.readDb({ ...args, member }), rb = S.NEW.readDb({ ...args, member });
      if (!ra.ok || !rb.ok) { ok(ra.why === rb.why, `${tag} ${member}: both read the same way (${ra.why} / ${rb.why})`); continue; }
      const ctx = (Store, r) => contextOf(new Store(r, fs0.state), { world, member, game, tile: [3, 4] });
      const a = ctx(S.OLD.DbStore, ra), b = ctx(S.NEW.DbStore, rb);
      const qs = [{ q: 'near', place: 'here', radius: 200 }, { q: 'near', place: 'tile:100,100', radius: 40, show: ['chest', 'station', 'ore', 'water', 'farm', 'visited'] }, { q: 'about', target: 'o:100' }, { q: 'about', target: 'o:4003' },
        { q: 'find', text: '상자' }, { q: 'when', ago_min: [100000, 0], kind: 'heard' }, { q: 'goal', key: 'g:gather:Wood' }];
      const [ta, tb] = [a, b].map((c) => stripNew([memoryIndex(c), runQueries(c, qs).text].join('\n')));
      let i = 0; while (i < ta.length && ta[i] === tb[i]) i++;
      ok(ta === tb, `${tag} ${member}: the memory_index and ${qs.length} queries the same over both stores (${ta.length} chars)`, `at ${i}: ${JSON.stringify(ta.slice(Math.max(0, i - 80), i + 80))} / ${JSON.stringify(tb.slice(Math.max(0, i - 80), i + 80))}`);
    }
  } finally { Object.assign(LINKS, saved); }
}
function step(tag, { stores = false } = {}) {
  for (const r of compareStep(S, args, members)) ok(r.same && r.fresh, `${tag} ${r.member}: the same read as b0846289 (with caches: ${r.same}, afresh: ${r.fresh}, ${r.len} chars)`, r.why);
  if (stores) storesSame(tag);
}

// ---- chatTake split in two (memstore.mjs chatClass / chatApply)
{
  const ls = readChatLines(path.join(W, 'chat.jsonl'));
  const odd = ['', '   ', '{"notice_kind":"memsql","id":"m1","text":"x","role":"notice"}', '{"v":2,"id":"g1","text":"주웠다","role":"notice","notice_kind":"game","t":5}', '{"v":2,"id":"c1","text":"명령","role":"notice","notice_kind":"command","t":6}',
    'not json', '{"id":5,"text":"x"}', '{"id":"","text":"x"}', '{"id":"r1","text":"x","role":"stranger"}', '{"id":"r2","role":"member"}', ls[0], ls[1], ls[0],
    '{"v":2,"id":"o1","text":"x","role":"notice","notice_kind" : "memsql"}', '{"v":2,"id":"e1","text":"x","role":"notice","notice_kind" : "game"}', '{"v":2,"id":"e1","text":"y","role":"member"}', '{"v":2,"id":"o1","text":"z","role":"member"}'];
  const extra = Array.from({ length: 4100 }, (_, i) => `{"v":2,"id":"n${i}","text":"알림 ${i}","role":"notice","notice_kind":"game","t":${1795300000 + i}}`);
  const d1 = chatSplitSame(memstore, [...ls, ...odd]), d2 = chatSplitSame(memstore, [...odd, ...extra, ...ls.slice(0, 50)], 3);
  ok(!d1 && !d2, `chatApply(chatClass(line)) = chatTake(line) on ${ls.length + odd.length} lines (the world's, empty, memsql / game / command notices, broken, repeated ids, a kind written with a space) in 5 orders, and past the kept notices (4,100)`, d1 || d2);
}

// ---- cold, then the attach's talk part over the lines written live by the replay
step('cold', { stores: true });
ok(/TALK .*flushed True/.test(talkSnapshot(W, file)), 'the attach talk part (core-tests) numbered the lines');
step('after the talk part', { stores: true });

// ---- the writer's batches
const w = writer(file);
const one = (sql, ...a) => w.db.prepare(sql).get(...a);
const kindOf = (name) => Number(one('SELECT entity_id AS id FROM entities WHERE kind = \'object_kind\' AND source_id = ?', name).id);
const chestKind = kindOf('InventoryChest'), benchKind = kindOf('WoodenWorkBench'), anvilKind = kindOf('CopperAnvil');
const lineOf = (id, o) => ({ v: 2, world, clock: '2026-11-01T10:00:00.000+09:00', to: [], to_names: [], to_all: false, tile: null, in_talk: false, id, sess: 'c9', seq: 0, t: 1795309000 + w.next(), play: 3000, play_of: 'claude', plays: { claude: 3000, gpt: 100 }, from_id: 'gpt', from: 'GPT', role: 'member', text: `말 ${id}`, ...o });
const live = [];
const say = (id, o = {}, aud = [['claude', 3000], ['grok', 50]]) => { const l = lineOf(id, o); w.utter(l, aud); live.push(l); return l; };
let c1, c2, st1, unnumbered;
w.batch('claude', (b, seq, t) => {
  const ev = b.event('claude', 'object_placed', { what: 'chest' });
  c1 = b.entity('chest', 'world', 'fast:c1', 'InventoryChest'); b.link(c1, chestKind);
  c2 = b.entity('chest', 'world', 'fast:c2', 'InventoryChest'); b.link(c2, chestKind);
  b.role(ev, c1, 'placed');
  b.obs('claude', c1, 'presence', ev, t, 100, 100);
  b.obs('claude', c1, 'contents', ev, t + 1, 100, 100, { slots: 18, free: 10, items: [[benchKind, 2], [anvilKind, 5]] });
  b.obs('claude', c2, 'contents', ev, t + 2, 100, 100, { slots: 18, free: 3, items: [[anvilKind, 1]] });   // another instance on the tile
  b.obs('claude', c1, 'presence', ev, t + 3, 100, 100, { slots: 18, free: 9 });
  b.obs('claude', null, 'absence', ev, t + 4, -3, -6);                                                  // an InventoryChest's tile seen empty
  st1 = b.entity('station', 'world', 'fast:s1', 'WoodenWorkBench'); b.link(st1, benchKind);
  b.obs('claude', st1, 'presence', ev, t, 110, 100);
  const ev2 = b.event('claude', 'object_placed', { what: 'station' }, { t: t - 50 }); b.role(ev2, st1, 'placed');
  b.obs('claude', 41, 'absence', ev, t + 5, 5, 5);                                                       // the anvil gone
  unnumbered = b.kind('FastNoSuchKind');                                                                // a kind named first, its number later
  const s2 = b.entity('station', 'world', 'fast:s2', 'FastNoSuchKind'); b.link(s2, unnumbered); b.obs('claude', s2, 'presence', ev, t, 120, 100);
  b.mark('claude', 'ore', 40, 41, kindOf('InventoryChest'), ev, t); b.mark('claude', 'ore', -50, 3, unnumbered, ev, t);
  b.mark('claude', 'water', 7, 8, null, ev, t + 9); b.mark('claude', 'water', 2, 3, null, ev, t, 'gone'); b.mark('claude', 'water', 300, -2, null, ev, t);
  for (const [cx, cy, s, sz] of [[-5, 3, 'seen', 1], [50, -2, 'seen', 1], [0, 0, 'seen', 1], [-1, 9, 'visited', 4], [0, 1, 'seen', 4], [7, -7, 'seen', 1]]) b.cell('claude', s, cx, cy, ev, t, sz);
  b.event('claude', 'state_snapshot', { part: 'travel', exit_seq: 4, exits: [['g:10,10:E', '막다른 길', 3, 1, 2], ['g:5,5:N', '이동 실패', 1, 1, 1]] });
  b.event('claude', 'exit_taken', { key: 'g:10,10:E' }); b.event('claude', 'exit_result', { key: 'g:10,10:E', outcome: '고른 출구가 막힘', steps: 4 });
  b.event('claude', 'exit_taken', { key: 'g:20,-4:W' });
  b.event('gpt', 'exit_taken', { key: 'g:1,1:S' });                                                      // another member's (no travel snapshot of its own)
  b.runStart('claude', 'fast.r1', 'gather:Wood', ev); b.runStart('claude', 'fast.r2', 'gather:Stone', ev);
  for (let i = 0; i < 5; i++) say(`fast.l${i}`);
  say('fast.h1', { from_id: 'host', from: 'Luminous', role: 'host', to: ['claude'], mention: true, text: '@Claude 나무 가져와' }, [['claude', 3001]]);
});
step('batch 1 (chests, stations, marks, cells, exits, runs, live talk)', { stores: true });
w.batch('claude', (b, seq, t) => {
  const ev = b.event('claude', 'goal_end', { run: 'fast.r1' });
  b.runEnd('claude', 'fast.r1', ev, [['Luminous', 'nearby_host'], ['GPT', 'nearby']]);
  const ev3 = b.event('claude', 'goal_end', { run: 'fast.r3' }); b.runStart('claude', 'fast.r3', 'craft:X', ev3); b.runEnd('claude', 'fast.r3', ev3);
  b.db.prepare('UPDATE entities SET static_json = json_set(COALESCE(static_json, \'{}\'), \'$.object_id\', ?) WHERE entity_id = ? AND (static_json IS NULL OR json_extract(static_json, \'$.object_id\') IS NULL)').run(4003, unnumbered);   // KindNumber
  b.mark('claude', 'ore', 40, 41, null, ev, t, 'gone'); b.mark('claude', 'water', 7, 7, null, ev, t, 'gone'); b.mark('claude', 'ore', 10, 10, kindOf('CopperAnvil'), ev, t);
  b.mark('claude', 'ore', 30, 30, 34, ev, t + 20);                                                       // seen again: last_seen only
  b.obs('claude', null, 'absence', ev, t, 100, 100);                                                     // the chest tile empty: since / alt start again
  b.obs('claude', c1, 'presence', ev, t + 1, 100, 100);
  b.link(c2, benchKind);                                                                                 // a second kind for an instance (late)
  b.obs('claude', c2, 'presence', ev, t + 2, 100, 100, { slots: 9, free: 9 });                          // the other instance now the tile's last look
  { const ev4 = b.event('claude', 'object_placed', { what: 'chest' }, { t: t + 7 }); b.role(ev4, c2, 'placed'); }                // a placing of an instance read before
  b.event('claude', 'exit_result', { key: 'g:20,-4:W', outcome: '', steps: 0, aborted: true });
  b.cell('claude', 'seen', -5, 3, ev, t + 30);                                                           // a cell seen again (last_* only)
  say('fast.m1', { role: 'notice', notice_kind: 'memsql', from_id: 'game', text: '기억' }); say('fast.g1', { role: 'notice', notice_kind: 'game', from_id: 'game', text: '주웠다' });
  say('fast.c1', { role: 'notice', notice_kind: 'command', from_id: 'game', text: '/ai' }); w.utter({ ...lineOf('fast.x1'), id: undefined, text: '번호 없음' }, [['claude', 3001]], 'fast.x1');
});
step('batch 2 (run ends, a kind numbered late, a late link, marks gone / back / seen again, an absence, notices)', { stores: true });
// (not the writer's way — a row comes with its file_line only in a talk part's batch — but the read on must keep it for the next one)
w.batch('claude', () => { const l = lineOf('fast.p1', { text: '번호 붙어 옴' }); w.utter(l, [['claude', 3001]]); w.db.prepare('UPDATE utterances SET file_line = ? WHERE utterance_id = ?').run(5, l.id); });
step('a row numbered outside a talk part, read on');

// ---- the attach's talk part again: the live lines numbered, lines only in the file put in
{
  const extraLines = [lineOf('fast.f1', { text: '파일에만' }), lineOf('fast.f2', { from_id: 'host', from: 'Luminous', role: 'host', text: '다들 모여' })];
  fs.appendFileSync(path.join(W, 'chat.jsonl'), [...live.filter((l) => l.id), ...extraLines].map((l) => JSON.stringify(l)).join('\n') + '\n');
  live.length = 0;
}
ok(/TALK .*flushed True/.test(talkSnapshot(W, file)), 'the attach talk part again (the live lines numbered, two new)');
step('after the second talk part', { stores: true });
w.batch('gpt', (b) => { for (let i = 0; i < 2100; i++) say(`fast.n${i}`, { role: 'notice', notice_kind: 'game', from_id: 'game', text: `알림 ${i}` }, [['claude', 3002], ['gpt', 101]]); say('fast.after', { text: '알림 뒤' }); });
step('2,100 notices written live (past the kept 2,000 × 2)');
fs.appendFileSync(path.join(W, 'chat.jsonl'), live.map((l) => JSON.stringify(l)).join('\n') + '\n'); live.length = 0;
ok(/TALK .*flushed True/.test(talkSnapshot(W, file)), 'the attach talk part a third time');
step('after the third talk part', { stores: true });
step('nothing new (the kept lists given again)');
w.batch('grok', (b, seq, t) => { const ev = b.event('grok', 'exit_taken', { key: 'g:3,3:E' }); b.cell('grok', 'seen', 9, 9, ev, t); b.obs('grok', 39, 'presence', ev, t, 3, 4); say('fast.y1', { from_id: 'grok', from: 'Grok' }, [['claude', 3003], ['gpt', 102]]); });
step('a batch of another member');
// In-place incremental Set/Map across delta turns, sorted equality with fresh read,
// and state='seen' filter against same-size/same-coord visited rows and first_utc=NULL seen rows
{
  const before = S.NEW.readDb({ ...args, member: 'claude' });
  const prevSeen = before.spatial.seen, prevCellAt = before.spatial.cellAt;
  w.batch('claude', (b, seq, t) => {
    const ev = b.event('claude', 'cells_seen', {});
    b.cell('claude', 'seen', -100, 5, ev, t, 1);
    b.cell('claude', 'seen', -200, -30, ev, null, 1);         // first_utc = NULL
    b.cell('claude', 'visited', -100, 5, ev, t, 1);           // same size=1, same coord, state='visited'
    b.cell('claude', 'visited', -300, -40, ev, t, 1);         // size=1 visited-only coord
  });
  S.NEWF._dropCaches();
  const after = S.NEW.readDb({ ...args, member: 'claude' });
  const fresh = S.NEWF.readDb({ ...args, member: 'claude' });
  const sortEntries = (m) => [...m].sort((a, b) => (a[0] < b[0] ? -1 : a[0] > b[0] ? 1 : 0));
  ok(
    after.spatial.seen === prevSeen && after.spatial.cellAt === prevCellAt,
    'delta turn updates cached seen Set and cellAt Map in place'
  );
  ok(
    JSON.stringify([...after.spatial.seen].sort()) === JSON.stringify([...fresh.spatial.seen].sort())
    && JSON.stringify(sortEntries(after.spatial.cellAt)) === JSON.stringify(sortEntries(fresh.spatial.cellAt))
    && after.spatial.seen.has('-100,5') && after.spatial.seen.has('-200,-30')
    && !after.spatial.seen.has('-300,-40')
    && after.spatial.cellAt.has('seen|-100,5') && !after.spatial.cellAt.has('seen|-200,-30')
    && ![...after.spatial.cellAt.keys()].some((k) => k.startsWith('visited|')),
    'delta Set/Map match fresh read contents, include first_utc=NULL seen (without cellAt), and exclude cell_size=1 visited rows'
  );
  step('negative/null/visited cell batch');
}
// Incremental rare finds: first presence -> size change -> same size with non-monotonic earlier time -> absence -> rediscovery
{
  let f1;
  w.batch('claude', (b, seq, t) => {
    const ev = b.event('claude', 'find_seen', {});
    f1 = b.entity('find', 'world', '4003:15,-20', 'CopperWorkbench');
    b.link(f1, anvilKind);
    b.obs('claude', f1, 'presence', ev, t + 100, 15, -20, { via: 'in_view', spanW: 1, spanH: 1, occ: 'find:4003:15,-20' });
  });
  step('find: first presence');
  w.batch('claude', (b, seq, t) => {
    const ev = b.event('claude', 'find_seen', {});
    b.obs('claude', f1, 'presence', ev, t + 110, 15, -20, { via: 'in_view', spanW: 2, spanH: 3, occ: 'find:4003:15,-20' });
  });
  step('find: size change');
  w.batch('claude', (b, seq, t) => {
    const ev = b.event('claude', 'find_seen', {});
    b.obs('claude', f1, 'presence', ev, t + 105, 15, -20, { via: 'in_view', spanW: 2, spanH: 3, occ: 'find:4003:15,-20' });
  });
  step('find: same size with non-monotonic earlier time');
  w.batch('claude', (b, seq, t) => {
    const ev = b.event('claude', 'find_gone', {});
    b.obs('claude', f1, 'absence', ev, t + 120, 15, -20, { via: 'in_view', spanW: 2, spanH: 3, occ: 'find:4003:15,-20' });
  });
  step('find: absence');
  w.batch('claude', (b, seq, t) => {
    const ev = b.event('claude', 'find_seen', {});
    b.obs('claude', f1, 'presence', ev, t + 130, 15, -20, { via: 'in_view', spanW: 2, spanH: 3, occ: 'find:4003:15,-20' });
  });
  step('find: rediscovery after absence', { stores: true });
}
// Incremental experience grants (fought / pattern / variant): NEW cached read matches NEWF fresh read
{
  const grant = (b, kind, sid, grantType, t, stat = null) => {
    const ev = b.event('claude', 'known_note', {});
    const e = b.entity(kind, 'game', sid, sid, stat);
    b.db.prepare('INSERT OR IGNORE INTO knowledge_grants(member_id, catalog_id, target_entity, grant_type, evidence_event, known_utc, known_sequence) VALUES(?, \'\', ?, ?, ?, ?, ?)')
      .run('claude', e, grantType, ev, t, b.seq);
  };
  w.batch('claude', (b, seq, t) => {
    grant(b, 'object_kind', 'LarvaHiveBoss', 'seen', t, JSON.stringify({ object_id: 3005 }));
    grant(b, 'object_kind', 'LarvaHiveBoss', 'fought', t + 1, JSON.stringify({ object_id: 3005 }));
    grant(b, 'creature_pattern', '3005:mortar:9300', 'pattern', t + 2);
  });
  S.NEWF._dropCaches();
  const inc1 = S.NEW.readDb({ ...args, member: 'claude' });
  const fr1 = S.NEWF.readDb({ ...args, member: 'claude' });
  w.batch('claude', (b, seq, t) => {
    grant(b, 'creature_pattern', '3005:mortarFloor:9300', 'pattern', t + 3);
    grant(b, 'creature_variant', '3004:1:0', 'variant', t + 4);
  });
  S.NEWF._dropCaches();
  const inc2 = S.NEW.readDb({ ...args, member: 'claude' });
  const fr2 = S.NEWF.readDb({ ...args, member: 'claude' });
  const serExp = (r) => JSON.stringify({
    fought: [...(r.known?.fought || [])],
    patterns: [...(r.known?.patterns || [])],
    variants: [...(r.known?.variants || [])],
    vf: [...(r.known?.view?.fought || [])],
    vp: [...(r.known?.view?.patterns || [])].map(([k, s]) => [k, [...s]]),
    vv: [...(r.known?.view?.variants || [])].map(([k, m]) => [k, [...m]]),
  });
  ok(serExp(inc1) === serExp(fr1) && serExp(inc2) === serExp(fr2)
    && inc2.known.fought.has(3005)
    && inc2.known.patterns.has('3005:mortar:9300') && inc2.known.patterns.has('3005:mortarFloor:9300')
    && inc2.known.variants.has('3004:1:0'),
    'NEW incremental read matches NEWF fresh read across fought/pattern/variant grants');
}
w.close();

// ---- the cache's rules
{
  const moved = path.join(T, 'moved'); fs.mkdirSync(moved);
  const away = (tag) => { for (const f of [file, `${file}-wal`, `${file}-shm`]) if (fs.existsSync(f)) fs.renameSync(f, path.join(moved, `${tag}-${path.basename(f)}`)); };
  // a copy of the same generation, the caches dropped (as the tests reset a database)
  const keep = path.join(T, 'keep.sqlite'); fs.copyFileSync(file, keep);
  // a new generation at the same path (the database made again)
  const again = path.join(T, 'again'), againDb = path.join(again, 'memory.sqlite');
  fs.cpSync(W, again, { recursive: true, filter: (f) => !/memory\.sqlite/.test(f) });
  ok(/REPLAY OK/.test(replayWorld(again, againDb)), 'a second replay (a new generation)');
  away('gen'); fs.copyFileSync(againDb, file);
  step('a new generation at the same path (both: the read that sees it goes to the files, the cache dropped)');
  step('the new generation read on');
  away('missing');
  step('the database missing');
  fs.copyFileSync(keep, file); S.OLD._dropCaches(); S.NEW._dropCaches();
  step('the first generation again, the caches dropped (_dropCaches)', { stores: true });
}

console.log(fails ? `MEMDB FAST: ${fails} of ${checks} FAILED` : `MEMDB FAST CHECKS OK (${checks})`);
process.exit(fails ? 1 : 0);
