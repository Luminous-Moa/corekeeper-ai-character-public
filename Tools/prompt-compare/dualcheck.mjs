// dualcheck.mjs — the C# old renderers of a dual-render commit are only moved code (dualcheck), and the delete commit takes
// out only the marked lines (delcheck). The syntax comes from cs-syntax (Roslyn trees, no references).
// Marks in the C# of the dual-render commit:
//   // dual-old begin <id> from <path>:<Function> [noeffect]   …   // dual-old end   an old renderer moved from the commit before
//                                                    (noeffect: its unmarked lines call none of rereads.json's side effects — (d))
//   // dual-old capture begin <id>                  …   // dual-old end      the Old capture: reads only (stage 1)
//   … // dual-old effect→value <place>                                     a side-effect line made a value read (stage 1)
//   … // dual-old                                                          one line of old-only state
// dualcheck: (a) each moved function's body equals the base function's (white space aside; lines marked effect→value may
// differ; a name's DualOld end is dropped), (b) the shallow call closure (Class.Name( and Name( of the same class, depth 3; the
// calls on effect→value lines are not followed: they read the stage's values on purpose) meets no function whose body the commit
// changed (a function moved to another file with the same body is not changed), (c) the calls the syntax cannot follow are listed
// for a person, (d) a capture region's closure, and a noeffect move region's unmarked lines with their closure, call none of the
// side-effect functions of rereads.json, (e) the old state names are read nowhere outside the marked lines.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const CS = path.join(HERE, 'cs-syntax');
export const CS_DLL = path.join(CS, 'bin', 'Release', 'net10.0', 'CsSyntax.dll');
export function buildCs() {
  if (!fs.existsSync(CS_DLL) || fs.statSync(CS_DLL).mtimeMs < fs.statSync(path.join(CS, 'Program.cs')).mtimeMs) execFileSync('dotnet', ['build', CS, '-c', 'Release', '-nologo', '-v', 'q'], { stdio: 'pipe' });
  return CS_DLL;
}
const git = (repo, ...a) => execFileSync('git', ['-C', repo, ...a], { encoding: 'utf8', maxBuffer: 256 << 20 });
const show = (repo, rev, file) => { try { return git(repo, 'show', `${rev}:${file}`); } catch { return null; } };

// files {name: text} -> {name: members[]} (the texts written to a temp folder for cs-syntax)
export function syntaxOf(files) { return Object.fromEntries(Object.entries(syntaxFiles(files)).map(([k, v]) => [k, v.members])); }
// files {name: text} -> {name: {members, types}}
export function syntaxFiles(files) {
  const dll = buildCs(), tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'cs-syntax-')), map = new Map();
  const list = Object.entries(files).filter(([, t]) => t != null).map(([name, text], i) => { const f = path.join(tmp, `${i}.cs`); fs.writeFileSync(f, text); map.set(f.replace(/\\/g, '/'), name); return f; });
  if (!list.length) return {};
  fs.writeFileSync(path.join(tmp, 'list.txt'), list.join('\n'));
  const out = JSON.parse(execFileSync('dotnet', [dll, '--list', path.join(tmp, 'list.txt')], { encoding: 'utf8', maxBuffer: 256 << 20 }));
  fs.rmSync(tmp, { recursive: true, force: true });
  return Object.fromEntries(out.files.map((f) => [map.get(f.file.replace(/\\/g, '/')) ?? f.file, { members: f.members, types: f.types }]));
}

// the marked regions of one file text: [{id, kind 'move'|'capture', from, fn, start, end}] and the single marked lines
export function regionsOf(text) {
  const lines = text.split(/\r?\n/), regions = [], marked = [];
  let open = null;
  lines.forEach((l, i) => {
    const n = i + 1;
    let m;
    if ((m = l.match(/\/\/ dual-old begin (\S+) from (.+):([A-Za-z_][A-Za-z0-9_]*)(\s+noeffect)?\s*$/))) open = { id: m[1], kind: 'move', from: m[2].trim(), fn: m[3], noeffect: !!m[4], start: n };
    else if ((m = l.match(/\/\/ dual-old capture begin (\S+)/))) open = { id: m[1], kind: 'capture', start: n };
    else if (/\/\/ dual-old end\b/.test(l)) { if (open) regions.push({ ...open, end: n }); open = null; }
    else if ((m = l.match(/\/\/ dual-old effect→value (.+)$/))) marked.push({ line: n, kind: 'effect', place: m[1].trim() });
    else if (/\/\/ dual-old(?::[^\n]*)?\s*$/.test(l)) marked.push({ line: n, kind: 'state' });   // '// dual-old' or '// dual-old: why'
  });
  return { regions, marked, lines };
}
// a side effect in a capture: a call or a write of it in the region's text, or its function in the region's call closure
const esc = (s) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
export function effectHit(e, text, reached) {
  if (!/^[A-Za-z_][\w.]*$/.test(e)) return text.includes(e);
  const use = new RegExp(`(?:\\+\\+|--)\\s*${esc(e)}\\b|\\b${esc(e)}\\s*(?:\\(|=(?!=)|\\+\\+|--|[-+*/|&]=)`);
  if (use.test(text)) return true;
  return e.includes('.') ? reached.has(e) || reached.has(`?${e}`) : [...reached].some((k) => k.endsWith(`.${e}`));
}
const inRegion = (n, regions) => regions.some((r) => n >= r.start && n <= r.end);
const norm = (s) => s.replace(/\/\/ dual-old.*$/, '').replace(/DualOld\b/g, '').replace(/\s+/g, ' ').trim();

// functions whose body changed between two sets of members (by type.name and parameter count; a new or gone one counts)
// over all the files given: a function moved to another file with the same body is not changed
function changedFns(baseMembers, headMembers) {
  const key = (m) => `${m.cls}.${m.name}(${m.sig ?? m.params})`;   // overloads apart by their parameter types
  const b = new Map(), h = new Set(headMembers.map(key)), out = new Set();
  for (const m of baseMembers) { if (!b.has(key(m))) b.set(key(m), new Set()); b.get(key(m)).add(m.hash); }
  for (const m of headMembers) if (!b.get(key(m))?.has(m.hash)) out.add(`${m.cls}.${m.name}`);
  for (const m of baseMembers) if (!h.has(key(m))) out.add(`${m.cls}.${m.name}`);
  return out;
}

// the closure from a set of members over the head's members (by class name: a partial class is one type), depth 3
// the functions a call may reach: of that type and name, those whose parameters fit the call's argument count (all when none fits)
export function callees(byType, cls, c) {
  const all = byType.get(`${cls}.${c.name}`) || [];
  if (c.args == null) return all;
  const fit = all.filter((t) => t.req == null || (t.req <= c.args && (c.args <= t.params || t.rest)));
  return fit.length ? fit : all;
}
export function closure(starts, byType, depth = 3) {
  const seen = new Set(), visited = new Set(), unresolved = [], members = [];
  let front = starts.map((m) => ({ m, d: 0 }));
  while (front.length) {
    const next = [];
    for (const { m, d } of front) {
      for (const u of m.unresolved) unresolved.push({ at: `${m.cls}.${m.name}`, ...u });
      if (d >= depth) continue;
      for (const c of m.calls) {
        const cls = c.q || m.cls;
        for (const t of callees(byType, cls, c)) {
          const k = `${t.cls}.${t.name}`, ks = `${k}(${t.sig})@${t.file}`;
          if (visited.has(ks)) continue;
          visited.add(ks); seen.add(k); members.push(t); next.push({ m: t, d: d + 1 });
        }
        if (!byType.has(`${cls}.${c.name}`)) seen.add(`?${cls}.${c.name}`);   // a type outside the files read (game / Unity)
      }
    }
    front = next;
  }
  return { reached: seen, unresolved, members };
}
const capUnresolved = (list, max = 200) => {
  if (list.length <= max) return { list, more: 0 };
  const by = {}; for (const u of list) by[u.text] = (by[u.text] || 0) + 1;
  return { list: list.slice(0, max), more: list.length - max, by_name: Object.entries(by).sort((a, b) => b[1] - a[1]).slice(0, 50) };
};

// repo: the git repository; base / head: commits; scripts: the C# folder read for the closure; allow: "Class.Name" allowed to
// change; effects: the side-effect names (rereads.json effects[].fn); states: the old state names (stage design)
export function dualcheck({ repo, base, head, scripts = 'Assets/AIPlayerSpike/Scripts', allow = [], effects = [], states = [] }) {
  const all = git(repo, 'ls-tree', '-r', '--name-only', head, '--', scripts).split('\n').filter((f) => f.endsWith('.cs'));
  const changed = git(repo, 'diff', '--name-only', base, head, '--', '*.cs').split('\n').filter(Boolean);
  const headText = Object.fromEntries(all.map((f) => [f, show(repo, head, f)]));
  const H = syntaxOf(headText);
  const B = syntaxOf(Object.fromEntries(changed.map((f) => [f, show(repo, base, f)])));
  const byType = new Map();
  for (const [f, ms] of Object.entries(H)) for (const m of ms) { const k = `${m.cls}.${m.name}`; if (!byType.has(k)) byType.set(k, []); byType.get(k).push({ ...m, file: f }); }
  const regionsBy = Object.fromEntries(Object.entries(headText).map(([f, t]) => [f, regionsOf(t || '')]));
  const inMarked = (m) => inRegion(m.start, regionsBy[m.file]?.regions || []);
  const changedSet = changedFns(changed.flatMap((f) => B[f] || []), changed.flatMap((f) => (H[f] || []).map((m) => ({ ...m, file: f })).filter((m) => !inMarked(m))));
  const moves = [], captures = [], problems = [];
  for (const [f, R] of Object.entries(regionsBy)) {
    for (const r of R.regions) {
      const effLines = new Set(R.marked.filter((x) => x.kind === 'effect' && x.line >= r.start && x.line <= r.end).map((x) => x.line));
      const inside = (H[f] || []).filter((m) => m.start >= r.start && m.end <= r.end).map((m) => ({ ...m, file: f, calls: m.calls.filter((c) => !effLines.has(c.line)) }));
      const { reached, unresolved } = closure(inside, byType);
      const hit = [...reached].filter((k) => changedSet.has(k) && !allow.includes(k));
      if (r.kind === 'move') {
        const baseText = show(repo, base, r.from);
        const bm = baseText ? (syntaxOf({ [r.from]: baseText })[r.from] || []).filter((m) => m.name === r.fn) : [];
        const one = inside.length === 1 ? inside[0] : null;
        let same = false, why = '';
        if (!bm.length) why = `no ${r.fn} in ${r.from} at the base`;
        else if (!one) why = `${inside.length} functions in the region (one moved function each)`;
        else if (bm.some((b) => b.hash === one.hash)) same = true;
        else {
          // effect→value lines may differ: every other line the same, in order
          const hl = R.lines.slice(one.bodyStart - 1, one.bodyEnd), effects0 = new Set(R.marked.filter((x) => x.kind === 'effect').map((x) => x.line));
          const bl = baseText.split(/\r?\n/).slice(bm[0].bodyStart - 1, bm[0].bodyEnd);
          const hk = hl.map((l, i) => ({ t: norm(l), eff: effects0.has(one.bodyStart + i) })).filter((x) => x.t);
          const bk = bl.map(norm).filter(Boolean);
          const plain = hk.filter((x) => !x.eff).map((x) => x.t);
          let j = 0; for (const t of bk) if (j < plain.length && plain[j] === t) j++;
          same = hk.some((x) => x.eff) && j === plain.length && bk.length - plain.length <= hk.filter((x) => x.eff).length;
          if (!same) { let k = 0; while (k < bk.length && k < hk.length && bk[k] === hk[k].t) k++; why = `body differs at line ${k + 1}: base "${bk[k] ?? ''}" / head "${hk[k]?.t ?? ''}"`; }
        }
        moves.push({ id: r.id, file: f, from: `${r.from}:${r.fn}`, same, why: why || undefined, closure_changed: hit, unresolved: capUnresolved(unresolved) });
        if (!same) problems.push(`${r.id}: not the moved body (${why})`);
        if (hit.length) problems.push(`${r.id}: calls functions this commit changed: ${hit.join(', ')}`);
        if (r.noeffect) {
          const plain = R.lines.slice(r.start - 1, r.end).filter((_, i) => !effLines.has(r.start + i)).join('\n');
          const named = effects.filter((e) => effectHit(e, plain, reached));
          moves[moves.length - 1].effects = named;
          if (named.length) problems.push(`${r.id}: an unmarked line or its closure calls side effects: ${named.join(', ')}`);
        }
      } else {
        const text = R.lines.slice(r.start - 1, r.end).join('\n');
        const named = effects.filter((e) => effectHit(e, text, reached));
        captures.push({ id: r.id, file: f, effects: named, unresolved: capUnresolved(unresolved) });
        if (named.length) problems.push(`${r.id}: the capture calls side effects: ${named.join(', ')}`);
      }
    }
  }
  const stateReads = [];
  for (const s of states) for (const [f, R] of Object.entries(regionsBy)) R.lines.forEach((l, i) => { if (new RegExp(`\\b${s}\\b`).test(l) && !inRegion(i + 1, R.regions) && !R.marked.some((x) => x.line === i + 1)) stateReads.push({ state: s, file: f, line: i + 1 }); });
  if (stateReads.length) problems.push(`old state read outside the marks: ${stateReads.map((x) => `${x.state}@${x.file}:${x.line}`).slice(0, 10).join(', ')}`);
  return { ok: problems.length === 0, problems, moves, captures, changed_functions: [...changedSet], state_reads: stateReads };
}

// del: the delete commit. Removed lines must lie in the marked regions or be marked lines; no other line may change, but
// the allowed ones (allowLine: regexes of the switch line, the BodyPart call) and whole files added by the dual commit
// (allowFile, default AIReportDual*.cs).
export function delcheck({ repo, head, del, allowLine = [/AIReportDual\./, /reportdual\.on/], allowFile = /AIReportDual[^/]*\.cs$/ }) {
  const diff = git(repo, 'diff', '-U0', head, del, '--', '*.cs');
  const problems = [];
  let file = null, addFile = null, R = null, removed = 0;
  for (const l of diff.split('\n')) {
    let m;
    if ((m = l.match(/^--- (?:a\/)?(.+)$/))) { file = m[1] === '/dev/null' ? null : m[1]; R = file ? regionsOf(show(repo, head, file) || '') : null; continue; }
    if ((m = l.match(/^\+\+\+ (?:b\/)?(.+)$/))) { addFile = m[1] === '/dev/null' ? null : m[1]; continue; }
    if ((m = l.match(/^@@ -(\d+)(?:,(\d+))? \+\d+(?:,\d+)? @@/))) {
      const a = +m[1], n = m[2] == null ? 1 : +m[2];
      if (!file || allowFile.test(file)) continue;
      for (let k = a; k < a + n; k++) { removed++; if (!inRegion(k, R.regions) && !R.marked.some((x) => x.line === k) && !allowLine.some((re) => re.test(R.lines[k - 1] || ''))) problems.push(`${file}:${k} removed outside the marks: ${(R.lines[k - 1] || '').trim().slice(0, 80)}`); }
      continue;
    }
    if (l.startsWith('+') && addFile && !allowFile.test(addFile) && !allowLine.some((re) => re.test(l))) problems.push(`${addFile}: a line added: ${l.slice(1).trim().slice(0, 80)}`);
  }
  return { ok: problems.length === 0, removed, problems };
}
