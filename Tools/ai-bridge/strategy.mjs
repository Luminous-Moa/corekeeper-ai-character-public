// strategy.mjs — upper multi-turn deep-thought session (Opus, 1h prompt cache) + game-ID-linked memory graph
// + deterministic no-summary session recovery.
//
// Switch off (the default): zero files read/written, zero logs, zero prompt bytes changed.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { clockAbs, clockRel, oneMeal, evLine } from './memrender.mjs';
import { BIOME_KO, talkNames } from './memderive.mjs';
import { createItemNames, displayKo, normKey } from './item-names.mjs';
import { firstJson } from './recall-loop.mjs';
import { readState as readLastingState, DEFAULT_DIRECTION } from './lasting.mjs';
import { parseTeamBase } from './surface-multiturn.mjs';
import { parseRawWatch, normalizeMemoWatch, isWatchActive, formatWatchTag, renderRelatedWatches } from './strategy-watch.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let cachedBriefTpl = null;
function loadBriefTpl() {
  if (cachedBriefTpl === null) {
    const f = path.join(HERE, 'strategy-brief.md');
    cachedBriefTpl = fs.existsSync(f) ? fs.readFileSync(f, 'utf8').replace(/^\uFEFF/, '').replace(/\r\n/g, '\n').trim() : '';
  }
  return cachedBriefTpl;
}
export const BRIEF_TPL = loadBriefTpl();
export const MARK_ON = 'upper-strategy.on';
export const MARK_OFF = 'upper-strategy.off';
export const SESSION_FILE = 'strategy-session.json';
export const HISTORY_FILE = 'strategy-history.jsonl';
export const MEMOS_FILE = 'strategy-memos.jsonl';
export const LOG_FILE = 'strategy.jsonl';

const WORLD_RE = /^[0-9a-f]{32}$/;
const ONE_HOUR_MS = 58 * 60 * 1000;   // refresh session cleanly before 1h cache TTL expires

const isObj = (v) => !!v && typeof v === 'object' && !Array.isArray(v);
const str = (v) => (typeof v === 'string' ? v.trim() : '');
const cut = (s, n) => { const t = String(s || '').replace(/\s+/g, ' ').trim(); return t.length > n ? `${t.slice(0, n - 1)}…` : t; };

function atomicWrite(file, content) {
  const dir = path.dirname(file);
  if (!fs.existsSync(dir)) return false;
  const tmp = `${file}.${process.pid}.${Date.now()}.tmp`;
  try {
    fs.writeFileSync(tmp, content, 'utf8');
    fs.renameSync(tmp, file);
    return true;
  } catch (e) {
    try { fs.rmSync(tmp, { force: true }); } catch { /* */ }
    throw e;
  }
}

function readJsonOr(file, fallback = null) {
  try {
    return JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
  } catch { return fallback; }
}

function readJsonl(file) {
  try {
    if (!fs.existsSync(file)) return [];
    return fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '').split('\n')
      .map((l) => l.trim()).filter(Boolean)
      .map((l) => { try { return JSON.parse(l); } catch { return null; } })
      .filter(Boolean);
  } catch { return []; }
}

export function strategyBriefFor(name) {
  return loadBriefTpl().split('{{name}}').join(name || 'Claude');
}

export function tileToCellKey(tileStr) {
  const cleaned = String(tileStr || '').replace(/^\s*tile:/i, '');
  const m = /^\s*(-?\d+)\s*,\s*(-?\d+)\s*$/.exec(cleaned);
  if (!m) return null;
  return `cell:${Math.floor(Number(m[1]) / 16)},${Math.floor(Number(m[2]) / 16)}`;
}

// Allowed object keys for this character's open knowledge (creatures require direct sight in view.seen).
export function allowedObjectsOf(game, view, extraKeys = []) {
  const out = new Set();
  const allow = (k) => {
    if (typeof k !== 'string' || !/^o:\d+$/.test(k)) return;
    const n = game?.nodes?.[k];
    if (n?.type === 'Creature' && view && (!view.seen || !view.seen.has(k))) return;
    out.add(k);
  };
  if (view?.open) {
    for (const k of view.open) allow(k);
  } else {
    for (const k of extraKeys) allow(k);
  }
  return out;
}

const SANITIZE_JOSA = '이랑|으로|에서|에게|한테|까지|부터|처럼|보다|하고|이나|이야|이에요|예요|이라도|라도|이|가|은|는|을|를|의|에|께|로|와|과|랑|도|만|나|야|요|들|좀';
const SANITIZE_JOSA_END_RE = new RegExp(`(?:${SANITIZE_JOSA})+$`);
const SANITIZE_SINGLE_JOSA_END = /[로이가도는은을를의에와과만나야]$/;
const SANITIZE_NEAR_OK = new Set(['그', '저', '이', '요', '그런', '저런', '이런', '그냥', '좀', '또', '다시', '더', '빨리', '먼저', '일단', '아까', '지금', '여기', '거기', '저기', '다', '한', '두', '세', '네', '몇', '여러', '많이', '조금', '하나', '둘', '셋', '넷', '모든', '각']);
const squashName = (v) => String(v || '').toLowerCase().replace(/\s+/g, '');
const escRe = (x) => x.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
const SANITIZE_CACHE = new WeakMap();

function getSanitizeMatcher(game) {
  if (SANITIZE_CACHE.has(game)) return SANITIZE_CACHE.get(game);
  const list = [], vocab = new Set(), first = new Set(), last = new Map();
  const kindOf = (n) => ((n.role || []).includes('creature') || n.type === 'Creature' ? 'creature' : 'thing');
  for (const n of Object.values(game.nodes || {})) {
    for (const rawKo of [n?.ko, displayKo(n), ...(Array.isArray(n?.alias) ? n.alias : [])]) {
      if (!rawKo || typeof rawKo !== 'string') continue;
      const w = rawKo.trim().split(/\s+/);
      for (const x of w) if (x) vocab.add(x);
      if (w.length > 1) {
        first.add(w[0]);
        if (!last.has(w.at(-1))) last.set(w.at(-1), new Set());
        last.get(w.at(-1)).add(kindOf(n));
      }
    }
  }
  for (const [k, n] of Object.entries(game.nodes || {})) {
    if (!k.startsWith('o:') || !n) continue;
    const seen = new Set();
    const candidates = [n.name, n.ko, displayKo(n), n.en, ...(Array.isArray(n.alias) ? n.alias : [])];
    for (const rawX of candidates) {
      if (typeof rawX !== 'string' || !rawX.trim()) continue;
      const x = rawX.trim();
      const sq = squashName(x);
      if (seen.has(sq)) continue;
      seen.add(sq);
      const hangul = /[가-힣]/.test(x);
      if (/^\d+$/.test(sq) || (hangul ? sq.length < 2 : sq.length < 3)) continue;
      if (hangul && sq.length === 2 && SANITIZE_SINGLE_JOSA_END.test(sq) && vocab.has(sq[0])) continue;
      if (hangul && !/\s/.test(x) && last.has(x) && [...last.get(x)].some((kd) => kd !== kindOf(n))) continue;
      const body = x.split(/\s+/).map(escRe).join('\\s*');
      // Allow stacked Korean particles (e.g. "아제오스와의", "용광로에서는") while still blocking word-internal prefixes ("그림자").
      const re = hangul
        ? new RegExp(`(?<![가-힣A-Za-z0-9])(${body})(?=(?:${SANITIZE_JOSA})*(?![가-힣]))`, 'g')
        : new RegExp(`(?<![A-Za-z])(${body})(?![A-Za-z])`, 'gi');
      const one = hangul && !/\s/.test(x);
      list.push({ sq, k, re, hangul, isFirst: one && first.has(x), isLast: one && last.has(x) });
    }
  }
  list.sort((a, b) => b.sq.length - a.sq.length);
  const built = { list, vocab };
  SANITIZE_CACHE.set(game, built);
  return built;
}

// Masks any unverified/unseen game object names mentioned from pretraining knowledge before saving or injecting into Sonnet.
export function sanitizeUnseenText(text, game, allowedObjects) {
  const s = str(text);
  if (!s || !game?.nodes || !allowedObjects) return s;

  const allowedSq = new Set();
  for (const k of allowedObjects) {
    const n = game.nodes[k];
    if (!n) continue;
    for (const cand of [n.name, n.ko, displayKo(n), n.en, ...(Array.isArray(n.alias) ? n.alias : [])]) {
      if (typeof cand === 'string' && cand.trim()) allowedSq.add(squashName(cand));
    }
  }

  const { list, vocab } = getSanitizeMatcher(game);
  const st = squashName(s);
  const taken = [];
  const unseenSpans = [];

  for (const e of list) {
    if (!st.includes(e.sq)) continue;
    for (const m of s.matchAll(e.re)) {
      const a = m.index, b = a + m[1].length;
      if (taken.some(([x, y]) => a < y && b > x)) continue;
      if (e.isFirst) {
        const nx = /^\s+([가-힣]+)/.exec(s.slice(b));
        if (nx && vocab.has(nx[1]) && !SANITIZE_NEAR_OK.has(nx[1])) continue;
      }
      if (e.isLast) {
        const pv = /([가-힣]+)\s+$/.exec(s.slice(0, a));
        if (pv && !SANITIZE_NEAR_OK.has(pv[1]) && !SANITIZE_JOSA_END_RE.test(pv[1])) continue;
      }
      taken.push([a, b]);
      if (!allowedObjects.has(e.k) && !allowedSq.has(e.sq)) {
        unseenSpans.push([a, b]);
      }
    }
  }

  if (!unseenSpans.length) return s;
  unseenSpans.sort((x, y) => y[0] - x[0]);
  let out = s;
  for (const [a, b] of unseenSpans) {
    out = `${out.slice(0, a)}미확인 대상${out.slice(b)}`;
  }
  return out;
}

// Resolves a single raw link token into normalized game/memory keys within the character's observed scope.
export function normalizeLinkToken(raw, { game = null, allowedObjects = new Set(), eventIds = null, memoIds = null, historyIds = null, knownPeople = new Set(), knownBiomes = null } = {}) {
  let q = str(raw);
  if (!q) return [];
  { const m = /^(o:\d+)\s+\S/.exec(q); if (m) q = m[1]; }
  if (/^m:?\d+$/i.test(q)) {
    const id = `m${q.replace(/^m:?/i, '')}`;
    return !memoIds || memoIds.has(id) ? [id] : [];
  }
  if (/^s:?\d+$/i.test(q)) {
    const id = `s${q.replace(/^s:?/i, '')}`;
    return !historyIds || historyIds.has(id) ? [id] : [];
  }
  if (/^e:\d+(?:~\d+)?$/i.test(q)) {
    const body = q.slice(2);
    if (body.includes('~')) {
      const [a, b] = body.split('~').map(Number);
      if (!Number.isSafeInteger(a) || !Number.isSafeInteger(b)) return [];
      if (!eventIds) return [`e:${a}`];
      const lo = Math.min(a, b), hi = Math.max(a, b);
      const hit = [];
      for (const id of eventIds) {
        if (id >= lo && id <= hi) {
          hit.push(`e:${id}`);
          if (hit.length >= 16) break;
        }
      }
      return hit;
    }
    const id = Number(body);
    if (!Number.isSafeInteger(id)) return [];
    return !eventIds || eventIds.has(id) ? [`e:${id}`] : [];
  }
  if (/^cell:-?\d+,-?\d+$/.test(q)) return [q];
  if (/^tile:-?\d+,-?\d+$/.test(q)) {
    const c = tileToCellKey(q.slice(5));
    return c ? [c] : [];
  }
  if (/^\(?\s*-?\d+\s*,\s*-?\d+\s*\)?$/.test(q)) {
    const c = tileToCellKey(q.replace(/[()]/g, ''));
    return c ? [c] : [];
  }
  if (/^area:\s*\S/i.test(q)) {
    const a = q.replace(/^area:\s*/i, '').trim();
    const hit = BIOME_KO[a] ? a : Object.entries(BIOME_KO).find(([en, ko]) => en.toLowerCase() === a.toLowerCase() || ko === a || ko.split(/[()·]/).some((x) => x && x === a))?.[0];
    if (!hit) return knownBiomes?.has(`area:${a}`) ? [`area:${a}`] : [];
    const key = `area:${hit}`;
    return !knownBiomes || knownBiomes.has(key) ? [key] : [];
  }
  if (/^(p|player):\s*\S/i.test(q)) {
    const name = q.replace(/^(p|player):\s*/i, '').replace(/\s*\([^)]*\)\s*$/, '').trim();
    if (!name) return [];
    const match = [...knownPeople].find((p) => p.toLowerCase() === name.toLowerCase());
    return match ? [`p:${match}`] : (knownPeople.size === 0 ? [`p:${name}`] : []);
  }
  if (/^o:\d+$/.test(q)) return allowedObjects.has(q) ? [q] : [];

  // Bare name resolution: biomes, people, or allowed game objects.
  const ql = q.toLowerCase(), qn = normKey(q);
  const out = [];
  for (const [en, ko] of Object.entries(BIOME_KO)) {
    if (en.toLowerCase() === ql || ko.toLowerCase() === ql || ko.split(/[()·]/).some((x) => x && x.toLowerCase() === ql)) {
      const key = `area:${en}`;
      if (!knownBiomes || knownBiomes.has(key)) out.push(key);
    }
  }
  for (const p of knownPeople) {
    if (p.toLowerCase() === ql) out.push(`p:${p}`);
  }
  if (game?.nodes) {
    const exact = [];
    for (const k of allowedObjects) {
      const n = game.nodes[k];
      if (!n) continue;
      const names = [n.name, n.ko, displayKo(n), n.en].filter(Boolean);
      if (names.some((x) => x.toLowerCase() === ql || normKey(x) === qn)) exact.push(k);
    }
    if (exact.length === 1) out.push(exact[0]);
    else if (exact.length > 1) out.push(...exact);
  }
  return [...new Set(out)];
}

export function normalizeMemoLinks(rawLinks, env) {
  if (!Array.isArray(rawLinks)) return [];
  const out = [];
  for (const raw of rawLinks) {
    for (const k of normalizeLinkToken(raw, env)) {
      if (!out.includes(k)) out.push(k);
    }
  }
  return out;
}

export function supersedesIdsOf(val) {
  const raw = Array.isArray(val) ? val : (typeof val === 'string' ? val.split(/[\s,]+/) : []);
  const out = [];
  for (const tok of raw) {
    const t = str(tok);
    if (!/^m:?\d+$/i.test(t)) continue;
    const id = `m${t.replace(/^m:?/i, '')}`;
    if (!out.includes(id)) out.push(id);
  }
  return out;
}

// Active memos excluding any superseded by a later memo.
export function activeMemos(memos = []) {
  const replaced = new Set();
  for (const m of memos) {
    for (const sid of supersedesIdsOf(m?.supersedes)) replaced.add(sid);
  }
  return memos.filter((m) => m && m.id && !replaced.has(m.id));
}

export function keyLabel(k, game) {
  if (!k) return '';
  if (k.startsWith('o:') && game?.nodes?.[k]) return displayKo(game.nodes[k]) || game.nodes[k].name || k;
  if (k.startsWith('area:')) { const a = k.slice(5); return BIOME_KO[a] ? `${BIOME_KO[a]}(${a})` : k; }
  return k;
}

// Extracts a compact, JSON-comparable strategic state snapshot from a 4-zone report.
export function extractSnapshot(report = {}, { worldLasting = null, member = 'claude', hostName = '', answeredIds = null } = {}) {
  const work = report?.state?.work || {};
  const body = report?.state?.body || {};
  const world = report?.state?.world || {};
  const me = body?.me || {};

  const vitals = {
    hp: me.hp ?? null,
    hunger: me.hunger ?? null,
    tile: me.tile ?? null,
    core_dist: me.core_dist ?? null,
  };
  const worn = body?.inventory_actions?.equipment ?? me.equipment ?? null;
  const gear = me.gear ?? null;
  const bag = me.bag ?? {};
  const graves = Array.isArray(body.lost_on_down) ? body.lost_on_down : [];

  // Base stock & facilities summary: preserve mod notices without arbitrary slicing.
  const stockLines = Array.isArray(world?.team?.base) ? [...world.team.base] : [];
  const facilities = {
    base: world.base ?? null,
    memory: world.memory ?? null,
    smelt: world.smelt_stations ?? null,
    cook: world.cook ? { pots: world.cook.pots, ready: world.cook.ready, cooking: world.cook.cooking } : null,
    farm: world.farm ? { plots: world.farm.plots, ripe: world.farm.ripe, growing: world.farm.growing, empty: world.farm.empty, water_can: world.farm.water_can, next_ripe_s: world.farm.next_ripe_s } : null,
  };
  const canDo = {
    hunt: world?.can_do?.hunt ?? null,
    smelt: world?.can_do?.smelt ?? null,
    gather: world?.can_do?.gather ?? null,
    craft: world?.can_do?.craft ?? null,
  };
  const places = Array.isArray(world.places) ? [...world.places] : [];
  const mates = isObj(world?.team?.members) || Array.isArray(world?.team?.members)
    ? world.team.members
    : null;
  const coop = world?.team?.coop ?? null;
  const workNow = (work.goal_now || work.plan) ? { goal_now: work.goal_now ?? null, plan: work.plan ?? null } : null;
  const hostOrders = Array.isArray(work.host_orders)
    ? work.host_orders.filter((o) => o && o.closed !== true && !['답함', '끝남', '밀려남'].includes(o.state) && !(answeredIds && answeredIds.has(o.id)))
    : [];
  const avoid = Array.isArray(work.avoid) ? work.avoid : [];

  let direction = DEFAULT_DIRECTION;
  let standing = [];
  if (isObj(worldLasting)) {
    if (isObj(worldLasting.direction) && str(worldLasting.direction.text)) direction = str(worldLasting.direction.text);
    const mine = Array.isArray(worldLasting?.members?.[member]?.standing) ? worldLasting.members[member].standing : [];
    standing = mine.map((it) => `${it.id}[${it.kind || 'role'}] ${it.text}`);
  }

  return {
    vitals, worn, gear, bag, graves, stockLines, facilities, canDo, places, mates, coop, workNow,
    host: world.host ?? (hostName ? { name: hostName } : null),
    hostOrders, avoid, lasting: { direction, standing },
  };
}

function diffMap(curr = {}, prev = {}) {
  const out = [];
  const keys = new Set([...Object.keys(prev || {}), ...Object.keys(curr || {})]);
  for (const k of keys) {
    const c = curr?.[k], p = prev?.[k];
    if (JSON.stringify(c) === JSON.stringify(p)) continue;
    if (c === undefined || c === null) out.push(`${k}: 없음(이전 ${JSON.stringify(p)})`);
    else if (typeof c === 'number' && typeof p === 'number') {
      const d = c - p;
      out.push(`${k}: ${c}(${d >= 0 ? `+${d}` : d})`);
    } else out.push(`${k}: ${typeof c === 'object' ? JSON.stringify(c) : c}`);
  }
  return out;
}

function stripReadAge(s) {
  return String(s || '').replace(/\(\d+(?:초|분|시간)\s*전\s*읽음\)/g, '(읽음)').replace(/,\s*(?:방금|\d+(?:초|분|시간)\s*전)\s*읽음/g, '');
}

function parseLeadingInt(val) {
  const m = /^(\d+)/.exec(String(val ?? '').trim());
  return m ? Number(m[1]) : null;
}

function diffStockLines(curr = [], prev = []) {
  if (!Array.isArray(curr) || !curr.length) {
    return Array.isArray(prev) && prev.length ? ['기지 상자·재고 요약: 없음(이전 상자 해제 또는 표시 범위 밖)'] : [];
  }
  if (!Array.isArray(prev) || !prev.length) return curr;
  const pParsed = parseTeamBase(prev);
  const cParsed = parseTeamBase(curr);
  if (!pParsed || !cParsed) {
    const prevNorm = new Set((prev || []).map(stripReadAge));
    const currNorm = new Set((curr || []).map(stripReadAge));
    const added = (curr || []).filter((line) => !prevNorm.has(stripReadAge(line)));
    const removed = (prev || []).filter((line) => !currNorm.has(stripReadAge(line))).map((line) => `빠짐: ${stripReadAge(line)}`);
    return [...added, ...removed];
  }

  const out = [];
  const prevFac = new Set((pParsed.facilities || []).map(stripReadAge));
  const currFac = new Set((cParsed.facilities || []).map(stripReadAge));
  for (const f of cParsed.facilities || []) {
    if (!prevFac.has(stripReadAge(f))) out.push(f);
  }
  for (const f of pParsed.facilities || []) {
    if (!currFac.has(stripReadAge(f))) out.push(`시설 줄 빠짐: ${stripReadAge(f)}`);
  }
  for (const key of Object.keys(pParsed.summaries || {})) {
    if (!Object.hasOwn(cParsed.summaries, key)) out.push(`${key}: 없어짐(해제됨)`);
  }
  for (const key of cParsed.summaryOrder || []) {
    const cs = cParsed.summaries[key];
    const ps = pParsed.summaries[key];
    if (!ps) {
      const itemsText = Object.entries(cs.items || {}).map(([it, cnt]) => `${it} ${cnt}`).join('·');
      const notesText = cs.notes?.length ? (itemsText ? `·${cs.notes.join('·')}` : cs.notes.join('·')) : '';
      out.push(`${cs.header} ${itemsText}${notesText}`.trim());
      continue;
    }
    const scopeShrank = Number.isInteger(ps.chestCount) && Number.isInteger(cs.chestCount) && cs.chestCount < ps.chestCount;
    const itemParts = [];
    for (const [it, cnt] of Object.entries(cs.items || {})) {
      if (!Object.hasOwn(ps.items, it)) {
        itemParts.push(`${it}: 0 → ${cnt}`);
      } else if (ps.items[it] !== cnt) {
        const pn = parseLeadingInt(ps.items[it]), cn = parseLeadingInt(cnt);
        if (pn !== null && cn !== null && String(pn) === ps.items[it] && String(cn) === cnt) {
          const d = cn - pn;
          itemParts.push(`${it}: ${ps.items[it]} → ${cnt} (${d >= 0 ? `+${d}` : d})`);
        } else {
          itemParts.push(`${it}: ${ps.items[it]} → ${cnt}`);
        }
      }
    }
    for (const it of Object.keys(ps.items || {})) {
      if (!Object.hasOwn(cs.items, it)) {
        itemParts.push(scopeShrank ? `${it}: ${ps.items[it]} → 합계 미포함` : `${it}: ${ps.items[it]} → 0`);
      }
    }
    const notesChanged = JSON.stringify(ps.notes || []) !== JSON.stringify(cs.notes || []);
    if (notesChanged && cs.notes?.length) itemParts.push(`비고: ${cs.notes.join(' · ')}`);
    if (itemParts.length) {
      out.push(`${key} 수량 변화(${stripReadAge(cs.header)}): ${itemParts.join(', ')}`);
    } else if (stripReadAge(ps.header) !== stripReadAge(cs.header) || notesChanged) {
      out.push(stripReadAge(cs.header));
    }
  }
  return out;
}

export function formatStateDelta(curr, prev = null) {
  const v = curr.vitals || {};
  const vitalsLine = `체력 ${v.hp ?? '모름'} · 배고픔 ${v.hunger ?? '모름'} · 위치 (${v.tile ?? '모름'})${v.core_dist != null ? ` · 코어 거리 ${v.core_dist}` : ''}`;
  if (!prev) {
    const lines = [
      `내 몸: ${vitalsLine}`,
      `착용 장비: ${curr.worn ? JSON.stringify(curr.worn) : '확인된 착용 정보 없음'}`,
      `도구·무기: ${curr.gear ? JSON.stringify(curr.gear) : '없음'}`,
      `가방: ${Object.keys(curr.bag || {}).length ? JSON.stringify(curr.bag) : '비어 있음'}`,
    ];
    if (curr.graves?.length) lines.push(`회수할 무덤: ${JSON.stringify(curr.graves)}`);
    lines.push(`기지·시설·밭: ${JSON.stringify(curr.facilities)}`);
    if (curr.stockLines?.length) lines.push(`기지 상자·재고 요약:\n${curr.stockLines.map((l) => `  ${l}`).join('\n')}`);
    lines.push(`가능한 일(열린 범위): ${JSON.stringify(curr.canDo)}`);
    if (curr.places?.length) lines.push(`알려진 주요 위치: ${curr.places.join(' / ')}`);
    if (curr.workNow) lines.push(`지금 진행 중인 작업: ${JSON.stringify(curr.workNow)}`);
    if (curr.mates) lines.push(`동료 상태: ${JSON.stringify(curr.mates)}`);
    if (curr.coop) lines.push(`진행 중인 협동: ${JSON.stringify(curr.coop)}`);
    if (curr.host) lines.push(`호스트: ${JSON.stringify(curr.host)}`);
    if (curr.hostOrders?.length) lines.push(`열린 호스트 부탁: ${JSON.stringify(curr.hostOrders)}`);
    if (curr.avoid?.length) lines.push(`피할 곳: ${JSON.stringify(curr.avoid)}`);
    lines.push(`오래 가는 방향: ${curr.lasting?.direction || DEFAULT_DIRECTION}`);
    lines.push(`맡은 역할·약속: ${curr.lasting?.standing?.length ? curr.lasting.standing.join(' / ') : '없음'}`);
    return lines.join('\n');
  }

  const changes = [];
  if (JSON.stringify(curr.worn) !== JSON.stringify(prev.worn)) changes.push(`착용 장비 변경: ${JSON.stringify(curr.worn)}`);
  if (JSON.stringify(curr.gear) !== JSON.stringify(prev.gear)) changes.push(`도구·무기 변경: ${JSON.stringify(curr.gear)}`);
  const bagDiff = diffMap(curr.bag, prev.bag);
  if (bagDiff.length) changes.push(`가방 현재값(변경분): ${bagDiff.join(', ')}`);
  if (JSON.stringify(curr.graves) !== JSON.stringify(prev.graves)) changes.push(`무덤 상태 변경: ${curr.graves?.length ? JSON.stringify(curr.graves) : '모두 회수됨/없음'}`);
  if (JSON.stringify(curr.facilities) !== JSON.stringify(prev.facilities)) changes.push(`기지·시설·밭 변경: ${JSON.stringify(curr.facilities)}`);
  const stockAdded = diffStockLines(curr.stockLines, prev.stockLines);
  if (stockAdded.length) changes.push(`기지 상자·재고 갱신 줄:\n${stockAdded.map((l) => `  ${l}`).join('\n')}`);
  for (const sub of ['hunt', 'smelt', 'craft', 'gather']) {
    if (JSON.stringify(curr.canDo?.[sub]) !== JSON.stringify(prev.canDo?.[sub])) {
      changes.push(`가능한 일(${sub}) 변경: ${JSON.stringify(curr.canDo?.[sub])}`);
    }
  }
  const placeIdOf = (p) => String(p || '').trim().split(/\s+/)[0] || '';
  const prevPlaceById = new Map((prev.places || []).map((p) => [placeIdOf(p), p]));
  const currPlaceById = new Map((curr.places || []).map((p) => [placeIdOf(p), p]));
  const addedPlaces = (curr.places || []).filter((p) => !prevPlaceById.has(placeIdOf(p)));
  const removedPlaces = (prev.places || []).filter((p) => !currPlaceById.has(placeIdOf(p)));
  if (addedPlaces.length) changes.push(`새로 확인한 주요 위치: ${addedPlaces.join(' / ')}`);
  if (removedPlaces.length) changes.push(`표시에서 빠진 주요 위치: ${removedPlaces.join(' / ')}`);
  if (JSON.stringify(curr.workNow) !== JSON.stringify(prev.workNow)) changes.push(`진행 중인 작업 변경: ${JSON.stringify(curr.workNow)}`);
  if (JSON.stringify(curr.mates) !== JSON.stringify(prev.mates)) changes.push(`동료 상태 변경: ${JSON.stringify(curr.mates)}`);
  if (JSON.stringify(curr.coop) !== JSON.stringify(prev.coop)) changes.push(`협동 상태 변경: ${curr.coop ? JSON.stringify(curr.coop) : '없음'}`);
  if (JSON.stringify(curr.host) !== JSON.stringify(prev.host)) changes.push(`호스트 상태 변경: ${JSON.stringify(curr.host)}`);
  if (JSON.stringify(curr.hostOrders) !== JSON.stringify(prev.hostOrders)) changes.push(`열린 호스트 부탁 변경: ${curr.hostOrders?.length ? JSON.stringify(curr.hostOrders) : '없음'}`);
  if (JSON.stringify(curr.avoid) !== JSON.stringify(prev.avoid)) changes.push(`피할 곳 변경: ${curr.avoid?.length ? JSON.stringify(curr.avoid) : '없음'}`);
  if (JSON.stringify(curr.lasting) !== JSON.stringify(prev.lasting)) {
    changes.push(`오래 가는 방향·역할 변경: 방향="${curr.lasting?.direction}", 역할=${curr.lasting?.standing?.length ? curr.lasting.standing.join(' / ') : '없음'}`);
  }
  return [`내 몸: ${vitalsLine}`, ...(changes.length ? ['직전 점검 대비 달라진 상태:', ...changes.map((c) => `- ${c}`)] : ['직전 점검 대비 달라진 상태: 큰 변화 없음'])].join('\n');
}

// Renders memo table-of-contents (1 line per active memo) for on-demand lookup("memos").
export function renderMemoIndex(memos, game, maxLines = Infinity, { currentGoalId = null, playSec = null } = {}) {
  const active = activeMemos(memos);
  if (!active.length) return '남겨 둔 기억 메모: 아직 없음';
  const shown = Number.isFinite(maxLines) && active.length > maxLines ? active.slice(-maxLines) : active;
  const omitted = active.length - shown.length;
  const lines = [`남겨 둔 기억 목차 (유효 ${active.length}개${omitted > 0 ? `, 최근 ${shown.length}개 표시 — 이전 메모는 lookup으로 조회` : ''}):`];
  for (const m of shown) {
    const wActive = m.watch ? isWatchActive(m, { currentGoalId, playSec }) : null;
    const watchTag = m.watch
      ? `watch(${formatWatchTag(m.watch, (k) => keyLabel(k, game), { active: wActive, playSec })})`
      : '';
    const tags = [m.situation, ...(m.links || []).map((k) => keyLabel(k, game)), watchTag].filter(Boolean).join(' · ');
    lines.push(`- ${m.id}${tags ? ` [${tags}]` : ''} (${m.at_text || m.at_utc || ''}): ${cut(m.text, 160)}`);
  }
  return lines.join('\n');
}

// 1-hop associative recall across active memos and frozen event lines for current place, recent events, orders, and roadmap targets.
export function recallMemosAndEvents({ memos = [], events = [], seedKeys = new Set(), game = null }) {
  const active = activeMemos(memos);
  if (!seedKeys.size) return { recalledMemos: [], recalledEvents: [], text: '' };
  const matchedMemos = active.filter((m) => (m.links || []).some((k) => seedKeys.has(k)));
  const linkedEventIds = new Set();
  for (const m of matchedMemos) {
    for (const k of m.links || []) {
      if (k.startsWith('e:')) linkedEventIds.add(Number(k.slice(2)));
    }
  }
  const evById = new Map(events.map((e) => [e.id, e]));
  const matchedEvents = [];
  for (const id of linkedEventIds) {
    if (evById.has(id)) matchedEvents.push(evById.get(id));
  }
  for (let i = events.length - 1; i >= 0 && matchedEvents.length < 12; i--) {
    const e = events[i];
    if (linkedEventIds.has(e.id)) continue;
    if (!['down', 'fight', 'act', 'boss_seen', 'boss_kill'].includes(e.kind)) continue;
    if ((e.keys || []).some((k) => seedKeys.has(k))) matchedEvents.push(e);
  }
  if (!matchedMemos.length && !matchedEvents.length) return { recalledMemos: [], recalledEvents: [], text: '' };
  const lines = ['이번 상황·목적지와 연결된 과거 기록:'];
  for (const m of matchedMemos) {
    const tags = (m.links || []).map((k) => keyLabel(k, game)).join(', ');
    lines.push(`- [내 메모 ${m.id} · ${m.at_text || m.at_utc || ''}${m.situation ? ` · ${m.situation}` : ''}${m.gear_cond ? ` · 당시 ${m.gear_cond}` : ''} · 당시 내 기록, 관찰 사실 아님] ${m.text}${tags ? ` (연결: ${tags})` : ''}`);
  }
  for (const e of matchedEvents) {
    lines.push(`- ${e.line}`);
  }
  return { recalledMemos: matchedMemos.map((m) => m.id), recalledEvents: matchedEvents.map((e) => e.id), text: lines.join('\n') };
}

// Deterministic no-summary session recovery:
// 1. Session recovery anchor (initial start + latest active direction)
// 2. Strategy history 1-line flow map with lookup pointers, budget-fitted (memories stay 0-token on-demand via lookup)
// 3. Last 2 verbatim exchanges from the previous session
const RECOVERY_FIT_STEPS = [
  { recentTurns: 2, mapLines: 20, turnChars: 3000 },
  { recentTurns: 2, mapLines: 15, turnChars: 2000 },
  { recentTurns: 1, mapLines: 12, turnChars: 1600 },
  { recentTurns: 1, mapLines: 8, turnChars: 1000 },
  { recentTurns: 0, mapLines: 6, turnChars: 0 },
];

export function renderHistoryMap(history = [], maxLines = 20) {
  if (!history.length) return '심층 생각 흐름 지도: 첫 기록 전';
  const shown = history.length > maxLines ? history.slice(-maxLines) : history;
  const omitted = history.length - shown.length;
  const lines = [`심층 생각 흐름 지도 (총 ${history.length}개${omitted > 0 ? `, 최근 ${shown.length}개 표시 — 이전 기록은 lookup "s번호"로 조회` : ''}):`];
  for (const h of shown) {
    const kept = h.turns_kept > 1 ? `, ${h.turns_kept}차례 이어짐` : '';
    const goalText = h.goal || '(쉬어 가는 흐름)';
    lines.push(`- ${h.id} [${h.at_text || h.at_utc || ''}${kept}] ${cut(goalText, 90)}${h.why ? ` — ${cut(h.why, 70)}` : ''}`);
  }
  return lines.join('\n');
}

export function buildRecoveryPrefix({ history = [], memos = [], prevTurns = [], game = null, budgetChars = 14000 } = {}) {
  const pairs = [];
  for (let i = 0; i + 1 < prevTurns.length; i += 2) {
    if (prevTurns[i]?.role === 'user' && prevTurns[i + 1]?.role === 'assistant') {
      pairs.push({ user: prevTurns[i].content, assistant: prevTurns[i + 1].content });
    }
  }
  const firstOpen = history[0];
  const latest = history.at(-1);
  const anchorLines = ['[세션 복원 기준점]'];
  if (firstOpen) anchorLines.push(`- 출발 기록(${firstOpen.id}): ${cut(firstOpen.goal || '자율 생활 시작', 120)}`);
  if (latest) anchorLines.push(`- 직전 방향(${latest.id}): ${cut(latest.goal || '쉬어 가는 흐름', 140)}${latest.done_when ? ` (마무리 기준: ${cut(latest.done_when, 90)})` : ''}`);
  const anchor = anchorLines.join('\n');

  let built = '';
  for (const step of RECOVERY_FIT_STEPS) {
    const mapText = renderHistoryMap(history, step.mapLines);
    const recentSlice = step.recentTurns > 0 ? pairs.slice(-step.recentTurns) : [];
    const droppedPairs = pairs.length - recentSlice.length;
    const recentLines = [];
    if (recentSlice.length) {
      recentLines.push(`[직전 심층 대화 ${recentSlice.length}차례 원문${droppedPairs > 0 ? ` (앞선 ${droppedPairs}차례는 위 흐름 지도에 있음)` : ''}]`);
      recentSlice.forEach((p, idx) => {
        const u = step.turnChars && p.user.length > step.turnChars ? `${p.user.slice(0, step.turnChars)} …(생략)` : p.user;
        recentLines.push(`--- 직전 차례 ${idx + 1} 입력 ---\n${u}\n--- 직전 차례 ${idx + 1} 내 답 ---\n${p.assistant}`);
      });
    }
    built = [anchor, mapText, recentLines.join('\n')].filter(Boolean).join('\n\n');
    if (built.length <= budgetChars) return built;
  }
  return built;
}

export function parseStrategyJson(text) {
  const j = firstJson(text);
  if (!isObj(j)) return null;
  if (!('goal' in j || 'roadmap' in j || 'lookup' in j || 'memos' in j)) return null;
  const arrStr = (v) => (Array.isArray(v) ? v.map((x) => str(x)).filter(Boolean) : []);
  const memos = Array.isArray(j.memos)
    ? j.memos.filter((m) => isObj(m) && str(m.text)).map((m) => {
      const parsedWatch = parseRawWatch(m.watch);
      const supIds = supersedesIdsOf(m.supersedes);
      return {
        situation: str(m.situation) || '경험',
        text: str(m.text),
        links: Array.isArray(m.links) ? m.links.map((x) => str(x)).filter(Boolean) : [],
        ...(supIds.length === 1 ? { supersedes: supIds[0] } : (supIds.length > 1 ? { supersedes: supIds } : {})),
        ...(parsedWatch ? { watch: parsedWatch } : {}),
      };
    })
    : [];
  const lookup = Array.isArray(j.lookup) ? j.lookup.map((x) => str(x)).filter(Boolean) : [];
  const hasStrategyFields = (typeof j.goal === 'string') || Array.isArray(j.roadmap) || j.keep_goal === true;
  if (!hasStrategyFields && lookup.length === 0) return null;
  return {
    keepGoal: j.keep_goal === true,
    hasExplicitRoadmap: Array.isArray(j.roadmap),
    hasExplicitCautions: Array.isArray(j.cautions),
    hasExplicitFree: typeof j.free === 'string',
    hasExplicitMemos: Array.isArray(j.memos),
    lookupOnly: lookup.length > 0 && !hasStrategyFields,
    invalidFinal: !hasStrategyFields,
    roadmap: arrStr(j.roadmap),
    goal: typeof j.goal === 'string' ? j.goal.trim() : '',
    why: str(j.why),
    done_when: str(j.done_when),
    cautions: arrStr(j.cautions),
    free: str(j.free),
    memos,
    lookup,
  };
}

// Renders the block injected into Sonnet's turn (neutral descriptive style: no prohibitions or commands).
export function renderStrategyBlock(brief, { nowMs = Date.now(), settledNotes = [] } = {}) {
  if (!isObj(brief)) return '';
  const hasContent = str(brief.goal) || (Array.isArray(brief.roadmap) && brief.roadmap.length) || (Array.isArray(brief.cautions) && brief.cautions.length);
  if (!hasContent) return '';
  const when = brief.at_ms ? clockRel(Math.floor(brief.at_ms / 1000), nowMs) : (brief.at_text || '');
  const lines = [`심층 생각 (${brief.id || 's1'}${when ? ` · ${when} 정리` : ''}):`];
  if (Array.isArray(brief.roadmap) && brief.roadmap.length) {
    lines.push(`- 큰 흐름: ${brief.roadmap.map((s, i) => `${i + 1}) ${s}`).join(' → ')}`);
  }
  if (str(brief.goal)) lines.push(`- 지금 방향: ${brief.goal}${str(brief.why) ? ` (${brief.why})` : ''}`);
  if (str(brief.done_when)) lines.push(`- 마무리 기준: ${brief.done_when}`);
  if (Array.isArray(brief.cautions) && brief.cautions.length) {
    lines.push(`- 경험 유의점: ${brief.cautions.join(' / ')}`);
  }
  if (str(brief.free)) lines.push(`- 현장 여유: ${brief.free}`);
  if (settledNotes.length) lines.push(`- 이 방향 중 앞서 진행한 일: ${settledNotes.join(' → ')}`);
  lines.push('(호스트의 부탁과 공동 방향·맡은 역할이 먼저이며, 당장의 몸 상태와 동료 협동에 맞춰 유연하게 움직인다. 이 방향이 마무리됐거나 이대로 진행하기 어려워졌을 때는 답 JSON에 "strategy_signal": "done" 또는 "blocked"(선택 메모 "strategy_note")를 함께 적을 수 있다.)');
  return lines.join('\n');
}

// Compact ~450-550 char core block kept at the tail of every incremental surface turn so direction stays in view.
export function renderStrategyCompactBlock(brief) {
  if (!isObj(brief)) return '';
  const hasContent = str(brief.goal) || str(brief.done_when) || (Array.isArray(brief.cautions) && brief.cautions.length);
  if (!hasContent) return '';
  const ver = brief.id ? `${brief.id}${brief.rev ? `:r${brief.rev}` : ''}` : 's1';
  const lines = [`심층 생각 요약 (${ver}):`];
  if (str(brief.goal)) lines.push(`- 지금 방향: ${brief.goal}`);
  if (str(brief.done_when)) lines.push(`- 마무리 기준: ${brief.done_when}`);
  if (Array.isArray(brief.cautions) && brief.cautions.length) {
    lines.push(`- 경험 유의점: ${brief.cautions.slice(0, 3).map((c) => cut(c, 110)).join(' / ')}`);
  }
  lines.push('(현재 방향과의 관계를 답 JSON에 "strategy_align": "follow" | "detour" | "done" | "blocked"(선택 "strategy_note")로 함께 적을 수 있다.)');
  return lines.join('\n');
}

// Tracks open host orders by (id, cancelled/open, text) plus shared direction & standing so self-answer transitions
// (받음 -> 따름/답함) and closed-order display aging do not spuriously re-wake Opus or mark a running refresh stale.
function orderSigOf(report, worldLasting, member, { answeredIds = null } = {}) {
  const orders = Array.isArray(report?.state?.work?.host_orders)
    ? report.state.work.host_orders
      .filter((o) => o && o.closed !== true && !['답함', '끝남', '밀려남'].includes(o.state) && !(answeredIds && answeredIds.has(o.id)))
      .map((o) => `${o.id}:${o.state === '멈춤' || o.state === '포기' ? o.state : 'open'}:${str(o.text)}`)
      .join('|')
    : '';
  const dir = isObj(worldLasting?.direction) ? str(worldLasting.direction.text) : '';
  const st = Array.isArray(worldLasting?.members?.[member]?.standing)
    ? worldLasting.members[member].standing.map((x) => `${x.id}:${x.text}`).join('|')
    : '';
  return `${orders}##${dir}##${st}`;
}

// Freezes everything a strategy turn needs into plain immutable values so background execution never touches live ctx.
export function freezeStrategyInput({ ctx, game, itemNames, root, world, member, memberName, report, reportId, recvAt = Date.now(), reasons = [], answeredIds = null }) {
  const worldLasting = readLastingState(root, world).state;
  const hostName = ctx?.store?.meta?.()?.hostName || report?.state?.world?.host?.name || '';
  const currSnap = extractSnapshot(report, { worldLasting, member, hostName, answeredIds });
  const orderSig = orderSigOf(report, worldLasting, member, { answeredIds });

  const view = ctx?.view ? {
    open: new Set(ctx.view.open || []),
    seen: ctx.view.seen ? new Set(ctx.view.seen) : null,
  } : null;

  const storeKeys = ctx?.store?.keys ? [...ctx.store.keys()] : [];
  const allowedObjects = allowedObjectsOf(game, view, storeKeys);
  const knownPeople = new Set([hostName, memberName].filter(Boolean));
  const knownBiomes = new Set();
  for (const k of storeKeys) {
    if (k.startsWith('p:')) knownPeople.add(k.slice(2));
    if (k.startsWith('area:')) knownBiomes.add(k);
  }
  if (Array.isArray(report?.state?.world?.visible_players)) {
    for (const p of report.state.world.visible_players) if (p?.name) knownPeople.add(p.name);
  }
  if (Array.isArray(report?.state?.world?.team?.members)) {
    for (const m of report.state.world.team.members) if (m?.name) knownPeople.add(m.name);
  }

  const protectedNames = new Set([...(itemNames?.protectedNames?.(report) || []), hostName, memberName].filter(Boolean));
  const translate = (text) => (itemNames?.enabled && text ? itemNames.translateText(text, { protectedNames }) : text);

  let events = [];
  let allEventIds = new Set();
  let playSec = 0;
  let condStr = '';
  let joinSess = '';
  if (ctx?.store) {
    const meta = ctx.store.meta();
    playSec = meta?.play || ctx.play || 0;
    const c = meta?.lastCond || ctx.cond;
    if (c) condStr = `체력${c.hp ?? '?'}·무기Lv${c.w ?? c.wlv ?? '?'}·방어Lv${c.a ?? c.alv ?? '?'}·도구Lv${c.t ?? c.tlv ?? '?'}`;
    const allRows = ctx.store.rows();
    allEventIds = new Set(allRows.map((r) => r.id).filter(Number.isInteger));
    if (allRows.length) joinSess = String(allRows.at(-1)?.sess || '');
    const mealFiltered = oneMeal(ctx, allRows);
    const localCtx = { ...ctx, memTime: false };
    events = mealFiltered.map((r) => {
      const place = ctx.store.place(r);
      const cell = Array.isArray(place?.cell) && place.cell.length >= 2
        ? `cell:${place.cell[0]},${place.cell[1]}`
        : (Array.isArray(place?.tile) && place.tile.length >= 2
          ? `cell:${Math.floor(place.tile[0] / 16)},${Math.floor(place.tile[1] / 16)}`
          : (place && Number.isFinite(place.cx) && Number.isFinite(place.cy)
            ? `cell:${place.cx},${place.cy}`
            : (place && Number.isFinite(place.x) && Number.isFinite(place.y) ? `cell:${Math.floor(place.x / 16)},${Math.floor(place.y / 16)}` : null)));
      const keys = [...new Set([...(r.keys || []), ...(r.ents || []), ...(r.about || []), ...(cell ? [cell] : []), ...(r.area ? [`area:${r.area}`] : [])])]
        .map((k) => (k.startsWith('enemy:') && game?.byName?.get(k.slice(6)) ? game.byName.get(k.slice(6)) : k));
      // Host-spoken and self-spoken item names stay separate from observed `keys` (no spoiler promotion or auto-seed noise)
      // while remaining searchable when Opus runs `lookup` for an already-known object.
      const namedKeys = [...new Set([...(r.named || []), ...(r.selfNamed || [])])]
        .filter((k) => typeof k === 'string' && (!k.startsWith('o:') || allowedObjects.has(k)));
      let rawLine = evLine(localCtx, r);
      if (r.t > 0) rawLine = rawLine.replace(/^(\[e:[^\]]+\])\s+\S+(?:\s+전|\s+\d+:\d+)?/, `$1 ${clockAbs(r.t)}`);
      let cachedLine = null;
      return {
        id: r.id,
        kind: r.kind,
        t: r.t || 0,
        play: r.play || 0,
        keys,
        ...(namedKeys.length ? { namedKeys } : {}),
        get line() {
          if (cachedLine === null) cachedLine = translate(rawLine);
          return cachedLine;
        },
      };
    });
  }

  return {
    world, member, memberName, hostName, reportId, recvAt, reasons: [...reasons],
    playSec, condStr, joinSess, orderSig, currSnap,
    game, allowedObjects, knownPeople, knownBiomes: ctx?.store ? knownBiomes : (knownBiomes.size ? knownBiomes : null),
    events, allEventIds, translate,
  };
}

const SKIP_DIGEST_KINDS = new Set(['session_start', 'goal_start', 'goal_continue', 'plan_result']);

export function formatEventDigest(events = [], afterId = 0, { initialTail = 0, maxEvents = 60 } = {}) {
  let slice = events.filter((e) => e.id > afterId && !SKIP_DIGEST_KINDS.has(e.kind));
  if (!slice.length) return '지난 점검 뒤 기록된 새 사건: 별다른 사건 없음';
  const cap = initialTail > 0 ? initialTail : maxEvents;
  let omitted = 0;
  if (cap > 0 && slice.length > cap) {
    omitted = slice.length - cap;
    slice = slice.slice(-cap);
  }
  const folded = [];
  if (omitted > 0) folded.push(`(앞선 누적 사건 ${omitted}건은 생략됨 — 특정 대상·지역·사건은 lookup으로 조회 가능)`);
  let prevPattern = '', repeat = 0;
  for (const e of slice) {
    const pat = `${e.kind}:${e.line.replace(/^\[e:[^\]]+\]\s+\S+\s+\S+\s+/, '').replace(/\d+/g, '#')}`;
    if (pat === prevPattern) { repeat++; continue; }
    if (repeat > 0) { folded.push(`  (비슷한 사건 ${repeat}회 이어짐)`); repeat = 0; }
    folded.push(e.line);
    prevPattern = pat;
  }
  if (repeat > 0) folded.push(`  (비슷한 사건 ${repeat}회 이어짐)`);
  return folded.join('\n');
}

function collectSeedKeys(frozen, prevBrief) {
  const seeds = new Set();
  const c = tileToCellKey(frozen.currSnap?.vitals?.tile);
  if (c) {
    seeds.add(c);
    const [cx, cy] = c.slice(5).split(',').map(Number);
    for (const dx of [-1, 0, 1]) for (const dy of [-1, 0, 1]) seeds.add(`cell:${cx + dx},${cy + dy}`);
  }
  for (const g of frozen.currSnap?.graves || []) {
    for (const rawAt of [g?.grave?.at, g?.fell_at, g?.missing_on_ground_near, g?.tile, g?.at]) {
      const gc = tileToCellKey(rawAt);
      if (gc) seeds.add(gc);
    }
  }
  const recentEv = frozen.events.slice(-15);
  for (const e of recentEv) for (const k of e.keys || []) seeds.add(k);

  const textPool = [
    prevBrief?.goal, ...(prevBrief?.roadmap || []),
    ...(frozen.currSnap?.hostOrders || []).map((o) => o?.text),
    JSON.stringify(frozen.currSnap?.canDo?.hunt || ''),
  ].filter(Boolean).join(' ');
  if (frozen.game && textPool) {
    for (const k of talkNames(frozen.game, textPool)) {
      if (frozen.allowedObjects.has(k)) seeds.add(k);
    }
  }
  for (const [en, ko] of Object.entries(BIOME_KO)) {
    const enWord = new RegExp(`(?<![A-Za-z])${en}(?![A-Za-z])`, 'i');
    if (enWord.test(textPool) || textPool.includes(ko.split('(')[0])) seeds.add(`area:${en}`);
  }
  for (const tm of textPool.matchAll(/(?:tile:|\()\s*(-?\d+)\s*,\s*(-?\d+)/g)) {
    const tc = tileToCellKey(`${tm[1]},${tm[2]}`);
    if (tc) seeds.add(tc);
  }
  for (const p of frozen.knownPeople || []) {
    if (p && textPool.includes(p)) seeds.add(`p:${p}`);
  }
  return seeds;
}

function formatMemoDetailLine(m, game, { currentGoalId = null, playSec = null, replacedSet = null } = {}) {
  const cond = m.gear_cond ? ` · 당시 ${m.gear_cond}` : '';
  const supState = replacedSet?.has(m.id) ? ' · 대체됨' : '';
  const wActive = m.watch ? (!replacedSet?.has(m.id) && isWatchActive(m, { currentGoalId, playSec })) : null;
  const watch = m.watch
    ? ` · 재확인-${wActive ? '활성' : '만료'}(${formatWatchTag(m.watch, (x) => keyLabel(x, game), { active: wActive, playSec })})`
    : '';
  const links = (m.links || []).map((x) => keyLabel(x, game)).join(', ');
  return `[메모 ${m.id} · ${m.at_text || m.at_utc || ''} · 상황:${m.situation || '경험'}${cond}${supState}${watch}] ${m.text}${links ? ` (연결: ${links})` : ''}`;
}

function resolveLookupText(lookupTokens, { memos, history, events, linkEnv, game, currentGoalId = null, playSec = null }) {
  const blocks = [];
  const evById = new Map(events.map((e) => [e.id, e]));
  const memoById = new Map(memos.map((m) => [m.id, m]));
  const histById = new Map(history.map((h) => [h.id, h]));
  const activeList = activeMemos(memos);
  const activeIds = new Set(activeList.map((m) => m.id));
  const replacedSet = new Set(memos.filter((m) => m?.id && !activeIds.has(m.id)).map((m) => m.id));

  for (const raw of lookupTokens) {
    const qTrim = str(raw).toLowerCase();
    if (qTrim === 'memos' || qTrim === '*' || qTrim === '목차' || qTrim === '기억') {
      blocks.push(renderMemoIndex(memos, game, Infinity, { currentGoalId, playSec }));
      continue;
    }
    const rangeMatch = /^m:?(\d+)\s*~\s*m:?(\d+)$/i.exec(qTrim);
    if (rangeMatch) {
      const lo = Math.min(Number(rangeMatch[1]), Number(rangeMatch[2]));
      const hi = Math.max(Number(rangeMatch[1]), Number(rangeMatch[2]));
      const hitMemos = memos.filter((m) => {
        const n = Number(String(m?.id || '').replace(/\D+/g, ''));
        return n >= lo && n <= hi;
      });
      blocks.push(hitMemos.length
        ? hitMemos.map((m) => formatMemoDetailLine(m, game, { currentGoalId, playSec, replacedSet })).join('\n')
        : `[조회 "${raw}"] 일치하는 기록을 찾지 못함`);
      continue;
    }
    const keys = normalizeLinkToken(raw, linkEnv);
    if (!keys.length) {
      blocks.push(`[조회 "${raw}"] 일치하는 기록을 찾지 못함`);
      continue;
    }
    for (const k of keys) {
      if (/^m\d+$/.test(k) && memoById.has(k)) {
        const m = memoById.get(k);
        const lines = [formatMemoDetailLine(m, game, { currentGoalId, playSec, replacedSet })];
        for (const lk of m.links || []) {
          if (lk.startsWith('e:')) {
            const eid = Number(lk.slice(2));
            if (evById.has(eid)) lines.push(`  ${evById.get(eid).line}`);
          }
        }
        blocks.push(lines.join('\n'));
      } else if (/^s\d+$/.test(k) && histById.has(k)) {
        const h = histById.get(k);
        blocks.push(`[심층 생각 ${h.id} 원문 · ${h.at_text || h.at_utc}] 방향: ${h.goal || '(휴식)'} / 배경: ${h.why || '-'} / 마무리: ${h.done_when || '-'} / 유의점: ${(h.cautions || []).join('; ') || '-'}`);
      } else if (k.startsWith('e:')) {
        const id = Number(k.slice(2));
        if (evById.has(id)) blocks.push(`[사건 ${k}] ${evById.get(id).line}`);
      } else {
        const relMemos = activeList.filter((m) => (m.links || []).includes(k) || (m.watch?.keys || []).includes(k));
        const linkedEvIds = new Set();
        for (const m of relMemos) {
          for (const lk of m.links || []) {
            if (lk.startsWith('e:')) linkedEvIds.add(Number(lk.slice(2)));
          }
        }
        const relEvs = [];
        for (const eid of linkedEvIds) {
          if (evById.has(eid)) relEvs.push(evById.get(eid));
        }
        const recentEvs = events.filter((e) => !linkedEvIds.has(e.id) && ((e.keys || []).includes(k) || (e.namedKeys || []).includes(k))).slice(-8);
        const lines = [`[조회 ${keyLabel(k, game)} (${k})]`];
        for (const m of relMemos) lines.push(`  ${formatMemoDetailLine(m, game, { currentGoalId, playSec, replacedSet })}`);
        for (const e of [...relEvs, ...recentEvs]) lines.push(`  ${e.line}`);
        if (lines.length === 1) lines.push('  연결된 메모나 사건 없음');
        blocks.push(lines.join('\n'));
      }
    }
  }
  return blocks.join('\n\n');
}

export function createStrategy({
  root, logsDir = null, home, cfg = {}, table = null, game = null, itemNames = createItemNames(game),
  llmCall,   // async ({ tag, way, model, effort, system, turn, session, timeoutMs, signal }) -> llm result
  now = () => Date.now(),
}) {
  const busy = new Set();               // `${world}/${member}` currently running Opus
  const inFlight = new Map();           // `${world}/${member}` -> { lastEventId, orderSig, hasDown }
  const pending = new Map();            // `${world}/${member}` -> { reasons: Set, latestInput, signalVersion }
  const forceFreshNext = new Set();     // `${world}/${member}` forced to rebuild recovery session after stale CLI discard
  const latestOrderSigs = new Map();    // `${world}/${member}` -> latest orderSig seen by /v1/plan
  const latestJoinSess = new Map();     // `${world}/${member}` -> latest joinSess seen by /v1/plan
  const joinedSyncTried = new Set();    // `${world}/${member}:${joinSess}`
  const backoffUntil = new Map();       // `${world}/${member}` -> timestamp ms
  const failStreaks = new Map();        // `${world}/${member}` -> count
  const stalledStreaks = new Map();     // `${world}/${member}` -> consecutive goal_stalled count

  const uCfg = () => (isObj(cfg?.upperStrategy) ? cfg.upperStrategy : {});
  const isOn = (member) => {
    if (logsDir && fs.existsSync(path.join(logsDir, MARK_OFF))) return false;
    const markOn = !!(logsDir && fs.existsSync(path.join(logsDir, MARK_ON)));
    const u = cfg?.upperStrategy;
    if (!markOn && (u === false || u?.on === false)) return false;
    const enabled = markOn || u === true || u?.on === true;
    if (!enabled) return false;
    const members = Array.isArray(u?.members) && u.members.length ? u.members : ['claude'];
    return members.includes(member);
  };

  const modelEntryFor = (member) => {
    const u = uCfg();
    const charWay = table?.characters?.[member]?.way;
    const way = u.way || (charWay === 'anthropic-api' ? 'anthropic-api' : 'claude-cli');
    const model = u.model || 'claude-opus-5-6';
    const effort = u.effort || 'medium';
    return { way, model, effort };
  };

  const memberDir = (world, member) => path.join(root, world, member);
  const sessionPath = (world, member) => path.join(memberDir(world, member), SESSION_FILE);
  const historyPath = (world, member) => path.join(memberDir(world, member), HISTORY_FILE);
  const memosPath = (world, member) => path.join(memberDir(world, member), MEMOS_FILE);

  const writeLog = (entry) => {
    if (!logsDir) return;
    try { fs.appendFileSync(path.join(logsDir, LOG_FILE), JSON.stringify({ t: new Date(now()).toISOString(), ...entry }) + '\n'); }
    catch { /* log errors never stop bridge operation */ }
  };

  // Executes one complete strategy refresh (with deterministic session recovery when needed and up to 1 lookup round when allowLookup=true).
  async function executeRefresh(frozen, { sync = false, allowLookup = !sync, timeoutSec = sync ? (uCfg().syncTimeoutSec || 30) : (uCfg().bgTimeoutSec || 90), signal = null } = {}) {
    const pk = `${frozen.world}/${frozen.member}`;
    const t0 = now();
    const { way, model, effort } = modelEntryFor(frozen.member);
    const dir = memberDir(frozen.world, frozen.member);
    const prevSession = readJsonOr(sessionPath(frozen.world, frozen.member), null);
    const memos = readJsonl(memosPath(frozen.world, frozen.member));
    const history = readJsonl(historyPath(frozen.world, frozen.member));
    inFlight.set(pk, {
      lastEventId: frozen.events.length ? frozen.events.at(-1).id : (prevSession?.last_event_id || 0),
      orderSig: frozen.orderSig,
      hasDown: frozen.reasons.includes('down'),
    });

    try {
      const staleForced = forceFreshNext.has(pk) || Boolean(prevSession?.force_fresh_next);
      const compactLimit = Number(uCfg().compactTokens) > 0 ? Number(uCfg().compactTokens) : 180000;
      const cacheExpired = prevSession?.last_call_ms && (t0 - prevSession.last_call_ms > ONE_HOUR_MS);
      const overTokens = (prevSession?.last_context_tokens || 0) >= compactLimit;
      const wayChanged = (prevSession?.way && prevSession.way !== way) || (prevSession?.model && prevSession.model !== model);
      const needFreshSession = !prevSession || staleForced || overTokens || (cacheExpired && (prevSession.turn_count || 0) >= 1) || wayChanged || (way === 'claude-cli' && !prevSession.cli_session_id);
      const compacted = !!(prevSession && (staleForced || overTokens || (cacheExpired && (prevSession.turn_count || 0) >= 1) || wayChanged));

      const afterEventId = prevSession?.last_event_id || 0;
      const timeText = clockAbs(Math.floor(frozen.recvAt / 1000), true);
      const playMin = Math.round((frozen.playSec || 0) / 60);
      const headLine = `[시각·계기] ${timeText} (누적 플레이 ${playMin}분) · 계기: ${frozen.reasons.join(', ') || '점검'}${compacted ? ' · 새 세션 복원' : ''}`;
      const digestText = formatEventDigest(frozen.events, afterEventId, { initialTail: afterEventId > 0 ? 0 : 40, maxEvents: 60 });
      const stateText = frozen.translate(formatStateDelta(frozen.currSnap, needFreshSession ? null : prevSession?.base_snapshot));

      const seedKeys = collectSeedKeys(frozen, prevSession?.latest_brief);
      const activeList = activeMemos(memos);
      const relatedWatchesText = renderRelatedWatches(activeList, seedKeys, {
        currentGoalId: prevSession?.latest_brief?.id || null,
        playSec: frozen.playSec,
        keyLabelFn: (k) => keyLabel(k, game),
      });
      const lastSavedNotice = Array.isArray(prevSession?.last_saved_memos) && prevSession.last_saved_memos.length
        ? `[직전 점검에서 저장된 내 메모 ID] ${prevSession.last_saved_memos.map((s) => `${s.id}(${s.situation || '경험'}${s.watch ? '·재확인' : ''})`).join(', ')}`
        : '';

      const recoveryPrefix = (needFreshSession && prevSession)
        ? buildRecoveryPrefix({ history, memos, prevTurns: prevSession.turns || [], game })
        : '';

      const turnParts = [
        headLine,
        ...(recoveryPrefix ? [recoveryPrefix] : []),
        ...(lastSavedNotice ? [lastSavedNotice] : []),
        `[지난 점검 이후 경과]\n${digestText}`,
        `[상태]\n${stateText}`,
        ...(relatedWatchesText ? [`[걸려 있는 재확인 조건]\n${relatedWatchesText}`] : []),
      ];
      const userTurn1 = turnParts.join('\n\n');
      const system = strategyBriefFor(frozen.memberName);
      const workDir = path.join(home, 'strategy-work', `${frozen.world}-${frozen.member}`);
      const tag = `strategy:${frozen.world}:${frozen.member}`;

      const callOnce = async (turnText, resumeId, priorMessages, secLeft) => llmCall({
        tag, way, model, effort, system, turn: turnText,
        ...(signal ? { signal } : {}),
        session: {
          dir: workDir,
          persist: true,
          resumeId: way === 'claude-cli' ? (resumeId || '') : '',
          cacheTtl: '1h',
          messages: way === 'anthropic-api' ? priorMessages : null,
        },
        timeoutMs: Math.max(5000, Math.round(secLeft * 1000)),
      });

      let resumeId = needFreshSession ? '' : (prevSession?.cli_session_id || '');
      let priorTurns = needFreshSession ? [] : [...(prevSession?.turns || [])];
      let sentTurn1 = userTurn1;
      let cliDirty = false;
      const shouldAbortMidRefresh = () => !isOn(frozen.member)
        || Boolean(signal?.aborted)
        || Boolean(frozen.joinSess && latestJoinSess.get(pk) && latestJoinSess.get(pk) !== frozen.joinSess);
      const markTouchedCliForRecovery = () => {
        if (way === 'claude-cli' && (resumeId || prevSession?.cli_session_id)) {
          forceFreshNext.add(pk);
          cliDirty = true;
        }
      };
      let r1 = await callOnce(userTurn1, resumeId, priorTurns, timeoutSec);

      // If --resume failed on a stale/missing CLI session file, recover once with a fresh deterministic recovery turn.
      let recoveredFromResumeErr = false;
      if (!r1.ok && resumeId && !['login', 'limit', 'aborted', 'timeout'].includes(r1.error) && !shouldAbortMidRefresh()) {
        const leftSec = timeoutSec - (now() - t0) / 1000;
        if (leftSec >= 8) {
          const recPrefix = buildRecoveryPrefix({ history, memos, prevTurns: prevSession?.turns || [], game });
          const freshState = frozen.translate(formatStateDelta(frozen.currSnap, null));
          const fallbackTurn = [headLine + ' · 세션 복구', recPrefix, lastSavedNotice, `[지난 점검 이후 경과]\n${digestText}`, `[상태]\n${freshState}`, ...(relatedWatchesText ? [`[걸려 있는 재확인 조건]\n${relatedWatchesText}`] : [])].filter(Boolean).join('\n\n');
          resumeId = '';
          priorTurns = [];
          sentTurn1 = fallbackTurn;
          r1 = await callOnce(fallbackTurn, '', [], leftSec);
          recoveredFromResumeErr = true;
        }
      }

      if (!r1.ok) {
        if (!needFreshSession || recoveredFromResumeErr) markTouchedCliForRecovery();
        const streak = (failStreaks.get(pk) || 0) + 1;
        failStreaks.set(pk, streak);
        const schedule = [30_000, 120_000, 300_000];
        const waitMs = ['login', 'limit'].includes(r1.error) ? 10 * 60_000 : schedule[Math.min(schedule.length - 1, streak - 1)];
        backoffUntil.set(pk, now() + waitMs);
        writeLog({ world: frozen.world, member: frozen.member, sync, reasons: frozen.reasons, ok: false, error: r1.error, detail: r1.detail, ms: now() - t0, usage: r1.usage || null });
        return { ok: false, error: r1.error, ms: now() - t0 };
      }

      let parsed1 = parseStrategyJson(r1.text);
      if (!parsed1) {
        markTouchedCliForRecovery();
        const streak = (failStreaks.get(pk) || 0) + 1;
        failStreaks.set(pk, streak);
        const schedule = [30_000, 120_000, 300_000];
        backoffUntil.set(pk, now() + schedule[Math.min(schedule.length - 1, streak - 1)]);
        writeLog({ world: frozen.world, member: frozen.member, sync, reasons: frozen.reasons, ok: false, error: 'parse', ms: now() - t0, usage: r1.usage || null });
        return { ok: false, error: 'parse', ms: now() - t0 };
      }

      let cliSessionId = r1.session_id || resumeId || null;
      let newTurns = [...priorTurns, { role: 'user', content: sentTurn1 }, { role: 'assistant', content: r1.text.trim() }];
      let finalParsed = parsed1;
      let carriedMemos = parsed1.memos || [];
      let totalUsage = r1.usage ? { ...r1.usage } : null;
      let lastContextTokens = (r1.usage?.input || 0) + (r1.usage?.output || 0);
      let lastCliCost = typeof r1.usage?.cost_usd === 'number' ? r1.usage.cost_usd : null;
      let lookupUsed = false;

      const eventIds = frozen.allEventIds?.size ? frozen.allEventIds : new Set(frozen.events.map((e) => e.id));
      const memoIds = new Set(memos.map((m) => m.id));
      const historyIds = new Set(history.map((h) => h.id));
      const linkEnv = { game, allowedObjects: frozen.allowedObjects, eventIds, memoIds, historyIds, knownPeople: frozen.knownPeople, knownBiomes: frozen.knownBiomes };

      // Up to 2 lookup rounds when Opus requests details from memo index / memo IDs / history map / events.
      for (let round = 0; allowLookup && round < 2 && finalParsed.lookup.length > 0; round++) {
        // If Opus already included full strategy fields alongside lookup on round 2+, only continue when lookupOnly.
        if (round > 0 && !finalParsed.lookupOnly) break;
        if (shouldAbortMidRefresh()) {
          if (way === 'claude-cli' && cliSessionId) cliDirty = true;
          break;
        }
        const leftSec = timeoutSec - (now() - t0) / 1000;
        if (leftSec < 12) break;
        const lookupBody = resolveLookupText(finalParsed.lookup, {
          memos, history, events: frozen.events, linkEnv, game,
          currentGoalId: prevSession?.latest_brief?.id || null, playSec: frozen.playSec,
        });
        const lookupTurn = `[조회 결과]\n${lookupBody}\n\n위 조회 결과를 반영해 이번 차례의 전략 JSON을 정리한다.`;
        const rNext = await callOnce(lookupTurn, cliSessionId, newTurns, leftSec);
        if (rNext.usage && totalUsage) {
          totalUsage = {
            input: (totalUsage.input || 0) + (rNext.usage.input || 0),
            cached: (totalUsage.cached || 0) + (rNext.usage.cached || 0),
            cache_write: (totalUsage.cache_write || 0) + (rNext.usage.cache_write || 0),
            output: (totalUsage.output || 0) + (rNext.usage.output || 0),
          };
        }
        if (typeof rNext.usage?.cost_usd === 'number') lastCliCost = rNext.usage.cost_usd;
        if (!rNext.ok) {
          if (way === 'claude-cli' && (rNext.session_id || cliSessionId)) cliDirty = true;
          break;
        }
        const parsedNext = parseStrategyJson(rNext.text);
        if (!parsedNext) {
          if (way === 'claude-cli' && (rNext.session_id || cliSessionId)) cliDirty = true;
          break;
        }
        lookupUsed = true;
        cliSessionId = rNext.session_id || cliSessionId;
        newTurns.push({ role: 'user', content: lookupTurn }, { role: 'assistant', content: rNext.text.trim() });
        if (parsedNext.hasExplicitMemos) carriedMemos = parsedNext.memos;
        finalParsed = {
          ...parsedNext,
          memos: carriedMemos,
        };
        lastContextTokens = (rNext.usage?.input || 0) + (rNext.usage?.output || 0);
        if (!finalParsed.lookupOnly && !finalParsed.invalidFinal) break;
      }

      if (finalParsed.lookupOnly || finalParsed.invalidFinal) {
        markTouchedCliForRecovery();
        const streak = (failStreaks.get(pk) || 0) + 1;
        failStreaks.set(pk, streak);
        backoffUntil.set(pk, now() + 30_000);
        writeLog({ world: frozen.world, member: frozen.member, sync, reasons: frozen.reasons, ok: false, error: 'incomplete_lookup', ms: now() - t0, usage: totalUsage });
        return { ok: false, error: 'incomplete_lookup', ms: now() - t0 };
      }

      failStreaks.delete(pk);
      backoffUntil.delete(pk);

      // Mask any unseen spoiler object names in text fields and stored assistant turns before saving or exposing to Sonnet.
      const cleanStr = (s) => sanitizeUnseenText(s, game, frozen.allowedObjects);
      finalParsed = {
        ...finalParsed,
        goal: cleanStr(finalParsed.goal),
        roadmap: finalParsed.roadmap.map(cleanStr).filter(Boolean),
        why: cleanStr(finalParsed.why),
        done_when: cleanStr(finalParsed.done_when),
        cautions: finalParsed.cautions.map(cleanStr).filter(Boolean),
        free: cleanStr(finalParsed.free),
        memos: finalParsed.memos.map((m) => ({ ...m, situation: cleanStr(m.situation) || '경험', text: cleanStr(m.text) })).filter((m) => m.text),
      };
      if (newTurns.length && newTurns[newTurns.length - 1]?.role === 'assistant') {
        newTurns[newTurns.length - 1] = {
          role: 'assistant',
          content: cleanStr(newTurns[newTurns.length - 1].content),
        };
      }

      const rev = (prevSession?.rev || 0) + 1;
      const atMs = now();
      const sceneMs = frozen.recvAt > 0 ? frozen.recvAt : atMs;
      const atUtc = new Date(sceneMs).toISOString();
      const atText = clockAbs(Math.floor(sceneMs / 1000));

      // Check staleness against live lasting state, host orders, switch state, and join session BEFORE persisting anything.
      const liveLasting = readLastingState(root, frozen.world).state;
      const liveDir = isObj(liveLasting?.direction) ? str(liveLasting.direction.text) : '';
      const liveSt = Array.isArray(liveLasting?.members?.[frozen.member]?.standing)
        ? liveLasting.members[frozen.member].standing.map((x) => `${x.id}:${x.text}`).join('|')
        : '';
      const [, frozenDir = '', frozenSt = ''] = String(frozen.orderSig || '').split('##');
      const liveSharedChanged = (liveDir !== frozenDir) || (liveSt !== frozenSt);
      const currentOrderSig = latestOrderSigs.get(pk);
      const currentJoinSess = latestJoinSess.get(pk);
      const joinChanged = !!(frozen.joinSess && currentJoinSess && currentJoinSess !== frozen.joinSess);
      const stale = !isOn(frozen.member) || !!signal?.aborted || joinChanged || liveSharedChanged
        || (currentOrderSig !== undefined && currentOrderSig !== frozen.orderSig);

      const prevCliCost = (!needFreshSession && !recoveredFromResumeErr && prevSession?.cli_session_id === cliSessionId && typeof prevSession?.last_cli_cost_usd === 'number')
        ? prevSession.last_cli_cost_usd
        : 0;
      const deltaCostUsd = lastCliCost != null ? Math.max(0, Number((lastCliCost - prevCliCost).toFixed(6))) : null;

      // Do not overwrite strategy-session.json or memos when stale: discard the stale run cleanly and force fresh recovery on next run if a persisted CLI session was touched.
      if (stale) {
        if (way === 'claude-cli' && prevSession?.cli_session_id) forceFreshNext.add(pk);
        const elapsedMs = now() - t0;
        writeLog({
          world: frozen.world, member: frozen.member, rev, sync, reasons: frozen.reasons, ok: true, ms: elapsedMs,
          way, model, compacted: compacted || recoveredFromResumeErr, lookup_used: lookupUsed, stale_dropped: true,
          context_tokens: lastContextTokens, usage: totalUsage, delta_cost_usd: deltaCostUsd,
          recalled_memos: [], saved_memos: [],
          brief_id: prevSession?.latest_brief?.id || null, brief_goal: prevSession?.latest_brief?.goal || '',
        });
        return { ok: true, rev, ms: elapsedMs, compacted: compacted || recoveredFromResumeErr, lookupUsed, stale: true, latestBrief: prevSession?.latest_brief || null, savedMemos: [], recalledMemos: [], usage: totalUsage, deltaCostUsd };
      }

      // Compute strategy history / brief id FIRST so goal-scoped watches bind to the new or kept goal id (`sN`).
      let latestBrief = prevSession?.latest_brief || null;
      const prevBrief = prevSession?.latest_brief;
      const sameGoal = !!(prevBrief && (
        finalParsed.keepGoal
        || (str(prevBrief.goal) === str(finalParsed.goal) && JSON.stringify(prevBrief.roadmap) === JSON.stringify(finalParsed.roadmap))
      ));
      let newHistLine = '';
      let rewriteHistory = false;
      if (sameGoal) {
        latestBrief = {
          ...prevBrief, rev, at_utc: atUtc, at_ms: sceneMs, at_text: atText,
          turns_kept: (prevBrief.turns_kept || 1) + 1,
          goal: str(finalParsed.goal) || prevBrief.goal,
          roadmap: finalParsed.hasExplicitRoadmap ? finalParsed.roadmap : prevBrief.roadmap,
          why: finalParsed.why || prevBrief.why,
          done_when: finalParsed.done_when || prevBrief.done_when,
          cautions: finalParsed.hasExplicitCautions ? finalParsed.cautions : prevBrief.cautions,
          free: finalParsed.hasExplicitFree ? finalParsed.free : prevBrief.free,
        };
        const hIdx = history.findLastIndex((h) => h?.id === latestBrief.id);
        if (hIdx >= 0) {
          history[hIdx] = {
            ...history[hIdx],
            rev,
            turns_kept: latestBrief.turns_kept,
            last_at_utc: atUtc,
            goal: latestBrief.goal,
            roadmap: latestBrief.roadmap,
            why: latestBrief.why,
            done_when: latestBrief.done_when,
            cautions: latestBrief.cautions,
            free: latestBrief.free,
          };
          rewriteHistory = true;
        } else {
          const hRow = { id: latestBrief.id, rev, at_utc: atUtc, at_text: atText, play_sec: Math.round(frozen.playSec || 0), reasons: frozen.reasons, turns_kept: latestBrief.turns_kept, roadmap: latestBrief.roadmap, goal: latestBrief.goal, why: latestBrief.why, done_when: latestBrief.done_when, cautions: latestBrief.cautions, free: latestBrief.free };
          history.push(hRow);
          newHistLine = JSON.stringify(hRow);
        }
      } else {
        const prevNum = Number(String(prevBrief?.id || '').replace(/\D+/g, '')) || 0;
        const nextHistNum = history.reduce((mx, h) => Math.max(mx, Number(String(h?.id || '').replace(/\D+/g, '')) || 0), prevNum) + 1;
        const id = `s${nextHistNum}`;
        latestBrief = {
          id, rev, at_utc: atUtc, at_ms: sceneMs, at_text: atText, turns_kept: 1,
          roadmap: finalParsed.roadmap, goal: finalParsed.goal, why: finalParsed.why,
          done_when: finalParsed.done_when, cautions: finalParsed.cautions, free: finalParsed.free,
        };
        const hRow = { id, rev, at_utc: atUtc, at_text: atText, play_sec: Math.round(frozen.playSec || 0), reasons: frozen.reasons, turns_kept: 1, roadmap: finalParsed.roadmap, goal: finalParsed.goal, why: finalParsed.why, done_when: finalParsed.done_when, cautions: finalParsed.cautions, free: finalParsed.free };
        history.push(hRow);
        newHistLine = JSON.stringify(hRow);
      }

      // Save deduplicated memos with normalized verified game links and optional recall-watch conditions.
      // Explicit `supersedes` updates (including watch-only edits/removals on identical lesson text and multi-ID merges)
      // are processed before active-memo deduplication so watch lifecycle changes never get dropped.
      const savedMemoIds = [];
      const savedWatchIds = [];
      const savedMemoSummaries = [];
      let nextMemoNum = memos.reduce((mx, m) => Math.max(mx, Number(String(m?.id || '').replace(/\D+/g, '')) || 0), 0);
      const newMemoLines = [];
      const batchSigs = new Set();
      for (const m of finalParsed.memos) {
        if (!m.text) continue;
        const curValidMemoIds = new Set([...memoIds, ...savedMemoIds]);
        const curEnv = { ...linkEnv, memoIds: curValidMemoIds };
        const normLinks = normalizeMemoLinks(m.links, curEnv);
        const supList = supersedesIdsOf(m.supersedes).filter((sid) => curValidMemoIds.has(sid));
        const normWatch = m.watch
          ? normalizeMemoWatch(m.watch, normLinks, normalizeMemoLinks, curEnv, {
            goalId: latestBrief?.id || null,
            playSec: frozen.playSec || 0,
            sanitizeFn: cleanStr,
          })
          : null;
        const contentWatchSig = `${m.text}\n${JSON.stringify(normWatch || null)}`;
        const batchSig = `${contentWatchSig}\n${supList.join(',')}`;
        if (batchSigs.has(batchSig)) continue;
        const activeNow = activeMemos(memos);
        const activeIdsNow = new Set(activeNow.map((am) => am.id));
        const liveSupHits = supList.filter((sid) => activeIdsNow.has(sid));
        if (!liveSupHits.length && activeNow.some((am) => `${am.text}\n${JSON.stringify(am.watch || null)}` === contentWatchSig)) continue;
        batchSigs.add(batchSig);
        const id = `m${++nextMemoNum}`;
        const supField = supList.length === 1 ? supList[0] : (supList.length > 1 ? supList : undefined);
        if (normWatch) savedWatchIds.push(id);
        const row = {
          id, rev, at_utc: atUtc, at_text: atText, play_sec: Math.round(frozen.playSec || 0),
          ...(frozen.condStr ? { gear_cond: frozen.condStr } : {}),
          situation: m.situation, text: m.text, links: normLinks,
          ...(supField ? { supersedes: supField } : {}),
          ...(normWatch ? { watch: normWatch } : {}),
        };
        memos.push(row);
        savedMemoIds.push(id);
        savedMemoSummaries.push({ id, situation: m.situation, watch: Boolean(normWatch) });
        newMemoLines.push(JSON.stringify(row));
      }

      const lastEventId = frozen.events.length ? frozen.events.at(-1).id : (prevSession?.last_event_id || 0);
      const nextSession = {
        v: 1, rev, way, model, cli_session_id: cliSessionId,
        last_call_ms: atMs, last_context_tokens: lastContextTokens,
        last_cli_cost_usd: lastCliCost,
        turn_count: Math.floor(newTurns.length / 2),
        last_event_id: lastEventId,
        join_sess: frozen.joinSess,
        order_sig: frozen.orderSig,
        base_snapshot: frozen.currSnap,
        turns: way === 'anthropic-api' ? newTurns : newTurns.slice(-16),
        latest_brief: latestBrief,
        ...(savedMemoSummaries.length ? { last_saved_memos: savedMemoSummaries } : {}),
        ...(cliDirty ? { force_fresh_next: true } : {}),
      };
      // Write session first so a disk error prevents orphan duplicate memos/history on retry.
      atomicWrite(sessionPath(frozen.world, frozen.member), `${JSON.stringify(nextSession, null, 1)}\n`);
      if (cliDirty) forceFreshNext.add(pk);
      else forceFreshNext.delete(pk);
      if (newMemoLines.length && fs.existsSync(dir)) {
        fs.appendFileSync(memosPath(frozen.world, frozen.member), newMemoLines.join('\n') + '\n', 'utf8');
      }
      if (rewriteHistory) {
        atomicWrite(historyPath(frozen.world, frozen.member), history.map((h) => JSON.stringify(h)).join('\n') + '\n');
      } else if (newHistLine && fs.existsSync(dir)) {
        fs.appendFileSync(historyPath(frozen.world, frozen.member), newHistLine + '\n', 'utf8');
      }

      const elapsedMs = now() - t0;
      writeLog({
        world: frozen.world, member: frozen.member, rev, sync, reasons: frozen.reasons, ok: true, ms: elapsedMs,
        way, model, compacted: compacted || recoveredFromResumeErr, lookup_used: lookupUsed, stale_dropped: false,
        context_tokens: lastContextTokens, usage: totalUsage, delta_cost_usd: deltaCostUsd,
        recalled_memos: [], saved_memos: savedMemoIds,
        ...(savedWatchIds.length ? { saved_watches: savedWatchIds } : {}),
        brief_id: latestBrief?.id || null, brief_goal: latestBrief?.goal || '',
      });

      return { ok: true, rev, ms: elapsedMs, compacted: compacted || recoveredFromResumeErr, lookupUsed, stale: false, latestBrief, savedMemos: savedMemoIds, savedWatches: savedWatchIds, recalledMemos: [], usage: totalUsage, deltaCostUsd };
    } finally {
      inFlight.delete(pk);
    }
  }

  function scheduleBackground(frozen, { signalVersion = null } = {}) {
    const pk = `${frozen.world}/${frozen.member}`;
    if (busy.has(pk)) {
      const cur = pending.get(pk) || { reasons: new Set(), latestInput: frozen, signalVersion: null };
      for (const r of frozen.reasons) cur.reasons.add(r);
      cur.latestInput = frozen;
      if (signalVersion) cur.signalVersion = signalVersion;
      pending.set(pk, cur);
      return;
    }
    busy.add(pk);
    setImmediate(async () => {
      let nextJob = frozen;
      let nextSigVer = signalVersion;
      try {
        while (nextJob) {
          if (!isOn(nextJob.member)) break;
          if ((backoffUntil.get(pk) || 0) > now()) break;
          if (nextSigVer) {
            const s = readJsonOr(sessionPath(nextJob.world, nextJob.member), null);
            const cb = s?.latest_brief;
            const curVer = cb?.id ? `${cb.id}:${cb.rev ?? s?.rev ?? 1}` : null;
            if (curVer && curVer !== nextSigVer) {
              nextJob = { ...nextJob, reasons: nextJob.reasons.filter((r) => !r.startsWith('signal_')) };
              if (!nextJob.reasons.length) {
                const p = pending.get(pk);
                if (p) { pending.delete(pk); nextJob = { ...p.latestInput, reasons: [...p.reasons] }; nextSigVer = p.signalVersion; continue; }
                break;
              }
            }
          }
          await executeRefresh(nextJob, { sync: false, allowLookup: true });
          const p = pending.get(pk);
          if (p) {
            pending.delete(pk);
            nextJob = { ...p.latestInput, reasons: [...p.reasons] };
            nextSigVer = p.signalVersion;
          } else {
            nextJob = null;
          }
        }
      } catch (e) {
        writeLog({ world: frozen.world, member: frozen.member, sync: false, ok: false, error: 'internal', detail: String(e?.message || e).slice(0, 200) });
      } finally {
        busy.delete(pk);
      }
    });
  }

  return {
    on: isOn,
    settings: modelEntryFor,
    isBusy: (world, member) => busy.has(`${world}/${member}`),
    runOnce: executeRefresh,
    activeMemosFor: (world, member) => (WORLD_RE.test(String(world || '')) ? activeMemos(readJsonl(memosPath(world, member))) : []),
    keyLabel: (k) => keyLabel(k, game),

    // Called inside /v1/plan before assemble(): runs synchronously at most ONCE per join on initial `auto_on` when no
    // prior strategy brief exists; otherwise returns the latest cached strategy block immediately (0 ms).
    async beforePlan({ body, ctx, member, memberName, recvAt = now(), signal = null }) {
      const world = body?.world;
      if (!isOn(member) || !WORLD_RE.test(String(world || ''))) {
        return { active: false, block: '', omitProject: false, syncMs: 0 };
      }
      const pk = `${world}/${member}`;
      const report = body?.report || {};

      const worldLasting = readLastingState(root, world).state;
      const hasUntriagedOrder = Array.isArray(report?.state?.work?.host_orders)
        && report.state.work.host_orders.some((o) => o && o.closed !== true && o.state === '받음');
      if (!hasUntriagedOrder) {
        latestOrderSigs.set(pk, orderSigOf(report, worldLasting, member));
      }

      let session = readJsonOr(sessionPath(world, member), null);
      const allRows = ctx?.store?.rows ? ctx.store.rows() : [];
      const joinSess = allRows.length ? String(allRows.at(-1)?.sess || '0') : '0';
      latestJoinSess.set(pk, joinSess);
      const joinKey = `${pk}:${joinSess}`;
      const trig = report?.wake?.trigger;

      let syncMs = 0;
      if (trig === 'auto_on' && !session?.latest_brief && !joinedSyncTried.has(joinKey) && !busy.has(pk)) {
        joinedSyncTried.add(joinKey);
        const frozen = freezeStrategyInput({ ctx, game, itemNames, root, world, member, memberName, report, reportId: body.report_id, recvAt, reasons: ['initial_auto_on'] });
        busy.add(pk);
        const t0 = now();
        try {
          const res = await executeRefresh(frozen, { sync: true, allowLookup: false, signal });
          if (res.ok && !res.stale) session = readJsonOr(sessionPath(world, member), null);
        } catch (e) {
          writeLog({ world, member, sync: true, ok: false, error: 'internal', detail: String(e?.message || e).slice(0, 200) });
        } finally {
          syncMs = Math.max(0, now() - t0);
          busy.delete(pk);
        }
      } else if (trig) {
        // Any first report in this join marks initial join handled so mid-play /ai goal auto_on never blocks synchronously.
        joinedSyncTried.add(joinKey);
      }

      const brief = session?.latest_brief || null;
      const block = renderStrategyBlock(brief, { nowMs: recvAt });
      const compactBlock = renderStrategyCompactBlock(brief);
      const briefRev = brief?.rev ?? session?.rev ?? null;
      const version = brief?.id ? `${brief.id}:${briefRev ?? 1}` : null;
      return { active: true, block, compactBlock, omitProject: !!block, syncMs, briefId: brief?.id || null, briefRev, version };
    },

    // Called at the end of /v1/plan after an accepted reply and lasting.apply(): checks whether a background deep-thought
    // refresh is warranted, freezes plain input values immediately, and schedules non-blocking execution.
    afterPlan({ body, ctx, member, memberName, recvAt = now(), accepted, answer, strategySignal = null, stratId = null, stratVersion = null, lastingApplied = null }) {
      const world = body?.world;
      if (!isOn(member) || !WORLD_RE.test(String(world || ''))) return;
      const pk = `${world}/${member}`;
      const report = body?.report || {};

      // Exclude orders that this accepted reply just closed (`answered` / `done` / `drop`) so simple chat greetings do not wake Opus.
      const answeredIds = new Set();
      if (accepted) {
        const openOrders = Array.isArray(report?.state?.work?.host_orders) ? report.state.work.host_orders.filter((o) => o && o.closed !== true) : [];
        if (typeof answer?.order === 'string' && ['answered', 'done', 'drop'].includes(answer.order)) {
          const actOrd = openOrders.find((o) => o.active) || openOrders[openOrders.length - 1];
          if (actOrd && Number.isInteger(actOrd.id)) answeredIds.add(actOrd.id);
        }
        if (isObj(answer?.orders)) {
          for (const [oid, stVal] of Object.entries(answer.orders)) {
            const stStr = typeof stVal === 'string' ? stVal : stVal?.state;
            if (['answered', 'done', 'drop'].includes(stStr) && /^\d+$/.test(oid)) answeredIds.add(Number(oid));
          }
        }
      }

      const worldLasting = readLastingState(root, world).state;
      const curOrderSig = orderSigOf(report, worldLasting, member, { answeredIds });
      latestOrderSigs.set(pk, curOrderSig);
      if (!accepted) return;

      const waitUntil = backoffUntil.get(pk) || 0;
      if (recvAt < waitUntil) return;

      const session = readJsonOr(sessionPath(world, member), null);
      const curBrief = session?.latest_brief || null;
      const curVersion = curBrief?.id ? `${curBrief.id}:${curBrief.rev ?? session?.rev ?? 1}` : null;
      const versionMatches = Boolean(stratVersion && curVersion && stratVersion === curVersion);

      const rows = ctx?.store?.rows ? ctx.store.rows() : [];
      if (rows.length) latestJoinSess.set(pk, String(rows.at(-1)?.sess || '0'));

      const isBusyNow = busy.has(pk);
      const p = isBusyNow ? pending.get(pk) : null;
      const fly = isBusyNow ? inFlight.get(pk) : null;
      const baseEventId = isBusyNow
        ? (p ? (p.latestInput?.events?.at(-1)?.id ?? 0) : (fly?.lastEventId ?? 0))
        : (session?.last_event_id || 0);
      const baseOrderSig = isBusyNow
        ? (p ? p.latestInput?.orderSig : fly?.orderSig)
        : session?.order_sig;
      const downAlreadyQueued = isBusyNow && Boolean(p ? p.reasons.has('down') : fly?.hasDown);

      const reasons = [];
      if (!isBusyNow && !session?.latest_brief) reasons.push('no_brief');

      const refreshMs = ((Number(uCfg().refreshMin) > 0 ? Number(uCfg().refreshMin) : 6)) * 60_000;
      if (!isBusyNow && session?.last_call_ms && recvAt - session.last_call_ms >= refreshMs) reasons.push('periodic');

      const trig = report?.wake?.trigger;
      const curJoinSess = rows.length ? String(rows.at(-1)?.sess || '0') : (latestJoinSess.get(pk) || '0');
      const curGoalId = stratId || curBrief?.id || '';
      const prevStall = stalledStreaks.get(pk);
      const sameStallScope = prevStall && prevStall.goalId === curGoalId && prevStall.joinSess === curJoinSess;
      if (trig === 'goal_stalled') {
        const streak = (sameStallScope ? prevStall.count : 0) + 1;
        if (streak >= 2) {
          reasons.push('stalled_streak');
          stalledStreaks.set(pk, { count: 0, goalId: curGoalId, joinSess: curJoinSess });
        } else {
          stalledStreaks.set(pk, { count: streak, goalId: curGoalId, joinSess: curJoinSess });
        }
      } else if (trig && trig !== 'retry') {
        stalledStreaks.delete(pk);
      }
      const tl = Array.isArray(report.timeline) ? report.timeline : [];
      const hasNewDown = rows.some((r) => r.id > baseEventId && r.kind === 'down')
        || (!downAlreadyQueued && (trig === 'back_up' || tl.some((ev) => ev?.kind === 'down' || (ev?.kind === 'fight' && Number(ev?.downs) > 0))));
      if (hasNewDown) reasons.push('down');

      const lastingChanged = Array.isArray(lastingApplied?.applied)
        && lastingApplied.applied.some((op) => (op.startsWith('direction_') || op.startsWith('standing_')) && !['standing_same', 'direction_already', 'direction_same'].includes(op));
      const orderChanged = baseOrderSig !== undefined && baseOrderSig !== curOrderSig;
      if (lastingChanged || orderChanged) reasons.push('order_or_role_change');

      let sigVer = null;
      if (versionMatches) {
        if (strategySignal?.signal === 'done') { reasons.push('signal_done'); sigVer = stratVersion; }
        else if (strategySignal?.signal === 'blocked') { reasons.push(`signal_blocked${strategySignal.note ? `(${cut(strategySignal.note, 40)})` : ''}`); sigVer = stratVersion; }
      }

      if (!reasons.length) return;
      const frozen = freezeStrategyInput({ ctx, game, itemNames, root, world, member, memberName, report, reportId: body.report_id, recvAt, reasons, answeredIds });
      scheduleBackground(frozen, { signalVersion: sigVer });
    },
  };
}
