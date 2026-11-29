// core-build.mjs — one build of Tools/core-tests for the node tests that run its DLL (기억 SQLite 단계 B0a, 2026-11-23;
// design work/2026-11/2026-11-16-기억조회이전/design.md 10.1, design-v3.md 4.1). memdb.test.mjs and memdb-catalog.test.mjs
// each ran `dotnet build` of the same project; run at the same time they raced for the same output folder (bin/obj) and one
// of them failed now and then. Now both call buildCoreTests() here:
//  - CORE_TESTS_BUILT=1 (gates.sh sets it after its core-tests gate, which built the project with `dotnet run`): no build
//  - else a lock: a folder made with mkdir in the OS temp folder, one per project folder (worktrees do not wait for each
//    other). Waited for at most LOCK_WAIT_MS (60 s); a lock folder older than STALE_MS (5 min) was left by a dead process
//    and is taken over
//  - under the lock: no build when the last build is newer than every input (.cs under Tools/core-tests and
//    Assets/AIPlayerSpike/Scripts — the project links Core/ and AIExpCore.cs, and its SrcCut step reads brain files —, the
//    .csproj). "The last build" is the newer of the DLL and a stamp this helper writes with the time its build began (MSBuild
//    leaves the DLL as it is when no compile input changed, so the DLL's time alone would ask for a build every run)
// Synchronous (the tests call it at their top before anything else). Returns the DLL path; throws when the build fails.
import { execFileSync } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
export const ROOT = path.resolve(HERE, '..', '..', '..');
export const PROJ = path.join(ROOT, 'Tools', 'core-tests');
export const DLL = path.join(PROJ, 'bin', 'Release', 'net10.0', 'CoreTests.dll');
const STAMP = path.join(PROJ, 'bin', 'Release', 'net10.0', 'core-build.stamp');
export const LOCK_WAIT_MS = 60000, STALE_MS = 5 * 60000;

export function lockPath(proj = PROJ) {
  const h = crypto.createHash('sha1').update(path.resolve(proj).toLowerCase()).digest('hex').slice(0, 12);
  return path.join(os.tmpdir(), `core-tests-build-${h}.lock`);
}

const sleepSync = (ms) => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms);
const mtime = (p) => { try { return fs.statSync(p).mtimeMs; } catch { return -1; } };

// the newest input (ms); bin / obj / node_modules and dot folders are not inputs. Review S7: every file under
// Tools/core-tests/fixtures too (copied to the output by the build: a changed fixture needs a build)
function newestInput() {
  let max = mtime(path.join(PROJ, 'CoreTests.csproj'));
  const walk = (dir, any = false) => {
    let list; try { list = fs.readdirSync(dir, { withFileTypes: true }); } catch { return; }
    for (const e of list) {
      if (e.isDirectory()) { if (!/^(bin|obj|node_modules|\..*)$/.test(e.name)) walk(path.join(dir, e.name), any || (dir === PROJ && e.name === 'fixtures')); }
      else if (any || e.name.endsWith('.cs')) max = Math.max(max, mtime(path.join(dir, e.name)));
    }
  };
  walk(PROJ);
  walk(path.join(ROOT, 'Assets', 'AIPlayerSpike', 'Scripts'));
  return max;
}

export function fresh() {
  const dll = mtime(DLL);
  return dll >= 0 && Math.max(dll, mtime(STAMP)) > newestInput();
}

// opts (tests): lock, waitMs, staleMs, build (the build step), log
export function buildCoreTests(opts = {}) {
  if (process.env.CORE_TESTS_BUILT === '1' && !opts.lock) return DLL;
  const lock = opts.lock || lockPath();
  const waitMs = opts.waitMs ?? LOCK_WAIT_MS, staleMs = opts.staleMs ?? STALE_MS;
  const build = opts.build || (() => execFileSync('dotnet', ['build', '-c', 'Release', '-nologo', '-v', 'q', PROJ], { stdio: 'ignore' }));
  const isFresh = opts.fresh || fresh;
  const t0 = Date.now();
  for (;;) {
    try { fs.mkdirSync(lock); break; }
    catch (e) {
      if (e.code !== 'EEXIST') throw e;
      const age = Date.now() - mtime(lock);
      if (mtime(lock) >= 0 && age > staleMs) {
        // a dead holder: take it over. Review S7: by a rename (only one of several waiters gets the old folder), then a look
        // at what was taken: a folder made just now (another waiter took the old one over and locked again between our look
        // and our rename) is put back, and we wait
        const aside = `${lock}.stale-${process.pid}-${Date.now()}`;
        try { fs.renameSync(lock, aside); } catch { sleepSync(50); continue; }
        if (Date.now() - mtime(aside) <= staleMs) { try { fs.renameSync(aside, lock); } catch { try { fs.rmdirSync(aside); } catch {} } sleepSync(100); continue; }
        try { fs.rmdirSync(aside); } catch {}
        opts.log?.(`core-build: a lock ${Math.round(age / 1000)} s old taken over (${lock})`);
        continue;
      }
      if (Date.now() - t0 > waitMs) throw new Error(`core-build: the build lock ${lock} was held for more than ${Math.round(waitMs / 1000)} s`);
      sleepSync(100);
    }
  }
  try {
    if (isFresh()) return DLL;
    const began = new Date();
    build();
    if (!opts.build) { try { fs.writeFileSync(STAMP, began.toISOString()); fs.utimesSync(STAMP, began, began); } catch {} }
    return DLL;
  } finally {
    try { fs.rmdirSync(lock); } catch {}
  }
}
