// memdb-equal.mjs — FileStore and DbStore on the same record (기억 SQLite B7·B8·B9, 2026-11-24; design
// work/2026-11/2026-11-16-기억조회이전/design-v3.md 5.1 E1 / E2, design-v2.md 4.5-1·2, design.md 9.1). A world folder is
// replayed into a new memory database by the mod's own writer paths (core-tests --memdb-replay, MemDbReplay.cs), then for
// every member the files' context (memory.mjs, as the bridge opens it with the switch off) and the database's
// (memstore-db.mjs DbStore + memory.mjs contextOf, as the switch on opens it) answer the same things, LINKS off:
//   contract  the store methods of design-v3 3.2 but spatial / heard / nearby (B11): meta, rows (all and filtered),
//             observationRows, row, byKey / keys / has / count, named / selfNamed, plans / planKeys, byRun, runs / run /
//             runsByKey / runKeys, place / area of every row, objKey, known (seen / held times, tiles, drops, the view),
//             memPoints, meals
//   bytes     design v1 9.1's query set Q(a)-(h) (about every key, goal every key, near tiles / base / core / area at radii,
//             when windows and kinds, follow, game view sample, find words, logged queries), the memory_index, runQueries
//             batches, prefetch (freezeQueries), the
//             select-retrieve fact lines
// Each difference is kept with its first differing line; a known kind (design v2 4.4 C1-C5) is classified, never hidden.
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { buildCoreTests } from './core-build.mjs';
import { LINKS, heardNearHold } from '../memderive.mjs';
import { contextOf, createMemoryOpener, freezeQueries, memoryIndex, runQueries, withHealth } from '../memory.mjs';
import { runQuery } from '../memquery.mjs';
import { DbStore, readDb } from '../memstore-db.mjs';
import { g4 } from '../memsql-read.mjs';
import * as R from '../select-retrieve.mjs';
import { lastJoinHint } from '../lastjoin.mjs';

export function replayWorld(worldDir, dbFile) {
  const dll = buildCoreTests();
  fs.mkdirSync(path.dirname(dbFile), { recursive: true });
  for (const f of [dbFile, `${dbFile}-wal`, `${dbFile}-shm`]) if (fs.existsSync(f)) fs.rmSync(f);   // a read-only open leaves -wal / -shm (L2): the writer refuses them without the database
  return execFileSync('dotnet', [dll, '--memdb-replay', worldDir, dbFile], { encoding: 'utf8', maxBuffer: 64 << 20 });
}

// B11 review 중요-1: the attach snapshot's talk part on a replayed database (core-tests --memdb-talk-snapshot)
export function talkSnapshot(worldDir, dbFile) {
  const dll = buildCoreTests();
  return execFileSync('dotnet', [dll, '--memdb-talk-snapshot', worldDir, dbFile], { encoding: 'utf8', maxBuffer: 64 << 20 });
}

const pick = (a, n) => (a.length <= n ? a : Array.from({ length: n }, (_, i) => a[Math.floor((i * a.length) / n)]));
const ser = (v) => JSON.stringify(v, (k, x) => (x instanceof Map ? { map: [...x] } : x instanceof Set ? { set: [...x] } : typeof x === 'function' ? undefined : x));
const WORDS = ['물', '막힘', '상자', '구리', '나무', '쓰러', '피할 곳', '밭', '철광석', '구리 주괴', '작업대', '먹', '동굴인', '버섯', '주석', '횃불', '광석', '화로', '솥', '슬라임', '보스', '지시', '계획', '호스트', '기지',
  '도끼', '곡괭이', '씨앗', '당근', '고기', '광산', '어디', '왜', '누구', '아까', '고장', '수리', '모루', '용광로', '납', '금', '석탄', '횃불 만들', '칼', '갑옷', '투구', '방패', '불', '물고기', '낚시'];

// design v1 9.1 Q(a)-(g) from the files' context (the same queries for both stores)
export function querySet(ctx, game) {
  const st = ctx.store, rows = st.rows(), qs = [], mem = st.mem() || {};
  const xy = (a) => { const o = []; for (let i = 0; Array.isArray(a) && i + 1 < a.length; i += 2) o.push(`${a[i]},${a[i + 1]}`); return o; };
  const tiles = [...new Set([...rows.filter((r) => r.tile).map((r) => r.tile.join(',')), ...xy(mem.stationXY), ...xy(mem.oreXY), ...xy(mem.chestXY), ...xy(mem.potXY)])];
  const areas = [...new Set(rows.map((r) => r.area).filter(Boolean))].slice(0, 3).map((a) => `area:${a}`);
  const places = ['here', 'base', 'core', ...areas, ...pick(tiles, 10).map((t) => `tile:${t}`)];
  for (const p of places) for (const radius of [undefined, 8]) qs.push(radius ? { q: 'near', place: p, radius } : { q: 'near', place: p });
  for (const k of st.keys()) qs.push({ q: 'about', target: k });
  for (const k of [...new Set([...(mem.stationId || []), ...(mem.potId || []), ...(mem.oreId || []), ...(mem.chestId || [])])]) qs.push({ q: 'about', target: `o:${k}` });
  for (const k of [...st.runKeys()]) { qs.push({ q: 'goal', key: `g:${k}` }); qs.push({ q: 'goal', key: `g:${k}`, n: 30 }); }
  for (const a of [[0, 5], [5, 30], [30, 120], [120, 600], [0, 100000]]) { qs.push({ q: 'when', ago_min: [a[1], a[0]] }); for (const kind of ['down', 'chat', 'goal_end']) qs.push({ q: 'when', ago_min: [a[1], a[0]], kind }); }
  for (const r of pick(rows, 200)) qs.push({ q: 'follow', id: `e:${r.id}` });
  for (const u of pick([...st.runs()].map((x) => x.run).filter(Boolean), 20)) qs.push({ q: 'follow', id: `r:${u}` });
  if (game && ctx.view) {
    const open = pick([...ctx.view.open].filter((k) => k.startsWith('o:')).sort(), 50);
    for (const k of open) for (const op of ['how', 'uses', 'station', 'find']) qs.push({ q: 'game', op, target: op === 'find' ? (game.nodes[k]?.ko || game.nodes[k]?.name || k) : k });
    qs.push({ q: 'game', op: 'rule' });
  }
  for (const w of WORDS) qs.push({ q: 'find', text: w });
  return qs;
}

export function loggedQueries(files) {
  const logged = new Map();
  for (const f of files) {
    let text = ''; try { text = fs.readFileSync(f, 'utf8'); } catch { continue; }
    for (const l of text.split('\n')) {
      let r; try { r = JSON.parse(l); } catch { continue; }
      // (a round of front.jsonl: queries, one left out for room as {q: the query, sent: false}; of recall.jsonl: request)
      const qs = [...(Array.isArray(r.queries) ? r.queries : []), ...(r.rounds || []).flatMap((x) => [...[].concat(x.request || []), ...(Array.isArray(x.queries) ? x.queries.map((y) => (y?.sent === false ? y.q : y)) : [])])].filter((q) => q && typeof q === 'object' && q.q);
      const k = `${r.world}/${r.member}`;
      if (!logged.has(k)) logged.set(k, []);
      for (const q of qs) { const s = JSON.stringify(q); if (!logged.get(k).some((x) => JSON.stringify(x) === s)) logged.get(k).push(q); }
    }
  }
  return logged;
}

// the store contract (design-v3 3.2 "같음"), each part as text
function contract(s) {
  const out = {};
  out.meta = ser(s.meta());
  const rows = s.rows();
  out.rows = ser(rows);
  const plays = rows.map((r) => r.play), ts = rows.map((r) => r.t).filter((t) => t > 0);
  const mid = (a) => (a.length ? [...a].sort((x, y) => x - y)[a.length >> 1] : 0);
  out.rowsFiltered = ser([s.rows({ kinds: ['down', 'fight'] }), s.rows({ playFrom: mid(plays) }), s.rows({ playTo: mid(plays) }), s.rows({ utcFrom: mid(ts), utcTo: Math.max(0, ...ts) }), s.rows({ kinds: ['chat'], playFrom: 0 })].map((l) => l.map((r) => r.id)));
  const ob = s.observationRows();
  const asRec = (x) => ({ id: +x.id, kind: x.kind, sess: x.sess || '', play: +x.play || 0, t: +x.t || 0, run: x.run || null, d: x.d });
  out.observationRows = ser({ rows: ob.rows === rows, excluded: ob.excluded.map(asRec) });
  out.row = ser(pick(rows, 50).map((r) => s.row(r.id) === r));
  out.keys = ser(s.keys().map((k) => [k, s.has(k), s.count(k), s.byKey(k).map((r) => r.id)]));
  out.keysPrefix = ser(['o:', 'n:', 'p:', 'area:'].map((p) => s.keys(p)));
  const idx = s.index;
  out.named = ser([...idx.byNamed.keys()].map((k) => [k, s.named(k).map((r) => r.id)]));
  out.selfNamed = ser([...idx.bySelfNamed.keys()].map((k) => [k, s.selfNamed(k).map((r) => r.id)]));
  out.plans = ser([...s.planKeys()].map((k) => [k, s.plans(k).map((r) => r.id)]));
  out.byRun = ser([...idx.byRun.keys()].map((k) => [k, s.byRun(k).map((r) => r.id)]));
  out.runs = ser([...s.runs()]);
  out.run = ser([...idx.runs.keys()].map((k) => s.run(k)));
  out.runsByKey = ser([...s.runKeys()].map((k) => [k, s.runsByKey(k).map((u) => u.run)]));
  out.place = ser(rows.map((r) => [r.id, s.place(r), s.area(r)]));
  out.objKey = ser(['CopperBar', 'Wood', '구리 주괴', '', 'Nothing'].map((n) => s.objKey(n)));
  const k = s.known();
  const sortMapEntries = (m) => (m ? [...m].sort((a, b) => (String(a[0]) < String(b[0]) ? -1 : String(a[0]) > String(b[0]) ? 1 : 0)) : null);
  const sortViewPatterns = (pm) => (pm ? [...pm].sort((a, b) => (a[0] < b[0] ? -1 : a[0] > b[0] ? 1 : 0)).map(([kk, ss]) => [kk, [...ss].sort()]) : null);
  const sortViewVariants = (vm) => (vm ? [...vm].sort((a, b) => (a[0] < b[0] ? -1 : a[0] > b[0] ? 1 : 0)).map(([kk, mm]) => [kk, [...mm].sort((a, b) => a[0] - b[0])]) : null);
  out.known = ser({
    seen: k.seen ? [...k.seen].sort((a, b) => a[0] - b[0]) : null,
    held: k.held ? [...k.held].sort((a, b) => a[0] - b[0]) : null,
    fought: k.fought ? [...k.fought].sort((a, b) => a[0] - b[0]) : null,
    patterns: sortMapEntries(k.patterns),
    variants: sortMapEntries(k.variants),
    tiles: [...new Set((k.input?.tiles || []).map(String))].sort(),
    drops: (k.input?.dropSrc || []).map((x, i) => `${x}:${k.input.dropItem[i]}`).sort(),
    open: k.view ? [...k.view.open].sort() : null,
    stations: k.view ? [...k.view.stations].sort() : null,
    seenView: k.view ? [...k.view.seen].sort() : null,
    foughtView: k.view?.fought ? [...k.view.fought].sort() : null,
    patternsView: sortViewPatterns(k.view?.patterns),
    variantsView: sortViewVariants(k.view?.variants),
    viewNote: k.viewNote,
  });
  // the points the queries read (near leaves out fromPotMemory, placedNote takes the nearest): memory.json's known pots that are
  // also a remembered station (one thing in both lists) is one point — the database keeps a pot as a station, one per tile
  // and kind. A pot in potId alone stays marked and differs (G3 'pot only': none in the real data).
  out.memPoints = ser(s.memPoints().filter((p, i, all) => !p.fromPotMemory || !all.some((q) => !q.fromPotMemory && q.kind === p.kind && q.id === p.id && q.x === p.x && q.y === p.y)));
  out.meals = ser(s.meals());
  out.base = ser(s.base());
  // B11 (design 2.1-2.3): spatial field by field (the file's array index i is not part of the contract; the cells sorted),
  // heard as the lines (h whole, n, play), lastT, the notices (extra)
  const sp = s.spatial();
  const strip = (l) => (l || []).map(({ i, ...p }) => p);
  if (sp) for (const k of ['stations', 'ores', 'chests', 'farm', 'water', 'exits', 'avoid', 'finds', 'noDamage']) out[`spatial.${k}`] = ser(strip(sp[k]));
  if (sp) { out['spatial.cells'] = ser({ seen: [...sp.seen].sort() }); out['spatial.findsKept'] = ser(sp.findsKept); }
  let hd = s.heard();
  if (hd && !hd.lines.length && !hd.extraCount) hd = null;   // nothing heard: as no file (heardOf gives null for both)
  const hl = (l) => ser(l.map(({ h, n, play }) => { const { _named, ...x } = h; return { h: x, n, play }; }));
  out.heard = hd ? `${hl(hd.lines)}\nlastT ${hd.lastT} extraCount>0 ${hd.extraCount > 0}` : 'null';
  out['heard.extra'] = hd ? hl(hd.extra()) : 'null';
  return out;
}

// select-retrieve's fact lines (review 중요-2: not a sample of 6): every host instruction in the record, and a made-up one
// naming each kind the character holds or held (all of them) and up to RETRIEVE_SEEN of the kinds it only saw — what the
// view's seen and held sets decide ("만드는 법은 아직 모름" / "만드는 레시피 없음(게임 자료)", a creature's facts) shows here
const RETRIEVE_SEEN = 60;
export function retrieveTexts(fileCtx, game) {
  const rows = fileCtx.store.rows(), k = fileCtx.store.known();
  const name = (id) => game.nodes[`o:${id}`]?.ko || game.nodes[`o:${id}`]?.name;
  const texts = rows.filter((r) => r.kind === 'order' && r.text).map((r) => r.text);
  for (const id of [...(k.held?.keys() || []), ...pick([...(k.seen?.keys() || [])].filter((i) => !k.held?.has(i)), RETRIEVE_SEEN)]) if (name(id)) texts.push(`${name(id)} 좀 가져와`);
  return [...new Set(texts)];
}
function retrieveOne(ctx, game, table, text) {
  const nowSec = Math.max(0, ...ctx.store.rows().map((r) => r.t || 0)) + 5;
  const report = {
    wake: { trigger: 'host_said' },
    timeline: [],
    state: { work: { host_orders: [{ id: 1, text, ago_s: 30, state: '받음', active: true }] }, body: { me: { bag: {} } }, world: {} },
    recent: {},
  };
  const goalFacts = {
    v: 6,
    now: null,
    last: null,
    stopped: null,
    shown_fail_refs: [],
    plan_now: null,
    recent_first: null,
    last_decision: null,
    plan: [],
    latest_order_id: 1,
    orders: [{ id: 1, state: '받음', text, is_cmd: false, ago_s: 30, unix: Math.max(1, Math.round(nowSec - 30)), goal: null }],
  };
  try {
    const x = R.retrieve(report, { game, view: ctx.view, table, mem: ctx, nowSec, goalFacts });
    return {
      text: ser({ facts: x.facts, orderGraph: x.orderGraph, orderNotes: x.orderNotes, orderRecords: x.orderRecords, trees: x.trees }),
      nonEmpty: (x.facts?.length || 0) > 0 || (x.trees?.length || 0) > 0 || (x.orderGraph?.length || 0) > 0 || (x.orderNotes?.length || 0) > 0,
    };
  } catch (err) {
    return { text: `throw ${err.message}`, nonEmpty: false };
  }
}

// One world: the members' contexts on both stores, compared. -> {members, total, same, diffs: [{tag, kind, line, file, db}], relDiff, info}
// joinEnd (review 사소-1): also the bridge's default (lastJoinOrders on: the join-end records are rows) — the store contract,
// the memory_index, the last-join hint (lastjoin.mjs) and every query again with the switch on
// ---------------------------------------------------------------- E7 (B11 design 4.1-4.3, design-v3 5.2-5.3): LINKS on
// What only the database keeps is taken out before the comparison: the people near (곁 · 이어짐 · 곁에서 한 일, and a person's
// last time, which counts them), when and in which attempt an exit's result came, when a tile was first seen.
const NEW_FAM = /^\[(곁|이어짐) · .*\]$|^\[곁에서 한 일/;
const dbOnly = (l) => (/^p:.*: 부탁받은 일 /.test(l) ? l.replace(/ · 곁에서 한 일 \d+/, '').replace(/ · 마지막 .*?(?= · |$)/, '') : l)
  .replace(/·곁에서 한 일/, '').replace(/(번 감), (?:때 모름|결과 난 때 \d+\/\d+ \d\d:\d\d(?:, r:\S+ 중)?)/, '$1')
  .replace(/본 적 있음\([^)]*\)/, '본 적 있음').replace(/(둘레 칸 가운데 본 [\d,]+)\([^)]*\)/, '$1');
export function stripNew(t) {
  const out = []; let drop = false;
  for (const l of String(t).split('\n').map(dbOnly)) { if (NEW_FAM.test(l)) { drop = true; continue; } if (drop && (l.startsWith('- ') || l === '  (기록 없음)')) continue; drop = false; out.push(l); }
  return out.join('\n');
}
// the allowed differences (B11 design 4.3, HEAD decision 3 + the H2 / H3 one): H1 a chest's contents from another instance on
// its tile, H4 find's latest-first exit order, H5 water's last seen, H6 the heard lines' hold / on boundary (live only), H7
// the last seen of ores, stations, chests and finds (the 30 s write period), P1 a pot only in potId, D4 a tie at a cap. A
// difference that is none of them is a defect. In a replayed world (E1 / E2) every kind is expected 0.
const AGO = /마지막으로 본 때(\(가장 오래된 것\))? [^)·,]+/g;
// heardOk(id) (B11 review 중요-1, HEAD 2026-11-24): whether a heard line may be on one side only — said in a gap of the member's
// own hold / on / off notices (memderive heardNearHold). Without it no line may (every such difference a defect).
export function classifyLinks(a, b, heardOk = () => false) {
  const la = String(a).split('\n'), lb = String(b).split('\n');
  const heardFam = (L) => { const s = new Set(); let on = false; L.forEach((l, i) => { if (/^\[(들은 말|채팅창 알림) · /.test(l)) on = true; else if (!l.startsWith('- ')) on = false; if (on) s.add(i); }); return s; };
  if (la.length !== lb.length) {
    // H6: only heard section entries more or fewer (their headers' counts aside), each such line one the member's time line
    // has in a gap
    const ha = heardFam(la), hb = heardFam(lb);
    const fa = la.filter((_, i) => !ha.has(i)), fb = lb.filter((_, i) => !hb.has(i));
    if (fa.join('\n') !== fb.join('\n')) return 'defect';
    const ea = la.filter((l, i) => ha.has(i) && l.startsWith('- ')), eb = lb.filter((l, i) => hb.has(i) && l.startsWith('- '));
    const only = [...ea.filter((l) => !eb.includes(l)), ...eb.filter((l) => !ea.includes(l))];
    return only.length && only.every((l) => { const m = /^- \[h:([^\]]+)\]/.exec(l); return m && heardOk(m[1]); }) ? 'H6 heard boundary' : 'defect';
  }
  const kinds = new Set();
  for (let i = 0; i < la.length; i++) {
    const x = la[i], y = lb[i];
    if (x === y) continue;
    if (y.replace(' (같은 상자인지 미확인)', '') === x) { kinds.add('H1 chest unconfirmed'); continue; }
    if (x.replace(AGO, '마지막으로 본 때 T') === y.replace(AGO, '마지막으로 본 때 T')) { kinds.add(/물가/.test(x) ? 'H5 water seen' : 'H7 last seen'); continue; }
    if (/기억한 제작대/.test(x + y)) { kinds.add('P1 pot only'); continue; }
    return 'defect';
  }
  return kinds.size === 1 ? [...kinds][0] : kinds.size ? [...kinds].sort().join('+') : 'defect';
}
// the rare-find queries (design 4.2)
export const FIND_QUERIES = [{ q: 'near' }, { q: 'near', show: ['find'] }, { q: 'near', place: 'tile:45,-35', radius: 8 }, { q: 'near', place: 'core', radius: 64, show: ['find'] },
  { q: 'about', target: 'o:5501' }, { q: 'about', target: 'o:2203' }, { q: 'about', target: 'o:5606' }, { q: 'about', target: 'o:5616' },
  { q: 'find', text: '거대 버섯' }, { q: 'find', text: '버섯' }, { q: 'find', text: '금광석' }, { q: 'find', text: '호박' }, { q: 'find', text: '막힌 길' }, { q: 'find', text: '막다른' }];
export function compareWorld({ root, world, dbFile, game, logged = new Map(), log = () => {}, joinEnd = true, links = false }) {
  const saved = { ...LINKS };
  LINKS.spatial = LINKS.text = LINKS.heard = false;
  const table = R.loadTable();
  const res = { members: [], total: 0, same: 0, diffs: [], relDiff: 0, byPart: {} };
  try {
    const members = fs.readdirSync(path.join(root, world)).filter((m) => fs.existsSync(path.join(root, world, m, 'events.jsonl'))).sort();
    for (const member of members) {
      const tag0 = `${world.slice(0, 8)}/${member}`;
      const opener = createMemoryOpener(null);
      let tile = null;
      { const c0 = opener({ root, world, member, game, tile: null, recvAt: 1 }); const r = [...c0.store.rows()].reverse().find((x) => x.tile); tile = r ? r.tile : null; }
      const fileCtx = createMemoryOpener(null)({ root, world, member, game, tile, recvAt: 1 });
      const r = readDb({ file: dbFile, world, member, game });
      if (!r.ok) { res.diffs.push({ tag: `${tag0} read`, kind: 'read', line: `${r.why} ${r.detail || ''}` }); res.total++; continue; }
      const dbCtx = withHealth(contextOf(new DbStore(r, fileCtx.store.state), { world, member, game, tile }, (c) => c, false));
      dbCtx.recvAt = 1;
      res.relDiff += r.cache.index.relDiff;
      if (r.cache.index.relDiff) log(`  ${tag0}: relations differ on ${r.cache.index.relDiff} row(s): ${ser(r.cache.index.relDiffs.slice(0, 2))}`);
      const cmp = (tag, part, a, b) => {
        if (part !== 'contract') { a = stripNew(a); b = stripNew(b); }
        res.total++; res.byPart[part] = (res.byPart[part] || 0) + 1;
        if (a === b) { res.same++; return; }
        const la = String(a).split('\n'), lb = String(b).split('\n'), i = la.findIndex((l, k) => l !== lb[k]);
        res.diffs.push({ tag: `${tag0} ${tag}`, part, kind: classify(la, lb), line: i + 1, file: String(la[i]).slice(0, 300), db: String(lb[i]).slice(0, 300) });
      };
      const cf = contract(fileCtx.store), cd = contract(dbCtx.store);
      for (const k of Object.keys(cf)) cmp(`contract ${k}`, 'contract', cf[k], cd[k]);
      // the known contract of a member without known.json: the view note only (C5, design v1 D6)
      const knownC5 = (tag, fk, a, b) => { const kd = res.diffs.find((d) => d.tag === `${tag0} ${tag}`); if (kd && !fk.seen) { const f = JSON.parse(a), d = JSON.parse(b); if (ser({ ...f, seen: [], held: [], fought: [], patterns: [], variants: [], viewNote: '' }) === ser({ ...d, viewNote: '' }) && d.viewNote === '공개 지식 기록 없음') kd.kind = 'C5 viewNote'; } };
      knownC5('contract known', fileCtx.store.known(), cf.known, cd.known);
      cmp('memory_index', 'index', memoryIndex(fileCtx), memoryIndex(dbCtx));
      const qs = [...querySet(fileCtx, game), ...(logged.get(`${world}/${member}`) || [])];
      const run = (c, q) => { try { const x = runQuery(c, q); return `${x.hits}|${x.err || ''}\n${x.text}`; } catch (e) { return `throw ${e.message}`; } };
      for (const q of qs) cmp(JSON.stringify(q), 'query', run(fileCtx, q), run(dbCtx, q));
      for (let i = 0; i < qs.length; i += 3) {
        const chunk = qs.slice(i, i + 3);
        const rq = (c) => { const x = runQueries(c, chunk); return `${x.text}\n${ser(x.log.map(({ chars, ...o }) => o))}`; };
        cmp(`batch@${i}`, 'batch', rq(fileCtx), rq(dbCtx));
        const pre = (c) => runQueries(c, freezeQueries(chunk, { tile: c.tile, play: c.play })).text;
        cmp(`batch@${i} prefetch`, 'prefetch', pre(fileCtx), pre(dbCtx));
      }
      const rts = retrieveTexts(fileCtx, game);
      let retrieveNonEmpty = 0;
      for (const t of rts) {
        const rf = retrieveOne(fileCtx, game, table, t), rd = retrieveOne(dbCtx, game, table, t);
        if (rf.nonEmpty && rd.nonEmpty) retrieveNonEmpty++;
        cmp(`retrieve "${t}"`, 'retrieve', rf.text, rd.text);
      }
      if (rts.length > 0 && retrieveNonEmpty === 0) cmp('retrieve non-empty', 'retrieve', 'non-empty', 'all-empty');
      // the join-end switch on (the bridge's default)
      let jeRows = 0;
      if (joinEnd) {
        const fj = createMemoryOpener(null)({ root, world, member, game, tile, recvAt: 1, joinEnd: true });
        const rj = readDb({ file: dbFile, world, member, game, joinEnd: true });
        if (!rj.ok) cmp('joinEnd read', 'joinEnd', 'ok', rj.why);
        else {
          const dj = withHealth(contextOf(new DbStore(rj, fj.store.state), { world, member, game, tile }, (c) => c, false));
          jeRows = dj.store.rows().length;
          const a = contract(fj.store), b = contract(dj.store);
          for (const k of Object.keys(a)) cmp(`joinEnd contract ${k}`, 'joinEnd', a[k], b[k]);
          knownC5('joinEnd contract known', fj.store.known(), a.known, b.known);
          cmp('joinEnd memory_index', 'joinEnd', memoryIndex(fj), memoryIndex(dj));
          const lj = (c) => { const ev = c.store.rows(), t = Math.max(0, ...ev.map((x) => x.t || 0)); return ser(lastJoinHint({ ev, report: { wake: { trigger: 'goal_done' }, timeline: [], state: { work: {}, body: {}, world: {} }, recent: {} }, nowSec: t + 60, maxGapHours: 72, hostName: c.store.meta().hostName })); };
          cmp('joinEnd last-join hint', 'joinEnd', lj(fj), lj(dj));
          for (const q of qs) cmp(`joinEnd ${JSON.stringify(q)}`, 'joinEnd', run(fj, q), run(dj, q));
        }
      }
      // ---- E7: the same database with the LINKS sections on (both join-end settings), the DbStore's heard lines too
      if (links) {
        LINKS.spatial = LINKS.text = LINKS.heard = true;
        try {
          for (const je of [false, true]) {
            const fl = createMemoryOpener(null)({ root, world, member, game, tile, recvAt: 1, joinEnd: je });
            const rl = readDb({ file: dbFile, world, member, game, joinEnd: je });
            if (!rl.ok) { cmp(`links je=${je} read`, 'links', 'ok', rl.why); continue; }
            if (rl.preLine) cmp(`links je=${je} pre_line`, 'links', 0, rl.preLine);
            const dl = withHealth(contextOf(new DbStore(rl, fl.store.state), { world, member, game, tile }, (c) => c, true));
            dl.recvAt = 1;
            // H6 only for a line said in a gap of this member's time line (review 중요-1)
            const tOf = new Map();
            for (const s of [fl.store, dl.store]) { const hh = s.heard(); for (const l of [...(hh?.lines || []), ...(hh ? hh.extra() : [])]) tOf.set(l.h.id, l.h.t); }
            const nots = fl.store.heard()?.notices?.() || [];
            const heardOk = (id) => tOf.has(id) && heardNearHold(nots, member, tOf.get(id), fl.store);
            const cmpL = (tag, a, b) => {
              res.total++; res.byPart.links = (res.byPart.links || 0) + 1;
              // design 2.4 grep: no old line (the file path's) is a 곁 / 이어짐 header — taking the new families out never touches an old line
              if (String(a).split('\n').some((l) => /^\[(곁|이어짐) · .*\]$/.test(l))) { res.diffs.push({ tag: `${tag0} links je=${je} ${tag}`, part: 'links', kind: 'defect', line: 0, file: 'a 곁 / 이어짐 header in the file path', db: '' }); return; }
              a = stripNew(a);
              const bb = stripNew(b);
              if (a === bb) { res.same++; return; }
              const la = String(a).split('\n'), lb = bb.split('\n'), i = la.findIndex((l, k) => l !== lb[k]);
              const kl = classifyLinks(a, bb, heardOk);
              res.diffs.push({ tag: `${tag0} links je=${je} ${tag}`, part: 'links', kind: kl === 'defect' ? classify(la, lb) : kl, line: i + 1, file: String(la[i]).slice(0, 300), db: String(lb[i]).slice(0, 300) });
            };
            cmpL('memory_index', memoryIndex(fl), memoryIndex(dl));
            const ql = [...qs, ...FIND_QUERIES];
            for (const q of ql) cmpL(JSON.stringify(q), run(fl, q), run(dl, q));
            if (je) continue;
            for (let i = 0; i < ql.length; i += 3) {
              const chunk = ql.slice(i, i + 3);
              // (the log's chars count the new families too: left out of this comparison, design-v3 5.2-4)
              const rq = (c) => { const x = runQueries(c, chunk); return `${x.text}\n${ser(x.log.map(({ chars, ...o }) => o))}`; };
              cmpL(`batch@${i}`, rq(fl), rq(dl));
              const pre = (c) => runQueries(c, freezeQueries(chunk, { tile: c.tile, play: c.play })).text;
              cmpL(`batch@${i} prefetch`, pre(fl), pre(dl));
            }
            for (const t of rts) cmpL(`retrieve "${t}"`, retrieveOne(fl, game, table, t).text, retrieveOne(dl, game, table, t).text);
            // the heard contract with the switches as the bridge has them (heardOf's list: the same rows, order, play)
            const hs = (c) => (c.heard ? ser(c.heard.list.map((x) => ({ id: x.h.id, play: x.play, toMe: x.toMe, n: x.n }))) + `\nextra ${c.heard.extra().length}` : 'null');
            cmpL('heardOf', hs(fl), hs(dl));
            // B13 live G4: the shadow comparison itself on the next decision of the same bridge — every query above ran on this
            // member's FileStore and its per-file caches (travel-memory.json's exit records: a query that marked them made the
            // live G4 see an exit differ for 5 min). A replayed world: no difference of any kind, H6 / H8 none either
            const f2 = createMemoryOpener(null)({ root, world, member, game, tile, recvAt: 1, joinEnd: je }), r2 = readDb({ file: dbFile, world, member, game, joinEnd: je });
            if (r2.ok) { const G = g4(f2.store, new DbStore(r2, f2.store.state)); cmpL('G4 next decision', ser({ mismatch: 0, kinds: {}, first: null }), ser({ mismatch: G.mismatch, kinds: G.kinds, first: G.first ?? null })); }
          }
        } finally { LINKS.spatial = LINKS.text = LINKS.heard = false; }
      }
      res.members.push({ member, rows: fileCtx.store.rows().length, dbRows: dbCtx.store.rows().length, joinEndRows: jeRows, queries: qs.length, retrieve: rts.length, grants: r.cache.grants.n, unmapped: r.cache.grants.unmapped.size, points: r.points.length });
      log(`  ${tag0}: rows ${fileCtx.store.rows().length}/${dbCtx.store.rows().length} (join-end on ${jeRows}), ${qs.length} queries, ${rts.length} retrieve, grants ${r.cache.grants.n} (unmapped ${r.cache.grants.unmapped.size}), points ${r.points.length}`);
    }
  } finally { Object.assign(LINKS, saved); }
  return res;
}

// a difference's kind (design v2 4.4 C1-C5; anything else is a defect)
function classify(la, lb) {
  const d = la.map((l, i) => [l, lb[i]]).filter(([a, b]) => a !== b);
  if (la.length === lb.length && d.every(([a, b]) => /공개 지식 기록 없음|known\.json 없음|known\.json을 못 읽어/.test(`${a}${b}`) && a.replace(/ \/ (known\.json[^/]*|공개 지식 기록 없음)$/, '') === b.replace(/ \/ (known\.json[^/]*|공개 지식 기록 없음)$/, ''))) return 'C5 viewNote';
  return 'defect';
}

export function summary(res) {
  const kinds = {};
  for (const d of res.diffs) kinds[d.kind] = (kinds[d.kind] || 0) + 1;
  return { total: res.total, same: res.same, different: res.diffs.length, kinds, relDiff: res.relDiff, byPart: res.byPart };
}

// The made-up world of E1 (memdb-equal.test.mjs header) — also the wiring test's (memsql-read.test.mjs)
// clean: without the id of the first session written again in the second (a hole by design v1 4.4 ②) — the wiring test
export function makeWorld(root, world, game, { clean = false } = {}) {
  const id = (n) => +game.byName.get(n).slice(2);
  const W = path.join(root, world);
  const line = (o) => JSON.stringify({ world, char: o.char || 'claude', src: 'game', run: null, ents: [], ...o });
  const T0 = 1795300000;
  const c = (o = {}) => ({ hp: 100, tlv: 1, wlv: 1, alv: 0, wpn: 'CopperSword', tool: 'WoodMiningPick', ...o });
  const s1 = [
    { id: 1, sess: 's1', t: T0, play: 0, kind: 'session_start', d: { goal_runs: 0, play: 0, repaired: '' } },
    { id: 2, sess: 's1', t: T0 + 10, play: 10, kind: 'goal_start', run: 's1.1', ents: ['item:CopperOre', 'cell:0,0', 'area:Slime'], d: { key: 'gather:CopperOre', count: 5, source: 'llm', tile: [3, 9], with: ['Gemini(AI)', 'Luminous(호스트)'], c: c({ cell: '0,0', area: 'Slime' }) } },
    { id: 3, sess: 's1', t: T0 + 20, play: 20, kind: 'fight', run: 's1.1', ents: ['enemy:Slime', 'cell:1,0', 'area:Slime'], d: { secs: 5, enemies: { Slime: 2 }, with: ['Luminous(호스트)', 'Gemini(AI)'], downs: 0, damage: 12, end_hp: 80, max_hp: 100, c: c() } },
    { id: 4, sess: 's1', t: T0 + 30, play: 30, kind: 'down', run: 's1.1', ents: ['enemy:Caveling', 'cell:-5,7', 'down:s1.4'], d: { with: ['Gemini(AI)'], cause: 'Caveling의 공격 (-70.5,120.5)', enemies: ['Caveling'], by: [{ kind: 'enemy', name: 'Caveling', dmg: 30, n: 2, src: 'melee' }], goal: 'gather CopperOre', doing: 'mine', last: 'goto', c: c({ hp: 0 }) } },
    { id: 5, sess: 's1', t: T0 + 110, play: 110, kind: 'goal_end', run: 's1.1', ents: ['item:CopperOre'], d: { run: 's1.1', key: 'gather:CopperOre', item: 'CopperOre', outcome: 'done', cls: 'ok', got: 5, count: 5, secs: 100, downs: 1, down_by: ['Caveling'], area: 'Slime', source: 'llm', c0: c({ cell: '0,0' }), c1: { hp: -1, tlv: -1 }, tile: [3, 4], play0: 10, play1: 110, t0: T0 + 10, t1: T0 + 110 } },
    { id: 6, sess: 's1', t: T0 + 120, play: 120, kind: 'chat', ents: ['player:Luminous', 'cell:0,1'], d: { from: 'Luminous', role: 'host', text: '@Claude 구리 주괴 좀 만들어 줘, 철광석이랑 나무도', to: ['claude'], all: false, trigger: 'host_said', host: 'Luminous', about: [`o:${id('CopperBar')}`, 'n:CopperBar', 'area:슬라임', 'p:Gemini', 'n:구리 주괴', 'o:99999', 'area:Nowhere', 'p:Luminous', 'x:what', 7, ''] } },
    { id: 7, sess: 's1', t: T0 + 121, play: 121, kind: 'order', ents: ['player:Luminous'], d: { id: 3, text: '철광석 찾아봐', was: '', now: '열림', why: '', host: 'Luminous', about: [`o:${id('IronOre')}`, 'area:Desert'] } },
    { id: 8, sess: 's1', t: T0 + 125, play: 125, kind: 'plan_result', ents: ['cell:0,1', 'area:Slime'], d: { result: 'accepted', decision: 'set', goal: 'gather Wood 4 → craft WoodMiningPick 1 → goto tile:5,5 → Store CopperBar', why: '나무로 곡괭이를 만들고 구리 주괴는 나중에', say: '횃불도 만들게', reason: '', about: ['n:Wood', 'area:Slime'] } },
    { id: 9, sess: 's1', t: T0 + 130, play: 130, kind: 'problem', d: { text: '횃불이 없어 어두워', say: '나무 곡괭이 먼저' } },
    { id: 10, sess: 's1', t: T0 + 140, play: 140, kind: 'eat', ents: ['cell:0,0'], d: { item: 'Mushroom', n: 1, add: 5, hunger: 50, var: 0, tile: [2, 2], with: ['Luminous(호스트)'] } },
    { id: 11, sess: 's1', t: T0 + 150, play: 150, kind: 'eat', d: { item: 'Mushroom', n: 2, add: 5, hunger: 60, var: 1 } },
    { id: 12, sess: 's1', t: T0 + 400, play: 400, kind: 'eat', d: { foods: [{ item: 'GiantMushroom', n: 2, add: 9 }, { bad: 1 }], play0: 380, secs: 20, hunger: 70 } },
    { id: 13, sess: 's1', t: T0 + 410, play: 410, kind: 'goal_start', run: 's1.2', ents: ['item:TinOre'], d: { key: 'gather:TinOre', count: 3, source: 'host', tile: [130, 131], with: [] } },
    { id: 14, sess: 's1', t: T0 + 420, play: 420, kind: 'item_first', run: 's1.2', d: { item: 'TinOre' } },
    { id: 15, sess: 's1', t: T0 + 425, play: 425, kind: 'goal_continue', run: 's1.2', ents: ['cell:8,8'], d: { key: 'gather:TinOre', count: 4 } },
    { id: 16, sess: 's1', t: T0 + 430, play: 430, kind: 'avoid_set', d: { at: 'tile:20,20', r: 6, why: '브루트', set: T0 + 430, tile: [20, 20], me: [18, 19], with: [], zones: 1 } },
    { id: 17, sess: 's1', t: T0 + 440, play: 440, kind: 'avoid_clear', d: { at: 'core', held_s: 30, r: 4, why: '', was: { r: 4, why: '코어' }, zones: 0 } },
    { id: 18, sess: 's1', t: T0 + 450, play: 450, kind: 'base_set', ents: ['player:Luminous'], d: { by: 'host', host: 'Luminous', which: 'main', with: ['Gemini(AI)'], tile: [1, 1] } },
    { id: 19, sess: 's1', t: T0 + 460, play: 460, kind: 'area_enter', ents: ['area:Desert', 'cell:10,10'], d: { first: true, with: [] } },
    { id: 20, sess: 's1', t: T0 + 470, play: 470, kind: 'boss_seen', run: 's1.2', ents: ['enemy:Slime', 'boss:ab12cd34.1:77:2', 'cell:8,8'], d: { boss: 'Slime', first: true, hp: 90, max: 100, tile: [140, 141], me: [135, 140], foe: 'ab12cd34.1:77:2', with: ['Luminous(호스트)'] } },
    // (settled later than it was seen: d.at puts it before the boss_seen above)
    { id: 21, sess: 's1', t: T0 + 475, play: 475, kind: 'fight', ents: ['label', 'enemy:Slime', 'cell:x,1', 'cell:2'], d: { secs: 1, enemies: { Slime: 1 }, with: [], downs: 0, at: { t: T0 + 465, play: 465 } } },
    { id: 22, sess: 's1', t: T0 + 480, play: 480, kind: 'order', ents: ['player:Luminous'], d: { id: 3, text: '철광석 찾아봐', was: '열림', now: '접속끝', trigger: 'session_end', note: '못 끝냄', ago_s: 300 } },
    { id: 23, sess: 's1', t: T0 + 481, play: 481, kind: 'session_end', d: { reason: 'leave', closed: 1, orders: [3], last_report: 9 } },
  ];
  const s2 = [
    { id: 24, sess: 's2', t: T0 + 3000, play: 481, kind: 'goal_end', run: 's1.2', ents: ['item:TinOre'], d: { run: 's1.2', key: 'gather:TinOre', item: 'TinOre', outcome: 'unknown', cause: '세션이 끝나 목표의 끝을 보지 못함', got: -1, count: 4, secs: 71, c0: c({ cell: '8,8' }), play0: 410, play1: 481 } },
    { id: 25, sess: 's2', t: T0 + 3000, play: 481, kind: 'session_start', d: { goal_runs: 2, play: 481, repaired: '' } },
    { id: 25, sess: 's2', t: T0 + 3001, play: 481, kind: 'chat', d: { from: 'Claude', role: 'me', text: 'again' } },
    'CUT', 'NAN',
    { id: 26, sess: 's2', t: T0 + 3010, play: 490, kind: 'down', d: { cause: '추락', enemies: [], c: c({ hp: 0, cell: '4,4' }) } },
    { id: 27, sess: 's2', t: T0 + 3020, play: 500, kind: 'chat', ents: ['cell:2,3'], d: { from: 'Claude', role: 'me', text: '철광석 봤어, 구리 모루 근처', to: [], about: ['n:IronOre'] } },
    { id: 28, sess: 's2', t: T0 + 3030, play: 510, kind: 'goal_start', run: 's2.1', ents: ['item:IronOre', 'area:Desert'], d: { key: 'gather:IronOre', count: 2, source: 'llm', to: 'Gemini' } },
    { id: 29, sess: 's2', t: T0 + 3100, play: 580, kind: 'goal_end', run: 's2.1', ents: ['item:IronOre', 'cell:11,10', 'area:Desert'], d: { run: 's2.1', key: 'gather:IronOre', item: 'IronOre', outcome: 'failed', cls: 'blocked', cause: '막다른 길', got: 1, count: 2, secs: 70, to: 'Gemini', c0: c(), c1: c({ hp: 50, tlv: 0, cell: 'b,a' }), play0: 510, play1: 580 } },
    { id: 30, sess: 's2', t: T0 + 3110, play: 590, kind: 'chat', ents: ['player:Luminous'], d: { from: 'Luminous', role: 'host', text: '거기 피해', to: ['claude', 'gemini'], all: true, host: 'Luminous', about: ['p:Gemini'] } },
    ...(clean ? [] : [{ id: 5, sess: 's2', t: T0 + 3120, play: 600, kind: 'fight', d: { secs: 2, enemies: { Caveling: 1 } } }]),
    { id: 31, sess: 's2', t: T0 + 3130, play: 610, kind: 'plan_result', d: { result: 'rejected', decision: 'set', goal: ['bad'], why: '', say: '' } },
    { id: 32, sess: 's2', t: 0, play: 620, kind: 'boss_kill', run: 's2.1', d: { boss: 'Slime', with: [] } },
  ];
  const text = (l) => l.map((o) => (o === 'CUT' ? '{"id":99,"sess":"s2","kind":"fi' : o === 'NAN' ? `{"id":98,"sess":"s2","t":${T0 + 3005},"play":485,"world":"${world}","char":"claude","kind":"fight","run":null,"ents":[],"src":"game","d":{"play":NaN}}` : line(o))).join('\n') + '\n';
  const dir = path.join(W, 'claude');
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, 'events-20261101-000000.jsonl'), text(s1));
  fs.writeFileSync(path.join(dir, 'events.jsonl'), text(s2));
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 700, next: 33 }));
  // known.json: 9602 (배급 식량, no recipe) held only, as AIKnowledge.Prefill writes it (review 중요-2)
  const expKnown = clean ? {} : {
    foughtId: [id('Caveling')],
    foughtAt: [T0 + 35],
    patterns: [`${id('Caveling')}:melee`],
    patternsAt: [T0 + 36],
    variants: [`${id('Caveling')}:0:102`],
    variantsAt: [T0 + 37],
  };
  fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ version: 1, seenId: [id('CopperOre'), id('Slime'), id('Caveling'), id('WoodenWorkBench'), id('CookingPot'), 6514, 5501, 2203, 5616], seenAt: [T0 + 10, T0 + 20, T0 + 30, T0 + 40, 0, T0 + 50, T0 + 30, T0 + 32, T0 + 34],
    heldId: [id('CopperOre'), id('Wood'), id('CopperBar'), 9602], heldAt: [T0 + 15, T0 + 60, T0 + 70, T0 + 75], tiles: ['DirtWall', 'CopperOreWall'], tilesAt: [T0 + 5, T0 + 6], dropSrc: [id('Slime')], dropItem: [id('Mushroom')], ...expKnown, updated: T0 + 90 }));
  fs.writeFileSync(path.join(dir, 'memory.json'), JSON.stringify({ version: 1,
    stationId: [id('WoodenWorkBench'), id('CopperAnvil'), id('CookingPot')], stationXY: [3, 4, 5, 5, 6, 6], stationSeen: [T0 + 40, T0 + 45, T0 + 46], stationPlaced: [1, 0, 1],
    potId: [id('CookingPot')], potXY: [6, 6], potSeen: [T0 + 46],
    chestId: [id('InventoryChest'), id('InventoryChest')], chestXY: [1, 2, -3, -6], chestSeen: [T0 + 50, T0 + 51], chestPlaced: [1, 0], chestOpened: [T0 + 52, 0], chestSlots: [20, 17, 20, 20],
    chestItems: [0, id('CopperBar'), 12, 0, id('Wood'), 30, 1, id('Wood'), 0],
    oreId: [id('CopperOre'), id('CopperOre'), id('TinOre'), id('IronOre')], oreXY: [10, 10, 11, 10, -4, 8, 30, 30], oreTs: [1, 1, 2, 3], oreSeen: [T0 + 60, T0 + 61, T0 + 62, T0 + 63],
    waterXY: [7, 7, 7, 8, 8, 7], waterSeen: [T0 + 70, T0 + 71, T0 + 72],
    seen: [99, 99], visited: [88, 88], baseSet: true, baseXY: [1, 1],
    // B11 (design 4.2): four rare finds (two giant mushrooms 2x2 — one with a no-damage hit by its footprint —, a gold ore
    // boulder 1x1, the unnamed amber larva boulder), a no-damage record by no find (never shown)
    noDmgId: [5501, 5501], noDmgXY: [47, -35, 90, 90], noDmgSeen: [T0 + 95, T0 + 96],
    findId: [5501, 5501, 2203, 5606], findXY: [45, -35, 12, 30, 51, -28, -20, 14], findWH: [2, 2, 2, 2, 1, 1, 1, 1], findFirst: [T0 + 30, T0 + 31, T0 + 32, T0 + 33], findSeen: [T0 + 90, T0 + 31, T0 + 92, T0 + 93] }));
  // the world's shared field (the mod's AIFarmPlotBook): both stores read it from this file
  fs.writeFileSync(path.join(W, 'farm-plots.json'), JSON.stringify({ v: 1, plots: [[2, 3, T0 + 80]] }));
  // B11 (R5): a zone at a named place (no tile in its at: its tile only in this file); its newest event is the exp avoid_clear
  fs.writeFileSync(path.join(dir, 'avoid-zones.json'), JSON.stringify({ version: 1, zones: [{ at: 'tile:20,20', x: 20, y: 20, r: 6, why: '브루트', set: T0 + 430 }, { at: 'core', x: 0, y: 0, r: 3, why: '코어', set: T0 + 445 }] }));
  // B11 (HEAD: H2 / H3 / H4 removed): exits blocked, dead ends, one taken with no result yet, a key the bridge does not read
  fs.writeFileSync(path.join(dir, 'travel-memory.json'), JSON.stringify({ version: 5, xy: [0, 0, 0, 1, 1, 0], walk: [true, true, false], exitKeys: ['g:5,5:N', 'g:12,3:E', 'g:-4,9:W', 'g:30,31:S', 'g:7,-2:N', 'bad-key'], exitOutcomes: ['막다른 길(통로 끝 또는 막힘)', '고른 출구가 사라짐', '결과 확인 전에 기록이 끊김', '공간 3로 이어짐', '고른 쪽 끝이 막힘', 'x'],
    exitSteps: [3, 0, 0, 7, 2, 1], exitVisits: [1, 3, 1, 2, 4, 1], exitSeq: [1, 9, 12, 5, 11, 2] }));
  // gpt: a short record, no memory.json; grok: no known.json (C5)
  for (const [m, known] of [['gpt', true], ['grok', false]]) {
    const d = path.join(W, m); fs.mkdirSync(d, { recursive: true });
    fs.writeFileSync(path.join(d, 'events.jsonl'), text([
      { char: m, id: 1, sess: 'g1', t: T0 + 100, play: 0, kind: 'session_start', d: { play: 0 } },
      { char: m, id: 2, sess: 'g1', t: T0 + 200, play: 100, kind: 'chat', ents: ['player:Luminous', 'cell:1,1'], d: { from: 'Luminous', role: 'host', text: `@${m} 나무 좀`, to: [m], host: 'Luminous', about: ['n:Wood'] } },
      { char: m, id: 3, sess: 'g1', t: T0 + 210, play: 110, kind: 'fight', ents: ['enemy:Slime'], d: { secs: 3, enemies: { Slime: 1 }, with: ['Claude'] } },
    ]));
    if (known) fs.writeFileSync(path.join(d, 'known.json'), JSON.stringify({ version: 1, seenId: [id('Slime'), id('Wood')], seenAt: [T0 + 210, T0 + 200], heldId: [], heldAt: [], tiles: [], dropSrc: [], dropItem: [] }));
  }
  // B11 (design 2.2-c ②): grok's memory keeps the finds' arrays, none remembered now (gpt has no memory.json: ①)
  fs.writeFileSync(path.join(W, 'grok', 'memory.json'), JSON.stringify({ version: 1, findId: [], findXY: [], findWH: [], findFirst: [], findSeen: [] }));
  fs.writeFileSync(path.join(W, 'bases.json'), JSON.stringify({ version: 1, main: { x: 1, y: 1 }, outposts: [{ x: 40, y: 40 }] }));
  const chat = (o) => JSON.stringify({ v: 2, world, clock: '2026-11-01T10:00:00.000+09:00', to: [], to_names: [], to_all: false, tile: null, in_talk: false, ...o });
  fs.writeFileSync(path.join(W, 'chat.jsonl'), [
    chat({ id: 'c1.1', sess: 'c1', seq: 1, t: T0 + 120, play: 120, play_of: 'claude', plays: { claude: 120 }, from_id: 'host', from: 'Luminous', role: 'host', mention: true, in_talk: true, to: ['claude'], to_names: ['Claude'], text: '@Claude 구리 주괴 좀 만들어 줘, 철광석이랑 나무도', tile: [0, 1] }),
    chat({ id: 'c1.n1', sess: 'c1', seq: 0, t: T0 + 205, play: 105, play_of: 'gpt', plays: { claude: 205, gpt: 105 }, from_id: 'gpt', from: 'ChatGPT', role: 'member', text: '나무 캐러 감', tile: [1, 1] }),
    chat({ id: 'c1.n2', sess: 'c1', seq: 0, t: T0 + 2000, play: 481, play_of: 'claude', plays: { claude: 481, gpt: 300 }, from_id: 'host', from: 'Luminous', role: 'host', mention: false, text: '다들 어디 갔어' }),
    chat({ id: 'c1.n3', sess: 'c1', seq: 0, t: T0 + 2001, play: 481, play_of: 'claude', plays: { claude: 481 }, from_id: 'mod', from: 'AI', role: 'notice', notice_kind: 'status', source: 'x.cs:1', text: '[Claude] 쉬는 중' }),
    // B11 (design 2.3 시험): host @member / @all / no @, another member's say, its own say, notices of each kind (say, error,
    // command, game with its type, memsql), a line cut at 2000 letters, the same id twice, more game notices than the file keeps
    chat({ id: 'c2.1', sess: 'c2', seq: 1, t: T0 + 3015, play: 495, play_of: 'claude', plays: { claude: 495, gpt: 400 }, from_id: 'host', from: 'Luminous', role: 'host', mention: true, in_talk: true, to: ['claude'], to_names: ['Claude'], text: '@Claude 철광석 캐 와', tile: [2, 3] }),
    chat({ id: 'c2.2', sess: 'c2', seq: 2, t: T0 + 3016, play: 496, play_of: 'claude', plays: { claude: 496 }, from_id: 'host', from: 'Luminous', role: 'host', mention: true, in_talk: true, to: ['claude', 'gemini'], to_names: ['Claude', 'Gemini'], to_all: true, text: '@모두 기지로', tile: [2, 3] }),
    chat({ id: 'c2.n1', sess: 'c2', seq: 0, t: T0 + 3017, play: 497, play_of: 'claude', plays: { claude: 497 }, from_id: 'gemini', from: 'Gemini', role: 'member', text: '구리 모루 옆에 상자 있어', tile: [5, 5] }),
    chat({ id: 'c2.n2', sess: 'c2', seq: 0, t: T0 + 3018, play: 498, play_of: 'claude', plays: { claude: 498 }, from_id: 'claude', from: 'Claude', role: 'member', text: '알겠어' }),
    chat({ id: 'c2.n3', sess: 'c2', seq: 0, t: T0 + 3019, play: 499, play_of: 'claude', plays: { claude: 499 }, from_id: 'gemini', from: 'Gemini', role: 'notice', notice_kind: 'say', source: 'AIPlanner.cs:591', text: '[Gemini] 구리 모루 옆에 상자 있어' }),
    chat({ id: 'c2.n4', sess: 'c2', seq: 0, t: T0 + 3021, play: 501, play_of: 'claude', plays: { claude: 501 }, from_id: 'gemini', from: 'Gemini', role: 'notice', notice_kind: 'error', source: 'AIPlanner.cs:900', text: '[Gemini] 판단 서버 응답 없음(503)' }),
    chat({ id: 'c2.n5', sess: 'c2', seq: 0, t: T0 + 3022, play: 502, play_of: 'claude', plays: { claude: 502 }, from_id: 'mod', from: 'AI', role: 'notice', notice_kind: 'command', source: 'AIPlayerSpikeMod.cs:120', text: 'AI 참여: 켬' }),
    chat({ id: 'c2.n6', sess: 'c2', seq: 0, t: T0 + 3023, play: 503, play_of: 'claude', plays: { claude: 503 }, from_id: 'game', from: '게임', role: 'notice', notice_kind: 'game', source: 'ChatWindow.AddInfoText', game: { type: 'ItemPickedUp', fields: ['IronOre', '2'], rarity: 'Common' }, text: 'ItemPickedUp: IronOre | 2' }),
    chat({ id: 'c2.n7', sess: 'c2', seq: 0, t: T0 + 3024, play: 504, play_of: 'claude', plays: { claude: 504 }, from_id: 'mod', from: 'AI', role: 'notice', notice_kind: 'memsql', source: 'AIPlanner.cs:1641', text: '[기억] Claude: 기억 DB 읽기 돌아옴' }),
    chat({ id: 'c2.n8', sess: 'c2', seq: 0, t: T0 + 3025, play: 505, play_of: 'claude', plays: { claude: 505 }, from_id: 'host', from: 'Luminous', role: 'host', mention: false, text: '긴말'.repeat(1000) + '…(5자 생략)' }),
    chat({ id: 'c2.n8', sess: 'c2', seq: 0, t: T0 + 3026, play: 506, play_of: 'claude', plays: { claude: 506 }, from_id: 'host', from: 'Luminous', role: 'host', mention: false, text: '같은 id 두 번째' }),
    ...Array.from({ length: 2005 }, (_, i) => chat({ id: 'c3.n' + (i + 1), sess: 'c3', seq: 0, t: T0 + 3200 + i, play: 680 + i, play_of: 'claude', plays: { claude: 680 + i }, from_id: 'game', from: '게임', role: 'notice', notice_kind: 'game', source: 'ChatWindow.AddInfoText', game: { type: 'ItemPickedUp', fields: ['Wood', String(i)], rarity: 'Common' }, text: 'ItemPickedUp: Wood | ' + i })),
  ].join('\n') + '\n');
}

export { mkTemp as tmpDir } from '../../test-tmp.mjs';
