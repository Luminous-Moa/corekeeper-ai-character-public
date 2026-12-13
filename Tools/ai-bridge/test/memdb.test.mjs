// memdb.mjs (기억 통합 SQLite 단계 A, 2026-11-15): the bridge's read-only reader against the mod's real writer.
// The writer is the C# Core (AIMemWriter over winsqlite3) run by Tools/core-tests in its --memdb-stream / --memdb-e2e
// modes, in another process, writing in WAL mode while this process reads. Every file is under the OS temp folder.
//  1. while the writer writes: every read sees one consistent boundary (events, write_batches and cells all end at
//     committed_sequence), the boundary never goes back, no read error, the reader cannot write
//  2. after the writer stopped: the last boundary; a restarted writer goes on from it with the same generation
//  3. the e2e flow (ExpRecorder -> feed -> writer -> DB): goal run, chest, R3 stock after the restart (12, not 24)
//  4. missing file -> not ready (not "no memory"); another generation -> refused
//  5. 기억 SQLite B1 (2026-11-23; design v1 4.1, D3): each Load's session_start replayed after the attach — one row per join
//     with the line's id / sess / t / play, d only {"play"}; the database's exp events are the file's lines (ids in order:
//     no gap, the first a session_start); the D3 gate: the file memory with each session_start's d made the database's
//     gives the same memory-graph texts
// Run: node test/memdb.test.mjs   (needs dotnet; the core-tests project is built first)
import { spawn } from 'node:child_process';
import { DatabaseSync } from 'node:sqlite';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { MemDbReader, memDbPath, SCHEMA_VERSION } from '../memdb.mjs';
import { buildCoreTests } from './core-build.mjs';
const MOD_SCHEMA = 6;   // the schema the mod's writer makes now (AIMemSchema.SchemaVersion); the reader takes up to SCHEMA_VERSION
import { openMemory } from '../memctx.mjs';
import * as graph from '../memgraph.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(HERE, '..', '..', '..');
const PROJ = path.join(ROOT, 'Tools', 'core-tests');
const DLL = path.join(PROJ, 'bin', 'Release', 'net10.0', 'CoreTests.dll');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const sleep = (ms) => new Promise(r => setTimeout(r, ms));

buildCoreTests();   // B0a: one build under a lock (core-build.mjs); none when gates.sh built it (CORE_TESTS_BUILT=1)
const runCore = (args) => spawn('dotnet', [DLL, ...args], { stdio: ['ignore', 'pipe', 'pipe'] });
const finished = (p) => new Promise(r => { let out = ''; p.stdout.on('data', d => out += d); p.stderr.on('data', d => out += d); p.on('close', code => r({ code, out })); });

const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'memdb-node-'));
const WORLD = 'w-node-0001';
const aip = path.join(tmp, 'AIPlayers');
const db = memDbPath(aip, WORLD);

try {
  // 1. reading while the writer writes
  console.log('== reading while the C# writer writes (WAL)');
  const N = 150;
  const w1 = runCore(['--memdb-stream', db, WORLD, String(N), '15']);
  const done1 = finished(w1);
  const r = new MemDbReader(db, { expect: { world: WORLD } });
  let polls = 0, errors = 0, missing = 0, back = 0, inconsistent = 0, last = 0, first = -1, writerDone = false, sawWal = false;
  done1.then(() => { writerDone = true; });
  while (!writerDone) {
    const res = r.read((q, b) => ({
      ev: q.count('events'), wb: q.count('write_batches'),
      maxEv: q.events({ member: 'claude', limit: 100000 }).reduce((m, e) => Math.max(m, Number(e.committed_sequence)), 0),
      cells: q.cells('claude', 'seen').length,
    }));
    if (!res.ok) { if (res.why === 'missing') missing++; else { errors++; console.log('   read:', res.why, res.detail); } }
    else {
      polls++;
      const c = res.boundary.committed, v = res.value;
      if (first < 0) first = c;
      if (c < last) back++;
      last = c;
      // one batch = a tick event + one cell with its evidence event: everything ends exactly at the boundary inside one read
      if (v.wb !== c || v.ev !== 2 * c || v.maxEv !== c || v.cells !== c) { inconsistent++; if (inconsistent < 4) console.log("   inconsistent:", c, JSON.stringify(v)); }
      if (fs.existsSync(db + '-wal')) sawWal = true;
    }
    await sleep(20);
  }
  const out1 = await done1;
  ok(out1.code === 0 && /STREAM DONE/.test(out1.out), 'the writer process wrote and stopped', out1.out.slice(-300));
  ok(polls >= 20 && errors === 0, `the reader polled while it wrote without an error (${polls} reads, ${missing} before the file existed)`);
  ok(back === 0, 'the boundary never went back');
  ok(inconsistent === 0, 'each read saw one boundary: write_batches, events and cells all end at committed_sequence');
  ok(first < N && last <= N, `reads saw a growing database (first boundary ${first}, last while writing ${last})`);
  ok(sawWal, 'the database was in WAL mode while written (a -wal file next to it)');
  let wrote = false; try { r.db.exec("INSERT INTO members VALUES('x', 1)"); wrote = true; } catch { /* refused */ }
  ok(!wrote, 'the reader connection cannot write (readOnly)');
  r.close();

  // 2. after the stop, a restart goes on
  console.log('== after the stop; a restarted writer');
  const r2 = new MemDbReader(db, { expect: { world: WORLD } });
  const b1 = r2.boundary();
  ok(b1.ok && b1.committed === N && b1.schema === MOD_SCHEMA, `boundary after the stop: ${b1.committed} (schema ${b1.schema})`);
  const gen = b1.generation;
  const out2 = await finished(runCore(['--memdb-stream', db, WORLD, '5', '0']));
  const b2 = new MemDbReader(db, { expect: { world: WORLD, generation: gen } }).boundary();
  ok(out2.code === 0 && b2.ok && b2.committed === N + 5 && b2.generation === gen, `the restarted writer goes on: ${N} -> ${b2.committed}, same generation`);
  const epochs = r2.read(q => [...new Set(q.batches().map(x => x.producer_epoch))].length);
  const seqs = r2.read(q => q.batches().filter(x => x.committed_sequence > N).map(x => Number(x.source_seq)));
  ok(epochs.ok && epochs.value === 2 && seqs.value.join(',') === '1,2,3,4,5', 'two producer epochs; the second numbers 1..5 again under committed 151..155');
  r2.close();

  // 3. the e2e flow
  console.log('== e2e: ExpRecorder -> feed -> writer -> DB -> reader -> restart -> reader');
  const e2e = path.join(tmp, 'e2e');
  const p1 = await finished(runCore(['--memdb-e2e', e2e, '1']));
  const er = new MemDbReader(memDbPath(path.join(e2e, 'AIPlayers'), 'w-test-0001'));
  const a = er.read(q => ({
    runs: q.goalRuns('claude'), stock: q.stock('claude', 'CopperBar'), grants: q.grants('claude').length, kinds: q.events({ member: 'claude' }).map(e => e.kind),
    cells: q.all("SELECT cx, cy, cell_size, coord_sys, state FROM spatial_cells WHERE member_id = ? ORDER BY cell_size, state, cx, cy", 'claude'),
  }));
  ok(p1.code === 0 && a.ok && a.value.runs.length === 1 && a.value.runs[0].outcome === 'completed' && a.value.runs[0].got === 12 && a.value.runs[0].target === 'CopperOre', 'phase 1: the goal run (completed, got 12, target CopperOre)');
  ok(a.ok && a.value.stock.amount === 12 && a.value.grants === 3 && a.value.kinds.includes('chat') && a.value.kinds[0] === 'session_start' && a.value.kinds.filter(k => k === 'session_start').length === 1,
    "phase 1: chest 12, 3 grants, the chat event; Load's session_start replayed first (B1), once");
  ok(a.ok && a.value.cells.every(c => c.coord_sys === 'world')
    && a.value.cells.filter(c => Number(c.cell_size) === 1 && c.state === 'seen').length === 3
    && a.value.cells.filter(c => Number(c.cell_size) === 1 && c.state === 'visited').length === 0
    && a.value.cells.filter(c => Number(c.cell_size) === 4 && c.state === 'visited').length === 1,
    `phase 1: spatial_cells coord_sys=world, cell_size=1 seen(3)/visited(0), legacy cell_size=4 coexists (${JSON.stringify(a.value.cells)})`);
  const p2 = await finished(runCore(['--memdb-e2e', e2e, '2']));
  const b = er.read((q, bd) => ({ bd, stock: q.stock('claude', 'CopperBar'), alts: q.alternatives('claude').length }));
  ok(p2.code === 0 && b.ok && b.boundary.generation === a.boundary.generation && b.boundary.committed === a.boundary.committed + 4, `phase 2 (restart): same generation, ${a.boundary.committed} -> ${b.boundary.committed}`);
  ok(b.ok && b.value.stock.amount === 12 && b.value.stock.alternatives.length === 1 && b.value.stock.alternatives[0].amount === 12 && b.value.alts === 1,
    'phase 2: the chest of unconfirmed sameness at the same tile: stock 12 (not 24), the old 12 an alternative');

  // 5. B1: the replayed session_start rows against the file lines; the D3 gate
  console.log('== B1: session_start replayed (file lines vs database rows, D3 gate)');
  const charDir = path.join(e2e, 'AIPlayers', 'w-test-0001', 'claude');
  const lines = fs.readFileSync(path.join(charDir, 'events.jsonl'), 'utf8').split('\n').filter(l => l.length > 1).map(l => JSON.parse(l));
  const rows = er.read(q => q.events({ member: 'claude', limit: 100000 }).filter(e => e.source === 'exp')).value || [];
  const starts = lines.filter(l => l.kind === 'session_start'), dbStarts = rows.filter(e => e.kind === 'session_start');
  const same = starts.length === 2 && dbStarts.length === 2 && starts.every((l, i) => { const e = dbStarts[i];
    return Number(e.source_event_id) === l.id && e.session_id === l.sess && Number(e.occurred_utc) === l.t && Number(e.play) === l.play && e.src === 'game' && e.run_id == null; });
  ok(same, "one session_start row per join (2), each with its line's id, sess, t and play", JSON.stringify(dbStarts.map(e => [e.source_event_id, e.session_id, e.occurred_utc, e.play])));
  const dOnlyPlay = dbStarts.length === 2 && dbStarts.every((e, i) => e.payload_json === `{"play":${starts[i].d.play}}` && 'goal_runs' in starts[i].d && 'repaired' in starts[i].d);
  ok(dOnlyPlay, 'D3: its d is only {"play":…} of the line (goal_runs and repaired left out)', dbStarts.map(e => e.payload_json).join(' '));
  const ids = rows.map(e => Number(e.source_event_id)), lineIds = lines.map(l => l.id);
  const gap = ids.findIndex((id, i) => i > 0 && id !== ids[i - 1] + 1);
  ok(ids.join(',') === lineIds.join(',') && gap < 0 && rows[0]?.kind === 'session_start',
    `the database's exp events are the file's lines in order (ids ${ids.join(',')}): no gap, the first a session_start (pre_b1 passes)`);
  // D3 gate: the same member folder twice — as written, and with each session_start's d replaced by the database's
  const twin = (name, edit) => {
    const d = path.join(tmp, name, 'AIPlayers', 'w-test-0001', 'claude'); fs.mkdirSync(d, { recursive: true });
    for (const f of fs.readdirSync(charDir)) if (!f.endsWith('.sqlite')) fs.copyFileSync(path.join(charDir, f), path.join(d, f));
    fs.writeFileSync(path.join(d, 'events.jsonl'), lines.map(l => JSON.stringify(edit(l))).join('\n') + '\n');
    return path.join(tmp, name, 'AIPlayers');
  };
  const byId = new Map(dbStarts.map(e => [Number(e.source_event_id), JSON.parse(e.payload_json)]));
  const rootA = twin('d3-file', l => l), rootB = twin('d3-db', l => (l.kind === 'session_start' ? { ...l, d: byId.get(l.id) } : l));
  const game = { nodes: { 'o:33': { id: 33, name: 'CopperOre', ko: '구리 광석' } }, out: {}, in: {}, byName: new Map([['CopperOre', 'o:33']]) };
  const texts = (root) => {
    const ctx = openMemory({ root, world: 'w-test-0001', member: 'claude', game, tile: [10, 20] });
    const qs = [{ q: 'when', play: [0, 1e9] }, { q: 'when', ago_min: [0, 100000] }, { q: 'about', target: 'o:33' }, { q: 'goal', key: 'gather:CopperOre' }, { q: 'find', text: '구리' },
      { q: 'follow', id: `e:${starts[0].id}` }, { q: 'follow', id: `e:${starts[1].id}` }, { q: 'near', place: 'here' }, { q: 'about', target: 'p:호스트' }];
    return [graph.header(ctx), graph.memoryIndex(ctx), ...qs.map(q => graph.runQueries(ctx, [q]).text)];
  };
  const ta = texts(rootA), tb = texts(rootB);
  ok(JSON.stringify(ta) === JSON.stringify(tb) && ta.join('').length > 500, `D3 gate: header, index and 9 queries give the same text with the database's d (${ta.join('').length} chars)`);
  // the gate can see a d that the graph reads: a session_start d naming what it is about changes the texts
  const tc = texts(twin('d3-control', l => (l.kind === 'session_start' ? { ...l, d: { play: l.d.play, about: ['o:33'] } } : l)));
  ok(JSON.stringify(tc) !== JSON.stringify(ta), 'D3 gate control: a session_start d the graph reads (d.about o:33) does change the texts');
  er.close();

  // 4. not ready / another generation
  console.log('== not ready, refused');
  const none = new MemDbReader(path.join(tmp, 'nothing', 'memory.sqlite')).boundary();
  ok(!none.ok && none.why === 'missing', 'a missing database is "missing" (not ready), not an empty memory');
  const g = new MemDbReader(db, { expect: { generation: 'not-this-one' } }).read(() => 1);
  ok(!g.ok && g.why === 'generation', 'another generation than the reader saw before: refused (a cursor of the old memory is not continued)');
  const wrongWorld = new MemDbReader(db, { expect: { world: 'other' } }).boundary();
  ok(!wrongWorld.ok && wrongWorld.why === 'world', "another world's database: refused");
  // 기억 SQLite B2 (review S6): the reader's schema rule — a file older than SCHEMA_VERSION (3: one the mod has not opened
  // since; it migrates at its open) is read as it is, a newer one is refused (why schema)
  const asSchema = (v) => { const d = path.join(tmp, 'schema' + v); fs.mkdirSync(d, { recursive: true }); const f = path.join(d, 'memory.sqlite');
    fs.copyFileSync(db, f); const w = new DatabaseSync(f); w.exec(`UPDATE database_meta SET schema_version = ${v}`); w.close(); return f; };
  const s3 = new MemDbReader(asSchema(3), { expect: { world: WORLD } }), b3 = s3.boundary(), r3 = s3.read(q => q.batches().length); s3.close();
  ok(SCHEMA_VERSION === 6 && b3.ok && b3.schema === 3 && b3.committed === N + 5 && r3.ok && r3.value === N + 5, `a schema-3 file is read as it is (boundary ${b3.committed}, ${r3.value} batches)`);
  // 기억 SQLite B11 (design 2.3, R3): the reader takes schema 5 before the mod writes it; a schema-4 file is read as it is
  const s4 = new MemDbReader(asSchema(4), { expect: { world: WORLD } }), b4 = s4.boundary(), r4 = s4.read(q => q.batches().length); s4.close();
  ok(b4.ok && b4.schema === 4 && r4.ok && r4.value === N + 5, `a schema-4 file is read as it is (boundary ${b4.committed}, ${r4.value} batches)`);
  const s5 = new MemDbReader(asSchema(5), { expect: { world: WORLD } }), b5 = s5.boundary(), r5 = s5.read(q => q.batches().length); s5.close();
  ok(b5.ok && b5.schema === 5 && r5.ok && r5.value === N + 5, `a schema-5 file is read (boundary ${b5.committed})`);
  const s6r = new MemDbReader(asSchema(6), { expect: { world: WORLD } }), b6r = s6r.boundary(); s6r.close();
  ok(b6r.ok && b6r.schema === 6, `B11 재검수: a schema-6 file is read`);
  const s6 = new MemDbReader(asSchema(7), { expect: { world: WORLD } }), b6 = s6.boundary(), r6 = s6.read(() => 1);
  ok(!b6.ok && b6.why === "schema" && /schema 7 > 6/.test(b6.detail) && !r6.ok && r6.why === "schema", `a schema-7 file is refused: why schema (${b6.detail})`);
} finally {
  try { fs.rmSync(tmp, { recursive: true, force: true }); } catch { /* best effort */ }
}

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
