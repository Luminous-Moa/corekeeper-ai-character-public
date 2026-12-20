// llm/claude-cli.mjs and llm/codex-cli.mjs with stand-in CLIs (test/fake-cli/*.mjs run by node; no real CLI, no model):
// the argument lists word for word, each child's environment (its own folders, the token only in the claude child,
// nothing of the parent's keys or homes), the brief and the turn byte for byte (Korean, CRLF, over 64 KB), results and
// failures (expired token, usage limit, overload, no JSON, empty, a 401 / limit / disconnect event, no answer file, a
// crash, the time limit) as the layer's error word with a detail protocol.cliErr reads as meant and the chat line within
// 80, auth / login status, versions, where the binaries are looked for, the codex helper folder count.
// Run: node test/llm-cli.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { cliErr } from '../protocol.mjs';
import * as C from '../llm/claude-cli.mjs';
import * as X from '../llm/codex-cli.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'llm-cli-test-'));
// the temporary folder goes even when the run stops early (a failed check that throws, Ctrl+C)
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));
process.env.AI_BRIDGE_HOME = T;
Object.assign(process.env, { ANTHROPIC_API_KEY: 'sk-ant-api03-FAKE-parent-0000000000', OPENAI_API_KEY: 'sk-proj-FAKE-parent-000000000000000000', CODEX_HOME: 'C:/elsewhere/codex', CLAUDE_CONFIG_DIR: 'C:/elsewhere/claude', CLAUDECODE: '1' });
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const sha = (s) => crypto.createHash('sha256').update(s, 'utf8').digest('hex');
const CLAUDE = [process.execPath, path.join(HERE, 'fake-cli', 'claude.mjs')], CODEX = [process.execPath, path.join(HERE, 'fake-cli', 'codex.mjs')];
const TOKEN = 'sk-ant-oat01-FAKEcli_test_token_0123456789abcdefABCDEF';
let n = 0;
const callDir = () => { const d = path.join(T, 'work', `c${++n}`); fs.mkdirSync(d, { recursive: true }); return d; };
const SYSTEM = '# 브리프\r\n' + '규칙 가나다 줄\r\n'.repeat(3000) + '끝', TURN = '## 지금\n' + '보고 라마바 줄\r\n'.repeat(3000) + '마지막';
const claude = (o = {}) => C.call({ bin: CLAUDE, model: 'claude-sonnet-5-5', effort: 'low', system: SYSTEM, turn: TURN, timeoutMs: 15000, cwd: callDir(), home: T, token: TOKEN, ...o });
const codex = (o = {}) => X.call({ bin: CODEX, model: 'gpt-6.1-terra', effort: 'low', system: SYSTEM, turn: TURN, timeoutMs: 15000, cwd: callDir(), home: T, ...o });
const chatLine = (r) => `${r.error}: ${r.detail}`;

// ---------------------------------------------------------------- 1. arguments
ok(JSON.stringify(C.claudeArgs({ model: 'M', effort: 'E', sysFile: 'S' })) === JSON.stringify(['-p', '--model', 'M', '--tools', '', '--strict-mcp-config', '--no-session-persistence', '--setting-sources', '', '--system-prompt-file', 'S', '--effort', 'E', '--output-format', 'json']), 'claude args word for word (--tools "" and --setting-sources "" as empty words)');
const XA = X.codexArgs({ model: 'M', effort: 'E', outFile: 'O' });
ok(JSON.stringify(XA) === JSON.stringify(['exec', '-m', 'M', '-c', 'model_reasoning_effort="E"', '--skip-git-repo-check', '--ignore-user-config', '--ephemeral', '-s', 'read-only', '--disable', 'shell_tool', '--disable', 'computer_use', '--disable', 'browser_use', '--disable', 'apps', '-c', 'web_search="disabled"', '-c', 'windows.sandbox="unelevated"', '-c', 'skills.include_instructions=false', '-c', 'skills.bundled.enabled=false', '-c', 'include_permissions_instructions=false', '-c', 'include_collaboration_mode_instructions=false', '-c', 'include_environment_context=false', '-c', 'include_apps_instructions=false', '-c', 'project_doc_max_bytes=0', '--color', 'never', '--json', '-o', 'O', '-']), 'codex args word for word');
const seven = ['skills.include_instructions=false', 'skills.bundled.enabled=false', 'include_permissions_instructions=false', 'include_collaboration_mode_instructions=false', 'include_environment_context=false', 'include_apps_instructions=false', 'project_doc_max_bytes=0'];
ok(seven.every((k) => XA[XA.indexOf(k) - 1] === '-c'), 'codex: the seven -c keys that keep its prompt pure');

// ---------------------------------------------------------------- 2-3. a call: what the child got
{
  const r = await claude();
  const g = JSON.parse(r.text || '{}');
  ok(r.ok && r.error === null && JSON.stringify(g.argv) === JSON.stringify(C.claudeArgs({ model: 'claude-sonnet-5-5', effort: 'low', sysFile: path.join(g.cwd, 'system.md') })), 'claude: the child got those arguments, the brief file in its call folder', r.detail);
  ok(g.sys === sha(SYSTEM) && g.turn === sha(TURN) && Buffer.byteLength(TURN) > 65536, 'claude: brief file = system, stdin = turn, byte for byte (Korean, CRLF, > 64 KB)');
  ok(g.CLAUDE_CONFIG_DIR === path.join(T, 'claude-config') && g.TTL === '5m' && g.DISABLE_UPDATES === '1' && g.token === sha(TOKEN), 'claude env: its own config folder, cache 5m, DISABLE_UPDATES=1, the token');
  ok(!g.names.some((k) => /^(ANTHROPIC_|OPENAI_|CODEX_|CLAUDECODE$)/i.test(k)), 'claude env: none of the parent\'s keys, CODEX_HOME or CLAUDECODE', g.names.join(','));
  ok(JSON.stringify(r.usage) === JSON.stringify({ input: 66625, cached: 40789, cache_write: 25824, output: 80, reasoning: null, cost_usd: 0.059, api_ms: 2918 }), 'claude usage: input = all, cached, cache_write, cost, api ms', JSON.stringify(r.usage));
  ok(!JSON.stringify(C.claudeEnv({ home: T, token: TOKEN, withToken: false })).includes(TOKEN) && C.claudeEnv({ home: T, withToken: false }).DISABLE_UPDATES === '1', 'claudeEnv({withToken:false}) (setup-token, --version): no token, updates off');
  const x = await codex();
  const h = JSON.parse(x.text || '{}');
  ok(x.ok && JSON.stringify(h.argv) === JSON.stringify(X.codexArgs({ model: 'gpt-6.1-terra', effort: 'low', outFile: path.join(h.cwd, 'reply.txt') })), 'codex: the child got those arguments, the answer file in its call folder', x.detail);
  ok(h.stdin === sha(SYSTEM + '\n\n=====\n\n' + TURN), 'codex: stdin = brief + separator + turn, byte for byte');
  ok(h.CODEX_HOME === path.join(T, 'codex-home') && !h.names.some((k) => /^(CLAUDE|ANTHROPIC_|OPENAI_|DISABLE_UPDATES)/i.test(k)), 'codex env: its own CODEX_HOME (not the parent\'s), no claude token, no keys', h.names.join(','));
  ok(JSON.stringify(x.usage) === JSON.stringify({ input: 48659, cached: 8960, cache_write: null, output: 96, reasoning: 30 }), 'codex usage from turn.completed', JSON.stringify(x.usage));
}

// ---------------------------------------------------------------- 5. failures
const cases = [
  ['claude expired token', () => claude({ turn: 'MODE:expired\n' + TURN }), 'login', 'login'],
  ['claude usage limit', () => claude({ turn: 'MODE:limit\n' }), 'limit', 'limit'],
  ['claude overloaded', () => claude({ turn: 'MODE:overloaded\n' }), 'server', 'spawn'],
  ['claude no json', () => claude({ turn: 'MODE:nojson\n' }), 'spawn', 'spawn'],
  ['claude empty answer', () => claude({ turn: 'MODE:empty\n' }), 'empty', 'spawn'],
  ['claude time limit', () => claude({ turn: 'MODE:sleep60000\n', timeoutMs: 800 }), 'timeout', 'timeout'],
  ['claude no token', () => claude({ token: '' }), 'login', 'login'],
  ['claude binary missing', () => claude({ bin: path.join(T, 'none', 'claude.exe') }), 'spawn', 'spawn'],
  ['claude placeholder binary', () => { const f = path.join(T, 'claude.exe'); fs.writeFileSync(f, 'echo not installed'); return claude({ bin: f }); }, 'spawn', 'spawn'],
  ['claude NaN limit', () => claude({ timeoutMs: NaN }), 'spawn', 'spawn'],
  ['codex usage limit', () => codex({ turn: 'MODE:limit\n' }), 'limit', 'limit'],
  ['codex 401', () => codex({ turn: 'MODE:unauthorized\n' }), 'login', 'login'],
  ['codex disconnect', () => codex({ turn: 'MODE:server\n' }), 'server', 'spawn'],
  ['codex no answer file', () => codex({ turn: 'MODE:noout\n' }), 'empty', 'spawn'],
  ['codex crash', () => codex({ turn: 'MODE:crash\n' }), 'spawn', 'spawn'],
  ['codex limit with an auth log line on stderr', () => codex({ turn: 'MODE:limitlog\n' }), 'limit', 'limit'],
  ['codex time limit', () => codex({ turn: 'MODE:sleep60000\n', timeoutMs: 800 }), 'timeout', 'timeout'],
  ['codex binary missing', () => codex({ bin: path.join(T, 'none', 'codex.exe') }), 'spawn', 'spawn'],
];
const all = [], by = {};
for (const [name, go, error, word] of cases) {
  const r = await go(); all.push(r); by[name] = r;
  ok(!r.ok && r.error === error && cliErr(r.detail) === word && r.detail.length <= 120 && r.detail_raw.length <= 600 && r.text === '', `${name}: ${error}, cliErr → ${word}`, `${r.error} | ${r.detail} | ${r.detail_raw.slice(0, 160)}`);
  if (['login', 'limit', 'auth'].includes(error)) ok(chatLine(r).length <= 80, `${name}: chat line ${chatLine(r).length} ≤ 80 "${chatLine(r)}"`);
}
ok(by['claude binary missing'].detail === 'spawn: claude 실행 파일 없음 — setup.cmd init' && by['claude placeholder binary'].detail === 'spawn: claude 실행 파일이 연결되지 않음 — setup.cmd init' && by['codex binary missing'].detail === 'spawn: codex 실행 파일 없음 — setup.cmd init', 'missing / placeholder binary: what to run');
const rc = await codex({ turn: 'MODE:reconnect\n' });
ok(rc.ok && rc.error === null && JSON.parse(rc.text || '{}').argv && rc.usage?.cached === 8960, 'codex reconnect notices (error events naming 401 / 429), then success: ok, the answer kept', `${rc.error} ${rc.detail}`);
const JWT = 'eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJmYWtlLWNvZGV4LXVzZXIifQ.ZmFrZS1zaWduYXR1cmUtZm9yLXRlc3Q';   // = test/fake-cli/codex.mjs
const pieces = (s) => Array.from({ length: s.length - 15 }, (_, i) => s.slice(i, i + 16));
const lt = await claude({ turn: 'MODE:leaktail\n' }), lsl = await claude({ turn: 'MODE:leaksleep\n', timeoutMs: 800 }), lx = await codex({ turn: 'MODE:leaktail\n' });
ok(lt.error === 'spawn' && lsl.error === 'timeout' && pieces(TOKEN).every((p) => !lt.detail_raw.includes(p) && !lsl.detail_raw.includes(p)), 'the token on stderr where the tail is cut (a failure, a time-out): no 16-character piece of it in detail_raw', `${lt.detail_raw.slice(-60)} | ${lsl.detail_raw.slice(-60)}`);
ok(lx.error === 'spawn' && pieces(JWT).every((p) => !lx.detail_raw.includes(p)), 'codex: a JWT on stderr where the tail is cut: no piece of it in detail_raw', lx.detail_raw.slice(-80));
const leak = await claude({ turn: 'MODE:leak\n' }); all.push(leak);
ok(!leak.ok && leak.detail_raw.includes('[redacted]') && !JSON.stringify(all).includes(TOKEN), 'a CLI error text that holds the token: masked; the token 0 times in all results');

// ---------------------------------------------------------------- status, versions, places
{
  const auth = (o) => { fs.writeFileSync(path.join(T, 'fake-auth.json'), JSON.stringify(o)); return C.authStatus({ bin: CLAUDE, home: T, token: TOKEN }); };
  const a1 = await auth({ loggedIn: true, authMethod: 'oauth_token' }), a2 = await auth({ loggedIn: true, authMethod: 'claude.ai' }), a3 = await auth({ loggedIn: false });
  ok(a1.ok && a2.error === 'auth' && a3.error === 'login' && cliErr(a3.detail) === 'login', 'claude auth status: oauth_token ok, claude.ai → auth, logged out → login', `${a2.detail} / ${a3.detail}`);
  ok((await C.authStatus({ bin: CLAUDE, home: T, token: '' })).error === 'login', 'claude auth status without a token: login, nothing run');
  const login = (m) => { fs.writeFileSync(path.join(T, 'fake-login.txt'), m); return X.loginStatus({ bin: CODEX, home: T }); };
  const l1 = await login('chatgpt'), l2 = await login('apikey'), l3 = await login('none');
  ok(l1.ok && l2.error === 'auth' && l3.error === 'login', 'codex login status: ChatGPT ok, API key → auth, none → login');
  ok(chatLine(l2) === 'auth: codex가 ChatGPT 로그인이 아님 — setup.cmd login codex' && !/sk-/.test(l2.detail) && chatLine(l2).length <= 80, `codex API key login: the line has no key part (${chatLine(l2).length})`, chatLine(l2));
  ok(await C.version({ bin: CLAUDE, home: T }) === '2.1.335' && await X.version({ bin: CODEX, home: T }) === '0.167.0-alpha.4.1', 'versions read from --version');
  ok(await C.version({ bin: path.join(T, 'none.exe'), home: T }) === null, 'no binary: version null');
  const cd = path.join(T, 'setup');
  ok(C.claudeBin(cd) === path.join(cd, 'node_modules', '@anthropic-ai', 'claude-code', 'bin', 'claude.exe'), 'claude binary: <setup>/node_modules/@anthropic-ai/claude-code/bin/claude.exe');
  ok(X.codexBin(cd) === path.join(cd, 'node_modules', '@openai', 'codex-win32-x64', 'vendor', 'x86_64-pc-windows-msvc', 'bin', 'codex.exe'), 'codex binary (not installed): the platform package path');
  const pkgDir = path.join(cd, 'node_modules', '@openai', 'codex-win32-x64'); fs.mkdirSync(pkgDir, { recursive: true });
  fs.writeFileSync(path.join(cd, 'package.json'), '{"private":true}'); fs.writeFileSync(path.join(pkgDir, 'package.json'), '{"name":"@openai/codex","version":"0.167.0-alpha.4.1-win32-x64"}');
  ok(X.codexBin(cd) === path.join(pkgDir, 'vendor', 'x86_64-pc-windows-msvc', 'bin', 'codex.exe'), 'codex binary (installed): in the platform package');
  // a codex package in a folder above the setup folder (where module lookup would climb to) is never used
  const up = path.join(T, 'up'), app = path.join(up, 'app', 'setup');
  const upExe = path.join(up, 'node_modules', '@openai', 'codex-win32-x64', 'vendor', 'x86_64-pc-windows-msvc', 'bin', 'codex.exe');
  fs.mkdirSync(path.dirname(upExe), { recursive: true }); fs.copyFileSync(process.execPath, upExe); fs.mkdirSync(app, { recursive: true });
  fs.writeFileSync(path.join(up, 'node_modules', '@openai', 'codex-win32-x64', 'package.json'), '{"name":"@openai/codex","version":"9.9.9-other"}');
  ok(X.codexBin(app).startsWith(path.join(app, 'node_modules')) && X.binProblem(X.codexBin(app)) === 'spawn: codex 실행 파일 없음 — setup.cmd init', 'codex in a folder above the setup folder: not used, "실행 파일 없음"');
  const arm = { platform: 'win32', arch: 'arm64' };
  ok(X.binProblem(CODEX, arm) === 'spawn: 지원하지 않는 플랫폼(win32-arm64) — Windows x64만 지원' && C.binProblem(CLAUDE, arm) === X.binProblem(CODEX, arm) && cliErr(C.binProblem(CLAUDE, arm)) === 'spawn', 'Windows on ARM (or any other platform): a plain "지원하지 않는 플랫폼" spawn failure');
  ok(C.binProblem(CLAUDE) === null && X.binProblem(CODEX) === null, 'Windows x64 here: no platform problem');
  const arg0 = path.join(T, 'codex-home', 'tmp', 'arg0-windows');
  for (const [d, lock] of [['a', true], ['b', false], ['c', false]]) { fs.mkdirSync(path.join(arg0, d), { recursive: true }); if (lock) fs.writeFileSync(path.join(arg0, d, '.lock'), ''); }
  const hd = X.helperDirs(T);
  ok(hd.lock === 1 && hd.noLock === 2 && !hd.warn && fs.readdirSync(arg0).length === 3, 'codex helper folders counted (1 with .lock, 2 without), none touched');
}

// ---------------------------------------------------------------- codex seed + fork caching
{
  X.clearSeedCache();
  const callsLog = path.join(T, 'codex-home', 'fake-calls.jsonl');
  const readCalls = () => (fs.existsSync(callsLog) ? fs.readFileSync(callsLog, 'utf8').trim().split('\n').filter(Boolean).map((l) => JSON.parse(l)) : []);
  const clearCalls = () => { try { fs.rmSync(callsLog, { force: true }); } catch { /* */ } };

  ok(!X.codexSeedArgs({ model: 'M', effort: 'E', outFile: 'O' }).includes('--ephemeral'), 'codexSeedArgs omits --ephemeral');
  const fa = X.codexForkArgs({ model: 'M', effort: 'E', outFile: 'O', threadId: 't-seed-1' });
  ok(fa[0] === 'exec' && fa[1] === 'fork' && fa.includes('--ephemeral') && fa[fa.length - 2] === 't-seed-1' && fa[fa.length - 1] === '-', 'codexForkArgs uses exec fork --ephemeral <threadId> -');
  ok(JSON.stringify(X.deltaUsage({ input: 91000, cached: 45960, cache_write: null, output: 95, reasoning: 10 }, { input: 37000, cached: 8960, cache_write: null, output: 5, reasoning: 0 }))
    === JSON.stringify({ input: 54000, cached: 37000, cache_write: null, output: 90, reasoning: 10 }), 'deltaUsage subtracts cumulative seed usage');

  // 1) True cold-miss concurrent single-flight: 2 concurrent calls trigger exactly 1 seed creation and both fork from it
  clearCalls();
  const slowSys = 'SEEDMODE:sleep250\n' + SYSTEM;
  const [c1, c2] = await Promise.all([codex({ useSeed: true, system: slowSys, turn: 'TURN_C1' }), codex({ useSeed: true, system: slowSys, turn: 'TURN_C2' })]);
  const h1 = JSON.parse(c1.text || '{}'), h2 = JSON.parse(c2.text || '{}');
  const calls1 = readCalls();
  const seeds1 = calls1.filter((x) => x.kind === 'seed');
  ok(c1.ok && c2.ok && seeds1.length === 1 && h1.isFork && h2.isFork && h1.forkTarget === seeds1[0].tid && h2.forkTarget === seeds1[0].tid
    && h1.stdin === sha('TURN_C1') && h2.stdin === sha('TURN_C2') && c1.usage?.input === 54000 && c1.usage?.cached === 37000 && c1.usage?.output === 90,
    'codex useSeed cold-miss single-flight: 2 concurrent calls run 1 seed, both fork with isolated turns and delta usage', JSON.stringify({ seeds: seeds1.length, t1: h1.forkTarget, t2: h2.forkTarget, u: c1.usage }));

  // 2) Fork failure evicts seed, falls back to direct, and next call on same system re-seeds with a new thread_id
  clearCalls();
  const fb = await codex({ useSeed: true, system: slowSys, turn: 'MODE:forkfail\n' });
  const hfb = JSON.parse(fb.text || '{}');
  const afterEvict = await codex({ useSeed: true, system: slowSys, turn: 'TURN_RESEED' });
  const hae = JSON.parse(afterEvict.text || '{}');
  const calls2 = readCalls();
  const newSeeds = calls2.filter((x) => x.kind === 'seed');
  ok(fb.ok && hfb.isFork === false && hfb.stdin === sha(slowSys + '\n\n=====\n\nMODE:forkfail\n')
    && afterEvict.ok && hae.isFork === true && newSeeds.length === 1 && hae.forkTarget === newSeeds[0].tid && hae.forkTarget !== seeds1[0].tid,
    'codex useSeed: fork error evicts seed, falls back to direct, and next call re-seeds with new thread_id', JSON.stringify({ oldTid: seeds1[0].tid, newTid: hae.forkTarget, newSeeds: newSeeds.length }));

  // 3) Seed login/limit error returns immediately without redundant direct 2nd call
  clearCalls();
  const slLogin = await codex({ useSeed: true, system: 'SEEDMODE:login\n' + SYSTEM, turn: 'TURN_SL1' });
  const callsLogin = readCalls();
  ok(!slLogin.ok && slLogin.error === 'login' && callsLogin.length === 1 && callsLogin[0].kind === 'seed',
    'codex useSeed: seed 401 login returns immediately without direct fallback call', JSON.stringify({ err: slLogin.error, calls: callsLogin }));
  clearCalls();
  const slLimit = await codex({ useSeed: true, system: 'SEEDMODE:limit\n' + SYSTEM, turn: 'TURN_SL2' });
  const callsLimit = readCalls();
  ok(!slLimit.ok && slLimit.error === 'limit' && callsLimit.length === 1 && callsLimit[0].kind === 'seed',
    'codex useSeed: seed 429 limit returns immediately without direct fallback call', JSON.stringify({ err: slLimit.error, calls: callsLimit }));

  // 4) Non-fatal seed failure falls back to direct exec --ephemeral
  clearCalls();
  const sf = await codex({ useSeed: true, system: 'SEEDMODE:fail\n' + SYSTEM, turn: 'TURN_SF' });
  const hsf = JSON.parse(sf.text || '{}');
  ok(sf.ok && hsf.isFork === false && hsf.stdin === sha('SEEDMODE:fail\n' + SYSTEM + '\n\n=====\n\nTURN_SF'),
    'codex useSeed: non-fatal seed failure falls back to direct exec --ephemeral', sf.detail);

  // 5) Abort during seed kills shared child when last waiter aborts and does not cache a seed;
  //    per-waiter timeout returns timeout promptly without killing a shared seed while another waiter remains
  const pidAlive = (pid) => { try { process.kill(pid, 0); return true; } catch { return false; } };
  X.clearSeedCache();
  clearCalls();
  const ac = new AbortController();
  const tAbort0 = Date.now();
  const abP = codex({ useSeed: true, system: 'SEEDMODE:sleep60000\n' + SYSTEM, turn: 'TURN_AB', signal: ac.signal });
  setTimeout(() => ac.abort(), 250);
  const abR = await abP;
  const abCalls = readCalls();
  ok(!abR.ok && abR.error === 'aborted' && Date.now() - tAbort0 < 3000 && abCalls.length === 1 && !pidAlive(abCalls[0].pid),
    'codex useSeed: aborting sole waiter kills seed child promptly', `${abR.error} ${Date.now() - tAbort0}ms calls=${abCalls.length} alive=${abCalls[0] && pidAlive(abCalls[0].pid)}`);

  clearCalls();
  const sharedSys = 'SEEDMODE:sleep600\n' + SYSTEM;
  const [shortTo, longOk] = await Promise.all([
    codex({ useSeed: true, system: sharedSys, turn: 'TURN_SHORT', timeoutMs: 250 }),
    codex({ useSeed: true, system: sharedSys, turn: 'TURN_LONG', timeoutMs: 5000 }),
  ]);
  const sharedSeeds = readCalls().filter((x) => x.kind === 'seed');
  ok(!shortTo.ok && shortTo.error === 'timeout' && longOk.ok && JSON.parse(longOk.text || '{}').isFork === true && sharedSeeds.length === 1,
    'codex useSeed: one waiter timing out does not abort shared seed for remaining waiter',
    JSON.stringify({ shortErr: shortTo.error, longOk: longOk.ok, seeds: sharedSeeds.length }));

  // 6) Short system (< MIN_SEED_CHARS) bypasses seed and runs direct
  const sh = await codex({ useSeed: true, system: 'short system', turn: 'TURN_SH' });
  const hsh = JSON.parse(sh.text || '{}');
  ok(sh.ok && hsh.isFork === false && hsh.stdin === sha('short system\n\n=====\n\nTURN_SH'),
    'codex useSeed: short system (< MIN_SEED_CHARS) runs direct without seeding');

  // 6b) M0+M1a: noSeed: true skips seed even with long system; turnPrefix handled safely by both claude-cli & codex-cli; SEED_ACK_PROMPT kept intact
  {
    X.clearSeedCache();
    clearCalls();
    const ns = await codex({ useSeed: true, noSeed: true, system: SYSTEM, turn: 'TURN_NOSEED', turnPrefix: 'PREFIX_X' });
    const hns = JSON.parse(ns.text || '{}');
    const nsCalls = readCalls();
    ok(ns.ok && hns.isFork === false && nsCalls.length === 1 && nsCalls[0].kind === 'direct'
      && hns.stdin === sha(SYSTEM + '\n\n=====\n\nPREFIX_X\n\nTURN_NOSEED'),
      'codex noSeed: true skips ensureSeed on long system and combines turnPrefix + turn cleanly', JSON.stringify({ calls: nsCalls }));

    const nsEmpty = await codex({ useSeed: false, system: SYSTEM, turn: 'TURN_PLAIN', turnPrefix: '' });
    const hnsEmpty = JSON.parse(nsEmpty.text || '{}');
    ok(nsEmpty.ok && hnsEmpty.stdin === sha(SYSTEM + '\n\n=====\n\nTURN_PLAIN'),
      'codex empty turnPrefix produces byte-identical stdin to legacy call');

    ok(X.SEED_ACK_PROMPT === '위 안내문을 확인했다. 다음 턴부터 게임 보고가 오면 안내문 규칙과 JSON 형식으로만 답하겠다. 지금은 OK만 출력하라.',
      `codex SEED_ACK_PROMPT keeps original /v1/plan wording: "${X.SEED_ACK_PROMPT}"`);

    const cp = await claude({ system: 'SYS_TOOLS', turn: 'TURN_R2', turnPrefix: 'PREFIX_MAP' });
    const gcp = JSON.parse(cp.text || '{}');
    const cpEmpty = await claude({ system: 'SYS_TOOLS', turn: 'TURN_R2', turnPrefix: '' });
    const gcpEmpty = JSON.parse(cpEmpty.text || '{}');
    ok(cp.ok && gcp.sys === sha('SYS_TOOLS\n\nPREFIX_MAP') && gcp.turn === sha('TURN_R2')
      && gcp.argv.includes('--tools') && gcp.argv[gcp.argv.indexOf('--tools') + 1] === ''
      && gcp.argv.includes('--strict-mcp-config') && gcp.argv.includes('--no-session-persistence')
      && cpEmpty.ok && gcpEmpty.sys === sha('SYS_TOOLS') && gcpEmpty.turn === sha('TURN_R2'),
      'claude-cli: turnPrefix placed in system.md for 5m prompt cache while keeping sandbox flags intact; empty turnPrefix byte-identical');
  }

  // 7) pruneOldSeeds deletes rollout files older than maxAgeMs or beyond maxKeep, preserves active seedCache threadId and non-rollout files, removes empty date dirs, and cleans old seed tmp files
  {
    const now = Date.now();
    const oldDay = path.join(T, 'codex-home', 'sessions', '2026', '12', '10');
    const curDay = path.join(T, 'codex-home', 'sessions', '2026', '12', '17');
    fs.mkdirSync(oldDay, { recursive: true });
    fs.mkdirSync(curDay, { recursive: true });
    const oldRollout = path.join(oldDay, 'rollout-2026-12-10-old1.jsonl');
    const keepOther = path.join(curDay, 'keep-note.txt');
    const fresh1 = path.join(curDay, 'rollout-2026-12-17-fresh1.jsonl');
    const fresh2 = path.join(curDay, 'rollout-2026-12-17-fresh2.jsonl');
    const fresh3 = path.join(curDay, 'rollout-2026-12-17-fresh3.jsonl');
    fs.writeFileSync(oldRollout, '{}');
    fs.utimesSync(oldRollout, new Date(now - 48 * 3600 * 1000), new Date(now - 48 * 3600 * 1000));
    fs.writeFileSync(keepOther, 'keep');
    fs.writeFileSync(fresh1, '{}'); fs.utimesSync(fresh1, new Date(now - 3000), new Date(now - 3000));
    fs.writeFileSync(fresh2, '{}'); fs.utimesSync(fresh2, new Date(now - 2000), new Date(now - 2000));
    fs.writeFileSync(fresh3, '{}'); fs.utimesSync(fresh3, new Date(now - 1000), new Date(now - 1000));
    // Also populate an active seed in seedCache and give it an old rollout file matching its threadId
    X.clearSeedCache();
    const activeRes = await codex({ useSeed: true, system: SYSTEM, turn: 'TURN_PRUNE_ACTIVE' });
    const activeTid = JSON.parse(activeRes.text || '{}').forkTarget;
    const activeOldFile = path.join(oldDay, `rollout-2026-12-10-${activeTid}.jsonl`);
    fs.writeFileSync(activeOldFile, '{}');
    fs.utimesSync(activeOldFile, new Date(now - 48 * 3600 * 1000), new Date(now - 48 * 3600 * 1000));
    const emptyDay = path.join(T, 'codex-home', 'sessions', '2026', '11', '01');
    fs.mkdirSync(emptyDay, { recursive: true });
    const emptyOld = path.join(emptyDay, 'rollout-2026-11-01-gone.jsonl');
    fs.writeFileSync(emptyOld, '{}');
    fs.utimesSync(emptyOld, new Date(now - 72 * 3600 * 1000), new Date(now - 72 * 3600 * 1000));
    const seedTmpDir = path.join(T, 'codex-seed-cwd');
    fs.mkdirSync(seedTmpDir, { recursive: true });
    const staleTmp = path.join(seedTmpDir, 'seed-11111111-2222-3333-4444-555555555555.txt');
    const freshTmp = path.join(seedTmpDir, 'seed-aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee.txt');
    const manualTmp = path.join(seedTmpDir, 'seed-manual.txt');
    fs.writeFileSync(staleTmp, 'x'); fs.utimesSync(staleTmp, new Date(now - 48 * 3600 * 1000), new Date(now - 48 * 3600 * 1000));
    fs.writeFileSync(freshTmp, 'y'); fs.utimesSync(freshTmp, new Date(now - 1000), new Date(now - 1000));
    fs.writeFileSync(manualTmp, 'z'); fs.utimesSync(manualTmp, new Date(now - 48 * 3600 * 1000), new Date(now - 48 * 3600 * 1000));
    // Non-date folders under sessions/ must never be scanned or deleted
    const nonDateDir = path.join(T, 'codex-home', 'sessions', 'backup');
    const nonDateEmpty = path.join(T, 'codex-home', 'sessions', 'manual', 'empty');
    fs.mkdirSync(nonDateDir, { recursive: true });
    fs.mkdirSync(nonDateEmpty, { recursive: true });
    const nonDateFile = path.join(nonDateDir, 'rollout-2020-01-01-keep.jsonl');
    fs.writeFileSync(nonDateFile, '{}'); fs.utimesSync(nonDateFile, new Date(now - 96 * 3600 * 1000), new Date(now - 96 * 3600 * 1000));

    const pr = X.pruneOldSeeds(T, { maxAgeMs: 24 * 3600 * 1000, maxKeep: 2, nowMs: now });
    const prNull = X.pruneOldSeeds(T, null);
    ok(pr.removed === 3 && pr.kept === 3 && pr.dirsRemoved === 2 && pr.seedTmpRemoved === 1
      && !fs.existsSync(oldRollout) && !fs.existsSync(fresh1) && !fs.existsSync(emptyOld) && !fs.existsSync(emptyDay)
      && fs.existsSync(fresh2) && fs.existsSync(fresh3) && fs.existsSync(activeOldFile) && fs.existsSync(keepOther)
      && !fs.existsSync(staleTmp) && fs.existsSync(freshTmp) && fs.existsSync(manualTmp)
      && fs.existsSync(nonDateFile) && fs.existsSync(nonDateEmpty) && prNull.removed === 0,
      'pruneOldSeeds removes old/over-cap YYYY/MM/DD rollouts, empty date dirs, and stale UUID seed tmp while protecting active seedCache, non-date folders, non-UUID tmp, and null options',
      JSON.stringify({ pr, prNull }));

    // Root symlink/junction guard: linked sessions or codex-seed-cwd root must never be traversed
    const linkHome = path.join(T, 'link-home');
    const outsideDir = path.join(T, 'outside-target');
    const outsideDay = path.join(outsideDir, '2025', '01', '01');
    fs.mkdirSync(path.join(linkHome, 'codex-home'), { recursive: true });
    fs.mkdirSync(outsideDay, { recursive: true });
    const outsideRollout = path.join(outsideDay, 'rollout-2025-01-01-outside.jsonl');
    fs.writeFileSync(outsideRollout, '{}'); fs.utimesSync(outsideRollout, new Date(now - 96 * 3600 * 1000), new Date(now - 96 * 3600 * 1000));
    const outsideTmp = path.join(outsideDir, 'seed-11111111-2222-3333-4444-555555555555.txt');
    fs.writeFileSync(outsideTmp, 'x'); fs.utimesSync(outsideTmp, new Date(now - 96 * 3600 * 1000), new Date(now - 96 * 3600 * 1000));
    fs.symlinkSync(outsideDir, path.join(linkHome, 'codex-home', 'sessions'), 'junction');
    fs.symlinkSync(outsideDir, path.join(linkHome, 'codex-seed-cwd'), 'junction');
    const prLink = X.pruneOldSeeds(linkHome, { maxAgeMs: 0, maxKeep: 0, nowMs: now });
    ok(prLink.removed === 0 && prLink.dirsRemoved === 0 && prLink.seedTmpRemoved === 0
      && fs.existsSync(outsideRollout) && fs.existsSync(outsideTmp),
      'pruneOldSeeds refuses symlink/junction root folders (sessions and codex-seed-cwd)', JSON.stringify(prLink));
  }
  X.clearSeedCache();
}

fs.rmSync(T, { recursive: true, force: true, maxRetries: 10, retryDelay: 50 });
console.log(fails ? `${fails}/${checks} FAILED` : `LLM CLI: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
