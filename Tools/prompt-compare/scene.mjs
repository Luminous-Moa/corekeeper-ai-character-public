// scene.mjs — the inputs of a comparison run: the scene records (pick), the members' memory records cut to each scene
// (openCut), the two bridge trees (makeTree) and the game graph both trees read (checkKg).
// A run folder: manifest.json, scenes/<id>.json, mem/<world>/<member>/events*.jsonl, tree-old/, tree-new/ (each with
// Tools/ai-bridge and Tools/knowledge, no data), cut/<id>/ (made by openCut).
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';

export const readJson = (f) => JSON.parse(fs.readFileSync(f, 'utf8').replace(/^﻿/, ''));
export const writeJson = (f, o) => { fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, JSON.stringify(o, null, 1)); };
export const manifestOf = (run) => (fs.existsSync(path.join(run, 'manifest.json')) ? readJson(path.join(run, 'manifest.json')) : {});
export const saveManifest = (run, patch) => writeJson(path.join(run, 'manifest.json'), { ...manifestOf(run), ...patch });

// ---------------------------------------------------------------- pick
// scenes: a logs/scenes folder (or files); aiplayers: the AIPlayers root the bridge read; kg: the game graph folder the
// bridge used. Every member's events*.jsonl is copied once; the scene files as they are.
export function pick({ scenes, aiplayers, kg, out, only = null }) {
  const files = [].concat(scenes).flatMap((s) => (fs.statSync(s).isDirectory() ? fs.readdirSync(s).filter((f) => f.endsWith('.json')).map((f) => path.join(s, f)) : [s]))
    .filter((f) => !only || only.test(path.basename(f)));
  fs.mkdirSync(path.join(out, 'scenes'), { recursive: true });
  const ids = [], members = new Set(), missing = [];
  for (const f of files) {
    const sc = readJson(f);
    const id = path.basename(f, '.json');
    fs.copyFileSync(f, path.join(out, 'scenes', `${id}.json`));
    ids.push(id);
    if (sc.mem_cut) members.add(`${sc.world}/${sc.member}`);
  }
  for (const wm of members) {
    const src = path.join(aiplayers, wm), dst = path.join(out, 'mem', wm);
    if (!fs.existsSync(src)) { missing.push(wm); continue; }
    fs.mkdirSync(dst, { recursive: true });
    for (const f of fs.readdirSync(src).filter((x) => /^events(-.*)?\.jsonl$/.test(x))) fs.copyFileSync(path.join(src, f), path.join(dst, f));
  }
  saveManifest(out, { scenes: ids.sort(), kg: path.resolve(kg), picked: new Date().toISOString(), aiplayers: path.resolve(aiplayers), missing_mem: missing });
  return { scenes: ids.length, members: members.size, missing };
}
export const sceneIds = (run) => manifestOf(run).scenes || fs.readdirSync(path.join(run, 'scenes')).filter((f) => f.endsWith('.json')).map((f) => f.slice(0, -5)).sort();
export const loadScene = (run, id) => readJson(path.join(run, 'scenes', `${id}.json`));

// ---------------------------------------------------------------- trees
// One bridge tree: git archive of a commit (repo given) or a copy of a working folder (fromDir: the repository root).
// Only the code: Tools/ai-bridge without config.json, logs, data; Tools/knowledge without data.
const SKIP = new Set(['logs', 'data', 'logs-fake', 'node_modules', 'scenes']);
function copyCode(src, dst) {
  fs.mkdirSync(dst, { recursive: true });
  for (const e of fs.readdirSync(src, { withFileTypes: true })) {
    if (SKIP.has(e.name) || e.name === 'config.json' || e.name.startsWith('logs-')) continue;
    const s = path.join(src, e.name), d = path.join(dst, e.name);
    if (e.isDirectory()) copyCode(s, d); else fs.copyFileSync(s, d);
  }
}
export function makeTree({ dest, repo = null, commit = null, fromDir = null }) {
  fs.rmSync(dest, { recursive: true, force: true });
  fs.mkdirSync(dest, { recursive: true });
  let resolved = null;
  if (commit) {
    resolved = execFileSync('git', ['-C', repo, 'rev-parse', commit], { encoding: 'utf8' }).trim();
    // the commit's files through git cat-file --batch (no tar: a drive letter reads as a host to some tars)
    const files = execFileSync('git', ['-C', repo, 'ls-tree', '-r', '--name-only', resolved, '--', 'Tools/ai-bridge', 'Tools/knowledge'], { encoding: 'utf8', maxBuffer: 64 << 20 }).split('\n').filter(Boolean);
    const out = execFileSync('git', ['-C', repo, 'cat-file', '--batch'], { input: files.map((f) => `${resolved}:${f}`).join('\n') + '\n', maxBuffer: 512 << 20 });
    let at = 0;
    for (const f of files) {
      const nl = out.indexOf(0x0a, at), head = out.subarray(at, nl).toString('utf8').split(' ');
      if (head[1] !== 'blob') throw new Error(`git cat-file: ${f}: ${head.join(' ')}`);
      const size = +head[2], body = out.subarray(nl + 1, nl + 1 + size);
      fs.mkdirSync(path.dirname(path.join(dest, f)), { recursive: true });
      fs.writeFileSync(path.join(dest, f), body);
      at = nl + 1 + size + 1;
    }
  } else {
    for (const sub of ['Tools/ai-bridge', 'Tools/knowledge']) copyCode(path.join(fromDir, sub), path.join(dest, sub));
  }
  // the git trees of the two folders a rebuild reads: what a scene's bridge.gitTree is compared with
  const gitTree = resolved ? Object.fromEntries([['bridge', 'Tools/ai-bridge'], ['knowledge', 'Tools/knowledge']].map(([k, p]) => [k, execFileSync('git', ['-C', repo, 'rev-parse', `${resolved}:${p}`], { encoding: 'utf8' }).trim()])) : null;
  return { dir: dest, commit: resolved, gitTree, fromDir: fromDir ? path.resolve(fromDir) : null };
}
export const bridgeDir = (tree) => path.join(tree, 'Tools', 'ai-bridge');

// ---------------------------------------------------------------- the game graph
// The graph folder of the run must be the build the bridge used (steamBuildId and current.txt as the scene says).
export function checkKg(kgDir, scenes) {
  let cur = null, build = null;
  try { cur = fs.readFileSync(path.join(kgDir, 'current.txt'), 'utf8').trim(); } catch { cur = null; }
  try { build = readJson(path.join(kgDir, cur, 'graph.json')).game?.steamBuildId ?? null; } catch { build = null; }
  const bad = scenes.filter((sc) => !sc.bridge || (sc.bridge.kgCurrent ?? null) !== cur || (sc.bridge.steamBuildId ?? null) !== build);
  return { ok: bad.length === 0, kgCurrent: cur, steamBuildId: build, mismatched: bad.map((sc) => ({ report: sc.report_id, member: sc.member, kgCurrent: sc.bridge?.kgCurrent, steamBuildId: sc.bridge?.steamBuildId })) };
}

// Report-dependent frozen blocks of a scene, derived from flags and blocks without mutating the scene.
export function frozenBlocksOf(sc) {
  const b = sc?.blocks || {};
  const widened = !!sc?.select_in?.widened_at_memory;
  const declared = Array.isArray(sc?.flags?.frozen_report_dependent) ? sc.flags.frozen_report_dependent : [];
  const set = new Set(declared);
  if (b.front) set.add('front');
  if (b.resultChain) set.add('resultChain');
  if (widened && b.index) set.add('index');
  if (widened && b.pf) set.add('pf');
  if (widened && b.recentGame) set.add('recentGame');
  return {
    declared: [...declared],
    front: set.has('front'),
    pf: set.has('pf'),
    recentGame: set.has('recentGame'),
    index: set.has('index'),
    resultChain: set.has('resultChain'),
    hasPfBlock: Boolean(b.pf),
  };
}

// ---------------------------------------------------------------- the memory cut to one scene
// The member's records with id <= mem_cut.lastId — mem_cut.file.lastId on the database path, the file index of that decision
// (rotated files first, as MemIndex reads them) in one events.jsonl, and the
// state the scene kept (known.json, memory.json, bases.json, exp_state play) beside it: a member folder as it was when the
// decision read it. Returns {root, dir, rows, missing_src} (rows: lines written) or null when cut/state is absent.
export function cutFolder(run, id, sc) {
  if (!sc?.mem_cut || !sc.mem_cut.world || !sc.mem_cut.member || !sc?.mem_state) return null;
  const { world, member } = sc.mem_cut, lastId = (sc.mem_cut.file || sc.mem_cut).lastId;
  const src = path.join(run, 'mem', world, member);
  const root = path.join(run, 'cut', id), dir = path.join(root, world, member);
  fs.rmSync(root, { recursive: true, force: true });
  fs.mkdirSync(dir, { recursive: true });
  const hasSrc = fs.existsSync(src);
  const files = hasSrc ? fs.readdirSync(src).filter((f) => /^events-.*\.jsonl$/.test(f)).sort().concat(fs.existsSync(path.join(src, 'events.jsonl')) ? ['events.jsonl'] : []) : [];
  const keep = [];
  for (const f of files) {
    for (const l of fs.readFileSync(path.join(src, f), 'utf8').split('\n')) {
      if (!l.trim()) continue;
      let e; try { e = JSON.parse(l); } catch { continue; }
      if (typeof e.id === 'number' && lastId != null && e.id <= lastId) keep.push(l.replace(/\r$/, ''));
    }
  }
  fs.writeFileSync(path.join(dir, 'events.jsonl'), keep.length ? keep.join('\n') + '\n' : '');
  const ms = sc.mem_state;
  if (ms.known_input) fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify(ms.known_input));
  if (ms.memory_json) fs.writeFileSync(path.join(dir, 'memory.json'), JSON.stringify(ms.memory_json));
  if (ms.travel) fs.writeFileSync(path.join(dir, 'travel-memory.json'), JSON.stringify(ms.travel));
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: ms.play }));
  if (ms.bases_json) fs.writeFileSync(path.join(root, world, 'bases.json'), JSON.stringify(ms.bases_json));
  return { root, dir, rows: keep.length, missing_src: !hasSrc };
}
