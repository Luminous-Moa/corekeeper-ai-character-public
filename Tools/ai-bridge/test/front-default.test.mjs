// front-default.test.mjs — the memory front is on by default in the bridge (2026-11-17, user '기본 켬': memall with
// MEM_FRONT_NEW, the measured set of e2e-memall), and each off path still turns it off. Start lines only: no report is
// sent, so no Celeris or Opus call is made. Run: node test/front-default.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let checks = 0, fails = 0;
const ok = (c, msg, detail = '') => { checks++; if (!c) fails++; console.log(`  [${c ? 'OK' : 'FAIL'}] ${msg}${!c && detail ? ` — ${detail}` : ''}`); };
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'front-default-'));
fs.writeFileSync(path.join(T, 'fake.mjs'), 'export default async () => ({ ok: true, text: "{}", ms: 1 });\n');
const PORT = 8397;

async function startLine(name, { cfg = {}, env = {}, off = false } = {}) {
  const logs = path.join(T, `logs-${name}`); fs.mkdirSync(logs, { recursive: true });
  if (off) fs.writeFileSync(path.join(logs, 'mem-front.off'), '');
  const cfgFile = path.join(T, `config-${name}.json`);
  fs.writeFileSync(cfgFile, JSON.stringify({ aiPlayers: path.join(T, 'AIPlayers'), memSqlRead: 'off', ...cfg }));   // memsql 기본 켬: the files' path pinned (the front's own off paths)
  const base = { ...process.env }; delete base.MEM_FRONT; delete base.MEM_FRONT_NEW;
  const child = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], {
    env: { ...base, AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: String(PORT), AI_BRIDGE_CONFIG: cfgFile, AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), AI_BRIDGE_MEMBERS: 'claude', AI_BRIDGE_LOGS: logs, ...env },
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  let out = ''; child.stdout.on('data', (d) => (out += d)); child.stderr.on('data', (d) => (out += d));
  await new Promise((r) => { const t = setInterval(() => { if (out.includes('listening')) { clearInterval(t); r(); } }, 50); setTimeout(() => { clearInterval(t); r(); }, 15000); });
  child.kill(); await new Promise((r) => child.once('exit', r));
  return (out.match(/.*memory front.*/) || [''])[0];
}

const d = await startLine('default');
ok(/memory front ON/.test(d) && /MEM_FRONT_NEW on/.test(d) && /front LLM /.test(d) && !/claude CLI /.test(d), 'default: memory front ON with MEM_FRONT_NEW on and front LLM status (no claude CLI)', d.slice(0, 400));
ok(/memory front off/.test(await startLine('env0', { env: { MEM_FRONT: '0' } })), 'env MEM_FRONT=0: off');
ok(/memory front off/.test(await startLine('cfgoff', { cfg: { memFront: false } })), 'config memFront:false: off');
ok(/memory front off/.test(await startLine('file', { off: true })), 'logs/mem-front.off: off');
const n = await startLine('newoff', { env: { MEM_FRONT_NEW: '0' } });
ok(/memory front ON/.test(n) && !/MEM_FRONT_NEW on/.test(n), 'env MEM_FRONT_NEW=0: front on, the old cap path', n.slice(0, 200));
fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
