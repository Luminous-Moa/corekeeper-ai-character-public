// firstreport.mjs — report JSON compared field by field with the time fields masked, and the same-save first-report check:
// two folders of bodies the fake bridge kept (test/fake-bridge.mjs --bodies), A from the commit before a stage and B from the
// dual-render commit; per member A.report must equal B.report_old and B.report may differ from B.report_old only inside G.
// twice: one build launched twice on the same save copy (no report_old): per member A.report must equal B.report.
import fs from 'node:fs';
import path from 'node:path';
import { classifyExecEvent, normalizeEvent8c, normalizeEvent7b } from './facts.mjs';

// The time fields: a key whose value is a time or a length that moves between two runs of the same moment, and the time
// words in approved report text fields (AIExpCore.Ago / Dur, AIClockWords.Rel, clock times, ISO times, "약 N초").
export const MASK_KEYS = ['ago_s', 'last_ago_s', 'read_ago_s', 'for_s', 'ago_min', 'for_min', 'left_s', 'eta_s', 'secs_ago', 'seen_unix', 'SeenUnix', 'reportChars', 'report_chars', 'clock', 't', 'unix'];
export const TIME_TEXT_PATHS = [
  'goal.dur', 'goal.when', 'last_ended.when',
  'experience.running', 'experience.recent', 'experience.now', 'experience.by_goal',
  'team.base', 'team.shared', 'team.members', 'chests',
  'smelt_stations', 'smelt_alert', 'smelt_overlap', 'smelt_deferred',
  'recent_fights', 'recent_downs', 'hp_note', 'hunger_note', 'cook.pots',
  'plan.paused',
  'execution_observation', 'expedition_observation', 'life_observation', 'maintenance_observation',
  'state.work.goal_now.running', 'state.work.plan.paused',
  'state.work.expedition', 'state.work.maintenance', 'state.work.execution',
  'state.body.hp_note', 'state.body.hunger_note',
  'state.world.team.base', 'state.world.team.shared', 'state.world.team.members',
  'state.world.chests', 'state.world.smelt_stations', 'state.world.smelt_deferred', 'state.world.cook.pots',
  'timeline[].ago_s', 'timeline[].last_ago_s', 'timeline[].when',
  'recent.chat[].ago_s', 'recent.fights[].ago_s', 'recent.downs[].ago_s', 'recent.ended[].ago_s',
  'recent.fights[].text', 'recent.downs[].text',
  'recent.experience.recent', 'recent.experience.by_goal', 'recent.experience.now', 'recent.experience.running',
];
// Timeline kinds whose .text is renderer-generated text containing relative timestamps.
const TIMELINE_TIME_TEXT_KINDS = new Set([
  'fight', 'down', 'smelt_alert', 'smelt_overlap',
  'execution_observation', 'life_observation', 'maintenance_result', 'goal_observation',
]);
// Fields that mix renderer-appended relative timestamps (" · 방금" / " · 3분 전" or "첫 기록 방금") with free-form why text:
// in strictTime mode only mask those renderer timestamp segments, never free-form text like "5초 기다려".
const RENDERER_WHY_TIME_PATHS = ['why_ended', 'plan.stopped.why', 'state.work.plan.stopped.why', 'state.work.plan.held_why'];
const REL_WORDS = '(?:방금|\\d+(?:\\.\\d+)?(?:초|분|시간) 전|어제 \\d{1,2}:\\d{2}|\\d{1,2}\\/\\d{1,2} \\d{1,2}:\\d{2})';
const RENDERER_REL_TIME_RE = new RegExp(` · ${REL_WORDS}(?= —| ·|"$)`, 'g');
const RENDERER_FIRST_REC_RE = new RegExp(`첫 기록 ${REL_WORDS}(?=\\))`, 'g');
const maskRendererWhyTime = (v) => String(v)
  .replace(RENDERER_REL_TIME_RE, ' · <t>')
  .replace(RENDERER_FIRST_REC_RE, '첫 기록 <t>');
const NEVER_MASK_TEXT_PATHS = [
  'chat', 'host_order.text', 'host_orders_open', 'plan.stopped.at', 'plan.now', 'plan.next', 'plan.stopped.left', 'lost_on_down',
  'recent.chat[].text', 'timeline[].effects', 'timeline[].why', 'timeline[].what', 'timeline[].basis', 'timeline[].where', 'timeline[].reason',
  'state.work.host_orders[].text', 'state.work.host_orders[].note',
  'state.work.plan.now', 'state.work.plan.next', 'state.work.plan.stopped.at', 'state.work.plan.stopped.left', 'state.body.lost_on_down',
];
const isNumJson = (v) => typeof v === 'string' && /^-?\d+(?:\.\d+)?$/.test(v);
const TIME_RE = [
  /\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z?/g,
  /(?:어제|오늘) \d{1,2}:\d{2}/g, /\d{1,2}\/\d{1,2}(?:\([일월화수목금토]\))? \d{1,2}:\d{2}/g, /\d{1,2}:\d{2}(?::\d{2})?/g,
  /방금/g, /약 \d+(?:\.\d+)?초/g, /\d+(?:\.\d+)?(?:초|분|시간)(?: 전|째)?/g,
];
export const maskText = (s) => TIME_RE.reduce((t, re) => t.replace(re, '<t>'), String(s));

// leaves: path -> the value as JSON (arrays by index: "chests[2]")
export function flatten(o, p = '', out = new Map()) {
  if (Array.isArray(o)) { if (!o.length) out.set(p, '[]'); o.forEach((v, i) => flatten(v, `${p}[${i}]`, out)); }
  else if (o && typeof o === 'object') { const ks = Object.keys(o); if (!ks.length) out.set(p, '{}'); for (const k of ks) flatten(o[k], p ? `${p}.${k}` : k, out); }
  else out.set(p, JSON.stringify(o));
  return out;
}
const lastKey = (p) => p.replace(/\[\d+\]$/, '').split('.').pop();
const normArrayIndex = (p) => String(p).replace(/\[\d+\]/g, '[]');
export const inPaths = (p, list) => {
  const np = normArrayIndex(p);
  return list.some((g) => (
    p === g || p.startsWith(`${g}.`) || p.startsWith(`${g}[`)
    || (g.includes('[]') && (np === g || np.startsWith(`${g}.`) || np.startsWith(`${g}[`)))
  ));
};

// a, b: reports. g: the stage's field paths (G). mask: the time fields and words masked — only between two runs (A.report
// and B.report_old); two renders of one moment compare byte for byte (mask false). maskPaths: fields masked either way
// (a scene's same_moment_false fields). Returns {same, diffs [{path, a, b}], outsideG [paths]}.
// gList: {field: RegExp} — a G field that is a list of lines: the lines whose head the RegExp matches are the stage's
// (left out on both sides); the rest must be the same lines in the same order, else one difference `field(rest)` outside G.
export function gListRest(a, b, gList = {}) {
  const out = [];
  for (const [field, re] of Object.entries(gList)) {
    const rest = (o) => (Array.isArray(o?.[field]) ? o[field] : []).filter((x) => !re.test(String(x)));
    const ra = rest(a), rb = rest(b);
    if (JSON.stringify(ra) !== JSON.stringify(rb)) out.push({ path: `${field}(rest)`, a: JSON.stringify(ra), b: JSON.stringify(rb) });
  }
  return out;
}
// --g-list events=<regex>,…: {events: RegExp}
export const parseGList = (items = []) => Object.fromEntries(items.map((x) => { const i = x.indexOf('='); return [x.slice(0, i), new RegExp(x.slice(i + 1))]; }));
export function diffReports(a, b, { g = [], mask = true, maskPaths = [], gList = {}, strictTime = false } = {}) {
  const A = flatten(a || {}), B = flatten(b || {});
  const isTimeKeyVal = (v) => isNumJson(v) || (typeof v === 'string' && maskText(v) !== v);
  const timelineTextKind = (rep, p) => {
    const m = /^timeline\[(\d+)\]\.text$/.exec(p);
    if (!m) return null;
    const item = Array.isArray(rep?.timeline) ? rep.timeline[Number(m[1])] : null;
    return item && typeof item === 'object' ? String(item.kind || '') : '';
  };
  const norm = (rep, p, v) => {
    if (v === undefined) return undefined;
    if (inPaths(p, maskPaths)) return '<t>';
    if (!mask) return v;
    if (MASK_KEYS.includes(lastKey(p)) && isTimeKeyVal(v)) return '<t>';
    const tlKind = timelineTextKind(rep, p);
    if (tlKind !== null) {
      return TIMELINE_TIME_TEXT_KINDS.has(tlKind) ? maskText(v) : v;
    }
    if (strictTime) {
      if (inPaths(p, RENDERER_WHY_TIME_PATHS)) return maskRendererWhyTime(v);
      return inPaths(p, TIME_TEXT_PATHS) ? maskText(v) : v;
    }
    return inPaths(p, NEVER_MASK_TEXT_PATHS) ? v : maskText(v);
  };
  const diffs = [];
  for (const p of [...new Set([...A.keys(), ...B.keys()])].sort()) {
    const x = norm(a, p, A.get(p)), y = norm(b, p, B.get(p));
    if (x !== y) diffs.push({ path: p, a: A.get(p), b: B.get(p) });
  }
  diffs.push(...gListRest(a, b, gList));   // a list field of G: its other lines (outside G)
  return { same: diffs.length === 0, diffs, outsideG: diffs.map((d) => d.path).filter((p) => !inPaths(p, g) || /\(rest\)$/.test(p)) };
}

// Stage 8b narrowed byte comparison (H7): instead of ignoring whole subtrees like events/chat/plan, transform the pre-8b
// report by ONLY dropping approved blocked 실행 관측 lines and stripping the #11 [현재 목표 ...] header from whitelisted
// 실행 관측 lines, then compare the entire report byte-for-byte with g = [].
export function expectedEvents8b(events) {
  if (!Array.isArray(events)) return events;
  const out = [];
  for (const line of events) {
    const c = classifyExecEvent(line);
    if (c.kind === 'blocked') continue;
    if (c.kind === 'allowed_with_head') out.push(`실행 관측(${c.body})`);
    else out.push(line);
  }
  return out;
}
export function expectedReport8b(oldReport) {
  if (!oldReport || typeof oldReport !== 'object') return oldReport;
  const copy = structuredClone(oldReport);
  if (Array.isArray(copy.events)) copy.events = expectedEvents8b(copy.events);
  return copy;
}
export function diffReport8b(oldReport, newReport, { mask = false, maskPaths = [] } = {}) {
  const expected = expectedReport8b(oldReport);
  return diffReports(expected, newReport, { g: [], mask, maskPaths, gList: {}, strictTime: true });
}

// Stage 8c narrowed byte comparison: apply only the 11 approved event transforms (7 removed internal prefixes + F1-F4)
// to old report events, then compare the full report 1:1 byte-for-byte with g = [].
export function expectedEvents8c(events) {
  if (!Array.isArray(events)) return events;
  return events.map((line) => normalizeEvent8c(line));
}
export function expectedReport8c(oldReport) {
  if (!oldReport || typeof oldReport !== 'object') return oldReport;
  const copy = structuredClone(oldReport);
  if (Array.isArray(copy.events)) copy.events = expectedEvents8c(copy.events);
  return copy;
}
export function diffReport8c(oldReport, newReport, { mask = false, maskPaths = [] } = {}) {
  const expected = expectedReport8c(oldReport);
  return diffReports(expected, newReport, { g: [], mask, maskPaths, gList: {}, strictTime: true });
}

// Narrowed byte comparison for approved 7b event fragment removals: compares expected events 1:1 with g = [].
export function expectedEvents7b(events) {
  if (!Array.isArray(events)) return events;
  return events.map((line) => normalizeEvent7b(line));
}
export function expectedReport7b(oldReport) {
  if (!oldReport || typeof oldReport !== 'object') return oldReport;
  const copy = structuredClone(oldReport);
  if (Array.isArray(copy.events)) copy.events = expectedEvents7b(copy.events);
  return copy;
}
export function diffReport7b(oldReport, newReport, { mask = false, maskPaths = [] } = {}) {
  const expected = expectedReport7b(oldReport);
  return diffReports(expected, newReport, { g: [], mask, maskPaths, gList: {}, strictTime: true });
}

// Recursively checks JSON object key order on shared object paths (and array elements by index).
export function diffKeyOrder(a, b, p = '', out = []) {
  if (Array.isArray(a) && Array.isArray(b)) {
    const n = Math.min(a.length, b.length);
    for (let i = 0; i < n; i++) diffKeyOrder(a[i], b[i], `${p}[${i}]`, out);
    return out;
  }
  if (a && b && typeof a === 'object' && typeof b === 'object' && !Array.isArray(a) && !Array.isArray(b)) {
    const ka = Object.keys(a), kb = Object.keys(b);
    const keyPath = p ? `${p}.$keys` : '$keys';
    if (ka.length !== kb.length || ka.some((k, i) => k !== kb[i])) {
      out.push({ path: keyPath, a: JSON.stringify(ka), b: JSON.stringify(kb) });
    }
    for (const k of ka) {
      if (Object.prototype.hasOwnProperty.call(b, k)) {
        diffKeyOrder(a[k], b[k], p ? `${p}.${k}` : k, out);
      }
    }
  }
  return out;
}

// 1:1 byte-level report comparison for stage 9a (checks key order recursively; masks only approved time fields in strictTime mode).
export function diffReport9a(oldReport, newReport, { mask = false, maskPaths = [] } = {}) {
  const base = diffReports(oldReport, newReport, { g: [], mask, maskPaths, gList: {}, strictTime: true });
  const keyDiffs = diffKeyOrder(oldReport, newReport);
  if (keyDiffs.length === 0) return base;
  const diffs = [...base.diffs, ...keyDiffs];
  return { same: false, diffs, outsideG: diffs.map((d) => d.path) };
}

// ---------------------------------------------------------------- stage 9b raw wire
// Two bodies of one report as the game sent them (the fake bridge keeps the bytes it read), compared as bytes: no parse and
// re-serialize, no line end, order or time handling. The report member must be the same bytes. The body must be the same bytes
// once the base body loses the members at STAGE9B_WIRE_DROPS (each with the comma before it; the spaces around are kept).
// A path is keys joined by '.', '[*]' for every element of an array, and a key ending in '*' for every key with that start.
// The 13 side members no bridge reader takes, no longer sent (vitals_facts v1 and stock v2 keep their versions).
export const STAGE9B_WIRE_DROPS = [
  'vitals_facts.hp.has_regen_cd', 'vitals_facts.hp.regen_delay_s', 'vitals_facts.hp.regen_pct_5s', 'vitals_facts.hp.steady_regen',
  'vitals_facts.hp.still_s', 'vitals_facts.hp.heal_foods',
  'vitals_facts.fights_more', 'vitals_facts.downs_more',
  'vitals_facts.losses[*].grave.recover_downs', 'vitals_facts.losses[*].ground_left', 'vitals_facts.losses[*].ground_near',
  'vitals_facts.open_requests[*].asked_unix',
  'stock.scopes.base:*.read_ago_s',
];

const UTF8 = new TextDecoder('utf-8', { fatal: true, ignoreBOM: true });
export const decodeWire = (buf) => UTF8.decode(buf);

// The JSON text scanned with every value's span: {kind, start, end, members: [{key, keyStart, comma, value}], items}. comma: the
// index of the comma before a member, -1 for the first. Throws on a JSON error or a key twice in one object.
export function scanJson(text) {
  let i = 0;
  const ws = () => { while (i < text.length && (text[i] === ' ' || text[i] === '\t' || text[i] === '\n' || text[i] === '\r')) i++; };
  const fail = (why) => { throw new Error(`${why} at ${i}`); };
  const str = () => {
    const s = i; i++;
    while (i < text.length && text[i] !== '"') {
      const c = text.charCodeAt(i);
      if (c < 0x20) fail('control character in a string');
      if (text[i] === '\\') {
        const e = text[i + 1];
        if (e === 'u') { if (!/^[0-9a-fA-F]{4}$/.test(text.slice(i + 2, i + 6))) fail('bad \\u escape'); i += 6; continue; }
        if (e === undefined || !'"\\/bfnrt'.includes(e)) fail('bad escape');
        i += 2; continue;
      }
      i++;
    }
    if (i >= text.length) fail('unterminated string');
    i++;
    return { kind: 'string', start: s, end: i };
  };
  const value = () => {
    ws();
    const s = i, c = text[i];
    if (c === '{') {
      i++; const members = [], keys = new Set(); ws();
      if (text[i] === '}') { i++; return { kind: 'object', start: s, end: i, members }; }
      let comma = -1;
      for (;;) {
        ws(); if (text[i] !== '"') fail('expected a key');
        const k = str(), key = JSON.parse(text.slice(k.start, k.end));
        if (keys.has(key)) fail(`duplicate key ${JSON.stringify(key)}`);
        keys.add(key); ws();
        if (text[i] !== ':') fail('expected :'); i++;
        members.push({ key, keyStart: k.start, comma, value: value() }); ws();
        if (text[i] === ',') { comma = i; i++; continue; }
        if (text[i] === '}') { i++; return { kind: 'object', start: s, end: i, members }; }
        fail('expected , or }');
      }
    }
    if (c === '[') {
      i++; const items = []; ws();
      if (text[i] === ']') { i++; return { kind: 'array', start: s, end: i, items }; }
      for (;;) {
        items.push(value()); ws();
        if (text[i] === ',') { i++; continue; }
        if (text[i] === ']') { i++; return { kind: 'array', start: s, end: i, items }; }
        fail('expected , or ]');
      }
    }
    if (c === '"') return str();
    const m = /^(?:-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?|true|false|null)/.exec(text.slice(i, i + 400));
    if (!m) fail('expected a value');
    i += m[0].length;
    return { kind: 'scalar', start: s, end: i };
  };
  const root = value(); ws();
  if (i !== text.length) fail('text after the value');
  return root;
}

const pathParts = (p) => p.replace(/\[\*\]/g, '.[*]').split('.').filter(Boolean);
const keyMatches = (part, key) => (part.endsWith('*') ? key.startsWith(part.slice(0, -1)) : part === key);
// The spans of the members a path names in a scanned text: [{path, from (the comma), to (the value's end)}]; a named member
// without a comma before it is an error (it is never cut).
function dropSpans(root, pattern) {
  const out = [], errors = [];
  const walk = (node, parts, at) => {
    if (!parts.length || !node) return;
    const [head, ...rest] = parts;
    if (head === '[*]') { if (node.kind === 'array') node.items.forEach((x, k) => walk(x, rest, `${at}[${k}]`)); return; }
    if (node.kind !== 'object') return;
    for (const m of node.members) {
      if (!keyMatches(head, m.key)) continue;
      const here = at ? `${at}.${m.key}` : m.key;
      if (rest.length) { walk(m.value, rest, here); continue; }
      if (m.comma < 0) errors.push(`${here}: no comma before the member`);
      else out.push({ path: here, from: m.comma, to: m.value.end });
    }
  };
  walk(root, pathParts(pattern), '');
  return { out, errors };
}
const memberOf = (root, key) => (root?.kind === 'object' ? root.members.find((m) => m.key === key) : null);
const firstAt = (a, b) => { let k = 0; while (k < a.length && k < b.length && a[k] === b[k]) k++; return k === a.length && k === b.length ? -1 : k; };
const textNear = (s, k) => s.slice(Math.max(0, k - 80), k + 120);
// base, cand: the two bodies' bytes (Buffer) or text. Returns {ok, report_same, body_same, dropped, first_diff, error}.
export function compareWire(base, cand, { drops = STAGE9B_WIRE_DROPS } = {}) {
  let a, b, ra, rb;
  try { a = typeof base === 'string' ? base : decodeWire(base); } catch (e) { return { ok: false, error: `base: not UTF-8 (${e.message})` }; }
  try { b = typeof cand === 'string' ? cand : decodeWire(cand); } catch (e) { return { ok: false, error: `candidate: not UTF-8 (${e.message})` }; }
  try { ra = scanJson(a); } catch (e) { return { ok: false, error: `base: ${e.message}` }; }
  try { rb = scanJson(b); } catch (e) { return { ok: false, error: `candidate: ${e.message}` }; }
  const repA = memberOf(ra, 'report'), repB = memberOf(rb, 'report');
  if (!repA || !repB) return { ok: false, error: !repA ? 'base: no report' : 'candidate: no report' };
  const sa = a.slice(repA.value.start, repA.value.end), sb = b.slice(repB.value.start, repB.value.end);
  const reportAt = firstAt(sa, sb);
  const spans = [], errors = [];
  for (const p of drops) { const d = dropSpans(ra, p); spans.push(...d.out); errors.push(...d.errors); }
  if (errors.length) return { ok: false, error: errors.join('; ') };
  spans.sort((x, y) => x.from - y.from);
  let cut = '', from = 0;
  for (const s of spans) { if (s.from < from) continue; cut += a.slice(from, s.from); from = s.to; }
  cut += a.slice(from);
  const bodyAt = firstAt(cut, b);
  const first_diff = reportAt >= 0 ? { part: 'report', at: reportAt, base: textNear(sa, reportAt), candidate: textNear(sb, reportAt) }
    : bodyAt >= 0 ? { part: 'body', at: bodyAt, base: textNear(cut, bodyAt), candidate: textNear(b, bodyAt) } : null;
  return { ok: reportAt < 0 && bodyAt < 0, report_same: reportAt < 0, body_same: bodyAt < 0, dropped: spans.map((s) => s.path), first_diff };
}

// The bodies of a folder by the report they carry: Map `${world}|${member}|${report_id}#${k}` (k: the k-th body of that report,
// by the fake bridge's counter) -> {file, buf}. A body that is not JSON is listed in bad.
export function wireBodies(dir) {
  const by = new Map(), bad = [], seq = [];
  for (const f of fs.readdirSync(dir).filter((x) => x.endsWith('.json'))) {
    const m = f.match(/^(.+)-r([^-]+)-(\d+)\.json$/); if (!m) continue;
    const buf = fs.readFileSync(path.join(dir, f));
    let body; try { body = JSON.parse(decodeWire(buf)); } catch (e) { bad.push({ file: f, why: e.message }); continue; }
    seq.push({ n: +m[3], file: f, buf, id: `${body.world}|${body.member}|${body.report_id}` });
  }
  seq.sort((x, y) => x.n - y.n);
  const count = new Map();
  for (const s of seq) { const k = (count.get(s.id) || 0) + 1; count.set(s.id, k); by.set(`${s.id}#${k}`, { file: s.file, buf: s.buf }); }
  return { by, bad };
}
// Every body of A paired with the body of the same report in B and compared (compareWire). ok only when there is at least one
// pair, every body has its pair and every pair is the same. revA, revB: the commits the two folders were sent by (kept).
export function compareWireDirs(dirA, dirB, { drops = STAGE9B_WIRE_DROPS, revA = null, revB = null } = {}) {
  const A = wireBodies(dirA), B = wireBodies(dirB), rows = [];
  for (const k of [...new Set([...A.by.keys(), ...B.by.keys()])].sort()) {
    const a = A.by.get(k), b = B.by.get(k);
    if (!a || !b) { rows.push({ report: k, ok: false, why: !a ? 'no body in A' : 'no body in B', a: a?.file, b: b?.file }); continue; }
    rows.push({ report: k, a: a.file, b: b.file, ...compareWire(a.buf, b.buf, { drops }) });
  }
  const bad = [...A.bad.map((x) => ({ side: 'A', ...x })), ...B.bad.map((x) => ({ side: 'B', ...x }))];
  const pairs = rows.filter((r) => r.a && r.b).length;
  return { ok: pairs > 0 && !bad.length && rows.every((r) => r.ok), stage: '9b', rev_a: revA, rev_b: revB, drops, pairs, differ: rows.filter((r) => !r.ok).length, bad, rows,
    ...(pairs === 0 ? { why: 'no pair compared' } : {}) };
}

// The nth body (1: the first) of each member in a folder of bodies (<member>-r<id>-<n>.json, by n)
export function firstBodies(dir, nth = 1) {
  const by = new Map();
  for (const f of fs.readdirSync(dir).filter((x) => x.endsWith('.json'))) {
    const m = f.match(/^(.+)-r([^-]+)-(\d+)\.json$/); if (!m) continue;
    if (!by.has(m[1])) by.set(m[1], []);
    by.get(m[1]).push({ n: +m[3], file: path.join(dir, f) });
  }
  const out = new Map();
  for (const [k, v] of by) { v.sort((a, b) => a.n - b.n); if (v[nth - 1]) out.set(k, JSON.parse(fs.readFileSync(v[nth - 1].file, 'utf8'))); }
  return out;
}

// Two drawings of one moment that differ only where a clock is read: every differing leaf matches once time keys or words
// are masked, corresponding relative time tokens stay within 5 seconds across boundaries, and other numbers stay within 1.
const nums = (s) => (String(s).match(/\d+(?:\.\d+)?/g) || []).map(Number);
const near = (x, y) => x.length === y.length && x.every((v, i) => Math.abs(v - y[i]) <= 1);
const REL_RE = /방금|\d+(?:\.\d+)?(?:초|분)(?: 전|째)?/g;
const relSpan = (tok) => {
  if (tok === '방금') return [0, 60];
  const m = tok.match(/^(\d+(?:\.\d+)?)(초|분)/);
  if (!m) return null;
  const n = +m[1];
  return m[2] === '초' ? [n - 0.5, n + 0.5] : [Math.max(30, n * 60 - 30), n * 60 + 30];
};
const spanGap = (x, y) => Math.max(0, Math.max(x[0], y[0]) - Math.min(x[1], y[1]));
const clockLeaf = ({ path: p, a, b }) => {
  if (a === undefined || b === undefined) return false;
  const sa = String(a), sb = String(b), byKey = MASK_KEYS.includes(lastKey(p));
  if (byKey) {
    return isNumJson(sa) && isNumJson(sb) && Math.abs(+sa - +sb) <= 1;
  }
  if (!inPaths(p, TIME_TEXT_PATHS) && !inPaths(p, RENDERER_WHY_TIME_PATHS)) return false;
  if (maskText(sa) !== maskText(sb)) return false;
  const ra = sa.match(REL_RE) || [], rb = sb.match(REL_RE) || [];
  if (ra.length || rb.length) {
    if (ra.length !== rb.length) return false;
    const ta = sa.replace(REL_RE, '<rel>'), tb = sb.replace(REL_RE, '<rel>');
    if (maskText(ta) !== maskText(tb)) return false;
    if (!ra.every((t, i) => spanGap(relSpan(t), relSpan(rb[i])) <= 5)) return false;
    return near(nums(ta), nums(tb));
  }
  return near(nums(sa), nums(sb));
};
export function clockOnly(diffs) {
  return diffs.length > 0 && diffs.every(clockLeaf);
}

// A: bodies of the commit before the stage, B: of the dual-render commit (reportdual.on). Per member: A.report vs B.report_old
// (equal but the time fields), B.report vs B.report_old (differ only in G). twice: A and B of one build — A.report vs
// B.report (equal but the time fields); with the differences unmasked and the body fields beside report that differ, listed.
// stage 9b: the 9a comparison (approved time fields masked, key order kept) — between two runs; the byte gates are compareWire
// and rebuild.mjs build9b.
export function compareFirst(dirA, dirB, { g = [], maskPaths = [], twice = false, nth = 1, gList = {}, stage = null, stage8b = false, stage8c = false, stage7b = false, stage9a = false, stage9b = false } = {}) {
  const normStage = stage != null ? String(stage).trim() : null;
  const is8b = stage8b || normStage === '8b';
  const is8c = stage8c || normStage === '8c';
  const is7b = stage7b || normStage === '7b';
  const is9b = stage9b || normStage === '9b';
  const is9a = stage9a || normStage === '9a' || is9b;
  const A = firstBodies(dirA, nth), B = firstBodies(dirB, nth), members = [];
  const narrowed = is8b || is8c || is7b || is9a;
  const diffNarrow = (o, n, opts) => (is9a ? diffReport9a(o, n, opts) : is7b ? diffReport7b(o, n, opts) : is8c ? diffReport8c(o, n, opts) : diffReport8b(o, n, opts));
  const isPlainObj = (v) => !!v && typeof v === 'object' && !Array.isArray(v);
  for (const m of [...new Set([...A.keys(), ...B.keys()])].sort()) {
    const a = A.get(m), b = B.get(m);
    if (!a || !b) { members.push({ member: m, ok: false, why: !a ? 'no body in A' : 'no body in B' }); continue; }
    if (!isPlainObj(a.report) || !isPlainObj(b.report)) {
      members.push({ member: m, ok: false, why: !isPlainObj(a.report) ? 'A body has no report object' : 'B body has no report object' });
      continue;
    }
    if (twice) {
      const masked = diffReports(a.report, b.report, { maskPaths }), raw = diffReports(a.report, b.report, { mask: false });
      const other = [...new Set([...Object.keys(a), ...Object.keys(b)])].filter((k) => k !== 'report' && JSON.stringify(a[k]) !== JSON.stringify(b[k]));
      members.push({ member: m, ok: masked.same, a_vs_b: masked.diffs, raw_diff_paths: raw.diffs.map((d) => d.path), body_other_diff_keys: other });
      continue;
    }
    if (narrowed && b.report_old === undefined) {
      const d8 = diffNarrow(a.report, b.report, { mask: true, maskPaths });
      members.push({ member: m, ok: d8.same, a_expected_vs_b: d8.diffs, b_vs_expected_outside_g: d8.outsideG, b_vs_b_old_outside_g: d8.outsideG, b_vs_b_old_clock: false, b_vs_b_old_in_g: [] });
      continue;
    }
    if (!isPlainObj(b.report_old)) { members.push({ member: m, ok: false, why: b.report_old === undefined ? 'B has no report_old (reportdual.on? one build twice: --twice)' : 'B report_old is not an object' }); continue; }
    const old = is9a
      ? diffNarrow(a.report, b.report_old, { mask: true, maskPaths })
      : diffReports(a.report, b.report_old, { maskPaths, strictTime: narrowed });
    const dualMaskPaths = [...maskPaths, ...(b.same_moment_false || [])];
    const dual = narrowed
      ? diffNarrow(b.report_old, b.report, { mask: false, maskPaths: dualMaskPaths })
      : diffReports(b.report, b.report_old, { g, mask: false, maskPaths: dualMaskPaths, gList });
    const outside = dual.diffs.filter((d) => dual.outsideG.includes(d.path)), clock = narrowed ? false : clockOnly(outside);
    members.push({ member: m, ok: old.same && (outside.length === 0 || clock), a_vs_b_old: old.diffs, b_vs_b_old_outside_g: dual.outsideG, b_vs_b_old_clock: clock, b_vs_b_old_in_g: narrowed ? [] : dual.diffs.map((d) => d.path).filter((p) => inPaths(p, g)) });
  }
  const tag = is9b ? '9b' : is9a ? '9a' : is7b ? '7b' : is8c ? '8c' : '8b';
  const mode = twice ? 'twice' : narrowed ? (members.some((x) => 'a_expected_vs_b' in x) ? `stage${tag}` : `dual-${tag}`) : 'dual';
  return { ok: members.length > 0 && members.every((x) => x.ok), mode, nth, members };
}

export const GUIDE = `같은 세이브 첫 보고 맞대기 (LLM 없음, 설계 3-3 ⑤)
1. 같은 월드 사본과 AIPlayers 사본(기억·deaths.log·lasting 포함)을 두 벌 만든다(A, B).
2. 단계 앞 판(A)을 깔고 사본 A로 띄운다. 브리지 대신 node Tools/ai-bridge/test/fake-bridge.mjs --bodies <A 폴더>.
3. 겹 렌더 판(B, AIPlayers/reportdual.on)을 깔고 사본 B로 띄운다. fake-bridge --bodies <B 폴더>.
   hold 시점(두 판 모두): 월드에 들어오자마자 모든 멤버를 hold한다. 그 뒤 멤버마다 hold off 바로 뒤에 목표·명령을 건다
   (다음 멤버는 그동안 hold). hold 전후로 몸이 걷거나 싸우면 시각 가림 뒤에도 자리·상태가 갈려 맞대기가 서지 않는다.
4. node Tools/prompt-compare/cli.mjs first --a <A 폴더> --b <B 폴더> --g <칸,칸> [--out first.json]
   멤버마다 A.report = B.report_old(시각 칸 가림), B.report와 B.report_old는 G 밖에서 같아야 한다.
   한 판을 두 번 띄운 맞대기(겹 렌더 판이 아직 없음, 단계 0 연기): first --twice --a <A> --b <B> — A.report = B.report(시각 칸 가림).
5. 이 절차로도 남는 게임 흔들림 칸(execution_observation 새로 보이는 움직이는 물체, expedition_observation 관측 대상 수·거리,
   team.members[].where 다른 멤버 거리, team.base[] 동물 수, experience.recent 꼬리 한 줄)은 G 밖 차이(--twice는 a_vs_b)로 나와 ok가
   거짓이 된다. 다른 칸이 이 칸들뿐이면 사람이 값을 보고 게임 흔들림인지 정한다.`;
