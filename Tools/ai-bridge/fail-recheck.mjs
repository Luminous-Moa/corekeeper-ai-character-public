// fail-recheck.mjs — the past failures of a member's chosen plan. When the answer of a decision ("set") has a farm step with a mode
// whose same work failed before (the mod's interaction record: act events of res "fail"), the failure still stands (its tiles and
// their ground were not done or changed since) and its facts are not in this decision's prompt already, the member is asked once
// more inside the decision with those facts — what the mode recorded and what the host said about it after (the chain: the host's
// words the member marked 따름, the accepted answer of that report planning the same work elsewhere, and that work done there).
//
// The rules, each a pure function of the member's memory store (memstore.mjs FileStore / memstore-db.mjs DbStore: rows(), run(id),
// dir) and the farm ledger (AIPlayers/<world>/farm-plots.json):
//   answerSteps / planSteps  the steps of an answer / of a plan_result goal text
//   sameWork                 a step and a failure are the same work: act farm.<mode>, and the step's item (none: a failure of no item)
//   inWhere                  the mod's where rule (AIFarm.InWhere): farm / tiles / none = the ledger's plots, rect, tile, region
//   failGroups               the failures of each step: past runs only (the open run's report says it), grouped by (act, item, where),
//                            kept when one of their tiles lies in the step's where, minus the stale ones, with the host chain
//   staleOf                  a failure's tiles against the records after it: done there since (a), its ground changed since (b), the
//                            same work done at the same where without a failure since (c)
//   hostChain                the host's words after the failure the member followed
//   present                  the facts already in this decision's prompt
//   factsText / reaskText    the words added to the turn
// Nothing here writes; createFailRecheck (below) is the decision's part.
import fs from 'node:fs';
import path from 'node:path';
import { composeTurn, firstJson, lastCallSec } from './recall-loop.mjs';
import { takeFields } from './lasting.mjs';
import { shape } from './protocol.mjs';
import { readFarmPlots } from './memstore.mjs';
import { clockRel } from './memrender.mjs';
import { readGoalFacts } from './goalfacts.mjs';

const FARMISH = (w) => !w || w === 'farm' || w === 'tiles';
export const itemName = (s) => { const t = s == null ? '' : String(s); const i = t.indexOf('#v'); const n = i < 0 ? t : t.slice(0, i); return n === 'all' || n === 'ground' || n === 'null' ? '' : n; };
export const LIMITS = { perStep: 2, perDecision: 3, tilesShown: 3, unresolved: 2 };
const MODE_KO = { plant: '씨앗 심기', hoe: '밭 일구기', water: '물 주기', harvest: '수확', fill: '물 채우기' };
const WM_GROUND_MISMATCH = 22, WM_NO_STAND = 23;

// Read persistent farm rows (GroundMismatch=22, NoStand=23) from way-memory.json (WayMemoryRows v1).
// Returns null if missing or invalid; never throws. Ground names are extracted as strings from blocks[i].
export function readWayMemory(dir) {
  if (!dir) return null;
  const f = path.join(dir, 'way-memory.json');
  try {
    if (!fs.existsSync(f)) return null;
    const d = JSON.parse(fs.readFileSync(f, 'utf8').replace(/^\uFEFF/, ''));
    if (!d || d.version !== 1 || !Array.isArray(d.id)) return null;
    const out = [];
    let gi = 0;
    for (let i = 0; i < d.id.length; i++) {
      const gn = d.groundN?.[i] || 0;
      const gStart = gi;
      gi += gn * 3;
      const reason = d.reason?.[i] || 0;
      if (reason !== WM_GROUND_MISMATCH && reason !== WM_NO_STAND) continue;
      const kind = d.kind?.[i] || 0;
      const blocks = String(d.blocks?.[i] || '');
      const words = String(d.words?.[i] || '');
      let tiles = [];
      if (reason === WM_GROUND_MISMATCH) {
        const gm = blocks.match(/^([A-Za-z][A-Za-z0-9_]*)/);
        const groundName = gm ? gm[1] : '';
        if (gn > 0 && Array.isArray(d.ground)) {
          for (let k = 0; k < gn; k++) {
            const idx = gStart + k * 3;
            if (idx + 1 < d.ground.length) tiles.push([d.ground[idx], d.ground[idx + 1], groundName]);
          }
        } else if (kind === 2) {
          tiles.push([d.x?.[i] ?? 0, d.y?.[i] ?? 0, groundName]);
        }
      } else if (kind === 2) {
        tiles.push([d.x?.[i] ?? 0, d.y?.[i] ?? 0, '']);
      }
      if (!tiles.length) continue;
      out.push({
        id: d.id[i], reason, sub: reason === WM_GROUND_MISMATCH ? itemName(d.sub?.[i] || '') : '',
        tiles, firstUnix: d.firstUnix?.[i] || 0, lastUnix: d.lastUnix?.[i] || 0, count: d.count?.[i] || 1,
        blocks, words, released: !!d.released?.[i], releasedUnix: d.releasedUnix?.[i] || 0, releasedBy: String(d.releasedBy?.[i] || ''),
      });
    }
    return out;
  } catch { return null; }
}

function indexWayMem(wayMem) {
  if (!Array.isArray(wayMem)) return null;
  const gm = new Map(), ns = new Map();
  const put = (map, k, r) => {
    const prev = map.get(k);
    if (!prev || r.lastUnix > prev.lastUnix || (r.lastUnix === prev.lastUnix && r.id > prev.id)) map.set(k, r);
  };
  for (const r of wayMem) {
    if (r.reason === WM_GROUND_MISMATCH) {
      for (const t of r.tiles) put(gm, `${r.sub}|${t[0]},${t[1]}`, r);
    } else if (r.reason === WM_NO_STAND) {
      for (const t of r.tiles) put(ns, `${t[0]},${t[1]}`, r);
    }
  }
  return { rows: wayMem, gm, ns };
}

export function isPersistentFail(f, wayMem = null) {
  if (!f) return false;
  if (f._wayPersistent) return true;
  if (f.target?.type === 'area') {
    const okCode = !f.whyCode || f.whyCode === '0' || f.whyCode === 'area_done';
    const hasCut = ((f.state?.cutTiles?.length || 0) > 0) || ((f.state?.cutMore || 0) > 0);
    return okCode && hasCut;
  }
  if (!f.tile) return false;
  const ix = Array.isArray(wayMem) ? indexWayMem(wayMem) : wayMem;
  if (!ix) return false;
  const tk = `${f.tile[0]},${f.tile[1]}`;
  const ns = ix.ns.get(tk);
  if (ns && !ns.released) return true;
  if (f.act === 'farm.plant') {
    const seed = itemName(f.item) || itemName(f.stepItem);
    const gm = ix.gm.get(`${seed}|${tk}`);
    if (gm && !gm.released) return true;
  }
  return false;
}

// ---------------------------------------------------------------- steps

// the answer's goal steps (plan, else goal) -> [{i, do, mode, item, where}]
export function answerSteps(answer) {
  const list = Array.isArray(answer?.plan) && answer.plan.length ? answer.plan : answer?.goal && typeof answer.goal === 'object' ? [answer.goal] : [];
  return list.map((g, i) => ({ i, do: String(g?.do || ''), mode: g?.mode == null ? '' : String(g.mode), item: itemName(g?.item), where: g?.where == null ? '' : String(g.where) }));
}

// a plan_result's goal text (the mod's PlanStep.Text joined by " → ": "farm HeartBerrySeed 18 rect:-18,-5,-12,1 mode=plant",
// "farm farm mode=harvest count=20", "farm rect:-18,-5,-12,1 mode=hoe count=18") -> [{do, item, count, where, mode}]. The where is the
// first plain word after do / item / count and before any key=value word.
export function planSteps(text) {
  const out = [];
  for (const st of String(text || '').split(/\s*→\s*/)) {
    const w = st.trim().split(/\s+/).filter(Boolean);
    if (!w.length || !/^[a-z_]+$/.test(w[0])) continue;
    const s = { do: w[0], item: '', count: 0, where: '', mode: '' };
    let i = 1, kv = false;
    if (w[i] && /^[A-Z][A-Za-z0-9_]*(#v\d+)?$/.test(w[i])) { s.item = itemName(w[i]); i++; if (w[i] && /^\d+$/.test(w[i])) { s.count = +w[i]; i++; } }
    for (; i < w.length; i++) {
      const m = w[i].match(/^([a-z_]+)=(.*)$/);
      if (m) { kv = true; if (m[1] === 'mode') s.mode = m[2]; else if (m[1] === 'count') s.count = parseInt(m[2], 10) || s.count; continue; }
      if (!kv && !s.where) s.where = w[i];
    }
    out.push(s);
  }
  return out;
}

const keyItem = (key) => { const k = String(key || ''); const i = k.indexOf(':'); return i < 0 ? '' : itemName(k.slice(i + 1)); };
const keyDo = (key) => String(key || '').split(':')[0];

// ---------------------------------------------------------------- the same work, the place

// a step {mode, item} and a failure row {act, item, stepItem}: act farm.<mode>; a step with an item takes the failures of that item, a
// step without one the failures of a step without one (never the goal key: a plant step with no item has the key of no seed)
export function sameWork(step, f) {
  if (!step?.mode || f.act !== `farm.${step.mode}`) return false;
  return step.item ? itemName(f.item) === step.item || itemName(f.stepItem) === step.item : !itemName(f.stepItem);
}
const workOf = (f) => `${f.act}|${itemName(f.stepItem) || (f.target?.type === 'area' ? itemName(f.item) : '')}`;

// the mod's where rule (AIFarm.InWhere) over the ledger: farm / tiles / none = a plot of the ledger (plots: Set "x,y"; null: not known)
export function inWhere(x, y, where, plots) {
  const w = String(where || '');
  if (FARMISH(w)) return !!plots && plots.has(`${x},${y}`);
  let m;
  if ((m = w.match(/^tile:(-?\d+),(-?\d+)$/))) return x === +m[1] && y === +m[2];
  if ((m = w.match(/^rect:(-?\d+),(-?\d+),(-?\d+),(-?\d+)$/))) return x >= Math.min(+m[1], +m[3]) && x <= Math.max(+m[1], +m[3]) && y >= Math.min(+m[2], +m[4]) && y <= Math.max(+m[2], +m[4]);
  if (w.startsWith('region:')) return (`;${w.slice(7)};`).includes(`;${x},${y};`);
  return false;
}
const whereKey = (w) => (FARMISH(w) ? 'farm' : String(w));
const sameWhere = (a, b) => whereKey(a) === whereKey(b);

// a failure's tiles [[x, y, ground]]: a range's tiles left out for their ground (a range failure for the ground only: why_code "0",
// "area_done" or none — a step that could not be done for another cause has no tile), else the target tile with its ground
export function failTiles(f) {
  if (f.target?.type === 'area') return f.whyCode && f.whyCode !== '0' && f.whyCode !== 'area_done' ? [] : (f.state?.cutTiles || []).map((t) => [t[0], t[1], t[2] || '']);
  return f.tile ? [[f.tile[0], f.tile[1], f.state?.tileset || '']] : [];
}

// ---------------------------------------------------------------- the records read once per decision

// rows in their order (pos), the runs' segments (one per goal_start / goal_continue: its where and mode — written on the line, or for an
// older line taken from the plan_result of the report its source names), the open run
export function readRecords(store) {
  const rows = store.rows();
  const pos = new Map(); rows.forEach((r, i) => pos.set(r, i));
  const ends = new Map(), segs = [], plansBy = new Map();
  for (let i = 0; i < rows.length; i++) {
    const r = rows[i];
    if (r.kind === 'goal_end' && r.run) ends.set(r.run, i);
    if (r.kind === 'plan_result') { const k = `${r.sess}#${r.report}`; if (!plansBy.has(k)) plansBy.set(k, []); plansBy.get(k).push(i); }
  }
  const startsBy = new Map();   // sess|source|key -> how many goal_starts so far (the k-th run of a report takes its k-th step of that key)
  const last = new Map();       // run -> its latest segment
  for (let i = 0; i < rows.length; i++) {
    const r = rows[i];
    if (r.kind !== 'goal_start' && r.kind !== 'goal_continue') continue;
    if (keyDo(r.key) !== 'farm') continue;
    let where = typeof r.where === 'string' ? r.where : null, mode = typeof r.mode === 'string' ? r.mode : null, how = where != null ? 'line' : '';
    if (where == null) {
      const m = String(r.source || '').match(/#(\d+)$/);
      const sk = `${r.sess}|${r.source}|${r.key}`, k = startsBy.get(sk) || 0;
      if (r.kind === 'goal_start') startsBy.set(sk, k + 1);
      const cand = m ? (plansBy.get(`${r.sess}#${+m[1]}`) || []) : [];
      // the plan_result of that report nearest to this line (it may be written just after the goal_start)
      const pi = cand.length ? cand.reduce((a, b) => (Math.abs(b - i) < Math.abs(a - i) ? b : a)) : -1;
      if (pi >= 0) {
        const steps = planSteps(rows[pi].goal).filter((s) => s.do === 'farm' && s.item === keyItem(r.key) && (mode == null || s.mode === mode));
        if (steps.length) { const s = steps[Math.min(k, steps.length - 1)]; where = s.where; mode = mode ?? s.mode; how = 'plan'; }
      }
      if (where == null && r.kind === 'goal_continue' && last.has(r.run)) { const p = last.get(r.run); where = p.where; mode = mode ?? p.mode; how = 'before'; }
    }
    const seg = { run: r.run, sess: r.sess, pos: i, where: where ?? null, mode: mode || '', item: keyItem(r.key), how, end: -1, completed: false };
    if (last.has(r.run)) last.get(r.run).end = i;
    last.set(r.run, seg); segs.push(seg);
  }
  for (const s of segs) {
    if (s.end >= 0) continue;   // a later segment of the same run took over
    const e = ends.get(s.run);
    if (e == null) continue;
    s.end = e;
    const u = store.run(s.run);
    s.completed = u?.outcome === 'completed';
  }
  let open = null;
  for (let i = rows.length - 1; i >= 0; i--) if (rows[i].kind === 'goal_start') { if (!ends.has(rows[i].run)) open = rows[i].run; break; }
  return { rows, pos, segs, open };
}

// ---------------------------------------------------------------- stale

function wmLiveMore(f, tiles, cutMore, wm, plots, ix, p) {
  if (cutMore <= 0) return 0;
  if (!wm || !plots) return cutMore;
  const seed = itemName(f.item) || itemName(f.stepItem);
  const listed = new Set(tiles.map((t) => `${t[0]},${t[1]}`));
  const fWhere = f.target?.where || '';
  const ft = f.t || 0;
  const actKey = `${f.act}|${itemName(f.item)}`;
  const extra = new Set();
  for (const r of wm.rows || []) {
    if (r.released || r.reason !== WM_GROUND_MISMATCH || r.sub !== seed) continue;
    if (ft > 0) {
      if (r.lastUnix > 0 && r.lastUnix < ft - 2) continue;
      if (r.firstUnix > 0 && r.firstUnix > ft + 2) continue;
    }
    for (const t of r.tiles || []) {
      const tk = `${t[0]},${t[1]}`;
      if (listed.has(tk) || extra.has(tk)) continue;
      if (!inWhere(t[0], t[1], fWhere, plots)) continue;
      if (ix && (ix.done.get(`${actKey}|${tk}`) ?? -1) > p) continue;
      const g = ix?.ground.get(tk);
      if (g && g.pos > p && t[2] && g.g !== t[2]) continue;
      extra.add(tk);
    }
  }
  return Math.min(cutMore, extra.size);
}

// a failure (row at position p) against the records after it: per tile, done there since by the same work (a: an ok tile of a later
// run's acts), its ground changed since (b: the latest ground record of that tile — a ground fix, a later act's reading — is after p and
// says another ground); for the whole failure, the same work done at the same where without a failure of it in between (c). Reads the
// indexes records() made, so one failure costs its tiles. -> {live: [[x,y,g]], changed: [{x,y,from,to}], doneThere, stale, unknownMore}
export function staleOf(rec, f, p, wayMem = null, plots = null) {
  const tiles = failTiles(f), ix = rec.ix;
  const wm = Array.isArray(wayMem) ? indexWayMem(wayMem) : wayMem;
  const live = [], changed = [];
  const seed = itemName(f.item) || itemName(f.stepItem);
  for (const t of tiles) {
    const tk = `${t[0]},${t[1]}`;
    if ((ix.done.get(`${f.act}|${itemName(f.item)}|${tk}`) ?? -1) > p) continue;
    const g = ix.ground.get(tk);
    if (g && g.pos > p && t[2] && g.g !== t[2]) { changed.push({ x: t[0], y: t[1], from: t[2], to: g.g }); continue; }
    if (wm) {
      if (f.act === 'farm.plant') {
        const wr = wm.gm.get(`${seed}|${tk}`);
        if (wr && wr.released && wr.releasedBy === 'ground' && wr.releasedUnix >= (f.t || 0)) {
          changed.push({ x: t[0], y: t[1], from: t[2], to: '다른 땅' });
          continue;
        }
      }
      const nsr = wm.ns.get(tk);
      if (nsr && nsr.released && nsr.releasedBy === 'map' && nsr.releasedUnix >= (f.t || 0)
        && (f.whyCode === 'no_stand' || String(f.why || '').includes('옆에 설 칸 없음'))) {
        continue;
      }
    }
    live.push(t);
  }
  const doneThere = (ix.clean.get(`${workOf(f)}|${whereKey(f.target?.where)}`) ?? -1) > p;
  const cutMore = f.target?.type === 'area' ? f.state?.cutMore || 0 : 0;
  const unknownMore = wmLiveMore(f, tiles, cutMore, wm, plots, ix, p);
  const stale = doneThere || (tiles.length > 0 && live.length === 0 && unknownMore === 0);
  return { live, changed, doneThere, stale, unknownMore };
}

// ---------------------------------------------------------------- the host chain

// a group's first failure at position p0 (sess s0): the host's words after it that the member followed (order now 따름, same sess, the
// same text as the host's chat before it) — the one whose accepted answer of that report (the nearest plan_result of that report after
// the order, same sess, accepted, set) planned the same work at another place (no failed tile in its where) and that work was then done
// at that where (a completed segment of the run that answer set, or of a later one) is "바로잡아 성공으로 이어진 말"; others whose
// accepted answer planned the same work are "따랐으나 그때 해결 못 함". With no such words: the same work done elsewhere after the failure.
export function hostChain(rec, group, plots) {
  const p0 = group.first, s0 = rec.rows[p0].sess, work = group.work, tiles = group.tiles;
  const otherPlace = (where) => (tiles.length ? !tiles.some((t) => inWhere(t[0], t[1], where, plots)) : !sameWhere(where, group.where));
  const stepWork = (s) => s.do === 'farm' && `farm.${s.mode}|${s.item}` === work;
  // the segments of that answer: started after its plan_result, or between the order and the plan_result (the mod writes the goal_start
  // of the run the answer set just before its plan_result) — of the plan_result's run when it carries one
  const doneAt = (at, pr, run, where) => rec.segs.find((s) => (s.pos > pr || (s.pos > at && (!run || s.run === run))) && s.completed && s.where != null && s.where === where && `farm.${s.mode}|${s.item}` === work);
  const fixed = [], followed = [];
  for (let i = p0 + 1; i < rec.rows.length; i++) {
    const o = rec.rows[i];
    if (o.kind !== 'order' || o.sess !== s0 || o.now !== '따름') continue;
    let c = -1;
    for (let j = i - 1; j > p0; j--) { const h = rec.rows[j]; if (h.kind === 'chat' && h.role === 'host' && h.sess === s0 && h.text === o.text) { c = j; break; } }
    if (c < 0) continue;
    let pr = -1;
    for (let j = i + 1; j < rec.rows.length; j++) { const q = rec.rows[j]; if (q.kind === 'plan_result' && q.sess === s0 && q.report === o.report) { pr = j; break; } }
    if (pr < 0) continue;
    const plan = rec.rows[pr];
    if (plan.result !== 'accepted' || plan.decision !== 'set') continue;
    const steps = planSteps(plan.goal).filter(stepWork);
    if (!steps.length) continue;
    const link = { chat: rec.rows[c], order: o, plan, step: null, seg: null, at: i };
    for (const s of steps) if (otherPlace(s.where)) { const seg = doneAt(i, pr, plan.run, s.where); if (seg) { link.step = s; link.seg = seg; break; } }
    if (link.seg) fixed.push(link); else followed.push(link);
  }
  const first = fixed.length ? fixed.reduce((a, b) => (a.seg.end <= b.seg.end ? a : b)) : null;
  const until = first ? first.seg.end : Infinity;
  const open = followed.filter((l) => l.at < until).slice(-LIMITS.unresolved);
  let doneElse = null;
  // a segment that ended completed, or whose run did that work there (an ok tile of its acts at that where)
  const okThere = (sg) => (rec.store?.run(sg.run)?.acts || []).some((a) => a.act === `farm.${sg.mode}` && itemName(a.item) === (sg.item || itemName(a.item)) && a.where === sg.where && a.ok > 0);
  if (!first) doneElse = rec.segs.find((s) => s.pos > p0 && s.where != null && `farm.${s.mode}|${s.item}` === work && otherPlace(s.where) && (s.completed || okThere(s))) || null;
  return { fixed: first, open, doneElse };
}

// ---------------------------------------------------------------- the groups of a decision

// readRecords and the indexes staleOf reads, once per decision (each a pass over the rows and the ended runs):
//   ground  tile -> its latest ground record {pos, g} (a ground fix's ok act or sum, an act's reading of its tile or its left-out tiles)
//   done    act|item|tile -> the latest goal_end position whose run's acts did that tile
//   clean   work|where -> the latest start of a completed segment of that work and where with no failure of that work inside
export function records(store) {
  const rec = readRecords(store), ground = new Map(), done = new Map(), clean = new Map(), failsBy = new Map();
  const seeGround = (x, y, g, pos) => { if (g) ground.set(`${x},${y}`, { pos, g }); };
  rec.rows.forEach((r, i) => {
    if (r.kind === 'act') {
      if (r.tile && r.state?.tileset && (r.res === 'ok' || r.target?.type !== 'area')) seeGround(r.tile[0], r.tile[1], r.state.tileset, i);
      for (const t of r.state?.cutTiles || []) seeGround(t[0], t[1], t[2], i);
      if (r.res === 'fail') { const w = workOf(r); if (!failsBy.has(w)) failsBy.set(w, []); failsBy.get(w).push(i); }
    } else if (r.kind === 'goal_end' && r.run) {
      for (const a of store.run(r.run)?.acts || []) {
        if (a.act === 'farm.groundfix') for (const t of a.tiles) seeGround(t[0], t[1], t[2], i);
        else for (const t of a.tiles) done.set(`${a.act}|${itemName(a.item)}|${t[0]},${t[1]}`, i);
      }
    }
  });
  for (const sg of rec.segs) {
    if (!sg.completed || sg.where == null) continue;
    const w = `farm.${sg.mode}|${sg.item}`, fl = failsBy.get(w) || [];
    // the first failure of that work at or after the segment's start (positions ascend): inside when before its end
    let lo = 0, hi = fl.length; while (lo < hi) { const m = (lo + hi) >> 1; if (fl[m] < sg.pos) lo = m + 1; else hi = m; }
    if (lo < fl.length && fl[lo] <= sg.end) continue;
    const k = `${w}|${whereKey(sg.where)}`;
    if ((clean.get(k) ?? -1) < sg.pos) clean.set(k, sg.pos);
  }
  rec.ix = { ground, done, clean }; rec.store = store;
  return rec;
}

// the ledger's plots as a Set "x,y" (null: no ledger)
export function plotSet(plots) { if (!Array.isArray(plots) || !plots.length) return null; return new Set(plots.map((p) => `${p.x},${p.y}`)); }

// the failure groups of an answer's farm steps with a mode: [{step, key, act, item, where, work, fails: [{row, pos, live, changed, unknownMore}],
// tiles, first, last, chain}] — per step the latest LIMITS.perStep groups, LIMITS.perDecision in all
export function failGroups(store, steps, { plots = null, rec = records(store), wayMem = undefined, persistentOnly = true } = {}) {
  const out = [];
  const wmRows = wayMem === undefined ? readWayMemory(store?.dir) : wayMem;
  const wmIdx = indexWayMem(wmRows);
  const fails = [];
  rec.rows.forEach((r, i) => { if (r.kind === 'act' && r.res === 'fail' && r.run !== rec.open) fails.push(i); });
  if (!fails.length && !wmRows?.length) return out;
  const used = new Set();
  for (const step of steps) {
    if (step.do !== 'farm' || !step.mode) continue;
    const by = new Map();
    for (const i of fails) {
      const f = rec.rows[i];
      if (!sameWork(step, f)) continue;
      if (persistentOnly && !isPersistentFail(f, wmIdx)) continue;
      const k = `${f.act}|${itemName(f.item)}|${f.target?.where || ''}`;
      if (!by.has(k)) by.set(k, []);
      by.get(k).push(i);
    }
    const groups = [];
    const covered = new Set();
    for (const [k, list] of by) {
      if (used.has(k)) continue;
      const g0 = rec.rows[list[0]];
      const gf = [];
      for (const i of list) { const s = staleOf(rec, rec.rows[i], i, wmIdx, plots); if (!s.stale) gf.push({ row: rec.rows[i], pos: i, ...s }); }
      if (!gf.length) continue;
      const tiles = [], seen = new Set();
      for (const x of gf) for (const t of x.live) { const tk = `${t[0]},${t[1]}`; if (!seen.has(tk)) { seen.add(tk); tiles.push(t); } }
      const relevant = tiles.length ? (FARMISH(step.where) && !plots ? FARMISH(g0.target?.where) : tiles.some((t) => inWhere(t[0], t[1], step.where, plots)))
        : sameWhere(step.where, g0.target?.where);
      if (!relevant) continue;
      for (const t of tiles) covered.add(`${t[0]},${t[1]}`);
      groups.push({ step, key: k, act: g0.act, item: itemName(g0.item), where: g0.target?.where || '', work: workOf(g0), fails: gf, tiles, first: gf[0].pos, last: gf[gf.length - 1].pos });
    }
    if (wmRows?.length) {
      const tileInStep = (x, y) => (FARMISH(step.where) && !plots ? true : inWhere(x, y, step.where, plots));
      const addWayGroup = (reason, rows, targetType) => {
        const tiles = [], seen = new Set();
        let latest = null;
        for (const r of rows) {
          for (const t of r.tiles) {
            const tk = `${t[0]},${t[1]}`;
            if (covered.has(tk) || seen.has(tk) || !tileInStep(t[0], t[1])) continue;
            seen.add(tk); tiles.push(t);
            if (!latest || r.lastUnix > latest.lastUnix || (r.lastUnix === latest.lastUnix && r.id > latest.id)) latest = r;
          }
        }
        if (!tiles.length || !latest) return;
        const wk = step.where || '';
        const item = reason === WM_GROUND_MISMATCH ? latest.sub : (step.item || '');
        const k = `farm.${step.mode}|${item}|${wk}|wm${reason}`;
        if (used.has(k)) return;
        const row = {
          id: `wm:${latest.id}`, run: '', t: latest.lastUnix, act: `farm.${step.mode}`,
          item, stepItem: item,
          target: { type: targetType, name: wk || '공용 밭', where: wk },
          tile: [tiles[0][0], tiles[0][1]],
          state: targetType === 'area' ? { cutTiles: tiles } : {},
          why: latest.blocks || latest.words || (reason === WM_NO_STAND ? '옆에 설 칸 없음' : '땅이 씨앗과 안 맞음'),
          _wayPersistent: true,
        };
        groups.push({
          step, key: k, act: row.act, item, where: wk, work: `farm.${step.mode}|${item}`,
          fails: [{ row, pos: -1, live: tiles, changed: [], doneThere: false, stale: false, unknownMore: 0 }],
          tiles, first: -1, last: -1,
        });
      };
      if (step.mode === 'plant') {
        const gmLive = wmRows.filter((r) => !r.released && r.reason === WM_GROUND_MISMATCH && (step.item ? r.sub === step.item : !r.sub));
        addWayGroup(WM_GROUND_MISMATCH, gmLive, 'area');
      }
      if (step.mode === 'plant' || step.mode === 'water' || step.mode === 'hoe' || step.mode === 'harvest') {
        const nsLive = wmRows.filter((r) => !r.released && r.reason === WM_NO_STAND);
        addWayGroup(WM_NO_STAND, nsLive, 'tile');
      }
    }
    groups.sort((a, b) => b.last - a.last);
    for (const g of groups.slice(0, LIMITS.perStep)) {
      if (out.length >= LIMITS.perDecision) break;
      used.add(g.key);
      g.chain = g.first >= 0 ? hostChain(rec, g, plots) : { fixed: null, open: [], doneElse: null };
      out.push(g);
    }
  }
  return out;
}

// ---------------------------------------------------------------- already in the prompt

const shapeNum = (s) => String(s || '').replace(/-?\d+(?:\.\d+)?/g, '#');
const word = (text, w) => new RegExp(`(?<![A-Za-z0-9])${w.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}(?![A-Za-z0-9])`).test(text);
const coordIn = (text, x, y) => text.includes(`(${x},${y})`) || new RegExp(`(?<![-\\d])${x},${y}(?![\\d])`).test(text);

// one failure's facts in text: a tile failure by a tile, the head of its words and its ground; a range failure by the head of its words
// (before the first parenthesis), its item (else the act) and the grounds it left out (else its where) — names as whole words
export function presentOne(text, f) {
  const shaped = shapeNum(text);
  if (f.row.target?.type === 'area') {
    const head = shapeNum(String(f.row.why || '').split('(')[0].trim());
    if (head && !shaped.includes(head)) return false;
    const item = itemName(f.row.item);
    const mode = String(f.row.act || '').replace(/^farm\./, '');
    const modeKo = MODE_KO[mode] || '';
    if (item ? !word(text, item) : !(text.includes(f.row.act) || (modeKo && text.includes(modeKo)))) return false;
    const grounds = [...new Set(f.live.map((t) => t[2]).filter(Boolean))];
    if (grounds.length) return grounds.every((g) => word(text, g));
    // no tile left out (noplot, tool, nocan …): the whole words of the failure (numbers aside, at most 40 letters)
    const whole = shapeNum(String(f.row.why || '').slice(0, 40));
    return !!whole && shaped.includes(whole);
  }
  const why = shapeNum(String(f.row.why || '').slice(0, 12));
  return f.live.some((t) => coordIn(text, t[0], t[1])) && (!why || shaped.includes(why)) && (!f.row.state?.tileset || word(text, f.row.state.tileset));
}
// Removes farm.tile_fails from a report JSON line before checking whether the failure is already in the prompt.
export function stripFarmTileFails(text) {
  const s = String(text || '');
  if (!s.includes('"tile_fails"')) return s;
  const lines = s.split('\n');
  let changed = false;
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];
    if (!line.includes('"tile_fails"')) continue;
    const t = line.trim();
    if (t.startsWith('{') && t.endsWith('}')) {
      try {
        const obj = JSON.parse(t);
        if (obj && typeof obj === 'object' && obj.farm && typeof obj.farm === 'object' && 'tile_fails' in obj.farm) {
          const copy = { ...obj, farm: { ...obj.farm } };
          delete copy.farm.tile_fails;
          lines[i] = JSON.stringify(copy);
          changed = true;
          continue;
        }
      } catch { /* fall through to regex */ }
    }
    const stripped = line.replace(/,"tile_fails":"(?:\\.|[^"\\])*"|"tile_fails":"(?:\\.|[^"\\])*",?/g, '');
    if (stripped !== line) { lines[i] = stripped; changed = true; }
  }
  return changed ? lines.join('\n') : s;
}

// a group is in the prompt when its latest failure is
export function present(text, group) { return presentOne(String(text || ''), group.fails[group.fails.length - 1]); }

// ---------------------------------------------------------------- the words

export function when(t, nowSec) {
  if (!(t > 0)) return '때 모름';
  return clockRel(t, nowSec * 1000) || '때 모름';
}
const some = (tiles, n = LIMITS.tilesShown) => `${tiles.slice(0, n).map((t) => `(${t[0]},${t[1]})`).join(' ')}${tiles.length > n ? ` 외 ${tiles.length - n}칸` : ''}`;
const stepWords = (s) => `${s.do} ${s.mode}${s.item ? ` ${s.item}` : ''} (where ${s.where || '정하지 않음'})`;

// shown: the tiles and the changed grounds the block already wrote by their coordinates, and the chain's links it wrote (a later group
// says "위 기록과 같은" for them instead of writing them again; a tile told only in "외 n칸" is not one of them)
const listed = (tiles, n = LIMITS.tilesShown) => tiles.slice(0, n);
function groupLine(g, store, nowSec, shown) {
  const last = g.fails[g.fails.length - 1].row;
  const times = [...new Set(g.fails.map((x) => when(x.row.t, nowSec)))];
  const mode = String(g.act || '').replace(/^farm\./, '');
  const modeLabel = MODE_KO[mode] || g.act;
  let s = `- ${times.join('·')} ${modeLabel}${g.item ? ` ${g.item}` : ''}(${g.where || '정하지 않음'}): `;
  if (last.target?.type === 'area') {
    s += `범위 ${last.target.name || g.where}에서 막힘 — 모드가 본 까닭 "${last.why}".`;
    const more = g.fails.reduce((a, x) => Math.max(a, x.unknownMore || 0), 0);
    if (g.tiles.length) {
      const grounds = [...new Set(g.tiles.map((t) => t[2]).filter(Boolean))];
      const fresh = g.tiles.filter((t) => !shown.tiles.has(`${t[0]},${t[1]}`)), again = g.tiles.length - fresh.length;
      for (const t of listed(fresh)) shown.tiles.add(`${t[0]},${t[1]}`);
      const list = [fresh.length ? some(fresh) : '', again ? `위 기록과 같은 칸 ${again}칸` : ''].filter(Boolean).join(', ');
      s += ` 땅이 맞지 않아 뺀 칸: ${list}${more ? `(기록에 없는 ${more}칸 더)` : ''}${grounds.length ? `, ${grounds.length === 1 ? `모두 ${grounds[0]}` : `땅 ${grounds.join('·')}`}` : ''}.`;
    } else if (more) s += ` 땅이 맞지 않아 뺀 칸 ${more}칸(좌표 기록 없음, 지금도 그런지 모름).`;
    const sg = last.state?.seedGrounds;
    if (sg?.length) s += ` ${g.item || '그 씨앗'}이(가) 자라는 땅: ${sg.join('·')}`;
  } else {
    for (const t of listed(g.tiles)) shown.tiles.add(`${t[0]},${t[1]}`);
    s += `칸 ${some(g.tiles)}에서 막힘 — 모드가 본 까닭 "${last.why}"${last.state?.tileset ? `(땅 ${last.state.tileset})` : ''}.`;
  }
  const all = g.fails.flatMap((x) => x.changed), ck = (c) => `${c.x},${c.y}|${c.to}`;
  const changed = all.filter((c) => !shown.changed.has(ck(c))), same = all.length - changed.length;
  for (const c of listed(changed)) shown.changed.add(ck(c));
  const told = changed.length ? `${listed(changed).map((c) => `(${c.x},${c.y}) 땅 ${c.to}로 바뀜`).join(', ')}${changed.length > LIMITS.tilesShown ? ` 외 ${changed.length - LIMITS.tilesShown}칸` : ''}` : '';
  const words = [told, same ? `위 기록과 같은 칸 ${same}칸` : ''].filter(Boolean).join(', ');
  if (words) s += `\n  지금 달라짐: ${words}`;
  return s;
}

function segWords(seg, store) {
  const u = store.run(seg.run);
  const a = (u?.acts || []).find((x) => x.where === seg.where && x.act === `farm.${seg.mode}`);
  const ts = a && Object.keys(a.tilesets || {}).length ? `(땅 ${Object.entries(a.tilesets).map(([k, n]) => `${k} ${n}칸`).join(', ')})` : '';
  const verb = { plant: '심음', hoe: '일굼', water: '물 줌', harvest: '거둠', fill: '물 뜸' }[seg.mode] || '함';
  const done = a ? `${seg.where}에서 ${a.ok}칸 ${verb}${ts}` : `${seg.where}에서 끝남`;
  return `${seg.completed ? '완료' : '완료 아님'}: ${done}`;
}

function chainLines(g, store, nowSec, hostName, shown) {
  const c = g.chain, out = [];
  const again = (l, kind) => { const k = `${kind}|${l.chat.id}|${l.seg?.run || ''}`; if (shown.links.has(k)) return true; shown.links.add(k); return false; };
  const host = hostName ? `호스트(${hostName})` : '호스트';
  const said = (l) => `${when(l.chat.t, nowSec)} "${l.chat.text}" — 따름(보고 ${l.order.report})`;
  if (c.fixed || c.open.length) {
    out.push(`- 그 뒤 ${host}가 너에게 한 말과 네가 적은 지시 상태:`);
    if (c.fixed) out.push(again(c.fixed, 'fixed') ? `  · 바로잡아 성공으로 이어진 말: 위 기록에 적은 보고 ${c.fixed.order.report}의 말과 같음.`
      : `  · 바로잡아 성공으로 이어진 말: ${said(c.fixed)}. 그 답의 계획 "${stepText(c.fixed.step)}" → ${segWords(c.fixed.seg, store)}.`);
    for (const l of c.open) out.push(again(l, 'open') ? `  · 따랐으나 그때 해결 못 함: 위 기록에 적은 보고 ${l.order.report}의 말과 같음.` : `  · 따랐으나 그때 해결 못 함: ${said(l)}. 그 답의 계획 "${l.plan.goal}"`);
  } else if (c.doneElse) {
    const k = `done|${c.doneElse.run}`;
    out.push(shown.links.has(k) ? '- 그 뒤 같은 일이 된 기록: 위 기록에 적은 것과 같음' : `- 그 뒤 같은 일이 된 기록: ${segWords(c.doneElse, store)}`);
    shown.links.add(k);
  }
  return out;
}

function endedFarmStep(report, goalFacts) {
  const gf = goalFacts ? readGoalFacts(goalFacts) : { known: false, last: null };
  const last = gf.known && gf.last?.do === 'farm' ? gf.last : null;
  const text = String(report?.last_ended?.text || report?.goal?.text || '');
  const parsed = planSteps(text)[0] || null;
  if (parsed && parsed.do === 'farm') {
    const mode = last?.mode || parsed.mode || '';
    if (!mode) return null;
    return { do: 'farm', mode, item: itemName(last?.item || parsed.item), where: parsed.where || '' };
  }
  const mm = text.match(/\bmode=(\w+)/);
  const im = text.match(/\bitem=([^\s·]+)/);
  const wm = text.match(/\bwhere=([^\s·]+)/);
  const mode = last?.mode || (mm ? mm[1] : '');
  if (!mode) return null;
  if (!last && !text.includes('밭')) return null;
  return { do: 'farm', mode, item: itemName(last?.item || (im ? im[1] : '')), where: wm ? wm[1] : '' };
}

export function resultHostChain({ store, report, goalFacts = null, nowSec = Date.now() / 1000, hostName = '' } = {}) {
  if (!store || !report) return '';
  if (!String(report.why_ended || '').includes('막힘')) return '';
  const step = endedFarmStep(report, goalFacts);
  if (!step) return '';
  const plots = plotSet(readFarmPlots(store.dir));
  const wayMem = readWayMemory(store.dir);
  const groups = failGroups(store, [step], { plots, wayMem, persistentOnly: false });
  const withChain = groups.filter((g) => g.chain && (g.chain.fixed || g.chain.open.length || g.chain.doneElse));
  if (!withChain.length) return '';
  const shown = { tiles: new Set(), changed: new Set(), links: new Set() };
  const lines = ['끝난 농사 막힘 결과와 이어진 호스트 말 사슬(이번 보고의 why_ended 막힘과 같은 자리·일의 지난 기록):'];
  for (const g of withChain) lines.push(...chainLines(g, store, nowSec, hostName, shown));
  return lines.join('\n');
}
const stepText = (s) => `${s.do}${s.item ? ` ${s.item}` : ''}${s.count ? ` ${s.count}` : ''}${s.where ? ` ${s.where}` : ''}${s.mode ? ` mode=${s.mode}` : ''}`;

// the facts block: per step, its groups and their chains; a tile or a link of the chain a group before it in the block wrote is named
// as that one (groups of another where can hold the same tiles and the same host words)
export function factsText(groups, { store, nowSec = Date.now() / 1000, hostName = '', carried = false } = {}) {
  const lines = [];
  if (carried) lines.push('지난 판단에서 묻지 못한 지난 실패 사실 — 그 판단의 답이 고른 계획과 같은 일에서 전에 안 된 기록이다:');
  const bySteps = new Map(), shown = { tiles: new Set(), changed: new Set(), links: new Set() };
  for (const g of groups) { if (!bySteps.has(g.step)) bySteps.set(g.step, []); bySteps.get(g.step).push(g); }
  for (const [step, gs] of bySteps) {
    lines.push(`지난 실패 사실 — 앞선 답의 단계 "${stepWords(step)}"과 같은 일에서 전에 안 된 기록이 있다. 모드가 기록한 사실과 호스트가 한 말이고, 이번 보고에는 없던 것이다:`);
    for (const g of gs) { lines.push(groupLine(g, store, nowSec, shown)); lines.push(...chainLines(g, store, nowSec, hostName, shown)); }
  }
  return lines.join('\n');
}

export const REASK_END = '앞선 답은 아직 게임에 전해지지 않았고, 다시 쓴 답만 전해진다. 이 사실을 보고 계획을 고치거나, 그대로 가도 되면 앞선 답을 그대로 다시 쓴다(JSON 하나, say·order·standing·direction·project를 포함한 답 전체). recall은 쓰지 않는다.';
// what is added to the member's turn when it is asked once more (the facts block between its first answer and the request)
export function reaskText(answer, facts) {
  return ['', `너의 앞선 답: ${JSON.stringify(answer)}`, facts, REASK_END].join('\n');
}

// whether an answer's farm steps still take a failed tile of the groups (kept_place in the log)
export function keptPlace(answer, groups, plots) {
  const steps = answerSteps(answer);
  return groups.some((g) => steps.some((s) => s.do === 'farm' && s.mode && `farm.${s.mode}|${s.item}` === g.work
    && (g.tiles.length ? g.tiles.some((t) => inWhere(t[0], t[1], s.where, plots)) : sameWhere(s.where, g.where))));
}

// ---------------------------------------------------------------- one decision

export const LOG_FILE = 'fail-recheck.jsonl';
export const OFF_FILE = 'fail-recheck.off';
export const CARRY_TTL_MS = 30 * 60000;
const LASTING_KEYS = ['standing', 'direction', 'project', 'project_why'];
const stepsOf = (a) => ({ goal: a?.goal ?? null, plan: a?.plan ?? null });

// on(): the switch (config failRecheck.on and logs/fail-recheck.off, read on every call); members: the members asked (null: all).
// One decision (run): the answer is set with a farm step with a mode -> its failure groups (failGroups) -> those not in this decision's
// prompt -> asked once more when one more call fits (lastCallSec >= the member's p90), else the facts go into the member's next turn
// (carried: once, within CARRY_TTL_MS, in the bridge's memory only). The second answer replaces the first only when it is an answer
// (no recall) that passes the answer's shape check; else the first stays and the facts go to the next turn. Never throws.
export function createFailRecheck({ on = () => true, members = null, logsDir = null, now = () => Date.now() }) {
  const carry = new Map();   // world/member -> {text, atMs}
  const write = (o) => { if (!logsDir) return; try { fs.appendFileSync(path.join(logsDir, LOG_FILE), JSON.stringify({ t: new Date(now()).toISOString(), ...o }) + '\n'); } catch { /* the log never stops a decision */ } };
  const brief = (L) => ({ groups: L.groups.length, present: L.present, reasked: !!L.reasked, reask_ok: L.reask_ok, reask_ms: L.reask_ms, not_asked: L.not_asked, changed: L.changed, kept_place: L.kept_place, facts_chars: L.facts_chars, find_ms: L.find_ms, next_turn: L.next_turn || undefined, error: L.error });
  return {
    on: (member) => !!on() && (!members || members.includes(member)),
    // the facts a decision could not ask about, for this member's next turn (taken once)
    carried(key) {
      const c = carry.get(key);
      if (!c) return '';
      carry.delete(key);
      return now() - c.atMs <= CARRY_TTL_MS ? c.text : '';
    },
    resultChain({ ctx, report, goalFacts = null, nowSec = now() / 1000, hostName = '' } = {}) {
      try { return ctx?.store ? resultHostChain({ store: ctx.store, report, goalFacts, nowSec, hostName }) : ''; }
      catch { return ''; }
    },
    async run({ loop, chat, baseTurn, budget = 0, recvAt, deadlineMs, p90Sec = 10, aborted = () => false, member, world, key = `${world}/${member}`, ctx = null, reportId = null, trigger, hostName = '' }) {
      const first = loop?.answer;
      if (!first || loop.error || first.decision !== 'set' || !ctx?.store) return null;
      const steps = answerSteps(first).filter((s) => s.do === 'farm' && s.mode);
      if (!steps.length) return null;
      const L = { member, world, report_id: reportId, trigger, steps: steps.map((s) => `${s.mode} ${s.item || '-'} ${s.where || '-'}`), groups: [], reasked: false };
      const t0 = now();
      let groups, plots;
      try {
        plots = plotSet(readFarmPlots(ctx.store.dir));
        groups = failGroups(ctx.store, steps, { plots });
      } catch (e) { L.error = String(e?.message || e).slice(0, 200); write(L); return null; }
      L.find_ms = now() - t0;
      if (!groups.length) return null;
      L.groups = groups.map((g) => ({ key: g.key, step: g.step.i, runs: [...new Set(g.fails.map((x) => x.row.run))], ids: g.fails.map((x) => x.row.id), tiles: g.tiles.length,
        changed: g.fails.reduce((a, x) => a + x.changed.length, 0), unknown_more: g.fails.reduce((a, x) => a + x.unknownMore, 0),
        chain: g.chain.fixed ? { fixed: g.chain.fixed.chat.id, run: g.chain.fixed.seg.run } : g.chain.doneElse ? { done_else: g.chain.doneElse.run } : null, open: g.chain.open.map((l) => l.chat.id) }));
      const handle = {
        facts: null, log: L,
        done(went = true) {
          L.went = !!went;
          write(L);
          return brief(L);
        },
      };
      const gone = () => { if (!aborted()) return false; loop.error = 'aborted'; loop.detail = '모드가 연결을 끊음'; delete loop.answer; L.not_asked = L.not_asked || 'aborted'; return true; };
      try {
        const turn0 = composeTurn(baseTurn, loop.rounds || [], { searchesLeft: 0, budget, forceFinal: false });
        const turn0ForPresent = stripFarmTileFails(turn0);
        const left = groups.filter((g) => !present(turn0ForPresent, g));
        L.present = groups.length - left.length;
        if (!left.length) { L.not_asked = 'present'; return handle; }
        const nowSec = (ctx.recvAt > 0 ? ctx.recvAt : now()) / 1000;
        const facts = factsText(left, { store: ctx.store, nowSec, hostName });
        L.facts_chars = facts.length; L.asked_groups = left.map((g) => g.key);
        L.facts_text = facts;   // the block as the member reads it (fail-recheck.jsonl only; the prompt dump keeps the first turn)
        const deadline = recvAt + deadlineMs;
        const sec = lastCallSec((deadline - now()) / 1000);
        if (!sec || sec < p90Sec) {
          L.not_asked = 'no_time'; L.left_s = Math.round((deadline - now()) / 1000);
          carry.set(key, { text: factsText(left, { store: ctx.store, nowSec, hostName, carried: true }), atMs: now() }); L.next_turn = true;
          return handle;
        }
        const turn = `${turn0}\n${reaskText(first, facts)}`;
        const r2 = await chat(turn, sec);
        loop.calls.push({ ms: r2?.ms, ok: !!r2?.ok, timeoutSec: sec, chars: turn.length, usage: r2?.usage || null, fail_reask: true });
        L.reasked = true; L.reask_ms = r2?.ms;
        if (gone()) return handle;
        const a2 = r2?.ok ? firstJson(r2.text) : null;
        // the second answer passes the same shape check as any answer to the mod (on a copy, without the lasting fields)
        const probe = a2 && a2.decision !== 'recall' ? structuredClone(a2) : null;
        if (probe) takeFields(probe);
        const bad2 = probe ? shape(probe, [], []) : null;
        if (!a2 || a2.decision === 'recall' || bad2) {
          L.reask_ok = false; L.reask_error = !r2?.ok ? String(r2?.detail || 'failed').slice(0, 200) : !a2 ? 'parse' : bad2 ? `shape: ${bad2}` : 'recall';
          carry.set(key, { text: factsText(left, { store: ctx.store, nowSec, hostName, carried: true }), atMs: now() }); L.next_turn = true;
          return handle;
        }
        L.reask_ok = true;
        L.reask_answer = String(r2.text || '').slice(0, 2000);   // the member's second answer as it came
        const answer = { ...a2 }; delete answer.recall; delete answer.prefetch;
        loop.answer = answer; loop.last = r2;
        loop.prefetch = Array.isArray(a2.prefetch) ? a2.prefetch.slice(0, 3) : null;
        handle.facts = facts;
        L.first = stepsOf(first); L.final = stepsOf(answer);
        L.changed = JSON.stringify(L.first) !== JSON.stringify(L.final) || first.decision !== answer.decision;
        L.kept_place = keptPlace(answer, left, plots);
        const lastingDiff = LASTING_KEYS.filter((k) => JSON.stringify(first[k] ?? null) !== JSON.stringify(answer[k] ?? null));
        if (lastingDiff.length) L.lasting_diff = lastingDiff;
        return handle;
      } catch (e) { L.error = String(e?.message || e).slice(0, 200); return handle; }
    },
  };
}
