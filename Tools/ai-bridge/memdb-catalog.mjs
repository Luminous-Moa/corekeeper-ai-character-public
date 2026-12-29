// memdb-catalog.mjs — the game-knowledge catalog of the world memory database, read for ONE member (기억 통합 SQLite
// 단계 C, 2026-11-15; design work/2026-11/2026-11-15-기억통합설계/design.md 3, 8, 10; report impl-c.md). Read only, over
// memdb.mjs (one read transaction per query). Nothing in the bridge calls it yet: recall / prefetch are stage D.
//
// What the member may read (design 8.1) is NOT a new model: it is the knowledge graph's own rule, kg.openView (and
// kg.widenView for the trusted current report), applied to the catalog version as imported (catalog_nodes /
// catalog_relations rebuilt into the graph shape kg.mjs reads) and to this member's knowledge_grants:
//   seen / held  (object kinds, linked to this catalog by catalog_nodes.kind_entity: same ObjectID name and number)
//   tile         (wall / ore tile kinds: tile_is)          drop (what breaking a source gave: the drop pairs)
// as in known.json (held counts as seen there too: AIKnowledge.Held). Only grants committed up to the read boundary count.
// Every hop applies it: the target is looked up among open kinds only (a closed key or name is "not known", the same
// answer as a name that does not exist); recipes and materials by kg.recipeOf with the view (a station's recipe list
// only when the station is open by seen / held / tile or the current report, never by a name alone); the observations
// are this member's own (member_id), as of the boundary. Nothing says that something closed exists (no counts of closed
// relations, no "exists" flag, no candidates outside the view, no facts — HP etc. — of a monster not seen).
//
// Chest observations (design 3.1, 8.2 4; R3): per member and tile only the newest chest instance counts, and its newest
// contents; an older instance at the same tile whose sameness is not confirmed is an alternative, never added; a chest
// seen without its contents read is an unknown place. As of the boundary: the same rule as v_chest_current over the
// observations committed up to it (v_chest_obs: chests only — another kind of object on the tile is not a chest).
//
// Verdicts (design 8.2 6) per material and recipe:
//   possible_now                    the current report's bag (input now.bag, source current_report) covers it
//   possible_by_last_observation    the bag (when given) and the last-seen chest contents cover it: to be checked again
//   material_short                  what is known (bag, chests, even the unconfirmed alternatives) is less than needed
//   information_short               cannot be decided: the bag not given, an unconfirmed alternative or a chest read in
//                                   part would decide it
// Statuses (design 10.2): ok · no_record (nothing recorded in the asked range) · not_known (not in this member's
// knowledge: the same answer whether or not the game has it) · not_ready (no database, no catalog active, the catalog
// of another build, a context of another generation) · partial (some of it could not be read: a kind not linked to
// the catalog, a page limit — continuation says how to go on) · failed (the read failed; never an empty answer).
// Every result names its scope (world, generation, member, catalog, committed sequence read) and its evidence
// (grant / event / observation ids, sources, times). A continuation context {generation, catalog, committed} reads
// the same boundary and catalog again (the next page sees nothing committed later).
import crypto from 'node:crypto';
import * as kg from '../knowledge/kg.mjs';

const graphs = new Map();   // `${file}|${generation}|${catalog}` -> graph (a catalog version never changes)
const MAX_CANDIDATES = 8;

// ---------------------------------------------------------------- the catalog as a graph (kg.mjs shape)

function loadCatalogGraph(q, file, generation, catalog) {
  const key = `${file}|${generation}|${catalog}`;
  if (graphs.has(key)) return graphs.get(key);
  const v = q.get('SELECT * FROM catalog_versions WHERE catalog_id = ?', catalog);
  const g = { version: null, game: v.game_json ? JSON.parse(v.game_json) : null, sources: v.sources_json ? JSON.parse(v.sources_json) : {}, unresolved: [], nodes: {}, edges: [] };
  for (const r of q.all('SELECT node_key, node_json FROM catalog_nodes WHERE catalog_id = ?', catalog)) g.nodes[r.node_key] = JSON.parse(r.node_json);
  for (const r of q.all('SELECT rel, from_key, to_key, attrs_json FROM catalog_relations WHERE catalog_id = ? ORDER BY rel_ord', catalog))
    g.edges.push(r.attrs_json != null ? [r.rel, r.from_key, r.to_key, JSON.parse(r.attrs_json)] : [r.rel, r.from_key, r.to_key]);
  kg.indexGraph(g);
  g.byName = new Map();
  for (const [k, n] of Object.entries(g.nodes)) if (k.startsWith('o:') && n.name && !g.byName.has(n.name)) g.byName.set(n.name, k);
  g.entityOf = new Map(q.all("SELECT node_key, kind_entity FROM catalog_nodes WHERE catalog_id = ? AND node_type = 'o' AND kind_entity IS NOT NULL", catalog).map((r) => [r.node_key, Number(r.kind_entity)]));
  g.keyOfEntity = new Map([...g.entityOf].map(([k, e]) => [e, k]));
  if (graphs.size > 4) graphs.delete(graphs.keys().next().value);
  graphs.set(key, g);
  return g;
}

// ---------------------------------------------------------------- one member's knowledge as of the boundary

function activationsOf(q) { return q.all('SELECT committed_sequence, catalog_id FROM catalog_activations ORDER BY committed_sequence').map((r) => ({ seq: Number(r.committed_sequence), id: r.catalog_id })); }
const catalogAt = (acts, seq) => { let c = null; for (const a of acts) if (a.seq <= seq) c = a.id; else break; return c; };

// -> { known (known.json shape), why: Map key -> [evidence], unmapped: [kind names known but not in this catalog] }
function memberKnown(q, g, member, upTo, acts) {
  const rows = q.all(`SELECT g.grant_id, g.grant_type, g.evidence_event, g.known_sequence, g.known_utc, e.entity_id, e.kind, e.source_id
    FROM knowledge_grants g JOIN entities e ON e.entity_id = g.target_entity WHERE g.member_id = ? AND g.known_sequence <= ? ORDER BY g.known_sequence, g.grant_id`, member, upTo);
  const seen = new Set(), held = new Set(), fought = new Set(), patterns = new Set(), variants = new Set(), tiles = new Set(), drops = [], why = new Map(), unmapped = new Set();
  const note = (k, r) => { if (!why.has(k)) why.set(k, []); why.get(k).push({ grant_id: Number(r.grant_id), type: r.grant_type, event_id: Number(r.evidence_event), known_sequence: Number(r.known_sequence), known_utc: r.known_utc == null ? null : Number(r.known_utc), catalog_then: catalogAt(acts, Number(r.known_sequence)), source: 'direct_observation' }); };
  for (const r of rows) {
    if (r.kind === 'object_kind' && (r.grant_type === 'seen' || r.grant_type === 'held' || r.grant_type === 'fought')) {
      const k = g.keyOfEntity.get(Number(r.entity_id)) || g.byName.get(r.source_id);
      if (!k) { unmapped.add(r.source_id); continue; }
      const id = g.nodes[k].id;
      seen.add(id);
      if (r.grant_type === 'held') held.add(id);
      if (r.grant_type === 'fought') fought.add(id);
      note(k, r);
    } else if (r.kind === 'creature_pattern' && r.grant_type === 'pattern') {
      const s = String(r.source_id || '');
      if (s) { patterns.add(s); note(`pattern:${s}`, r); }
    } else if (r.kind === 'creature_variant' && r.grant_type === 'variant') {
      const s = String(r.source_id || '');
      if (s) { variants.add(s); note(`variant:${s}`, r); }
    } else if (r.kind === 'tile_kind' && r.grant_type === 'tile') {
      tiles.add(r.source_id); note(`t:${r.source_id}`, r);
      for (const e of g.out[`t:${r.source_id}`]?.tile_is || []) note(e[2], r);   // the object the tile is (openView's tile_is)
    } else if (r.kind === 'drop_pair' && r.grant_type === 'drop') {
      const [s, i] = String(r.source_id).split(':').map(Number);
      if (Number.isFinite(s) && Number.isFinite(i)) { drops.push([s, i]); note(`drop:${s}:${i}`, r); }
    }
  }
  const known = {
    seenId: [...seen], heldId: [...held], foughtId: [...fought], patterns: [...patterns], variants: [...variants],
    tiles: [...tiles], dropSrc: drops.map((d) => d[0]), dropItem: drops.map((d) => d[1]),
  };
  return { known, why, unmapped: [...unmapped].sort() };
}

// the trusted current report (design 8.1 overlay: this request only, never a grant): bag {Name: n} / held / seen
// (stations, chests it lists) / named (names only: the thing opens, a station's recipe list does not)
function overlayOf(g, now) {
  if (!now) return null;
  const key = (x) => (typeof x === 'string' && g.nodes[x] && x.startsWith('o:') ? x : g.byName.get(x));
  const bag = new Map();
  for (const [n, c] of Object.entries(now.bag || {})) { const k = key(n); if (k && Number(c) > 0) bag.set(k, (bag.get(k) || 0) + Number(c)); }
  const keys = [...bag.keys(), ...(now.held || []).map(key), ...(now.seen || []).map(key)].filter(Boolean);
  const named = (now.named || []).map(key).filter(Boolean);
  return { bag, keys, named, bagGiven: !!now.bag, at: now.at_utc ?? null };
}

// ---------------------------------------------------------------- this member's chests as of the boundary (R3)

function chestPlaces(q, member, upTo) {
  const cur = q.all(`WITH obs AS (SELECT observation_id, entity_id, aspect, occupancy_key, x, y FROM v_chest_obs WHERE member_id = ?1 AND committed_sequence <= ?2),
  last AS (SELECT occupancy_key, MAX(observation_id) AS oid FROM obs WHERE occupancy_key IS NOT NULL GROUP BY occupancy_key),
  gone AS (SELECT occupancy_key, MAX(observation_id) AS oid FROM obs WHERE aspect = 'absence' AND occupancy_key IS NOT NULL GROUP BY occupancy_key)
  SELECT o.occupancy_key AS at, o.entity_id, o.x, o.y, COALESCE(gn.oid, 0) AS gone_oid,
    (SELECT MAX(c.observation_id) FROM obs c WHERE c.entity_id = o.entity_id AND c.aspect = 'contents' AND c.observation_id > COALESCE(gn.oid, 0)) AS contents_oid
  FROM last l JOIN obs o ON o.observation_id = l.oid LEFT JOIN gone gn ON gn.occupancy_key = l.occupancy_key
  WHERE o.aspect <> 'absence' ORDER BY o.occupancy_key`, member, upTo);
  const obsRow = (oid) => q.get('SELECT observation_id, entity_id, evidence_event, observed_utc, complete, via, identity, committed_sequence FROM observations WHERE observation_id = ?', oid);
  const items = (oid) => { const m = new Map(); for (const r of q.all('SELECT kind_entity, amount FROM observation_items WHERE observation_id = ?', oid)) m.set(Number(r.kind_entity), (m.get(Number(r.kind_entity)) || 0) + Number(r.amount)); return m; };
  const look = (oid) => { const o = obsRow(oid); return { observation_id: Number(o.observation_id), event_id: Number(o.evidence_event), observed_utc: Number(o.observed_utc), complete: o.complete === 1, via: o.via, identity: o.identity, committed_sequence: Number(o.committed_sequence), items: items(oid) }; };
  return cur.map((c) => {
    const alts = q.all(`SELECT entity_id, MAX(observation_id) AS oid FROM v_chest_obs WHERE member_id = ? AND committed_sequence <= ? AND occupancy_key = ? AND aspect = 'contents'
      AND entity_id <> ? AND observation_id > ? GROUP BY entity_id ORDER BY oid`, member, upTo, c.at, c.entity_id, c.gone_oid).map((a) => look(a.oid));
    return { at: c.at, x: Number(c.x), y: Number(c.y), entity: Number(c.entity_id), contents: c.contents_oid == null ? null : look(c.contents_oid), alts };
  });
}

// ---------------------------------------------------------------- evaluation

const RANK = { possible_now: 0, possible_by_last_observation: 1, information_short: 2, material_short: 3 };

function material(g, k, need, places, ov) {
  const ent = g.entityOf.get(k);
  const name = kg.nameOf(g, k);
  const now = ov?.bagGiven ? (ov.bag.get(k) || 0) : null;
  const m = { kind: k, name, need, now: now == null ? null : { amount: now, source: 'current_report', at_utc: ov.at }, observed: { amount: 0, partial: false, places: [] }, alternatives: [], unknown_places: 0, linked: ent != null };
  for (const p of places) {
    if (!p.contents) {
      m.unknown_places++;
      for (const a of p.alts) { const n = ent != null ? a.items.get(ent) || 0 : 0; if (n > 0) m.alternatives.push({ at: p.at, amount: n, observation_id: a.observation_id, event_id: a.event_id, observed_utc: a.observed_utc, identity: 'unconfirmed', counted: false, why: 'an older chest at this tile whose sameness with the one there now is not confirmed: not added' }); }
      continue;
    }
    const c = p.contents, n = ent != null ? c.items.get(ent) || 0 : 0;
    if (!c.complete) m.observed.partial = true;
    if (n > 0) m.observed.places.push({ at: p.at, x: p.x, y: p.y, amount: n, observation_id: c.observation_id, event_id: c.event_id, observed_utc: c.observed_utc, complete: c.complete, via: c.via, identity: c.identity, source: 'direct_observation' });
    m.observed.amount += n;
    // the older instances there are history only (the place's current contents are known)
  }
  const base = (now ?? 0) + m.observed.amount, maybe = base + m.alternatives.reduce((s, a) => s + a.amount, 0);
  if (now != null && now >= need) m.verdict = 'possible_now';
  else if (base >= need) m.verdict = 'possible_by_last_observation';
  else if (now == null || maybe >= need || m.observed.partial || ent == null) m.verdict = 'information_short';
  else m.verdict = 'material_short';
  if (ent == null) m.note = 'this kind is not linked to the catalog version (no recorded kind id matches): its observations cannot be read';
  return m;
}

function recipeEval(g, view, k, amount, places, ov, why) {
  const rc = kg.recipeOf(g, k, view);   // visible stations and materials only; its exists / closed are never passed on
  if (!rc.at.length) return null;
  const out = rc.at[0].out || 1, times = Math.max(1, Math.ceil(amount / out));
  const at = rc.at.map((a) => ({
    kind: a.kind === 'hand' ? 'hand' : a.k, name: a.kind === 'hand' ? '손' : kg.nameOf(g, a.k), how: a.kind, makes: a.out,
    known_via: a.kind === 'hand' ? [{ rule: 'hand recipes are open to every character', source: 'rule' }] : evidenceOf(a.k, why, ov),
  }));
  const mats = rc.mats.map((x) => material(g, x.k, x.n * times, places, ov));
  const worst = mats.reduce((w, m) => (RANK[m.verdict] > RANK[w] ? m.verdict : w), 'possible_now');
  return { target: { kind: k, name: kg.nameOf(g, k) }, amount, makes_per_craft: out, crafts: times, at, materials: mats, verdict: mats.length ? worst : 'information_short',
    not_checked: ['station within reach (stations are not recorded as observations yet)', 'other members using the materials', 'tools and the current state at the time of crafting'] };
}

function evidenceOf(k, why, ov) {
  const e = [...(why.get(k) || [])];
  if (ov && (ov.keys.includes(k) || ov.named.includes(k))) e.push({ source: 'current_report', at_utc: ov.at });
  return e;
}

// ---------------------------------------------------------------- the query

export class MemCatalog {
  constructor(reader) { this.reader = reader; }

  // { member (from the trusted call boundary), op: craft | craftable | kind, target, amount, now, near {x, y, r},
  //   role, all, limit, ctx {generation, catalog, committed, after}, expectBuild }
  query(input = {}) {
    const query_id = crypto.randomUUID();
    const base = { query_id, op: input.op ?? 'craft' };
    if (!input.member) return { ...base, status: 'failed', reason: 'no member: the call boundary sets it' };
    const res = this.reader.read((q, b) => this.#run(q, b, input, base));
    if (!res.ok) {
      if (res.why === 'read') return { ...base, status: 'failed', reason: 'read failed', detail: res.detail };
      return { ...base, status: 'not_ready', reason: res.why === 'generation' ? 'context_changed' : `memory_${res.why}`, continuation: res.why === 'generation' ? { valid: false, requery: true } : undefined, detail: res.detail };
    }
    return res.value;
  }

  #run(q, b, input, base) {
    const member = String(input.member), ctx = input.ctx || null;
    const scope = { world: b.world, generation: b.generation, member, schema: b.schema, committed_sequence: b.committed };
    const notReady = (reason, extra = {}) => ({ ...base, status: 'not_ready', reason, scope, ...extra });
    if (b.schema < 2) return notReady('catalog_tables_missing');
    if (ctx?.generation && ctx.generation !== b.generation) return notReady('context_changed', { continuation: { valid: false, requery: true } });
    const upTo = ctx?.committed != null ? Math.min(Number(ctx.committed), b.committed) : b.committed;
    const acts = activationsOf(q);
    const catalog = catalogAt(acts, upTo);
    scope.as_of_sequence = upTo; scope.catalog = catalog; scope.active_catalog_now = b.activeCatalog;
    // a context names the catalog it read: the one active at its boundary, or the context is not this database's (review 2026-11-15)
    if (ctx?.catalog && ctx.catalog !== catalog) return notReady('context_changed', { continuation: { valid: false, requery: true } });
    // not ready: why, when the writer rejected a catalog package (the reason is the database's, not a member's knowledge)
    const whyNot = () => { const r = q.get("SELECT reason FROM write_batches WHERE kind = 'catalog' AND status = 'rejected' AND committed_sequence <= ? ORDER BY committed_sequence DESC LIMIT 1", upTo); return r ? { detail: 'catalog import rejected: ' + r.reason } : {}; };
    if (!catalog) return notReady('catalog_not_ready', whyNot());
    const v = q.get('SELECT catalog_id, game_build, complete, imported_sequence FROM catalog_versions WHERE catalog_id = ?', catalog);
    if (!v || v.complete !== 1 || Number(v.imported_sequence) > upTo) return notReady('catalog_not_ready');
    scope.catalog_build = v.game_build;
    if (input.expectBuild != null && String(input.expectBuild) !== String(v.game_build)) return notReady('catalog_of_another_build', { detail: `catalog build ${v.game_build}, expected ${input.expectBuild}` });
    const g = loadCatalogGraph(q, this.reader.file, b.generation, catalog);
    const K = memberKnown(q, g, member, upTo, acts);
    const ov = overlayOf(g, input.now);
    let view = kg.openView(g, K.known);
    if (ov) view = kg.widenView(g, view, ov.keys, ov.named);
    const env = { q, g, view, member, upTo, ov, why: K.why, scope, base, input };
    const sufficiency = { notes: [] };
    if (K.unmapped.length) sufficiency.notes.push(`known kinds not in this catalog version (not used): ${K.unmapped.length}`);
    const op = base.op;
    let r;
    if (op === 'kind') r = this.#kind(env);
    else if (op === 'craftable') r = this.#craftable(env);
    else if (op === 'craft') r = this.#craft(env);
    else return { ...base, status: 'failed', reason: `unknown op ${op}`, scope };
    r.sufficiency = { ...(r.sufficiency || {}), notes: [...sufficiency.notes, ...((r.sufficiency || {}).notes || [])] };
    return r;
  }

  // a target among this member's open kinds only; the same not_known whether it is closed or not in the game
  #resolve({ g, view }, target) {
    const t = String(target ?? '').trim();
    if (!t) return { none: true, candidates: [] };
    let k = kg.resolve(g, t, view);
    if (k && !view.open.has(k)) k = null;   // kg.resolve takes an exact key whether open or not: closed here
    if (k) return { k };
    const c = /^[a-z]+:/.test(t) || /^\d+$/.test(t) ? [] : kg.find(g, t, view).filter((x) => view.open.has(x)).slice(0, MAX_CANDIDATES);
    return { none: true, candidates: c.map((x) => ({ kind: x, name: kg.nameOf(g, x) })) };
  }

  #kind(env) {
    const { g, view, why, ov, scope, base, input } = env;
    const r = this.#resolve(env, input.target);
    if (!r.k) return { ...base, status: 'not_known', reason: 'kind_not_known', scope, candidates: r.candidates };
    const n = g.nodes[r.k];
    return { ...base, status: 'ok', scope, items: [{
      kind: r.k, name: kg.nameOf(g, r.k), names: kg.namesOf(n),
      seen: view.seen.has(r.k), known_via: evidenceOf(r.k, why, ov),
      facts: kg.factLines(g, r.k, view),   // empty unless open (a monster: only once seen)
    }] };
  }

  #craft(env) {
    const { q, g, view, member, upTo, ov, why, scope, base, input } = env;
    const r = this.#resolve(env, input.target);
    if (!r.k) return { ...base, status: 'not_known', reason: 'kind_not_known', scope, candidates: r.candidates };
    const places = chestPlaces(q, member, upTo).filter(nearOf(input.near));
    const it = recipeEval(g, view, r.k, Math.max(1, Number(input.amount) || 1), places, ov, why);
    if (!it) return { ...base, status: 'not_known', reason: 'recipe_not_known', scope, target: { kind: r.k, name: kg.nameOf(g, r.k) } };
    const unlinked = it.materials.filter((m) => !m.linked).length;
    const status = unlinked ? 'partial' : 'ok';
    return { ...base, status, scope, items: [it], sufficiency: { complete: !unlinked, places_read: places.length, places_contents_unknown: places.filter((p) => !p.contents).length, bag_given: !!ov?.bagGiven, notes: unlinked ? [`${unlinked} material kind(s) not linked to the catalog`] : [] } };
  }

  // the recipes this member knows that the bag / the chests it last saw can make (all: every known recipe with its verdict)
  #craftable(env) {
    const { q, g, view, member, upTo, ov, why, scope, base, input } = env;
    const places = chestPlaces(q, member, upTo).filter(nearOf(input.near));
    const read = places.filter((p) => p.contents);
    const ctx = input.ctx || {};
    const limit = Math.max(1, Math.min(200, Number(input.limit) || 20));
    let keys = [...view.recipes].filter((k) => g.nodes[k]).sort((a, b) => (g.nodes[a].id ?? 0) - (g.nodes[b].id ?? 0) || (a < b ? -1 : 1));
    if (input.role) keys = keys.filter((k) => (g.nodes[k].role || []).includes(input.role));
    const after = ctx.after ? keys.indexOf(ctx.after) : -1;
    const items = [];
    let i = after + 1, last = null;
    for (; i < keys.length && items.length < limit; i++) {
      const it = recipeEval(g, view, keys[i], 1, places, ov, why);
      last = keys[i];
      if (!it) continue;
      if (input.all || it.verdict === 'possible_now' || it.verdict === 'possible_by_last_observation') items.push(it);
    }
    const more = i < keys.length;
    const continuation = more ? { valid: true, ctx: { generation: scope.generation, catalog: scope.catalog, committed: upTo, after: last } } : null;
    if (!read.length && !ov?.bagGiven && !items.length) return { ...base, status: 'no_record', reason: input.near ? 'no chest contents recorded in this range' : 'no chest contents recorded', scope, items: [], continuation };
    return { ...base, status: more ? 'partial' : 'ok', scope, items, continuation,
      sufficiency: { complete: !more, recipes_examined: i - (after + 1), places_read: places.length, places_contents_unknown: places.length - read.length, bag_given: !!ov?.bagGiven, notes: more ? ['page limit: continue with continuation.ctx'] : [] } };
  }
}

function nearOf(near) {
  if (!near || !Number.isFinite(+near.x) || !Number.isFinite(+near.y)) return () => true;
  const r = Number.isFinite(+near.r) ? +near.r : 32;
  return (p) => Math.hypot(p.x - near.x, p.y - near.y) <= r;
}
