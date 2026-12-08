// firstreport.mjs — report JSON compared field by field with the time fields masked, and the same-save first-report check:
// two folders of bodies the fake bridge kept (test/fake-bridge.mjs --bodies), A from the commit before a stage and B from the
// dual-render commit; per member A.report must equal B.report_old and B.report may differ from B.report_old only inside G.
// twice: one build launched twice on the same save copy (no report_old): per member A.report must equal B.report.
import fs from 'node:fs';
import path from 'node:path';

// The time fields: a key whose value is a time or a length that moves between two runs of the same moment, and the time
// words in any text (AIExpCore.Ago / Dur, AIClockWords.Rel, clock times, ISO times, "약 N초").
export const MASK_KEYS = ['ago_s', 'read_ago_s', 'for_s', 'ago_min', 'for_min', 'left_s', 'eta_s', 'secs_ago', 'seen_unix', 'SeenUnix', 'reportChars', 'report_chars', 'clock', 't', 'at', 'unix'];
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
export const inPaths = (p, list) => list.some((g) => p === g || p.startsWith(`${g}.`) || p.startsWith(`${g}[`));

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
export function diffReports(a, b, { g = [], mask = true, maskPaths = [], gList = {} } = {}) {
  const A = flatten(a || {}), B = flatten(b || {});
  const norm = (p, v) => (v === undefined ? undefined : inPaths(p, maskPaths) ? '<t>' : !mask ? v : MASK_KEYS.includes(lastKey(p)) ? '<t>' : maskText(v));
  const diffs = [];
  for (const p of [...new Set([...A.keys(), ...B.keys()])].sort()) {
    const x = norm(p, A.get(p)), y = norm(p, B.get(p));
    if (x !== y) diffs.push({ path: p, a: A.get(p), b: B.get(p) });
  }
  diffs.push(...gListRest(a, b, gList));   // a list field of G: its other lines (outside G)
  return { same: diffs.length === 0, diffs, outsideG: diffs.map((d) => d.path).filter((p) => !inPaths(p, g) || /\(rest\)$/.test(p)) };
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
  if (!byKey && maskText(sa) !== maskText(sb)) return false;
  const ra = sa.match(REL_RE) || [], rb = sb.match(REL_RE) || [];
  if (ra.length || rb.length) {
    if (ra.length !== rb.length) return false;
    const ta = sa.replace(REL_RE, '<rel>'), tb = sb.replace(REL_RE, '<rel>');
    if (!byKey && maskText(ta) !== maskText(tb)) return false;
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
export function compareFirst(dirA, dirB, { g = [], maskPaths = [], twice = false, nth = 1, gList = {} } = {}) {
  const A = firstBodies(dirA, nth), B = firstBodies(dirB, nth), members = [];
  for (const m of [...new Set([...A.keys(), ...B.keys()])].sort()) {
    const a = A.get(m), b = B.get(m);
    if (!a || !b) { members.push({ member: m, ok: false, why: !a ? 'no body in A' : 'no body in B' }); continue; }
    if (twice) {
      const masked = diffReports(a.report, b.report, { maskPaths }), raw = diffReports(a.report, b.report, { mask: false });
      const other = [...new Set([...Object.keys(a), ...Object.keys(b)])].filter((k) => k !== 'report' && JSON.stringify(a[k]) !== JSON.stringify(b[k]));
      members.push({ member: m, ok: masked.same, a_vs_b: masked.diffs, raw_diff_paths: raw.diffs.map((d) => d.path), body_other_diff_keys: other });
      continue;
    }
    if (!b.report_old) { members.push({ member: m, ok: false, why: 'B has no report_old (reportdual.on? one build twice: --twice)' }); continue; }
    const old = diffReports(a.report, b.report_old, { maskPaths });
    const dual = diffReports(b.report, b.report_old, { g, mask: false, maskPaths: [...maskPaths, ...(b.same_moment_false || [])], gList });
    const outside = dual.diffs.filter((d) => dual.outsideG.includes(d.path)), clock = clockOnly(outside);
    members.push({ member: m, ok: old.same && (outside.length === 0 || clock), a_vs_b_old: old.diffs, b_vs_b_old_outside_g: dual.outsideG, b_vs_b_old_clock: clock, b_vs_b_old_in_g: dual.diffs.map((d) => d.path).filter((p) => inPaths(p, g)) });
  }
  return { ok: members.length > 0 && members.every((x) => x.ok), mode: twice ? 'twice' : 'dual', nth, members };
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
