// front-default.test.mjs — the bridge enables the memory front by default.
// Check the startup messages for each way to disable the front. With no reports, the bridge skips
// the gate and query generation. Run: node test/front-default.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import net from 'node:net';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let checks = 0, fails = 0;
const ok = (c, msg, detail = '') => { checks++; if (!c) fails++; console.log(`  [${c ? 'OK' : 'FAIL'}] ${msg}${!c && detail ? ` — ${detail}` : ''}`); };
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'front-default-'));
fs.writeFileSync(path.join(T, 'fake.mjs'), 'export default async () => ({ ok: true, text: "{}", ms: 1 });\n');
const PORT = await new Promise((res, rej) => { const s = net.createServer(); s.unref(); s.on('error', rej); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); });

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
ok(/memory front ON/.test(d) && /per section by count/.test(d) && /front LLM /.test(d) && !/claude CLI /.test(d), 'default: memory front ON with count cap and front LLM status (no claude CLI)', d.slice(0, 400));
ok(/memory front off/.test(await startLine('env0', { env: { MEM_FRONT: '0' } })), 'env MEM_FRONT=0: off');
ok(/memory front off/.test(await startLine('cfgoff', { cfg: { memFront: false } })), 'config memFront:false: off');
ok(/memory front off/.test(await startLine('file', { off: true })), 'logs/mem-front.off: off');
fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
