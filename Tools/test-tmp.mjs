// test-tmp.mjs — the tests' temporary folders, all under <OS temp>/ck-test-tmp.
// mkTemp(prefix) makes one. When the process exits with code 0 and KEEP is not set, every folder made is removed; else
// they are kept and each is named on stderr ("[temp kept] <path>"). Only stderr: gates.sh reads the tests' stdout.
// Tools/core-tests/gates.sh removes the folders under ck-test-tmp older than 48 hours (killed runs, kept folders).
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

export const TEST_TMP = path.join(os.tmpdir(), 'ck-test-tmp');
const made = [];
const say = (line) => { try { fs.writeSync(2, line + '\n'); } catch { /* no stderr */ } };

function atExit(code) {
  const keep = code !== 0 || !!process.env.KEEP;
  for (const d of made) {
    if (!fs.existsSync(d)) continue;
    if (keep) { say(`[temp kept] ${d}`); continue; }
    try { fs.rmSync(d, { recursive: true, force: true, maxRetries: 5, retryDelay: 50 }); }
    catch (e) { say(`[temp not removed] ${d}: ${e.message}`); }
  }
}

export function mkTemp(prefix) {
  fs.mkdirSync(TEST_TMP, { recursive: true });
  const d = fs.mkdtempSync(path.join(TEST_TMP, prefix));
  if (made.length === 0) process.on('exit', atExit);
  made.push(d);
  return d;
}
