// memstore-db.mjs — DbStore: one member's records read from the world memory database AIPlayers/<world>/memory.sqlite
// (기억 SQLite 단계 B7, 2026-11-24; design work/2026-11/2026-11-16-기억조회이전/design-v3.md 3.2, design-v2.md 4.1). The
// same contract as FileStore (memstore.mjs): every query, the memory_index, the front and select-retrieve read a DbStore as
// they read a FileStore. Imported only while the read switch memSqlRead is not off (memsql-read.mjs): off, nothing here is
// loaded.
//
// Where each answer comes from (design-v3 3.2):
// - the events (rows, row, byRun, runs, runsByKey, meta, meals, place): the member's exp events in commit order (= the
//   file's order: the mod's main thread -> its feed -> one writer FIFO), each read once into the row cache and turned into
//   the same row the file index makes (MemIndex.add: the payload's meaning — enemies, by, foods, the run summary … — is the
//   same JS; design v2 2.5 "read when needed, never stored"). The relations the writer stored are the database's:
//   the event's things (event_entities roles object / enemy / location / person / mention = the line's ents), what it is
//   about (role about, AIMemRules), the goal keys of a plan (role plan_step) and its place (event_places: the exact tile
//   and the 16-tile cell). Where the writer's relation differs from what the JS reads in the same line, the database's
//   wins and the row is counted (relDiff: E1 / E2 expect 0).
// - known(): the knowledge grants up to the boundary in the known.json shape (design v1 4.2): seen / held kinds by
//   their ObjectID number (static_json, else the game graph's name), each by its own grants (a held kind is not made seen
//   here — known.json's meaning, review 중요-2: view.seen opens a creature's facts and select-retrieve's "no recipe" line), tiles, drops;
//   a kind of no number is left out of the view and counted (unmapped, v1 D4). viewNote (v1 D6): '공개 지식 기록 없음'
//   without any grant, else ''.
// - memPoints(): the current projections read with the boundary — chests v_chest_current, stations and pots
//   v_station_current, ores tile_marks present — as FileStore's points: {kind, id, x, y, fromPotMemory false}, the same
//   order (kind, ObjectID number, x, y). (The database keeps a cooking pot as a station; memory.json's pot list is not
//   told apart: a pot only in memory.json's potId would be a station point here — G3, none in the real data.)
// - mem(), bases(), base(), play (exp_state.json): the files (F), from the file context of the same decision.
// - spatial(), heard(), nearby(), zoneOf() (B11, work/2026-11/2026-11-24-B묶음6-LINKS-DB/design.md 2.1-2.4): the LINKS
//   sections from the database at the same boundary — readSpatial (the projections, the cells, the exit records folded by
//   AITravel's rules, the zones, the rare finds), readHeard (utterances.line_json through the file path's own line reading,
//   this member's audience rows), readNearby (goal_runs and the end's nearby roles). FileStore's shapes and order (sortSpatial).
//
// The boundary S (design v2 4.1): one read transaction at the decision's start takes database_meta.committed_sequence,
// reads every new event, its entities and place, the grants up to S, and the projections (they are updated in place and
// take no S: read in the same transaction, they are as of S). The connection is closed before the model is asked; the
// recall rounds read the store in memory. Row cache key: (database file, member, join-end switch, game) and its
// generation / schema: a changed generation drops the cache (the decision that saw it goes to the files: 'generation').
import { existsSync } from 'node:fs';
import { DatabaseSync } from 'node:sqlite';
import * as kg from '../../../../knowledge/kg.mjs';
import { FileStore, MemIndex, chatLine, chatTake, extraOf, sortSpatial } from '../../../memstore.mjs';
import { talkNames } from '../../../memderive.mjs';
const NOTICE_KEEP = Infinity;   // (every notice is kept now)

// DbStore reads schema 5 only (design v2 2.3: event_places, the roles, the station view; B11 design 2.3: utterances.line_json).
// A schema-4 file is a fallback (schema); the mod migrates it to 5 at its next open.
export const DB_SCHEMA = 6;   // 6 (B11 재검수): utterances.file_line — the heard lines in the file's order
const ENT_ROLES = ['object', 'enemy', 'location', 'person', 'mention'];
const ENT_PREFIX = { object: 'item', enemy: 'enemy', person: 'player' };

// a database entity (role about) -> the key MemIndex.aboutKey gives the same about key
function aboutKeyOf(index, kind, source, oid) {
  if (kind === 'object_kind') return index.game?.byName.get(source) || (Number.isFinite(oid) ? `o:${oid}` : `n:${source}`);
  if (kind === 'player_name') return `p:${source}`;
  if (kind === 'biome') return `area:${source}`;
  return source;   // mention: the key as written (o:<n> not known, n:<name> not a kind, area:<not a biome>)
}
const same = (a, b) => (a == null && b == null) || (Array.isArray(a) && Array.isArray(b) && a.length === b.length && a.every((x, i) => x === b[i]));
const num = (v) => (v == null ? null : Number(v));

// The file index's rows and maps, filled from database rows (refresh never reads a file).
export class DbIndex extends MemIndex {
  refresh() { return this; }
  // B11 (design 2.4): the zone an avoid_set / avoid_clear row is about (role zone: the avoid_zone's place as written), else null
  zoneOf(r) { return this.zones?.get(r) ?? null; }
  reset() {
    super.reset();
    this.zones = new WeakMap();
    this.seq = 0;   // the committed_sequence read up to
    this.relDiff = 0; this.relDiffs = [];
    // the gap check (design v1 4.4) over every exp event with a source id, join-end ones too, in commit order
    this.chk = { n: 0, first: null, last: null, holes: [] };
  }

  // one exp event row of the database with its relations: {sid, sess, t, play, kind, run, src, schema, payload, ents,
  // about [keys], plan [keys], place {x, y, cx, cy} | null}
  addDb(e) {
    if (e.sid != null) this.#check(e);
    if (e.schema === 'unparsed/1' || e.sid == null) return;   // the file drops a line it cannot parse; an event without id is not read (v1 4.1)
    let d; try { d = JSON.parse(e.payload); } catch { return; }
    const n = this.ev.length;
    this.add({ id: e.sid, sess: e.sess ?? undefined, t: e.t ?? 0, play: e.play ?? 0, kind: e.kind, run: e.run ?? null, src: e.src ?? undefined, ents: e.ents, d });
    if (this.ev.length === n) return;
    const r = this.ev[n];
    if (e.zone) this.zones.set(r, e.zone);
    // the writer's relations (W1, AIMemRules) in place of the JS reading of the same line
    const about = [];
    for (const k of e.about) if (k && !r.keys.includes(k) && !about.includes(k)) about.push(k);
    const tile = e.place && e.place.x != null ? [e.place.x, e.place.y] : null;
    const cell = e.place && e.place.cx != null ? [e.place.cx, e.place.cy] : null;
    const plan = r.kind === 'plan_result' ? e.plan : undefined;
    const diff = [];
    if (!same(about, r.about)) diff.push('about');
    if (!same(tile, r.tile)) diff.push('tile');
    if (!same(cell, r.cell)) diff.push('cell');
    if (plan !== undefined && !same(plan, r.planKeys)) diff.push('plan');
    if (!diff.length) return;
    this.relDiff++;
    if (this.relDiffs.length < 20) this.relDiffs.push({ id: r.id, kind: r.kind, diff, js: { about: r.about, tile: r.tile, cell: r.cell, plan: r.planKeys }, db: { about, tile, cell, plan } });
    const pop = (map, keys) => { for (const k of keys) { const l = map.get(k); if (l && l.at(-1) === n) { l.pop(); if (!l.length) map.delete(k); } } };
    const push = (map, keys) => { for (const k of keys) { if (!map.has(k)) map.set(k, []); map.get(k).push(n); } };
    if (diff.includes('about')) {
      pop(this.byEnt, r.about.filter((k) => !r.keys.includes(k)));
      r.about = about;
      push(this.byEnt, about);
      // the names found in the words leave out the event's keys and its about keys (MemIndex.add)
      if (r.named) { pop(this.byNamed, r.named); r.named = talkNames(this.game, r.text).filter((k) => !r.keys.includes(k) && !r.about.includes(k)); push(this.byNamed, r.named); }
      if (r.selfNamed) {
        pop(this.bySelfNamed, r.selfNamed);
        const said = r.kind === 'chat' ? [r.text] : r.kind === 'plan_result' ? [r.why, r.say] : [r.text, typeof d.say === 'string' ? d.say : ''];
        r.selfNamed = [...new Set(said.flatMap((x) => talkNames(this.game, x)))].filter((k) => !r.keys.includes(k) && !r.about.includes(k));
        push(this.bySelfNamed, r.selfNamed);
      }
    }
    if (diff.includes('tile') || diff.includes('cell')) { r.tile = tile; r.cell = cell; }
    if (diff.includes('plan')) { pop(this.byPlanKey, r.planKeys); r.planKeys = plan; push(this.byPlanKey, plan); }
  }

  // design v1 4.4 (B8): the first event is the join's session_start (B1, pre_b1), each next id is the last + 1. A step of
  // +2 onto a session_start is a hole the reader may excuse when the file's line at the missing id says why (memsql-read
  // holeExcused); anything else, a step back included, is a hole (gap)
  #check(e) {
    const c = this.chk, cur = { sid: e.sid, kind: e.kind, sess: e.sess ?? '', seq: e.seq };
    c.n++;
    if (!c.first) c.first = cur;
    const p = c.last;
    if (p && e.sid !== p.sid + 1) c.holes.push({ from: p.sid + 1, to: e.sid - 1, prev: p, next: cur, back: e.sid <= p.sid });
    if (!p || e.sid > p.sid) c.last = cur;   // a step back (an id used again) is one hole; the check goes on from the highest id
  }
}

// ---------------------------------------------------------------- the row cache and the read at a decision's start

const caches = new Map();   // `${file}|${member}|${joinEnd}` -> {generation, schema, game, index (DbIndex), grants}

function stmt(db, sql) { return db.prepare(sql); }

// The exp events after the cache's end up to S, with their entity rows and place, into the index.
function readEvents(db, c, member, S) {
  const evs = stmt(db, `SELECT e.event_id, e.session_id, e.source_event_id, e.kind, e.run_id, e.src, e.occurred_utc, e.play, e.payload_schema, e.payload_json, e.committed_sequence,
      p.x, p.y, p.cx, p.cy
    FROM events e LEFT JOIN event_places p ON p.event_id = e.event_id
    WHERE e.scope = 'member' AND e.member_id = ? AND e.source = 'exp' AND e.committed_sequence > ? AND e.committed_sequence <= ?
    ORDER BY e.committed_sequence, e.event_id`).all(member, c.index.seq, S);
  if (!evs.length) { c.index.seq = S; return 0; }
  const rel = new Map();
  for (const r of stmt(db, `SELECT ee.event_id, ee.role, en.kind, en.source_id, json_extract(en.static_json, '$.object_id') AS oid
      FROM events e JOIN event_entities ee ON ee.event_id = e.event_id JOIN entities en ON en.entity_id = ee.entity_id
      WHERE e.scope = 'member' AND e.member_id = ? AND e.source = 'exp' AND e.committed_sequence > ? AND e.committed_sequence <= ?
        AND ee.role IN ('object', 'enemy', 'location', 'person', 'mention', 'about', 'plan_step', 'zone')
      ORDER BY ee.event_id, ee.ord`).all(member, c.index.seq, S)) {
    const id = Number(r.event_id);
    let x = rel.get(id); if (!x) rel.set(id, x = { ents: [], about: [], plan: [], zone: null });
    if (ENT_ROLES.includes(r.role)) x.ents.push(`${ENT_PREFIX[r.role] || (r.kind === 'biome' ? 'area' : r.kind === 'cell16' ? 'cell' : r.kind)}:${r.source_id}`);
    else if (r.role === 'about') x.about.push(aboutKeyOf(c.index, r.kind, r.source_id, num(r.oid)));
    else if (r.role === 'zone') x.zone ??= r.source_id;   // B11 (design 2.4): kept apart from the ents (no JS reading to compare with)
    else x.plan.push(r.source_id);
  }
  for (const e of evs) {
    const x = rel.get(Number(e.event_id)) || { ents: [], about: [], plan: [], zone: null };
    c.index.addDb({ sid: num(e.source_event_id), sess: e.session_id, t: num(e.occurred_utc), play: num(e.play), kind: e.kind, run: e.run_id, src: e.src,
      schema: e.payload_schema, payload: e.payload_json, seq: Number(e.committed_sequence), ents: x.ents, about: x.about, plan: x.plan, zone: x.zone,
      place: e.x == null && e.cx == null ? null : { x: num(e.x), y: num(e.y), cx: num(e.cx), cy: num(e.cy) } });
  }
  c.index.seq = S;
  return evs.length;
}

// The grants up to S (append only: read on from the last one) -> known.json's shape and the view (design v1 4.2)
function readKnown(db, c, member, S, game) {
  const g = c.grants;
  for (const r of stmt(db, `SELECT g.grant_id, g.grant_type, g.known_utc, g.known_sequence, e.kind, e.source_id, json_extract(e.static_json, '$.object_id') AS oid
      FROM knowledge_grants g JOIN entities e ON e.entity_id = g.target_entity
      WHERE g.member_id = ? AND g.known_sequence > ? AND g.known_sequence <= ? ORDER BY g.known_sequence, g.grant_id`).all(member, g.seq, S)) {
    g.n++;
    const t = r.known_utc == null ? 0 : Number(r.known_utc);
    if (r.kind === 'object_kind' && (r.grant_type === 'seen' || r.grant_type === 'held')) {
      let id = num(r.oid);
      if (!Number.isFinite(id)) { const k = game?.byName.get(r.source_id); id = k ? +k.slice(2) : null; }
      if (!Number.isFinite(id)) { g.unmapped.add(r.source_id); continue; }
      if (r.grant_type === 'seen') { if (!g.seen.has(id)) g.seen.set(id, t); }
      else if (!g.held.has(id)) g.held.set(id, t);   // review 중요-2 (HEAD): held stays held — seen only by its own grant, as known.json (AIKnowledge.Held feeds its Seen grant itself; Prefill's held-only kinds stay unseen)
    } else if (r.kind === 'tile_kind' && r.grant_type === 'tile') { if (!g.tiles.includes(r.source_id)) g.tiles.push(r.source_id); }
    else if (r.kind === 'drop_pair' && r.grant_type === 'drop') {
      const [s, i] = String(r.source_id).split(':').map(Number);
      if (Number.isFinite(s) && Number.isFinite(i) && !g.drops.some((x) => x[0] === s && x[1] === i)) g.drops.push([s, i]);
    }
  }
  g.seq = S;
  const sig = `${g.n}|${g.seen.size}|${g.held.size}|${g.tiles.length}|${g.drops.length}`;
  if (g.known && g.sig === sig && g.game === game) return g.known;
  const input = { seenId: [...g.seen.keys()], seenAt: [...g.seen.values()], heldId: [...g.held.keys()], heldAt: [...g.held.values()],
    tiles: [...g.tiles], dropSrc: g.drops.map((x) => x[0]), dropItem: g.drops.map((x) => x[1]) };
  g.known = { seen: new Map(g.seen), held: new Map(g.held), input, view: game ? kg.openView(game, input) : null, viewNote: g.n ? '' : '공개 지식 기록 없음' };
  g.sig = sig; g.game = game;
  return g.known;
}

// the current chests, stations and ores (projections; read with S in the same transaction) as FileStore's points, and
// beside them each point's last look (unix s) and whether the attach snapshot made it (G3: memsql-read.mjs)
// B13 세 번째 실기 고침 3: a chest's newest contents of another instance on its tile (v_chest_alternatives' MAX) from that same
// materialized c — the view v_chest_alternatives joins v_chest_current again, so it ran the per-tile co-routine inside its
// observation loop once more (16.8 ms of 1 row for gemini at 483 observations in round 4; 0.4 ms this way)
// B13 재실기 R2 고침 4: the current view read once for the member (MATERIALIZED) — joined as it is, SQLite ran the view's
// "last look per tile" co-routine again for every observation of the member (quadratic: 13 ms of 9 rows at 171 observations)
export const CUR = (view) => `WITH c AS MATERIALIZED (SELECT * FROM ${view} WHERE member_id = ?)`;
function readPoints(db, member, game) {
  const idOf = (oid, name) => { if (oid != null && Number.isFinite(Number(oid))) return Number(oid); const k = game?.byName.get(name); return k ? +k.slice(2) : null; };
  const points = [], times = new Map();
  const put = (p, t, snapshot) => { points.push(p); times.set(`${p.kind}|${p.id}|${p.x},${p.y}`, { t: t == null ? 0 : Number(t), snapshot: !!snapshot }); };
  const things = (view, kind) => {
    for (const r of stmt(db, `${CUR(view)} SELECT c.x, c.y, en.name, k.source_id AS kname, json_extract(k.static_json, '$.object_id') AS oid, o.observed_utc AS t, o.via
        FROM c JOIN entities en ON en.entity_id = c.entity_id JOIN observations o ON o.observation_id = c.last_oid
        LEFT JOIN entity_links l ON l.member_id = '' AND l.from_entity = c.entity_id AND l.relation = 'instance_of'
        LEFT JOIN entities k ON k.entity_id = l.to_entity AND k.kind = 'object_kind'
        WHERE c.member_id = ?`).all(member, member)) {
      const id = idOf(r.oid, r.kname ?? r.name);
      if (id != null && r.x != null && r.y != null) put({ kind, id, x: Number(r.x), y: Number(r.y), fromPotMemory: false }, r.t, r.via === 'attach_snapshot');
    }
  };
  things('v_chest_current', 'chest');
  things('v_station_current', 'station');
  for (const r of stmt(db, `SELECT t.x, t.y, k.source_id AS kname, json_extract(k.static_json, '$.object_id') AS oid, t.last_seen_utc AS t, ce.kind AS ckind FROM tile_marks t
      LEFT JOIN entities k ON k.entity_id = t.what_entity LEFT JOIN events ce ON ce.event_id = t.change_event
      WHERE t.member_id = ? AND t.mark = 'ore' AND t.state = 'present'`).all(member)) {
    const id = r.kname == null ? 0 : idOf(r.oid, r.kname);   // an ore of no kind (ObjectID.None) is 0, as memory.json writes it
    if (id != null) put({ kind: 'ore', id, x: Number(r.x), y: Number(r.y), fromPotMemory: false }, r.t, r.ckind === 'state_snapshot');
  }
  points.sort((a, b) => (a.kind < b.kind ? -1 : a.kind > b.kind ? 1 : 0) || a.id - b.id || a.x - b.x || a.y - b.y);
  return { points, times };
}

// B13 재실기 R2 (HEAD 2026-11-24): what the database knows gone now and since when — a station / chest tile whose last look is an
// absence, an ore / water / farm tile mark gone — as `${kind}|${ObjectID number}|x,y` -> unix s (fix2-review 사소-4: the kind too;
// '' when the absence names none — water, a plot, a chest tile seen empty). G3 / G4: a thing the files still have, gone in the
// database after the file's last save, is db_ahead (memsql-read.mjs aheadJudge)
function readGone(db, member, game) {
  const idOf = (oid, name) => { if (oid != null && Number.isFinite(Number(oid))) return Number(oid); const k = name != null ? game?.byName.get(name) : null; return k ? +k.slice(2) : ''; };
  const m = new Map();
  for (const view of ['v_station_obs', 'v_chest_obs']) {
    const kind = view === 'v_station_obs' ? 'station' : 'chest';
    for (const r of stmt(db, `SELECT o.x, o.y, o.observed_utc AS t, k.source_id AS kname, json_extract(k.static_json, '$.object_id') AS oid FROM ${view} o
        JOIN (SELECT occupancy_key, MAX(observation_id) AS oid FROM ${view} WHERE member_id = ? AND occupancy_key IS NOT NULL GROUP BY occupancy_key) l ON l.oid = o.observation_id
        LEFT JOIN entity_links li ON li.member_id = '' AND li.from_entity = o.entity_id AND li.relation = 'instance_of'
        LEFT JOIN entities k ON k.entity_id = li.to_entity AND k.kind = 'object_kind'
        WHERE o.aspect = 'absence'`).all(member)) if (r.x != null && r.y != null) m.set(`${kind}|${r.kname == null && r.oid == null ? '' : idOf(r.oid, r.kname)}|${Number(r.x)},${Number(r.y)}`, Number(r.t || 0));
  }
  for (const r of stmt(db, `SELECT t.mark, t.x, t.y, t.change_utc AS t, k.source_id AS kname, json_extract(k.static_json, '$.object_id') AS oid FROM tile_marks t
      LEFT JOIN entities k ON k.entity_id = t.what_entity WHERE t.member_id = ? AND t.state = 'gone' AND t.mark IN ('ore', 'water', 'farm')`).all(member))
    m.set(`${r.mark}|${r.mark === 'ore' ? (r.kname == null ? 0 : idOf(r.oid, r.kname)) : ''}|${Number(r.x)},${Number(r.y)}`, Number(r.t || 0));
  return m;
}

// ---------------------------------------------------------------- B11: the LINKS sections' sources (design work/2026-11/
// 2026-11-24-B묶음6-LINKS-DB/design.md 2.1-2.4; design-v3 3.4). Read in the decision's one read transaction (the boundary S).

const EXIT_KEY = /^g:(-?\d+),(-?\d+):([EWNS])$/;
export const EXIT_PLACEHOLDER = '결과 확인 전에 기록이 끊김';   // AITravel.NoteExitTaken's outcome of a take with no result yet
export const MAX_EXIT_RECORDS = 2000;                          // AITravel.MaxExitRecords (TrimExits)
const jp = (s) => { try { return JSON.parse(s); } catch { return null; } };

// The exit records as travel-memory.json holds them (B11, HEAD: H2 / H3 / H4 removed): the member's latest part-travel
// snapshot (the game's records then, whole) and after it every exit_taken / exit_result event, by AITravel's own rules —
// a take makes the record (outcome the placeholder) when there is none, then visits + 1 and seq = ++ExitSeq; a result of an
// exit with no record changes nothing, an aborted one of 0 steps only over the placeholder, else outcome, steps and
// seq = ++ExitSeq. Exported for the tests (the rule table against the C#).
export function foldExits(events, max = MAX_EXIT_RECORDS) {
  let recs = new Map(), counter = 0;
  for (const e of events) {
    const d = typeof e.payload === 'string' ? jp(e.payload) : e.payload;
    if (!d) continue;
    if (e.kind === 'state_snapshot') {
      if (d.part !== 'travel') continue;
      recs = new Map(); counter = Number(d.exit_seq) || 0;
      for (const x of Array.isArray(d.exits) ? d.exits : []) if (Array.isArray(x) && typeof x[0] === 'string') recs.set(x[0], { outcome: String(x[1] ?? ''), steps: +x[2] || 0, visits: +x[3] || 0, seq: +x[4] || 0 });
    } else if (e.kind === 'exit_taken') {
      const key = String(d.key || ''); if (!key) continue;
      let r = recs.get(key);
      if (!r) {
        recs.set(key, r = { outcome: EXIT_PLACEHOLDER, steps: 0, visits: 0, seq: 0 });
        while (recs.size > max) { let oldest = null, seq = Infinity; for (const [k, v] of recs) if (v.seq < seq) { seq = v.seq; oldest = k; } recs.delete(oldest); }
      }
      r.visits++; r.seq = ++counter; if (e.t != null) r.t = Number(e.t);
    } else if (e.kind === 'exit_result') {
      const r = recs.get(String(d.key || ''));
      if (!r) continue;
      const steps = +d.steps || 0;
      if (d.aborted === true && steps === 0 && r.outcome !== EXIT_PLACEHOLDER) continue;
      r.outcome = String(d.outcome ?? ''); r.steps = steps; r.seq = ++counter; if (e.t != null) r.t = Number(e.t);
    }
  }
  const out = [];
  // out.at (not part of the records: an array's own property, never serialised): key -> the time of the newest event that
  // changed it after the snapshot (G4's H8 window: travel-memory.json is saved every 10 s)
  out.at = new Map();
  for (const [key, r] of recs) { const m = EXIT_KEY.exec(key); if (m) { out.push({ key, x: +m[1], y: +m[2], dir: m[3], outcome: r.outcome, steps: r.steps, visits: r.visits, seq: r.seq }); if (r.t != null) out.at.set(key, r.t); } }
  return out;
}

// the spatial lists in FileStore.spatial's shape (memstore.mjs memSpatial; design 2.1, 2.2), ordered by the same sortSpatial
function readSpatial(db, member, game, S) {
  const idOf = (oid, name) => { if (oid != null && Number.isFinite(Number(oid))) return Number(oid); const k = game?.byName.get(name); return k ? +k.slice(2) : null; };
  const T = (v) => (v == null ? 0 : Number(v));
  // 놓음 이어짐 (design 2.1): placed when any instance of the same kind seen on the tile since its last absence has the placed role
  // on an event of this member (an instance node is the world's: another member's placing is not this one's)
  // (fix3-review 중요-1: the newest placing event's time — placed = it is not NULL, the same truth as the EXISTS of before)
  const placedSql = (obsView) => `(SELECT MAX(COALESCE(pv.occurred_utc, 0)) FROM ${obsView} o2 JOIN entity_links l2 ON l2.member_id = '' AND l2.from_entity = o2.entity_id AND l2.relation = 'instance_of' AND l2.to_entity = k.entity_id
      JOIN event_entities pe ON pe.entity_id = o2.entity_id AND pe.role = 'placed' JOIN events pv ON pv.event_id = pe.event_id AND pv.member_id = c.member_id
      WHERE o2.member_id = c.member_id AND o2.occupancy_key = c.occupancy_key AND o2.observation_id > c.gone_oid)`;
  const stations = [];
  // (fix3-review 중요-1) the time of the database event that set each field a comparison may find different — never serialised
  const changeAt = new Map(), at = (kind, id, x, y, o) => changeAt.set(`${kind}|${id}|${x},${y}`, o);
  for (const r of stmt(db, `${CUR('v_station_current')} SELECT c.x, c.y, en.name, k.source_id AS kname, json_extract(k.static_json, '$.object_id') AS oid, c.observed_utc AS t, ${placedSql('v_station_obs')} AS placed
      FROM c JOIN entities en ON en.entity_id = c.entity_id
      LEFT JOIN entity_links l ON l.member_id = '' AND l.from_entity = c.entity_id AND l.relation = 'instance_of'
      LEFT JOIN entities k ON k.entity_id = l.to_entity AND k.kind = 'object_kind'
      WHERE c.member_id = ?`).all(member, member)) {
    const id = idOf(r.oid, r.kname ?? r.name);
    if (id != null && r.x != null && r.y != null) { stations.push({ kind: 'station', id, key: `o:${id}`, x: Number(r.x), y: Number(r.y), seen: T(r.t), placed: r.placed != null }); at('station', id, Number(r.x), Number(r.y), { placed: r.placed == null ? null : Number(r.placed) }); }
  }
  const ores = [];
  for (const r of stmt(db, `SELECT t.x, t.y, k.source_id AS kname, json_extract(k.static_json, '$.object_id') AS oid, t.last_seen_utc AS t FROM tile_marks t
      LEFT JOIN entities k ON k.entity_id = t.what_entity WHERE t.member_id = ? AND t.mark = 'ore' AND t.state = 'present'`).all(member)) {
    const id = r.kname == null ? 0 : idOf(r.oid, r.kname);
    if (id != null) ores.push({ kind: 'ore', id, key: `o:${id}`, x: Number(r.x), y: Number(r.y), seen: T(r.t), placed: false });
  }
  const chests = [];
  const items = db.prepare(`SELECT i.amount AS n, k.source_id AS kname, json_extract(k.static_json, '$.object_id') AS oid FROM observation_items i JOIN entities k ON k.entity_id = i.kind_entity WHERE i.observation_id = ? ORDER BY i.slot`);
  const look = db.prepare('SELECT observed_utc, slots, free FROM observations WHERE observation_id = ?');
  for (const r of stmt(db, `${CUR('v_chest_current')}, alt AS MATERIALIZED (SELECT c.occupancy_key, MAX(a.observation_id) AS m FROM c JOIN v_chest_obs a ON a.member_id = c.member_id AND a.occupancy_key = c.occupancy_key
        AND a.aspect = 'contents' AND a.entity_id <> c.entity_id AND a.observation_id > c.gone_oid GROUP BY c.occupancy_key)
      SELECT c.x, c.y, en.name, k.source_id AS kname, json_extract(k.static_json, '$.object_id') AS oid, lo.observed_utc AS t, lo.slots AS ls, lo.free AS lf, lo.aspect AS la, c.contents_oid AS co,
        (SELECT alt.m FROM alt WHERE alt.occupancy_key = c.occupancy_key) AS alt, ${placedSql('v_chest_obs')} AS placed
      FROM c JOIN entities en ON en.entity_id = c.entity_id JOIN observations lo ON lo.observation_id = c.last_oid
      LEFT JOIN entity_links l ON l.member_id = '' AND l.from_entity = c.entity_id AND l.relation = 'instance_of'
      LEFT JOIN entities k ON k.entity_id = l.to_entity AND k.kind = 'object_kind'
      WHERE c.member_id = ?`).all(member, member)) {
    const id = idOf(r.oid, r.kname ?? r.name);
    if (id == null || r.x == null || r.y == null) continue;
    const cid = r.co ?? r.alt, ch = { kind: 'chest', id, key: `o:${id}`, x: Number(r.x), y: Number(r.y), seen: T(r.t), placed: r.placed != null, opened: 0, slots: 0, free: 0, items: [] };
    const chAt = { placed: r.placed == null ? null : Number(r.placed), opened: null, slots: null };
    at('chest', id, Number(r.x), Number(r.y), chAt);
    // the slots of the last look when it has them, else the contents'. B13 네 번째 실기: when that last look IS a contents look (the
    // chest just opened: last_oid = contents_oid — gemini rep4·44·45·46) the look that gave slots / free is that opening: its
    // time. A look of another aspect (the snapshot's presence) has no change time: a difference there is a mismatch
    if (r.ls != null) { ch.slots = T(r.ls); ch.free = T(r.lf); if (r.la === 'contents') chAt.slots = T(r.t); }
    if (cid != null) {
      const o = look.get(cid);
      ch.opened = T(o?.observed_utc);
      chAt.opened = ch.opened;
      if (r.ls == null) { ch.slots = T(o?.slots); ch.free = T(o?.free); chAt.slots = ch.opened; }
      for (const it of items.all(cid)) { const k = idOf(it.oid, it.kname); if (k != null && Number(it.n) > 0) ch.items.push({ key: `o:${k}`, n: Number(it.n) }); }
      ch.items.sort((a, b) => b.n - a.n || +a.key.slice(2) - +b.key.slice(2));
      if (r.co == null) ch.unconfirmed = true;   // H1: the contents of another instance on the tile (maybe the same chest)
    }
    chests.push(ch);
  }
  const marks = (mark, col) => stmt(db, `SELECT x, y, ${col} AS t FROM tile_marks WHERE member_id = ? AND mark = ? AND state = 'present'`).all(member, mark).map((r) => ({ x: Number(r.x), y: Number(r.y), t: T(r.t) }));
  const farm = marks('farm', 'change_utc'), water = marks('water', 'last_seen_utc');
  // (B13 fix-review 중요-1: each cell's first time beside the sets — G4's db_ahead window, cellTimes())
  const cellAt = new Map();
  const cells = (state) => { const s = new Set(); for (const r of stmt(db, `SELECT cx, cy, first_utc FROM spatial_cells WHERE member_id = ? AND cell_size = 1 AND coord_sys = 'world' AND state = ? AND first_sequence <= ?`).all(member, state, S)) { s.add(`${r.cx},${r.cy}`); if (r.first_utc != null) cellAt.set(`${state}|${r.cx},${r.cy}`, Number(r.first_utc)); } return s; };
  const seen = cells('seen');
  // B11 review 사소-1: the member's last travel snapshot (up to S) and the takes / results after it only — never every snapshot
  const lastTravel = db.prepare(`SELECT MAX(event_id) AS id FROM events WHERE member_id = ? AND source = 'mem' AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'travel' AND committed_sequence <= ?`).get(member, S)?.id ?? 0;
  const exits = foldExits(stmt(db, `SELECT kind, payload_json AS payload, occurred_utc AS t FROM events WHERE member_id = ? AND source = 'mem' AND committed_sequence <= ?
      AND (event_id = ? OR (event_id > ? AND kind IN ('exit_taken', 'exit_result'))) ORDER BY committed_sequence, event_id`).all(member, S, lastTravel, lastTravel));
  // avoid: per zone its newest zone event (exp avoid_set / avoid_clear, the snapshot's avoid_set) up to S, in force when avoid_set
  const avoid = [];
  for (const r of stmt(db, `SELECT e.kind, e.payload_json AS p FROM entities z JOIN event_entities ee ON ee.entity_id = z.entity_id AND ee.role = 'zone'
      JOIN events e ON e.event_id = ee.event_id
      WHERE z.kind = 'avoid_zone' AND z.scope = ? AND e.member_id = ? AND e.committed_sequence <= ?
        AND e.event_id = (SELECT MAX(e2.event_id) FROM event_entities ee2 JOIN events e2 ON e2.event_id = ee2.event_id WHERE ee2.entity_id = z.entity_id AND ee2.role = 'zone' AND e2.member_id = ? AND e2.committed_sequence <= ?)`).all(`member:${member}`, member, S, member, S)) {
    if (r.kind !== 'avoid_set') continue;
    const d = jp(r.p); if (!d) continue;
    const xy = Array.isArray(d.tile) ? d.tile : Array.isArray(d.xy) ? d.xy : null;   // R5: a named place's tile is xy (the snapshot's)
    if (!xy || !Number.isFinite(+xy[0]) || !Number.isFinite(+xy[1])) continue;
    avoid.push({ x: +xy[0], y: +xy[1], r: +d.r || 0, why: String(d.why || ''), set: +d.set || 0 });
  }
  // finds now (design 2.2-a; core-tests FindsNowSql), findsKept (2.2-c), noDamage (2.2-b)
  const finds = [];
  for (const r of stmt(db, `WITH last AS (
      SELECT o.entity_id, MAX(o.observation_id) AS oid FROM observations o JOIN entities e ON e.entity_id = o.entity_id AND e.kind = 'find'
      WHERE o.member_id = ?1 AND o.committed_sequence <= ?2 GROUP BY o.entity_id)
    SELECT json_extract(k.static_json, '$.object_id') AS oid, k.source_id AS kname, o.x, o.y, o.span_w AS w, o.span_h AS h,
      (SELECT MIN(p.observed_utc) FROM observations p WHERE p.member_id = ?1 AND p.entity_id = o.entity_id AND p.aspect = 'presence' AND p.committed_sequence <= ?2
         AND p.observation_id > COALESCE((SELECT MAX(a.observation_id) FROM observations a WHERE a.member_id = ?1 AND a.entity_id = o.entity_id AND a.aspect = 'absence' AND a.committed_sequence <= ?2), 0)) AS first,
      o.observed_utc AS seen,
      (SELECT MIN(p.observed_utc) FROM observations p WHERE p.member_id = ?1 AND p.entity_id = o.entity_id AND p.aspect = 'presence' AND p.committed_sequence <= ?2
         AND p.observation_id > MAX(COALESCE((SELECT MAX(a.observation_id) FROM observations a WHERE a.member_id = ?1 AND a.entity_id = o.entity_id AND a.aspect = 'absence' AND a.committed_sequence <= ?2), 0),
           COALESCE((SELECT MAX(d.observation_id) FROM observations d WHERE d.member_id = ?1 AND d.entity_id = o.entity_id AND d.aspect = 'presence' AND d.committed_sequence <= ?2
             AND (d.span_w IS NOT o.span_w OR d.span_h IS NOT o.span_h)), 0))) AS sized
    FROM last l JOIN observations o ON o.observation_id = l.oid
    JOIN entity_links li ON li.from_entity = o.entity_id AND li.relation = 'instance_of' JOIN entities k ON k.entity_id = li.to_entity
    WHERE o.aspect = 'presence'`).all(member, S)) {
    const id = idOf(r.oid, r.kname);
    if (id != null) { finds.push({ kind: 'find', id, key: `o:${id}`, x: Number(r.x), y: Number(r.y), w: Math.max(1, T(r.w)), h: Math.max(1, T(r.h)), first: T(r.first), seen: T(r.seen), placed: false }); at('find', id, Number(r.x), Number(r.y), { first: T(r.first), size: r.sized == null ? null : T(r.sized) }); }   // (size: its first look with this size since the absence — B13 네 번째 실기 훑기)
  }
  const kept = db.prepare(`SELECT EXISTS(SELECT 1 FROM observations o JOIN entities e ON e.entity_id = o.entity_id AND e.kind = 'find' WHERE o.member_id = ? AND o.committed_sequence <= ?) AS a,
      (SELECT json_extract(payload_json, '$.finds_kept') FROM events WHERE member_id = ? AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'memory' AND committed_sequence <= ? ORDER BY event_id DESC LIMIT 1) AS b`).get(member, S, member, S);
  const noDamage = [], ndAt = new Map();
  for (const r of stmt(db, `SELECT json_extract(payload_json, '$.id') AS id, json_extract(payload_json, '$.tile[0]') AS x, json_extract(payload_json, '$.tile[1]') AS y, json_extract(payload_json, '$.seen') AS t
      FROM events WHERE member_id = ? AND source = 'mem' AND kind = 'no_damage' AND committed_sequence <= ? ORDER BY event_id`).all(member, S)) {
    const k = `${r.id}|${r.x},${r.y}`, t = T(r.t), at = ndAt.get(k);
    if (at) { if (t > at.t) at.t = t; continue; }
    const n = { id: Number(r.id), x: Number(r.x), y: Number(r.y), t }; ndAt.set(k, n); noDamage.push(n);
  }
  const exitAt = exits.at;
  const sp = sortSpatial({ stations, ores, chests, farm, water, seen, exits, avoid, finds, findsKept: !!kept?.a || Number(kept?.b) === 1, noDamage });
  sp.exits.at = exitAt;
  Object.defineProperty(sp, 'cellAt', { value: cellAt, enumerable: false });
  Object.defineProperty(sp, 'changeAt', { value: changeAt, enumerable: false });   // not part of the lists (never copied or serialised)
  return sp;
}

// The heard lines (design 2.3): every utterance up to S as its chat file line (line_json) through the file path's own
// chatTake / chatLine / extraOf, in commit order (= the file's: one writer FIFO, Wrote before the append), read on from the
// cache's end; the member's audience rows say which it heard (the file path's time line rule, D2), its play then from the
// line (plays[me], else play when play_of is it), else the row's. preLine: an utterance this member heard has no line_json (a
// row from before schema 5: the heard decision answers from the files, pre_line).
// B11 재검수 (review-2 사소-1, HEAD 2026-11-24): the order is the lines' place in chat.jsonl, never their clock — file_line
// (schema 6: an attach snapshot's talk part numbers every line up to the file's size then), and after every numbered line the
// ones not numbered yet in commit order (written live after the last talk part: W9 hands them over in the file's order). So a
// clock set back or a tie in one second keeps the file's order, and so does which notices the 2000 cap keeps. A talk part
// committed since the last read (it numbers and puts in lines before ones already read) makes the list read again from the start.
function readHeard(db, c, member, S) {
  const fresh = (ver) => ({ seq: 0, c: { offset: 0, lines: [], extra: [], ids: new Set() }, aud: new Map(), preLine: 0, ver });
  let u = c.utt ??= fresh(0);
  const q = (from) => stmt(db, `SELECT utterance_id, line_json FROM utterances WHERE committed_sequence > ? AND committed_sequence <= ? ORDER BY file_line IS NULL, file_line, committed_sequence, rowid`).all(from, S);
  const talkSince = u.seq > 0 && db.prepare(`SELECT EXISTS(SELECT 1 FROM events WHERE kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk' AND committed_sequence > ? AND committed_sequence <= ?) AS x`).get(u.seq, S).x === 1;
  if (talkSince) u = c.utt = fresh(u.ver + 1);
  const rows = q(u.seq);
  for (const r of rows) if (r.line_json != null) chatTake(u.c, r.line_json);
  const aud = stmt(db, `SELECT a.utterance_id AS id, a.play, u.line_json IS NULL AS nul FROM utterance_audience a JOIN utterances u ON u.utterance_id = a.utterance_id
      WHERE a.member_id = ? AND a.committed_sequence > ? AND a.committed_sequence <= ?`).all(member, u.seq, S);
  for (const a of aud) { if (!u.aud.has(a.id)) u.aud.set(a.id, a.play == null ? null : Number(a.play)); if (a.nul) u.preLine++; }
  if (rows.length || aud.length) u.ver++;
  u.seq = S;
  return u;
}
// chatinc (memsql 읽기 기본 켬 준비 2.6, HEAD 2026-11-25): the member's last talk part up to S says its read of chat.jsonl is not
// done (cursor.done false: the first read of a long file goes in chunks, AIMemApply.Talk) — its heard lines are the file's
// first part only: "<bytes>/<to>" (memsql-read: the decision from the files, talk_pending), else null
function readTalkPending(db, member, S) {
  const t = stmt(db, `SELECT json_extract(payload_json, '$.cursor.done') AS done, json_extract(payload_json, '$.cursor.bytes') AS b, json_extract(payload_json, '$.cursor.to') AS t FROM events
      WHERE member_id = ? AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk' AND committed_sequence <= ? ORDER BY event_id DESC LIMIT 1`).get(member, S);
  return t && t.done === 0 ? `${t.b}/${t.t}` : null;
}
function heardOfDb(u, member) {
  if (u.raw && u.raw.ver === u.ver) return u.raw.v;
  const c = u.c, playOf = (h) => {
    const pv = h.plays[member];
    if (pv != null && pv !== '' && Number.isFinite(+pv) && +pv >= 0) return +pv;
    if (h.playOf === member && h.play >= 0) return h.play;
    const a = u.aud.get(h.id); return a == null ? null : a;
  };
  const lines = [];
  let lastT = 0;
  for (const [n, h] of c.lines.entries()) { if (h.t > lastT) lastT = h.t; if (u.aud.has(h.id)) lines.push({ h, n, play: playOf(h) }); }
  let ex = null;
  const v = {
    lines, lastT, extraCount: c.extra.length,
    extra: () => ex || (ex = extraOf(c).map((h, n) => ({ h, n })).filter(({ h }) => u.aud.has(h.id)).map(({ h, n }) => ({ h, n, play: playOf(h) }))),
    extraFrom: () => { let m = null; for (const h of extraOf(c)) if (h.t > 0 && (m == null || h.t < m)) m = h.t; return m; },
    lost: () => (c.extraLost || 0) + Math.max(0, c.extra.length - NOTICE_KEEP),
    notices: () => extraOf(c),   // every kept game / command notice (H6 windows, as FileStore)
  };
  u.raw = { ver: u.ver, v };
  return v;
}

// The people near at each run's end (design 2.4; goal_runs.nearby_known, the end event's nearby / nearby_host roles):
// run -> {known, names (ord order; the host "이름(호스트)")}; a run with no ended goal_runs row: none
function readNearby(db, member, S) {
  const m = new Map(), byEnd = new Map();
  for (const r of stmt(db, `SELECT run_id, nearby_known, end_event FROM goal_runs WHERE member_id = ? AND end_sequence IS NOT NULL AND end_sequence <= ?`).all(member, S)) {
    const v = { known: Number(r.nearby_known) === 1, names: [] }; m.set(r.run_id, v); if (r.end_event != null) byEnd.set(Number(r.end_event), v);
  }
  if (byEnd.size) for (const r of stmt(db, `SELECT ee.event_id, ee.role, en.source_id FROM goal_runs g JOIN event_entities ee ON ee.event_id = g.end_event JOIN entities en ON en.entity_id = ee.entity_id
      WHERE g.member_id = ? AND g.end_sequence <= ? AND ee.role IN ('nearby', 'nearby_host') ORDER BY ee.event_id, ee.ord`).all(member, S)) {
    const v = byEnd.get(Number(r.event_id)); if (v) v.names.push(r.role === 'nearby_host' ? `${r.source_id}(호스트)` : String(r.source_id));
  }
  return m;
}

// One decision's read of the database: {ok:false, why, detail} or {ok:true, store-making parts, info}.
// why: missing (no file) · open · not_memory_db · not_ready · schema (not 4) · world · generation (the cache's generation
// changed: the cache is dropped and built again; this decision goes to the files) · no_member · read (an SQLite error,
// busy past timeoutMs) · rebuild (a row that could not be made).
// fileState: the file context's state of the same decision (FileStore.state: dir, play, mem, bases, statePlay …).
// links (B11 review 사소-5, HEAD 2026-11-24): which LINKS sources to read — {spatial, heard, nearby}, all by default (the
// tests' contract); the read switch passes the decision's LINKS. gate(r): called with the read's checks material (heard
// read first when asked: pre_line needs it) before the spatial and nearby reads; false (a fallback is decided) skips them.
// A source not read is null and its store method throws (a call that slipped past LINKS shows).
export function readDb({ file, world, member, game, joinEnd = false, timeoutMs = 1000, links = { spatial: true, heard: true, nearby: true }, gate = null }) {
  if (!existsSync(file)) return { ok: false, why: 'missing', detail: file };
  let db;
  try { db = new DatabaseSync(file, { readOnly: true, timeout: timeoutMs }); }
  catch (e) { return { ok: false, why: 'open', detail: String(e.message || e).slice(0, 200) }; }
  const t0 = performance.now();
  try {
    db.exec('BEGIN');
    let meta;
    try { meta = db.prepare('SELECT world_id, generation_id, schema_version, committed_sequence, ready, active_catalog FROM database_meta WHERE id = 1').get(); }
    catch (e) { return { ok: false, why: 'not_memory_db', detail: String(e.message || e).slice(0, 200) }; }
    if (!meta || meta.ready !== 1) return { ok: false, why: 'not_ready' };
    const boundary = { world: meta.world_id, generation: meta.generation_id, schema: Number(meta.schema_version), committed: Number(meta.committed_sequence), activeCatalog: meta.active_catalog ?? null };
    if (boundary.schema !== DB_SCHEMA) return { ok: false, why: 'schema', detail: `schema ${boundary.schema} (DbStore reads ${DB_SCHEMA})`, boundary };
    if (world && boundary.world !== world) return { ok: false, why: 'world', detail: boundary.world, boundary };
    const key = `${file}|${member}|${!!joinEnd}`;
    let c = caches.get(key), generation = false;
    if (c && (c.generation !== boundary.generation || c.schema !== boundary.schema)) { generation = true; c = null; }
    if (c && c.game !== game) c = null;   // the names (objKey) follow the game graph: built again, as the file opener does
    if (!c) {
      const rebuilds = (caches.get(key)?.index.rebuilds || 0);
      const index = new DbIndex(file, game, { joinEnd });
      index.rebuilds = rebuilds + 1;
      c = { generation: boundary.generation, schema: boundary.schema, game, index, grants: { seq: 0, n: 0, seen: new Map(), held: new Map(), tiles: [], drops: [], unmapped: new Set(), known: null } };
      caches.set(key, c);
    }
    const S = boundary.committed;
    const m = db.prepare('SELECT first_sequence FROM members WHERE member_id = ?').get(member);
    const tRead = performance.now();
    let newEvents = 0;
    try { newEvents = readEvents(db, c, member, S); }
    catch (e) { caches.delete(key); return { ok: false, why: e instanceof SyntaxError || e instanceof TypeError ? 'rebuild' : 'read', detail: String(e.message || e).slice(0, 200), boundary }; }
    const known = readKnown(db, c, member, S, game);
    const { points, times: pointTimes } = readPoints(db, member, game);
    const goneAt = readGone(db, member, game);
    const first = m ? Number(m.first_sequence) : null;
    const rejected = m ? db.prepare(`SELECT committed_sequence AS seq, kind, reason FROM write_batches WHERE member_id = ? AND status = 'rejected' AND committed_sequence >= ? ORDER BY committed_sequence`).all(member, first)
      .map((r) => ({ seq: Number(r.seq), kind: r.kind, reason: String(r.reason || '').slice(0, 160) })) : [];
    const rejectedShared = m ? db.prepare(`SELECT committed_sequence AS seq, kind FROM write_batches WHERE member_id IS NULL AND status = 'rejected' AND kind = 'utterance' AND committed_sequence >= ? ORDER BY committed_sequence`).all(first)
      .map((r) => ({ seq: Number(r.seq), kind: r.kind })) : [];
    const lastCommit = db.prepare('SELECT committed_utc FROM write_batches ORDER BY committed_sequence DESC LIMIT 1').get();
    // (d): when this member's records in the database start — the commit of its first batch (members.first_sequence)
    const sinceRow = m ? db.prepare('SELECT committed_utc FROM write_batches WHERE committed_sequence = ?').get(first) : null;
    const ms = { db_build: +(performance.now() - tRead).toFixed(2), db_open: +(tRead - t0).toFixed(2) };
    if (generation) return { ok: false, why: 'generation', detail: `${boundary.generation}`, boundary, ms };
    if (!m || !c.index.chk.n) return { ok: false, why: 'no_member', boundary, ms };
    const r = { ok: true, boundary, cache: c, known, points, pointTimes, goneAt, spatial: null, heard: null, preLine: 0, nearby: null, rejected, rejectedShared, lastCommitUtc: lastCommit ? Number(lastCommit.committed_utc) : null, since: sinceRow ? Number(sinceRow.committed_utc) : null, newEvents, ms };
    // B11 (design 2.1-2.4): the LINKS sections' sources at the same boundary — only those the decision reads, and none when
    // the checks already send it to the files
    const tSp = performance.now();
    // chatinc: talkPending — the talk part still putting the old lines in (the decision goes to the files: talk_pending). Then the
    // heard lines are not read (review-chatinc 사소-1: each chunk is a talk part, which makes them read again from the start — 0.6-3.5 s
    // a decision on 50-200 MB); DbStore.heard() says so if asked (memsql-read builds that context without them)
    if (links.heard && !(r.talkPending = readTalkPending(db, member, S))) { const utt = readHeard(db, c, member, S); r.heard = heardOfDb(utt, member); r.preLine = utt.preLine; }
    if (!gate || gate(r)) {
      if (links.spatial) r.spatial = readSpatial(db, member, game, S);
      if (links.nearby) r.nearby = readNearby(db, member, S);
    }
    ms.db_links = +(performance.now() - tSp).toFixed(2);
    return r;
  } catch (e) {
    return { ok: false, why: 'read', detail: String(e.message || e).slice(0, 200) };
  } finally {
    try { db.exec('COMMIT'); } catch { /* the read ends with the statement anyway */ }
    try { db.close(); } catch { /* closed */ }
  }
}

// tests: forget every row cache (a new database at the same path)
export function _dropCaches() { caches.clear(); }

// The store over a read: FileStore's methods on the database's index, the database's known and points, the files' state
// (dir, member, world, mem, bases, chat file) of the same decision with play = max(the database's latest play, exp_state).
export class DbStore extends FileStore {
  constructor(read, fileState) {
    const index = read.cache.index;
    const statePlay = Number.isFinite(fileState?.statePlay) ? fileState.statePlay : null;
    super(index, { ...fileState, play: statePlay == null ? index.maxPlay : Math.max(index.maxPlay, statePlay), known: undefined, view: undefined, viewNote: undefined });
    this.db = { boundary: read.boundary, known: read.known, points: read.points, spatial: read.spatial, heard: read.heard, talkPending: read.talkPending, nearby: read.nearby, goneAt: read.goneAt };
  }
  known() { return this.db.known; }
  memPoints() { return this.db.points; }
  // B11 (design 2.1-2.4; design-v3 3.4): the LINKS sections from the database, read at the decision's boundary.
  // spatial(): FileStore.spatial's lists (a copy each call: the query marks the dead ends on them); heard(): FileStore.heard's
  // shape (the same object for the decision, as heardOf's cache expects of a store); nearby(run): {known, names} or null.
  spatial() { const s = this.db.spatial; if (!s) throw new Error('DbStore.spatial: not read for this decision (LINKS.spatial off at its start)'); return { ...s, exits: s.exits.map((e) => ({ ...e })) }; }
  heard() { const h = this.db.heard; if (h == null) throw new Error(this.db.talkPending ? `DbStore.heard: not read (the talk part still putting the chat file in: ${this.db.talkPending})` : 'DbStore.heard: not read for this decision (LINKS.heard off at its start)'); return h && (h.lines.length || h.extraCount) ? h : null; }   // nothing heard: null (as no world talk file)
  nearby(run) { return this.db.nearby?.get(run) ?? null; }
  // (G4: the exit records' newest event times, the H8 window)
  exitTimes() { return this.db.spatial?.exits?.at || new Map(); }
  // (G4: a cell's first time in the database, `${state}|cx,cy` -> unix s — the db_ahead window of the cells)
  cellTimes() { return this.db.spatial?.cellAt || new Map(); }
  // (G4, fix3-review 중요-1: `${kind}|${id}|x,y` -> {placed, opened, slots, first}: when the database's event set that field)
  changeTimes() { return this.db.spatial?.changeAt || new Map(); }
  // (G3 / G4, B13 R2: `${kind}|${id}|x,y` -> since when the database knows it gone)
  goneTimes() { return this.db.goneAt || new Map(); }
  zoneOf(r) { return this.index.zoneOf?.(r) ?? null; }
  exits() { throw new Error('DbStore.exits: the travel file is read by FileStore only'); }
  avoidZones() { throw new Error('DbStore.avoidZones: the avoid file is read by FileStore only'); }
}
