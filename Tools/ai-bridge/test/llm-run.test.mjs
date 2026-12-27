// llm/run.mjs without a model: the child's environment is the whitelist plus what the call adds (keys and tokens of the
// bridge's environment never reach it, one call's token never reaches another call), stdin arrives byte for byte, a
// child past its limit dies with its whole tree, a child whose pipes outlive the tree kill still ends the call once,
// an AbortSignal kills the tree, a limit that is not a positive finite number starts nothing, a child that ends before
// reading a large stdin does not crash the caller, a missing binary is spawnError. Fake children are node scripts.
// Run: node test/llm-run.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { run, childEnv, PASS_ENV } from '../llm/run.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'llm-run-test-'));
// the temporary folder goes even when the run stops early (a failed check that throws, Ctrl+C)
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));
process.env.AI_BRIDGE_HOME = T;
const NODE = process.execPath;
const script = (name, body) => { const f = path.join(T, name); fs.writeFileSync(f, body); return f; };
const alive = (pid) => { try { process.kill(pid, 0); return true; } catch { return false; } };
const waitDead = async (pids, ms = 5000) => { const t = Date.now() + ms; while (Date.now() < t && pids.some(alive)) await new Promise((r) => setTimeout(r, 100)); return !pids.some(alive); };
const pidsIn = (f) => (fs.existsSync(f) ? fs.readFileSync(f, 'utf8').split(/\s+/).filter(Boolean).map(Number) : []);

const SECRET = 'sk-ant-oat01-FAKE-run-test-0123456789abcdef';
const ENV_DUMP = script('env.mjs', 'process.stdout.write(JSON.stringify(process.env));');

// ---------------------------------------------------------------- 1. environment whitelist
{
  const parent = {
    ANTHROPIC_API_KEY: 'sk-ant-api-FAKE-parent-key-000000000000', ANTHROPIC_AUTH_TOKEN: 'fake-auth-token', CLAUDE_CODE_OAUTH_TOKEN: 'sk-ant-oat01-FAKE-parent-0000000000000000', OPENAI_API_KEY: 'sk-proj-FAKE-parent-0000000000000000',
    CLAUDE_CODE_ENTRYPOINT: 'cli', CLAUDECODE: '1', CODEX_HOME: 'C:/elsewhere/codex', CELERIS_API_KEY: 'fake-celeris', GEMINI_API_KEY: 'g', XAI_API_KEY: 'x',
    CLAUDE_CONFIG_DIR: 'C:/elsewhere/claude', ANTHROPIC_BASE_URL: 'http://evil', NODE_OPTIONS: '--require x',
    CLAUDE_CODE_GIT_BASH_PATH: 'C:/Git/bin/bash.exe', https_proxy: 'http://proxy:1', NODE_EXTRA_CA_CERTS: 'C:/ca.pem',
  };
  for (const k of PASS_ENV) if (process.env[k] != null && !(k in parent)) parent[k] = process.env[k];
  const pathKey = Object.keys(process.env).find((k) => k.toLowerCase() === 'path');
  parent[pathKey] = process.env[pathKey];
  const env = childEnv(parent, { CODEX_HOME: 'C:/home/codex-home' });
  const banned = ['ANTHROPIC_API_KEY', 'ANTHROPIC_AUTH_TOKEN', 'CLAUDE_CODE_OAUTH_TOKEN', 'OPENAI_API_KEY', 'CLAUDE_CODE_ENTRYPOINT', 'CLAUDECODE', 'CELERIS_API_KEY', 'GEMINI_API_KEY', 'XAI_API_KEY', 'CLAUDE_CONFIG_DIR', 'ANTHROPIC_BASE_URL', 'NODE_OPTIONS'];
  ok(banned.every((k) => !(k in env)), 'childEnv: keys, tokens, CLI markers and other homes of the parent are dropped', banned.filter((k) => k in env).join(','));
  ok(env.CODEX_HOME === 'C:/home/codex-home', 'childEnv: the way\'s own CODEX_HOME replaces the parent\'s');
  ok(env.CLAUDE_CODE_GIT_BASH_PATH && env.https_proxy === 'http://proxy:1' && env.NODE_EXTRA_CA_CERTS, 'childEnv: listed names pass (lower-case proxy too)');
  ok(env[pathKey] === process.env[pathKey], `childEnv: ${pathKey} passes as it is`);
  const env2 = childEnv({ Path: 'a', PATH: 'b' }, { path: 'c' });
  ok(JSON.stringify(env2) === JSON.stringify({ path: 'c' }), 'childEnv: an added name replaces every case of it');

  // through a real child: what the child process itself sees
  const r = await run({ bin: NODE, args: [ENV_DUMP], parentEnv: parent, addEnv: { TEST_CHILD_SECRET: SECRET, CLAUDE_CONFIG_DIR: path.join(T, 'claude-config') }, timeoutMs: 15000 });
  let seen = {}; try { seen = JSON.parse(r.out); } catch { /* */ }
  const up = (o) => new Set(Object.keys(o).map((k) => k.toUpperCase()));
  const S = up(seen);
  ok(r.code === 0 && S.size > 0, 'child ran and dumped its env', r.err.slice(0, 200));
  ok(banned.filter((k) => k !== 'CLAUDE_CONFIG_DIR').every((k) => !S.has(k)), 'child env: none of the dropped names');
  ok(seen.TEST_CHILD_SECRET === SECRET && seen.CLAUDE_CONFIG_DIR === path.join(T, 'claude-config'), 'child env: the call\'s own variables');
  // libuv puts a few required Windows variables back from the bridge's own environment when the block lacks them
  const LIBUV = ['HOMEDRIVE', 'HOMEPATH', 'LOGONSERVER', 'PATH', 'SYSTEMDRIVE', 'SYSTEMROOT', 'TEMP', 'USERDOMAIN', 'USERNAME', 'USERPROFILE', 'WINDIR'];
  const allowed = new Set([...PASS_ENV.map((k) => k.toUpperCase()), 'TEST_CHILD_SECRET', 'CLAUDE_CONFIG_DIR', ...LIBUV]);
  const extra = [...S].filter((k) => !allowed.has(k));
  ok(extra.length === 0, 'child env: nothing outside the whitelist, the call\'s variables and the libuv-required names', extra.join(','));

  // a second call (another way) does not see the first call's secret; the default parent is process.env
  process.env.ANTHROPIC_API_KEY = 'sk-ant-api-FAKE-process-env-000000000000';
  const r2 = await run({ bin: NODE, args: [ENV_DUMP], addEnv: { CODEX_HOME: path.join(T, 'codex-home') }, timeoutMs: 15000 });
  delete process.env.ANTHROPIC_API_KEY;
  ok(!r2.out.includes(SECRET) && !/TEST_CHILD_SECRET/i.test(r2.out), 'a second call does not get the first call\'s addEnv variable');
  ok(!/ANTHROPIC_API_KEY/i.test(r2.out) && r2.out.includes('codex-home'), 'default parent = process.env, still whitelisted');
}

// ---------------------------------------------------------------- 2. stdin byte for byte
{
  const ECHO = script('echo.mjs', "import crypto from 'node:crypto'; const h = crypto.createHash('sha256'); let n = 0; process.stdin.on('data', (d) => { h.update(d); n += d.length; }); process.stdin.on('end', () => process.stdout.write(n + ' ' + h.digest('hex')));");
  const turn = '한글 줄\r\nCRLF 줄\n' + '가나다라마바사 abc\r\n'.repeat(5000) + '끝';
  const b = Buffer.from(turn, 'utf8');
  const r = await run({ bin: NODE, args: [ECHO], stdin: turn, timeoutMs: 15000 });
  ok(b.length > 65536, `the turn is over 64 KB (${b.length} bytes)`);
  ok(r.out === `${b.length} ${crypto.createHash('sha256').update(b).digest('hex')}`, 'stdin: the child read the same bytes (Korean, CRLF, > 64 KB)', r.out);
  const OUT = script('out.mjs', "process.stdout.write(Buffer.from('답 ' + '가'.repeat(40000), 'utf8'));");
  const r2 = await run({ bin: NODE, args: [OUT], timeoutMs: 15000 });
  ok(r2.out === '답 ' + '가'.repeat(40000), 'stdout: multi-byte text split across chunks comes back whole');
}

// ---------------------------------------------------------------- 3. time limit: the whole tree dies
{
  const pidFile = path.join(T, 'tree.pids');
  const KID = script('kid.mjs', "setTimeout(() => {}, 60000);");
  const TREE = script('tree.mjs', `import { spawn } from 'node:child_process'; import fs from 'node:fs';
const k = spawn(process.execPath, [${JSON.stringify(KID)}], { stdio: 'inherit' });
fs.writeFileSync(${JSON.stringify(pidFile)}, process.pid + ' ' + k.pid); setTimeout(() => {}, 60000);`);
  const t0 = Date.now();
  const r = await run({ bin: NODE, args: [TREE], timeoutMs: 1500, graceMs: 3000 });
  const pids = pidsIn(pidFile);
  ok(r.timedOut && !r.aborted && r.code === null && !r.spawnError, 'time limit: timedOut, no exit code', JSON.stringify({ ...r, out: undefined, err: undefined }));
  ok(Date.now() - t0 < 6000, `time limit: the call ended soon after the limit (${Date.now() - t0} ms)`);
  ok(pids.length === 2 && await waitDead(pids), 'time limit: the child and its grandchild are both gone', pids.join(','));
}

// ---------------------------------------------------------------- 4. 'close' never comes: still one result
{
  const pidFile = path.join(T, 'orphan.pid');
  const HOLD = script('hold.mjs', `import fs from 'node:fs'; fs.writeFileSync(${JSON.stringify(pidFile)}, String(process.pid)); setTimeout(() => {}, 20000);`);
  const MID = script('mid.mjs', `import { spawn } from 'node:child_process';
spawn(process.execPath, [${JSON.stringify(HOLD)}], { stdio: 'inherit', detached: true }).unref(); process.exit(0);`);
  const TOP = script('top.mjs', `import { spawn } from 'node:child_process';
spawn(process.execPath, [${JSON.stringify(MID)}], { stdio: 'inherit' }); setTimeout(() => {}, 60000);`);
  let calls = 0;
  const t0 = Date.now();
  const p = run({ bin: NODE, args: [TOP], timeoutMs: 1500, graceMs: 1000 });
  p.then(() => calls++);
  const r = await p;
  await new Promise((res) => setTimeout(res, 300));
  const orphan = pidsIn(pidFile);
  ok(orphan.length === 1 && alive(orphan[0]), 'the grandchild outside the tree is still alive after the kill (holds the pipes)');
  ok(r.timedOut && r.noClose && calls === 1, `no 'close': the call ended once, noClose (${Date.now() - t0} ms)`, JSON.stringify({ ...r, out: undefined, err: undefined }));
  for (const pid of orphan) try { process.kill(pid); } catch { /* */ }
}

// ---------------------------------------------------------------- 4b. the child ends in time, a grandchild holds the pipes past the limit
{
  const pidFile = path.join(T, 'late.pid');
  const HOLD2 = script('hold2.mjs', `import fs from 'node:fs'; fs.writeFileSync(${JSON.stringify(pidFile)}, String(process.pid)); setTimeout(() => {}, 4000);`);
  const EARLY = script('early.mjs', `import { spawn } from 'node:child_process';
spawn(process.execPath, [${JSON.stringify(HOLD2)}], { stdio: 'inherit', detached: true }).unref();
process.stdout.write('answer'); setTimeout(() => process.exit(0), 100);`);
  const r = await run({ bin: NODE, args: [EARLY], timeoutMs: 800, graceMs: 2000 });
  ok(r.code === 0 && r.out === 'answer' && !r.timedOut && r.noClose, 'exited in time with its answer, pipes held past the limit: code 0, not a time-out', JSON.stringify({ ...r, err: undefined }));
  for (const pid of pidsIn(pidFile)) try { process.kill(pid); } catch { /* */ }
}

// ---------------------------------------------------------------- 5. AbortSignal
{
  const pidFile = path.join(T, 'abort.pids');
  const KID = script('kid2.mjs', "setTimeout(() => {}, 60000);");
  const TREE = script('tree2.mjs', `import { spawn } from 'node:child_process'; import fs from 'node:fs';
const k = spawn(process.execPath, [${JSON.stringify(KID)}], { stdio: 'inherit' });
fs.writeFileSync(${JSON.stringify(pidFile)}, process.pid + ' ' + k.pid); setTimeout(() => {}, 60000);`);
  const ac = new AbortController();
  const p = run({ bin: NODE, args: [TREE], timeoutMs: 30000, signal: ac.signal, graceMs: 3000 });
  const t = Date.now() + 5000; while (pidsIn(pidFile).length < 2 && Date.now() < t) await new Promise((res) => setTimeout(res, 50));
  ac.abort();
  const r = await p;
  ok(r.aborted && !r.timedOut && r.code === null, 'abort: aborted, not timedOut');
  ok(await waitDead(pidsIn(pidFile)), 'abort: the whole tree is gone');
  const marker = path.join(T, 'started.txt');
  const MARK = script('mark.mjs', `import fs from 'node:fs'; fs.writeFileSync(${JSON.stringify(marker)}, 'x');`);
  const r2 = await run({ bin: NODE, args: [MARK], timeoutMs: 5000, signal: AbortSignal.abort() });
  await new Promise((res) => setTimeout(res, 300));
  ok(r2.aborted && !fs.existsSync(marker), 'an already aborted signal starts nothing');
}

// ---------------------------------------------------------------- 6. limits that are not positive finite numbers
{
  const marker = path.join(T, 'started2.txt');
  const MARK = script('mark2.mjs', `import fs from 'node:fs'; fs.writeFileSync(${JSON.stringify(marker)}, 'x');`);
  for (const ms of [NaN, 0, -5, Infinity, null, '1000']) {
    const r = await run({ bin: NODE, args: [MARK], timeoutMs: ms });
    ok(r.spawnError === '시간 한도가 올바르지 않음' && r.code === null, `timeoutMs ${String(ms)}: spawnError, nothing started`);
  }
  await new Promise((res) => setTimeout(res, 300));
  ok(!fs.existsSync(marker), 'no child ran for any of them');
  const free = await run({ bin: NODE, args: [MARK] });
  ok(free.code === 0 && fs.existsSync(marker), 'no limit given: it runs');
}

// ---------------------------------------------------------------- 7. a child that does not read its stdin; a missing binary
{
  let died = null; const onErr = (e) => { died = e; };
  process.on('uncaughtException', onErr);
  const QUIT = script('quit.mjs', 'process.exit(3);');
  const r = await run({ bin: NODE, args: [QUIT], stdin: '가'.repeat(200000), timeoutMs: 10000 });
  await new Promise((res) => setTimeout(res, 300));
  process.off('uncaughtException', onErr);
  ok(!died && r.code === 3 && !r.timedOut, 'a 600 KB stdin to a child that exits at once: no crash, its exit code', died ? String(died) : '');
  const r2 = await run({ bin: path.join(T, 'no-such.exe'), addEnv: { TEST_CHILD_SECRET: SECRET }, timeoutMs: 5000 });
  ok(typeof r2.spawnError === 'string' && r2.spawnError.length > 0 && r2.code === null, 'missing binary: spawnError', r2.spawnError);
  ok(!JSON.stringify(r2).includes(SECRET), 'missing binary: the call\'s token is not in the result');
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `LLM RUN: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
