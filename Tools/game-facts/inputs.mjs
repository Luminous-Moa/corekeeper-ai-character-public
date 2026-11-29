// Shared input lookup of Tools/game-facts (build.mjs, coverage.mjs): the eight extraction bundles and the game dump.
// The extraction JSON is the source of the values (연결-설계.md 1절); nothing here edits it.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

export const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');

// bundle key → file name (공통지침.md 5절; the monster attacks: 추출지침.md 6절)
export const BUNDLES = {
  attacks: 'monster-attacks.json',
  special: '몬스터-특수공격.json',
  behaviour: '몬스터-행동.json',
  tiles: '환경-타일.json',
  farming: '농사-생물.json',
  items: '아이템-사용.json',
  base: '설치물-기지.json',
  damage: '피해-계산.json',
};

// where the extraction lives when no --facts / GAME_FACTS is given (the work session's folder, outside the repository)
const DEFAULT_FACTS = ['C:/Dev/.head/sessions/코어키퍼-AI-캐릭터/work/2026-11/2026-11-10-정보추출', 'C:/Dev/.head/sessions/코어키퍼-AI-캐릭터/work/2026-11/2026-11-10-몬스터공격값'];

export function args(argv) {
  const facts = []; let dump = null, out = null; const flags = new Set();
  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === '--facts') facts.push(argv[++i]);
    else if (argv[i] === '--dump') dump = argv[++i];
    else if (argv[i] === '--out') out = argv[++i];
    else if (argv[i].startsWith('--')) flags.add(argv[i]);
  }
  return { facts, dump, out, flags };
}

// each --facts folder is a bundle folder or a folder that holds bundle folders (two levels are searched)
function findBundles(dirs) {
  const found = {};
  const want = new Map(Object.entries(BUNDLES).map(([k, f]) => [f, k]));
  const visit = (dir, depth) => {
    let list; try { list = fs.readdirSync(dir, { withFileTypes: true }); } catch { return; }
    list.sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0));
    for (const e of list) {
      const p = path.join(dir, e.name);
      if (e.isFile() && want.has(e.name)) { const k = want.get(e.name); if (found[k] && path.resolve(found[k]) !== path.resolve(p)) throw Error(`bundle ${e.name} found twice: ${found[k]} and ${p}`); found[k] = p; }
      else if (e.isDirectory() && depth < 2) visit(p, depth + 1);
    }
  };
  for (const d of dirs) visit(d, 0);
  return found;
}

function mainWorktree() {
  try {
    const common = execFileSync('git', ['-C', ROOT, 'rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim();
    return path.dirname(common);
  } catch { return null; }
}

// the dump: --dump, then KG_DATA, this worktree's Tools/knowledge/data, the main worktree's (data/ is outside git)
function findDump(explicit) {
  if (explicit) return fs.existsSync(explicit) ? explicit : null;
  const roots = [process.env.KG_DATA, path.join(ROOT, 'Tools/knowledge/data')];
  const main = mainWorktree(); if (main) roots.push(path.join(main, 'Tools/knowledge/data'));
  for (const r of roots) {
    if (!r) continue;
    try {
      const cur = fs.readFileSync(path.join(r, 'current.txt'), 'utf8').trim();
      const p = path.join(r, cur, 'dump.json');
      if (fs.existsSync(p)) return p;
    } catch { /* next */ }
  }
  return null;
}

const sha = buf => crypto.createHash('sha256').update(buf).digest('hex');
// both dumps carry Infinity / NaN (공통지침.md 2절)
const parseLoose = s => JSON.parse(s.replace(/([:\[,]\s*)-?(?:Infinity|NaN)(?=\s*[,}\]])/g, '$1null'));

/**
 * A skip is only "the extraction is not on this machine": nothing was named (no --facts, GAME_FACTS, --dump) and none
 * of the default folders exists. Anything else that is missing — one bundle, a named path that is wrong, the dump —
 * is a failure.
 */
export const isSkip = (explicit, anyDefaultFolder) => !explicit && !anyDefaultFolder;

/**
 * Loads every input. Returns { skip: true, dirs } when the extraction is not on this machine (isSkip), throws when an
 * input is missing otherwise, else { bundles: {key: json}, dump, files: {name: {path, sha256}}, dirs }.
 */
export function load(a) {
  const explicit = a.facts.length > 0 || !!process.env.GAME_FACTS || !!a.dump;
  const dirs = a.facts.length ? a.facts : process.env.GAME_FACTS ? process.env.GAME_FACTS.split(';').filter(Boolean) : DEFAULT_FACTS;
  if (isSkip(explicit, dirs.some(d => fs.existsSync(d)))) return { skip: true, dirs };
  const found = findBundles(dirs);
  const missing = Object.entries(BUNDLES).filter(([k]) => !found[k]).map(([, f]) => f);
  const dumpPath = findDump(a.dump);
  if (!dumpPath) missing.push(a.dump ? `dump.json (--dump ${a.dump} is not there)` : 'dump.json (--dump, KG_DATA or Tools/knowledge/data)');
  if (missing.length) throw Error(`input missing: ${missing.join(', ')} (looked under ${dirs.join(' ; ')})`);
  const bundles = {}, files = {};
  for (const [k, p] of Object.entries(found)) {
    const buf = fs.readFileSync(p);
    bundles[k] = JSON.parse(buf.toString('utf8'));
    files[BUNDLES[k]] = { path: p, sha256: sha(buf) };
  }
  const dbuf = fs.readFileSync(dumpPath);
  files['dump.json'] = { path: dumpPath, sha256: sha(dbuf) };
  const dump = parseLoose(dbuf.toString('utf8'));
  // the same build: every bundle records the dump it was checked against
  const stale = Object.entries(bundles).filter(([, j]) => j.inputs && j.inputs['dump.json'] && j.inputs['dump.json'] !== files['dump.json'].sha256).map(([k]) => BUNDLES[k]);
  if (stale.length) throw Error(`dump.json (${dumpPath}) is not the dump these bundles were extracted with: ${stale.join(', ')}`);
  return { bundles, dump, files, dirs };
}

export const key = (id, v) => `${id}:${v}`;

/** (id:var) keys that have more than one source object: values are never picked for these (연결-설계.md 3.3). */
export function duplicateKeys(bundles) {
  const dup = new Map();   // key → number of sources (the largest any bundle reports)
  const bump = (k, n) => dup.set(k, Math.max(dup.get(k) || 0, n));
  for (const j of Object.values(bundles)) {
    const count = new Map(); const flagged = new Set();
    for (const o of j.objects || []) { const k = key(o.id, o.var); count.set(k, (count.get(k) || 0) + 1); if (o.duplicateKey) flagged.add(k); }
    for (const [k, n] of count) if (n > 1 || flagged.has(k)) bump(k, Math.max(n, 2));
    for (const u of j.unresolved || []) if (u.reason === 'duplicate_object_key') { const m = /가 (\d+)개/.exec(u.detail || ''); bump(key(u.id, u.var), m ? +m[1] : 2); }
  }
  return dup;
}
