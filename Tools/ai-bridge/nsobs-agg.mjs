// nsobs-agg.mjs — the tables of 비발화 근거 관측 (design 2026-11-15-비발화근거-관측/design.md 6.4, D4; review-impl F5~F9,
// R7, R9, R11). Developer tool: reads the bridge's logs/nonspeech-observe.jsonl (one line per observed call,
// nonspeech-observe.mjs), optionally recall.jsonl (recall_reached) and copies of the game's Player.log (b2 outside
// count), and prints Markdown.
//
//   node nsobs-agg.mjs --obs logs/nonspeech-observe.jsonl [--obs …] [--recall logs/recall.jsonl]
//        [--playerlog Player-2026-11-15a.log[=<sess>[:<conn>]]] [--playerlog …] [--verify verify.json]
//        [--th a3=0.1,T2-b1=0.1,T3-b1=0.1,b2=0.05] [--min-bundles 20] [--sample 5 --sample-out rows.jsonl] [--json out.json]
//
// - Only sent calls (a CLI call was made) are counted. (a) a3 counts post_fix lines only; pre_fix report_defect is its own table.
// - Bins by play_s: 0–1, 1–2, 2–5, 5–10, 10–20, 20–50, 50–100, 100+ hours.
// - Bundles (review F9): the same world, member, connection, item and key within 10 minutes of play time (600 play
//   seconds) counted FROM THE BUNDLE'S FIRST CALL (not from its last: a 2-minute periodic cue never chains into hours);
//   a bundle's status is its FIRST call's — the state when that evidence first mattered — never "memory_only if any call
//   was": one call that missed among thirty that had it must not make the bundle a miss (that rule leans the D4 ③ mark
//   towards turning the reflection mode on). How many bundles had any memory_only call is shown beside, as a count.
// - Metrics per item (design 6.4-5): a3 / T2-b1 memory_only/(first_input+memory_only); T3-b1 memory_only/(memory_only+
//   nowhere); T1-b2 and T2-b2 apart (review F5; one threshold "b2"): the calls with an outside failure record (Player.log
//   "no route" for that chest of that member before the report in the same connection, or a path-caused blocked take after
//   the chest was last opened, in the files) among the calls whose outside record is known; first_input apart. c1-same:
//   no threshold — the design counts a memory_only there as a record mismatch (code: next to 0), shown as a warning
//   (review R9). c1-prev: counts only (by end session_end / unclosed; closed_later left out).
// - lookup_error: a scene that could not be judged (budget, exception) leaves its main items as lookup_error (a3; b1 and
//   b2 per target; c1-same), so they are in each item's denominator and error rate (review F8).
// - D4 per item and bin: ① bundles >= --min-bundles; ② verify precision >= 0.9 both ways (from --verify, else "미확인") and
//   lookup_error < 10%; ③ metric >= the item's threshold (--th; the design's starting values); ④ the outcome split is shown,
//   the judgement is the reader's.
// - Player.log (review F7, R11): read line by line. t= is seconds since the game process started and report numbers
//   restart each connection, so a file is cut into connections where a member's report number does not grow or t= goes
//   back; each piece is matched to the observe lines of one (sess, connection) by its "PLANNER: report #N sent" lines
//   (member, N), or given as file=sess[:conn]. The chest's last opening is not in Player.log here: range "session".
// - recall_reached (review F6): recall.jsonl is written after the decision; it is joined by the observe line's t_end.
// - --verify: {"<item>|<bin>": {"fp": 0.05, "fn": 0.08}} (rates from a judge agent reading the sample rows).
import fs from 'node:fs';
import path from 'node:path';
import readline from 'node:readline';
import { fileURLToPath } from 'node:url';

const argv = process.argv.slice(2);
const many = (k) => argv.flatMap((a, i) => (a === `--${k}` && argv[i + 1] ? [argv[i + 1]] : []));
const opt = (k, d) => { const i = argv.indexOf(`--${k}`); return i >= 0 ? argv[i + 1] : d; };

export const BINS = [1, 2, 5, 10, 20, 50, 100];
export const binOf = (playS) => { if (typeof playS !== 'number' || !(playS >= 0)) return '?'; /* null >= 0 is true in JS: a line without play_s is '?', not 0-1 */ const h = playS / 3600; const i = BINS.findIndex((b) => h < b); return i < 0 ? '100+' : `${i ? BINS[i - 1] : 0}-${BINS[i]}`; };
export const BIN_ORDER = ['0-1', '1-2', '2-5', '5-10', '10-20', '20-50', '50-100', '100+', '?'];
export const TH = { a3: 0.1, 'T2-b1': 0.1, 'T3-b1': 0.1, b2: 0.05 };
export const NAME_TO_MEMBER = { Claude: 'claude', ChatGPT: 'gpt', Gemini: 'gemini', Grok: 'grok' };
const BUNDLE_S = 600;
// 반영 확인 N2 (HEAD 결정 2026-11-16): a situation = the bundles of one key that follow on each other (the next bundle starts
// within BUNDLE_S of the last call of the one before). D4 ① stays the bundle count (the user's 20); a row with fewer than
// FEW_SITUATIONS situations is only marked '한 상황 쏠림' (one long situation may fill ① and lead ③).
export const FEW_SITUATIONS = 5;
const thKeyOf = (item) => (/-b2$/.test(item) ? 'b2' : item);

const readJsonl = (f) => fs.readFileSync(f, 'utf8').split('\n').map((l, i) => ({ l, i })).filter((x) => x.l.trim()).flatMap((x) => { try { return [{ ...JSON.parse(x.l), _src: `${path.basename(f)}:${x.i + 1}` }]; } catch { return []; } });
const pct = (x) => (x == null ? '-' : `${(x * 100).toFixed(1)}%`);
const tileKey = (t) => (Array.isArray(t) ? `${t[0]},${t[1]}` : '');
const MAIN = { a: 'a3', c: 'c1-same' };   // an item of an older line without an id (a whole scene left as an error)

// ---------------------------------------------------------------- rows: one per (call, scene item)
export function rowsOf(lines) {
  const rows = [], defect = [], skipped = { skip: 0, unsent: 0, err: 0 };
  for (const L of lines) {
    if (L.skip) { skipped.skip++; continue; }
    if (L.sent !== true) { skipped.unsent++; continue; }
    if (L.err) skipped.err++;
    const conn = L.conn?.n ?? null;
    const base = { member: L.member, world: L.world, report_id: L.report_id, t: L.t, t_end: L.t_end, sess: L.sess, conn, lk: `${L.sess}|${conn}`, play_s: L.play_s, bin: binOf(L.play_s), trigger: L.trigger, outcome: L.outcome || {}, src: L._src };
    for (const s of L.scenes || []) {
      if (s.cue === null) continue;
      for (const it of s.items || []) {
        if (!it.id) { if (MAIN[s.scene]) rows.push({ ...base, item: MAIN[s.scene], key: '', status: 'lookup_error', why: it.why }); continue; }
        if (s.scene === 'a' && it.id === 'a3') {
          const key = tileKey(it.where?.[0]?.key || it.keys?.[0]?.tile || it.team?.[0]?.tile);
          const r = { ...base, item: 'a3', key, status: it.status, why: it.why, orig_report: it.orig_report, others: it.orig_absent_others_placed, held: s.cue?.held, spare_ok: s.cue?.spare_ok, worn: (s.cue?.slots || []).map((x) => x.item), kind: 'SalvageAndRepairStation' };
          if (L.a_report_rule === 'post_fix') rows.push(r); else defect.push(r);
          continue;
        }
        if (s.scene === 'b' && (it.id === 'b1' || it.id === 'b2')) {
          rows.push({ ...base, item: `${it.src}-${it.id}`, key: `${tileKey(it.key?.tile)}|${it.id === 'b2' ? '' : it.key?.item || ''}`, tile: it.key?.tile || null, kind: it.key?.item, status: it.status, why: it.why, later: it.later, where: it.where });
          continue;
        }
        if (s.scene === 'c' && it.id === 'c1') {
          if (it.more) continue;
          rows.push({ ...base, item: it.session === 'prev' ? 'c1-prev' : 'c1-same', key: it.key || '', status: it.status, why: it.why, end: it.end, closed_later: it.closed_later, sessions_since: it.sessions_since, real_s: it.real_s });
        }
      }
    }
  }
  return { rows, defect, skipped };
}

// ---------------------------------------------------------------- Player.log, cut into connections
const RE_T = /t=([\d.]+) @(\S+) /;
const RE_SENT = /t=([\d.]+) @(\S+) PLANNER: report #(\d+) sent/;
const RE_NOROUTE = /t=([\d.]+) @(\S+) BASE: remembered chest \((-?\d+),\s?(-?\d+)\)(?: with (\S+))?: no route/;
const memberOf = (name) => NAME_TO_MEMBER[name] || name.toLowerCase();
export async function readPlayerLog(file) {
  const pieces = [];
  let cur = null, lastT = -1;
  const lastN = new Map();
  const open = () => { cur = { file, piece: pieces.length, reports: new Map(), noRoute: new Map() }; pieces.push(cur); lastN.clear(); };
  open();
  const rl = readline.createInterface({ input: fs.createReadStream(file, { encoding: 'utf8' }), crlfDelay: Infinity });
  for await (const l of rl) {
    const tm = l.match(RE_T);
    if (!tm) continue;
    const t = +tm[1];
    if (t < lastT) open();   // a new game process
    lastT = t;
    let m = l.match(RE_SENT);
    if (m) {
      const mem = memberOf(m[2]), n = +m[3];
      if (lastN.has(mem) && n <= lastN.get(mem) && cur.reports.size) open();   // the report numbers restarted: a new connection
      lastN.set(mem, n);
      const k = `${mem}#${n}`;
      if (!cur.reports.has(k)) cur.reports.set(k, t);
      continue;
    }
    m = l.match(RE_NOROUTE);
    if (m) {
      const k = `${memberOf(m[2])}|${m[3]},${m[4]}`;
      const o = cur.noRoute.get(k) || { first: t, last: t, n: 0, items: new Set() };
      o.last = t; o.n++; if (m[5]) o.items.add(m[5]);
      cur.noRoute.set(k, o);
    }
  }
  return pieces.filter((p) => p.reports.size || p.noRoute.size);
}
// which (sess, connection) each Player.log piece is: given (file=sess[:conn]), or the one whose (member, report) set it
// shares most (over half); one piece per (sess, connection), the better share wins
export function matchLogs(pieces, rows) {
  const byKey = new Map();
  for (const r of rows) { if (!r.sess) continue; (byKey.get(r.lk) || byKey.set(r.lk, new Set()).get(r.lk)).add(`${r.member}#${r.report_id}`); }
  const best = new Map();
  for (const p of pieces) {
    let bk = null, bs = 0;
    for (const [k, set] of byKey) {
      const [s, c] = k.split('|');
      if (p.sess && s !== p.sess) continue;
      if (p.conn != null && c !== String(p.conn)) continue;
      let n = 0; for (const x of set) if (p.reports.has(x)) n++;
      const share = set.size ? n / set.size : 0;
      if (share > bs) { bk = k; bs = share; }
    }
    if (bk && bs > 0.5 && (!best.has(bk) || best.get(bk).share < bs)) best.set(bk, { piece: p, share: bs });
  }
  return new Map([...best].map(([k, v]) => [k, v.piece]));
}
// b2: outside record known (true / false) or not (null)
export function b2Outside(r, logByKey) {
  if (r.status === 'memory_only') return { outside: true, via: 'goal_blocked' };
  const lg = logByKey.get(r.lk);
  if (!lg || !r.tile) return { outside: null };
  const at = lg.reports.get(`${r.member}#${r.report_id}`);
  if (at == null) return { outside: null };
  const nr = lg.noRoute.get(`${r.member}|${r.tile[0]},${r.tile[1]}`);
  return nr && nr.first < at ? { outside: true, via: 'player_log', range: 'session', first_t: nr.first } : { outside: false, range: 'session' };
}

// ---------------------------------------------------------------- bundles and metrics
export function bundles(rows) {
  const by = new Map();
  for (const r of [...rows].sort((a, b) => (a.play_s ?? 0) - (b.play_s ?? 0))) {
    const k = `${r.world}|${r.member}|${r.conn}|${r.item}|${r.key}`;   // review R7: world and connection in the key
    const list = by.get(k) || by.set(k, []).get(k);
    const last = list[list.length - 1];
    if (last && (r.play_s ?? 0) - last.startPlay <= BUNDLE_S) last.rows.push(r);   // from the bundle's first call (F9)
    else {
      // N2: the same situation goes on when this bundle starts within BUNDLE_S of the last call of the bundle before
      const goesOn = last && (r.play_s ?? 0) - (last.rows[last.rows.length - 1].play_s ?? 0) <= BUNDLE_S;
      list.push({ rows: [r], startPlay: r.play_s ?? 0, bin: r.bin, item: r.item, situation: goesOn ? last.situation : `${k}#${list.length}` });
    }
  }
  return [...by.values()].flat().map((b) => ({ ...b, status: b.rows[0].status, outside: b.rows[0].outside ?? null, any_memory_only: b.rows.some((x) => x.status === 'memory_only') }));
}
const count = (list, f) => list.filter(f).length;
export function metric(item, list) {
  const st = (s) => count(list, (x) => x.status === s);
  if (item === 'T3-b1') { const d = st('memory_only') + st('nowhere'); return { value: d ? st('memory_only') / d : null, n: d, formula: 'memory_only/(memory_only+nowhere)' }; }
  if (/-b2$/.test(item)) { const known = list.filter((x) => x.status !== 'first_input' && x.status !== 'lookup_error' && x.outside != null); return { value: known.length ? count(known, (x) => x.outside) / known.length : null, n: known.length, first_input: st('first_input'), unknown: count(list, (x) => x.status !== 'first_input' && x.status !== 'lookup_error' && x.outside == null), formula: 'outside failure / calls with the outside record known' }; }
  if (item === 'c1-same') return { value: null, n: list.length, mismatch: st('memory_only'), formula: 'record mismatch count (no threshold)' };
  if (item === 'c1-prev' || item === 'T1-b1') return { value: null, n: list.length, formula: 'counts only' };
  const d = st('first_input') + st('memory_only');
  return { value: d ? st('memory_only') / d : null, n: d, formula: 'memory_only/(first_input+memory_only)' };
}
// the outcome proxy (design 6.4-7): what the answer did
export function outcomeOf(r) {
  const o = r.outcome || {}, s = JSON.stringify([o.goal, o.plan]);
  if (r.item === 'a3') {
    if (/SalvageAndRepairStation/.test(s) && /"do":"place"|place SalvageAndRepairStation/.test(s)) return 'place_station';
    if (/repair|수리/.test(s)) return 'repair';
    if ((r.worn || []).some((w) => new RegExp(`"do":"craft"[^}]*"item":"${w}"|craft ${w}\\b`).test(s))) return 'craft_new';
    return o.decision === 'hold' || o.decision === 'keep' || !o.goal ? 'nothing' : 'other';
  }
  if (/-b[12]$/.test(r.item)) { if (!r.tile) return 'other'; const t = `${r.tile[0]},${r.tile[1]}`; return s.includes(`chest:${t}`) || s.includes(`@${t}`) ? 'that_chest' : 'other_source'; }
  if (r.item.startsWith('c1')) return o.order != null ? 'order' : 'other';
  return 'other';
}
// recall_reached: this decision's recall results name the key (tile, or the order's words). recall.jsonl is written right
// after the decision: joined by the observe line's t_end (±3 s), else the first recall line of that report within 180 s after t
export function recallIndex(lines) {
  const m = new Map();
  for (const l of lines) { const k = `${l.world}|${l.member}|${l.report_id}`; (m.get(k) || m.set(k, []).get(k)).push({ t: Date.parse(l.t), text: JSON.stringify((l.rounds || []).map((x) => x.result)) }); }
  return m;
}
export function recallOf(r, idx) {
  const list = idx?.get(`${r.world}|${r.member}|${r.report_id}`) || [];
  const te = Date.parse(r.t_end), t = Date.parse(r.t);
  let hit = Number.isFinite(te) ? list.find((x) => Math.abs(x.t - te) <= 3000) : null;
  if (!hit && Number.isFinite(t)) hit = list.filter((x) => x.t >= t && x.t - t <= 180000).sort((a, b) => a.t - b.t)[0] || null;
  return hit;
}
function recallReached(r, idx) {
  const hit = recallOf(r, idx);
  if (!hit) return null;
  const needle = r.item.startsWith('c1') ? r.key.slice(0, 20) : r.tile ? `${r.tile[0]},${r.tile[1]}` : r.key.split('|')[0];
  return needle ? hit.text.includes(needle) : null;
}

// ---------------------------------------------------------------- the report
export function aggregate({ lines, recall = [], logs = [], verify = {}, th = TH, minBundles = 20 }) {
  const { rows, defect, skipped } = rowsOf(lines);
  const logByKey = matchLogs(logs, rows);
  const rIdx = recall.length ? recallIndex(recall) : null;
  for (const r of rows) {
    if (/-b2$/.test(r.item)) Object.assign(r, b2Outside(r, logByKey));
    r.answer = outcomeOf(r);
    if (rIdx) r.recall_reached = recallReached(r, rIdx);
  }
  const usable = rows.filter((r) => !(r.item === 'c1-prev' && r.closed_later));
  const B = bundles(usable);
  const items = [...new Set(usable.map((r) => r.item))].sort();
  const table = [];
  for (const item of items) for (const bin of BIN_ORDER) {
    const calls = usable.filter((r) => r.item === item && r.bin === bin);
    if (!calls.length) continue;
    const bs = B.filter((b) => b.item === item && b.bin === bin);
    const mCall = metric(item, calls), mB = metric(item, bs);
    const lookupErr = count(calls, (x) => x.status === 'lookup_error') / calls.length;
    const v = verify[`${item}|${bin}`];
    const thv = th[thKeyOf(item)];
    const d4 = {
      n_bundles: bs.length >= minBundles,
      precision: v ? (1 - (v.fp ?? 1) >= 0.9 && 1 - (v.fn ?? 1) >= 0.9 && lookupErr < 0.1) : null,
      lookup_ok: lookupErr < 0.1,
      metric: thv != null && mB.value != null ? mB.value >= thv : null,
    };
    const by = (f) => Object.fromEntries([...new Set(calls.map(f))].map((k) => [k, count(calls, (x) => f(x) === k)]));
    const situations = new Set(bs.map((b) => b.situation)).size;
    table.push({ item, bin, calls: calls.length, bundles: bs.length, situations, few_situations: situations < FEW_SITUATIONS, any_memory_only_bundles: count(bs, (b) => b.any_memory_only), metric_calls: mCall, metric_bundles: mB, statuses: by((x) => x.status), lookup_error: lookupErr, budget: count(calls, (x) => x.why === 'budget'), d4,
      warning: item === 'c1-same' && mCall.mismatch ? `기록 불일치 ${mCall.mismatch}건` : undefined,
      by_trigger: by((x) => x.trigger), by_member: by((x) => x.member),
      outcome: { memory_only: byAns(calls.filter((x) => x.status === 'memory_only')), first_input: byAns(calls.filter((x) => x.status === 'first_input')) },
      recall_reached: rIdx ? count(calls, (x) => x.status === 'memory_only' && x.recall_reached === true) : null,
      orig_report: item === 'a3' ? by((x) => `${x.status}/${x.orig_report}`) : undefined,
      held_spare: item === 'a3' ? by((x) => `held=${!!x.held} spare=${!!x.spare_ok}`) : undefined,
      prev: item === 'c1-prev' ? by((x) => x.end || '?') : undefined,
    });
  }
  const pre = BIN_ORDER.map((bin) => { const l = defect.filter((r) => r.bin === bin); return l.length ? { bin, calls: l.length, report_defect: count(l, (x) => x.status === 'report_defect'), orig_absent_others_placed: count(l, (x) => x.others === true), statuses: Object.fromEntries([...new Set(l.map((x) => x.status))].map((s) => [s, count(l, (x) => x.status === s)])) } : null; }).filter(Boolean);
  const post = BIN_ORDER.map((bin) => { const l = rows.filter((r) => r.item === 'a3' && r.bin === bin); return l.length ? { bin, orig_absent_others_placed: count(l, (x) => x.others === true) } : null; }).filter(Boolean);
  const sent = lines.filter((x) => x.sent === true && !x.skip);
  const chars = BIN_ORDER.map((bin) => { const l = sent.filter((x) => binOf(x.play_s) === bin); return l.length ? { bin, calls: l.length, report_chars: Math.round(l.reduce((a, x) => a + (x.report_chars || 0), 0) / l.length), sent_chars: Math.round(l.reduce((a, x) => a + (x.sent_chars || 0), 0) / l.length), ms_max: Math.max(...l.map((x) => x.ms || 0)), prep_ms_max: Math.max(...l.map((x) => x.prep_ms || 0)) } : null; }).filter(Boolean);
  const matched = new Set(logByKey.values());
  return { lines: lines.length, skipped, rows: rows.length, table, pre_fix: pre, post_fix_others: post, chars,
    logs: [...logByKey.entries()].map(([k, p]) => ({ key: k, file: p.file, piece: p.piece })), unmatched_logs: logs.filter((p) => !matched.has(p)).map((p) => `${p.file}#${p.piece}`), rowsList: rows };
}
function byAns(list) { const o = {}; for (const r of list) o[r.answer] = (o[r.answer] || 0) + 1; return o; }

export function markdown(A, th = TH, minBundles = 20) {
  const out = [];
  const yn = (x) => (x === true ? '넘음' : x === false ? '못 넘음' : '미확인');
  out.push(`# 비발화 근거 관측 집계`, '', `관측 줄 ${A.lines} (보내지 않음 ${A.skipped.unsent}, 기억 없음 skip ${A.skipped.skip}, err 있는 줄 ${A.skipped.err}), 판정 행 ${A.rows}.`);
  out.push(`Player.log 대응: ${A.logs.length ? A.logs.map((x) => `${path.basename(x.file)}#${x.piece}→${x.key}`).join(', ') : '없음'}${A.unmatched_logs.length ? ` / 대응 못 함: ${A.unmatched_logs.map((f) => path.basename(f)).join(', ')}` : ''}`, '');
  out.push(`## 항목별 지표와 D4 (문턱: ${Object.entries(th).map(([k, v]) => `${k} ${pct(v)}`).join(', ')}; 묶음 ${minBundles} 이상; verify 정밀도 90%; lookup_error 10% 미만)`, '');
  out.push('| 항목 | 구간(h) | 호출 | 묶음(memory_only 낀 묶음) | 상황 | 지표(호출) | 지표(묶음, 첫 호출 기준) | ① 묶음 | ② 정밀도·오류 | ③ 문턱 | 상태 | 답(memory_only / first_input) |', '|---|---|---|---|---|---|---|---|---|---|---|---|');
  for (const r of A.table) {
    const st = Object.entries(r.statuses).map(([k, v]) => `${k} ${v}`).join(', ');
    const ans = `${JSON.stringify(r.outcome.memory_only)} / ${JSON.stringify(r.outcome.first_input)}`;
    const extra = /-b2$/.test(r.item) ? ` (first_input ${r.metric_calls.first_input}, 바깥 기록 모름 ${r.metric_calls.unknown})` : '';
    const m3 = r.item === 'c1-same' ? (r.warning ? `경고: ${r.warning}` : '불일치 없음') : yn(r.d4.metric);
    out.push(`| ${r.item} | ${r.bin} | ${r.calls} | ${r.bundles}(${r.any_memory_only_bundles}) | ${r.situations}${r.few_situations ? ' (한 상황 쏠림)' : ''} | ${pct(r.metric_calls.value)}${extra} | ${pct(r.metric_bundles.value)} | ${yn(r.d4.n_bundles)} | ${r.d4.precision == null ? `미확인(verify 없음), 오류 ${pct(r.lookup_error)}` : yn(r.d4.precision)} | ${m3} | ${st} | ${ans} |`);
  }
  out.push('', `④(결과 쏠림)는 위 "답" 칸을 보고 판단한다. a3: repair / craft_new / place_station / nothing / other, b: that_chest / other_source, c: order / other. c1-same은 반영 후보 문턱이 아니라 기록 불일치 경고다. "상황"은 같은 열쇠의 이어진 묶음(다음 묶음이 앞 묶음 마지막 호출에서 ${BUNDLE_S} play초 안에 시작)을 하나로 친 수다. ①은 묶음 수 그대로 보고, 상황이 ${FEW_SITUATIONS}개 미만이면 "한 상황 쏠림"으로만 표시한다.`, '');
  const det = A.table.filter((r) => r.item === 'a3' || r.item === 'c1-prev');
  if (det.length) {
    out.push('## a3·c1-prev 내역', '', '| 항목 | 구간 | 내역 |', '|---|---|---|');
    for (const r of det) out.push(`| ${r.item} | ${r.bin} | ${r.item === 'a3' ? `${JSON.stringify(r.orig_report)} ${JSON.stringify(r.held_spare)}` : JSON.stringify(r.prev)} |`);
    out.push('');
  }
  out.push('## (a) 고침 전(pre_fix) — 반영 판단에 쓰지 않음(D7)', '', '| 구간 | 호출 | report_defect | orig_absent_others_placed | 상태 |', '|---|---|---|---|---|');
  for (const r of A.pre_fix) out.push(`| ${r.bin} | ${r.calls} | ${r.report_defect} | ${r.orig_absent_others_placed} | ${JSON.stringify(r.statuses)} |`);
  out.push('', `고침 뒤(post_fix) orig_absent_others_placed: ${A.post_fix_others.map((r) => `${r.bin} ${r.orig_absent_others_placed}`).join(', ') || '없음'} — 고침 전과 비슷하면 고침이 덜 된 것으로 HEAD에 알린다.`, '');
  out.push('## 구간별 보고 크기와 판정 시간', '', '| 구간 | 호출 | report_chars 평균 | sent_chars 평균 | ms 최대 | prep_ms 최대 |', '|---|---|---|---|---|---|');
  for (const r of A.chars) out.push(`| ${r.bin} | ${r.calls} | ${r.report_chars} | ${r.sent_chars} | ${r.ms_max} | ${r.prep_ms_max} |`);
  return out.join('\n');
}

// verify sample: up to n rows per (item, bin, status in memory_only / first_input), with the observe line they came from
export function sample(rows, n) {
  const out = [], seen = new Map();
  for (const r of rows) {
    if (r.status !== 'memory_only' && r.status !== 'first_input') continue;
    const k = `${r.item}|${r.bin}|${r.status}`, c = seen.get(k) || 0;
    if (c >= n) continue;
    seen.set(k, c + 1);
    out.push({ item: r.item, bin: r.bin, status: r.status, key: r.key, member: r.member, report_id: r.report_id, t: r.t, src: r.src });
  }
  return out;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const obsFiles = many('obs');
  if (!obsFiles.length) { console.log('usage: node nsobs-agg.mjs --obs logs/nonspeech-observe.jsonl [--recall …] [--playerlog file[=sess[:conn]]] [--verify v.json] [--th a3=0.1,…] [--min-bundles 20] [--sample N --sample-out f] [--json f]'); process.exit(2); }
  const lines = obsFiles.flatMap(readJsonl);
  const recall = many('recall').flatMap(readJsonl);
  const logs = [];
  for (const s of many('playerlog')) {
    const i = s.lastIndexOf('='), f = i > 2 ? s.slice(0, i) : s, spec = i > 2 ? s.slice(i + 1) : '';
    const [sess, conn] = spec ? spec.split(':') : [null, null];
    for (const p of await readPlayerLog(f)) logs.push({ ...p, sess: sess || null, conn: conn != null && conn !== '' ? +conn : null });
  }
  const verify = opt('verify') ? JSON.parse(fs.readFileSync(opt('verify'), 'utf8')) : {};
  const th = { ...TH };
  for (const p of String(opt('th', '')).split(',').filter(Boolean)) { const [k, v] = p.split('='); if (k && Number.isFinite(+v)) th[k] = +v; }
  const minBundles = Number(opt('min-bundles', 20));
  const A = aggregate({ lines, recall, logs, verify, th, minBundles });
  console.log(markdown(A, th, minBundles));
  if (opt('sample')) { const s = sample(A.rowsList, Number(opt('sample'))); const f = opt('sample-out', 'nsobs-sample.jsonl'); fs.writeFileSync(f, s.map((x) => JSON.stringify(x)).join('\n') + '\n'); console.log(`\nverify 표본 ${s.length}행 → ${f}`); }
  if (opt('json')) { const { rowsList, ...rest } = A; fs.writeFileSync(opt('json'), JSON.stringify(rest, null, 1)); }
}
