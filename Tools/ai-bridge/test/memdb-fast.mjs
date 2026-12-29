// memdb-fast.mjs — 기억DB 빠르게 (2026-11-26; work/2026-11/2026-11-26-기억DB-확장성-조사.md 4.1 eq.mjs, 5 권고 1): the database
// reads that read only what is new against the reads of before (b0846289, frozen in fixtures/dbfast/memstore-db-b0846289.mjs),
// the same read for read — every part readDb gives (points, pointTimes, goneAt, spatial, cellAt, changeAt, exits.at, heard,
// nearby, known, …) and, over the stores, the memory_index and queries.
// Four module instances: OLD / NEW keep their row caches from read to read as the bridge does (the old code's own read on is
// part of what it gives: its heard lines after a read on), OLDF / NEWF read afresh each time (caches dropped).
// Order: every list and Set in its order. Compared as sets of entries, with the reason (the code reads them by key only):
//   pointTimes  memsql-read.mjs g3 — db.get(k); its loop over the database's points counts and names the first difference
//               in the shadow / compare log line only
//   goneAt      memsql-read.mjs goneTime — gone.get(…)
//   changeAt    memsql-read.mjs g4 — changeAt.get(…)
//   nearby      memstore-db.mjs DbStore.nearby(run) — this.db.nearby.get(run)
import fs from 'node:fs';
import path from 'node:path';
import { DatabaseSync } from 'node:sqlite';

export const OLD_URL = new URL('./fixtures/dbfast/memstore-db-b0846289.mjs', import.meta.url).href;
export const NEW_URL = new URL('../memstore-db.mjs', import.meta.url).href;
export async function sides() {
  return { OLD: await import(OLD_URL), OLDF: await import(`${OLD_URL}?fresh`), NEW: await import(NEW_URL), NEWF: await import(`${NEW_URL}?fresh`) };
}

const byKey = (a, b) => { const x = String(a[0]), y = String(b[0]); return x < y ? -1 : x > y ? 1 : 0; };
const entries = (m) => (m ? [...m].sort(byKey) : m);
const noNamed = (k, v) => (k === '_named' ? undefined : v);
// one readDb result as text (the parts above; ms and the cache left out)
export function norm(r) {
  if (!r.ok) return JSON.stringify({ ok: false, why: r.why, detail: r.detail, boundary: r.boundary });
  const sp = r.spatial, h = r.heard;
  return JSON.stringify({
    boundary: r.boundary, newEvents: r.newEvents, rejected: r.rejected, rejectedShared: r.rejectedShared, lastCommitUtc: r.lastCommitUtc, since: r.since,
    known: r.known && {
      input: r.known.input && {
        seenId: r.known.input.seenId, seenAt: r.known.input.seenAt,
        heldId: r.known.input.heldId, heldAt: r.known.input.heldAt,
        tiles: r.known.input.tiles, dropSrc: r.known.input.dropSrc, dropItem: r.known.input.dropItem,
      },
      seen: [...r.known.seen], held: [...r.known.held], viewNote: r.known.viewNote,
    },
    points: r.points, pointTimes: entries(r.pointTimes), goneAt: entries(r.goneAt),
    spatial: sp && { ...Object.fromEntries(Object.entries(sp).map(([k, v]) => [k, v instanceof Set ? [...v].sort() : v])), exitAt: [...sp.exits.at], cellAt: entries(sp.cellAt), changeAt: entries(sp.changeAt) },
    heard: h && { lines: h.lines.map((l) => [l.h, l.n, l.play]), lastT: h.lastT, extraCount: h.extraCount, extra: h.extra().map((l) => [l.h, l.n, l.play]), notices: h.notices() },
    preLine: r.preLine, talkPending: r.talkPending, nearby: entries(r.nearby),
  }, noNamed);
}
const firstDiff = (a, b) => { let i = 0; while (i < a.length && a[i] === b[i]) i++; return `at ${i} of ${a.length}/${b.length}: …${a.slice(Math.max(0, i - 120), i + 120)}… / …${b.slice(Math.max(0, i - 120), i + 120)}…`; };

// One step: every member read by the four (same arguments). Returns [{member, same, fresh, why}] — same: OLD = NEW (the
// caches kept on both), fresh: OLDF = NEWF = NEW (afresh; NEW only when the old code's read on gives what a fresh read does).
export function compareStep(S, args, members) {
  const out = [];
  for (const member of members) {
    S.OLDF._dropCaches(); S.NEWF._dropCaches();
    const a = norm(S.OLD.readDb({ ...args, member })), b = norm(S.NEW.readDb({ ...args, member }));
    const af = norm(S.OLDF.readDb({ ...args, member })), bf = norm(S.NEWF.readDb({ ...args, member }));
    out.push({ member, same: a === b, fresh: af === bf, freshNew: af === b, len: a.length, why: a !== b ? firstDiff(a, b) : af !== bf ? firstDiff(af, bf) : '' });
  }
  return out;
}

// ---------------------------------------------------------------- growing a database as the writer would (AIMemApply's own SQL
// for the upserts), one batch at a time: committed_sequence + 1, its write_batches row, the rows, database_meta
export function writer(file) {
  const db = new DatabaseSync(file);
  db.exec('PRAGMA foreign_keys = OFF');
  let seq = 0, utc = 0, n = 0;
  const one = (sql, ...a) => db.prepare(sql).get(...a);
  const run = (sql, ...a) => db.prepare(sql).run(...a);
  const w = {
    db,
    get seq() { return seq; },
    batch(member, fn, kind = 'records') {
      db.exec('BEGIN');
      try {
        seq = Number(one('SELECT committed_sequence AS s FROM database_meta').s) + 1;
        utc = Math.max(utc + 1, Number(one('SELECT MAX(committed_utc) AS m FROM write_batches').m || 0) + 1);
        run(`INSERT INTO write_batches(batch_uuid, producer_epoch, source_seq, input_hash, committed_sequence, member_id, kind, records, status, committed_utc) VALUES(?, 'fast', ?, 'h', ?, ?, ?, 1, 'applied', ?)`,
          `fast-${seq}`, seq, seq, member, kind, utc);
        fn(w, seq, utc);
        run('UPDATE database_meta SET committed_sequence = ? WHERE id = 1', seq);
        db.exec('COMMIT');
      } catch (e) { db.exec('ROLLBACK'); throw e; }
      return seq;
    },
    entity(kind, scope, sid, name = null, stat = null) {
      run('INSERT OR IGNORE INTO entities(kind, scope, catalog_id, source_id, name, static_json, created_sequence) VALUES(?,?,\'\',?,?,?,?)', kind, scope, sid, name ?? sid, stat, seq);
      return Number(one('SELECT entity_id AS id FROM entities WHERE kind = ? AND scope = ? AND catalog_id = \'\' AND source_id = ?', kind, scope, sid).id);
    },
    kind(name, id = 0) { return w.entity('object_kind', 'game', name, null, id ? JSON.stringify({ object_id: id }) : null); },
    link(from, to) { run('INSERT OR IGNORE INTO entity_links(member_id, from_entity, relation, to_entity, committed_sequence) VALUES(\'\', ?, \'instance_of\', ?, ?)', from, to, seq); },
    event(member, kind, d = {}, { source = 'mem', t = utc, sess = null, sid = null, play = null } = {}) {
      return Number(run('INSERT INTO events(scope, member_id, session_id, source, source_event_id, kind, src, occurred_utc, known_utc, play, committed_sequence, payload_schema, payload_json) VALUES(\'member\',?,?,?,?,?,\'game\',?,?,?,?,\'fast/1\',?)',
        member, sess, source, sid, kind, t, t, play, seq, JSON.stringify(d)).lastInsertRowid);
    },
    role(ev, entity, role) { const o = Number(one('SELECT COALESCE(MAX(ord) + 1, 0) AS o FROM event_entities WHERE event_id = ?', ev).o); run('INSERT INTO event_entities(event_id, ord, entity_id, role) VALUES(?,?,?,?)', ev, o, entity, role); },
    obs(member, entity, aspect, ev, t, x, y, { via = 'live', slots = null, free = null, items = [], spanW = 1, spanH = 1, occ = null } = {}) {
      const id = Number(run('INSERT INTO observations(member_id, entity_id, aspect, evidence_event, observed_utc, complete, via, coord_sys, x, y, span_w, span_h, occupancy_key, identity, slots, free, committed_sequence) VALUES(?,?,?,?,?,1,?,\'world\',?,?,?,?,?,\'stable\',?,?,?)',
        member, entity, aspect, ev, t, via, x, y, spanW, spanH, occ ?? `tile:${x},${y}`, slots, free, seq).lastInsertRowid);
      items.forEach(([k, amount], i) => run('INSERT INTO observation_items(observation_id, slot, kind_entity, amount) VALUES(?,?,?,?)', id, i, k, amount));
      return id;
    },
    // AIMemApply.Marks (present / gone) as written there
    mark(member, mark, x, y, what, ev, t, state = 'present') {
      if (state === 'present') run(`INSERT INTO tile_marks(member_id, coord_sys, mark, x, y, what_entity, tileset, state, first_event, first_sequence, first_utc, change_event, change_sequence, change_utc, last_seen_utc, last_seen_sequence)
VALUES(?1, 'world', ?2, ?3, ?4, ?5, NULL, 'present', ?6, ?7, ?8, ?6, ?7, ?8, ?8, ?7)
ON CONFLICT(member_id, coord_sys, mark, x, y) DO UPDATE SET
  change_event = CASE WHEN state <> 'present' OR what_entity IS NOT excluded.what_entity THEN excluded.change_event ELSE change_event END,
  change_sequence = CASE WHEN state <> 'present' OR what_entity IS NOT excluded.what_entity THEN excluded.change_sequence ELSE change_sequence END,
  change_utc = CASE WHEN state <> 'present' OR what_entity IS NOT excluded.what_entity THEN excluded.change_utc ELSE change_utc END,
  state = 'present', what_entity = excluded.what_entity, tileset = COALESCE(excluded.tileset, tileset),
  last_seen_utc = excluded.last_seen_utc, last_seen_sequence = excluded.last_seen_sequence`, member, mark, x, y, what, ev, seq, t);
      else run(`INSERT INTO tile_marks(member_id, coord_sys, mark, x, y, what_entity, tileset, state, first_event, first_sequence, first_utc, change_event, change_sequence, change_utc)
VALUES(?1, 'world', ?2, ?3, ?4, ?5, NULL, 'gone', ?6, ?7, ?8, ?6, ?7, ?8)
ON CONFLICT(member_id, coord_sys, mark, x, y) DO UPDATE SET state = 'gone', change_event = excluded.change_event, change_sequence = excluded.change_sequence, change_utc = excluded.change_utc
WHERE state <> 'gone'`, member, mark, x, y, what, ev, seq, t);
    },
    // AIMemApply.Cells
    cell(member, state, cx, cy, ev, t, cellSize = 1) {
      run(`INSERT INTO spatial_cells(member_id, coord_sys, cell_size, cx, cy, state, first_event, last_event, first_sequence, last_sequence, first_utc, last_utc)
VALUES(?,'world',?,?,?,?,?,?,?,?,?,?)
ON CONFLICT(member_id, coord_sys, cell_size, cx, cy, state) DO UPDATE SET last_event = excluded.last_event, last_sequence = excluded.last_sequence, last_utc = excluded.last_utc`, member, cellSize, cx, cy, state, ev, ev, seq, seq, t, t);
    },
    // AIMemApply.GoalRun start / end and Nearby
    runStart(member, rid, key, ev) { run('INSERT OR IGNORE INTO goal_runs(member_id, run_id) VALUES(?, ?)', member, rid); run('UPDATE goal_runs SET goal_key=?, start_event=?, start_sequence=? WHERE member_id=? AND run_id=? AND start_sequence IS NULL', key, ev, seq, member, rid); },
    runEnd(member, rid, ev, nearby = null) {
      run('INSERT OR IGNORE INTO goal_runs(member_id, run_id) VALUES(?, ?)', member, rid);
      const ended = run('UPDATE goal_runs SET outcome=\'done\', end_event=?, end_sequence=? WHERE member_id=? AND run_id=? AND outcome IS NULL', ev, seq, member, rid).changes;
      if (ended && nearby) { run('UPDATE goal_runs SET nearby_known = 1 WHERE member_id = ? AND run_id = ?', member, rid); for (const [name, role] of nearby) w.role(ev, w.entity('player_name', 'world', name), role); }
    },
    // a world talk line as W9 writes it live (file_line NULL) with its audience
    utter(line, audience = [], uid = line.id) {
      run('INSERT OR IGNORE INTO utterances(utterance_id, space, from_name, role, text, at_utc, committed_sequence, line_json) VALUES(?, \'world\', ?, ?, ?, ?, ?, ?)', uid, line.from || '', line.role === 'notice' ? 'notice' : line.from_id === 'host' ? 'host' : 'member', line.text, line.t, seq, JSON.stringify(line));
      for (const [m, play] of audience) run('INSERT INTO utterance_audience(utterance_id, member_id, relation, play, committed_sequence) VALUES(?,?,\'present\',?,?) ON CONFLICT(utterance_id, member_id) DO NOTHING', uid, m, play, seq);
    },
    close() { db.close(); },
    next: () => ++n,
  };
  return w;
}

// chatApply(c, ...chatClass(l)) against chatTake(c, l): the same chat state for every line, in any order and with any state
export function chatSplitSame(memstore, lines, orders = 5) {
  const { chatTake, chatClass, chatApply } = memstore;
  const st = () => ({ offset: 0, lines: [], extra: [], ids: new Set() });
  const ser = (c) => JSON.stringify({ lines: c.lines, extra: c.extra, ids: [...c.ids] });
  let rnd = 7; const next = () => (rnd = (rnd * 1103515245 + 12345) % 2147483648) / 2147483648;
  for (let k = 0; k < orders; k++) {
    const ls = k === 0 ? lines : [...lines].sort(() => next() - 0.5);
    const a = st(), b = st();
    for (const l of ls) { chatTake(a, l); const [kind, pay] = chatClass(l); chatApply(b, kind, pay); }
    if (ser(a) !== ser(b)) return `order ${k}: ${firstDiff(ser(a), ser(b))}`;
  }
  return '';
}

export const readChatLines = (file) => fs.readFileSync(file, 'utf8').replace(/^﻿/, '').split('\n').filter((l) => l.trim());
export const dirOf = (file) => path.dirname(file);
