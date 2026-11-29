// select-report.mjs — which parts of one report go into the prompt (2026-11-10 프롬프트선별-구현).
// Everything is carried as it is except the list fields in LISTS, and those only when their text is over BIG_CHARS:
// then the code keeps the lines that match a name or a tile of the situation (the order, the goal, the plan …), the
// near ones and the recent ones (the caps of the simulation, report 8절 3번), plus the lines the condition search
// asked for (select-retrieve.mjs), and adds a mark "N개 중 M개만 실음" as the last element. A field this file does
// not know is never cut.
export const BIG_CHARS = 2500;
export const HIT_CAP = 15;

const dist = (t) => { const m = String(t).match(/, (\d+)칸/); return m ? +m[1] : 1e9; };
const firstN = (a, n) => a.slice(0, n).map((_, i) => i);
const lastN = (a, n) => a.map((_, i) => i).slice(-n);

// id, where it is in the report, and the lines kept without any match (indexes into the list)
export const LISTS = [
  { id: 'chat', path: ['chat'], base: (a) => [...lastN(a, 8), ...a.map((x, i) => (x?.host === true ? i : -1)).filter((i) => i >= 0).slice(-4)] },
  { id: 'events', path: ['events'], base: (a) => lastN(a, 8) },
  { id: 'recent_fights', path: ['recent_fights'], base: (a) => lastN(a, 4) },
  { id: 'recent_downs', path: ['recent_downs'], base: (a) => lastN(a, 6) },
  { id: 'chests', path: ['chests'], base: (a) => firstN(a, 8) },   // the mod lists the nearest first
  { id: 'places', path: ['places'], base: (a) => placesBase(a), mark: (a, idx) => placesMark(a, idx) },
  { id: 'exp.recent', path: ['experience', 'recent'], base: (a) => firstN(a, 12) },   // newest first
  { id: 'exp.by_goal', path: ['experience', 'by_goal'], base: (a) => [...a.map((x, i) => (x && x.block !== undefined && x.block !== '없음' ? i : -1)).filter((i) => i >= 0).slice(0, 8), ...firstN(a, 4)] },
  // 공용생활 (design.md 4-4, M7): the mod fits team to its budgets (AIShareBoard.FitTeam); these are the second safety only
  { id: 'team.members', path: ['team', 'members'], base: (a) => firstN(a, 4) },
  { id: 'team.shared', path: ['team', 'shared'], base: (a) => firstN(a, 6) },
  // 공용생활 6-3 (커밋 11): the mod carries one line per worn piece (3 at most in practice) and a bundle line; the second safety only
  { id: 'maintain_options', path: ['maintain_options'], base: (a) => firstN(a, 4) },
];
const FIELD_ID = 'exp_field', FIELD_MARK = '마지막 현장 관측', FIELD_BASE = 10;

// places by kind (review 2026-11-10: "the nearest 12" was mostly water tiles). A line is the where of goto·place·
// maintain·smelt, so every station, chest, pot, door, base, core and farm line stays however far; only the kinds that
// come in hundreds are cut to the nearest: each ore PLACE_ORE, water PLACE_WATER. Any other kind over PLACE_OTHER
// lines is cut to its nearest PLACE_OTHER (a safety cap; the mod already groups many chests).
export const PLACE_ORE = 6, PLACE_WATER = 2, PLACE_OTHER = 40;
const placeKind = (x) => { const t = String(x), m = t.match(/^([a-z_]+):([A-Za-z0-9]+)?/); return !m ? 'fixed' : m[1] === 'ore' ? `ore:${m[2] || ''}` : m[1]; };
const placeCap = (k) => (k === 'fixed' ? Infinity : k.startsWith('ore:') ? PLACE_ORE : k === 'water' ? PLACE_WATER : PLACE_OTHER);
function placesBase(a) {
  const by = new Map();
  a.forEach((x, i) => { const k = placeKind(x); (by.get(k) || by.set(k, []).get(k)).push(i); });
  const keep = [];
  for (const [k, idx] of by) keep.push(...[...idx].sort((p, q) => dist(a[p]) - dist(a[q]) || p - q).slice(0, placeCap(k)));
  return keep;
}
function placesMark(a, idx) {
  const all = {}, kept = {}, on = new Set(idx);
  a.forEach((x, i) => { const k = placeKind(x); all[k] = (all[k] || 0) + 1; if (on.has(i)) kept[k] = (kept[k] || 0) + 1; });
  const cutKinds = Object.keys(all).filter((k) => (kept[k] || 0) < all[k]).map((k) => `${k} ${all[k]}개 중 ${kept[k] || 0}개`);
  return `(전체 ${a.length}개 중 ${idx.length}개만 실음: ${cutKinds.join(', ')}. 다른 종류는 모두 실음. 나머지 ${a.length - idx.length}개는 이번 입력에서 생략됨)`;
}

const text = (x) => (typeof x === 'string' ? x : JSON.stringify(x));
const J = (v) => (v == null ? '' : typeof v === 'string' ? v : JSON.stringify(v));

// Names (ObjectID spelling) and tiles in the situation: what the host asked, the goal, the plan, the last decision,
// the reject reason, the alerts, the hand and the bag.
export function situationTokens(r, skip = []) {
  const t = J([r.host_order, r.host_orders_open, r.goal_now?.text, r.goal, r.last_ended, r.step, r.plan, r.last_decision, r.last_answer_rejected, r.gear_alert, r.smelt_alert, r.goal_observation, r.execution_observation, r.why_ended, r.recent_failures, r.craft_needed, r.me?.hand, Object.keys(r.me?.bag && typeof r.me.bag === 'object' ? r.me.bag : {})]);
  const no = new Set(['Core', 'Keeper', 'Claude', 'ChatGPT', 'Gemini', 'Grok', ...skip.filter(Boolean)]);
  const names = [...new Set(t.match(/[A-Z][A-Za-z]{3,}/g) || [])].filter((x) => !no.has(x));
  const tiles = [...new Set((t.match(/-?\d+,\s?-?\d+/g) || []).map((x) => x.replace(/\s/g, '')))];
  const nameRe = names.map((n) => new RegExp(`(?<![A-Za-z])${n}(?![A-Za-z])`)), tileRe = tiles.map((c) => new RegExp(`(?<![\\d.-])${c.replace(/[-]/g, '\\-')}(?![\\d.])`));
  return { names, tiles, hit: (s) => nameRe.some((re) => re.test(s)), hitTile: (s) => tileRe.some((re) => re.test(s)) };
}

export const cutMark = (n, m) => `(전체 ${n}개 중 ${m}개만 실음. 나머지 ${n - m}개는 이번 입력에서 생략됨)`;

function keepSet(items, base, tok, forced) {
  const keep = new Set(base);
  // a tile names one line, a name may be on many: each has its own cap, so a common name does not crowd a tile out
  let hits = 0, tiles = 0;
  for (let i = 0; i < items.length && tiles < HIT_CAP; i++) if (tok.hitTile(text(items[i]))) { keep.add(i); tiles++; }
  for (let i = 0; i < items.length && hits < HIT_CAP; i++) if (tok.hit(text(items[i]))) { keep.add(i); hits++; }
  for (const i of forced || []) if (i >= 0 && i < items.length) keep.add(i);
  return [...keep].filter((i) => i >= 0 && i < items.length).sort((a, b) => a - b);
}

// forced: Map(list id -> indexes the search wants kept). Returns the report to send (the input is not changed) and
// the cut lists [{id, n, m, chars, kept}].
export function cutReport(report, { forced = new Map(), skipNames = [] } = {}) {
  const tok = situationTokens(report, skipNames);
  const out = { ...report }, cuts = [];
  for (const L of LISTS) {
    const [k, k2] = L.path;
    const list = k2 ? report[k]?.[k2] : report[k];
    if (!Array.isArray(list) || list.length < 2) continue;
    const chars = JSON.stringify(list).length;
    if (chars <= BIG_CHARS) continue;
    const idx = keepSet(list, L.base(list), tok, forced.get(L.id));
    if (idx.length >= list.length) continue;
    const cut = [...idx.map((i) => list[i]), L.mark ? L.mark(list, idx) : cutMark(list.length, idx.length)];
    if (k2) out[k] = { ...out[k], [k2]: cut }; else out[k] = cut;
    cuts.push({ id: L.id, n: list.length, m: idx.length, chars, kept: JSON.stringify(cut).length, idx });
  }
  // the field list at the end of expedition_observation (a string, items joined by " / "; the last item also holds
  // the closing sentences, so it always stays)
  const e = report.expedition_observation;
  if (typeof e === 'string') {
    const at = e.indexOf(FIELD_MARK);
    const field = at < 0 ? '' : e.slice(at), items = field.split(' / ');
    if (field.length > BIG_CHARS && items.length > 2) {
      const idx = keepSet(items, [...firstN(items, FIELD_BASE), items.length - 1], tok, forced.get(FIELD_ID));
      if (idx.length < items.length) {
        const kept = idx.map((i) => items[i]);
        kept.splice(kept.length - 1, 0, cutMark(items.length, idx.length));
        out.expedition_observation = e.slice(0, at) + kept.join(' / ');
        cuts.push({ id: FIELD_ID, n: items.length, m: idx.length, chars: field.length, kept: kept.join(' / ').length, idx });
      }
    }
  }
  return { report: out, cuts };
}

// The list a forced index refers to (the search reads the same lists before they are cut).
export function listItems(report, id) {
  if (id === FIELD_ID) { const e = String(report.expedition_observation || ''), at = e.indexOf(FIELD_MARK); return at < 0 ? [] : e.slice(at).split(' / '); }
  const L = LISTS.find((x) => x.id === id);
  if (!L) return [];
  const [k, k2] = L.path, v = k2 ? report[k]?.[k2] : report[k];
  return Array.isArray(v) ? v.map(text) : [];
}
