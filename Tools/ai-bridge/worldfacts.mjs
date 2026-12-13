// worldfacts.mjs — reads the mod's body.world_facts v3 side value (Core/AIReportWorld.BridgeJson) under sidefacts.mjs.
// Missing, mismatched version, or malformed required fields return known: false with a warning and never fall back to report text.
import { readSide, markSide } from './sidefacts.mjs';

export const WORLD_FACTS_V = 3;

const isObj = (v) => v != null && typeof v === 'object' && !Array.isArray(v);
const isIntMin = (v, min) => Number.isInteger(v) && v >= min;

function livePaths(rows) {
  if (!Array.isArray(rows)) return null;
  const live = new Set(), ids = new Set();
  for (const row of rows) {
    if (!Array.isArray(row) || row.length !== 3 || !row.every(n => isIntMin(n, -0x80000000) && n <= 0x7fffffff)
        || row[0] <= 0 || ids.has(row[0])) return null;
    ids.add(row[0]);
    live.add(row.join(','));
  }
  return live;
}

function parseWorldV3(raw) {
  if (!isObj(raw.smelt)) return { why: 'invalid smelt' };
  const sm = raw.smelt;
  if (typeof sm.has_alert !== 'boolean' || typeof sm.has_overlap !== 'boolean' || typeof sm.has_deferred !== 'boolean') {
    return { why: 'invalid smelt flags' };
  }
  if (!Array.isArray(sm.stations)) return { why: 'invalid smelt.stations' };
  const stations = [];
  for (const s of sm.stations) {
    if (!isObj(s) || typeof s.key !== 'string' || !s.key
      || typeof s.pending_item !== 'string' || !isIntMin(s.pending, 0)
      || typeof s.out_item !== 'string' || !isIntMin(s.out_now, 0)
      || !isIntMin(s.left_s, -1)
      || typeof s.done_est !== 'boolean' || typeof s.stalled !== 'boolean') {
      return { why: 'invalid smelt.stations entry' };
    }
    stations.push({
      key: s.key,
      pendingItem: s.pending_item,
      pending: s.pending,
      outItem: s.out_item,
      outNow: s.out_now,
      leftS: s.left_s,
      doneEst: s.done_est,
      stalled: s.stalled,
    });
  }
  if (!isObj(raw.cook) || typeof raw.cook.has_output !== 'boolean') return { why: 'invalid cook' };
  if (!isObj(raw.food) || !isIntMin(raw.food.hunger, -1)) return { why: 'invalid food' };
  if (!isObj(raw.farm) || typeof raw.farm.has_work !== 'boolean') return { why: 'invalid farm' };
  if (!isObj(raw.experience) || !Array.isArray(raw.experience.recent)) return { why: 'invalid experience.recent' };
  const recent = [];
  for (const e of raw.experience.recent) {
    if (!isObj(e) || !isIntMin(e.i, 0)
      || typeof e.kind !== 'string' || !e.kind
      || typeof e.item !== 'string' || !e.item
      || !isIntMin(e.count, 0)
      || !isIntMin(e.ago_s, -1)
      || typeof e.done !== 'boolean') {
      return { why: 'invalid experience.recent entry' };
    }
    recent.push({
      i: e.i,
      kind: e.kind,
      item: e.item,
      count: e.count,
      agoS: e.ago_s,
      done: e.done,
    });
  }
  return {
    value: {
      smelt: { hasAlert: sm.has_alert, hasOverlap: sm.has_overlap, hasDeferred: sm.has_deferred, stations },
      cook: { hasOutput: raw.cook.has_output },
      food: { hunger: raw.food.hunger },
      farm: { hasWork: raw.farm.has_work },
      experience: { recent },
      ...(raw.no_path_live === undefined ? {} : { noPathLive: livePaths(raw.no_path_live) }),
    },
  };
}

export function readWorldFacts(raw) {
  const r = readSide({ world_facts: raw }, 'world_facts', {
    v: WORLD_FACTS_V,
    parse: parseWorldV3,
    unknown: '제련·요리·음식·밭·경험 값을 알 수 없음',
  });
  if (!r.known) {
    return markSide('world_facts', {
      known: false,
      warning: r.warning,
      smelt: { hasAlert: false, hasOverlap: false, hasDeferred: false, stations: [] },
      cook: { hasOutput: false },
      food: { hunger: -1 },
      farm: { hasWork: false },
      experience: { recent: [] },
    }, { provided: raw != null });
  }
  return markSide('world_facts', { known: true, warning: '', ...r.value }, { provided: raw != null });
}

export function smeltOf(wf, nm) {
  const res = { known: Boolean(wf?.known), pending: 0, out: 0, secs: null, doneEst: false, stalled: false };
  if (!wf?.known || !nm) return res;
  for (const s of wf.smelt.stations) {
    if (s.outItem === nm && s.outNow > 0) res.out += s.outNow;
    if (s.pendingItem !== nm || s.pending <= 0) continue;
    res.pending += s.pending;
    if (s.stalled || s.leftS < 0) res.stalled = true;
    else if (s.doneEst) res.doneEst = true;
    else res.secs = Math.max(res.secs ?? 0, s.leftS);
  }
  return res;
}
