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

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `LLM CLI: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
