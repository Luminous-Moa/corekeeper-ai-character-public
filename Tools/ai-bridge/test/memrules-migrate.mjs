// memrules-migrate.mjs — 기억 SQLite B2 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design-v2.md 2.3 이전, 6.2 B2,
// design-v3.md 4.1 B2, 7 U4): a real schema-3 memory database migrated by the mod's writer to the bridge's current schema, its filled rows
// against the bridge's own reading of the same event lines.
//   node Tools/ai-bridge/test/memrules-migrate.mjs --db <a schema-3 memory.sqlite> [--world <id>]
// The database is COPIED to a temporary folder first (the original is only read, and its bytes are checked unchanged); the
// copy is opened by core-tests --memdb-migrate (AIMemDb.Open runs all migrations, including AIMemRules.FillSchema4). Then for every
// exp event of the copy its line is made again from the rows (id, kind, d = payload_json, ents = its entity rows in order,
// as AIMemApply.EntOf made them) and given to MemIndex.add, with the ObjectID names of the database's active catalog (the
// knowledge graph it imported) as the game's byName. Compared per event: r.tile / r.cell with event_places, r.about with
// the about rows (object_kind -> objKey, player_name -> p:, biome -> area:, mention -> its key), r.planKeys with the
// plan_step rows, r.at with the zone row. gates.sh runs this check when MEMDB_M2 points to an external schema-3 database.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { MemIndex } from '../memstore.mjs';
import { DB_SCHEMA } from '../memstore-db.mjs';
import { buildCoreTests, DLL } from './core-build.mjs';

const arg = (k, d) => { const i = process.argv.indexOf(`--${k}`); return i > 0 ? process.argv[i + 1] : d; };
const src = arg('db', process.env.MEMDB_M2);
if (!src || !fs.existsSync(src)) { console.log(`MEMRULES MIGRATE SKIPPED (no --db / MEMDB_M2: ${src || 'none'})`); process.exit(0); }
const sha = (f) => crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex');
const before = sha(src);
const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'memrules-migrate-'));
const db = path.join(dir, 'memory.sqlite');
fs.copyFileSync(src, db);
for (const x of ['-wal']) if (fs.existsSync(src + x) && fs.statSync(src + x).size > 0) fs.copyFileSync(src + x, db + x);

const ro = (f) => new DatabaseSync(f, { readOnly: true });
let world, s3;
{ const c = ro(db); const m = c.prepare('SELECT world_id, schema_version, committed_sequence, generation_id FROM database_meta').get(); world = arg('world', m.world_id); s3 = { ...m, events: c.prepare('SELECT COUNT(*) n FROM events').get().n, ee: c.prepare('SELECT COUNT(*) n FROM event_entities').get().n }; c.close(); }
assert.equal(s3.schema_version, 3, 'the input is a schema-3 database');

buildCoreTests();
const out = execFileSync('dotnet', [DLL, '--memdb-migrate', db, world], { encoding: 'utf8' }).trim();
console.log(out);

const c = ro(db);
const migrated = c.prepare('SELECT schema_version, committed_sequence, generation_id FROM database_meta').get();
assert.equal(migrated.schema_version, DB_SCHEMA);
assert.equal(migrated.committed_sequence, s3.committed_sequence);
assert.equal(migrated.generation_id, s3.generation_id);
assert.equal(c.prepare('SELECT COUNT(*) n FROM events').get().n, s3.events, 'no event added or lost');

// the game's byName: the active catalog's object nodes (name -> o:<id>), first one per name as memstore.mjs loadGame does
const byName = new Map();
const active = c.prepare('SELECT active_catalog a FROM database_meta').get().a;
for (const r of c.prepare("SELECT name, node_key FROM catalog_nodes WHERE catalog_id = ? AND node_type = 'o' AND name IS NOT NULL ORDER BY rowid").all(active)) if (!byName.has(r.name)) byName.set(r.name, r.node_key);
const game = { byName, nodes: {} };
const key = (kind, s) => (kind === 'object_kind' ? byName.get(s) || `n:${s}` : kind === 'player_name' ? `p:${s}` : kind === 'biome' ? `area:${s}` : kind === 'mention' ? s : `?${kind}:${s}`);
const entText = (role, kind, s) => ({ object: `item:${s}`, enemy: `enemy:${s}`, location: kind === 'cell16' ? `cell:${s}` : `area:${s}`, person: `player:${s}`, mention: `${kind}:${s}` })[role] ?? null;
const num = (v) => { if (v === undefined || v === null) return null; const n = Number(v); return Number.isFinite(n) ? n : null; };

const evs = c.prepare("SELECT event_id, member_id, source_event_id, kind, payload_json, payload_schema, committed_sequence FROM events WHERE source = 'exp' ORDER BY event_id").all();
const entQ = c.prepare('SELECT ee.ord, ee.role, en.kind, en.source_id FROM event_entities ee JOIN entities en ON en.entity_id = ee.entity_id WHERE ee.event_id = ? ORDER BY ee.ord');
const placeQ = c.prepare('SELECT * FROM event_places WHERE event_id = ?');
const diffs = [], count = { events: 0, places: 0, about: 0, mention: 0, plan: 0, zone: 0, tileHow: {}, cellHow: {} };
for (const e of evs) {
  if (e.payload_schema === 'unparsed/1') continue;
  count.events++;
  const rows = entQ.all(e.event_id);
  const ents = rows.map((r) => entText(r.role, r.kind, r.source_id)).filter(Boolean);
  const about = rows.filter((r) => r.role === 'about').map((r) => key(r.kind, r.source_id));
  const plan = rows.filter((r) => r.role === 'plan_step').map((r) => r.source_id);
  const zone = rows.filter((r) => r.role === 'zone').map((r) => r.source_id);
  count.about += about.length; count.plan += plan.length; count.zone += zone.length; count.mention += rows.filter((r) => r.role === 'about' && r.kind === 'mention').length;
  const idx = new MemIndex('.', game);
  idx.add({ id: e.source_event_id, kind: e.kind, t: 1, play: 1, ents, d: JSON.parse(e.payload_json) });
  const r = idx.ev[0];
  const p = placeQ.get(e.event_id);
  if (p) { count.places++; count.tileHow[p.tile_how] = (count.tileHow[p.tile_how] || 0) + 1; count.cellHow[p.cell_how] = (count.cellHow[p.cell_how] || 0) + 1; }
  const mine = {
    tile: p?.tile_how ? [num(p.x), num(p.y)] : null, cell: p?.cell_how ? [num(p.cx), num(p.cy)] : null, about, plan, at: zone[0] ?? '',
    seq: p ? p.committed_sequence === e.committed_sequence : true,
  };
  const js = { tile: r.tile ? [num(r.tile[0]), num(r.tile[1])] : null, cell: r.cell ? [num(r.cell[0]), num(r.cell[1])] : null, about: r.about, plan: r.planKeys || [], at: (r.kind === 'avoid_set' || r.kind === 'avoid_clear') ? r.at : '', seq: true };
  try { assert.deepEqual(mine, js); } catch { diffs.push({ id: e.event_id, member: e.member_id, kind: e.kind, mine, js }); }
}
c.close();
assert.equal(sha(src), before, 'the original database is unchanged');
fs.rmSync(dir, { recursive: true, force: true });
console.log(JSON.stringify({ world: world.slice(0, 8), before: { schema: s3.schema_version, committed: s3.committed_sequence, events: s3.events, entity_rows: s3.ee }, ...count, catalog: active, objectNames: byName.size }));
if (diffs.length) { for (const d of diffs.slice(0, 10)) console.log('DIFF', JSON.stringify(d)); console.log(`MEMRULES MIGRATE FAILED: ${diffs.length} of ${count.events} events differ`); process.exit(1); }
console.log(`MEMRULES MIGRATE CHECKS OK (${count.events} exp events: places, about, plan steps, zones = MemIndex.add)`);
