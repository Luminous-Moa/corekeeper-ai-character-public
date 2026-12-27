// rereads.mjs — the re-reading measures (design 4-2) from rereads.json: (c) the bridge's re-readings R1~R28, M1~M7, W1~W6,
// (d) the C# re-readings of its own text (20 rows), (e) the state written while the report is drawn (26 rows by place).
// An item is present in a tree while any of its anchors is still in its file. Counted: items, and (c) also the report fields
// they read (cells). New re-readings: the lines a stage's diff added with a regex / string-search call (bridge .mjs) or a
// string-search call (C#); a person sorts each into the list or out of it (classified.json {"file:line text": "reread"|"not: why"}).
// Coarse counts beside: (c') regex-like calls per bridge file, (d') C# lines with a string search and a Korean letter.
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
export const LIST = path.join(HERE, 'rereads.json');
export const RE_BRIDGE = /\.(match|matchAll|test|search|replace|replaceAll|split|startsWith|endsWith|includes|indexOf|lastIndexOf)\(|new RegExp\(/;
export const RE_CS = /\.(Contains|StartsWith|EndsWith|IndexOf|LastIndexOf|Split|IsMatch)\(|\bRegex\./;
const HANGUL = /[가-힣]/;
export const loadList = (file = LIST) => JSON.parse(fs.readFileSync(file, 'utf8'));
// the list of a commit (each side counted by its own rereads.json — the anchors move with the code); a commit
// without one: the list here
export function listAt({ repo, rev }) {
  try { return JSON.parse(execFileSync('git', ['-C', repo, 'show', `${rev}:Tools/prompt-compare/rereads.json`], { encoding: 'utf8', maxBuffer: 64 << 20, stdio: ['ignore', 'pipe', 'ignore'] })); } catch { return loadList(); }
}

// lists every .cs file under scripts for either a working folder or a git revision
export function listCsFiles({ root = null, repo = null, rev = null, scripts = 'Assets/AIPlayerSpike/Scripts' } = {}) {
  if (rev) {
    try {
      return execFileSync('git', ['-C', repo, 'ls-tree', '-r', '--name-only', rev, '--', scripts], { encoding: 'utf8', maxBuffer: 64 << 20, stdio: ['ignore', 'pipe', 'ignore'] })
        .split('\n').map((s) => s.trim()).filter((f) => f.endsWith('.cs'));
    } catch { return []; }
  }
  if (!root) return [];
  const start = path.join(root, scripts);
  if (!fs.existsSync(start)) return [];
  const out = [];
  const walk = (d) => {
    for (const e of fs.readdirSync(path.join(root, d), { withFileTypes: true })) {
      const r = `${d}/${e.name}`;
      if (e.isDirectory()) walk(r);
      else if (r.endsWith('.cs')) out.push(r);
    }
  };
  walk(scripts);
  return out.sort();
}

// a reader of files: a folder (the repository root or a tree) or a commit of a repository
export function readerOf({ root = null, repo = null, rev = null }) {
  const cache = new Map();
  const read = (rel) => {
    if (cache.has(rel)) return cache.get(rel);
    let t = null;
    try { t = rev ? execFileSync('git', ['-C', repo, 'show', `${rev}:${rel}`], { encoding: 'utf8', maxBuffer: 64 << 20, stdio: ['ignore', 'pipe', 'ignore'] }) : fs.readFileSync(path.join(root, rel), 'utf8'); } catch { t = null; }
    cache.set(rel, t);
    return t;
  };
  read.listCs = (scripts = 'Assets/AIPlayerSpike/Scripts') => listCsFiles({ root, repo, rev, scripts });
  return read;
}
const filesOf = (item) => item.files || (item.file ? [{ file: item.file, anchors: item.anchors || [] }] : []);

// every anchor of every present item found in its file
export function checkAnchors(read, list = loadList()) {
  const missing = [], absent = [];
  let checked = 0;
  for (const it of [...list.bridge, ...list.csharp, ...list.effects]) {
    if (it.absent) { absent.push(it.id); continue; }
    for (const f of [...filesOf(it), ...(it.call ? [it.call] : [])]) {
      const text = read(f.file);
      for (const a of f.anchors || []) { checked++; if (text == null || !text.includes(a)) missing.push({ id: it.id, file: f.file, anchor: a }); }
    }
  }
  return { checked, missing, absent };
}
const present = (read, it) => !it.absent && filesOf(it).some((f) => { const t = read(f.file); return t != null && (f.anchors || []).some((a) => t.includes(a)); });

export const STAGE8B_ABSENT_IDS = ['R15', 'R20', 'R27', 'R28', 'R29', 'M3', 'C8', 'C10', 'C23'];
export const STAGE7A_ABSENT_IDS = ['C1', 'C17', 'C19'];
export const STAGE7B_ABSENT_IDS = ['R22', 'R23'];
export const STAGE9A_ABSENT_IDS = ['C11', 'C21', 'C22'];
export const STAGE9B_ABSENT_IDS = ['C6', 'C7', 'W4'];
export const STAGE_4ZONE_ABSENT_IDS = ['R30'];
export const RECALL_ABSENT_IDS = ['R17'];
export const DEFAULT_ABSENT_IDS = [...STAGE8B_ABSENT_IDS, ...STAGE7A_ABSENT_IDS, ...STAGE7B_ABSENT_IDS, ...STAGE9A_ABSENT_IDS, ...STAGE9B_ABSENT_IDS, ...STAGE_4ZONE_ABSENT_IDS, ...RECALL_ABSENT_IDS];
const W1_CHAT_ANCHOR = "!String(c.from).includes('(나)')";
const FRONT_EVENTS_LAST_ANCHOR = 'evLines(r, 1)[0]';
const FRONT_STOP_PARSE_FORBIDDEN = [
  { id: 'R22', name: 'stopWhy', re: /\bstopWhy\b/ },
  { id: 'R22', name: 'MOVE_RE', re: /\bMOVE_RE\b/ },
  { id: 'R23', name: 'namedItems', re: /\bnamedItems\b/ },
];
const STAGE8C_CS_LEGACY_EXEMPT = new Set(['Assets/AIPlayerSpike/Scripts/AICombatSense.cs']);
export const STAGE8C_CS_FORBIDDEN = [
  { name: 'EventKind.LegacyNote', re: /\bEventKind\.LegacyNote\b/ },
  { name: 'LegacyText', re: /\bLegacyText\b/ },
  { name: 'FromLegacy', re: /\bFromLegacy\b/ },
  { name: 'AIPlanner.AddEvent(', re: /\bAIPlanner\.AddEvent\s*\(/ },
];
export const STAGE9B_CS_FORBIDDEN = [
  { id: 'C6', name: 'FarmWhyCode', re: /\bFarmWhyCode\b/ },
  { id: 'C6', name: 'farm why_code string inference', re: /\.(?:Contains|IndexOf|StartsWith)\s*\(\s*"(?:바뀌지 않음|변화 없음|범위 누름이)"/ },
  { id: 'C7', name: 'bag tail cut ("· 가방")', re: /\.(?:IndexOf|LastIndexOf|Split|Contains)\s*\(\s*"· 가방"/ },
  { id: 'C7', name: 'NumberShape regex', re: /\(\?<!\\d\)-\?\\d\+\(\?:\\\.\\d\+\)\?/ },
  { id: 'C7', name: 'coord (x,y) regex', re: /\\\(-\?\\d\+\\s\*,\\s\*-\?\\d\+\\\)/ },
  { id: 'C7', name: 'removed failure parser helper', re: /\b(?:NormalizeReason|NormalizeKey|NumberShape|TextFailureFacts)\b/ },
];
export const STAGE9B_W4_FORBIDDEN = [
  { id: 'W4', name: 'facilityPresent', re: /\bfacilityPresent\b/ },
  { id: 'W4', name: 'placePresent', re: /\bplacePresent\b/ },
  { id: 'W4', name: 'chestNoWayInReport', re: /\bchestNoWayInReport\b/ },
  { id: 'W4', name: 'peerFarmPresent', re: /\bpeerFarmPresent\b/ },
  { id: 'W4', name: 'stripPeerCarriedLines', re: /\bstripPeerCarriedLines\b/ },
  { id: 'W4', name: 'presentOne', re: /\bpresentOne\b/ },
  { id: 'W4', name: 'stripFarmTileFails', re: /\bstripFarmTileFails\b/ },
  { id: 'W4', name: 'withoutFarmSummaries', re: /\bwithoutFarmSummaries\b/ },
  { id: 'W4', name: 'shownStep', re: /\bshownStep\b/ },
  { id: 'W4', name: 'turn0ForPresent', re: /\bturn0ForPresent\b/ },
  { id: 'W4', name: 'report JSON reverse-parse in fail-recheck', re: /JSON\.parse\s*\(\s*line\s*\)|includes\s*\(\s*['"]"why['"]\s*\)/ },
];
export const ACTIVE_FLOOR = { bridge: 13, csharp: 3, effects: 55, calls: 52 };

// Audits a tree/reader: every active anchor in rereads.json must exist, every id of absentIds must be a row of the list marked
// absent with its anchors (a row taken out or made active again fails), no removed parser anchor in absentIds may be revived, the W1 chat "(나)" anchor must stay removed, memrender.mjs outWord must prioritize goal_end.by
// before falling back to legacyCancelledWord, front.mjs must not revive evLines(r, 1)[0], and Scripts/**/*.cs
// (except AICombatSense.cs) must not revive legacy event adapter tokens or unqualified AddEvent(.
export function audit(target, { list = loadList(), absentIds = DEFAULT_ABSENT_IDS } = {}) {
  const read = typeof target === 'function' ? target : typeof target === 'string' ? readerOf({ root: target }) : readerOf(target || {});
  const anchors = checkAnchors(read, list);
  const byId = new Map([...list.bridge, ...list.csharp].map((x) => [x.id, x]));
  const revived = [];
  const guards_failed = [];
  const activeBridge = list.bridge.filter((x) => !x.absent).length;
  const activeCsharp = list.csharp.filter((x) => !x.absent).length;
  const activeEffects = list.effects.filter((x) => !x.absent).length;
  const activeCalls = list.effects.filter((x) => !x.absent && x.call && (x.call.anchors || []).length > 0).length;
  for (const [kind, actual, min] of [
    ['bridge', activeBridge, ACTIVE_FLOOR.bridge],
    ['csharp', activeCsharp, ACTIVE_FLOOR.csharp],
    ['effects', activeEffects, ACTIVE_FLOOR.effects],
    ['calls', activeCalls, ACTIVE_FLOOR.calls],
  ]) {
    if (actual < min) {
      guards_failed.push({ id: `FLOOR:${kind}`, file: 'Tools/prompt-compare/rereads.json', why: `active ${kind} count ${actual} dropped below floor ${min}` });
    }
  }
  for (const id of absentIds || []) {
    const it = byId.get(id);
    if (!it) { guards_failed.push({ id, file: 'Tools/prompt-compare/rereads.json', why: 'a removed re-reading row is no longer in the list' }); continue; }
    if (!it.absent) { guards_failed.push({ id, file: 'Tools/prompt-compare/rereads.json', why: 'a removed re-reading row is active again (absent dropped)' }); continue; }
    if (!filesOf(it).some((f) => (f.anchors || []).length)) { guards_failed.push({ id, file: 'Tools/prompt-compare/rereads.json', why: 'a removed re-reading row has no anchors to guard' }); continue; }
    for (const f of filesOf(it)) {
      const text = read(f.file);
      if (text == null) continue;
      for (const a of f.anchors || []) {
        if (text.includes(a)) revived.push({ id, file: f.file, anchor: a });
      }
    }
  }
  const briefText = read('Tools/ai-bridge/select-brief.mjs');
  if (briefText != null && briefText.includes(W1_CHAT_ANCHOR)) {
    guards_failed.push({ id: 'W1', file: 'Tools/ai-bridge/select-brief.mjs', why: 'removed chat "(나)" self-check revived' });
  }
  const frontText = read('Tools/ai-bridge/front.mjs');
  if (frontText != null) {
    if (frontText.includes(FRONT_EVENTS_LAST_ANCHOR)) {
      guards_failed.push({ id: 'R22', file: 'Tools/ai-bridge/front.mjs', why: 'removed events[last] evLines(r, 1)[0] revived in stopWhy' });
    }
    for (const pat of FRONT_STOP_PARSE_FORBIDDEN) {
      if (pat.re.test(frontText)) {
        guards_failed.push({ id: pat.id, file: 'Tools/ai-bridge/front.mjs', why: `removed parser token ${pat.name} revived` });
      }
    }
  }
  const failRecheckText = read('Tools/ai-bridge/fail-recheck.mjs');
  if (failRecheckText != null) {
    for (const pat of STAGE9B_W4_FORBIDDEN) {
      if (pat.re.test(failRecheckText)) {
        guards_failed.push({ id: pat.id, file: 'Tools/ai-bridge/fail-recheck.mjs', why: `removed ${pat.id} pattern (${pat.name}) revived` });
      }
    }
  }
  const memText = read('Tools/ai-bridge/memrender.mjs');
  if (memText != null) {
    const m = memText.match(/export function outWord\s*\([^)]*\)\s*\{([\s\S]*?)\n\}/);
    const body = m ? m[1] : '';
    const byGuard = /if\s*\(\s*by\s*!==\s*undefined\s*\)\s*return\s+CANCEL_BY_KO\[by\]/.test(body);
    const directCauseParse = /\/ai stop|\/ai goal|upper LLM hold:/.test(body);
    if (!m || !byGuard || directCauseParse) {
      guards_failed.push({ id: 'M3', file: 'Tools/ai-bridge/memrender.mjs', why: 'outWord must check goal_end.by before legacyCancelledWord fallback' });
    }
  }
  const csFiles = typeof read.listCs === 'function' ? read.listCs() : [];
  for (const rel of csFiles) {
    const normRel = rel.replace(/\\/g, '/');
    const text = read(normRel);
    if (text == null) continue;
    for (const pat of STAGE9B_CS_FORBIDDEN) {
      if (pat.re.test(text)) {
        guards_failed.push({ id: pat.id, file: normRel, why: `removed ${pat.id} pattern (${pat.name}) revived` });
      }
    }
    if (STAGE8C_CS_LEGACY_EXEMPT.has(normRel)) continue;
    for (const pat of STAGE8C_CS_FORBIDDEN) {
      if (pat.re.test(text)) {
        guards_failed.push({ id: 'E4', file: normRel, why: `removed legacy event token ${pat.name} revived` });
      }
    }
    const withoutPlannerAdd = text.replace(/\bAIPlanner\.AddEvent\s*\(/g, '');
    if (/\bAddEvent\s*\(/.test(withoutPlannerAdd)) {
      guards_failed.push({ id: 'E4', file: normRel, why: 'removed legacy event token AddEvent( revived' });
    }
  }
  const allowText = read('Tools/prompt-compare/render-writes-allow.json');
  if (allowText != null) {
    try {
      const parsedAllow = parseAllowList(JSON.parse(allowText));
      for (const [k, v] of parsedAllow.entries) {
        if (v.defer === 'stage9') {
          guards_failed.push({ id: 'P-014', file: 'Tools/prompt-compare/render-writes-allow.json', why: `removed defer:"stage9" entry revived: ${k}` });
        }
      }
    } catch (e) {
      guards_failed.push({ id: 'P-014', file: 'Tools/prompt-compare/render-writes-allow.json', why: `invalid render-writes-allow.json: ${e.message}` });
    }
  }
  const ok = anchors.missing.length === 0 && revived.length === 0 && guards_failed.length === 0;
  return { ok, anchors, counts: counts(read, list), revived, guards_failed };
}

export function counts(read, list = loadList()) {
  const b = list.bridge.filter((it) => present(read, it));
  const by = (g) => b.filter((it) => it.group === g);
  const c = list.csharp.filter((it) => present(read, it));
  const e = list.effects.filter((it) => present(read, it));
  return {
    c: { items: by('R').length + by('M').length, normal: [...by('R'), ...by('M')].filter((it) => it.path === 'normal').length, cells: [...by('R'), ...by('M')].reduce((s, it) => s + (it.cells || 0), 0),
      words: by('W').length, ids: b.map((it) => it.id) },
    d: { rows: c.length, places: c.reduce((s, it) => s + (it.places || 1), 0), ids: c.map((it) => it.id) },
    // (e): the place list for a person — whether the state write is still in its file and whether its call on the render
    // path (the call anchor) is still there; whether that call now runs before the render (in Gather) the text cannot say
    e: { places: e.length, rows: new Set(e.map((it) => it.row)).size, ids: e.map((it) => it.id), calls: list.effects.filter((it) => it.call && present(read, { files: [it.call] })).length,
      list: list.effects.map((it) => ({ id: it.id, row: it.row, fn: it.fn, file: it.file, write_present: present(read, it), call: it.call ? it.call.file : null, call_present: it.call ? present(read, { files: [it.call] }) : null })) },
  };
}

// the lines a diff base..head added that search text: bridge .mjs (RE_BRIDGE), C# (RE_CS), with a Hangul mark
export function newLines({ repo, base, head, bridge = 'Tools/ai-bridge', cs = 'Assets' }) {
  const diff = execFileSync('git', ['-C', repo, 'diff', '-U0', base, head, '--', `${bridge}/*.mjs`, `:(exclude)${bridge}/llm/**`, `:(exclude)${bridge}/test/**`, `${cs}/*.cs`], { encoding: 'utf8', maxBuffer: 256 << 20 });
  const out = [];
  let file = null, line = 0;
  for (const l of diff.split('\n')) {
    let m;
    if ((m = l.match(/^\+\+\+ (?:b\/)?(.+)$/))) { file = m[1] === '/dev/null' ? null : m[1]; continue; }
    if ((m = l.match(/^@@ -\d+(?:,\d+)? \+(\d+)(?:,\d+)? @@/))) { line = +m[1]; continue; }
    if (!file || l.startsWith('---')) continue;
    if (l.startsWith('+')) {
      const text = l.slice(1), re = file.endsWith('.cs') ? RE_CS : RE_BRIDGE;
      if (re.test(text) && !/^\s*\/\//.test(text)) out.push({ file, line, text: text.trim(), korean: HANGUL.test(text), key: `${file}:${line} ${text.trim()}` });
      line++;
    }
  }
  return out;
}
// classified: {key: 'reread' | 'not' | 'not: <why>'} (accepts 'file:line text' or line-free 'file text'); unsorted or invalid values fail
const isValidSort = (v) => typeof v === 'string' && (v === 'reread' || v === 'not' || /^not:\s*\S/.test(v));
export function sortNew(lines, classified = {}) {
  const val = (l) => classified[l.key] ?? classified[`${l.file} ${l.text}`];
  const unsorted = [];
  const invalid = [];
  const rereads = [];
  for (const l of lines) {
    const v = val(l);
    if (v == null || v === '') { unsorted.push(l); continue; }
    if (!isValidSort(v)) { invalid.push({ ...l, value: v }); continue; }
    if (v === 'reread') rereads.push(l);
  }
  return { total: lines.length, unsorted, invalid, rereads, ok: unsorted.length === 0 && invalid.length === 0 };
}

// (c') regex-like calls per bridge file, (d') C# code lines (comments aside) with a string search and a Hangul string literal
const koreanSearch = (l) => { const code = l.replace(/^\s*\/\/.*$/, '').replace(/\s\/\/ .*$/, ''); return RE_CS.test(code) && /"[^"]*[가-힣][^"]*"/.test(code); };
export function coarse(root, { bridge = 'Tools/ai-bridge', scripts = 'Assets/AIPlayerSpike/Scripts' } = {}) {
  const c = {};
  for (const f of fs.readdirSync(path.join(root, bridge)).filter((x) => x.endsWith('.mjs'))) {
    const t = fs.readFileSync(path.join(root, bridge, f), 'utf8');
    c[f] = (t.match(/\.(match|matchAll|test|search|replace|replaceAll|split)\(|new RegExp\(/g) || []).length;
  }
  let d = 0, dFiles = 0;
  const walk = (dir) => { if (!fs.existsSync(dir)) return; for (const e of fs.readdirSync(dir, { withFileTypes: true })) { const p = path.join(dir, e.name); if (e.isDirectory()) walk(p); else if (e.name.endsWith('.cs')) { const n = fs.readFileSync(p, 'utf8').split('\n').filter(koreanSearch).length; d += n; if (n) dFiles++; } } };
  walk(path.join(root, scripts));
  return { c_prime: c, c_prime_total: Object.values(c).reduce((a, b) => a + b, 0), d_prime_lines: d, d_prime_files: dFiles };
}

// ---- 단계 1 (e): what Render may change. The C# of a tree: every .cs under scripts, read by cs-syntax (members, calls, writes).
import { syntaxFiles, closure, callees } from './dualcheck.mjs';
export function scriptsOf({ root = null, repo = null, rev = null, scripts = 'Assets/AIPlayerSpike/Scripts' }) {
  const files = rev
    ? execFileSync('git', ['-C', repo, 'ls-tree', '-r', '--name-only', rev, '--', scripts], { encoding: 'utf8', maxBuffer: 64 << 20 }).split('\n').filter((f) => f.endsWith('.cs'))
    : (function walk(d, out = []) { for (const e of fs.readdirSync(path.join(root, d), { withFileTypes: true })) { const r = `${d}/${e.name}`; if (e.isDirectory()) walk(r, out); else if (r.endsWith('.cs')) out.push(r); } return out; })(scripts);
  const read = readerOf({ root, repo, rev });
  const text = Object.fromEntries(files.map((f) => [f, read(f)]));
  const syn = syntaxFiles(text), members = {}, byType = new Map(), types = [];
  for (const [f, s] of Object.entries(syn)) {
    members[f] = s.members; types.push(...(s.types || []));
    for (const m of s.members) { const k = m.cls + "." + m.name; if (!byType.has(k)) byType.set(k, []); byType.get(k).push({ ...m, file: f }); }
  }
  return { text, members, byType, types };
}
const renderStarts = (byType) => byType.get('AIPlanReport.Render') || [];

// --render-closure: the functions Render reaches in three calls (resolved names only) and the rereads.json write anchors inside them.
// A place of a first load (row 26) or one Gather calls first (how P) is listed apart: Render reaching it finds it loaded / in step.
export function renderClosure(src, list = loadList(), depth = 3) {
  const starts = renderStarts(src.byType);
  const { unresolved, members } = closure(starts, src.byType, depth);
  const fns = [...starts, ...members];
  const lines = (f) => (src.text[f] || '').split(/\r?\n/);
  const inFn = (file, anchor) => fns.filter((m) => m.file === file).some((m) => lines(file).slice(m.start - 1, m.end).join('\n').includes(anchor));
  const hits = [], firstLoad = [];
  for (const e of list.effects) {
    if (e.how === 'gone') continue;
    for (const f of filesOf(e)) for (const a of f.anchors || []) if (inFn(f.file, a)) { (e.row === 26 || e.how === 'P' ? firstLoad : hits).push({ id: e.id, file: f.file, anchor: a }); }
  }
  const byName = {}; for (const u of unresolved) byName[u.text] = (byName[u.text] || 0) + 1;
  return { start: starts.length ? 'AIPlanReport.Render' : null, depth, functions: fns.length, places: [...new Set(hits.map((h) => h.id))], hits, first_load: firstLoad, unresolved: unresolved.length, unresolved_by_name: Object.entries(byName).sort((a, b) => b[1] - a[1]) };
}

// render-writes: every function a root reaches through resolved calls (no depth limit; a lambda's body is its function's) and the
// state each one writes — distinguishing direct state (S/Cur/M/St, static members, instance's own fields, ref params/locals) from
// tainted state (direct, project types, non-value params, and syntax-extracted alias bindings). Also checks CREATES calls and open
// (unresolved) calls on tainted receivers across all roots, including uppercase-receiver calls that fail to resolve to a project type.
// Project-declared method names are never auto-closed by READ_NAME; every write/open call not auto-closed must be listed by concrete
// key in render-writes-allow.json (wildcard ": *" forbidden; object entries require non-empty why and defer === "stage9").
// Known static-analysis boundaries: accessor/ctor/initializer edges, new Wrapper(state), lambda/delegate capture, same-class helper
// return aliases, local-function parameter aliases, interface/virtual dispatch bodies, and non-string expression-position Insert.
const MEMBER_STATE = new Set(['S', 'Cur', 'M', 'St']);
export const DEFAULT_ROOTS = [
  'AIPlanReport.Render',
  'AIPlanner.GoalFactsGather',
  'AIMaintenance.GearFactsGather',
  'AIBase.StockFactsGather',
  'AIPlanner.PlanShortGather',
  'AIVitals.VitalsFactsGather',
  'AIReportWorldGather.WorldFactsGather',
  'AIPlanner.EventsFactsGather',
  'AIReportObsGather.ObsFactsGather',
];
export const CHANGING_NAMES = new Set([
  'Add', 'AddRange', 'Remove', 'RemoveAt', 'RemoveAll', 'RemoveWhere', 'Clear', 'TryAdd', 'Insert', 'Take',
  'Prune', 'Enqueue', 'Dequeue', 'Push', 'Pop', 'UnionWith', 'ExceptWith', 'Sort', 'Reverse',
  'RemoveRange', 'InsertRange', 'IntersectWith', 'SymmetricExceptWith', 'TrimExcess',
  'TryRemove', 'TryPop', 'TryDequeue', 'SetValue', 'EnsureCapacity',
  'Append', 'AppendLine', 'AppendFormat', 'AppendJoin', 'Reset',
]);
const BUILTIN_VALUE_TYPES = new Set([
  'bool', 'byte', 'sbyte', 'short', 'ushort', 'int', 'uint', 'long', 'ulong', 'float', 'double', 'decimal', 'char', 'string',
  'Boolean', 'Byte', 'SByte', 'Int16', 'UInt16', 'Int32', 'UInt32', 'Int64', 'UInt64', 'Single', 'Double', 'Decimal', 'Char', 'String',
  'DateTime', 'TimeSpan', 'Guid', 'int2', 'int3', 'float2', 'float3', 'Entity', 'ObjectID',
]);
const isValueType = (rawType, valTypes) => {
  if (!rawType) return false;
  const t = String(rawType).replace(/\?$/, '');
  if (t.endsWith('[]') || t.includes('<')) return false;
  const base = t.includes('.') ? t.split('.').pop() : t;
  return BUILTIN_VALUE_TYPES.has(base) || valTypes.has(base);
};
export function parseAllowList(allow = {}) {
  const entries = new Map(), wildcard = [], invalid = [];
  for (const [k, v] of Object.entries(allow || {})) {
    if (k.startsWith('_')) continue;
    if (k.endsWith(': *')) { wildcard.push(k); continue; }
    if (typeof v === 'string') {
      if (!v.trim()) { invalid.push(k); continue; }
      entries.set(k, { why: v.trim(), defer: null });
    } else if (v && typeof v === 'object' && !Array.isArray(v) && typeof v.why === 'string' && v.why.trim() && v.defer === 'stage9') {
      entries.set(k, { why: v.why.trim(), defer: v.defer });
    } else {
      invalid.push(k);
    }
  }
  return { entries, wildcard, invalid };
}
// a call that makes the entry it does not find: ConditionalWeakTable.GetOrCreateValue, GetValue(key, factory); args unknown: counted
export const CREATES = (name, args) => name === 'GetOrCreateValue' || (name === 'GetValue' && !(args >= 0 && args < 2));
export const READ_NAME = /^(TryGet\w*|ContainsKey|Contains|Find|FindAll|FindIndex|FindLast\w*|Exists|TrueForAll|Any|All|Count|Get(?!OrCreateValue$)[A-Z]\w*|Has[A-Z]?\w*|Is[A-Z]\w*|ToString|ToArray|ToList|ToHashSet|ToDictionary|Equals|IndexOf|IndexOfAny|LastIndexOf|Where|Select|SelectMany|OrderBy\w*|ThenBy\w*|First\w*|Last\w*|Single\w*|ElementAt\w*|DefaultIfEmpty|Distinct|Concat|Skip\w*|TakeWhile|Zip|GroupBy|ConvertAll|AsReadOnly|BinarySearch|StartsWith|EndsWith|Substring|Trim\w*|Replace|Split|ToLower\w*|ToUpper\w*|CompareTo|Clone|Copy|CopyTo|CreateEntityQuery|CalculateEntityCount|CalculateChunkCount|ToEntityArray|ToComponentDataArray|Recall|Of|At|Peek|Sum|Max|Min|Keys|Values)$/;
export function renderWrites(src, allow = {}, roots = ['AIPlanReport.Render'], { open = true, strictAllow = false } = {}) {
  const { entries: allowMap, wildcard: wildcardAllow, invalid: invalidAllow } = parseAllowList(allow);
  const typeStatics = new Map(), typeFields = new Map(), valTypes = new Set(), projectTypes = new Set();
  for (const t of src.types || []) {
    projectTypes.add(t.name);
    if (t.kind === 'struct' || t.kind === 'enum') valTypes.add(t.name);
    if (!typeStatics.has(t.name)) typeStatics.set(t.name, new Set());
    if (!typeFields.has(t.name)) typeFields.set(t.name, new Set());
    for (const s of t.statics || []) typeStatics.get(t.name).add(s);
    for (const f of t.fields || []) typeFields.get(t.name).add(f);
  }
  const projectMethodNames = new Set();
  for (const list of Object.values(src.members || {})) {
    for (const m of list || []) if (m.kind === 'method') projectMethodNames.add(m.name);
  }
  const isAutoRead = (name) => READ_NAME.test(name) && !projectMethodNames.has(name);
  const starts = roots.flatMap((r) => src.byType.get(r) || []), seen = new Set(), todo = [...starts], reached = [];
  while (todo.length) {
    const m = todo.pop(), k = `${m.cls}.${m.name}(${m.sig})@${m.file}`;
    if (seen.has(k)) continue; seen.add(k); reached.push(m);
    for (const c of m.calls) for (const t of callees(src.byType, c.q || m.cls, c)) todo.push(t);
  }
  const stateSetsOf = (m) => {
    const direct = new Set(MEMBER_STATE);
    for (const s of typeStatics.get(m.cls) || []) direct.add(s);
    if (!m.isStatic) {
      direct.add('this');
      for (const f of typeFields.get(m.cls) || []) direct.add(f);
    }
    const tainted = new Set([...direct, ...projectTypes]);
    for (const p of m.paramInfo || []) {
      if (p.isRef) { direct.add(p.name); tainted.add(p.name); }
      else if (!p.isOut && !isValueType(p.type, valTypes)) tainted.add(p.name);
    }
    let changed = true;
    while (changed) {
      changed = false;
      for (const b of m.bindings || []) {
        if ((b.roots || []).some((r) => tainted.has(r))) {
          if (!tainted.has(b.name)) { tainted.add(b.name); changed = true; }
          if (b.isRef && !direct.has(b.name)) { direct.add(b.name); changed = true; }
        }
      }
    }
    return { direct, tainted };
  };
  const usedAllow = new Set();
  const hitAllow = (k) => {
    if (allowMap.has(k)) { usedAllow.add(k); return true; }
    return false;
  };
  const writes = [];
  const opens = [];
  for (const m of reached) {
    const { direct, tainted } = stateSetsOf(m);
    for (const w of m.writes || []) {
      const wRoots = Array.isArray(w.roots) && w.roots.length ? w.roots : (w.root ? [w.root] : []);
      const hit = w.bare ? wRoots.some((r) => direct.has(r)) : wRoots.some((r) => tainted.has(r));
      if (!hit) continue;
      const at = `${m.cls}.${m.name}: ${w.target}`;
      writes.push({ at, kind: w.kind, file: m.file, line: w.line, allowed: hitAllow(at) });
    }
    const created = (text, line) => {
      const at = `${m.cls}.${m.name}: ~${text}`;
      writes.push({ at, kind: 'create', file: m.file, line, allowed: hitAllow(at) });
    };
    for (const u of m.unresolved || []) {
      if (!['member', 'conditional', 'generic'].includes(u.kind)) continue;
      const text = u.text.replace(/\s+/g, ' ');
      const uRoots = Array.isArray(u.roots) && u.roots.length
        ? u.roots
        : [u.root || text.split(/[.[(<?\s]/)[0]].filter(Boolean);
      const name = u.name || (text.match(/\.(\w+)(?:<[^>]*>)?\s*$/) || text.match(/\.(\w+)\s*\(/) || [])[1] || '';
      if (!uRoots.some((r) => tainted.has(r))) continue;
      if (CREATES(name, u.args)) { created(text, u.line); continue; }
      if (!open || CHANGING_NAMES.has(name)) continue;
      const at = `${m.cls}.${m.name}: ~${text}`;
      opens.push({ at, file: m.file, line: u.line, closed: isAutoRead(name) ? 'read name' : hitAllow(at) ? 'listed' : null });
    }
    for (const c of m.calls || []) {
      if (!c.q) continue;
      if (CREATES(c.name, c.args) && (MEMBER_STATE.has(c.q) || typeStatics.get(m.cls)?.has(c.q) || tainted.has(c.q))) {
        created(`${c.q}.${c.name}`, c.line);
        continue;
      }
      const targets = callees(src.byType, c.q, c);
      if (targets.length === 0 && tainted.has(c.q) && open && !CHANGING_NAMES.has(c.name)) {
        const at = `${m.cls}.${m.name}: ~${c.q}.${c.name}`;
        opens.push({ at, file: m.file, line: c.line, closed: isAutoRead(c.name) ? 'read name' : hitAllow(at) ? 'listed' : null });
      }
    }
  }
  const bad = writes.filter((w) => !w.allowed);
  const openBad = opens.filter((o) => !o.closed);
  const unusedAllow = [...allowMap.keys()].filter((k) => !usedAllow.has(k)).sort();
  const ok = starts.length > 0 && bad.length === 0 && openBad.length === 0
    && wildcardAllow.length === 0 && invalidAllow.length === 0
    && (!strictAllow || unusedAllow.length === 0);
  return {
    ok,
    roots,
    functions: reached.length,
    writes: writes.length,
    not_allowed: bad,
    allowed: writes.filter((w) => w.allowed).map((w) => w.at),
    used_allow: [...usedAllow].sort(),
    wildcard_allow: wildcardAllow,
    invalid_allow: invalidAllow,
    unused_allow: unusedAllow,
    ...(open ? { open_calls: opens.length, open_not_closed: openBad, open_listed: opens.filter((o) => o.closed === 'listed').map((o) => o.at) } : {}),
  };
}
