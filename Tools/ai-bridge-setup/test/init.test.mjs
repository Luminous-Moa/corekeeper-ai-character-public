// setup.mjs init with a stand-in npm (test/fake-npm.mjs; nothing is downloaded) in a temporary setup folder and
// AI_BRIDGE_HOME: npm ci with the pinned flags, on the short PATH (node's folder and Windows' own), in the setup folder;
// the bridge home's folders and an empty config.json; a claude.exe left as npm's placeholder gets claude's install
// script once more on the short PATH, and stays an error with what to check when that does not help; a failed npm ci
// shows its tail; any platform but Windows x64 stops first.
// Run: node test/init.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url)), SETUP = path.join(HERE, '..');
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'setup-init-test-'));
// the temporary folder goes even when the run stops early (a failed check that throws, Ctrl+C)
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));
delete process.env.AI_BRIDGE_CONFIG;   // a developer shell's real config is never written by these tests
process.env.AI_BRIDGE_HOME = path.join(T, 'home');
const { makeCtx, shortPath } = await import('../setup/common.mjs');
const { main } = await import('../setup.mjs');
const { NPM_ARGS, BRIDGE_UP, bridgeUpMsg, bridgeUp } = await import('../setup/init.mjs');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const NPM = [process.execPath, path.join(HERE, 'fake-npm.mjs')];

// the test's environment: never a real AI_BRIDGE_CONFIG of the developer's shell
const ENV = (home) => { const e = { ...process.env, AI_BRIDGE_HOME: home }; for (const k of Object.keys(e)) if (k.toLowerCase() === 'ai_bridge_config') delete e[k]; return e; };
let n = 0;
async function initIn(mode, over = {}, args = []) {
  const dir = path.join(T, `setup${++n}`), home = path.join(T, `home${n}`);
  fs.mkdirSync(dir, { recursive: true });
  for (const f of ['package.json', 'tested-versions.json']) fs.copyFileSync(path.join(SETUP, f), path.join(dir, f));
  fs.writeFileSync(path.join(dir, 'fake-npm-mode.txt'), mode);
  const lines = [];
  process.env.npm_config_ignore_scripts = 'true';   // in the bridge's own environment: run() must not pass it on
  const code = await main(['init', ...args], makeCtx({ env: ENV(home), home, setupDir: dir, npm: NPM, out: (l) => lines.push(l), bridgeUp: async () => false, ...over }));
  delete process.env.npm_config_ignore_scripts;
  return { code, lines, dir, home, rec: (() => { try { return JSON.parse(fs.readFileSync(path.join(dir, 'fake-npm.json'), 'utf8')); } catch { return null; } })() };
}

{
  const r = await initIn('ok');
  ok(r.code === 0 && r.lines.at(-1).startsWith('init 끝.'), 'init: ends with "init 끝."', r.lines.join(' | '));
  ok(JSON.stringify(r.rec.argv) === JSON.stringify(NPM_ARGS) && JSON.stringify(NPM_ARGS) === JSON.stringify(['ci', '--omit=dev', '--include=optional', '--ignore-scripts=false', '--no-audit', '--no-fund']), 'npm ci with the pinned flags (scripts and optional packages forced on)');
  ok(r.rec.PATH === shortPath(process.env) && r.rec.PATH.split(';').length === 4 && r.rec.PATH.startsWith(path.dirname(process.execPath)), 'npm ran on the short PATH, node\'s folder first', r.rec.PATH);
  ok(r.rec.npm_config.length === 0, 'npm_config_* of the parent (here ignore_scripts=true) does not reach npm');
  ok(['claude-config', 'codex-home', 'work'].every((d) => fs.existsSync(path.join(r.home, d))) && fs.readFileSync(path.join(r.home, 'config.json'), 'utf8') === '{}\n', 'the bridge home: three folders and an empty config.json');
  ok(r.lines.some((l) => /allowScripts|설치 스크립트 허용/.test(l)), 'npm\'s allowScripts warning is mentioned');
  ok(r.lines.some((l) => /^claude: \d/.test(l)) && r.lines.some((l) => /^codex: \d/.test(l)), 'both binaries found with a version');
  fs.writeFileSync(path.join(r.home, 'config.json'), '{"memTime":true}');
  const again = await main(['init', '--skip-npm'], makeCtx({ env: ENV(r.home), home: r.home, setupDir: r.dir, out: () => {} }));
  ok(again === 0 && fs.readFileSync(path.join(r.home, 'config.json'), 'utf8') === '{"memTime":true}', 'init again (--skip-npm): an existing config.json is kept');
}
{
  const r = await initIn('shell');
  ok(r.code === 0 && r.lines.some((l) => /껍데기뿐이라 claude의 설치 스크립트를 한 번 더/.test(l)), 'a placeholder claude.exe: install.cjs run once more, then fine', r.lines.join(' | '));
  ok(fs.readFileSync(path.join(r.dir, 'node_modules', '@anthropic-ai', 'claude-code', 'install-path.txt'), 'utf8') === shortPath(process.env), 'install.cjs ran on the short PATH');
  const s = await initIn('noinstall');
  ok(s.code === 1 && s.lines.some((l) => /^claude: 설치 스크립트를 다시 돌려도 실행 파일이 연결되지 않음\(exit 0\)/.test(l)) && !s.lines.some((l) => /npm config/.test(l)), 'still a placeholder: exit 1 saying the install script did not help, no advice to change npm settings', s.lines.join(' | '));
  const up = await initIn('ok', { bridgeUp: async () => true });
  ok(up.code === 1 && up.lines.join() === BRIDGE_UP && up.rec === null, 'a bridge answering on its port: init stops before npm ci', up.lines.join(' | '));
  const f = await initIn('fail');
  ok(f.code === 1 && f.lines.some((l) => /npm ci 실패\(exit 1\)/.test(l)) && f.lines.some((l) => /E404/.test(l)), 'npm ci failing: exit 1 with its tail');
  const a = await initIn('ok', { platform: { platform: 'win32', arch: 'arm64' } });
  ok(a.code === 1 && a.rec === null && a.lines[0] === '지원하지 않는 플랫폼(win32-arm64) — Windows x64만 지원', 'Windows on ARM: stops before npm', a.lines.join(' | '));
}

{
  const http = await import('node:http');
  let mode = 'bridge-ok';
  const srv = http.createServer((q, s) => {
    if (mode === '404') { s.writeHead(404); s.end('not found'); return; }
    if (mode === 'other-json') { s.writeHead(200, { 'Content-Type': 'application/json' }); s.end('{"hello":"world"}'); return; }
    s.writeHead(200, { 'Content-Type': 'application/json' });
    s.end(JSON.stringify({ ok: mode === 'bridge-ok', members: { claude: { ok: mode === 'bridge-ok' } }, busy: [] }));
  });
  await new Promise((r) => srv.listen(0, '127.0.0.1', r));
  const port = srv.address().port;
  const healthUrl = `http://127.0.0.1:${port}/v1/health`;
  ok(await bridgeUp(healthUrl) === true, 'bridgeUp: real bridge ok:true → true');
  mode = 'bridge-login';
  ok(await bridgeUp(healthUrl) === true, 'bridgeUp: real bridge ok:false (pre-login) → true');
  mode = '404';
  ok(await bridgeUp(healthUrl) === false, 'bridgeUp: another HTTP server 404 → false');
  mode = 'other-json';
  ok(await bridgeUp(healthUrl) === false, 'bridgeUp: non-bridge 200 JSON → false');

  // init blocks when config.port has a running bridge (and reports that port) and proceeds when another server returns 404
  const cfgHome = path.join(T, 'home-port-check');
  fs.mkdirSync(cfgHome, { recursive: true });
  fs.writeFileSync(path.join(cfgHome, 'config.json'), JSON.stringify({ port }) + '\n');
  const setupDir = path.join(T, 'setup-port-check');
  fs.mkdirSync(setupDir, { recursive: true });
  for (const f of ['package.json', 'tested-versions.json']) fs.copyFileSync(path.join(SETUP, f), path.join(setupDir, f));
  fs.writeFileSync(path.join(setupDir, 'fake-npm-mode.txt'), 'ok');

  mode = 'bridge-ok';
  const linesUp = [];
  const rcUp = await main(['init'], makeCtx({ env: ENV(cfgHome), home: cfgHome, setupDir, npm: NPM, out: (l) => linesUp.push(l) }));
  ok(rcUp === 1 && linesUp.join('|') === bridgeUpMsg(port) && !fs.existsSync(path.join(setupDir, 'fake-npm.json')),
    'init: running bridge on config.port stops before npm ci with that port', linesUp.join(' | '));

  mode = '404';
  const lines404 = [];
  const rc404 = await main(['init'], makeCtx({ env: ENV(cfgHome), home: cfgHome, setupDir, npm: NPM, out: (l) => lines404.push(l) }));
  ok(rc404 === 0 && fs.existsSync(path.join(setupDir, 'fake-npm.json')),
    'init: unrelated HTTP 404 on configured port does not block init', lines404.join(' | '));

  await new Promise((r) => srv.close(r));
  ok(await bridgeUp(healthUrl) === false, 'bridgeUp: nothing on the port → false');
}

// 5. Steam Workshop setupDir installs node_modules into <bridgeHome>/deps so Workshop updates never wipe it
{
  const wsHome = path.join(T, 'ws-home');
  const wsSetup = path.join(T, 'steamapps', 'workshop', 'content', '1621690', '3857687446', 'Tools', 'ai-bridge-setup');
  fs.mkdirSync(wsSetup, { recursive: true });
  for (const f of ['package.json', 'package-lock.json', 'tested-versions.json']) {
    const src = path.join(SETUP, f);
    if (fs.existsSync(src)) fs.copyFileSync(src, path.join(wsSetup, f));
  }
  const depsDir = path.join(wsHome, 'deps');
  fs.mkdirSync(depsDir, { recursive: true });
  fs.writeFileSync(path.join(depsDir, 'fake-npm-mode.txt'), 'ok');
  const wsLines = [];
  const rcWs = await main(['init'], makeCtx({ env: ENV(wsHome), home: wsHome, setupDir: wsSetup, npm: NPM, bridgeUp: async () => false, out: (l) => wsLines.push(l) }));
  ok(rcWs === 0 && !fs.existsSync(path.join(wsSetup, 'node_modules')) && fs.existsSync(path.join(depsDir, 'node_modules')),
    'init: Steam Workshop setupDir installs node_modules under <home>/deps without touching Workshop folder', wsLines.join(' | '));
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `SETUP INIT: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
