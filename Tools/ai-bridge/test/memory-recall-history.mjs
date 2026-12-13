// Historical inputs only. Every index and SQLite image belongs to one plate, member and decision.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { pathToFileURL } from 'node:url';

export const sha = data => createHash('sha256').update(data).digest('hex');
export const read = file => fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '');
const records = file => read(file).trim().split(/\r?\n/).map(line => JSON.parse(line));
const same = (a, b) => a.member === b.member && a.world === b.world && a.report_id === b.report_id;
// Stop at the recorded file boundary, before interpreting any later event.
function prefix(file, n) {
  const fd = fs.openSync(file, 'r'), buffer = Buffer.alloc(16384), chunks = [];
  let left = n;
  try {
    while (left > 0) {
      const size = fs.readSync(fd, buffer);
      if (!size) break;
      let end = size;
      for (let i = 0; i < size; i++) {
        if (buffer[i] === 10 && --left === 0) { end = i + 1; break; }
      }
      chunks.push(Buffer.from(buffer.subarray(0, end)));
    }
  } finally { fs.closeSync(fd); }
  return Buffer.concat(chunks).toString('utf8').replace(/^\uFEFF/, '').trimEnd().split(/\r?\n/);
}
function only(list, context) {
  assert.equal(list.length, 1, `${context} has ${list.length} matches`);
  return list[0];
}

export function inputs({ design, live }) {
  const k1 = path.resolve(design, '..', '2026-12-01-상호작용기록-설계');
  const batches = [
    ['7b', path.join(live, 'p7b-01/P7bR'), 19],
    ['9a', path.join(live, 'p9a-01/P9aR'), 19],
    ['K1-1', path.join(k1, '실기증거/tpc/K1'), 12, 3],
    ['K1-2', path.join(k1, '실기증거-2/tpc/K1'), 11, 7],
  ];
  const all = [];
  for (const [plate, root, size, focus] of batches) {
    const logs = path.join(root, 'bridge-logs');
    const log = name => records(path.join(logs, name + '.jsonl'));
    const fronts = log('front'), db = log('memsql-read'), plans = log('plan');
    const dir = path.join(logs, 'scenes');
    const scenes = focus ? [] : fs.readdirSync(dir).filter(f => f.endsWith('.json'))
      .map(file => ({ file, sc: JSON.parse(read(path.join(dir, file))) })).filter(x => x.sc.trigger === 'host_said');
    const fail = focus ? log('fail-recheck') : [], recalls = focus ? log('recall') : [];
    assert.equal(fronts.length, size, plate);
    for (const [i, front] of fronts.entries()) {
      const id = `${plate}-${i + 1}`;
      const { world, member, report_id: report } = front;
      assert.equal(front.trigger, 'host_said', id);
      const t = Date.parse(front.t) - front.total_ms;
      const sql = only(db.filter(r => same(r, front) && Math.abs(Date.parse(r.ts) - t) <= 2000), id + ' DB');
      const pair = scenes.filter(({ sc }) => same(sc, front) && Math.abs(sc.recvAt - t) <= 2000);
      const { sc, file } = focus ? {} : only(pair, id + ' scene');
      const plan = only(plans.filter(p => same(p, front) && p.trigger === front.trigger &&
        (focus || Math.abs(Date.parse(p.t) - p.total_ms - sc.recvAt) <= 2000)), id + ' plan');
      assert.equal(plan.front.ms, front.total_ms, id);
      assert.equal(plan.front.inject_chars || 0, front.inject_chars || 0, id);
      const selected = !focus || i + 1 === focus;
      // The K1 bridge did not save a scene. Plan time minus total_ms is an estimate, never a captured recvAt.
      const recvAt = sc?.recvAt ?? Date.parse(plan.t) - plan.total_ms;
      if (selected) {
        assert(Math.abs(Date.parse(sql.ts) - recvAt) <= 2000 && Math.abs(t - recvAt) <= 2000, id);
        assert.equal(sql.src, 'db', id);
        assert.equal(plan.rounds, 0, id + ' requires saved recall responses');
        assert.equal(plan.prefetch_used, false, id + ' requires a saved prefetch request');
        if (focus) assert.deepEqual([report, sql.checks.D, sql.boundary.committed], focus === 3 ? [7, 566, 8564] : [17, 649, 8729]);
      }
      const fileCut = sc?.mem_cut.file ?? { count: sql.n.files_ev, lastId: sql.checks.F };
      const dbCut = { count: sql.n.db_ev, lastId: sql.checks.D };
      if (sc) {
        assert.equal(sc.mem_cut.world, world);
        assert.equal(sc.mem_cut.member, member);
        assert.equal(sc.mem_cut.lastId, dbCut.lastId);
        assert.equal(sc.mem_cut.count, dbCut.count);
        assert.equal(sc.mem_cut.utcTo, recvAt / 1000);
        assert.equal(sc.blocks.front.length, front.inject_chars || 0);
        assert.equal(sc.out.turn.length, plan.calls[0].chars);
      }
      const home = path.join(root, focus ? 'aip-extra' : 'aip-placed', world);
      const eventFile = path.join(home, member, 'events.jsonl');
      const lines = prefix(eventFile, fileCut.count);
      const events = lines.map(x => JSON.parse(x));
      assert.equal(events.length, fileCut.count, id);
      assert.equal(events.at(-1).id, fileCut.lastId, id);
      assert(events.every(e => e.char === member && e.world === world && e.id <= fileCut.lastId), id);
      const session = events.at(-1).sess;
      const key = { plate, world, member, session, report, recvAt, timeSource: sc ? 'scene' : 'plan.t − total_ms',
        generation: sql.boundary.generation, committed: sql.boundary.committed, fileCut, dbCut };
      const row = { id, key, root, home, logs, front, plan, sql, sc, selected, events,
        source: { scene: file && path.join(dir, file), eventFile, eventsHash: sha(lines.join('\n')), frontLine: i + 1 } };
      if (focus && selected) {
        row.recheck = only(fail.filter(f => same(f, front)), id + ' recheck');
        row.index = only(recalls.filter(r => same(r, front)), id + ' index').index;
        const prompts = path.join(logs, 'prompts');
        const name = only(fs.readdirSync(prompts).filter(n => n.endsWith(`-${member}-r${report}-host_said.txt`)), id + ' prompt');
        row.source.prompt = path.join(prompts, name);
        row.source.promptHash = sha(fs.readFileSync(row.source.prompt));
      }
      all.push(row);
    }
  }
  assert.equal(new Set(all.map(({ key: k }) => JSON.stringify([k.plate, k.member, k.report, k.recvAt]))).size, 61);
  return all;
}

// The DB reader expects projections from its own transaction. Expose a separate cut file so its
// unbounded projection reads (observations, links, marks) never see a row from a later decision.
// No WALs or mutable game files are opened. The archived source is attached immutable and read-only.
function snapshot(file, dbFile, { key, sql }) {
  const { world, member, committed: s, generation } = key;
  assert(!fs.existsSync(file) && !fs.existsSync(dbFile + '-wal'), dbFile);
  const db = new DatabaseSync(file);
  try {
    db.prepare('ATTACH DATABASE ? AS original').run(pathToFileURL(dbFile).href + '?mode=ro&immutable=1');
    const meta = db.prepare('SELECT * FROM original.database_meta WHERE id=1').get();
    assert.equal(meta.world_id, world);
    assert.equal(meta.generation_id, generation);
    assert.equal(meta.schema_version, sql.boundary.schema);
    assert(meta.ready === 1 && meta.committed_sequence >= s);
    assert(db.prepare('SELECT 1 FROM original.write_batches WHERE committed_sequence=?').get(s));
    const scalar = (statement, ...args) => db.prepare(statement).get(...args).v;
    const lostMarks = scalar(`SELECT count(*) v FROM original.tile_marks WHERE member_id=? AND first_sequence<=?
      AND (change_sequence>? OR last_seen_sequence>?)`, member, s, s, s);
    const line = scalar(`SELECT max(json_extract(payload_json,'$.cursor.line')) v FROM original.events
      WHERE kind='state_snapshot' AND json_extract(payload_json,'$.part')='talk' AND committed_sequence<=?`, s);
    const copy = (table, test, ...args) => db.prepare(`CREATE TABLE ${table} AS SELECT * FROM original.${table} WHERE ${test}`).run(...args);
    db.exec('BEGIN');
    copy('database_meta', 'id=1');
    db.prepare('UPDATE database_meta SET committed_sequence=?').run(s);
    copy('write_batches', 'committed_sequence<=?', s);
    copy('members', 'member_id=? AND first_sequence<=?', member, s);
    copy('entities', 'created_sequence<=?', s);
    copy('events', 'member_id=? AND committed_sequence<=?', member, s);
    db.exec('CREATE UNIQUE INDEX by_event ON events(event_id)');
    copy('event_entities', 'event_id IN (SELECT event_id FROM main.events)');
    copy('event_places', 'member_id=? AND committed_sequence<=?', member, s);
    copy('knowledge_grants', 'member_id=? AND known_sequence<=?', member, s);
    copy('goal_runs', 'member_id=? AND start_sequence<=? AND end_sequence<=?', member, s, s);
    copy('observations', 'member_id=? AND committed_sequence<=?', member, s);
    copy('observation_items', 'observation_id IN (SELECT observation_id FROM main.observations)');
    copy('entity_links', 'committed_sequence<=?', s);
    copy('tile_marks', 'member_id=? AND first_sequence<=? AND change_sequence<=? AND last_seen_sequence<=?', member, s, s, s);
    // readCells uses only the first observation, which is immutable.
    copy('spatial_cells', 'member_id=? AND first_sequence<=?', member, s);
    copy('utterances', 'committed_sequence<=? ORDER BY rowid', s);
    copy('utterance_audience', 'member_id=? AND committed_sequence<=?', member, s);
    // file_line is assigned by later attach snapshots, in zero-based file order.
    const resetLines = db.prepare('UPDATE utterances SET file_line=NULL WHERE file_line>=?').run(line ?? 0).changes;
    db.exec('COMMIT');
    return { lostMarks, resetLines, linesThrough: line };
  } finally { db.close(); }
}

export function sources(mod, row, game, scratch) {
  const { key, sc, events, home, sql, id } = row;
  const { world, member } = key;
  const joinEnd = sc?.select_in.joinEnd ?? true;
  const dir = path.join(scratch, id, member);
  const index = new mod.ms.MemIndex(dir, game, { joinEnd });
  for (const e of events) index.add(e);
  assert.equal(index.ev.length, key.fileCut.count, id);
  const state = { dir, member, world, mem: sc?.mem_state.memory_json ?? null, bases: sc?.mem_state.bases_json ?? null,
    statePlay: sc?.mem_state.play ?? null, play: sc?.mem_state.play ?? index.maxPlay };
  const dbFile = path.join(home, 'memory.sqlite');
  const file = path.join(scratch, id + '.sqlite');
  if (!fs.existsSync(dbFile)) {
    assert.equal(key.plate, 'K1-2', id + ' DB missing');
    // The file boundary exists. The original DB, chat, known state and scene do not.
    const view = mod.kg.openView(game, { seenId: [], heldId: [], tiles: [], dropSrc: [], dropItem: [] });
    return { store: new mod.ms.FileStore(index, { ...state, view }), db: null, fileIndex: index, scope: { source: 'file' } };
  }
  const projected = snapshot(file, dbFile, row);
  try {
    const db = mod.sql.readDb({ file, world, member, game, joinEnd });
    assert(db.ok, `${id}: ${db.why} ${db.detail}`);
    assert.equal(db.boundary.committed, key.committed);
    assert.equal(db.cache.grants.n, sql.n.grants, id + ' disclosed grants');
    assert(!db.talkPending && !db.preLine, id + ' audience could not be confirmed');
    const store = new mod.sql.DbStore(db, state);
    const meta = store.meta();
    assert.equal(meta.count, key.dbCut.count);
    assert.equal(meta.lastId, key.dbCut.lastId);
    assert.equal(store.rows().at(-1).sess, key.session);
    return { store, db, fileIndex: index,
      scope: { source: 'db', ...projected, grants: db.cache.grants.n, relDiff: db.cache.index.relDiff,
        heard: db.heard.lines.length, dbSince: db.since } };
  } finally {
    mod.sql._dropCaches();
    fs.unlinkSync(file);
  }
}
