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
export const RE_BRIDGE = /\.(match|matchAll|test|search|replace|replaceAll|split)\(|new RegExp\(/;
export const RE_CS = /\.(Contains|StartsWith|EndsWith|IndexOf|LastIndexOf|Split|IsMatch)\(|\bRegex\./;
const HANGUL = /[가-힣]/;
export const loadList = (file = LIST) => JSON.parse(fs.readFileSync(file, 'utf8'));
// the list of a commit (each side counted by its own rereads.json — the anchors move with the code); a commit
// without one: the list here
export function listAt({ repo, rev }) {
  try { return JSON.parse(execFileSync('git', ['-C', repo, 'show', `${rev}:Tools/prompt-compare/rereads.json`], { encoding: 'utf8', maxBuffer: 64 << 20, stdio: ['ignore', 'pipe', 'ignore'] })); } catch { return loadList(); }
}

// a reader of files: a folder (the repository root or a tree) or a commit of a repository
export function readerOf({ root = null, repo = null, rev = null }) {
  const cache = new Map();
  return (rel) => {
    if (cache.has(rel)) return cache.get(rel);
    let t = null;
    try { t = rev ? execFileSync('git', ['-C', repo, 'show', `${rev}:${rel}`], { encoding: 'utf8', maxBuffer: 64 << 20, stdio: ['ignore', 'pipe', 'ignore'] }) : fs.readFileSync(path.join(root, rel), 'utf8'); } catch { t = null; }
    cache.set(rel, t);
    return t;
  };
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
// classified: {key: 'reread' | 'not: <why>'} (accepts 'file:line text' or line-free 'file text'); a new line not sorted fails
export function sortNew(lines, classified = {}) {
  const val = (l) => classified[l.key] ?? classified[`${l.file} ${l.text}`];
  const unsorted = lines.filter((l) => !val(l));
  const rereads = lines.filter((l) => val(l) === 'reread');
  return { total: lines.length, unsorted, rereads, ok: unsorted.length === 0 };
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
